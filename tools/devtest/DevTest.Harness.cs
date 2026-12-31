using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The test harness: scenarios, commands and the self-test. Not in the mod: build.ps1 and install-to-game.ps1 copy this folder
    /// beside the self-check (Dev/) with -DevTest. Inert unless LocalMods/CrewWorkPriorities/devtest.flag exists.
    /// A dedicated server ignores redirected console input, so commands come from devtest_cmd.txt in the same folder
    /// (one per line, read once a second, then deleted): "cwp:..." runs a CWP check or scenario, anything else goes to
    /// the server console (gamemode, startgame, spawnitem...). Output: "[CWP 測試]" lines.
    /// </summary>
    internal static partial class DevTest
    {
        private const string Dir = "LocalMods/CrewWorkPriorities";
        private static string Flag => Path.Combine(Dir, "devtest.flag");
        private static string CmdFile => Path.Combine(Dir, "devtest_cmd.txt");
        private static double next;
        private static Level level;
        private static readonly List<(double At, string Name, Action Act)> scheduled = new List<(double, string, Action)>();

        /// <summary>The plugin has loaded: the test channel opens when its flag file is there.</summary>
        internal static void Start()
        {
            if (!File.Exists(Flag)) { return; }
            Config.Testing = true;
            LuaCsSetup.Instance.Hook.Add("think", "cwp.devtest", (object[] args) =>
            {
                Think();
                return null;
            });
            Log("開發測試通道已啟用（devtest.flag 存在；正式遊玩請刪掉）");
        }

        /// <summary>
        /// Nobody connected counts as "every player infinitely far off": vanilla keeps all conscious bots in simple physics
        /// (no dragging, colliders only), which isn't what a crew near its player does. "cwp:physics real" turns this off.
        /// </summary>
        private static bool fullPhysics = true;

        private static void SetPhysics()
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsHuman || c.Params == null || c.Params.SimplePhysicsDistanceIndoors == (fullPhysics ? float.MaxValue : 2000f)) { continue; }
                c.Params.SimplePhysicsDistanceIndoors = fullPhysics ? float.MaxValue : 2000f;
                c.Params.SimplePhysicsDistanceOutdoors = fullPhysics ? float.MaxValue : 10000f;
            }
        }

        private static string PhysicsReport()
        {
            var bots = Character.CharacterList.Where(c => c.IsBot && c.IsHuman && !c.IsDead).ToList();
            return $"測試用{(fullPhysics ? "完整物理（像旁邊有玩家）" : "原版設定（沒有玩家：簡化物理）")}｜清醒的 bot {bots.Count(c => !c.IsIncapacitated)} 個，簡化物理 {bots.Count(c => !c.IsIncapacitated && c.AnimController.SimplePhysicsEnabled)} 個";
        }

        private static void Think()
        {
            // A dedicated server with nobody connected counts "the whole crew down" and ends the round after 120 s.
#if SERVER
            if (GameMain.Server != null && GameMain.GameSession?.IsRunning == true) { GameMain.Server.EndRoundTimer = 0f; }
#endif
            SetPhysics();
            double now = GameClock.Now;
            if (Level.Loaded != level)
            {
                // A new round: what an unfinished scenario still had to do would act on characters that are gone.
                if (scheduled.Count > 0) { Log($"換關卡 → 取消 {scheduled.Count} 個還沒做的測試步驟", Color.Orange); }
                scheduled.Clear();
                level = Level.Loaded;
                Config.Enabled = true;
                Unlock();
                SuitRun.Settings.Enabled = Rounds.Settings.Enabled = Watch.Settings.Enabled = MedicalKnowledge.Settings.Learn = true;
                FieldsOfFire.TestNoGuns = false;
                if (mineCoverWeak is float weak) { Mining.Settings.Weak = weak; }
                mineCoverWeak = null;
                Submarine.LockY = false;
                SiteRules(true);
                Hazards.Settings.Enabled = Triage.Settings.Enabled = Escort.Settings.Formation = true;
                CloseCombat.Trace = null;
                OutsideRescue.Settings.Grip = true;
            }
            for (int i = scheduled.Count - 1; i >= 0; i--)
            {
                if (scheduled[i].At > now) { continue; }
                var (_, name, act) = scheduled[i];
                scheduled.RemoveAt(i);
                try { act(); }
                catch (Exception e) { Log($"{name} 例外：{e}", Color.Red); }
            }
            if (!Cadence.Due(ref next, now, 1.0)) { return; }
            if (!File.Exists(CmdFile)) { return; }
            string[] lines;
            try
            {
                lines = File.ReadAllLines(CmdFile);
                File.Delete(CmdFile);
            }
            catch { return; }
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) { continue; }
                Log($"> {line}");
                try
                {
                    if (line.StartsWith("cwp:")) { Run(line.Substring(4).Trim()); }
                    else { DebugConsole.ExecuteCommand(line); }
                }
                catch (Exception e) { Log($"{line} 例外：{e}", Color.Red); }
            }
        }

        private static void After(double seconds, string name, Action act) => scheduled.Add((GameClock.Now + seconds, name, act));

        private static void Run(string command)
        {
            var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (parts.Length > 0 ? parts[0] : "")
            {
                case "ntrescue":
                    pass = fail = 0;
                    VentilationDragCheck();
                    MissingCareWords();
                    if (NeurotraumaCare.Present) { NtTreatmentRanges(); }
                    Log($"情境 ntrescue 結果：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
                    break;
                case "ntshock": NtShockSmoke(); break;
                case "nttiming": NtTimingSmoke(); break;
                case "ntresources": NtResources(); break;
                case "decisions": DecisionChecks(); break;
                case "orechoice": OreChoiceSmoke(); break;
                case "passengerchoice": PassengerChoice(); break;
                case "ntdispatch": NtDispatchChecks(); break;
                case "emergency": Log(BoardConsole.Command("emergency")); break;
                case "deliverycheck":
                    pass = fail = 0;
                    CargoChatSmoke();
                    CargoStorageSmoke();
                    ConversationSmoke();
                    FrameMarkCheck();
                    int beforeSonar = pass + fail;
                    SonarClues();
                    Log($"貨位、交談、畫格及聲納：通過 {pass}、失敗 {fail}、聲納檢查 {pass + fail - beforeSonar}、語言 {Lines.Shipped.Length}");
                    break;
                case "selftest": SelfTest(); break;
                case "bots": Log(Bots()); break;
                case "inv": Log(Inventories()); break;
                case "status": Log(Reports.Status()); break;
                case "medical": Log(MedicalKnowledge.Command()); break;
                case "ready": Log(Readiness.Report()); break;
                case "perf": Log(Perf.Report()); break;
                case "cpu": CpuTest(parts.Length > 1 && int.TryParse(parts[1], out int span) ? span : 40); break;
                case "storage": Log(Storage.Report()); break;
                case "orders": Log(Orders(parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "")); break;
                case "arms": Log(Arms(parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "")); break;
                case "watch":
                    int seconds = parts.Length > 1 && int.TryParse(parts[1], out int s) ? s : 60;
                    for (int t = 10; t <= seconds; t += 10) { After(t, "watch", () => Log(Bots())); }
                    break;
                case "scenario":
                    fullPhysics = !parts.Contains("real");
                    OutsideRescue.Settings.FullPhysics = !parts.Contains("nofix");
                    SetPhysics();
                    Scenario(parts.Length > 1 ? parts[1] : "", parts);
                    After(8, "physics report", () => Log(PhysicsReport()));
                    break;
                case "quiet": QuietTest(); break;
                case "site": ForceSite(parts); break;
                case "sites": Log(SitesReport()); break;
                case "park": Park(parts.Length > 1 ? parts[1] : "wreck"); break;
                case "physics":
                    if (parts.Length > 1) { fullPhysics = parts[1] != "real"; SetPhysics(); }
                    After(1, "physics report", () => Log(PhysicsReport()));
                    break;
                case "leaks": Log($"進水檢查：{(Site(parts.Length > 1 ? parts[1] : "beacon") is Submarine leaking ? $"{leaking.Info?.Name}，積水過半的房間 {Hull.HullList.Count(h => h.Submarine == leaking && h.WaterPercentage > 50f)}，{SeaWays(leaking)}" : "沒有這個地點")}"); break;
                case "doors": Doors(parts); break;
                case "look": Look(parts.Length > 1 ? parts[1] : ""); break;
                case "shelves": Log(Shelves()); break;
                case "fixall":
                    FixAll();
                    Log("已修好牆和設備、熄火、乾艙排水、補氧、治好燒傷");
                    break;
                default: Log($"不認得 cwp:{command}", Color.Orange); break;
            }
        }
    }

    /// <summary>The plugin's one call into the harness.</summary>
    public partial class CrewWorkPrioritiesPlugin
    {
        static partial void StartHarness() => DevTest.Start();
    }
}
