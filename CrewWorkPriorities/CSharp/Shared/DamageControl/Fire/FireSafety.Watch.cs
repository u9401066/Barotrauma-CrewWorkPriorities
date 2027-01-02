using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fire safety's watch between re-ranks. Live run 128 (escape): the bots were burned before they set off, by up to 1.2 s.
    /// A new flame waited for the fire list's next refresh (0.2 s), a bot near a fire was re-ranked every 17 frames, a bot
    /// already in a flame's reach waited the whole exposure allowance (meant for walking past), and vanilla's finding safety
    /// ran bots into a flame the early look didn't see coming (it looked only where the bot stood). Now a managed bot in a
    /// burning room is looked at 20 times a second (<see cref="WatchPeriod"/>) and re-ranked on the next frame when it has to
    /// leave (vanilla's own SortTimer = 0, as AIObjectiveCombat does); the re-rank starts the escape and makes it current in
    /// that same sort. Standing or stopping in the flames, it leaves at once; run into a flame it won't get through within
    /// the allowance, it is taken out before it enters (<see cref="LeaveBefore"/>).
    /// </summary>
    internal static partial class FireSafety
    {
        /// <summary>
        /// 2.22.2 M4 (SPEC-2.22.2 §4 M4): the one postfix of HumanAIController.Update(float) ("BotFrame"). Three modules
        /// patched it at the same priority; Harmony ran them in registration order (FireSafety, LevelDangers, Doorways:
        /// inspect.ps1 registry order of the base), and so do these calls, each in its own try.
        /// </summary>
        public static void BotUpdatePostfix(HumanAIController __instance)
        {
            // 2.22.2 review (spec-10, SPEC C1/M2): sampled timing of the per-frame, per-bot patch.
            long sampled = Perf.SampleBegin(BotFrameSlot);
            // A short dodge yields to all three safety writers below, including fire and doorway avoidance.
            try { CloseCombat.ClearLanePostfix(__instance); }
            catch (Exception e) { ModLog.Error("CloseCombat.ClearLane", e); }
            try { WatchBot(__instance); }
            catch (Exception e) { ModLog.Error("FireSafety.BotUpdate", e); }
            try { LevelDangers.SteerPostfix(__instance); }
            catch (Exception e) { ModLog.Error("LevelDangers.Steer", e); }
            try { Doorways.BotUpdatePostfix(__instance); }
            catch (Exception e) { ModLog.Error("Doorways.BotUpdate", e); }
            Perf.SampleEnd(BotFrameSlot, sampled);
        }

        /// <summary>The bot frame patch's sampled time (cwp_perf, the round's perf line).</summary>
        private static readonly Perf.Slot BotFrameSlot = Perf.Sampled("每幀（補丁，抽樣）");

        /// <summary>A bot in a burning room is looked at this often (seconds) between re-ranks.</summary>
        internal const double WatchPeriod = 0.05;
        /// <summary>A bot not yet in the flames is taken out once their reach will get to it within this many seconds (a re-rank and turning round).</summary>
        private const float EarlyLook = ReactTime + SortPeriod;

        /// <summary>
        /// Every frame, after vanilla has set a bot's next re-rank up to a second away: a managed bot that has to leave the
        /// flames now (<see cref="Watch"/>) is re-ranked on the next frame; one near a flame's reach (from the first frame it
        /// gets there) or being taken out is re-ranked every <see cref="SortPeriod"/>, as vanilla's own combat does
        /// (AIObjectiveCombat sets SortTimer to 0).
        /// </summary>
        private static void WatchBot(HumanAIController __instance)
        {
            if (!On || (leaving.Count == 0 && Fires().Count == 0)) { return; }
            try
            {
                var c = __instance.Character;
                if (c == null || c.IsDead) { return; }
                if (__instance.SortTimer > 0f && Watch(c, __instance))
                {
                    __instance.SortTimer = 0f;
                    return;
                }
                if (__instance.SortTimer <= SortPeriod) { return; }
                if ((leaving.Contains(c) || NearFire(c)) && Config.IsManagedBot(c)) { __instance.SortTimer = SortPeriod; }
            }
            catch (Exception e) { ModLog.Error("HumanAIController.Update (fire)", e); }
        }

        /// <summary>A new flame (not vanilla's damage-only dummy) drops the fire list's cache: the watch sees it on the next frame.</summary>
        public static void AddFireSourcePostfix(FireSource fireSource)
        {
            if (fireSource is not DummyFireSource) { firesAt = double.NegativeInfinity; }
        }

        /// <summary>Time to look again: <see cref="WatchPeriod"/> since the last look, and a forced re-rank at most every <see cref="SortPeriod"/>. Checked by cwp:selftest.</summary>
        internal static bool WatchDue(double now, double watchedAt, double forcedAt) => now - watchedAt >= WatchPeriod && now - forcedAt >= SortPeriod;

        /// <summary>A managed bot in a burning room (or one a fire next door reaches into), not yet leaving, has to leave now (<see cref="LeaveNow"/>).</summary>
        private static bool Watch(Character c, HumanAIController ai)
        {
            if (c.CurrentHull is not Hull hull || (hull.FireSources.Count == 0 && !reachedRooms.Contains(hull)) || leaving.Contains(c) || c.IsIncapacitated || !Config.IsManagedBot(c)) { return false; }
            var s = StateOf(c);
            double now = GameClock.Now;
            if (s.Escape != null || !WatchDue(now, s.WatchedAt, s.ForcedAt)) { return false; }
            s.WatchedAt = now;
            if (!LeaveNow(c, s, ai.ObjectiveManager, now)) { return false; }
            s.ForcedAt = now;
            return true;
        }

        /// <summary>
        /// What <see cref="Tick"/> would decide right now, without the burns (those wait for the re-rank): cornered out of the
        /// flames, or in them past the allowance or staying there.
        /// </summary>
        private static bool LeaveNow(Character c, State s, AIObjectiveManager manager, double now)
        {
            if (!Exposed(c)) { return Cornered(c, s, manager, now, out _, out _); }
            double since = double.IsNaN(s.Since) ? now : s.Since;
            float allowed = Allowed(s, now);
            return now - since > allowed || Stays(c, s, manager, now, allowed - (float)(now - since), out _);
        }

        /// <summary>
        /// Not in the flames yet, but in a burning room whose flames, growing as vanilla grows them, reach where the bot
        /// stands within <see cref="EarlyLook"/>, or reach it on its way (vanilla's finding safety running it toward one it
        /// won't get through within <see cref="Settings.Exposure"/>): it walks out now instead of being burned for the
        /// exposure time first (live run 127: three flames set a 688 px room ablaze within 5 s; live run 128: finding safety
        /// ran the bots into the flames before the early look saw them coming). Errands keep their stand (their go-to may stop
        /// short of the flame; inside, <see cref="Stays"/> takes over). Not a fire-fighter (vanilla leaves fire out of its
        /// safety, it stands clear by the standoff), nor the reactor's hand on its allowed trip.
        /// </summary>
        private static bool Cornered(Character c, State s, AIObjectiveManager manager, double now, out string why, out string kind)
        {
            why = kind = null;
            if (c.CurrentHull is not Hull hull || hull.FireSources.Count == 0 || now < s.AllowedUntil || IgnoresFire(manager)) { return false; }
            float vx = manager.CurrentObjective is AIObjectiveFindSafety && !c.IsClimbing ? Velocity(c) : 0f;
            if (!LeaveBefore(c.WorldPosition.X, vx, hull.WorldRect.X, hull.WorldRect.Right, EarlyLook, Settings.Exposure, InReach(c, hull), out float tIn)) { return false; }
            bool pushed = vx != 0f && !InReachLater(c.WorldPosition, hull, 0f, EarlyLook);
            kind = pushed ? "原版找安全處往火裡帶" : "預測";
            why = pushed
                ? $"原版找安全處正把它往火裡帶（{tIn:0.00} 秒後進火焰範圍、{Settings.Exposure:0.#} 秒內穿不過去）→ 改由 CWP 帶出去"
                : $"所在的 {Storage.HullName(hull)} 火在變大，{EarlyLook:0.00} 秒內就燒到這裡 → 先退出";
            return true;
        }

        /// <summary>
        /// In the flames and, going on as now (its speed along the floor, clamped at the walls), still in them when its
        /// allowance (<paramref name="remaining"/>) runs out: the allowance is for walking past, not for standing or stopping
        /// in them. Not on a ladder, on an allowed trip (spraying, the reactor's controls, a blast escape's crossing), nor a
        /// fire-fighter.
        /// </summary>
        private static bool Stays(Character c, State s, AIObjectiveManager manager, double now, float remaining, out float rest)
        {
            rest = Math.Max(0f, remaining);
            if (c.IsClimbing || now < s.AllowedUntil || IgnoresFire(manager) || c.CurrentHull is not Hull hull) { return false; }
            return LeaveBefore(c.WorldPosition.X, Velocity(c), hull.WorldRect.X, hull.WorldRect.Right, 0f, rest, InReach(c, hull), out _);
        }

        /// <summary>
        /// Leave before the flames get the bot: going on at <paramref name="vx"/> px/s from <paramref name="x"/> (clamped to
        /// the room), it gets into their reach within <paramref name="horizon"/> seconds (<paramref name="tIn"/>) and is still
        /// in it <paramref name="allowance"/> seconds after that. <paramref name="inReach"/>(x, t): in the reach of the flames
        /// grown t seconds. Standing still, only whether the reach gets to it within the horizon (they only grow). Checked by
        /// cwp:selftest.
        /// </summary>
        internal static bool LeaveBefore(float x, float vx, float left, float right, float horizon, float allowance, Func<float, float, bool> inReach, out float tIn)
        {
            tIn = float.NaN;
            if (vx == 0f)
            {
                if (!inReach(x, horizon)) { return false; }
                tIn = horizon;
                return true;
            }
            for (float t = 0f; t <= horizon + 0.0001f; t += 1f / 30f)
            {
                if (!inReach(MathHelper.Clamp(x + vx * t, left, right), t)) { continue; }
                tIn = t;
                float end = t + Math.Max(0f, allowance);
                return inReach(MathHelper.Clamp(x + vx * end, left, right), end);
            }
            return false;
        }

        /// <summary>The bot's speed along the floor (px/s, + to the right).</summary>
        private static float Velocity(Character c) => ConvertUnits.ToDisplayUnits(c.AnimController.Collider?.LinearVelocity.X ?? 0f);

        /// <summary>In the reach of this room's (and its neighbours') flames grown t seconds, at x on the bot's height.</summary>
        private static Func<float, float, bool> InReach(Character c, Hull hull)
        {
            float y = c.WorldPosition.Y;
            return (px, t) => InReachLater(new Vector2(px, y), hull, 0f, t);
        }
    }
}
