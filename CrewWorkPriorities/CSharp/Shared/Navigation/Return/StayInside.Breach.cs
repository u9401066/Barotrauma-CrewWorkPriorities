using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.0.2 (&lt;CombatFixes stayholes&gt;): a held welder doesn't swim out through the breach it welds. On 12-17 Liza
    /// Donovan was welding the lower-left breaches the enemy's coilguns had opened (a bolt reached her inside a second
    /// before) and was out in the water a second later, under the lower-left pulse laser. No path node was involved, so
    /// 2.22.0.1's outside-node veto couldn't stop it: in water, vanilla's RepairTool.CrewAIOperate steers the welder
    /// straight at the gap while it is farther than 3/4 of its reach and then sideways along the gap (decompiled
    /// DedicatedServer 1.15.40, RepairTool.CrewAIOperate), and a broken-through section has no body to stop it
    /// (Structure.SectionBodyDisabled). While held, a welder whose centre leaves the rectangle of the room the breach opens
    /// into is turned back towards that room's centre for this frame. A sloped wall's cut-off corner is inside the
    /// rectangle and isn't covered.
    /// </summary>
    internal static partial class StayInside
    {
        /// <summary>Welders turned back since the window opened (one journal line each).</summary>
        private static readonly HashSet<Character> turnedBack = new HashSet<Character>();

        /// <summary>Postfix of RepairTool.CrewAIOperate: a held welder at an outer breach, in water, outside its room → back in.</summary>
        public static void WeldPostfix(float deltaTime, Character character, AIObjectiveOperateItem objective)
        {
            if (held.Count == 0 || character == null || !held.Contains(character)) { return; }
            try
            {
                if (!Fixes.StayHoles.On || !character.InWater || objective?.OperateTarget is not Gap gap || gap.IsRoomToRoom) { return; }
                var hull = gap.linkedTo.OfType<Hull>().FirstOrDefault();
                if (hull == null || hull.Removed) { return; }
                var rect = hull.WorldRect;
                var p = character.WorldPosition;
                bool inside = p.X >= rect.X && p.X <= rect.X + rect.Width && p.Y <= rect.Y && p.Y >= rect.Y - rect.Height;
                if (inside && character.CurrentHull == hull) { return; }
                var steering = character.AIController?.SteeringManager;
                if (steering == null) { return; }
                Vector2 back = hull.WorldPosition - p;
                if (back.LengthSquared() < 1f) { return; }
                steering.Reset();
                steering.SteeringManual(deltaTime, Vector2.Normalize(back));
                if (turnedBack.Count < 64 && turnedBack.Add(character))
                {
                    Journal.Note(Tag, $"{character.Name} 在 {hull.DisplayName.Value} 補破口時游到牆外 → 先回房間裡（stayholes；{why}）", always: true);
                }
            }
            catch (Exception e) { ModLog.Error("StayInside.Weld", e); }
        }
    }
}
