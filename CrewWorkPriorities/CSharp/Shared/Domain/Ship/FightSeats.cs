// 2.25.2 (package F; final review F5). Pure: BCL only, the time is a parameter. From the split of every update to who really changes
// seats: salvos are irregular, a forecast flickers, and a gunner who walks to a leak and back does neither. The game
// (Combat/Turrets/Gunnery.Balance.cs) and the closed loop of inspect.ps1 fight step the same code.
using System;

namespace CrewWorkPriorities
{
    /// <summary>The seats at the guns over time: when a gunner is called off, when another one is sent.</summary>
    internal struct FightSeats
    {
        /// <summary>
        /// How long a forecast must ask for fewer guns before a gunner is called off: a twelfth of the time the ship as it is still
        /// has, within these bounds (s); at once at the lower one when something else needs the hand. (APPROX A-25.20, tried in the closed loop.)
        /// </summary>
        public const double CallOffSoonest = 4.0, CallOffLatest = 20.0, CallOffShare = 12.0;
        /// <summary>How long a forecast must ask for another gun, the very first one aside (s; APPROX A-25.20, tried in the closed loop).</summary>
        public const double MoreHold = 10.0;

        private bool started, askedFewer, askedMore, rested;
        private double fewerSince, moreSince;

        /// <summary>The last forecast (of the split that was chosen, not of the one held).</summary>
        public FightForecast Forecast;
        /// <summary>A gunner is called off now for the leaks or for something that kills the ship first.</summary>
        public bool CallOff;

        /// <summary>
        /// One update: the guns to man from <see cref="FightRepairFacts.GunsHeld"/>. The first gun is sent for at once (nobody sat
        /// at one yet), every other change waits for its hold.
        /// </summary>
        public int Step(ref FightRepairFacts f, double now)
        {
            f.WasAfloat = !started || Forecast.Outcome == FightOutcome.Afloat;
            started = true;
            Forecast = FightRepair.Choose(f);
            int held = f.GunsHeld, wants = Forecast.Guns;
            CallOff = false;
            if (wants < held)
            {
                askedMore = false;
                if (!askedFewer) { (askedFewer, fewerSince) = (true, now); }
                var stays = FightRepair.Play(f, held);
                double hold = held > FightRepair.MostGuns(f) ? CallOffSoonest : Math.Clamp(stays.Lasts / CallOffShare, CallOffSoonest, CallOffLatest);
                // R20 hold: the wish for fewer guns must last
                if (now - fewerSince < hold) { return held; }
                (CallOff, askedFewer, rested) = (true, false, true);
                return wants;
            }
            askedFewer = false;
            if (wants == held) { askedMore = false; return held; }
            if (!askedMore) { (askedMore, moreSince) = (true, now); }
            if ((held > 0 || rested) && now - moreSince < MoreHold) { return held; }
            askedMore = false;
            return wants;
        }
    }
}
