using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Gets its own diving gear if the crewmate's room needs it, fetches a mask/suit/tank (unless carrying one),
    /// walks to the crewmate and puts it on or hands it over.
    /// </summary>
    internal sealed class AIObjectiveBuddyAir : AIObjective
    {
        private const float TimeLimit = 90f;

        public override Identifier Identifier { get; set; } = "cwp buddy air".ToIdentifier();
        public override bool ForceRun => true;
        // Act every frame while walking: hand it over as soon as the crewmate is within reach.
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => true;

        public readonly Character Patient;
        /// <summary>Gave up (not pulled away or no longer needed).</summary>
        public bool Failed { get; private set; }
        private readonly BuddyAid.Need need;
        private readonly double started = GameClock.Now;
        private AIObjectiveFindDivingGear ownGear;
        private bool ownGearChecked;
        private AIObjectiveGetItem getGear;
        /// <summary>2.22.0.1 (playersuit): the tank for a suit fetched without one.</summary>
        private AIObjectiveGetItem getTank;
        private AIObjectiveGoTo goTo;
        private float elapsed;
        private bool finished;

        public AIObjectiveBuddyAir(Character character, AIObjectiveManager objectiveManager, Character patient, BuddyAid.Need need)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
            this.need = need;
        }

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
            else if (!Config.Enabled || !BuddyAid.Settings.Enabled || BuddyAid.NeedOf(Patient) != need ||
                (Teamwork.PressureEmergency(Patient) && !Teamwork.PressureReady(character)))
            {
                // No longer needed, or something else is (a suit instead of a mask): a new job takes over.
                Priority = 0f;
                Abandon = true;
            }
            else if (GameClock.Now - started > TimeLimit * 2f)
            {
                Fail("超時（一直被更急的事打斷）");
                Priority = 0f;
            }
            else
            {
                Priority = Abandon ? 0f : BuddyAid.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            if ((elapsed += deltaTime) > TimeLimit)
            {
                Fail("超時");
                return;
            }
            // Own gear first: on the way vanilla would put on the very mask meant for the crewmate.
            if (!ownGearChecked)
            {
                bool needsSuit = false;
                if (ownGear == null && !NeedsOwnGear(out needsSuit))
                {
                    ownGearChecked = true;
                }
                else
                {
                    if (ownGear == null)
                    {
                        RemoveSubObjective(ref getGear);
                        RemoveSubObjective(ref goTo);
                    }
                    TryAddSubObjective(ref ownGear,
                        () => new AIObjectiveFindDivingGear(character, needsSuit, objectiveManager, 1f),
                        onCompleted: () =>
                        {
                            RemoveSubObjective(ref ownGear);
                            ownGearChecked = true;
                        },
                        onAbandon: () => Fail("自己拿不到潛水裝"));
                    return;
                }
            }
            bool body = BuddyAid.BodyOk(Patient, need);
            var item = BuddyAid.Carried(character, need, body);
            if (item == null)
            {
                RemoveSubObjective(ref goTo);
                TryAddSubObjective(ref getGear,
                    () => new AIObjectiveGetItem(character, BuddyAid.TagOf(need), objectiveManager, equip: false, checkInventory: false)
                    {
                        AllowStealing = false,
                        SpeakIfFails = false,
                        ItemFilter = GearFilter(body)
                    },
                    onCompleted: () => RemoveSubObjective(ref getGear),
                    onAbandon: () => Fail($"拿不到{BuddyAid.NeedName(need)}"));
                return;
            }
            RemoveSubObjective(ref getGear);
            if (body && !BuddyAid.HasTank(item) && !FillTank(item)) { return; }
            // Within reach and in sight (not through a wall or a closed hatch).
            if (Vector2.DistanceSquared(character.WorldPosition, Patient.WorldPosition) < BuddyAid.HandRange * BuddyAid.HandRange &&
                character.CanSeeTarget(Patient))
            {
                RemoveSubObjective(ref goTo);
                string done = BuddyAid.Give(character, Patient, need, item);
                if (done == null) { Fail($"沒辦法把 {item.Name} 給 {Patient.Name}"); }
                else
                {
                    if (Patient.IsIncapacitated) { MedBrief.Used(character, Patient, item.Prefab.Name.Value, item.Prefab.Identifier.Value); }
                    Succeed(done);
                }
                return;
            }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(Patient, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: BuddyAid.HandRange * 0.6f)
                {
                    SpeakIfFails = false
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => Fail($"走不到 {Patient.Name} 身邊"));
        }

        /// <summary>
        /// What to fetch: gear that is ready to use; 2.22.0.1 (playersuit, <paramref name="body"/>) a suit without a tank only
        /// when there is no ready one to be had (a tank goes in before it is handed over, <see cref="FillTank"/>).
        /// </summary>
        private System.Func<Item, bool> GearFilter(bool body)
        {
            var consumer = HomeScope.PlaceOf(Patient.Submarine);
            var ready = BuddyAid.FetchFilter(character, need, consumer);
            return body && !Item.ItemList.Any(ready) ? BuddyAid.FetchFilter(character, need, consumer, body: true) : ready;
        }

        /// <summary>
        /// 2.22.0.1 (playersuit): a carried suit without a tank gets one: a full tank the helper carries, else one fetched by
        /// buddy aid's own rules (in nobody's hands, our side of the dock). True once the suit has air.
        /// </summary>
        private bool FillTank(Item suit)
        {
            var tank = BuddyAid.Carried(character, BuddyAid.Need.Tank);
            if (tank == null)
            {
                RemoveSubObjective(ref goTo);
                TryAddSubObjective(ref getTank,
                    () => new AIObjectiveGetItem(character, Tags.OxygenSource, objectiveManager, equip: false, checkInventory: false)
                    {
                        AllowStealing = false,
                        SpeakIfFails = false,
                        ItemFilter = BuddyAid.FetchFilter(character, BuddyAid.Need.Tank, HomeScope.PlaceOf(Patient.Submarine))
                    },
                    onCompleted: () => RemoveSubObjective(ref getTank),
                    onAbandon: () => Fail($"拿不到給 {suit.Name} 的氧氣瓶"));
                return false;
            }
            RemoveSubObjective(ref getTank);
            if (suit.OwnInventory == null || !suit.OwnInventory.TryPutItem(tank, character))
            {
                Fail($"{tank.Name} 放不進 {suit.Name}");
                return false;
            }
            Log.Detail(LogArea.Medical, $"[CWP 互助] {character.Name} 把 {tank.Name} 裝進 {suit.Name}，要拿給 {Patient.Name}（playersuit）", Color.LightGreen);
            return true;
        }

        /// <summary>The crewmate's room needs diving gear (a suit under pressure) the helper doesn't wear yet.</summary>
        private bool NeedsOwnGear(out bool needsSuit)
        {
            needsSuit = false;
            if (!character.NeedsAir || Patient.CurrentHull == null || HumanAIController == null) { return false; }
            if (!HumanAIController.NeedsDivingGear(Patient.CurrentHull, out needsSuit, objectiveManager)) { return false; }
            return needsSuit ? !HumanAIController.HasDivingSuit(character, 0f, true, true) : !HumanAIController.HasDivingGear(character, 0f, true);
        }

        private void Succeed(string text)
        {
            finished = true;
            IsCompleted = true;
            // An awake passenger or dweller has it put on (2.20.7); a player is handed it.
            if (!Patient.IsIncapacitated)
            {
                Speech.Say(character, Talk.Help, Topic.Buddy, BuddyAid.AwakeOutsider(Patient) ? $"{Patient.Name}，別動，我幫你戴上{BuddyAid.NeedName(need)}。"
                    : $"{Patient.Name}，{BuddyAid.NeedName(need)}給你，快戴上！", "cwpbuddyair", 60f);
            }
            Log.Detail(LogArea.Medical, $"[CWP 互助] {character.Name}：{text}", Color.LightGreen);
        }

        private void Fail(string reason)
        {
            if (finished) { return; }
            finished = true;
            Failed = true;
            Abandon = true;
            Log.Problem(LogArea.Medical, $"[CWP 互助] {character.Name} 沒能幫 {Patient.Name}：{reason}", Color.Orange);
        }

        public override void Reset()
        {
            base.Reset();
            ownGear = null;
            getGear = null;
            getTank = null;
            goTo = null;
        }
    }
}
