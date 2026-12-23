// 2.22.1 P2 (player requests): fabricator help (SPEC §5.4). "!缺 <產品>" (or "!缺" at a fabricator whose recipe the client
// reported) brings what the recipe lacks. The lack is counted the way vanilla counts a recipe's ingredients
// (Fabricator.RefreshAvailableIngredients and CanBeFabricated, Fabricator.cs:802-883, 928-987): the input container, linked
// containers (a linked deconstructor's output) and what they hold, and the inventory of the player at it; each required item
// greedily in vanilla's order (fewest kinds first, then the larger amount), condition within the recipe's range.
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The fabricator help of the player requests.</summary>
    internal static partial class PlayerRequests
    {
        /// <summary>The same recipe of the same player is helped automatically at most this often (seconds).</summary>
        private const double AutoAgain = 300.0;
        /// <summary>Kinds of a tag ingredient looked at for the one to bring (the most reachable of them).</summary>
        private const int KindsLooked = 12;

        /// <summary>What a client reported its player has selected at a fabricator (re-checked on the server).</summary>
        private sealed class Selection
        {
            /// <summary>The player.</summary>
            public Character Player;
            /// <summary>The fabricator.</summary>
            public Item Fabricator;
            /// <summary>The recipe.</summary>
            public FabricationRecipe Recipe;
            /// <summary>Game seconds it was first reported.</summary>
            public double Since;
        }

        /// <summary>The selections by client (a client sends "" when none), in single player by the character.</summary>
        private static Dictionary<object, Selection> selections => Mine.selections;
        /// <summary>When each player's recipe was last helped automatically.</summary>
        private static Dictionary<(Character, uint), double> helped => Mine.helped;

        /// <summary>Client selections received this round, and how many failed the server's re-check (the self check reads them).</summary>
        internal static int FabSelReceived { get => Mine.FabSelReceived; private set => Mine.FabSelReceived = value; }

        /// <summary>Client selections the server's re-check refused (the fabricator not the player's, the recipe not the machine's).</summary>
        internal static int FabSelRefused { get => Mine.FabSelRefused; private set => Mine.FabSelRefused = value; }

        /// <summary>"!缺 [產品]": a FabHelp request for what the recipe lacks, into the fabricator's input while it is idle.</summary>
        private static void Need(ChatRequest req, Character player, Client client, Character named)
        {
            if (!Fixes.FabHelp.On)
            {
                Tell(client, Lines.Get("request.fabhelpoff", "加工台缺料送過去沒開（<HomeFixes fabhelp>）。"));
                return;
            }
            if (!BoardTakes())
            {
                Tell(client, Lines.Get("request.noboard", "工作板沒開，請自己拿。"));
                return;
            }
            var fab = AtFabricator(player);
            FabricationRecipe recipe = null;
            if (req.Item.Length > 0)
            {
                var prefab = Match(req.Item, client);
                if (prefab == null) { return; }
                recipe = RecipeFor(prefab, fab);
                if (recipe == null)
                {
                    Tell(client, Lines.Get("request.norecipe", "[item] 不能用加工台做。", ("item", prefab.Name.Value)));
                    return;
                }
            }
            else if (selections.TryGetValue((object)client ?? player, out var sel) && sel.Fabricator == fab && fab != null) { recipe = sel.Recipe; }
            if (recipe == null)
            {
                Tell(client, Lines.Get("request.fabask", "要做什麼？!缺 潛水衣"));
                return;
            }
            Help(player, client, named, fab, recipe, auto: false);
        }

        /// <summary>Opens a FabHelp request for the recipe's lack (false: nothing lacks; said when asked).</summary>
        private static bool Help(Character player, Client client, Character named, Item fab, FabricationRecipe recipe, bool auto)
        {
            var lacks = Lacks(recipe, fab, player);
            if (lacks.Count == 0)
            {
                if (!auto) { Tell(client, Lines.Get("request.fabnone", "[item] 的材料都齊了。", ("item", recipe.TargetItem.Name.Value))); }
                return false;
            }
            var r = NewRequest(player, client, HomeTask.FabHelp, named, GameClock.Now);
            r.Fabricator = fab != null && !HomeScope.IsHarborMachine(fab) ? fab : null;
            r.AtFabricator = fab != null;
            if (auto) { r.AutoRecipe = recipe; }
            foreach (var (need, prefab, count) in lacks)
            {
                r.Parts.Add(new Part { Prefab = prefab, Name = prefab.Name.Value, Want = count, Fits = i => need.MatchesItem(i) && need.IsConditionSuitable(i.ConditionPercentage) });
            }
            Journal.Note(Tag, $"#{r.Serial} {player.Name} {(auto ? "選了" : "缺")} {recipe.TargetItem.Name.Value}：{r.Words}");
            Plan(r);
            CloseIfDone(r);
            return true;
        }

        /// <summary>The fabricator the player has open (primary, then secondary selection); null: none.</summary>
        private static Item AtFabricator(Character player)
        {
            if (player == null) { return null; }
            if (player.SelectedItem?.GetComponent<Fabricator>() != null) { return player.SelectedItem; }
            return player.SelectedSecondaryItem?.GetComponent<Fabricator>() != null ? player.SelectedSecondaryItem : null;
        }

        /// <summary>The product's recipe for this fabricator (the first one it can make there; any when there is no fabricator).</summary>
        private static FabricationRecipe RecipeFor(ItemPrefab prefab, Item fab)
        {
            var all = prefab.FabricationRecipes.Values;
            return fab == null ? all.FirstOrDefault() : all.FirstOrDefault(r => Suits(r, fab));
        }

        /// <summary>The recipe is made at this fabricator (by its identifier or tag; no list: any).</summary>
        private static bool Suits(FabricationRecipe recipe, Item fab) =>
            recipe.SuitableFabricatorIdentifiers.Length == 0 || recipe.SuitableFabricatorIdentifiers.Any(id => fab.Prefab.Identifier == id || fab.HasTag(id));

        /// <summary>What the recipe lacks at this fabricator for this player: each short required item, the kind to bring, how many.</summary>
        private static List<(FabricationRecipe.RequiredItem Need, ItemPrefab Prefab, int Count)> Lacks(FabricationRecipe recipe, Item fab, Character player)
        {
            var available = Available(fab, player);
            var used = new HashSet<Item>();
            var lacks = new List<(FabricationRecipe.RequiredItem, ItemPrefab, int)>();
            foreach (var need in recipe.RequiredItems.OrderBy(r => r.ItemPrefabs.Count()).ThenByDescending(r => r.Amount))
            {
                int found = 0;
                foreach (var item in available)
                {
                    if (found >= need.Amount) { break; }
                    if (used.Contains(item) || !need.MatchesItem(item) || !need.IsConditionSuitable(item.ConditionPercentage)) { continue; }
                    used.Add(item);
                    found++;
                }
                if (found >= need.Amount) { continue; }
                var bring = BestKind(need);
                if (bring != null) { lacks.Add((need, bring, need.Amount - found)); }
            }
            return lacks;
        }

        /// <summary>The ingredients vanilla would see: the input, linked containers (a deconstructor's output) and their contents, the player's inventory.</summary>
        private static List<Item> Available(Item fab, Character player)
        {
            var list = new List<Item>();
            var f = fab?.GetComponent<Fabricator>();
            if (f?.InputContainer?.Inventory != null) { list.AddRange(f.InputContainer.Inventory.AllItems); }
            if (fab != null)
            {
                foreach (var linked in fab.linkedTo.OfType<Item>())
                {
                    var box = linked.GetComponent<Deconstructor>()?.OutputContainer ?? linked.GetComponent<ItemContainer>();
                    if (box?.Inventory != null) { list.AddRange(box.Inventory.AllItems); }
                }
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].GetComponent<ItemContainer>() is ItemContainer inner && inner.Inventory != null) { list.AddRange(inner.Inventory.AllItems); }
            }
            if (player?.Inventory != null) { list.AddRange(player.Inventory.AllItems); }
            return list;
        }

        /// <summary>The kind to bring for a required item: of its kinds, the one with the most stacks the crew can reach.</summary>
        private static ItemPrefab BestKind(FabricationRecipe.RequiredItem need)
        {
            ItemPrefab best = null;
            int most = -1;
            foreach (var prefab in need.ItemPrefabs.Where(p => p != null).Take(KindsLooked))
            {
                // 2.22.4 (K1, cut item 3): the snapshot's own list of the prefab (the same items the index's candidates kept).
                var pool = OfPrefab(prefab);
                int n = pool.Count(i => i.Prefab == prefab && !i.Removed && !(i.GetRootInventoryOwner() is Character));
                if (n > most) { best = prefab; most = n; }
            }
            return best ?? need.FirstMatchingPrefab;
        }

        /// <summary>
        /// A client's selected-recipe message ("fabricator id|recipe hash|product identifier", "" for none). Trusted only as
        /// "this player looks at recipe X": the player must have that fabricator selected, and the recipe must be the product's
        /// and made there.
        /// </summary>
        private static void OnFabSel(Client client, string text)
        {
            if (client == null) { return; }
            FabSelReceived++;
            if (string.IsNullOrEmpty(text))
            {
                selections.Remove(client);
                return;
            }
            var parts = text.Split('|');
            var player = client.Character;
            if (parts.Length < 3 || !ushort.TryParse(parts[0], out ushort id) || !TryHash(parts[1], out uint hash) || player == null ||
                Entity.FindEntityByID(id) is not Item fab || AtFabricator(player) != fab ||
                !ItemPrefab.Prefabs.TryGet(parts[2].ToIdentifier(), out var prefab) || !prefab.FabricationRecipes.TryGetValue(hash, out var recipe) || !Suits(recipe, fab))
            {
                FabSelRefused++;
                selections.Remove(client);
                return;
            }
            Selected(client, player, fab, recipe);
        }

        private static void Selected(object who, Character player, Item fab, FabricationRecipe recipe)
        {
            if (selections.TryGetValue(who, out var old) && old.Fabricator == fab && old.Recipe == recipe) { return; }
            selections[who] = new Selection { Player = player, Fabricator = fab, Recipe = recipe, Since = GameClock.Now };
        }

        /// <summary>Single player (2.25.1): what the player has selected is read here, where he plays; no client sends it.</summary>
        private static void LookOver()
        {
#if CLIENT
            if (GameMain.NetworkMember != null) { return; }
            var me = Character.Controlled;
            var fab = AtFabricator(me);
            var recipe = fab?.GetComponent<Fabricator>()?.SelectedItem;
            if (recipe == null) { selections.Clear(); }
            else { Selected(me, me, fab, recipe); }
#endif
        }

        /// <summary>A recipe hash as the client's Lua wrote it (an integer, or a number in exponent form from Lua's tostring).</summary>
        private static bool TryHash(string text, out uint hash)
        {
            if (uint.TryParse(text, out hash)) { return true; }
            if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) && d >= 0 && d <= uint.MaxValue)
            {
                hash = (uint)Math.Round(d);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Automatic help (once a second): a recipe left selected for &lt;HomeFixes fabdwell&gt; seconds by a player still at that
        /// fabricator, lacking ingredients, with no open help for the player: a FabHelp request, once per recipe per 5 minutes.
        /// </summary>
        private static void AutoHelp(double now)
        {
            LookOver();
            DropStaleAuto();
            if (!Fixes.FabHelp.On || selections.Count == 0 || !BoardTakes()) { return; }
            foreach (var (who, sel) in selections.ToList())
            {
                if (!Here(sel.Player) || AtFabricator(sel.Player) != sel.Fabricator)
                {
                    selections.Remove(who);
                    continue;
                }
                if (now - sel.Since < Fixes.FabDwell.Value) { continue; }
                if (book.Any(r => !r.Closed && r.Player == sel.Player && r.Task == HomeTask.FabHelp)) { continue; }
                var key = (sel.Player, sel.Recipe.RecipeHash);
                if (helped.TryGetValue(key, out double at) && now - at < AutoAgain) { continue; }
                helped[key] = now;
                Help(sel.Player, who as Client, null, sel.Fabricator, sel.Recipe, auto: true);
            }
        }

        /// <summary>
        /// An automatic help whose player moved on (another recipe selected, the fabricator closed or left) is withdrawn before
        /// more is brought: browsing the recipe list never fills the input or the player's pockets (2.22.1 review). Whatever
        /// was already handed over stays; a stack on the way goes back with the ledger's tidying.
        /// </summary>
        private static void DropStaleAuto()
        {
            foreach (var r in book)
            {
                if (r.Closed || r.AutoRecipe == null) { continue; }
                bool still = selections.TryGetValue((object)r.Client ?? r.Player, out var sel) && sel.Recipe == r.AutoRecipe && AtFabricator(r.Player) == sel.Fabricator;
                if (!still) { Close(r, "玩家換了配方或離開加工台"); }
            }
        }

        /// <summary>Round start: no selections, nothing helped.</summary>
        private static void ResetFabHelp()
        {
            selections.Clear();
            helped.Clear();
            FabSelReceived = 0;
            FabSelRefused = 0;
        }
    }
}
