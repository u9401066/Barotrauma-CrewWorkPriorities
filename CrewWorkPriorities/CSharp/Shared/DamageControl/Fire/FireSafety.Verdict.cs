using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fire safety: which fires can't be won and are shut in (<see cref="DoorControl"/>). Live run 128: five seconds of one
    /// bot's spraying decided it while the second had only just picked up its extinguisher, flames behind the sprayer and
    /// vanilla merging two flames (FireSource.UpdateAll) counted as growth, a lost fire was "won" again after 30 s or on one
    /// smaller sample (eleven verdicts in two minutes), and the verdict came when the door's button was already in the
    /// flames. Now the whole team sprays first (up to <see cref="MaxExtra"/> more hands), what the sprays cover is measured,
    /// a fire about to cut off its boundary door is shut in before that, and a lost fire stays lost until it clearly shrank.
    /// </summary>
    internal static partial class FireSafety
    {
        /// <summary>The whole team spraying this long while the flames it covers don't get smaller: the fire is being lost.</summary>
        private const double MeasureSpan = 5.0;
        /// <summary>A sprayer counts for this long after its last spray; a pause this long starts a new round.</summary>
        private const double SprayGap = 1.5;
        /// <summary>The covered width is compared over at most this many seconds.</summary>
        private const double Window = 8.0;
        /// <summary>Hands added to a fire the team doesn't win before it is given up.</summary>
        internal const int MaxExtra = 2;
        /// <summary>A lost fire stays lost at least this long, and until its widest in the last 3 s is this share of what was lost.</summary>
        private const double MinHold = 15.0;
        private const float ReleaseShare = 0.6f;
        /// <summary>Once per fire: after this long shut in and not growing, measured again by the team.</summary>
        private const double RetryAfter = 60.0;
        /// <summary>"Nobody can go" holds (and lifts) only after this many refreshes in a row.</summary>
        private const int HandsSteady = 3;
        /// <summary>Spraying at least this long without a shrink before the door deadline may decide.</summary>
        private const double DeadlineSpray = 2.5;
        /// <summary>Seconds spared before a boundary door's buttons are in the flames' reach.</summary>
        private const float DoorMargin = 3f;
        /// <summary>The fire as a whole counts as still growing from this many px a second (over the last 3 s).</summary>
        private const float GrowingTrend = 5f;

        internal enum Call { Measure, Escalate, Lose }

        private sealed class Room
        {
            public double SprayedAt = double.NegativeInfinity, RoundAt = double.NaN, FullSince = double.NaN, LostAt = double.NegativeInfinity;
            public float Rate = float.NaN, LostWidth;
            /// <summary>The last rate measured on this fire (kept over new rounds: a team break doesn't make it unknown again).</summary>
            public float Known = float.NaN;
            public bool Losing, Retried, NoHands;
            /// <summary>Hands added (<see cref="MaxExtra"/>); refreshes in a row with someone able to go (&gt; 0) or nobody (&lt; 0).</summary>
            public int Extra, HandsRun;
            public string Why;
            public readonly Dictionary<Character, double> Sprayers = new Dictionary<Character, double>();
            /// <summary>Along the floor (X from the room's left wall: the sub moves), what the sprays of this round reached: only grows.</summary>
            public readonly List<(float Lo, float Hi)> Region = new List<(float, float)>();
            public readonly List<(double At, float Cover)> Samples = new List<(double, float)>();
            public readonly List<(double At, float Width)> Widths = new List<(double, float)>();
        }

        private static readonly Dictionary<Hull, (string Kind, int Sprayers, int Target, int Cap, double SprayedFor)> verdicts =
            new Dictionary<Hull, (string, int, int, int, double)>();
        private static int flips;

        /// <summary>
        /// For the test harness: the first verdict on this room's fire (kind: 量測, 門, 沒人, 滅火器, 不夠). Forgotten once the
        /// room stops burning: it was kept all round, and the next burn run on the same room read the earlier run's
        /// (2.18.0 review).
        /// </summary>
        internal static (string Kind, int Sprayers, int Target, int Cap, double SprayedFor)? VerdictOf(Hull hull) =>
            hull != null && verdicts.TryGetValue(hull, out var v) ? v : ((string, int, int, int, double)?)null;

        /// <summary>For the test harness: a new run on this room starts without an earlier fire's verdict.</summary>
        internal static void ForgetVerdict(Hull hull)
        {
            if (hull != null) { verdicts.Remove(hull); }
        }

        /// <summary>For the test harness: how often a contained fire was declared winnable again this round.</summary>
        internal static int Flips => flips;

        /// <summary>Hands added to this room's fire team after it sprayed without winning (<see cref="FireFighting"/>).</summary>
        internal static int ExtraHands(Hull hull) => hull != null && rooms.TryGetValue(hull, out var r) ? r.Extra : 0;

        /// <summary>
        /// The last measurement of this fire found the flames the team covers not getting smaller (the in-reach spraying
        /// budget assumes they do). Kept over new rounds (an escalation, a sprayer pulled out for its exposure): a new round
        /// starts unmeasured, and the budget given again for it took the sprayer back into the flames each time, so the
        /// fire was never judged (2.18.0 review). Forgotten only when the fire is let go of or stops burning.
        /// </summary>
        internal static bool Holding(Hull hull) => hull != null && rooms.TryGetValue(hull, out var r) && Holds(r.Known);

        /// <summary>A measured rate (px/s) that isn't a shrink. Checked by cwp:selftest.</summary>
        internal static bool Holds(float known) => !float.IsNaN(known) && known >= 0f;

        /// <summary>
        /// A managed bot at <paramref name="x"/> sprays this room's fire towards <paramref name="aimX"/> (from the standoff
        /// patch, only with the fire in sight and in range): the extinguisher works along its aim (RepairTool), so what it
        /// reaches is the span from the bot that way, <paramref name="range"/> long.
        /// </summary>
        internal static void Sprayed(Hull hull, Character c, float x, float aimX, float range)
        {
            if (!rooms.TryGetValue(hull, out var room)) { rooms[hull] = room = new Room(); }
            double now = Timing.TotalTime;
            if (now - room.SprayedAt > SprayGap)
            {
                room.Region.Clear();
                Restart(room, now);
            }
            room.SprayedAt = now;
            room.Sprayers[c] = now;
            float before = Length(room.Region);
            // From the room's wall, not world X: a moving sub carried the spans behind the sprayer (2.18.0 review).
            float wall = hull.WorldRect.X;
            AddSpan(room.Region, Span(x - wall, aimX - wall, range));
            // Someone sprays a new part of the fire (the second fire-fighter from the other side): measured afresh.
            if (before > 0f && Length(room.Region) > 1.1f * before) { Restart(room, now); }
        }

        private static void Restart(Room room, double now)
        {
            room.RoundAt = now;
            room.FullSince = double.NaN;
            room.Rate = float.NaN;
            room.Samples.Clear();
        }

        /// <summary>
        /// Once a second from <see cref="FireFighting.Refresh"/>, with how many bots could fight in each burning room: which
        /// fires can't be won (by the formula, nobody able to go, or measured), then the contained compartments are emptied.
        /// </summary>
        internal static void UpdateRooms(List<Hull> burning, Func<Hull, int> fighters)
        {
            foreach (var hull in rooms.Keys.Where(h => !burning.Contains(h)).ToList()) { rooms.Remove(hull); }
            foreach (var hull in verdicts.Keys.Where(h => !burning.Contains(h)).ToList()) { verdicts.Remove(hull); }
            containing.RemoveWhere(h => !burning.Contains(h));
            if (checks.Count > 512) { checks.Clear(); }
            if (refusedAt.Count > 512) { refusedAt.Clear(); }
            if (!On)
            {
                containing.Clear();
                containedArea.Clear();
                return;
            }
            MarkReached(burning);
            double now = Timing.TotalTime;
            var stock = Extinguishing();
            foreach (var hull in burning)
            {
                if (!rooms.TryGetValue(hull, out var room)) { rooms[hull] = room = new Room(); }
                var flames = Flames(hull);
                float width = flames.Sum(f => f.Size.X);
                int hands = fighters(hull);
                room.HandsRun = hands > 0 ? Math.Max(1, room.HandsRun + 1) : Math.Min(-1, room.HandsRun - 1);
                if (room.HandsRun <= -HandsSteady) { room.NoHands = true; }
                else if (room.HandsRun >= HandsSteady) { room.NoHands = false; }
                room.Widths.Add((now, width));
                room.Widths.RemoveAll(w => now - w.At > 3.05);
                float recent = room.Widths.Max(w => w.Width);
                string released = room.Losing ? Release(room, now, recent) : null;
                if (now - room.SprayedAt > SprayGap) { room.RoundAt = double.NaN; }
                else if (!room.Losing) { Measure(room, hull, flames, width, hands, stock.Count, now); }
                string why = room.NoHands ? "沒有人能安全地過去"
                    : stock.Count == 0 ? "沒有能用的滅火器"
                    : !Winnable(width, flames.Count, hull.OxygenPercentage, stock.Amount, Math.Max(1, hands), stock.Seconds) ? $"滅火器剩的量不夠（約 {stock.Seconds:0} 秒）"
                    : room.Losing ? room.Why
                    : null;
                bool contain = why != null && Settings.Contain;
                if (contain && containing.Add(hull))
                {
                    if (!verdicts.ContainsKey(hull))
                    {
                        string kind = room.NoHands ? "沒人" : stock.Count == 0 ? "滅火器" : room.Losing ? (room.Why.Contains("現在就圍堵") ? "門" : "量測") : "不夠";
                        verdicts[hull] = (kind, room.Sprayers.Count(p => now - p.Value <= SprayGap), Math.Max(1, FireFighting.TeamFor(hull)), Math.Min(hands, stock.Count),
                            double.IsNaN(room.RoundAt) ? 0 : now - room.RoundAt);
                    }
                    DebugConsole.NewMessage($"[CWP 火場] {Storage.HullName(hull)}：火 {width:0}px／{flames.Count} 團，{why} → 打不贏，隔間裡的人先出來、再關門隔絕", Color.Orange);
                }
                else if (!contain && containing.Remove(hull))
                {
                    flips++;
                    DebugConsole.NewMessage($"[CWP 火場] {Storage.HullName(hull)}：火 {width:0}px{(released != null ? $"（{released}）" : "")} → 打得贏了，滅火班從門口回去滅", Color.LightGreen);
                }
            }
            RebuildArea();
            Evacuate(now);
        }

        /// <summary>A lost fire is let go of only after a clear shrink, or (once) after <see cref="RetryAfter"/> when it isn't growing.</summary>
        private static string Release(Room room, double now, float recent)
        {
            string why = !StaysLost(now - room.LostAt, recent, room.LostWidth) ? $"圍堵 {now - room.LostAt:0} 秒後火小到 {recent:0}px"
                : !room.Retried && now - room.LostAt >= RetryAfter && recent <= room.LostWidth ? $"圍堵 {now - room.LostAt:0} 秒、火沒變大 → 再派人量一次"
                : null;
            if (why == null) { return null; }
            room.Retried |= why.Contains("再派人");
            room.Losing = false;
            room.Known = float.NaN;
            room.Region.Clear();
            Restart(room, now);
            return why;
        }

        /// <summary>
        /// One refresh of the measurement: what the sprays of this round cover now, how fast that changes, whether the whole
        /// team (<see cref="FireFighting.TeamFor"/>, capped by who can go and the extinguishers) sprays, and the call.
        /// </summary>
        private static void Measure(Room room, Hull hull, List<FireSource> flames, float width, int hands, int extinguishers, double now)
        {
            if (double.IsNaN(room.RoundAt)) { room.RoundAt = now; }
            float wall = hull.WorldRect.X;
            float cover = Covered(flames.Select(f => (f.WorldPosition.X - wall, f.WorldPosition.X - wall + f.Size.X)), room.Region);
            int sprayers = room.Sprayers.Count(p => now - p.Value <= SprayGap);
            int target = Math.Max(1, FireFighting.TeamFor(hull)), cap = Math.Min(hands, extinguishers);
            bool full = sprayers >= Math.Max(1, Math.Min(target, cap));
            if (!full) { room.FullSince = double.NaN; }
            else if (double.IsNaN(room.FullSince))
            {
                // The whole team is at it: measured from now.
                room.FullSince = now;
                room.Samples.Clear();
            }
            room.Samples.Add((now, cover));
            room.Samples.RemoveAll(s => now - s.At > Window);
            room.Rate = RateOf(room.Samples);
            if (!float.IsNaN(room.Rate)) { room.Known = room.Rate; }
            double seconds = full ? now - room.FullSince : now - room.RoundAt;
            string name = Storage.HullName(hull);
            switch (Judge(seconds, sprayers, target, cap, room.Rate, room.Extra))
            {
                case Call.Escalate:
                    room.Extra++;
                    Restart(room, now);
                    DebugConsole.NewMessage($"[CWP 火場] {name}：{sprayers} 人噴了 {seconds:0} 秒沒變小（{room.Rate:+0;-0}px/s）→ 加派到 {target + 1} 人（最多 {Math.Min(cap, target - room.Extra + 1 + MaxExtra)}）", Color.Orange);
                    return;
                case Call.Lose:
                    Lose(room, width, now, $"{sprayers} 人噴了 {seconds:0} 秒{(room.Extra > 0 ? $"（加派 {room.Extra} 人，{sprayers}/{target}）" : "")}，噴到的火沒有變小（{room.Rate:+0;-0}px/s）");
                    return;
            }
            if (Deadline(room, hull, flames, now, out float tDoor, out var door, out float evac))
            {
                string how = !float.IsNaN(room.Rate) && room.Rate >= 0f ? $"沒變小（{room.Rate:+0;-0}px/s）" : $"、整團火還在變大（{Trend(room.Widths):+0;-0}px/s）";
                Lose(room, width, now, $"{sprayers} 人噴了 {now - room.RoundAt:0} 秒{how}，門 {Doorways.Label(door)} 約 {tDoor:0} 秒後在火焰範圍內（裡面的人出來要 {evac:0} 秒）→ 現在就圍堵");
            }
        }

        private static void Lose(Room room, float width, double now, string why)
        {
            room.Losing = true;
            room.LostAt = now;
            room.LostWidth = width;
            room.Why = why;
        }

        /// <summary>
        /// The boundary door that will be lost first (every button of it in the flames' reach plus half the standoff, as
        /// vanilla grows them: <see cref="SecondsUntilReach"/>) is lost before the team could finish measuring and the people
        /// inside get out: decided now, after <see cref="DeadlineSpray"/> s of spraying without a shrink
        /// (<see cref="DeadlineOpen"/>). Doors already lost don't count (deciding early saves nothing there).
        /// </summary>
        private static bool Deadline(Room room, Hull hull, List<FireSource> flames, double now, out float tDoor, out Door door, out float evac)
        {
            tDoor = float.PositiveInfinity;
            door = null;
            evac = 0f;
            if (!Settings.Contain || !DeadlineOpen(now - room.RoundAt, room.Rate, Trend(room.Widths))) { return false; }
            var compartment = Compartment(hull);
            float margin = Settings.Standoff / 2f, growth = Growth(hull.OxygenPercentage), top = hull.WorldRect.Y + margin, bottom = hull.WorldRect.Y - hull.WorldRect.Height - margin;
            foreach (var d in Boundary(compartment))
            {
                if (!d.IsOpen || d.Impassable || d.IsBroken || d.IsJammed || d.IsStuck) { continue; }
                float lost = 0f;
                foreach (var b in DoorControl.Buttons(d))
                {
                    var at = b.WorldPosition;
                    float first = at.Y > top || at.Y < bottom ? float.PositiveInfinity
                        : flames.Select(f => SecondsUntilReach(f.WorldPosition.X, f.Size.X, hull.WorldRect.X, hull.WorldRect.Right, growth, at.X, margin)).DefaultIfEmpty(float.PositiveInfinity).Min();
                    lost = Math.Max(lost, first);
                }
                if (lost > 0f && lost < tDoor) { (tDoor, door) = (lost, d); }
            }
            if (door == null) { return false; }
            evac = Evacuation(compartment);
            double left = Math.Max(0.0, MeasureSpan - (double.IsNaN(room.FullSince) ? 0.0 : now - room.FullSince));
            return MustDecideNow(tDoor, evac, DoorMargin, (float)left);
        }

        /// <summary>The fire's whole width, px a second over the samples kept (3 s; 0: under a second of them).</summary>
        private static float Trend(List<(double At, float Width)> widths) =>
            widths.Count < 2 || widths[widths.Count - 1].At - widths[0].At < 1.0 ? 0f : (float)((widths[widths.Count - 1].Width - widths[0].Width) / (widths[widths.Count - 1].At - widths[0].At));

        // ---------------------------------------------------------------- pure rules (checked by cwp:selftest)

        /// <summary>
        /// The door deadline may decide once the team has sprayed <see cref="DeadlineSpray"/> s and either what its sprays
        /// cover isn't getting smaller, or the fire as a whole still grows (<paramref name="trend"/>, px/s). Live run 135
        /// (burn grow=30 solo): one sprayer shrank the flame it covered while the other two grew on to the door; the rule
        /// waited for the covered part to stop shrinking and decided with 0 s left, the button already in the flames.
        /// </summary>
        internal static bool DeadlineOpen(double sprayed, float rate, float trend) =>
            sprayed >= DeadlineSpray && ((!float.IsNaN(rate) && rate >= 0f) || trend > GrowingTrend);

        /// <summary>
        /// The call on a fire being sprayed: measuring on while it shrinks or hasn't been measured long enough (<paramref name="seconds"/>:
        /// with the whole team, or the round so far while fewer spray, then twice as long), then more hands while there
        /// are people and extinguishers for them and <see cref="MaxExtra"/> isn't used up, else lost.
        /// </summary>
        internal static Call Judge(double seconds, int sprayers, int target, int cap, float rate, int extra)
        {
            if (float.IsNaN(rate) || rate < 0f) { return Call.Measure; }
            bool full = sprayers >= Math.Max(1, Math.Min(target, cap));
            if (seconds < (full ? MeasureSpan : 2.0 * MeasureSpan)) { return Call.Measure; }
            return target < cap && extra < MaxExtra ? Call.Escalate : Call.Lose;
        }

        /// <summary>A lost fire stays lost until it has been at least <see cref="MinHold"/> s and its widest in the last 3 s is at most <see cref="ReleaseShare"/> of what was lost.</summary>
        internal static bool StaysLost(double heldFor, float recentMax, float lostWidth) => heldFor < MinHold || recentMax > ReleaseShare * lostWidth;

        /// <summary>Decide now when the door is lost before the people inside are out, plus the margin and the measuring still to do.</summary>
        internal static bool MustDecideNow(float tDoor, float evac, float margin, float measureLeft) => tDoor <= evac + margin + measureLeft;

        /// <summary>
        /// Seconds until a flame growing as vanilla grows it (<see cref="Grown"/>, within its room's walls) has
        /// <paramref name="target"/> (world X) in its reach plus <paramref name="margin"/>: 0 already, ∞ not within
        /// <paramref name="horizon"/>.
        /// </summary>
        internal static float SecondsUntilReach(float x, float width, float wallLeft, float wallRight, float growth, float target, float margin, float horizon = 60f)
        {
            bool Reached(float t)
            {
                var (l, r) = Grown(x, width, wallLeft, wallRight, growth, t);
                float reach = DamageRange(r - l) + margin;
                return target >= l - reach && target <= r + reach;
            }
            if (Reached(0f)) { return 0f; }
            if (!Reached(horizon)) { return float.PositiveInfinity; }
            float lo = 0f, hi = horizon;
            for (int i = 0; i < 24; i++)
            {
                float mid = (lo + hi) / 2f;
                if (Reached(mid)) { hi = mid; } else { lo = mid; }
            }
            return hi;
        }

        /// <summary>The floor an extinguisher sprays along from <paramref name="x"/> aiming at <paramref name="aimX"/>.</summary>
        internal static (float Lo, float Hi) Span(float x, float aimX, float range) => aimX >= x ? (x, x + range) : (x - range, x);

        internal static void AddSpan(List<(float Lo, float Hi)> region, (float Lo, float Hi) span)
        {
            var merged = Union(region.Append(span));
            region.Clear();
            region.AddRange(merged);
        }

        private static List<(float Lo, float Hi)> Union(IEnumerable<(float Lo, float Hi)> spans)
        {
            var result = new List<(float Lo, float Hi)>();
            foreach (var s in spans.Where(s => s.Hi > s.Lo).OrderBy(s => s.Lo))
            {
                int last = result.Count - 1;
                if (last >= 0 && s.Lo <= result[last].Hi) { result[last] = (result[last].Lo, Math.Max(result[last].Hi, s.Hi)); }
                else { result.Add(s); }
            }
            return result;
        }

        private static float Length(List<(float Lo, float Hi)> spans) => Union(spans).Sum(s => s.Hi - s.Lo);

        /// <summary>
        /// How much of the floor inside <paramref name="region"/> the flames cover, overlaps once: the same whether vanilla
        /// has merged two flames or not, and flames outside the sprays (behind the sprayer) left out.
        /// </summary>
        internal static float Covered(IEnumerable<(float L, float R)> flames, List<(float Lo, float Hi)> region)
        {
            float sum = 0f;
            var area = Union(region);
            foreach (var f in Union(flames.Select(f => (f.L, f.R))))
            {
                foreach (var r in area)
                {
                    float lo = Math.Max(f.Lo, r.Lo), hi = Math.Min(f.Hi, r.Hi);
                    if (hi > lo) { sum += hi - lo; }
                }
            }
            return sum;
        }

        /// <summary>The change of the covered width (px/s): the mean of the last two samples against the first two (NaN: under 3 samples or 1 s).</summary>
        internal static float RateOf(List<(double At, float Cover)> samples)
        {
            int n = samples.Count;
            if (n < 3) { return float.NaN; }
            double t0 = (samples[0].At + samples[1].At) / 2.0, t1 = (samples[n - 2].At + samples[n - 1].At) / 2.0;
            if (t1 - t0 < 1.0) { return float.NaN; }
            return (float)(((samples[n - 2].Cover + samples[n - 1].Cover) - (samples[0].Cover + samples[1].Cover)) / 2.0 / (t1 - t0));
        }
    }
}
