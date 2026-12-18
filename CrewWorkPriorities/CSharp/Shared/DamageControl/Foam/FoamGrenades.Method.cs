// contract 2.22.8 C0 (SPEC-2.22.8 §3.1 F3, §3.9 W1, §4.3); body K1. The foam grenade as a second method of another offer:
// the Seal appraisal (K4) asks whether this bot can foam the gap and how long it takes (fetch, walk, arm) and keeps the faster
// method; SealAct is the Seal lease's actuation for that method. The 2.20.1 errand (errand 11, FoamGrenades.Update) runs only
// while the Seal duty isn't on the board with <BoardFixes weldboard> (read at round start).
// Fire: no method. Vanilla's foam grenade (Content/Items/Jobgear/Mechanic/mechanic_talent_items.xml :280-326, fixfoamgrenade)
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
        private static bool? weldLatch;
        /// <summary>The board's foam runs (a Seal lease's foam method) by bot.</summary>
        private static readonly Dictionary<Character, AIObjectiveFoamGrenade> boardRuns = new Dictionary<Character, AIObjectiveFoamGrenade>();
        /// <summary>The fresh grenades aboard that nobody carries (refreshed once a second when asked).</summary>
        private static readonly List<Item> stored = new List<Item>();
        /// <summary>When <see cref="stored"/> was last listed.</summary>
        private static double storedNext;

        /// <summary>Errand 11 claims made this round while &lt;BoardFixes weldboard&gt; was on (the Seal duty off the board then).</summary>
        internal static int ErrandsWhileWeldBoard { get; private set; }

        /// <summary>&lt;BoardFixes weldboard&gt; for this round (latched at round start; a legacy round turns it off at once).</summary>
        internal static bool WeldBoardRound => (weldLatch ??= Fixes.WeldBoard.On) && !Fixes.LegacyRound;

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
        /// The bot could smother the fire in <paramref name="hull"/> with a foam grenade: never. Vanilla's foam grenade puts out
        /// no fire (this file's header: its OnBroken effects repair walls, only a RepairTool's ExtinguishAmount and water put a
        /// FireSource out), so the FireTeam appraisal has one method, the extinguisher.
        /// </summary>
        internal static bool Method(Character bot, Hull hull, out float seconds)
        {
            seconds = float.PositiveInfinity;
            return false;
        }

        /// <summary>
        /// The Seal lease's foam actuation (K4 calls it when <see cref="Method(Character, Gap, out float)"/> was the faster):
        /// AIObjectiveFoamGrenade for this one breach, labelled with the leak order; done once armed (the foam then seals it);
        /// the drop is remembered as the errand's (the cooldown near it, the request answered).
        /// </summary>
        internal static Actuation SealAct(Gap breach)
        {
            if (breach == null || breach.Removed) { return null; }
            return new Actuation
            {
                Label = FixLeaksId,
                Make = (l, m) =>
                {
                    var run = new AIObjectiveFoamGrenade(l.Bot, breach, m) { Single = true };
                    boardRuns[l.Bot] = run;
                    return run;
                },
                Measure = l => -breach.Open * 100f,
                Done = l => breach.Removed || !ShipFacts.IsLeak(breach),
                Abort = l => DamageControl.Level < 2 ? "危機過了，不丟泡沫" : null,
                OnStop = (l, o) => BoardRunStopped(l?.Bot, o as AIObjectiveFoamGrenade),
            };
        }

        /// <summary>The leak order's id (the crew-list label of a foam seal).</summary>
        private static readonly Identifier FixLeaksId = "fixleaks".ToIdentifier();

        /// <summary>
        /// 2.22.8 (integrator, NOTES-K4 §6): a Seal lease's foam run made by WeldReach.MakeFoam is one of the board's runs (one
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
            recent.Add((run.DropPosition, Timing.TotalTime));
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
            double now = Timing.TotalTime;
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
