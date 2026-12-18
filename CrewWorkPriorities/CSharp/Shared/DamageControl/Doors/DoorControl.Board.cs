// 2.22.8 K2 (SPEC-2.22.8 §3.2, §3.4, D-8.6). The flood and fire rules on the board: with DoorIntents.BoardDecides each rule
// keeps its own conditions for whether a door should be shut (DoorControl.cs, DoorControl.FireDoors.cs, unchanged) and only
// states the want: Close, Ship (the flood rule: Life when the dry side holds someone who cannot leave unaided), lives
// FloodSpreadShare × the people on the dry side + DeviceLives, the clock of what the door keeps back; with the plan the
// board's DoorJob grant carries out (the appraisal of Candidates' rules per bot: home, the station gate, a button, the walk
// and its risk within the Ship cap; the fire rule's way around the compartment and a button clear of the flames). A board
// close is logged and counted as the rule's own (Shut, LogShut); a reopening reads DoorTouch's real source (5 s / 45 s).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K2): DoorControl's flood and fire doors as door intents.</summary>
    internal static partial class DoorControl
    {
        /// <summary>The report group of the door jobs.</summary>
        private const string BoardGroup = "關門";

        /// <summary>The board's live door leases granted from these rules, by door (Assigned reads it).</summary>
        private static readonly Dictionary<Door, BoardLease> boardLeases = new Dictionary<Door, BoardLease>();

        /// <summary>Forgets the board's leases (round start).</summary>
        private static void ResetBoard() => boardLeases.Clear();

        /// <summary>The flood rule's want for <paramref name="door"/> (between <paramref name="wet"/> and <paramref name="dry"/>).</summary>
        private static void WantFloodClose(Door door, Hull wet, Hull dry, double now)
        {
            int people = 0, unable = 0;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsHuman || c.CurrentHull != dry) { continue; }
                people++;
                if (c.IsIncapacitated) { unable++; }
            }
            var w = Weights.Default;
            float lives = unable > 0 ? unable : w.FloodSpreadShare * people + w.DeviceLives;
            var layer = unable > 0 ? Layer.Life : Layer.Ship;
            float clock = System.Math.Min(DamageControl.PoolSeconds(wet), DamageControl.PoolSeconds(dry));
            bool real = Fixes.RealClocks.On;
            var offer = new WorkOffer(new WorkKey(WorkKind.Job, door.Item.ID), $"關門@{Doorways.Label(door)}", "DoorControl", LeaseRules.ClassValue(WorkClass.Ship),
                clock: real ? (float.IsNaN(clock) ? float.PositiveInfinity : clock) : ClaimClock, siteHull: dry.ID, cls: WorkClass.Ship, ttl: 3f, floor: real,
                stake: new Stake(layer, lives, 1f, w.WorkDoor));
            var plan = new BoardJob
            {
                Offer = offer,
                Appraise = (bot, o) => Appraise(bot, door, dry, wet, null, null),
                Act = lease => ActClose(lease, door, dry, wet, null, null),
                Wanted = () => door.IsOpen && NeedsClosing(door, out _, out _) && !PlayerInDoorway(door),
                Ended = (lease, end, why) => EndedClose(lease, door, ShutReason.Flood, dry),
                Group = BoardGroup,
            };
            DoorIntents.Want(door, new DoorIntent(DoorWant.Close, layer, lives, DoorWhy.Flood, wet.ID, now), plan);
        }

        /// <summary>
        /// The fire rule's want for <paramref name="door"/> on the boundary of <paramref name="compartment"/> (the burning
        /// <paramref name="room"/>'s), pressed from <paramref name="outside"/> with a button not in <paramref name="inFlames"/>.
        /// </summary>
        private static void WantFireClose(Door door, Hull room, HashSet<Hull> compartment, Hull inside, Hull outside, List<Item> inFlames, double now)
        {
            int people = 0;
            foreach (var c in Character.CharacterList)
            {
                if (c != null && !c.Removed && !c.IsDead && c.IsHuman && c.CurrentHull == outside) { people++; }
            }
            var w = Weights.Default;
            float lives = w.FloodSpreadShare * people + w.DeviceLives;
            bool real = Fixes.RealClocks.On;
            var offer = new WorkOffer(new WorkKey(WorkKind.Job, door.Item.ID), $"關門隔火@{Doorways.Label(door)}", "DoorControl", LeaseRules.ClassValue(WorkClass.Ship),
                clock: real ? FireFighting.ClockFor(room) : ClaimClock, siteHull: outside?.ID ?? 0, cls: WorkClass.Ship, ttl: 3f, floor: real,
                stake: new Stake(Layer.Ship, lives, 1f, w.WorkDoor));
            var plan = new BoardJob
            {
                Offer = offer,
                Appraise = (bot, o) => Appraise(bot, door, outside, inside, compartment, inFlames),
                Act = lease => ActClose(lease, door, outside, room, compartment, inFlames),
                Wanted = () => door.IsOpen && FireSafety.Containing(room) && !PlayerInDoorway(door) && !FireFighting.TeamPathThrough(door),
                // 2.22.8 review (fire-doors-3): the outside hull is logged as the legacy FireOutside did, so recovery.door.fire names the burned side.
                Ended = (lease, end, why) => EndedClose(lease, door, ShutReason.Fire, outside),
                Group = BoardGroup,
            };
            DoorIntents.Want(door, new DoorIntent(DoorWant.Close, Layer.Ship, lives, DoorWhy.Fire, room.ID, now), plan);
        }

        /// <summary>
        /// One bot's appraisal of a flood or fire close (Candidates' rules per bot): a managed, available bot at home that the
        /// station gate lets work there (life-critical when people are by <paramref name="critical"/>, the flooding or burning side), a button it may press (the fire rule: clear of the flames, reached without crossing the
        /// compartment; the bot not in it nor exposed nor escaping), the walk at running speed and its risk within the Ship cap.
        /// </summary>
        private static Appraisal Appraise(Character bot, Door door, Hull side, Hull critical, HashSet<Hull> compartment, List<Item> inFlames)
        {
            if (!bot.IsBot || !WorldState.IsAvailable(bot) || bot.AIController is not HumanAIController || !Config.IsManagedBot(bot) || Config.GetProfile(bot) == null) { return Appraisal.Blocked("不能派"); }
            if (bot.CurrentHull == null || !HomeScope.IsAtHome(bot)) { return Appraisal.Blocked("不在船上"); }
            if (!HomeScope.MayWorkAt(bot, door.Item.Submarine, HomeWork.Door, DamageControl.StationCritical(critical))) { return Appraisal.Blocked("站上的門不歸他"); }
            if (compartment != null && (compartment.Contains(bot.CurrentHull) || FireSafety.Exposed(bot) || FireSafety.Escaping(bot))) { return Appraisal.Blocked("在火場裡"); }
            var button = FindButton(door, bot, side, inFlames);
            if (button == null) { return Appraisal.Blocked("找不到按得到的開關"); }
            var target = button == door.Item ? side : button.CurrentHull;
            if (target == null) { return Appraisal.Blocked("開關不在船艙裡"); }
            if (compartment != null && !FireSafety.WayAround(bot, target, compartment)) { return Appraisal.Blocked("要穿過火場才到得了開關"); }
            float seconds = HullChart.Seconds(bot, target, running: true, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Appraise(bot, target.ID, Weights.Default.WorkDoor, running: true, fireWork: false, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            float risk = Risk.Combine(parts);
            float lives = Weights.Default.FloodSpreadShare + Weights.Default.DeviceLives;
            if (!Risk.WithinCap(WorkClass.Ship, risk, lives, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(seconds, exact, risk, parts, 0f, 0f);
        }

        /// <summary>
        /// A grant: the button for this bot, the close objective (the fire rule's: kept while the fire is contained, the button
        /// clear of the flames), stopped every second when someone's way out of a flooding compartment now crosses the door.
        /// </summary>
        private static Actuation ActClose(BoardLease lease, Door door, Hull side, Hull room, HashSet<Hull> compartment, List<Item> inFlames)
        {
            var bot = lease.Bot;
            if (bot == null || !door.IsOpen) { return null; }
            var button = FindButton(door, bot, side, inFlames);
            if (button == null) { return null; }
            boardLeases[door] = lease;
            bool fire = compartment != null;
            return new Actuation
            {
                Label = "cwpdoor".ToIdentifier(),
                Make = (l, m) => fire
                    ? new AIObjectiveDoor(l.Bot, door, side, m, stillNeeded: () => FireSafety.Containing(room) && door.IsOpen, priority: () => Priority, button: button, fire: true)
                    : new AIObjectiveDoor(l.Bot, door, side, m),
                Done = l => door.IsClosed,
                Abort = l => PressureDoors.HoldsOpen(door) ? $"{PressureDoors.HolderOf(door)} 要從這裡經過"
                    : !fire && PressureDoors.Occupied(door) ? "還有人在淹水的那一區" : null,
            };
        }

        /// <summary>
        /// A board close ended: a shut door is the rule's own (kept for the reopen rule, logged for recovery); a real failure
        /// keeps the door from being given out for a minute as in 2.20.7 (not a refusal, nor a button only across: those are
        /// the bot's failure memory), and a lost way to the button is counted.
        /// </summary>
        private static void EndedClose(BoardLease lease, Door door, ShutReason reason, Hull dry)
        {
            if (boardLeases.TryGetValue(door, out var held) && held == lease) { boardLeases.Remove(door); }
            if (door?.Item == null || door.Item.Removed) { return; }
            double now = Timing.TotalTime;
            if (door.IsClosed)
            {
                Shut(door);
                LogShut(door, reason, dry, now);
                return;
            }
            if (lease?.Objective is not AIObjectiveDoor objective || objective.Failure == null || objective.Refused || objective.OtherSide) { return; }
            if (objective.Failure.StartsWith("走不到", System.StringComparison.Ordinal)) { Unreached++; }
            cooldown[door] = now + FailCooldown;
            Log.Key(LogArea.Damage, $"[CWP] {lease.Bot?.Name} 沒關上 {Doorways.Label(door)}：{objective.Failure}（{FailCooldown:0} 秒內不再派）", Color.Orange);
        }

        /// <summary>
        /// 2.22.8 (K2, §3.4, D-8.6): a door the crew shut is open again, read by who really opened it (DoorTouch): a bot or an
        /// automation → shut again after DoorRules.BotHold (5 s); a player or nobody known → left DoorRules.PlayerHold (45 s).
        /// Returns the wait; the shut bookkeeping is let go. A bot's reopening of a fire door is a detail line under 火場.
        /// </summary>
        private static double ReopenedByTouch(Door door, double now)
        {
            shutBy.Remove(door);
            shutPath.Remove(door);
            shutSide.Remove(door);
            pressureShut.Remove(door);
            DoorTouch.Last(door, out var source, out double at);
            var who = DoorTouch.LastUser(door);
            double hold = source is DoorSource.Bot or DoorSource.Automation ? DoorRules.BotHold : DoorRules.PlayerHold;
            Log.Detail(LogArea.Damage, $"[CWP 門] {Doorways.Label(door)} 關上後被打開：來源 {DoorTouch.Words(source)}{(who != null ? " " + who.Name : "")} → {hold:0} 秒後可再關", Color.LightBlue);
            return hold;
        }
    }
}
