using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's smoke part for 2.20.7's escorts and getting home. The station policy first, then the loaded content, the
    /// level, sub and crew of the round it runs in. Every site's rooms against the home and away rules, every closed sea
    /// door of every site against the door finder and its outside button, the crew's inventories against the kit and the
    /// unload list, the scooter changes of the last minutes, the suit picks, the come-aboard and who steers whom into a
    /// site right now. A failure names the room, door, item or bot.
    /// </summary>
    internal static partial class DevTest
    {
        private static void EscortSmoke()
        {
            MissionEscortChecks();
            EscortCareChecks();
            BattleGoalChecks();
            DamageGoalChecks();
            LogisticsCareChecks();
            CooperationChecks();
            ProductionChecks();
            SiteRoomSmoke();
            SiteDoorSmoke();
            CrewCarrySmoke();
            ScooterSmoke();
            SuitPickSmoke();
            ComingHomeSmoke();
        }

        /// <summary>Combat outpost with ordinary visits off, then the threshold and a real return.</summary>
        private static void MissionEscortChecks()
        {
            Check("陪同：出發後經過對接濕艙不為備品掉頭，斷開、補氧或尚未完成初裝時仍檢查",
                AIObjectiveEscort.CrossingDock(true, true, true, false) && !AIObjectiveEscort.CrossingDock(true, true, false, false) &&
                !AIObjectiveEscort.CrossingDock(true, true, true, true) && !AIObjectiveEscort.CrossingDock(false, true, true, false) &&
                !AIObjectiveEscort.CrossingDock(true, false, true, false));
            Check("陪同：進站、靠近、看見領隊都滿足才回報會合",
                AIObjectiveEscort.JoinedAtStation(true, true, 740f * 740f) && !AIObjectiveEscort.JoinedAtStation(false, true, 0) &&
                !AIObjectiveEscort.JoinedAtStation(true, false, 0) && !AIObjectiveEscort.JoinedAtStation(true, true, 800f * 800f));
            bool visit = Escort.Away(true, false, false, true, false);
            bool ordered = Escort.OrderedStation(false, false, false, true);
            Check("陪同：關閉平常友站訪問，親自指派的隊員仍跟進任務站",
                !visit && ordered && Escort.Away(true, false, false, true, true));
            Check("陪同：平常友站、其他站點、自動派員、自家站和主艦不套用例外",
                !Escort.OrderedStation(false, false, false, false) && !Escort.OrderedStation(true, false, false, true) &&
                !Escort.OrderedStation(false, false, true, true) && !Escort.OrderedStation(false, true, false, true));
            Check("陪同：在任務站超過十三秒仍隨行，經過艙口或短暫踏回船內不算歸隊",
                !AIObjectiveEscort.BackAboard(visit || ordered, false, true, 13.0) &&
                !AIObjectiveEscort.BackAboard(false, true, true, 13.0) &&
                !AIObjectiveEscort.BackAboard(false, false, true, 7.9) && AIObjectiveEscort.BackAboard(false, false, true, 8.0));
            Check("陪同：乾路不為推進器和備用瓶耽擱，保留呼吸用氧氣、武器、彈藥與角色物品",
                !AIObjectiveEscort.ForStationWalk("scooter") && !AIObjectiveEscort.ForStationWalk("sparetank") &&
                AIObjectiveEscort.ForStationWalk("suittank") && AIObjectiveEscort.ForStationWalk("gun") &&
                AIObjectiveEscort.ForStationWalk("ammo1") && AIObjectiveEscort.ForStationWalk("carry1"));
        }

        private static string Named(IEnumerable<string> names, int max = 8)
        {
            var list = names.Distinct().ToList();
            return list.Count == 0 ? "" : string.Join("、", list.Take(max)) + (list.Count > max ? $"…（共 {list.Count}）" : "");
        }

        /// <summary>Every room of every sub loaded: a site to come home from exactly where the escort counts as away, never at home.</summary>
        private static void SiteRoomSmoke()
        {
            var wrong = new List<string>();
            var sites = new HashSet<Submarine>();
            var ownWrong = new List<string>();
            var own = new HashSet<Submarine>();
            var mainSub = Submarine.MainSub;
            foreach (var hull in Hull.HullList)
            {
                var sub = hull.Submarine;
                if (hull.Removed || sub == null) { continue; }
                bool site = Stranded.InSite(sub);
                if (site) { sites.Add(sub); }
                bool away = Escort.AwayIn(sub, outposts: false);
                // Our own team's subs (shuttles, drones; docked or out on a trip) by their team alone: never a site to send
                // anyone home from. Their riders were sent home through the hatch mid-trip while both rules agreed. Out on
                // a trip it still counts as away for the escort (it goes along with its charge).
                bool ownTeam = mainSub != null && sub.TeamID == mainSub.TeamID && sub.Info?.IsOutpost != true;
                if (ownTeam)
                {
                    own.Add(sub);
                    if (site) { ownWrong.Add($"{Storage.HullName(hull)}@{sub.Info?.Name}{(sub.IsConnectedTo(mainSub) ? "" : "（沒對接）")}"); }
                }
                if (site && HomeScope.IsHome(sub)) { wrong.Add($"{Storage.HullName(hull)}@{sub.Info?.Name}：是家又算地點"); }
                else if (site != away && !ownTeam) { wrong.Add($"{Storage.HullName(hull)}@{sub.Info?.Name}：{(site ? "算地點、陪同卻不算出門" : "陪同算出門、回船卻不算地點")}"); }
            }
            Check($"回船：每個房間「在地點裡」和陪同的「出門」一致、家裡的房間都不算（{Hull.HullList.Count} 間，地點 {sites.Count} 個）", wrong.Count == 0, Named(wrong));
            int undocked = own.Count(s => s != mainSub && !s.IsConnectedTo(mainSub));
            Check($"回船：我方的船（主艦、穿梭艇、無人機，{own.Count} 艘，沒對接的 {undocked} 艘）的房間不算地點，不會被叫回船而游出去", ownWrong.Count == 0, Named(ownWrong));
            // A site nobody can get out of: no door or opening to the sea in any of its rooms (the leave-first has no exit).
            var closed = sites.Where(s => s.Info?.IsRuin != true && !Hull.HullList.Any(h => h.Submarine == s && AIObjectiveLeaveSub.SeaGap(h, holes: true) != null))
                .Select(s => s.Info?.Name ?? "?").ToList();
            Check("回船：每個沉船、信標站等地點至少有一間通海的房間（離開的出口）", closed.Count == 0, Named(closed));
        }

        /// <summary>
        /// Every closed door to the sea of every site (and of our own shuttle or drone out on a trip, <see
        /// cref="Stranded.Abroad"/>): seen from 1.5 m outside towards its room, the door finder used from the water finds
        /// that very door (the ray runs in the site's own frame); and what opens it from outside.
        /// </summary>
        private static void SiteDoorSmoke()
        {
            var bot = Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && !c.IsDead);
            int closedDoors = 0, open = 0;
            var missed = new List<string>();
            var noButton = new List<string>();
            foreach (var door in Door.DoorList)
            {
                var sub = door?.Item?.Submarine;
                if (sub == null || door.Item.Removed || door.IsBroken || !Stranded.Abroad(sub) || door.LinkedGap is not Gap gap || gap.IsRoomToRoom) { continue; }
                if (door.IsOpen) { open++; continue; }
                var room = gap.linkedTo.OfType<Hull>().FirstOrDefault();
                if (room == null) { continue; }
                closedDoors++;
                string name = $"{door.Item.Name}#{door.Item.ID}@{sub.Info?.Name}";
                Vector2 inward = room.WorldPosition - door.Item.WorldPosition;
                if (inward.LengthSquared() < 1f) { continue; }
                inward = Vector2.Normalize(inward);
                var found = Travel.DoorOnLine(door.Item.WorldPosition - inward * 150f, door.Item.WorldPosition + inward * 100f, sub, stuckOnly: false);
                if (found != door) { missed.Add($"{name}（找到 {found?.Item.Name ?? "沒有"}）"); }
                if (bot != null && !door.IsStuck && !door.IsJammed && Travel.OutsideButton(door, bot) == null) { noButton.Add(name); }
            }
            if (closedDoors == 0)
            {
                Log($"陪同（從外面開門）：這個關卡沒有關著的地點對外門可查（開著 {open} 扇）");
                return;
            }
            Check($"陪同：從外面朝每扇關著的地點對外門看，找門的光線找得到那扇門（{closedDoors} 扇）", missed.Count == 0, Named(missed));
            if (bot == null) { Log("陪同（從外面開門）：沒有我方 bot，略過開關檢查"); }
            else if (noButton.Count > 0) { Log($"陪同（從外面開門）：{noButton.Count}/{closedDoors} 扇外面沒有開關，bot 從外面打不開（要玩家從裡面開）：{Named(noButton)}", Color.Orange); }
            else { Log($"陪同（從外面開門）：{closedDoors} 扇都有外面能按的開關或門本身"); }
        }

        /// <summary>
        /// Every managed bot's inventory: nothing is both kit to keep and loot to put away (Tidy and the unload would take
        /// turns with it); every escort out there has a spare tank when the sub has full ones; the stray things an escort
        /// waits to put away have a cabinet (else the kit would wait for nothing).
        /// </summary>
        private static void CrewCarrySmoke()
        {
            var both = new List<string>();
            var noCabinet = new List<string>();
            var noSpare = new List<string>();
            double now = GameClock.Now;
            int fullTanks = Item.ItemList.Count(i => !i.Removed && i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= 80f && WorldState.IsCrewSub(i.Submarine) && i.GetRootInventoryOwner() is not Character);
            foreach (var c in Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsDead && c.Inventory != null))
            {
                foreach (var item in c.Inventory.FindAllItems(recursive: true))
                {
                    if (Escort.IsKit(item, c) && Escort.IsHaul(item, c)) { both.Add($"{c.Name} 的 {item.Name}"); }
                }
                if (Escort.Of(c) is not AIObjectiveEscort escort) { continue; }
                foreach (var item in escort.WaitingForRoom(now))
                {
                    if (Storage.ContainerFor(c, item) == null) { noCabinet.Add($"{c.Name} 的 {item.Name}"); }
                }
                // Its own tank under half and no spare (one already swapped in leaves a full tank in the suit: that's fine).
                if (escort.InField && !escort.Auto && c.CurrentHull == null && fullTanks > 0 && Escort.SpareTank(c, 50f) == null &&
                    DivingGear.WornDivingGear(c, out float level) != null && level < 50f) { noSpare.Add($"{c.Name}（{level:0}%）"); }
            }
            Check("陪同：沒有東西同時是「要帶的裝備」又是「要收回去的」", both.Count == 0, Named(both));
            StashSmoke();
            if (noCabinet.Count > 0) { Log($"陪同：等著收回櫃子的雜物裡，分區收納找不到櫃子的（原版也找不到時會冷卻、不再擋住裝備）：{Named(noCabinet)}", Color.Orange); }
            if (noSpare.Count > 0) { Log($"陪同：在外面、氧氣不到一半又沒有備用瓶（船上還有 {fullTanks} 瓶 80% 以上；出艙前沒拿到？）：{Named(noSpare)}", Color.Orange); }
        }

        /// <summary>
        /// Every container at home where an escort could leave a stray thing to make way for air: never a machine's input
        /// (2.20.7 put a knife into the deconstructor's, destroyed on the next press and blocking salvage for good), a
        /// detonator or anything else one holds, mounts or operates.
        /// </summary>
        private static void StashSmoke()
        {
            var bad = new List<string>();
            int ok = 0;
            foreach (var c in Item.ContainerItems.Where(c => !c.Removed && c.CurrentHull != null && HomeScope.IsHome(c.Submarine)))
            {
                if (!AIObjectiveEscort.MayStashIn(c)) { continue; }
                ok++;
                bool device = c.GetComponent<Deconstructor>() != null || c.GetComponent<Fabricator>() != null || c.GetComponent<Reactor>() != null ||
                    c.GetComponent<Turret>() != null || c.GetComponent<Engine>() != null || c.GetComponent<Steering>() != null ||
                    c.GetComponent<Controller>() != null || c.GetComponent<Holdable>() != null || c.HasTag("detonator".ToIdentifier());
                if (device) { bad.Add($"{c.Name}#{c.ID}@{Storage.HullName(c.CurrentHull)}"); }
            }
            Check($"陪同：為氧氣騰位時能放雜物的容器（{ok} 個）沒有一個是機器的輸入格、引爆器或拿著/掛著的東西", bad.Count == 0, Named(bad));
        }

        /// <summary>
        /// The scooter changes recorded in play (whoever made them): none out and back in, or in and out, within the hold
        /// time unless a fight, a hull or a home hatch forced it. And every scooter defined has a battery slot (else no bot
        /// can ever drive it).
        /// </summary>
        private static void ScooterSmoke()
        {
            var changes = Scooters.RecentChanges(600.0);
            var flips = new List<string>();
            foreach (var group in changes.GroupBy(c => c.Bot))
            {
                var list = group.OrderBy(c => c.Time).ToList();
                for (int i = 1; i < list.Count; i++)
                {
                    var a = list[i - 1];
                    var b = list[i];
                    if (a.Veto == null && b.Veto == null && b.Time - a.Time < Escort.Settings.ScooterHold - 0.05)
                    {
                        flips.Add($"{group.Key.Name} {b.Time - a.Time:0.0} 秒內{(a.Held ? "拿出又收起" : "收起又拿出")}（{GameClock.Now - b.Time:0} 秒前）");
                    }
                }
            }
            Check($"助推器：最近 10 分鐘沒有在 {Escort.Settings.ScooterHold:0.#} 秒內拿出又收起（記錄 {changes.Count} 次）", flips.Count == 0, Named(flips));
            var noSlot = ItemPrefab.Prefabs.Where(p => p.Tags.Contains(Tags.Scooter) && p.ConfigElement?.Element?.Elements().Any(e => e.Name.LocalName.Equals("ItemContainer", System.StringComparison.OrdinalIgnoreCase)) != true)
                .Select(p => $"{p.Name.Value}[{p.Identifier}]").ToList();
            if (noSlot.Count > 0) { Log($"助推器：這些助推器沒有電池格，bot 永遠不會用：{Named(noSlot)}", Color.Orange); }
        }

        /// <summary>
        /// The suit each bot holds on to: never the same suit for two bots (they would race for it), and every diving suit
        /// at home has a tank slot the cost can read (else it always counts as empty).
        /// </summary>
        private static void SuitPickSmoke()
        {
            var picks = SuitChoice.Picks();
            var shared = picks.GroupBy(p => p.Item).Where(g => g.Count() > 1).Select(g => $"{g.Key.Name}：{string.Join("、", g.Select(p => p.Bot.Name))}").ToList();
            Check($"潛水裝：兩個人不會同時鎖定同一件（{picks.Count} 個人有選定）", shared.Count == 0, Named(shared));
            var noTank = Item.ItemList.Where(i => !i.Removed && i.HasTag(Tags.HeavyDivingGear) && HomeScope.IsHome((i.RootContainer ?? i).Submarine) &&
                    i.GetComponents<ItemContainer>().All(c => c.Inventory == null || c.Inventory.Capacity == 0))
                .Select(i => $"{i.Name}@{Storage.HullName((i.RootContainer ?? i).CurrentHull)}").ToList();
            if (noTank.Count > 0) { Log($"潛水裝：這些潛水服沒有氧氣瓶格，挑選時永遠算成沒氧氣：{Named(noTank)}", Color.Orange); }
        }

        /// <summary>
        /// Right now: nobody idles in a site well past &lt;Sites siteidle&gt; without being sent home; nobody coming aboard is
        /// still at it in a proper room; nobody following into a site from the water is left with no one steering; nobody
        /// steps out of a line of fire that has a wall in it.
        /// </summary>
        private static void ComingHomeSmoke()
        {
            // Somewhere to come home to: a proper room in the main sub (not every room an airlock, as vanilla's flag has it on many subs).
            var mainRooms = Hull.HullList.Where(h => !h.Removed && h.Submarine != null && h.Submarine == Submarine.MainSub).ToList();
            int settled = mainRooms.Count(AIObjectiveComeAboard.Settled);
            Check($"回船：主艦有可以待的房間（乾的、有空氣、不是出入口）：{settled}/{mainRooms.Count} 間；原版標成氣閘的 {mainRooms.Count(h => h.IsAirlock)} 間", settled > 0 || mainRooms.Count == 0,
                Named(mainRooms.Take(8).Select(h => $"{Storage.HullName(h)}（水 {h.WaterPercentage:0}%、氧 {h.OxygenPercentage:0}%、出入口 {Escort.IsExit(h)}）")));
            var bots = Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsDead && !c.IsIncapacitated && c.AIController is HumanAIController).ToList();
            var idle = bots.Where(c => Travel.Settings.SiteIdle > 0f && Stranded.IdleFor(c) > Travel.Settings.SiteIdle * 2f + 2f)
                .Select(c => $"{c.Name}（{Stranded.IdleFor(c):0} 秒，在 {c.Submarine?.Info?.Name}）").ToList();
            Check($"回船：沒有人在地點裡閒著超過 {Travel.Settings.SiteIdle * 2f + 2f:0} 秒還沒被叫回船", idle.Count == 0, Named(idle));
            var stuckIn = bots.Where(c => c.CurrentHull != null && HomeScope.IsHome(c.Submarine) && AIObjectiveComeAboard.Settled(c.CurrentHull) &&
                    ((HumanAIController)c.AIController).ObjectiveManager.Objectives.Any(o => o is AIObjectiveComeAboard { IsCompleted: false, Abandon: false } a && a.Priority > 0f))
                .Select(c => $"{c.Name}@{Storage.HullName(c.CurrentHull)}").ToList();
            Check("回船：已經在船上正常房間裡的人，回船的工作都結束了", stuckIn.Count == 0, Named(stuckIn));
            var nobody = new List<string>();
            var aside = new List<string>();
            int following = 0;
            foreach (var c in bots)
            {
                if (Escort.Of(c) is not AIObjectiveEscort escort || escort.Charge is not Character lead) { continue; }
                if (escort.SteppingAside && !escort.Exposed(lead)) { aside.Add($"{c.Name}（{lead.Name}）"); }
                var hull = lead.CurrentHull ?? lead.AnimController?.CurrentHull;
                if (c.CurrentHull != null || hull == null || !Stranded.InSite(hull.Submarine) || !escort.FollowingNow || !Travel.Settings.HoldSteer ||
                    ((HumanAIController)c.AIController).ObjectiveManager.CurrentObjective != escort || Vector2.Distance(c.WorldPosition, lead.WorldPosition) < 300f) { continue; }
                following++;
                if (!Travel.Steering(c) && !Travel.VanillaHasWay(c)) { nobody.Add($"{c.Name} → {lead.Name}@{hull.Submarine.Info?.Name}"); }
            }
            Check("陪同：讓開射線的人和對象之間真的沒有牆", aside.Count == 0, Named(aside));
            if (following == 0) { Log("陪同（跟進地點）：現在沒有人從外面跟進地點，略過「沒人帶路」的檢查"); }
            else { Check($"陪同：從外面跟進地點的 {following} 人，每個都有人在帶（CWP 或原版有路）", nobody.Count == 0, Named(nobody)); }
        }
    }
}
