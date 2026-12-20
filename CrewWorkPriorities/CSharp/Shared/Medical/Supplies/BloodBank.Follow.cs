using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Following the bank's job (a test or a draw) to its end, and checking a draw (FINAL §2.5.3 step 5): from half a
    /// second on (Neurotrauma spawns the pack 35 ms later, through the spawn queue), within 3 s, the donor's blood loss has
    /// to have risen by at least 80 % of what the draw should take (<see cref="AIObjectiveDrawBlood.Expected"/>: 30, less
    /// with a resistance to blood loss) and a new blood pack has to be on the medic or at their feet. Otherwise Neurotrauma
    /// draws differently now and the bank stops for the round. The log line has the donor, the type, blood loss and
    /// blood pressure before and after, the pack and how long it took. A draw that didn't start because the donor's body
    /// wasn't fit any more is said by the medic, with the reason; any other reason only goes into the log.
    /// </summary>
    internal static partial class BloodBank
    {
        /// <summary>The blood packs there are now (by entity id), so the one a draw makes can be told apart.</summary>
        internal static HashSet<ushort> PacksNow()
        {
            var packs = MedicalKnowledge.BloodPacks;
            return Item.ItemList.Where(i => !i.Removed && packs.Contains(i.Prefab.Identifier)).Select(i => i.ID).ToHashSet();
        }

        /// <summary>The donor's blood loss and blood pressure right now (for the draw's log line).</summary>
        internal static (float Blood, float Pressure) Vitals(Character c) => (Level(c, BloodLossId), Level(c, PressureId));

        private static void Follow(double now)
        {
            var j = job;
            // R20 instance: the running draw job's check
            if (now < j.NextCheck) { return; }
            if (j.Draw != null && j.Draw.DrawnAt >= 0.0)
            {
                j.NextCheck = now + 0.25;
                if (now - j.Draw.DrawnAt >= VerifyAfter) { Verify(j, now); }
                return;
            }
            j.NextCheck = now + 1.0;
            var objective = (AIObjective)j.Draw ?? j.Test;
            var manager = (j.Medic.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && !j.Medic.IsDead && !objective.IsCompleted && !objective.Abandon && manager.Objectives.Contains(objective);
            if (running && now - j.Started < Timeout) { return; }
            if (running) { objective.Abandon = true; }
            job = null;
            EndLease(j, objective.IsCompleted ? "做完了" : "沒做成");
            // Whatever comes next is decided within a second, not after the rest of the 10 s.
            nextUpdate = Math.Min(nextUpdate, now + 1.0);
            string called = running ? $"超過 {Timeout:0} 秒" : j.Medic.IsDead || !WorldState.IsAvailable(j.Medic) ? "醫官倒下了" : "被叫去做更急的事";
            // Couldn't get there (an unsafe room on the way): that one isn't picked for a while, and the next decision
            // comes as usual, not after the 5 minutes before a test again or the 90 s before a draw (2.18.0 review).
            bool cutOff = j.Test?.Unreachable ?? j.Draw.Unreachable;
            if (cutOff) { unreachable[j.Donor] = now + UnreachableFor; }
            if (j.Test != null)
            {
                string type = BloodTypes.Known(j.Donor);
                double retry = cutOff ? UpdateInterval : RetestAfter;
                if (type == null) { untestable[j.Donor] = now + retry; }
                Log.Line(type != null ? $"[CWP 血庫] {j.Medic.Name} 驗出 {j.Donor.Name} 是 {BloodTypes.Display(type)}（這一回合記得）"
                    : $"[CWP 血庫] {j.Medic.Name} 沒驗成 {j.Donor.Name} 的血型（{j.Test.Failure ?? called}），{retry:0} 秒後再試", type != null ? Color.LightGreen : Color.Orange);
                return;
            }
            if (cutOff) { nextStart = Math.Min(nextStart, now + UpdateInterval); }
            failedCount++;
            Log.Problem(LogArea.Medical, $"[CWP 血庫] {j.Medic.Name} 沒抽 {j.Donor.Name} 的血：{j.Draw.Failure ?? called}", Color.Orange);
            if (j.Draw.Unfit is string unfit && !j.Medic.IsDead)
            {
                Speech.Say(j.Medic, Talk.Report, Topic.Medic, $"{j.Donor.DisplayName}{(SinceDrawn(j.Donor) is double ago && ago < Settings.Cooldown ? "剛捐過" : $"現在不適合捐血（{unfit}）")}，這次不抽。",
                    $"cwpbloodskip{j.Donor.ID}", 120f);
            }
        }

        /// <summary>Half a second (up to 3 s) after the pack went on: blood loss up by most of what was expected, a new pack there.</summary>
        private static void Verify(Job j, double now)
        {
            var d = j.Draw;
            var (blood, pressure) = Vitals(j.Donor);
            bool drained = blood - d.Before.Blood >= VerifiedShare * d.Expected;
            var packs = MedicalKnowledge.BloodPacks;
            var pack = Item.ItemList.FirstOrDefault(i => !i.Removed && packs.Contains(i.Prefab.Identifier) && !d.PacksBefore.Contains(i.ID) &&
                (i.GetRootInventoryOwner() == j.Medic || Vector2.DistanceSquared(i.WorldPosition, j.Medic.WorldPosition) < 400f * 400f));
            if ((!drained || pack == null) && now - d.DrawnAt < VerifyWithin) { return; }
            job = null;
            EndLease(j, "抽完了");
            nextUpdate = Math.Min(nextUpdate, now + 1.0);
            if (j.Donor.Removed || j.Donor.IsDead || j.Medic.Removed)
            {
                Log.Problem(LogArea.Medical, $"[CWP 血庫] {j.Medic.Name} 抽 {j.Donor.Name} 的血之後人不在了，沒辦法確認結果", Color.Orange);
                return;
            }
            if (!drained || pack == null)
            {
                failedCount++;
                disabled = $"{j.Medic.Name} 對 {j.Donor.Name} 用了空血袋，{(!drained ? $"失血只從 {d.Before.Blood:0} 到 {blood:0}（預計 +{d.Expected:0}）" : "沒有出現血袋")}（Neurotrauma 改版了？）";
                Log.Problem(LogArea.Medical, $"[CWP 血庫] 抽血的結果不對：{disabled} → 本回合停用血庫", Color.Red);
                return;
            }
            drawnCount++;
            if (j.Patient != null) { emergencyCount++; }
            if (j.Passenger) { passengerCount++; }
            draws.Add(now);
            string type = BloodTypes.PackType(pack.Prefab.Identifier);
            var stock = Count();
            Log.Line($"[CWP 血庫] {j.Medic.Name} 從 {j.Donor.Name}（{BloodTypes.Display(d.Type)}）抽了一袋：失血 {d.Before.Blood:0} → {blood:0}、" +
                $"血壓 {d.Before.Pressure:0} → {pressure:0}，得到 {pack.Name}（{(pack.GetRootInventoryOwner() == j.Medic ? "在醫官身上" : "在地上")}），花了 {now - j.Started:0} 秒" +
                $"｜庫存 {stock.Total} 袋{(j.Patient != null ? $"｜要給 {j.Patient.Name}" : "")}" +
                $"{(type != d.Type ? $"｜注意：血袋是 {BloodTypes.Display(type)}，和知道的血型不同" : "")}", Color.LightGreen);
            Speech.Say(j.Medic, Talk.Report, Topic.Medic, j.Patient != null ? $"{BloodTypes.Display(type)}抽好了，馬上給{j.Patient.DisplayName}輸。"
                : $"{BloodTypes.Display(type)}一袋入庫，現在有 {stock.Total} 袋。", "cwpblooddone", 60f);
        }
    }
}
