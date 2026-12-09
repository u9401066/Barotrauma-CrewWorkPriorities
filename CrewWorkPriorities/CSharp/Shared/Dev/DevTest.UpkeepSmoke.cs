using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The smoke check for 2.20.7's home upkeep, run inside the round on what is really loaded: every repairable device,
    /// machine, spare and reactor of home (the sub, and our station while it is joined), other mods' included. It doesn't
    /// restate the rules; it asks whether the parts that must agree do: an overhaul target someone can do and vanilla's
    /// own repair really takes (through the patch), the swap a machine starts and the check right before the swap, the
    /// station's spare count and the machines' own choice, a shortage with a restock or a stated reason (and a cabinet that
    /// takes it), the pulled rod against the recycle recipe read from the rod itself, a rod in one class only. Each failure
    /// names the devices or items.
    /// </summary>
    internal static partial class DevTest
    {
        private static void UpkeepSmoke()
        {
            var sub = Submarine.MainSub;
            if (sub == null)
            {
                Log("保養煙霧測試：沒有回合，略過", Color.Orange);
                return;
            }
            var station = HomeScope.Station;
            Log($"保養煙霧測試：船 {sub.Info?.Name}｜{(station != null ? $"自家哨站 {HomeScope.StationName(station)}（{(HomeScope.Joined ? "已接上" : "沒接上")}）" : "沒有自家哨站")}" +
                $"｜停靠 {WorldState.Docked}、不會損耗的停靠 {Upkeep.DockedSafe}、{Upkeep.Busy() ?? "平時"}");
            OverhaulSmoke();
            MachineSmoke();
            RestockSmoke(station);
            ReactorSmoke();
            foreach (var line in Upkeep.Summary().Split('\n')) { Log($"  {line}"); }
        }

        private static string UpkeepLabel(Item i) =>
            i == null ? "（無）" : $"{i.Name}#{i.ID}（{HomeScope.PlaceName(HomeScope.PlaceOf(i.Submarine))} {Storage.HullName(i.CurrentHull)}）";

        /// <summary>Every device of home: why it isn't overhauled now; and each that could be, whether anyone can do it and vanilla really takes it.</summary>
        private static void OverhaulSmoke()
        {
            double now = Timing.TotalTime;
            var devices = Item.RepairableItems.Where(Upkeep.OverhaulKind).ToList();
            var why = devices.GroupBy(i => Upkeep.OverhaulWhyNotFor(i, now) ?? "現在會整修").OrderByDescending(g => g.Count());
            Log($"整修：家裡 {devices.Count} 個裝置｜{string.Join("、", why.Select(g => $"{g.Key} {g.Count()}"))}");
            float line = Upkeep.Settings.Overhaul;
            var worn = devices.Where(i => line > 0f && i.Condition > 0f && Upkeep.OnlyOverhaul(i) && i.ConditionPercentage < line).ToList();
            var bots = Character.CharacterList.Where(c => c.IsBot && !c.IsDead && !c.Removed && Config.IsManagedBot(c) && c.AIController is HumanAIController).ToList();
            var nobody = new List<string>();
            var still = new List<string>();
            var refused = new List<string>();
            var leaky = new List<string>();
            var kept = new List<string>();
            int probed = 0;
            foreach (var item in worn)
            {
                // The best hand by vanilla's own success, among those whose repair jobs take this device at all.
                var able = bots.Select(c => (Bot: c, Skill: item.Repairables.Average(r => r.DegreeOfSuccess(c)), Jobs: RepairLoops(c, item)))
                    .Where(x => x.Jobs.Count > 0).OrderByDescending(x => x.Skill).ToList();
                if (able.Count == 0 || able[0].Skill < Upkeep.SkilledEnough)
                {
                    nobody.Add($"{UpkeepLabel(item)} {item.ConditionPercentage:0}%（最高成功率 {(able.Count > 0 ? able[0].Skill : 0f):0.00}{(able.Count == 0 ? "，沒有人的工作清單有這種維修" : "")}）");
                    continue;
                }
                var (bot, skill, loops) = able[0];
                // Vanilla's repair job ranks a target at 0 below 1 (AIObjectiveLoop.GetPriority): the bot would stand there for ever.
                float target = AIObjectiveRepairItems.GetTargetPriority(item, bot, AIObjectiveRepairItems.RequiredSuccessFactor);
                if (target < 1f) { still.Add($"{UpkeepLabel(item)} {item.ConditionPercentage:0}%（{bot.Name} 目標優先度 {target:0.00}）"); }
                if (probed >= 12) { continue; }
                probed++;
                bool inHand = loops.Any(l => l.Objectives.ContainsKey(item)) || bot.SelectedItem == item;
                bool clear = Dispatch.MayRepairAt(bot, item, quiet: true) && AIObjectiveRepairItems.ViableForRepair(item, bot, (HumanAIController)bot.AIController, false, true) &&
                    !AIObjectiveRepairItems.IsItemRepairedByAnother(bot, item) && !DamageControl.WaitsForPumps(item) && !FireSafety.ShutIn(item.CurrentHull);
                var (given, notGiven, _) = Upkeep.ProbeOverhaul(bot, item);
                if (clear && !given) { refused.Add($"{UpkeepLabel(item)} {item.ConditionPercentage:0}%（給了 {bot.Name}，原版還是不收）"); }
                if (!inHand && notGiven) { leaky.Add($"{UpkeepLabel(item)} {item.ConditionPercentage:0}%（沒給 {bot.Name} 也收了）"); }
                // Given and then stopped (left port, a fight, stalled): vanilla's job must not keep it and repair it at full rank.
                if (!inHand && given && !Upkeep.Overhauling(bot))
                {
                    var (held, released) = Upkeep.ProbeRelease(bot, item);
                    if (held && !released) { kept.Add($"{UpkeepLabel(item)} {item.ConditionPercentage:0}%（{bot.Name} 的維修工作還留著它）"); }
                }
            }
            Check("整修：每個可整修的磨損裝置都有人做得了（技能夠、工作清單有那種維修）", nobody.Count == 0, Few(nobody));
            Check("整修：原版的維修真的會去修（目標優先度 ≥ 1，否則被派的人站著不動）", still.Count == 0, Few(still));
            Check($"整修：指派了，原版的 IsValidTarget（含 CWP 的補丁）就收（試了 {probed} 個）", refused.Count == 0, Few(refused));
            Check("整修：沒指派的人，原版照樣不收「幾乎滿」的裝置（放寬只給被派的那個人）", leaky.Count == 0, Few(leaky));
            Check("整修：放下或暫停的整修，原版的維修工作不再留著那個裝置（不會照一般維修的優先度修完）", kept.Count == 0, Few(kept));
        }

        /// <summary>The bot's own repair jobs that take this device (vanilla's mechanical/electrical split).</summary>
        private static List<AIObjectiveRepairItems> RepairLoops(Character c, Item item)
        {
            var manager = ((HumanAIController)c.AIController).ObjectiveManager;
            return manager.Objectives.OfType<AIObjectiveRepairItems>().Where(l => !manager.IsOrder(l) &&
                (l.RelevantSkill.IsEmpty || item.Repairables.Any(r => r.RequiredSkills.Any(s => s.Identifier == l.RelevantSkill)))).ToList();
        }

        /// <summary>Every machine of home: the swap it would start against the check right before the swap, its spares against the station's count, its room.</summary>
        private static void MachineSmoke()
        {
            var probes = Refuel.ProbeMachines();
            foreach (var p in probes)
            {
                Log($"  機器 {UpkeepLabel(p.Machine)}：{(p.Oxygen ? "供氧" : "燃料")} {p.Level:0}%（門檻 {p.Threshold:0}、離家 {p.Leave:0}）" +
                    $"{(p.Due ? "，該換了" : p.TopUp ? "，離家前要補滿" : "")}{(p.Spare != null ? $" → 會拿 {UpkeepLabel(p.Spare)} {p.Spare.ConditionPercentage:0}%" : "")}" +
                    $"{(p.Fitting == 0 ? "，家裡沒有任何放得進去的東西" : $"，放得進去的 {p.Fitting} 個")}{(p.Wanted ? "" : "（設定不管）")}");
            }
            // The bot walks over with the spare and the check at the machine turns it back: it would do that for ever.
            var turned = probes.Where(p => p.Spare != null && p.Recheck != null).Select(p => $"{UpkeepLabel(p.Machine)} {p.Level:0}% 拿 {p.Spare.Name} {p.Spare.ConditionPercentage:0}%：「{p.Recheck}」").ToList();
            Check("換燃料：會派人去換的，到了機器前不會說「不用換」（派工和換之前的再確認一致）", turned.Count == 0, Few(turned));
            // A station machine due with nothing it can take, while the station's own count says it has spares of that kind.
            var stock = Refuel.StationStock();
            var miscount = probes.Where(p => p.Place == HomePlace.Station && p.Wanted && p.Due && !p.Busy && p.Spare == null)
                .Select(p => (p, Line: stock.FirstOrDefault(l => l.Oxygen == p.Oxygen))).Where(x => x.Line != null && x.Line.Have > 0)
                .Select(x => $"{UpkeepLabel(x.p.Machine)} {x.p.Level:0}%：哨站說有 {x.Line.Have} 個{x.Line.Name}，它卻一個都拿不到").ToList();
            Check("哨站備品：機器該換卻拿不到時，整備清單的備品數也不會說有（同一套「能不能用」）", miscount.Count == 0, Few(miscount));
            var settings = new List<string>();
            if (Refuel.Settings.LeaveOxygen > 0f && Refuel.Settings.LeaveOxygen <= Refuel.Settings.Oxygen) { settings.Add($"leaveoxygen {Refuel.Settings.LeaveOxygen:0} ≤ oxygen {Refuel.Settings.Oxygen:0}"); }
            if (Refuel.Settings.LeaveFuel > 0f && Refuel.Settings.LeaveFuel <= Refuel.Settings.Fuel) { settings.Add($"leavefuel {Refuel.Settings.LeaveFuel:0} ≤ fuel {Refuel.Settings.Fuel:0}"); }
            Check("離家補滿：離家標準高於平常的換燃料門檻（否則永遠不會補）", settings.Count == 0, string.Join("、", settings));
            // The air warning names the room's own oxygen machine, never one in another room.
            var wrongRoom = new List<string>();
            foreach (var hull in Hull.HullList.Where(h => !h.Removed && HomeScope.IsLifeHome(h.Submarine)))
            {
                var m = Refuel.RoomMachineItem(hull, out _);
                if (m != null && m.CurrentHull != hull) { wrongRoom.Add($"{Storage.HullName(hull)} → {UpkeepLabel(m)}"); }
            }
            var missed = probes.Where(p => p.Oxygen && p.Machine.CurrentHull != null && Refuel.RoomMachineItem(p.Machine.CurrentHull, out _) == null).Select(p => UpkeepLabel(p.Machine)).ToList();
            Check("空氣警告：每個房間報的是自己房間的供氧機器，每台供氧機器都算在它的房間", wrongRoom.Count == 0 && missed.Count == 0, Few(wrongRoom.Concat(missed).ToList()));
        }

        /// <summary>Each kind of the station's spares below its reserve: a restock or a stated reason, and a cabinet in the station that takes it.</summary>
        private static void RestockSmoke(Submarine station)
        {
            if (station == null || !HomeScope.Joined)
            {
                Log("哨站補貨：沒有接上自家哨站，略過");
                return;
            }
            var carrier = Character.CharacterList.FirstOrDefault(c => c.IsBot && !c.IsDead && Config.IsManagedBot(c) && WorldState.IsAboard(c, Submarine.MainSub));
            var noCabinet = new List<string>();
            var belowKeep = new List<string>();
            foreach (var line in Refuel.StationStock())
            {
                string why = Upkeep.RestockWhyNot(line, false, out int keep);
                var sample = line.SubSpares.FirstOrDefault();
                bool medical = sample != null && Upkeep.MedicalIngredient(sample.Prefab);
                Log($"  哨站補貨：{line.Name} 哨站 {line.Have}/{line.Reserve}、船上 {line.SubSpares.Count} 個（留 {keep}{(medical ? "，含醫療材料的份" : "")}）→ {why ?? "會搬"}");
                if (why != null || sample == null) { continue; }
                if (line.SubSpares.Count - 1 < keep) { belowKeep.Add($"{line.Name}：船上 {line.SubSpares.Count} 個、要留 {keep}"); }
                if (carrier != null && Upkeep.ProbeCabinet(carrier, sample) == null) { noCabinet.Add($"{UpkeepLabel(sample)}"); }
            }
            Check("哨站補貨：說要搬的，哨站有櫃子放得下（不會搬了又放不下）", noCabinet.Count == 0, Few(noCabinet));
            Check("哨站補貨：搬了之後船上不會低於它要留的數量", belowKeep.Count == 0, Few(belowKeep));
        }

        /// <summary>Every reactor of the sub: the rod the swap would pull against the recycle recipe read from the rod; leftovers, spares and spent rods apart.</summary>
        private static void ReactorSmoke()
        {
            var rodPrefabs = ItemPrefab.Prefabs.Where(p => p.Tags.Contains(ReactorFuel.FuelTag)).ToList();
            Log($"燃料棒回收線（從配方讀）：{string.Join("、", rodPrefabs.Select(p => $"{p.Name.Value} {(float.IsNaN(ReactorFuel.RecycleMax(p)) ? "沒有回收配方" : $"{ReactorFuel.RecycleMax(p):0}%")}"))}");
            if (ItemPrefab.Prefabs.TryGet("fuelrod".ToIdentifier(), out ItemPrefab vanillaRod))
            {
                Check("燃料棒：原版燃料棒的回收配方讀得到（10% 以下）", Math.Abs(ReactorFuel.RecycleMax(vanillaRod) - 10f) < 0.01f, $"{ReactorFuel.RecycleMax(vanillaRod)}");
            }
            var tooFull = new List<string>();
            foreach (var reactorItem in Item.ItemList.Where(i => !i.Removed && WorldState.IsCrewSub(i.Submarine) && !WorldState.IsDecor(i) && i.GetComponent<Reactor>() != null))
            {
                var reactor = reactorItem.GetComponent<Reactor>();
                var container = reactorItem.GetComponent<ItemContainer>();
                if (container?.Inventory == null) { continue; }
                float rate = ReactorFuel.RateOf(reactorItem);
                var leftover = Item.ItemList.FirstOrDefault(ReactorFuel.IsLeftover);
                string burn = ReactorFuel.BurnUpWhyNot(reactorItem, leftover);
                Log($"  反應爐 {UpkeepLabel(reactorItem)}：{(reactor.AutoTemp ? "自動" : "手動")}、燃料棒 {string.Join("、", ReactorFuel.Rods(container).Select(r => $"{r.Name} {r.ConditionPercentage:0}%"))}" +
                    $"、每秒 {rate:0.000}%｜剩棒加進去燒：{(leftover == null ? "船上沒有剩棒" : burn ?? "可以")}");
                foreach (var rod in ReactorFuel.LiveRods(container))
                {
                    // The worst case the rule allows: the line, or earlier when the rod would run out within the safety margin first;
                    // 2.21.0: with a warden feeding the reactor, the last-rod swap point at the burn now.
                    float pulled = ReactorFuel.WorstPull(reactorItem, rod);
                    float recycle = ReactorFuel.RecycleMax(rod.Prefab);
                    if (!float.IsNaN(recycle) && ReactorFuel.Settings.Wait && pulled > recycle + 0.01f) { tooFull.Add($"{UpkeepLabel(reactorItem)} 的 {rod.Name}：最多 {pulled:0.#}% 拿出，回收要 {recycle:0}% 以下"); }
                }
            }
            Check("燃料棒：照新規則拿出來的燃料棒不會高於它自己的回收配方（每座反應爐、每根在燒的）", tooFull.Count == 0, Few(tooFull));
            var mixed = new List<string>();
            int spare = 0, left = 0, spent = 0;
            foreach (var rod in Item.ItemList.Where(i => !i.Removed && i.HasTag(ReactorFuel.FuelTag) && WorldState.IsCrewSub(i.Submarine) && i.Container?.GetComponent<Reactor>() == null))
            {
                var (s, l, d) = ReactorFuel.RodKinds(rod);
                if ((s ? 1 : 0) + (l ? 1 : 0) + (d ? 1 : 0) > 1) { mixed.Add($"{UpkeepLabel(rod)} {rod.ConditionPercentage:0}%"); }
                if (s) { spare++; }
                if (l) { left++; }
                if (d) { spent++; }
            }
            Log($"  船上的燃料棒（不在反應爐裡）：能換的 {spare}、剩棒 {left}、用完（可回收）{spent}");
            Check("燃料棒：一根只屬於一類（能換的／剩棒／用完），設定怎麼改都一樣", mixed.Count == 0, Few(mixed));
        }

        /// <summary>The first few of a list for a check's detail, with how many in all.</summary>
        private static string Few(List<string> list) => list.Count == 0 ? "" : $"{list.Count} 個：{string.Join("；", list.Take(8))}{(list.Count > 8 ? "…" : "")}";
    }
}
