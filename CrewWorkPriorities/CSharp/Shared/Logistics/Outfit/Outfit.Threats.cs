// 2.21.3 C (SPEC v2 4.2, 4.5; package R3): combat ratings, the fight's mix and first pick to fighters. B (CombatGear) calls
// CombatScore/CombatProtection/CombatRefusal/FightMix; TryStart's options and the yield's BestOther ask KeptForFighters.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3: armour for a fight. <see cref="CombatInfo"/> measures an item as Outfit does but by the wearable's own slots
    /// (Enhanced Armaments' vests can also be held in both hands, so Outfit's peace measure, by every slot, leaves them out);
    /// <see cref="CombatProtection"/> weighs its table by the fight's mix (<see cref="FightMix"/>: the known hostiles);
    /// <see cref="CombatScore"/> = protection (a guard's × 1.5) × <see cref="Condition"/> + condition and quality as tie-breaks
    /// − slowdown (a guard minds it half); <see cref="CombatRefusal"/> says why an item is never a combat pick (IC1, IC3);
    /// <see cref="KeptForFighters"/>: in peace the fighters' top picks are left to them (IC5). Off (&lt;GearFixes rating&gt;):
    /// every mix is the everyday one; firstpick off: nothing is kept.
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>The mechanism every rating line and counter names.</summary>
        private const string GearMechanism = Audit.Mechanism.CombatGear;
        /// <summary>The slots armour is worn in for a fight (C 4.2), in the planner's order.</summary>
        internal static readonly InvSlotType[] CombatSlots = { InvSlotType.OuterClothes, InvSlotType.Head, InvSlotType.InnerClothes };
        /// <summary>The fighters' picks are worked out again after this many seconds.</summary>
        private const double KeptInterval = 10.0;
        /// <summary>The combat measure per prefab this round (<see cref="CombatInfo"/>).</summary>
        private static readonly Dictionary<Identifier, WearInfo> combatInfos = new Dictionary<Identifier, WearInfo>();
        /// <summary>Items kept for a fighter (the fighter), worked out at <see cref="keptAt"/>.</summary>
        private static readonly Dictionary<Item, Character> kept = new Dictionary<Item, Character>();
        private static double keptAt = double.NegativeInfinity;
        /// <summary>Working out the picks now (Candidate may ask KeptForFighters back: it answers no meanwhile).</summary>
        private static bool keeping;
        /// <summary>(crewmate, item) pairs already counted and logged as kept for the fighters this round.</summary>
        private static readonly HashSet<(Character, Item)> keptNoted = new HashSet<(Character, Item)>();
        /// <summary>Fight ids whose mix was logged this round.</summary>
        private static readonly HashSet<string> fightsLogged = new HashSet<string>();

        /// <summary>A new round (see <see cref="RatingRound"/>): nothing measured or kept, every line may be logged again.</summary>
        private static void ResetThreats()
        {
            combatInfos.Clear();
            kept.Clear();
            keptAt = double.NegativeInfinity;
            keptNoted.Clear();
            fightsLogged.Clear();
            fighters.Clear();
        }

        /// <summary>
        /// The item measured for a fight: Outfit's own measure when it handles the item in peace, else (an item a hand slot
        /// also takes) the same measure by the wearable component's slots only. Slot None: never a combat pick.
        /// </summary>
        private static WearInfo CombatInfo(Item item)
        {
            var info = Info(item);
            if (info.Slot != InvSlotType.None) { return info; }
            RatingRound();
            if (combatInfos.TryGetValue(item.Prefab.Identifier, out var combat)) { return combat; }
            var wearable = item.GetComponent<Wearable>();
            combat = wearable == null ? info : Measure(item, wearable.AllowedSlots);
            if (combat.Slot == InvSlotType.Bag) { combat = info; }
            return combatInfos[item.Prefab.Identifier] = combat;
        }

        /// <summary>The slot the item is worn in for a fight (None: not single-slot head, outer or inner wear; a bag never).</summary>
        internal static InvSlotType CombatSlot(Item item) => item == null || item.Removed || !IsCombatSlot(CombatInfo(item).Slot) ? InvSlotType.None : CombatInfo(item).Slot;

        /// <summary>
        /// 2.21.3 review: worn armour the combat measure can't rate: not single-slot head, outer or inner wear (a suit over
        /// several slots, e.g. Deep Sea Warfare's coalition enforcer uniform), not diving gear, with damage modifiers over some
        /// of the body. The combat planner leaves the slots it fills alone (it would score about 0 and go for any vest).
        /// </summary>
        internal static bool UnratedArmour(Item item)
        {
            if (item == null || item.Removed || DivingGear.IsDivingGear(item) || IsCombatSlot(CombatInfo(item).Slot)) { return false; }
            var table = ModifiersOf(item);
            return table.Coverage > 0f && table.Modifiers.Count > 0;
        }

        /// <summary>One of <see cref="CombatSlots"/>.</summary>
        private static bool IsCombatSlot(InvSlotType slot) => Array.IndexOf(CombatSlots, slot) >= 0;

        /// <summary>
        /// Protection 0-100 against the fight's mix (C 4.2; negative: it makes the mix's threats worse). Rating off, an empty
        /// mix or the everyday mix: the everyday protection (2.21.2's number). 0 for what isn't single-slot armour.
        /// </summary>
        internal static float CombatProtection(Item item, ThreatMix mix)
        {
            if (item == null) { return 0f; }
            var info = CombatInfo(item);
            if (!IsCombatSlot(info.Slot)) { return 0f; }
            if (!Fixes.Rating.On || mix.IsEmpty || mix.SameWeights(ThreatMix.Everyday)) { return info.Protection; }
            return ProtectionOf(ModifiersOf(item.Prefab, item.GetComponent<Wearable>()), mix);
        }

        /// <summary>A prefab's protection against a mix from its definition (the S-WR sweep; rating off or an empty mix: the everyday one).</summary>
        internal static float CombatProtection(ItemPrefab prefab, ThreatMix mix) =>
            ProtectionOf(ModifiersOf(prefab), !Fixes.Rating.On || mix.IsEmpty ? ThreatMix.Everyday : mix);

        /// <summary>
        /// What the item is worth to <paramref name="fighter"/> in this fight (C 4.2): protection (a guard's × 1.5) ×
        /// <see cref="Condition"/> + 2 × condition fraction + quality × 0.5 + indoor speed change × 40 (a guard's × 0.5) +
        /// <see cref="WeaponsWeight"/> × its weapons skill change (2.21.3 review: a vest that costs 15 weapons skill no longer
        /// wins on protection alone; every fighter shoots). Slots don't count here (B's unfit rules still apply). Nothing worn: 0.
        /// </summary>
        internal static float CombatScore(Character fighter, Item item, ThreatMix mix)
        {
            if (fighter == null || item == null) { return 0f; }
            bool guard = Security(fighter);
            var info = CombatInfo(item);
            float protection = CombatProtection(item, mix) * (guard ? 1.5f : 1f) * Condition(item);
            return protection + 2f * ConditionFraction(item) + item.Quality * 0.5f + info.Walk * 40f * (guard ? 0.5f : 1f) +
                WeaponsWeight * SkillSum(info, WeaponsSkill);
        }

        /// <summary>Points per point of weapons skill an item adds or takes in a fight.</summary>
        private const float WeaponsWeight = 1.5f;

        /// <summary>
        /// Why the item is never a combat pick against <paramref name="mix"/> (null: it may be): not single-slot armour,
        /// cursed (Blocked), worn out (condition ≤ <paramref name="brokenAt"/>%), worse than nothing against the mix's main
        /// threat (m &gt; 1) or no protection at all (IC1, IC3). Speed and skills per bot are B's (CombatUnfit).
        /// </summary>
        internal static string CombatRefusal(Item item, ThreatMix mix, float brokenAt)
        {
            if (item == null || item.Removed) { return "沒有東西"; }
            var info = CombatInfo(item);
            if (!IsCombatSlot(info.Slot)) { return info.Slot == InvSlotType.Bag ? "是包包" : "不是單一部位的護甲（套裝、潛水裝、燈具或功能性裝備）"; }
            if (info.Blocked != null) { return $"不能穿：{info.Blocked}"; }
            if (Broken(item, brokenAt)) { return $"耐久 {item.ConditionPercentage:0}%（≤ {brokenAt:0}%）"; }
            var use = Fixes.Rating.On && !mix.IsEmpty ? mix : ThreatMix.Everyday;
            string main = use.Main;
            float m = main.Length == 0 ? 1f : ModifiersOf(item.Prefab, item.GetComponent<Wearable>()).Multiplier(main.ToIdentifier());
            if (m > 1f) { return $"對{use.Name}的主要傷害 {main} 反而更痛（×{m:0.##}）"; }
            if (CombatProtection(item, use) <= 0f) { return $"對{use.Name}沒有防護"; }
            return null;
        }

        /// <summary>The mix one hostile hurts with: a human boards (Boarders), a husk infects (Husks), anything else bites (Monsters).</summary>
        internal static ThreatMix MixOf(Character hostile) =>
            hostile == null ? ThreatMix.Everyday : hostile.IsHuman ? ThreatMix.Boarders : Husks.IsHusk(hostile) ? ThreatMix.Husks : ThreatMix.Monsters;

        /// <summary>
        /// The fight's mix (C 4.1, IC2): the blend of the <paramref name="known"/> hostiles' mixes (the caller passes only what
        /// the crew knows: the intruders, the T2 craft's crew, the T3 lead), each by its combat strength (none given: its
        /// vitality). Nothing known (counted "沒有已知敵人的戰鬥", M-C2) or rating off: the everyday mix. The mix is logged once
        /// per <paramref name="fight"/> id ([CWP 裝備]).
        /// </summary>
        internal static ThreatMix FightMix(IEnumerable<Character> known, string fight)
        {
            RatingRound();
            var parts = new List<(ThreatMix, float)>();
            int humans = 0, husks = 0, others = 0;
            foreach (var h in known ?? Enumerable.Empty<Character>())
            {
                if (h == null || h.Removed || h.IsDead) { continue; }
                var mix = MixOf(h);
                if (mix.Name == ThreatMix.Boarders.Name) { humans++; } else if (mix.Name == ThreatMix.Husks.Name) { husks++; } else { others++; }
                parts.Add((mix, ThreatMix.StrengthWeight(h.Params?.AI?.CombatStrength ?? h.MaxVitality)));
            }
            var blend = ThreatMix.Blend(parts);
            var used = !Fixes.Rating.On || blend.IsEmpty ? ThreatMix.Everyday : blend;
            if (fight != null && fightsLogged.Count < 256 && fightsLogged.Add(fight))
            {
                if (blend.IsEmpty) { Audit.Count(GearMechanism, "沒有已知敵人的戰鬥"); }
                string why = !Fixes.Rating.On ? "；rating 關，照日常" : blend.IsEmpty ? "；沒有已知敵人，照日常" : "";
                DebugConsole.NewMessage($"[CWP 裝備] 戰鬥 {fight}：護甲照「{used.Name}」評分（已知敵人 {humans + husks + others}：人 {humans}、屍殼 {husks}、其他 {others}{why}）（機制：{GearMechanism}）", Color.LightBlue);
            }
            return used;
        }

        /// <summary>
        /// C 4.5 (IC5): in peace, the item is some fighter's top pick against boarders for its slot (≤ 1 per fighter and
        /// slot, the fighters in the planner's order: guards first) while that fighter wears less protection there, and
        /// <paramref name="character"/> is no fighter: it leaves the item alone. Counted "留給前線" once per crewmate and item.
        /// </summary>
        internal static bool KeptForFighters(Item item, Character character)
        {
            if (!Fixes.FirstPick.On || item == null || character == null || keeping) { return false; }
            RatingRound();
            if (Fighter(character, out _)) { return false; }
            double now = Timing.TotalTime;
            if (now - keptAt >= KeptInterval) { RefreshKept(now); }
            if (!kept.TryGetValue(item, out var fighter) || fighter == character || fighter.Removed || fighter.IsDead) { return false; }
            if (keptNoted.Count < 512 && keptNoted.Add((character, item)))
            {
                Audit.Count(GearMechanism, "留給前線");
                DebugConsole.NewMessage($"[CWP 裝備] {character.Name} 不拿 {item.Name}：留給前線的 {fighter.Name}（firstpick）（機制：{GearMechanism}）", Color.LightBlue);
            }
            return true;
        }

        /// <summary>The items kept for the fighters now, with whom (the S-WR sweep and S-GE list it).</summary>
        internal static IReadOnlyDictionary<Item, Character> KeptNow => kept;

        /// <summary>Works out each fighter's top pick per slot (guards first, then the lower &lt;Arm rank&gt;, then weapons skill).</summary>
        private static void RefreshKept(double now)
        {
            keeping = true;
            try
            {
                kept.Clear();
                keptAt = now;
                var fighting = Character.CharacterList.Where(c => c.Inventory != null && Config.IsManagedBot(c) && Fighter(c, out _))
                    .OrderByDescending(Security).ThenBy(ArmRank).ThenByDescending(c => c.GetSkillLevel(WeaponsSkill)).ToList();
                if (fighting.Count == 0) { return; }
                var pool = Item.ItemList.Where(i => !i.Removed && CombatSlot(i) != InvSlotType.None && i.GetRootInventoryOwner() is not Character).ToList();
                foreach (var f in fighting)
                {
                    foreach (var slot in CombatSlots)
                    {
                        // Review fix 2: a slot the planner never changes (a gift, a several-slot suit, diving gear, a record's
                        // armour) keeps nothing for this fighter: else the best armour aboard sat unused all round.
                        var worn = f.Inventory.GetItemInLimbSlot(slot);
                        if (KeptInFight(f, worn) != null) { continue; }
                        Item best = null;
                        float bestScore = float.NegativeInfinity;
                        foreach (var item in pool)
                        {
                            if (CombatSlot(item) != slot || kept.ContainsKey(item) || CombatRefusal(item, ThreatMix.Boarders, Fixes.GearBrokenAt.Value) != null) { continue; }
                            if (Unfit(f, CombatInfo(item)) != null || !Candidate(f, item, Get(f), now)) { continue; }
                            float score = CombatScore(f, item, ThreatMix.Boarders);
                            if (score > bestScore) { best = item; bestScore = score; }
                        }
                        if (best != null && CombatProtection(best, ThreatMix.Boarders) > CombatProtection(worn, ThreatMix.Boarders) + 1f) { kept[best] = f; }
                    }
                }
            }
            finally { keeping = false; }
        }

        /// <summary>
        /// Why the combat planner keeps what <paramref name="f"/> wears in a slot whatever the pool has (null: it may change it;
        /// review fix 2, one rule for CombatGear.PlanFor and firstpick's <see cref="RefreshKept"/>): diving gear, armour a
        /// combat record has on, a player's gift (<see cref="Tidy.IsGiven"/>), or armour the combat measure can't rate (<see cref="UnratedArmour"/>).
        /// </summary>
        internal static string KeptInFight(Character f, Item worn)
        {
            if (worn == null || f == null) { return null; }
            if (DivingGear.IsDivingGear(worn)) { return "潛水裝"; }
            if (CombatGear.HoldsItem(f, worn)) { return "戰備紀錄中"; }
            if (Tidy.IsGiven(worn, f)) { return "玩家給的"; }
            return UnratedArmour(worn) ? "多部位護甲，比不出來" : null;
        }

        /// <summary>A guard for the ratings: a security officer or a bot whose main skill is weapons.</summary>
        private static bool Security(Character c) => c != null && (c.IsSecurity || RoleOf(c).Guard);

        /// <summary>The bot's &lt;Arm rank&gt; (none: last).</summary>
        private static int ArmRank(Character c) => Config.GetProfile(c)?.Arm?.Rank ?? int.MaxValue;

        /// <summary>
        /// Whether the bot is an armour candidate (SPEC 1 ArmourCandidate, the same rule as the combat loadout's): a managed
        /// bot; never a caregiver or fixer; a guard; an ordered fighter; with no guard in the living crew, the lowest &lt;Arm rank&gt;.
        /// </summary>
        internal static bool Fighter(Character c, out string why)
        {
            why = "沒有人";
            if (c == null) { return false; }
            // Cached 1 s: the peace scan asks once per loose item, and the rule scans the crew (R3 review: cache churn).
            double now = Timing.TotalTime;
            if (fighters.TryGetValue(c, out var seen) && now >= seen.At && now - seen.At < 1.0) { why = seen.Why; return seen.Yes; }
            bool yes = CombatRoles.ArmourCandidate(c, out why);
            if (fighters.Count > 64) { fighters.Clear(); }
            fighters[c] = (now, yes, why);
            return yes;
        }

        /// <summary>Armour candidates worked out within the last second (who, yes or no, why).</summary>
        private static readonly Dictionary<Character, (double At, bool Yes, string Why)> fighters = new Dictionary<Character, (double, bool, string)>();
    }
}
