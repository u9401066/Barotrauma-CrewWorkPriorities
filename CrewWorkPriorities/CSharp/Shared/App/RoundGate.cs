using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The master gate (2.22.3 §3.7): whether CWP's patches are on for the round, decided before the round is made (prefix of
    /// GameSession.StartRound), and when CWP is loaded into a round that already runs (LuaCs starts mods after a tutorial's or
    /// the quick start's round has begun). Off when the settings say enabled="false" (where the bots are simulated) and, since
    /// 2.25.1, in a mode CWP leaves alone (<see cref="PlayMode.LeftAlone"/>; on every computer, no setting). Off means every CWP
    /// patch off, this assembly's objectives off the bots, then only the modules patched again that keep their patches (this
    /// gate, the settings menu, the content fixes, which ask the mode themselves). The LuaCs hooks stay; Config.Enabled is
    /// false, so they do nothing.
    /// </summary>
    internal static class RoundGate
    {
        private static Harmony harmony;
        /// <summary>The gate took the patches off; the next round that may have them puts them back.</summary>
        private static bool off;
        /// <summary>The line for a mode left alone was said (once until CWP is back).</summary>
        private static bool modeSaid;
        /// <summary>CWP's orders taken out of the command menu while the mode is left alone.</summary>
        private static readonly List<OrderPrefab> hidden = new List<OrderPrefab>();

        internal static Module Register() => new Module("回合閘門")
        {
            KeepWhenDisabled = true,
            Patches = p => p.Patch(typeof(GameSession), nameof(GameSession.StartRound), typeof(RoundGate), prefix: nameof(StartRoundPrefix),
                args: new[] { typeof(LevelData), typeof(bool) }),
        };

        /// <summary>At load: every module's patches.</summary>
        internal static void Install(Harmony h)
        {
            harmony = h;
            Modules.PatchAll(h);
        }

        /// <summary>Before anything of the round exists: what is placed, worn and known in it is made with CWP's patches or without.</summary>
        public static void StartRoundPrefix()
        {
            CampaignSave.Forget();
            Check();
        }

        /// <summary>
        /// Puts the patches on or takes them off for the round. The settings are looked at now (the heartbeat that polls them may be
        /// off). 2.22.3 review (settings-5): the file's value decides; Config.Enabled is held false while gated.
        /// </summary>
        internal static void Check()
        {
            if (harmony == null) { return; }
            try
            {
                bool alone = PlayMode.LeftAlone;
                HideOrders(alone);
                // 2.27.0: other mods' definitions, before the round's items are made from them (once per load).
                ContentFixes.AtSource(!alone);
                if (Config.IsAuthority) { Config.PollForChanges(force: true); }
                bool want = !alone && (!Config.IsAuthority || Config.EnabledInFile);
                if (!want && !off)
                {
                    off = Modules.Gated = Config.HeldOff = true;
                    Config.Enabled = false;
                    harmony.UnpatchSelf();
                    RemoveOurObjectives();
                    Modules.PatchAll(harmony, m => m.KeepWhenDisabled);
                    if (!alone) { Log.Key(LogArea.Safety, "[CWP 設定] CWP 已停用：本回合不掛 CWP 的行為修補（保留設定選單和相容修正）", Color.Orange); }
                }
                else if (want && off)
                {
                    off = Modules.Gated = Config.HeldOff = modeSaid = false;
                    Config.Enabled = Config.EnabledInFile;
                    int n = Modules.PatchAll(harmony, m => !m.KeepWhenDisabled);
                    Log.Key(LogArea.Safety, $"[CWP 設定] CWP 已啟用：修補已重新掛上（{n} 個）", Color.LightGreen);
                    Bindings.SayFailures();
                }
                if (alone && !modeSaid)
                {
                    modeSaid = true;
                    Log.Key(LogArea.Safety, $"[CWP 設定] {(PlayMode.IsPvP ? "PvP" : "教學")}：CWP 不插手，這一回合完全照原版；換回其他模式自動恢復", Color.Orange);
                }
            }
            catch (System.Exception e) { ModLog.Error("RoundGate.Check", e); }
        }

        /// <summary>
        /// CWP's own orders (Orders.xml) are content, which no patch carries: out of the command menu while the mode is left alone,
        /// where nobody would follow them, and back after. Vanilla leaves out a hidden order (CrewManager.IsOrderAvailable).
        /// </summary>
        private static void HideOrders(bool hide)
        {
            if (hide == hidden.Count > 0) { return; }
            var field = AccessTools.Field(typeof(OrderPrefab), nameof(OrderPrefab.Hidden));
            if (hide)
            {
                var package = Config.Package;
                if (package == null) { return; }
                hidden.AddRange(OrderPrefab.Prefabs.Where(o => o.ContentPackage == package && !o.Hidden));
            }
            foreach (var order in hidden) { field.SetValue(order, hide); }
            if (!hide) { hidden.Clear(); }
        }

        /// <summary>CWP is unloaded: its patches, its orders' place in the menu, its repairs of definitions and its objectives.</summary>
        internal static void Remove()
        {
            try { HideOrders(false); }
            catch (System.Exception e) { ModLog.Error("RoundGate.Remove", e); }
            ContentFixes.AtSource(false);
            harmony?.UnpatchSelf();
            harmony = null;
            // This assembly's own objectives would keep running old code after a reload.
            RemoveOurObjectives();
        }

        /// <summary>
        /// Takes this assembly's objectives off every bot (they would keep running code that is unpatched or unloaded), and
        /// the orders it built (the escort; the player issues them again).
        /// </summary>
        private static void RemoveOurObjectives()
        {
            var assembly = typeof(RoundGate).Assembly;
            foreach (var c in Character.CharacterList)
            {
                if (c.AIController is HumanAIController ai)
                {
                    ai.ObjectiveManager.Objectives.RemoveAll(o => o.GetType().Assembly == assembly);
                    ai.ObjectiveManager.CurrentOrders.RemoveAll(o => o?.Objective != null && o.Objective.GetType().Assembly == assembly);
                    c.CurrentOrders?.RemoveAll(o => o?.Identifier == Escort.OrderId);
                }
            }
        }
    }
}
