// contract 2.22.0 (base commit). Owner after fan-out: P2 ledger (P4 adds remedy kinds it needs at the end of RemedyKind).
// Pure: BCL only, no game type, the time is a parameter.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>How a need can be met (2.22 design §3.1): the kinds of remedy, in no particular order.</summary>
    internal enum RemedyKind
    {
        /// <summary>No remedy (an empty one).</summary>
        None = 0,
        /// <summary>Weld a breach shut.</summary>
        Seal,
        /// <summary>Run a pump.</summary>
        Pump,
        /// <summary>Operate a device (switch it on, set it).</summary>
        Operate,
        /// <summary>Repair a device.</summary>
        Repair,
        /// <summary>Get people out of a room before it is lost.</summary>
        Evacuate,
        /// <summary>Shut a door to keep a dry zone dry.</summary>
        ShutDoor,
        /// <summary>Steer the sub upwards.</summary>
        Ascend,
        /// <summary>Move an item where it is needed.</summary>
        Move,
        /// <summary>Make it at a fabricator.</summary>
        Craft,
        /// <summary>Take it apart for materials.</summary>
        Salvage,
        /// <summary>Treat a patient.</summary>
        Treat,
        /// <summary>Carry a person.</summary>
        Carry,
        /// <summary>Put something on (a diving suit).</summary>
        Wear,
        /// <summary>Load something (a turret, a reactor).</summary>
        Load,
        /// <summary>Only advise the players (buy, upgrade): CWP never trades for them.</summary>
        Advise,
        /// <summary>Nobody can: say so (I1).</summary>
        Announce,
        /// <summary>2.22.7 (C0, SPEC-2.22.7 §3.2): put an empty unit into a powered refiller or recharger (oxygen tanks, cells).</summary>
        Refill,
        /// <summary>2.22.7 (C0, §3.2): vanilla's recycle recipe (an empty welding fuel tank and ethanol at a fabricator).</summary>
        Recycle,
        /// <summary>2.22.7 (C0, §3.6, D6): take what the players put in the designated deconstruct bin to the deconstructor.</summary>
        DeconBin,
        /// <summary>2.22.7 (C0, §3.6, D6): move surplus that can be sold into the cabinet the players designated as the sale pile.</summary>
        SalePile,
        /// <summary>
        /// 2.22.8 (C0, SPEC-2.22.8 §3.8 P2, D-8.11): turn up a battery's charging (PowerFeed.Batteries, K3; the Battery stock row's
        /// remedy once K3 changes it from Announce, under &lt;ShipFixes powerfeed&gt;).
        /// </summary>
        Charge,
    }

    /// <summary>One way of meeting a need: what to do, to what, what it gains, what it costs and what the taker needs.</summary>
    internal readonly struct Remedy
    {
        /// <summary>What to do.</summary>
        public readonly RemedyKind Kind;
        /// <summary>Entity id of the item or room it is done to (0: none).</summary>
        public readonly int Target;
        /// <summary>What it gains: seconds won on the driving countdown, or the amount of stock restored.</summary>
        public readonly float Gain;
        /// <summary>The estimated effort, in person-seconds.</summary>
        public readonly float Effort;
        /// <summary>What whoever does it needs (the board's capabilities).</summary>
        public readonly WorkNeeds Needs;

        /// <summary>Builds a remedy.</summary>
        public Remedy(RemedyKind kind, int target, float gain, float effort, WorkNeeds needs = WorkNeeds.None)
        {
            Kind = kind;
            Target = target;
            Gain = gain;
            Effort = effort;
            Needs = needs;
        }
    }

    /// <summary>A need's identity: the stock it is about and a small sub-key; the same gap raised every second has the same key.</summary>
    internal readonly struct NeedKey : IEquatable<NeedKey>
    {
        /// <summary>The stock the need restores or whose countdown it stops.</summary>
        public readonly StockId Stock;
        /// <summary>A sub-key (the device or room it is about when one stock has several; 0 usually).</summary>
        public readonly int Sub;

        /// <summary>Builds a key.</summary>
        public NeedKey(StockId stock, int sub = 0)
        {
            Stock = stock;
            Sub = sub;
        }

        /// <summary>Same stock and sub-key.</summary>
        public bool Equals(NeedKey other) => Stock.Equals(other.Stock) && Sub == other.Sub;

        /// <summary>Same as <see cref="Equals(NeedKey)"/> for a boxed key.</summary>
        public override bool Equals(object obj) => obj is NeedKey other && Equals(other);

        /// <summary>A hash of the two parts.</summary>
        public override int GetHashCode() => Stock.GetHashCode() * 31 + Sub;

        /// <summary>"air:1234#0", for the console and the journal.</summary>
        public override string ToString() => $"{Stock}#{Sub}";
    }

    /// <summary>
    /// What it takes to stop a countdown or bring a stock back to its target (2.22 design §3.1): the driving countdown and
    /// the remedies in order of preference. Idempotent: raised again every second with the same key. In 2.22.0 a need is
    /// recorded in the ledger (cwp_matrix, the monitors) and taken up by the owner the publisher names; the general
    /// need-to-offer conversion comes in 2.22.2.
    /// </summary>
    internal readonly struct Need
    {
        /// <summary>Its identity.</summary>
        public readonly NeedKey Key;
        /// <summary>Why it is needed (a stock top-up's driver is "runs out within the next lead time").</summary>
        public readonly Countdown Driver;
        /// <summary>The ways to meet it, best first (never null).</summary>
        public readonly IReadOnlyList<Remedy> Remedies;
        /// <summary>Seconds left to start the fastest remedy (the driver's clock minus that remedy's time).</summary>
        public readonly float Deadline;
        /// <summary>What it is, in Traditional Chinese ("製氧機沒電：機房一帶 120 秒後沒空氣").</summary>
        public readonly string Label;
        /// <summary>The domain that raised it (stamped by the host: <see cref="From"/>).</summary>
        public readonly string Source;

        /// <summary>Builds a need (the source is stamped by the ledger's writer).</summary>
        public Need(NeedKey key, Countdown driver, IReadOnlyList<Remedy> remedies, float deadline, string label, string source = null)
        {
            Key = key;
            Driver = driver;
            Remedies = remedies ?? Array.Empty<Remedy>();
            Deadline = deadline;
            Label = label ?? "";
            Source = source ?? "";
        }

        /// <summary>The same need, raised by <paramref name="source"/>.</summary>
        public Need From(string source) => new Need(Key, Driver, Remedies, Deadline, Label, source);
    }
}
