using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Cuts a mineral off the level wall with a plasma cutter (like a player: hold the beam on it until it comes loose),
    /// never with a crewmate in the beam. The loose mineral is then picked up by the escort's next errand.
    /// </summary>
    internal sealed class AIObjectiveEscortMine : AIObjectiveGather
    {
        private const float TimeLimit = 40f;
        /// <summary>No progress this long with the beam on: give up rather than burn the tank.</summary>
        private const float StallTime = 6f;
        /// <summary>In reach but the beam held back this long (rock in between, still turning, a crewmate in the way).</summary>
        private const float BlockedTime = 15f;
        /// <summary>How fast the aim is corrected by what the beam misses by (per second), and at most by how much.</summary>
        private const float AimGain = 3f;
        private const float MaxAim = 120f;
        private const float FriendlyClearance = 70f;

        public override Identifier Identifier { get; set; } = "cwp escort mine".ToIdentifier();

        private readonly RepairTool tool;
        private AIObjectiveGoTo goTo;
        private float elapsed;
        private float sinceProgress;
        private float sinceFree;
        private Vector2 aimOffset;
        private float lastTimer = -1f;

        public AIObjectiveEscortMine(Character character, AIObjectiveManager objectiveManager, Item mineral, RepairTool tool)
            : base(character, objectiveManager, mineral)
        {
            this.tool = tool;
        }

        public override void Act(float deltaTime)
        {
            if (finished || Off()) { return; }
            if ((elapsed += deltaTime) > TimeLimit)
            {
                Finish(false, "超時");
                return;
            }
            var item = tool?.Item;
            if (item == null || !Cutters.Is(item) || item.GetRootInventoryOwner() != character)
            {
                Finish(false, "切割器不在身上或壞了");
                return;
            }
            if (!Cutters.Ready(item))
            {
                if (Cutters.Reload(character, item) is string done)
                {
                    Escort.Log(character, done);
                    return;
                }
                Finish(false, Cutters.NotReady(item));
                return;
            }
            Vector2 target = Mineral.WorldPosition;
            Vector2 toTarget = target - character.AnimController.AimSourceWorldPos;
            float dist = toTarget.Length();
            float reach = tool.CalculateReach(character);
            if (dist > reach * 2f)
            {
                // On the way the cutter stays put away: hands free for the scooter (vanilla swapped the two every frame).
                bool open = character.CurrentHull == null;
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(Mineral, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: reach * 0.7f)
                    {
                        AllowGoingOutside = true,
                        SpeakIfFails = false,
                        DebugLogWhenFails = false,
                        UsePathingOutside = !open
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Finish(false, "游不過去"));
                return;
            }
            RemoveSubObjective(ref goTo);
            if (!character.HeldItems.Contains(item))
            {
                if (!(HumanAIController?.TakeItem(item, character.Inventory, equip: true, wear: false, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: true) ?? false) ||
                    !character.HeldItems.Contains(item))
                {
                    Finish(false, $"沒辦法拿出 {item.Name}");
                    return;
                }
            }
            SteeringManager.Reset();
            // Rock between the barrel and the mineral: closer first, no beam into the wall.
            // The beam starts at the end of the barrel (beside the grip, an arm's length out), not at the shoulder: room
            // ahead of it, or the barrel is past the mineral and burns into the rock behind it.
            bool clear = Clear(target);
            Vector2 barrel = item.WorldPosition + tool.TransformedBarrelPos;
            float ahead = dist - Vector2.Distance(character.AnimController.AimSourceWorldPos, barrel);
            if (dist > 1f && (dist > reach * 0.8f || ahead > tool.Range * 0.7f || !clear)) { SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(toTarget)); }
            else if (dist > 1f && ahead < 15f) { SteeringManager.SteeringManual(deltaTime, -Vector2.Normalize(toTarget)); }
            if (dist > reach) { return; }
            // Aimed right at a small mineral it passes beside it (the barrel's offset, the swaying arm), and went on
            // burning beside it: by how much it misses is measured, and aimed that much the other way.
            Vector2 forward = item.body == null ? Vector2.Normalize(toTarget) : new Vector2(MathF.Cos(item.body.TransformedRotation), MathF.Sin(item.body.TransformedRotation));
            Vector2 toMineral = target - barrel;
            float along = Vector2.Dot(toMineral, forward);
            Vector2 miss = toMineral - forward * along;
            aimOffset += miss * Math.Min(1f, AimGain * deltaTime);
            if (aimOffset.LengthSquared() > MaxAim * MaxAim) { aimOffset = Vector2.Normalize(aimOffset) * MaxAim; }
            Aim(target + aimOffset);
            bool hits = along > 0f && along < tool.Range && miss.Length() < HitRadius();
            string held = !clear ? "中間有岩壁" : !hits ? "還沒對準" : FriendlyInBeam(barrel, forward, tool.Range) ? "隊友在射線上" : null;
            if (held == null)
            {
                character.SetInput(InputType.Shoot, hit: false, held: true);
                tool.Use(deltaTime, character);
            }
            float timer = resource.DeattachTimer;
            if (timer > lastTimer + 0.001f)
            {
                Ours |= held == null && lastTimer >= 0f;
                sinceProgress = 0f;
                sinceFree = 0f;
            }
            else if (held != null)
            {
                // The beam was off: no reason to call the mineral uncuttable.
                if ((sinceFree += deltaTime) > BlockedTime)
                {
                    Finish(false, $"{held}，{BlockedTime:0} 秒都沒辦法切（距離 {dist:0}，槍口前 {along:0}/{tool.Range:0}，光束偏 {miss.Length():0}/{HitRadius():0}）");
                    return;
                }
            }
            else if ((sinceProgress += deltaTime) > StallTime)
            {
                Finish(false, $"切不動（光束開著 {StallTime:0} 秒沒有進展，槍口前 {along:0}/{tool.Range:0}，光束偏 {miss.Length():0}/{HitRadius():0}，打到 {BeamHits(barrel, forward)}，進度 {timer:0.0}/{resource.DeattachDuration:0.0}）");
                return;
            }
            lastTimer = timer;
        }

        /// <summary>Nothing solid between the aim point and just in front of the mineral (it sits against the rock).</summary>
        private bool Clear(Vector2 target)
        {
            Vector2 from = character.AnimController.AimSourceWorldPos;
            Vector2 back = from - target;
            if (back.LengthSquared() < 1f) { return true; }
            Vector2 front = target + Vector2.Normalize(back) * 40f;
            return Submarine.CheckVisibility(ConvertUnits.ToSimUnits(from), ConvertUnits.ToSimUnits(front), ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;
        }

        private void Aim(Vector2 target)
        {
            character.CursorPosition = target;
            if (character.Submarine != null) { character.CursorPosition -= character.Submarine.Position; }
            if (character.AnimController.InWater && character.AnimController.GetLimb(LimbType.Torso) is Limb torso)
            {
                Vector2 local = (ConvertUnits.ToSimUnits(character.CursorPosition) - torso.SimPosition) * character.AnimController.Dir;
                character.AnimController.Collider.SmoothRotate(MathUtils.VectorToAngle(local), 5f);
            }
            if (tool.Item.RequireAimToUse) { character.SetInput(InputType.Aim, hit: false, held: true); }
        }

        /// <summary>A crewmate anywhere along the beam (the cutter burns people too).</summary>
        private bool FriendlyInBeam(Vector2 from, Vector2 direction, float length)
        {
            if (direction.LengthSquared() < 0.0001f) { return false; }
            Vector2 to = from + Vector2.Normalize(direction) * (length + 50f);
            foreach (var other in Character.CharacterList)
            {
                if (other == character || other.Removed || other.IsDead || !HumanAIController.IsFriendly(character, other)) { continue; }
                if (DistanceToSegment(other.WorldPosition, from, to) < FriendlyClearance) { return true; }
            }
            return false;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float length = ab.LengthSquared();
            float t = length < 0.0001f ? 0f : MathHelper.Clamp(Vector2.Dot(p - a, ab) / length, 0f, 1f);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>The beam this close to the mineral's middle hits it (half the size of its body).</summary>
        private float HitRadius()
        {
            var body = Mineral.body ?? Mineral.GetComponent<Holdable>()?.Body;
            return body == null ? 15f : MathHelper.Clamp(ConvertUnits.ToDisplayUnits(body.GetMaxExtent()) * 0.8f, 10f, 40f);
        }

        /// <summary>What the beam runs into first (for the log).</summary>
        private string BeamHits(Vector2 from, Vector2 forward)
        {
            var hit = Submarine.PickBody(ConvertUnits.ToSimUnits(from), ConvertUnits.ToSimUnits(from + forward * tool.Range), ignoreSensors: false,
                customPredicate: f => !(f.Body?.UserData is Limb limb && limb.character == character) && f.Body?.UserData is not Gap);
            return hit?.UserData switch
            {
                null => "什麼都沒有",
                Item i => i == Mineral ? "這個礦" : i.Name,
                Limb l => l.character.Name,
                Character c => c.Name,
                Submarine => "船殼",
                var other => other.GetType().Name
            };
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
