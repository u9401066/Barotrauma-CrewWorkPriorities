using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Isolated Humpback drill. Follow a real box from the deck to a gun, independently of the runner's objective status.</summary>
    internal static partial class DevTest
    {
        private static void GunOrderScenario(string[] parts) => GunOrderScenario(parts, relay: false);

        private static void GunOrderScenario(string[] parts, bool relay)
        {
            if (relay && !EmptyProductionRound()) { Log("情境 gunrelay：限無真人沙盒"); return; }
            bool late = relay && parts.Contains("late");
            if (late && (parts.Contains("stale") || Gunnery.BossActive)) { Log("情境 gunrelay late：請在未遇強敵的獨立回合執行"); return; }
            string drill = relay ? "gunrelay" : "gunorders";
            var gun = Gunnery.Guns.Where(g => g.Item.Prefab.Identifier == "coilgun").OrderByDescending(g => g.Item.WorldPosition.Y).FirstOrDefault();
            var loader = gun == null ? null : TurretAmmo.Loaders(gun.Item).FirstOrDefault();
            if (loader == null || !Prefab("physicoriumammobox", out var good) || !Prefab("coilgunammobox", out var plain))
            {
                Log($"情境 {drill}：請在 Humpback 已完成砲位調查後執行");
                return;
            }
            bool low = !relay && parts.Contains("low");
            var spawner = Entity.Spawner;
            var shelf = loader.Item.WorldPosition;
            Item marked = null;
            spawner.AddItemToSpawnQueue(plain, shelf + new Vector2(80f, 0f));
            spawner.AddItemToSpawnQueue(good, shelf - new Vector2(80f, 0f), onSpawned: box =>
            {
                marked = box;
                if (low) { box.Condition = box.MaxCondition * 0.01f; }
                Log($"情境 {drill}：{gun.Name} 旁有普通彈與剛素彈 #{box.ID}（{box.ConditionPercentage:0}%）");
            });
            Character spawned = null;
            void SpawnThreat() => spawner.AddCharacterToSpawnQueue("moloch".ToIdentifier(), gun.Item.WorldPosition + new Vector2(1600f, 1200f),
                c => { spawned = c; c.GodMode = true; });
            if (late) { Log("情境 gunrelay late：" + BoardConsole.Command("battle start")); }
            else { SpawnThreat(); }
            if (relay)
            {
                GunRelayDrill(gun, () => marked, plain, parts.Contains("stale") ? () => spawned : null, late ? SpawnThreat : null);
                return;
            }
            bool spent = false, loaded = false;
            for (int sec = 2; sec <= 60; sec += 2)
            {
                int elapsed = sec;
                After(elapsed, "gunorders", () =>
                {
                    if (loaded || gun.Item.Removed || loader.Item.Removed || marked == null) { return; }
                    CheckGunTraffic(gun);
                    if (!spent && gun.AmmoThreat != null && (gun.Gunner != null || gun.Busy))
                    {
                        foreach (var round in loader.Inventory.AllItems) { round.Condition = round.MaxCondition * 0.15f; }
                        spent = true;
                    }
                    string holder = marked.Removed ? "已移除" : marked.GetRootInventoryOwner() is Character bot ? bot.Name : marked.Container?.Name ?? "地上";
                    var full = loader.Inventory.AllItems.FirstOrDefault(i => i.ConditionPercentage >= 25f);
                    Log($"情境 gunorders +{elapsed}s：強敵在射界 {gun.AmmoThreat != null}，砲手 {gun.Gunner?.Name}，已耗彈 {spent}，剛素彈在 {holder}，裝填 {full?.Prefab.Identifier}，戰鬥 {WorldState.InCombat}");
                    if (spent && full != null)
                    {
                        loaded = true;
                        Check("換彈：核對實際裝入的彈箱", low ? full.Prefab == plain : full == marked, $"{full.Name} #{full.ID}");
                    }
                    else if (elapsed == 60) { Check("換彈：一分鐘內看到砲手、強敵與補彈結果", false, $"已耗彈 {spent}"); }
                });
            }
        }

        /// <summary>Only a fresh, unoccupied sandbox. Observe the real order twice, first apart and then in speaking range.</summary>
        private static void GunRelayDrill(Gunnery.Gun gun, System.Func<Item> marked, ItemPrefab plain, System.Func<Character> staleTarget, System.Action delayedSpawn)
        {
            var loader = TurretAmmo.Loaders(gun.Item).First();
            double started = GameClock.Now;
            Character officer = null, listener = null, runner = null;
            bool stale = staleTarget != null;
            Character expired = null;
            AIObjectiveContainItem original = null;
            bool late = delayedSpawn != null, searching = false;
            double lookingSince = double.NaN;
            Hull waitingRoom = null;
            bool spent = false, apart = false, met = false, sent = false, changed = false, carried = false;
            After(0.25, "gunrelay", Sample);

            void Sample()
            {
                if (!EmptyProductionRound() || gun.Item.Removed || loader.Item.Removed) { Check("轉述：無真人沙盒與原砲位仍有效", false); return; }
                var box = marked();
                double elapsed = GameClock.Now - started;
                if (!spent && box != null && (late ? gun.AmmoThreat == null && gun.Gunner != null : gun.AmmoThreat != null && (gun.Gunner != null || gun.Busy)))
                {
                    var crew = Roster.Bots.Where(c => WorldState.IsAvailable(c) && c.CurrentHull != null && c.Submarine == Submarine.MainSub).ToList();
                    var guards = crew.Where(c => CombatRoles.OfficerOnWatch(c) && ChatMessage.CanUseRadio(c, out _)).ToList();
                    var extra = guards.Count < 2 ? crew.Where(c => !CombatRoles.IsSecurityJob(c) && ChatMessage.CanUseRadio(c, out _))
                        .OrderByDescending(c => (c != gun.Gunner && Gunnery.IsGunner(c)) ||
                            (c.AIController is HumanAIController human && human.ObjectiveManager.CurrentObjective is AIObjectiveOperateItem op && op.Component is Steering))
                        .ThenByDescending(c => Gunnery.IsGunner(c)).FirstOrDefault() : null;
                    var far = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && h.FireSources.Count == 0 &&
                        !guards.Any(c => c.CurrentHull == h) && h != extra?.CurrentHull && h != loader.Item.CurrentHull)
                        .OrderByDescending(h => Vector2.DistanceSquared(h.WorldPosition, loader.Item.WorldPosition)).FirstOrDefault();
                    if (guards.Count == 0 || (guards.Count == 1 && extra == null) || far == null)
                    {
                        Check("轉述：有可通訊的安全官、傳話人與獨立艙室", false);
                        return;
                    }
                    waitingRoom = far;
                    foreach (var c in crew.Where(c => !CombatRoles.IsSecurityJob(c) && c != extra))
                    {
                        if (ChatMessage.CanUseRadio(c, out var radio)) { radio.Item.Drop(c); }
                        if (!Gunnery.IsGunner(c)) { c.TeleportTo(far.WorldPosition); }
                    }
                    foreach (var round in loader.Inventory.AllItems) { round.Condition = round.MaxCondition * 0.15f; }
                    Log($"情境 gunrelay：{gun.Name} 已耗彈，安全官 {guards.Count}，剛素箱 #{box.ID}");
                    spent = true;
                }
                var state = TurretAmmo.RelayFor(gun.Item);
                if (!changed && state.Changed) { CheckGunTraffic(gun); }
                var trip = TurretAmmo.SupplyTrip(gun.Item);
                if (spent && trip != null)
                {
                    original ??= trip;
                    if (trip != original) { Check("轉述：保留最初的送彈任務", false); return; }
                }
                if (late && original != null && !searching && original.CurrentSubObjective is AIObjectiveGetItem get && get.ContainTarget == loader)
                {
                    if (Gunnery.BossActive || gun.AmmoThreat != null || original.ItemToContain != null || get.TargetItem?.IsOwnedBy(original.character) == true)
                    {
                        Check("途中轉述：遇敵前已獲派，正在搜尋且未取箱", false);
                        return;
                    }
                    if (double.IsNaN(lookingSince)) { lookingSince = elapsed; }
                    if (get.TargetItem != null || elapsed - lookingSince >= 0.75)
                    {
                        if (get.TargetItem != null && get.TargetItem.Prefab != plain) { Check("途中轉述：最初找的是普通彈", false, get.TargetItem.Name); return; }
                        searching = true;
                        Log($"情境 gunrelay late +{elapsed:0.00}s：{original.character.Name} 已在找普通彈，已選箱 {get.TargetItem != null} #{get.TargetItem?.ID}，現在才出現強敵");
                        delayedSpawn();
                    }
                }
                // Hold the distance for a few seconds, never the objective or the gunner's work.
                if (late && searching && runner == null && state.Listener == null && elapsed - lookingSince < 8d &&
                    trip == original && original.ItemToContain == null && original.CurrentSubObjective is AIObjectiveGetItem fetch &&
                    !original.character.Removed && fetch.TargetItem?.IsOwnedBy(original.character) != true &&
                    Vector2.DistanceSquared(original.character.WorldPosition, waitingRoom.WorldPosition) > 120f * 120f)
                {
                    original.character.TeleportTo(waitingRoom.WorldPosition);
                }
                if (spent && runner == null && state.Officer != null && state.Listener != null && state.Runner != null)
                {
                    (officer, listener, runner) = (state.Officer, state.Listener, state.Runner);
                    apart = original != null && original.character == runner && (!late || searching) && officer != listener && listener != runner && officer != runner && !state.Sent && !state.Changed &&
                        runner.Inventory.FindItem(i => i.HasIdentifierOrTags(loader.ContainableItemIdentifiers) && i.ConditionPercentage >= Gunnery.Settings.LowAmmo, recursive: true) == null &&
                        !Speech.HandoffHears(officer, runner) && Speech.HandoffHears(officer, listener) &&
                        (listener.CurrentHull != runner.CurrentHull || Vector2.DistanceSquared(listener.WorldPosition, runner.WorldPosition) > 300f * 300f);
                    Log($"情境 gunrelay +{elapsed:0.00}s：安全官 {officer.Name}，聽令 {listener.Name}，送彈 {runner.Name}，相隔 {apart}，已轉述 {state.Sent}，已改單 {state.Changed}");
                    if (!apart) { Check("轉述：見面前指令未送達", false); return; }
                    if (stale)
                    {
                        // Remove only this drill's spawn, after the real announcement had a witness.
                        expired = staleTarget();
                        if (expired == null || expired.Removed || gun.AmmoThreat != expired || original == null)
                        {
                            Check("過期轉述：原砲位正對演練強敵，原跑腿仍有取彈任務", false);
                            return;
                        }
                        Entity.Spawner.AddEntityToRemoveQueue(expired);
                        Log($"情境 gunrelay stale +{elapsed:0.00}s：安全官已發話，移除演練強敵 #{expired.ID}，等待確認再碰面");
                    }
                }
                if (stale && runner != null && (state.Sent || state.Changed))
                {
                    Check("過期轉述：強敵消失後不得轉述或改單", false, $"轉述 {state.Sent}，改單 {state.Changed}");
                    return;
                }
                if (runner != null && (!stale || expired.Removed) && state.Runner == runner && state.Officer == officer && state.Listener == listener)
                {
                    if (!state.Sent && !state.Changed && (!stale || !met) && !runner.Removed && !listener.Removed && runner.CurrentHull != null && !Speech.HandoffHears(officer, runner))
                    {
                        if (listener.CurrentHull != runner.CurrentHull || Vector2.DistanceSquared(listener.WorldPosition, runner.WorldPosition) > 100f * 100f)
                        {
                            listener.TeleportTo(runner.WorldPosition);
                        }
                    }
                    if (!met && runner.CurrentHull != null && listener.CurrentHull == runner.CurrentHull &&
                        Vector2.DistanceSquared(listener.WorldPosition, runner.WorldPosition) <= 300f * 300f)
                    {
                        if (stale && (original.Abandon || original.ItemToContain != null || runner.AIController is not HumanAIController ai ||
                            !ai.ObjectiveManager.Objectives.Contains(original) || runner.Inventory.FindItem(i =>
                                i.HasIdentifierOrTags(loader.ContainableItemIdentifiers) && i.ConditionPercentage >= Gunnery.Settings.LowAmmo, recursive: true) != null))
                        {
                            Check("過期轉述：碰面時仍是原送彈任務且尚未持箱", false);
                            return;
                        }
                        met = true;
                        if (stale) { Log($"情境 gunrelay stale +{elapsed:0.00}s：確認強敵已移除，傳話人與原跑腿當面，尚未取箱"); }
                    }
                    if (state.Sent && !sent) { Log($"情境 gunrelay +{elapsed:0.00}s：已轉述，當面 {met}，改單 {state.Changed}"); }
                    sent |= state.Sent && met;
                    changed |= sent && state.Changed;
                }
                if (runner != null && box != null && !box.Removed && box.IsOwnedBy(runner)) { carried = true; }
                var full = spent ? loader.Inventory.AllItems.FirstOrDefault(i => i.ConditionPercentage >= 25f) : null;
                if (full != null || elapsed >= 60.0)
                {
                    if (stale)
                    {
                        Check("過期轉述：發話後強敵消失，碰面不改單，原跑腿裝入普通彈",
                            apart && met && expired.Removed && !sent && !changed && !carried &&
                            full != null && full.Prefab == plain && original.ItemToContain == full,
                            $"相隔 {apart}，碰面 {met}，轉述 {sent}，改單 {changed}，原任務取箱 #{original?.ItemToContain?.ID}，裝入 {full?.Prefab.Identifier} #{full?.ID}");
                        return;
                    }
                    Check(late ? "途中轉述：原任務搜尋普通彈時遇敵，當面聽令改送指定剛素箱" : "轉述：隔艙未送達，碰面後同一名跑腿聽令改單並裝入指定剛素箱",
                        apart && met && sent && changed && full != null && full == box && original.ItemToContain == full,
                        $"相隔 {apart}，碰面 {met}，轉述 {sent}，改單 {changed}，原任務取箱 #{original?.ItemToContain?.ID}，裝入 #{full?.ID}，預期 #{box?.ID}");
                    return;
                }
                After(0.25, "gunrelay", Sample);
            }
        }
    }
}
