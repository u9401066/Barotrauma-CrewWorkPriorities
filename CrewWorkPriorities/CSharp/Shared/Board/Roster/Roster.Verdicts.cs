using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>A swept site's last verdicts for one bot: its old expression's, the roster's, and what explains a difference.</summary>
    internal readonly struct SiteVerdict
    {
        /// <summary>The asking site ("Dispatch.CanTake").</summary>
        public readonly string Site;
        /// <summary>The bot's entity id.</summary>
        public readonly int BotId;
        /// <summary>The bot's name (for the lines).</summary>
        public readonly string BotName;
        /// <summary>The site's own 2.20.7 verdict (free).</summary>
        public readonly bool Old;
        /// <summary>The verdict the site acted on: the roster's while the board was active, else the old one.</summary>
        public readonly bool New;
        /// <summary>The board was active, so the roster decided.</summary>
        public readonly bool Active;
        /// <summary>The roster's refusal in words (null: free).</summary>
        public readonly string Why;
        /// <summary>What explains a difference: "栓繩" (a tether), "租約" (a lease), "玩家" (a player at work there); null: nothing (or no difference).</summary>
        public readonly string Explained;
        /// <summary>Game seconds of the call.</summary>
        public readonly double At;

        /// <summary>Builds a record.</summary>
        public SiteVerdict(string site, int botId, string botName, bool old, bool now, bool active, string why, string explained, double at)
        {
            Site = site;
            BotId = botId;
            BotName = botName ?? "";
            Old = old;
            New = now;
            Active = active;
            Why = why;
            Explained = explained;
            At = at;
        }

        /// <summary>The roster and the old expression disagreed (only possible while the board was active).</summary>
        public bool Disagrees => Active && Old != New;
    }

    /// <summary>The recorded verdicts of the swept sites (for the smoke checks) and the once-per-site journal of disagreements.</summary>
    internal static partial class Roster
    {
        /// <summary>At most this many disagreements are kept per round (the first of each site, explained and not, are always among them).</summary>
        private const int KeepDisagreements = 200;

        /// <summary>The last verdicts per (site, bot id) this round.</summary>
        private static readonly Dictionary<(string Site, int Bot), SiteVerdict> verdicts = new Dictionary<(string, int), SiteVerdict>();
        /// <summary>The first disagreement of each site this round, explained and unexplained apart.</summary>
        private static readonly List<SiteVerdict> disagreements = new List<SiteVerdict>();
        /// <summary>(site, explained) pairs already journalled this round.</summary>
        private static readonly HashSet<(string, bool)> journalled = new HashSet<(string, bool)>();

        /// <summary>The last verdicts of the real site calls this round, per (site, bot id): old vs new, and what explains a difference.</summary>
        internal static IReadOnlyDictionary<(string Site, int Bot), SiteVerdict> Verdicts => verdicts;

        /// <summary>The disagreements journalled this round (the first of each site, explained and unexplained apart).</summary>
        internal static IReadOnlyList<SiteVerdict> Disagreements => disagreements;

        /// <summary>Keeps a site's verdicts for the bot; a disagreement gets its explanation and, the first time per site and kind, a journal line.</summary>
        private static void Record(string site, Character bot, bool old, bool now, string why, bool active, in FreeNeed need)
        {
            if (site == null || bot == null) { return; }
            var key = (site, bot.ID);
            double at = Timing.TotalTime;
            if (!active || old == now)
            {
                verdicts[key] = new SiteVerdict(site, bot.ID, bot.Name, old, now, active, why, null, at);
                return;
            }
            // The same disagreement as last time keeps its explanation (asked once, not on every call).
            string explained = verdicts.TryGetValue(key, out var last) && last.Disagrees && last.Old == old && last.Why == why
                ? last.Explained : Explain(bot, need, why);
            var v = new SiteVerdict(site, bot.ID, bot.Name, old, now, true, why, explained, at);
            verdicts[key] = v;
            if (!journalled.Add((site, explained != null))) { return; }
            if (disagreements.Count < KeepDisagreements) { disagreements.Add(v); }
            Journal.Note(Journal.Roster, $"與舊判斷不一致：{site}，{bot.Name} 舊：{(old ? "有空" : "不行")}，新：{(now ? "有空" : why)}" +
                (explained != null ? $"（{explained}）" : "（沒有栓繩、租約或玩家可以解釋）"));
        }

        /// <summary>
        /// What explains the roster differing from a site's old test (null: nothing). The roster refusing a bot the old test
        /// let go (<paramref name="why"/> set) is explained only when that refusal is the tether's or the bot's more important
        /// lease's (any other refusal, an unfit or reflex test that differs, stays unexplained and fails the check). The roster letting
        /// go a bot the old test refused is explained by a tether or a live lease of the bot (a latch the board now holds as a
        /// lease), or a player at work in the work's or the bot's room.
        /// </summary>
        private static string Explain(Character bot, in FreeNeed need, string why)
        {
            if (why != null)
            {
                if (TetherWhyNot(bot, need) is string tether && tether == why) { return "栓繩"; }
                return (need.Claims & FreeClaims.Leased) != 0 && Leases.Of(bot) is BoardLease held && held.Class < need.Class &&
                    LeasedWords(held.Kind) == why ? "租約" : null;
            }
            if (Leases.TetherOf(bot) != null) { return "栓繩"; }
            foreach (var _ in Leases.All(bot)) { return "租約"; }
            int site = need.Site?.ID ?? 0, own = (bot.CurrentHull ?? bot.AnimController?.CurrentHull)?.ID ?? 0;
            foreach (var row in rows)
            {
                if (row.IsPlayer && row.Doing != PlayerDoing.Nothing && row.HullId != 0 && (row.HullId == site || row.HullId == own)) { return "玩家"; }
            }
            return null;
        }

        /// <summary>Forgets this round's verdicts and disagreements.</summary>
        private static void ResetVerdicts()
        {
            verdicts.Clear();
            disagreements.Clear();
            journalled.Clear();
        }
    }
}
