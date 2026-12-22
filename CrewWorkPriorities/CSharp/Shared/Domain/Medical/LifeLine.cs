// 2.25.2: how long a patient who bleeds, suffocates or whose heart fails under Neurotrauma can still be turned round. The death
// forecast (Triage.Forecast) reads vitality, and there Neurotrauma's blood loss, internal bleeding, tamponade and hypoxemia cost
// none: someone with a torn aorta was "stable" until his heart stopped. This runs Neurotrauma's own numbers ahead instead, second
// by second: Ref R135: Neurotrauma CS 2.1.1 (workshop 3744761298), XML/Afflictions (aorticrupture and carotidarterialcut: blood
// loss 4 and internal bleeding 8 every 1-3 s; arterialcutbleeding: blood loss 1.5 a second; bloodloss: -0.4 every 4 s) and its
// NTAfflictionsToAdd (the rates beside each line below): derived formulas, no code copied. Its updates come every 2 s; here they are spread.
using System;

namespace CrewWorkPriorities
{
    /// <summary>What decides how fast a patient goes, by Neurotrauma's strengths (0 where absent).</summary>
    internal struct LifeSigns
    {
        /// <summary>Blood lost, internal bleeding, open bleeding (all limbs together, those with a tourniquet left out).</summary>
        public float Loss, Internal, Bleeding;
        /// <summary>Cut limb arteries without a tourniquet.</summary>
        public int Arteries;
        /// <summary>A torn aorta, a cut carotid artery (not while a balloon holds them).</summary>
        public bool Aorta, Carotid;
        /// <summary>The chest: tamponade, pneumothorax, and a needle that still works.</summary>
        public float Tamponade, Pneumothorax;
        /// <summary>A needle in the chest that still works.</summary>
        public bool Needle;
        /// <summary>The heart: fibrillation, the raised heart rate that leads to it, blood pressure.</summary>
        public float Fibrillation, HeartRate, Pressure;
        /// <summary>Breath: vanilla's oxygen, hypoxemia, the brain damage it causes.</summary>
        public float Oxygen, Hypoxemia, Brain;
        /// <summary>The rest that kills within minutes: stroke, sepsis, traumatic shock, coma, acidosis.</summary>
        public float Stroke, Sepsis, Shock, Coma, Acidosis;
        /// <summary>Not breathing (an arrest nothing ventilates, lungs at 99, opiates over 60); no heartbeat.</summary>
        public bool NoBreath, NoPulse;
    }

    /// <summary>The seconds until the crew's means no longer turn a patient round (2.25.2), pure.</summary>
    internal static class LifeLine
    {
        /// <summary>Looked ahead at most this far (s); beyond it there is no hurry.</summary>
        public const int Horizon = 300;
        /// <summary>The line: from this hypoxemia on Neurotrauma stops the breathing (5 % every 2 s) and it no longer starts again by itself.</summary>
        public const float HypoxemiaLine = 70f;
        /// <summary>The line: from this brain damage on he is out cold for good and the breathing stops.</summary>
        public const float BrainLine = 100f;
        /// <summary>The line: the chance that the heart or the breathing has stopped by then (fibrillation, shock, coma) (APPROX A-25.40).</summary>
        public const float ArrestChance = 0.3f;

        /// <summary>
        /// Seconds until the first of the lines is reached with nobody helping (0: reached already, +infinity: not within
        /// <see cref="Horizon"/>).
        /// </summary>
        public static double Seconds(LifeSigns s)
        {
            if (s.NoPulse || Past(s, 1f)) { return 0.0; }
            float safe = 1f;
            for (int t = 1; t <= Horizon; t++)
            {
                Step(ref s);
                safe *= 1f - Risk(s);
                if (Past(s, safe)) { return t; }
            }
            return double.PositiveInfinity;
        }

        /// <summary>One of the lines is reached.</summary>
        private static bool Past(in LifeSigns s, float safe) => s.Hypoxemia >= HypoxemiaLine || s.Brain >= BrainLine || safe <= 1f - ArrestChance;

