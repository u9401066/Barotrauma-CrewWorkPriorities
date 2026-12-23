using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One visit after the other: what <see cref="AIObjectiveRounds"/> asks (whom to go to, whether it is close enough to
    /// look) and tells (looking, can't get there), what a finished look does (the exam, the diagnosis, a word to a
    /// player), and how a round ends. Everything a round has to remember is here, not in the objective: vanilla drops a
    /// bot's objectives whenever its orders change.
    /// </summary>
    internal static partial class Rounds
    {
        /// <summary>Close enough to start looking, and to go on looking once begun (both within the 3 m a scanner's exam reaches).</summary>
        private const float LookRange = 160f, KeepRange = 260f;

        /// <summary>This bot has a round under way (running or held up): its objective lives.</summary>
        internal static bool Holds(Character medic) => round != null && round.Medic == medic;

        /// <summary>Whom this caregiver goes to now (null: nobody, the round is held up or over).</summary>
        internal static Character TargetOf(Character medic) => Holds(medic) && busy == null && Config.Enabled && Settings.Enabled && !TestOff ? round.Target : null;

        /// <summary>
        /// The caregiver is with them: close, in the same sub, in sight and off the ladder (it would stand on it for the
        /// whole look); a little farther once the look has begun: people shift about.
        /// </summary>
        internal static bool InReach(Character medic, Character target) =>
            target != null && target.Submarine == medic.Submarine && !medic.IsClimbing &&
            Vector2.DistanceSquared(target.WorldPosition, medic.WorldPosition) <= (Looking(medic, target) ? KeepRange * KeepRange : LookRange * LookRange) &&
            medic.CanSeeTarget(target);

        private static bool Looking(Character medic, Character target) => Holds(medic) && round.Target == target && round.Looked > 0f;

        /// <summary>From the objective, every frame it is with its target: the look goes on, and ends after <see cref="Settings.Examine"/> seconds.</summary>
        internal static void Look(Character medic, Character target, float deltaTime)
        {
            if (!Holds(medic) || round.Target != target) { return; }
            round.Looked += deltaTime;
            if (round.Looked < Settings.Examine) { return; }
            try { Finish(round, GameClock.Now); }
            catch (Exception e)
            {
                ModLog.Error("Rounds.Finish", e);
                // Never the same look again every frame: this one counts as seen, with nothing to say.
                visited[target] = (GameClock.Now, false);
                if (round != null)
                {
                    round.Due.Remove(target);
                    round.Target = null;
                }
            }
        }

        /// <summary>From the objective: vanilla's walk gave up on the way to them (no path, a room it won't enter).</summary>
        internal static void Unreachable(Character medic, Character target)
        {
            if (Holds(medic) && round.Target == target) { Miss(target, "走不到（沒有路，或那裡不安全）", GameClock.Now); }
        }

        /// <summary>
        /// The look is done: an exam when there is a working scanner (what only it shows is then known to the beds, the
        /// operations and the report), the diagnosis line for what is found, one spoken line to a player, and on to the next.
        /// </summary>
        private static void Finish(Round r, double now)
        {
            var medic = r.Medic;
            var p = r.Target;
            bool scanned = Surgery.ExamineBy(medic, p);
            visited[p] = (now, scanned);
            string finding = MedBrief.Examine(medic, p, out bool news);
            finding = WearingOff(p, finding, ref news);
            // A passenger or dweller: looked over as at a first treatment (their chart, the report on the radio).
            if (Patients.Outsider(p)) { Passengers.ExamineOnRound(p, medic); }
            r.Seen.Add((p.Name, finding, scanned, news));
            misses.Remove(p);
            visits++;
            if (finding != null) { found++; }
            Dressings(medic, p); // 2.26.0 (Rounds.Dressings.cs): old bandages, casts of healed limbs
            if (Patients.IsPlayerPatient(p) && !p.IsIncapacitated)
            {
                // Only promised when it is: a finding already said isn't radioed again.
                string text = finding != null ? (news ? $"{p.DisplayName}，巡房看過了，你身上有狀況，我用無線電報給大家。" : $"{p.DisplayName}，巡房看過了，你的狀況和上次一樣。")
                    : scanned ? $"{p.DisplayName}，巡房看過了，掃描起來沒什麼問題。"
                    : $"{p.DisplayName}，巡房看過了，外表看不出問題（我沒有能用的掃描器）。";
                Speech.Say(medic, finding != null && news ? Talk.Report : Talk.Chatter, Topic.Medic, text, $"cwproundsplayer{p.ID}", PlayerLineEvery, type: ChatMessageType.Default);
            }
            r.Due.Remove(p);
            NextTarget(r, now);
        }

        /// <summary>
        /// 2.22.10.1 leftover (2.22.10.2 K4): a temporary hold that may be renewed now or has worn off (Triage.WearingOff, only
        /// with &lt;CareFixes wearoff&gt;) is news whatever the diagnosis line said before: its deadline is added to the finding
        /// and the round's radio names the patient. Off: unchanged.
        /// </summary>
        private static string WearingOff(Character p, string finding, ref bool news)
        {
            if (!Triage.WearingOff(p) || Triage.LapseOf(p) is not Triage.Lapse l) { return finding; }
            news = true;
            string hold = l.Lapsed ? $"{l.Sign}的暫時處置已經失效（{l.Strength:0}），要馬上換" : $"{l.Sign}的暫時處置約 {l.Wears / 60.0:0.#} 分鐘後失效，要換";
            return finding == null ? hold : $"{finding}；{hold}";
        }

        /// <summary>This one isn't seen this round, and not tried again for a while, longer with every miss in a row (<see cref="RetryDelay"/>): on to the next.</summary>
        private static void Miss(Character target, string why, double now)
        {
            var r = round;
            int n = misses[target] = misses.GetValueOrDefault(target) + 1;
            double wait = RetryDelay(n, Settings.Every);
            r.Missed.Add((target.Name, $"{why}；{wait / 60.0:0} 分鐘後再試"));
            r.Due.Remove(target);
            retry[target] = now + wait;
            NextTarget(r, now);
        }

        /// <summary>Below this vitality somebody is looked at before the healthy ones.</summary>
        private const float HurtBelow = 95f;

        /// <summary>
        /// 2.26.0: how much somebody needs the look (0 first): hurt (a wound being watched, vitality below <see cref="HurtBelow"/>,
        /// or hit since the last visit), then who a mission needs alive, then the rest. A round is often cut short: play 12-23 saw
        /// 3 of 13, none of them hurt, while the guests and the player who had been wounded waited.
        /// </summary>
        private static int Need(Character c)
        {
            if (Watch.Any(c) || AIObjectiveRescueAll.GetVitalityFactor(c) < HurtBelow) { return 0; }
            if (InjuryLog.LastHitBy(c, out _, out double hit) && (!visited.TryGetValue(c, out var last) || hit > last.At)) { return 0; }
            return Patients.MissionCritical(c) ? 1 : 2;
        }

        /// <summary>Of those left in the sub (then in our station) the ones who need it most, the nearest of them, become the target (<see cref="Need"/>, <see cref="Next"/>); with nobody left the round is over.</summary>
        private static void NextTarget(Round r, double now)
        {
            var medic = r.Medic;
            // Who has died, left the sub or been put in a stasis bag meanwhile isn't looked for.
            foreach (var gone in r.Due.Where(c => !Counts(c, medic)).ToList())
            {
                r.Due.Remove(gone);
                if (gone != medic && !gone.Removed && !gone.IsDead) { r.Missed.Add((gone.Name, Triage.Held(gone) ? "在停滯袋裡" : "不在船上了")); }
            }
            // The sub's people first (crew and passengers alike); those in our station (while it is home) after them (2.20.6).
            var pool = HomeScope.SubFirst(r.Due, c => HomeScope.PlaceOf(c.Submarine)).GroupBy(Need).OrderBy(g => g.Key).FirstOrDefault()?.ToList() ?? new List<Character>();
            int next = Next(pool.Select(c => ((int)c.ID, c.WorldPosition.X - medic.WorldPosition.X, c.WorldPosition.Y - medic.WorldPosition.Y)).ToList());
            r.Target = next < 0 ? null : pool[next];
            r.Spent = 0.0;
            r.Looked = 0f;
            if (r.Target == null) { Close(null); }
        }

        /// <summary>
        /// The round ends (done, or <paramref name="interrupted"/>: why it stopped early): one console line with who was
        /// seen and what was found, and one radio line only when something new was. Who wasn't seen is still due.
        /// </summary>
        private static void Close(string interrupted)
        {
            var r = round;
            round = null;
            if (r == null) { return; }
            var (console, radio) = Closing(r.Medic?.Name ?? "醫官", r.Seen, r.Missed, interrupted, r.Due.Count);
            lastClosing = console;
            Log.Line($"[CWP 巡房] {console}", radio != null ? Color.Orange : interrupted != null ? Color.LightBlue : Color.LightGreen);
            if (radio != null) { Speech.Say(r.Medic, Talk.Report, Topic.Medic, radio, "cwproundsdone", 30f, crew: true); }
        }

        /// <summary>The test harness: whether a round is under way, by whom, to whom now, how many are left, the counts so far, and how the last one ended.</summary>
        internal static (Character Medic, Character Target, int Left, int Rounds, int Visits, int Found, string Busy, string LastClosing) TestState =>
            (round?.Medic, round?.Target, round?.Due.Count ?? 0, rounds, visits, found, busy, lastClosing);

        /// <summary>The test harness: the next round may start at once (the interval counts as over, nobody counts as visited).</summary>
        internal static void TestRestart()
        {
            TestOff = false;
            round = null;
            visited.Clear();
            retry.Clear();
            misses.Clear();
            lastStart = double.NegativeInfinity;
            nextStep = 0.0;
        }
    }
}
