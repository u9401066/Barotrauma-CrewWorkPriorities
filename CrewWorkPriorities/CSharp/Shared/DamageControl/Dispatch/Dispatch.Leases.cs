using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.0 (phase 3): the dispatch's duties as leases, and the players in damage control. The dispatch still decides
    /// who does what (its hold and margin unchanged); with &lt;Board claims&gt; on each duty is also a DamageDuty lease
    /// (a re-plan giving the same bot the same job is a heartbeat), present while the objective the job runs through is
    /// in the bot's list; the board ending it drops the duty. While the board runs and &lt;Board players&gt; is on, a
    /// player welding a breach is one welder fewer to send, and a player at the reactor (PlayerWatch, with its grace)
    /// fills the reactor's quota. Off: 2.20.7.
    /// </summary>
    internal static partial class Dispatch
    {
        /// <summary>
        /// A job without a clock (beyond the horizon) is still ship damage under way: the claim's offer carries this clock, so
        /// no mind declines it. 2.21.1 (5a): only with &lt;DamageFixes realclocks="false"&gt;; otherwise the job's own clock
        /// (infinite stays infinite) and WorkOffer.Floor keep it undeclinable without making it an emergency.
        /// </summary>
        private const float ClaimClock = 60f;
        /// <summary>4b: a bot whose duty's claim was refused isn't given a duty again for this long (another is sent).</summary>
        private const double ClaimRefusedFor = 15.0;
        /// <summary>The same "player welding" line at most this often (seconds).</summary>
        private const double WeldNoteEvery = 30.0;
        /// <summary>2.22.2 (damageboard): a duty offer's time to live; republished each second (as the claims' 3 s).</summary>
        private const float DutyTtl = 3f;
        /// <summary>
        /// 2.22.2 (damageboard): seconds added to a cell the old pick would have ranked last (a medic at the leaks, a non-designated
        /// hand at the reactor, a welder at the pumps, a device below vanilla's skill threshold); APPROX, used by Cost (the bid with &lt;BoardFixes lives&gt; off).
        /// </summary>
        private const float PreferSeconds = 60f;

        /// <summary>The roster's part of who may be given a job (CanTake): able, at home, no order, fit, not on the fire team or a post, not on more important leased work.</summary>
        private static readonly FreeNeed DutyNeed = FreeNeed.Legacy(float.NaN, FreeClaims.Unfit | FreeClaims.FireTeam | FreeClaims.Post | FreeClaims.Leased,
            FreeFlags.MainSub | FreeFlags.Aboard, null, WorkClass.Ship, WorkKind.DamageDuty);

        /// <summary>The duties' leases (P2: only while the board doesn't decide the duties, &lt;BoardFixes damageboard&gt; off; SyncLeases releases them all otherwise).</summary>
        // R35 legacy damageboard
        private static readonly ClaimBook book = new ClaimBook(WorkKind.DamageDuty, Dropped) { DropsRefused = () => Fixes.TeamLeased.On };
        /// <summary>4b: bots whose duty's claim was refused, and until when they aren't given one again.</summary>
        private static readonly Dictionary<Character, double> claimRefused = new Dictionary<Character, double>();
        /// <summary>The players last counted welding per room (for the line on change).</summary>
        private static readonly Dictionary<string, (int Players, double At)> welders = new Dictionary<string, (int, double)>();

        /// <summary>The duties' leases (the smoke check compares them with the duties).</summary>
        internal static ClaimBook DutyClaims => book;

        /// <summary>Game seconds the bot was given its current duty (NaN: none): a duty handed over between two refreshes has no lease yet.</summary>
        internal static double DutySince(Character c) => c != null && duties.TryGetValue(c, out var a) ? a.Since : double.NaN;

        /// <summary>
        /// Players count in damage control now: the board active and the duties not in shadow (shadow is 2.20.7, and Active
        /// alone is true in shadow too), and &lt;Board players&gt; (PlayerWatch.CountsInDamageControl).
        /// </summary>
        private static bool PlayersCount => WorkBoard.Active && !WorkBoard.IsShadow(WorkKind.DamageDuty) && PlayerWatch.CountsInDamageControl;

        /// <summary>Forgets the leases and the welder lines (round start).</summary>
        private static void ResetLeases()
        {
            book.Clear();
            welders.Clear();
            claimRefused.Clear();
            ResetOpen();
        }

        /// <summary>4b: the bot's duty claim was refused a moment ago (teamleased on, the board deciding the duties): the plan leaves it out.</summary>
        private static bool ClaimRefused(Character c) =>
            claimRefused.Count > 0 && claimRefused.TryGetValue(c, out double until) && Timing.TotalTime < until && Fixes.TeamLeased.On && WorkBoard.IsOn(WorkKind.DamageDuty);

        /// <summary>
        /// The hands a threat's job gets: the pumps' quota, the seal guard's allotment for a breach job, else the threat's
        /// own; with players counting, minus the players welding its breaches (never below 0, journalled when it changes).
        /// </summary>
        private static int HandsFor(DamageControl.Threat t)
        {
            int hands = t.Kind == DamageControl.ThreatKind.Pumps ? Settings.PumpHands : t.Gaps != null ? SealGuard.Hands(t.Gaps, t.Hands) : t.Hands;
            if (!PlayersCount || t.Kind is not (DamageControl.ThreatKind.Pool or DamageControl.ThreatKind.Buoyancy or DamageControl.ThreatKind.Crush)) { return hands; }
            int players = 0;
            Hull room = null;
            foreach (var c in Character.CharacterList)
            {
                if (!PlayerWatch.IsHuman(c)) { continue; }
                var gap = PlayerWatch.WeldingGap(c);
                if (gap == null) { continue; }
                bool ours = t.Gaps != null ? t.Gaps.Contains(gap) : t.Hull != null && gap.linkedTo.Contains(t.Hull);
                if (!ours) { continue; }
                players++;
                room ??= gap.linkedTo.OfType<Hull>().FirstOrDefault();
            }
            int left = Math.Max(0, hands - players);
            NoteWelders(room ?? t.Hull, players, hands - left);
            return left;
        }

        /// <summary>"[CWP 名冊] 玩家在 壓載艙B 焊破洞：損管少派 1 人" when the count for a room changes (at most every 30 s for the same count).</summary>
        private static void NoteWelders(Hull room, int players, int fewer)
        {
            if (room == null) { return; }
            string name = PlayerWatch.RoomName(room);
            double now = Timing.TotalTime;
            if (welders.TryGetValue(name, out var last) && last.Players == players && now - last.At < WeldNoteEvery) { return; }
            if (players == 0 && !welders.ContainsKey(name)) { return; }
            welders[name] = (players, now);
            if (players == 0) { welders.Remove(name); return; }
            Journal.Note(Journal.Roster, $"玩家在 {name} 焊破洞：損管少派 {fewer} 人");
        }

        /// <summary>
        /// The reactor's quota counts this one as a player at the controls: with players counting, PlayerWatch (the controls
        /// or a linked controller, with its 5 s grace) on top of 2.20.7's test; else 2.20.7 (a player with the reactor selected).
        /// The old test stays inside: AtItem names one player per reactor, and 2.20.7 counted two players at one reactor twice.
        /// </summary>
        private static bool PlayerAtReactor(Character c, List<Item> reactors)
        {
            if (c.IsPlayer && reactors.Contains(c.SelectedItem)) { return true; }
            if (!PlayersCount || !PlayerWatch.IsHuman(c)) { return false; }
            foreach (var reactor in reactors)
            {
                if (PlayerWatch.AtItem(reactor) == c) { return true; }
            }
            return false;
        }

        /// <summary>After the plan: every duty holds its lease (claims on), the others' are released; off: nothing (2.20.7).</summary>
        private static void SyncLeases()
        {
            if (!Config.IsAuthority) { return; }
            // 2.22.2 (damageboard): the board grants the duties from Dispatch.Publish; the dispatch's own claims are let go.
            if (BoardDecides)
            {
                if (book.Count > 0) { book.ReleaseAll(LeaseEnd.Reset, "損管任務交給工作板"); }
                return;
            }
            if (!WorkBoard.IsOn(WorkKind.DamageDuty) || !On)
            {
                if (book.Count > 0) { book.ReleaseAll(On ? LeaseEnd.Reset : LeaseEnd.Done, On ? "損管任務不再登記租約" : "損管解除"); }
                return;
            }
            WorkBoard.Guard(WorkKind.DamageDuty, HoldDuties, book.Clear);
        }

        /// <summary>Asks for (or beats) each duty's lease; releases the leases of bots without a duty now.</summary>
        private static void HoldDuties()
        {
            book.ReleaseUnless(duties.ContainsKey, LeaseEnd.Released, "沒有損管任務了");
            foreach (var pair in duties.ToList())
            {
                var bot = pair.Key;
                var job = pair.Value.Job;
                if (!duties.TryGetValue(bot, out var a) || a.Job != job || !Config.IsManagedBot(bot)) { continue; }
                var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
                var site = job.Item?.CurrentHull ?? job.Hull;
                int target = job.Item?.ID ?? job.Hull?.ID ?? 0;
                int first = (int)job.Duty * WorkKey.FamilySlots;
                var key = new WorkKey(WorkKind.DamageDuty, target, book.Slot(bot, target, first, WorkKey.FamilySlots));
                bool real = Fixes.RealClocks.On;
                var offer = new WorkOffer(key, $"損管：{Name(job)}", "Dispatch", LeaseRules.ClassValue(WorkClass.Ship),
                    clock: DutyClock(job.Clock, real), siteHull: site?.ID ?? 0,
                    needs: job.Duty == Duty.Seal ? WorkNeeds.BothHands | WorkNeeds.Welder : WorkNeeds.None, ttl: 3f, floor: real);
                var need = new FreeNeed(WorkKind.DamageDuty, WorkClass.Ship, float.NaN, site, DutyNeed.Flags, DutyNeed.Claims);
                // R35 legacy damageboard (P2: HoldDuties runs only while BoardDecides is false)
                var verdict = book.Hold(bot, offer, need, $"損管調度：{Name(job)}", DutyObjective(manager, bot), () => Present(bot, job));
                if (verdict == AdmitVerdict.Refuse && Fixes.TeamLeased.On) { ClaimDenied(bot, job); }
            }
            if (claimRefused.Count == 0) { return; }
            foreach (var gone in claimRefused.Where(p => Timing.TotalTime >= p.Value).Select(p => p.Key).ToList()) { claimRefused.Remove(gone); }
        }

        /// <summary>
        /// The clock a duty's claim carries: 5a (realclocks) the job's own (NaN: none, infinite); off: the fake 60 s for a job
        /// without one, as in 2.21.0.
        /// </summary>
        private static float DutyClock(float clock, bool real) =>
            real ? (float.IsNaN(clock) ? float.PositiveInfinity : clock) : float.IsInfinity(clock) || float.IsNaN(clock) ? ClaimClock : clock;

        /// <summary>
        /// 4b (teamleased): the bot's duty claim was refused (it stays on work worth more): it no longer counts as the job's
        /// hand, the duty is dropped and the next plan sends someone else; it isn't given a duty for <see cref="ClaimRefusedFor"/>.
        /// </summary>
        private static void ClaimDenied(Character bot, Job job)
        {
            if (!duties.Remove(bot)) { return; }
            claimRefused[bot] = Timing.TotalTime + ClaimRefusedFor;
            Audit.Count(Audit.Mechanism.Dispatch, "被拒換人");
            string why = book.RefusedWhy(bot) ?? "被拒";
            Journal.Note(Journal.Handover, $"損管：{bot.Name} 沒拿到 {Name(job)} 的租約（{why}）→ 不算人手，改派別人");
        }

        /// <summary>The bot still has this job and the objective it runs through is in its list (raised or on its way).</summary>
        private static bool Present(Character bot, Job job) =>
            duties.TryGetValue(bot, out var a) && Same(a.Job, job) &&
            DutyObjective((bot.AIController as HumanAIController)?.ObjectiveManager, bot) != null;

        /// <summary>
        /// The board ended a duty's lease (no presence, unfit…): the duty is dropped and re-planned. A device isn't given back
        /// to the bot for <see cref="RefuseSeconds"/> only when the lease's cause blames it (2.21.1, 4c:
        /// <see cref="EndCauses.Penalised"/>; Unknown as in 2.21.0); a reflex, an order or more urgent work doesn't.
        /// </summary>
        private static void Dropped(Character bot, LeaseEnd end, string why)
        {
            if (!duties.TryGetValue(bot, out var a)) { return; }
            duties.Remove(bot);
            var cause = book.LastCause(bot);
            bool penalised = EndCauses.Penalised(cause);
            if (a.Job.Item != null && penalised) { refused[(bot, a.Job.Item)] = Timing.TotalTime + RefuseSeconds; }
            if (a.Job.Item != null && !penalised) { Audit.Count(Audit.Mechanism.Dispatch, "放下不記退避"); }
            if (!Config.IsAuthority) { return; }
            string words = cause == EndCause.Unknown ? "" : $"，{EndCauses.Words(cause)}";
            Journal.Note(Journal.Handover, $"損管：{bot.Name} 放下 {Name(a.Job)}（{(string.IsNullOrEmpty(why) ? end.ToString() : why)}{words}）→ 重新分派");
        }
    }
}
