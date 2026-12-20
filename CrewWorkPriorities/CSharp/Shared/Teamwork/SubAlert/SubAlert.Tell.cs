using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1, what the sub alert means for the crew (&lt;KnowingFixes&gt;). alerttell (option A, the user's choice): once the
    /// alert goes out on the speaker's radio (its chat line shown or muted), the speaker and every crewmate who receives it
    /// learn each fact in it (the boarders, the named downed, the breaches, the burning rooms), so a bot aboard that didn't
    /// know of a fire goes to it; what the player hears is unchanged. The alert's fires, breaches and boarders are the ones
    /// some crewmate already knows (Awareness filters them), so it spreads what one of the crew saw (to bots the general
    /// broadcast missed: no radio, nobody in range); only the downed crewmates are named from the truth. An unseen fire is
    /// in neither the alert nor the crew's knowledge. parasite (6d'): the infected are named only from the parasite's ShowIconToOthersThreshold (vanilla's icon,
    /// 75 for the husk; 2.21.0 named them from 5 %, deep inside the dormant stage nobody can see).
    /// </summary>
    internal static partial class SubAlert
    {
        /// <summary>The same telling line at most this often (seconds).</summary>
        private const double ToldNoteEvery = 30.0;

        /// <summary>When each telling line (speaker, facts) was last written.</summary>
        private static readonly Dictionary<string, double> toldNoted = new Dictionary<string, double>();

        /// <summary>One fact said in the alert: what kind of event it is and what it is about.</summary>
        private readonly struct Fact
        {
            /// <summary>The kind of the crew's event.</summary>
            public readonly Awareness.Kind Kind;
            /// <summary>The breach, burning room, boarder or downed crewmate.</summary>
            public readonly Entity Target;

            /// <summary>A fact about <paramref name="target"/>.</summary>
            public Fact(Awareness.Kind kind, Entity target)
            {
                Kind = kind;
                Target = target;
            }
        }

        /// <summary>Forgets the telling lines (round start).</summary>
        private static void ResetTold() => toldNoted.Clear();

        /// <summary>Adds the facts of one part of the alert (each target once).</summary>
        private static void AddFacts(List<Fact> facts, Awareness.Kind kind, IEnumerable<Entity> targets)
        {
            foreach (var target in targets)
            {
                if (target != null && !facts.Any(f => f.Kind == kind && f.Target == target)) { facts.Add(new Fact(kind, target)); }
            }
        }

        /// <summary>
        /// The alert went out from <paramref name="speaker"/> (alerttell, retired into the base in 2.22.9): the crew learns its facts through Awareness, and
        /// "[CWP 感知] 船況通報：Lindy 告知 3 人：火災（引擎室）、傷患 Brady" is written (the same line at most every 30 s;
        /// <paramref name="muted"/>: its chat line wasn't shown, "通報靜音，仍經無線電告知").
        /// </summary>
        private static void Told(Character speaker, List<Fact> facts, double now, bool muted)
        {
            if (speaker == null || facts == null || facts.Count == 0) { return; }
            int heard = Awareness.TellAlert(speaker, facts.Select(f => (f.Kind, f.Target)).ToList(), out string told);
            if (heard > 0) { Audit.Count(Audit.Mechanism.SubAlert, "通報告知", heard); }
            if (heard == 0 && told.Length == 0) { return; }
            string key = $"{speaker.ID}|{told}";
            if (toldNoted.TryGetValue(key, out double at) && now - at < ToldNoteEvery) { return; }
            if (toldNoted.Count > 64) { toldNoted.Clear(); }
            toldNoted[key] = now;
            Log.Line($"[CWP 感知] 船況通報{(muted ? "（通報靜音，仍經無線電告知）" : "")}：{speaker.Name} 告知 {heard} 人：{(told.Length > 0 ? told : "都已經知道")}", Color.LightBlue);
        }

        /// <summary>From how strong an infection the alert names someone: the parasite's ShowIconToOthersThreshold (parasite, retired into the base in 2.22.9), else 5 % (2.21.0; no prefab).</summary>
        private static float Shown(AfflictionPrefab prefab) => prefab != null ? prefab.ShowIconToOthersThreshold : InfectedShown;
    }
}
