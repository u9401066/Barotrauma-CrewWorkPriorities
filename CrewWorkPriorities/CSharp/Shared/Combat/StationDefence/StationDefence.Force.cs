// 2.23.0 K2 (SPEC-2.23.0 §2), reviewed: the two sides, and the few cases where a bot's fight waits. When in doubt it fights: a
// wait is once per bot and alarm, and never while anyone of ours in the station is down, was hit lately or is a player on his
// feet. The strength rule is the outside reinforcement's own (Escort.HelpRule on Boarding.ThreatUnits).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The station's defence: how strong each side is and which bot's fight waits now.</summary>
    internal static partial class StationDefence
    {
        /// <summary>A fighter waits for the others at most this long, once per alarm (s) (APPROX A-23.23).</summary>
        private const double GatherLimit = 10.0;
        /// <summary>Fighters who still have to fetch a weapon count for the crew this long after the intruders were first known (s) (APPROX A-23.23).</summary>
        private const double ArmGrace = 45.0;
        /// <summary>The order whose entry in a bot's profile makes it fight intruders.</summary>
        private static readonly Identifier FightIntrudersId = "fightintruders".ToIdentifier();

        /// <summary>Everyone at home who fights intruders: the bots whose profile or order says so, armed players, armed people of the station.</summary>
        private static List<Character> fighters => Mine.fighters;
        /// <summary>The fighters who carry a weapon now.</summary>
        private static ref int armedFighters => ref Mine.armedFighters;
        /// <summary>The intruders' weight in armed humans (Boarding.ThreatUnits; a weaker creature counts <see cref="WeakUnits"/>).</summary>
        private static ref float units => ref Mine.units;
        /// <summary>The weight of a creature below vanilla's danger floor (APPROX A-23.23).</summary>
        private const float WeakUnits = 0.25f;
        /// <summary>Since when these intruders have been known (NaN: none); a second wave starts it again, and with it the arming grace.</summary>
        private static ref double waveSince => ref Mine.waveSince;
        /// <summary>A player of ours is in the station, on his feet.</summary>
        private static ref bool playerThere => ref Mine.playerThere;
        /// <summary>One of the crew (a player too) is down in the station.</summary>
        private static ref bool crewDown => ref Mine.crewDown;
        /// <summary>Someone of ours in the station is down or an intruder hit someone lately: nobody waits.</summary>
        private static ref bool trouble => ref Mine.trouble;
        /// <summary>When each bot first waited for the others in this alarm (kept to its end: one wait).</summary>
        private static Dictionary<Character, double> waitedSince => Mine.waitedSince;
        /// <summary>Why each bot's fight waits now, as last said (one detail line per change).</summary>
        private static Dictionary<Character, string> heldWhy => Mine.heldWhy;

        /// <summary>Round start, or the alarm over: nobody waits.</summary>
        private static void ResetForce()
        {
            fighters.Clear();
            armedFighters = 0;
            units = 0f;
            waveSince = double.NaN;
            playerThere = crewDown = trouble = false;
            waitedSince.Clear();
            heldWhy.Clear();
        }

        /// <summary>Both sides this second (only while intruders are known).</summary>
        private static void ReadForce(double now)
        {
            fighters.Clear();
            armedFighters = 0;
            units = 0f;
            playerThere = crewDown = trouble = false;
            if (intruders.Count == 0)
            {
                waveSince = double.NaN;
                return;
            }
            if (double.IsNaN(waveSince)) { waveSince = now; }
            foreach (var e in intruders)
            {
                units += UnitsOf(e);
                trouble |= HomeScope.AttackedRecently(e);
            }
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsHuman) { continue; }
                bool crew = Sides.IsCrew(c);
                if (HomeScope.InStation(c) && (crew || HomeScope.IsDweller(c)))
                {
                    if (c.IsIncapacitated)
                    {
                        trouble = true;
                        crewDown |= crew;
                    }
                    else if (crew && PlayerWatch.IsHuman(c)) { playerThere = true; }
                }
                if (!Fights(c)) { continue; }
                fighters.Add(c);
                if (RescueFight.Armed(c)) { armedFighters++; }
            }
        }

        /// <summary>One intruder's weight.</summary>
        private static float UnitsOf(Character e) => Math.Max(WeakUnits, Boarding.ThreatUnits(e));

        /// <summary>
        /// Counts for the station's fight: an able bot at home whose profile lists the fight (as the boarding alert calls them:
        /// security, assistants, the captain, mechanics and engineers; one at a gun too) or who was ordered to it; a player
        /// or one of the station's own people at home with a weapon on them.
        /// </summary>
        private static bool Fights(Character c)
        {
            if (c.IsIncapacitated || c.LockHands) { return false; }
            if (Config.IsManagedBot(c)) { return HomeScope.IsAtHome(c) && (CombatRoles.OrderedToFight(c) || ListsFight(Config.GetProfile(c))); }
            return ((PlayerWatch.IsHuman(c) && Sides.IsCrew(c) && HomeScope.IsAtHome(c)) || HomeScope.IsDweller(c)) && RescueFight.Armed(c);
        }

        /// <summary>The profile lists the fight against intruders itself (not as a fallback).</summary>
        private static bool ListsFight(Profile profile)
        {
            if (profile == null) { return false; }
            foreach (var entry in profile.Effective) { if (entry.Order == FightIntrudersId && !entry.IsFallback) { return true; } }
            return false;
        }

        /// <summary>
        /// The crew can hold the station: somebody can fight, and the reinforcement's rule doesn't call them outnumbered. For
        /// the first <see cref="ArmGrace"/> s of a wave a bot still on its way to a weapon counts.
        /// </summary>
        private static bool CanHold(double now)
        {
            int hands = now - waveSince < ArmGrace ? fighters.Count : armedFighters;
            return hands > 0 && !Outmatched(units, hands);
        }

        /// <summary>The outside reinforcement's rule (Escort.HelpRule): this weight against this many fighters needs more hands.</summary>
        private static bool Outmatched(float weight, int hands) => Escort.HelpRule(false, 0, (int)Math.Ceiling(weight), hands) != null;

        /// <summary>
        /// The bot's fight loop waits now (PriorityRules gives it 0, unless a crewmate is down by the enemy or it clears a
        /// breached room; a bot attacked still defends itself: vanilla adds that fight apart from the loop). Only for intruders in
        /// the station, never with one on the sub.
        /// </summary>
        internal static bool HoldsBack(AIObjectiveFightIntruders fight, Character bot)
        {
            if (State != StationDefenceState.Defend || fight == null || bot == null || intruders.Count == 0) { return false; }
            Character nearest = null;
            float best = float.MaxValue;
            foreach (var e in fight.Targets)
            {
                if (e == null || e.Removed || e.IsDead) { continue; }
                if (!HomeScope.InStation(e)) { return false; }
                float d = Vector2.DistanceSquared(e.WorldPosition, bot.WorldPosition);
                if (d < best) { (nearest, best) = (e, d); }
            }
            string why = nearest == null ? null : WhyWait(bot, nearest);
            if (why == null)
            {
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

        /// <summary>
        /// Why this bot doesn't go for <paramref name="enemy"/> now (null: it goes): it is leaving a lost station; it is the sub
        /// watch and someone else can fight; or it is outmatched where it stands while others are on their way, once per alarm
        /// for <see cref="GatherLimit"/> s and not in <see cref="trouble"/> or with a player there.
        /// </summary>
        private static string WhyWait(Character bot, Character enemy)
        {
            if (Withdrawing) { return Leaving(bot) ? "打不過，撤回船上" : null; }
            if (fighters.Count > 1 && SubWatch.IsWatch(bot)) { return "留船值班"; }
            if (trouble || playerThere) { return null; }
            double now = GameClock.Now;
            bool waited = waitedSince.TryGetValue(bot, out double since);
            if (waited && now - since >= GatherLimit) { return null; }
            float reach = CombatRoles.EngageRange * CombatRoles.EngageRange;
            int near = 1;
            foreach (var f in fighters)
            {
                if (f != bot && Vector2.DistanceSquared(f.WorldPosition, bot.WorldPosition) <= reach) { near++; }
            }
            float weight = 0f;
            foreach (var e in intruders)
            {
                if (Vector2.DistanceSquared(e.WorldPosition, enemy.WorldPosition) <= reach) { weight += UnitsOf(e); }
            }
            if (near >= fighters.Count || !Outmatched(weight, near)) { return null; }
            if (!waited) { waitedSince[bot] = now; }
            return $"敵人約 {weight:0.#} 人份，身邊只有 {near} 人能打，等另外 {fighters.Count - near} 人";
        }
    }
}
