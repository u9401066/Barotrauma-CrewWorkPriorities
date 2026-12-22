// 2.25.2: the live reading of Domain/Medical/LifeLine: what a patient has of Neurotrauma's fast killers now, and how long they leave.
// Read from the patient as the vital signs are (Triage.Neurotrauma): the bots don't know the number, they act on how fast he goes.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>How long a patient can still be turned round (2.25.2).</summary>
    internal static partial class Triage
    {
        private static readonly Dictionary<(Character, string), (double At, double Left)> lines = new Dictionary<(Character, string), (double, double)>();

        /// <summary>
        /// Seconds until Neurotrauma's bleeding, chest, heart, breath or brain numbers pass the point where the crew still turns
        /// them round (LifeLine; at most a second old). +infinity: not within five minutes, no Neurotrauma, or in a stasis bag.
        /// <paramref name="cured"/>: without what a bed cures by itself (medical.xml &lt;Bed kind&gt;): "ventilate" the missing breath, "shock" the shock.
        /// </summary>
        internal static double Line(Character p, string cured = null)
        {
            if (!VitalsActive || p?.CharacterHealth == null || p.IsDead || p.Removed || !p.IsHuman || Held(p)) { return double.PositiveInfinity; }
            double now = Timing.TotalTime;
            if (lines.TryGetValue((p, cured), out var known) && now >= known.At && now - known.At < 1.0) { return known.Left; }
            if (lines.Count > 64) { lines.Clear(); }
            var signs = SignsOf(p);
            if (cured == "ventilate") { (signs.NoBreath, signs.Hypoxemia) = (false, 0f); }
            if (cured == "shock") { signs.Shock = 0f; }
            double left = LifeLine.Seconds(signs);
            lines[(p, cured)] = (now, left);
            return left;
        }

        /// <summary>The strengths on them now, limb by limb where a tourniquet decides.</summary>
        private static LifeSigns SignsOf(Character p)
        {
            var health = p.CharacterHealth;
            var s = new LifeSigns { Oxygen = Math.Clamp(p.Oxygen, 0f, 100f), Pressure = float.NaN };
            HashSet<int> tied = null;
            foreach (var a in health.GetAllAfflictions())
            {
                if (a.Strength > 0f && a.Identifier == "tourniqueted") { (tied ??= new HashSet<int>()).Add(health.GetAfflictionLimb(a)?.HealthIndex ?? -1); }
            }
            bool balloon = false, arrest = false, ventilated = false;
            foreach (var a in health.GetAllAfflictions())
            {
                float x = a.Strength;
                if (x <= 0f) { continue; }
                bool held = tied != null && tied.Contains(health.GetAfflictionLimb(a)?.HealthIndex ?? -2);
                switch (a.Identifier.Value)
                {
                    case "bloodloss": s.Loss = x; break;
                    case "internalbleeding": s.Internal = x; break;
                    case "bleeding": if (!held) { s.Bleeding += x; } break;
                    case "arterialcut": if (!held) { s.Arteries++; } break;
                    case "aorticrupture": s.Aorta = true; break;
                    case "carotidarterialcut": s.Carotid = true; break;
                    case "balloonedaorta": balloon = x > 1f; break;
                    case "tamponade": s.Tamponade = x; break;
                    case "pneumothorax": s.Pneumothorax = x; break;
                    case "needlec": s.Needle = x > 0.5f; break;
                    case "fibrillation": s.Fibrillation = x; break;
                    case "increasedheartrate": s.HeartRate = x; break;
                    case "bloodpressure": s.Pressure = x; break;
                    case "hypoxemia": s.Hypoxemia = x; break;
                    case "neurotrauma": s.Brain = x; break;
                    case "stroke": s.Stroke = x; break;
                    case "sepsis": s.Sepsis = x; break;
                    case "traumaticshock": s.Shock = x; break;
                    case "coma": s.Coma = x; break;
                    case "acidosis": s.Acidosis = x; break;
                    case "respiratoryarrest": arrest |= x > 0.5f; break;
                    case "opiateoverdose": arrest |= x > 60f; break;
                    case "lungdamage": arrest |= x > 99f; break;
                    case "lungremoved": arrest = true; break;
                    case "artificialventilation": ventilated = x > 0.1f; break;
                    case "cardiacarrest": s.NoPulse |= x > 1f; break;
                    case "heartremoved": s.NoPulse = true; break;
                }
            }
            if (balloon) { s.Aorta = s.Carotid = false; }
            s.NoBreath = arrest && !ventilated;
            // Neurotrauma keeps a pressure on everyone; before its first update: what the blood left gives.
            if (float.IsNaN(s.Pressure)) { s.Pressure = Math.Max(5f, 100f - s.Loss - s.Tamponade / 2f); }
            return s;
        }
    }
}
