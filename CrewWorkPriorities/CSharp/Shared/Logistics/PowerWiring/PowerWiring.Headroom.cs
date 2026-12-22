// 2.23.0 K5 (SPEC-2.23.0 §5): whether a grid can take another load. The numbers are StationPower's (K1): one count of what the
// station's sources give and its devices draw. Read only.
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>The wiring's overload check (2.23.0).</summary>
    internal static partial class PowerWiring
    {
        /// <summary>
        /// Whether the grid at <paramref name="box"/> can take <paramref name="need"/> more kW (None: it can; Unknown, Overload),
        /// with what its sources give at most (NaN: not known) and what it draws now, charging and its relays' draw included. Fed
        /// through a relay or a distributor it isn't known: a relay breaks above its own limit. Nor fed through a battery alone: it passes on what it is charged with.
        /// </summary>
        private static WireMiss Headroom(Connection box, float need, out float supply, out float load)
        {
            if (!StationPower.Capacity(box.Grid, out supply, out load) || FedThrough(box.Grid, supply)) { supply = float.NaN; }
            return need > 0f ? WireRules.Grid(supply, load, need) : WireMiss.None;
        }

        /// <summary>A relay or a distributor gives power into the grid, or a battery does and no source of its own is on it (<paramref name="supply"/> 0).</summary>
        private static bool FedThrough(GridInfo grid, float supply)
        {
            foreach (var c in grid.Connections)
            {
                if (!c.IsPower || !c.IsOutput || c.Item == null) { continue; }
                if (c.Item.GetComponent<RelayComponent>() != null || c.Item.GetComponent<PowerDistributor>() != null) { return true; }
                if (supply <= 0f && c.Item.GetComponent<PowerContainer>() != null && !DamageControl.IsFuelGenerator(c.Item)) { return true; }
            }
            return false;
        }
    }
}
