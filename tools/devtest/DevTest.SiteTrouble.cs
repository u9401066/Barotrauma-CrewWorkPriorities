using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Trouble in a site: hazards, depth, someone down, air running out, and the work there.</summary>
    internal static partial class DevTest
    {
        private static string Hurt(Character c) => string.Join("、", c.CharacterHealth.GetAllAfflictions().Where(a => a.Strength > 1f && a.GetVitalityDecrease(c.CharacterHealth) > 0.5f)
            .OrderByDescending(a => a.GetVitalityDecrease(c.CharacterHealth)).Take(3).Select(a => $"{a.Identifier} {a.Strength:0}"));

        /// <summary>
        /// hazard fire|gas|acid [in] [off] wreck|beacon|ruin: a fire (or a gas vent switched on; "acid": one that burns
        /// instead of making sick) in a room halfway along the route. The leader (nothing hurts it) walks through to the end, then it's put out. How long is each bot really in
        /// it, how hurt, do they come along afterwards? "in": it starts in the room where they all stand.
        /// </summary>
        private static void HazardTest(string[] parts)
        {
            bool off = parts.Contains("off"), inside = parts.Contains("in"), acid = parts.Contains("acid"), gas = parts.Contains("gas") || acid;
            var e = StartExpedition(parts.Where(p => p != "off").ToArray(), 3);
            if (e == null) { return; }
            Hazards.Settings.Enabled = !off;
            var rooms = e.Route.Select(w => w.CurrentHull).Where(h => h != null).Distinct().ToList();
            var start = rooms[0];
            // Not next to where they start, and not the last one.
            var room = inside ? start : rooms.Skip(2).Take(Math.Max(1, rooms.Count - 3)).OrderByDescending(h => h.WaterPercentage < 20f ? h.Rect.Width : -1).First();
            if (!gas && room.WaterPercentage > 30f) { Log($"{Storage.HullName(room)} 積水 {room.WaterPercentage:0}%，點不著火（換信標站）", Color.Orange); EndExpedition(e); return; }
            Vector2 spot = e.Route.First(w => w.CurrentHull == room).WorldPosition;
            float radius = 0f;
            Item vent = null;
            var fires = new List<FireSource>();
            var seconds = e.Team.ToDictionary(c => c, c => 0);
            var entered = e.Team.ToDictionary(c => c, c => double.NaN);
            double began = double.NaN;
            // Where it really burns (vanilla's own range), not the room it started in: fires spread.
            bool In(Character c) => gas ? vent != null && Vector2.Distance(c.WorldPosition, vent.WorldPosition) < radius
                : c.CurrentHull?.FireSources.Any(f => f.IsInDamageRange(c, f.DamageRange)) == true;
            var rooming = e.Team.ToDictionary(c => c, c => 0);
            void Begin()
            {
                began = GameClock.Now;
                if (!gas)
                {
                    float y = room.WorldRect.Y - room.WorldRect.Height + 20f;
                    for (float x = room.WorldRect.X + 100f; x < room.WorldRect.Right - 60f; x += 200f) { fires.Add(new FireSource(new Vector2(x, y), room)); }
                    Log($"情境 hazard：{Storage.HullName(room)} 起火（{fires.Count} 處，寬 {room.Rect.Width / 100f:0.0} 公尺）");
                    return;
                }
                if (!Prefab("toxinsvent", out var prefab)) { return; }
                Entity.Spawner.AddItemToSpawnQueue(prefab, spot - e.Site.Position, e.Site, onSpawned: it =>
                {
                    vent = it;
                    foreach (var light in it.GetComponents<LightComponent>()) { light.IsOn = true; light.IsActive = true; }
                    if (acid)
                    {
                        var burn = AfflictionPrefab.Prefabs["burn".ToIdentifier()];
                        foreach (var effect in it.Components.Where(c => c.statusEffectLists != null).SelectMany(c => c.statusEffectLists.Values).SelectMany(l => l)
                            .Where(s => s.HasTargetType(StatusEffect.TargetType.NearbyCharacters)))
                        {
                            effect.Afflictions.Clear();
                            effect.Afflictions.Add(burn.Instantiate(3f));
                        }
                    }
                    radius = it.Components.Where(c => c.statusEffectLists != null).SelectMany(c => c.statusEffectLists.Values).SelectMany(l => l)
                        .Where(s => s.HasTargetType(StatusEffect.TargetType.NearbyCharacters)).Select(s => s.Range).DefaultIfEmpty(0f).Max();
                    Log($"情境 hazard：{Storage.HullName(room)} 放毒氣（半徑 {radius / 100f:0.0} 公尺）");
                });
            }
            void Sample()
            {
                if (e.Done) { return; }
                if (!gas && !double.IsNaN(began))
                {
                    // Keeps burning until it's put out on purpose.
                    foreach (var f in fires.Where(f => !f.Removed)) { f.Size = new Vector2(Math.Max(f.Size.X, 80f), f.Size.Y); }
                }
                foreach (var c in e.Team.Where(c => !gas && !c.Removed && !c.IsDead && c.CurrentHull?.FireSources.Count > 0)) { rooming[c]++; }
                foreach (var c in e.Team.Where(c => !c.Removed && !c.IsDead && !double.IsNaN(began) && In(c)))
                {
                    seconds[c]++;
                    if (double.IsNaN(entered[c])) { entered[c] = GameClock.Now - began; }
                }
                After(0.1, "hazard sample", Sample);
            }
            string Result() => string.Join("｜", e.Team.Select(c =>
                $"{c.Name} 在{(gas ? "毒氣範圍" : "會燒傷的範圍")} {seconds[c] * 0.1:0.0} 秒{(gas ? "" : $"（起火的房間 {rooming[c] * 0.1:0.0} 秒）")}，{(c.IsDead ? "死亡" : c.IsIncapacitated ? "倒地" : $"生命 {c.HealthPercentage:0}%")}{(Hurt(c) is string h && h.Length > 0 ? $"（{h}）" : "")} @{Storage.HullName(c.CurrentHull)}，離隊長 {Gap(e, c) / 100f:0.0} 公尺，{Escort.Of(c)?.Status}"));
            Sample();
            After(10, "hazard begin", () =>
            {
                Begin();
                Log($"情境 hazard {(acid ? "acid" : gas ? "gas" : "fire")}{(inside ? " in" : "")}{(off ? "（對照：關閉）" : "")}：{e.Site.Info?.Name}，{Storage.HullName(room)}（第 {rooms.IndexOf(room) + 1}/{rooms.Count} 間）");
                if (inside)
                {
                    After(3, "hazard known", () => Log($"　　已知危害：{Hazards.TestList(e.Team[0])}"));
                    After(15, "hazard in result", () =>
                    {
                        Log($"情境 hazard in 結果{(off ? "（對照）" : "")}（15 秒後）：{Result()}", Color.LightGreen);
                        Put();
                        EndExpedition(e);
                    });
                    return;
                }
                // A round of the trap list first (every 10 s).
                After(13, "hazard walk", () =>
                {
                    Log($"　　已知危害：{Hazards.TestList(e.Team[0])}");
                    Walk(e, e.Route.Select(w => w.WorldPosition).ToList(), 1, () => After(20, "hazard there", () =>
                    {
                        Log($"情境 hazard 隊長到終點 20 秒後{(off ? "（對照）" : "")}：{Result()}", Color.LightGreen);
                        Put();
                        After(30, "hazard after", () =>
                        {
                            Leg(e, "危險解除 30 秒後");
                            EndExpedition(e);
                        });
                    }));
                });
            });
            void Put()
            {
                foreach (var f in fires.Where(f => !f.Removed)) { f.Remove(); }
                foreach (var h in Hull.HullList.Where(h => h.Submarine == e.Site)) { foreach (var f in h.FireSources.ToList()) { f.Remove(); } }
                if (vent != null && !vent.Removed) { Entity.Spawner.AddEntityToRemoveQueue(vent); }
                Hazards.Settings.Enabled = true;
            }
        }

        /// <summary>depth [off]: the leader swims 60 m down in open water; with the limit set to 25 m deeper than the start, the guards stop there.</summary>
        private static void DepthTest(bool off)
        {
            var bots = Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsDead && !c.IsIncapacitated).Take(3).ToList();
            var spot = WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null)
                .OrderByDescending(w => Enumerable.Range(0, 13).TakeWhile(i => !Level.Loaded.IsPositionInsideWall(w.WorldPosition - new Vector2(0f, i * 500f))).Count()).FirstOrDefault();
            if (bots.Count < 3 || spot == null) { Log("要三個 bot 和一段夠深的水", Color.Orange); return; }
            var leader = bots[0];
            var guards = bots.Skip(1).ToList();
            Vector2 at = spot.WorldPosition;
            leader.AIController.Enabled = false;
            leader.GodMode = true;
            foreach (var c in bots) { Equip(c, EscortRole.Assist); c.TeleportTo(at); }
            float margin = Hazards.Settings.DepthMargin;
            Hazards.Settings.Enabled = !off;
            float deepest = 0f;
            After(4, "depth order", () =>
            {
                float depth = Level.Loaded.GetRealWorldDepth(at.Y);
                Hazards.Settings.DepthMargin = guards.Min(g => g.PressureProtection) - depth - 25f;
                foreach (var g in guards) { g.SetOrder(EscortOrder(Escort.OrderId, "guard", leader), isNewOrder: true, speak: false); }
                Log($"情境 depth{(off ? "（對照：關閉）" : "")}：起點深度 {depth:0}，潛水衣撐到 {guards.Min(g => g.PressureProtection):0}，測試上限 {depth + 25f:0}");
            });
            for (int i = 0; i < 900; i++)
            {
                int tick = i;
                After(4 + i * 0.1, "depth swim", () =>
                {
                    Vector2 goal = at - new Vector2(0f, Math.Min(Math.Max(tick - 40, 0) * 12f, 6000f));
                    if (Level.Loaded.IsPositionInsideWall(goal)) { goal = leader.WorldPosition; }
                    leader.TeleportTo(goal);
                    foreach (var g in guards) { deepest = Math.Max(deepest, Level.Loaded.GetRealWorldDepth(g.WorldPosition.Y)); }
                    if (tick != 899) { return; }
                    Log($"情境 depth 結果{(off ? "（對照）" : "")}：隊長在深度 {Level.Loaded.GetRealWorldDepth(leader.WorldPosition.Y):0}，護衛最深到 {deepest:0}，現在 {string.Join("、", guards.Select(g => $"{Level.Loaded.GetRealWorldDepth(g.WorldPosition.Y):0}"))}", Color.LightGreen);
                    Hazards.Settings.DepthMargin = margin;
                    Hazards.Settings.Enabled = true;
                    foreach (var g in guards) { g.SetOrder(new Order(OrderPrefab.Dismissal, null), isNewOrder: true, speak: false); }
                    foreach (var c in bots) { c.TeleportTo(Submarine.MainSub.WorldPosition); }
                    leader.GodMode = false;
                    leader.AIController.Enabled = true;
                });
            }
        }

        /// <summary>
        /// casualty [nomedic] [bad] wreck|beacon|ruin: in the farthest room one of the team goes down (not the leader).
        /// Who treats them, who drags them, do they live? "bad": more hurt, and nobody has any medicine.
        /// </summary>
        private static void CasualtyTest(string[] parts)
        {
            bool nomedic = parts.Contains("nomedic"), bad = parts.Contains("bad");
            var e = StartExpedition(parts, 3);
            if (e == null) { return; }
            After(6, "casualty roles", () =>
            {
                if (bad)
                {
                    foreach (var c in e.Team)
                    {
                        foreach (var item in c.Inventory.FindAllItems(i => i.HasTag("medical".ToIdentifier()), recursive: true).ToList()) { Entity.Spawner.AddEntityToRemoveQueue(item); }
                    }
                }
                if (!nomedic) { return; }
                // The medic becomes a second helper without medicine.
                var medic = e.Team[1];
                foreach (var item in medic.Inventory.FindAllItems(i => i.HasTag("medical".ToIdentifier()), recursive: true).ToList()) { Entity.Spawner.AddEntityToRemoveQueue(item); }
                medic.SetOrder(EscortOrder(Escort.OrderId, "assist", e.Leader), isNewOrder: true, speak: false);
            });
            OutsideRescue.Settings.Grip = !parts.Contains("nogrip");
            After(10, "casualty walk", () => Walk(e, e.Route.Select(w => w.WorldPosition).ToList(), 1, () => After(8, "casualty hurt", () =>
            {
                var victim = e.Team[0];
                Hurt(victim, "lacerations", 70f);
                Hurt(victim, "gunshotwound", bad ? 50f : 40f);
                double start = GameClock.Now;
                Log($"情境 casualty{(nomedic ? " nomedic" : "")}{(bad ? " bad" : "")}：{victim.Name}（護衛）倒在 {Storage.HullName(victim.CurrentHull)}（{e.Site.Info?.Name}），生命 {victim.Vitality:0}，{Triage.Describe(victim) ?? "穩定"}；隊長離 {Gap(e, victim) / 100f:0} 公尺");
                double treated = double.NaN, up = double.NaN, dragged = double.NaN, outside = double.NaN, aboard = double.NaN;
                void Watch()
                {
                    double t = GameClock.Now - start;
                    if (e.Done) { return; }
                    // "steady": stays out cold without suffocating, to see whether the dragging itself gets there.
                    if (parts.Contains("steady") && !victim.IsDead) { victim.Oxygen = 100f; }
                    if (double.IsNaN(treated) && e.Team.Any(c => Escort.Of(c)?.Treating == victim && c.SelectedCharacter == victim)) { treated = t; Log($"　　+{t:0} 秒：{e.Team.First(c => c.SelectedCharacter == victim).Name} 開始治療"); }
                    if (double.IsNaN(up) && !victim.IsIncapacitated && !victim.IsDead) { up = t; Log($"　　+{t:0} 秒：{victim.Name} 站起來了（生命 {victim.Vitality:0}）"); }
                    if (double.IsNaN(dragged) && e.Team.FirstOrDefault(c => Escort.Of(c)?.Dragging == victim && c.SelectedCharacter == victim) is Character dragger) { dragged = t; Log($"　　+{t:0} 秒：{dragger.Name} 開始拖"); }
                    if (double.IsNaN(outside) && victim.Submarine != e.Site && !double.IsNaN(dragged)) { outside = t; Log($"　　+{t:0} 秒：拖出 {e.Site.Info?.Name}（{victim.Submarine?.Info?.Name ?? "水裡"}）"); }
                    if (double.IsNaN(aboard) && WorldState.IsCrewSub(victim.Submarine) && victim.CurrentHull != null) { aboard = t; }
                    if ((int)(t * 2) % 10 == 0 && e.Team.FirstOrDefault(c => c.SelectedCharacter == victim) is Character tower)
                    {
                        var path = (tower.AIController as HumanAIController)?.PathSteering?.CurrentPath;
                        Log($"　　+{t:0} 秒 {tower.Name} 在 ({tower.WorldPosition.X:0},{tower.WorldPosition.Y:0}) {Storage.HullName(tower.CurrentHull)}，路點 " +
                            (path?.CurrentNode == null ? "無" : $"#{path.CurrentNode.ID} ({path.CurrentNode.WorldPosition.X:0},{path.CurrentNode.WorldPosition.Y:0})") + AIObjectiveOutsideRescue.TowState(tower));
                    }
                    if (e.Label == "beacon" && ((int)(t * 2) == 120 || (int)(t * 2) == 300) && victim.Submarine == e.Site) { Doors(new[] { "doors", "beacon" }); }
                    bool done = victim.IsDead || victim.Removed || !double.IsNaN(aboard) || (!double.IsNaN(up) && t - up > 15.0) || t > 300.0;
                    if (!done) { After(0.5, "casualty watch", Watch); return; }
                    string At(double v) => double.IsNaN(v) ? "沒有" : $"{v:0} 秒";
                    Log($"情境 casualty 結果{(parts.Contains("real") ? "（real：附近沒有玩家）" : "")}{(parts.Contains("nofix") ? "（nofix：拖人時不擋簡化物理）" : "")}{(parts.Contains("nogrip") ? "（原版的抓法）" : "")}{(parts.Contains("steady") ? "（steady：測試中一直補氧）" : "")}{(nomedic ? "（nomedic）" : "")}{(bad ? "（bad）" : "")}：{(victim.IsDead ? "死亡" : victim.IsIncapacitated ? "還倒著" : "活著")}（{t:0} 秒），開始治療 {At(treated)}、站起來 {At(up)}、開始拖 {At(dragged)}、拖出地點 {At(outside)}、回到主艦 {At(aboard)}｜" +
                        string.Join("｜", e.Team.Skip(1).Select(c => $"{c.Name} {(c.IsDead ? "死亡" : "")}離隊長 {Gap(e, c) / 100f:0} 公尺 {Escort.Of(c)?.Status}")), victim.IsDead ? Color.Orange : Color.LightGreen);
                    EndExpedition(e);
                }
                Watch();
            })));
        }

        /// <summary>
        /// air wreck|beacon|ruin enter: in the farthest room everybody's air is cut down to just above what the way back
        /// takes (no spares). The leader stays: who says what, who leaves when, do they get home alive and come back out?
        /// </summary>
        private static void AirTest(string[] parts)
        {
            var e = StartExpedition(parts, 3);
            if (e == null) { return; }
            var way = e.Route.Select(w => w.WorldPosition).ToList();
            if (parts.Contains("enter") && Doorstep(e.Route[0].CurrentHull, 0f) is Vector2 sill) { way.Insert(0, sill); way.Insert(0, e.Position); }
            After(12, "air walk", () => Walk(e, way, 1, () => After(8, "air cut", () =>
            {
                string AirReport(Character c, bool route)
                {
                    float air = Supplies.AirLeft(c), homeSeconds = Supplies.WayHome(c);
                    float spare = Supplies.Spare(air, homeSeconds);
                    return route
                        ? $"{c.Name} 氧氣還能撐 {air:0} 秒，回船 {homeSeconds:0} 秒（{Trail.LengthHome(c) / 100f:0} 公尺），還能再待 {spare:0} 秒"
                        : $"{c.Name} 還能撐 {air:0} 秒，還能再待 {spare:0} 秒";
                }
                Log("情境 air：現在 " + string.Join("｜", e.Team.Select(c => AirReport(c, true))));
                foreach (var c in e.Team)
                {
                    var gear = DivingGear.WornDivingGear(c, out float level);
                    var worn = gear?.OwnInventory?.AllItems.FirstOrDefault(i => i.HasTag(Tags.OxygenSource));
                    foreach (var tank in c.Inventory.FindAllItems(i => i.HasTag(Tags.OxygenSource) && i != worn, recursive: true).ToList()) { tank.Drop(c); Entity.Spawner.AddEntityToRemoveQueue(tank); }
                    if (worn == null) { continue; }
                    // 40 s more than it has to turn back with.
                    float percent = (Supplies.WayHome(c) * Supplies.Settings.Margin + Supplies.Settings.Reserve + 40f) / Math.Max(Supplies.AirLeft(c) / Math.Max(level, 1f), 0.1f);
                    worn.Condition = worn.MaxCondition * MathHelper.Clamp(percent / 100f, 0.02f, 1f);
                }
                double start = GameClock.Now;
                After(3, "air now", () => Log("　　扣氧氣之後：" + string.Join("｜", e.Team.Select(c => AirReport(c, false)))));
                var home = new Dictionary<Character, double>();
                var again = new HashSet<Character>();
                void Watch(int n)
                {
                    if (e.Done) { return; }
                    double t = GameClock.Now - start;
                    foreach (var c in e.Team.Where(c => !c.IsDead))
                    {
                        bool aboard = c.CurrentHull != null && WorldState.IsCrewSub(c.Submarine);
                        if (aboard && !home.ContainsKey(c)) { home[c] = t; Log($"　　+{t:0} 秒：{c.Name} 回到主艦（氧氣還能撐 {Supplies.AirLeft(c):0} 秒）"); }
                        if (!aboard && home.ContainsKey(c) && again.Add(c)) { Log($"　　+{t:0} 秒：{c.Name} 又出來了（氧氣還能撐 {Supplies.AirLeft(c):0} 秒）"); }
                    }
                    if (n % 60 == 59) { Log($"　　+{t:0} 秒：" + string.Join("｜", e.Team.Select(c => $"{c.Name} {(c.IsDead ? "死亡" : $"{c.HealthPercentage:0}%")} 還能撐 {Supplies.AirLeft(c):0} 秒 {Escort.Of(c)?.Status}"))); }
                    if (t < 330.0 && !(e.Team.All(c => c.IsDead || again.Contains(c)))) { After(1, "air watch", () => Watch(n + 1)); return; }
                    Log($"情境 air 結果：{home.Count}/{e.Team.Count} 人回到主艦（{string.Join("、", home.Select(p => $"{p.Key.Name} {p.Value:0} 秒"))}），{again.Count} 人換好再出來，死亡 {e.Team.Count(c => c.IsDead)}", e.Team.Any(c => c.IsDead) ? Color.Orange : Color.LightGreen);
                    EndExpedition(e);
                }
                Watch(0);
            })));
        }

        /// <summary>
        /// restore beacon [notools]: the station is damaged (devices, walls, wires), the reactor emptied; a helper with
        /// tools, welder and a fuel rod gets the order. search wreck|beacon|ruin: the room on the route with the most in
        /// it. Both: what was done, what is left, and whether it escorts again afterwards.
        /// </summary>
        private static void WorkTest(string[] parts, bool restore)
        {
            var e = StartExpedition(parts, 1);
            if (e == null) { return; }
            var bot = e.Team[0];
            bool tools = !parts.Contains("notools");
            var rooms = e.Route.Select(w => w.CurrentHull).Where(h => h != null).Distinct().ToList();
            After(5, "work setup", () =>
            {
                bot.SetOrder(EscortOrder(Escort.OrderId, "assist", e.Leader), isNewOrder: true, speak: false);
                if (!restore) { return; }
                Level.Loaded.DamageBeaconStationDevices(1f);
                foreach (var item in Item.ItemList.Where(i => i.Submarine == e.Site && i.Repairables.Any()).OrderBy(i => i.ID).Take(5)) { item.Condition = item.MaxCondition * 0.1f; }
                Level.Loaded.DamageBeaconStationWalls(0.15f);
                Level.Loaded.DisconnectBeaconStationWires(0.2f);
                foreach (var rod in Item.ItemList.Where(i => i.HasTag(ReactorFuel.FuelTag) && i.Container?.Submarine == e.Site && i.Container.GetComponent<Reactor>() != null).ToList()) { Entity.Spawner.AddEntityToRemoveQueue(rod); }
                if (!tools)
                {
                    foreach (var item in bot.Inventory.FindAllItems(i => ItemCatalog.Of(i.Prefab)?.ToolTags.Count > 0 || i.HasTag(ReactorFuel.FuelTag) || i.HasTag("weldingequipment".ToIdentifier()), recursive: true).ToList()) { Entity.Spawner.AddEntityToRemoveQueue(item); }
                    return;
                }
                foreach (var id in new[] { "wrench", "screwdriver", "fuelrod" }) { if (Prefab(id, out var p)) { Entity.Spawner.AddItemToSpawnQueue(p, bot.Inventory); } }
                if (Prefab("weldingtool", out var welder) && Prefab("weldingfueltank", out var fuel)) { Entity.Spawner.AddItemToSpawnQueue(welder, bot.Inventory, onSpawned: it => Entity.Spawner.AddItemToSpawnQueue(fuel, it.OwnInventory)); }
                foreach (var skill in new[] { "mechanical", "electrical" }) { bot.Info?.SetSkillLevel(skill.ToIdentifier(), 80f); }
            });
            After(10, "work go", () =>
            {
                var room = restore ? rooms[0] : rooms.OrderByDescending(r => Item.ItemList.Where(i => i.CurrentHull == r && SiteWork.Openable(i, bot)).Sum(i => i.OwnInventory.AllItems.Count(x => SiteWork.Wanted(x, bot)))).First();
                // The room searched is the one the leader is in: well inside it, not at its door (run 95 searched the airlock).
                int goal = restore ? e.Route.FindIndex(w => w.CurrentHull == room)
                    : Enumerable.Range(0, e.Route.Count).Where(i => e.Route[i].CurrentHull == room).OrderBy(i => Vector2.DistanceSquared(e.Route[i].WorldPosition, room.WorldPosition)).First();
                Walk(e, e.Route.Take(goal + 1).Select(w => w.WorldPosition).ToList(), 1, () => After(6, "work order", () =>
                {
                    int before = bot.Inventory.FindAllItems(recursive: true).Count();
                    Log($"情境 {(restore ? "restore" : "search")}{(tools ? "" : " notools")}：{bot.Name} 在 {Storage.HullName(bot.CurrentHull)}，" + (restore
                        ? $"要修：{string.Join("、", SiteWork.Missing(e.Site).DefaultIfEmpty("沒有"))}"
                        : $"搜 {Storage.HullName(room)}（{SiteWork.RoomOf(room).Count} 個艙室，隊長在其中：{(SiteWork.RoomOf(room).Contains(e.Leader.CurrentHull) ? "是" : "否")}）：" +
                            string.Join("；", Item.ItemList.Where(i => SiteWork.RoomOf(room).Contains(i.CurrentHull) && SiteWork.Openable(i, bot)).Select(i =>
                                $"{i.Name} {i.OwnInventory.AllItems.Count(x => SiteWork.Wanted(x, bot))} 件"))));
                    if (!restore && !SiteWork.RoomOf(room).Contains(e.Leader.CurrentHull)) { Log($"情境 search 無效：隊長在 {Storage.HullName(e.Leader.CurrentHull)}，不在要搜的房間", Color.Red); }
                    if (!restore)
                    {
                        // Known things besides whatever is in there: three that are wanted, one that isn't.
                        if (Item.ItemList.FirstOrDefault(i => i.CurrentHull == room && SiteWork.Openable(i, bot)) is Item cabinet)
                        {
                            foreach (var id in new[] { "fulguriumbatterycell", "antibiotics", "fuelrod", "steel" }) { if (Prefab(id, out var p)) { Entity.Spawner.AddItemToSpawnQueue(p, cabinet.OwnInventory); } }
                            After(0.5, "work contents", () => Log($"　　{cabinet.Name} 現在有：{string.Join("、", cabinet.OwnInventory.AllItems.Select(i => $"{i.Name}（值 {SiteWork.Worth(i):0}{(SiteWork.Wanted(i, bot) ? "，要" : "")}）"))}"));
                        }
                    }
                    double start = GameClock.Now;
                    After(1, "work give", () => bot.SetOrder(EscortOrder(SiteWork.OrderId, restore ? "restore" : "search", e.Leader), isNewOrder: true, speak: false));
                    void Watch()
                    {
                        double t = GameClock.Now - start;
                        if (e.Done) { return; }
                        bool going = t < 4.0 || SiteWork.Of(bot) != null;
                        if (going && t < 400.0 && !bot.IsDead) { After(1, "work watch", Watch); return; }
                        After(6, "work after", () =>
                        {
                            Log($"情境 {(restore ? "restore" : "search")} 結果{(tools ? "" : "（notools）")}：{t:0} 秒，{(restore ? $"剩下：{string.Join("、", SiteWork.Missing(e.Site).DefaultIfEmpty("沒有"))}" : $"身上多了 {bot.Inventory.FindAllItems(recursive: true).Count() - before} 件")}，" +
                                $"{(bot.IsDead ? "死亡" : $"生命 {bot.HealthPercentage:0}%")}，之後：{Escort.Of(bot)?.Status ?? "沒有陪同"}", going ? Color.Orange : Color.LightGreen);
                            EndExpedition(e);
                        });
                    }
                    Watch();
                }));
            });
        }
    }
}
