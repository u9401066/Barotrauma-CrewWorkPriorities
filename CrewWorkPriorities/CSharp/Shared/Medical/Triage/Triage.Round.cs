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
        private static float holdUsed;
        private static Character holdFor;
        private static double holdWorkerSeen = double.NaN, nextHold;
        private static int holdDoomed;
        /// <summary>Players whose hold start was said in the chat since they went down (a restart is the journal's only).</summary>
        private static readonly HashSet<Character> holdAnnounced = new HashSet<Character>();
        /// <summary>Each player's last hold end since he went down: when and why (a restart waits; cleared once he is up).</summary>
        private static readonly Dictionary<Character, (double At, string Why)> holdEnded = new Dictionary<Character, (double, string)>();
        /// <summary>
        /// 2.22.10.1 review round 2 (round-r2-1): an end that may be followed by a restart ("noworker", "notsavable") waiting for
        /// its chat line: sent once <see cref="HoldRestartWait"/> s passed with no restart, dropped on a restart or once he is up.
        /// Review round 7 (round-r7-1): "up" after a said start waits too (a bounce); Quiet is since when he is up or vanilla's
        /// clock is stopped (NaN: down on it), and the entry goes only once that lasted <see cref="HoldRestartWait"/> s.
        /// </summary>
        private static readonly Dictionary<Character, (double At, string End, double Quiet)> holdEndPending = new Dictionary<Character, (double, string, double)>();
        /// <summary>
        /// 2.22.10.1 review round 6 (round-r6-2): since when each player with a hold end or a said start is up again; his
        /// entries go only once he has stayed up <see cref="HoldRestartWait"/> s (vanilla's IsUnconscious is a plain
        /// vitality &lt;= 0, so treatment can lift him over 0 and let him fall again every few seconds).
        /// </summary>
        private static readonly Dictionary<Character, double> holdUp = new Dictionary<Character, double>();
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
                // (round-r3-2): his death waits too while another player is down and may be held next.
                string chat = EndLine(end, left);
                bool restartable = end == "noworker" || end == "notsavable" || (end == "dead" && OtherDown(server, patient));
                if (chat != null && restartable) { holdEndPending[patient] = (now, end, double.NaN); }
                // Review round 7 (round-r7-1): "up" may be a bounce (treatment lifts him just over 0, he falls again): with
                // his start said, a fall within HoldRestartWait s that is not held again still gets an end line.
                bool bounce = end == "up" && holdAnnounced.Contains(patient);
                if (bounce) { holdEndPending[patient] = (now, "up", now); }
                Said($"回合鐘：{patient.Name} 不再延長（{why}；共延長 {holdUsed:0} 秒；原版剩 {left:0} 秒）{(chat != null && restartable ? $"；聊天室 {HoldRestartWait:0} 秒內沒再延長才說" : bounce ? $"；{HoldRestartWait:0} 秒內又倒下、沒再延長時聊天室說回合要結束" : "")}",
                    restartable ? null : chat);
                // Review round 3 (round-r3-1): the chat said the round ends: a restart says its start again. Review round 4
                // (round-r4-2): so after "stopped" or "gone": vanilla's clock was reset and says its 120 s line again on restart.
                // Review round 6 (round-r6-1): the end line and a stopped clock are about the round, not this player: any
                // player's next hold says its start again.
                if ((chat != null && !restartable) || end == "stopped") { holdAnnounced.Clear(); }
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
        /// 2.22.10.1 review round 2 (round-r2-1): the held-back end lines whose <see cref="HoldRestartWait"/> s passed with no
        /// restart go to the chat (with the time left now); dropped when he is held again, up, dead or gone, or vanilla's clock stopped.
        /// Review round 3: dropped while any hold runs (correct-r3-4, round-r3-2: another player's), a death's line only by a
        /// hold or the clock (he is dead by then); once one is said, the next hold says its start again (round-r3-1; review
        /// round 6, round-r6-1: anyone's, the line is about the round). Review
        /// round 4 (round-r4-1): a waiting "noworker" or "notsavable" line whose player died meanwhile becomes his death's line
        /// (waiting on while another player is down, else said now), so the round never ends after only the start line.
        /// Review round 7 (round-r7-1): an entry is not dropped by his getting up or the clock stopping until that lasted
        /// <see cref="HoldRestartWait"/> s (the bounce r6-2 debounces for the start); an "up" end after a said start waits the
        /// same way, and once he is down again with no restart for that long its line is said (<see cref="Unheld"/>).
        /// </summary>
        private static void SayPendingEnds(double now, GameServer server, bool running)
        {
            if (holdEndPending.Count == 0) { return; }
            foreach (var pair in holdEndPending.ToList())
            {
                var p = pair.Key;
                var (at, kind, quiet) = pair.Value;
                bool dead = kind == "dead";
                if (holdFor != null || server == null || (dead && !running))
                {
                    holdEndPending.Remove(p);
                    continue;
                }
                if (!dead && (p.Removed || p.IsDead))
                {
                    if (OtherDown(server, p))
                    {
                        holdEndPending[p] = (now, "dead", double.NaN);
                        continue;
                    }
                    holdEndPending.Remove(p);
                    float gone = server.EndRoundTimeRemaining;
                    Said($"回合鐘：{p.Name} 過世了（原本等著說「{kind}」）→ 聊天室說回合要結束（原版剩 {gone:0} 秒）", EndLine("dead", gone));
                    holdAnnounced.Clear();
                    continue;
                }
                if (!dead && !Downed(server, p))
                {
                    holdEndPending.Remove(p);
                    continue;
                }
                // Review round 7 (round-r7-1): up again or vanilla's clock stopped (it resets as soon as he is up) is dropped
                // only once it lasted HoldRestartWait s; until then he may fall again, and the wait runs from that fall.
                if (!dead && (!p.IsIncapacitated || !running))
                {
                    if (double.IsNaN(quiet)) { quiet = now; }
                    if (now - quiet >= HoldRestartWait) { holdEndPending.Remove(p); }
                    else { holdEndPending[p] = (now, "up", quiet); }
                    continue;
                }
                if (!double.IsNaN(quiet)) { holdEndPending[p] = (at, kind, double.NaN); }
                if (now - at < HoldRestartWait) { continue; }
                holdEndPending.Remove(p);
                string end = kind == "up" ? Unheld(p) : kind;
                float left = server.EndRoundTimeRemaining;
                Said($"回合鐘：{p.Name} {HoldRestartWait:0} 秒內沒再延長（{end}）→ 聊天室說回合要結束（原版剩 {left:0} 秒）", EndLine(end, left));
                holdAnnounced.Clear();
            }
        }

        /// <summary>
        /// Review round 7 (round-r7-1): why a player who got up and fell again was not held again, for his end line: the
        /// switches, the budget, nobody working on him, else past saving.
        /// </summary>
        private static string Unheld(Character p) =>
            !(Config.Enabled && Fixes.CareHoldRound.On && Fixes.CareRoundClock.On && Settings.Enabled) ? "off"
            : HoldMax - holdUsed < HoldLeast ? "cap"
            : Worker(p) == null ? "noworker" : "notsavable";

        /// <summary>
        /// Review round 3 (round-r3-2): another connected player, not in free cam, is down but alive on vanilla's clock: a hold
        /// may start for him next, so an end line now could be contradicted.
        /// </summary>
        private static bool OtherDown(GameServer server, Character patient)
        {
            if (server == null) { return false; }
            foreach (var client in server.ConnectedClients)
            {
                var c = client.Character;
                if (c != null && c != patient && !client.UsingFreeCam && !c.IsDead && c.IsIncapacitated && !double.IsInfinity(RoundLeft(c))) { return true; }
            }
            return false;
        }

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

        /// <summary>A rescue is under way that the forecast doesn't count: a bot of ours does CPR on him (or holds him), or his Treat lease holder is beside him.</summary>
        private static bool Rescued(Character p) =>
            (p.SelectedBy is Character cpr && Working(cpr)) ||
            (Leases.Holder(Patients.TreatKey(p))?.Bot is Character holder && Working(holder) && holder.CurrentHull != null && holder.CurrentHull == p.CurrentHull);

        /// <summary>A managed bot of our team, alive, able and at home.</summary>
        private static bool Working(Character bot) =>
            Config.IsManagedBot(bot) && Sides.IsCrew(bot) && !bot.IsDead && !bot.IsIncapacitated && HomeScope.IsAtHome(bot);

        /// <summary>The journal line ("[CWP 急救] 回合鐘：…", a key line) and (when <paramref name="chat"/> isn't null) the chat line to everyone.</summary>
        private static void Said(string line, string chat)
        {
            Journal.Note("急救", line, always: true);
            if (chat != null) { GameMain.Server?.SendChatMessage(chat, ChatMessageType.Server); }
        }

        /// <summary>The chat line for the hold's end (none when he got up, left or vanilla's clock stopped: nothing ends then).</summary>
        private static string EndLine(string end, float left)
        {
            string s = $"{left:0}";
            return end switch
            {
                // Review round 3 (round-r3-4): a respawn may stop vanilla's clock before then, so "at most".
                "dead" => Lines.Get("care.roundhold.end.dead", "回合不再延長（過世了），最多約 [left] 秒後結束。", ("left", s)),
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
