using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Small, fixed issue lists and one read-only pass over the current crew's cabinets.</summary>
    internal static partial class DevTest
    {
        /// <summary>Exercise the actual issue matching and the authority's inventory read without issuing any order.</summary>
        internal static void AssaultArmoryChecks()
        {
            var denied = Armory.AssaultStock(null, 2);
            Check("沒有查詢者就不讀公庫", denied.Guns == 0 && denied.Equipped == 0 && !denied.Enough && denied.Detail.Contains("無法盤點"));

            var stock = new Armory.AssaultTally();
            stock.Gun(1, true);
            stock.Gun(2, true);
            stock.Gun(3, false);
            stock.Gun(3, false);
            stock.InGun(10, Armory.AssaultFeed.Magazine);
            stock.InGun(11, Armory.AssaultFeed.Round);
            stock.Spare(2, 10, Armory.AssaultFeed.Magazine);
            stock.Spare(1, 12, Armory.AssaultFeed.Empty);
            stock.Spare(1, 13, Armory.AssaultFeed.Unknown);
            stock.Spare(2, 13, Armory.AssaultFeed.Unknown);
            stock.Spare(3, 14, Armory.AssaultFeed.Round);
            stock.Spare(99, 15, Armory.AssaultFeed.Round);
            var none = stock.Report(2);
            Check("已裝、空匣、未知供彈和空槍各自排除，不挪用他槍的裝填",
                none.Guns == 3 && none.Ready == 2 && none.Equipped == 0 && !none.Enough);
            Check("同一匣不算兩次，未知供彈不折算發數，無對應槍的彈藥不列入",
                none.Rounds == 2 && none.Magazines == 1 && none.Unknown == 1);

            stock.Spare(1, 20, Armory.AssaultFeed.Magazine);
            stock.Spare(2, 20, Armory.AssaultFeed.Magazine);
            var one = stock.Report(2);
            Check("兩把槍共用唯一備匣，只能配給一人",
                one.Magazines == 2 && one.Equipped == 1 && !one.Enough && one.Advice.Contains("1 份相容備彈"));
            // Only gun 1 accepts the second cartridge. Assigning the first magazine to gun 1 greedily would lose a kit.
            stock.Spare(1, 21, Armory.AssaultFeed.Round);
            var two = stock.Report(2);
            Check("通用匣留給只能用它的槍，另一把改用專用彈",
                two.Rounds == 3 && two.Magazines == 2 && two.Equipped == 2 && two.Enough);
            var four = stock.Report(4);
            Check("缺槍、未裝填分項建議，備彈不會自動裝入空槍",
                !four.Enough && four.Equipped == 2 && four.Advice.Contains("補槍 1 把") && four.Advice.Contains("裝填 1 把"));
            Check("未指定出擊人數不能宣稱足夠", !stock.Report(-1).Enough && stock.Report(-1).Fighters == 0);
            stock.InGun(21, Armory.AssaultFeed.Round);
            var reloaded = stock.Report(2);
            Check("後來確認在槍內的彈藥，從備彈配對移除但不重複入帳",
                reloaded.Rounds == 3 && reloaded.Equipped == 1 && !reloaded.Enough);

            if (!Config.IsAuthority) { return; }
            var officer = ManagedBots().FirstOrDefault(c => c.IsHuman && !HomeScope.IsDweller(c) && WorldState.IsCrewSub(c.Submarine));
            if (officer == null) { return; }
            // Inspect only cabinet metadata. Never look inside another vessel's, locked, protected or sale storage.
            var excluded = ItemScan.Of(ScanBucket.FixedContainer).Where(box => box != null && !box.Removed && box.ParentInventory == null &&
                (!WorldState.IsCrewSub(box.Submarine) || TakeGate.Keeps(box) || Storage.IsSalePile(box) ||
                 DeconBins.IsBin(box) || box.OwnInventory?.Locked == true || Armory.IsLocked(box, officer))).Take(24).ToList();
            if (excluded.Count > 0)
            {
                Check("外艇、封存、待售、拆解與無權開啟的櫃子不進出擊盤點",
                    excluded.All(box => !Armory.AssaultCabinet(box, officer)), $"抽查 {excluded.Count} 櫃");
            }
            int refused = TakeGate.Refused, queued = WorkBoard.Queued;
            var ledger = ItemLedger.Counts;
            var first = Armory.AssaultStock(officer, 1);
            var second = Armory.AssaultStock(officer, 3);
            Check("連查公庫不排新工作、不寫物品帳、不觸發取用拒絕",
                WorkBoard.Queued == queued && TakeGate.Refused == refused && ItemLedger.Counts == ledger);
            Check("同一刻改變隊伍人數不改變公庫實物或可配人數",
                first.Guns == second.Guns && first.Ready == second.Ready && first.Equipped == second.Equipped &&
                first.Rounds == second.Rounds && first.Magazines == second.Magazines && first.Unknown == second.Unknown &&
                first.Equipped <= first.Ready && first.Ready <= first.Guns && 2 * first.Equipped <= first.Rounds + first.Magazines, first.Detail);
        }
    }
}
