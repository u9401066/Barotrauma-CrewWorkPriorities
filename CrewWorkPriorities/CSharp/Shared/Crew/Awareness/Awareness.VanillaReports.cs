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
            // A player calling for first aid where a passenger or dweller lies (2.20.7): that one is a patient now, known or not.
            if (kind == Kind.Patient && !reporter.IsBot && Settings.PlayerCalls) { Called(reporter, hulls); }
            foreach (var e in events.Values)
            {
                if (e.Kind != kind || !(InHulls(e, hulls) || e.Target == reporter)) { continue; }
                // Single player reports run through both AddOrder and ReportProblem: log it once.
                bool fresh = e.Knowers.Add(reporter);
                int told = Tell(reporter, e, radio, heard);
                if (radio != null) { e.Broadcast = e.Radioed = true; }
                if (fresh || told > 0) { news.Add(Describe(e)); }
                if ((fresh || told > 0) && kind == Kind.Patient && !reporter.IsBot && Settings.PlayerCalls && e.Target is Character patient && !patient.IsOnPlayerTeam) { ToMedic(reporter, patient, e); }
            }
            if (news.Count == 0 || !Config.IsAuthority) { return; }
            DebugConsole.NewMessage($"[CWP] 感知：{reporter.Name} 回報 {Counted(news)} → {(radio != null ? "無線電" : "喊話")}（{heard.Count} 人得知）", Color.LightBlue);
        }

        /// <summary>A player asked for first aid for this outsider: a patient event while it lasts (<see cref="Asked"/>).</summary>
        private static readonly Dictionary<Character, double> asked = new Dictionary<Character, double>();
        /// <summary>A player's call keeps the one it was about a patient this long (then their wounds decide again).</summary>
        private const double AskHold = 120.0;

        /// <summary>A player asked for first aid for them within <see cref="AskHold"/> s (they are a patient event however light their wounds look).</summary>
        internal static bool Asked(Character c) => c != null && asked.TryGetValue(c, out double until) && Timing.TotalTime < until;

        /// <summary>
        /// The passengers and dwellers the crew looks after (<see cref="CaredPatient"/>) in the rooms a player called first aid
        /// for: each becomes a patient event (if it wasn't one: its wounds may look light) for <see cref="AskHold"/> s.
        /// </summary>
        private static void Called(Character reporter, HashSet<Hull> hulls)
        {
            double now = Timing.TotalTime;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || c.IsOnPlayerTeam || c.CurrentHull == null || !hulls.Contains(c.CurrentHull) || !CaredPatient(c)) { continue; }
                if (asked.Count > 32) { foreach (var gone in asked.Keys.Where(x => x.Removed || x.IsDead || now >= asked[x]).ToList()) { asked.Remove(gone); } }
                asked[c] = now + AskHold;
                if (!events.ContainsKey((Kind.Patient, c))) { Touch(Kind.Patient, c, c.CurrentHull, c.WorldPosition, 0f); }
            }
        }

        /// <summary>
        /// A player's call about a passenger or dweller reaches a medic: one who knows already, else the nearest available
        /// caregiver is told (the call was for them). "[CWP] 感知：玩家 X 回報 乘客 Y → 醫官 Z 得知".
        /// </summary>
        private static void ToMedic(Character reporter, Character patient, Event e)
        {
            var medic = e.Knowers.FirstOrDefault(WorldState.IsCaregiver) ?? WorldState.caregivers
                .Where(m => m != patient && WorldState.IsAvailable(m)).OrderBy(m => Vector2.DistanceSquared(m.WorldPosition, patient.WorldPosition)).FirstOrDefault();
            if (medic != null) { e.Knowers.Add(medic); }
            if (!Config.IsAuthority) { return; }
            string who = HomeScope.IsDweller(patient) ? "居民" : "乘客";
            DebugConsole.NewMessage($"[CWP] 感知：玩家 {reporter.Name} 回報 {who} {patient.Name} → {(medic != null ? $"醫官 {medic.Name} 得知" : "沒有能去的醫官")}", Color.LightBlue);
        }

        private static bool InHulls(Event e, HashSet<Hull> hulls)
        {
            if (e.Target is Gap gap) { return gap.linkedTo.Any(l => l is Hull h && hulls.Contains(h)); }
            return e.Hull != null && hulls.Contains(e.Hull);
        }
    }
}
