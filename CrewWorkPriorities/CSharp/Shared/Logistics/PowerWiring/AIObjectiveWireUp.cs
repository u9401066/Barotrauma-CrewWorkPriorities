using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One new device wired (2.23.0, <see cref="PowerWiring"/>): fetch a new wire and the tool the panels ask for, stand at the
    /// device for a moment, then at the junction box, and connect both ends there. Until that moment nothing is changed, so
    /// an order, an alarm or an injury on the way costs only the trip.
    /// </summary>
    internal sealed class AIObjectiveWireUp : AIObjective
    {
        /// <summary>Vanilla's name for the objective type.</summary>
        public override Identifier Identifier { get; set; } = "cwp wire up".ToIdentifier();
        /// <summary>Our station is a friendly sub as far as vanilla's checks go.</summary>
        public override bool AllowInFriendlySubs => true;
        /// <summary>Vanilla mustn't put the wire or the tool away on the way.</summary>
        public override bool AllowAutomaticItemUnequipping => false;

        /// <summary>Seconds of work at each end.</summary>
        private const float WorkTime = 3f;

        /// <summary>The job, and the box it goes to.</summary>
        private readonly PowerWiring.WireJob job;
        private readonly Item box;
        /// <summary>What this trip fetched (put away when it ends without using it).</summary>
        public readonly List<Item> Fetched = new List<Item>();
        /// <summary>Why the trip gave up for good (null: it didn't).</summary>
        public string Why { get; private set; }

        private AIObjectiveGetItem get;
        private AIObjectiveGoTo go;
        private Item wire;
        private float worked;
        private bool deviceDone;

        /// <summary>A trip of <paramref name="character"/> for this job, to this box.</summary>
        public AIObjectiveWireUp(Character character, AIObjectiveManager objectiveManager, PowerWiring.WireJob job, Item box) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.job = job;
            this.box = box;
        }

        /// <summary>The priority CWP's work rules give it; vanilla's own disallow rule first.</summary>
        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        /// <summary>Done when the device is wired.</summary>
        public override bool CheckObjectiveState() => IsCompleted;

        /// <summary>The next step: the wire, the tool, the device, the box, connect.</summary>
        public override void Act(float deltaTime)
        {
            if (StationAlarm.On || job.Device.Removed || box.Removed)
            {
                Abandon = true;
                return;
            }
            if (wire == null || wire.Removed || !wire.IsOwnedBy(character))
            {
                if (get == null) { wire = PowerWiring.PickWire(character, job.Device); }
                if (wire == null) { GiveUp("沒有電線可以拿"); }
                else if (!wire.IsOwnedBy(character)) { Fetch(wire, equip: false); }
                return;
            }
            if (PowerWiring.MissingTool(character, job.Device, box, out var tool))
            {
                if (tool == null) { GiveUp("沒有面板要的工具"); }
                else { Fetch(tool, equip: true); }
                return;
            }
            var target = deviceDone ? box : job.Device;
            if (!character.CanInteractWith(target))
            {
                worked = 0f;
                TryAddSubObjective(ref go,
                    () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 100f)
                    {
                        requiredCondition = () => character.CanInteractWith(target),
                        SpeakIfFails = false,
                        DebugLogWhenFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref go),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref go);
                        GiveUp($"走不到 {target.Name}");
                    });
                return;
            }
            if (go != null) { RemoveSubObjective(ref go); }
            SteeringManager.Reset();
            worked += deltaTime;
            if (worked < WorkTime) { return; }
            worked = 0f;
            if (!deviceDone)
            {
                deviceDone = true;
                return;
            }
            if (PowerWiring.Connect(job, character, wire) is string why) { GiveUp(why); }
            else { IsCompleted = true; }
        }

        /// <summary>Fetches that very item (the supply rule judged it); one that can't be had ends the trip for another try.</summary>
        private void Fetch(Item item, bool equip)
        {
            var fetch = get == null ? SupplySource.Fetch(character, item, objectiveManager, equip) : null;
            if (get == null && fetch == null)
            {
                Abandon = true;
                return;
            }
            if (fetch != null && !item.IsOwnedBy(character)) { Fetched.Add(item); }
            TryAddSubObjective(ref get,
                () => fetch,
                onCompleted: () => RemoveSubObjective(ref get),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref get);
                    Abandon = true;
                });
        }

        /// <summary>Gives up with a reason: the device is left to the player.</summary>
        private void GiveUp(string why)
        {
            Why = why;
            Abandon = true;
        }

        /// <summary>Vanilla's reset (when it is selected again): the steps start over, what is in hand stays.</summary>
        public override void Reset()
        {
            base.Reset();
            get = null;
            go = null;
            worked = 0f;
        }
    }
}
