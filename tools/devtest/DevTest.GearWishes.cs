namespace CrewWorkPriorities
{
    /// <summary>Exercise the real wish queue with inert quote identities and a simulated clock.</summary>
    internal static partial class DevTest
    {
        private static void GearWishChecks()
        {
            Check("裝備原料：報價只取公共庫存，不拿製作者自己的物資或其他船員的物品",
                GearWishRules.MayUsePart(false, false, false, false) &&
                !GearWishRules.MayUsePart(false, true, true, false) &&
                !GearWishRules.MayUsePart(false, true, false, false));
            Check("裝備原料：本人剛取回的指定原料准許開工，轉給他人、仍在庫中或中途有勤務保留均停止",
                GearWishRules.MayUsePart(true, true, true, false) &&
                !GearWishRules.MayUsePart(true, true, false, false) &&
                !GearWishRules.MayUsePart(true, false, false, false) &&
                !GearWishRules.MayUsePart(true, true, true, true) &&
                !GearWishRules.MayUsePart(false, false, false, true));
            Check("裝備已領取：開工後同件舊衣成為贈物或勤務保留，只收貨不換下",
                StockTargets.MayWearReceipt(true, true, false, false) &&
                !StockTargets.MayWearReceipt(true, true, true, false) &&
                !StockTargets.MayWearReceipt(true, true, false, true));
            Check("裝備已領取：原先的穿戴條件或欄位物品變動後不自動換裝",
                !StockTargets.MayWearReceipt(false, true, false, false) &&
                !StockTargets.MayWearReceipt(true, false, false, false));
            var list = new GearWishList<object>();
            var wrench = new object();
            var suit = new object();
            var spare = new object();
            Check("裝備願望：同人不同配裝、不同人同品都不重複排隊",
                list.Add(wrench, 1, "repair", "wrench", 5) &&
                !list.Add(suit, 1, "body", "suit", 5) &&
                !list.Add(spare, 2, "tool", "wrench", 5) &&
                list.Add(suit, 2, "body", "suit", 6));
            Check("裝備願望：先到先問，玩家決定前不發第二張",
                list.Offer() == wrench && list.Offer() == null && list.Offered == wrench);
            list.Prune(10, quote => quote != wrench);
            Check("裝備願望：換職、已領取或途中補貨撤回舊單，下一位可接續",
                list.Offered == null && !list.Waiting(1) && !list.Listed("wrench") && list.Offer() == suit);
            list.End(wrench);
            Check("裝備願望：遲到的撤回不關掉下一位的請示", list.Offered == suit);
            list.Remember(2, "body", "suit", 2, 12, 120);
            list.End(suit);
            Check("裝備願望：拒絕涵蓋同件異名和同欄替代品，其他人仍能請示",
                !list.Ready(2, "outer", "suit", 9000) && !list.Ready(2, "body", "coat", 9000) &&
                list.Ready(2, "head", "hat", 13) && list.Ready(1, "body", "suit", 13));
            list.NewVisit(15);
            Check("裝備願望：再次靠港解除上次的拒絕", list.Ready(2, "body", "suit", 15));
            list.Remember(1, "repair", "wrench", 3, 20, 90);
            Check("裝備願望：略過跟隨設定的冷卻，不能以另一個配裝項繞過",
                !list.Add(wrench, 1, "tool", "wrench", 109) && !list.Ready(1, "repair", null, 109) &&
                list.Add(wrench, 1, "tool", "wrench", 110));
            list.Remember(2, "body", "suit", 1, 110, 60);
            Check("裝備願望：核准後保留冷卻，且不鎖別人的配裝",
                !list.Ready(2, "body", "suit", 169) && list.Ready(2, "body", "suit", 170) &&
                list.Ready(1, "body", "suit", 111));
            list.Remember(4, "face", "mask", 3, 110, 300);
            list.NewVisit(112);
            Check("裝備願望：靠港保留核准與略過的剩餘時限，到期才可再問",
                !list.Ready(2, "body", "coat", 169) && !list.Ready(2, "other", "suit", 169) &&
                !list.Ready(4, "face", "other", 409) && !list.Ready(4, "other", "mask", 409) &&
                list.Ready(2, "body", "suit", 170) && list.Ready(4, "face", "mask", 410));
            list.Remember(1, "body", "suit", 0, 115, 180);
            Check("裝備願望：中斷不算答覆", list.Add(suit, 3, "body", "suit", 115) &&
                list.Ready(1, "body", "suit", 115) && list.Offer() == wrench);
            list.Prune(355, _ => true);
            Check("裝備願望：未送出的報價逾時清除，已開啟的由決策視窗處理",
                list.Offered == wrench && !list.Waiting(3));
            list.End(wrench);
            Check("裝備願望：關窗釋放名額，失效報價不復活",
                list.Offer() == null && list.Add(spare, 2, "tool", "wrench", 360));
            list.Prune(361, _ => false);
            Check("裝備願望：關閉裝備請示或自製後不保留尚未發出的報價",
                list.Offer() == null && !list.Listed("wrench") && !list.Waiting(2));
        }
    }
}
