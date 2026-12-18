using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The plan itself, on plain data (the self-test feeds it made-up crews and threats): the threats by how soon they
    /// are lost, then each filled greedily with the best free hands; the reactor never gets more than its quota.
    /// </summary>
    internal static partial class Dispatch
    {
        /// <summary>
        /// What a dispatch job is: a breach to seal, the reactor, pumps, a device, the oxygen generator. 2.22.8 (C0,
        /// SPEC-2.22.8 §3.8, K3): PowerFeed, the repair of what cuts a starved important load off its power (appended).
        /// </summary>
        internal enum Duty { None, Seal, Power, Pumps, Device, Air, PowerFeed }

        /// <summary>Vanilla's least chance of success for a repair (AIObjectiveRepairItems.RequiredSuccessFactor).</summary>
        private const float RequiredSkill = 0.4f;
        /// <summary>Seconds to weld a breach shut until measured (a skilled welder with a full tank).</summary>
        internal const float WeldSeconds = 8f;

        /// <summary>
        /// A device job's chance for a bot as vanilla's repairs would act on it: the device among its repair targets, and at
        /// least vanilla's 0.4 for a repair nobody ordered (AIObjectiveRepairItems.GetTargetPriority(item, c, 0.4) and
        /// AIObjectiveRepairItem.GetPriority), unless damage control forces it (an emergency: <see cref="RepairRules"/>
        /// lifts the gate for the bot given that device). Live run 128: the captain at 0.33 got the junction box and never
        /// ranked it above 0. Checked by cwp:selftest.
        /// </summary>
        internal static float RepairChance(float success, bool target, bool forced) => target && (success >= RequiredSkill || forced) ? Math.Max(0.01f, success) : 0f;

        /// <summary>A welder can be given the sealing job: no known breach yet, or one not held back for it. Checked by cwp:selftest.</summary>
        internal static bool CanSealAny(int known, int held) => known == 0 || held < known;

        /// <summary>One damage-control job: a threat with the hands it needs.</summary>
        internal sealed class Job
        {
            public DamageControl.ThreatKind Kind;
            public float Clock = float.PositiveInfinity;
            public int Hands = 1;
            public Item Item;
            public Hull Hull;
            public float Gain;
            /// <summary>The breaches a sealing job is about (null: every welder may take it, as before the seal guard).</summary>
            public List<Gap> Gaps;
            /// <summary>Someone is already picked to run this reactor (<see cref="DamageControl.ReactorHand"/>): only that one gets it.</summary>
            public bool Designated;
            public string Text = "";

            public Duty Duty => DutyFor(Kind);
        }

        /// <summary>The duty a threat's job is (its leases' and open offer's work family, WorkKey.Family).</summary>
        internal static Duty DutyFor(DamageControl.ThreatKind kind) => kind switch
        {
            DamageControl.ThreatKind.Pool or DamageControl.ThreatKind.Buoyancy or DamageControl.ThreatKind.Crush => Duty.Seal,
            DamageControl.ThreatKind.Power or DamageControl.ThreatKind.Meltdown => Duty.Power,
            DamageControl.ThreatKind.Pumps => Duty.Pumps,
            DamageControl.ThreatKind.Air => Duty.Air,
            _ => Duty.Device
        };

        /// <summary>One bot that can be given a job.</summary>
        internal sealed class Hand
        {
            public object Who;
            /// <summary>Seals leaks (its profile, and a welder at hand or aboard).</summary>
            public bool Welds;
            /// <summary>Welding skill, 0-1.</summary>
            public float Seal;
            /// <summary>Its profile runs the pumps.</summary>
            public bool Pumps = true;
            public bool Medic;
            /// <summary>The reactor's picked hand.</summary>
            public bool Designated;
            /// <summary>Chance of success for the job's device (0-1; reactor: at the controls, or repairing it when broken).</summary>
            public Func<Job, float> Skill;
            /// <summary>To the job (px, climbing counts triple).</summary>
            public Func<Job, float> Distance;
            /// <summary>The seal guard gave it one of the sealing job's rooms (null: any welder).</summary>
            public Func<Job, bool> Allotted;
            /// <summary>Not for this bot now: a device in a room with a hostile, and the bot unarmed (null: never).</summary>
            public Func<Job, bool> Barred;
        }

        private static float Work(Job job) => job.Duty switch
        {
            Duty.Seal => WeldSeconds,
            Duty.Pumps => 3f,
            _ => job.Kind == DamageControl.ThreatKind.Meltdown ? 2f : 10f
        };

        /// <summary>Not urgent: hull, then (fire, by the fire team), power, oxygen, the rest.</summary>
        private static int FixedOrder(Job job) => job.Duty switch
        {
            Duty.Seal => 0,
            Duty.Pumps => 1,
            Duty.Power => 2,
            Duty.Air => 3,
            _ => 4
        };

        /// <summary>Least slack first (clock minus the work); beyond the horizon in the fixed order; ties: the biggest gain.</summary>
        internal static List<Job> Sort(IEnumerable<Job> jobs, float horizon) =>
            jobs.OrderBy(j => j.Clock < horizon ? 0 : 1)
                .ThenBy(j => j.Clock < horizon ? j.Clock - Work(j) : FixedOrder(j))
                .ThenByDescending(j => j.Gain)
                .ToList();

        private static bool Same(Job a, Job b) => a.Duty == b.Duty && (a.Duty is Duty.Seal or Duty.Pumps || a.Item == b.Item);

        /// <summary>
        /// Can take the job at all: welds for the leaks (and has one of the job's rooms from the seal guard), runs pumps, is
        /// the reactor's picked hand, can repair the device (skill above 0); and isn't kept off it (unarmed, a hostile in
        /// the device's room; 2.21.0: beyond a tethered bot's leash, which is the only bar a sealing or pumping job can have).
        /// </summary>
        private static bool Qualifies(Hand hand, Job job) => job.Duty switch
        {
            Duty.Seal => hand.Welds && (hand.Allotted?.Invoke(job) ?? true) && !(hand.Barred?.Invoke(job) ?? false),
            Duty.Pumps => hand.Pumps && !(hand.Barred?.Invoke(job) ?? false),
            Duty.Power => (job.Designated ? hand.Designated : (hand.Skill?.Invoke(job) ?? 0.5f) > 0f) && !(hand.Barred?.Invoke(job) ?? false),
            _ => (hand.Skill?.Invoke(job) ?? 0.5f) > 0f && !(hand.Barred?.Invoke(job) ?? false)
        };

        /// <summary>
        /// Who takes which job: <paramref name="keep"/> first (jobs held, see <see cref="Settings.Hold"/>), then the
        /// jobs in order, each with the best free hands it still needs. The reactor gets at most
        /// <paramref name="reactorHands"/> minus those already on it (<paramref name="occupied"/>: players, ordered bots),
        /// the pumps at most <paramref name="pumpHands"/>; with an urgent patient the medics stay with the patients.
        /// </summary>
        internal static Dictionary<object, Job> Plan(List<Job> jobs, List<Hand> crew, int occupied, int reactorHands, int pumpHands, float horizon,
            bool urgentPatient = false, Dictionary<object, Job> keep = null)
        {
            var result = new Dictionary<object, Job>();
            var counts = new Dictionary<Job, int>();
            var sorted = Sort(jobs, horizon);
            var free = crew.Where(h => !(urgentPatient && h.Medic)).ToList();
            int power = occupied, pumps = 0;
            int Count(Job j) => counts.TryGetValue(j, out int n) ? n : 0;
            bool Room(Job j) => Count(j) < j.Hands && (j.Duty != Duty.Power || power < reactorHands) && (j.Duty != Duty.Pumps || pumps < pumpHands);
            void Give(Hand h, Job j)
            {
                result[h.Who] = j;
                counts[j] = Count(j) + 1;
                free.Remove(h);
                if (j.Duty == Duty.Power) { power++; }
                if (j.Duty == Duty.Pumps) { pumps++; }
            }
            if (keep != null)
            {
                foreach (var pair in keep)
                {
                    var hand = free.FirstOrDefault(h => Equals(h.Who, pair.Key));
                    var job = hand == null ? null : sorted.FirstOrDefault(j => Same(j, pair.Value) && Qualifies(hand, j) && Room(j));
                    if (job != null) { Give(hand, job); }
                }
            }
            foreach (var job in sorted)
            {
                while (Room(job))
                {
                    var hand = Pick(job, free);
                    if (hand == null) { break; }
                    Give(hand, job);
                }
            }
            return result;
        }

        private static Hand Pick(Job job, List<Hand> free)
        {
            Hand best = null;
            float bestScore = float.NegativeInfinity;
            foreach (var hand in free)
            {
                if (!Qualifies(hand, job)) { continue; }
                float distance = hand.Distance?.Invoke(job) ?? 0f;
                float skill = hand.Skill?.Invoke(job) ?? 0.5f;
                float score = job.Duty switch
                {
                    // The best welders, near ones first; medics last.
                    Duty.Seal => hand.Seal - distance / 2000f - (hand.Medic ? 10f : 0f),
                    Duty.Power => (hand.Designated ? 100f : 0f) + skill - distance / 20000f,
                    // Whoever is least use at the leaks, nearest.
                    Duty.Pumps => (hand.Welds ? 0f : 10f) - distance / 2000f,
                    // Vanilla's skill threshold first; below it (nobody can) the most skilled.
                    _ => (skill >= RequiredSkill ? 10f : 0f) + skill - distance / 20000f
                };
                if (score <= bestScore) { continue; }
                best = hand;
                bestScore = score;
            }
            return best;
        }

        /// <summary>Other repairs while a known breach still lets water into a dry room: below the leaks (56), whatever the clocks say.</summary>
        internal static float RepairCeiling(float priority, int dryBreaches) => dryBreaches > 0 ? Math.Min(priority, Config.TopPriority - 4f) : priority;
    }
}
