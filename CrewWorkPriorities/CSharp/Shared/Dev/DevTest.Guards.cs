using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Guards outside: where they stand, what they light, who they shoot.</summary>
    internal static partial class DevTest
    {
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
    }
}
