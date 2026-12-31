using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>NT 2.1.2 blood supplies in an isolated round. No treatment, card destruction or real fetch is needed.</summary>
    internal static partial class DevTest
    {
        /// <summary>Spawn only the probes. Run the checks in one frame, then remove everything this call made.</summary>
        private static void NtResources()
        {
            var medic = ManagedBots().Where(c => !c.IsIncapacitated && WorldState.IsCrewSub(c.Submarine) &&
                c.AIController is HumanAIController).OrderByDescending(c => c.IsMedic).FirstOrDefault();
            var spawner = Entity.Spawner;
            if (medic == null || spawner == null || !NtBridge.Present || !Prefab("bloodanalyzer", out var analyser) ||
                !Prefab("bloodcollector", out var cartridge) || !Prefab("emptybloodpack", out var pack) || !Prefab("o_negativecard", out var card))
            {
                Log("NT-RESOURCES DONE pass=0 fail=1，需要 NT、船艙內的船員與血型物品");
                return;
            }
            var items = new Dictionary<ItemPrefab, Item>();
            bool closed = false;
            foreach (var prefab in new[] { analyser, cartridge, pack, card })
            {
                spawner.AddItemToSpawnQueue(prefab, medic.Position, medic.Submarine, onSpawned: item =>
                {
                    if (closed) { spawner.AddEntityToRemoveQueue(item); }
                    else { items[prefab] = item; }
                });
            }
            After(1.0, "NT-RESOURCES", () =>
            {
                closed = true;
                int before = pass, failed = fail;
                try
                {
                    if (items.Count != 4 || medic.Removed || medic.IsDead || items.Values.Any(i => i.Removed))
                    {
                        Check("驗血測試物資與醫護都在", false, $"生成 {items.Count}/4 件");
                        return;
                    }
                    NtBloodSupplies(medic, items[analyser], items[cartridge], items[pack], items[card]);
                }
                catch (Exception e) { Check("驗血物資測試", false, e.ToString()); }
                finally
                {
                    foreach (var i in items.Values) { if (!i.Removed) { spawner.AddEntityToRemoveQueue(i); } }
                    Log($"NT-RESOURCES DONE pass={pass - before} fail={fail - failed}");
                }
            });
        }

        /// <summary>Exercise real prefabs, inventory slots, the engine's exact target and both ways a claim ends.</summary>
        private static void NtBloodSupplies(Character medic, Item analyser, Item cartridge, Item pack, Item card)
        {
            var id = BloodTypes.Analyser;
            analyser.Condition = 49f;
            Check("分析儀 49 不能驗血", !BloodTypes.Ready(analyser, id));
            analyser.Condition = 50f;
            Check("分析儀 50 可驗血", BloodTypes.Ready(analyser, id));
            Check("有卡匣與空血袋可用", BloodTypes.Ready(cartridge, AIObjectiveBloodTest.Cartridge) && BloodTypes.Ready(pack, BloodBank.EmptyPack));

            // The detached objective is never given to the bot. The item cannot change hands in this check.
            var key = new WorkKey(WorkKind.Job, pack.ID, (int)ErrandSource.BloodTyping);
            var other = new WorkKey(WorkKind.Job, pack.ID, (int)ErrandSource.BloodBank);
            var manager = ((HumanAIController)medic.AIController).ObjectiveManager;
            foreach (bool stopParent in new[] { true, false })
            {
                var parent = new AIObjectiveBloodTest(medic, manager, medic, 1f);
                var get = BloodTypes.FetchFor(parent, medic, manager, id, key);
                var picked = get?.TargetItem;
                try
                {
                    Check("只拿指定的可用分析儀，另一份工作不能搶走", picked != null && get.MustBeSpecificItem &&
                        BloodTypes.Ready(picked, id) && SupplySource.Claimed(picked, out var owner) && owner.Equals(key) &&
                        !SupplySource.Claim(picked, other));
                    if (picked == null) { continue; }
                    if (stopParent) { parent.Abandon = true; } else { get.Abandon = true; }
                    Check(stopParent ? "取消驗血釋出分析儀" : "取消取件釋出分析儀", !SupplySource.Claimed(picked, out _));
                }
                finally
                {
                    SupplySource.Unclaim(picked, key);
                    SupplySource.Unclaim(picked, other);
                }
            }

            Check("分析儀裝有捐血卡時不拿，也不消耗原卡", analyser.OwnInventory.TryPutItem(card, medic) &&
                !BloodTypes.Ready(analyser, id) && analyser.OwnInventory.GetItemAt(0) == card && !card.Removed);
            analyser.Condition = 0f;
            Check("充能中的分析儀仍在庫存", MedicalKnowledge.InStock(analyser));
            pack.Condition = 0f;
            cartridge.Condition = 0f;
            Check("耗盡的空血袋與卡匣都不取用", !BloodTypes.Ready(pack, BloodBank.EmptyPack) &&
                !BloodTypes.Ready(cartridge, AIObjectiveBloodTest.Cartridge) && !MedicalKnowledge.InStock(pack));
        }
    }
}
