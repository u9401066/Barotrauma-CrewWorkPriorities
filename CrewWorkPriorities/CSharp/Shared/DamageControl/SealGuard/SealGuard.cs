using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 補洞安全 (the seal guard, 2.20.0): who is sent to seal which breached room, and how many. In play damage control
    /// started on six breaches into a ballast tank that only cost buoyancy and sent six, then seven bots there while a
    /// monster was inside and another bit through a breach; five drew guns in the tank at once, five of the session's nine
    /// injuries were bots sent there, and one took the gunshot whose infection killed him. Once a second every room with
    /// known breaches gets a verdict (<see cref="Decide"/>): with a known hostile inside, or one outside within reach of a
    /// breach, nobody unarmed is sent; one armed bot clears the room first (its fight ranks above the jobs) and the turrets
    /// are asked to cover a hostile outside (<see cref="FieldsOfFire"/>); only a clock too short for the fight (or a dry
    /// room held back too long) sends armed welders in, the crew calls for help when there are none, and unarmed ones go
    /// only when the sub itself is about to be lost. Each room takes a few welders (<see cref="Cap"/>: by its size, one
    /// for a ballast tank), a welder one room, ship-wide as many as vanilla lets join; the rest wait their turn.
    /// Breaches that only cost buoyancy wait during a fight (2.26.0: but for one bot in one room where the fight isn't,
    /// <see cref="LullRoom"/>) or while anything has a shorter clock, and don't start damage
    /// control unless the buoyancy is at risk. Enforced where vanilla asks whether a leak is a bot's target
    /// (AIObjectiveFixLeaks.IsValidTarget), so it holds with and without damage control; the dispatch gives its sealing
    /// job to the same bots. Players and bots under a player's order to fix leaks are never limited.
    /// </summary>
    internal static partial class SealGuard
    {
        internal static Module Register() => new Module("補洞安全") { Sections = new[] { new SettingsSection("SealGuard", Settings.Load) } };

        /// <summary>One room with known breaches, as of the last refresh.</summary>
        internal sealed class Room
        {
            public Hull Hull;
            public readonly List<Gap> Gaps = new List<Gap>();
            /// <summary>Its breaches only cost buoyancy (a ballast tank, an airlock).</summary>
            public bool Ballast, Deferred;
            public float Clock = float.PositiveInfinity;
            /// <summary>Known hostiles in it, and hostiles outside within reach of one of its breaches.</summary>
            public readonly List<Character> Inside = new List<Character>(), Outside = new List<Character>();
            public double InsideAt = double.NegativeInfinity, OutsideAt = double.NegativeInfinity, NoArmedSince = double.NaN, DangerSince = double.NaN;
            public int Cap, Slots, Occupied;
            public Access Access;
            /// <summary>Held back by a hostile for longer than <see cref="Settings.MaxWait"/>: treated as out of time.</summary>
            public bool Overdue;
            /// <summary>The welders it has this second.</summary>
            public readonly HashSet<Character> Allowed = new HashSet<Character>();
            /// <summary>The armed bot clearing it first (null: none).</summary>
            public Character Clearer;
            public string Said = "";
            public bool Notable;
        }

        /// <summary>A hostile counts for this long after it was last seen in or at the room (they hop between rooms and swim about).</summary>
        private const double DangerHold = 3.0;
        /// <summary>A welder not on the leaks for this long gives its room to someone else, and ranks last for it for a while.</summary>
        private const double StaleSeconds = 12.0, RefuseSeconds = 30.0;
        private static readonly Identifier FixLeaksId = "fixleaks".ToIdentifier();
        private static readonly Identifier WeldingTag = "weldingequipment".ToIdentifier();

        private static Dictionary<Hull, Room> rooms => Mine.rooms;
        private static Dictionary<Gap, Room> byGap => Mine.byGap;
        private static Dictionary<Character, Room> allotted => Mine.allotted;
        private static Dictionary<Character, (Room Room, double Since, double LiveAt)> watch => Mine.watch;
        private static Dictionary<(Character, Hull), double> refused => Mine.refused;
        private static Dictionary<(Character, Hull), double> barredSaid => Mine.barredSaid;
        private static ref int held => ref Mine.held;
        private static ref int turnedAway => ref Mine.turnedAway;
        private static ref int released => ref Mine.released;

        /// <summary>The guard decides: on, with the mod, where the bots are simulated (2.22.4: the dispatch can't be turned off any more).</summary>
        internal static bool On => Settings.Enabled && Config.Enabled && Config.IsAuthority;

        /// <summary>Once a second, after damage control's clocks and before the dispatch (Wiring).</summary>
        public static void Refresh()
        {
            byGap.Clear();
            foreach (var r in rooms.Values)
            {
                r.Gaps.Clear();
                r.Allowed.Clear();
                r.Inside.Clear();
                r.Outside.Clear();
            }
            if (!On)
            {
                rooms.Clear();
                allotted.Clear();
                watch.Clear();
                return;
            }
            double now = GameClock.Now;
            foreach (var gap in DamageControl.KnownBreaches)
            {
                if (gap.linkedTo.OfType<Hull>().FirstOrDefault() is not Hull hull) { continue; }
                if (!rooms.TryGetValue(hull, out var room)) { rooms[hull] = room = new Room { Hull = hull }; }
                room.Gaps.Add(gap);
                byGap[gap] = room;
            }
            foreach (var done in rooms.Values.Where(r => r.Gaps.Count == 0).ToList())
            {
                if (done.Notable) { Log.Line($"[CWP 損管] {Storage.HullName(done.Hull)} 的已知破洞都封好了", Color.LightGreen); }
                rooms.Remove(done.Hull);
            }
            if (rooms.Count == 0)
            {
                allotted.Clear();
                watch.Clear();
                return;
            }
            FindHostiles(now);
            bool toolsAboard = Item.ItemList.Any(i => !i.Removed && i.Condition > 0f && i.HasTag(WeldingTag) && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine));
            var welders = Character.CharacterList.Where(c => Welder(c, toolsAboard, ashore: false)).ToList();
            if (welders.Count == 0 && toolsAboard) { welders = Character.CharacterList.Where(c => Welder(c, toolsAboard, ashore: true)).ToList(); }
            var armed = welders.Where(RescueFight.Armed).ToHashSet();
            bool atRisk = AtRiskForRooms(now);
            bool boarded = WorldState.Boarded, fighting = WorldState.InCombat || boarded;
            var lull = fighting && !boarded ? LullRoom(welders, now) : null;
            float other = DamageControl.Threats.Where(t => t.Kind != DamageControl.ThreatKind.Buoyancy).Select(t => t.Clock).DefaultIfEmpty(float.PositiveInfinity).Min();
            // The sub itself about to be lost: its buoyancy or depth, or its last dry rooms.
            bool shipAtStake = Math.Min(DamageControl.HullClock, DamageControl.FloodClock) < Settings.Force;
            foreach (var room in rooms.Values)
            {
                room.Ballast = !DamageControl.MeantDry(room.Hull);
                room.Clock = room.Gaps.Min(g => DamageControl.BreachClock(g));
                bool inside = now - room.InsideAt < DangerHold, outside = now - room.OutsideAt < DangerHold;
                room.Deferred = Deferred(room.Ballast, atRisk, fighting && room != lull, room.Clock, other, Dispatch.Settings.Horizon);
                float area = room.Hull.Rect.Width * room.Hull.Rect.Height / 10000f;
                room.Cap = Cap(room.Ballast, area, room.Gaps.Count, room.Clock, atRisk, Settings.Ballast, Settings.Room, Settings.BigRoom, Settings.BigArea, Settings.Force);
                int plain = Cap(room.Ballast, area, room.Gaps.Count, float.PositiveInfinity, atRisk, Settings.Ballast, Settings.Room, Settings.BigRoom, Settings.BigArea, Settings.Force);
                if (!inside && !outside) { room.DangerSince = double.NaN; }
                else if (double.IsNaN(room.DangerSince)) { room.DangerSince = now; }
                room.Overdue = Overdue(room.Ballast, double.IsNaN(room.DangerSince) ? 0.0 : now - room.DangerSince, Settings.MaxWait);
                float clock = room.Overdue ? 0f : room.Clock;
                bool armedWelder = welders.Any(w => armed.Contains(w) && Reaches(w, room));
                if ((inside || outside) && clock < Settings.Force && !armedWelder)
                {
                    if (double.IsNaN(room.NoArmedSince)) { room.NoArmedSince = now; }
                }
                else { room.NoArmedSince = double.NaN; }
                room.Access = Decide(inside, outside, room.Deferred, clock, Settings.Force, armedWelder, shipAtStake, double.IsNaN(room.NoArmedSince) ? 0.0 : now - room.NoArmedSince, Settings.LastResort);
                room.Occupied = Ordered(room);
                room.Slots = Math.Max(0, Slots(room.Access, room.Cap, plain) - room.Occupied);
                if (room == lull && !atRisk) { room.Slots = Math.Min(room.Slots, 1); }
            }
            // 2.25.2 (fightback): a room being hit right now waits while another can use the hand (SealGuard.UnderFire.cs).
            foreach (var room in rooms.Values.Where(WaitsForSalvo).ToList()) { room.Slots = Math.Min(room.Slots, AtWork(room)); }
            float horizon = Dispatch.Settings.Horizon;
            var asks = rooms.Values.OrderBy(r => OrderClock(r) < horizon ? Math.Floor(OrderClock(r) / 5f) : double.MaxValue).ThenBy(OrderKind).ThenBy(r => r.Ballast ? 1 : 0)
                .ThenByDescending(r => r.Gaps.Count).ThenBy(r => r.Hull.ID)
                .Select(r => new Ask { Key = r, Slots = r.Slots, Urgent = r.Clock < Settings.Force }).ToList();
            foreach (var key in refused.Where(p => p.Value <= now || p.Key.Item1.Removed).Select(p => p.Key).ToList()) { refused.Remove(key); }
            var result = Allot(asks, welders.Cast<object>().ToList(), Settings.Total,
                (w, a) => MayWeld(((Room)a.Key).Access, armed.Contains((Character)w)) && Reaches((Character)w, (Room)a.Key),
                (w, a) => Cost((Character)w, (Room)a.Key),
                (w, a) => refused.ContainsKey(((Character)w, ((Room)a.Key).Hull)) ? 3 : allotted.TryGetValue((Character)w, out var had) ? (had == a.Key ? 0 : 2) : 1);
            allotted.Clear();
            foreach (var pair in result)
            {
                var room = (Room)pair.Value.Key;
                allotted[(Character)pair.Key] = room;
                room.Allowed.Add((Character)pair.Key);
            }
            Stale(welders, armed, now);
            SinkingLine(now);
            Clearers(now);
            foreach (var room in rooms.Values) { Report(room, welders, armed, other, now); }
        }

        /// <summary>
        /// A bot that would seal breaches now: one the dispatch could give a job (managed, able, aboard, not wounded, off
        /// duty, on the fire team or a turret, escorting…) and hasn't given another one, whose profile seals leaks, with a
        /// welder at hand or aboard (<paramref name="ashore"/>: asked once more for those in our station, when nobody aboard welds).
        /// </summary>
        private static bool Welder(Character c, bool toolsAboard, bool ashore)
        {
            if (!Dispatch.IsHand(c)) { return false; }
            // On another damage-control job since last second (the reactor, a device, the pumps): not a welder meanwhile.
            if (Dispatch.DutyOf(c) is not (Dispatch.Duty.None or Dispatch.Duty.Seal)) { return false; }
            // Getting ready to weld a breach from outside: he would hold a place in a room he isn't going to.
            if (WeldReach.OutsideWelder(c)) { return false; }
            return Dispatch.SealsLeaks(c, toolsAboard, ashore);
        }

        /// <summary>
        /// The bot has a breach of the room to go for: one it knows of itself (the radio doesn't reach everyone) that isn't
        /// held back for it (given up on twice: TaskSpawner).
        /// </summary>
        private static bool Reaches(Character c, Room room) => room.Gaps.Any(g => !TaskSpawner.LeakHeld(c, g) && Awareness.Knows(c, Awareness.Kind.Breach, g));

        /// <summary>
        /// Who suits a room best, lowest first: the distance to its nearest breach (px, climbing counts triple) less the
        /// welding skill (as the dispatch picks its welders: 20 px a point); medics and the ship's watch kept at his gun (2.27.0)
        /// after everyone else, a bot under some order last. Outside damage control (no job is given, each bot seals by its own list) a bot whose profile lists
        /// the leaks further down ranks behind (4 m a place).
        /// </summary>
        private static float Cost(Character c, Room room)
        {
            float best = float.MaxValue;
            foreach (var gap in room.Gaps)
            {
                best = Math.Min(best, Math.Abs(gap.WorldPosition.X - c.WorldPosition.X) + 3f * Math.Abs(gap.WorldPosition.Y - c.WorldPosition.Y));
            }
            best -= 20f * c.GetSkillLevel(Tags.MechanicalSkill);
            if (WorldState.IsCaregiver(c) || (Gunnery.KeepsSeat(c) && !Dispatch.CanTake(c))) { best += 20000f; }
            if ((c.AIController as HumanAIController)?.ObjectiveManager?.CurrentOrder != null) { best += 50000f; }
            if (!Dispatch.On) { best += 400f * Math.Max(0, Config.GetProfile(c)?.Effective.FindIndex(e => e.Order == FixLeaksId) ?? 0); }
            return best;
        }

        /// <summary>Bots a player ordered to fix leaks that are on a breach of this room: they take up its slots, nobody stops them.</summary>
        private static int Ordered(Room room)
        {
            int n = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || (c.AIController as HumanAIController)?.ObjectiveManager is not AIObjectiveManager manager || !manager.HasOrder<AIObjectiveFixLeaks>()) { continue; }
                if (manager.GetFirstActiveObjective<AIObjectiveFixLeak>()?.Leak is Gap leak && byGap.TryGetValue(leak, out var r) && r == room) { n++; }
            }
            return n;
        }

        /// <summary>
        /// The bot is on the leaks now, the walk there included: its own leak loop, or the board's sealing duty by whatever it runs
        /// through. (Play 12-18: a duty is no loop, so a hand the board had just sent lost its room after 12 s on the way.)
        /// </summary>
        internal static bool Sealing(Character c) =>
            (c.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective is AIObjectiveFixLeaks || (Dispatch.DutyOf(c) == Dispatch.Duty.Seal && Dispatch.OnDuty(c));

        /// <summary>
        /// A welder that hasn't been on the leaks for <see cref="StaleSeconds"/> (suiting up, called to something else) lets
        /// someone else have its room, when someone else is there to take it.
        /// </summary>
        private static void Stale(List<Character> welders, HashSet<Character> armed, double now)
        {
            foreach (var gone in watch.Keys.Where(c => !allotted.ContainsKey(c)).ToList()) { watch.Remove(gone); }
            foreach (var pair in allotted)
            {
                var c = pair.Key;
                if (!watch.TryGetValue(c, out var w) || w.Room != pair.Value) { w = (pair.Value, now, double.NegativeInfinity); }
                if (Sealing(c)) { w.LiveAt = now; }
                watch[c] = w;
                var key = (c, pair.Value.Hull);
                if (now - Math.Max(w.Since, w.LiveAt) < StaleSeconds || refused.ContainsKey(key)) { continue; }
                if (!welders.Any(o => !allotted.ContainsKey(o) && MayWeld(pair.Value.Access, armed.Contains(o)) && Reaches(o, pair.Value))) { continue; }
                refused[key] = now + RefuseSeconds;
                released++;
                Log.Line($"[CWP 損管] {c.Name} {StaleSeconds:0} 秒都沒去補 {Storage.HullName(pair.Value.Hull)} 的破洞（在忙別的）→ 名額先讓給別人", Color.LightBlue);
            }
        }

        /// <summary>
        /// Vanilla's "is this leak a target for this bot" (and its priority): no for a breach in a guarded room that isn't
        /// this managed bot's this second. Never for players, bots CWP doesn't manage, or a bot under a player's order to
        /// fix leaks.
        /// </summary>
        internal static bool Denies(Character c, Gap gap)
        {
            if (c == null || gap == null || byGap.Count == 0 || !byGap.TryGetValue(gap, out var room)) { return false; }
            if (!c.IsBot || !Config.IsManagedBot(c) || room.Allowed.Contains(c)) { return false; }
            return (c.AIController as HumanAIController)?.ObjectiveManager?.HasOrder<AIObjectiveFixLeaks>() != true;
        }

        /// <summary>
        /// Why nobody (or not this bot) goes to a breach that takes no welder from inside, for whom the guard gives no room: the
        /// room's holes only cost buoyancy and wait; a way through the room (<paramref name="into"/>, a foam grenade) isn't for an
        /// unarmed bot while a hostile is in or at it. Null: it may.
        /// </summary>
        internal static string HeldWhy(Character c, Gap gap, bool into)
        {
            if (gap == null || byGap.Count == 0 || !byGap.TryGetValue(gap, out var room)) { return null; }
            if (room.Deferred) { return "只影響浮力，先處理別的"; }
            return into && !MayWeld(room.Access, RescueFight.Armed(c)) ? "有敵人，先清場" : null;
        }

        /// <summary>The guard gave this bot a room to seal this second (vanilla's own limit on welders doesn't stop it: <see cref="RepairRules"/>).</summary>
        internal static bool Allotted(Character c) => c != null && allotted.ContainsKey(c);

        /// <summary>
        /// He should be at a room's leaks now rather than wait at a turret with nothing in range; <paramref name="alone"/>: only while nobody
        /// else has that room.
        /// </summary>
        internal static bool CountsOn(Character c, bool alone) => c != null && allotted.TryGetValue(c, out var room) && (!alone || room.Allowed.Count == 1);

        /// <summary>This bot has one of the rooms these breaches are in (the dispatch gives its sealing job to those).</summary>
        internal static bool AllottedTo(Character c, List<Gap> gaps) =>
            !On || gaps == null || (c != null && allotted.TryGetValue(c, out var room) && room.Gaps.Count > 0 && gaps.Contains(room.Gaps[0]));

        /// <summary>How many welders the rooms of these breaches have this second (off: <paramref name="fallback"/>, one per breach as before).</summary>
        internal static int Hands(List<Gap> gaps, int fallback) =>
            !On || gaps == null ? fallback : allotted.Values.Count(r => r.Gaps.Count > 0 && gaps.Contains(r.Gaps[0]));

        /// <summary>
        /// A repair job on a device in a room with a known hostile isn't for an unarmed bot, unless what it keeps going is
        /// lost within <see cref="Settings.Force"/> seconds (then the repair can't wait for the fight).
        /// </summary>
        internal static bool Bars(Character c, Item item, float clock)
        {
            if (!On || c == null || item?.CurrentHull == null || clock < Settings.Force) { return false; }
            return WorldState.Intruders.Any(e => e.CurrentHull == item.CurrentHull) && !RescueFight.Armed(c);
        }

        /// <summary>This bot clears a breached room of a hostile first: its fight goes ahead of the jobs.</summary>
        internal static bool Clears(Character c) => c != null && rooms.Count > 0 && rooms.Values.Any(r => r.Clearer == c);

        /// <summary>For the test harness: the room's cap and verdict as of the last refresh (null: no known breach there).</summary>
        internal static Room RoomOf(Hull hull) => hull != null && rooms.TryGetValue(hull, out var room) ? room : null;

        /// <summary>For cwp_status.</summary>
        internal static string Summary()
        {
            if (!Settings.Enabled) { return "補洞安全：關閉"; }
            if (!On) { return "補洞安全：CWP 關著，不作用"; }
            string list = rooms.Count == 0 ? "沒有已知破洞" : string.Join("、", rooms.Values.Take(6).Select(r =>
                $"{Storage.HullName(r.Hull)} {r.Allowed.Count}/{r.Cap} 人（{AccessName(r.Access)}{(r.Clearer != null ? $"，{r.Clearer.Name} 清敵人" : "")}）"));
            return $"補洞安全：{list}｜因敵人擋下 {held} 次、沒派去 {turnedAway} 人次、沒去改派 {released} 次";
        }

        private static string AccessName(Access access) => access switch
        {
            Access.Open => "可補",
            Access.Deferred => "只影響浮力，延後",
            Access.ClearFirst => "有敵人，先清",
            Access.ArmedOne => "外面有敵人，只派一個帶武器的",
            Access.Forced => "有敵人但等不了，只派帶武器的",
            _ => "有敵人、船快保不住、沒人有武器，照派"
        };
    }
}
