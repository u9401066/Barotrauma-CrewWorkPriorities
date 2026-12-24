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
    /// (<see cref="MedicalKnowledge.Kit"/>, each item with its own need: only what is missing entirely is radioed), the blood
    /// bank with Neurotrauma (<see cref="BloodBank.ChecklistLine"/>: blood per person, its real gaps), devices still broken and hull breaches —
    /// once after docking and again (at most every 5 minutes, 3 times per stay) when the list changes. It only reports;
    /// nothing is bought or moved. cwp_ready prints the full list any time.
    /// </summary>
    internal static partial class Readiness
    {
        internal static Module Register() => new Module("出港前整備")
        {
            Tick = (m, c) => Update(),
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
            /// <summary>2.22.7: the stock ledger's kind whose target replaces <see cref="Min"/> (null: its own minimum only).</summary>
            public StockKind? Ledger;
            private CarryEntry equivalents;
            private CarryEntry Same => equivalents ??= new CarryEntry { Items = Ids, Treats = Treats };
            /// <summary>2.27.0: the medicine that does for this line, by prefab.</summary>
            public HashSet<Identifier> Medicine => Same.Equivalents.Keys.Concat(Ids).ToHashSet();

            public bool Matches(Item item)
            {
                // A banned item (medical.xml <Ban>, 2.20.5) is no supply, whatever it is.
                if (item == null || ItemBans.Banned(item.Prefab)) { return false; }
                if (Ids.Any(id => item.Prefab.Identifier == id || item.HasTag(id))) { return true; }
                if (Kind != null && Kind(item)) { return true; }
                if (Treats.Length == 0) { return false; }
                return Same.Matches(item);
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
                new Need { Label = "潛水衣", Ids = Ids("deepdiving"), Kind = IsDivingSuit, Min = -1, MinCondition = 1f, Ledger = StockKind.Suits },
                new Need { Label = "氧氣瓶（半瓶以上）", Ids = Ids("oxygensource"), Min = -1, MinCondition = 50f, Ledger = StockKind.O2Tanks },
                new Need { Label = "焊槍燃料", Ids = Ids("weldingfueltank,weldingfuel"), Kind = i => ItemCatalog.Of(i)?.WeldingFuel == true, Min = 2, MinCondition = 50f, Ledger = StockKind.WeldFuel },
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
        /// <summary>An unchanged list is worked out again only this often (the reset on leaving still runs every 5 s).</summary>
        private const double RecheckInterval = 60.0;

        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref double nextCheck => ref Mine.nextCheck;
        private static ref double lastReport => ref Mine.lastReport;
        private static ref int reports => ref Mine.reports;
        private static ref string lastText => ref Mine.lastText;

        public static void Update()
        {
            Step();
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            if (!WorldState.Docked || !WorldState.AtOutpost || Submarine.MainSub == null)
            {
                reports = 0;
                lastText = null;
                nextCheck = 0;
                devicesSaid = false;
                return;
            }
            if (now - WorldState.RoundStart < Settings.Delay || reports >= MaxReports) { return; }
            if (!Due(now, reports, lastReport, nextCheck)) { return; }
            // 2.22.2 (snapshot): built one requirement per frame; reported on a later beat once it is done.
            List<string> list = null;
            if (ItemScan.Snapshot && !Fresh(UpdateInterval, out list)) { return; }
            // The fuel is always said (how long it lasts), but only a shortage makes the list differ from the last report.
            var problems = (list ?? Check(out _)).Where(p => !p.StartsWith(FuelPrefix) && !p.StartsWith(DevicesPrefix)).ToList();
            var fuel = ReactorFuel.FuelOutlook();
            bool lowFuel = ReactorFuel.IsLow(fuel);
            string text = problems.Count == 0 ? "都齊了" : string.Join("；", problems);
            if (lowFuel) { text = $"{text}；燃料太少"; }
            if (reports > 0 && text == lastText)
            {
                nextCheck = now + RecheckInterval;
                return;
            }
            reports++;
            lastReport = now;
            lastText = text;
            string fuelLine = $"{ReactorFuel.OutlookText(fuel)}{(lowFuel ? $"（太少，要 {ReactorFuel.Settings.Reserve:0} 分鐘以上）" : "")}";
            Log.Line($"[CWP 整備] 出港前整備清單（第 {reports} 次）：{text}｜{fuelLine}", problems.Count == 0 && !lowFuel ? Color.LightGreen : Color.Orange);
            var speaker = Speech.Anyone(c => Speech.IsJob(c, "captain"));
            Speech.Say(speaker, Talk.Report, Topic.Readiness, problems.Count == 0 ? $"出港前整備：都齊了。{fuelLine}。" : $"出港前整備：{string.Join("；", problems)}。{fuelLine}。",
                $"cwpready{reports}", 60f, crew: true);
            SayDevices();
        }

        /// <summary>
        /// The list is worked out now: not before another report could go out, nor more than once a minute while it stays
        /// the same (<paramref name="nextCheck"/>). The whole list scans every item aboard several times (up to 59 ms), and
        /// it ran every 5 s while docked. Checked by cwp:selftest.
        /// </summary>
        internal static bool Due(double now, int reports, double lastReport, double nextCheck) =>
            (reports == 0 || now - lastReport >= RepeatInterval) && now >= nextCheck;

        /// <summary>A checklist line about the fuel starts with this (<see cref="ReactorFuel.OutlookText"/>).</summary>
        internal const string FuelPrefix = "燃料：";

        private const double ProblemsCache = 10.0;
        private static ref List<string> cachedProblems => ref Mine.cachedProblems;
        private static ref double cachedAt => ref Mine.cachedAt;

        /// <summary>What's short right now (the departure check away from an outpost); worked out at most every 10 s.</summary>
        internal static List<string> Problems()
        {
            // 2.22.2 (snapshot): the stepped list (Readiness.Steps.cs), the last one while a new one is being built.
            if (ItemScan.Snapshot) { return Fresh(ProblemsCache, out var fresh) ? fresh : cachedProblems?.ToList() ?? new List<string>(); }
            double now = GameClock.Now;
            if (cachedProblems == null || now - cachedAt > ProblemsCache || now < cachedAt)
            {
                cachedProblems = Check(out _);
                cachedAt = now;
            }
            return cachedProblems.ToList();
        }

        /// <summary>What's short; <paramref name="all"/> gets every line (good ones too) for the console command.</summary>
        private static List<string> Check(out List<string> all)
        {
            var problems = new List<string>();
            all = new List<string>();
            foreach (var _ in Build(problems, all)) { }
            return problems;
        }

        /// <summary>
        /// The list, one requirement per step (2.22.2 §25: the departure check's single call of 102 ms): <see cref="Check"/>
        /// runs every step at once, the departure check one step per frame (Readiness.Steps.cs).
        /// </summary>
        private static IEnumerable<int> Build(List<string> problems, List<string> all)
        {
            int crew = Character.CharacterList.Count(c => c.OnOurTeam() && c.IsHuman && !c.IsDead);

            // Fuel: the reactors and the usable spares together, and how long that lasts (always said, see Report).
            var fuel = ReactorFuel.FuelOutlook();
            all.Add(ReactorFuel.OutlookText(fuel));
            if (ReactorFuel.IsLow(fuel)) { problems.Add($"{ReactorFuel.OutlookText(fuel)}（太少）"); }
            yield return 0;

            // The stock list. 2.22.2 review (runtime-7, SPEC §3.3): the level's items in slices of StockSlice per step (by
            // index; what is counted is checked again below), not all in one frame. 2.22.2 deep review 2: over a copy taken
            // here, so an item removed between frames no longer shifts the live list and makes the scan skip one.
            var stock = new List<Item>();
            var world = ItemScan.World.ToArray();
            for (int i = 0; i < world.Length; i++)
            {
                var item = world[i];
                if (item != null && Countable(item)) { stock.Add(item); }
                if ((i + 1) % StockSlice == 0) { yield return 0; }
            }
            yield return 0;
            foreach (var need in Settings.Needs)
            {
                int want = WantOf(need, crew);
                if (want <= 0) { continue; }
                var matching = stock.Where(i => !i.Removed && need.Matches(i) && i.ConditionPercentage >= need.MinCondition && !(i.Container?.GetComponent<Reactor>() != null)).ToList();
                int have = matching.Count;
                // What counted, so a substitute (a modded salve, an opiate instead of morphine) shows up.
                string kinds = string.Join("、", matching.GroupBy(i => i.Name).OrderByDescending(g => g.Count()).Take(4).Select(g => $"{g.Key} {g.Count()}"));
                all.Add($"{need.Label} {have}/{want}{(kinds.Length > 0 ? $"（{kinds}）" : "")}");
                if (have < want) { problems.Add($"{need.Label} {have}/{want}"); }
                yield return 0;
            }

            // The medical kit for the installed medical mods (medical.xml), each with its own need (saline 4, the blood
            // bank's empty packs and cartridges by the crew): only what's missing entirely is a problem. Counted as the
            // medic counts what to make (a reusable device whatever its condition: an AutoPulse a patient wears, an AED
            // just used); a device someone wears is named, and if all of them are worn it is missing too.
            var kitShort = new List<string>();
            foreach (var k in MedicalKnowledge.Kit())
            {
                int have = MedicalKnowledge.CountAboard(k.Item);
                int want = KitWant(k.Item, k.Need);
                var worn = MedicalKnowledge.WornBy(k.Item);
                string wearers = string.Join("、", worn.Select(c => c.Name).Distinct().Take(3));
                string wornText = worn.Count > 0 ? $"（其中 {worn.Count} 個穿在 {wearers} 身上，要用得先脫下來）" : "";
                // 2.20.7: none aboard, but another item does the same job (the manual defibrillator for the AED's shock): counted for it.
                var standIn = have == 0 ? MedicalKnowledge.StandIn(k.Item) : null;
                string standInText = standIn is { } s ? $"（可用 {s.Name} {s.Aboard} 代替）" : "";
                all.Add($"醫療：{k.Name} {have}/{want}{wornText}{standInText}（{k.For}）{(have < want ? $"｜{k.How}" : "")}");
                if (standIn == null && MedicalKnowledge.KitMissing(have, worn.Count, want)) { kitShort.Add(have > 0 ? $"{k.Name}（都穿在 {wearers} 身上）" : $"{k.Name}（{k.How}）"); }
                yield return 0;
            }
            if (kitShort.Count > 0) { problems.Add($"醫療用品一個都沒有：{string.Join("、", kitShort.Take(5))}{(kitShort.Count > 5 ? $" 等 {kitShort.Count} 種" : "")}"); }
            // The blood bank (Neurotrauma): how much blood for whom, and its real gaps.
            if (BloodBank.ChecklistLine(out var bankShort) is string bank)
            {
                all.Add(bank);
                problems.AddRange(bankShort);
            }
            yield return 0;

            // Turret ammo and what the loadouts couldn't find.
            if (AmmoStock.ShortageText is string ammo)
            {
                all.Add($"砲彈：{ammo}");
                problems.Add($"砲彈：{ammo}");
            }
            yield return 0;
            var missing = Loadout.MissingSupplies();
            if (missing.Count > 0)
            {
                string line = $"船上沒有：{string.Join("、", missing.Take(6))}{(missing.Count > 6 ? $" 等 {missing.Count} 種" : "")}";
                all.Add(line);
                problems.Add(line);
            }
            yield return 0;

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
            if (DeviceLine(all) is string devices) { problems.Add(devices); }
            yield return 0;
            // Our own station (Home & Harbor): its machines and spares (said when they won't last until the next visit), its
            // open repairs (information only) and what it holds that the sub lacks (a suggestion). Never counted as aboard.
            foreach (var (line, problem) in Refuel.ReadinessLines())
            {
                all.Add(line);
                if (problem) { problems.Add(line); }
            }
            yield return 0;
            // 2.22.1 (<HomeFixes departure>): docked at home, what home can't fill, and what the home loop is still filling.
            foreach (var (line, problem) in HomeLines())
            {
                all.Add(line);
                if (problem) { problems.Add(line); }
            }
            if (DamageControl.Breaches > 0)
            {
                all.Add($"船殼破洞 {DamageControl.Breaches} 個");
                problems.Add($"船殼破洞 {DamageControl.Breaches} 個");
            }
        }

        /// <summary>
        /// How many of this kind the sub keeps for itself (2.20.6): the most any stock line it matches wants aboard (one per
        /// crew member for oxygen tanks by default), 0 when none does. Another place's life-critical need takes only above it.
        /// </summary>
        internal static int SubKeeps(Item item)
        {
            if (item == null) { return 0; }
            int crew = Character.CharacterList.Count(c => c.OnOurTeam() && c.IsHuman && !c.IsDead);
            int keep = 0;
            foreach (var need in Settings.Needs)
            {
                if (need.Matches(item)) { keep = Math.Max(keep, WantOf(need, crew)); }
            }
            return keep;
        }

        /// <summary>2.27.0: the list's lines about medicine for a hurt (by default what stops bleeding, what treats injuries): the prefabs each takes.</summary>
        internal static IEnumerable<HashSet<Identifier>> CareKinds() => Settings.Needs.Where(n => n.Treats.Length > 0).Select(n => n.Medicine);

        /// <summary>Items looked at per step of the stepped stock list.</summary>
        private const int StockSlice = 2000;

        /// <summary>Ours aboard: on our subs or carried by the crew there, not mission cargo or outpost goods, nor what lies in a cabinet the players keep.</summary>
        private static bool Countable(Item item)
        {
            if (item.Removed || item.Condition <= 0f || HomeScope.NotOurs(item)) { return false; }
            var owner = item.GetRootInventoryOwner();
            if (owner is Character c) { return c.OnOurTeam() && !c.IsDead && WorldState.IsCrewSub(c.Submarine); }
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
            BuyLines(sb);
            return sb.ToString();
        }

        public static string Summary() =>
            !Settings.Enabled ? "整備清單：關閉" : lastText == null ? "整備清單：本次停靠還沒報" : $"整備清單：已報 {reports} 次｜{lastText}";
    }
}
