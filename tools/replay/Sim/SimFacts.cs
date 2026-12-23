// The crew simulator: what a played evening was made of (tools/evening.py -> tools/samples/evening-*.tsv): how often what came up,
// how long it took, what the crew did. The rates the simulator draws from and the figures it is held against (sim calibrate).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A family of jobs in the played log.</summary>
    internal sealed class SimJobFacts
    {
        /// <summary>Different jobs given per hour.</summary>
        public float PerHour;
        /// <summary>Estimated seconds to get there, and seconds held until done.</summary>
        public SimQuartiles Walk, Held;
        /// <summary>Share of the grants that ended done, and that failed at once.</summary>
        public float Done, AtOnce;
        /// <summary>The winning bid without its walk, points.</summary>
        public float Points;
    }

    /// <summary>The numbers of one played evening.</summary>
    internal sealed class SimFacts
    {
        /// <summary>By place ("sea", "dock") and family.</summary>
        public readonly Dictionary<(string Place, string Family), SimJobFacts> Jobs = new Dictionary<(string, string), SimJobFacts>();
        /// <summary>By place: minutes played, bots, share idle, walking, at a gun or the helm; parks, hand-overs, expired leases and grants per hour.</summary>
        public readonly Dictionary<string, float[]> Places = new Dictionary<string, float[]>(), Moves = new Dictionary<string, float[]>();
        /// <summary>Fights (enemy vessels in them too), enemy vessels, patients noted, breaches and worn devices per hour at sea; the share of the time at sea in a fight; seconds an hour in a flooding crisis.</summary>
        public float Fights, Vessels, Hurt, Breaches, Wear, FightShare, Crisis;
        /// <summary>A fight with an enemy vessel: seconds from its start to the last room it breached, and the rooms it breached.</summary>
        public float VesselSeconds, VesselRooms;
        /// <summary>What one hole lets in per second, in deciles.</summary>
        public float[] Flow = new float[9];
        /// <summary>Seconds of a fight without a vessel; seconds until a worn device was whole again.</summary>
        public SimQuartiles FightSeconds, WearFixed;
        /// <summary>Breaches: holes (median), seconds to the first hand (median), to shut (median and third quartile).</summary>
        public float BreachHoles, BreachHand, BreachShut, BreachShutLate;
        /// <summary>The condition a worn device was reported at.</summary>
        public float WearShare = 0.8f;
        /// <summary>The real way against its estimate (median), and of how many walks.</summary>
        public float Arrive = 1f, ArriveCount;

        /// <summary>Reads the facts file; a row it doesn't know is left out.</summary>
        public static SimFacts Load(string file)
        {
            var f = new SimFacts();
            f.Read(file, dangers: false);
            return f;
        }

        /// <summary>The chores and jobs of one evening with the dangers of another (an older version's log says little of the jobs).</summary>
        public static SimFacts Load(string file, string dangers)
        {
            var f = Load(file);
            f.Read(dangers, dangers: true);
            return f;
        }

        /// <summary>Reads a facts file into this one; only what goes wrong at sea and what the crew did when <paramref name="dangers"/>.</summary>
        private void Read(string file, bool dangers)
        {
            var f = this;
            foreach (string line in File.ReadLines(file))
            {
                if (line.Length == 0 || line[0] == '#') { continue; }
                var c = line.Split('\t');
                float F(int i) => float.Parse(c[i], CultureInfo.InvariantCulture);
                SimQuartiles Q(int i) => new SimQuartiles(F(i), F(i + 1), F(i + 2));
                switch (c[0])
                {
                    case "place": f.Places[c[1]] = new[] { F(2), F(3), F(4), F(5), F(6) }; break;
                    case "moves": f.Moves[c[1]] = new[] { F(2), F(3), F(4), F(5) }; break;
                    case "job" when !dangers: f.Jobs[(c[1], c[2])] = new SimJobFacts { PerHour = F(3), Walk = Q(4), Held = Q(7), Done = F(10), AtOnce = F(11), Points = F(12) }; break;
                    case "fight": (f.Fights, f.FightSeconds, f.FightShare) = (F(1), Q(2), F(5)); break;
                    case "vessel": (f.Vessels, f.VesselSeconds, f.VesselRooms) = (F(1), F(2), F(3)); break;
                    case "hurt": f.Hurt = F(1); break;
                    case "crisis": f.Crisis = F(1); break;
                    case "flow": f.Flow = c.Skip(1).Select((_, i) => F(i + 1)).ToArray(); break;
                    case "breach": (f.Breaches, f.BreachHoles, f.BreachHand, f.BreachShut, f.BreachShutLate) = (F(1), F(2), F(3), F(4), F(5)); break;
                    case "wear": (f.Wear, f.WearFixed, f.WearShare) = (F(1), Q(2), F(5)); break;
                    case "arrive" when !dangers: (f.Arrive, f.ArriveCount) = (F(1), F(2)); break;
                }
            }
        }

        /// <summary>A family's numbers at a place (none in the log: null).</summary>
        public SimJobFacts Of(string place, string family) => Jobs.TryGetValue((place, family), out var j) ? j : null;
    }
}
