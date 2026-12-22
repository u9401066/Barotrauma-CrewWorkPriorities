using Barotrauma;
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
    internal static partial class Teamwork
    {
        internal static Module Register() => new Module("協作")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Teamwork", Settings.Load) }
        };

        internal enum Kind { TakeOver, Supply, Stretcher, ClearPath, MedicSupply, AmmoShare, PlayerCare }
        private static readonly string[] KindNames = { "技能接手", "送料", "傷患後送", "清路", "醫療補給", "送彈匣", "玩家副手" };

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
            /// <summary>2.21: its Errand lease expired (the helper hasn't been at it for the class's limit): settled like a timed-out job.</summary>
            public bool Lapsed;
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
        private static readonly int[] done = new int[KindNames.Length], failed = new int[KindNames.Length];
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
            batteryAsked.Clear();
            ashoreNoted.Clear();
            Array.Clear(done, 0, done.Length);
            Array.Clear(failed, 0, failed.Length);
            clearRequests = 0;
            nextUpdate = 0;
            ResetBoard();
            ResetHelp();
        }

        /// <summary>Supplies and carrying: right after the bot's first task (below rescuing the downed and orders).</summary>
        internal static float SupplyPriority => Config.TopPriority - Config.Step * 0.5f;
        internal static float StretcherPriority => Math.Min(Config.TopPriority + 0.4f, AIObjectiveManager.LowestOrderPriority - 0.3f);

        /// <summary>
        /// 2.22.10.2 K3 (CHALLENGE-2 E7): the stretcher of a patient on a clock (AIObjectiveToBed.Critical): just above vanilla's
        /// rescue of the downed (PriorityRules: TopPriority + 0.75), Bands.BuddyAid's value at the default, below the executor's
        /// ceiling and the orders.
        /// </summary>
        internal static float CriticalCarryPriority => Math.Min(Config.TopPriority + 0.8f, AIObjectiveManager.LowestOrderPriority - 0.1f);
        internal static float TakeOverPriority => Config.TopPriority - Config.Step * 0.3f;

        internal static bool IsHelper(Character c) => jobs.Any(j => j.Helper == c);

        /// <summary>A supply handed to <paramref name="character"/> in the last few minutes.</summary>
        internal static bool Delivered(Item item, Character character) =>
            item != null && delivered.TryGetValue(item, out var d) && d.To == character && Timing.TotalTime - d.At < DeliveredHold;

        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (!Cadence.DueNow(ref nextUpdate, now, UpdateInterval)) { return; }
            Settle(now);
            if (!Settings.Enabled || Submarine.MainSub is not Submarine mainSub) { return; }
            if (Settings.TakeOver) { ScanTakeOver(mainSub, now); }
            if (Settings.Supply) { ScanSupply(mainSub, now); }
            if (Settings.Stretcher) { ScanStretcher(mainSub, now); }
            // 2.22.6 (§3.5): the resupply is a board job (Teamwork.Board.cs); 2.22.9 (D1, rescueboard retired): the old ScanMedic
            // is deleted, so with the board's jobs off nobody runs medicine to a medic (vanilla).
            if (Settings.AmmoShare && (WorldState.Boarded || WorldState.InCombat)) { ScanAmmo(mainSub, now); }
        }

        // ---------------- bookkeeping ----------------

        private static void Settle(double now)
        {
            foreach (var job in jobs.ToList())
            {
                var manager = (job.Helper?.AIController as HumanAIController)?.ObjectiveManager;
                bool running = manager != null && job.Helper.IsBot && WorldState.IsAvailable(job.Helper) &&
                    manager.Objectives.Contains(job.Objective) && !job.Objective.Abandon && !job.Objective.IsCompleted;
                if (running && now - job.Started < JobTimeout && !job.Lapsed) { continue; }
                if (job.Kind == Kind.Stretcher && job.Helper?.SelectedCharacter == job.Client) { job.Helper.DeselectCharacter(); }
                if (running) { job.Objective.Abandon = true; manager.Objectives.Remove(job.Objective); }
                jobs.Remove(job);
                bool ok = job.Objective.IsCompleted && !job.Objective.Abandon;
                // 2.22.10.2 K3 (CHALLENGE-2 E7): a carry that ended without bringing the patient is not done (CarryHanded).
                string notBrought = job.Kind == Kind.Stretcher ? CarryHanded(job.Objective as AIObjectiveToBed, job.Client, ok) : null;
                if (notBrought != null) { ok = false; }
                if (ok) { done[(int)job.Kind]++; } else { failed[(int)job.Kind]++; }
                if (ok && job.Kind is Kind.Supply or Kind.MedicSupply or Kind.AmmoShare or Kind.PlayerCare && job.Target != null)
                {
                    if (delivered.Count > 128) { delivered.Clear(); }
                    delivered[job.Target] = (job.Client, now);
                }
                // 2.22.10.2 K3: a hand-over whose recipient had no room put it in a cabinet there or at their feet (done, said so).
                string why = ok ? (job.Objective is AIObjectiveHandOver { SetDown: string setDown } ? $"完成（{setDown}）" : "完成") : notBrought != null ? notBrought : !running && now - job.Started >= JobTimeout ? "超時" :
                    manager == null || !WorldState.IsAvailable(job.Helper) ? "幫手無法行動" : "沒完成（被更急的事叫走或做不到）";
                Log.Line($"[CWP 協作] {KindNames[(int)job.Kind]}：{job.Helper?.Name} → {job.Client?.Name}（{job.What}）{why}", ok ? Color.LightGreen : Color.Orange);
            }
        }

        private static bool Busy(string key, double now) =>
            jobs.Any(j => j.Key == key) || (cooldown.TryGetValue(key, out double until) && now < until);

        /// <summary>
        /// Adds the helper's objective and records the job; <paramref name="board"/> (2.22.6): a board grant (the resupply job,
        /// the plan's Carry), whose lease is the board's, so no Errand claim.
        /// </summary>
        private static void Start(Kind kind, string key, Character helper, Character client, Item target, AIObjective objective, string what, double hold, double now,
            bool board = false)
        {
            var manager = ((HumanAIController)helper.AIController).ObjectiveManager;
            // V1 grant: board grants (helpboard on, the resupply job, the plan's Carry); the helpboard=false pick and Lending's CPR life-saver hand-over also start here (2.23)
            manager.AddObjective(objective);
            if (!manager.Objectives.Contains(objective)) { return; }
            var job = new Job { Kind = kind, Key = key, Helper = helper, Client = client, Target = target, Objective = objective, Started = now, What = what };
            jobs.Add(job);
            // 2.21: an Errand lease (one job per helper: the helper's id is the key). 2.22.6: not for a board grant. 2.22.9 (D1):
            // the medical errands' claim went with rescueboard; left are the non-medical kinds with <BoardFixes helpboard> off
            // (2.22.8 K4, D-8.18; Tier B, kept until 2.22.10) and the CPR runner's Help-granted run (RequestLifeSaver's Start
            // without board: the Help lease's run keeps its Errand claim, as at 2.22.8). 2.22.9 recheck 2 (r2b-2): the CPR
            // runner's direct run and the medic's resupply scan are gone (2.22.9 D1); neither reaches here any more.
            claimKind = kind;
            // R36 kept helpboard 2.23 (the non-medical kinds with helpboard off; the Help-granted CPR run claims too)
            if (!board) { RosterSweep.Claim(helper, ErrandSource.Teamwork, helper.ID, $"{KindNames[(int)kind]}@{client?.Name ?? what}", "Teamwork", WorkClass.Support,
                target?.CurrentHull ?? client?.CurrentHull, objective, held: () => jobs.Contains(job), lapse: () => job.Lapsed = true); }
            cooldown[key] = now + hold;
            if (cooldown.Count > 512) { foreach (var k in cooldown.Where(p => p.Value < now).Select(p => p.Key).ToList()) { cooldown.Remove(k); } }
        }

        /// <summary>
        /// The best free managed bot for a job at <paramref name="near"/>: available at home (aboard, or in our station while
        /// it is home: the crew helps across the dock), not tied to a player order,
        /// an escort job or a turret post, not already helping, and doing nothing it ranks at <paramref name="priority"/> or
        /// higher; then lowest <paramref name="cost"/> (distance by default, climbing counts double). <paramref name="cls"/>:
        /// the work's class for the roster; Life work (the life-saver, a stretcher out of a deadly room) gets the life
        /// floor's second pass: a tethered bot goes when nobody else passes this whole test (and hands its tether back,
        /// unless only <paramref name="looking"/>).
        /// </summary>
        private static Character PickHelper(Vector2 near, float priority, Func<Character, bool> accept, Func<Character, float> cost = null, Character except = null,
            WorkClass cls = WorkClass.Support, bool looking = false)
        {
            // 2.21: the common part through the roster, the job's room as the site (beyond a tethered bot's leash: not it).
            var need = new FreeNeed(WorkKind.Errand, cls, priority, Hull.FindHull(near, null, useWorldCoordinates: true), FreeFlags.MainSub,
                FreeClaims.Unfit | FreeClaims.Helper | FreeClaims.Post | FreeClaims.Rescuer);
            // R36 kept helpboard 2.23
            return RosterSweep.PickWithFloor(need, "Teamwork.PickHelper", n => PickHelper(near, priority, accept, cost, except, n), looking);
        }

        /// <summary>One pass of the helper's pick with this need.</summary>
        private static Character PickHelper(Vector2 near, float priority, Func<Character, bool> accept, Func<Character, float> cost, Character except, FreeNeed need)
        {
            Character best = null;
            float bestCost = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == except || !c.IsBot || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                // 2.22.9 (D1): the roster's verdict alone (its Unfit, Helper, Post and Rescuer claims and the busy-above rank are
                // the 2.20.7 expression's parts; that expression decided only with the board off, which is vanilla now).
                if (!RosterSweep.Free(c, need, "Teamwork.PickHelper")) { continue; }
                if (c.CurrentHull == null || !HomeScope.IsAtHome(c) || !WorldState.HasHands(c, both: false) || manager.CurrentOrder != null) { continue; }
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

        public static string Summary()
        {
            if (!Settings.Enabled) { return "協作：關閉"; }
            string running = jobs.Count == 0 ? "沒有進行中" : string.Join("、", jobs.Select(j => $"{KindNames[(int)j.Kind]} {j.Helper?.Name}→{j.Client?.Name}"));
            string totals = string.Join("、", Enumerable.Range(0, KindNames.Length).Where(i => done[i] + failed[i] > 0).Select(i => $"{KindNames[i]} {done[i]}/{done[i] + failed[i]}")
                .Concat(clearRequests > 0 ? new[] { $"清路 {clearRequests} 次" } : Array.Empty<string>()));
            return $"協作：{running}{(totals.Length > 0 ? $"｜本回合（完成/次數）{totals}" : "")}";
        }
    }
}
