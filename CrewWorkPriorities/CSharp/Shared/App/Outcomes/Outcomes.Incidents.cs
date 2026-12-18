// contract 2.22.4 C0 (SPEC-2.22.4 §10.2, §11). Owner after fan-out: K3. Registered in Outcomes.Register and appended to the
// [CWP RESULT] line (C0, integrator). 2.22.4 K3: the round line, its RESULT fields and the I1 check of the breach and fire
// incidents (§3.4 use 1; called from WatchClocks).
using Barotrauma;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The round report's breach and fire incident line, its RESULT fields, and their I1 check (2.22.4 §3.4, §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>Free bots named in one I1 line at most.</summary>
        private const int NamedFree = 3;
        /// <summary>Scratch: the live runs of one kind.</summary>
        private static readonly List<(int Key, IncidentState State)> hazardRuns = new List<(int, IncidentState)>();
        /// <summary>The unstaffed spells already reported this round (kind, hull, since): one line each.</summary>
        private static readonly HashSet<(IncidentKind, int, double)> unexplainedSaid = new HashSet<(IncidentKind, int, double)>();
        /// <summary>Unstaffed spells with nobody sent, no reason declared and a free hand (this round).</summary>
        private static int unexplained;

        /// <summary>
        /// "事故：破洞 b（控制 bc、沒人管 bu）、火災 f（撲滅 fc、沒人管 fu）；沒說原因的沒人管 u" ("": both kinds off and none
        /// this round). A kind switched off reads "關閉".
        /// </summary>
        internal static string HazardReport()
        {
            bool breachOn = IncidentBook.Enabled(IncidentKind.Breach), fireOn = IncidentBook.Enabled(IncidentKind.Fire);
            var b = IncidentBook.Counts(IncidentKind.Breach);
            var f = IncidentBook.Counts(IncidentKind.Fire);
            if (!breachOn && !fireOn && b.Begun == 0 && f.Begun == 0 && unexplained == 0) { return ""; }
            return $"事故：{HazardPart("破洞", "控制", b, breachOn)}、{HazardPart("火災", "撲滅", f, fireOn)}；沒說原因的沒人管 {unexplained}";
        }

        /// <summary>One kind's part of the round line.</summary>
        private static string HazardPart(string name, string done, (int Begun, int Contained, int Unstaffed) c, bool on) =>
            on || c.Begun > 0 ? $"{name} {c.Begun}（{done} {c.Contained}、沒人管 {c.Unstaffed}）" : $"{name} 關閉";

        /// <summary>The ASCII fields of the [CWP RESULT] line (" inc_breach=… inc_fire=… inc_unexplained=…").</summary>
        internal static string IncidentResultFields() =>
            $" inc_breach={IncidentBook.Counts(IncidentKind.Breach).Begun} inc_fire={IncidentBook.Counts(IncidentKind.Fire).Begun} inc_unexplained={unexplained}";

        /// <summary>
        /// I1 for the breach and fire incidents (§3.4 use 1), once a second from the clock watch: an incident unstaffed for
        /// longer than its Detected timeout, with no declared reason (Deferred) and no blocker (a breach with no welding fuel:
        /// its line says why), while a managed bot is free for it by the owner's own test, is one red line per unstaffed
        /// spell "[CWP 事故] 破洞 貨艙：沒人派也沒說原因（有空：Sabrina；沒人管 45 秒）" and a count (the round line's u).
        /// </summary>
        private static void WatchHazards(double now)
        {
            int looked = WatchHazard(IncidentKind.Breach, Hysteresis.Breach.Detected, now)
                + WatchHazard(IncidentKind.Fire, Hysteresis.Fire.Detected, now);
            Audit.Watched(Monitor, "事故沒人管", looked);
        }

        /// <summary>One kind's I1; returns how many runs it looked at.</summary>
        private static int WatchHazard(IncidentKind kind, float detected, double now)
        {
            if (!IncidentBook.Enabled(kind)) { return 0; }
            hazardRuns.Clear();
            IncidentBook.Of(kind, hazardRuns);
            foreach (var (key, state) in hazardRuns)
            {
                if (state != IncidentState.Unstaffed || IncidentBook.Deferred(kind, key) != null) { continue; }
                double since = IncidentBook.Entered(kind, key);
                if (double.IsNaN(since) || now - since <= detected) { continue; }
                if (kind == IncidentKind.Breach && Breach.NoFuel()) { continue; }
                var hull = Leases.HullOf(key);
                if (hull == null || unexplainedSaid.Contains((kind, key, since))) { continue; }
                var free = HazardIncidents.FreeFor(kind, hull);
                if (free.Count == 0) { continue; }
                unexplainedSaid.Add((kind, key, since));
                unexplained++;
                string name = kind == IncidentKind.Fire ? IncidentMachine.FireName : IncidentMachine.BreachName;
                Log.Problem(LogArea.Board, $"[CWP 事故] {name} {IncidentBook.Who(kind, key)}：沒人派也沒說原因（有空：{FreeNames(free)}；沒人管 {now - since:0} 秒）");
                Audit.Count(kind == IncidentKind.Fire ? Audit.Mechanism.FireTeam : Audit.Mechanism.Dispatch, "沒人派也沒說原因");
            }
            return hazardRuns.Count;
        }

        /// <summary>The first few free bots' names ("Sabrina、Liza 等 4 人").</summary>
        private static string FreeNames(List<Character> free)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < free.Count && i < NamedFree; i++)
            {
                if (i > 0) { sb.Append('、'); }
                sb.Append(free[i].Name);
            }
            if (free.Count > NamedFree) { sb.Append($" 等 {free.Count} 人"); }
            return sb.ToString();
        }

        /// <summary>Round start: forgets the I1 spells and the count, and the incident feeds' memory (App's own round reset).</summary>
        private static void ResetHazardWatch()
        {
            hazardRuns.Clear();
            unexplainedSaid.Clear();
            unexplained = 0;
            HazardIncidents.Reset();
            Breach.Reset();
            Fire.Reset();
        }
    }
}
