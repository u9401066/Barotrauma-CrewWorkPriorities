using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for the medicine stock (2.20.5): the planner on made-up recipes (an ingredient made first,
    /// one recipe too deep refused, loops refused, the salvage source by least value and above its keep count, the last
    /// unit a more urgent medicine needs left alone unless that one can't be made, the switches), what is more urgent,
    /// what is never salvaged (a mining mission's ore), what is taken out of a machine, what a medic on standby or on
    /// its round takes on, the plan in words, and medical.xml's &lt;Salvage&gt; rows as read. All pure but the last: no
    /// round needed.
    /// </summary>
    internal static partial class DevTest
    {
        private static Identifier Id(string id) => id.ToIdentifier();

        private static CraftPlanner.Recipe MadeFrom(string output, int amount, params (string Item, int Count)[] needs) => new CraftPlanner.Recipe
        {
            Output = Id(output),
            Amount = amount,
            Needs = needs.Select(n => new CraftPlanner.Need { Any = new[] { Id(n.Item) }, Count = n.Count }).ToList(),
        };

        private static CraftPlanner.World StockWorld(Dictionary<string, int> have, params CraftPlanner.Recipe[] recipes)
        {
            var w = new CraftPlanner.World();
            foreach (var (id, n) in have) { w.Have[Id(id)] = n; }
            foreach (var group in recipes.GroupBy(r => r.Output)) { w.Recipes[group.Key] = group.ToList(); }
            return w;
        }

        private static CraftPlanner.Source Junk(string item, float value, int aboard, int keep, params (string Item, int Count)[] yields) => new CraftPlanner.Source
        {
            Item = Id(item),
            Value = value,
            Aboard = aboard,
            Count = aboard,
            Keep = keep,
            Yields = yields.ToDictionary(y => Id(y.Item), y => y.Count),
        };

        private static string Steps(CraftPlanner.Plan plan) =>
            string.Join(">", plan.Steps.Select(s => $"{(s.Kind == CraftPlanner.StepKind.Salvage ? "拆" : "做")}{s.Item}"));

        /// <summary>The match and final admission must agree on whose standby this exact medicine can pause.</summary>
        private static void StandbyMedicineChecks()
        {
            var id = Id("med");
            var stock = new MedicalCrafting.Target { Item = id, Need = 3, Patient = true };
            var missing = new[] { id };
            Check("病患備藥：目前確實缺藥才准離開待命，失效的需求不算",
                MedicalCrafting.DirectTarget(stock, missing) && !MedicalCrafting.DirectTarget(stock, new[] { Id("other") }));
            stock.Have = 1;
            Check("病患備藥：已有可用藥，補足一般庫存不能打斷待命", !MedicalCrafting.DirectTarget(stock, missing));
            var recipe = MadeFrom("med", 1, ("carbon", 1));
            var plan = CraftPlanner.Make(id, StockWorld(new Dictionary<string, int> { ["carbon"] = 1 }, recipe));
            Check("病患備藥：只准直接做指定成品", MedicalCrafting.OneBatch(plan, id) == null && MedicalCrafting.OneBatch(plan, Id("other")) != null);
            plan.Steps.Insert(0, new CraftPlanner.Step { Item = Id("ore"), Kind = CraftPlanner.StepKind.Salvage });
            Check("病患備藥：要先拆解就維持待命", MedicalCrafting.OneBatch(plan, id) != null);
            plan.Steps[0].Kind = CraftPlanner.StepKind.Craft;
            Check("病患備藥：要先做原料也維持待命", MedicalCrafting.OneBatch(plan, id) != null);

            var key = new WorkKey(WorkKind.Job, 31, (int)ErrandSource.Crafting);
            var direct = MedicalCrafting.NormalOffer(key, 1, new MedicalCrafting.DirectOrder { Medic = 7, Item = id });
            var ordinary = MedicalCrafting.NormalOffer(key, 1, null);
            var standby = new BoardLease { Key = new WorkKey(WorkKind.Standby, 7), Live = true };
            Check("病患備藥：只接替現有醫療待命，已接手救治或正在補庫的人不適用",
                MedicalCrafting.DirectDuty(standby, 7) && !MedicalCrafting.DirectDuty(standby, 8) &&
                !MedicalCrafting.DirectDuty(new BoardLease { Key = new WorkKey(WorkKind.Treat, 8), Live = true }, 7, key) &&
                !MedicalCrafting.DirectDuty(new BoardLease { Key = key, Live = true, Offer = ordinary }, 7, key) &&
                MedicalCrafting.DirectDuty(new BoardLease { Key = key, Live = true, Offer = direct }, 7, key));
            var member = new MemberRow(7, false, 1, 0, 0, MemberFitness.Fit, MemberAvail.Free, 70, 0, 0, 0, true, false, false);
            bool Agrees(WorkOffer offer, int sub, bool expected)
            {
                var held = new LeaseRow(new WorkKey(WorkKind.Standby, 7, sub), 7, WorkClass.Station, LeaseHold.Reserve, LeaseState.Working, 0, 0, 44f);
                var result = LeaseRules.Admit(offer, true, held, 20, ClearingHouse.Horizon, false, default, false, 0);
                var matrix = ClearingMatrix.Build(new[] { offer }, new[] { member }, new[] { new BidRow(7, key, offer.Value) }, new[] { held }, 20, null);
                return result.Verdict == (expected ? AdmitVerdict.GrantAndPark : AdmitVerdict.Refuse) &&
                    matrix.Why[0, 0] == (expected ? ClearingMatrix.Block.None : ClearingMatrix.Block.Reserve);
            }
            Check("病患備藥：配對與接單都只容許指定醫官暫停醫療待命，不動損管與其他人的待命",
                Agrees(direct, 0, true) && Agrees(direct, 1, false) && Agrees(ordinary, 0, false) &&
                !LeaseRules.MayPauseReserve(direct, new LeaseRow(new WorkKey(WorkKind.Standby, 8), 8, WorkClass.Station, LeaseHold.Reserve, LeaseState.Working, 0, 0, 44f)));
            Check("病患備藥：可勝過原地待命，仍是一般支援，不假報人命或玩家命令",
                direct.Value > MedBrief.StandbyPriority * (1f + LeaseRules.Stick(LeaseState.Working)) && !direct.NoDecline &&
                direct.Class == WorkClass.Support && direct.Stake.Layer == Layer.Rest && ordinary.Value == LeaseRules.ClassValue(WorkClass.Support));
        }

        private static void MedStockChecks()
        {
            StandbyMedicineChecks();
            var med = Id("med");
            // The play of 12-07: thiamine takes carbon ×2 and sulphuric acid; 20 carbon, no acid, crawler eggs in a cabinet.
            var thiamine = MadeFrom("med", 3, ("carbon", 2), ("acid", 1));
            var w = StockWorld(new Dictionary<string, int> { ["carbon"] = 20 }, thiamine);
            w.Sources.Add(Junk("egg", 200f, 2, 0, ("acid", 1)));
            var plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：缺的材料船上有東西拆得出來 → 先拆再合成（缺硫酸、櫃子裡有蟲卵）", Steps(plan) == "拆egg>做med" && plan.Steps[0].Makes == Id("acid"), Steps(plan));
            Check("藥品庫存：計畫怎麼說：「拿 Y 去拆出 Z，再合成」", CraftPlanner.Describe(plan, id => id.Value) == "拿egg去拆出acid，再合成", CraftPlanner.Describe(plan, id => id.Value) ?? "");
            w.Salvage = false;
            var none = CraftPlanner.Make(med, w);
            Check("藥品庫存：<Medical salvage=\"false\"> → 不拆，回報缺什麼", !none.Ok && none.Missing.Count == 1 && none.Missing[0].Item == Id("acid") && CraftPlanner.DescribeLack(none, id => id.Value) == "缺acid",
                $"{Steps(none)} {CraftPlanner.DescribeLack(none, id => id.Value)}");

            // An ingredient made first: the medicine takes saline, saline takes sodium and chlorine ×2.
            var ringer = MadeFrom("med", 1, ("saline", 1), ("carbon", 1));
            var saline = MadeFrom("saline", 2, ("sodium", 1), ("chlorine", 2));
            w = StockWorld(new Dictionary<string, int> { ["carbon"] = 1, ["sodium"] = 1, ["chlorine"] = 2 }, ringer, saline);
            plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：缺的材料自己做得出來 → 先做材料再合成（一層）", Steps(plan) == "做saline>做med" && CraftPlanner.Describe(plan, id => id.Value) == "先做saline，再合成", Steps(plan));
            w.Chains = false;
            Check("藥品庫存：<Medical chains=\"false\"> → 不先做材料", !CraftPlanner.Make(med, w).Ok);
            // One recipe too deep: the sodium would have to be made as well.
            w = StockWorld(new Dictionary<string, int> { ["carbon"] = 1, ["chlorine"] = 2, ["ore"] = 4 }, ringer, saline, MadeFrom("sodium", 1, ("ore", 1)));
            plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：材料的材料還要再做（第三層）→ 不做，回報缺那個材料", !plan.Ok && plan.Missing.Any(m => m.Item == Id("saline")), $"{Steps(plan)} {CraftPlanner.DescribeLack(plan, id => id.Value)}");
            // …but salvaged for the ingredient it is fine: deconstructing isn't a recipe down.
            w.Sources.Add(Junk("ore", 25f, 4, 0, ("sodium", 1)));
            plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：材料的材料可以用拆的（拆 → 做材料 → 合成）", Steps(plan) == "拆ore>做saline>做med", Steps(plan));

            // Loops: a recipe that takes its own output, and two that take each other.
            w = StockWorld(new Dictionary<string, int> { ["med"] = 0, ["carbon"] = 5 }, MadeFrom("med", 2, ("med", 1), ("carbon", 1)));
            plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：配方要用它自己做出來的東西 → 不做", !plan.Ok && plan.Missing.Any(m => m.Why == CraftPlanner.Lack.Loop), Steps(plan));
            w = StockWorld(new Dictionary<string, int>(), MadeFrom("med", 1, ("half", 1)), MadeFrom("half", 1, ("med", 1)));
            w.Sources.Add(Junk("med", 1f, 5, 0, ("half", 1)));
            plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：兩個配方互相要對方、或拆成品來做成品 → 不做", !plan.Ok, Steps(plan));

            // The source: the cheapest kind, but never below its keep count.
            w = StockWorld(new Dictionary<string, int> { ["carbon"] = 2 }, thiamine);
            w.Sources.Add(Junk("shard", 200f, 3, 0, ("acid", 2)));
            w.Sources.Add(Junk("egg", 80f, 2, 1, ("acid", 1)));
            plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：拆最不值錢的那一種（蟲卵 80 比碎片 200 便宜）", Steps(plan) == "拆egg>做med", Steps(plan));
            w.Sources[1].Keep = 2;
            plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：那一種只剩保留量（船上 2、留 2）→ 改拆別的", Steps(plan) == "拆shard>做med", Steps(plan));
            w.Sources[0].Keep = 3;
            plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：每一種都只剩保留量 → 不拆，回報「船上的要留著」", !plan.Ok && plan.Missing.Any(m => m.Item == Id("acid") && m.Why == CraftPlanner.Lack.Kept),
                $"{Steps(plan)} {CraftPlanner.DescribeLack(plan, id => id.Value)}");
            // Two needed, one from each: as many runs as it takes, each kind only as far as it goes.
            w = StockWorld(new Dictionary<string, int>(), MadeFrom("med", 1, ("acid", 2)));
            w.Sources.Add(Junk("egg", 80f, 1, 0, ("acid", 1)));
            w.Sources.Add(Junk("shard", 200f, 5, 0, ("acid", 1)));
            plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：要兩個、一種只有一個 → 各拆一個", Steps(plan) == "拆egg>拆shard>做med", Steps(plan));

            // The last unit: a more urgent medicine's ingredient is left alone, as an ingredient and as a salvage source.
            var cast = MadeFrom("cast", 1, ("calcium", 1));
            float urgent = CraftPlanner.Urgency(2, 0, true), calm = CraftPlanner.Urgency(4, 3, false), bare = CraftPlanner.Urgency(2, 0, false);
            Check("藥品庫存：急不急：有傷患要用的最先；其次看缺的比例（2 個缺 2 個 比 4 個缺 1 個急）", urgent > bare && bare > calm && CraftPlanner.Urgency(4, 3, true) > bare && CraftPlanner.Urgency(2, 5, false) == 0f,
                $"{urgent:0.00} {bare:0.00} {calm:0.00}");
            var castPlan = CraftPlanner.Make(Id("cast"), StockWorld(new Dictionary<string, int> { ["calcium"] = 1 }, cast));
            var otherPlan = CraftPlanner.Make(Id("other"), StockWorld(new Dictionary<string, int> { ["carbon"] = 9 }, MadeFrom("other", 1, ("carbon", 9))));
            var reserve = CraftPlanner.Reserve(calm, new[] { (urgent, castPlan), (calm, otherPlan) });
            Check("藥品庫存：更急的藥要的材料留一批的量；一樣急或比較不急的不留", castPlan.Ok && otherPlan.Ok && reserve.GetValueOrDefault(Id("calcium")) == 1 && !reserve.ContainsKey(Id("carbon")) &&
                CraftPlanner.Reserve(urgent, new[] { (urgent, castPlan) }).Count == 0, string.Join(",", reserve.Select(p => $"{p.Key}:{p.Value}")));
            // Thiamine at 0 of 2 with no acid and nothing to salvage for it: it holds no carbon back from the others.
            var stuck = CraftPlanner.Make(med, StockWorld(new Dictionary<string, int> { ["carbon"] = 2 }, thiamine));
            Check("藥品庫存：更急但船上做不出來的藥不保留材料（不然較不急的藥永遠「船上的要留著」）", !stuck.Ok && CraftPlanner.Reserve(calm, new[] { (urgent, stuck) }).Count == 0);
            // …and through salvage it can be made: then its last batch's ingredients are kept.
            var viaSalvage = StockWorld(new Dictionary<string, int> { ["carbon"] = 2 }, thiamine);
            viaSalvage.Sources.Add(Junk("egg", 80f, 1, 0, ("acid", 1)));
            var kept = CraftPlanner.Reserve(calm, new[] { (urgent, CraftPlanner.Make(med, viaSalvage)) });
            Check("藥品庫存：更急的藥要先拆才做得出來 → 照樣替它留材料（碳 2、硫酸 1）", kept.GetValueOrDefault(Id("carbon")) == 2 && kept.GetValueOrDefault(Id("acid")) == 1, string.Join(",", kept.Select(p => $"{p.Key}:{p.Value}")));
            w = StockWorld(new Dictionary<string, int> { ["calcium"] = 1 }, MadeFrom("med", 1, ("calcium", 1)));
            w.Floor[Id("calcium")] = reserve[Id("calcium")];
            plan = CraftPlanner.Make(med, w);
            Check("藥品庫存：最後一個材料是更急的藥要用的 → 不拿", !plan.Ok && plan.Missing.Any(m => m.Why == CraftPlanner.Lack.Kept), Steps(plan));
            w.Have[Id("calcium")] = 2;
            Check("藥品庫存：材料比保留量多一個 → 可以做", Steps(CraftPlanner.Make(med, w)) == "做med");
            w = StockWorld(new Dictionary<string, int> { ["calcium"] = 1 }, MadeFrom("med", 1, ("carbon", 1)));
            w.Sources.Add(Junk("calcium", 30f, 1, 0, ("carbon", 1)));
            w.Floor[Id("calcium")] = 1;
            Check("藥品庫存：更急的藥要用的最後一個材料，也不拿去拆", !CraftPlanner.Make(med, w).Ok);
            w.Floor.Clear();
            Check("藥品庫存：沒有人要留的就可以拆", Steps(CraftPlanner.Make(med, w)) == "拆calcium>做med");
            var unable = MadeFrom("med", 1, ("carbon", 1));
            unable.Able = false;
            plan = CraftPlanner.Make(med, StockWorld(new Dictionary<string, int> { ["carbon"] = 5 }, unable));
            Check("藥品庫存：船上的製造機做不出來（沒有配方、技能差太多）→ 不做，也說得出原因", !plan.Ok && plan.NoMaker && CraftPlanner.DescribeLack(plan, id => id.Value).StartsWith("船上的製造機做不出來"));

            // What is never salvaged, listed or not.
            double never = double.PositiveInfinity;
            Check("藥品庫存：列在 <Salvage> 也不拆：裝備武器、藥品、任務物品、珍貴工具、帶在身上的、使用中的",
                MedicalCrafting.Kept(true, false, false, false, false, false, never, 300.0, 0f, 300f) != null && MedicalCrafting.Kept(false, true, false, false, false, false, never, 300.0, 0f, 300f) != null &&
                MedicalCrafting.Kept(false, false, true, false, false, false, never, 300.0, 0f, 300f) != null && MedicalCrafting.Kept(false, false, false, true, false, false, never, 300.0, 0f, 300f) != null &&
                MedicalCrafting.Kept(false, false, false, false, true, false, never, 300.0, 0f, 300f) != null && MedicalCrafting.Kept(false, false, false, false, false, true, never, 300.0, 0f, 300f) != null);
            Check("藥品庫存：採礦任務要的那種礦石不拆（原版回合結束才數，拆掉一個任務就失敗；它沒有贓物或 ignorebyai 標記）；貨運任務物品、贓物也不拆",
                MedicalCrafting.MissionItem(false, false, true) && MedicalCrafting.MissionItem(true, false, false) && MedicalCrafting.MissionItem(false, true, false) && !MedicalCrafting.MissionItem(false, false, false) &&
                MedicalCrafting.Kept(false, false, MedicalCrafting.MissionItem(false, false, true), false, false, false, never, 300.0, 30f, 300f) != null);
            Check($"藥品庫存：做好的藥不留在機器裡：自己做的馬上取出；別人留的藥放了 {MedicalCrafting.LeftFor:0} 秒、沒人在用機器才取；不是藥的不取",
                MedicalCrafting.TakenOut(true, true, true, 0.0) && !MedicalCrafting.TakenOut(false, true, false, MedicalCrafting.LeftFor - 1.0) && MedicalCrafting.TakenOut(false, true, false, MedicalCrafting.LeftFor) &&
                !MedicalCrafting.TakenOut(false, true, true, 900.0) && !MedicalCrafting.TakenOut(false, false, false, 900.0));
            Check("藥品庫存：待命只接受傷患需要且一趟能完成的藥，巡房只做傷患現在需要的藥",
                MedicalCrafting.Takes(MedicalCrafting.Duty.Free, false, true) && MedicalCrafting.Takes(MedicalCrafting.Duty.Standby, true, false) &&
                !MedicalCrafting.Takes(MedicalCrafting.Duty.Standby, true, true) && !MedicalCrafting.Takes(MedicalCrafting.Duty.Standby, false, false) &&
                !MedicalCrafting.Takes(MedicalCrafting.Duty.Standby, false, true) && MedicalCrafting.Takes(MedicalCrafting.Duty.Round, true, true) && !MedicalCrafting.Takes(MedicalCrafting.Duty.Round, false, false));
            Check("藥品庫存：玩家拿過、或船員剛從船外帶回來 5 分鐘內的不拆；超過 salvagemax 的不拆；其餘可以",
                MedicalCrafting.Kept(false, false, false, false, false, false, 120.0, 300.0, 50f, 300f) != null && MedicalCrafting.Kept(false, false, false, false, false, false, never, 300.0, 301f, 300f) != null &&
                MedicalCrafting.Kept(false, false, false, false, false, false, 300.0, 300.0, 300f, 300f) == null);
            Check($"藥品庫存：技能不夠只會變慢，一批要超過 {MedicalCrafting.MaxBatchSeconds:0} 秒就不開始", MedicalCrafting.WorthStarting(MedicalCrafting.MaxBatchSeconds) && !MedicalCrafting.WorthStarting(MedicalCrafting.MaxBatchSeconds + 1f));

            // medical.xml as read: something is listed, every listed id exists, and none of them is medicine by the rule.
            var rows = MedicalKnowledge.SalvageRows;
            var listed = rows.SelectMany(r => r.Items).Distinct().ToList();
            var unknown = listed.Where(id => !ItemPrefab.Prefabs.ContainsKey(id)).ToList();
            Check("藥品庫存：medical.xml 的 <Salvage> 讀得到，列的物品都存在", rows.Count > 0 && unknown.Count == 0, $"{rows.Count} 列；不存在：{string.Join(",", unknown)}");
            var medicine = listed.Where(id => ItemPrefab.Prefabs.TryGet(id, out var p) && MedicalCrafting.Medicine(p)).ToList();
            Check("藥品庫存：<Salvage> 列的東西沒有一樣是藥（是藥的列了也不會拆）", medicine.Count == 0, string.Join(",", medicine));
        }
    }
}
