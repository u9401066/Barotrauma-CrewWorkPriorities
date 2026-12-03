using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Scenarios with trouble aboard: wounds, fuel, fire, monsters, and the departure check.</summary>
    internal static partial class DevTest
    {
        /// <summary>A bot bleeding hard at about 20% in the middle of its work: it should drop the work and go to the medic.</summary>
        private static void WoundedScenario(string[] parts)
        {
            var bot = ManagedBots().FirstOrDefault(c => !c.IsMedic);
            var medic = ManagedBots().FirstOrDefault(c => c.IsMedic) ?? ManagedBots().FirstOrDefault(c => c != bot);
            if (bot == null || medic == null || !AfflictionPrefab.Prefabs.TryGet("bleeding".ToIdentifier(), out AfflictionPrefab bleeding) ||
                !AfflictionPrefab.Prefabs.TryGet("lacerations".ToIdentifier(), out AfflictionPrefab cuts)) { Log("要兩個 bot", Color.Orange); return; }
            var torso = bot.AnimController.GetLimb(LimbType.Torso);
            bot.CharacterHealth.ApplyAffliction(torso, cuts.Instantiate(60f));
            bot.CharacterHealth.ApplyAffliction(torso, bleeding.Instantiate(25f));
            Log($"情境 wounded：{bot.Name}（{bot.Info?.Job?.Prefab.Identifier}）撕裂傷 60、出血 25，生命 {AIObjectiveRescueAll.GetVitalityFactor(bot):0}%；醫護 {medic.Name}");
            for (int t = 5; t <= 90; t += 5)
            {
                int sec = t;
                After(t, "wounded watch", () =>
                {
                    var m = ((HumanAIController)bot.AIController).ObjectiveManager;
                    var mm = ((HumanAIController)medic.AIController).ObjectiveManager;
                    Log($"情境 wounded +{sec}s：{bot.Name} 生命 {AIObjectiveRescueAll.GetVitalityFactor(bot):0}% 出血 {bot.Bleeding:0} @{Storage.HullName(bot.CurrentHull)} 做 {m.CurrentObjective?.Identifier.Value ?? "無"} p={m.CurrentObjective?.Priority:0}" +
                        $"｜{medic.Name} @{Storage.HullName(medic.CurrentHull)} 做 {mm.CurrentObjective?.Identifier.Value ?? "無"}（治療 {MedicDuty.RescueTarget((HumanAIController)medic.AIController)?.Name ?? "無"}）" +
                        $"，相距 {Vector2.Distance(bot.WorldPosition, medic.WorldPosition) / 100f:0} 公尺｜{Casualty.Summary()}");
                });
            }
        }

        /// <summary>
        /// fuel same: one uranium rod at 6%, uranium spares -&gt; swapped one for one.
        /// fuel heavy: the only spares are fulgurium (150) -&gt; swapped, the fission rate follows.
        /// fuel double: two extra uranium rods put in next to the worn one (what 2.11.0 did) -&gt; one comes out again.
        /// fuel keep: a worn rod next to a good thorium one -&gt; not replaced.
        /// </summary>
        private static void FuelScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            string mode = parts.Length > 2 ? parts[2] : "same";
            var reactorItem = Item.ItemList.FirstOrDefault(i => !i.Removed && i.Submarine == Submarine.MainSub && i.GetComponent<Reactor>() != null && !i.NonInteractable);
            var container = reactorItem?.GetComponent<ItemContainer>();
            if (container == null || !Prefab("fuelrod", out var uranium) || !Prefab("fulguriumfuelrod", out var fulgurium) || !Prefab("thoriumfuelrod", out var thorium)) { Log("主潛艇沒有反應爐或燃料棒", Color.Orange); return; }
            var reactor = reactorItem.GetComponent<Reactor>();
            // Vanilla's own full restart, so the test starts from a steady reactor.
            foreach (var rod in container.Inventory.AllItems.ToList()) { spawner.AddItemToRemoveQueue(rod); }
            foreach (var rod in Item.ItemList.Where(i => i.HasTag(ReactorFuel.FuelTag) && i.Container != reactorItem && WorldState.IsCrewSub(i.Submarine)).ToList()) { spawner.AddItemToRemoveQueue(rod); }
            After(2, "fuel rods in", () =>
            {
                spawner.AddItemToSpawnQueue(uranium, container.Inventory);
                reactor.PowerOn = true;
                reactor.AutoTemp = true;
            });
            double started = Timing.TotalTime;
            float maxTemp = 0f, minVoltage = 10f;
            int fires = 0, hot = 0;
            bool counting = false;
            After(40, "fuel start", () =>
            {
                var sparePrefab = mode == "heavy" ? fulgurium : uranium;
                for (int i = 0; i < 3; i++) { spawner.AddItemToSpawnQueue(sparePrefab, reactorItem.WorldPosition + new Vector2(-120f, 0f)); }
                if (mode == "keep") { spawner.AddItemToSpawnQueue(thorium, container.Inventory); }
                if (mode == "double") { for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(uranium, container.Inventory); } }
                After(1, "fuel wear", () =>
                {
                    var worn = container.Inventory.AllItems.FirstOrDefault(i => i.Prefab == uranium);
                    if (worn != null && mode != "double") { worn.Condition = worn.MaxCondition * 0.06f; }
                });
                counting = true;
                Log($"情境 fuel {mode}：開始（穩定運轉 {Timing.TotalTime - started:0} 秒後）：{ReactorFuel.Summary()}");
            });
            for (int sec = 1; sec <= 140; sec++)
            {
                int at = sec;
                After(at, "fuel watch", () =>
                {
                    if (counting)
                    {
                        maxTemp = Math.Max(maxTemp, reactor.Temperature);
                        if (ShipFacts.IsOverheating(reactor)) { hot++; }
                        fires = Math.Max(fires, Hull.HullList.Where(h => WorldState.IsCrewSub(h.Submarine)).Sum(h => h.FireSources.Count));
                        minVoltage = Math.Min(minVoltage, Item.ItemList.Where(i => i.Submarine == Submarine.MainSub).Select(i => i.GetComponent<OxygenGenerator>()).FirstOrDefault(o => o != null)?.Voltage ?? 10f);
                    }
                    if (at % 5 == 0 || (at >= 40 && at <= 60))
                    {
                        Log($"情境 fuel {mode} +{at - 40}s：溫度 {reactor.Temperature:0} 分裂 {reactor.FissionRate:0} 渦輪 {reactor.TurbineOutput:0} 燃料量 {ReactorFuel.Total(container):0}｜" +
                            string.Join("、", container.Inventory.AllItems.Select(i => $"{i.Name} {i.ConditionPercentage:0}%")));
                    }
                    if (at == 140) { Log($"情境 fuel {mode} 結果：最高溫度 {maxTemp:0}、過熱 {hot} 秒、起火 {fires} 處、最低電壓 {minVoltage:0.00}｜{ReactorFuel.Summary()}", fires > 0 || hot > 3 ? Color.Red : Color.LightGreen); }
                });
            }
        }

        /// <summary>
        /// A fire in a room with one bot: who is sent, who else goes for it, how long it burns. "fire off": the
        /// control (one is enough for a small fire, everyone who sees it may go). "mortal": nobody invulnerable, with
        /// vitality, burns and time in the flames measured (otherwise burns can't be seen at all).
        /// </summary>
        private static void FireScenario(string[] parts)
        {
            bool team = !parts.Skip(2).Contains("off");
            bool mortal = parts.Contains("mortal");
            var meter = new Meter { Net = false };
            var bots = ManagedBots().ToList();
            var room = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && !h.IsWetRoom && !Escort.IsExit(h) && h.FireSources.Count == 0 && h.Rect.Width > 250)
                .OrderBy(h => Math.Abs(bots.Count(c => c.CurrentHull == h) - 1)).ThenByDescending(h => h.Rect.Width).FirstOrDefault();
            if (room == null || bots.Count < 4) { Log("要有乾燥的房間和四個 bot", Color.Orange); return; }
            // Someone is there to see it.
            if (!bots.Any(c => c.CurrentHull == room)) { bots[0].TeleportTo(room.WorldPosition); }
            FireFighting.Settings.MinTeam = team ? 2 : 1;
            FireFighting.Settings.HoldBack = team;
            foreach (var c in bots) { c.GodMode = !mortal; }
            Log($"情境 fire（滅火班{(team ? "開" : "關")}{(mortal ? "、會受傷" : "")}）：{Storage.HullName(room)} 起火（裡面有 {bots.Count(c => c.CurrentHull == room)} 個 bot），船上能用的滅火器 {Extinguishers.Working()} 支");
            new FireSource(new Vector2(room.WorldRect.X + room.WorldRect.Width / 2f, room.WorldRect.Y - room.WorldRect.Height + 20f), room);
            var everWent = new HashSet<Character>();
            double outAt = -1;
            for (int t = 1; t <= 90; t++)
            {
                int sec = t;
                After(t, "fire watch", () =>
                {
                    if (mortal) { meter.Sample(1f); }
                    foreach (var c in bots)
                    {
                        if (((HumanAIController)c.AIController).ObjectiveManager.CurrentObjective is AIObjectiveExtinguishFires) { everWent.Add(c); }
                    }
                    if (outAt < 0 && room.FireSources.Count == 0 && !FireFighting.Active) { outAt = sec; }
                    if (sec % 10 == 0 && outAt < 0) { Log($"情境 fire +{sec}s：火 {room.FireSources.Sum(f => f.Size.X):0}px｜滅火班 {string.Join("、", bots.Where(FireFighting.IsAssigned).Select(c => c.Name))}｜去滅火的 {string.Join("、", bots.Where(c => ((HumanAIController)c.AIController).ObjectiveManager.CurrentObjective is AIObjectiveExtinguishFires).Select(c => c.Name))}"); }
                    if (sec == 90)
                    {
                        FireFighting.Settings.MinTeam = 2;
                        FireFighting.Settings.HoldBack = true;
                        foreach (var c in bots) { c.GodMode = false; }
                        Log($"情境 fire 結果（滅火班{(team ? "開" : "關")}）：{(outAt < 0 ? "90 秒還沒滅" : $"{outAt:0} 秒滅掉")}，跑去滅火的共 {everWent.Count} 人（{string.Join("、", everWent.Select(c => c.Name))}）｜{Extinguishers.Summary()}" +
                            (mortal ? $"｜{meter.Text()}" : ""), outAt < 0 || (mortal && (meter.MinVitality < 80f || meter.Overstay > 0.5f)) ? Color.Orange : Color.LightGreen);
                    }
                });
            }
        }

        /// <summary>The departure check as it is, with an open hatch to the sea and a wounded crewmate.</summary>
        private static void CheckScenario(string[] parts)
        {
            var hatch = Door.DoorList.FirstOrDefault(d => d?.Item != null && d.Item.Submarine == Submarine.MainSub && d.IsHorizontal && Doorways.IsWayOut(d) && !d.IsOpen);
            var hurt = ManagedBots().LastOrDefault();
            if (hatch == null || hurt == null) { Log("要有通海的艙口和一個 bot", Color.Orange); return; }
            Log("情境 check：先照現況檢查一次");
            Departure.Run(false, Timing.TotalTime);
            hatch.TrySetState(true, isNetworkMessage: false, sendNetworkMessage: true);
            hurt.CharacterHealth.ApplyAffliction(hurt.AnimController.MainLimb, AfflictionPrefab.Prefabs["lacerations".ToIdentifier()].Instantiate(50f));
            After(2, "check run", () =>
            {
                Log($"情境 check：打開 {Doorways.Label(hatch)}，{hurt.Name} 受傷（{hurt.HealthPercentage:0}%）");
                Departure.Run(false, Timing.TotalTime);
            });
            for (int t = 5; t <= 60; t += 5)
            {
                int sec = t;
                After(2 + t, "check watch", () => { if (hatch.IsOpen || sec % 20 == 0) { Log($"情境 check +{sec}s：{Doorways.Label(hatch)} {(hatch.IsOpen ? "還開著" : "關上了")}｜{Doorways.Summary()}"); } });
            }
        }

        /// <summary>A boss right of the sub, idle (no clients): known through the periscopes, it should start the boss fight.</summary>
        private static void BossScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var sub = Submarine.MainSub;
            string species = parts.Length > 2 ? parts[2] : "moloch";
            float radius = Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 1500f;
            var pos = sub.WorldPosition + new Vector2(radius, 0f);
            spawner.AddCharacterToSpawnQueue(species.ToIdentifier(), pos, c => Log($"情境 boss：{c.DisplayName}（戰力 {c.Params.AI?.CombatStrength ?? 0:0}、生命 {c.MaxVitality:0}，BOSS={Gunnery.IsBoss(c)}）出現在 {(c.WorldPosition - sub.WorldPosition) / 100f}"));
            Log($"情境 boss：在船右方 {radius / 100f:0} 公尺放一隻 {species}");
            for (int sec = 5; sec <= 90; sec += 5)
            {
                int at = sec;
                After(at, "boss watch", () =>
                {
                    var bots = ManagedBots().ToList();
                    int suited = bots.Count(c => HumanAIController.HasDivingSuit(c));
                    Log($"情境 boss +{at}s：BOSS 戰={Gunnery.BossActive}（{Gunnery.Boss?.DisplayName ?? "無"}）穿潛水衣={DamageControl.SuitUp}，{suited}/{bots.Count} 人穿著｜{Gunnery.Summary()}");
                });
            }
        }

        /// <summary>The medic with no medicine on them and a crewmate bleeding: someone should bring the medic some.</summary>
        private static void MedicScenario(string[] parts)
        {
            var medic = ManagedBots().FirstOrDefault(c => c.IsMedic);
            var bot = ManagedBots().FirstOrDefault(c => c != medic);
            if (medic == null || bot == null || !AfflictionPrefab.Prefabs.TryGet("bleeding".ToIdentifier(), out AfflictionPrefab bleed) ||
                !AfflictionPrefab.Prefabs.TryGet("lacerations".ToIdentifier(), out AfflictionPrefab cut)) { Log("要醫師和另一個 bot", Color.Orange); return; }
            var medicine = medic.Inventory.FindAllItems(i => ItemCatalog.Of(i)?.IsMedicine == true, recursive: true).ToList();
            foreach (var m in medicine) { Entity.Spawner.AddItemToRemoveQueue(m); }
            var torso = bot.AnimController.GetLimb(LimbType.Torso);
            bot.CharacterHealth.ApplyAffliction(torso, cut.Instantiate(25f));
            bot.CharacterHealth.ApplyAffliction(torso, bleed.Instantiate(10f));
            Log($"情境 medic：拿走 {medic.Name} 身上的 {medicine.Count} 件藥；{bot.Name} 撕裂傷 25、出血 10");
            for (int sec = 5; sec <= 90; sec += 5)
            {
                int at = sec;
                After(at, "medic watch", () =>
                {
                    var mm = ((HumanAIController)medic.AIController).ObjectiveManager;
                    int carried = medic.Inventory.FindAllItems(i => ItemCatalog.Of(i)?.IsMedicine == true, recursive: true).Count();
                    Log($"情境 medic +{at}s：{medic.Name} 身上的藥 {carried} 件，做 {mm.CurrentObjective?.Identifier.Value ?? "無"}｜{bot.Name} 生命 {AIObjectiveRescueAll.GetVitalityFactor(bot):0}% 出血 {bot.Bleeding:0}｜{Teamwork.Summary()}");
                });
            }
        }

        /// <summary>Monsters on every side of an undamaged sub: the crew should man the turrets that face them.</summary>
        private static void BattleScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var sub = Submarine.MainSub;
            string species = parts.Length > 2 ? parts[2] : "crawler";
            int count = parts.Length > 3 && int.TryParse(parts[3], out int n) ? n : 4;
            var center = sub.WorldPosition;
            var dirs = new[] { new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f), new Vector2(0.7f, 0.7f), new Vector2(-0.7f, -0.7f) };
            float radius = Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 1500f;
            for (int i = 0; i < count; i++)
            {
                Vector2 pos = center + dirs[i % dirs.Length] * radius;
                spawner.AddCharacterToSpawnQueue(species.ToIdentifier(), pos, c => Log($"情境 battle：{c.DisplayName} 出現在 {(c.WorldPosition - center) / 100f}"));
            }
            Log($"情境 battle：在船的四周放 {count} 隻 {species}（離中心 {radius / 100f:0} 公尺）");
            for (int t = 5; t <= 120; t += 5)
            {
                int at = t;
                After(t, "battle watch", () => Log($"情境 battle +{at}s：戰鬥中={WorldState.InCombat}｜{Gunnery.Summary()}" + (at % 30 == 0 ? $"｜{Speech.Summary()}" : "")));
            }
        }
    }
}
