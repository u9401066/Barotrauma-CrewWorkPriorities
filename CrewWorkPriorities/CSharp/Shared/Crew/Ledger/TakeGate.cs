// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills Judge and May to SPEC §5.6; the signatures
// and the delegates are frozen). Callers: P3's takers (Fabrication's output clearing, MedicalCrafting, the stock jobs), P4's
// (Storage, the station's tidying, the surplus), P2's own deliveries. The delegates are wired in App/Wiring.cs.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.27.0: what a player said about a thing by where he put it (<see cref="TakeGate.MarkOf"/>).</summary>
    internal enum PlayerMark
    {
        /// <summary>Nothing: ordinary stock, also what he once put into an ordinary cabinet.</summary>
        None,
        /// <summary>He put it there since the sub docked (at sea: this round): no stock work takes it before she casts off; a rescue may.</summary>
        JustPut,
        /// <summary>In a cabinet nobody touches ("!cabinet keep"): only his own request for that thing opens it.</summary>
        Kept,
    }

    /// <summary>
    /// 不拿玩家的東西 (SPEC §5.6): the one game-side gate every home taker asks before a bot takes an item. It gathers the
    /// facts (TakeFacts) from the game and the delegates below and asks PlayerFirstRule; a refusal is one journal line per
    /// item and taker. Always in force (2.22.9: playerfirst retired); away from home
    /// only "a player has it" and "a player has it open" apply (vanilla already never takes from a player's inventory).
    /// Residents' things (Home &amp; Harbor's content has no resident mark on any container: DescendantContainers.xml's tags
    /// are vanilla's): a dweller's inventory, a workstation, pen or planter and what is in it, and what lies in a pen.
    /// </summary>
    internal static partial class TakeGate
    {
        /// <summary>A human player moved or put down the item within the seconds given (wired: Ownership.PlayerTouchedWithin).</summary>
        public static Func<Item, double, bool> PlayerMovedWithin = (item, seconds) => false;

        /// <summary>
        /// The item is the output of a fabricator or deconstructor run a human player started (wired by P2/P3: Fabrication's
        /// records). It should answer true only within &lt;HomeFixes playerhold&gt; of the run: the gate counts it as made
        /// by a player just now.
        /// </summary>
        public static Func<Item, bool> PlayerMade = item => false;

        /// <summary>2.22.1: the player a <see cref="PlayerMade"/> output is for (wired by Fabrication; null: none known).</summary>
        public static Func<Item, Character> MadeFor = item => null;

        /// <summary>2.22.1: the player who last moved the item (wired: Ownership.PlayerToucher; null: none known).</summary>
        public static Func<Item, Character> MovedBy = item => null;

        /// <summary>The item lies in the designated deconstruct bin (wired by P3: DeconBins.Holds).</summary>
        public static Func<Item, bool> InDeconBin = item => false;

        /// <summary>2.23.0: the item is a piece or the crate of a haul under way (wired: BulkHaul.Claims; 2.26.2: or of a load somebody fetches for the other side, Harbor.Carries).</summary>
        public static Func<Item, bool> Hauled = item => false;

        /// <summary>2.27.0: game seconds since when what a player puts down counts as just put: the stay's start, at sea ever (wired: Harbor.StaySince).</summary>
        public static Func<double> StaySince = () => double.NegativeInfinity;

        /// <summary>On a cabinet nobody but the players touches (set by Storage's cabinet command, saved with the sub).</summary>
        public static readonly Identifier KeepTag = "cwpkeep".ToIdentifier();

        /// <summary>It lies in such a cabinet, or in something in it.</summary>
        public static bool IsKept(Item item)
        {
            for (var box = item?.Container; box != null; box = box.Container) { if (box.HasTag(KeepTag)) { return true; } }
            return false;
        }

        /// <summary>The cabinet is one nobody touches (itself, or the one it stands in): nothing is put into it either (<see cref="HomeScope.MayStore(HomePlace, Item)"/>).</summary>
        public static bool Keeps(Item cabinet) => cabinet != null && (cabinet.HasTag(KeepTag) || IsKept(cabinet));

        /// <summary>What a player said about the thing.</summary>
        public static PlayerMark MarkOf(Item item) =>
            IsKept(item) ? PlayerMark.Kept : PlayerMovedWithin(item, GameClock.Now - StaySince()) ? PlayerMark.JustPut : PlayerMark.None;

        /// <summary>A refusal's journal line (set by PlayerRequests' module: "[CWP 玩家要求] …"; Crew can't write the board's journal).</summary>
        public static Action<string> Journaled = text => { };

        /// <summary>The players' open containers and machines are re-read at most this often (seconds).</summary>
        private const double OpenEvery = 0.5;
        /// <summary>Refusals remembered before the set is cleared (one line per item and taker per round, roughly).</summary>
        private const int ToldMax = 2048;

        /// <summary>What human players have selected (primary and secondary) at the last read.</summary>
        private static HashSet<Item> open => Mine.open;
        /// <summary>Game seconds of the last read of <see cref="open"/>.</summary>
        private static ref double openAt => ref Mine.openAt;
        /// <summary>The refusals already journaled: item id and taker.</summary>
        private static HashSet<(ushort, string)> told => Mine.told;

        /// <summary>Refusals this round (the self check's count).</summary>
        public static int Refused { get => Mine.Refused; private set => Mine.Refused = value; }

        /// <summary>The gate is in force (2.22.9: always, playerfirst retired; kept as a property for its readers).</summary>
        public static bool On => true;

        /// <summary>At home: docked at our own station (the station's and the time rules apply only then).</summary>
        public static bool AtHome => HomeScope.Station != null && HomeScope.Joined;

        /// <summary>
        /// Whether a bot may take the item now, and why not. <paramref name="forPlayer"/>: the player the item is being
        /// brought to (their own request lifts the time hold only). <paramref name="forDeconBin"/>: the bin's own job. 2.23.0: what
        /// a haul by crate counts on is refused as well, except to a player's request (the player comes first). 2.27.0: what lies in a
        /// cabinet nobody touches before all others, a rescue included.
        /// </summary>
        public static PlayerFirstVerdict Judge(Item item, Character forPlayer = null, bool forDeconBin = false)
        {
            if (item == null || item.Removed || !On) { return PlayerFirstVerdict.Free; }
            if (forPlayer == null && IsKept(item)) { return PlayerFirstVerdict.Kept; }
            var facts = Facts(item, AtHome, forPlayer, out bool own);
            var verdict = PlayerFirstRule.Judge(in facts, Fixes.PlayerHold.Value, own, forDeconBin);
            return verdict == PlayerFirstVerdict.Free && forPlayer == null && !forDeconBin && Hauled(item) ? PlayerFirstVerdict.Hauled : verdict;
        }

        /// <summary>A portable kit can carry a short hold down its contents. Fixed and attached furniture never can.</summary>
        internal static bool PortableKit(Item box) => box != null && !box.Removed && box.OwnInventory != null &&
            box.GetComponent<Pickable>() != null && box.GetComponent<Holdable>()?.Attached != true;

        /// <summary>
        /// The takers' question: true when <paramref name="bot"/> may take <paramref name="item"/>; a refusal is journaled
        /// once per item and <paramref name="mechanism"/> (Audit.Mechanism's words).
        /// </summary>
        public static bool May(Item item, Character bot, string mechanism, Character forPlayer = null)
        {
            var verdict = Judge(item, forPlayer, forDeconBin: false);
            if (verdict == PlayerFirstVerdict.Free) { return true; }
            if (verdict == PlayerFirstVerdict.Hauled) { return false; } // nobody's grievance: the haul says what it carries
            Refused++;
            string taker = string.IsNullOrEmpty(mechanism) ? "?" : mechanism;
            if (told.Count > ToldMax) { told.Clear(); }
            if (told.Add((item.ID, taker)))
            {
                Audit.Count(Audit.Mechanism.Request, "不拿玩家的東西");
                Journaled($"不拿 {item.Name}：{PlayerFirstRule.Words(verdict)}（{(bot != null ? bot.Name + "，" : "")}機制：{taker}）");
            }
            return false;
        }

        /// <summary>The facts about the item (away from home only who holds it and who has it open).</summary>
        private static TakeFacts Facts(Item item, bool home, Character forPlayer, out bool own)
        {
            own = false;
            var root = item.GetRootInventoryOwner();
            bool withPlayer = root is Character holder && IsPlayer(holder);
            bool playerOpen = InOpen(item);
            if (!home) { return new TakeFacts(withPlayer, playerOpen, double.PositiveInfinity, false, false, false); }
            bool made = PlayerMade(item);
            double hold = Fixes.PlayerHold.Value;
            bool recent = made || PlayerMovedWithin(item, hold);
            own = forPlayer != null && (!recent || (made ? MadeFor(item) : MovedBy(item)) == forPlayer);
            // Inspect the current chain only. Taking a tool out of a bag does not stamp its siblings, and a
            // request cannot lift another player's hold on the tool or any enclosing kit. MarkOf stays item-only.
            if (hold > 0 && root is not Character && (!recent || own))
            {
                for (var box = item.Container; PortableKit(box); box = box.Container)
                {
                    if (!PlayerMovedWithin(box, hold)) { continue; }
                    recent = true;
                    if (own && MovedBy(box) != forPlayer) { own = false; }
                    if (!own) { break; }
                }
            }
            own &= recent;
            double ago = recent ? 0.0 : double.PositiveInfinity;
            return new TakeFacts(withPlayer, playerOpen, ago, made, Resident(item, root), InDeconBin(item));
        }

        /// <summary>A human player's character (alive or not: a player's body is still theirs).</summary>
        private static bool IsPlayer(Character c) => c != null && !c.Removed && c.IsPlayer && c.IsHuman;

        /// <summary>The item, or a container it is in (up the chain), is selected by a human player now.</summary>
        private static bool InOpen(Item item)
        {
            RefreshOpen();
            if (open.Count == 0) { return false; }
            for (var at = item; at != null; at = at.Container)
            {
                if (open.Contains(at)) { return true; }
            }
            return false;
        }

        /// <summary>Re-reads what every living human player has selected, at most every <see cref="OpenEvery"/> seconds.</summary>
        private static void RefreshOpen()
        {
            double now = GameClock.Now;
            if (now - openAt < OpenEvery && now >= openAt) { return; }
            openAt = now;
            open.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (!Players.Present(c)) { continue; }
                if (c.SelectedItem is Item a && !a.Removed) { open.Add(a); }
                if (c.SelectedSecondaryItem is Item b && !b.Removed) { open.Add(b); }
            }
        }

        /// <summary>A resident's: on a dweller, in or of a Home &amp; Harbor workstation, pen or planter, or lying loose in a pen.</summary>
        private static bool Resident(Item item, Entity root)
        {
            if (root is Character owner && HomeScope.IsDweller(owner)) { return true; }
            if (HomeScope.IsHarborMachine(item)) { return true; }
            return item.ParentInventory == null && item.CurrentHull is Hull hull && HomeScope.IsPen(hull);
        }
    }
}
