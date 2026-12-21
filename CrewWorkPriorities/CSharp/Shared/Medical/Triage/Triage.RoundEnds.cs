using Barotrauma;
using System.Collections.Generic;
using System.Linq;
#if SERVER
using Barotrauma.Networking;
#endif

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.10.1: the round hold's end lines (split from Triage.Round.cs at review round 8): the held-back lines that wait for
    /// no restart, why a player who fell again was not held, whether another player is down on vanilla's clock, whether
    /// vanilla says its own line again, and the chat line for each end. Server only.
    /// </summary>
    internal static partial class Triage
    {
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
        /// Review round 8 (round-r8-1): his leaving while another player is down on the clock is said as "gone", waiting as a
        /// death does (free cam stops vanilla's clock for everyone, so that entry is dropped at the next tick); a waiting line
        /// of his that the clock still runs on becomes that line instead of going. Review round 9 (round-r9-1): a waiting line
        /// that becomes "dead" or "gone" keeps its start time (a restarted wait came after vanilla's end); round-r9-2: a
        /// "gone" whose player is back (vanilla hands a reconnecting client his character) and down is an "up" again, said
        /// with the live reason (<see cref="Unheld"/>) or dropped as an "up" is.
        /// </summary>
        private static void SayPendingEnds(double now, GameServer server, bool running)
        {
            if (holdEndPending.Count == 0) { return; }
            foreach (var pair in holdEndPending.ToList())
            {
                var p = pair.Key;
                var (at, kind, quiet) = pair.Value;
                // Review round 9 (round-r9-2): he came back and is in his character again: not gone, the live reason is said.
                if (kind == "gone" && server != null && !p.Removed && !p.IsDead && Downed(server, p))
                {
                    kind = "up";
                    holdEndPending[p] = (at, kind, quiet);
                }
                // A death or a leave: final for him, dropped only by a hold or the clock stopping.
                bool dead = kind == "dead" || kind == "gone";
                if (holdFor != null || server == null || (dead && !running))
                {
                    holdEndPending.Remove(p);
                    continue;
                }
                if (!dead && (p.Removed || p.IsDead))
                {
                    if (OtherDown(server, p))
                    {
                        // Review round 9 (round-r9-1): the wait keeps its start; a fresh 30 s came after vanilla's end.
                        holdEndPending[p] = (at, "dead", double.NaN);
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
                    // Review round 8 (round-r8-1): left while down on the clock, another player down: vanilla keeps counting.
                    if (double.IsNaN(quiet) && running && OtherDown(server, p)) { holdEndPending[p] = (at, "gone", double.NaN); }
                    else { holdEndPending.Remove(p); }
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

        /// <summary>
        /// Review round 8 (round-r8-2): vanilla says its own chat line again when its clock restarts from 0: the branch where
        /// nobody can respawn (CrewDeadNoRespawns), which comes after Permadeath and AutoRestart (VANILLA-NOTES, Ref R152).
        /// </summary>
        private static bool VanillaRepeats(GameServer server) =>
            server != null && server.ServerSettings.RespawnMode != RespawnMode.Permadeath && !server.ServerSettings.AutoRestart &&
            (server.RespawnManager == null || (!server.RespawnManager.CanRespawnAgain(CharacterTeamType.Team1) && !server.RespawnManager.CanRespawnAgain(CharacterTeamType.Team2)));

        /// <summary>
        /// The chat line for the hold's end (none when he got up or vanilla's clock stopped: nothing ends then). Review round 8
        /// (round-r8-1): "gone" (he left) is said only while another player is down on the clock; alone, nothing ends either.
        /// </summary>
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
                "gone" => Lines.Get("care.roundhold.end.gone", "回合不再延長（離線了），約 [left] 秒後結束。", ("left", s)),
                _ => null,
            };
        }
#endif
    }
}
