// 2.22.8 K6 (FIXPLAN-1218 §3.1 8S-1 <HomeFixes keepwatch>, 8S-2 <HomeFixes stationpatient>): the watch that stays put. 12-18:
// five holders in 68 s while docked under attack, and the holder parked as 「沒在做（在做 閒著）」. Vanilla's
// AIObjectiveManager.CreateAutonomousObjectives clears the bot's whole list (official v1.15.40.0 source at 0d8280eb13,
// Characters/AI/Objectives/AIObjectiveManager.cs:148-169, Objectives.Clear() at :167; ds 87294-87306; Ref R123, idea only), so the
// watch's objective went and the lease's presence (the objective alive) failed. Now, with keepwatch: the holder is present
// while aboard the main sub and within its leash whatever it does; its objective is put back the same second (and by
// PriorityRules' postfix, ARCHITECTURE 2.22.8 keep watch); while the ship is in combat, flooding or abandoning, and for a minute after a grant, no
// other bot outbids the holder; a holder whose lease is parked for a moment (absent, a reflex) still takes no station work.
// With stationpatient: while a player of ours is hurt (serious or worse) in our station, the watch's leash widens to his room,
// so the watch may go to him if the board picks it (HomeScope.KeepYielding lets the station gate through for that rescue).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The steady watch (8S-1) and its tether giving way for a hurt player in our station (8S-2).</summary>
    internal static partial class SubWatch
    {
        /// <summary>Seconds after a grant during which no other bot takes the watch over (≤ 1 change a minute).</summary>
        private const double KeepTenure = 60.0;
        /// <summary>Seconds of walk added beyond the hurt player's room when the leash widens.</summary>
        private const float YieldMargin = 10f;

        /// <summary>The widened leash is on (and for whom).</summary>
        private static ref Character yieldFor => ref Mine.yieldFor;
        /// <summary>The last grant times (for the self-check: two changes within a minute while the ship is busy).</summary>
        private static ref double lastGrantAt => ref Mine.lastGrantAt;
        private static ref double prevGrantAt => ref Mine.prevGrantAt;
        /// <summary>The bot of the last grant (review medical-7: the self-check asks whether it could still hold the watch).</summary>
        private static ref Character lastHolder => ref Mine.lastHolder;
        /// <summary>The lease the "parked as absent" line was said for (once per lease).</summary>
        private static ref BoardLease absentSaid => ref Mine.absentSaid;

        /// <summary>The watch's objectives put back after vanilla cleared them this round.</summary>
        internal static int Rebinds { get => Mine.Rebinds; private set => Mine.Rebinds = value; }

        /// <summary>The leash in force: the lease's while it is widened for a hurt player (8S-2), else <see cref="Leash"/>.</summary>
        internal static float LeashNow => current != null && current.Live && current.Leash > Leash ? current.Leash : Leash;

        /// <summary>
        /// The Keep lease's presence (KindSpec.Present): its objective alive, or (keepwatch) the holder aboard the main sub and
        /// within the leash of its post, whatever it is doing there.
        /// </summary>
        private static bool KeepPresent(BoardLease lease)
        {
            var bot = lease?.Bot;
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (bot == null || manager == null) { return false; }
            if (Executor.Alive(manager, lease.Objective) || !Fixes.HomeKeepWatch.On) { return Executor.Alive(manager, lease.Objective); }
            var sub = Submarine.MainSub;
            var site = lease.TetherHull;
            return sub != null && site != null && WorldState.IsAboard(bot, sub) && HullChart.Seconds(bot, site) <= Math.Max(Leash, lease.Leash);
        }

        /// <summary>
        /// keepwatch: the holder's watch objective is gone from its list (vanilla's CreateAutonomousObjectives cleared it) while
        /// its lease lives: a new one for the same post, bound to the lease. From <see cref="KeepTick"/> each second and from
        /// PriorityRules' CreateAutonomousObjectives postfix (ARCHITECTURE 2.22.8 keep watch), so the gap is a frame at most.
        /// </summary>
        internal static void Rebind(AIObjectiveManager manager, Character bot)
        {
            if (!Fixes.HomeKeepWatch.On || manager == null || bot == null || bot.IsDead || current == null || !current.Live || current.Bot != bot) { return; }
            if (Executor.Alive(manager, current.Objective)) { return; }
            var site = (current.Objective as AIObjectiveKeepWatch)?.Post ?? current.TetherHull;
            if (site == null || site.Removed) { return; }
            var objective = new AIObjectiveKeepWatch(bot, manager, site);
            // V1 grant: the live watch lease's objective made again and bound (keepwatch)
            manager.AddObjective(objective);
            Executor.Bind(current, objective);
            Rebinds++;
            Log.Detail(LogArea.Home, $"[CWP 母港] {bot.Name} 的留船值班被原版重排清掉了 → 接回去（{HullChart.RoomName(site)}）", Color.LightBlue);
        }

        /// <summary>
        /// keepwatch, in the Keep cost: another bot may not take the watch from a holder that can still hold it while the ship
        /// is busy (combat, flooding, abandoning) or within <see cref="KeepTenure"/> s of the grant.
        /// </summary>
        private static bool HoldsAgainst(Character bot)
        {
            if (!Fixes.HomeKeepWatch.On || current == null || !current.Live || current.Bot is not Character holder || holder == bot) { return false; }
            if (holder.IsDead || holder.Removed || holder.IsIncapacitated) { return false; }
            return ShipBusy() || GameClock.Now - current.GrantedAt < KeepTenure;
        }

        /// <summary>The ship is in combat, flooding or abandoning (the ship mode while it is live, else the old flags).</summary>
        private static bool ShipBusy() =>
            ShipMode.Live ? ShipMode.Mode is ShipModeState.Combat or ShipModeState.Flooding or ShipModeState.Abandon
                : WorldState.Holds(Cond.Combat) || WorldState.Holds(Cond.Boarded) || DamageControl.Level >= 2;

        /// <summary>
        /// A grant (from Granted): kept for the self-check line. Review medical-7: a change is only a fault when the previous
        /// holder could still hold the watch (alive, not down, not removed, no player's order: HoldsAgainst's own exceptions);
        /// a keeper killed or downed and replaced is the rule working.
        /// </summary>
        private static void NoteGrant(Character bot, double now)
        {
            prevGrantAt = lastGrantAt;
            lastGrantAt = now;
            var previous = lastHolder;
            lastHolder = bot;
            bool couldHold = previous != null && previous != bot && !previous.IsDead && !previous.Removed && !previous.IsIncapacitated &&
                (previous.AIController as HumanAIController)?.ObjectiveManager?.CurrentOrder == null;
            if (Fixes.HomeKeepWatch.On && couldHold && now - prevGrantAt < KeepTenure && ShipBusy())
            {
                Log.Problem(LogArea.Home, $"[CWP 母港] 自檢：船在戰鬥或進水，留船值班 {now - prevGrantAt:0} 秒內換了人", Color.Orange);
            }
        }

        /// <summary>
        /// Each second from <see cref="Step"/>: the objective put back, the parked holder told to the station gate, the
        /// self-check on a holder parked as absent, and the leash widened or restored for a hurt player in our station.
        /// </summary>
        private static void KeepTick(double now)
        {
            var lease = current != null && current.Live ? current : null;
            var bot = lease?.Bot;
            if (bot != null) { Rebind((bot.AIController as HumanAIController)?.ObjectiveManager, bot); }
            bool parked = Fixes.HomeKeepWatch.On && lease != null && lease.State == LeaseState.Parked &&
                (lease.Cause == Leases.ParkCause.Absent || lease.Cause == Leases.ParkCause.Reflex);
            HomeScope.KeepParked = parked ? bot : null;
            if (Fixes.HomeKeepWatch.On && lease != null && lease.State == LeaseState.Parked && lease.Cause == Leases.ParkCause.Absent && absentSaid != lease)
            {
                absentSaid = lease;
                Log.Problem(LogArea.Home, $"[CWP 母港] 自檢：留船值班的 {bot?.Name} 被當成沒在做（{lease.ParkWhy}）", Color.Orange);
            }
            YieldTick(lease);
        }

        /// <summary>
        /// 8S-2 (stationpatient): a player of ours hurt (serious, critical or down) in our station widens the watch's leash to
        /// his room (+<see cref="YieldMargin"/> s) and lets the station gate pass the watch for his rescue; restored when none is.
        /// </summary>
        private static void YieldTick(BoardLease lease)
        {
            var patient = lease != null && Fixes.HomeStationPatient.On ? HurtPlayerInStation() : null;
            var site = lease?.TetherHull;
            float reach = patient != null && site != null ? HullChart.Seconds(site, patient.CurrentHull) : float.PositiveInfinity;
            if (patient == null || float.IsInfinity(reach) || float.IsNaN(reach))
            {
                EndYield(lease);
                return;
            }
            Leases.SetTether(lease, null, Math.Max(Leash, reach + YieldMargin), "在留船值班（哨站有玩家受傷，可以去救）");
            HomeScope.KeepYielding = lease.Bot;
            if (yieldFor == patient) { return; }
            yieldFor = patient;
            Log.Key(LogArea.Home, $"[CWP 哨站] {patient.Name} 在哨站受傷：留船值班的 {lease.Bot?.Name} 可以過去救（繩長放到 {reach + YieldMargin:0} 秒）", Color.LightBlue);
        }

        /// <summary>The widened leash back to <see cref="Leash"/> (nothing when it isn't widened).</summary>
        private static void EndYield(BoardLease lease)
        {
            if (yieldFor == null && HomeScope.KeepYielding == null) { return; }
            yieldFor = null;
            HomeScope.KeepYielding = null;
            if (lease != null) { Leases.SetTether(lease, null, Leash, "在留船值班"); }
        }

        /// <summary>The player of ours in our station who is worst off by triage's rank (2.25.1; before, the first in the list), serious or worse; null: none.</summary>
        private static Character HurtPlayerInStation()
        {
            var station = HomeScope.Station;
            if (station == null) { return null; }
            Character worst = null;
            double worstRank = double.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Patients.IsPlayerPatient(c) || !Patients.IsCrew(c) || c.CurrentHull?.Submarine != station) { continue; }
                if (!c.IsIncapacitated && !Triage.Serious(c) && !Triage.Critical(c)) { continue; }
                double rank = Triage.Rank(c);
                if (worst == null || rank < worstRank) { (worst, worstRank) = (c, rank); }
            }
            return worst;
        }

        /// <summary>Round start: the keep state (with <see cref="Reset"/>).</summary>
        private static void ResetKeep()
        {
            yieldFor = null;
            absentSaid = null;
            lastGrantAt = prevGrantAt = double.NegativeInfinity;
            lastHolder = null;
            Rebinds = 0;
        }
    }
}
