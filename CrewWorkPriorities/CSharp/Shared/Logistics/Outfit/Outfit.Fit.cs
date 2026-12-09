using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1: who the bot is for its clothes (the medic, the guard, a mechanic or engineer) and what it must never wear:
    /// something cursed (<see cref="WearInfo.Blocked"/>), clothing that slows it more than its job allows (heavy armour on
    /// the medic) or a big loss of its main skill.
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>The job as far as clothes go.</summary>
        private readonly struct Role
        {
            /// <summary>The job's main skill.</summary>
            public readonly Identifier Primary;
            /// <summary>The medic, or the one standing in for the medic.</summary>
            public readonly bool Medic;
            /// <summary>A security officer (weapons is the main skill).</summary>
            public readonly bool Guard;
            /// <summary>A mechanic or an engineer.</summary>
            public readonly bool Fixer;

            /// <summary>Fills in the role.</summary>
            public Role(Identifier primary, bool medic)
            {
                Primary = primary;
                Medic = medic || primary == MedicalSkill;
                Guard = !Medic && primary == WeaponsSkill;
                Fixer = primary == MechanicalSkill || primary == ElectricalSkill;
            }
        }

        private static readonly Identifier MedicalSkill = "medical".ToIdentifier();
        private static readonly Identifier WeaponsSkill = "weapons".ToIdentifier();
        private static readonly Identifier MechanicalSkill = "mechanical".ToIdentifier();
        private static readonly Identifier ElectricalSkill = "electrical".ToIdentifier();
        /// <summary>A loss of the main skill this big (or bigger) keeps the item off.</summary>
        private const float SkillLossLimit = -10f;

        /// <summary>The bot's role for its clothes.</summary>
        private static Role RoleOf(Character character) =>
            new Role(character.Info?.Job?.PrimarySkill?.Identifier ?? Identifier.Empty, character == WorldState.ActingMedic);

        /// <summary>How much indoor slowdown the role takes (<see cref="Settings.MaxSlow"/>: the medic half, the guard one and a half times).</summary>
        private static float SlowLimit(Role role) => Settings.MaxSlow * (role.Medic ? 0.5f : role.Guard ? 1.5f : 1f);

        /// <summary>Why this bot must not wear it (null: it may).</summary>
        private static string Unfit(Character character, WearInfo info)
        {
            if (info.Blocked != null) { return info.Blocked; }
            var role = RoleOf(character);
            // A bag's slowdown is weighed by the score (its slots); clothing's is a hard limit by job.
            float slow = -info.Walk;
            float limit = SlowLimit(role);
            if (info.Slot != InvSlotType.Bag && slow > limit + 0.001f)
            {
                return $"太慢（室內 -{slow * 100f:0}%，{RoleName(role)}最多 -{limit * 100f:0}%）";
            }
            foreach (var (skill, value) in info.Skills)
            {
                if (skill == role.Primary && value <= SkillLossLimit) { return $"主技能 {skill} {value:0}"; }
            }
            return null;
        }

        /// <summary>The role in words.</summary>
        private static string RoleName(Role role) => role.Medic ? "醫官" : role.Guard ? "保安官" : "這個職業";
    }
}
