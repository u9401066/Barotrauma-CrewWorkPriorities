using System;

namespace CrewWorkPriorities
{
    /// <summary>Which of the sub's machines the upkeep looks after (&lt;Refuel sub&gt;).</summary>
    internal enum SubRefuel { Off, Critical, All }

    /// <summary>
    /// The pure rules of the machine upkeep, apart from the game so the self-test can check them: which machines, what may
    /// go into one, when it is due, when it is life-critical, the order, which spare and which bot.
    /// </summary>
    internal static partial class Refuel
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
        /// <summary>A room warned about is warned about again only after its air came back this much (%) above the line.</summary>
        internal const float ReArm = 10f;

        /// <summary>
        /// The upkeep looks after this machine (checked by cwp:selftest): the station's when &lt;Refuel station&gt; is on; the
        /// sub's all, none, or by default only while its swap is life-critical (a healthy generator, ethanol that is also a
        /// crafting material, is left alone, so a ship with no station is almost as before).
        /// </summary>
        internal static bool Wanted(HomePlace place, bool station, SubRefuel sub, bool critical) =>
            place == HomePlace.Station ? station : place == HomePlace.Sub && (sub == SubRefuel.All || (sub == SubRefuel.Critical && critical));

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
        /// The swap is life-critical (just below the reactor's refuel instead of a chore): an oxygen machine, people in its
        /// place, and the air already failing where they are, or the source empty, running out within
        /// <paramref name="lead"/> seconds, or below its threshold with no burn measured yet. Checked by cwp:selftest.
        /// </summary>
        internal static bool Critical(bool oxygen, bool peopleInside, bool airFailing, float level, float threshold, float secondsLeft, float lead) =>
            oxygen && peopleInside && (airFailing || level <= 0f || secondsLeft <= lead || (float.IsPositiveInfinity(secondsLeft) && level < threshold));

        /// <summary>
        /// The order machines are tended in (lower first; checked by cwp:selftest): the home order
        /// (<see cref="HomeScope.Rank"/>: life-critical anywhere, then the sub, then the station), and within one rank the
        /// oxygen machines before the others, so the ethanol never takes the last free hand from the air.
        /// </summary>
        internal static int Order(bool critical, HomePlace place, bool oxygen) => HomeScope.Rank(critical, place) * 2 + (oxygen ? 0 : 1);

        /// <summary>A spare worth fetching: well above the threshold and clearly fuller than what it replaces. Checked by cwp:selftest.</summary>
        internal static bool SpareWorth(float spare, float current, float threshold) =>
            spare >= Math.Max(threshold + SpareMargin, current + SpareGain);

        /// <summary>
        /// Which spare first among those the draw allows: the fullest, the nearer among nearly full ones (every 10 m costs
        /// a point, at most 9). Checked by cwp:selftest.
        /// </summary>
        internal static float SpareScore(float condition, float distance) => condition - Math.Min(distance / 1000f, 9f);

        /// <summary>
        /// A bot can walk to the machine (checked by cwp:selftest): one that may work for the life tier
        /// (<see cref="HomeScope.Available"/>: on or joined to the main sub, or left in our station while it counts) and
        /// is on the machine's sub or one connected to it. Undocked, the bots aboard would need a path outside (vanilla's
        /// go-to gives up), so only those left in the station go.
        /// </summary>
        internal static bool MayGo(bool available, bool sameSub, bool connected) => available && (sameSub || connected);

        /// <summary>
        /// A bot already on one of these swaps may be taken off it for another: only for a life-critical one, from one
        /// that isn't (the ethanol must not keep the last free hand from the air). Checked by cwp:selftest.
        /// </summary>
        internal static bool Preempts(bool critical, bool heldCritical) => critical && !heldCritical;

        /// <summary>Too few spares left to last until the next visit: only for a kind of machine there is. Checked by cwp:selftest.</summary>
        internal static bool SparesShort(int machines, int spares, int want) => machines > 0 && spares < want;

        /// <summary>A room warned about may be warned about again: its air came back <see cref="ReArm"/> above the line. Checked by cwp:selftest.</summary>
        internal static bool Rearmed(float oxygen, float airWarn) => oxygen >= airWarn + ReArm;

        /// <summary>
        /// Why a spare is taken for the machine (<see cref="HomeScope.MayDraw"/>): a life-critical oxygen swap is a Critical
        /// need (it may draw from the other place above its reserve); every other swap, the station's reactor or generator
        /// fuel included, is Normal and stays within its place.
        /// </summary>
        internal static DrawNeed NeedOf(bool critical) => critical ? DrawNeed.Critical : DrawNeed.Normal;

        /// <summary>
        /// 2.20.7, fuel nothing refills (a generator's ethanol): due when empty, or once it would run out within
        /// <paramref name="fuelLead"/> seconds at the measured burn; with no burn measured (or the lead off) below
        /// <paramref name="threshold"/>. 2.20.5/6 took it out at 25 %, and that quarter bottle was never used again.
        /// </summary>
        internal static bool FuelDue(float level, float threshold, float secondsLeft, float fuelLead) =>
            level <= 0f || (fuelLead > 0f && !float.IsPositiveInfinity(secondsLeft) ? secondsLeft <= fuelLead : level < threshold);

        /// <summary>
        /// The level at which fuel nothing refills is due again (for "is this spare worth it"): what the lead takes at the
        /// measured burn, never below the threshold.
        /// </summary>
        internal static float FuelDueLevel(float threshold, float rate, float fuelLead) =>
            fuelLead > 0f && rate > MinRate ? Math.Max(threshold, rate * fuelLead) : threshold;

        /// <summary>
        /// A spare of fuel nothing refills is worth the trip when it lasts clearly past the next due point
        /// (<paramref name="wantAbove"/> + <see cref="SpareMargin"/>) and is clearly fuller than what is in: a bottle left at
        /// a quarter is used, not just the full ones.
        /// </summary>
        internal static bool FuelSpareWorth(float spare, float current, float wantAbove) =>
            spare >= Math.Max(wantAbove, current) + SpareMargin;

        /// <summary>
        /// Which spare of fuel nothing refills first: the emptiest worth it (partly used bottles are used up first, a
        /// full one keeps), the nearer among about as empty ones.
        /// </summary>
        internal static float FuelSpareScore(float condition, float distance) => -condition - Math.Min(distance / 1000f, 9f);

        /// <summary>
        /// Leaving home (2.20.7): a station machine below its leave level (&lt;Refuel leaveoxygen leavefuel&gt;, 0 = off) is
        /// topped up even though it isn't due, so the saved station holds out until the next visit.
        /// </summary>
        internal static bool TopUpDue(float level, float leave) => leave > 0f && level < leave;
    }
}
