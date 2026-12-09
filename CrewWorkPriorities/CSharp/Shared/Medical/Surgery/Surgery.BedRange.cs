// 2.21.1 (C-09, <CareFixes bedrange>): a patient drifting out of the bed's range during surgery gets a grace and is pulled back.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The bed's range during an operation (2.21.1, C-09): a limb left exposed out of the safe conditions by a bed aborted
    /// the operation after 3 s; a downed patient nudged a little out of the bed's range (pushed by the surgeon, floating)
    /// lost it for a moment's drift. With the switch on the grace is <see cref="BedGrace"/> s in all, and meanwhile the
    /// surgeon, next to them, takes hold of them and steps toward the bed (vanilla's drag brings them along) until they are
    /// back in range. Every abort is written to the audit with its reason and the patient's distance from the bed.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>Seconds a patient may be out of the bed's range with a limb exposed before the operation aborts (switch on; off: 3 s).</summary>
        internal const double BedGrace = 6.0;
        /// <summary>The surgeon stops stepping within this distance (px) of the bed's centre: the drag brings the patient the rest.</summary>
        private const float PullStop = 20f;
        /// <summary>The audit's word for an aborted operation (the 【…】 of the line).</summary>
        private const string AbortCategory = "手術中止";

        /// <summary>Operations whose surgeon is pulling the patient back into a bed's range, and that bed.</summary>
        private static readonly Dictionary<Op, Station> bedPulls = new Dictionary<Op, Station>();

        /// <summary>The bed the patient lies at (their transfer's, else the nearest in their room; null: none).</summary>
        private static Station BedOf(Character p)
        {
            if (JobOf(p)?.Station is Station s && stations.Contains(s)) { return s; }
            return stations.Where(b => SameRoom(p.CurrentHull, b)).OrderBy(b => Vector2.DistanceSquared(p.WorldPosition, Centre(b))).FirstOrDefault();
        }

        /// <summary>The patient's distance from the bed and the range kept there, in words ("距床 230 px／範圍 180 px"; "附近沒有病床").</summary>
        private static string BedDistance(Character p)
        {
            var bed = p == null ? null : BedOf(p);
            return bed == null ? "附近沒有病床" : $"距床 {Vector2.Distance(p.WorldPosition, Centre(bed)):0} px／範圍 {bed.Range * Settings.Keep:0} px";
        }

        /// <summary>
        /// A limb is exposed out of the safe conditions by a bed (DangerOf): null while within the grace (3 s; with the
        /// switch on <see cref="BedGrace"/> s, and the surgeon pulls the patient back meanwhile), else the abort's reason with
        /// the distance from the bed.
        /// </summary>
        private static string OutOfBed(Op op, double now)
        {
            if (double.IsNaN(op.UnsafeSince)) { op.UnsafeSince = now; }
            double gone = now - op.UnsafeSince;
            bool grace = Fixes.BedRange.On;
            if (gone <= (grace ? BedGrace : UnsafeFor))
            {
                if (grace) { Pull(op); }
                return null;
            }
            return $"病人離開了病床範圍（{BedDistance(op.Patient)}，{gone:0} 秒；撐開的部位沒有保護）";
        }

        /// <summary>The limbs are safe again (back in range): the grace starts over and a pull ends.</summary>
        private static void BackInBed(Op op)
        {
            op.UnsafeSince = double.NaN;
            EndPull(op);
        }

        /// <summary>
        /// Within the grace: a downed patient out of the bed's range, nobody else holding them, the surgeon next to them and
        /// not on a ladder: it takes hold of them (and steps toward the bed: <see cref="PullStep"/>).
        /// </summary>
        private static void Pull(Op op)
        {
            var p = op.Patient;
            var m = op.Hands;
            var bed = BedOf(p);
            if (bed == null || m == null || !p.IsIncapacitated || Kept(p, bed) || m.IsClimbing || !Near(m, p) || (p.SelectedBy != null && p.SelectedBy != m)) { return; }
            if (!bedPulls.ContainsKey(op))
            {
                if (bedPulls.Count > 16) { bedPulls.Clear(); }
                Audit.Count(Audit.Mechanism.Surgery, "手術中拉回病床範圍");
                DebugConsole.NewMessage($"[CWP 手術] {m.Name} 抓住 {p.Name} 拉回病床範圍（{BedDistance(p)}；寬限 {BedGrace:0} 秒）", Color.LightBlue);
            }
            bedPulls[op] = bed;
            if (m.SelectedCharacter != p) { m.SelectCharacter(p); }
        }

        /// <summary>
        /// For the surgeon's objective, every frame by the patient: while it pulls them back, the direction to step toward
        /// the bed (false: no pull, or already at the bed); a pull that is over (back in range, the operation over, the switch
        /// off) lets go of them.
        /// </summary>
        internal static bool PullStep(Op op, Character m, out Vector2 direction)
        {
            direction = Vector2.Zero;
            if (op == null || !bedPulls.TryGetValue(op, out var bed)) { return false; }
            var p = op.Patient;
            if (!Fixes.BedRange.On || op.Finished || m != op.Hands || p.Removed || p.IsDead || !stations.Contains(bed) || Kept(p, bed))
            {
                EndPull(op);
                return false;
            }
            float dx = Centre(bed).X - m.WorldPosition.X;
            if (Math.Abs(dx) < PullStop) { return false; }
            direction = new Vector2(Math.Sign(dx), 0f);
            return true;
        }

        /// <summary>A pull is over: the surgeon lets go of the patient it took hold of.</summary>
        private static void EndPull(Op op)
        {
            if (!bedPulls.Remove(op)) { return; }
            if (op.Hands is Character m && m.SelectedCharacter == op.Patient) { m.DeselectCharacter(); }
        }

        /// <summary>An operation aborted: the reason and the patient's distance from the bed go to the audit (once per operation).</summary>
        private static void AuditAbort(Op op, string why)
        {
            EndPull(op);
            var p = op.Patient;
            Audit.Count(Audit.Mechanism.Surgery, "手術中止");
            Audit.Note(AbortCategory, Audit.Mechanism.Surgery, $"手術中止:{p.ID}:{op.Started:0}",
                $"{op.Hands?.Name ?? "?"} 中止替 {p.Name} 開刀：{why}（{BedDistance(p)}；{(Fixes.BedRange.On ? $"病床寬限 {BedGrace:0} 秒" : "病床寬限 3 秒（bedrange 關）")}）");
        }
    }
}
