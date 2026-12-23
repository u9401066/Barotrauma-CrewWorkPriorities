using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
#if SERVER
using Barotrauma.Networking;
#endif

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.10.1 (play 12-21): vanilla's round clock when every player is down. GameServer.Update counts EndRoundTimer up
    /// while every connected client not in free cam is dead or incapacitated, and ends the round at EndRoundDelay: 120 s under
    /// Permadeath (down or dead), with AutoRestart while one of them is down but alive, when nobody can respawn (the chat line
    /// CrewDeadNoRespawns; also once all are dead, campaign included) or, in a campaign that can still respawn, while one of
    /// them is down but alive (Ref R152; the branch order is in VANILLA-NOTES). The only player collapsed at 21:40:58 and the round ended at 21:42:58 while CWP said "about 3 minutes until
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
        /// <summary>2.22.10.1 review round 4 (round-r4-3): a hold starts only with at least this much of the budget left (and ends below it).</summary>
        private const float HoldLeast = 1f;
        /// <summary>The hold ends when nobody has worked on the player for this long (a hand-over in between keeps it).</summary>
        private const double HoldWorkerGrace = 10.0;
        /// <summary>The hold ends when the forecast says death sooner than this (and starts only above it).</summary>
        private const double HoldSavable = 10.0;
        /// <summary>
        /// 2.22.10.1 review (round-r1-2): seconds in a row the forecast must say death within <see cref="HoldSavable"/>, with
        /// the vitality falling and nobody doing CPR on him, before he counts as past saving (the forecast assumes no help).
        /// </summary>
        private const int HoldDoomTicks = 5;
        /// <summary>
        /// 2.22.10.1 review (round-r1-1, medical-r1-7): seconds after a hold ended before the same player may be held again
        /// (unless he got up and went down again); review round 2 (round-r2-1): also how long an end that may be followed by a
        /// restart waits before its chat line goes out.
        /// </summary>
        private const double HoldRestartWait = 30.0;

#if SERVER
        private static ref float holdUsed => ref Mine.holdUsed;
        private static ref Character holdFor => ref Mine.holdFor;
        private static ref double holdWorkerSeen => ref Mine.holdWorkerSeen;
        private static ref double nextHold => ref Mine.nextHold;
        private static ref int holdDoomed => ref Mine.holdDoomed;
        /// <summary>Players whose hold start was said in the chat since they went down (a restart is the journal's only).</summary>
        private static HashSet<Character> holdAnnounced => Mine.holdAnnounced;
        /// <summary>Each player's last hold end since he went down: when and why (a restart waits; cleared once he is up).</summary>
        private static Dictionary<Character, (double At, string Why)> holdEnded => Mine.holdEnded;
        /// <summary>
        /// 2.22.10.1 review round 2 (round-r2-1): an end that may be followed by a restart ("noworker", "notsavable") waiting for
        /// its chat line: sent once <see cref="HoldRestartWait"/> s passed with no restart, dropped on a restart or once he is up.
        /// Review round 7 (round-r7-1): "up" after a said start waits too (a bounce); Quiet is since when he is up or vanilla's
        /// clock is stopped (NaN: down on it), and the entry goes only once that lasted <see cref="HoldRestartWait"/> s.
        /// </summary>
        private static Dictionary<Character, (double At, string End, double Quiet)> holdEndPending => Mine.holdEndPending;
        /// <summary>
        /// 2.22.10.1 review round 6 (round-r6-2): since when each player with a hold end or a said start is up again; his
        /// entries go only once he has stayed up <see cref="HoldRestartWait"/> s (vanilla's IsUnconscious is a plain
        /// vitality &lt;= 0, so treatment can lift him over 0 and let him fall again every few seconds).
        /// </summary>
        private static Dictionary<Character, double> holdUp => Mine.holdUp;
        /// <summary>
        /// 2.22.10.1 review round 8 (round-r8-2): since when vanilla's clock is stopped (NaN: running), and a "stopped" end
        /// whose said starts are forgotten only once it stayed stopped <see cref="HoldRestartWait"/> s (another player's bounce).
        /// </summary>
        private static ref double clockStoppedSince => ref Mine.clockStoppedSince;
        private static ref bool stoppedClear => ref Mine.stoppedClear;
