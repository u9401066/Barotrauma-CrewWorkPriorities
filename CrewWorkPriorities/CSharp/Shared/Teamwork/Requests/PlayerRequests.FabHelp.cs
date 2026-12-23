// 2.22.1 P2 (player requests): fabricator help (SPEC §5.4). "!缺 <產品>" (or "!缺" at a fabricator whose recipe the client
// reported) brings what the recipe lacks. The lack is counted the way vanilla counts a recipe's ingredients
// (Fabricator.RefreshAvailableIngredients and CanBeFabricated, Fabricator.cs:802-883, 928-987): the input container, linked
// containers (a linked deconstructor's output) and what they hold, and the inventory of the player at it; each required item
// greedily in vanilla's order (fewest kinds first, then the larger amount), condition within the recipe's range.
// 2.26.0 (F2, <HomeFixes fabwhole>): the automatic help counts first what the crew could bring. On 12-23 nine of the eleven
// recipes a player looked at could not be finished, and bots ran for the rest of them all the same.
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
        /// <summary>A recipe the crew can't complete is looked at again this often while it stays selected (seconds): somebody may have bought or made the rest.</summary>
        private const double ShortAgain = 60.0;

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
            /// <summary>Not looked at before (<see cref="ShortAgain"/> after something was missing).</summary>
            public double NotBefore;
        }

        /// <summary>The selections by client (a client sends "" when none), in single player by the character.</summary>
        private static Dictionary<object, Selection> selections => Mine.selections;
        /// <summary>When each player's recipe was last helped automatically.</summary>
        private static Dictionary<(Character, uint), double> helped => Mine.helped;

        /// <summary>When each player was last told that this kind is missing (once per <see cref="AutoAgain"/>, whatever the recipe).</summary>
        private static Dictionary<(Character, ItemPrefab), double> lackSaid => Mine.lackSaid;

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
            if (Adopt(recipe, player)) { return; }
            var lacks = Lacks(recipe, Available(fab, player), player);
            if (lacks.Count == 0) { Tell(client, Lines.Get("request.fabnone", "[item] 的材料都齊了。", ("item", recipe.TargetItem.Name.Value))); }
            else { Help(player, client, named, fab, recipe, lacks, auto: false); }
        }

        /// <summary>
        /// The automatic help is at this product already: what he typed is that help, no second set of the same parts. Asked for
        /// now, it isn't withdrawn any more when he moves on.
        /// </summary>
        private static bool Adopt(FabricationRecipe recipe, Character player)
        {
            var r = book.Find(q => !q.Closed && q.Player == player && q.AutoRecipe?.TargetItem == recipe.TargetItem && LoadsOf(q).Any());
            if (r == null) { return false; }
            r.AutoRecipe = null;
            r.AckSaid = true;
            string rest = Listed(r.Parts.Select(p => (p.Name, p.Want - p.Delivered))).Said;
            var carrier = LoadsOf(r).Select(l => l.Bot).FirstOrDefault(b => b != null);
            if (carrier != null) { SayTo(r, carrier, "request.fabgo", "我去拿 [lack]。", ("lack", rest)); }
            else { Tell(r, Lines.Get("request.ack", "收到：[item]，等有空的人。", ("item", rest))); }
            return true;
        }

        /// <summary>Opens a FabHelp request for what the recipe lacks.</summary>
        private static void Help(Character player, Client client, Character named, Item fab, FabricationRecipe recipe, List<Part> lacks, bool auto)
        {
            var r = NewRequest(player, client, HomeTask.FabHelp, named, GameClock.Now);
            r.Fabricator = fab != null && !HomeScope.IsHarborMachine(fab) ? fab : null;
            r.AtFabricator = fab != null;
            if (auto) { r.AutoRecipe = recipe; }
            r.Parts.AddRange(lacks);
            Journal.Note(Tag, $"#{r.Serial} {player.Name} {(auto ? "選了" : "缺")} {recipe.TargetItem.Name.Value}：{r.Words}");
            Plan(r);
            CloseIfDone(r);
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

        /// <summary>
        /// What the recipe lacks beside what is at hand: for each short required item the kind to bring and how many, with how many of
        /// it the crew could bring now (<see cref="Part.Found"/>). No stack counts twice: not what is at hand already (the
        /// cabinet linked to the fabricator is both), nor what an earlier item takes. Where one kind of a tag doesn't suffice,
        /// the next kind fills it up.
        /// </summary>
        private static List<Part> Lacks(FabricationRecipe recipe, List<Item> atHand, Character player)
        {
            var here = new HashSet<Item>(atHand);
            var used = new HashSet<Item>();
            var spoken = new HashSet<Item>(atHand);
            var lacks = new List<Part>();
            foreach (var need in recipe.RequiredItems.OrderBy(r => r.ItemPrefabs.Count()).ThenByDescending(r => r.Amount))
            {
                int left = need.Amount;
                foreach (var item in atHand)
                {
                    if (left == 0) { break; }
                    if (used.Contains(item) || !need.MatchesItem(item) || !need.IsConditionSuitable(item.ConditionPercentage)) { continue; }
                    used.Add(item);
                    left--;
                }
                Part first = null;
                while (left > 0)
                {
                    var (kind, stacks) = BestKind(need, spoken, player);
                    int got = Math.Min(left, stacks.Count);
                    if (kind == null) { break; }
                    if (got == 0 && first != null)
                    {
                        first.Want += left;
                        break;
                    }
                    var part = new Part
                    {
                        Prefab = kind,
                        Name = kind.Name.Value,
                        Want = got > 0 ? got : left,
                        Found = got,
                        Fits = i => !here.Contains(i) && need.MatchesItem(i) && need.IsConditionSuitable(i.ConditionPercentage),
                    };
                    first ??= part;
                    lacks.Add(part);
                    spoken.UnionWith(stacks.Take(got));
                    left -= part.Want;
                }
            }
            return lacks;
        }

        /// <summary>All of it can be brought.</summary>
        private static bool Whole(List<Part> lacks) => lacks.All(p => p.Found >= p.Want);

        /// <summary>The ingredients vanilla would see: the input, linked containers he can open (a deconstructor's output) and their contents, the player's inventory.</summary>
        private static List<Item> Available(Item fab, Character player)
        {
            var list = new List<Item>();
            var f = fab?.GetComponent<Fabricator>();
            if (f?.InputContainer?.Inventory != null) { list.AddRange(f.InputContainer.Inventory.AllItems); }
            if (fab != null)
            {
                foreach (var linked in fab.linkedTo.OfType<Item>())
                {
                    var box = linked.GetComponent<ItemContainer>();
                    if (box == null || (player != null && !box.HasRequiredItems(player, addMessage: false))) { continue; }
                    if (linked.GetComponent<Deconstructor>() is Deconstructor de) { box = de.OutputContainer; }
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

        /// <summary>
        /// The kind to bring for a required item: of its kinds, the one with the most stacks the crew could bring that aren't
        /// spoken for, and those stacks; with none, the kind the recipe itself shows. Every kind something exists of is looked
        /// at: "an empty ammunition box" is over a hundred kinds with some mods, and the one aboard may be any of them.
        /// </summary>
        private static (ItemPrefab Kind, List<Item> Stacks) BestKind(FabricationRecipe.RequiredItem need, HashSet<Item> spoken, Character player)
        {
            ItemPrefab best = null;
            var most = new List<Item>();
            foreach (var prefab in need.ItemPrefabs)
            {
                if (prefab == null || OfPrefab(prefab).Count == 0) { continue; }
                var stacks = Sources(prefab, i => !spoken.Contains(i) && need.MatchesItem(i) && need.IsConditionSuitable(i.ConditionPercentage), player);
                if (stacks.Count > most.Count) { (best, most) = (prefab, stacks); }
            }
            return (best ?? (ItemPrefab.Prefabs.TryGet(need.DefaultItem, out ItemPrefab shown) ? shown : need.FirstMatchingPrefab), most);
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
        /// 2.26.0 (&lt;HomeFixes fabwhole&gt;): only for a recipe that can be finished with what the crew can bring; for another
        /// one nobody goes, and he hears once what is missing (<see cref="SayShort"/>).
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
                if (now - sel.Since < Fixes.FabDwell.Value || now < sel.NotBefore) { continue; }
                if (book.Any(r => !r.Closed && r.Player == sel.Player && r.Task == HomeTask.FabHelp)) { continue; }
                var key = (sel.Player, sel.Recipe.RecipeHash);
                if (helped.TryGetValue(key, out double at) && now - at < AutoAgain) { continue; }
                var machine = sel.Fabricator.GetComponent<Fabricator>();
                var atHand = Available(sel.Fabricator, sel.Player);
                var lacks = Lacks(sel.Recipe, atHand, sel.Player);
                // A recipe nobody of us knows yet is made of no materials at all: nobody goes, and the game's window says why.
                bool learned = machine?.MissingRequiredRecipe(sel.Recipe, sel.Player) != true;
                if (Fixes.FabWhole.On && (!learned || !Whole(lacks)))
                {
                    sel.NotBefore = now + ShortAgain;
                    if (!learned) { continue; }
                    // What he has just made lies in the machine's output. The game takes nothing from there, but he sees it: not
                    // "missing". Looked at again soon, he will take it out.
                    if (machine?.OutputContainer?.Inventory is Inventory made && made.AllItems.Any())
                    {
                        atHand.AddRange(made.AllItems);
                        lacks = Lacks(sel.Recipe, atHand, sel.Player);
                    }
                    if (Whole(lacks)) { sel.NotBefore = now + Fixes.FabDwell.Value; }
                    else { SayShort(sel, who as Client, lacks, now); }
                    continue;
                }
                helped[key] = now;
                if (lacks.Count > 0) { Help(sel.Player, who as Client, null, sel.Fabricator, sel.Recipe, lacks, auto: true); }
            }
        }

        /// <summary>
        /// The recipe can't be finished with what is aboard: one line that names what is missing, and the store when it sells all of
        /// it here; or that the one kind missing is aboard, in a container nobody of us can open. Not said again for
        /// <see cref="AutoAgain"/> when every kind in it was named to him already (the journal has it).
        /// </summary>
        private static void SayShort(Selection sel, Client client, List<Part> lacks, double now)
        {
            var missing = lacks.Where(p => p.Found < p.Want).ToList();
            string product = sel.Recipe.TargetItem.Name.Value;
            var lack = Listed(missing.Select(p => (p.Name, p.Want - p.Found)));
            bool told = missing.All(p => lackSaid.TryGetValue((sel.Player, p.Prefab), out double at) && now - at < AutoAgain);
            Journal.Note(Tag, $"{sel.Player.Name} 選了 {product}：還差 {lack.Zh} → 不送{(told ? "（剛說過）" : "")}");
            if (told) { return; }
            foreach (var part in missing) { lackSaid[(sel.Player, part.Prefab)] = now; }
            var locked = new List<Item>();
            if (missing.Count == 1) { Sources(missing[0].Prefab, missing[0].Takes, sel.Player, locked); }
            string text = missing.Count == 1 && locked.Count >= missing[0].Want - missing[0].Found
                ? Lines.Get("request.locked", "[item]鎖在[container]裡，我們沒有人打得開。", ("item", missing[0].Name), ("container", LockedIn(locked[0])))
                : missing.All(p => SoldHere(p.Prefab, p.Want - p.Found))
                ? Lines.Get("request.short.store", "[product]的料不夠，還差[lack]，這裡的商店有賣。", ("product", product), ("lack", lack.Said))
                : lacks.Any(p => p.Found > 0)
                ? Lines.Get("request.short", "[product]的料不夠，還差[lack]，其他的先不拿。", ("product", product), ("lack", lack.Said))
                : Lines.Get("request.short.only", "[product]的料不夠，還差[lack]。", ("product", product), ("lack", lack.Said));
            Voice(sel.Player, client, null, "cwp.request.short", text, fresh: true);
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
                if (still) { continue; }
                Drop(r, "玩家換了配方或離開加工台");
            }
        }
    }
}
