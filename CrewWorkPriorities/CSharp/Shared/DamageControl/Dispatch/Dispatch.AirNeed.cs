// 2.22.0 P4 (A4, <ShipFixes airneed>): the 維生 domain's Respond cell (P1's adapter returns it). Dispatch has a string
// property named Stage: the type is written global::CrewWorkPriorities.Stage here.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 製氧機的空氣需求 (2.22.0 A4). The dispatch's air duty (<see cref="Duty.Air"/>) is given only while damage control runs:
    /// <see cref="On"/> needs <see cref="DamageControl.Active"/>, <see cref="RefreshDuties"/> clears every duty otherwise, and
    /// the oxygen generator's threat is built only <c>if (Active)</c> (DamageControl.Threats.cs, DeviceThreats). Damage
    /// control starts on the reactor, three breaches, two flooded rooms or two rooms short of air (DamageControl.cs:203): a
    /// broken oxygen generator with one crewed room running out of air started nothing, and nobody was sent (the peacetime gap).
    /// Now, while a known air countdown runs (<see cref="ShipLedger.Known"/>, the crew's own reading), a known, broken, critical
    /// generator raises a Life need (Repair) and starts damage control (<see cref="AirStarts"/>), so the next second the
    /// existing air threat and duty take it; a generator starved of power while the reactor is out raises an Operate need on
    /// the reactor and starts it too (the power duty takes it); anything else is declared uncovered and written once.
    /// Off (&lt;ShipFixes airneed="false"&gt;): 2.21.3.
    /// </summary>
    internal static partial class Dispatch
    {
        /// <summary>How long one raised need keeps damage control's trigger on (the cell runs once a second).</summary>
        private const double AirHold = 2.5;
        /// <summary>A generator draws power when its consumption is above this (vanilla's idle generator draws 0).</summary>
        private const float DrawsPower = 0.1f;

        /// <summary>Game seconds of the last need that starts damage control.</summary>
        private static ref double airStartAt => ref Mine.airStartAt;
        /// <summary>Generators whose "nobody can" line was written this episode (cleared when no air countdown runs).</summary>
        private static HashSet<string> airCannotSaid => Mine.airCannotSaid;
        /// <summary>This second's running air countdowns within the horizon (scratch, reused).</summary>
        private static readonly List<Countdown> airClocks = new List<Countdown>();

        /// <summary>The generator of the last raised need, what was asked, and when (for the self check).</summary>
        internal static (Item Generator, RemedyKind Kind, double At) AirNeedLast { get => Mine.AirNeedLast; private set => Mine.AirNeedLast = value; }

        /// <summary>A raised air need starts damage control (read by DamageControl.Refresh with the other triggers).</summary>
        internal static bool AirStarts =>
            Config.Enabled && Config.IsAuthority && GameClock.Now - airStartAt < AirHold;

        /// <summary>
        /// The 維生 domain's Respond cell: the air need when a known air countdown within the dispatch's horizon runs and a
        /// generator is out (beyond the horizon damage control itself counts no clock, so a slow drift starts nothing). A
        /// generator nobody can be sent to is declared for every such room's countdown (one cause, one journal line); one without
        /// power only once that is settled (2.26.0, <see cref="DamageControl.StarvedSettled"/>).
        /// </summary>
        internal static global::CrewWorkPriorities.Stage AirRespond(RespondContext c)
        {
            // 2.22.6.1 (power-5): the starved cause comes from the 2.22.3 diagnosis (<ShipFixes starvedwhy>); nobody is sent to the power yet (2.22.8).
            const string Note = "製氧機壞了或沒電才發需求；沒電時寫缺電診斷的原因，還不派人去處理電源（2.22.8）";
            if (!Config.Enabled || !Config.IsAuthority) { return global::CrewWorkPriorities.Stage.Partial(Note, 0); }
            Countdown air = default;
            bool any = false;
            airClocks.Clear();
            foreach (var d in c.Known)
            {
                if (d.Stock.Kind != StockKind.Air || !d.Running || d.Seconds > Settings.Horizon) { continue; }
                airClocks.Add(d);
                if (any && d.Seconds >= air.Seconds) { continue; }
                air = d;
                any = true;
            }
            if (!any)
            {
                airCannotSaid.Clear();
                return global::CrewWorkPriorities.Stage.Partial(Note, 0);
            }
            var sub = Leases.HullOf(air.Site)?.Submarine;
            var reactor = DamageControl.Threats.FirstOrDefault(t => t.Kind == DamageControl.ThreatKind.Power)?.Item;
            int raised = 0;
            foreach (var item in ItemScan.Of(ScanBucket.OxygenGenerator))
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || (sub != null && item.Submarine != sub)) { continue; }
                var gen = item.GetComponent<OxygenGenerator>();
                if (gen == null) { continue; }
                // Below vanilla's repair threshold (80 %) is damage control's own device rule (DeviceThreats); the output falls
                // with the condition squared (vanilla OxygenGenerator.Update), so a worn one is named as worn, not broken.
                bool broken = item.Repairables.Any(r => r.IsBelowRepairThreshold);
                bool starved = !broken && gen.IsActive && gen.CurrPowerConsumption > DrawsPower && gen.Voltage < gen.MinVoltage;
                if (!broken && !starved) { continue; }
                string name = item.Name;
                bool known = Awareness.Known(Awareness.Kind.Device, item);
                if (broken && known && DamageControl.IsCritical(item) && !DamageControl.WaitsForPumps(item))
                {
                    float share = item.MaxCondition > 0f ? item.Condition / item.MaxCondition : 0f;
                    string state = item.Condition <= 0f ? "壞了（0%）" : $"磨損（{item.ConditionPercentage:0}%，出力約 {share * share * 100f:0}%）";
                    RaiseAir(c, air, item, RemedyKind.Repair, item.ID, $"{name} {state}");
                    raised++;
                }
                else if (starved && reactor != null)
                {
                    RaiseAir(c, air, item, RemedyKind.Operate, reactor.ID, $"{name} 沒電（{reactor.Name} 沒在供電）");
                    raised++;
                }
                else
                {
                    // 2.26.0: a second of low voltage is no power cut. A broken generator and one whose reactor is out don't wait (above).
                    // 2.26.1: nor is a reactor its keeper is just powering up: he is at it (said in every round's first seconds).
                    if (!broken && (!DamageControl.StarvedSettled(item) || PoweringUp(item.Submarine))) { continue; }
                    string why = !broken ? StarvedWords(item)
                        : !known ? "壞了但還沒人發現"
                        : DamageControl.WaitsForPumps(item) ? "壞了，可是泡在水裡要先抽水"
                        : "壞了，可是不算關鍵裝置";
                    foreach (var d in airClocks) { c.CannotCover(d, $"{name} {why}"); }
                    if (airCannotSaid.Add($"{item.ID}|{why}"))
                    {
                        Journal.Note("損管", $"空氣在倒數（{air.Label}），{name} {why}：沒派人（機制：空氣需求）", always: true);
                    }
                }
            }
            return global::CrewWorkPriorities.Stage.Partial(Note, raised);
        }

        /// <summary>A reactor of this sub has a keeper who is powering it up.</summary>
        private static bool PoweringUp(Submarine sub)
        {
            foreach (var item in ItemScan.Of(ScanBucket.Reactor))
            {
                if (!item.Removed && item.Submarine == sub && ReactorOwner.Mode(item) == ReactorMode.PowerUp && ReactorOwner.Of(item) != null) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 2.22.6.1 (power-5): a starved generator in the air need's words, with the diagnosis' cause ("沒電（電源停了）");
        /// "原因還沒判出" while the diagnosis has none (off, or none found). The cause only, so the journal line is said once.
        /// </summary>
        private static string StarvedWords(Item item)
        {
            var cause = DamageControl.CauseOf(item);
            return cause == StarvedCause.None ? "沒電（原因還沒判出）" : $"沒電（{DamageControl.Words(cause)}）";
        }

        /// <summary>Raises one Life need on the generator (or the reactor feeding it) and starts damage control.</summary>
        private static void RaiseAir(RespondContext c, Countdown air, Item generator, RemedyKind kind, ushort target, string label)
        {
            var key = new NeedKey(new StockId(StockKind.Air, air.Site), generator.ID);
            var remedy = new Remedy(kind, target, 1f, 0f);
            c.Need(new Need(key, air, new[] { remedy }, air.Seconds, $"{label}；{air.Label}"));
            double now = c.Now;
            if (now - airStartAt >= AirHold)
            {
                Journal.Note("損管", $"空氣在倒數（{air.Label}），{label} → 啟動損管派人（機制：空氣需求）", always: true);
            }
            airStartAt = now;
            AirNeedLast = (generator, kind, now);
        }
    }
}
