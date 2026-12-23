// 2.22.8 (K4; ROADMAP 2.22.8 "From 2.22.7 (review)": salvage), riding on <IncidentFixes salvagewrecks> (no switch of its own):
// - a carrier stopped by a hostile finishes the stow in a return-only haul: the site run is kept (the lease and its stall watch
//   stay), the haul drops what it has not fetched and brings home what the bot carries (AIObjectiveHaul.TurnHome); the run then
//   ends Done when the haul completes, and SiteEnded still keeps the bot off the site (SiteHostile) while the hostile is there.
// - a low tank is swapped before leaving (AIObjectiveHaul.SwapLowTank) instead of the bot just not being sent: the appraisal no
//   longer blocks a worn tank under Haul.SalvageAirLeave when a full one is at hand (carried, or on a shelf of our subs).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8: the return-only leg of a salvage run and the tank check before it sets out.</summary>
    internal static partial class WreckSalvage
    {
        /// <summary>Site runs turned into their return leg this round (cwp_board, the round line's 拾回 part).</summary>
        internal static int TurnedHome { get => Mine.TurnedHome; private set => Mine.TurnedHome = value; }
        /// <summary>A full tank lies on our subs (the last scan's answer).</summary>
        private static ref bool fullTankAboard => ref Mine.fullTankAboard;
        /// <summary>Game seconds of the next full-tank scan (Cadence.Due).</summary>
        private static ref double tankScanNext => ref Mine.tankScanNext;
        /// <summary>Scratch: the scan's candidates (ItemScan.Candidates).</summary>
        private static List<Item> tankFound => Mine.tankFound;
        /// <summary>The prefab filter of the scan (built once): oxygen sources.</summary>
        private static readonly Func<ItemPrefab, bool> tankPrefab = p => p.Tags.Contains(Tags.OxygenSource);
        /// <summary>How often the full-tank scan runs at most (game seconds; the appraisals ask it every second).</summary>
        private const double TankScanEvery = 10.0;

        /// <summary>
        /// A site run's abort (Actuation.Abort): the site's halt, else a haul stopped aboard for air. 2.22.8: a hostile at the
        /// site with items on the carrier turns the haul home instead (no abort); a turned haul ends only when salvage is off.
        /// </summary>
        private static string SiteAbort(BoardLease lease, Submarine site, AIObjective objective)
        {
            string halt = SalvageSites.Halt(site);
            var haul = objective as AIObjectiveHaul;
            if (haul == null) { return halt; }
            if (haul.ReturnOnly) { return SitesOn ? null : halt; }
            if (SitesOn && halt != null && SalvageSites.HostileNow(site) && haul.TurnHome(halt) is int n && n > 0)
            {
                TurnedHome++;
                Log.Key(LogArea.Logistics, $"[CWP 拾回] {lease?.Bot?.Name} 在{SalvageSites.Kind(Sides.PlaceOf(site))} {SalvageSites.NameOf(site)} {halt} → 帶著 {n} 件回船收好（只回程，不再拿）");
                return null;
            }
            return halt ?? haul.SalvageAirOut;
        }

        /// <summary>
        /// The worn tank is under Haul.SalvageAirLeave but a full one (Haul.SalvageTankFull) is at hand: carried by
        /// <paramref name="bot"/>, or lying in a cabinet or on a shelf of our subs (the haul swaps it in before it sets out).
        /// </summary>
        private static bool TankAtHand(Character bot) => Escort.SpareTank(bot, Haul.SalvageTankFull) != null || FullTankAboard(GameClock.Now);

        /// <summary>
        /// A full tank nobody wears or holds lies on our subs (scanned at most every <see cref="TankScanEvery"/> s, over
        /// ItemScan's candidates: the oxygen-source prefabs and items tagged so by their own).
        /// </summary>
        private static bool FullTankAboard(double now)
        {
            if (!Cadence.Due(ref tankScanNext, now, TankScanEvery)) { return fullTankAboard; }
            fullTankAboard = false;
            ItemScan.Candidates(tankPrefab, tankFound);
            foreach (var item in tankFound)
            {
                if (item.Removed || !item.HasTag(Tags.OxygenSource) || item.ConditionPercentage < Haul.SalvageTankFull || item.Illegitimate) { continue; }
                if (!WorldState.IsCrewSub(item.Submarine) || item.GetRootInventoryOwner() is Character || DivingGear.IsDivingGear(item.Container)) { continue; }
                fullTankAboard = true;
                break;
            }
            tankFound.Clear();
            return fullTankAboard;
        }

        /// <summary>The round's counters start again (from Reset).</summary>
        private static void ResetReturn()
        {
            TurnedHome = 0;
            fullTankAboard = false;
            tankScanNext = 0;
            tankFound.Clear();
        }
    }
}
