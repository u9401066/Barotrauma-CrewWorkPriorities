using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The pure rules of the outpost's upkeep, apart from the game so the self-test can check them: what may go into a
    /// machine, when it is due, when it is life-critical, which spare and which bot.
    /// </summary>
    internal static partial class HomePort
    {
        /// <summary>A spare is only worth the trip when it is this much (%) fuller than what is in the machine.</summary>
        internal const float SpareGain = 25f;
        /// <summary>And this much (%) above the machine's threshold, or the next swap would be due at once.</summary>
        internal const float SpareMargin = 15f;
        /// <summary>
        /// With the air failing where people are, an oxygen source below this (%) is swapped before its threshold: the DLC's
        /// dispenser gives less than a third of its air below half a tank. Not higher, or a machine that can't keep up with a
        /// crowd anyway would have its tank changed every half minute.
        /// </summary>
        internal const float TopUpBelow = 50f;
        /// <summary>A burn slower than this (% a second) is no burn: a generator nothing draws power from.</summary>
        internal const float MinRate = 0.001f;
        /// <summary>Someone already inside the outpost counts as this many metres closer.</summary>
        internal const float InsideBonus = 30f;
        /// <summary>The caregiver goes only when nobody else can: its patients come first.</summary>
        internal const float CaregiverPenalty = 10000f;

        /// <summary>
        /// The item may go into the machine's fuel slot: a containable rule that lets bots refill it matches, none that
        /// forbids bots (AllowBotRefills="false": the dispenser's welding fuel and incendium, which take the air away)
        /// does, and an oxygen machine only ever gets an oxygen source. Checked by cwp:selftest.
        /// </summary>
        internal static bool Fits(bool allowed, bool forbidden, bool oxygenMachine, bool oxygenItem) =>
            allowed && !forbidden && (!oxygenMachine || oxygenItem);

        /// <summary>Seconds until the fuel in the machine is gone at the measured burn (infinite while none is measured). Checked by cwp:selftest.</summary>
        internal static float SecondsLeft(float level, float rate) =>
            level <= 0f ? 0f : rate > MinRate ? level / rate : float.PositiveInfinity;

        /// <summary>
        /// The machine wants a fresh one: empty (or holding something that doesn't belong, counted as 0), below its
        /// threshold, or for oxygen running out within <paramref name="lead"/> seconds or below <see cref="TopUpBelow"/> while
        /// the air where people are is failing. Checked by cwp:selftest.
        /// </summary>
        internal static bool Due(float level, float threshold, bool oxygen, bool airFailing, float secondsLeft, float lead) =>
            level <= 0f || level < threshold || (oxygen && (secondsLeft <= lead || (airFailing && level < TopUpBelow)));

        /// <summary>
        /// The swap is life-critical (just below the reactor's refuel instead of a chore): an oxygen machine, people in the
        /// outpost, and the air already failing where they are, or the source empty, running out within
        /// <paramref name="lead"/> seconds, or below its threshold with no burn measured yet. Checked by cwp:selftest.
        /// </summary>
        internal static bool Critical(bool oxygen, bool peopleInside, bool airFailing, float level, float threshold, float secondsLeft, float lead) =>
            oxygen && peopleInside && (airFailing || level <= 0f || secondsLeft <= lead || (float.IsPositiveInfinity(secondsLeft) && level < threshold));

        /// <summary>A room counts for the air: people in it or next door, and its oxygen below <paramref name="limit"/>. Checked by cwp:selftest.</summary>
        internal static bool AirFailing(float oxygen, bool occupied, bool nextToOccupied, float limit) =>
            (occupied || nextToOccupied) && oxygen < limit;

        /// <summary>A spare worth fetching: well above the threshold and clearly fuller than what it replaces. Checked by cwp:selftest.</summary>
        internal static bool SpareWorth(float spare, float current, float threshold) =>
            spare >= Math.Max(threshold + SpareMargin, current + SpareGain);

        /// <summary>
        /// Which spare first: the outpost's own before the sub's, then the fullest, the nearer among nearly full ones
        /// (every 10 m costs a point, at most 9). Checked by cwp:selftest.
        /// </summary>
        internal static float SpareScore(bool atOutpost, float condition, float distance) =>
            (atOutpost ? 1000f : 0f) + condition - Math.Min(distance / 1000f, 9f);

        /// <summary>
        /// Which bot goes (the highest score): the nearest, whoever is inside the outpost already counted
        /// <see cref="InsideBonus"/> metres closer, the caregiver only when nobody else can. Checked by cwp:selftest.
        /// </summary>
        internal static float BotScore(float distance, bool inOutpost, bool caregiver) =>
            -distance / 100f + (inOutpost ? InsideBonus : 0f) - (caregiver ? CaregiverPenalty : 0f);

        /// <summary>
        /// A bot can walk to the outpost's machine: it is at the outpost, or aboard one of our subs while the sub is docked
        /// there. Undocked, the bots aboard would need a path outside (vanilla's go-to gives up), so only those left at the
        /// outpost go. Checked by cwp:selftest.
        /// </summary>
        internal static bool MayGo(bool atOutpost, bool onCrewSub, bool docked) => atOutpost || (docked && onCrewSub);

        /// <summary>A spare can be fetched: the outpost's own, or the sub's while it is docked there. Checked by cwp:selftest.</summary>
        internal static bool SpareInReach(bool atOutpost, bool docked) => atOutpost || docked;

        /// <summary>
        /// A bot already on one of these swaps may be taken off it for another: only for a life-critical one, from one
        /// that isn't (the ethanol must not keep the last free hand from the air). Checked by cwp:selftest.
        /// </summary>
        internal static bool Preempts(bool critical, bool heldCritical) => critical && !heldCritical;

        /// <summary>Too few spares at the outpost to last until the next visit: only for a kind of machine it has. Checked by cwp:selftest.</summary>
        internal static bool SparesShort(int machines, int spares, int want) => machines > 0 && spares < want;
    }
}
