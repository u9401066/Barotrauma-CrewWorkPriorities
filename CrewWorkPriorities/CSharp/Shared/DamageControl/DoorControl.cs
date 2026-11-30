using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Damage control: shuts open doors between a flooding room and a drier one, the way a player would, so the water
    /// stays where the leak is. Vanilla bots only close doors behind themselves while walking a path.
    /// Doors are never welded shut: a stuck door also blocks the crew's own repair and rescue paths.
    /// </summary>
    internal static class DoorControl
    {
        /// <summary>The wet side must be at least this flooded...</summary>
        private const float WetLevel = 20f;
        /// <summary>...and this much wetter than the other side.</summary>
        private const float MinDifference = 15f;
        /// <summary>Above this the "dry" side is lost anyway.</summary>
        private const float DryLimit = 70f;
        /// <summary>Water only rises through a hatch once the room below is (nearly) full.</summary>
        private const float FullRoom = 90f;
        private const float MaxDistance = 2500f;
        /// <summary>Never shut a door on a player standing in it.</summary>
        private const float DoorwayRange = 150f;
        /// <summary>Buttons farther than this from the door (bridge panels etc.) are not used.</summary>
        private const float ButtonRange = 300f;
        /// <summary>Someone opened a door we shut: they had a reason, leave it for a while.</summary>
        private const double ReopenCooldown = 45.0;
        private const double FailCooldown = 60.0;

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveCloseDoor Objective;
        }

        private static readonly Dictionary<Door, Job> jobs = new Dictionary<Door, Job>();
        private static readonly Dictionary<Door, double> cooldown = new Dictionary<Door, double>();
        private static readonly HashSet<Door> shut = new HashSet<Door>();

        /// <summary>Above the bot's first task (a few seconds' work that saves a room), below rescuing the downed and orders.</summary>
        public static float Priority => Math.Min(Config.TopPriority + 0.25f, AIObjectiveManager.LowestOrderPriority - 0.2f);

        public static void Reset()
        {
            jobs.Clear();
            cooldown.Clear();
            shut.Clear();
        }

        /// <summary>Called once per second from <see cref="DamageControl.Refresh"/>.</summary>
        public static void Update()
        {
            if (!Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            foreach (var pair in jobs.ToList())
            {
                var door = pair.Key;
                var job = pair.Value;
                if (door.Item.Removed) { jobs.Remove(door); continue; }
                if (door.IsClosed)
                {
                    jobs.Remove(door);
                    shut.Add(door);
                    continue;
                }
                // IsBot: the player may take control of the bot (its AI stops, the job would block the door forever).
                bool alive = !job.Objective.Abandon && job.Bot.IsBot && WorldState.IsAvailable(job.Bot) &&
                    job.Bot.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Contains(job.Objective);
                if (alive) { continue; }
                job.Objective.Abandon = true;
                jobs.Remove(door);
                cooldown[door] = now + FailCooldown;
            }
            foreach (var door in shut.ToList())
            {
                if (door.Item.Removed) { shut.Remove(door); }
                else if (door.IsOpen)
                {
                    shut.Remove(door);
                    cooldown[door] = now + ReopenCooldown;
                }
            }
            if (!Config.Enabled || !DamageControl.Active) { return; }

            foreach (var door in Door.DoorList)
            {
                if (jobs.ContainsKey(door) || (cooldown.TryGetValue(door, out double until) && now < until)) { continue; }
                if (!NeedsClosing(door, out var wet, out var dry) || PlayerInDoorway(door)) { continue; }
                var bot = PickBot(door, wet);
                if (bot?.AIController is not HumanAIController ai) { continue; }
                var objective = new AIObjectiveCloseDoor(bot, door, dry, ai.ObjectiveManager);
                ai.ObjectiveManager.AddObjective(objective);
                jobs[door] = new Job { Bot = bot, Objective = objective };
                DebugConsole.NewMessage($"[CWP] 關門隔艙：{Name(wet)}（水 {Awareness.Water(wet):0}%）| {Name(dry)}（水 {Awareness.Water(dry):0}%）→ {bot.Name}", Color.LightBlue);
                Speech.Say(bot, Talk.Report, Topic.Damage, $"{Name(wet)}在淹水，我去把門關上隔水。", "cwpdoor", 30f, fresh: true);
            }
        }

        /// <summary>An open, working room-to-room door with a flooding room on one side and a drier one on the other.</summary>
        public static bool NeedsClosing(Door door, out Hull wet, out Hull dry)
        {
            wet = dry = null;
            if (door?.Item == null || door.Item.Removed || !WorldState.IsCrewSub(door.Item.Submarine)) { return false; }
            if (!door.IsOpen || door.IsBroken || door.IsJammed || door.IsStuck || door.BotsShouldKeepOpen) { return false; }
            var gap = door.LinkedGap;
            if (gap == null || !gap.IsRoomToRoom) { return false; }
            var hulls = gap.linkedTo.OfType<Hull>().ToList();
            // Airlocks are meant to flood.
            if (hulls.Count != 2 || hulls.Any(h => h.IsWetRoom)) { return false; }
            // Water levels as last seen by the crew.
            float wa = Awareness.Water(hulls[0]), wb = Awareness.Water(hulls[1]);
            var a = wa >= wb ? hulls[0] : hulls[1];
            var b = a == hulls[0] ? hulls[1] : hulls[0];
            float aw = Math.Max(wa, wb), bw = Math.Min(wa, wb);
            if (aw < WetLevel || aw - bw < MinDifference || bw > DryLimit) { return false; }
            if (door.IsHorizontal && a.WorldPosition.Y < b.WorldPosition.Y && aw < FullRoom) { return false; }
            wet = a;
            dry = b;
            return true;
        }

        /// <summary>
        /// Opening (or cutting) this door would let water into a drier room: the closing rule above on the real water
        /// levels, airlocks included (a flooded airlock next to a dry corridor counts).
        /// </summary>
        public static bool HoldsWater(Door door)
        {
            var hulls = door?.LinkedGap?.linkedTo.OfType<Hull>().ToList();
            if (hulls == null || hulls.Count != 2) { return false; }
            var a = hulls[0].WaterPercentage >= hulls[1].WaterPercentage ? hulls[0] : hulls[1];
            var b = a == hulls[0] ? hulls[1] : hulls[0];
            float aw = a.WaterPercentage, bw = b.WaterPercentage;
            if (aw < WetLevel || aw - bw < MinDifference || bw > DryLimit) { return false; }
            return !(door.IsHorizontal && a.WorldPosition.Y < b.WorldPosition.Y && aw < FullRoom);
        }

        private static bool PlayerInDoorway(Door door) => Character.CharacterList.Any(c =>
            !c.IsBot && !c.IsDead && !c.IsIncapacitated &&
            Vector2.DistanceSquared(c.WorldPosition, door.Item.WorldPosition) < DoorwayRange * DoorwayRange);

        /// <summary>The closest managed bot that isn't busy with something more urgent (or an order).</summary>
        private static Character PickBot(Door door, Hull wet)
        {
            Character best = null;
            float bestScore = float.MaxValue;
            float priority = Priority;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                if (!Config.IsManagedBot(c) || Config.GetProfile(c) == null) { continue; }
                if (c.CurrentHull == null || !WorldState.IsCrewSub(c.Submarine)) { continue; }
                if (jobs.Values.Any(j => j.Bot == c)) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                if (current != null && current.Priority >= priority) { continue; }
                float distance = Vector2.Distance(c.WorldPosition, door.Item.WorldPosition);
                if (distance > MaxDistance) { continue; }
                // Someone on the dry side shuts it without wading through first.
                if (c.CurrentHull == wet) { distance *= 1.5f; }
                if (distance < bestScore)
                {
                    best = c;
                    bestScore = distance;
                }
            }
            return best;
        }

        /// <summary>
        /// What to press: the door itself if it has integrated buttons, otherwise a wired or linked button near the
        /// door, preferring the one on the dry side (the bot ends up on the safe side of the closed door).
        /// </summary>
        public static Item FindButton(Door door, Character character, Hull dry)
        {
            if (door.HasIntegratedButtons) { return door.HasAccess(character) ? door.Item : null; }
            var buttons = door.Item.GetConnectedComponents<Controller>(recursive: true, connectionFilter: c => c.Name is "toggle" or "set_state");
            foreach (var linked in door.Item.linkedTo)
            {
                if (linked is Item item && item.GetComponent<Controller>() is Controller controller && !buttons.Contains(controller)) { buttons.Add(controller); }
            }
            bool hatch = door.IsHorizontal;
            float doorPos = hatch ? door.Item.WorldPosition.Y : door.Item.WorldPosition.X;
            Vector2 side = dry?.WorldPosition ?? character.WorldPosition;
            int drySide = Math.Sign((hatch ? side.Y : side.X) - doorPos);
            return buttons
                .Where(b => b?.Item != null && !b.Item.Removed && b.HasAccess(character) && b.Item.IsInteractable(character))
                .Where(b => Vector2.DistanceSquared(b.Item.WorldPosition, door.Item.WorldPosition) < ButtonRange * ButtonRange)
                .OrderBy(b => Math.Sign((hatch ? b.Item.WorldPosition.Y : b.Item.WorldPosition.X) - doorPos) == drySide ? 0 : 1)
                .ThenBy(b => Vector2.DistanceSquared(b.Item.WorldPosition, character.WorldPosition))
                .Select(b => b.Item)
                .FirstOrDefault();
        }

        private static string Name(Hull hull) => hull.DisplayName?.Value ?? hull.ToString();
    }

    /// <summary>Walks to the door's button (or the door itself) and presses it until the door is shut.</summary>
    internal sealed class AIObjectiveCloseDoor : AIObjective
    {
        private const int MaxPresses = 3;
        private const float PressInterval = 1.5f;
        private const int MaxApproaches = 3;

        public override Identifier Identifier { get; set; } = "cwp close door".ToIdentifier();
        public override bool ForceRun => true;
        // Act every frame while walking: press the button as soon as it's within reach, like a player.
        public override bool ConcurrentObjectives => true;

        public readonly Door Door;
        /// <summary>Why it was given up (null: it wasn't, or it's no longer needed).</summary>
        public string Failure { get; private set; }
        private readonly Hull dry;
        /// <summary>For other reasons than a flood (<see cref="Doorways"/>): whether it's still wanted, and how much.</summary>
        private readonly Func<bool> stillNeeded;
        private readonly Func<float> priority;
        private Item button;
        private AIObjectiveGoTo goTo;
        private int presses;
        private int approaches;
        private float pressTimer;

        public AIObjectiveCloseDoor(Character character, Door door, Hull dry, AIObjectiveManager objectiveManager,
            Func<bool> stillNeeded = null, Func<float> priority = null)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Door = door;
            this.dry = dry;
            this.stillNeeded = stillNeeded;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Door.IsClosed)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || !(stillNeeded?.Invoke() ?? (DamageControl.Active && DoorControl.NeedsClosing(Door, out _, out _))))
            {
                Priority = 0f;
                Abandon = true;
            }
            else
            {
                Priority = priority?.Invoke() ?? DoorControl.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Door.IsClosed;

        public override void Act(float deltaTime)
        {
            if (Door.Item.Removed || Door.IsBroken || Door.IsJammed || Door.IsStuck)
            {
                Fail("門壞了或卡死");
                return;
            }
            button ??= DoorControl.FindButton(Door, character, dry);
            if (button == null)
            {
                Fail("找不到按得到的開關");
                return;
            }
            if (character.CanInteractWith(button, checkLinked: false))
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                pressTimer -= deltaTime;
                if (pressTimer > 0f) { return; }
                // Someone in the doorway (or about to come through): wait, without using up the tries.
                if (Doorways.HoldOpen(Door, character, onPurpose: true) != null) { return; }
                // A button wired to set_state may only open the door.
                if (presses++ >= MaxPresses)
                {
                    Fail($"按了 {MaxPresses} 次都沒關上");
                    return;
                }
                pressTimer = PressInterval;
                Doorways.Press(button, character);
                return;
            }
            TryAddSubObjective(ref goTo,
                () =>
                {
                    approaches++;
                    return new AIObjectiveGoTo(button, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                    {
                        SpeakIfFails = false
                    };
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => Fail($"走不到 {button.Name}#{button.ID}（{Storage.HullName(button.CurrentHull)}）"));
            // Arrived but still out of reach (behind a wall, wrong level...).
            if (approaches > MaxApproaches) { Fail("走到了還是按不到"); }
        }

        private void Fail(string why)
        {
            Failure = why;
            Abandon = true;
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            button = null;
        }
    }
}
