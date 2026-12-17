using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// FLANK posts (2.21.3): for each open door or hatch between the enemy's room and the next one, the nearest walkway
    /// point of the next room (not on a ladder) within 2 m of the gap. Kept only in a dry, fire-free room without lethal
    /// pressure, within &lt;CombatFixes flanktime&gt; seconds' walk not by way of the enemy's room (review fix 1), with nobody standing there. A firing post must be 30-150°
    /// from every other shooter's bearing on the enemy (never opposite: misses go on into the other shooter, IA5); a
    /// far-side post (for a melee assist, no shot from it) must be on the far side of the tangle. The nearest by walk wins.
    /// None: the shooter keeps its distance, counted "側翼：沒有位置（why）".
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>A post this close to a gap's centre (px).</summary>
        private const float PostReach = 200f;
        /// <summary>A crewmate this close to a post (px) takes it.</summary>
        private const float PostTaken = 150f;
        /// <summary>A post reached within this distance (px).</summary>
        private const float PostArrive = 60f;
        /// <summary>A post given up isn't chosen again for this long (s).</summary>
        private const double PostMemory = 20.0;
        /// <summary>Firing bearings: at least this far from another shooter's (degrees).</summary>
        private const float MinBearing = 30f;
        /// <summary>Firing bearings: at most this far from another shooter's (degrees; beyond is opposite: cross-fire).</summary>
        private const float MaxBearing = 150f;
        /// <summary>A post whose walk by the enemy is at most this much longer (s) lies through the enemy's room (ContactClock.PathAvoids).</summary>
        private const float FlankSlack = 1.5f;
        /// <summary>Float noise (s) between the walk round the enemy's room and the shortest one; any real detour means the shortest way, the one vanilla takes, goes through it.</summary>
        private const float RoomDetour = 0.01f;

        /// <summary>The go-to a flank adds to a combat objective (TryAddSubObjective needs a field to hold it, V13).</summary>
        private sealed class GoToHolder
        {
            /// <summary>The go-to to the post, or null.</summary>
            public AIObjectiveGoTo GoTo;
        }

        private static readonly Dictionary<AIObjectiveCombat, GoToHolder> holders = new Dictionary<AIObjectiveCombat, GoToHolder>();
        private static readonly Dictionary<WayPoint, double> spentPosts = new Dictionary<WayPoint, double>();
        private static readonly Dictionary<Character, double> flankSaid = new Dictionary<Character, double>();

        /// <summary>Forgets the flanks (round start).</summary>
        private static void ResetFlank()
        {
            holders.Clear();
            spentPosts.Clear();
            flankSaid.Clear();
        }

        /// <summary>
        /// Flank posts around <paramref name="enemyHull"/> for a shooter at <paramref name="from"/> (walk times from there): the
        /// candidates in order of walk time, and why there is none (only opposite, only ladders, too far, through the enemy, dangerous, taken,
        /// not on the far side, no open gap). <paramref name="shooters"/>: other shooters' positions (firing posts);
        /// <paramref name="tangle"/>: who is wrapped up with the enemy (far-side posts). The live check calls it on the real sub.
        /// </summary>
        internal static List<(WayPoint Post, Hull Room, float Seconds)> Posts(Hull enemyHull, Vector2 enemyAt, Vector2 from, bool suited,
            IReadOnlyList<Vector2> shooters, IReadOnlyList<Vector2> tangle, bool farSide, float maxSeconds, Character self, out string none)
        {
            var found = new List<(WayPoint, Hull, float)>();
            var why = new List<string>();
            none = "沒有開著的門";
            if (enemyHull == null) { return found; }
            var fromHull = Hull.FindHull(from, null, useWorldCoordinates: true);
            foreach (var gap in enemyHull.ConnectedGaps)
            {
                if (gap == null || !gap.IsRoomToRoom || gap.Open < 0.5f) { continue; }
                var room = gap.linkedTo.OfType<Hull>().FirstOrDefault(h => h != enemyHull);
                if (room == null) { continue; }
                var nearby = WayPoint.WayPointList.Where(w => w.SpawnType == SpawnType.Path && w.CurrentHull == room &&
                    Vector2.DistanceSquared(w.WorldPosition, gap.WorldPosition) <= PostReach * PostReach).ToList();
                var post = nearby.Where(w => w.Ladders == null).OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, gap.WorldPosition)).FirstOrDefault();
                if (post == null) { why.Add(nearby.Count > 0 ? "只有梯子" : "沒有路點"); continue; }
                if (spentPosts.TryGetValue(post, out double spent) && Timing.TotalTime - spent < PostMemory) { why.Add("剛放棄過"); continue; }
                if (room.WaterPercentage >= 50f || room.FireSources.Count > 0 || room.LethalPressure > 0f) { why.Add("危險"); continue; }
                float seconds = HullChart.Seconds(from, post.WorldPosition, suited);
                if (!(seconds <= maxSeconds)) { why.Add("太遠"); continue; }
                // Review fix 1: not by way of the enemy's room (past the tangle with a held gun): going by the enemy costs at
                // most FlankSlack more than the way there (the hull chart's walks; vanilla's path doesn't avoid enemies).
                if (!ContactClock.PathAvoids(HullChart.Seconds(from, enemyAt, suited), HullChart.Seconds(enemyAt, post.WorldPosition, suited), seconds, FlankSlack))
                {
                    why.Add("要穿過敵人");
                    continue;
                }
                // 2.21.3 F1 (S-CC 5 on K-01: three posts lay through the enemy's room): passing the enemy's position by more
                // than the slack isn't enough; a shooter outside that room must not walk through it at all (its shortest
                // way there keeps out of it). One already in it just walks out.
                if (fromHull != null && fromHull != enemyHull && !(HullChart.SecondsAvoiding(from, post.WorldPosition, enemyHull, suited) <= seconds + RoomDetour))
                {
                    why.Add("要穿過敵人");
                    continue;
                }
                if (Character.CharacterList.Any(c => c != self && !c.IsDead && c.IsHuman && c.OnOurTeam() &&
                    Vector2.DistanceSquared(c.WorldPosition, post.WorldPosition) < PostTaken * PostTaken)) { why.Add("有人站著"); continue; }
                if (farSide)
                {
                    bool far = tangle.All(t => (t.X - enemyAt.X) * (post.WorldPosition.X - enemyAt.X) < 0f || Math.Abs(t.Y - enemyAt.Y) > 100f);
                    if (!far) { why.Add("不在另一側"); continue; }
                }
                else
                {
                    string bad = shooters.Select(p => Bearing(post.WorldPosition - enemyAt, p - enemyAt)).Select(a => a > MaxBearing ? "只有對面" : a < MinBearing ? "同一邊" : null).FirstOrDefault(b => b != null);
                    if (bad != null) { why.Add(bad); continue; }
                }
                found.Add((post, room, seconds));
            }
            found.Sort((a, b) => a.Item3.CompareTo(b.Item3));
            if (why.Count > 0)
            {
                string[] order = { "只有對面", "太遠", "要穿過敵人", "危險", "只有梯子", "有人站著", "不在另一側", "同一邊", "剛放棄過", "沒有路點" };
                none = order.FirstOrDefault(why.Contains) ?? why[0];
            }
            return found;
        }

        /// <summary>The angle between two bearings from the enemy (degrees, 0-180).</summary>
        internal static float Bearing(Vector2 a, Vector2 b)
        {
            if (a.LengthSquared() < 1f || b.LengthSquared() < 1f) { return 0f; }
            float cos = MathHelper.Clamp(Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b)), -1f, 1f);
            return MathHelper.ToDegrees((float)Math.Acos(cos));
        }

        /// <summary>The best post for <paramref name="s"/> on <paramref name="e"/> (null: none, why in <paramref name="none"/>).</summary>
        private static WayPoint FindPost(Character s, Character e, bool farSide, IReadOnlyList<Character> tangle, out string none)
        {
            double now = Timing.TotalTime;
            var others = farSide ? new List<Vector2>() : OtherShooters(s, e, now).Select(o => o.WorldPosition).ToList();
            var posts = Posts(e.CurrentHull, e.WorldPosition, s.WorldPosition, s.IsProtectedFromPressure, others,
                tangle.Select(t => t.WorldPosition).ToList(), farSide, Fixes.FlankTime.Value, s, out none);
            return posts.Count > 0 ? posts[0].Post : null;
        }

        /// <summary>Other bots firing at or held on <paramref name="e"/> right now (their bearings bound a firing post).</summary>
        private static IEnumerable<Character> OtherShooters(Character s, Character e, double now)
        {
            var list = new HashSet<Character>();
            if (shooters.TryGetValue(e, out var holders0)) { foreach (var kv in holders0) { if (kv.Key != s && now - kv.Value <= ShooterHold) { list.Add(kv.Key); } } }
            foreach (var kv in held) { if (kv.Key != s && kv.Value.Enemy == e && now - kv.Value.Last < CoordGap) { list.Add(kv.Key); } }
            return list.Where(c => !c.Removed && !c.IsDead);
        }

        /// <summary>
        /// FLANK may start: the switch, nothing on the shooter (latched, after it, within 1.2 m), not hit in 5 s, and no
        /// player order or escort (V7: the order decides where it stands).
        /// </summary>
        private static bool FlankAllowed(Character s, Character e, double now)
        {
            if (!Fixes.Flank.On || OnMe(s, e) || now - InjuryLog.LastHostileHit(s) < 5.0) { return false; }
            return !HasOrder(s);
        }

        /// <summary>The bot has a player order (other than fighting intruders) or escorts (the monitors: no flank then).</summary>
        internal static bool Ordered(Character s) => s != null && HasOrder(s);

        /// <summary>A player order other than fighting intruders, or an escort: the order decides where it stands.</summary>
        private static bool HasOrder(Character s)
        {
            var order = (s.AIController as HumanAIController)?.ObjectiveManager.CurrentOrder;
            return Escort.Of(s) != null || (order != null && !(order is AIObjectiveFightIntruders));
        }

        /// <summary>Starts a flank to <paramref name="post"/>: the go-to is added by the Engage prefix; a line (30 s per bot), counted.</summary>
        private static void StartFlank(Character s, Character e, ShooterRec rec, WayPoint post, bool farPost, double now)
        {
            rec.Stance = Stance.Flank;
            rec.Since = now;
            rec.Post = post;
            rec.PostHull = post.CurrentHull;
            rec.FarPost = farPost;
            rec.EnemyHull = e.CurrentHull;
            rec.FollowRemoved = rec.Reached = rec.Failed = false;
            rec.Recomputed = false;
            rec.PileSince = double.NegativeInfinity;
            string room = Storage.HullName(post.CurrentHull);
            if (!flankSaid.TryGetValue(s, out double said) || now - said >= 30.0)
            {
                flankSaid[s] = now;
                SayLine(s, Talk.Report, "combat.flank", "我從[room]那邊打。", 30f, ("room", room));
            }
            Coordinate(Rule.Flank, s, $"{e.DisplayName}，去 {room}（{(farPost ? "另一側，換近戰" : "射擊位")}）", at: now);
        }

        /// <summary>
        /// A flank's exits (true: decide again): reached the post (a far-side one: the assist check), out of time, the enemy
        /// moved rooms (one new post, then give up), attacked, the lane free (it fired), an order came.
        /// </summary>
        private static bool FlankExits(Character s, Character e, ShooterRec rec, bool heldNow, double now)
        {
            string quit = null;
            if (rec.Reached || (rec.Post != null && Vector2.DistanceSquared(s.WorldPosition, rec.Post.WorldPosition) <= PostArrive * PostArrive))
            {
                rec.NoFlankUntil = now + 10.0;
                SetStance(s, rec, Fixes.Standoff.On ? Stance.Standoff : Stance.Hold, null, now);
                return true;
            }
            if (rec.Failed) { quit = "走不到"; }
            else if (now - rec.Since > Fixes.FlankTime.Value) { quit = "逾時"; }
            else if (OnMe(s, e) || now - InjuryLog.LastHostileHit(s) < 2.0) { quit = "被攻擊"; }
            else if (HasOrder(s)) { quit = "有命令"; }
            else if (!heldNow && FiredSince(s, now - 1.5)) { quit = "射線清了"; }
            else if (e.CurrentHull != rec.EnemyHull)
            {
                var post = rec.Recomputed ? null : FindPost(s, e, rec.FarPost, CombatRoles.Tangle(e, s), out _);
                if (post == null) { quit = "目標換房間"; }
                else
                {
                    EndFlank(rec);
                    rec.Recomputed = true;
                    rec.Post = post;
                    rec.PostHull = post.CurrentHull;
                    rec.EnemyHull = e.CurrentHull;
                    rec.FollowRemoved = rec.Reached = rec.Failed = false;
                    return false;
                }
            }
            if (quit == null) { return false; }
            if (rec.Post != null) { spentPosts[rec.Post] = now; }
            Coordinate(Rule.FlankAbandon, s, $"{e.DisplayName}，{Storage.HullName(rec.PostHull)}", quit, now);
            if (quit == "射線清了") { EndStance(s, quit, now); }
            else { SetStance(s, rec, Fixes.Standoff.On ? Stance.Standoff : Stance.Hold, null, now); }
            return false;
        }

        /// <summary>No post: keep the range, counted "側翼：沒有位置（why）", no new look for 5 s.</summary>
        private static void NoPost(Character s, Character e, ShooterRec rec, string why, double now)
        {
            rec.NoFlankUntil = now + 5.0;
            Coordinate(Rule.FlankNone, s, e.DisplayName, why, now);
        }

        /// <summary>Ends a flank's go-to (vanilla adds its follow again in the next frame).</summary>
        private static void EndFlank(ShooterRec rec)
        {
            var combat = rec.Combat;
            if (combat == null || !holders.TryGetValue(combat, out var holder)) { return; }
            if (holder.GoTo != null) { combat.RemoveSubObjective(ref holder.GoTo); }
            holders.Remove(combat);
        }
    }
}
