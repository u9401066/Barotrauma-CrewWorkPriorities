using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Neurotrauma's vital signs (2.20.0): one place that says how bad a crewmate is whatever the vitality shows.
    /// Neurotrauma's organ damage, its abdominal infection and sepsis take no vitality, so in play a crewman showed 84-100 %
    /// while his heart, lungs, liver and kidneys reached 100 and he was told he was "stable, back to work", kept steering for
    /// 12 minutes, and died. Each sign has a serious and a critical strength (by affliction id), whether it gets worse by
    /// itself, from which strength it is a threat right now (acute: an arrest, a ruptured aorta) and from which only surgery
    /// helps (an organ at 100, gangrene from 15). Rising hypoxemia and rising brain damage (sampled once a second, compared
    /// with five seconds before) are acute. The classifier itself (<see cref="Classify"/>) is pure and self-tested; without
    /// Neurotrauma nothing is classified and vanilla's vitality rules stand alone.
    /// Used by: the medic's first-aid priority and target check, the casualty care (a serious patient steps back from duty
    /// and isn't sent back while it lasts), the dispatch, the helm and the turrets (no duty), the rescue gate (an arrest needs
    /// no item), the incident log and the crew's awareness of patients.
    /// </summary>
    internal static partial class Triage
    {
        /// <summary>How bad, by Neurotrauma's signs.</summary>
        internal enum Gravity { None, Serious, Critical }

        /// <summary>One vital sign: an affliction id and what its strengths mean.</summary>
        internal sealed class Sign
        {
            public string Id, Name;
            public float Serious, Critical = float.PositiveInfinity, Acute = float.PositiveInfinity, Irreversible = float.PositiveInfinity;
            /// <summary>Above this no drug helps any more, only an operation bots can do (the abdominal infection above 20: antibiotics do nothing).</summary>
            public float Operate = float.PositiveInfinity;
            /// <summary>Rising and at least this strong: acute (hypoxemia, brain damage).</summary>
            public float RisingAcute = float.PositiveInfinity;
            /// <summary>Gets worse by itself until treated (an infection, an arrest): off duty from serious on.</summary>
            public bool Grows;
            /// <summary>Breathing: a reason vanilla's "find safety" isn't about the room (hypoxia, an arrest, the lungs).</summary>
            public bool Breath;
            /// <summary>CPR or ventilation helps with nothing in hand.</summary>
            public bool Arrest;
            /// <summary>What holds it below its critical strength (Neurotrauma's needle in the chest: needlec).</summary>
            public string HeldBy = "";
            /// <summary>
            /// What holds it stops it at any strength (a tourniquet on a cut artery): held, it is neither critical nor acute.
            /// Both are on limbs, and it is held only when every limb that has it has what holds it (<see cref="HeldEverywhere"/>).
            /// </summary>
            public bool Stops;
            /// <summary>
            /// Rises with the air around (hypoxemia, and the brain damage it causes): in a room without air its rise is for
            /// diving gear and fresh air (vanilla's find safety), not for the medic, so it doesn't count as rising there.
            /// </summary>
            public bool AirDriven;
            /// <summary>Said after the number when nothing else is (what it does: "會癲癇昏迷"), and its unit (" 次").</summary>
            public string CriticalNote = "", Unit = "";
        }

        /// <summary>
        /// Not an affliction: how often the crewmate passed out with vitality left during the last <see cref="FaintSpan"/>
        /// seconds (Neurotrauma's seizures from radiation, acidosis, a stroke: ten seconds down, up again, down again).
        /// </summary>
        internal const string FaintsId = "cwp_faints";
        internal const double FaintSpan = 300.0;

        /// <summary>
        /// The signs, from Neurotrauma CS 2.0.14 (NTAfflictionsToAdd.cs, HF.OrganDamageCalc: an organ at 99 is set to 100 and
        /// never heals; NTStats: lungs at 100 or a cardiac arrest leave no available oxygen). 2.20.5, checked against 2.0.18:
        /// what bleeds a crewmate to death takes no vitality either, so blood loss and a cut artery are signs too.
        /// </summary>
        internal static readonly Sign[] Signs =
        {
            new Sign { Id = "cardiacarrest", Name = "心跳停止", Serious = 0.5f, Critical = 0.5f, Acute = 0.5f, Grows = true, Arrest = true },
            new Sign { Id = "respiratoryarrest", Name = "呼吸停止", Serious = 0.5f, Critical = 0.5f, Acute = 0.5f, Grows = true, Arrest = true, Breath = true },
            new Sign { Id = "hypoxemia", Name = "缺氧血症", Serious = 10f, Critical = 50f, Acute = 50f, RisingAcute = 15f, Breath = true, AirDriven = true },
            new Sign { Id = "neurotrauma", Name = "腦損傷", Serious = 5f, Critical = 30f, Acute = 80f, RisingAcute = 10f, AirDriven = true },
            new Sign { Id = "heartdamage", Name = "心臟損傷", Serious = 60f, Critical = 90f, Acute = 99f, Irreversible = 99f },
            new Sign { Id = "lungdamage", Name = "肺損傷", Serious = 60f, Critical = 90f, Acute = 99f, Irreversible = 99f, Breath = true },
            new Sign { Id = "liverdamage", Name = "肝損傷", Serious = 60f, Critical = 90f, Irreversible = 99f },
            new Sign { Id = "kidneydamage", Name = "腎損傷", Serious = 60f, Critical = 90f, Irreversible = 99f },
            new Sign { Id = "organdamage", Name = "器官損傷", Serious = 60f, Critical = 90f },
            new Sign { Id = "sepsis", Name = "敗血症", Serious = 0.5f, Critical = 50f, Grows = true },
            new Sign { Id = "infectedcavity", Name = "腹腔感染", Serious = 1f, Critical = 70f, Grows = true, Operate = 20f },
            new Sign { Id = "gangrene", Name = "壞疽", Serious = 10f, Irreversible = 15f },
            new Sign { Id = "pneumothorax", Name = "氣胸", Serious = 5f, Critical = 50f, Acute = 50f, Grows = true, Breath = true, HeldBy = "needlec" },
            new Sign { Id = "tamponade", Name = "心包填塞", Serious = 5f, Critical = 40f, Acute = 40f, Grows = true, HeldBy = "needlec" },
            // 2.20.5: it bleeds strength × 0.025 a second and clots 0.02 a second (blood comes back 0.1 a second): from 12 on
            // the blood loss it adds up to passes 40 (0.625 s² − 5 s + 10), at 40 it is a blood loss of 0.9 a second.
            // It was serious from 20 and acute from 50.
            new Sign { Id = "internalbleeding", Name = "內出血", Serious = 12f, Critical = 30f, Acute = 40f, Grows = true },
            new Sign { Id = "aorticrupture", Name = "主動脈破裂", Serious = 1f, Critical = 1f, Acute = 1f, Grows = true },
            // 2.20.5: the same bleeding as a ruptured aorta (Head.xml: blood loss 4 and internal bleeding 8 every 1 to 3 s).
            new Sign { Id = "carotidarterialcut", Name = "頸動脈出血", Serious = 1f, Critical = 1f, Acute = 1f, Grows = true },
            // 2.20.5: a cut artery (Extremities.xml) takes no vitality and bleeds 1.5 blood loss a second until a tourniquet
            // is on that limb: 40 in 27 s. Held by one it waits for the surgeon. Both are per limb (limbspecific, and the
            // tourniquet only stops the bleeding of its own limb): held only when every cut limb has one (HeldEverywhere).
            new Sign { Id = "arterialcut", Name = "動脈出血", Serious = 1f, Critical = 1f, Acute = 1f, Grows = true, HeldBy = "tourniqueted", Stops = true },
            // 2.20.5: blood loss takes no vitality. Blood pressure follows it (100 − loss without fluids); below 76.5 the
            // heart rate climbs to fibrillation: up to about 35 the blood comes back first (0.1 a second), from about 37 it
            // doesn't, and at 50 fibrillation is half a minute away. Rising from 35: still bleeding (acute). A donor's
            // draw is 30.
            new Sign { Id = "bloodloss", Name = "失血", Serious = 35f, Critical = 50f, RisingAcute = 35f },
            // 2.20.5: it fades by itself (1 a second from 50, the heart taking 0.5 a second meanwhile), so it doesn't
            // "grow"; it stays acute while it lasts: streptokinase only saves the heart within that minute.
            new Sign { Id = "heartattack", Name = "心肌梗塞", Serious = 1f, Critical = 1f, Acute = 1f },
            new Sign { Id = "fibrillation", Name = "心室顫動", Serious = 10f, Critical = 40f, Acute = 40f, Grows = true },
            new Sign { Id = "stroke", Name = "中風", Serious = 1f, Critical = 30f },
            // 2.20.5: above 30 every update has a 20 % chance of a respiratory arrest (above 40 also 10 % of a cardiac
            // arrest); it was critical only from 40.
            new Sign { Id = "traumaticshock", Name = "創傷性休克", Serious = 20f, Critical = 30f, Acute = 30f },
            // 2.20.1 (Neurotrauma CS 2.0.18, NTAfflictionsToAdd.cs radiationsickness): it takes no vitality and shows no icon;
            // above 25 it damages lungs, bones and every organ each second and only fades 0.02 a second, from 50 on it
            // causes seizures (ten seconds out cold, again and again). Play 12-07: five of nine at 50-132 kept working.
            new Sign { Id = "radiationsickness", Name = "輻射病", Serious = 25f, Critical = 50f, CriticalNote = "（會癲癇昏迷、持續傷肺）" },
            new Sign { Id = FaintsId, Name = "反覆昏迷", Serious = 2f, Critical = 2f, Unit = " 次" },
        };

        /// <summary>A rise of this much over the last five seconds counts as rising.</summary>
        internal const float RiseMin = 0.5f;
        private const double RiseSpan = 5.0;

        /// <summary>What the signs say about one patient.</summary>
        internal sealed class Vitals
        {
            public Gravity Level;
            /// <summary>A threat right now (an arrest, rising hypoxemia…): as urgent as passing out within the minute.</summary>
            public bool Acute;
            /// <summary>Not fit for duty: critical, or serious and getting worse.</summary>
            public bool OffDuty;
            /// <summary>Respiratory or cardiac arrest (CPR or ventilation, no item needed).</summary>
            public bool Arrest;
            /// <summary>One of the signs is about breathing (hypoxemia, arrest, lungs, pneumothorax).</summary>
            public bool Breath;
            /// <summary>"肺損傷 100（只能移植）、敗血症 12（會惡化）"…, worst first.</summary>
            public readonly List<(string Text, int Rank)> Reasons = new List<(string, int)>();
            /// <summary>The ids that are serious or worse.</summary>
            public readonly HashSet<string> Ids = new HashSet<string>();

            public bool Serious => Level >= Gravity.Serious;
            public bool Critical => Level == Gravity.Critical;
            public string Text => string.Join("、", Reasons.OrderByDescending(r => r.Rank).Select(r => r.Text).Take(4));
        }

        internal static readonly Vitals NoVitals = new Vitals();

        /// <summary>
        /// The pure rule: <paramref name="now"/> gives each id's strength (0 when absent, the strongest limb for one on a limb),
        /// <paramref name="before"/> five seconds ago (NaN: not known). <paramref name="lowAir"/>: there is no air to breathe
        /// where the patient is (the rise of hypoxemia and brain damage is then the room's, not the patient's).
        /// </summary>
        internal static Vitals Classify(Func<string, float> now, Func<string, float> before, bool lowAir = false)
        {
            var v = new Vitals();
            foreach (var s in Signs)
            {
                float x = now(s.Id);
                if (x < s.Serious || x <= 0f) { continue; }
                float b = before?.Invoke(s.Id) ?? float.NaN;
                bool rising = !float.IsNaN(b) && x - b >= RiseMin && !(lowAir && s.AirDriven);
                bool held = s.HeldBy.Length > 0 && (s.Stops || x < s.Critical) && now(s.HeldBy) > 0f;
                // What only holds a sign down does so below its critical strength (so held it never is critical here);
                // what stops it does at any strength.
                bool critical = x >= s.Critical && !held;
                bool acute = (x >= s.Acute && !held) || (rising && x >= s.RisingAcute);
                bool irreversible = x >= s.Irreversible;
                var gravity = critical || acute ? Gravity.Critical : Gravity.Serious;
                if (gravity > v.Level) { v.Level = gravity; }
                v.Acute |= acute;
                v.OffDuty |= critical || acute || rising || (s.Grows && !held);
                v.Arrest |= s.Arrest;
                v.Breath |= s.Breath;
                v.Ids.Add(s.Id);
                string note = irreversible ? "（只能動手術）" : acute ? (rising ? "（快速上升）" : "（危急）") : x > s.Operate ? "（藥沒用了，要開刀）" : rising ? "（上升中）" : held ? "（暫時壓住）"
                    : critical ? s.CriticalNote : "";
                v.Reasons.Add(($"{s.Name} {x:0}{s.Unit}{note}", (critical || acute ? 1000 : 0) + (int)Math.Min(x, 200f)));
            }
            return v;
        }

        // ---------------------------------------------------------------- live

        private const double VitalsCacheTime = 1.0;
        private static readonly Dictionary<Character, (double At, Vitals Value)> vitals = new Dictionary<Character, (double, Vitals)>();
        private static readonly Dictionary<Character, Queue<(double At, float[] Values)>> signHistory = new Dictionary<Character, Queue<(double, float[])>>();
        private static readonly Dictionary<Character, string> lastSaid = new Dictionary<Character, string>();
        private static readonly Dictionary<Character, (double At, Gravity Level)> lastSaidAt = new Dictionary<Character, (double, Gravity)>();
        /// <summary>A change that isn't worse than the last line waits this long (rising flips on and off).</summary>
        private const double SayEvery = 15.0;

        private static readonly Dictionary<Character, double> offDutyAt = new Dictionary<Character, double>();
        /// <summary>Once off duty by a sign that rises, a patient stays off this long after it last rose (while still serious).</summary>
        internal const double OffDutyHold = 90.0;

        /// <summary>Still off duty although the sign isn't rising right now. Checked by cwp:selftest.</summary>
        internal static bool StaysOff(bool serious, double sinceOff, double hold) => serious && sinceOff < hold;

        private static void ResetVitals()
        {
            offDutyAt.Clear();
            vitals.Clear();
            signHistory.Clear();
            lastSaid.Clear();
            lastSaidAt.Clear();
            faints.Clear();
            wasDown.Clear();
        }

        /// <summary>When each crewmate passed out with vitality left (the last <see cref="FaintSpan"/> seconds), and who was down a second ago.</summary>
        private static readonly Dictionary<Character, List<double>> faints = new Dictionary<Character, List<double>>();
        private static readonly HashSet<Character> wasDown = new HashSet<Character>();

        /// <summary>How often they passed out with vitality left lately (0 without the vital signs).</summary>
        internal static int Faints(Character c) => c != null && faints.TryGetValue(c, out var list) ? list.Count : 0;

        /// <summary>Counted once a second: down now, up a second ago, and not because the vitality ran out (that is vanilla's own "down").</summary>
        private static void CountFaints(Character c, double now)
        {
            bool down = c.IsIncapacitated;
            bool before = wasDown.Contains(c);
            if (down) { wasDown.Add(c); } else { wasDown.Remove(c); }
            if (faints.TryGetValue(c, out var list)) { list.RemoveAll(t => now - t > FaintSpan); }
            if (!down || before || c.Vitality <= 0f) { return; }
            if (list == null) { faints[c] = list = new List<double>(); }
            list.Add(now);
        }

        /// <summary>
        /// Out cold for some seconds by a Neurotrauma seizure and nothing else: vitality left, breathing, no arrest. It ends by
        /// itself (seizure fades 1 a second from 10), and nobody at the scene can do anything about it: not a reason to run
        /// there, and not "about to pass out" (Neurotrauma's givein marker is a paralysis at its maximum, which the forecast
        /// took for one: in play "約 5 秒後昏迷" was said 13 times about people already down for ten seconds).
        /// </summary>
        internal static bool Seizing(Character c)
        {
            if (!VitalsActive || c?.CharacterHealth == null || !c.IsIncapacitated || c.Vitality <= 0f || c.Oxygen < 50f || c.Bleeding > HeavyBleeding) { return false; }
            if (c.CharacterHealth.GetAfflictionStrengthByIdentifier(SeizureId, allowLimbAfflictions: false) <= 0.1f) { return false; }
            var v = VitalsOf(c);
            return !v.Arrest && !v.Acute;
        }

        private static readonly Identifier SeizureId = "seizure".ToIdentifier();

        /// <summary>The signs are read: the setting is on and Neurotrauma is there (without it nothing changes).</summary>
        internal static bool VitalsActive => Settings.Enabled && Settings.Vitals && Config.Enabled && NtBridge.Present;

        /// <summary>The ids read for the signs: every sign, and what holds one (the needle), built on first use.</summary>
        private static string[] sampled;

        private static string[] Sampled => sampled ??= Signs.Select(s => s.Id).Concat(Signs.Select(s => s.HeldBy).Where(h => h.Length > 0)).Distinct().ToArray();

        /// <summary>
        /// The strongest of each sampled id on them now (every limb for those on a limb). What stops a sign on a limb (the
        /// tourniquet) reads 1 only when every limb with that sign has it, else 0: one tourniquet on the left leg holds
        /// nothing on the right.
        /// </summary>
        private static float[] Sample(Character c)
        {
            var ids = Sampled;
            var values = new float[ids.Length];
            foreach (var a in c.CharacterHealth.GetAllAfflictions())
            {
                if (a.Strength <= 0f) { continue; }
                for (int i = 0; i < ids.Length; i++)
                {
                    if (a.Identifier == ids[i] && a.Strength > values[i]) { values[i] = a.Strength; }
                }
            }
            foreach (var s in Signs)
            {
                if (!s.Stops || s.HeldBy.Length == 0) { continue; }
                int at = Array.IndexOf(ids, s.HeldBy);
                if (at >= 0) { values[at] = values[at] > 0f && HeldOnLimbs(c.CharacterHealth, s) ? 1f : 0f; }
            }
            int faintsAt = Array.IndexOf(ids, FaintsId);
            if (faintsAt >= 0) { values[faintsAt] = Faints(c); }
            return values;
        }

        /// <summary>Every limb that has the sign has what holds it there (the limbs read from vanilla's limb health).</summary>
        private static bool HeldOnLimbs(CharacterHealth health, Sign s)
        {
            List<int> signed = null;
            HashSet<int> holding = null;
            foreach (var a in health.GetAllAfflictions())
            {
                if (a.Strength <= 0f) { continue; }
                if (a.Identifier == s.Id) { (signed ??= new List<int>()).Add(health.GetAfflictionLimb(a)?.HealthIndex ?? -1); }
                else if (a.Identifier == s.HeldBy) { (holding ??= new HashSet<int>()).Add(health.GetAfflictionLimb(a)?.HealthIndex ?? -1); }
            }
            return HeldEverywhere(signed, holding);
        }

        /// <summary>
        /// A sign on limbs is held only when it is on at least one limb and each of those limbs (by limb health index) also
        /// has what holds it: a tourniquet stops only its own limb's cut artery (Neurotrauma 2.0.18, Extremities.xml).
        /// Checked by cwp:selftest.
        /// </summary>
        internal static bool HeldEverywhere(IReadOnlyCollection<int> signLimbs, IReadOnlyCollection<int> holderLimbs) =>
            signLimbs != null && signLimbs.Count > 0 && holderLimbs != null && signLimbs.All(l => holderLimbs.Contains(l));

        /// <summary>From <see cref="Update"/>, once a second for every crewmate: what rising is measured against.</summary>
        private static void SampleSigns(Character c, double now)
        {
            if (!VitalsActive) { return; }
            CountFaints(c, now);
            if (!signHistory.TryGetValue(c, out var queue)) { signHistory[c] = queue = new Queue<(double, float[])>(); }
            queue.Enqueue((now, Sample(c)));
            while (queue.Count > 8) { queue.Dequeue(); }
        }

        /// <summary>Neurotrauma's signs on this crewmate, at most a second old (nothing without Neurotrauma, or in a stasis bag).</summary>
        internal static Vitals VitalsOf(Character c)
        {
            if (!VitalsActive || c == null || c.Removed || c.IsDead || c.CharacterHealth == null || !c.IsHuman) { return NoVitals; }
            double now = Timing.TotalTime;
            if (vitals.TryGetValue(c, out var known) && now - known.At < VitalsCacheTime && now >= known.At) { return known.Value; }
            if (vitals.Count > 256) { vitals.Clear(); }
            Vitals value;
            if (Held(c)) { value = NoVitals; }
            else
            {
                var current = Sample(c);
                float[] past = null;
                if (signHistory.TryGetValue(c, out var queue))
                {
                    foreach (var (at, values) in queue) { if (now - at >= RiseSpan - 0.5) { past = values; } }
                }
                value = Classify(id => Value(current, id), past == null ? null : id => Value(past, id), c.OxygenAvailable < CharacterHealth.InsufficientOxygenThreshold);
                // Off duty lasts (2.20.2): a pneumothorax held by a needle wavers between 15 and 16, and with every
                // waver the patient was sent to the medic and back to work, every 10 to 30 s for the rest of the round.
                if (value.OffDuty) { offDutyAt[c] = now; }
                else if (offDutyAt.TryGetValue(c, out double at) && StaysOff(value.Serious, now - at, OffDutyHold)) { value.OffDuty = true; }
            }
            vitals[c] = (now, value);
            return value;
        }

        /// <summary>One sampled id's strength (0 for an id that isn't sampled).</summary>
        private static float Value(float[] values, string id)
        {
            var ids = Sampled;
            for (int i = 0; i < ids.Length && i < values.Length; i++) { if (ids[i] == id) { return values[i]; } }
            return 0f;
        }

        /// <summary>One of the signs at its serious strength or more (the reports name it even when only a scanner would show it).</summary>
        internal static bool IsSign(Affliction a) =>
            VitalsActive && a != null && Signs.Any(s => a.Identifier == s.Id && a.Strength >= s.Serious && a.Strength > 0f);

        /// <summary>The sign ids Neurotrauma should define (the contract check; not CWP's own counters).</summary>
        internal static IEnumerable<string> SignIds => Signs.Where(s => s.Id != FaintsId).Select(s => s.Id).Concat(Signs.Select(s => s.HeldBy).Where(h => h.Length > 0)).Distinct();

        /// <summary>Serious or worse by Neurotrauma's signs (not in a stasis bag).</summary>
        internal static bool Serious(Character c) => VitalsOf(c).Serious;

        /// <summary>Not fit for duty by Neurotrauma's signs: critical, or serious and getting worse.</summary>
        internal static bool OffDuty(Character c) => VitalsOf(c).OffDuty;

        /// <summary>"呼吸停止、肺損傷 100（只能動手術）", or null when nothing is serious.</summary>
        internal static string SignsText(Character c) => VitalsOf(c) is Vitals v && v.Serious ? v.Text : null;

        /// <summary>
        /// Logs a crewmate's signs when they change level (once per change): "[CWP 生命徵象] X：危急（…）".
        /// </summary>
        private static void SayVitals(Character c)
        {
            var v = VitalsOf(c);
            string level = v.Critical ? "危急" : v.Serious ? "嚴重" : null;
            string key = level == null ? null : $"{level}{(v.OffDuty ? "·停工" : "")}{(v.Acute ? "·急" : "")}";
            lastSaid.TryGetValue(c, out string before);
            if (key == before) { return; }
            double now = Timing.TotalTime;
            if (lastSaidAt.TryGetValue(c, out var said) && now - said.At < SayEvery && v.Level <= said.Level) { return; }
            lastSaid[c] = key;
            lastSaidAt[c] = (now, v.Level);
            if (level == null)
            {
                if (before != null) { DebugConsole.NewMessage($"[CWP 生命徵象] {c.Name}：Neurotrauma 的徵象都退到嚴重以下", Microsoft.Xna.Framework.Color.LightGreen); }
                return;
            }
            DebugConsole.NewMessage($"[CWP 生命徵象] {c.Name}：{level}（{v.Text}；生命 {AIObjectiveRescueAll.GetVitalityFactor(c):0}%）" +
                $"{(!Patients.IsCrew(c) ? $"（{Patients.KindName(Patients.KindOf(c))}）→ 醫官要看" : v.OffDuty ? "→ 不派工作、退下來治療" : "→ 醫官要看，可以繼續工作")}{(v.Acute ? "，算急救" : "")}",
                Microsoft.Xna.Framework.Color.Orange);
        }

        private static string VitalsSummary()
        {
            if (!VitalsActive) { return Settings.Vitals ? "生命徵象：沒有 Neurotrauma" : "生命徵象：關閉"; }
            var list = Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman && Patients.Sampled(c) && Serious(c))
                .Select(c => $"{c.Name} {(VitalsOf(c).Critical ? "危急" : "嚴重")}（{VitalsOf(c).Text}）").ToList();
            return $"生命徵象：{(list.Count == 0 ? "沒有嚴重的" : string.Join("、", list))}";
        }
    }
}
