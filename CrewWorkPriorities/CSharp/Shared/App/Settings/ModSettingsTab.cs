#if CLIENT
// 2.25.0 S1: CWP in the game's own Settings menu, tab Mod Settings: vanilla lists every enabled package that has a
// SettingsService in PluginData.SettingsServices and hands the page to its OverrideUI; CWP adds one that puts the settings
// window there (SettingsWindow.Tab.cs). Only while CWP runs: LuaCs runs mod code in a lobby, a round or an editor, not in the
// main menu (what the main menu shows is Config/MainMenu.xml, MainMenuStore). The service goes when LuaCs unloads CWP
// (Dispose → Stop). Every entry from vanilla is caught, so a failure leaves an empty page and one line in the log. Whole file
// client only (lint R28).
// Ref R260: vanilla SettingsMenu.cs (RecreateModSettingsTab, ShowModSettings, ApplyInstalledModChanges, HasUnsavedChanges,
// Close), Plugins/SettingsService.cs, Plugins/ISetting.cs, PluginData.cs. Ref R261: LuaCs 1.0.125 client SettingsMenuSystem
// (a service per package made for LuaCs's own assembly, whose metadata LuaCs answers for).
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The settings window as a page of the vanilla Settings menu's Mod Settings tab (2.25.0 S1); client only.</summary>
    internal static class ModSettingsTab
    {
        /// <summary>CWP's entry in the vanilla list of mod settings (null: not added).</summary>
        private static Barotrauma.Plugins.SettingsService service;

        /// <summary>The module: vanilla's file for this entry's settings is never written (CWP keeps its own file).</summary>
        internal static Module Register() => new Module("模組設定分頁")
        {
            KeepWhenDisabled = true,
            Patches = p => p.Patch(typeof(Barotrauma.Plugins.SettingsService), nameof(Barotrauma.Plugins.SettingsService.Save), typeof(ModSettingsTab), prefix: nameof(SavePrefix)),
        };

        /// <summary>Adds CWP to the tab's list, after the settings were read (&lt;RuntimeFixes modsettings&gt;, read once per load).</summary>
        internal static void Start() => SettingsWindow.Guard("加入模組設定分頁", () =>
        {
            var package = Config.Package;
            if (service != null || package == null || !Fixes.ModSettings.On) { return; }
            // The assembly is LuaCs's: vanilla asks for the plugin's metadata, which a script mod doesn't have (an error line).
            var assembly = typeof(LuaCsSetup).Assembly;
            service = new Barotrauma.Plugins.SettingsService(new PluginData(assembly, package), assembly) { OverrideUI = Show };
            service.RegisterSetting(new MenuButtons());
            // First in the list: should LuaCs list a page of its own for CWP, vanilla takes the first of a package.
            PluginData.SettingsServices.Remove(service);
            PluginData.SettingsServices.Insert(0, service);
        });

        /// <summary>LuaCs unloads CWP: the window closes and nothing of this assembly stays in vanilla's list.</summary>
        internal static void Stop() => SettingsWindow.Guard("離開模組設定分頁", () =>
        {
            var gone = service;
            service = null;
            if (gone != null)
            {
                gone.OverrideUI = null;
                gone.Dispose();
            }
            SettingsWindow.Closed();
        });

        /// <summary>
        /// Vanilla shows CWP's page (it does so for the first package as soon as the Settings menu opens): the window is built on
        /// the page's first update, that is when the player really looks at it.
        /// </summary>
        private static void Show(GUIFrame list) => SettingsWindow.Guard("顯示模組設定分頁", () =>
        {
            // A little less than the page, so its list never scrolls.
            var page = new GUIFrame(new RectTransform(new Vector2(1f, 0.99f), list.RectTransform), style: null) { CanBeFocused = false };
            new GUICustomComponent(new RectTransform(Vector2.One, page.RectTransform), onUpdate: (time, first) =>
            {
                first.RectTransform.Parent = null;
                SettingsWindow.Guard("建立模組設定分頁", () => SettingsWindow.OpenIn(page));
            }) { CanBeFocused = false };
        });

        /// <summary>CWP's entry has nothing for vanilla to save.</summary>
        public static bool SavePrefix(Barotrauma.Plugins.SettingsService __instance) => service == null || !ReferenceEquals(__instance, service);

        /// <summary>The one setting vanilla knows of: it connects the Settings menu's Apply, Reset and Close to the window.</summary>
        private sealed class MenuButtons : ISetting
        {
            /// <summary>Its id.</summary>
            public Identifier Identifier { get; } = "cwp.window".ToIdentifier();

            /// <summary>Never synced by vanilla (the window writes through CWP's own sync).</summary>
            public SettingSyncMode SyncMode => SettingSyncMode.NoSync;

            /// <summary>Whether the reset button may act.</summary>
            public SettingIsAllowedToSetDelegate IsAllowedToSet { get; } = (ISetting setting, Client client) => SettingsWindow.TabMayEdit;

            /// <summary>Edits wait for Apply.</summary>
            public bool HasPendingChanges => SettingsWindow.TabHasEdits;

            /// <summary>Nothing to send (vanilla sets it after a reset).</summary>
            public bool IsDirty { get => false; set { } }

            /// <summary>The page is OverrideUI's.</summary>
            public bool ShowInUI { get; set; }

            /// <summary>The tab's reset button.</summary>
            public void ResetToDefault() => SettingsWindow.Guard("全部重設", SettingsWindow.TabReset);

            /// <summary>The menu's Apply button.</summary>
            public void Apply() => SettingsWindow.Guard("套用", SettingsWindow.TabApply);

            /// <summary>The menu closed.</summary>
            public void Revert() => SettingsWindow.Guard("關閉模組設定分頁", SettingsWindow.TabClosed);

            /// <summary>Nothing to save.</summary>
            public bool ShouldSave() => false;

            /// <summary>Nothing to load.</summary>
            public void Load(XElement element) { }

            /// <summary>Nothing to save.</summary>
            public void Save(XElement element) { }

            /// <summary>Nothing to send.</summary>
            public void WriteMessage(IWriteMessage writeMessage) { }

            /// <summary>Nothing to read.</summary>
            public void ReadMessage(IReadMessage readMessage) { }

            /// <summary>The page is OverrideUI's.</summary>
            public void AddUI(GUIFrame content) { }
        }
    }
}
#endif
