// 2.22.10.2 K5 (SPEC-2.22.10.2 §1.5, §2 K5.4, <CareFixes clinic>): the medic's advice at an outpost clinic. Docked where a clinic
// is open (OutpostClinic.Open), in calm (ShipGate.Calm: radio chatter is free only in calm, D7), every 15 s every crew member
// (players and bots alike, every life equal) is looked over: each affliction the clinic heals (MedicalClinic.IsHealable) that
// the crew knows of (MedicalKnowledge.Known) and that can't be treated aboard is named once per docking, with why and the
// clinic's price (OutpostClinic.Price): an operation that isn't urgent (a long one the bots would otherwise do in peace), an
// urgent one no bot aboard has the skill for (Surgery.Restrict at the best bot's NtBridge.SurgerySkill), an urgent one whose
// last gate missed an item none aboard has (Surgery.MissingFor), or a remedy none aboard has (MedicalKnowledge.Assess's
// Missing). What the player has already queued at the clinic (Queued) is not named. One "[CWP 醫藥] 診所：" key line per patient and
// one bot line (clinic.advice) by the best medic who can speak. Bots never spend money: the player pays or not.
// Ticked from MedicalCrafting's module (a medical supplies module; no module of its own, so the module list stays as it is).
// Ref R153: Barotrauma v1.15.40.0 (0d8280eb13) BarotraumaShared/SharedSource/GameSession/MedicalClinic.cs (IsHealable, the price, PendingHeals).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The clinic advice (2.22.10.2 K5, &lt;CareFixes clinic&gt;).</summary>
    internal static partial class OutpostClinic
    {
        /// <summary>The crew is looked over at most this often while docked at a clinic (s).</summary>
        private const double LookEvery = 15.0;
        /// <summary>At most this many patients in one bot line.</summary>
        private const int SpokenPatients = 3;

        /// <summary>The (patient, affliction) pairs named this docking (each once).</summary>
        private static readonly HashSet<(Character, Identifier)> said = new HashSet<(Character, Identifier)>();
        /// <summary>The (patient, affliction) pairs the log has called queued this docking (each once).</summary>
        private static readonly HashSet<(Character, Identifier)> queuedSaid = new HashSet<(Character, Identifier)>();
        /// <summary>Game seconds of the next look (Cadence).</summary>
        private static double next;

        /// <summary>One affliction to name: what, why it can't be treated aboard, the clinic's price.</summary>
        private readonly struct Advice
        {
            /// <summary>The affliction.</summary>
            public readonly Identifier Id;
            /// <summary>Its name.</summary>
            public readonly string Name;
            /// <summary>Why it can't be treated aboard (zh-TW, the log).</summary>
            public readonly string Why;
            /// <summary>The clinic's price for it (all its instances).</summary>
            public readonly int Price;

            /// <summary>Builds one.</summary>
            public Advice(Identifier id, string name, string why, int price)
            {
                Id = id;
                Name = name;
                Why = why;
                Price = price;
            }
        }

        /// <summary>
        /// The module's tick (MedicalCrafting's): off, not the authority or not docked at an open clinic forgets the docking's
        /// pairs; otherwise every 15 s in calm the crew is looked over and the new advice said.
        /// </summary>
        internal static void Step()
        {
            if (!Fixes.CareClinic.On || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { Forget(); return; }
            double now = Timing.TotalTime;
            if (!Cadence.Due(ref next, now, LookEvery)) { return; }
            if (!Open(out var location)) { Forget(); return; }
            if (!ShipMode.Gate(ShipGate.Calm)) { return; }
            var medic = BestMedic(out float skill);
            var lines = new List<(Character Patient, List<Advice> Items)>();
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || c.Info == null || !Patients.IsCrew(c) || HomeScope.IsDweller(c)) { continue; }
                if (!c.IsPlayer && !Config.IsManagedBot(c)) { continue; }
                var items = Consider(c, medic, skill, location);
                if (items.Count > 0) { lines.Add((c, items)); }
            }
            if (lines.Count == 0) { return; }
            foreach (var (p, items) in lines)
            {
                string what = string.Join("、", items.Select(a => $"{a.Name}（{a.Why}，約 {a.Price} 馬克）"));
                Log.Key(LogArea.Medical, $"[CWP 醫藥] 診所：{p.Name}：{what}；這裡的診所治得好，合計約 {items.Sum(a => a.Price)} 馬克（bot 不花錢，付不付由你）", Color.LightGreen);
            }
            Say(medic, lines);
        }

        /// <summary>
        /// The afflictions of <paramref name="p"/> to name now: healed by the clinic, known to the crew, not treatable aboard,
        /// not queued, not named this docking (each then marked named), grouped by affliction with the summed price.
        /// </summary>
        private static List<Advice> Consider(Character p, Character medic, float skill, Location location)
        {
            var list = new List<Advice>();
            var health = p.CharacterHealth;
            if (health == null) { return list; }
            bool scans = Surgery.Examined(p) || (medic != null && MedicalKnowledge.HasScanner(medic));
            var prices = new Dictionary<Identifier, (Affliction First, int Price)>();
            foreach (var a in health.GetAllAfflictions())
            {
                if (!Heals(a) || !MedicalKnowledge.Known(a, scans, p)) { continue; }
                bool first = !prices.TryGetValue(a.Identifier, out var known);
                int price = Price(a, first, location);
                prices[a.Identifier] = first ? (a, price) : (known.First, known.Price + price);
            }
            if (prices.Count == 0) { return list; }
            var why = Reasons(p, medic, skill, scans, prices.Keys);
            foreach (var (id, (a, price)) in prices)
            {
                if (!why.TryGetValue(id, out string reason) || said.Contains((p, id))) { continue; }
                if (Queued(p, id))
                {
                    if (queuedSaid.Add((p, id))) { Log.Detail(LogArea.Medical, $"[CWP 醫藥] 診所：{p.Name} 的 {a.Prefab.Name.Value} 已在診所排了，不再建議", Color.LightBlue); }
                    continue;
                }
                said.Add((p, id));
                list.Add(new Advice(id, a.Prefab.Name.Value, reason, price));
            }
            return list;
        }

        /// <summary>
        /// Why each of <paramref name="ids"/> can't be treated aboard (absent: it can, or nothing says it can't): the operation
        /// the planner would do for it (not urgent; or urgent with too little skill aboard or an item none aboard has at its last
        /// gate), else the remedy none aboard has (the best medic's assessment).
        /// </summary>
        private static Dictionary<Identifier, string> Reasons(Character p, Character medic, float skill, bool scans, ICollection<Identifier> ids)
        {
            var reasons = new Dictionary<Identifier, string>();
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules != null && Capabilities.Has(Capability.Surgery))
            {
                var plan = Surgery.PlanFor(Surgery.Findings(p, scans), MedicalKnowledge.Operations, SettingOn, Surgery.Settings.Procedures);
                var able = Surgery.Restrict(plan, rules, skill, _ => true, Surgery.Settings.SkillOpen, Surgery.Settings.SkillDeep);
                var missing = new List<Identifier>();
                Surgery.MissingFor(p, missing);
                foreach (var op in plan.Ops)
                {
                    string why = !op.Urgent ? $"要開不急又很久的刀：{op.Name}"
                        : !able.Ops.Contains(op) ? $"{op.Name}，船上 bot 的手術技能不夠"
                        : missing.Count > 0 ? $"{op.Name}，船上兩側都沒有 {string.Join("、", missing.Select(Surgery.ItemName))}" : null;
                    if (why == null) { continue; }
                    foreach (var id in op.Afflictions)
                    {
                        if (ids.Contains(id) && !reasons.ContainsKey(id)) { reasons[id] = why; }
                    }
                }
            }
            if (medic == null) { return reasons; }
            foreach (var f in MedicalKnowledge.Assess(p, medic))
            {
                var id = f.Affliction?.Identifier ?? Identifier.Empty;
                if (!ids.Contains(id) || reasons.ContainsKey(id) || !f.Item.IsEmpty || f.Watched || f.Missing.Count == 0) { continue; }
                reasons[id] = $"船上沒有 {string.Join("、", f.Missing.Select(Surgery.ItemName))}";
            }
            return reasons;
        }

        /// <summary>A Neurotrauma setting is on (an operation with unless="…" isn't done then; as the operation planner asks).</summary>
        private static bool SettingOn(string key) => NtBridge.Setting(key) is bool on && on;

        /// <summary>
        /// The medic who advises (the caregiver able and speaking with the best medical skill, else any managed bot that can
        /// speak) and the best surgery skill among the managed bots able to work (who could operate aboard).
        /// </summary>
        private static Character BestMedic(out float skill)
        {
            skill = 0f;
            Character best = null;
            float bestMedical = float.NegativeInfinity;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.IsDead || c.Removed || c.IsIncapacitated || !WorldState.IsAvailable(c)) { continue; }
                skill = Math.Max(skill, NtBridge.SurgerySkill(c));
                if (!Speech.CanSpeak(c)) { continue; }
                float medical = c.GetSkillLevel(Tags.MedicalSkill) + (WorldState.IsCaregiver(c) ? 1000f : 0f);
                if (medical > bestMedical) { (best, bestMedical) = (c, medical); }
            }
            return best;
        }

        /// <summary>
        /// The bot line clinic.advice (Report, the medic's topic): up to 3 patients "[patient]：[what]" and the total price,
        /// by <paramref name="medic"/> (else whoever can speak). Never more than advice.
        /// </summary>
        private static void Say(Character medic, List<(Character Patient, List<Advice> Items)> lines)
        {
            string items = "";
            int total = 0, shown = 0;
            foreach (var (p, advice) in lines)
            {
                total += advice.Sum(a => a.Price);
                if (shown >= SpokenPatients) { continue; }
                string what = string.Join("/", advice.Select(a => a.Name));
                string piece = Lines.Get("clinic.advice.item", "[patient]的[what]", ("patient", p.Name), ("what", what));
                items = shown == 0 ? piece : Lines.Get("list.join", "[a]、[b]", ("a", items), ("b", piece));
                shown++;
            }
            var speaker = medic ?? Speech.Anyone();
            if (speaker == null || shown == 0) { return; }
            string text = Lines.Get("clinic.advice", "[items]船上治不了，這裡的診所治得好，約 [price] 馬克。付不付由你，我們不花錢。", ("items", items), ("price", total.ToString()));
            Speech.Say(speaker, Talk.Report, Topic.Medic, text, "cwpclinic", 60f, crew: true);
        }

        /// <summary>Left the clinic (or switched off): the next docking names everything again.</summary>
        private static void Forget()
        {
            if (said.Count > 0) { said.Clear(); }
            if (queuedSaid.Count > 0) { queuedSaid.Clear(); }
        }

        /// <summary>Round start: nothing named, the first look at once.</summary>
        internal static void Reset()
        {
            said.Clear();
            queuedSaid.Clear();
            next = 0;
        }
    }
}
