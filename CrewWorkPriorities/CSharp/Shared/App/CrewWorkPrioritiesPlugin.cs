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
    public partial class CrewWorkPrioritiesPlugin : IAssemblyPlugin
    {
        /// <summary>2.26.0 (H3): the compiling ahead of the round, from its start to its end or the unload (null: not started).</summary>
        private WarmUp warmUp;
        /// <summary>2.26.0 (H3): CWP is loaded, and the first frame after that hasn't come yet (<see cref="StartWarmUp"/>).</summary>
        private bool firstFrame;

        public void Initialize()
        {
            Wiring.Connect();
            RoundGate.Install(new Harmony(Patcher.HarmonyId));

            LuaCsSetup.Instance.Hook.Add("cwp.reload", "cwp.reload", (object[] args) => Reload());
            LuaCsSetup.Instance.Hook.Add("cwp.status", "cwp.status", (object[] args) => Reports.Status());
            LuaCsSetup.Instance.Hook.Add("cwp.catalog", "cwp.catalog", (object[] args) => Reports.WriteCatalog());
            LuaCsSetup.Instance.Hook.Add("cwp.weapons", "cwp.weapons", (object[] args) => Reports.WeaponTable(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.trace", "cwp.trace", (object[] args) => Reports.ToggleTrace());
            LuaCsSetup.Instance.Hook.Add("cwp.storage", "cwp.storage", (object[] args) => Storage.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.ready", "cwp.ready", (object[] args) => Readiness.Report());
            LuaCsSetup.Instance.Hook.Add("cwp.compat", "cwp.compat", (object[] args) => CompatReport.Command());
            LuaCsSetup.Instance.Hook.Add("cwp.mods", "cwp.mods", (object[] args) => Integrations.Report());
            LuaCsSetup.Instance.Hook.Add("cwp.medical", "cwp.medical", (object[] args) => MedicalKnowledge.Command());
            LuaCsSetup.Instance.Hook.Add("cwp.perf", "cwp.perf", (object[] args) => Perf.Report());
            LuaCsSetup.Instance.Hook.Add("cwp.medreport", "cwp.medreport", (object[] args) => MedBrief.Command());
            LuaCsSetup.Instance.Hook.Add("cwp.meditems", "cwp.meditems", (object[] args) => Derivation.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.board", "cwp.board", (object[] args) => BoardConsole.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.carry", "cwp.carry", (object[] args) => CarryLedger.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            // 2.22.1 母港自主: cwp_home (HomeLoop.Command), and below the players' chat for their requests.
            LuaCsSetup.Instance.Hook.Add("cwp.home", "cwp.home", (object[] args) => HomeLoop.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null, Sender(args)));
            // 2.22.2 (C0): the consoles of K1's operations (stubs until K1 fills them).
            LuaCsSetup.Instance.Hook.Add("cwp.log", "cwp.log", (object[] args) => LogConsole.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.config", "cwp.config", (object[] args) => ConfigConsole.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.items", "cwp.items", (object[] args) => ItemLedger.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            LuaCsSetup.Instance.Hook.Add("cwp.med", "cwp.med", (object[] args) => MedStock.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null));
            // 2.23.1: our own sub's routes, read and changed in play.
            LuaCsSetup.Instance.Hook.Add("cwp.route", "cwp.route", (object[] args) => RouteBook.Command(args != null && args.Length > 0 ? args[0]?.ToString() : null, Sender(args)));
            LuaCsSetup.Instance.Hook.Add("chatMessage", "cwp.chat", (object[] args) => ChatLine.Read(args));
            // 2.22.0: the Lua sentinel's question at round start (crewworkpriorities.lua): any answer means the C# part is
            // loaded; nil (no such hook) means it failed to compile. The cheapest answer there is, and it changes nothing.
            LuaCsSetup.Instance.Hook.Add("cwp.alive", "cwp.alive", (object[] args) => Bindings.Line());
            StartHarness();
            LuaCsSetup.Instance.Hook.Add("roundStart", "cwp.roundStart", (object[] args) =>
            {
                // 2.22.3 C0 (§3.5): the settings sync's receives, again every round (idempotent; Compat.Settings, K2).
                Compat.BindSettings();
#if CLIENT
                LanguageClient.Again();
#endif
                Modules.NewRound();
                if (PlayMode.LeftAlone) { return null; }
                // 2.22.7 (C0, SPEC-2.22.7 §3.5): the campaign's consumption file (host only, <StockFixes persist>; K1), after the
                // crew got its new state and before the round's first count.
                try { ConsumptionFile.Load(); }
                catch (System.Exception e) { ModLog.Error("消耗紀錄讀取", e); }
                // Lua mods have patched by now: which of them (and of the C# mods) touch CWP's methods.
                if (CompatReport.RoundStarted()) { LoadLines.Round(); }
                Integrations.RoundStarted();
                // 2.21.1: the round's opening line (version, sub, crew, every switch).
                Outcomes.RoundStarted();
                // 2.22.4 (§3.6): the frame driver's hook again (idempotent by identifier).
                AddThink();
                return null;
            });
            // 2.21.1: the round's closing report ([CWP 回合], [CWP RESULT]).
            LuaCsSetup.Instance.Hook.Add("roundEnd", "cwp.roundEnd", (object[] args) =>
            {
                RoundClose.Run();
                return null;
            });
            AddThink();
        }

        /// <summary>The test harness's start (2.27.0: in tools/devtest, not in the mod; without it the compiler drops the call).</summary>
        static partial void StartHarness();

        /// <summary>The player whose cwp_ command this is (the Lua bridge passes him second); null: typed where CWP runs.</summary>
        private static Barotrauma.Networking.Client Sender(object[] args) => args != null && args.Length > 1 ? args[1] as Barotrauma.Networking.Client : null;

        /// <summary>
        /// The per-frame hook (2.22.2 review foundation-13): every frame, also in the lobby (no bot ticks there), a manager who
        /// connects is told about missing mods before he starts a round, and the log file is written; both return at once
        /// between their polls. 2.22.4 (§3.6): then the frame driver, inside the frame mark. Added at load and again at every
        /// round start (idempotent by identifier: a LuaCs reset clears the hooks).
        /// </summary>
        private void AddThink()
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
                    if (firstFrame)
                    {
                        firstFrame = false;
                        StartWarmUp();
                    }
                    GameNames.Look();
                    // 2.27.0: before the test: a client's file too is written while he plays, not at the round's end.
                    LogFile.Tick();
                    ConsoleLog.Tick();
#if CLIENT
                    QuietConsole.Tick();
#endif
                    if (!Config.IsAuthority) { return null; }
                    SayWarmUp();
                    ModList.Tick();
                    // 2.25.1: LuaCs calls this in a pause too (single player); the crew's clock stands still then (GameClock).
                    if (CoroutineManager.Paused) { return null; }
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
            // 2.27.0: the console gets one line for the whole load (LoadLines, at the end) and what went wrong; the rest is in the log file.
            Config.Report(Config.Load());
            // 2.25.1: loaded into a round that already runs (a tutorial, a reload): its start, which decides, is past.
            if (GameMain.GameSession?.IsRunning == true)
            {
                WorldState.JoinedRound();
                RoundGate.Check();
            }
            // 2.25.0 S1: what the player changed in the main menu goes into settings.xml; CWP's page in the game's Settings menu.
            MainMenuStore.Start();
#if CLIENT
            ModSettingsTab.Start();
#endif
            Log.Detail(LogArea.Other, $"[CWP] 物品目錄：掃描 {ItemCatalog.Count} 個物品（含模組），依功能分類；cwp_catalog 可輸出檢查", Color.LightGreen);
            // 2.22.0: every tie to code CWP doesn't compile against (patch targets, reflection), green when all held, then one
            // red line per failure saying what is switched off (Bindings). Neurotrauma's contract is added once a round.
            Compat.Bind();
            // 2.22.3 C0 (§3.5): the settings sync's receives on the server (Compat.Settings, K2).
            Compat.BindSettings();
            if (Bindings.Failed == 0) { Log.Detail(LogArea.Safety, Bindings.Line(), Color.LightGreen); }
            else { Log.Problem(LogArea.Safety, Bindings.Line()); }
            Bindings.SayFailures();
            LoadLines.Loaded();
            // 2.27.0 (<RuntimeFixes quietf3>): after the settings, before LuaCs runs the Lua mods and their prints.
            if (Fixes.QuietF3.On) { ConsoleLog.Start(); }
#if CLIENT
            QuietConsole.Start();
#endif
            firstFrame = true;
        }

        /// <summary>
        /// 2.26.0 (H3): starts compiling CWP in the background, in the first frame after the load, not in the load: LuaCs runs the Lua
        /// mods' scripts after every C# mod's OnLoadCompleted, in the same call (ExecuteLoadedPackages), and those scripts patch the game.
        /// .NET puts a small game method into the code of the CWP method that calls it, unless the small one is patched already (Harmony
        /// marks it), and it compiles a mod's method once: compiled before the patch, CWP would run the unpatched one for good
        /// (Fabricator.MissingRequiredRecipe, which a medkit mod changes). A patch made later still is named by <see cref="CompatReport"/>.
        /// Only where CWP decides: the server always, a game only for a single-player session (LuaCs loads mods when one is entered; a
        /// hosting player's own game is a client and would compile what it never runs). It never throws into the game.
        /// </summary>
        private void StartWarmUp()
        {
            if (!Fixes.Precompile.On || !Config.Enabled) { return; }
#if CLIENT
            if (GameMain.NetworkMember != null || GameMain.GameSession == null || PlayMode.LeftAlone) { return; }
#endif
            try
            {
                var work = new WarmUp(last: typeof(DevTest));
                CompatReport.NoteCompiling();
                work.Start();
                warmUp = work;
                Perf.Compiled = () => work.Progress;
            }
            catch (System.Exception e) { ModLog.Error("預先編譯", e); }
        }

        /// <summary>Says once that the compiling is done.</summary>
        private void SayWarmUp()
        {
            if (warmUp == null || !warmUp.Finished(out int count, out int missed, out double seconds)) { return; }
            string left = missed > 0 ? $"（{missed} 個沒成功，第一次用到時再編譯）" : "";
            Log.Detail(LogArea.Other, $"[CWP] 預先編譯：{count} 個方法，{seconds:0.0} 秒{left}", Color.LightGreen);
        }

        public void PreInitPatching() { }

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

        public void Dispose()
        {
            // 2.26.0 (H3): first, the assembly can't be unloaded while a thread is in it.
            firstFrame = false;
            warmUp?.Stop();
#if CLIENT
            // 2.25.0 S1: vanilla's Settings menu keeps no page (and no reference) of an unloaded CWP.
            ModSettingsTab.Stop();
            QuietConsole.Stop();
#endif
            RoundGate.Remove();
            Modules.LetGo();
            // 2.22.2 review (runtime-4): the last lines (a reload's, a shutdown's) are written before the assembly goes.
            try { LogFile.Flush(); }
            catch (System.Exception) { /* disposing: nothing more to do */ }
            // 2.27.0: lets go of the game's hook, or this assembly would stay in memory.
            try { ConsoleLog.Stop(); }
            catch (System.Exception) { /* the same */ }
        }
    }
}
