using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Doors on that way: opened (from inside, or from the water into a site), cut open or waited at.</summary>
    internal static partial class Travel
    {
        private static readonly Dictionary<Character, double> chasing = new Dictionary<Character, double>();

        private const float ShutRange = 300f;
        /// <summary>A door just pressed (by anyone of ours, any way round) isn't pressed again this soon: it is still moving.</summary>
        private const double DoorSettle = 3.0;
        /// <summary>Somebody this close to a door that would move (or its airlock's other door) is in the doorway.</summary>
        private const float Doorway = 120f;

        /// <summary>Working one door this long without it opening: left alone for <see cref="DoorRest"/>.</summary>
        private const double DoorTry = 12.0;
        private const double DoorRest = 30.0;

        private static readonly Dictionary<Door, double> pressedAt = new Dictionary<Door, double>();
        private static readonly Dictionary<(Door, string), double> doorSaid = new Dictionary<(Door, string), double>();
        private static readonly Dictionary<Door, double> doorSkip = new Dictionary<Door, double>();

        /// <summary>The physics frame of a sub (or the water): where a ray against that sub's walls and doors has to run.</summary>
        private static Vector2 ToFrame(Vector2 world, Submarine sub) => ConvertUnits.ToSimUnits(sub == null ? world : world - sub.Position);

        /// <summary>
        /// A closed door of <paramref name="frame"/> on the line between the two points: the door the line hits, else one
        /// about on it near the start (the line itself may hit the frame). <paramref name="stuckOnly"/>: only a welded or
        /// jammed one for the second kind. Checked on every closed sea door of every site by cwp:selftest.
        /// </summary>
        internal static Door DoorOnLine(Vector2 from, Vector2 to, Submarine frame, bool stuckOnly)
        {
            var body = Submarine.PickBody(ToFrame(from, frame), ToFrame(to, frame), collisionCategory: Physics.CollisionWall);
            if ((body?.UserData as Item)?.GetComponent<Door>() is Door hit) { return hit; }
            float direct = Vector2.Distance(from, to);
            return Door.DoorList.FirstOrDefault(d => d.Item.Submarine == frame && !d.IsOpen && !d.IsBroken && (!stuckOnly || d.IsStuck || d.IsJammed) &&
                Vector2.DistanceSquared(d.Item.WorldPosition, from) < ShutRange * ShutRange &&
                Vector2.Distance(from, d.Item.WorldPosition) + Vector2.Distance(d.Item.WorldPosition, to) < direct * 1.1f + 60f);
        }

        /// <summary>
        /// Cut open by whoever has a cutter, unless a drier room would flood; the others wait. Nobody can: says why and
        /// waits there for the leader to open it or come back (vanilla's way out and round got the team stuck outside).
        /// </summary>
        private static bool CutAhead(Character bot, Chase s, Door door, double now)
        {
            if (bot.AIController is not HumanAIController ai) { return false; }
            bool cutting = SelfRescue.CutThrough(bot, ai, door, out string why);
            if (!cutting && !SelfRescue.OtherCutter(bot, door) && (!shutSaid.TryGetValue(door, out double said) || now - said > 60.0))
            {
                shutSaid[door] = now;
                Escort.Log(bot, $"{SelfRescue.Name(door)} 焊死或卡死了，{why} → 在門邊等 {Travel.LeaderName(bot)}", Color.Orange);
                Speech.Say(bot, Talk.Help, Topic.Escort, $"{LeaderName(bot)}，{door.Item.Name}打不開，{why}。能不能從你那邊打開，或回來帶路？", $"cwpdoorshut{door.Item.ID}", 60f);
            }
            s.LastProgress = now;
            s.Until = Math.Max(s.Until, now + TrailSpell);
            ai.SteeringManager.Reset();
            return true;
        }

        internal static string LeaderName(Character bot) => Escort.Of(bot)?.Charge?.Name ?? "隊長";

        private static readonly Dictionary<Door, double> shutSaid = new Dictionary<Door, double>();

        /// <summary>
        /// What opens the door from the water: the door itself if its buttons are on it, else a button of its circuit that
        /// is out in the water (not in a room), near the door. Null: none (a door only opened from inside). Checked on every
        /// closed sea door of every site by cwp:selftest.
        /// </summary>
        internal static Item OutsideButton(Door door, Character bot)
        {
            if (door?.Item == null || bot == null) { return null; }
            if (door.HasIntegratedButtons) { return door.HasAccess(bot) && door.Item.IsInteractable(bot) ? door.Item : null; }
            var skip = new List<Item>();
            for (int i = 0; i < 8; i++)
            {
                var button = DoorControl.FindButton(door, bot, null, skip);
                if (button == null) { return null; }
                if (Hull.FindHull(button.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.DistanceSquared(button.WorldPosition, door.Item.WorldPosition) < 500f * 500f) { return button; }
                skip.Add(button);
            }
            return null;
        }

        /// <summary>Pressed (or toggled) a moment ago by one of ours: leave it until it has finished moving.</summary>
        private static bool RecentlyPressed(Door door, double now) => door != null && pressedAt.TryGetValue(door, out double at) && now - at < DoorSettle;

        private static void NotePress(Door door, double now)
        {
            if (door == null) { return; }
            if (pressedAt.Count > 64) { pressedAt.Clear(); }
            pressedAt[door] = now;
        }

        /// <summary>
        /// Nobody in its doorway, nor in the doorway of another open door of the room behind it: in an airlock worked by its
        /// circuit opening the outer door shuts the inner one (on whoever stands in it).
        /// </summary>
        private static bool DoorwayClear(Door door, Character bot)
        {
            var doors = new List<Door> { door };
            if (door.LinkedGap != null)
            {
                foreach (var room in door.LinkedGap.linkedTo.OfType<Hull>())
                {
                    doors.AddRange(room.ConnectedGaps.Select(g => g.ConnectedDoor).Where(d => d != null && d != door && d.IsOpen));
                }
            }
            return !Character.CharacterList.Any(c => c != bot && !c.Removed && !c.IsDead &&
                doors.Any(d => Vector2.DistanceSquared(c.WorldPosition, d.Item.WorldPosition) < Doorway * Doorway));
        }

        /// <summary>
        /// A closed door between the bot and the point: goes to its button (or the door, if the buttons are on it) and
        /// opens it. Also from the water into a site (<paramref name="frame"/>: the site, the door's sub): only a door of a
        /// site (never home's, they have their own rules), only by a button out in the water, never while someone is in
        /// its doorway, and not again while it is still moving. False: no door there, or it can't be opened from here.
        /// </summary>
        private static bool OpenAhead(Character bot, Chase s, Vector2 beyond, float deltaTime, double now, Submarine frame = null)
        {
            bool outside = bot.CurrentHull == null;
            frame ??= bot.Submarine;
            if (frame == null) { return false; }
            var door = DoorOnLine(bot.WorldPosition, beyond, frame, stuckOnly: !outside);
            if (door == null || door.IsOpen || door.IsBroken) { return false; }
            if (outside && !Stranded.Abroad(door.Item.Submarine)) { return false; }
            if (doorSkip.TryGetValue(door, out double skipUntil) && now < skipUntil) { return false; }
            if (door.IsStuck || door.IsJammed)
            {
                if (!outside) { return CutAhead(bot, s, door, now); }
                Said(bot, door, "shut", now, $"{door.Item.Submarine.Info?.Name} 的 {door.Item.Name} 焊死或卡死了，從外面打不開 → 等 {LeaderName(bot)} 從裡面開，或回來帶路", Color.Orange);
                return false;
            }
            var button = outside ? OutsideButton(door, bot) : DoorControl.FindButton(door, bot, bot.CurrentHull);
            if (button == null)
            {
                if (outside) { Said(bot, door, "nobutton", now, $"{door.Item.Submarine.Info?.Name} 的 {door.Item.Name} 外面沒有開關，從外面打不開 → 等 {LeaderName(bot)} 開門或回來帶路", Color.Orange); }
                return false;
            }
            // At this door for a while and it is still shut (the button out of reach, someone always in the doorway): the
            // route and vanilla get their turn again for half a minute instead of the bot hanging at it.
            if (s.DoorWorked != door || now - s.DoorSeen > 2.0)
            {
                s.DoorWorked = door;
                s.DoorSince = now;
            }
            s.DoorSeen = now;
            if (now - s.DoorSince > DoorTry)
            {
                if (doorSkip.Count > 64) { doorSkip.Clear(); }
                doorSkip[door] = now + DoorRest;
                s.DoorWorked = null;
                Said(bot, door, "giveup", now, $"{door.Item.Name} 試了 {DoorTry:0} 秒還是關著（按不到開關或門口一直有人）→ 先不管這扇門 {DoorRest:0} 秒", Color.Orange);
                return false;
            }
            if (bot.CanInteractWith(button, checkLinked: false))
            {
                bot.AIController.SteeringManager.Reset();
                if (now >= s.NextPress && !RecentlyPressed(door, now) && (!outside || DoorwayClear(door, bot)))
                {
                    s.NextPress = now + PressInterval;
                    s.LastProgress = now;
                    if (DoorGate.Press(button, bot, DoorWriter.Traversal))
                    {
                        doorsOpened++;
                        NotePress(door, now);
                        if (outside)
                        {
                            outsideOpened++;
                            Said(bot, door, "opened", now, $"從外面開 {door.Item.Submarine.Info?.Name} 的門（{door.Item.Name}）跟進去", Color.LightBlue);
                        }
                    }
                }
                return true;
            }
            Vector2 to = button.WorldPosition - bot.WorldPosition;
            if (!bot.AnimController.InWater)
            {
                if (Math.Abs(to.Y) > WalkRise * 2f) { return false; }
                to.Y = 0f;
            }
            if (to.LengthSquared() < 1f) { return false; }
            bot.AIController.SteeringManager.Reset();
            bot.AIController.SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to));
            return true;
        }

        /// <summary>A line about one door, at most once a minute per door and kind of news.</summary>
        private static void Said(Character bot, Door door, string kind, double now, string text, Color color)
        {
            if (doorSaid.TryGetValue((door, kind), out double at) && now - at < 60.0) { return; }
            if (doorSaid.Count > 64) { doorSaid.Clear(); }
            doorSaid[(door, kind)] = now;
            Escort.Log(bot, text, color);
        }
    }
}
