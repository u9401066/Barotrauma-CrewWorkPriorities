// 2.22.7 (K4, SPEC-2.22.7 §3.2 B13): the per-turret ammunition rows of the stock ledger (TurretAmmo: Sub, PerMachine,
// "loaded + AmmoStock spare per turret"). After each survey (every 6 s, with <StockFixes ledger> on) every tracked turret
// writes one row through StockLedger.Turret (the row API and its storage are K1's): have = the boxes in its loaders with
// ammunition above the gunners' low share, plus its share of the kind's spare boxes (APPROX: the kind's stored boxes split
// by the turret's share of the kind's loader slots, rounded down); want = its loader slots plus <AmmoStock reserve> spare
// boxes per slot (the keeper's own target, Kind.Target, split the same way, rounded up). No allocation.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4, B13): the ledger's per-turret ammunition rows.</summary>
    internal static partial class AmmoStock
    {
        /// <summary>Turret rows written this round (cwp_board, the self-check).</summary>
        internal static int TurretRows { get => Mine.TurretRows; private set => Mine.TurretRows = value; }

        /// <summary>After the survey: one ledger row per tracked turret (its loaders of a tracked kind).</summary>
        private static void WriteTurretRows(List<Gunnery.Gun> guns)
        {
            if (!Fixes.StockLedger.On || guns == null) { return; }
            foreach (var g in guns)
            {
                if (g.Item == null || g.Item.Removed) { continue; }
                int slots = 0, loaded = 0;
                float spare = 0f, reserve = 0f;
                bool any = false;
                foreach (var loader in TurretAmmo.Loaders(g.Item))
                {
                    var kind = KindOf(loader);
                    if (kind == null || kind.Slots <= 0) { continue; }
                    any = true;
                    slots += loader.Capacity;
                    loaded += Usable(loader);
                    float share = (float)loader.Capacity / kind.Slots;
                    spare += kind.Stored.Count * share;
                    reserve += kind.Target * share;
                }
                if (!any) { continue; }
                StockLedger.Turret(g.Item, loaded + (int)Math.Floor(spare), slots + (int)Math.Ceiling(reserve));
                TurretRows++;
            }
        }

        /// <summary>The tracked kind of this loader (null: a loader the keeper doesn't track, e.g. shells or depth charges).</summary>
        private static Kind KindOf(ItemContainer loader)
        {
            var key = loader.Item.Prefab.Identifier;
            foreach (var kind in kinds)
            {
                if (kind.Key == key) { return kind; }
            }
            return null;
        }

        /// <summary>Boxes in the loader with ammunition above the gunners' low share (what a gunner would not swap out).</summary>
        private static int Usable(ItemContainer loader)
        {
            int n = 0;
            for (int i = 0; i < loader.Capacity; i++)
            {
                var it = loader.Inventory.GetItemAt(i);
                if (it != null && it.ConditionPercentage >= Gunnery.Settings.LowAmmo) { n++; }
            }
            return n;
        }

        /// <summary>Round start: the row count forgotten.</summary>
        private static void ResetRows() => TurretRows = 0;
    }
}
