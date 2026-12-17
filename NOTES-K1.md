# NOTES-K1: 2.22.3 client settings window

Branch `wf/K1`, based on C0 `d7ba463`. K1 edited only its own files (SPEC §5):

- `App/Settings/SettingsMenu.cs`
- `SettingsWindow.cs`, `SettingsWindow.Rows.cs`, `SettingsWindow.Footer.cs`
- `SettingsClient.cs`
- `Texts/Settings/Menu.{English,TraditionalChinese,SimplifiedChinese}.xml`

There are two more files: this NOTES file and `work/compare-K1.txt`. A copy of the compare file is in `tools/work/` (git-ignored). The integrator may drop `work/` when merging.

No shared file was edited. `docs/MODULES.md` and `tools/patchlist.txt` come out the same after `inspect.ps1 update`, apart from line endings, and both were restored.

## REFERENCES rows

The existing rows R22, R23, R24, R29, R31 and R32 cover K1, and each is cited at its use site.

**Proposed amendments.** Append these use sites and APIs to the rows:

- **R22:**
  - The MinSize fit in `SettingsMenu.FitColumn` is CWP's own formula, not vanilla's copied. It adds `max(Rect.Height, MinSize.Y) + AbsoluteSpacing` over the visible, non-ignored children, divides by the column's RelativeSize.Y, and only grows MinSize.Y.
  - So R22 stays **API use**. No derived-code header is needed.
  - Add `GUI.KeyboardDispatcher` (used in `SettingsWindow.Rows.cs` EndTyping).
- **R24:**
  - Add `GUITextBox.Deselect` / `Update`. The box deselects itself on a click elsewhere, and that click is not ordered against the button's click.
  - Add `GUIComponent.IsChildOf`.
- **R29:**
  - Add `TextManager.TextPacks`, `TextPack.Texts` / `VerifyLoaded` / `ContentFile`, and `LocalizedString.Loaded` / `UsingDefaultLanguageAsFallback`. The lookup is the same as in Crew/Speech/Lines.cs.
  - Use sites: `SettingsWindow.cs` (Text, Lookup) and `SettingsWindow.Rows.cs`.

**New row:**

