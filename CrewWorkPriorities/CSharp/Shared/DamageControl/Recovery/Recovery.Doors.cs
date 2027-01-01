// 2.22.5 K2 (SPEC-2.22.5 §3.3 R3): the door restore. A logged door (DoorControl.ShutLog: only a door the crew shut) that is a
// pending Doors item of a Running or Overdue checklist (§3.3 condition 7: the ship is quiet) and passes DoorControl.RestoreBlock
// (conditions 1-6) is one board job: key WorkKey(Job, door item, ErrandSource.DoorRestore 33), Rest stake RecoveryPoints over
// 20 s of work, the Upkeep class's risk cap. Carried out by AIObjectiveDoor in its open mode (label cwpdoor), which lets
// DoorControl go of the door before its first press; a failure is the board's FailMemory per (bot, door) (Actuator.Ended),
// a stop for a passing reason (Abort) is Revoked and leaves none. The bot says recovery.door once per door (chatter: calm only).
// A door a player worked since the shut is never opened: its item is Waived "玩家動過" and counted (the round line's "p").
// 2.22.8 (K2): with <BoardFixes doorboard> the job is a door intent (Open, Rest) to the DoorJob arbiter instead.
// Ref R53: Door.cs (IsOpen :175; lastUser :67, :391, :868) @ v1.15.40.0. Ref R27: Door.lastUser (DoorControl's reopen rule).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The door-restore jobs and the Doors item's probe.</summary>
    internal static partial class Recovery
    {
        /// <summary>The report group of the jobs.</summary>
        private const string JobGroup = "收尾重開";
        /// <summary>The work on site of one restore (s): the stake's d.</summary>
        private const float RestoreWork = 20f;
        /// <summary>At most this many restores are kept for the live check.</summary>
        private const int MaxRestores = 64;

        /// <summary>Doors opened again by a restore job this round.</summary>
        internal static int DoorsRestored { get => Mine.DoorsRestored; private set => Mine.DoorsRestored = value; }
        /// <summary>Door items waived this round because a player worked the door since the shut.</summary>
        internal static int PlayerSkipped { get => Mine.PlayerSkipped; private set => Mine.PlayerSkipped = value; }

        /// <summary>This round's restores: the door, when the bot pressed it open, the seconds since a player touched it at that press (self-check c).</summary>
        internal static List<(int Door, double At, double PlayerSince)> Restores => Mine.Restores;
        /// <summary>The doors counted in <see cref="PlayerSkipped"/> (once each).</summary>
        private static HashSet<int> skipped => Mine.skipped;
        /// <summary>The doors that may be opened this second (published; the objective's stillNeeded reads it).</summary>
        private static HashSet<Door> mayRestore => Mine.mayRestore;
        /// <summary>The door items with a job on the board this second (the probe's Raised).</summary>
        private static HashSet<int> published => Mine.published;
        /// <summary>The doors whose bot said recovery.door (once per door until it is opened).</summary>
        private static HashSet<int> doorSaid => Mine.doorSaid;
        /// <summary>Scratch: the logged shuts.</summary>
        private static readonly List<DoorControl.ShutEntry> doorEntries = new List<DoorControl.ShutEntry>();
        /// <summary>
        /// 2.22.5 review (spec-5, SPEC §11): each door's job, built once and republished each second with a fresh offer (no
        /// allocation per second after the first), by door item id; dropped when the door is no longer published.
        /// </summary>
        private static Dictionary<int, DoorJob> doorJobs => Mine.doorJobs;
        /// <summary>Scratch: the door jobs not published this second.</summary>
        private static readonly List<int> staleJobs = new List<int>();

        /// <summary>One door's restore job, built once (its callbacks read the shut entry refreshed each second).</summary>
        private sealed class DoorJob
        {
            /// <summary>The door.</summary>
            public Door Door;
            /// <summary>Its logged shut (refreshed each second).</summary>
            public DoorControl.ShutEntry Entry;
            /// <summary>The job's key.</summary>
            public WorkKey Key;
            /// <summary>The offer's label ("收尾重開：…").</summary>
            public string Label;
            /// <summary>The job published each second.</summary>
            public BoardJob Job;
        }

        /// <summary>The job's key on the board.</summary>
        private static WorkKey KeyOf(Door door) => new WorkKey(WorkKind.Job, door.Item.ID, (int)ErrandSource.DoorRestore);

        /// <summary>
        /// Once a second (BoardJobs.Sources): one job per logged door that is pending in an open checklist and may be opened now;
        /// none with the board's jobs off or &lt;IncidentFixes recoverydoors&gt; off (the Doors items are then Waived).
        /// </summary>
        private static void PublishDoors(double now)
        {
            mayRestore.Clear();
            published.Clear();
            if (!BoardJobs.On || !DoorControl.LogOn)
            {
                doorJobs.Clear();
                return;
            }
            doorEntries.Clear();
            DoorControl.AllLogged(doorEntries);
            foreach (var entry in doorEntries)
            {
                var door = entry.Door;
                if (door?.Item == null || door.Item.Removed || !RecoveryBook.Pending(RecoveryItemKind.Doors, door.Item.ID)) { continue; }
                if (DoorControl.RestoreBlock(door, entry.Time, now) != null) { continue; }
                mayRestore.Add(door);
                published.Add(door.Item.ID);
                Offer(entry);
            }
            DropStaleJobs();
        }

        /// <summary>One door's restore job (Rest layer, Upkeep class): the cached job with this second's offer.</summary>
        private static void Offer(DoorControl.ShutEntry entry)
        {
            var door = entry.Door;
            if (!doorJobs.TryGetValue(door.Item.ID, out var dj) || dj.Door != door)
            {
                dj = NewDoorJob(door);
                doorJobs[door.Item.ID] = dj;
            }
            dj.Entry = entry;
            var stake = new Stake(Layer.Rest, 0f, 0f, RestoreWork, points: Weights.Default.RecoveryPoints);
            dj.Job.Offer = new WorkOffer(dj.Key, dj.Label, JobGroup, LeaseRules.ClassValue(WorkClass.Upkeep),
                siteHull: door.Item.CurrentHull?.ID ?? 0, cls: WorkClass.Upkeep, ttl: 3f, stake: stake);
            // 2.22.8 (K2, §3.2): with the board deciding doors, the restore is this rule's intent (Rest; a close outranks it).
            if (DoorIntents.BoardDecides) { DoorIntents.Want(door, new DoorIntent(DoorWant.Open, Layer.Rest, 0f, DoorWhy.Restore, door.Item.ID, GameClock.Now), dj.Job); }
            else { BoardJobs.Publish(dj.Job); }
        }

        /// <summary>Builds a door's job and its callbacks once.</summary>
        private static DoorJob NewDoorJob(Door door)
        {
            var dj = new DoorJob { Door = door, Key = KeyOf(door), Label = $"收尾重開：{Doorways.Label(door)}" };
            dj.Job = new BoardJob
            {
                Appraise = (bot, o) => Appraise(bot, door),
                Act = lease => Act(lease, dj.Entry),
                Wanted = () => Wanted(door),
                Ended = (lease, end, why) => Ended(lease, door),
                Group = JobGroup,
            };
            return dj;
        }

        /// <summary>Drops the cached jobs of doors not published this second (a lease under way keeps its own job in BoardJobs).</summary>
        private static void DropStaleJobs()
        {
            if (doorJobs.Count == published.Count) { return; }
            staleJobs.Clear();
            foreach (var id in doorJobs.Keys)
            {
                if (!published.Contains(id)) { staleJobs.Add(id); }
            }
            for (int i = 0; i < staleJobs.Count; i++) { doorJobs.Remove(staleJobs[i]); }
        }

        /// <summary>Still to open: the door there and shut, its item pending in an open checklist.</summary>
        private static bool Wanted(Door door) =>
            door?.Item != null && !door.Item.Removed && door.IsClosed && RecoveryBook.Pending(RecoveryItemKind.Doors, door.Item.ID);

        /// <summary>
        /// One bot's appraisal: at home, a button it may press (the door's own, or the nearest wired one), the walk to it (the
        /// chart), the way's risk within the Upkeep class's cap (property work: no life at stake).
        /// </summary>
        private static Appraisal Appraise(Character bot, Door door)
        {
            if (!Wanted(door) || !mayRestore.Contains(door)) { return Appraisal.Blocked("不需要開了"); }
            if (!HomeScope.IsAtHome(bot)) { return Appraisal.Blocked("不在船上"); }
            var button = DoorControl.FindButton(door, bot, null);
            if (button == null) { return Appraisal.Blocked("找不到按得到的開關"); }
            var target = button == door.Item ? NearSide(door, bot) : button.CurrentHull;
            if (target == null) { return Appraisal.Blocked("開關不在船艙裡"); }
            float seconds = HullChart.Seconds(bot, target, running: false, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Appraise(bot, target.ID, RestoreWork, running: false, fireWork: false, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            float risk = Risk.Combine(parts);
            if (!Risk.WithinCap(WorkClass.Upkeep, risk, 0f, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(seconds, exact, risk, parts, 0f, 0f);
        }

        /// <summary>The door's room nearer to <paramref name="bot"/> (a door with its own buttons is pressed from there).</summary>
        private static Hull NearSide(Door door, Character bot)
        {
            if (!DoorControl.TwoRooms(door, out var a, out var b)) { return door.Item.CurrentHull; }
            return Vector2.DistanceSquared(a.WorldPosition, bot.WorldPosition) <= Vector2.DistanceSquared(b.WorldPosition, bot.WorldPosition) ? a : b;
        }

        /// <summary>
        /// A grant: the door still may be opened, its button, the detail line, recovery.door once per door, and the open mode of
        /// AIObjectiveDoor (done when the door is open, stopped every second by <see cref="AbortWhy"/>).
        /// </summary>
        private static Actuation Act(BoardLease lease, DoorControl.ShutEntry entry)
        {
            var bot = lease.Bot;
            var door = entry.Door;
            double shutAt = entry.Time;
            if (bot == null || !Wanted(door) || DoorControl.RestoreBlock(door, shutAt, GameClock.Now) != null) { return null; }
            var button = DoorControl.FindButton(door, bot, null);
            if (button == null) { return null; }
            Log.Detail(LogArea.Damage, $"[CWP 收尾] 重開 {Doorways.Label(door)}（{bot.Name}）");
            SayDoor(bot, entry);
            return new Actuation
            {
                Label = "cwpdoor".ToIdentifier(),
                Make = (l, m) => new AIObjectiveDoor(l.Bot, door, null, m, stillNeeded: () => Wanted(door) && AbortWhy(door, shutAt) == null, priority: () => Doorways.Settings.Priority,
                    button: button, open: true),
                Done = l => door.IsOpen,
                Abort = l => AbortWhy(door, shutAt),
            };
        }

        /// <summary>The once-a-second reason to stop a restore under way (null: go on; the door already open is the objective's done).</summary>
        private static string AbortWhy(Door door, double shutAt)
        {
            if (door?.Item == null || door.Item.Removed) { return "門不見了"; }
            if (door.IsOpen) { return null; }
            if (!RecoveryBook.Pending(RecoveryItemKind.Doors, door.Item.ID)) { return "收尾不需要了"; }
            return DoorControl.RestoreBlock(door, shutAt, GameClock.Now);
        }

        /// <summary>
        /// "[room]那邊乾了，我去把[door]打開。" once per door (chatter: dropped in a crisis, D7). 2.22.5 review (recovery-7): by
        /// the shut's reason. A fire shut names the burned side (the side that is not FireOutside) with recovery.door.fire; a
        /// flood shut names the side that is not the dry one; a pressure shut (no dry side logged) names the side with more
        /// water now.
        /// </summary>
        private static void SayDoor(Character bot, DoorControl.ShutEntry entry)
        {
            var door = entry.Door;
            if (!doorSaid.Add(door.Item.ID) || !DoorControl.TwoRooms(door, out var a, out var b)) { return; }
            var other = entry.DryHull == a.ID ? b : entry.DryHull == b.ID ? a : null;
            var room = other ?? (b.WaterPercentage > a.WaterPercentage ? b : a);
            string name = Lines.Get("ship.door.between", "[a]和[b]之間的門", ("a", Storage.HullName(a)), ("b", Storage.HullName(b)));
            string line = entry.Reason == DoorControl.ShutReason.Fire
                ? Lines.Get("recovery.door.fire", "[room]的火滅了，我去把[door]打開。", ("room", Storage.HullName(room)), ("door", name))
                : Lines.Get("recovery.door", "[room]那邊乾了，我去把[door]打開。", ("room", Storage.HullName(room)), ("door", name));
            Speech.Say(bot, Talk.Chatter, Topic.Doors, line, "cwprecoverydoor", $"recoverydoor:{door.Item.ID}",
                new Stake(Layer.Rest, 0f, 0f, RestoreWork, points: Weights.Default.RecoveryPoints), 30f);
        }

        /// <summary>
        /// The lease ended: a door found open is a restore (counted, kept with the player's last touch for the live check).
        /// 2.22.5 review (recovery-5): only when the bot's own press opened it. A door opened with no press of the bot's, or
        /// one a player touched after the press, ends quietly (a detail line, no count): the player opened it. The player's
        /// last touch is measured at the press, not at the lease's end.
        /// </summary>
        private static void Ended(BoardLease lease, Door door)
        {
            if (door?.Item == null || door.Item.Removed || !door.IsOpen) { return; }
            double now = GameClock.Now;
            doorSaid.Remove(door.Item.ID);
            double pressed = (lease?.Objective as AIObjectiveDoor)?.PressedAt ?? double.NaN;
            double since = PlayerSince(door, now);
            if (double.IsNaN(pressed) || since < now - pressed)
            {
                Log.Detail(LogArea.Damage, $"[CWP 收尾] {Doorways.Label(door)} 已經是開的（不是 {lease?.Bot?.Name ?? "?"} 按開的，不算重開）");
                return;
            }
            DoorsRestored++;
            if (Restores.Count >= MaxRestores) { Restores.RemoveAt(0); }
            Restores.Add((door.Item.ID, pressed, since - (now - pressed)));
            Log.Detail(LogArea.Damage, $"[CWP 收尾] {Doorways.Label(door)} 已重開（{lease?.Bot?.Name ?? "?"}）", Color.LightGreen);
        }

        /// <summary>Seconds since a player last had the door or one of its buttons selected (PlayerTouch; +∞: not this round).</summary>
        private static double PlayerSince(Door door, double now)
        {
            double since = PlayerTouch.Since(door.Item, now);
            foreach (var button in DoorControl.Buttons(door))
            {
                since = System.Math.Min(since, PlayerTouch.Since(button, now));
            }
            return since;
        }

        /// <summary>
        /// The Doors item (R3): Done when the door is open; Waived "開關關閉" with recoverydoors off (or "工作板關閉" with the
        /// board's jobs off: nothing could open it), "門不見了", a lasting RestoreBlock reason ("玩家動過", "門壞了/卡住",
        /// "通往船外"), or "不在關門紀錄" (opened and shut again by someone since); otherwise Pending with the passing reason
        /// (water, fire, a rule that wants it shut, a player near), Raised while its job is on the board.
        /// </summary>
        private static ItemProbe ProbeDoor(int id)
        {
            if (!Fixes.IncidentRecoveryDoors.On) { return Waive("開關關閉"); }
            if (!BoardJobs.On) { return Waive("工作板關閉"); }
            var door = id > 0 && id <= ushort.MaxValue ? (Entity.FindEntityByID((ushort)id) as Item)?.GetComponent<Door>() : null;
            if (door?.Item == null || door.Item.Removed) { return Waive("門不見了"); }
            if (door.IsOpen) { return Done(); }
            if (!DoorControl.TryLogged(door, out var entry)) { return Waive("不在關門紀錄（有人開過又關上）"); }
            string block = DoorControl.RestoreBlock(door, entry.Time, GameClock.Now, out bool final);
            if (block != null && final)
            {
                if (block == "玩家動過" && skipped.Add(id))
                {
                    PlayerSkipped++;
                    Log.Detail(LogArea.Damage, $"[CWP 收尾] 不重開 {Doorways.Label(door)}：玩家動過");
                }
                return Waive(block);
            }
            if (block != null) { return Wait(block, 0, 1); }
            return published.Contains(id) ? new ItemProbe(ItemStatus.Raised, "等人去開", 0, 1) : Wait("等人去開", 0, 1);
        }

        /// <summary>The round line's door part: "；重開門 r（玩家動過略過 p）".</summary>
        internal static string DoorsLine() => $"；重開門 {DoorsRestored}（玩家動過略過 {PlayerSkipped}）";
    }
}
