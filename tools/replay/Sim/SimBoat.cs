// The crew simulator (inspect.ps1 sim): the boat. Rooms, ways and devices measured from a real submarine file (tools/boats.py ->
// tools/replay/boats/*.tsv). The walks are the mod's own chart (Domain/Chart/HullGraph), so a bid's seconds are the game's estimate.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One room of the simulated boat.</summary>
    internal sealed class SimRoom
    {
        /// <summary>The file's id.</summary>
        public int Id;
        /// <summary>Middle and size, pixels.</summary>
        public float X, Y, W, H;
        /// <summary>A ballast tank or airlock: its water weighs, but it is no dry room.</summary>
        public bool Tank;
        /// <summary>Its compartment: the rooms joined without a door between them.</summary>
        public int Pool;
        /// <summary>What it is called in the timeline ("room 7 (reactor)").</summary>
        public string Name = "";

        /// <summary>Its volume in the game's units (width by height, as Hull.Volume).</summary>
        public float Volume => W * H;
    }

    /// <summary>One device: its kind (tools/boats.py) and place.</summary>
    internal sealed class SimDevice
    {
        /// <summary>Its number on the boat.</summary>
        public int Id;
        /// <summary>reactor, engine, pump, oxygen, junction, battery, helm, fabricator, gun, store.</summary>
        public string Kind = "";
        /// <summary>The room it stands in (index).</summary>
        public int Room;
        /// <summary>Its place, pixels.</summary>
        public float X, Y;
    }

    /// <summary>A boat of rooms, ways and devices; read once, never changed by a run (runs share it between threads).</summary>
    internal sealed class SimBoat
    {
        /// <summary>The file's name without its ending.</summary>
        public string Name = "";
        /// <summary>The rooms.</summary>
        public SimRoom[] Rooms = Array.Empty<SimRoom>();
        /// <summary>The ways between them, as the chart takes them.</summary>
        public PortalRow[] Ways = Array.Empty<PortalRow>();
        /// <summary>The devices.</summary>
        public SimDevice[] Devices = Array.Empty<SimDevice>();
        /// <summary>How many compartments there are, which rooms each has, whether it is a tank, and its pumps.</summary>
        public int Pools;
        public int[][] PoolRooms = Array.Empty<int[]>();
        public bool[] PoolTank = Array.Empty<bool>();
        public int[] PoolPumps = Array.Empty<int>();
        /// <summary>The volume of each compartment and of all dry ones.</summary>
        public float[] PoolVolume = Array.Empty<float>();
        public float DryVolume;

        /// <summary>Reads a boat's table.</summary>
        public static SimBoat Load(string file)
        {
            var rooms = new List<SimRoom>();
            var ways = new List<(int A, int B, float X, float Y, bool Door)>();
            var devices = new List<(string Kind, int Room, float X, float Y)>();
            foreach (string line in File.ReadLines(file))
            {
                if (line.Length == 0 || line[0] == '#') { continue; }
                var c = line.Split('\t');
                float F(int i) => float.Parse(c[i], CultureInfo.InvariantCulture);
                if (c[0] == "room") { rooms.Add(new SimRoom { Id = (int)F(1), X = F(2), Y = F(3), W = F(4), H = F(5), Tank = c[6] == "1" }); }
                else if (c[0] == "way") { ways.Add(((int)F(1), (int)F(2), F(3), F(4), c[5] == "1")); }
                else if (c[0] == "device") { devices.Add((c[1], (int)F(2), F(3), F(4))); }
            }
            var index = rooms.Select((r, i) => (r.Id, i)).ToDictionary(p => p.Id, p => p.i);
            var boat = new SimBoat
            {
                Name = Path.GetFileNameWithoutExtension(file),
                Rooms = rooms.ToArray(),
                Ways = ways.Select(w => new PortalRow(index[w.A], index[w.B], w.X, w.Y, w.Door, true)).ToArray(),
                Devices = devices.Select((d, i) => new SimDevice { Id = i, Kind = d.Kind, Room = index[d.Room], X = d.X, Y = d.Y }).ToArray(),
            };
            boat.Compartments();
            boat.Names();
            return boat;
        }

        /// <summary>Joins the rooms no door separates (a tank stays a tank).</summary>
        private void Compartments()
        {
            var top = Enumerable.Range(0, Rooms.Length).ToArray();
            int Root(int r) { while (top[r] != r) { r = top[r]; } return r; }
            foreach (var w in Ways) { if (!w.Door && Rooms[w.A].Tank == Rooms[w.B].Tank) { top[Root(w.A)] = Root(w.B); } }
            var roots = Enumerable.Range(0, Rooms.Length).Select(Root).Distinct().ToList();
            Pools = roots.Count;
            for (int r = 0; r < Rooms.Length; r++) { Rooms[r].Pool = roots.IndexOf(Root(r)); }
            PoolRooms = Enumerable.Range(0, Pools).Select(p => Enumerable.Range(0, Rooms.Length).Where(r => Rooms[r].Pool == p).ToArray()).ToArray();
            PoolTank = PoolRooms.Select(p => Rooms[p[0]].Tank).ToArray();
            PoolVolume = PoolRooms.Select(p => p.Sum(r => Rooms[r].Volume)).ToArray();
            PoolPumps = PoolRooms.Select(p => Devices.Count(d => d.Kind == "pump" && p.Contains(d.Room))).ToArray();
            DryVolume = Enumerable.Range(0, Pools).Where(p => !PoolTank[p]).Sum(p => PoolVolume[p]);
        }

        /// <summary>Names each room after the most telling device in it.</summary>
        private void Names()
        {
            string[] order = { "reactor", "helm", "engine", "oxygen", "gun", "fabricator", "battery", "junction", "pump", "store" };
            for (int r = 0; r < Rooms.Length; r++)
            {
                string kind = order.FirstOrDefault(k => Devices.Any(d => d.Room == r && d.Kind == k));
                Rooms[r].Name = Rooms[r].Tank ? $"tank {r}" : kind == null ? $"room {r}" : $"room {r} ({kind})";
            }
        }

        /// <summary>A chart for one run (its walks are filled as they are asked, so each run has its own): a wet room is slow, a burning one is closed.</summary>
        public HullGraph Chart(Func<int, float> water, Func<int, bool> burning, int version) =>
            HullGraph.Build(Rooms.Select((r, i) => new RoomRow(i, r.X, r.Y, water(i), burning(i), burning(i))).ToArray(), Ways, version);
    }
}
