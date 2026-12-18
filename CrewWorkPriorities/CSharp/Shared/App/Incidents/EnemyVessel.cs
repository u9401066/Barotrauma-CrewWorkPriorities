// 2.22.2 K3 (SPEC-2.22.2-ADDENDUM §19.3, §19.4). The enemy vessel's source for the incident book (IncidentBook.Sources =
// Feed, wired in C0; the signature is frozen) and the reactions K3 owns: the boarding and extraction offers (Boarding.Publish,
// Extract.Publish), their release while the vessel fires, and the firing turrets for the gunners (TurretFirst). The book
// itself (IncidentBook, IncidentRules, IncidentMachine) is frozen (C0, integrator).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The enemy vessel as an incident (§19.3): every enemy sub (Sides.IsEnemyVessel) within &lt;IncidentFixes range&gt; is
    /// reported to the incident book once a second with its signals; a run begins when a turret on it launched or the crew
    /// knows of an able hostile aboard. Each change of state gets a line with its reason, and the round report its times.
    /// </summary>
    internal static partial class EnemyVessel
    {
        /// <summary>The kind every run here is of.</summary>
        private const IncidentKind Kind = IncidentKind.EnemyVessel;
        /// <summary>The journal tag of the reason lines (the book's own lines use it too).</summary>
        internal const string Tag = "事故";

        /// <summary>The vessels seen this round, by sub id.</summary>
        private static readonly Dictionary<int, Vessel> vessels = new Dictionary<int, Vessel>();
        /// <summary>The vessels whose post-battle phase its owner said is done (K4 calls <see cref="Finish"/>).</summary>
        private static readonly HashSet<int> done = new HashSet<int>();
        /// <summary>Scratch: the leases released while their vessel fires.</summary>
        private static readonly List<BoardLease> releasing = new List<BoardLease>();
        /// <summary>Seconds from a run's start to its first Contained (the round report).</summary>
        private static readonly List<double> toContained = new List<double>();
        /// <summary>Seconds from a run's start to its first Closed (the round report).</summary>
        private static readonly List<double> toCleared = new List<double>();
        /// <summary>The tick counter (a vessel not seen this tick is gone).</summary>
        private static long tick;
        /// <summary>Runs begun this round.</summary>
        internal static int Runs { get; private set; }

        /// <summary>The vessels seen this round (read-only: the live check and the reactions).</summary>
        internal static IReadOnlyCollection<Vessel> Seen => vessels.Values;

        /// <summary>Round start: forgets every vessel and the report's numbers (called from Escort.Reset, a K3 module).</summary>
        internal static void Reset()
        {
            vessels.Clear();
            done.Clear();
            releasing.Clear();
            toContained.Clear();
            toCleared.Clear();
            tick = 0;
            Runs = 0;
        }

        /// <summary>
        /// The owner of the post-battle phase (K4's checklist and salvage) says the vessel's phase is done: its Closed run
        /// retires at the next observation (IncidentSignals.Done).
        /// </summary>
        internal static void Finish(int key) => done.Add(key);

        /// <summary>The vessel of this key as seen this round (null: none).</summary>
        internal static Vessel Of(int key) => vessels.TryGetValue(key, out var v) ? v : null;

        /// <summary>The incident state of the vessel <paramref name="sub"/> (null: no run, or &lt;IncidentFixes enemyvessel&gt; off).</summary>
        internal static IncidentState? StateOf(Submarine sub) => sub == null || !Fixes.IncidentEnemyVessel.On ? null : IncidentBook.State(Kind, sub.ID);

        /// <summary>
        /// Once a second (IncidentBook.Tick, only while &lt;IncidentFixes enemyvessel&gt; is on): every enemy vessel's signals
        /// to the book, a vessel gone with its run as not present, then the reactions: the boarding and extraction offers,
        /// their release while the vessel fires, and the firing turrets for the gunners.
        /// </summary>
        public static void Feed(double now)
        {
            // 2.22.4 K3: the book's tick no longer stops at this switch (the breach and fire feeds run without it), so the
            // feed checks it itself; off, nothing here runs, as in 2.22.3.
            if (!Fixes.IncidentEnemyVessel.On) { return; }
            var main = Submarine.MainSub;
            if (main == null || !Config.IsAuthority || !Config.Enabled) { return; }
            tick++;
            foreach (var sub in Submarine.Loaded)
            {
                if (sub == null || sub.Removed || !Sides.IsEnemyVessel(sub)) { continue; }
                if (!vessels.TryGetValue(sub.ID, out var v))
                {
                    v = new Vessel { Sub = sub, Key = sub.ID, Name = sub.Info?.Name ?? $"#{sub.ID}" };
                    vessels[sub.ID] = v;
                }
                v.SeenTick = tick;
                Read(v, main, now);
                Observe(v, now, present: v.InRange);
            }
            foreach (var v in vessels.Values)
            {
                if (v.SeenTick == tick || v.State == null) { continue; }
                // Destroyed, unloaded or no longer an enemy: not present, so Vanished.
                v.InRange = false;
                v.Hostiles.Clear();
                v.Fresh.Clear();
                v.TurretsAble = 0;
                v.Able.Clear();
                v.Fight = null;
                v.Assigned = v.CrewDown = false;
                Observe(v, now, present: false);
            }
            Boarding.Publish(now);
            Extract.Publish(now);
            ReleaseWhileFiring();
            // §20.4: the firing turrets of the vessels in Working, for the gunners (TurretFirst.Aim in Gunnery's postfix).
            TurretFirst.Clear();
            if (!Fixes.IncidentTurretFirst.On) { return; }
            foreach (var v in vessels.Values)
            {
                if (v.State != IncidentState.Working) { continue; }
                foreach (var f in v.Fresh) { TurretFirst.Add(f); }
            }
        }

        /// <summary>The vessel being observed, for the book's reason callbacks (set only around one Observe call).</summary>
        private static Vessel observing;
        /// <summary>The book's begin reason (cached: no allocation per second).</summary>
        private static readonly Func<string> BeginsNow = () => observing != null ? Begins(observing) : "";
        /// <summary>The book's change reason (cached: no allocation per second).</summary>
        private static readonly Func<IncidentState, string> WhyNow = to => observing != null ? Why(observing, to) : "";

        /// <summary>
        /// One vessel's signals to the book. A run begins only when it is present and a turret on it launched or the crew
        /// knows of an able hostile aboard (§19.3 Detected); the book journals the start and each change with this source's
        /// reason (one key line "[CWP 事故] 敵船 X：A → B（why）").
        /// </summary>
        private static void Observe(Vessel v, double now, bool present)
        {
            var before = IncidentBook.State(Kind, v.Key);
            bool begins = before != null || v.Launched || (v.Known && v.Hostiles.Count > 0);
            var signals = new IncidentSignals(present && begins, v.Assigned, v.Fight != null, v.TurretsAble, v.Hostiles.Count, v.CrewDown,
                WorkBoard.DeadLetterAboard(), done.Contains(v.Key));
            observing = v;
            try { IncidentBook.Observe(Kind, v.Key, v.Name, signals, now, WhyNow, BeginsNow); }
            finally { observing = null; }
            var after = IncidentBook.State(Kind, v.Key);
            v.State = after;
            if (after == before) { return; }
            if (before == null)
            {
                Runs++;
                v.BeganAt = now;
                v.ContainedAt = v.ClearedAt = double.NaN;
            }
            if (after == IncidentState.Contained && double.IsNaN(v.ContainedAt))
            {
                v.ContainedAt = now;
                toContained.Add(now - v.BeganAt);
            }
            if (after == IncidentState.Closed && double.IsNaN(v.ClearedAt))
            {
                v.ClearedAt = now;
                toCleared.Add(now - v.BeganAt);
            }
        }

        /// <summary>Why a run began ("砲塔開火：電磁槍 3 秒前" / "船上有 3 名敵人，船員知道").</summary>
        private static string Begins(Vessel v)
        {
            if (v.Fresh.Count > 0) { return $"砲塔開火：{v.Fresh[0].Item.Name} {v.Fresh[0].Since:0} 秒前"; }
            if (v.Launched) { return $"砲塔 {Fixes.SilentAfter.Value:0} 秒內開過火"; }
            return $"船上有 {v.Hostiles.Count} 名敵人，船員知道";
        }

        /// <summary>The reason of a change into <paramref name="to"/>, from this second's signals (§19.3's journal line).</summary>
        private static string Why(Vessel v, IncidentState to) => to switch
        {
            IncidentState.Working => v.Fight ?? "交戰",
            IncidentState.Assigned => "有人負責（砲手瞄準它，或有登艦／拖出的人）",
            IncidentState.Unstaffed => $"察覺 {IncidentMachine.DetectedTimeout:0} 秒沒人負責",
            IncidentState.Detected => "一陣子沒人負責，重新看",
            IncidentState.Contained => $"{TurretWords(v)}；{HostileWords(v)}",
            IncidentState.Recovered => $"我方 {IncidentRules.SteadyFor:0} 秒沒有人倒在敵船上（或有人在拖出），船上沒有沒人做的救命事",
            IncidentState.Closed => v.InRange ? $"{IncidentRules.ClearFor:0} 秒沒有能打的敵人、砲塔都不能開火" : "離開範圍或不見了",
            IncidentState.Retired => done.Contains(v.Key) ? "戰後的事做完了" : v.InRange ? "肅清後的時間到了" : "離開範圍或不見了",
            _ => "",
        };

        /// <summary>"砲塔 2 座都 45 秒沒開火、沒人操作（或沒電）" / "砲塔都壞了或沒有砲塔".</summary>
        private static string TurretWords(Vessel v) =>
            v.TurretsWhole == 0 ? "砲塔都壞了或沒有砲塔" : $"砲塔 {v.TurretsWhole} 座都 {Fixes.SilentAfter.Value:0} 秒沒開火、沒人操作（或沒電）";

        /// <summary>"船上還有 3 名敵人：Zoey Mead 在 砲控室、…" / "船上沒有能打的敵人".</summary>
        internal static string HostileWords(Vessel v)
        {
            if (v.Hostiles.Count == 0) { return "船上沒有能打的敵人"; }
            var sb = new StringBuilder($"船上還有 {v.Hostiles.Count} 名敵人：");
            for (int i = 0; i < v.Hostiles.Count && i < 4; i++)
            {
                var h = v.Hostiles[i];
                if (i > 0) { sb.Append('、'); }
                sb.Append($"{h.Name} 在 {(h.CurrentHull != null ? HullChart.RoomName(h.CurrentHull) : "船外")}");
            }
            if (v.Hostiles.Count > 4) { sb.Append('…'); }
            return sb.ToString();
        }

        /// <summary>The state's words, as the machine's (IncidentMachine.EnemyVessel).</summary>
        internal static string Words(IncidentState? s) => s switch
        {
            IncidentState.Detected => "察覺",
            IncidentState.Unstaffed => "沒人扛",
            IncidentState.Assigned => "已派",
            IncidentState.Working => "交戰中",
            IncidentState.Contained => "壓制、未肅清",
            IncidentState.Recovered => "我方穩住",
            IncidentState.Closed => "已肅清",
            IncidentState.Retired => "結束",
            _ => "沒有",
        };

        /// <summary>
        /// §19.4: no Boarding or Extract lease while its vessel fires (Working): the holders are released ("敵船砲塔還在開火")
        /// and come home (2.22.2 review fix: Boarding.Retreats, Escort.EndBoardSortie's retreat). An Extract whose patient
        /// is already out of the enemy hull keeps its holder: the drag home is the way out of the fire.
        /// </summary>
        private static void ReleaseWhileFiring()
        {
            releasing.Clear();
            foreach (var lease in Leases.Table)
            {
                if (lease == null || !lease.Live || (lease.Kind != WorkKind.Boarding && lease.Kind != WorkKind.Extract)) { continue; }
                int key = VesselOfTarget(lease.Key.Target);
                if (key == 0 || IncidentBook.State(Kind, key) != IncidentState.Working) { continue; }
                // 2.22.2 review (combat-2): a patient already dragged out of the enemy hull is finished home, as his offer
                // is not blocked there either (Extract.PublishFor); releasing it dropped him in the water every second.
                if (lease.Kind == WorkKind.Extract && !AboardVessel(lease.Key.Target)) { continue; }
                releasing.Add(lease);
            }
            foreach (var lease in releasing) { Leases.Release(lease, LeaseEnd.Released, Boarding.Firing); }
            releasing.Clear();
        }

        /// <summary>Whether the character of this id is aboard an enemy vessel now (Sides.PlaceOf), not in the water or home.</summary>
        private static bool AboardVessel(int characterId) =>
            characterId > 0 && characterId <= ushort.MaxValue && Entity.FindEntityByID((ushort)characterId) is Character c &&
            Sides.PlaceOf(c) == Place.EnemyVessel;

        /// <summary>
        /// The round line (§15.4) after its mechanism: "敵船 N（察覺→壓制 中位 X 秒、→肅清 Y 秒；登艦 a、拖出 b、救回 c）"; "" when
        /// nothing happened. The report prefixes the mechanism ("事故：敵船 N（…）").
        /// </summary>
        internal static string RoundLine()
        {
            if (Runs == 0 && Boarding.Grants == 0 && Extract.Grants == 0) { return ""; }
            return $"敵船 {Runs}（察覺→壓制 中位 {Median(toContained)}、→肅清 {Median(toCleared)}；" +
                $"登艦 {Boarding.Grants}、拖出 {Extract.Grants}、救回 {Extract.Rescued}）";
        }

        /// <summary>"35 秒", or "—" with no sample.</summary>
        private static string Median(List<double> samples)
        {
            if (samples.Count == 0) { return "—"; }
            var sorted = new List<double>(samples);
            sorted.Sort();
            int n = sorted.Count;
            double m = n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2.0;
            return $"{m:0} 秒";
        }
    }
}
