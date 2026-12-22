using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Which items are treatment stations, recognised by what they do (an effect on nearby characters that gives
    /// medical.xml's &lt;Station state&gt;), never by name; where they are aboard, what counts as "at the bed" (within the
    /// effect's range of the item and in the same room: the range is a circle through walls and ceilings), whether the bed
    /// and the way to it are safe, and which bed a patient goes to.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>One station aboard (rebuilt every 5 s).</summary>
        internal sealed class Station
        {
            public Item Item;
            public float Range;
            public Hull Hull;
            public bool Ventilates, SameHullOnly, Conditional;
            /// <summary>This instance can be lain on now (selectable Controller, not flipped or locked). Re-read every rebuild.</summary>
            public bool CanLie;
            /// <summary>AllowPuttingInOtherCharacters (Neurotrauma's operating table): used in phase 3 only.</summary>
            public bool TakesOthers;
            public double SuspectUntil;
            /// <summary>Where a carrier heads: the path node in the bed's room nearest its centre (else the item).</summary>
            public ISpatialEntity Spot;
            public Controller Controller;
        }

        /// <summary>What a prefab's effects make it (cached per prefab; null: not a station).</summary>
        private sealed class Kind
        {
            public float Range;
            public bool Ventilates, SameHullOnly, Conditional, TakesOthers;
            /// <summary>Only to the one lying on it (Neurotrauma's bunks): not used in phase 1.</summary>
            public bool LieOn;
            public string Source = "";
        }

        private static readonly Dictionary<ItemPrefab, Kind> kinds = new Dictionary<ItemPrefab, Kind>();
        private static readonly List<Station> stations = new List<Station>();
        private static readonly HashSet<Item> suspectSaid = new HashSet<Item>();
        /// <summary>Most patients parked by one station (the K-01 bed's circle is about 3.8 m wide).</summary>
        private const int Capacity = 2;
        /// <summary>A path node this far from the centre (share of the range) still counts as the bed's spot.</summary>
        private const float SpotShare = 0.6f;

        internal static IReadOnlyList<Station> Stations => stations;

        private static Kind KindOf(Item item)
        {
            if (kinds.TryGetValue(item.Prefab, out var known)) { return known; }
            var row = MedicalKnowledge.Station;
            Kind kind = null;
            if (row != null && item.statusEffectLists != null)
            {
                foreach (var type in new[] { ActionType.OnNotContained, ActionType.Always, ActionType.OnActive })
                {
                    if (!item.statusEffectLists.TryGetValue(type, out var effects)) { continue; }
                    foreach (var e in effects)
                    {
                        if (e.Afflictions == null || !e.Afflictions.Any(a => a.Identifier == row.State)) { continue; }
                        bool human = e.TargetIdentifiers == null || e.TargetIdentifiers.Count == 0 || e.TargetIdentifiers.Contains("human".ToIdentifier());
                        if (type != ActionType.OnActive && e.HasTargetType(StatusEffect.TargetType.NearbyCharacters) && human && e.Range > 0f)
                        {
                            kind ??= new Kind();
                            kind.LieOn = false;
                            kind.Range = Math.Max(kind.Range, e.Range);
                            kind.SameHullOnly |= e.OnlySameHull;
                            kind.Conditional |= e.HasConditions;
                            kind.Source = $"{type}／附近的人／{e.Range:0} px";
                        }
                        else if (type == ActionType.OnActive && e.HasTargetType(StatusEffect.TargetType.Character) && kind == null)
                        {
                            kind = new Kind { LieOn = true, Source = "OnActive／躺上去的人" };
                        }
                    }
                }
                if (kind != null && !kind.LieOn && !row.Ventilation.IsEmpty)
                {
                    kind.Ventilates = new[] { ActionType.OnNotContained, ActionType.Always }.Any(t => item.statusEffectLists.TryGetValue(t, out var list) &&
                        list.Any(e => e.HasTargetType(StatusEffect.TargetType.NearbyCharacters) && e.Afflictions != null && e.Afflictions.Any(a => a.Identifier == row.Ventilation)));
                }
                if (kind != null) { kind.TakesOthers = item.GetComponent<Controller>()?.AllowPuttingInOtherCharacters == true; }
            }
            kinds[item.Prefab] = kind;
            return kind;
        }

        /// <summary>Every station at home (our subs, our station's medbay while it is home), lying free or attached (not carried, not in a container).</summary>
        private static void RefreshStations()
        {
            var old = stations.ToDictionary(s => s.Item);
            stations.Clear();
            if (MedicalKnowledge.Station == null) { return; }
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.ParentInventory != null || item.CurrentHull == null || !HomeScope.IsHome(item.Submarine)) { continue; }
                if (KindOf(item) is not Kind kind || kind.LieOn) { continue; }
                var controller = item.GetComponent<Controller>();
                var s = old.TryGetValue(item, out var was) ? was : new Station { Item = item };
                s.Range = kind.Range;
                s.Hull = item.CurrentHull;
                s.Ventilates = kind.Ventilates;
                s.SameHullOnly = kind.SameHullOnly;
                s.Conditional = kind.Conditional;
                s.TakesOthers = kind.TakesOthers;
                s.Controller = controller;
                s.CanLie = controller != null && controller.CanBeSelected && !item.NonInteractable && !item.NonPlayerTeamInteractable &&
                    !(controller.NonInteractableWhenFlippedY && item.FlippedY) && !(controller.NonInteractableWhenFlippedX && item.FlippedX);
                s.Spot = WayPoint.WayPointList.Where(w => w.CurrentHull == s.Hull && w.SpawnType == SpawnType.Path && w.Ladders == null &&
                        Vector2.Distance(w.WorldPosition, item.WorldPosition) < s.Range * SpotShare)
                    .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, item.WorldPosition)).FirstOrDefault() ?? (ISpatialEntity)item;
                stations.Add(s);
            }
        }

        /// <summary>The test harness: the stations aboard now.</summary>
        internal static IReadOnlyList<Station> RefreshNow()
        {
            RefreshStations();
            return stations;
        }

        /// <summary>The test harness: what this item's effects make it.</summary>
        internal static (bool Station, float Range, bool Ventilates, bool SameHullOnly, bool Conditional, bool TakesOthers, bool LieOn) Recognise(Item item) =>
            KindOf(item) is Kind k ? (true, k.Range, k.Ventilates, k.SameHullOnly, k.Conditional, k.TakesOthers, k.LieOn) : (false, 0f, false, false, false, false, false);

        internal static Vector2 Centre(Station s) => s.Item.WorldPosition;

        /// <summary>The same room: the bed's hull, or one joined to it by an open gap without a door (one room split in two hulls).</summary>
        internal static bool SameRoom(Hull h, Station s)
        {
            if (h == null || s?.Hull == null) { return false; }
            if (h == s.Hull) { return true; }
            return !s.SameHullOnly && OneRoom(h, s.Hull);
        }

        private static bool AtBed(Character c, Station s, float share) => c != null && AtBed(c.CurrentHull, c.WorldPosition, s, share);

        private static bool AtBed(Hull h, Vector2 at, Station s, float share) =>
            s != null && SameRoom(h, s) && Vector2.Distance(at, Centre(s)) < s.Range * share;

        internal static bool Arrived(Character c, Station s) => AtBed(c, s, Settings.Reach);
        internal static bool Kept(Character c, Station s) => AtBed(c, s, Settings.Keep);
        internal static bool InZone(Character c) => c != null && stations.Any(s => Kept(c, s));

        /// <summary>Someone lying at <paramref name="at"/> in <paramref name="h"/> is within a station's whole range, in its room.</summary>
        internal static bool CoversAt(Hull h, Vector2 at) => stations.Any(s => AtBed(h, at, s, 1f));

        /// <summary>
        /// Already getting a station's effect where they are: its state (safe surgery with Neurotrauma) on them, in a
        /// station's room within its whole range. Not through a floor: the circle reaches the room above, and in live run 133
        /// patients lying upstairs at 196 px counted as covered (no transfer) until a nudge took them 9 px out 20 s later;
        /// nothing keeps anyone there (the guard and the drift check go by the room). Nor anaesthesia's own safe surgery.
        /// </summary>
        internal static bool Covered(Character c) =>
            MedicalKnowledge.Station is MedicalKnowledge.StationRow row && c != null && CoversAt(c.CurrentHull, c.WorldPosition) && MedicalKnowledge.Strongest(c, row.State) > 0f;

        /// <summary>The nearest station whose range they are in, in the same room (null: none).</summary>
        internal static Station NearestStation(Character c) =>
            c == null ? null : stations.Where(s => AtBed(c, s, 1f)).OrderBy(s => Vector2.DistanceSquared(c.WorldPosition, Centre(s))).FirstOrDefault();

        /// <summary>How pressing a need is for a place by the bed: ventilation 0, shock 1, surgery 2 (no need: the least).</summary>
        private static int Rank(Need n) => n == null ? 3 : n.Ventilation ? 0 : n.Surgical ? 2 : 1;

        /// <summary>
        /// Patients parked by this station or being carried to it, besides <paramref name="except"/>, counted against a
        /// newcomer with <paramref name="need"/>: only those with a need as pressing or more (someone parked for surgery
        /// doesn't keep out respiratory arrest), and not a conscious bot still walking there (it isn't there yet).
        /// </summary>
        private static List<Character> Occupants(Station s, Character except, Need need = null) =>
            jobs.Values.Where(j => j.Station == s && j.Patient != except && !j.Patient.Removed && !j.Patient.IsDead &&
                    (j.Stage != Stage.Moving || (j.Carrier != null && j.How != How.Walk)) && Rank(j.Need) <= Rank(need))
                .Select(j => j.Patient).ToList();

        /// <summary>The bed can take this patient now: its room safe and dry, reachable, not suspect, not full (for <paramref name="need"/>).</summary>
        internal static bool StationUsable(Station s, Character patient, HumanAIController ai, out string why, bool capacity = true, Need need = null)
        {
            why = null;
            if (s.Item.Removed || s.Item.ParentInventory != null || s.Hull == null) { why = "病床被拿走了"; }
            else if (Patients.StaysInPlace(patient) && s.Item.Submarine != HomeScope.RoomOf(patient)?.Submarine) { why = "居民只在哨站裡移動：這張病床不在哨站"; }
            else if (!Teamwork.Safe(s.Hull)) { why = $"病床在 {Room(s.Hull)}，那裡不安全（{Danger(s.Hull)}）"; }
            else if (s.Hull.WaterPercentage >= 10f) { why = $"病床在 {Room(s.Hull)}，那裡進水了"; }
            else if (ai != null && ai.GetHullSafety(s.Hull, patient) < 40f) { why = $"病床在 {Room(s.Hull)}，那裡不安全（{Danger(s.Hull)}）"; }
            else if (ai != null && ai.UnreachableHulls.Contains(s.Hull)) { why = "病床走不到"; }
            else if (s.SuspectUntil > Timing.TotalTime) { why = "病床沒有給 safesurgery（暫停使用）"; }
            else if (capacity && Occupants(s, patient, need) is var there && there.Count >= Capacity) { why = $"病床旁已經有 {string.Join("、", there.Select(c => c.Name))}"; }
            return why == null;
        }

        private static string Danger(Hull h) =>
            h.FireSources.Count > 0 ? "起火" : h.WaterPercentage >= 10f ? "進水" : h.OxygenPercentage <= 30f ? "缺氧" : h.LethalPressure > 0f ? "水壓" : "有敵人";

        /// <summary>
        /// The usable station nearest by vanilla's rescue distance (climbing counts double), a bed in the patient's own
        /// place (the sub or our station) counting <see cref="HomeScope.SamePlaceBonus"/> closer, or null with why not.
        /// </summary>
        internal static Station BedFor(Character patient, Character carrier, out string why, Need need = null)
        {
            why = null;
            if (stations.Count == 0) { why = "船上沒有病床"; return null; }
            var ai = (carrier ?? patient)?.AIController as HumanAIController;
            Station best = null;
            float bestCost = float.MaxValue;
            foreach (var s in stations)
            {
                if (!StationUsable(s, patient, ai, out string not, need: need))
                {
                    why ??= not;
                    continue;
                }
                float cost = Distance(patient.WorldPosition, Centre(s)) + (HomeScope.PlaceOf(s.Item.Submarine) == HomeScope.PlaceOf(patient.Submarine) ? 0f : HomeScope.SamePlaceBonus);
                if (cost < bestCost) { (best, bestCost) = (s, cost); }
            }
            if (best != null) { why = null; }
            return best;
        }

        internal static float Distance(Vector2 a, Vector2 b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) * 2f;

        /// <summary>
        /// The rooms a patient would be dragged through are safe: no fire, flood, bad air, pressure or intruder, and no
        /// water at all (10 % or more) unless the patient breathes through gear: lying down, the head is at the floor.
        /// </summary>
        internal static bool RouteSafe(Character patient, IEnumerable<WayPoint> nodes, out string why)
        {
            why = null;
            if (nodes == null) { return true; }
            bool mask = HumanAIController.HasDivingMask(patient);
            foreach (var hull in nodes.Select(n => n?.CurrentHull).Where(h => h != null).Distinct())
            {
                if (!Teamwork.Safe(hull)) { why = $"路上不安全：{Room(hull)}（{Danger(hull)}）"; return false; }
                if (hull.WaterPercentage >= 10f && !mask) { why = $"路上不安全：{Room(hull)}（進水）"; return false; }
            }
            return true;
        }

        /// <summary>
        /// The path finder a drag route is searched with: the carrier's, else (no carrier yet: the stretcher's decision) the
        /// patient's own, else anyone's. 2.21.3 (dragpath, retired into the base in 2.22.9): with no carrier, or one that can't climb, the nearest
        /// crewmate's that can. Vanilla's IndoorsSteeringManager.GetNodePenalty refuses every ladder up to a character whose
        /// CanClimb (CanInteract) is false, so the downed patient's own finder found no way to a bed or medbay upstairs
        /// ("走不到那裡（找不到路）") and no stretcher ever took them there.
        /// </summary>
        internal static PathFinder DragFinder(Character patient, Character carrier)
        {
            PathFinder Of(Character c) => (c?.AIController as HumanAIController)?.PathSteering?.PathFinder;
            var own = Of(carrier ?? patient);
            if (carrier == null || !carrier.CanClimb)
            {
                var able = Character.CharacterList.Where(c => c != patient && !c.IsDead && !c.Removed && c.CanClimb && c.OnOurTeam() && Of(c) != null)
                    .OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, patient.WorldPosition)).FirstOrDefault();
                if (able != null) { return Of(able); }
            }
            return own ?? Character.CharacterList.Select(Of).FirstOrDefault(f => f != null);
        }

        /// <summary>For cwp_medical: what is recognised and where.</summary>
        public static string Report()
        {
            var lines = new List<string> { "【病床／手術設備】" };
            var row = MedicalKnowledge.Station;
            if (row == null)
            {
                lines.Add("  medical.xml 沒有 <Station>（沒有 Neurotrauma）：不動作");
                return string.Join("\n", lines);
            }
            lines.Add($"  認得的狀態：{row.State}{(row.Ventilation.IsEmpty ? "" : $"、通氣 {row.Ventilation}")}｜{Summary()}");
            foreach (var (prefab, kind) in kinds.Where(p => p.Value != null))
            {
                lines.Add(kind.LieOn ? $"  {prefab.Name.Value}[{prefab.Identifier}]：要躺上去才有效（第三階段）"
                    : $"  {prefab.Name.Value}[{prefab.Identifier}]：{kind.Source}{(kind.SameHullOnly ? "、只限同一個房間" : "")}{(kind.Conditional ? "、有條件" : "")}" +
                      $"{(kind.Ventilates ? "、有人工通氣" : "")}{(kind.TakesOthers ? "、可以把別人放上去（第三階段）" : "")}");
            }
            foreach (var s in stations)
            {
                string lie = s.CanLie ? "可以躺" : s.Controller == null ? "不能躺（沒有 Controller）" : s.Item.FlippedY && s.Controller.NonInteractableWhenFlippedY ? "不能躺（上下翻轉）" : "不能躺（鎖住）";
                lines.Add($"  船上：{s.Item.Name}（ID {s.Item.ID}）在 {Room(s.Hull)}，{lie}，停靠點 {(s.Spot is WayPoint w ? $"路點 {w.ID}，離中心 {Vector2.Distance(w.WorldPosition, Centre(s)):0} px" : "床本身")}");
            }
            foreach (var bed in MedicalKnowledge.BedRows)
            {
                lines.Add($"  <Bed {bed.Kind}> {bed.Affliction} ≥{bed.From:0}（{bed.Who}）{(float.IsInfinity(bed.MaxEta) ? "" : $"，拖運上限 {bed.MaxEta:0} 秒")}：{bed.Reason}");
            }
            string Setting(string key) => NtBridge.Setting(key)?.ToString() ?? "?";
            lines.Add($"  Neurotrauma 設定：NT_UpdateInterval_High={Setting("NT_UpdateInterval_High")}、NT_SurgeryTableHealsMore={Setting("NT_SurgeryTableHealsMore")}、" +
                $"NT_vanillaSkillCheck={Setting("NT_vanillaSkillCheck")}、NT_HardmodeAorticRupture={Setting("NT_HardmodeAorticRupture")}、NT_OpenCloseTamponade={Setting("NT_OpenCloseTamponade")}");
            // 2.22.10.2 K4 (WP-C item 1): the kit, the closing item, the opening steps' tools and the kit's tools come from
            // <SurgeryRules> and Neurotrauma's own buttons (NtBridge.KitTools), not a list written here.
            var rules = MedicalKnowledge.SurgeryRules;
            var ruleItems = rules == null ? Enumerable.Empty<Identifier>() : new[] { rules.Close, rules.Kit }.Concat(rules.Open.Select(step => step.Item)).Concat(rules.KitTools);
            var tools = MedicalKnowledge.Conditions.Values.SelectMany(c => c.Remedies).Where(r => r.Requires.Contains("retractedskin") || r.Requires.Contains("drilledbones") ||
                    r.Skill.StartsWith("surgery", StringComparison.OrdinalIgnoreCase)).Select(r => r.Item)
                .Concat(ruleItems)
                .Where(i => !i.IsEmpty && ItemPrefab.Prefabs.ContainsKey(i)).Distinct();
            lines.AddRange(OpsReport());
            lines.Add($"  船上的手術用品：{string.Join("、", tools.Select(i => $"{(ItemPrefab.Prefabs.TryGet(i, out var p) ? p.Name.Value : i.Value)} {MedicalKnowledge.CountAboard(i)}"))}");
            return string.Join("\n", lines);
        }
    }
}
