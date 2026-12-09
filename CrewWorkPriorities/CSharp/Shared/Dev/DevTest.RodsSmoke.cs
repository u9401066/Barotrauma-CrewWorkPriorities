using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The smoke check for 2.20.7's reactor rods (leftovers first, burn down, put away), run by cwp:selftest inside a round
    /// on what is really there: every fuel rod prefab loaded (other mods' included), every rod of the sub and of our
    /// station (cabinets, floors, pockets, reactors), every reactor. It asks whether the separate parts agree on the real
    /// rods: a rod the swap may load is never counted spent (the empties would recycle it); a rod a free slot would burn up
    /// is never spent, a recyclable rod counted as fuel is one some reactor would load, and a rod counted spent is one
    /// recycling takes; every loose rod is in exactly one class; the
    /// swap's choice keeps the load for the lead time with the rest, is worth the trip while some rod is (not one due again
    /// at once), and is no new rod while a leftover would have done; the free-slot plan never puts two rods into a reactor that
    /// doesn't rebalance the heat; the surplus taken out for overheating leaves what the load needs; nothing is taken from
    /// a player's pocket or from the station while the sub has its own. Each failure names the rod, reactor or bot.
    /// </summary>
    internal static partial class DevTest
    {
        private static void RodsSmoke()
        {
            if (Submarine.MainSub == null || !Config.IsAuthority || !ReactorFuel.Settings.Enabled)
            {
                Log("燃料棒冒煙：沒有回合或燃料管理關閉，略過", Color.Orange);
                return;
            }
            var reactors = Item.ItemList.Where(i => !i.Removed && !WorldState.IsDecor(i) && i.GetComponent<Reactor>() != null && i.GetComponent<ItemContainer>()?.Inventory != null &&
                (WorldState.IsCrewSub(i.Submarine) || (HomeScope.Station != null && i.Submarine == HomeScope.Station))).ToList();
            var rods = Item.ItemList.Where(i => !i.Removed && i.HasTag(ReactorFuel.FuelTag) && (HomeScope.PlaceOf(i.Submarine) != HomePlace.Away ||
                i.GetRootInventoryOwner() is Character c && c.IsOnPlayerTeam)).ToList();
            Log($"燃料棒冒煙：反應爐 {reactors.Count} 座、燃料棒 {rods.Count} 根｜leftovers={ReactorFuel.Settings.Leftovers} burndown={ReactorFuel.Settings.BurnDown} " +
                $"burnup={ReactorFuel.Settings.BurnUp} putaway={ReactorFuel.Settings.PutAway} balance={ReactorFuel.Settings.Balance} fresh={ReactorFuel.Settings.Fresh:0} " +
                $"minleft={ReactorFuel.Settings.MinLeft:0.#} lead={ReactorFuel.Settings.Lead:0} low={ReactorFuel.Settings.Low:0}");
            RodPrefabSmoke(reactors);
            RodClassSmoke(rods, reactors);
            foreach (var reactorItem in reactors) { RodPlanSmoke(reactorItem); }
            Log($"  {ReactorFuel.Summary()}");
            Log($"  {ReactorFuel.OutlookText(ReactorFuel.FuelOutlook())}");
        }

        /// <summary>Every fuel rod prefab loaded: its recycle line read from the recipes, and the fuel it adds in each reactor here (odd mod definitions still give an answer).</summary>
        private static void RodPrefabSmoke(List<Item> reactors)
        {
            var bad = new List<string>();
            var prefabs = ItemPrefab.Prefabs.Where(p => p.Tags.Contains(ReactorFuel.FuelTag)).ToList();
            foreach (var prefab in prefabs)
            {
                float spent = ReactorFuel.SpentAt(prefab);
                var takers = reactors.Where(r => r.GetComponent<ItemContainer>().CanBeContained(prefab)).ToList();
                Log($"  燃料棒種類 {prefab.Name.Value}（{prefab.Identifier}，{prefab.ContentPackage?.Name ?? "?"}）：回收線 {spent:0.#}%，放得進 {(takers.Count == 0 ? "（這裡沒有反應爐收）" : string.Join("、", takers.Select(r => r.Name).Distinct()))}");
                if (float.IsNaN(spent) || spent < 0f || spent >= 100f) { bad.Add($"{prefab.Identifier} 的回收線 {spent}"); }
            }
            SmokeResult("燃料棒：每種燃料棒（含其他模組）的回收線都讀得出 0-100%", bad, prefabs.Count);
        }

        /// <summary>Every rod present: one class only; what the swap or a free slot would burn is never spent; spent rods with fuel left are explained.</summary>
        private static void RodClassSmoke(List<Item> rods, List<Item> reactors)
        {
            var classes = new List<string>();
            var burnable = new List<string>();
            var stranded = new List<string>();
            var unrecyclable = new List<string>();
            var heat = new List<string>();
            // The sub's watched reactors and what a refuel there would make of a rod now.
            var plans = reactors.Where(r => WorldState.IsCrewSub(r.Submarine)).Select(r => (Item: r, Plan: ReactorFuel.ProbePlan(r, out _))).Where(p => p.Plan != null).ToList();
            int loose = 0, fresh = 0, left = 0, spent = 0, inReactor = 0;
            foreach (var rod in rods)
            {
                string where = rod.GetRootInventoryOwner() is Character holder ? $"{holder.Name} 身上" : rod.Container != null ? $"{rod.Container.Name} @ {Storage.HullName(rod.CurrentHull)}" : $"地上 @ {Storage.HullName(rod.CurrentHull)}";
                string why = ReactorFuel.BurnWhyNot(rod);
                if (rod.Container?.GetComponent<Reactor>() != null)
                {
                    inReactor++;
                    float h = ReactorFuel.HeatIn(rod.Container, rod);
                    if (!(h > 0f) || float.IsInfinity(h)) { heat.Add($"{rod.Name}#{rod.ID} 在 {rod.Container.Name}：燃料量 {h}"); }
                    continue;
                }
                loose++;
                var (isNew, isLeft, isSpent) = ReactorFuel.RodKinds(rod);
                int n = (isNew ? 1 : 0) + (isLeft ? 1 : 0) + (isSpent ? 1 : 0);
                // 2.20.6's classes (leftovers="false") leave pockets and the station out: there, one class at most.
                if (n > 1 || (n == 0 && ReactorFuel.Settings.Leftovers)) { classes.Add($"{rod.Name}#{rod.ID} {rod.ConditionPercentage:0.#}%（{where}）：新的 {isNew}、剩的 {isLeft}、用完 {isSpent}"); }
                if (isNew) { fresh++; } else if (isLeft) { left++; } else if (isSpent) { spent++; }
                Log($"  燃料棒 {rod.Name}#{rod.ID} {rod.ConditionPercentage:0.#}%（{where}，{HomeScope.PlaceName(ReactorFuel.RodPlace(rod))}的）：{(why == null ? isLeft ? "剩的，待用完" : "能燒" : $"不燒了：{why}")}");
                float recycleLine = ReactorFuel.SpentAt(rod.Prefab);
                if (ReactorFuel.Settings.Leftovers && ReactorFuel.RodPlace(rod) == HomePlace.Sub)
                {
                    var takers = plans.Where(p => p.Item.GetComponent<ItemContainer>().CanBeContained(rod)).ToList();
                    // Counted as fuel while recycling would take it: some reactor must load it, as an extra it burns up or as a
                    // refuel worth the trip (one that barely outlasts the lead is never chosen while a better rod is there), or
                    // (2.21.0) a warden feeds that swap-only reactor and the rod outlasts the staging round trip.
                    if (why == null && rod.ConditionPercentage <= recycleLine && takers.Count > 0 &&
                        !takers.Any(p => ReactorFuel.BurnsUpIn(p.Item) || ReactorFuel.UsefulIn(p.Plan, rod) || ReactorFuel.WardenFeedsRod(p.Item, rod)))
                    {
                        stranded.Add($"{rod.Name}#{rod.ID} {rod.ConditionPercentage:0.#}%（{where}）算能燒，但 {string.Join("、", takers.Select(p => p.Item.Name).Distinct())} " +
                            $"只會一換一、它又撐不到 {ReactorFuel.UsefulSeconds:0} 秒：回收收得下卻被留著，會一直堆著");
                    }
                    // Counted spent while recycling won't take it (above the recycle line): it stays aboard, left out of the
                    // spares (false low-fuel warnings), yet a refuel may still load it as the last resort (12-09 re-check).
                    if (why != null && rod.ConditionPercentage > recycleLine + 0.01f && rod.ConditionPercentage > ReactorFuel.Settings.MinLeft && takers.Count > 0)
                    {
                        unrecyclable.Add($"{rod.Name}#{rod.ID} {rod.ConditionPercentage:0.#}%（{where}）算用完（{why}），但回收只收 {recycleLine:0}% 以下：它會一直留在船上，備用燃料卻不算它");
                    }
                }
                if (why == null ||!ReactorFuel.Settings.Leftovers || rod.ConditionPercentage <= ReactorFuel.Settings.MinLeft || ReactorFuel.RodPlace(rod) != HomePlace.Sub) { continue; }
                // A reactor of the sub on automatic control that rebalances and has more than one slot burns up any leftover it takes.
                var taker = reactors.FirstOrDefault(r => WorldState.IsCrewSub(r.Submarine) && r.GetComponent<Reactor>().AutoTemp && ReactorFuel.Settings.BurnUp && ReactorFuel.Settings.Balance &&
                    r.GetComponent<ItemContainer>().Capacity >= 2 && r.GetComponent<ItemContainer>().CanBeContained(rod));
                if (taker != null) { burnable.Add($"{rod.Name}#{rod.ID} {rod.ConditionPercentage:0.#}%（{where}）算用完（{why}），但 {taker.Name}#{taker.ID} 有空槽就會把它燒完"); }
            }
            Log($"  不在反應爐裡的 {loose} 根：新的 {fresh}、剩的 {left}、用完 {spent}；反應爐裡 {inReactor} 根");
            SmokeResult("燃料棒：每根不在反應爐裡的燃料棒正好屬於一類（新的／剩的／用完）", classes, loose);
            SmokeResult("燃料棒：自動控制、能多放一根的反應爐收得下的剩棒，不會被當成用完拿去回收", burnable, loose);
            SmokeResult($"燃料棒：回收收得下、卻算能燒的剩棒總有反應爐會裝（能多放一根燒完，或撐得到 {ReactorFuel.UsefulSeconds:0} 秒值得專程換）", stranded, loose);
            SmokeResult("燃料棒：算用完的燃料棒都是回收收得下的（回收線以上的留著當最後的備用）", unrecyclable, loose);
            SmokeResult("燃料棒：反應爐裡每根燃料棒的燃料量都讀得出（大於 0）", heat, inReactor);
        }

        /// <summary>One reactor's plan as the swap would make it now, against the reactor's real rods and the rods aboard.</summary>
        private static void RodPlanSmoke(Item reactorItem)
        {
            var plan = ReactorFuel.ProbePlan(reactorItem, out var candidates);
            var reactor = reactorItem.GetComponent<Reactor>();
            var container = reactorItem.GetComponent<ItemContainer>();
            if (plan == null)
            {
                Log($"  反應爐 {At(reactorItem)}：不是燃料管理在看的（{HomeScope.PlaceName(HomeScope.PlaceOf(reactorItem.Submarine))}的）");
                return;
            }
            string Rod(Item r) => r == null ? "（無）" : $"{r.Name}#{r.ID} {r.ConditionPercentage:0.#}%";
            Log($"  反應爐 {At(reactorItem)}：{(reactor.AutoTemp ? "自動" : "手動")}{(reactor.CurrentlyControlledBySignals ? "、訊號控制" : "")}、槽 {container.Inventory.AllItems.Count()}/{container.Inventory.Capacity}、" +
                $"燃料棒 {string.Join("、", ReactorFuel.Rods(container).Select(Rod))}｜每根每秒 {plan.Rate:0.###}%、燃料量 {plan.Total:0}、需要 {plan.Needed:0}、留下撐得住 {plan.Rest:0}｜" +
                $"{(plan.Due ? "該補" : "不用補")}、{(plan.Add ? "加在旁邊" : $"一換一（{plan.AddWhyNot}）")}、拿出 {Rod(plan.Worn)}｜會選 {Rod(plan.Choice)}{(plan.FromStation ? "（哨站的）" : "")}" +
                $"{(plan.Choice != null ? !plan.Covers ? "，沒有一根撐得住" : plan.Useful ? $"，撐得住、撐得到 {ReactorFuel.UsefulSeconds:0} 秒" : $"，撐得住但撐不到 {ReactorFuel.UsefulSeconds:0} 秒" : "")}" +
                $"{(plan.Fullest ? "（挑最滿的）" : "")}｜可選 {candidates.Count} 根（剩的 {plan.Leftovers}、新的 {plan.News}）｜剩棒加進去：{ReactorFuel.BurnUpWhyNot(reactorItem, candidates.OrderBy(c => c.ConditionPercentage).FirstOrDefault()) ?? "可以"}");
            string name = $"{reactorItem.Name}#{reactorItem.ID}";
            var wrong = new List<string>();
            // Two rods at once only where automatic control rebalances the heat (the room caught fire in 2.11.0).
            if (plan.Add && (!reactor.AutoTemp || reactor.CurrentlyControlledBySignals || !ReactorFuel.Settings.Balance)) { wrong.Add($"{name}：手動／訊號控制或沒有 balance 卻要加第二根"); }
            if (plan.Add && !ReactorFuel.Room(container)) { wrong.Add($"{name}：沒有空槽卻要加在旁邊"); }
            if (plan.Add && plan.Worn != null) { wrong.Add($"{name}：加在旁邊卻要拿出 {Rod(plan.Worn)}"); }
            if (!plan.Add && plan.Due && plan.Weakest != null && plan.Worn != plan.Weakest) { wrong.Add($"{name}：一換一卻不是拿出最少的 {Rod(plan.Weakest)}（{Rod(plan.Worn)}）"); }
            SmokeResult($"燃料棒：{name} 的加棒方式和空槽、控制方式一致", wrong, 1);

            var choice = new List<string>();
            if (plan.Choice != null)
            {
                var holder = plan.Choice.GetRootInventoryOwner() as Character;
                if (holder != null && !Config.IsManagedBot(holder)) { choice.Add($"{name} 會從 {holder.Name}（不是 CWP 的 bot）身上拿 {Rod(plan.Choice)}"); }
                bool useful = ReactorFuel.UsefulIn(plan, plan.Choice);
                // Only a last resort at or below the recycle line (not worth the trip, nothing better there) may be one the
                // empties would take; anything above it they never take, so it must count as fuel.
                bool recyclable = plan.Choice.ConditionPercentage <= ReactorFuel.SpentAt(plan.Choice.Prefab) + 0.01f;
                if (!ReactorFuel.WantsToBurn(plan.Choice) && (useful || !ReactorFuel.Settings.Leftovers || !recyclable)) { choice.Add($"{name} 會裝 {Rod(plan.Choice)}，但它被算成用完（{ReactorFuel.BurnWhyNot(plan.Choice)}）：回收會搶走它"); }
                if (!container.CanBeContained(plan.Choice)) { choice.Add($"{name} 放不進 {Rod(plan.Choice)}"); }
                bool covers = ReactorFuel.LastsIn(plan, plan.Choice) && plan.Rest + ReactorFuel.HeatIn(reactorItem, plan.Choice) >= plan.Needed;
                // leftovers="false" chooses by heat alone (2.20.6) and doesn't judge cover: only the checks above apply.
                if (!ReactorFuel.Settings.Leftovers) { candidates.Clear(); }
                else if (plan.Covers != covers) { choice.Add($"{name}：{Rod(plan.Choice)} 說{(plan.Covers ? "" : "不")}撐得住，實際留下 {plan.Rest:0} + {ReactorFuel.HeatIn(reactorItem, plan.Choice):0}、需要 {plan.Needed:0}"); }
                else if (plan.Covers && plan.Useful != useful) { choice.Add($"{name}：{Rod(plan.Choice)} 說{(plan.Useful ? "" : "不")}值得專程換，每秒 {plan.Rate:0.###}% 實際{(useful ? "" : "不")}撐得到 {ReactorFuel.UsefulSeconds:0} 秒"); }
                // The same pool (the sub's, or the station's when drawn from there). A rod that barely outlasts the lead is no
                // choice while one worth the trip would do (12-09 review: the refuel was due again within seconds, a top-priority
                // trip every couple of minutes); among rods of the same heat and kind, the most used in peace, else the fullest.
                bool stationPool = plan.FromStation;
                foreach (var other in candidates.Where(c => c != plan.Choice && (ReactorFuel.RodPlace(c) == HomePlace.Station) == stationPool))
                {
                    bool otherCovers = ReactorFuel.LastsIn(plan, other) && plan.Rest + ReactorFuel.HeatIn(reactorItem, other) >= plan.Needed;
                    bool otherUseful = otherCovers && ReactorFuel.UsefulIn(plan, other);
                    if (plan.Covers && !useful && otherUseful) { choice.Add($"{name} 選 {Rod(plan.Choice)}（撐不到 {ReactorFuel.UsefulSeconds:0} 秒，很快又要再換），但 {Rod(other)}（{At(other)}）撐得到"); }
                    bool sameHeat = Math.Abs(ReactorFuel.HeatIn(reactorItem, other) - ReactorFuel.HeatIn(reactorItem, plan.Choice)) < 0.01f;
                    if (plan.Covers && otherCovers && useful == otherUseful && sameHeat &&
                        (plan.Fullest ? other.ConditionPercentage > plan.Choice.ConditionPercentage + 0.01f : other.ConditionPercentage < plan.Choice.ConditionPercentage - 0.01f))
                    {
                        choice.Add($"{name} 選 {Rod(plan.Choice)}，但 {Rod(other)}（{At(other)}）{(plan.Fullest ? "更滿" : "用得更多")}也撐得住");
                    }
                    if (!plan.Covers && otherCovers) { choice.Add($"{name}：說沒有一根撐得住，但 {Rod(other)} 撐得住"); }
                }
                if (plan.FromStation && candidates.Any(c => ReactorFuel.RodPlace(c) != HomePlace.Station)) { choice.Add($"{name} 船上還有自己的燃料棒，卻向哨站借 {Rod(plan.Choice)}"); }
            }
            else if (candidates.Count > 0 && ReactorFuel.Settings.Leftovers && !plan.FromStation && candidates.Any(c => ReactorFuel.RodPlace(c) != HomePlace.Station))
            {
                choice.Add($"{name}：船上有 {candidates.Count} 根放得進的燃料棒，卻一根都沒選");
            }
            SmokeResult($"燃料棒：{name} 先用剩的、選的那根和其餘的撐得住 {ReactorFuel.Settings.Lead:0} 秒的負載", choice, candidates.Count);

            // Overheating: what comes out leaves what the load needs (and, burning down, keeps the rods that last).
            var surplus = ReactorFuel.Surplus(container, ReactorFuel.NeededNow(reactor));
            float rest = ReactorFuel.LiveRods(container).Where(r => !surplus.Contains(r)).Sum(r => ReactorFuel.HeatIn(reactorItem, r));
            var relief = new List<string>();
            if (surplus.Count > 0 && rest < ReactorFuel.NeededNow(reactor)) { relief.Add($"{name}：過熱時拿出 {string.Join("、", surplus.Select(Rod))} 後只剩 {rest:0}，負載要 {ReactorFuel.NeededNow(reactor):0}"); }
            if (surplus.Count > 0) { Log($"  {name} 過熱時會拿出：{string.Join("、", surplus.Select(Rod))}（留下 {rest:0}）"); }
            SmokeResult($"燃料棒：{name} 過熱時拿出多的之後，留下的撐得住現在的負載", relief, Math.Max(surplus.Count, 1));
        }
    }
}
