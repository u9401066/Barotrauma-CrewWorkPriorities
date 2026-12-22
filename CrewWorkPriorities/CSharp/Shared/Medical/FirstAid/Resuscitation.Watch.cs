using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Saying why a life isn't being saved. Once a second, for every patient of the crew who is down or in arrest with a
    /// rescuer at their side (a managed bot whose rescue is them, within reach): CPR, a life-saver given (anything given,
    /// for someone down without an arrest), one being fetched, the drag to a bed or an operation count as doing something.
    /// After &lt;Resuscitation watch&gt; seconds (10) of none of it, one "[CWP 急救]" line with the reasons and one radio
    /// line from the rescuer ("Roland心跳停止：船上沒有 AED、腎上腺素只剩 1 個在醫療艙，我先 CPR。"), at most once a minute
    /// per patient. In play nobody said a word while a survivor in arrest lay by the bed for 58 s.
    /// </summary>
    internal static partial class Resuscitation
    {
        private sealed class Vigil
        {
            /// <summary>The rescuer reached them (NaN: none at their side).</summary>
            public double Since = double.NaN;
            public double LastAction = double.NegativeInfinity, SaidAt = double.NegativeInfinity;
        }

        private static readonly Dictionary<Character, Vigil> vigils = new Dictionary<Character, Vigil>();
        private const double SayEvery = 60.0;
        private const int Listed = 3;

        private static void ResetWatch() => vigils.Clear();

        private static void WatchPatients(double now)
        {
            foreach (var p in vigils.Keys.Where(c => c.Removed || c.IsDead).ToList()) { vigils.Remove(p); }
            foreach (var p in Character.CharacterList)
            {
                if (p.Removed || p.IsDead || !p.IsHuman || p.CharacterHealth == null) { continue; }
                bool arrest = InArrest(p);
                if ((!arrest && !(p.IsIncapacitated && !Triage.Seizing(p))) || Triage.Held(p) || Patients.KindOf(p) == PatientKind.None)
                {
                    vigils.Remove(p);
                    continue;
                }
                var rescues = Rescues(p);
                if (rescues.Count == 0)
                {
                    vigils.Remove(p);
                    continue;
                }
                if (!vigils.TryGetValue(p, out var v)) { vigils[p] = v = new Vigil(); }
                var near = rescues.Select(r => r.character).FirstOrDefault(c => c.CanInteractWith(p));
                // Still on the way: the clock starts at the patient's side.
                if (near == null)
                {
                    v.Since = double.NaN;
                    continue;
                }
                if (double.IsNaN(v.Since)) { v.Since = now; }
                if (Acting(p, rescues, arrest)) { v.LastAction = now; }
                double idle = now - Math.Max(v.Since, v.LastAction);
                if (idle < Settings.Watch || now - v.SaidAt < SayEvery) { continue; }
                v.SaidAt = now;
                Explain(p, near, arrest, idle);
            }
        }

        /// <summary>The managed bots' first-aid rescues of this patient running now.</summary>
        private static List<AIObjectiveRescue> Rescues(Character p) => Character.CharacterList
            .Where(c => c != p && Config.IsManagedBot(c) && c.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == p)
            .Select(c => ((HumanAIController)c.AIController).ObjectiveManager.CurrentObjective?.SubObjectives.FirstOrDefault() as AIObjectiveRescue)
            .Where(r => r != null).ToList();

        /// <summary>Something that keeps them alive happened this second (see the class).</summary>
        private static bool Acting(Character p, List<AIObjectiveRescue> rescues, bool arrest)
        {
            // 2.22.9 recheck 3 (r3b-1): an operation counts only while someone is at work on it (an incision left alone gets the CPR call;
            // 2.22.10.2 C0: Surgery.HandsOn, which K2 narrows so a surgeon fetching tools no longer silences the call).
            if (CprWithin(p, 1.5) || GivenWithin(p, 2.5, life: arrest) || Surgery.HandsOn(p)) { return true; }
            // Only the breathing stopped, and a bed's ventilation keeps the oxygen up: that is the treatment.
            if (arrest && !CardiacArrest(p) && p.Oxygen >= Surgery.AirwayBelow) { return true; }
            // 2.21.0 g2: a crewmate is bringing the life-saver to the one at CPR (Teamwork.LifeSaver).
            if (Teamwork.LifeSaverComing(p)) { return true; }
            HashSet<Identifier> savers = null;
            foreach (var r in rescues)
            {
                if (Surgery.Dragging(r.character, p)) { return true; }
                var fetch = r.getItemObjective?.IdentifiersOrTags;
                if (fetch == null || fetch.Count == 0) { continue; }
                if (!arrest) { return true; }
                if (savers == null)
                {
                    savers = new HashSet<Identifier>();
                    foreach (var id in LifeAfflictions(p)) { savers.UnionWith(SaversFor(id)); }
                }
                if (fetch.Any(savers.Contains)) { return true; }
            }
            return false;
        }

        private static void Explain(Character p, Character rescuer, bool arrest, double idle)
        {
            watchSaid++;
            string state = ArrestOf(p) ?? "倒地";
            var stock = arrest ? Stock(p, rescuer) : new List<string>();
            string noCpr = WhyNoCpr(p, rescuer);
            bool cprNow = noCpr == null && NeedsCpr(p);
            var parts = new List<string>();
            if (stock.Count > 0) { parts.Add(string.Join("、", stock)); }
            else if (!arrest) { parts.Add(Gives(rescuer, p) ? $"有東西能用卻沒有用（最近給的：{LastGiven(p, false) ?? "沒有"}）" : "身上和船上拿得到的地方都沒有能用的"); }
            if (LastGiven(p, false) is string other && arrest) { parts.Add($"最近給的是 {other}（不是救命的）"); }
            if (noCpr != null) { parts.Add($"沒有 CPR：{noCpr}"); }
            string kind = Patients.KindName(Patients.KindOf(p));
            CrewWorkPriorities.Log.Line($"[CWP 急救] {kind} {p.Name} {state} {idle:0} 秒沒有 CPR、沒有給{(arrest ? "救命的藥" : "東西")}、也沒有去拿｜{string.Join("；", parts)}｜" +
                $"{rescuer.Name} 在旁邊（最近一分鐘：{CareText(p, 60.0)}）", Color.Orange);
            string plan = cprNow ? "我先 CPR" : noCpr != null ? $"沒辦法 CPR（{noCpr}）" : "我先就地撐著";
            string head = stock.Count > 0 ? string.Join("、", stock.Take(Listed)) : parts.FirstOrDefault() ?? "沒有能用的";
            Speech.Say(rescuer, Talk.Alert, Topic.Medic, $"{p.DisplayName}{state}：{head}，{plan}。", $"cwplifewatch{p.ID}", (float)SayEvery, fresh: true);
        }

        /// <summary>
        /// The life-savers for what they have, best first, and where each is: "在我身上", "船上沒有 AED", "腎上腺素只剩 1 個在醫療艙",
        /// "X 船上 3 個但拿不到".
        /// </summary>
        private static List<string> Stock(Character p, Character rescuer)
        {
            var lines = new List<string>();
            var seen = new HashSet<Identifier>();
            foreach (var aff in LifeAfflictions(p))
            {
                foreach (var r in MedicalKnowledge.RemediesFor(aff).Where(r => r.From < 999f && string.IsNullOrEmpty(r.Requires)))
                {
                    if (!seen.Add(r.Item) || !ItemPrefab.Prefabs.ContainsKey(r.Item) || ItemBans.Banned(r.Item) || lines.Count >= Listed + 1) { continue; }
                    string name = ItemName(r.Item);
                    if (AIObjectiveRescue.FindMedicalItem(rescuer.Inventory, r.Item) != null) { lines.Add($"{name}在我身上"); continue; }
                    int aboard = MedicalKnowledge.CountAboard(r.Item);
                    if (aboard == 0) { lines.Add($"船上沒有{name}"); continue; }
                    if (!RescueGate.Reachable(r.Item, rescuer, p)) { lines.Add($"{name}船上 {aboard} 個但拿不到"); continue; }
                    string where = WhereIs(r.Item, p);
                    lines.Add(aboard <= 2 ? $"{name}只剩 {aboard} 個{where}" : $"{name}有 {aboard} 個{where}");
                }
            }
            return lines;
        }

        /// <summary>"在醫療艙的藥櫃" for the nearest one at home not in anyone's hands ("" when none is found).</summary>
        private static string WhereIs(Identifier id, Character p)
        {
            var item = Item.ItemList.Where(i => !i.Removed && i.Prefab.Identifier == id && i.GetRootInventoryOwner() is not Character && HomeScope.IsHome(i.Submarine))
                .OrderBy(i => Vector2.DistanceSquared(i.WorldPosition, p.WorldPosition)).FirstOrDefault();
            if (item == null) { return ""; }
            string room = Storage.HullName(item.CurrentHull);
            return item.RootContainer is Item container ? $"在{room}的{container.Name}" : $"在{room}";
        }

        /// <summary>Why nobody is doing CPR on them now (null: it can be done, or isn't needed).</summary>
        private static string WhyNoCpr(Character p, Character rescuer)
        {
            if (!CardiacArrest(p) && !(RespiratoryArrest(p) && p.Oxygen < Surgery.AirwayBelow) && p.Oxygen >= 0f) { return null; }
            if (!Settings.Cpr && p.Oxygen >= 0f) { return "CPR 設定關閉（<Resuscitation cpr>）"; }
            if (!p.IsIncapacitated) { return "病人還醒著"; }
            if (MedicalKnowledge.Strongest(p, AutoCprId) > 0f) { return null; }
            if (p.SelectedBy != null && p.SelectedBy != rescuer) { return $"{p.SelectedBy.Name} 抓著人"; }
            if (p.OxygenAvailable < 30f) { return "這裡沒有空氣，CPR 沒有效"; }
            if (!rescuer.CanInteractWith(p)) { return $"{rescuer.Name} 不在旁邊"; }
            return null;
        }
    }
}
