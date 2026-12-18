// contract 2.22.4 C0 (SPEC-2.22.4 §10.3). Owner after fan-out: K3. Called by LiveCheck's group "事故" (DevTest.LiveCheck.cs,
// integrator). Smoke and edge checks on this round's real state, read-only, only failures print.
// 2.22.4 K3: written. A hazard counts as a failure only when it also held at its feed's last read (a breach or fire of this
// very second is the next second's business), and a run's lease only after the run held its state 2 s.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "事故" (2.22.4, K3).</summary>
    internal static partial class DevTest
    {
        /// <summary>A run younger than this in its state is not asked for its lease (the feed steps once a second).</summary>
        private const double IncidentSettle = 2.0;
        /// <summary>The incident lines' ids (§9) and the words of their [why].</summary>
        private static readonly string[] IncidentLineIds =
        {
            "incident.breach.nobody", "incident.fire.nobody", "incident.why.saving", "incident.why.ordered", "incident.why.busy",
            "incident.why.nobody", "incident.why.nofuel",
        };

        /// <summary>
        /// The group "事故" (§10.3): the lines in every language; breach incidents against the known open outer gaps, fire
        /// incidents against the known fires (both ways); a lease per assigned or working incident; no known open outer gap
        /// in a contained breach.
        /// </summary>
        private static void IncidentSmoke()
        {
            IncidentLines();
            if (!Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = Timing.TotalTime;
            if (IncidentBook.Enabled(IncidentKind.Breach)) { BreachIncidents(now); }
            if (IncidentBook.Enabled(IncidentKind.Fire)) { FireIncidents(now); }
        }

        /// <summary>§9: the incident lines exist in every language shipped, filled without a bracket left.</summary>
        private static void IncidentLines()
        {
            var missing = new List<string>();
            foreach (string language in Lines.Shipped)
            {
                foreach (string id in IncidentLineIds)
                {
                    string text = Lines.GetIn(language, id, "", ("room", "貨艙"), ("why", "x"));
                    if (!Lines.HasIn(id, language) || text.Contains('[')) { missing.Add($"{language}：{id}"); }
                }
            }
            Check("事故台詞：破洞、火災沒人能去的兩句和原因在三種語言都有", missing.Count == 0, string.Join("、", missing));
        }

        /// <summary>Breach incidents == hulls with a known open outer gap; a lease when staffed; nothing known open when contained.</summary>
        private static void BreachIncidents(double now)
        {
            var wrong = new List<string>();
            var knownHulls = new HashSet<int>();
            foreach (var g in Barotrauma.Gap.GapList)
            {
                if (g == null || g.Removed || g.Open <= 0f || g.IsRoomToRoom || !ShipFacts.IsBreach(g) || !Awareness.Known(Awareness.Kind.Breach, g)) { continue; }
                if (HazardIncidents.HullOf(g) is Hull h) { knownHulls.Add(h.ID); }
            }
            foreach (int id in knownHulls)
            {
                if (CrewWorkPriorities.Breach.KnownAtRead(id) && !CrewWorkPriorities.Breach.RetiredAtRead(id) && !(IncidentBook.State(IncidentKind.Breach, id) is IncidentState s && s != IncidentState.Retired))
                {
                    wrong.Add($"{Awareness.RoomName(Leases.HullOf(id))} 有已知的外破口卻沒有事故");
                }
            }
            int runs = HazardRuns(IncidentKind.Breach, knownHulls, CrewWorkPriorities.Breach.KnownAtRead, CrewWorkPriorities.Breach.HandAtRead, now, wrong);
            Sweep("事故：破洞事故對得上已知的外破口、有人派就有租約、已控制就沒有已知破口", wrong, knownHulls.Count + runs, "個艙／事故");
        }

        /// <summary>Fire incidents == hulls with a known fire at home; a lease when staffed.</summary>
        private static void FireIncidents(double now)
        {
            var wrong = new List<string>();
            var knownHulls = new HashSet<int>();
            foreach (var h in Hull.HullList)
            {
                if (h?.FireSources != null && h.FireSources.Count > 0 && HomeScope.IsHome(h.Submarine) && Awareness.Known(Awareness.Kind.Fire, h)) { knownHulls.Add(h.ID); }
            }
            foreach (int id in knownHulls)
            {
                if (CrewWorkPriorities.Fire.BurningAtRead(id) && !CrewWorkPriorities.Fire.RetiredAtRead(id) && !(IncidentBook.State(IncidentKind.Fire, id) is IncidentState s && s != IncidentState.Retired))
                {
                    wrong.Add($"{Awareness.RoomName(Leases.HullOf(id))} 已知著火卻沒有事故");
                }
            }
            int runs = HazardRuns(IncidentKind.Fire, knownHulls, CrewWorkPriorities.Fire.BurningAtRead, CrewWorkPriorities.Fire.HandAtRead, now, wrong);
            Sweep("事故：火災事故對得上已知的火、有人派就有租約", wrong, knownHulls.Count + runs, "個艙／事故");
        }

        /// <summary>
        /// Each live run of a kind: open (Detected..Working) only while its hazard is known (now and at the last read), a
        /// lease on its hull while Assigned or Working (now or at the feed's last read: 2.22.4 review incidents-10, a lease
        /// that ended or parked after the read is the next read's change), and (a breach) Contained only with no known open
        /// outer gap. A hull whose run retired at the last read is not missing its run (2.22.4 review: the next read begins it).
        /// </summary>
        private static int HazardRuns(IncidentKind kind, HashSet<int> knownHulls, System.Func<int, bool> atRead, System.Func<int, bool> handAtRead,
            double now, List<string> wrong)
        {
            var live = new List<(int Key, IncidentState State)>();
            IncidentBook.Of(kind, live);
            foreach (var (key, state) in live)
            {
                var hull = Leases.HullOf(key);
                if (hull == null) { continue; }
                string room = Awareness.RoomName(hull);
                bool known = knownHulls.Contains(key), knownThen = atRead(key);
                bool open = state is IncidentState.Detected or IncidentState.Unstaffed or IncidentState.Assigned or IncidentState.Working;
                if (open && !known && !knownThen) { wrong.Add($"{room} 的事故在{HazardWords(state)}，但已經不知道有{(kind == IncidentKind.Fire ? "火" : "破口")}了"); }
                bool settled = now - IncidentBook.Entered(kind, key) >= IncidentSettle;
                if (settled && (state is IncidentState.Assigned or IncidentState.Working) && IncidentBook.LeaseOn(kind, hull) == null && !handAtRead(key))
                {
                    wrong.Add($"{room} 的事故在{HazardWords(state)}，但這個艙沒有租約");
                }
                if (kind == IncidentKind.Breach && state == IncidentState.Contained && known && knownThen)
                {
                    wrong.Add($"{room} 的破洞事故已控制，但還有已知的外破口");
                }
            }
            return live.Count;
        }

        /// <summary>A hazard state in the machine's own words (IncidentMachine's table).</summary>
        private static string HazardWords(IncidentState state) => state switch
        {
            IncidentState.Detected => "察覺",
            IncidentState.Unstaffed => "沒人管",
            IncidentState.Assigned => "已派",
            IncidentState.Working => "處理中",
            IncidentState.Contained => "已控制",
            IncidentState.Recovered => "恢復",
            IncidentState.Closed => "結案",
            _ => "結束",
        };
    }
}
