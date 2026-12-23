using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Damage control: shuts open doors between a flooding room and a drier one, the way a player would, so the water
    /// stays where the leak is. Vanilla bots only close doors behind themselves while walking a path.
    /// Doors are never welded shut: a stuck door also blocks the crew's own repair and rescue paths.
    /// </summary>
    internal static partial class DoorControl
    {
        /// <summary>The wet side must be at least this flooded...</summary>
        private const float WetLevel = 20f;
        /// <summary>...and this much wetter than the other side.</summary>
        private const float MinDifference = 15f;
        /// <summary>Above this the "dry" side is lost anyway.</summary>
        private const float DryLimit = 70f;
        /// <summary>Water only rises through a hatch once the room below is (nearly) full.</summary>
        private const float FullRoom = 90f;
        private const float MaxDistance = 2500f;
        /// <summary>Never shut a door on a player standing in it.</summary>
        private const float DoorwayRange = 150f;
        /// <summary>Buttons farther than this from the door (bridge panels etc.) are not used.</summary>
        private const float ButtonRange = 300f;
        /// <summary>Someone opened a door we shut: they had a reason, leave it for a while.</summary>
        private const double ReopenCooldown = 45.0;
        private const double FailCooldown = 60.0;
        /// <summary>A job dropped because it was no longer needed (a fire no longer contained): soon again if it is.</summary>
        private const double DroppedCooldown = 5.0;

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveDoor Objective;
            /// <summary>2.21.0: the board ended the job's lease (no presence, unfit…): dropped at the next pass like a job no longer alive.</summary>
            public bool LeaseEnded;
            /// <summary>2.21.1 (4c): the lease ended for a cause that doesn't blame the bot (an order, a reflex, more urgent work): the door is given out again at once.</summary>
            public bool Excused;
            /// <summary>2.21.1 (5a): the room the door keeps something from (the flooding room, or the burning compartment's room).</summary>
            public Hull Room;
            /// <summary>The other side (the drier room) of a flood door; null for a fire door.</summary>
            public Hull Dry;
            /// <summary>A fire door (the room is shut in), not a flood door.</summary>
            public bool Fire;
        }

        private static Dictionary<Door, Job> jobs => Mine.jobs;
        private static Dictionary<Door, double> cooldown => Mine.cooldown;
        private static HashSet<Door> shut => Mine.shut;
        /// <summary>Doors with a button (<see cref="HandWorked"/>), and when that was looked up.</summary>
        private static Dictionary<Door, (bool Works, double At)> handWorked => Mine.handWorked;

        /// <summary>Above the bot's first task (a few seconds' work that saves a room), below rescuing the downed and orders.</summary>
        public static float Priority => Math.Min(Config.TopPriority + 0.25f, AIObjectiveManager.LowestOrderPriority - 0.2f);

        /// <summary>Door jobs given up because the bot couldn't get to the button, this round (for the test harness).</summary>
        internal static int Unreached { get => Mine.Unreached; private set => Mine.Unreached = value; }

        /// <summary>
        /// Called once per second from <see cref="DamageControl.Refresh"/>: the door jobs, then (2.21.0, claims on) their leases.
        /// 2.22.10 (K3, SPEC-2.22.10 §3.11, D-10.15): recovery's own tick left this method; App/Wiring.IncidentsAndShipMode runs
        /// it in phase 4 after RecoveryBook.Tick (A-10.5).
        /// </summary>
        public static void Update()
        {
            UpdateJobs();
            SyncLeases();
        }

        /// <summary>The 2.20.7 door jobs: the ones done or no longer alive dropped, doors to shut given out.</summary>
        private static void UpdateJobs()
        {
            if (!Config.IsAuthority) { return; }
            double now = GameClock.Now;
            // 2.22.5 (K2, R3): the shut log first: doors opened by anyone leave it, players at a logged door are noted.
            WatchLog(now);
            foreach (var pair in jobs.ToList())
            {
                var door = pair.Key;
                var job = pair.Value;
                if (door.Item.Removed) { jobs.Remove(door); continue; }
                if (door.IsClosed)
                {
                    jobs.Remove(door);
                    Shut(door);
                    LogShut(door, job.Fire ? ShutReason.Fire : ShutReason.Flood, job.Fire ? FireOutside(door, job.Room) : job.Dry, now);
                    continue;
                }
                // IsBot: the player may take control of the bot (its AI stops, the job would block the door forever).
                bool alive = !job.LeaseEnded && !job.Objective.Abandon && job.Bot.IsBot && WorldState.IsAvailable(job.Bot) &&
                    job.Bot.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Contains(job.Objective);
                // 2.22.3 (K3, <ShipFixes pressuredoors>): someone's way out of a flooding compartment crosses it, or (review,
                // pressure-7) someone is still in a room of that compartment: withdrawn, no wait. The second only for a flood
                // job (recheck r2a-1/r2b-1): the fire rule skips held doors alone (§3.9), so a fire job withdrawn there was
                // given out again in the same pass, every second.
                if (alive && (PressureDoors.HoldsOpen(door) || (!job.Fire && PressureDoors.Occupied(door))))
                {
                    Withdraw(door, job);
                    continue;
                }
                if (alive) { continue; }
                if (job.Objective.Failure is string why)
                {
                    if (why.StartsWith("走不到", StringComparison.Ordinal)) { Unreached++; }
                    Log.Line($"[CWP] {job.Bot.Name} 沒關上 {Doorways.Label(door)}：{why}（{FailCooldown:0} 秒內不再派）", Color.Orange);
                }
                // Only a real failure keeps the door from being tried again for a minute (live run 128: a fire flipping back
                // and forth between lost and winnable put its doors on the failure cooldown).
                cooldown[door] = now + (job.Objective.Failure != null ? FailCooldown : job.Excused ? 0.0 : DroppedCooldown);
                job.Objective.Abandon = true;
                jobs.Remove(door);
            }
            foreach (var door in shut.ToList())
            {
                if (door.Item.Removed) { shut.Remove(door); }
                else if (door.IsOpen)
                {
                    shut.Remove(door);
                    // 2.22.8 (K2, §3.4, D-8.6): with the board deciding, the reopen rule reads who really opened it (DoorTouch).
                    cooldown[door] = now + (DoorIntents.BoardDecides ? ReopenedByTouch(door, now)
                        : ReopenedShutDoor(door, out _) ? DroppedCooldown : ReopenCooldown);
                }
            }
            if (!Config.Enabled) { return; }
            // Fires the crew can't win are shut in, damage control or not (FireSafety).
            UpdateFireDoors(now);
            // Water: the sub's damage control, or our station's own (2.20.6; then only the station's doors).
            if (!DamageControl.Active && !DamageControl.StationWet) { return; }

            foreach (var door in Door.DoorList)
            {
                if (jobs.ContainsKey(door) || (cooldown.TryGetValue(door, out double until) && now < until)) { continue; }
                if (!DamageControl.Active && HomeScope.PlaceOf(door.Item?.Submarine) != HomePlace.Station) { continue; }
                // 2.22.3 (K3): a door PressureDoors holds open or closes through the board is its, not this rule's.
                if (!NeedsClosing(door, out var wet, out var dry) || PlayerInDoorway(door)) { continue; }
                if (PressureDoors.Handles(door))
                {
                    PressureDoors.NoteLeftOpen(door, now);
                    continue;
                }
                // 2.22.8 (K2, §3.2): the board decides who goes; this rule only states its want (DoorControl.Board.cs).
                if (DoorIntents.BoardDecides)
                {
                    WantFloodClose(door, wet, dry, now);
                    continue;
                }
                // 2.22.9 review (removal-1, D1): doorboard on but the DoorJob kind not on: vanilla; the old pick only with doorboard off.
                if (DoorIntents.SwitchOn) { continue; }
                var bot = PickBot(door, wet);
                if (bot?.AIController is not HumanAIController ai) { continue; }
                var objective = new AIObjectiveDoor(bot, door, dry, ai.ObjectiveManager);
                ai.ObjectiveManager.AddObjective(objective);
                jobs[door] = new Job { Bot = bot, Objective = objective, Room = wet, Dry = dry };
                Log.Line($"[CWP] 關門隔艙：{Name(wet)}（水 {Awareness.Water(wet):0}%）| {Name(dry)}（水 {Awareness.Water(dry):0}%）→ {bot.Name}", Color.LightBlue);
                Speech.Say(bot, Talk.Report, Topic.Damage, $"{Name(wet)}在淹水，我去把門關上隔水。", "cwpdoor", 30f, fresh: true);
            }
        }

        /// <summary>
        /// An open, working room-to-room door of home (the sub's, our joined station's, never the docking hatch between them:
        /// <see cref="ShipFacts.HomeDoor"/>) with a flooding room on one side and a drier one on the other.
        /// </summary>
        public static bool NeedsClosing(Door door, out Hull wet, out Hull dry)
        {
            wet = dry = null;
            if (!ShipFacts.HomeDoor(door)) { return false; }
            if (!door.IsOpen || door.IsBroken || door.IsJammed || door.IsStuck || door.BotsShouldKeepOpen) { return false; }
            var gap = door.LinkedGap;
            if (gap == null || !gap.IsRoomToRoom) { return false; }
            var hulls = gap.linkedTo.OfType<Hull>().ToList();
            // Airlocks are meant to flood.
            if (hulls.Count != 2 || hulls.Any(h => h.IsWetRoom)) { return false; }
            // Water levels as last seen by the crew.
            float wa = Awareness.Water(hulls[0]), wb = Awareness.Water(hulls[1]);
            var a = wa >= wb ? hulls[0] : hulls[1];
            var b = a == hulls[0] ? hulls[1] : hulls[0];
            float aw = Math.Max(wa, wb), bw = Math.Min(wa, wb);
            if (aw < WetLevel || aw - bw < MinDifference || bw > DryLimit) { return false; }
            if (door.IsHorizontal && a.WorldPosition.Y < b.WorldPosition.Y && aw < FullRoom) { return false; }
            wet = a;
            dry = b;
            return true;
        }

        /// <summary>
        /// Opening (or cutting) this door would let water into a drier room: the closing rule above on the real water
        /// levels, airlocks included (a flooded airlock next to a dry corridor counts).
        /// </summary>
        public static bool HoldsWater(Door door)
        {
            var hulls = door?.LinkedGap?.linkedTo.OfType<Hull>().ToList();
            if (hulls == null || hulls.Count != 2) { return false; }
            var a = hulls[0].WaterPercentage >= hulls[1].WaterPercentage ? hulls[0] : hulls[1];
            var b = a == hulls[0] ? hulls[1] : hulls[0];
            float aw = a.WaterPercentage, bw = b.WaterPercentage;
            if (aw < WetLevel || aw - bw < MinDifference || bw > DryLimit) { return false; }
            return !(door.IsHorizontal && a.WorldPosition.Y < b.WorldPosition.Y && aw < FullRoom);
        }

        /// <summary>
        /// 2.22.3 (K3): a live job on a door PressureDoors now holds open (someone's way out crosses it), or a flood job on a
        /// door of a compartment someone is in, is withdrawn: its objective abandoned (no failure), its lease released
        /// "有人要經過", the door not put on a cooldown (both rules that could give it out again skip it while that lasts).
        /// </summary>
        private static void Withdraw(Door door, Job job)
        {
            string why = PressureDoors.HoldsOpen(door) ? "要從這裡經過" : "還在淹水的那一區";
            Log.Key(LogArea.Damage, $"[CWP 撤離] {Doorways.Label(door)} 的關門工作撤回：{PressureDoors.HolderOf(door)} {why}（{job.Bot.Name} 不關了）", Color.Orange);
            job.Objective.Abandon = true;
            jobs.Remove(door);
            book.Release(job.Bot, LeaseEnd.Released, "有人要經過");
        }

        /// <summary>2.22.3 (K3): a door job (flood or fire) is out on this door now (2.22.8: or a board lease from these rules).</summary>
        internal static bool Assigned(Door door) => door != null && (jobs.ContainsKey(door) || boardLeases.ContainsKey(door));

        /// <summary>2.22.3 (K3): this door waits now (someone reopened it, a job failed or was dropped): no job until then.</summary>
        internal static bool Cooling(Door door, double now) => door != null && cooldown.TryGetValue(door, out double until) && now < until;

        /// <summary>
        /// 2.22.3 (K3): a door PressureDoors' board job shut: kept as one the crew shut, so the reopen rule applies to it
        /// (<see cref="ReopenedShutDoor"/>: a player's reopening is respected 45 s, a bot's is undone after 5 s).
        /// </summary>
        internal static void MarkShut(Door door)
        {
            if (door?.Item == null || door.Item.Removed || !door.IsClosed) { return; }
            Shut(door);
            pressureShut.Add(door);
            // 2.22.5 (K2, R3): logged for recovery (the dry side is PressureDoors'; unknown here).
            LogShut(door, ShutReason.Pressure, null, GameClock.Now);
        }

        /// <summary>2.22.5 (K2): the side of a fire door outside the burning compartment of <paramref name="room"/> (null: unknown).</summary>
        private static Hull FireOutside(Door door, Hull room)
        {
            if (room == null || !TwoRooms(door, out var a, out var b)) { return null; }
            var compartment = FireSafety.Compartment(room);
            return compartment.Contains(a) ? b : compartment.Contains(b) ? a : null;
        }

        /// <summary>
        /// 2.22.3 recheck (r5a-3): the flood rule would give this door a job now if PressureDoors left it (no job out, not
        /// cooling, the water high enough, no player in the doorway, a free bot): for the live check's released doors.
        /// </summary>
        internal static bool WouldTake(Door door, double now) =>
            door?.Item != null && Config.Enabled && !Assigned(door) && !Cooling(door, now) && NeedsClosing(door, out var wet, out _) && !PlayerInDoorway(door) && PickBot(door, wet) != null;

        private static bool PlayerInDoorway(Door door) => Character.CharacterList.Any(c =>
            !c.IsBot && !c.IsDead && !c.IsIncapacitated &&
            Vector2.DistanceSquared(c.WorldPosition, door.Item.WorldPosition) < DoorwayRange * DoorwayRange);

        /// <summary>The closest managed bot that isn't busy with something more urgent (or an order).</summary>
        private static Character PickBot(Door door, Hull wet) => Candidates(door, wet, MaxDistance).FirstOrDefault();

        /// <summary>The managed bots that aren't busy with something more urgent (or an order), nearest first (in <paramref name="wet"/>: half as far again).</summary>
        private static List<Character> Candidates(Door door, Hull wet, float maxDistance)
        {
            var found = new List<(Character Bot, float Score)>();
            float priority = Priority;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                if (!Config.IsManagedBot(c) || Config.GetProfile(c) == null) { continue; }
                if (c.CurrentHull == null || !HomeScope.IsAtHome(c)) { continue; }
                // A station door (2.20.6): the station gate, life-critical when people are by the flooding room.
                if (!HomeScope.MayWorkAt(c, door.Item.Submarine, HomeWork.Door, DamageControl.StationCritical(wet))) { continue; }
                if (jobs.Values.Any(j => j.Bot == c)) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                if (current != null && current.Priority >= priority) { continue; }
                float distance = Vector2.Distance(c.WorldPosition, door.Item.WorldPosition);
                if (distance > maxDistance) { continue; }
                // Someone on the dry side shuts it without wading through first.
                found.Add((c, c.CurrentHull == wet ? distance * 1.5f : distance));
            }
            return found.OrderBy(p => p.Score).Select(p => p.Bot).ToList();
        }

        /// <summary>
        /// What to press: the door itself if it has integrated buttons, otherwise a wired or linked button near the
        /// door, preferring the one on the dry side (the bot ends up on the safe side of the closed door).
        /// </summary>
        /// <param name="skip">Buttons already tried that didn't open it (an airlock's lever for the other door).</param>
        public static Item FindButton(Door door, Character character, Hull dry, ICollection<Item> skip = null)
        {
            if (door.HasIntegratedButtons) { return door.HasAccess(character) && (skip == null || !skip.Contains(door.Item)) ? door.Item : null; }
            var buttons = Controllers(door);
            bool hatch = door.IsHorizontal;
            float doorPos = hatch ? door.Item.WorldPosition.Y : door.Item.WorldPosition.X;
            Vector2 side = dry?.WorldPosition ?? character.WorldPosition;
            int drySide = Math.Sign((hatch ? side.Y : side.X) - doorPos);
            return buttons
                .Where(b => b.HasAccess(character) && b.Item.IsInteractable(character) && (skip == null || !skip.Contains(b.Item)))
                .OrderBy(b => Math.Sign((hatch ? b.Item.WorldPosition.Y : b.Item.WorldPosition.X) - doorPos) == drySide ? 0 : 1)
                .ThenBy(b => Vector2.DistanceSquared(b.Item.WorldPosition, character.WorldPosition))
                .Select(b => b.Item)
                .FirstOrDefault();
        }

        /// <summary>The bot gets through this door: no door there, open or broken, or it has a button this bot may use.</summary>
        internal static bool CanOpen(Door door, Character bot) => door == null || door.IsOpen || door.IsBroken || FindButton(door, bot, null) != null;

        /// <summary>Wires seldom change: a door's buttons are counted again after this (s).</summary>
        private const double WiringAge = 60.0;

        /// <summary>
        /// Somebody can open it by hand, whoever: built-in buttons or one near it (or it opens for whoever comes near). The hatch of a docking port has none, only docking opens
        /// it: no way out, and no way in for a miner, who hung under it with the ore (the Typhon, 12-24).
        /// </summary>
        internal static bool HandWorked(Door door)
        {
            if (door.HasIntegratedButtons) { return true; }
            double now = GameClock.Now;
            if (handWorked.TryGetValue(door, out var known) && now - known.At < WiringAge) { return known.Works; }
            bool works = Controllers(door).Count > 0 || door.Item.GetDirectlyConnectedComponent<MotionSensor>() != null;
            handWorked[door] = (works, now);
            return works;
        }

        /// <summary>
        /// IndoorsSteeringManager.GetNodePenalty: a shut door to the sea nobody can open is no way. Vanilla (CanAccessDoor) takes a door
        /// without any button for one that may be passed, and on some boats the waypoint in the water is joined straight to the one in the
        /// room, the hatch between them on neither (the Typhon's lower docking port): every way home from below led there, and the bot hung
        /// under it. Called by SuitRun.PathCostPostfix, the one postfix on the path's cost.
        /// </summary>
        internal static void NodePenaltyPostfix(Character bot, PathNode node, PathNode nextNode, ref float? result)
        {
            if (!result.HasValue || node?.Waypoint is not WayPoint from || nextNode?.Waypoint is not WayPoint to) { return; }
            try
            {
                var door = to.ConnectedDoor;
                if (door == null)
                {
                    // Between the water and a room, past no door the path knows of.
                    if ((from.CurrentHull == null) == (to.CurrentHull == null) || from.ConnectedGap != null || to.ConnectedGap != null) { return; }
                    var room = from.CurrentHull ?? to.CurrentHull;
                    if (room.ConnectedGaps.Any(g => !g.IsRoomToRoom && g.ConnectedDoor != null) && !Escort.IsExit(room) && Config.IsManagedBot(bot)) { result = null; }
                    return;
                }
                if (door.CanBeTraversed || door.LinkedGap == null || door.LinkedGap.IsRoomToRoom) { return; }
                if (Config.IsManagedBot(bot) && !HandWorked(door)) { result = null; }
            }
            catch (Exception e) { ModLog.Error("DoorControl.NodePenalty", e); }
        }

        /// <summary>The buttons near the door wired or linked to it (toggle, set_state).</summary>
        private static List<Controller> Controllers(Door door)
        {
            var buttons = door.Item.GetConnectedComponents<Controller>(recursive: true, connectionFilter: c => c.Name is "toggle" or "set_state");
            foreach (var linked in door.Item.linkedTo)
            {
                if (linked is Item item && item.GetComponent<Controller>() is Controller controller && !buttons.Contains(controller)) { buttons.Add(controller); }
            }
            return buttons.Where(b => b?.Item != null && !b.Item.Removed && Vector2.DistanceSquared(b.Item.WorldPosition, door.Item.WorldPosition) < ButtonRange * ButtonRange).ToList();
        }

        /// <summary>Everything that works the door, whoever presses it: the door itself with built-in buttons, else its buttons nearby.</summary>
        internal static List<Item> Buttons(Door door) =>
            door?.Item == null ? new List<Item>() : door.HasIntegratedButtons ? new List<Item> { door.Item } : Controllers(door).Select(b => b.Item).ToList();

        private static string Name(Hull hull) => hull.DisplayName?.Value ?? hull.ToString();
    }
}
