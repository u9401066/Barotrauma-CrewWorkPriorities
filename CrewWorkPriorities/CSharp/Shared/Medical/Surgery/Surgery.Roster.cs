// 2.21.1 (7a, <CareFixes surgeryroster>): who operates, closes, examines and reports through the roster.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Surgery's free tests through the roster (2.21.1, 7a): the surgeon, the one who closes a patient left open, the medic
    /// whose scanner examines in passing and the one who says a patient is ready by the bed are asked through
    /// RosterSweep.Free with Life work at the patient's room. A tethered bot (the reactor warden) goes only by the life
    /// floor (nobody else could, by the site's whole test): it hands its tether over (RosterSweep.LifeFloor) and says so on
    /// the radio ("先去開刀，反應爐交給[who]。"), naming whoever holds the tether's task a few seconds later. Off: 2.21.0.
    /// </summary>
    internal static partial class Surgery
    {
        private const string SurgeonSite = "Surgery.PickSurgeon", CloserSite = "Surgery.PickCloser", ExamSite = "Surgery.Examine", ReadySite = "Surgery.BedReady";
        /// <summary>Seconds after a hand-over the line waits for someone to take the tether's task before it says nobody did.</summary>
        private const double HandoffWait = 5.0;

        /// <summary>A tether handed over for an operation: its task's key, its label and when (the line is said once someone holds it, or after <see cref="HandoffWait"/>).</summary>
        private static readonly Dictionary<Character, (WorkKey Key, string Label, double At)> handoffs = new Dictionary<Character, (WorkKey, string, double)>();

        /// <summary>
        /// Surgery's need: work in the patient's room, on the main sub, both hands (orders, wounds and tools stay the site's own
        /// gates). Life when <paramref name="life"/> (an urgent operation, a patient with a death clock, one left open), else
        /// Support: an operation that can wait never reaches the life floor, so it never takes the reactor's warden.
        /// </summary>
        private static FreeNeed SurgeryNeed(Character p, bool life) =>
            FreeNeed.Legacy(float.NaN, FreeClaims.None, FreeFlags.MainSub | FreeFlags.BothHands | FreeFlags.AllowOrdered, p?.CurrentHull, life ? WorkClass.Life : WorkClass.Support);

        /// <summary>The patient has a death clock (Triage: finite seconds to death).</summary>
        private static bool Dying(Character p) => p != null && !double.IsInfinity(Triage.Of(p).Death) && !double.IsNaN(Triage.Of(p).Death);

        /// <summary>
        /// Why this bot isn't free for a surgery site (null: it is): a tether outside the life floor's pass, else the roster
        /// (the site's old verdict, <paramref name="legacy"/>, decides while the board isn't active).
        /// </summary>
        private static string RosterWhyNot(Character m, in FreeNeed need, string site, bool legacy)
        {
            if (WorkBoard.Active && Leases.TetherOf(m) != null && (need.Flags & FreeFlags.LifeFloor) == 0) { return $"{Roster.TetherReason(m)}（只在沒有別人時去）"; }
            return RosterSweep.Free(m, need, site, legacy) ? null : WorkBoard.Active ? Roster.WhyNot(m, need) ?? "名冊說沒空" : "不能行動";
        }

        /// <summary>
        /// The nearest caregiver who passes the free test and every gate (<see cref="SurgeonGate"/>); <paramref name="chosenPlan"/>
        /// is what it can do, <paramref name="best"/> the first reason against. With the switch on through the roster and
        /// the life floor (a warden picked hands its tether over); off, 2.21.0's own test.
        /// </summary>
        private static Character PickSurgeon(Character p, OpPlan plan, MedicalKnowledge.SurgeryRulesRow rules, double now, out OpPlan chosenPlan, out string best)
        {
            OpPlan picked = null;
            string first = null;
            var candidates = Character.CharacterList.Where(c => c != p && Config.IsManagedBot(c) && WorldState.IsCaregiver(c) && WorldState.IsAvailable(c))
                .OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, p.WorldPosition)).ToList();
            Character chosen = null;
            if (!Fixes.SurgeryRoster.On)
            {
                foreach (var m in candidates)
                {
                    string no = SurgeonGate(m, p, plan, rules, out var restricted);
                    if (no == null) { (chosen, picked) = (m, restricted); break; }
                    first ??= $"{m.Name}：{no}";
                }
            }
            else
            {
                BoardLease tether = null;
                chosen = RosterSweep.PickWithFloor(SurgeryNeed(p, plan.Urgent || Dying(p)), SurgeonSite, need =>
                {
                    foreach (var m in candidates)
                    {
                        string no = RosterWhyNot(m, need, SurgeonSite, WorldState.HasHands(m, both: true)) ?? SurgeonGate(m, p, plan, rules, out picked);
                        if (no == null) { tether = Leases.TetherOf(m); return m; }
                        first ??= $"{m.Name}：{no}";
                    }
                    return null;
                });
                NoteHandoff(chosen, tether, SurgeonSite, now);
            }
            chosenPlan = picked;
            best = first;
            return chosen;
        }

        /// <summary>
        /// Who closes a patient left open: a caregiver first, then the nearest, with the skill and a suture, not busy with
        /// another operation; through the roster with the switch on (a warden only by the life floor), else 2.21.0's test.
        /// </summary>
        private static Character PickCloser(Character p, MedicalKnowledge.SurgeryRulesRow rules, double now)
        {
            bool Gate(Character c) => c.AIController is HumanAIController ai && ai.ObjectiveManager.CurrentOrder == null && !Casualty.IsWounded(c) &&
                !ops.Values.Any(o => o.Hands == c && !o.Finished) && NtBridge.SurgerySkill(c) >= System.Math.Max(rules.CloseSkill, Settings.SkillOpen) &&
                RescueGate.ReachableCount(rules.Close, c) > 0;
            var candidates = Character.CharacterList.Where(c => c != p && Config.IsManagedBot(c))
                .OrderBy(c => WorldState.IsCaregiver(c) ? 0 : 1).ThenBy(c => Vector2.DistanceSquared(c.WorldPosition, p.WorldPosition)).ToList();
            if (!Fixes.SurgeryRoster.On)
            {
                return candidates.FirstOrDefault(c => WorldState.IsAvailable(c) && WorldState.HasHands(c, both: true) && Gate(c));
            }
            BoardLease tether = null;
            var closer = RosterSweep.PickWithFloor(SurgeryNeed(p, life: true), CloserSite, need =>
            {
                foreach (var c in candidates)
                {
                    if (RosterWhyNot(c, need, CloserSite, WorldState.IsAvailable(c) && WorldState.HasHands(c, both: true)) == null && Gate(c))
                    {
                        tether = Leases.TetherOf(c);
                        return c;
                    }
                }
                return null;
            });
            NoteHandoff(closer, tether, CloserSite, now);
            return closer;
        }

        /// <summary>A caregiver whose scanner may examine patients in passing now (the roster's free test with the switch on; it goes nowhere for it).</summary>
        private static bool ExamFree(Character m)
        {
            bool legacy = WorldState.IsAvailable(m);
            if (!Fixes.SurgeryRoster.On) { return legacy; }
            return RosterSweep.Free(m, FreeNeed.Legacy(float.NaN, FreeClaims.None, FreeFlags.MainSub | FreeFlags.AllowOrdered, null, WorkClass.Support), ExamSite, legacy);
        }

        /// <summary>
        /// Who says a patient is ready for surgery by the bed: a caregiver the roster finds free for the operation (one who
        /// would come), else 2.21.0's first able caregiver (the news is said either way).
        /// </summary>
        private static Character ReadySpeaker(Character patient)
        {
            bool Able(Character c) => Config.IsManagedBot(c) && WorldState.IsCaregiver(c) && !c.IsIncapacitated;
            // The board not active: no roster to ask, 2.21.0's speaker (cwp_board off speaks as before).
            if (!Fixes.SurgeryRoster.On || !WorkBoard.Active) { return Character.CharacterList.FirstOrDefault(Able); }
            var need = SurgeryNeed(patient, Dying(patient));
            return Character.CharacterList.FirstOrDefault(c => Able(c) && c != patient && RosterWhyNot(c, need, ReadySite, WorldState.IsAvailable(c) && WorldState.HasHands(c, both: true)) == null)
                ?? Character.CharacterList.FirstOrDefault(Able);
        }

        /// <summary>The pick held a tether when it was made (the life floor handed it over): the radio line waits for its next holder.</summary>
        private static void NoteHandoff(Character bot, BoardLease tether, string site, double now)
        {
            if (bot == null || tether == null) { return; }
            // PickWithFloor hands it over itself; one still held (asked outside its second pass) is handed over here.
            if (Leases.TetherOf(bot) == tether) { RosterSweep.LifeFloor(bot, site); }
            if (handoffs.Count > 16) { handoffs.Clear(); }
            handoffs[bot] = (tether.Key, tether.Label, now);
            Audit.Count(Audit.Mechanism.Surgery, "顧爐的人去開刀（生命底線）");
        }

        /// <summary>
        /// Once a second: a warden that went to operate says who took its tether's task ("先去開刀，反應爐交給[who]。"), or after
        /// <see cref="HandoffWait"/> s that it was handed over ("先去開刀，反應爐先交出去。"); one that got the task straight back
        /// says nothing (one console line names the warden's bid).
        /// </summary>
        private static void SayHandoffs(double now)
        {
            if (handoffs.Count == 0) { return; }
            foreach (var (bot, h) in handoffs.ToList())
            {
                var next = Leases.Holder(h.Key)?.Bot;
                bool named = next != null && next != bot;
                if (!named && next != bot && now - h.At < HandoffWait) { continue; }
                handoffs.Remove(bot);
                if (bot.Removed || bot.IsDead) { continue; }
                if (next == bot)
                {
                    // The warden's bid gave the tether straight back (it was nearest the reactor): nothing was handed over, nothing to say.
                    Audit.Count(Audit.Mechanism.Surgery, "交出栓繩又接回");
                    DebugConsole.NewMessage($"[CWP 手術] {bot.Name} 交出{h.Label}後又接回來了（機制：燃料留守的出價），不說交接", Color.LightBlue);
                    continue;
                }
                string text = named ? Lines.Get("care.surgery.handoff", "先去開刀，反應爐交給[who]。", ("who", next.DisplayName))
                    : Lines.Get("care.surgery.handoff.none", "先去開刀，反應爐先交出去。");
                Speech.Say(bot, Talk.Report, Topic.Medic, text, $"cwpophandoff{bot.ID}", 60f);
                DebugConsole.NewMessage($"[CWP 手術] {bot.Name} 去開刀，{h.Label}{(named ? $"交給 {next.Name}" : "交出去了（還沒有人接）")}（機制：名冊生命底線）", Color.LightBlue);
            }
        }
    }
}
