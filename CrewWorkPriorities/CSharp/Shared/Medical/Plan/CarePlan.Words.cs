// 2.22.6 K1 (SPEC-2.22.6 §9 care.nobody), reworked by the 2.22.6 review (care-1, experience-1, experience-2): the line to a
// conscious player patient whose Life plan has had no hand for NobodyAfter seconds. Its [why] is short and in the player's
// language (Texts/Lines care.why.*: the missing life-saver's name, busy hands, the outside run, a rule, the surgeon), never the
// plan's internal Traditional Chinese reason; it is not said when the crew doesn't know of him or someone could go but is on
// more urgent work (the line would be false). The speaker is a managed bot (a caregiver, else any crewmate at home), and the
// minute's slot is used only when the line was said.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The care.nobody line and its short words (2.22.6 §9).</summary>
    internal static partial class CarePlan
    {
        /// <summary>care.nobody: a Life plan without a holder this long (§9).</summary>
        private const double NobodyAfter = 10.0;
        /// <summary>care.nobody at most once a minute per patient (§9).</summary>
        private const float NobodyGap = 60f;

        /// <summary>
        /// care.nobody (§9): a conscious player patient whose Life plan has had no hand for NobodyAfter seconds is told why, in
        /// short words, and what he can do (come to the medbay when a bot caregiver is free elsewhere, use the remedy he
        /// carries), by a bot caregiver or else any bot crewmate at home; a stated Life stake (never capped), once a minute.
        /// </summary>
        private static void Nobody(Plan plan, double now)
        {
            var p = plan.Patient;
            if (!plan.Life || plan.Why == null || plan.Block == CareBlock.Player || double.IsNaN(plan.NoHolderSince) || now - plan.NoHolderSince < NobodyAfter) { return; }
            if (now - plan.NobodyAt < NobodyGap || Patients.KindOf(p) != PatientKind.Player || p.IsIncapacitated) { return; }
            string why = NobodyWhy(plan);
            if (why == null) { return; }
            var caregiver = BotCaregiver(p);
            var speaker = caregiver ?? Crewmate(p);
            if (speaker == null) { return; }
            string item = CarriedRemedy(p);
            string advice = item != null ? Lines.Get("care.advice.self", "你身上有[item]，先自己用。", ("item", item))
                : caregiver != null ? Lines.Get("care.advice.come", "能走的話往醫務室來。") : "";
            string text = Lines.Get("care.nobody", "[player]，現在沒人能過去治你（[why]）。[advice]", ("player", p.Name), ("why", why), ("advice", advice));
            if (Speech.SayTo(speaker, p, Talk.Help, Topic.Medic, text, $"cwpcarenobody{p.ID}", $"cwpcarenobody{p.ID}", Speech.LifeWarning, NobodyGap)) { plan.NobodyAt = now; }
        }

        /// <summary>
        /// care.nobody's [why] (experience-2): short words in the player's language for the plan's block; null when the line
        /// would be untrue (the crew doesn't know, someone could go but is on more urgent work) or there is no block.
        /// </summary>
        private static string NobodyWhy(Plan plan)
        {
            switch (plan.Block)
            {
                case CareBlock.Missing:
                    return plan.Missing.Count > 0 ? Lines.Get("care.why.missing", "船上沒有[item]", ("item", ItemName(plan.Missing[0])))
                        : Lines.Get("care.why.reach", "需要的藥一時拿不到");
                case CareBlock.Outside:
                    return plan.OutWhy == OutsideRescue.OutsideWhy.Cover && plan.OutEnemy != null
                        ? Lines.Get("care.why.cover", "外面有[enemy]，要等掩護", ("enemy", plan.OutEnemy))
                        : Lines.Get("care.why.outside", "現在沒人能出艙");
                case CareBlock.Held:
                    return Lines.Get("care.why.rule", "規則不讓人過去");
                case CareBlock.Surgery:
                    return Lines.Get("care.why.surgery", "要等手術排程");
                case CareBlock.Board:
                    // 2.22.10 (§3.7): the board's dead letter's own reason when it carries one (WhyWords), else the generic busy.
                    if (string.Equals(plan.Reason, Queued, StringComparison.Ordinal)) { return null; }
                    // Review experience-3: an Other id says the generic "busy" line, never "unknown reason".
                    return plan.BoardWhy is not (WhyId.None or WhyId.Other) ? WhyWords.Of(plan.BoardWhy) : Lines.Get("care.why.busy", "能去的人都在忙");
                default:
                    return null;
            }
        }

        /// <summary>An item's display name (its identifier when the prefab isn't loaded).</summary>
        private static string ItemName(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out ItemPrefab prefab) ? prefab.Name.Value : id.Value;

        /// <summary>
        /// The nearest managed bot caregiver at home who can treat (Casualty.Caregiver's rules, players left out: a player
        /// can't be made to speak, experience-1); null: none.
        /// </summary>
        private static Character BotCaregiver(Character patient)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            var list = Character.CharacterList;
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c == null || c == patient || !Config.IsManagedBot(c) || !WorldState.IsCaregiver(c) || !WorldState.IsAvailable(c) || Casualty.IsWounded(c)) { continue; }
                if (c.CurrentHull == null || !HomeScope.IsHome(c.Submarine) || !WorldState.HasHands(c, both: true)) { continue; }
                float d = Vector2.DistanceSquared(c.WorldPosition, patient.WorldPosition);
                if (d < bestDistance)
                {
                    best = c;
                    bestDistance = d;
                }
            }
            return best;
        }

        /// <summary>A managed crewmate at home who can speak (not the patient, not down).</summary>
        private static Character Crewmate(Character p)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c != p && !c.Removed && !c.IsDead && !c.IsIncapacitated && Config.IsManagedBot(c) && HomeScope.IsAtHome(c)) { return c; }
            }
            return null;
        }

        /// <summary>The name of a remedy for one of his own afflictions that the player carries (null: none); not a surgical one.</summary>
        private static string CarriedRemedy(Character p)
        {
            var health = p.CharacterHealth;
            var inventory = p.Inventory;
            if (health == null || inventory == null) { return null; }
            foreach (var a in health.GetAllAfflictions())
            {
                if (a?.Prefab == null || a.Prefab.IsBuff || a.Strength < MinStrength) { continue; }
                foreach (var r in MedicalKnowledge.RemediesFor(a.Identifier))
                {
                    if (MedicalKnowledge.IsSurgical(r) || r.Item.IsEmpty) { continue; }
                    if (inventory.FindItemByIdentifier(r.Item, recursive: true) is Item item) { return item.Name; }
                }
            }
            return null;
        }
    }
}