| R33 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `BarotraumaShared/SharedSource/Utils/CoroutineManager.cs` (`Invoke(Action, float delay)`, `StopCoroutines(CoroutineHandle)`); `BarotraumaShared/SharedSource/Settings/GameSettings.cs` (`CurrentConfig.Language`) | `App/Settings/SettingsClient.cs` (5 s wait for the state), `SettingsWindow.Footer.cs` (5 s wait for a write's result), `SettingsWindow.cs` (`Language()`) (2.22.3, K1) | API use | Terms: R5 |

## Vanilla / LuaCs evidence

`dec/menu/vanilla` is the official source at v1.15.40.0. The `v2223/dec/cl_*` files are the client decompile. `lcs_` is the LuaCs 1.0.125 client NetworkingService.

**GUI.cs** (official, v1.15.40.0):

| Lines | What it shows |
|---|---|
| 2613–2616 | `TogglePauseMenu()` returns early on the main menu and when `PreventPauseMenuToggle` is set. The postfix still runs, so the button is added once per menu (`addedTo`). |
| 2620–2630 | The menu is built anew on every open: child 0 is the blocker, child 1 the inner frame (0.13×0.3, MinSize 250×300). |
| 2634 | The first GUILayoutGroup is the button container (`AbsoluteSpacing` `IntScale(15)`). |
| 2639 | The bug button is a GUIButton and is `IgnoreLayoutGroups`. |
| 2652–2653 | Resume, then Settings (`PauseMenuSettings`). |
| 2733–2739 | `AutoScaleAndNormalize`, then the MinSize recompute. |
| 2742–2764 | `CreateButton` sets `PauseMenuOpen = false` without TogglePauseMenu. This is why the window checks `owner` on each new menu (`Forget`). |
| 2770–2786 | The verification prompt is a GUIMessageBox with `DrawOnTop`. The confirms use the same pattern. |
| 2788–2797 | The private overload flips `PauseMenuOpen` and removes the menu. |
| 919–934 | `HandlePersistingElements` adds `PauseMenu` (with our child frame) to the update list. |

**Other files:**

- **GUIMessageBox.cs:**
  - 93 `DrawOnTop`.
  - 508: a message box with DrawOnTop is skipped in the normal pass and drawn on top.
  - 673 `Close()`.
- **GUINumberInput.cs:**
  - 101–120: the Min/Max setters clamp but do not update the text.
  - 123–140: the `FloatValue` setter fires OnValueChanged and returns early when the value is equal.
  - 174–185: the `IntValue` setter → `UpdateText` → `TextChanged`.
  - 451–478: `TextChanged` fires OnValueChanged and parses floats invariant.
  - 409–437: the ± buttons use ValueStep. A Float steps down only when both bounds are set (416).
- **GUITextBox.cs:**
  - 387–399: `Deselect` fires OnDeselected.
  - 448–451: deselects on a click outside.
  - 158–165: `Enabled=false` deselects.
- **GUIDropDown.cs** 14–20: `OnSelectedHandler(GUIComponent, object)`.
- **GUIListBox.cs** 205: `BarScroll`. It skips hidden children, and only children with `CanBeFocused` are selectable (around 794).
- **GameClient.cs** 186: `IsServerOwner`.
- **lcs_NetworkingService.cs** (LuaCs 1.0.125 client):
  - 252 `SendToServer(IWriteMessage, DeliveryMethod = Reliable)`.
  - 286 `RequestId`.
  - 360 `Receive(string, NetMessageReceived)`.
  - 370 `Start(string)`.
  - 396 `netReceives[netId] = callback`: re-binding replaces the handler and does not add a second one.
  - 485 `Reset()`.
- **lcssrv_NetworkingService.cs** 282–330: server `SendToClient` / `Receive`, for K2.
- **ds_all.cs** ~120901: `CoroutineManager.Invoke(Action, float)`.

The Mono.Cecil member list of `LuaCsForBarotraumaPluginClient.dll` (workshop 2559634234) confirms:

- `LuaCsSetup.Instance.Networking` is an `INetworkingService`, with concrete type `NetworkingService`;
- the client delegate is `NetMessageReceived(IReadMessage)`.

## Switches

- `<RuntimeFixes settingsmenu="true">`: written by C0, AddKept, Kind Ops, Applies NextLaunch. **NextLaunch evidence:**
  - `grep -rn "Fixes.SettingsMenu"` finds one read, `App/Settings/SettingsMenu.cs:73`: `shown ??= Fixes.SettingsMenu.On;`.
  - The value is latched at the first pause-menu open of the session and never read again, so a change takes effect after a restart.
  - The postfix itself is patched at load by module 設定選單 (KeepWhenDisabled).
  - The switch is per machine. On an MP client it hides only that client's button. The server's own value reaches clients as `reason=disabled` (K2), and the window then shows 「伺服器關閉了設定選單」 and is read-only.
- K1 adds no new switch or attribute.

## Lines (client console, tag `[CWP 設定選單]`, LogArea.Safety via the C0 tag map)

| Line | Level | When |
|---|---|---|
| `[CWP 設定選單] 按鈕已加入暫停選單（第 N 顆，共 M 顆）` | Key (LightGreen) | once per session |
| `[CWP 設定選單] 找不到暫停選單的按鈕欄（原版改了？）` | Problem (Orange) | once per session; no button |
| `[CWP 設定選單] 失敗：<what>（<type>: <message>）<first stack line>` | Problem | once per kind per session (task 5) |
| `[CWP 設定選單] 伺服器沒有回應（可能沒裝 CWP 2.22.3 以上）` | Problem | once per session, after a 5 s wait with no complete state |
| `[CWP 設定選單] 失敗：伺服器送來的設定看不懂（格式不同？開頭「…」）` | Problem | once per session; the decoder refused a message |
| `[CWP 相容] 設定同步無法綁定：<why>` | Problem | once per session. Also a Bindings entry with key `settings.client`: "LuaCs Networking.Receive(string, NetMessageReceived) [settings client]", Reflection, owner 設定選單, detail `<why> → 停用：多人連線時設定視窗只能看不能改` |

The window's header shows the server's `SettingsVerdict.Line` after each write, with the `[CWP 設定]` tag stripped. The stale line maps to `cwpmenu.stale`. Refused keys are listed through `cwpmenu.rejected`.

## Self-check hook (for K2 / the integrator)

`SettingsMenu.Problems()` is `internal`, under `#if CLIENT`. It returns:

- null when the button went in and nothing failed this session;
- otherwise 「找不到暫停選單的按鈕欄」 or 「失敗：<kinds>」.

**Suggestion:** `DevTest.SettingsSmoke`, on a client build (`#if CLIENT`, SP host = authority), adds one check: "暫停選單按鈕: SettingsMenu.Problems() == null". It is 沒對象 until the pause menu has opened once.

## Decisions and deviations (spec defaults kept unless stated)

1. **Button place:**
   - The button goes right after the button whose text equals `TextManager.Get("PauseMenuSettings")`.
   - If that is not found, it goes at index 2 (§3.2).
   - One button per menu instance: vanilla's early returns re-run the postfix on the same menu.
2. **Per-row reset:**
   - The button uses vanilla's `GUIButtonRefresh` icon style (tooltip `cwpmenu.resetone`), not a "↺" text glyph.
   - Reason: not every game font has that glyph (CJK fonts may draw a box).
   - **Deviation:** a visual choice only.
3. **Search:**
   - Searches every tab and matches key, section, words, the shown label, and the label in each shipped language.
   - Shows at most 80 rows, plus 「還有 N 項」. **APPROX:** 80 is a UI cap, not a tuned number.
4. **Number editors:**
   - Step = (max − min) / 100, rounded to 1-2-5 (1 when unbounded). Decimals = what the step or the value needs, at most 4.
   - Typing fires one edit per keystroke, but only the last one stays pending.
   - Vanilla's float − button does nothing unless both bounds are set (GUINumberInput 416); + and typing still work.
   - **APPROX:** the step is a UI choice.
5. **Text and id boxes:**
   - Stage on every text change and on deselect.
   - Before Apply or a confirm, a focused box in the window is ended (`EndTyping`), so the typed text is in the write. Discard drops it.
6. **Multiplayer writes:**
   - Values go as op `apply`. Per-row resets (pending value null) go as a separate op `reset` with the keys, sent after the apply's result on the new revision.
   - 全部重設 is op `reset` with arg `*`. A preset is op `preset` with arg = the name.
   - Sent edits stay shown (green) until the server's state of the written revision arrives. They are then cleared, so the editors do not flash the old values.
   - If the state came first, they are cleared at once.
   - A refused write (stale, not owner) asks for the state again.
7. **Waits:**
   - 5 s for the first complete state, and 5 s for a write's result (`CoroutineManager.Invoke`; no Update override).
   - 重試 rebinds the receives (LuaCs replaces a handler of the same id) and asks again.
   - **APPROX:** 5 s per SPEC §3.5.
8. **get message:** header `1|<Schema.Version>|<Config.ModVersion>`, then an empty body string. A reader of two strings works, and a reader of one ignores the second.
9. **Short rows** (`full=0`):
   - Completed client-side from the local `Schema` entry of the same key (same schema hash).
   - The shipped value comes from: the last full row of that key → the local `SettingsService.State(false)` row → `SettingInfo.Default`.
   - This is idempotent if K2's decoder already fills them.
   - A key the local schema does not have is skipped.
   - The window never takes values from the local Schema in MP.
10. **Texts:**
    - CWP's own `Texts/Settings` packs in the game language first. When CWP's own file has the tag, `TextManager.Get(tag)` may override it, so another mod's translation wins.
    - English when the language is not shipped. Otherwise the zh-TW fallback written in code.
    - Labels: `cwp.setting.<key>` (`cwp.setting.root.<attr>` for root attributes) → `SettingRow.Words` → key.
    - Choices: `cwp.choice.<value>` → value. Tabs: `cwp.tab.<tab>`. Sections: `cwp.section.<section>` → the element name; root uses `cwpmenu.section.root`.
    - Tooltip: `<labelkey>.desc` → Words, then the key, range and shipped value.
11. **Overview:**
    - The root rows (`enabled`), then the 3 preset buttons with their one-line descriptions.
    - The count of values that differ from shipped.
    - The last write's line.
12. **Board tab note:** 「Profile、Job、Character、Default、Fallback、ManualOnly、Weapon：這一類要在 settings.xml 編輯」. This is the §1.2 element list. Should K4 or K2 move a list, the constant is `SettingsWindow.ElementsList`.
13. **A8 grep:**
    - `SettingsService.Apply(` is called in `App/Settings` only at `SettingsWindow.Footer.cs` (the SP path, inside `Apply()`).
    - `Reset(` and `ApplyPreset(` are also called there only in SP.
    - The MP path goes through `SettingsClient.SendSet`.

## Open questions for K2 / the integrator

1. **Header separators:** the get and set headers use `|` (§3.5). K1 writes the get header itself (`SettingsWire` has no `EncodeGet`) and calls `SettingsWire.EncodeSet` for sets. If K2 adds `EncodeGet`, K1's line `SettingsClient.RequestState` can switch to it.
2. **Op `reset` with explicit keys:** K1 sends `EncodeSet(rev, "reset", "", id, edits)` with `SettingEdit(key, null)` rows. Please make the decoder and server accept a reset with keys (and arg `*` for all).
3. **Page numbering:** K1 counts the received pages per revision (`pages.Count >= max(1, Pages)`), so a 0- or 1-based page index both work.
4. **full=1 on first contact:** K1 caches full rows to know shipped values. With full=0 from the start (same schema), shipped values come from the local State. That only works once K2 fills `State` rows (the C0 stub returns none); before that, it falls back to `SettingInfo.Default`.
5. **K4 tags:** `cwp.tab.<overview|board|damage|medical|combat|logistics|comms|compat|advanced>`, `cwp.section.<section lower>`, `cwp.setting.<key>` (+ `.desc`), `cwp.setting.root.<attr>` (+ `.desc`), `cwp.choice.<value>`. The window falls back gracefully when any is missing.

## Unverified until played (no test server by policy)

- The button's place and the frame height with 78 mods (Neurotrauma adds its own button through the same postfix; the order of the two postfixes decides who is after whom).
- How the window looks at different resolutions/UI scales (sizes are relative; rows are `IntScale(30)`).
- Dropdowns inside list rows opening above other rows.
- Confirm boxes drawing above the pause menu (same pattern as vanilla's verification prompt).
- LuaCs client networking by reflection on the user's LuaCs build (Bindings entry shows a failure).
- The whole MP path waits for K2's wire codecs, server side, owner rule and State rows. Before K2, MP shows 「伺服器沒有回應」 after 5 s and SP shows an empty list (C0's `State` stub).
