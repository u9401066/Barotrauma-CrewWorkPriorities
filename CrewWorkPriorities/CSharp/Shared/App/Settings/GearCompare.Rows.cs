#if CLIENT
using System;
using System.Collections.Generic;
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>Only compare values measured on the same scale. Missing values never mean zero.</summary>
    internal static partial class GearCompare
    {
        /// <summary>Leave room for the prompt and both margins, or defer drawing this card.</summary>
        internal static int BelowRequest(int bottom, int height, int pad, int screenHeight)
            => bottom + height + 2 * pad <= screenHeight ? bottom + pad : -1;

        /// <summary>A base value and the direction of a benefit, or zero for a trade-off.</summary>
        internal readonly struct Stat
        {
            internal readonly string Key, Unit;
            internal readonly float Value;
            internal readonly int Better;
            internal Stat(string key, float value, string unit = "", int better = 1)
            {
                Key = key;
                Value = value;
                Unit = unit;
                Better = better;
            }
        }

        /// <summary>The four cells of a row, with a signed change in the unit of the two measurements.</summary>
        internal readonly struct Row
        {
            internal readonly string Key, New, Worn, Delta;
            internal readonly int Benefit;
            internal Row(string key, string value, string worn, string delta, int benefit)
            {
                Key = key;
                New = value;
                Worn = worn;
                Delta = delta;
                Benefit = benefit;
            }
        }

        private const string Missing = "—";

        private static string Number(float n) => n.ToString("0.##", CultureInfo.CurrentCulture);

        private static bool ArmourStat(string key) => key is "bite" or "blunt" or "laceration" or "gunshot" or
            "burn" or "bleeding" or "explosion";

        private static string Cell(Stat stat) => stat.Key == null ? Missing : Number(stat.Value) + stat.Unit;

        /// <summary>A zero bonus is worth showing only if at least one of the two items changes this property.</summary>
        private static bool Bonus(string key) => ArmourStat(key) || key is "helm" or "electrical" or "mechanical" or
            "medical" or "weapons" or "walk" or "swim" or "move" or "propel" or "workbonus";

        /// <summary>Keep unlike units and differently covered locations out of the difference column.</summary>
        internal static List<Row> Pair(List<Stat> offer, List<Stat> current, bool sameRegion)
        {
            var rows = new List<Row>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var value in offer) { Add(value); }
            foreach (var value in current) { Add(value); }
            return rows;

            void Add(Stat stat)
            {
                string key = stat.Key;
                if (string.IsNullOrEmpty(key) || !seen.Add(key)) { return; }
                var left = offer.Find(x => x.Key == key && float.IsFinite(x.Value));
                var right = current.Find(x => x.Key == key && float.IsFinite(x.Value));
                if (left.Key == null && right.Key == null) { return; }
                if (Bonus(key) && left.Value == 0f && right.Value == 0f) { return; }
                string delta = Missing;
                int benefit = 0;
                if (left.Key != null && right.Key != null && left.Unit == right.Unit &&
                    (sameRegion || !ArmourStat(key)))
                {
                    float shift = MathF.Round(left.Value - right.Value, 2);
                    if (float.IsFinite(shift))
                    {
                        delta = shift == 0 ? "=" : (shift > 0 ? "+" : "") + Number(shift);
                        if (left.Better == right.Better) { benefit = Math.Sign(shift) * left.Better; }
                    }
                }
                rows.Add(new Row(key, Cell(left), Cell(right), delta, benefit));
            }
        }
    }
}
#endif
