// 2.22.0 P4 (A2, decision D2; <ShipFixes ascend ascendat ascendflood>). Called by P1's 航行 adapter's Respond stage once a
// second (DomainHost); HelmWatch.Update ends an ascend the stage stopped calling (AscendWatchdog). The helm itself is written in
// HelmWatch.AscendHelm.cs. Vanilla evidence (Steering, Pump, AIObjectiveManager, 1.15.40.0) is in the summary of AscendStage.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 上浮 (2.22.0 A2): nobody human at the helm, the sub too heavy and sinking (DamageControl.CrushClock finite) and either
    /// its crush clock under &lt;ShipFixes ascendat&gt; or more than ascendflood of the dry rooms under water: the autopilot is
    /// set to keep a position above the sub, which empties the ballast (vanilla's steering sends velocity_y_out to the
    /// ballast pumps). A player at the helm takes it back at once (said once), and CWP doesn't write the helm again until
    /// the player has been away for <see cref="PlayerTouch.Window"/> seconds; a bot under a player's steer order blocks it
    /// (the order always wins). Not sinking for <see cref="AscendSettle"/> seconds: back to HelmWatch's hold at the current
    /// position. The start and the hand-back go on the radio once per sinking episode (decision D7: sinking is radio news).
    /// </summary>
    internal static partial class HelmWatch
    {
        /// <summary>Not sinking for this long ends the ascend (seconds), once the sub is no longer too heavy.</summary>
        private const double AscendSettle = 5.0;
        /// <summary>
        /// Still too heavy (DamageControl.BuoyancyClock 0): not sinking for this long ends the ascend. A heavy sub that rises
        /// or hovers with its ballast emptied would sink again under the hold (the autopilot fills the ballast to stop an
        /// overshoot), and the two would take turns every few seconds.
        /// </summary>
        private const double AscendSettleHeavy = 60.0;
        /// <summary>After the ascend ended by settling, only a short crush clock starts it again within this long (seconds; the flooded share alone doesn't).</summary>
        private const double RestartGap = 60.0;
        /// <summary>The Respond stage stopped calling for this long: the ascend ends (the host took the cell out, or the domain list lost it).</summary>
        private const double AscendStale = 3.0;
        /// <summary>A sinking episode (each radio line once) ends after this long without the sub sinking too heavy (seconds).</summary>
        private const double EpisodeGap = 60.0;

        /// <summary>The autopilot is being held above the sub by the ascend.</summary>
        private static ref bool ascending => ref Mine.ascending;
        /// <summary>When the ascend started (game seconds).</summary>
        private static ref double ascendSince => ref Mine.ascendSince;
        /// <summary>Since when the sub hasn't been sinking too heavy during the ascend (NaN: it still is).</summary>
        private static ref double notSinkingSince => ref Mine.notSinkingSince;
        /// <summary>When the Respond stage last ran.</summary>
        private static ref double ascendStageAt => ref Mine.ascendStageAt;
        /// <summary>Since when the sub hasn't been sinking too heavy (NaN: it is): the episode's radio lines are said again after <see cref="EpisodeGap"/>.</summary>
        private static ref double episodeQuietSince => ref Mine.episodeQuietSince;
        /// <summary>The helm the ascend writes.</summary>
        private static ref Steering ascendHelm => ref Mine.ascendHelm;
        /// <summary>The position the ascend last wrote (a different one on the helm: someone else changed it).</summary>
        private static ref Vector2 ascendTarget => ref Mine.ascendTarget;
        /// <summary>The episode's lines: the start, the hand-back, the helm without power or broken.</summary>
        private static ref bool startSaid => ref Mine.startSaid;
        private static ref bool handBackSaid => ref Mine.handBackSaid;
        private static ref bool cannotSaid => ref Mine.cannotSaid;
        /// <summary>The "can't ascend" reason last journaled this episode (I1 finds the declared reason in the journal).</summary>
        private static ref string cannotJournaled => ref Mine.cannotJournaled;
        /// <summary>The last time a player was at our helm or touched it (CWP stays off the helm for PlayerTouch.Window after).</summary>
        private static ref double playerLastAt => ref Mine.playerLastAt;
        /// <summary>Why the ascend isn't running right now ("" while it is, or nothing calls for it), for cwp_status and the self check.</summary>
        private static ref string ascendBlock => ref Mine.ascendBlock;
        /// <summary>When the ascend last ended by settling (game seconds).</summary>
        private static ref double settledAt => ref Mine.settledAt;
        /// <summary>The last helm write of the ascend: when, and whether Actuate.May allowed it.</summary>
        private static ref (double At, bool May) lastAscendWrite => ref Mine.lastAscendWrite;

        /// <summary>The ascend holds the autopilot right now (HelmWatch's hold yields to it).</summary>
        internal static bool Ascending => ascending;

        /// <summary>Seconds without sinking that end the ascend (longer while the sub is still too heavy); the self check allows as much.</summary>
        internal static double AscendSettleFor(bool heavy) => heavy ? AscendSettleHeavy : AscendSettle;

        /// <summary>
        /// For the self check: the ascend's state (its helm, since when, the last write and whether Actuate.May allowed it, when
        /// the stage last ran, why it isn't running, since when the sub hasn't been sinking during it).
        /// </summary>
        internal static (bool On, Steering Helm, double Since, double WroteAt, bool WroteMay, double StageAt, string Block, double QuietSince) AscendState =>
            (ascending, ascendHelm, ascendSince, lastAscendWrite.At, lastAscendWrite.May, ascendStageAt, ascendBlock, notSinkingSince);

        /// <summary>
        /// The 航行 domain's Respond cell (2.22.0 A2). Vanilla, 1.15.40.0 (decompiled): Steering.Update returns before sending
        /// any signal without power; with the autopilot on and no velocity_in signal in the last second it runs
        /// UpdateAutoPilot, which with a position to keep lerps TargetVelocity toward GetSteeringVelocity(position, 10) (full
        /// length 100 for a target more than 500 px away), then clamps its length to lerp(100, lerp(0.5, 1, helm skill of a user
        /// at the terminal) × 100, the sub's speed toward the target / 100): 100 while the sub still sinks, 50 without anyone
        /// seated once it rises. Every frame it sends velocity_y_out = lerp((neutral ballast × 100 − 50) × 2, −100 × sign(y),
        /// |y| / 100); a pump's set_targetlevel makes that its target level InverseLerp(−100, 100, v) × 100 (0 % for a full "up")
        /// and set_speed its flow (−100: out); a hijacked pump ignores both. Manual steering moves TargetVelocity toward the
        /// player's steeringInput every frame, so writing TargetVelocity is undone: the ascend uses AutoPilot + MaintainPos +
        /// PosToMaintain. In MP the terminal's ServerEventWrite (sent when UnsentChanges, at most every 0.1 s) carries the
        /// autopilot, its user and the position; the pumps and the sub are the server's and sync themselves. A client at the
        /// terminal (ServerEventRead) sets the user and overwrites the autopilot: the hand-back.
        /// </summary>
        internal static Stage AscendStage(RespondContext c)
        {
            double now = c.Now;
            ascendStageAt = now;
            const string note = "只會原地待命和沒人掌舵時上浮；不閃避、不繼續開（2.23）";
            if (!Fixes.Ascend.On)
            {
                if (ascending) { StopAscend("<ShipFixes ascend> 關掉了", hold: true, now); }
                ascendBlock = "關閉";
                return Stage.Off("<ShipFixes ascend> 關");
            }
            if (!Config.Enabled)
            {
                if (ascending) { StopAscend("CWP 關閉", hold: false, now); }
                ascendBlock = "CWP 關閉";
                return Stage.Partial(note, 0);
            }
            if (!Settings.Enabled)
            {
                // <Helm enabled="false">: CWP keeps off the nav terminal altogether, the ascend included.
                if (ascending) { StopAscend("<Helm enabled> 關掉了", hold: false, now); }
                ascendBlock = "<Helm enabled> 關";
                return Stage.Off("<Helm enabled> 關：不碰駕駛台，也不上浮");
            }
            bool sinking = SealGuard.SinkingHeavy(DamageControl.BuoyancyClock, DamageControl.CrushClock);
            UpdateEpisode(sinking, now);
            AscendStep(c, sinking, now);
            return Stage.Partial(note, ascending ? 1 : 0);
        }

        /// <summary>One second of the ascend: who has the helm, whether it is called for, and the write.</summary>
        private static void AscendStep(RespondContext c, bool sinking, double now)
        {
            var sub = Submarine.MainSub;
            if (sub == null || Level.Loaded == null || WorldState.Docked)
            {
                if (ascending) { StopAscend(WorldState.Docked ? "停靠了" : "不在關卡裡", hold: false, now); }
                ascendBlock = "停靠中或不在關卡裡";
                return;
            }
            // Nothing calls for an ascend unless the sub sinks too heavy: the helm isn't looked up (no item scan) in a calm second.
            if (!ascending && !sinking)
            {
                ascendBlock = "";
                return;
            }
            var helm = AscendHelm(sub, out bool broken);
            var player = helm == null ? null : PlayerSteering(helm, now);
            if (player != null || (helm != null && !Actuate.May(helm.Item, now)))
            {
                playerLastAt = now;
                if (ascending) { HandBack(player ?? PlayerTouch.Who(helm.Item), "玩家在駕駛台", now); }
                ascendBlock = "玩家在駕駛台";
                return;
            }
            if (now - playerLastAt < PlayerTouch.Window)
            {
                ascendBlock = "玩家剛離開駕駛台";
                return;
            }
            if (OrderedHelmsman() is Character ordered)
            {
                if (ascending) { StopAscend($"{ordered.Name} 奉命駕駛（命令優先）", hold: false, now); }
                ascendBlock = $"{ordered.Name} 奉命駕駛";
                return;
            }
            float crush = DamageControl.CrushClock, flooded = FloodShare();
            // Just after an ascend settled, the flooded share alone doesn't start another (hysteresis); a short crush clock does.
            bool recent = !ascending && now - settledAt < RestartGap;
            bool called = sinking && (crush < Fixes.AscendAt.Value || (!recent && flooded > Fixes.AscendFlood.Value));
            if (!ascending && !called)
            {
                ascendBlock = "";
                return;
            }
            if (helm == null || !helm.HasPower)
            {
                if (ascending) { StopAscend(helm == null ? "駕駛台壞了" : "駕駛台沒電", hold: false, now); }
                string why = helm == null ? (broken ? "駕駛台壞了" : "船上沒有駕駛台") : "駕駛台沒電";
                ascendBlock = why;
                if (called) { CannotAscend(c, why, crush, now); }
                return;
            }
            if (ascending && Changed(helm))
            {
                HandBack(null, "有人改了駕駛台的自動駕駛", now);
                playerLastAt = now;
                ascendBlock = "有人改了駕駛台";
                return;
            }
            if (ascending)
            {
                if (sinking) { notSinkingSince = double.NaN; }
                else if (double.IsNaN(notSinkingSince)) { notSinkingSince = now; }
                bool heavy = DamageControl.BuoyancyClock <= 0f;
                double settle = AscendSettleFor(heavy);
                if (!double.IsNaN(notSinkingSince) && now - notSinkingSince >= settle)
                {
                    StopAscend($"已經 {settle:0} 秒沒在下沉{(heavy ? "（還是過重）" : "")}", hold: true, now);
                    settledAt = now;
                    return;
                }
            }
            else
            {
                StartAscend(helm, crush, flooded, now);
            }
            WriteAscend(helm, sub, now);
        }

        /// <summary>The ascend starts: the journal line, and once per episode the radio line.</summary>
        private static void StartAscend(Steering helm, float crush, float flooded, double now)
        {
            ascending = true;
            ascendSince = now;
            ascendHelm = helm;
            notSinkingSince = double.NaN;
            ascendBlock = "";
            string why = $"壓壞時鐘 {DamageControl.Seconds(crush)}{(float.IsNaN(flooded) ? "" : $"、乾艙淹了 {flooded * 100f:0}%")}";
            Journal.Note("掌舵", $"船在下沉，自動駕駛往上開（{helmsman?.Name ?? "沒人"} 掌舵；{why}）（機制：上浮）", always: true);
            if (startSaid) { return; }
            startSaid = true;
            Radio(Lines.Get("ship.ascend.start", "船在下沉，我把船往上開！"), "cwpascend");
        }

        /// <summary>The ascend ends; with <paramref name="hold"/> the autopilot keeps the current position (HelmWatch's hold) instead of the target above.</summary>
        private static void StopAscend(string why, bool hold, double now)
        {
            if (!ascending) { return; }
            ascending = false;
            notSinkingSince = double.NaN;
            var h = ascendHelm;
            if (hold && h != null && !h.Item.Removed && h.HasPower && Actuate.May(h.Item, now))
            {
                holdPos = (h.ControlledSub ?? Submarine.MainSub)?.WorldPosition ?? h.Item.WorldPosition;
                h.AutoPilot = true;
                h.MaintainPos = true;
                h.PosToMaintain = holdPos;
                h.unsentChanges = true;
                holdSet = true;
                Actuate.Wrote(h.Item, "上浮", "停止上浮，改回原地待命", false, now);
            }
            Journal.Note("掌舵", $"停止上浮：{why}{(hold ? " → 自動駕駛改回原地待命" : "")}（上浮了 {now - ascendSince:0} 秒）（機制：上浮）", always: true);
        }

        /// <summary>A player (or someone else) took the helm: CWP lets go at once and says so once per episode.</summary>
        private static void HandBack(Character player, string why, double now)
        {
            ascending = false;
            notSinkingSince = double.NaN;
            Journal.Note("掌舵", $"玩家接手，交還（{player?.Name ?? "不知道是誰"}；{why}；上浮了 {now - ascendSince:0} 秒）（機制：上浮）", always: true);
            if (handBackSaid) { return; }
            handBackSaid = true;
            string who = player?.DisplayName ?? "";
            Radio(who.Length > 0
                ? Lines.Get("ship.ascend.handback", "[player]，船交給你開了；剛才船在下沉，我在往上開。", ("player", who))
                : Lines.Get("ship.ascend.handback.anyone", "駕駛台交給你了；剛才船在下沉，我在往上開。"), "cwpascendoff");
        }

        /// <summary>The helm can't take the sub up (no power, broken, none): declared to the ledger and said once per episode (I1).</summary>
        private static void CannotAscend(RespondContext c, string why, float crush, double now)
        {
            var clock = ShipLedger.TrySoonest(StockKind.DepthMargin, knownOnly: true, out var known) ? known
                : new Countdown(new StockId(StockKind.DepthMargin), crush, WorkClass.Ship, Basis.Estimated, $"全船 {DamageControl.Seconds(crush)}後到壓壞深度", hard: true);
            c.CannotCover(clock, $"{why}，沒辦法上浮");
            // The journal line carries the declared reason (I1 looks for it there), so a new reason in the same episode is
            // journaled again; the radio line stays once per episode.
            if (cannotJournaled == why) { return; }
            cannotJournaled = why;
            Journal.Note("掌舵", $"{why}，沒辦法上浮（壓壞時鐘 {DamageControl.Seconds(crush)}）（機制：上浮）", always: true);
            if (cannotSaid) { return; }
            cannotSaid = true;
            Radio(why == "駕駛台沒電" ? Lines.Get("ship.ascend.nopower", "船在下沉，可是駕駛台沒電，沒辦法把船往上開！")
                : why == "駕駛台壞了" ? Lines.Get("ship.ascend.broken", "船在下沉，可是駕駛台壞了，沒辦法把船往上開！")
                : Lines.Get("ship.ascend.nohelm", "船在下沉，可是船上沒有能用的駕駛台，沒辦法把船往上開！"), "cwpascendno");
        }

        /// <summary>Episodes: once the sub has stopped sinking too heavy for <see cref="EpisodeGap"/> seconds, the lines may be said again.</summary>
        private static void UpdateEpisode(bool sinking, double now)
        {
            if (sinking)
            {
                episodeQuietSince = double.NaN;
                return;
            }
            if (double.IsNaN(episodeQuietSince)) { episodeQuietSince = now; }
            if (now - episodeQuietSince >= EpisodeGap) { startSaid = handBackSaid = cannotSaid = false; cannotJournaled = null; }
        }

        /// <summary>From HelmWatch.Update: an ascend whose stage hasn't run for <see cref="AscendStale"/> seconds ends (back to the hold).</summary>
        private static void AscendWatchdog(double now)
        {
            if (ascending && now - ascendStageAt > AscendStale) { StopAscend("全船領域沒有再呼叫上浮", hold: true, now); }
        }

        /// <summary>Round start: no ascend, no episode, no player.</summary>
        private static void ResetAscend()
        {
            ascending = false;
            ascendSince = notSinkingSince = episodeQuietSince = double.NaN;
            ascendStageAt = playerLastAt = settledAt = double.NegativeInfinity;
            ascendHelm = null;
            ascendTarget = Vector2.Zero;
            startSaid = handBackSaid = cannotSaid = false;
            cannotJournaled = null;
            ascendBlock = "";
            lastAscendWrite = (double.NegativeInfinity, true);
            wiredHelms.Clear();
        }
    }
}
