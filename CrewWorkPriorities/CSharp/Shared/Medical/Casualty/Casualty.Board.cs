using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The casualty on the work board (2.21.0, SeekCare kind): while a badly hurt bot goes to the caregiver its own SeekCare
    /// task is on the board (pinned to it: it never competes with anyone's work) and leased to it with the seek objective,
    /// resolved when it is back on duty. With SeekCare on, the vitality line below which it steps back is its mind's
    /// (<see cref="WoundedAt"/>: a fearful bot earlier, a tough one later, within the dial's bounds), and the caregiver it
    /// walks to is the holder of its Treat lease when one holds it (<see cref="Partner"/>), so it meets the one coming.
    /// </summary>
    internal static partial class Casualty
    {
        /// <summary>When each bot's SeekCare task was last published (game seconds): kept up once a second.</summary>
        private static readonly Dictionary<Character, double> seekPublished = new Dictionary<Character, double>();

        /// <summary>The SeekCare task's key.</summary>
        internal static WorkKey SeekKey(Character c) => new WorkKey(WorkKind.SeekCare, c?.ID ?? 0);

        /// <summary>The vitality below which this bot steps back to the caregiver: its mind's with SeekCare on, else <see cref="WoundedVitality"/>.</summary>
        internal static float WoundedAt(Character c)
        {
            if (!WorkBoard.IsOn(WorkKind.SeekCare)) { return WoundedVitality; }
            float shifted = Minds.Shift(c, MindDial.SeekCareAt, WoundedVitality);
            return float.IsNaN(shifted) || float.IsInfinity(shifted) ? WoundedVitality : shifted;
        }

        /// <summary>
        /// The caregiver the wounded bot goes to: the holder of its Treat lease (Treat on, a caregiver who may treat it), else
        /// the nearest caregiver at home (<see cref="Caregiver"/>, 2.20.7).
        /// </summary>
        internal static Character Partner(Character patient)
        {
            if (patient != null && WorkBoard.IsOn(WorkKind.Treat) && Leases.Holder(Patients.TreatKey(patient))?.Bot is Character holder &&
                holder != patient && !holder.Removed && !holder.IsDead && !holder.IsIncapacitated && !IsWounded(holder) && HomeScope.IsAtHome(holder))
            {
                return holder;
            }
            return Caregiver(patient);
        }

        /// <summary>
        /// Once a second while the bot seeks care: its SeekCare task published (the board computes) and, with SeekCare on, its
        /// pinned lease on the seek objective asked again (a heartbeat). The 2.20.7 path is the seek objective itself.
        /// </summary>
        private static void SeekOnBoard(Character c, AIObjectiveSeekCare seek)
        {
            if (!WorkBoard.Active || seek == null) { return; }
            double now = Timing.TotalTime;
            if (seekPublished.TryGetValue(c, out double last) && now - last < 1.0) { return; }
            seekPublished[c] = now;
            var signs = Triage.VitalsOf(c);
            bool life = signs.Acute || c.Bleeding > Triage.SevereBleeding;
            // 2.22.6 (§3.2, <CareFixes explicitstakes>): its stake is its own Treat task's (the same life).
            Stake? stake = Fixes.CareExplicitStakes.On && Patients.CareOffer(c, out var treat) && treat.Stake.Explicit ? treat.Stake : (Stake?)null;
            var offer = new WorkOffer(SeekKey(c), $"求醫 {c.Name}", "傷兵後送", life ? 400f : 40f, siteHull: c.CurrentHull?.ID ?? 0,
                cls: life ? WorkClass.Life : WorkClass.Support, pinnedTo: c.ID, ttl: 3f, stake: stake);
            try { WorkFeed.Publish(offer); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.SeekCare, e); }
            // 2.22.6 (§3.3, <CareFixes rescueboard>): the board grants the pinned task (Patients.SeekCareBoardSpec binds the seek
            // objective); the owner's own request only with it off.
            if (Fixes.CareRescueBoard.On) { return; }
            // Its own need: asked as itself (hurt, maybe under an order), never as a free hand.
            var need = new FreeNeed(WorkKind.SeekCare, offer.Class, float.NaN, c.CurrentHull, FreeFlags.AllowOrdered, FreeClaims.None);
            // R23 legacy rescueboard
            WorkBoard.Guard(WorkKind.SeekCare, () => Leases.Request(c, offer, need, "自己受重傷，去找醫官", seek, null, out _, out _), null);
        }

        /// <summary>Back on duty (or gone): the SeekCare task is over.</summary>
        private static void EndSeek(Character c, string why)
        {
            if (!seekPublished.Remove(c)) { return; }
            try { WorkFeed.Resolve(SeekKey(c), c.IsDead || c.Removed ? WorkOutcome.Gone : WorkOutcome.Done, why ?? "不用找醫官了"); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.SeekCare, e); }
        }

        /// <summary>The wounded bot's seek objective (null: it isn't seeking care): the board SeekCare lease binds it (2.22.6 §3.3).</summary>
        internal static AIObjectiveSeekCare SeekOf(Character c) => c != null && states.TryGetValue(c, out var state) ? state.Seek : null;

        /// <summary>Forgets the published tasks (round start).</summary>
        private static void ResetBoard() => seekPublished.Clear();
    }
}
