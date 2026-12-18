// 2.22.8 K5 (FIXPLAN-1218 8C-5, <IncidentFixes covertenure>): a cover's holder keeps it for its tenure; with the 2.22.8
// review the tenure ends early when the holder can no longer do the cover (combat-2), the counts are honest (combat-6), and
// a third holder of one cover key within a minute is counted for the 戰鬥協助 self-check (the acceptance line: at most two
// cover holders a minute per player).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8: the cover's tenure and its counts.</summary>
    internal static partial class Boarding
    {
        /// <summary>The last two grant times of each cover key (Boarding or Extract), for <see cref="CoverChurn"/>.</summary>
        private static readonly Dictionary<WorkKey, (double Older, double Newer)> coverGrants = new Dictionary<WorkKey, (double, double)>();

        /// <summary>Grants of a cover key that were its third holder within 60 s this round (self-check 戰鬥協助 (b); 0: the rule holds).</summary>
        internal static int CoverChurn { get; private set; }

        /// <summary>The last cover key that churned, in words ("" none).</summary>
        internal static string CoverChurnLast { get; private set; } = "";

        /// <summary>A Boarding or Extract grant on <paramref name="key"/>: a third holder within 60 s is counted (covertenure on only).</summary>
        internal static void NoteCoverGrant(in WorkKey key)
        {
            double now = Timing.TotalTime;
            coverGrants.TryGetValue(key, out var g);
            if (Fixes.IncidentCoverTenure.On && g.Older > 0d && now - g.Older < 60.0)
            {
                CoverChurn++;
                CoverChurnLast = $"{key.Kind}#{key.Target}/{key.Sub}";
            }
            if (coverGrants.Count > 64) { coverGrants.Clear(); }
            coverGrants[key] = (g.Newer, now);
        }

        /// <summary>
        /// Other bots the cover's tenure kept off a holder's cover this round (8C-5): each (holder lease, bot) pair once, not each
        /// cell of each solve (review combat-6). The 戰鬥協助 round line reads it.
        /// </summary>
        internal static int TenureKept { get; private set; }

        /// <summary>The (holder lease, bot) pairs <see cref="TenureKept"/> has counted this round.</summary>
        private static readonly HashSet<(BoardLease, Character)> tenureSeen = new HashSet<(BoardLease, Character)>();

        /// <summary>Holders whose tenure ended early this round because they could no longer do the cover (review combat-2).</summary>
        internal static int TenureReleased { get; private set; }

        /// <summary>Round start: the tenure counts forgotten.</summary>
        internal static void ResetTenure()
        {
            TenureKept = TenureReleased = CoverChurn = 0;
            CoverChurnLast = "";
            tenureSeen.Clear();
            coverGrants.Clear();
        }

        /// <summary>
        /// 2.22.8 K5 (FIXPLAN-1218 8C-5, &lt;IncidentFixes covertenure&gt;): why <paramref name="bot"/> may not take the cover
        /// <paramref name="key"/> (Boarding or Extract) from its live holder now: the holder keeps it for LeaseRules.CoverTenure
        /// s after its grant, LeaseRules.CoverPrepareTenure while its escort still prepares, never once it is down. Null: it may
        /// (no holder, a parked one, the bot holds it itself, the switch is off, or the tenure is over). The Life class has no tenure and every
        /// cover is an emergency (LeaseRules.Emergency), so the solve moved the cover at will; this closes the other cells.
        /// </summary>
        internal static string TenureHold(Character bot, in WorkKey key)
        {
            if (!Fixes.IncidentCoverTenure.On) { return null; }
            var lease = Leases.Holder(key);
            var holder = lease?.Bot;
            if (lease == null || !lease.Live || lease.State == LeaseState.Parked || holder == null || holder == bot) { return null; }
            // Review combat-2: "down" is "can't do the cover": also wounded, off duty, or (unless a caregiver extracting) out of rounds.
            bool down = holder.Removed || holder.IsDead || holder.IsIncapacitated || CannotCover(holder, key.Kind);
            bool preparing = lease.Objective is AIObjectiveEscort escort && escort.Preparing;
            double now = Timing.TotalTime;
            if (!LeaseRules.KeepsCover(lease.GrantedAt, now, preparing, down))
            {
                // Counted once per lease when the tenure would still have held but for the holder being unable.
                if (down && LeaseRules.KeepsCover(lease.GrantedAt, now, preparing, false) && tenureSeen.Add((lease, (Character)null))) { TenureReleased++; }
                return null;
            }
            if (tenureSeen.Add((lease, bot))) { TenureKept++; }
            return preparing ? $"{holder.Name} 剛接手，還在準備（covertenure）" : $"{holder.Name} 剛接手（{LeaseRules.CoverTenure:0} 秒內不換人，covertenure）";
        }

        /// <summary>
        /// The holder can no longer do its cover (review combat-2): wounded or off duty (WhyNot's 「自己受傷」), or without a gun
        /// with rounds (an Extract holder that is a caregiver goes unarmed under cover). The way is not re-walked here (APPROX: A-8.11).
        /// </summary>
        private static bool CannotCover(Character holder, WorkKind kind)
        {
            if (Casualty.IsWounded(holder) || Triage.OffDuty(holder)) { return true; }
            if (kind == WorkKind.Extract && WorldState.IsCaregiver(holder)) { return false; }
            return !KitOf(holder).Armed;
        }
    }
}
