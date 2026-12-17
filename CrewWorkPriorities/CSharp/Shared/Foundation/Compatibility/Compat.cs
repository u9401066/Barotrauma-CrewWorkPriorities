using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Calls into vanilla whose signature differs between builds of the game. LuaCs compiles mods against the publicized
    /// game it ships (its ModConfig.xml reference assemblies), which can be an older build than the one installed —
    /// LuaCs 1.0.120 shipped 1.15.24 while Steam ran 1.15.33.2. A direct call then either fails to compile (a parameter the
    /// older build lacks) or compiles against a signature the running game no longer has (MissingMethodException at run
    /// time). These go through reflection on the running game instead, matching parameters by name.
    /// </summary>
    internal static partial class Compat
    {
        private static MethodInfo findPath;
        private static ParameterInfo[] findPathParams;
        private static bool findPathLooked;

        /// <summary>
        /// <c>PathFinder.FindPath(Vector2 start, Vector2 end, ...)</c> on whatever build is running (1.15.33 added
        /// <c>startHull</c>; 1.15.24 doesn't have it). Null when the method can't be found or throws.
        /// </summary>
        public static SteeringPath FindPath(PathFinder finder, Vector2 start, Vector2 end, Submarine hostSub, string errorMsg,
            Func<PathNode, bool> nodeFilter = null, Hull startHull = null)
        {
            if (finder == null) { return null; }
            if (!findPathLooked) { LookUpFindPath(); }
            if (findPath == null) { return null; }
            var args = new object[findPathParams.Length];
            for (int i = 0; i < findPathParams.Length; i++)
            {
                var p = findPathParams[i];
                args[i] = p.Name switch
                {
                    "start" => start,
                    "end" => end,
                    "hostSub" => hostSub,
                    "errorMsgStr" => errorMsg,
                    "nodeFilter" => nodeFilter,
                    "startHull" => startHull,
                    _ => Default(p)
                };
                // A renamed parameter in a later build: positions 0/1 are always start/end.
                if (i == 0) { args[i] = start; }
                else if (i == 1) { args[i] = end; }
            }
            try
            {
                return findPath.Invoke(finder, args) as SteeringPath;
            }
            catch (Exception e)
            {
                Log.Problem(LogArea.Other, $"[CWP] FindPath failed: {(e.InnerException ?? e).Message}", Color.Orange);
                return null;
            }
        }

        /// <summary>
        /// <c>AIObjectiveRepairItems.ViableForRepair</c> with the friendly-sub choice CWP used before 1.15.40. That build
        /// dropped the <c>allowInFriendlySubs</c> parameter and always passes false, which would stop home upkeep on our
        /// own outpost. The sub rule is applied here with both flags; vanilla then checks the rest (usable, fire, enemies)
        /// with any sub allowed.
        /// </summary>
        public static bool ViableForRepair(Item item, Character character, HumanAIController ai, bool allowInAnySub, bool allowInFriendlySubs)
        {
            if (item == null || character == null || ai == null) { return false; }
            if (item.Submarine != null && !AIObjective.IsAllowedInSubmarine(item.Submarine, character, allowInAnySub, allowInFriendlySubs)) { return false; }
            return AIObjectiveRepairItems.ViableForRepair(item, character, ai, allowInAnySub: true);
        }

        /// <summary>
        /// 2.22.0: resolves every reflection lookup above once at load (the plugin's OnLoadCompleted) and records it for the
        /// binding report (<see cref="Bindings"/>); the calls then use what was found, as they did when they looked it up
        /// on first use. Records only: a lookup that fails switches off what it switched off before.
        /// </summary>
        internal static void Bind()
        {
            if (bound) { return; }
            bound = true;
            if (!findPathLooked) { LookUpFindPath(); }
            Bindings.Record(FindPathName, BindingKind.Reflection, FindPathOwners, findPath != null,
                findPath != null ? null : "（找不到，遊戲版本不同？）→ 停用：可達性的路徑檢查（FindPath 回傳空：出艙行程、收納、病床的路徑判斷跳過）");
        }

        /// <summary>The lookups were recorded (once per load).</summary>
        private static bool bound;
        /// <summary>The FindPath binding's name in the report.</summary>
        private const string FindPathName = "PathFinder.FindPath(Vector2, Vector2, …)";
        /// <summary>The features that call <see cref="FindPath"/> (the binding's owner).</summary>
        private const string FindPathOwners = "地點移動、分區收納、病床與手術";

        /// <summary>Finds <c>PathFinder.FindPath(Vector2 start, Vector2 end, ...)</c> on the running game, once (said when it is missing).</summary>
        private static void LookUpFindPath()
        {
            findPathLooked = true;
            findPath = typeof(PathFinder).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(m => m.Name == "FindPath")
                .FirstOrDefault(m =>
                {
                    var p = m.GetParameters();
                    return p.Length >= 2 && p[0].ParameterType == typeof(Vector2) && p[1].ParameterType == typeof(Vector2);
                });
            findPathParams = findPath?.GetParameters();
            if (findPath == null) { Log.Problem(LogArea.Other, "[CWP] PathFinder.FindPath(Vector2, Vector2, ...) not found: path checks skipped", Color.Orange); }
        }

        private static object Default(ParameterInfo p)
        {
            if (p.HasDefaultValue && p.DefaultValue != DBNull.Value) { return p.DefaultValue; }
            return p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null;
        }
    }
}
