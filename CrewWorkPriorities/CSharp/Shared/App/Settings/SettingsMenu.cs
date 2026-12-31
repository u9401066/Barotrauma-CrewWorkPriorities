#if CLIENT
// 2.22.3 K1 (SPEC-2.22.3 §3.2, §5 K1): CWP's first client-side code. The whole file is client-only (lint R28), so the
// DedicatedServer build and a client without CWP never see it. Module "設定選單": the pause menu's postfix, kept when the
// master gate takes CWP's other patches off (KeepWhenDisabled), so the switch can be turned back on.
// Ref R22: GUI.cs TogglePauseMenu (the public overload has no arguments, a private one takes (GUIButton, object):
// Type.EmptyTypes; the menu is built anew on every open and the same method closes it; child 0 of PauseMenu is the
// background blocker, child 1 the inner frame whose first GUILayoutGroup holds the buttons; after its buttons vanilla
// normalises their text and makes the frame tall enough for the button column). Ref R24: RectTransform.cs
// RepositionChildInHierarchy, GUITextBlock.cs AutoScaleAndNormalize, GUIComponent.cs GetChild/GetChildIndex.
// Ref R32: Neurotrauma's ConfigurationMenu (a pause-menu button through a TogglePauseMenu postfix; idea only, no code copied;
// unlike it, the button goes right after vanilla's Settings and the frame is made tall enough again).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The "CWP 設定" button in the pause menu (2.22.3 §3.2), which opens the settings window; client only.</summary>
    internal static class SettingsMenu
    {
        /// <summary>The vanilla text tag of the pause menu's Settings button (ours goes right after it).</summary>
        private const string VanillaSettingsTag = "PauseMenuSettings";

        /// <summary>Where the button goes when vanilla's Settings button isn't found: after Resume and Settings (§3.2).</summary>
        private const int FallbackIndex = 2;

        /// <summary>
        /// &lt;RuntimeFixes settingsmenu&gt; as read the first time the pause menu opened in this session (null: not yet). The
        /// switch is per machine and takes effect after a restart (§6), so a change later in the session doesn't move the button.
        /// </summary>
        private static bool? shown;

        /// <summary>The pause menu the button was last added to (one button per menu).</summary>
        private static GUIFrame addedTo;

        /// <summary>The button of the menu open now.</summary>
        private static GUIButton button;

        /// <summary>The "按鈕已加入" line was printed this session.</summary>
        private static bool toldAdded;

        /// <summary>The "找不到暫停選單的按鈕欄" line was printed this session.</summary>
        private static bool toldMissing;

        /// <summary>The kinds of failure already printed this session ("[CWP 設定選單] 失敗：…" once per kind).</summary>
        private static readonly HashSet<string> failed = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>The button could not be placed the last time the menu opened (its layout changed): the self-check's problem.</summary>
        private static string missing;

        /// <summary>The pause menu and a non-modal request on the game screen. Keep access to the master switch.</summary>
        internal static Module Register() => new Module("設定選單")
        {
            KeepWhenDisabled = true,
            Release = CargoPrompt.Close,
            Patches = p =>
            {
                p.Patch(typeof(GUI), nameof(GUI.TogglePauseMenu), typeof(SettingsMenu), postfix: nameof(PauseMenuPostfix), args: Type.EmptyTypes);
                CargoPrompt.Available = false;
                int before = p.Applied;
                p.Patch(typeof(GameScreen), nameof(GameScreen.AddToGUIUpdateList), typeof(CargoPrompt), postfix: nameof(CargoPrompt.ScreenPostfix), args: Type.EmptyTypes);
                CargoPrompt.Available = p.Applied > before;
            },
        };

        /// <summary>
        /// After the pause menu opens or closes (V4: the same method does both): closed, the window is forgotten; open (a new
        /// menu every time), the button is added after vanilla's Settings. Never throws into vanilla.
        /// </summary>
        public static void PauseMenuPostfix()
        {
            try
            {
                var menu = GUI.PauseMenu;
                if (!GUI.PauseMenuOpen || menu == null)
                {
                    SettingsWindow.Closed();
                    return;
                }
                // A window left on an older menu (a vanilla button closed that one without this method) goes with it.
                SettingsWindow.Forget(menu);
                shown ??= Fixes.SettingsMenu.On;
                // The same menu again: vanilla returned early (PreventPauseMenuToggle, the main menu) and the menu stays open.
                if (shown != true || ReferenceEquals(menu, addedTo)) { return; }
                addedTo = menu;
                AddButton(menu);
            }
            catch (Exception e) { Fail("暫停選單按鈕", e); }
        }

        /// <summary>
        /// Puts the button into the menu's button column right after vanilla's Settings button, then normalises the buttons'
        /// text and makes the inner frame tall enough for the column (so another mod's button doesn't overflow it, R12).
        /// </summary>
        private static void AddButton(GUIFrame menu)
        {
            var inner = menu.GetChild(1);
            var column = inner?.GetChild<GUILayoutGroup>();
            if (column == null)
            {
                missing = "找不到暫停選單的按鈕欄";
                if (!toldMissing)
                {
                    toldMissing = true;
                    Log.Problem(LogArea.Safety, "[CWP 設定選單] 找不到暫停選單的按鈕欄（原版改了？）", Color.Orange);
                }
                return;
            }
            int index = InsertIndex(column);
            button = new GUIButton(new RectTransform(new Vector2(1.0f, 0.1f), column.RectTransform), SettingsWindow.Text("cwpmenu.button", "CWP 設定"))
            {
                OnClicked = (b, o) => SettingsWindow.Guard("開啟設定視窗", SettingsWindow.Open),
            };
            if (index < column.CountChildren - 1) { button.RectTransform.RepositionChildInHierarchy(index); }
            var buttons = column.Children.OfType<GUIButton>().ToList();
            GUITextBlock.AutoScaleAndNormalize(buttons.Select(b => b.TextBlock));
            FitColumn(inner, column);
            missing = null;
            if (!toldAdded)
            {
                toldAdded = true;
                Log.Detail(LogArea.Safety, $"[CWP 設定選單] 按鈕已加入暫停選單（第 {column.GetChildIndex(button) + 1} 顆，共 {buttons.Count} 顆）", Color.LightGreen);
            }
        }

        /// <summary>2.24.0: the player's language changed: the button's text too.</summary>
        internal static void Reword()
        {
            if (button != null) { button.Text = SettingsWindow.Text("cwpmenu.button", "CWP 設定"); }
        }

        /// <summary>The place right after vanilla's Settings button (found by its text); else after Resume and Settings.</summary>
        private static int InsertIndex(GUILayoutGroup column)
        {
            string settings = TextManager.Get(VanillaSettingsTag).Value;
            int i = 0;
            foreach (var child in column.Children)
            {
                if (child is GUIButton b && !string.IsNullOrEmpty(settings) && b.Text?.Value == settings) { return i + 1; }
                i++;
            }
            return Math.Min(FallbackIndex, column.CountChildren);
        }

        /// <summary>
        /// Makes the inner frame tall enough that the column's share of it holds every button and the spacing between them
        /// (the frame only grows; its width is left alone).
        /// </summary>
        private static void FitColumn(GUIComponent inner, GUILayoutGroup column)
        {
            float share = column.RectTransform.RelativeSize.Y;
            if (share <= 0f) { return; }
            int need = 0;
            foreach (var child in column.Children)
            {
                if (child.IgnoreLayoutGroups || !child.Visible) { continue; }
                need += Math.Max(child.Rect.Height, child.RectTransform.MinSize.Y) + column.AbsoluteSpacing;
            }
            int height = (int)Math.Ceiling(need / share);
            var min = inner.RectTransform.MinSize;
            if (height > min.Y) { inner.RectTransform.MinSize = new Point(min.X, height); }
        }

        /// <summary>
        /// A handler failed: one "[CWP 設定選單] 失敗：&lt;what&gt;" line per kind per session (§5 K1 task 5); the window
        /// carries on or closes, vanilla never sees the exception.
        /// </summary>
        internal static void Fail(string what, Exception e)
        {
            if (!failed.Add(what ?? "")) { return; }
            string where = e?.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? "";
            Log.Problem(LogArea.Safety, $"[CWP 設定選單] 失敗：{what}（{e?.GetType().Name}: {e?.Message}）{where}", Color.Orange);
        }

        /// <summary>
        /// For a self-check on the client (the authority's live check can call it under #if CLIENT): null when the button
        /// went in and nothing failed this session, else what went wrong.
        /// </summary>
        internal static string Problems()
        {
            if (missing != null) { return missing; }
            return failed.Count == 0 ? null : "失敗：" + string.Join("、", failed);
        }
    }
}
#endif
