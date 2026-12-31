using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Draws one pack of blood for the blood bank (<see cref="BloodBank"/>), as a player does from the health screen: gets
    /// an empty pack (Neurotrauma's emptybloodpack, condition above 0), walks up to the donor, checks everything once
    /// more right before (the donor may have been hurt on the way, the medic's skill drained: <see cref="BloodBank.WhyNotDrawer"/>,
    /// and the donor's own conditions), and uses the pack on the donor's torso. Done once it went on; the bank checks the
    /// result half a second later (Neurotrauma spawns the pack 35 ms after the draw). Built like
    /// <see cref="AIObjectiveBloodTest"/>.
    /// </summary>
    internal sealed class AIObjectiveDrawBlood : AIObjective
    {
        private const float Reach = 120f;

        public override Identifier Identifier { get; set; } = "cwp draw blood".ToIdentifier();
        public readonly Character Donor;
        /// <summary>The donor's known type (what the pack should be).</summary>
        public readonly string Type;
        public string Failure { get; private set; }
        /// <summary>
        /// Failed because the donor's body wasn't fit to give any more at the last check: why (said to the crew). Null for
        /// any other reason (where they are, the type), which only goes into the log.
        /// </summary>
        public string Unfit { get; private set; }
        /// <summary>Failed because vanilla's go-to gave up on the way to the donor (an unsafe room), or the donor took a post in a fight: retried soon, with another donor.</summary>
        public bool Unreachable { get; private set; }
        /// <summary>When the pack went on the donor (below 0: not yet).</summary>
        public double DrawnAt { get; private set; } = -1.0;
        /// <summary>The donor right before: blood loss and blood pressure.</summary>
        public (float Blood, float Pressure) Before { get; private set; }
        /// <summary>The blood loss the draw should add (<see cref="BloodBank.EstimatedDraw"/>, right before).</summary>
        public float Expected { get; private set; }
        /// <summary>The blood packs there were right before (the new one is the draw's).</summary>
        public HashSet<ushort> PacksBefore { get; private set; } = new HashSet<ushort>();
        private readonly float priority;
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;

        public AIObjectiveDrawBlood(Character character, AIObjectiveManager manager, Character donor, string type, float priority) : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Donor = donor;
            Type = type;
            this.priority = priority;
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

        public override bool CheckObjectiveState() => Failure != null || DrawnAt >= 0.0 || Donor == null || Donor.Removed || Donor.IsDead;

        public override void Act(float deltaTime)
        {
            // Called to a gun or a breach meanwhile (a fight): another donor in 10 s, not after the 90 s between two draws.
            if (BloodBank.AtPost(Donor))
            {
                Unreachable = true;
                Fail("戰鬥中，在崗位上或在救人");
                return;
            }
            var pack = BloodTypes.InHand(character, BloodBank.EmptyPack);
            if (pack == null)
            {
                if (getItem != null && !subObjectives.Contains(getItem)) { getItem = null; }
                if (getItem != null) { return; }
                var key = new WorkKey(WorkKind.Job, Donor.ID, (int)ErrandSource.BloodBank);
                var fetch = BloodTypes.FetchFor(this, character, objectiveManager, BloodBank.EmptyPack, key);
                if (fetch == null) { Fail("拿不到空血袋"); return; }
                TryAddSubObjective(ref getItem, () => fetch,
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => Fail("拿不到空血袋"));
                return;
            }
            if (character.CurrentHull != Donor.CurrentHull || Microsoft.Xna.Framework.Vector2.Distance(character.WorldPosition, Donor.WorldPosition) > Reach)
            {
                TryAddSubObjective(ref goTo, () => new AIObjectiveGoTo(Donor, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () =>
                    {
                        Unreachable = true;
                        Fail($"走不到 {Donor.Name} 身邊");
                    });
                return;
            }
            // Everything once more, right before: a passenger by the passenger's rules, anyone else as a crewmate.
            if (BloodBank.WhyNotDrawer(character) is string medic)
            {
                Fail($"抽之前再看一次：醫官{medic}");
                return;
            }
            if ((Passengers.IsPassenger(Donor) ? BloodBank.WhyNotPassenger(Donor) : BloodBank.WhyNotCrew(Donor)) is string why)
            {
                Fail($"抽之前再看一次：{why}", BloodBank.BodyReason(Donor, why));
                return;
            }
            var torso = Donor.AnimController?.GetLimb(LimbType.Torso) ?? Donor.AnimController?.MainLimb;
            Before = BloodBank.Vitals(Donor);
            Expected = BloodBank.EstimatedDraw(Donor);
            PacksBefore = BloodBank.PacksNow();
            DoseLog.OwnUse++; // recheck 2 (r2c-3): not a rescuer's choice for check (2)
            try { pack.ApplyTreatment(character, Donor, torso); }
            finally { DoseLog.OwnUse--; }
            DrawnAt = GameClock.Now;
            IsCompleted = true;
        }

        private void Fail(string why, string unfit = null)
        {
            Failure ??= why;
            Unfit ??= unfit;
            IsCompleted = true;
        }
    }
}
