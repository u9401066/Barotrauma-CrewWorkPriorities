using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Read-only regression checks plus an explicit, unoccupied sandbox craft using the live work board.</summary>
    internal static partial class DevTest
    {
        private static void ProductionChecks()
        {
            int checks = 0;
            bool Valid() { checks++; return true; }
            Check("請製：拒絕、略過、無效選項不取料", !StockTargets.AllowsBatch(2, Valid) &&
                !StockTargets.AllowsBatch(3, Valid) && !StockTargets.AllowsBatch(0, Valid) && checks == 0);
            Check("請製：答覆時材料已用掉不能製作", !StockTargets.AllowsBatch(1, () => false) && StockTargets.AllowsBatch(1, Valid) && checks == 1);
            Check("請製：同款只比較保證品質", StockTargets.Better(true, false, 0, 0, 0, 0, 2, 1) &&
                !StockTargets.Better(true, true, 0, 0, 30, 1, 1, 1));
            Check("請製：順位和估值分開", StockTargets.Better(false, false, 0, 1, 1, 30, 0, 0) &&
                !StockTargets.Better(false, true, 0, 1, 1, 30, 0, 0) && !StockTargets.Better(false, false, -1, 1, 30, 1, 0, 0));
            Check("請製：無出料、已消耗、錯機、錯人、錯物、過期都不能領取", Enumerable.Range(0, 64).All(mask =>
                StockTargets.MatchesOutput((mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0,
                    (mask & 8) != 0, (mask & 16) != 0, (mask & 32) != 0) == (mask == 61)));
            Check("備藥：停靠等同意，拒絕離港仍有效，關閉請示還原自動補藥，病患永遠優先",
                !MedicalCrafting.RoutineRule(false, true, true, false) && !MedicalCrafting.RoutineRule(false, true, false, true) &&
                MedicalCrafting.RoutineRule(false, false, true, true) && MedicalCrafting.RoutineRule(true, true, true, true) &&
                MedicalCrafting.RoutineRule(false, true, false, false));
            Check("備藥：每次產量乘剩餘批次", Fabrication.InProgress(3, 2) == 6 && Fabrication.InProgress(2, 0) == 2);
            Check("備藥：整批取出才完成", !StockTargets.ReceiptComplete(3, 2) && StockTargets.ReceiptComplete(3, 3) &&
                !StockTargets.ReceiptComplete(0, 0));
            Check("請製：救援和改派可交接，拒絕及製造失敗終止", StockTargets.Reassign(null, EndCause.RescuePause) &&
                StockTargets.Reassign(null, EndCause.Handed) && !StockTargets.Reassign(null, EndCause.Refused) &&
                !StockTargets.Reassign("材料已變", EndCause.Failed));
            Check("缺藥：只有跨模組宣告且整組未達門檻可暫緩，危急照常", Enumerable.Range(0, 16).All(mask =>
                MedicalKnowledge.DeferClaim((mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0, (mask & 8) != 0) == (mask == 11)));
            Check("請製：僅取料失敗可以換兩次，玩家拒絕立即停止", StockTargets.RetryPickup(true, 1, EndCause.Failed) &&
                !StockTargets.RetryPickup(true, 2, EndCause.Failed) && !StockTargets.RetryPickup(true, 0, EndCause.Refused) &&
                !StockTargets.RetryPickup(false, 0, EndCause.Failed));
            var make = BoardKinds.GoalOf(new WorkKey(WorkKind.Job, 301, (int)ErrandSource.CrewMake));
            var get = BoardKinds.GoalOf(new WorkKey(WorkKind.Job, 301, (int)ErrandSource.CrewCollect));
            Check("請製：製作及領取屬同一人的補給目標", make.Kind == GoalKind.Supply && get.Kind == make.Kind && get.Target == make.Target && get.Target == 301);
        }

        private static bool EmptyProductionRound() => GameMain.GameSession?.GameMode?.Preset is GameModePreset mode &&
            mode.Identifier == "sandbox" && Config.IsAuthority && !Character.CharacterList.Any(c => c.IsPlayer);

        private static void ProductionScenario(string[] args)
        {
            if (!EmptyProductionRound() || !BoardJobs.Wave2 || !Fixes.HomeCraft.On || !Fixes.GearOrders.On)
            {
                Log("production 需要沒有真人、開啟請製和派工的沙盒");
                return;
            }
            var crew = Character.CharacterList.Where(c => Config.IsManagedBot(c) &&
                WorldState.IsAvailable(c) && WorldState.IsCrewSub(c.Submarine)).ToList();
            var fabs = StockTargets.OurFabs();
            var kit = MedicalCrafting.PortKit(fabs);
            Log($"production crew={crew.Count} kit={kit.Count} low={kit.Count(t => t.Have < t.Need)} makers={fabs.Count}");
            if (crew.Count == 0 || fabs.Count == 0) { return; }
            var cabinet = OpenCabinet(c => Enumerable.Range(0, c.OwnInventory.Capacity).Count(n => c.OwnInventory.GetItemAt(n) == null) >= 6);
            if (cabinet == null) { Log("production 需要有六個空格的公用櫃"); return; }
            // Public stock above the default six-unit sea floor. A wrench needs iron, a welder steel and plastic.
            foreach (var id in new[] { "iron", "steel", "plastic", "ballisticfiber", "organicfiber" })
            {
                if (!Prefab(id, out var part)) { continue; }
                for (int i = 0; i < 9; i++) { Entity.Spawner.AddItemToSpawnQueue(part, cabinet.OwnInventory); }
            }
            After(5, "production check", () =>
            {
                if (!EmptyProductionRound()) { return; }
                if (crew.FirstOrDefault(MedicalCrafting.CanReview) is Character medic)
                {
                    var batches = MedicalCrafting.PortBatches(medic, fabs).ToList();
                    Log($"production 醫官 {medic.Name} 可直接製作的備藥配方 {batches.Count} 種");
                }
                var q = crew.Select(c => StockTargets.Equipment(c, crew, GameClock.Now)).FirstOrDefault(x => x != null);
                if (q == null) { Log("production 沒有可製作的缺件，請查看原料、技能和製造台"); return; }
                Log("production quote " + q.Ask("Traditional Chinese") + " | " + q.Ask("English"));
                bool approved = StockTargets.AnswerBatch(q, 1);
                Log($"production approved={approved} duplicate={StockTargets.AnswerBatch(q, 1)} owner={q.Owner.Name}");
                foreach (int t in new[] { 3, 15, 40, 80, 145 })
                {
                    After(t, "production follow", () =>
                    {
                        bool received = q.Output != null && !q.Output.Removed && q.Output.GetRootInventoryOwner() == q.Owner;
                        Log($"production +{t} maker={q.Maker?.Name} started={q.Run?.Started} output={q.Output?.ID} received={received} error={q.Run?.Failure}");
                    });
                }
            });
        }
    }
}
