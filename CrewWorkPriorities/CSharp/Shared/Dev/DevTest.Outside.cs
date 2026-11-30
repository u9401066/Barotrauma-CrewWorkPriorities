using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Test scenarios for going outside (see <see cref="DevTest"/>): cutters and plants, suits, guards, repair tools, the
    /// way out of a spot. "off" is the control, run it in the same round.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>False: not one of these.</summary>
        private static bool Outside(string name, string[] parts)
        {
            switch (name)
            {
                case "gather": Gather(parts); return true;
                case "suits": Suits(parts.Contains("off")); return true;
                case "guards": Guards(parts.Contains("off"), parts.Contains("dark"), parts.Contains("far"), parts.Contains("lit"), parts.Contains("mortal")); return true;
                case "toolkit": ToolkitTest(); return true;
                case "light": LightTest(parts.Contains("head")); return true;
                case "spot": Spot(parts); return true;
                case "home": Home(parts.Contains("up"), parts.Contains("off"), parts.Contains("trace"), parts.Contains("plain"), parts.Contains("notrail"), parts.Contains("out"), parts.Contains("nosensor")); return true;
                default: return false;
            }
        }

        private static Order EscortOrder(Identifier id, string option, Character giver) =>
            OrderPrefab.Prefabs.TryGet(id, out OrderPrefab prefab)
                ? new Order(prefab, null, null, null).WithOption(option.ToIdentifier()).WithOrderGiver(giver).WithManualPriority(CharacterInfo.HighestManualOrderPriority)
                : null;

        private static WayPoint OpenWater(float distance)
        {
            var sub = Submarine.MainSub;
            float edge = Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f;
            return WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.Distance(w.WorldPosition, sub.WorldPosition) > edge + distance)
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, sub.WorldPosition)).FirstOrDefault();
        }

        private static string Place(Item i) =>
            i.Removed ? "不見了" : Escort.IsAttachedMineral(i) ? "還黏著" : i.GetRootInventoryOwner() is Character c ? $"在 {c.Name} 身上" :
            i.Container != null ? $"在 {i.Container.Name}" : i.CurrentHull != null ? $"{Storage.HullName(i.CurrentHull)} 地上" : "漂在船外";

        /// <summary>
        /// gather [ion] [lend]: 3 minerals, 3 plants and 1 fake (never comes off) near an exit, then the mining order.
        /// "ion": every cutter aboard goes, an ion cutter without a battery and three batteries take their place.
        /// "lend": every cutter aboard goes, the only plasma cutter is in another bot's inventory.
        /// </summary>
        private static void Gather(string[] parts)
        {
            bool ion = parts.Contains("ion"), lend = parts.Contains("lend");
            var sub = Submarine.MainSub;
            var spawner = Entity.Spawner;
            var bots = ManagedBots().ToList();
            var miner = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier()) ?? bots.FirstOrDefault();
            var other = bots.FirstOrDefault(c => c != miner);
            if (miner == null || other == null || !Prefab("titanite", out var ore) || !Prefab("fiberplant", out var plant)) { Log("要兩個 bot", Color.Orange); return; }
            var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h)).OrderBy(h => h.WorldPosition.Y).FirstOrDefault();
            var spot = exit == null ? null : WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.Distance(w.WorldPosition, sub.WorldPosition) > Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 150f && Vector2.Distance(w.WorldPosition, exit.WorldPosition) > 600f)
                .OrderBy(w => Math.Abs(Vector2.Distance(w.WorldPosition, exit.WorldPosition) - 1000f)).FirstOrDefault();
            if (spot == null) { Log("找不到船外的位置", Color.Orange); return; }
            if (ion || lend)
            {
                int gone = 0;
                foreach (var c in Item.ItemList.Where(i => !i.Removed && i.HasTag(Cutters.Tag) && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine)).ToList())
                {
                    spawner.AddEntityToRemoveQueue(c);
                    gone++;
                }
                var cabinet = OpenCabinet();
                string id = ion ? "ekutility_ioncutter" : "plasmacutter";
                if (!Prefab(id, out var cutter) || cabinet == null) { Log($"沒有 {id} 或櫃子", Color.Orange); return; }
                // No starting kit in the tool: it has to get its own fuel.
                spawner.AddItemToSpawnQueue(cutter, lend ? other.Inventory : cabinet.OwnInventory, onSpawned: it =>
                {
                    if (ion) { foreach (var b in it.OwnInventory.AllItems.ToList()) { spawner.AddEntityToRemoveQueue(b); } }
                    Log($"情境 gather：拿掉 {gone} 支切割器，只剩 {it.Name}（{Place(it)}，{(Cutters.Ready(it) ? "能用" : Cutters.NotReady(it))}，要 {Cutters.FuelName(it)}，採 12 秒要帶備用 {Cutters.Spares(it, 12f)} 個）");
                });
                if (ion && Prefab("batterycell", out var cell)) { for (int i = 0; i < 4; i++) { spawner.AddItemToSpawnQueue(cell, cabinet.OwnInventory); } }
            }
            var things = new List<Item>();
            void Put(ItemPrefab prefab, Vector2 offset) => spawner.AddItemToSpawnQueue(prefab, spot.WorldPosition + offset, onSpawned: it =>
            {
                it.GetComponent<Holdable>()?.AttachToWall();
                things.Add(it);
            });
            for (int i = 0; i < 3; i++)
            {
                Put(ore, new Vector2((i - 1) * 150f, 0f));
                Put(plant, new Vector2((i - 1) * 150f, 170f));
            }
            if (Prefab("lithomorphspawnergalena", out var fake)) { Put(fake, new Vector2(0f, -170f)); }
            After(4, "gather order", () =>
            {
                Log($"情境 gather：{string.Join("、", things.Select(t => $"{t.Name}（{Gathering.WayOf(t)}）"))} → 叫 {miner.Name} 採礦");
                miner.SetOrder(EscortOrder(Mining.OrderId, "sub", miner), isNewOrder: true, speak: false);
            });
            bool done = false;
            for (int t = 15; t <= 300; t += 15)
            {
                int sec = t;
                After(t, "gather watch", () =>
                {
                    if (done) { return; }
                    var haul = Haul.Of(miner);
                    var manager = ((HumanAIController)miner.AIController).ObjectiveManager;
                    Log($"情境 gather +{sec}s：{miner.Name} {(miner.CurrentHull != null ? $"在 {Storage.HullName(miner.CurrentHull)}" : "在船外")}｜{haul?.Status ?? "指令已結束"}｜{string.Join("、", things.GroupBy(i => $"{i.Name} {Place(i)}").Select(g => $"{g.Key} ×{g.Count()}"))}" +
                        $"｜{string.Join(" > ", manager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>())}");
                    if (haul != null && sec < 300) { return; }
                    done = true;
                    After(25, "gather doors", () => Log($"情境 gather 結果：{string.Join("、", things.GroupBy(i => $"{i.Name} {Place(i)}").Select(g => $"{g.Key} ×{g.Count()}"))}｜{Lending.Summary()}｜{Doorways.Summary()}"));
                });
            }
        }

        /// <summary>
        /// suits [off]: a plain suit with a full tank near the bot, an empty one nearer still, and a combat suit (vanilla
        /// counts it double) at the other end of the sub. Which one does vanilla's find-diving-gear fetch, and how far is the walk?
        /// </summary>
        private static void Suits(bool off)
        {
            var spawner = Entity.Spawner;
            var bot = ManagedBots().FirstOrDefault(c => !HumanAIController.HasDivingSuit(c, requireSuitablePressureProtection: false));
            if (bot == null || !Prefab("divingsuit", out var plain) || !Prefab("combatdivingsuit", out var combat) || !Prefab("oxygentank", out var tank)) { Log("要一個沒穿潛水衣的 bot", Color.Orange); return; }
            // Only these three count: the ones aboard are locked away for the test.
            var others = Item.ItemList.Where(i => !i.Removed && i.HasTag(Tags.HeavyDivingGear) && i.GetRootInventoryOwner() is not Character && WorldState.IsCrewSub((i.RootContainer ?? i).Submarine)).ToList();
            foreach (var i in others) { i.NonInteractable = true; }
            var rooms = Hull.HullList.Where(h => h.Submarine == bot.Submarine && !Escort.IsExit(h) && h.WaterPercentage < 5f && h.RectWidth > 200).ToList();
            var far = rooms.OrderByDescending(h => Math.Abs(h.WorldPosition.X - bot.WorldPosition.X)).First();
            Vector2 Floor(Hull h, float x) => new Vector2(MathHelper.Clamp(x, h.WorldRect.X + 60f, h.WorldRect.Right - 60f), h.WorldRect.Y - h.WorldRect.Height + 60f);
            var here = bot.CurrentHull;
            var spawned = new List<Item>();
            void Put(ItemPrefab prefab, Hull room, float x, bool full, string label) => spawner.AddItemToSpawnQueue(prefab, Floor(room, x) - room.Submarine.Position, room.Submarine, onSpawned: suit =>
            {
                foreach (var t in suit.OwnInventory.AllItems.ToList()) { spawner.AddEntityToRemoveQueue(t); }
                if (full) { spawner.AddItemToSpawnQueue(tank, suit.OwnInventory); }
                suit.DescriptionTag = label;
                spawned.Add(suit);
            });
            Put(plain, here, bot.WorldPosition.X + 80f, false, "腳邊的空瓶");
            Put(plain, here, bot.WorldPosition.X + 350f, true, "附近的滿瓶");
            Put(combat, far, far.WorldPosition.X, true, "另一頭的戰鬥潛水服");
            SuitChoice.Settings.Enabled = !off;
            double started = 0;
            float walked = 0f;
            Vector2 last = Vector2.Zero;
            AIObjectiveFindDivingGear find = null;
            void End(string result)
            {
                SuitChoice.Settings.Enabled = true;
                foreach (var i in others) { if (!i.Removed) { i.NonInteractable = false; } }
                Log($"情境 suits 結果{(off ? "（對照：原版）" : "（CWP）")}：{result}");
                var worn = DivingGear.WornDivingGear(bot, out _);
                foreach (var s in spawned) { if (!s.Removed) { spawner.AddEntityToRemoveQueue(s); } }
                if (find != null) { find.Abandon = true; }
            }
            After(3, "suits start", () =>
            {
                string List() => string.Join("、", spawned.Select(s => $"{s.DescriptionTag}（{s.Name}，{Vector2.Distance(s.WorldPosition, bot.WorldPosition) / 100f:0.0} 公尺，氧氣 {SuitChoice.Air(s):0}%，深度{(AIObjectiveFindDivingGear.IsSuitablePressureProtection(s, Tags.HeavyDivingGear, bot) ? "夠" : "不夠")}，原版優先 {s.Prefab.BotPriority:0.#}）"));
                Log($"情境 suits{(off ? "（對照：原版）" : "（CWP）")}：{bot.Name} 在 {Storage.HullName(bot.CurrentHull)}｜{List()}");
                var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
                find = new AIObjectiveFindDivingGear(bot, needsDivingSuit: true, manager);
                Managed.Add(manager, find, new ManagedInfo(GearKind.Carry, "測試潛水衣", 69f, Cond.None));
                started = Timing.TotalTime;
                last = bot.WorldPosition;
            });
            bool over = false;
            for (int k = 0; k < 400; k++)
            {
                After(3.2 + k * 0.2, "suits watch", () =>
                {
                    if (over || find == null) { return; }
                    walked += Vector2.Distance(bot.WorldPosition, last);
                    last = bot.WorldPosition;
                    var worn = DivingGear.WornDivingGear(bot, out float air);
                    if (worn != null && air > 5f)
                    {
                        over = true;
                        End($"穿上 {worn.DescriptionTag}（{worn.Name}，氧氣 {air:0}%），花了 {Timing.TotalTime - started:0} 秒，走了 {walked / 100f:0} 公尺");
                    }
                    else if (Timing.TotalTime - started > 75)
                    {
                        over = true;
                        End($"75 秒還沒穿好（{(worn == null ? "沒穿" : $"穿了 {worn.DescriptionTag}，氧氣 {air:0}%")}），走了 {walked / 100f:0} 公尺");
                    }
                });
            }
        }

        /// <summary>
        /// guards [off] [dark]: a charge (its own AI off) in open water, two guards with the same gun and a charged
        /// scooter, hostiles 9 m off ("far": 14 m, attacking in name only: beyond vanilla's 10 m) one after another. Counts hand swaps, how long the guards float into each other, shots
        /// and crewmates hit. "dark": the hostile doesn't attack and nobody has a light.
        /// </summary>
        private static void Guards(bool off, bool dark, bool far, bool lit, bool mortal)
        {
            var spawner = Entity.Spawner;
            var bots = ManagedBots().ToList();
            var spot = OpenWater(900f);
            if (bots.Count < 3 || spot == null || !Prefab("smg", out var gun) || !Prefab("underwaterscooter", out var scooter) || !Prefab("batterycell", out var cell) ||
                !Prefab("smgmagazine", out var mag)) { Log("要三個 bot、船外路點、衝鋒槍和助推器", Color.Orange); return; }
            var charge = bots[0];
            var guards = bots.Skip(1).Take(2).ToList();
            Vector2 hold = spot.WorldPosition;
            Escort.Settings.Formation = !off;
            Lights.Settings.HoldDark = !off;
            Scooters.Gate = !off;
            float risk = CloseCombat.Settings.FriendlyRisk;
            if (charge.AIController != null) { charge.AIController.Enabled = false; }
            var all = guards.Append(charge).ToList();
            foreach (var c in all) { c.GodMode = true; c.TeleportTo(hold + new Vector2((all.IndexOf(c) - 1) * 60f, 0f)); }
            foreach (var g in guards)
            {
                foreach (var old in g.Inventory.FindAllItems(i => Weapons.IsWeapon(i) || Lights.IsFlashlight(i), recursive: true).ToList()) { spawner.AddEntityToRemoveQueue(old); }
                spawner.AddItemToSpawnQueue(gun, g.Inventory, onSpawned: it => spawner.AddItemToSpawnQueue(mag, it.OwnInventory));
                for (int i = 0; i < 3; i++) { spawner.AddItemToSpawnQueue(mag, g.Inventory); }
                spawner.AddItemToSpawnQueue(scooter, g.Inventory, onSpawned: it => { if (it.OwnInventory.IsEmpty()) { spawner.AddItemToSpawnQueue(cell, it.OwnInventory); } });
            }
            if (far) { Escort.Settings.GuardRange = 2000f; }
            if (far || lit) { Lights.Settings.HoldDark = false; }
            CloseCombat.Trace = new Dictionary<string, int>();
            for (int s = 4; s <= 12; s++)
            {
                int sec = s;
                After(s, "guards sight", () => Log($"　　+{sec}s 視線：" + string.Join("｜", guards.Select(g =>
                    $"{g.Name} 離 {Vector2.Distance(g.WorldPosition, charge.WorldPosition) / 100f:0.0} 公尺，{(Trail.InSight(g, charge) ? "看得到" : "看不到")}，艙室 {g.CurrentHull?.ID.ToString() ?? "無"}/{charge.CurrentHull?.ID.ToString() ?? "無"}，潛艇 {g.Submarine?.Info?.Name ?? "無"}/{charge.Submarine?.Info?.Name ?? "無"}"))));
            }
            After(3, "guards order", () =>
            {
                foreach (var g in guards) { g.SetOrder(EscortOrder(Escort.OrderId, "guard", charge), isNewOrder: true, speak: false); }
                Log($"情境 guards{(off ? "（對照：關閉新規則）" : "")}{(dark ? "（黑暗中、敵人不攻擊）" : "")}：{string.Join("、", guards.Select(g => g.Name))} 護衛 {charge.Name}");
            });
            var enemies = new List<Character>();
            for (int n = 0; n < (dark ? 1 : 3); n++)
            {
                int wave = n;
                After(10 + n * 18, "guards enemy", () =>
                {
                    float off_ = far ? 1400f : 900f;
                    Vector2 from = hold + new Vector2(wave % 2 == 0 ? off_ : -off_, 250f);
                    spawner.AddCharacterToSpawnQueue("crawler".ToIdentifier(), from, c =>
                    {
                        // Alone on the server monsters are switched off, and one that can't move is a steady target.
                        c.Params.DisableDistance = float.MaxValue;
                        c.Enabled = true;
                        if (c.AIController != null) { c.AIController.Enabled = false; }
                        // The sub's gunners would shoot it first: it can't die, and makes way for the next one.
                        c.GodMode = !mortal;
                        After(17, "guards enemy gone", () => { if (!c.Removed) { spawner.AddEntityToRemoveQueue(c); } });
                        enemies.Add(c);
                        Log($"情境 guards：敵人 {enemies.Count} 在 {Vector2.Distance(c.WorldPosition, hold) / 100f:0} 公尺外");
                    });
                });
            }
            int swaps = 0, samples = 0, overlapped = 0, ahead = 0, shots = 0;
            var hands = new Dictionary<Character, Item>();
            var rounds = new Dictionary<Character, int>();
            float nearest = float.MaxValue;
            var health = all.ToDictionary(c => c, c => c.Vitality);
            int seconds = dark ? 30 : 65;
            for (int k = 0; k < seconds * 10; k++)
            {
                int tick = k;
                After(10 + k * 0.1, "guards sample", () =>
                {
                    if (Vector2.DistanceSquared(charge.WorldPosition, hold) > 50f * 50f) { charge.TeleportTo(hold); }
                    foreach (var e in enemies.Where(e => !e.Removed && !e.IsDead)) { e.Enabled = true; }
                    samples++;
                    foreach (var g in guards)
                    {
                        var held = g.HeldItems.FirstOrDefault();
                        if (hands.TryGetValue(g, out var before) && before != held && held != null) { swaps++; }
                        if (held != null || !hands.ContainsKey(g)) { hands[g] = held; }
                        // A magazine loses 4.8 % for every round.
                        int left = (int)g.Inventory.FindAllItems(i => i.Prefab == mag, recursive: true).Sum(i => i.ConditionPercentage);
                        if (rounds.TryGetValue(g, out int had) && left < had) { shots += had - left; }
                        rounds[g] = left;
                    }
                    float gap = Vector2.Distance(guards[0].WorldPosition, guards[1].WorldPosition);
                    nearest = Math.Min(nearest, gap);
                    if (gap < 100f || guards.Any(g => Vector2.DistanceSquared(g.WorldPosition, charge.WorldPosition) < 100f * 100f)) { overlapped++; }
                    var target = enemies.FirstOrDefault(e => !e.Removed && !e.IsDead);
                    if (target != null && Between(charge, guards[0], target) | Between(charge, guards[1], target) | Between(guards[0], guards[1], target) | Between(guards[1], guards[0], target)) { ahead++; }
                    if (tick % 100 == 99)
                    {
                        Log($"情境 guards +{(tick + 1) / 10}s：{string.Join("｜", guards.Select(g => $"{g.Name} 手上 {g.HeldItems.FirstOrDefault()?.Name ?? "空的"}，離 {Vector2.Distance(g.WorldPosition, charge.WorldPosition) / 100f:0.0} 公尺"))}｜敵人 {enemies.Count(e => !e.IsDead && !e.Removed)}/{enemies.Count}");
                        foreach (var g in guards)
                        {
                            var m = ((HumanAIController)g.AIController).ObjectiveManager;
                            Log($"　　{g.Name}：{Escort.Of(g)?.Status ?? "沒有陪同"}｜{string.Join(" > ", m.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>())}｜" +
                                $"{Trail.DebugState(g)}｜潛水衣 {(HumanAIController.HasDivingSuit(g) ? "有" : "沒有")}｜{PathInfo(g)}");
                        }
                    }
                    if (tick != seconds * 10 - 1) { return; }
                    Escort.Settings.Formation = Lights.Settings.HoldDark = Scooters.Gate = true;
                    if (far) { Escort.Settings.GuardRange = 1200f; }
                    Log($"情境 guards 結果{(off ? "（對照）" : "（新規則）")}：換手 {swaps} 次、疊在一起（1 公尺內）{overlapped / 10f:0.0}/{samples / 10f:0} 秒、兩個護衛最近 {nearest / 100f:0.0} 公尺、有人擋在別人射線上 {ahead / 10f:0.0} 秒、" +
                        $"開了約 {shots / 4.8f:0} 槍（{string.Join("、", CloseCombat.Trace.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))}）、敵人剩 {enemies.Count(e => !e.IsDead && !e.Removed)}/{enemies.Count}｜{Scooters.Summary()}");
                    CloseCombat.Trace = null;
                    foreach (var e in enemies) { if (!e.Removed) { spawner.AddEntityToRemoveQueue(e); } }
                    foreach (var g in guards)
                    {
                        g.SetOrder(new Order(OrderPrefab.Dismissal, null), isNewOrder: true, speak: false);
                        g.TeleportTo(Submarine.MainSub.WorldPosition);
                        g.GodMode = false;
                    }
                    charge.TeleportTo(Submarine.MainSub.WorldPosition);
                    charge.GodMode = false;
                    if (charge.AIController != null) { charge.AIController.Enabled = true; }
                });
            }
        }

        /// <summary>The second one is in the first one's line to the target (0.6 m either side).</summary>
        private static bool Between(Character shooter, Character other, Character target)
        {
            Vector2 d = target.WorldPosition - shooter.WorldPosition;
            float length = d.Length();
            if (length < 1f) { return false; }
            d /= length;
            Vector2 o = other.WorldPosition - shooter.WorldPosition;
            float along = Vector2.Dot(o, d);
            return along > 0f && along < length && (o - d * along).Length() < 60f;
        }

        /// <summary>
        /// light [head]: a flashlight with a battery in a cabinet, a guard with a submachine gun (it has a place for one)
        /// or, "head", a harpoon gun (it doesn't): on the gun, or on the head?
        /// </summary>
        private static void LightTest(bool head)
        {
            var spawner = Entity.Spawner;
            var bots = ManagedBots().ToList();
            var cabinet = OpenCabinet();
            var guard = bots.FirstOrDefault(b => b.Inventory.GetItemInLimbSlot(InvSlotType.Head) == null);
            var charge = bots.FirstOrDefault(b => b != guard);
            if (guard == null || charge == null || cabinet == null || !Prefab(head ? "harpoongun" : "smg", out var gun) || !Prefab(head ? "spear" : "smgmagazine", out var ammo) ||
                !Prefab("flashlight", out var lamp) || !Prefab("batterycell", out var cell)) { Log("要兩個 bot（護衛頭上沒東西）、櫃子和道具", Color.Orange); return; }
            foreach (var old in guard.Inventory.FindAllItems(i => Weapons.IsWeapon(i) || Lights.IsFlashlight(i), recursive: true).ToList()) { spawner.AddEntityToRemoveQueue(old); }
            foreach (var old in Item.ItemList.Where(i => Lights.IsFlashlight(i) && WorldState.IsCrewSub(i.Submarine)).ToList()) { spawner.AddEntityToRemoveQueue(old); }
            After(1, "light items", () =>
            {
                spawner.AddItemToSpawnQueue(gun, guard.Inventory, onSpawned: it =>
                {
                    spawner.AddItemToSpawnQueue(ammo, it.OwnInventory);
                    Log($"情境 light：{guard.Name} 拿 {it.Name}（{(Lights.Mount(it, out int slot, out _) == null ? "不能裝手電筒" : $"手電筒插槽是第 {slot} 格")}）");
                });
                for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(ammo, guard.Inventory); }
                spawner.AddItemToSpawnQueue(lamp, cabinet.OwnInventory, onSpawned: it =>
                {
                    if (it.OwnInventory.IsEmpty()) { spawner.AddItemToSpawnQueue(cell, it.OwnInventory); }
                    Log($"情境 light：{cabinet.Name} @ {Storage.HullName(cabinet.CurrentHull)} 放一支 {it.Name}");
                });
            });
            After(4, "light order", () => guard.SetOrder(EscortOrder(Escort.OrderId, "guard", charge), isNewOrder: true, speak: false));
            for (int t = 15; t <= 75; t += 15)
            {
                int sec = t;
                After(t, "light watch", () =>
                {
                    var lamps = Item.ItemList.Where(i => Lights.IsFlashlight(i) && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine)).ToList();
                    Log($"情境 light +{sec}s：{string.Join("、", lamps.Select(l => $"{l.Name}（{(Lights.Works(l) ? "有電" : "沒電")}）{(l.Container != null ? $"在 {l.Container.Name} 裡" : guard.HasEquippedItem(l) ? (guard.Inventory.GetItemInLimbSlot(InvSlotType.Head) == l ? "戴在頭上" : "拿在手上") : Place(l))}").DefaultIfEmpty("沒有手電筒"))}" +
                        $"｜{(Lights.Has(guard) ? "護衛有燈" : "護衛沒有燈")}｜{Escort.Of(guard)?.Status ?? "沒有陪同"}");
                    if (sec == 75 && Escort.Of(guard) != null) { guard.SetOrder(EscortOrder(Escort.OrderId, "guard", charge).GetDismissal(), isNewOrder: true, speak: false); }
                });
            }
        }

        /// <summary>toolkit: an assistant with a wrench and a screwdriver, a repair pack and a heavy wrench in a cabinet.</summary>
        private static void ToolkitTest()
        {
            var spawner = Entity.Spawner;
            var bot = ManagedBots().FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier());
            var cabinet = OpenCabinet();
            if (bot == null || cabinet == null || !Prefab("wrench", out var wrench) || !Prefab("screwdriver", out var screwdriver) || !Prefab("repairpack", out var pack)) { Log("要一個助手和櫃子", Color.Orange); return; }
            foreach (var old in bot.Inventory.FindAllItems(Toolkit.Is, recursive: true).ToList()) { spawner.AddEntityToRemoveQueue(old); }
            After(1, "toolkit items", () =>
            {
                spawner.AddItemToSpawnQueue(wrench, bot.Inventory);
                spawner.AddItemToSpawnQueue(screwdriver, bot.Inventory);
                for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(pack, cabinet.OwnInventory); }
                spawner.AddItemToSpawnQueue(pack, cabinet.OwnInventory, onSpawned: it => Log($"情境 toolkit：{bot.Name} 有扳手和螺絲起子，{cabinet.Name} @ {Storage.HullName(cabinet.CurrentHull)} 放三支 {it.Name}（修理速度 +{it.Prefab.AddedRepairSpeedMultiplier * 100f:0}%）"));
            });
            for (int t = 15; t <= 180; t += 15)
            {
                int sec = t;
                After(t, "toolkit watch", () => Log($"情境 toolkit +{sec}s：" + string.Join("｜", ManagedBots().Select(b =>
                    $"{b.Name}[{b.Info?.Job?.Prefab.Identifier}] {string.Join("+", b.Inventory.FindAllItems(Toolkit.Is, recursive: true).Select(i => i.Name).DefaultIfEmpty("沒有"))}（空位 {OutsideLoad.FreePlaces(b)}）"))));
            }
        }

        /// <summary>
        /// home [up] [off] [trace]: a suited bot in the water outside the lower (up: upper) outer hatch, both hatches
        /// closed, goes to a dry room: five trips, the time until it's past the inner hatch. "off": without the
        /// button checks and closing behind; "plain": all of CWP off; "notrail": only the way-home
        /// steering off. "out": the other way round, from that room after someone out in the water.
        /// </summary>
        private static void Home(bool up, bool off, bool trace, bool plain, bool noTrail, bool outward, bool noSensor)
        {
            var sub = Submarine.MainSub;
            var spawner = Entity.Spawner;
            var bot = ManagedBots().FirstOrDefault(c => !c.IsClimbing && !Escort.IsExit(c.CurrentHull));
            var outer = Door.DoorList.Where(d => d?.Item != null && !d.Item.Removed && d.Item.Submarine == sub && d.IsHorizontal && Doorways.IsWayOut(d))
                .OrderBy(d => up ? -d.Item.WorldPosition.Y : d.Item.WorldPosition.Y).FirstOrDefault();
            var goal = outer == null || bot == null ? null : Hull.HullList.Where(h => h.Submarine == sub && !Escort.IsExit(h) && h.WaterPercentage < 5f && h.Rect.Width > 250)
                .OrderBy(h => Vector2.DistanceSquared(h.WorldPosition, outer.Item.WorldPosition)).FirstOrDefault();
            var leader = ManagedBots().FirstOrDefault(c => c != bot);
            if (goal == null || leader == null || !Prefab("divingsuit", out var suitPrefab) || !Prefab("oxygentank", out var tank)) { Log("要兩個 bot 和對外的艙口", Color.Orange); return; }
            // It follows someone standing in that room (out there anything below an order waits for "find safety").
            if (leader.AIController != null) { leader.AIController.Enabled = false; }
            // The sub drifts: where the room is now.
            Vector2 Room() => new Vector2(goal.WorldPosition.X, goal.WorldRect.Y - goal.WorldRect.Height + 100f);
            Vector2 Sea() => outer.Item.WorldPosition + new Vector2(0f, up ? 500f : -500f);
            leader.GodMode = outward;
            leader.TeleportTo(outward ? Sea() : Room());
            var chamber = outer.LinkedGap.linkedTo.OfType<Hull>().First();
            var inner = Door.DoorList.FirstOrDefault(d => d != outer && d?.Item != null && d.IsHorizontal && d.LinkedGap != null && d.LinkedGap.linkedTo.Contains(chamber));
            Doorways.Settings.Courtesy = Doorways.Settings.CloseBehind = !off;
            Trail.Settings.Enabled = !noTrail;
            Doorways.SensorRule = !noSensor;
            string label = $"{(outward ? " 出船" : "")}{(up ? " 上層" : " 下層")}{(noSensor ? "（對照：感應門規則關）" : "")}{(plain ? "（對照：CWP 全關）" : noTrail ? "（對照：回航路線關）" : off ? "（對照：艙門規則關）" : "")}";
            var results = new List<double>();
            int left = 0;
            // Without one vanilla takes the long way around flooded rooms (and the sea crushes it): a fresh one each trip,
            // whatever it wore before goes.
            void Suit()
            {
                if (bot.AIController != null) { bot.AIController.Enabled = false; }
                if (HumanAIController.HasDivingSuit(bot)) { return; }
                var old = bot.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes);
                if (old != null) { spawner.AddEntityToRemoveQueue(old); }
                After(0.4, "home suit", () => spawner.AddItemToSpawnQueue(suitPrefab, bot.Inventory, onSpawned: s =>
                {
                    if (s.OwnInventory.IsEmpty()) { spawner.AddItemToSpawnQueue(tank, s.OwnInventory); }
                    if (!bot.HasEquippedItem(s)) { bot.Inventory.TryPutItem(s, bot, new List<InvSlotType> { InvSlotType.OuterClothes }); }
                }, slot: InvSlotType.OuterClothes));
            }
            Log($"情境 home{label}：{bot.Name}，外艙口 {Doorways.Label(outer)}、內艙口 {(inner == null ? "沒有" : Doorways.Label(inner))}，過渡艙 {Storage.HullName(chamber)}#{chamber.ID}，目的地 {Storage.HullName(goal)}");
            const int Trips = 5;
            const double Each = 45;
            for (int n = 0; n < Trips; n++)
            {
                int trip = n;
                Order order = null;
                double began = 0;
                bool done = false;
                After(0.2 + n * Each, "home suit up", Suit);
                After(1.6 + n * Each, "home suit up", Suit);
                After(3 + n * Each, "home start", () =>
                {
                    if (bot.AIController != null) { bot.AIController.Enabled = true; }
                    if (!HumanAIController.HasDivingSuit(bot))
                    {
                        Log($"情境 home 第 {trip + 1} 趟：潛水衣沒穿好（外衣欄：{bot.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes)?.Name ?? "空的"}）→ 不測這趟", Color.Orange);
                        return;
                    }
                    if (outer.IsOpen) { outer.TrySetState(false, false, true); }
                    if (inner != null && inner.IsOpen) { inner.TrySetState(false, false, true); }
                    bot.TeleportTo(outward ? Room() : outer.Item.WorldPosition + new Vector2(0f, up ? 350f : -350f));
                    began = Timing.TotalTime;
                    Config.Enabled = !plain;
                    Doorways.Trace = trace && trip == 0;
                    After(1, "home go", () =>
                    {
                        order = EscortOrder("follow".ToIdentifier(), "", leader);
                        bot.SetOrder(order, isNewOrder: true, speak: false);
                    });
                });
                for (int k = 10; k < (Each - 2) * 5; k++)
                {
                    int tick = k;
                    After(3 + n * Each + k * 0.2, "home watch", () =>
                    {
                        float above = bot.WorldPosition.Y - outer.Item.WorldPosition.Y;
                        bool close = Math.Abs(above) < 70f && tick < 100;
                        // Taking long: from now on step by step, whatever was asked for.
                        bool slow = tick >= 75 && began > 0 && !done;
                        if (slow) { Doorways.Trace = true; }
                        if (((trace && trip == 0 && (close || tick % 10 == 0)) || (slow && tick % 5 == 0)) && !done)
                        {
                            Log($"情境 home +{tick / 5f:0.0}s{(bot.IsDead ? "（死了）" : bot.IsIncapacitated ? "（昏迷）" : "")}：{Storage.HullName(bot.CurrentHull)}#{bot.CurrentHull?.ID}，離外艙口 {bot.WorldPosition.Y - outer.Item.WorldPosition.Y:0}，外{(outer.IsOpen ? "開" : "關")} 內{(inner == null ? "-" : inner.IsOpen ? "開" : "關")}，過渡艙水 {chamber.WaterPercentage:0}%，" +
                                $"{(bot.IsClimbing ? "梯子上" : bot.AnimController.InWater ? "水中" : "站著")}，{(HumanAIController.HasDivingSuit(bot) ? "" : "沒穿潛水衣，")}想走 ({bot.AnimController.TargetMovement.X:0.0},{bot.AnimController.TargetMovement.Y:0.0})，" +
                                $"{((HumanAIController)bot.AIController).SteeringManager.GetType().Name}，所在 {bot.Submarine?.Info?.Name ?? "海"}，手扶 {bot.SelectedSecondaryItem?.Name}#{bot.SelectedSecondaryItem?.ID}，{Trail.DebugState(bot)}｜{PathInfo(bot)}");
                        }
                        if (done || began <= 0) { return; }
                        if (outward && !leader.Removed && Vector2.DistanceSquared(leader.WorldPosition, Sea()) > 50f * 50f) { leader.TeleportTo(Sea()); }
                        bool inside = outward ? bot.CurrentHull == null && bot.Submarine == null
                            : bot.CurrentHull != null && bot.CurrentHull != chamber && bot.CurrentHull.Submarine == sub;
                        if (!inside && tick < (Each - 3) * 5) { return; }
                        done = true;
                        double took = Timing.TotalTime - began - 1;
                        results.Add(inside ? took : -1);
                        After(2, "home end", () => { if (order != null) { bot.SetOrder(order.GetDismissal(), isNewOrder: true, speak: false); } });
                        After(1.5, "home doors", () =>
                        {
                            if (outer.IsOpen) { left++; }
                            Log($"情境 home 第 {trip + 1} 趟：{(inside ? $"{took:0.0} 秒{(outward ? "出到船外" : "進到船內")}" : outward ? "沒出到船外" : "沒進到船內")}，之後外艙口{(outer.IsOpen ? "開著" : "關著")}、內艙口{(inner == null ? "沒有" : inner.IsOpen ? "開著" : "關著")}，過渡艙水 {chamber.WaterPercentage:0}%{(bot.IsDead ? "，死了" : bot.IsIncapacitated ? "，昏迷" : "")}");
                            if (trip < Trips - 1) { return; }
                            Doorways.Settings.Courtesy = Doorways.Settings.CloseBehind = true;
                            Doorways.Trace = false;
                            Config.Enabled = Trail.Settings.Enabled = true;
                            leader.GodMode = false;
                            Doorways.SensorRule = true;
                            leader.TeleportTo(Room());
                            if (outward) { bot.TeleportTo(Room()); }
                            if (leader.AIController != null) { leader.AIController.Enabled = true; }
                            var ok = results.Where(r => r >= 0).ToList();
                            Log($"情境 home 結果{label}：{ok.Count}/{results.Count} 趟{(outward ? "出到船外" : "進到船內")}，平均 {(ok.Count == 0 ? 0 : ok.Average()):0.0} 秒、最久 {(ok.Count == 0 ? 0 : ok.Max()):0.0} 秒，之後外艙口沒關 {left} 次");
                        });
                    });
                }
            }
        }

        /// <summary>spot &lt;room&gt; [n] [x] [y]: puts a bot on the room's nth lowest waypoint and sends it to another room: does it get out, and how long does it take?</summary>
        private static void Spot(string[] parts)
        {
            var bot = ManagedBots().FirstOrDefault(c => !c.IsClimbing);
            if (bot == null || parts.Length < 3) { Log("spot <艙室名稱> [第幾低的路點] [x] [y]", Color.Orange); return; }
            float Number(int i) => parts.Length > i && float.TryParse(parts[i], out float v) ? v : 0f;
            var points = WayPoint.WayPointList.Where(w => w.Submarine == Submarine.MainSub && w.CurrentHull != null && w.Ladders == null && Storage.HullName(w.CurrentHull).Contains(parts[2])).OrderBy(w => w.WorldPosition.Y).ToList();
            if (points.Count == 0) { Log($"沒有這個艙室的路點：{parts[2]}", Color.Orange); return; }
            var at = points[Math.Min((int)Number(3), points.Count - 1)];
            ushort id = at.ID;
            Vector2 offset = new Vector2(Number(4), Number(5));
            var goal = Hull.HullList.Where(h => h.Submarine == at.Submarine && h != at.CurrentHull && !Escort.IsExit(h) && h.WaterPercentage < 5f)
                .OrderByDescending(h => Vector2.DistanceSquared(h.WorldPosition, at.WorldPosition)).First();
            bot.TeleportTo(at.WorldPosition + offset);
            var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
            Log($"情境 spot：{bot.Name} 放到路點 #{id}（{Storage.HullName(at.CurrentHull)}，艙室 {at.CurrentHull?.ID} {at.CurrentHull?.Rect}）→ 去 {Storage.HullName(goal)}");
            After(1, "spot go", () =>
            {
                var go = new AIObjectiveGoTo(goal, bot, manager, repeat: false, getDivingGearIfNeeded: false) { SpeakIfFails = false, requiredCondition = () => bot.CurrentHull == goal };
                Managed.Add(manager, go, new ManagedInfo(GearKind.Carry, "測試路線", 69f, Cond.None));
            });
            Vector2 start = Vector2.Zero;
            for (int t = 2; t <= 40; t += 2)
            {
                int sec = t;
                After(t, "spot watch", () =>
                {
                    if (sec == 2) { start = bot.WorldPosition; }
                    Vector2 rel = bot.WorldPosition - at.WorldPosition;
                    var anim = bot.AnimController as HumanoidAnimController;
                    Log($"情境 spot +{sec}s：{Storage.HullName(bot.CurrentHull)}（艙室 {bot.CurrentHull?.ID}），離路點 ({rel.X:0},{rel.Y:0})，移動 {Vector2.Distance(start, bot.WorldPosition) / 100f:0.0} 公尺，{(bot.IsClimbing ? "爬梯子" : bot.AnimController.InWater ? "水中" : anim?.Crouching == true ? "蹲著" : "站著")}" +
                        $"，速度 {bot.AnimController.Collider.LinearVelocity.Length():0.0}，想走 ({bot.AnimController.TargetMovement.X:0.0},{bot.AnimController.TargetMovement.Y:0.0})｜{PathInfo(bot)}");
                });
            }
        }
    }
}
