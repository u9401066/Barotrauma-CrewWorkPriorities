using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A fire whose reach comes through an open door into the room next door (2.18.0 review): that room counts the flames
    /// only on the way through. A bot heading for a spot in it out of their reach gets there, the medic gets to someone
    /// down there, and a bot that only passes still counts the room unsafe.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// "reach [patient]": a 250 px flame in a room, 40 px from an open door (kept that size and lit again if put out; the
        /// fire isn't shut in meanwhile), its reach coming about 120 px into the room beyond. After a second, a bot without
        /// orders put in another room next to that one is sent by vanilla's go-to to the spot there farthest from the door,
        /// out of the reach: it has to get in within 15 s (vanilla's go-to gave up on the unsafe room within 3 s). A bot not
        /// heading there has to count the room unsafe (≤ 40). patient: someone down in that room, at the waypoint farthest
        /// from the door out of the flames' reach plus the standoff and 40 px (lightly burnt, kept from burning further:
        /// Neurotrauma's after-burn killed run 128's patient, placed inside the reach), and the medical doctor put in that
        /// other room too has to get to them within 20 s. A round without a medical doctor (an acting medic doesn't count),
        /// or one whose doctor is sent to the fire (the fire team is one bot here), leaves that check out (略過).
        /// </summary>
        private static void ReachScenario(string[] parts)
        {
            // 40 px from the door: vanilla spreads a fire into the next room once a flame touches the doorway (TrySpreadToNearbyHulls).
            const float Width = 250f, FromWall = 40f;
            bool withPatient = parts.Contains("patient");
            // The narrowest room beyond a door with a spot 100 px past the reach: the flames weigh most there (≥ 0.6 makes it unsafe).
            Hull room = null, next = null;
            Gap door = null;
            WayPoint spot = null;
            float need = FireSafety.DamageRange(Width) - FromWall + 100f, best = need, narrowest = float.MaxValue;
            foreach (var h in Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && !Escort.IsExit(h) && h.FireSources.Count == 0 && h.Rect.Width >= Width + 2f * FromWall))
            {
                foreach (var g in h.ConnectedGaps.Where(g => g.IsRoomToRoom && g.IsHorizontal && (g.Open > 0f || g.ConnectedDoor is Door { IsJammed: false, IsStuck: false, IsBroken: false })))
                {
                    var other = g.linkedTo.OfType<Hull>().FirstOrDefault(o => o != h);
                    if (other == null || other.FireSources.Count > 0 || !DamageControl.MeantDry(other) || Math.Abs(FloorOf(other) - FloorOf(h)) > 40f) { continue; }
                    var far = WayPoint.WayPointList.Where(w => w.CurrentHull == other && w.SpawnType == SpawnType.Path && w.Ladders == null)
                        .OrderByDescending(w => Math.Abs(w.WorldPosition.X - g.WorldPosition.X)).FirstOrDefault();
                    float d = far == null ? 0f : Math.Abs(far.WorldPosition.X - g.WorldPosition.X);
                    if (d < need || other.Rect.Width >= narrowest) { continue; }
                    (room, next, door, spot, best, narrowest) = (h, other, g, far, d, other.Rect.Width);
                }
            }
            if (room == null) { Log($"reach：要有能放 {Width:0}px 火的乾燥房間、開得了的門，和門外那間房裡離門夠遠的路點", Color.Orange); return; }
            var shut = door.ConnectedDoor;
            bool wasOpen = shut == null || shut.IsOpen;
            bool contain = FireSafety.Settings.Contain;
            int minTeam = FireFighting.Settings.MinTeam;
            FireSafety.Settings.Contain = false;
            if (withPatient) { FireFighting.Settings.MinTeam = 1; }
            int side = door.WorldPosition.X > room.WorldPosition.X ? 1 : -1;
            var center = new Vector2(door.WorldPosition.X - side * (FromWall + Width / 2f), FloorOf(room) + 20f);
            void Keep()
            {
                if (shut != null && !shut.IsOpen && !shut.Item.Removed) { shut.TrySetState(true, isNetworkMessage: false, sendNetworkMessage: true); }
                if (room.FireSources.Count == 0) { new FireSource(center, room); }
                foreach (var f in room.FireSources.ToList()) { f.Size = new Vector2(Width, f.Size.Y); }
            }
            Keep();
            Log($"情境 reach：{Storage.HullName(room)} 門邊起火 {Width:0}px，門外 {Storage.HullName(next)}（目標點離門 {best:0}px）{(withPatient ? "，有人倒在那裡" : "")}");
            Character visitor = null, judge = null, patient = null, medic = null;
            AIObjectiveTestGo go = null;
            AfflictionPrefab paralysis = null;
            double visitedAt = -1, medicAt = -1;
            float judged = float.NaN, weight = 0f;
            string notes = "", skipMedic = null;
            int exposedTicks = 0;
            const float PatientBurn = 20f;
            bool done = false;
            After(1.0, "reach start", () =>
            {
                Keep();
                weight = FireSafety.ReachedFire(next);
                var from = next.ConnectedGaps.Where(g => g != door && g.IsRoomToRoom && (g.Open > 0f || g.ConnectedDoor != null)).SelectMany(g => g.linkedTo).OfType<Hull>()
                    .FirstOrDefault(h => h != next && h != room && h.FireSources.Count == 0 && !h.ConnectedGaps.Any(x => x.linkedTo.Contains(room)) && FireSafety.ReachedFire(h) <= 0f);
                var bots = ManagedBots().Where(c => !c.IsIncapacitated && !FireSafety.Escaping(c)).ToList();
                if (withPatient)
                {
                    medic = bots.FirstOrDefault(c => c.IsMedic);
                    if (medic == null) { skipMedic = $"這一輪沒有醫師（代理醫師 {WorldState.ActingMedic?.Name ?? "也沒有"} 不算）"; }
                    // Out of the flames' reach (plus the standoff and 40 px), in that room, as far from the door as that allows.
                    var lying = WayPoint.WayPointList.Where(w => w.CurrentHull == next && w.SpawnType == SpawnType.Path && w.Ladders == null &&
                        !FireSafety.InDanger(w.WorldPosition, FireSafety.Settings.Standoff + 40f, next)).OrderByDescending(w => Math.Abs(w.WorldPosition.X - door.WorldPosition.X)).FirstOrDefault();
                    patient = bots.FirstOrDefault(c => c != medic && !c.IsMedic && !FireFighting.IsAssigned(c) && !FireSafety.Exposed(c));
                    paralysis = AfflictionPrefab.Prefabs.Where(x => x.AfflictionType == AfflictionPrefab.ParalysisType && !x.LimbSpecific).OrderBy(x => x.TreatmentSuitabilities.Count).FirstOrDefault();
                    if (patient != null && paralysis != null && lying != null)
                    {
                        patient.TeleportTo(lying.WorldPosition);
                        KeepBurns(patient, 0f);
                        Hurt(patient, AfflictionPrefab.Burn.Identifier.Value, PatientBurn);
                        Hurt(patient, paralysis.Identifier.Value, paralysis.MaxStrength);
                        patient.CharacterHealth.CalculateVitality();
                    }
                    else
                    {
                        Log($"略過病人：{(lying == null ? $"{Storage.HullName(next)} 沒有火焰範圍外的路點" : "沒有能當病人的 bot")}", Color.Orange);
                        patient = null;
                    }
                    if (patient != null && skipMedic != null) { Log($"略過病人：{skipMedic}", Color.Orange); }
                }
                visitor = bots.FirstOrDefault(c => c != medic && c != patient && !c.IsMedic && !FireFighting.IsAssigned(c) && !((HumanAIController)c.AIController).ObjectiveManager.HasOrders());
                if (from != null && visitor != null)
                {
                    var at = WayPoint.WayPointList.Where(w => w.CurrentHull == from && w.SpawnType == SpawnType.Path && w.Ladders == null).Select(w => (Vector2?)w.WorldPosition).FirstOrDefault() ?? from.WorldPosition;
                    visitor.TeleportTo(at);
                    if (medic != null && medic.CurrentHull != next) { medic.TeleportTo(at + new Vector2(40f, 0f)); }
                    var manager = ((HumanAIController)visitor.AIController).ObjectiveManager;
                    go = new AIObjectiveTestGo(visitor, manager, spot);
                    manager.AddObjective(go);
                }
                notes = $"火伸進 {Storage.HullName(next)} 的權重 {weight:0.00}｜{(go == null ? $"沒有走進去的測試（{(from == null ? "那間房沒有別的、火伸不到的隔壁房間" : "沒有沒命令、不在滅火班的 bot")}）" : $"{visitor.Name} 從 {Storage.HullName(from)} 走去")}" +
                    (withPatient ? $"｜病人 {patient?.Name ?? "沒有"}、醫官 {medic?.Name ?? "沒有"}" : "");
                Log($"情境 reach：{notes}");
            });
            for (int i = 6; i <= 88; i++)
            {
                double at = i / 4.0;
                After(at, "reach watch", () =>
                {
                    if (done) { return; }
                    Keep();
                    if (patient != null && paralysis != null && !patient.IsDead)
                    {
                        Hurt(patient, paralysis.Identifier.Value, paralysis.MaxStrength);
                        KeepBurns(patient, PatientBurn);
                        patient.CharacterHealth.CalculateVitality();
                        if (FireSafety.Exposed(patient)) { exposedTicks++; }
                    }
                    if (medic != null && medicAt < 0 && skipMedic == null && FireFighting.IsAssigned(medic)) { skipMedic = $"醫官 {medic.Name} 被派去滅火"; }
                    if (float.IsNaN(judged) && at >= 2.0)
                    {
                        judge = ManagedBots().FirstOrDefault(c => c != visitor && c != patient && c != medic && !c.IsIncapacitated && c.CurrentHull != next && c.CurrentHull != room &&
                            !FireSafety.Escaping(c) && c.AIController is HumanAIController ai && !FireSafety.HeadsFor(ai, next) &&
                            !ai.ObjectiveManager.HasActiveObjective<AIObjectiveExtinguishFire>() && !ai.ObjectiveManager.HasOrder<AIObjectiveExtinguishFires>());
                        judged = judge == null ? -1f : ((HumanAIController)judge.AIController).CalculateHullSafety(next, judge);
                    }
                    if (visitor != null && visitedAt < 0 && visitor.CurrentHull == next) { visitedAt = at; }
                    if (patient != null && medic != null && medicAt < 0 && (medic.SelectedCharacter == patient || Vector2.Distance(medic.WorldPosition, patient.WorldPosition) < 150f)) { medicAt = at; }
                    bool finished = at >= 22.0 || ((go == null || visitedAt >= 0) && (patient == null || medic == null || skipMedic != null || medicAt >= 0) && !float.IsNaN(judged));
                    if (!finished) { return; }
                    done = true;
                    foreach (var f in room.FireSources.ToList()) { f.Remove(); }
                    if (shut != null && !shut.Item.Removed && shut.IsOpen != wasOpen) { shut.TrySetState(wasOpen, isNetworkMessage: false, sendNetworkMessage: true); }
                    FireSafety.Settings.Contain = contain;
                    FireFighting.Settings.MinTeam = minTeam;
                    if (go != null) { ((HumanAIController)visitor.AIController).ObjectiveManager.Objectives.Remove(go); }
                    if (patient != null)
                    {
                        foreach (var a in patient.CharacterHealth.GetAllAfflictions().Where(a => a.Prefab == paralysis || a.Prefab == AfflictionPrefab.Burn).ToList()) { a.Strength = 0f; }
                        patient.CharacterHealth.CalculateVitality();
                    }
                    pass = fail = 0;
                    Log($"情境 reach 結果：{notes}｜走進去 {(visitedAt < 0 ? "沒有" : $"+{visitedAt - 1.0:0.0}s")}｜醫官到病人旁 {(medicAt < 0 ? "沒有" : $"+{medicAt - 1.0:0.0}s")}｜{FireSafety.Summary()}");
                    Check($"火焰伸進 {Storage.HullName(next)} 夠多（權重 ≥ 0.6，路過的人才算它不安全：測試有效）", weight >= 0.6f, $"{weight:0.00}");
                    Check("路過的 bot 算那間房不安全（≤ 40）", judge == null || judged <= 40f, judge == null ? "略過：沒有能判斷的 bot" : $"{judge.Name}：安全 {judged:0}");
                    if (go != null) { Check("要去那間房（火焰範圍外）的 bot 15 秒內走得進去（原版走路 3 秒就放棄不安全的房間）", visitedAt >= 0 && visitedAt - 1.0 <= 15.0); }
                    if (patient != null)
                    {
                        Check("病人在火焰範圍外、一直活著（測試有效）", exposedTicks == 0 && !patient.IsDead, $"在火焰範圍內 {exposedTicks} 次（每 0.25 秒）{(patient.IsDead ? "、死了" : "")}");
                        if (skipMedic != null) { Log($"略過「醫官 20 秒內走到病人旁邊」：{skipMedic}", Color.Orange); }
                        else { Check("醫師 20 秒內走到那間房裡倒下的人旁邊", medicAt >= 0 && medicAt - 1.0 <= 20.0, medicAt < 0 ? "沒走到" : $"+{medicAt - 1.0:0.0}s"); }
                    }
                    Log($"reach：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
                });
            }
        }

        private static float FloorOf(Hull h) => h.WorldRect.Y - h.WorldRect.Height;

        /// <summary>
        /// The patient burns no further than <paramref name="cap"/>: Neurotrauma's after-burn ("burning", kept up while ragdolled
        /// as "onfire") is cleared and every burn held at what the scenario gave.
        /// </summary>
        private static void KeepBurns(Character c, float cap)
        {
            foreach (var a in c.CharacterHealth.GetAllAfflictions().ToList())
            {
                if (a.Prefab.Identifier == "burning".ToIdentifier() || a.Prefab.Identifier == "onfire".ToIdentifier()) { a.Strength = 0f; }
                else if (a.Prefab.AfflictionType == AfflictionPrefab.BurnType && a.Strength > cap) { a.Strength = cap; }
            }
        }
    }
}
