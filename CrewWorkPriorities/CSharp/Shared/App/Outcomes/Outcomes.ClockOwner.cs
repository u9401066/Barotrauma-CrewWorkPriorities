// 2.22.0 P3: invariant I1 on the ship's ledger (design §1.3, §3.4), once a second and read-only.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The I1 monitor (時鐘有主) on the ledger's countdowns the 2.21.1 clock watch doesn't see.</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// I1 時鐘有主 (ledger): every running countdown of the ledger the crew knows (ShipLedger.Known), of class Life or Ship,
        /// of the kinds the 2.21.1 clock watch (Outcomes.Clocks.cs) doesn't see — Air, Pressure, DepthMargin; flooding,
        /// buoyancy and the batteries are its damage-control threats — has a holder within the nearest idle bot's walk to its
        /// room + 15 s (the clock watch's walk and "idle" rule; with nobody idle, or no room, the class's park + expire + 5 s):
        /// a live lease at its room, a bot whose current work aims at something in that room, a player there, a dispatch duty
        /// of its kind (air: the air duty, or the power duty an outage's air need leads to), (depth) a player at the helm, the
        /// ascend running or a CWP write to the helm within 5 s, or a "nobody can" declaration whose reason was journaled.
        /// Like the clock watch, a countdown beyond the dispatch's horizon (&lt;DamageControl horizon&gt;, 600 s) isn't
        /// watched: nothing is sent for it yet. One red line per countdown per round, naming the domain that wrote it.
        /// </summary>
        private sealed class ClockOwnerMonitor : InvariantMonitor
        {
            /// <summary>A CWP write to a helm (the ascend) holds the depth margin this long (seconds).</summary>
            private const double HelmWriteHolds = 5.0;

            /// <summary>Since when each countdown (by stock id) has had no holder (game seconds).</summary>
            private readonly Dictionary<string, double> unheldSince = new Dictionary<string, double>();
            /// <summary>The countdowns seen this second (the others are forgotten).</summary>
            private readonly HashSet<string> seen = new HashSet<string>();
            /// <summary>Declarations whose reason was found in the journal, by stock id (the reason it was found for).</summary>
            private readonly Dictionary<string, string> saidWhy = new Dictionary<string, string>();
            /// <summary>CWP's device writes (scratch, read once a second when a depth margin runs).</summary>
            private readonly List<ActuateWrite> writes = new List<ActuateWrite>();
            /// <summary>The journal's lines this second (read once, only when a declaration needs looking for).</summary>
            private IReadOnlyList<string> journal;
            /// <summary>The source's cases in the last check (see <see cref="Inputs"/>).</summary>
            private int inputs;

            /// <summary>"I1".</summary>
            public override string Id => "I1";

            /// <summary>"時鐘有主".</summary>
            public override string Words => "時鐘有主";

            /// <summary>
            /// What it looked at, plus one when damage control's crush clock ran this second while the ledger had no depth
            /// countdown the crew knows: a sinking the monitor can't see (the ledger isn't written, or with the wrong class or
            /// basis) reads as "looked at 0 of N" in the round report and fails the self check.
            /// </summary>
            public override int Inputs => inputs;

            /// <summary>Checks every watched countdown; returns how many it looked at.</summary>
            public override int Check(double now, List<Violation> into)
            {
                int looked = 0;
                bool sawDepth = false;
                seen.Clear();
                journal = null;
                writes.Clear();
                foreach (var c in ShipLedger.Known)
                {
                    if (!c.Running || !Watched(c)) { continue; }
                    // A depth countdown seen beyond the horizon still counts as seen (Inputs: the ledger does have the sinking).
                    if (c.Stock.Kind == StockKind.DepthMargin) { sawDepth = true; }
                    if (c.Seconds > Dispatch.Settings.Horizon) { continue; }
                    looked++;
                    string key = c.Stock.ToString();
                    seen.Add(key);
                    var site = c.Site != 0 ? Entity.FindEntityByID((ushort)c.Site) as Hull : null;
                    string declared = Declared(c);
                    if (Held(c, site, now) || (declared != null && Said(key, declared)))
                    {
                        unheldSince.Remove(key);
                        continue;
                    }
                    if (!unheldSince.TryGetValue(key, out double since)) { unheldSince[key] = since = now; }
                    double unheld = now - since;
                    Character nearest = null;
                    float walk = float.PositiveInfinity;
                    if (site != null)
                    {
                        foreach (var bot in idle)
                        {
                            float s = HullChart.Seconds(bot, site);
                            if (s < walk) { walk = s; nearest = bot; }
                        }
                    }
                    double limit = nearest != null ? walk + WalkMargin : LeaseRules.ParkAfter(c.Class) + LeaseRules.ExpireAfter(c.Class) + ClockMargin;
                    if (unheld < FreshUnheld || unheld <= limit) { continue; }
                    string what = declared != null ? $"宣告了沒人能（{declared}），但沒說出口" : "沒人扛、也沒說";
                    string who = nearest != null ? $"最近空閒：{nearest.Name} {walk:0} 秒" : $"沒有空閒的人；已 {unheld:0} 秒（上限 {limit:0} 秒）";
                    string label = string.IsNullOrEmpty(c.Label) ? key : c.Label;
                    into.Add(new Violation(Id, key, $"I1 {label}：{what}（{who}）", c.Class, c.Source));
                }
                foreach (var k in unheldSince.Keys.Where(k => !seen.Contains(k)).ToList()) { unheldSince.Remove(k); }
                foreach (var k in saidWhy.Keys.Where(k => !seen.Contains(k)).ToList()) { saidWhy.Remove(k); }
                inputs = looked + (!sawDepth && !float.IsInfinity(DamageControl.CrushClock) && !float.IsNaN(DamageControl.CrushClock) ? 1 : 0);
                return looked;
            }

            /// <summary>Round start: forgets the unheld times and the declarations found.</summary>
            public override void Reset()
            {
                unheldSince.Clear();
                seen.Clear();
                saidWhy.Clear();
                writes.Clear();
                journal = null;
                inputs = 0;
            }

            /// <summary>A Life or Ship countdown of a kind only this monitor watches (the clock watch has the others).</summary>
            private static bool Watched(in Countdown c) =>
                (c.Class == WorkClass.Life || c.Class == WorkClass.Ship) &&
                c.Stock.Kind is StockKind.Air or StockKind.Pressure or StockKind.DepthMargin;

            /// <summary>Someone carries it: a lease, an aim, a player, a dispatch duty, (depth) the helm.</summary>
            private bool Held(in Countdown c, Hull site, double now)
            {
                var kind = c.Stock.Kind;
                foreach (var l in Leases.Table)
                {
                    if (!l.Live) { continue; }
                    if (site != null && l.Offer.SiteHull == site.ID) { return true; }
                    if (l.Kind == WorkKind.DamageDuty && DutyFits(kind, (Dispatch.Duty)WorkKey.Family(l.Key.Sub))) { return true; }
                }
                foreach (var bot in bots)
                {
                    if (DutyFits(kind, Dispatch.DutyOf(bot))) { return true; }
                }
                foreach (var pair in aims)
                {
                    if (site != null && InRoom(pair.Key, site)) { return true; }
                    if (kind == StockKind.DepthMargin && (pair.Key is Gap || (pair.Key as Item)?.GetComponent<Steering>() != null)) { return true; }
                    if (kind == StockKind.Air && (pair.Key as Item)?.GetComponent<OxygenGenerator>() != null) { return true; }
                }
                foreach (var p in players)
                {
                    if (site != null && p.CurrentHull == site) { return true; }
                    if (kind == StockKind.DepthMargin && PlayerWatch.WeldingGap(p) != null) { return true; }
                }
                return kind == StockKind.DepthMargin && (HelmWatch.PlayerAtHelm() || HelmWatch.Ascending || HelmWritten(now));
            }

            /// <summary>
            /// A dispatch duty that works on this kind: air on the air (and power: an air need on a starved generator is an
            /// Operate on the reactor, the power duty's work, and one outage starves every room), sealing and pumping on the water.
            /// </summary>
            private static bool DutyFits(StockKind kind, Dispatch.Duty duty) => kind switch
            {
                StockKind.Air => duty is Dispatch.Duty.Air or Dispatch.Duty.Power,
                StockKind.Pressure or StockKind.DepthMargin => duty is Dispatch.Duty.Seal or Dispatch.Duty.Pumps,
                _ => false,
            };

            /// <summary>An aim (item, breach, room, person) is in the room.</summary>
            private static bool InRoom(Entity aim, Hull room) => aim switch
            {
                Hull h => h == room,
                Item i => i.CurrentHull == room,
                Gap g => g.linkedTo.Contains(room),
                Character ch => ch.CurrentHull == room,
                _ => false,
            };

            /// <summary>CWP wrote a helm within <see cref="HelmWriteHolds"/> seconds (the ascend; HelmWatch's hold too).</summary>
            private bool HelmWritten(double now)
            {
                if (writes.Count == 0) { Actuate.Read(0, writes); }
                foreach (var w in writes)
                {
                    if (now - w.At <= HelmWriteHolds && w.Item?.GetComponent<Steering>() != null) { return true; }
                }
                return false;
            }

            /// <summary>This second's "nobody can" reason for the countdown (null: none declared).</summary>
            private static string Declared(in Countdown c)
            {
                foreach (var u in ShipLedger.Uncovered)
                {
                    if (u.Countdown.Stock.Equals(c.Stock)) { return string.IsNullOrEmpty(u.Why) ? "沒有原因" : u.Why; }
                }
                return null;
            }

            /// <summary>
            /// The declaration's reason was said: it appears in a journal line (kept in the ring even when not printed). Once
            /// found it stays found while the countdown runs with the same reason (the ring only keeps the last 200 lines).
            /// A line only spoken (Speech) is not seen here: a domain journals its "nobody can" with the reason too.
            /// </summary>
            private bool Said(string key, string why)
            {
                if (saidWhy.TryGetValue(key, out var found) && found == why) { return true; }
                journal ??= Journal.Recent(Journal.Keep);
                foreach (var line in journal)
                {
                    if (line.IndexOf(why, StringComparison.Ordinal) < 0) { continue; }
                    saidWhy[key] = why;
                    return true;
                }
                return false;
            }
        }
    }
}
