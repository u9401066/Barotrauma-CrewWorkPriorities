// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.RosterSmoke.cs
// contract 2.21.0 (base commit; called from DevTest.Checks.cs and DevTest.LiveCheck). Owner after fan-out: WP3 roster.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The smoke check of 2.21's roster and PlayerWatch on this round's crew: rows, players never assigned, the claims as
    /// leases, PlayerWatch against the old player checks. Read-only (the roster's rows are rebuilt when stale, nothing in
    /// the round changes); every failure names the character, the device, the site or the task.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The IsPlayer vs !IsBot difference is listed once per round.</summary>
        private static bool rosterBotPlayerListed;

        /// <summary>Runs the roster checks; each failure names the character and the claim.</summary>
        private static void RosterSmoke()
        {
            if (!Config.IsAuthority || Submarine.MainSub == null) { return; }
            if (!Roster.Fresh) { Roster.Refresh(); }
            RosterRowsSmoke();
            PlayerWatchSmoke();
            ClaimLeasesSmoke();
            TetherLifeSmoke();
            WhyNotSmoke();
        }

        /// <summary>Rows: one per member, only managed bots and human players, every hired bot of the crew and every player on the team present, no player assignable.</summary>
        private static void RosterRowsSmoke()
        {
            var ids = new HashSet<int>();
            var dup = new List<string>();
            var stray = new List<string>();
            var assignable = new List<string>();
            foreach (var row in Roster.Rows)
            {
                var c = Entity.FindEntityByID((ushort)row.Id) as Character;
                string name = c?.Name ?? $"#{row.Id}";
                if (!ids.Add(row.Id)) { dup.Add(name); }
                // A row is a managed bot or a human player (not an outpost NPC, a pet, a monster), flagged as such.
                // (The rows may be up to 1.5 s old: someone who died since still has one.)
                bool ok = c != null && !c.Removed && ((row.IsPlayer ? PlayerWatch.IsHuman(c) : Config.IsManagedBot(c)) || c.IsDead);
                if (!ok) { stray.Add($"{name}（{(row.IsPlayer ? "玩家列" : "bot 列")}）"); }
                if ((row.IsPlayer || (c != null && PlayerWatch.IsHuman(c))) && row.Assignable) { assignable.Add(name); }
            }
            Check($"名冊：每人一列（{Roster.Rows.Count} 列：bot {Roster.Bots.Count}、玩家 {Roster.Players.Count}）", dup.Count == 0, string.Join("、", dup));
            Check("名冊：列裡只有受管理的 bot 和玩家", stray.Count == 0, string.Join("、", stray.Take(6)));
            Check("名冊：玩家從不可被指派", assignable.Count == 0, string.Join("、", assignable));
            // Every hired bot the crew manager knows (alive, managed) and every player on our team has a row.
            var missing = new List<string>();
            var crew = GameMain.GameSession?.CrewManager;
            if (crew != null)
            {
                foreach (var info in crew.GetCharacterInfos())
                {
                    var c = info?.Character;
                    if (c != null && !c.Removed && !c.IsDead && Config.IsManagedBot(c) && !ids.Contains(c.ID)) { missing.Add($"{c.Name}（船員）"); }
                }
            }
            foreach (var c in Character.CharacterList)
            {
                if (PlayerWatch.IsHuman(c) && c.OnOurTeam() && !ids.Contains(c.ID)) { missing.Add($"{c.Name}（玩家）"); }
            }
            Check("名冊：船員和玩家都在名冊上", missing.Count == 0, string.Join("、", missing.Take(6)));
        }

        /// <summary>
        /// PlayerWatch against the old checks still in the code: the helm (HelmWatch.PlayerAtHelm), each turret's periscope
        /// (Gunnery's survey: a non-bot with the controller selected), each reactor (ReactorFuel's PlayerAt: a player with it
        /// selected). A player the old check sees and PlayerWatch doesn't fails; what PlayerWatch sees more (a linked or
        /// secondary item, a wired periscope) is listed; the IsPlayer vs !IsBot difference is listed once.
        /// </summary>
        private static void PlayerWatchSmoke()
        {
            var missed = new List<string>();
            var extra = new List<string>();
            var humans = Character.CharacterList.Where(c => PlayerWatch.IsHuman(c) && c.OnOurTeam()).ToList();
            bool helmOld = HelmWatch.PlayerAtHelm();
            // A player repairing the nav terminal has it selected too (HelmWatch counts it): PlayerWatch calls that Repairing.
            var atHelm = humans.Where(c => PlayerWatch.DoingNow(c) is var d && (d == PlayerDoing.Helm ||
                (d == PlayerDoing.Repairing && c.SelectedItem?.GetComponent<Barotrauma.Items.Components.Steering>() != null))).ToList();
            if (helmOld && atHelm.Count == 0) { missed.Add("駕駛台（HelmWatch 看到玩家，PlayerWatch 沒有）"); }
            if (!helmOld && atHelm.Count > 0) { extra.Add($"駕駛台：{string.Join("、", atHelm.Select(c => c.Name))}"); }
            foreach (var gun in Gunnery.Guns)
            {
                if (gun?.Item == null || gun.Item.Removed || gun.Controller?.Item == null) { continue; }
                var periscope = gun.Controller.Item;
                var old = Character.CharacterList.FirstOrDefault(c => !c.Removed && !c.IsDead && c.OnOurTeam() && !c.IsBot && c.IsAnySelectedItem(periscope));
                var now = PlayerWatch.AtItemNow(gun.Item) ?? PlayerWatch.AtItemNow(periscope);
                if (old != null && PlayerWatch.IsHuman(old) && now != old) { missed.Add($"{gun.Name}（{old.Name}）"); }
                if (now != null && old == null) { extra.Add($"{gun.Name}：{now.Name}"); }
            }
            foreach (var reactor in ShipFacts.Reactors)
            {
                var item = reactor?.Item;
                if (item == null || item.Removed) { continue; }
                var old = Character.CharacterList.FirstOrDefault(c => c.IsPlayer && !c.IsDead && c.SelectedItem == item);
                var now = PlayerWatch.AtItemNow(item);
                if (old != null && PlayerWatch.IsHuman(old) && now != old) { missed.Add($"{item.Name}（{old.Name}）"); }
                if (now != null && old == null) { extra.Add($"{item.Name}：{now.Name}"); }
            }
            Check($"名冊：PlayerWatch 看得到舊檢查看到的玩家（玩家 {humans.Count} 人、砲塔 {Gunnery.Guns.Count} 座、反應爐 {ShipFacts.Reactors.Count} 座）",
                missed.Count == 0, string.Join("；", missed));
            if (extra.Count > 0 && !liveRun) { Log($"名冊：PlayerWatch 比舊檢查多看到（連動或副選的裝置、接線的潛望鏡）：{string.Join("；", extra)}", Color.Orange); }
            if (rosterBotPlayerListed) { return; }
            rosterBotPlayerListed = true;
            var differ = Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman && c.OnOurTeam() && !c.IsBot && !c.IsPlayer).Select(c => c.Name).ToList();
            if (differ.Count > 0 && !liveRun) { Log($"名冊：!IsBot 但不是玩家（舊檢查會當成玩家，PlayerWatch 不會）：{string.Join("、", differ)}", Color.Orange); }
        }

        /// <summary>
        /// With the claims on: every fire-team member, duty holder and door-job bot holds its lease (unless its request was
        /// refused and 2.20.7 kept it, or its lease ended a moment ago), and every such lease's holder still has the claim.
        /// </summary>
        private static void ClaimLeasesSmoke()
        {
            double now = GameClock.Now;
            // A member or a door job is added and its lease asked for in the same refresh, so neither has a grace (an age of 0
            // would excuse every bot and the check could never fail); a fire team held on after the last flame asks only for the
            // offers it had (a team kept from before the claims were switched on has none: excused while nothing burns).
            ClaimSmoke(WorkKind.FireTeam, "滅火隊", FireFighting.TeamClaims, FireFighting.IsAssigned,
                c => FireFighting.Burning ? double.PositiveInfinity : 0.0, now);
            // 2.22.9 (K4, D-9.1): the damage duties have no claim book any more (P2 deleted): only the board's offers hold leases.
            // The legacy owner's jobs are deliberately empty when the board grants each door directly.
            DoorGrantIdentityCheck();
            if (DoorIntents.BoardDecides) { BoardDoorClaimsSmoke(); }
            else { ClaimSmoke(WorkKind.DoorJob, "關門", DoorControl.DoorClaims, DoorControl.HasJob, c => double.PositiveInfinity, now); }
        }

        /// <summary>A new grant for the same door cannot stand in for a previous one, even for the same bot.</summary>
        internal static bool DoorClaimMatches(BoardLease live, BoardLease grant, WorkKey target) =>
            live != null && ReferenceEquals(live, grant) && target.Kind == WorkKind.DoorJob && live.Key.Equals(target);

        /// <summary>Door 456 was reassigned after being released. The first grant cannot satisfy the second lease.</summary>
        private static void DoorGrantIdentityCheck()
        {
            var door = new WorkKey(WorkKind.DoorJob, 456);
            var first = new BoardLease { Key = door };
            var second = new BoardLease { Key = door };
            Check("同一扇門重派後只認當次授權", DoorClaimMatches(second, second, door) &&
                !DoorClaimMatches(second, first, door) && !DoorClaimMatches(second, second, new WorkKey(WorkKind.DoorJob, 457)) &&
                !DoorClaimMatches(null, second, door) && !DoorClaimMatches(second, null, door));
        }

        /// <summary>Every grant matches its actual door in the live index and every live lease has a grant. Check parked jobs too.</summary>
        private static void BoardDoorClaimsSmoke()
        {
            var grants = DoorIntents.DoorGrants().ToDictionary(g => g.Lease, g => g.Door);
            var missing = new List<string>();
            foreach (var pair in grants)
            {
                if (!DoorClaimMatches(Leases.Holder(pair.Value), pair.Key, pair.Value))
                {
                    missing.Add($"{pair.Key.Bot?.Name ?? "?"}（{ClaimBook.LabelOf(pair.Key)}）");
                }
            }
            var orphan = new List<string>();
            foreach (var lease in Leases.All().Where(l => l.Kind == WorkKind.DoorJob))
            {
                if (lease.Bot == null || !grants.TryGetValue(lease, out var door) || !lease.Key.Equals(door))
                {
                    orphan.Add($"{lease.Bot?.Name ?? "?"}（{ClaimBook.LabelOf(lease)}）");
                }
            }
            Check($"名冊：每個門工作都有對應的租約（{grants.Count} 件）", missing.Count == 0, string.Join("、", missing));
            Check("名冊：每個門租約都有對應的開關門工作", orphan.Count == 0, string.Join("、", orphan));
        }

        /// <summary>One owner's claims against its leases (both ways).</summary>
        // R36 kept fireboard 2.22.10 (and doorboard: the two Tier B claim books)
        private static void ClaimSmoke(WorkKind kind, string what, ClaimBook book, Func<Character, bool> claimed, Func<Character, double> age, double now)
        {
            if (!WorkBoard.IsOn(kind))
            {
                var stale = Leases.All().Where(l => l.Kind == kind).Select(l => l.Bot?.Name ?? "?").ToList();
                Check($"名冊：{what}沒開租約時沒有{what}租約", stale.Count == 0, string.Join("、", stale));
                return;
            }
            var noLease = new List<string>();
            int members = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !claimed(c)) { continue; }
                members++;
                if (Leases.Holds(c, kind) || book.RefusedWhy(c) != null || book.EndedWithin(c, 2.0) || age(c) < 1.5) { continue; }
                noLease.Add(c.Name);
            }
            var orphan = new List<string>();
            foreach (var lease in Leases.All().Where(l => l.Kind == kind))
            {
                if (lease.Bot != null && !claimed(lease.Bot)) { orphan.Add($"{lease.Bot.Name}（{ClaimBook.LabelOf(lease)}）"); }
            }
            Check($"名冊：每個{what}的 bot 都有租約（{members} 人）", noLease.Count == 0, string.Join("、", noLease));
            Check($"名冊：每個{what}租約的持有者都還在{what}", orphan.Count == 0, string.Join("、", orphan));
        }

        /// <summary>
        /// On the live Life offers: a tethered bot (the ship's watch) is never kept from one by its tether alone while no
        /// untethered bot can take it (the life floor), counted here independently over the crew.
        /// </summary>
        private static void TetherLifeSmoke()
        {
            var tethered = Character.CharacterList.Where(c => Config.IsManagedBot(c) && Leases.TetherOf(c) != null).ToList();
            var bad = new List<string>();
            int asked = 0;
            foreach (var entry in WorkFeed.Live())
            {
                var offer = entry.Offer;
                if (offer.Class != WorkClass.Life || tethered.Count == 0) { continue; }
                var need = Executor.Spec(offer.Key.Kind).NeedOf?.Invoke(offer) ?? FreeNeed.For(offer);
                bool someoneElse = Character.CharacterList.Any(c => Config.IsManagedBot(c) && Leases.TetherOf(c) == null && Roster.WhyNot(c, need) == null);
                foreach (var bot in tethered)
                {
                    asked++;
                    if (!someoneElse && Roster.TetherWhyNot(bot, need) is string why) { bad.Add($"{bot.Name}：{offer.Label}（{why}）"); }
                }
            }
            Check($"名冊：沒有別人能救時，栓繩不擋住救命的工作（被栓住 {tethered.Count} 人、問了 {asked} 次）", bad.Count == 0, string.Join("；", bad.Take(6)));
        }

        /// <summary>WhyNot never throws, for every character now and every live offer's need and every swept site's need.</summary>
        private static void WhyNotSmoke()
        {
            var needs = new List<(string What, FreeNeed Need)>();
            foreach (var entry in WorkFeed.Live())
            {
                var offer = entry.Offer;
                needs.Add((offer.Label, Executor.Spec(offer.Key.Kind).NeedOf?.Invoke(offer) ?? FreeNeed.For(offer)));
            }
            foreach (var pair in Roster.Sites) { needs.Add((pair.Key, pair.Value)); }
            var thrown = new List<string>();
            int calls = 0;
            foreach (var c in Character.CharacterList.ToList())
            {
                foreach (var (what, need) in needs)
                {
                    calls++;
                    try { Roster.WhyNot(c, need); }
                    catch (Exception e)
                    {
                        if (thrown.Count < 6) { thrown.Add($"{c?.Name}×{what}：{e.GetType().Name}"); }
                    }
                }
            }
            Check($"名冊：WhyNot 對每個角色和每個需求都不出錯（{calls} 次）", thrown.Count == 0, string.Join("；", thrown));
        }
    }
}
