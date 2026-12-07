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
    /// outpost isn't one. Now, aboard and at our own outpost (<see cref="Ours"/>): a rescuer of a downed crewmate in a
    /// room without air (<see cref="Airless"/>) and no air of their own first drags them to the nearest room one can
    /// breathe in (<see cref="Breathable"/>), given to vanilla's own drag as its safe room, when it is within
    /// <see cref="Settings.Far"/> metres; farther, a mask is brought instead (<see cref="NeedOf"/>). The Ambu bag and the
    /// oxygenite come after, where there is air. A conscious player in such a room is told on the radio where to go.
    /// Conscious bots fetch their own mask (vanilla's find safety).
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

        /// <summary>Aboard our subs or at our own outpost: the places whose rooms count as somewhere to take someone.</summary>
        internal static bool Ours(Submarine sub) => WorldState.IsCrewSub(sub) || WorldState.IsOwnOutpost(sub);

        /// <summary>
        /// Able to help: available as everywhere (on or docked to the main sub), or able and at our own outpost while the
        /// sub is away (WorldState.IsAvailable leaves out everyone there then, and nobody was sent to the suffocating).
        /// </summary>
        private static bool CanHelp(Character c) => WorldState.IsAvailable(c) || (WorldState.IsAble(c) && WorldState.IsOwnOutpost(c.Submarine));

        /// <summary>Worn gear with oxygen in it.</summary>
        private static bool HasAir(Character c) => DivingGear.WornDivingGear(c, out float level) != null && level > EmptyTank;

        private static bool Breathable(Hull hull) =>
            hull != null && !hull.Removed && Breathable(hull.OxygenPercentage, hull.WaterPercentage, hull.FireSources.Count > 0, hull.LethalPressure > 0f, Settings.Breathe);

        /// <summary>
        /// The nearest breathable room of ours to the patient (straight line, px) that can be walked to (on the patient's
        /// sub or one docked to it: never across open water), left out the rooms the rescuer can't reach or a drag gave up on.
        /// </summary>
        private static (Hull Hull, float Distance) NearestAir(Character patient, Character rescuer, double now)
        {
            if (airTargets.TryGetValue(patient, out var cached) && now - cached.At < AirCacheTime && (cached.Hull == null || Breathable(cached.Hull)))
            {
                return (cached.Hull, cached.Distance);
            }
            var unreachable = (rescuer?.AIController as HumanAIController)?.UnreachableHulls;
            var here = patient.Submarine;
            Hull best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (var hull in Hull.HullList)
            {
                if (hull == patient.CurrentHull || hull.Submarine == null || here == null || !Breathable(hull) || !Ours(hull.Submarine) || !hull.Submarine.IsConnectedTo(here)) { continue; }
                if (unreachable != null && unreachable.Contains(hull)) { continue; }
                if (blockedRooms.TryGetValue((patient, hull), out double until) && now < until) { continue; }
                float distance = Vector2.Distance(patient.WorldPosition, hull.WorldPosition);
                if (distance >= bestDistance) { continue; }
                bestDistance = distance;
                best = hull;
            }
            if (airTargets.Count > 64) { airTargets.Clear(); }
            airTargets[patient] = (best, bestDistance, now);
            return (best, bestDistance);
        }

        /// <summary>
        /// Prefix of AIObjectiveRescue.Act (after the treatment bed's): a downed patient in a room without air, aboard or at
        /// our outpost, is dragged to the nearest breathable room first. Vanilla's own drag does it once it has a safe room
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
                if (!Config.IsManagedBot(rescuer) || rescuer.Submarine == null || patient.CurrentHull is not Hull room || !Ours(room.Submarine)) { return; }
                if (!Airless(room.OxygenPercentage, patient.AnimController.HeadInWater) || HasAir(patient)) { return; }
                double now = Timing.TotalTime;
                var current = __instance.safeHull;
                assigned.TryGetValue(__instance, out var mine);
                if (mine != null && current == mine && Breathable(mine)) { return; }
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
                        DebugConsole.NewMessage($"[CWP 互助] {rescuer.Name} 拖不到 {Storage.HullName(mine)}（{tries + 1} 次）→ 換一個有空氣的房間或送面罩", Color.Orange);
                    }
                    assigned.Remove(__instance);
                }
                var (target, distance) = NearestAir(patient, rescuer, now);
                if (PlanAir(true, false, true, patient.IsPlayer, distance, Settings.Far * 100f) != AirPlan.Drag) { return; }
                __instance.safeHull = target;
                if (assigned.Count > 64) { assigned.Clear(); }
                assigned[__instance] = target;
                if (dragSaid.TryGetValue(patient, out double said) && now - said < 30.0) { return; }
                dragSaid[patient] = now;
                drags++;
                DebugConsole.NewMessage($"[CWP 互助] {rescuer.Name}：{patient.Name} 倒在沒有空氣的 {Storage.HullName(room)}（氧氣 {room.OxygenPercentage:0}%）→ " +
                    $"先拖到 {Storage.HullName(target)}（氧氣 {target.OxygenPercentage:0}%，約 {distance / 100f:0} 公尺），再急救", Color.LightBlue);
                Speech.Say(rescuer, Talk.Report, Topic.Buddy, $"{patient.DisplayName}那裡沒有空氣，我先把他拖到{Storage.HullName(target)}！", $"cwptoair{patient.ID}", 30f, crew: true);
            }
            catch (Exception e) { ModLog.Error("BuddyAid.ToAir", e); }
        }

        /// <summary>cwp_status: how often a downed crewmate was dragged to air first.</summary>
        internal static string AirSummary() => !Settings.ToAir ? "先送到有空氣處：關閉" : $"先送到有空氣處：{drags} 次";

        /// <summary>
        /// Once a second: a conscious player losing breath in a room without air, aboard or at our outpost, and no air of
        /// their own, is told where the nearest breathable room is (at most every <see cref="TellEvery"/> seconds).
        /// A mask is brought to them as well (<see cref="NeedOf"/>).
        /// </summary>
        private static void TellPlayers(double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsPlayer || c.IsDead || c.IsIncapacitated || !c.NeedsAir || !c.IsLowInOxygen || c.CurrentHull is not Hull room || !Ours(room.Submarine)) { continue; }
                bool airless = Airless(room.OxygenPercentage, c.AnimController.HeadInWater);
                var (target, distance) = airless ? NearestAir(c, null, now) : (null, float.PositiveInfinity);
                if (PlanAir(airless, HasAir(c), false, true, distance, Settings.Far * 100f) != AirPlan.Tell) { continue; }
                string where = target == null ? (Submarine.MainSub is Submarine main && room.Submarine.IsConnectedTo(main) ? "快回船上" : "附近沒有有空氣的房間")
                    : $"快到{Storage.HullName(target)}（氧氣 {target.OxygenPercentage:0}%，約 {distance / 100f:0} 公尺）";
                var speaker = Speech.Anyone(b => b.Submarine == c.Submarine);
                if (Speech.Say(speaker, Talk.Alert, Topic.Buddy, $"{c.DisplayName}，{Storage.HullName(room)}沒有空氣（{room.OxygenPercentage:0}%）！{where}，或戴上面罩！",
                    $"cwptellair{c.ID}", TellEvery, crew: true))
                {
                    DebugConsole.NewMessage($"[CWP 互助] {c.Name} 在沒有空氣的 {Storage.HullName(room)}（氧氣 {room.OxygenPercentage:0}%，自己的氧氣 {c.Oxygen:0}）→ 用無線電叫他{where}", Color.Orange);
                }
            }
        }
    }
}
