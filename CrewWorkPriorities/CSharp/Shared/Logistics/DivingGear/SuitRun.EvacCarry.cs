// 2.22.6 K4 (SPEC-2.22.6 §3.8, C9; ROADMAP §5.x, the 2.22.3 known issue "evacuation drops the casualty"; APPROX A48 drag speed).
// evaccarry (retired 2.22.9: always on): a bot that drags someone and so can't run (Character.CanRunWhileDragging, official v1.15.40.0
// Character.cs:2306-2312) times its walk out at drag speed: vanilla's walk (AnimController.GetCurrentSpeed(false),
// AnimController.cs:305) slowed by Clamp(its mass / the patient's, 0.5, 1) as HumanoidAnimController.DragCharacter does
// (HumanoidAnimController.cs:1565-1567) (REFERENCES R67, derived); the evacuation then starts early enough for both. When it
// starts, a Carry lease, or a Treat lease whose holder drags that patient now, is kept if the bot's own path (the carry's)
// leaves the lethal room before the room's clock at drag speed (else the evacuation's walk out, timed at drag speed): the
// bot goes on dragging (no urgent run while it does: vanilla's AIObjectiveRescue lets go of the patient when another
// objective takes over, OnDeselected → DeselectCharacter), every second re-judged in the room it is in; no longer in time,
// the carry is released as 撤離 and the bot runs. The evacuation's stake is 1 + the carried patient; the line evac.carry is
// said once per room. Counters for the round line and self-check 撤離 (a) (DroppedInTime must stay 0).
// 2.22.6 review: a bot that only holds a patient while it treats in place (vanilla's GiveTreatment selects the patient and
// stops: CanRunWhileDragging is false for any selected character) is not carrying anyone out; a carry is kept only when the
// patient is down and the bot's own path leaves the room (no fallback to the evacuation's walk), and that path is weighed
// like the evacuation's own (climbing ×2.5, swimming ×1.5: SuitRun.Rooms.Inside). The zero margin against the room's clock
// is the spec's (§3.8); the evacuation itself starts evacmargin early.
// 2.22.9 K4 (SPEC-2.22.9 §3.9, §8.y): a kept carry in time also holds the carrier's own dive trip (DivingGear.CarryHold.cs):
// a suit or tank trip at DivePriority (59.6) outranks the rescue, and vanilla's AIObjectiveRescue.OnDeselected deselects the
// dragged character (decompiled DedicatedServer 1.15.40.0 AIObjectiveRescue.OnDeselected; official v1.15.40.0
// AIObjectiveGetItem.cs:309-312 selects and deselects a character target the same way; REFERENCES R132, idea only).
// "In time" is judged on the carrier's own clock, never only the patient's: CarryInTime below.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The evacuation that keeps its casualty (2.22.6 §3.8, C9; evaccarry retired 2.22.9, always on).</summary>
    internal static partial class SuitRun
    {
        /// <summary>Carries kept through an evacuation this round (the 撤離 round line's c).</summary>
        internal static int CarriesKept { get => Mine.CarriesKept; private set => Mine.CarriesKept = value; }

        /// <summary>Carries released by an evacuation this round (the 撤離 round line's dp).</summary>
        internal static int CarriesDropped { get => Mine.CarriesDropped; private set => Mine.CarriesDropped = value; }

        /// <summary>Carries released although their route led out in time at drag speed (self-check 撤離 (a): must stay 0).</summary>
        internal static int DroppedInTime { get => Mine.DroppedInTime; private set => Mine.DroppedInTime = value; }

        /// <summary>The character <paramref name="c"/> drags and that keeps it from running (null: none, or it may run).</summary>
        private static Character Dragged(Character c) => c?.SelectedCharacter is Character t && !c.CanRunWhileDragging() ? t : null;

        /// <summary>
        /// Drag speed (APPROX A48): vanilla's walk speed (no running while dragging), slowed by Clamp(mass / patient's mass,
        /// 0.5, 1) as vanilla's drag does when it pulls by the torso.
        /// </summary>
        private static float DragSpeed(Character c, Character patient)
        {
            float walk = c.AnimController.GetCurrentSpeed(useMaxSpeed: false);
            float share = patient.Mass > 0f ? MathHelper.Clamp(c.Mass / patient.Mass, 0.5f, 1f) : 1f;
            return Math.Max(0.1f, walk * share);
        }

        /// <summary>The evacuation's speed for <paramref name="c"/>: drag speed while it drags someone and can't run, else its run speed.</summary>
        private static float EvacSpeed(Character c) => Dragged(c) is Character t ? DragSpeed(c, t) : Speed(c);

        /// <summary>
        /// The evacuating <paramref name="bot"/> keeps <paramref name="lease"/> (a Carry, or a Treat whose holder drags the
        /// patient now): its route leaves the lethal room within <paramref name="lethal"/> seconds at drag speed.
        /// <paramref name="why"/>: the journal's words either way.
        /// </summary>
        internal static bool KeepsCarry(Character bot, BoardLease lease, float lethal, out string why)
        {
            why = null;
            if (bot == null || lease == null || !lease.Live || lease.Kind is not (WorkKind.Carry or WorkKind.Treat)) { return false; }
            var patient = PatientOf(lease);
            if (patient == null || Dragged(bot) != patient)
            {
                why = "沒在拖病人";
                return false;
            }
            if (!patient.IsIncapacitated)
            {
                why = "病人醒著，是在原地治療，不是拖走";
                return false;
            }
            return InTime(bot, patient, lethal, out why);
        }

        /// <summary>The patient of a Carry or Treat lease (its key's target), null: none.</summary>
        private static Character PatientOf(BoardLease lease) =>
            lease != null && lease.Kind is WorkKind.Carry or WorkKind.Treat ? Entity.FindEntityByID((ushort)lease.Key.Target) as Character : null;

        /// <summary>Out of the room with the patient before <paramref name="lethal"/> at drag speed; <paramref name="why"/> says the seconds.</summary>
        private static bool InTime(Character bot, Character patient, float lethal, out string why)
        {
            if (float.IsPositiveInfinity(lethal))
            {
                why = "這裡沒有水壓時限";
                return true;
            }
            float seconds = OutSeconds(bot, patient);
            if (float.IsNaN(seconds) || float.IsInfinity(seconds))
            {
                why = "沒有往房外走的路（在原地治療，或不知道怎麼拖出去）";
                return false;
            }
            bool inTime = float.IsInfinity(lethal) || seconds < lethal;
            why = inTime ? $"拖人走出去 {seconds:0} 秒" : $"拖人走出去 {seconds:0} 秒，來不及（{Math.Max(0f, lethal):0} 秒）";
            return inTime;
        }

        /// <summary>
        /// Seconds until the bot is out of its room dragging the patient: along the path it walks now (the carry's) to the first
        /// node in another room, weighed as the evacuation's walk is (<see cref="Inside"/>). NaN: no such path (it stays in
        /// the room, is finished, or there is none: treating in place is no carry).
        /// </summary>
        private static float OutSeconds(Character bot, Character patient)
        {
            var room = bot.CurrentHull;
            var path = (bot.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            if (room == null || path == null || path.Unreachable || path.Finished || path.CurrentNode == null) { return float.NaN; }
            float speed = DragSpeed(bot, patient);
            float px = Inside(room, bot.WorldPosition, path.CurrentNode.WorldPosition);
            if (path.CurrentNode.CurrentHull != room) { return Seconds(px, speed); }
            for (int i = Math.Max(1, path.CurrentIndex + 1); i < path.Nodes.Count; i++)
            {
                px += Inside(room, path.Nodes[i - 1].WorldPosition, path.Nodes[i].WorldPosition);
                if (path.Nodes[i].CurrentHull != room) { return Seconds(px, speed); }
            }
            return float.NaN;
        }

        /// <summary>
        /// 2.22.9 (SPEC-2.22.9 §3.9, §8.y): <paramref name="bot"/> keeps an evacuation carry (<see cref="KeepsCarry"/> kept it,
        /// <see cref="CarryTick"/> re-judges it every second), still drags its patient out, and is in time on its own clock:
        /// not short of air itself (CharacterHealth.OxygenAmount below 100, vanilla's IsLowInOxygen), its head not under water
        /// without diving gear, and out of the room with the patient (<see cref="OutSeconds"/>) at least evacmargin before its
        /// room's lethal clock. DivingGear then holds its own dive trip. No allocation (DivingGear's tick).
        /// </summary>
        internal static bool CarryInTime(Character bot)
        {
            if (!On || bot == null || !evacs.TryGetValue(bot, out var e) || e.Carry == null || !e.Carry.Live || e.Carried == null) { return false; }
            if (Dragged(bot) != e.Carried || bot.IsLowInOxygen || (bot.AnimController.HeadInWater && !HumanAIController.HasDivingGear(bot))) { return false; }
            float carry = OutSeconds(bot, e.Carried);
            if (float.IsNaN(carry) || float.IsInfinity(carry)) { return false; }
            return carry + Fixes.EvacMargin.Value < Lethal(bot.CurrentHull);
        }

        /// <summary>The patient <paramref name="bot"/> carries out in its evacuation now (null: none, or the carry ended).</summary>
        internal static Character CarriedBy(Character bot) =>
            bot != null && evacs.TryGetValue(bot, out var e) && e.Carry != null && e.Carry.Live ? e.Carried : null;

        /// <summary>
        /// The seconds <paramref name="bot"/> still needs to get its carried patient out of its room (NaN: no carry, or no way
        /// out); and in <paramref name="lethal"/> its room's lethal clock, the carrier's own (+infinity: none).
        /// </summary>
        internal static float CarryLeft(Character bot, out float lethal)
        {
            lethal = bot == null ? 0f : Lethal(bot.CurrentHull);
            return CarriedBy(bot) is Character patient && Dragged(bot) == patient ? OutSeconds(bot, patient) : float.NaN;
        }

        /// <summary>The seconds the kept carry needs to get out (for the start's log line).</summary>
        private static float CarrySeconds(Character c, Evac e) => e.Carried != null ? OutSeconds(c, e.Carried) : float.NaN;

        /// <summary>
        /// The bot starts to evacuate: every lease but its own needs (pinned) is released as Preempted "撤離", except a casualty
        /// it drags out in time (<see cref="KeepsCarry"/>), which it keeps. A dragged casualty let go is counted
        /// (and, against the rule, one let go although it was in time: <see cref="DroppedInTime"/>). Returns the released leases.
        /// </summary>
        private static List<BoardLease> EvacRelease(Character c, Evac e)
        {
            var dropped = new List<BoardLease>();
            foreach (var l in Leases.All(c))
            {
                if (l.Hold != LeaseHold.Pinned) { dropped.Add(l); }
            }
            float lethal = Lethal(e.Room);
            foreach (var l in dropped)
            {
                if (!KeepsCarry(c, l, lethal, out string why)) { continue; }
                e.Carry = l;
                e.Carried = PatientOf(l);
                CarriesKept++;
                dropped.Remove(l);
                break;
            }
            foreach (var l in dropped)
            {
                var patient = PatientOf(l);
                if (patient == null || Dragged(c) != patient) { continue; }
                CarriesDropped++;
                if (patient.IsIncapacitated && InTime(c, patient, lethal, out string why))
                {
                    DroppedInTime++;
                    Log.Problem(LogArea.Damage, $"[CWP 撤離] {c.Name} 放下 {patient.Name} 先撤，但{why}，原本來得及（自檢 撤離 (a)）", Color.Red);
                }
            }
            if (dropped.Count > 0) { Leases.ReleaseWhere(l => l.Bot == c && l.Hold != LeaseHold.Pinned && l != e.Carry, LeaseEnd.Preempted, "撤離"); }
            return dropped;
        }

        /// <summary>
        /// A second of a kept carry: the lease ended or the bot no longer drags the patient (delivered, or let go): the carry is
        /// over and the evacuation goes on; still dragging: in time out of the room it is in now, else released as 撤離 (the bot
        /// runs, the patient keeps the evacuation's stake through the plan).
        /// </summary>
        private static void CarryTick(Character c, Evac e)
        {
            var l = e.Carry;
            var patient = e.Carried;
            if (!l.Live || patient == null || Dragged(c) != patient)
            {
                e.Carry = null;
                Log.Detail(LogArea.Damage, $"[CWP 撤離] {c.Name}：帶著 {patient?.Name} 的拖行結束（{(l.Live ? "沒在拖了" : "工作結束")}）→ 照撤離走", Color.LightBlue);
                return;
            }
            if (InTime(c, patient, Lethal(c.CurrentHull), out string why)) { return; }
            e.Carry = null;
            CarriesDropped++;
            Leases.Release(l, LeaseEnd.Preempted, "撤離");
            Log.Key(LogArea.Damage, $"[CWP 撤離] {c.Name}：拖著 {patient.Name} {why} → 放下先撤", Color.Orange);
        }

        /// <summary>The line evac.carry, once per (bot, room): a Ship line with the stake of both lives (1 + the carried patient).</summary>
        private static void SayCarry(Character c, Evac e, string room)
        {
            if (!evacTold.Add((c, e.Room, false))) { return; }
            string line = Lines.Get("evac.carry", "[room]快撐不住了，我帶著[patient]一起撤！", ("room", room), ("patient", e.Carried.Name));
            Speech.Say(c, Talk.Report, Topic.Diving, line, "cwpevaccarry", $"evaccarry:{c.ID}:{e.Room?.ID ?? 0}", new Stake(Layer.Ship, 2f, 1f, 0f), 60f);
        }

        /// <summary>Round start: the counters.</summary>
        private static void ResetCarry() => CarriesKept = CarriesDropped = DroppedInTime = 0;
    }
}
