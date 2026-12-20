using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.20.7: who bots operate on besides their own crew, what stops a surgical drag, and saying when it can't be done.
    /// In play a rescued survivor with an internal bleeding (only surgery stops it) in cardiac arrest was dragged to the bed
    /// "for surgery", the medic said the patient was ready, and then nothing happened: the operating pass skipped anyone
    /// not of the crew without a word, and the bed does nothing for an arrest. Now a passenger or a dweller under full care
    /// who is down is operated on like a crewmate, by the same gates (&lt;Surgery outsiders&gt;); someone in arrest (or out of
    /// breath) is treated where they lie first (<see cref="ArrestBlocks"/>); a surgical drag only starts for someone a bot
    /// will operate on (<see cref="NotOperable"/>); and when it still can't be done the medic says why on the radio once.
    /// </summary>
    internal static partial class Surgery
    {
        private static readonly Identifier[] BleedLiteral =
        {
            "internalbleeding".ToIdentifier(), "aorticrupture".ToIdentifier(), "carotidarterialcut".ToIdentifier(), "arterialcut".ToIdentifier(),
        };
        /// <summary>
        /// The bleedings only surgery stops: the literals plus what an adapter declared as "bleeding" (2.22.7, carried over from
        /// 2.22.6 through MedicalKnowledge.ConceptSet). Neurotrauma declares only literals, so the set is the literal one today.
        /// </summary>
        private static Identifier[] Bleeds => MedicalKnowledge.ConceptSet("surgery.bleeds", "bleeding", BleedLiteral, Array.Empty<Identifier>());

        /// <summary>Patients told on the radio that their operation can't be done (once each, until it is done or they die).</summary>
        private static readonly HashSet<Character> toldNoOp = new HashSet<Character>();

        /// <summary>
        /// Why bots never operate on this one (null: they may): a player (only told on the radio), someone who is no patient
        /// of the crew, an outsider with &lt;Surgery outsiders="false"&gt;, or a dweller the crew only brings air to.
        /// </summary>
        internal static string NotOperable(Character p)
        {
            if (p == null) { return "沒有病人"; }
            if (Patients.IsPlayerPatient(p))
            {
                // Hotfix 2.22.6.1 (H1, <CareFixes playergates>): the player <Surgery players> lets the crew operate on passes here
                // (2.21.2's exception never got this far: this line stopped every player first). Off: 2.22.6, radio only.
                if (!Fixes.SurgeryPlayerGates.On || !Settings.Players) { return "是玩家（玩家不開刀，只用無線電提醒）"; }
                return OperablePlayer(p) ? null : "是玩家（要躺上病床、手術台，或已經倒下；不在家、在停滯袋裡或不是船員的不開）";
            }
            if (Config.IsManagedBot(p)) { return null; }
            if (!Patients.Outsider(p)) { return "不是我方 bot，也不是船員照顧的人"; }
            string kind = Patients.KindName(Patients.KindOf(p));
            if (!Settings.Outsiders) { return $"CWP 不替{kind}開刀（<Surgery outsiders=\"false\">）"; }
            return Patients.CareOf(p) < CareLevel.Full ? $"{kind}只照顧到送空氣、救命（dwellers），不開刀" : null;
        }

        /// <summary>
        /// A surgical drag waits for this: the heart or the breathing stopped (Neurotrauma's signs or the arrests themselves),
        /// or vanilla's oxygen below zero. "心跳停止，先就地 CPR／腎上腺素／電擊"…, or null.
        /// </summary>
        internal static string ArrestBlocks(Character p)
        {
            if (!Settings.ArrestFirst || p == null) { return null; }
            if (Resuscitation.CardiacArrest(p)) { return "心跳停止，先就地 CPR／腎上腺素／電擊"; }
            if (Resuscitation.RespiratoryArrest(p) || Triage.VitalsOf(p).Arrest) { return "呼吸停止，先就地 CPR／通氣"; }
            return p.Oxygen < 0f ? "缺氧，先就地 CPR" : null;
        }

        /// <summary>
        /// From the operating pass: a passenger or dweller down with nothing that operates on them gets the reason in the log
        /// (it was skipped without a word). False: not a candidate.
        /// </summary>
        private static bool Candidate(Character p)
        {
            if (Config.IsManagedBot(p)) { return true; }
            // Hotfix 2.22.6.1 (H1, <CareFixes playergates>): a player the crew may operate on (Surgery.Needs.OperablePlayer).
            if (Fixes.SurgeryPlayerGates.On && OperablePlayer(p)) { return true; }
            if (!Patients.Outsider(p) || !p.IsIncapacitated || !Passengers.TreatedNow(p)) { return false; }
            if (NotOperable(p) is string no)
            {
                OpNote(p, no);
                return false;
            }
            return true;
        }

        /// <summary>
        /// The live check (hotfix 2.22.6.1, H1): whether the operating pass's own gates let this patient through to the patient
        /// gate (null: they do), the pass's <see cref="Candidate"/> and <see cref="NotOperable"/>.
        /// </summary>
        internal static string PassGateProbe(Character p)
        {
            if (!Candidate(p)) { return "Candidate 擋下"; }
            return NotOperable(p) is string no ? $"NotOperable 擋下（{no}）" : null;
        }

        /// <summary>
        /// Someone of ours will operate on this patient once the bed has done its part: bots operate, the patient may be
        /// operated on, a plan exists and a medic passes the surgeon's gate now. What only waits (the bed's safe-surgery
        /// state, the drag itself) isn't asked. Null: yes; else why not (the arrival's line says it instead of "ready").
        /// </summary>
        internal static string NoSurgeon(Character p)
        {
            if (!Settings.Operate) { return "bot 不開刀（<Surgery operate=\"false\">），要玩家來開"; }
            if (!NtBridge.Present && !Capabilities.Has(Capability.Surgery)) { return "沒有 Neurotrauma（或其他手術模組）"; }
            if (NotOperable(p) is string no) { return no; }
            return NoSurgeonFor(p);
        }

        /// <summary>
        /// <see cref="NoSurgeon"/> without the patient's own gate (hotfix 2.22.6.1, H1: asked for a player before he lies on the
        /// bed, where <see cref="NotOperable"/> still says "not by a bed"): a plan exists and a medic passes the surgeon's gate.
        /// </summary>
        internal static string NoSurgeonFor(Character p)
        {
            if (!Settings.Operate) { return "bot 不開刀（<Surgery operate=\"false\">），要玩家來開"; }
            if (!NtBridge.Present && !Capabilities.Has(Capability.Surgery)) { return "沒有 Neurotrauma（或其他手術模組）"; }
            if (MedicalKnowledge.SurgeryRules == null) { return "medical.xml 沒有手術規則"; }
            var plan = PlanFor(Findings(p, Examined(p)), MedicalKnowledge.Operations, SettingOn, Settings.Procedures);
            if (plan.Empty) { return plan.Skipped.Count > 0 ? string.Join("；", plan.Skipped) : "沒有 bot 會做的術式"; }
            string best = null;
            foreach (var m in Character.CharacterList.Where(c => c != p && Config.IsManagedBot(c) && WorldState.IsCaregiver(c) && !c.IsIncapacitated))
            {
                if (SurgeonGate(m, p, plan, MedicalKnowledge.SurgeryRules, out _) is not string why) { return null; }
                best ??= $"{m.Name}：{why}";
            }
            return best ?? "沒有醫官";
        }

        /// <summary>Reasons from <see cref="PatientGate"/> that only mean "not yet" (the drag, the bed, a fight): no radio line for them.</summary>
        private static readonly string[] Passing = { "正在處理", "正在送去病床", "先送到病床旁", "在病床旁，但還沒有", "戰鬥中", "被登艦", "房間不安全", "不在病床旁，昏迷", "心跳停止", "呼吸停止" };

        /// <summary>
        /// A passenger or dweller with an operation planned can't be operated on for a reason that lasts (not one of
        /// <see cref="Passing"/>): the nearest caregiver says so once ("Roland的內出血要開刀，但…，只能先輸血撐著。").
        /// </summary>
        private static void TellNoOperation(Character p, OpPlan plan, string why)
        {
            if (Config.IsManagedBot(p) || !Patients.Outsider(p) || plan == null || plan.Empty || why == null || Passing.Any(w => why.StartsWith(w, StringComparison.Ordinal)) || !toldNoOp.Add(p)) { return; }
            bool bleeding = plan.Ops.Any(o => o.Afflictions.Any(a => Bleeds.Contains(a)));
            string what = string.Join("、", plan.Ops.Select(o => o.Name).Distinct().Take(2));
            var speaker = Character.CharacterList.Where(c => Config.IsManagedBot(c) && WorldState.IsCaregiver(c) && Speech.CanSpeak(c))
                .OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, p.WorldPosition)).FirstOrDefault() ?? Speech.Anyone();
            Log.Line($"[CWP 手術] {Patients.KindName(Patients.KindOf(p))} {p.Name} 要開刀（{plan.Names}），但做不了：{why}" +
                $"{(bleeding ? " → 只能先輸血、補液撐著" : " → 先就地處理")}{(speaker != null ? $"｜{speaker.Name} 用無線電說" : "")}", Color.Orange);
            if (speaker == null) { return; }
            string text = $"{p.DisplayName}的{what}要開刀，但{why}，{(bleeding ? "只能先輸血撐著" : "只能先就地處理")}。";
            if (text.Length > 180) { text = text.Substring(0, 179) + "…"; }
            Speech.Say(speaker, Talk.Report, Topic.Medic, text, $"cwpopnone{p.ID}", 600f, fresh: true);
        }

        /// <summary>2.22.9 review (experience-7): this outsider was already told on the radio that the operation can't be done.</summary>
        internal static bool ToldNoOperation(Character p) => p != null && toldNoOp.Contains(p);

        /// <summary>The operation started (or the patient died): a later "can't" is said again.</summary>
        private static void ForgetNoOperation(Character p) => toldNoOp.Remove(p);
    }
}
