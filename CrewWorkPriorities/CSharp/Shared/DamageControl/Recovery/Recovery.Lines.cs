// 2.22.5 K2 (SPEC-2.22.5 §3.2 "Completion", §3.4, §9): what recovery says and asks. The done line "[what]收尾完成，回到備戰。"
// is said by one bot for every checklist completing within 10 s of the first ("機艙破洞、廚房火災收尾完成，回到備戰。"):
// chatter, so the crisis rule (D7) drops it in a crisis and it is free in calm. The survey asks the upkeep round for an early
// round with the hit rooms first (Upkeep.InsertFirst, K4), again every 15 s while the rooms are pending (2.22.5 review:
// also after an accepted ask, which a round busy with damage control, a flooded room or one seen a moment ago may not take).
// Line ids: recovery.done (C0's Texts), recovery.what.breach / .fire / .vessel / .join (K2, NOTES-K2: the integrator writes
// them in three languages; until then Lines.Get falls back to the Traditional Chinese written here).
using Barotrauma;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The merged done line and the survey's asks.</summary>
    internal static partial class Recovery
    {
        /// <summary>Checklists completing within this long of the first are said in one line (s).</summary>
        private const double MergeWindow = 10.0;
        /// <summary>An early upkeep round is asked again this often while none could start (s).</summary>
        private const double AskEvery = 15.0;

        /// <summary>The completions waiting for the merged line: the incident's speech key and when it completed.</summary>
        private static readonly List<(string Key, double At)> doneQueue = new List<(string, double)>();
        /// <summary>The surveyed rooms not yet given to the upkeep round (hull ids).</summary>
        private static readonly HashSet<int> surveyAsk = new HashSet<int>();
        /// <summary>Scratch: the rooms to ask for.</summary>
        private static readonly List<Hull> askHulls = new List<Hull>();
        /// <summary>Scratch: asks no longer needed.</summary>
        private static readonly List<int> dropAsk = new List<int>();
        /// <summary>The rooms whose early round the journal already named (one line per room, however often it is asked).</summary>
        private static readonly HashSet<int> askNamed = new HashSet<int>();
        /// <summary>When the survey is asked next.</summary>
        private static double nextAsk;

        /// <summary>A completion waits for the merged line (the same incident once).</summary>
        private static void QueueDone(string key, double now)
        {
            if (string.IsNullOrEmpty(key)) { return; }
            foreach (var d in doneQueue)
            {
                if (d.Key == key) { return; }
            }
            doneQueue.Add((key, now));
        }

        /// <summary>
        /// The merged line once the first completion is <see cref="MergeWindow"/> s old: "[what]收尾完成，回到備戰。" by a bot
        /// (Speech.Anyone: a free one with a radio, the captain first), Rest chatter (calm only, D7).
        /// </summary>
        private static void FlushDone(double now)
        {
            if (doneQueue.Count == 0 || now < doneQueue[0].At + MergeWindow) { return; }
            var sb = new StringBuilder();
            string join = Lines.Get("recovery.what.join", "、");
            foreach (var d in doneQueue)
            {
                string what = What(d.Key);
                if (what.Length == 0) { continue; }
                if (sb.Length > 0) { sb.Append(join); }
                sb.Append(what);
            }
            string first = doneQueue[0].Key;
            doneQueue.Clear();
            if (sb.Length == 0) { return; }
            string line = Lines.Get("recovery.done", "[what]收尾完成，回到備戰。", ("what", sb.ToString()));
            var bot = Speech.Anyone();
            if (bot == null) { return; }
            Speech.Say(bot, Talk.Chatter, Topic.Damage, line, "cwprecoverydone", "recovery:" + first,
                new Stake(Layer.Rest, 0f, 0f, 0f, points: Weights.Default.RecoveryPoints), (float)MergeWindow);
        }

        /// <summary>One incident in words from its speech key ("breach:12" → "機艙破洞"; "" when its room or sub is gone).</summary>
        private static string What(string key)
        {
            int colon = key.IndexOf(':');
            if (colon < 0 || !int.TryParse(key.Substring(colon + 1), out int id) || id <= 0 || id > ushort.MaxValue) { return ""; }
            string kind = key.Substring(0, colon);
            if (kind == "vessel")
            {
                var sub = Entity.FindEntityByID((ushort)id) as Submarine;
                return Lines.Get("recovery.what.vessel", "和[sub]的戰鬥", ("sub", sub?.Info?.Name ?? ""));
            }
            var hull = HullOf(id);
            if (hull == null) { return ""; }
            return kind == "fire"
                ? Lines.Get("recovery.what.fire", "[room]火災", ("room", Storage.HullName(hull)))
                : Lines.Get("recovery.what.breach", "[room]破洞", ("room", Storage.HullName(hull)));
        }

        /// <summary>
        /// Every <see cref="AskEvery"/> s while surveyed rooms wait: an early upkeep round with them first (K4's InsertFirst:
        /// only when calm and someone is free); rooms no longer pending are dropped from the ask. 2.22.5 review (survey-1):
        /// an accepted ask is repeated while the room is pending (Upkeep keeps an ask 60 s after the last one and skips a room
        /// it can't walk into now or saw a moment ago; InsertFirst is idempotent), so one ask that no round took is not the end.
        /// </summary>
        private static void AskSurvey(double now)
        {
            if (surveyAsk.Count == 0 || !Cadence.Due(ref nextAsk, now, AskEvery)) { return; }
            askHulls.Clear();
            dropAsk.Clear();
            foreach (int id in surveyAsk)
            {
                if (RecoveryBook.Pending(RecoveryItemKind.Survey, id) && HullOf(id) is Hull h) { askHulls.Add(h); }
                else { dropAsk.Add(id); }
            }
            foreach (int id in dropAsk)
            {
                surveyAsk.Remove(id);
                askNamed.Remove(id);
            }
            if (askHulls.Count == 0 || !Upkeep.InsertFirst(askHulls, "收尾巡查")) { return; }
            var names = new StringBuilder();
            foreach (var h in askHulls)
            {
                if (askNamed.Add(h.ID)) { names.Append(names.Length > 0 ? "、" : "").Append(Storage.HullName(h)); }
            }
            if (names.Length > 0) { Log.Detail(LogArea.Damage, $"[CWP 收尾] 先巡被打到的房間：{names}"); }
        }
    }
}
