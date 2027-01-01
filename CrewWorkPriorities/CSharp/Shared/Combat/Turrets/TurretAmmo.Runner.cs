using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who runs the ammo (2.21: its free test through the roster; moved out of TurretAmmo.cs, which was at its length limit),
    /// and the run itself (2.22.7: Send is the old pick, Begin the start the old pick and the board's grant share).
    /// </summary>
    internal static partial class TurretAmmo
    {
        /// <summary>
        /// A free hand: not a gunner, no orders, not fighting fire, helping a crewmate, cutting itself free or on
        /// anything ranked above the run. Ranked by loading in its profile, distance, not the medic, not a repair specialist.
        /// </summary>
        private static Character PickRunner(Submarine mainSub, ItemContainer loader)
        {
            Character best = null;
            float bestScore = float.MinValue;
            float priority = RunPriority;
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Support, priority, loader.Item.CurrentHull, FreeFlags.MainSub, FreeClaims.Gunner | FreeClaims.FireTeam | FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Rescuer);
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                var current = manager.CurrentObjective;
                // 2.21: the common part through the roster, the loader's room as the site.
                if (!RosterSweep.Free(c, need, "TurretAmmo.PickRunner") || !WorldState.IsAboard(c, mainSub)) { continue; }
                if (!loader.Item.IsInteractable(c)) { continue; }
                if (current is AIObjectiveCombat) { continue; }
                // Survival gear, medicine and anything ranked above the run stay.
                if (Executor.Trips.Active(manager, out var busy) != null && (busy.Kind == GearKind.Dive || busy.Medical || Executor.Trips.PriorityFor(busy) >= priority)) { continue; }
                var profile = Config.GetProfile(c);
                float score = (profile != null && profile.Tasks.Any(t => t.Order == LoadItems) ? 15f : 0f)
                    - Math.Min(Distance(c, loader.Item) / 100f, 25f)
                    - (WorldState.IsCaregiver(c) ? 20f : 0f)
                    - 0.25f * Math.Max(c.GetSkillLevel(MechanicalSkill), c.GetSkillLevel(ElectricalSkill));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>The old pick (jobswave2 off): a runner, then the run; nobody free is said once per turret.</summary>
        private static void Send(Submarine mainSub, Gunnery.Gun gun, State s)
        {
            var bot = PickRunner(mainSub, s.Loader);
            if (bot == null)
            {
                string key = $"none:{gun.Item.ID}";
                if (notes.Add(key)) { Log($"[CWP] 彈藥：{gun.Name} 剩 {s.Share * 100f:0}%，沒人有空送，砲手打完自己裝", Color.Orange); }
                return;
            }
            ChoreBoard.Ran(Begin(bot, gun.Item, gun.Name, gun.Gunner, s, null));
        }

        /// <summary>Loadout prunes Combat trips in peace. Only board preparations use the lease's own cancellation guard.</summary>
        internal static Cond RunnerCondition(bool preparing, bool leased) => preparing && leased ? Cond.None : Cond.Combat;

        /// <summary>
        /// The run: <paramref name="bot"/> brings one box of the loader's ammo to the slot most in need (a spent box in it
        /// taken out). <paramref name="lease"/>: the board's grant (2.22.7; the lease is the claim); null: the old pick,
        /// claimed as an errand. False: vanilla didn't keep the objective.
        /// </summary>
        private static bool Begin(Character bot, Item turret, string gunName, Character gunner, State s, BoardLease lease)
        {
            var loader = s.Loader;
            notes.Remove($"none:{turret.ID}");
            var manager = ManagerOf(bot);
            if (manager == null || !Config.IsManagedBot(bot) || loader == null || RunningTo(loader.Item) || AmmoStock.Servicing(loader.Item) ||
                manager.CurrentObjective is AIObjectiveCombat || Gunnery.IsGunner(bot) || Escort.HasActiveOrders(manager) ||
                Facts.Unavailable(bot) || (WorldState.IsCaregiver(bot) && Gunnery.SeriousPatient())) { return false; }
            // A lower-ranked fetch (restocking) waits; the game keeps one contain task per bot.
            var current = Executor.Trips.Active(manager, out var busy);
            if (current != null)
            {
                if (busy.Kind == GearKind.Dive || busy.Medical || Executor.Trips.PriorityFor(busy) >= RunPriority) { return false; }
                manager.Objectives.Remove(current);
                TaskSpawner.Forget(bot, current);
            }
            float low = Gunnery.Settings.LowAmmo;
            int slot = s.Slot;
            var objective = new AIObjectiveContainItem(bot, loader.ContainableItemIdentifiers, loader, manager)
            {
                ItemCount = 1,
                TargetSlot = slot,
                ConditionLevel = low,
                // GetItem compares raw condition, while ContainItem checks percent. Don't send the runner after a spent box.
                GetItemFetchPriority = item => item.ConditionPercentage >= low ? 1f : 0f,
                Equip = true,
                RemoveEmpty = true,
                // Only the spent box in the target slot makes room.
                RemoveExistingWhenNecessary = true,
                RemoveExistingPredicate = i => i.ConditionPercentage < low && loader.Inventory.GetItemAt(slot) == i,
                RemoveMax = 1,
                // Never robs another loader of the same kind.
                ignoredContainerIdentifiers = ImmutableHashSet.Create(loader.Item.Prefab.Identifier)
            };
            var condition = RunnerCondition(Mine.preparing, lease != null);
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Load, gunName, RunPriority, condition));
            if (!manager.Objectives.Contains(objective)) { return false; }
            var run = new Run { Bot = bot, Objective = objective, Loader = loader, Gun = gunName, Lease = lease, Preparation = condition == Cond.None };
            EntryFor(turret, gunName).Job.State = run; // 2.22.9 (K4, D-7.2): the run is the turret's job state
            if (lease == null)
            {
                // R36 kept jobswave2 2.22.10
                RosterSweep.Claim(bot, ErrandSource.TurretAmmo, turret.ID, $"送彈@{gunName}", "TurretAmmo", WorkClass.Support, loader.Item.CurrentHull, objective,
                    held: () => RunOf(turret) == run, lapse: () => run.Lapsed = true);
            }
            string who = gunner?.Name ?? "砲手";
            string duty = run.Preparation ? "戰備補彈" : $"{who} 繼續射擊";
            Log($"[CWP] 彈藥：{bot.Name} 送彈藥到 {gunName}（剩 {s.Share * 100f:0}%，船上備彈 {s.Spare}，{duty}）{(lease != null ? "（工作板）" : "")}", Color.LightBlue);
            ConsiderOrder(turret, run, underway: false);
            bool warnedEmpty = s.Empty;
            bool directAtStart = run.Relay?.Direct == true && !run.Relay.Closed;
            objective.ItemToContainFound += Picked;
            void Picked(Item box)
            {
                objective.ItemToContainFound -= Picked;
                run.PickedUp = true;
                if (RunOf(turret) != run || run.Lapsed || !Speech.HandoffBot(bot) || run.Relay?.Changed != true) { return; }
                if (!PreciousRounds.CarryingGood(bot, loader, box))
                {
                    if (!warnedEmpty && directAtStart) { TellRunner(bot, turret, gunName, s.Share); }
                    return;
                }
                if (TellGood(bot, turret, gunName)) { PreciousRounds.Reported(bot, box, low); }
            }
            if ((!directAtStart || s.Empty) && !TellRunner(bot, turret, gunName, s.Share) && (s.Empty || run.Relay == null))
            {
                Speech.Say(bot, Talk.Report, Topic.Ammo, $"我去幫{turret.Name}補彈藥！", "cwpammo", 15f, fresh: true);
            }
            return true;
        }

        /// <summary>2.22.7: a run's board lease, if still live, is let go (the run is over and out of the table, so its Ended finds nothing).</summary>
        private static void LetGo(Run run, string why)
        {
            var lease = run?.Lease;
            if (lease == null || !lease.Live) { return; }
            run.Lease = null;
            Leases.Release(lease, LeaseEnd.Released, why);
        }
    }
}
