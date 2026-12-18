using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Our crew and the lanes (2.22.0.2, &lt;CombatFixes muzzlelanes lanerescue&gt;): a managed bot out in the water inside a
    /// lane tells a player at that turret (once in a while) "[玩家]，我在砲口前面，先別開砲！", plans its way again (outside
    /// nodes in a lane cost as much as lethal pressure) and, unless it is out there for a reason (a rescue, an escort, an
    /// order, cutting its way in), comes back aboard. A rescue of someone lying in a lane whose shots nothing holds (a
    /// player's with playerguard off) waits and asks the gunner once; with the guard on it goes, and the rescuer says so.
    /// </summary>
    internal static partial class FiringLanes
    {
        /// <summary>The "don't fire" line per bot at most this often (s).</summary>
        private const float SayAgain = 30f;
        /// <summary>A bot in a lane plans its way again at most this often (s).</summary>
        private const double Replan = 3.0;

        private static readonly Dictionary<Character, double> replanned = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> laneNoted = new Dictionary<Character, double>();

        private static void ResetCrew()
        {
            replanned.Clear();
            laneNoted.Clear();
        }

        /// <summary>Per bot from the heartbeat: out in the water in a lane → say it to the player, plan again, come in.</summary>
        private static void Tick(AIObjectiveManager manager, Character bot)
        {
            if (!Config.IsAuthority || !Config.Enabled || !Fixes.MuzzleLanes.On || bot == null || !Config.IsManagedBot(bot) || bot.IsIncapacitated) { return; }
            if (Active().Count == 0 || !Exposed(bot)) { return; }
            var lane = LaneHolding(bot);
            // 2.22.6.1 H5 (lanewall): out of its room's rectangle but behind an intact wall from the lane: not out there.
            if (lane == null || !Exposed(bot, lane.Nearest(bot.WorldPosition))) { return; }
            double now = Timing.TotalTime;
            if (!laneNoted.TryGetValue(bot, out double noted) || now - noted >= SayAgain)
            {
                laneNoted[bot] = now;
                Audit.Count(Mechanism, "船員在射線上");
                Journal.Note(Tag, $"{bot.Name} 在船外 {Describe(lane)} 的射線上（離砲塔 {Metres(Vector2.Distance(bot.WorldPosition, lane.From))} 公尺）→ " +
                    (lane.Player ? "叫玩家先別開砲、" : "") + "改走射線外的路" + (Busy(manager, bot) ? "" : "、回船內"), always: true);
                if (lane.Player)
                {
                    Speech.Say(bot, Talk.Alert, Topic.FriendlyFire, Lines.Get("combat.lane.muzzle", "[player]，我在砲口前面，先別開砲！", ("player", lane.User.Name)),
                        $"cwplanemuzzle{bot.ID}", SayAgain);
                }
            }
            // Outside nodes in a lane now cost more: plan the way again (the lane may have swung onto the old one).
            if (bot.AIController is HumanAIController ai && ai.PathSteering?.CurrentPath is SteeringPath path && !path.Finished &&
                (!replanned.TryGetValue(bot, out double last) || now - last >= Replan))
            {
                replanned[bot] = now;
                ai.PathSteering.ResetPath();
            }
            if (!Busy(manager, bot))
            {
                Stranded.SendHome(manager, bot, $"在 {Describe(lane)} 的射線上（muzzlelanes）", Lines.Get("combat.lane.back", "我在砲口前面，先回船內！"));
            }
        }

        /// <summary>Out there for a reason that isn't ours to end: a rescue, an escort at work, an order, cutting its way in.</summary>
        private static bool Busy(AIObjectiveManager manager, Character bot) =>
            OutsideRescue.IsRescuer(bot) || SelfRescue.IsBreaching(bot) || Escort.HasActiveOrders(manager) ||
            (Escort.Of(manager) is AIObjectiveEscort escort && !escort.OnStandby && !escort.Idle);

        /// <summary>
        /// Why a rescue of <paramref name="patient"/> (out in the water) waits now: it lies in a lane whose shots nothing holds
        /// (a player's with playerguard off, a turret no managed bot operates). The gunner is asked once over the radio by the
        /// nearest of our bots who can speak. Null: go (a guarded lane holds the shots; the rescuer says so, <see cref="Announce"/>).
        /// </summary>
        internal static string RescueHold(Character patient)
        {
            if (!Fixes.LaneRescue.On || patient == null || !Config.IsAuthority) { return null; }
            var lane = LaneHolding(patient, unguardedOnly: true);
            if (lane == null) { return null; }
            Audit.Count(Mechanism, "救人等射線");
            var speaker = NearestSpeaker(patient.WorldPosition);
            if (speaker != null) { AskHoldFire(speaker, lane, patient); }
            return $"等待：{patient.Name} 在 {Describe(lane)} 的射線上，那座砲沒有防誤傷";
        }

        /// <summary>A rescuer sent out to someone in a player's lane says so: "[玩家]，我要出去救 X，先別開砲！" (once per patient and 30 s).</summary>
        internal static void Announce(Character rescuer, Character patient)
        {
            if (!Fixes.LaneRescue.On || rescuer == null || patient == null) { return; }
            var lane = LaneHolding(patient);
            if (lane == null || !lane.Player) { return; }
            AskHoldFire(rescuer, lane, patient);
        }

        /// <summary>The radio line asking the gunner of <paramref name="lane"/> to hold fire for a rescue.</summary>
        private static void AskHoldFire(Character speaker, Lane lane, Character patient)
        {
            string text = lane.Player
                ? Lines.Get("combat.lane.rescue", "[player]，我要出去救[name]，先別開砲！", ("player", lane.User.Name), ("name", patient.DisplayName))
                : Lines.Get("combat.lane.rescue.bot", "[player]，[name]在你的砲口前面，先別開砲，我要出去救人！", ("player", lane.User.Name), ("name", patient.DisplayName));
            if (Speech.Say(speaker, Talk.Alert, Topic.FriendlyFire, text, $"cwplanerescue{patient.ID}", SayAgain, crew: true))
            {
                Journal.Note(Tag, $"{speaker.Name} 要出去救 {patient.Name}，{Describe(lane)} → 請砲手先別開砲", always: true);
            }
        }

        /// <summary>The managed bot nearest to a point that can speak now (null: none).</summary>
        private static Character NearestSpeaker(Vector2 point)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !Speech.CanSpeak(c)) { continue; }
                float d = Vector2.DistanceSquared(c.WorldPosition, point);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = c;
                }
            }
            return best;
        }
    }
}
