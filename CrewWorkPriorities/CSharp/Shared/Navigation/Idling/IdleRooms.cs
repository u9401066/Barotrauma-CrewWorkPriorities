using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 閒著的人待哪裡 (2.23.1, &lt;Doorways idlespread&gt;). Vanilla's idle draws its next room by width and nearness (up and down
    /// counts five times) and never asks who is there already, so idle crew gather around the deck they happen to be on; two of
    /// them move apart only within half a metre. Here, for our idle bots: every idle crewmate in a room, or on the way to it,
    /// makes it less likely; so do a helm, a reactor, a gun or a ladder in it; and nobody stands still on a ladder's foot or in a
    /// doorway. Characters don't collide (Ragdoll.UpdateCollisionCategories: walls, platforms, stairs, level, never other
    /// characters), so an idle bot never blocks a body, and nobody is made to give way. Every few minutes the console's
    /// detail names who idles where.
    /// </summary>
    internal static partial class IdleRooms
    {
        internal static Module Register() => new Module("閒著的人待哪裡")
        {
            Tick = (m, c) => Report(),
            Reset = Reset,
            Patches = p =>
            {
                p.Patch(typeof(AIObjectiveIdle), "FindTargetHulls", typeof(IdleRooms), postfix: nameof(TargetHullsPostfix));
                p.Patch(typeof(AIObjectiveIdle), "Wander", typeof(IdleRooms), prefix: nameof(WanderPrefix), args: new[] { typeof(float) });
            }
        };

        /// <summary>A room where others work: a helm, a reactor, a gun's controls.</summary>
        private const float WorkRoom = 0.25f;
        /// <summary>A narrow room with a ladder: a way through.</summary>
        private const float Shaft = 0.2f;
        private const float ShaftWidth = 400f;
        private const double RoomsFor = 60.0;
        /// <summary>This near to a ladder or a doorway (px) is in it; the place to stand is this far from all of them.</summary>
        private const float InTheWay = 55f;
        private const float OutOfTheWay = 80f;
        private const double LookInterval = 1.0;
        private const double ReportInterval = 180.0;
        private static readonly Identifier TurretTag = "turret".ToIdentifier();

        private sealed class Stand
        {
            public double Next;
            /// <summary>Where it goes to stand (in the sub's frame); NaN: it's fine where it is.</summary>
            public float X = float.NaN;
        }

        private static Dictionary<Hull, float> rooms => Mine.rooms;
        private static Dictionary<Character, Stand> stands => Mine.stands;
        private static ref double roomsAt => ref Mine.roomsAt;
        private static ref double nextReport => ref Mine.nextReport;
        private static ref int drawn => ref Mine.drawn;
        private static ref int moved => ref Mine.moved;
        private static ref int most => ref Mine.most;

        public static void Reset()
        {
            rooms.Clear();
            stands.Clear();
            roomsAt = double.NegativeInfinity;
            nextReport = 0.0;
            drawn = moved = most = 0;
        }

        private static bool Concerns(Character bot) => bot != null && Doorways.Settings.IdleSpread && Config.Enabled && Config.IsAuthority && Config.IsManagedBot(bot);

        /// <summary>The idle crew (bots with nothing to do) and the room each is in or on its way to.</summary>
        private static IEnumerable<(Character Bot, Hull Room)> Idle()
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || c.Removed || c.IsIncapacitated || !Sides.IsCrew(c)) { continue; }
                if ((c.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective is AIObjectiveIdle idle) { yield return (c, idle.currentTarget ?? c.CurrentHull); }
            }
        }

        /// <summary>Postfix of AIObjectiveIdle.FindTargetHulls: the same rooms, drawn with other odds.</summary>
        public static void TargetHullsPostfix(AIObjectiveIdle __instance, List<Hull> ___targetHulls, List<float> ___hullWeights)
        {
            try
            {
                var bot = __instance.character;
                if (!Concerns(bot) || ___targetHulls.Count != ___hullWeights.Count || ___targetHulls.Count < 2) { return; }
                Survey();
                drawn++;
                var others = Idle().Where(i => i.Bot != bot && i.Room != null).GroupBy(i => i.Room).ToDictionary(g => g.Key, g => g.Count());
                for (int i = 0; i < ___targetHulls.Count; i++)
                {
                    others.TryGetValue(___targetHulls[i], out int there);
                    // One there: a quarter; two: a ninth. Never nothing: in a small sub there may be no other room.
                    ___hullWeights[i] *= (rooms.TryGetValue(___targetHulls[i], out float share) ? share : 1f) / ((1f + there) * (1f + there));
                }
            }
            catch (Exception e) { ModLog.Error("IdleRooms.TargetHulls", e); }
        }

        /// <summary>What the rooms are, looked at once a minute.</summary>
        private static void Survey()
        {
            double now = GameClock.Now;
            if (now - roomsAt < RoomsFor) { return; } // R20 hold: rooms don't change
            roomsAt = now;
            rooms.Clear();
            void Put(Hull hull, float share)
            {
                if (hull != null) { rooms[hull] = rooms.TryGetValue(hull, out float was) ? Math.Min(was, share) : share; }
            }
            foreach (var item in ItemScan.Of(ScanBucket.Steering)) { Put(item.CurrentHull, WorkRoom); }
            foreach (var item in ItemScan.Of(ScanBucket.Reactor)) { Put(item.CurrentHull, WorkRoom); }
            foreach (var turret in ItemScan.Tagged(TurretTag))
            {
                // Its periscope: the controller wired to it.
                foreach (var controller in turret.GetConnectedComponents<Controller>()) { Put(controller.Item.CurrentHull, WorkRoom); }
            }
            foreach (var ladder in Ladder.List)
            {
                if (ladder?.Item == null || ladder.Item.Removed) { continue; }
                foreach (var hull in Hull.HullList)
                {
                    if (hull.Submarine == ladder.Item.Submarine && hull.RectWidth < ShaftWidth && Submarine.RectsOverlap(hull.Rect, ladder.Item.Rect)) { Put(hull, Shaft); }
                }
            }
        }

        /// <summary>
        /// Prefix of AIObjectiveIdle.Wander: about to stand still on a ladder's foot or in a doorway, it goes to the nearest place
        /// in the room clear of them first (vanilla never moves anyone in a room under 4.5 m wide).
        /// </summary>
        public static bool WanderPrefix(AIObjectiveIdle __instance, float deltaTime, float ___standStillTimer)
        {
            try
            {
                if (___standStillTimer <= 0f) { return true; }
                var bot = __instance.character;
                if (!Concerns(bot) || bot.IsClimbing || bot.AnimController.InWater || bot.CurrentHull == null) { return true; }
                // 2.25.0: on a chair it is where it belongs, also beside a door (vanilla would seat it there again, back and forth).
                if (bot.SelectedSecondaryItem != null)
                {
                    stands.Remove(bot);
                    return true;
                }
                double now = GameClock.Now;
                if (!stands.TryGetValue(bot, out var s))
                {
                    if (stands.Count > 64) { stands.Clear(); }
                    stands[bot] = s = new Stand();
                }
                // R20 instance: one idle bot's look around
                if (now >= s.Next)
                {
                    s.Next = now + LookInterval;
                    bool going = !float.IsNaN(s.X);
                    s.X = PlaceFor(bot, going);
                    if (!going && !float.IsNaN(s.X)) { moved++; }
                }
                if (float.IsNaN(s.X)) { return true; }
                float side = s.X - bot.Position.X;
                if (Math.Abs(side) < 15f)
                {
                    s.X = float.NaN;
                    return true;
                }
                bot.ReleaseSecondaryItem();
                __instance.PathSteering.Reset();
                __instance.PathSteering.SteeringManual(deltaTime, new Vector2(Math.Sign(side), 0f));
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("IdleRooms.Wander", e);
                return true;
            }
        }

        /// <summary>The nearest place in its room clear of the ladders and doorways; NaN: it's clear already, or no place is.</summary>
        private static float PlaceFor(Character bot, bool going)
        {
            var hull = bot.CurrentHull;
            float x = bot.Position.X;
            var taken = new List<float>();
            foreach (var ladder in Ladder.List)
            {
                if (ladder?.Item != null && ladder.Item.Submarine == hull.Submarine && Submarine.RectsOverlap(hull.Rect, ladder.Item.Rect)) { taken.Add(ladder.Item.Rect.Center.X); }
            }
            foreach (var gap in hull.ConnectedGaps)
            {
                if (gap.ConnectedDoor != null) { taken.Add(gap.Rect.Center.X); }
            }
            if (!taken.Any(t => Math.Abs(t - x) < (going ? OutOfTheWay - 5f : InTheWay))) { return float.NaN; }
            float best = float.NaN;
            foreach (float place in taken.SelectMany(t => new[] { t - OutOfTheWay, t + OutOfTheWay }))
            {
                if (place < hull.Rect.X + 30f || place > hull.Rect.Right - 30f || taken.Any(t => Math.Abs(t - place) < OutOfTheWay - 5f)) { continue; }
                if (float.IsNaN(best) || Math.Abs(place - x) < Math.Abs(best - x)) { best = place; }
            }
            return best;
        }

        /// <summary>Who idles where, for the next time someone says a room is crowded.</summary>
        private static void Report()
        {
            if (!Config.Enabled || !Config.IsAuthority || !Cadence.Due(ref nextReport, GameClock.Now, ReportInterval)) { return; }
            var here = Idle().Where(i => i.Bot.CurrentHull != null).GroupBy(i => i.Bot.CurrentHull).OrderByDescending(g => g.Count()).ToList();
            if (here.Count == 0) { return; }
            most = Math.Max(most, here[0].Count());
            static int People(Hull room) => Character.CharacterList.Count(c => c.CurrentHull == room && !c.IsDead && Sides.IsCrew(c));
            Log.Detail(LogArea.Movement, $"[CWP 路網] 閒著的人在哪：{string.Join("、", here.Take(6).Select(g => $"{Storage.HullName(g.Key)} {g.Count()}（{string.Join("、", g.Select(i => i.Bot.Name))}；房裡共 {People(g.Key)} 人）"))}");
        }

        /// <summary>For cwp_status.</summary>
        public static string Summary() =>
            $"閒著的人：{(Doorways.Settings.IdleSpread ? $"分散（選房間 {drawn} 次、從門口和梯子讓開 {moved} 次）" : "照原版")}｜同一間最多 {most} 個（每 3 分鐘看一次）";
    }
}
