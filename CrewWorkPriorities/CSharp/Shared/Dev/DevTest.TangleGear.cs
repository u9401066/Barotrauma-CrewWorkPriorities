// 2.21.3 (R2): the gear part of `cwp:scenario tangle gear` (SPEC section 9), called by DevTest.Tangle.cs (R1).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The combat loadout in the tangle scenario (2.21.3). Before phase 1: G's outer garment goes to a far cabinet, a body
    /// armour into a cabinet one or two rooms away, and an idle, unkillable Team2 human in the dry room farthest (by the
    /// hull chart) from both G and the armour is reported, so the real boarding trigger and contact clock run: G is to fetch
    /// and wear it within 40 s with nothing else of its inventory lost; then a helmet in the intruder's room is refused
    /// ("來不及" or the route; always by the real clock). If the intruder isn't known within 10 s, or no room on this sub
    /// leaves the trip its margin, the test contact clock (60 s) stands in, logged "測試鐘". The planner assumes any known
    /// intruder walks (SPEC 1), so the first setup's intruder two or three rooms from G was refused in run 1 of 2.21.3 on the
    /// Nautilus ("來不及（7+8 秒 ≥ 接敵 5 秒）"): the setup, not the planner, was wrong. After phase 4 (the hostiles gone): the
    /// quiet shrunk to 10 s, the change back within 30 s (armour in a cabinet, the slot as before, nothing on the floor);
    /// then G armours again and a diving suit is put on over it (vanilla drops the vest): DISPLACED within 2 s, and once
    /// the suit is off the armour goes home.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>One gear run's state.</summary>
        private sealed class GearRun
        {
            public Character G, X;
            public Item Armour, Late, Suit, WasOuter;
            public List<Item> Before = new List<Item>();
            public float Disable = float.NaN;
            public double Start;
            public Action<string, bool, string> Result;
        }

        private static GearRun gearRun;
        private static readonly string[] ArmourIds = { "bodyarmor", "piratebodyarmor" };
        private static readonly string[] HelmetIds = { "ballistichelmet1", "ballistichelmet2", "ballistichelmet3", "piratehelmet" };

        /// <summary>
        /// The gear phase before phase 1: <paramref name="g"/> is the scenario's guard; each outcome goes to
        /// <paramref name="result"/> (name, pass, detail; null: logged); <paramref name="done"/> runs when the phase is over
        /// (at most about 75 s; at once when it is skipped).
        /// </summary>
        internal static void TanglePhaseGear(Character g, Action<string, bool, string> result, Action done)
        {
            var run = gearRun = new GearRun { G = g, Result = result, Start = Timing.TotalTime };
            if (g == null || g.IsDead || !CombatGear.Inside(g) || !Fixes.GearCombat.On || g.Inventory == null)
            {
                GearResult(run, "戰備換裝：略過", true, g == null ? "沒有 G" : !Fixes.GearCombat.On ? "<GearFixes combatgear> 關" : "G 不在船上");
                done?.Invoke();
                return;
            }
            var rooms = GearRooms(g.CurrentHull);
            var outer = g.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes);
            if (outer != null && !DivingGear.IsDivingGear(outer) && GearFarCabinet(g, outer) is ItemContainer far && far.Inventory.TryPutItem(outer, g)) { run.WasOuter = outer; }
            run.Before = g.Inventory.FindAllItems(i => i != run.WasOuter, recursive: true);
            var armourPrefab = ArmourIds.Select(id => ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab p) ? p : null).FirstOrDefault(p => p != null);
            ItemContainer cabinet = null;
            (Hull Room, float Contact, float Eta) spot = (null, 0f, 0f);
            foreach (var c in armourPrefab == null ? Enumerable.Empty<ItemContainer>() : GearCabinets(rooms, 1, 2).Where(c => c.Inventory.CanProbablyBePut(armourPrefab)).Take(12))
            {
                var place = GearFarRoom(g, c.Item.WorldPosition, c.Item.CurrentHull);
                if (place.Room != null && (spot.Room == null || place.Contact - place.Eta > spot.Contact - spot.Eta)) { cabinet = c; spot = place; }
            }
            if (cabinet == null || spot.Room == null)
            {
                GearResult(run, "戰備換裝：略過", true, armourPrefab == null ? "沒有護甲" : "1–2 間外沒有放得下護甲、又有乾的房間放得下入侵者的櫃子");
                done?.Invoke();
                return;
            }
            var xRoom = spot.Room;
            string clock = GearClock(spot);
            Entity.Spawner.AddItemToSpawnQueue(armourPrefab, cabinet.Inventory, onSpawned: i => run.Armour = i);
            run.X = GearSpawnIntruder(run, xRoom);
            Log($"情境 tangle gear：{g.Name} 外衣 {(run.WasOuter == null ? "原本沒穿" : $"{run.WasOuter.Name} 移到遠處")}｜{armourPrefab.Name} 放進 {cabinet.Item.Name} @{Storage.HullName(cabinet.Item.CurrentHull)}｜入侵者在 {Storage.HullName(xRoom)}" +
                $"（接敵約 {spot.Contact:0} 秒、走過去穿好約 {spot.Eta:0} 秒）{clock}");
            for (int t = 1; t <= 50; t++)
            {
                int at = t;
                After(at, "tangle gear", () => GearSecond(run, at, done));
            }
        }

        /// <summary>One second of the gear phase: the intruder made known (fallback: the test clock), the trip, then the refused helmet.</summary>
        private static void GearSecond(GearRun run, int at, Action done)
        {
            if (gearRun != run || run.Start < 0) { return; }
            var g = run.G;
            if (run.X != null && !run.X.Removed && !WorldState.Intruders.Contains(run.X))
            {
                if (ManagedBots().FirstOrDefault(c => !c.IsDead) is Character reporter) { Awareness.Report(reporter, "reportintruders", run.X.CurrentHull); }
                if (at == 10 && CombatGear.TestContact < 0f)
                {
                    CombatGear.TestContact = 60f;
                    Log("情境 tangle gear +10s：入侵者還沒被知道 → 測試鐘（接敵 60 秒）", Color.Orange);
                }
            }
            var r = CombatGear.RecordOf(g, InvSlotType.OuterClothes);
            bool wearing = run.Armour != null && g.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes) == run.Armour;
            if (run.Late == null && wearing)
            {
                var lost = run.Before.Where(i => !i.Removed && i.GetRootInventoryOwner() != g).Select(i => i.Name).ToList();
                GearResult(run, "戰備換裝：40 秒內穿上、身上的東西一件不少", at <= 40 && lost.Count == 0 && r != null,
                    $"+{at}s 穿上 {run.Armour.Name}｜紀錄 {(r == null ? "沒有" : CombatGear.StateWords(r.State))}｜少了 {(lost.Count == 0 ? "沒有" : string.Join("、", lost))}｜接敵估 {r?.Contact:0} 秒{(CombatGear.TestContact >= 0 ? "（測試鐘）" : "")}");
                var helmet = HelmetIds.Select(id => ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab p) ? p : null).FirstOrDefault(p => p != null);
                var near = helmet == null || run.X?.CurrentHull == null ? null : GearCabinets(GearRooms(run.X.CurrentHull), 0, 1).FirstOrDefault(c => c.Inventory.CanProbablyBePut(helmet));
                if (near == null)
                {
                    GearResult(run, "戰備換裝：來不及的頭盔不去拿", true, "略過：入侵者旁邊沒有放得下頭盔的櫃子");
                    GearFinish(run, done);
                    return;
                }
                // The late helmet is judged by the real clock (a test clock would send G next to the intruder).
                if (WorldState.Intruders.Contains(run.X)) { CombatGear.TestContact = -1f; }
                Entity.Spawner.AddItemToSpawnQueue(helmet, near.Inventory, onSpawned: i => run.Late = i);
                After(15, "tangle gear late", () =>
                {
                    var head = CombatGear.RecordOf(g, InvSlotType.Head);
                    bool went = head != null && head.Armour == run.Late;
                    GearResult(run, "戰備換裝：來不及的頭盔不去拿", !went, $"{helmet.Name} 在 {near.Item.Name} @{Storage.HullName(near.Item.CurrentHull)}：{(went ? $"去拿了（{CombatGear.StateWords(head.State)}）" : "沒去")}");
                    GearFinish(run, done);
                });
                return;
            }
            if (run.Late == null && at == 50)
            {
                GearResult(run, "戰備換裝：40 秒內穿上、身上的東西一件不少", false, $"50 秒還沒穿上（{(r == null ? "沒有紀錄" : CombatGear.StateWords(r.State))}；{CombatGear.Summary()}；{GearVerdict(run)}）");
                GearFinish(run, done);
            }
        }

        /// <summary>The gear phase is over: the intruder taken away, the test clock off; then the scenario goes on.</summary>
        private static void GearFinish(GearRun run, Action done)
        {
            if (run.Start < 0) { return; }
            run.Start = -1;
            GearRemoveIntruder(run);
            CombatGear.TestContact = -1f;
            done?.Invoke();
        }

        /// <summary>
        /// The restore part after phase 4: the quiet shrunk to 10 s, the change back within 30 s; then G armours again, a
        /// diving suit goes on over the vest (DISPLACED within 2 s) and comes off 5 s later, and the vest goes home within 60 s.
        /// </summary>
        internal static void TanglePhaseRestore(Character g, Action<string, bool, string> result, Action done)
        {
            var run = gearRun;
            if (run == null || run.G != g || run.Armour == null || CombatGear.RecordOf(g, InvSlotType.OuterClothes) == null)
            {
                Log("情境 tangle gear 換回：略過（G 沒有戰備紀錄）", Color.Orange);
                done?.Invoke();
                return;
            }
            run.Result = result ?? run.Result;
            CombatGear.TestQuiet = 10f;
            GearPoll(45, () => CombatGear.RecordOf(g, InvSlotType.OuterClothes) == null, took =>
            {
                var a = run.Armour;
                bool home = a != null && !a.Removed && a.GetRootInventoryOwner() is not Character && a.ParentInventory != null;
                bool slot = g.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes) == null;
                var floor = run.Before.Where(i => !i.Removed && i.ParentInventory == null && i.Container == null).Select(i => i.Name).ToList();
                GearResult(run, "戰備換裝：安靜 10 秒後 30 秒內換回（護甲回櫃子、格子照舊、地上沒東西）", took >= 0 && took <= 40 && home && slot && floor.Count == 0,
                    $"{(took < 0 ? "45 秒沒換回" : $"{took:0} 秒")}｜{a?.Name} 在 {CombatGear.Where(a, g)}｜外衣 {g.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes)?.Name ?? "空"}｜地上 {(floor.Count == 0 ? "沒有" : string.Join("、", floor))}");
                GearDisplace(run, done);
            });
        }

        /// <summary>The synthetic DISPLACED: armoured again (a fresh intruder), a diving suit over the vest, the suit off, the vest home.</summary>
        private static void GearDisplace(GearRun run, Action done)
        {
            var g = run.G;
            var home = run.Armour?.RootContainer ?? run.Armour;
            (Hull Room, float Contact, float Eta) far = (null, 0f, 0f);
            if (home != null && !run.Armour.Removed) { far = GearFarRoom(g, home.WorldPosition, home.CurrentHull); }
            if (far.Room == null || !ItemPrefab.Prefabs.TryGet("divingsuit".ToIdentifier(), out ItemPrefab suitPrefab))
            {
                GearEnd(run, "略過移位：沒有房間或潛水衣", done);
                return;
            }
            run.X = GearSpawnIntruder(run, far.Room);
            string clock = GearClock(far);
            Log($"情境 tangle gear 移位：入侵者在 {Storage.HullName(far.Room)}（接敵約 {far.Contact:0} 秒、走過去穿好約 {far.Eta:0} 秒）{clock}");
            GearPoll(45, () => CombatGear.RecordOf(g, InvSlotType.OuterClothes) is CombatGear.GearRecord r && r.State == GearState.Worn, took =>
            {
                GearRemoveIntruder(run);
                if (took < 0)
                {
                    GearEnd(run, "略過移位：45 秒內沒再穿上", done);
                    return;
                }
                Entity.Spawner.AddItemToSpawnQueue(suitPrefab, g.WorldPosition - g.Submarine.Position, g.Submarine, onSpawned: suit =>
                {
                    run.Suit = suit;
                    (g.AIController as HumanAIController)?.TakeItem(suit, g.Inventory, equip: true, wear: true, dropOtherIfCannotMove: true, allowSwapping: true, storeUnequipped: false);
                    GearPoll(3, () => CombatGear.RecordOf(g, InvSlotType.OuterClothes)?.State == GearState.Displaced, moved =>
                    {
                        var r = CombatGear.RecordOf(g, InvSlotType.OuterClothes);
                        GearResult(run, "戰備換裝：潛水衣蓋過護甲 → 2 秒內記成移位", moved >= 0 && moved <= 2, $"{(moved < 0 ? "沒有" : $"{moved:0} 秒")}｜{r?.Displaced ?? CombatGear.Where(run.Armour, g)}");
                        After(5, "tangle gear suit off", () =>
                        {
                            if (run.Suit != null && !run.Suit.Removed) { Entity.Spawner.AddEntityToRemoveQueue(run.Suit); }
                            GearPoll(60, () => CombatGear.RecordOf(g, InvSlotType.OuterClothes) == null, back =>
                            {
                                var a = run.Armour;
                                bool home = a != null && !a.Removed && a.GetRootInventoryOwner() is not Character && a.ParentInventory != null;
                                GearResult(run, "戰備換裝：潛水衣脫掉後護甲送回櫃子", back >= 0 && home, $"{(back < 0 ? "60 秒沒結束" : $"{back:0} 秒")}｜{a?.Name} 在 {CombatGear.Where(a, g)}");
                                GearEnd(run, null, done);
                            });
                        });
                    });
                });
            });
        }

        /// <summary>The restore part is over: test hooks off, the intruder gone, the run forgotten.</summary>
        private static void GearEnd(GearRun run, string skipped, Action done)
        {
            if (skipped != null) { Log($"情境 tangle gear：{skipped}", Color.Orange); }
            GearRemoveIntruder(run);
            CombatGear.TestQuiet = -1f;
            CombatGear.TestContact = -1f;
            if (run.WasOuter != null) { Log($"情境 tangle gear：{run.G.Name} 原本的外衣 {run.WasOuter.Name} 在 {CombatGear.Where(run.WasOuter, run.G)}"); }
            gearRun = null;
            done?.Invoke();
        }

        /// <summary>Asks <paramref name="ok"/> every second for up to <paramref name="limit"/> s; then gets the seconds it took (−1: never).</summary>
        private static void GearPoll(int limit, Func<bool> ok, Action<double> then)
        {
            double start = Timing.TotalTime;
            bool over = false;
            for (int t = 1; t <= limit; t++)
            {
                int at = t;
                After(at, "tangle gear poll", () =>
                {
                    if (over) { return; }
                    bool yes = false;
                    try { yes = ok(); }
                    catch (Exception e) { Log($"情境 tangle gear：檢查出錯 {e.Message}", Color.Red); }
                    if (!yes && at < limit) { return; }
                    over = true;
                    then(yes ? Timing.TotalTime - start : -1);
                });
            }
        }

        /// <summary>An idle, unkillable Team2 human in the room (kept enabled with no player around); the crew learns of it by report.</summary>
        private static Character GearSpawnIntruder(GearRun run, Hull room)
        {
            var info = new CharacterInfo(CharacterPrefab.HumanSpeciesName, name: "測試入侵者");
            var x = Character.Create(info, room.WorldPosition, ToolBox.RandomSeed(8), hasAi: true);
            x.TeamID = CharacterTeamType.Team2;
            x.GodMode = true;
            if (x.AIController != null) { x.AIController.Enabled = false; }
            if (float.IsNaN(run.Disable)) { run.Disable = x.Params.DisableDistance; }
            x.Params.DisableDistance = float.MaxValue;
            x.Enabled = true;
            return x;
        }

        /// <summary>Seconds of slack the setup wants beyond the margin: G arms first and walks while it does.</summary>
        private const float GearSpare = 10f;

        /// <summary>
        /// The intruder's room for a trip from G to the armour at <paramref name="at"/>: of our sub's dry, fire-free rooms
        /// (neither G's nor the armour's) whose way is known, the one whose shorter walk to G or to the armour (the contact
        /// clock's legs, a human's pace) is longest, the route to the armour keeping clear of it; with that contact and the
        /// trip's seconds (walk plus the swap). Room null: none.
        /// </summary>
        private static (Hull Room, float Contact, float Eta) GearFarRoom(Character g, Vector2 at, Hull atHull)
        {
            float eta = HullChart.Seconds(g.WorldPosition, at, g.IsProtectedFromPressure) + ContactClock.SwapSeconds;
            float direct = CombatGear.Walk(g.WorldPosition, g.CurrentHull, at, atHull);
            (Hull Room, float Contact, float Eta) best = (null, 0f, eta);
            foreach (var h in Hull.HullList)
            {
                if (h.Submarine != g.Submarine || h == g.CurrentHull || h == atHull || h.WaterPercentage >= 10f || h.FireSources.Count > 0) { continue; }
                float toG = CombatGear.Walk(h.WorldPosition, h, g.WorldPosition, g.CurrentHull), toA = CombatGear.Walk(h.WorldPosition, h, at, atHull);
                float contact = Math.Min(toG, toA);
                if (!float.IsFinite(contact) || !ContactClock.PathAvoids(toG, toA, direct, ContactClock.RouteSlack)) { continue; }
                if (best.Room == null || contact > best.Contact) { best = (h, contact, eta); }
            }
            return best;
        }

        /// <summary>
        /// The test clock (60 s) when even the farthest room leaves the trip less than its margin plus <see cref="GearSpare"/>
        /// (a small sub); the words for the setup line either way.
        /// </summary>
        private static string GearClock((Hull Room, float Contact, float Eta) far)
        {
            float margin = Fixes.GearMargin.Value;
            if (far.Contact - far.Eta >= margin + GearSpare) { return "（真的接敵鐘）"; }
            CombatGear.TestContact = 60f;
            return $"｜測試鐘：這艘船最遠的房間也只差 {far.Contact - far.Eta:0} 秒，不夠提前 {margin:0} 秒再留 {GearSpare:0} 秒拿槍 → 接敵改用 60 秒";
        }

        /// <summary>
        /// The planner's own view of G and the run's armour now, for a failed trip: G a fighter or why not, and the armour's
        /// walk, contact and refusal (the same calls the planner makes), so the red line says which gate held it.
        /// </summary>
        private static string GearVerdict(GearRun run)
        {
            var g = run.G;
            if (g == null || g.Removed) { return "G 不在了"; }
            string who = CombatGear.Fighter(g, Fixes.GearPriority.Value, Timing.TotalTime, out string why) ? "G 可以換" : $"G 不換：{why}";
            if (run.Armour == null || run.Armour.Removed) { return $"{who}｜護甲沒生成"; }
            float eta = CombatGear.Eta(g, run.Armour), contact = CombatGear.ContactFor(g, run.Armour);
            string no = ContactClock.WhyNot(eta, Fixes.GearMargin.Value, Fixes.GearMaxTrip.Value, contact, CombatGear.Avoids(g, run.Armour));
            return $"{who}｜{run.Armour.Name} 在 {CombatGear.Where(run.Armour, g)}：走 {eta:0} 秒、接敵 {contact:0} 秒{(CombatGear.TestContact >= 0 ? "（測試鐘）" : "")}、{no ?? "時鐘允許"}";
        }

        /// <summary>Takes the run's intruder away (and the species' disable distance back).</summary>
        private static void GearRemoveIntruder(GearRun run)
        {
            if (run.X != null && !run.X.Removed)
            {
                if (!float.IsNaN(run.Disable)) { run.X.Params.DisableDistance = run.Disable; }
                Entity.Spawner.AddEntityToRemoveQueue(run.X);
            }
            run.X = null;
        }

        /// <summary>One outcome: to the scenario's tally if it gave one, else a log line.</summary>
        private static void GearResult(GearRun run, string name, bool pass, string detail)
        {
            if (run.Result != null) { run.Result(name, pass, detail); }
            else { Log($"{(pass ? "通過" : "失敗")}：{name}（{detail}）", pass ? Color.LightGreen : Color.Red); }
        }

        /// <summary>The rooms of the sub by door hops from <paramref name="from"/> (0: itself).</summary>
        private static List<(Hull Room, int Hops)> GearRooms(Hull from)
        {
            var list = new List<(Hull, int)>();
            if (from == null) { return list; }
            var seen = new HashSet<Hull> { from };
            var frontier = new List<Hull> { from };
            for (int hops = 0; hops <= 4 && frontier.Count > 0; hops++)
            {
                var next = new List<Hull>();
                foreach (var h in frontier)
                {
                    list.Add((h, hops));
                    foreach (var other in h.ConnectedGaps.SelectMany(gap => gap.linkedTo.OfType<Hull>()))
                    {
                        if (other.Submarine == from.Submarine && seen.Add(other)) { next.Add(other); }
                    }
                }
                frontier = next;
            }
            return list;
        }

        /// <summary>Open cabinets of our sub in rooms <paramref name="min"/>..<paramref name="max"/> hops away, nearest first.</summary>
        private static IEnumerable<ItemContainer> GearCabinets(List<(Hull Room, int Hops)> rooms, int min, int max)
        {
            var hops = rooms.Where(p => p.Hops >= min && p.Hops <= max).ToDictionary(p => p.Room, p => p.Hops);
            return Item.ItemList.Where(i => !i.Removed && i.CurrentHull != null && hops.ContainsKey(i.CurrentHull) && i.GetComponent<ItemContainer>() is ItemContainer c &&
                    c.Inventory != null && c.DrawInventory && c.AllowAccess && !i.NonInteractable && i.GetComponent<Fabricator>() == null && i.GetComponent<Deconstructor>() == null &&
                    i.GetRootInventoryOwner() is not Character && i.ParentInventory == null)
                .OrderBy(i => hops[i.CurrentHull]).Select(i => i.GetComponent<ItemContainer>());
        }

        /// <summary>The farthest open cabinet of G's sub that takes <paramref name="item"/>.</summary>
        private static ItemContainer GearFarCabinet(Character g, Item item) =>
            Item.ItemList.Where(i => !i.Removed && i.Submarine == g.Submarine && i.GetComponent<ItemContainer>() is ItemContainer c && c.Inventory != null && c.DrawInventory &&
                    !i.NonInteractable && i.ParentInventory == null && c.Inventory.CanBePut(item))
                .OrderByDescending(i => Vector2.DistanceSquared(i.WorldPosition, g.WorldPosition)).Select(i => i.GetComponent<ItemContainer>()).FirstOrDefault();
    }
}
