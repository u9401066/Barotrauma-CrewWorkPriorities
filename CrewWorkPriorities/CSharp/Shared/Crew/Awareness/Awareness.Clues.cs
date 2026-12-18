using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Clues: smoke smelled, an explosion or a hit on the hull heard, where nobody knows the cause yet. A clue only says
    /// roughly where to look; it isn't acted on like a fire or a breach the crew knows of. The bot who notices it first
    /// says so (over the radio if it has one, else to whoever is near); someone has to go and look
    /// (<c>Investigation</c>), and once the cause is seen it's an ordinary event. Players notice for themselves.
    /// </summary>
    internal static partial class Awareness
    {
        public enum ClueKind { Smoke, Blast, Knock }

        internal sealed class Clue
        {
            public ClueKind Kind;
            /// <summary>Where to start looking: for smoke where it was smelled strongest, for a noise the room it came from.</summary>
            public Hull Hull;
            public Submarine Sub;
            public double First, Last;
            public float Strength;
            /// <summary>What made it (for the logs and tests; the crew doesn't know).</summary>
            public string Cause;
            public readonly HashSet<Character> Knowers = new HashSet<Character>();
            /// <summary>Who went to look (set by the investigation).</summary>
            public Character Investigator;
            public bool Resolved;
            public string Outcome;
            public double ResolvedAt;
            /// <summary>2.22.5 (K4, survey): the clue's number for its machine run and its board job (unique this session).</summary>
            public int Id;
            /// <summary>2.22.5 (K4): resolved because the smoke went away by itself (not seen: the clue machine ends it quietly).</summary>
            public bool Faded;
            /// <summary>2.22.5 (K4): resolved because nobody looked within &lt;IncidentFixes cluehorizon&gt; (the clue machine's Expired).</summary>
            public bool Expired;
        }

        private static readonly string[] ClueNames = { "煙味", "爆炸聲", "撞擊聲" };
        /// <summary>2.22.5 (K4): the line ids of the clue words for the survey.go line's [clue], by kind.</summary>
        private static readonly string[] ClueWordIds = { "survey.clue.smoke", "survey.clue.blast", "survey.clue.knock" };
        /// <summary>
        /// 2.22.5 (K4, survey on): a clue still listed this long after the clue machine's horizon (twice cluehorizon plus a
        /// minute from its first notice) is expired here: only when the investigation's tick isn't stepping the machine.
        /// </summary>
        private const double HorizonBackstop = 60.0;
        /// <summary>A fire the crew knew of went out less than this long ago: the smoke left over is no mystery.</summary>
        private const double SmokeExplained = 120.0;
        /// <summary>After looking and finding nothing, smoke isn't a new clue again for this long.</summary>
        private const double SmokeQuiet = 60.0;
        /// <summary>Nobody has smelled it for this long: gone.</summary>
        private const double SmokeGone = 30.0;
        /// <summary>A noise nobody went to look at is forgotten after this.</summary>
        private const double NoiseForgotten = 120.0;
        /// <summary>The same kind of noise from the same room within this long is the same clue.</summary>
        private const double NoiseMerge = 30.0;
        private const double KeepResolved = 60.0;
        /// <summary>An event that started this long before a noise (or after it) may be what made it.</summary>
        private const double NoiseCause = 5.0;

        private static readonly List<Clue> clues = new List<Clue>();
        private static double fireKnownAt = double.NegativeInfinity;
        private static double smokeQuietUntil;
        /// <summary>2.22.5 (K4): the last clue number given (never reset, so a number is never reused within a session).</summary>
        private static int lastClueId;

        internal static IReadOnlyList<Clue> Clues => clues;

        internal static string ClueName(ClueKind kind) => ClueNames[(int)kind];

        /// <summary>2.22.5 (K4): the clue's word in the speech language for the survey.go line (Texts/Lines Recovery.*; zh-TW fallback).</summary>
        internal static string ClueWord(ClueKind kind) => Lines.Get(ClueWordIds[(int)kind], ClueNames[(int)kind]);

        /// <summary>2.22.5 (K4): the line ids of the clue words (the live check looks for them in every shipped language).</summary>
        internal static IReadOnlyList<string> ClueWordLines => ClueWordIds;

        internal static string RoomName(Hull hull) => hull?.DisplayName?.Value is string s && s.Length > 0 ? s : hull?.RoomName ?? "艙外";

        private static void UpdateClues(double now)
        {
            foreach (var e in events.Values)
            {
                if (e.Kind == Kind.Fire && e.Knowers.Count > 0) { fireKnownAt = now; }
            }
            Smell(now);
            Listen(now);
            Settle(now);
        }

        private static void Smell(double now)
        {
            if (!Senses.Settings.Enabled || !Senses.Settings.Smell) { return; }
            // Smoke from a fire the crew knows (or knew a moment ago) needs no explaining.
            if (now - fireKnownAt < SmokeExplained || now < smokeQuietUntil) { return; }
            foreach (var c in crew)
            {
                if (!c.IsBot || c.CurrentHull == null || !Senses.CanSmell(c)) { continue; }
                float s = Senses.Smoke(c.CurrentHull);
                if (s < Senses.Settings.SmellAt) { continue; }
                var clue = clues.FirstOrDefault(k => !k.Resolved && k.Kind == ClueKind.Smoke && SameSub(k.Sub, c.Submarine));
                if (clue == null)
                {
                    clue = new Clue { Kind = ClueKind.Smoke, Hull = c.CurrentHull, Sub = c.Submarine, First = now, Cause = "煙", Id = ++lastClueId };
                    clues.Add(clue);
                }
                clue.Last = now;
                if (s > clue.Strength)
                {
                    clue.Strength = s;
                    clue.Hull = c.CurrentHull;
                }
                Notice(c, clue, now);
            }
        }

        private static void Listen(double now)
        {
            foreach (var noise in Senses.TakeNoises())
            {
                Clue clue = null;
                foreach (var c in crew)
                {
                    if (!c.IsBot || !Senses.Hears(c, noise.Position, noise.Hull, noise.Sub, noise.Range)) { continue; }
                    // Saw it happen: what it did is seen as well.
                    if (c.CurrentHull == noise.Hull || (c.AIController as HumanAIController)?.VisibleHulls?.Contains(noise.Hull) == true) { continue; }
                    var kind = noise.Kind == Senses.NoiseKind.Blast ? ClueKind.Blast : ClueKind.Knock;
                    clue ??= clues.FirstOrDefault(k => !k.Resolved && k.Kind == kind && k.Hull == noise.Hull && now - k.Last < NoiseMerge);
                    if (clue == null)
                    {
                        clue = new Clue { Kind = kind, Hull = noise.Hull, Sub = noise.Sub, First = now, Cause = noise.What, Id = ++lastClueId };
                        clues.Add(clue);
                    }
                    clue.Last = now;
                    clue.Strength++;
                    Notice(c, clue, now);
                }
            }
        }

        /// <summary>The first to notice says so; the radio (or shouting distance) tells the others.</summary>
        private static void Notice(Character c, Clue clue, double now)
        {
            if (!clue.Knowers.Add(c) || clue.Knowers.Count > 1) { return; }
            string where = RoomName(clue.Hull);
            string text = clue.Kind switch
            {
                ClueKind.Smoke => Senses.Upwind(c.CurrentHull) is Hull from ? $"我聞到煙味，好像是從{RoomName(from)}那邊來的。" : $"{where}有煙味。",
                ClueKind.Blast => $"{where}那邊有爆炸聲！",
                _ => $"{where}附近有東西撞到船殼！",
            };
            Speech.Say(c, Talk.Report, Topic.Clue, text, $"cwpclue{clue.Kind}", 20f, crew: true);
            int told = 0;
            radioOut.TryGetValue(c, out var radio);
            float shout = Settings.ShoutRange * Settings.ShoutRange;
            foreach (var other in crew)
            {
                if (other == c) { continue; }
                bool near = SameSub(other.Submarine, c.Submarine) && Vector2.DistanceSquared(other.WorldPosition, c.WorldPosition) <= shout;
                if ((near || (radio != null && Receives(other, radio))) && clue.Knowers.Add(other)) { told++; }
            }
            Log.Line($"[CWP 線索] {c.Name}：{ClueName(clue.Kind)}（{where}{(clue.Kind == ClueKind.Smoke ? $"，濃度 {clue.Strength:0.00}" : "")}；其實是 {clue.Cause}）→ " +
                $"{(radio != null ? "無線電" : "喊話")}告訴 {told} 人", Color.LightBlue);
        }

        private static void Settle(double now)
        {
            foreach (var clue in clues)
            {
                if (clue.Resolved) { continue; }
                clue.Knowers.RemoveWhere(k => k.Removed || k.IsDead);
                // 2.22.5 (K4, <IncidentFixes survey>): the clue machine expires a clue (Investigation.Board); this only
                // catches one left listed when nothing steps the machine.
                bool survey = Fixes.IncidentSurvey.On;
                if (survey && now - clue.First > 2.0 * Fixes.ClueHorizon.Value + HorizonBackstop)
                {
                    Expire(clue, "查看沒在運作");
                    continue;
                }
                if (clue.Kind == ClueKind.Smoke)
                {
                    var fire = events.Values.FirstOrDefault(e => e.Kind == Kind.Fire && e.Knowers.Count > 0 && SameSub(e.Sub, clue.Sub));
                    if (fire != null) { Resolve(clue, $"找到火源：{RoomName(fire.Hull)}"); }
                    else if (now - clue.Last > SmokeGone && clue.Investigator == null)
                    {
                        clue.Faded = true;
                        Resolve(clue, "煙味散了");
                    }
                    continue;
                }
                var found = events.Values.FirstOrDefault(e => e.Hull == clue.Hull && e.Knowers.Count > 0 && Explains(e, clue));
                if (found != null) { Resolve(clue, $"有人看到了：{KindNames[(int)found.Kind]}"); }
                // 2.22.5 (K4): with survey on the clue machine's Expired (cluehorizon) replaces the fixed 120 s drop.
                else if (!survey && clue.Investigator == null && now - clue.First > NoiseForgotten) { Resolve(clue, "沒人去看"); }
            }
            clues.RemoveAll(k => k.Resolved && now - k.ResolvedAt > KeepResolved);
        }

        internal static void Resolve(Clue clue, string outcome)
        {
            if (clue == null || clue.Resolved) { return; }
            clue.Resolved = true;
            clue.Outcome = outcome;
            clue.ResolvedAt = Timing.TotalTime;
            if (clue.Kind == ClueKind.Smoke && !outcome.StartsWith("找到")) { smokeQuietUntil = clue.ResolvedAt + SmokeQuiet; }
            Log.Line($"[CWP 線索] {ClueName(clue.Kind)}（{RoomName(clue.Hull)}，其實是 {clue.Cause}）：{outcome}" +
                $"（{clue.ResolvedAt - clue.First:0} 秒{(clue.Investigator != null ? $"，{clue.Investigator.Name} 去看" : "")}）", Color.LightGreen);
        }

        /// <summary>
        /// 2.22.5 (K4, survey): nobody looked within &lt;IncidentFixes cluehorizon&gt; (the clue machine's Expired): resolved as
        /// 過期 with <paramref name="why"/> (the last reason no bot could go, or 都在忙).
        /// </summary>
        internal static void Expire(Clue clue, string why)
        {
            if (clue == null || clue.Resolved) { return; }
            clue.Expired = true;
            Resolve(clue, $"過期（{why}）");
        }

        /// <summary>
        /// Could have caused it: smoke only a fire; a noise whatever started about then (a device worn for an hour
        /// didn't go bang).
        /// </summary>
        private static bool Explains(Event e, Clue clue) =>
            clue.Kind == ClueKind.Smoke ? e.Kind == Kind.Fire : e.Since >= clue.First - NoiseCause;

        /// <summary>
        /// What <paramref name="c"/> knows of in <paramref name="hull"/> or can see from there that explains
        /// <paramref name="clue"/> (null: nothing).
        /// </summary>
        internal static string FoundNear(Character c, Hull hull, Clue clue)
        {
            var visible = (c.AIController as HumanAIController)?.VisibleHulls;
            var kinds = events.Values.Where(e => e.Hull != null && e.Knowers.Contains(c) && Explains(e, clue) && (e.Hull == hull || visible?.Contains(e.Hull) == true))
                .Select(e => $"{KindNames[(int)e.Kind]}（{RoomName(e.Hull)}）").Distinct().ToList();
            return kinds.Count > 0 ? string.Join("、", kinds) : null;
        }

        private static string ClueSummary()
        {
            var open = clues.Where(k => !k.Resolved).ToList();
            var done = clues.Count - open.Count;
            if (open.Count == 0) { return done > 0 ? $"線索：最近查清 {done} 個" : "線索：無"; }
            return "線索：" + string.Join("、", open.Select(k => $"{ClueName(k.Kind)}（{RoomName(k.Hull)}，{k.Knowers.Count} 人知道" +
                $"{(k.Investigator != null ? $"，{k.Investigator.Name} 去看" : "")}）"));
        }
    }
}