#endif

        /// <summary>Round start: no hold, the round's budget full.</summary>
        private static void ResetRound()
        {
#if SERVER
            holdUsed = 0f;
            holdFor = null;
            holdWorkerSeen = double.NaN;
            nextHold = 0.0;
            holdDoomed = 0;
            holdAnnounced.Clear();
            holdEnded.Clear();
            holdEndPending.Clear();
            holdUp.Clear();
            clockStoppedSince = double.NaN;
            stoppedClear = false;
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

        /// <summary>
        /// 2.25.1: seconds the round lasts for him if someone keeps working on him: <see cref="RoundLeft"/> and what the hold may
        /// still add (+infinity: vanilla isn't counting).
        /// </summary>
        internal static double RoundSpare(Character p)
        {
            double left = RoundLeft(p);
#if SERVER
            if (!double.IsInfinity(left) && Fixes.CareHoldRound.On && Settings.Enabled) { left += Math.Max(0f, HoldMax - holdUsed); }
#endif
            return left;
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
        /// Once a second (Update, also with &lt;Triage&gt; off so the hold can end): while vanilla's 120 s clock runs, holds it at
        /// <see cref="HoldKeep"/> seconds left for a downed player a bot of ours is working on (the Treat or Help lease, CPR, an
        /// operation) and who can still be saved (no death forecast within <see cref="HoldSavable"/> s, or a bot doing CPR on
        /// him). Never raises the timer, never writes it to 0 (vanilla would say its chat line again). It stops by itself when
        /// the player gets up, dies, leaves or goes to free cam, vanilla's clock stops, nobody works on him for
        /// <see cref="HoldWorkerGrace"/> s, he is past saving (<see cref="HoldDoomTicks"/>), the budget is spent or a switch
        /// (or &lt;Triage&gt;) goes off; vanilla then ends the round about <see cref="HoldKeep"/> s later. 2.22.10.1 review: the
        /// start is said in the chat once per fall (review round 6: a fall after he stayed up <see cref="HoldRestartWait"/> s),
        /// a restart waits <see cref="HoldRestartWait"/> s (after "past saving" also
        /// twice the savable forecast). Review round 2 (round-r2-1): the end lines that a restart may follow (nobody working
        /// on him, past saving) go to the chat only once <see cref="HoldRestartWait"/> s passed without one, with the time
        /// left then; a restart, or his staying up <see cref="HoldRestartWait"/> s (review round 7), drops them, so a line in the
        /// chat is never contradicted by a hold after it, and a bounce up and down again after a said start still gets one.
        /// </summary>
        private static void HoldRound(double now)
        {
#if SERVER
            if (!Cadence.DueNow(ref nextHold, now, SampleInterval)) { return; }
            var server = GameMain.Server;
            bool running = server != null && server.EndRoundTimer > 0f && server.EndRoundDelay >= RoundDelayMin;
            bool on = Config.Enabled && Fixes.CareHoldRound.On && Fixes.CareRoundClock.On && Settings.Enabled;
            // Review round 8 (round-r8-2): a "stopped" end's said starts go once the clock stayed stopped HoldRestartWait s; a
            // restart within that (another player up at a sample, then down again) stays silent, as after his own bounce.
            if (running) { clockStoppedSince = double.NaN; }
            else if (double.IsNaN(clockStoppedSince)) { clockStoppedSince = now; }
            if (stoppedClear && !running && now - clockStoppedSince >= HoldRestartWait)
            {
                holdAnnounced.Clear();
                stoppedClear = false;
            }
            // Up again (or gone): his next fall is a new hold, said again. Review round 6 (round-r6-2): up only once he has
            // stayed up HoldRestartWait s; a fall within that restarts silently, after the restart wait (no chat line each fall).
            foreach (var c in holdEnded.Keys.Concat(holdAnnounced).Distinct().ToList())
            {
                bool gone = c.Removed || c.IsDead;
                if (!gone && c.IsIncapacitated)
                {
                    holdUp.Remove(c);
                    continue;
                }
                if (!gone && !holdUp.ContainsKey(c)) { holdUp[c] = now; }
                if (!gone && now - holdUp[c] < HoldRestartWait) { continue; }
                holdEnded.Remove(c);
                if (c != holdFor) { holdAnnounced.Remove(c); }
                holdUp.Remove(c);
            }
            if (holdFor == null && running && on && HoldMax - holdUsed >= HoldLeast)
            {
                foreach (var client in server.ConnectedClients)
                {
                    var p = client.Character;
                    if (p == null || client.UsingFreeCam || p.IsDead || !p.IsIncapacitated || double.IsInfinity(RoundLeft(p))) { continue; }
                    if (Worker(p) is not Character bot) { continue; }
                    bool ended = holdEnded.TryGetValue(p, out var last);
                    if (ended && now - last.At < HoldRestartWait) { continue; }
                    if (!Rescued(p) && Of(p).Death < (ended && last.Why == "notsavable" ? 2.0 * HoldSavable : HoldSavable)) { continue; }
                    holdFor = p;
                    holdWorkerSeen = now;
                    holdDoomed = 0;
                    // A held-back end line would now be false, about him or (review round 3, correct-r3-4, round-r3-2) another
                    // player: dropped.
                    holdEndPending.Clear();
                    bool first = holdAnnounced.Add(p);
                    Said($"回合鐘：{p.Name} 全員倒下，{bot.Name} 正在救 → 回合先不結束（最多再撐 {HoldMax - holdUsed:0} 秒{(first ? "" : "；再次延長，聊天室不再說")}）",
                        first ? Lines.Get("care.roundhold.start", "[name] 還有救，[bot] 正在處理：回合先不結束（最多再撐 [max] 秒）。",
                            ("name", p.DisplayName), ("bot", bot.DisplayName), ("max", $"{HoldMax - holdUsed:0}")) : null);
                    break;
                }
            }
            SayPendingEnds(now, server, running);
            if (holdFor == null) { return; }
            var patient = holdFor;
            if (Worker(patient) != null) { holdWorkerSeen = now; }
            // The forecast assumes nobody helps (Triage.Forecast): CPR on him or the treating bot beside him isn't "past saving".
            holdDoomed = !patient.IsDead && !Rescued(patient) && Of(patient).Death < HoldSavable ? holdDoomed + 1 : 0;
            string end = patient.IsDead || patient.Removed ? "dead"
                : !on ? "off"
                : !patient.IsIncapacitated ? "up"
                : server == null || !Downed(server, patient) ? "gone"
                : !running || double.IsInfinity(RoundLeft(patient)) ? "stopped"
                : now - holdWorkerSeen > HoldWorkerGrace ? "noworker"
                : holdDoomed >= HoldDoomTicks && Slope(patient) != null ? "notsavable"
                : HoldMax - holdUsed < HoldLeast ? "cap" : null;
            if (end != null)
            {
                holdFor = null;
                holdEnded[patient] = (now, end);
                float left = server?.EndRoundTimeRemaining ?? 0f;
                string why = end switch
                {
                    "up" => "醒來了", "dead" => "過世了", "gone" => "離線或旁觀", "stopped" => "原版回合鐘停了", "noworker" => "沒有人在救",
                    "notsavable" => "救不回來了", "cap" => "延長的時間用完了", _ => "開關關了",
                };
                // An end that may be followed by a restart: its chat line waits (SayPendingEnds); the others go now. Review round 3
                // (round-r3-2): his death waits too while another player is down and may be held next. Review round 8 (round-r8-1):
                // so does his leaving then (vanilla's clock keeps counting over the others); alone, nothing ends and nothing is said.
                bool restartable = end == "noworker" || end == "notsavable" || ((end == "dead" || end == "gone") && OtherDown(server, patient));
                string chat = end == "gone" && !restartable ? null : EndLine(end, left);
                // Review round 8 (round-r8-2): a stopped clock forgets the said starts at once only where vanilla says its own line
                // again on the restart; elsewhere once it stayed stopped HoldRestartWait s (the per-tick check above).
                bool quietStop = end == "stopped" && !VanillaRepeats(server);
                if (chat != null && restartable) { holdEndPending[patient] = (now, end, double.NaN); }
                // Review round 7 (round-r7-1): "up" may be a bounce (treatment lifts him just over 0, he falls again): with
                // his start said, a fall within HoldRestartWait s that is not held again still gets an end line.
                bool bounce = end == "up" && holdAnnounced.Contains(patient);
                if (bounce) { holdEndPending[patient] = (now, "up", now); }
                Said($"回合鐘：{patient.Name} 不再延長（{why}；共延長 {holdUsed:0} 秒；原版剩 {left:0} 秒）{(chat != null && restartable ? $"；聊天室 {HoldRestartWait:0} 秒內沒再延長才說" : bounce ? $"；{HoldRestartWait:0} 秒內又倒下、沒再延長時聊天室說回合要結束" : quietStop ? $"；原版鐘停不到 {HoldRestartWait:0} 秒又延長時聊天室不再說" : "")}",
                    restartable ? null : chat);
                // Review round 3 (round-r3-1): the chat said the round ends: a restart says its start again. Review round 4
                // (round-r4-2): so after "stopped" or "gone": vanilla's clock was reset and says its 120 s line again on restart.
                // Review round 6 (round-r6-1): the end line and a stopped clock are about the round, not this player: any
                // player's next hold says its start again.
                if ((chat != null && !restartable) || (end == "stopped" && !quietStop)) { holdAnnounced.Clear(); }
                else if (quietStop) { stoppedClear = true; }
                else if (end == "gone") { holdAnnounced.Remove(patient); }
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
        /// <summary>
        /// A bot of ours, able, working on the player now: at home the Treat or Help lease or his operation's surgeon; anywhere
        /// (2.25.2, review P4: a town, a wreck, the water, an enemy vessel) whoever has hold of him (CPR, a carry) or the lease to
        /// bring him home (Carry, the outside rescue, Extract, Boarding). <see cref="HoldMax"/> caps all of it.
        /// </summary>
        private static Character Worker(Character p)
        {
            foreach (var key in new[] { Patients.TreatKey(p), Resuscitation.HelpKey(p) })
            {
                if (Leases.Holder(key)?.Bot is Character holder && Working(holder)) { return holder; }
            }
            foreach (var key in new[] { new WorkKey(WorkKind.Carry, p.ID), new WorkKey(WorkKind.Job, p.ID, (int)ErrandSource.OutsideRescue), new WorkKey(WorkKind.Extract, p.ID) })
            {
                if (Leases.Holder(key)?.Bot is Character holder && Up(holder)) { return holder; }
            }
            if (Boarding.HolderFor(p) is Character guard && Up(guard)) { return guard; }
            if (p.SelectedBy is Character cpr && Up(cpr)) { return cpr; }
            return Surgery.AtWork(p) && SurgeryJobs.HolderOf(p) is Character surgeon && Working(surgeon) ? surgeon : null;
        }

        /// <summary>A rescue is under way that the forecast doesn't count: a bot of ours does CPR on him (or holds him), or his Treat lease holder is beside him.</summary>
        private static bool Rescued(Character p) =>
            (p.SelectedBy is Character cpr && Up(cpr)) ||
            (Leases.Holder(Patients.TreatKey(p))?.Bot is Character holder && Working(holder) && holder.CurrentHull != null && holder.CurrentHull == p.CurrentHull);

        /// <summary>A managed bot of our team, alive and able, wherever it is.</summary>
        private static bool Up(Character bot) => Config.IsManagedBot(bot) && Sides.IsCrew(bot) && !bot.IsDead && !bot.Removed && !bot.IsIncapacitated;

        /// <summary><see cref="Up"/>, and at home.</summary>
        private static bool Working(Character bot) => Up(bot) && HomeScope.IsAtHome(bot);

        /// <summary>The journal line ("[CWP 急救] 回合鐘：…", a key line) and (when <paramref name="chat"/> isn't null) the chat line to everyone.</summary>
        private static void Said(string line, string chat)
        {
            Journal.Note("急救", line, always: true);
            if (chat != null) { GameMain.Server?.SendChatMessage(SpokenLines.Out(null, chat), ChatMessageType.Server); }
        }
#endif
    }
}
