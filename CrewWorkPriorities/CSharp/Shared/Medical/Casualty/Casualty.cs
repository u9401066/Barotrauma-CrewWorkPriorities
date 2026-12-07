using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 傷兵後送 (casualty care). Vanilla never takes a badly hurt bot off its work or out of a fight: in play an assistant
    /// at 0% kept welding leaks (out through the hull into the water), kept fighting, and was even sent up as a rear-aid
    /// medic for someone else, until it bled out. Now a managed bot whose own vitality drops below
    /// <see cref="WoundedVitality"/> (or that bleeds hard), while it can still move:
    /// - backs out of any fight (vanilla's retreat: away from the enemy to a safer room);
    /// - lets the work that can wait (leaks, repairs, ammo, turrets, cleanup, treating others, chores) drop below care;
    /// - goes to the nearest free medic (or the acting medic) aboard and waits there to be treated, so the medic doesn't
    ///   chase it through the fight.
    /// Its own first aid (<see cref="SelfAid"/>), fires, diving gear and fleeing still come first. Over once vitality is
    /// back above <see cref="RecoveredVitality"/> and the bleeding has stopped.
    /// With Neurotrauma (2.20.0) its vital signs count too (<see cref="Triage.OffDuty"/>): organ failure, an abdominal
    /// infection, sepsis or an arrest take the bot off duty at any vitality, and it isn't sent back while they last (in
    /// play "stable at 75 %, back to work" was said with the heart, lungs, liver and kidneys at 100). Steering is left too.
    /// </summary>
    internal static class Casualty
    {
        internal static Module Register() => new Module("傷兵後送") { Tick = Update, Reset = Reset };

        internal const float WoundedVitality = 30f;
        private const float RecoveredVitality = 50f;
        private const float StoppedBleeding = 5f;
        /// <summary>What the deferred work drops to: above idling, below everything that matters.</summary>
        internal const float DeferredPriority = 10f;

        /// <summary>Going to the medic: above repairs and the turrets, below orders, fleeing, fires and the downed.</summary>
        internal static float SeekPriority => Math.Min(Config.TopPriority + 0.4f, AIObjectiveManager.LowestOrderPriority - 0.25f);

        private sealed class State
        {
            public double Since;
            public bool Retreated;
            public AIObjectiveSeekCare Seek;
            /// <summary>Taken off duty by Neurotrauma's signs alone; when it first looked fit again (NaN: not yet).</summary>
            public bool BySigns;
            public double FitSince = double.NaN;
        }

        /// <summary>Back from the signs only after looking fit this long (a rising sign flips on and off from second to second).</summary>
        private const double SignsSettle = 10.0;

        private static readonly Dictionary<Character, State> states = new Dictionary<Character, State>();

        public static void Reset() => states.Clear();

        /// <summary>Badly hurt and being looked after by this module.</summary>
        internal static bool IsWounded(Character c) => c != null && states.ContainsKey(c);

        /// <summary>Per bot, from the module tick.</summary>
        public static void Update(AIObjectiveManager manager, Character c)
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            if (!Config.IsManagedBot(c) || c.IsDead || c.IsIncapacitated || Config.GetProfile(c) == null)
            {
                End(c, manager, null);
                return;
            }
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(c);
            bool wounded = states.TryGetValue(c, out var state);
            // Neurotrauma's signs that keep it off duty whatever the vitality (critical, or serious and getting worse).
            var signs = Triage.VitalsOf(c);
            if (wounded)
            {
                bool recovered = Recovered(vitality, c.Bleeding, Triage.Urgent(c), signs);
                if (!recovered || !state.BySigns) { state.FitSince = double.NaN; }
                else if (double.IsNaN(state.FitSince)) { state.FitSince = Timing.TotalTime; }
                if (recovered && state.BySigns && Timing.TotalTime - state.FitSince < SignsSettle) { recovered = false; }
                if (recovered)
                {
                    // What is left doesn't get worse by itself (an old organ damage, gangrene): back to work, the medic knows.
                    End(c, manager, signs.Serious ? $"傷勢穩定了（生命 {vitality:0}%；還有 {signs.Text}，不會自己惡化）→ 回去工作" : $"傷勢穩定了（生命 {vitality:0}%）→ 回去工作");
                    return;
                }
            }
            else
            {
                // Hypoxia alone is for diving gear and fresh air, not for the medic.
                bool fading = Triage.Urgent(c) && c.Oxygen > 50f;
                if (!Unfit(vitality, c.Bleeding, fading, signs)) { return; }
                state = new State { Since = Timing.TotalTime };
                states[c] = state;
                var medic = Caregiver(c);
                bool quiet = signs.OffDuty && vitality >= WoundedVitality && c.Bleeding <= Triage.SevereBleeding && !fading;
                state.BySigns = quiet;
                string how = quiet
                    ? $"傷勢嚴重（{signs.Text}；生命 {vitality:0}%，Neurotrauma 的傷不扣生命"
                    : $"重傷（生命 {vitality:0}%、出血 {c.Bleeding:0}{(Triage.Describe(c) is string left ? $"、{left}" : "")}{(signs.Serious ? $"、{signs.Text}" : "")}";
                DebugConsole.NewMessage($"[CWP 傷兵] {c.Name} {how}，在 {Storage.HullName(c.CurrentHull)}）→ 先退下來" +
                    (medic != null ? $"找 {medic.Name} 治療，手上的工作先放著" : "，船上沒有能治療的人，靠自己身上的藥"), Color.Orange);
                Speech.Say(c, Talk.Help, Topic.Medic, quiet
                    ? (medic != null ? $"我身體很不對勁（{signs.Text}），先退下來找{medic.DisplayName}看！" : $"我身體很不對勁（{signs.Text}），先退下來！")
                    : medic != null ? $"我傷得很重，先退下來找{medic.DisplayName}包紮！" : "我傷得很重，先退下來！", $"cwpwounded{c.ID}", 60f, fresh: true);
            }

            // Out of the fight: vanilla's own retreat (away from the enemy, to a safer room).
            foreach (var combat in manager.Objectives.OfType<AIObjectiveCombat>())
            {
                if (combat.Abandon || combat.Mode == AIObjectiveCombat.CombatMode.Retreat || combat.Enemy == null) { continue; }
                combat.Mode = AIObjectiveCombat.CombatMode.Retreat;
                if (!state.Retreated)
                {
                    state.Retreated = true;
                    DebugConsole.NewMessage($"[CWP 傷兵] {c.Name} 不再和 {combat.Enemy.DisplayName} 纏鬥 → 撤退", Color.Orange);
                }
            }

            // To the medic and wait there (not while walking to a treatment bed: Surgery).
            if (Surgery.Walking(c))
            {
                if (state.Seek != null) { manager.Objectives.Remove(state.Seek); state.Seek = null; }
                return;
            }
            if (Caregiver(c) == null) { return; }
            if (state.Seek == null || !manager.Objectives.Contains(state.Seek))
            {
                state.Seek = new AIObjectiveSeekCare(c, manager);
                manager.AddObjective(state.Seek);
            }
        }

        /// <summary>Taken off duty (pure): badly hurt, bleeding hard, passing out soon, or unfit by Neurotrauma's signs.</summary>
        internal static bool Unfit(float vitality, float bleeding, bool fading, Triage.Vitals signs) =>
            vitality < WoundedVitality || bleeding > Triage.SevereBleeding || fading || signs.OffDuty;

        /// <summary>Back to work (pure): vitality back, bleeding stopped, nothing urgent, no sign that keeps it off duty.</summary>
        internal static bool Recovered(float vitality, float bleeding, bool urgent, Triage.Vitals signs) =>
            vitality >= RecoveredVitality && bleeding < StoppedBleeding && !urgent && !signs.OffDuty;

        private static void End(Character c, AIObjectiveManager manager, string why)
        {
            if (!states.TryGetValue(c, out var state)) { return; }
            states.Remove(c);
            if (state.Seek != null && manager != null) { manager.Objectives.Remove(state.Seek); }
            if (why != null) { DebugConsole.NewMessage($"[CWP 傷兵] {c.Name}：{why}", Color.LightGreen); }
        }

        /// <summary>
        /// Work a badly hurt bot leaves for later: leaks, repairs, ammo, turrets, cleanup, pumping, treating someone else,
        /// CWP's own errands (except suiting up and medicine), and with fire safety fires (unless nobody else can go).
        /// </summary>
        internal static bool Defers(Character c, AIObjective objective)
        {
            if (!IsWounded(c)) { return false; }
            switch (objective)
            {
                case AIObjectiveSeekCare:
                case AIObjectiveWalkToBed:
                case AIObjectiveFindSafety:
                case AIObjectiveFindDivingGear:
                case AIObjectiveCombat:
                    return false;
                // Fire safety: fires are left to others while there's anyone else for the fire team.
                case AIObjectiveExtinguishFires:
                    return FireSafety.WoundedLeaveFires;
                case AIObjectiveRescueAll all:
                    // Treating itself goes on; others wait for someone who isn't bleeding out.
                    return !all.Targets.Contains(c);
                case AIObjectiveFixLeaks:
                case AIObjectiveRepairItems:
                case AIObjectiveLoadItems:
                case AIObjectiveCleanupItems:
                case AIObjectiveCleanupItem:
                case AIObjectivePumpWater:
                case AIObjectiveFightIntruders:
                    return true;
                case AIObjectiveOperateItem op:
                    // The turrets, and the helm (a serious patient steered for 12 minutes in play).
                    return op.Component is Turret || op.Component is Steering;
            }
            if (Managed.TryGet(objective, out var info)) { return info.Kind != GearKind.Dive && !info.Medical; }
            return false;
        }

        /// <summary>The nearest medic (or acting medic) aboard who can treat: not this bot, not badly hurt themselves.</summary>
        internal static Character Caregiver(Character patient)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == patient || !WorldState.IsCaregiver(c) || !WorldState.IsAvailable(c) || IsWounded(c)) { continue; }
                if (c.CurrentHull == null || !WorldState.IsCrewSub(c.Submarine)) { continue; }
                if (!WorldState.HasHands(c, both: true)) { continue; }
                float d = Vector2.DistanceSquared(c.WorldPosition, patient.WorldPosition);
                if (d < bestDistance)
                {
                    best = c;
                    bestDistance = d;
                }
            }
            return best;
        }

        public static string Summary() =>
            states.Count == 0 ? "傷兵後送：沒有" : $"傷兵後送：{string.Join("、", states.Keys.Select(c => $"{c.Name}（生命 {AIObjectiveRescueAll.GetVitalityFactor(c):0}%）"))}";
    }
}
