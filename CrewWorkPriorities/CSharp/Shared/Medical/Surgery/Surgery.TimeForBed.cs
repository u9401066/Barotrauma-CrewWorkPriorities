// 2.25.2 (review P1, and the owner's principle that every life weighs the same): is there time to take a downed patient to a bed, or
// is he treated and operated on where he lies? One rule for a player, a bot, a passenger and a dweller. A torn aorta leaves about
// 28 s, and Neurotrauma's fast killers cost no vitality, so the death forecast alone never saw them. The table of what the rule
// means for each killer: ARCHITECTURE, "Several players". What is a player's alone (whether he is carried at all, the round's
// clock, asking another player) stays in Surgery.CarryPlayers.cs, his consent in Surgery.Consent.cs.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Whether a downed patient still has the time for the way to a bed (2.25.2).</summary>
    internal static partial class Surgery
    {
        /// <summary>From putting him down by the bed until the first cut there (its effect, the board's grant, the surgeon's step over), and until what the bed itself does works (s) (APPROX A-25.41).</summary>
        private const double AtTheBed = 10.0, BedWorks = 2.0;
        /// <summary>An urgent operation until what kills him is stopped: the surgeon comes and gets his tools (20), the opening and the closing stitch (45) (s) (APPROX A-25.41).</summary>
        private const double CutFor = 65.0;
        /// <summary>What needs medicine, blood or a needle and no knife: until it is given by the bed and works (s) (APPROX A-25.41).</summary>
        private const double TreatFor = 20.0;
        /// <summary>A helper who isn't chosen yet needs about this long (s) to get to him.</summary>
        private const double HelperWalks = 10.0;
        /// <summary>This near the bed (s of walking and dragging, vanilla's 5 s allowance included) he is brought there whatever happens.</summary>
        private const double LastSteps = 9.0;

        /// <summary>Where the operation that can't wait can be done now: no such operation or nobody to do it, where he lies, or only by a bed.</summary>
        private enum Knife { None, Here, ByBed }

        /// <summary><see cref="KnifeFor"/>'s answers, a second old at most (every bot that could carry him asks).</summary>
        private static readonly Dictionary<Character, (double At, Knife Where)> knives = new Dictionary<Character, (double, Knife)>();

        /// <summary>
        /// An operation that can't wait (medical.xml urgent: an artery, the aorta, internal bleeding, the chest, a stroke), as far as
        /// the crew knows, and where it could begin now. Nobody to do it: no medic free with the skill and the items, or a fight
        /// (<see cref="PlaceGate"/> lets nobody cut then). Only by a bed: he isn't deep enough out, or &lt;Surgery inplace="never"&gt;.
        /// </summary>
        private static Knife KnifeFor(Character p)
        {
            double now = Timing.TotalTime;
            if (knives.TryGetValue(p, out var known) && now >= known.At && now - known.At < 1.0) { return known.Where; }
            var where = Knife.None;
            if (MedicalKnowledge.SurgeryRules != null && Settings.Operate && SurgeryJobs.On && Fight() == null &&
                PlanFor(Findings(p, Examined(p)), MedicalKnowledge.Operations, SettingOn, Settings.Procedures).Urgent && NotOperable(p) == null && NoSurgeonFor(p) == null)
            {
                where = Settings.InPlace == "unconscious" && MedicalKnowledge.Strongest(p, Unconsciousness) >= 0.5f ? Knife.Here : Knife.ByBed;
            }
            if (knives.Count > 64) { knives.Clear(); }
            knives[p] = (now, where);
            return where;
        }

        /// <summary>Nobody begins an operation in a fight (null: no fight).</summary>
        private static string Fight() => WorldState.Boarded ? "被登艦" : WorldState.InCombat ? "戰鬥中" : null;

        /// <summary>
        /// Why the way to the bed takes longer than this patient has (null: there is time). The way to him, the trip and, by the bed,
        /// the operation he could as well get here now, or the treatment, must fit into what Neurotrauma leaves him (Triage.Line) and
        /// the death forecast. What the bed itself cures doesn't count: the ventilation of an arrested breath works at any
        /// hypoxemia and nothing does it better in place (medical.xml, &lt;Bed&gt;; its maxeta limits the trip), the shock falls there.
        /// An operation that can only be done by a bed: no limit, the bed is his chance. <paramref name="onTheWay"/>: the carry has
        /// begun; without the <see cref="AtTheBed"/> reserve, so it isn't broken off for a second or two, and never on the last few steps.
        /// </summary>
        private static string NoTimeForBed(Character p, Character carrier, float eta, Need need, bool onTheWay = false)
        {
            double trip = Walk(carrier, p) + eta;
            if (onTheWay && trip < LastSteps) { return null; }
            var knife = KnifeFor(p);
            if (knife == Knife.ByBed) { return null; }
            bool bedCures = need?.Row != null;
            double left = bedCures ? Triage.Line(p, need.Row.Kind) : Math.Min(Triage.Line(p), Triage.Of(p).Death);
            double needed = trip + (onTheWay ? 0.0 : bedCures ? BedWorks : AtTheBed) + (knife == Knife.Here ? CutFor : bedCures ? 0.0 : TreatFor);
            return left < needed ? $"約 {left:0} 秒後就難救了，搬過去{(knife == Knife.Here ? "再開刀" : "")}要 {needed:0} 秒，就地處理" : null;
        }

        /// <summary>There is a usable bed and time to get to it (<see cref="NoTimeForBed"/>), or he was just brought to one (its effect is a moment away): no operation where he lies.</summary>
        private static bool TimeForBed(Character p)
        {
            if (JobOf(p) is Job there && Timing.TotalTime - there.Arrived < 5.0) { return true; }
            return BedFor(p, null, out _) is Station bed && NoTimeForBed(p, null, Eta(p, bed), NeedOf(p, null, Examined(p), SurgeryFor(downed: true))) == null;
        }

        /// <summary>He is operated on where he lies, now or in a moment, because there is no time for a bed: no stretcher takes him anywhere else either.</summary>
        internal static bool CutHere(Character p) => p != null && Active && p.IsIncapacitated && KnifeFor(p) == Knife.Here && !TimeForBed(p);

        /// <summary>Seconds until the carrier is at him (nobody chosen yet: about <see cref="HelperWalks"/>).</summary>
        private static double Walk(Character carrier, Character p)
        {
            if (carrier == null) { return HelperWalks; }
            if (carrier.SelectedCharacter == p) { return 0.0; }
            float seconds = HullChart.Seconds(carrier, p.CurrentHull, running: true, out _);
            return float.IsInfinity(seconds) || float.IsNaN(seconds) ? HelperWalks : seconds;
        }
    }
}
