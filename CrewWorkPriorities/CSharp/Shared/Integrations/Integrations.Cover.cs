// 2.27.0 (M17, M20): how each enabled package is covered: by a row of the table, or, unknown to CWP, by what its items are and do.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>How CWP covers each of the player's mods: the counts, the page "Your mods" and cwp_mods.</summary>
    internal static partial class Integrations
    {
        /// <summary>How a mod is covered; the first that fits.</summary>
        private enum Way
        {
            /// <summary>The game itself, LuaCs and CWP.</summary>
            Base,
            /// <summary>A row of the table that does something.</summary>
            Known,
            /// <summary>Its items, creatures, jobs or ailments are recognised by what they are.</summary>
            Content,
            /// <summary>Boats, wrecks, beacons and stations: their layout is read every round.</summary>
            Places,
            /// <summary>A program of its own and nothing CWP can recognise: what it does can't be read from here.</summary>
            Program,
            /// <summary>Pictures, sound, windows, texts: nothing for a bot.</summary>
            Looks,
        }

        /// <summary>One enabled package, looked at.</summary>
        private sealed class Cover
        {
            public EnabledMod Mod;
            public ModRow Row;
            public Way Way;
            /// <summary>The items it defines, and how many CWP knows a use for.</summary>
            public List<ItemPrefab> Items;
        }

        private static List<Cover> covers;
        /// <summary>The snapshot and the item catalog <see cref="covers"/> was made from.</summary>
        private static (int Mods, int Items) coversOf;

        /// <summary>Every enabled package, looked at once per snapshot.</summary>
        private static List<Cover> Covers()
        {
            var now = (Mods.Version, ItemCatalog.Version);
            if (covers != null && coversOf == now) { return covers; }
            var items = ItemPrefab.Prefabs.Where(p => p.ContentPackage != null).ToLookup(p => p.ContentPackage);
            covers = Mods.All.Select(m =>
            {
                var row = Mods.Rows.FirstOrDefault(r => r.Found == m);
                var c = new Cover { Mod = m, Row = row, Items = items[m.Package].ToList() };
                c.Way = m.Package == ContentPackageManager.VanillaCorePackage || m.Package == Config.Package || CompatReport.IsLuaCsPackage(m.Name) ? Way.Base
                    : row?.HasSwitch == true ? Way.Known
                    : m.Package.ActiveFiles.Any(f => f is ItemFile or CharacterFile or JobsFile or AfflictionsFile) ? Way.Content
                    : m.Package.ActiveFiles.Any(f => f is BaseSubFile or OutpostConfigFile) ? Way.Places
                    : HasProgram(m) ? Way.Program : Way.Looks;
                return c;
            }).ToList();
            coversOf = now;
            return covers;
        }

        private static int Count(Way way) => Covers().Count(c => c.Way == way);

        /// <summary>For the first round's one line (App/Reports/LoadLines): how many mods, how many CWP has data for, how many of their faults stay open.</summary>
        internal static (int Mods, int Known, int Open) Numbers() =>
            (Covers().Count(c => c.Way != Way.Base), Count(Way.Known), adapters.Sum(a => a.Fixes()?.Count(f => f.Apply == null) ?? 0));

        /// <summary>One line: "你的模組 77 個：…".</summary>
        private static string Summary() => $"你的模組 {Covers().Count(c => c.Way != Way.Base)} 個：CWP 有專門資料 {Count(Way.Known)}、照內容的功能認 {Count(Way.Content)}、" +
            $"船和地點 {Count(Way.Places)}（每回合讀格局）、只有自己的程式（CWP 讀不到它做什麼）{Count(Way.Program)}、對 bot 沒有影響 {Count(Way.Looks)}；明細打 cwp_mods";

        /// <summary>What the settings window's page shows: this machine's mods where CWP decides (a joined client gets the server's).</summary>
        private static ModsPage Page()
        {
            var page = new ModsPage { Can = Mods.Rows.Where(Mods.Works).SelectMany(r => r.Gives).Select(g => g.ToLowerInvariant()).Distinct().ToArray() };
            foreach (var row in Mods.Rows.Where(r => r.Found != null))
            {
                var problems = ModTable.ProblemsOf(row).Select(p => p.Line).ToArray();
                if (row.Neighbour && problems.Length == 0) { continue; }
                page.Found.Add(new ModLine
                {
                    Key = row.Key, Name = row.Found.Name, Version = row.Found.Version,
                    Tested = row.Tested.Length > 0 && ModTable.Newer(row.Found.Version, row.Tested) ? row.Tested : "", Problems = problems,
                });
            }
            // The others only: a mod with a line of its own above isn't counted again.
            int Rest(Way way) => Covers().Count(c => c.Way == way && (c.Row == null || page.Found.All(m => m.Key != c.Row.Key)));
            (page.Content, page.Places, page.Programs, page.Looks) = (Rest(Way.Content), Rest(Way.Places), Rest(Way.Program), Rest(Way.Looks));
            return page;
        }

        /// <summary>cwp_mods: one row per enabled package, printed and written to reports/mods.txt.</summary>
        public static string Report()
        {
            var sb = new StringBuilder($"[CWP 整合] {Summary()}\n");
            string impact = ModList.Impact;
            if (impact.Length > 0) { sb.AppendLine(impact); }
            foreach (var group in Covers().GroupBy(c => c.Way).OrderBy(g => g.Key))
            {
                sb.Append($"== {WayWords(group.Key)}（{group.Count()}）\n");
                foreach (var c in group) { sb.Append("  ").Append(RowText(c)).Append('\n'); }
            }
            sb.Append("和 CWP 改到同一個原版方法的模組：cwp_compat。「有自己的程式」：它做什麼，CWP 從這裡讀不到。");
            string text = sb.ToString();
            try
            {
                string path = HostFiles.Path("reports", "mods.txt");
                UserSettingsFile.WriteText(path, text);
                return text + $"\n寫到 {path}";
            }
            catch (Exception e)
            {
                ModLog.Error("cwp_mods", e);
                return text;
            }
        }

        private static string WayWords(Way way) => way switch
        {
            Way.Known => "CWP 有專門資料",
            Way.Content => "照內容的功能認",
            Way.Places => "船、殘骸、信標、站點：每回合讀格局",
            Way.Program => "只有自己的程式：CWP 讀不到它做什麼",
            Way.Looks => "畫面、聲音、介面、文字：對 bot 沒有影響",
            _ => "遊戲、LuaCs、CWP",
        };

        private static string RowText(Cover c)
        {
            var parts = new List<string> { $"{c.Mod.Name}（{(c.Mod.Id.Length > 0 ? c.Mod.Id : c.Mod.Dlc.Length > 0 ? "DLC " + c.Mod.Dlc : "本機")}）{c.Mod.Version}" };
            if (ModList.Updated(c.Mod) is string was && was.Length > 0) { parts.Add($"上次是 {was}"); }
            if (c.Row != null) { parts.Add(!c.Row.HasSwitch ? "只認出" : $"{string.Join("、", c.Row.Gives)}{(c.Row.On ? "" : "（你關掉了）")}"); }
            if (c.Row != null && c.Row.Tested.Length > 0) { parts.Add($"資料照 {c.Row.Tested} 寫"); }
            if (c.Way != Way.Base && c.Items.Count > 0) { parts.Add(ItemWords(c.Items)); }
            if (c.Way is Way.Known or Way.Content or Way.Places && HasProgram(c.Mod)) { parts.Add("有自己的程式"); }
            if (c.Row != null) { parts.AddRange(ModTable.ProblemsOf(c.Row).Select(p => Lines.Get(p.Line, "", ("mod", c.Mod.Name)))); }
            return string.Join("｜", parts);
        }

        /// <summary>"物品 40：武器 5、醫療 3、彈藥 8、其他 24（id, id…）": what the catalog made of them.</summary>
        private static string ItemWords(List<ItemPrefab> items)
        {
            var kinds = items.GroupBy(KindOf).ToDictionary(g => g.Key, g => g.ToList());
            var words = kinds.Where(k => k.Key != Other).OrderByDescending(k => k.Value.Count).Select(k => $"{k.Key} {k.Value.Count}").ToList();
            if (kinds.TryGetValue(Other, out var rest)) { words.Add($"{Other} {rest.Count}（{string.Join(", ", rest.Take(5).Select(p => p.Identifier.Value))}{(rest.Count > 5 ? "…" : "")}）"); }
            return $"物品 {items.Count}：{string.Join("、", words)}";
        }

        private const string Other = "其他";

        private static string KindOf(ItemPrefab p)
        {
            var f = ItemCatalog.Of(p);
            return f == null ? Other : f.Weapon?.WeaponLike == true ? "武器" : f.IsMedicine ? "醫療" : f.AmmoFor.Count > 0 || f.TurretAmmo ? "彈藥"
                : f.Diving ? "潛水裝備" : f.Oxygen || f.WeldingFuel || f.Battery ? "氧氣、燃料、電池" : f.ToolTags.Count > 0 ? "工具" : f.BagSlots > 0f ? "包包" : f.Container ? "容器" : Other;
        }

        private static bool HasProgram(EnabledMod mod)
        {
            try { return Directory.Exists(mod.Package.Dir) && Directory.EnumerateFiles(mod.Package.Dir, "*.*", SearchOption.AllDirectories)
                .Any(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)); }
            catch (Exception) { return false; }
        }
    }
}
