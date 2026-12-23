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
        private static Dictionary<WorkKey, (double Older, double Newer)> coverGrants => Mine.coverGrants;

        /// <summary>The last bound lease of each cover key: a grant after it ended because its holder could not cover is a hand-over, not churn.</summary>
        private static Dictionary<WorkKey, BoardLease> coverLast => Mine.coverLast;

        /// <summary>Grants of a cover key that were its third holder within 60 s this round (self-check 戰鬥協助 (b); 0: the rule holds).</summary>
        internal static int CoverChurn { get => Mine.CoverChurn; private set => Mine.CoverChurn = value; }

        /// <summary>The last cover key that churned, in words ("" none).</summary>
        internal static string CoverChurnLast { get => Mine.CoverChurnLast; private set => Mine.CoverChurnLast = value; }

        /// <summary>
        /// A Boarding or Extract grant bound to its escort (called after Executor.Bind, so a grant that could not be sent is not a
        /// holder): a third holder of the key within 60 s is counted (covertenure on only). Recheck 2 (r2a-5): when the previous
        /// holder's lease ended because that holder could no longer cover (down, wounded, off duty, out of rounds, a player's
        /// order), this grant is a hand-over: the previous holder drops out of the window instead (the acceptance line: at most two
        /// holders a minute "unless one goes down").
        /// </summary>
        internal static void NoteCoverGrant(BoardLease lease)
        {
            if (lease == null) { return; }
            var key = lease.Key;
            double now = GameClock.Now;
            coverGrants.TryGetValue(key, out var g);
            coverLast.TryGetValue(key, out var last);
            if (coverGrants.Count > 64) { coverGrants.Clear(); coverLast.Clear(); }
            coverLast[key] = lease;
            if (last != null && last != lease && HandedOver(last))
            {
                coverGrants[key] = (g.Older, now);
                return;
            }
            if (Fixes.IncidentCoverTenure.On && g.Older > 0d && now - g.Older < 60.0)
            {
                CoverChurn++;
                CoverChurnLast = $"{key.Kind}#{key.Target}/{key.Sub}";
            }
            coverGrants[key] = (g.Newer, now);
        }

        /// <summary>The previous holder's lease ended because the holder could not go on (r2a-5), not by the solve's choice.</summary>
        private static bool HandedOver(BoardLease last)
        {
            if (last.Live) { return false; }
            if (last.EndCause is EndCause.Unfit or EndCause.Ordered) { return true; }
            var h = last.Bot;
            return h == null || h.Removed || h.IsDead || h.IsIncapacitated || HolderUnfit(h) || OutOfRounds(h, last.Kind);
        }

        /// <summary>
        /// Other bots the cover's tenure kept off a holder's cover this round (8C-5): each (holder lease, bot) pair once, not each
        /// cell of each solve (review combat-6). The 戰鬥協助 round line reads it.
        /// </summary>
        internal static int TenureKept { get => Mine.TenureKept; private set => Mine.TenureKept = value; }

        /// <summary>The (holder lease, bot) pairs <see cref="TenureKept"/> has counted this round.</summary>
        private static HashSet<(BoardLease, Character)> tenureSeen => Mine.tenureSeen;

        /// <summary>Holders whose tenure ended early this round because they could no longer do the cover (review combat-2).</summary>
        internal static int TenureReleased { get => Mine.TenureReleased; private set => Mine.TenureReleased = value; }

        /// <summary>Round start: the tenure counts forgotten.</summary>
        internal static void ResetTenure()
        {
            TenureKept = TenureReleased = CoverChurn = 0;
            CoverChurnLast = "";
            tenureSeen.Clear();
            coverGrants.Clear();
            coverLast.Clear();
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
            // Recheck 2 (r2a-1): the rounds test waits until the escort has prepared; a water cover may be granted to a bot that
            // still has to fetch the gun aboard (WaterWhyNot: GunAboard), and its preparing tenure is what keeps the cover.
            bool preparing = lease.Objective is AIObjectiveEscort escort && escort.Preparing;
            bool down = holder.Removed || holder.IsDead || holder.IsIncapacitated || HolderUnfit(holder) || (!preparing && OutOfRounds(holder, key.Kind));
            double now = GameClock.Now;
            if (!LeaseRules.KeepsCover(lease.GrantedAt, now, preparing, down))
            {
                // Counted once per lease when the tenure would still have held but for the holder being unable.
                if (down && LeaseRules.KeepsCover(lease.GrantedAt, now, preparing, false) && tenureSeen.Add((lease, (Character)null))) { TenureReleased++; }
                return null;
            }
            if (tenureSeen.Add((lease, bot))) { TenureKept++; }
            return preparing ? $"{holder.Name} 剛接手，還在準備（covertenure）" : $"{holder.Name} 剛接手（{LeaseRules.CoverTenure:0} 秒內不換人，covertenure）";
        }

        /// <summary>The holder can no longer do its cover (review combat-2): wounded or off duty (WhyNot's 「自己受傷」).</summary>
        private static bool HolderUnfit(Character holder) => Casualty.IsWounded(holder) || Triage.OffDuty(holder);

        /// <summary>
        /// The holder has no gun with rounds (review combat-2; an Extract holder that is a caregiver goes unarmed under cover).
        /// The way is not re-walked here (APPROX: A-8.11).
        /// </summary>
        private static bool OutOfRounds(Character holder, WorkKind kind) =>
            !(kind == WorkKind.Extract && WorldState.IsCaregiver(holder)) && !KitOf(holder).Armed;
    }
}
