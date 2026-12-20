using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fire safety's numbers: vanilla's fire and extinguisher rules (FireSource, RepairTool) as formulas, what the flames
    /// do to a bot, and what the extinguishers aboard can still do. The pure functions are checked by cwp:selftest.
    /// </summary>
    internal static partial class FireSafety
    {
        /// <summary>Vanilla's flame growth per second at each side, at full oxygen (FireSource.Update: width +20/s).</summary>
        private const float SideGrowth = 10f;
        /// <summary>Vanilla's extinguisher use while spraying (tools.xml: condition -2/s).</summary>
        private const float SprayUse = 2f;
        /// <summary>
        /// One reaction cycle of a bot near a fire: re-ranked every <see cref="SortPeriod"/> (plus a frame) instead of
        /// vanilla's once a second, then turning round.
        /// </summary>
        private const float ReactTime = 0.4f;
        /// <summary>Spray from at most this share of the range (vanilla's go-to stops at 0.8 of it).</summary>
        internal const float Reach = 0.8f;

        internal enum TouchVerdict { Wait, Touch, Stay }

        /// <summary>Oxygen factor of a fire's growth (FireSource.Update): full from 20 %, none at 10 %, shrinking below.</summary>
        internal static float Growth(float oxygenPercent) => Math.Min(oxygenPercent / 10f - 1f, 1f);

        /// <summary>
        /// Extinguishers needed to put the fire out within <paramref name="seconds"/>: each takes <paramref name="extinguish"/>
        /// px/s off every flame it hits, and each of the <paramref name="sources"/> flames grows 20 × g px/s.
        /// Fewer only take longer (see <see cref="Winnable"/>).
        /// </summary>
        internal static int HandsNeeded(float width, int sources, float oxygenPercent, float extinguish, float seconds)
        {
            if (extinguish <= 0f) { return 1; }
            float need = width / Math.Max(1f, seconds) + Math.Max(1, sources) * 2f * SideGrowth * Growth(oxygenPercent);
            return Math.Max(1, (int)Math.Ceiling(need / extinguish));
        }

        /// <summary>
        /// Whether the fire can be won at all: someone can go, an extinguisher shrinks a flame faster than it grows, and
        /// the spray left in the extinguishers covers the width. Vanilla's 60 against 20 always wins; a modded
        /// extinguisher, or none left, may not.
        /// </summary>
        internal static bool Winnable(float width, int sources, float oxygenPercent, float extinguish, int hands, float spraySeconds)
        {
            float net = extinguish - 2f * SideGrowth * Growth(oxygenPercent);
            return hands > 0 && net > 0f && spraySeconds * net >= width;
        }

        /// <summary>
        /// Seconds to walk <paramref name="px"/> (display units, as fire positions are) at <paramref name="speed"/> (sim
        /// units per second, as AnimController.GetCurrentSpeed gives it), plus one reaction cycle.
        /// </summary>
        internal static float SecondsOut(float px, float speed) => ConvertUnits.ToSimUnits(Math.Max(0f, px)) / Math.Max(0.5f, speed) + ReactTime;

        /// <summary>
        /// Spraying from inside the flames' reach (no room to stand clear): fine if the burns on the way in, while it goes
        /// out and on the way out leave the bot above <paramref name="floor"/>.
        /// </summary>
        internal static bool ExposureBudget(float width, int sources, float oxygenPercent, float extinguish, int hands, float burnFactor,
            float tIn, float tOut, float vitalityPerBurn, float vitality, float floor)
        {
            float net = hands * extinguish - Math.Max(1, sources) * 2f * SideGrowth * Growth(oxygenPercent);
            if (net <= 0f) { return false; }
            float burn = (float)Math.Sqrt(Math.Min(500f, width)) * burnFactor;
            return burn * (tIn + width / net + tOut) * vitalityPerBurn <= vitality - floor;
        }

        /// <summary>
        /// The reactor's controls in the flames: touch them and get out if the hand holds out for the way in, a second at
        /// the controls and the way out with the margin to spare, and (a meltdown <paramref name="meltdown"/> seconds away)
        /// the automatic control it leaves on cools the reactor in time (<paramref name="reach"/> to get there, then
        /// <paramref name="autoCool"/>). Otherwise stay and run it by hand if that cools it in time (<paramref name="handCool"/>)
        /// and the hand holds out for all of it plus the way out; else wait. Live run 127: "stay with a meltdown under 20 s"
        /// kept a hand at the controls 4 s before the blast, and another in a reactor room ablaze, both dead
        /// (<see cref="Meltdown.Prevents"/>).
        /// </summary>
        internal static TouchVerdict TouchAndGo(float life, float tIn, float tOut, float margin, float meltdown, float reach, float autoCool, float handCool)
        {
            bool touch = life >= tIn + 1f + tOut + margin;
            if (float.IsPositiveInfinity(meltdown)) { return touch ? TouchVerdict.Touch : TouchVerdict.Wait; }
            if (touch && Meltdown.Prevents(meltdown, reach + 1f + autoCool)) { return TouchVerdict.Touch; }
            if (life >= tIn + handCool + tOut + margin && Meltdown.Prevents(meltdown, reach + handCool)) { return TouchVerdict.Stay; }
            return TouchVerdict.Wait;
        }

        /// <summary>A fire's burn per second on a whole body (FireSource.DamageCharacters), before what the bot wears.</summary>
        internal static float FlameBurn(FireSource f) => (float)Math.Sqrt(Math.Min(500f, Math.Max(0f, f.Size.X)));

        // ---------------------------------------------------------------- the bot

        private static readonly Dictionary<Character, (double At, float K)> burnFactors = new Dictionary<Character, (double, float)>();

        /// <summary>
        /// The share of a burn that gets through what the bot wears: each limb multiplies every burn modifier of its own
        /// and its worn items, as vanilla does (Limb.AddDamage); averaged over the limbs. From the data, so modded suits count.
        /// </summary>
        internal static float BurnFactor(Character c)
        {
            if (c?.AnimController?.Limbs == null) { return 1f; }
            double now = Timing.TotalTime;
            if (burnFactors.TryGetValue(c, out var known) && now - known.At < 1.0) { return known.K; }
            float sum = 0f;
            int n = 0;
            foreach (var limb in c.AnimController.Limbs)
            {
                if (limb == null || limb.IsSevered || limb.Hidden) { continue; }
                float k = 1f;
                foreach (var worn in limb.WearingItems)
                {
                    var wearable = worn?.WearableComponent;
                    if (wearable == null) { continue; }
                    foreach (var modifier in wearable.DamageModifiers)
                    {
                        if (modifier.MatchesAfflictionType(AfflictionPrefab.BurnType)) { k *= modifier.DamageMultiplier; }
                    }
                }
                sum += k;
                n++;
            }
            float factor = n > 0 ? sum / n : 1f;
            if (burnFactors.Count > 128) { burnFactors.Clear(); }
            burnFactors[c] = (now, factor);
            return factor;
        }

        /// <summary>The burn share of a wearable item, from its prefab (the self-test checks the diving suit).</summary>
        internal static float BurnFactor(ItemPrefab prefab)
        {
            float k = 1f;
            var wearable = prefab?.ConfigElement?.Element?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("Wearable", StringComparison.OrdinalIgnoreCase));
            if (wearable == null) { return k; }
            foreach (var m in wearable.Elements().Where(e => e.Name.LocalName.Equals("damagemodifier", StringComparison.OrdinalIgnoreCase)))
            {
                string types = $"{Attr(m, "afflictiontypes")},{Attr(m, "afflictionidentifiers")}";
                if (!types.Split(',').Any(t => t.Trim().Equals("burn", StringComparison.OrdinalIgnoreCase))) { continue; }
                if (float.TryParse(Attr(m, "damagemultiplier"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value)) { k *= value; }
            }
            return k;
        }

        private static string Attr(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";

        /// <summary>Vitality one point of burn costs, from the burn affliction's own data (Neurotrauma's changed one too).</summary>
        internal static float VitalityPerBurn(Character c)
        {
            var prefab = AfflictionPrefab.Burn;
            var effect = prefab?.GetActiveEffect(Math.Max(1f, c?.CharacterHealth?.GetAfflictionStrengthByType(AfflictionPrefab.BurnType) ?? 1f) / 8f);
            if (effect == null || effect.MaxStrength - effect.MinStrength <= 0f) { return 1f; }
            float slope = (effect.MaxVitalityDecrease - effect.MinVitalityDecrease) / (effect.MaxStrength - effect.MinStrength);
            if (effect.MultiplyByMaxVitality) { slope *= c?.MaxVitality ?? 100f; }
            return slope > 0f ? slope : 1f;
        }

        /// <summary>
        /// Seconds until the bot passes out with <paramref name="burn"/> burn strength per second on top of what it has:
        /// the triage forecast, and with <paramref name="measured"/> also how fast its vitality really falls, whichever is sooner.
        /// </summary>
        internal static float SecondsToDown(Character c, float burn, bool measured)
        {
            float vitality = c.Vitality;
            if (vitality <= 0f) { return 0f; }
            float loss = burn * VitalityPerBurn(c);
            double predicted = Triage.Exposure(c, -loss);
            if (double.IsInfinity(predicted) && loss > 0.01f) { predicted = vitality / loss; }
            if (measured && MeasuredLoss(c) is float rate && rate > 0.05f) { predicted = Math.Min(predicted, vitality / rate); }
            return (float)predicted;
        }

        // ---------------------------------------------------------------- the extinguishers aboard

        /// <summary>What the working extinguishers aboard can do: the longest reach, the strongest spray, the seconds of spray left.</summary>
        internal struct Spray
        {
            public float Range, Amount, Seconds;
            public int Count;
        }

        private static Spray spray;
        private static double sprayAt = double.NegativeInfinity;

        internal static Spray Extinguishing()
        {
            double now = Timing.TotalTime;
            if (now - sprayAt < 1.0) { return spray; } // R20 hold: the spray model's one-second cache age
            sprayAt = now;
            var s = new Spray();
            foreach (var item in Extinguishers.AtHome())
            {
                if (item.Condition <= 0f || item.GetComponent<RepairTool>() is not RepairTool tool || tool.ExtinguishAmount <= 0f) { continue; }
                s.Count++;
                s.Range = Math.Max(s.Range, tool.Range);
                s.Amount = Math.Max(s.Amount, tool.ExtinguishAmount);
                s.Seconds += item.Condition / SprayUse;
            }
            return spray = s;
        }

        /// <summary>The reach of the extinguisher a bot holds, else the longest aboard (vanilla's 500 if none is known).</summary>
        internal static float RangeOf(Character c)
        {
            var held = c?.Inventory?.FindItemByTag(Tags.FireExtinguisher)?.GetComponent<RepairTool>();
            if (held != null && held.Range > 0f) { return held.Range; }
            var s = Extinguishing();
            return s.Range > 0f ? s.Range : 500f;
        }
    }
}
