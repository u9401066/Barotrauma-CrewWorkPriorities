// The crew simulator: what is counted in an evening, and the figures the reports show.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a hand does in a second.</summary>
    internal enum SimDoing { Idle, Walking, Working, Post, Standby, Down }

    /// <summary>The counts of one evening.</summary>
    internal sealed class SimMeter
    {
        private static readonly int Kinds = Enum.GetValues(typeof(SimKind)).Length;
        /// <summary>The boat was lost; crew members who died.</summary>
        public bool BoatLost;
        public int CrewLost;
        /// <summary>Seconds played (less than the evening when the boat was lost).</summary>
        public double Seconds;
        /// <summary>The board: solves, grants, tasks moved to somebody else, tasks left for more urgent ones, taken up again, taken over by a player.</summary>
        public int Solves, Grants, Handovers, Parks, Resumed, PlayerTook;
        /// <summary>Wounds with a clock; seconds the boat was too heavy or a dry compartment full.</summary>
        public int Clocked, Crisis;
        /// <summary>Hand-seconds of work that lacked fuel, ammunition or medicine.</summary>
        public int WentWithout;
        /// <summary>Fights: their number, their seconds, gun-seconds that could have been manned, that were; seconds at battle stations (some after a fight too).</summary>
        public int Fights, FightSeconds, GunsWanted, GunsManned, Alarmed;
        /// <summary>Bots' seconds by what they did (players aren't in it).</summary>
        public readonly double[] Time = new double[6];
        /// <summary>Hand-seconds spent on a task the hand didn't finish and left nothing of; how often work was begun twice.</summary>
        public double Nothing;
        public int Twice;
        /// <summary>Per kind: how many came up, were done, were too late; seconds until somebody was sent, was there, and to done (still open at the end: until then).</summary>
        public readonly int[] CameUp = new int[Kinds], Ended = new int[Kinds], Late = new int[Kinds];
        public readonly List<double>[] ToSent = Lists(), ToHand = Lists(), ToDone = Lists();
        /// <summary>The same for what has a clock or hurts the ship.</summary>
        public readonly List<double> UrgentHand = new List<double>(), UrgentDone = new List<double>();

        private static List<double>[] Lists() => Enumerable.Range(0, Kinds).Select(_ => new List<double>()).ToArray();

        /// <summary>A hole, a fire, something broken or about to run out, a wound with a clock.</summary>
        public static bool Urgent(SimTask t) => t.Kind is SimKind.Seal or SimKind.Fire or SimKind.Device or SimKind.Rods || (t.Kind == SimKind.Care && !double.IsInfinity(t.Deadline));

        /// <summary>One second of one hand.</summary>
        public void Second(SimHand h, SimDoing what) { if (!h.Player) { Time[(int)what]++; } }
        /// <summary>A task came up; somebody is at it; it is done; its time ran out.</summary>
        public void Came(SimKind kind) => CameUp[(int)kind]++;
        public void Hand(SimTask t)
        {
            ToHand[(int)t.Kind].Add(t.First - t.Born);
            if (Urgent(t)) { UrgentHand.Add(t.First - t.Born); }
        }
        public void Finished(SimTask t)
        {
            Ended[(int)t.Kind]++;
            ToDone[(int)t.Kind].Add(t.Done - t.Born);
            if (Urgent(t)) { UrgentDone.Add(t.Done - t.Born); }
        }
        public void Miss(SimKind kind) => Late[(int)kind]++;

        /// <summary>Still open at the end: its times are at least what has passed (left out, whoever leaves work undone would look fast).</summary>
        public void Left(SimTask t, double now)
        {
            if (double.IsNaN(t.First)) { t.First = now; Hand(t); }
            ToDone[(int)t.Kind].Add(now - t.Born);
            if (Urgent(t)) { UrgentDone.Add(now - t.Born); }
        }

        /// <summary>A lease ended without its task being done by this hand: the way is lost, and the work too where the next one starts over.</summary>
        public void ForNothing(SimLease l)
        {
            Nothing += l.Walked + (l.Task.Keeps ? 0f : l.Worked);
            if (l.Worked > 0f) { Twice++; }
        }

        /// <summary>Bots' seconds aboard and awake.</summary>
        public double Awake => Time.Sum() - Time[(int)SimDoing.Down];
        /// <summary>The hours played.</summary>
        public double Hours => Seconds / 3600.0;
        /// <summary>A share of the bots' time, percent.</summary>
        public double Share(SimDoing what) => Awake <= 0 ? 0 : 100.0 * Time[(int)what] / Awake;
    }

    /// <summary>One figure of the reports.</summary>
    internal sealed class SimFigure
    {
        /// <summary>Its name, how it is written, which way is good (-1 lower, 1 higher, 0 neither) and whether it decides a verdict.</summary>
        public string Name = "", Format = "0.00";
        public int Good;
        public bool Decides;
        /// <summary>Reads it from an evening (NaN: nothing to measure).</summary>
        public Func<SimMeter, double> Of = _ => 0;

        private static double Mean(List<double> v) => v.Count == 0 ? double.NaN : v.Average();

        /// <summary>The figures of the comparisons, the ones that decide first.</summary>
        public static readonly SimFigure[] All =
        {
            new SimFigure { Name = "boat lost, % of evenings", Format = "0.0", Good = -1, Decides = true, Of = m => m.BoatLost ? 100 : 0 },
            new SimFigure { Name = "too heavy or a room full, s per hour", Format = "0", Good = -1, Decides = true, Of = m => m.Crisis / m.Hours },
            new SimFigure { Name = "crew lost per evening", Good = -1, Decides = true, Of = m => m.CrewLost },
            new SimFigure { Name = "too late, per hour", Good = -1, Decides = true, Of = m => m.Late.Sum() / m.Hours },
            new SimFigure { Name = "urgent work: first hand, s", Format = "0.0", Good = -1, Decides = true, Of = m => Mean(m.UrgentHand) },
            new SimFigure { Name = "urgent work: done, s", Format = "0.0", Good = -1, Decides = true, Of = m => Mean(m.UrgentDone) },
            new SimFigure { Name = "guns unmanned in a fight, %", Format = "0.0", Good = -1, Decides = true, Of = m => m.GunsWanted == 0 ? double.NaN : 100.0 * Math.Max(0, m.GunsWanted - m.GunsManned) / m.GunsWanted },
            new SimFigure { Name = "other work done, per hour", Format = "0.0", Good = 1, Of = m => Other.Sum(k => m.Ended[(int)k]) / m.Hours },
            new SimFigure { Name = "idle, % of the bots' time", Format = "0.0", Of = m => m.Share(SimDoing.Idle) },
            new SimFigure { Name = "walking, %", Format = "0.0", Good = -1, Of = m => m.Share(SimDoing.Walking) },
            new SimFigure { Name = "job switches per bot and hour", Good = -1, Of = m => m.Awake <= 0 ? double.NaN : (m.Parks + m.Handovers) * 3600.0 / m.Awake },
            new SimFigure { Name = "work for nothing, % of walk and work", Good = -1, Of = m => m.Time[1] + m.Time[2] <= 0 ? 0 : 100.0 * m.Nothing / (m.Time[1] + m.Time[2]) },
            new SimFigure { Name = "out of fuel, rounds, medicine, s/hour", Format = "0", Good = -1, Of = m => m.WentWithout / m.Hours },
            new SimFigure { Name = "begun twice, per hour", Good = -1, Of = m => m.Twice / m.Hours },
        };

        /// <summary>The work that isn't urgent.</summary>
        private static readonly SimKind[] Other = { SimKind.Chore, SimKind.Stock, SimKind.Look, SimKind.Asked, SimKind.Repair };
    }
}
