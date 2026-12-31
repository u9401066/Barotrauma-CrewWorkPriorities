// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §9.1): the area list and the table from every [CWP <tag>] CWP prints to its area, plus
// the key tags whose lines print by default. cwp_log and <Logging detail> name these areas (English or the Chinese word).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Which part of CWP a console line belongs to (cwp_log &lt;area&gt; opens or closes its detail).</summary>
    internal enum LogArea
    {
        /// <summary>The work board, leases, the roster, the minds.</summary>
        Board,
        /// <summary>Damage control: leaks, repairs, fires, the reactor, the dispatch.</summary>
        Damage,
        /// <summary>First aid, triage, surgery, medicine.</summary>
        Medical,
        /// <summary>Weapons, turrets, close combat, boarding.</summary>
        Combat,
        /// <summary>Storage, supplies, refuelling, outfits, salvage.</summary>
        Logistics,
        /// <summary>Home port (2.22.1).</summary>
        Home,
        /// <summary>Walking, doors, getting stuck, the helm, escorts.</summary>
        Movement,
        /// <summary>Speech, awareness, the sub alert.</summary>
        Comms,
        /// <summary>Mod safety and compatibility (2.22.2).</summary>
        Safety,
        /// <summary>Round reports, the audit, the self-check.</summary>
        Report,
        /// <summary>Anything not mapped.</summary>
        Other,
    }

    /// <summary>The table from a line's [CWP &lt;tag&gt;] to its <see cref="LogArea"/>, and the key tags (printed by default).</summary>
    internal static class LogAreas
    {
        /// <summary>Every tag CWP prints (grep "[CWP " at 2.22.2) and its area; a tag not listed is Other.</summary>
        private static readonly Dictionary<string, LogArea> tags = Build();

        /// <summary>
        /// Lines whose tag is here print by default (Key): the round's lines and RESULT, the self-check's summary, the
        /// compatibility summaries, mod safety, settings and integrations (§9.1), and the periodic perf line.
        /// </summary>
        private static readonly HashSet<string> keyTags = new HashSet<string>(StringComparer.Ordinal)
        {
            "回合", "RESULT", "自檢", "相容", "模組安全", "設定", "整合", "效能",
        };

        /// <summary>The words cwp_log and &lt;Logging detail&gt; accept for each area (English, then Chinese).</summary>
        private static readonly (LogArea Area, string English, string Chinese)[] names =
        {
            (LogArea.Board, "board", "工作板"), (LogArea.Damage, "damage", "損管"), (LogArea.Medical, "medical", "醫療"),
            (LogArea.Combat, "combat", "戰鬥"), (LogArea.Logistics, "logistics", "物資"), (LogArea.Home, "home", "母港"),
            (LogArea.Movement, "movement", "移動"), (LogArea.Comms, "comms", "通訊"), (LogArea.Safety, "safety", "安全"),
            (LogArea.Report, "report", "報告"), (LogArea.Other, "other", "其他"),
        };

        /// <summary>Every area with its two names, in order (for cwp_log's listing).</summary>
        internal static IReadOnlyList<(LogArea Area, string English, string Chinese)> Names => names;

        private static Dictionary<string, LogArea> Build()
        {
            var t = new Dictionary<string, LogArea>(StringComparer.Ordinal);
            void Put(LogArea area, params string[] list) { foreach (var s in list) { t[s] = area; } }
            // 2.22.4 (C0): 租約 (the lease mirror) and 狀態機 (the machine checks) with the board; 船況 stays in Comms (SubAlert's
            // lines; the ship mode's own lines use it too).
            Put(LogArea.Board, "工作板", "心智", "性格", "交班", "值班", "人手", "閒置", "名冊", "狀態", "事故", "協作", "執行器", "工作", "租約", "狀態機");
            // 2.22.3 (C0): 撤離 (evacuation and the pressure doors) and 電力 (the starved-load diagnosis). 2.22.4 (C0): 損管舊路徑 (the old-path meter).
            Put(LogArea.Damage, "損管", "火場", "燃料", "熔毀", "船外焊補", "滅火器", "關門", "火災", "反應爐", "撤離", "電力", "損管舊路徑",
                // 2.22.5 (C0, SPEC-2.22.5 §4.4): 收尾 (recovery; an enemy vessel's checklist logs under Combat by its explicit area).
                "收尾",
                // 2.22.8 (C0, SPEC-2.22.8 §4.4, §10.1): 門 (DoorJob and the door gate), 焊補 (Seal's method choice); 火場, 反應爐 and
                // 電力 are re-used.
                "門", "焊補",
                // 2.22.10 (C0, SPEC-2.22.10 §4.4, F-20): 破洞 (the pump diagnosis, DamageControl.PumpWhy) had no area.
                "破洞");
            Put(LogArea.Medical, "醫療", "手術", "病床", "互助", "急救", "血庫", "出艙救援", "乘客", "防疫", "傷兵", "醫療回報",
                "手術台", "掃描器", "巡房", "生命徵象", "觀察", "禁用", "後排救護", "用藥", "自我治療", "傷勢", "缺藥",
                // 2.22.6 (K4 merge, NOTES-K4 §3; K2): 醫藥 (crisis crafting, the medical self-checks), 醫療補丁 (the merged patches).
                "醫藥", "醫療補丁",
                // 2.22.8 (C0, FIXPLAN-1218 §3.1 8M-1): 給藥 (the dose log, one line per dose with its checks).
                "給藥");
            Put(LogArea.Combat, "射界", "攻防", "搭檔", "常備", "軍械", "協同", "友傷", "射線", "救援戰", "射擊", "受傷", "擊殺", "增援", "水密門", "敵船", "登艦", "拖出",
                // 2.22.8 (C0, FIXPLAN-1218 §3.2): 砲口 (the armed window, the gunner's grace, the stable firing line).
                "砲口",
                // 2.22.10 (C0, F-20): 救援 (the extraction from an enemy vessel, Extract.Tag) had no area.
                "救援",
                // 2.23.0 (K2): 守站 (the station under attack).
                "守站");
            Put(LogArea.Logistics, "貨位", "回收", "收納", "充電", "彈藥庫存", "裝備", "戰備", "潛水裝", "地板", "換裝", "攜帶", "借用", "庫存",
                "裝置", "搬運", "口袋", "換燃料", "保養", "製造", "整備", "出航檢查", "物品", "打撈",
                // 2.22.5 (C0, §10.1): 潛水衣 (the suit deadline). 查看 (the survey) is already Movement's (2.20 Investigation).
                "潛水衣",
                // 2.22.7 (C0, SPEC-2.22.7 §4.4, §10.1): 庫存 is the 2.22.1 tag (above); 拾回 (wreck and ruin salvage), 雜務 (the
                // wave-2 chores), 採購 (the purchase list).
                "拾回", "雜務", "採購",
                // 2.22.10 (C0, F-20): 戰後 (the post-battle list, PostBattle) had no area.
                "戰後");
            // 2.22.10 (C0, SPEC-2.22.10 §4.4, §10.1): 出港 (the departure machine and the recall).
            // 2.23.0 (K3): 清潔 (dirty rooms), 蟲巢 (vent nests).
            // 2.23.0 (K5): 接線 (the wiring help).
            Put(LogArea.Home, "哨站", "母港", "玩家要求", "出港", "清潔", "蟲巢", "接線");
            // 2.22.10 (K4, DOCGEN's tag check): 不出艙 (the stay-inside window, Navigation/Return/StayInside) had no area.
            Put(LogArea.Movement, "艙門", "回船", "掌舵", "自救", "卡住", "陪同", "助推器", "探索", "查看", "危害", "危險迴避", "不出艙", "路網");
            Put(LogArea.Comms, "請示", "對話", "感知", "線索", "船況", "通報", "台詞");
            // 2.22.3 (C0): 設定選單 (the settings window, client console) with 設定.
            Put(LogArea.Safety, "相容", "整合", "模組安全", "設定", "設定選單", "例外");
            // 2.26.0: 量測 (the performance table, Perf.Table.cs; detail, so no key tag, and not 效能: digest.py counts those as warnings).
            Put(LogArea.Report, "回合", "RESULT", "自檢", "效能", "稽核", "追蹤", "測試", "事件", "紀錄", "量測");
            return t;
        }

        /// <summary>The tag of a CWP line ("[CWP 損管] …" → "損管"); null when the line has none ("[CWP] …" included).</summary>
        internal static string TagOf(string line)
        {
            if (string.IsNullOrEmpty(line)) { return null; }
            int start = line.IndexOf("[CWP ", StringComparison.Ordinal);
            if (start < 0 || start > 8) { return null; }
            start += 5;
            int end = line.IndexOf(']', start);
            if (end <= start || end - start > 12) { return null; }
            return line.Substring(start, end - start).Trim();
        }

        /// <summary>
        /// The area of a console line by its tag ("[CWP 損管] …" → Damage); a bare "[CWP] 感知：…" line by its first word
        /// before "：" (→ Comms, so cwp_log comms detail opens it); Other when the tag is unknown.
        /// </summary>
        public static LogArea Of(string line)
        {
            string tag = TagOf(line) ?? BareWord(line);
            return tag != null && tags.TryGetValue(tag, out var area) ? area : LogArea.Other;
        }

        /// <summary>The first word of a bare "[CWP] word：…" line (null: not one, or no short word before "：").</summary>
        private static string BareWord(string line)
        {
            if (string.IsNullOrEmpty(line) || !line.StartsWith("[CWP] ", StringComparison.Ordinal)) { return null; }
            int end = line.IndexOf('：', 6);
            return end > 6 && end - 6 <= 6 ? line.Substring(6, end - 6).Trim() : null;
        }

        /// <summary>
        /// The line's tag is a key tag: printed by default. A bare "[CWP] …" line has no tag and is Detail of Other (2.22.2
        /// review fix, ADDENDUM §9.1: only key tags are Key; the routine 感知, sonar and tidy lines were bare). The plugin's
        /// own load lines call Log.Key; console commands answer through Lua's print, not through Log.
        /// </summary>
        public static bool IsKeyTag(string line)
        {
            if (string.IsNullOrEmpty(line)) { return false; }
            string tag = TagOf(line);
            return tag != null && keyTags.Contains(tag);
        }

        /// <summary>An area by its English or Chinese name, ignoring case; false for an unknown word.</summary>
        internal static bool TryParse(string word, out LogArea area)
        {
            area = LogArea.Other;
            if (string.IsNullOrWhiteSpace(word)) { return false; }
            word = word.Trim();
            foreach (var n in names)
            {
                if (string.Equals(n.English, word, StringComparison.OrdinalIgnoreCase) || n.Chinese == word) { area = n.Area; return true; }
            }
            return false;
        }

        /// <summary>The English name of an area (the word settings.xml and cwp_log write).</summary>
        internal static string NameOf(LogArea area)
        {
            foreach (var n in names)
            {
                if (n.Area == area) { return n.English; }
            }
            return area.ToString().ToLowerInvariant();
        }
    }
}
