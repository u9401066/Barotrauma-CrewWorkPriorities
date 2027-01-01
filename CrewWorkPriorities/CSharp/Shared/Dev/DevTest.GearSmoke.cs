// 2.21.3 (R2): the live check's group "戰備換裝" (S-GE 1-6 of SPEC section 8), read-only, on the real sub and content.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The combat loadout on this round's sub and content (2.21.3): its priority against every band near it, the route rule on
    /// the real hull chart, a home for every armour aboard (locked ones listed), the "held" answers of the everyday swaps and
    /// the profile for a recorded slot, the live records' bookkeeping, the fighters with their verdicts and top picks, and
    /// no combat armour left over from a round without its record.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The live check's group 戰備換裝.</summary>
        private static void GearSmoke()
        {
            GearBands();
            GearRoute();
            GearHomes();
            GearHeld();
            GearRecordsCheck();
            GearFighters();
            GearCarry();
            GearOrdered();
            GearAmmunition();
        }

        /// <summary>
        /// Compare actual projectile weapons on the boat to the no-cabinet decision. An empty magazine found on
        /// a shelf or a bot must never satisfy its own feed. Vanilla's read-only projectile lookup is the control.
        /// </summary>
        private static void GearAmmunition()
        {
            var bot = ManagedBots().FirstOrDefault(c => c.Inventory != null && !c.IsDead);
            if (bot == null) { return; }
            int tested = 0, dry = 0, empty = 0;
            var bad = new List<string>();
            var stock = ItemScan.Of(ScanBucket.FixedContainer).Where(c => !c.Removed && c.OwnInventory != null && WorldState.IsCrewSub(c.Submarine))
                .SelectMany(c => c.OwnInventory.AllItems);
            var carried = ManagedBots().Where(c => c.Inventory != null && !c.IsDead).SelectMany(c => c.Inventory.FindAllItems(recursive: true));
            var sample = stock.Concat(carried).Where(i => !i.Removed).ToList();
            var empties = sample.Where(i => i.OwnInventory != null && !i.OwnInventory.AllItems.Any()).ToLookup(i => i.Prefab);
            foreach (var gun in sample)
            {
                if (gun.GetComponent<RangedWeapon>() is not RangedWeapon component || gun.OwnInventory == null ||
                    Weapons.Get(gun) is not { IsWeapon: true, Traits: { Rounds: > 0 }, Ammo: { Length: > 0 } } info) { continue; }
                var owner = gun.GetRootInventoryOwner() as Character;
                if (owner != null && (!Config.IsManagedBot(owner) || owner.Inventory == null || owner.IsDead)) { continue; }
                var who = owner ?? bot;
                tested++;
                if (component.FindProjectile() == null && !who.Inventory.FindAllItems(i => info.Rounds.Contains(i.Prefab), recursive: true).Any())
                {
                    dry++;
                    if (Armory.WeaponValue(gun, who, info, info.Score, 1f, canFetch: false) != null) { bad.Add(gun.Name); }
                }
                if (info.Magazines.Count == 0) { continue; }
                foreach (var magazine in info.Magazines.SelectMany(prefab => empties[prefab]))
                {
                    empty++;
                    if (Weapons.IsUsableAmmoFor(magazine, info)) { bad.Add(magazine.Name); }
                }
            }
            if (dry + empty == 0) { return; }
            Check("戰備換裝（供彈）：缺彈的槍與空彈匣不能算戰力", bad.Count == 0,
                $"核對 {tested} 把槍、{dry} 次無補給、{empty} 次空匣 {string.Join("、", bad.Take(4))}");
        }

        /// <summary>
        /// S-GE 8 (review fix 2): a bot whose current order outranks the gear trip (a fight-intruders order with a target) is
        /// refused by the planner with "命令迎戰中" (its trip would never run); one whose order has nothing to do yet isn't.
        /// </summary>
        private static void GearOrdered()
        {
            float gear = Fixes.GearPriority.Value;
            double now = GameClock.Now;
            foreach (var bot in ManagedBots().Where(b => (b.AIController as HumanAIController)?.ObjectiveManager?.CurrentOrder != null))
            {
                var order = ((HumanAIController)bot.AIController).ObjectiveManager.CurrentOrder;
                CombatGear.Fighter(bot, gear, now, out string verdict);
                bool outranks = CombatRoles.OrderOutranks(bot, gear);
                bool ok = !outranks || verdict == CombatGear.OrderedNow || (verdict != null && !CombatRoles.ArmourCandidate(bot, out _)) || verdict?.StartsWith("交戰中") == true || verdict == "倒下" || verdict == "不在船上";
                Check($"戰備換裝（命令）：{bot.Name} 的命令 {order.DebugTag} {order.Priority:0.#}{(outranks ? " 高於" : " 低於")}換裝 {gear:0.#}", ok, $"規劃：{verdict ?? "會換"}");
            }
        }

        /// <summary>
        /// S-GE 7 (review fix 1): no marked combat armour on a bot without its record (the change back carries over the
        /// round's end), and every worn several-slot armour the planner leaves alone, listed.
        /// </summary>
        private static void GearCarry()
        {
            int orphans = CombatGear.Orphans();
            Check("戰備換裝（跨回合）：身上有戰備記號的護甲都有紀錄", orphans == 0, orphans == 0 ? "沒有遺留" : $"{orphans} 件沒有紀錄（下一秒應接著換回）");
            var suits = new List<string>();
            foreach (var bot in ManagedBots())
            {
                foreach (var slot in CombatGear.GearSlots)
                {
                    var worn = bot.Inventory?.GetItemInLimbSlot(slot);
                    if (worn != null && Outfit.UnratedArmour(worn)) { suits.Add($"{bot.Name} {CombatGear.SlotWords(slot)} {worn.Name}"); }
                }
            }
            Check("戰備換裝（多部位護甲）：身上的多部位護甲不換", true, suits.Count == 0 ? "沒有人穿" : string.Join("、", suits.Distinct().Take(8)));
        }

        /// <summary>S-GE 1: the gear trip's priority sits above the fight loop, the duties, the guns and cover, and below the recall, the life-saver, diving gear, the executor's ceiling and orders.</summary>
        private static void GearBands()
        {
            float gear = Fixes.GearPriority.Value;
            var below = new (string Name, float Value)[]
            {
                ("迎戰迴圈上限", 59f), ("損管分派", Dispatch.DutyPriority), ("砲位", Gunnery.Settings.CombatPriority), ("掩護", Minds.CoverBand),
            };
            var above = new (string Name, float Value)[]
            {
                ("救命", Teamwork.LifeSaverPriority), ("潛水裝", Executor.Trips.DivePriority),
                ("執行上限", Executor.Ceiling), ("命令", AIObjectiveManager.LowestOrderPriority),
            };
            foreach (var (name, value) in below) { Check($"戰備換裝（優先度）：{gear:0.##} 高於{name} {value:0.##}", gear > value); }
            foreach (var (name, value) in above) { Check($"戰備換裝（優先度）：{gear:0.##} 低於{name} {value:0.##}", gear < value); }
            Check($"戰備換裝（優先度）：換回用歸還的優先度 {Armory.Settings.ReturnPriority:0.#}，低於換裝 {gear:0.##}", Armory.Settings.ReturnPriority < gear);
        }

        /// <summary>
        /// S-GE 2 (review: chosen by the sub's gaps, not by the walk sums the rule itself adds): for rooms m through which two
        /// of its neighbours only meet (every way between them crosses m, one gap to each), an intruder standing between those
        /// two gaps must be "on the route" by the real chart's walks (PathAvoids false). Fails when the chart's walks disagree
        /// with the sub's doors (a room missing, an unknown or infinite walk), which would let a bot walk past an intruder.
        /// </summary>
        private static void GearRoute()
        {
            var main = Submarine.MainSub;
            var rooms = Hull.HullList.Where(h => h.Submarine == main && !h.Removed).ToList();
            if (rooms.Count < 4) { return; }
            int tried = 0;
            var bad = new List<string>();
            foreach (var m in rooms)
            {
                // m's single gaps to each neighbour (a neighbour reached by two gaps is left out: the best pair isn't known here).
                var single = m.ConnectedGaps.Where(g => g.linkedTo.Count == 2).Select(g => (Gap: g, Other: g.linkedTo.OfType<Hull>().FirstOrDefault(h => h != m)))
                    .Where(p => p.Other != null && p.Other.Submarine == main).GroupBy(p => p.Other).Where(gr => gr.Count() == 1).Select(gr => gr.First()).ToList();
                for (int i = 0; i < single.Count && tried < 12; i++)
                {
                    for (int j = i + 1; j < single.Count && tried < 12; j++)
                    {
                        Hull b = single[i].Other, a = single[j].Other;
                        if (GearReaches(b, a, m)) { continue; }
                        float dba = CombatGear.Walk(b.WorldPosition, b, a.WorldPosition, a);
                        if (float.IsPositiveInfinity(dba)) { continue; }
                        tried++;
                        // The way may enter m by another gap than b's own: an intruder between any two of m's gaps that the
                        // rule finds on the way is enough; none at all is the failure.
                        var gaps = m.ConnectedGaps.Where(g => g.linkedTo.Count == 2).Select(g => g.WorldPosition).ToList();
                        bool onWay = false;
                        float best = float.PositiveInfinity;
                        for (int x = 0; x < gaps.Count && !onWay; x++)
                        {
                            for (int y = x + 1; y < gaps.Count && !onWay; y++)
                            {
                                var mid = (gaps[x] + gaps[y]) / 2f;
                                float dbi = CombatGear.Walk(b.WorldPosition, b, mid, m), dia = CombatGear.Walk(mid, m, a.WorldPosition, a);
                                onWay = !ContactClock.PathAvoids(dbi, dia, dba, ContactClock.RouteSlack);
                                best = Math.Min(best, dbi + dia);
                            }
                        }
                        if (!onWay) { bad.Add($"{Storage.HullName(b)}→{Storage.HullName(a)} 必經 {Storage.HullName(m)}：繞過去最少 {best:0.#} 秒 vs 直走 {dba:0.#} 秒"); }
                    }
                }
            }
            if (tried == 0) { return; }
            Check("戰備換裝（路線）：必經房間裡的敵人算在路上（不去拿）", bad.Count == 0, $"看了 {tried} 組；{(bad.Count == 0 ? "都算在路上" : string.Join("；", bad.Take(4)))}");
        }

        /// <summary>Room <paramref name="to"/> can be reached from <paramref name="from"/> by the sub's gaps without entering <paramref name="avoid"/>.</summary>
        private static bool GearReaches(Hull from, Hull to, Hull avoid)
        {
            var seen = new HashSet<Hull> { from, avoid };
            var frontier = new Queue<Hull>();
            frontier.Enqueue(from);
            while (frontier.Count > 0)
            {
                var h = frontier.Dequeue();
                if (h == to) { return true; }
                foreach (var other in h.ConnectedGaps.SelectMany(g => g.linkedTo.OfType<Hull>()))
                {
                    if (other.Submarine == from.Submarine && seen.Add(other)) { frontier.Enqueue(other); }
                }
            }
            return false;
        }

        /// <summary>
        /// S-GE 3: every armour aboard has a home (Storage.HomeFor, else the cabinet it is in), locked ones listed. 2.22.7 F1
        /// (FIXPLAN-1218 S7-12): only what protects (CombatProtection &gt; 0: a uniform or a bandit outfit fills a combat slot but
        /// is no armour), each homeless one with HomeFor's cause (Storage.LastCause); cabinets that are simply full are a note,
        /// not a failure (the storage line says what to free).
        /// </summary>
        private static void GearHomes()
        {
            var bot = ManagedBots().FirstOrDefault();
            if (bot == null) { return; }
            var homeless = new List<string>();
            var full = new List<string>();
            var locked = new List<string>();
            int n = 0;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || Outfit.CombatSlot(item) == InvSlotType.None || item.GetRootInventoryOwner() is Character || DivingGear.IsDivingGear(item)) { continue; }
                if (Outfit.CombatProtection(item, ThreatMix.Everyday) <= 0f) { continue; }
                var sub = item.Submarine ?? item.RootContainer?.Submarine;
                if (sub == null || !HomeScope.IsHome(sub)) { continue; }
                n++;
                if (Armory.IsLocked(item, bot)) { locked.Add(item.Name); }
                var home = Storage.HomeFor(item, bot) ?? (item.ParentInventory as ItemInventory)?.Container;
                if (home != null) { continue; }
                var cause = Storage.LastCause(item);
                (cause == NoPlaceCause.Full ? full : homeless).Add($"{item.Name}（{Storage.HomeReason(item)}）");
            }
            if (n == 0) { return; }
            Check("戰備換裝（歸處）：船上每件護甲都有櫃子可放回", homeless.Count == 0,
                $"{n} 件；沒有歸處：{(homeless.Count == 0 ? "沒有" : string.Join("、", homeless.Take(8)))}；鎖住的：{(locked.Count == 0 ? "沒有" : string.Join("、", locked.Take(8)))}" +
                (full.Count > 0 ? $"；備註：櫃子全滿，先放不回 {full.Count} 件（{string.Join("、", full.Take(4))}；收納那行說要空出幾格）" : ""));
        }

        /// <summary>S-GE 4: a recorded slot is "held" for the everyday swaps and the profile; a slot without a record isn't.</summary>
        private static void GearHeld()
        {
            foreach (var bot in ManagedBots())
            {
                var profile = Config.GetProfile(bot);
                foreach (var slot in CombatGear.GearSlots)
                {
                    var worn = bot.Inventory?.GetItemInLimbSlot(slot);
                    var r = CombatGear.RecordOf(bot, slot);
                    var entry = profile?.Wear.FirstOrDefault(e => e.Slot == slot);
                    if (r == null)
                    {
                        // Review: the item test (HoldsItem, what Swappable/CanTakeOff ask) must agree with the slot test: an
                        // unrecorded slot's garment is no record's armour (else the everyday swaps would never change it).
                        if (worn != null && CombatGear.HoldsItem(bot, worn)) { Check($"戰備換裝（沒紀錄的格子）：{bot.Name} {CombatGear.SlotWords(slot)} 不算戰備的", false, worn.Name); }
                        continue;
                    }
                    bool held = CombatGear.Holds(bot, slot) && Outfit.LeavesAlone(bot, slot);
                    if (worn != null && worn == r.Armour)
                    {
                        held &= !Outfit.Swappable(worn, bot);
                        if (entry != null) { held &= Loadout.WearDone(bot, entry, worn) && Outfit.Covers(entry, worn, bot); }
                    }
                    Check($"戰備換裝（有紀錄的格子）：{bot.Name} {CombatGear.SlotWords(slot)} 平時換裝和設定檔都不動", held,
                        $"{r.Armour?.Name}（{CombatGear.StateWords(r.State)}）{(entry == null ? "；設定檔沒有這格的 <Wear>" : "")}");
                }
            }
        }

        /// <summary>S-GE 5: each live record has a bot, its armour in the slot or a DISPLACED reason, a known place for the everyday garment, and no armour in two records.</summary>
        private static void GearRecordsCheck()
        {
            var armours = new HashSet<Item>();
            foreach (var r in CombatGear.Records.ToList())
            {
                string who = $"{r.Bot?.Name} {CombatGear.SlotWords(r.Slot)}";
                bool worn = r.State is GearState.Worn or GearState.RestoreDue;
                bool inSlot = r.Bot?.Inventory?.GetItemInLimbSlot(r.Slot) == r.Armour;
                bool place = !worn || r.Everyday == null || r.EverydayAt != null || r.Everyday.GetRootInventoryOwner() == r.Bot || r.Everyday.Removed;
                bool ok = r.Bot != null && r.Armour != null && armours.Add(r.Armour) && (!worn || inSlot) && (r.State != GearState.Displaced || r.Displaced != null) && place;
                Check($"戰備換裝（紀錄）：{who} 的紀錄完整", ok,
                    $"{r.Armour?.Name}、{CombatGear.StateWords(r.State)}、{(inSlot ? "在格子裡" : r.Displaced ?? CombatGear.Where(r.Armour, r.Bot))}、平時的衣服 {(r.Everyday == null ? "原本沒穿" : CombatGear.Where(r.Everyday, r.Bot))}");
            }
        }

        /// <summary>S-GE 6: who may armour (= S-CC 3's list) and, for each, the top pick per slot with its gain and walk; never a medic or fixer (IB8).</summary>
        private static void GearFighters()
        {
            double now = GameClock.Now;
            foreach (var bot in ManagedBots())
            {
                bool yes = CombatGear.ArmourCandidate(bot, out string why);
                bool fixer = bot.Info?.Job?.PrimarySkill?.Identifier.Value is "mechanical" or "electrical";
                // Review fix 2: an acting medic that is security still armours (the medic down, the guard stood in).
                if (bot.IsMedic || fixer || (bot == WorldState.ActingMedic && !CombatRoles.IsSecurityJob(bot)))
                {
                    Check($"戰備換裝（誰換）：{bot.Name} 醫官／技師不換", !yes, why);
                    continue;
                }
                if (!yes || !Listing) { continue; }
                var picks = new List<string>();
                // Review fix 1: the planner's own verdict now (an order to fight is no refusal) and the weapon-first one.
                CombatGear.Fighter(bot, Fixes.GearPriority.Value, now, out string verdict);
                CombatGear.WeaponFirst(bot, now, out string arming);
                picks.Add($"規劃：{verdict ?? "會換"}；先拿槍：{arming ?? "不用等"}");
                foreach (var slot in CombatGear.GearSlots)
                {
                    var worn = bot.Inventory?.GetItemInLimbSlot(slot);
                    float current = CombatGear.Score(bot, worn);
                    var best = Item.ItemList.Where(i => !i.Removed && Outfit.CombatSlot(i) == slot && Outfit.CombatCandidate(bot, i, CombatGear.Mix, now, out _))
                        .Select(i => (Item: i, Gain: CombatGear.Score(bot, i) - current)).OrderByDescending(p => p.Gain).FirstOrDefault();
                    picks.Add(best.Item == null ? $"{CombatGear.SlotWords(slot)} 沒有" : $"{CombatGear.SlotWords(slot)} {best.Item.Name} +{best.Gain:0}（走 {CombatGear.Eta(bot, best.Item):0} 秒）");
                }
                Check($"戰備換裝（誰換）：{bot.Name} 會換（{why}）", true, string.Join("；", picks));
            }
        }
    }
}
