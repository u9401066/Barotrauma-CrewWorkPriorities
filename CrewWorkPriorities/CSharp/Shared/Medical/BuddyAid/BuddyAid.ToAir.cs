using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 先送到有空氣的地方 (to air first, 2.20.5). At our own outpost the captain went from hypoxemia 17 to out cold in 15 s
    /// in an airless corridor; the medic radioed "Ambu bag", bots went looking for liquid oxygenite, and nobody moved him.
    /// Why: vanilla's first aid drags only a patient who is down, and only to the room its safety search picks, which for a
    /// crew inside a sub or an outpost never picks one (VANILLA-NOTES: FindBestHull scores every room 0), so the rescuers
    /// treated him where he lay; the masks this module brings went only to our own sub's rooms, and since 2.20.3 the
    /// outpost isn't one. Now, at home's life tier (<see cref="HomeScope.IsLifeHome"/>: aboard, and our own station while it
    /// counts for life support; 2.20.6 made it the home scope's, no rule of its own): a rescuer of a downed crewmate in a
    /// room without air (<see cref="Airless"/>) and no air of their own first drags them to the nearest room one can
    /// breathe in (<see cref="Breathable"/>), given to vanilla's own drag as its safe room, when it is within
    /// <see cref="Settings.Far"/> metres (the patient's own place first, <see cref="HomeScope.RankBreathable"/>); farther, a
    /// mask is brought instead (<see cref="NeedOf"/>). The Ambu bag and the oxygenite come after, where there is air. A
    /// conscious player in such a room is told on the radio where to go. Conscious bots fetch their own mask (vanilla's
    /// find safety). Dwellers the crew looks after (&lt;Passengers dwellers&gt;) are dragged the same way.
    /// </summary>
    internal static partial class BuddyAid
    {
        /// <summary>What to do for someone in a room without air.</summary>
        internal enum AirPlan { None, Drag, Mask, Tell }

        /// <summary>A room more than this (%) under water isn't one to breathe in.</summary>
        internal const float BreathableWater = 50f;
        /// <summary>The breathable room for a patient is looked up again after this long (Act runs every frame).</summary>
        private const double AirCacheTime = 1.0;
        /// <summary>A room vanilla's drag gave up on twice is left out for this patient this long.</summary>
        private const double BlockedRoomTime = 60.0;
        private const int DragTriesPerRoom = 2;
        /// <summary>A player in a room without air is told again at most this often.</summary>
        private const float TellEvery = 45f;

        private static readonly Dictionary<Character, (Hull Hull, float Distance, double At)> airTargets = new Dictionary<Character, (Hull, float, double)>();
        /// <summary>The room this module gave each rescue as its safe room (vanilla replaces it when its drag gives up).</summary>
        private static readonly Dictionary<AIObjectiveRescue, Hull> assigned = new Dictionary<AIObjectiveRescue, Hull>();
        private static readonly Dictionary<(Character, Hull), int> dragTries = new Dictionary<(Character, Hull), int>();
        private static readonly Dictionary<(Character, Hull), double> blockedRooms = new Dictionary<(Character, Hull), double>();
        private static readonly Dictionary<Character, double> dragSaid = new Dictionary<Character, double>();
        private static int drags;

        private static void ResetAir()
        {
            airTargets.Clear();
            assigned.Clear();
            dragTries.Clear();
            blockedRooms.Clear();
            dragSaid.Clear();
            airCarries.Clear();
            ResetDragOut();
            drags = 0;
        }

        /// <summary>No air to breathe: the head under water, or the room below vanilla's 30 % where breath runs out. Checked by cwp:selftest.</summary>
        internal static bool Airless(float hullOxygen, bool headInWater) => headInWater || hullOxygen < LowAir;

        /// <summary>A room to take someone to: at least <paramref name="breathe"/> % oxygen, not flooded, no fire, no crushing pressure. Checked by cwp:selftest.</summary>
        internal static bool Breathable(float oxygen, float water, bool fire, bool pressure, float breathe) =>
            oxygen >= breathe && water < BreathableWater && !fire && !pressure;

        /// <summary>
        /// Where to take a suffocating patient: nothing while they have air (their room's or their own gear's); down, to
        /// the nearest breathable room when it is within <paramref name="far"/> (px), else a mask brought to them; a
        /// conscious player is told where to go; a conscious bot gets its own mask. Checked by cwp:selftest.
        /// </summary>
        internal static AirPlan PlanAir(bool airless, bool hasAir, bool downed, bool player, float distance, float far) =>
            !airless || hasAir ? AirPlan.None
            : downed ? (distance <= far ? AirPlan.Drag : AirPlan.Mask)
            : player ? AirPlan.Tell : AirPlan.None;

        /// <summary>
        /// Able to help: the home scope's life tier (<see cref="HomeScope.Available"/>): available as everywhere (on or
        /// docked to the main sub), or able and in our station while it counts for life support (the sub away: nobody was
        /// sent to the suffocating there in 2.20.4).
        /// </summary>
        private static bool CanHelp(Character c) => HomeScope.Available(c);

        /// <summary>
        /// Down in a room of home without air and no air of their own: a rescue target for the drag to air even when the
        /// crew doesn't treat them (a dweller under dwellers="air").
        /// </summary>
        internal static bool NeedsDragToAir(Character patient) =>
            patient != null && !patient.IsDead && patient.IsIncapacitated && patient.NeedsAir && patient.CurrentHull is Hull room &&
            HomeScope.IsLifeHome(room.Submarine) && Airless(room.OxygenPercentage, patient.AnimController.HeadInWater) && !HasAir(patient);

        /// <summary>Worn gear with oxygen in it.</summary>
        private static bool HasAir(Character c) => DivingGear.WornDivingGear(c, out float level) != null && level > EmptyTank;

        private static bool Breathable(Hull hull) =>
            hull != null && !hull.Removed && Breathable(hull.OxygenPercentage, hull.WaterPercentage, hull.FireSources.Count > 0, hull.LethalPressure > 0f, Settings.Breathe);

        /// <summary>
        /// The best breathable room of home to the patient (<see cref="HomeScope.RankBreathable"/>: the nearest, the
        /// patient's own place first) that can be walked to (on the patient's sub or one docked to it: never across open
        /// water), left out the rooms the rescuer can't reach or a drag gave up on. The distance is the straight line (px).
        /// </summary>
        private static (Hull Hull, float Distance) NearestAir(Character patient, Character rescuer, double now)
        {
            if (airTargets.TryGetValue(patient, out var cached) && now - cached.At < AirCacheTime && (cached.Hull == null || Breathable(cached.Hull)))
            {
                return (cached.Hull, cached.Distance);
            }
            var unreachable = (rescuer?.AIController as HumanAIController)?.UnreachableHulls;
            var here = patient.Submarine;
            var place = HomeScope.PlaceOf(here);
            Hull best = null;
            float bestDistance = float.PositiveInfinity, bestRank = float.PositiveInfinity;
            foreach (var hull in Hull.HullList)
            {
                if (hull == patient.CurrentHull || hull.Submarine == null || here == null || !Breathable(hull) || !HomeScope.IsLifeHome(hull.Submarine) || !hull.Submarine.IsConnectedTo(here)) { continue; }
                if (unreachable != null && unreachable.Contains(hull)) { continue; }
                bool blocked = blockedRooms.TryGetValue((patient, hull), out double until) && now < until;
                float distance = Vector2.Distance(patient.WorldPosition, hull.WorldPosition);
                float rank = HomeScope.RankBreathable(distance, HomeScope.PlaceOf(hull.Submarine) == place, hull.OxygenPercentage, Settings.Breathe, blocked);
                if (rank >= bestRank) { continue; }
                bestRank = rank;
                bestDistance = distance;
                best = hull;
            }
            if (airTargets.Count > 64) { airTargets.Clear(); }
            airTargets[patient] = (best, bestDistance, now);
            return (best, bestDistance);
        }

        /// <summary>
        /// Prefix of AIObjectiveRescue.Act (after the treatment bed's): a downed patient in a room without air, at home's life
        /// tier, is dragged to the nearest breathable room first. Vanilla's own drag does it once it has a safe room
        /// (and a patient down in an unsafe one), and only treats when there; this gives it the room its search never finds.
        /// A drag vanilla gave up on (it then sets the room it stands in) counts against that room.
        /// </summary>
        public static void ToAirPrefix(AIObjectiveRescue __instance)
        {
            try
            {
                if (!Settings.Enabled || !Settings.ToAir || !Config.Enabled || !Config.IsAuthority) { return; }
                var rescuer = __instance.character;
                var patient = __instance.Target;
                if (rescuer == null || patient == null || patient == rescuer || patient.IsDead || !patient.IsIncapacitated || __instance.SubObjectives.Any()) { return; }
                if (!Config.IsManagedBot(rescuer) || rescuer.Submarine == null || patient.CurrentHull is not Hull room || !HomeScope.IsLifeHome(room.Submarine)) { return; }
                // 2.21.1: down in the reach of something aboard that harms them (an Ignis Latex Canister): out of it first.
                if (DragOut(__instance, rescuer, patient, Timing.TotalTime)) { return; }
                if (!Airless(room.OxygenPercentage, patient.AnimController.HeadInWater) || HasAir(patient))
                {
                    if (airCarries.ContainsKey(patient)) { EndCarryToAir(patient, "到了有空氣的地方"); }
                    return;
                }
                double now = Timing.TotalTime;
                var current = __instance.safeHull;
                assigned.TryGetValue(__instance, out var mine);
                if (mine != null && current == mine && Breathable(mine))
                {
                    CarryToAir(__instance, rescuer, patient, mine, now);
                    return;
                }
                // Vanilla's own room is never a real choice: its search finds none, and after a failed drag it sets the
                // rescuer's own room (a reset, when the rescue was put aside, clears it: no failure).
                if (mine != null && current != null && current != mine)
                {
                    var key = (patient, mine);
                    dragTries[key] = dragTries.TryGetValue(key, out int tries) ? tries + 1 : 1;
                    if (dragTries[key] >= DragTriesPerRoom)
                    {
                        blockedRooms[key] = now + BlockedRoomTime;
                        airTargets.Remove(patient);
                        Log.Problem(LogArea.Medical, $"[CWP 互助] {rescuer.Name} 拖不到 {Storage.HullName(mine)}（{tries + 1} 次）→ 換一個有空氣的房間或送面罩", Color.Orange);
                    }
                    assigned.Remove(__instance);
                }
                var (target, distance) = NearestAir(patient, rescuer, now);
                if (PlanAir(true, false, true, patient.IsPlayer, distance, Settings.Far * 100f) != AirPlan.Drag) { return; }
                __instance.safeHull = target;
                if (assigned.Count > 64) { assigned.Clear(); }
                assigned[__instance] = target;
                CarryToAir(__instance, rescuer, patient, target, now);
                if (dragSaid.TryGetValue(patient, out double said) && now - said < 30.0) { return; }
                dragSaid[patient] = now;
                drags++;
                Log.Line($"[CWP 互助] {rescuer.Name}：{patient.Name} 倒在沒有空氣的 {Storage.HullName(room)}（氧氣 {room.OxygenPercentage:0}%）→ " +
                    $"先拖到 {Storage.HullName(target)}（氧氣 {target.OxygenPercentage:0}%，約 {distance / 100f:0} 公尺），再急救", Color.LightBlue);
                Speech.Say(rescuer, Talk.Report, Topic.Buddy, $"{patient.DisplayName}那裡沒有空氣，我先把他拖到{Storage.HullName(target)}！", $"cwptoair{patient.ID}", 30f, crew: true);
            }
            catch (Exception e) { ModLog.Error("BuddyAid.ToAir", e); }
        }

        /// <summary>2.21.0: each drag to air as a Carry task on the work board (patient → its rescuer, last published).</summary>
        private static readonly Dictionary<Character, (Character Rescuer, double At)> airCarries = new Dictionary<Character, (Character, double)>();

        /// <summary>
        /// 2.21.0: the drag to air is a Carry task (Life: no air) while the board computes, at most once a second; with Carry
        /// on the rescuer asks for its lease unless it holds the patient's Treat lease (the drag is part of that rescue).
        /// The drag goes on whatever the board answers: it is the rescue's own (vanilla's drag), and the patient can't wait.
        /// </summary>
        private static void CarryToAir(AIObjectiveRescue rescue, Character rescuer, Character patient, Hull target, double now)
        {
            // 2.22.6 (rescueboard, SPEC-2.22.6 §3.3 "Carry"): the drag to air is the first step of the Treat lease (vanilla's
            // rescue does it); the plan publishes the patient's one Carry offer, so this one would collide with its key.
            if (!WorkBoard.Active || Fixes.CareRescueBoard.On) { return; }
            if (airCarries.TryGetValue(patient, out var last) && last.Rescuer == rescuer && now - last.At < 1.0) { return; }
            if (airCarries.Count > 32) { foreach (var gone in airCarries.Keys.Where(c => c.Removed || c.IsDead).ToList()) { airCarries.Remove(gone); } }
            airCarries[patient] = (rescuer, now);
            var outlook = Triage.Of(patient);
            var needs = WorkNeeds.BothHands | (Patients.KindOf(patient) == PatientKind.Player ? WorkNeeds.ForPlayer : WorkNeeds.None);
            var offer = new WorkOffer(new WorkKey(WorkKind.Carry, patient.ID), $"抬人 {patient.Name} → {Storage.HullName(target)}（沒有空氣）", "互助", 400f,
                double.IsInfinity(outlook.Death) ? float.PositiveInfinity : (float)Math.Max(1.0, outlook.Death), patient.CurrentHull?.ID ?? 0, WorkClass.Life, needs, Continuity.Discrete, ttl: 3f);
            try { WorkFeed.Publish(offer); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Carry, e); }
            WorkBoard.Guard(WorkKind.Carry, () =>
            {
                if (Patients.LeasedTo(rescuer, patient)) { return; }
                // R23 legacy rescueboard
                Leases.Request(rescuer, offer, FreeNeed.For(offer), "先拖到有空氣的地方", rescue, () => !rescue.Abandon && !rescue.IsCompleted, out _, out _);
            }, null);
        }

        /// <summary>The patient has air again (or the rescue is over): the Carry task is resolved.</summary>
        private static void EndCarryToAir(Character patient, string why)
        {
            // 2.22.6 (rescueboard): only the offer this published is resolved (the plan's Carry offer has the same key).
            if (!airCarries.Remove(patient) && Fixes.CareRescueBoard.On) { return; }
            try { WorkFeed.Resolve(new WorkKey(WorkKind.Carry, patient.ID), WorkOutcome.Done, why); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Carry, e); }
        }
        /// <summary>cwp_status: how often a downed crewmate was dragged to air first.</summary>
        internal static string AirSummary() => !Settings.ToAir ? "先送到有空氣處：關閉" : $"先送到有空氣處：{drags} 次";

        /// <summary>
        /// Once a second: a conscious player losing breath in a room without air, at home's life tier, and no air of
        /// their own, is told where the nearest breathable room is (at most every <see cref="TellEvery"/> seconds).
        /// A mask is brought to them as well (<see cref="NeedOf"/>).
        /// </summary>
        private static void TellPlayers(double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsPlayer || c.IsDead || c.IsIncapacitated || !c.NeedsAir || !c.IsLowInOxygen || c.CurrentHull is not Hull room || !HomeScope.IsLifeHome(room.Submarine)) { continue; }
                bool airless = Airless(room.OxygenPercentage, c.AnimController.HeadInWater);
                var (target, distance) = airless ? NearestAir(c, null, now) : (null, float.PositiveInfinity);
                if (PlanAir(airless, HasAir(c), false, true, distance, Settings.Far * 100f) != AirPlan.Tell) { continue; }
                string where = target == null ? (Submarine.MainSub is Submarine main && room.Submarine.IsConnectedTo(main) ? "快回船上" : "附近沒有有空氣的房間")
                    : $"快到{Storage.HullName(target)}（氧氣 {target.OxygenPercentage:0}%，約 {distance / 100f:0} 公尺）";
                // A bot at home in the player's place or one joined to it first; one left in our station may speak too.
                var speaker = Speech.Anyone(b => HomeScope.SpeaksFor(b, c.Submarine), HomeScope.Available);
                if (Speech.Say(speaker, Talk.Alert, Topic.Buddy, $"{c.DisplayName}，{Storage.HullName(room)}沒有空氣（{room.OxygenPercentage:0}%）！{where}，或戴上面罩！",
                    $"cwptellair{c.ID}", TellEvery, crew: true))
                {
                    Log.Problem(LogArea.Medical, $"[CWP 互助] {c.Name} 在沒有空氣的 {Storage.HullName(room)}（氧氣 {room.OxygenPercentage:0}%，自己的氧氣 {c.Oxygen:0}）→ 用無線電叫他{where}", Color.Orange);
                }
            }
        }
    }
}
