// Once a second, as vanilla's own bots re-sort their objectives (HumanAIController SortTimer = 1 s; idea only, Ref R47).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Per-second cache of situation flags and of which tasks the available crew already covers.</summary>
    internal static partial class WorldState
    {
        private const double RefreshInterval = 1.0;
        /// <summary>Keep the boarding alert up briefly after the last intruder is gone (they hop between hulls).</summary>
        private const double BoardedHoldTime = 10.0;
        /// <summary>Combat lasts this long after the last trigger, so combat/peace tasks don't flip-flop.</summary>
        private const double CombatHoldTime = 30.0;
        /// <summary>"Combat over" is logged only after this long without a trigger (one entry/exit line per fight).</summary>
        private const double CombatQuietLog = 45.0;
        private static ref double nextRefresh => ref Mine.nextRefresh;
        private static ref double lastIntruderTime => ref Mine.lastIntruderTime;
        private static ref double lastCombatTime => ref Mine.lastCombatTime;
        private static ref double fightStart => ref Mine.fightStart;
        private static ref double undockedSince => ref Mine.undockedSince;

        /// <summary>Hostiles aboard, hostiles near the sub with a turret in use, or crew outside seeing hostiles.</summary>
        public static bool InCombat { get => Mine.InCombat; private set => Mine.InCombat = value; }
        public static bool Docked { get => Mine.Docked; private set => Mine.Docked = value; }
        /// <summary>The crew's main sub (null: none, in an editor or a mission without one).</summary>
        private static Submarine MainSub => Submarine.MainSub;
        /// <summary>When this round started (when the crew got its new state; 0: before CWP was loaded).</summary>
        public static double RoundStart => Mine.RoundStart;
        /// <summary>
        /// CWP was loaded into a round that already runs (a reload): its start is long past, not now. Otherwise the crew would give the
        /// check before departure in the middle of the voyage (<see cref="Departure"/>'s first five minutes).
        /// </summary>
        internal static void JoinedRound() => Mine.RoundStart = 0;

        /// <summary>Seconds since the main sub left the dock (or since the round started undocked); 0 while docked.</summary>
        public static double UndockedFor => Docked || double.IsNaN(undockedSince) ? 0 : GameClock.Now - undockedSince;
        public static bool AtOutpost { get => Mine.AtOutpost; private set => Mine.AtOutpost = value; }
        /// <summary>Docked and joined to our own station (<see cref="HomeScope.Joined"/>): the profile condition when="home".</summary>
        public static bool AtHome { get => Mine.AtHome; private set => Mine.AtHome = value; }
        /// <summary>Hostiles are inside our sub (or a sub docked to it).</summary>
        public static bool Boarded { get => Mine.Boarded; private set => Mine.Boarded = value; }
        public static double LastBoardedTime { get => Mine.LastBoardedTime; private set => Mine.LastBoardedTime = value; }

        private static List<Character> intruders => Mine.intruders;
        public static IReadOnlyList<Character> Intruders => intruders;
        private static List<Character> availableMedics => Mine.availableMedics;
        internal static List<Character> caregivers => Mine.caregivers;

        public static IReadOnlyList<Character> AvailableMedics => availableMedics;
        /// <summary>With no medic available: the first-aider with the best medical skill stands in as the medic.</summary>
        public static Character ActingMedic { get => Mine.ActingMedic; private set => Mine.ActingMedic = value; }

        /// <summary>
        /// After every refresh: what else is worked out once a second from the new situation (damage control, the fire
        /// teams). Set in App/Wiring.cs.
        /// </summary>
        internal static Action Refreshed;

        /// <summary>
        /// 2.22.2 (K1, SPEC §3.1 M1): the world chain's own perf slots. The feature that happens to ask first is no longer
        /// charged for the second's situation ("每秒世界：情勢") or for what follows it ("每秒世界：連鎖", Refreshed).
        /// </summary>
        internal static readonly Perf.Slot PerfCompute = Perf.Own("每秒世界：情勢"), PerfChain = Perf.Own("每秒世界：連鎖");

        /// <summary>
        /// Once a second (or forced): the situation, then <see cref="Refreshed"/>; each half timed in its own slot. 2.22.4 (K1,
        /// §3.6): while the frame driver runs the chain as phases (a frame within 2 s; 2.22.9: slicer retired, always) this
        /// returns at once; otherwise this is the 2.22.3 lazy chain, and a run is counted (the driver should have run it). A forced refresh (cwp_status, cwp_catalog) runs the chain as before.
        /// </summary>
        public static void Refresh(bool force = false)
        {
            if (!force && FrameDriver.Alive) { return; }
            if (!force && GameClock.Now < nextRefresh) { return; }
            nextRefresh = GameClock.Now + RefreshInterval;
            // 2.22.4 (K1, §3.6, A13/A17): every lazy run is counted (the round's 退回舊路) with its problem line.
            if (!force) { FrameDriver.NoteLazy(); }
            long started = Perf.Begin();
            try { Compute(); }
            finally { Perf.End(PerfCompute, started); }
            started = Perf.Begin();
            try { Refreshed?.Invoke(); }
            finally { Perf.End(PerfChain, started); }
        }

        /// <summary>
        /// 2.22.4 (SPEC-2.22.4 §3.6 phase 1, 情勢): the situation alone, timed in its slot, run by the frame driver (Wiring's
        /// phase table) while it is alive; the lazy <see cref="Refresh"/> runs it otherwise.
        /// </summary>
        internal static void Situation()
        {
            long started = Perf.Begin();
            try { Compute(); }
            finally { Perf.End(PerfCompute, started); }
        }

        /// <summary>The body of the refresh before <see cref="Refreshed"/>: docking, the home scope, threats, cover, the acting medic.</summary>
        private static void Compute()
        {

            var mainSub = MainSub;
            Docked = mainSub != null && mainSub.DockedTo.Any();
            if (Docked) { undockedSince = double.PositiveInfinity; }
            else if (double.IsNaN(undockedSince) || double.IsPositiveInfinity(undockedSince)) { undockedSince = GameClock.Now; }
            AtOutpost = Level.IsLoadedFriendlyOutpost;
            // The home scope first: what follows (and every reader after this second) asks it.
            HomeScope.Refresh(mainSub, GameClock.Now);
            AtHome = Docked && HomeScope.Joined;
            Awareness.Refresh();
            // Who is in which room of home and how much air it has (data only, whatever awareness knows).
            Awareness.RefreshAir();
            // Who may work in the station: the sub watch, the station's workers, the sub's own open work (nothing without a station).
            HomeScope.RefreshStaffing(mainSub);

            intruders.Clear();
            string combat = null;
            if (mainSub != null)
            {
                var threats = Character.CharacterList.Where(c => IsThreat(c, mainSub)).ToList();
                // Boarded only once someone aboard saw, heard or was told about them. In our station only while it is home
                // (IsThreat): one walk from the sub.
                intruders.AddRange(threats.Where(c => (IsAboard(c, mainSub) || HomeScope.InStation(c)) && Awareness.Known(Awareness.Kind.Intruder, c)));
                // 2.26.2: docked at home, a creature that stays outside calls no fight (HomeScope.IgnoredOutside).
                threats.RemoveAll(HomeScope.IgnoredOutside);
                if (intruders.Count > 0) { combat = $"敵人登艦（{intruders[0].DisplayName}）"; }
                else if (threats.Count > 0 && TurretInUse(threats)) { combat = $"敵人接近（{threats[0].DisplayName}）且砲塔使用中"; }
                else if (OutsideSpotter(mainSub) is Character spotter) { combat = $"{spotter.Name} 在船外發現敵人"; }
            }
            HomeScope.SetStationIntruders(StationOwnIntruders());
            if (intruders.Count > 0) { lastIntruderTime = GameClock.Now; }
            Boarded = GameClock.Now - lastIntruderTime < BoardedHoldTime;
            if (Boarded) { LastBoardedTime = GameClock.Now; }
            if (combat != null) { lastCombatTime = GameClock.Now; }
            InCombat = GameClock.Now - lastCombatTime < CombatHoldTime;
            if (Config.IsAuthority)
            {
                if (combat != null && double.IsNaN(fightStart))
                {
                    fightStart = GameClock.Now;
                    Log.Key(LogArea.Other, $"[CWP] 進入戰鬥：{combat}", Color.LightBlue);
                }
                else if (!double.IsNaN(fightStart) && GameClock.Now - lastCombatTime >= CombatQuietLog)
                {
                    Log.Key(LogArea.Other, $"[CWP] 戰鬥結束（歷時 {lastCombatTime - fightStart:0} 秒）", Color.LightGreen);
                    fightStart = double.NaN;
                }
            }

            coveredAll.Clear();
            coveredSome.Clear();
            coveredKeys.Clear();
            coveredNow.Clear();
            availableMedics.Clear();
            caregivers.Clear();
            Character acting = null;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                // First aid, fire fighting and dragging need both hands (vanilla 1.15 refuses them with one).
                if (c.IsMedic) { if (HasHands(c, both: true)) { availableMedics.Add(c); } }
                else if (Config.IsManagedBot(c) && Config.GetProfile(c)?.FirstAid == true && HasHands(c, both: true) &&
                    (acting == null || c.GetSkillLevel(Tags.MedicalSkill) > acting.GetSkillLevel(Tags.MedicalSkill)))
                {
                    acting = c;
                }

                bool repairs = MayRepairNow(c, ai.ObjectiveManager);
                foreach (var order in ai.ObjectiveManager.CurrentOrders)
                {
                    if (order != null) { Cover(order.Identifier, order.Option, repairs); }
                }

                var profile = Config.GetProfile(c);
                if (profile != null)
                {
                    // Fallback entries never count, otherwise a bot covering a gap would hide the gap.
                    foreach (var task in profile.Tasks)
                    {
                        if (Holds(task.When)) { Cover(task.Order, task.Option, repairs); }
                    }
                }
                else if (c.Info?.Job?.Prefab != null)
                {
                    foreach (var auto in c.Info.Job.Prefab.AutonomousObjectives)
                    {
                        Cover(auto.Identifier, auto.Option, repairs);
                    }
                }
            }
            var previous = ActingMedic;
            ActingMedic = availableMedics.Count == 0 ? acting : null;
            caregivers.AddRange(availableMedics);
            if (ActingMedic != null) { caregivers.Add(ActingMedic); }
            if (ActingMedic != previous && ActingMedic != null)
            {
                Log.Key(LogArea.Other, $"[CWP] 沒有可行動的醫師，由 {ActingMedic.Name}（醫療 {ActingMedic.GetSkillLevel(Tags.MedicalSkill):0}）代理醫師", Color.LightGreen);
            }
        }

        public static bool IsCaregiver(Character c) => c != null && (c.IsMedic || c == ActingMedic);

        /// <summary>
        /// A crew member who can actually work right now, wherever they are (<see cref="IsAvailable"/> without its "on or
        /// docked to the main sub": what looks after our own outpost while the sub is away asks this, for the bots left there).
        /// </summary>
        public static bool IsAble(Character c) =>
            // 1.15: a hand can be lost alive; with none left (or cuffed) nothing can be done.
            // 2.25.1: a player whose client left is stunned where he stands: no hand to count on.
            c != null && !c.Removed && !c.IsDead && c.OnOurTeam() && !c.IsUnconscious && !c.IsIncapacitated && !c.BothHandsDisabled && !Compat.Disconnected(c);

        /// <summary>
        /// Vanilla 1.15's hand rule for objectives: ones needing both hands (first aid, leaks, fires, carrying) refuse a
        /// character cuffed or missing a hand; one-hand ones (repairs, fetching, operating) only refuse one with none left.
        /// </summary>
        public static bool HasHands(Character c, bool both) =>
            c != null && (!c.HasHandsOriginally || (both ? !c.LockHands && c.HasBothHands : !c.BothHandsDisabled));

        /// <summary>A crew member who can actually work right now and is on (or docked to) the main sub.</summary>
        public static bool IsAvailable(Character c)
        {
            if (!IsAble(c)) { return false; }
            var mainSub = MainSub;
            if (c.Submarine == null || mainSub == null) { return true; }
            return c.Submarine == mainSub || c.Submarine.IsConnectedTo(mainSub);
        }
    }
}
