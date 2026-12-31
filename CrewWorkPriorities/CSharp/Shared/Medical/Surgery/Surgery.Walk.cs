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
            if (need.Cause != null && recalls.TryGetValue((c, need.Cause.Identifier), out double until) && GameClock.Now < until) { return null; }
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
                // First aid may still have this character selected. A surgical patient already here
                // can wait for the surgeon immediately, without needing a free tick to walk zero metres.
                if (need.Surgical && c.SelectedBy?.IsPlayer != true && Kept(c, bed)) { Arrive(job, ""); }
            }
        }

        /// <summary>
        /// A conscious player with a known bed need, and a usable bed: the nearest caregiver bot says so (every 5 minutes per
        /// reason); 2.22.8 (8M-10): for an operation the surgeon itself, or the line names it (Surgery.Promise.cs).
        /// 2.22.10.1 review (correct-r1-4, medical-r1-4): a hold that wears off is said with its deadline also when the call
        /// is not made (no bed, nobody can operate now, a fight, away from home), as its own line (<see cref="Renew"/>):
        /// renewing the needle needs no surgeon. Only under fire it waits.
        /// </summary>
        private static void CallPlayers(double now)
        {
            foreach (var p in Character.CharacterList)
            {
                if (!Patients.IsPlayerPatient(p) || !Patients.IsCrew(p) || p.IsIncapacitated || p.CurrentHull == null || InZone(p)) { continue; }
                var need = NeedOf(p, null, Examined(p), Settings.SurgeryMode != "off");
                // 2.26.0: what can wait never hides what can't: broken ribs come before an abdominal infection in the order of the operations.
                if (Settings.Elective && Waits(need) && PressingNeed(p) is Need pressing) { need = pressing; }
                // 2.22.10.1 (<CareFixes wearoff>): a held sign that wears off is the need to name, with its deadline.
                var lapse = Triage.LapseOf(p);
                var held = Settings.SurgeryMode != "off" && lapse is Triage.Lapse l ? LapseNeed(p, l) : null;
                // Review round 4 (medical-r4-5): not over a bed need NeedOf found first (ventilation, shock) or a more urgent
                // operation (OpOrder: an aorta before the drain); the deadline still goes with that call.
                // Review round 5 (medical-r5-2): the held sign at the strength its latch counts it as (Lapse.From), not the 4.6/5.1
                // the needle keeps it at, so the drain call and NeedOf's other call don't take turns every second.
                if (held != null && need != null && !(need.Surgical && MedicalKnowledge.OpOrder(held.Cause, lapse?.From ?? 0f) <= MedicalKnowledge.OpOrder(need.Cause))) { held = null; }
                if (held != null) { need = held; }
                var speaker = Character.CharacterList.Where(m => Config.IsManagedBot(m) && WorldState.IsCaregiver(m) && WorldState.IsAvailable(m))
                    .OrderBy(m => Vector2.DistanceSquared(m.WorldPosition, p.WorldPosition)).FirstOrDefault();
                if (speaker == null) { continue; }
                // 2.26.0 (<Surgery elective>): what can wait is told once a stay, not every five minutes.
                if (Settings.Elective && lapse == null && Waits(need))
                {
                    TellElective(p, speaker, need, now);
                    continue;
                }
                if (need == null || BedFor(p, null, out _, need) is not Station bed)
                {
                    Renew(p, speaker, lapse, now);
                    continue;
                }
                // 2.22.2 (K1, §20.3, switch nobedcall): only where a bed is a sensible next step for him.
                if (Untimely(p, now))
                {
                    Speech.CountUntimely();
                    Renew(p, speaker, lapse, now);
                    continue;
                }
                // Hotfix 2.22.6.1 (H1, 8M-10, <CareFixes surgerycall>): "I'll operate" only when it can be kept now.
                if (need.Surgical && Settings.Players && Fixes.SurgeryCallTiming.On && CallTooEarly(p) is string early)
                {
                    Note(p, $"先不叫玩家去開刀：{early}");
                    Renew(p, speaker, lapse, now);
                    continue;
                }
                // The call names another need (the held sign has no operation written for it): once the hold may be renewed the
                // deadline is its own line; before that it goes with the call (review round 3, medical-r3-2).
                if (held == null && Triage.WearingOff(p))
                {
                    Renew(p, speaker, lapse, now);
                    lapse = null;
                }
                // 2.22.10 (§3.7; the 2.22.9 "left for later" <Bed reason> ids): the call is a line in three languages, the need said
                // by NeedWords (a <Bed reason> row by its affliction's game name outside zh-TW); the console keeps need.Why.
                string reason = need.Why;
                // 2.22.10.2 K2 (SPEC K2.6): no need to lie down: a bed or table gives safesurgery within 200 px, lying or not (Ref R164).
                string text = need.Surgical && Settings.Players
                    ? Lines.Get("care.bed.surgeonme", "[player]，你[reason]，到[room]的病床或手術台旁（同一間、約 1.8 公尺內，不用躺上去），我來開刀；開刀時別走開。", ("player", p.DisplayName), ("reason", NeedWords(need)), ("room", Room(bed.Hull)))
                    : Lines.Get("care.bed.call", "[player]，你[reason]，到[room]的病床旁邊躺上去，或站在同一間、床邊約 1.8 公尺內，比較安全。", ("player", p.DisplayName), ("reason", NeedWords(need)), ("room", Room(bed.Hull)));
                // 2.22.8 (8M-10, <CareFixes surgerycall>): the surgeon says it, or the nearest caregiver says the surgeon will come.
                bool promise = need.Surgical && Settings.Players && Fixes.SurgeryCallTiming.On;
                if (promise) { text = SurgeonCall(p, need, bed, ref speaker) ?? text; }
                var (talk, every, stage) = lapse is Triage.Lapse due ? Escalate(due) : (Talk.Help, PlayerHint, "");
                // Review round 4 (correct-r4-4): no space after CJK text (the cjkspace rule; care.bed.renew has none either).
                if (lapse is Triage.Lapse said) { text += (text.Length > 0 && Lines.IsCjk(text[text.Length - 1]) ? "" : " ") + DeadlineWords(said); }
                // Review round 3 (medical-r3-2): a call with the deadline shares Renew's key per stage, for the whole crew, so one
                // deadline line goes out per interval when the call and the renewal line take turns (a surgeon free or busy, a fight).
                bool deadline = lapse != null;
                if (Speech.Say(speaker, talk, Topic.Medic, text, deadline ? LapseKey(p, stage) : $"cwpbed{p.ID}{need.Cause?.Identifier}{stage}", every, crew: deadline))
                {
                    Log.Detail(LogArea.Medical, $"[CWP 病床] {p.Name} 不送病床：是玩家（已用無線電提醒：{reason}）", Color.LightBlue);
                    if (promise) { Promised(p, speaker, text, now); }
                }
            }
        }

        /// <summary>
        /// 2.22.10.1 review (correct-r1-4, medical-r1-4): the deadline of a hold that wears off as a line of its own, when the
        /// bed call doesn't carry it: the nearest caregiver tells the player to renew it, with the call's escalation. Not under
        /// fire (<see cref="UnderFire"/>), nothing without a lapse. Review round 3 (medical-r3-2): only once it may be renewed
        /// (<see cref="Triage.WearingOff"/>: the needlerenew rows let nobody renew it before), and on the bed call's deadline
        /// key (<see cref="LapseKey"/>).
        /// </summary>
        private static void Renew(Character p, Character speaker, Triage.Lapse? lapse, double now)
        {
            if (lapse is not Triage.Lapse l || !Triage.WearingOff(p) || UnderFire(p, now)) { return; }
            var (talk, every, stage) = Escalate(l);
            // Review round 6 (medical-r6-4): once it has worn off, one sentence of its own (the lapsed deadline already says "now").
            var (holder, what) = HoldWords(l);
            string text = l.Lapsed
                ? Lines.Get("care.bed.renew.lapsed", "[player]，[holder]已經失效，[what]正在上升（[n]），現在就要換一支新的。",
                    ("player", p.DisplayName), ("holder", holder), ("what", what), ("n", $"{l.Strength:0}"))
                : Lines.Get("care.bed.renew", "[player]，[deadline]要換一支新的。", ("player", p.DisplayName), ("deadline", DeadlineWords(l)));
            if (Speech.Say(speaker, talk, Topic.Medic, text, LapseKey(p, stage), every, crew: true))
            {
                // Review round 4 (correct-r4-3): once the hold is gone, said as gone (its sign rising), not "in about 0 seconds".
                Log.Detail(LogArea.Medical, l.Lapsed
                    ? $"[CWP 病床] {p.Name}：{l.Sign}的暫時處置已失效（{l.Strength:0}，約 {l.Seconds:0} 秒後危急），已提醒要換（沒有一起說開刀）"
                    : $"[CWP 病床] {p.Name}：{l.Sign}的暫時處置約 {l.Wears:0} 秒後失效，已提醒要換（沒有一起說開刀）", Color.LightBlue);
            }
        }

        /// <summary>The speech key of a deadline line (the bed call that carries it, or <see cref="Renew"/>): one per player and stage.</summary>
        private static string LapseKey(Character p, string stage) => $"cwplapse{p.ID}{stage}";

        /// <summary>The need of an operation for this affliction.</summary>
        private static Need SurgicalNeed(Character patient, Affliction a)
        {
            var limb = patient.CharacterHealth.GetAfflictionLimb(a);
            string name = a.Prefab.Name.Value;
            return new Need { Cause = a, Surgical = true, MaxEta = Settings.SurgeryEta, WhyWhat = name, Why = $"要開刀：{name}{(limb != null && a.Prefab.LimbSpecific ? $"（{MedicalKnowledge.MainLimb(limb.type)}）" : "")}" };
        }

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes wearoff&gt;): the surgical need of a held sign that wears off (an operation is written for it at
        /// this strength: the tamponade's drain from 5), or null.
        /// </summary>
        private static Need LapseNeed(Character p, Triage.Lapse l)
        {
            var a = p.CharacterHealth.GetAllAfflictions().Where(x => x.Identifier == l.Affliction).OrderByDescending(x => x.Strength).FirstOrDefault();
            // Review round 5 (medical-r5-2): Operated at the latch's strength (l.From), as LapseOf counts the sign.
            if (a == null || !MedicalKnowledge.Operated(a, l.From)) { return null; }
            string name = a.Prefab.Name.Value;
            return new Need { Cause = a, Surgical = true, MaxEta = Settings.SurgeryEta, WhyWhat = name, Why = $"要開刀：{name}" };
        }

        /// <summary>
        /// The call's escalation by the lapse (2.22.10.1): every 5 minutes while more than 5 are left, every 2 within 5, every
        /// 45 seconds as an alert within 2, every 30 once the hold is gone; each stage its own speech key, so a nearer one is said at once.
        /// </summary>
        private static (Talk Talk, float Every, string Stage) Escalate(Triage.Lapse l) =>
            l.Lapsed ? (Talk.Alert, 30f, "lapsed") : l.Seconds < 120.0 ? (Talk.Alert, 45f, "lapse2") : l.Seconds < 300.0 ? (Talk.Help, 120f, "lapse1") : (Talk.Help, PlayerHint, "lapse0");

        /// <summary>
        /// The deadline said after the call: the hold wears off in about this long, or it is gone and the sign rises. Review round
        /// 4 (medical-r4-4): below 90 s in seconds (to 5), else in minutes (to 0.#), as Triage's own times.
        /// </summary>
        private static string DeadlineWords(Triage.Lapse l)
        {
            var (holder, what) = HoldWords(l);
            if (l.Lapsed) { return Lines.Get("care.bed.lapsed", "[holder]已經失效，[what]正在上升（[n]），現在就要。", ("holder", holder), ("what", what), ("n", $"{l.Strength:0}")); }
            return l.Wears < 90.0
                ? Lines.Get("care.bed.deadline", "[holder]約 [s] 秒後失效，之後[what]會很快惡化。", ("holder", holder), ("s", $"{System.Math.Max(5.0, System.Math.Round(l.Wears / 5.0) * 5.0):0}"), ("what", what))
                : Lines.Get("care.bed.deadline.min", "[holder]約 [m] 分鐘後失效，之後[what]會很快惡化。", ("holder", holder), ("m", $"{l.Wears / 60.0:0.#}"), ("what", what));
        }

        /// <summary>The hold's item and the held sign by their game names (the deadline lines' [holder] and [what]).</summary>
        private static (string Holder, string What) HoldWords(Triage.Lapse l) =>
            (ItemPrefab.Prefabs.TryGet("needle".ToIdentifier(), out var needle) ? needle.Name.Value : "needle",
             AfflictionPrefab.Prefabs.TryGet(l.Affliction, out var a) ? a.Name.Value : l.Sign);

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
