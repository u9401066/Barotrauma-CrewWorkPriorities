using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 協作 (crew teamwork). Vanilla bots each pick their own work; nobody looks at what a crewmate is struggling with.
    /// This is the crew-wide layer where one bot sees another's trouble and steps in — one helper per need, the
    /// nearest free one, logged as "A → B" and said on the radio:
    /// - 技能接手 (specialist takeover): a crewmate repairing a device it is bad at (slow, and a failed attempt can
    ///   shock it or damage the device) is relieved by a free crewmate who is clearly better at it. Vanilla only lets one
    ///   repair a device at a time and the weaker one steps back when the better one starts;
    /// - 送料 (supply run): a welder at a leak whose fuel is running out, or a diver at work whose tank is, with no spare
    ///   on them, gets one brought by a free crewmate, instead of walking to the cabinet and back;
    /// - 傷患後送 (stretcher): a downed crewmate or passenger whose medic is busy with another patient or far away is
    ///   carried by a free crewmate to the medic (or the medbay, or out of a flooding/burning room), so treatment
    ///   starts sooner;
    /// - 清路 (clear the path): a bot stuck behind something lying in the way that it can't pick up itself (hands full,
    ///   too heavy for its free slots) gets a crewmate who carries it off (the radio call for help used to go unanswered);
    /// - 醫療補給 (medic resupply): the medic (or acting medic) with patients waiting and no medicine on them gets some
    ///   brought from the cabinets, and keeps treating instead of walking to the medbay and back;
    /// - 送彈匣 (ammo for an empty gun): a crewmate fighting boarders with an empty gun and no spare gets a magazine
    ///   brought by a crewmate who isn't fighting.
    /// A helper is only taken from work it ranks lower; one pulled away by something more urgent is released and the
    /// need may be picked up by someone else. The same need isn't served twice within its cooldown.
    /// </summary>
    internal static class Teamwork
    {
        /// <summary>&lt;Teamwork&gt;: which kinds of help the crew gives each other.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool TakeOver = true;
            public static bool Supply = true;
            public static bool Stretcher = true;
            public static bool ClearPath = true;
            public static bool MedicSupply = true;
            public static bool AmmoShare = true;
            /// <summary>Takeover: the helper's chance of success must be at least this much higher (0..1).</summary>
            public static float SkillGap = 0.25f;
            /// <summary>How far a helper may be (pixels; set in metres).</summary>
            public static float Range = 3000f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                TakeOver = r.Bool("takeover", true);
                Supply = r.Bool("supply", true);
                Stretcher = r.Bool("stretcher", true);
                ClearPath = r.Bool("clearpath", true);
                MedicSupply = r.Bool("medicsupply", true);
                AmmoShare = r.Bool("ammoshare", true);
                SkillGap = r.Float("skillgap", 25f, 5f, 80f) / 100f;
                Range = r.Float("range", 30f, 5f, 100f) * 100f;
            }
        }

        internal enum Kind { TakeOver, Supply, Stretcher, ClearPath, MedicSupply, AmmoShare }
        private static readonly string[] KindNames = { "技能接手", "送料", "傷患後送", "清路", "醫療補給", "送彈匣" };

        private sealed class Job
        {
            public Kind Kind;
            public string Key;
            public Character Helper;
            public Character Client;
            public Item Target;
            public AIObjective Objective;
            public double Started;
            public string What;
        }

        private const double UpdateInterval = 2.0;
        private const double JobTimeout = 150.0;
        private const double TakeOverCooldown = 120.0;
        private const double SupplyCooldown = 90.0;
        private const double StretcherCooldown = 45.0;
        private const float GoodEnough = 0.6f;
        private const float LowFuel = 25f;
        private const float LowTank = 30f;
        /// <summary>A free medic this close to a downed patient gets there soon enough: no stretcher.</summary>
        private const float MedicNear = 1200f;

        private static readonly List<Job> jobs = new List<Job>();
        private static readonly Dictionary<string, double> cooldown = new Dictionary<string, double>();
        private static readonly int[] done = new int[6], failed = new int[6];
        /// <summary>Path clearing is tracked by the floor sweep (the carrying itself): only the requests are counted here.</summary>
        private static int clearRequests;
        private const double ClearCooldown = 60.0;
        private const double MedicCooldown = 120.0;
        private const double AmmoCooldown = 45.0;
        /// <summary>A patient worth the medic's time: below this share of vitality, or bleeding.</summary>
        private const float PatientVitality = 0.8f;
        private const float PatientBleeding = 5f;
        /// <summary>Supplies handed over: the recipient keeps them for a while (not tidied away as spares).</summary>
        private static readonly Dictionary<Item, (Character To, double At)> delivered = new Dictionary<Item, (Character, double)>();
        private const double DeliveredHold = 300.0;
        private static double nextUpdate;

        public static void Reset()
        {
            jobs.Clear();
            cooldown.Clear();
            delivered.Clear();
            Array.Clear(done, 0, done.Length);
            Array.Clear(failed, 0, failed.Length);
            clearRequests = 0;
            nextUpdate = 0;
        }

        /// <summary>Supplies and carrying: right after the bot's first task (below rescuing the downed and orders).</summary>
        internal static float SupplyPriority => Config.TopPriority - Config.Step * 0.5f;
        internal static float StretcherPriority => Math.Min(Config.TopPriority + 0.4f, AIObjectiveManager.LowestOrderPriority - 0.3f);
        internal static float TakeOverPriority => Config.TopPriority - Config.Step * 0.3f;

        internal static bool IsHelper(Character c) => jobs.Any(j => j.Helper == c);

        /// <summary>A supply handed to <paramref name="character"/> in the last few minutes.</summary>
        internal static bool Delivered(Item item, Character character) =>
            item != null && delivered.TryGetValue(item, out var d) && d.To == character && Timing.TotalTime - d.At < DeliveredHold;

        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            Settle(now);
            if (!Settings.Enabled || Submarine.MainSub is not Submarine mainSub) { return; }
            if (Settings.TakeOver) { ScanTakeOver(mainSub, now); }
            if (Settings.Supply) { ScanSupply(mainSub, now); }
            if (Settings.Stretcher) { ScanStretcher(mainSub, now); }
            if (Settings.MedicSupply) { ScanMedic(mainSub, now); }
            if (Settings.AmmoShare && (WorldState.Boarded || WorldState.InCombat)) { ScanAmmo(mainSub, now); }
        }

        // ---------------- 清路 ----------------

        /// <summary>
        /// From <see cref="SelfRescue"/>: <paramref name="stuck"/> can't carry off <paramref name="item"/> lying in its way.
        /// The nearest free crewmate with both hands free comes and does it. Returns what was started, or null.
        /// </summary>
        internal static string RequestClear(Character stuck, Item item)
        {
            if (!Settings.Enabled || !Settings.ClearPath || item == null || !Config.IsAuthority) { return null; }
            double now = Timing.TotalTime;
            string key = $"clear:{item.ID}";
            if (Busy(key, now)) { return $"{item.Name} 擋路，已經請人來搬"; }
            var helper = PickHelper(item.WorldPosition, FloorSweep.Settings.Priority + 1f, c => WorldState.HasHands(c, both: true), except: stuck);
            if (helper == null) { return null; }
            string started = FloorSweep.Clear(helper, item, now);
            if (started == null) { return null; }
            cooldown[key] = now + ClearCooldown;
            clearRequests++;
            DebugConsole.NewMessage($"[CWP 協作] 清路：{stuck.Name} 卡在 {Room(stuck)}，自己搬不動 {item.Name} → {helper.Name} 來搬開", Color.LightBlue);
            Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{stuck.DisplayName}，擋路的{item.Name}我來搬。", $"cwpclear{item.ID}", 60f, fresh: true);
            return $"自己搬不動 {item.Name}（手上有東西或放不下）→ 請 {helper.Name} 來搬開";
        }

        // ---------------- 醫療補給 ----------------

        private static bool NeedsCare(Character p) =>
            !p.Removed && !p.IsDead && p.IsHuman && (p.Vitality < p.MaxVitality * PatientVitality || p.Bleeding > PatientBleeding);

        private static void ScanMedic(Submarine mainSub, double now)
        {
            var patients = Character.CharacterList.Where(p => (p.IsOnPlayerTeam || Passengers.IsPassenger(p)) && WorldState.IsInside(p, mainSub) && NeedsCare(p)).ToList();
            if (patients.Count == 0) { return; }
            foreach (var medic in Caregivers())
            {
                if (!Config.IsManagedBot(medic) || !WorldState.IsInside(medic, mainSub) || medic.Inventory == null || IsHelper(medic)) { continue; }
                // The medic hurt as well doesn't count itself; somebody else must need it.
                if (!patients.Any(p => p != medic)) { continue; }
                if (Carries(medic, i => ItemCatalog.Of(i)?.IsMedicine == true && i.Condition > 0f)) { continue; }
                if (TrySupply(medic, $"medic:{medic.ID}", i => ItemCatalog.Of(i) is ItemFacts info && info.IsMedicine && i.Condition > 0f && Treating(info),
                    "醫療用品", "身上沒有藥了，傷患還在等", now, Kind.MedicSupply, MedicCooldown)) { return; }
            }
        }

        /// <summary>Medicine for the usual wounds (bleeding, injuries, burns), not an antidote nobody needs.</summary>
        private static bool Treating(ItemFacts info) =>
            info.Treats.TryGetValue("bleeding".ToIdentifier(), out float b) && b > 0f ||
            info.Treats.TryGetValue("damage".ToIdentifier(), out float d) && d > 0f ||
            info.Treats.TryGetValue("burn".ToIdentifier(), out float u) && u > 0f;

        // ---------------- 送彈匣 ----------------

        private static void ScanAmmo(Submarine mainSub, double now)
        {
            foreach (var fighter in Character.CharacterList)
            {
                if (!fighter.IsBot || !Config.IsManagedBot(fighter) || !WorldState.IsAvailable(fighter) || !WorldState.IsInside(fighter, mainSub)) { continue; }
                if (fighter.AIController is not HumanAIController ai || ai.ObjectiveManager.CurrentObjective is not AIObjectiveCombat || IsHelper(fighter)) { continue; }
                var weapon = fighter.HeldItems.FirstOrDefault(Weapons.IsWeapon);
                var info = Weapons.Get(weapon);
                if (weapon == null || info == null || info.Ammo.Length == 0) { continue; }
                if (Armory.LoadedAmmo(weapon, info) > 0f || Armory.SpareAmmo(fighter, info) > 0f) { continue; }
                if (TrySupply(fighter, $"ammo:{fighter.ID}", i => Weapons.IsUsableAmmoFor(i, info) && !Armory.InsideWeapon(i),
                    $"{weapon.Name} 的彈藥", $"{weapon.Name}打空了", now, Kind.AmmoShare, AmmoCooldown)) { return; }
            }
        }

        // ---------------- bookkeeping ----------------

        private static void Settle(double now)
        {
            foreach (var job in jobs.ToList())
            {
                var manager = (job.Helper?.AIController as HumanAIController)?.ObjectiveManager;
                bool running = manager != null && job.Helper.IsBot && WorldState.IsAvailable(job.Helper) &&
                    manager.Objectives.Contains(job.Objective) && !job.Objective.Abandon && !job.Objective.IsCompleted;
                if (running && now - job.Started < JobTimeout) { continue; }
                if (job.Kind == Kind.Stretcher && job.Helper?.SelectedCharacter == job.Client) { job.Helper.DeselectCharacter(); }
                if (running) { job.Objective.Abandon = true; manager.Objectives.Remove(job.Objective); }
                jobs.Remove(job);
                bool ok = job.Objective.IsCompleted && !job.Objective.Abandon;
                if (ok) { done[(int)job.Kind]++; } else { failed[(int)job.Kind]++; }
                if (ok && job.Kind is Kind.Supply or Kind.MedicSupply or Kind.AmmoShare && job.Target != null)
                {
                    if (delivered.Count > 128) { delivered.Clear(); }
                    delivered[job.Target] = (job.Client, now);
                }
                string why = ok ? "完成" : !running && now - job.Started >= JobTimeout ? "超時" : manager == null || !WorldState.IsAvailable(job.Helper) ? "幫手無法行動" : "沒完成（被更急的事叫走或做不到）";
                DebugConsole.NewMessage($"[CWP 協作] {KindNames[(int)job.Kind]}：{job.Helper?.Name} → {job.Client?.Name}（{job.What}）{why}", ok ? Color.LightGreen : Color.Orange);
            }
        }

        private static bool Busy(string key, double now) =>
            jobs.Any(j => j.Key == key) || (cooldown.TryGetValue(key, out double until) && now < until);

        private static void Start(Kind kind, string key, Character helper, Character client, Item target, AIObjective objective, string what, double hold, double now)
        {
            var manager = ((HumanAIController)helper.AIController).ObjectiveManager;
            manager.AddObjective(objective);
            if (!manager.Objectives.Contains(objective)) { return; }
            jobs.Add(new Job { Kind = kind, Key = key, Helper = helper, Client = client, Target = target, Objective = objective, Started = now, What = what });
            cooldown[key] = now + hold;
            if (cooldown.Count > 512) { foreach (var k in cooldown.Where(p => p.Value < now).Select(p => p.Key).ToList()) { cooldown.Remove(k); } }
        }

        /// <summary>
        /// The best free managed bot for a job at <paramref name="near"/>: available aboard, not tied to a player order,
        /// an escort job or a turret post, not already helping, and doing nothing it ranks at <paramref name="priority"/> or
        /// higher; then lowest <paramref name="cost"/> (distance by default, climbing counts double).
        /// </summary>
        private static Character PickHelper(Vector2 near, float priority, Func<Character, bool> accept, Func<Character, float> cost = null, Character except = null)
        {
            Character best = null;
            float bestCost = float.MaxValue;
            var mainSub = Submarine.MainSub;
            foreach (var c in Character.CharacterList)
            {
                if (c == except || !c.IsBot || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || c.CurrentHull == null || !WorldState.IsInside(c, mainSub)) { continue; }
                if (c.AIController is not HumanAIController ai || IsHelper(c) || Gunnery.HoldsPost(c) || OutsideRescue.IsRescuer(c) || !WorldState.HasHands(c, both: false)) { continue; }
                var manager = ai.ObjectiveManager;
                if (manager.CurrentOrder != null || Escort.HasActiveOrders(manager)) { continue; }
                var current = manager.CurrentObjective;
                if (current != null && current is not AIObjectiveIdle && current.Priority >= priority) { continue; }
                if (accept != null && !accept(c)) { continue; }
                float d = Distance(c.WorldPosition, near);
                if (d > Settings.Range) { continue; }
                float score = cost?.Invoke(c) ?? d;
                if (score < bestCost)
                {
                    bestCost = score;
                    best = c;
                }
            }
            return best;
        }

        private static float Distance(Vector2 a, Vector2 b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) * 2f;

        private static string Room(Character c) => c?.CurrentHull?.DisplayName?.Value ?? "?";

        // ---------------- 技能接手 ----------------

        private static void ScanTakeOver(Submarine mainSub, double now)
        {
            foreach (var item in Item.RepairableItems)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine)) { continue; }
                foreach (var r in item.Repairables)
                {
                    if (r.CurrentFixer is not Character fixer || !fixer.IsBot || !fixer.IsOnPlayerTeam || r.CurrentFixerAction != Repairable.FixActions.Repair) { continue; }
                    float mine = r.DegreeOfSuccess(fixer);
                    if (mine >= GoodEnough) { continue; }
                    string key = $"takeover:{item.ID}";
                    if (Busy(key, now)) { continue; }
                    var helper = PickHelper(item.WorldPosition, TakeOverPriority,
                        c => r.DegreeOfSuccess(c) >= Math.Max(mine + Settings.SkillGap, GoodEnough) && !Fixing(c),
                        c => Distance(c.WorldPosition, item.WorldPosition) - r.DegreeOfSuccess(c) * 1000f, except: fixer);
                    if (helper == null) { continue; }
                    var manager = ((HumanAIController)helper.AIController).ObjectiveManager;
                    var objective = new AIObjectiveCrewRepair(helper, manager, item, TakeOverPriority);
                    float theirs = r.DegreeOfSuccess(helper);
                    Start(Kind.TakeOver, key, helper, fixer, item, objective, item.Name, TakeOverCooldown, now);
                    DebugConsole.NewMessage($"[CWP 協作] 技能接手：{fixer.Name} 在修 {item.Name}（成功率 {mine:P0}）→ {helper.Name}（{theirs:P0}）去接手", Color.LightBlue);
                    Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{fixer.DisplayName}，{item.Name}我比較熟，我來修，你去忙別的。", $"cwptakeover{item.ID}", 120f, fresh: true);
                    return;
                }
            }
        }

        private static bool Fixing(Character c) => c.SelectedItem?.Repairables.Any(r => r.CurrentFixer == c) == true;

        // ---------------- 送料 ----------------

        private static void ScanSupply(Submarine mainSub, double now)
        {
            foreach (var worker in Character.CharacterList)
            {
                if (!worker.IsBot || !Config.IsManagedBot(worker) || !WorldState.IsAvailable(worker) || !WorldState.IsInside(worker, mainSub)) { continue; }
                if (worker.AIController is not HumanAIController ai || worker.Inventory == null || IsHelper(worker)) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                if (current is AIObjectiveFixLeaks && WeldingFuelLow(worker, out float fuel))
                {
                    if (TrySupply(worker, $"supply:fuel:{worker.ID}", i => ItemCatalog.Of(i)?.WeldingFuel == true && i.ConditionPercentage >= 50f,
                        $"焊槍燃料（剩 {fuel:0}%）", "焊槍快沒燃料了", now)) { return; }
                }
                if (current != null && current is not AIObjectiveIdle && current is not AIObjectiveFindDivingGear && current is not AIObjectiveFindSafety &&
                    worker.AnimController.HeadInWater && DivingGear.WornDivingGear(worker, out float tank) != null && tank < LowTank && !Carries(worker, i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= 50f && !DivingGear.IsDivingGear(i.Container)))
                {
                    if (TrySupply(worker, $"supply:tank:{worker.ID}", i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= 80f && !DivingGear.IsDivingGear(i.Container),
                        $"氧氣瓶（剩 {tank:0}%）", "氧氣快沒了", now)) { return; }
                }
            }
        }

        private static bool WeldingFuelLow(Character worker, out float fuel)
        {
            fuel = 100f;
            var tool = worker.HeldItems.FirstOrDefault(i => i.HasTag("weldingequipment".ToIdentifier()));
            if (tool?.OwnInventory == null) { return false; }
            var tank = tool.OwnInventory.AllItems.FirstOrDefault(i => ItemCatalog.Of(i)?.WeldingFuel == true);
            fuel = tank?.ConditionPercentage ?? 0f;
            if (fuel > LowFuel) { return false; }
            return !Carries(worker, i => ItemCatalog.Of(i)?.WeldingFuel == true && i.Container != tool && i.ConditionPercentage > 10f);
        }

        private static bool Carries(Character c, Func<Item, bool> match) => c.Inventory.FindItem(i => match(i), recursive: true) != null;

        private static bool TrySupply(Character worker, string key, Func<Item, bool> match, string what, string because, double now,
            Kind kind = Kind.Supply, double hold = SupplyCooldown)
        {
            if (Busy(key, now)) { return false; }
            // The spare nearest to the worker that nobody holds (not mission cargo).
            Item spare = null;
            float best = float.MaxValue;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Illegitimate || !WorldState.IsCrewSub(item.Submarine) || item.CurrentHull == null || !match(item)) { continue; }
                if (item.GetRootInventoryOwner() is Character || !TaskSpawner.IsRestockSource(item, worker)) { continue; }
                float d = Distance(item.WorldPosition, worker.WorldPosition);
                if (d < best)
                {
                    best = d;
                    spare = item;
                }
            }
            if (spare == null) { return false; }
            var helper = PickHelper(spare.WorldPosition, SupplyPriority, c => !Carries(c, i => i == spare) && spare.IsInteractable(c), except: worker);
            if (helper == null) { return false; }
            var manager = ((HumanAIController)helper.AIController).ObjectiveManager;
            var objective = new AIObjectiveHandOver(helper, manager, spare, worker, SupplyPriority);
            Start(kind, key, helper, worker, spare, objective, what, hold, now);
            DebugConsole.NewMessage($"[CWP 協作] {KindNames[(int)kind]}：{worker.Name} {because}（{Room(worker)}）→ {helper.Name} 拿 {spare.Name} 送過去", Color.LightBlue);
            Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{worker.DisplayName}，{because}，我拿{spare.Name}過去給你，你繼續做。", $"cwpsupply{worker.ID}", 60f, fresh: true);
            return true;
        }

        // ---------------- 傷患後送 ----------------

        private static void ScanStretcher(Submarine mainSub, double now)
        {
            if (WorldState.Boarded) { return; }
            foreach (var patient in Character.CharacterList)
            {
                if (patient.Removed || patient.IsDead || !patient.IsIncapacitated || !patient.IsHuman) { continue; }
                if (!(patient.IsOnPlayerTeam || Passengers.IsPassenger(patient)) || patient.CurrentHull == null || !WorldState.IsInside(patient, mainSub)) { continue; }
                if (patient.SelectedBy != null) { continue; }
                string key = $"stretcher:{patient.ID}";
                if (Busy(key, now)) { continue; }
                if (BeingTreated(patient, null) || Caregivers().Any(m => Vector2.Distance(m.WorldPosition, patient.WorldPosition) < 300f)) { continue; }
                var destination = Destination(patient, out string why);
                if (destination == null || destination == patient.CurrentHull) { continue; }
                var helper = PickHelper(patient.WorldPosition, StretcherPriority, c => !WorldState.IsCaregiver(c) && WorldState.HasHands(c, both: true), except: patient);
                if (helper == null) { continue; }
                var manager = ((HumanAIController)helper.AIController).ObjectiveManager;
                var objective = new AIObjectiveStretcher(helper, manager, patient, destination, StretcherPriority);
                string to = destination.DisplayName?.Value ?? "?";
                Start(Kind.Stretcher, key, helper, patient, null, objective, $"{Room(patient)} → {to}", StretcherCooldown, now);
                DebugConsole.NewMessage($"[CWP 協作] 傷患後送：{patient.Name} 倒在 {Room(patient)}（{why}）→ {helper.Name} 把人拖到 {to}", Color.LightBlue);
                Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{patient.DisplayName}倒下了，我把人拖去{to}。", $"cwpstretcher{patient.ID}", 60f, fresh: true);
                return;
            }
        }

        /// <summary>Some bot (not <paramref name="except"/>) is treating the patient (a medic, or a first-aider fetching medicine).</summary>
        internal static bool BeingTreated(Character patient, Character except, float within = float.MaxValue) =>
            Character.CharacterList.Any(c => c != except && c != patient && c.IsBot && c.AIController is HumanAIController ai &&
                WorldState.RescueTarget(ai) == patient && Vector2.Distance(c.WorldPosition, patient.WorldPosition) < within);

        private static IEnumerable<Character> Caregivers() =>
            Character.CharacterList.Where(c => c.IsBot && WorldState.IsCaregiver(c) && WorldState.IsAvailable(c) && c.AIController is HumanAIController);

        /// <summary>
        /// Where the downed patient should go: out of a room that is killing them; to the medic busy with someone else;
        /// to the medbay when no medic is free nearby. Null: stay (the medic is coming, or there's nowhere better).
        /// </summary>
        private static Hull Destination(Character patient, out string why)
        {
            why = null;
            var here = patient.CurrentHull;
            bool deadly = !Safe(here);
            var free = Caregivers().Where(m => WorldState.RescueTarget((HumanAIController)m.AIController) == null).ToList();
            bool medicComing = free.Any(m => Vector2.Distance(m.WorldPosition, patient.WorldPosition) < MedicNear);
            if (!deadly && medicComing) { return null; }
            // The medic is treating someone else: bring the patient there (a treatment station).
            var busy = Caregivers().Select(m => (m, WorldState.RescueTarget((HumanAIController)m.AIController))).FirstOrDefault(x => x.Item2 != null && x.Item2 != patient).m;
            if (busy?.CurrentHull != null && busy.CurrentHull != here && Safe(busy.CurrentHull) && WorldState.IsCrewSub(busy.CurrentHull.Submarine))
            {
                why = $"醫師 {busy.Name} 正在 {busy.CurrentHull.DisplayName?.Value} 治療別人";
                return busy.CurrentHull;
            }
            var medbay = Storage.MedicalHull(patient.WorldPosition);
            if (medbay != null && medbay != here && Safe(medbay) && (deadly || free.Count == 0 || !medicComing))
            {
                why = deadly ? "這裡會要命" : free.Count == 0 ? "醫師都在忙" : "醫師離得遠";
                return medbay;
            }
            if (deadly)
            {
                why = "這裡會要命";
                return Hull.HullList.Where(h => h != here && WorldState.IsCrewSub(h.Submarine) && Safe(h) && OutsideRescue.Settled(h))
                    .OrderBy(h => Vector2.DistanceSquared(h.WorldPosition, patient.WorldPosition)).FirstOrDefault();
            }
            return null;
        }

        /// <summary>No fire, breathable, not flooding, no known intruder.</summary>
        internal static bool Safe(Hull hull) =>
            hull != null && hull.FireSources.Count == 0 && hull.WaterPercentage < 40f && hull.OxygenPercentage > 30f && hull.LethalPressure <= 0f &&
            !WorldState.Intruders.Any(e => (e.CurrentHull ?? e.AnimController?.CurrentHull) == hull);

        public static string Summary()
        {
            if (!Settings.Enabled) { return "協作：關閉"; }
            string running = jobs.Count == 0 ? "沒有進行中" : string.Join("、", jobs.Select(j => $"{KindNames[(int)j.Kind]} {j.Helper?.Name}→{j.Client?.Name}"));
            string totals = string.Join("、", Enumerable.Range(0, KindNames.Length).Where(i => done[i] + failed[i] > 0).Select(i => $"{KindNames[i]} {done[i]}/{done[i] + failed[i]}")
                .Concat(clearRequests > 0 ? new[] { $"清路 {clearRequests} 次" } : Array.Empty<string>()));
            return $"協作：{running}{(totals.Length > 0 ? $"｜本回合（完成/次數）{totals}" : "")}";
        }
    }

    /// <summary>Repairs one device (a specialist taking over from a crewmate), at a fixed priority.</summary>
    internal sealed class AIObjectiveCrewRepair : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp crew repair".ToIdentifier();
        public override bool AllowInAnySub => true;

        private readonly Item target;
        private readonly float priority;
        private AIObjectiveRepairItem repair;
        private bool finished;

        public AIObjectiveCrewRepair(Character character, AIObjectiveManager objectiveManager, Item target, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.target = target;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            if (!finished && (target == null || target.Removed || (!target.Repairables.Any(r => r.IsBelowRepairThreshold) && target.ConditionPercentage >= 99f && repair == null)))
            {
                finished = true;
                IsCompleted = true;
            }
            Priority = finished ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            TryAddSubObjective(ref repair,
                () => new AIObjectiveRepairItem(character, target, objectiveManager, 1f, isPriority: true),
                onCompleted: () => { finished = true; IsCompleted = true; },
                onAbandon: () => { finished = true; Abandon = true; });
        }

        public override void Reset()
        {
            base.Reset();
            repair = null;
        }
    }

    /// <summary>Drags a downed crewmate (or passenger) to a room where they get treated sooner, then lets go.</summary>
    internal sealed class AIObjectiveStretcher : AIObjective
    {
        private const int MaxLostGrips = 4;
        private const int MaxGoToFailures = 3;
        private const double RetryDelay = 1.5;

        public override Identifier Identifier { get; set; } = "cwp stretcher".ToIdentifier();
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;

        public readonly Character Patient;
        private const double ArrivedLimit = 6.0;

        private readonly Hull destination;
        /// <summary>A path node near the middle of the room: dragged there, the patient ends up inside, not in the doorway.</summary>
        private readonly ISpatialEntity deepPoint;
        private readonly float priority;
        private AIObjectiveGoTo goTo;
        private bool finished, wasHolding;
        private int lostGrips, goToFailures;
        private double nextGoTo, arrivedAt = double.NaN;

        public AIObjectiveStretcher(Character character, AIObjectiveManager objectiveManager, Character patient, Hull destination, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
            this.destination = destination;
            this.priority = priority;
            deepPoint = WayPoint.WayPointList
                .Where(w => w.CurrentHull == destination && w.SpawnType == SpawnType.Path)
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, destination.WorldPosition))
                .FirstOrDefault() ?? (ISpatialEntity)destination;
        }

        public override float GetPriority()
        {
            if (!finished)
            {
                if (Patient == null || Patient.Removed || Patient.IsDead) { Finish(false); }
                // Back on their feet, or someone else (the medic) took hold of them.
                else if (!Patient.IsIncapacitated) { Finish(true); }
                else if (Patient.SelectedBy != null && Patient.SelectedBy != character) { Finish(true); }
                // The medic got here: vanilla first aid won't touch a patient someone is holding.
                else if (Teamwork.BeingTreated(Patient, character, 300f)) { Finish(true); }
                else if (!Teamwork.Safe(destination) && character.SelectedCharacter == Patient) { Finish(false); }
            }
            Priority = finished ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            double now = Timing.TotalTime;
            bool holding = character.SelectedCharacter == Patient;
            if (wasHolding && !holding && ++lostGrips > MaxLostGrips)
            {
                Finish(false);
                return;
            }
            wasHolding = holding;
            if (holding && Patient.CurrentHull == destination)
            {
                character.DeselectCharacter();
                DebugConsole.NewMessage($"[CWP 協作] 傷患後送：{character.Name} 把 {Patient.Name} 拖到 {destination.DisplayName?.Value} 了", Color.LightGreen);
                Finish(true);
                return;
            }
            if (holding && !double.IsNaN(arrivedAt) && now - arrivedAt > ArrivedLimit)
            {
                // At the spot but the patient won't come through (stuck in a doorway): where they are is fine if it's safe.
                Finish(Teamwork.Safe(Patient.CurrentHull));
                return;
            }
            var target = holding ? deepPoint : Patient;
            if (goTo != null && goTo.Target != target) { RemoveSubObjective(ref goTo); }
            if (!holding && character.CanInteractWith(Patient))
            {
                RemoveSubObjective(ref goTo);
                character.SelectCharacter(Patient);
                wasHolding = true;
                return;
            }
            if (now < nextGoTo) { return; }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f,
                    minimumCloseEnoughDistance: holding ? 120f : 90f)
                {
                    SpeakIfFails = false,
                    IsFollowOrder = !holding
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref goTo);
                    if (character.SelectedCharacter == Patient && double.IsNaN(arrivedAt)) { arrivedAt = Timing.TotalTime; }
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    nextGoTo = Timing.TotalTime + RetryDelay;
                    if (++goToFailures >= MaxGoToFailures) { Finish(false); }
                });
        }

        private void LetGo()
        {
            if (character.SelectedCharacter == Patient) { character.DeselectCharacter(); }
        }

        // Pulled away (an order, a fight, diving gear), abandoned or done: never walk off still dragging the patient.
        public override void OnDeselected()
        {
            LetGo();
            wasHolding = false;
            arrivedAt = double.NaN;
            base.OnDeselected();
        }

        public override void OnAbandon()
        {
            LetGo();
            base.OnAbandon();
        }

        public override void OnCompleted()
        {
            LetGo();
            base.OnCompleted();
        }

        private void Finish(bool success)
        {
            if (finished) { return; }
            finished = true;
            LetGo();
            if (success) { IsCompleted = true; }
            else { Abandon = true; }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
