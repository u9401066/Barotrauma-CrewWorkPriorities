using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 出港前整備清單 (readiness check at port). What the crew will be short of out there is scattered over the round's
    /// log ("no morphine aboard", "ammo low", a device left broken), and the reactor may run dry two minutes after leaving.
    /// Docked at an outpost, a crewmate (the captain first) radios one checklist with only what's wrong — reactor fuel
    /// (in the reactor and spare rods), turret ammo (from the ammo stock), what the loadouts found nowhere aboard (from
    /// the restock), the stock list (spare fuel rods, diving suits and oxygen tanks for the crew, welding fuel, bandages,
    /// painkillers, antibiotics — or the &lt;Need&gt; list in priorities.xml), the medical kit for the installed medical mods
    /// (<see cref="MedicalKnowledge.Kit"/>: only what is missing entirely is radioed), devices still broken and hull breaches —
    /// once after docking and again (at most every 5 minutes, 3 times per stay) when the list changes. It only reports;
    /// nothing is bought or moved. cwp_ready prints the full list any time.
    /// </summary>
    internal static class Readiness
    {
        internal static Module Register() => new Module("出港前整備")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Readiness", Settings.Load) }
        };

        /// <summary>
        /// One line of the stock list. An item counts when it is listed (id or tag), when it does the same job by the
        /// item catalog (treats="...": any medicine at least as good as the weakest listed one, modded ones too, the
        /// same rule as &lt;Carry treats&gt;), or for the built-in lines when it is that kind of thing by its function
        /// (any diving suit, any welding fuel, any husk preventive).
        /// </summary>
        internal sealed class Need
        {
            public string Label;
            public Identifier[] Ids = Array.Empty<Identifier>();
            /// <summary>Affliction ids/types: equivalent medicine counts too.</summary>
            public Identifier[] Treats = Array.Empty<Identifier>();
            /// <summary>Built-in lines: the kind of item by what it does.</summary>
            public Func<Item, bool> Kind;
            /// <summary>Wanted count; -1 = one per crew member.</summary>
            public int Min;
            public float MinCondition;
            private CarryEntry equivalents;

            public bool Matches(Item item)
            {
                if (item == null) { return false; }
                if (Ids.Any(id => item.Prefab.Identifier == id || item.HasTag(id))) { return true; }
                if (Kind != null && Kind(item)) { return true; }
                if (Treats.Length == 0) { return false; }
                equivalents ??= new CarryEntry { Items = Ids, Treats = Treats };
                return equivalents.Matches(item);
            }
        }

        /// <summary>&lt;Readiness&gt;: the checklist at port.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Delay = 25f;
            public static List<Need> Needs = Defaults();

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Delay = r.Float("delay", 25f, 5f, 600f);
                var needs = new List<Need>();
                foreach (var e in r.Children("Need"))
                {
                    var ids = Config.SplitIds(e.Attribute("items")?.Value).ToArray();
                    var treats = Config.SplitIds(e.Attribute("treats")?.Value).ToArray();
                    if (ids.Length == 0 && treats.Length == 0)
                    {
                        r.Warn("Readiness：<Need> 要有 items 或 treats，略過");
                        continue;
                    }
                    string label = e.Attribute("label")?.Value?.Trim();
                    if (string.IsNullOrEmpty(label))
                    {
                        label = ids.Length > 0 && ItemPrefab.Prefabs.TryGet(ids[0], out ItemPrefab first) ? first.Name.Value : $"治 {string.Join("/", treats)} 的藥";
                    }
                    string min = e.Attribute("min")?.Value?.Trim().ToLowerInvariant() ?? "1";
                    int count = min == "crew" ? -1 : int.TryParse(min, out int n) ? Math.Clamp(n, 0, 99) : 1;
                    float condition = Config.GetFloat(e, "condition", 1f);
                    r.WarnUnknownItems(ids, "Need");
                    needs.Add(new Need { Label = label, Ids = ids, Treats = treats, Min = count, MinCondition = Math.Clamp(condition, 0f, 100f) });
                }
                Needs = needs.Count > 0 ? needs : Defaults();
            }

            /// <summary>
            /// By function, so substitutes and modded items count: any fuel rod, any pressure suit (not a mask), any
            /// oxygen source, any welding fuel, any medicine that stops bleeding / treats injuries at least as well as a
            /// bandage / morphine (opiates, modded salves...), anything that holds the husk infection off.
            /// </summary>
            private static List<Need> Defaults() => new List<Need>
            {
                new Need { Label = "備用燃料棒", Ids = Ids("reactorfuel"), Min = 2, MinCondition = 10f },
                new Need { Label = "潛水衣", Ids = Ids("deepdiving"), Kind = IsDivingSuit, Min = -1, MinCondition = 1f },
                new Need { Label = "氧氣瓶（半瓶以上）", Ids = Ids("oxygensource"), Min = -1, MinCondition = 50f },
                new Need { Label = "焊槍燃料", Ids = Ids("weldingfueltank,weldingfuel"), Kind = i => ItemCatalog.Of(i)?.WeldingFuel == true, Min = 2, MinCondition = 50f },
                new Need { Label = "止血（繃帶等）", Ids = Ids("antibleeding1"), Treats = Ids("bleeding"), Min = 6, MinCondition = 1f },
                new Need { Label = "止痛（嗎啡等）", Ids = Ids("antidama1,antidama2"), Treats = Ids("damage"), Min = 3, MinCondition = 1f },
                new Need { Label = "抗生素（防畫皮）", Ids = Ids("antibiotics"), Kind = IsHuskPreventive, Min = 2, MinCondition = 1f },
            };

            /// <summary>A pressure suit of any mod: worn on the body, tagged as diving gear (masks go on the head).</summary>
            private static bool IsDivingSuit(Item item) =>
                item.HasTag(Tags.HeavyDivingGear) || (ItemCatalog.Of(item)?.Diving == true && item.AllowedSlots.Contains(InvSlotType.OuterClothes));

            private static HashSet<ItemPrefab> preventives;
            private static int preventivesVersion = -1;

            private static bool IsHuskPreventive(Item item)
            {
                if (preventives == null || preventivesVersion != ItemCatalog.Version)
                {
                    preventives = ItemCatalog.HuskPreventives().ToHashSet();
                    preventivesVersion = ItemCatalog.Version;
                }
                return preventives.Contains(item.Prefab);
            }

            private static Identifier[] Ids(string list) => Config.SplitIds(list).ToArray();
        }

        private const double UpdateInterval = 5.0;
        private const double RepeatInterval = 300.0;
        private const int MaxReports = 3;

        private static double nextUpdate, lastReport = double.NegativeInfinity;
        private static int reports;
        private static string lastText;

        public static void Reset()
        {
            nextUpdate = 0;
            lastReport = double.NegativeInfinity;
            reports = 0;
            lastText = null;
        }

        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            if (!WorldState.Docked || !WorldState.AtOutpost || Submarine.MainSub == null)
            {
                reports = 0;
                lastText = null;
                return;
            }
            if (now - WorldState.RoundStart < Settings.Delay || reports >= MaxReports) { return; }
            var problems = Check(out _);
            string text = problems.Count == 0 ? "都齊了" : string.Join("；", problems);
            if (reports > 0 && (text == lastText || now - lastReport < RepeatInterval)) { return; }
            reports++;
            lastReport = now;
            lastText = text;
            DebugConsole.NewMessage($"[CWP 整備] 出港前整備清單（第 {reports} 次）：{text}", problems.Count == 0 ? Color.LightGreen : Color.Orange);
            var speaker = Speech.Anyone(c => Speech.IsJob(c, "captain"));
            Speech.Say(speaker, Talk.Report, Topic.Readiness, problems.Count == 0 ? "出港前整備：都齊了，可以出發。" : $"出港前整備：{text}。", $"cwpready{reports}", 60f, crew: true);
        }

        /// <summary>What's short right now (the departure check away from an outpost).</summary>
        internal static List<string> Problems() => Check(out _);

        /// <summary>What's short; <paramref name="all"/> gets every line (good ones too) for the console command.</summary>
        private static List<string> Check(out List<string> all)
        {
            var problems = new List<string>();
            all = new List<string>();
            var mainSub = Submarine.MainSub;
            int crew = Character.CharacterList.Count(c => c.IsOnPlayerTeam && c.IsHuman && !c.IsDead);

            // Reactor fuel in the reactor(s). Decorative reactors (some subs stack a few sprites around the real one) don't count.
            foreach (var reactor in Item.ItemList.Where(i => !i.Removed && i.Submarine == mainSub && !WorldState.IsDecor(i) && i.GetComponent<Reactor>() != null))
            {
                var rods = reactor.OwnInventory?.AllItems.Where(i => i.HasTag("reactorfuel".ToIdentifier())).ToList() ?? new List<Item>();
                float left = rods.Sum(r => r.Condition);
                string line = $"{reactor.Name}：爐內燃料 {rods.Count} 支（剩 {left:0}）";
                all.Add(line);
                if (left < 50f) { problems.Add(rods.Count == 0 ? $"{reactor.Name}沒有燃料" : $"{reactor.Name}燃料快用完（剩 {left:0}）"); }
            }

            // The stock list.
            var stock = Item.ItemList.Where(Countable).ToList();
            foreach (var need in Settings.Needs)
            {
                int want = need.Min < 0 ? crew : need.Min;
                if (want <= 0) { continue; }
                var matching = stock.Where(i => need.Matches(i) && i.ConditionPercentage >= need.MinCondition && !(i.Container?.GetComponent<Reactor>() != null)).ToList();
                int have = matching.Count;
                // What counted, so a substitute (a modded salve, an opiate instead of morphine) shows up.
                string kinds = string.Join("、", matching.GroupBy(i => i.Name).OrderByDescending(g => g.Count()).Take(4).Select(g => $"{g.Key} {g.Count()}"));
                all.Add($"{need.Label} {have}/{want}{(kinds.Length > 0 ? $"（{kinds}）" : "")}");
                if (have < want) { problems.Add($"{need.Label} {have}/{want}"); }
            }

            // Spare rods told apart: usable (and for how long at today's burn), spent (only taking up room).
            all.Add(ReactorFuel.SparesText());
            var spares = ReactorFuel.Spares();
            if (!float.IsInfinity(spares.Minutes) && spares.Minutes < 30f) { problems.Add($"{ReactorFuel.SparesText()}：不到半小時"); }

            // The medical kit for the installed medical mods (medical.xml): only what's missing entirely is a problem.
            var kitShort = new List<string>();
            foreach (var k in MedicalKnowledge.Kit())
            {
                int have = stock.Count(i => i.Prefab.Identifier == k.Item && i.ConditionPercentage >= 1f);
                int want = MedicalKnowledge.KitCount;
                all.Add($"醫療：{k.Name} {have}/{want}（{k.For}）{(have < want ? $"｜{k.How}" : "")}");
                if (have == 0) { kitShort.Add($"{k.Name}（{k.How}）"); }
            }
            if (kitShort.Count > 0) { problems.Add($"醫療用品一個都沒有：{string.Join("、", kitShort.Take(5))}{(kitShort.Count > 5 ? $" 等 {kitShort.Count} 種" : "")}"); }

            // Turret ammo and what the loadouts couldn't find.
            if (AmmoStock.ShortageText is string ammo)
            {
                all.Add($"砲彈：{ammo}");
                problems.Add($"砲彈：{ammo}");
            }
            var missing = Loadout.MissingSupplies();
            if (missing.Count > 0)
            {
                string line = $"船上沒有：{string.Join("、", missing.Take(6))}{(missing.Count > 6 ? $" 等 {missing.Count} 種" : "")}";
                all.Add(line);
                problems.Add(line);
            }

            // Repairs left.
            var broken = Item.RepairableItems
                .Where(i => !i.Removed && WorldState.IsCrewSub(i.Submarine) && !WorldState.IsDecor(i) && i.Repairables.Any(r => r.IsBelowRepairThreshold))
                .Select(i => i.Name).GroupBy(n => n).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key).ToList();
            if (broken.Count > 0)
            {
                string line = $"待修：{string.Join("、", broken.Take(5))}{(broken.Count > 5 ? $" 等 {broken.Count} 項" : "")}";
                all.Add(line);
                problems.Add(line);
            }
            if (DamageControl.Breaches > 0)
            {
                all.Add($"船殼破洞 {DamageControl.Breaches} 個");
                problems.Add($"船殼破洞 {DamageControl.Breaches} 個");
            }
            return problems;
        }

        /// <summary>Ours aboard: on our subs or carried by the crew there, not mission cargo or outpost goods.</summary>
        private static bool Countable(Item item)
        {
            if (item.Removed || item.Illegitimate || item.Condition <= 0f) { return false; }
            var owner = item.GetRootInventoryOwner();
            if (owner is Character c) { return c.IsOnPlayerTeam && !c.IsDead && WorldState.IsCrewSub(c.Submarine); }
            return WorldState.IsCrewSub(item.Submarine);
        }

        /// <summary>cwp_ready: the whole checklist now (good lines too).</summary>
        public static string Report()
        {
            if (!Config.IsAuthority) { return "[CWP] 只有主機端能整理清單（請在 server 主控台執行）"; }
            if (Submarine.MainSub == null) { return "[CWP] 沒有潛艇"; }
            var problems = Check(out var all);
            var sb = new StringBuilder();
            sb.AppendLine($"[CWP] 出港前整備清單（{(WorldState.Docked && WorldState.AtOutpost ? "停靠前哨站中" : "未停靠前哨站")}）：{(problems.Count == 0 ? "都齊了" : $"{problems.Count} 項要處理")}");
            foreach (var line in all) { sb.AppendLine($"  {(problems.Contains(line) ? "✗" : "✓")} {line}"); }
            foreach (var p in problems.Where(p => !all.Contains(p))) { sb.AppendLine($"  ✗ {p}"); }
            return sb.ToString();
        }

        public static string Summary() =>
            !Settings.Enabled ? "整備清單：關閉" : lastText == null ? "整備清單：本次停靠還沒報" : $"整備清單：已報 {reports} 次｜{lastText}";
    }
}
