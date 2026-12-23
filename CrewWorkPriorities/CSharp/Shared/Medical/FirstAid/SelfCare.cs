using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 自己的傷先等 (own wounds that can wait). Vanilla ranks a bot's first aid on itself by the vitality it is missing: 60-70
    /// for light wounds, above every job. Live run 127: a mechanic with four light cuts in a flooding room treated itself
    /// instead of fetching the diving suit 13 m away and died of the pressure; an engineer at 72 % patched itself up instead
    /// of the junction box damage control had given it. Now wounds that aren't urgent (<see cref="Triage.Urgent"/>: passing
    /// out soon or dying; nor down, nor bleeding hard: vanilla's 90) wait for the diving suit while the bot's room needs
    /// diving gear, fills from its own breaches or its pool of dry rooms fills within <see cref="FloodSoon"/> seconds, and
    /// it is on its way to one (<see cref="SuitFirst"/>; live run 128: before the crew-wide alarm too); and during damage
    /// control, while the bot is well (<see cref="DutyFirst"/>), for its dispatch duty and the fire team, as long as that
    /// job really ranks above it (live run 128: a captain given a junction box he couldn't repair waited for nothing). It
    /// treats itself after that, or as soon as it gets urgent. <see cref="SelfAid"/>
    /// still uses what it carries once it is critical, and a casualty (<see cref="Casualty"/>) still steps back to the
    /// medic: those aren't held back.
    /// </summary>
    internal static partial class SelfCare
    {
        internal static Module Register() => new Module("傷勢讓路") { Reset = Reset };

        /// <summary>Well enough to put its own care off for a duty: vitality (vanilla's measure) at least this much and the profile's selfcare.</summary>
        internal const float DutyVitality = 60f;
        /// <summary>The bot's pool of dry rooms full within this many seconds counts as its room flooding.</summary>
        private const float FloodSoon = 60f;

        /// <summary>Dev harness only: the rule off (the control run of cwp:scenario selfcare).</summary>
        internal static ref bool TestOff => ref Mine.TestOff;

        private static Dictionary<Character, string> waiting => Mine.waiting;
        private static ref int forSuit => ref Mine.forSuit;
        private static ref int forDuty => ref Mine.forDuty;

        public static void Reset()
        {
            waiting.Clear();
            forSuit = forDuty = 0;
            TestOff = false;
            advised.Clear();
        }

        /// <summary>
        /// Its own wounds wait for the diving suit: not urgent, no heavy bleeding (vanilla ranks that 90, above the suit),
        /// its room (or pool) flooding, and on its way to the suit. Checked by cwp:selftest.
        /// </summary>
        internal static bool SuitFirst(bool urgent, float bleeding, bool flooding, bool fetching) => !urgent && bleeding < Triage.HeavyBleeding && flooding && fetching;

        /// <summary>
        /// Its own wounds wait for its damage-control duty or the fire team: that job's objective ranks above the cap
        /// (<paramref name="duty"/>: its priority, 0 without one; a duty the bot doesn't act on is no reason to wait), not
        /// urgent, not a casualty, vitality at least <see cref="DutyVitality"/> and its selfcare threshold, no heavy bleeding.
        /// Checked by cwp:selftest.
        /// </summary>
        internal static bool DutyFirst(bool urgent, bool wounded, float vitality, float selfCare, float bleeding, float duty, float ceiling) =>
            DutyFirst(urgent, wounded, vitality, selfCare, bleeding, duty, ceiling, DutyVitality);

        /// <summary>The same with the bot's own line for well enough (2.21.0: its mind may shift <see cref="DutyVitality"/>, <see cref="DutyAt"/>).</summary>
        internal static bool DutyFirst(bool urgent, bool wounded, float vitality, float selfCare, float bleeding, float duty, float ceiling, float dutyVitality) =>
            duty > ceiling && !urgent && !wounded && vitality >= System.Math.Max(dutyVitality, selfCare) && bleeding < Triage.HeavyBleeding;

        /// <summary>
        /// The highest priority the bot's first aid on itself may have right now (null: as ranked), just below what it
        /// waits for: the diving-suit trip, the fire team's job, its dispatch duty. <paramref name="ranked"/>: its priority so
        /// far, for the log (a change of reason is written once).
        /// </summary>
        internal static float? Ceiling(Character c, AIObjectiveManager manager, float? selfCare, float ranked)
        {
            if (TestOff || !Config.IsAuthority || c == null || manager == null) { return Note(c, null, ranked, null); }
            bool urgent = c.IsIncapacitated || Triage.Urgent(c);
            string why = null;
            float? ceiling = null;
            if (SuitFirst(urgent, c.Bleeding, Flooding(c), Fetching(manager, c)))
            {
                why = "suit";
                ceiling = Executor.Trips.DivePriority - 0.1f;
            }
            if (DamageControl.Active)
            {
                bool fire = FireFighting.Burning && FireFighting.IsAssigned(c);
                float below = fire ? FireFighting.Priority - 0.1f : Dispatch.DutyPriority - 0.1f;
                if (DutyFirst(urgent, Casualty.IsWounded(c), AIObjectiveRescueAll.GetVitalityFactor(c), selfCare ?? 0f, c.Bleeding, JobRank(manager, c, fire), below, DutyAt(c)) && (ceiling == null || below < ceiling))
                {
                    why = fire ? "fire" : "duty";
                    ceiling = below;
                }
            }
            return Note(c, why, ranked, ceiling);
        }

        /// <summary>
        /// How its fire-team job or its dispatch duty ranks in its list right now (the objective it runs through; 0 without
        /// one, or abandoned). An ordered fire-team member's order ranks 60 or more.
        /// </summary>
        private static float JobRank(AIObjectiveManager manager, Character c, bool fire)
        {
            var job = fire ? FireObjective(manager) : Dispatch.On ? Dispatch.DutyObjective(manager, c) : null;
            return job == null || job.Abandon || job.IsCompleted ? 0f : job.Priority;
        }

        /// <summary>The fire team's objective: an extinguishing order, else its own fire fighting.</summary>
        private static AIObjective FireObjective(AIObjectiveManager manager) =>
            manager.CurrentOrders.Select(o => o.Objective).FirstOrDefault(o => o is AIObjectiveExtinguishFires) ?? manager.GetObjective<AIObjectiveExtinguishFires>();

        /// <summary>For the test harness: its fire-team job or dispatch duty ranks above where its own care would be capped.</summary>
        internal static bool DutyAhead(AIObjectiveManager manager, Character c)
        {
            bool fire = DamageControl.Active && FireFighting.Burning && FireFighting.IsAssigned(c);
            float below = fire ? FireFighting.Priority - 0.1f : Dispatch.DutyPriority - 0.1f;
            return (fire || Dispatch.HasDuty(c)) && JobRank(manager, c, fire) > below;
        }

        /// <summary>
        /// Its room needs diving gear (vanilla's line, with CWP's suit rule), its own room fills from its breaches or its pool
        /// of dry rooms fills soon, or it is on its way out of such a room to a suit (<see cref="DivingGear.OwnFlood"/>).
        /// </summary>
        private static bool Flooding(Character c)
        {
            if (DivingGear.OwnFlood(c)) { return true; }
            var hull = c.CurrentHull;
            if (hull == null) { return false; }
            if (c.AIController is HumanAIController ai && ai.NeedsDivingGear(hull, out _)) { return true; }
            return DamageControl.FloodsSoon(hull, FloodSoon);
        }

        /// <summary>On its way to a diving suit or mask (CWP's trip, vanilla's own), or the suit run has it wait for one somewhere it survives.</summary>
        private static bool Fetching(AIObjectiveManager manager, Character c) =>
            DivingGear.FetchingDivingGear(manager, c) || manager.Objectives.Any(o => o is AIObjectiveFindDivingGear && !o.IsCompleted && !o.Abandon) || SuitRun.Owns(c);

        private static float? Note(Character c, string why, float ranked, float? ceiling)
        {
            if (c == null) { return ceiling; }
            bool holds = why != null && ceiling is float top && ranked > top;
            // 2.21.0: the waiting own care is an advisory SelfCare task on the work board (SelfCare.Board.cs).
            Advise(c, holds ? why : null, ranked, ceiling);
            waiting.TryGetValue(c, out string was);
            string now = holds ? why : null;
            if (now == was) { return ceiling; }
            if (now == null) { waiting.Remove(c); }
            else
            {
                if (waiting.Count > 128) { waiting.Clear(); }
                waiting[c] = now;
                if (now == "suit") { forSuit++; } else { forDuty++; }
            }
            string state = $"生命 {AIObjectiveRescueAll.GetVitalityFactor(c):0}%、出血 {c.Bleeding:0}";
            string text = now switch
            {
                "suit" => $"自己的傷不急（{state}），所在的地方在淹水 → 先去穿潛水衣，治療等一下（{ranked:0.0} → {ceiling:0.0}）",
                "fire" => $"自己的傷不急（{state}），在滅火班 → 先滅火，治療等一下（{ranked:0.0} → {ceiling:0.0}）",
                "duty" => $"自己的傷不急（{state}），有損管工作（{Dispatch.DutyName(c)}）→ 先做完，治療等一下（{ranked:0.0} → {ceiling:0.0}）",
                _ => $"回頭處理自己的傷（{state}{(Triage.Urgent(c) ? "，變急了" : "")}）",
            };
            Log.Line($"[CWP 自我治療] {c.Name}：{text}", now == null ? Color.LightGreen : Color.LightBlue);
            return ceiling;
        }

        /// <summary>Waiting right now for that reason ("suit", "fire", "duty"), for the test harness.</summary>
        internal static string Waiting(Character c) => c != null && waiting.TryGetValue(c, out string why) ? why : null;

        /// <summary>For cwp_status.</summary>
        internal static string Summary() =>
            $"傷勢讓路：先穿潛水衣 {forSuit} 次、先做損管或滅火 {forDuty} 次｜等著的 {waiting.Count} 人";
    }
}
