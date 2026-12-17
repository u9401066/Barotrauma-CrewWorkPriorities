// contract 2.22.1 (base commit). Owner after fan-out: P3 stock targets (Defaults and CountFor are P3's to refine; the struct's
// fields are frozen, new ones appended). Pure: BCL only.
using System;

namespace CrewWorkPriorities
{
    /// <summary>Which side of the dock a home stock is kept on (HomeScope's two places).</summary>
    internal enum HomeSide
    {
        /// <summary>The sub: what sails with us.</summary>
        Sub = 0,
        /// <summary>Our own station: its machines' spares and its stores.</summary>
        Station,
    }

    /// <summary>How a stock target scales with the crew (SPEC §6.1, design D5).</summary>
    internal enum TargetScale
    {
        /// <summary>A fixed count.</summary>
        Fixed = 0,
        /// <summary>The count per crew member (bots and players), plus the fixed part.</summary>
        PerCrew,
        /// <summary>The count per diving suit target (oxygen tanks: 2 per suit), plus the fixed part.</summary>
        PerSuit,
        /// <summary>The count per machine of the side that uses it (the station's spares, C9), plus the fixed part.</summary>
        PerMachine,
    }

    /// <summary>One stock target of the home port: what, where, how many, and whether the crew may craft toward it.</summary>
    internal readonly struct StockTarget
    {
        /// <summary>The ledger kind (Suits, O2Tanks, Medicine with a variant, ...).</summary>
        public readonly StockKind Kind;
        /// <summary>The item identifier or tag the stock counts (a medicine's identifier; "" for the kind's own rule).</summary>
        public readonly string Variant;
        /// <summary>The side it is kept on.</summary>
        public readonly HomeSide Side;
        /// <summary>How the count scales.</summary>
        public readonly TargetScale Scale;
        /// <summary>The count per unit of <see cref="Scale"/> (1 suit per crew member).</summary>
        public readonly float Per;
        /// <summary>The fixed part added on top (+1 spare suit).</summary>
        public readonly int Extra;
        /// <summary>The crew may craft toward it (D5: only from materials that no life-critical target needs).</summary>
        public readonly bool Craft;
        /// <summary>Life-critical: its materials are reserved from every other craft (suits, oxygen, medicine).</summary>
        public readonly bool LifeCritical;
        /// <summary>The label in reports ("潛水衣").</summary>
        public readonly string Label;
        /// <summary>P3 (appended): the item identifier crafted toward it ("" : the kind's default, StockRules.DefaultMake).</summary>
        public readonly string Make;

        /// <summary>Builds a target.</summary>
        public StockTarget(StockKind kind, string variant, HomeSide side, TargetScale scale, float per, int extra, bool craft, bool lifeCritical, string label,
            string make = "")
        {
            Kind = kind;
            Variant = variant ?? "";
            Side = side;
            Scale = scale;
            Per = per;
            Extra = extra;
            Craft = craft;
            LifeCritical = lifeCritical;
            Label = label ?? "";
            Make = make ?? "";
        }

        /// <summary>The identifier crafted toward it: <see cref="Make"/>, else the variant, else the kind's default ("" : none).</summary>
        public string MakeId => Make.Length > 0 ? Make : Variant.Length > 0 ? Variant : StockRules.DefaultMake(Kind);

        /// <summary>A key that names the target among the others (kind, variant, side), for the journal and the monitor.</summary>
        public string Key => $"{Kind}:{Variant}:{Side}";

        /// <summary>The count wanted for a crew of <paramref name="crew"/>, a suit target of <paramref name="suits"/> and <paramref name="machines"/> machines.</summary>
        public int CountFor(int crew, int suits, int machines)
        {
            float unit = Scale switch
            {
                TargetScale.PerCrew => Math.Max(0, crew),
                TargetScale.PerSuit => Math.Max(0, suits),
                TargetScale.PerMachine => Math.Max(0, machines),
                _ => 0f,
            };
            return Math.Max(0, (int)Math.Ceiling(unit * Per) + Extra);
        }
    }

    /// <summary>One target's state now: how many there are, how many are wanted, and how the gap can be closed.</summary>
    internal readonly struct StockGap
    {
        /// <summary>The target.</summary>
        public readonly StockTarget Target;
        /// <summary>Usable ones on the target's side now.</summary>
        public readonly int Have;
        /// <summary>The count wanted now (StockTarget.CountFor).</summary>
        public readonly int Want;
        /// <summary>Spares the other side may give (HomeScope.MayDraw with DrawNeed.Restock, above its reserve).</summary>
        public readonly int Drawable;
        /// <summary>How many can be crafted from the materials there are, after the life-critical reserve.</summary>
        public readonly int Craftable;
        /// <summary>What a craft lacks, in words ("缺 鈦 2"; "" when nothing or not crafted).</summary>
        public readonly string Lack;

        /// <summary>Builds a gap.</summary>
        public StockGap(StockTarget target, int have, int want, int drawable, int craftable, string lack)
        {
            Target = target;
            Have = have;
            Want = want;
            Drawable = drawable;
            Craftable = craftable;
            Lack = lack ?? "";
        }

        /// <summary>How many are missing (0: met).</summary>
        public int Missing => Math.Max(0, Want - Have);

        /// <summary>Nothing the crew can do closes it now: no spare to draw, nothing to craft (the shopping list's and the summary's).</summary>
        public bool Stuck => Missing > 0 && Drawable <= 0 && Craftable <= 0;
    }

