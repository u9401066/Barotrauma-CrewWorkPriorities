// 2.22.4 (K4, SPEC-2.22.4 §3.4 Deferred, §5 K4 task 3): damage control's "why nobody works this hull", read by K3's
// Breach.Feed (HazardSignals.Deferred) once a second for each hull with a breach incident. Read-only: it asks the same
// statics the dispatch, the seal guard, the weld reach and the failure memory decide with, and changes nothing.
// Ref R3: Barotrauma v1.15.40.0 (0d8280eb13) AIObjectiveFixLeak.cs (Leak; FindItemByTag "weldingequipment" before going),
// AIObjectiveFixLeaks.cs (a loop; its CurrentSubObjective, AIObjective.cs, is the gap being welded). API use only.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Damage control's "why nobody works this hull" for the breach incident (read-only).</summary>
    internal static partial class Dispatch
    {
        /// <summary>The known breaches of the hull asked about (scratch of <see cref="WhyUnstaffed"/>).</summary>
        private static List<Gap> whyGaps => Mine.whyGaps;
        /// <summary>The hull asked about (scratch of <see cref="WhyUnstaffed"/>).</summary>
        private static ref Hull whyHull => ref Mine.whyHull;
        /// <summary>The whole second <see cref="WeldToolsAboard"/> was last counted, and its answer.</summary>
        private static ref long weldToolsAt => ref Mine.weldToolsAt;
        private static ref bool weldTools => ref Mine.weldTools;

        /// <summary>
        /// Why no seal duty's lease is on hull <paramref name="hullId"/> although it has known breaches, in plain words for
        /// the incident line ("要從艙外焊", "有敵人，先清場", "沒有能用的焊槍" …); a bot welding it outside the board (the
        /// dispatch's own job, the seal guard's welder, its own leak loop) is named as the reason too. Null when there is no
        /// reason to give: a seal lease on one of its breaches (the incident sees it), no known breach, or nothing explains it
        /// (incident rule I1 then asks).
        /// </summary>
        internal static string WhyUnstaffed(int hullId)
        {
            if (!Config.Enabled || !Config.IsAuthority || !GapsOf(hullId)) { return null; }
            // 2.22.4 review (incidents-6): a parked seal lease still holds the key (no regrant, no dead letter), and the
            // incident counts it as no lease: that is a declared pause, not "nobody sent".
            if (LeasedOn() is BoardLease on) { return on.State == LeaseState.Parked ? $"{on.Bot.Name} 的補洞工作暫停中" : null; }
            if (WelderOutsideBoard() is string welder) { return welder; }
            if (AllFromOutside()) { return "要從艙外焊"; }
            var room = SealGuard.On ? SealGuard.RoomOf(whyHull) : null;
            if (room != null)
            {
                if (room.Deferred || room.Access == SealGuard.Access.Deferred) { return "只影響浮力，先處理別的"; }
                if (room.Access == SealGuard.Access.ClearFirst) { return "有敵人，先清場"; }
                if (room.Access == SealGuard.Access.ArmedOne) { return "外面有敵人，只能派一個帶武器的"; }
                if (room.Access == SealGuard.Access.Forced && room.Allowed.Count == 0) { return "有敵人，只派帶武器的，沒人有武器"; }
            }
            if (!WeldToolsAboard()) { return "沒有能用的焊槍"; }
            if (AllHeld()) { return "大家都試過，過不去"; }
            return DeadLetterWhy(hullId);
        }

        /// <summary>Fills <see cref="whyGaps"/> with the known open breaches into hull <paramref name="hullId"/>; false: none.</summary>
        private static bool GapsOf(int hullId)
        {
            whyGaps.Clear();
            whyHull = null;
            var known = DamageControl.KnownBreaches;
            for (int i = 0; i < known.Count; i++)
            {
                var gap = known[i];
                if (gap.Removed || gap.Open <= 0f) { continue; }
                foreach (var linked in gap.linkedTo)
                {
                    if (linked is Hull hull && hull.ID == hullId)
                    {
                        whyHull = hull;
                        whyGaps.Add(gap);
                        break;
                    }
                }
            }
            return whyGaps.Count > 0;
        }

        /// <summary>A live DamageDuty lease from the board's seal offers that aims at one of the hull's breaches (an unparked one first; null: none).</summary>
        private static BoardLease LeasedOn()
        {
            BoardLease parked = null;
            foreach (var lease in Leases.Table)
            {
                if (lease.Kind == WorkKind.DamageDuty && lease.Live && lease.Bot != null && offered.TryGetValue(lease.Key, out var d) &&
                    d.Target is Gap gap && whyGaps.Contains(gap))
                {
                    if (lease.State != LeaseState.Parked) { return lease; }
                    parked ??= lease;
                }
            }
            return parked;
        }

        /// <summary>
        /// A bot sealing the hull without a board seal offer on its breaches ("Liza 在補（損管派他補這一區）"): a seal job of
        /// its pool (the dispatch's own, damageboard off, or a board lease on the pool's other breach), a welder the seal
        /// guard gave the room, or a bot whose own leak loop is on one of its breaches; null: none.
        /// </summary>
        private static string WelderOutsideBoard()
        {
            foreach (var pair in duties)
            {
                var job = pair.Value.Job;
                if (job.Duty == Duty.Seal && pair.Key != null && !pair.Key.IsDead && Covers(job)) { return $"{pair.Key.Name} 在補（損管派他補這一區）"; }
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead || c.IsIncapacitated || c.AIController is not HumanAIController ai) { continue; }
                if (ai.ObjectiveManager.CurrentObjective is AIObjectiveFixLeaks leaks && leaks.CurrentSubObjective is AIObjectiveFixLeak fix && whyGaps.Contains(fix.Leak))
                {
                    return SealGuard.Allotted(c) ? $"{c.Name} 在補（補洞安全分給他的）" : $"{c.Name} 在補（自己的補洞工作）";
                }
            }
            return null;
        }

        /// <summary>The seal job takes in one of the hull's breaches (its gaps, or its pool's room).</summary>
        private static bool Covers(Job job)
        {
            if (job.Gaps == null) { return job.Hull != null && job.Hull == whyHull; }
            foreach (var gap in whyGaps)
            {
                if (job.Gaps.Contains(gap)) { return true; }
            }
            return false;
        }

        /// <summary>Every known breach of the hull is judged out of the welders' reach from inside (<see cref="WeldReach.Holds"/>).</summary>
        private static bool AllFromOutside()
        {
            foreach (var gap in whyGaps)
            {
                if (!WeldReach.Holds(gap)) { return false; }
            }
            return true;
        }

        /// <summary>
        /// A working welding tool is aboard one of our subs (counted at most once a second). 2.22.4 review (runtime-5): from
        /// the item snapshot's tag list (ItemScan.Tagged, a few items), not a walk of the whole item list inside phase 4;
        /// the whole list only with &lt;RuntimeFixes snapshot&gt; off (its 2.22.3 path).
        /// </summary>
        private static bool WeldToolsAboard()
        {
            long second = (long)GameClock.Now;
            if (second == weldToolsAt) { return weldTools; }
            weldToolsAt = second;
            weldTools = false;
            if (ItemScan.Snapshot)
            {
                var tagged = ItemScan.Tagged(WeldingTag);
                for (int i = 0; i < tagged.Count && !weldTools; i++) { weldTools = WorkingWelder(tagged[i]); }
                return weldTools;
            }
            foreach (var item in ItemScan.World)
            {
                if (!WorkingWelder(item)) { continue; }
                weldTools = true;
                break;
            }
            return weldTools;
        }

        /// <summary>A welding tool that works and that the crew may take, on one of our subs or carried by someone on one.</summary>
        internal static bool WorkingWelder(Item item) =>
            item != null && !item.Removed && item.Condition > 0f && item.HasTag(WeldingTag) && !HomeScope.NotOurs(item) &&
            WorldState.IsCrewSub(item.Submarine ?? item.GetRootInventoryOwner()?.Submarine);

        /// <summary>
        /// The bot's profile seals leaks and a welder is at hand, or one of ours aboard (<paramref name="toolsAboard"/>): that counts only for
        /// a bot aboard, because from our station vanilla would fetch the station's (2.20.6); 2.27.0: for one <paramref name="ashore"/> too
        /// when nobody aboard welds (<see cref="SealGuard"/> asks), or the boat fills at her berth while he works in the station.
        /// </summary>
        internal static bool SealsLeaks(Character c, bool toolsAboard, bool ashore) =>
            Config.GetProfile(c) is Profile profile && profile.Effective.Any(e => e.Order == FixLeaksId && WorldState.Holds(e.When)) &&
            ((toolsAboard && (ashore || !HomeScope.InStation(c))) || c.Inventory?.FindItemByTag(WeldingTag, recursive: true) != null);

        /// <summary>A hand this second that seals leaks: a welder at hand or aboard, his profile lists them, and no urgent patient keeps him.</summary>
        internal static bool IsWelder(Character bot) => bot != null && handOf.TryGetValue(bot, out var hand) && hand.Welder && !(boardUrgent && hand.Medic);

        /// <summary>
        /// 2.22.4 review (incidents-1/-2): the breach incident's free test asks the owner whether <paramref name="bot"/> could
        /// take a seal of <paramref name="hull"/> now, by the board's own seal cell (<see cref="Appraise"/>): a hand this second,
        /// a welder, not a medic held for an urgent patient, and for some seal offer of the hull qualified (allotment, tether),
        /// not held by the failure memory and not denied by the feasibility statics. With no seal offer of the hull published:
        /// a welder hand. Read-only (no refusal counted).
        /// </summary>
        internal static bool CanSealFor(Character bot, Hull hull)
        {
            if (hull == null || !IsWelder(bot)) { return false; }
            var hand = handOf[bot];
            double now = GameClock.Now;
            bool anyOffer = false;
            foreach (var pair in offered)
            {
                var d = pair.Value;
                if (d.Job.Duty != Duty.Seal || d.Target is not Gap gap || !gap.linkedTo.Contains(hull)) { continue; }
                anyOffer = true;
                if (Fits(hand, d) && !FailMemory.IsHeld(bot, pair.Key, now) && Denied(bot, d, out _) == null) { return true; }
            }
            return !anyOffer && hand.Welds;
        }

        /// <summary>Every managed bot able to work gave up twice on every one of the hull's breaches (the failure memory holds them all).</summary>
        private static bool AllHeld()
        {
            int able = 0;
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead || c.IsIncapacitated || !Config.IsManagedBot(c)) { continue; }
                able++;
                foreach (var gap in whyGaps)
                {
                    if (!TaskSpawner.LeakHeld(c, gap)) { return false; }
                }
            }
            return able > 0;
        }

        /// <summary>The reason of an open dead letter on one of the hull's seal offers (null: none).</summary>
        private static string DeadLetterWhy(int hullId)
        {
            foreach (var pair in WorkBoard.DeadLetters)
            {
                if (pair.Key.Kind != WorkKind.DamageDuty || string.IsNullOrEmpty(pair.Value.Reason)) { continue; }
                if (pair.Key.Target == hullId || (offered.TryGetValue(pair.Key, out var d) && d.Target is Gap gap && whyGaps.Contains(gap)))
                {
                    return pair.Value.Reason;
                }
            }
            return null;
        }
    }
}
