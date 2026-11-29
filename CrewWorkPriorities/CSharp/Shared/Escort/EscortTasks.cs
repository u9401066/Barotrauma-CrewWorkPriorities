using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Fetches a specific item (a weapon out of a locked cabinet) and puts it into a crewmate's inventory.</summary>
    internal sealed class AIObjectiveHandOver : AIObjective
    {
        private const float HandRange = 130f;

        public override Identifier Identifier { get; set; } = "cwp hand over".ToIdentifier();
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;

        public readonly Item Item;
        public readonly Character Recipient;
        public bool Done { get; private set; }
        private readonly float priority;
        private AIObjectiveGetItem get;
        private AIObjectiveEscortReach reach;

        public AIObjectiveHandOver(Character character, AIObjectiveManager objectiveManager, Item item, Character recipient, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Item = item;
            Recipient = recipient;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            if (!Done && (Item == null || Item.Removed || Recipient == null || Recipient.Removed || Recipient.IsDead))
            {
                Done = true;
                Abandon = true;
            }
            Priority = Done ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => Done && !Abandon;

        public override void Act(float deltaTime)
        {
            if (Done) { return; }
            if (Item.GetRootInventoryOwner() == Recipient)
            {
                Finish(true);
                return;
            }
            if (Item.GetRootInventoryOwner() != character)
            {
                RemoveSubObjective(ref reach);
                TryAddSubObjective(ref get,
                    () => new AIObjectiveGetItem(character, Item, objectiveManager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref get),
                    onAbandon: () => Finish(false));
                return;
            }
            RemoveSubObjective(ref get);
            TryAddSubObjective(ref reach,
                () => new AIObjectiveEscortReach(character, objectiveManager, Recipient,
                    () => Vector2.DistanceSquared(character.WorldPosition, Recipient.WorldPosition) < HandRange * HandRange && character.CanSeeTarget(Recipient),
                    () => Recipient.Inventory != null &&
                        (Recipient.Inventory.TryPutItem(Item, character, CharacterInventory.AnySlot) || Recipient.Inventory.TryPutItem(Item, character, Item.AllowedSlots)),
                    45f, HandRange * 0.6f),
                onCompleted: () => Finish(true),
                onAbandon: () => Finish(false));
        }

        private void Finish(bool success)
        {
            if (Done) { return; }
            Done = true;
            if (success) { IsCompleted = true; }
            else { Abandon = true; }
        }

        public override void Reset()
        {
            base.Reset();
            get = null;
            reach = null;
        }
    }

    /// <summary>
    /// Goes to a character or an item (inside or out in the water) and does something once there: pick it up, hand over
    /// a tank. Vanilla's get-item gives up as soon as the bot is outside the sub, so the escort's errands use this.
    /// </summary>
    internal sealed class AIObjectiveEscortReach : AIObjective
    {
        private const int MaxGoToFailures = 3;
        private const double RetryDelay = 1.0;

        public override Identifier Identifier { get; set; } = "cwp escort reach".ToIdentifier();
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => true;

        public readonly ISpatialEntity Target;
        /// <summary>Along the level's waypoints instead of straight (rock in the way).</summary>
        public bool PathOutside;
        private readonly Func<bool> reached;
        private readonly Func<bool> act;
        private readonly float timeout;
        private readonly float closeEnough;
        private AIObjectiveGoTo goTo;
        private float elapsed;
        private int failures;
        private double nextGoTo;
        private bool finished;

        public AIObjectiveEscortReach(Character character, AIObjectiveManager objectiveManager, ISpatialEntity target, Func<bool> reached, Func<bool> act,
            float timeout, float closeEnough = 0f)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Target = target;
            this.reached = reached;
            this.act = act;
            this.timeout = timeout;
            this.closeEnough = closeEnough;
        }

        public override float GetPriority()
        {
            Priority = finished ? 0f : AIObjectiveManager.LowestOrderPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            elapsed += deltaTime;
            if (elapsed > timeout || Target == null || (Target is Entity entity && entity.Removed))
            {
                Finish(false);
                return;
            }
            if (reached())
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                Finish(act());
                return;
            }
            if (Timing.TotalTime < nextGoTo) { return; }
            // Out in open water a straight swim beats the level's waypoint graph; into a wreck it needs the path.
            bool open = character.CurrentHull == null && AIObjectiveGoTo.GetTargetHull(Target) == null;
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(Target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: closeEnough)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                    UsePathingOutside = !open || PathOutside
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    nextGoTo = Timing.TotalTime + RetryDelay;
                    if (++failures >= MaxGoToFailures) { Finish(false); }
                });
        }

        private void Finish(bool success)
        {
            if (finished) { return; }
            finished = true;
            if (success) { IsCompleted = true; }
            else { Abandon = true; }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }

    /// <summary>
    /// Gets out of the sub the bot is in (ours, a wreck, a ruin) into the open water: walks to a way out (the one it is
    /// told to prefer, else the nearest to where it is heading), opens the door or hatch (the door itself or a switch
    /// next to it) and swims out through it. Vanilla only finds this way when the goal is within 5 m of the hull;
    /// farther out it plans a path it never finds and stands there ("沒法到那兒！"). An exit it can't use (no path in
    /// 90 s, not out 30 s after arriving, no access to the door) is dropped for the next. Completes once outside.
    /// </summary>
    internal sealed class AIObjectiveLeaveSub : AIObjective
    {
        private const double WalkLimit = 90.0;
        private const double OutLimit = 30.0;

        public override Identifier Identifier { get; set; } = "cwp leave sub".ToIdentifier();
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;
        public override bool ConcurrentObjectives => true;

        private const double LogInterval = 15.0;
        private static readonly Dictionary<Character, (string Text, double At)> lastLog = new Dictionary<Character, (string, double)>();

        internal static void ResetLog() => lastLog.Clear();

        private readonly Func<Vector2> toward;
        private readonly Func<Hull> preferred;
        private readonly string purpose;
        private readonly HashSet<Hull> bad = new HashSet<Hull>();
        private Hull exitHull;
        private Gap exitGap;
        private double started;
        private double arrived = double.NaN;
        private float pressTimer;
        private AIObjectiveGoTo goTo;
        private bool finished;

        public Hull Exit => exitHull;

        public AIObjectiveLeaveSub(Character character, AIObjectiveManager objectiveManager, Func<Vector2> toward, Func<Hull> preferred, string purpose)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.toward = toward;
            this.preferred = preferred;
            this.purpose = purpose;
        }

        public override float GetPriority()
        {
            Priority = finished ? 0f : AIObjectiveManager.LowestOrderPriority;
            return Priority;
        }

        public override bool CheckObjectiveState()
        {
            if (!finished && character.CurrentHull == null) { Finish(true); }
            return finished && !Abandon;
        }

        /// <summary>
        /// The sea door, hatch or opening of a way out (a broken door is an open one). Out of a wreck or a ruin a hole in
        /// the wall big enough to swim through counts too.
        /// </summary>
        internal static Gap SeaGap(Hull hull, bool holes = false) =>
            hull.ConnectedGaps.FirstOrDefault(g => !g.IsRoomToRoom && g.ConnectedDoor != null) ??
            hull.ConnectedGaps.FirstOrDefault(g => !g.IsRoomToRoom && g.ConnectedDoor == null && (holes || g.ConnectedWall == null) && g.Open > 0.5f && g.Size >= 50f);

        private static Vector2 Outward(Gap gap, Hull hull) =>
            gap.IsHorizontal ? new Vector2(Math.Sign(gap.WorldPosition.X - hull.WorldPosition.X), 0f) : new Vector2(0f, Math.Sign(gap.WorldPosition.Y - hull.WorldPosition.Y));

        /// <summary>The way out on the far side of the sub (or behind rock) is worth this much of a detour less.</summary>
        private const float BlockedExit = 4000f;

        /// <summary>From just outside the way out straight to the goal: neither the sub nor rock in between.</summary>
        private static bool ClearFrom(Gap gap, Hull hull, Vector2 goal)
        {
            Vector2 start = gap.WorldPosition + Outward(gap, hull) * 250f;
            return Submarine.CheckVisibility(ConvertUnits.ToSimUnits(start), ConvertUnits.ToSimUnits(goal), ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;
        }

        /// <summary>The preferred way out, else the one nearest to the goal (and not too far from the bot), with a clear way to it.</summary>
        private bool PickExit()
        {
            exitHull = null;
            exitGap = null;
            var sub = character.Submarine;
            if (sub == null) { return false; }
            var ai = HumanAIController;
            var prefer = preferred?.Invoke();
            Vector2 goal = toward();
            float bestScore = float.MaxValue;
            // Our sub: its real ways out. A wreck or a ruin: any way to the water, holes in the hull included.
            bool ours = WorldState.IsCrewSub(sub);
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || hull.Submarine == null || bad.Contains(hull)) { continue; }
                if (ours ? !Escort.IsExit(hull) || !WorldState.IsCrewSub(hull.Submarine) : hull.Submarine != sub) { continue; }
                if (ai != null && ai.UnreachableHulls.Contains(hull)) { continue; }
                var gap = SeaGap(hull, holes: !ours);
                if (gap == null) { continue; }
                float score = hull == prefer ? 0f : Vector2.Distance(gap.WorldPosition, goal) + Vector2.Distance(gap.WorldPosition, character.WorldPosition) * 0.5f +
                    (ours && !ClearFrom(gap, hull, goal) ? BlockedExit : 0f);
                if (score >= bestScore) { continue; }
                bestScore = score;
                exitHull = hull;
                exitGap = gap;
            }
            return exitHull != null;
        }

        private void Drop(string why)
        {
            Escort.Log(character, why, Color.Orange);
            if (exitHull != null) { bad.Add(exitHull); }
            RemoveSubObjective(ref goTo);
            exitHull = null;
            exitGap = null;
        }

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            if (character.CurrentHull == null)
            {
                Finish(true);
                return;
            }
            double now = Timing.TotalTime;
            if (exitHull == null || exitHull.Removed || exitGap == null)
            {
                if (!PickExit())
                {
                    Escort.Log(character, $"{Storage.HullName(character.CurrentHull)} 這艘船找不到能出去的出口", Color.Orange);
                    Finish(false);
                    return;
                }
                started = now;
                arrived = double.NaN;
                // Bobbing in and out of a hatch it starts over each time: said once.
                string text = $"{purpose} → 從 {Storage.HullName(exitHull)}（{Escort.ExitKind(exitHull)}）出去{(exitHull == preferred?.Invoke() ? "，走同一個出口" : "")}";
                if (!lastLog.TryGetValue(character, out var last) || last.Text != text || now - last.At > LogInterval) { Escort.Log(character, text); }
                lastLog[character] = (text, now);
            }
            bool hasArrived = !double.IsNaN(arrived);
            if (hasArrived ? now - arrived > OutLimit : now - started > WalkLimit)
            {
                Drop(hasArrived ? $"在 {Storage.HullName(exitHull)} {OutLimit:0} 秒還出不去 → 換一個出口" : $"{WalkLimit:0} 秒還走不到 {Storage.HullName(exitHull)} → 換一個出口");
                return;
            }
            var gap = exitGap;
            bool atGap = Vector2.DistanceSquared(character.WorldPosition, gap.WorldPosition) < 160f * 160f;
            if (character.CurrentHull != exitHull && !atGap)
            {
                var hull = exitHull;
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(hull, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 60f)
                    {
                        AllowGoingOutside = true,
                        SpeakIfFails = false,
                        DebugLogWhenFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Drop($"走不到 {Storage.HullName(hull)} → 換一個出口"));
                return;
            }
            // In the exit room: open the way and swim out through it.
            if (!hasArrived) { arrived = now; }
            var door = gap.ConnectedDoor;
            if (door != null && !door.IsOpen && !door.IsBroken)
            {
                var button = door.HasIntegratedButtons ? (door.HasAccess(character) ? door.Item : null) : DoorControl.FindButton(door, character, exitHull);
                if (button == null)
                {
                    Drop($"{Storage.HullName(exitHull)} 的 {door.Item.Name} 打不開（沒權限或沒有開關）→ 換一個出口");
                    return;
                }
                if (!character.CanInteractWith(button, checkLinked: false))
                {
                    var target = button;
                    TryAddSubObjective(ref goTo,
                        () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 40f)
                        {
                            SpeakIfFails = false,
                            DebugLogWhenFails = false
                        },
                        onCompleted: () => RemoveSubObjective(ref goTo),
                        onAbandon: () => RemoveSubObjective(ref goTo));
                    return;
                }
                RemoveSubObjective(ref goTo);
                if ((pressTimer -= deltaTime) <= 0f)
                {
                    pressTimer = 1.5f;
                    Doorways.Press(button, character);
                }
                return;
            }
            RemoveSubObjective(ref goTo);
            Vector2 outside = gap.WorldPosition + Outward(gap, exitHull) * 250f;
            if (!HumanAIController.SteerThroughGap(gap, outside, deltaTime, -1f, false))
            {
                Vector2 direction = outside - character.WorldPosition;
                if (direction.LengthSquared() > 1f) { SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(direction)); }
            }
        }

        private void Finish(bool success)
        {
            if (finished) { return; }
            finished = true;
            RemoveSubObjective(ref goTo);
            if (success) { IsCompleted = true; }
            else { Abandon = true; }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }

    /// <summary>
    /// Cuts a mineral off the level wall with a plasma cutter (like a player: hold the beam on it until it comes loose),
    /// never with a crewmate in the beam. The loose mineral is then picked up by the escort's next errand.
    /// </summary>
    internal sealed class AIObjectiveEscortMine : AIObjective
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
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => true;

        public readonly Item Mineral;
        private readonly RepairTool tool;
        private readonly LevelResource resource;
        private AIObjectiveGoTo goTo;
        private float elapsed;
        private float sinceProgress;
        private float sinceFree;
        private Vector2 aimOffset;
        private float lastTimer = -1f;
        private bool finished;

        public AIObjectiveEscortMine(Character character, AIObjectiveManager objectiveManager, Item mineral, RepairTool tool)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Mineral = mineral;
            this.tool = tool;
            resource = mineral?.GetComponent<LevelResource>();
        }

        public override float GetPriority()
        {
            Priority = finished ? 0f : AIObjectiveManager.LowestOrderPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            if (Mineral == null || Mineral.Removed || resource == null || !resource.Attached)
            {
                Finish(true, null);
                return;
            }
            if ((elapsed += deltaTime) > TimeLimit)
            {
                Finish(false, "超時");
                return;
            }
            var item = tool?.Item;
            if (item == null || !SelfRescue.IsReadyCutter(item) || item.GetRootInventoryOwner() != character)
            {
                Finish(false, "切割器不能用了（沒氧氣瓶或不在身上）");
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
            Vector2 start = character.SimPosition + ConvertUnits.ToSimUnits(from - character.WorldPosition);
            Vector2 end = character.SimPosition + ConvertUnits.ToSimUnits(front - character.WorldPosition);
            return Submarine.CheckVisibility(start, end, ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;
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

        private void Finish(bool success, string reason)
        {
            if (finished) { return; }
            finished = true;
            if (success) { IsCompleted = true; }
            else
            {
                Abandon = true;
                Escort.Log(character, $"沒採到 {Mineral?.Name}：{reason}", Color.Orange);
            }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
