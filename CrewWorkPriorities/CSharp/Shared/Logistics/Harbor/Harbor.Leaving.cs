using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 出港 (departure, SPEC §8.3). On the departure recall the station's things never sail: a managed bot still in the
    /// station carrying something of the station's (its origin) puts it into the nearest station container storage allows
    /// for it (Storage.ContainerIn, the ownership boundary), just above the walk aboard; with no such container, or not done
    /// within 15 s, it drops it where it stands in the station (lying in the station it is still the station's resource).
    /// A bot already aboard with one is named once (the carry-back brings it home next stay). The recall itself, its walk
    /// aboard and its priority are 2.20.6's, unchanged; the home loop withdraws the station's jobs (Harbor's own carries
    /// stop being wanted on the recall too).
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>A put-down not done in this long ends with a drop in the station.</summary>
        private const double PutDownLimit = 15.0;

        /// <summary>One bot's put-down under way.</summary>
        private sealed class PutDown
        {
            /// <summary>The carry objective.</summary>
            public AIObjectiveHarborCarry Objective;
            /// <summary>Game seconds at its start.</summary>
            public double Started;
        }

        /// <summary>The put-downs under way, per bot.</summary>
        private static readonly Dictionary<Character, PutDown> putDowns = new Dictionary<Character, PutDown>();
        /// <summary>Station items already named as sailing (one line each per round).</summary>
        private static readonly HashSet<Item> sailSaid = new HashSet<Item>();

        /// <summary>Round start.</summary>
        private static void ResetLeaving()
        {
            putDowns.Clear();
            sailSaid.Clear();
        }

        /// <summary>Once a second: on the recall (with &lt;HomeFixes departure&gt;), the station's things carried by our bots go down in the station.</summary>
        private static void StepLeaving(double now)
        {
            var station = HomeScope.Station;
            if (!Fixes.HomeDeparture.On || !HomeScope.Recall || station == null)
            {
                if (putDowns.Count > 0) { EndPutDowns(); }
                return;
            }
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || c.Removed || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai || c.Inventory == null) { continue; }
                var carried = StationThings(c);
                bool inStation = c.Submarine == station && c.CurrentHull != null;
                if (putDowns.TryGetValue(c, out var running))
                {
                    var o = running.Objective;
                    bool alive = ai.ObjectiveManager.Objectives.Contains(o) && !o.IsCompleted && !o.Abandon;
                    if (alive && now - running.Started < PutDownLimit && inStation) { continue; }
                    if (ai.ObjectiveManager.Objectives.Contains(o)) { ai.ObjectiveManager.Objectives.Remove(o); }
                    putDowns.Remove(c);
                    if (inStation) { Drop(c, carried); }
                    continue;
                }
                if (carried.Count == 0) { continue; }
                if (!inStation)
                {
                    foreach (var item in carried.Where(sailSaid.Add)) { Log($"{c.Name} 帶著哨站的 {item.Name} 上船了（下次靠港時物歸原處會帶回去）", Color.Orange); }
                    continue;
                }
                var to = Storage.ContainerIn(c, carried[0], HomePlace.Station);
                if (to?.GetComponent<ItemContainer>() is not ItemContainer box)
                {
                    Drop(c, carried);
                    continue;
                }
                var objective = new AIObjectiveHarborCarry(c, ai.ObjectiveManager, carried, box, null);
                Executor.Trips.Add(ai.ObjectiveManager, objective, new TripInfo(GearKind.Stow, "出港：哨站的東西放回哨站", Departure.RecallPriority(c) + 0.1f, Cond.None));
                putDowns[c] = new PutDown { Objective = objective, Started = now };
                Log($"{c.Name} 要出港了，先把哨站的 {Names(carried)} 放回 {to.Name} @ {Storage.HullName(to.CurrentHull)}", Color.LightBlue);
                Speech.Say(c, Talk.Chatter, Topic.Return, Lines.Get("harbor.putdown", "哨站的東西我先放回去，馬上上船。"), "cwpharborputdown", 120f, crew: true);
            }
        }

        /// <summary>What the bot carries that is the station's: in its pockets or hands, not worn (a suit or mask on it stays on).</summary>
        private static List<Item> StationThings(Character c) =>
            c.Inventory.FindAllItems(recursive: true).Where(i => !i.Removed && HomeScope.Origin(i, quiet: true) == HomePlace.Station &&
                !(i.GetComponent<Wearable>() != null && c.HasEquippedItem(i)) && i.ParentInventory?.Owner is Character).Distinct().ToList();

        /// <summary>Drops the station's things where the bot stands in the station (no container took them in time).</summary>
        private static void Drop(Character c, List<Item> items)
        {
            int dropped = 0;
            foreach (var item in items.Where(i => !i.Removed && i.GetRootInventoryOwner() == c))
            {
                item.Drop(c);
                dropped++;
            }
            if (dropped > 0) { Log($"{c.Name} 要出港了：哨站的 {Names(items)} 放在 {Storage.HullName(c.CurrentHull)} 的地上（沒有櫃子收或來不及）", Color.LightGray); }
        }

        /// <summary>The recall is over (or the switch off): the put-downs still under way are taken off.</summary>
        private static void EndPutDowns()
        {
            foreach (var (c, p) in putDowns.Select(x => (x.Key, x.Value)).ToList())
            {
                if (c.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Contains(p.Objective)) { ai.ObjectiveManager.Objectives.Remove(p.Objective); }
            }
            putDowns.Clear();
        }
    }
}
