using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Doors on that way: opened, cut open or waited at.</summary>
    internal static partial class Travel
    {
        private static readonly Dictionary<Character, double> chasing = new Dictionary<Character, double>();

        private const float ShutRange = 300f;

        /// <summary>A welded or jammed door about on the line to that point (the line itself may hit the frame).</summary>
        private static Door ShutBetween(Character bot, Vector2 beyond)
        {
            Vector2 here = bot.WorldPosition;
            float direct = Vector2.Distance(here, beyond);
            return Door.DoorList.FirstOrDefault(d => d.Item.Submarine == bot.Submarine && !d.IsOpen && !d.IsBroken && (d.IsStuck || d.IsJammed) &&
                Vector2.DistanceSquared(d.Item.WorldPosition, here) < ShutRange * ShutRange &&
                Vector2.Distance(here, d.Item.WorldPosition) + Vector2.Distance(d.Item.WorldPosition, beyond) < direct * 1.1f + 60f);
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
                Speech.Say(bot, Talk.Help, Topic.Escort, $"{door.Item.Name}打不開，{why}。能不能從你那邊打開，或回來帶路？", $"cwpdoorshut{door.Item.ID}", 60f);
            }
            s.LastProgress = now;
            s.Until = Math.Max(s.Until, now + TrailSpell);
            ai.SteeringManager.Reset();
            return true;
        }

        private static string LeaderName(Character bot) => Escort.Of(bot)?.Charge?.Name ?? "隊長";

        private static readonly Dictionary<Door, double> shutSaid = new Dictionary<Door, double>();

        /// <summary>
        /// A closed door between the bot and the point: goes to its button (or the door, if the buttons are on it) and
        /// opens it. False: no door there, or it can't be opened from here.
        /// </summary>
        private static bool OpenAhead(Character bot, Chase s, Vector2 beyond, float deltaTime, double now)
        {
            var body = Submarine.PickBody(bot.SimPosition, ConvertUnits.ToSimUnits(beyond - bot.Submarine.Position), collisionCategory: Physics.CollisionWall);
            var door = (body?.UserData as Item)?.GetComponent<Door>() ?? ShutBetween(bot, beyond);
            if (door == null || door.IsOpen || door.IsBroken) { return false; }
            if (door.IsStuck || door.IsJammed) { return CutAhead(bot, s, door, now); }
            var button = DoorControl.FindButton(door, bot, bot.CurrentHull);
            if (button == null) { return false; }
            if (bot.CanInteractWith(button, checkLinked: false))
            {
                bot.AIController.SteeringManager.Reset();
                if (now >= s.NextPress)
                {
                    s.NextPress = now + PressInterval;
                    s.LastProgress = now;
                    if (Doorways.Press(button, bot)) { doorsOpened++; }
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
    }
}
