using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The forecast itself: vanilla's rules run ahead, second by second.</summary>
    internal static partial class Triage
    {
        /// <summary>
        /// Seconds until the bot passes out with <paramref name="extra"/> more vitality each second (negative: lost), as
        /// for someone standing in flames (FireSafety). At most half a second old; not kept as the bot's outlook.
        /// </summary>
        internal static double Exposure(Character c, float extra)
        {
            if (!Settings.Enabled || c == null || c.Removed || c.IsDead || c.GodMode || c.CharacterHealth == null || c.CharacterHealth.Unkillable) { return double.PositiveInfinity; }
            double now = Timing.TotalTime;
            if (exposures.TryGetValue(c, out var known) && now - known.At < ExposureCache && Math.Abs(known.Extra - extra) < 0.5f) { return known.Down; }
            if (exposures.Count > 64) { exposures.Clear(); }
            double down = Forecast(c, extra).Unconscious;
            exposures[c] = (now, extra, down);
            return down;
        }

        private const double ExposureCache = 0.5;
        private static readonly Dictionary<Character, (double At, float Extra, double Down)> exposures = new Dictionary<Character, (double, float, double)>();

        /// <param name="extra">More vitality each second (negative: lost), such as standing in flames.</param>
        /// <param name="trend">Also the vitality measured falling (false: the rules alone, for a donor just drawn).</param>
        private static Outlook Forecast(Character c, float extra = 0f, bool trend = true)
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
            // 2.20.7: in arrest, Neurotrauma's hypoxemia and brain damage grow by its own rules (no affliction file says how).
            var arrest = ArrestRates.For(c, health, parts);

            float vitality = Vitality(health, null);
            // What its numbers don't explain (a mod's own vitality, say) stays as it is.
            other = health.VitalityDisregardingDeath - vitality;
            float oxygenResist = health.GetResistance(health.oxygenLowAffliction.Prefab, LimbType.None);
            float hold = 1f + c.GetStatValue(StatTypes.HoldBreathMultiplier);
            float recovery = 1f / (1f + c.GetStatValue(StatTypes.DebuffDurationMultiplier));
            float min = health.MinVitality;
            var start = parts.ToList();
            float own = Run(extra);
            // Falling faster than that explains: the rest on top of it.
            if (trend && Slope(c) is float slope && slope < own - Math.Max(TrendStart * 2f, -own * 0.25f))
            {
                parts.Clear();
                parts.AddRange(start);
                result = new Outlook { Trend = true };
                Run(extra + slope - own);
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
                        if (arrest != null && arrest.Rate(p.Affliction, parts, out float grown)) { rate = grown; }
                        else if (p.Oxygen)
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
                    // Paralysis takes no vitality, but at its maximum the character can't move (a paralytic shark's bite
                    // grows by itself): as good as passing out, out in the water.
                    if (double.IsInfinity(result.Unconscious) && Paralysed(parts) is string paralysis)
                    {
                        result.Unconscious = t;
                        result.Cause = paralysis;
                    }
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

        private static readonly Identifier ParalysisType = "paralysis".ToIdentifier();

        /// <summary>The paralysis that has reached its maximum (the character can't move), or null.</summary>
        private static string Paralysed(List<Part> parts)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                if (!p.Oxygen && p.Affliction.Prefab.AfflictionType == ParalysisType && p.Strength >= p.Affliction.Prefab.MaxStrength - 0.5f) { return p.Affliction.Prefab.Name.Value; }
            }
            return null;
        }

        /// <summary>How paralysed (vanilla's paralysis type, a paralytic shark's bite): 0 to its maximum.</summary>
        internal static float Paralysis(Character c) =>
            c?.CharacterHealth == null ? 0f : c.CharacterHealth.GetAfflictionStrengthByType(ParalysisType, allowLimbAfflictions: true);
    }
}
