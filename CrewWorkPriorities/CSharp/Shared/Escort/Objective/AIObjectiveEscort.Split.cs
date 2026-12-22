// 2.25.2 (group coordination, <Partners split>): two players go out with escorts that one of them called, and then walk apart: the
// other one was alone out there. Now, while the first keeps at least one, the escort nearest to the second goes with him, says so
// to both, and comes back when they are together again, when he is home, or when the first has nobody left. The order stays the
// first player's: a new order from anyone ends it. With one player outside this never happens.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>An escort lent to the player who walked off alone (2.25.2).</summary>
    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>The group counts as split after this long (s), and as together again after this long.</summary>
        private const double SplitFor = 8.0, TogetherFor = 5.0;
        /// <summary>Nobody walks farther than this (px, 60 m) to join the other one.</summary>
        private const float JoinRange = 6000f;

        /// <summary>The player who gave the order, while this escort is with another one (null: it is with its own charge).</summary>
        private Character lentFrom;
        /// <summary>The one it may go with, since when he is alone, and since when a reason to go back holds.</summary>
        private Character alone;
        private double aloneSince = double.NaN, backSince = double.NaN;

        /// <summary>Lent out or back, before this second is decided: only a guard, medic or helper really out there with its hands free.</summary>
        private void FollowTheSplit(double now)
        {
            if (lentFrom != null) { ComeBack(now); return; }
            if (Auto || !Partners.Settings.Split || !InField || IsDragging || job == Job.Treat || !Players.Is(Charge) || Charge.IsDead || Players.Helpless(Charge))
            {
                alone = null;
                return;
            }
            var other = AloneOut(out var team);
            if (other == null || other != alone) { (alone, aloneSince) = (other, now); return; }
            if (now - aloneSince < SplitFor || team.OrderBy(e => Vector2.DistanceSquared(e.character.WorldPosition, other.WorldPosition)).First() != this) { return; }
            var stays = team.First(e => e != this).character;
            (lentFrom, Charge, alone, backSince) = (Charge, other, null, double.NaN);
            Escort.Log(character, $"{lentFrom.Name} 和 {other.Name} 分開走了 → 我跟 {other.Name}，{stays.Name} 留在 {lentFrom.Name} 那邊");
            Speech.Say(character, Talk.Report, Topic.Escort, Lines.Get("escort.split", "[first]，你們分開了，我跟[second]走，[stays]留在你這邊。",
                ("first", lentFrom.DisplayName), ("second", other.DisplayName), ("stays", stays.DisplayName)), $"cwpescortsplit{character.ID}", 60f);
        }

        /// <summary>
        /// A player of the crew out there, up, too far from the charge to be one party (Party's wider edge), with no escort of his
        /// own and near enough to join; null: none, or this charge has fewer than two escorts.
        /// </summary>
        private Character AloneOut(out System.Collections.Generic.List<AIObjectiveEscort> team)
        {
            team = null;
            foreach (var c in Character.CharacterList)
            {
                if (c == Charge || !Players.Present(c) || !Sides.IsCrew(c) || Players.Helpless(c) || !Escort.IsAway(c) || WorldState.Unplaced(c)) { continue; }
                if (Party.Linked(Vector2.Distance(c.WorldPosition, Charge.WorldPosition), true) || Vector2.Distance(c.WorldPosition, character.WorldPosition) > JoinRange) { continue; }
                team ??= Escort.TeamOf(Charge).Where(e => e.InField).ToList();
                if (team.Count < 2 || !team.Contains(this)) { return null; }
                if (Escort.TeamOf(c).Count == 0) { return c; }
            }
            return null;
        }

        /// <summary>Back to the one who gave the order: together again, the other one home or gone, or nobody left with the first.</summary>
        private void ComeBack(double now)
        {
            bool gone = Charge == null || Charge.Removed || Charge.IsDead || !Partners.Settings.Split;
            if (!gone && IsDragging) { return; }
            bool over = gone || !Escort.IsAway(Charge) || Party.Linked(Vector2.Distance(Charge.WorldPosition, lentFrom.WorldPosition), false) ||
                (Escort.IsAway(lentFrom) && !lentFrom.IsDead && !Players.Helpless(Charge) && Escort.TeamOf(lentFrom).Count == 0);
            if (!over) { backSince = double.NaN; return; }
            if (double.IsNaN(backSince)) { backSince = now; }
            if (!gone && now - backSince < TogetherFor) { return; }
            Escort.Log(character, $"回到 {lentFrom.Name} 這邊（原本陪同的人）");
            (Charge, lentFrom, backSince) = (lentFrom, null, double.NaN);
        }
    }
}
