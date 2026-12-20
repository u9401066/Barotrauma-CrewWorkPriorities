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
        private static readonly Dictionary<string, int> noneWhy = new Dictionary<string, int>();
        /// <summary>The self-check's surgery leases per patient (reused).</summary>
        private static readonly Dictionary<int, int> leasesPer = new Dictionary<int, int>();
        /// <summary>Where a reason's words end.</summary>
        private static readonly char[] Cuts = { '：', '（', '；' };

        /// <summary>The round's surgery grants (RESULT surgery_leases).</summary>
        internal static int RoundLeases { get; private set; }
        /// <summary>The round's closing grants.</summary>
        internal static int RoundCloses { get; private set; }
        /// <summary>The round's dead letters, operate and close (RESULT surgery_none).</summary>
        internal static int RoundNone { get; private set; }
        /// <summary>The round's reactor hand-overs to an operation.</summary>
        internal static int RoundHandoffs { get; private set; }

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
            if (RoundLeases + RoundCloses + RoundNone + RoundHandoffs == 0) { return null; }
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
            return b.Append("；反應爐交接 ").Append(RoundHandoffs).ToString();
        }

        /// <summary>The round's counts and reasons from zero.</summary>
        private static void ResetRound()
        {
            noneWhy.Clear();
            RoundLeases = RoundCloses = RoundNone = RoundHandoffs = 0;
        }

        /// <summary>
        /// 手術 self-check (§10.3), null when it holds: (a) at most one surgery lease (operate or closing) per patient; (b) no
        /// Treat lease on a patient being operated on (the plan's step is Operate) for more than <see cref="TreatGrace"/> s;
        /// (c) an open incision with no hands for <see cref="NoneAfter"/> s has a closer lease or a dead-letter reason; (d) the
        /// surgery prompt's speaker (8M-10, Surgery.SurgeonFor) is the lease holder when one exists; (e) a want is offered
        /// (the board's sources call <see cref="Offer"/>).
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
            foreach (var rec in records.Values)
            {
                var p = rec.Who;
                if (p.Removed || p.IsDead) { continue; }
                var op = Surgery.OpOf(p);
                bool treat = op != null && Leases.Holder(new WorkKey(WorkKind.Treat, p.ID)) != null;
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
            return bad?.ToString();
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
