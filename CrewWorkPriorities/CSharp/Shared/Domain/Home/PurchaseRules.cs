// 2.23.0 K5 (SPEC-2.23.0 §5): what of the purchase list is offered, and how much of it fits the limits. Pure: BCL only.
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What a purchase is for (its order on the list, and its own on/off in &lt;Purchase&gt;).</summary>
    internal enum PurchaseUse
    {
        /// <summary>Never bought.</summary>
        None = 0,
        /// <summary>Keeps people alive: suits, oxygen, medicine, extinguishers.</summary>
        LifeSaving,
        /// <summary>Keeps things running: fuel rods, battery cells, welding fuel.</summary>
        Fuel,
        /// <summary>Crafting and surgical materials.</summary>
        Materials,
    }

    /// <summary>One line of a purchase: what, where, how many, at what price.</summary>
    internal readonly struct PurchaseLine
    {
        /// <summary>The item's identifier and the store's.</summary>
        public readonly string Item, Store;
        /// <summary>How many, and the price of one.</summary>
        public readonly int Count, Price;
        /// <summary>What it is for.</summary>
        public readonly PurchaseUse Use;

        /// <summary>A line.</summary>
        public PurchaseLine(string item, string store, int count, int price, PurchaseUse use)
        {
            Item = item ?? "";
            Store = store ?? "";
            Count = Math.Max(0, count);
            Price = Math.Max(0, price);
            Use = use;
        }

        /// <summary>The line's cost.</summary>
        public long Cost => (long)Count * Price;
    }

    /// <summary>The purchase rules (2.23.0): which stocks are bought, and the list cut to the money there is.</summary>
    internal static class PurchaseRules
    {
        /// <summary>What a stock kind is bought for (None: never bought).</summary>
        public static PurchaseUse UseOf(StockKind kind) => kind switch
        {
            StockKind.Suits or StockKind.O2Tanks or StockKind.Medicine or StockKind.Extinguish => PurchaseUse.LifeSaving,
            StockKind.FuelRods or StockKind.Cells or StockKind.WeldFuel => PurchaseUse.Fuel,
            StockKind.Material => PurchaseUse.Materials,
            _ => PurchaseUse.None,
        };

        /// <summary>
        /// What may be spent now: what is left of the docking's limit, and never so much that the payer keeps less than
        /// <paramref name="keep"/>. 0: nothing.
        /// </summary>
        public static int Budget(int cap, int spent, int balance, int keep) => (int)Math.Max(0L, Math.Min((long)cap - spent, (long)balance - keep));

        /// <summary>
        /// The lines that fit <paramref name="budget"/>, life-saving first, then fuel, then materials (the given order within
        /// each); the last one that doesn't fit whole is cut to the number that does. Lines without a price or count are out.
        /// </summary>
        public static List<PurchaseLine> Fit(IReadOnlyList<PurchaseLine> wanted, int budget)
        {
            var fit = new List<PurchaseLine>();
            long left = budget;
            for (var use = PurchaseUse.LifeSaving; use <= PurchaseUse.Materials; use++)
            {
                foreach (var l in wanted)
                {
                    if (l.Use != use || l.Price <= 0 || l.Count <= 0) { continue; }
                    int n = (int)Math.Min(l.Count, left / l.Price);
                    if (n <= 0) { continue; }
                    left -= (long)n * l.Price;
                    fit.Add(new PurchaseLine(l.Item, l.Store, n, l.Price, l.Use));
                }
            }
            return fit;
        }

        /// <summary>What the lines cost together.</summary>
        public static int Total(IReadOnlyList<PurchaseLine> lines)
        {
            long total = 0;
            foreach (var l in lines) { total += l.Cost; }
            return (int)Math.Min(int.MaxValue, total);
        }

        /// <summary>The list as one signature: any change of an item, a store, a count or a price is another list.</summary>
        public static string Signature(IReadOnlyList<PurchaseLine> lines)
        {
            var sb = new StringBuilder();
            foreach (var l in lines) { sb.Append(l.Store).Append('/').Append(l.Item).Append('x').Append(l.Count).Append('@').Append(l.Price).Append(';'); }
            return sb.ToString();
        }
    }
}
