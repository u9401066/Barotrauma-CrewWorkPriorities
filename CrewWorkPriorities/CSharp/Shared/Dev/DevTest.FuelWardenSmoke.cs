// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.FuelWardenSmoke.cs
// contract 2.21.0 (base commit; called from DevTest.Checks.cs and DevTest.LiveCheck.cs), filled by WP8 fuel. Read-only.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The smoke check of 2.21's reactor warden on this sub's real reactors and rods: predicted burn against the measured one, every warden near its reactor with the next rod staged, swaps at about 0 %, no far errand given to a warden.</summary>
    internal static partial class DevTest
    {
        /// <summary>Runs the fuel warden checks on every reactor present (read-only: it only reads the reactors, the rods, the leases and the warden's record of this round).</summary>
        private static void FuelWardenSmoke()
        {
            if (Submarine.MainSub == null || !Config.IsAuthority || !ReactorFuel.Settings.Enabled)
            {
                FuelLog("燃料留守冒煙：沒有回合或燃料管理關閉，略過", Color.Orange);
                return;
            }
            var reactors = Item.ItemList.Where(i => !i.Removed && !WorldState.IsDecor(i) && i.GetComponent<Reactor>() != null &&
                i.GetComponent<ItemContainer>()?.Inventory != null && WorldState.IsCrewSub(i.Submarine)).ToList();
            FuelLog($"燃料留守冒煙：反應爐 {reactors.Count} 座｜warden={ReactorFuel.Settings.Warden}{(ReactorFuel.Legacy ? "（本回合 legacy）" : "")} 工作板燃料={(WorkBoard.IsOn(WorkKind.Fuel) ? "開" : WorkBoard.IsShadow(WorkKind.Fuel) ? "影子" : "關")} " +
                $"horizon={ReactorFuel.Settings.Horizon:0} leash={ReactorFuel.Settings.Leash:0} margin={ReactorFuel.Settings.Margin:0} swapat={ReactorFuel.Settings.SwapAt:0.#} lastswapat={ReactorFuel.Settings.LastSwapAt:0.#} stage={ReactorFuel.Settings.Stage} stagewalk={ReactorFuel.Settings.StageWalk:0} chain={ReactorFuel.Settings.Chain}");
            var live = ReactorFuel.LiveWardens();
            FuelBurnSmoke(reactors);
            FuelWardenNowSmoke(live);
            FuelRecordSmoke();
            FuelCoverSmoke(reactors, live);
            FuelSpentSmoke(reactors);
        }

        /// <summary>A line for the dev harness only (cwp_board check prints failures and its summary, nothing else).</summary>
        private static void FuelLog(string text, Color? color = null)
        {
            if (!liveRun) { Log(text, color); }
        }

        /// <summary>
        /// S1: vanilla's formula (fission / 100 × GetFuelConsumption points a second per live rod) against the burn measured
        /// on the reactor's weakest rod over the same seconds, within 15 % when the fission held steady; and the safe clock
        /// against the game (no critical rod burnt out, untouched and under the same control, before its safe time). The
        /// lines list what changes the burn: talents, the reactor's own rate, rod quality, the outpost exemption.
        /// </summary>
        private static void FuelBurnSmoke(List<Item> reactors)
        {
            var off = new List<string>();
            int steady = 0;
            foreach (var item in reactors)
            {
                var reactor = item.GetComponent<Reactor>();
                var container = item.GetComponent<ItemContainer>();
                float k = ReactorFuel.Consumption(reactor);
                var rods = ReactorFuel.LiveRods(container).ToList();
                string quality = string.Join("、", rods.Select(r => $"{r.Name}（{r.Condition:0}/{r.MaxCondition:0} 點，品質 {r.Quality}）"));
                FuelLog($"  {At(item)}（{item.Prefab.Identifier}，{item.Prefab.ContentPackage?.Name ?? "?"}）：每根每秒 {k:0.###} 點 × 分裂率/100（原設定 {reactor.FuelConsumptionRate:0.###}" +
                    $"{(Math.Abs(k - reactor.FuelConsumptionRate) > 0.0001f ? "，天賦調整過" : "")}）、分裂率 {reactor.FissionRate:0}{(ReactorFuel.Exempt(item) ? "、停靠友善哨站（不燒）" : "")}｜{quality}");
                if (ReactorFuel.BurnSample(item, out float measured, out float predicted, out bool still) && still && predicted > 0f)
                {
                    steady++;
                    float miss = Math.Abs(measured - predicted) / predicted;
                    FuelLog($"    量到每根每秒 {measured:0.####} 點、公式 {predicted:0.####} 點（差 {miss:P0}）");
                    if (miss > 0.15f) { off.Add($"{At(item)}：量到每根每秒 {measured:0.####} 點，原版公式算 {predicted:0.####} 點（差 {miss:P0}；燃料棒 {quality}）"); }
                }
            }
            if (steady > 0) { SmokeResult("燃料留守 S1：原版公式算的燃燒速度和量到的差不到 15%（分裂率穩定時）", off, steady); }
            else { FuelLog("  S1：這段時間沒有分裂率穩定的量測（略過）"); }
            // The safe clock against the game: no critical rod burnt out (untouched, control unchanged) before its safe time.
            if (ReactorFuel.ClockDeaths > 0) { SmokeResult("燃料留守：沒有燃料棒比「最快燒完」算的還早燒完", ReactorFuel.ClockMisses.ToList(), ReactorFuel.ClockDeaths); }
            else { FuelLog("  「最快燒完」對照：本回合還沒有燃料棒在沒人動的情況下燒完（略過）"); }
        }

        /// <summary>
        /// S2, S8 (now), S10: every live warden is ours, alive, aboard, not under an order nor outside while unparked, within
        /// its leash or walking back with the walk shrinking, its next rod loadable and claimed (pocket) or reserved (cabinet
        /// beside the reactor); no reactor has a rod job and a warden at once; a warden with a life lease of its own isn't
        /// left holding a rod that ends before it can walk back.
        /// </summary>
        private static void FuelWardenNowSmoke(List<WardenProbe> live)
        {
            var bad = new List<string>();
            var both = new List<string>();
            var life = new List<string>();
            double now = Timing.TotalTime;
            foreach (var p in live)
            {
                var bot = p.Bot;
                string who = $"{bot?.Name ?? "?"}（留守 {At(p.Reactor)}）";
                bool parked = p.Lease.State == LeaseState.Parked;
                var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
                if (bot == null || bot.Removed || bot.IsDead || !Config.IsManagedBot(bot)) { bad.Add($"{who}：不是活著的 CWP bot"); continue; }
                if (!parked && manager != null && Roster.Ordered(manager)) { bad.Add($"{who}：有玩家命令卻沒暫停留守"); }
                if (!parked && (bot.CurrentHull == null || !WorldState.IsAboard(bot, Submarine.MainSub))) { bad.Add($"{who}：人在船外或不在主船上"); }
                // The walk measured now (not the tick's): beyond the leash only while recalled and getting closer.
                float walk = HullChart.Seconds(bot, p.Reactor.CurrentHull);
                if (!parked && walk > p.Leash + 1f && walk > 3f && !(p.Recalled && now - p.BestWalkAt < 5.0))
                {
                    bad.Add($"{who}：離反應爐 {walk:0} 秒路程，超過栓繩 {p.Leash:0} 秒，也沒在往回走");
                }
                if (p.Objective == null || manager == null || !Executor.Alive(manager, p.Objective)) { bad.Add($"{who}：留守的工作不在它的清單上"); }
                if (p.Rod != null)
                {
                    var holder = p.Rod.GetRootInventoryOwner() as Character;
                    if (holder != null && holder != bot) { bad.Add($"{who}：下一根 {At(p.Rod)} 在 {holder.Name} 身上"); }
                    if (holder == bot && !parked && !CarryLedger.Settings.Off && !CarryLedger.HasClaim(bot, p.Rod, "燃料留守")) { bad.Add($"{who}：身上的下一根 {p.Rod.Name} 沒有在攜帶登記上保留（整理會收走）"); }
                    if (p.Cabinet != null && holder == null && ReactorFuel.Settings.Stage == "auto" &&
                        (p.Rod.Container != p.Cabinet || HullChart.Seconds(p.Cabinet.CurrentHull, p.Reactor.CurrentHull) > ReactorFuel.Settings.StageWalk + 0.5f))
                    {
                        bad.Add($"{who}：保留的下一根 {At(p.Rod)} 不在 {ReactorFuel.Settings.StageWalk:0} 秒內的櫃子 {At(p.Cabinet)} 裡");
                    }
                }
                if (!parked && Leases.Of(bot) is BoardLease held && held != p.Lease && held.Class == WorkClass.Life &&
                    ReactorFuel.WardenViewOf(p.Reactor, out _, out float safe, out _, out _, out _, out _, out _, out _, out _, out _, out _, out _) &&
                    safe < walk + ReactorFuel.Settings.Margin)
                {
                    life.Add($"{who}：拿著救人的工作（{WorkKinds.Label(held.Kind)}），燃料棒最快 {safe:0} 秒燒完、走回去 {walk:0} 秒，卻沒交接也沒提早換");
                }
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.AIController is not HumanAIController ai) { continue; }
                foreach (var watch in ai.ObjectiveManager.Objectives.OfType<AIObjectiveFuelWatch>())
                {
                    if (ReactorFuel.RodJobOn(watch.ReactorItem) is string job) { both.Add($"{At(watch.ReactorItem)}：{c.Name} 在留守，同時 {job}"); }
                }
            }
            SmokeResult("燃料留守 S2：每個留守的人都在船上、在栓繩內（或正往回走）、下一根還在且有保留", bad, live.Count);
            SmokeResult("燃料留守 S8：同一座反應爐不會同時有留守和 2.20.7 的換棒工作", both, live.Count + 1);
            SmokeResult("燃料留守 S10：拿著救人工作的留守者，燃料棒撐不到走回去時已交接或提早換", life, live.Count);
        }

        /// <summary>
        /// From this round's warden record: S3 every swap at the swap point pulled at ≤ 2 %, or the rod really had no more
        /// than the swap seconds left by the burn measured on the rods (a high burn); S5 no warden seen outside or off the sub while minding unparked; S7 no warden ended with under 10 s on the
        /// rod without a swap; S9 no recall → near → recall within 60 s.
        /// </summary>
        private static void FuelRecordSmoke()
        {
            var records = ReactorFuel.WardenRecords;
            var pulled = new List<string>();
            var far = new List<string>();
            var ends = new List<string>();
            var cycles = new List<string>();
            // The swap point is set by vanilla's formula; the rod's real time left comes from the burn measured on the rods.
            float slack = 2f * Math.Max(ReactorFuel.Settings.SwapAt, ReactorFuel.Settings.LastSwapAt) + 2f;
            foreach (var r in records)
            {
                if (r.Kind == WardenEvent.Swap && r.Value > 2f && !float.IsNaN(r.Measured) && r.Measured > slack)
                {
                    pulled.Add($"{r.Bot} 在 {r.Reactor} 剩 {r.Value:0.0}% 就換了：公式算約 {r.Seconds:0} 秒，照量到的燒法其實還有約 {r.Measured:0} 秒");
                }
                if (r.Kind == WardenEvent.FarWork) { far.Add($"{r.Bot} 留守 {r.Reactor} 時跑到船外或別處（在做 {r.Detail}）"); }
                if (r.Kind == WardenEvent.End && r.Value < 10f && !r.Covered) { ends.Add($"{r.Bot} 不再留守 {r.Reactor} 時燃料棒只剩約 {r.Value:0} 秒，沒換也沒提早換（{r.Detail}）"); }
            }
            var byPair = records.Where(r => r.Kind == WardenEvent.Recall || r.Kind == WardenEvent.Near).GroupBy(r => (r.Reactor, r.Bot));
            foreach (var g in byPair)
            {
                var list = g.ToList();
                for (int i = 2; i < list.Count; i++)
                {
                    if (list[i - 2].Kind == WardenEvent.Recall && list[i - 1].Kind == WardenEvent.Near && list[i].Kind == WardenEvent.Recall && list[i].Time - list[i - 2].Time < 60.0)
                    {
                        cycles.Add($"{g.Key.Bot} 在 {g.Key.Reactor}：{list[i].Time - list[i - 2].Time:0} 秒內叫回、放開、又叫回");
                    }
                }
            }
            int swaps = records.Count(r => r.Kind == WardenEvent.Swap || r.Kind == WardenEvent.Early);
            FuelLog($"  本回合留守紀錄 {records.Count} 筆：換 {swaps} 次、結束 {records.Count(r => r.Kind == WardenEvent.End)} 次、危險 {records.Count(r => r.Kind == WardenEvent.Danger)} 次、沒人能留守 {records.Count(r => r.Kind == WardenEvent.Fallback)} 次");
            SmokeResult("燃料留守 S3：留守換棒都在剩 2% 以下（提早換的都說了原因）", pulled, swaps);
            SmokeResult("燃料留守 S5：留守期間沒跑到船外或別處", far, records.Count(r => r.Kind == WardenEvent.Grant));
            SmokeResult("燃料留守 S7：燃料棒剩不到 10 秒時結束留守，之前都換過或提早換了", ends, records.Count(r => r.Kind == WardenEvent.End));
            SmokeResult("燃料留守 S9：沒有 60 秒內叫回、放開、又叫回", cycles, records.Count(r => r.Kind == WardenEvent.Recall));
        }

        /// <summary>
        /// S4 and S6: every swap-only reactor of the main sub with its rod inside the horizon and a loadable next rod has a
        /// warden, a logged danger, a logged fallback, or an open offer younger than the 5 s wait; no warden holds a reactor
        /// while a danger is on.
        /// </summary>
        private static void FuelCoverSmoke(List<Item> reactors, List<WardenProbe> live)
        {
            if (!ReactorFuel.Fixes)
            {
                FuelLog("  S4/S6：工作板的燃料留守沒開（照 2.20.7），略過");
                return;
            }
            var uncovered = new List<string>();
            var danger = new List<string>();
            double now = Timing.TotalTime;
            int looked = 0;
            foreach (var item in reactors.Where(r => r.Submarine == Submarine.MainSub))
            {
                if (!ReactorFuel.WardenViewOf(item, out float expected, out float safe, out bool swapOnly, out var critical, out var next, out string why,
                    out _, out _, out bool published, out double fallbackAt, out double dangerAt, out double since)) { continue; }
                bool minded = live.Any(p => p.Reactor == item);
                if (minded && why != null) { danger.Add($"{At(item)}：{why}，{live.First(p => p.Reactor == item).Bot?.Name} 還在留守"); }
                if (!swapOnly || critical == null || next == null || !(expected <= ReactorFuel.Settings.Horizon)) { continue; }
                looked++;
                bool waiting = published && !double.IsNaN(since) && now - since <= 6.0;
                if (minded || waiting || now - fallbackAt < 10.0 || (why != null && now - dangerAt < 10.0)) { continue; }
                uncovered.Add($"{At(item)}：{critical.Name} 約 {expected:0} 秒（最快 {safe:0} 秒）燒完、下一根 {At(next)} 在，卻沒人留守、沒記危險也沒記退回 2.20.7");
            }
            SmokeResult("燃料留守 S4：只能一換一、快燒完又有下一根的反應爐都有人留守，或記了危險／退回 2.20.7", uncovered, looked);
            SmokeResult("燃料留守 S6：有危險時沒人留守", danger, Math.Max(live.Count, 1));
        }

        /// <summary>
        /// No rod is both the one a warden would load next (the warden's choice) and counted spent by the leftover rules (the
        /// empties would recycle it). A rod already staged is fuel by rule, so only the choice is looked at.
        /// </summary>
        private static void FuelSpentSmoke(List<Item> reactors)
        {
            // Shadow or off: nothing is loaded by a warden (2.20.7's leftover rules stand).
            if (!ReactorFuel.Fixes) { return; }
            var bad = new List<string>();
            var rods = new List<Item>();
            foreach (var item in reactors)
            {
                if (ReactorFuel.WardenViewOf(item, out _, out _, out _, out _, out var next, out _, out _, out _, out _, out _, out _, out _) && next != null &&
                    !ReactorFuel.IsStaged(next)) { rods.Add(next); }
            }
            foreach (var rod in rods.Distinct())
            {
                if (!ReactorFuel.WantsToBurn(rod)) { bad.Add($"{At(rod)} {rod.ConditionPercentage:0.#}%：留守會裝它，卻被算成用完（{ReactorFuel.BurnWhyNot(rod)}）"); }
            }
            SmokeResult("燃料留守：留守會裝的燃料棒沒有被算成用完", bad, rods.Count);
        }
    }
}
