// contract 2.22.0 (base commit). Owner after fan-out: P3 invariants (I2 reads Overdue; the self check reads Problems).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One run past its state's timeout: which machine, whose run, the state, how long it has been there and its limit.</summary>
    internal readonly struct MachineLate
    {
        /// <summary>The machine ("傷兵").</summary>
        public readonly string Machine;
        /// <summary>The run's key (an entity id).</summary>
        public readonly int Key;
        /// <summary>Who or what the run is about.</summary>
        public readonly string Who;
        /// <summary>The state, in Traditional Chinese.</summary>
        public readonly string State;
        /// <summary>Seconds in that state so far.</summary>
        public readonly double For;
        /// <summary>The state's timeout, seconds.</summary>
        public readonly float Timeout;

        /// <summary>Builds a record.</summary>
        public MachineLate(string machine, int key, string who, string state, double seconds, float timeout)
        {
            Machine = machine ?? "";
            Key = key;
            Who = who ?? "";
            State = state ?? "";
            For = seconds;
            Timeout = timeout;
        }
    }

    /// <summary>
    /// Every tracked state machine of the round (2.22 design §3.3, invariant I2): they register when they are built, the I2
    /// monitor asks which runs are past their timeout, the self check which specs don't validate, and the round start
    /// forgets every run (<see cref="ForgetRuns"/>, from ShipPicture's Begin).
    /// </summary>
    internal static partial class MachineWatch
    {
        /// <summary>The registered machines (no field initializer: a feature's static tracker may register before this file's statics run).</summary>
        private static ref List<ITracked> all => ref Lasting.all;

        /// <summary>Every registered machine.</summary>
        public static IReadOnlyList<ITracked> All => (IReadOnlyList<ITracked>)all ?? System.Array.Empty<ITracked>();

        /// <summary>Registers a machine (its constructor does).</summary>
        internal static void Register(ITracked machine)
        {
            if (machine == null) { return; }
            (all ??= new List<ITracked>()).Add(machine);
        }

        /// <summary>2.22.10 (review departure-7): a tracker rebuilt with new settings leaves the list (one entry per machine).</summary>
        internal static void Unregister(ITracked machine)
        {
            if (machine != null) { all?.Remove(machine); }
        }

        /// <summary>Every run past its state's timeout at <paramref name="now"/>.</summary>
        public static void Overdue(double now, List<MachineLate> into)
        {
            foreach (var m in All) { m.Overdue(now, into); }
        }

        /// <summary>Every spec that doesn't validate, as "name：problem" lines.</summary>
        public static List<string> Problems()
        {
            var lines = new List<string>();
            foreach (var m in All)
            {
                if (m.Problem != null) { lines.Add(m.Problem); }
            }
            return lines;
        }

        /// <summary>A round starts: every machine forgets its runs and counts. They are the crew's for the session (a spec is checked once), so no class ends its own runs then.</summary>
        internal static void ForgetRuns()
        {
            foreach (var m in All) { m.Reset(); }
        }
    }
}
