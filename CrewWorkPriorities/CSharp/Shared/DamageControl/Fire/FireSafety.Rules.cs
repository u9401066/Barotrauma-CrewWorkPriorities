using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fire safety: who may go to which burning room (<see cref="MayFight"/>), which fires are lost and left to burn
    /// out behind shut doors, and the patches that make vanilla's fire-fighting and hull safety follow that.
    /// </summary>
    internal static partial class FireSafety
    {
        /// <summary>Spraying this long while the flames don't get smaller: the fire is being lost.</summary>
        private const double MeasureSpan = 5.0;
        /// <summary>A lost fire is measured again after this long (the doors may have starved it).</summary>
        private const double LostFor = 30.0;
        /// <summary>Vanilla's hull safety below which a room counts as unsafe (HumanAIController.UnsafeHulls).</summary>
        private const float UnsafeSafety = 40f;
        /// <summary>Breathable without diving gear (vanilla's low-oxygen line).</summary>
        private const float BreathableOxygen = 30f;

        private sealed class Room
        {
            public double SprayedAt = double.NegativeInfinity, SprayStart = double.NaN, WidthAt = double.NaN, LostAt = double.NegativeInfinity;
            public float Width, Rate, LostWidth;
            public bool Losing;
            /// <summary>
            /// The flames a spray reached lately (when, and their width at the last measurement). An extinguisher only
            /// shrinks what it reaches while the others keep growing: the room's whole width can stay put while the
            /// fire is being put out flame by flame.
            /// </summary>
            public readonly Dictionary<FireSource, (double SprayedAt, float Width)> Hit = new Dictionary<FireSource, (double, float)>();
        }

        private static readonly Dictionary<Hull, Room> rooms = new Dictionary<Hull, Room>();
        private static readonly HashSet<Hull> containing = new HashSet<Hull>();
        private static readonly Dictionary<(Character, Hull), (double At, string Why)> checks = new Dictionary<(Character, Hull), (double, string)>();
        private static readonly Dictionary<(Character, Hull), double> refusedAt = new Dictionary<(Character, Hull), double>();
        private static readonly MethodInfo SafetySetter = AccessTools.PropertySetter(typeof(HumanAIController), nameof(HumanAIController.CurrentHullSafety));

        private static void ResetRooms()
        {
            reachedRooms.Clear();
            rooms.Clear();
            containing.Clear();
            checks.Clear();
            refusedAt.Clear();
        }

        /// <summary>A burning room the crew can't win: nobody goes in, and its doors get shut (<see cref="DoorControl"/>).</summary>
        internal static bool Containing(Hull hull) => hull != null && containing.Contains(hull);

        internal static IReadOnlyCollection<Hull> ContainedRooms => containing;

        /// <summary>
        /// A managed bot at <paramref name="x"/> is spraying this room's fire (from the standoff patch): the measurement
        /// runs on the flames within the extinguisher's <paramref name="range"/> (the spray hits every flame along it, RepairTool).
        /// </summary>
        internal static void Sprayed(Hull hull, float x, float range)
        {
            if (!rooms.TryGetValue(hull, out var room)) { rooms[hull] = room = new Room(); }
            double now = Timing.TotalTime;
            if (now - room.SprayedAt > 1.5)
            {
                // A new round of spraying: measured afresh.
                room.SprayStart = now;
                room.Rate = float.NaN;
                room.Hit.Clear();
            }
            room.SprayedAt = now;
            foreach (var f in hull.FireSources)
            {
                if (f == null || f.Removed || Math.Abs(NearestEdge(f, x) - x) > range) { continue; }
                room.Hit[f] = (now, room.Hit.TryGetValue(f, out var known) ? known.Width : float.NaN);
            }
        }

        /// <summary>How fast the sprayed flames grew since the last measurement (px/s; null: nothing to compare yet).</summary>
        private static float? SprayedChange(Room room, Hull hull, double now, double dt)
        {
            float change = 0f;
            bool any = false;
            foreach (var f in room.Hit.Keys.ToList())
            {
                var (at, before) = room.Hit[f];
                // Put out: removed, or gone from the room.
                float width = f.Removed || !hull.FireSources.Contains(f) ? 0f : f.Size.X;
                if (!float.IsNaN(before)) { change += width - before; any = true; }
                if (width <= 0f || now - at > 1.5) { room.Hit.Remove(f); }
                else { room.Hit[f] = (at, width); }
            }
            return any && dt > 0 ? (float)(change / dt) : null;
        }

        /// <summary>
        /// Once a second from <see cref="FireFighting.Refresh"/>, with how many bots could fight in each burning room:
        /// which fires can't be won (by the formula, or measured: sprayed for five seconds without getting smaller).
        /// </summary>
        internal static void UpdateRooms(List<Hull> burning, Func<Hull, int> fighters)
        {
            foreach (var hull in rooms.Keys.Where(h => !burning.Contains(h)).ToList()) { rooms.Remove(hull); }
            containing.RemoveWhere(h => !burning.Contains(h));
            if (checks.Count > 512) { checks.Clear(); }
            if (refusedAt.Count > 512) { refusedAt.Clear(); }
            if (!On) { containing.Clear(); return; }
            MarkReached(burning);
            double now = Timing.TotalTime;
            var stock = Extinguishing();
            foreach (var hull in burning)
            {
                if (!rooms.TryGetValue(hull, out var room)) { rooms[hull] = room = new Room(); }
                float width = hull.FireSources.Sum(f => f.Size.X);
                int count = hull.FireSources.Count;
                if (!double.IsNaN(room.WidthAt) && now > room.WidthAt && SprayedChange(room, hull, now, now - room.WidthAt) is float change)
                {
                    room.Rate = float.IsNaN(room.Rate) ? change : 0.5f * room.Rate + 0.5f * change;
                }
                room.Width = width;
                room.WidthAt = now;
                bool spraying = now - room.SprayedAt < 1.5;
                if (!spraying) { room.SprayStart = double.NaN; }
                if (spraying && !room.Losing && now - room.SprayStart >= MeasureSpan && !float.IsNaN(room.Rate) && room.Rate >= 0f)
                {
                    room.Losing = true;
                    room.LostAt = now;
                    room.LostWidth = width;
                }
                if (room.Losing && (width <= 0.7f * room.LostWidth || now - room.LostAt > LostFor)) { room.Losing = false; }
                int hands = fighters(hull);
                string why = hands == 0 ? "沒有人能安全地過去"
                    : stock.Count == 0 ? "沒有能用的滅火器"
                    : !Winnable(width, count, hull.OxygenPercentage, stock.Amount, hands, stock.Seconds) ? $"滅火器剩的量不夠（約 {stock.Seconds:0} 秒）"
                    : room.Losing ? $"噴了 {MeasureSpan:0} 秒，噴到的火沒有變小（{room.Rate:+0;-0}px/s）"
                    : null;
                bool contain = why != null && Settings.Contain;
                if (contain && containing.Add(hull))
                {
                    DebugConsole.NewMessage($"[CWP 火場] {Storage.HullName(hull)}：火 {width:0}px／{count} 團，{why} → 打不贏，房內沒人後關門隔絕", Color.Orange);
                }
                else if (!contain && containing.Remove(hull))
                {
                    DebugConsole.NewMessage($"[CWP 火場] {Storage.HullName(hull)}：火 {width:0}px → 打得贏了，滅火班從門口回去滅", Color.LightGreen);
                }
            }
        }

        /// <summary>The bot may be sent to this burning room: it isn't being contained, and the bot can fight it safely.</summary>
        internal static bool MayFight(Character c, Hull hull) => !Containing(hull) && Fightable(c, hull, out _);

        /// <summary>
        /// Whether the bot could fight this room's fire safely (cached for a second): not badly hurt, not just taken out
        /// of a fire, air to breathe, and a spot to spray from outside the flames' reach, or burns it can afford there
        /// (only that one asks for <see cref="Settings.FightVitality"/>: outside the reach nothing burns).
        /// </summary>
        internal static bool Fightable(Character c, Hull hull, out string why)
        {
            why = null;
            if (!On || c == null || hull == null) { return true; }
            double now = Timing.TotalTime;
            var key = (c, hull);
            if (checks.TryGetValue(key, out var known) && now - known.At < 1.0) { why = known.Why; return why == null; }
            why = Check(c, hull);
            checks[key] = (now, why);
            return why == null;
        }

        private static string Check(Character c, Hull hull)
        {
            // The badly hurt leave fires to others; with nobody else, one may still put out the fire in its own room.
            if (Casualty.IsWounded(c) && (FireFighting.HasHealthyCandidate || c.CurrentHull != hull)) { return "傷兵"; }
            if (Escaping(c)) { return "剛退出火場"; }
            if (RetreatedForLife(c)) { return "剛撐不住退出來"; }
            if (hull.OxygenPercentage < BreathableOxygen && !HumanAIController.HasDivingGear(c)) { return "缺氧、沒有潛水裝備"; }
            if (Stand(c, hull, out _, out _)) { return null; }
            float vitality = c.MaxVitality > 0f ? c.Vitality / c.MaxVitality * 100f : 100f;
            return vitality < Settings.FightVitality ? $"沒有範圍外的站位，生命 {vitality:0}% 不夠在範圍內噴" : "沒有安全的站位";
        }

        /// <summary>Vanilla's fire-fighting loop asks this per room: a managed bot without a fire order leaves the rooms it may not fight.</summary>
        public static void FireTargetPostfix(Hull hull, Character character, ref bool __result)
        {
            if (!__result || hull == null || character == null || !On) { return; }
            try
            {
                if (!Config.IsManagedBot(character) || character.AIController is not HumanAIController ai) { return; }
                if (ai.ObjectiveManager.HasOrder<AIObjectiveExtinguishFires>()) { return; }
                if (MayFight(character, hull)) { return; }
                __result = false;
                Refused(character, hull, Containing(hull) ? "圍堵中" : checks.TryGetValue((character, hull), out var known) ? known.Why : "");
            }
            catch (Exception e) { ModLog.Error("ExtinguishFires.IsValidTarget", e); }
        }

        private static void Refused(Character c, Hull hull, string why)
        {
            double now = Timing.TotalTime;
            if (refusedAt.TryGetValue((c, hull), out double last) && now - last < 30.0) { return; }
            refusedAt[(c, hull)] = now;
            refusals++;
            DebugConsole.NewMessage($"[CWP 火場] {c.Name} 不去 {Storage.HullName(hull)} 滅火：{why}", Color.LightBlue);
        }

        /// <summary>
        /// While a bot is being taken out and still in or near the flames, its own room is unsafe whatever burns it
        /// (vanilla only weighs its own and linked rooms' fires, and none at all while fighting one), and other burning
        /// rooms count their fire: vanilla's other rules (treating itself, finding safety afterwards) then agree with
        /// the escape. Once clear (waiting before going back in) its room is what vanilla says: finding safety would
        /// otherwise climb every frame and run a moment in a safe room. For every managed bot not fighting a fire, a room
        /// that flames next door reach into (<see cref="ReachedFire"/>) counts them as vanilla counts a room's own: its
        /// go-to then doesn't take an errand through it (live run 127: fetching an item through the docking hatch over a
        /// 688 px fire, and in again 0.5 s after an escape). The bot's own room is left to vanilla and the exposure watch
        /// (finding safety would otherwise move everyone away from a corridor next to a fire), and so is the room it is
        /// heading for, to a spot out of the flames' reach (<see cref="HeadsFor"/>): only the way through counts them.
        /// </summary>
        public static void HullSafetyPostfix(HumanAIController __instance, Hull hull, Character character, IEnumerable<Hull> visibleHulls, ref float __result)
        {
            if (__result <= 0f || hull == null || character == null || (leaving.Count == 0 && Fires().Count == 0)) { return; }
            try
            {
                if (character != __instance.Character) { return; }
                bool current = hull == character.CurrentHull;
                if (leaving.Contains(character))
                {
                    if (current && !Exposed(character) && !InDanger(character.WorldPosition, Settings.Standoff / 2f, hull)) { return; }
                    float safety = current ? 0f
                        : hull.FireSources.Count > 0 ? Math.Min(__result, HumanAIController.CalculateHullSafety(hull, visibleHulls, character, ignoreOxygen: HumanAIController.HasDivingGear(character)))
                        : Reached(__result, hull);
                    if (safety >= __result) { return; }
                    __result = safety;
                    if (current) { SafetySetter?.Invoke(__instance, new object[] { safety }); }
                    return;
                }
                if (current || !On || Fires().Count == 0 || !Config.IsManagedBot(character) || IgnoresFire(__instance.ObjectiveManager)) { return; }
                float fire = ReachedFire(hull);
                if (fire > 0f && !HeadsFor(__instance, hull)) { __result *= 1f - Math.Min(1f, fire); }
            }
            catch (Exception e) { ModLog.Error("HumanAIController.CalculateHullSafety", e); }
        }

        /// <summary>A room's safety with the flames next door that reach into it counted (<see cref="ReachedFire"/>).</summary>
        private static float Reached(float safety, Hull hull)
        {
            float fire = ReachedFire(hull);
            return fire > 0f ? safety * (1f - Math.Min(1f, fire)) : safety;
        }

        /// <summary>Vanilla leaves fire out of a bot's hull safety while it fights one: an extinguishing order, or putting one out.</summary>
        private static bool IgnoresFire(AIObjectiveManager manager) =>
            (manager.CurrentOrder is AIObjectiveExtinguishFires order && order.Priority > 0f) || manager.HasActiveObjective<AIObjectiveExtinguishFire>();

        /// <summary>The room is unsafe for the bot only because of fire (water, air, pressure and enemies are fine).</summary>
        internal static bool UnsafeOnlyForFire(Character c, Hull hull) =>
            hull != null && HumanAIController.CalculateHullSafety(hull, null, c, ignoreOxygen: HumanAIController.HasDivingGear(c), ignoreFire: true) > UnsafeSafety;

        /// <summary>
        /// A patient in the flames' reach isn't a target for automatic first aid (the medic's either): the fire team puts
        /// out the fire around them first. Going in burned the rescuer down too. A player's first-aid order still goes.
        /// </summary>
        internal static bool BlocksRescue(Character rescuer, Character patient, bool ordered) =>
            On && !ordered && patient != null && rescuer != patient && Config.IsManagedBot(rescuer) && Exposed(patient);

        /// <summary>A leak inside the flames' reach (plus the standoff) isn't for a managed bot without a leak order: vanilla welds in the fire.</summary>
        internal static bool LeakInFire(Gap gap, Character c)
        {
            if (!On || gap == null || c == null || !Config.IsManagedBot(c)) { return false; }
            if (c.AIController is HumanAIController ai && ai.ObjectiveManager.HasOrder<AIObjectiveFixLeaks>()) { return false; }
            return InDanger(gap.WorldPosition, Settings.Standoff, gap.linkedTo.OfType<Hull>().FirstOrDefault());
        }

        /// <summary>A badly hurt bot leaves fires to others while there is anyone else for the fire team.</summary>
        internal static bool WoundedLeaveFires => On && FireFighting.HasHealthyCandidate;

        /// <summary>Its own burns wait while it fights a fire only out of the flames and well enough.</summary>
        internal static bool BurnsCanWait(Character c) =>
            !On || (!Exposed(c) && c.MaxVitality > 0f && c.Vitality / c.MaxVitality * 100f >= Math.Max(75f, Settings.FightVitality + 15f));
    }
}
