// 2.22.9 K2 (SPEC-2.22.9 §10.2, §10.3, §11): the surgery jobs' round line, RESULT counts and self-check (手術 a–d). The
// self-check prints only when something is wrong (the integrator's live check calls Check and RoundLine, NOTES-K2 §3).
using Barotrauma;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The surgery jobs' round line and self-check (2.22.9 §10).</summary>
    internal static partial class SurgeryJobs
    {
        /// <summary>A Treat lease may outlast the operation's start by this long (the release runs in the next board second).</summary>
        private const double TreatGrace = 3.0;
        /// <summary>The closer's dead letter may come this long after <see cref="NoneAfter"/> (the once-a-second pass).</summary>
        private const double CloseSlack = 5.0;
        /// <summary>The board publishes once a second; a want older than this without an offer pass means it is not wired.</summary>
        private const double OfferSlack = 10.0;

        /// <summary>The round's dead-letter reasons (the round line's 原因), at most 16 kinds.</summary>
        private static Dictionary<string, int> noneWhy => Mine.noneWhy;
        /// <summary>The self-check's surgery leases per patient (reused).</summary>
        private static readonly Dictionary<int, int> leasesPer = new Dictionary<int, int>();
        /// <summary>2.22.9 recheck 3 (r3b-1): since when each open incision with nobody at work has had its Treat offer withdrawn.</summary>
        private static Dictionary<Surgery.Op, double> bareSince => Mine.bareSince;
        /// <summary>The operations no longer in that state this pass (reused).</summary>
        private static readonly List<Surgery.Op> bareGone = new List<Surgery.Op>();
        /// <summary>Where a reason's words end.</summary>
        private static readonly char[] Cuts = { '：', '（', '；' };

        /// <summary>The round's surgery grants (RESULT surgery_leases).</summary>
        internal static int RoundLeases { get => Mine.RoundLeases; private set => Mine.RoundLeases = value; }
        /// <summary>The round's closing grants.</summary>
        internal static int RoundCloses { get => Mine.RoundCloses; private set => Mine.RoundCloses = value; }
        /// <summary>The round's dead letters, operate and close (RESULT surgery_none).</summary>
        internal static int RoundNone { get => Mine.RoundNone; private set => Mine.RoundNone = value; }
        /// <summary>The round's reactor hand-overs to an operation.</summary>
        internal static int RoundHandoffs { get => Mine.RoundHandoffs; private set => Mine.RoundHandoffs = value; }
        /// <summary>2.22.9 review (board-1): open incisions left with the board's jobs not on (the radio call made, closing handed to vanilla).</summary>
        internal static int RoundOffBoard { get => Mine.RoundOffBoard; private set => Mine.RoundOffBoard = value; }
        /// <summary>The operations whose off-board line was written (once per operation).</summary>
        private static HashSet<Surgery.Op> offNoted => Mine.offNoted;

        /// <summary>
        /// 2.22.9 review (board-1, experience-1): every second while the board's jobs are not on (off, shadow or isolated): an
        /// incision CWP's own surgeon left open for <see cref="NoneAfter"/> s still gets the radio call for help (Surgery.NoCloser,
        /// at most once a minute) and one F3 line: nobody is picked (D1), but the patient is never left open in silence, because
        /// vanilla does not close Neurotrauma incisions.
        /// </summary>
        internal static void OffBoard(double now)
        {
            if (On || !Config.IsAuthority) { return; }
            foreach (var op in Surgery.OpList)
            {
                var p = op.Patient;
                if (p.Removed || p.IsDead || double.IsNaN(op.CloseSince) || now - op.CloseSince < NoneAfter) { continue; }
                string why = Surgery.NoCloser(op, now);
                if (!offNoted.Add(op)) { continue; }
                RoundOffBoard++;
                Log.Key(LogArea.Medical, $"[CWP 手術] {p.Name} 的傷口還開著，工作板的工作沒開（關、影子模式或本回合交給原版）→ 不派人縫合，已用無線電求助（{why}）",
                    Microsoft.Xna.Framework.Color.Orange);
            }
        }

        /// <summary>One dead letter counted, its reason's words (after a bot's "名字：", before the first "（" or "；") tallied.</summary>
        private static void CountNone(string why)
        {
            RoundNone++;
            string words = why ?? "?";
            int colon = words.IndexOf('：');
            if (colon > 0 && colon < words.Length - 1) { words = words.Substring(colon + 1); }
            int cut = words.IndexOfAny(Cuts);
            if (cut > 0) { words = words.Substring(0, cut); }
            if (noneWhy.Count < 16 || noneWhy.ContainsKey(words)) { noneWhy[words] = noneWhy.TryGetValue(words, out int n) ? n + 1 : 1; }
        }

        /// <summary>The round line (§10.2): 手術：開刀租約 n、縫合 c、沒人能做 d（原因…）；反應爐交接 h. Null: nothing this round.</summary>
        internal static string RoundLine()
        {
            if (RoundLeases + RoundCloses + RoundNone + RoundHandoffs + RoundOffBoard == 0) { return null; }
            var b = new StringBuilder();
            b.Append("手術：開刀租約 ").Append(RoundLeases).Append("、縫合 ").Append(RoundCloses).Append("、沒人能做 ").Append(RoundNone);
            if (noneWhy.Count > 0)
            {
                b.Append('（');
                bool first = true;
                foreach (var pair in noneWhy)
                {
                    if (!first) { b.Append('、'); }
                    first = false;
                    b.Append(pair.Key).Append(' ').Append(pair.Value);
                }
                b.Append('）');
            }
            b.Append("；反應爐交接 ").Append(RoundHandoffs);
            if (RoundOffBoard > 0) { b.Append("；工作板沒開時傷口開著求助 ").Append(RoundOffBoard); }
            return b.ToString();
        }

        /// <summary>
        /// 手術 self-check (§10.3), null when it holds: (a) at most one surgery lease (operate or closing) per patient; (b) no
        /// Treat lease on a patient being operated on (someone at work on it, Surgery.AtWork) for more than <see cref="TreatGrace"/>
        /// s, and no open incision with nobody at work whose Treat offer stays withdrawn that long (recheck 3, r3b-1);
        /// (c) an open incision with no hands for <see cref="NoneAfter"/> s has a closer lease or a dead-letter reason; (d) the
        /// surgery prompt's speaker (8M-10, Surgery.SurgeonFor) is the lease holder when one exists; (e) a want is offered
        /// (the board's sources call <see cref="Offer"/>); (f) with the board's jobs not on, an incision open past
        /// <see cref="NoneAfter"/> s got the radio call (2.22.9 review, board-1); (g) an injury waiting for an operation is named (<see cref="Unnamed"/>).
        /// </summary>
        internal static string Check(double now)
        {
            StringBuilder bad = null;
            leasesPer.Clear();
            var table = Leases.Table;
            for (int i = 0; i < table.Count; i++)
            {
                var l = table[i];
                if (l == null || !l.Live || l.Key.Kind != WorkKind.Job || (l.Key.Sub != OperateSource && l.Key.Sub != CloseSource)) { continue; }
                leasesPer.TryGetValue(l.Key.Target, out int n);
                leasesPer[l.Key.Target] = ++n;
                if (n == 2) { Add(ref bad, $"(a) #{l.Key.Target} 有 2 個手術租約"); }
            }
            leasesPer.Clear();
            if (On && Surgery.WantList.Count > 0 && (double.IsNaN(offeredAt) || now - offeredAt > OfferSlack))
            {
                Add(ref bad, $"(e) 有 {Surgery.WantList.Count} 個開刀需求，手術工作卻 {(double.IsNaN(offeredAt) ? "從沒" : $"{now - offeredAt:0} 秒沒")}上工作板（BoardKinds 沒接 SurgeryJobs.Offer？）");
            }
            if (!On)
            {
                foreach (var op in Surgery.OpList)
                {
                    if (op.Patient.Removed || op.Patient.IsDead || double.IsNaN(op.CloseSince) || now - op.CloseSince <= NoneAfter + CloseSlack) { continue; }
                    if (now - op.HelpSaid > 60.0 + CloseSlack) { Add(ref bad, $"(f) {op.Patient.Name} 傷口開著 {now - op.CloseSince:0} 秒，工作板沒開，也沒有用無線電求助"); }
                }
            }
            foreach (var rec in records.Values)
            {
                var p = rec.Who;
                if (p.Removed || p.IsDead) { continue; }
                var op = Surgery.OpOf(p);
                bool treat = op != null && Surgery.HandsOn(p) && Leases.Holder(new WorkKey(WorkKind.Treat, p.ID)) != null;
                if (!treat) { rec.TreatSince = double.NaN; }
                else if (double.IsNaN(rec.TreatSince)) { rec.TreatSince = now; }
                else if (now - rec.TreatSince > TreatGrace) { Add(ref bad, $"(b) {p.Name} 開刀中還有治療租約 {now - rec.TreatSince:0} 秒"); }
                if (op != null && !double.IsNaN(op.CloseSince) && now - op.CloseSince > NoneAfter + CloseSlack && Leases.Holder(CloseKey(p)) == null && rec.CloseWhy == null)
                {
                    Add(ref bad, $"(c) {p.Name} 傷口開著沒人縫 {now - op.CloseSince:0} 秒，也沒有原因");
                }
                if (Leases.Holder(OperateKey(p))?.Bot is Character holder && Surgery.SurgeonFor(p) is Character named && named != holder)
                {
                    Add(ref bad, $"(d) {p.Name} 的開刀租約是 {holder.Name}，叫玩家的卻是 {named.Name}");
                }
            }
            Bare(now, ref bad);
            Unnamed(ref bad);
            return bad?.ToString();
        }

        /// <summary>
        /// 手術 (g), 2.26.0: what only an operation cures, can wait and is seen by the crew is named in the medic's assessment. Two ways to one
        /// answer: the beds' needs (SurgicalNeeds) and the ward round's brief, which until 2.26.0 left out broken ribs under a bandage.
        /// </summary>
        private static void Unnamed(ref StringBuilder bad)
        {
            Character medic = null;
            foreach (var c in WorldState.caregivers) { if (Config.IsManagedBot(c)) { medic = c; break; } }
            if (medic == null) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (c == medic || c.Removed || c.IsDead || !Patients.IsCrew(c)) { continue; }
                foreach (var a in MedicalKnowledge.SurgicalNeeds(c, medic, Surgery.Examined(c)))
                {
                    // Below 20 (its first five seconds) the assessment leaves out what costs no vitality.
                    if (a.Strength < 20f || !MedicalKnowledge.ElectiveOperation(a) || MedicalKnowledge.BriefOf(c, medic)?.Conditions.Contains(a.Identifier) == true) { continue; }
                    Add(ref bad, $"(g) {c.Name} 的 {a.Prefab.Name.Value} 要開刀，醫官的評估卻沒有提到");
                }
            }
        }

        /// <summary>
        /// 手術 (b), recheck 3 (r3b-1): an incision left open with nobody at work on it (no hands, no surgery or closing lease)
        /// keeps its Treat offer; one still withdrawn (advisory, not for a player) past <see cref="TreatGrace"/> s is a finding.
        /// 2.22.10.2 C0: (b) asks Surgery.HandsOn, the predicate the Treat offer follows (K2 narrows it to the hands at the patient).
        /// </summary>
        private static void Bare(double now, ref StringBuilder bad)
        {
            bareGone.Clear();
            foreach (var op in bareSince.Keys) { bareGone.Add(op); }
            foreach (var op in Surgery.OpList)
            {
                var p = op.Patient;
                if (p.Removed || p.IsDead || !op.Open || Surgery.HandsOn(p) || Patients.PlayerHolds(p, out _)
                    || !Patients.CareOffer(p, out var offer) || !offer.Advisory) { continue; }
                bareGone.Remove(op);
                if (!bareSince.TryGetValue(op, out double since)) { bareSince[op] = now; }
                else if (now - since > TreatGrace) { Add(ref bad, $"(b) {p.Name} 傷口開著沒人在做 {now - since:0} 秒，治療卻還被收回"); }
            }
            foreach (var op in bareGone) { bareSince.Remove(op); }
            bareGone.Clear();
        }

        /// <summary>Appends one finding to the self-check's text.</summary>
        private static void Add(ref StringBuilder bad, string finding)
        {
            bad ??= new StringBuilder();
            if (bad.Length > 0) { bad.Append('；'); }
            bad.Append(finding);
        }
    }
}
