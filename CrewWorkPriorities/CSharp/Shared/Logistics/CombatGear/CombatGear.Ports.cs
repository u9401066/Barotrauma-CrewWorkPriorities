// 2.21.3 (R2): the P0 contracts the combat loadout calls, in one place. While the integrator's P0 and R1/R3 aren't merged,
// these are local bodies by SPEC section 1; on integration each becomes the one-line call named in its summary (impl-R2.md).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3: what the combat loadout asks of the rest of CWP (who may armour, who is fighting, who is busy, who is still
    /// arming, how an item rates for a fight), each behind one member so the shared definitions (SPEC section 1:
    /// CombatRoles, the ratings of feature C) replace them in one place.
    /// </summary>
    internal static partial class CombatGear
    {
        /// <summary>The managed trip's kind: GearKind.Combat (P0 appends it to GearKind as its 14th value).</summary>
        internal const GearKind Kind = (GearKind)13;
        /// <summary>The errand lease's source: ErrandSource.CombatGear (P0: the next value, 27).</summary>
        internal const ErrandSource Source = (ErrandSource)27;
        /// <summary>The mechanism every line names: Audit.Mechanism.CombatGear (P0).</summary>
        internal const string Mechanism = "戰備換裝";

        /// <summary>A crew member's distance (px) to an enemy for <see cref="Engaged"/>, const (SPEC section 1).</summary>
        private const float EngageRange = 1000f;
        private static readonly Identifier FightIntruders = "fightintruders".ToIdentifier();
        private static readonly Identifier WeaponsSkill = "weapons".ToIdentifier();
        private static readonly Identifier MechanicalSkill = "mechanical".ToIdentifier();
        private static readonly Identifier ElectricalSkill = "electrical".ToIdentifier();
        private static readonly Identifier SecurityJob = "securityofficer".ToIdentifier();

        /// <summary>The fighter list of the last second (CombatRoles caches ArmourCandidate 1 s too).</summary>
        private static readonly Dictionary<Character, (bool Yes, string Why)> candidates = new Dictionary<Character, (bool, string)>();
        private static double candidatesAt = double.NegativeInfinity;

        /// <summary>Inside our home (CombatRoles.Inside): in a room of our sub, or of our station while it is home.</summary>
        internal static bool Inside(Character c) => c != null && c.CurrentHull != null && HomeScope.IsAtHome(c);

        /// <summary>A security officer by job, or by weapons as the main skill.</summary>
        private static bool Security(Character c) =>
            c != null && (c.IsSecurity || c.Info?.Job?.Prefab?.Identifier == SecurityJob || c.Info?.Job?.PrimarySkill?.Identifier == WeaponsSkill);

        /// <summary>A mechanic or an engineer (the main skill is mechanical or electrical).</summary>
        private static bool Fixer(Character c) => c?.Info?.Job?.PrimarySkill?.Identifier is Identifier s && (s == MechanicalSkill || s == ElectricalSkill);

        /// <summary>A player gave the bot the fightintruders order.</summary>
        private static bool OrderedToFight(Character c) => c?.CurrentOrders?.Any(o => o?.Identifier == FightIntruders) == true;

        /// <summary>
        /// Who puts on armour (CombatRoles.ArmourCandidate; the same rule in peace and in a fight): a managed bot; a medic or a
        /// fixer never (even ordered); security yes; a fightintruders order yes; with no security among the living crew
        /// (players too, anywhere) the bots with the lowest &lt;Arm rank&gt; yes; else no. <paramref name="why"/> in words.
        /// </summary>
        internal static bool ArmourCandidate(Character c, out string why)
        {
            double now = Timing.TotalTime;
            if (now - candidatesAt >= 1.0 || now < candidatesAt)
            {
                candidates.Clear();
                candidatesAt = now;
            }
            if (c != null && candidates.TryGetValue(c, out var known))
            {
                why = known.Why;
                return known.Yes;
            }
            bool yes = Decide(c, out why);
            if (c != null) { candidates[c] = (yes, why); }
            return yes;
        }

        /// <summary>The rule of <see cref="ArmourCandidate"/>, uncached.</summary>
        private static bool Decide(Character c, out string why)
        {
            why = "不是受管理的 bot";
            if (c == null || c.IsDead || !Config.IsManagedBot(c)) { return false; }
            if (WorldState.IsCaregiver(c) || Fixer(c))
            {
                why = "醫官／技師維持輕裝";
                return false;
            }
            if (Security(c))
            {
                why = "保安";
                return true;
            }
            if (OrderedToFight(c))
            {
                why = "命令";
                return true;
            }
            if (Character.CharacterList.Any(o => o != null && !o.Removed && !o.IsDead && o.OnOurTeam() && Security(o)))
            {
                why = "非戰鬥職務";
                return false;
            }
            var arm = Config.GetProfile(c)?.Arm;
            int lowest = int.MaxValue;
            foreach (var o in Character.CharacterList)
            {
                if (o == null || o.IsDead || !Config.IsManagedBot(o) || WorldState.IsCaregiver(o) || Fixer(o)) { continue; }
                if (Config.GetProfile(o)?.Arm is ArmEntry other) { lowest = Math.Min(lowest, other.Rank); }
            }
            if (arm != null && arm.Rank == lowest)
            {
                why = $"沒有保安，由 {c.Info?.Job?.Name ?? c.Name} 頂上";
                return true;
            }
            why = arm == null ? "沒有保安，但設定檔沒有 <Arm>" : $"沒有保安，由順位 {lowest} 的人頂上";
            return false;
        }

        /// <summary>The bot's combat objectives, top-level or under the fight loop.</summary>
        private static IEnumerable<AIObjectiveCombat> Combats(AIObjectiveManager manager) =>
            manager == null ? Enumerable.Empty<AIObjectiveCombat>() :
            manager.Objectives.SelectMany(o => o.GetSubObjectivesRecursive(includingSelf: true)).OfType<AIObjectiveCombat>().Where(o => !o.Abandon && !o.IsCompleted);

        /// <summary>
        /// The bot is fighting (CombatRoles.Engaged): a combat objective whose enemy is within 1000 px and seen or in its room,
        /// or a known intruder in its room. <paramref name="enemy"/>: whom (null: none).
        /// </summary>
        internal static bool Engaged(Character bot, out Character enemy)
        {
            enemy = null;
            if (bot == null) { return false; }
            foreach (var combat in Combats(ManagerOf(bot)))
            {
                var e = combat.Enemy;
                if (e == null || e.Removed || e.IsDead) { continue; }
                if (Microsoft.Xna.Framework.Vector2.Distance(e.WorldPosition, bot.WorldPosition) > EngageRange) { continue; }
                if ((e.CurrentHull != null && e.CurrentHull == bot.CurrentHull) || bot.CanSeeTarget(e))
                {
                    enemy = e;
                    return true;
                }
            }
            foreach (var i in WorldState.Intruders)
            {
                if (i == null || i.IsDead || i.Removed || i.CurrentHull == null || i.CurrentHull != bot.CurrentHull) { continue; }
                enemy = i;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Something more urgent than the gear trip runs (CombatRoles.CombatBusy): a combat objective above
        /// <paramref name="gearPriority"/> (vanilla's top-level fight is 91-100), or a current objective at or above it that
        /// isn't this feature's own (the seal guard, the recall, the life-saver, an order).
        /// </summary>
        internal static bool CombatBusy(Character bot, float gearPriority)
        {
            var manager = ManagerOf(bot);
            if (manager == null) { return false; }
            if (Combats(manager).Any(c => c.Priority > gearPriority)) { return true; }
            var current = manager.CurrentObjective;
            return current != null && current.Priority >= gearPriority && !Ours(current);
        }

        /// <summary>The objective is one of this feature's trips.</summary>
        private static bool Ours(AIObjective objective) => Managed.TryGet(objective, out var info) && info.Kind == Kind;

        /// <summary>
        /// The armory is still arming the bot (Armory.Arming, P0: a weapon pending or handed over): a weapon trip of the armory
        /// under way. Weapons come before armour (IB7).
        /// </summary>
        internal static bool Arming(Character bot)
        {
            var manager = ManagerOf(bot);
            return manager != null && Managed.Active(manager, out var info) != null && info.Kind == GearKind.Arm;
        }

        /// <summary>
        /// Weapon first (IB7): the bot isn't being armed and holds a weapon, or nothing aboard could arm it (no &lt;Arm&gt; in its
        /// profile, or no loose weapon it may open).
        /// </summary>
        internal static bool WeaponFirst(Character bot, double now, out string why)
        {
            why = null;
            if (Arming(bot))
            {
                why = "先拿槍";
                return false;
            }
            var arm = Config.GetProfile(bot)?.Arm;
            if (arm == null || Armory.BestHeld(bot, arm, out _) != null) { return true; }
            if (Armory.LooseWeapons(now).Any(w => Armory.IsLoose(w) && !Armory.IsLocked(w, bot)))
            {
                why = "還沒拿到槍";
                return false;
            }
            return true;
        }

        /// <summary>
        /// The item's worth in a fight for this fighter (Outfit.CombatScore with the fight's threat mix, feature C; until it is
        /// merged, Outfit.GearValue: the everyday protection, security's half again, wear as a tie-break, quality, slowdown).
        /// </summary>
        internal static float Score(Character f, Item item) => item == null || item.Removed ? 0f : Outfit.GearValue(f, item);

        /// <summary>The bot's objective manager (null for a player or a dead one).</summary>
        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;
    }
}
