using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Swims to the nearest room of our sub (a room with a door to the sea first) and, once inside, on to a proper room (not
    /// the hatch shaft or the airlock it came in by: done there, bots drifted back out and had to be sent again). Docked at
    /// our own station (2.20.6) the station's rooms are home too: its way in may be taken (the sub's still first) and
    /// being inside either is done; undocked, only the sub.
    /// </summary>
    internal sealed class AIObjectiveComeAboard : AIObjective
    {
        private const double Timeout = 120.0;
        /// <summary>Above find safety outside (80), below combat (90+).</summary>
        private const float ComePriority = 85f;
        /// <summary>Inside but no proper room reached this long (all wet, on fire, held by intruders): done where it is.</summary>
        private const double SettleLimit = 15.0;

        public override Identifier Identifier { get; set; } = "cwp come aboard".ToIdentifier();
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;
        public override bool ForceRun => true;

        private readonly double started = Timing.TotalTime;
        private readonly HashSet<Hull> bad = new HashSet<Hull>();
        private AIObjectiveGoTo goTo;
        private Hull target;
        private double insideSince = double.NaN;

        /// <summary>Home now, by the shortest way in, then into a proper room.</summary>
        public AIObjectiveComeAboard(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        /// <summary>Its priority, and whether it is done or gave up.</summary>
        public override float GetPriority()
        {
            // A player order, an escort job, a rescue or a breach came up meanwhile: they decide.
            if (!AtHome() && (Escort.HasActiveOrders(objectiveManager) || (Escort.Of(objectiveManager) is AIObjectiveEscort escort && !escort.OnStandby && !escort.Idle) ||
                OutsideRescue.IsRescuer(character) || SelfRescue.IsBreaching(character)))
            {
                Abandon = true;
                Priority = 0f;
                return Priority;
            }
            if (Done())
            {
                IsCompleted = true;
                Priority = 0f;
                return Priority;
            }
            if (Timing.TotalTime - started > Timeout && !AtHome())
            {
                Abandon = true;
                Priority = 0f;
                return Priority;
            }
            Priority = ComePriority;
            return Priority;
        }

        /// <summary>In a room of home: the crew sub, or our station while it is joined to it (<see cref="HomeScope.IsHome"/>).</summary>
        private bool AtHome() => character.CurrentHull != null && HomeScope.IsHome(character.Submarine);

        /// <summary>
        /// A room to end in (checked by cwp:selftest's smoke part on the loaded sub): dry, breathable, no fire, no intruder,
        /// not a wet room, and not a way in (an airlock by name, a hatch shaft, a room with a door or opening to the sea).
        /// Not vanilla's Hull.IsAirlock: it is set for every room once any airlock-tagged item is somewhere else.
        /// </summary>
        internal static bool Settled(Hull hull) =>
            OutsideRescue.Livable(hull) && !hull.IsWetRoom && hull.WaterPercentage < 10f && !Escort.IsExit(hull);

        /// <summary>Inside, in a proper room (or inside long enough with none to be had, or the settle step switched off).</summary>
        private bool Done()
        {
            if (!AtHome())
            {
                insideSince = double.NaN;
                return false;
            }
            double now = Timing.TotalTime;
            if (double.IsNaN(insideSince)) { insideSince = now; }
            if (!Trail.Settings.Settle || Settled(character.CurrentHull) || now - insideSince > SettleLimit) { return true; }
            // Asked every frame: whether any proper room is left is looked at once a second.
            if (now >= nextRoomCheck)
            {
                nextRoomCheck = now + 1.0;
                noRoom = PickInside() == null;
            }
            return noRoom;
        }

        private double nextRoomCheck;
        private bool noRoom;

        /// <summary>Done: says where it ended up.</summary>
        public override bool CheckObjectiveState()
        {
            if (!Done()) { return false; }
            double inside = double.IsNaN(insideSince) ? 0.0 : Timing.TotalTime - insideSince;
            DebugConsole.NewMessage($"[CWP 回船] {character.Name} 回到{(WorldState.IsCrewSub(character.Submarine) ? "船" : "哨站")}內（{character.CurrentHull.DisplayName.Value}" +
                $"{(Settled(character.CurrentHull) ? "" : "，沒有可以待的房間，就停在這裡")}{(inside >= 1.0 ? $"，進來後再走了 {inside:0} 秒" : "")}）", Color.LightGreen);
            return true;
        }

        /// <summary>Into the way in from the water; once inside, on to the nearest proper room.</summary>
        public override void Act(float deltaTime)
        {
            if (goTo != null && !subObjectives.Contains(goTo)) { goTo = null; }
            // Came in through the way in it was heading for: that room isn't where it stays.
            if (goTo != null && AtHome() && target != null && !Settled(target)) { RemoveSubObjective(ref goTo); }
            if (goTo != null) { return; }
            target = AtHome() ? PickInside() : Pick();
            if (target == null)
            {
                if (!AtHome()) { Abandon = true; }
                return;
            }
            var hull = target;
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(hull, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 150f)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                    // Close to a small airlock's centre from outside isn't in.
                    requiredCondition = () => character.CurrentHull != null
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    bad.Add(hull);
                    RemoveSubObjective(ref goTo);
                });
        }

        /// <summary>The nearest room of home with a door to the sea (the way in), else the nearest room; no fire. A room of our station counts 30 m farther.</summary>
        private Hull Pick()
        {
            Hull best = null;
            float bestScore = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !HomeScope.IsHome(hull.Submarine) || bad.Contains(hull) || hull.FireSources.Count > 0) { continue; }
                float score = RoomScore(Vector2.Distance(hull.WorldPosition, character.WorldPosition), Escort.IsExit(hull), !WorldState.IsCrewSub(hull.Submarine));
                if (score < bestScore)
                {
                    best = hull;
                    bestScore = score;
                }
            }
            return best;
        }

        /// <summary>Inside: the nearest proper room of the place it is in (sub or station), else of home; null if none.</summary>
        private Hull PickInside()
        {
            Hull best = null;
            float bestScore = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !HomeScope.IsHome(hull.Submarine) || bad.Contains(hull) || !Settled(hull)) { continue; }
                float score = Vector2.Distance(hull.WorldPosition, character.WorldPosition) + (hull.Submarine != character.Submarine ? HomeScope.SamePlaceBonus : 0f);
                if (score < bestScore)
                {
                    best = hull;
                    bestScore = score;
                }
            }
            return best;
        }

        /// <summary>
        /// How far a room is to swim to (lower first; checked by cwp:selftest): a way in 20 m nearer than any other room, and
        /// one of our station's (joined to the sub) 30 m farther, so the sub is the one to come back to when both are as near.
        /// </summary>
        internal static float RoomScore(float distance, bool wayIn, bool station) =>
            distance + (wayIn ? 0f : 2000f) + (station ? HomeScope.SamePlaceBonus : 0f);

        /// <summary>Reselected after something else ran: the go-to starts over.</summary>
        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
