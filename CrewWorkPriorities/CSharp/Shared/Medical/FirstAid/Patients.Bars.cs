// 2.22.6 K1 (SPEC-2.22.6 §3.1 "one block reason, one source", §3.3 the appraisal's blocks): WhyNotTreat's rules as codes. The
// words for each code are built in one place (CarePlan.Explain.cs, CarePlan.BarWords); the 2.22.5 texts are unchanged, so the
// owner path (rescueboard off) reads exactly as before. The board's appraisal (Patients.Appraise.cs) asks the same codes with the
// cached rescue gate, and with <CareFixes rescueboard> on the Treat back-off is FailMemory's (Cooldowns.TreatBackOff, §3.11).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Why one bot may not treat one patient now (2.22.6: WhyNotTreat's rules as codes; the words are CarePlan.BarWords).</summary>
    internal enum TreatBar : byte
    {
        /// <summary>Nothing bars it.</summary>
        None,
        /// <summary>The patient is the bot itself (SelfCare is its own kind).</summary>
        Self,
        /// <summary>No AI or down itself.</summary>
        Unable,
        /// <summary>The roster's free test refused (its own words).</summary>
        Roster,
        /// <summary>Badly hurt itself (Casualty).</summary>
        Wounded,
        /// <summary>Off duty by Neurotrauma's signs.</summary>
        OffDuty,
        /// <summary>No rescue loop to treat with.</summary>
        NoRescue,
        /// <summary>Doesn't know of the patient (Awareness).</summary>
        Unaware,
        /// <summary>Passed over after a lease it didn't show up for (the Treat back-off).</summary>
        BackOff,
        /// <summary>Nothing it could give (the rescue gate).</summary>
        Gate,
        /// <summary>2.26.0: nothing it should give: every wound is being watched (the rescue gate, <see cref="Patients.LeftToHeal"/>).</summary>
        Watching,
        /// <summary>The home scope's station rule.</summary>
        Station,
        /// <summary>2.22.6: not a caregiver and no first aid in its profile (profile mode), or not for a patient who isn't a life (skill mode).</summary>
        NotCaregiver,
        /// <summary>2.22.6: a passenger or dweller the passengers' rule doesn't let it treat.</summary>
        Passenger,
        /// <summary>2.22.6: the patient is gone (dead or removed).</summary>
        Gone,
    }

    /// <summary>WhyNotTreat's rules as codes (2.22.6 §3.1, §3.3).</summary>
    internal static partial class Patients
    {
        /// <summary>
        /// The first rule that bars <paramref name="bot"/> from treating <paramref name="p"/> (2.21.0's order): itself, unable,
        /// the roster's free test (only with <paramref name="roster"/>: the board asked it already), hurt, off duty, no rescue
        /// loop, unaware, the back-off (FailMemory with rescueboard on, the owner's table off; never on the life floor's pass
        /// with treatbackoff on), the rescue gate (<paramref name="cached"/>: K2's per-second cache), the station rule.
        /// <paramref name="rosterWhy"/>: the roster's own words when it refused.
        /// </summary>
        internal static TreatBar Bar(Character bot, Character p, HumanAIController ai, bool floor, bool roster, bool cached, out string rosterWhy)
        {
            rosterWhy = null;
            if (bot == null || p == null || bot == p) { return TreatBar.Self; }
            if (ai == null || bot.IsIncapacitated) { return TreatBar.Unable; }
            if (roster)
            {
                // 2.22.10.1 review round 5 (medical-r5-1): priced as the published offer (Patients.Publish): a hold to renew is Life.
                var need = new FreeNeed(WorkKind.Treat, LifeAtStake(p) || Triage.WearingOff(p) ? WorkClass.Life : WorkClass.Support, float.NaN, p.CurrentHull,
                    FreeFlags.Aboard | FreeFlags.BothHands | (floor ? FreeFlags.LifeFloor : FreeFlags.None), FreeClaims.Escape);
                if (Roster.WhyNot(bot, need) is string why)
                {
                    rosterWhy = why;
                    return TreatBar.Roster;
                }
            }
            if (Casualty.IsWounded(bot)) { return TreatBar.Wounded; }
            if (Triage.OffDuty(bot)) { return TreatBar.OffDuty; }
            if (RescueLoop(ai) == null) { return TreatBar.NoRescue; }
            if (!Awareness.Knows(bot, Awareness.Kind.Patient, p)) { return TreatBar.Unaware; }
            // 2.21.1 (T, treatbackoff; always on since 2.22.9): the back-off never holds the life floor's round back.
            if (!floor && BackedOff(bot, p)) { return TreatBar.BackOff; }
            if (!(cached ? RescueGate.AllowsCached(bot, p) : RescueGate.Allows(bot, p))) { return LeftToHeal(p) ? TreatBar.Watching : TreatBar.Gate; }
            if (HomeScope.Station != null && p.CurrentHull?.Submarine is Submarine where && where == HomeScope.Station &&
                !HomeScope.MayWorkAt(bot, where, HomeWork.Rescue, FirstAidRules.LifeWork(p), FirstAidRules.StationCapExempt(p), Sides.IsCrew(p)))
            {
                return TreatBar.Station;
            }
            return TreatBar.None;
        }

        /// <summary>
        /// The Treat back-off holds this pair now: FailMemory's TreatBackOff (§3.11) on its own sub-key (BackOffKey, 2.22.6
        /// review; the owner's own 2.21.1 table went with its order in 2.22.9).
        /// </summary>
        private static bool BackedOff(Character bot, Character p) => FailMemory.IsHeld(bot, BackOffKey(p), GameClock.Now);

        /// <summary>
        /// <see cref="RescueAllOf"/> without LINQ (the appraisal asks it for every bot and patient each second): the rescue
        /// loop of the bot's orders, else its own.
        /// </summary>
        internal static AIObjectiveRescueAll RescueLoop(HumanAIController ai)
        {
            var manager = ai?.ObjectiveManager;
            if (manager == null) { return null; }
            var orders = manager.CurrentOrders;
            for (int i = 0; i < orders.Count; i++)
            {
                if (orders[i]?.Objective is AIObjectiveRescueAll ordered) { return ordered; }
            }
            var objectives = manager.Objectives;
            for (int i = 0; i < objectives.Count; i++)
            {
                if (objectives[i] is AIObjectiveRescueAll own) { return own; }
            }
            return null;
        }
    }
}
