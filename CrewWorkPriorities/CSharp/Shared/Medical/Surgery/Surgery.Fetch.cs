using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the surgeon goes to get before (or while) operating (moved out of Surgery.Operating.cs in 2.21.1). 2.21.1
    /// (audit 12-09 20:01–20:04, about 480 lines): with two items wanted in turn the fetch's start was set again at each
    /// change and its time limit never came; now the first fetch of a run is kept (<see cref="Op.FetchStarted"/>) and a run
    /// that goes on for twice the limit gives up, and each item's "去拿" line is said once per operation. 2.22.10.2 K2 (SPEC K2.2):
    /// everything missing is listed at once; the surgical kit comes first when several of its tools are missing or there is no
    /// room in the pockets; the item fetched is the one the supply source picked (SupplySource.Pick, then SupplySource.Fetch of
    /// that very item: vanilla's search by identifier never crosses the dock and picks its own copy, Ref R151), checked when it
    /// arrives; an abandoned fetch picks again (three times).
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>Per operation: the items whose fetch was said already.</summary>
        private static Dictionary<Op, HashSet<Identifier>> fetchSaid => Mine.fetchSaid;
        /// <summary>What is missing before the first cut (reused by ToFetch).</summary>
        private static List<(Identifier Id, bool More)> fetchList => Mine.fetchList;
        /// <summary>One identifier for SupplySource.Pick (reused).</summary>
        private static readonly List<Identifier> pickIds = new List<Identifier>(1);
        /// <summary>An abandoned fetch picks again this many times before the operation is off (per item: reset when the item changes or arrives).</summary>
        private const int MaxRepicks = 3;
        /// <summary>2.22.10.2 review (medical-3): the arrest needle's fetch gives up after this (s), and the operation goes on without it.</summary>
        private const double NeedleLimit = 20.0;

        /// <summary>
        /// What the surgeon goes to get changed (null: nothing): logged with what it carries (once per item and operation),
        /// and the fetch's time limit counts from here (kept in the Op: vanilla resets the objective).
        /// </summary>
        internal static void Fetching(Op op, Character m, Identifier? id, double now)
        {
            int have = id is Identifier carried ? OnHand(op, m, carried) : 0;
            if (id == op.FetchId)
            {
                // One more of the same (a second suture) is a new fetch: its time counts from the last one brought.
                if (have > op.FetchHave) { (op.FetchHave, op.FetchSince, op.FetchStarted) = (have, now, now); }
                return;
            }
            (op.FetchId, op.FetchSince, op.FetchHave) = (id, now, have);
            // 2.22.10.2 review (correctness-4): the re-picks count per item, not over the whole operation.
            (op.Repicks, op.GaveUp) = (0, null);
            if (id is not Identifier item)
            {
                op.FetchStarted = double.NaN;
                return;
            }
            // 2.22.10.2 review (medical-3): the optional arrest needle has its own limit and doesn't use up the run's (FetchStuck).
            if (double.IsNaN(op.FetchStarted) && !IsNeedle(op, item)) { op.FetchStarted = now; }
            if (fetchSaid.Count > 64) { fetchSaid.Clear(); }
            if (!fetchSaid.TryGetValue(op, out var said)) { fetchSaid[op] = said = new HashSet<Identifier>(); }
            if (!said.Add(item)) { return; }
            Log.Line($"[CWP 手術] {m.Name} {(op.Progress.Opened.Count > 0 ? "縫合前" : "開刀前")}去拿 {ItemName(item)}（身上 {Carried(m, item)} 個" +
                $"{(Settings.Kit && MedicalKnowledge.SurgeryRules?.KitTools.Contains(item) == true ? $"，手術包 {(NtBridge.KitCarried(m) ? "有" : "沒有")}" : "")}）", Color.LightBlue);
        }

        /// <summary>
        /// The fetch of this item has run longer than <paramref name="limit"/> seconds (the arrest needle: <see cref="NeedleLimit"/> at
        /// most, 2.22.10.2 review medical-3).
        /// </summary>
        internal static bool FetchOverdue(Op op, Identifier id, double now, double limit) =>
            op.FetchId == id && now - op.FetchSince > (IsNeedle(op, id) ? System.Math.Min(limit, NeedleLimit) : limit);

        /// <summary>2.22.10.2 review (medical-3): <paramref name="id"/> is the arrest needle ToFetch asked for and it isn't in yet.</summary>
        private static bool IsNeedle(Op op, Identifier id) => !op.NeedleDone && !op.Needle.IsEmpty && id == op.Needle;

        /// <summary>The run of fetches (whatever items, in turn) has gone on for twice <paramref name="limit"/> seconds.</summary>
        internal static bool FetchStuck(Op op, double now, double limit) => !double.IsNaN(op.FetchStarted) && now - op.FetchStarted > limit * 2.0;

        /// <summary>The items asked for in this run ("縫線、手術包").</summary>
        internal static string FetchIds(Op op) =>
            fetchSaid.TryGetValue(op, out var said) && said.Count > 0 ? string.Join("、", said.Select(ItemName)) : op.FetchId is Identifier id ? ItemName(id) : "?";

        /// <summary>A dose still taking effect may look like an empty pocket. Follow the dosing window before fetching again.</summary>
        internal static bool MayFetchPainkiller(int doses, double doseAt, double now) =>
            doses < MaxDoses && (double.IsNaN(doseAt) || now - doseAt >= DoseWait);

        /// <summary>
        /// What to get before going on (null: nothing): before the first cut everything the plan uses (the kit instead of
        /// a tool it has, the painkiller when needed, in arrest the needle first); closing, the sutures; never anything once a
        /// limb is open otherwise. <c>More</c>: one is carried already, fetch another. 2.22.10.2 K2: the whole list is said once
        /// per change, and the kit comes first when two or more of its tools are missing, or one with no free pocket slot (or
        /// after a planned tool was evicted: <see cref="Op.RoomFirst"/>).
        /// </summary>
        internal static (Identifier Id, bool More)? ToFetch(Op op, Character m)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null) { return null; }
            if (op.Progress.CloseOnly || op.Progress.Aborting != null)
            {
                var v = ViewOf(op, danger: false);
                var states = OpenStates(op.Plan, rules);
                int open = op.Progress.Opened.Count(l => IsOpen(v, l, states));
                int have = OnHand(op, m, rules.Close);
                return have >= Math.Max(1, open) || open == 0 ? null : (rules.Close, have > 0);
            }
            if (op.Progress.Opened.Count > 0) { return null; }
            var needle = NeedleOf(op, m);
            if (!needle.IsEmpty && Carried(m, needle) == 0)
            {
                op.Needs.Add(needle);
                op.Needle = needle;
                if (SupplySource.Has(needle, op.Ask)) { return (needle, false); }
                NoNeedle(op, needle);
            }
            bool kit = Settings.Kit && NtBridge.KitCarried(m);
            fetchList.Clear();
            int kitTools = 0;
            foreach (var (id, count) in ItemsFor(op.Plan, rules))
            {
                int have = OnHand(op, m, id);
                if (have >= count || (have == 0 && kit && KitFor(m, id))) { continue; }
                fetchList.Add((id, have > 0));
                if (have == 0 && rules.KitTools.Contains(id) && NtBridge.HasKitTool(id.Value)) { kitTools++; }
            }
            var p = op.Patient;
            if (MayFetchPainkiller(op.Doses, op.DoseAt, GameClock.Now) &&
                !NumbOk(MedicalKnowledge.Strongest(p, Analgesia), MedicalKnowledge.Strongest(p, Unconsciousness), StartBar(p)) && Painkiller(m, p, carriedOnly: true) == null &&
                Painkiller(m, p, carriedOnly: false) is Identifier pain)
            {
                fetchList.Add((pain, false));
            }
            if (fetchList.Count == 0) { return null; }
            SayMissing(op, m);
            if (Settings.Kit && !kit && !rules.Kit.IsEmpty && kitTools > 0 && SupplySource.Has(rules.Kit, op.Ask))
            {
                // Several tools in one trip, or one with no pocket for it (the kit replaces the tools it has).
                if (kitTools >= 2 || op.RoomFirst || !FreeAnySlot(m)) { return (rules.Kit, false); }
                // A tool the kit has, not to be found as itself: the kit (2.22.10.1 review medical-r1-5, on either side of the dock).
                var first = fetchList[0];
                if (!first.More && rules.KitTools.Contains(first.Id) && !SupplySource.Has(first.Id, op.Ask)) { return (rules.Kit, false); }
            }
            return fetchList[0];
        }

        /// <summary>2.22.10.2 K2: the whole list of what is still missing before the first cut, once per list and operation (Detail; 2.23.1: two lists in turn wrote 1919 lines).</summary>
        private static void SayMissing(Op op, Character m)
        {
            var text = new StringBuilder();
            foreach (var (id, more) in fetchList)
            {
                if (text.Length > 0) { text.Append('、'); }
                text.Append(ItemName(id));
                if (more) { text.Append("（再一個）"); }
            }
            Once(op, $"[CWP 手術] {m.Name} 替 {op.Patient.Name} 開刀前還缺：{text}（一次列出；{(NtBridge.KitCarried(m) ? "帶著手術包" : "沒帶手術包")}）", Color.LightBlue);
        }

        /// <summary>A backpack slot (Any) of the medic is empty.</summary>
        private static bool FreeAnySlot(Character m)
        {
            if (m?.Inventory is not CharacterInventory inv) { return false; }
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The very item to fetch for <paramref name="id"/> (SupplySource.Pick on the operation's ask; never one the surgeon carries
        /// already; the one an abandoned fetch gave up on only when no other is there); null with why. <paramref name="claimed"/>: 2.22.10.2 review
        /// (supply-2): the only refusal is another errand's claim (Has counts claimed copies, Pick does not): the caller waits for it
        /// to lapse or arrive (bounded by the fetch's limit) instead of stopping the operation. 2.22.10.2 recheck 2: the copy given
        /// up on is fetched again when it is the only one (r2b-2; <see cref="MaxRepicks"/> bounds the tries); "claimed" is read
        /// from the copies themselves (r2a-2: some copy outside the surgeon's pocket is claimed and none is free), not from the one
        /// best reason, which a pocketed copy outranks. Recheck 3 (r3a-3): only a claimed copy that would pass once the claim
        /// lapses (SupplySource.JudgeUnclaimed) is waited for.
        /// </summary>
        internal static Item PickFor(Op op, Character m, Identifier id, out string why, out bool claimed)
        {
            why = null;
            claimed = false;
            pickIds.Clear();
            pickIds.Add(id);
            var first = SupplySource.Pick(pickIds, op.Ask, out var miss);
            var item = first;
            if (item != null && (item.GetRootInventoryOwner() == m || item == op.GaveUp))
            {
                var gaveUp = op.GaveUp;
                item = SupplySource.Pick(i => i.Prefab.Identifier == id && i != gaveUp && i.GetRootInventoryOwner() != m, op.Ask, out miss);
                if (item == null && first == gaveUp) { item = first; }
            }
            if (item != null) { return item; }
            bool mine = false, other = false, free = false, held = false;
            var under = SupplyMiss.NoneAboard;
            SupplySource.Explain(id, op.Ask, explained);
            foreach (var (copy, w) in explained)
            {
                if (copy.GetRootInventoryOwner() == m) { mine = true; continue; }
                other = true;
                if (w == SupplyMiss.None) { free = true; }
                else if (w == SupplyMiss.Claimed)
                {
                    // 2.22.10.2 recheck 3 (r3a-3): Judge names a claim before the side, the owner and the reserve: only a claimed
                    // copy this ask could take once the claim lapses is worth the wait; the others name their own gate.
                    var after = SupplySource.JudgeUnclaimed(copy, op.Ask);
                    if (after == SupplyMiss.None) { held = true; }
                    else if (SupplyRules.Rank(after) < SupplyRules.Rank(under)) { under = after; }
                }
            }
            explained.Clear();
            claimed = held && !free;
            if (!claimed && miss == SupplyMiss.Claimed && under != SupplyMiss.NoneAboard) { miss = under; }
            why = $"拿不到 {ItemName(id)}（{(other ? SupplyRules.Words(miss) : mine ? "船上沒有別的" : SupplyRules.Words(SupplyMiss.NoneAboard))}）";
            return null;
        }

        /// <summary>2.22.10.2 review (supply-2): the fetch waits for a claimed copy (said once per item and operation).</summary>
        internal static void FetchWaits(Op op, Character m, Identifier id, double limit)
        {
            if (op.WaitSaid == id) { return; }
            op.WaitSaid = id;
            Log.Detail(LogArea.Medical, $"[CWP 手術] {m.Name} 要的 {ItemName(id)} 已有人去拿，先等（最多 {(IsNeedle(op, id) ? System.Math.Min(limit, NeedleLimit) : limit):0} 秒，不取消手術）", Color.LightBlue);
        }

        /// <summary>
        /// 2.22.10.2 review (supply-5): the operation lets go of its picked item (the claim of SurgeryJobs.OperateKey) and forgets it.
        /// </summary>
        internal static void ReleasePick(Op op)
        {
            if (op.Picked != null) { SupplySource.Unclaim(op.Picked, SurgeryJobs.OperateKey(op.Patient)); }
            op.Picked = null;
        }

        /// <summary>
        /// A fetch of <paramref name="item"/> starts: it is the operation's picked item (Keeps holds it), what the surgeon carries
        /// of the plan is counted (the eviction check), and the line names its #ID and the <paramref name="room"/> made for it
        /// (&lt;CareFixes makeroom&gt;, null: none needed yet; 2.23.1: once per item, the room is made by RoomAhead and BeforeTake).
        /// </summary>
        internal static void FetchStart(Op op, Character m, Item item, string room)
        {
            ReleasePick(op);
            op.Picked = item;
            // 2.22.10.2 review (supply-5, medical-2): claimed for this operation, so no runner, resupply or table prep takes it meanwhile
            // (vanilla's one-item fetch gives up once someone else holds it, Ref R158).
            SupplySource.Claim(item, SurgeryJobs.OperateKey(op.Patient));
            op.CarriedBefore.Clear();
            foreach (var id in op.Needs) { op.CarriedBefore[id] = OnHand(op, m, id); }
            Once(op, $"[CWP 手術] {m.Name} 去拿 {item.Name} #{item.ID}（{Storage.HullName(item.CurrentHull)}" +
                $"{(item.Container != null ? $"的{item.Container.Name}" : "")}{(room != null ? $"；先騰位置：{room}" : "")}）", Color.LightBlue);
        }

        /// <summary>
        /// The fetch ended as done: the picked item must be the one now carried (else counted for the self-check, and the operation
        /// is off after <see cref="MaxMismatches"/>); a planned item on hand before and gone now was lost to it (<see cref="Evicted"/>).
        /// </summary>
        internal static void FetchDone(Op op, Character m)
        {
            var item = op.Picked;
            ReleasePick(op);
            (op.Repicks, op.GaveUp) = (0, null);
            if (item != null && !item.Removed && item.GetRootInventoryOwner() != m)
            {
                op.Mismatches++;
                Log.Problem(LogArea.Medical, $"[CWP 手術] {m.Name} 去拿 {item.Name} #{item.ID}，拿到的卻不是它（它在 {Storage.HullName(item.CurrentHull)}）", Color.Orange);
                if (op.Mismatches >= MaxMismatches)
                {
                    op.CarriedBefore.Clear();
                    FetchFailed(op, item.Prefab.Identifier, $"去拿 {item.Name} {op.Mismatches} 次，拿到的都不是它");
                    return;
                }
            }
            Identifier? lost = null;
            foreach (var pair in op.CarriedBefore)
            {
                // Closing, only a suture is a loss (2.25.0, ClosesWith).
                if (Closing(op) && !ClosesWith(op, pair.Key)) { continue; }
                if (OnHand(op, m, pair.Key) < pair.Value) { lost = pair.Key; break; }
            }
            op.CarriedBefore.Clear();
            if (lost is Identifier gone) { Evicted(op, m, item, gone); }
        }

        /// <summary>
        /// The fetch was abandoned (vanilla gave up the walk or the take): pick again up to <see cref="MaxRepicks"/> times, then the
        /// operation is off (before the first cut) or the close-up looks for someone else. True: pick again.
        /// </summary>
        internal static bool FetchAbandoned(Op op, Identifier id)
        {
            var gaveUp = op.Picked;
            ReleasePick(op);
            op.GaveUp = gaveUp;
            op.CarriedBefore.Clear();
            // 2.23.1: refused at the take for want of a slot (BeforeTake): the tools are laid by the patient first, no re-pick is used up.
            if (op.LayNow)
            {
                op.GaveUp = null;
                return true;
            }
            // 2.22.10.2 review (medical-3): the optional arrest needle is not fetched again: the operation goes on without it.
            if (IsNeedle(op, id))
            {
                FetchFailed(op, id, $"沒拿到 {gaveUp?.Name ?? ItemName(id)}");
                return false;
            }
            if (++op.Repicks <= MaxRepicks)
            {
                Log.Detail(LogArea.Medical, $"[CWP 手術] {op.Hands?.Name ?? "?"} 沒拿到 {gaveUp?.Name ?? ItemName(id)}{(gaveUp != null ? $" #{gaveUp.ID}" : "")}，重挑再拿（第 {op.Repicks} 次）", Color.Orange);
                return true;
            }
            FetchFailed(op, id, $"拿不到 {ItemName(id)}（換了 {MaxRepicks} 次）");
            return false;
        }
    }
}
