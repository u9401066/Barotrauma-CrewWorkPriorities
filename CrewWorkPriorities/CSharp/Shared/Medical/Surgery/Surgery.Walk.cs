using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Conscious crewmates: a bot that needs the bed walks there itself (AIObjectiveWalkToBed), unless a player order,
    /// boarders, a damage-control crisis or a fight need it more and it isn't urgent; a player is only told, never moved.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>Walking to the bed: below fire teams, damage-control duties, the stretcher and seeking care.</summary>
        internal static float BedPriority => Config.TopPriority - 1.5f;
        private const float PlayerHint = 300f;

        /// <summary>Why this conscious bot should go to a bed (rows for the awake, and surgery with surgery="all"), or null.</summary>
        internal static Need AwakeNeed(Character c)
        {
            if (c == null || c.IsIncapacitated) { return null; }
            bool scans = Examined(c) || Scans(c);
            var need = NeedOf(c, Casualty.Caregiver(c) ?? c, scans, SurgeryFor(downed: false));
            if (need == null) { return null; }
            if (need.Cause != null && recalls.TryGetValue((c, need.Cause.Identifier), out double until) && Timing.TotalTime < until) { return null; }
            return need;
        }

        /// <summary>Not now for a bot that isn't urgent: a player order, boarders, a damage-control crisis, a fight.</summary>
        internal static bool Busy(Character c, out string why)
        {
            why = null;
            if (Triage.Urgent(c) || AIObjectiveRescueAll.GetVitalityFactor(c) < Casualty.WoundedVitality) { return false; }
            var manager = (c.AIController as HumanAIController)?.ObjectiveManager;
            if (manager?.CurrentOrder != null) { why = "有玩家命令"; }
            else if (WorldState.Boarded) { why = "被登艦"; }
            else if (DamageControl.Level == 2) { why = "損管危急"; }
            else if (WorldState.InCombat) { why = "戰鬥中"; }
            return why != null;
        }

        private static void Walks(double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.IsIncapacitated || !MayMove(c) || c.CurrentHull == null) { continue; }
                if (JobOf(c) != null || cooldowns.TryGetValue(c, out double until) && now < until) { continue; }
                if (AwakeNeed(c) is not Need need || Busy(c, out _)) { continue; }
                // Already by a bed: nothing to walk to, unless it has to wait there for the surgeon (2.20.3: a patient who
                // had come to the medic at the bed was never "waiting for surgery", so nobody operated).
                if (InZone(c) && !need.Surgical) { continue; }
                var bed = BedFor(c, c, out string why, need);
                if (bed == null)
                {
                    Note(c, why);
                    continue;
                }
                var manager = ((HumanAIController)c.AIController).ObjectiveManager;
                var plan = new Plan { Station = bed, Need = need, Eta = Eta(c, bed), Why = need.Why };
                var job = StartJob(c, plan, c, How.Walk);
                job.Walker = new AIObjectiveWalkToBed(c, manager, bed);
                // V1 reflex: a conscious bot patient walks itself to a bed (its own care, nobody else sent)
                manager.AddObjective(job.Walker);
            }
        }

        /// <summary>
        /// A conscious player with a known bed need, and a usable bed: the nearest caregiver bot says so (every 5 minutes per
        /// reason); 2.22.8 (8M-10): for an operation the surgeon itself, or the line names it (Surgery.Promise.cs).
        /// </summary>
        private static void Players(double now)
        {
            foreach (var p in Character.CharacterList)
            {
                if (!Patients.IsPlayerPatient(p) || !Patients.IsCrew(p) || p.IsIncapacitated || p.CurrentHull == null || InZone(p)) { continue; }
                var need = NeedOf(p, null, Examined(p), Settings.SurgeryMode != "off");
                if (need == null || BedFor(p, null, out _, need) is not Station bed) { continue; }
                var speaker = Character.CharacterList.Where(m => Config.IsManagedBot(m) && WorldState.IsCaregiver(m) && WorldState.IsAvailable(m))
                    .OrderBy(m => Vector2.DistanceSquared(m.WorldPosition, p.WorldPosition)).FirstOrDefault();
                if (speaker == null) { continue; }
                // 2.22.2 (K1, §20.3, switch nobedcall): only where a bed is a sensible next step for him.
                if (Untimely(p, now)) { Speech.CountUntimely(); continue; }
                // Hotfix 2.22.6.1 (H1, 8M-10, <CareFixes surgerycall>): "I'll operate" only when it can be kept now.
                if (need.Surgical && Settings.Players && Fixes.SurgeryCallTiming.On && CallTooEarly(p) is string early)
                {
                    Note(p, $"先不叫玩家去開刀：{early}");
                    continue;
                }
                // 2.22.10 (§3.7; the 2.22.9 "left for later" <Bed reason> ids): the call is a line in three languages, the need said
                // by NeedWords (a <Bed reason> row by its affliction's game name outside zh-TW); the console keeps need.Why.
                string reason = need.Why;
                string text = need.Surgical && Settings.Players
                    ? Lines.Get("care.bed.surgeonme", "[player]，你[reason]，到[room]的病床旁邊躺上去，我來開刀。", ("player", p.DisplayName), ("reason", NeedWords(need)), ("room", Room(bed.Hull)))
                    : Lines.Get("care.bed.call", "[player]，你[reason]，到[room]的病床旁邊躺上去或站在床邊兩公尺內，比較安全。", ("player", p.DisplayName), ("reason", NeedWords(need)), ("room", Room(bed.Hull)));
                // 2.22.8 (8M-10, <CareFixes surgerycall>): the surgeon says it, or the nearest caregiver says the surgeon will come.
                bool promise = need.Surgical && Settings.Players && Fixes.SurgeryCallTiming.On;
                if (promise) { text = SurgeonCall(p, need, bed, ref speaker) ?? text; }
                if (Speech.Say(speaker, Talk.Help, Topic.Medic, text, $"cwpbed{p.ID}{need.Cause?.Identifier}", PlayerHint))
                {
                    Log.Detail(LogArea.Medical, $"[CWP 病床] {p.Name} 不送病床：是玩家（已用無線電提醒：{reason}）", Color.LightBlue);
                    if (promise) { Promised(p, speaker, text, now); }
                }
            }
        }

        /// <summary>
        /// Hotfix 2.22.6.1 (H1, 8M-10, &lt;CareFixes surgerycall&gt;): why "lie on the bed, I'll operate" would be a promise not kept
        /// now (null: say it): a fight (the operating pass refuses in combat), a player at 0 % life (he can't walk there; 12-18:
        /// told at life 0 %), or no medic of ours who passes the surgeon's gate for him.
        /// </summary>
        internal static string CallTooEarly(Character p)
        {
            if (WorldState.Holds(Cond.Combat)) { return "戰鬥中"; }
            if (AIObjectiveRescueAll.GetVitalityFactor(p) <= 0f) { return "生命 0%，動不了"; }
            return NoSurgeonFor(p) is string none ? $"現在沒人能開（{none}）" : null;
        }

        /// <summary>How long after an attacker's hit an instruction to walk to a bed is out of place (2.22.2 §20.3).</summary>
        private const double HitQuiet = 15.0;

        /// <summary>
        /// 2.22.2 (§20.3): telling the player to walk to a bed is out of place: he is neither aboard our sub nor in our station
        /// (the 12-17 round: in the enemy's command room nine seconds before he went down), an able hostile is in his room, or
        /// an attacker hurt him in the last 15 s.
        /// </summary>
        internal static bool Untimely(Character p, double now)
        {
            var place = Sides.PlaceOf(p);
            if (place != Place.Home && place != Place.Station) { return true; }
            return UnderFire(p, now);
        }

        /// <summary>
        /// 2.22.2 review (spec-9): the part of <see cref="Untimely"/> that holds wherever he is: an able hostile in his room
        /// (outside, in the water: none), or an attacker hurt him in the last 15 s.
        /// </summary>
        internal static bool UnderFire(Character p, double now)
        {
            if (now - InjuryLog.LastHostileHit(p) < HitQuiet) { return true; }
            if (p.CurrentHull == null) { return false; }
            foreach (var c in Character.CharacterList)
            {
                if (c.CurrentHull == p.CurrentHull && !c.IsIncapacitated && HomeScope.HostileHere(c)) { return true; }
            }
            return false;
        }
    }
}
