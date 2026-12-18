// 2.22.7 (K3, SPEC-2.22.7 §3.9 "Items", "Jobs", S2, S4; A-7.8, A-7.11): what a wreck or ruin may give (the 2.22.2 item rules
// plus ownership, players' bodies and touches, the site's own machines) and the bundle one salvager takes in one trip.
// Ref R81: Item.cs Illegitimate / SpawnedInNonPlayerOutpostOrSubmarine / IsSalvageMissionItem (v1.15.40.0, 0d8280eb13); a
// wreck's or ruin's items are normally not marked (Submarine.cs marks them only for an outpost), the check stays a guard.
// Ref R83: Inventory.cs HowManyCanBePut(ItemPrefab, int slot, float? condition) :585 and ItemPrefab.GetMaxStackSize(Inventory)
// :1092 (official v1.15.40.0): the room a bot's pockets have for a bundle. Idea only.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (§3.9): the site's salvageable items and the bundles (one trip's load).</summary>
    internal static partial class WreckSalvage
    {
        /// <summary>A player had the item (or its container) in hand or selected this recently: it is theirs to take (§3.9).</summary>
        private const double PlayerWindow = 60.0;
        /// <summary>A typical crew inventory's free pockets (A-7.8: ten Any slots, about half taken by tools and gear).</summary>
        internal const int TypicalPockets = 5;
        /// <summary>Points per expected life a salvaged item prevents (a ledger gap it closes, S4), as the Rest layer's lives weigh.</summary>
        private const float PointsPerLife = 100f;

        /// <summary>Scratch: the open stacks of a bundle being filled (prefab, units left in it).</summary>
        private static readonly List<(ItemPrefab Prefab, int Left)> stacks = new List<(ItemPrefab, int)>();
        /// <summary>Scratch: each candidate's value this publish (the sort reads it).</summary>
        private static readonly Dictionary<Item, float> valueOf = new Dictionary<Item, float>();
        /// <summary>The sort by value, best first (one cached delegate).</summary>
        private static readonly Comparison<Item> ByValue = (a, b) => Value(b).CompareTo(Value(a));

        /// <summary>A site's salvageable items (the 2.22.2 rules and §3.9's additions).</summary>
        private static void ScanSite(Submarine sub, List<Item> into, double now)
        {
            into.Clear();
            valueOf.Clear();
            // Ref R21: Submarine.GetItems(false) is vanilla's filter of the item list by Submarine (contained items included).
            foreach (var item in sub.GetItems(false))
            {
                // 2.22.7 review (salvage-3): an item with no 2.22.2 role still counts when it closes a ledger gap (S4: oxygen
                // tanks, welding fuel, extinguishers); its tally word is 其他.
                if (!EligibleAt(item, sub, now) || (RoleOf(item) == ItemRole.None && StockLedger.GapLives(item.Prefab) <= 0f)) { continue; }
                into.Add(item);
                valueOf[item] = SitePoints(item);
            }
            into.Sort(ByValue);
        }

        /// <summary>
        /// One item of a wreck or ruin: <see cref="Eligible"/> (2.22.2) and §3.9: never on a character of our team or a friendly
        /// team, a character a client controls or controlled this round, a living one (a wreck's corpse, team None or a hostile
        /// team, may be searched); never what a player had within <see cref="PlayerWindow"/> s; never inside one of the site's
        /// machines (a container that is not pickable and is powered or wired).
        /// </summary>
        internal static bool EligibleAt(Item item, Submarine sub, double now)
        {
            if (!Eligible(item, sub)) { return false; }
            if (item.GetRootInventoryOwner() is Character c &&
                (!c.IsDead || SalvageSites.Played(c) || Sides.IsCrew(c) || c.TeamID == CharacterTeamType.FriendlyNPC ||
                 (c.TeamID != CharacterTeamType.None && !Sides.HostileTeam(c.TeamID)))) { return false; }
            if (SalvageSites.PlayerSince(item, now) < PlayerWindow) { return false; }
            for (var container = item.Container; container != null; container = container.Container)
            {
                if (container.GetComponent<Pickable>() == null && (container.GetComponent<Powered>() != null || container.GetComponent<ConnectionPanel>() != null)) { return false; }
            }
            return true;
        }

        /// <summary>The item's value this publish (computed by <see cref="ScanSite"/>; else now).</summary>
        private static float Value(Item item) => valueOf.TryGetValue(item, out float v) ? v : SitePoints(item);

        /// <summary>A site item's Rest points: 2.22.2's (price × shortage weight) plus the ledger gap it closes in lives (S4).</summary>
        private static float SitePoints(Item item) => Points(item) + StockLedger.GapLives(item.Prefab) * PointsPerLife;

        /// <summary>
        /// The lives the items would prevent by closing ledger gaps (S4; the offer's Prevented). 2.22.7 review (ledger-7): each
        /// missing unit counts once in the bundle (StockLedger.SpendGapLives), never once per matching item.
        /// </summary>
        private static float GapLives(List<Item> items)
        {
            StockLedger.BeginSpend();
            float lives = 0f;
            foreach (var item in items) { lives += StockLedger.SpendGapLives(item.Prefab); }
            return lives;
        }

        /// <summary>The room the item lies in (its holder's room on a body).</summary>
        internal static Hull HullOf(Item item) => (item.GetRootInventoryOwner() as Character)?.CurrentHull ?? (item.GetRootInventoryOwner() as Item)?.CurrentHull ?? item.CurrentHull;

        /// <summary>
        /// The bundle led by <paramref name="lead"/> (§3.9 "Jobs", A-7.8): the best items not <paramref name="busy"/> in its room or a
        /// room joined to it by a gap, as many as a typical crew inventory takes: <see cref="TypicalPockets"/> pockets (a stack
        /// of one kind shares a pocket up to its stack size) and one big item in the hands.
        /// </summary>
        private static void Bundle(Item lead, List<Item> ranked, HashSet<Item> busy, List<Item> into)
        {
            into.Clear();
            stacks.Clear();
            into.Add(lead);
            var room = HullOf(lead);
            bool hands = Haul.HandsOnly(lead);
            int pockets = TypicalPockets;
            if (!hands)
            {
                pockets--;
                stacks.Add((lead.Prefab, PocketStack(lead.Prefab) - 1));
            }
            foreach (var item in ranked)
            {
                if (item == lead || busy.Contains(item) || !Near(HullOf(item), room)) { continue; }
                if (Haul.HandsOnly(item))
                {
                    if (hands) { continue; }
                    hands = true;
                    into.Add(item);
                    continue;
                }
                if (Join(item.Prefab)) { into.Add(item); continue; }
                if (pockets == 0) { continue; }
                pockets--;
                stacks.Add((item.Prefab, PocketStack(item.Prefab) - 1));
                into.Add(item);
            }
        }

        /// <summary>A pocket's stack of the kind (ItemPrefab.MaxStackSizeCharacterInventory; unset: MaxStackSize), at least 1.</summary>
        private static int PocketStack(ItemPrefab prefab) => Math.Max(prefab.MaxStackSizeCharacterInventory > 0 ? prefab.MaxStackSizeCharacterInventory : prefab.MaxStackSize, 1);

        /// <summary>The same room, or rooms joined by a gap (an open door or hole between them).</summary>
        private static bool Near(Hull a, Hull b)
        {
            if (a == null || b == null) { return false; }
            if (a == b) { return true; }
            foreach (var gap in a.ConnectedGaps)
            {
                if (gap.linkedTo.Contains(b)) { return true; }
            }
            return false;
        }

        /// <summary>A unit of <paramref name="prefab"/> joins an open stack of the bundle (true) or needs a pocket of its own.</summary>
        private static bool Join(ItemPrefab prefab)
        {
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].Prefab != prefab || stacks[i].Left <= 0) { continue; }
                stacks[i] = (prefab, stacks[i].Left - 1);
                return true;
            }
            return false;
        }

        /// <summary>
        /// At the grant (§3.9, V12): the part of the bundle this bot's inventory takes now, by vanilla's HowManyCanBePut: its
        /// empty pockets, the room left in its own stacks of those kinds, and its hands for one big item (the haul pockets
        /// what the hands hold first). Keeps the bundle's order (the lead first, when it fits).
        /// </summary>
        private static void FitBundle(Character bot, List<Item> bundle, List<Item> into)
        {
            into.Clear();
            stacks.Clear();
            var inv = bot.Inventory;
            if (inv == null) { return; }
            int pockets = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { pockets++; }
            }
            bool hands = false;
            foreach (var item in bundle)
            {
                if (item == null || item.Removed) { continue; }
                if (Haul.HandsOnly(item))
                {
                    if (hands || !SiteFits(bot, item)) { continue; }
                    hands = true;
                    into.Add(item);
                    continue;
                }
                if (Join(item.Prefab)) { into.Add(item); continue; }
                int room = OwnStackRoom(inv, item);
                if (room > 0)
                {
                    stacks.Add((item.Prefab, room - 1));
                    into.Add(item);
                    continue;
                }
                if (pockets == 0) { continue; }
                pockets--;
                stacks.Add((item.Prefab, Math.Max(item.Prefab.GetMaxStackSize(inv), 1) - 1));
                into.Add(item);
            }
        }

        /// <summary>Units of the item's kind the bot's pockets already holding that kind can still take (HowManyCanBePut per slot).</summary>
        private static int OwnStackRoom(CharacterInventory inv, Item item)
        {
            int room = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any || inv.GetItemAt(i) is not Item there || there.Prefab != item.Prefab) { continue; }
                room += inv.HowManyCanBePut(item.Prefab, i, item.Condition);
            }
            return room;
        }

        /// <summary>The bundle holds a heavy diving suit (carried only in hands, never worn, S2).</summary>
        private static bool AnyHeavy(List<Item> items)
        {
            foreach (var item in items)
            {
                if (item.HasTag(Tags.HeavyDivingGear)) { return true; }
            }
            return false;
        }

        /// <summary>Big items (no pocket takes them) in the bundle.</summary>
        private static int Big(List<Item> items)
        {
            int n = 0;
            foreach (var item in items)
            {
                if (Haul.HandsOnly(item)) { n++; }
            }
            return n;
        }
    }
}