        /// <summary>The chance of an arrest in this second: fibrillation over 20 (its fraction to the fourth, every 4 s), shock over 30 and 40 (20 and 10 % every 2 s), coma over 40 (3 %).</summary>
        private static float Risk(in LifeSigns s)
        {
            float f = s.Fibrillation / 100f;
            return Math.Min(1f, (s.Fibrillation > 20f ? f * f * f * f / 4f : 0f) + (s.Shock > 30f ? 0.1f : 0f) + (s.Shock > 40f ? 0.05f : 0f) + (s.Coma > 40f ? 0.015f : 0f));
        }

        /// <summary>One second of Neurotrauma's rules, in its order: blood, chest, pressure, heart, breath, brain.</summary>
        private static void Step(ref LifeSigns s)
        {
            int big = (s.Aorta ? 1 : 0) + (s.Carotid ? 1 : 0);
            s.Loss = Clamp(s.Loss + 2f * big + 1.5f * s.Arteries + 0.025f * s.Internal + s.Bleeding / 60f - 0.1f, 0f, 200f);
            s.Internal = Clamp(s.Internal + 4f * big - 0.02f, 0f, 100f);
            s.Bleeding = Math.Max(0f, s.Bleeding - 0.1f);
            if (s.Tamponade > 0f) { s.Tamponade = Clamp(s.Tamponade + (s.Needle && s.Tamponade > 5f ? -0.5f : 0.5f), 0f, 100f); }
            if (s.Pneumothorax > 0f) { s.Pneumothorax = Clamp(s.Pneumothorax + (s.Needle && s.Pneumothorax > 15f ? -0.5f : 0.5f), 0f, 100f); }
            s.Shock = Math.Max(0f, s.Shock - 0.5f);
            s.Stroke = Math.Max(0f, s.Stroke - 0.05f);
            s.Coma = Math.Max(0f, s.Coma - 0.2f);

            float blood = Clamp(100f - s.Loss, 0f, 100f);
            float wanted = (blood - s.Tamponade / 2f) * Clamp(1f - s.Shock / 50f, 0f, 1f) * (1f - s.Fibrillation / 100f);
            s.Pressure = Math.Max(5f, s.Pressure + (wanted - s.Pressure) * (wanted < s.Pressure ? 0.1f : 1f / 30f));

            float heart = -0.1f + (s.Aorta ? 1f : 0f) + Clamp(s.Acidosis / 200f, 0f, 0.5f) + Clamp(0.9f - s.Pressure / 90f, 0f, 1f) * 2f +
                s.Hypoxemia / 100f * 1.5f + Clamp((s.Shock - 5f) / 40f, 0f, 3f);
            if (s.Fibrillation > 0f) { s.Fibrillation = Clamp(s.Fibrillation + heart, 0f, 100f); }
            else if ((s.HeartRate = Clamp(s.HeartRate + 5f * heart, 0f, 100f)) >= 100f) { (s.Fibrillation, s.HeartRate) = (5f, 0f); }

            s.Oxygen = Clamp(s.Oxygen + (s.NoBreath ? -15f : 10f), 0f, 100f);
            float available = Math.Min(s.Oxygen * (1f - s.Fibrillation / 100f), 100f - s.Pneumothorax / 2f);
            float breath = (50f - available) / 8f;
            if (breath <= 0f) { breath *= 2f * (1f - Clamp((50f - blood) / 50f, 0f, 1f)); }
            s.Hypoxemia = Clamp(s.Hypoxemia + breath + Math.Max(0f, (70f - s.Pressure) / 7f) + Math.Max(0f, (60f - blood) / 4f), 0f, 100f);
            s.Brain = Math.Max(0f, s.Brain - 0.1f + s.Hypoxemia / 100f + Math.Min(s.Stroke, 20f) * 0.1f + s.Sepsis * 0.004f + s.Shock / 100f);
        }

        private static float Clamp(float x, float from, float to) => Math.Clamp(x, from, to);
    }
}
