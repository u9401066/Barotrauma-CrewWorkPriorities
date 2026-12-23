using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Airlocks worked by their circuit, used together.</summary>
    internal static partial class Travel
    {
        private const double AirlockWait = 25.0;
        private const float AirlockClear = 400f;

        private sealed class Lock
        {
            public double Since;
            public double NextPress;
            public double Retry;
            public bool Logged;
        }

        private static Dictionary<Hull, Lock> locks => Mine.locks;

        /// <summary>
        /// An airlock worked by its circuit: a room with a door to the sea that has a button and one inside that has none
        /// (it opens by itself once the outer one is shut, and shuts when that one opens).
        /// </summary>
        internal static bool Linked(Hull room, Character bot, out Door outer, out bool innerShut)
        {
            outer = null;
            innerShut = false;
            bool inner = false;
            foreach (var gap in room.ConnectedGaps)
            {
                var door = gap.ConnectedDoor;
                if (door == null || door.IsBroken) { continue; }
                if (!gap.IsRoomToRoom)
                {
                    // Two doors to the sea: the one that is open or has a button, not the hatch of a docking port beside it.
                    if (!door.Impassable && (outer == null || AIObjectiveLeaveSub.SeaDoorRank(door, bot) < AIObjectiveLeaveSub.SeaDoorRank(outer, bot))) { outer = door; }
                }
                else if (!door.HasIntegratedButtons && DoorControl.FindButton(door, bot, room) == null)
                {
                    inner = true;
                    innerShut |= !door.IsOpen;
                }
            }
            return outer != null && inner;
        }

        /// <summary>The shut inner door of such an airlock (no button on either side).</summary>
        internal static Door InnerDoor(Hull room, Character bot) =>
            room.ConnectedGaps.Where(g => g.IsRoomToRoom).Select(g => g.ConnectedDoor)
                .FirstOrDefault(d => d != null && !d.IsBroken && !d.IsOpen && !d.HasIntegratedButtons && DoorControl.FindButton(d, bot, room) == null);

        private const double TogetherWait = 40.0;
        private static Dictionary<Hull, double> gathering => Mine.gathering;

        /// <summary>
        /// On the way out through such an airlock: the outer door only once the others from in there are in it too (or
        /// after a while). Whoever opens it alone shuts the rest in.
        /// </summary>
        internal static bool WaitForOthers(Character bot, Hull room)
        {
            // Nobody waits for anybody with a body in tow: they may have seconds left.
            if (bot.SelectedCharacter?.IsIncapacitated == true) { return false; }
            if (!WorldState.IsSite(room.Submarine) || !Linked(room, bot, out var outer, out _) || outer.IsOpen) { return false; }
            double now = GameClock.Now;
            if (!Character.CharacterList.Any(c => c != bot && Config.IsManagedBot(c) && !c.IsDead && !c.IsIncapacitated && c.Submarine == room.Submarine && c.CurrentHull != null && c.CurrentHull != room &&
                AIObjectiveLeaveSub.IsHeadingOut(c)))
            {
                gathering.Remove(room);
                return false;
            }
            if (!gathering.TryGetValue(room, out double since) || now - since > TogetherWait * 2)
            {
                gathering[room] = now;
                Escort.Log(bot, $"{Storage.HullName(room)}是連動的氣閘（外面的門一開，裡面的就關）→ 等其他人到齊再開", Color.LightBlue);
                return true;
            }
            return now - since < TogetherWait;
        }

        /// <summary>
        /// Out through such an airlock with someone still inside: the outer door has to be shut again for them. What to
        /// press (from out here), or null.
        /// </summary>
        internal static Item ShutBehind(Character bot, Hull room, out Door outer)
        {
            outer = null;
            if (room == null || !WorldState.IsSite(room.Submarine) || !Linked(room, bot, out outer, out _) || !outer.IsOpen) { return null; }
            if (!Character.CharacterList.Any(c => c != bot && !c.IsDead && c.IsHuman && Sides.IsCrew(c) && c.Submarine == room.Submarine && c.CurrentHull != null)) { return null; }
            var door = outer;
            return outer.Item.GetConnectedComponents<Controller>(recursive: true, connectionFilter: c => c.Name is "toggle" or "set_state")
                .Where(b => b.HasAccess(bot) && b.Item.IsInteractable(bot) && Hull.FindHull(b.Item.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.DistanceSquared(b.Item.WorldPosition, door.Item.WorldPosition) < 500f * 500f)
                .OrderBy(b => Vector2.DistanceSquared(b.Item.WorldPosition, bot.WorldPosition)).FirstOrDefault()?.Item;
        }

        /// <summary>
        /// Following someone through an airlock that works by its circuit: the inner door has no button and only opens
        /// once the outer one is shut. With no way on from here, such a door shut and the one to the sea open: presses the
        /// outer one shut (not on anyone still in it or on the way in), then waits for the inner one. False: not that.
        /// </summary>
        private static bool CycleAirlock(AIObjectiveGoTo goTo, Character bot, Character lead, float deltaTime)
        {
            var room = bot.CurrentHull;
            if (room == null || lead.CurrentHull == room) { return false; }
            double now = GameClock.Now;
            locks.TryGetValue(room, out var state);
            if (state != null && now < state.Retry) { return false; }
            if (!Linked(room, bot, out var outer, out bool innerShut)) { return false; }
            bool waiting = innerShut;
            if (!waiting)
            {
                locks.Remove(room);
                return false;
            }
            if (state == null)
            {
                if (locks.Count > 32) { locks.Clear(); }
                locks[room] = state = new Lock { Since = now };
            }
            if (!outer.IsOpen)
            {
                // Shut: the circuit does the rest (pumps it out first).
                if (now - state.Since > AirlockWait)
                {
                    state.Retry = now + AirlockWait;
                    state.Since = now + AirlockWait;
                    state.Logged = false;
                    return false;
                }
                bot.AIController.SteeringManager.Reset();
                return true;
            }
            state.Since = now;
            // The others first, and nobody in the doorway.
            if (Character.CharacterList.Any(c => c != bot && !c.Removed && !c.IsDead && Sides.IsCrew(c) && c.CurrentHull != room && c.CurrentHull == null &&
                Vector2.DistanceSquared(c.WorldPosition, outer.Item.WorldPosition) < AirlockClear * AirlockClear)) { return false; }
            var button = DoorControl.FindButton(outer, bot, room);
            if (button == null) { return false; }
            if (!state.Logged)
            {
                state.Logged = true;
                Escort.Log(bot, $"{Storage.HullName(room)}是連動的氣閘（裡面的門沒有按鈕）→ 關上 {outer.Item.Name}，等裡面的門打開", Color.LightBlue);
            }
            if (bot.CanInteractWith(button, checkLinked: false))
            {
                bot.AIController.SteeringManager.Reset();
                // Not while the door is still moving from a press of ours, this way or from outside (2.20.5: the wreck's
                // linked doors went four times in three seconds with the bot halfway through).
                if (now >= state.NextPress && !RecentlyPressed(outer, now))
                {
                    state.NextPress = now + PressInterval;
                    if (DoorGate.Press(button, bot, DoorWriter.Traversal))
                    {
                        doorsOpened++;
                        NotePress(outer, now);
                    }
                }
                return true;
            }
            Vector2 to = button.WorldPosition - bot.WorldPosition;
            if (!bot.AnimController.InWater) { to.Y = 0f; }
            if (to.LengthSquared() < 1f) { return false; }
            bot.AIController.SteeringManager.Reset();
            bot.AIController.SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to));
            return true;
        }
    }
}
