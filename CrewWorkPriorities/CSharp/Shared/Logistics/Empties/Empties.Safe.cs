using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 安全拆解 (2.21.0 g4, &lt;Empties scrap="safe"&gt;, the default): a spent thing goes to the deconstructor only when every
    /// rule holds, each read from the loaded content (never from names) and cached per prefab like the recycle recipes:
    /// S1 it was used up by its own function (a use, a shot, running, or a tool that drains it as a cartridge; rotting,
    /// hatching and reading don't count); S2 there is no other way out (no refill, no recycle recipe, no recipe that takes
    /// it at 0 %, no container in the content that tops it up); S3 something comes out of it at its condition on the very
    /// machine (vanilla removes an input whenever any output is listed for the machine, even if none is made at that
    /// condition); S4 nothing special (not alien, medical or a weapon, no quality, not attached); S5 never a player's (on a
    /// player, or handled by one this round); S6 the sub's or found away, our deconstructor, at home, in peace (the routine's
    /// own gates); S7 the start checked at the machine (only this item in its input, nobody using it, not running), else it
    /// is taken back out and the reason said. In vanilla that is in practice the empty extinguisher (aluminium back).
    /// </summary>
    internal static partial class Empties
    {
        /// <summary>The content facts the safe rules need, gathered once over every loaded prefab.</summary>
        private sealed class ScrapFacts
        {
            /// <summary>Identifiers and tags of things a container drains by use (a welder's fuel tank, a flashlight's cell).</summary>
            public readonly HashSet<Identifier> Drained = new HashSet<Identifier>();
            /// <summary>Identifiers and tags of things some container raises the condition of (shelves, docks, a mod's refill station).</summary>
            public readonly HashSet<Identifier> Refilled = new HashSet<Identifier>();
            /// <summary>2.23.1: the same by the container that does it, for the verdict's words and the check (<see cref="RefillersOf"/>).</summary>
            public readonly List<(ItemPrefab Container, List<Identifier> Reached)> Refillers = new List<(ItemPrefab, List<Identifier>)>();
            /// <summary>Identifiers of things a fabrication recipe takes at 0 %.</summary>
            public readonly HashSet<Identifier> TakenIds = new HashSet<Identifier>();
            /// <summary>Tags of things a fabrication recipe takes at 0 %.</summary>
            public readonly HashSet<Identifier> TakenTags = new HashSet<Identifier>();
            /// <summary>2.22.6.1 (canisters-2): gathered with &lt;ShipFixes refilltag&gt; on (a refilling effect's HasTag condition honoured).</summary>
            public bool TagFiltered;
        }

        private static ScrapFacts scrapFacts;
        /// <summary>The verdict of a prefab whose definition could not be read (the smoke check fails on it).</summary>
        internal const string UnreadableWhy = "讀不懂這件的定義，不拆";
        /// <summary>Prefabs whose definition the content facts could not read (the smoke check fails on them).</summary>
        private static readonly List<string> factErrors = new List<string>();
        /// <summary>Per prefab, the safe rules' verdict at 0 % and the reason in words.</summary>
        private static readonly Dictionary<ItemPrefab, (bool Ok, string Why)> safeOf = new Dictionary<ItemPrefab, (bool, string)>();
        /// <summary>Kinds of effect that mean "using it": a use, a shot, running, wearing (not decay, containing, hatching, eating).</summary>
        private static readonly HashSet<string> UseTypes = new HashSet<string> { "onuse", "onsecondaryuse", "onactive", "onfire", "onwearing" };
        /// <summary>Kinds of effect that use the thing itself up (wearing is excluded: worn gear is never scrap).</summary>
        private static readonly HashSet<string> OwnUseTypes = new HashSet<string> { "onuse", "onsecondaryuse", "onactive", "onfire" };
        private static readonly string[] ItemsAttributes = { "items", "item", "identifiers", "tags", "identifier", "tag" };
        private static readonly string[] TargetAttributes = { "targets", "targetidentifiers", "targettags", "targetnames" };

        /// <summary>
        /// The prefab part of the safe rules (S1, S2, the prefab side of S3 and S4) for a spent thing at 0 % whose refill and
        /// recycle verdicts already said no (<see cref="Verdict(ItemPrefab, float, out string, string)"/> asks first).
        /// </summary>
        internal static bool SafeScrap(ItemPrefab prefab, out string why)
        {
            if (prefab == null) { why = "沒有物品"; return false; }
            if (safeOf.TryGetValue(prefab, out var known)) { why = known.Why; return known.Ok; }
            bool ok;
            try { ok = JudgeSafe(prefab, out why); }
            catch (Exception e)
            {
                ModLog.Error($"Empties.SafeScrap({prefab.Identifier})", e);
                ok = false;
                why = UnreadableWhy;
            }
            safeOf[prefab] = (ok, why);
            return ok;
        }

        private static bool JudgeSafe(ItemPrefab prefab, out string why)
        {
            var category = prefab.Category;
            if ((category & (MapEntityCategory.Alien | MapEntityCategory.Medical | MapEntityCategory.Weapon)) != 0) { why = "沒拆：外星、醫療或武器類"; return false; }
            if (!prefab.AllowDeconstruct) { why = "沒拆：這件不能拆"; return false; }
            var facts = Facts();
            if (!UsedUpByUse(prefab) && !Matches(facts.Drained, prefab)) { why = "沒拆：0% 不是用掉的（腐壞、孵化、讀完之類）"; return false; }
            if (facts.TakenIds.Contains(prefab.Identifier) || (!prefab.VariantOf.IsEmpty && facts.TakenIds.Contains(prefab.VariantOf)) || prefab.Tags.Any(facts.TakenTags.Contains))
            {
                why = "沒拆：有配方收 0% 的它";
                return false;
            }
            if (Matches(facts.Refilled, prefab))
            {
                var by = RefillersOf(prefab).Select(p => p.Name.Value).Distinct().ToList();
                why = $"沒拆：有容器能把它充回來（{string.Join("、", by.Take(3))}{(by.Count > 3 ? $" 等 {by.Count} 種" : "")}）";
                return false;
            }
            var outputs = prefab.DeconstructItems.Where(d => d.RequiredOtherItem.Length == 0).ToList();
            var atZero = outputs.Where(d => YieldsAt(d, 0f)).ToList();
            if (atZero.Count == 0) { why = "沒拆：拆了也拿不到東西"; return false; }
            if (prefab.RandomDeconstructionOutput && atZero.Count < prefab.DeconstructItems.Length) { why = "沒拆：拆出的東西是隨機的，可能什麼都沒有"; return false; }
            why = $"用完了（不能充、沒有回收配方；拆得出：{OutputNames(atZero)}）";
            return true;
        }

        /// <summary>The output is made at this condition (a share, 0-1; vanilla's comparison in Deconstructor.ProcessItem).</summary>
        private static bool YieldsAt(DeconstructItem d, float share) => !(share < d.MinCondition) && !(share > d.MaxCondition);

        private static string OutputNames(IEnumerable<DeconstructItem> outputs) =>
            string.Join("、", outputs.Select(d => ItemPrefab.Prefabs.TryGet(d.ItemIdentifier, out ItemPrefab p) ? p.Name.Value : d.ItemIdentifier.Value).Distinct());

        /// <summary>
        /// S3 at the machine: the item may be deconstructed and something comes out of it at its condition on
        /// <paramref name="machine"/> (no other item needed); with random output, every listed output must come out.
        /// </summary>
        internal static bool MachineYields(Item item, Item machine)
        {
            if (item == null || machine == null || item.Removed || !item.AllowDeconstruct) { return false; }
            float share = item.MaxCondition > 0f ? item.Condition / item.MaxCondition : 0f;
            var valid = item.Prefab.DeconstructItems.Where(d => d.IsValidDeconstructor(machine)).ToList();
            if (valid.Count == 0) { return false; }
            bool Made(DeconstructItem d) => d.RequiredOtherItem.Length == 0 && YieldsAt(d, share);
            return item.Prefab.RandomDeconstructionOutput ? valid.All(Made) : valid.Any(Made);
        }

        /// <summary>What comes out of the item on the machine at its condition (for the line), in words.</summary>
        private static string MachineOutputs(Item item, Item machine)
        {
            float share = item.MaxCondition > 0f ? item.Condition / item.MaxCondition : 0f;
            return OutputNames(item.Prefab.DeconstructItems.Where(d => d.IsValidDeconstructor(machine) && d.RequiredOtherItem.Length == 0 && YieldsAt(d, share)));
        }

        /// <summary>The item side of S4 and S5 (null: may be scrapped): no quality, not fixed to a wall, never a player's.</summary>
        private static string SafeItemWhy(Item item)
        {
            if (item.Quality > 0) { return "沒拆：有品質等級"; }
            if (item.GetComponent<Holdable>()?.Attached == true) { return "沒拆：裝在牆上"; }
            if (Ownership.PlayerTouched(item)) { return "沒拆：玩家剛拿過"; }
            return null;
        }

        /// <summary>
        /// S7, the trip's last step at the machine (the item is in its input): starts it only when the input holds exactly
        /// this item, nobody else has the machine selected, it isn't running, no player has handled the item since and it
        /// still makes something of it; otherwise the item is taken back out (into the bot's hands, else down beside the
        /// machine), the reason is kept for <see cref="Judge"/>, and the trip ends here. True: the trip is over either way.
        /// </summary>
        private static bool StartScrap(Deconstructor machine, Item item, Character bot)
        {
            var input = machine.InputContainer.Inventory;
            string why = null;
            if (machine.IsActive) { why = "拆解機已經在跑"; }
            else if (input.AllItems.Any(i => i != item)) { why = "拆解機裡有別的東西"; }
            else if (UsingMachine(machine.Item, bot) is Character user) { why = $"有人在用拆解機（{user.Name}）"; }
            else if (Ownership.PlayerTouched(item)) { why = "玩家剛拿過"; }
            else if (!MachineYields(item, machine.Item)) { why = "拆了也拿不到東西"; }
            if (why == null)
            {
                ItemLedger.Deconstruct(machine, bot, "空容器拆解"); // 2.22.2 (ADDENDUM §11.3): through the item-removal ledger.
                if (machine.IsActive) { return true; }
                why = "拆解機啟動不了（沒電？）";
            }
            scrapRefused[item] = why;
            if (!item.Removed && item.ParentInventory == input && !(bot.Inventory?.TryPutItem(item, bot, CharacterInventory.AnySlot) ?? false)) { item.Drop(bot); }
            return true;
        }

        /// <summary>
        /// A scrap trip whose start was refused at the machine: the line says why, the machine isn't tried again for this item
        /// for a while, and what the bot carries back gets another way out now (the bin of its place, its cabinet).
        /// </summary>
        private static void ScrapRefused(Trip trip, string why, double now)
        {
            var item = trip.Item;
            scrapHeld[item] = (now + SkipTime, $"上次沒拆（{why}）");
            // 2.22.8 (W5, <BoardFixes jobswave2>): the machine's refusal is the bot's CraftRetry on this item's job, same wait.
            if (BoardJobs.Wave2) { FailMemory.Note(trip.Bot, JobKey(item), EndCause.CraftRetry, now, why, (float)SkipTime); }
            if (scrapHeld.Count > 256) { foreach (var gone in scrapHeld.Where(p => p.Key.Removed || p.Value.Until <= now).Select(p => p.Key).ToList()) { scrapHeld.Remove(gone); } }
            pass?.Leave($"沒拆：{why}");
            bool carried = !item.Removed && item.GetRootInventoryOwner() == trip.Bot;
            Log.Line($"[CWP 回收] {trip.Bot.Name} 沒拆 {Label(item)}：{why}（{(item.Removed ? "不見了" : carried ? "拿回身上" : "放在拆解機旁")}）", Color.Orange);
            if (carried) { Stow(trip.Bot, item); }
        }

        /// <summary>A scrap verdict that goes elsewhere now under scrap="safe": one line per item now and then ("[CWP 回收] 沒拆：拆了也拿不到東西").</summary>
        private static void NoteNoScrap(Item item, EmptyKind kind, Plan plan)
        {
            if (kind != EmptyKind.Scrap || plan.Exit == Exit.Scrap || plan.NoScrap == null || Settings.Scrap != "safe") { return; }
            // Only the safe rules' own reasons: no machine at all, a busy one or the station's property was 2.20.7's quiet wait.
            if (plan.NoScrap == NoMachineWhy || plan.NoScrap == StationScrapWhy) { return; }
            string next = plan.Exit switch
            {
                Exit.Bin => "放進空罐箱",
                Exit.Home => "收回櫃子",
                Exit.None => "先留著",
                _ => plan.Exit.ToString()
            };
            Note(item, $"[CWP 回收] 沒拆：{plan.NoScrap}（{Label(item)}，{next}）", Color.LightBlue);
        }

        /// <summary>Someone other than <paramref name="except"/> has the machine selected now (a player at the deconstructor).</summary>
        private static Character UsingMachine(Item machine, Character except)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c != except && !c.Removed && !c.IsDead && c.IsAnySelectedItem(machine)) { return c; }
            }
            return null;
        }

        /// <summary>S1 by its own function: an effect of using it that lowers its own condition (not decay, not a container's).</summary>
        private static bool UsedUpByUse(ItemPrefab prefab)
        {
            var root = prefab.ConfigElement?.Element;
            if (root == null) { return false; }
            foreach (var effect in root.Descendants().Where(e => Is(e, "StatusEffect")))
            {
                if (InContainable(effect, root) != null || !OwnUseTypes.Contains((Attr(effect, "type") ?? "").ToLowerInvariant())) { continue; }
                var targets = Words(Attr(effect, "target") ?? Attr(effect, "targettype"));
                if (targets.Count > 0 && !targets.Contains("this")) { continue; }
                if (ConditionChange(effect) is float change && change < 0f) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Forgets the content facts and the verdicts (each round: content packages may change between rounds, and the
        /// prefab objects with them); gathered again on the first spent thing that could be scrap.
        /// </summary>
        private static void ResetSafe()
        {
            scrapFacts = null;
            safeOf.Clear();
            factErrors.Clear();
        }

        /// <summary>For the smoke check: the prefabs whose definition the content facts could not read (gathering them first).</summary>
        internal static IReadOnlyList<string> FactErrors()
        {
            Facts();
            return factErrors;
        }

        /// <summary>The content facts, gathered on first use (one pass over the prefabs and their recipes).</summary>
        private static ScrapFacts Facts()
        {
            bool tagged = Fixes.RefillTag.On;
            if (scrapFacts != null && scrapFacts.TagFiltered == tagged) { return scrapFacts; }
            // The switch changed since the facts were gathered (a settings reload, a legacy round): gathered again, verdicts too.
            if (scrapFacts != null) { safeOf.Clear(); }
            factErrors.Clear();
            var facts = new ScrapFacts { TagFiltered = tagged };
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                // One mod's odd definition must not cost every other item its verdict.
                try
                {
                    var root = prefab.ConfigElement?.Element;
                    if (root != null) { ScanContainer(prefab, root, facts); }
                    foreach (var recipe in prefab.FabricationRecipes?.Values ?? Enumerable.Empty<FabricationRecipe>())
                    {
                        foreach (var req in recipe.RequiredItems)
                        {
                            if (!req.IsConditionSuitable(0f)) { continue; }
                            if (req is FabricationRecipe.RequiredItemByTag byTag) { facts.TakenTags.Add(byTag.Tag); }
                            else if (req is FabricationRecipe.RequiredItemByIdentifier byId) { facts.TakenIds.Add(byId.ItemPrefabIdentifier); }
                            else { foreach (var p in req.ItemPrefabs) { facts.TakenIds.Add(p.Identifier); } }
                        }
                    }
                }
                catch (Exception e)
                {
                    ModLog.Error($"Empties.Facts({prefab.Identifier})", e);
                    factErrors.Add($"{prefab.Identifier}：{e.GetType().Name} {e.Message}");
                }
            }
            scrapFacts = facts;
            return facts;
        }

        /// <summary>
        /// The effects of one prefab on what it contains: an effect inside a Containable reaches that Containable's items, one
        /// elsewhere (the welder's tool, the container itself) every item it may contain, unless the effect names its targets.
        /// </summary>
        private static void ScanContainer(ItemPrefab container, XElement root, ScrapFacts facts)
        {
            List<Identifier> all = null;
            foreach (var effect in root.Descendants().Where(e => Is(e, "StatusEffect")))
            {
                if (!Words(Attr(effect, "target") ?? Attr(effect, "targettype")).Contains("contained")) { continue; }
                if (ConditionChange(effect) is not float change || change == 0f) { continue; }
                bool use = UseTypes.Contains((Attr(effect, "type") ?? "").ToLowerInvariant());
                if (change < 0f && !use) { continue; }
                List<Identifier> reached = Ids(effect, TargetAttributes);
                // 2.22.6.1 (canisters-2, <ShipFixes refilltag>): a refill limited by the contained item's own tag (vanilla's
                // shelves: <Conditional HasTag="refillableoxygensource"/>) reaches only that tag, not all its Containable takes.
                if (reached.Count == 0 && change > 0f && facts.TagFiltered && RequiredTags(effect) is List<Identifier> tags) { reached = tags; }
                // 2.23.1: the same limit written as a requirement (vanilla's and most mods' diving suits, topped up in a powered
                // locker: <RequiredItem items="refillableoxygensource" type="Contained"/>). Without it every suit "refilled" any
                // oxygen source it takes, a single-use cell too. A suit has one tank slot, so what it requires is what it fills.
                if (reached.Count == 0 && change > 0f && facts.TagFiltered && RequiredContained(effect) is List<Identifier> required) { reached = required; }
                if (reached.Count == 0)
                {
                    var holder = InContainable(effect, root);
                    reached = holder != null ? Ids(holder, ItemsAttributes) : all ??= root.Descendants().Where(e => Is(e, "Containable")).SelectMany(c => Ids(c, ItemsAttributes)).ToList();
                }
                (change > 0f ? facts.Refilled : facts.Drained).UnionWith(reached);
                if (change > 0f) { facts.Refillers.Add((container, reached)); }
            }
        }

        /// <summary>
        /// 2.22.6.1 (canisters-2): the tags a contained item must have for the effect to act on it: its Conditional children's
        /// plain HasTag values (not negated, not about the container), when they bind (the effect's Comparison is And, or
        /// that is its only Conditional; vanilla's default comparison is Or). Null: no such condition.
        /// </summary>
        private static List<Identifier> RequiredTags(XElement effect)
        {
            var conditions = effect.Elements().Where(e => Is(e, "Conditional")).ToList();
            if (conditions.Count == 0) { return null; }
            bool and = string.Equals(Attr(effect, "comparison"), "and", StringComparison.OrdinalIgnoreCase);
            var tags = new List<Identifier>();
            foreach (var c in conditions)
            {
                if (string.Equals(Attr(c, "targetcontainer"), "true", StringComparison.OrdinalIgnoreCase) || Attr(c, "hastag") is not string text) { continue; }
                text = text.Trim();
                if (text.StartsWith("!") || text.StartsWith("neq ", StringComparison.OrdinalIgnoreCase)) { continue; }
                if (text.StartsWith("eq ", StringComparison.OrdinalIgnoreCase)) { text = text.Substring(3); }
                tags.AddRange(Words(text).Select(w => w.ToIdentifier()));
            }
            return tags.Count > 0 && (and || conditions.Count == 1) ? tags : null;
        }

        /// <summary>2.23.1: what a contained item must be for the effect to act: its RequiredItem children of type Contained (null: none).</summary>
        private static List<Identifier> RequiredContained(XElement effect)
        {
            List<Identifier> ids = null;
            foreach (var e in effect.Elements().Where(e => Is(e, "RequiredItem") || Is(e, "RequiredItems")))
            {
                if (!string.Equals(Attr(e, "type"), "contained", StringComparison.OrdinalIgnoreCase)) { continue; }
                (ids ??= new List<Identifier>()).AddRange(Ids(e, ItemsAttributes));
            }
            return ids?.Count > 0 ? ids : null;
        }

        /// <summary>2.23.1: the containers of the loaded content that raise this thing's condition (the verdict "有容器能把它充回來").</summary>
        internal static List<ItemPrefab> RefillersOf(ItemPrefab prefab)
        {
            var found = new List<ItemPrefab>();
            foreach (var (container, reached) in Facts().Refillers)
            {
                if (!found.Contains(container) && reached.Any(id => id == prefab.Identifier || id == prefab.VariantOf || prefab.Tags.Contains(id))) { found.Add(container); }
            }
            return found;
        }

        /// <summary>The condition an effect adds (negative: takes); null when it doesn't change it, or sets it to 0 or below.</summary>
        private static float? ConditionChange(XElement effect)
        {
            var text = Attr(effect, "condition");
            if (text == null || !float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value)) { return null; }
            bool set = string.Equals(Attr(effect, "setvalue"), "true", StringComparison.OrdinalIgnoreCase);
            return set ? (value > 0f ? value : (float?)null) : value;
        }

        /// <summary>The Containable an element sits in below <paramref name="root"/> (null: none).</summary>
        private static XElement InContainable(XElement e, XElement root)
        {
            for (var p = e.Parent; p != null && p != root; p = p.Parent)
            {
                if (Is(p, "Containable")) { return p; }
            }
            return null;
        }

        /// <summary>
        /// The identifiers and tags named by every one of these attributes that is present (a Containable may name both
        /// identifiers and tags: missing one would miss a refilling shelf).
        /// </summary>
        private static List<Identifier> Ids(XElement e, string[] names)
        {
            var ids = new List<Identifier>();
            foreach (var name in names)
            {
                if (Attr(e, name) is string text) { ids.AddRange(Words(text).Select(w => w.ToIdentifier())); }
            }
            return ids;
        }

        /// <summary>The prefab, its parent of a variant, or one of its tags is in the set.</summary>
        private static bool Matches(HashSet<Identifier> set, ItemPrefab prefab) =>
            set.Contains(prefab.Identifier) || (!prefab.VariantOf.IsEmpty && set.Contains(prefab.VariantOf)) || prefab.Tags.Any(set.Contains);

        private static bool Is(XElement e, string name) => string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase);

        private static string Attr(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))?.Value;

        private static HashSet<string> Words(string text) =>
            new HashSet<string>((text ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim().ToLowerInvariant()));
    }
}
