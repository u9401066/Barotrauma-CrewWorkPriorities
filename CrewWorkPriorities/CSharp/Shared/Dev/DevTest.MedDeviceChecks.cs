using Barotrauma;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's reusable medical devices (2.18.1: the medic kept making AutoPulses). Without a round or a mod:
    /// which item XML is a device (it puts its own condition back once it breaks), that a device counts aboard whatever
    /// its condition, and that one is made at most its need per round (a cancelled batch not counted); what counts as
    /// ours aboard, a kit item all worn by others is missing, and passengers aren't kept from a device. With
    /// Neurotrauma: its devices are known and its consumables aren't, the kit wants one of each device and no manual
    /// defibrillator, and in a round every AutoPulse aboard is counted whatever its condition, by the port checklist
    /// too, which names who wears one.
    /// </summary>
    internal static partial class DevTest
    {
        private static void MedDeviceChecks()
        {
            // Neurotrauma 2.0.14h1 (XML\Items\OtherEquipment.xml): the AutoPulse's pulse while worn, the AED's cooldown
            // (written here in other cases and with a list of targets, as the game reads them too).
            const string autoPulse = @"<Item identifier=""autocpr""><Wearable slots=""Any,OuterClothes"">
                <StatusEffect type=""OnWearing"" target=""This"" Condition=""-100"" disabledeltatime=""true"" delay=""0.3"" stackable=""false""><Condition Condition=""gte 99"" /></StatusEffect>
                <StatusEffect type=""OnBroken"" target=""This"" Condition=""100"" disabledeltatime=""true"" delay=""3"" stackable=""false"" /></Wearable></Item>";
            const string aed = @"<Item identifier=""aed""><MeleeWeapon><StatusEffect type=""OnUse"" target=""This"" Condition=""-100"" />
                <StatusEffect type=""onbroken"" target=""UseTarget, this"" condition=""100"" delay=""5"" /></MeleeWeapon></Item>";
            Check("會自己回滿的醫療裝置：AutoPulse（穿著時脈動）、AED（電擊後冷卻）",
                MedicalKnowledge.SelfRestoring(XElement.Parse(autoPulse)) && MedicalKnowledge.SelfRestoring(XElement.Parse(aed)));
            var others = new (string Name, string Xml)[]
            {
                ("針頭（壞了就移除）", @"<Item><MeleeWeapon><StatusEffect type=""OnBroken"" target=""This""><Remove /></StatusEffect></MeleeWeapon></Item>"),
                ("停滯袋（穿著時一直扣，壞了移除）", @"<Item><Wearable><StatusEffect type=""OnWearing"" target=""This"" Condition=""-0.25"" />" +
                    @"<StatusEffect type=""OnBroken"" target=""This""><Remove /></StatusEffect></Wearable></Item>"),
                ("壞了加給別人、壞了扣自己、用的時候回滿", @"<Item><Holdable><StatusEffect type=""OnBroken"" target=""Character"" Condition=""100"" />" +
                    @"<StatusEffect type=""OnBroken"" target=""This"" Condition=""-100"" /><StatusEffect type=""OnUse"" target=""This"" Condition=""100"" /></Holdable></Item>"),
            };
            var wrong = others.Where(o => MedicalKnowledge.SelfRestoring(XElement.Parse(o.Xml))).Select(o => o.Name).ToList();
            Check("不是裝置：針頭、停滯袋，以及壞了不會把自己加回來的", wrong.Count == 0, string.Join("、", wrong));
            Check("船上數量：裝置不看耐久（病人身上 0% 的 AutoPulse 也算），消耗品 1% 以上才算",
                MedicalKnowledge.Counts(0f, true) && !MedicalKnowledge.Counts(0f, false) && !MedicalKnowledge.Counts(0.5f, false) && MedicalKnowledge.Counts(1f, false));
            Check("醫療製作：裝置每回合最多做到需要的數量（算不到的不會一直補），消耗品不限",
                MedicalCrafting.MayStart(0, 1, true) && !MedicalCrafting.MayStart(1, 1, true) && !MedicalCrafting.MayStart(3, 2, true) && MedicalCrafting.MayStart(5, 2, false));
            // Only a batch that turned up counts toward that limit: one the fabricator cancelled is tried again.
            bool? making = MedicalCrafting.Made(true, 0, 0), cancelled = MedicalCrafting.Made(false, 0, 0), made = MedicalCrafting.Made(false, 0, 1);
            Check("醫療製作：開工後被取消（玩家按取消、材料被拿走）不算做了，還能再做；做出來的才算",
                making == null && cancelled == false && made == true && MedicalCrafting.MayStart(cancelled == true ? 1 : 0, 1, true));
            Check("船上數量的範圍：船上的（含船上的屍體）、活著的船員帶著的才算；船外的屍體、偷來的不算",
                MedicalKnowledge.Ours(false, true, false) && MedicalKnowledge.Ours(false, false, true) &&
                !MedicalKnowledge.Ours(false, false, false) && !MedicalKnowledge.Ours(true, true, true));
            Check("整備清單：裝置全部穿在別人身上也算「一個都沒有」",
                MedicalKnowledge.KitMissing(1, 1, 1) && MedicalKnowledge.KitMissing(0, 0, 1) && !MedicalKnowledge.KitMissing(2, 1, 1) && !MedicalKnowledge.KitMissing(0, 0, 0));
            Check("乘客不危急時留給船員的：最後幾份消耗品，不包括裝置（甦醒球、AED 用完幾秒就回滿）",
                Passengers.Rationed(2, 2, false) && !Passengers.Rationed(3, 2, false) && !Passengers.Rationed(1, 2, true));
            if (!NtBridge.Present) { return; }

            var missed = new[] { "autocpr", "aed", "bvm", "bloodanalyzer" }
                .Where(id => ItemPrefab.Prefabs.ContainsKey(id.ToIdentifier()) && !MedicalKnowledge.IsDevice(id.ToIdentifier()))
                .Concat(new[] { "gypsum", "needle", "adrenaline", "antibloodloss1", "stasisbag" }.Where(id => MedicalKnowledge.IsDevice(id.ToIdentifier()))).ToList();
            Check("Neurotrauma：AutoPulse、AED、甦醒球、血液分析儀算裝置；石膏、針頭、腎上腺素、食鹽水、停滯袋不算", missed.Count == 0, $"認錯：{string.Join(",", missed)}");
            var kit = MedicalKnowledge.Kit();
            int Need(string id) => kit.FirstOrDefault(k => k.Item == id)?.Need ?? -1;
            Check("醫療整備：AutoPulse、AED、甦醒球各 1 個，手動電擊器不列（有 AED 就夠），石膏照 <Medical kit>、食鹽水 4",
                Need("autocpr") == 1 && Need("aed") == 1 && Need("bvm") == 1 && Need("defibrillator") == -1 &&
                Need("gypsum") == MedicalKnowledge.KitCount && Need("antibloodloss1") == 4,
                string.Join("、", kit.Select(k => $"{k.Item}={k.Need}")));
            if (Submarine.MainSub == null) { return; }
            // In a round: every AutoPulse aboard or on one of us counts, worn by a patient (mostly at 0) too.
            var aboard = Item.ItemList.Where(i => !i.Removed && i.Prefab.Identifier == "autocpr" && MedicalKnowledge.Ours(i)).ToList();
            int counted = MedicalKnowledge.CountAboard("autocpr".ToIdentifier());
            Check("船上的 AutoPulse 不管耐久都算", counted == aboard.Count,
                $"算到 {counted}，船上 {aboard.Count}（耐久 {string.Join("、", aboard.Select(i => $"{i.ConditionPercentage:0}%"))}）");
            // The port checklist says the number the medic makes by (2.18.0 counted its own way, from 1% condition).
            if (!ItemPrefab.Prefabs.TryGet("autocpr".ToIdentifier(), out var prefab) || !Config.IsAuthority) { return; }
            string line = Readiness.Report().Split('\n').FirstOrDefault(l => l.Contains($"醫療：{prefab.Name.Value} "))?.Trim() ?? "沒有這一行";
            Check("整備清單的 AutoPulse 和醫官製作用同一個數字", line.Contains($"醫療：{prefab.Name.Value} {counted}/"), line);
            int worn = MedicalKnowledge.WornBy("autocpr".ToIdentifier()).Count;
            Check("整備清單寫出穿在誰身上的 AutoPulse", worn == 0 ? !line.Contains("身上，要用得先脫下來") : line.Contains($"其中 {worn} 個穿在"), line);
        }
    }
}
