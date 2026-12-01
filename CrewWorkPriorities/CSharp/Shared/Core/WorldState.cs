using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Per-second cache of situation flags and of which tasks the available crew already covers.</summary>
    internal static class WorldState
    {
        private const double RefreshInterval = 1.0;
        /// <summary>Keep the boarding alert up briefly after the last intruder is gone (they hop between hulls).</summary>
        private const double BoardedHoldTime = 10.0;
        /// <summary>Combat lasts this long after the last trigger, so combat/peace tasks don't flip-flop.</summary>
        private const double CombatHoldTime = 30.0;
        /// <summary>"Combat over" is logged only after this long without a trigger (one entry/exit line per fight).</summary>
        private const double CombatQuietLog = 45.0;
        /// <summary>How far a crew member outside the sub notices hostiles (line of sight required).</summary>
        private const float OutsideSightRange = 1500f;
        private static double nextRefresh;
        private static double lastIntruderTime = double.NegativeInfinity;
        private static double lastCombatTime = double.NegativeInfinity;
        private static double fightStart = double.NaN;
        private static double undockedSince = double.NaN;

        /// <summary>Hostiles aboard, hostiles near the sub with a turret in use, or crew outside seeing hostiles.</summary>
        public static bool InCombat { get; private set; }
        public static bool Docked { get; private set; }
        /// <summary>Seconds since the main sub left the dock (or since the round started undocked); 0 while docked.</summary>
        /// <summary>When this round started (the world state was reset).</summary>
        public static double RoundStart { get; private set; }

        /// <summary>
        /// The first seconds of a round: a player whose client is still loading has no room yet ("outside"), and isn't
        /// really out in the water.
        /// </summary>
        public static bool Unplaced(Character c) =>
            c != null && c.CurrentHull == null && c.Submarine == null && Timing.TotalTime - RoundStart < PlacementGrace;

        private const double PlacementGrace = 20.0;

        public static double UndockedFor => Docked || double.IsNaN(undockedSince) ? 0 : Timing.TotalTime - undockedSince;
        public static bool AtOutpost { get; private set; }
        /// <summary>Hostiles are inside our sub (or a sub docked to it).</summary>
        public static bool Boarded { get; private set; }
        public static double LastBoardedTime { get; private set; } = double.NegativeInfinity;

        private static readonly List<Character> intruders = new List<Character>();
        public static IReadOnlyList<Character> Intruders => intruders;

        // order -> covered for every option / order -> covered for at least one option / "order:option"
        private static readonly HashSet<Identifier> coveredAll = new HashSet<Identifier>();
        private static readonly HashSet<Identifier> coveredSome = new HashSet<Identifier>();
        private static readonly HashSet<string> coveredKeys = new HashSet<string>();
        private static readonly List<Character> availableMedics = new List<Character>();
        private static readonly List<Character> caregivers = new List<Character>();

        public static IReadOnlyList<Character> AvailableMedics => availableMedics;
        /// <summary>With no medic available: the first-aider with the best medical skill stands in as the medic.</summary>
        public static Character ActingMedic { get; private set; }
        /// <summary>Within this distance of the patient a medic takes over from a first-aider.</summary>
        private const float HandoffRange = 150f;

        public static void Reset()
        {
            RoundStart = Timing.TotalTime;
            nextRefresh = 0;
            lastIntruderTime = double.NegativeInfinity;
            lastCombatTime = double.NegativeInfinity;
            fightStart = double.NaN;
            undockedSince = double.NaN;
            InCombat = false;
            LastBoardedTime = double.NegativeInfinity;
            Boarded = false;
            intruders.Clear();
            ActingMedic = null;
            Awareness.Reset();
            DamageControl.Reset();
            FireFighting.Reset();
        }

        public static void Refresh(bool force = false)
        {
            if (!force && Timing.TotalTime < nextRefresh) { return; }
            nextRefresh = Timing.TotalTime + RefreshInterval;

            var mainSub = Submarine.MainSub;
            Docked = mainSub != null && mainSub.DockedTo.Any();
            if (Docked) { undockedSince = double.PositiveInfinity; }
            else if (double.IsNaN(undockedSince) || double.IsPositiveInfinity(undockedSince)) { undockedSince = Timing.TotalTime; }
            AtOutpost = Level.IsLoadedFriendlyOutpost;
            Awareness.Refresh();

            intruders.Clear();
            string combat = null;
            if (mainSub != null)
            {
                var threats = Character.CharacterList.Where(c => IsThreat(c, mainSub)).ToList();
                // Boarded only once someone aboard saw, heard or was told about them.
                intruders.AddRange(threats.Where(c => IsInside(c, mainSub) && Awareness.Known(Awareness.Kind.Intruder, c)));
                if (intruders.Count > 0) { combat = $"敵人登艦（{intruders[0].DisplayName}）"; }
                else if (threats.Count > 0 && TurretInUse(threats)) { combat = $"敵人接近（{threats[0].DisplayName}）且砲塔使用中"; }
                else if (OutsideSpotter(mainSub) is Character spotter) { combat = $"{spotter.Name} 在船外發現敵人"; }
            }
            if (intruders.Count > 0) { lastIntruderTime = Timing.TotalTime; }
            Boarded = Timing.TotalTime - lastIntruderTime < BoardedHoldTime;
            if (Boarded) { LastBoardedTime = Timing.TotalTime; }
            if (combat != null) { lastCombatTime = Timing.TotalTime; }
            InCombat = Timing.TotalTime - lastCombatTime < CombatHoldTime;
            if (Config.IsAuthority)
            {
                if (combat != null && double.IsNaN(fightStart))
                {
                    fightStart = Timing.TotalTime;
                    DebugConsole.NewMessage($"[CWP] 進入戰鬥：{combat}", Color.Orange);
                }
                else if (!double.IsNaN(fightStart) && Timing.TotalTime - lastCombatTime >= CombatQuietLog)
                {
                    DebugConsole.NewMessage($"[CWP] 戰鬥結束（歷時 {lastCombatTime - fightStart:0} 秒）", Color.LightGreen);
                    fightStart = double.NaN;
                }
            }

            coveredAll.Clear();
            coveredSome.Clear();
            coveredKeys.Clear();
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

                foreach (var order in ai.ObjectiveManager.CurrentOrders)
                {
                    if (order != null) { Cover(order.Identifier, order.Option); }
                }

                var profile = Config.GetProfile(c);
                if (profile != null)
                {
                    // Fallback entries never count, otherwise a bot covering a gap would hide the gap.
                    foreach (var task in profile.Tasks)
                    {
                        if (Holds(task.When)) { Cover(task.Order, task.Option); }
                    }
                }
                else if (c.Info?.Job?.Prefab != null)
                {
                    foreach (var auto in c.Info.Job.Prefab.AutonomousObjectives)
                    {
                        Cover(auto.Identifier, auto.Option);
                    }
                }
            }
            var previous = ActingMedic;
            ActingMedic = availableMedics.Count == 0 ? acting : null;
            caregivers.AddRange(availableMedics);
            if (ActingMedic != null) { caregivers.Add(ActingMedic); }
            if (ActingMedic != previous && ActingMedic != null)
            {
                DebugConsole.NewMessage($"[CWP] 沒有可行動的醫師，由 {ActingMedic.Name}（醫療 {ActingMedic.GetSkillLevel(Tags.MedicalSkill):0}）代理醫師", Color.LightGreen);
            }

            DamageControl.Refresh();
            FireFighting.Refresh();
        }

        public static bool IsCaregiver(Character c) => c != null && (c.IsMedic || c == ActingMedic);

        /// <summary>
        /// Vanilla 1.15's hand rule for objectives: ones needing both hands (first aid, leaks, fires, carrying) refuse a
        /// character cuffed or missing a hand; one-hand ones (repairs, fetching, operating) only refuse one with none left.
        /// </summary>
        public static bool HasHands(Character c, bool both) =>
            c != null && (!c.HasHandsOriginally || (both ? !c.LockHands && c.HasBothHands : !c.BothHandsDisabled));

        private static void Cover(Identifier order, Identifier option)
        {
            if (order.IsEmpty) { return; }
            coveredSome.Add(order);
            if (option.IsEmpty) { coveredAll.Add(order); }
            else { coveredKeys.Add($"{order}:{option}"); }
        }

        private static readonly Identifier RepairSystems = "repairsystems".ToIdentifier();
        private static readonly Identifier RepairMechanical = "repairmechanical".ToIdentifier();
        private static readonly Identifier RepairElectrical = "repairelectrical".ToIdentifier();

        public static bool IsCovered(TaskEntry entry)
        {
            if (coveredAll.Contains(entry.Order)) { return true; }
            // A mechanic plus an engineer together cover "repair everything".
            if (entry.Order == RepairSystems && coveredAll.Contains(RepairMechanical) && coveredAll.Contains(RepairElectrical)) { return true; }
            return entry.Option.IsEmpty ? coveredSome.Contains(entry.Order) : coveredKeys.Contains($"{entry.Order}:{entry.Option}");
        }

        /// <summary>Some available bot is assigned this order (profile, job or player order), whatever the option.</summary>
        public static bool Covers(Identifier order) => coveredSome.Contains(order);

        public static bool Holds(Cond when)
        {
            if (when == Cond.None) { return true; }
            if (when.HasFlag(Cond.Combat) && !InCombat) { return false; }
            if (when.HasFlag(Cond.Peace) && InCombat) { return false; }
            if (when.HasFlag(Cond.Docked) && !Docked) { return false; }
            if (when.HasFlag(Cond.Undocked) && Docked) { return false; }
            if (when.HasFlag(Cond.Outpost) && !AtOutpost) { return false; }
            if (when.HasFlag(Cond.NonOutpost) && AtOutpost) { return false; }
            if (when.HasFlag(Cond.Boarded) && !Boarded) { return false; }
            if (when.HasFlag(Cond.NotBoarded) && Boarded) { return false; }
            return true;
        }

        /// <summary>A crew member who can actually work right now and is on (or docked to) the main sub.</summary>
        public static bool IsAvailable(Character c)
        {
            if (c == null || c.Removed || c.IsDead || !c.IsOnPlayerTeam) { return false; }
            // 1.15: a hand can be lost alive; with none left (or cuffed) nothing can be done.
            if (c.IsUnconscious || c.IsIncapacitated || c.BothHandsDisabled) { return false; }
            var mainSub = Submarine.MainSub;
            if (c.Submarine == null || mainSub == null) { return true; }
            return c.Submarine == mainSub || c.Submarine.IsConnectedTo(mainSub);
        }

        /// <summary>
        /// A medic (or the acting medic) who could take care of <paramref name="patient"/>: available, not tied up by a
        /// player order, not treating someone else and not busy fetching gear, fighting or fleeing. For the player and
        /// urgent patients the medic must also be no farther than <paramref name="helper"/>, so the nearest one goes.
        /// </summary>
        public static bool HasFreeMedicFor(Character patient, Character helper = null) => caregivers.Any(m =>
        {
            if (m == patient || m == helper || !IsAvailable(m) || m.AIController is not HumanAIController ai) { return false; }
            var order = ai.ObjectiveManager.CurrentOrder;
            if (order != null && order is not AIObjectiveRescueAll && !(order is AIObjectiveEscort { OnStandby: true })) { return false; }
            var treating = RescueTarget(ai);
            if (treating != null && treating != patient) { return false; }
            if (treating == null && Occupied(ai)) { return false; }
            return MedicFirst(m, patient, helper);
        });

        /// <summary>The medic rather than the helper: not urgent, or the medic is as close (or already at the patient).</summary>
        public static bool MedicFirst(Character medic, Character patient, Character helper)
        {
            if (helper == null || !(Patches.IsVipPatient(patient) || Patches.IsUrgentPatient(patient))) { return true; }
            return Distance(medic, patient) <= System.Math.Max(Distance(helper, patient), HandoffRange);
        }

        /// <summary>Vanilla's rescue distance: climbing counts double.</summary>
        private static float Distance(Character a, Character b) =>
            System.Math.Abs(a.WorldPosition.X - b.WorldPosition.X) + System.Math.Abs(a.WorldPosition.Y - b.WorldPosition.Y) * 2f;

        /// <summary>Doing something it ranks above first aid right now.</summary>
        private static bool Occupied(HumanAIController ai)
        {
            var current = ai.ObjectiveManager.CurrentObjective;
            return current != null && (Managed.TryGet(current, out _) || current is AIObjectiveFindDivingGear or AIObjectiveCombat or AIObjectiveFindSafety);
        }

        /// <summary>Who the bot is currently treating (null if it isn't doing first aid right now).</summary>
        public static Character RescueTarget(HumanAIController ai) =>
            ai.ObjectiveManager.CurrentObjective is AIObjectiveRescueAll all && all.SubObjectives.FirstOrDefault() is AIObjectiveRescue rescue
                ? rescue.Target
                : null;

        /// <summary>Our main sub, or one of our own subs docked to it (shuttles, drones).</summary>
        /// <summary>
        /// Set dressing: a device sprite nobody can use (NonInteractable; hidden-in-game relays and batteries still work). Some subs stack decorative
        /// reactors, pumps or cabinets around the real one; they have no fuel, wiring or contents and never count.
        /// </summary>
        public static bool IsDecor(Item item) => item == null || item.NonInteractable;

        public static bool IsCrewSub(Submarine sub)
        {
            var mainSub = Submarine.MainSub;
            if (sub == null || mainSub == null) { return false; }
            return sub == mainSub || (sub.TeamID == mainSub.TeamID && sub.IsConnectedTo(mainSub));
        }

        // Character.CurrentHull is only refreshed while the character is enabled; the server disables
        // AI characters far from every client, so fall back to the ragdoll's hull.
        /// <summary>A place to explore: not ours (or docked to ours) and not the friendly outpost: wrecks, ruins, beacon stations, other subs and outposts.</summary>
        internal static bool IsSite(Submarine sub) =>
            sub != null && !IsCrewSub(sub) && !(sub.Info?.IsOutpost == true && Level.IsLoadedFriendlyOutpost);

        internal static bool IsInside(Character c, Submarine mainSub) =>
            (c.CurrentHull ?? c.AnimController?.CurrentHull) != null && (c.Submarine == mainSub || IsCrewSub(c.Submarine));

        internal static bool IsHostile(Character c) =>
            c != null && !c.Removed && !c.IsDead && (!c.IsUnconscious || Husks.StaysHostile(c)) && !c.IsPet && !c.LockHands &&
            !c.IsOnPlayerTeam && c.TeamID != CharacterTeamType.FriendlyNPC;

        /// <summary>Hostile aboard or within <see cref="Config.CombatRange"/> of the main sub.</summary>
        private static bool IsThreat(Character c, Submarine mainSub)
        {
            if (!IsHostile(c)) { return false; }
            if (c.Submarine == mainSub) { return true; }
            return Config.CombatRange > 0 && Vector2.DistanceSquared(c.WorldPosition, mainSub.WorldPosition) < Config.CombatRange * Config.CombatRange;
        }

        /// <summary>
        /// A player at a turret's periscope (or aiming/firing it in the last second), or an automatic turret or bot
        /// gunner locked on a threat. A bot merely keeping watch only counts once its target is within firing range.
        /// </summary>
        private static bool TurretInUse(List<Character> threats)
        {
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !IsCrewSub(item.Submarine) || item.GetComponent<Turret>() is not Turret turret) { continue; }
                var active = turret.IsBeingActivelyUsed ? turret.User : null;
                if (active != null && !active.IsBot) { return true; }
                if (turret.currentTarget is Character target && threats.Contains(target))
                {
                    if (turret.AutoOperate) { return true; }
                    float range = turret.AIRange * 1.1f;
                    if (active != null && Vector2.DistanceSquared(target.WorldPosition, item.WorldPosition) < range * range) { return true; }
                }
                var controller = item.FindController(null);
                if (controller?.User is Character user && !user.Removed && !user.IsBot && user.IsAnySelectedItem(controller.Item)) { return true; }
            }
            return false;
        }

        /// <summary>A conscious crew member outside our subs who has a hostile in sight.</summary>
        private static Character OutsideSpotter(Submarine mainSub)
        {
            float range = OutsideSightRange * OutsideSightRange;
            foreach (var crew in Character.CharacterList)
            {
                if (crew.Removed || crew.IsDead || crew.IsUnconscious || !crew.IsOnPlayerTeam || IsInside(crew, mainSub)) { continue; }
                foreach (var enemy in Character.CharacterList)
                {
                    if (!IsHostile(enemy) || Vector2.DistanceSquared(enemy.WorldPosition, crew.WorldPosition) > range) { continue; }
                    if (Awareness.SeesThroughWindows(crew, enemy)) { return crew; }
                }
            }
            return null;
        }
    }
}
