// 2.22.5 K2 (SPEC-2.22.5 §3.6 R6): the power report. A blackout is any second the 2.22.3 diagnosis found an important load
// starved (DamageControl.StarvedNow > 0; with <ShipFixes starvedwhy> off it finds none and no Power item is listed); the
// spells are kept for the round (at most 32, the last hour), so a breach or fire checklist lists Power when one overlapped
// the incident. The item names the batteries below the target and a reactor left on manual by no player. No write: the
// reactor's owner (2.22.8) acts on it.
// Ref R55: PowerContainer.cs (Charge :78, ChargePercentage :88), ReactorBase.cs (LastAIUser :84, LastUserWasPlayer :87,
// AutoTemp :130, the AI switches it on at :176) @ v1.15.40.0. APPROX A33: the battery report's target is 50 %. 2.22.7 K1: with
// <StockFixes ledger> on, the target is the ledger's battery row (ShipLedger.TryWant(Battery) against the charge's capacity);
// without a ledger target it stays 50 % (self-check 物流 (d) names which one was read). 2.22.8 K3 (<ShipFixes powerfeed>): the
// station's fixed batteries count too (HomeScope.IsHome, as the charge jobs), and the words say who acts on it (the charge
// jobs, the reactor's owner putting it back on automatic).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The blackout memory and the power report item.</summary>
    internal static partial class Recovery
    {
        /// <summary>A battery below this charge (%) is listed when the ledger wrote no battery target (APPROX A33).</summary>
        private const float BatteryTarget = 50f;
        /// <summary>Spells older than this are forgotten (s).</summary>
        private const double SpellKeep = 3600.0;
        /// <summary>At most this many spells are kept.</summary>
        private const int MaxSpells = 32;

        /// <summary>The blackout spells: start and end (NaN: still on).</summary>
        private static readonly List<(double Start, double End)> spells = new List<(double, double)>();

        /// <summary>Once a second: a starved important load starts or extends a spell, none ends it; old spells are dropped.</summary>
        private static void WatchPower(double now)
        {
            bool starved = DamageControl.StarvedNow > 0;
            int last = spells.Count - 1;
            bool on = last >= 0 && double.IsNaN(spells[last].End);
            if (starved && !on)
            {
                if (spells.Count >= MaxSpells) { spells.RemoveAt(0); }
                spells.Add((now, double.NaN));
            }
            else if (!starved && on) { spells[last] = (spells[last].Start, now); }
            while (spells.Count > 0 && !double.IsNaN(spells[0].End) && now - spells[0].End > SpellKeep) { spells.RemoveAt(0); }
        }

        /// <summary>A blackout overlapped the time since <paramref name="since"/> (the incident's Detected time).</summary>
        private static bool Blackout(double since)
        {
            foreach (var (start, end) in spells)
            {
                if (double.IsNaN(end) || end >= since) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The power item: the fixed batteries (power containers nobody carries: no Pickable) of our subs below the target, and
        /// every reactor of our sub left on manual (AutoTemp off) whose last user was no player. Done when neither. With
        /// &lt;ShipFixes powerfeed&gt; the station's batteries count too and the words name the charge jobs and the owner.
        /// </summary>
        private static ItemProbe ProbePower()
        {
            float target = BatteryTargetNow();
            bool feed = Fixes.ShipPowerFeed.On;
            int low = 0, all = 0;
            foreach (var item in ItemScan.Of(ScanBucket.PowerContainer))
            {
                if (item == null || item.Removed || item.Condition <= 0f || item.GetComponent<Pickable>() != null) { continue; }
                if (feed ? !HomeScope.IsHome(item.Submarine) : !WorldState.IsCrewSub(item.Submarine)) { continue; }
                if (item.GetComponent<PowerContainer>() is not PowerContainer battery) { continue; }
                all++;
                if (battery.ChargePercentage < target) { low++; }
            }
            int manual = 0;
            foreach (var reactor in ShipFacts.Reactors)
            {
                if (reactor?.Item == null || reactor.Item.Removed || reactor.Item.Condition <= 0f) { continue; }
                if (!reactor.AutoTemp && !reactor.LastUserWasPlayer) { manual++; }
            }
            if (low == 0 && manual == 0) { return Done(all, all); }
            string why = low > 0 ? $"電池 {low} 個低於 {target:0}%" + (feed ? (PowerFeed.ChargeJobs > 0 ? "（充電工作中）" : "（沒有餘量時不充）") : "") : "";
            if (manual > 0) { why += $"{(why.Length > 0 ? "、" : "")}反應爐仍在手動" + (ReactorOwner.On ? "（反應爐主人會改回自動）" : ""); }
            return Wait(why, all - low, all);
        }

        /// <summary>
        /// The battery target (% of charge): the stock ledger's battery row (its want against the capacity DamageControl wrote)
        /// when it wrote one, otherwise <see cref="BatteryTarget"/>; the read is recorded for self-check 物流 (d) under
        /// <paramref name="reader"/> (2.22.8: PowerFeed's charge jobs read it as 電力充電).
        /// </summary>
        internal static float BatteryTargetNow(string reader = "收尾電力")
        {
            var id = new StockId(StockKind.Battery);
            if (StockLedger.On && ShipLedger.TryWant(id, out var want) && ShipLedger.TryStock(id, out var level)
                && !float.IsInfinity(level.Capacity) && level.Capacity > 0f && want.Want > 0f)
            {
                StockLedger.ReadBy(reader, true);
                return Math.Clamp(100f * want.Want / level.Capacity, 1f, 100f);
            }
            if (StockLedger.On) { StockLedger.ReadMissed(reader, id); }
            return BatteryTarget;
        }
    }
}
