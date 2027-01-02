using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Direct delivery and two-way clothing exchanges, independent of live inventories.</summary>
    internal static partial class DevTest
    {
        internal static void HandOverChecks()
        {
            Check("交付：只准受管同隊人員，途中玩家接管即停，指定玩家支援仍可送",
                HandOverRules.Pair(true, true, true, false, false) && !HandOverRules.Pair(true, false, true, false, false) &&
                !HandOverRules.Pair(true, true, false, false, true) && !HandOverRules.Pair(false, true, true, false, false) &&
                HandOverRules.Pair(true, true, false, true, true) && !HandOverRules.Pair(true, true, true, true, false));
            Check("借用：不借最後一件必要工具，急救藥可送，已有足量備品可借",
                !HandOverRules.Retains(1, 0, false, false) && !HandOverRules.Retains(2, 1, true, false) &&
                HandOverRules.Retains(1, 0, true, true) && !HandOverRules.Retains(1, 0, false, true) &&
                HandOverRules.Retains(2, 2, false, false));
            Check("交付：不擠走救援工具、不塞入玩家雙手，空手可接急救品或長槍",
                HandOverRules.Hands(true, false, true, false) && HandOverRules.Hands(false, true, true, false) &&
                !HandOverRules.Hands(true, true, false, false) && !HandOverRules.Hands(true, true, true, true) &&
                !HandOverRules.Hands(false, false, true, false));
            var crate = new[] { InvSlotType.LeftHand | InvSlotType.RightHand };
            var suit = new[] { InvSlotType.OuterClothes, crate[0] };
            var ammunition = new[] { InvSlotType.LeftHand, InvSlotType.RightHand };
            Check("玩家點名的大箱、潛水衣、彈藥箱可近身放下，普通物品、穿戴限定與未請求者不可",
                AIObjectiveDeliver.HandCargo(true, crate) && AIObjectiveDeliver.HandCargo(true, suit) &&
                AIObjectiveDeliver.HandCargo(true, ammunition) && !AIObjectiveDeliver.HandCargo(false, crate) &&
                !AIObjectiveDeliver.HandCargo(true, new[] { InvSlotType.LeftHand, InvSlotType.Any }) &&
                !AIObjectiveDeliver.HandCargo(true, new[] { InvSlotType.OuterClothes }));
            Check("大件放下要驗證離手、同艙和實際距離，不能只看放下回呼",
                AIObjectiveDeliver.Landed(true, true, 40f * 40f) && !AIObjectiveDeliver.Landed(false, true, 0f) &&
                !AIObjectiveDeliver.Landed(true, false, 0f) && !AIObjectiveDeliver.Landed(true, true, 150f * 150f));
            bool started = false, reentered = false;
            int puts = 0;
            bool Put()
            {
                puts++;
                reentered = HandOverRules.Once(ref started, () => true, () => true);
                return true;
            }
            bool first = HandOverRules.Once(ref started, Put, () => true);
            Check("交付：入袋回呼重入與重複完成只交付一次",
                first && !reentered && !HandOverRules.Once(ref started, Put, () => true) && puts == 1);
            started = false;
            Check("交付：宣稱成功卻不屬於收件人仍未完成", !HandOverRules.Once(ref started, () => true, () => false));
            started = false;
            Check("交付：無空位時不驗收，不再重試同一筆", !HandOverRules.Once(ref started, () => false, () => throw new System.InvalidOperationException()) &&
                !HandOverRules.Once(ref started, () => true, () => true));
            int changes = 0;
            bool Restore() { changes = 0; return true; }
            Check("互換：中途空間不足或驗收不符即還原，不將還原失敗當作成功",
                HandOverRules.Exchange(() => ++changes > 1, () => true, Restore) == HandOverRules.Result.Restored && changes == 0 &&
                HandOverRules.Exchange(() => ++changes == 1, () => false, Restore) == HandOverRules.Result.Restored && changes == 0 &&
                HandOverRules.Exchange(() => false, () => false, () => false) == HandOverRules.Result.Incomplete &&
                HandOverRules.Exchange(() => ++changes == 1, () => true, Restore) == HandOverRules.Result.Complete && changes == 1);
            bool caught = false;
            try { HandOverRules.Exchange(() => throw new System.InvalidOperationException(), () => true, Restore); }
            catch (System.InvalidOperationException) { caught = true; }
            Check("互換：其他模組回呼失敗時先執行還原", caught && changes == 0);
        }
    }
}
