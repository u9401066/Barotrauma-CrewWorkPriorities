// 2.23.0 K3 (SPEC-2.23.0 §3): one vent nest burned out. Vanilla's own beam does it (Ref R233): with the aim and fire
// inputs held, Character.Control uses the tool, RepairTool.Repair casts its ray against walls, doors and items, and hands the
// vent's component the tool and the time (IRepairToolDamageable). While a nest is in it the vent has a body of the wall
// category, so the ray meets it; what stands before it (a wall, a shut door, a person) takes the flame instead.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fetches the flame tool (and fuel), walks into the vent's room, waits for the covering crewmate, gets into the flame's
    /// reach with a clear line, and holds the flame on the vent until the nest is gone; then the tool goes back. Nobody and
    /// nothing explosive is ever in the line: the trigger is let go while something is.
    /// </summary>
    internal sealed class AIObjectiveBurnNest : AIObjectiveHouseTool
    {
        /// <summary>Vanilla's name for the objective type.</summary>
        public override Identifier Identifier { get; set; } = "cwp burn nest".ToIdentifier();
        /// <summary>The nest grows while it waits.</summary>
        public override bool ForceRun => true;
        /// <summary>How long the burner waits in the room for its cover (s).</summary>
        private const float CoverWait = 20f;
        /// <summary>Flame without the nest shrinking for this long: it doesn't reach (s).</summary>
        private const float StallTime = 8f;
        /// <summary>Held up this long by something in the line, or walking without getting into reach: given up (s).</summary>
        private const float BlockedTime = 25f;

        private readonly Nests.Nest nest;
        private readonly RepairTool flame;
        private float waited, blocked, stalled;
        private float lowest = float.MaxValue;

        /// <summary>Seconds of flame so far.</summary>
        public float Flame { get; private set; }

        /// <summary>The burning of <paramref name="nest"/> with <paramref name="tool"/>.</summary>
        public AIObjectiveBurnNest(Character character, AIObjectiveManager objectiveManager, Nests.Nest nest, Item tool)
            : base(character, objectiveManager, nest.Hull, tool, null)
        {
            this.nest = nest;
            flame = Nests.Burns(tool);
        }

        /// <summary>The tool has fuel (never an oxygen source).</summary>
        protected override bool Loaded() => flame != null && Nests.Fuelled(flame);

        /// <summary>The nearest fuel unit the crew may take.</summary>
        protected override Item NextLoad() => flame == null ? null : Nests.FuelFor(flame, character);

        /// <summary>The nest is gone, burned by this bot or by somebody else meanwhile.</summary>
        protected override bool Needless() => VentFacts.Read(nest.Vent) is VentState state && !state.Infested;

        /// <summary>One frame in the room: the nest is there (else <see cref="Needless"/>): cover, reach, a clear line, flame.</summary>
        protected override void Work(float deltaTime)
        {
            SteeringManager.Reset();
            if (VentFacts.Read(nest.Vent) is not VentState state)
            {
                Fail("通風口不在了");
                return;
            }
            if (!Nests.Covered(nest, character) && !AloneOk(deltaTime)) { return; }
            Vector2 vent = nest.Vent.WorldPosition, shoulder = character.AnimController.AimSourceWorldPos;
            Aim(vent);
            float reach = flame.CalculateReach(character), distance = Vector2.Distance(vent, shoulder);
            if (distance > reach * 0.8f || !Sees(vent, nest.Vent))
            {
                bool nearer = StepToward(vent, deltaTime);
                if (nearer && (blocked += deltaTime) < BlockedTime) { return; }
                if (distance > reach * 0.95f || !Sees(vent, nest.Vent))
                {
                    Fail($"{Tool.Name} 夠不到通風口（還差 {(distance - reach) / 100f:0.0} 公尺，或中間有東西）");
                    return;
                }
            }
            else if (distance < reach * 0.25f) { SteeringManager.SteeringManual(deltaTime, new Vector2(character.WorldPosition.X < vent.X ? -1f : 1f, 0f)); }
            Vector2 barrel = Tool.WorldPosition + flame.TransformedBarrelPos;
            // The whole length of the flame: it goes on behind the vent.
            Vector2 way = Vector2.DistanceSquared(barrel, vent) > 1f ? Vector2.Normalize(vent - barrel) : Vector2.UnitX * character.AnimController.Dir;
            if (Nests.InTheWay(character, barrel, barrel + way * flame.Range) is string who)
            {
                if ((blocked += deltaTime) > BlockedTime) { Fail($"{who} 一直在火焰的路上"); }
                return;
            }
            if (!Aimed(barrel, vent)) { return; }
            blocked = 0f;
            Trigger();
            Flame += deltaTime;
            if (state.Progress < lowest - 0.01f)
            {
                lowest = state.Progress;
                stalled = 0f;
            }
            else if ((stalled += deltaTime) > StallTime) { Fail($"火焰開著 {StallTime:0} 秒，蟲巢沒變小（{state.Progress:P0}）"); }
        }

        /// <summary>
        /// Nobody covers yet: it waits up to <see cref="CoverWait"/> s, then goes on alone only with a tool that starts no fires
        /// and no pest in the room (true: go on).
        /// </summary>
        private bool AloneOk(float deltaTime)
        {
            if ((waited += deltaTime) < CoverWait) { return false; }
            if (flame.FireProbability <= 0f && !Nests.PestsIn(Room)) { return true; }
            if (waited > CoverWait * 2f) { Fail(flame.FireProbability > 0f ? "沒有人掩護，這把工具會起火" : "沒有人掩護，房間裡有害蟲"); }
            return false;
        }

        /// <summary>The barrel points at the vent (or stands on it).</summary>
        private bool Aimed(Vector2 barrel, Vector2 vent)
        {
            var to = vent - barrel;
            if (to.LengthSquared() < 40f * 40f || Tool.body == null) { return true; }
            var forward = new Vector2(MathF.Cos(Tool.body.TransformedRotation), MathF.Sin(Tool.body.TransformedRotation));
            return Vector2.Dot(forward, Vector2.Normalize(to)) > 0.9f;
        }
    }
}
