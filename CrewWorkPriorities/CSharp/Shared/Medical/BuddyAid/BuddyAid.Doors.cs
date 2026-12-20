using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A bot radioing that a door won't open: someone on the other side opens it, or cuts it open.</summary>
    internal static partial class BuddyAid
    {
        private const double RequestLife = 120.0;
        /// <summary>A stuck crewmate this far from the door has found another way.</summary>
        internal const float StuckRange = 600f;
        private static readonly Dictionary<Character, Job> doorJobs = new Dictionary<Character, Job>();
        private static readonly Dictionary<Character, (Door Door, double Time)> requests = new Dictionary<Character, (Door, double)>();
        private static readonly Dictionary<Character, double> doorCooldown = new Dictionary<Character, double>();

        /// <summary>Stuck outside the air runs out; stuck inside is an inconvenience.</summary>
        private static float DoorPriority(Character stuck) => stuck.CurrentHull == null ? Priority : Config.TopPriority - 0.5f;

        public static void RequestDoor(Character stuck, Door door)
        {
            if (!Settings.Enabled || !Settings.Doors || doorJobs.ContainsKey(stuck)) { return; }
            requests[stuck] = (door, Timing.TotalTime);
        }

        internal static void BreachDone(Character helper, Character stuck, bool success, string text)
        {
            if (success) { SelfRescue.Unblock(stuck); }
            else { doorCooldown[stuck] = Timing.TotalTime + FailCooldown; }
            Log.Line($"[CWP 互助] {helper.Name} 幫 {stuck.Name}：{text}", success ? Color.LightGreen : Color.Orange);
        }

        /// <summary>The room on the other side of the door from the stuck crewmate (outside: the room behind it).</summary>
        private static Hull FarSide(Door door, Character stuck)
        {
            var hulls = door.LinkedGap?.linkedTo.OfType<Hull>().ToList();
            if (hulls == null || hulls.Count == 0) { return null; }
            var side = hulls.Count == 1 ? hulls[0] : hulls
                .Where(h => h != stuck.CurrentHull)
                .OrderByDescending(h => Vector2.DistanceSquared(h.WorldPosition, stuck.WorldPosition))
                .FirstOrDefault();
            return side == stuck.CurrentHull ? null : side;
        }
    }
}
