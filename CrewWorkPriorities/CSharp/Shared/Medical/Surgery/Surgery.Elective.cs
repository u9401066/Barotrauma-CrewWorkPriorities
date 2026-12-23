// 2.26.0 (package E, X1): operations that can wait until the boat is in port. Broken ribs, a broken neck and a broken skull never heal by
// themselves in Neurotrauma, and only an operation on someone down was ever done for them: a crew member kept his broken ribs for three
// evenings. The walk to the bed, the surgeon's grant, the operation and leaving the bed are the ones of every awake patient
// (Surgery.Walk.cs, SurgeryJobs, AIObjectiveOperate); here is only who is called and when, one at a time, and what calls it off again.
// When: Surgery.ElectiveGates.cs.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The awake bot called to the table for an operation that can wait (&lt;Surgery elective&gt;), and what a player is told of his own.</summary>
    internal static partial class Surgery
    {
        /// <summary>One patient called to the table.</summary>
        private sealed class Call
        {
            public Character Patient, Surgeon;
            public Identifier Cause;
            public double At;
            /// <summary>The operation has started (the board granted it): when it is gone again, the call is over.</summary>
            public bool Begun;
        }

        /// <summary>The next patient is looked for this often, and this long after the last one (s).</summary>
        private const double CallEvery = 10.0, CallGap = 60.0;
        /// <summary>The same patient isn't called again for this long: after an interruption, and after it didn't work out (s).</summary>
        private const double RestShort = 120.0, RestLong = 600.0;
        /// <summary>Called, and still not on the way to a bed after this long: it is off (s).</summary>
        private const double SetOutLimit = 5.0;

        /// <summary>Who is called now (null: nobody).</summary>
        private static ref Call call => ref Mine.call;
        private static ref double nextCall => ref Mine.nextCall;
        private static Dictionary<Character, double> callRest => Mine.callRest;
        /// <summary>Why nobody is called now, for cwp_status (null: nothing in the way, or nobody needs it).</summary>
        private static ref string callWait => ref Mine.callWait;
        private static ref int called => ref Mine.called;
        private static ref int calledOff => ref Mine.calledOff;

        /// <summary>This patient is called to the table for what can wait: only then it is a reason to walk to a bed (<see cref="NeedOf"/>).</summary>
        private static bool CalledFor(Character p) => call != null && call.Patient == p;

        /// <summary>Once a second, before the walks: the one called is followed; with nobody called, every <see cref="CallEvery"/> s the next one.</summary>
        private static void ElectiveStep(double now)
        {
            KeepStay();
            if (call != null)
            {
                Follow(now);
                return;
            }
            // R20 hold: the next patient, a while after the last one
            if (now < nextCall) { return; }
            nextCall = now + CallEvery;
            callWait = null;
            // surgery="all": everybody awake walks to the bed anyway.
            if (!Settings.Elective || !Settings.Walk || !Settings.Operate || SurgeryFor(downed: false) || Settings.SurgeryMode == "off" || !SurgeryJobs.On || MedicalKnowledge.SurgeryRules == null) { return; }
            var waiting = Character.CharacterList.Where(c => Callable(c, now)).Select(c => (Patient: c, Cause: ElectiveCause(c))).Where(x => x.Cause != null)
                .OrderBy(x => MedicalKnowledge.OpOrder(x.Cause)).ThenBy(x => x.Patient.ID).ToList();
            if (waiting.Count == 0) { return; }
            callWait = NotNow() ?? MedicNeeded(null, now);
            if (callWait != null) { return; }
            foreach (var (p, cause) in waiting)
            {
                if (NotReady(p, cause, out var surgeon, out var bed) is string why)
                {
                    // Written when it changes: what it still lacks, who has no time.
                    Note(p, $"{cause.Prefab.Name.Value}要開刀，但{why}");
                    callWait ??= $"{p.Name}：{why}";
                    continue;
                }
                CallIn(p, cause, surgeon, bed, now);
                return;
            }
        }

        private static void CallIn(Character p, Affliction cause, Character surgeon, Station bed, double now)
        {
            call = new Call { Patient = p, Surgeon = surgeon, Cause = cause.Identifier, At = now };
            called++;
            ForgetNeeds(p);
            Log.Key(LogArea.Medical, $"[CWP 手術] 不急的刀：叫 {p.Name} 到 {Room(bed.Hull)} 的病床（{cause.Prefab.Name.Value}；{surgeon.Name} 開，東西都有）", Color.LightGreen);
            Speech.Say(surgeon, Talk.Report, Topic.Medic, Lines.Get("care.elective.call", "[patient]，趁現在靠港沒事，到[room]來，我把你的[what]治好。",
                ("patient", p.DisplayName), ("room", Room(bed.Hull)), ("what", cause.Prefab.Name.Value)), $"cwpelective{p.ID}", 60f);
        }

        /// <summary>
        /// The one called: off as soon as something needs the ship, the medic or the patient more, up to the first cut; after it the operation's
        /// own rules hold (it is finished, or closed and stopped). Over once the operation is gone again.
        /// </summary>
        private static void Follow(double now)
        {
            var p = call.Patient;
            if (p.Removed || p.IsDead)
            {
                call = null;
                return;
            }
            var op = OpOf(p);
            call.Begun |= op != null;
            // Under the knife, or meanwhile it saves his life (a cut artery on top of the ribs): not ours to stop.
            if (op != null && (op.Progress.Opened.Count > 0 || op.Finished || op.Plan.Urgent)) { return; }
            if (op == null && call.Begun)
            {
                // Cured: his next need, if any, is a call of its own. Given up: not again for a while.
                Over(MedicalKnowledge.Strongest(p, call.Cause) < 1f ? 0.0 : RestLong, now);
                return;
            }
            if (Off(p, now) is string why)
            {
                if (op != null) { Stopped(op, why); }
                CallOff(why, RestShort, now);
            }
            else if (op == null && JobOf(p) == null && now - call.At > SetOutLimit) { CallOff("沒有走到病床旁或等太久", RestLong, now); }
        }

        /// <summary>Called off before the first cut: he goes back to work, and hears it when he was already on his way.</summary>
        private static void CallOff(string why, double rest, double now)
        {
            var p = call.Patient;
            var surgeon = call.Surgeon;
            calledOff++;
            Over(rest, now);
            // A want stays good for a few seconds: the board would still grant it.
            if (wants.TryGetValue(p, out var want) && !want.Life) { wants.Remove(p); }
            Log.Detail(LogArea.Medical, $"[CWP 手術] 不急的刀先不開：{p.Name}（{why}）", Color.LightBlue);
            if (JobOf(p) is not Job job || job.How != How.Walk || !MedicalKnowledge.ElectiveOperation(job.Need?.Cause)) { return; }
            EndJob(job, $"不急的刀先不開（{why}）");
            Speech.Say(Speech.CanSpeak(surgeon) ? surgeon : p, Talk.Report, Topic.Medic,
                Lines.Get("care.elective.off", "[patient]的刀先不開，有別的事，晚點再說。", ("patient", p.DisplayName)), $"cwpelectiveoff{p.ID}", 60f);
        }

        private static void Over(double rest, double now)
        {
            if (callRest.Count > 64) { callRest.Clear(); }
            callRest[call.Patient] = now + rest;
            ForgetNeeds(call.Patient);
            call = null;
            nextCall = now + CallGap;
        }

        /// <summary>The needs worked out this second for him are asked again (whether he is called has changed).</summary>
        private static void ForgetNeeds(Character p)
        {
            foreach (var key in needs.Keys.Where(k => k.Item1 == p).ToList()) { needs.Remove(key); }
        }

        /// <summary>For cwp_status: who is called, or what stands in the way ("": nothing to say).</summary>
        private static string ElectiveSummary() =>
            !Settings.Elective ? "" : $"｜不急的刀：叫了 {called}、先不開 {calledOff}{(call != null ? $"，現在 {call.Patient.Name}" : callWait != null ? $"，在等（{callWait}）" : "")}";

        // ---- a player's own ----

        /// <summary>
        /// What a player was told this stay (a new one starts with the round and with docking, <see cref="KeepStay"/>); false: only that
        /// something is missing for it, so he still hears it when everything is there.
        /// </summary>
        private static Dictionary<(Character, Identifier), bool> toldWaits => Mine.toldWaits;
        private static ref bool inPort => ref Mine.inPort;
        private static ref double nextTell => ref Mine.nextTell;

        /// <summary>A bed need that is only an operation that can wait.</summary>
        private static bool Waits(Need need) => need?.Surgical == true && MayWait(need.Cause);

        private static bool MayWait(Affliction a) => MedicalKnowledge.ElectiveOperation(a) && !MedicalKnowledge.AwakeOperation(a);

        /// <summary>The first operation he needs that can't wait, as far as the crew knows (null: none).</summary>
        private static Need PressingNeed(Character p) =>
            MedicalKnowledge.SurgicalNeeds(p, null, Examined(p)).FirstOrDefault(a => !MayWait(a)) is Affliction a ? SurgicalNeed(p, a) : null;

        /// <summary>
        /// Once per stay, in calm: what he has, that it won't heal, and what it takes: a surgeon is ready, something is missing, or nobody
        /// aboard can do it. He is only told: operated on when he comes to the bed, as ever, in port or at sea.
        /// </summary>
        private static void TellElective(Character p, Character speaker, Need need, double now)
        {
            var key = (p, need.Cause.Identifier);
            // R20 hold: the surgeons and the stock are asked every 10 s at most
            bool told = toldWaits.TryGetValue(key, out bool all);
            if ((told && all) || !ShipMode.Gate(ShipGate.Calm) || now < nextTell || Untimely(p, now)) { return; }
            nextTell = now + CallEvery;
            var bed = BedFor(p, null, out _, need);
            var surgeon = bed != null ? SurgeonFor(p) : null;
            var lacks = new List<Identifier>();
            string what = need.Cause.Prefab.Name.Value;
            string text;
            if (surgeon != null)
            {
                if (Speech.CanSpeak(surgeon)) { speaker = surgeon; }
                text = Lines.Get("care.elective.player", "[player]，你的[what]自己不會好，要開刀。不急，想開的時候到[room]的病床旁，我們就幫你開。",
                    ("player", p.DisplayName), ("what", what), ("room", Room(bed.Hull)));
            }
            else if (told) { return; }
            else if (bed != null && Lacks(p, speaker, need.Cause, lacks) > 0)
            {
                string items = ItemName(lacks[0]);
                foreach (var id in lacks.Skip(1).Take(2)) { items = Lines.Get("list.join", "[a]、[b]", ("a", items), ("b", ItemName(id))); }
                text = Lines.Get("care.elective.short", "[player]，你的[what]自己不會好，要開刀，可是船上還缺[items]。備齊了我再跟你說。",
                    ("player", p.DisplayName), ("what", what), ("items", items));
            }
            // Somebody could, only not at this moment (busy, or every bed taken): told when it can be done.
            else if (AnySurgeon(need.Cause)) { return; }
            // The clinic in port heals only what its affliction allows: not Neurotrauma's broken ribs, neck and skull.
            else if (need.Cause.Prefab.HealableInMedicalClinic)
            {
                text = Lines.Get("care.elective.nobody", "[player]，你的[what]自己不會好，要開刀，可是船上沒有人能開。靠港的時候找醫生開吧。", ("player", p.DisplayName), ("what", what));
            }
            else
            {
                text = Lines.Get("care.elective.hire", "[player]，你的[what]自己不會好，要開刀，可是船上沒有人會開，港口的診所也不治這個。得請一個醫療技能夠的人上船。",
                    ("player", p.DisplayName), ("what", what));
            }
            if (!Speech.Say(speaker, Talk.Report, Topic.Medic, text, $"cwpelective{p.ID}", 0f)) { return; }
            toldWaits[key] = lacks.Count == 0;
            Log.Detail(LogArea.Medical, $"[CWP 手術] 告訴 {p.Name}：{text}", Color.LightBlue);
        }
    }
}
