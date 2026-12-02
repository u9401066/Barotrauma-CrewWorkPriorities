using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The spare rods aboard, told apart: the usable ones with how long they last at the rate the rods are burning now
    /// (measured in play, not worked out from the game's formula, so a change to it doesn't break this), and the spent
    /// ones, which only take up room (the deconstructor recycles them). For the port checklist.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>Below this a spare counts as spent.</summary>
        private const float SpentBelow = 10f;

        internal static (int Usable, float Percent, int Spent, float Minutes) Spares()
        {
            int usable = 0, spent = 0;
            float percent = 0f;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !item.HasTag(FuelTag) || item.Container?.GetComponent<Reactor>() != null) { continue; }
                if (!WorldState.IsCrewSub(item.Submarine) && !(item.GetRootInventoryOwner() is Character owner && owner.IsOnPlayerTeam)) { continue; }
                if (item.ConditionPercentage < SpentBelow) { spent++; }
                else
                {
                    usable++;
                    percent += item.ConditionPercentage;
                }
            }
            // Every live rod in a reactor burns at about the measured rate: that much of a rod per second in all.
            float burn = watches.Values.Where(w => w.Rate > 0f && w.Container?.Inventory != null)
                .Sum(w => w.Rate * w.Container.Inventory.AllItems.Count(r => r.HasTag(FuelTag) && r.Condition > 0f));
            float minutes = burn > 0f ? percent / burn / 60f : float.PositiveInfinity;
            return (usable, percent, spent, minutes);
        }

        /// <summary>"能用 3 根（合計 240%，以現在的耗用約 95 分鐘）；用完的 12 根（佔空間，可以拆解回收）".</summary>
        internal static string SparesText()
        {
            var (usable, percent, spent, minutes) = Spares();
            string time = float.IsInfinity(minutes) ? "" : $"，以現在的耗用約 {minutes:0} 分鐘";
            return $"備用燃料棒：能用 {usable} 根（合計 {percent:0}%{time}）{(spent > 0 ? $"；用完的 {spent} 根（佔空間，可以拆解回收）" : "")}";
        }
    }
}
