// 2.22.2 (K4, ADDENDUM §23.2): salvage of a cleared enemy vessel. Switch <IncidentFixes salvage>, default OFF (user decision).
// When: only while the vessel's incident is Closed, and only over a finite route (the path cache; none known, nothing goes).
// Where: only that incident's vessel: never our subs or station, an outpost, a friendly or neutral sub (only enemy vessels
// get incidents; the sub test below repeats it), never a hull with an incapacitated hostile in it.
// Not from: a player's body or inventory (dead or alive), any crew member's; a dead enemy NPC's body may be searched.
// What: items a player could pick up by hand, in the roles Weapon, Ammunition, Medical, Suit, Valuable (price at least
// <IncidentFixes salvageminprice>); mission items, hidden or non-interactable items, illegitimate ones never.
// Ref R21: Barotrauma v1.15.40.0 (0d8280eb) Item.cs (Illegitimate, NonInteractable, IsSalvageMissionItem, IgnoreByAI),
// Submarine.cs (only outpost items are marked SpawnedInNonPlayerOutpostOrSubmarine), ItemPrefab.DefaultPrice. API use only.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What may be salvaged from a cleared enemy vessel, and the round's tally (the jobs are in WreckSalvage.Jobs.cs).</summary>
    internal static partial class WreckSalvage
    {
        /// <summary>The report group of the salvage jobs.</summary>
        internal const string Group = "拾回";
        /// <summary>The roles salvaged, in the lines' order.</summary>
        private static readonly ItemRole[] Roles = { ItemRole.Weapon, ItemRole.Ammunition, ItemRole.Medical, ItemRole.Suit, ItemRole.Valuable };
        private static readonly Identifier WeaponTag = "weapon".ToIdentifier();
        private static readonly Identifier HandheldAmmoTag = "handheldammo".ToIdentifier();
        private static readonly Identifier AmmoBoxTag = "ammobox".ToIdentifier();
        private static readonly Identifier MedicalTag = "medical".ToIdentifier();
        private static readonly Identifier DivingTag = "diving".ToIdentifier();
        /// <summary>Items brought home this round by role (Roles' order; the last slot: other items).</summary>
        private static int[] brought => Mine.brought;
        /// <summary>Salvage trips cut short because the vessel was no longer Closed (an enemy again).</summary>
        private static ref int interrupted => ref Mine.interrupted;
        /// <summary>Scratch: one vessel's candidates.</summary>
        private static List<Item> scratch => Mine.scratch;

        /// <summary>Salvage runs: its switch (default off), the enemy-vessel incidents, and the board jobs.</summary>
        internal static bool On => Fixes.IncidentSalvage.On && Fixes.IncidentEnemyVessel.On && BoardJobs.On;

        /// <summary>The sub is an enemy vessel we may salvage: not ours, not an outpost or station, not on our team, Closed.</summary>
        internal static bool Salvageable(Submarine sub) =>
            sub != null && !WorldState.IsCrewSub(sub) && sub.Info?.IsOutpost != true &&
            (Submarine.MainSub == null || sub.TeamID != Submarine.MainSub.TeamID) && sub.TeamID != CharacterTeamType.FriendlyNPC &&
            IncidentBook.State(IncidentKind.EnemyVessel, sub.ID) == IncidentState.Closed;

        /// <summary>The checklist's "拾回 f": how many items the vessel has to salvage (0 with salvage off).</summary>
        internal static int Candidates(Submarine sub)
        {
            if (!On || !Salvageable(sub)) { return 0; }
            Scan(sub, scratch);
            return scratch.Count;
        }

        /// <summary>The vessel's salvageable items (see the file head).</summary>
        private static void Scan(Submarine sub, List<Item> into)
        {
            into.Clear();
            // Ref R21: Submarine.GetItems(false) is vanilla's filter of the item list by Submarine (contained items included).
            foreach (var item in sub.GetItems(false))
            {
                if (Eligible(item, sub) && RoleOf(item) != ItemRole.None) { into.Add(item); }
            }
        }

        /// <summary>One item: on that vessel, pickable by hand, not hidden, mission, illegitimate, a player's or crew's, nor beside a downed hostile.</summary>
        internal static bool Eligible(Item item, Submarine sub)
        {
            if (item == null || item.Removed || item.HiddenInGame || item.NonInteractable || item.IsSalvageMissionItem || item.Illegitimate) { return false; }
            if (item.GetComponent<Pickable>() == null || (item.GetComponent<Holdable>() is Holdable h && h.Attached)) { return false; }
            var owner = item.GetRootInventoryOwner();
            if (owner is Character c && (!c.IsDead || c.IsPlayer || c.IsRemotePlayer || Sides.IsCrew(c))) { return false; }
            var hull = (owner as Character)?.CurrentHull ?? (owner as Item)?.CurrentHull ?? item.CurrentHull;
            if (hull == null || hull.Submarine != sub) { return false; }
            foreach (var other in Character.CharacterList)
            {
                if (other.CurrentHull == hull && !other.IsDead && other.IsIncapacitated && !Sides.IsCrew(other)) { return false; }
            }
            return true;
        }

        /// <summary>The item's salvage role: the integrations' declared role, else vanilla's tags; Valuable by price.</summary>
        internal static ItemRole RoleOf(Item item)
        {
            var declared = ItemRoles.Of(item.Prefab.Identifier);
            if ((declared & ItemRole.Weapon) != 0 || item.HasTag(WeaponTag)) { return ItemRole.Weapon; }
            if ((declared & ItemRole.Ammunition) != 0 || item.HasTag(HandheldAmmoTag) || item.HasTag(AmmoBoxTag)) { return ItemRole.Ammunition; }
            if ((declared & ItemRole.Medical) != 0 || item.HasTag(MedicalTag)) { return ItemRole.Medical; }
            if ((declared & ItemRole.Suit) != 0 || item.HasTag(Tags.HeavyDivingGear) || item.HasTag(DivingTag)) { return ItemRole.Suit; }
            return Price(item) >= Fixes.SalvageMinPrice.Value ? ItemRole.Valuable : ItemRole.None;
        }

        /// <summary>Vanilla's base price of the item (0 when it has none).</summary>
        internal static int Price(Item item) => item.Prefab.DefaultPrice?.Price ?? 0;

        /// <summary>The role's word in the lines.</summary>
        private static string Word(ItemRole role) => role switch
        {
            ItemRole.Weapon => "武器",
            ItemRole.Ammunition => "彈藥",
            ItemRole.Medical => "藥品",
            ItemRole.Suit => "潛水衣",
            ItemRole.Valuable => "貴重",
            _ => "其他",
        };

        /// <summary>
        /// 2.22.7 recheck 2 (r2a-7): the item's tally slot: its role's (Roles' order), or the last slot for an item without one
        /// (a ledger gap's oxygen tank, welding fuel or extinguisher a site bundle took along).
        /// </summary>
        internal static int SlotOf(Item item)
        {
            int i = System.Array.IndexOf(Roles, RoleOf(item));
            return i >= 0 ? i : Roles.Length;
        }

        /// <summary>"武器 4、彈藥 6、藥品 9、潛水衣 2、貴重 1" of a list of items.</summary>
        internal static string Tally(List<Item> items)
        {
            var n = new int[RoleCount];
            foreach (var item in items) { n[SlotOf(item)]++; }
            return Words(n);
        }

        /// <summary>The counts in words (roles with none left out).</summary>
        private static string Words(int[] n)
        {
            var parts = new List<string>();
            for (int i = 0; i < n.Length && i < RoleCount; i++)
            {
                if (n[i] > 0) { parts.Add($"{RoleWord(i)} {n[i]}"); }
            }
            return parts.Count == 0 ? "沒有" : string.Join("、", parts);
        }

        /// <summary>The round line: "拾回 N 件（武器 a、彈藥 b、藥品 c、潛水衣 d、貴重 e）｜中斷 r 次（敵人再出現）" ("" when nothing happened).</summary>
        internal static string Report()
        {
            int total = 0;
            foreach (int n in brought) { total += n; }
            if (total == 0 && interrupted == 0 && started.Count == 0) { return ""; }
            return $"拾回 {total} 件（{Words(brought)}）｜中斷 {interrupted} 次（敵人再出現）";
        }

        /// <summary>2.22.7 (K3, the round line 拾回): enemy vessels salvaged this round (an offer was made).</summary>
        internal static int VesselsSalvaged => started.Count;

        /// <summary>2.22.7 (K3, the round line 拾回): items brought from enemy vessels this round in the role's slot (Roles' order).</summary>
        internal static int VesselBrought(int role) => role >= 0 && role < brought.Length ? brought[role] : 0;

        /// <summary>2.22.7 (K3, the round line 拾回): enemy-vessel trips cut short by the enemy.</summary>
        internal static int Interrupted => interrupted;

        /// <summary>2.22.7 (K3): the tally's slots in the lines' order (the round line counts them): the roles, then other items (r2a-7).</summary>
        internal const int RoleCount = 6;

        /// <summary>2.22.7 (K3): one slot's word (the last: other items).</summary>
        internal static string RoleWord(int role) => role < Roles.Length ? Word(Roles[role]) : Word(ItemRole.None);

        /// <summary>Round start.</summary>
        internal static void Reset()
        {
            System.Array.Clear(brought, 0, brought.Length);
            interrupted = 0;
            scratch.Clear();
            ResetJobs();
        }
    }
}
