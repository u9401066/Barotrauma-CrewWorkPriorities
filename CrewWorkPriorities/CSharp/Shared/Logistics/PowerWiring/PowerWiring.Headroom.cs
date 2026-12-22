// 2.23.0 K5 (SPEC-2.23.0 §5): the one place that says whether a grid can take another load. The merge points Headroom at K1's
// StationPower; Supply and WireRules.Grid then go. Ref R253: Barotrauma v1.15.40.0 GridInfo (Load, Connections). Read only.
using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>The wiring's overload check (2.23.0).</summary>
    internal static partial class PowerWiring
    {
        /// <summary>
        /// Whether the grid at <paramref name="box"/> can take <paramref name="need"/> more kW (None: it can; Unknown, Overload),
        /// with what its sources give at most (NaN: not known) and what it draws now, charging included.
        /// </summary>
        private static WireMiss Headroom(Connection box, float need, out float supply, out float load)
        {
            supply = Supply(box.Grid);
            load = box.Grid?.Load ?? 0f;
            return need > 0f ? WireRules.Grid(supply, load, need) : WireMiss.None;
        }

        /// <summary>
        /// The most the grid's own sources can give (kW): running reactors and fuelled generators (a container with only an
        /// output). A battery doesn't count (it only gives what it took). NaN: no grid, fed through a relay, or by a source
        /// this check doesn't know.
        /// </summary>
        private static float Supply(GridInfo grid)
        {
            if (grid == null) { return float.NaN; }
            float supply = 0f;
            foreach (var c in grid.Connections)
            {
                var item = c.Item;
                if (!c.IsOutput || item == null || item.Removed || item.Condition <= 0f) { continue; }
                if (item.GetComponent<RelayComponent>() != null) { return float.NaN; }
                if (item.GetComponent<PowerTransfer>() != null || item.GetComponent<DockingPort>() != null) { continue; }
                if (item.GetComponent<Reactor>() is Reactor reactor) { supply += ShipFacts.IsProducing(reactor) ? reactor.MaxPowerOutput : 0f; }
                else if (item.GetComponent<PowerContainer>() is PowerContainer source)
                {
                    Plug(item, out _, out bool battery);
                    if (!battery && source.Charge > 0f && !source.OutputDisabled) { supply += source.MaxOutPut; }
                }
                else { return float.NaN; }
            }
            return supply;
        }
    }
}
