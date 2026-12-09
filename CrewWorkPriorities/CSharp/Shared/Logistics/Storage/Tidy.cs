using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// In peace a bot puts away what it carries for nobody, one stack per trip, into the cabinet
    /// <see cref="Storage.HomeFor"/> names, carried there by a move of our own (2.20.7; before, a target-less vanilla cleanup
    /// gave up within seconds 97% of the time). 2.20.7: tidying is the one that puts things back; what to put back is the
    /// carry ledger's verdict (<see cref="CarryLedger"/>: no live claim, not kept by <see cref="KeptWhy"/>, not a player's
    /// gift or an escort's haul), the bags included (before, only the backpack slots: what the pockets had packed stayed
    /// for good); empties go to <see cref="Empties.Stow"/> first. &lt;Carry ledger="shadow"/"off"&gt;: 2.20.6's choice
    /// (the backpack slots, and only spent tanks, replaced tools and stray ammo from the bags). When full slots block a
    /// restock, it tidies sooner and the medic's extra medicine counts too. A trip that ends is judged by how it ended
    /// (<see cref="Managed.EndOf"/>, Tidy.Trips.cs): called away is no failure; only "no cabinet at all" waits, per kind of
    /// item and place. The module also carries the ledger's section, hook and patch.
    /// </summary>
    internal static partial class Tidy
    {
        internal static Module Register() => new Module("順手整理")
        {
            Reset = Reset,
            // The carry ledger: vanilla's re-equip list and the 10-minute line, per bot.
            Tick = CarryLedger.Tick,
            Sections = new[] { new SettingsSection("Tidy", Settings.Load), new SettingsSection("Carry", CarryLedger.Settings.Load) },
            Patches = p =>
            {
                // Items a player drags into a bot's inventory are kept.
                p.Patch(typeof(CharacterInventory), nameof(CharacterInventory.TryPutItem), typeof(Tidy), postfix: nameof(GivenPostfix),
                    args: new[] { typeof(Item), typeof(int), typeof(bool), typeof(bool), typeof(Character), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                // An equip blocked by the hands or the slot frees it into a bag first (the carry ledger).
                p.Patch(typeof(AIController), nameof(AIController.TakeItem), typeof(CarryLedger), prefix: nameof(CarryLedger.TakeItemPrefix));
            }
        };

        /// <summary>&lt;Tidy&gt;: in peace, bots put away stray items in their backpack slots; sooner when that blocks a restock.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Priority = 20f;
            public static float FullPriority = 45f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 20f);
                FullPriority = r.Float("fullpriority", 45f, Priority, Config.TopPriority);
            }
        }

        private const double ScanInterval = 10.0;
        /// <summary>A tank or cell below this (%) is spent: never the kept spare, and tidied out of a bag.</summary>
        private const float SpentBelow = 50f;
        private const double FailCooldown = 600.0;
        private const double FullNoteInterval = 600.0;
        /// <summary>A trip taking longer than this (seconds) is taken off and judged.</summary>
        private const double TripTimeout = 180.0;
        private const double InterruptNoteInterval = 60.0;
        /// <summary>Within this of the cabinet (pixels) the bot got there.</summary>
        private const float AtCabinet = 250f;

        private static readonly Identifier MedicJob = "medicaldoctor".ToIdentifier();
        private static readonly Identifier MedicalTag = "medical".ToIdentifier();

        private sealed class State
        {
            public double NextScan;
            public AIObjective Objective;
            /// <summary>What the trip carries and where to (Target null: 2.20.6's vanilla cleanup, &lt;Storage homes="false"&gt;).</summary>
            public Item Item, Target;
            public double Started;
            public double FullNoted = double.NegativeInfinity;
            public double InterruptNoted = double.NegativeInfinity;
            /// <summary>2.20.6's per-item wait (&lt;Storage homes="false"&gt; only).</summary>
            public readonly Dictionary<Item, double> Ignored = new Dictionary<Item, double>();
        }

        private static readonly Dictionary<Character, State> states = new Dictionary<Character, State>();
        /// <summary>Items a player put into a bot's inventory, and which bot.</summary>
        private static readonly Dictionary<Item, Character> given = new Dictionary<Item, Character>();

        /// <summary>
        /// Kinds of item with no cabinet at a place, crew-wide, until when: one wait per kind and place, not per item
        /// (2.20.5: stray rounds in a bag were tried one round at a time, a failure every 10 s).
        /// </summary>
        private static readonly Dictionary<(ItemPrefab, HomePlace), double> noPlace = new Dictionary<(ItemPrefab, HomePlace), double>();

        /// <summary>Empties handed to <see cref="Empties.Stow"/>, not handed again for a while.</summary>
        private static readonly Dictionary<Item, double> toEmpties = new Dictionary<Item, double>();
        private const double EmptiesHold = 120.0;

        public static void Reset()
        {
            states.Clear();
            given.Clear();
            noPlace.Clear();
            toEmpties.Clear();
            ResetFire();
            CarryLedger.Reset();
        }

        /// <summary>A player dragged an item into a bot's inventory: the bot keeps it.</summary>
        public static void GivenPostfix(CharacterInventory __instance, Item item, Character user, bool __result)
        {
            try
            {
                if (!__result || item == null || user == null || user.IsBot) { return; }
                if (__instance.Owner is not Character owner || owner == user || !owner.IsBot) { return; }
                Give(item, owner);
            }
            catch (Exception e) { DebugConsole.NewMessage($"[CWP] Tidy.GivenPostfix 錯誤：{e.Message}", Color.Red); }
        }

        private static State Get(Character character)
        {
            if (!states.TryGetValue(character, out var state))
            {
                state = new State();
                states[character] = state;
            }
            return state;
        }

        /// <summary>A free backpack slot, or a carried stack of the entry with room for one more.</summary>
        internal static bool HasRoom(Character character, GearEntry entry)
        {
            var inv = character.Inventory;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any) { continue; }
                var item = inv.GetItemAt(i);
                if (item == null) { return true; }
                if (entry.Matches(item) && inv.HowManyCanBePut(item.Prefab, i, null) > 0) { return true; }
            }
            return false;
        }

        private static int FreeSlots(CharacterInventory inv)
        {
            int free = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { free++; }
            }
            return free;
        }

        /// <summary>
        /// Starts a trip to put one stray stack away. <paramref name="full"/>: a restock waits for the room
        /// (no scan interval; the medic's spare medicine may go too). <paramref name="nothing"/>: nothing to put away now.
        /// </summary>
        internal static bool TryStart(AIObjectiveManager manager, Character character, Profile profile, IReadOnlyList<CarryEntry> carryList,
            float priority, float above, bool full, double now, out bool nothing)
        {
            nothing = false;
            if (!Settings.Enabled || priority <= above || !WorldState.Holds(Cond.Peace) || DamageControl.Active) { return false; }
            if (!WorldState.HasHands(character, both: true) || character.IsIncapacitated || character.AIController is not HumanAIController ai) { return false; }
            if (character.Inventory is not CharacterInventory inv) { return false; }
            // Getting ready to go out (or out with the player): what it packed (spare tanks, ammo, medicine) is the point.
            if (DivingGear.OrderKeepsGear(manager)) { return false; }
            var state = Get(character);
            if (state.Objective != null) { return false; }
            if (!full)
            {
                if (now < state.NextScan) { return false; }
                state.NextScan = now + ScanInterval;
            }
            // Never in the middle of carrying things around (loading ammo, cleaning up) or of more important work. 2.21: the
            // common part (hands, able, busy above the trip) through the roster.
            var current = manager.CurrentObjective;
            bool legacy = WorldState.HasHands(character, both: true) && !character.IsIncapacitated && !(current != null && current is not AIObjectiveIdle && current.Priority >= priority);
            if (!RosterSweep.Free(character, FreeNeed.Legacy(priority, FreeClaims.None, FreeFlags.BothHands | FreeFlags.AllowOrdered), "Tidy.TryStart", legacy)) { return false; }
            if (current is AIObjectiveLoadItems || current is AIObjectiveCleanupItems || current is AIObjectiveCleanupItem) { return false; }
            // The other home place's things wait for the carry-back (Ownership): no cabinet here may take them.
            var here = HomeScope.PlaceOf(character.Submarine);
            foreach (var item in Junk(character, profile, carryList, ai, inv, full, now))
            {
                if (!HomeScope.MayStore(HomeScope.Origin(item, quiet: true), here)) { continue; }
                // Spent and empty things have their own way out (refill, recycle, the bin); one hand-off per item a while.
                if (toEmpties.TryGetValue(item, out double handed) && now < handed) { continue; }
                if (Empties.Stow(character, item))
                {
                    if (toEmpties.Count > 512) { toEmpties.Clear(); }
                    toEmpties[item] = now + EmptiesHold;
                    CarryLedger.NoteReturn(character, item, now);
                    DebugConsole.NewMessage($"[CWP 攜帶] {character.Name}：{item.Name} 是空的或用完的 → 交給空罐處理（充、回收或空罐箱）", Color.LightBlue);
                    return true;
                }
                if (!Storage.Settings.Homes)
                {
                    if (state.Ignored.TryGetValue(item, out double ignored) && now < ignored) { continue; }
                    Start(manager, character, state, item, null, new AIObjectiveCleanupItem(item, character, manager), priority, now);
                    CarryLedger.NoteReturn(character, item, now);
                    return true;
                }
                if (noPlace.TryGetValue((item.Prefab, here), out double until) && now < until) { continue; }
                var target = Storage.HomeFor(item, character);
                if (target == null)
                {
                    // Nowhere at all at this place: the whole kind waits, with the real reason.
                    noPlace[(item.Prefab, here)] = now + FailCooldown;
                    DebugConsole.NewMessage($"[CWP] {character.Name} 收不好 {item.Name}（{Storage.HomeReason(item)}）→ {FailCooldown / 60:0} 分鐘內{HomeScope.PlaceName(here)}的這種東西都不再試", Color.Orange);
                    continue;
                }
                var move = new AIObjectiveMoveItem(character, item, manager, null, target)
                {
                    TakeWholeStack = true,
                    // Can't put it in: it stays on the bot (judged when the trip ends), never dropped where it stands.
                    DropIfFails = false,
                    Equip = false
                };
                Start(manager, character, state, item, target.Item, move, priority, now);
                Storage.NoteDecision(character, item, target.Item);
                CarryLedger.NoteReturn(character, item, now);
                return true;
            }
            nothing = true;
            return false;
        }

        private static void Start(AIObjectiveManager manager, Character character, State state, Item item, Item target, AIObjective objective, float priority, double now)
        {
            state.Objective = objective;
            state.Item = item;
            state.Target = target;
            state.Started = now;
            NoteTripItem(item);
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Stow, item.Name, priority, Cond.Peace));
        }

        /// <summary>A restock skipped for lack of room (at most every 10 minutes per bot).</summary>
        internal static void NoteFull(Character character, GearEntry entry, double now)
        {
            var state = Get(character);
            if (now < state.FullNoted + FullNoteInterval) { return; }
            state.FullNoted = now;
            DebugConsole.NewMessage($"[CWP] {character.Name} 背包滿了，先不去拿 {entry.Key}（身上的東西都用得到）", Color.Orange);
            Speech.Say(character, Talk.Chatter, Topic.Tidy, $"背包滿了，{entry.Label}先不拿。", "cwpbagfull", 600f);
        }
    }
}
