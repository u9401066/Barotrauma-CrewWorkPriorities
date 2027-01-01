using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A loaded bag stays in shared storage until a human agrees to that particular transfer.</summary>
    internal static partial class Outfit
    {
        /// <summary>One-use permission. The normal clothes trip still has to reach the bag and put it on.</summary>
        internal static class BagConsent
        {
            /// <summary>At most one outstanding transfer per crew. A refusal protects that bag for the round.</summary>
            internal sealed class Offers
            {
                internal readonly HashSet<Item> Declined = new HashSet<Item>();
                internal double Next;
                internal Offer Pending;
            }

            /// <summary>The exact recipient, source and contents the player was offered, including nested supplies.</summary>
            internal sealed class Offer
            {
                internal readonly Character Bot;
                internal readonly Item Bag;
                private readonly Inventory source;
                private readonly Item root;
                private bool answered;
                private bool invalid;
                private readonly int version = Config.Version;
                private readonly List<Item> cargo;
                private readonly List<Inventory> inside;
                internal double Until;

                internal Offer(Character bot, Item item)
                {
                    Bot = bot;
                    Bag = item;
                    source = item.ParentInventory;
                    root = item.RootContainer;
                    cargo = item.OwnInventory.FindAllItems(recursive: true).ToList();
                    inside = cargo.Select(c => c.ParentInventory).ToList();
                }

                // A failed observation ends this offer, even if the same items return to the cabinet later.
                internal bool Same()
                {
                    if (invalid) { return false; }
                    invalid = Config.Version != version || Bag.Removed || Bag.ParentInventory != source || Bag.RootContainer != root ||
                        Bot.Removed || Bot.IsDead || Bot.IsIncapacitated || cargo.Count == 0 ||
                        !cargo.All(i => !i.Removed) || !cargo.Select(i => i.ParentInventory).SequenceEqual(inside) ||
                        !Bag.OwnInventory.FindAllItems(recursive: true).SequenceEqual(cargo);
                    return !invalid;
                }

                internal bool Spend()
                {
                    if (answered || invalid) { return false; }
                    answered = true;
                    return true;
                }

                internal void Revoke()
                {
                    invalid = true;
                    Unreserve(Bag, Bot);
                }

                internal string Words(string lang)
                {
                    string Name(Item i) => GameNames.In(i.Name, lang) ?? i.Name;
                    var names = cargo.GroupBy(c => c.Prefab).ToList();
                    string contents = string.Join(", ", names.Take(4).Select(g => $"{Name(g.First())} ×{g.Count()}"));
                    if (names.Count > 4) { contents += " …"; }
                    return Lines.GetIn(lang, "outfit.stocked", "我還沒有背包。可以領用 [bag] 和裡面的物資嗎？內有 [items]。", ("bag", Name(Bag)), ("items", contents));
                }
            }

            private static bool On => Settings.Enabled && Settings.AskBags && Config.Enabled && Config.IsAuthority;
            internal static bool Allowed(Character bot, Item item)
            {
                var q = Mine.Bags.Pending;
                if (q == null || q.Bot != bot || q.Bag != item) { return false; }
                if (On && GameClock.Now < q.Until && ReservedBy(item) == bot && q.Same()) { return true; }
                if (GameClock.Now < q.Until) { q.Revoke(); }
                return false;
            }

            internal static void Used(Character bot, Item item)
            {
                var offers = Mine.Bags;
                if (offers.Pending?.Bot != bot || offers.Pending.Bag != item) { return; }
                offers.Pending = null;
                Unreserve(item, bot);
            }

            /// <summary>Spend a server-side decision only while this offer is still current.</summary>
            internal static bool Resolve(Offer q, byte answer)
            {
                var offers = Mine.Bags;
                if (q == null || !q.Spend() || (offers.Pending is Offer current && GameClock.Now < current.Until)) { return false; }
                offers.Next = GameClock.Now + 120;
                if (!On || !q.Same() || !CanOfferBag(q.Bot, q.Bag) || offers.Declined.Contains(q.Bag)) { return false; }
                if (answer == 2) { offers.Declined.Add(q.Bag); }
                if (answer != 1) { return false; }
                q.Until = GameClock.Now + 90;
                offers.Pending = q;
                Reserve(q.Bag, q.Bot, 90);
                Get(q.Bot).NextScan = 0;
                return true;
            }

            internal static void Suggest(Character bot, Item item)
            {
                var offers = Mine.Bags;
                double now = GameClock.Now;
                if (!On || now < offers.Next || CrewDecisions.Busy || offers.Declined.Contains(item) ||
                    item?.OwnInventory == null || !CanOfferBag(bot, item)) { return; }
                var player = CargoSpace.PickPlayer(aboard: true, canAnswer: CrewDecisions.CanShow);
                if (player == null) { return; }
                var q = new Offer(bot, item);
                bool Valid() => On && Mine.Bags == offers && NeedsBag(bot) && q.Same() && CanOfferBag(bot, item) &&
                    player == CargoSpace.PickPlayer(aboard: true, canAnswer: CrewDecisions.CanShow);
                void Answer(byte answer)
                {
                    if (Valid()) { Resolve(q, answer); }
                }
                if (CrewDecisions.Ask("bag", bot, q.Words, Valid, Answer, recipient: player,
                    interrupted: () => offers.Next = GameClock.Now + 30)) { offers.Next = now + 30; }
            }
        }
    }
}
