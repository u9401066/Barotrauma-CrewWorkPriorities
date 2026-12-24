using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Closed behind the last one through; out of one's own hatch.</summary>
    internal static partial class Doorways
    {
        private const double LookInterval = 0.1;
        private const double NarrowInterval = 5.0;
        /// <summary>Through it this long ago: still its to close.</summary>
        private const double BehindTime = 8.0;
        private const double PressInterval = 1.0;
        private const int MaxPresses = 2;
        private const float PassAlong = 300f;

        private sealed class Passage
        {
            public Door Door;
            public double Until, NextPress;
            public int Presses;
        }

        // By the door's item and the bot.
        private static Dictionary<EntityPair, int> sides => Mine.sides;
        private static Dictionary<EntityPair, double> passed => Mine.passed;
        private static Dictionary<Character, Passage> behind => Mine.behind;
        private static Dictionary<Character, double> nextLook => Mine.nextLook;
        private static List<Door> narrow => Mine.narrow;
        private static ref double nextNarrow => ref Mine.nextNarrow;
        private static ref int closedBehind => ref Mine.closedBehind;

        /// <summary>HumanAIController.Update: did the bot just go through one, and is it time to close it? (2.22.2 M4: called by FireSafety.BotUpdatePostfix.)</summary>
        internal static void BotUpdatePostfix(HumanAIController __instance)
        {
            var bot = __instance.Character;
            if (!Settings.CloseBehind || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority || bot == null) { return; }
            double now = GameClock.Now;
            if (nextLook.TryGetValue(bot, out double next) && now < next) { return; }
            nextLook[bot] = now + LookInterval;
            try
            {
                if (!Config.IsManagedBot(bot) || bot.IsIncapacitated) { return; }
                if (now >= nextNarrow)
                {
                    nextNarrow = now + NarrowInterval;
                    narrow.Clear();
                    narrow.AddRange(Door.DoorList.Where(d => d?.Item != null && !d.Item.Removed && HomeScope.IsHome(d.Item.Submarine) && (IsWayOut(d) || IsInnerDoor(d))));
                }
                foreach (var door in narrow)
                {
                    var key = new EntityPair(door.Item, bot);
                    Vector2 d = bot.WorldPosition - door.Item.WorldPosition;
                    if (Math.Abs(door.IsHorizontal ? d.Y : d.X) > PassAlong || Math.Abs(door.IsHorizontal ? d.X : d.Y) > AcrossHalf)
                    {
                        sides.Remove(key);
                        continue;
                    }
                    int side = Side(door, bot);
                    if (sides.TryGetValue(key, out int before) && before != 0 && side != 0 && before != side && (door.IsOpen || door.IsBroken))
                    {
                        passed[key] = now;
                        behind[bot] = new Passage { Door = door, Until = now + BehindTime };
                    }
                    sides[key] = side;
                }
                if (behind.TryGetValue(bot, out var passage)) { CloseBehind(bot, passage, now); }
                FreeFromHatch(bot, now);
            }
            catch (Exception e) { ModLog.Error("Doorways.BotUpdate", e); }
        }

        /// <summary>The middle of the body this close to a closed hatch: the hatch is through it (just below one it's farther off).</summary>
        private const float CaughtHalf = 60f;
        private const float CaughtSpeed = 0.5f;
        private const double CaughtTime = 1.0;
        private const double CaughtForce = 5.0;
        private static Dictionary<Character, (Door Door, double Since, double Next)> caught => Mine.caught;

        /// <summary>The shut hatch the bot's body is in, on a ladder or in the water (null: none). 2.26.1: <see cref="SelfRescue"/> asks it too, before it blames another door.</summary>
        internal static Door HatchAround(Character bot)
        {
            if (!bot.IsClimbing && !bot.AnimController.InWater) { return null; }
            foreach (var d in narrow)
            {
                if (d?.Item == null || d.Item.Removed || !d.IsHorizontal || !d.IsClosed || d.IsBroken || d.IsStuck || d.IsJammed) { continue; }
                Vector2 off = bot.WorldPosition - d.Item.WorldPosition;
                if (Math.Abs(off.Y) < CaughtHalf && Math.Abs(off.X) < AcrossHalf) { return d; }
            }
            return null;
        }

        /// <summary>
        /// Held fast by a hatch that shut on it (a motion sensor shuts its hatch on whoever stands still in it). Vanilla
        /// only opens the next door on its path, not the one around its waist: that one's own button is pressed, and if
        /// none is in reach it's opened anyway after a while.
        /// </summary>
        private static void FreeFromHatch(Character bot, double now)
        {
            var hatch = HatchAround(bot);
            // A docking port's hatch holds nobody: whoever hangs under it is outside, and opening it lets the sea in (2.26.1).
            if (hatch != null && IsWayOut(hatch) && !DoorControl.HandWorked(hatch)) { hatch = null; }
            if (hatch == null || (bot.AnimController.Collider?.LinearVelocity.Length() ?? 0f) > CaughtSpeed)
            {
                caught.Remove(bot);
                return;
            }
            if (!caught.TryGetValue(bot, out var state) || state.Door != hatch)
            {
                caught[bot] = (hatch, now, now + CaughtTime);
                return;
            }
            // R20 instance: one bot's press at a hatch
            if (now < state.Next) { return; }
            caught[bot] = (hatch, state.Since, now + PressInterval);
            var button = Buttons(hatch).Where(b => !b.Removed && CanPress(bot, b)).OrderBy(b => Vector2.DistanceSquared(b.WorldPosition, bot.WorldPosition)).FirstOrDefault();
            if (button != null && !bot.LockHands) { DoorGate.Press(button, bot, DoorWriter.Reflex); }
            // A hatch to the sea from the water only for one on its way in: the room behind it may be dry.
            else if (now - state.Since >= CaughtForce && (!IsWayOut(hatch) || bot.CurrentHull != null || ComingHome(bot))) { DoorGate.Set(hatch, true, DoorWriter.Reflex, "夾在艙口"); }
            else { return; }
            wedged++;
            Log.Line($"[CWP 艙門] {bot.Name} 被 {Label(hatch)} 夾住 → {(button != null ? $"按 {button.Name}#{button.ID} 打開" : "碰不到按鈕，直接打開")}脫身", Color.Orange);
        }

        /// <summary>It is heading for a room of home, or for something or somebody in one.</summary>
        private static bool ComingHome(Character bot)
        {
            var target = ((bot.AIController as HumanAIController)?.ObjectiveManager.GetActiveObjective() as AIObjectiveGoTo)?.Target;
            var room = target as Hull ?? (target as Item)?.CurrentHull ?? (target as Character)?.CurrentHull;
            return room != null && HomeScope.IsHome(room.Submarine);
        }

        private static void CloseBehind(Character bot, Passage passage, double now)
        {
            var door = passage.Door;
            if (now > passage.Until || door.Item.Removed || door.IsClosed || door.IsBroken || door.IsJammed || door.IsStuck || passage.Presses >= MaxPresses)
            {
                behind.Remove(bot);
                return;
            }
            if (now < passage.NextPress || bot.LockHands || !ShouldCloseBehind(door, bot) || InDoorway(door, bot) || HoldOpen(door, bot, onPurpose: true) != null) { return; }
            var button = door.HasIntegratedButtons ? (bot.CanInteractWith(door.Item) ? door.Item : null)
                : Buttons(door).Where(b => !b.Removed && CanPress(bot, b)).OrderBy(b => Vector2.DistanceSquared(b.WorldPosition, bot.WorldPosition)).FirstOrDefault();
            if (button == null) { return; }
            passage.NextPress = now + PressInterval;
            passage.Presses++;
            DoorGate.Press(button, bot, DoorWriter.Traversal);
            if (!door.IsClosed && door.IsOpen) { return; }
            behind.Remove(bot);
            closedBehind++;
            Log.Line($"[CWP 艙門] {bot.Name} {(bot.CurrentHull == null ? "出去" : "進來")}後隨手關上 {Label(door)}", Color.LightGreen);
        }

        /// <summary>
        /// Not on a docked sub, at an outpost or docked at our own station (people walk in and out). A door to the sea: nobody who'd be shut out,
        /// whoever is right outside is let in first.
        /// </summary>
        private static bool ShouldCloseBehind(Door door, Character bot)
        {
            bool wayOut = IsWayOut(door);
            if ((door.BotsShouldKeepOpen && !wayOut) || IsDocked(door) || (WorldState.Docked && (WorldState.AtOutpost || WorldState.AtHome))) { return false; }
            if (!wayOut) { return true; }
            bool opens = OpensFromOutside(door);
            if (bot.CurrentHull == null && !opens) { return false; }
            foreach (var c in Character.CharacterList)
            {
                if (c == bot || !Counts(c) || c.CurrentHull != null || c.Submarine != null) { continue; }
                // Back inside: the others out there open it themselves, unless they are at the door already (or can't).
                if (!opens || (bot.CurrentHull != null && Vector2.DistanceSquared(c.WorldPosition, door.Item.WorldPosition) < PlayerComing * PlayerComing && Heading(door, c))) { return false; }
            }
            return true;
        }

        /// <summary>On its way to the door (a bot by its path, anyone by the way they move).</summary>
        private static bool Heading(Door door, Character c)
        {
            if (c.IsBot && OnPath(door, c)) { return true; }
            Vector2 toDoor = door.Item.WorldPosition - c.WorldPosition;
            Vector2 velocity = c.AnimController?.Collider?.LinearVelocity ?? Vector2.Zero;
            return velocity.Length() > 0.5f && Vector2.Dot(velocity, toDoor) > 0.5f * velocity.Length() * toDoor.Length();
        }

        /// <summary>
        /// A flooded airlock or hatch chamber shut off from the rest of the sub: going in to its outer door lets the
        /// water through.
        /// </summary>
        private static bool SealedFlooded(Hull room) =>
            room != null && Escort.BySea(room) && room.WaterPercentage > 40f &&
            room.ConnectedGaps.Where(g => g.IsRoomToRoom).All(g => g.ConnectedDoor is Door d ? d.IsClosed && !d.IsBroken : g.Open < 0.1f);
    }
}
