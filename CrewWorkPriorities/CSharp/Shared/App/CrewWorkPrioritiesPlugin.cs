using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Semi-autonomous crew manager: per-job/per-character work priority lists, understaffing
    /// fallback, carried/worn loadouts, boarding weapon allocation and first-aid tweaks. Player orders always win.
    /// Starts everything: the features and their order are in <see cref="ModuleList"/>, the calls from lower to upper
    /// layers in <see cref="Wiring"/>, what items are good for comes from <see cref="ItemCatalog"/>.
    /// </summary>
    public class CrewWorkPrioritiesPlugin : IAssemblyPlugin
    {
        private Harmony harmony;

        /// <summary>
        /// 2.22.3 C0 (§3.7): the master gate took CWP's patches off for the round (enabled="false"); the next round with
        /// enabled="true" puts them back.
        /// </summary>
        private static bool unpatchedByGate;

        public void Initialize()
        {
            Wiring.Connect();
            harmony = new Harmony(Patcher.HarmonyId);
            Modules.PatchAll(harmony);

            LuaCsSetup.Instance.Hook.Add("cwp.reload", "cwp.reload", (object[] args) => Reload());
            LuaCsSetup.Instance.Hook.Add("cwp.status", "cwp.status", (object[] args) => Reports.Status());
            LuaCsSetup.Instance.Hook.Add("cwp.catalog", "cwp.catalog", (object[] args) => Reports.WriteCatalog());
            LuaCsSetup.Instance.Hook.Add("cwp.weapons", "cwp.weapons", (object[] args) => Reports.WeaponTable(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.trace", "cwp.trace", (object[] args) => Reports.ToggleTrace());
            LuaCsSetup.Instance.Hook.Add("cwp.storage", "cwp.storage", (object[] args) => Storage.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.ready", "cwp.ready", (object[] args) => Readiness.Report());
            LuaCsSetup.Instance.Hook.Add("cwp.compat", "cwp.compat", (object[] args) => CompatReport.Command());
            LuaCsSetup.Instance.Hook.Add("cwp.medical", "cwp.medical", (object[] args) => MedicalKnowledge.Command());
            LuaCsSetup.Instance.Hook.Add("cwp.perf", "cwp.perf", (object[] args) => Perf.Report());
            LuaCsSetup.Instance.Hook.Add("cwp.medreport", "cwp.medreport", (object[] args) => MedBrief.Command());
            LuaCsSetup.Instance.Hook.Add("cwp.meditems", "cwp.meditems", (object[] args) => Derivation.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.board", "cwp.board", (object[] args) => BoardConsole.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            // 2.22.0: the ship's capability matrix (DomainHost.Console.cs).
            LuaCsSetup.Instance.Hook.Add("cwp.matrix", "cwp.matrix", (object[] args) => DomainHost.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.carry", "cwp.carry", (object[] args) => CarryLedger.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            // 2.22.1 母港自主: cwp_home (HomeLoop.Command), and the players' chat for their requests (LuaCs's chatMessage event:
            // text, sender; PlayerRequests.Chat answers null to leave the line alone).
            LuaCsSetup.Instance.Hook.Add("cwp.home", "cwp.home", (object[] args) => HomeLoop.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            // 2.22.2 (C0): the consoles of K1's operations (stubs until K1 fills them).
            LuaCsSetup.Instance.Hook.Add("cwp.log", "cwp.log", (object[] args) => LogConsole.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.config", "cwp.config", (object[] args) => ConfigConsole.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.items", "cwp.items", (object[] args) => ItemLedger.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.med", "cwp.med", (object[] args) => MedStock.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            // 2.23.1: our own sub's routes, read and changed in play.
            LuaCsSetup.Instance.Hook.Add("cwp.route", "cwp.route", (object[] args) => RouteBook.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("chatMessage", "cwp.chat", (object[] args) =>
                args != null && args.Length > 1 && args[0] is string text && args[1] is Barotrauma.Networking.Client sender
                    ? PlayerLanguages.Chat(text, sender) ?? PlayerRequests.Chat(text, sender) : null);
            // 2.22.0: the Lua sentinel's question at round start (crewworkpriorities.lua): any answer means the C# part is
            // loaded; nil (no such hook) means it failed to compile. The cheapest answer there is, and it changes nothing.
            LuaCsSetup.Instance.Hook.Add("cwp.alive", "cwp.alive", (object[] args) => Bindings.Line());
            // Development harness: inert unless devtest.flag exists in the mod folder.
            DevTest.Init();
            LuaCsSetup.Instance.Hook.Add("roundStart", "cwp.roundStart", (object[] args) =>
            {
                // 2.22.3 C0 (§3.7): enabled="false" takes every patch off for the round (the settings menu's stays), first.
                RoundGate();
                // 2.22.3 C0 (§3.5): the settings sync's receives, again every round (idempotent; Compat.Settings, K2).
                Compat.BindSettings();
#if CLIENT
                LanguageClient.Again();
#endif
                Modules.ResetAll();
                // 2.22.7 (C0, SPEC-2.22.7 §3.5): the campaign's consumption file (host only, <StockFixes persist>; K1), after the
                // resets and before the round's first count.
                try { ConsumptionFile.Load(); }
                catch (System.Exception e) { ModLog.Error("消耗紀錄讀取", e); }
                // Lua mods have patched by now: which of them (and of the C# mods) touch CWP's methods.
                CompatReport.RoundStarted();
                // 2.21.1: the round's opening line (version, sub, crew, every switch).
                Outcomes.RoundStarted();
                // 2.22.4 (§3.6): the frame driver's hook again (idempotent by identifier).
                AddThink();
                return null;
            });
            // 2.21.1: the round's closing report ([CWP 回合], [CWP RESULT]).
            LuaCsSetup.Instance.Hook.Add("roundEnd", "cwp.roundEnd", (object[] args) =>
            {
                // 2.22.7 cold-3 (<HomeFixes endtags>): a round ending docked writes the origin tags before the save and before
                // the end's live check reads them.
                try { HomeScope.RoundEnding(); }
                catch (System.Exception e) { ModLog.Error("回合結束記原處", e); }
                Outcomes.RoundEnded();
                // 2.23.1: the sites' waypoints as the level made them, after the report has read the counts.
                try { RouteMend.RoundEnding(); }
                catch (System.Exception e) { ModLog.Error("路網還原", e); }
                try { RouteBook.RoundEnding(); }
                catch (System.Exception e) { ModLog.Error("路線記憶", e); }
                // 2.22.7 recheck 2 (r2a-4): the round's length for the executor's placing baseline, taken at the end.
                Executor.Trips.RoundEnded();
                // 2.22.7 (C0, SPEC-2.22.7 §3.5): the trip's line and the rates, after the round's report (host only; K1).
                try { TripLedger.Close(); }
                catch (System.Exception e) { ModLog.Error("航程帳", e); }
                try { ConsumptionFile.Save(); }
                catch (System.Exception e) { ModLog.Error("消耗紀錄寫入", e); }
                // 2.22.2 review (runtime-4): the round's report lines reach the log file now, not at the next round's first bot.
                LogFile.Flush();
                return null;
            });
            AddThink();
        }

        /// <summary>
        /// The per-frame hook (2.22.2 review foundation-13): every frame, also in the lobby (no bot ticks there), a manager who
        /// connects is told about missing mods before he starts a round, and the log file is written; both return at once
        /// between their polls. 2.22.4 (§3.6): then the frame driver, inside the frame mark. Added at load and again at every
        /// round start (idempotent by identifier: a LuaCs reset clears the hooks).
        /// </summary>
        private static void AddThink()
        {
            // Ref R36: LuaCs 1.0.125 EventService.Add stores by identifier (re-adding replaces), EventService.Reset clears.
            LuaCsSetup.Instance.Hook.Add("think", "cwp.think", (object[] args) =>
            {
                try
                {
#if CLIENT
                    // 2.24.0: a client that joined a server tells it which language its player reads.
                    LanguageClient.Tick();
#endif
                    GameNames.Look();
                    if (!Config.IsAuthority) { return null; }
                    ModList.Tick();
                    LogFile.Tick();
                    Perf.FrameMark.Open();
                    try { FrameDriver.Frame(); }
                    finally { Perf.FrameMark.Close(); }
                }
                catch (System.Exception e) { ModLog.Error("think", e); }
                return null;
            });
        }

        public void OnLoadCompleted()
        {
            // Orders/jobs/items from other mods are only guaranteed to exist once loading is done.
            // 2.22.2: the load lines are key lines (a bare "[CWP] …" line is Detail since the review fix of LogAreas.IsKeyTag).
            Config.Report(Config.Load());
            // 2.25.0 S1: what the player changed in the main menu goes into settings.xml; CWP's page in the game's Settings menu.
            MainMenuStore.Start();
#if CLIENT
            ModSettingsTab.Start();
#endif
            Log.Key(LogArea.Other, $"[CWP] 物品目錄：掃描 {ItemCatalog.Count} 個物品（含模組），依功能分類；cwp_catalog 可輸出檢查", Color.LightGreen);
            Log.Key(LogArea.Other, "[CWP] 相容性報告會在第一回合開始時列出（Lua 模組那時才裝好補丁）；cwp_compat 隨時可看", Color.LightGreen);
            // 2.22.0: every tie to code CWP doesn't compile against (patch targets, reflection), green when all held, then one
            // red line per failure saying what is switched off (Bindings). Neurotrauma's contract is added once a round.
            Compat.Bind();
            // 2.22.3 C0 (§3.5): the settings sync's receives on the server (Compat.Settings, K2).
            Compat.BindSettings();
            Log.Line(Bindings.Line(), Bindings.Failed == 0 ? Color.LightGreen : Color.Red);
            Bindings.SayFailures();
        }

        public void PreInitPatching() { }

        /// <summary>
        /// 2.22.3 C0 (§3.7): the master gate, first at every round start on the authority. The settings are looked at now
        /// (the heartbeat that polls them may be off); enabled="false" while patched: every CWP patch off, this assembly's
        /// objectives off the bots, then only the modules that keep their patches when disabled (the settings menu, the content
        /// fixes) patched again; enabled="true" after the gate took them off: every other module patched again. Lua hooks
        /// (consoles, round start) stay either way. Not covered (said in the preset's confirm): the content fixes (kept) and
        /// the Integrations bindings (idle).
        /// </summary>
        private void RoundGate()
        {
            try
            {
                if (!Config.IsAuthority || harmony == null) { return; }
                Config.PollForChanges(force: true);
                // 2.22.3 review (settings-5): the file's value decides; Config.Enabled is held false while gated, so the
                // Lua-hook entry points (requests, consoles) take no work that the unpatched heartbeat would never run.
                if (!Config.EnabledInFile && !unpatchedByGate)
                {
                    Config.HeldOff = true;
                    Config.Enabled = false;
                    harmony.UnpatchSelf();
                    RemoveOurObjectives();
                    unpatchedByGate = true;
                    Modules.Gated = true;
                    Modules.PatchAll(harmony, m => m.KeepWhenDisabled);
                    Log.Key(LogArea.Safety, "[CWP 設定] CWP 已停用：本回合不掛 CWP 的行為修補（保留設定選單和相容修正）", Color.Orange);
                }
                else if (Config.EnabledInFile && unpatchedByGate)
                {
                    Config.HeldOff = false;
                    Config.Enabled = true;
                    int n = Modules.PatchAll(harmony, m => !m.KeepWhenDisabled);
                    unpatchedByGate = false;
                    Modules.Gated = false;
                    Log.Key(LogArea.Safety, $"[CWP 設定] CWP 已啟用：修補已重新掛上（{n} 個）", Color.LightGreen);
                    Bindings.SayFailures();
                }
            }
            catch (System.Exception e) { ModLog.Error("CrewWorkPrioritiesPlugin.RoundGate", e); }
        }

        /// <summary>
        /// cwp_reload: the settings loaded again; a load that put them in place is a new settings revision, as the poll's
        /// (2.22.3 recheck r4b-5: open windows are sent the new values, a write made against the old ones is stale).
        /// </summary>
        private static string Reload()
        {
            string line = Config.Load();
            if (Config.LastLoadOk) { SettingsService.NoteExternalReload(); }
            return line;
        }

        /// <summary>
        /// Takes this assembly's objectives off every bot (they would keep running code that is unpatched or unloaded), and
        /// the orders it built (the escort; the player issues them again). Dispose and the master gate (2.22.3 C0, §3.7).
        /// </summary>
        private static void RemoveOurObjectives()
        {
            var assembly = typeof(CrewWorkPrioritiesPlugin).Assembly;
            foreach (var c in Character.CharacterList)
            {
                if (c.AIController is HumanAIController ai)
                {
                    ai.ObjectiveManager.Objectives.RemoveAll(o => o.GetType().Assembly == assembly);
                    // Orders built by this assembly (the escort) too; the player re-issues them after the reload.
                    ai.ObjectiveManager.CurrentOrders.RemoveAll(o => o?.Objective != null && o.Objective.GetType().Assembly == assembly);
                    c.CurrentOrders?.RemoveAll(o => o?.Identifier == Escort.OrderId);
                }
            }
        }

        public void Dispose()
        {
#if CLIENT
            // 2.25.0 S1: vanilla's Settings menu keeps no page (and no reference) of an unloaded CWP.
            ModSettingsTab.Stop();
#endif
            harmony?.UnpatchSelf();
            harmony = null;
            // This assembly's own objectives would keep running old code after a reload.
            RemoveOurObjectives();
            Modules.ResetAll();
            // 2.22.2 review (runtime-4): the last lines (a reload's, a shutdown's) are written before the assembly goes.
            try { LogFile.Flush(); }
            catch (System.Exception) { /* disposing: nothing more to do */ }
        }
    }
}
