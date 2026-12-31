using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Gets a blood analyser (at least half charged), walks up to a crewmate and uses it on them, like a player does
    /// from the health screen; <see cref="BloodTypes"/> remembers the result. Done once their type is known. When their
    /// ID card has room for a donor card and a cartridge (bloodcollector) can be had, it goes into the analyser first,
    /// as a player would: Neurotrauma then puts the donor card into the ID card, where NT Medical Records reads it (an
    /// empty analyser only shows the type in the readout). Without one the test is made all the same.
    /// </summary>
    internal sealed class AIObjectiveBloodTest : AIObjective
    {
        private const float Reach = 120f;
        internal static readonly Identifier Cartridge = "bloodcollector".ToIdentifier();

        public override Identifier Identifier { get; set; } = "cwp blood test".ToIdentifier();
        public readonly Character Target;
        public string Failure { get; private set; }
        /// <summary>Failed because vanilla's go-to gave up on the way to them (an unsafe room): retried soon, not after 5 minutes.</summary>
        public bool Unreachable { get; private set; }
        /// <summary>A cartridge went in for this test (for the log and the test harness).</summary>
        public bool Loaded { get; private set; }
        private readonly float priority;
        private readonly WorkKey key;
        private AIObjectiveGetItem getItem, getCartridge;
        private AIObjectiveGoTo goTo;
        /// <summary>No cartridge to be had (none aboard, or it wouldn't go in): tested without one.</summary>
        private bool noCartridge;

        public AIObjectiveBloodTest(Character character, AIObjectiveManager manager, Character target, float priority,
            ErrandSource source = ErrandSource.BloodTyping) : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Target = target;
            this.priority = priority;
            key = new WorkKey(WorkKind.Job, target?.ID ?? 0, (int)source);
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (CheckObjectiveState())
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else { Priority = Config.Enabled ? priority : 0f; }
            return Priority;
        }

        public override bool CheckObjectiveState() => Failure != null || Target == null || Target.Removed || Target.IsDead || BloodTypes.Known(Target) != null;

        public override void Act(float deltaTime)
        {
            var analyser = BloodTypes.InHand(character, BloodTypes.Analyser);
            if (analyser == null)
            {
                if (getItem != null && !subObjectives.Contains(getItem)) { getItem = null; }
                if (getItem != null) { return; }
                var fetch = BloodTypes.FetchFor(this, character, objectiveManager, BloodTypes.Analyser, key);
                if (fetch == null) { Fail("拿不到能用的血液分析儀"); return; }
                TryAddSubObjective(ref getItem, () => fetch,
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => Fail("拿不到能用的血液分析儀"));
                return;
            }
            if (!noCartridge && !Loaded && analyser.OwnInventory is ItemInventory slot && slot.IsEmpty() && CardFits(Target))
            {
                var cartridge = BloodTypes.InHand(character, Cartridge);
                if (cartridge == null)
                {
                    if (getCartridge != null && !subObjectives.Contains(getCartridge)) { getCartridge = null; }
                    if (getCartridge != null) { return; }
                    var fetch = BloodTypes.FetchFor(this, character, objectiveManager, Cartridge, key);
                    if (fetch == null) { noCartridge = true; return; }
                    TryAddSubObjective(ref getCartridge, () => fetch,
                        onCompleted: () => RemoveSubObjective(ref getCartridge),
                        onAbandon: () =>
                        {
                            RemoveSubObjective(ref getCartridge);
                            noCartridge = true;
                        });
                    return;
                }
                if (slot.TryPutItem(cartridge, character)) { Loaded = true; }
                else { noCartridge = true; }
            }
            if (character.CurrentHull != Target.CurrentHull || Microsoft.Xna.Framework.Vector2.Distance(character.WorldPosition, Target.WorldPosition) > Reach)
            {
                TryAddSubObjective(ref goTo, () => new AIObjectiveGoTo(Target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () =>
                    {
                        Unreachable = true;
                        Fail($"走不到 {Target.Name} 身邊");
                    });
                return;
            }
            var torso = Target.AnimController?.GetLimb(LimbType.Torso) ?? Target.AnimController?.MainLimb;
            DoseLog.OwnUse++; // recheck 2 (r2c-3): not a rescuer's choice for check (2)
            try { analyser.ApplyTreatment(character, Target, torso); }
            finally { DoseLog.OwnUse--; }
            if (BloodTypes.Known(Target) == null) { Fail("分析儀沒有結果"); }
        }

        /// <summary>
        /// The donor card would land in their ID card: Neurotrauma puts it into the first slot of the first item they
        /// carry (the ID card) when that slot is free, else into the analyser (NTItemsData, "bloodanalyzer").
        /// </summary>
        internal static bool CardFits(Character c) =>
            c?.Inventory?.GetItemAt(0) is Item card && card.OwnInventory != null && card.OwnInventory.GetItemAt(0) == null;

        private void Fail(string why)
        {
            Failure ??= why;
            IsCompleted = true;
        }
    }
}
