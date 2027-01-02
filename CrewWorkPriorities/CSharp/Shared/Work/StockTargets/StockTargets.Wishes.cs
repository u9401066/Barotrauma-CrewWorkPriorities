using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Non-binding equipment wishes. Medical and armory reviews always get first access to the question panel.</summary>
    internal static partial class StockTargets
    {
        /// <summary>These are reasons to wait, never evidence that the requester has received anything.</summary>
        private static bool SupplyPending(ItemPrefab product, double now) =>
            Purchase.Considering(product.Identifier.Value, now) || Compat.OnOrder(product) > 0 ||
            orders.Any(o => o.Prefab == product && o.Left > 0 && now - o.At < OrderLife) ||
            jobs.Values.Any(j => j.Task == HomeTask.Craft && !j.Over && j.Recipe?.TargetItem == product) ||
            StockLedger.CraftPending(product);

        private static bool GearNeeded(Batch q) =>
            Config.GetProfile(q.Owner) is Profile profile && profile.Carry.Cast<GearEntry>().Concat(profile.Wear).Contains(q.Entry) &&
            GearCandidate(q.Entry, q.Product) && q.Product.FabricationRecipes.TryGetValue(q.Recipe.RecipeHash, out var recipe) &&
            recipe == q.Recipe && q.Fab.fabricationRecipes.ContainsKey(q.Recipe.RecipeHash) &&
            NeedGear(q.Owner, q.Entry, out var old) && old == q.Old && Improves(q.Entry, old, q.Product, q.Quality, q.Owner);

        /// <summary>Never shop in a crew member's pockets. At the machine the maker must hold the exact selected parts.</summary>
        private static bool GearPart(Item item, Character bot, bool atMachine, AIObjectiveFabricate run = null)
        {
            if (item == null || item.Removed || item.OwnInventory?.AllItems.Any() == true || Storage.InSalePile(item) ||
                Storage.RoomPromised(item) || Item.DeconstructItems.Contains(item) || SupplySource.Claimed(item, out _) ||
                Fabrication.PlayerMade(item) || Armory.IsLocked(item, bot)) { return false; }
            var holder = item.GetRootInventoryOwner() as Character;
            bool reserved = atMachine ? run == null || AIObjectiveHandOver.Committed(bot, item) || !Pockets.CanOffer(bot, item, run)
                : Pockets.Protected(bot, item);
            if (!GearWishRules.MayUsePart(atMachine, holder != null, holder == bot, reserved)) { return false; }
            if (atMachine) { return true; }
            for (var bag = item.Container; bag != null; bag = bag.Container)
            {
                if (Pockets.HeldForDuty(bot, bag)) { return false; }
            }
            return true;
        }

        /// <summary>Throttle inventory checks while waiting or gathering. Approval and actual machine start always recheck live.</summary>
        private static bool ReviewWish(Batch q, double now, bool open = false)
        {
            if (now < q.ReviewWishAt) { return true; } // R20 instance: throttle validation separately for each quote.
            q.ReviewWishAt = now + (open ? 2 : 6);
            return !SupplyPending(q.Product, now) && GearNeeded(q) && IndependentRuns(q, OurFabs());
        }

        /// <summary>Unlike separate, individually approved single-piece runs, simultaneous suggestions must not repeat one product.</summary>
        private static bool CanSuggest(Production p, Batch q) =>
            InScope(q) && !q.Fab.Item.Removed && q.Fab.Item.Condition > 0 && WorldState.Holds(q.Entry.When) &&
            !p.Active.Any(a => a.Owner == q.Owner || a.Product == q.Product);

        /// <summary>One owner per look. No orders, claims, parts or machines are reserved here.</summary>
        private static void UpdateWishes(Production p, double now)
        {
            var wishes = p.Wishes;
            wishes.Prune(now, q => CanSuggest(p, q));
            if (!GearOn || !MayRequest) { return; }
            var due = wishes.Offered;
            if (due == null || now < due.ReviewWishAt) { due = wishes.Quotes.FirstOrDefault(q => now >= q.ReviewWishAt); }
            if (due != null && !ReviewWish(due, now, due == wishes.Offered)) { wishes.End(due); }
            if (now < p.NextWish || !wishes.Room) { return; }
            p.NextWish = now + 8;
            if (Respondent() == null) { return; }
            var crew = Crafters().Where(Aboard).ToList();
            if (crew.Count == 0) { return; }
            var owner = crew[p.Cursor++ % crew.Count];
            if (wishes.Waiting(owner.ID)) { return; }
            var quote = Equipment(owner, crew, now);
            if (quote == null || !CanSuggest(p, quote)) { return; }
            quote.ReviewWishAt = now + 6;
            wishes.Add(quote, owner.ID, quote.Entry.Key, quote.Product.Identifier.Value, now);
        }

        /// <summary>The original materials, quality and recipe must still be feasible before starting a conversation.</summary>
        private static Batch OfferWish(Production p, double now)
        {
            var q = p.Wishes.Offer();
            if (q == null) { return null; }
            if (!Vacant(p, q) || !Confirm(q))
            {
                p.Wishes.End(q);
                return null;
            }
            q.ReviewWishAt = now + 2;
            return q;
        }

        private static void ShowWishes(GoalView view, Production p)
        {
            foreach (var q in p.Wishes.Quotes)
            {
                if (!CanSuggest(p, q)) { continue; }
                string stage = p.Wishes.Offered == q ? "等待玩家核准" : "裝備願望，待請示";
                view.Add(GoalKind.Supply, q.Owner.ID, $"{q.Owner.Name} 的 {q.Product.Name}", stage, null, false);
            }
        }
    }
}
