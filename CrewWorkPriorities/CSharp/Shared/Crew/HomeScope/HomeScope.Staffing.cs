using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Which kind of work a station target is, for "the sub first for the same kind" (<see cref="HomeScope.SubHasOpen"/>).</summary>
    internal enum HomeWork { Repair, Leak, Fire, Door, Refuel, Rescue, Upkeep }

    /// <summary>
    /// Who may work in the station (2.20.6): one gate every station dispatcher asks, CWP's own and the patches on vanilla's
    /// target checks alike (<see cref="MayWorkAt"/>). Once a second it counts the available managed bots aboard the sub (the
    /// sub watch), the bots on a station target right now (vanilla's repair, leak, fire and pump targets, CWP's own station
    /// jobs through <see cref="CwpStationJob"/>) and whether the sub itself has known open repairs, leaks or patients (the sub first for
    /// the same kind, and the cap). Only targets in our station while it is home are gated: everything on the sub, away,
    /// or with no station at all passes exactly as before.
    /// </summary>
    internal static partial class HomeScope
    {
        /// <summary>Same place counts this much closer (display units, 30 m) in <see cref="BotScore"/>.</summary>
        internal const float SamePlaceBonus = 3000f;
        /// <summary>A refusal is written to the console at most this often per bot and kind (s).</summary>
        private const double RefusalLogEvery = 30.0;
        /// <summary>A known sub repair nobody has started holds the station's repairs this long at most (s).</summary>
        internal const double SubRepairStale = 120.0;

        private static HashSet<Character> stationWorkers => Mine.stationWorkers;
        /// <summary>When each station worker was first counted on its station target (the cap keeps the first ones).</summary>
        private static Dictionary<Character, double> workerSince => Mine.workerSince;
        /// <summary>Known open sub repairs nobody works on, and since when (stale ones stop holding the station).</summary>
        private static Dictionary<Item, double> subRepairIdle => Mine.subRepairIdle;
        private static Dictionary<(Character, HomeWork), double> refusalSaid => Mine.refusalSaid;
        private static ref int aboardHands => ref Mine.aboardHands;
        private static ref int refusals => ref Mine.refusals;
        private static ref bool subRepairs => ref Mine.subRepairs;
        private static ref bool subLeaks => ref Mine.subLeaks;
        private static ref bool subPatients => ref Mine.subPatients;

        /// <summary>A CWP job of this bot is in the station right now (the carry-back trip…). Set in App/Wiring.cs.</summary>
        internal static Func<Character, bool> CwpStationJob = c => false;

        /// <summary>
        /// 2.22.1: a sub watch holds the Keep lease aboard (SubWatch.Held), so the gate keeps no further bot back for the sub
        /// (<see cref="SubWatchFor"/>: the sub count is 0 then, else &lt;Home subwatch&gt;). Set in App/Wiring.cs.
        /// </summary>
        internal static Func<bool> WatchHeld = () => false;

        /// <summary>
        /// A known sub repair can be worked on now (not waiting for the pumps, not shut in for a fire: damage control's
        /// rules, a layer above). Set in App/Wiring.cs.
        /// </summary>
        internal static Func<Item, bool> RepairWorkable = i => true;

        /// <summary>Available managed bots aboard the sub and not on a station target, as of the last refresh (the sub watch counts them).</summary>
        internal static int AboardHands => aboardHands;

        /// <summary>
        /// One of the sub's machines is due for an ordinary swap that someone can do (set each second by the machine upkeep,
        /// Logistics): the station's ordinary swaps wait behind it.
        /// </summary>
        internal static bool SubRefuelOpen { get => Mine.SubRefuelOpen; set => Mine.SubRefuelOpen = value; }

        /// <summary>The sub has known open repairs, leaks or patients, or an ordinary swap due: the station's ordinary work is capped at &lt;Home stationhands&gt;.</summary>
        internal static bool SubHasOrdinaryWork => subRepairs || subLeaks || subPatients || SubRefuelOpen;

        /// <summary>The sub has a known open target of this kind (the sub first: an ordinary station target of the kind waits).</summary>
        internal static bool SubHasOpen(HomeWork kind) => kind switch
        {
            HomeWork.Repair => subRepairs,
            HomeWork.Leak => subLeaks,
            HomeWork.Refuel => SubRefuelOpen,
            HomeWork.Rescue => subPatients,
            _ => false
        };

        /// <summary>Bots on a station target right now (other than <paramref name="except"/>).</summary>
        internal static int StationWorkers(Character except = null) => stationWorkers.Count - (except != null && stationWorkers.Contains(except) ? 1 : 0);

        private static void ResetStaffing()
        {
            stationWorkers.Clear();
            workerSince.Clear();
            subRepairIdle.Clear();
            refusalSaid.Clear();
            aboardHands = refusals = 0;
            KeepParked = KeepYielding = null;
            subRepairs = subLeaks = subPatients = SubRefuelOpen = false;
        }

        /// <summary>Once a second from <see cref="WorldState.Refresh"/>, after awareness: the counts the gate reads. Nothing without a station.</summary>
        internal static void RefreshStaffing(Submarine mainSub)
        {
            stationWorkers.Clear();
            aboardHands = 0;
            subRepairs = subLeaks = subPatients = false;
            if (Station == null || mainSub == null)
            {
                workerSince.Clear();
                subRepairIdle.Clear();
                return;
            }
            double now = GameClock.Now;
            var targeted = new HashSet<Entity>();
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.IsDead || c.Removed || !Config.IsManagedBot(c)) { continue; }
                var target = TargetOf((c.AIController as HumanAIController)?.ObjectiveManager);
                if (target != null) { targeted.Add(target); }
                bool worker = CwpStationJob(c) || target?.Submarine == Station;
                if (worker) { stationWorkers.Add(c); }
                // The sub watch: those aboard who stay (one walking to its station target is already the station's).
                else if (WorldState.IsAvailable(c) && WorldState.IsAboard(c, mainSub)) { aboardHands++; }
            }
            foreach (var gone in workerSince.Keys.Where(c => !stationWorkers.Contains(c)).ToList()) { workerSince.Remove(gone); }
            foreach (var c in stationWorkers) { if (!workerSince.ContainsKey(c)) { workerSince[c] = now; } }
            RefreshSubRepairs(targeted, now);
            subLeaks = Gap.GapList.Any(g => ShipFacts.IsLeak(g) && Awareness.Known(Awareness.Kind.Breach, g));
            // A known patient aboard (the crew's, down or below the care threshold): the station's ordinary patients wait.
            subPatients = Character.CharacterList.Any(c => c.IsHuman && c.OnOurTeam() && !c.IsDead && !c.Removed && WorldState.IsAboard(c, mainSub) &&
                (c.IsIncapacitated || AIObjectiveRescueAll.GetVitalityFactor(c) < Awareness.CareThreshold(c)) && Awareness.Known(Awareness.Kind.Patient, c));
        }

        /// <summary>
        /// The sub's open repairs that hold the station's (<see cref="SubWorkHolds"/>): known, below the repair threshold,
        /// and someone on it, or workable and not left alone for <see cref="SubRepairStale"/> s (a device set aside, waiting
        /// for the pumps or out of everyone's reach doesn't hold every station repair for the whole stay).
        /// </summary>
        private static void RefreshSubRepairs(HashSet<Entity> targeted, double now)
        {
            var open = new HashSet<Item>();
            foreach (var i in Item.RepairableItems)
            {
                if (i.Removed || !WorldState.IsCrewSub(i.Submarine) || !i.Repairables.Any(r => r.IsBelowRepairThreshold) || !Awareness.Known(Awareness.Kind.Device, i)) { continue; }
                open.Add(i);
                bool attended = targeted.Contains(i) || i.Repairables.Any(r => r.CurrentFixer != null);
                if (attended) { subRepairIdle.Remove(i); }
                else if (!subRepairIdle.ContainsKey(i)) { subRepairIdle[i] = now; }
                double idleFor = subRepairIdle.TryGetValue(i, out double since) ? now - since : 0;
                if (SubWorkHolds(RepairWorkable(i), attended, idleFor, SubRepairStale)) { subRepairs = true; }
            }
            foreach (var gone in subRepairIdle.Keys.Where(i => !open.Contains(i)).ToList()) { subRepairIdle.Remove(gone); }
        }

        /// <summary>
        /// An open sub job holds the station's ordinary work of its kind (checked by cwp:selftest): someone is on it, or it
        /// can be done now and hasn't been left alone for <paramref name="staleAfter"/> s.
        /// </summary>
        internal static bool SubWorkHolds(bool workable, bool attended, double unattendedFor, double staleAfter) =>
            attended || (workable && unattendedFor < staleAfter);

        /// <summary>
        /// The station workers that took their target before this one (the cap keeps the first ones: an incumbent is only
        /// compared with those, so going over the cap drops the last to come, not everyone).
        /// </summary>
        private static int WorkersAhead(Character bot)
        {
            if (!workerSince.TryGetValue(bot, out double mine)) { return StationWorkers(bot); }
            return stationWorkers.Count(c => c != bot && workerSince.TryGetValue(c, out double since) && StartedBefore(since, c.ID, mine, bot.ID));
        }

        /// <summary>Who took a station target first (checked by cwp:selftest): the earlier one, and on the same second the lower ID.</summary>
        internal static bool StartedBefore(double since, int id, double mySince, int myId) => since < mySince || (since == mySince && id < myId);

        /// <summary>What the bot's current work is aimed at (vanilla's repair, leak, fire, operating and first-aid targets), or null.</summary>
        private static Entity TargetOf(AIObjectiveManager manager)
        {
            var objective = manager?.CurrentObjective;
            if (objective is AIObjectiveIdle) { return null; }
            for (int depth = 0; objective != null && depth < 8; depth++)
            {
                switch (objective)
                {
                    case AIObjectiveRepairItem repair: return repair.Item;
                    case AIObjectiveFixLeak fix: return fix.Leak;
                    case AIObjectiveExtinguishFire fire: return fire.targetHull;
                    case AIObjectiveOperateItem operate when operate.Component?.Item is Item item: return item;
                    case AIObjectiveRescue rescue when rescue.Target != null && rescue.Target != rescue.character: return rescue.Target;
                }
                objective = objective.CurrentSubObjective;
            }
            return null;
        }

        /// <summary>2.21.0: why a bot is held near something and takes no ordinary station work (null: it isn't). Connected in Wiring (Roster.TetherReason).</summary>
        internal static Func<Character, string> Tethered = c => null;

        /// <summary>
        /// 2.22.8 (FIXPLAN-1218 8S-1, &lt;HomeFixes keepwatch&gt;): the sub watch whose Keep lease is parked (an order, a reflex):
        /// it still takes no ordinary station work. Set by SubWatch each second (null: none); cleared at the round start.
        /// </summary>
        internal static ref Character KeepParked => ref Mine.KeepParked;

        /// <summary>
        /// 2.22.8 (8S-2, &lt;HomeFixes stationpatient&gt;): the sub watch whose tether gives way for a player hurt in our station
        /// (SubWatch widens its leash to him meanwhile): it may take that rescue. Set by SubWatch (null: none).
        /// </summary>
        internal static ref Character KeepYielding => ref Mine.KeepYielding;

        /// <summary>
        /// The bot may take this target where it is: always off the station; in our station while it is home, by <see cref="WhyNotAt"/>.
        /// <paramref name="capExempt"/> (hotfix 2.22.6.1, H3): the station hands cap doesn't count (a player patient);
        /// <paramref name="crewLife"/> (2.25.1): the life is one of the crew's (<see cref="StationGate"/>).
        /// </summary>
        internal static bool MayWorkAt(Character bot, Submarine where, HomeWork kind, bool lifeCritical, bool capExempt = false, bool crewLife = false) =>
            WhyNotAt(bot, where, kind, lifeCritical, capExempt: capExempt, crewLife: crewLife) == null;

        /// <summary>
        /// Why a managed bot doesn't take a target in our station now (null: it may): the gate (<see cref="StationGate"/>) on
        /// this second's counts. Players, bots CWP doesn't manage, targets on the sub, away or in a station that isn't
        /// home, and anything while CWP is switched off are never asked. A refusal goes to the console now and then ("[CWP 哨站] X 先不做哨站的…"), unless
        /// <paramref name="quiet"/> (a dispatcher asking about every bot says its own one line instead).
        /// </summary>
        internal static string WhyNotAt(Character bot, Submarine where, HomeWork kind, bool lifeCritical, bool quiet = false, bool capExempt = false, bool crewLife = false)
        {
            if (!Config.Enabled || bot == null || where == null || Station == null || where != Station || !IsHome(where) || !bot.IsBot || !Config.IsManagedBot(bot)) { return null; }
            // 2.23.0 (<HomeFixes stationdefence>): the station is under attack or being cleared: its ordinary upkeep waits.
            if (!lifeCritical && StationAlarm.On && kind == HomeWork.Upkeep)
            {
                if (!quiet) { NoteRefusal(bot, kind, AlarmWords); }
                return AlarmWords;
            }
            // 2.21.0: a bot minding something (the reactor warden's tether, Board/Roster) takes no ordinary station work.
            // 2.22.8 stationpatient: the watch's tether gives way for a hurt player's rescue (KeepYielding).
            if (!lifeCritical && Tethered(bot) is string tether && !(kind == HomeWork.Rescue && bot == KeepYielding))
            {
                if (!quiet) { NoteRefusal(bot, kind, tether); }
                return tether;
            }
            // 2.22.8 keepwatch: nor does a watch whose lease is parked for a moment.
            if (!lifeCritical && bot == KeepParked)
            {
                if (!quiet) { NoteRefusal(bot, kind, "值班暫停中"); }
                return "值班暫停中";
            }
            // A bot already on a station target keeps it while it is among the first to the cap, and isn't sent off by the watch.
            bool incumbent = stationWorkers.Contains(bot);
            string why = StationGate(lifeCritical, SubHasOpen(kind), incumbent ? WorkersAhead(bot) : stationWorkers.Count, StationCap(SubHasOrdinaryWork, Settings.StationHands),
                aboardHands, SubWatchFor(WatchHeld(), Settings.SubWatch), SubNeedsHands(), Recall, InStation(bot), incumbent, capExempt, crewLife);
            if (why != null && !quiet) { NoteRefusal(bot, kind, why); }
            return why;
        }

        /// <summary>
        /// The gate on plain values (checked by cwp:selftest), null when the bot may go: life-critical work always, but during
        /// a recall only for a bot already in the station; ordinary work only with no recall, nothing of the same kind open
        /// on the sub, the sub not needing hands, and room under the cap with the sub watch kept (<see cref="MayStaff"/>; for an
        /// <paramref name="incumbent"/>, <paramref name="onStationJobs"/> counts only the workers who started before it).
        /// Hotfix 2.22.6.1 (H3, &lt;HomeFixes playercare&gt;): <paramref name="capExempt"/> lifts only the cap (a player patient:
        /// 12-18, every bot "哨站已經有 2 人在做" while the player's tamponade rose); the recall, the sub's own work and the sub
        /// watch still hold, and the caller's tether test runs before this. 2.25.1: a life of our own crew
        /// (<paramref name="crewLife"/>) passes the recall too: a player seated at the helm in port kept every medic aboard from a
        /// player dying in the station. The sub is still docked then (the callers ask only while it is), and the pilot is told who is
        /// down (Departure.Pilot.cs). A resident's life still waits for nobody aboard, so no medic is left behind for one.
        /// </summary>
        internal static string StationGate(bool lifeCritical, bool subOpenSameKind, int onStationJobs, int cap, int aboard, int subWatch, bool subNeedsHands, bool recall, bool inStation,
            bool incumbent = false, bool capExempt = false, bool crewLife = false)
        {
            if (capExempt) { cap = int.MaxValue; }
            if (lifeCritical && crewLife) { return null; }
            if (lifeCritical) { return MayStaff(true, onStationJobs, cap, aboard, subWatch, subNeedsHands, recall, inStation) ? null : "要開船了，只有已經在哨站的人做"; }
            if (recall) { return "要開船了"; }
            if (subOpenSameKind) { return "船上還有同類的工作，船先"; }
            if (subNeedsHands) { return "船上需要人手"; }
            if (MayStaff(false, onStationJobs, cap, aboard, subWatch, false, false, inStation, incumbent)) { return null; }
            return onStationJobs >= cap ? $"哨站已經有 {onStationJobs} 人在做" : $"船上要留 {subWatch} 人";
        }

        /// <summary>
        /// Who goes first for a job at home (lower is better; checked by cwp:selftest): one that already carries what the job
        /// needs, or can fetch it on its side of the dock (vanilla's search doesn't look past it: the sub's stock from the
        /// sub, the station's from the station), before anyone else; only then the distance, with the same place counting
        /// <see cref="SamePlaceBonus"/> closer; a caregiver after everyone.
        /// </summary>
        internal static float BotScore(float distance, bool samePlace, bool carriesNeeded, bool canFetchOnSide, bool caregiver) =>
            (caregiver ? 2e6f : 0f) + (carriesNeeded || canFetchOnSide ? 0f : 1e6f) + distance - (samePlace ? SamePlaceBonus : 0f);

        /// <summary>
        /// Leaving the station for the sub (the departure recall): what the bot puts down first (checked by cwp:selftest).
        /// The station's things stay, a worn one too (a station suit into a station locker) unless the bot needs it on
        /// right now (water, bad air): then it goes along and comes back with the carry-back.
        /// </summary>
        internal static bool MustLeaveBehind(HomePlace origin, bool worn, bool stillNeeded) =>
            origin == HomePlace.Station && (!worn || !stillNeeded);

        /// <summary>2.23.0: the refusal's words while the station's alarm is on.</summary>
        private const string AlarmWords = "哨站警報中";

        private static void NoteRefusal(Character bot, HomeWork kind, string why)
        {
            double now = GameClock.Now;
            if (refusalSaid.TryGetValue((bot, kind), out double last) && now - last < RefusalLogEvery) { return; }
            if (refusalSaid.Count > 256) { refusalSaid.Clear(); }
            refusalSaid[(bot, kind)] = now;
            refusals++;
            if (Config.IsAuthority) { Log.Line($"[CWP 哨站] {bot.Name} 先不做哨站的{WorkName(kind)}：{why}", Microsoft.Xna.Framework.Color.LightBlue); }
        }

        /// <summary>A kind of station work in the crew's words.</summary>
        internal static string WorkName(HomeWork kind) => kind switch
        {
            HomeWork.Repair => "維修",
            HomeWork.Leak => "補洞",
            HomeWork.Fire => "滅火",
            HomeWork.Refuel => "換燃料",
            HomeWork.Rescue => "照顧傷患",
            HomeWork.Upkeep => "保養（換電池、氧氣瓶、巡檢、補貨）",
            _ => "關門隔水"
        };

        /// <summary>cwp_status: the counts behind the gate.</summary>
        private static string StaffingSummary() =>
            $"｜哨站工作 {stationWorkers.Count} 人（上限 {(SubHasOrdinaryWork ? Settings.StationHands.ToString() : "不限")}）、船上 {aboardHands} 人（留守 {(WatchHeld() ? "有人值班" : Settings.SubWatch.ToString())}）" +
            $"{(subRepairs ? "、船上有維修" : "")}{(subLeaks ? "、船上有破洞" : "")}{(subPatients ? "、船上有傷患" : "")}{(SubRefuelOpen ? "、船上要換燃料" : "")}{(Recall ? "、出航召回中" : "")}｜先不做 {refusals} 次";
    }
}
