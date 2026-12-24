using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 攜帶帳本 (2.20.7, the carry ledger). Every item that comes onto a managed bot (into its slots, or into a bag it
    /// carries) is written down where every put into an inventory passes (<see cref="Ownership.PutPrefix"/>): who took it
    /// and for what (the CWP trip, or vanilla's task), when, and where it sits. A feature that wants the bot to keep a
    /// thing says so with a claim (<see cref="Claim(Character, Item, string, string, Func{bool})"/>: until a time, while a
    /// condition holds, or for good); what vanilla took for a task of its own is claimed until that task is over and a
    /// minute more (a fight: a minute after the fight). Tidying is the one that puts things back (<see cref="Tidy"/>): what
    /// has no live claim, and isn't kept by tidying's own list (<see cref="Tidy.KeptWhy"/>, still the fallback while the
    /// features move to claims), goes to its home, the bags included. &lt;Carry ledger="shadow"&gt; only logs what it would
    /// put back; "off" is 2.20.6's tidying. cwp_carry lists every bot's items with owner, reason and age.
    /// Part of the 順手整理 module (it registers the section and the patch).
    /// </summary>
    internal static partial class CarryLedger
    {
        /// <summary>&lt;Carry&gt;: the carry ledger, the end of vanilla's re-equip list, and freeing a blocked slot.</summary>
        internal static class Settings
        {
            /// <summary>"on": tidying puts back what nobody claims, bags included; "shadow": only logs that; "off": 2.20.6's tidying.</summary>
            public static string Ledger = "on";
            /// <summary>Seconds a claim lives on after its task or fight is over.</summary>
            public static float Grace = 60f;
            /// <summary>Seconds before an item vanilla moved out of the hands stops waiting to go back in (0 = vanilla: never).</summary>
            public static float Unequipped = 60f;
            /// <summary>An equip blocked by what sits in the hands or the slot frees it first (into a bag).</summary>
            public static bool Free = true;
            /// <summary>Seconds between the per-bot lines "身上 N 件：有主 a、無主 b" (0 = none).</summary>
            public static float Summary = 600f;

            public static bool On => Ledger == "on";
            public static bool Shadow => Ledger == "shadow";
            public static bool Off => Ledger == "off";

            public static void Load(SectionReader r)
            {
                Ledger = r.Choice("ledger", "on", "on", "shadow", "off");
                Grace = r.Float("grace", 60f, 0f, 1800f);
                Unequipped = r.Float("unequipped", 60f, 0f, 3600f);
                Free = r.Bool("free", true);
                Summary = r.Float("summary", 600f, 0f, 7200f);
            }
        }

        /// <summary>Claims that never end (a worn loadout piece).</summary>
        internal const double Permanent = double.PositiveInfinity;

        /// <summary>One reason to keep an item on the bot.</summary>
        internal sealed class CarryClaim
        {
            public string Owner;
            public string Reason;
            public double Since;
            /// <summary>The time it ends (<see cref="Permanent"/> for good); ignored while <see cref="Holds"/> is set.</summary>
            public double Until = Permanent;
            /// <summary>The condition it lasts while (then <see cref="Grace"/> more seconds).</summary>
            public Func<bool> Holds;
            public double Grace;
            /// <summary>When it stopped holding (NaN while it still holds).</summary>
            public double Ended = double.NaN;

            /// <summary>Still keeps the item at <paramref name="now"/>.</summary>
            public bool Live(double now)
            {
                if (Holds == null) { return now < Until; }
                bool holds;
                try { holds = Holds(); }
                catch (Exception) { holds = false; }
                if (holds)
                {
                    Ended = double.NaN;
                    return true;
                }
                if (double.IsNaN(Ended)) { Ended = now; }
                return now - Ended < Grace;
            }

            /// <summary>When it stops keeping the item (after the grace), NaN while its condition holds.</summary>
            public double EndTime => Holds == null ? Until : Ended + Grace;

            /// <summary>When its owner was done with it (the task or the time over, before the grace), NaN while it holds.</summary>
            public double EndedAt => Holds == null ? Until : Ended;
        }

        /// <summary>One item on one bot: how it got there and who wants it kept.</summary>
        internal sealed class Entry
        {
            public Item Item;
            public Character Bot;
            /// <summary>Who took it and what for (the CWP trip, vanilla's task, a hand-over, the round start).</summary>
            public string Taker;
            public double At;
            /// <summary>The slot or bag it sits in now.</summary>
            public string Where;
            public readonly List<CarryClaim> Claims = new List<CarryClaim>();
        }

        private static Dictionary<Item, Entry> entries => Lasting.entries;
        private static ref int recorded => ref Mine.recorded;
        private static ref int claimed => ref Mine.claimed;

        /// <summary>The entry of an item on a bot (null: none, or it isn't on that bot any more).</summary>
        internal static Entry EntryOf(Item item, Character bot)
        {
            if (item == null || !entries.TryGetValue(item, out var e)) { return null; }
            return e.Bot == bot ? e : null;
        }

        /// <summary>
        /// From <see cref="Ownership.PutPrefix"/> (before the move): an item going into <paramref name="inventory"/> at slot
        /// <paramref name="slot"/>. Onto a managed bot from elsewhere: a new entry, with the trip or task that took it and a
        /// claim for as long as that runs; moved within the same bot (into a bag, into the hands): only where it sits changes;
        /// anywhere else: the entry goes. A player's gift is marked whatever &lt;Carry ledger&gt; says (and unmarked when
        /// the item is stored or changes hands). Authority only.
        /// </summary>
        internal static void Put(Inventory inventory, Item item, int slot, Character user)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority || item == null || item.Removed || inventory == null) { return; }
                var owner = inventory.Owner;
                var taker = owner as Character ?? (owner as Item)?.GetRootInventoryOwner() as Character;
                if (taker == null || !Config.IsManagedBot(taker))
                {
                    if (!Settings.Off) { entries.Remove(item); }
                    // Stored, or taken by someone else: no longer a gift to a bot.
                    Tidy.Ungive(item);
                    return;
                }
                string where = WhereName(inventory, owner, slot);
                var before = item.GetRootInventoryOwner();
                if (user != null && user.IsPlayer)
                {
                    // A player put it on the bot, into a bag too (vanilla's drag into a bag isn't the inventory's TryPutItem).
                    Tidy.Give(item, taker, order: before != taker && Outfit.GaveUp(item, taker));
                }
                else if (before != taker)
                {
                    // Changed hands between bots: the gift was to the other one.
                    Tidy.Ungive(item);
                }
                if (Settings.Off) { return; }
                double now = GameClock.Now;
                if (before == taker)
                {
                    // Moved within the bot (the pockets, loading a gun, into the hands): it keeps its story.
                    if (entries.TryGetValue(item, out var known) && known.Bot == taker) { known.Where = where; }
                    else { entries[item] = new Entry { Item = item, Bot = taker, At = now, Where = where, Taker = "（之前就在身上，帳本沒有記錄）" }; }
                    return;
                }
                var entry = new Entry { Item = item, Bot = taker, At = now, Where = where };
                if (user != null && user != taker)
                {
                    entry.Taker = user.IsPlayer ? $"玩家 {user.Name} 給的" : $"{user.Name} 交給他";
                    // A hand-over between bots (a lent tool, a supply run, a weapon from the keyholder): kept a while.
                    if (!user.IsPlayer) { entry.Claims.Add(new CarryClaim { Owner = "交接", Reason = $"{user.Name} 交給他", Since = now, Until = now + HandOverHold }); }
                }
                else if (before is Character other && other != taker)
                {
                    entry.Taker = $"從 {other.Name} 身上拿的";
                }
                else
                {
                    Claimant(taker, entry, now);
                }
                if (entries.Count > 4096) { Prune(); }
                entries[item] = entry;
                recorded++;
            }
            catch (Exception e) { ModLog.Error("CarryLedger.Put", e); }
        }

        /// <summary>
        /// 2.26.2: what is known now of everything on the bot (who took it, who wants it kept, a player's gift), written again for what is on
        /// it when the answer is called: in a swap of two bags the contents leave both bots' hands for a moment.
        /// </summary>
        internal static Action Remember(Character bot)
        {
            var known = bot.Inventory.FindAllItems(i => true, recursive: true)
                .Select(i => (Item: i, Entry: EntryOf(i, bot), Gift: Tidy.IsGiven(i, bot), Order: Tidy.IsOrdered(i, bot))).ToList();
            return () =>
            {
                foreach (var k in known)
                {
                    if (k.Item.Removed || k.Item.GetRootInventoryOwner() != bot) { continue; }
                    if (k.Gift) { Tidy.Give(k.Item, bot, k.Order); }
                    if (k.Entry != null) { entries[k.Item] = k.Entry; }
                }
            };
        }

        /// <summary>A hand-over between bots is kept this long (the supply hand-over's hold).</summary>
        private const double HandOverHold = 300.0;

        private static string WhereName(Inventory inventory, Entity owner, int slot)
        {
            if (owner is Item bag) { return bag.Name; }
            if (inventory is CharacterInventory inv && slot >= 0 && slot < inv.Capacity)
            {
                var type = inv.SlotTypes[slot];
                return type == InvSlotType.Any ? "背包格" : type is InvSlotType.RightHand or InvSlotType.LeftHand ? "手上" : "身上穿戴";
            }
            return "身上";
        }

        /// <summary>
        /// Claims <paramref name="item"/> on <paramref name="bot"/> for <paramref name="owner"/> until the time
        /// <paramref name="until"/> (<see cref="Permanent"/>: for good). A claim by the same owner replaces the older one.
        /// </summary>
        internal static void Claim(Character bot, Item item, string owner, string reason, double until) =>
            AddClaim(bot, item, new CarryClaim { Owner = owner, Reason = reason, Until = until });

        /// <summary>Claims <paramref name="item"/> on <paramref name="bot"/> while <paramref name="holds"/> is true, and <c>grace</c> seconds more.</summary>
        internal static void Claim(Character bot, Item item, string owner, string reason, Func<bool> holds) =>
            AddClaim(bot, item, new CarryClaim { Owner = owner, Reason = reason, Holds = holds, Grace = Settings.Grace });

        /// <summary>The item already carries a claim of this owner (live or not).</summary>
        internal static bool HasClaim(Character bot, Item item, string owner)
        {
            var e = EntryOf(item, bot);
            return e != null && e.Claims.Exists(c => c.Owner == owner);
        }

        /// <summary>The owner gives the item up (it goes back with the next tidying, unless someone else claims it).</summary>
        internal static void Release(Character bot, Item item, string owner)
        {
            var e = EntryOf(item, bot);
            e?.Claims.RemoveAll(c => c.Owner == owner);
        }

        private static void AddClaim(Character bot, Item item, CarryClaim claim)
        {
            if (Settings.Off || bot == null || item == null || item.Removed || item.GetRootInventoryOwner() != bot) { return; }
            if (!entries.TryGetValue(item, out var e) || e.Bot != bot)
            {
                e = new Entry { Item = item, Bot = bot, At = GameClock.Now, Taker = "（帶在身上，之後才登記）", Where = item.Container?.Name ?? "身上" };
                entries[item] = e;
            }
            claim.Since = GameClock.Now;
            e.Claims.RemoveAll(c => c.Owner == claim.Owner);
            e.Claims.Add(claim);
            claimed++;
        }

        /// <summary>The live claim that keeps the item now (the latest), or null.</summary>
        internal static CarryClaim LiveClaim(Character bot, Item item, double now)
        {
            var e = EntryOf(item, bot);
            if (e == null) { return null; }
            CarryClaim live = null;
            foreach (var c in e.Claims)
            {
                if (c.Live(now) && (live == null || c.Since >= live.Since)) { live = c; }
            }
            return live;
        }

        /// <summary>The claim that ended last (for "歸還（擁有者 陪同，已結束 12 分鐘）"), or null.</summary>
        internal static CarryClaim LastEnded(Character bot, Item item, double now)
        {
            var e = EntryOf(item, bot);
            if (e == null) { return null; }
            CarryClaim last = null;
            foreach (var c in e.Claims)
            {
                if (c.Live(now)) { continue; }
                if (last == null || c.EndTime > last.EndTime) { last = c; }
            }
            return last;
        }

        /// <summary>
        /// Drops the entries of items that left their bot. When a round starts that is all of the last one's; the new crew got its
        /// things before LuaCs's "roundStart", and those entries stay.
        /// </summary>
        internal static void Prune()
        {
            var gone = new List<Item>();
            foreach (var pair in entries)
            {
                if (pair.Key.Removed || pair.Value.Bot.Removed || pair.Key.GetRootInventoryOwner() != pair.Value.Bot) { gone.Add(pair.Key); }
            }
            foreach (var item in gone) { entries.Remove(item); }
        }

        /// <summary>For cwp_status (in the pockets' line).</summary>
        internal static string Summary() =>
            Settings.Off ? "攜帶帳本：關閉" :
            $"攜帶帳本（{(Settings.On ? "歸還沒人要的" : "影子：只記錄")}）：登記 {recorded} 件、宣告 {claimed} 次、歸還 {returned} 件{(Settings.Shadow ? $"、會歸還 {shadowed} 件" : "")}" +
            $"｜放手 {trimmed} 件｜騰出位子 {freed} 次";

        private static void Log(string text, Color color) => CrewWorkPriorities.Log.Line($"[CWP 攜帶] {text}", color);
    }
}
