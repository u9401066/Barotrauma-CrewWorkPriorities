// 2.23.0 K5 (SPEC-2.23.0 §5): the patient's word before the crew cuts a conscious player open. <Consent mode="lie"> (default)
// is 2.22.10.2: being by the bed or operating table (lying or standing, Surgery.PlayerWaits) is the agreement. Neurotrauma's
// gates are untouched and come first (Ref R164: a bed or table within 200 px; Ref R252: a painkiller or unconsciousness for
// every cut, so an awake patient always has the first), and moving away still ends the operation, closed up first.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Consent (2.23.0, &lt;Consent mode&gt;): "ask": a conscious player is asked before each operation and only his own "!開刀"
    /// lets it start; the answer holds for a few minutes and only for the operations named. "critical": the same, but no
    /// question while his death clock runs. Someone unconscious can't answer and is operated on as before (paralysed but
    /// awake he is asked), and an operation already begun is always finished or closed.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>A question is open this long, a yes holds this long, a no this long (s).</summary>
        private const double ConsentAsk = 120.0, ConsentYes = 240.0, ConsentNo = 600.0;

        /// <summary>&lt;Consent mode&gt;: "lie", "ask" or "critical".</summary>
        internal static string ConsentMode { get; private set; } = "lie";

        /// <summary>The question to each player.</summary>
        private static readonly Dictionary<Character, PlayerQuestion> consents = new Dictionary<Character, PlayerQuestion>();

        /// <summary>Reads &lt;Consent&gt;.</summary>
        private static void LoadConsent(SectionReader r) => ConsentMode = r.Choice("mode", "lie", "lie", "ask", "critical");

        /// <summary>
        /// Why the operation must wait for the patient's word (null: it needn't). Asks him when there is no open question about
        /// exactly this plan, an old one expired, or the plan changed since.
        /// </summary>
        private static string ConsentGate(Character p, OpPlan plan, double now, bool ask)
        {
            if (ConsentMode == "lie" || !Patients.IsPlayerPatient(p) || OutCold(p)) { return null; }
            if (ConsentMode == "critical" && !double.IsPositiveInfinity(Triage.Of(p).Death)) { return null; }
            if (!Fixes.Requests.On)
            {
                // His word can't be read, and no word is no yes.
                if (ask) { TellNoChat(p); }
                return "要先問他，但聊天要求關著（<HomeFixes requests>），醒著不開";
            }
            string subject = ConsentSubject(plan);
            consents.TryGetValue(p, out var q);
            if (Covers(q, subject)) { subject = q.Subject; }
            switch (q?.State(subject, now, ConsentAsk, ConsentYes, ConsentNo) ?? QuestionState.None)
            {
                case QuestionState.Yes: return null;
                case QuestionState.No: return "玩家說不開刀";
                case QuestionState.Waiting: return "等玩家同意（!開刀）";
            }
            if (ask) { AskConsent(p, plan, subject, now); }
            return "等玩家同意（!開刀）";
        }

        /// <summary>
        /// Out cold, so nobody can ask him: vitality 0, or Neurotrauma's unconsciousness as its own surgery gate tests it (from
        /// 0.1; Ref R252). Not vanilla's IsIncapacitated: a player paralysed by a spinal injury (Neurotrauma's givein) lies
        /// there awake, is asked, and can still type.
        /// </summary>
        private static bool OutCold(Character p) => p.IsUnconscious || MedicalKnowledge.Strongest(p, Unconsciousness) >= 0.1f;

        /// <summary>He is awake and must be asked, but no chat is read: said to him at most every 10 minutes.</summary>
        private static void TellNoChat(Character p)
        {
            if (NearestBot(p) is not Character speaker) { return; }
            Speech.Say(speaker, Talk.Help, Topic.Medic, Lines.Get("consent.nochat", "[player]，開刀前要先問你，但聊天要求關著、收不到你的回答，所以你醒著時不開刀。", ("player", p.DisplayName)), $"cwpconsentnochat{p.ID}", 600f);
        }

        /// <summary>The operations, each with its limb, as one signature: an operation or a limb added asks again.</summary>
        private static string ConsentSubject(OpPlan plan) =>
            string.Join(";", plan.Limbs.SelectMany(l => l.Ops.Select(o => $"{l.Limb}:{o.Id}")).Distinct().OrderBy(s => s, StringComparer.Ordinal));

        /// <summary>What he was asked about includes everything of <paramref name="subject"/> (less than agreed is still agreed).</summary>
        private static bool Covers(PlayerQuestion q, string subject)
        {
            if (q == null || q.Subject.Length == 0) { return false; }
            var asked = new HashSet<string>(q.Subject.Split(';'), StringComparer.Ordinal);
            return subject.Split(';').All(asked.Contains);
        }

        /// <summary>The surgeon (else the nearest crew member) asks him; privately too, so the question isn't lost in the chat.</summary>
        private static void AskConsent(Character p, OpPlan plan, string subject, double now)
        {
            if (!consents.TryGetValue(p, out var q)) { consents[p] = q = new PlayerQuestion(); }
            q.Ask(subject, now);
            var surgeon = SurgeonFor(p);
            var speaker = surgeon != null && Speech.CanSpeak(surgeon) ? surgeon : NearestBot(p);
            string what = ConsentWords(p, plan);
            string text = Lines.Get("consent.ask", "[player]，要替你開刀處理[what]，可以嗎？會先給止痛藥，開的時候別離開病床旁。同意打 !開刀，不要打 !不開刀。", ("player", p.DisplayName), ("what", what));
            bool said = speaker != null && Speech.Say(speaker, Talk.Help, Topic.Medic, text, $"cwpconsent{p.ID}", 0f);
            // Single player has no client to write to: the console, where it is answered too.
            if (!Compat.DirectMessage(Compat.ClientOf(p), text) && !said) { Journal.Note("手術", text, always: true); }
            Log.Key(LogArea.Medical, $"[CWP 手術] 問 {p.Name} 同不同意開刀：{plan.Names}（{ConsentAsk / 60:0} 分鐘內有效{(said ? $"，{speaker.Name} 問的" : "，私訊")}）", Microsoft.Xna.Framework.Color.LightBlue);
        }

        /// <summary>What the operations treat, by the afflictions' names in the game (the operations' own names are Traditional Chinese: the console's).</summary>
        private static string ConsentWords(Character p, OpPlan plan)
        {
            string words = "";
            var seen = new HashSet<Identifier>();
            foreach (var id in plan.Ops.SelectMany(o => o.Afflictions))
            {
                if (!seen.Add(id) || MedicalKnowledge.Strongest(p, id) <= 0f || !AfflictionPrefab.Prefabs.TryGet(id, out var a)) { continue; }
                words = words.Length == 0 ? a.Name.Value : Lines.Get("list.join", "[a]、[b]", ("a", words), ("b", a.Name.Value));
            }
            return words.Length > 0 ? words : plan.Names;
        }

        /// <summary>This player has an open question about an operation.</summary>
        internal static bool ConsentAsked(Character p, double now) =>
            ConsentMode != "lie" && p != null && consents.TryGetValue(p, out var q) && q.State(q.Subject, now, ConsentAsk, 0.0, 0.0) == QuestionState.Waiting;

        /// <summary>
        /// "!開刀" / "!不開刀": the answer to say. Only the patient's own word counts, and only about what he was asked; without
        /// an open question he is asked (or told why there is nothing to agree to), never cut open.
        /// </summary>
        internal static string Consent(Character p, bool yes, double now)
        {
            if (!Settings.Operate || !SurgeryJobs.On || !Capabilities.Has(Capability.Surgery)) { return Lines.Get("consent.nosurgery", "現在 bot 不開刀。"); }
            if (Operating(p)) { return Lines.Get("consent.running", "已經在開刀了。要停就離開病床旁，會先縫好。"); }
            // The same plan the operating pass would want (TryStart), so the answer is about what would really be done.
            var plan = ClinicQueued(p, UrgentOnly(p, PlanFor(Findings(p, Examined(p)), MedicalKnowledge.Operations, SettingOn, Settings.Procedures), out _));
            if (plan.Empty)
            {
                consents.Remove(p);
                return Lines.Get("consent.noneed", "你現在沒有要開的刀。");
            }
            string subject = ConsentSubject(plan);
            consents.TryGetValue(p, out var q);
            if (Covers(q, subject)) { subject = q.Subject; }
            if (q == null || !q.Answer(yes, subject, now, ConsentAsk))
            {
                // A yes that still holds can be taken back, and a no turned into a yes only by a new question.
                if (!yes)
                {
                    (consents[p] = q ?? new PlayerQuestion()).Ask(subject, now);
                    consents[p].Answer(false, subject, now, ConsentAsk);
                    return ConsentRefused(p, plan);
                }
                // Said twice: the yes he gave holds, he isn't asked again.
                if (q != null && Covers(q, subject) && q.State(q.Subject, now, ConsentAsk, ConsentYes, ConsentNo) == QuestionState.Yes) { return ConsentGiven(p); }
                AskConsent(p, plan, subject, now);
                return Lines.Get("consent.again", "先看一下要開什麼刀（剛才問你的那句），同意的話再打一次 !開刀。");
            }
            if (!yes) { return ConsentRefused(p, plan); }
            opCooldowns.Remove(p);
            nextOperate = 0;
            Log.Key(LogArea.Medical, $"[CWP 手術] {p.Name} 同意開刀：{plan.Names}（{ConsentYes / 60:0} 分鐘內、只算這次）", Microsoft.Xna.Framework.Color.LightGreen);
            return ConsentGiven(p);
        }

        /// <summary>The answer to a yes: stay, or come to a bed.</summary>
        private static string ConsentGiven(Character p) =>
            InZone(p) ? Lines.Get("consent.yes", "收到，留在病床旁，有空的醫官會來開刀。走開就會停。")
                : Lines.Get("consent.yes.bed", "收到，請在 [min] 分鐘內到病床或手術台旁，醫官會在那裡開刀。", ("min", $"{ConsentYes / 60:0}"));

        /// <summary>He said no: said in the console, and the answer to him.</summary>
        private static string ConsentRefused(Character p, OpPlan plan)
        {
            wants.Remove(p);
            Log.Key(LogArea.Medical, $"[CWP 手術] {p.Name} 不要開刀：{plan.Names}（{ConsentNo / 60:0} 分鐘內不再問）", Microsoft.Xna.Framework.Color.Orange);
            return Lines.Get("consent.no", "好，不開。改變主意隨時打 !開刀；昏倒了還是會救你。");
        }

        /// <summary>The operation he agreed to began: the word is used up (the next one is asked again).</summary>
        private static void ConsentUsed(Character p) => consents.Remove(p);

        /// <summary>Round start: no questions.</summary>
        private static void ResetConsent() => consents.Clear();
    }
}
