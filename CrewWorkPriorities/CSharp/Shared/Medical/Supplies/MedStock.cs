// contract 2.22.2 C0 (SPEC-2.22.2.md §3.3; ADDENDUM §21). Owner after fan-out: K1 (the per-second medicine snapshot, cwp_med).
using Barotrauma;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The ship's medicine stock (2.22.2, SPEC §3.3; switch &lt;RuntimeFixes snapshot&gt;): the medical knowledge's counts
    /// (aboard, stock, worn by, our station's) read only the asked prefab's items from the per-second snapshot
    /// (<see cref="ItemScan.ByPrefab(Identifier)"/>) instead of walking every item once per medicine. What counts as ours is
    /// unchanged (<see cref="MedicalKnowledge.Ours(Item)"/>: stolen goods out, the dead off the sub out); each reader keeps its
    /// own test. With the switch off the whole item list is walked as before. cwp_med stock says where each one is and why
    /// it can't be taken (§21.2).
    /// </summary>
    internal static class MedStock
    {
        /// <summary>
        /// The items to look at for one prefab: the snapshot's (APPROX: up to a game second old, every reader checks Removed;
        /// 2.22.4 with the frame driver: the last complete sliced walk, swapped in at phase 0, about 1-2 s old, at most 10 s),
        /// else the whole list (the reader still tests the prefab).
        /// </summary>
        internal static IReadOnlyList<Item> Of(Identifier prefab) => ItemScan.Snapshot ? ItemScan.ByPrefab(prefab) : ItemScan.World;

        /// <summary>
        /// The patient's afflictions in one number (how many, and their strengths summed and rounded to 5): the cached brief
        /// stays while this does (MedBrief).
        /// </summary>
        internal static long Fingerprint(Character patient)
        {
            var health = patient?.CharacterHealth;
            if (health == null) { return 0L; }
            long count = 0, sum = 0;
            foreach (var a in health.GetAllAfflictions())
            {
                if (a?.Prefab == null || a.Prefab.IsBuff || a.Strength < 1f) { continue; }
                count++;
                sum += (long)(a.Strength / 5f) * 31L + (a.Prefab.Identifier.GetHashCode() & 0x3FF);
            }
            return (count << 40) ^ sum;
        }

        /// <summary>The console's cwp_med: "stock &lt;affliction|item&gt;" says where each one is; no word: the overview.</summary>
        internal static string Command(string arg)
        {
            if (!Config.IsAuthority) { return "[CWP] 只有主機端看得到庫存（請在 server 主控台執行）"; }
            if (Submarine.MainSub == null) { return "[CWP] 沒有回合"; }
            var words = (arg ?? "").Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
            if (words.Length >= 2 && words[0].Equals("stock", System.StringComparison.OrdinalIgnoreCase)) { return Stock(string.Join(" ", words.Skip(1))); }
            if (words.Length == 1 && !words[0].Equals("stock", System.StringComparison.OrdinalIgnoreCase)) { return Stock(words[0]); }
            return Overview();
        }

        /// <summary>The medical kit's counts and the snapshot's state.</summary>
        private static string Overview()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[CWP] 醫藥庫存（物品快照{(ItemScan.Snapshot ? "開" : "關：每次都看全部物品")}）");
            foreach (var k in MedicalKnowledge.Kit().Take(40))
            {
                sb.AppendLine($"  {k.Name}：船上 {MedicalKnowledge.CountAboard(k.Item)}/{k.Need}｜站裡 {MedicalKnowledge.StationStock(k.Item)}（{k.For}）");
            }
            if (RescueGate.MissingRoundLine() is string missing) { sb.AppendLine($"  {missing.Replace("[CWP 回合] ", "")}"); }
            sb.Append("  cwp_med stock <病症或物品>：每一個在哪裡、誰身上、為什麼拿不到");
            return sb.ToString();
        }

        /// <summary>Where each one of an item (or of every remedy of an affliction) is, and the gate a caregiver meets.</summary>
        private static string Stock(string what)
        {
            var id = what.Trim().ToIdentifier();
            var items = new List<Identifier>();
            if (ItemPrefab.Prefabs.ContainsKey(id)) { items.Add(id); }
            else if (MedicalKnowledge.Of(id) != null) { items.AddRange(MedicalKnowledge.RemediesFor(id).Select(r => r.Item).Distinct().Take(8)); }
            else
            {
                var byName = ItemPrefab.Prefabs.FirstOrDefault(p => p.Name.Value.Equals(what.Trim(), System.StringComparison.OrdinalIgnoreCase));
                if (byName != null) { items.Add(byName.Identifier); }
            }
            if (items.Count == 0) { return $"[CWP] cwp_med：不認得「{what}」（物品或病症的 identifier，或物品名稱）"; }
            var asker = WorldState.caregivers.FirstOrDefault(c => !c.IsDead && Config.IsManagedBot(c)) ?? Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && !c.IsDead);
            var sb = new StringBuilder();
            sb.AppendLine($"[CWP] 醫藥庫存：{what}（閘門以 {asker?.Name ?? "沒有 bot"} 的角度）");
            foreach (var item in items) { sb.AppendLine(ItemLine(item, asker)); }
            return sb.ToString().TrimEnd();
        }

        /// <summary>One item: counts aboard and in the station, then where they lie (by place and holder) and the gates.</summary>
        private static string ItemLine(Identifier id, Character asker)
        {
            string name = ItemPrefab.Prefabs.TryGet(id, out var prefab) ? prefab.Name.Value : id.Value;
            var places = new Dictionary<string, int>();
            var gates = new Dictionary<string, int>();
            bool device = MedicalKnowledge.IsDevice(id);
            foreach (var i in Of(id))
            {
                if (i.Removed || i.Prefab.Identifier != id || !MedicalKnowledge.Counts(i.ConditionPercentage, device)) { continue; }
                var root = i.GetRootInventoryOwner();
                string place = root is Character holder ? $"{holder.Name} 身上"
                    : HomeScope.PlaceOf(i.Submarine) switch { HomePlace.Station => "站裡", HomePlace.Away => "別的船或關卡", _ => i.Container != null ? "船上的櫃子" : "船上地上" };
                places[place] = places.GetValueOrDefault(place) + 1;
                if (asker != null && HomeScope.PlaceOf(i.Submarine ?? (root as Character)?.Submarine) != HomePlace.Away)
                {
                    string gate = root == asker ? "自己身上" : RescueGate.GateWords(i, asker);
                    gates[gate] = gates.GetValueOrDefault(gate) + 1;
                }
            }
            string where = places.Count == 0 ? "一個都沒有" : string.Join("、", places.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"));
            string gateText = gates.Count == 0 ? "" : $"｜閘門：{string.Join("、", gates.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))}";
            return $"  {name}[{id}]：船上算 {MedicalKnowledge.CountAboard(id)}、站裡 {MedicalKnowledge.StationStock(id)}｜{where}{gateText}";
        }
    }
}
