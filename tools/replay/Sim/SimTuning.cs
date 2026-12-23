// The crew simulator: one set of parameters. Weights are overridden by name, as in the replay runner. The stick and the tenure
// are constants of LeaseRules, so another value is not put into the rule but told to it through what it reads. That is exact but for
// rounding, and rounding decides only between equal bids, which Stick=0 makes possible (nothing then sets the holder apart):
//   stick s in place of the rule's r: the holder's bid b becomes b(1+s)/(1+r) (b(1-s)/(1-r) below 0), since the matrix adds r|b|,
//     and the held lease's worth above its class the same, since HeldWorth multiplies it by 1+r;
//   tenure T in place of the rule's R: the lease is said to be granted T-R later, since the rules only ask now - granted < R.
// What stays out of reach this way: ChurnCap, ClearingHouse.Horizon, LeaseRules.ClockLead/ClockWorth (constants read inside the rules).
using System;
using System.Collections.Generic;
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>One set of parameters the simulator plays an evening with.</summary>
    internal sealed class SimTuning
    {
        /// <summary>What it is called in the tables.</summary>
        public string Name = "now";
        /// <summary>The cost model's weights.</summary>
        public Weights W = Weights.Default;
        /// <summary>The share a holder's task is raised by, on the way and at work (LeaseRules.Stick).</summary>
        public float StickWalk = LeaseRules.Stick(LeaseState.Travelling), StickWork = LeaseRules.Stick(LeaseState.Working);
        /// <summary>Seconds a lease is kept against others, by class (LeaseRules.MinTenure).</summary>
        public float TenureLife = LeaseRules.MinTenure(WorkClass.Life), TenureShip = LeaseRules.MinTenure(WorkClass.Ship),
            TenureStation = LeaseRules.MinTenure(WorkClass.Station), TenureOther = LeaseRules.MinTenure(WorkClass.Upkeep);
        /// <summary>Hands kept off the guns in an alarm; below 0: the gunnery's own rule (one; 40 % with damage, 60 % in a crisis; under fire the forecast's).</summary>
        public float Reserve = -1f;
        /// <summary>
        /// What a place in the reserve is worth (Gunnery.ReserveValue, points), and how much of a hand's repair skill counts against it
        /// (Gunnery.StandbyCost: all of it, 100 less the skill as seconds).
        /// </summary>
        public float ReserveValue = 20f, ReserveSkill = 1f;
        /// <summary>Seconds between two solves at most when nothing moved (BoardFixes solvemax).</summary>
        public float SolveMax = 5f;
        /// <summary>The first task's number and the step to the next one: they mean nothing, and <see cref="Sham"/> shows that nothing hangs on them.</summary>
        public int FirstNumber = 1000, NumberStep = 1;

        /// <summary>The present parameters under another name, with other task numbers: must play the very same evenings, or the sets of a comparison aren't dealt the same.</summary>
        public static SimTuning Sham() => new SimTuning { Name = "sham", FirstNumber = 7001, NumberStep = 3 };

        /// <summary>The simulator's own keys, for the help and the errors.</summary>
        public static readonly string[] Keys = { "Stick", "StickWalk", "StickWork", "Tenure", "TenureLife", "TenureShip", "TenureStation", "TenureOther", "Reserve", "ReserveValue", "ReserveSkill", "SolveMax" };

        /// <summary>Sets one parameter: a key above ("Stick" and "Tenure" multiply all of theirs), else a weight by its name.</summary>
        public void Set(string key, float value)
        {
            switch (key)
            {
                case "Stick": StickWalk *= value; StickWork *= value; break;
                case "StickWalk": StickWalk = value; break;
                case "StickWork": StickWork = value; break;
                case "Tenure": TenureLife *= value; TenureShip *= value; TenureStation *= value; TenureOther *= value; break;
                case "TenureLife": TenureLife = value; break;
                case "TenureShip": TenureShip = value; break;
                case "TenureStation": TenureStation = value; break;
                case "TenureOther": TenureOther = value; break;
                case "Reserve": Reserve = value; break;
                case "ReserveValue": ReserveValue = value; break;
                case "ReserveSkill": ReserveSkill = value; break;
                case "SolveMax": SolveMax = Math.Max(1f, value); break;
                default: W = W.Override(key, value); break;
            }
        }

        /// <summary>A value as set now ("Stick" and "Tenure" as the factor 1).</summary>
        public static float Now(string key)
        {
            var t = new SimTuning();
            return key switch
            {
                "Stick" or "Tenure" => 1f,
                "StickWalk" => t.StickWalk,
                "StickWork" => t.StickWork,
                "TenureLife" => t.TenureLife,
                "TenureShip" => t.TenureShip,
                "TenureStation" => t.TenureStation,
                "TenureOther" => t.TenureOther,
                "Reserve" => t.Reserve,
                "ReserveValue" => t.ReserveValue,
                "ReserveSkill" => t.ReserveSkill,
                "SolveMax" => t.SolveMax,
                _ => (float)(typeof(Weights).GetField(key)?.GetValue(Weights.Default) ?? throw new ArgumentException($"no parameter named {key}")),
            };
        }

        /// <summary>"name:Key=1,Other=2" or "Key=1,Other=2" (then named after itself).</summary>
        public static SimTuning Parse(string text)
        {
            int colon = text.IndexOf(':');
            var t = new SimTuning { Name = colon > 0 ? text.Substring(0, colon) : text };
            foreach (string part in text.Substring(colon + 1).Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length != 2) { throw new ArgumentException($"not Key=value: {part}"); }
                t.Set(kv[0].Trim(), float.Parse(kv[1], CultureInfo.InvariantCulture));
            }
            return t;
        }

        /// <summary>The stick wanted in this state.</summary>
        private float Stick(LeaseState state) => state == LeaseState.Travelling ? StickWalk : state == LeaseState.Working ? StickWork : 0f;

        /// <summary>The tenure wanted for this class.</summary>
        private float Tenure(WorkClass cls) => cls switch
        {
            WorkClass.Life => TenureLife,
            WorkClass.Ship => TenureShip,
            WorkClass.Station => TenureStation,
            _ => TenureOther,
        };

        /// <summary>A holder's bid told so that the matrix's own stick gives the wanted one.</summary>
        public BidRow Told(in BidRow bid, LeaseState state)
        {
            float rule = LeaseRules.Stick(state), wish = Stick(state);
            if (rule == wish) { return bid; }
            float factor = bid.Total >= 0f ? (1f + wish) / (1f + rule) : (1f - wish) / (1f - rule);
            return new BidRow(bid.MemberId, bid.Key, bid.Neutral * factor, bid.Personal * factor, bid.Slot, bid.Declined, bid.Volunteer, bid.Reason);
        }

        /// <summary>A lease told so that the rules' own tenure and stick give the wanted ones.</summary>
        public LeaseRow Told(in LeaseRow l)
        {
            float floor = (6 - (int)l.Class) * 1000f, factor = (1f + Stick(l.State)) / (1f + LeaseRules.Stick(l.State));
            float worth = factor == 1f ? l.Worth : floor + Math.Max(0f, Math.Min(999f, l.Worth - floor)) * factor;
            double granted = l.GrantedAt + (Tenure(l.Class) - LeaseRules.MinTenure(l.Class));
            return new LeaseRow(l.Key, l.MemberId, l.Class, l.Hold, l.State, granted, l.LastBeat, worth, l.TetherHull, l.Leash);
        }
    }

    /// <summary>
    /// Chance by seed, stream and count, never by a running number: the count is a second, an arrival's number or a task's <see cref="SimTask.Luck"/>, so one
    /// task more or less in one parameter set doesn't deal another everything after it anew (Sim.Paired tries it before every comparison).
    /// </summary>
    internal readonly struct SimDice
    {
        private readonly ulong seed;

        /// <summary>The dice of one evening.</summary>
        public SimDice(int seed) => this.seed = Mix((ulong)seed * 0x9E3779B97F4A7C15UL + 1UL);

        private static ulong Mix(ulong x)
        {
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }

        /// <summary>A number in [0, 1) that only depends on the seed, the stream and the count.</summary>
        public float Next(SimStream stream, long count, int more = 0) =>
            (Mix(seed ^ Mix((ulong)stream * 0xD6E8FEB86659FD93UL + (ulong)count * 0xA24BAED4963EE407UL + (ulong)more * 0x9FB21C651E98DF25UL)) >> 40) / 16777216f;

        /// <summary>A value drawn from three quartiles: straight lines through them, half the first quartile and one and a half times the last at the ends.</summary>
        public float Quartiles(SimStream stream, long count, in SimQuartiles q, int more = 0)
        {
            float u = Next(stream, count, more) * 4f;
            float[] at = { q.Low * 0.5f, q.Low, q.Middle, q.High, q.High * 1.5f };
            int i = Math.Min(3, (int)u);
            return at[i] + (at[i + 1] - at[i]) * (u - i);
        }
    }

    /// <summary>The streams of chance, one per thing drawn.</summary>
    internal enum SimStream { Crew = 1, Arrive, Pick, Hold, Points, Walk, Fight, Salvo, Hit, Wound, Player, Fire, Fail, Stroll }

    /// <summary>The quartiles of something measured.</summary>
    internal readonly struct SimQuartiles
    {
        /// <summary>A quarter, half and three quarters of the values are below these.</summary>
        public readonly float Low, Middle, High;

        /// <summary>Three quartiles.</summary>
        public SimQuartiles(float low, float middle, float high) => (Low, Middle, High) = (low, middle, high);
    }
}
