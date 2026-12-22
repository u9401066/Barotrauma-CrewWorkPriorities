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
        /// <summary>The board's source numbers (WorkKind.Job's Sub) of the walk aboard and of carrying someone who is down; not in ErrandSource (RosterSweep.Errands.cs is at its line limit).</summary>
        internal const int RetreatSource = 52, WoundedSource = 53;
        /// <summary>The fight looks lost this long before the crew gives the station up (s) (APPROX A-23.23).</summary>
        private const double LostFor = 5.0;
        /// <summary>It looks winnable again this long before the crew goes back (s) (APPROX A-23.23).</summary>
        private const double WinnableFor = 10.0;
        /// <summary>Seconds of work on site of carrying someone (the stake's d; as the damage duties' WorkDuty).</summary>
        private const float CarrySeconds = 20f;
        /// <summary>The report group of the jobs.</summary>
        private const string Group = "守站撤離";

        /// <summary>The crew has given the station up and goes aboard.</summary>
        internal static bool Withdrawing { get; private set; }
        /// <summary>Since when the fight has looked otherwise than <see cref="Withdrawing"/> says (NaN: it doesn't).</summary>
        private static double otherwiseSince = double.NaN;
        /// <summary>The walks aboard by bot, and the carries by patient, each built once per withdrawal.</summary>
        private static readonly Dictionary<Character, BoardJob> walks = new Dictionary<Character, BoardJob>(), carries = new Dictionary<Character, BoardJob>();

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
            if (CanHold(now) != Withdrawing)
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
        /// station and one carry for each of the crew who is down there and nobody holds. A bot on a life's work finishes it.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!Withdrawing || !BoardJobs.On) { return; }
            foreach (var bot in Roster.Bots)
            {
                if (HomeScope.InStation(bot) && Leases.Of(bot)?.Class != WorkClass.Life && WalkFor(bot) is BoardJob walk) { BoardJobs.Publish(walk); }
            }
            foreach (var c in Character.CharacterList)
            {
                if (Down(c) && CarryFor(c) is BoardJob carry) { BoardJobs.Publish(carry); }
            }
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
            Func<bool> on = () => Withdrawing && HomeScope.InStation(c);
            job = BoardJobs.Pinned(new BoardJob
            {
                Offer = BoardJobs.ChoreOffer(c.ID, RetreatSource, "撤回船上", "StationDefence", rank(c), WorkClass.Support, room, needs: WorkNeeds.Far),
                Appraise = (bot, o) => bot == c ? Walk(bot, room, WorkClass.Life, 1f, 0f) : Appraisal.Blocked("叫的是別人"),
                Act = lease => new Actuation { Make = (l, m) => new AIObjectiveGoAboard(l.Bot, m, room, () => Withdrawing, rank), Abort = l => Withdrawing ? null : "不撤了" },
                Wanted = on,
                Priority = () => rank(c),
                Group = Group,
                // As the recall's: a wounded bot walks aboard too, that is its way to care.
                Need = offer => { var need = FreeNeed.For(offer); return new FreeNeed(need.Kind, need.Class, need.BusyAbove, need.Site, need.Flags, need.Claims & ~FreeClaims.Unfit); },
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
                Offer = new WorkOffer(new WorkKey(WorkKind.Job, patient.ID, WoundedSource), $"撤離傷患 {patient.Name}", "StationDefence", LeaseRules.ClassValue(WorkClass.Life),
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
