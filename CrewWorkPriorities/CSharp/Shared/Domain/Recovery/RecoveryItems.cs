// contract 2.22.5 C0 (SPEC-2.22.5 §3.2, §4.1). Owner after fan-out: K2. The enums are frozen (append only). Pure: BCL and
// this mod's Domain types only, no game type, no clock, no mutable static state.
namespace CrewWorkPriorities
{
    /// <summary>What one checklist item is about (2.22.5 §3.2; append only).</summary>
    internal enum RecoveryItemKind : byte
    {
        /// <summary>A door the crew shut for water or fire, to be opened again (R3; subject: the door item's id).</summary>
        Doors,
        /// <summary>A hit room to be looked at again (R4; subject: the hull's id).</summary>
        Survey,
        /// <summary>Suits donned during the incident, to be stowed (R5; subject 0).</summary>
        Suits,
        /// <summary>Extinguishers out of their brackets since the fire (R8; subject: the fire's hull id).</summary>
        Extinguishers,
        /// <summary>Loaders still needing ammunition (AmmoStock; subject 0).</summary>
        Reload,
        /// <summary>Armour still to be put back (CombatGear; subject 0).</summary>
        Armour,
        /// <summary>Batteries below target and a reactor left on manual after a blackout (R6, report only; subject 0).</summary>
        Power,
        /// <summary>Welding tools low on fuel aboard (report only; subject 0).</summary>
        Welders,
        /// <summary>Oxygen tanks below the stock target (report only; subject 0).</summary>
        Tanks,
        /// <summary>Known breaches left (report; subject 0).</summary>
        Seal,
        /// <summary>Idle pumps in rooms with water (report; subject 0).</summary>
        Pumps,
        /// <summary>Hurt crew (report; subject 0).</summary>
        Treat,
        /// <summary>What can be brought back from the enemy vessel (report; subject: the vessel's sub id).</summary>
        Salvage,
        /// <summary>Battle doors left shut (report; subject 0).</summary>
        BattleDoors,
    }

    /// <summary>Where one checklist item is (§3.2). Done and Waived are sticky.</summary>
    internal enum ItemStatus : byte
    {
        /// <summary>Not done yet (its publisher may be raised by RecoveryBook.Points).</summary>
        Pending,
        /// <summary>A job for it is on the board (or a publisher was raised for it).</summary>
        Raised,
        /// <summary>Done.</summary>
        Done,
        /// <summary>Not needed or not possible, with a reason (a Waived item without one is a self-check failure).</summary>
        Waived,
    }

    /// <summary>Whether an item holds the checklist open (Gate) or is only reported (Report).</summary>
    internal enum ItemClass : byte
    {
        /// <summary>The checklist completes only when it is Done or Waived.</summary>
        Gate,
        /// <summary>Listed in the completion line; never holds the checklist.</summary>
        Report,
    }

    /// <summary>One item of a checklist; items are shared across checklists by (Kind, Subject).</summary>
    internal struct ChecklistItem
    {
        /// <summary>What it is about.</summary>
        public RecoveryItemKind Kind;
        /// <summary>The thing it is about (a door item id, a hull id, a sub id; 0: the whole ship).</summary>
        public int Subject;
        /// <summary>Gate or Report.</summary>
        public ItemClass Class;
        /// <summary>Where it is.</summary>
        public ItemStatus Status;
        /// <summary>Why it is Waived, or what it waits for (Traditional Chinese; empty: nothing to say).</summary>
        public string Why;
        /// <summary>How many are done (3 of "門 3/5").</summary>
        public int Have;
        /// <summary>How many are wanted (5 of "門 3/5").</summary>
        public int Want;
        /// <summary>
        /// 2.22.5 recheck 3 (r3a-2): Waived for a passing reason (a shortage, not a switch): a relapse or a list newly taking
        /// the item asks it again (RecoveryBook.Reopen, Rebuild).
        /// </summary>
        public bool Transient;
    }

    /// <summary>A probe's answer for one item (RecoveryBook.Probe, once a second per open checklist, Pending/Raised items only).</summary>
    internal readonly struct ItemProbe
    {
        /// <summary>The item's status now.</summary>
        public readonly ItemStatus Status;
        /// <summary>Why (a Waived needs one; Pending may say what it waits for).</summary>
        public readonly string Why;
        /// <summary>How many are done.</summary>
        public readonly int Have;
        /// <summary>How many are wanted.</summary>
        public readonly int Want;
        /// <summary>2.22.5 recheck 3 (r3a-2): a Waived answer for a passing reason (<see cref="ChecklistItem.Transient"/>).</summary>
        public readonly bool Transient;

        /// <summary>Builds an answer.</summary>
        public ItemProbe(ItemStatus status, string why, int have, int want, bool transient = false)
        {
            Status = status;
            Why = why ?? "";
            Have = have;
            Want = want;
            Transient = transient;
        }
    }

    /// <summary>The items' words for the journal and the completion line (2.22.5 §3.2, §10.1).</summary>
    internal static class RecoveryItems
    {
        /// <summary>An item kind in Traditional Chinese ("門", "巡查", "潛水衣").</summary>
        public static string Words(RecoveryItemKind kind) => kind switch
        {
            RecoveryItemKind.Doors => "門",
            RecoveryItemKind.Survey => "巡查",
            RecoveryItemKind.Suits => "潛水衣",
            RecoveryItemKind.Extinguishers => "滅火器",
            RecoveryItemKind.Reload => "補彈",
            RecoveryItemKind.Armour => "護甲",
            RecoveryItemKind.Power => "電力",
            RecoveryItemKind.Welders => "焊槍燃料",
            RecoveryItemKind.Tanks => "氧氣瓶",
            RecoveryItemKind.Seal => "破洞",
            RecoveryItemKind.Pumps => "抽水",
            RecoveryItemKind.Treat => "傷患",
            RecoveryItemKind.Salvage => "可拾回",
            RecoveryItemKind.BattleDoors => "戰鬥關門",
            _ => kind.ToString(),
        };

        /// <summary>The item is finished for the checklist's gate (Done or Waived).</summary>
        public static bool Settled(ItemStatus status) => status == ItemStatus.Done || status == ItemStatus.Waived;
    }
}
