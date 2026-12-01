using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One feature of CWP: the vanilla methods it patches, what it forgets between rounds and what it does every time
    /// a bot re-ranks its work. Features are listed once in <see cref="Modules"/>; the plugin, the round start and the
    /// per-bot hook all go through that list, each feature isolated from the others' errors.
    /// </summary>
    internal sealed class Module
    {
        public readonly string Name;
        public Action<Patcher> Patches;
        public Action Reset;
        /// <summary>Called from <see cref="AIObjectiveManager.SortObjectives"/> per bot, in list order.</summary>
        public Action<AIObjectiveManager, Character> Tick;
        /// <summary>Its elements in priorities.xml, read by <see cref="Config.Load"/>.</summary>
        public SettingsSection[] Sections = Array.Empty<SettingsSection>();
        public int Errors;
        public string LastError;
        private Perf.Slot perf;
        /// <summary>How long its hook takes (cwp_perf).</summary>
        public Perf.Slot Time => perf ??= Perf.Of(Name);
        public int Failed;

        public Module(string name) { Name = name; }
    }

    /// <summary>Applies one module's patches; a method missing in this game version only disables that patch.</summary>
    internal sealed class Patcher
    {
        private readonly Harmony harmony;
        public Module Current;

        public Patcher(Harmony harmony) { this.harmony = harmony; }

        /// <summary>
        /// <paramref name="priority"/>: Harmony's order among several patches on one method (higher runs first),
        /// so the order doesn't depend on which module registers first.
        /// </summary>
        public void Patch(Type type, string method, Type host, string prefix = null, string postfix = null, Type[] args = null,
            string transpiler = null, int priority = HarmonyLib.Priority.Normal)
        {
            MethodInfo target = AccessTools.Method(type, method, args);
            if (target == null)
            {
                if (Current != null) { Current.Failed++; }
                DebugConsole.NewMessage($"[CWP] 找不到 {type.Name}.{method}，{Current?.Name ?? "此"}功能的這部分停用（遊戲版本不同？）", Color.Orange);
                return;
            }
            HarmonyMethod Make(string name) => name == null ? null : new HarmonyMethod(host, name) { priority = priority };
            harmony.Patch(target, prefix: Make(prefix), postfix: Make(postfix), transpiler: Make(transpiler));
            CompatReport.Record(target, Current?.Name);
        }
    }

    internal static class Modules
    {
        // Several patches on one vanilla method: explicit order (was the order they used to be registered in).
        private const int First = HarmonyLib.Priority.High;
        private const int Middle = HarmonyLib.Priority.Normal;
        private const int Last = HarmonyLib.Priority.Low;

        /// <summary>Every feature; the per-bot hooks run in this order.</summary>
        public static readonly IReadOnlyList<Module> All = new List<Module>
        {
            new Module("工作排程與補貨")
            {
                Tick = (m, c) => TaskSpawner.EnsureTasks(m, c, force: false),
                Reset = TaskSpawner.Reset,
                // A leak a bot couldn't reach twice is left alone for a while (vanilla forgets its ignore list on every reselect).
                Patches = p => p.Patch(typeof(AIObjectiveFixLeaks), nameof(AIObjectiveFixLeaks.IsValidTarget), typeof(TaskSpawner),
                    postfix: nameof(TaskSpawner.FixLeaksValidPostfix), args: new[] { typeof(Gap), typeof(Character), typeof(bool), typeof(bool) })
            },
            new Module("自我照護") { Tick = SelfAid.Update },
            new Module("核心優先度")
            {
                Tick = Patches.ShortenFriendlyRetreat,
                Reset = Patches.Reset,
                Patches = p =>
                {
                    var h = typeof(Patches);
                    p.Patch(typeof(AIObjective), nameof(AIObjective.CalculatePriority), h, postfix: nameof(Patches.CalculatePriorityPostfix));
                    p.Patch(typeof(AIObjectiveManager), nameof(AIObjectiveManager.CreateAutonomousObjectives), h, postfix: nameof(Patches.CreateAutonomousObjectivesPostfix));
                    p.Patch(typeof(AIObjectiveManager), nameof(AIObjectiveManager.SortObjectives), h, prefix: nameof(Patches.SortObjectivesPrefix), postfix: nameof(Patches.SortObjectivesPostfix));
                    p.Patch(typeof(AIObjectiveIdle), "CleanupItems", h, prefix: nameof(Patches.IdleCleanupPrefix));
                    p.Patch(typeof(AIObjectiveRepairItems), "GetTargetPriority", h, postfix: nameof(Patches.RepairItemsTargetPriorityPostfix), args: Type.EmptyTypes);
                    p.Patch(typeof(AIObjectiveRepairItems), "GetTargetPriority", h, prefix: nameof(Patches.RepairGatePrefix), args: new[] { typeof(Item), typeof(Character), typeof(float) });
                    p.Patch(typeof(AIObjectiveRepairItems), "IsValidTarget", h, postfix: nameof(Patches.RepairTargetPostfix), args: new[] { typeof(Item) });
                    p.Patch(typeof(AIObjectiveRescueAll), "IsValidTargetForAI", h, postfix: nameof(Patches.RescueValidTargetPostfix));
                    p.Patch(typeof(AIObjectiveRescueAll), "IsValidTarget", h, postfix: nameof(Patches.RescueTargetPostfix),
                        args: new[] { typeof(Character), typeof(Character), typeof(bool).MakeByRefType(), typeof(bool) });
                    p.Patch(typeof(AIObjectiveRescue), "CheckObjectiveState", h, prefix: nameof(Patches.RescueDonePrefix));
                    p.Patch(typeof(AIObjectiveRescueAll), "GetTargetPriority", h, postfix: nameof(Patches.RescueAllTargetPriorityPostfix));
                    p.Patch(typeof(AIObjectiveRescue), "GetPriority", h, postfix: nameof(Patches.RescuePriorityPostfix));
                    p.Patch(typeof(CharacterHealth), nameof(CharacterHealth.GetSuitableTreatments), h, postfix: nameof(Patches.CriticalTreatmentPostfix));
                    // Loop sub-objectives are re-ranked through GetPriority() (SortSubObjectives), not CalculatePriority().
                    p.Patch(typeof(AIObjectiveRepairItem), "GetPriority", h, postfix: nameof(Patches.DamageControlPriorityPostfix));
                    p.Patch(typeof(AIObjectiveFixLeak), "GetPriority", h, postfix: nameof(Patches.DamageControlPriorityPostfix));
                    p.Patch(typeof(AIObjectiveRepairItem), "CheckObjectiveState", h, postfix: nameof(Patches.TriagePostfix));
                    // A repair ended before the device is whole (yielded, triage) keeps it reported for everyone.
                    p.Patch(typeof(AIObjectiveRepairItems), "OnObjectiveCompleted", h, prefix: nameof(Patches.RepairCompletedPrefix), args: new[] { typeof(AIObjective), typeof(Item) });
                }
            },
            new Module("被登艦配槍")
            {
                Tick = (m, c) => Armory.Update(),
                Reset = Armory.Reset,
                // The weapon rules go into the item catalog, which is rebuilt right after them.
                Sections = new[] { new SettingsSection("Armory", Armory.Settings.Load) { BeforeCatalog = true } },
                // Ammo-aware weapon choice in a fight: an empty gun with nothing to reload it is worth nothing (after the husk rules).
                Patches = p => p.Patch(typeof(AIObjectiveCombat), "GetWeaponPriority", typeof(Armory), postfix: nameof(Armory.WeaponAmmoPostfix), priority: Last)
            },
            new Module("砲塔值班、送彈、彈藥庫存")
            {
                Tick = (m, c) => Gunnery.Update(),
                Reset = Gunnery.Reset,
                Sections = new[] { new SettingsSection("Gunnery", Gunnery.Settings.Load), new SettingsSection("AmmoStock", AmmoStock.Settings.Load) },
                Patches = p =>
                {
                    // Turret ammo: a dry gunner waits for the runner; a loader given up on is retried while ammo is aboard.
                    p.Patch(typeof(Turret), nameof(Turret.CrewAIOperate), typeof(TurretAmmo), prefix: nameof(TurretAmmo.CrewAIOperatePrefix), priority: First);
                    // Lookout: a bot at a periscope with nothing to aim at sweeps the turret back and forth.
                    p.Patch(typeof(Turret), nameof(Turret.CrewAIOperate), typeof(Gunnery), prefix: nameof(Gunnery.SweepPrefix), postfix: nameof(Gunnery.SweepPostfix), priority: Middle);
                }
            },
            new Module("畫皮")
            {
                Tick = (m, c) => Husks.Update(),
                Reset = Husks.Reset,
                Sections = new[] { new SettingsSection("Husks", Husks.Settings.Load) },
                Patches = p =>
                {
                    // Husks: finish the downed from range, no melee, warn before anyone walks up to one.
                    p.Patch(typeof(AIObjectiveCombat), "get_TargetEliminated", typeof(Husks), postfix: nameof(Husks.TargetEliminatedPostfix));
                    p.Patch(typeof(AIObjectiveCombat), "GetWeaponPriority", typeof(Husks), postfix: nameof(Husks.WeaponPriorityPostfix), priority: First);
                    p.Patch(typeof(AIObjectiveCombat), "OnCompleted", typeof(Husks), prefix: nameof(Husks.CombatCompletedPrefix));
                    p.Patch(typeof(AIObjectiveFightIntruders), nameof(AIObjectiveFightIntruders.IsValidTarget), typeof(Husks), postfix: nameof(Husks.FightIntrudersValidPostfix),
                        args: new[] { typeof(Character), typeof(Character), typeof(bool) });
                }
            },
            new Module("陪同出艙")
            {
                Tick = (m, c) => Escort.Update(),
                Reset = () => { Escort.Reset(); Haul.Reset(); Mining.Reset(); AIObjectiveLeaveSub.ResetLog(); },
                Sections = new[] { new SettingsSection("Escort", Escort.Settings.Load), new SettingsSection("Mining", Mining.Settings.Load) },
                Patches = p =>
                {
                    // The custom order's objective, fighting back while keeping up, what the player drops for the helper.
                    p.Patch(typeof(AIObjectiveManager), nameof(AIObjectiveManager.CreateObjective), typeof(Escort), prefix: nameof(Escort.CreateObjectivePrefix),
                        args: new[] { typeof(Order), typeof(float), typeof(bool) });
                    p.Patch(typeof(AIObjectiveCombat), "Move", typeof(Escort), prefix: nameof(Escort.CombatMovePrefix), args: new[] { typeof(float) });
                    p.Patch(typeof(Item), nameof(Item.Drop), typeof(Escort), prefix: nameof(Escort.DropPrefix), postfix: nameof(Escort.DropPostfix),
                        args: new[] { typeof(Character), typeof(bool), typeof(bool), typeof(bool) });
                    // An escort waiting aboard isn't "busy with an order" for vanilla either (unsafe rooms, helping crewmates).
                    p.Patch(typeof(AIObjectiveManager), nameof(AIObjectiveManager.HasOrders), typeof(Escort), postfix: nameof(Escort.HasOrdersPostfix), args: Type.EmptyTypes);
                }
            },
            new Module("船況通報") { Tick = (m, c) => SubAlert.Update(), Reset = SubAlert.Reset },
            new Module("自動回船") { Tick = Stranded.Update, Reset = Stranded.Reset },
            // Out in the water with the sub hidden by rock: swim the recorded way back (vanilla's level waypoints don't reach into caves).
            new Module("回航路線")
            {
                Tick = (m, c) => Trail.Update(),
                Reset = Trail.Reset,
                Sections = new[] { new SettingsSection("Trail", Trail.Settings.Load) },
                // Ordered back: our sub's way in, not the outpost's airlock.
                Patches = p => p.Patch(typeof(AIObjectiveReturn), "FindAirlockHull", typeof(Trail), prefix: nameof(Trail.FindAirlockPrefix), args: Type.EmptyTypes)
            },
            // Wrecks, ruins, beacon stations: out of them, along the leader's way, around edges; in the water the way home.
            new Module("地點移動")
            {
                Reset = Travel.Reset,
                Sections = new[] { new SettingsSection("Sites", Travel.Settings.Load) },
                Patches = p =>
                {
                    p.Patch(typeof(AIObjectiveGoTo), "Act", typeof(Travel), prefix: nameof(Travel.GoToActPrefix), args: new[] { typeof(float) });
                    p.Patch(typeof(AIObjectiveGoTo), "SeekGaps", typeof(Travel), postfix: nameof(Travel.SeekGapsPostfix), args: new[] { typeof(float) });
                }
            },
            // Fires, gas, traps, turrets and pressure in wrecks, ruins…: round them, else stop at the edge and say so.
            new Module("環境危害")
            {
                Tick = (m, c) => Hazards.Update(),
                Reset = Hazards.Reset,
                Sections = new[] { new SettingsSection("Hazards", Hazards.Settings.Load) },
                Patches = p => p.Patch(typeof(ElectricalDischarger), "Discharge", typeof(Hazards), postfix: nameof(Hazards.DischargePostfix), args: Type.EmptyTypes)
            },
            // The point of no return of a team outside: air against the way back, ammunition.
            new Module("補給與撤退") { Tick = (m, c) => Supplies.Update(), Reset = Supplies.Reset, Sections = new[] { new SettingsSection("Supplies", Supplies.Settings.Load) } },
            new Module("探索工作") { Sections = new[] { new SettingsSection("SiteWork", SiteWork.Settings.Load) } },
            new Module("卡住偵測") { Tick = Unstuck.Update, Reset = Unstuck.Reset },
            // Nobody closes a hatch on someone (or on itself); ways out left open get closed.
            new Module("門口禮讓與巡艙口")
            {
                Tick = (m, c) => Doorways.Update(),
                Reset = Doorways.Reset,
                Sections = new[] { new SettingsSection("Doorways", Doorways.Settings.Load) },
                Patches = p =>
                {
                    p.Patch(typeof(Door), "SetState", typeof(Doorways), prefix: nameof(Doorways.SetStatePrefix), postfix: nameof(Doorways.SetStatePostfix),
                        args: new[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                    p.Patch(typeof(Item), nameof(Item.TryInteract), typeof(Doorways), prefix: nameof(Doorways.InteractPrefix),
                        args: new[] { typeof(Character), typeof(bool), typeof(bool), typeof(bool) });
                    p.Patch(typeof(IndoorsSteeringManager), "CheckDoorsInPath", typeof(Doorways),
                        prefix: nameof(Doorways.CheckDoorsPrefix), postfix: nameof(Doorways.CheckDoorsPostfix), args: Type.EmptyTypes);
                    p.Patch(typeof(HumanAIController), nameof(HumanAIController.Update), typeof(Doorways), postfix: nameof(Doorways.BotUpdatePostfix), args: new[] { typeof(float) });
                }
            },
            // Queued report/chatter lines go out when their turn comes.
            // Misplaced items back to their zone (one move at a time; the move itself is started from the restock pass).
            new Module("分區收納") { Tick = (m, c) => Storage.Update() },
            // What lies on the floor (modded items vanilla cleanup skips, duffel bags) put away by a free bot.
            new Module("常備武器") { Tick = (m, c) => Sidearm.Update(), Reset = Sidearm.Reset, Sections = new[] { new SettingsSection("Sidearm", Sidearm.Settings.Load) } },

            new Module("地板巡查")
            {
                Tick = (m, c) => FloorSweep.Update(),
                Reset = FloorSweep.Reset,
                Sections = new[] { new SettingsSection("FloorSweep", FloorSweep.Settings.Load) },
                // What the sweep keeps failing on, vanilla's cleanup leaves alone too.
                Patches = p => p.Patch(typeof(AIObjectiveCleanupItems), nameof(AIObjectiveCleanupItems.IsValidTarget), typeof(FloorSweep), postfix: nameof(FloorSweep.CleanupTargetPostfix),
                    args: new[] { typeof(Item), typeof(Character), typeof(bool), typeof(bool), typeof(bool), typeof(bool) })
            },
            // Bots use the bags they carry (toolbelt, medicine belt, bandolier, backpack, clothes with pockets).
            new Module("口袋收納") { Tick = Pockets.Tick, Reset = Pockets.Reset, Sections = new[] { new SettingsSection("Pockets", Pockets.Settings.Load) } },
            // Spent tanks/cells in stored or carried gear swapped for fresh ones (the swap itself starts from the restock pass).
            new Module("隨手充電換氣") { Tick = (m, c) => Recharge.Update(), Reset = Recharge.Reset, Sections = new[] { new SettingsSection("Recharge", Recharge.Settings.Load) } },
            // A worn fuel rod swapped one for one before it runs out (never a second one next to it: that overheats), surplus rods taken out.
            new Module("燃料管理")
            {
                Tick = (m, c) => ReactorFuel.Update(),
                Reset = ReactorFuel.Reset,
                Sections = new[] { new SettingsSection("ReactorFuel", ReactorFuel.Settings.Load) },
                Patches = p => p.Patch(typeof(Reactor), nameof(Reactor.Update), typeof(ReactorFuel), prefix: nameof(ReactorFuel.BalancePrefix), args: new[] { typeof(float), typeof(Camera) })
            },
            // Crew-wide help: specialist takeover, supply runs, stretcher.
            new Module("協作")
            {
                Tick = (m, c) => Teamwork.Update(),
                Reset = Teamwork.Reset,
                Sections = new[] { new SettingsSection("Teamwork", Teamwork.Settings.Load) }
            },
            new Module("借用") { Tick = (m, c) => Lending.Update(), Reset = Lending.Reset, Sections = new[] { new SettingsSection("Lending", Lending.Settings.Load) } },
            new Module("擊殺歡呼")
            {
                Tick = (m, c) => Kills.Update(),
                Reset = Kills.Reset,
                Sections = new[] { new SettingsSection("Kills", Kills.Settings.Load) },
                Patches = p => p.Patch(typeof(Character), nameof(Character.Kill), typeof(Kills), prefix: nameof(Kills.KillPrefix), postfix: nameof(Kills.KillPostfix),
                    args: new[] { typeof(CauseOfDeathType), typeof(Affliction), typeof(bool), typeof(bool) })
            },
            new Module("維修工具") { Sections = new[] { new SettingsSection("Toolkit", Toolkit.Settings.Load) } },
            new Module("採集") { Reset = Gathering.Reset },
            new Module("燈具") { Reset = AIObjectiveEscort.ResetFights, Sections = new[] { new SettingsSection("Lights", Lights.Settings.Load) } },
            new Module("助推器")
            {
                Reset = Scooters.Reset,
                Patches = p => p.Patch(typeof(AIObjectiveGoTo), nameof(AIObjectiveGoTo.Act), typeof(Scooters), prefix: nameof(Scooters.GoToPrefix), args: new[] { typeof(float) })
            },
            new Module("潛水裝選擇")
            {
                Tick = SuitChoice.Tick,
                Reset = SuitChoice.Reset,
                Sections = new[] { new SettingsSection("SuitChoice", SuitChoice.Settings.Load) },
                Patches = p => p.Patch(typeof(AIObjectiveGetItem), "FindTargetItem", typeof(SuitChoice), prefix: nameof(SuitChoice.FindTargetPrefix))
            },
            // Escort-mission passengers: treated (rescue postfix), given air (buddy aid), guarded (rescue fight), carried (teamwork).
            new Module("乘客照護")
            {
                Tick = (m, c) => Passengers.Update(),
                Reset = Passengers.Reset,
                Sections = new[] { new SettingsSection("Passengers", Passengers.Settings.Load) }
            },
            new Module("出港前整備")
            {
                Tick = (m, c) => Readiness.Update(),
                Reset = Readiness.Reset,
                Sections = new[] { new SettingsSection("Readiness", Readiness.Settings.Load) }
            },
            new Module("出航安全檢查")
            {
                Tick = (m, c) => Departure.Update(),
                Reset = Departure.Reset,
                Sections = new[] { new SettingsSection("Departure", Departure.Settings.Load) }
            },
            new Module("駕駛值班")
            {
                Tick = (m, c) => HelmWatch.Update(),
                Reset = HelmWatch.Reset,
                Sections = new[] { new SettingsSection("Helm", HelmWatch.Settings.Load) }
            },
            new Module("戰備水密門")
            {
                Tick = (m, c) => BattleDoors.Update(),
                Reset = BattleDoors.Reset,
                Sections = new[] { new SettingsSection("BattleDoors", BattleDoors.Settings.Load) }
            },
            new Module("對話")
            {
                Tick = (m, c) => Speech.Flush(),
                Reset = Speech.Reset,
                Sections = new[] { new SettingsSection("Speech", Speech.Load) },
                // Vanilla lines every bot says about the same thing go out once for the crew (after the other prefixes,
                // so the hold only starts for a line nothing else held back).
                Patches = p => p.Patch(typeof(Character), nameof(Character.Speak), typeof(Speech), prefix: nameof(Speech.VanillaSpeakPrefix), priority: Last)
            },

            // ---- no per-bot hook (their own patches and timers drive them) ----
            new Module("潛水裝")
            {
                Reset = DivingGear.Reset,
                Patches = p =>
                {
                    p.Patch(typeof(HumanAIController), nameof(HumanAIController.NeedsDivingGear), typeof(DivingGear), postfix: nameof(DivingGear.NeedsSuitPostfix));
                    p.Patch(typeof(HumanAIController), "UnequipUnnecessaryItems", typeof(DivingGear), prefix: nameof(DivingGear.UnequipPrefix));
                }
            },
            new Module("滅火")
            {
                Sections = new[] { new SettingsSection("FireTeam", FireFighting.Settings.Load) },
                Patches = p => p.Patch(typeof(AIObjectiveExtinguishFire), "Act", typeof(FireFighting), postfix: nameof(FireFighting.ExtinguishActPostfix))
            },
            new Module("滅火器整備")
            {
                Tick = (m, c) => Extinguishers.Update(),
                Reset = Extinguishers.Reset,
                Sections = new[] { new SettingsSection("Extinguishers", Extinguishers.Settings.Load) }
            },
            new Module("珍貴工具")
            {
                Sections = new[] { new SettingsSection("Precious", Precious.Settings.Load) { Merged = true } },
                Patches = p =>
                {
                    // Precious tools: only in a crisis, and never an empty one.
                    p.Patch(typeof(AIObjectiveGetItem), "CheckItem", typeof(Precious), postfix: nameof(Precious.CheckItemPostfix));
                    p.Patch(typeof(AIObjectiveFixLeak), "Act", typeof(Precious), transpiler: nameof(Precious.FixLeakActTranspiler));
                }
            },
            new Module("感知")
            {
                Sections = new[] { new SettingsSection("Awareness", Awareness.Settings.Load) },
                Patches = p =>
                {
                    // Vanilla reports (bot or player order) spread knowledge like a radio call.
                    p.Patch(typeof(HumanAIController), nameof(HumanAIController.ReportProblem), typeof(Awareness), postfix: nameof(Awareness.ReportProblemPostfix));
                    p.Patch(typeof(CrewManager), nameof(CrewManager.AddOrder), typeof(Awareness), postfix: nameof(Awareness.AddOrderPostfix));
                    p.Patch(typeof(Character), nameof(Character.Speak), typeof(Awareness), prefix: nameof(Awareness.SpeakPrefix));
                }
            },
            new Module("游泳")
            {
                Reset = Swimming.Reset,
                Sections = new[] { new SettingsSection("Swimming", Swimming.Settings.Load) },
                Patches = p =>
                {
                    // Passed-node advance, line-of-sight shortcuts, turn blending, swim/walk hysteresis.
                    p.Patch(typeof(IndoorsSteeringManager), "GetDiffAndAdvance", typeof(Swimming), prefix: nameof(Swimming.AdvancePrefix), postfix: nameof(Swimming.BlendPostfix));
                    p.Patch(typeof(Ragdoll), nameof(Ragdoll.UpdateRagdoll), typeof(Swimming), prefix: nameof(Swimming.RagdollPrefix), postfix: nameof(Swimming.RagdollPostfix));
                }
            },
            new Module("卡住自救")
            {
                Reset = SelfRescue.Reset,
                Sections = new[] { new SettingsSection("SelfRescue", SelfRescue.Settings.Load) },
                // Path edges a stuck bot can't get through are closed for that bot for a while.
                Patches = p => p.Patch(typeof(IndoorsSteeringManager), "GetNodePenalty", typeof(SelfRescue), postfix: nameof(SelfRescue.NodePenaltyPostfix))
            },
            new Module("收納")
            {
                Reset = () => { Tidy.Reset(); Storage.Reset(); },
                Sections = new[] { new SettingsSection("Tidy", Tidy.Settings.Load), new SettingsSection("Storage", Storage.Settings.Load) },
                Patches = p =>
                {
                    // Items a player drags into a bot's inventory are kept.
                    p.Patch(typeof(CharacterInventory), nameof(CharacterInventory.TryPutItem), typeof(Tidy), postfix: nameof(Tidy.GivenPostfix),
                        args: new[] { typeof(Item), typeof(int), typeof(bool), typeof(bool), typeof(Character), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                    // Zoned storage: which container a managed bot puts things into.
                    p.Patch(typeof(HumanAIController), nameof(HumanAIController.FindSuitableContainer), typeof(Storage), prefix: nameof(Storage.FindContainerPrefix),
                        args: new[] { typeof(Character), typeof(Item), typeof(List<Item>), typeof(int).MakeByRefType(), typeof(Item).MakeByRefType() });
                    // What a player put into a container stays there.
                    p.Patch(typeof(ItemInventory), nameof(ItemInventory.TryPutItem), typeof(Storage), postfix: nameof(Storage.PlayerPutPostfix),
                        args: new[] { typeof(Item), typeof(int), typeof(bool), typeof(bool), typeof(Character), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                    p.Patch(typeof(ItemInventory), nameof(ItemInventory.TryPutItem), typeof(Storage), postfix: nameof(Storage.PlayerPutPostfix),
                        args: new[] { typeof(Item), typeof(Character), typeof(IEnumerable<InvSlotType>), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                }
            },
            new Module("近身戰與射線")
            {
                Reset = CloseCombat.Reset,
                // Also switches the rear aid (rearaid attribute).
                Sections = new[] { new SettingsSection("CloseCombat", CloseCombat.Settings.Load) },
                Patches = p =>
                {
                    // No swings or shots through crewmates, one melee bot per enemy, no shots that can't land.
                    p.Patch(typeof(AIObjectiveCombat), "UseWeapon", typeof(CloseCombat), prefix: nameof(CloseCombat.UseWeaponPrefix));
                    p.Patch(typeof(AIObjectiveCombat), "GetWeaponPriority", typeof(CloseCombat), postfix: nameof(CloseCombat.WeaponPriorityPostfix), priority: Middle);
                    // Bot gunners don't spend turret ammo on a destructible rock in front of the target.
                    p.Patch(typeof(Turret), "CanShoot", typeof(CloseCombat), postfix: nameof(CloseCombat.TurretCanShootPostfix),
                        args: new[] { typeof(FarseerPhysics.Dynamics.Body), typeof(Identifier), typeof(bool), typeof(bool), typeof(bool) });
                }
            },
            new Module("後排救護")
            {
                Reset = RearAid.Reset,
                Patches = p =>
                {
                    // Medics still reach a wounded player while the enemies keep their distance.
                    p.Patch(typeof(AIObjectiveRescue), "GetPriority", typeof(RearAid), prefix: nameof(RearAid.RescuePriorityPrefix));
                    p.Patch(typeof(AIObjective), "get_IgnoreUnsafeHulls", typeof(RearAid), postfix: nameof(RearAid.IgnoreUnsafeHullsPostfix));
                }
            },
            new Module("世界狀態") { Reset = WorldState.Reset },
            new Module("效能") { Reset = Perf.Reset },
            new Module("工作追蹤") { Reset = Reports.ResetTrace },
            new Module("事件紀錄") { Reset = Incidents.Reset },
            new Module("同伴互助") { Reset = BuddyAid.Reset, Sections = new[] { new SettingsSection("BuddyAid", BuddyAid.Settings.Load) } },
            new Module("出艙救援")
            {
                Reset = OutsideRescue.Reset,
                Patches = p =>
                {
                    p.Patch(typeof(HumanoidAnimController), "DragCharacter", typeof(OutsideRescue), postfix: nameof(OutsideRescue.DragPostfix), args: new[] { typeof(Character), typeof(float) });
                    p.Patch(typeof(Ragdoll), "set_SimplePhysicsEnabled", typeof(OutsideRescue), prefix: nameof(OutsideRescue.SimplePhysicsPrefix), args: new[] { typeof(bool) });
                },
                Sections = new[] { new SettingsSection("OutsideRescue", OutsideRescue.Settings.Load) }
            },
            new Module("自動換裝") { Reset = Outfit.Reset, Sections = new[] { new SettingsSection("Outfit", Outfit.Settings.Load) } },
            // Driven by the world state refresh; only its settings live here.
            new Module("損管") { Sections = new[] { new SettingsSection("Crisis", DamageControl.Settings.Load), new SettingsSection("FoamGrenade", FoamGrenades.Settings.Load) } },
            new Module("戰鬥救援") { Reset = RescueFight.Reset },
            new Module("傷兵後送") { Tick = Casualty.Update, Reset = Casualty.Reset },
            // How long a patient has left; used by first aid, casualty care, rear aid, rescues outside and the escorts' medics.
            new Module("傷勢預測") { Tick = (m, c) => Triage.Update(), Reset = Triage.Reset, Sections = new[] { new SettingsSection("Triage", Triage.Settings.Load) } },
        };

        public static void PatchAll(Harmony harmony)
        {
            var patcher = new Patcher(harmony);
            foreach (var module in All)
            {
                if (module.Patches == null) { continue; }
                patcher.Current = module;
                try { module.Patches(patcher); }
                catch (Exception e) { Fail(module, "安裝", e); }
            }
            patcher.Current = null;
        }

        public static void ResetAll()
        {
            foreach (var module in All)
            {
                if (module.Reset == null) { continue; }
                try { module.Reset(); }
                catch (Exception e) { Fail(module, "重置", e); }
            }
        }

        /// <summary>Every module's per-bot hook, in order; one failing doesn't stop the others.</summary>
        public static void Tick(AIObjectiveManager manager, Character character)
        {
            foreach (var module in All)
            {
                if (module.Tick == null) { continue; }
                long started = Perf.Begin();
                try { module.Tick(manager, character); }
                catch (Exception e) { Fail(module, "更新", e); }
                Perf.End(module.Time, started);
            }
            Perf.Update();
        }

        private static void Fail(Module module, string stage, Exception e)
        {
            module.Errors++;
            module.LastError = e.Message;
            // The first few in full, then every 100th: a bug in one feature mustn't flood the console.
            if (module.Errors <= 3 || module.Errors % 100 == 0)
            {
                DebugConsole.NewMessage($"[CWP] 模組「{module.Name}」{stage}出錯（第 {module.Errors} 次，其他功能照常）：{e.Message}\n{e.StackTrace}", Color.Red);
            }
        }

        /// <summary>For cwp_status: modules with errors or patches missing in this game version.</summary>
        public static string Summary()
        {
            var trouble = All.Where(m => m.Errors > 0 || m.Failed > 0).ToList();
            if (trouble.Count == 0) { return $"模組：{All.Count} 個，都正常"; }
            return $"模組：{All.Count} 個｜有狀況：" + string.Join("、", trouble.Select(m =>
                $"{m.Name}（{(m.Errors > 0 ? $"錯誤 {m.Errors} 次：{m.LastError}" : "")}{(m.Failed > 0 ? $"{(m.Errors > 0 ? "，" : "")}{m.Failed} 個補丁找不到" : "")}）"));
        }
    }
}
