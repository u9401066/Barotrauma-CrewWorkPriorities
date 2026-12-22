// 2.25.1 (the owner's decision of 2026-12-23, replacing "a downed player is never moved" of 2.21.2): bots carry a downed player to a
// bed or operating table (<Surgery carryplayers>, "Your call" tab, shipped on; off: treated and operated on where he lies). He
// goes the way a downed bot goes (Surgery.Needs Evaluate, AIObjectiveToBed, the stretcher), so the same rules hold: an arrest,
// missing breath and heavy bleeding first, a dry way without fire or enemies, a clock that allows the trip, one carrier, the
// nearest usable bed on his side of the dock else across it. What is his alone is here: what must be seen to before he is
// picked up, the round's clock, no waiting for a carrier who doesn't come, letting go of a player who wakes up, and asking a
// player nearby when no bot carries him.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>A downed player on the way to a bed (2.25.1).</summary>
    internal static partial class Surgery
    {
        /// <summary>
        /// An operation waits this long (s) for the carry to begin, then it is done where he lies; longer while someone has his
        /// Treat or Carry task: the medic treats first for up to <see cref="TreatFirstFor"/> s and then drags.
        /// </summary>
        private const double CarryWait = 20.0, CarryComing = 45.0;
        /// <summary>A player nearby is asked when nobody has begun to carry for this long (s); with carryplayers off right away.</summary>
        private const double AskCarryAfter = 10.0;
        /// <summary>The same player patient is asked for at most this often (s) and this many times until he is up.</summary>
        private const double AskCarryEvery = 60.0;
        private const int AskCarryTimes = 2;
        /// <summary>A player farther away than this (px, 60 m) isn't asked.</summary>
        private const float AskCarryRange = 6000f;
        /// <summary>A patient a player has hold of counts as moved by him from this far on (px): opening the health window moves nobody.</summary>
        private const float MovedBy = 200f;

        /// <summary>Since when a downed player should go to a bed and nobody carries him yet.</summary>
        private static readonly Dictionary<Character, double> carryDue = new Dictionary<Character, double>();
        /// <summary>When a player was last asked to carry this one, and how often.</summary>
        private static readonly Dictionary<Character, (double At, int Times)> carryAsked = new Dictionary<Character, (double, int)>();

        /// <summary>
        /// Why this player isn't moved (null: he may be): awake he walks himself, down only with carryplayers on.
        /// <paramref name="byPlayer"/>: another player would do it, so the setting doesn't matter.
        /// </summary>
        private static string PlayerStays(Character p, bool byPlayer) =>
            !p.IsIncapacitated ? "是醒著的玩家（只用無線電提醒）" : Settings.CarryPlayers || byPlayer ? null : "是玩家（<Surgery carryplayers> 關著，就地處理）";

        /// <summary>From putting him down by the bed until the first cut there (its effect, the board's grant, the surgeon's step over), and until a bed's ventilation works (s) (APPROX A-25.41).</summary>
        private const double AtTheBed = 10.0, BedBreathes = 2.0;
        /// <summary>An urgent operation until what kills him is stopped: the surgeon comes and gets his tools (20), the opening and the closing stitch (45) (s) (APPROX A-25.41).</summary>
        private const double CutFor = 65.0;
        /// <summary>What needs medicine, blood or a needle and no knife: until it is given by the bed and works (s) (APPROX A-25.41).</summary>
        private const double TreatFor = 20.0;
        /// <summary>A helper who isn't chosen yet needs about this long (s) to get to him.</summary>
        private const double HelperWalks = 10.0;

        /// <summary>
        /// What comes before picking up a downed player (null: nothing). 2.25.2 (review P1): first the time. What Neurotrauma does to
        /// him (Triage.Line), the death forecast and vanilla's round clock (with what the hold may add; it goes on while someone
        /// carries him: Triage.Worker) must all outlast the way to him, the trip, and at the bed the operation when he needs an
        /// urgent one: a torn aorta leaves about 28 s, and 2.25.1 waited up to 45 s for a carrier. Too short: he is treated, and
        /// operated on, where he lies, at once, as before 2.25.1. The table of what that means for each killer: ARCHITECTURE,
        /// "Several players". Then nobody carries before the bleeding is stopped, also the stretcher, which brings no medicine, and
        /// a chest needle that fails is renewed first.
        /// </summary>
        private static string BeforeCarrying(Character p, Character carrier, Plan plan)
        {
            if (!Patients.IsPlayerPatient(p)) { return null; }
            bool urgent = UrgentCut(p, out bool here);
            double trip = Walk(carrier, p) + plan.Eta, there = trip + (plan.Need.Ventilation ? BedBreathes : AtTheBed);
            double done = there + (urgent ? CutFor : 0.0), needed = there + ThereFor(plan.Need, urgent, here);
            double line = Triage.Line(p), death = Triage.Of(p).Death, round = Triage.RoundSpare(p);
            if (Math.Min(line, death) < needed) { return $"約 {Math.Min(line, death):0} 秒後就難救了，搬過去{(here ? "再開刀" : "")}要 {needed:0} 秒，就地處理"; }
            if (round < Math.Max(trip + Settings.Margin, done)) { return $"回合只剩 {round:0} 秒，來不及搬"; }
            if (plan.Need.Ventilation) { return null; }
            if (carrier == null && p.Bleeding > Triage.HeavyBleeding) { return "先止血"; }
            return Triage.WearingOff(p) && (carrier == null || TreatsFirst(p, carrier)) ? "胸腔的針快失效，先補針" : null;
        }

        /// <summary>
        /// He needs an operation that can't wait (medical.xml urgent: an artery, the aorta, internal bleeding, the chest, a stroke), as
        /// far as the crew knows; <paramref name="here"/>: it can begin where he lies now (deep enough out, bots operate, a surgeon has
        /// what it takes).
        /// </summary>
        private static bool UrgentCut(Character p, out bool here)
        {
            double now = Timing.TotalTime;
            if (!urgentCuts.TryGetValue(p, out var known) || now - known.At >= 1.0 || now < known.At)
            {
                bool urgent = MedicalKnowledge.SurgeryRules != null && Settings.Operate && PlanFor(Findings(p, Examined(p)), MedicalKnowledge.Operations, SettingOn, Settings.Procedures).Urgent;
                known = (now, urgent, urgent && SurgeryJobs.On && Settings.InPlace == "unconscious" && MedicalKnowledge.Strongest(p, Unconsciousness) >= 0.5f && NoSurgeonFor(p) == null);
                if (urgentCuts.Count > 16) { urgentCuts.Clear(); }
                urgentCuts[p] = known;
            }
            here = known.Here;
            return known.Urgent;
        }

        /// <summary><see cref="UrgentCut"/>'s answers, a second old at most (every bot that could carry him asks).</summary>
        private static readonly Dictionary<Character, (double At, bool Urgent, bool Here)> urgentCuts = new Dictionary<Character, (double, bool, bool)>();

        /// <summary>
        /// The seconds by the bed that must fit in too: the operation when it could as well be done here now (one that can't begin
        /// here, awake enough to feel it or no surgeon: none, the bed is his chance), else the treatment; nothing for the bed's ventilation, it works by itself.
        /// </summary>
        private static double ThereFor(Need need, bool urgent, bool here) => here ? CutFor : urgent || need?.Ventilation == true ? 0.0 : TreatFor;

        /// <summary>Seconds until the carrier is at him (nobody chosen yet: about <see cref="HelperWalks"/>).</summary>
        private static double Walk(Character carrier, Character p)
        {
            if (carrier == null) { return HelperWalks; }
            if (carrier.SelectedCharacter == p) { return 0.0; }
            float seconds = HullChart.Seconds(carrier, p.CurrentHull, running: true, out _);
            return float.IsInfinity(seconds) || float.IsNaN(seconds) ? HelperWalks : seconds;
        }

        /// <summary>
        /// On the way (<see cref="Worsened"/>): the rest of the trip and the operation no longer fit into what he has left. Not on the
        /// last few steps: by the bed is as good then. Null: they fit.
        /// </summary>
        private static string TooLateToCarry(Character p, Character carrier, float eta, Need need)
        {
            if (!Patients.IsPlayerPatient(p) || eta < LastSteps) { return null; }
            double needed = Walk(carrier, p) + eta + ThereFor(need, UrgentCut(p, out bool here), here), line = Triage.Line(p);
            return line < needed ? $"約 {line:0} 秒後就難救了，還要 {needed:0} 秒" : null;
        }

        /// <summary>This near the bed (s of dragging, vanilla's 5 s allowance included) he is brought there whatever happens.</summary>
        private const float LastSteps = 9f;

        /// <summary>
        /// This downed player goes to a bed first: the way there is fine now (<see cref="Decide"/>), and he hasn't waited for a
        /// carrier longer than <see cref="CarryWait"/>. False: he is operated on where he lies, as before.
        /// </summary>
        private static bool BedFirst(Character p)
        {
            // Just brought: the bed's own effect (safesurgery) is a moment away, no operation in place now.
            if (JobOf(p) is Job there && Timing.TotalTime - there.Arrived < 5.0) { return true; }
            if (Unmovable(p) != null || Decide(p, null, Examined(p), out _) != Decision.Go) { carryDue.Remove(p); return false; }
            double now = Timing.TotalTime;
            if (!carryDue.TryGetValue(p, out double since)) { carryDue[p] = since = now; }
            return now - since < (Coming(p) ? CarryComing : CarryWait);
        }

        /// <summary>A bot has this patient's Treat or Carry task: someone is with him or on the way.</summary>
        private static bool Coming(Character p) =>
            Leases.Holder(Patients.TreatKey(p)) != null || Leases.Holder(new WorkKey(WorkKind.Carry, p.ID)) != null;

        /// <summary>On the way to a bed. A downed player whose carrier was called away isn't any more after <see cref="CarryWait"/> s (a bot's job keeps waiting for the next one).</summary>
        private static bool OnTheWay(Character p) =>
            JobOf(p) is { Stage: Stage.Moving } job && !(Patients.IsPlayerPatient(p) && job.Carrier == null && Timing.TotalTime - job.Unclaimed > CarryWait);

        /// <summary>Seconds until the operating pass looks at a refused patient again: soon for one just brought to a bed (its effect comes in a moment) and for a downed player.</summary>
        private static double LookAgain(Character p, double now) =>
            (JobOf(p) is Job j && now - j.Arrived < 15.0) || (Patients.IsPlayerPatient(p) && p.IsIncapacitated) ? 2.0 : 10.0;

        /// <summary>
        /// A player holds the patient of a transfer: he has moved them (true: his call, no bed for a while), or only looks at them
        /// or treats them where they are (false: the transfer waits).
        /// </summary>
        private static bool MovedByPlayer(Job job, Character player)
        {
            if (job.HeldBy != player) { (job.HeldBy, job.HeldAt) = (player, job.Patient.WorldPosition); }
            return Vector2.Distance(job.HeldAt, job.Patient.WorldPosition) > MovedBy;
        }

        /// <summary>A player who woke up is let go of at once (off the ladder, where he would fall).</summary>
        private static void LetGoOfTheAwake(Character holder, Character p)
        {
            if (!Patients.IsPlayerPatient(p) || Players.Helpless(p) || holder.IsClimbing || !HomeScope.IsAtHome(p)) { return; }
            holder.DeselectCharacter();
            Log.Detail(LogArea.Medical, $"[CWP 病床] {p.Name} 醒了 → {holder.Name} 放手", Color.LightGreen);
        }

        /// <summary>
        /// Once a second: a downed player who should go to a bed and whom nobody carries. No bot does it in time, or bots don't
        /// carry players: the nearest player who can is asked by name.
        /// </summary>
        private static void AskPlayersToCarry(double now)
        {
            foreach (var p in Character.CharacterList)
            {
                if (!Patients.IsPlayerPatient(p)) { continue; }
                if (!p.IsIncapacitated || !Patients.IsCrew(p) || p.CurrentHull == null || !HomeScope.IsAtHome(p))
                {
                    carryDue.Remove(p);
                    if (!p.IsIncapacitated) { carryAsked.Remove(p); }
                    continue;
                }
                if (JobOf(p) is { Stage: not Stage.Moving } or { Carrier: not null } || Evaluate(p, null, Examined(p), out var plan, byPlayer: true) != Decision.Go) { carryDue.Remove(p); continue; }
                if (!carryDue.TryGetValue(p, out double since)) { carryDue[p] = since = now; }
                if (Settings.CarryPlayers && now - since < (Coming(p) ? CarryComing : AskCarryAfter)) { continue; }
                carryAsked.TryGetValue(p, out var asked);
                if (asked.Times >= AskCarryTimes || (asked.Times > 0 && now - asked.At < AskCarryEvery)) { continue; }
                if (Players.NearestAble(p.WorldPosition, c => MayAskToCarry(c, p)) is not Character player || NearestBot(p) is not Character speaker) { continue; }
                if (!Speech.Say(speaker, Talk.Help, Topic.Medic, Lines.Get("care.carry.ask", "[player]，[patient]倒在[room]，把人拖到[bed]的病床旁，我們才好救！",
                    ("player", player.DisplayName), ("patient", p.DisplayName), ("room", Room(p.CurrentHull)), ("bed", Room(plan.Station.Hull))),
                    $"cwpcarryask{p.ID}", $"carry:{p.ID}", Speech.LifeWarning, 30f)) { continue; }
                carryAsked[p] = (now, asked.Times + 1);
                Log.Key(LogArea.Medical, $"[CWP 病床] {p.Name} 該送病床（{plan.Need.Why}），{(Settings.CarryPlayers ? "沒有 bot 來搬" : "bot 不搬玩家")} → 請 {player.Name} 幫忙", Color.Orange);
            }
        }

        /// <summary>This player may be asked to carry: of the crew, at home, near, his hands free, and not at the helm, a turret or the reactor.</summary>
        private static bool MayAskToCarry(Character c, Character patient) =>
            c != patient && Sides.IsCrew(c) && HomeScope.IsAtHome(c) && c.SelectedCharacter == null && WorldState.HasHands(c, both: true) &&
            PlayerWatch.Doing(c) is not (PlayerDoing.Helm or PlayerDoing.Turret or PlayerDoing.Reactor) &&
            Vector2.Distance(c.WorldPosition, patient.WorldPosition) <= AskCarryRange;

        /// <summary>Round start: nobody waits for a carrier.</summary>
        private static void ResetCarryPlayers()
        {
            carryDue.Clear();
            carryAsked.Clear();
            urgentCuts.Clear();
        }
    }
}
