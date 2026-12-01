using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 傷勢預測 (triage): how long until a patient passes out or dies if nobody treats them. Vanilla scores a patient by
    /// vitality, bleeding, oxygen, poison and the next ten seconds, but the score stops at 0: two people who are down
    /// look the same whether they have ten seconds or two minutes left, and the nearer one goes first.
    /// Two estimates, the earlier one counts:
    /// - vanilla's own rules run ahead second by second on the numbers alone: bleeding into blood loss, hypoxia (also
    ///   from passing out), every affliction's growth or recovery, what it causes in turn (a poison's hypoxia; not its
    ///   conditional effects) and the medicine still working;
    /// - the vitality really measured over the last seconds, for what those rules don't show (mods, scripted effects):
    ///   only while it falls three times in a row, so one hit isn't taken for a trend, and only the part of the fall
    ///   the rules don't explain is added to them (blood loss slows down by itself: carrying the fall on as it is
    ///   said "70 s" for someone who had 140). The idea of watching the
    ///   vitality comes from the HealthTimer mod (3842136273); none of its code is used.
    /// Passing out: vitality 0. Death: the character's minimum vitality (minus its maximum for anyone with a job).
    /// </summary>
    internal static class Triage
    {
        /// <summary>&lt;Triage&gt;: patients are ranked by how long they have left.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Passing out within this many seconds is urgent whatever the vitality now.</summary>
            public static float Soon = 60f;
            /// <summary>How far ahead the forecast looks; dying within it goes before everything that isn't.</summary>
            public static float Horizon = 180f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Soon = r.Float("soon", 60f, 10f, 300f);
                Horizon = r.Float("horizon", 180f, 60f, 600f);
            }
        }

        /// <summary>Bleeding this hard is treated as badly hurt, whoever it is.</summary>
        internal const float HeavyBleeding = 10f;
        /// <summary>So hard that a bot stops its work to get care.</summary>
        internal const float SevereBleeding = 20f;

        private const double CacheTime = 1.0;
        private const double SampleInterval = 1.0;
        private const float TrendStart = 0.15f;
        private const float EarlySpan = 3f;
        private const double CallInterval = 60.0;

        internal sealed class Outlook
        {
            /// <summary>Seconds; infinite when not within the horizon.</summary>
            public double Unconscious = double.PositiveInfinity;
            public double Death = double.PositiveInfinity;
            /// <summary>What takes the most vitality until then.</summary>
            public string Cause = "";
            public bool Trend;
            internal double At;

            public bool Stable => double.IsInfinity(Unconscious) && double.IsInfinity(Death);
        }

        private sealed class Track
        {
            public readonly Queue<float> Samples = new Queue<float>();
            public double Next;
        }

        private struct Part
        {
            public Affliction Affliction;
            public float Strength;
            /// <summary>Vitality per point on this limb, relative to the whole body.</summary>
            public float Factor;
            /// <summary>Change each second from medicine (or poison) still working, and for how long.</summary>
            public List<(float Rate, float Left)> Doses;
            public bool Bleeds;
            public float Resist;
            public bool Oxygen;
            public bool Blood;
        }

        private static readonly Outlook Fine = new Outlook();
        private static readonly Dictionary<Character, Outlook> outlooks = new Dictionary<Character, Outlook>();
        private static readonly Dictionary<Character, Track> tracks = new Dictionary<Character, Track>();
        private static readonly Dictionary<Character, double> called = new Dictionary<Character, double>();
        private static readonly List<Part> parts = new List<Part>();
        private static double nextUpdate;
        private static int urgentCalls;

        public static void Reset()
        {
            outlooks.Clear();
            tracks.Clear();
            called.Clear();
            parts.Clear();
            nextUpdate = 0.0;
            urgentCalls = 0;
        }

        // ---------------------------------------------------------------- asking

        /// <summary>The forecast, at most a second old.</summary>
        internal static Outlook Of(Character c)
        {
            if (!Settings.Enabled || c == null || c.Removed || c.IsDead || c.GodMode || c.CharacterHealth == null || c.CharacterHealth.Unkillable) { return Fine; }
            double now = Timing.TotalTime;
            if (outlooks.TryGetValue(c, out var known) && now - known.At < CacheTime) { return known; }
            if (outlooks.Count > 256) { outlooks.Clear(); }
            var outlook = Forecast(c);
            outlook.At = now;
            return outlooks[c] = outlook;
        }

        /// <summary>Passing out soon, or down and dying: goes before wounds that can wait.</summary>
        internal static bool Urgent(Character c)
        {
            var o = Of(c);
            return o.Death < Settings.Horizon || o.Unconscious < Settings.Soon;
        }

        /// <summary>Down, badly hurt, bleeding hard or about to pass out.</summary>
        internal static bool Critical(Character c) =>
            c.IsIncapacitated || c.Bleeding > HeavyBleeding || AIObjectiveRescueAll.GetVitalityFactor(c) < Patches.CriticalVitality || Urgent(c);

        /// <summary>
        /// Who first: the smaller number. Dying: the seconds left. Then passing out, then the rest by their vitality now.
        /// </summary>
        internal static double Rank(Character c)
        {
            var o = Of(c);
            if (o.Death < Settings.Horizon) { return o.Death; }
            if (o.Unconscious < Settings.Horizon) { return Settings.Horizon + o.Unconscious; }
            return Settings.Horizon * 2 + AIObjectiveRescueAll.GetVitalityFactor(c);
        }

        /// <summary>"約 35 秒後昏迷（失血）", or null when stable.</summary>
        internal static string Describe(Character c)
        {
            var o = Of(c);
            string cause = o.Cause.Length > 0 ? $"（{o.Cause}）" : "";
            if (!c.IsUnconscious && o.Unconscious < Settings.Horizon) { return $"約 {Time(o.Unconscious)}後昏迷{cause}"; }
            return o.Death < Settings.Horizon ? $"約 {Time(o.Death)}後死亡{cause}" : null;
        }

        private static string Time(double seconds) => seconds < 90.0 ? $"{Math.Max(Math.Round(seconds / 5.0) * 5.0, 5.0):0} 秒" : $"{seconds / 60.0:0.#} 分鐘";

        // ---------------------------------------------------------------- the forecast

        private static Outlook Forecast(Character c)
        {
            var health = c.CharacterHealth;
            var result = new Outlook();
            parts.Clear();
            float other = 0f;
            foreach (var pair in health.afflictions)
            {
                var affliction = pair.Key;
                if (affliction.Strength <= 0f) { continue; }
                var limb = pair.Value;
                var type = LimbType.None;
                if (limb != null)
                {
                    foreach (var l in c.AnimController.Limbs)
                    {
                        if (health.GetMatchingLimbHealth(l) == limb) { type = l.type; break; }
                    }
                }
                float now = affliction.GetVitalityDecrease(health);
                float withLimb = health.GetVitalityDecreaseWithVitalityMultipliers(affliction, affliction.Strength);
                var part = new Part
                {
                    Affliction = affliction,
                    Strength = affliction.Strength,
                    Factor = now > 0.001f ? withLimb / now : 1f,
                    Resist = health.GetResistance(affliction.Prefab, type),
                    Bleeds = affliction is AfflictionBleeding,
                    Oxygen = affliction == health.oxygenLowAffliction,
                    Blood = affliction == health.BloodlossAffliction
                };
                if (part.Bleeds) { part.Resist = health.GetResistance(health.BloodlossAffliction.Prefab, type); }
                part.Doses = Doses(c, affliction);
                parts.Add(part);
            }
            // Both start at nothing and grow from something else.
            Add(health, health.BloodlossAffliction, p => p.Blood, blood: true);
            if (c.NeedsOxygen) { Add(health, health.oxygenLowAffliction, p => p.Oxygen, blood: false); }

            float vitality = Vitality(health, null);
            // What its numbers don't explain (a mod's own vitality, say) stays as it is.
            other = health.VitalityDisregardingDeath - vitality;
            float oxygenResist = health.GetResistance(health.oxygenLowAffliction.Prefab, LimbType.None);
            float hold = 1f + c.GetStatValue(StatTypes.HoldBreathMultiplier);
            float recovery = 1f / (1f + c.GetStatValue(StatTypes.DebuffDurationMultiplier));
            float min = health.MinVitality;
            var start = parts.ToList();
            float own = Run(0f);
            // Falling faster than that explains: the rest on top of it.
            if (Slope(c) is float slope && slope < own - Math.Max(TrendStart * 2f, -own * 0.25f))
            {
                parts.Clear();
                parts.AddRange(start);
                result = new Outlook { Trend = true };
                Run(slope - own);
            }
            return result;

            // Runs the numbers ahead with so much more lost each second; how fast they fall over the first seconds.
            float Run(float extra)
            {
                bool down = c.IsUnconscious;
                float begin = health.VitalityDisregardingDeath, early = 0f;
                var loss = new Dictionary<Affliction, float>();
                var caused = new Dictionary<AfflictionPrefab, float>();
                if (begin <= 0f) { result.Unconscious = 0.0; }
                float step = 1f;
                for (float t = step; t <= Settings.Horizon && double.IsInfinity(result.Death); t += step)
                {
                    if (t > 60f) { step = 3f; }
                    float blood = 0f;
                    for (int i = 0; i < parts.Count; i++) { if (parts[i].Bleeds) { blood += parts[i].Strength * (1f - parts[i].Resist) / 60f; } }
                    Causes(health, caused);
                    for (int i = 0; i < parts.Count; i++)
                    {
                        var p = parts[i];
                        float rate = 0f;
                        if (p.Oxygen)
                        {
                            // Strength is the missing oxygen. CPR, a mask or air turn it round: nobody helps in this forecast.
                            rate = down ? Math.Max(0.1f, 1f - oxygenResist)
                                : c.OxygenAvailable < CharacterHealth.InsufficientOxygenThreshold ? 5f * (1f - oxygenResist) / Math.Max(hold, 0.1f)
                                : -10f * (1f + oxygenResist);
                        }
                        else
                        {
                            var effect = p.Affliction.Prefab.GetActiveEffect(p.Strength);
                            float change = effect?.StrengthChange ?? 0f;
                            rate = change < 0f ? change * p.Affliction.StrengthDiminishMultiplier.Value * recovery : change * (1f - p.Resist);
                            if (p.Blood) { rate += blood; }
                        }
                        if (caused.Count > 0 && caused.TryGetValue(p.Affliction.Prefab, out float more))
                        {
                            // One of them on several limbs: vanilla adds it to one.
                            caused.Remove(p.Affliction.Prefab);
                            rate += more;
                        }
                        if (p.Doses != null)
                        {
                            foreach (var dose in p.Doses) { if (dose.Left > t - step) { rate += dose.Rate; } }
                        }
                        float max = p.Oxygen ? 200f : p.Affliction.Prefab.MaxStrength;
                        p.Strength = MathHelper.Clamp(p.Strength + rate * step, 0f, max);
                        parts[i] = p;
                    }
                    vitality = Vitality(health, loss) + other + extra * t;
                    if (t <= EarlySpan) { early = (vitality - begin) / t; }
                    if (double.IsInfinity(result.Unconscious) && vitality <= 0f)
                    {
                        result.Unconscious = t;
                        result.Cause = Worst(loss);
                        down = true;
                    }
                    if (vitality <= min)
                    {
                        result.Death = t;
                        if (result.Cause.Length == 0) { result.Cause = Worst(loss); }
                    }
                }
                if (result.Cause.Length == 0 && result.Unconscious == 0.0) { result.Cause = Worst(loss); }
                return early;
            }
        }

        /// <summary>
        /// What the afflictions at their current stage add each second (a poison's hypoxia or organ damage), with the
        /// resistance to that. Effects with conditions or a fixed value aren't counted.
        /// </summary>
        private static void Causes(CharacterHealth health, Dictionary<AfflictionPrefab, float> caused)
        {
            caused.Clear();
            for (int i = 0; i < parts.Count; i++)
            {
                var effect = parts[i].Affliction.Prefab.GetActiveEffect(parts[i].Strength);
                if (effect == null || parts[i].Strength <= 0f || effect.StatusEffects.IsDefaultOrEmpty) { continue; }
                foreach (var status in effect.StatusEffects)
                {
                    if (status.HasConditions || status.setValue || status.Duration > 0f || !status.HasTargetType(StatusEffect.TargetType.Character)) { continue; }
                    // Every frame by its length, or a whole dose every interval.
                    float times = !status.disableDeltaTime ? (status.Interval > 0f ? 0f : 1f) : status.Interval > 0f ? 1f / status.Interval : 0f;
                    if (times <= 0f) { continue; }
                    float scale = times * (status.multiplyAfflictionsByMaxVitality ? health.MaxVitality / 100f : 1f) * (100f / health.MaxVitality);
                    foreach (var a in status.Afflictions)
                    {
                        if (a?.Prefab == null || a.Strength <= 0f) { continue; }
                        caused.TryGetValue(a.Prefab, out float sum);
                        caused[a.Prefab] = sum + a.Strength * a.Probability * scale * (1f - health.GetResistance(a.Prefab, LimbType.None));
                    }
                }
            }
            if (caused.Count == 0) { return; }
            foreach (var prefab in caused.Keys)
            {
                if (parts.Any(p => p.Affliction.Prefab == prefab)) { continue; }
                parts.Add(new Part { Affliction = prefab.Instantiate(0f), Factor = 1f, Resist = health.GetResistance(prefab, LimbType.None) });
            }
        }

        private static void Add(CharacterHealth health, Affliction affliction, Func<Part, bool> there, bool blood)
        {
            if (affliction == null || parts.Any(there)) { return; }
            parts.Add(new Part { Affliction = affliction, Strength = affliction.Strength, Factor = 1f, Blood = blood, Oxygen = !blood });
        }

        /// <summary>Vitality at the strengths reached so far, by vanilla's own stages.</summary>
        private static float Vitality(CharacterHealth health, Dictionary<Affliction, float> loss)
        {
            float vitality = health.MaxVitality;
            foreach (var p in parts)
            {
                var prefab = p.Affliction.Prefab;
                if (p.Strength < prefab.ActivationThreshold) { continue; }
                float strength = Math.Min(p.Strength, prefab.MaxStrength);
                var effect = prefab.GetActiveEffect(strength);
                if (effect == null || effect.MaxStrength - effect.MinStrength <= 0f) { continue; }
                float decrease = MathHelper.Lerp(effect.MinVitalityDecrease, effect.MaxVitalityDecrease, effect.GetStrengthFactor(strength));
                if (effect.MultiplyByMaxVitality) { decrease *= health.MaxVitality; }
                decrease *= p.Factor;
                vitality -= decrease;
                if (loss != null) { loss[p.Affliction] = decrease; }
            }
            return vitality;
        }

        private static string Worst(Dictionary<Affliction, float> loss) =>
            loss.Count == 0 ? "" : loss.OrderByDescending(p => p.Value).First().Key.Prefab.Name.Value;

        /// <summary>What medicine (or poison) that keeps working does to the affliction each second, as vanilla adds it up.</summary>
        private static List<(float, float)> Doses(Character c, Affliction affliction)
        {
            List<(float, float)> doses = null;
            foreach (var duration in StatusEffect.DurationList)
            {
                if (!duration.Targets.Any(t => t == c)) { continue; }
                foreach (var a in duration.Parent.Afflictions)
                {
                    if (a.Prefab == affliction.Prefab) { (doses ??= new List<(float, float)>()).Add((a.Strength, duration.Timer)); }
                }
                foreach (var (id, amount) in duration.Parent.ReduceAffliction)
                {
                    if (id == affliction.Identifier || id == affliction.Prefab.AfflictionType) { (doses ??= new List<(float, float)>()).Add((-amount, duration.Timer)); }
                }
            }
            return doses;
        }

        /// <summary>Vitality per second while it keeps falling: the middle one of the last three changes, all of them down. Null: not falling.</summary>
        private static float? Slope(Character c)
        {
            if (!tracks.TryGetValue(c, out var track) || track.Samples.Count < 4) { return null; }
            var s = track.Samples.ToArray();
            int n = s.Length;
            float a = s[n - 1] - s[n - 2], b = s[n - 2] - s[n - 3], d = s[n - 3] - s[n - 4];
            if (a >= -TrendStart || b >= -TrendStart || d >= -TrendStart) { return null; }
            return Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), d));
        }

        // ---------------------------------------------------------------- watching the crew

        /// <summary>From the per-bot tick; does its work once a second for the whole crew (players included).</summary>
        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + SampleInterval;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || !c.IsOnPlayerTeam)
                {
                    tracks.Remove(c);
                    continue;
                }
                if (!tracks.TryGetValue(c, out var track)) { tracks[c] = track = new Track(); }
                track.Samples.Enqueue(c.CharacterHealth.VitalityDisregardingDeath);
                while (track.Samples.Count > 6) { track.Samples.Dequeue(); }
                CallOut(c, now);
            }
            foreach (var c in tracks.Keys.Where(c => c.Removed || c.IsDead).ToList()) { tracks.Remove(c); }
        }

        /// <summary>
        /// Someone about to pass out (or down and dying) whom the crew knows about: whoever treats them says how long
        /// there is, once a minute for each patient.
        /// </summary>
        private static void CallOut(Character patient, double now)
        {
            if (called.TryGetValue(patient, out double last) && now - last < CallInterval) { return; }
            if (!Urgent(patient) || Describe(patient) is not string text) { return; }
            var caregiver = Character.CharacterList.FirstOrDefault(m => m != patient && Config.IsManagedBot(m) && !m.IsIncapacitated &&
                m.AIController is HumanAIController ai && (WorldState.RescueTarget(ai) == patient || Escort.Of(m)?.Treating == patient));
            if (caregiver == null) { return; }
            called[patient] = now;
            urgentCalls++;
            DebugConsole.NewMessage($"[CWP 傷勢] {patient.Name}：{text}{(Of(patient).Trend ? "，依最近的生命變化推算" : "")}｜{caregiver.Name} 正在處理", Color.Orange);
            Speech.Say(caregiver, Talk.Alert, Topic.Medic, $"{patient.DisplayName}撐不了多久，{text}，我先處理！", $"cwptriage{patient.ID}", 60f, fresh: true);
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "傷勢預測：關閉"; }
            var hurt = Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman && c.IsOnPlayerTeam && Describe(c) != null)
                .OrderBy(Rank).Select(c => $"{c.Name} {Describe(c)}").ToList();
            return $"傷勢預測：{(hurt.Count == 0 ? "都穩定" : string.Join("、", hurt))}（提醒 {urgentCalls} 次）";
        }
    }
}
