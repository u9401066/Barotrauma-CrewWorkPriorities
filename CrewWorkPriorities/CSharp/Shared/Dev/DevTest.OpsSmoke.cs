// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §15.1 item 9). Owner after fan-out: K1. Called by LiveCheck's group "紀錄、設定與相容"
// (DevTest.LiveCheck.cs, integrator). Smoke and edge checks on this round's real state, read-only, only failures print; no
// logic mirrored from the code under test. Other smoke files of K1 are called from here.
using Barotrauma;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The live check's group "紀錄、設定與相容" (2.22.2 §15.2, K1): the item snapshot against a direct walk, the settings
    /// round trip on the shipped file, a closed detail area reaching only the log file, the speech caps' counters, the
    /// integrations, and mod safety (DevTest.SafetySmoke.cs). Each compares two independent ways on real content.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The group "紀錄、設定與相容".</summary>
        private static void OpsSmoke()
        {
            SnapshotSmoke();
            UserSettingsSmoke();
            LogAreaSmoke();
            SpeechCapSmoke();
            IntegrationSmoke();
            SafetySmoke();
        }

        /// <summary>
        /// Snapshot = direct count: every prefab's items in the per-second snapshot (rescanned now, so nothing spawned since
        /// can differ) against a walk of the item list, and the medical kit's counts both ways.
        /// </summary>
        private static void SnapshotSmoke()
        {
            if (!ItemScan.Snapshot || Submarine.MainSub == null) { return; }
            ItemScan.Refresh(Timing.TotalTime);
            var direct = new Dictionary<Identifier, int>();
            foreach (var item in ItemScan.World)
            {
                if (item == null || item.Removed || item.Prefab == null) { continue; }
                direct[item.Prefab.Identifier] = direct.GetValueOrDefault(item.Prefab.Identifier) + 1;
            }
            var bad = direct.Where(p => ItemScan.ByPrefab(p.Key).Count(i => !i.Removed) != p.Value)
                .Select(p => $"快照：{p.Key} 快照 {ItemScan.ByPrefab(p.Key).Count(i => !i.Removed)}、直接數 {p.Value}").ToList();
            Sweep("快照 每種物品的數量等於直接數", bad, direct.Count, "種");
            var kit = MedicalKnowledge.Kit();
            var medBad = kit.Where(k => MedicalKnowledge.CountAboard(k.Item) != MedicalKnowledge.CountAboardDirect(k.Item))
                .Select(k => $"快照：{k.Name} 船上 {MedicalKnowledge.CountAboard(k.Item)}、直接數 {MedicalKnowledge.CountAboardDirect(k.Item)}").ToList();
            Sweep("快照 醫療包的船上數量等於直接數", medBad, kit.Count, "種");
        }

        /// <summary>
        /// The settings round trip on the shipped priorities.xml: one switch and one number set by a user file come out
        /// as set, the rest stays as shipped, and the schema knows every registered switch.
        /// </summary>
        private static void UserSettingsSmoke()
        {
            string path = Path.Combine(Config.ModDir ?? "", "priorities.xml");
            if (!File.Exists(path)) { Check("設定 來回（找不到 priorities.xml）", false, path); return; }
            var shipped = XDocument.Load(path).Root;
            var user = new XElement("CrewWorkPriorities",
                new XElement("RuntimeFixes", new XAttribute("logtiers", "false"), new XAttribute("botlines", "7")));
            var merged = UserSettings.CombineForCheck(shipped, user);
            var runtime = Config.Children(merged, "RuntimeFixes").LastOrDefault();
            var shippedRuntime = Config.Children(shipped, "RuntimeFixes").LastOrDefault();
            bool set = runtime?.Attribute("logtiers")?.Value == "false" && runtime?.Attribute("botlines")?.Value == "7";
            bool kept = shippedRuntime == null || shippedRuntime.Attributes().Where(a => a.Name.LocalName != "logtiers" && a.Name.LocalName != "botlines")
                .All(a => runtime?.Attribute(a.Name)?.Value == a.Value);
            bool same = merged.Elements().Count() == shipped.Elements().Count();
            Check("設定 來回：使用者檔的值蓋上去、其他照模組附的", set && kept && same, $"設定 {set}、其他不變 {kept}、元素數相同 {same}");
            var missing = Fixes.All.Where(sw => Schema.Find(sw.Section, sw.Attr) == null).Select(sw => $"設定：schema 沒有 <{sw.Section} {sw.Attr}>").ToList();
            Sweep("設定 schema 認得每個開關", missing, Fixes.All.Count, "個");
        }

        /// <summary>A detail line of a closed area: not printed, but in the log file (with the file on).</summary>
        private static void LogAreaSmoke()
        {
            if (!Fixes.LogTiers.On) { return; }
            var closedAreas = LogAreas.Names.Select(n => n.Area).Where(a => !LogConsole.Open(a)).ToList();
            if (closedAreas.Count == 0) { return; }
            var area = closedAreas[0];
            var (printed, closed) = LogConsole.Totals;
            long lines = LogFile.Lines;
            CrewWorkPriorities.Log.Detail(area, $"[CWP 測試] 細節區 {LogAreas.NameOf(area)} 關著：這一行只寫進紀錄檔");
            var (printedAfter, closedAfter) = LogConsole.Totals;
            bool notPrinted = printedAfter == printed && closedAfter == closed + 1;
            bool filed = !LogFile.Wanted || LogFile.Lines == lines + 1;
            Check("紀錄 關著的細節區不印、但進紀錄檔", notPrinted && filed, $"印出 {printedAfter - printed}、略過 {closedAfter - closed}、紀錄檔 +{LogFile.Lines - lines}");
        }

        /// <summary>The caps' counters: none negative, and no bot nor the ship over its cap within the last minute.</summary>
        private static void SpeechCapSmoke()
        {
            if (!Fixes.SpeechCaps.On) { return; }
            var (said, exempt, dropped) = Speech.CapCounts();
            Check("台詞 上限計數不為負", said >= 0 && exempt >= 0 && dropped >= 0, $"說出 {said}、豁免 {exempt}、省略 {dropped}");
            foreach (var bot in Character.CharacterList.Where(Config.IsManagedBot))
            {
                var (mine, ship) = Speech.CapLoad(bot, Timing.TotalTime);
                if (mine > (int)Fixes.BotLines.Value || ship > (int)Fixes.ShipLines.Value)
                {
                    Check("台詞 一分鐘內沒有超過上限", false, $"{bot.Name} {mine}/{Fixes.BotLines.Value:0}、全船 {ship}/{Fixes.ShipLines.Value:0}");
                    return;
                }
            }
        }

        /// <summary>
        /// One adapter per integration.xml; an enabled HaloWeapons with its switch on declared its foam only-on-oneself.
        /// </summary>
        private static void IntegrationSmoke()
        {
            int files = Directory.Exists(IntegrationData.Folder) ? Directory.GetDirectories(IntegrationData.Folder).Count(d => File.Exists(Path.Combine(d, "integration.xml"))) : 0;
            Check("整合 每個 integration.xml 都有轉接", Integrations.All.Count == files, $"轉接 {Integrations.All.Count}、檔案 {files}");
            var halo = Integrations.All.FirstOrDefault(i => i.Key == "haloweapons");
            if (halo == null || !Fixes.AdapterOn(halo.Key) || !halo.Detect().Found) { return; }
            var selfOnly = Detection.ItemsOf(halo.Detect().Name).Where(p => TreatmentFacts.SelfOnly(p.Identifier)).Select(p => p.Name.Value).ToList();
            Check("整合 HaloWeapons：止血泡沫只對自己用", selfOnly.Count > 0, selfOnly.Count > 0 ? string.Join("、", selfOnly) : "沒有宣告");
        }
    }
}
