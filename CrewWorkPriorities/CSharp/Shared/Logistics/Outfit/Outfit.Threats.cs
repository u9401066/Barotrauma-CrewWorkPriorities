using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3 (C, smarter ratings): armour rated for the fight at hand. The fight's mix is the blend of its known hostiles
    /// (<see cref="FightMix(string, IEnumerable{Character})"/>: boarders, husks, monsters by combat strength; never an
    /// unseen one, IC2); <see cref="CombatProtection"/> weighs the item's damage modifiers (the same table as the everyday
    /// score, <see cref="ModifiersOf"/>) by that mix, <see cref="CombatScore"/> adds the guard's weight, condition (a tie-break
    /// in vanilla), quality and speed, and <see cref="CombatRefusal"/> names why an item is never a combat pick (cursed,
    /// worse against the main threat, negative protection, broken: IC1, IC3). In peace the best combat vest or helmet is
    /// kept for the crewmates who fight (<see cref="KeptForFighters"/>, &lt;GearFixes firstpick&gt;, IC5). &lt;GearFixes rating&gt;
    /// off: every combat score uses the everyday mix and condition 1, as 2.21.2 rated.
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>The slots a combat swap changes (single-slot items only), in the planner's order.</summary>
        internal static readonly InvSlotType[] CombatSlots = { InvSlotType.OuterClothes, InvSlotType.Head, InvSlotType.InnerClothes };
        /// <summary>How long the kept-for-fighters list is used before it is worked out again (s).</summary>
        private const double KeptLife = 10.0;
        /// <summary>At most this many logged (item, crewmate) pairs a round.</summary>
        private const int KeptSaidCap = 256;
        private static readonly Identifier FightIntrudersOrder = "fightintruders".ToIdentifier();
        private static readonly Identifier SecurityJob = "securityofficer".ToIdentifier();

        /// <summary>The items kept for a fighter now (item → the fighter), valid until <see cref="keptUntil"/>.</summary>
        private static readonly Dictionary<Item, Character> kept = new Dictionary<Item, Character>();
        private static double keptUntil = double.NegativeInfinity;
        /// <summary>(item, crewmate) refusals already logged and counted this round (M-C1).</summary>
        private static readonly HashSet<(Item, Character)> keptSaid = new HashSet<(Item, Character)>();
        /// <summary>The mix logged per fight id this round (IC2's round log; M-C2 counts the empty ones).</summary>
        private static readonly Dictionary<string, string> fightMixes = new Dictionary<string, string>();

        /// <summary>A new round (from <see cref="EnsureRound"/>): no list kept, nothing logged.</summary>
        private static void ResetThreats()
        {
            kept.Clear();
            keptUntil = double.NegativeInfinity;
            keptSaid.Clear();
            fightMixes.Clear();
        }

        /// <summary>The mix combat scores use: <paramref name="mix"/> with &lt;GearFixes rating&gt; on and something in it; the everyday mix otherwise.</summary>
        internal static ThreatMix Rated(ThreatMix mix) => Fixes.Rating.On && !mix.IsEmpty ? mix : ThreatMix.Everyday;

        /// <summary>One hostile's kind: a human is a boarder, a husk a husk, anything else a monster.</summary>
        internal static ThreatMix MixOf(Character hostile) =>
            hostile != null && hostile.IsHuman ? ThreatMix.Boarders : Husks.IsHusk(hostile) ? ThreatMix.Husks : ThreatMix.Monsters;

        /// <summary>How strong a hostile is for the blend: its combat strength (its vitality when it has none, as the turrets count it).</summary>
        private static float StrengthOf(Character c) => c.Params?.AI?.CombatStrength is float s && s > 0f ? s : c.MaxVitality;

        /// <summary>The hostiles the crew knows of now: the intruders aboard (known through Awareness), else the gunnery's lead outside.</summary>
        internal static IReadOnlyList<Character> KnownHostiles()
        {
            if (WorldState.Intruders.Count > 0) { return WorldState.Intruders; }
            return Gunnery.Lead is Character lead && !lead.IsDead && !lead.Removed ? new[] { lead } : Array.Empty<Character>();
        }

        /// <summary>The mix of this fight from the hostiles the crew knows of now (<see cref="KnownHostiles"/>).</summary>
        internal static ThreatMix FightMix(string fightId) => FightMix(fightId, KnownHostiles());

        /// <summary>
        /// The mix of this fight: the blend of <paramref name="known"/> (the intruders, the hostile craft's known crew, the
        /// alarm's lead; only hostiles the crew knows of, IC2). The first time a fight id is asked this round its mix is logged
        /// ([CWP 裝備]); a fight with no known hostile is counted (M-C2) and rated by the everyday mix, as is every fight
        /// with &lt;GearFixes rating&gt; off.
        /// </summary>
        internal static ThreatMix FightMix(string fightId, IEnumerable<Character> known)
        {
            EnsureRound();
            var hostiles = (known ?? Enumerable.Empty<Character>()).Where(c => c != null && !c.Removed && !c.IsDead).Distinct().ToList();
            var blend = ThreatMix.Blend(hostiles.Select(c => (MixOf(c), StrengthOf(c))).ToList());
            var mix = Rated(blend);
            string id = fightId ?? "";
            if (!fightMixes.ContainsKey(id) && fightMixes.Count < KeptSaidCap)
            {
                fightMixes[id] = blend.Name;
                if (blend.IsEmpty) { Audit.Count(RatingMechanism, "沒有已知敵人的戰鬥"); }
                string how = !Fixes.Rating.On ? "評分開關關閉，照平時組合" : blend.IsEmpty ? "沒有已知的敵人，照平時組合" : $"照 {blend.Name}";
                string who = string.Join("、", hostiles.Take(4).Select(c => c.DisplayName)) + (hostiles.Count > 4 ? $" 等 {hostiles.Count} 個" : "");
                if (Config.IsAuthority) { DebugConsole.NewMessage($"[CWP 裝備] 戰鬥 {id} 的護甲評分：{how}（已知敵人：{(who.Length == 0 ? "無" : who)}；主要威脅 {mix.Main}）（機制：{RatingMechanism}）", Color.LightBlue); }
            }
            return mix;
        }

        /// <summary>The mixes logged this round, per fight id (for the round report and S-WR).</summary>
        internal static IReadOnlyDictionary<string, string> FightMixes => fightMixes;

        /// <summary>
        /// How well the item protects against this mix: 100 × coverage × Σ w (1 − m) / Σ w over the mix's weights (the
        /// everyday protection itself with &lt;GearFixes rating&gt; off); 0 for what isn't single-slot clothing to Outfit
        /// (a bag, diving gear, a lamp); negative when it makes the mix's damage worse.
        /// </summary>
        internal static float CombatProtection(Item item, ThreatMix mix)
        {
            if (item == null) { return 0f; }
            var info = Info(item);
            if (Array.IndexOf(CombatSlots, info.Slot) < 0) { return 0f; }
            if (!Fixes.Rating.On) { return info.Protection; }
            return Protection(ModifiersOf(item.Prefab), Rated(mix));
        }

        /// <summary>A table's protection against a mix (0 with no table or an empty mix).</summary>
        internal static float Protection(WearTable table, ThreatMix mix)
        {
            float total = mix.Total;
            if (table == null || total <= 0f) { return 0f; }
            float shield = 0f;
            for (int i = 0; i < mix.Count; i++) { shield += mix.WeightAt(i) * (1f - table.Of(mix.IdAt(i).ToIdentifier())); }
            return 100f * table.Coverage * shield / total;
        }

        /// <summary>
        /// What the item is worth to <paramref name="fighter"/> in this fight: combat protection × (the guard 1.5, others 1)
        /// × <see cref="Condition"/> + 2 × condition fraction (a tie-break: at most 2 points) + quality × 0.5 + the indoor speed
        /// change × 40 (the guard minds it half). Slots and skills don't count in a fight (the unfit rules still apply).
        /// </summary>
        internal static float CombatScore(Character fighter, Item item, ThreatMix mix)
        {
            if (item == null) { return 0f; }
            var info = Info(item);
            bool guard = Security(fighter);
            return CombatProtection(item, mix) * (guard ? 1.5f : 1f) * Condition(item) + 2f * ConditionShare(item) + item.Quality * 0.5f +
                info.Walk * 40f * (guard ? 0.5f : 1f);
        }

        /// <summary>
        /// Why the item is never a combat pick against this mix (null: it may be): cursed or harmful (<c>Blocked</c>), not
        /// single-slot clothing, worse than nothing against the mix's main threat (multiplier above 1), negative protection,
        /// or broken (condition at or below <paramref name="brokenAtPercent"/>; below 0: not checked).
        /// </summary>
        internal static string CombatRefusal(Item item, ThreatMix mix, float brokenAtPercent = -1f)
        {
            if (item == null) { return "沒有東西"; }
            var info = Info(item);
            if (info.Blocked != null) { return $"禁用：{info.Blocked}"; }
            if (Array.IndexOf(CombatSlots, info.Slot) < 0) { return "不是單件護甲（包包、潛水裝、裝置或多部位）"; }
            var rated = Rated(mix);
            var table = ModifiersOf(item.Prefab);
            if (table != null && rated.Main.Length > 0 && table.Of(rated.Main.ToIdentifier()) > 1f + 0.0001f)
            {
                return $"對主要威脅 {rated.Main} 反而加重（×{table.Of(rated.Main.ToIdentifier()):0.##}）";
            }
            if (CombatProtection(item, rated) < 0f) { return $"防護為負（{CombatProtection(item, rated):0.#}）"; }
            if (brokenAtPercent >= 0f && Broken(item, brokenAtPercent)) { return $"耐久 {ConditionShare(item) * 100f:0}% 不到 {brokenAtPercent:0}%"; }
            return null;
        }

        /// <summary>A security officer (by job, vanilla's IsSecurity) or a bot whose main skill is weapons.</summary>
        private static bool Security(Character c) => c != null && (c.IsSecurity || c.Info?.Job?.Prefab?.Identifier == SecurityJob || RoleOf(c).Guard);

        /// <summary>
        /// &lt;GearFixes firstpick&gt; (IC5): in peace, a crewmate who isn't an armour candidate doesn't take the item that is
        /// a candidate's best combat pick (boarders' mix) for its slot while that candidate wears less there. Counted once per
        /// item and crewmate a round ("留給前線", M-C1) with a [CWP 裝備] line. Outfit's Candidate asks it (wired by R2).
        /// </summary>
        internal static bool KeptForFighters(Item item, Character character)
        {
            if (!Fixes.FirstPick.On || item == null || character == null) { return false; }
            EnsureRound();
            if (!KeptNow(Timing.TotalTime).TryGetValue(item, out var fighter) || fighter == character || fighter.Removed || fighter.IsDead) { return false; }
            if (IsArmourCandidate(character)) { return false; }
            if (keptSaid.Count < KeptSaidCap && keptSaid.Add((item, character)))
            {
                Audit.Count(RatingMechanism, "留給前線");
                if (Config.IsAuthority) { DebugConsole.NewMessage($"[CWP 裝備] {character.Name} 不拿 {item.Name}：留給前線的 {fighter.Name}（機制：{RatingMechanism}）", Color.LightBlue); }
            }
            return true;
        }

        /// <summary>The items kept for fighters now (item → fighter; empty with &lt;GearFixes firstpick&gt; off), for S-WR and the round report.</summary>
        internal static IReadOnlyDictionary<Item, Character> Kept()
        {
            if (!Fixes.FirstPick.On) { return new Dictionary<Item, Character>(); }
            EnsureRound();
            return KeptNow(Timing.TotalTime);
        }

        /// <summary>Whether this crewmate gets armour, for S-WR's list (the §1 rule; R1's CombatRoles.ArmourCandidate after the merge).</summary>
        internal static bool ArmourCandidate(Character c) => IsArmourCandidate(c);

        /// <summary>
        /// The kept list: each armour candidate in rank order (security, lower &lt;Arm rank&gt;, weapons skill) gets, per slot,
        /// the loose item with the best combat score it may wear and Outfit may fetch for it, when that protects better than
        /// what it wears there; one item per candidate per slot, none for two. Worked out at most every <see cref="KeptLife"/> s.
        /// </summary>
        private static Dictionary<Item, Character> KeptNow(double now)
        {
            if (now < keptUntil) { return kept; }
            keptUntil = now + KeptLife;
            kept.Clear();
            var fighters = Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsIncapacitated && IsArmourCandidate(c))
                .OrderByDescending(Security).ThenBy(c => Config.GetProfile(c)?.Arm?.Rank ?? int.MaxValue).ThenByDescending(c => c.GetSkillLevel(WeaponsSkill)).ToList();
            if (fighters.Count == 0) { return kept; }
            var mix = Rated(ThreatMix.Boarders);
            var loose = new List<(Item Item, InvSlotType Slot)>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.GetRootInventoryOwner() is Character) { continue; }
                var info = Info(item);
                if (Array.IndexOf(CombatSlots, info.Slot) < 0 || CombatRefusal(item, mix, BrokenAtDefault) != null || CombatProtection(item, mix) <= 0f) { continue; }
                loose.Add((item, info.Slot));
            }
            foreach (var fighter in fighters)
            {
                var state = Get(fighter);
                foreach (var slot in CombatSlots)
                {
                    var worn = fighter.Inventory?.GetItemInLimbSlot(slot);
                    float wearing = worn == null ? 0f : CombatProtection(worn, mix);
                    Item best = null;
                    float bestScore = float.MinValue;
                    foreach (var (item, itemSlot) in loose)
                    {
                        if (itemSlot != slot || kept.ContainsKey(item) || Unfit(fighter, Info(item)) != null || !Candidate(fighter, item, state, now)) { continue; }
                        float score = CombatScore(fighter, item, mix);
                        if (score > bestScore) { best = item; bestScore = score; }
                    }
                    if (best != null && CombatProtection(best, mix) > wearing + 0.01f) { kept[best] = fighter; }
                }
            }
            return kept;
        }

        /// <summary>
        /// Who gets armour (SPEC §1 ArmourCandidate, the same in peace and in a fight). R1 owns the rule as
        /// CombatRoles.ArmourCandidate; until the merge this is its §1 body: a managed bot; never the medic, a caregiver or
        /// a mechanic/engineer (even ordered); a security officer; a bot ordered to fight intruders; with no security officer
        /// among the living crew (players too), the bots with the lowest &lt;Arm rank&gt; that aren't medics or fixers.
        /// </summary>
        private static bool IsArmourCandidate(Character c)
        {
            if (!Config.IsManagedBot(c) || NeverArmoured(c)) { return false; }
            if (Security(c) || c.CurrentOrders?.Any(o => o?.Identifier == FightIntrudersOrder) == true) { return true; }
            if (Character.CharacterList.Any(o => o != null && !o.IsDead && !o.Removed && o.IsHuman && o.OnOurTeam() && Security(o))) { return false; }
            int RankOf(Character x) => Config.GetProfile(x)?.Arm?.Rank ?? int.MaxValue;
            int mine = RankOf(c);
            if (mine == int.MaxValue) { return false; }
            return mine <= Character.CharacterList.Where(x => Config.IsManagedBot(x) && !NeverArmoured(x)).Select(RankOf).DefaultIfEmpty(int.MaxValue).Min();
        }

        /// <summary>A caregiver (the medic or the one standing in) or a fixer (main skill mechanical or electrical): kept light (IB8).</summary>
        private static bool NeverArmoured(Character c) => WorldState.IsCaregiver(c) || RoleOf(c).Medic || RoleOf(c).Fixer;
    }
}
