using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Diving gear for managed bots on our own sub: suit up when water comes in, swap the tank before it runs dry,
    /// keep the gear on between wet rooms and put it away (never drop it) once it isn't needed any more.
    /// </summary>
    internal static partial class DivingGear
    {
        internal static Module Register() => new Module("潛水裝")
        {
            Reset = Reset,
            Patches = p =>
            {
                p.Patch(typeof(HumanAIController), nameof(HumanAIController.NeedsDivingGear), typeof(DivingGear), postfix: nameof(NeedsSuitPostfix));
                // 2.22.2 M4: the one UnequipUnnecessaryItems patch ("UnequipGate"): the suit rule, then FireFighting's extinguisher hold.
                p.Patch(typeof(HumanAIController), "UnequipUnnecessaryItems", typeof(DivingGear), prefix: nameof(UnequipPrefix), postfix: nameof(UnequipPostfix));
            }
        };

        private const double DiveRetryInterval = 30.0;
        private const float TankSwapCondition = 25f;
        /// <summary>Tanks at or above this count as full enough to swap in or carry as a spare.</summary>
        private const float TankFullCondition = 50f;
        /// <summary>Swap once the worn tank would run dry within this many seconds at the current use rate.</summary>
        private const float TankSwapSeconds = 60f;
        private const double SpareRetryInterval = 60.0;
        /// <summary>Gear stays on this long after it was last needed, so it isn't taken off between two wet rooms.</summary>
        private const double KeepTime = 30.0;
        /// <summary>The bot's own room (or its pool of dry rooms) full within this many seconds: suit up before the crew-wide alarm.</summary>
        internal const float OwnSoon = 60f;
        /// <summary>The own-room reason holds this long after it was last true (the bot walks out of the room to its suit).</summary>
        private const double OwnHold = 30.0;
        private static ref int ownTrips => ref Mine.ownTrips;
        private static readonly Identifier MobileContainer = "mobilecontainer".ToIdentifier();
        private static readonly Identifier[] DivingTags = new[] { "diving", "deepdiving", "lightdiving" }.Select(s => s.ToIdentifier()).ToArray();

        private sealed class DiveState
        {
            public AIObjective Dive;
            public bool DiveSuit;
            /// <summary>No diving suit could be reached during this flood: settle for a mask.</summary>
            public bool SuitUnavailable;
            public double NextDive;
            public double NextTank;
            public double NextSpare;
            /// <summary>Last sampled worn tank level (-1: none) and its drain in % per second.</summary>
            public float TankLevel = -1f;
            public double TankTime;
            public float TankRate;
            /// <summary>Last time the worn gear was needed (water, bad air, a task that wants it on).</summary>
            public double LastNeeded = double.NegativeInfinity;
            /// <summary>Last time the bot's own room was about to flood (<see cref="CheckOwn"/>), which room, and whether by its own breach.</summary>
            public double OwnAt = double.NegativeInfinity;
            public Hull OwnRoom;
            public bool OwnBreach;
            /// <summary>Already said the gear waits for a quiet moment to be put away.</summary>
            public bool StowNoted;
            /// <summary>The trip putting an unneeded suit away, and when to look again after none could be found.</summary>
            public AIObjective Stow;
            public ItemContainer StowContainer;
            /// <summary>Why the suit is still on (for the dev harness).</summary>
            public string StowReason;
            public double NextStow;
            public int StowFailures;
            /// <summary>2.21.0: the suit trip's and the stow trip's leases (pinned to the wearer), and whether their deferral was said.</summary>
            public BoardLease SuitLease, StowLease;
            public bool SuitDeferSaid, StowDeferSaid;
            /// <summary>2.21.0: when the suit trip's deferral was last weighed (the smoke check's grace for a change not yet acted on).</summary>
            public double SuitCheckedAt = double.NegativeInfinity;
            /// <summary>2.21.1 (G-03): the lead ending this trip's deferral was said (once per trip).</summary>
            public bool SuitLeadSaid;
            /// <summary>2.22.9 (§3.9): since when the dive trip waits for the bot's kept carry (NaN: it doesn't).</summary>
            public double CarryHeldSince = double.NaN;
            /// <summary>2.22.9 (§3.9): the held trip is a tank swap (else a suit or mask), for the time-out line.</summary>
            public bool CarryHeldTank;
        }

        /// <summary>
        /// Putting an unneeded suit away: above the turret watch (50), the helm (52) and ammo runs (53), which kept the
        /// watch gunner and the helmsman suited for the rest of the trip after a fight (the tank draining all the while),
        /// below fixing leaks and emergencies. Only in peace, so it is a short trip that rarely interrupts anything.
        /// </summary>
        private const float StowPriority = 54f;
        private const double StowRetryInterval = 30.0;

        /// <summary>Dev harness only: vanilla's own unequip is held back for this bot, as CWP's chores do in play.</summary>
        internal static Character TestBlockVanilla;

        private static Dictionary<Character, DiveState> states => Mine.states;

        private const double RationInterval = 2.0;
        private const double RationNoteInterval = 60.0;
        private static readonly Identifier MechanicalSkill = "mechanical".ToIdentifier();
        /// <summary>Bots told to settle for a mask this flood: fewer free suits aboard than bots without one.</summary>
        private static HashSet<Character> rationed => Mine.rationed;
        private static ref double nextRation => ref Mine.nextRation;
        private static ref double lastRationNote => ref Mine.lastRationNote;
        private static ref string rationNote => ref Mine.rationNote;

        public static void Reset()
        {
            states.Clear();
            rationed.Clear();
            ownTrips = 0;
            ResetCarryHold();
            nextRation = 0.0;
            lastRationNote = double.NegativeInfinity;
            rationNote = null;
        }

        private static DiveState Get(Character character)
        {
            if (!states.TryGetValue(character, out var state))
            {
                if (states.Count > 256) { states.Clear(); }
                state = new DiveState();
                states[character] = state;
            }
            return state;
        }

        public static bool IsDivingGear(Item item) => item != null && DivingTags.Any(item.HasTag);

        /// <summary>No diving suit could be reached during this flood: the bot settles for a mask.</summary>
        public static bool SuitUnavailable(Character character) => states.TryGetValue(character, out var state) && state.SuitUnavailable;

        /// <summary>The suit run found the bot a suit in time: it goes for suits again (not the mask) this flood.</summary>
        internal static void SuitFound(Character character)
        {
            if (states.TryGetValue(character, out var state)) { state.SuitUnavailable = false; }
        }

        /// <summary>For cwp_status.</summary>
        internal static string Summary() =>
            $"潛水裝：全船警報前自己房間進水先穿 {ownTrips} 次、抱傷患時延後換裝 {CarryHolds} 次（逾時放行 {CarryHoldsTimedOut}）";

        /// <summary>The bot leaves the few suits aboard to crewmates who need them more and takes a mask.</summary>
        public static bool SuitYielded(Character character) => rationed.Contains(character);

        /// <summary>The bot is on its way to a diving suit (or mask) because water is coming in.</summary>
        public static bool FetchingDivingGear(AIObjectiveManager manager, Character character) =>
            states.TryGetValue(character, out var state) && state.Dive is AIObjectiveFindDivingGear dive &&
            !dive.IsCompleted && !dive.Abandon && manager.Objectives.Contains(dive);

        /// <summary>
        /// Water coming in: when vanilla sends a managed bot without any diving gear for some (room over 60% water, low
        /// oxygen), it fetches a suit rather than a mask. Vanilla only asks for a suit once the pressure is already lethal,
        /// too late to walk to the locker, and a mask doesn't survive the room filling up. With no suit within reach this
        /// flood (or vanilla failing to find one) the mask is still the fallback. Also for a bot whose own room floods soon
        /// before the crew-wide alarm (<see cref="OwnFlood"/>).
        /// </summary>
        public static void NeedsSuitPostfix(HumanAIController __instance, ref bool needsSuit, ref bool __result)
        {
            try
            {
                if (!__result || needsSuit || !Config.Enabled || !Config.IsAuthority) { return; }
                var character = __instance.Character;
                if (character == null || character.IsImmuneToPressure || !Config.IsManagedBot(character) || !SuitUpFor(character)) { return; }
                if (SuitUnavailable(character) || SuitYielded(character) ||
                    HumanAIController.HasDivingGear(character, conditionPercentage: 0f, requireOxygenTank: false)) { return; }
                needsSuit = true;
            }
            catch (Exception e) { ModLog.Error("NeedsDivingGear", e); }
        }

        /// <summary>
        /// 2.22.2 M4 (SPEC-2.22.2 §4 M4, "UnequipGate"): the one prefix of HumanAIController.UnequipUnnecessaryItems. DivingGear
        /// and FireFighting patched it at the same priority, DivingGear first; HarmonyX ran both prefixes every time and both
        /// postfixes even when the original was skipped. So here: the suit rule, then the extinguisher hold; the hold's restore
        /// is the postfix, which runs whatever the suit rule answered.
        /// </summary>
        public static bool UnequipPrefix(HumanAIController __instance, out List<Item> __state)
        {
            bool runOriginal = SuitKeep(__instance);
            FireFighting.KeepExtinguisherPrefix(__instance, out __state);
            return runOriginal;
        }

        /// <summary>The extinguisher hold's restore (FireFighting), after the original or its skip.</summary>
        public static void UnequipPostfix(List<Item> __state) => FireFighting.KeepExtinguisherPostfix(__state);

        /// <summary>
        /// Vanilla takes diving gear off as soon as the bot's room is dry, so a bot going between wet rooms keeps taking
        /// it off and fetching it again; and when busy (any task at run priority, i.e. nearly all work) it drops the suit
        /// on the floor instead of putting it away. Managed bots at home (our own sub, our station joined to it) keep it on while flooding and for
        /// <see cref="KeepTime"/> after it was last needed; after that it comes off at the next quiet moment, when vanilla
        /// puts it in a locker. Vanilla still runs when the bot is short of air (it drops an empty suit to breathe).
        /// </summary>
        private static bool SuitKeep(HumanAIController __instance)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority) { return true; }
                var character = __instance.Character;
                if (character != null && !character.IsLowInOxygen && (OutsideRescue.IsRescuer(character) || WeldReach.OutsideWelder(character))) { return false; }
                if (character != null && character == TestBlockVanilla) { return false; }
                if (character == null || character.IsLowInOxygen || !Config.IsManagedBot(character) || !Loadout.AtHome(character)) { return true; }
                if (!HumanAIController.HasDivingGear(character, conditionPercentage: 0f, requireOxygenTank: false)) { return true; }
                // The other home place's suit or mask: never vanilla's unequip (the ownership guard finds no locker for it
                // here and vanilla would drop it on this floor). The stowing takes it back while the station is joined;
                // until then it stays on.
                if (WornDivingGear(character, out _) is Item worn && HomeScope.Station != null &&
                    !HomeScope.MayStore(HomeScope.Origin(worn, quiet: true), HomeScope.PlaceOf(character.Submarine))) { return false; }
                var state = Get(character);
                double now = GameClock.Now;
                if (NeedsGear(__instance, character))
                {
                    state.LastNeeded = now;
                    state.StowNoted = false;
                }
                if (now - state.LastNeeded < SuitHold(character)) { return false; }
                if (__instance.ObjectiveManager.GetCurrentPriority() < AIObjectiveManager.RunPriority) { return true; }
                if (!state.StowNoted)
                {
                    state.StowNoted = true;
                    Log.Line($"[CWP] {character.Name}：不再需要潛水裝，手上工作告一段落再收進櫃子（原版忙時會直接丟在地上）", Color.LightBlue);
                }
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("UnequipUnnecessaryItems", e);
                return true;
            }
        }

        /// <summary>The bot needs its diving gear on right now (water, a wet, airless or deadly room, a task that wants it).</summary>
        internal static bool NeedsWornGear(Character character) =>
            character?.AIController is HumanAIController ai && NeedsGear(ai, character);

        /// <summary>A reason to keep the suit on right now that a dry airlock isn't: flooding, water, pressure, bad air, a task that wants it.</summary>
        private static bool Endangered(HumanAIController ai, Character character)
        {
            if (SuitUpFor(character) || character.AnimController.InWater || character.AnimController.HeadInWater) { return true; }
            var hull = character.CurrentHull;
            if (hull == null || hull.LethalPressure > 0f || hull.WaterPercentage > 60f || hull.OxygenPercentage < 40f) { return true; }
            var current = ai.ObjectiveManager.CurrentObjective;
            return current != null && current.GetSubObjectivesRecursive(includingSelf: true).Any(o => o.KeepDivingGearOn);
        }

        /// <summary>Water coming in, the bot in water, a wet/airless/deadly room, or a task that wants the gear on.</summary>
        private static bool NeedsGear(HumanAIController ai, Character character)
        {
            if (SuitUpFor(character) || character.AnimController.InWater || character.AnimController.HeadInWater) { return true; }
            var hull = character.CurrentHull;
            // Vanilla keeps the gear on below 40% oxygen too.
            if (hull == null || hull.IsWetRoom || hull.LethalPressure > 0f || hull.WaterPercentage > 60f || hull.OxygenPercentage < 40f)
            {
                return true;
            }
            var current = ai.ObjectiveManager.CurrentObjective;
            return current != null && current.GetSubObjectivesRecursive(includingSelf: true).Any(o => o.KeepDivingGearOn);
        }
    }
}
