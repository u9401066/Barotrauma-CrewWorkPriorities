// 2.21.1 (Q1, 1c): the round's opening line and its closing report.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace CrewWorkPriorities
{
    /// <summary>
    /// "[CWP 回合] 開始：CWP 2.21.3｜船 …｜bot N、玩家 M｜工作板 …｜心智 強度 …｜2.21.3 修正：…" when the round starts, and at its end
    /// the "[CWP 回合]" report (duration, live check, losses, exceptions, audit, the providers' lines, the tallies, perf) with
    /// the pure-ASCII "[CWP RESULT] v=… lc_fail=… lc_none=… lost=… exc=… perf_max=…@… audit=… inv=…" as its last line.
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>The opening line was printed this round.</summary>
        private static ref bool startSaid => ref Mine.startSaid;
        /// <summary>The closing report was printed this round.</summary>
        private static ref bool endSaid => ref Mine.endSaid;
        /// <summary>Game seconds the round started.</summary>
        private static ref double startedAt => ref Mine.startedAt;

        /// <summary>The round started (after Modules.NewRound): the opening line (deferred to the first tick while nobody is spawned yet).</summary>
        public static void RoundStarted()
        {
            // 2.22.2 (K1): mod safety and the round's ops counts, whatever the audit switch says (Outcomes.Safety.cs).
            SafetyRoundStarted();
            startSaid = endSaid = false;
            startedAt = GameClock.Now;
            if (!Audit.On || !Config.IsAuthority) { startSaid = endSaid = true; return; }
            SayStart(force: false);
        }

        /// <summary>Prints the opening line; without <paramref name="force"/> it waits while no bot or player exists yet.</summary>
        private static void SayStart(bool force)
        {
            if (startSaid) { return; }
            try
            {
                int botCount = Character.CharacterList.Count(Config.IsManagedBot);
                int playerCount = Character.CharacterList.Count(c => PlayerWatch.IsHuman(c) && c.OnOurTeam());
                if (!force && botCount + playerCount == 0 && GameClock.Now - startedAt < 30.0) { return; }
                startSaid = true;
                string sub = Submarine.MainSub?.Info?.Name ?? "沒有";
                string minds = Minds.Strength.ToString("0.00", CultureInfo.InvariantCulture);
                Print($"[CWP 回合] 開始：CWP {Version()}｜船 {sub}｜bot {botCount}、玩家 {playerCount}｜工作板 {WorkBoard.ModeLine()}｜心智 強度 {minds}｜{Fixes.Describe(DepartureWords())}｜{Bindings.Short()}");
            }
            catch (Exception e) { startSaid = true; ModLog.Error("結果監看：回合開始", e); }
        }

        /// <summary>2.22.10 (C0, SPEC-2.22.10 §8.1, §10.2): the departure recall's words for the round-start line's 功能 part.</summary>
        private static string DepartureWords() =>
            $"出港召回 {(Departure.Settings.Recall ? "開" : "關")}（召回等待 {Departure.Settings.RecallWait.ToString("0", CultureInfo.InvariantCulture)} 秒）";

        /// <summary>
        /// The round ended (LuaCs "roundEnd", before the game clears the round): the live check once more (guarded for an end
        /// without a sub), then the report lines and the [CWP RESULT] line, once per round. Each part in its own try. In a
        /// <paramref name="hurry"/> (2.25.1: the server is being shut down) without the live check, most of the report's time.
        /// </summary>
        public static void RoundEnded(bool hurry)
        {
            if (endSaid || !Audit.On || !Config.IsAuthority) { return; }
            endSaid = true;
            // Close the last gameplay frame exactly once. Shutdown checks can themselves call patched game methods.
            Perf.FrameMark.Finish();
            string frameFields = "";
            Part("畫格", () => frameFields = FrameResultFields());
            Perf.SayTable();
            SayStart(force: true);
            var lines = new List<string>();
            string live = Part("自檢", () => hurry ? "自檢：伺服器正在關，沒有跑" : Submarine.MainSub == null ? "自檢：沒有潛艇，沒有跑" : "自檢：" + StripTag(LastCheck()));
            double seconds = GameClock.Now - startedAt;
            lines.Add(Part("結束", () => $"結束：CWP {Version()}｜船 {Submarine.MainSub?.Info?.Name ?? "沒有"}｜長 {(int)(seconds / 60)} 分 {(int)(seconds % 60)} 秒｜bot {bots.Count}、玩家 {players.Count}"));
            lines.Add(live);
            lines.Add(Part("傷亡", () => $"傷亡：死亡 {deaths.Count}（{DeathWords()}）｜倒下 {downs} 次｜記錄的損失 {Audit.LostCount}"));
            lines.Add(Part("例外", ExceptionLine));
            lines.Add(Part("稽核", () => $"稽核：{Audit.CategoryLine()}｜監看：{Audit.WatchLine()}{(Audit.OwnErrors > 0 ? $"｜稽核本身出錯 {Audit.OwnErrors} 次" : "")}"));
            lines.Add(Part("報告", () => { var p = Audit.ProviderLines(); return p.Count == 0 ? "" : "報告：" + string.Join("｜", p); }));
            lines.Add(Part("計數", () => { string t = Audit.TallyLine(); return t.Length == 0 ? "" : "計數：" + t; }));
            lines.Add(Part("效能", Perf.RoundLine));
            // 2.22.2 (K1): console, speech, removed items, missing medicine (each "" with its switch off).
            foreach (var (what, make) in OpsRoundLines) { lines.Add(Part(what, () => StripTag(make()))); }
            foreach (var line in lines.Where(l => !string.IsNullOrEmpty(l))) { Print($"[CWP 回合] {line}"); }
            if (Part("相容", Compat.SkipLine) is { Length: > 0 } skips) { Log.News(LogArea.Safety, "skips", skips, Color.LightGreen, Compat.Skipped); }
            Print(Part("RESULT", () => ResultLine(frameFields)));
        }

        /// <summary>
        /// The live check of the round's end. 2.26.0 (H2): when something failed its own red [CWP 自檢] line says so too, before the report
        /// (which has one colour): until 2.25.2 the check at second 60 did, and by default there is none any more.
        /// </summary>
        private static string LastCheck()
        {
            string line = BoardConsole.CheckAutomatically();
            if (BoardConsole.Failed(line)) { BoardConsole.SayCheck(line); }
            return line;
        }

        /// <summary>One part of the report; an exception becomes the part's line and ModLog's count.</summary>
        private static string Part(string what, Func<string> make)
        {
            try { return make() ?? ""; }
            catch (Exception e)
            {
                ModLog.Error($"結果監看：回合報告 {what}", e);
                return $"{what}：出錯（{e.GetType().Name}）";
            }
        }

        /// <summary>The exceptions line: the total, the number of sites and the three busiest ("Dispatch ×12").</summary>
        private static string ExceptionLine()
        {
            if (ModLog.Total == 0) { return "例外：沒有"; }
            return $"例外：共 {ModLog.Total} 次、{ModLog.Sites} 處｜最多：{string.Join("、", ModLog.Top(3).Select(t => $"{t.Site} ×{t.Count}"))}";
        }

        /// <summary>A counter at 0 in the last line (not <c>persist_ok</c>, where 0 is a failed read, nor <c>warm</c>, a percentage).</summary>
        private static readonly Regex Zeros = new Regex(@" (?!persist_ok=|warm=)\w+=0(?:\.0+)?(?= |$)", RegexOptions.CultureInvariant);

        /// <summary>The pure-ASCII last line: survives any console encoding, so a pasted log always shows the round's numbers.</summary>
        private static string ResultLine(string frameFields)
        {
            var live = DevTest.LastLive;
            Perf.RoundMax(out double ms, out string slot);
            // 2.22.0: inv= the round's distinct invariant violations (I1, I2, I5; Outcomes.Invariants.cs).
            // 2.22.2 (K1, §9; with logtiers): perf_avg (ms per second), perf_slow (calls over 8 ms), world_max (ms; phase_max until 2.22.3), log_peak (lines a minute).
            // 2.22.4 (C0, §11): the packages' fields (frame and phase K1, machines K2, incidents K3, old damage paths K4; "" until written).
            // 2.22.7 (integrator): the logistics wave's fields (Outcomes.Logistics.cs). 2.22.8 (C0): i7 (Outcomes.SingleWriter.cs);
            // (integrator) the fire, door, reactor, power, weld and dose fields (Outcomes.DamageWork.cs). 2.22.9 (K4): oldpath= is
            // gone with OldPathMeter; the shared damage rules' seconds take its place (shared=, sealsafety=). 2.22.9 (integrator):
            // legacy=1 is gone with cwp_board legacy; board_vanilla, surgery_*, keepaboard_cut, helm_none, retired_keys, suit_held
            // (Outcomes.OffVanilla.cs). 2.22.10 (integrator): recalls, timers_peak, why_none, invariant_fail, dock_scoped
            // (Outcomes.Consolidation.cs). 2.27.0: a counter that is 0 isn't written.
            return Zeros.Replace(string.Format(CultureInfo.InvariantCulture, "[CWP RESULT] v={0} lc_fail={1} lc_none={2} lost={3} exc={4} perf_max={5:0.0}@{6} audit={7} inv={8}{9}{10}",
                Ascii(Version()), live.Ran ? live.Fail : -1, live.Ran ? live.None : -1, Audit.LostCount, ModLog.Total, ms, slot, Audit.Notes,
                InvariantTotal(), Fixes.LogTiers.On ? Perf.ResultFields() : "",
                frameFields + MachineResultFields() + IncidentResultFields() + Dispatch.SharedFields()
                + WaterResultFields() + RecoveryResultFields() + SurveyResultFields() + CareResultFields() + LogisticsResultFields() + SingleWriterResultFields()
                + DamageWorkResultFields() + OffVanillaResultFields() + ConsolidationResultFields() + StationDefenceResultFields()), "");
        }

        /// <summary>CWP's version from the enabled package ("?": not found).</summary>
        private static string Version() => Config.ModVersion;

        /// <summary>Only the printable ASCII characters of a text ("?" when none are left).</summary>
        private static string Ascii(string text)
        {
            var kept = new string((text ?? "").Where(ch => ch > ' ' && ch < 127).ToArray());
            return kept.Length == 0 ? "?" : kept;
        }

        /// <summary>A line without its leading "[CWP …] " tag.</summary>
        private static string StripTag(string line)
        {
            if (string.IsNullOrEmpty(line) || !line.StartsWith("[")) { return line ?? ""; }
            int end = line.IndexOf("] ", StringComparison.Ordinal);
            return end < 0 ? line : line.Substring(end + 2);
        }

        /// <summary>One report line to the console (light green; the server log keeps it).</summary>
        private static void Print(string line)
        {
            if (string.IsNullOrEmpty(line)) { return; }
            // 2.22.6.1 (R1, selfcheck-15): the report is not cut by the console's 20 lines a second (it was, after the live check).
            Log.Report(line, Color.LightGreen);
        }
    }
}
