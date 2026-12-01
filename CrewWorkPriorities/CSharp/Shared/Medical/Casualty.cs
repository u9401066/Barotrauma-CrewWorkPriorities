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
    /// </summary>
    internal static class Casualty
    {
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
        }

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
            if (wounded)
            {
                if (vitality >= RecoveredVitality && c.Bleeding < StoppedBleeding && !Triage.Urgent(c))
                {
                    End(c, manager, $"傷勢穩定了（生命 {vitality:0}%）→ 回去工作");
                    return;
                }
            }
            else
            {
                // Hypoxia alone is for diving gear and fresh air, not for the medic.
                bool fading = Triage.Urgent(c) && c.Oxygen > 50f;
                if (vitality >= WoundedVitality && c.Bleeding <= Triage.SevereBleeding && !fading) { return; }
                state = new State { Since = Timing.TotalTime };
                states[c] = state;
                var medic = Caregiver(c);
                DebugConsole.NewMessage($"[CWP 傷兵] {c.Name} 重傷（生命 {vitality:0}%、出血 {c.Bleeding:0}{(Triage.Describe(c) is string left ? $"、{left}" : "")}，在 {Storage.HullName(c.CurrentHull)}）→ 先退下來" +
                    (medic != null ? $"找 {medic.Name} 治療，手上的工作先放著" : "，船上沒有能治療的人，靠自己身上的藥"), Color.Orange);
                Speech.Say(c, Talk.Help, Topic.Medic, medic != null ? $"我傷得很重，先退下來找{medic.DisplayName}包紮！" : "我傷得很重，先退下來！", $"cwpwounded{c.ID}", 60f, fresh: true);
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

            // To the medic and wait there.
            if (Caregiver(c) == null) { return; }
            if (state.Seek == null || !manager.Objectives.Contains(state.Seek))
            {
                state.Seek = new AIObjectiveSeekCare(c, manager);
                manager.AddObjective(state.Seek);
            }
        }

        private static void End(Character c, AIObjectiveManager manager, string why)
        {
            if (!states.TryGetValue(c, out var state)) { return; }
            states.Remove(c);
            if (state.Seek != null && manager != null) { manager.Objectives.Remove(state.Seek); }
            if (why != null) { DebugConsole.NewMessage($"[CWP 傷兵] {c.Name}：{why}", Color.LightGreen); }
        }

        /// <summary>
        /// Work a badly hurt bot leaves for later: leaks, repairs, ammo, turrets, cleanup, pumping, treating someone else,
        /// CWP's own errands (except suiting up and medicine).
        /// </summary>
        internal static bool Defers(Character c, AIObjective objective)
        {
            if (!IsWounded(c)) { return false; }
            switch (objective)
            {
                case AIObjectiveSeekCare:
                case AIObjectiveFindSafety:
                case AIObjectiveExtinguishFires:
                case AIObjectiveFindDivingGear:
                case AIObjectiveCombat:
                    return false;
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
                    return op.Component is Turret;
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

    /// <summary>Goes to the nearest medic aboard and waits there to be treated (stands still once the medic is on it).</summary>
    internal sealed class AIObjectiveSeekCare : AIObjective
    {
        private const float CloseEnough = 120f;
        /// <summary>A medic coming for it this close: stop and let them reach it.</summary>
        private const float ComingClose = 600f;

        public override Identifier Identifier { get; set; } = "cwp seek care".ToIdentifier();
        public override bool AllowOutsideSubmarine => true;
        public override bool KeepDivingGearOn => true;
        public override bool ConcurrentObjectives => true;

        private AIObjectiveGoTo goTo;
        private Character medic;
        private bool announced;

        public AIObjectiveSeekCare(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        public override float GetPriority()
        {
            Priority = Casualty.IsWounded(character) && !character.IsIncapacitated ? Casualty.SeekPriority : 0f;
            if (Priority <= 0f) { IsCompleted = true; }
            return Priority;
        }

        public override bool CheckObjectiveState() => !Casualty.IsWounded(character);

        public override void Act(float deltaTime)
        {
            var next = Casualty.Caregiver(character);
            if (next == null)
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                return;
            }
            if (next != medic)
            {
                medic = next;
                RemoveSubObjective(ref goTo);
                announced = false;
            }
            float distance = Vector2.Distance(character.WorldPosition, medic.WorldPosition);
            bool coming = medic.AIController is HumanAIController ai && WorldState.RescueTarget(ai) == character && distance < ComingClose;
            if (distance < CloseEnough || coming || character.SelectedBy != null)
            {
                // Hold still: being treated, or the medic is on the way.
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                return;
            }
            if (!announced)
            {
                announced = true;
                DebugConsole.NewMessage($"[CWP 傷兵] {character.Name} 去找 {medic.Name}（{Storage.HullName(medic.CurrentHull)}，{distance / 100f:0} 公尺）治療", Color.LightBlue);
            }
            var target = medic;
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: true, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: CloseEnough)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    DebugLogWhenFails = false
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => RemoveSubObjective(ref goTo));
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
