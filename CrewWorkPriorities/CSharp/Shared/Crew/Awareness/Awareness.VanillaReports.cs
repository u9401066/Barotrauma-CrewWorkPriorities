using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Reports made with vanilla's means (by bots or players) spread like a radio call.</summary>
    internal static partial class Awareness
    {
        /// <summary>A report made through the game (player report buttons, vanilla bots' reports): it went out as a chat line.</summary>
        public static void ReportProblemPostfix(Character reporter, Order order, Hull targetHull)
        {
            try { Reported(reporter, order, targetHull); }
            catch (Exception e) { ModLog.Error("Awareness.ReportProblem", e); }
        }

        public static void AddOrderPostfix(Order order, bool __result)
        {
            if (!__result || order == null) { return; }
            lastOrder = (order.OrderGiver, order.Identifier, Timing.TotalTime);
            if (speaking) { return; }
            try { Reported(order.OrderGiver, order, order.TargetEntity as Hull); }
            catch (Exception e) { ModLog.Error("Awareness.AddOrder", e); }
        }

        /// <summary>
        /// The test harness: this crew member reports what is in that room (reportbreach, reportintruders…) as with vanilla's
        /// report buttons, so a scenario doesn't depend on who happens to look into the room.
        /// </summary>
        internal static void Report(Character reporter, string order, Hull hull)
        {
            if (OrderPrefab.Prefabs.TryGet(order.ToIdentifier(), out OrderPrefab prefab)) { Reported(reporter, new Order(prefab, hull, null, reporter), hull); }
        }

        private static void Reported(Character reporter, Order order, Hull hull)
        {
            if (!Enabled || reporter == null || order == null || reporter.IsDead || !reporter.IsOnPlayerTeam) { return; }
            int index = Array.IndexOf(ReportOrders, order.Identifier);
            if (index < 0 || ReportOrders[index].IsEmpty) { return; }
            var kind = (Kind)index;
            var hulls = new HashSet<Hull>();
            if (hull != null) { hulls.Add(hull); }
            else { hulls.UnionWith(reporter.GetVisibleHulls()); }
            if (crew.Count == 0) { GatherCrew(); }
            ChatMessage.CanUseRadio(reporter, out var radio);
            var news = new List<string>();
            var heard = new HashSet<Character>();
            foreach (var e in events.Values)
            {
                if (e.Kind != kind || !(InHulls(e, hulls) || e.Target == reporter)) { continue; }
                // Single player reports run through both AddOrder and ReportProblem: log it once.
                bool fresh = e.Knowers.Add(reporter);
                int told = Tell(reporter, e, radio, heard);
                if (radio != null) { e.Broadcast = true; }
                if (fresh || told > 0) { news.Add(Describe(e)); }
            }
            if (news.Count == 0 || !Config.IsAuthority) { return; }
            DebugConsole.NewMessage($"[CWP] 感知：{reporter.Name} 回報 {Counted(news)} → {(radio != null ? "無線電" : "喊話")}（{heard.Count} 人得知）", Color.LightBlue);
        }

        private static bool InHulls(Event e, HashSet<Hull> hulls)
        {
            if (e.Target is Gap gap) { return gap.linkedTo.Any(l => l is Hull h && hulls.Contains(h)); }
            return e.Hull != null && hulls.Contains(e.Hull);
        }
    }
}
