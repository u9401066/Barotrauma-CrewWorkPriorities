// 2.23.0 K1 (second review of the station power): how much of the sources' power can reach each grid of a net, for good. Grids
// are numbers; relays and batteries are one-way links between them (Ref R212, R213). Pure: BCL only.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One way from a grid to another: at most <see cref="Most"/> kW drawn at its start, <see cref="Gain"/> of it arrives.</summary>
    internal readonly struct PowerLink
    {
        /// <summary>The grid it draws from and the one it gives to.</summary>
        public readonly int From, To;
        /// <summary>The most it draws (kW).</summary>
        public readonly float Most;
        /// <summary>The part that arrives (1: all; a battery: its efficiency).</summary>
        public readonly float Gain;

        /// <summary>A link.</summary>
        public PowerLink(int from, int to, float most, float gain)
        {
            From = from;
            To = to;
            Most = Math.Max(0f, most);
            Gain = gain;
        }
    }

    /// <summary>What a net delivers.</summary>
    internal sealed class PowerFlow
    {
        /// <summary>Per grid: what reaches its devices (never more than they draw), and what its own sources have left (kW).</summary>
        public float[] Got, Left;
        /// <summary>Per link: what it draws (kW).</summary>
        public float[] Drawn;
    }

    /// <summary>The most the devices of a net can get: each grid's own sources first, then what the links can bring.</summary>
    internal static class PowerNet
    {
        /// <summary>Less than this (kW) is nothing.</summary>
        private const float Trifle = 0.05f;

        /// <summary>
        /// Solves the net: again and again the way with the least loss from a source with power left to a grid still short takes
        /// what it can, also by sending an earlier flow another way. Every round fills a source, a grid or a link; the rounds are
        /// bounded all the same.
        /// </summary>
        public static PowerFlow Solve(IReadOnlyList<float> supply, IReadOnlyList<float> load, IReadOnlyList<PowerLink> links)
        {
            int n = supply.Count, m = links.Count;
            var flow = new PowerFlow { Got = new float[n], Left = new float[n], Drawn = new float[m] };
            for (int i = 0; i < n; i++)
            {
                flow.Got[i] = Math.Min(supply[i], load[i]);
                flow.Left[i] = supply[i] - flow.Got[i];
            }
            var gain = new float[n];
            var by = new int[n];
            for (int round = 0; round < 4 * (n + m) + 16; round++)
            {
                if (!Reach(flow, links, gain, by)) { break; }
                int to = -1;
                for (int i = 0; i < n; i++)
                {
                    if (load[i] - flow.Got[i] > Trifle && gain[i] > 0f && (to < 0 || gain[i] > gain[to])) { to = i; }
                }
                if (to < 0 || !Push(flow, links, load[to] - flow.Got[to], to, by)) { break; }
            }
            return flow;
        }

        /// <summary>Per grid the part of a kW that would arrive there from the best source with power left, and the link it comes by (m + k: link k backwards; -1: its own).</summary>
        private static bool Reach(PowerFlow flow, IReadOnlyList<PowerLink> links, float[] gain, int[] by)
        {
            bool any = false;
            for (int i = 0; i < gain.Length; i++)
            {
                gain[i] = flow.Left[i] > Trifle ? 1f : 0f;
                by[i] = -1;
                any |= gain[i] > 0f;
            }
            int m = links.Count;
            for (int pass = 1; any && pass < gain.Length; pass++)
            {
                bool changed = false;
                for (int k = 0; k < m; k++)
                {
                    var l = links[k];
                    if (l.Gain <= 0f || l.From == l.To) { continue; }
                    if (l.Most - flow.Drawn[k] > Trifle && gain[l.From] * l.Gain > gain[l.To] * 1.0001f) { (gain[l.To], by[l.To], changed) = (gain[l.From] * l.Gain, k, true); }
                    if (flow.Drawn[k] > Trifle && gain[l.To] / l.Gain > gain[l.From] * 1.0001f) { (gain[l.From], by[l.From], changed) = (gain[l.To] / l.Gain, m + k, true); }
                }
                if (!changed) { break; }
            }
            return any;
        }

        /// <summary>Sends what fits along the way to <paramref name="to"/> (at most <paramref name="want"/> arriving); false: nothing, or a way that bites its tail.</summary>
        private static bool Push(PowerFlow flow, IReadOnlyList<PowerLink> links, float want, int to, int[] by)
        {
            int m = links.Count, at = to;
            // Backwards from the end: the most that may arrive, in the end's kW.
            float scale = 1f, most = want;
            int steps = 0;
            for (; by[at] >= 0; steps++)
            {
                if (steps > by.Length) { return false; }
                bool back = by[at] >= m;
                int k = back ? by[at] - m : by[at];
                scale *= back ? 1f / links[k].Gain : links[k].Gain;
                most = Math.Min(most, back ? flow.Drawn[k] * links[k].Gain * scale : (links[k].Most - flow.Drawn[k]) * scale);
                at = back ? links[k].To : links[k].From;
            }
            most = Math.Min(most, flow.Left[at] * scale);
            if (!(most > 0f)) { return false; }
            flow.Got[to] += most;
            float kw = most;
            for (at = to; by[at] >= 0;)
            {
                bool back = by[at] >= m;
                int k = back ? by[at] - m : by[at];
                if (back)
                {
                    // The link's start gets back what it no longer sends: less is drawn, and the end must find it elsewhere.
                    flow.Drawn[k] -= kw;
                    kw *= links[k].Gain;
                    at = links[k].To;
                }
                else
                {
                    kw /= links[k].Gain;
                    flow.Drawn[k] += kw;
                    at = links[k].From;
                }
            }
            flow.Left[at] -= kw;
            return true;
        }
    }
}
