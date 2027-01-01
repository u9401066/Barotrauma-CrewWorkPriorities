using Barotrauma;
using System.Linq;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Read-only assertions for the normal self-test. Mutation is confined to an empty sandbox scenario.</summary>
    internal static partial class DevTest
    {
        private static void CooperationChecks()
        {
            GoalLink Link(WorkKind kind, int target, int sub = 0) => BoardKinds.GoalOf(new WorkKey(kind, target, sub));
            var patient = Link(WorkKind.Treat, 170);
            var runner = Link(WorkKind.Help, 170);
            Check("合作：主救、送藥、後送按患者分組，其他患者不混進來",
                patient.Kind == GoalKind.Care && runner.Kind == patient.Kind && runner.Target == patient.Target &&
                Link(WorkKind.Extract, 170).Target == patient.Target && Link(WorkKind.Carry, 171).Target != patient.Target);
            Check("合作：隊長與患者即使同人，也分開顯示出擊與救護",
                Link(WorkKind.Boarding, 170, 2).Kind == GoalKind.Sortie &&
                Link(WorkKind.Boarding, 170, 3).Target == patient.Target);
            Check("合作：送藥不必等主救結束，值勤也不必等到整備結束",
                BoardKinds.RequirementOf(new WorkKey(WorkKind.Help, 170)).Condition == GoalCondition.None &&
                BoardKinds.RequirementOf(new WorkKey(WorkKind.Helm, 3)).Condition == GoalCondition.None);
            var rule = BoardKinds.RequirementOf(new WorkKey(WorkKind.StowSuit, 171));
            Check("合作：同人穿戴優先，其他人可歸還", rule.Condition == GoalCondition.WaitForRelease &&
                rule.Other.Equals(new WorkKey(WorkKind.SuitUp, 171)) && !rule.Other.Equals(new WorkKey(WorkKind.SuitUp, 170)));
            var guard = BoardKinds.RequirementOf(new WorkKey(WorkKind.Job, 172, (int)ErrandSource.NestGuard));
            Check("合作：主工接手才放行，換手、受阻、撤回時掩護暫停，接替後重新放行",
                guard.Other.Equals(new WorkKey(WorkKind.Job, 172, (int)ErrandSource.NestBurn)) &&
                guard.WaitFor(true, true, false) == null && guard.WaitFor(true, false, false) != null &&
                guard.WaitFor(true, true, true) != null && guard.WaitFor(false, true, false) != null &&
                guard.WaitFor(true, true, false) == null);
            var lending = Link(WorkKind.Job, (57 << 8) | 4, (int)ErrandSource.Lending);
            Check("合作：借用與送物資認借用者，不把打包編號當人", lending.Kind == GoalKind.Supply && lending.Target == 57);
            Check("合作：個人與停用差事不虛報人數", new[] { ErrandSource.Tidy, ErrandSource.Foam, ErrandSource.Restock }
                .All(source => Link(WorkKind.Job, 17, (int)source).Kind == GoalKind.None));
            Check("合作：主發單人自己的封鎖優先於暫時前置",
                new FeedEntry { State = FeedState.Blocked, Why = "路斷", Dependency = "稍等" }.Why == "路斷");
        }

        /// <summary>A nested loose item cannot become a second job between cabinet refreshes.</summary>
        private static void CheckCrateInTransit()
        {
            var bot = Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && c.Inventory != null &&
                !c.IsIncapacitated && !c.HeldItems.Any() && c.CurrentHull != null);
            if (bot == null || Entity.Spawner == null || !Prefab("metalcrate", out var prefab) || !Prefab("wrench", out var tool))
            {
                Log("goals crate 缺少空手船員或物品");
                return;
            }
            Entity.Spawner.AddItemToSpawnQueue(prefab, bot.WorldPosition, onSpawned: crate =>
            {
                Entity.Spawner.AddItemToSpawnQueue(tool, crate.OwnInventory, onSpawned: item =>
                {
                    try
                    {
                        bool held = bot.Inventory.TryPutItem(crate, bot, new List<InvSlotType> { InvSlotType.LeftHand | InvSlotType.RightHand });
                        bool inside = item.Container == crate && bot.HeldItems.Contains(crate);
                        bool hidden = Storage.InTransit(crate) && !Storage.MapCabinets().Contains(crate) &&
                            !Storage.CabinetInfo(crate, out _, out _, out _);
                        bool counted = CarryLedger.Units(bot).Any(u => u.In == crate.OwnInventory && u.In.GetItemsAt(u.Slot).Contains(item));
                        bool locked = Storage.InMovingCrate(item) && !Storage.MayOffer(item, GameClock.Now, out _, put: false) &&
                            CarryLedger.KeptBy(bot, item, new Dictionary<Item, string>(), GameClock.Now, out _) != null;
                        Log($"goals crate held={held} inside={inside} hidden={hidden} counted={counted} locked={locked}");
                    }
                    finally
                    {
                        Entity.Spawner.AddEntityToRemoveQueue(crate);
                    }
                });
            });
        }

        /// <summary>Exercise the feed and both console views synchronously. Notices neither dispatch a hand nor create history.</summary>
        private static void MedicineGoalScenario()
        {
            WorkKey Craft(int id) => new WorkKey(WorkKind.Job, id, (int)ErrandSource.Crafting);
            bool Free(WorkKey k) => !WorkFeed.TryGet(k, out _) && !WorkFeed.Ended.ContainsKey(k) && Leases.Holder(k) == null;
            var crew = Roster.Bots.Where(c => c != null && !c.Removed && !c.IsDead && WorldState.IsCrewSub(c.Submarine) &&
                Free(Craft(c.ID)) && Free(new WorkKey(WorkKind.Help, c.ID))).Take(2).ToArray();
            if (crew.Length < 2) { Check("救護分工：需要兩名沒有備藥與送藥工作的船員", false); return; }
            var first = Craft(crew[0].ID);
            var second = Craft(crew[1].ID);
            var runner = new WorkKey(WorkKind.Help, crew[0].ID);
            var normal = MedicalCrafting.NormalOffer(Craft(crew[0].Submarine.ID), 0, null);
            var clinic = BoardKinds.GoalOf(normal.Key);
            Check("救護分工：一般製藥仍歸診所，危急備藥不新增等候條件",
                clinic.Kind == GoalKind.Clinic && clinic.Target == 0 &&
                BoardKinds.RequirementOf(first).Condition == GoalCondition.None &&
                BoardKinds.RequirementOf(runner).Condition == GoalCondition.None);
            void Notice(WorkKey key, string label) =>
                WorkFeed.Publish(new WorkOffer(key, label, "goals", 400f, clock: 30f, cls: WorkClass.Life, advisory: true));
            try
            {
                Notice(first, "演練甲製藥");
                Notice(second, "演練乙製藥");
                Notice(runner, "演練甲送藥");
                string a = BoardConsole.Command($"goals care #{first.Target}");
                string b = BoardConsole.Command($"goals care #{second.Target}");
                Check("救護分工：備藥與送藥同案，不串到另一名患者",
                    a.Contains("演練甲製藥") && a.Contains("演練甲送藥") && !a.Contains("演練乙") &&
                    b.Contains("演練乙製藥") && !b.Contains("演練甲"));
                Notice(first, "演練甲取成品");
                string report = BoardConsole.Command("emergency");
                a = BoardConsole.Command($"goals care #{first.Target}");
                Check("救護分工：同筆工作改取成品，緊急板仍各有一案",
                    a.Contains("演練甲取成品") && !a.Contains("演練甲製藥") &&
                    report.Contains($"急救 #{first.Target} ") && report.Contains($"急救 #{second.Target} ") &&
                    report.Contains("演練甲取成品") && report.Contains("演練乙製藥") &&
                    !BoardConsole.Command("goals clinic").Contains("演練甲"));
            }
            finally
            {
                foreach (var key in new[] { first, second, runner }) { WorkFeed.Resolve(key, WorkOutcome.Gone); }
            }
        }

        private static void CooperationScenario(string[] parts)
        {
            if (GameMain.GameSession?.GameMode?.Preset is not GameModePreset mode || mode.Identifier != "sandbox" ||
                !Config.IsAuthority || Character.CharacterList.Any(c => c.IsPlayer) || !WorkBoard.Active ||
                Gunnery.MusteringNow || WorkFeed.Count > WorkFeed.Cap - 10)
            {
                Log("goals 需要沒有真人、未整備且工作板有空位的沙盒");
                return;
            }
            if (parts.Contains("medicine")) { MedicineGoalScenario(); return; }
            WorkKey Job(int id, ErrandSource source) => new WorkKey(WorkKind.Job, id, (int)source);
            var lockDoor = PressureDoors.CloseKey(64001);
            var restore = Job(64001, ErrandSource.DoorRestore);
            var second = Job(64002, ErrandSource.DoorRestore);
            var guard = Job(64003, ErrandSource.NestGuard);
            var burn = Job(64003, ErrandSource.NestBurn);
            var suit = new WorkKey(WorkKind.SuitUp, 64004);
            var stow = new WorkKey(WorkKind.StowSuit, 64004);
            var alert = new WorkKey(WorkKind.FireTeam, 64005, WorkKey.OpenSub(0));
            var keys = new[] { restore, second, guard, burn, stow, suit, lockDoor, alert };
            if (keys.Any(k => Entity.FindEntityByID((ushort)k.Target) != null || WorkFeed.TryGet(k, out _) ||
                WorkFeed.Ended.ContainsKey(k) || Leases.Holder(k) != null))
            {
                Log("goals 測試編號已佔用");
                return;
            }
            int ok = 0, fail = 0;
            void Expect(bool result, string title)
            {
                if (result) { ok++; }
                else { fail++; Log($"goals FAIL {title}"); }
            }
            void Offer(WorkKey key) => WorkFeed.Publish(new WorkOffer(key, "並行測試", "goals", 40f, cls: WorkClass.Support));
            FeedEntry Entry(WorkKey key) => WorkFeed.TryGet(key, out var result) ? result : null;
            try
            {
                foreach (var key in keys) { Offer(key); }
                WorkFeed.Publish(new WorkOffer(alert, "火警", "goals", 1f, cls: WorkClass.Ship, advisory: true));
                WorkFeed.RefreshGoals();
                WorkFeed.Resolve(alert, WorkOutcome.Gone);
                Expect(!WorkFeed.Ended.ContainsKey(alert), "火場警報不算第三個已結束的滅火工作");
                int before = Entry(restore).Version;
                Expect(Entry(restore).State == FeedState.Blocked && Entry(second).State == FeedState.Open, "同門相依、另一門可走");
                Expect(Entry(guard).State == FeedState.Blocked && Entry(burn).State == FeedState.Open, "主工未接令不得單派掩護");
                Expect(Entry(stow).State == FeedState.Blocked && Entry(suit).State == FeedState.Open, "穿戴先於收回");
                string text = BoardConsole.Command("goals restore #64001");
                Expect(text.Contains("等隔水任務解除") && !text.Contains("64002"), "查詢過濾");
                Log("goals gated " + text);
                Offer(restore);
                Expect(Entry(restore).Version == before, "重複發布不搶新名額");
                WorkFeed.Block(restore, "外部封鎖");
                WorkFeed.Resolve(lockDoor, WorkOutcome.Gone);
                WorkFeed.Resolve(suit, WorkOutcome.Done);
                WorkFeed.RefreshGoals();
                Expect(Entry(restore).State == FeedState.Blocked && Entry(restore).Why == "外部封鎖", "撤令保留原有封鎖");
                Expect(Entry(stow).State == FeedState.Open && Entry(restore).Version > before, "可重新派工");
                WorkFeed.Block(restore, null);
                Expect(Entry(restore).State == FeedState.Open, "解除外部封鎖");
                WorkFeed.Resolve(restore, WorkOutcome.Gone);
                WorkFeed.Resolve(second, WorkOutcome.Done);
                Expect(!WorkFeed.Ended[restore].Done && WorkFeed.Ended[second].Done, "撤令不是完成");
                Log("goals outcomes " + BoardConsole.Command("goals restore"));
                Offer(restore);
                Expect(!WorkFeed.Ended.ContainsKey(restore) && Entry(restore).State == FeedState.Open, "重開清掉前次結果");
                Offer(lockDoor);
                WorkFeed.RefreshGoals();
                Expect(Entry(restore).State == FeedState.Blocked, "已重開的門再次出現隔水需求");
            }
            finally
            {
                foreach (var key in keys) { WorkFeed.Resolve(key, WorkOutcome.Gone); }
            }
            Log($"goals prerequisites pass={ok} fail={fail}");
            Log("goals start " + BoardConsole.Command("battle start"));
            int most = 0;
            foreach (int time in new[] { 2, 8, 16, 26 })
            {
                After(time, "goals battle", () =>
                {
                    int hands = Leases.Table.Where(l => l.Live && l.Bot != null &&
                        l.State is LeaseState.Travelling or LeaseState.Working &&
                        BoardKinds.GoalOf(l.Key).Kind == GoalKind.Battle).Select(l => l.Bot.ID).Distinct().Count();
                    if (hands > most) { most = hands; }
                    Log($"goals battle +{time} hands={hands} " + BoardConsole.Command("goals battle"));
                });
            }
            After(27, "goals stand down", () => Log("goals stop " + BoardConsole.Command("battle stop")));
            After(36, "goals released", () =>
            {
                Log($"goals released peak={most} muster={Gunnery.MusteringNow} " + BoardConsole.Command("goals battle"));
                Log("goals snapshot " + BoardConsole.Command("goals"));
                CheckCrateInTransit();
            });
        }
    }
}
