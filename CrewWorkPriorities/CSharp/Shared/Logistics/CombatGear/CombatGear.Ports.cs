// 2.21.3 (R2): what the combat loadout calls in the rest of CWP, in one place: the shared roles (CombatRoles, feature A),
// the armory, and the ratings by the fight's threats (Outfit.CombatScore, feature C).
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
        /// <summary>The managed trip's kind.</summary>
        internal const GearKind Kind = GearKind.Combat;
        /// <summary>The errand lease's source.</summary>
        internal const ErrandSource Source = ErrandSource.CombatGear;
        /// <summary>The mechanism every line names.</summary>
        internal const string Mechanism = Audit.Mechanism.CombatGear;

        private static readonly Identifier WeaponsSkill = "weapons".ToIdentifier();
        /// <summary>The fight's threat mix the planner rates armour by (feature C; set once per planner pass, everyday until then).</summary>
        private static ThreatMix mix = ThreatMix.Everyday;

        /// <summary>Inside our home: in a room of our sub, or of our station while it is home (CombatRoles.Inside).</summary>
        internal static bool Inside(Character c) => CombatRoles.Inside(c);

        /// <summary>Security: the job, or weapons as the main skill (CombatRoles.IsSecurityJob).</summary>
        private static bool Security(Character c) => CombatRoles.IsSecurityJob(c);

        /// <summary>Who puts on armour, the same rule in peace and in a fight (CombatRoles.ArmourCandidate). <paramref name="why"/> in words.</summary>
        internal static bool ArmourCandidate(Character c, out string why) => CombatRoles.ArmourCandidate(c, out why);

        /// <summary>The bot is fighting (CombatRoles.Engaged). <paramref name="enemy"/>: whom (null: none).</summary>
        internal static bool Engaged(Character bot, out Character enemy) => CombatRoles.Engaged(bot, out enemy);

        /// <summary>Something more urgent than the gear trip runs (CombatRoles.CombatBusy).</summary>
        internal static bool CombatBusy(Character bot, float gearPriority) => CombatRoles.CombatBusy(bot, gearPriority);

        /// <summary>
        /// The armory is still arming the bot: a weapon pending or handed over (Armory.Arming), or one of the armory's weapon
        /// trips under way. Weapons come before armour (IB7).
        /// </summary>
        internal static bool Arming(Character bot)
        {
            if (Armory.Arming(bot)) { return true; }
            var manager = ManagerOf(bot);
            return manager != null && Executor.Trips.Active(manager, out var info) != null && info.Kind == GearKind.Arm;
        }

        /// <summary>
        /// Weapon first (IB7): the bot isn't being armed and holds a weapon, or nothing aboard could arm it. Before a boarding
        /// (T2, T3) only a weapon trip under way waits: the armory hands weapons out only when boarded (2.21.3 review: an
        /// unarmed fighter never armoured before contact). Boarded: a loose weapon the armory would give this bot (rated above
        /// 0 by its &lt;Arm&gt;, ammo aboard, not locked to it) waits too, named in the refusal.
        /// </summary>
        internal static bool WeaponFirst(Character bot, double now, out string why)
        {
            why = null;
            if (Arming(bot))
            {
                why = "先拿槍";
                return false;
            }
            if (!WorldState.Boarded) { return true; }
            var arm = Config.GetProfile(bot)?.Arm;
            if (arm == null || Armory.BestUsable(bot, arm, out _) != null) { return true; }
            // Review fix 2: only a weapon the armory would actually hand to this bot waits (none with the armory off or for a
            // bot under a player's order: it never issues to those), and not one already promised to someone else.
            if (!Armory.WouldIssueTo(bot)) { return true; }
            var weapon = Armory.LooseWeapons(now).FirstOrDefault(w => Armory.IsLoose(w) && !Armory.IsLocked(w, bot) && !Armory.Promised(w) &&
                Armory.Rated(arm, w, bot, arm.Ammo, canFetch: true) is float rated && rated > 0f);
            if (weapon != null)
            {
                why = $"還沒拿到槍（{weapon.Name}）";
                return false;
            }
            return true;
        }

        /// <summary>The item's worth in this fight for this fighter (Outfit.CombatScore with the fight's threat mix, feature C).</summary>
        internal static float Score(Character f, Item item) => item == null || item.Removed ? 0f : Outfit.CombatScore(f, item, mix);

        /// <summary>
        /// The fight's mix from the hostiles the crew knows of (IC2): T1 the intruders inside, T2 the closing craft's known
        /// crew, T3 the monster lead. Logged once per fight id by Outfit.FightMix.
        /// </summary>
        private static void RateFight(Submarine craft, double now)
        {
            var known = new List<Character>();
            if (t1) { known.AddRange(WorldState.Intruders.Where(i => i != null && !i.IsDead && Inside(i))); }
            else if (t2 && craft != null) { known.AddRange(Gunnery.KnownHostilesAboard(craft, Submarine.MainSub, now)); }
            if (t3 && Gunnery.Lead is Character lead) { known.Add(lead); }
            mix = Outfit.FightMix(known, fightId.ToString());
        }

        /// <summary>The fight's mix now (the S-GE list and the scenario name it).</summary>
        internal static ThreatMix Mix => mix;

        /// <summary>The bot's objective manager (null for a player or a dead one).</summary>
        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;
    }
}
