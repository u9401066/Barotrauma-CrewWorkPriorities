#if CLIENT
// 2.22.3 review (client-1): a write's result and a bind failure as the window shows them, in the player's language. The
// server's (or, in single player, the service's) Traditional Chinese line stays the log's; the window words the result from
// its codes (SettingsVerdict.Code, Count, Arg; a refused key's reason through SettingsWire.WhyCode) with the cwpmenu.result.*,
// cwpmenu.why.* and cwpmenu.bind.* texts of Texts/Settings/Menu.*.xml. An unknown code (another CWP version) shows the line
// as before: its first line without the [CWP 設定] tag. 2.25.0: the tabs' and presets' names too. Whole file client only (lint R28). Ref R29: TextManager.cs Get (through
// SettingsWindow.Text).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The settings window's wording of a write's result and of a bind failure (2.22.3 review, client-1).</summary>
    internal static partial class SettingsWindow
    {
        /// <summary>The longest result line the header shows (the rest is cut).</summary>
        private const int LineCap = 300;

        /// <summary>A verdict as the header shows it: its codes in the player's language (else the line without its tag), then the refused keys.</summary>
        private static string Describe(SettingsVerdict verdict)
        {
            var codes = (verdict.Code ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            string line = codes.Length > 0 ? MainText(codes[0], verdict) : null;
            if (line == null) { line = RawLine(verdict); }
            else
            {
                foreach (var extra in codes.Skip(1).Select(ExtraText).Where(t => t != null)) { line += " " + extra; }
            }
            if (verdict.Rejected != null && verdict.Rejected.Count > 0)
            {
                var list = verdict.Rejected.Select(r => $"{KeyLabel(r.Key)}（{WhyText(r.Why)}）");
                line += "　" + Text("cwpmenu.rejected", "沒有套用：[list]", ("list", string.Join("、", list)));
            }
            return line.Length > LineCap ? line.Substring(0, LineCap) + "…" : line;
        }

        /// <summary>The line as the server wrote it: the stale line in the player's language, else the first line without its tag.</summary>
        private static string RawLine(SettingsVerdict verdict)
        {
            string line = verdict.Line ?? "";
            if (line == SettingsService.StaleLine) { return Text("cwpmenu.stale", "設定剛被別人改過，已重新載入，請再套用一次"); }
            line = line.Split('\n')[0].Trim();
            if (line.StartsWith("[CWP 設定]", StringComparison.Ordinal)) { line = line.Substring("[CWP 設定]".Length).Trim(); }
            return line.Length > 0 ? line : verdict.Ok ? Text("cwpmenu.done", "已套用。") : Text("cwpmenu.notdone", "沒有寫入。");
        }

        /// <summary>The verdict's main code in words (null: a code this version doesn't know).</summary>
        private static string MainText(string code, SettingsVerdict v)
        {
            string n = v.Count.ToString(CultureInfo.InvariantCulture);
            return code switch
            {
                "changed" => Text("cwpmenu.result.changed", "改了 [n] 項設定。", ("n", n)),
                "nochange" => Text("cwpmenu.result.nochange", "沒有改變（和現在一樣）。"),
                "reset" => Text("cwpmenu.result.reset", "[n] 項設定回到出廠值。", ("n", n)),
                "preset" => Text("cwpmenu.result.preset", "已套用預設組合「[name]」（改了 [n] 項）。", ("name", PresetName(v.Arg)), ("n", n)),
                "prev" => Text("cwpmenu.result.prev", "已換回上一份設定（改了 [n] 項）。", ("n", n)),
                "stale" => Text("cwpmenu.stale", "設定剛被別人改過，已重新載入，請再套用一次"),
                "notowner" => Text("cwpmenu.result.notowner", "只有房主和有全部權限的玩家可以修改設定。"),
                "disabled" => Text("cwpmenu.disabled", "伺服器關閉了設定選單"),
                "malformed" => Text("cwpmenu.result.malformed", "伺服器看不懂這個請求（你和伺服器的 CWP 版本不同？）"),
                "badfile" => Text("cwpmenu.result.badfile", "settings.xml 讀不懂，沒有寫入；先修好或刪掉它。"),
                "nothing" => Text("cwpmenu.result.nothing", "沒有套用任何設定。"),
                "nofile" => Text("cwpmenu.result.nofile", "還沒有使用者設定檔，沒有東西要還原。"),
                "noreset" => Text("cwpmenu.result.noreset", "使用者設定裡沒有要還原的項目。"),
                "prevfail" => Text("cwpmenu.result.prevfail", "沒有能換回的上一份設定（settings.prev.xml 不存在或讀不懂）。"),
                "previo" => Text("cwpmenu.result.previo", "沒有換：有個檔讀不到或寫不進去（原因在主控台）。settings.xml 沒動。"),
                "badpreset" => Text("cwpmenu.result.badpreset", "不認得預設組合「[name]」。", ("name", v.Arg)),
                "presetmissing" => Text("cwpmenu.result.presetmissing", "讀不到預設組合檔 Presets/[name].xml（模組檔案不完整？）", ("name", v.Arg)),
                _ => null,
            };
        }

        /// <summary>A following code in words (null: none, or unknown).</summary>
        private static string ExtraText(string code) => code switch
        {
            "saved" => Text("cwpmenu.result.saved", "舊檔存為 settings.prev.xml。"),
            "keptprev" => Text("cwpmenu.result.keptprev", "settings.prev.xml 沒動（剛才的檔沒有改變，或只是沒改過的預設組合）。"),
            "reloadfail" => Text("cwpmenu.result.reloadfail", "重新載入失敗：舊設定照用（原因在主控台）。"),
            "fileoff" => Text("cwpmenu.result.fileoff", "priorities.xml 設了 usersettings=\"false\"：settings.xml 現在不會被讀。"),
            _ => null,
        };

        /// <summary>A refused key's reason in words (SettingsWire.WhyCode; an unknown one as the server wrote it).</summary>
        private static string WhyText(string why)
        {
            var (code, arg, choices) = SettingsWire.WhyCode(why);
            return code switch
            {
                "control" => Text("cwpmenu.why.control", "不能有控制字元"),
                "bool" => Text("cwpmenu.why.bool", "要是 true 或 false"),
                "number" => Text("cwpmenu.why.number", "要是數字"),
                "range" => Text("cwpmenu.why.range", "超出 [range]", ("range", arg)),
                "choice" => Text("cwpmenu.why.choice", "可用：[list]", ("list", arg)),
                "words" => Text("cwpmenu.why.words", "不認得：[list]（可用：[choices]）", ("list", arg), ("choices", choices)),
                "unknown" => Text("cwpmenu.why.unknown", "不認得這個設定"),
                "shippedonly" => Text("cwpmenu.why.shippedonly", "只從模組附的 priorities.xml 讀"),
                _ => why ?? "",
            };
        }

        /// <summary>A tab's name (cwp.tab.&lt;tab&gt;; the Traditional Chinese name of §4.2 when CWP's texts don't have it).</summary>
        private static string TabName(SettingTab tab) => Text("cwp.tab." + tab.ToString().ToLowerInvariant(), tab switch
        {
            SettingTab.Overview => "總覽",
            SettingTab.Choices => "你決定",
            SettingTab.Board => "工作板",
            SettingTab.Damage => "損管與維生",
            SettingTab.Medical => "醫療",
            SettingTab.Combat => "戰鬥",
            SettingTab.Logistics => "物流與母港",
            SettingTab.Comms => "通訊與紀錄",
            SettingTab.Mods => "你的模組",
            SettingTab.Compat => "相容與安全",
            _ => "進階（暫留，2.23 決定）",
        });

        /// <summary>A preset's name in the player's language ("" or unknown: 「（沒有）」 / the file name).</summary>
        private static string PresetName(string name) => string.IsNullOrEmpty(name) ? Text("cwpmenu.preset.none", "（沒有）") : name switch
        {
            "vanilla" => Text("cwpmenu.preset.vanilla", "原版"),
            "balanced" => Text("cwpmenu.preset.balanced", "平衡"),
            "autonomy" => Text("cwpmenu.preset.autonomy", "全自動"),
            "prev" => Text("cwpmenu.preset.prev", "上一份"),
            _ => name,
        };

        /// <summary>A key as the window names it (its row's label when the snapshot has it, else the key).</summary>
        private static string KeyLabel(string key)
        {
            var row = snapshot?.Rows?.FirstOrDefault(r => r.Key == key);
            return row != null ? LabelOf(row) : key ?? "";
        }

        /// <summary>Why the sync could not be bound, in the player's language (SettingsClient.BindCode; else its words as recorded).</summary>
        private static string BindText()
        {
            string raw = SettingsClient.BindError ?? "?";
            return SettingsClient.BindCode switch
            {
                "noclient" => Text("cwpmenu.bind.noclient", "沒有連線"),
                "nonetworking" => Text("cwpmenu.bind.nonetworking", "LuaCs 沒有網路服務"),
                "noreceive" => Text("cwpmenu.bind.noreceive", "LuaCs 的網路服務找不到接收訊息的方法"),
                "nostart" => Text("cwpmenu.bind.nostart", "LuaCs 的網路服務找不到建立訊息的方法"),
                "nosend" => Text("cwpmenu.bind.nosend", "LuaCs 的網路服務找不到送出訊息的方法"),
                "exception" => Text("cwpmenu.bind.exception", "綁定時出錯：[why]", ("why", raw)),
                _ => raw,
            };
        }
    }
}
#endif
