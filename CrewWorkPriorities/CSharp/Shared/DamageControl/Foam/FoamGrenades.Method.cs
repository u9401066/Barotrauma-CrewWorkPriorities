// contract 2.22.8 C0 (SPEC-2.22.8 §3.1 F3, §3.9 W1, §4.3); body K1. The foam grenade as a second method of another offer:
// the Seal appraisal (K4) asks whether this bot can foam the gap and how long it takes (fetch, walk, arm) and keeps the faster
// method; the Seal lease's foam executor is WeldReach.MakeFoam, whose runs register here (BoardRunStarted/Stopped). K1's own
// SealAct and the always-false fire overload were removed in the 2.22.8 review (governance-8, Art. 14). The 2.20.1 errand (errand 11, FoamGrenades.Update) runs only
// while the Seal duty isn't on the board with <BoardFixes weldboard> (read at round start).
// Fire: no method (foam is not a fire method, D-8.34). Vanilla's foam grenade (Content/Items/Jobgear/Mechanic/mechanic_talent_items.xml :280-326, fixfoamgrenade)
// is a Throwable whose OnBroken effects are two Explosions (force 0.5; structuredamage -200: it repairs walls) and fixfoam
// particles (Particles/ParticlePrefabs.xml :4902, no extinguishing); a FireSource is put out only by a RepairTool's
// ExtinguishAmount (RepairTool.Use, ds_all.cs 243615 @ v1.15.40.0) and by water (Hull.HullWaterExtinguish, ds 143231/143443;
// Hull.Extinguish ds 54721 has no caller there). No installed mod's grenade has extinguishamount (only RepairTools do).
// Ref R104 (the fire part, idea only) and R107 (this evidence: vanilla content and ds lines, API facts).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K1): foam as a method of another offer.</summary>
    internal static partial class FoamGrenades
    {
        /// <summary>APPROX: seconds from reaching the breach to the grenade armed and dropped (its fuse; the foam then lasts 3 s).</summary>
        private const float ArmSeconds = 3f;
        /// <summary>The stored grenades are listed again this often (seconds).</summary>
        private const double StoredRefresh = 1.0;

        /// <summary>&lt;BoardFixes weldboard&gt; as read at round start (null: not read yet this round).</summary>
        private static ref bool? weldLatch => ref Mine.weldLatch;
        /// <summary>The board's foam runs (a Seal lease's foam method) by bot.</summary>
        private static Dictionary<Character, AIObjectiveFoamGrenade> boardRuns => Mine.boardRuns;
        /// <summary>The fresh grenades aboard that nobody carries (refreshed once a second when asked).</summary>
        private static List<Item> stored => Mine.stored;
        /// <summary>When <see cref="stored"/> was last listed.</summary>
        private static ref double storedNext => ref Mine.storedNext;

        /// <summary>Errand 11 claims made this round while &lt;BoardFixes weldboard&gt; was on (the Seal duty off the board then).</summary>
        internal static int ErrandsWhileWeldBoard { get => Mine.ErrandsWhileWeldBoard; private set => Mine.ErrandsWhileWeldBoard = value; }

        /// <summary>&lt;BoardFixes weldboard&gt; for this round (latched at round start; 2.22.9: no legacy round any more).</summary>
        internal static bool WeldBoardRound => weldLatch ??= Fixes.WeldBoard.On;

        /// <summary>
        /// The 2.20.1 errand picks its own bot (errand 11): weldboard off this round, or the Seal duty not on the board (the
        /// damage board or its actuator off), so a crisis never loses its foam.
        /// </summary>
        internal static bool ErrandPicks => !WeldBoardRound || !Dispatch.BoardDecides;

        /// <summary>
        /// The bot can seal <paramref name="breach"/> with a foam grenade in <paramref name="seconds"/> (fetch, walk, arm): the
        /// feature on, a crisis (the precious rule), the foam rules (a cluster of <see cref="Settings.MinBreaches"/> within
        /// <see cref="Settings.Radius"/>, or the breach asked for by WeldReach), a dry room at the breach, no grenade lately
        /// within range, no other grenade on its way, a grenade carried or one stored aboard (not from our station), within
        /// reach of the bot.
        /// </summary>
        internal static bool Method(Character bot, Gap breach, out float seconds)
        {
            seconds = float.PositiveInfinity;
            if (bot == null || breach == null || breach.Removed || !ShipFacts.IsLeak(breach) || !bot.IsBot || !Config.IsManagedBot(bot)) { return false; }
            if (!Config.Enabled || !Settings.Enabled || !Precious.Allowed || FoamedNear(breach.WorldPosition)) { return false; }
            if (OtherRun(bot) || (requested != breach && Count(breach.WorldPosition, latest) < Settings.MinBreaches)) { return false; }
            var site = DryRoom(breach);
            if (site == null || bot.CurrentHull == null || !WorldState.IsAvailable(bot) || !HomeScope.IsAtHome(bot)) { return false; }
            if (Vector2.Distance(bot.WorldPosition, breach.WorldPosition) > MaxDistance) { return false; }
            float walk;
            if (bot.Inventory?.FindItem(FreshGrenade, true) != null) { walk = HullChart.Seconds(bot, site, running: true, out _); }
            else
            {
                // The sub's stored grenades are for a bot aboard: from our station vanilla would look in the station (2.20.6).
                if (HomeScope.InStation(bot)) { return false; }
                walk = FetchSeconds(bot, site);
            }
            if (float.IsNaN(walk) || float.IsInfinity(walk)) { return false; }
            seconds = Math.Max(0f, walk) + ArmSeconds;
            return true;
        }

        /// <summary>
        /// 2.22.8 (integrator, ARCHITECTURE 2.22.8 seal): a Seal lease's foam run made by WeldReach.MakeFoam is one of the board's runs (one
        /// grenade on its way at a time, <see cref="OtherRun"/>).
        /// </summary>
        internal static void BoardRunStarted(Character bot, AIObjectiveFoamGrenade run)
        {
            if (bot != null && run != null) { boardRuns[bot] = run; }
        }

        /// <summary>A board foam run stopped: an armed grenade's drop is remembered (cooldown, the request answered).</summary>
        internal static void BoardRunStopped(Character bot, AIObjectiveFoamGrenade run)
        {
            if (bot != null && boardRuns.TryGetValue(bot, out var mine) && mine == run) { boardRuns.Remove(bot); }
            if (run == null || !run.Armed) { return; }
            recent.Add((run.DropPosition, GameClock.Now));
            if (requested == run.Target) { requested = null; }
            failures = 0;
        }

        /// <summary>Another bot's grenade is on its way (the errand's, or a board run): one at a time.</summary>
        private static bool OtherRun(Character bot)
        {
            if (job != null && job.Bot != bot && !job.Objective.Armed) { return true; }
            foreach (var pair in boardRuns)
            {
                if (pair.Key != bot && !pair.Value.Armed && !pair.Value.Abandon && !pair.Value.IsCompleted) { return true; }
            }
            return false;
        }

        /// <summary>A board foam run is on its way to this breach.</summary>
        private static bool BoardBusy(Gap gap)
        {
            foreach (var pair in boardRuns)
            {
                if (pair.Value.Target == gap && !pair.Value.Armed && !pair.Value.Abandon && !pair.Value.IsCompleted) { return true; }
            }
            return false;
        }

        /// <summary>The dry room at the breach (where the bot stands to drop it; null: none).</summary>
        private static Hull DryRoom(Gap gap)
        {
            foreach (var e in gap.linkedTo)
            {
                if (e is Hull h && !h.IsWetRoom) { return h; }
            }
            return null;
        }

        /// <summary>Seconds to the nearest stored grenade (by the straight detour) and on to <paramref name="site"/> (+infinity: none).</summary>
        private static float FetchSeconds(Character bot, Hull site)
        {
            ListStored();
            Item best = null;
            float bestDetour = float.MaxValue;
            foreach (var item in stored)
            {
                if (item.Removed || item.CurrentHull == null || !FreshGrenade(item)) { continue; }
                float detour = Vector2.Distance(bot.WorldPosition, item.WorldPosition) + Vector2.Distance(item.WorldPosition, site.WorldPosition);
                if (detour < bestDetour) { best = item; bestDetour = detour; }
            }
            if (best == null) { return float.PositiveInfinity; }
            return HullChart.Seconds(bot, best.CurrentHull, running: true, out _) + HullChart.Seconds(best.CurrentHull, site);
        }

        /// <summary>The stored fresh grenades aboard (<see cref="GrenadeStored"/>'s walk), listed at most once a second.</summary>
        private static void ListStored()
        {
            double now = GameClock.Now;
            if (!Cadence.Due(ref storedNext, now, StoredRefresh)) { return; }
            stored.Clear();
            GrenadeStored(stored);
        }

        /// <summary>The method's memory forgotten (round start).</summary>
        private static void ResetMethod()
        {
            weldLatch = null;
            boardRuns.Clear();
            stored.Clear();
            storedNext = 0.0;
            ErrandsWhileWeldBoard = 0;
        }
    }
}
