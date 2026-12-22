// 2.23.0 K2 (SPEC-2.23.0 §2): the two sides, and the fighter who waits. The strength rule is the outside reinforcement's own
// (Escort.HelpRule on Boarding.ThreatUnits); who fights is CombatRoles', who is armed RescueFight's.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The station's defence: how strong each side is and which bot's fight waits now.</summary>
    internal static partial class StationDefence
    {
        /// <summary>A fighter waits for the others at most this long before it goes in anyway (s) (APPROX A-23.23).</summary>
        private const double GatherLimit = 20.0;
        /// <summary>Fighters who still have to fetch a weapon count for the crew this long after the defence began (s) (APPROX A-23.23).</summary>
        private const double ArmGrace = 45.0;

        /// <summary>Everyone at home who can fight: front-line bots free of a gun and the watch, armed players, armed guards of the station.</summary>
        private static readonly List<Character> fighters = new List<Character>();
        /// <summary>The fighters who carry a weapon now.</summary>
        private static int armedFighters;
        /// <summary>The intruders' weight in armed humans (Boarding.ThreatUnits; a weaker creature counts <see cref="WeakUnits"/>).</summary>
        private static float units;
        /// <summary>The weight of a creature below vanilla's danger floor (one of them alone is no reason to wait) (APPROX A-23.23).</summary>
        private const float WeakUnits = 0.25f;
        /// <summary>Since when each bot's fight has waited for the others (this defence).</summary>
        private static readonly Dictionary<Character, double> waitingSince = new Dictionary<Character, double>();
        /// <summary>Why each bot's fight waits now, as last said (one detail line per change).</summary>
        private static readonly Dictionary<Character, string> heldWhy = new Dictionary<Character, string>();

        /// <summary>Round start, or the defence over: nobody waits.</summary>
        private static void ResetForce()
        {
            fighters.Clear();
            armedFighters = 0;
            units = 0f;
            waitingSince.Clear();
            heldWhy.Clear();
        }

        /// <summary>Both sides this second (only while intruders are known).</summary>
        private static void ReadForce()
        {
            fighters.Clear();
            armedFighters = 0;
            units = 0f;
            if (intruders.Count == 0) { return; }
            foreach (var e in intruders) { units += UnitsOf(e); }
            foreach (var c in Character.CharacterList)
            {
                if (!Fights(c)) { continue; }
                fighters.Add(c);
                if (RescueFight.Armed(c)) { armedFighters++; }
            }
        }

        /// <summary>One intruder's weight.</summary>
        private static float UnitsOf(Character e) => Math.Max(WeakUnits, Boarding.ThreatUnits(e));

        /// <summary>
        /// Can fight for the station now: a front-line bot (CombatRoles) that holds no gun and isn't the sub watch; a player
        /// or one of the station's own people at home with a weapon on them.
        /// </summary>
        private static bool Fights(Character c)
        {
            if (c == null || c.Removed || c.IsDead || c.IsIncapacitated || !c.IsHuman || c.LockHands) { return false; }
            if (Config.IsManagedBot(c)) { return CombatRoles.FrontLine(c, out _) && !Gunnery.HoldsPost(c) && !SubWatch.IsWatch(c); }
            return ((PlayerWatch.IsHuman(c) && Sides.IsCrew(c) && HomeScope.IsAtHome(c)) || HomeScope.IsDweller(c)) && RescueFight.Armed(c);
        }

        /// <summary>
        /// The crew can hold the station: somebody can fight, and the reinforcement's rule doesn't call them outnumbered. For
        /// the first <see cref="ArmGrace"/> s a front-line bot still on its way to a weapon counts.
        /// </summary>
        private static bool CanHold(double now)
        {
            int hands = now - defendingSince < ArmGrace ? fighters.Count : armedFighters;
            return hands > 0 && !Outmatched(units, hands);
        }

        /// <summary>The outside reinforcement's rule (Escort.HelpRule): this weight against this many fighters needs more hands.</summary>
        private static bool Outmatched(float weight, int hands) => Escort.HelpRule(false, 0, (int)Math.Ceiling(weight), hands) != null;

        /// <summary>
        /// The bot's fight loop waits now (PriorityRules gives it 0; a bot attacked still defends itself: vanilla adds that
        /// fight apart from the loop). Only for intruders in the station, never with one on the sub: the crew is withdrawing;
        /// the sub watch keeps the sub; medics and fixers stay behind while someone else can fight; a fighter who would be
        /// outmatched alone waits for the others at its post, at most <see cref="GatherLimit"/> s, and not when one of the
        /// crew is down beside the enemy or a player is already fighting there.
        /// </summary>
        internal static bool HoldsBack(AIObjectiveFightIntruders fight, Character bot)
        {
            if (State != StationDefenceState.Defend || fight == null || bot == null) { return false; }
            Character nearest = null;
            float best = float.MaxValue;
            foreach (var e in fight.Targets)
            {
                if (e == null || e.Removed || e.IsDead) { continue; }
                if (!HomeScope.InStation(e)) { return false; }
                float d = Vector2.DistanceSquared(e.WorldPosition, bot.WorldPosition);
                if (d < best) { (nearest, best) = (e, d); }
            }
            if (nearest == null || SealGuard.Clears(bot)) { return false; }
            string why = WhyWait(bot, nearest);
            if (why == null)
            {
                waitingSince.Remove(bot);
                heldWhy.Remove(bot);
                return false;
            }
            if (!heldWhy.TryGetValue(bot, out string said) || said != why)
            {
                heldWhy[bot] = why;
                Log.Detail(LogArea.Combat, $"[CWP {Tag}] {bot.Name} 先不去打 {nearest.DisplayName}：{why}");
            }
            return true;
        }

        /// <summary>Why this bot doesn't go for <paramref name="enemy"/> now (null: it goes).</summary>
        private static string WhyWait(Character bot, Character enemy)
        {
            if (Withdrawing) { return "打不過，撤回船上"; }
            if (SubWatch.IsWatch(bot)) { return "留船值班"; }
            if (CombatRoles.StaysLight(bot)) { return fighters.Count > 0 ? "有人能打，醫官和技師留在後面" : null; }
            double now = Timing.TotalTime;
            float reach = CombatRoles.EngageRange * CombatRoles.EngageRange;
            int near = 0;
            bool player = false;
            foreach (var f in fighters)
            {
                if (f == bot || Vector2.DistanceSquared(f.WorldPosition, bot.WorldPosition) <= reach) { near++; }
                if (f.IsPlayer && Vector2.DistanceSquared(f.WorldPosition, enemy.WorldPosition) <= reach) { player = true; }
            }
            float weight = 0f;
            foreach (var e in intruders)
            {
                if (Vector2.DistanceSquared(e.WorldPosition, enemy.WorldPosition) <= reach) { weight += UnitsOf(e); }
            }
            if (!waitingSince.TryGetValue(bot, out double since)) { waitingSince[bot] = since = now; }
            int together = Math.Max(1, near);
            return StationDefenceRules.WaitsForOthers(Outmatched(weight, together), together, fighters.Count, CrewDownBy(enemy), player, now - since, GatherLimit)
                ? $"敵人約 {weight:0.#} 人份，身邊只有 {together} 人能打，等另外 {fighters.Count - together} 人" : null;
        }

        /// <summary>One of the crew is down in the enemy's room (then nobody waits: RescueFight).</summary>
        private static bool CrewDownBy(Character enemy)
        {
            var hull = HomeScope.RoomOf(enemy);
            if (hull == null) { return false; }
            foreach (var c in Character.CharacterList)
            {
                if (!c.Removed && !c.IsDead && c.IsHuman && c.CurrentHull == hull && Sides.IsCrew(c) && RescueFight.Defenceless(c)) { return true; }
            }
            return false;
        }
    }
}
