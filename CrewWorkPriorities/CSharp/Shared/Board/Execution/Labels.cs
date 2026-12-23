// 2.22.2 K4 (SPEC-2.22.2.md §2.7 "Labels"; contract C0). The table is App/ObjectiveLabels.cs (connected through For); the
// signatures of Stamp and Original are frozen. Lint R21: an objective's Identifier is assigned only in this file.
// Ref R20: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb), BarotraumaClient/ClientSource/GameSession/CrewManager.cs
// CreateObjectiveIcon/GetObjectiveIconTooltip (lines 1887-1914) and Characters/CharacterNetworking.cs (519-526): the client
// draws a bot's crew-list icon from the current objective's Identifier and Option looked up as an order prefab (idea only).
using Barotrauma;
using System;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The crew-list labels (SPEC-2.22.2 §2.7): CWP's objectives and actuated work carry a vanilla order's identifier (or a
    /// hidden CWP order's) so the client's crew list shows an icon; no order is given. The server sends the current
    /// objective's Identifier and Option when it changes (AIObjectiveManager.GetCurrentObjective, ds 87397; Character
    /// ServerWrite, ds 4509); the client looks the identifier up as an order prefab (CrewManager.CreateObjectiveIcon, Ref R20).
    /// Vanilla reads an objective's Identifier nowhere else (the autonomous objectives are matched by their job prefab's
    /// identifier, ds 87325); CWP's own readers skip a labelled objective first (Executor.CwpOwned).
    /// &lt;ActuatorFixes labels="false"&gt;: nothing is stamped (the identifiers stay the objectives' own, as in 2.22.1).
    /// </summary>
    internal static partial class Labels
    {
        /// <summary>The label of a CWP objective (App/ObjectiveLabels.cs; Board can't name the features). Empty: none.</summary>
        internal static Func<AIObjective, Identifier> For;
        /// <summary>2.22.8 (C0, SPEC-2.22.8 §3.1; K1): AIObjectiveFireTeam's own identifier (vanilla's is "extinguish fire").</summary>
        internal static readonly Identifier FireTeam = "cwp fire team".ToIdentifier();
        /// <summary>2.22.8 (C0, §3.2; K2): AIObjectiveDoor's own identifier (the one door executor, Close and Open).</summary>
        internal static readonly Identifier Door = "cwp door".ToIdentifier();

        /// <summary>An objective's identifier before it was stamped.</summary>
        private sealed class Was
        {
            /// <summary>The identifier.</summary>
            public Identifier Identifier;
        }

        /// <summary>The originals of the stamped objectives (weak: a finished objective is collected with its entry).</summary>
        private static ConditionalWeakTable<AIObjective, Was> originals => Lasting.originals;
        /// <summary>Objectives stamped this round (the smoke check and the round line).</summary>
        internal static int Stamped { get => Mine.Stamped; private set => Mine.Stamped = value; }

        /// <summary>
        /// Sets the label of every objective of <paramref name="manager"/> that has one in the table. Called from the safe
        /// point (WorkBoard.Apply, the bot's SortObjectives prefix), before vanilla picks and sends the current objective.
        /// Only CWP's own objectives (Executor.CwpOwned): a vanilla profile task keeps vanilla's identifier.
        /// </summary>
        public static void Stamp(AIObjectiveManager manager)
        {
            if (manager == null || For == null || !Fixes.ActuatorLabels.On) { return; }
            var list = manager.Objectives;
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                if (o == null || o.IsCompleted || o.Abandon || originals.TryGetValue(o, out _) || !Executor.CwpOwned(o)) { continue; }
                Identifier label = For(o);
                if (label.IsEmpty || !Set(o, label)) { continue; }
                // Stamped while already current (added by a module after the last sort): vanilla sends the current objective only
                // when it changes (ds 87397), so the client gets the label the way vanilla sends it.
                if (o == manager.CurrentObjective && manager.CurrentOrder == null && GameMain.NetworkMember is { IsServer: true } net)
                {
                    net.CreateEntityEvent(o.character, new Character.ObjectiveManagerStateEventData(AIObjectiveManager.ObjectiveType.Objective));
                }
            }
        }

        /// <summary>
        /// Labels an actuated objective at its start (the actuation's Label). The Option is the objective's own (vanilla's
        /// Option is a readonly field set by its constructor: the actuation's Make passes it there); <paramref name="option"/>
        /// is checked against it once, as a self-check.
        /// </summary>
        internal static void Apply(AIObjective objective, Identifier label, Identifier option)
        {
            if (objective == null || label.IsEmpty || !Fixes.ActuatorLabels.On || originals.TryGetValue(objective, out _)) { return; }
            Set(objective, label);
            if (!option.IsEmpty && objective.Option != option)
            {
                Log.Problem(LogArea.Board, $"[CWP 執行器] 標籤 {label} 的選項應是 {option}，目標建成 {objective.Option}（列表圖示可能不對）");
            }
        }

        /// <summary>Stamps one objective, keeping its own identifier; false: it already had that identifier.</summary>
        private static bool Set(AIObjective objective, Identifier label)
        {
            if (objective.Identifier == label) { return false; }
            originals.Add(objective, new Was { Identifier = objective.Identifier });
            objective.Identifier = label;
            Stamped++;
            return true;
        }

        /// <summary>The identifier the objective had before it was stamped (its own when it never was).</summary>
        public static Identifier Original(AIObjective objective) =>
            objective == null ? Identifier.Empty : originals.TryGetValue(objective, out var was) ? was.Identifier : objective.Identifier;

        /// <summary>The objective carries a CWP label (it was stamped).</summary>
        internal static bool IsStamped(AIObjective objective) => objective != null && originals.TryGetValue(objective, out _);

        /// <summary>Round start: the count (the table's entries go with their objectives).</summary>
        internal static void Reset() => Stamped = 0;
    }
}
