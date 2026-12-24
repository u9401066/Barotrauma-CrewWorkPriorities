// The crew simulator: what is to be done, who holds it, who does it.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What a task of the simulated evening is about (the metrics are per kind).</summary>
    internal enum SimKind { Seal, Fire, Care, Device, Rods, Repair, Gun, Watch, Helm, Reserve, Stock, Look, Asked, Chore }

    /// <summary>One thing to do.</summary>
    internal sealed class SimTask
    {
        /// <summary>Its number (the target of its key). Nothing is drawn by it: it counts every task before, so it depends on what the crew did.</summary>
        public int Id;
        /// <summary>What its dice are drawn by: what came up, where and when, whichever set is played (SimRun.Add).</summary>
        public long Luck;
        /// <summary>Its kind.</summary>
        public SimKind Kind;
        /// <summary>A hole, a fire, something broken or about to run out, a wound that had a clock when it came up (stopping the bleeding ends the clock, not the kind of work it was).</summary>
        public bool Urgent;
        /// <summary>The room (index) and place.</summary>
        public int Room;
        public float X, Y;
        /// <summary>When it came up, when somebody was sent, when the first hand was there, when it was done (NaN: not yet).</summary>
        public double Born, Sent = double.NaN, First = double.NaN, Done = double.NaN;
        /// <summary>When its loss happens as things stand (+infinity: no clock); past and not done: missed (once).</summary>
        public double Deadline = double.PositiveInfinity;
        public bool Missed;
        /// <summary>It is over: done, lost or gone.</summary>
        public bool Over;
        /// <summary>Seconds of work left for a hand of middling skill, and in whole; what it is worth in points.</summary>
        public float Left, Whole, Points;
        /// <summary>A hole: what is left of it (1: as it was made), its inflow per second when made, its size against a wall section's whole opening.</summary>
        public float Open = 1f, Flow, Size = 1f;
        /// <summary>Hands it can use (a fire).</summary>
        public int Hands = 1;
        /// <summary>The patient; the device.</summary>
        public SimHand Patient;
        public SimDevice Device;
        /// <summary>The store it fills (-1: none).</summary>
        public int Store = -1;
        /// <summary>How often it failed at once.</summary>
        public int Failed;

        /// <summary>The board's key of its slot.</summary>
        public WorkKey Key(int slot = 0) => Kind switch
        {
            SimKind.Seal => new WorkKey(WorkKind.DamageDuty, Id, 1 * WorkKey.FamilySlots + slot),
            SimKind.Rods => new WorkKey(WorkKind.DamageDuty, Id, 2 * WorkKey.FamilySlots),
            SimKind.Device => new WorkKey(WorkKind.DamageDuty, Id, 4 * WorkKey.FamilySlots),
            SimKind.Fire => new WorkKey(WorkKind.FireTeam, Id, slot),
            SimKind.Care => new WorkKey(WorkKind.Treat, Id),
            SimKind.Gun => new WorkKey(WorkKind.Gun, Id),
            SimKind.Watch => new WorkKey(WorkKind.Gun, Id, 2), // only its seat: the sim has no tethers
            SimKind.Helm => new WorkKey(WorkKind.Helm, Id),
            SimKind.Reserve => new WorkKey(WorkKind.Standby, Id, 1),
            SimKind.Stock => new WorkKey(WorkKind.Restock, Id),
            SimKind.Asked => new WorkKey(WorkKind.Deliver, Id),
            _ => new WorkKey(WorkKind.Job, Id),
        };

        /// <summary>Work put in stays when the hand leaves (a hole half shut, a device half mended, a wound half dressed); else the next one starts over (SimRun.Leave).</summary>
        public bool Keeps => Kind is SimKind.Seal or SimKind.Fire or SimKind.Device or SimKind.Repair or SimKind.Rods or SimKind.Care;
        /// <summary>Someone sits or stands there until told otherwise; it is never "done".</summary>
        public bool Standing => Kind is SimKind.Gun or SimKind.Watch or SimKind.Helm or SimKind.Reserve;
    }

    /// <summary>One crew member: a bot the board may use, or a player who chooses by himself.</summary>
    internal sealed class SimHand
    {
        /// <summary>Its number (the member id) and what the timeline calls it.</summary>
        public int Id;
        public string Name = "";
        /// <summary>A player: never assigned, only asked and counted.</summary>
        public bool Player;
        /// <summary>Skills, 0-100.</summary>
        public float Mechanical, Electrical, Medical, Weapons, Helm;
        /// <summary>Where it is (room index, pixels).</summary>
        public int Room;
        public float X, Y;
        /// <summary>Out cold until this time (+infinity: until treated); dead.</summary>
        public double DownUntil = double.NegativeInfinity;
        public bool Dead;
        /// <summary>Its open wound (null: none).</summary>
        public SimTask Wound;
        /// <summary>What it does now, and for a player the task it chose.</summary>
        public SimLease Doing;
        /// <summary>Since when it has had nothing to do.</summary>
        public double IdleSince;
        /// <summary>Seconds it has stood watch.</summary>
        public float Stood;

        /// <summary>The better of the two repair skills.</summary>
        public float Engineering => System.Math.Max(Mechanical, Electrical);
    }

    /// <summary>Who holds what: the board's lease as far as the rules read it, and the way and work put in.</summary>
    internal sealed class SimLease
    {
        /// <summary>The key, the task and the holder.</summary>
        public WorkKey Key;
        public SimTask Task;
        public SimHand Hand;
        /// <summary>The offer it was last seen with.</summary>
        public WorkOffer Offer;
        public WorkClass Class;
        public LeaseHold Hold;
        public LeaseState State;
        public double GrantedAt, LastBeat, ParkedAt;
        /// <summary>The lease it was parked for.</summary>
        public SimLease ParkedBy;
        public float Worth;
        public bool Live = true;
        /// <summary>Seconds of the way left, and the whole way; the place it started from.</summary>
        public float WayLeft, Way;
        /// <summary>Hand-seconds walked and worked for it.</summary>
        public float Walked, Worked;

        /// <summary>As the rules read it.</summary>
        public LeaseRow Row() => new LeaseRow(Key, Hand.Id, Class, Hold, State, GrantedAt, LastBeat, Worth);
    }

    /// <summary>What an evening is played with.</summary>
    internal sealed class SimOptions
    {
        /// <summary>The boat and the rates.</summary>
        public SimBoat Boat;
        public SimFacts Facts;
        /// <summary>Bots and players aboard.</summary>
        public int Crew = 10, Players = 1;
        /// <summary>The legs of the evening: docked or not, minutes.</summary>
        public List<(bool Dock, float Minutes)> Legs = new List<(bool, float)> { (true, 10f), (false, 30f), (true, 5f), (false, 15f) };
        /// <summary>Which evening's dangers, and how many times as many fights, vessels, fires and accidents as it had.</summary>
        public string Evening = "";
        public float Danger = 1f;
        /// <summary>How much of the played version's jobs that failed at once is played too (0: none, 1: all).</summary>
        public float Fails;
        /// <summary>Keep the timeline.</summary>
        public bool Log;

        /// <summary>In words: "played boat, 10 bots, 1 player, dangers of 1222".</summary>
        public string Words => $"{Boat.Name} boat, {Crew} bots, {Players} player{(Players == 1 ? "" : "s")}, dangers of {Evening}{(Danger == 1f ? "" : $" x {Danger:0.##}")}";
    }
}
