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
        private const float SourceMargin = 50f;
        private const float RiseMin = 0.5f;
        /// <summary>Not through it for work that can wait: after this long at its edge the trip is given up.</summary>
        private const double AboardWait = 8.0;
        /// <summary>Worn gear that takes this share of it: not kept out.</summary>
        private const float ShieldedBelow = 0.11f;

        private static readonly Dictionary<ItemPrefab, SourceKind> sourceKinds = new Dictionary<ItemPrefab, SourceKind>();
        private static readonly List<(Item Item, SourceKind Kind)> sources = new List<(Item, SourceKind)>();
        private static readonly HashSet<Item> knownSources = new HashSet<Item>();
        /// <summary>Each crewmate's strength of each watched affliction a second ago (2.21.1: per affliction, not only radiation).</summary>
        private static readonly Dictionary<(Character, Identifier), float> doses = new Dictionary<(Character, Identifier), float>();
        private static readonly Dictionary<string, string> aboardSaid = new Dictionary<string, string>();
        /// <summary>Seconds in a row each crewmate's affliction has been rising; a place is learned (radiation only) from the third on.</summary>
        private static readonly Dictionary<(Character, Identifier), int> streaks = new Dictionary<(Character, Identifier), int>();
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

        /// <summary>
        /// The sources aboard are read again (2.21.3 review fix 2): <c>cwp_board legacy</c> (or a settings reload) switched
        /// <see cref="Settings.Emitters"/> mid-round, and each prefab's kind was cached by the old value (a latex canister
        /// stayed a hazard in a legacy round and was announced as radiation). What the crew knew is learnt again.
        /// </summary>
        internal static void SourcesChanged()
        {
            sourceKinds.Clear();
            sources.Clear();
            sourceItems.Clear();
            knownSources.Clear();
            nextSourceList = 0.0;
        }

        private static void ResetAboard()
        {
            testSources.Clear();
            sourceKinds.Clear();
            sources.Clear();
            knownSources.Clear();
            sourceItems.Clear();
            doses.Clear();
            streaks.Clear();
            aboardSaid.Clear();
            nextSourceList = 0.0;
            sourcesFound = tripsDropped = left = 0;
        }

        /// <summary>Radiation sickness on them now.</summary>
        internal static float Dose(Character c) => c?.CharacterHealth?.GetAfflictionStrengthByIdentifier(Radiation, allowLimbAfflictions: false) ?? 0f;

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
                sourceItems.Clear();
                foreach (var item in Item.ItemList)
                {
                    // 2.21.1: one in a container that stops it (a Containment Toolbox) isn't a source while it stays there.
                    if (item.Removed || item.Condition <= 0f || KindOf(item) is not SourceKind kind || !Emitting(item, kind) || !HomeScope.IsHome(SubOf(item))) { continue; }
                    sources.Add((item, kind));
                    sourceItems.Add(item);
                }
                knownSources.RemoveWhere(i => i.Removed || i.Condition <= 0f);
            }
            // Whose radiation (2.21.1: or what a known source gives, or the harm it leads to) went up over the last second, aboard.
            var watched = new HashSet<Identifier> { Radiation };
            foreach (var (_, k) in sources) { watched.Add(k.Affliction); if (!k.Harm.IsEmpty) { watched.Add(k.Harm); } }
            // Only a harm (the latex burn), not what a source gives directly: from 1 a second (its marker may have been missed between samples).
            var harmsOnly = new HashSet<Identifier>(sources.Select(p => p.Kind.Harm).Where(h => !h.IsEmpty).Except(sources.Select(p => p.Kind.Affliction)));
            var rising = new List<(Character Who, Identifier What, float Rise)>();
            foreach (var c in crew)
            {
                foreach (var id in watched)
                {
                    float dose = id == Radiation ? Dose(c) : Strength(c, id);
                    float rise = doses.TryGetValue((c, id), out float before) ? dose - before : 0f;
                    doses[(c, id)] = dose;
                    // In a row: one scan with Neurotrauma's health scanner gives 1.5 at once, a source goes on.
                    bool up = rise >= (harmsOnly.Contains(id) ? 1f : RiseMin);
                    streaks[(c, id)] = up ? streaks.GetValueOrDefault((c, id)) + 1 : 0;
                    if (up && HomeScope.IsHome(c.Submarine)) { rising.Add((c, id, rise)); }
                }
            }
            foreach (var (item, kind) in sources)
            {
                if (item.Removed || item.Condition <= 0f || !Emitting(item, kind) || SubOf(item) is not Submarine sub || !HomeScope.IsHome(sub)) { continue; }
                Vector2 at = item.WorldPosition;
                float reach = kind.Radius + SourceMargin;
                if (!knownSources.Contains(item))
                {
                    var hit = rising.FirstOrDefault(r => (r.What == kind.Affliction || r.What == kind.Harm) && Vector2.DistanceSquared(r.Who.WorldPosition, at) < reach * reach);
                    if (hit.Who == null) { continue; }
                    knownSources.Add(item);
                    sourcesFound++;
                    Log.Line($"[CWP 危害] 找到{(kind.Affliction == Radiation ? "輻射" : "傷人的")}來源：{Where(item)}的 {item.Name}（{hit.Who.Name} 在 {Vector2.Distance(hit.Who.WorldPosition, at) / 100f:0.#} 公尺內，{AfflictionName(hit.What)} +{hit.Rise:0.#}／秒；物品效果：{kind.Radius / 100f:0.##} 公尺內每秒 {kind.What} +{kind.PerSecond:0.#}" +
                        $"{(kind.ShieldTags.Length > 0 ? $"；放進 {(kind.Shields.Length > 0 ? kind.Shields : string.Join("、", kind.ShieldTags))} 就擋得住" : "")}）", Color.Orange);
                }
                var found = kind;
                hazards.Add(new Hazard
                {
                    Key = $"src{item.ID}", Reason = $"{item.Name}（{kind.What}）", Site = sub, Local = at - sub.Position, Radius = reach, Aboard = true, Source = item,
                    For = c => !Shielded(c, found.Affliction) && !Guarded(c, found)
                });
            }
            // A rise nothing known explains: something there does it (kept clear of for a while, as in a wreck).
            if (Settings.Learn)
            {
                foreach (var (c, what, rise) in rising)
                {
                    if (what != Radiation || rise < LearnedStep || streaks.GetValueOrDefault((c, Radiation)) < LearnedStreak || hazards.Any(h => h.Aboard && Vector2.DistanceSquared(h.World, c.WorldPosition) < (h.Radius + 100f) * (h.Radius + 100f))) { continue; }
                    // Neurotrauma's scanner gives the one scanned a point at a time; a hit from a weapon comes with an enemy.
                    if (c.CurrentHull == null || RearAid.EnemyNear(c)) { continue; }
                    var hazard = new Hazard
                    {
                        Key = $"learnedaboard{c.CurrentHull.ID}", Reason = "不明的輻射來源", Site = c.Submarine, Local = c.WorldPosition - c.Submarine.Position, Radius = LearnedRadius, Aboard = true,
                        For = x => !Shielded(x, Radiation)
                    };
                    Remember(hazard);
                    hazards.Add(hazard);
                    Log.Line($"[CWP 危害] {c.Name} 在 {Storage.HullName(c.CurrentHull)} 輻射病 +{rise:0.#}／秒，找不到來源 → 這裡 {LearnedRadius / 100f:0} 公尺內 {Settings.Memory:0} 秒不靠近", Color.Orange);
                }
            }
            foreach (var h in hazards.Where(h => h.Aboard).ToList())
            {
                Announce(h, crew);
                foreach (var c in crew) { Leave(c, h); }
            }
            foreach (var gone in doses.Keys.Where(k => k.Item1.Removed || k.Item1.IsDead).ToList()) { doses.Remove(gone); streaks.Remove(gone); }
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
            string text = h.Source == null ? $"注意！{where}有不明的輻射來源，先別靠近！"
                : !Settings.Emitters || KindOf(h.Source) is not SourceKind kind ? $"注意！{where}的{h.Source.Name}一直在放輻射（{(h.Radius - SourceMargin) / 100f:0.##} 公尺內都照得到，隔著櫃子也一樣）：我們不靠近，請把它拆解或丟出船外！"
                : $"注意！{where}的{h.Source.Name}會讓 {(h.Radius - SourceMargin) / 100f:0.##} 公尺內的人得到{kind.What}（隔著櫃子、箱子也一樣）：" +
                  (kind.ShieldTags.Length > 0 ? $"請放進 {(kind.Shields.Length > 0 ? kind.Shields : string.Join("、", kind.ShieldTags))}，或丟出船外、拆解！" : "請把它拆解或丟出船外！");
            Log.Line($"[CWP 危害] {bot.Name} 通報：{text}", Color.Orange);
            Speech.Say(bot, Talk.Alert, Topic.Damage, text, $"cwpradsource{h.Key}", 120f, crew: true);
        }

        /// <summary>A managed bot standing in it with no job that justifies it: out.</summary>
        private static void Leave(Character c, Hazard h)
        {
            if (!Config.IsManagedBot(c) || c.IsIncapacitated || c.AIController is not HumanAIController ai || c.Submarine != h.Site) { return; }
            if ((h.For != null && !h.For(c)) || !h.Covers(c.WorldPosition, c.CurrentHull) || Justified(c, out _, h)) { return; }
            if (ai.ObjectiveManager.Objectives.Any(o => o is AIObjectiveLeaveHazard)) { return; }
            // V1 reflex: leave the hazard (self-safety, 2.22.10 C0 tag)
            ai.ObjectiveManager.AddObjective(new AIObjectiveLeaveHazard(c, ai.ObjectiveManager));
            left++;
            Log.Line($"[CWP 危害] {c.Name} 在 {h.Reason} 的範圍裡（{Storage.HullName(c.CurrentHull)}，輻射病 {Dose(c):0}）→ 先離開", Color.Orange);
        }

        /// <summary>In an aboard hazard that is one for this bot, with nothing that justifies staying (the leave objective asks).</summary>
        internal static bool MustLeave(Character bot)
        {
            if (!Settings.Enabled || !Settings.Aboard || hazards.Count == 0) { return false; }
            foreach (var h in hazards)
            {
                if (h.Aboard && (h.For == null || h.For(bot)) && h.Site == bot.Submarine && h.Covers(bot.WorldPosition, bot.CurrentHull)) { return !Justified(bot, out _, h); }
            }
            return false;
        }

        /// <summary>
        /// A reason with a clock to go into (or stay in) an aboard hazard: a player's order, getting to safety, and for a
        /// bot below <see cref="Settings.Dose"/>: a fire, a fight, someone down, damage control in a crisis. 2.21.1 (with
        /// &lt;Hazards emitters&gt; and the hazard known): the dose is what that source gives and its harm, and someone down
        /// is a reason only when the patient is in its reach (to drag out), never to fetch medicine from there.
        /// </summary>
        internal static bool Justified(Character bot, out string why, Hazard h = null)
        {
            why = null;
            if (bot.AIController is not HumanAIController ai) { return false; }
            var manager = ai.ObjectiveManager;
            var current = manager.CurrentObjective;
            bool rescue = current is AIObjectiveRescueAll && MedicDuty.RescueTarget(ai) is Character patient && patient != bot && (patient.IsIncapacitated || Triage.Urgent(patient)) &&
                (!Settings.Emitters || h == null || h.Covers(patient.WorldPosition, patient.CurrentHull));
            var kind = Settings.Emitters && h?.Source != null ? KindOf(h.Source) : null;
            float dose = kind == null || kind.Affliction == Radiation ? Dose(bot) : Worst(bot, kind.Affliction) + Worst(bot, kind.Harm);
            why = Reason(current != null && manager.IsOrder(current), current is AIObjectiveFindSafety || FireSafety.Escaping(bot) || Meltdown.Evacuating(bot),
                current is AIObjectiveExtinguishFires || current is AIObjectiveExtinguishFire, current is AIObjectiveCombat || current is AIObjectiveFightIntruders, rescue,
                DamageControl.Level >= 2 && (current is AIObjectiveFixLeaks || current is AIObjectiveRepairItems || current is AIObjectivePumpWater || current is AIObjectiveOperateItem),
                dose, Settings.Dose);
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
            string job = bot.AIController is HumanAIController ai && ai.ObjectiveManager.CurrentObjective is AIObjective o ? Executor.Trips.Describe(o) : "工作";
            Log.Line($"[CWP 危害] {bot.Name} 不進 {ahead.Reason} 的範圍（{job} 不急{(Dose(bot) >= Settings.Dose ? $"、自己已經輻射病 {Dose(bot):0}" : "")}）→ 這趟不去", Color.Orange);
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
            !Settings.Aboard ? "｜船上：關閉" : $"｜船上的{(Settings.Emitters ? "傷人" : "輻射")}來源 {sources.Count} 個（已知 {knownSources.Count}；找到 {sourcesFound} 次、放棄進去 {tripsDropped} 趟、叫出來 {left} 次；輻射病 {Settings.Dose:0} 以上不進去）";
    }
}
