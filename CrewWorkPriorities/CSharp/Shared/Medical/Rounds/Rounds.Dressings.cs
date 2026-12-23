// 2.26.0 (package E, X2, <Medical dressings>): what the caregiver does about old dressings when it has looked someone over. What comes off,
// what is changed and what stays is DressingRules (Domain/Medical) on medical.xml's rows (MedicalKnowledge.Dressings.cs). No trip is made for
// a tool: the surgical kit's shears, real ones or a diving knife, whatever it carries and is skilled enough for.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The ward round and old dressings (2.26.0).</summary>
    internal static partial class Rounds
    {
        /// <summary>
        /// From <see cref="Finish"/>: the old dressings of the crew member just looked at (players too: they are told), and the caregiver's own,
        /// whom no round visits. Only in calm: a round may go on in an alert, a bandage off can wait.
        /// </summary>
        private static void Dressings(Character medic, Character p)
        {
            if (!MedicalKnowledge.Settings.Dressings || !ShipMode.Gate(ShipGate.Calm)) { return; }
            try
            {
                Redress(medic, medic);
                if (Patients.IsCrew(p) && !Surgery.SurgeryStatesOn(p)) { Redress(medic, p); }
            }
            catch (Exception e) { ModLog.Error("Rounds.Dressings", e); }
        }

        private static void Redress(Character medic, Character p)
        {
            var steps = new List<DressingStep>();
            var lacking = MedicalKnowledge.OldDressings(p, medic, steps);
            var done = new List<string>();
            string line = null;
            foreach (var step in steps)
            {
                var limb = (LimbType)step.Limb;
                var id = step.Dressing.Id.ToIdentifier();
                string name = AfflictionPrefab.Prefabs.TryGet(id, out var prefab) ? prefab.Name.Value : step.Dressing.Id;
                string how;
                if (step.Tool == null)
                {
                    // A clean one only while the stores have more than one for each of the crew.
                    if (FreshOne(medic, step.Dressing.Fresh.ToIdentifier()) is not Identifier fresh || !Surgery.UseTool(medic, p, fresh, limb, out how)) { continue; }
                    done.Add($"{Surgery.LimbName(limb)}的 {name} 換新");
                    line ??= Lines.Get("care.dressing.fresh", "[patient]，繃帶髒了，幫你換一條乾淨的。", ("patient", p.DisplayName));
                    continue;
                }
                bool used = Surgery.UseTool(medic, p, step.Tool.Item.ToIdentifier(), limb, out how);
                if (!used || StillOn(p, id, limb))
                {
                    Log.Detail(LogArea.Medical, $"[CWP 巡房] {medic.Name} 沒能拆掉 {p.Name} {Surgery.LimbName(limb)}的 {name}（{(used ? "剪了沒有作用" : how)}）", Color.Orange);
                    continue;
                }
                done.Add($"{Surgery.LimbName(limb)}的 {name} 拆掉{how}");
                // A cast is worth more words than a bandage beside it.
                bool cast = step.Dressing.Fresh.Length == 0;
                if (cast || line == null)
                {
                    line = cast ? Lines.Get("care.dressing.cast", "[patient]，骨頭長好了，石膏幫你拆掉。", ("patient", p.DisplayName))
                        : Lines.Get("care.dressing.off", "[patient]，傷好了，這條舊繃帶幫你拆掉。", ("patient", p.DisplayName));
                }
            }
            if (done.Count > 0)
            {
                Log.Key(LogArea.Medical, $"[CWP 巡房] {medic.Name} 替 {p.Name} 整理舊敷料：{string.Join("、", done)}", Color.LightGreen);
                if (medic != p) { Speech.Say(medic, Talk.Chatter, Topic.Medic, line, $"cwpdressing{p.ID}", 60f); }
            }
            if (lacking is LimbType left)
            {
                string tools = MedicalKnowledge.UndressTools(medic);
                Log.Detail(LogArea.Medical, $"[CWP 巡房] {p.Name} {Surgery.LimbName(left)}的舊敷料可以拆了，但 {medic.Name} {(tools.Length > 0 ? $"身上沒有{tools}（或手術包）" : "醫療技能不夠，拆的時候會割傷人")}", Color.LightGray);
            }
        }

        private static bool StillOn(Character p, Identifier id, LimbType limb) =>
            p.CharacterHealth.GetAllAfflictions().Any(a => a.Identifier == id && a.Strength > 0.1f && Surgery.Normalise(p.CharacterHealth.GetAfflictionLimb(a)?.type ?? LimbType.None) == limb);

        /// <summary>Something the caregiver carries that leaves this state (a clean bandage), of the kind most of are aboard, when it can be spared (null: none).</summary>
        private static Identifier? FreshOne(Character medic, Identifier state)
        {
            int crew = Character.CharacterList.Count(c => !c.IsDead && !c.Removed && Patients.IsCrew(c));
            Identifier? best = null;
            int most = 0;
            foreach (var id in MedicalKnowledge.ProducersOf(state).Select(r => r.Item).Distinct())
            {
                int aboard = Surgery.AtHand(medic, id) ? MedicalKnowledge.CountAboard(id) : 0;
                if (aboard > most && DressingRules.Spare(aboard, crew)) { (best, most) = (id, aboard); }
            }
            return best;
        }
    }
}
