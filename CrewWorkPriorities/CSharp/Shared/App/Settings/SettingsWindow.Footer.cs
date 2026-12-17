#if CLIENT
// 2.22.3 K1 (SPEC-2.22.3 §3.2 "Footer", §3.4, §5 K1 task 3): the footer (套用（N 項）, 放棄修改, 全部重設, the preset dropdown
// with 套用預設組合, 重試, 關閉), the overview's presets and last result, the confirms and the writes. Single player writes
// through SettingsService directly (A8: the window's single-player path is one of the three callers of Apply) and reads the
// snapshot again; multiplayer sends the write to the server (SettingsClient) and waits for its result, then the server's new
// state. A write's pending edits are cleared when it went through; edits made meanwhile stay. Whole file client only (R28).
// Ref R24: GUIMessageBox.cs (DrawOnTop: drawn above the pause menu, as vanilla's own verification prompt), GUIDropDown.cs,
// GUIButton.cs. Ref R32: Neurotrauma's menu (save / discard / reset at the bottom; idea only, no code copied).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The settings window's footer, presets, confirms and writes (2.22.3 §3.2, §3.4).</summary>
    internal static partial class SettingsWindow
    {
        /// <summary>The longest result line the header shows (the rest is cut).</summary>
        private const int LineCap = 300;

        /// <summary>One write sent to the server: its operation, argument and edits, and the pending edits it carries.</summary>
        private sealed class Op
        {
            /// <summary>apply | reset | preset.</summary>
            public string Kind;
            /// <summary>The argument (reset "*": every key; preset: its name).</summary>
            public string Arg;
            /// <summary>The edits (apply: key and value; reset: key with a null value).</summary>
            public List<SettingEdit> Edits;
            /// <summary>The pending edits this write carries (cleared when it went through).</summary>
            public Dictionary<string, string> Sent;
        }

        /// <summary>The footer's buttons.</summary>
        private static GUIButton applyButton, discardButton, resetAllButton, presetButton, retryButton;

        /// <summary>The preset dropdown (原版 / 平衡 / 全自動 / 上一份).</summary>
        private static GUIDropDown presetDrop;

        /// <summary>The overview's line of the last write (null when the overview isn't built).</summary>
        private static GUITextBlock overviewResult;

        /// <summary>The open confirm (null: none).</summary>
        private static GUIMessageBox confirmBox;

        /// <summary>Multiplayer: writes still to send after the one in flight (an apply followed by a reset of other keys).</summary>
        private static readonly Queue<Op> ops = new Queue<Op>();

        /// <summary>Multiplayer: the write whose result is awaited (null: none).</summary>
        private static Op inFlight;

        /// <summary>Counts the writes sent (the wait of an older one is ignored).</summary>
        private static int sentCount;

        /// <summary>The wait for a write's result.</summary>
        private static CoroutineHandle resultWait;

        /// <summary>Multiplayer: edits the server took, still shown as pending until its state of <see cref="settleRevision"/> arrives.</summary>
        private static readonly Dictionary<string, string> settle = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The revision the edits in <see cref="settle"/> were written in.</summary>
        private static int settleRevision;

        /// <summary>Builds the footer row and the note under it.</summary>
        private static void BuildFooter(GUILayoutGroup main)
        {
            var bar = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0.05f), main.RectTransform), isHorizontal: true, childAnchor: Anchor.CenterLeft) { Stretch = true, RelativeSpacing = 0.008f };
            applyButton = Button(bar, 0.17f, "", Apply);
            discardButton = Button(bar, 0.13f, Text("cwpmenu.discard", "放棄修改"), Discard);
            resetAllButton = Button(bar, 0.12f, Text("cwpmenu.resetall", "全部重設"), ResetAll);
            presetDrop = new GUIDropDown(new RectTransform(new Vector2(0.15f, 1f), bar.RectTransform), Text("cwpmenu.preset.pick", "預設組合…"), elementCount: 4);
            foreach (var name in SettingsPresets.Names.Append("prev")) { presetDrop.AddItem(PresetName(name), name); }
            presetButton = Button(bar, 0.16f, Text("cwpmenu.preset.apply", "套用預設組合"), () =>
            {
                if (presetDrop.SelectedData is string name) { AskPreset(name); }
            });
            retryButton = Button(bar, 0.1f, Text("cwpmenu.retry", "重試"), Retry);
            var close = Button(bar, 0.1f, Text("cwpmenu.close", "關閉"), Closed);
            GUITextBlock.AutoScaleAndNormalize(new[] { applyButton, discardButton, resetAllButton, presetButton, retryButton, close }.Select(b => b.TextBlock));
            new GUITextBlock(new RectTransform(new Vector2(1f, 0.03f), main.RectTransform), Text("cwpmenu.discardnote", "未套用的修改在關閉時會丟掉"),
                textColor: GUIStyle.TextColorDim, font: GUIStyle.SmallFont) { CanBeFocused = false };
        }

        /// <summary>A footer button of a relative width whose click runs <paramref name="action"/> (caught).</summary>
        private static GUIButton Button(GUILayoutGroup bar, float width, string text, Action action) =>
            new GUIButton(new RectTransform(new Vector2(width, 1f), bar.RectTransform), text, style: "GUIButtonSmall")
            {
                OnClicked = (b, o) => Guard(text.Length > 0 ? text : "套用", action),
            };

        /// <summary>The footer's labels and states: the count to apply, what may be pressed now, the overview's result line.</summary>
        private static void RefreshFooter()
        {
            if (applyButton == null) { return; }
            bool busy = inFlight != null, may = MayEdit && !busy;
            applyButton.Text = busy ? Text("cwpmenu.waiting", "等待伺服器…") : Text("cwpmenu.apply", "套用（[n] 項）", ("n", pending.Count.ToString(CultureInfo.InvariantCulture)));
            applyButton.Enabled = may && pending.Count > 0;
            discardButton.Enabled = !busy && pending.Count > 0;
            resetAllButton.Enabled = may;
            presetDrop.Enabled = may;
            presetButton.Enabled = may;
            retryButton.Enabled = GameMain.NetworkMember != null && !busy && (timedOut || SettingsClient.BindError != null);
            if (overviewResult != null) { overviewResult.Text = lastLine ?? Text("cwpmenu.nowrite", "這次還沒有套用過。"); }
        }

        /// <summary>The window closed: the footer's references, the confirm and the writes in flight are dropped.</summary>
        private static void ForgetFooter()
        {
            applyButton = discardButton = resetAllButton = presetButton = retryButton = null;
            presetDrop = null;
            overviewResult = null;
            ops.Clear();
            inFlight = null;
            settle.Clear();
            settleRevision = 0;
            sentCount++;
            if (resultWait != null) { CoroutineManager.StopCoroutines(resultWait); }
            resultWait = null;
        }

        /// <summary>
        /// The overview's own part (after the master switch's row): the three presets with what each does, the count of
        /// values that differ from the shipped ones, and the last write's line.
        /// </summary>
        private static void BuildOverview(GUIListBox list)
        {
            bool may = MayEdit;
            AddHeader(list, Text("cwpmenu.presets", "預設組合"));
            foreach (var name in SettingsPresets.Names)
            {
                var line = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0f), list.Content.RectTransform) { MinSize = new Point(0, (int)(RowHeight * 1.5f)) },
                    isHorizontal: true, childAnchor: Anchor.CenterLeft) { RelativeSpacing = 0.02f };
                string n = name;
                new GUIButton(new RectTransform(new Vector2(0.2f, 0.85f), line.RectTransform), PresetName(n), style: "GUIButtonSmall")
                {
                    Enabled = may,
                    OnClicked = (b, o) => Guard("預設組合", () => AskPreset(n)),
                };
                new GUITextBlock(new RectTransform(new Vector2(0.78f, 1f), line.RectTransform), PresetWhat(n), font: GUIStyle.SmallFont, wrap: true) { CanBeFocused = false };
            }
            int differ = (snapshot?.Rows ?? Array.Empty<SettingRow>()).Count(r => !Same(r, r.Value, r.Shipped));
            AddNote(list, Text("cwpmenu.overrides", "和出廠值不同的設定：[n] 項（標成橘色）", ("n", differ.ToString(CultureInfo.InvariantCulture))));
            AddHeader(list, Text("cwpmenu.lastwrite", "最後一次套用"));
            overviewResult = new GUITextBlock(new RectTransform(new Vector2(1f, 0f), list.Content.RectTransform) { MinSize = new Point(0, RowHeight * 2) },
                lastLine ?? Text("cwpmenu.nowrite", "這次還沒有套用過。"), font: GUIStyle.SmallFont, wrap: true) { CanBeFocused = false };
        }

        /// <summary>What a preset does, in one line (the overview and the confirm).</summary>
        private static string PresetWhat(string name) => name switch
        {
            "vanilla" => Text("cwpmenu.vanilla.what", "下一回合起 CWP 不掛任何修補；載入時的物品修正要重開遊戲才會消失。"),
            "balanced" => Text("cwpmenu.balanced.what", "CWP 的出廠設定。"),
            "autonomy" => Text("cwpmenu.autonomy.what", "平衡，再加上：清空敵船後去搬物資、聽到怪物警報會換裝。"),
            _ => Text("cwpmenu.prev.what", "換回上一份設定檔；目前的這份會變成上一份。"),
        };

        /// <summary>套用: the pending edits are written (single player at once; multiplayer: values, then resets of other keys).</summary>
        private static void Apply()
        {
            EndTyping(drop: false);
            if (!MayEdit || pending.Count == 0 || inFlight != null) { return; }
            var sent = new Dictionary<string, string>(pending, StringComparer.Ordinal);
            if (GameMain.NetworkMember == null)
            {
                var edits = sent.Select(p => new SettingEdit(p.Key, p.Value)).ToList();
                WriteHere(rev => SettingsService.Apply(edits, rev, Who), sent);
                return;
            }
            var values = sent.Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            var resets = sent.Where(p => p.Value == null).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            if (values.Count > 0) { ops.Enqueue(new Op { Kind = "apply", Arg = "", Edits = values.Select(p => new SettingEdit(p.Key, p.Value)).ToList(), Sent = values }); }
            if (resets.Count > 0) { ops.Enqueue(new Op { Kind = "reset", Arg = "", Edits = resets.Keys.Select(k => new SettingEdit(k, null)).ToList(), Sent = resets }); }
            SendNext(snapshot.Revision);
        }

        /// <summary>放棄修改: every pending edit goes; the editors show the values in force again.</summary>
        private static void Discard()
        {
            if (frame == null || inFlight != null) { return; }
            EndTyping(drop: true);
            pending.Clear();
            generation++;
            Refill();
            RefreshChrome();
        }

        /// <summary>全部重設: after a confirm, every setting goes back to its shipped value (lists of elements stay).</summary>
        private static void ResetAll() => Confirm(Text("cwpmenu.resetall.confirm", "所有設定都回到出廠值（settings.xml 裡的職業、角色等清單不動）。確定嗎？"), () =>
        {
            var sent = new Dictionary<string, string>(pending, StringComparer.Ordinal);
            if (GameMain.NetworkMember == null)
            {
                WriteHere(rev => SettingsService.Reset(null, rev, Who), sent);
                return;
            }
            ops.Clear();
            ops.Enqueue(new Op { Kind = "reset", Arg = "*", Edits = new List<SettingEdit>(), Sent = sent });
            SendNext(snapshot.Revision);
        });

        /// <summary>A preset (or 上一份) after a confirm that says what it does and that the old file is kept (§3.4).</summary>
        private static void AskPreset(string name)
        {
            string text = name == "prev" ? PresetWhat(name)
                : Text("cwpmenu.preset.confirm", "套用「[name]」會取代目前的設定，舊檔留在 settings.prev.xml。[what]", ("name", PresetName(name)), ("what", PresetWhat(name)));
            Confirm(text, () =>
            {
                var sent = new Dictionary<string, string>(pending, StringComparer.Ordinal);
                if (GameMain.NetworkMember == null)
                {
                    WriteHere(rev => SettingsService.ApplyPreset(name, rev, Who), sent);
                    return;
                }
                ops.Clear();
                ops.Enqueue(new Op { Kind = "preset", Arg = name, Edits = new List<SettingEdit>(), Sent = sent });
                SendNext(snapshot.Revision);
            });
        }

        /// <summary>重試 (multiplayer): binds again if that failed, and asks the server again.</summary>
        private static void Retry()
        {
            timedOut = false;
            SettingsClient.Retry();
            RefreshChrome();
        }

        /// <summary>A confirm above the pause menu (Yes / No, vanilla's texts); Yes runs <paramref name="yes"/> while the window is still open.</summary>
        private static void Confirm(string text, Action yes)
        {
            EndTyping(drop: false);
            if (frame == null || !MayEdit || inFlight != null) { return; }
            CloseConfirm();
            var box = new GUIMessageBox(Text("cwpmenu.confirm.title", "CWP 設定"), text, new LocalizedString[] { TextManager.Get("Yes"), TextManager.Get("No") }) { DrawOnTop = true };
            box.Buttons[0].OnClicked = (b, o) =>
            {
                CloseConfirm();
                return Guard("確認", () => { if (frame != null) { yes(); } });
            };
            box.Buttons[1].OnClicked = (b, o) =>
            {
                CloseConfirm();
                return true;
            };
            confirmBox = box;
        }

        /// <summary>Closes the open confirm.</summary>
        private static void CloseConfirm()
        {
            confirmBox?.Close();
            confirmBox = null;
        }

        /// <summary>Single player: one write through the service on the shown revision, its result, then the settings read again.</summary>
        private static void WriteHere(Func<int, SettingsVerdict> write, Dictionary<string, string> sent)
        {
            var verdict = write(snapshot?.Revision ?? SettingsService.Revision);
            Took(verdict, sent);
            Show(SettingsService.State(mayEdit: true));
        }

        /// <summary>Multiplayer: sends the next queued write on <paramref name="revision"/> and waits for its result.</summary>
        private static void SendNext(int revision)
        {
            inFlight = null;
            if (ops.Count == 0 || frame == null)
            {
                RefreshChrome();
                return;
            }
            var op = ops.Dequeue();
            if (SettingsClient.SendSet(op.Kind, op.Arg, op.Edits, revision) == 0)
            {
                ops.Clear();
                lastOk = false;
                lastLine = Text("cwpmenu.sendfail", "送不出去：[why]", ("why", SettingsClient.BindError ?? "?"));
                RefreshChrome();
                return;
            }
            inFlight = op;
            int token = ++sentCount;
            if (resultWait != null) { CoroutineManager.StopCoroutines(resultWait); }
            resultWait = CoroutineManager.Invoke(() => Guard("等待套用結果", () => NoResult(token)), SettingsClient.Wait);
            RefreshChrome();
        }

        /// <summary>Multiplayer: the awaited write's result (SettingsClient); a following write goes on the new revision.</summary>
        internal static void Answered(SettingsVerdict verdict)
        {
            if (frame == null || inFlight == null) { return; }
            var op = inFlight;
            inFlight = null;
            sentCount++;
            Took(verdict, op.Sent);
            if (verdict.Ok && ops.Count > 0)
            {
                SendNext(verdict.Revision);
                return;
            }
            ops.Clear();
            // Refused (stale, not the owner, nothing written): the settings are asked for again; an accepted write's new state
            // comes from the server by itself.
            if (!verdict.Ok) { SettingsClient.RequestState(); }
            Refill();
            RefreshChrome();
        }

        /// <summary>Multiplayer: no result within the wait; the write is given up (the server may not run CWP 2.22.3).</summary>
        private static void NoResult(int token)
        {
            resultWait = null;
            if (frame == null || inFlight == null || token != sentCount) { return; }
            inFlight = null;
            ops.Clear();
            lastOk = false;
            lastLine = Text("cwpmenu.noresult", "伺服器沒有回覆這次套用（可能沒裝 CWP 2.22.3 以上）");
            RefreshChrome();
        }

        /// <summary>
        /// A write's result: its line (with the refused keys) for the header; when it went through, the edits it carried are
        /// no longer pending, at once in single player, in multiplayer when the server's state of that revision is shown
        /// (until then the editors keep showing them, not the values from before the write).
        /// </summary>
        private static void Took(SettingsVerdict verdict, Dictionary<string, string> sent)
        {
            lastOk = verdict.Ok;
            lastLine = Describe(verdict);
            if (verdict.Ok && sent != null)
            {
                if (GameMain.NetworkMember == null || (snapshot != null && snapshot.Revision >= verdict.Revision)) { Unpend(sent); }
                else
                {
                    settleRevision = Math.Max(settleRevision, verdict.Revision);
                    foreach (var p in sent) { settle[p.Key] = p.Value; }
                }
            }
            generation++;
            RefreshChrome();
        }

        /// <summary>A new snapshot: once it is at the revision of the writes that went through, their edits are no longer pending.</summary>
        private static void Settle(SettingsSnapshot s)
        {
            if (settle.Count == 0 || s.Revision < settleRevision) { return; }
            Unpend(settle);
            settle.Clear();
            settleRevision = 0;
        }

        /// <summary>The edits that were written leave the pending list (an edit changed again since stays).</summary>
        private static void Unpend(Dictionary<string, string> sent)
        {
            foreach (var p in sent)
            {
                if (pending.TryGetValue(p.Key, out string now) && now == p.Value) { pending.Remove(p.Key); }
            }
        }

        /// <summary>A verdict as the header shows it: the stale line in the player's language, else the first line without its tag; then the refused keys.</summary>
        private static string Describe(SettingsVerdict verdict)
        {
            string line = verdict.Line ?? "";
            if (line == SettingsService.StaleLine) { line = Text("cwpmenu.stale", "設定剛被別人改過，已重新載入，請再套用一次"); }
            else
            {
                line = line.Split('\n')[0].Trim();
                if (line.StartsWith("[CWP 設定]", StringComparison.Ordinal)) { line = line.Substring("[CWP 設定]".Length).Trim(); }
                if (line.Length == 0) { line = verdict.Ok ? Text("cwpmenu.done", "已套用。") : Text("cwpmenu.notdone", "沒有寫入。"); }
            }
            if (verdict.Rejected != null && verdict.Rejected.Count > 0)
            {
                line += "　" + Text("cwpmenu.rejected", "沒有套用：[list]", ("list", string.Join("、", verdict.Rejected.Select(r => $"{r.Key}（{r.Why}）"))));
            }
            return line.Length > LineCap ? line.Substring(0, LineCap) + "…" : line;
        }
    }
}
#endif
