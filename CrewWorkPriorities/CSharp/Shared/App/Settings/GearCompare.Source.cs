#if CLIENT
using Barotrauma;
using Barotrauma.Items.Components;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>Read only the purchase or fabrication row under the pointer and the selected result panel.</summary>
    internal static partial class GearCompare
    {
        /// <summary>Keep the last skill-based preview briefly. The table does not keep the local character alive.</summary>
        private sealed class QualityPreview
        {
            public FabricationRecipe Recipe;
            public double At;
            public int? Value;
        }

        private static readonly ConditionalWeakTable<Character, QualityPreview> qualityPreviews = new ConditionalWeakTable<Character, QualityPreview>();

        /// <summary>Use the recipe override or a deterministic preview. Never roll a random quality for a tooltip.</summary>
        private static int? PreviewQuality(FabricationRecipe recipe, Character player)
        {
            if (recipe.Quality.HasValue) { return recipe.Quality; }
            if (player.Info == null) { return null; }
            var preview = qualityPreviews.GetOrCreateValue(player);
            double now = GameClock.Now;
            if (preview.Recipe != recipe || now < preview.At || now - preview.At >= 0.5)
            {
                var result = Fabricator.GetFabricatedItemQuality(recipe, player);
                preview.Value = result.HasRandomQualityRollChance || result == Fabricator.QualityResult.Empty ? (int?)null : result.Quality;
                preview.Recipe = recipe;
                preview.At = now;
            }
            return preview.Value;
        }

        /// <summary>Store frames carry PurchasedItem on both sides of a sale. Accept only the two active buy lists.</summary>
        private static bool PurchaseRow(GUIComponent row)
        {
            var campaign = GameMain.GameSession?.Campaign;
            var ui = campaign?.CampaignUI;
            var store = ui?.Store;
            return store != null && campaign.ShowCampaignUI && ui.SelectedTab == CampaignMode.InteractionType.Store &&
                store.activeTab == Store.StoreTab.Buy &&
                (row.IsChildOf(store.storeBuyList, true) || row.IsChildOf(store.shoppingCrateBuyList, true));
        }

        /// <summary>Icons, price labels and quantity buttons have their own data. Walk up to the containing row.</summary>
        internal static bool Candidate(GUIComponent hovered, Character player, out ItemPrefab prefab, out int? quality, out bool crafting)
        {
            prefab = null;
            quality = null;
            crafting = false;
            if (hovered == null || player == null || player.Removed) { return false; }
            var fab = player.SelectedItem?.GetComponent<Fabricator>();
            for (var row = hovered; row != null && row.Visible; row = row.Parent)
            {
                if (row.UserData is PurchasedItem purchase)
                {
                    if (!PurchaseRow(row)) { return false; }
                    // PurchasedItem records quantity, not the delivered item's quality.
                    prefab = purchase.ItemPrefab;
                    return prefab != null;
                }
                if (fab == null) { continue; }
                FabricationRecipe recipe;
                if (row.UserData is FabricationRecipe hoveredRecipe && row.IsChildOf(fab.itemList, true)) { recipe = hoveredRecipe; }
                else if (row == fab.selectedItemFrame) { recipe = fab.SelectedItem; }
                else { continue; }
                if (recipe?.TargetItem == null) { return false; }
                prefab = recipe.TargetItem;
                quality = PreviewQuality(recipe, player);
                crafting = true;
                return true;
            }
            return false;
        }
    }
}
#endif
