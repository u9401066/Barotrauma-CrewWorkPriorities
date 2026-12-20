using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Finding them: fires, pressure, traps, turrets, places where somebody got hurt.</summary>
    internal static partial class Hazards
    {
        /// <summary>From the per-bot tick; looks once a second.</summary>
        public static void Update()
        {
            double now = Timing.TotalTime;
            if (now < nextScan || !Config.IsAuthority) { return; }
            nextScan = now + ScanInterval;
            hazards.Clear();
            if (!Settings.Enabled || !Config.Enabled)
            {
                remembered.Clear();
                return;
            }
            var crew = Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman && c.OnOurTeam()).ToList();
            var sites = new HashSet<Submarine>(crew.Select(c => c.Submarine).Where(WorldState.IsSite));
            remembered.RemoveAll(h => now > h.Until);
            if (Settings.Learn) { Learn(crew, now); }
            hazards.AddRange(remembered);
            // Our own sub: sources of radiation someone was caught by (Hazards.Aboard.cs).
            Aboard(crew, now);
            foreach (var hull in sites.Count == 0 ? Enumerable.Empty<Hull>() : Hull.HullList)
            {
                if (!sites.Contains(hull.Submarine)) { continue; }
                if (Settings.Fire && hull.FireSources.Count > 0) { hazards.Add(new Hazard { Key = $"fire{hull.ID}", Reason = "起火", Site = hull.Submarine, Hull = hull }); }
                if (Settings.Pressure && hull.LethalPressure > 0f)
                {
                    hazards.Add(new Hazard { Key = $"pressure{hull.ID}", Reason = "致命水壓", Site = hull.Submarine, Hull = hull, Lethal = true, For = c => !c.IsProtectedFromPressure });
                }
            }
            foreach (var site in sites)
            {
                var list = Items(site, now);
                if (Settings.Traps)
                {
                    foreach (var e in list.Emitters)
                    {
                        // In a cabinet or a bag only what works from in there (a fuel rod's Always effect did, through a wreck's safe).
                        if (e.Item.Removed || e.Item.Condition <= 0f || (e.Item.ParentInventory != null && !e.Anywhere) || !Live(e)) { continue; }
                        hazards.Add(new Hazard { Key = $"item{e.Item.ID}", Reason = $"{e.Item.Name}（{e.What}）", Site = site, Local = e.Item.WorldPosition - site.Position, Radius = e.Radius, Mild = e.Mild });
                    }
                }
                if (Settings.Turrets)
                {
                    foreach (var t in list.Turrets)
                    {
                        if (t.Item.Removed || t.Item.Condition <= 0f || !Armed(t, site)) { continue; }
                        hazards.Add(new Hazard
                        {
                            Key = $"turret{t.Item.ID}", Reason = $"會自動開火的{t.Item.Name}", Site = site, Local = t.Item.WorldPosition - site.Position,
                            Radius = Math.Min(t.AIRange, TurretRange), Sight = true, Lethal = true
                        });
                    }
                }
            }
            foreach (var hazard in hazards) { if (!hazard.Aboard) { CallOut(hazard, crew, now); } }
            if (called.Count > 256) { called.Clear(); }
            foreach (var c in waits.Keys.Where(c => c.Removed || c.IsDead || now - waits[c].Last > 60.0).ToList()) { waits.Remove(c); }
        }

        private static bool Live(Emitter e)
        {
            if (e.Component is Powered powered && powered.PowerConsumption > 0f && powered.MinVoltage > 0f && !powered.HasPower) { return false; }
            return e.Always || e.Component.IsActive;
        }

        /// <summary>Fires by itself at people: set to, or run by a thalamus or a hostile sub's AI; loaded and powered.</summary>
        private static bool Armed(Turret t, Submarine site)
        {
            bool ai = site.WreckAI is WreckAI wreck ? wreck.IsAlive : site.TurretAI != null;
            if (!(t.AutoOperate || ai) || !t.TargetHumans) { return false; }
            if (!ai && !t.HasPowerToShoot()) { return false; }
            return ai || t.GetLoadedProjectiles().Any();
        }

        private static SiteItems Items(Submarine site, double now)
        {
            if (!items.TryGetValue(site, out var list)) { items[site] = list = new SiteItems(); }
            // R20 instance: one site's item list
            if (now < list.Next) { return list; }
            list.Next = now + ListInterval;
            list.Emitters.Clear();
            list.Turrets.Clear();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Submarine != site) { continue; }
                foreach (var component in item.Components)
                {
                    if (component is Turret turret) { list.Turrets.Add(turret); }
                    if (component is TriggerComponent trigger)
                    {
                        if ((trigger.triggeredBy & LevelTrigger.TriggererType.Human) == 0 || Harm(trigger.statusEffects, out bool mildZone) is not string zone) { continue; }
                        list.Emitters.Add(new Emitter { Item = item, Component = component, Always = true, Radius = Math.Min(trigger.Radius, MaxRadius), What = zone, Mild = mildZone });
                    }
                    if (component.statusEffectLists == null) { continue; }
                    foreach (var pair in component.statusEffectLists)
                    {
                        if (pair.Key != ActionType.OnActive && pair.Key != ActionType.Always) { continue; }
                        var near = pair.Value.Where(e => e.HasTargetType(StatusEffect.TargetType.NearbyCharacters) && e.Range > 0f).ToList();
                        if (near.Count == 0 || Harm(near, out bool mild) is not string what) { continue; }
                        list.Emitters.Add(new Emitter
                        {
                            Item = item, Component = component, Always = pair.Key == ActionType.Always,
                            Radius = Math.Min(near.Max(e => e.Range), MaxRadius), What = what, Mild = mild,
                            Anywhere = pair.Key == ActionType.Always && near.All(e => !e.HasConditions)
                        });
                    }
                }
            }
            return list;
        }

        /// <summary>The worst affliction these give (one that costs vitality first), or null; mild when none of them costs any.</summary>
        private static string Harm(IEnumerable<StatusEffect> effects, out bool mild)
        {
            var bad = effects.SelectMany(e => e.Afflictions).Where(a => a?.Prefab != null && !a.Prefab.IsBuff && a.Strength > 0f).ToList();
            // Burns and radiation are never mild: Neurotrauma's radiation sickness takes no vitality itself, it destroys the organs.
            var worst = bad.FirstOrDefault(a => Hurts(a.Prefab) || Harms.Contains(a.Identifier)) ?? bad.FirstOrDefault();
            mild = worst != null && !Hurts(worst.Prefab) && !Harms.Contains(worst.Identifier);
            return worst?.Prefab.Name.Value;
        }

        /// <summary>Costs vitality itself, or causes something that does (a poison's hypoxia).</summary>
        private static bool Hurts(AfflictionPrefab prefab) =>
            prefab.Effects.Any(e => e.MaxVitalityDecrease > 0f ||
                (!e.StatusEffects.IsDefaultOrEmpty && e.StatusEffects.Any(s => s.Afflictions.Any(a => a?.Prefab != null && a.Prefab != prefab && a.Strength > 0f && a.Prefab.Effects.Any(x => x.MaxVitalityDecrease > 0f)))));

        /// <summary>Postfix of ElectricalDischarger.Discharge: what it reaches is kept clear of for a while.</summary>
        public static void DischargePostfix(ElectricalDischarger __instance)
        {
            try
            {
                var item = __instance.Item;
                if (!Settings.Enabled || !Settings.Traps || !Config.Enabled || !Config.IsAuthority || !WorldState.IsSite(item?.Submarine)) { return; }
                // Right after a discharge it's been through the power check: it really fired.
                if (__instance.timer <= 0f) { return; }
                Remember(new Hazard
                {
                    Key = $"coil{item.ID}", Reason = $"會放電的{item.Name}", Site = item.Submarine, Local = item.WorldPosition - item.Submarine.Position,
                    Radius = Math.Min(__instance.Range, MaxRadius), Lethal = true
                });
            }
            catch (Exception e) { ModLog.Error("Hazards.Discharge", e); }
        }

        private static void Remember(Hazard hazard)
        {
            hazard.Until = Timing.TotalTime + Settings.Memory;
            remembered.RemoveAll(h => h.Key == hazard.Key);
            remembered.Add(hazard);
        }

        /// <summary>Someone's burns or radiation went up with no enemy near and no fire: something there does it.</summary>
        private static void Learn(List<Character> crew, double now)
        {
            foreach (var c in crew)
            {
                if (!WorldState.IsSite(c.Submarine))
                {
                    wounds.Remove(c);
                    continue;
                }
                if (!wounds.TryGetValue(c, out var before)) { wounds[c] = before = new Dictionary<Identifier, float>(); }
                foreach (var id in Harms)
                {
                    float strength = c.CharacterHealth.GetAllAfflictions().Where(a => a.Identifier == id).Sum(a => a.Strength);
                    float rise = before.TryGetValue(id, out float old) ? strength - old : 0f;
                    before[id] = strength;
                    if (rise < LearnedStep || c.CurrentHull?.FireSources.Count > 0 || RearAid.EnemyNear(c)) { continue; }
                    if (hazards.Concat(remembered).Any(h => h.Covers(c.WorldPosition, c.CurrentHull))) { continue; }
                    Remember(new Hazard
                    {
                        Key = $"learned{c.CurrentHull?.ID}_{id}", Reason = $"不明的危險（{AfflictionPrefab.Prefabs[id].Name.Value}）", Site = c.Submarine,
                        Local = c.WorldPosition - c.Submarine.Position, Radius = LearnedRadius
                    });
                    Log.Line($"[CWP 危害] {c.Name} 在 {Storage.HullName(c.CurrentHull)} 受傷（{id} +{rise:0.#}，附近沒有敵人）→ 這裡 {LearnedRadius / 100f:0} 公尺內 {Settings.Memory:0} 秒不靠近", Color.Orange);
                }
            }
        }

        /// <summary>The bot nearest to it says what is there (each once a minute).</summary>
        private static void CallOut(Hazard hazard, List<Character> crew, double now)
        {
            if (called.TryGetValue(hazard.Key, out double last) && now - last < CallInterval) { return; }
            Vector2 at = hazard.World;
            var bot = crew.Where(c => Config.IsManagedBot(c) && !c.IsIncapacitated && c.Submarine == hazard.Site && (hazard.For == null || hazard.For(c)) &&
                    Vector2.DistanceSquared(c.WorldPosition, at) < CallRange * CallRange && Seen(hazard, c))
                .OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, at)).FirstOrDefault();
            if (bot == null) { return; }
            if (!called.ContainsKey(hazard.Key)) { found++; }
            called[hazard.Key] = now;
            string place = Storage.HullName(hazard.Hull ?? Hull.FindHull(at, null, useWorldCoordinates: true));
            Log.Line($"[CWP 危害] {bot.Name} 發現 {place} {hazard.Reason}（{Vector2.Distance(bot.WorldPosition, at) / 100f:0} 公尺）", Color.Orange);
            Speech.Say(bot, Talk.Alert, Topic.Escort, hazard.Mild ? $"注意，{place}有{hazard.Reason}，別待太久。" : $"小心！{place}有{hazard.Reason}，別靠近！", $"cwphazard{hazard.Key}", 60f, crew: true, fresh: true);
        }

        private static bool Seen(Hazard hazard, Character bot)
        {
            if (hazard.Hull != null)
            {
                return bot.CurrentHull == hazard.Hull || bot.CurrentHull?.ConnectedGaps.Any(g => g.Open > 0.1f && g.linkedTo.Contains(hazard.Hull)) == true;
            }
            return Submarine.PickBody(bot.SimPosition, ConvertUnits.ToSimUnits(hazard.Local), collisionCategory: Physics.CollisionWall) == null;
        }
    }
}
