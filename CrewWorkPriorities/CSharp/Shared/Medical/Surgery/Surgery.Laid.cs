// 2.23.1 (play 12-22 22:15:24-22:16:27, 1918 swaps of the suture and the surgical kit): the ends of a fetch that can't go on
// swapping. (1) The same item is not fetched twice within RefetchGap s unless the last fetch brought one. (2) What a fetch lost
// is counted; at MaxEvictions the swapping stops. (3) With no slot to free, the tools carried are laid by the patient and used
// from there (<CareFixes makeroom>). Why no set of tools can loop: let "on hand" be the planned units carried or laid, each up
// to its count. BeforeTake refuses a take that would drop one, a lay-down keeps them on hand, so no fetch lowers it; a finished
// fetch raises it by one, an unfinished one counts against MaxRepicks (a lay-down against the tools in the pockets, which only
// fetches add to). So an operation makes at most (units missing) x (1 + MaxRepicks) fetches, whatever the tools and their order.
// What takes a tool away from outside (someone picks it up, the patient walks off) is met by (1), (2) and FetchStuck's 90 s.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The surgeon's fetches: the rate guard, the eviction limit, and the tools laid by the patient (2.23.1).</summary>
    internal static partial class Surgery
    {
        /// <summary>The operation's part for the fetch limits and the laid tools (2.23.1).</summary>
        internal sealed partial class Op
        {
            /// <summary>Tools put down by the patient to be used from there.</summary>
            public readonly List<Item> Laid = new List<Item>();
            /// <summary>No slot could be freed: the tools carried are laid by the patient before the next fetch.</summary>
            public bool LayNow;
            /// <summary>Per item: when its last fetch started and how many were on hand then.</summary>
            public readonly Dictionary<Identifier, (double At, int Have)> Fetched = new Dictionary<Identifier, (double, int)>();
            /// <summary>The lines already written for this operation (<see cref="Once"/>).</summary>
            public readonly HashSet<string> SaidLines = new HashSet<string>();
        }

        /// <summary>The same item is not fetched again within this long (s), unless the last fetch brought one.</summary>
        private const double RefetchGap = 2.0;
        /// <summary>Planned tools lost to a fetch before the swapping stops; twice as many end the operation.</summary>
        private const int MaxEvictions = 3;
        /// <summary>Fetches that ended as done without the picked item before the operation is off.</summary>
        private const int MaxMismatches = 3;
        /// <summary>A laid tool is within reach this close to the patient (px; the kit's own reach is 200).</summary>
        private const float LaidReach = 200f;

        /// <summary>The most planned tools one operation lost to its own fetches this round (the self-check 手術 (i), also after the operation).</summary>
        internal static int WorstEvictions { get => Mine.WorstEvictions; private set => Mine.WorstEvictions = value; }

        private static void ResetLaid() => WorstEvictions = 0;

        /// <summary>The operation only closes what is open now: a close-up, or one that was stopped.</summary>
        private static bool Closing(Op op) => op.Progress.CloseOnly || op.Progress.Aborting != null;

        /// <summary>
        /// 2.25.0: the closing starts with its own counts, whoever closes. With the operation's (tools fetched wrongly or pushed out,
        /// sutures that didn't hold) one more miss ended the closing, and the incision stayed open.
        /// </summary>
        private static void StartClosing(Op op)
        {
            op.Mismatches = op.Evictions = 0;
            op.RoomFirst = op.LayNow = false;
            op.Fetched.Clear();
            op.Misses.Clear();
        }

        /// <summary>
        /// 2.25.0: closing, the suture is all that is needed: it may push any other tool out of the hands (the kit, which can't be
        /// laid down and has no slot), rather than leave the wound open.
        /// </summary>
        private static bool ClosesWith(Op op, Identifier id) => Closing(op) && MedicalKnowledge.SurgeryRules is MedicalKnowledge.SurgeryRulesRow rules && id == rules.Close;

        /// <summary>A line of an operation that a repeat of the same state would write again: written once per operation (Fact D of 12-22: 5875 lines).</summary>
        private static void Once(Op op, string line, Color color, bool key = false)
        {
            if (op != null && !op.SaidLines.Add(line)) { return; }
            if (key) { Log.Key(LogArea.Medical, line, color); }
            else { Log.Detail(LogArea.Medical, line, color); }
        }

        /// <summary>False: this item's last fetch started less than <see cref="RefetchGap"/> s ago and nothing more is on hand since.</summary>
        internal static bool MayFetch(Op op, Character m, Identifier id, double now)
        {
            int have = OnHand(op, m, id);
            if (op.Fetched.TryGetValue(id, out var last) && now - last.At < RefetchGap && have <= last.Have) { return false; }
            op.Fetched[id] = (now, have);
            return true;
        }

        /// <summary>
        /// The fetch lost <paramref name="lost"/> (a planned tool on hand before it, gone after it). At <see cref="MaxEvictions"/> the
        /// tools are laid by the patient instead, or the operation ends; the count and the reason are said once each.
        /// </summary>
        private static void Evicted(Op op, Character m, Item got, Identifier lost)
        {
            op.Evictions++;
            op.RoomFirst = true;
            WorstEvictions = System.Math.Max(WorstEvictions, op.Evictions);
            Once(op, $"[CWP 手術] {m.Name} 拿 {got?.Name ?? "?"} 時把要用的 {ItemName(lost)} 擠掉了 → 之後先騰位置、先拿手術包（<CareFixes makeroom>）", Color.Orange, key: true);
            if (op.Evictions < MaxEvictions) { return; }
            if (op.Evictions < MaxEvictions * 2 && Fixes.CareMakeRoom.On && Layable(op, m))
            {
                op.LayNow = true;
                Once(op, $"[CWP 手術] {m.Name} 要用的器械被擠掉 {op.Evictions} 次 → 不再換來換去，把器械放到 {op.Patient.Name} 旁邊用", Color.Orange, key: true);
                return;
            }
            FetchFailed(op, lost, $"身上放不下要用的器械（互相擠掉 {op.Evictions} 次）");
        }

        /// <summary>Usable units of a planned item the surgeon can use now: carried, or laid by the patient.</summary>
        private static int OnHand(Op op, Character m, Identifier id)
        {
            int n = Carried(m, id);
            foreach (var i in op.Laid) { if (IsLaid(op, i, id)) { n++; } }
            return n;
        }

        /// <summary>A usable unit of the item laid by the patient (null: none).</summary>
        private static Item LaidItem(Op op, Identifier id)
        {
            foreach (var i in op.Laid) { if (IsLaid(op, i, id)) { return i; } }
            return null;
        }

        /// <summary>The laid item is still that, still lying in the patient's room within reach.</summary>
        private static bool IsLaid(Op op, Item i, Identifier id) =>
            i.Prefab.Identifier == id && !i.Removed && i.Condition > 0f && i.ParentInventory == null && i.CurrentHull != null && i.CurrentHull == op.Patient.CurrentHull &&
            Vector2.DistanceSquared(i.WorldPosition, op.Patient.WorldPosition) < LaidReach * LaidReach;

        /// <summary>
        /// A tool that can be used from beside the patient: planned, not the surgical kit (Neurotrauma asks for it in the pockets),
        /// not medicine given by its own step (the needle, a painkiller), nor what another tool is loaded with.
        /// </summary>
        private static bool MayLay(Op op, Item i)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            var id = i.Prefab.Identifier;
            return rules != null && op.Needs.Contains(id) && id != rules.Kit && id != op.Needle && !rules.Painkillers.ContainsKey(id) &&
                !rules.Anesthetics.Contains(id) && !op.Plan.Ops.Any(o => o.Steps.Any(s => s.Loaded == id));
        }

        /// <summary>The surgeon has a tool in the hands or the backpack slots that can be laid down.</summary>
        private static bool Layable(Op op, Character m) => m?.Inventory is CharacterInventory inv && inv.AllItems.Any(i => i.ParentInventory == inv && MayLay(op, i));

        /// <summary>
        /// No slot can be freed for the next tool: true, the tools carried are laid by the patient first, or with none to lay the
        /// operation stops with the reason. False: the hands are free of its tools, or it closes and needs only this one: the take
        /// may use them (BeforeTake guards it).
        /// </summary>
        internal static bool LayOrStop(Op op, Character m, Identifier id)
        {
            if (!m.HeldItems.Any(i => Planned(op, i))) { return false; }
            if (Layable(op, m)) { op.LayNow = true; }
            else if (ClosesWith(op, id)) { return false; }
            else { FetchFailed(op, id, $"身上沒有空位放 {ItemName(id)}，也沒有可以放下的東西"); }
            return true;
        }

        /// <summary>By the patient: the tools carried in the hands and the backpack slots are put down there and used from there (<see cref="Apply"/>).</summary>
        internal static void LayTools(Op op, Character m)
        {
            op.LayNow = false;
            if (m?.Inventory is not CharacterInventory inv) { return; }
            var names = new List<string>();
            foreach (var i in inv.AllItems.Where(i => i.ParentInventory == inv && MayLay(op, i)).Distinct().ToList())
            {
                i.Drop(m);
                if (i.ParentInventory != null) { continue; }
                if (!op.Laid.Contains(i)) { op.Laid.Add(i); }
                if (!names.Contains(i.Name)) { names.Add(i.Name); }
            }
            if (names.Count > 0) { Once(op, $"[CWP 手術] {m.Name} 身上沒有空位 → 把 {string.Join("、", names)} 放在 {op.Patient.Name} 旁邊，從那裡拿來用（<CareFixes makeroom>）", Color.LightBlue, key: true); }
        }
    }
}
