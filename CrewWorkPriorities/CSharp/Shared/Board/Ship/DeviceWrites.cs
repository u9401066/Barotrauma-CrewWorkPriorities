// contract 2.22.8 C0 (SPEC-2.22.8 §3.10 C2); complete in C0 (integrator). The record of CWP's writes to the devices with one
// writer (ShipWrites: doors through DoorGate, the reactor's take-over clear): per device the last
// counted (writer, bot) and when; a different counted writer within ClashWindow is a clash the I7 monitor reports
// (App/Outcomes/Outcomes.SingleWriter.cs). It only records; nothing reads it to decide. Game thread only.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The devices only one writer of CWP's may change (I7). Which files that is: inspect's CWP120, which knows the helm, batteries, pumps and relays too.</summary>
    internal enum ShipWrites
    {
        /// <summary>Doors and hatches.</summary>
        Doors,
        /// <summary>The reactor's controls and fuel.</summary>
        Reactor,
    }

    /// <summary>Two different counted writers on one device within <see cref="DeviceWrites.ClashWindow"/> (I7).</summary>
    internal readonly struct WriteClash
    {
        /// <summary>The device's entity id.</summary>
        public readonly int Device;
        /// <summary>The device's name.</summary>
        public readonly string Name;
        /// <summary>What was written.</summary>
        public readonly ShipWrites Domain;
        /// <summary>The first writer in words, with its bot.</summary>
        public readonly string First;
        /// <summary>The second writer in words, with its bot.</summary>
        public readonly string Second;
        /// <summary>Game seconds of the second write.</summary>
        public readonly double At;

        /// <summary>Builds a clash.</summary>
        public WriteClash(int device, string name, ShipWrites domain, string first, string second, double at)
        {
            Device = device;
            Name = name;
            Domain = domain;
            First = first;
            Second = second;
            At = at;
        }
    }

    /// <summary>2.22.8 (§3.10): CWP's writes to single-writer devices, for invariant I7.</summary>
    internal static partial class DeviceWrites
    {
        /// <summary>Seconds within which two different counted writers on one device clash.</summary>
        public const double ClashWindow = 1.0;
        /// <summary>Clashes kept for the monitor between two of its checks at most.</summary>
        private const int MaxPending = 64;

        /// <summary>The last counted write of a device.</summary>
        private struct Last
        {
            /// <summary>The writer in words.</summary>
            public string Writer;
            /// <summary>The bot (null: a remote write).</summary>
            public Character Bot;
            /// <summary>Game seconds.</summary>
            public double At;
        }

        /// <summary>Device id → its last counted write.</summary>
        private static Dictionary<int, Last> last => Mine.last;
        /// <summary>Clashes the monitor has not read yet.</summary>
        private static List<WriteClash> pending => Mine.pending;

        /// <summary>Writes recorded this round (counted or not).</summary>
        internal static int Recorded { get => Mine.Recorded; private set => Mine.Recorded = value; }
        /// <summary>Clashes this round.</summary>
        internal static int Clashes { get => Mine.Clashes; private set => Mine.Clashes = value; }

        /// <summary>
        /// Records a write to <paramref name="device"/> in <paramref name="domain"/> by <paramref name="writer"/> for
        /// <paramref name="bot"/> (null: remote); <paramref name="counts"/> false for a traversal press (not an I7 writer).
        /// </summary>
        public static void Record(Item device, ShipWrites domain, string writer, Character bot, bool counts, double now)
        {
            if (device == null) { return; }
            Recorded++;
            if (!counts) { return; }
            if (last.TryGetValue(device.ID, out var prev) && now - prev.At < ClashWindow && (prev.Writer != writer || prev.Bot != bot))
            {
                Clashes++;
                if (pending.Count < MaxPending)
                {
                    pending.Add(new WriteClash(device.ID, device.Name, domain, $"{prev.Writer}（{prev.Bot?.Name ?? "遠端"}）",
                        $"{writer}（{bot?.Name ?? "遠端"}）", now));
                }
            }
            last[device.ID] = new Last { Writer = writer, Bot = bot, At = now };
        }

        /// <summary>Moves the clashes not read yet into <paramref name="into"/>.</summary>
        public static void Drain(List<WriteClash> into)
        {
            into.AddRange(pending);
            pending.Clear();
        }
    }
}
