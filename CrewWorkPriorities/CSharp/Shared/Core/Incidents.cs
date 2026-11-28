using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// While trace is on, logs crew injuries, device damage, the reactor, damage control and hull state,
    /// and for every open problem why no bot is handling it. Lines repeat only when the situation changes.
    /// </summary>
    internal static class Incidents
    {
        private const double UpdateInterval = 2.0;
        private const double CrewRepeat = 30.0;
        private const double HullInterval = 30.0;
        private const double SummaryInterval = 10.0;
        private const double RepairRepeat = 60.0;
        private const int ListLimit = 6;
        private const string AllFixed = "done";

        private sealed class Entry
        {
            public string State;
            public string Key;
            public double LoggedAt;
        }

        private static double nextUpdate;
        private static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private static readonly HashSet<ushort> deaths = new HashSet<ushort>();
        private static readonly Dictionary<ushort, string> deviceStates = new Dictionary<ushort, string>();
        /// <summary>Reactors that had fuel this round (a spare reactor never fueled isn't worth tracking).</summary>
        private static readonly HashSet<ushort> fueledReactors = new HashSet<ushort>();
        private static readonly List<(Item Item, Reactor Reactor)> reactors = new List<(Item, Reactor)>();
        private static string hullSummary, gapSummary, repairKey, crisisKey;
        private static double hullLoggedAt, repairLoggedAt, crisisLoggedAt;

        public static void Reset()
        {
            nextUpdate = 0;
            hullLoggedAt = repairLoggedAt = crisisLoggedAt = double.NegativeInfinity;
            entries.Clear();
            deaths.Clear();
            deviceStates.Clear();
            fueledReactors.Clear();
            hullSummary = gapSummary = repairKey = crisisKey = null;
        }

        public static void Update()
        {
            if (!Config.Trace || Timing.TotalTime < nextUpdate || Submarine.MainSub == null) { return; }
            nextUpdate = Timing.TotalTime + UpdateInterval;
            WorldState.Refresh();
            var bots = Character.CharacterList
                .Where(c => c.IsBot && c.AIController is HumanAIController && WorldState.IsAvailable(c))
                .ToList();
            UpdateCrew(bots);
            UpdateCrisis();
            UpdateReactors(bots);
            UpdateDevices();
            UpdateRepairs(bots);
            UpdateHulls();
            UpdateGaps();
        }

        private static void Log(string text) => DebugConsole.NewMessage($"[CWP 事件] {text}", Color.Khaki);

        /// <summary>
        /// Logs when the state changes; while a problem lasts, also when the coarse detail key changes
        /// or every <paramref name="repeat"/> seconds.
        /// </summary>
        private static void Track(string key, string label, string state, bool problem, string numbers, Func<(string Key, string Text)> detail, double repeat)
        {
            entries.TryGetValue(key, out var entry);
            if (!problem)
            {
                if (entry == null) { return; }
                entries.Remove(key);
                Log($"{label}：{entry.State}→{state}（{numbers}）");
                return;
            }
            var (detailKey, text) = detail();
            double now = Timing.TotalTime;
            if (entry != null && entry.State == state && entry.Key == detailKey && now - entry.LoggedAt < repeat) { return; }
            string change = entry == null || entry.State == state ? state : $"{entry.State}→{state}";
            Log($"{label}：{change}（{numbers}）｜{text}");
            entries[key] = new Entry { State = state, Key = detailKey, LoggedAt = now };
        }

        private static AIObjectiveManager Manager(Character bot) => ((HumanAIController)bot.AIController).ObjectiveManager;

        private static string Who(Character c)
        {
            string job = c.Info?.Job?.Prefab?.Identifier.Value ?? "?";
            return $"{c.Name}[{job}{(c.IsPlayer ? ",玩家" : "")}]";
        }

        private static string Place(Hull hull) => hull?.DisplayName.Value ?? "艙外";

        private static string Label(Item item) => $"{item.Name}#{item.ID}@{Place(item.CurrentHull)}";

        private static string Short(Item item) => $"{item.Name}#{item.ID}";

        private static string Busy(AIObjectiveManager manager)
        {
            var current = manager.CurrentObjective;
            return current == null ? "閒置" : $"{Reports.Describe(current)} p={current.Priority:0}";
        }

        private static string List(ICollection<string> items) =>
            string.Join("、", items.Take(ListLimit)) + (items.Count > ListLimit ? $"…等 {items.Count} 件" : "");

        private static string Rooms(IEnumerable<Hull> hulls)
        {
            var names = hulls.Select(Place).Distinct().ToList();
            if (names.Count == 0) { return "無"; }
            return string.Join("、", names.Take(5)) + (names.Count > 5 ? $" 等 {names.Count} 間" : "");
        }

        // ---------------------------------------------------------------- crew

        private static void UpdateCrew(List<Character> bots)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || !c.IsHuman || !c.IsOnPlayerTeam || WorldState.Unplaced(c)) { continue; }
                string key = $"c{c.ID}";
                if (c.IsDead)
                {
                    if (deaths.Add(c.ID))
                    {
                        Log($"{Who(c)}：死亡 @{Place(c.CurrentHull)}");
                        entries.Remove(key);
                    }
                    continue;
                }
                bool needsCare = AIObjectiveRescueAll.GetVitalityFactor(c) < Patches.CareThreshold(null, null, c)
                    && AIObjectiveRescueAll.GetTreatableAfflictions(c, ignoreTreatmentThreshold: false).Any();
                string state = c.IsIncapacitated ? "昏迷" : needsCare ? "需治療" : "正常";
                Track(key, Who(c), state, state != "正常", Health(c), () => DescribeHelp(c, bots), CrewRepeat);
            }
        }

        private static string Health(Character c)
        {
            var afflictions = AIObjectiveRescueAll.GetTreatableAfflictions(c, ignoreTreatmentThreshold: true)
                .Where(a => a.Strength >= 1f)
                .OrderByDescending(a => a.Strength)
                .Take(4)
                .Select(a => $"{a.Prefab.Name.Value} {a.Strength:0}");
            return $"生命 {AIObjectiveRescueAll.GetVitalityFactor(c):0}%｜{string.Join("、", afflictions)} @{Place(c.CurrentHull)}";
        }

        private static (string Key, string Text) DescribeHelp(Character patient, List<Character> bots)
        {
            if (patient.AIController is HumanAIController own && WorldState.RescueTarget(own) == patient) { return ("self", "自己治療中"); }
            if (patient.CurrentHull == null && OutsideRescue.Status(patient) is string outsideStatus) { return ("outside:" + outsideStatus, outsideStatus); }
            var keys = new List<string>();
            var reasons = new List<string>();
            foreach (var bot in bots)
            {
                if (bot == patient) { continue; }
                if (WorldState.RescueTarget((HumanAIController)bot.AIController) == patient) { return ($"by{bot.ID}", $"{bot.Name} 治療中"); }
                var (code, text) = RescueBlocker(patient, bot);
                keys.Add($"{bot.ID}:{code}");
                reasons.Add($"{bot.Name}：{text}");
            }
            return reasons.Count == 0
                ? ("none", "沒有能行動的 bot")
                : (string.Join(",", keys), "沒人在治療｜" + string.Join("；", reasons));
        }

        private static (string Code, string Text) RescueBlocker(Character patient, Character bot)
        {
            var manager = Manager(bot);
            var rescue = manager.CurrentOrder as AIObjectiveRescueAll ?? manager.GetObjective<AIObjectiveRescueAll>();
            if (rescue == null) { return ("norescue", $"沒有急救工作（在做 {Busy(manager)}）"); }
            if (rescue.Targets.Contains(patient)) { return ("listed", $"已列入但在做 {Busy(manager)}，急救 p={rescue.Priority:0}"); }
            if (!AIObjectiveRescueAll.IsValidTarget(patient, bot, out bool minor))
            {
                if (minor) { return ("minor", "判定傷勢輕微"); }
                if (patient.CurrentHull == null && bot.Submarine != null) { return ("outside", OutsideRescue.Status(patient) ?? "傷患在船外（原版船內的人不出艙救人，只有同在船外的隊友會救）"); }
                var ai = (HumanAIController)bot.AIController;
                if (patient.CurrentHull != null && ai.UnsafeHulls.Contains(patient.CurrentHull) && !manager.IsOrder(rescue))
                {
                    bool overridden = patient.IsIncapacitated && Config.IsManagedBot(bot);
                    return ("unsafe", overridden ? "傷患所在房間著火或有敵人" : "傷患所在房間危險");
                }
                if (!bot.IsMedic && bot != WorldState.ActingMedic)
                {
                    if (Config.GetProfile(bot)?.FirstAid != true) { return ("nofirstaid", "非醫師、沒開急救"); }
                    if (WorldState.HasFreeMedicFor(patient, bot)) { return ("medic", "留給醫師（醫師較近或傷勢不急）"); }
                    if (Character.CharacterList.Any(c => c != bot && c != patient && c.AIController is HumanAIController other &&
                        WorldState.RescueTarget(other) == patient && (!WorldState.IsCaregiver(c) || WorldState.MedicFirst(c, patient, bot))))
                    {
                        return ("helper", "已有其他人負責");
                    }
                }
                if (patient.CurrentHull != null &&
                    Character.CharacterList.Any(c => c.CurrentHull == patient.CurrentHull && !HumanAIController.IsFriendly(bot, c) && HumanAIController.IsActive(c)))
                {
                    return ("enemy", "傷患房間有敵人（等武裝船員清除）");
                }
                if (patient.IsBot && patient.AIController is HumanAIController patientAI && HumanAIController.IsActive(patient))
                {
                    var pm = patientAI.ObjectiveManager;
                    if (pm.HasActiveObjective<AIObjectiveCombat>()) { return ("fighting", "傷患正在戰鬥（危急時會自己用身上的藥）"); }
                    if (pm.HasActiveObjective<AIObjectiveFindSafety>()) { return ("fleeing", "傷患正在逃離危險區"); }
                    if (pm.HasActiveObjective<AIObjectiveRescue>()) { return ("selftreat", "傷患正在自我治療"); }
                }
                if (bot.GetDamageDoneByAttacker(patient) > 0)
                {
                    return Config.IsManagedBot(bot)
                        ? ("attacker", "正在與傷患交戰")
                        : ("attacker", "傷患剛誤傷過他（原版不救攻擊過自己的人）");
                }
                return ("invalid", "不符原版急救條件");
            }
            if (!rescue.ReportedTargets.Contains(patient)) { return ("unaware", "不知道有傷患（沒看到也沒人回報）"); }
            return ("known", "已得知，但暫未排入（剛處理完或暫時略過）");
        }

        // ---------------------------------------------------------------- damage control

        private static void UpdateCrisis()
        {
            if (!DamageControl.Active)
            {
                if (crisisKey != null) { Log("損管：解除"); }
                crisisKey = null;
                return;
            }
            var reasons = new List<string>();
            if (DamageControl.ReactorBroken) { reasons.Add("反應爐損毀"); }
            if (DamageControl.Breaches > 0) { reasons.Add($"破洞 {DamageControl.Breaches}"); }
            if (DamageControl.FloodedRooms > 0) { reasons.Add($"淹水 {DamageControl.FloodedRooms} 間"); }
            if (DamageControl.StaleRooms > 0) { reasons.Add($"缺氧 {DamageControl.StaleRooms} 間"); }
            if (reasons.Count == 0) { reasons.Add("剛解除，觀察中"); }

            string power = DamageControl.ReactorOnline ? "反應爐供電"
                : DamageControl.Battery < 0f ? "全船斷電（沒有可用電池）"
                : $"電池 {DamageControl.Battery * 100f:0}%";
            string stage = DamageControl.ReactorUrgent ? "反應爐優先（沒有反應爐電力、電池不足）" + (DamageControl.BaseSealed ? "" : "，其他人封住據點破洞")
                : !DamageControl.BaseSealed ? "封住據點破洞" + (DamageControl.ReactorOnline ? "" : "（電池撐著）")
                : "恢復電力與維生（由據點往外修）";
            var baseNames = DamageControl.BaseHulls.Select(Place).Distinct().ToList();
            string baseRooms = Rooms(DamageControl.BaseHulls);
            string nextRooms = Rooms(DamageControl.NextHulls.Where(h => !baseNames.Contains(Place(h))));
            string key = string.Join("|",
                DamageControl.ReactorBroken, DamageControl.Breaches > 0, DamageControl.FloodedRooms > 0, DamageControl.StaleRooms > 0,
                DamageControl.ReactorOnline, DamageControl.ReactorUrgent, DamageControl.BaseSealed, baseRooms);
            double now = Timing.TotalTime;
            if (key == crisisKey || (crisisKey != null && now - crisisLoggedAt < SummaryInterval)) { return; }
            Log($"損管：{(crisisKey == null ? "啟動" : "更新")}（{string.Join("、", reasons)}）｜電力：{power}｜階段：{stage}" +
                $"｜據點：{baseRooms}｜下一圈：{nextRooms}");
            crisisKey = key;
            crisisLoggedAt = now;
        }

        // ---------------------------------------------------------------- reactor

        private static void UpdateReactors(List<Character> bots)
        {
            reactors.Clear();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || WorldState.IsDecor(item)) { continue; }
                var reactor = item.GetComponent<Reactor>();
                if (reactor == null) { continue; }
                if (reactor.AvailableFuel > 0f) { fueledReactors.Add(item.ID); }
                reactors.Add((item, reactor));
            }
            foreach (var (item, reactor) in reactors)
            {
                if (fueledReactors.Count > 0 && !fueledReactors.Contains(item.ID)) { continue; }
                string state = item.Condition <= 0f ? "損毀"
                    : DamageControl.IsOverheating(reactor) ? "過熱"
                    : reactor.AvailableFuel <= 0f ? "沒燃料"
                    : !reactor.PowerOn ? "關閉"
                    : reactor.FissionRate < 1f ? "未反應"
                    : reactor.TurbineOutput <= 1f ? "沒輸出"
                    : "運轉中";
                string numbers = $"耐久 {item.ConditionPercentage:0}% 燃料 {reactor.AvailableFuel:0} 分裂 {reactor.FissionRate:0} 渦輪 {reactor.TurbineOutput:0} 溫度 {reactor.Temperature:0}" +
                    (reactor.AutoTemp ? " 自動" : " 手動");
                Track($"r{item.ID}", $"反應爐 {Label(item)}", state, state != "運轉中", numbers, () => Operators(item, reactor, bots), double.MaxValue);
            }
        }

        private static (string Key, string Text) Operators(Item item, Reactor reactor, List<Character> bots)
        {
            var keys = new List<string>();
            var parts = new List<string>();
            var player = Character.CharacterList.FirstOrDefault(c => c.IsPlayer && !c.IsDead && c.SelectedItem == item);
            if (player != null)
            {
                keys.Add("player");
                parts.Add($"玩家 {player.Name} 在控制台");
            }
            else if (reactor.LastUserWasPlayer)
            {
                keys.Add("lastplayer");
                parts.Add("上次由玩家操作（原版 bot 不會自動接手）");
            }
            var hand = DamageControl.ReactorHand(item);
            foreach (var bot in bots)
            {
                var manager = Manager(bot);
                var operate = manager.Objectives
                    .Concat(manager.CurrentOrders.Select(o => o.Objective))
                    .OfType<AIObjectiveOperateItem>()
                    .FirstOrDefault(o => o.Component?.Item == item);
                if (operate == null) { continue; }
                bool operating = manager.CurrentObjective == operate;
                string tag = bot == hand ? "（指定接手）" : "";
                keys.Add($"{bot.ID}:{(operating ? "op" : operate.Priority > 0f ? "queued" : "idle")}{(bot == hand ? ":hand" : "")}");
                parts.Add(operating
                    ? $"{bot.Name}{tag} 操作中"
                    : $"{bot.Name}{tag} 排程 p={operate.Priority:0}（在做 {Busy(manager)}）");
            }
            if (parts.Count == 0) { return ("none", "沒有 bot 負責操作"); }
            if (!keys.Any(k => k.Contains(':'))) { parts.Add("沒有 bot 負責操作"); }
            return (string.Join(",", keys), string.Join("；", parts));
        }

        // ---------------------------------------------------------------- devices

        private static void UpdateDevices()
        {
            var worn = new List<string>();
            var broken = new List<string>();
            var repaired = new List<string>();
            foreach (var item in Item.RepairableItems)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine)) { continue; }
                string state = item.Condition <= 0f ? "損毀" : item.Repairables.Any(r => r.IsBelowRepairThreshold) ? "待修" : null;
                deviceStates.TryGetValue(item.ID, out string old);
                if (state == old) { continue; }
                if (state == null)
                {
                    deviceStates.Remove(item.ID);
                    repaired.Add(Short(item));
                    continue;
                }
                deviceStates[item.ID] = state;
                // Partly repaired from 0%: still pending, nothing new to report.
                if (state == "待修" && old == "損毀") { continue; }
                (state == "損毀" ? broken : worn).Add($"{Short(item)}@{Place(item.CurrentHull)} {item.ConditionPercentage:0}%");
            }
            if (worn.Count > 0) { Log($"新增待修 {worn.Count} 件：{List(worn)}"); }
            if (broken.Count > 0) { Log($"損毀 {broken.Count} 件：{List(broken)}"); }
            if (repaired.Count > 0) { Log($"已修好 {repaired.Count} 件：{List(repaired)}"); }
        }

        // ---------------------------------------------------------------- repairs

        private static readonly (string Code, string Label)[] RepairGroups =
        {
            ("queued", "排隊中（在忙更優先的事）"),
            ("skipped", "暫時略過（剛放棄或別人在修）"),
            ("unaware", "沒人知道"),
            ("weak", "技能不足、沒人能自動修"),
            ("nobody", "沒人負責這類維修"),
            ("fire", "房間著火"),
            ("flooded", "泡在水裡、等封洞抽水（現在修好也會再壞）"),
        };

        private static void UpdateRepairs(List<Character> bots)
        {
            var pending = Item.RepairableItems
                .Where(i => !i.Removed && WorldState.IsCrewSub(i.Submarine) && i.Repairables.Any(r => r.IsBelowRepairThreshold))
                .OrderBy(i => i.Condition)
                .ToList();
            if (pending.Count == 0)
            {
                if (repairKey != null && repairKey != AllFixed) { Log("維修概況：全部修好"); }
                repairKey = AllFixed;
                return;
            }

            var fixers = new List<(Character Bot, AIObjectiveManager Manager, AIObjectiveRepairItems Repair)>();
            foreach (var bot in bots)
            {
                var manager = Manager(bot);
                var repair = manager.CurrentOrder as AIObjectiveRepairItems ?? manager.GetObjective<AIObjectiveRepairItems>();
                if (repair != null) { fixers.Add((bot, manager, repair)); }
            }

            var working = new List<string>();
            var workingKeys = new List<string>();
            var groups = new Dictionary<string, List<Item>>();
            foreach (var item in pending)
            {
                var fixer = item.Repairables.Select(r => r.CurrentFixer).FirstOrDefault(c => c != null);
                if (fixer == null)
                {
                    fixer = fixers.FirstOrDefault(f => f.Manager.CurrentObjective == f.Repair &&
                        f.Repair.SubObjectives.FirstOrDefault() is AIObjectiveRepairItem current && current.Item == item).Bot;
                    if (fixer != null) { working.Add($"{fixer.Name}→{Short(item)}（前往）"); }
                }
                else { working.Add($"{fixer.Name}→{Short(item)}"); }
                if (fixer != null)
                {
                    workingKeys.Add($"{fixer.ID}>{item.ID}");
                    continue;
                }
                string code = Classify(item, fixers);
                if (!groups.TryGetValue(code, out var list)) { groups[code] = list = new List<Item>(); }
                list.Add(item);
            }

            int broken = pending.Count(i => i.Condition <= 0f);
            var parts = new List<string> { $"待修 {pending.Count}（損毀 {broken}）" };
            var keyParts = new List<string> { pending.Count.ToString(), broken.ToString(), string.Join(",", workingKeys) };
            if (working.Count > 0) { parts.Add($"修理中：{List(working)}"); }
            var emergency = pending.Where(DamageControl.IsEmergency).ToList();
            if (emergency.Count > 0)
            {
                parts.Add($"緊急搶修（沒人技能夠，誰都可以修）：{List(emergency.Select(Short).ToList())}");
                keyParts.Add("e" + string.Join(",", emergency.Select(i => i.ID)));
            }
            foreach (var (code, label) in RepairGroups)
            {
                if (!groups.TryGetValue(code, out var items)) { continue; }
                bool skills = code == "weak" || code == "nobody";
                parts.Add($"{label}：{List(items.Select(i => skills ? $"{Short(i)}({Skills(i)})" : Short(i)).ToList())}");
                keyParts.Add(code + string.Join(",", items.Select(i => i.ID)));
            }
            if (fixers.Count > 0) { parts.Add($"維修人員：{string.Join("；", fixers.Select(f => $"{f.Bot.Name} 在做 {Busy(f.Manager)}"))}"); }

            string key = string.Join("|", keyParts);
            double now = Timing.TotalTime;
            if (now - repairLoggedAt < (key == repairKey ? RepairRepeat : SummaryInterval)) { return; }
            Log($"維修概況：{string.Join("｜", parts)}");
            repairKey = key;
            repairLoggedAt = now;
        }

        private static string Skills(Item item) => string.Join("+", item.Repairables
            .SelectMany(r => r.RequiredSkills)
            .Select(s => $"{s.Identifier}{s.Level:0}")
            .Distinct());

        private static string Classify(Item item, List<(Character Bot, AIObjectiveManager Manager, AIObjectiveRepairItems Repair)> fixers)
        {
            if (item.CurrentHull?.FireSources.Count > 0) { return "fire"; }
            if (DamageControl.WaitsForPumps(item) && !fixers.Any(f => f.Manager.IsOrder(f.Repair))) { return "flooded"; }
            bool any = false, queued = false, skipped = false, unaware = false, weak = false;
            foreach (var f in fixers)
            {
                if (!DamageControl.Covers(f.Repair, item)) { continue; }
                any = true;
                if (!f.Manager.IsOrder(f.Repair) && !DamageControl.IsEmergency(item) &&
                    DamageControl.Success(f.Bot, item) < AIObjectiveRepairItems.RequiredSuccessFactor)
                {
                    weak = true;
                }
                else if (f.Repair.Targets.Contains(item)) { queued = true; }
                else if (!f.Repair.ReportedTargets.Contains(item)) { unaware = true; }
                else { skipped = true; }
            }
            if (!any) { return "nobody"; }
            return queued ? "queued" : skipped ? "skipped" : unaware ? "unaware" : weak ? "weak" : "nobody";
        }

        // ---------------------------------------------------------------- hulls and staffing

        private static bool Starved(Powered device) =>
            device.IsActive && device.CurrPowerConsumption > 0.1f && device.Voltage < device.MinVoltage;

        private static void UpdateHulls()
        {
            var hulls = Hull.HullList.Where(h => !h.IsWetRoom && WorldState.IsCrewSub(h.Submarine)).ToList();
            var pumps = new List<Pump>();
            var oxygen = new List<OxygenGenerator>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine)) { continue; }
                if (item.GetComponent<Pump>() is Pump pump) { pumps.Add(pump); }
                if (item.GetComponent<OxygenGenerator>() is OxygenGenerator generator) { oxygen.Add(generator); }
            }
            string summary =
                $"破洞 {DamageControl.Breaches}｜淹水過半：{Rooms(hulls.Where(h => h.WaterPercentage > 50f))}" +
                $"｜缺氧：{Rooms(hulls.Where(h => h.OxygenPercentage < 30f))}" +
                $"｜著火：{Rooms(hulls.Where(h => h.FireSources.Count > 0))}" +
                $"｜缺電（開著但沒電）：泵浦 {pumps.Count(Starved)}/{pumps.Count}、製氧機 {oxygen.Count(Starved)}/{oxygen.Count}";
            // Water levels shift constantly while flooding; don't log more often than every few seconds.
            if (summary == hullSummary || Timing.TotalTime - hullLoggedAt < HullInterval) { return; }
            hullSummary = summary;
            hullLoggedAt = Timing.TotalTime;
            Log($"船況：{summary}");
        }

        private static void UpdateGaps()
        {
            var gaps = Config.Fallback.Where(f => WorldState.Holds(f.When) && !WorldState.IsCovered(f)).Select(f => f.ToString());
            string summary = string.Join(", ", gaps);
            if (summary == gapSummary || (gapSummary == null && summary.Length == 0)) { gapSummary = summary; return; }
            gapSummary = summary;
            Log($"人手缺口（補位接手）：{(summary.Length > 0 ? summary : "無")}");
        }
    }
}
