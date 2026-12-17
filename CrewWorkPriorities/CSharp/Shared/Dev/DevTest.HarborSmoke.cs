// 2.22.1 P4 station. Called by LiveCheck's group "哨站": smoke and edge checks on this round's real state, read-only, only
// failures print; no logic mirrored from the code under test.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "哨站" (2.22.1 母港自主, P4 station).</summary>
    internal static partial class DevTest
    {
        /// <summary>Seconds into a stay before the machine lists are compared (the upkeep lists new machines every 10 s).</summary>
        private const double HarborSettled = 25.0;

        /// <summary>
        /// The group "哨站": the station's machines against the item scan, the surplus rule on real items, the cleanup filter
        /// on the items it left out, the home domain's five stages against the switches, the docked summary; each P4 switch
        /// one line (surplus, stationstock, stationtidy, summary, departure).
        /// </summary>
        private static void HarborSmoke()
        {
            if (!Config.IsAuthority || !Config.Enabled) { return; }
            HarborMachines();
            HarborSurplus();
            HarborCleanup();
            HarborDomain();
            HarborSummary();
            HarborStock();
            HarborDeparture();
        }

        /// <summary>
        /// "哨站：站上的機器 = 物品掃描 ∩ 哨站": settled in a stay with the station counting for life support, every refuelable
        /// fixed container of the station with a bot-refill slot (the check's own walk of ItemScan's FixedContainer bucket)
        /// is on the machine upkeep's list, and every station machine on that list that can't be picked up is in the bucket.
        /// </summary>
        private static void HarborMachines()
        {
            if (!Refuel.Settings.Enabled || HomeScope.Station == null || !HomeScope.StationLife || !Harbor.InStay || Harbor.StayAge < HarborSettled) { return; }
            var refuelable = "refuelableitem".ToIdentifier();
            var scanned = ItemScan.Of(ScanBucket.FixedContainer).Where(i => !i.Removed && !i.NonInteractable && i.Submarine == HomeScope.Station && i.HasTag(refuelable) &&
                i.GetComponents<ItemContainer>().Any(c => c.Inventory != null && c.ContainableItems != null && c.ContainableItems.Any(r => r.AllowBotRefills))).ToList();
            var unlisted = scanned.Where(i => !Refuel.Knows(i)).Select(i => $"{i.Name}（{i.ID}）").ToList();
            var bucket = new HashSet<Item>(ItemScan.Of(ScanBucket.FixedContainer));
            var unscanned = Refuel.StationMachineItems.Where(i => i.GetComponent<Pickable>() == null && !bucket.Contains(i)).Select(i => $"{i.Name}（{i.ID}）").ToList();
            Check("哨站：站上的機器 = 物品掃描 ∩ 哨站", unlisted.Count == 0 && unscanned.Count == 0,
                $"掃描有、補給沒列：{Few(unlisted)}；補給有、掃描沒有：{Few(unscanned)}（掃描 {scanned.Count} 台）");
        }

        /// <summary>
        /// "哨站：多的東西不碰玩家的": on real items, nothing in a player's hands or pockets, nothing in a player-designated
        /// home (cwp_storage home), nothing a player put down and nothing the armory issued is surplus; every item an open
        /// Surplus carry holds is none of these either. With &lt;HomeFixes surplus="false"&gt;, no Surplus job is offered.
        /// </summary>
        private static void HarborSurplus()
        {
            var bad = new List<string>();
            foreach (var player in Roster.Players.Where(p => p?.Inventory != null && !p.Removed))
            {
                bad.AddRange(player.Inventory.FindAllItems(recursive: true).Where(Harbor.SurplusMay).Select(i => $"{player.Name} 身上的 {i.Name}"));
            }
            foreach (var cabinet in ItemScan.Of(ScanBucket.FixedContainer).Where(c => !c.Removed && c.OwnInventory != null && HomeScope.PlaceOf(c.Submarine) == HomePlace.Sub))
            {
                foreach (var item in cabinet.OwnInventory.AllItems)
                {
                    if ((Storage.PlayerHome(cabinet) || Storage.PlayerPlaced(item) || Armory.IsIssued(item)) && Harbor.SurplusMay(item)) { bad.Add($"{cabinet.Name} 裡的 {item.Name}"); }
                }
            }
            foreach (var (_, item, bot) in Harbor.Carried.Where(c => c.Task == HomeTask.Surplus && !c.Item.Removed))
            {
                bool players = item.GetRootInventoryOwner() is Character holder && holder != bot;
                if (players || Storage.PlayerPlaced(item) || Storage.PlayerHome(item.Container) || Armory.IsIssued(item)) { bad.Add($"搬去哨站的 {item.Name}"); }
            }
            Check("哨站：多的東西不碰玩家的", bad.Count == 0, Few(bad));
            var offered = Fixes.Surplus.On ? new List<string>() : Harbor.Carried.Where(c => c.Task == HomeTask.Surplus && c.Bot == null).Select(c => c.Item.Name).ToList();
            Check($"哨站：<HomeFixes surplus> {(Fixes.Surplus.On ? "開" : "關時不搬多的")}", offered.Count == 0, Few(offered));
        }

        /// <summary>
        /// "哨站：收拾過濾擋住打轉的東西": docked with &lt;HomeFixes stationtidy&gt;, each item the spin detection left out is
        /// no target of vanilla's cleanup for a managed bot at home (vanilla's own static IsValidTarget, with our postfix);
        /// with the switch off nothing is left out by it. Tidy carries hold station things only, and none with the switch off.
        /// </summary>
        private static void HarborCleanup()
        {
            var bot = Roster.Bots.FirstOrDefault(b => b != null && !b.IsDead && HomeScope.IsAtHome(b));
            bool watching = Fixes.StationTidy.On && HomeScope.Joined;
            var spun = FloorSweep.SpunOutItems.Where(i => !i.Removed).ToList();
            if (bot != null && spun.Count > 0)
            {
                var still = spun.Where(i => watching && AIObjectiveCleanupItems.IsValidTarget(i, bot, checkInventory: true)).Select(i => i.Name).ToList();
                var wrong = spun.Where(i => !watching && FloorSweep.HarborRefuses(i, bot)).Select(i => i.Name).ToList();
                Check("哨站：收拾過濾擋住打轉的東西", still.Count == 0 && wrong.Count == 0, $"還會收：{Few(still)}；開關關了還擋：{Few(wrong)}");
            }
            var tidy = Harbor.Carried.Where(c => c.Task == HomeTask.Tidy && !c.Item.Removed).Select(c => c.Item).ToList();
            var notStation = tidy.Where(i => HomeScope.Origin(i, quiet: true) != HomePlace.Station).Select(i => i.Name).ToList();
            var offeredOff = Fixes.StationTidy.On ? new List<string>() : Harbor.Carried.Where(c => c.Task == HomeTask.Tidy && c.Bot == null).Select(c => c.Item.Name).ToList();
            Check($"哨站：<HomeFixes stationtidy> {(Fixes.StationTidy.On ? "開：收納只搬哨站的東西" : "關：沒有哨站收納")}",
                notStation.Count == 0 && offeredOff.Count == 0, $"不是哨站的：{Few(notStation)}；關了還在派：{Few(offeredOff)}");
        }

        /// <summary>
        /// "哨站：母港領域五格照開關回答": the home domain answers all five stages now without an exception, every answer
        /// counts as answered, and each stage is Off exactly when its switch is off (prepare stationstock, respond loop,
        /// recover and report summary); with the switch on it is Ran while docked at our station and Partial away.
        /// </summary>
        private static void HarborDomain()
        {
            var d = new HomeDomain();
            double now = Timing.TotalTime;
            bool docked = HomeScope.Joined && HomeScope.Station != null;
            var cells = new (string Name, bool? On, Stage Answer)[]
            {
                ("準備", Fixes.StationStock.On, d.Prepare(new PrepareContext(now, d.Name))),
                ("察覺", null, d.Detect(new DetectContext(now, d.Name))),
                ("應對", Fixes.DockedLoop.On, d.Respond(new RespondContext(now, d.Name))),
                ("善後", Fixes.DockSummary.On, d.Recover(new RecoverContext(now, d.Name))),
                ("回報", Fixes.DockSummary.On, d.Report(new ReportContext(now, d.Name))),
            };
            var bad = new List<string>();
            foreach (var (name, on, answer) in cells)
            {
                var want = on == false ? StageState.Off : docked ? StageState.Ran : StageState.Partial;
                if (!answer.Answered) { bad.Add($"{name} 沒有回答"); }
                else if (answer.State != want) { bad.Add($"{name} 是 {answer.State}，開關和停靠狀態要 {want}（{answer.Note}）"); }
            }
            Check("哨站：母港領域五格照開關回答", bad.Count == 0, Few(bad));
        }

        /// <summary>
        /// "哨站：停靠摘要": in a stay with &lt;HomeFixes summary&gt;, Harbor.Summary() is a "[CWP 母港]" line; away it is "";
        /// with the switch off it is always "" (2.22.0 has none).
        /// </summary>
        private static void HarborSummary()
        {
            string line = Harbor.Summary();
            if (!Fixes.DockSummary.On) { Check("哨站：<HomeFixes summary> 關時沒有停靠摘要", line.Length == 0, line); }
            else if (Harbor.InStay) { Check("哨站：<HomeFixes summary> 開，停靠時有摘要", line.StartsWith("[CWP 母港]"), line.Length == 0 ? "空的" : line); }
            else { Check("哨站：<HomeFixes summary> 開（不在家時沒有摘要）", line.Length == 0, line); }
        }

        /// <summary>
        /// "哨站：備品": with &lt;HomeFixes stationstock&gt; on, each spare line's target covers at least one per machine, and with the loop
        /// on the old one-at-a-time restock yields (its backlog count is 0); off, no Spares job is offered.
        /// </summary>
        private static void HarborStock()
        {
            if (Fixes.StationStock.On)
            {
                var low = Harbor.SpareLines.Where(l => l.Machines > 0 && l.Target < l.Machines).Select(l => $"{l.Name} 目標 {l.Target}、{l.Machines} 台").ToList();
                bool yields = !Fixes.DockedLoop.On || Upkeep.RestockLeft == 0;
                Check("哨站：<HomeFixes stationstock> 開：備品至少每台一個、舊的補貨讓位", low.Count == 0 && yields,
                    $"{Few(low)}{(yields ? "" : $"；舊補貨還有 {Upkeep.RestockLeft} 件")}");
            }
            else
            {
                var offered = Harbor.Carried.Where(c => c.Task == HomeTask.Spares && c.Bot == null).Select(c => c.Item.Name).ToList();
                Check("哨站：<HomeFixes stationstock> 關時沒有哨站備品工作", offered.Count == 0, Few(offered));
            }
        }

        /// <summary>
        /// "哨站：離港": without the departure recall no bot is putting station things down; with &lt;HomeFixes departure&gt;
        /// off, none at all and the readiness list has no home lines.
        /// </summary>
        private static void HarborDeparture()
        {
            int down = Harbor.PuttingDown;
            if (Fixes.HomeDeparture.On) { Check("哨站：<HomeFixes departure> 開：只在召回時放下哨站的東西", down == 0 || HomeScope.Recall, $"{down} 人在放"); }
            else
            {
                int lines = Readiness.HomeLines().Count;
                Check("哨站：<HomeFixes departure> 關時不放東西、整備沒有家裡的行", down == 0 && lines == 0, $"{down} 人在放、{lines} 行");
            }
        }
    }
}
