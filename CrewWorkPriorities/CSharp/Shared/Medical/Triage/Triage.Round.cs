using Barotrauma;
using System;
#if SERVER
using Barotrauma.Networking;
#endif

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.10.1 (play 12-21): vanilla's round clock when every player is down. GameServer.Update counts EndRoundTimer up
    /// while every connected client not in free cam is dead or incapacitated, and ends the round at EndRoundDelay: 120 s when
    /// nobody can respawn (the chat line CrewDeadNoRespawns) or, in a campaign, while one of them is down but alive (Ref
    /// R152). The only player collapsed at 21:40:58 and the round ended at 21:42:58 while CWP said "about 3 minutes until
    /// death". &lt;CareFixes roundclock&gt; prices a downed player by that clock (<see cref="RoundLeft"/>: the Treat, Help and
    /// Carry clocks, Describe); &lt;CareFixes holdround&gt; holds it at <see cref="HoldKeep"/> seconds while a bot of ours
    /// is working on him and he can still be saved, at most <see cref="HoldMax"/> seconds a round, said in the chat when it
    /// starts and ends. The clinical forecast (Of) stays as it is: surgery's gates read it. Server only.
    /// </summary>
    internal static partial class Triage
    {
        /// <summary>Only vanilla's 120 s branches count (never the 5, 2 or 1 s ones: an exit reached, everyone dead).</summary>
        private const float RoundDelayMin = 60f;
        /// <summary>Seconds left that the hold keeps on vanilla's clock (it never goes below; the round ends that long after the hold stops).</summary>
        internal const float HoldKeep = 45f;
        /// <summary>Seconds the hold may add in one round.</summary>
        internal const float HoldMax = 300f;
        /// <summary>The hold ends when nobody has worked on the player for this long (a hand-over in between keeps it).</summary>
        private const double HoldWorkerGrace = 10.0;
        /// <summary>The hold ends when the forecast says death sooner than this.</summary>
        private const double HoldSavable = 10.0;

#if SERVER
        private static float holdUsed;
        private static Character holdFor;
        private static double holdWorkerSeen = double.NaN;
#endif

        /// <summary>Round start: no hold, the round's budget full.</summary>
        private static void ResetRound()
        {
#if SERVER
            holdUsed = 0f;
            holdFor = null;
            holdWorkerSeen = double.NaN;
#endif
        }

        /// <summary>
        /// Seconds until vanilla ends the round because every player is down (+infinity: not counting, this one isn't a
        /// connected player's character down but alive, &lt;CareFixes roundclock&gt; off, or not the server).
        /// </summary>
        internal static double RoundLeft(Character p)
        {
#if SERVER
            if (!Fixes.CareRoundClock.On || !Config.IsAuthority || p == null || p.IsDead || !p.IsIncapacitated) { return double.PositiveInfinity; }
            var server = GameMain.Server;
            if (server == null || GameMain.GameSession?.IsRunning != true || GameMain.GameSession.GameMode is PvPMode) { return double.PositiveInfinity; }
            if (server.EndRoundTimer <= 0f || server.EndRoundDelay < RoundDelayMin || !Downed(server, p)) { return double.PositiveInfinity; }
            return Math.Max(0f, server.EndRoundDelay - server.EndRoundTimer);
#else
            return double.PositiveInfinity;
#endif
        }

#if SERVER
        /// <summary>A connected client's character, not in free cam (vanilla's own test).</summary>
        private static bool Downed(GameServer server, Character p)
        {
            foreach (var client in server.ConnectedClients)
            {
                if (client.Character == p && !client.UsingFreeCam) { return true; }
            }
            return false;
        }
#endif

        /// <summary>
        /// Once a second (Update): while vanilla's 120 s clock runs, holds it at <see cref="HoldKeep"/> seconds left for a
        /// downed player a bot of ours is working on (the Treat or Help lease, CPR, an operation) and who can still be saved
        /// (no death forecast within <see cref="HoldSavable"/> s). Never raises the timer, never writes it to 0 (vanilla would
        /// say its chat line again). It stops by itself when the player gets up (vanilla resets the timer), dies, nobody works
        /// on him for <see cref="HoldWorkerGrace"/> s, the forecast says death, the budget is spent or the switch goes off;
        /// vanilla then ends the round about <see cref="HoldKeep"/> s later.
        /// </summary>
        private static void HoldRound(double now)
        {
#if SERVER
            var server = GameMain.Server;
            bool running = server != null && server.EndRoundTimer > 0f && server.EndRoundDelay >= RoundDelayMin;
            if (holdFor == null)
            {
                if (!running || !Fixes.CareHoldRound.On || !Fixes.CareRoundClock.On || holdUsed >= HoldMax) { return; }
                foreach (var client in server.ConnectedClients)
                {
                    var p = client.Character;
                    if (p == null || client.UsingFreeCam || p.IsDead || !p.IsIncapacitated || double.IsInfinity(RoundLeft(p))) { continue; }
                    if (Worker(p) is not Character bot || Of(p).Death < HoldSavable) { continue; }
                    holdFor = p;
                    holdWorkerSeen = now;
                    Said($"回合鐘：{p.Name} 全員倒下，{bot.Name} 正在救 → 回合先不結束（最多再撐 {HoldMax - holdUsed:0} 秒）",
                        Lines.Get("care.roundhold.start", "[name] 還有救，[bot] 正在處理：回合先不結束（最多再撐 [max] 秒）。",
                            ("name", p.DisplayName), ("bot", bot.DisplayName), ("max", $"{HoldMax - holdUsed:0}")));
                    break;
                }
                if (holdFor == null) { return; }
            }
            var patient = holdFor;
            if (Worker(patient) != null) { holdWorkerSeen = now; }
            string end = !running ? (patient.IsDead ? "dead" : "up")
                : !Fixes.CareHoldRound.On || !Fixes.CareRoundClock.On ? "off"
                : patient.IsDead || patient.Removed ? "dead"
                : !patient.IsIncapacitated || double.IsInfinity(RoundLeft(patient)) ? "up"
                : now - holdWorkerSeen > HoldWorkerGrace ? "noworker"
                : Of(patient).Death < HoldSavable ? "notsavable"
                : holdUsed >= HoldMax ? "cap" : null;
            if (end != null)
            {
                holdFor = null;
                float left = server?.EndRoundTimeRemaining ?? 0f;
                string why = end switch { "up" => "醒來了", "dead" => "過世了", "noworker" => "沒有人在救", "notsavable" => "救不回來了", "cap" => "延長的時間用完了", _ => "開關關了" };
                Said($"回合鐘：{patient.Name} 不再延長（{why}；共延長 {holdUsed:0} 秒；原版剩 {left:0} 秒）", EndLine(end, left));
                return;
            }
            float keepAt = server.EndRoundDelay - HoldKeep;
            if (server.EndRoundTimer <= keepAt) { return; }
            float held = Math.Max(0.01f, keepAt);
            float add = Math.Min(server.EndRoundTimer - held, HoldMax - holdUsed);
            if (add <= 0f) { return; }
            // Ref R152: the setter is private; LuaCs compiles against the publicized game (Dev/DevTest.cs writes it too).
            server.EndRoundTimer -= add;
            holdUsed += add;
#endif
        }

#if SERVER
        /// <summary>A bot of ours, able, at home, working on the player now: the Treat or Help lease, CPR on him, or his operation's surgeon.</summary>
        private static Character Worker(Character p)
        {
            foreach (var key in new[] { Patients.TreatKey(p), Resuscitation.HelpKey(p) })
            {
                if (Leases.Holder(key)?.Bot is Character holder && Working(holder)) { return holder; }
            }
            if (p.SelectedBy is Character cpr && Working(cpr)) { return cpr; }
            return Surgery.AtWork(p) && SurgeryJobs.HolderOf(p) is Character surgeon && Working(surgeon) ? surgeon : null;
        }

        /// <summary>A managed bot of our team, alive, able and at home.</summary>
        private static bool Working(Character bot) =>
            Config.IsManagedBot(bot) && Sides.IsCrew(bot) && !bot.IsDead && !bot.IsIncapacitated && HomeScope.IsAtHome(bot);

        /// <summary>The journal line ("[CWP 急救] 回合鐘：…", a key line) and (when <paramref name="chat"/> isn't null) the chat line to everyone.</summary>
        private static void Said(string line, string chat)
        {
            Journal.Note("急救", line, always: true);
            if (chat != null) { GameMain.Server?.SendChatMessage(chat, ChatMessageType.Server); }
        }

        /// <summary>The chat line for the hold's end (none when he got up: everyone sees that).</summary>
        private static string EndLine(string end, float left)
        {
            string s = $"{left:0}";
            return end switch
            {
                "dead" => Lines.Get("care.roundhold.end.dead", "回合不再延長（過世了），約 [left] 秒後結束。", ("left", s)),
                "noworker" => Lines.Get("care.roundhold.end.noworker", "回合不再延長（沒有人在救），約 [left] 秒後結束。", ("left", s)),
                "notsavable" => Lines.Get("care.roundhold.end.notsavable", "回合不再延長（救不回來了），約 [left] 秒後結束。", ("left", s)),
                "cap" => Lines.Get("care.roundhold.end.cap", "回合不再延長（延長的時間用完了），約 [left] 秒後結束。", ("left", s)),
                "off" => Lines.Get("care.roundhold.end.off", "回合不再延長（開關關了），約 [left] 秒後結束。", ("left", s)),
                _ => null,
            };
        }
#endif
    }
}
