using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The one free test (phase 3): <see cref="WhyNot"/> is the common subset of the 2.20.7 free tests plus the tether, in
    /// the contract's order; <see cref="Free(Character, in FreeNeed, string, bool)"/> is what a swept site asks (its old
    /// verdict decides while the board isn't active); the tether's checks for vanilla's own loops and the idle room; the
    /// alternatives a mind needs before it may decline. Nothing here allocates on the hot path: the refusal words are
    /// cached per kind and per objective type.
    /// </summary>
    internal static partial class Roster
    {
        /// <summary>"在做救治"… per kind (a refusal by a more important lease), built once.</summary>
        private static readonly Dictionary<WorkKind, string> leasedWords = new Dictionary<WorkKind, string>();
        /// <summary>"在忙（…）" per objective type (the site's busy-above threshold), built once per type.</summary>
        private static readonly Dictionary<Type, string> busyWords = new Dictionary<Type, string>();
        /// <summary>
        /// The bots that pass a need's free test, per (class, key, the rest of the need) for the board tick (the declines are
        /// applied at count time, so a decline earlier in the same tick counts at once). Cleared by every refresh.
        /// </summary>
        private static readonly Dictionary<(WorkClass, WorkKey, WorkKind, FreeFlags, FreeClaims, int, float), (double At, List<Character> Bots)> alternatives =
            new Dictionary<(WorkClass, WorkKey, WorkKind, FreeFlags, FreeClaims, int, float), (double, List<Character>)>();

        /// <summary>Every named site that asked, with its last need (kept across rounds: it describes the code).</summary>
        private static readonly Dictionary<string, FreeNeed> sites = new Dictionary<string, FreeNeed>();

        /// <summary>Every site that asked with a name ("Empties.Free"), with its need: the sweep's smoke check lists and probes them.</summary>
        public static IReadOnlyDictionary<string, FreeNeed> Sites => sites;

        /// <summary>The bot may take work with this need now; <paramref name="site"/> names the asking site for the smoke check.</summary>
        public static bool Free(Character bot, in FreeNeed need, string site = null) => WhyNot(bot, need, site) == null;

        /// <summary>
        /// A 2.20.7 site swept onto the roster (WP4, WP3, WP10): <paramref name="legacyFree"/> is the site's own old verdict,
        /// computed by the caller as before. With the board not active (mode off) or the need's kind in shadow (mode shadow,
        /// the kind listed as shadow, three strikes) the old verdict decides, so cwp_board off and shadow are 2.20.7; otherwise
        /// the roster's. The last verdicts per site and bot are kept (<see cref="Verdicts"/>) and a disagreement is
        /// journalled once per site per round ("[CWP 名冊] 與舊判斷不一致：site …") with what explains it (a tether, a lease,
        /// a player) or that nothing does. Allocates nothing unless the verdicts disagree.
        /// </summary>
        public static bool Free(Character bot, in FreeNeed need, string site, bool legacyFree)
        {
            if (site != null) { sites[site] = need; }
            // Shadow is "computed and logged, 2.20.7 decides" (IMPL 3.9); Active alone is true in shadow too.
            if (!WorkBoard.Active || WorkBoard.IsShadow(need.Kind))
            {
                Record(site, bot, legacyFree, legacyFree, null, active: false, need);
                return legacyFree;
            }
            string why = WhyNot(bot, need);
            bool free = why == null;
            Record(site, bot, legacyFree, free, why, active: true, need);
            // The warden would have gone under 2.20.7 and stays for its tether: it says why (the feature's line, rate-limited).
            if (!free && legacyFree && why == TetherReason(bot))
            {
                try { TetherRefused(bot); }
                catch (Exception e) { ModLog.Error("Roster.TetherRefused", e); }
            }
            return free;
        }

        /// <summary>Why the bot may not take work with this need now, in words (null: it may).</summary>
        public static string WhyNot(Character bot, in FreeNeed need, string site = null)
        {
            if (site != null) { sites[site] = need; }
            if (bot == null || !Config.IsManagedBot(bot)) { return "不是受管理的 bot"; }
            // IsAble, not IsAvailable: what looks after our own outpost while the sub is away asks for the bots left there.
            if (!WorldState.IsAble(bot)) { return "不能行動"; }
            if ((need.Flags & FreeFlags.MainSub) != 0 && !WorldState.IsAvailable(bot)) { return "不在船上"; }
            if ((need.Flags & FreeFlags.Aboard) != 0 && !WorldState.IsAboard(bot, Submarine.MainSub) && !HomeScope.IsAtHome(bot)) { return "不在船上"; }
            if ((need.Flags & FreeFlags.BothHands) != 0 && !WorldState.HasHands(bot, true)) { return "手不空"; }
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null) { return "沒有 AI"; }
            // 2.22.4 K2 (§3.2): <MachineFixes botmachine> asks the bots' machine, which checks the same three signals first in
            // the same order and words, then the state (a dwell after the signal ends): never looser than the lines below.
            if (Fixes.MachineBot.On)
            {
                if (BotStates.Blocks(bot, need, out string blocked)) { return blocked; }
            }
            else
            {
                if ((need.Flags & FreeFlags.AllowOrdered) == 0 && Ordered(manager)) { return "玩家命令"; }
                if ((need.Claims & FreeClaims.Unfit) != 0 && Unfit(bot)) { return "受傷或不適合值勤"; }
                if ((need.Claims & FreeClaims.Escape) != 0 && InReflex(bot)) { return "正在逃生"; }
            }
            if (TetherWhyNot(bot, need) is string tether) { return tether; }
            if ((need.Claims & FreeClaims.Leased) != 0 && Leases.Of(bot) is BoardLease held && held.Class < need.Class) { return LeasedWords(held.Kind); }
            var legacy = need.Claims & ~(FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Leased);
            if (legacy != FreeClaims.None && Claimed(bot, legacy) is string claim) { return claim; }
            if (!float.IsNaN(need.BusyAbove))
            {
                var current = manager.CurrentObjective;
                bool idle = current == null || current is AIObjectiveIdle || ((need.Flags & FreeFlags.IdleLikeIsFree) != 0 && IdleLike(current));
                if (!idle && current.Priority >= need.BusyAbove) { return BusyWords(current); }
            }
            return null;
        }

        /// <summary>The cached "在做…" for a refusal by a more important lease of this kind.</summary>
        private static string LeasedWords(WorkKind kind)
        {
            if (!leasedWords.TryGetValue(kind, out string words)) { leasedWords[kind] = words = $"在做{WorkKinds.Label(kind)}"; }
            return words;
        }

        /// <summary>The cached "在忙（…）" for a bot busy above the site's threshold with this objective's type.</summary>
        private static string BusyWords(AIObjective current)
        {
            var type = current.GetType();
            if (!busyWords.TryGetValue(type, out string words)) { busyWords[type] = words = $"在忙（{current.DebugTag}）"; }
            return words;
        }

        /// <summary>
        /// A tethered bot (the reactor warden) refuses far work and work whose room is beyond its leash (null: no objection).
        /// Life work is refused by the tether only while an untethered bot could take it (the life floor: nobody else → the
        /// tether doesn't stand in the way, and Admit's GrantAndDropTether or the warden's relief takes over). "Could" is
        /// only the roster's common part; a site whose own extras (the patient, the rescuer, a suit, its busy test) left
        /// nobody asks again with <see cref="FreeFlags.LifeFloor"/>, and the tether then gives way.
        /// </summary>
        public static string TetherWhyNot(Character bot, in FreeNeed need)
        {
            var tether = Leases.TetherOf(bot);
            if (tether == null) { return null; }
            string why = string.IsNullOrEmpty(tether.TetherWhy) ? "走不開" : tether.TetherWhy;
            bool beyond = (need.Flags & FreeFlags.Far) != 0 ||
                (need.Site != null && tether.TetherHull != null && HullChart.Seconds(need.Site, tether.TetherHull) > tether.Leash);
            if (!beyond) { return null; }
            if (need.Class == WorkClass.Life && ((need.Flags & FreeFlags.LifeFloor) != 0 || !UntetheredCould(need, bot))) { return null; }
            return why;
        }

        /// <summary>Another bot without a tether could take work with this need now (no recursion: untethered bots never reach the Life branch).</summary>
        internal static bool UntetheredCould(in FreeNeed need, Character except)
        {
            foreach (var c in BotsNow(scanUntethered))
            {
                if (c != except && Config.IsManagedBot(c) && Leases.TetherOf(c) == null && WhyNot(c, need) == null) { return true; }
            }
            return false;
        }

        /// <summary>
        /// For vanilla's own target loops (the IsValidTarget postfixes of leaks, repairs, fires, cleanup, rescue) and the idle
        /// room: true when a tethered bot's target room is beyond its leash, unless <paramref name="life"/> (a patient whose
        /// life has a clock).
        /// </summary>
        public static bool TetherBlocks(Character bot, Hull target, bool life = false)
        {
            if (life || bot == null || target == null) { return false; }
            var tether = Leases.TetherOf(bot);
            return tether != null && tether.TetherHull != null && HullChart.Seconds(target, tether.TetherHull) > tether.Leash;
        }

        /// <summary>The room a tethered bot idles in (its tether's room; null: not tethered).</summary>
        public static Hull TetherHull(Character bot) => Leases.TetherOf(bot)?.TetherHull;

        /// <summary>For HomeScope.Tethered: why a tethered bot takes no ordinary station work (null: not tethered).</summary>
        public static string TetherReason(Character c)
        {
            var tether = Leases.TetherOf(c);
            return tether == null ? null : string.IsNullOrEmpty(tether.TetherWhy) ? "走不開" : tether.TetherWhy;
        }

        /// <summary>
        /// How many other bots could take work with this need now and haven't declined <paramref name="key"/> (a mind's decline
        /// needs at least one). The bots that pass the free test are cached per (need class, key, the rest of the need) for
        /// the board tick; the declines are read at count time.
        /// </summary>
        public static int Alternatives(in FreeNeed need, Character except, WorkKey key = default)
        {
            double now = Timing.TotalTime;
            var cacheKey = (need.Class, key, need.Kind, need.Flags, need.Claims, need.Site?.ID ?? 0, need.BusyAbove);
            if (!alternatives.TryGetValue(cacheKey, out var cached) || now - cached.At > FreshFor)
            {
                var list = cached.Bots ?? new List<Character>();
                list.Clear();
                foreach (var c in BotsNow(scanAlternatives))
                {
                    if (Config.IsManagedBot(c) && WhyNot(c, need) == null) { list.Add(c); }
                }
                alternatives[cacheKey] = cached = (now, list);
            }
            int n = 0;
            foreach (var c in cached.Bots)
            {
                if (c != except && !c.Removed && !Minds.Declined(c, key)) { n++; }
            }
            return n;
        }
    }
}
