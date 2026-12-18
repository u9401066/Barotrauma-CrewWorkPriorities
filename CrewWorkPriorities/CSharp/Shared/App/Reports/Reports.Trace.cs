using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>cwp_trace: a line in the console whenever a bot switches to another job, and when one of CWP's trips ends and why.</summary>
    internal static partial class Reports
    {
        private static readonly Dictionary<Character, string> lastTrace = new Dictionary<Character, string>();
        /// <summary>When an ending line was last printed for a bot's trip and kind of ending (the same one at most every 30 s).</summary>
        private static readonly Dictionary<(Character, string), double> endingSaid = new Dictionary<(Character, string), double>();
        private const double EndingHold = 30.0;

        public static void ResetTrace()
        {
            lastTrace.Clear();
            endingSaid.Clear();
            Executor.Trips.ResetEndings();
        }

        public static string ToggleTrace()
        {
            Config.Trace = !Config.Trace;
            lastTrace.Clear();
            return Config.Trace
                ? "[CWP] 工作追蹤：開啟（bot 換工作、傷患、待修裝置、反應爐與船況變化都會記錄；結束遊戲後完整記錄會存到 ConsoleLogs 資料夾）"
                : "[CWP] 工作追蹤：關閉";
        }

        /// <summary>Logs a line whenever a managed bot switches to another objective or target.</summary>
        public static void Trace(AIObjectiveManager manager, Character character)
        {
            if (character == null || !Config.IsManagedBot(character)) { return; }
            TraceEndings(manager, character);
            var current = manager.CurrentObjective;
            var sub = current?.SubObjectives.FirstOrDefault();
            string target = sub switch
            {
                AIObjectiveRepairItem repair when repair.Item != null => $" → {repair.Item.Name}",
                AIObjectiveRescue rescue when rescue.Target != null => $" → {rescue.Target.Name}",
                _ => ""
            };
            string key = Executor.Trips.Describe(current) + target;
            if (lastTrace.TryGetValue(character, out var last) && last == key) { return; }
            lastTrace[character] = key;

            if (sub is AIObjectiveRepairItem repairing && repairing.Item != null)
            {
                var item = repairing.Item;
                string loss = DamageControl.IsCritical(item) ? $" 失能{DamageControl.Loss(item) * 100f:0}%{(DamageControl.OnSupplyPath(item) ? " 供電路徑" : "")}" : "";
                target += $"({item.ConditionPercentage:0}%{loss})";
            }
            string job = character.Info?.Job?.Prefab?.Identifier.Value ?? "?";
            var others = manager.Objectives
                .Where(o => o != current && o.Priority > 0)
                .OrderByDescending(o => o.Priority)
                .Take(3)
                .Select(o => $"{Executor.Trips.Describe(o)}={o.Priority:0.#}")
                .ToList();
            Log.Line(
                $"[CWP 追蹤] {character.Name}[{job}]：{Executor.Trips.Describe(current)}{target} p={current?.Priority ?? 0:0.#}｜其次：{(others.Any() ? string.Join(", ", others) : "無")}",
                Microsoft.Xna.Framework.Color.LightGray);
        }

        /// <summary>
        /// One line for each of the bot's managed trips that ended since the last look (Executor.TripEndings.cs): how, what took
        /// over, and how long it ran; the same trip ending the same way is printed at most every 30 s.
        /// </summary>
        private static void TraceEndings(AIObjectiveManager manager, Character character)
        {
            Executor.Trips.Sweep(manager);
            double now = Timing.TotalTime;
            foreach (var ending in Executor.Trips.TakeEndings(character))
            {
                var key = (character, $"{ending.Trip}|{ending.End}");
                if (endingSaid.TryGetValue(key, out double last) && now - last < EndingHold) { continue; }
                if (endingSaid.Count > 512) { endingSaid.Clear(); }
                endingSaid[key] = now;
                Log.Line($"[CWP 追蹤] {character.Name}：{ending.Trip} p={ending.Priority:0.#} 結束：{ending.Describe()}（做了 {ending.At - ending.Started:0} 秒）",
                    Microsoft.Xna.Framework.Color.LightGray);
            }
        }
    }
}
