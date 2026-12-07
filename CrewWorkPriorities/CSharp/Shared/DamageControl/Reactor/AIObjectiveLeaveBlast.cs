using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Out of a reactor's blast before it melts down (<see cref="Meltdown"/>): by <see cref="Meltdown.Route"/>, to a room
    /// beyond the blast without fire if there is one, else to the part of a room out of its reach, else through the flames
    /// only while the bot holds out for the crossing with the escape margin and a second to spare (fire safety's escape
    /// would turn it round halfway: live run 128, back and forth under the burning reactor room), else to the fire-free
    /// spot farthest from the reactor; then held there until the reactor has blown or its timer falls again, so no job
    /// takes the bot back in. Once the fire escape has turned it back from a crossing, no crossing for 10 s. Vanilla's finding
    /// safety waits on the way (it stops in the first safe room, often inside the blast) and while the bot waits out of
    /// the blast's reach (<see cref="KeepsOut"/>); the way out of the flames still goes first. A spot in a pocket behind
    /// the blast is the last resort for a bot without a suit, and one already out of the blast's reach stays where it is
    /// rather than cross the flames (<see cref="Meltdown.Route"/>; live run 135).
    /// </summary>
    internal sealed class AIObjectiveLeaveBlast : AIObjective
    {
        private const double PlanInterval = 0.5;
        /// <summary>A room the go-to gave up on, or a crossing the fire escape turned it back from, is left alone this long.</summary>
        private const double AvoidFor = 10.0;
        /// <summary>At the spot to stand on (out of the blast's reach in a room partly in it, or the farthest fire-free one) within this many px.</summary>
        private const float AtSpot = 25f;

        public override Identifier Identifier { get; set; } = "cwp leave blast".ToIdentifier();
        public override bool ForceRun => true;
        public override bool KeepDivingGearOn => true;
        public override bool AllowInAnySub => true;
        public override bool AllowInFriendlySubs => true;
        /// <summary>The way out may lead through rooms that are unsafe (fire, water): staying in the blast is worse.</summary>
        public override bool IgnoreUnsafeHulls => true;

        private readonly Item reactor;
        private AIObjectiveGoTo goTo;
        private Meltdown.Way way;
        private double nextPlan, refusedUntil = double.NegativeInfinity;
        private string lastRoute;
        private readonly Dictionary<Hull, double> avoid = new Dictionary<Hull, double>();

        /// <summary>In the room it went to (no part of it within the blast), at its spot, or out of the blast with nowhere better: waiting there.</summary>
        internal bool Holding { get; private set; }

        /// <summary>
        /// Waiting out of the blast's reach: vanilla's finding safety waits too (a room it calls unsafe for the flames next
        /// door sent the bot off, and back within the blast: live run 135, 705 px from the reactor when it blew). The way
        /// out of the flames and of rising water still go first, and air (PriorityRules).
        /// </summary>
        internal bool KeepsOut => Holding && Meltdown.OutOfReach(character.WorldPosition, reactor);

        /// <summary>For the test harness: how it is getting out (or waiting).</summary>
        internal Meltdown.WayKind Kind => way.Kind;

        public AIObjectiveLeaveBlast(Character character, AIObjectiveManager objectiveManager, Item reactor) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.reactor = reactor;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            // The fire escape took it out of the flames on the way through them: that crossing is off for a while (the two
            // took turns, 95 back down and 94 up again: live run 128).
            if (way.Kind == Meltdown.WayKind.Cross && FireSafety.Escaping(character) && Timing.TotalTime >= refusedUntil)
            {
                refusedUntil = Timing.TotalTime + AvoidFor;
                nextPlan = 0;
                DebugConsole.NewMessage($"[CWP 熔毀] {character.Name} 穿過火去 {Storage.HullName(way.Room)} 撐不住、被帶回來 → {AvoidFor:0} 秒內不再穿過火", Color.Orange);
            }
            Priority = Meltdown.Running(reactor) ? Meltdown.EscapePriority : 0f;
            return Priority;
        }

        /// <summary>Vanilla only completes the current objective: one held back (something more urgent ran) still ends once the danger is over.</summary>
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (!IsCompleted && CheckObjectiveState()) { IsCompleted = true; }
        }

        /// <summary>Over once the reactor has blown or its meltdown timer falls again.</summary>
        public override bool CheckObjectiveState() => !Meltdown.Running(reactor) || character.IsDead;

        public override void Act(float deltaTime)
        {
            // Planned again while waiting too: a way without fire that opens up (the fire put out) is taken.
            Plan();
            var room = way.Room;
            bool spot = way.Kind is Meltdown.WayKind.Shelter or Meltdown.WayKind.Outside ||
                (way.Kind == Meltdown.WayKind.Cross && room != null && !Meltdown.Beyond(room, reactor));
            bool there = room != null && character.CurrentHull == room;
            Holding = (there && !spot && Meltdown.Beyond(room, reactor)) || (there && spot && Math.Abs(character.WorldPosition.X - way.Spot.X) <= AtSpot) ||
                Meltdown.Beyond(character.WorldPosition, reactor) || (way.Kind == Meltdown.WayKind.None && !FireSafety.InDanger(character.WorldPosition, 0f));
            if (Holding)
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                return;
            }
            if (room == null)
            {
                // No room to go to: straight away from the reactor along the floor.
                float away = Math.Sign(character.WorldPosition.X - reactor.WorldPosition.X);
                SteeringManager.SteeringManual(deltaTime, new Vector2(away == 0f ? 1f : away, 0f));
                return;
            }
            if (character.CurrentHull == room && spot)
            {
                // In the room: along its floor to the spot.
                RemoveSubObjective(ref goTo);
                SteeringManager.SteeringManual(deltaTime, new Vector2(Math.Sign(way.Spot.X - character.WorldPosition.X), 0f));
                return;
            }
            // Through the flames: as long as the crossing takes, plus a second (fire safety's exposure time would turn it back),
            // from the moment it is in a burning room on the way, not only once burned (review: fire safety's early way out,
            // for a bot the flames will reach within a moment, turned it round as it walked up to them).
            if (way.Kind == Meltdown.WayKind.Cross && (FireSafety.Exposed(character) || Meltdown.Burning(character.CurrentHull)))
            {
                FireSafety.Allow(character, way.FireSeconds + 1f);
            }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(room, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false) { SpeakIfFails = false },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    avoid[room] = Timing.TotalTime + AvoidFor;
                    RemoveSubObjective(ref goTo);
                    way = default;
                    nextPlan = 0;
                });
        }

        private void Plan()
        {
            double now = Timing.TotalTime;
            if (now < nextPlan) { return; }
            nextPlan = now + PlanInterval;
            foreach (var gone in avoid.Where(p => p.Value <= now).Select(p => p.Key).ToList()) { avoid.Remove(gone); }
            var previous = way.Room;
            way = Meltdown.Route(character, reactor, avoid.Keys, previous, Meltdown.SecondsLeft(reactor), refused: now < refusedUntil);
            if (way.Room != previous) { RemoveSubObjective(ref goTo); }
            string where = Storage.HullName(way.Room);
            string route = way.Kind switch
            {
                Meltdown.WayKind.Beyond => $"去 {where}（約 {way.Seconds:0.0} 秒，不經過火）",
                Meltdown.WayKind.Outside => way.Seconds <= 0f ? $"已經在爆炸範圍外（{where}），沒有不經過火又更遠的地方 → 留在這裡等"
                    : way.Pocket ? $"去 {where} 離反應爐最遠處（爆炸範圍外，約 {way.Seconds:0.0} 秒；那裡只通到爆炸範圍內，別的路要穿過火、撐不住）"
                    : $"去 {where} 離反應爐最遠處（爆炸範圍外，約 {way.Seconds:0.0} 秒）",
                Meltdown.WayKind.Cross => $"去 {where}（要穿過火約 {way.FireSeconds:0.0} 秒，撐得住約 {Show(way.Life)} 秒）",
                Meltdown.WayKind.Shelter => $"出去的路都要穿過火、撐不住或沒有路 → 先在 {where} 離反應爐最遠處等",
                _ => "沒有更遠的地方 → 留在這裡等",
            };
            if (route == lastRoute) { return; }
            lastRoute = route;
            DebugConsole.NewMessage($"[CWP 熔毀] {character.Name} 撤離：{route}", Color.LightBlue);
        }

        private static string Show(float seconds) => float.IsInfinity(seconds) || seconds > 999f ? "∞" : seconds.ToString("0");

        /// <summary>
        /// With no room out of the blast: the farthest spot is worth going to only when it is farther from the reactor than
        /// the bot is now (2.18.0 review: the farthest room sent a bot already in it back towards the reactor). Checked by cwp:selftest.
        /// </summary>
        internal static bool Farther(bool own, float roomDistance, float botDistance) => !own && roomDistance > botDistance;

        /// <summary>
        /// A room to wait in: no fire, not unsafe for anything else (enemies, deep water or deadly pressure for this bot), not
        /// one vanilla's finding safety found unreachable or too low to stand in, and not one needing diving gear it lacks.
        /// </summary>
        internal static bool Fits(Character c, Hull h, ICollection<Hull> avoid)
        {
            var ai = c.AIController as HumanAIController;
            if (h == null || h.FireSources.Count > 0 || (avoid != null && avoid.Contains(h)) || (ai != null && ai.UnreachableHulls.Contains(h))) { return false; }
            if (h.Rect.Height < ConvertUnits.ToDisplayUnits(c.AnimController.ColliderHeightFromFloor) * 2f || FireSafety.InDanger(h.WorldPosition, 0f, h)) { return false; }
            if (ai != null && ai.NeedsDivingGear(h, out _) && !HumanAIController.HasDivingGear(c)) { return false; }
            return FireSafety.UnsafeOnlyForFire(c, h);
        }
    }
}
