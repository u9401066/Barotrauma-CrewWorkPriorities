// 2.26.2: how many guns and rounds a bot carries. One rule for whoever puts them on it (the armory, the sidearm, an escort's kit)
// and for whoever takes them off again (tidying, the return after an alarm). Pure: plain values only.
//
// Until 2.26.1 each of them had an answer of its own. In play on 12-24 a guard carried two submachine guns for three rounds, was
// sent for a second one of the same kind while the first lay in its hands without a magazine, and fetched magazines seven times
// in two and a half minutes that its pockets couldn't hold.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One gun on a bot, as the rule sees it.</summary>
    internal readonly struct GunOnBot
    {
        public readonly WeaponTier Tier;
        /// <summary>It works, and there are rounds: in it, on the bot, or where the bot can get them.</summary>
        public readonly bool Feeds;
        /// <summary>The one it wears every day (the locked sidearm).</summary>
        public readonly bool Everyday;
        /// <summary>Not the crew's to take away: a player gave it, the profile or the job has it, an escort's kit.</summary>
        public readonly bool Own;
        /// <summary>The armory handed it out.</summary>
        public readonly bool Issued;
        /// <summary>What it is worth to the bot, with its rounds.</summary>
        public readonly float Score;

        public GunOnBot(WeaponTier tier, bool feeds, bool everyday, bool own, bool issued, float score)
        {
            Tier = tier;
            Feeds = feeds;
            Everyday = everyday;
            Own = own;
            Issued = issued;
            Score = score;
        }
    }

    /// <summary>
    /// At most one everyday gun and, while there is a cause for heavy weapons, one heavy one; rounds only for the guns it keeps. What a
    /// player gave stays whatever the count.
    /// </summary>
    internal static class GunRules
    {
        /// <summary>After a trip for rounds that brought nothing, or whose rounds were gone again: this long to the next (s) (APPROX A-26.2).</summary>
        public const double RoundsRetry = 30.0;
        /// <summary>After one that did (s): the pockets have settled by then.</summary>
        public const double RoundsSettle = 5.0;

        /// <summary>The heavy gun the bot fights with: the best it has rounds for (−1: none).</summary>
        public static int Heavy(IReadOnlyList<GunOnBot> guns)
        {
            int best = -1;
            for (int i = 0; i < guns.Count; i++)
            {
                if (guns[i].Tier == WeaponTier.Heavy && guns[i].Feeds && (best < 0 || guns[i].Score > guns[best].Score)) { best = i; }
            }
            return best;
        }

        /// <summary>
        /// The bot may be given another gun of this tier. A heavy one while there is a cause for it, or when it has nothing that shoots,
        /// and never a second: one that runs low is fed, not doubled. A lighter one only for a bot with nothing better than a blade.
        /// Special ones never (one the profile names is the caller's to allow).
        /// </summary>
        public static bool MayTake(IReadOnlyList<GunOnBot> guns, WeaponTier tier, bool heavyTime)
        {
            bool any = false, gun = false;
            foreach (var g in guns)
            {
                any |= g.Feeds;
                gun |= g.Feeds && g.Tier != WeaponTier.Melee;
            }
            return tier switch
            {
                WeaponTier.Heavy => (heavyTime || !any) && Heavy(guns) < 0,
                WeaponTier.Sidearm => !gun,
                WeaponTier.Melee => !any,
                _ => false,
            };
        }

        /// <summary>
        /// The gun stays on the bot: its own, the everyday one, and, when neither of these is heavy, the best heavy one while there is a
        /// cause for it or until the armory takes it back. Any other goes back, whatever is mounted on it, and its rounds with it.
        /// </summary>
        public static bool Stays(IReadOnlyList<GunOnBot> guns, int i, bool heavyTime)
        {
            var g = guns[i];
            if (g.Own || g.Everyday) { return true; }
            if (g.Tier != WeaponTier.Heavy || !(heavyTime || g.Issued) || i != Heavy(guns)) { return false; }
            foreach (var other in guns) { if (other.Tier == WeaponTier.Heavy && other.Feeds && (other.Own || other.Everyday)) { return false; } }
            return true;
        }

        /// <summary>
        /// Spare rounds left on the bot for a gun that stays (carried stacks): the most anybody fetches for it, so nothing is put back in
        /// the calm that the next alarm would send for again.
        /// </summary>
        public static float Keep(int everyday, int alarm) => Math.Max(1, Math.Max(everyday, alarm));

        /// <summary>
        /// The bot may set out for rounds: <paramref name="since"/> seconds after its last trip for them ended (+infinity: none yet).
        /// <paramref name="gained"/>: that one brought some or was cut short; <paramref name="gone"/>: it has no more now than when it set out then (put
        /// away, dropped, or fired); <paramref name="dry"/>: not a round left for the gun; <paramref name="room"/>: its pockets take
        /// more. No room: only the first load of a dry gun.
        /// </summary>
        public static bool MayGoForRounds(double since, bool gained, bool gone, bool dry, bool room) =>
            (room || dry) && since >= (gained && (dry || !gone) ? RoundsSettle : RoundsRetry);
    }
}
