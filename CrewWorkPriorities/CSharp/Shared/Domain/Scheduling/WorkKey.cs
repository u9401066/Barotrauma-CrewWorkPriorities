// target: CrewWorkPriorities/CSharp/Shared/Domain/Scheduling/WorkKey.cs
// contract 2.21.0 (base commit, revision 2). Owner after fan-out: WP1 core-domain. Pure: BCL only, no game type, no clock.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What kind of work a task on the crew work board is (2.21.0). The first eleven are the kinds the board can grant
    /// (&lt;Board kinds&gt;); Help, Cover and Relief are requests made by a bot's mind or a feature for one of them; FireTeam,
    /// DamageDuty, DoorJob and Errand are 2.20 claims registered as leases (phase 3) and still granted by their old owners.
    /// </summary>
    internal enum WorkKind
    {
        /// <summary>No kind (an empty key).</summary>
        None = 0,
        /// <summary>First aid for one patient (one caregiver; the runner who fetches a life-saver during CPR is the separate Help kind).</summary>
        Treat,
        /// <summary>Carrying or dragging one patient to a bed, to air, aboard.</summary>
        Carry,
        /// <summary>A wounded bot going to the caregiver (pinned to that bot).</summary>
        SeekCare,
        /// <summary>A bot treating itself (pinned).</summary>
        SelfCare,
        /// <summary>A battle post or the second gunner at one turret.</summary>
        Gun,
        /// <summary>The standing turret watch.</summary>
        Watch,
        /// <summary>The helm watch (holding the sub while a player is outside, or steering when nobody does).</summary>
        Helm,
        /// <summary>Staying free for care (Sub 0) or damage control (Sub 1): a reserve without an objective of its own.</summary>
        Standby,
        /// <summary>Fetching and putting on a diving suit before it is urgent (pinned).</summary>
        SuitUp,
        /// <summary>Taking a diving suit off and stowing it (pinned).</summary>
        StowSuit,
        /// <summary>The reactor's one owner: its rod change, its controls when it runs hot, dark or on manual (2.27.0: exclusive work, no longer a warden's tether).</summary>
        Fuel,
        /// <summary>A request: bring something to someone who can't leave (the life-saver for a rescuer doing CPR).</summary>
        Help,
        /// <summary>A request: go with a crewmate into a room with a known hostile.</summary>
        Cover,
        /// <summary>A request: take over a continuous task from its holder (Target and Sub name the task: Sub is the old kind).</summary>
        Relief,
        /// <summary>2.20 claim: a member of a fire team.</summary>
        FireTeam,
        /// <summary>2.20 claim: a damage-control duty given by the dispatch.</summary>
        DamageDuty,
        /// <summary>2.20 claim: closing or opening a door for a flood or a fire.</summary>
        DoorJob,
        /// <summary>2.20 claim: any other one-bot job of a feature (a latch: crafting, blood, an ammo run, a trip).</summary>
        Errand,
        /// <summary>2.22.1: the sub watch while docked at home (one bot aboard for the reactor, fires and leaks; a tether).</summary>
        Keep,
        /// <summary>2.22.1: bringing a human player what they asked for or what their fabricator lacks (Sub: the HomeTask).</summary>
        Deliver,
        /// <summary>2.22.1: a home-port job toward a stock or the station (Sub: the HomeTask: stock, craft, surplus, spares, tidy, ...).</summary>
        Restock,
        /// <summary>2.22.2 (C0; K4's BoardJobs): a feature's job solved by the board (Sub: the ErrandSource; the class comes from the offer).</summary>
        Job,
        /// <summary>2.22.2 (C0; K3): one hand of the armed party that boards an enemy vessel where a player fights (Target: the player; Sub: the hand 1..boardhands, ADDENDUM §20.1).</summary>
        Boarding,
        /// <summary>2.22.2 (C0; K3): dragging a downed crew member or player out of an enemy vessel (Target: the downed character).</summary>
        Extract,
    }

    /// <summary>How important a task is; lower is more important. Urgency within a class comes from its clock, never from a rank.</summary>
    internal enum WorkClass
    {
        /// <summary>Someone's life.</summary>
        Life = 0,
        /// <summary>The ship (flooding, power, fire).</summary>
        Ship = 1,
        /// <summary>A station (gun, watch, helm, the reactor warden while nothing is due).</summary>
        Station = 2,
        /// <summary>Helping a crewmate.</summary>
        Support = 3,
        /// <summary>Keeping the sub in order.</summary>
        Upkeep = 4,
        /// <summary>Tidying and other chores (delayed, never refused).</summary>
        Chore = 5,
    }

    /// <summary>What holding a lease of a kind does to a bot.</summary>
    internal enum LeaseHold
    {
        /// <summary>Occupies the bot: at most one per bot.</summary>
        Exclusive,
        /// <summary>Keeps the bot within a walk of a place (the reactor warden): at most one per bot, beside one exclusive lease inside the leash.</summary>
        Tether,
        /// <summary>The bot's own need (self-care, its suit): never blocks other work, ordered by the same scale.</summary>
        Pinned,
        /// <summary>Kept free for a class of work (standby): yields to Life and Ship, refuses Station and below.</summary>
        Reserve,
    }

    /// <summary>A task's identity on the board: kind, the entity it is about (patient, turret, reactor, hull, item id) and a small sub-key.</summary>
    internal readonly struct WorkKey : IEquatable<WorkKey>
    {
        /// <summary>The kind of work.</summary>
        public readonly WorkKind Kind;
        /// <summary>The game entity id of what the work is about (0: none).</summary>
        public readonly int Target;
        /// <summary>A small sub-key (a slot family, the old kind of a relief, 0 usually).</summary>
        public readonly int Sub;

        /// <summary>2.21.1: the sub-key of an open, read-only offer (<see cref="WorkOffer.Advisory"/>: a damage-control threat nobody was sent to).</summary>
        public const int OpenSlot = 255;
        /// <summary>Slots per family of a damage-control duty's leases (the dispatch's duty d uses d × 16 … d × 16 + 15).</summary>
        public const int FamilySlots = 16;

        /// <summary>The sub-key of an open offer of a work family (a damage-control duty; 0 for a fire): <see cref="OpenSlot"/> + family.</summary>
        public static int OpenSub(int family) => OpenSlot + Math.Max(0, family);

        /// <summary>The work family a sub-key names: an open offer's (sub − <see cref="OpenSlot"/>), else a duty slot's (sub ÷ <see cref="FamilySlots"/>).</summary>
        public static int Family(int sub) => sub >= OpenSlot ? sub - OpenSlot : Math.Max(0, sub) / FamilySlots;

        /// <summary>
        /// A lease on <paramref name="held"/> does the work of <paramref name="open"/>: same kind and target, and for a
        /// damage-control duty the same duty (<see cref="Family"/>: a pump duty in the room doesn't seal its breach).
        /// </summary>
        public static bool SameWork(WorkKey held, WorkKey open) =>
            held.Kind == open.Kind && held.Target == open.Target && (held.Kind != WorkKind.DamageDuty || Family(held.Sub) == Family(open.Sub));

        /// <summary>Builds a key; publishers derive it from stable ids, never from list positions.</summary>
        public WorkKey(WorkKind kind, int target, int sub = 0)
        {
            Kind = kind;
            Target = target;
            Sub = sub;
        }

        /// <summary>The empty key.</summary>
        public bool IsEmpty => Kind == WorkKind.None;

        /// <summary>Same kind, target and sub-key.</summary>
        public bool Equals(WorkKey other) => Kind == other.Kind && Target == other.Target && Sub == other.Sub;

        /// <summary>Same as <see cref="Equals(WorkKey)"/> for a boxed key.</summary>
        public override bool Equals(object obj) => obj is WorkKey other && Equals(other);

        /// <summary>A hash of the three parts.</summary>
        public override int GetHashCode() => ((int)Kind * 397 ^ Target) * 31 + Sub;

        /// <summary>"gun:1234/0", as in cwp_board and the dumps.</summary>
        public override string ToString() => $"{WorkKinds.Id(Kind)}:{Target}/{Sub}";
    }

    /// <summary>The fixed facts of each kind: its settings word, its label, its default class and what holding it does.</summary>
    internal static class WorkKinds
    {
        /// <summary>The kinds the board can grant (the default of &lt;Board kinds&gt;; "suit" names SuitUp and StowSuit; 2.22.1 adds keep, deliver, restock).</summary>
        public static readonly WorkKind[] Granted =
        {
            WorkKind.Treat, WorkKind.Carry, WorkKind.SeekCare, WorkKind.SelfCare, WorkKind.Gun, WorkKind.Watch, WorkKind.Helm,
            WorkKind.Standby, WorkKind.SuitUp, WorkKind.StowSuit, WorkKind.Fuel,
            // 2.22.1 母港自主: the sub watch and the home jobs (board-solved; nothing publishes them until the packages do).
            WorkKind.Keep, WorkKind.Deliver, WorkKind.Restock,
            // 2.22.2 (C0): BoardJobs (K4), the boarding party and the extraction (K3); nothing publishes them until the packages do.
            WorkKind.Job, WorkKind.Boarding, WorkKind.Extract,
        };

        /// <summary>The settings and console word of a kind ("treat", "gun", "fuel", ...).</summary>
        public static string Id(WorkKind kind) => kind switch
        {
            WorkKind.SeekCare => "seekcare",
            WorkKind.SelfCare => "selfcare",
            WorkKind.SuitUp => "suitup",
            WorkKind.StowSuit => "stowsuit",
            WorkKind.FireTeam => "fireteam",
            WorkKind.DamageDuty => "duty",
            WorkKind.DoorJob => "door",
            _ => kind.ToString().ToLowerInvariant(),
        };

        /// <summary>The kind's name in the console and the journal (Traditional Chinese).</summary>
        public static string Label(WorkKind kind) => kind switch
        {
            WorkKind.Treat => "救治",
            WorkKind.Carry => "抬人",
            WorkKind.SeekCare => "求醫",
            WorkKind.SelfCare => "自己治療",
            WorkKind.Gun => "砲位",
            WorkKind.Watch => "值班",
            WorkKind.Helm => "駕駛",
            WorkKind.Standby => "待命",
            WorkKind.SuitUp => "穿潛水衣",
            WorkKind.StowSuit => "收潛水衣",
            WorkKind.Fuel => "反應爐",
            WorkKind.Help => "幫忙拿東西",
            WorkKind.Cover => "掩護",
            WorkKind.Relief => "交班",
            WorkKind.FireTeam => "滅火隊",
            WorkKind.DamageDuty => "損管任務",
            WorkKind.DoorJob => "關門",
            WorkKind.Errand => "差事",
            WorkKind.Keep => "留船值班",
            WorkKind.Deliver => "送給玩家",
            WorkKind.Restock => "母港工作",
            WorkKind.Job => "工作",
            WorkKind.Boarding => "登艦",
            WorkKind.Extract => "拖出",
            _ => "無",
        };

        /// <summary>The class a kind has when its publisher doesn't say otherwise.</summary>
        public static WorkClass DefaultClass(WorkKind kind) => kind switch
        {
            WorkKind.Treat or WorkKind.Help or WorkKind.Boarding or WorkKind.Extract => WorkClass.Life,
            WorkKind.Fuel or WorkKind.FireTeam or WorkKind.DamageDuty or WorkKind.DoorJob => WorkClass.Ship,
            WorkKind.Gun or WorkKind.Watch or WorkKind.Helm or WorkKind.Standby or WorkKind.Relief or WorkKind.Keep => WorkClass.Station,
            WorkKind.Carry or WorkKind.SeekCare or WorkKind.SelfCare or WorkKind.Cover or WorkKind.SuitUp or WorkKind.Deliver => WorkClass.Support,
            WorkKind.StowSuit => WorkClass.Chore,
            _ => WorkClass.Upkeep,
        };

        /// <summary>What holding a lease of this kind does (see <see cref="LeaseHold"/>).</summary>
        public static LeaseHold HoldOf(WorkKind kind) => kind switch
        {
            WorkKind.Keep => LeaseHold.Tether,
            WorkKind.SeekCare or WorkKind.SelfCare or WorkKind.SuitUp or WorkKind.StowSuit or WorkKind.Errand => LeaseHold.Pinned,
            WorkKind.Standby => LeaseHold.Reserve,
            _ => LeaseHold.Exclusive,
        };

        /// <summary>Reads a settings word ("suit" gives both suit kinds); false for an unknown word.</summary>
        public static bool TryParse(string word, List<WorkKind> into)
        {
            string w = (word ?? "").Trim().ToLowerInvariant();
            if (w == "suit") { into.Add(WorkKind.SuitUp); into.Add(WorkKind.StowSuit); return true; }
            foreach (WorkKind k in Enum.GetValues(typeof(WorkKind)))
            {
                if (k != WorkKind.None && Id(k) == w) { into.Add(k); return true; }
            }
            return false;
        }
    }
}
