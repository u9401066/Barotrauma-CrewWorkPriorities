using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Equips the cutter, aims and cuts like vanilla's leak fixing does, then (wall) swims in through the hole.</summary>
    internal sealed class AIObjectiveBreach : AIObjective
    {
        private const float StallTime = 10f;
        private const float DoorTime = 45f;
        private const float WallTime = 90f;
        private const float EnterTime = 15f;
        private const float FriendlyClearance = 60f;
        private const float BlockedTime = 12f;
        private const float AimGain = 3f;
        private const float MaxAim = 120f;

        public override Identifier Identifier { get; set; } = "cwp breach".ToIdentifier();
        public override bool ForceRun => true;
        public override bool ConcurrentObjectives => true;
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;

        public readonly Door Door;
        public readonly Structure Wall;
        /// <summary>Cutting the door open for a crewmate stuck on the other side (see <see cref="BuddyAid"/>).</summary>
        public Character Helping;
        public float HelpPriority;
        /// <summary>Started out of air (or stuck again and again) outside: may flood a dry room.</summary>
        public bool Urgent;
        private readonly int[] sections;
        private readonly Hull entry;
        private readonly RepairTool tool;
        private readonly double started = Timing.TotalTime;
        /// <summary>The player order at the start; a new one ends self-rescue (which outranks orders).</summary>
        private readonly AIObjective startOrder;
        private AIObjectiveGetItem getTool;
        private AIObjectiveGoTo goTo;
        private float elapsed;
        private float sinceProgress;
        private float sinceFree;
        private Vector2 aimOffset;
        private float enterTimer;
        private float lastValue = float.NaN;
        private bool entering;
        private bool finished;

        public AIObjectiveBreach(Character character, AIObjectiveManager objectiveManager, RepairTool tool, Door door)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.tool = tool;
            Door = door;
            startOrder = objectiveManager.CurrentOrder;
        }

        public AIObjectiveBreach(Character character, AIObjectiveManager objectiveManager, RepairTool tool, Structure wall, int[] sections, Hull entry)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.tool = tool;
            Wall = wall;
            this.sections = sections;
            this.entry = entry;
            startOrder = objectiveManager.CurrentOrder;
        }

        private string TargetName => Door != null ? SelfRescue.Name(Door) : $"{entry.DisplayName.Value} 的船殼";

        /// <summary>Act-time limit; preempted for long, the wall clock ends it at twice that.</summary>
        private float Limit => (Door != null ? DoorTime : WallTime) + EnterTime;

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (finished && !Abandon)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || (Helping == null ? !SelfRescue.Settings.Enabled : !BuddyAid.Settings.Enabled || Helping.IsDead || Helping.Removed))
            {
                Priority = 0f;
                Abandon = true;
            }
            else if (Timing.TotalTime - started > Limit * 2f)
            {
                Fail("超時（一直被更急的事打斷）");
                Priority = 0f;
            }
            else if (Helping == null && objectiveManager.CurrentOrder is AIObjective order && order != startOrder)
            {
                Stop("收到新的玩家指令");
                Priority = 0f;
            }
            else if (Helping != null && Door != null &&
                Vector2.DistanceSquared(Helping.WorldPosition, Door.Item.WorldPosition) > BuddyAid.StuckRange * BuddyAid.StuckRange)
            {
                Stop($"{Helping.Name} 已經離開門口，不用切了");
                Priority = 0f;
            }
            else if (Door != null && !SelfRescue.SafeToOpen(Door, Urgent || SelfRescue.OutOfAir(Helping ?? character)))
            {
                Stop("水位變了，切開會讓水灌進較乾的艙房");
                Priority = 0f;
            }
            else
            {
                Priority = Abandon ? 0f : Helping != null ? HelpPriority : SelfRescue.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            elapsed += deltaTime;
            if (Door != null)
            {
                if (Door.Item.Removed || Door.IsBroken || Door.CanBeTraversed)
                {
                    Succeed(Door.IsBroken ? $"切開了 {TargetName}" : $"{TargetName} 已經開了");
                    return;
                }
            }
            else if (character.CurrentHull != null)
            {
                Succeed($"從 {TargetName} 的破口進到船內（記得補洞）");
                return;
            }
            else if (Wall.Removed)
            {
                Fail("船殼不見了");
                return;
            }
            if (elapsed > (Door != null ? DoorTime : WallTime) + (entering ? EnterTime : 0f))
            {
                Fail("超時");
                return;
            }
            var item = tool.Item;
            if (!SelfRescue.IsReadyCutter(item))
            {
                Fail($"{item.Name} 壞了或氧氣罐用完");
                return;
            }
            if (!character.HeldItems.Contains(item))
            {
                if (character.CurrentHull == null && item.GetRootInventoryOwner() != character)
                {
                    Fail($"{item.Name} 不在身上");
                    return;
                }
                RemoveSubObjective(ref goTo);
                TryAddSubObjective(ref getTool,
                    () => new AIObjectiveGetItem(character, item, objectiveManager, equip: true) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref getTool),
                    onAbandon: () => Fail($"拿不到 {item.Name}"));
                return;
            }
            RemoveSubObjective(ref getTool);
            if (Wall != null && sections.All(Wall.SectionBodyDisabled)) { entering = true; }
            if (entering)
            {
                Enter(deltaTime);
                return;
            }
            int section = Wall == null ? -1 : sections.First(i => !Wall.SectionBodyDisabled(i));
            Vector2 target = Door != null ? Door.Item.WorldPosition : Wall.SectionPosition(section, world: true);
            Vector2 toTarget = target - character.AnimController.AimSourceWorldPos;
            float dist = toTarget.Length();
            float reach = tool.CalculateReach(character);
            // Back to the door first (the cutter may have been fetched from elsewhere).
            if (Door != null && character.CurrentHull != null && dist > reach * 2f)
            {
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(Door.Item, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: reach * 0.7f)
                    {
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail($"走不回 {TargetName}"));
                return;
            }
            RemoveSubObjective(ref goTo);
            SteeringManager.Reset();
            if (SteeringManager is IndoorsSteeringManager indoors) { indoors.ResetPath(); }
            if (dist > 1f && dist > reach * 0.8f)
            {
                Vector2 velocity = Vector2.Normalize(toTarget);
                if (character.IsClimbing) { velocity.X = 0f; }
                else if (!character.InWater) { velocity.Y = 0f; }
                SteeringManager.SteeringManual(deltaTime, velocity);
            }
            else if (dist > 1f && dist < reach * 0.25f && !character.IsClimbing)
            {
                SteeringManager.SteeringManual(deltaTime, -Vector2.Normalize(toTarget));
            }
            if (dist > reach && !character.IsClimbing) { return; }
            // Like the mining cutter: by how much the beam misses is measured, and aimed that much the other way.
            Vector2 muzzle = item.WorldPosition + tool.TransformedBarrelPos;
            Vector2 forward = item.body == null ? Vector2.Normalize(toTarget) : new Vector2(MathF.Cos(item.body.TransformedRotation), MathF.Sin(item.body.TransformedRotation));
            Vector2 toBeam = target - muzzle;
            aimOffset += (toBeam - forward * Vector2.Dot(toBeam, forward)) * Math.Min(1f, AimGain * deltaTime);
            if (aimOffset.LengthSquared() > MaxAim * MaxAim) { aimOffset = Vector2.Normalize(aimOffset) * MaxAim; }
            Aim(target + aimOffset);
            // Only with the beam on the target itself. It used to start anywhere within 45 degrees of it, and a plasma
            // cutter damages hull walls: next to a hatch overhead it could cut the hull open instead.
            string held = !BeamOnTarget(muzzle, forward, out string hits) ? $"光束會打到{hits}" : FriendlyInLine(item.WorldPosition, target) ? "隊友在射線上" : null;
            if (held == null)
            {
                sinceFree = 0f;
                character.SetInput(InputType.Shoot, hit: false, held: true);
                tool.Use(deltaTime, character);
            }
            else if ((sinceFree += deltaTime) > BlockedTime)
            {
                Fail($"{held}，{BlockedTime:0} 秒都沒辦法切");
                return;
            }
            // Door: condition and weld both drop while cutting; wall: section damage rises.
            float value = Door != null ? Door.Item.Condition + Door.Stuck : -Wall.SectionDamage(section);
            if (!float.IsNaN(lastValue) && value < lastValue - 0.01f) { sinceProgress = 0f; }
            // Not lined up: no reason to call it uncuttable.
            else if (held == null && (sinceProgress += deltaTime) > StallTime)
            {
                Fail($"切不動（{StallTime:0} 秒沒有進展）");
                return;
            }
            lastValue = value;
        }

        /// <summary>
        /// The first solid thing the beam meets is what is to be cut: on its line and at both edges of its spread (vanilla
        /// sways it by skill). With a wall between hand and muzzle vanilla starts the beam at that wall.
        /// </summary>
        private bool BeamOnTarget(Vector2 muzzle, Vector2 forward, out string hits)
        {
            hits = "別的東西";
            var sub = Door != null ? Door.Item.Submarine : Wall.Submarine;
            if (sub == null) { return false; }
            // Walls and doors are in their own sub's frame, from outside as well.
            Body Pick(Vector2 a, Vector2 b) => Submarine.PickBody(ConvertUnits.ToSimUnits(a - sub.Position), ConvertUnits.ToSimUnits(b - sub.Position), collisionCategory: Physics.CollisionWall);
            if (Pick(character.AnimController.AimSourceWorldPos, muzzle) is Body wall && !IsTarget(wall))
            {
                hits = $"槍口前的{Solid(wall)}";
                return false;
            }
            float spread = MathHelper.ToRadians(MathHelper.Lerp(tool.UnskilledSpread, tool.Spread, tool.DegreeOfSuccess(character))) / 2f;
            foreach (float side in new[] { 0f, -spread, spread })
            {
                var direction = new Vector2(forward.X * MathF.Cos(side) - forward.Y * MathF.Sin(side), forward.X * MathF.Sin(side) + forward.Y * MathF.Cos(side));
                var hit = Pick(muzzle, muzzle + direction * tool.Range);
                if (hit != null && !IsTarget(hit))
                {
                    hits = Solid(hit);
                    return false;
                }
                // Straight ahead it has to reach it; beside it nothing is fine.
                if (side == 0f && hit == null)
                {
                    hits = "空的地方（沒對準）";
                    return false;
                }
            }
            return true;
        }

        private bool IsTarget(Body body) => Door != null ? body.UserData == Door.Item : body.UserData == Wall;

        private static string Solid(Body body) => body.UserData switch
        {
            Structure s => $"牆 {s.Prefab.Identifier}#{s.ID}",
            Item i => i.Name,
            Submarine => "船殼",
            null => "別的東西",
            var other => other.GetType().Name
        };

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

        /// <summary>Line up with the hole from outside, then swim straight through it.</summary>
        private void Enter(float deltaTime)
        {
            enterTimer += deltaTime;
            if (enterTimer > EnterTime)
            {
                Fail("切開了但游不進去");
                return;
            }
            Vector2 hole = Vector2.Zero;
            foreach (int i in sections) { hole += Wall.SectionPosition(i, world: true); }
            hole /= sections.Length;
            Vector2 pos = character.WorldPosition;
            Vector2 inward = Wall.IsHorizontal ? new Vector2(0f, Math.Sign(entry.WorldPosition.Y - hole.Y)) : new Vector2(Math.Sign(entry.WorldPosition.X - hole.X), 0f);
            float offset = Wall.IsHorizontal ? Math.Abs(pos.X - hole.X) : Math.Abs(pos.Y - hole.Y);
            Vector2 goal = offset > 40f ? hole - inward * 60f : hole + inward * 150f;
            SteeringManager.Reset();
            Vector2 diff = goal - pos;
            if (diff.LengthSquared() > 1f) { SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(diff)); }
        }

        private bool FriendlyInLine(Vector2 from, Vector2 to)
        {
            Vector2 dir = to - from;
            if (dir.LengthSquared() > 0.0001f) { dir.Normalize(); }
            foreach (var other in Character.CharacterList)
            {
                if (other == character || other.Removed || other.IsDead || !HumanAIController.IsFriendly(character, other)) { continue; }
                // Behind the door or wall: the beam stops at the target (often the very crewmate being helped).
                if (Vector2.Dot(other.WorldPosition - to, dir) > -10f) { continue; }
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

        private void Succeed(string text)
        {
            if (finished) { return; }
            finished = true;
            IsCompleted = true;
            if (Helping != null) { BuddyAid.BreachDone(character, Helping, true, text); return; }
            SelfRescue.Finished(character, this, true, text);
        }

        private void Fail(string reason)
        {
            if (finished) { return; }
            finished = true;
            Abandon = true;
            if (Helping != null) { BuddyAid.BreachDone(character, Helping, false, $"{TargetName}：{reason}"); return; }
            SelfRescue.Finished(character, this, false, $"{TargetName}：{reason}");
        }

        /// <summary>Called off (not a failure): no cooldown, no call for help.</summary>
        private void Stop(string reason)
        {
            if (finished) { return; }
            finished = true;
            Abandon = true;
            DebugConsole.NewMessage($"[CWP 自救] {character.Name}：不切 {TargetName} 了（{reason}）", Color.LightBlue);
        }

        public override void Reset()
        {
            base.Reset();
            getTool = null;
            goTo = null;
        }
    }
}
