// 2.22.5 K2 (SPEC-2.22.5 §3.6 R6): the power report. A blackout is any second the 2.22.3 diagnosis found an important load
// starved (DamageControl.StarvedNow > 0; with <ShipFixes starvedwhy> off it finds none and no Power item is listed); the
// spells are kept for the round (at most 32, the last hour), so a breach or fire checklist lists Power when one overlapped
// the incident. The item names the batteries below the target and a reactor left on manual by no player. No write: the
// reactor's owner (2.22.8) acts on it.
// Ref R55: PowerContainer.cs (Charge :78, ChargePercentage :88), ReactorBase.cs (LastAIUser :84, LastUserWasPlayer :87,
// AutoTemp :130, the AI switches it on at :176) @ v1.15.40.0. APPROX A33: the battery report's target is 50 % (the 2.22.7
// stock ledger replaces it).
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The blackout memory and the power report item.</summary>
    internal static partial class Recovery
    {
        /// <summary>A battery below this charge (%) is listed (APPROX A33).</summary>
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
        /// every reactor of our sub left on manual (AutoTemp off) whose last user was no player. Done when neither.
        /// </summary>
        private static ItemProbe ProbePower()
        {
            int low = 0, all = 0;
            foreach (var item in ItemScan.Of(ScanBucket.PowerContainer))
            {
                if (item == null || item.Removed || item.Condition <= 0f || !WorldState.IsCrewSub(item.Submarine) || item.GetComponent<Pickable>() != null) { continue; }
                if (item.GetComponent<PowerContainer>() is not PowerContainer battery) { continue; }
                all++;
                if (battery.ChargePercentage < BatteryTarget) { low++; }
            }
            int manual = 0;
            foreach (var reactor in ShipFacts.Reactors)
            {
                if (reactor?.Item == null || reactor.Item.Removed || reactor.Item.Condition <= 0f) { continue; }
                if (!reactor.AutoTemp && !reactor.LastUserWasPlayer) { manual++; }
            }
            if (low == 0 && manual == 0) { return Done(all, all); }
            string why = low > 0 ? $"電池 {low} 個低於 {BatteryTarget:0}%" : "";
            if (manual > 0) { why += $"{(why.Length > 0 ? "、" : "")}反應爐仍在手動"; }
            return Wait(why, all - low, all);
        }
    }
}
