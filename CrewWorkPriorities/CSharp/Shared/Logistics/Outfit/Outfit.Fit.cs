using Barotrauma;
using System;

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

        /// <summary>2.21.3: security for the combat rules (the job, or weapons as the main skill).</summary>
        private static bool CombatSecurity(Character character) => character != null && (character.IsSecurity || RoleOf(character).Guard);

        /// <summary>
        /// 2.21.3 (feature B): why this fighter must not wear the item in a fight (null: it may): cursed, a big loss of the
        /// main skill, or slower indoors than combatslow allows (security; a fallback fighter two thirds of it). The everyday
        /// limit (<see cref="Unfit"/>) doesn't apply: a fight is worth some speed.
        /// </summary>
        internal static string CombatUnfit(Character character, Item item)
        {
            if (character == null || item == null) { return "沒有"; }
            // Measured by the wearable's own slots (feature C): an Enhanced Armaments vest's speed and skills count too.
            var info = CombatInfo(item);
            if (info.Blocked != null) { return info.Blocked; }
            bool security = CombatSecurity(character);
            float limit = Fixes.GearCombatSlow.Value * (security ? 1f : 2f / 3f);
            float slow = -info.Walk;
            if (slow > limit + 0.001f) { return $"打鬥也太慢（室內 -{slow * 100f:0}%，{(security ? "保安" : "頂上的人")}最多 -{limit * 100f:0}%）"; }
            var role = RoleOf(character);
            foreach (var (skill, value) in info.Skills)
            {
                if (skill == role.Primary && value <= SkillLossLimit) { return $"主技能 {skill} {value:0}"; }
            }
            return null;
        }

        /// <summary>
        /// 2.21.3 (OUTFIT_KEEPS): the everyday swaps would keep this armour on: fit for the bot in peace and worth at least the
        /// everyday garment less the margin (or nothing was worn). <paramref name="why"/>: the two scores.
        /// </summary>
        internal static bool KeepsInPeace(Character character, Item armour, Item everyday, out string why)
        {
            why = null;
            if (character == null || armour == null || armour.Removed) { return false; }
            // No everyday swaps to hand it to: the change back does it (review).
            if (!Settings.Enabled)
            {
                why = "平時換裝關閉";
                return false;
            }
            var info = Info(armour);
            // An armour only the combat measure sees (an Enhanced Armaments vest, also held in both hands): the everyday
            // swaps never take it off, so handing it over would leave it on for good. The change back does it.
            if (info.Slot == InvSlotType.None)
            {
                why = "平時換裝不管這件（只在戰備時算）";
                return false;
            }
            if (Unfit(character, info) is string unfit)
            {
                why = unfit;
                return false;
            }
            float a = Score(character, armour, info);
            float e = everyday == null ? 0f : Score(character, everyday, Info(everyday));
            why = everyday == null ? $"原本沒穿，評分 {a:0.#}" : $"評分 {a:0.#} ≥ {everyday.Name} {e:0.#} − {Settings.Margin:0.#}";
            return everyday == null || a >= e - Settings.Margin;
        }
    }
}
