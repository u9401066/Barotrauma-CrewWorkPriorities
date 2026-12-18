using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A combat swap's state (SPEC section 3, the per-bot machine).</summary>
    internal enum GearState
    {
        /// <summary>Nothing (a record leaves the table when it gets here).</summary>
        Idle,
        /// <summary>The planner picked the armour: reserved, the lease asked.</summary>
        Claimed,
        /// <summary>Walking to it; the trip is rechecked every second.</summary>
        Fetching,
        /// <summary>The armour is on, the record written in the same frame.</summary>
        Worn,
        /// <summary>The armour left the slot by something else (a diving suit put over it, a hand-over).</summary>
        Displaced,
        /// <summary>Quiet long enough: the change back waits for its gate and a free trip slot.</summary>
        RestoreDue,
        /// <summary>Changing back: the everyday garment on, the armour into its cabinet.</summary>
        Restoring,
        /// <summary>The armour is off but not home: carried back to its cabinet.</summary>
        Returning,
        /// <summary>Left to the everyday swaps (the armour fits in peace, the garment is gone, or three fails).</summary>
        HandedOver,
        /// <summary>The bot died or left, or the round ended.</summary>
        Dropped,
    }

    /// <summary>
    /// 2.21.3 (feature B, &lt;GearFixes&gt;): the combat loadout. When we are boarded (T1), a hostile crew's craft is closing (T2)
    /// or the monster alarm sounds (T3, off by default), the bots that will fight (security; with none, the lowest &lt;Arm
    /// rank&gt;; never a medic or a fixer) put on the best armour and helmet nearby, only when they get there before contact
    /// and aren't fighting yet. Every swap is a record (one per bot and slot) that ends only by changing back, being handed to
    /// the everyday swaps, death or the round's end (armour the everyday swaps can't see is never handed to them and is
    /// changed back next round, review fix 1); after a quiet spell (never before the armory's weapon return) the bot
    /// changes back and the armour goes home. One trip at a time per bot (a managed slot), an errand lease for each trip.
    /// </summary>
    internal static partial class CombatGear
    {
        /// <summary>The module: a 1 Hz update from any bot's sort, the round reset, the round report line.</summary>
        internal static Module Register()
        {
            Audit.Report(Mechanism, RoundLine);
            return new Module("戰備換裝")
            {
                Tick = (m, c) => Update(),
                Reset = Reset,
            };
        }

        /// <summary>One combat swap of one slot of one bot.</summary>
        internal sealed class GearRecord
        {
            /// <summary>Who.</summary>
            public Character Bot;
            /// <summary>Which slot (head, outer or inner clothes).</summary>
            public InvSlotType Slot;
            /// <summary>Where the record is.</summary>
            public GearState State;
            /// <summary>Game seconds the state was entered.</summary>
            public double Since;
            /// <summary>The armour.</summary>
            public Item Armour;
            /// <summary>Where the armour was taken from (its cabinet; null: loose).</summary>
            public ItemContainer Origin;
            /// <summary>The garment worn in the slot before (null: nothing).</summary>
            public Item Everyday;
            /// <summary>Where the swap left the everyday garment: the armour's cabinet, or null for the bot's backpack.</summary>
            public ItemContainer EverydayAt;
            /// <summary>What the swap moved out of the old pockets (item, from, to).</summary>
            public List<(Item Item, ItemInventory From, ItemInventory To)> Pockets = new List<(Item, ItemInventory, ItemInventory)>();
            /// <summary>The fight it belongs to (<see cref="fightId"/> when it started).</summary>
            public int Fight;
            /// <summary>What started it: "登艦", "敵船接近", "怪物警報".</summary>
            public string Purpose;
            /// <summary>The trip under way (fetching or changing back), if any.</summary>
            public AIObjectiveChangeClothes Trip;
            /// <summary>The return trip, if any.</summary>
            public AIObjectiveContainItem Return;
            /// <summary>Where the armour goes home: R-b's cabinet or the return trip's.</summary>
            public ItemContainer Home;
            /// <summary>The fetch: game seconds it started, the walk it was given (s) and the contact predicted (s).</summary>
            public double TripStart;
            public float Eta, Contact;
            /// <summary>Game seconds an intruder first came within 300 px of the bot after the trip started (NaN: not yet).</summary>
            public double Met = double.NaN;
            /// <summary>Why the 1 Hz check stops the trip (null: go on).</summary>
            public string AbortWhy;
            /// <summary>Game seconds the change back first became due (NaN: not yet).</summary>
            public double DueAt = double.NaN;
            /// <summary>Why the change back waits now (null: it doesn't).</summary>
            public string Waiting;
            /// <summary>Failed attempts at changing back.</summary>
            public int Fails;
            /// <summary>Where the armour went when it left the slot, in words (DISPLACED).</summary>
            public string Displaced;
            /// <summary>Game seconds the armour went on.</summary>
            public double WornAt = double.NaN;
            /// <summary>A change back put off (armour Outfit can't see, still on): not before this, why, and the wait (doubles up to 10 min).</summary>
            public double RetryAt = double.NegativeInfinity;
            public string RetryWhy;
            public double Backoff;
            /// <summary>2.22.7 (K3): a built trip waiting for the board's grant (CombatGear.Board.cs; null: none).</summary>
            public PendingTrip Pending;
        }

        /// <summary>The records by bot and slot.</summary>
        private static readonly Dictionary<(Character, InvSlotType), GearRecord> records = new Dictionary<(Character, InvSlotType), GearRecord>();
        /// <summary>Items a bot gave up on lately (60 s).</summary>
        private static readonly Dictionary<(Character, Item), double> skipped = new Dictionary<(Character, Item), double>();
        /// <summary>Per bot: when it last changed back, and whether its next change back waits the flap quiet.</summary>
        private static readonly Dictionary<Character, (double At, bool Flap)> restored = new Dictionary<Character, (double, bool)>();
        /// <summary>Swaps per bot, slot and fight (at most one, IB6).</summary>
        private static readonly HashSet<(Character, InvSlotType, int)> swapped = new HashSet<(Character, InvSlotType, int)>();

        private const double UpdateInterval = 1.0;
        /// <summary>A bot leaves a given-up item alone this long.</summary>
        private const double SkipTime = 60.0;
        /// <summary>An intruder this close to the bot (px) is contact (M-B5, the contact sample).</summary>
        internal const float ContactRange = 300f;

        private static double nextUpdate;
        /// <summary>Dev hooks: a contact clock (s) used instead of the real one, and the quiet Q (s) used instead of the settings' (negative: off).</summary>
        internal static float TestContact = -1f, TestQuiet = -1f;
        /// <summary>The round counter (the monitors forget their memory when it changes).</summary>
        internal static int Round { get; private set; }

        /// <summary>
        /// A new round: the records are dropped; armour the everyday swaps can't see that is still on carries its mark into
        /// the new round, where <see cref="Adopt"/> makes it a change back again (review fix 1).
        /// </summary>
        private static void Reset()
        {
            records.Clear();
            skipped.Clear();
            restored.Clear();
            swapped.Clear();
            steps.Clear();
            ResetPlan();
            ResetGuards();
            ResetLog();
            nextUpdate = 0;
            TestContact = TestQuiet = -1f;
            Round++;
        }

        /// <summary>The live records (read-only view for the monitors and the live check).</summary>
        internal static IReadOnlyCollection<GearRecord> Records => records.Values;

        /// <summary>The record of a bot's slot (null: none).</summary>
        internal static GearRecord RecordOf(Character c, InvSlotType slot) => c != null && records.TryGetValue((c, slot), out var r) ? r : null;

        /// <summary>The slot is the combat loadout's: a live record on it (Outfit, Loadout's &lt;Wear&gt; and their swaps leave it alone).</summary>
        internal static bool Holds(Character c, InvSlotType slot) => RecordOf(c, slot) != null;

        /// <summary>The armour a live record has on in that slot (null: none, or it isn't on).</summary>
        internal static Item HeldItem(Character c, InvSlotType slot) =>
            RecordOf(c, slot) is GearRecord r && r.Armour != null && c.Inventory?.GetItemInLimbSlot(slot) == r.Armour ? r.Armour : null;

        /// <summary>The item is armour a live record has on this bot.</summary>
        internal static bool HoldsItem(Character c, Item item) =>
            item != null && c != null && records.Values.Any(r => r.Bot == c && r.Armour == item);

        /// <summary>
        /// A trip of this feature is planned or under way for the bot (the everyday swaps wait: one clothes trip per bot).
        /// Review fix 2: a change back that only waits (due, put off, displaced, between steps) no longer holds every slot of
        /// the bot, up to the whole round: only its own slot is held (<see cref="Holds"/>), and the change back waits for an
        /// everyday trip to end (Gate).
        /// </summary>
        internal static bool Busy(Character c) =>
            c != null && records.Values.Any(r => r.Bot == c && (r.Pending != null || r.State is GearState.Claimed or GearState.Fetching or GearState.Returning ||
                (r.State == GearState.Restoring && r.Trip != null)));

        /// <summary>One line for cwp_status: the records by state (with why a change back waits or was put off).</summary>
        internal static string Summary()
        {
            if (records.Count == 0) { return $"戰備換裝：{(Fixes.GearCombat.On ? "待命" : "關閉")}，沒有換上的護甲"; }
            double now = Timing.TotalTime;
            return "戰備換裝：" + string.Join("、", records.Values.Select(r => $"{r.Bot.Name} {SlotWords(r.Slot)} {r.Armour?.Name}（{StateWords(r.State)}" +
                (now < r.RetryAt ? $"；延後：{r.RetryWhy}" : r.Waiting != null ? $"；等：{r.Waiting}" : "") + "）"));
        }

        /// <summary>
        /// Once a second: the triggers, the records (each state's checks, DISPLACED, the change back), then the planner. The
        /// change back never asks the combatgear switch (IB5): a record made before it was turned off still changes back.
        /// </summary>
        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = Timing.TotalTime;
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            WorldState.Refresh();
            Triggers(now);
            Adopt(now);
            foreach (var r in records.Values.ToList())
            {
                try { Step(r, now); }
                catch (Exception e) { ModLog.Error("CombatGear.Step", e); }
            }
            foreach (var key in skipped.Where(s => s.Value <= now).Select(s => s.Key).ToList()) { skipped.Remove(key); }
            if (Fixes.GearCombat.On && (t1 || t2 || t3)) { Plan(now); }
        }

        /// <summary>One record's second, by its state.</summary>
        private static void Step(GearRecord r, double now)
        {
            if (r.Bot == null || r.Bot.Removed || r.Bot.IsDead)
            {
                Drop(r, r.Bot != null && r.Bot.IsDead ? "陣亡未換回" : "人不在了", now);
                return;
            }
            // A player took the character over (or it left the crew): its gear is theirs now, no trip is added to it (review).
            if (r.Bot.IsPlayer || !r.Bot.OnOurTeam())
            {
                Drop(r, "玩家接手", now);
                return;
            }
            switch (r.State)
            {
                case GearState.Claimed:
                case GearState.Fetching:
                    StepTrip(r, now);
                    break;
                case GearState.Worn:
                case GearState.RestoreDue:
                    if (CheckDisplaced(r, now)) { break; }
                    StepWorn(r, now);
                    break;
                case GearState.Displaced:
                    StepDisplaced(r, now);
                    break;
                case GearState.Restoring:
                    StepRestoring(r, now);
                    break;
                case GearState.Returning:
                    StepReturning(r, now);
                    break;
                default:
                    records.Remove((r.Bot, r.Slot));
                    break;
            }
            WatchContact(r, now);
        }

        /// <summary>Moves a record to a state (logged by the caller).</summary>
        private static void Enter(GearRecord r, GearState state, double now)
        {
            r.State = state;
            r.Since = now;
        }

        /// <summary>Ends a record (IDLE, HANDED_OVER or DROPPED): it leaves the table; its trips are taken off the bot.</summary>
        private static void End(GearRecord r, GearState state, double now)
        {
            r.Pending = null;
            DropTrip(r, TripEnd.Removed, StateWords(state));
            Unmark(r.Armour);
            steps.Remove(r);
            Outfit.Unreserve(r.Everyday, r.Bot);
            Outfit.Unreserve(r.Armour, r.Bot);
            if (r.Return != null && ManagerOf(r.Bot) is AIObjectiveManager m && m.Objectives.Contains(r.Return)) { Executor.Trips.Drop(m, r.Return, TripEnd.Removed, StateWords(state)); }
            r.Return = null;
            Enter(r, state, now);
            if (records.TryGetValue((r.Bot, r.Slot), out var live) && live == r) { records.Remove((r.Bot, r.Slot)); }
        }

        /// <summary>Takes the record's trip off the bot (if it is still on it), recorded with why.</summary>
        private static void DropTrip(GearRecord r, TripEnd end, string why)
        {
            var trip = r.Trip;
            r.Trip = null;
            if (trip == null || ManagerOf(r.Bot) is not AIObjectiveManager m || !m.Objectives.Contains(trip)) { return; }
            Executor.Trips.Drop(m, trip, end, why);
        }

        /// <summary>A record ends by death, removal or the round's end (DROPPED): counted and logged.</summary>
        private static void Drop(GearRecord r, string why, double now)
        {
            if (r.State is GearState.Worn or GearState.RestoreDue or GearState.Restoring or GearState.Displaced)
            {
                Audit.Count(Mechanism, why);
                counts.Unrestored++;
            }
            Note(r, $"紀錄結束（{why}）", now);
            End(r, GearState.Dropped, now);
        }

        /// <summary>The slot in words.</summary>
        internal static string SlotWords(InvSlotType slot) => slot switch
        {
            InvSlotType.Head => "頭部",
            InvSlotType.OuterClothes => "外衣",
            InvSlotType.InnerClothes => "內衣",
            _ => slot.ToString()
        };

        /// <summary>The state in words.</summary>
        internal static string StateWords(GearState state) => state switch
        {
            GearState.Idle => "結束",
            GearState.Claimed => "排定",
            GearState.Fetching => "去拿",
            GearState.Worn => "穿著",
            GearState.Displaced => "移位",
            GearState.RestoreDue => "該換回",
            GearState.Restoring => "換回中",
            GearState.Returning => "送回櫃子",
            GearState.HandedOver => "交給平時換裝",
            _ => "結束（陣亡／回合結束）"
        };
    }
}
