using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.26.2: what a player gave a bot to wear. The owner, 2026-12-24: when there is a real need it is changed, at once, and the reason is
    /// said ("有需要就換, 馬上換?應該要說明原因"); before, a gift stayed on for good. For its own better piece the bot asks twice the usual
    /// gain; a crewmate has to gain clearly more anyway (<see cref="TryYield"/>). Given to the same bot once more it is an order
    /// (<see cref="Tidy.IsOrdered"/>). What a bot changes for a fight or by its &lt;Wear&gt; list still leaves every gift on.
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>The kinds of gifts each bot has given up this round.</summary>
        private static HashSet<(Identifier, Character)> gaveUp => Mine.gaveUp;

        /// <summary>The bot gave up a player's gift of this kind: getting one again is an order.</summary>
        internal static bool GaveUp(Item item, Character bot) => gaveUp.Contains((item.Prefab.Identifier, bot));

        /// <summary>The worn thing with the player who gave it (null: one of several, in an earlier round); no item: no gift.</summary>
        private static (Item Item, Character From) GiftOf(Item worn, Character bot) =>
            Tidy.IsGiven(worn, bot) ? (worn, Ownership.PlayerToucher(worn) ?? OnlyPlayer()) : default;

        /// <summary>The one player there is (null: none, or several: nobody is told "what you gave me" who didn't).</summary>
        private static Character OnlyPlayer()
        {
            var players = Character.CharacterList.Where(Players.Present).Take(2).ToList();
            return players.Count == 1 ? players[0] : null;
        }

        /// <summary>The bot tells the giver why his gift is off: for a crewmate (<paramref name="to"/>) or for something better. False: it was no gift, or nobody knows whose (then the bot says the change as any other).</summary>
        private static bool TellGiver(Character bot, (Item Item, Character From) gift, Item off, Character to, Item instead)
        {
            if (gift.Item == null || gift.Item != off) { return false; }
            gaveUp.Add((off.Prefab.Identifier, bot));
            if (gift.From == null || gift.From.Removed) { return false; }
            string id = $"cwpgift{off.ID}";
            if (to != null) { Speech.SayTo(bot, gift.From, Talk.Report, Topic.Outfit, $"{gift.From.DisplayName}，你給我的{off.Name}，{to.DisplayName}比我更需要，讓給他了。要我留著就再給我一次。", id, 60f); }
            else { Speech.SayTo(bot, gift.From, Talk.Report, Topic.Outfit, $"{gift.From.DisplayName}，你給我的{off.Name}我換掉了，{instead.Name}更好用。要我用原本那件就再給我一次。", id, 60f); }
            return true;
        }

        /// <summary>
        /// cwp_status: what the bot wears on the bag slot and what it is worth to it, and the best other bag at home that would clearly be
        /// better with why it hasn't got that one (or that there is none).
        /// </summary>
        internal static string DescribeBag(Character bot)
        {
            if (!Settings.Enabled || bot.Inventory is not CharacterInventory inv || Config.GetProfile(bot) is not Profile profile) { return "包包：自動換裝不管"; }
            const InvSlotType Slot = InvSlotType.Bag;
            double now = GameClock.Now;
            var worn = inv.GetItemInLimbSlot(Slot);
            float current = worn == null ? 0f : Current(bot, worn), most = current + Threshold(Slot, current);
            string has = worn == null ? "包包：沒有" : $"包包：{worn.Name}（評分 {current:0.#}{(RoleOf(bot).Medic ? $"，醫療格 {Info(worn).MedicalSlots:0}" : "")}{(Tidy.IsOrdered(worn, bot) ? "，玩家指定" : Tidy.IsGiven(worn, bot) ? "，玩家給的" : "")}）";
            Item best = null;
            var found = new List<Item>();
            foreach (var kind in infos.Where(i => i.Value.Slot == Slot && Unfit(bot, i.Value) == null).Select(i => i.Key).ToList())
            {
                ItemScan.OfPrefab(kind, found);
                foreach (var bag in found)
                {
                    if (bag == worn || bag.Removed || bag.Condition <= 0f || !HomeScope.IsHome(bag.Submarine ?? bag.GetRootInventoryOwner()?.Submarine)) { continue; }
                    float score = Score(bot, bag, Info(bag));
                    if (score > most) { (best, most) = (bag, score); }
                }
            }
            if (best == null) { return $"{has}，沒有明顯更好的"; }
            string why = LeftAlone(bot, profile, Slot, worn, now, out _) ? "這一格不換" : Holding(Get(bot), Slot, now) ? "剛換過" :
                best.GetRootInventoryOwner() is Character holder ? $"在 {holder.Name} 身上" : HasContents(best) ? "裡面有東西" : Claimed(best, bot) ? "留給別人" :
                Candidate(bot, best, Get(bot), now) ? "平時有空就去換" : "拿不到";
            return $"{has}，更好的是 {best.Name}（{most:0.#}）：{why}";
        }
    }
}