    /// <summary>The default stock targets (design D5; P3 reads &lt;HomeStock&gt; over them).</summary>
    internal static class StockRules
    {
        /// <summary>
        /// The defaults: suits = crew + 1, oxygen tanks = 2 per suit, welding fuel 2, extinguishers 2, spare fuel rods 2 per
        /// reactor, charged cells 1 per crew member; the station keeps 2 oxygen and 2 fuel per machine (C9). Medicine stays
        /// the medic kit's (MedicalCrafting), not repeated here.
        /// </summary>
        public static readonly StockTarget[] Defaults =
        {
            new StockTarget(StockKind.Suits, "", HomeSide.Sub, TargetScale.PerCrew, 1f, 1, true, true, "潛水衣"),
            // Not crafted: vanilla's recipe makes an empty tank (outcondition 0) that this target never counts.
            new StockTarget(StockKind.O2Tanks, "", HomeSide.Sub, TargetScale.PerSuit, 2f, 0, false, true, "氧氣瓶"),
            new StockTarget(StockKind.WeldFuel, "", HomeSide.Sub, TargetScale.Fixed, 0f, 2, true, false, "焊槍燃料"),
            new StockTarget(StockKind.Extinguish, "", HomeSide.Sub, TargetScale.Fixed, 0f, 2, true, true, "滅火器"),
            new StockTarget(StockKind.FuelRods, "", HomeSide.Sub, TargetScale.PerMachine, 2f, 0, true, false, "備用燃料棒"),
            new StockTarget(StockKind.Cells, "", HomeSide.Sub, TargetScale.PerCrew, 1f, 0, true, false, "電池"),
            new StockTarget(StockKind.O2Tanks, "", HomeSide.Station, TargetScale.PerMachine, 2f, 0, false, true, "哨站氧氣瓶"),
            new StockTarget(StockKind.ReactorFuel, "", HomeSide.Station, TargetScale.PerMachine, 2f, 0, false, false, "哨站燃料"),
        };

        /// <summary>
        /// What is crafted toward a kind when the target names nothing (the vanilla item that has a plain fabricator recipe;
        /// a mod's item is named with &lt;Target make&gt;): "" for a kind that is not crafted.
        /// </summary>
        public static string DefaultMake(StockKind kind) => kind switch
        {
            StockKind.Suits => "divingsuit",
            StockKind.O2Tanks => "oxygentank",
            StockKind.WeldFuel => "weldingfueltank",
            StockKind.Extinguish => "extinguisher",
            StockKind.FuelRods => "fuelrod",
            StockKind.Cells => "batterycell",
            _ => "",
        };

        /// <summary>&lt;Target kind&gt;'s word to a kind (null: not a kind &lt;HomeStock&gt; knows).</summary>
        public static StockKind? KindOf(string word) => (word ?? "").Trim().ToLowerInvariant() switch
        {
            "suits" or "suit" => StockKind.Suits,
            "o2" or "oxygen" or "o2tanks" => StockKind.O2Tanks,
            "weldfuel" or "weldingfuel" => StockKind.WeldFuel,
            "extinguisher" or "extinguishers" => StockKind.Extinguish,
            "fuelrods" or "rods" => StockKind.FuelRods,
            "cells" or "batteries" => StockKind.Cells,
            "fuel" => StockKind.ReactorFuel,
            "material" or "item" => StockKind.Material,
            _ => null,
        };

        /// <summary>&lt;Target per&gt;'s word to a scale (null: unknown).</summary>
        public static TargetScale? ScaleOf(string word) => (word ?? "").Trim().ToLowerInvariant() switch
        {
            "" or "fixed" => TargetScale.Fixed,
            "crew" => TargetScale.PerCrew,
            "suit" or "suits" => TargetScale.PerSuit,
            "machine" or "machines" => TargetScale.PerMachine,
            _ => null,
        };

        /// <summary>
        /// How many of a gap a craft still has to make (D5 order: what lies out of its home is moved, the other side's spares
        /// are drawn, what is being made counts): 0 when moving and drawing close it.
        /// </summary>
        public static int ToCraft(int missing, int loose, int drawable, int making) =>
            Math.Max(0, missing - Math.Max(0, loose) - Math.Max(0, drawable) - Math.Max(0, making));

        /// <summary>
        /// The life-critical reserve of one material (D5): what the short life targets' batches need, never more than there is
        /// (<paramref name="have"/>).
        /// </summary>
        public static int Reserve(int needed, int have) => Math.Max(0, Math.Min(needed, have));
    }
}
