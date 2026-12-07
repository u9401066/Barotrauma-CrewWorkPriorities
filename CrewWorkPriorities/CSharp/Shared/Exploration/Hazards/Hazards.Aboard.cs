using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Aboard our own sub (2.20.1). Play 12-07: the captain brought a modded fuel rod back from a wreck and put it in a
    /// cabinet; its "always, everyone within 1.25 m" effect gave +2 radiation a second through the cabinet (vanilla applies
    /// an item's Always effects wherever the item is: a cabinet, a bag, a pocket), the crew kept stowing loot next to it
    /// for 25 minutes, and with Neurotrauma that radiation never goes away. Here every item aboard whose own Always effect
    /// irradiates whoever is near (found by what it does) is a source; once someone's radiation rises within its
    /// reach the crew knows it: the place is a hazard for everyone (ways round it, stopping at its edge, not stowing into
    /// it), said on the radio once with the item, the room and what holds it, and a bot standing in it leaves
    /// (<see cref="AIObjectiveLeaveHazard"/>). Only a job with a clock goes through (<see cref="Justified"/>: an order,
    /// fleeing, fire, someone down, damage control in a crisis), and not a bot that already has
    /// <see cref="Settings.Dose"/> radiation. A rise nothing explains makes a learned place, as in a wreck. Someone whose
    /// worn gear takes nine tenths of it (<see cref="Shielded"/>) isn't kept out.
    /// </summary>
    internal static partial class Hazards
    {
        /// <summary>What an item prefab does to everyone near it, always (null in the cache: nothing).</summary>
        private sealed class SourceKind
        {
            public float Radius, PerSecond;
            public Identifier Affliction;
            public string What;
        }

        private const float SourceMargin = 50f;
        private const float RiseMin = 0.5f;
        /// <summary>Not through it for work that can wait: after this long at its edge the trip is given up.</summary>
        private const double AboardWait = 8.0;
        /// <summary>Worn gear that takes this share of it: not kept out.</summary>
        private const float ShieldedBelow = 0.11f;

        private static readonly Dictionary<ItemPrefab, SourceKind> sourceKinds = new Dictionary<ItemPrefab, SourceKind>();
        private static readonly List<(Item Item, SourceKind Kind)> sources = new List<(Item, SourceKind)>();
        private static readonly HashSet<Item> knownSources = new HashSet<Item>();
        private static readonly Dictionary<Character, float> doses = new Dictionary<Character, float>();
        private static readonly Dictionary<string, string> aboardSaid = new Dictionary<string, string>();
        /// <summary>Seconds in a row each crewmate's radiation has been rising; a place is learned from the third on.</summary>
        private static readonly Dictionary<Character, int> streaks = new Dictionary<Character, int>();
        private const int LearnedStreak = 3;
        private static readonly Identifier Radiation = "radiationsickness".ToIdentifier();
        private static double nextSourceList;
        private static int sourcesFound, tripsDropped, left;

        /// <summary>Dev harness: one item taken for a source (the harness gives the radiation itself), and whether the crew knows it.</summary>
        private static readonly Dictionary<Item, SourceKind> testSources = new Dictionary<Item, SourceKind>();

        internal static void TestSource(Item item, float radius, float perSecond)
        {
            if (radius <= 0f) { testSources.Remove(item); knownSources.Remove(item); }
            else { testSources[item] = new SourceKind { Radius = radius, PerSecond = perSecond, Affliction = Radiation, What = AfflictionPrefab.Prefabs.TryGet(Radiation, out var p) ? p.Name.Value : "輻射病" }; }
            nextSourceList = 0.0;
        }

        internal static bool TestKnown(Item item) => knownSources.Contains(item);

        private static void ResetAboard()
        {
            testSources.Clear();
            sourceKinds.Clear();
            sources.Clear();
            knownSources.Clear();
            doses.Clear();
            streaks.Clear();
            aboardSaid.Clear();
            nextSourceList = 0.0;
            sourcesFound = tripsDropped = left = 0;
        }

        /// <summary>Radiation sickness on them now.</summary>
        internal static float Dose(Character c) => c?.CharacterHealth?.GetAfflictionStrengthByIdentifier(Radiation, allowLimbAfflictions: false) ?? 0f;

        /// <summary>
        /// The prefab's own effect on everyone near it wherever it is: an Always effect on nearby characters, without
        /// conditions, that gives radiation sickness (per second: an interval's dose spread over it).
        /// </summary>
        private static SourceKind KindOf(Item item)
        {
            if (testSources.Count > 0 && testSources.TryGetValue(item, out var test)) { return test; }
            if (sourceKinds.TryGetValue(item.Prefab, out var kind)) { return kind; }
            foreach (var component in item.Components)
            {
                if (component.statusEffectLists == null || !component.statusEffectLists.TryGetValue(ActionType.Always, out var effects)) { continue; }
                foreach (var e in effects)
                {
                    if (!e.HasTargetType(StatusEffect.TargetType.NearbyCharacters) || e.Range <= 0f || e.HasConditions) { continue; }
                    var harm = e.Afflictions.FirstOrDefault(a => a?.Prefab != null && a.Strength > 0f && a.Identifier == Radiation);
                    if (harm == null) { continue; }
                    float rate = SourceRate(harm.Strength, e.Interval, e.disableDeltaTime);
                    if (kind == null || rate > kind.PerSecond)
                    {
                        kind = new SourceKind { Radius = Math.Min(e.Range, MaxRadius), PerSecond = rate, Affliction = harm.Identifier, What = harm.Prefab.Name.Value };
                    }
                }
            }
            return sourceKinds[item.Prefab] = kind;
        }

        /// <summary>Per second (pure): a dose every interval, or the strength each second.</summary>
        internal static float SourceRate(float strength, float interval, bool wholeDose) =>
            wholeDose ? (interval > 0f ? strength / interval : strength * 60f) : strength;

        /// <summary>The sub the item is on: its own, or that of whoever carries it.</summary>
        private static Submarine SubOf(Item item) => item.Submarine ?? (item.GetRootInventoryOwner() as Entity)?.Submarine;

        /// <summary>From <see cref="Update"/>, once a second, before the sites.</summary>
        private static void Aboard(List<Character> crew, double now)
        {
            if (!Settings.Aboard) { return; }
            if (now >= nextSourceList)
            {
                nextSourceList = now + ListInterval;
                sources.Clear();
                foreach (var item in Item.ItemList)
                {
                    if (item.Removed || item.Condition <= 0f || KindOf(item) is not SourceKind kind || !WorldState.IsCrewSub(SubOf(item))) { continue; }
                    sources.Add((item, kind));
                }
                knownSources.RemoveWhere(i => i.Removed || i.Condition <= 0f);
            }
            // Whose radiation went up over the last second, aboard.
            var rising = new List<(Character Who, float Rise)>();
            foreach (var c in crew)
            {
                float dose = Dose(c);
                float rise = doses.TryGetValue(c, out float before) ? dose - before : 0f;
                doses[c] = dose;
                // In a row: one scan with Neurotrauma's health scanner gives 1.5 at once, a source goes on.
                streaks[c] = rise >= RiseMin ? streaks.GetValueOrDefault(c) + 1 : 0;
                if (rise >= RiseMin && WorldState.IsCrewSub(c.Submarine)) { rising.Add((c, rise)); }
            }
            foreach (var (item, kind) in sources)
            {
                if (item.Removed || item.Condition <= 0f || SubOf(item) is not Submarine sub || !WorldState.IsCrewSub(sub)) { continue; }
                Vector2 at = item.WorldPosition;
                float reach = kind.Radius + SourceMargin;
                if (!knownSources.Contains(item))
                {
                    var hit = rising.FirstOrDefault(r => Vector2.DistanceSquared(r.Who.WorldPosition, at) < reach * reach);
                    if (hit.Who == null) { continue; }
                    knownSources.Add(item);
                    sourcesFound++;
                    DebugConsole.NewMessage($"[CWP 危害] 找到輻射來源：{Where(item)}的 {item.Name}（{hit.Who.Name} 在 {Vector2.Distance(hit.Who.WorldPosition, at) / 100f:0.#} 公尺內，{kind.What} +{hit.Rise:0.#}／秒；物品效果：{kind.Radius / 100f:0.##} 公尺內每秒 +{kind.PerSecond:0.#}）", Color.Orange);
                }
                var affliction = kind.Affliction;
                hazards.Add(new Hazard
                {
                    Key = $"src{item.ID}", Reason = $"{item.Name}（{kind.What}）", Site = sub, Local = at - sub.Position, Radius = reach, Aboard = true, Source = item,
                    For = c => !Shielded(c, affliction)
                });
            }
            // A rise nothing known explains: something there does it (kept clear of for a while, as in a wreck).
            if (Settings.Learn)
            {
                foreach (var (c, rise) in rising)
                {
                    if (rise < LearnedStep || streaks.GetValueOrDefault(c) < LearnedStreak || hazards.Any(h => h.Aboard && Vector2.DistanceSquared(h.World, c.WorldPosition) < (h.Radius + 100f) * (h.Radius + 100f))) { continue; }
                    // Neurotrauma's scanner gives the one scanned a point at a time; a hit from a weapon comes with an enemy.
                    if (c.CurrentHull == null || RearAid.EnemyNear(c)) { continue; }
                    var hazard = new Hazard
                    {
                        Key = $"learnedaboard{c.CurrentHull.ID}", Reason = "不明的輻射來源", Site = c.Submarine, Local = c.WorldPosition - c.Submarine.Position, Radius = LearnedRadius, Aboard = true,
                        For = x => !Shielded(x, Radiation)
                    };
                    Remember(hazard);
                    hazards.Add(hazard);
                    DebugConsole.NewMessage($"[CWP 危害] {c.Name} 在 {Storage.HullName(c.CurrentHull)} 輻射病 +{rise:0.#}／秒，找不到來源 → 這裡 {LearnedRadius / 100f:0} 公尺內 {Settings.Memory:0} 秒不靠近", Color.Orange);
                }
            }
            foreach (var h in hazards.Where(h => h.Aboard).ToList())
            {
                Announce(h, crew);
                foreach (var c in crew) { Leave(c, h); }
            }
            foreach (var gone in doses.Keys.Where(c => c.Removed || c.IsDead).ToList()) { doses.Remove(gone); streaks.Remove(gone); }
        }

        /// <summary>"工程艙 大型鋼櫃 裡" or "X 身上" for where a source is.</summary>
        private static string Where(Item item)
        {
            var owner = item.GetRootInventoryOwner();
            if (owner is Character holder) { return $"{holder.DisplayName} 身上"; }
            string room = Storage.HullName((owner as Item)?.CurrentHull ?? item.CurrentHull ?? Hull.FindHull(item.WorldPosition, null, useWorldCoordinates: true));
            return owner is Item box && box != item ? $"{room} {box.Name} 裡" : $"{room} ";
        }

        /// <summary>Said once per source and place (again when it is moved to another room or holder).</summary>
        private static void Announce(Hazard h, List<Character> crew)
        {
            string where = h.Source != null ? Where(h.Source) : Storage.HullName(Hull.FindHull(h.World, null, useWorldCoordinates: true));
            if (aboardSaid.TryGetValue(h.Key, out string said) && said == where) { return; }
            var bot = crew.Where(c => Speech.CanSpeak(c) && Config.IsManagedBot(c)).OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, h.World)).FirstOrDefault();
            if (bot == null) { return; }
            aboardSaid[h.Key] = where;
            found++;
            string text = h.Source != null
                ? $"注意！{where}的{h.Source.Name}一直在放輻射（{(h.Radius - SourceMargin) / 100f:0.##} 公尺內都照得到，隔著櫃子也一樣）：我們不靠近，請把它拆解或丟出船外！"
                : $"注意！{where}有不明的輻射來源，先別靠近！";
            DebugConsole.NewMessage($"[CWP 危害] {bot.Name} 通報：{text}", Color.Orange);
            Speech.Say(bot, Talk.Alert, Topic.Damage, text, $"cwpradsource{h.Key}", 120f, crew: true);
        }

        /// <summary>A managed bot standing in it with no job that justifies it: out.</summary>
        private static void Leave(Character c, Hazard h)
        {
            if (!Config.IsManagedBot(c) || c.IsIncapacitated || c.AIController is not HumanAIController ai || c.Submarine != h.Site) { return; }
            if ((h.For != null && !h.For(c)) || !h.Covers(c.WorldPosition, c.CurrentHull) || Justified(c, out _)) { return; }
            if (ai.ObjectiveManager.Objectives.Any(o => o is AIObjectiveLeaveHazard)) { return; }
            ai.ObjectiveManager.AddObjective(new AIObjectiveLeaveHazard(c, ai.ObjectiveManager));
            left++;
            DebugConsole.NewMessage($"[CWP 危害] {c.Name} 在 {h.Reason} 的範圍裡（{Storage.HullName(c.CurrentHull)}，輻射病 {Dose(c):0}）→ 先離開", Color.Orange);
        }

        /// <summary>In an aboard hazard that is one for this bot, with nothing that justifies staying (the leave objective asks).</summary>
        internal static bool MustLeave(Character bot)
        {
            if (!Settings.Enabled || !Settings.Aboard || hazards.Count == 0) { return false; }
            foreach (var h in hazards)
            {
                if (h.Aboard && (h.For == null || h.For(bot)) && h.Site == bot.Submarine && h.Covers(bot.WorldPosition, bot.CurrentHull)) { return !Justified(bot, out _); }
            }
            return false;
        }

        /// <summary>
        /// A reason with a clock to go into (or stay in) an aboard hazard: a player's order, getting to safety, and for a
        /// bot below <see cref="Settings.Dose"/>: a fire, a fight, someone down, damage control in a crisis.
        /// </summary>
        internal static bool Justified(Character bot, out string why)
        {
            why = null;
            if (bot.AIController is not HumanAIController ai) { return false; }
            var manager = ai.ObjectiveManager;
            var current = manager.CurrentObjective;
            bool rescue = current is AIObjectiveRescueAll && MedicDuty.RescueTarget(ai) is Character patient && patient != bot && (patient.IsIncapacitated || Triage.Urgent(patient));
            why = Reason(current != null && manager.IsOrder(current), current is AIObjectiveFindSafety || FireSafety.Escaping(bot) || Meltdown.Evacuating(bot),
                current is AIObjectiveExtinguishFires || current is AIObjectiveExtinguishFire, current is AIObjectiveCombat || current is AIObjectiveFightIntruders, rescue,
                DamageControl.Level >= 2 && (current is AIObjectiveFixLeaks || current is AIObjectiveRepairItems || current is AIObjectivePumpWater || current is AIObjectiveOperateItem),
                Dose(bot), Settings.Dose);
            return why != null;
        }

        /// <summary>The pure rule of <see cref="Justified"/>: orders and escapes always; the rest only below the dose limit.</summary>
        internal static string Reason(bool order, bool escape, bool fire, bool fight, bool rescue, bool crisisWork, float dose, float limit) =>
            order ? "玩家命令" : escape ? "逃生" : dose >= limit ? null : fire ? "滅火" : fight ? "戰鬥" : rescue ? "救人" : crisisWork ? "危急搶修" : null;

        /// <summary>Worn gear takes (nearly) all of it: the product of what every worn item lets through.</summary>
        internal static bool Shielded(Character c, Identifier affliction)
        {
            if (c?.Inventory == null || !AfflictionPrefab.Prefabs.TryGet(affliction, out var prefab)) { return false; }
            float through = 1f;
            foreach (var item in c.Inventory.AllItems)
            {
                if (item.GetComponent<Wearable>() is not Wearable wearable || !c.HasEquippedItem(item)) { continue; }
                foreach (var modifier in wearable.DamageModifiers)
                {
                    if (modifier.MatchesAffliction(affliction, prefab.AfflictionType)) { through *= Math.Max(modifier.DamageMultiplier, 0f); }
                }
            }
            return through < ShieldedBelow;
        }

        /// <summary>The trip into an aboard hazard is given up: said once per bot and hazard.</summary>
        private static void DropTrip(AIObjectiveGoTo goTo, Character bot, Hazard ahead)
        {
            goTo.Abandon = true;
            tripsDropped++;
            string said = $"{bot.ID}{ahead.Key}";
            double now = Timing.TotalTime;
            if (called.TryGetValue(said, out double last) && now - last < CallInterval) { return; }
            called[said] = now;
            string job = bot.AIController is HumanAIController ai && ai.ObjectiveManager.CurrentObjective is AIObjective o ? Managed.Describe(o) : "工作";
            DebugConsole.NewMessage($"[CWP 危害] {bot.Name} 不進 {ahead.Reason} 的範圍（{job} 不急{(Dose(bot) >= Settings.Dose ? $"、自己已經輻射病 {Dose(bot):0}" : "")}）→ 這趟不去", Color.Orange);
        }

        /// <summary>A container inside an aboard hazard that is one for this bot: nothing is stowed there (Storage asks).</summary>
        internal static bool KeepsOut(Character bot, Vector2 world, Hull hull)
        {
            if (!Settings.Enabled || hazards.Count == 0) { return false; }
            foreach (var h in hazards)
            {
                if (h.Aboard && (h.For == null || h.For(bot)) && h.Covers(world, hull)) { return true; }
            }
            return false;
        }

        private static string AboardSummary() =>
            !Settings.Aboard ? "｜船上：關閉" : $"｜船上的輻射來源 {sources.Count} 個（已知 {knownSources.Count}；找到 {sourcesFound} 次、放棄進去 {tripsDropped} 趟、叫出來 {left} 次；輻射病 {Settings.Dose:0} 以上不進去）";
    }
}
