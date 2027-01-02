using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>cwp:orechoice on a disposable vanilla boat. Never let a test job outlive this test.</summary>
    internal static partial class DevTest
    {
        private static void OreChoiceSmoke()
        {
            var spawner = Entity.Spawner;
            if (spawner == null || !ItemPrefab.Prefabs.TryGet("titanite".ToIdentifier(), out var ore) ||
                DeconBins.TestOreCabinet(ore, ManagedBots()) is not Item cabinet)
            {
                Log("情境 orechoice：需平靜、允許雜務及指定拆解箱、本船有船員、普通櫃有空位、解構機有電且空閒，沒有榍石任務", Color.Orange);
                return;
            }
            var items = new List<Item>();
            for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(ore, cabinet.OwnInventory, onSpawned: item => items.Add(item)); }
            After(1, "orechoice", () =>
            {
                pass = fail = 0;
                try
                {
                    bool ready = items.Count == 2 && items.All(i => !i.Removed && i.Container == cabinet);
                    Check("兩塊測試礦石都在原櫃", ready);
                    if (ready) { DeconBins.CheckOreBatch(items, (name, ok) => Check(name, ok)); }
                }
                catch (Exception e) { Check("礦石加工流程", false, e.ToString()); }
                finally
                {
                    foreach (var item in items) { if (!item.Removed) { spawner.AddEntityToRemoveQueue(item); } }
                    Log($"情境 orechoice 結果：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
                }
            });
        }
    }

    /// <summary>Exercise real filters, the approval callback and board publication on two spawned items only.</summary>
    internal static partial class DeconBins
    {
        internal static Item TestOreCabinet(ItemPrefab ore, IEnumerable<Character> bots)
        {
            if (!QuietForOre || Mine.oreRun != null || CrewDecisions.Busy || MissionOre(ore.Identifier)) { return null; }
            foreach (var machine in Machines())
            {
                if (machine.IsActive || !machine.HasPower || machine.InputContainer.Inventory.AllItems.Any() ||
                    !bots.Any(bot => bot.Submarine == machine.Item.Submarine)) { continue; }
                var cabinet = ItemScan.Of(ScanBucket.FixedContainer).FirstOrDefault(box => box.Submarine == machine.Item.Submarine &&
                    OreCabinet(box) && box.OwnInventory.CanProbablyBePut(ore, ore.Health) &&
                    Enumerable.Range(0, box.OwnInventory.Capacity).Count(k => !box.OwnInventory.GetItemsAt(k).Any()) >= 2);
                if (cabinet != null) { return cabinet; }
            }
            return null;
        }

        internal static void CheckOreBatch(List<Item> items, Action<string, bool> check)
        {
            check("沒有其他礦石加工或請示", Mine.oreRun == null && !CrewDecisions.Busy);
            if (Mine.oreRun != null || CrewDecisions.Busy) { return; }
            // Compare the actual recipient with all eligible humans, including a host behind a client without a HUD.
            var eligible = Character.CharacterList.Where(c => Players.Able(c) && c.Submarine != null && WorldState.IsAvailable(c) &&
                (GameMain.NetworkMember == null ? c == Character.Controlled : Compat.ClientOf(c) != null) && CrewDecisions.CanShow(c)).ToList();
            var picked = OreRespondent();
            check("礦石請示只從可顯示視窗的在船玩家中選人", eligible.Count == 0 ? picked == null : eligible.Contains(picked));
            if (eligible.Any(c => Speech.IsJob(c, "captain")))
            {
                check("可答覆的艦長優先收到礦石請示", picked != null && Speech.IsJob(picked, "captain"));
            }
            else if (eligible.Any(c => SettingsAccess.IsOwner(Compat.ClientOf(c))))
            {
                check("沒有可答覆的艦長時改交房主", picked != null && SettingsAccess.IsOwner(Compat.ClientOf(picked)));
            }
            // Simulate outside observations, holding the other piece back as old inventory first.
            check("一塊新礦加一塊舊庫存不湊批", OfferOre(items.Take(1)) == null);
            var batch = OfferOre(items);
            check("兩塊同櫃新礦可請示", batch != null);
            if (batch == null) { return; }
            var first = items[0];
            var key = new WorkKey(WorkKind.Job, first.ID, (int)ErrandSource.OreChoice);
            try
            {
                var text = batch.Question("English");
                check("原版兩塊榍石共六鈦二鐵並代入請示", text.Contains("×6") && text.Contains("×2") && !text.Contains("[products]") &&
                    batch.Yields.Any(p => p.Key.Identifier == "titanium".ToIdentifier() && p.Value == 3) &&
                    batch.Yields.Any(p => p.Key.Identifier == "iron".ToIdentifier() && p.Value == 1));
                check("視窗未顯示不算答覆", !AnswerOre(batch, Compat.CargoFailed) && Mine.oreRun == null && BoardJobs.Of(key) == null);
                check("拒絕後不加工也不重問", AnswerOre(batch, 2) && Mine.oreRun == null && BoardJobs.Of(key) == null);
                check("顯示後逾時或略過不加工也不重問", AnswerOre(batch, 3) && Mine.oreRun == null && BoardJobs.Of(key) == null);
                first.AddTag(Tags.CargoMissionItem);
                check("任務標記讓同意作廢，不封鎖下次請示", !AnswerOre(batch, 1) && OfferOre(items) == null && Mine.oreRun == null);
                first.RemoveTag(Tags.CargoMissionItem);
                first.AddTag(TakeGate.KeepTag);
                check("保留物品不拆", OfferOre(items) == null);
                first.RemoveTag(TakeGate.KeepTag);
                AnswerOre(batch, 1);
                check("同意綁定原來兩塊礦石", Mine.oreRun == batch && batch.Items.SequenceEqual(items));
                if (Mine.oreRun != batch) { return; }
                OreJobs(GameClock.Now);
                check("只發布第一塊的雜務", batch.Job != null && BoardJobs.Of(key) == batch.Job &&
                    BoardJobs.Of(new WorkKey(WorkKind.Job, items[1].ID, (int)ErrandSource.OreChoice)) == null);
                first.AddTag(Tags.IgnoredByAI);
                OreJobs(GameClock.Now);
                check("同意後新增忽略標記會撤單，礦石仍在原櫃", Mine.oreRun == null && BoardJobs.Of(key) == null &&
                    items.All(i => !i.Removed && i.Container == batch.Cabinet));
            }
            finally
            {
                if (Mine.oreRun == batch) { Mine.oreRun = null; }
                if (BoardJobs.Of(key) != null && BoardJobs.Of(key) == batch.Job) { BoardJobs.Withdraw(key, "礦石加工測試結束"); }
            }
        }
    }
}
