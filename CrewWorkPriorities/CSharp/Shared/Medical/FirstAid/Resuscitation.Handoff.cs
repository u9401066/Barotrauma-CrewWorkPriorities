using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Keep the same life-saving dose and runner through a change of primary caregiver.</summary>
    internal static partial class Resuscitation
    {
        /// <summary>Bind the message to both live leases. A replacement for either is a new decision.</summary>
        private sealed class RecipientChange
        {
            public BoardLease Help, Treat;
            public Character Next;
            public double Until;

            public bool Current(Fetch f, double now)
            {
                if (now >= Until || f.Change != this || f.Direct || f.Across || f.Plan != CprFetch.Runner ||
                    !Settings.Runner || !WorkBoard.IsOn(WorkKind.Help) || !WorkBoard.IsOn(WorkKind.Treat) ||
                    !fetches.TryGetValue(f.Patient, out var owner) || owner != f || f.Patient.Removed || f.Patient.IsDead ||
                    !f.Patient.IsIncapacitated || f.Delivery == null || f.Delivery.Done || f.Delivery.Abandon ||
                    f.Delivery.IsCompleted || f.Delivery.Recipient != f.Rescuer || f.Delivery.Item != f.Item ||
                    f.Item == null || f.Item.Removed || f.Runner == null || f.Runner == Next ||
                    Leases.Holder(HelpKey(f.Patient)) != Help || Help.Bot != f.Runner || Help.Objective != f.Delivery ||
                    !Help.Live || Help.State == LeaseState.Parked || Leases.Holder(Patients.TreatKey(f.Patient)) != Treat ||
                    OpenWork.CareHolder(Treat) != Next || !WorldState.IsAvailable(Next) || Next.Inventory == null ||
                    f.Runner.AIController is not HumanAIController ai || Escort.HasActiveOrders(ai.ObjectiveManager)) { return false; }
                if (f.Airway)
                {
                    if (!EarlyAirwayEnabled() || !RespiratoryArrest(f.Patient) || Ventilated(f.Patient) || CardiacArrest(f.Patient)) { return false; }
                }
                else if (!NeedsCpr(f.Patient)) { return false; }
                return !AtHand(f.Item.Prefab.Identifier, Next, f.Patient) &&
                    ActiveDelivery(f, f.Rescuer, now, out var dose) && dose == f.Item;
            }
        }

        /// <summary>The original trip clock keeps running. Missing speech, a changed need or a lost lease falls back
        /// to the owner's ordinary cancellation and reassessment. A bedside helper can still give aid immediately.</summary>
        private static bool PassingToPrimary(Fetch f, double now)
        {
            if (f.Change != null) { return f.Change.Current(f, now); }
            if (f.Delivery == null || f.Delivery.HandedOver || f.Runner == null || f.Direct || f.Across ||
                f.Patient.Removed || f.Patient.IsDead || double.IsNaN(f.Published)) { return false; }
            var treat = Leases.Holder(Patients.TreatKey(f.Patient));
            var next = OpenWork.CareHolder(treat);
            var help = Leases.Holder(HelpKey(f.Patient));
            if (next == null || next == f.Rescuer || next == f.Runner || next == f.Patient || help == null) { return false; }
            double budget = Settings.CallWait + (float.IsFinite(f.RunnerTrip) ? 2d * f.RunnerTrip : 0d);
            double start = double.IsNaN(f.Since) ? help.GrantedAt : Math.Min(f.Since, help.GrantedAt);
            var change = new RecipientChange
            {
                Help = help, Treat = treat, Next = next, Until = Math.Min(now + BoardGrace, start + budget)
            };
            f.Change = change;
            if (Teamwork.PassLifeSaver(f.Patient, next, f.Delivery, () => change.Current(f, GameClock.Now), () =>
            {
                f.Rescuer = next;
                f.Change = null;
                f.Decided = GameClock.Now;
                PublishHelp(f, f.Decided);
            }, change.Until)) { return true; }
            f.Change = null;
            return false;
        }
    }
}
