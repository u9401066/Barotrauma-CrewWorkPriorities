using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Walk a real docking connection. No follower teleport, forced door, clearance or test path.</summary>
    internal static partial class DevTest
    {
        private static void StationWalk(string[] parts)
        {
            var game = GameMain.GameSession;
            var boat = Submarine.MainSub;
            if (game?.GameMode?.Preset is not GameModePreset mode || mode.Identifier != "sandbox" || boat == null ||
                !Config.IsAuthority || Character.CharacterList.Any(c => c.IsPlayer))
            {
                Log("stationwalk 只用於沒有真人在場的沙盒測試");
                return;
            }
            var site = Submarine.Loaded.FirstOrDefault(s => s.Info?.Type == SubmarineType.Outpost);
            if (site == null || !game.Missions.Any(m => m is AbandonedOutpostMission a && a.submarineType == SubmarineType.Outpost))
            {
                Log("stationwalk 找不到當局任務站");
                return;
            }
            var hands = ManagedBots().Where(c => c.CurrentHull?.Submarine == boat && !c.IsIncapacitated).ToList();
            var dock = DockingPort.List.FirstOrDefault(p => p.Item.Submarine == site && p.DockingTarget?.Item.Submarine == boat);
            if (!site.IsConnectedTo(boat) || dock == null || hands.Count < 5 || Escort.Settings.Outposts ||
                !WorldState.IsFriendlyOutpost(site) || HomeScope.IsHome(site))
            {
                Log($"stationwalk 需關閉平常進站、對接友站與五人｜船員 {hands.Count}｜站 {site?.ID}｜橋 {dock != null}｜友站 {WorldState.IsFriendlyOutpost(site)}");
                return;
            }
            var start = dock.Item.WorldPosition;
            var goal = WayPoint.WayPointList.Where(w => w.Submarine == site && w.CurrentHull?.Submarine == site &&
                w.CurrentHull.WaterPercentage < 5 && w.CurrentHull.OxygenPercentage > 55 && w.CurrentHull.LethalPressure <= 0 &&
                w.CurrentHull.Rect.Width >= 600 && w.Ladders == null && w.ConnectedDoor == null &&
                w.SpawnType == SpawnType.Path && w.linkedTo.Count >= 2)
                .OrderBy(w => Math.Abs(Vector2.Distance(w.WorldPosition, start) - 1250f)).FirstOrDefault();
            if (goal == null) { Log("stationwalk 找不到可用的乾艙路點"); return; }

            var medic = hands.FirstOrDefault(WorldState.IsCaregiver) ?? hands.Last();
            var leader = hands.First(c => c != medic);
            var party = hands.Where(c => c != leader && c != medic).Take(3).Append(medic).ToList();
            var home = leader.WorldPosition;
            var reached = new HashSet<Character>();
            var entered = new HashSet<Character>();
            var fought = new HashSet<Character>();
            var bedside = new HashSet<Character>();
            bool lostCare = false;
            bool checkedOffer = false;
            bool mission = false, together = false, leaderLeft = false, medicSeen = false;
            Character enemy = null;
            bool injured = false, falseReturn = false, recalled = false;
            var first = new Dictionary<Character, int>();
            Freeze(leader);
            foreach (var c in party)
            {
                void Supply(string id, int count)
                {
                    if (!Prefab(id, out var item)) { return; }
                    for (int i = c.Inventory.FindAllItems(x => x.Prefab == item, recursive: true).Count(); i < count; i++)
                    {
                        Entity.Spawner.AddItemToSpawnQueue(item, c.Inventory);
                    }
                }
                if (c == medic) { Supply("antibleeding1", 3); Supply("antidama1", 2); }
                else if (Prefab("smg", out var gun) && Prefab("smgmagazine", out var mag))
                {
                    Entity.Spawner.AddItemToSpawnQueue(gun, c.Inventory, onSpawned: item => Entity.Spawner.AddItemToSpawnQueue(mag, item.OwnInventory));
                }
            }
            Log($"stationwalk 起點船 #{boat.ID} → 站 #{site.ID} {Storage.HullName(goal.CurrentHull)}，距接點 {Vector2.Distance(goal.WorldPosition, start) / 100:0.0} 公尺｜領隊 {leader.Name}｜救護 {medic.Name}");
            After(2, "stationwalk order", () =>
            {
                foreach (var c in party)
                {
                    c.SetOrder(EscortOrder(Escort.OrderId, c == medic ? "medic" : "guard", leader), isNewOrder: true, speak: false);
                }
            });
            After(5, "stationwalk enter", () => leader.TeleportTo(goal.WorldPosition));
            for (int t = 6; t <= 155; t++)
            {
                int at = t;
                After(t, "stationwalk check", () =>
                {
                    if (at == 30 || at == 75 || at == 150)
                    {
                        Log($"stationwalk goals +{at} " + BoardConsole.Command($"goals sortie {leader.ID}"));
                        Log($"stationwalk care +{at} " + BoardConsole.Command("goals care"));
                    }
                    bool active = !leader.Removed && !leader.IsDead;
                    bool there = active && leader.CurrentHull?.Submarine == site;
                    if (!there && !recalled) { leaderLeft = true; }
                    int close = 0;
                    foreach (var c in party)
                    {
                        if (c.Removed || c.IsDead) { continue; }
                        var order = Escort.Of(c);
                        if (there && !recalled && (order == null || order.Returning || order.OnStandby)) { falseReturn = true; }
                        if (c.CurrentHull?.Submarine == site)
                        {
                            if (entered.Add(c)) { first[c] = at; }
                            if (there && Vector2.Distance(c.WorldPosition, leader.WorldPosition) <= 750f && c.CanSeeTarget(leader))
                            {
                                close++;
                                reached.Add(c);
                            }
                            var manager = (c.AIController as HumanAIController)?.ObjectiveManager;
                            if (enemy != null && manager?.CurrentObjective is AIObjectiveCombat combat && combat.Enemy == enemy) { fought.Add(c); }
                            if (injured && there && order?.Treating == leader && Casualty.Bedside(leader) == c)
                            {
                                if (bedside.Add(c)) { Log($"stationwalk 派工板認得 {c.Name} 正在救護 {leader.Name}"); }
                                if (c == medic && !medicSeen)
                                {
                                    medicSeen = true;
                                    WorkOffer Old(WorkKey key) => new WorkOffer(key, "測試", "stationwalk", 400f, 1f, 0, WorkClass.Life);
                                    checkedOffer = OpenWork.ReadOnlyNow(Old(Patients.TreatKey(leader))) &&
                                        !OpenWork.ReadOnlyNow(Old(Patients.TreatKey(c))) && !OpenWork.ReadOnlyNow(Old(Resuscitation.HelpKey(leader)));
                                    Log($"stationwalk 先發布後接手，僅主救免重派 {checkedOffer}");
                                }
                            }
                        }
                    }
                    if (close == party.Count && !recalled) { together = true; }
                    if (injured && medicSeen && there && leader.Bleeding > 10f && Casualty.Bedside(leader) == null)
                    {
                        if (!lostCare) { Log($"stationwalk 重傷交接中斷，出血 {leader.Bleeding:0.0}"); }
                        lostCare = true;
                    }
                    int aboard = party.Count(c => !c.Removed && !c.IsDead && c.CurrentHull?.Submarine == boat);
                    if (at == 7 || at % 10 == 0 || at == 155)
                    {
                        Log($"stationwalk +{at}s｜領隊 {(there ? "站內" : "離站")}｜進站 {entered.Count}/4｜曾接近 {reached.Count}/4｜當下會合 {close}/4｜在船 {aboard}/4｜誤返 {falseReturn}｜接敵 {fought.Count}｜救護 {bedside.Count}｜出血 {leader.Bleeding:0.0}");
                        if (at == 7 || at == 30 || at == 70 || at == 100 || at == 155)
                        {
                            foreach (var c in party.Where(c => !c.Removed && !c.IsDead))
                            {
                                Log($"stationwalk #{c.ID} {Escort.Of(c)?.TeamProgress()} {Doing(c)} {Storage.HullName(c.CurrentHull)}｜{PathInfo(c)}");
                            }
                        }
                    }
                    if (at == 7)
                    {
                        mission = there && WorldState.IsFriendlyOutpost(site) && !Escort.IsAway(leader) && Escort.MissionStation(leader, false) == site;
                        Log($"stationwalk 友站 {WorldState.IsFriendlyOutpost(site)}｜一般出勤 {Escort.IsAway(leader)}｜任務站 {Escort.MissionStation(leader, false) == site}");
                    }
                    if (at == 50 && close == 4 && there && parts.Contains("combat"))
                    {
                        var room = leader.CurrentHull;
                        float sign = leader.WorldPosition.X <= room.WorldPosition.X ? 1f : -1f;
                        Entity.Spawner.AddCharacterToSpawnQueue("mudraptor".ToIdentifier(), room.WorldPosition + new Vector2(sign * 210f, 0), c =>
                        {
                            c.Params.DisableDistance = float.MaxValue;
                            c.Enabled = true;
                            enemy = c;
                        });
                    }
                    bool combatOk = !parts.Contains("combat") || enemy != null && enemy.IsDead && party.Where(c => c != medic).All(fought.Contains);
                    if (at == 72 && there && together && parts.Contains("care") && (enemy == null || enemy.IsDead || enemy.Removed))
                    {
                        injured = true;
                        Hurt(leader, "bleeding", 32f);
                        Hurt(leader, "lacerations", 28f);
                        Log($"stationwalk 傷情 {Hurt(leader)}");
                    }
                    if (at == 110 && active)
                    {
                        recalled = true;
                        leader.TeleportTo(home);
                    }
                    if (at != 155) { return; }
                    if (active) { leader.AIController.Enabled = true; }
                    bool careOk = !parts.Contains("care") || injured && medicSeen && checkedOffer && !lostCare && leader.Bleeding <= 0f;
                    bool homeOk = recalled && active && leader.CurrentHull?.Submarine == boat && aboard == 4;
                    bool ok = mission && !leaderLeft && together && !falseReturn && combatOk && careOk && homeOk;
                    Log($"stationwalk 驗收 {(ok ? "通過" : "未通過")}｜任務 {mission}｜同時會合 {together}｜戰鬥 {combatOk}｜救護 {careOk}｜歸隊 {homeOk}");
                    Log($"stationwalk 結束｜首度過門 {string.Join("、", first.Select(p => $"{p.Key.Name} +{p.Value}s"))}｜戰鬥 {string.Join("、", fought.Select(c => c.Name))}｜派工救護 {string.Join("、", bedside.Select(c => c.Name))}｜實際用藥須查急救紀錄");
                });
            }
        }
    }
}
