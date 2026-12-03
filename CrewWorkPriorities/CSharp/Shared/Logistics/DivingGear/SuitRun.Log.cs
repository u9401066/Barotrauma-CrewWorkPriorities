using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The suit run's log lines: why a bot let its suit go, and why it passed the nearer ones (live run 128 showed the switches, not why).</summary>
    internal static partial class SuitRun
    {
        /// <summary>Why the bot's old suit is no longer its own: the reason it was left out, taken, out of time, or given to someone sooner.</summary>
        private static string Dropped(Character c, Plan p, Item old, List<Item> suits, int b, string[,] reasons, int[] assigned, List<Character> needy)
        {
            if (p.RejectWhy != null && p.Rejected.ContainsKey(old))
            {
                string why = p.RejectWhy;
                p.RejectWhy = null;
                return why;
            }
            int s = suits.IndexOf(old);
            if (s < 0) { return old.GetRootInventoryOwner() is Character o && o != c ? $"被 {o.Name} 拿走" : "不見了"; }
            int other = Array.IndexOf(assigned, s);
            if (other >= 0 && other != b) { return $"讓給 {needy[other].Name}（大家合起來比較快拿到）"; }
            return reasons[b, s] ?? "不在時間內了";
        }

        /// <summary>The suits nearer by a straight line it doesn't go for, and why (at most two).</summary>
        private static string Passed(Character c, Item chosen, List<Item> suits, int b, string[,] reasons, int[] assigned, List<Character> needy)
        {
            float d = Vector2.Distance(c.WorldPosition, chosen.WorldPosition);
            var notes = new List<string>();
            foreach (int s in Enumerable.Range(0, suits.Count).OrderBy(s => Vector2.Distance(c.WorldPosition, suits[s].WorldPosition)))
            {
                if (notes.Count >= 2 || suits[s] == chosen || Vector2.Distance(c.WorldPosition, suits[s].WorldPosition) >= d) { break; }
                int other = Array.IndexOf(assigned, s);
                string why = other >= 0 && other != b ? $"讓給 {needy[other].Name}（大家合起來比較快拿到）" : reasons[b, s];
                if (why != null) { notes.Add($"{Where(suits[s])}：{why}"); }
            }
            return notes.Count == 0 ? "" : $"｜不拿：{string.Join("；", notes)}";
        }

        /// <summary>The nearest suit's reason for the log ("沒有空的潛水衣" when there is none).</summary>
        private static string Nearest(Character c, List<Item> suits, int b, string[,] reasons, int[] assigned, List<Character> needy)
        {
            if (suits.Count == 0) { return "沒有空的潛水衣"; }
            int s = Enumerable.Range(0, suits.Count).OrderBy(i => Vector2.Distance(c.WorldPosition, suits[i].WorldPosition)).First();
            int other = Array.IndexOf(assigned, s);
            return $"{Where(suits[s])}：{(other >= 0 && other != b ? $"讓給 {needy[other].Name}" : reasons[b, s] ?? "不在時間內")}";
        }
    }
}
