// contract 2.22.8 C0 (SPEC-2.22.8 §3.1 F3, §3.9 W1, §4.3); body K1. The foam grenade as a second method of a Seal offer: the
// appraisal (WeldReach.BoardMethod) asks whether this bot can foam the gap and how long it takes (fetch, walk, arm) and keeps the
// faster way; the lease's executor is WeldReach.MakeFoam, whose runs register here (BoardRunStarted/Stopped). 2.27.0: the only
// way a grenade is sent; the 2.20.1 errand with its own pick (errand 11) is gone. It was the one that looked at a cluster, and it
// had been off since 2.22.8, so an ordinary cluster never got a grenade.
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

        /// <summary>The board's foam runs (a Seal lease's foam method) by bot.</summary>
        private static Dictionary<Character, AIObjectiveFoamGrenade> boardRuns => Mine.boardRuns;
        /// <summary>The fresh grenades aboard that nobody carries (refreshed once a second when asked).</summary>
        private static List<Item> stored => Mine.stored;
        /// <summary>When <see cref="stored"/> was last listed.</summary>
        private static ref double storedNext => ref Mine.storedNext;

        /// <summary>
        /// The bot can seal <paramref name="breach"/> with a foam grenade in <paramref name="seconds"/> (fetch, walk, arm): the
        /// feature on, a crisis (the precious rule), the foam rules (a cluster of <see cref="Settings.MinBreaches"/> within
        /// <see cref="Settings.Radius"/>, or <paramref name="asked"/>: this one breach, which no welder reaches), a dry room at the breach, no grenade lately
        /// within range, no other grenade on its way, a grenade carried or one stored aboard (not from our station), within
        /// reach of the bot.
        /// </summary>
        internal static bool Method(Character bot, Gap breach, bool asked, out float seconds)
        {
            seconds = float.PositiveInfinity;
            if (bot == null || breach == null || breach.Removed || !ShipFacts.IsLeak(breach) || !bot.IsBot || !Config.IsManagedBot(bot)) { return false; }
            if (!Config.Enabled || !Settings.Enabled || !Precious.Allowed || FoamedNear(breach.WorldPosition)) { return false; }
            if (GameClock.Now < nextTry || OtherRun(bot) || (!asked && Count(breach.WorldPosition) < Settings.MinBreaches)) { return false; }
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

        /// <summary>
        /// A board foam run stopped: an armed grenade's drop is remembered (cooldown); one the bot gave up on (locked cabinet, no
        /// path) fails for the next bot too, so nobody tries for a while, longer each time.
        /// </summary>
        internal static void BoardRunStopped(Character bot, AIObjectiveFoamGrenade run)
        {
            if (bot != null && boardRuns.TryGetValue(bot, out var mine) && mine == run) { boardRuns.Remove(bot); }
            if (run == null) { return; }
            double now = GameClock.Now;
            if (run.Armed)
            {
                recent.Add((run.DropPosition, now));
                failures = 0;
            }
            else if (run.Abandon && DamageControl.Level >= 2 && ShipFacts.IsBreach(run.Target)) { nextTry = now + FailCooldown * Math.Min(++failures, 4); }
        }

        /// <summary>A run not armed, given up or done yet.</summary>
        internal static bool OnItsWay(AIObjectiveFoamGrenade run) => run != null && !run.Armed && !run.Abandon && !run.IsCompleted;

        /// <summary>Another bot's grenade is on its way: one at a time.</summary>
        private static bool OtherRun(Character bot)
        {
            foreach (var pair in boardRuns)
            {
                if (pair.Key != bot && OnItsWay(pair.Value)) { return true; }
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
    }
}
