// 2.22.6 K2 (SPEC-2.22.6 §3.9 P2, D-6.14): a memo of CWP's own work on CharacterHealth.GetSuitableTreatments. Vanilla's body
// always runs (v1.15.40.0 CharacterHealth.cs:1295-1360: it clears the dictionary and fills it from the afflictions; Ref R70);
// only what FirstAidRules' postfix does to its answer is remembered. A rescuer asks the same patient the same question many
// times a second (AIObjectiveRescue.GiveTreatment asks per affliction, :289 and :337; Ref R68), and the postfix walks the
// stock, the reserve and the knowledge rules each time.
// The key is stricter than the spec's: besides (user, health, limb, the flags, predictFuture, the afflictions' fingerprint,
// the settings and item-catalog versions, the floored second) it holds vanilla's own answer exactly (every entry, in order,
// value bit for bit) and the patient's vitality and oxygen, so a hit only replays what the postfix did to the very same
// input. What else the postfix reads (the crew's stock, the reserve, who is urgent, the user's own pockets) may change inside
// the second: that is the approximation (APPROX A51, new in K2: at most one second old), and the sampled compare counts it.
// F28 (the "asked" coupling): the postfix ends with MedicalKnowledge.Asked(user, health, limb), and vanilla's rescuer scores
// items for the patient last asked about; a hit calls it again exactly when the body did (same place: after the entries are
// in the dictionary, on the main thread, nothing reordered). One call in 64 that would hit computes fresh instead and compares
// (entries, order, values, the Asked call); a difference is said once (醫藥 (f)) and the memo stays off for the round.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The memo of CWP's GetSuitableTreatments postfix (2.22.6, SPEC-2.22.6 §3.9): one second, 256 answers, sampled against fresh work.</summary>
    internal static partial class MemoSuitable
    {
        /// <summary>Most answers kept in one second (SPEC-2.22.6 §3.9).</summary>
        private const int Capacity = 256;
        /// <summary>One would-be hit in this many computes fresh and compares.</summary>
        private const int SampleEvery = 64;

        /// <summary>Calls through the memo this round (every postfix call on the authority).</summary>
        internal static int Lookups { get; private set; }
        /// <summary>Calls answered from the memo this round.</summary>
        internal static int Hits { get; private set; }
        /// <summary>Of <see cref="Hits"/>, those whose remembered work asked (and so called <see cref="MedicalKnowledge.Asked"/> again).</summary>
        internal static int AskedHits { get; private set; }
        /// <summary>The <see cref="MedicalKnowledge.Asked"/> calls a hit made (equals <see cref="AskedHits"/>: 醫藥 (f)).</summary>
        internal static int AskedReplays { get; private set; }
        /// <summary>Would-be hits computed fresh and compared this round.</summary>
        internal static int Samples { get; private set; }
        /// <summary>Compares that differed this round (醫藥 (f): 0).</summary>
        internal static int Mismatches { get; private set; }
        /// <summary>The first difference this round, as said (null: none).</summary>
        internal static string FirstMismatch { get; private set; }
        /// <summary>The memo is off for the rest of the round (a compare differed).</summary>
        internal static bool Off { get; private set; }

        /// <summary>The hit share this round in percent (-1: nothing asked yet), for the round line and RESULT care_memo_hit.</summary>
        internal static int HitPercent => Lookups == 0 ? -1 : (int)Math.Round(100.0 * Hits / Lookups);

        /// <summary>For cwp_status (RescueGate.Summary): "選藥快取命中 h%（抽查 n、不符 m）", with "已停用" after a difference.</summary>
        internal static string Summary() =>
            Lookups == 0 ? "選藥快取：還沒用到" : $"選藥快取命中 {HitPercent}%（{Hits}/{Lookups}，抽查 {Samples}、不符 {Mismatches}{(Skipped > 0 ? $"、略過 {Skipped}" : "")}{(Off ? "，本回合已停用" : "")}）";

        /// <summary>The kept answers (reused objects: no allocation after the first second that fills them).</summary>
        private static readonly Answer[] answers = new Answer[Capacity];
        /// <summary>How many of <see cref="answers"/> are in use this second.</summary>
        private static int used;
        /// <summary>The kept answers by their key's hash.</summary>
        private static readonly Dictionary<long, int> byHash = new Dictionary<long, int>(Capacity);
        /// <summary>The second the kept answers belong to.</summary>
        private static long second = long.MinValue;
        /// <summary>Bumped by every clear: an answer computed across a clear is not kept.</summary>
        private static int generation;
        /// <summary>Counts would-be hits, for the 1-in-64 sample.</summary>
        private static int sampleTick;
        /// <summary>Nesting of calls (the postfix asks again through CWP's own look-ups): each depth has its own scratch.</summary>
        private static int depth;
        /// <summary>Scratch per nesting depth: vanilla's input, and the expected answer of a sample.</summary>
        private static readonly List<Scratch> scratch = new List<Scratch>();

        /// <summary>
        /// The postfix's work through the memo: a hit replays the kept answer into <paramref name="suitability"/> (cleared, then
        /// added in the kept order) and calls <see cref="MedicalKnowledge.Asked"/> when the body did; a miss runs
        /// <see cref="FirstAidRules.TreatmentRules"/> and keeps its answer. On the authority only (the caller checks).
        /// No allocation after warm-up.
        /// </summary>
        internal static void Run(CharacterHealth health, Dictionary<Identifier, float> suitability, Character user, Limb limb,
            bool ignoreHidden, bool checkThreshold, bool checkSuggestion, float predictFuture)
        {
            Lookups++;
            // 2.22.8 memokey (8M-11): an opened-up or just-dosed patient is computed fresh (MemoSuitable.Stamp.cs).
            // An examination deliberately sees the reserve. Never replay it as permission to treat, or cache a one-dose grant.
            if (Off || suitability == null || health == null || Passengers.FreshChoice(health.Character) || Unsettled(health))
            {
                FirstAidRules.TreatmentRules(health, suitability, user, limb, ignoreHidden, predictFuture);
                return;
            }
            long now = (long)Math.Floor(GameClock.Now);
            if (now != second) { Clear(); second = now; }
            var s = Enter();
            try
            {
                var key = KeyOf(health, user, limb, ignoreHidden, checkThreshold, checkSuggestion, predictFuture);
                s.Input.Fill(suitability);
                long hash = Hash(in key, s.Input);
                int found = Find(hash, in key, s.Input);
                if (found >= 0 && ++sampleTick % SampleEvery != 0)
                {
                    Replay(answers[found], suitability, user, health, limb);
                    return;
                }
                if (found >= 0) { s.Expected.CopyFrom(answers[found].Output); s.ExpectedAsked = answers[found].Asked; }
                int gen = generation;
                bool asked = FirstAidRules.TreatmentRules(health, suitability, user, limb, ignoreHidden, predictFuture);
                if (found >= 0)
                {
                    Samples++;
                    if (!s.Expected.SameAs(suitability) || s.ExpectedAsked != asked) { Mismatch(health, user, s.Expected, suitability, s.ExpectedAsked, asked); }
                    return;
                }
                if (gen == generation && !Off) { Keep(hash, in key, s.Input, suitability, asked); }
            }
            finally { depth--; }
        }

        /// <summary>A kept answer goes back into the dictionary, and the Asked call the body made is made again.</summary>
        private static void Replay(Answer answer, Dictionary<Identifier, float> suitability, Character user, CharacterHealth health, Limb limb)
        {
            Hits++;
            answer.Output.WriteTo(suitability);
            if (!answer.Asked) { return; }
            AskedHits++;
            MedicalKnowledge.Asked(user, health, limb);
            AskedReplays++;
        }

        /// <summary>This call's scratch (one per nesting depth, reused); <see cref="depth"/> is decremented by the caller.</summary>
        private static Scratch Enter()
        {
            if (scratch.Count <= depth) { scratch.Add(new Scratch()); }
            return scratch[depth++];
        }

        /// <summary>The kept answer with this key and input, or -1.</summary>
        private static int Find(long hash, in Key key, Entries input)
        {
            if (!byHash.TryGetValue(hash, out int index)) { return -1; }
            var a = answers[index];
            return a.Key.Equals(in key) && a.Input.SameAs(input) ? index : -1;
        }

        /// <summary>Keeps an answer (a hash already kept is replaced; a full memo keeps nothing more this second).</summary>
        private static void Keep(long hash, in Key key, Entries input, Dictionary<Identifier, float> output, bool asked)
        {
            if (!byHash.TryGetValue(hash, out int index))
            {
                if (used >= Capacity) { return; }
                index = used++;
                byHash[hash] = index;
            }
            var a = answers[index] ??= new Answer();
            a.Key = key;
            a.Input.CopyFrom(input);
            a.Output.Fill(output);
            a.Asked = asked;
        }

        /// <summary>
        /// A treatment can start a delayed effect before strength changes, including one given by a player.
        /// Invalidate only this patient's keys. Keep their hash slots reusable until the second rolls over.
        /// </summary>
        internal static void Treated(CharacterHealth health)
        {
            if (!Fixes.CareMemoKey.On || health == null) { return; }
            generation++;
            for (int i = 0; i < used; i++)
            {
                if (answers[i].Key.Health == health) { answers[i].Key = default; }
            }
        }

        /// <summary>Forgets every kept answer (a new second, a round, a difference).</summary>
        private static void Clear()
        {
            byHash.Clear();
            used = 0;
            generation++;
        }

        /// <summary>A sampled compare differed: counted, said once in red (醫藥 (f)), and the memo is off for the round.</summary>
        private static void Mismatch(CharacterHealth health, Character user, Entries expected, Dictionary<Identifier, float> fresh, bool askedThen, bool askedNow)
        {
            Mismatches++;
            Off = true;
            Clear();
            if (FirstMismatch != null) { return; }
            // 2.22.8 memokey (8M-11): the differing items first.
            string differ = Differences(expected, fresh);
            FirstMismatch = (differ != null ? $"不同的是 {differ}；" : "") +
                $"{user?.Name ?? "（無人）"} → {health.Character?.Name ?? "?"}：快取 {expected.Count} 項{(askedThen ? "（有 Asked）" : "")}，" +
                $"重算 {fresh.Count} 項{(askedNow ? "（有 Asked）" : "")}";
            Log.Problem(LogArea.Medical, $"[CWP 醫藥] 選藥快取抽查不一致（本回合停用快取，照常每次重算）：{FirstMismatch}", Color.Orange);
        }

        /// <summary>Round start: nothing kept, the counters at zero, the memo on.</summary>
        internal static void Reset()
        {
            Clear();
            // No character of an earlier round stays referenced from a kept key.
            for (int i = 0; i < answers.Length; i++)
            {
                if (answers[i] != null) { answers[i].Key = default; }
            }
            second = long.MinValue;
            Lookups = Hits = AskedHits = AskedReplays = Samples = Mismatches = Skipped = 0;
            FirstMismatch = null;
            Off = false;
            sampleTick = 0;
            depth = 0;
        }
    }
}
