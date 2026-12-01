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
    /// 環境危害: what hurts in wrecks, ruins, beacon stations and hostile outposts. An escort in a suit with air stays
    /// with its leader whatever the room (vanilla's followers do too), so it followed through fires, and traps are items
    /// nobody looked at. Once a second the sites someone of ours is in are looked through for
    /// - rooms on fire, and rooms with lethal pressure for whoever's suit isn't rated for it;
    /// - items whose effect is hurting everyone near them right now (gas vents, anomalies, acid; modded ones too: found
    ///   by what they do, not by name), coils that have discharged lately, automatic turrets that can fire;
    /// - places where someone got burned or irradiated with no enemy around.
    /// Ways through them cost more, so bots go round; with no way round they stop at the edge and say what is there
    /// (<see cref="HoldsBack"/>); a bot in one gets out first (<see cref="SafeSpot"/>).
    /// </summary>
    internal static class Hazards
    {
        /// <summary>&lt;Hazards&gt;: what escorts and other bots keep out of in wrecks, ruins, beacon stations…</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Fire = true;
            public static bool Pressure = true;
            public static bool Traps = true;
            public static bool Turrets = true;
            public static bool Learn = true;
            /// <summary>Seconds a place where something hurt someone (or a coil discharged) is kept clear of.</summary>
            public static float Memory = 60f;
            /// <summary>Not deeper than the suit takes, less this (metres).</summary>
            public static float DepthMargin = 50f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Fire = r.Bool("fire", true);
                Pressure = r.Bool("pressure", true);
                Traps = r.Bool("traps", true);
                Turrets = r.Bool("turrets", true);
                Learn = r.Bool("learn", true);
                Memory = r.Float("memory", 60f, 5f, 600f);
                DepthMargin = r.Float("depthmargin", 50f, 0f, 500f);
            }
        }

        private const double ScanInterval = 1.0;
        private const double ListInterval = 10.0;
        private const double CallInterval = 60.0;
        private const float CallRange = 1500f;
        private const float WayCost = 4000f;
        private const float MildCost = 200f;
        /// <summary>The place to get out to is this far from the edge of a hazard (vanilla stops about a metre short).</summary>
        private const float SafeMargin = 250f;
        private const float MaxRadius = 1000f;
        private const float TurretRange = 2500f;
        private const float LearnedRadius = 300f;
        private const float LearnedStep = 1.5f;
        /// <summary>Not following anyone (out of a wreck, say) and waiting at the edge this long: through it, unless it kills.</summary>
        private const double WaitLimit = 25.0;
        private const double PassTime = 15.0;

        internal sealed class Hazard
        {
            public string Key;
            public string Reason;
            public Submarine Site;
            /// <summary>The whole room; null: everything within <see cref="Radius"/>.</summary>
            public Hull Hull;
            public Vector2 Local;
            public float Radius;
            /// <summary>Only for these (null: everyone).</summary>
            public Func<Character, bool> For;
            /// <summary>Only what it can see (a turret).</summary>
            public bool Sight;
            /// <summary>Kills within seconds: never through it.</summary>
            public bool Lethal;
            /// <summary>Unpleasant, but costs no vitality (nausea, psychosis): told, and gone round if it's cheap, not stopped for.</summary>
            public bool Mild;
            public double Until;

            public Vector2 World => Hull?.WorldPosition ?? Local + (Site?.Position ?? Vector2.Zero);

            public bool Covers(Vector2 world, Hull hull)
            {
                if (Hull != null) { return hull == Hull; }
                if (Vector2.DistanceSquared(World, world) > Radius * Radius) { return false; }
                return !Sight || Submarine.PickBody(ConvertUnits.ToSimUnits(Local), ConvertUnits.ToSimUnits(world - (Site?.Position ?? Vector2.Zero)), collisionCategory: Physics.CollisionWall) == null;
            }
        }

        private sealed class Emitter
        {
            public Item Item;
            public ItemComponent Component;
            public bool Always;
            public float Radius;
            public string What;
            public bool Mild;
        }

        private sealed class SiteItems
        {
            public double Next;
            public readonly List<Emitter> Emitters = new List<Emitter>();
            public readonly List<Turret> Turrets = new List<Turret>();
        }

        private sealed class Wait
        {
            public string Key;
            public double Since;
            public double Last;
            public double PassUntil;
        }

        private static readonly List<Hazard> hazards = new List<Hazard>();
        /// <summary>Remembered for a while: coils and places that hurt someone.</summary>
        private static readonly List<Hazard> remembered = new List<Hazard>();
        private static readonly Dictionary<Submarine, SiteItems> items = new Dictionary<Submarine, SiteItems>();
        private static readonly Dictionary<Character, Wait> waits = new Dictionary<Character, Wait>();
        private static readonly Dictionary<Character, Dictionary<Identifier, float>> wounds = new Dictionary<Character, Dictionary<Identifier, float>>();
        private static readonly Dictionary<string, double> called = new Dictionary<string, double>();
        private static readonly Dictionary<Character, double> depthCalled = new Dictionary<Character, double>();
        private static readonly Identifier[] Harms = { "burn".ToIdentifier(), "acidburn".ToIdentifier(), "radiationsickness".ToIdentifier() };
        private static double nextScan;
        private static int found, holds, escapes;

        public static void Reset()
        {
            hazards.Clear();
            remembered.Clear();
            items.Clear();
            waits.Clear();
            wounds.Clear();
            called.Clear();
            depthCalled.Clear();
            nextScan = 0.0;
            found = holds = escapes = 0;
        }

        public static string Summary() => !Settings.Enabled ? "環境危害：關閉" :
            $"環境危害：目前 {hazards.Count} 處{(hazards.Count > 0 ? $"（{string.Join("、", hazards.Select(h => h.Reason).Distinct().Take(4))}）" : "")}｜發現 {found} 處、停在邊緣 {holds} 次、退出來 {escapes} 次";

        internal static bool Any => hazards.Count > 0;

        // ---------------------------------------------------------------- finding them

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
            var crew = Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman && c.IsOnPlayerTeam).ToList();
            var sites = new HashSet<Submarine>(crew.Select(c => c.Submarine).Where(WorldState.IsSite));
            remembered.RemoveAll(h => now > h.Until);
            if (Settings.Learn) { Learn(crew, now); }
            hazards.AddRange(remembered);
            if (sites.Count == 0) { return; }
            foreach (var hull in Hull.HullList)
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
                        if (e.Item.Removed || e.Item.Condition <= 0f || e.Item.ParentInventory != null || !Live(e)) { continue; }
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
            foreach (var hazard in hazards) { CallOut(hazard, crew, now); }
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
                            Radius = Math.Min(near.Max(e => e.Range), MaxRadius), What = what, Mild = mild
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
            var worst = bad.FirstOrDefault(a => Hurts(a.Prefab)) ?? bad.FirstOrDefault();
            mild = worst != null && !Hurts(worst.Prefab);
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
            catch (Exception e) { Patches.Log("Hazards.Discharge", e); }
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
                    DebugConsole.NewMessage($"[CWP 危害] {c.Name} 在 {Storage.HullName(c.CurrentHull)} 受傷（{id} +{rise:0.#}，附近沒有敵人）→ 這裡 {LearnedRadius / 100f:0} 公尺內 {Settings.Memory:0} 秒不靠近", Color.Orange);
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
            DebugConsole.NewMessage($"[CWP 危害] {bot.Name} 發現 {place} {hazard.Reason}（{Vector2.Distance(bot.WorldPosition, at) / 100f:0} 公尺）", Color.Orange);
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

        // ---------------------------------------------------------------- keeping out

        /// <summary>The hazard at a place, for this character (null: none, or only a mild one).</summary>
        internal static Hazard At(Character c, Vector2 world, Hull hull)
        {
            if (hazards.Count == 0) { return null; }
            foreach (var h in hazards)
            {
                if (!h.Mild && (h.For == null || h.For(c)) && h.Covers(world, hull)) { return h; }
            }
            return null;
        }

        private static bool Mildly(Vector2 world, Hull hull)
        {
            foreach (var h in hazards) { if (h.Mild && h.Covers(world, hull)) { return true; } }
            return false;
        }

        internal static Hazard At(Character c) => At(c, c.WorldPosition, c.CurrentHull);

        /// <summary>What the stretch between two path nodes costs more (into a hazard; moving on inside one only a little).</summary>
        internal static float Cost(Character c, WayPoint from, WayPoint to)
        {
            if (hazards.Count == 0 || to?.Submarine == null || c == null || !c.IsBot || !c.IsOnPlayerTeam) { return 0f; }
            if (!hazards.Any(h => h.Site == to.Submarine)) { return 0f; }
            var ahead = At(c, to.WorldPosition, to.CurrentHull);
            // A few metres' detour, not the long way round.
            if (ahead == null) { return Mildly(to.WorldPosition, to.CurrentHull) ? MildCost : 0f; }
            return from != null && At(c, from.WorldPosition, from.CurrentHull) == ahead ? WayCost / 20f : WayCost;
        }

        /// <summary>
        /// Its next steps go into a hazard: stops where it is. Following someone it waits as long as it takes; on its own
        /// way (out of there, to a patient) it goes through after a while unless that kills. With little air left it goes.
        /// </summary>
        internal static bool HoldsBack(AIObjectiveGoTo goTo, Character bot)
        {
            if (!Settings.Enabled) { return false; }
            if (TooDeep(goTo, bot)) { return true; }
            if (hazards.Count == 0 || bot.AIController is not HumanAIController ai) { return false; }
            var path = ai.PathSteering?.CurrentPath;
            if (ai.SteeringManager != ai.PathSteering || path == null || path.Unreachable || path.Finished || path.CurrentNode == null) { return false; }
            // Already in it: getting out is another matter.
            if (At(bot) != null) { return false; }
            Hazard ahead = null;
            foreach (var node in new[] { path.CurrentNode, path.NextNode })
            {
                if (node == null || Vector2.DistanceSquared(node.WorldPosition, bot.WorldPosition) > 500f * 500f) { continue; }
                ahead ??= At(bot, node.WorldPosition, node.CurrentHull);
            }
            return ahead != null && Stop(goTo, bot, ahead);
        }

        /// <summary>The same for a place it is steered to (along someone's route).</summary>
        internal static bool HoldsBack(AIObjectiveGoTo goTo, Character bot, Vector2 place)
        {
            if (!Settings.Enabled || hazards.Count == 0 || At(bot) != null) { return false; }
            // Everything on the next stretch, not only where it ends: one swam straight through the middle.
            Vector2 from = bot.WorldPosition, way = place - from;
            float length = Math.Min(way.Length(), StretchAhead);
            if (length < 1f) { return false; }
            way.Normalize();
            for (float d = Math.Min(StretchStep, length); d <= length; d += StretchStep)
            {
                Vector2 at = from + way * d;
                if (At(bot, at, Hull.FindHull(at, bot.CurrentHull, useWorldCoordinates: true)) is Hazard ahead) { return Stop(goTo, bot, ahead); }
            }
            return false;
        }

        private const float StretchAhead = 600f;
        private const float StretchStep = 100f;

        private static bool Stop(AIObjectiveGoTo goTo, Character bot, Hazard ahead)
        {
            double now = Timing.TotalTime;
            if (!waits.TryGetValue(bot, out var wait) || wait.Key != ahead.Key || now - wait.Last > 5.0)
            {
                double pass = wait?.PassUntil ?? 0.0;
                waits[bot] = wait = new Wait { Key = ahead.Key, Since = now, PassUntil = wait != null && wait.Key == ahead.Key ? pass : 0.0 };
                if (now >= wait.PassUntil)
                {
                    holds++;
                    string place = Storage.HullName(ahead.Hull ?? Hull.FindHull(ahead.World, null, useWorldCoordinates: true));
                    DebugConsole.NewMessage($"[CWP 危害] {bot.Name} 停在 {Storage.HullName(bot.CurrentHull)}：前面的 {place} {ahead.Reason}", Color.Orange);
                    if (goTo.IsFollowOrder && goTo.Target is Character lead)
                    {
                        Speech.Say(bot, Talk.Alert, Topic.Escort, $"{lead.DisplayName}，{place}有{ahead.Reason}，我過不去，在這裡等你！", $"cwphazardhold{bot.ID}", 45f);
                    }
                }
            }
            wait.Last = now;
            if (now < wait.PassUntil) { return false; }
            bool desperate = bot.IsLowInOxygen || (DivingGear.WornDivingGear(bot, out float tank) != null && tank < 10f);
            if (!ahead.Lethal && (desperate || (!goTo.IsFollowOrder && now - wait.Since > WaitLimit)))
            {
                wait.PassUntil = now + PassTime;
                DebugConsole.NewMessage($"[CWP 危害] {bot.Name} 沒有別的路{(desperate ? "、氧氣快沒了" : "")} → 穿過去（{ahead.Reason}）", Color.Orange);
                return false;
            }
            bot.AIController.SteeringManager.Reset();
            return true;
        }

        /// <summary>Standing at the edge of something right now (not stuck).</summary>
        internal static bool IsHolding(Character bot) => waits.TryGetValue(bot, out var wait) && Timing.TotalTime - wait.Last < 1.0 && Timing.TotalTime >= wait.PassUntil;

        /// <summary>In the water, the way leads deeper than its suit takes: no farther down.</summary>
        private static bool TooDeep(AIObjectiveGoTo goTo, Character bot)
        {
            if (!Settings.Pressure || Level.Loaded == null || goTo.Target == null || bot.IsImmuneToPressure || bot.PressureProtection <= 0f) { return false; }
            if (bot.CurrentHull != null && bot.CurrentHull.LethalPressure <= 0f) { return false; }
            Vector2 target = goTo.Target.WorldPosition;
            float limit = bot.PressureProtection - Settings.DepthMargin;
            if (target.Y >= bot.WorldPosition.Y || Level.Loaded.GetRealWorldDepth(target.Y) <= limit || Level.Loaded.GetRealWorldDepth(bot.WorldPosition.Y) <= limit - 10f) { return false; }
            double now = Timing.TotalTime;
            if (!depthCalled.TryGetValue(bot, out double last) || now - last > CallInterval)
            {
                depthCalled[bot] = now;
                holds++;
                DebugConsole.NewMessage($"[CWP 危害] {bot.Name} 在深度 {Level.Loaded.GetRealWorldDepth(bot.WorldPosition.Y):0} 停下：潛水衣只撐到 {bot.PressureProtection:0}", Color.Orange);
                Speech.Say(bot, Talk.Alert, Topic.Escort, $"再下去我的潛水衣會撐不住（最多 {bot.PressureProtection:0} 公尺），我在這裡等你。", $"cwpdepth{bot.ID}", 60f);
            }
            bot.AIController.SteeringManager.Reset();
            return true;
        }

        /// <summary>Through the waypoints, the nearest place out of every hazard (null: none near).</summary>
        internal static WayPoint SafeSpot(Character bot)
        {
            var start = WayPoint.WayPointList.Where(w => !w.Removed && w.Submarine == bot.Submarine && w.CurrentHull != null && (bot.CurrentHull == null || w.CurrentHull == bot.CurrentHull))
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, bot.WorldPosition)).FirstOrDefault();
            if (start == null) { return null; }
            var cost = new Dictionary<WayPoint, float> { [start] = 0f };
            var done = new HashSet<WayPoint>();
            var queue = new PriorityQueue<WayPoint, float>();
            queue.Enqueue(start, 0f);
            // Between a ruin's modules some waypoints are in no room: a way through, not a place to wait.
            bool ruin = bot.Submarine?.Info?.IsRuin == true;
            WayPoint second = null;
            while (queue.TryDequeue(out var node, out _) && done.Count < 150)
            {
                if (!done.Add(node)) { continue; }
                if (node.CurrentHull != null && node.Ladders == null && node.ConnectedDoor == null)
                {
                    if (Safe(bot, node)) { return node; }
                    // Out of it but close to the edge: better than staying, if there's nothing else.
                    if (second == null && At(bot, node.WorldPosition, node.CurrentHull) == null) { second = node; }
                }
                foreach (var next in node.linkedTo.OfType<WayPoint>())
                {
                    if (next.Removed || next.Submarine != bot.Submarine || (next.CurrentHull == null && !ruin) || done.Contains(next) || !next.IsTraversable) { continue; }
                    if (next.ConnectedDoor is Door door && !door.CanBeTraversed && DoorControl.FindButton(door, bot, node.CurrentHull) == null) { continue; }
                    float d = cost[node] + Vector2.Distance(node.WorldPosition, next.WorldPosition);
                    if (cost.TryGetValue(next, out float known) && known <= d) { continue; }
                    cost[next] = d;
                    queue.Enqueue(next, d);
                }
            }
            return second;
        }

        private static bool Safe(Character bot, WayPoint node)
        {
            foreach (var h in hazards)
            {
                if (h.Mild || (h.For != null && !h.For(bot))) { continue; }
                if (h.Covers(node.WorldPosition, node.CurrentHull)) { return false; }
                if (h.Hull == null && !h.Sight && Vector2.DistanceSquared(h.World, node.WorldPosition) < (h.Radius + SafeMargin) * (h.Radius + SafeMargin)) { return false; }
            }
            return true;
        }

        internal static void Escaping(Character bot, Hazard hazard, WayPoint to)
        {
            escapes++;
            DebugConsole.NewMessage($"[CWP 危害] {bot.Name} 在 {hazard.Reason}裡 → 退到 {Storage.HullName(to.CurrentHull)}", Color.Orange);
            Speech.Say(bot, Talk.Alert, Topic.Escort, $"這裡{hazard.Reason}，我先退出去！", $"cwphazardout{bot.ID}", 30f, fresh: true);
        }

        /// <summary>Dev harness: the hazards known right now.</summary>
        internal static string TestList(Character c) => string.Join("、", hazards.Select(h => $"{h.Reason}{(h.Hull != null ? $"@{Storage.HullName(h.Hull)}" : $" {h.Radius / 100f:0} 公尺")}{(c != null && h.For != null && !h.For(c) ? "（對他無害）" : "")}"));
    }
}
