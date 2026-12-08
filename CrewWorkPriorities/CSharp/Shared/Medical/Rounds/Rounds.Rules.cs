using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The ward round's rules without the game: when the caregiver is free for one, when one may start, who is due, who
    /// is next, when a visit or a stalled round is given up, and what is said at the end. All pure and self-tested.
    /// </summary>
    internal static partial class Rounds
    {
        /// <summary>A chore with something in the hands (tidying drops what it carries when interrupted) is finished first, for at most this long.</summary>
        internal const double ChoreGrace = 45.0;
        /// <summary>
        /// A scanner the caregiver carries without a charge is given this long to be recharged before a round starts
        /// (review of 2.20.5: the round, ranking above the recharge chore, went first as a look without it, and with the
        /// battery in, everyone was due again at once and the round was made twice).
        /// </summary>
        internal const double ScannerGrace = 120.0;
        /// <summary>Seconds spent on one crewmate before the round moves on (the look itself comes on top).</summary>
        internal const double VisitLimit = 60.0;
        /// <summary>Someone the caregiver couldn't get to isn't tried again for this long, doubled with every miss in a row (<see cref="RetryDelay"/>).</summary>
        internal const double RetryAfter = 300.0;
        /// <summary>A round that hasn't been worked on for this long, or has lasted this long in all, is closed with what was seen; who is left is still due.</summary>
        internal const double StallLimit = 300.0, RoundLimit = 1200.0;
        private const int LineLimit = 180;
        private const int Named = 4;

        /// <summary>
        /// Why the caregiver has no time for a round now (null: it has): a fight, boarders, damage control, a fire, not fit
        /// itself, a player's order, a patient it could be treating, a medical job of its own under way (making medicine,
        /// drawing or typing blood), or standing by for a patient it can't treat (<see cref="StandbyHolds"/>).
        /// Checked by cwp:selftest.
        /// </summary>
        internal static string Busy(bool combat, bool boarded, bool damageControl, bool fire, bool unfit, bool ordered, int patients, bool ownJob, bool standby)
        {
            if (combat) { return "戰鬥中"; }
            if (boarded) { return "有敵人登艦"; }
            if (damageControl) { return "損管中"; }
            if (fire) { return "船上失火"; }
            if (unfit) { return "醫官自己受傷或不在船上"; }
            if (ordered) { return "醫官有玩家的命令"; }
            if (patients > 0) { return $"有 {patients} 個傷患能治"; }
            if (ownJob) { return "醫官正在備藥、抽血或驗血型"; }
            return standby ? "剛開始在病人旁待命" : null;
        }

        /// <summary>
        /// A standby holds the round back only for its first <paramref name="interval"/> seconds
        /// (<paramref name="standingBy"/>: how long it has lasted, negative when there is none). Review of 2.20.5: with a
        /// patient nothing aboard treats, the caregiver stands by for the whole trip, which is just when the rest of the
        /// crew wants looking at; after that the standby steps aside for the round and is gone back to. Checked by
        /// cwp:selftest.
        /// </summary>
        internal static bool StandbyHolds(double standingBy, float interval) => standingBy >= 0.0 && standingBy < interval;

        /// <summary>
        /// A round may start: the caregiver is free, the last one started at least <paramref name="interval"/> seconds ago
        /// and someone is due; a chore it has in its hands is finished first, for at most <see cref="ChoreGrace"/> seconds,
        /// and a scanner without a charge is waited for, for at most <see cref="ScannerGrace"/>. Checked by cwp:selftest.
        /// </summary>
        internal static bool MayStart(bool free, double sinceLast, float interval, int due, bool midChore, double waited, bool scannerFlat = false, double flatFor = 0.0) =>
            free && sinceLast >= interval && due > 0 && (!midChore || waited >= ChoreGrace) && (!scannerFlat || flatFor >= ScannerGrace);

        /// <summary>
        /// How long someone the caregiver couldn't get to is left alone: <see cref="RetryAfter"/> seconds, doubled with
        /// every miss in a row, up to twice the visiting interval. Review of 2.20.5: one crewmate in a room the bots can't
        /// enter started a round of its own every five minutes, twelve an hour. Checked by cwp:selftest.
        /// </summary>
        internal static double RetryDelay(int missesInARow, float every) =>
            Math.Min(RetryAfter * Math.Pow(2.0, Math.Clamp(missesInARow - 1, 0, 8)), Math.Max(RetryAfter, 2.0 * every));

        /// <summary>
        /// Someone a round looks at, at all: one of the crew (or, since 2.20.7, a passenger or dweller the crew treats:
        /// <paramref name="crew"/> is the caller's "one of ours"), alive, at home, not the caregiver itself and not paused
        /// in a stasis bag; conscious or not, a bot or (with players="true") a player. Checked by cwp:selftest.
        /// </summary>
        internal static bool Visits(bool self, bool alive, bool crew, bool aboard, bool held, bool player, bool players) =>
            !self && alive && crew && aboard && !held && (!player || players);

        /// <summary>
        /// Due for a visit: the round last looked at them <paramref name="every"/> seconds ago or more (never: infinite), or
        /// that visit was only a look (<paramref name="scanned"/> false) and the caregiver has a working scanner now, so
        /// they are seen again, properly. Checked by cwp:selftest.
        /// </summary>
        internal static bool Due(double sinceVisit, bool scanned, bool scans, float every) => sinceVisit >= every || (scans && !scanned);

        /// <summary>How far it is to walk, roughly, as vanilla's rescuer counts it: a deck up or down costs double.</summary>
        internal static float Walk(float dx, float dy) => Math.Abs(dx) + Math.Abs(dy) * 2f;

        /// <summary>
        /// Who is visited next: the nearest by <see cref="Walk"/> from where the caregiver stands now (the lower id on a
        /// tie, so the order doesn't flip), or -1 when nobody is left. Checked by cwp:selftest.
        /// </summary>
        internal static int Next(IReadOnlyList<(int Id, float Dx, float Dy)> due)
        {
            int best = -1;
            for (int i = 0; i < due.Count; i++)
            {
                if (best < 0) { best = i; continue; }
                float a = Walk(due[i].Dx, due[i].Dy), b = Walk(due[best].Dx, due[best].Dy);
                if (a < b || (a == b && due[i].Id < due[best].Id)) { best = i; }
            }
            return best;
        }

        /// <summary>The caregiver has been after this one long enough without finishing its look (they keep moving): the round moves on. Checked by cwp:selftest.</summary>
        internal static bool GivesUp(double spent, float examine) => spent > VisitLimit + examine;

        /// <summary>
        /// A round nobody has worked on for <see cref="StallLimit"/> seconds, or that began <see cref="RoundLimit"/> seconds
        /// ago, is closed: it never waits, or goes on, for ever. Checked by cwp:selftest.
        /// </summary>
        internal static bool Overdue(double sinceWorked, double sinceStart) => sinceWorked > StallLimit || sinceStart > RoundLimit;

        /// <summary>
        /// The end of a round: the console line (who was seen, what was found, who was missed, and that it was only a look
        /// without a scanner), and the radio line, which is null when nothing new was found: nobody is told that everyone
        /// is fine, nor the same findings again every round (review of 2.20.5: two crewmates with organ damage nothing
        /// aboard treats were radioed every ten minutes all session). News: the diagnosis was new or had changed.
        /// <paramref name="interrupted"/>: why the round stopped early (null: it is done), with <paramref name="left"/>
        /// still to be seen. Checked by cwp:selftest.
        /// </summary>
        internal static (string Console, string Radio) Closing(string medic, IReadOnlyList<(string Name, string Finding, bool Scanned, bool News)> seen,
            IReadOnlyList<(string Name, string Why)> missed, string interrupted, int left = 0)
        {
            var found = seen.Where(s => !string.IsNullOrEmpty(s.Finding)).ToList();
            var news = found.Where(f => f.News).ToList();
            int looks = seen.Count(s => !s.Scanned);
            string how = seen.Count == 0 ? "" : looks == 0 ? "，用健康掃描器" : looks == seen.Count ? "，沒有能用的健康掃描器，只看外表看得出來的" : $"，其中 {looks} 人沒有掃描到，只看外表";
            string console = $"{medic} 巡房{(interrupted != null ? $"中斷（{interrupted}）" : "完畢")}：" +
                (seen.Count == 0 ? "沒有看到任何人" : $"看了 {seen.Count} 人（{string.Join("、", seen.Select(s => s.Name))}{how}）") +
                (seen.Count == 0 ? "" : found.Count == 0 ? "｜都沒有狀況" : $"｜發現：{string.Join("；", found.Select(f => $"{f.Name} {f.Finding}{(f.News ? "" : "（和上次一樣）")}"))}") +
                (missed.Count > 0 ? $"｜沒看成：{string.Join("、", missed.Select(m => $"{m.Name}（{m.Why}）"))}" : "") +
                (left > 0 ? $"｜還沒看 {left} 人，有空再巡" : "");
            if (news.Count == 0) { return (console, null); }
            string radio = $"巡房{(interrupted != null ? "先到這裡" : "完畢")}：{string.Join("、", news.Take(Named).Select(f => f.Name))}{(news.Count > Named ? $"等 {news.Count} 人" : "")}有{(found.Count > news.Count ? "新的" : "")}狀況" +
                (found.Count > news.Count ? $"，{found.Count - news.Count} 人和上次一樣" : "") +
                (seen.Count > found.Count ? $"，其他 {seen.Count - found.Count} 人沒問題" : "") + (missed.Count > 0 ? $"，{missed.Count} 人沒看到" : "") +
                (looks > 0 ? "（沒有掃描器的只看了外表）" : "") + "。";
            return (console, radio.Length > LineLimit ? radio.Substring(0, LineLimit - 1) + "…" : radio);
        }
    }
}
