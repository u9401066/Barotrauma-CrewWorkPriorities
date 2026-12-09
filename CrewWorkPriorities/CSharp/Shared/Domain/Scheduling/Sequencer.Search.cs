// 2.21.0 (WP1). Pure: BCL only, no game type, no clock. The agenda search of one bot (DESIGN Q.2).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One bot's candidates, the search over their orders and the agenda rows of the sequence it chose.</summary>
    internal static partial class Sequencer
    {
        /// <summary>One candidate task of one bot.</summary>
        private readonly struct Choice
        {
            /// <summary>The task.</summary>
            public readonly WorkOffer Offer;
            /// <summary>The bot's personal term from its bid (0 for a resume without a bid).</summary>
            public readonly float Personal;
            /// <summary>The holder's stick (its own current task), else 0.</summary>
            public readonly float Stick;
            /// <summary>A parked lease of the bot: "come back and finish".</summary>
            public readonly bool Resume;
            /// <summary>What the candidate is ranked by (its bid with the stick).</summary>
            public readonly float Rank;

            /// <summary>Builds a candidate.</summary>
            public Choice(in WorkOffer offer, float personal, float stick, bool resume, float rank)
            {
                Offer = offer;
                Personal = personal;
                Stick = stick;
                Resume = resume;
                Rank = rank;
            }
        }

        /// <summary>One bot's planning state.</summary>
        private sealed class Bot
        {
            /// <summary>The bot.</summary>
            public readonly MemberRow Member;
            /// <summary>Its candidates, best first.</summary>
            public readonly List<Choice> Choices;
            /// <summary>Its best candidate's rank (the planning order).</summary>
            public readonly float Best;
            /// <summary>The chosen sequence (indices into <see cref="Choices"/>).</summary>
            public int[] Chosen = Array.Empty<int>();

            /// <summary>A bot with its candidates.</summary>
            public Bot(in MemberRow member, List<Choice> choices)
            {
                Member = member;
                Choices = choices;
                Best = choices.Count > 0 ? choices[0].Rank : float.NegativeInfinity;
            }
        }

        /// <summary>
        /// A bot's candidates: its best <see cref="Candidates"/> bids (not declined, finite, not pinned to someone else, not
        /// held by enough other bots), its own current task with its stick, then its parked leases as resumes.
        /// </summary>
        private static List<Choice> Choices(in MemberRow m, Dictionary<WorkKey, WorkOffer> offerOf, IReadOnlyList<BidRow> bids, IReadOnlyList<LeaseRow> leases,
            Dictionary<WorkKey, List<int>> holders)
        {
            var parked = new HashSet<WorkKey>();
            var stick = new Dictionary<WorkKey, float>();
            if (leases != null)
            {
                foreach (var l in leases)
                {
                    if (l.MemberId != m.Id || !offerOf.ContainsKey(l.Key)) { continue; }
                    if (l.State == LeaseState.Parked) { parked.Add(l.Key); } else { stick[l.Key] = LeaseRules.Stick(l.State); }
                }
            }
            var best = new Dictionary<WorkKey, BidRow>();
            foreach (var b in bids)
            {
                if (b.MemberId != m.Id || b.Declined || float.IsNaN(b.Total) || float.IsInfinity(b.Total) || !offerOf.TryGetValue(b.Key, out var o)) { continue; }
                if (o.PinnedTo != 0 && o.PinnedTo != m.Id) { continue; }
                if (holders.TryGetValue(b.Key, out var hs) && hs.Count - (hs.Contains(m.Id) ? 1 : 0) >= o.MaxHands) { continue; }
                if (!best.TryGetValue(b.Key, out var had) || b.Total > had.Total) { best[b.Key] = b; }
            }
            var list = new List<Choice>();
            foreach (var pair in best)
            {
                stick.TryGetValue(pair.Key, out float s);
                float total = pair.Value.Total;
                list.Add(new Choice(offerOf[pair.Key], pair.Value.Personal, s, parked.Contains(pair.Key), total + s * Math.Abs(total)));
            }
            list.Sort((a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : ClearingMatrix.KeyOrder(a.Offer.Key, b.Offer.Key));
            if (list.Count > Candidates) { list.RemoveRange(Candidates, list.Count - Candidates); }
            var resumes = new List<WorkKey>(parked);
            resumes.Sort(ClearingMatrix.KeyOrder);
            foreach (var key in resumes)
            {
                if (list.Exists(c => c.Offer.Key.Equals(key))) { continue; }
                var o = offerOf[key];
                list.Add(new Choice(o, 0f, 0f, true, o.Value + ClearingHouse.Urgency(o)));
            }
            return list;
        }

        /// <summary>
        /// The bot's best ordered sequence of up to <see cref="Depth"/> candidates whose keys aren't fully reserved by
        /// others (score above 0; ties keep the first found, so the order of the candidates decides).
        /// </summary>
        private static int[] Search(Bot bot, Dictionary<WorkKey, int> reserved, Func<int, int, float> travel, Func<int, WorkKey, float> work)
        {
            int n = bot.Choices.Count;
            var used = new bool[n];
            var seq = new int[Depth];
            int[] bestSeq = Array.Empty<int>();
            float bestScore = 0f;
            void Dfs(int depth, float t, int hull, float score)
            {
                for (int i = 0; i < n; i++)
                {
                    var c = bot.Choices[i];
                    if (used[i] || (reserved.TryGetValue(c.Offer.Key, out int k) && k >= c.Offer.MaxHands)) { continue; }
                    if (!Step(c, bot.Member.Id, hull, t, travel, work, out _, out float finish, out float gain, out int next)) { continue; }
                    float total = score + gain;
                    seq[depth] = i;
                    if (total > bestScore + 1e-4f)
                    {
                        bestScore = total;
                        bestSeq = new int[depth + 1];
                        Array.Copy(seq, bestSeq, depth + 1);
                    }
                    if (depth + 1 < Depth && !float.IsInfinity(finish))
                    {
                        used[i] = true;
                        Dfs(depth + 1, finish, next, total);
                        used[i] = false;
                    }
                }
            }
            Dfs(0, 0f, bot.Member.HullId, 0f);
            return bestSeq;
        }

        /// <summary>
        /// One step from <paramref name="hull"/> at <paramref name="t"/> seconds: the walk (0 to a task without a fixed room or
        /// in this room), the work (+infinity: held until relieved, no step after it), its score (value, urgency and
        /// personal term, minus the bot's time and what arriving after the clock loses, raised by the stick); false when
        /// there is no way or a hard clock is missed.
        /// </summary>
        private static bool Step(in Choice c, int member, int hull, float t, Func<int, int, float> travel, Func<int, WorkKey, float> work,
            out float start, out float finish, out float score, out int next)
        {
            var o = c.Offer;
            start = finish = score = 0f;
            next = hull;
            int site = o.SiteHull;
            float walk = site == 0 || site == hull || travel == null ? 0f : travel(hull, site);
            if (float.IsNaN(walk) || float.IsInfinity(walk) || float.IsInfinity(t)) { return false; }
            walk = Math.Max(0f, walk);
            float w = work == null ? 0f : work(member, o.Key);
            if (float.IsNaN(w) || w < 0f) { w = 0f; }
            start = t + walk;
            if (o.Hard && o.HasClock && start > o.Clock) { return false; }
            bool holds = float.IsPositiveInfinity(w);
            finish = holds ? float.PositiveInfinity : start + w;
            score = o.Value + ClearingHouse.Urgency(o) + c.Personal - ClearingHouse.Kappa * (walk + (holds ? 0f : w)) - ClearingHouse.Lateness(o, start);
            score += c.Stick * Math.Abs(score);
            next = site != 0 ? site : hull;
            return true;
        }

        /// <summary>The agenda rows of a bot's chosen sequence, with their start and finish.</summary>
        private static void Rows(Bot bot, Func<int, int, float> travel, Func<int, WorkKey, float> work, List<AgendaRow> into)
        {
            float t = 0f;
            int hull = bot.Member.HullId;
            for (int step = 0; step < bot.Chosen.Length; step++)
            {
                var c = bot.Choices[bot.Chosen[step]];
                if (!Step(c, bot.Member.Id, hull, t, travel, work, out float start, out float finish, out _, out int next)) { return; }
                into.Add(new AgendaRow(bot.Member.Id, c.Offer.Key, step, start, finish, c.Resume));
                t = finish;
                hull = next;
            }
        }

        /// <summary>Adds one to a key's count.</summary>
        private static void Count(Dictionary<WorkKey, int> counts, WorkKey key) => counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;

        /// <summary>The member holds the key (a lease, not parked).</summary>
        private static bool Holds(Dictionary<WorkKey, List<int>> holders, WorkKey key, int member) => holders.TryGetValue(key, out var hs) && hs.Contains(member);
    }
}
