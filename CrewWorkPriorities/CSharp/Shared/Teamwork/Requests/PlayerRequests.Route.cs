// 2.22.1 P2 (player requests): where the stacks come from (SPEC §5.3) and the Deliver jobs that carry them (one per load).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Sources, loads and the Deliver jobs of the request book.</summary>
    internal static partial class PlayerRequests
    {
        /// <summary>Stacks of a full inventory slot one load carries at most (a bot's free slots, kept modest).</summary>
        private const int SlotsPerLoad = 3;
        /// <summary>Seconds added to every other bot's cost when the player named one (the named bot wins when it is free).</summary>
        private const float NamedBonus = 60f;
        /// <summary>A stack at or above this condition (%) goes before a worse one.</summary>
        private const float GoodCondition = 50f;

        /// <summary>Plans the loads of every part of an open request that still needs some, from the nearest good stacks.</summary>
        private static void Plan(Request r)
        {
            foreach (var part in r.Parts)
            {
                if (part.Exhausted) { continue; }
                int inFlight = LoadsOf(r).Where(l => l.Part == part).Sum(l => l.Count);
                int need = part.Want - part.Delivered - inFlight;
                if (need <= 0) { continue; }
                var locked = new List<Item>();
                var hands = Hands();
                var sources = Sources(part.Prefab, part.Takes, r.Player, locked);
                if (sources.Count < need) { Short(r, part, sources.Count, inFlight, locked); }
                int take = Math.Min(need, sources.Count);
                int at = 0;
                while (at < take)
                {
                    int slot = FreeSlot(r);
                    if (slot < 0) { break; }
                    var sample = sources[at];
                    bool both = !sample.AllowedSlots.Contains(InvSlotType.Any);
                    int cap = both ? 1 : Math.Max(1, part.Prefab.MaxStackSizeCharacterInventory) * SlotsPerLoad;
                    var load = new Load
                    {
                        Request = r,
                        Part = part,
                        Index = slot,
                        Key = new WorkKey(WorkKind.Deliver, r.Serial * LoadSlots + slot, (int)r.Task),
                        BothHands = both,
                    };
                    for (int n = 0; n < cap && at < take && (n == 0 || SameKeys(sources[at - 1], sources[at], hands)); n++) { load.Items.Add(sources[at++]); }
                    load.Place = PlaceOfLoad(load);
                    load.Job = JobOf(load);
                    loads.Add(load);
                    if (!r.Dips && DipsIntoReserve(part.Prefab, load.Items)) { r.Dips = true; }
                }
            }
        }

        /// <summary>
        /// Fewer stacks than wanted. None at all: an earlier request has them, they are locked away from all of us
        /// (<paramref name="locked"/>), they lie where nobody got at them, or there is "nothing here" (with the craft or shop hint).
        /// Some while an earlier request holds the rest is "只剩 N 個，先給了 X"; otherwise "只找到 N 個". The part then wants only
        /// what it can get.
        /// </summary>
        private static void Short(Request r, Part part, int found, int inFlight, List<Item> locked)
        {
            // A "!做" order's output still in a running machine: wait for it (the request expires like any other).
            if (r.Order != null) { return; }
            part.Exhausted = true;
            var other = loads.Where(l => !l.Finished && l.Request != r && l.Part.Prefab == part.Prefab).Select(l => l.Request).OrderBy(q => q.AskedAt).ThenBy(q => q.Serial).FirstOrDefault();
            if (found == 0 && inFlight == 0 && part.Delivered == 0)
            {
                if (other != null) { SayTo(r, null, "request.taken", "[item]都先給[other]了。", ("item", part.Name), ("other", other.Player?.Name ?? "")); }
                else if (locked.Count > 0) { SayTo(r, null, "request.locked", "[item]鎖在[container]裡，我們沒有人打得開。", ("item", part.Name), ("container", LockedIn(locked[0]))); }
                else if (part.Skip.Any(Lies)) { SayTo(r, null, "request.noreach", "[item]還在，但我們拿不到。", ("item", part.Name)); }
                else { SayTo(r, null, NoneId(), NoneText(), ("item", part.Name)); Hint(r, part.Prefab); }
            }
            else if (other != null) { SayTo(r, null, "request.scarce", "只剩 [n] 個，先給了 [other]。", ("n", (found + inFlight + part.Delivered).ToString()), ("other", other.Player?.Name ?? "")); }
            else { SayTo(r, null, "request.few", "[item] 只找到 [n] 個，先送這些。", ("item", part.Name), ("n", (found + inFlight + part.Delivered).ToString())); }
            r.Reasoned = true;
            part.Want = part.Delivered + inFlight + found;
        }

        /// <summary>The "nothing here" line's id: aboard and in the station at home, aboard only away.</summary>
        private static string NoneId() => TakeGate.AtHome ? "request.none" : "request.noneaboard";

        /// <summary>The "nothing here" line's Traditional Chinese text.</summary>
        private static string NoneText() => TakeGate.AtHome ? "船上和哨站都沒有 [item]。" : "船上沒有 [item]。";

        /// <summary>After "nothing here": that the store here sells it, else the craft command when the crew could make it now.</summary>
        private static void Hint(Request r, ItemPrefab prefab)
        {
            if (SoldHere(prefab, 1)) { Tell(r, Lines.Get("request.store", "站點有賣 [item]。", ("item", prefab.Name.Value))); }
            else if (CanMake(prefab, r.Player)) { Tell(r, Lines.Get("request.craft", "可以做：!做 [item]", ("item", prefab.Name.Value))); }
        }

        /// <summary>A store of the outpost we are docked at sells us this many now (vanilla's store menu's own tests).</summary>
        private static bool SoldHere(ItemPrefab prefab, int count) =>
            WorldState.Docked && WorldState.AtOutpost && Compat.BuyOffer(prefab, out _, out _, out int left) && left >= count;

        /// <summary>"!做" would do it now: a stay at home, a fabricator of ours for the recipe, and all it needs aboard (nothing out of the player's own pockets).</summary>
        private static bool CanMake(ItemPrefab prefab, Character player)
        {
            if (!Fixes.HomeCraft.On || HomeLoop.Mode != HomeMode.Docked || Speaker(player) is not Character bot) { return false; }
            var fabs = StockTargets.OurFabs();
            return prefab.FabricationRecipes.Values.Any(recipe =>
                Fabrication.Makers(fabs, recipe, bot).Count > 0 && Whole(Lacks(recipe, new List<Item>(), player)));
        }

        /// <summary>The prefab scan's candidates with the snapshot off (reused: read before the next call).</summary>
        private static List<Item> prefabScratch => Mine.prefabScratch;

        /// <summary>
        /// The items of one prefab: the snapshot's own list (2.22.4, K1 cut item 3), else the prefab scan's candidates
        /// (2.22.7, K4, W6: ItemScan.Candidates instead of ItemIndex; a superset, the callers test the prefab). The list is
        /// reused: read it before asking again.
        /// </summary>
        private static IReadOnlyList<Item> OfPrefab(ItemPrefab prefab)
        {
            if (ItemScan.Snapshot) { return ItemScan.ByPrefab(prefab); }
            ItemScan.Candidates(p => p == prefab, prefabScratch);
            return prefabScratch;
        }

        /// <summary>
        /// The stacks of one kind a bot may bring the player now (those that fit): the good ones first, then those at least half of
        /// the crew can get at, then the nearest. What nobody at home can open is left out (into <paramref name="locked"/>).
        /// </summary>
        private static List<Item> Sources(ItemPrefab prefab, Func<Item, bool> fits, Character player, List<Item> locked = null)
        {
            var found = new List<(Item Item, bool Worse, bool Few, float Seconds)>();
            var hands = Hands();
            // The stacks of one container share its lock and the way to it.
            var boxes = new Dictionary<Item, (int Openers, float Seconds)>();
            // 2.22.4 (K1, cut item 3): the snapshot's own list of the prefab (the same items the index's candidates kept).
            var pool = OfPrefab(prefab);
            foreach (var item in pool)
            {
                if (item.Prefab != prefab || item.Removed || Reserved(item) || !SourceOk(item, player)) { continue; }
                if (fits != null && !fits(item)) { continue; }
                if (item.Container == null || !boxes.TryGetValue(item.Container, out var at))
                {
                    at = (Openers(item, hands), HullChart.Seconds(item.WorldPosition, player.WorldPosition, false));
                    if (item.Container != null) { boxes[item.Container] = at; }
                }
                if (at.Openers == 0 && hands.Count > 0)
                {
                    if (item.Container != null) { locked?.Add(item); }
                    continue;
                }
                found.Add((item, item.ConditionPercentage < GoodCondition, at.Openers * 2 < hands.Count, at.Seconds));
            }
            return found.OrderBy(f => f.Worse).ThenBy(f => f.Few).ThenBy(f => f.Seconds).Select(f => f.Item).ToList();
        }

        /// <summary>
        /// A stack a bot may take for the player: lying in the sub (or our station at home), in storage or loose, not on anyone,
        /// not in a resident's machine, not loaded into a device or a tool or suit, not the mission's cargo (three copper out of a crate, and a
        /// delivery of 98 % fails at the end), and allowed by the take gate.
        /// </summary>
        private static bool SourceOk(Item item, Character player)
        {
            if (HomeScope.Foreign(item) || item.IsSalvageMissionItem ||
                (!item.AllowedSlots.Contains(InvSlotType.Any) && AIObjectiveDeliver.ProtectedCargo(item))) { return false; }
            if (item.GetComponent<Pickable>() == null || item.GetRootInventoryOwner() is Character) { return false; }
            if (item.GetComponent<Holdable>() is Holdable held && held.Attached) { return false; }
            var place = HomeScope.PlaceOf((item.RootContainer ?? item).Submarine);
            if (place == HomePlace.Away || (place == HomePlace.Station && !TakeGate.AtHome)) { return false; }
            if (HomeScope.IsHarborMachine(item)) { return false; }
            if (item.Container is Item box && !StorageLike(box, item)) { return false; }
            return TakeGate.Judge(item, player) == PlayerFirstVerdict.Free;
        }

        /// <summary>The container holds things for taking: storage, a crate, a machine's output; not a device, tool, weapon or suit it is loaded in.</summary>
        private static bool StorageLike(Item box, Item item)
        {
            if (box.GetComponent<Fabricator>() is Fabricator fab) { return item.ParentInventory == fab.OutputContainer?.Inventory && !fab.IsActive; }
            if (box.GetComponent<Deconstructor>() is Deconstructor de) { return item.ParentInventory == de.OutputContainer?.Inventory; }
            if (box.GetComponent<Powered>() != null || box.GetComponent<Turret>() != null) { return false; }
            return box.GetComponent<Wearable>() == null && box.GetComponent<RangedWeapon>() == null && box.GetComponent<MeleeWeapon>() == null &&
                box.GetComponent<RepairTool>() == null && box.GetComponent<Sprayer>() == null;
        }

        /// <summary>The load's side for the station gate: the station when its stacks lie there or the player is in it.</summary>
        private static HomePlace PlaceOfLoad(Load load)
        {
            if (HomeScope.InStation(load.Request.Player)) { return HomePlace.Station; }
            foreach (var item in load.Items)
            {
                if (HomeScope.PlaceOf((item.RootContainer ?? item).Submarine) == HomePlace.Station) { return HomePlace.Station; }
            }
            return HomePlace.Sub;
        }

        /// <summary>
        /// Taking these stacks dips into a reserve: a life-critical target's reserved materials (StockTargets.Reserved), or a
        /// sub-side stock target of this very item that would fall below what it wants.
        /// </summary>
        private static bool DipsIntoReserve(ItemPrefab prefab, List<Item> items)
        {
            string id = prefab.Identifier.Value;
            if (StockTargets.Reserved(id) > 0) { return true; }
            int fromSub = items.Count(i => HomeScope.PlaceOf((i.RootContainer ?? i).Submarine) == HomePlace.Sub);
            if (fromSub == 0) { return false; }
            gaps.Clear();
            StockTargets.Gaps(HomeSide.Sub, gaps);
            foreach (var gap in gaps)
            {
                if (!string.Equals(gap.Target.Variant, id, StringComparison.OrdinalIgnoreCase) && !prefab.Tags.Contains(gap.Target.Variant.ToIdentifier())) { continue; }
                if (gap.Have - fromSub < gap.Want) { return true; }
            }
            return false;
        }

        /// <summary>Scratch for the stock gaps.</summary>
        private static readonly List<StockGap> gaps = new List<StockGap>();

        /// <summary>The load's Deliver job: Support class, for a player, valued by HomeValue.OfRequest, its site the first stack's room.</summary>
        private static HomeJob JobOf(Load load)
        {
            var r = load.Request;
            var first = load.Items[0];
            var site = (first.RootContainer ?? first).CurrentHull ?? first.CurrentHull;
            var needs = WorkNeeds.ForPlayer | (load.BothHands ? WorkNeeds.BothHands : WorkNeeds.None);
            var offer = new WorkOffer(load.Key, $"{load.Part.Name} ×{load.Count} → {r.Player?.Name}", Audit.Mechanism.Request,
                HomeValue.OfRequest(r.AtFabricator || r.Task == HomeTask.FabHelp), siteHull: site?.ID ?? 0, cls: WorkClass.Support, needs: needs);
            return new HomeJob
            {
                Offer = offer,
                Owner = Audit.Mechanism.Request,
                Place = load.Place,
                Cost = bot => CostOf(load, bot),
                Start = bot => Start(load, bot),
                Wanted = () => !load.Finished && !r.Closed && Here(r.Player),
                Ended = (lease, end, why) => Ended(load, end, why),
            };
        }

        /// <summary>A bot's seconds for the load: to the stacks, then to the player (+60 for everyone but the bot the player named; +infinity without the hands for it, or a key to where it lies).</summary>
        private static float CostOf(Load load, Character bot)
        {
            if (load.Finished || bot == null || (load.BothHands && bot.LockHands) || LockedFor(load, bot)) { return float.PositiveInfinity; }
            var first = load.Items.FirstOrDefault(i => !i.Removed);
            var player = load.Request.Player;
            if (first == null || player == null) { return float.PositiveInfinity; }
            float there = HullChart.Seconds(bot.WorldPosition, first.WorldPosition, bot.IsProtectedFromPressure);
            float back = HullChart.Seconds(first.WorldPosition, player.WorldPosition, false);
            var named = load.Request.Named;
            return there + back + (named != null && named != bot ? NamedBonus : 0f);
        }

        /// <summary>Granted: the bot's objective for the load (added to its list), the grant line once per request; null: it can't start.</summary>
        private static AIObjective Start(Load load, Character bot)
        {
            var r = load.Request;
            if (load.Finished || r.Closed || !Here(r.Player) || (bot?.AIController as HumanAIController)?.ObjectiveManager is not AIObjectiveManager manager) { return null; }
            // 2.26.0 (F4): the last run's result is read within the second (Track): what it missed or took back must not be fetched once more before that.
            if (load.Objective is AIObjectiveDeliver last && last.Finished && (last.Missed.Count > 0 || last.WentBack)) { return null; }
            if (load.Objective != null && !load.Objective.Finished && load.Bot == bot) { return load.Objective; }
            var player = r.Player;
            var objective = new AIObjectiveDeliver(bot, manager, load.Items, player, r.Task == HomeTask.FabHelp ? r.Fabricator : null,
                Fixes.DeliverPriority.Value, item => TakeGate.May(item, bot, Audit.Mechanism.Request, player));
            if (r.Task == HomeTask.Deliver && load.BothHands && load.Items.Count == 1)
            {
                objective.RequestedCargo = item => !r.Closed && !load.Finished && load.Objective == objective && load.Bot == bot &&
                    load.Items[0] == item && (r.Client == null || Compat.ClientOf(player) == r.Client);
            }
            // V1 order: a player's request (chat command) answered (2.22.10 C0 tag)
            manager.AddObjective(objective);
            load.Bot = bot;
            load.Objective = objective;
            r.EverHeld = true;
            Journal.Note(Tag, $"#{r.Serial} {bot.Name} 接下：{load.Part.Name} ×{load.Count} → {player.Name}");
            if (!r.GrantSaid)
            {
                r.GrantSaid = true;
                string dip = r.Dips ? Lines.Get("request.dip", "（這是出港要用的，之後會補）") : "";
                if (r.Task == HomeTask.FabHelp) { SayTo(r, bot, "request.fabgo", "我去拿 [lack]。", ("lack", r.Spoken)); }
                else { SayText(r, bot, Lines.Get("request.ok", "[player]，[item] ×[n] 我去拿，馬上送到。", ("player", player.Name), ("item", load.Part.Name), ("n", load.Part.Want.ToString())) + dip); }
            }
            return objective;
        }

        /// <summary>The lease ended: an objective still going stops (the step reads what it did and plans the rest again).</summary>
        private static void Ended(Load load, LeaseEnd end, string why)
        {
            if (load.Objective != null && !load.Objective.Finished) { load.Objective.Stop(string.IsNullOrEmpty(why) ? end.ToString() : why); }
        }

        /// <summary>Reads a finished load's objective: what arrived and where, what went missing (one re-plan), what went back.</summary>
        private static void Track(Load load)
        {
            var o = load.Objective;
            if (o == null || !o.Finished) { return; }
            var r = load.Request;
            var part = load.Part;
            load.Finished = true;
            loads.Remove(load);
            part.Delivered += o.Given + o.HadAlready;
            if (o.Given > 0) { Delivered(r, load, o); }
            else if (o.HadAlready > 0) { SayTo(r, load.Bot, "request.have", "[item] 已經拿到了。", ("item", part.Name)); }
            if (o.ReturnedTo != null)
            {
                // Only "the player walked away" is said as that; a load that took too long or found no way is said as it was,
                // and planned once more before the request is closed (2.22.1 review).
                if (o.Failure == "玩家走遠了")
                {
                    SayTo(r, load.Bot, "request.returned", "[player] 走遠了，[item] 放回 [container] 了。", ("player", r.Player?.Name ?? ""), ("item", part.Name), ("container", o.ReturnedTo.Name));
                    Close(r, "玩家走遠了，放回去");
                    return;
                }
                r.Reasoned = true;
                if (part.Replans < 1)
                {
                    part.Replans++;
                    part.Exhausted = false;
                    SayTo(r, load.Bot, "request.retry", "[item] 這趟沒送成（[why]），先放回 [container]，等一下再送。", ("item", part.Name), ("why", o.Failure), ("container", o.ReturnedTo.Name));
                    return;
                }
                SayTo(r, load.Bot, "request.failed", "[item] 送不過去（[why]），放回 [container] 了；需要再叫一次。", ("item", part.Name), ("why", o.Failure), ("container", o.ReturnedTo.Name));
                Close(r, $"{o.Failure}，放回去");
                return;
            }
            if (o.WentBack && o.Given + o.HadAlready == 0)
            {
                // Nowhere to put it back (it lay on the floor, or its cabinet is full or gone): the tidying has it now. Planned again,
                // the next bot would take the next stack to the same end, and so on.
                r.Reasoned = true;
                SayTo(r, load.Bot, "request.undelivered", "[item]送不過去（[why]），需要的話再叫一次。", ("item", part.Name), ("why", o.Failure));
                Close(r, o.Failure);
                return;
            }
            if (o.Missed.Count > 0 && o.Given + o.HadAlready < load.Count)
            {
                part.Skip.UnionWith(o.Missed);
                if (part.Replans < 1)
                {
                    part.Replans++;
                    part.Exhausted = false;
                }
                else
                {
                    part.Want = part.Delivered + LoadsOf(r).Where(l => l.Part == part).Sum(l => l.Count);
                    if (o.Missed.Any(Lies)) { SayTo(r, load.Bot, "request.noreach", "[item]還在，但我們拿不到。", ("item", part.Name)); }
                    else { SayTo(r, load.Bot, "request.gone", "[item] 不見了。", ("item", part.Name)); }
                    r.Reasoned = true;
                }
            }
        }

        /// <summary>The delivery line: into the inventory, into a machine's input, or at the feet.</summary>
        private static void Delivered(Request r, Load load, AIObjectiveDeliver o)
        {
            string item = load.Part.Name;
            string n = o.Given.ToString();
            switch (o.Where)
            {
                case DeliverWhere.Input:
                    SayTo(r, load.Bot, "request.input", "[item] ×[n] 放進 [machine] 了。", ("item", item), ("n", n), ("machine", o.IntoMachine?.Name ?? ""));
                    break;
                case DeliverWhere.Feet:
                    SayTo(r, load.Bot, "request.feet", "[player]，[item] ×[n] 放在你腳邊。", ("item", item), ("n", n), ("player", r.Player.DisplayName));
                    break;
                default:
                    SayTo(r, load.Bot, "request.done", "[player]，[item] ×[n] 放進你背包了。", ("item", item), ("n", n), ("player", r.Player.DisplayName));
                    break;
            }
        }
    }
}
