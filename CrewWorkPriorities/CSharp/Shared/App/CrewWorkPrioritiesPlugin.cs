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

        public void Initialize()
        {
            Wiring.Connect();
            harmony = new Harmony(Patcher.HarmonyId);
            Modules.PatchAll(harmony);

            LuaCsSetup.Instance.Hook.Add("cwp.reload", "cwp.reload", (object[] args) => Config.Load());
            LuaCsSetup.Instance.Hook.Add("cwp.status", "cwp.status", (object[] args) => Reports.Status());
            LuaCsSetup.Instance.Hook.Add("cwp.catalog", "cwp.catalog", (object[] args) => Reports.WriteCatalog());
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
            LuaCsSetup.Instance.Hook.Add("chatMessage", "cwp.chat", (object[] args) =>
                args != null && args.Length > 1 && args[0] is string text && args[1] is Barotrauma.Networking.Client sender ? PlayerRequests.Chat(text, sender) : null);
            // 2.22.0: the Lua sentinel's question at round start (crewworkpriorities.lua): any answer means the C# part is
            // loaded; nil (no such hook) means it failed to compile. The cheapest answer there is, and it changes nothing.
            LuaCsSetup.Instance.Hook.Add("cwp.alive", "cwp.alive", (object[] args) => Bindings.Line());
            // Development harness: inert unless devtest.flag exists in the mod folder.
            DevTest.Init();
            LuaCsSetup.Instance.Hook.Add("roundStart", "cwp.roundStart", (object[] args) =>
            {
                Modules.ResetAll();
                // Lua mods have patched by now: which of them (and of the C# mods) touch CWP's methods.
                CompatReport.RoundStarted();
                // 2.21.1: the round's opening line (version, sub, crew, every switch).
                Outcomes.RoundStarted();
                return null;
            });
            // 2.21.1: the round's closing report ([CWP 回合], [CWP RESULT]).
            LuaCsSetup.Instance.Hook.Add("roundEnd", "cwp.roundEnd", (object[] args) =>
            {
                Outcomes.RoundEnded();
                // 2.22.2 review (runtime-4): the round's report lines reach the log file now, not at the next round's first bot.
                LogFile.Flush();
                return null;
            });
            // 2.22.2 review (foundation-13): every frame, also in the lobby (no bot ticks there): a manager who connects is told
            // about missing mods before he starts a round, and the log file is written. Both return at once between their polls.
            LuaCsSetup.Instance.Hook.Add("think", "cwp.think", (object[] args) =>
            {
                try
                {
                    if (!Config.IsAuthority) { return null; }
                    ModList.Tick();
                    LogFile.Tick();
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
            Log.Key(LogArea.Other, $"[CWP] 物品目錄：掃描 {ItemCatalog.Count} 個物品（含模組），依功能分類；cwp_catalog 可輸出檢查", Color.LightGreen);
            Log.Key(LogArea.Other, "[CWP] 相容性報告會在第一回合開始時列出（Lua 模組那時才裝好補丁）；cwp_compat 隨時可看", Color.LightGreen);
            // 2.22.0: every tie to code CWP doesn't compile against (patch targets, reflection), green when all held, then one
            // red line per failure saying what is switched off (Bindings). Neurotrauma's contract is added once a round.
            Compat.Bind();
            Log.Line(Bindings.Line(), Bindings.Failed == 0 ? Color.LightGreen : Color.Red);
            Bindings.SayFailures();
        }

        public void PreInitPatching() { }

        public void Dispose()
        {
            harmony?.UnpatchSelf();
            harmony = null;
            // This assembly's own objectives would keep running old code after a reload.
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
            Modules.ResetAll();
            // 2.22.2 review (runtime-4): the last lines (a reload's, a shutdown's) are written before the assembly goes.
            try { LogFile.Flush(); }
            catch (System.Exception) { /* disposing: nothing more to do */ }
        }
    }
}
