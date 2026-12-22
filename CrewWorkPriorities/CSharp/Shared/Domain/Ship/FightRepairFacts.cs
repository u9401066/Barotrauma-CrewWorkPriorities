// 2.25.2 (package F; final review F1, F3, F6, F12, F13). Pure: BCL only. What the balance under fire (FightRepair.cs) is told. Every
// field says what it holds when there is none of it, when it isn't known and when it is full: a flooded ship was once
// forecast afloat because a full compartment, an overweight ship and an unknown attacker were all told as 0.
namespace CrewWorkPriorities
{
    /// <summary>What is known of who attacks.</summary>
    internal enum FightAttacker : byte
    {
        /// <summary>Something breaks the hull and nobody sees what: it goes on for as long as the forecast looks.</summary>
        Unknown,
        /// <summary>Seen, and what is left of it can be counted (<see cref="FightRepairFacts.Attack"/>).</summary>
        Known,
        /// <summary>Silenced or gone: nothing breaks any more, only the holes are left.</summary>
        Silent,
    }

    /// <summary>One compartment: dry rooms joined by open doors, whose water no other compartment's pump takes out. Volumes in the game's units, rates per second.</summary>
    internal struct FightRoom
    {
        /// <summary>Water in it (0: dry), and how much more it takes (0: full).</summary>
        public float Water, Space;
        /// <summary>Holes that count (<see cref="FightRepair"/> welds these; 0: none), and what they would let in while there is room; a full compartment's holes keep their flow, since a pump that lowers it is refilled.</summary>
        public float Holes, Flow;
        /// <summary>Water rising here that no known hole explains (0: none seen): it can't be welded.</summary>
        public float Seep;
        /// <summary>What its own pumps can take out (0: none, broken or without power).</summary>
        public float Pump;
        /// <summary>Its part of what was broken lately (any scale; 0: not hit).</summary>
        public float Hit;
        /// <summary>A ballast tank or airlock: its water weighs, but it isn't a dry room lost.</summary>
        public bool Tank;
    }

    /// <summary>
    /// What <see cref="FightRepair"/> reads of one ship under fire. The attacker is counted in gun-seconds: how long one gun of
    /// this ship needs to silence what is left of it.
    /// </summary>
    internal struct FightRepairFacts
    {
        /// <summary>Hands that can be put at a gun or on the leaks now, the ones already there included (0: nobody).</summary>
        public int Hands;
        /// <summary>Hands the ship needs at something else that kills it first: a reactor about to melt, power, a pump (0: nothing).</summary>
        public int OtherHands;
        /// <summary>Guns that reach the attacker and can shoot, not counting <see cref="GunsFixed"/> (0: none).</summary>
        public int GunsReach;
        /// <summary>Of those, the ones manned now.</summary>
        public int GunsHeld;
        /// <summary>Guns that reach it and can shoot, manned by someone this rule doesn't move (a player, someone under orders).</summary>
        public int GunsFixed;
        /// <summary>People on the leaks this rule doesn't move (a player welding, someone ordered to).</summary>
        public int MendersFixed;
        /// <summary>Hands that carry ammunition while guns are manned.</summary>
        public int Runners;
        /// <summary>Hands needed in rooms that must not be lost (at most this many are kept off the guns, the last gun aside).</summary>
        public int VitalHands;
        /// <summary>Seconds until a hand sent now sits at an unmanned gun.</summary>
        public float GunWalk;
        /// <summary>What is known of the attacker.</summary>
        public FightAttacker Attacker;
        /// <summary>What is left of it in gun-seconds, when <see cref="FightAttacker.Known"/>; not read otherwise.</summary>
        public float Attack;
        /// <summary>Gun-seconds of it one manned gun takes per second (1: as expected; what was measured pulls it there).</summary>
        public float GunRate;
        /// <summary>The same by what the guns have shown alone (0: nothing yet). A ship that is too heavy already is forecast with this one: no hands on a hope.</summary>
        public float GunProven;
        /// <summary>Inflow the attacker adds per second now (0: it breaks nothing); not read when silent.</summary>
        public float DamageRate;
        /// <summary>What a new hole lets in per second (an average; never 0).</summary>
        public float NewHole;
        /// <summary>Seconds one hand needs per hole, the way to it included.</summary>
        public float MendSeconds;
        /// <summary>The compartments, all dry ones and the breached tanks (null or empty: no water can come in).</summary>
        public FightRoom[] Rooms;
        /// <summary>Water the ship still takes before it is too heavy; negative: too heavy by that much already; infinite: no weight sinks it.</summary>
        public float ToHeavy;
        /// <summary>Seconds a ship that is too heavy has until its crush depth (0: it is there; infinite: it rests on something, is docked, or there is no depth).</summary>
        public float SinkSeconds;
        /// <summary>The last forecast had it afloat (the margin to call it so again is wider than the one to lose it).</summary>
        public bool WasAfloat;

        /// <summary>Holes that count, in all compartments.</summary>
        public int Holes
        {
            get
            {
                float n = 0f;
                if (Rooms != null) { foreach (var r in Rooms) { n += r.Flow > 0f ? System.Math.Max(0f, r.Holes) : 0f; } }
                return (int)System.Math.Ceiling(n);
            }
        }
    }

    /// <summary>What becomes of the ship with one split.</summary>
    internal enum FightOutcome : byte
    {
        /// <summary>Lost: every dry room full, or at its crush depth while too heavy.</summary>
        Lost,
        /// <summary>Too heavy or with a flooded compartment, now or for a while, not lost.</summary>
        Heavy,
        /// <summary>Stays afloat with a margin.</summary>
        Afloat,
    }

    /// <summary>One split and its forecast.</summary>
    internal struct FightForecast
    {
        /// <summary>Hands at guns (without the fixed ones).</summary>
        public int Guns;
        /// <summary>What becomes of the ship.</summary>
        public FightOutcome Outcome;
        /// <summary>Seconds the ship lasts (at most <see cref="FightRepair.FightMost"/>), and until the attacker is silenced (at most the same: not in sight).</summary>
        public float Lasts, FightEnds;
        /// <summary>The worst it gets: the share of the way to being lost (0-1).</summary>
        public float Worst;
        /// <summary>A hole that would sink the ship before this fight ends has nobody on it because of the guns (the last gun aside).</summary>
        public bool Owes;
        /// <summary>Seconds of ship per second of fight: what the splits of one outcome are compared by.</summary>
        public float Score => Lasts * (1f - 0.5f * Worst) / System.Math.Max(1f, FightEnds);
    }
}
