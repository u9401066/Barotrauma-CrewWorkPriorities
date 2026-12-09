using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The reactor fuel settings.</summary>
    internal static partial class ReactorFuel
    {
        /// <summary>&lt;ReactorFuel&gt;: swap a worn fuel rod before it runs out, take out what's too much.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>The weakest rod is swapped at this much left (%). At 10 % and below it can still be recycled.</summary>
            public static float Low = 10f;
            /// <summary>Or when, at the current burn rate, it would run out within this many seconds.</summary>
            public static float Lead = 75f;
            /// <summary>
            /// A rod with at least this much left (%) counts as new; below it, as a leftover (2.20.7: used first, burnt up in
            /// peace). With &lt;ReactorFuel leftovers="false"&gt; a spare needs this much (or 20 %, if lower).
            /// </summary>
            public static float Fresh = 50f;
            /// <summary>Overheating with more fuel than the load needs: take the surplus rods out.</summary>
            public static bool Relieve = true;
            /// <summary>Automatic control keeps the heat steady when rods are added, taken out or burn out.</summary>
            public static bool Balance = true;
            /// <summary>Fuel for less than this many minutes (reactors plus spares, at the measured burn) is too little.</summary>
            public static float Reserve = 20f;
            /// <summary>With no burn measured yet: less than this many rods in all is too little.</summary>
            public static float ReserveRods = 2f;
            /// <summary>Say it on the radio at sea when the fuel gets that low.</summary>
            public static bool Warn = true;
            /// <summary>
            /// 2.20.7: the bot sent for a swap waits at the reactor until the worn rod is down to the recycle line (the vanilla
            /// recipe takes a rod at 10 % or less; never above &lt;ReactorFuel low&gt;), unless it would run out first: no more
            /// 11-13 % rods nobody can reload or recycle. false: swapped when the bot gets there (2.20.6).
            /// </summary>
            public static bool Wait = true;
            /// <summary>
            /// 2.20.7: a leftover rod (with &lt;ReactorFuel leftovers&gt;: any rod below "fresh" with fuel left; without: 10-19 %)
            /// is loaded as an extra rod next to the others on automatic control while they carry the load (the balance keeps
            /// the heat), and burns up; one extra at a time, the most used first.
            /// </summary>
            public static bool BurnUp = true;
            /// <summary>
            /// 2.20.7: a rod's heat doesn't depend on how worn it is, so any rod with fuel left is as good as a new one: a swap
            /// (or a free slot) takes the most used rod that keeps the load for &lt;ReactorFuel lead&gt; seconds and is worth the
            /// trip (burns 4 lead times, 5 minutes at least: smaller leftovers are burnt up in peace, else kept as the last resort, recycled only at or below
            /// the recycle line), a new one only
            /// when no leftover can; from the cabinets, the floors, the bot's own pockets, and the station's (only as the
            /// ownership boundary allows: none of the sub's own left). false: 2.20.6's choice (20 % and up, by heat).
            /// </summary>
            public static bool Leftovers = true;
            /// <summary>A loose rod with this much left (%) or less counts as burnt out (a trip for a few seconds of fuel isn't worth it).</summary>
            public static float MinLeft = 0.5f;
            /// <summary>
            /// 2.20.7: burn rods down instead of pulling them early. On automatic control with a free slot, the next rod goes
            /// in next to the weakest before it runs out and the weakest burns to 0 (taken out on a later visit); without a
            /// free slot (or on manual control) one for one, waiting for the recycle line (&lt;ReactorFuel wait&gt;). Due when the
            /// weakest won't last &lt;ReactorFuel lead&gt; seconds and the rods that do no longer carry the load. false: 2.20.6/phase A
            /// timing (&lt;ReactorFuel low&gt;, lead).
            /// </summary>
            public static bool BurnDown = true;
            /// <summary>
            /// 2.20.7: what comes out of a reactor is put away by the one who took it out: a burnt-out rod goes to the empties
            /// (recycling), else its kind's home; a rod with fuel left to the rods' home, to be used first next time.
            /// false: vanilla's put-away (2.20.6).
            /// </summary>
            public static bool PutAway = true;
            /// <summary>
            /// 2.21.0, the reactor warden (the Fuel kind of the work board): on a main-sub reactor that can only swap one for
            /// one, one bot minds the last stretch of a rod (or a leftover), the next rod staged, near the reactor, and swaps at
            /// about 0 % (<see cref="SwapAt"/>). Also turns on the fixes D1-D4 (rods judged in condition points, the burn read
            /// exactly, fuel trips not deferred when the reactor would run dry, no rods from inside worn gear). false (or the
            /// board's fuel kind off): 2.20.7 exactly. The round-only switch of cwp_board legacy.
            /// </summary>
            public static bool Warden = true;
            /// <summary>Seconds the critical rod still lasts (expected) when a warden starts minding it (a leftover is minded whatever it lasts).</summary>
            public static float Horizon = 180f;
            /// <summary>The farthest the warden may be from the reactor, in walking seconds (less when the safe seconds run short).</summary>
            public static float Leash = 45f;
            /// <summary>Seconds kept in hand on top of walking back and fetching the rod.</summary>
            public static float Margin = 15f;
            /// <summary>The warden swaps when the rod has this many seconds left at the burn now, while the other live rods carry the load.</summary>
            public static float SwapAt = 1f;
            /// <summary>...and this many on the last live rod (its death darkens the reactor).</summary>
            public static float LastSwapAt = 5f;
            /// <summary>Where the next rod waits: "auto" (reserved in its home cabinet when that is within <see cref="StageWalk"/> of the reactor, else in the warden's pocket), "pocket" or "cabinet" (reserved wherever it lies in a cabinet).</summary>
            public static string Stage = "auto";
            /// <summary>The home cabinet is close enough to reserve the rod in place (walking seconds to the reactor's room).</summary>
            public static float StageWalk = 8f;
            /// <summary>Leftovers that only last the staging round trip are loaded one after another while a warden feeds the reactor (false: a leftover must be worth a refuel trip, as 2.20.7).</summary>
            public static bool Chain = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Low = r.Float("low", 10f, 1f, 50f);
                Lead = r.Float("lead", 75f, 0f, 600f);
                Fresh = r.Float("fresh", 50f, 10f, 100f);
                Relieve = r.Bool("relieve", true);
                Balance = r.Bool("balance", true);
                Reserve = r.Float("reserve", 20f, 0f, 600f);
                ReserveRods = r.Float("reserverods", 2f, 0f, 20f);
                Warn = r.Bool("warn", true);
                Wait = r.Bool("wait", true);
                BurnUp = r.Bool("burnup", true);
                Leftovers = r.Bool("leftovers", true);
                MinLeft = r.Float("minleft", 0.5f, 0f, 10f);
                BurnDown = r.Bool("burndown", true);
                PutAway = r.Bool("putaway", true);
                Warden = r.Bool("warden", true);
                Horizon = r.Float("horizon", 180f, 60f, 1200f);
                Leash = r.Float("leash", 45f, 10f, 120f);
                Margin = r.Float("margin", 15f, 5f, 60f);
                SwapAt = r.Float("swapat", 1f, 0.5f, 10f);
                LastSwapAt = r.Float("lastswapat", 5f, 0.5f, 30f);
                Stage = r.Choice("stage", "auto", "auto", "pocket", "cabinet");
                StageWalk = r.Float("stagewalk", 8f, 0f, 30f);
                Chain = r.Bool("chain", true);
            }
        }
    }
}
