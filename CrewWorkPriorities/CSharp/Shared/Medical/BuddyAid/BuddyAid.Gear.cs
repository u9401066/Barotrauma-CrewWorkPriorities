using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Which air gear someone needs, who has it, and handing it over.</summary>
    internal static partial class BuddyAid
    {
        /// <summary>
        /// What the crewmate is missing to breathe; only the downed, and players (bots fetch their own); at home's life tier
        /// (a passenger and a dweller the crew looks after, <see cref="Passengers.AirFor"/>, too). 2.20.7: a passenger or
        /// dweller awake but running out of breath too (<see cref="AwakeOutsider"/>; in play a dweller called "I can't
        /// breathe" for minutes and got nothing until she collapsed).
        /// </summary>
        public static Need NeedOf(Character c)
        {
            if (c == null || c.Removed || c.IsDead || !c.NeedsAir || !Patients.GetsAir(c) || c.CurrentHull is not Hull hull) { return Need.None; }
            // Our own station too (2.20.5: the captain suffocated in its corridor and nobody brought a mask).
            if (!HomeScope.IsLifeHome(c.Submarine) || c.Inventory == null) { return Need.None; }
            bool downed = c.IsIncapacitated;
            bool awakeOutsider = !downed && AwakeOutsider(c);
            if (!downed && !awakeOutsider && (c.IsBot || !Settings.Players)) { return Need.None; }
            // A downed passenger or dweller gets air like a crewmate (their own AI can't fetch it).
            if (downed && c.IsBot && !Config.IsManagedBot(c) && !Passengers.AirFor(c)) { return Need.None; }
            bool noAir = c.AnimController.HeadInWater || hull.OxygenPercentage < LowAir;
            bool lethal = hull.LethalPressure > 0f;
            // 2.22.0.1 (<ShipFixes playersuit>): a player without a suit gets one before the room turns deadly.
            if (!downed && EarlySuit(c, hull)) { return Need.Suit; }
            if (DivingGear.WornDivingGear(c, out float level) != null)
            {
                // A player still breathing fine, or with a full spare, swaps the tank himself.
                if (noAir && level <= EmptyTank && (downed || (c.Oxygen <= PlayerBreath &&
                    c.Inventory.FindItem(i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= FullTank, recursive: true) == null))) { return Need.Tank; }
                // A mask doesn't hold the pressure.
                if (!lethal || HumanAIController.HasDivingSuit(c, 0f, false, true)) { return Need.None; }
                return downed || c.Inventory.FindItem(i => i.HasTag(Tags.HeavyDivingGear) && HasTank(i), recursive: true) == null ? Need.Suit : Need.None;
            }
            if (!noAir || (!downed && c.Oxygen > PlayerBreath) || (!downed && CarriesGear(c))) { return Need.None; }
            return lethal ? Need.Suit : Need.Mask;
        }

        /// <summary>
        /// 2.22.0.1 (&lt;ShipFixes playersuit&gt;): a conscious player of ours at home, with no diving suit worn or carried (a
        /// mask doesn't count), in a room that is deadly or turns deadly within playersuitahead seconds by the suit run's
        /// clock (<see cref="SoonDeadly"/>). On 12-17 the captain died of pressure 2 s after buddy aid first looked (it
        /// waited until he was out of breath in a deadly room) and found no suit with a tank left.
        /// </summary>
        internal static bool EarlySuit(Character c, Hull hull) =>
            Fixes.PlayerSuit.On && c != null && !c.IsBot && !c.IsIncapacitated && c.OnOurTeam() && HomeScope.IsHome(c.Submarine) &&
            !HumanAIController.HasDivingSuit(c, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false) &&
            c.Inventory?.FindItem(i => i.HasTag(Tags.HeavyDivingGear), recursive: true) == null && SoonDeadly(hull);

        /// <summary>The room is deadly now, or the suit run's clock says it turns deadly within playersuitahead seconds (only while the crew suits up).</summary>
        internal static bool SoonDeadly(Hull hull) =>
            hull != null && (hull.LethalPressure > 0f || (DamageControl.SuitUp && SuitRun.On && SuitRun.Lethal(hull) <= Fixes.PlayerSuitAhead.Value));

        /// <summary>How soon the room turns deadly, in words (the dispatch line).</summary>
        internal static string DeadlyText(Hull hull) =>
            hull == null ? "" : hull.LethalPressure > 0f ? "已經是致命水壓" : SuitRun.LethalText(SuitRun.Lethal(hull));

        /// <summary>
        /// 2.22.0.1 (playersuit): for a conscious player a suit without a tank may be fetched too, when no suit with one is to
        /// be had: the helper puts a tank in before handing it over (<see cref="AIObjectiveBuddyAir"/>).
        /// </summary>
        internal static bool BodyOk(Character patient, Need need) =>
            need == Need.Suit && Fixes.PlayerSuit.On && patient != null && !patient.IsBot && !patient.IsIncapacitated;

        /// <summary>A suit that takes a tank, with or without one in it.</summary>
        internal static bool SuitBody(Item i) => !i.Removed && i.Condition > 0f && i.HasTag(Tags.HeavyDivingGear) && i.OwnInventory != null;

        /// <summary>An awake bot the crew brings air to who isn't one of ours (a passenger, a dweller: their AI doesn't fetch a mask), with &lt;BuddyAid awake&gt;.</summary>
        internal static bool AwakeOutsider(Character c) =>
            Settings.Awake && c != null && c.IsBot && !c.IsIncapacitated && !Config.IsManagedBot(c) && Patients.Outsider(c) && Passengers.AirFor(c);

        private static bool CarriesGear(Character c) =>
            c.Inventory.FindItem(i => (i.HasTag(Tags.LightDivingGear) || i.HasTag(Tags.HeavyDivingGear)) && HasTank(i), recursive: true) != null;

        /// <summary>The gear holds a tank with air left.</summary>
        internal static bool HasTank(Item item) =>
            item.OwnInventory?.AllItems.Any(i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage > EmptyTank) == true;

        internal static Identifier TagOf(Need need) => need switch
        {
            Need.Suit => Tags.HeavyDivingGear,
            Need.Tank => Tags.OxygenSource,
            _ => Tags.LightDivingGear
        };

        internal static string NeedName(Need need) => need switch
        {
            Need.Suit => "潛水衣",
            Need.Tank => "氧氣瓶",
            _ => "潛水面罩"
        };

        internal static bool Suitable(Item i, Need need) => !i.Removed && i.Condition > 0f && need switch
        {
            Need.Mask => i.HasTag(Tags.LightDivingGear) && HasTank(i),
            Need.Suit => i.HasTag(Tags.HeavyDivingGear) && HasTank(i),
            // Loose or on a shelf, never out of someone's gear or tool.
            Need.Tank => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= FullTank && (i.Container == null || i.Container.GetComponent<Pickable>() == null),
            _ => false
        };

        private static readonly InvSlotType[] WornSlots = { InvSlotType.Head, InvSlotType.OuterClothes, InvSlotType.InnerClothes };

        /// <summary>A suitable item the helper carries but doesn't wear itself (<paramref name="body"/>: a suit without a tank too).</summary>
        internal static Item Carried(Character c, Need need, bool body = false)
        {
            var inv = c.Inventory;
            return inv?.FindItem(i => (Suitable(i, need) || (body && need == Need.Suit && SuitBody(i))) && !WornSlots.Any(s => inv.GetItemInLimbSlot(s) == i), recursive: true);
        }

        /// <summary>
        /// Something the helper may fetch for the one in need (in <paramref name="consumer"/>, the place they are in): in
        /// nobody's hands, not stolen goods nor banned, and by <see cref="HomeScope.RescueSource"/> (on the helper's side of
        /// the dock, then the ownership boundary for a rescue, by where the item came from). <paramref name="body"/>: a suit
        /// without a tank too (<see cref="BodyOk"/>).
        /// </summary>
        internal static bool Fetchable(Item i, Character helper, Need need, HomePlace consumer, bool consumerHasUsable, bool body = false) =>
            (Suitable(i, need) || (body && need == Need.Suit && SuitBody(i))) && i.GetRootInventoryOwner() is not Character && !i.Illegitimate && !ItemBans.Banned(i.Prefab) &&
            HomeScope.RescueSource(HomeScope.PlaceOf(i.Submarine), HomeScope.PlaceOf(helper.Submarine), HomeScope.Origin(i, quiet: true), consumer, consumerHasUsable);

        /// <summary>
        /// The search for gear to fetch for someone in <paramref name="consumer"/>: whether the helper can get one of that
        /// place's own on its side is looked up once (the filter runs for every item vanilla's search looks at).
        /// </summary>
        internal static Func<Item, bool> FetchFilter(Character helper, Need need, HomePlace consumer, bool body = false)
        {
            // With "has usable" the draw rule passes only the consumer's own.
            bool usable = Item.ItemList.Any(i => Fetchable(i, helper, need, consumer, true, body));
            return i => Fetchable(i, helper, need, consumer, usable, body);
        }

        /// <summary>
        /// Puts the gear on the downed, or into a conscious player's backpack (at their feet if it's full: a player's
        /// worn items are never touched). Null if it didn't work.
        /// </summary>
        internal static string Give(Character helper, Character patient, Need need, Item item)
        {
            var inv = patient.Inventory;
            if (inv == null) { return null; }
            if (need == Need.Tank)
            {
                var gear = DivingGear.WornDivingGear(patient, out _);
                var container = gear?.GetComponent<ItemContainer>();
                if (container == null) { return null; }
                var old = container.Inventory.AllItems.Where(i => i.HasTag(Tags.OxygenSource)).ToList();
                foreach (var tank in old) { tank.Drop(helper); }
                if (container.Inventory.TryPutItem(item, helper)) { return $"幫 {patient.Name} 的 {gear.Name} 換上新的氧氣瓶"; }
                // Didn't fit: the old tanks go back in.
                foreach (var tank in old) { container.Inventory.TryPutItem(tank, helper); }
                return null;
            }
            // A player gets it in the backpack (they put it on themselves); an awake passenger or dweller has it put on like someone down.
            if (!patient.IsIncapacitated && !AwakeOutsider(patient))
            {
                if (inv.TryPutItem(item, helper, new[] { InvSlotType.Any })) { return $"把 {item.Name} 交給 {patient.Name}"; }
                item.Drop(helper);
                return $"{patient.Name} 背包滿了，把 {item.Name} 放在他腳邊";
            }
            var slots = item.AllowedSlots.Where(s => s != InvSlotType.Any).ToList();
            if (slots.Count == 0) { return null; }
            // Make room: whatever is in the way goes into the pockets, or on the floor.
            foreach (InvSlotType flag in Enum.GetValues(typeof(InvSlotType)))
            {
                if (flag == InvSlotType.None || flag == InvSlotType.Any || !slots[0].HasFlag(flag)) { continue; }
                var old = inv.GetItemInLimbSlot(flag);
                if (old == null || old == item) { continue; }
                if (!inv.TryPutItem(old, helper, new[] { InvSlotType.Any })) { old.Drop(helper); }
            }
            return inv.TryPutItem(item, helper, slots) ? $"幫 {patient.Name} 戴上 {item.Name}" : null;
        }
    }
}
