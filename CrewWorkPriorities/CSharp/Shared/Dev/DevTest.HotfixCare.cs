// Hotfix 2.22.6.1 (FIXPLAN-1218 §1, package A): the live checks of H1 (player surgery), H2 (table prep), H3 (player
// patients at the station) and H9 (cold storage), in the 救治 group. Read-only; a check whose switch is off has nothing to check.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Hotfix 2.22.6.1's medical checks on this round's real players, tables, shelves and cold items: each compares what the
    /// changed path picks with the item's or the patient's own properties (its place, its saved tag, NonInteractable, the
    /// container's tag), not the rule again.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>Runs the four checks (from <see cref="CareSmoke"/>).</summary>
        private static void HotfixCareSmoke()
        {
            PlayerSurgeryGateSmoke();
            TablePrepPlaceSmoke();
            StationPlayerCapSmoke();
            ColdStoreSmoke();
        }

        /// <summary>
        /// H1: every player the crew may operate on (Surgery.OperablePlayer: &lt;Surgery players&gt;, at home, on a bed or down)
        /// with a surgical need the crew can see gets through the operating pass's own gates. 12-18: the medic promised it 15
        /// times, no "[CWP 手術]" line all evening.
        /// </summary>
        private static void PlayerSurgeryGateSmoke()
        {
            if (!Fixes.SurgeryPlayerGates.On || !Surgery.Settings.Players || !Surgery.Settings.Operate || !NtBridge.Present) { return; }
            var failures = new List<string>();
            int count = 0;
            foreach (var p in Character.CharacterList.Where(Patients.IsPlayerPatient).ToList())
            {
                if (!Surgery.OperablePlayer(p) || Surgery.NeedOf(p, null, Surgery.Examined(p), true)?.Surgical != true) { continue; }
                count++;
                if (Surgery.PassGateProbe(p) is string why) { failures.Add($"{p.Name}：{why}"); }
            }
            if (count > 0) { Sweep("手術（玩家）：要開刀的玩家能進到開刀關卡", failures, count, "個玩家"); }
            PlayerNoteSmoke();
        }

        /// <summary>
        /// H1 review: a player's latest "not operated on" reason reaches the console once the minute is up (on 12-18 terms: the
        /// real blocker after 「還沒有 safesurgery」 was held by the minute and then never written, being the same reason).
        /// </summary>
        private static void PlayerNoteSmoke()
        {
            double now = Timing.TotalTime;
            var failures = new List<string>();
            int count = 0;
            foreach (var p in Character.CharacterList.Where(Patients.IsPlayerPatient).ToList())
            {
                count++;
                if (Surgery.PlayerNoteStale(p, now) is string why) { failures.Add(why); }
            }
            if (failures.Count > 0) { Sweep("手術（玩家）：不開刀的原因有上主控台", failures, count, "個玩家"); }
        }

        /// <summary>
        /// H2: for each operating table at home, the surgical kit the prep would fetch is of the table's own place and carries
        /// no "player placed" tag, and the shelf it would go into is one a bot can open (not decoration, access granted).
        /// </summary>
        private static void TablePrepPlaceSmoke()
        {
            var rules = MedicalKnowledge.SurgeryRules;
            if (!Fixes.TablePrepSafe.On || !Surgery.Settings.Prep || !NtBridge.Present || rules == null || rules.Kit.IsEmpty) { return; }
            var placed = "cwpplayerplaced".ToIdentifier();
            var failures = new List<string>();
            int count = 0;
            double now = Timing.TotalTime;
            foreach (var table in ItemScan.World.Where(i => !i.Removed && i.CurrentHull != null && i.HasTag("operatingtable".ToIdentifier()) &&
                HomeScope.PlaceOf(i.Submarine) != HomePlace.Away).ToList())
            {
                count++;
                var place = HomeScope.PlaceOf(table.Submarine);
                // 2.22.10.2 review (correctness-1): the prep judges for its hand (chosen first); the check takes the nearest bot at home.
                var bot = Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsIncapacitated && HomeScope.IsAtHome(c))
                    .OrderBy(c => Microsoft.Xna.Framework.Vector2.DistanceSquared(c.WorldPosition, table.WorldPosition)).FirstOrDefault();
                if (bot == null) { continue; }
                string label = $"{table.Name}#{table.ID}（{HomeScope.PlaceName(place)}）";
                bool wanted(Item i) => i.Prefab.Identifier == rules.Kit && i.Condition > 0f && i.CurrentHull != table.CurrentHull;
                var item = TablePrep.Find(table, bot, wanted);
                if (item == null)
                {
                    // Two paths: the supply rule's own judgement of each kit against the prep's pick (an ask that can find nothing
                    // left every table bare in 2.22.10.2 before the review).
                    var ask = TablePrep.AskAt(table, bot);
                    var free = ItemScan.World.FirstOrDefault(i => !i.Removed && wanted(i) && i.CurrentHull != null && !i.HiddenInGame &&
                        i.GetRootInventoryOwner() is not Character && !(i.Container?.HasTag("operatingtable".ToIdentifier()) ?? false) &&
                        !TablePrep.Cooling(i, now) && !Surgery.Keeps(i) && TablePrep.ItemRefuses(i, ask) == null);
                    if (free != null) { failures.Add($"{label}：{free.Name}#{free.ID} 物資規則說 {bot.Name} 能拿，整備卻找不到"); }
                    continue;
                }
                var lies = HomeScope.PlaceOf((item.RootContainer ?? item).Submarine);
                if (lies != place) { failures.Add($"{label}：會拿 {item.Name}#{item.ID}，但它在{HomeScope.PlaceName(lies)}"); }
                if (item.HasTag(placed)) { failures.Add($"{label}：會拿玩家放的 {item.Name}#{item.ID}"); }
                var shelf = TablePrep.ShelfFor(item, table.CurrentHull, bot, now)?.Item;
                if (shelf != null && (shelf.NonInteractable || !shelf.IsInteractable(bot) || !shelf.HasAccess(bot)))
                {
                    failures.Add($"{label}：會放進 {shelf.Name}#{shelf.ID}，{bot.Name} 打不開（NonInteractable {shelf.NonInteractable}）");
                }
            }
            if (count > 0) { Sweep("手術台整備：只用自己那一處的器械、不拿玩家放的、架子 bot 用得到、物資規則准的找得到", failures, count, "張手術台"); }
        }

        /// <summary>
        /// H3: the station gate on plain values: a full cap holds a bot back from an ordinary station patient, not from a player
        /// patient (capExempt), and a player patient still waits for the recall and the sub's own work of the kind first.
        /// </summary>
        private static void StationPlayerCapSmoke()
        {
            if (!Fixes.HomePlayerCare.On) { return; }
            bool capHolds = HomeScope.StationGate(false, false, 2, 2, 5, 2, false, false, false) != null;
            bool playerPasses = HomeScope.StationGate(false, false, 2, 2, 5, 2, false, false, false, capExempt: true) == null;
            bool recallHolds = HomeScope.StationGate(false, false, 0, 2, 5, 2, false, true, false, capExempt: true) != null;
            bool subFirst = HomeScope.StationGate(false, true, 0, 2, 5, 2, false, false, false, capExempt: true) != null;
            Check("哨站：玩家傷患不受人手上限（召回、船上同類工作照舊）", capHolds && playerPasses && recallHolds && subFirst,
                $"一般病人被上限擋 {capHolds}、玩家不被上限擋 {playerPasses}、召回照擋 {recallHolds}、船先 {subFirst}");
        }

        /// <summary>
        /// H9: on this round's content, the gel coolant pack (if loaded) needs cold and blood packs don't; at home, every thing
        /// that needs cold and lies in a plain container is sent by HomeFor only to a refrigerated container, or nowhere.
        /// </summary>
        private static void ColdStoreSmoke()
        {
            if (!Fixes.ColdStore.On) { return; }
            var gel = ItemPrefab.Prefabs.FirstOrDefault(p => p.Identifier == "gelipack");
            var blood = ItemPrefab.Prefabs.Where(p => p.Identifier.Value.StartsWith("bloodpack", StringComparison.OrdinalIgnoreCase)).ToList();
            if (gel != null)
            {
                var wrong = blood.Where(Storage.NeedsCold).Select(p => p.Identifier.Value).ToList();
                Check("冷藏：凝膠冰袋要冷藏、血袋不用（從物品 XML 推導）", Storage.NeedsCold(gel) && wrong.Count == 0,
                    $"凝膠冰袋 {Storage.NeedsCold(gel)}{(wrong.Count > 0 ? $"；血袋被當成要冷藏：{string.Join("、", wrong)}" : "")}");
            }
            var bot = Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && !c.IsIncapacitated && HomeScope.IsAtHome(c) && c.CurrentHull != null);
            if (bot == null) { return; }
            var cold = "refrigerated".ToIdentifier();
            var failures = new List<string>();
            int count = 0;
            foreach (var item in ItemScan.World.Where(i => !i.Removed && i.Container != null && !i.Container.HasTag(cold) && Storage.NeedsCold(i.Prefab)).ToList())
            {
                var root = item.RootContainer ?? item;
                if (item.GetRootInventoryOwner() is Character || root.CurrentHull == null || !HomeScope.IsHome(root.Submarine)) { continue; }
                count++;
                var home = Storage.HomeFor(item, bot)?.Item;
                if (home != null && !home.HasTag(cold)) { failures.Add($"{item.Name}#{item.ID}（在 {item.Container.Name}）→ {home.Name}#{home.ID}（不是冷藏容器）"); }
            }
            if (count > 0) { Sweep("冷藏：要冷藏的東西只收進冷藏容器（沒有就留在身上）", failures, count, "件冷藏品"); }
        }
    }
}
