// 2.22.3 K3 (SPEC-2.22.3 §3.9 rule 3): the close jobs on the work board, one per closeable boundary door (an empty
// compartment, nobody's way out, no player at it): key WorkKey(Job, door item, ErrandSource.PressureDoor), Ship stake
// FloodSpreadShare × the people behind it + DeviceLives (APPROX A15), the dry side's flood clock. Appraised only for a bot
// outside the compartment whose way to the button doesn't cross it, within the Ship cap; carried out by AIObjectiveDoor,
// stopped at once when anyone is in the doorway, someone needs the door or a player comes near (never a second casualty;
// recheck r3a-1: a human on the dry side or a creature doesn't count, vanilla's push leaves them dry).
// Ref R27: Door.cs (PushCharactersAway :725, while closing :494/:563; lastUser :67) @ v1.15.40.0.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The close jobs of the flooding compartments' boundary doors (2.22.3 §3.9).</summary>
    internal static partial class PressureDoors
    {
        /// <summary>The report group of the jobs.</summary>
        private const string JobGroup = "關門保乾";

        /// <summary>The close lease on each door now, with the compartment rooms it was granted against.</summary>
        private static Dictionary<Door, (BoardLease Lease, HashSet<Hull> Rooms)> leasedDoors => Mine.leasedDoors;
        /// <summary>Doors whose close was stopped for a passing reason (someone in the doorway, a player near): no failure kept.</summary>
        private static HashSet<Door> aborted => Mine.aborted;

        /// <summary>The job's key on the board.</summary>
        private static WorkKey KeyOf(Door door) => CloseKey(door.Item.ID);

        /// <summary>Only the pressure-door publisher defines what competes with a legacy restore on this door.</summary>
        internal static WorkKey CloseKey(int id) => new WorkKey(WorkKind.Job, id, (int)ErrandSource.PressureDoor);

        /// <summary>The close jobs, once a second (BoardJobs' sources): one per closeable door, while the rules run and the board's jobs are on.</summary>
        public static void Offer(double now)
        {
            if (!Active || !BoardJobs.On) { return; }
            foreach (var door in closeable)
            {
                if (!boundaries.TryGetValue(door, out var b)) { continue; }
                int people = People(DryPart(b.Dry));
                float lives = Lives(people);
                var stake = new Stake(Layer.Ship, lives, 1f, Weights.Default.WorkDoor);
                var offer = new WorkOffer(KeyOf(door), $"關門保乾：{Name(b)}", "撤離關門", LeaseRules.ClassValue(WorkClass.Ship), clock: DryClock(b.Dry),
                    siteHull: b.Dry.ID, cls: WorkClass.Ship, ttl: 3f, stake: stake);
                var d = door;
                var job = new BoardJob
                {
                    Offer = offer,
                    Appraise = (bot, o) => Appraise(bot, d, lives),
                    Act = lease => Act(lease, d, people, lives),
                    Wanted = () => Wanted(d),
                    Ended = (lease, end, why) => Ended(lease, d, lives),
                    Group = JobGroup,
                };
                // 2.22.8 (K2, §3.2): with the board deciding doors, the close is this rule's intent (Ship, the same stake).
                if (DoorIntents.BoardDecides) { DoorIntents.Want(door, new DoorIntent(DoorWant.Close, Layer.Ship, lives, DoorWhy.Pressure, b.Wet.ID, now), job); }
                else { BoardJobs.Publish(job); }
            }
        }

        /// <summary>Still to close: the rules run, the door open and closeable, or under its lease and still a boundary of an empty compartment nobody holds.</summary>
        private static bool Wanted(Door door) =>
            Active && door?.Item != null && !door.Item.Removed && door.IsOpen &&
            (closeable.Contains(door) || (leasedDoors.ContainsKey(door) && boundaries.TryGetValue(door, out var b) && b.Of.Occupants.Count == 0 && !HoldsOpen(door)));

        /// <summary>
        /// One bot's appraisal: not in the compartment nor one of its occupants, a button it may press outside the compartment,
        /// a way there that doesn't cross the compartment (vanilla's cached route; unknown: only from the dry part itself), the
        /// walk at running speed (PathCache, else the chart), the route's risk within the Ship cap for the lives at stake.
        /// </summary>
        private static Appraisal Appraise(Character bot, Door door, float lives)
        {
            if (!boundaries.TryGetValue(door, out var b) || !Wanted(door)) { return Appraisal.Blocked("不需要關了"); }
            var here = bot.CurrentHull;
            if (here == null || b.Of.Rooms.Contains(here)) { return Appraisal.Blocked("在淹水的那一區裡"); }
            if (b.Of.Occupants.Contains(bot)) { return Appraisal.Blocked("自己要從這裡出來"); }
            var button = DoorControl.FindButton(door, bot, b.Dry);
            if (button == null) { return Appraisal.Blocked("找不到按得到的開關"); }
            var target = button == door.Item ? b.Dry : button.CurrentHull;
            if (target == null || b.Of.Rooms.Contains(target)) { return Appraisal.Blocked("開關在淹水的那一區裡"); }
            if (here != target)
            {
                var route = PathCache.Find(bot, target.ID, running: true, out _, out _);
                if (route == null && !DryPart(b.Dry).Contains(here)) { return Appraisal.Blocked("還不知道不經過淹水區的路"); }
                if (route != null && (route.Unreachable || Crosses(route, b.Of))) { return Appraisal.Blocked(route.Unreachable ? "走不到" : "要穿過淹水的那一區"); }
            }
            float seconds = HullChart.Seconds(bot, target, running: true, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Appraise(bot, target.ID, Weights.Default.WorkDoor, running: true, fireWork: false, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            float risk = Risk.Combine(parts);
            if (!Risk.WithinCap(WorkClass.Ship, risk, lives, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(seconds, exact, risk, parts, 0f, 0f);
        }

        /// <summary>A cached route passes a room of the compartment.</summary>
        private static bool Crosses(PathCache.Route route, Compartment comp)
        {
            foreach (int id in route.Hulls)
            {
                if (Leases.HullOf(id) is Hull h && comp.Rooms.Contains(h)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// A grant: the door still closeable for this bot, its button, the line ("…一帶 已淨空 → 關門保乾：… → bot"), and
        /// AIObjectiveDoor through the actuator (label cwpdoor): done when the door is closed, stopped by
        /// <see cref="StillClose(Door, Character)"/> every frame and <see cref="AbortWhy"/> every second.
        /// </summary>
        private static Actuation Act(BoardLease lease, Door door, int people, float lives)
        {
            var bot = lease.Bot;
            if (bot == null || !boundaries.TryGetValue(door, out var b) || !Wanted(door)) { return null; }
            var button = DoorControl.FindButton(door, bot, b.Dry);
            if (button == null) { return null; }
            leasedDoors[door] = (lease, new HashSet<Hull>(b.Of.Rooms));
            aborted.Remove(door);
            var dry = b.Dry;
            Log.Key(LogArea.Damage, $"[CWP 撤離] {Storage.HullName(b.Wet)}一帶 已淨空 → 關門保乾：{Name(b)}（乾側 {people} 人，船 {lives:0.00} 命）→ {bot.Name}", Color.LightBlue);
            return new Actuation
            {
                Label = "cwpdoor".ToIdentifier(),
                Make = (l, m) => new AIObjectiveDoor(l.Bot, door, dry, m, stillNeeded: () => StillClose(door, l.Bot), priority: () => DoorControl.Priority, button: button,
                    pushHarmless: c => PushHarmless(door, c)),
                Done = l => door.IsClosed,
                Abort = l => AbortWhy(door),
            };
        }

        /// <summary>
        /// Every frame while a bot goes to close the door (AIObjectiveDoor's stillNeeded): the rules run, the door is open
        /// and still to close (no occupant, nobody's way out, no player at it), nobody but the closer the door would push into
        /// the wet side within <see cref="DoorwayRange"/> of the doorway (vanilla pushes them: Door.PushCharactersAway;
        /// recheck r3a-1: <see cref="Blocks"/>) and no player within <see cref="PlayerRadius"/>. False for a passing reason:
        /// noted, so the failure memory doesn't keep the bot off.
        /// </summary>
        public static bool StillClose(Door door, Character closer)
        {
            if (!Active || door?.Item == null || door.Item.Removed || !door.IsOpen) { return false; }
            if (!Wanted(door))
            {
                aborted.Add(door);
                return false;
            }
            boundaries.TryGetValue(door, out var b);
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c == closer || c.Removed || c.IsDead || !c.Enabled) { continue; }
                // Recheck r3a-1: the same doorway rule as the job's offer (Blocks), so a job isn't granted only to be stopped.
                if ((b != null ? Blocks(c, b) : Near(c, door, DoorwayRange)) || (c.IsPlayer && Near(c, door, PlayerRadius)))
                {
                    aborted.Add(door);
                    return false;
                }
            }
            return true;
        }

        /// <summary>The actuator's once-a-second reason to stop (Revoked): the door no longer to close; null: go on.</summary>
        private static string AbortWhy(Door door)
        {
            if (!Active) { return "撤離關門停了"; }
            if (!boundaries.TryGetValue(door, out var b)) { return "不再是淹水區的邊界"; }
            if (b.Of.Occupants.Count > 0 || held.ContainsKey(door)) { return $"{HolderOf(door)} 要從這裡出來"; }
            if (d3.TryGetValue(door, out var player)) { return $"玩家 {player.Name} 在門邊"; }
            return null;
        }

        /// <summary>
        /// The lease ended: a closed door is kept as one the crew shut (DoorControl.MarkShut: the reopen rule), counted, and
        /// the closer says so (a Ship line, under the ship's speech cap in a crisis) when it was the one who closed it. A stop
        /// for a passing reason leaves no failure on the bot (FailMemory cleared, Cooldowns: Revoked is 0).
        /// </summary>
        private static void Ended(BoardLease lease, Door door, float lives)
        {
            leasedDoors.Remove(door);
            var bot = lease?.Bot;
            if (aborted.Remove(door) && bot != null && !door.IsClosed) { FailMemory.Note(bot, lease.Key, EndCause.Revoked, GameClock.Now); }
            if (door?.Item == null || door.Item.Removed || !door.IsClosed) { return; }
            DoorControl.MarkShut(door);
            closedCount++;
            // Review (pressure-6): a door shut through "set_state" keeps its old last user; the closer said it unless a player was at it.
            if (bot == null || (door.lastUser != bot && (door.lastUser?.IsPlayer == true || DoorControl.PlayerAtControls(door) != null))) { return; }
            boundaries.TryGetValue(door, out var b);
            string wet = b != null ? Storage.HullName(b.Wet) : Storage.HullName(door.Item.CurrentHull);
            string dry = b != null ? Storage.HullName(b.Dry) : "";
            string spoken = b != null ? Spoken(b) : door.Item.Name;
            Log.Key(LogArea.Damage, $"[CWP 撤離] {bot.Name} 關上了 {(b != null ? Name(b) : door.Item.Name)}（關門保乾）", Color.LightGreen);
            string line = Lines.Get("ship.evac.door.closing", "[room]已經沒人了，關上[door]保住[dry]！", ("room", wet), ("door", spoken), ("dry", dry));
            Speech.Say(bot, Talk.Report, Topic.Doors, line, "cwpevacclose", $"evacdoor:{door.Item.ID}", new Stake(Layer.Ship, lives, 1f, Weights.Default.WorkDoor), 30f);
        }

        /// <summary>For the live check: each door under a close lease now, its lease and the compartment rooms it was granted against.</summary>
        internal static List<(Door Door, BoardLease Lease, HashSet<Hull> Rooms)> JobDoors()
        {
            var list = new List<(Door, BoardLease, HashSet<Hull>)>();
            foreach (var pair in leasedDoors)
            {
                var rooms = boundaries.TryGetValue(pair.Key, out var b) ? b.Of.Rooms : pair.Value.Rooms;
                list.Add((pair.Key, pair.Value.Lease, rooms));
            }
            return list;
        }

        /// <summary>2.22.3 recheck (r4b-4): a board close lease is on this door now (DoorControl's fire rule sends no second closer).</summary>
        internal static bool Closing(Door door) => door != null && leasedDoors.ContainsKey(door);

        /// <summary>Legacy close jobs use the dry side for travel, but protect against water on the wet side.</summary>
        internal static Hull WetSide(Door door) =>
            door != null && boundaries.TryGetValue(door, out var boundary) ? boundary.Wet : null;

        /// <summary>For the live check: the close job's key of a door (a lease on it is a PressureDoors close; 2.22.8, the board deciding doors: the DoorJob key).</summary>
        internal static WorkKey JobKey(Door door) => DoorIntents.BoardDecides ? new WorkKey(WorkKind.DoorJob, door.Item.ID) : KeyOf(door);
    }
}
