using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 戰鬥角色 (2.21.3): who fights hand to hand and who changes into armour, which boarder is armed, who is engaging it,
    /// who is wrapped up with it and who is losing. One implementation each, read by the close combat's coordination (A),
    /// the combat loadout (B) and the armour ratings' first pick (C). Answers are cached for a second (a fight is read every
    /// frame); nothing here changes what a bot does.
    /// </summary>
    internal static partial class CombatRoles
    {
        /// <summary>A crewmate this close to an enemy (px) is wrapped up with it (the same distance as Lanes' TooClose).</summary>
        internal const float TangledWith = 160f;
        /// <summary>An engager is at most this far from its enemy (px).</summary>
        internal const float EngageRange = 1200f;
        /// <summary>How long a role answer is kept (s).</summary>
        private const double RoleCache = 1.0;
        /// <summary>How long an engager list or a player's sight is kept (s).</summary>
        private const double SightCache = 0.5;
        /// <summary>How long a tangle list is kept (s).</summary>
        private const double TangleCache = 0.25;

        private static readonly Identifier FightIntrudersId = "fightintruders".ToIdentifier();
        private static readonly Identifier WeaponsSkill = "weapons".ToIdentifier();
        private static readonly Identifier MechanicalSkill = "mechanical".ToIdentifier();
        private static readonly Identifier ElectricalSkill = "electrical".ToIdentifier();

        /// <summary>Dev hook (the tangle scenario): these bots are front line whatever their job (cleared every round).</summary>
        internal static readonly HashSet<Character> TestFighters = new HashSet<Character>();

        private static readonly Dictionary<Character, (double At, bool Yes, string Why)> frontLine = new Dictionary<Character, (double, bool, string)>();
        private static readonly Dictionary<Character, (double At, bool Yes)> armed = new Dictionary<Character, (double, bool)>();
        private static readonly Dictionary<Character, (double At, List<Character> Who)> engagers = new Dictionary<Character, (double, List<Character>)>();
        private static readonly Dictionary<(Character, Character), (double At, bool Sees)> sight = new Dictionary<(Character, Character), (double, bool)>();
        private static readonly Dictionary<Character, (double At, List<Character> Who)> tangles = new Dictionary<Character, (double, List<Character>)>();
        private static (double At, Character Who) security = (double.NegativeInfinity, null);
        private static (double At, int Rank) lowestRank = (double.NegativeInfinity, int.MaxValue);

        /// <summary>Round start (called by the close combat's reset): forgets every cache, the vitality rings and the test fighters.</summary>
        internal static void Reset()
        {
            TestFighters.Clear();
            frontLine.Clear();
            armed.Clear();
            engagers.Clear();
            sight.Clear();
            tangles.Clear();
            rings.Clear();
            security = (double.NegativeInfinity, null);
            lowestRank = (double.NegativeInfinity, int.MaxValue);
        }

        /// <summary>In a room of our home (our sub, or our station's rooms while joined): A and B act only there.</summary>
        internal static bool Inside(Character c) => c != null && c.CurrentHull != null && HomeScope.IsAtHome(c);

        /// <summary>A crewmate who can act: alive, conscious, of our crew, a human.</summary>
        private static bool Able(Character c) => c != null && !c.Removed && !c.IsDead && !c.IsIncapacitated && c.IsHuman && c.OnOurTeam();

        /// <summary>Security by job: vanilla's security officers, or a job whose primary skill is weapons.</summary>
        internal static bool IsSecurityJob(Character c) => c != null && (c.IsSecurity || c.Info?.Job?.PrimarySkill?.Identifier == WeaponsSkill);

        /// <summary>A fixer: a job whose primary skill is mechanical or electrical.</summary>
        internal static bool IsFixer(Character c)
        {
            var skill = c?.Info?.Job?.PrimarySkill?.Identifier ?? Identifier.Empty;
            return skill == MechanicalSkill || skill == ElectricalSkill;
        }

        /// <summary>A player gave this bot the "fight intruders" order.</summary>
        internal static bool OrderedToFight(Character c) => c?.CurrentOrders?.Any(o => o != null && o.Identifier == FightIntrudersId) == true;

        /// <summary>
        /// Security aboard (mirrors vanilla's fight-loop test, V14): a crew member (bot or player) alive, conscious, of our
        /// crew, inside our home, with a security job. Null: none.
        /// </summary>
        internal static Character SecurityPresent()
        {
            double now = Timing.TotalTime;
            if (now - security.At < RoleCache && (security.Who == null || Able(security.Who))) { return security.Who; }
            var who = Character.CharacterList.FirstOrDefault(c => Able(c) && Inside(c) && IsSecurityJob(c));
            security = (now, who);
            return who;
        }

        /// <summary>
        /// Stays light (no front line, no armour): the medic by job, a fixer, or the bot standing in as the medic
        /// (<paramref name="actingMedic"/>) unless its job is security (2.21.3 review fix 2: with the medic down or a player,
        /// the guard, whose medical skill is the best after the medic's, became the acting medic and never armoured).
        /// </summary>
        internal static bool StaysLight(Character c, Character actingMedic) =>
            c != null && (c.IsMedic || IsFixer(c) || (c == actingMedic && !IsSecurityJob(c)));

        /// <summary><see cref="StaysLight(Character, Character)"/> with this second's acting medic.</summary>
        internal static bool StaysLight(Character c) => StaysLight(c, WorldState.ActingMedic);

        /// <summary>The lowest &lt;Arm rank&gt; among the managed bots with an &lt;Arm&gt; that don't stay light (int.MaxValue: none).</summary>
        internal static int LowestArmRank()
        {
            double now = Timing.TotalTime;
            if (now - lowestRank.At < RoleCache) { return lowestRank.Rank; }
            int rank = int.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || StaysLight(c)) { continue; }
                if (Config.GetProfile(c)?.Arm is ArmEntry arm && arm.Rank < rank) { rank = arm.Rank; }
            }
            lowestRank = (now, rank);
            return rank;
        }

        /// <summary>This bot has an &lt;Arm&gt; of the lowest rank (the fallback fighter when there is no security).</summary>
        private static bool FirstToArm(Character c) =>
            Config.GetProfile(c)?.Arm is ArmEntry arm && !StaysLight(c) && arm.Rank == LowestArmRank();

        /// <summary>
        /// Who may fight hand to hand (A): a managed, able bot inside, first match: a player's fightintruders order; a
        /// caregiver or fixer never; security yes; without security aboard the lowest &lt;Arm rank&gt;; else no. Cached 1 s.
        /// </summary>
        internal static bool FrontLine(Character c, out string why)
        {
            why = "不是我們管的 bot";
            if (!Config.IsManagedBot(c)) { return false; }
            double now = Timing.TotalTime;
            if (frontLine.TryGetValue(c, out var known) && now - known.At < RoleCache)
            {
                why = known.Why;
                return known.Yes;
            }
            bool yes = Decide(c, out why);
            if (frontLine.Count > 64) { frontLine.Clear(); }
            frontLine[c] = (now, yes, why);
            return yes;
        }

        /// <summary>The front-line rule itself (uncached).</summary>
        private static bool Decide(Character c, out string why)
        {
            if (c.IsIncapacitated) { why = "倒下"; return false; }
            if (!Inside(c)) { why = "不在船內"; return false; }
            if (TestFighters.Contains(c)) { why = "測試指定"; return true; }
            if (OrderedToFight(c)) { why = "命令"; return true; }
            if (StaysLight(c)) { why = "醫官／技師不上前線"; return false; }
            if (IsSecurityJob(c)) { why = "保安"; return true; }
            if (SecurityPresent() == null && FirstToArm(c)) { why = $"沒有保安，由{c.Info?.Job?.Name?.Value ?? "這個職務"}頂上"; return true; }
            why = "非戰鬥職務";
            return false;
        }

        /// <summary>A managed bot that isn't front line: it doesn't go hand to hand with an armed boarder while someone shoots.</summary>
        internal static bool IsNonFighter(Character c) => Config.IsManagedBot(c) && !FrontLine(c, out _);

        /// <summary>An item a hostile can hurt with: a melee or ranged weapon component vanilla would fight with.</summary>
        private static bool IsArm(Item i) =>
            (i.GetComponent<MeleeWeapon>()?.CombatPriority ?? 0f) > 0f || (i.GetComponent<RangedWeapon>()?.CombatPriority ?? 0f) > 0f;

        /// <summary>
        /// An enemy the non-fighters keep away from: hostile here, inside our home, and a human holding or carrying a weapon,
        /// or a husk (infection), or anyone with &lt;CombatFixes standasideall&gt;. Cached 1 s.
        /// </summary>
        internal static bool ArmedHostile(Character e)
        {
            if (e == null || e.Removed || e.IsDead) { return false; }
            double now = Timing.TotalTime;
            if (armed.TryGetValue(e, out var known) && now - known.At < RoleCache) { return known.Yes; }
            bool yes = HomeScope.HostileHere(e) && Inside(e) &&
                ((e.IsHuman && e.Inventory?.FindItem(IsArm, recursive: true) != null) || Husks.IsHusk(e) || Fixes.StandAsideAll.On);
            if (armed.Count > 64) { armed.Clear(); }
            armed[e] = (now, yes);
            return yes;
        }

        /// <summary>
        /// A gun vanilla fights with: a ranged weapon with a combat priority above 0 (2.21.3 review fix 2: a loaded syringe
        /// gun counted, so a medic treating someone made every non-fighter stand aside; the same rule as <see cref="IsArm"/>).
        /// </summary>
        internal static bool IsGun(Item w) => (w?.GetComponent<RangedWeapon>()?.CombatPriority ?? 0f) > 0f;

        /// <summary>A gun (<see cref="IsGun"/>) with rounds in it or on <paramref name="g"/> (no fetching).</summary>
        private static bool Loaded(Item w, Character g) => IsGun(w) && Armory.Rounds(w, g, Weapons.Get(w), canFetch: false) > 0f;

        /// <summary>The gun <paramref name="g"/> holds with rounds in it or on it (no fetching), or null.</summary>
        internal static Item LoadedGun(Character g) => g.HeldItems.FirstOrDefault(w => Loaded(w, g));

        /// <summary><paramref name="g"/> carries a loaded gun anywhere on it (in its hands or slots).</summary>
        internal static bool CarriesLoadedGun(Character g) => g?.Inventory?.FindItem(w => Loaded(w, g), recursive: true) != null;

        /// <summary>
        /// <paramref name="g"/> is shooting at <paramref name="e"/>: alive, conscious, of our crew, inside, within 1200 px,
        /// holding a loaded gun, and (a bot) an Offensive or Defensive combat on it or (a player) in sight of it (cached 0.5 s).
        /// </summary>
        internal static bool ArmedEngager(Character g, Character e)
        {
            if (!Able(g) || e == null || !Inside(g)) { return false; }
            if (Vector2.DistanceSquared(g.WorldPosition, e.WorldPosition) > EngageRange * EngageRange || LoadedGun(g) == null) { return false; }
            if (g.IsBot)
            {
                return CurrentCombats(g).Any(o => o.Enemy == e && (o.Mode == AIObjectiveCombat.CombatMode.Offensive || o.Mode == AIObjectiveCombat.CombatMode.Defensive));
            }
            double now = Timing.TotalTime;
            if (sight.TryGetValue((g, e), out var s) && now - s.At < SightCache) { return s.Sees; }
            bool sees = g.CanSeeTarget(e);
            if (sight.Count > 64) { sight.Clear(); }
            sight[(g, e)] = (now, sees);
            return sees;
        }

        /// <summary>
        /// The combats a bot is acting on now: its top-level ones and the combat in its current objective's chain (a fight
        /// loop's current target only: the loop keeps one combat per target but acts on the first).
        /// </summary>
        internal static IEnumerable<AIObjectiveCombat> CurrentCombats(Character c)
        {
            var m = (c?.AIController as HumanAIController)?.ObjectiveManager;
            if (m == null) { yield break; }
            foreach (var o in m.Objectives)
            {
                if (o is AIObjectiveCombat top && !top.Abandon && top.Enemy != null) { yield return top; }
            }
            var current = m.CurrentObjective;
            for (int depth = 0; current != null && depth < 8; depth++, current = current.CurrentSubObjective)
            {
                if (current is AIObjectiveCombat combat && !combat.Abandon && combat.Enemy != null && !m.Objectives.Contains(combat)) { yield return combat; }
            }
        }

        /// <summary>
        /// The enemies inside our home the crew knows of or fights: the known intruders and every hostile a managed bot's
        /// current combat is on (a boarder fought hand to hand is known to that bot even before the crew's alert has it).
        /// </summary>
        internal static List<Character> FoughtEnemies()
        {
            var list = new List<Character>(WorldState.Intruders.Where(e => e != null && !e.Removed && !e.IsDead && Inside(e)));
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !Inside(c)) { continue; }
                foreach (var o in CurrentCombats(c))
                {
                    var e = o.Enemy;
                    if (!e.Removed && !e.IsDead && !list.Contains(e) && Inside(e) && HomeScope.HostileHere(e)) { list.Add(e); }
                }
            }
            return list;
        }

        /// <summary>Everyone shooting at <paramref name="e"/> (cached 0.5 s).</summary>
        internal static IReadOnlyList<Character> Engagers(Character e)
        {
            if (e == null) { return System.Array.Empty<Character>(); }
            double now = Timing.TotalTime;
            if (engagers.TryGetValue(e, out var known) && now - known.At < SightCache) { return known.Who; }
            var who = Character.CharacterList.Where(g => g != e && ArmedEngager(g, e)).ToList();
            if (engagers.Count > 32) { engagers.Clear(); }
            engagers[e] = (now, who);
            return who;
        }

        /// <summary>Someone other than <paramref name="not"/> is shooting at <paramref name="e"/> (null: nobody).</summary>
        internal static Character EngagerBesides(Character e, Character not) => Engagers(e).FirstOrDefault(g => g != not);

        /// <summary>Conscious crewmates (bots or players) within <see cref="TangledWith"/> of <paramref name="e"/>, <paramref name="s"/> excluded.</summary>
        internal static IReadOnlyList<Character> Tangle(Character e, Character s)
        {
            if (e == null) { return System.Array.Empty<Character>(); }
            double now = Timing.TotalTime;
            if (!tangles.TryGetValue(e, out var known) || now - known.At >= TangleCache)
            {
                var all = Character.CharacterList.Where(c => c != e && Able(c) &&
                    Vector2.DistanceSquared(c.WorldPosition, e.WorldPosition) < TangledWith * TangledWith).ToList();
                if (tangles.Count > 32) { tangles.Clear(); }
                tangles[e] = known = (now, all);
            }
            return s == null || !known.Who.Contains(s) ? known.Who : known.Who.Where(c => c != s).ToList();
        }

        /// <summary>
        /// <paramref name="at"/> is on the far side of <paramref name="e"/> from every crewmate wrapped up with it (or that
        /// crewmate is more than 100 px above or below): a swing from there doesn't cross them (SwingBlocked's side test).
        /// </summary>
        internal static bool FarSide(Vector2 at, Character e, IReadOnlyList<Character> tangle)
        {
            foreach (var t in tangle)
            {
                if ((t.WorldPosition.X - e.WorldPosition.X) * (at.X - e.WorldPosition.X) < 0f) { continue; }
                if (System.Math.Abs(t.WorldPosition.Y - e.WorldPosition.Y) > 100f) { continue; }
                return false;
            }
            return true;
        }

        /// <summary><paramref name="s"/> is on the far side of <paramref name="e"/> from everyone else wrapped up with it.</summary>
        internal static bool FarSide(Character s, Character e) => FarSide(s.WorldPosition, e, Tangle(e, s));
    }
}
