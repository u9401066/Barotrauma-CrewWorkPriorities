// 2.22.8 K2 (SPEC-2.22.8 §3.2, §3.5, §10). The DoorJob kind on the board: the spec App/BoardKinds defines (in force while
// BoardDecides), each bot's appraisal (the failure memory; for an opening, the button only on the other side: D5, the
// directed chart; then the winning plan's own appraisal), the grant (the plan's act with the executor's 15 s stall rule,
// A-8.5; the key line "[CWP 門] 門 …：關（淹水，船 0.8 條命）← 收尾想開（其他 0.1）→ Brady" and door.close), the end (the
// plan's own end; a refused write or the button on the far side kept in the failure memory by its own cause), the I7-side
// accessors (which bot holds which door now) and the 門 round line, RESULT fields and self-check (c).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K2): the DoorJob kind's spec, grants and ends.</summary>
    internal static partial class DoorIntents
    {
        /// <summary>A door job with no progress on site this long has stalled (A-8.5: a door moves in under 2 s).</summary>
        private const float StallAfter = 15f;
        /// <summary>A lease whose want differs from the winner this long fails self-check 門 (c) (the arbiter withdraws within a second).</summary>
        private const double MismatchLimit = 3.0;
        /// <summary>The "button only on the other side" line at most this often per door (s).</summary>
        private const double SideNoteEvery = 10.0;
        /// <summary>door.close at most this often per door (s): once per door per incident in practice.</summary>
        private const float CloseLineEvery = 300f;

        /// <summary>One granted door job.</summary>
        private sealed class Grant
        {
            /// <summary>The door.</summary>
            public Door Door;
            /// <summary>The plan carried out.</summary>
            public BoardJob Plan;
            /// <summary>What the grant wanted of the door.</summary>
            public DoorWant Want;
            /// <summary>Since when its want has differed from the winner (NaN: it doesn't).</summary>
            public double MismatchSince = double.NaN;
        }

        /// <summary>Grants recorded by the door executor, independent of the board's live lease index. Used by the roster check.</summary>
        internal static IEnumerable<(BoardLease Lease, WorkKey Door)> DoorGrants()
        {
            foreach (var pair in grants)
            {
                var door = pair.Value.Door;
                yield return (pair.Key, door?.Item == null || door.Item.Removed ? default : KeyOf(door));
            }
        }

        /// <summary>The live grants by lease.</summary>
        private static Dictionary<BoardLease, Grant> grants => Mine.grants;
        /// <summary>When each door's "button only on the other side" line was last written.</summary>
        private static Dictionary<int, double> sideNoted => Mine.sideNoted;

        /// <summary>Door jobs granted this round (the round line's n), to close and to open.</summary>
        internal static int Granted { get => Mine.Granted; private set => Mine.Granted = value; }
        /// <summary>Of those, to close.</summary>
        internal static int GrantedClose { get => Mine.GrantedClose; private set => Mine.GrantedClose = value; }
        /// <summary>Of those, to open.</summary>
        internal static int GrantedOpen { get => Mine.GrantedOpen; private set => Mine.GrantedOpen = value; }
        /// <summary>Granted door jobs that ended with the door as wanted.</summary>
        internal static int Done { get => Mine.Done; private set => Mine.Done = value; }

        /// <summary>
        /// The board-solved DoorJob spec, in force while <see cref="BoardDecides"/> (App/BoardKinds defines it after the default
        /// spec). The objective keeps its own priority (DoorControl.Priority or the plan's): no band of its own.
        /// </summary>
        internal static KindSpec BoardSpec() => new KindSpec(WorkKind.DoorJob)
        {
            Solver = KindSolver.Board,
            ParkCap = false,
            When = () => BoardDecides,
            Appraise = Appraise,
            Cost = (bot, offer) => Appraise(bot, offer) is var a && a.Feasible ? a.Seconds : float.PositiveInfinity,
            Act = GrantJob,
            OnEnd = Ended,
        };

        /// <summary>
        /// One bot's appraisal of a door job: kept off by the failure memory; for an opening, a closed door whose buttons are only
        /// on the far side with no way round for this bot (D5: "按鈕只在另一邊", ButtonOtherSide 30 s); then the plan's own.
        /// </summary>
        private static Appraisal Appraise(Character bot, WorkOffer offer)
        {
            double now = GameClock.Now;
            if (FailMemory.Holds(bot, offer.Key, now) is string kept) { return Appraisal.Blocked(kept); }
            var door = DoorOf(offer.Key);
            var plan = OfferedPlan(door);
            if (door == null || plan == null) { return Appraisal.Blocked("工作已撤回"); }
            if (OfferedIntent(door).Want == DoorWant.Open && !door.IsOpen && Doorways.ButtonOnlyAcross(door, bot))
            {
                NoteOtherSide(door, bot, now);
                FailMemory.Note(bot, offer.Key, EndCause.ButtonOtherSide, now, "按鈕只在另一邊");
                return Appraisal.Blocked("按鈕只在另一邊");
            }
            if (plan.Appraise != null) { return plan.Appraise(bot, offer); }
            var hull = Leases.HullOf(offer.SiteHull);
            float seconds = hull == null ? 0f : HullChart.Seconds(bot, hull);
            return float.IsInfinity(seconds) ? Appraisal.Blocked("走不到") : new Appraisal(seconds, false, 0f, default, 0f, 0f);
        }

        /// <summary>"[CWP 門] 門 D3 按鈕只在另一邊：Carl 不可行", at most every <see cref="SideNoteEvery"/> s per door.</summary>
        private static void NoteOtherSide(Door door, Character bot, double now)
        {
            int id = door.Item.ID;
            if (sideNoted.TryGetValue(id, out double at) && now - at < SideNoteEvery) { return; }
            if (sideNoted.Count > 256) { sideNoted.Clear(); }
            sideNoted[id] = now;
            Log.Detail(LogArea.Damage, $"[CWP 門] {Doorways.Label(door)} 按鈕只在另一邊：{bot.Name} 不可行", Color.Gray);
        }

        /// <summary>
        /// A grant: the plan's act for the lease's bot (none: the lease is let go at once, as BoardJobs does), the 15 s stall rule
        /// with "the door as wanted" as the measure when the plan states none, the key line and, for a close, door.close.
        /// </summary>
        private static Actuation GrantJob(BoardLease lease)
        {
            var door = DoorOf(lease.Key);
            var plan = OfferedPlan(door);
            var intent = OfferedIntent(door);
            Actuation act = null;
            if (door != null && plan != null && !intent.IsEmpty && (plan.Act != null || plan.ActFor != null) && lease.Bot != null)
            {
                grants[lease] = new Grant { Door = door, Plan = plan, Want = intent.Want };
                lease.Plan ??= plan;
                act = plan.Act != null ? plan.Act(lease) : plan.ActFor(lease.Bot);
            }
            if (act == null)
            {
                if (lease.Live) { Leases.Release(lease, LeaseEnd.Released, "沒得做了（決定改了或工作撤回）"); }
                return null;
            }
            var want = intent.Want;
            act.StallAfter = StallAfter;
            act.Measure ??= l => Differs(door, want) ? 0f : 1f;
            Granted++;
            if (want == DoorWant.Close) { GrantedClose++; }
            else { GrantedOpen++; }
            var loser = Loser(door, want);
            Log.Key(LogArea.Damage, $"[CWP 門] {Doorways.Label(door)}：{Words(intent)}{(loser.IsEmpty ? "" : $" ← {WhyWords(loser.Why)}想{(loser.Want == DoorWant.Close ? "關" : "開")}（{LayerWords(loser.Layer)} {loser.Lives:0.00}）")} → {lease.Bot.Name}", Color.LightBlue);
            if (want == DoorWant.Close) { SayClose(lease.Bot, door, intent); }
            return act;
        }

        /// <summary>
        /// door.close: an alert while a flood or fire runs, else chatter (D7); once per door per incident. 2.22.8 review (spec-4,
        /// C3, D-8.23): a fire or flood close is keyed by its incident (IncidentBook.SpeechKey of the intent's source room), so
        /// the incident is announced once across the feed, the fire team and the doors; other closes keep the door's key.
        /// </summary>
        private static void SayClose(Character bot, Door door, in DoorIntent intent)
        {
            bool incident = DoorTouch.IncidentOpen;
            string line = Lines.Get("door.close", "我去把[door]關上。", ("door", Doorways.Spoken(door)));
            string eventKey = intent.Source == 0 ? $"door:{door.Item.ID}"
                : intent.Why == DoorWhy.Fire ? IncidentBook.SpeechKey(IncidentKind.Fire, intent.Source)
                : intent.Why == DoorWhy.Flood ? IncidentBook.SpeechKey(IncidentKind.Breach, intent.Source)
                : $"door:{door.Item.ID}";
            Speech.Say(bot, incident ? Talk.Alert : Talk.Chatter, Topic.Doors, line, $"cwpdoorclose{door.Item.ID}", eventKey,
                new Stake(intent.Layer, intent.Lives, 1f, Weights.Default.WorkDoor), CloseLineEvery);
        }

        /// <summary>
        /// A door job's lease ended (after the actuator stopped its run): the plan's own end; a write the gate refused or a
        /// button found only on the far side kept in the failure memory by its own cause (DoorRefused 10 s, ButtonOtherSide 30 s).
        /// </summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease == null || !grants.TryGetValue(lease, out var g)) { return; }
            grants.Remove(lease);
            try { g.Plan.Ended?.Invoke(lease, end, why); }
            catch (System.Exception e) { Log.Problem(LogArea.Damage, $"[CWP 門] {Doorways.Label(g.Door)} 的工作結束出錯（{e.Message}）"); }
            if (g.Door?.Item != null && !g.Door.Item.Removed && !Differs(g.Door, g.Want)) { Done++; }
            if (lease.Bot == null || lease.Objective is not AIObjectiveDoor objective) { return; }
            double now = GameClock.Now;
            if (objective.Refused) { FailMemory.Note(lease.Bot, lease.Key, EndCause.DoorRefused, now, objective.Failure); }
            else if (objective.OtherSide) { FailMemory.Note(lease.Bot, lease.Key, EndCause.ButtonOtherSide, now, objective.Failure); }
        }

        /// <summary>
        /// The writer <paramref name="bot"/>'s press on <paramref name="door"/> is: Job while it holds a live DoorJob lease on that
        /// door, else Legacy (a 2.22.7 path behind a switch, or a feature's own objective).
        /// </summary>
        internal static DoorWriter WriterFor(Character bot, Door door)
        {
            if (bot == null || door == null || grants.Count == 0) { return DoorWriter.Legacy; }
            foreach (var pair in grants)
            {
                if (pair.Value.Door == door && pair.Key.Bot == bot && pair.Key.Live) { return DoorWriter.Job; }
            }
            return DoorWriter.Legacy;
        }

        /// <summary>A live DoorJob lease is on <paramref name="door"/> now (BuddyAid's request stays while one is).</summary>
        internal static bool Leased(Door door) => door?.Item != null && Leases.Holder(KeyOf(door)) is BoardLease l && l.Live;

        /// <summary>The bot holding the live DoorJob lease on <paramref name="door"/>, or null (the patrol does not count it as a user).</summary>
        internal static Character HolderOf(Door door) => door?.Item != null && Leases.Holder(KeyOf(door)) is BoardLease l && l.Live ? l.Bot : null;

        /// <summary>
        /// Once a second from <see cref="Publish"/>: each live grant's want against the door's winner, and since when they differ
        /// (for self-check 門 (c)). No allocation.
        /// </summary>
        private static void TrackMismatches(double now)
        {
            foreach (var pair in grants)
            {
                var g = pair.Value;
                if (!pair.Key.Live || g.Door?.Item == null) { continue; }
                var win = Winner(g.Door);
                if (!win.IsEmpty && win.Want == g.Want) { g.MismatchSince = double.NaN; }
                else if (double.IsNaN(g.MismatchSince)) { g.MismatchSince = now; }
            }
        }

        /// <summary>
        /// Self-check 門 (c): live DoorJob leases whose want has differed from the door's winner for more than
        /// <see cref="MismatchLimit"/> s (0 expected: the arbiter withdraws such an offer within a second); <paramref name="sample"/>
        /// one of them in words.
        /// </summary>
        internal static int Mismatched(double now, out string sample)
        {
            sample = null;
            int n = 0;
            foreach (var pair in grants)
            {
                var g = pair.Value;
                if (!pair.Key.Live || g.Door?.Item == null || double.IsNaN(g.MismatchSince) || now - g.MismatchSince <= MismatchLimit) { continue; }
                n++;
                sample ??= $"{Doorways.Label(g.Door)}：{pair.Key.Bot?.Name ?? "?"} 要{(g.Want == DoorWant.Close ? "關" : "開")}，決定是 {WinnerWords(g.Door)}（{now - g.MismatchSince:0} 秒）";
            }
            return n;
        }

        /// <summary>
        /// The 門 round line: "門：工作 n（關 a、開 b）、決定衝突 c（人命優先 x、同分關門 y）；拒絕寫入 r（玩家剛動 p、和決定不符 q）；
        /// set_state 來源：玩家 s1、船員 s2、自動 s3、不明 s4；兩個寫入者 k". Null when the board did not decide doors and
        /// nothing was seen.
        /// </summary>
        internal static string RoundLine()
        {
            int refused = DoorGate.RefusedPlayer + DoorGate.RefusedWinner;
            int signals = DoorTouch.SignalPlayer + DoorTouch.SignalBot + DoorTouch.SignalAuto + DoorTouch.SignalUnknown;
            if (!SwitchOn && Granted + refused + signals + DoorGate.TwoWriters == 0) { return null; }
            return $"門：工作 {Granted}（關 {GrantedClose}、開 {GrantedOpen}）、決定衝突 {Conflicts}（人命優先 {LifeWins}、同分關門 {TieCloses}）；" +
                $"拒絕寫入 {refused}（玩家剛動 {DoorGate.RefusedPlayer}、和決定不符 {DoorGate.RefusedWinner}）；" +
                $"set_state 來源：玩家 {DoorTouch.SignalPlayer}、船員 {DoorTouch.SignalBot}、自動 {DoorTouch.SignalAuto}、不明 {DoorTouch.SignalUnknown}；" +
                $"兩個寫入者 {DoorGate.TwoWriters}";
        }

        /// <summary>The RESULT line's door fields (" door_jobs=n door_refused=r door_writers2=k door_src_unknown=u").</summary>
        internal static string ResultFields() =>
            $" door_jobs={Granted} door_refused={DoorGate.RefusedPlayer + DoorGate.RefusedWinner} door_writers2={DoorGate.TwoWriters} door_src_unknown={DoorTouch.SignalUnknown + DoorTouch.Unexplained}";
    }
}
