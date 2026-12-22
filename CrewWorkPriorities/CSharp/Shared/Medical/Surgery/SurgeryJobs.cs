// 2.22.9 K2 (SPEC-2.22.9 §3.8, D-6.16, D-9.10; contract C0): the surgeon and the closer as BoardJobs (kind Job, Sub
// ErrandSource.Surgery 42 and ErrandSource.SurgeryClose 43, Target the patient). The operate job is offered for every patient
// the operating pass wants (Surgery.Board.cs): Life when the plan is urgent or the patient has a death clock, else Support
// (SurgeryNeed's old expression); its appraisal is SurgeonGate (the feasibility verdict, the skill floor a refusal: A-9.2),
// the walk to the patient, and the expected lives a failed Neurotrauma skill check costs (APPROX A-9.2). The closer's job is
// Life, offered only while an open incision has had nobody's hands on it for <Surgery closeupdelay> s. The grant runs the
// existing AIObjectiveOperate (no new executor); the lifecycle's EndCause ends it (D10: no new machine). A reactor warden
// granted an operation has its tether dropped by the grant (Leases.Admit, GrantAndDropTether) and says who took the reactor.
// Wiring (NOTES-K2 §1, integrator): Offer from App/BoardKinds.MedicalJobs; the round line, RESULT and Check from Dev.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The surgery jobs on the work board (2.22.9 §3.8): the operation and the closing, each one BoardJob per patient.</summary>
    internal static partial class SurgeryJobs
    {
        /// <summary>The operate job's source number (kind Job's Sub).</summary>
        internal const int OperateSource = (int)ErrandSource.Surgery;
        /// <summary>The closer's job source number (kind Job's Sub).</summary>
        internal const int CloseSource = (int)ErrandSource.SurgeryClose;
        /// <summary>The report's group of both jobs.</summary>
        private const string Group = "手術";
        /// <summary>An operate job offered this long with no grant is a dead letter (care.surgery.none); likewise a closing job.</summary>
        internal const double NoneAfter = 20.0;
        /// <summary>The dead letter's line is said at most this often per patient.</summary>
        private const double NoneEvery = 300.0;
        /// <summary>The dead letter's reason goes to the operating pass's note at most this often (the old refusal's 10 s).</summary>
        private const double NoteEvery = 10.0;
        /// <summary>
        /// APPROX A-9.2: the skill at which Neurotrauma's surgery checks all pass. Its check succeeds with chance skill ÷ required
        /// (the ordinary steps require 30 to 50, the highest 50; a 100 check is a rare tool's).
        /// Ref: Neurotrauma CS 2.1.1 (workshop 3744761298) HF.GetSurgerySkillRequirementMet (API semantics; REFERENCES R135).
        /// </summary>
        private const float SureSkill = 50f;
        /// <summary>APPROX: the closer's old order "a caregiver first" as a walk of this many seconds added for anyone else.</summary>
        private const float NotCaregiverSeconds = 20f;

        /// <summary>One patient's jobs and their watch.</summary>
        private sealed class Record
        {
            /// <summary>The patient.</summary>
            public Character Who;
            /// <summary>The two jobs (made once; their offers renewed every second).</summary>
            public BoardJob Operate, Close;
            /// <summary>The offers' labels (built once).</summary>
            public string OperateLabel, CloseLabel;
            /// <summary>Since when the operate job is offered with no grant (NaN: not offered, or granted).</summary>
            public double OfferedSince = double.NaN;
            /// <summary>The dead letter's line was last said then; its reason last noted then (every <see cref="NoteEvery"/> s).</summary>
            public double NoneAt = double.NegativeInfinity, NoteAt = double.NegativeInfinity;
            /// <summary>The stake's lives (S·q) of the last offer: the appraisals' expected-lives term (not recomputed per bot).</summary>
            public float Lives;
            /// <summary>The first block of the last appraisal pass, with its bot.</summary>
            public string Block;
            /// <summary>How many bots the last appraisal pass blocked.</summary>
            public int Blocked;
            /// <summary>When that pass began.</summary>
            public double BlockAt = double.NegativeInfinity;
            /// <summary>The closer's dead letter (null: none yet): the self-check's (c).</summary>
            public string CloseWhy;
            /// <summary>The self-check's (b): since when a Treat lease is held while the operation is under way (NaN: none).</summary>
            public double TreatSince = double.NaN;
            /// <summary>When the jobs were last published (the record is forgotten a while after).</summary>
            public double SeenAt;
            /// <summary>2.22.9 review (board-6): each bot's surgeon-gate verdict this second (null: passed), read again within the second.</summary>
            public readonly Dictionary<Character, (double At, string Why)> Gates = new Dictionary<Character, (double, string)>();
            /// <summary>2.22.9 review (board-4): the patient's gate this second (null: may be operated on) and when it was read.</summary>
            public string PatientWhy;
            /// <summary>When <see cref="PatientWhy"/> was read (NaN: never).</summary>
            public double PatientAt = double.NaN;
            /// <summary>Why the last granted start was refused, as written (once per change, 2.23.1).</summary>
            public string RefusedSaid;
        }

        /// <summary>The patients' records by id.</summary>
        private static readonly Dictionary<int, Record> records = new Dictionary<int, Record>();
        /// <summary>Records to forget (reused).</summary>
        private static readonly List<int> gone = new List<int>();
        /// <summary>A tethered bot seen in an appraisal: the tether's key and label (the hand-over line after a grant).</summary>
        private static readonly Dictionary<Character, (WorkKey Key, string Label)> tethers = new Dictionary<Character, (WorkKey, string)>();
        /// <summary>The offers and appraisals' time (效能 line, §11: at most 0.05 ms a second).</summary>
        private static readonly Perf.Slot perf = Perf.Own("手術");
        /// <summary>When <see cref="Offer"/> last ran (NaN: not this round; the self-check (e) sees a want nobody offers).</summary>
        private static double offeredAt = double.NaN;

        /// <summary>The jobs are offered: the board's jobs on (2.22.9 D1: off, bots don't operate, vanilla).</summary>
        internal static bool On => BoardJobs.On;

        /// <summary>The operate job's key for a patient.</summary>
        internal static WorkKey OperateKey(Character p) => new WorkKey(WorkKind.Job, p?.ID ?? 0, OperateSource);

        /// <summary>The closing job's key for a patient.</summary>
        internal static WorkKey CloseKey(Character p) => new WorkKey(WorkKind.Job, p?.ID ?? 0, CloseSource);

        /// <summary>The bot holding the patient's surgery or closing lease now (null: none).</summary>
        internal static Character HolderOf(Character p)
        {
            if (p == null) { return null; }
            var bot = Leases.Holder(OperateKey(p))?.Bot ?? Leases.Holder(CloseKey(p))?.Bot;
            return bot != null && !bot.Removed ? bot : null;
        }

        /// <summary>
        /// Publishes this second's surgery and closing jobs (BoardJobs.Publish), once a second from the board publishers: an
        /// operate job per fresh want and per operation its surgeon still holds; a closing job per open incision left alone.
        /// </summary>
        internal static void Offer()
        {
            if (!On || !Config.IsAuthority) { return; }
            long started = Perf.Begin();
            double now = Timing.TotalTime;
            offeredAt = now;
            foreach (var w in Surgery.WantList)
            {
                if (now - w.At <= Surgery.WantFresh && !w.Patient.Removed && !w.Patient.IsDead && !Surgery.Operating(w.Patient)) { PublishOperate(RecordOf(w.Patient, now), w.Life, now); }
            }
            foreach (var op in Surgery.OpList)
            {
                var p = op.Patient;
                if (p.Removed || p.IsDead) { continue; }
                var rec = RecordOf(p, now);
                rec.OfferedSince = double.NaN;
                if (!op.Finished && op.Surgeon != null && op.Closer == null && Leases.Holder(OperateKey(p))?.Bot == op.Surgeon) { PublishOperate(rec, op.Plan.Urgent || Surgery.Dying(p), now); }
                if (!double.IsNaN(op.CloseSince) || Leases.Holder(CloseKey(p)) != null) { PublishClose(rec); }
                else { rec.CloseWhy = null; }
            }
            DeadLetters(now);
            Perf.End(perf, started);
        }

        /// <summary>The patient's record (made once; its jobs' delegates made once with it).</summary>
        private static Record RecordOf(Character p, double now)
        {
            if (!records.TryGetValue(p.ID, out var rec) || rec.Who != p)
            {
                rec = new Record { Who = p, OperateLabel = $"開刀 {p.Name}", CloseLabel = $"縫合 {p.Name}" };
                var r = rec;
                rec.Operate = new BoardJob { Appraise = (bot, o) => AppraiseOperate(r, bot), Act = l => ActOperate(r, l), Wanted = () => OperateWanted(r), Ended = Ended, Group = Group };
                rec.Close = new BoardJob { Appraise = (bot, o) => AppraiseClose(r, bot), Act = l => ActClose(r, l), Wanted = () => CloseWanted(r), Ended = Ended, Group = Group };
                records[p.ID] = rec;
            }
            rec.SeenAt = now;
            return rec;
        }

        /// <summary>The operate offer: Life with the patient's stated stake and clock, else Support (the class's default stake).</summary>
        private static void PublishOperate(Record rec, bool life, double now)
        {
            var p = rec.Who;
            var cls = life ? WorkClass.Life : WorkClass.Support;
            Stake? stake = life ? CarePlan.LifeOf(p) : null;
            rec.Lives = stake is Stake s ? s.Lives * s.Q : 0f;
            float clock = life ? CarePlan.ClockOf(p) : float.PositiveInfinity;
            double death = Triage.Of(p).Death;
            if (life && float.IsInfinity(clock) && !double.IsInfinity(death) && !double.IsNaN(death)) { clock = (float)System.Math.Max(1.0, death); }
            rec.Operate.Offer = new WorkOffer(OperateKey(p), rec.OperateLabel, "Surgery", LeaseRules.ClassValue(cls), clock, p.CurrentHull?.ID ?? 0, cls,
                WorkNeeds.BothHands, Continuity.Discrete, ttl: 3f, stake: stake);
            if (BoardJobs.Publish(rec.Operate) && Leases.Holder(rec.Operate.Offer.Key) == null && double.IsNaN(rec.OfferedSince)) { rec.OfferedSince = now; }
        }

        /// <summary>The closing offer: Life (an open incision), the patient's stake.</summary>
        private static void PublishClose(Record rec)
        {
            var p = rec.Who;
            var stake = CarePlan.LifeOf(p);
            rec.Lives = stake.Lives * stake.Q;
            rec.Close.Offer = new WorkOffer(CloseKey(p), rec.CloseLabel, "Surgery", LeaseRules.ClassValue(WorkClass.Life), CarePlan.ClockOf(p), p.CurrentHull?.ID ?? 0,
                WorkClass.Life, WorkNeeds.BothHands, Continuity.Discrete, ttl: 3f, stake: stake);
            BoardJobs.Publish(rec.Close);
        }

        /// <summary>The operate job is still wanted: a fresh want with no operation yet, or the operation its lease holder runs.</summary>
        private static bool OperateWanted(Record rec)
        {
            var p = rec.Who;
            if (!On || p.Removed || p.IsDead) { return false; }
            if (Surgery.OpOf(p) is Surgery.Op op) { return !op.Finished && op.Closer == null && op.Surgeon != null && Leases.Holder(OperateKey(p))?.Bot == op.Surgeon; }
            return Surgery.WantOf(p, Timing.TotalTime) != null;
        }

        /// <summary>The closing job is still wanted: the operation open and left alone, or its closer's lease live.</summary>
        private static bool CloseWanted(Record rec)
        {
            var p = rec.Who;
            if (!On || p.Removed || p.IsDead || Surgery.OpOf(p) is not Surgery.Op op) { return false; }
            return !double.IsNaN(op.CloseSince) || (Leases.Holder(CloseKey(p))?.Bot is Character closer && closer == op.Closer);
        }

        /// <summary>
        /// One bot's appraisal of the operation: the surgeon's gate (SurgeonGate: orders, wounds, hands, the skill floor, tools,
        /// sutures, a painkiller), the walk to the patient, and the expected lives a failed skill check costs (A-9.2).
        /// </summary>
        private static Appraisal AppraiseOperate(Record rec, Character bot)
        {
            long started = Perf.Begin();
            try
            {
                var p = rec.Who;
                if (Surgery.OpOf(p) is Surgery.Op op) { return bot == op.Surgeon ? new Appraisal(0f, true, 0f, default, 0f, 0f) : Appraisal.Blocked("已經有人在開刀"); }
                double now = Timing.TotalTime;
                var w = Surgery.WantOf(p, now);
                var rules = MedicalKnowledge.SurgeryRules;
                if (w == null || rules == null) { return Appraisal.Blocked("不需要了"); }
                if (bot == p || !Config.IsManagedBot(bot) || !WorldState.IsCaregiver(bot)) { return Appraisal.Blocked("不是能開刀的醫官"); }
                if (!WorldState.IsAvailable(bot)) { return Block(rec, bot, "倒下、不能動或不在船上", now); }
                // 2.22.9 review (board-4): the patient's own gate first (StartGranted checks it again; a grant it then refuses would
                // already have dropped a reactor tether). Read once a second per patient.
                if (double.IsNaN(rec.PatientAt) || now - rec.PatientAt >= 1.0)
                {
                    rec.PatientAt = now;
                    // 2.22.10.2 K2 (cutinarrest): with the want's plan, which may go on in an arrest someone else covers.
                    rec.PatientWhy = Surgery.PatientGate(p, w.Plan, out _);
                }
                if (rec.PatientWhy != null) { return Block(rec, bot, rec.PatientWhy, now); }
                // 2.22.9 review (board-6): SurgeonGate allocates (its plan restriction, the tool search): once a second per bot.
                if (!rec.Gates.TryGetValue(bot, out var gate) || now - gate.At >= 1.0)
                {
                    gate = (now, Surgery.SurgeonGate(bot, p, w.Plan, rules, out _));
                    rec.Gates[bot] = gate;
                }
                if (gate.Why is string no) { return Block(rec, bot, no, now); }
                return Walk(rec, bot, p, w.Life, 0f);
            }
            finally { Perf.End(perf, started, call: false); }
        }

        /// <summary>One bot's appraisal of the closing: the closer's gate, the walk, a caregiver first (a cost term).</summary>
        private static Appraisal AppraiseClose(Record rec, Character bot)
        {
            long started = Perf.Begin();
            try
            {
                var p = rec.Who;
                var rules = MedicalKnowledge.SurgeryRules;
                if (rules == null || Surgery.OpOf(p) is not Surgery.Op op) { return Appraisal.Blocked("不需要了"); }
                if (bot == op.Closer) { return new Appraisal(0f, true, 0f, default, 0f, 0f); }
                if (Surgery.CloserGate(bot, p, rules) is string no) { return Appraisal.Blocked(no); }
                return Walk(rec, bot, p, life: true, WorldState.IsCaregiver(bot) ? 0f : NotCaregiverSeconds);
            }
            finally { Perf.End(perf, started, call: false); }
        }

        /// <summary>
        /// The feasible appraisal: the walk to the patient (running for Life work), plus <paramref name="extra"/> seconds; the
        /// expected lives of a failed check (1 − skill ÷ <see cref="SureSkill"/>, at least 0) × the stake's S·q for Life work.
        /// A tethered bot is remembered (its hand-over line after a grant).
        /// </summary>
        private static Appraisal Walk(Record rec, Character bot, Character p, bool life, float extra)
        {
            float seconds = HullChart.Seconds(bot, p.CurrentHull, running: life, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Block(rec, bot, "走不到病人那裡", Timing.TotalTime); }
            // 2.22.9 review (board-3): an untethered appraisal forgets an older snapshot (no hand-over line for a tether given up long ago).
            if (Leases.TetherOf(bot) is BoardLease tether) { tethers[bot] = (tether.Key, tether.Label); }
            else { tethers.Remove(bot); }
            float miss = System.Math.Max(0f, 1f - NtBridge.SurgerySkill(bot) / SureSkill);
            float lives = life ? miss * rec.Lives : 0f;
            return new Appraisal(seconds + extra, exact, 0f, default, 0f, lives);
        }

        /// <summary>A blocked appraisal, the first reason of its pass kept for the dead letter (the pass's blocks counted).</summary>
        private static Appraisal Block(Record rec, Character bot, string why, double now)
        {
            if (now - rec.BlockAt > 0.5)
            {
                rec.BlockAt = now;
                rec.Blocked = 0;
                rec.Block = $"{bot.Name}：{why}";
            }
            rec.Blocked++;
            return Appraisal.Blocked(why);
        }

        /// <summary>The operation granted: started with the granted medic (StartGranted), its line, and a dropped tether's hand-over.</summary>
        private static Actuation ActOperate(Record rec, BoardLease lease)
        {
            var p = rec.Who;
            var bot = lease.Bot;
            double now = Timing.TotalTime;
            if (Surgery.OpOf(p) is Surgery.Op running)
            {
                // The same surgeon granted again (its lease handed on to itself): its running objective.
                return running.Surgeon == bot && !running.Finished && running.Closer == null ? new Actuation { Make = (l, m) => running.Objective } : null;
            }
            float walk = HullChart.Seconds(bot, p.CurrentHull);
            var op = Surgery.StartGranted(p, bot, now, out string why);
            if (op == null)
            {
                if (rec.RefusedSaid != why) { Log.Detail(LogArea.Medical, $"[CWP 手術] 開刀 {p.Name} → {bot.Name} 不成（{why}）", Color.LightGray); }
                rec.RefusedSaid = why;
                // 2.22.9 review (board-4): the patient's gate is read again at once; the tether snapshot goes (nothing was handed over).
                rec.PatientAt = double.NaN;
                tethers.Remove(bot);
                return null;
            }
            RoundLeases++;
            rec.RefusedSaid = null;
            rec.OfferedSince = double.NaN;
            bool life = op.Plan.Urgent || Surgery.Dying(p);
            string stake = life ? $"{rec.Lives:0.#} 條命" : "不急";
            Log.Key(LogArea.Medical, $"[CWP 手術] 開刀 {p.Name} → {bot.Name}（技能 {NtBridge.SurgerySkill(bot):0} ≥ {Surgery.Settings.SkillOpen:0}，路程 {walk:0} 秒，{stake}）；縫合 待命", Color.LightGreen);
            Speech.Say(bot, life ? Talk.Alert : Talk.Chatter, Topic.Medic, Lines.Get("care.surgery.go", "[patient]要開刀，我來。", ("patient", p.DisplayName)),
                $"cwpsurgerygo{p.ID}", 120f, fresh: true);
            Handoff(bot, now);
            return new Actuation { Make = (l, m) => op.Objective };
        }

        /// <summary>The closing granted: the close-up with the granted bot (CloseGranted) and its line.</summary>
        private static Actuation ActClose(Record rec, BoardLease lease)
        {
            var p = rec.Who;
            var bot = lease.Bot;
            double now = Timing.TotalTime;
            if (Surgery.OpOf(p) is not Surgery.Op op) { return null; }
            if (op.Closer == bot && !op.Finished) { return new Actuation { Make = (l, m) => op.Objective }; }
            var objective = Surgery.CloseGranted(op, bot, now, out string why);
            if (objective == null)
            {
                Log.Detail(LogArea.Medical, $"[CWP 手術] 縫合 {p.Name} → {bot.Name} 不成（{why}）", Color.LightGray);
                return null;
            }
            RoundCloses++;
            rec.CloseWhy = null;
            Speech.Say(bot, Talk.Alert, Topic.Medic, Lines.Get("care.surgery.close", "[patient]的傷口還開著，我來縫合。", ("patient", p.DisplayName)), $"cwpsurgeryclose{p.ID}", 60f, fresh: true);
            Handoff(bot, now);
            return new Actuation { Make = (l, m) => objective };
        }

        /// <summary>The granted bot had a tether when appraised and has none now (the grant dropped it): the hand-over line follows.</summary>
        private static void Handoff(Character bot, double now)
        {
            if (!tethers.TryGetValue(bot, out var t)) { return; }
            tethers.Remove(bot);
            if (Leases.TetherOf(bot) != null) { return; }
            RoundHandoffs++;
            Surgery.NoteHandoff(bot, t.Key, t.Label, now);
        }

        /// <summary>A surgery or closing lease ended: written when it wasn't done (the operation's own watch decides what follows).</summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            if (end == LeaseEnd.Done || lease?.Bot == null) { return; }
            Log.Detail(LogArea.Medical, $"[CWP 手術] {lease.Label}：{lease.Bot.Name} 放下（{why}）", Color.LightGray);
        }

        /// <summary>
        /// Once a second: an operate job offered <see cref="NoneAfter"/> s with no grant says why nobody can (care.surgery.none,
        /// at most every <see cref="NoneEvery"/> s per patient); a closing job likewise calls for help (Surgery.NoCloser).
        /// Records not published for a minute are forgotten.
        /// </summary>
        private static void DeadLetters(double now)
        {
            gone.Clear();
            foreach (var pair in records)
            {
                var rec = pair.Value;
                var p = rec.Who;
                if (p.Removed || p.IsDead || now - rec.SeenAt > 60.0) { gone.Add(pair.Key); continue; }
                if (Surgery.OpOf(p) is Surgery.Op op && !double.IsNaN(op.CloseSince) && now - op.CloseSince >= NoneAfter && Leases.Holder(CloseKey(p)) == null)
                {
                    bool first = rec.CloseWhy == null;
                    rec.CloseWhy = Surgery.NoCloser(op, now);
                    if (first) { CountNone(rec.CloseWhy); }
                }
                if (double.IsNaN(rec.OfferedSince) || now - rec.OfferedSince < NoneAfter || Leases.Holder(OperateKey(p)) != null) { continue; }
                // 2.23.1 (play 12-22 21:46, 22:06): the want is gone (the player left the bed): no job nobody took, so no "沒有空的醫官".
                if (Surgery.WantOf(p, now) == null) { rec.OfferedSince = double.NaN; continue; }
                string why = now - rec.BlockAt < 3.0 && rec.Block != null ? (rec.Blocked > 1 ? $"{rec.Block}；共 {rec.Blocked} 人不行" : rec.Block) : "沒有空的醫官";
                if (now - rec.NoteAt >= NoteEvery)
                {
                    rec.NoteAt = now;
                    Surgery.NoSurgeon(p, why);
                }
                if (now - rec.NoneAt < NoneEvery) { continue; }
                rec.NoneAt = now;
                CountNone(why);
                Log.Key(LogArea.Medical, $"[CWP 手術] 開刀 {p.Name} → 沒人能做（{why}）", Color.Orange);
                // The gate's zh words are said as written in zh-TW, by their WhyId elsewhere (FreeWhy). An outsider already told is not told twice.
                if (!Surgery.ToldNoOperation(p) && Surgery.NearestBot(p) is Character speaker)
                {
                    Speech.Say(speaker, Talk.Alert, Topic.Medic, Lines.Get("care.surgery.none", "[patient]需要開刀，可是沒人能做：[reason]。", ("patient", p.DisplayName), ("reason", FreeWhy.Words(WhyId.None, why, WhyId.Busy))),
                        $"cwpsurgerynone{p.ID}", (float)NoneEvery);
                }
            }
            foreach (int id in gone) { records.Remove(id); }
            gone.Clear();
        }

        /// <summary>Round start (Surgery's reset): records, tethers and the round's counts forgotten.</summary>
        internal static void Reset()
        {
            records.Clear();
            offeredAt = double.NaN;
            tethers.Clear();
            ResetRound();
        }
    }
}
