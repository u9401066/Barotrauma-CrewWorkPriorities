using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Orders and offers are not evidence of a manned, powered post or of an assembled assault team.</summary>
    internal static partial class DevTest
    {
        internal static void BattleGoalChecks()
        {
            AmmoOfficerChecks();
            Check("整備：未遇敵先上砲，危急損管先停演練，撤銷演練不解除真警戒",
                Gunnery.NeedStations(false, true, 0) && !Gunnery.NeedStations(false, true, 2) &&
                !Gunnery.NeedStations(false, false, 0) && Gunnery.NeedStations(true, false, 2));

            var fetch = new TripInfo(GearKind.Load, "整備送彈", 42f, TurretAmmo.RunnerCondition(true, true));
            Check("整備：未開火時也保留送彈優先度，只有派工板整備能免交戰條件",
                fetch.When == Cond.None && Executor.Trips.PriorityFor(fetch) == 42f &&
                TurretAmmo.RunnerCondition(false, true) == Cond.Combat && TurretAmmo.RunnerCondition(true, false) == Cond.Combat);
            Check("整備：解除、關閉派工板、危急損管都會撤回演練送彈，真正交火仍由戰鬥規則接管",
                TurretAmmo.RunnerEnabled(true, false, true, true, false) && !TurretAmmo.RunnerEnabled(true, false, false, true, false) &&
                !TurretAmmo.RunnerEnabled(true, false, true, false, false) && !TurretAmmo.RunnerEnabled(true, false, true, true, true) &&
                !TurretAmmo.RunnerEnabled(false, true, true, true, false) && TurretAmmo.RunnerEnabled(true, true, false, true, false));

            var post = new BoardLease { Key = new WorkKey(WorkKind.Gun, 7), Live = true };
            Leases.SetState(post, LeaseState.Travelling, "前往砲位");
            bool canSend = Gunnery.ActivePost(post);
            Leases.SetState(post, LeaseState.Parked, "整備測試");
            bool paused = Gunnery.ActivePost(post);
            Leases.SetState(post, LeaseState.Relieving, "整備測試");
            bool incoming = Gunnery.ActivePost(post);
            Leases.SetState(post, LeaseState.Working, "整備測試");
            post.Live = false;
            Check("整備：砲手趕路時即可同步送彈，暫停、尚未交接與撤回的砲位不派人",
                canSend && !paused && !incoming && !Gunnery.ActivePost(post) && !Gunnery.ActivePost(null));

            var count = new Gunnery.StationCount();
            count.Add(working: false, seated: true, onPost: true);
            count.Add(working: true, seated: false, onPost: true);
            count.Add(working: true, seated: true, onPost: false);
            Check("整備：電彈未齊、仍在路上、別人佔位與尚未定下目標均非就緒",
                !count.AtStrength(1) && !count.AtStrength(0) && !count.AtStrength(null));
            count.Add(working: true, seated: true, onPost: true);
            Check("整備：以真正可射擊且有人值守的任務砲位判定就緒", count.AtStrength(1) && !count.AtStrength(2));

            var outage = new Gunnery.StationCount();
            bool power = outage.Observe(true, false, true, true, true);
            bool unknown = outage.Observe(true, null, true, true, true);
            bool empty = outage.Observe(true, true, false, true, true);
            Check("整備：重新觀測斷電、供電不明和斷彈，原砲手仍在也撤銷就緒",
                !power && !unknown && !empty && outage.Unpowered == 1 && outage.PowerUnknown == 1 &&
                outage.Unloaded == 1 && !outage.AtStrength(1));
            var relief = new Gunnery.StationCount();
            Check("整備：恢復供電且裝填後仍需有效砲手交接",
                relief.Observe(true, true, true, true, false) && !relief.AtStrength(1) &&
                relief.Observe(true, true, true, true, true) && relief.AtStrength(1));

            var guard = new BoardLease { Key = new WorkKey(WorkKind.Boarding, 19, 1), Live = true };
            Leases.SetState(guard, LeaseState.Working, "到場");
            bool onScene = Extract.GuardOnDuty(guard);
            Leases.SetState(guard, LeaseState.Parked, "暫離");
            bool left = Extract.GuardOnDuty(guard);
            Leases.SetState(guard, LeaseState.Relieving, "交接");
            Check("後送：護衛暫停或交接時不算有效掩護", onScene && !left && !Extract.GuardOnDuty(guard) && !Extract.GuardOnDuty(post));
            Check("出擊：保留不明供彈武器的候選資格，確定有彈才計入掩護",
                !Armory.FieldFeed(false, true, false, false) && Armory.FieldFeed(false, true, false, true) &&
                !Armory.FieldFeed(true, false, false, true) && Armory.FieldFeed(true, false, true, false) &&
                Armory.FieldFeed(true, true, false, false));
            Check("出擊：陪同中斷仍待點名，返船或離隊才移除",
                Departure.OnDepartureRoll(true, false, false) && Departure.OnDepartureRoll(true, true, false) &&
                !Departure.OnDepartureRoll(false, true, true) && !Departure.OnDepartureRoll(false, false, false) &&
                Departure.OnDepartureRoll(false, false, true) && !Departure.StillMissing(true, true));

            Check("返船：只在提醒窗內詢問，已回頭、已同意或到安全線不再詢問",
                Supplies.OfferReturn(45f, 90f, false, false) && !Supplies.OfferReturn(91f, 90f, false, false) &&
                !Supplies.OfferReturn(0f, 90f, false, false) && !Supplies.OfferReturn(40f, 90f, true, false) &&
                !Supplies.OfferReturn(40f, 90f, false, true) && !Supplies.OfferReturn(float.NaN, 90f, false, false));
            Check("返船：零預備量時氧氣剛夠游回也立刻自主撤離，略過不會攔下安全線",
                Supplies.WarningSlack(120f, true) <= 0f && Supplies.WarningSlack(120f, false) == 120f &&
                Supplies.MustTurn(0f, 30f, 30f, false) && Supplies.MustTurn(-16f, 90f, 20f, false) &&
                Supplies.MustTurn(-1f, 90f, 20f, true) && !Supplies.MustTurn(-1f, 90f, 20f, false));

            Check("出擊：已有登艦、增援或救援派工的陪同只更新原工作，其他差事不混入",
                Escort.EscortKey(new WorkKey(WorkKind.Boarding, 19, 1)) && Escort.EscortKey(new WorkKey(WorkKind.Extract, 19)) &&
                Escort.EscortKey(new WorkKey(WorkKind.Job, 19 + (8 << 16), (int)ErrandSource.Sortie)) &&
                !Escort.EscortKey(new WorkKey(WorkKind.Job, 19, (int)ErrandSource.TurretAmmo)) &&
                !Escort.EscortKey(new WorkKey(WorkKind.Errand, 19, (int)ErrandSource.Sortie)));
            Boarding.AssaultPlan Plan(int target, int joined, bool blocked, bool firing) =>
                new Boarding.AssaultPlan(2, joined, 3, target, blocked, firing, "", "", "", "建議護衛");
            Check("出擊：建議人選不抵實際護衛，無目標、尚在交火或風險未解均不算成隊",
                !Plan(11, 1, false, false).Assembled && !Plan(0, 2, false, false).Assembled &&
                !Plan(11, 2, true, false).Assembled && !Plan(11, 2, false, true).Assembled && Plan(11, 2, false, false).Assembled);
        }

        /// <summary>Vary only the candidate list and seats. Leave the real crew, radios and orders untouched.</summary>
        private static void AmmoOfficerChecks()
        {
            var people = Character.CharacterList.Where(c => c != null && !c.Removed && c.IsHuman).ToArray();
            var others = people.Where(c => !c.IsBot || !Sides.IsCrew(c) || !CombatRoles.IsSecurityJob(c)).ToArray();
            Check("換彈：名冊空白時不從全船另找決策者",
                PreciousRounds.OfficerFor(null, null, System.Array.Empty<Character>()) == null);
            if (others.Length > 0)
            {
                Check($"換彈：真人、外人與其他職務即使操砲也不代安全官下令（在場 {others.Length} 人）",
                    PreciousRounds.OfficerFor(null, null, others) == null &&
                    others.All(c => PreciousRounds.OfficerFor(c, null, new[] { c }) == null));
            }

            var officers = people.Where(c => CombatRoles.OfficerOnWatch(c) && Speech.CanSpeak(c)).OrderBy(c => c.ID).ToArray();
            if (officers.Length == 0)
            {
                Check("換彈：在場無可傳令的安全官時不選人", PreciousRounds.OfficerFor(null, null, people) == null);
                Log("換彈：缺少值班安全官，略過操砲優先與送彈通訊檢查");
                return;
            }
            var first = officers[0];
            var last = officers[officers.Length - 1];
            // The game's array extension wins over LINQ's Reverse under LuaCs and is inaccessible to mods.
            var reversed = (Character[])people.Clone();
            System.Array.Reverse(reversed);
            Check($"換彈：由名冊內安全官決定，名冊倒序不改人選（值班 {officers.Length} 人）",
                PreciousRounds.OfficerFor(null, null, people) == first &&
                PreciousRounds.OfficerFor(null, null, reversed) == first &&
                PreciousRounds.OfficerFor(first, null, others) == null);
            if (Roster.Fresh && Roster.Bots.Contains(first))
            {
                Check("換彈：派工板名冊能找到正在值班的安全官", PreciousRounds.OfficerFor(first, null, Roster.Bots) == first);
            }
            Check("換彈：操砲的安全官優先，也可自己執行",
                PreciousRounds.OfficerFor(last, null, people) == last && PreciousRounds.OfficerFor(last, last, people) == last);

            var runners = others.Where(c => Config.IsManagedBot(c) && WorldState.IsAvailable(c)).ToArray();
            var unavailable = others.Where(c => !c.IsBot || Facts.Reserved(c)).ToArray();
            if (unavailable.Length > 0)
            {
                Check("換彈：玩家與外部接管的同伴不能代傳或被派作送彈員",
                    unavailable.All(c => !Speech.HandoffHears(c, first) && !Speech.HandoffHears(first, c) &&
                        PreciousRounds.OfficerFor(first, c, new[] { first }) == null));
            }
            var distant = runners.Where(c => c.CurrentHull != first.CurrentHull ||
                Vector2.Distance(c.WorldPosition, first.WorldPosition) > 300f).ToArray();
            if (distant.Length > 0)
            {
                Check("換彈：對講機不會令隔艙或同艙遠處的同伴聽見當面傳話",
                    distant.All(c => !Speech.HandoffHears(first, c, ChatMessageType.Default)));
            }
            var noHeadset = runners.Where(c => !ChatMessage.CanUseRadio(c, out _) &&
                !c.Inventory.AllItems.Any(i => c.HasEquippedItem(i) && i.GetComponent<Barotrauma.Items.Components.WifiComponent>() != null)).ToArray();
            if (noHeadset.Length > 0)
            {
                Check("換彈：沒戴耳機不能接收指定無線電的命令",
                    noHeadset.All(c => !Speech.HandoffHears(first, c, ChatMessageType.Radio)));
            }
            var reachable = runners.Where(c => Speech.HandoffHears(first, c)).ToArray();
            var isolated = runners.Except(reachable).ToArray();
            if (reachable.Length > 0)
            {
                Check($"換彈：安全官能向送彈員傳令（{reachable.Length} 人）",
                    reachable.All(c => PreciousRounds.OfficerFor(null, c, new[] { c, first }) == first));
            }
            if (isolated.Length > 0)
            {
                Check($"換彈：送彈員聽不見時，操砲的安全官也不能隔空下令（{isolated.Length} 人）",
                    isolated.All(c => PreciousRounds.OfficerFor(first, c, new[] { first, c }) == null));
            }
        }
    }
}
