// 2.22.8 K2 (SPEC-2.22.8 §3.2, D1; SPEC-2.22.5 §1.2's "closing doors the crew opened is DoorJob work"). The door patrol on the
// board: with DoorIntents.BoardDecides a way out (or an airlock's inner door) left open is this rule's Close intent (Rest; Ship
// when urgent: the sea runs into a dry room or a hostile is outside) with its plan (PickBot's rules per bot, the walk to the
// button, the same close objective and the same done and failure lines), instead of errand 23's own pick. Also, once a flood
// or fire incident is over (IncidentBook: no fire or breach incident open), a home door a crew bot opened during it and left open (DoorTouch: source Bot, opened while the
// incident ran, older than the patrol's delay and the bot hold) is closed again (Rest), unless someone is in or coming through
// the doorway, it is kept open by the map (BotsShouldKeepOpen), docked, or broken.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K2): the door patrol as door intents.</summary>
    internal static partial class Doorways
    {
        /// <summary>The report group of the patrol's door jobs.</summary>
        private const string PatrolGroup = "巡門";
        /// <summary>The intent source of a left-open way out (the door itself is the key).</summary>
        private const int LeftOpen = 0;
        /// <summary>The intent source of a door the crew opened during an incident.</summary>
        private const int CrewOpened = 1;

        /// <summary>Doors the crew opened during an incident and left open, closed again this round.</summary>
        internal static int CrewOpenedClosed { get => Mine.CrewOpenedClosed; private set => Mine.CrewOpenedClosed = value; }

        /// <summary>The patrol's want for a way out open <paramref name="open"/> s with nobody using it.</summary>
        private static void WantPatrolClose(Door door, bool urgent, double open, double now)
        {
            float priority = urgent ? DoorControl.Priority : Settings.Priority;
            var layer = urgent ? Layer.Ship : Layer.Rest;
            float lives = urgent ? Weights.Default.DeviceLives : 0f;
            var plan = Plan(door, $"關門@{Label(door)}（開著 {open:0} 秒沒人用{(urgent ? "，外面有敵人或海水會灌進來" : "")}）", layer, lives, priority, false);
            DoorIntents.Want(door, new DoorIntent(DoorWant.Close, layer, lives, DoorWhy.Patrol, LeftOpen, now), plan);
        }

        /// <summary>
        /// Once the flood and fire incidents are over: each home door a crew bot opened while one ran and left open, older than
        /// the patrol's delay (and the bot hold), with nobody in or coming through its doorway, is the patrol's Rest intent.
        /// </summary>
        private static void WantCrewOpenedClosed(double now)
        {
            if (DoorTouch.IncidentOpen) { return; }
            double wait = System.Math.Max(Settings.Delay, DoorRules.BotHold);
            foreach (var door in Door.DoorList)
            {
                if (door?.Item == null || !door.IsOpen || jobs.ContainsKey(door) || !DoorTouch.OpenedByCrewInIncident(door, out double at) || now - at < wait) { continue; }
                if (door.IsBroken || door.IsJammed || door.IsStuck || door.BotsShouldKeepOpen || !ShipFacts.HomeDoor(door) || IsDocked(door) || !InUseBy(door, DoorIntents.HolderOf(door))) { continue; }
                var plan = Plan(door, $"關門@{Label(door)}（事故中船員打開後沒關）", Layer.Rest, 0f, Settings.Priority, true);
                DoorIntents.Want(door, new DoorIntent(DoorWant.Close, Layer.Rest, 0f, DoorWhy.Patrol, CrewOpened, now), plan);
            }
        }

        /// <summary>The patrol's plan for a close: PickBot's rules per bot, the walk, the close objective, the done and failure lines.</summary>
        private static BoardJob Plan(Door door, string label, Layer layer, float lives, float priority, bool crewOpened)
        {
            var cls = layer == Layer.Ship ? WorkClass.Ship : WorkClass.Upkeep;
            var offer = new WorkOffer(new WorkKey(WorkKind.Job, door.Item.ID), label, "Doorways", LeaseRules.ClassValue(cls), siteHull: (Inside(door) ?? door.Item.CurrentHull)?.ID ?? 0,
                cls: cls, ttl: 3f, stake: new Stake(layer, lives, layer == Layer.Ship ? 1f : 0f, Weights.Default.WorkDoor));
            return new BoardJob
            {
                Offer = offer,
                Appraise = (bot, o) => AppraiseClose(bot, door),
                Act = lease => new Actuation
                {
                    Label = "cwpdoor".ToIdentifier(),
                    Make = (l, m) => new AIObjectiveDoor(l.Bot, door, Inside(door), m,
                        stillNeeded: () => Settings.Enabled && Settings.Patrol && door.IsOpen && (InUseBy(door, l.Bot) || (crewOpened || ShouldClose(door, out _))),
                        priority: () => priority),
                    Done = l => door.IsClosed,
                },
                // 2.22.8 review (fire-doors-1): the lease holder walking up to the door is not a reason to withdraw it.
                Wanted = () => Settings.Enabled && Settings.Patrol && door.IsOpen &&
                    (crewOpened ? InUseBy(door, DoorIntents.HolderOf(door)) : ShouldClose(door, out _, DoorIntents.HolderOf(door))),
                Ended = (lease, end, why) => EndedClose(lease, door, crewOpened),
                Group = PatrolGroup,
            };
        }

        /// <summary>One bot's appraisal (PickBot's rules): a managed bot aboard with free hands, not wounded, a button it may press, the walk.</summary>
        private static Appraisal AppraiseClose(Character bot, Door door)
        {
            if (!Config.IsManagedBot(bot) || bot.AIController is not HumanAIController || !WorldState.IsAvailable(bot)) { return Appraisal.Blocked("不能派"); }
            if (bot.CurrentHull == null || !HomeScope.IsHome(bot.Submarine) || bot.LockHands || Casualty.IsWounded(bot)) { return Appraisal.Blocked("不在船上或受傷"); }
            var button = DoorControl.FindButton(door, bot, Inside(door));
            if (button == null) { return Appraisal.Blocked("找不到按得到的開關"); }
            var target = button == door.Item ? Inside(door) ?? door.Item.CurrentHull : button.CurrentHull;
            if (target == null) { return Appraisal.Blocked("開關不在船艙裡"); }
            float seconds = HullChart.Seconds(bot, target, running: false, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Appraise(bot, target.ID, Weights.Default.WorkDoor, running: false, fireWork: false, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            float risk = Risk.Combine(parts);
            if (!Risk.WithinCap(WorkClass.Upkeep, risk, 0f, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(seconds, exact, risk, parts, 0f, 0f);
        }

        /// <summary>A patrol close ended: closed (counted, the 2.20 line) or, still needed, a failure with the minute's wait.</summary>
        private static void EndedClose(BoardLease lease, Door door, bool crewOpened)
        {
            if (door?.Item == null || door.Item.Removed) { return; }
            unusedSince.Remove(door);
            if (door.IsClosed)
            {
                closed++;
                if (crewOpened) { CrewOpenedClosed++; }
                Log.Detail(LogArea.Damage, $"[CWP 艙門] {lease?.Bot?.Name ?? "?"} 關好了 {Label(door)}{(crewOpened ? "（事故中打開的）" : "")}", Color.LightGreen);
                return;
            }
            if (lease?.Objective is not AIObjectiveDoor objective || objective.Refused || objective.Failure == null) { return; }
            failed++;
            cooldown[door] = GameClock.Now + FailCooldown;
            Log.Key(LogArea.Damage, $"[CWP 艙門] {lease.Bot?.Name} 沒關成 {Label(door)}（{objective.Failure}）→ {FailCooldown:0} 秒後再看", Color.Orange);
        }
    }
}
