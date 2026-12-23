// 2.23.0 K2 (SPEC-2.23.0 §2): a fight the crew can't win. Everyone of ours in the station walks aboard and whoever is down is
// dragged along: pinned and open board jobs (the board's own free test, a player's order wins), carried out by what exists:
// the departure recall's walk (AIObjectiveGoAboard) and the stretcher's room mode (AIObjectiveToBed). The sub never undocks.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The station's defence: withdrawing to the sub.</summary>
    internal static partial class StationDefence
    {
        /// <summary>The fight looks lost this long before the crew gives the station up (s) (APPROX A-23.23).</summary>
        private const double LostFor = 5.0;
        /// <summary>It looks winnable again this long before the crew goes back (s) (APPROX A-23.23).</summary>
        private const double WinnableFor = 10.0;
        /// <summary>Seconds of work on site of carrying someone (the stake's d; as the damage duties' WorkDuty).</summary>
        private const float CarrySeconds = 20f;
        /// <summary>The report group of the jobs.</summary>
        private const string Group = "守站撤離";

        /// <summary>The crew has given the station up and goes aboard.</summary>
        internal static bool Withdrawing { get => Mine.Withdrawing; private set => Mine.Withdrawing = value; }
        /// <summary>Since when the fight has looked otherwise than <see cref="Withdrawing"/> says (NaN: it doesn't).</summary>
        private static ref double otherwiseSince => ref Mine.otherwiseSince;
        /// <summary>The walks aboard by bot, and the carries by patient, each built once per withdrawal.</summary>
        private static Dictionary<Character, BoardJob> walks => Mine.walks;
        private static Dictionary<Character, BoardJob> carries => Mine.carries;

        /// <summary>The withdrawal is over (or never was): its jobs end by their own Wanted.</summary>
        private static void EndWithdrawal()
        {
            Withdrawing = false;
            otherwiseSince = double.NaN;
            walks.Clear();
            carries.Clear();
        }

        /// <summary>Once a second: gives the station up when the fight has looked lost for <see cref="LostFor"/> s, takes it back when it is winnable again.</summary>
        private static void StepWithdrawal(double now)
        {
            if (State != StationDefenceState.Defend || !AtHome)
            {
                if (Withdrawing) { EndWithdrawal(); }
                otherwiseSince = double.NaN;
                return;
            }
            // Never while a player of ours is in there on his feet: he is not left alone, and whoever left comes back.
            if (playerThere)
            {
                if (Withdrawing)
                {
                    EndWithdrawal();
                    Journal.Note(Tag, "有玩家在哨站裡 → 不撤，回去一起守", always: true);
                }
                otherwiseSince = double.NaN;
                return;
            }
            // No known intruder: nothing to withdraw from.
            bool lost = intruders.Count > 0 && !CanHold(now);
            if (lost == Withdrawing)
            {
                otherwiseSince = double.NaN;
                return;
            }
            if (double.IsNaN(otherwiseSince)) { otherwiseSince = now; }
            // R20 hold: the fight must look lost (or winnable again) this long
            if (now - otherwiseSince < (Withdrawing ? WinnableFor : LostFor)) { return; }
            if (Withdrawing)
            {
                EndWithdrawal();
                Journal.Note(Tag, $"又打得過了（敵人約 {units:0.#} 人份，能打的 {fighters.Count} 人）→ 回哨站守", always: true);
                return;
            }
            otherwiseSince = double.NaN;
            Withdrawing = true;
            SayWithdraw();
        }

        /// <summary>
        /// Once a second (BoardJobs.Sources, App wires it): while withdrawing, a pinned walk aboard for each of our bots in the
        /// station and one carry for each of the crew who is down there and nobody holds. A bot on a life's work finishes it, and
        /// the fighters stay until nobody of the crew is down there any more.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!Withdrawing || !BoardJobs.On) { return; }
            foreach (var bot in Roster.Bots)
            {
                if (HomeScope.InStation(bot) && !(Leases.Of(bot) is BoardLease held && held.Class == WorkClass.Life && !IsWalk(held)) && WalkFor(bot) is BoardJob walk) { BoardJobs.Publish(walk); }
            }
            foreach (var c in Character.CharacterList)
            {
                if (Down(c) && CarryFor(c) is BoardJob carry) { BoardJobs.Publish(carry); }
            }
        }

        /// <summary>The lease is a walk aboard.</summary>
        private static bool IsWalk(BoardLease lease) => lease.Kind == WorkKind.Job && lease.Key.Sub == (int)ErrandSource.StationRetreat;

        /// <summary>
        /// The bot is out of the lost fight: it carries someone aboard; or it doesn't cover the downed and is aboard or walks
        /// there. Anyone else (no way out for it, or covering the carry) goes on fighting.
        /// </summary>
        private static bool Leaving(Character bot) =>
            Carries(bot) || (!Covers(bot) && (WorldState.IsAboard(bot, Submarine.MainSub) || (Leases.Of(bot) is BoardLease lease && IsWalk(lease))));

        /// <summary>The bot holds the job of carrying someone out of the lost station (also asked by RescueFight: it doesn't stop to fight).</summary>
        internal static bool Carries(Character bot) =>
            Leases.Of(bot) is BoardLease lease && lease.Kind == WorkKind.Job && lease.Key.Sub == (int)ErrandSource.StationWounded;

        /// <summary>Stays to cover the downed until they are out: a fighter with a weapon. Unarmed it can't, so it leaves.</summary>
        private static bool Covers(Character bot) => crewDown && fighters.Contains(bot) && RescueFight.Armed(bot);

        /// <summary>Why a bot isn't sent aboard: it would run through the enemy (it fights where it is instead).</summary>
        private const string EnemyOnTheWay = "回船的路上有敵人";

        /// <summary>
        /// An intruder stands in a room on the bot's way aboard (vanilla's own cached route; not known yet: false, asked again next
        /// second). The board's risk term counts a room with hostiles once, however many they are, so it alone would send it through.
        /// </summary>
        private static bool CutOff(Character bot, Hull room)
        {
            var route = PathCache.Find(bot, room.ID, running: true, out _, out _);
            if (route == null || route.Unreachable) { return false; }
            foreach (int id in route.Hulls)
            {
                if (Leases.HullOf(id) is Hull hull && hull != bot.CurrentHull && Occupied(hull)) { return true; }
            }
            return false;
        }

        /// <summary>Of the crew, down, and still in the station.</summary>
        private static bool Down(Character c) =>
            c != null && !c.Removed && !c.IsDead && c.IsHuman && Sides.IsCrew(c) && c.IsIncapacitated && HomeScope.InStation(c);

        /// <summary>The bot's walk aboard, built once per withdrawal (null: no room aboard to walk to).</summary>
        private static BoardJob WalkFor(Character c)
        {
            if (walks.TryGetValue(c, out var job)) { return job; }
            var room = RoomAboard(c);
            if (room == null) { return null; }
            Func<Character, float> rank = bot => Math.Min(Config.TopPriority + 0.2f, AIObjectiveManager.LowestOrderPriority - 0.25f);
            // Its own life is at stake: a Life offer, so the way out may cost the risk a rescue may (the Upkeep cap left it standing there).
            // Half a life: walking out alone never wins over carrying someone out (a whole one).
            var stake = new Stake(Layer.Life, 0.5f, Weights.Default.LifeQ, 0f);
            Func<bool> on = () => Withdrawing && HomeScope.InStation(c) && !Covers(c);
            job = BoardJobs.Pinned(new BoardJob
            {
                Offer = new WorkOffer(new WorkKey(WorkKind.Job, c.ID, (int)ErrandSource.StationRetreat), "撤回船上", "StationDefence", LeaseRules.ClassValue(WorkClass.Life),
                    siteHull: room.ID, cls: WorkClass.Life, needs: WorkNeeds.Far, ttl: 3f, stake: stake),
                Appraise = (bot, o) => bot != c ? Appraisal.Blocked("叫的是別人") : CutOff(bot, room) ? Appraisal.Blocked(EnemyOnTheWay) : Walk(bot, room, WorkClass.Life, 1f, 0f),
                Act = lease => new Actuation { Make = (l, m) => new AIObjectiveGoAboard(l.Bot, m, room, () => Withdrawing, rank), Abort = l => !Withdrawing ? "不撤了" : CutOff(l.Bot, room) ? EnemyOnTheWay : null },
                Wanted = on,
                Priority = () => rank(c),
                Group = Group,
            }, c);
            walks[c] = job;
            return job;
        }

        /// <summary>The carry of someone down in the station to a room aboard, built once per withdrawal (null: no such room).</summary>
        private static BoardJob CarryFor(Character patient)
        {
            if (carries.TryGetValue(patient, out var job)) { return job; }
            var room = RoomAboard(patient);
            if (room == null) { return null; }
            var stake = new Stake(Layer.Life, 1f, Weights.Default.LifeQ, CarrySeconds);
            var needs = WorkNeeds.BothHands | WorkNeeds.Far | (PlayerWatch.IsHuman(patient) ? WorkNeeds.ForPlayer : WorkNeeds.None);
            job = new BoardJob
            {
                Offer = new WorkOffer(new WorkKey(WorkKind.Job, patient.ID, (int)ErrandSource.StationWounded), $"撤離傷患 {patient.Name}", "StationDefence", LeaseRules.ClassValue(WorkClass.Life),
                    siteHull: patient.CurrentHull?.ID ?? 0, cls: WorkClass.Life, needs: needs, ttl: 3f, stake: stake),
                Appraise = (bot, o) => bot == patient ? Appraisal.Blocked("是他自己") : patient.SelectedBy != null && patient.SelectedBy != bot ? Appraisal.Blocked($"{patient.SelectedBy.Name} 已經抓著他") :
                    Walk(bot, patient.CurrentHull, WorkClass.Life, 1f, CarrySeconds),
                Act = lease => new Actuation
                {
                    Make = (l, m) => new AIObjectiveToBed(l.Bot, m, patient, room, Teamwork.StretcherPriority),
                    Done = l => WorldState.IsAboard(patient, Submarine.MainSub),
                },
                Wanted = () => Withdrawing && Down(patient),
                Group = Group,
            };
            carries[patient] = job;
            return job;
        }

        /// <summary>A dry, unburnt room of the sub to come in by, nearest the dock (the recall's own choice).</summary>
        private static Hull RoomAboard(Character c) =>
            Haul.EntryHull(c.WorldPosition, h => !h.IsWetRoom && h.WaterPercentage < 30f && h.FireSources.Count == 0) ?? Haul.EntryHull(c.WorldPosition);

        /// <summary>The run to a room and its risk within the class's cap for <paramref name="lives"/> at stake.</summary>
        private static Appraisal Walk(Character bot, Hull to, WorkClass cls, float lives, float work)
        {
            if (bot == null || to == null || !HomeScope.IsAtHome(bot)) { return Appraisal.Blocked("不在家裡"); }
            float seconds = HullChart.Seconds(bot, to, running: true, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Appraise(bot, to.ID, work, running: true, fireWork: false, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            float risk = Risk.Combine(parts);
            return Risk.WithinCap(cls, risk, lives, Weights.Default, out string why) ? new Appraisal(seconds, exact, risk, parts, 0f, 0f) : Appraisal.Blocked(why ?? "太危險");
        }
    }
}
