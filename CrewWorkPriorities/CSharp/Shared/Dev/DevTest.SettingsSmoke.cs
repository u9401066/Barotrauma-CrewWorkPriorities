// contract 2.22.3 C0 (SPEC-2.22.3 §4.6, §8.3). Owner after C0: K2. Called by LiveCheck's group "設定選單" (DevTest.LiveCheck.cs,
// integrator). Smoke and edge checks on this round's real state, read-only, only failures print; no logic mirrored from the
// code under test.
// 2.22.3 K2 (§8.3): labels in three languages (CWP's own packs, loaded quietly first: Ref R29 TextManager.cs
// TextPacks, TextPack.VerifyLoaded), every section has a tab, the presets name known keys, the snapshot's values against what
// Config and the Fixes switches hold now, access by owner, the master gate (patched methods, leases) and the wire's round trip on the real snapshot.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "設定選單" (2.22.3, K2).</summary>
    internal static partial class DevTest
    {
        /// <summary>The group "設定選單": labels per language, every section has a tab, presets name known keys, the snapshot round trip, access, the master gate, the wire round trip (§8.3).</summary>
        private static void SettingsSmoke()
        {
            SettingsLabelsSmoke();
            Check("設定選單 每一段設定都有分頁", SchemaLayout.Unmapped.Count == 0, $"沒有分頁：{string.Join("、", SchemaLayout.Unmapped)}");
            var unknown = SettingsPresets.Names.SelectMany(SettingsPresets.UnknownKeys).Select(k => $"設定選單：預設組合 {k}").ToList();
            Sweep("設定選單 預設組合只寫認得的設定", unknown, SettingsPresets.Names.Length, "個預設組合");
            // 2.25.0 S1: Config/MainMenu.xml (made offline by tools/mainmenu.py) against the schema and the shipped values of this game.
            Sweep("設定選單 主選單的設定和出廠值一致", MainMenuStore.Stale().Select(k => $"設定選單：主選單 {k}").ToList(), MainMenuStore.Count, "項設定");
            var snapshot = SettingsService.State(true);
            SettingsValuesSmoke(snapshot);
            SettingsAccessSmoke();
            SettingsGateSmoke();
            SettingsWireSmoke(snapshot);
#if CLIENT
            // 2.22.3 merge: K1's pause-menu button on a client that is the authority (single player); null = the button went
            // in (or the menu has not opened yet) and no window handler failed this session.
            string menu = SettingsMenu.Problems();
            Check("設定選單 暫停選單按鈕和視窗沒有出錯", menu == null, $"設定選單：{menu}");
#endif
        }

        /// <summary>Item 1: per language, how many settings have a "cwp.setting.&lt;key&gt;" text in CWP's own settings packs (N/N in all three).</summary>
        private static void SettingsLabelsSmoke()
        {
            var all = Schema.All;
            var parts = new List<string>();
            bool ok = true;
            foreach (var (language, shown) in new[] { ("English", "en"), ("Traditional Chinese", "繁"), ("Simplified Chinese", "簡") })
            {
                var packs = OwnSettingsPacks(language);
                int n = all.Count(s => s.LabelKey != null && packs.Any(p => p.Texts.ContainsKey(s.LabelKey.ToIdentifier())));
                parts.Add($"{shown} {n}/{all.Count}");
                ok &= n == all.Count;
            }
            Check("設定選單 每個設定都有三種語言的名稱", ok, "標籤 " + string.Join("、", parts));
        }

        /// <summary>CWP's own packs of a language, each loaded (VerifyLoaded first: the Texts getter would log a line).</summary>
        private static List<TextPack> OwnSettingsPacks(string language)
        {
            var list = PhraseTexts.Packs(language).ToList();
            foreach (var pack in list) { pack.VerifyLoaded(); }
            return list;
        }

        /// <summary>
        /// Item 4: every Fixes switch and number and the root's values in the snapshot equal what the code reads now.
        /// </summary>
        private static void SettingsValuesSmoke(SettingsSnapshot snapshot)
        {
            var rows = new Dictionary<string, SettingRow>(StringComparer.Ordinal);
            foreach (var r in snapshot.Rows) { rows.TryAdd(r.Key, r); }
            var bad = new List<string>();
            void Same(string key, string now)
            {
                if (!rows.TryGetValue(key, out var row)) { bad.Add($"設定選單：快照沒有 {key}"); }
                else if (row.Value != now) { bad.Add($"設定選單：{key} 快照 {row.Value}、實際 {now}"); }
            }
            string Num(float f) => f.ToString(CultureInfo.InvariantCulture);
            string Flag(bool b) => b ? "true" : "false";
            // cwp_board record turns its switch on and off without the settings (WorkBoard.SetRecording), cwp_trace the root's trace.
            foreach (var s in Fixes.All.Where(s => s != Fixes.Record)) { Same($"{s.Section.ToLowerInvariant()}.{s.Attr.ToLowerInvariant()}", Flag(s.Value)); }
            foreach (var n in Fixes.Numbers) { Same($"{n.Section.ToLowerInvariant()}.{n.Attr.ToLowerInvariant()}", Num(n.Value)); }
            Same("enabled", Flag(Config.EnabledInFile));
            Same("disableunlisted", Flag(Config.DisableUnlisted));
            Same("toppriority", Num(Config.TopPriority));
            Same("step", Num(Config.Step));
            Same("minpriority", Num(Config.MinPriority));
            Same("combatrange", Num(Config.CombatRange));
            Sweep("設定選單 快照的值等於現在讀到的值", bad, Fixes.All.Count - 1 + Fixes.Numbers.Count + 6, "項");
            SettingsInvasive(snapshot);
        }

        /// <summary>The part that writes a setting (tools/devtest): not in the mod, the call goes with it.</summary>
        static partial void SettingsInvasive(SettingsSnapshot snapshot);

        /// <summary>Item 5: on a server only the owner may write (nobody without an owner); in single player the player may.</summary>
        private static void SettingsAccessSmoke()
        {
#if SERVER
            var server = GameMain.Server;
            if (server != null)
            {
                var owner = server.OwnerConnection;
                var wrong = server.ConnectedClients.Where(c => (owner == null || c.Connection != owner) && !c.HasPermission(Barotrauma.Networking.ClientPermissions.All) && SettingsAccess.MayEdit(c))
                    .Select(c => $"設定選單：{c.Name} 不是房主也沒有全部權限，卻可以改設定（房主 {(owner == null ? "沒有" : "有")}）").ToList();
                Sweep("設定選單 只有房主和有全部權限的玩家可以改設定", wrong, server.ConnectedClients.Count, "個客戶端");
                return;
            }
#endif
            if (GameMain.NetworkMember == null) { Check("設定選單 單人遊戲可以改設定", SettingsAccess.MayEdit(null)); }
        }

        /// <summary>
        /// Item 6: while the master gate holds the patches off, CWP's patched methods are the kept modules' (the settings menu on
        /// a client, the content fixes everywhere) and no lease is held; otherwise the count is the round start's.
        /// </summary>
        private static void SettingsGateSmoke()
        {
            int patched = Patcher.OwnPatchedMethods();
            if (Modules.Gated)
            {
                var kept = new HashSet<string>(Modules.All.Where(m => m.KeepWhenDisabled).Select(m => m.Name), StringComparer.Ordinal);
                int expected = Bindings.All.Where(b => b.Kind == BindingKind.Patch && b.Ok && kept.Contains(b.Owner ?? "")).Select(b => b.Name).Distinct().Count();
                Check("設定選單 停用時只留保留的修補（設定選單、相容修正）、沒有租約", patched == expected && Leases.Count == 0, $"CWP 修補的方法 {patched}（應為 {expected}）、租約 {Leases.Count}");
                return;
            }
            if (Compat.PatchedAtRoundStart < 0) { return; }
            Check("設定選單 啟用時修補的方法數和回合開始時一樣", patched == Compat.PatchedAtRoundStart, $"現在 {patched}、回合開始 {Compat.PatchedAtRoundStart}");
        }

        /// <summary>
        /// Item 7: the real snapshot through the wire and back (full and short rows: count and every field, pages within
        /// PageBytes), a set request and a result, and a wrong format refused.
        /// </summary>
        private static void SettingsWireSmoke(SettingsSnapshot snapshot)
        {
            string getHeader = SettingsWire.EncodeGet();
            bool get = SettingsWire.TryDecodeGet(getHeader, out var schema, out var mod) && schema == Schema.Version && mod == Config.ModVersion;
            (string Header, string Body) first = default;
            foreach (bool full in new[] { true, false })
            {
                var pages = SettingsWire.EncodeState(snapshot, full);
                if (full) { first = pages[0]; }
                var back = new List<SettingRow>();
                var bad = new List<string>();
                for (int i = 0; i < pages.Count; i++)
                {
                    var (header, body) = pages[i];
                    if (Encoding.UTF8.GetByteCount(body) > SettingsWire.PageBytes) { bad.Add($"設定選單：第 {i + 1} 頁 {Encoding.UTF8.GetByteCount(body)} 位元組"); }
                    if (!SettingsWire.TryDecodeStatePage(header, body, out var page)) { bad.Add($"設定選單：第 {i + 1} 頁解不開"); continue; }
                    if (page.Page != i + 1 || page.Pages != pages.Count || page.Revision != snapshot.Revision || page.MayEdit != snapshot.MayEdit ||
                        page.SchemaVersion != snapshot.SchemaVersion || page.Full != full) { bad.Add($"設定選單：第 {i + 1} 頁的標頭不對（{header}）"); }
                    back.AddRange(page.Rows);
                }
                if (back.Count != snapshot.Rows.Count) { bad.Add($"設定選單：送出 {snapshot.Rows.Count} 項、收到 {back.Count} 項"); }
                else
                {
                    for (int i = 0; i < back.Count; i++)
                    {
                        string why = RowDiffers(snapshot.Rows[i], back[i], full);
                        if (why != null) { bad.Add($"設定選單：{snapshot.Rows[i].Key} {why}"); }
                    }
                }
                Sweep($"設定選單 快照經過網路格式來回不變（{(full ? "完整" : "精簡")}，{pages.Count} 頁）", bad, snapshot.Rows.Count, "項");
            }
            var edits = new[] { new SettingEdit("shipfixes.evacmargin", "20"), new SettingEdit("enabled", null) };
            var (setHeader, setBody) = SettingsWire.EncodeSet(7, "apply", "", 42, edits);
            bool set = SettingsWire.TryDecodeSet(setHeader, setBody, out var req) && req.BaseRevision == 7 && req.RequestId == 42 && req.Op == "apply" &&
                req.Edits.Count == 2 && req.Edits[0].Key == "shipfixes.evacmargin" && req.Edits[0].Value == "20" && req.Edits[1].Value == null;
            // 2.22.3 review (client-1): the reason is the schema's own words for a real out-of-range value, and the code, count
            // and argument the window words travel with it.
            string outside = Schema.Find("ShipFixes", "evacmargin") is SettingInfo margin ? Schema.Validate(margin, "99", out _) : null;
            var verdict = new SettingsVerdict(false, 5, "[CWP 設定] 拒絕 1 項：a|b\n第二行", new[] { ("shipfixes.evacmargin", outside ?? "") }, "nothing", 1, "x|y");
            var (resultHeader, resultBody) = SettingsWire.EncodeResult(verdict, 42);
            bool result = SettingsWire.TryDecodeResult(resultHeader, resultBody, out var v, out int id) && id == 42 && !v.Ok && v.Revision == 5 &&
                v.Line == verdict.Line && v.Code == "nothing" && v.Count == 1 && v.Rejected.Count == 1 && v.Rejected[0].Key == "shipfixes.evacmargin" &&
                v.Rejected[0].Why == outside && SettingsWire.WhyCode(outside).Code == "range";
            Check("設定選單 讀取、修改請求和結果經過網路格式來回不變", get && set && result, $"讀取 {get}、請求 {set}、結果 {result}");

            // Change just the format of a real message. A hard-coded "2" became a valid format in 2.27.0.
            foreach (int other in new[] { SettingsWire.Format - 1, SettingsWire.Format + 1 })
            {
                string ChangeFormat(string header) => other.ToString(CultureInfo.InvariantCulture) + header.Substring(header.IndexOf('|'));
                bool read = SettingsWire.TryDecodeGet(ChangeFormat(getHeader), out _, out _);
                bool state = SettingsWire.TryDecodeStatePage(ChangeFormat(first.Header), first.Body, out _);
                bool write = SettingsWire.TryDecodeSet(ChangeFormat(setHeader), setBody, out _);
                bool reply = SettingsWire.TryDecodeResult(ChangeFormat(resultHeader), resultBody, out _, out _);
                Check($"設定選單 不接受格式 {other}", !read && !state && !write && !reply, $"接受讀取 {read}、分頁 {state}、修改 {write}、回覆 {reply}");
            }
            // Keep the format valid so that these cases reach the revision and field-count checks.
            string format = SettingsWire.Format.ToString(CultureInfo.InvariantCulture);
            bool badRevision = SettingsWire.TryDecodeSet(format + "|x|apply||42", setBody, out _);
            bool shortResult = SettingsWire.TryDecodeResult(format + "|1|5", "", out _, out _);
            Check("設定選單 拒收修訂號錯誤或欄位不足的訊息", !badRevision && !shortResult, $"接受無效修訂號 {badRevision}、截短回覆 {shortResult}");
        }

        /// <summary>Why a row read back differs from the one sent (null: the same; short rows: key, value, shipped, source).</summary>
        private static string RowDiffers(SettingRow sent, SettingRow got, bool full)
        {
            if (sent.Key != got.Key) { return $"鍵 {got.Key}"; }
            if (sent.Value != got.Value || sent.Shipped != got.Shipped || sent.FromUser != got.FromUser) { return $"值 {got.Value}／{got.Shipped}／{got.FromUser}"; }
            if (!full) { return null; }
            static bool SameBound(float a, float b) => float.IsNaN(a) ? float.IsNaN(b) : a == b;
            if (sent.Type != got.Type || sent.Kind != got.Kind || sent.Tab != got.Tab || sent.Order != got.Order || sent.Applies != got.Applies) { return "版面不同"; }
            if (!SameBound(sent.Min, got.Min) || !SameBound(sent.Max, got.Max)) { return $"範圍 {got.Min}–{got.Max}"; }
            string Choices(SettingRow r) => r.Choices == null ? "" : string.Join(",", r.Choices);
            if (Choices(sent) != Choices(got) || (sent.Words ?? "") != (got.Words ?? "")) { return "選項或說明不同"; }
            return null;
        }
    }
}
