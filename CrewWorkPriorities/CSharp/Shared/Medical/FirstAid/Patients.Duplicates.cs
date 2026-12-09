// 2.21.1 (R-03, P4): a read-only check that a patient has one caregiver; no path changes (no switch: it only measures).
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One patient, one caregiver (2.21.1, R-03, a check only): once a second, for every Treat lease that isn't parked, the
    /// other paths that may send someone else to the same patient: the wounded bot walking to its caregiver
    /// (Casualty.Partner's fallback to Casualty.Caregiver), the walk to a bed judged by the nearest caregiver
    /// (Surgery.Walk: Casualty.Caregiver(c) ?? c), and another bot treating them that isn't a designed assist (the free
    /// medic of MedicDuty.HasFreeMedicFor, a first-aider). Two for more than 5 s: one audit line per patient per round.
    /// </summary>
    internal static partial class Patients
    {
        /// <summary>Seconds two caregivers may overlap before it counts (a handover in passing doesn't).</summary>
        private const double TwoCaregiversFor = 5.0;

        /// <summary>Per (patient, other caregiver): since when and by which path.</summary>
        private static readonly Dictionary<(int Patient, int Other), (double Since, string Path)> twoSeen = new Dictionary<(int, int), (double, string)>();
        private static readonly HashSet<(int, int)> twoNow = new HashSet<(int, int)>();
        /// <summary>The patients reported this round (once each) and the words, for the smoke check.</summary>
        private static readonly Dictionary<int, string> twoSaid = new Dictionary<int, string>();
        /// <summary>The Treat leases looked at in the last second (the monitor's "看了幾件").</summary>
        internal static int CaregiversWatched { get; private set; }

        /// <summary>Forgets the round's records (round start).</summary>
        private static void ResetDuplicates()
        {
            twoSeen.Clear();
            twoSaid.Clear();
            lostSaid.Clear();
            CaregiversWatched = 0;
        }

        /// <summary>For the smoke check: the patients that had two caregivers for over 5 s this round ("Carlton：Jina（救治租約）、Brady（…）").</summary>
        internal static List<string> TwoCaregivers() => twoSaid.Values.ToList();

        /// <summary>The second's look (from PublishCare's watches; only while Treat is on: without leases there is no holder to compare).</summary>
        private static void WatchCaregivers(double now)
        {
            if (!WorkBoard.IsOn(WorkKind.Treat))
            {
                twoSeen.Clear();
                return;
            }
            twoNow.Clear();
            int n = 0, leases = 0;
            foreach (var lease in Leases.All())
            {
                if (lease == null || lease.Kind != WorkKind.Treat || lease.State == LeaseState.Parked || lease.Bot is not Character holder) { continue; }
                leases++;
                var p = PatientOf(lease);
                if (p == null || p.Removed || p.IsDead) { continue; }
                n++;
                foreach (var (other, path) in OtherCaregivers(p, holder))
                {
                    var key = (p.ID, (int)other.ID);
                    twoNow.Add(key);
                    if (!twoSeen.TryGetValue(key, out var w)) { twoSeen[key] = (now, path); continue; }
                    if (now - w.Since <= TwoCaregiversFor || twoSaid.ContainsKey(p.ID)) { continue; }
                    string text = $"{p.Name} 同時有兩個照顧者：{holder.Name}（救治租約）、{other.Name}（{w.Path}），{now - w.Since:0} 秒";
                    twoSaid[p.ID] = text;
                    Audit.Count(Audit.Mechanism.Treat, "兩個照顧者");
                    Audit.Note(Audit.Category.Duplicate, Audit.Mechanism.Treat, $"兩個照顧者:{p.ID}", text);
                }
            }
            foreach (var key in twoSeen.Keys.Where(k => !twoNow.Contains(k)).ToList()) { twoSeen.Remove(key); }
            CaregiversWatched = n;
            // The input is the unparked Treat leases: none all round is a calm round; leases without a patient found is miswiring.
            Audit.Watched(Audit.Mechanism.Treat, "照顧者監看", n, leases);
        }

        /// <summary>Who else a path sends to this patient besides the lease's holder, and the path's words.</summary>
        private static IEnumerable<(Character Other, string Path)> OtherCaregivers(Character p, Character holder)
        {
            if (p.AIController is HumanAIController own && own.ObjectiveManager.CurrentObjective is AIObjectiveSeekCare &&
                Casualty.Partner(p) is Character partner && partner != holder)
            {
                yield return (partner, "傷兵後送去找的照顧者：Casualty.Caregiver 退回");
            }
            if (Surgery.Walking(p) && Casualty.Caregiver(p) is Character judge && judge != holder)
            {
                yield return (judge, "走去病床時判斷的照顧者：Surgery.Walk");
            }
            foreach (var c in Character.CharacterList)
            {
                if (c == p || c == holder || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai || MedicDuty.RescueTarget(ai) != p) { continue; }
                // Designed: a player's first-aid order, the proximity net's assist on a life, a carrier or a drag to a bed.
                if (ai.ObjectiveManager.HasOrder<AIObjectiveRescueAll>() || (LifeAtStake(p) && Near(c, p)) || Surgery.Dragging(c, p) ||
                    Leases.Holder(new WorkKey(WorkKind.Carry, p.ID))?.Bot == c)
                {
                    continue;
                }
                yield return (c, WorldState.IsCaregiver(c) && MedicDuty.FreeFor(c, p) ? "空閒的醫官也去救：MedicDuty.HasFreeMedicFor" : "另一個 bot 也在救：急救規則");
            }
        }
    }
}
