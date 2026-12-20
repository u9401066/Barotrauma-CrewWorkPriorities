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
        /// <summary>Vanilla's hull safety below which a room counts as unsafe (HumanAIController.UnsafeHulls).</summary>
        private const float UnsafeSafety = 40f;
        /// <summary>Breathable without diving gear (vanilla's low-oxygen line).</summary>
        private const float BreathableOxygen = 30f;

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
            verdicts.Clear();
            flips = 0;
            ResetContain();
        }

        /// <summary>A burning room the crew can't win: nobody goes in, and its doors get shut (<see cref="DoorControl"/>).</summary>
        internal static bool Containing(Hull hull) => hull != null && containing.Contains(hull);

        /// <summary>2.22.9 recheck 2 (r2a-1): this burning room's fire is judged as "nobody can safely get there" now.</summary>
        internal static bool NoHands(Hull hull) => hull != null && rooms.TryGetValue(hull, out var room) && room.NoHands;

        internal static IReadOnlyCollection<Hull> ContainedRooms => containing;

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

        /// <summary>Only a spot in the flames' reach, and the fire measured not shrinking (<see cref="Holding"/>).</summary>
        private const string InReachHeld = "噴了沒變小、只剩火焰範圍內的站位";

        private static string Check(Character c, Hull hull)
        {
            // The badly hurt leave fires to others; with nobody else, one may still put out the fire in its own room.
            if (Casualty.IsWounded(c) && (FireFighting.HasHealthyCandidate || c.CurrentHull != hull)) { return "傷兵"; }
            if (Escaping(c)) { return "剛退出火場"; }
            if (RetreatedForLife(c)) { return "剛撐不住退出來"; }
            if (hull.OxygenPercentage < BreathableOxygen && !HumanAIController.HasDivingGear(c)) { return "缺氧、沒有潛水裝備"; }
            if (Stand(c, hull, out _, out float budget)) { return budget > 0f && Holding(hull) ? InReachHeld : null; }
            float vitality = c.MaxVitality > 0f ? c.Vitality / c.MaxVitality * 100f : 100f;
            return vitality < Settings.FightVitality ? $"沒有範圍外的站位，生命 {vitality:0}% 不夠在範圍內噴" : "沒有安全的站位";
        }

        /// <summary>
        /// Vanilla's fire-fighting loop asks this per room: a managed bot without a fire order leaves the rooms it may not
        /// fight. A fire in our station (2.20.6) is life-critical work at home, but during a departure recall only for a bot
        /// already in the station (<see cref="HomeScope.MayWorkAt"/>, with fire safety off too).
        /// </summary>
        public static void FireTargetPostfix(Hull hull, Character character, ref bool __result)
        {
            if (!__result || hull == null || character == null) { return; }
            try
            {
                if (!Config.IsManagedBot(character) || character.AIController is not HumanAIController ai) { return; }
                if (ai.ObjectiveManager.HasOrder<AIObjectiveExtinguishFires>()) { return; }
                // 2.21.0: the reactor warden doesn't walk beyond its leash for a fire (Board/Roster).
                if (Config.IsAuthority && Roster.TetherBlocks(character, hull))
                {
                    __result = false;
                    return;
                }
                if (Config.IsAuthority && !HomeScope.MayWorkAt(character, hull.Submarine, HomeWork.Fire, lifeCritical: true))
                {
                    __result = false;
                    return;
                }
                if (!On || MayFight(character, hull)) { return; }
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
            Log.Line($"[CWP 火場] {c.Name} 不去 {Storage.HullName(hull)} 滅火：{why}", Color.LightBlue);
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
        /// The rooms of a compartment being shut in (<see cref="KeptOut"/>) are unsafe too, so routine work doesn't walk
        /// an evacuee straight back in.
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
                if (KeptOut(containedArea.Contains(hull), __instance.ObjectiveManager.HasOrders(), ReactorTrip(character)))
                {
                    __result = Math.Min(__result, ShutInSafety);
                    return;
                }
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

        /// <summary>
        /// A leak inside the flames' reach (plus the standoff), or in a compartment being shut in, isn't for a managed bot
        /// without a leak order: vanilla welds in the fire.
        /// </summary>
        internal static bool LeakInFire(Gap gap, Character c)
        {
            if (!On || gap == null || c == null || !Config.IsManagedBot(c)) { return false; }
            if (c.AIController is HumanAIController ai && ai.ObjectiveManager.HasOrder<AIObjectiveFixLeaks>()) { return false; }
            if (gap.linkedTo.OfType<Hull>().Any(ShutIn)) { return true; }
            return InDanger(gap.WorldPosition, Settings.Standoff, gap.linkedTo.OfType<Hull>().FirstOrDefault());
        }

        /// <summary>A badly hurt bot leaves fires to others while there is anyone else for the fire team.</summary>
        internal static bool WoundedLeaveFires => On && FireFighting.HasHealthyCandidate;

        /// <summary>Its own burns wait while it fights a fire only out of the flames and well enough.</summary>
        internal static bool BurnsCanWait(Character c) =>
            !On || (!Exposed(c) && c.MaxVitality > 0f && c.Vitality / c.MaxVitality * 100f >= Math.Max(75f, Settings.FightVitality + 15f));
    }
}
