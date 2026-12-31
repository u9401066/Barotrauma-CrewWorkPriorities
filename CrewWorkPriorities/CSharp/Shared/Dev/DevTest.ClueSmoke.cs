// 2.22.5 K4 (SPEC-2.22.5 §10.3; contract C0). Called by LiveCheck's group "查看" (DevTest.LiveCheck.cs, integrator). Smoke and
// edge checks on this round's real state, read-only, only failures print: the survey and readiness lines in every language;
// the clue machine against Awareness.Clues both ways; every clue on the board (a Ship survey granted or a dead letter);
// suits past their stow deadline wait 30 s at most.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "查看" (2.22.5, K4): clue machine and survey jobs, suit stow, readiness (§4-§6).</summary>
    internal static partial class DevTest
    {
        /// <summary>A clue this young may not have its run or its job yet (the machine steps once a second, the board solves after).</summary>
        private const double ClueSettle = 5.0;

        /// <summary>
        /// The group "查看" (§10.3): the lines; (b) the clue machine agrees with Awareness.Clues (every clue listed has a live
        /// run, no live run is Seen or Expired, no listed clue is marked expired); (a) with the board on, every clue is on the
        /// board, and a Ship survey is granted (Offered or held) or a dead letter; suits past the deadline wait ≤ 30 s.
        /// </summary>
        private static void ClueSmoke()
        {
            SurveyLines();
            if (!Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = GameClock.Now;
            ClueRuns(now);
            SonarClues();
            var wrong = new List<string>();
            DivingGear.DeadlineProblems(wrong, out int late);
            if (late > 0) { Sweep("潛水衣：過了收好期限的，退避最多 30 秒", wrong, late, "件"); }
        }

        /// <summary>
        /// Read the loaded ping modes by their direction selector. The very same affliction burst without its
        /// source should sound like a blast. A wiring or repair fault on the terminal should still be heard too.
        /// </summary>
        private static void SonarClues()
        {
            if (!Mods.Rows.Any(r => r.Found != null && r.Does("sonarpings"))) { return; }
            var seen = new HashSet<ItemPrefab>();
            foreach (var item in ItemScan.World)
            {
                if (item.Removed || !seen.Add(item.Prefab) || item.GetComponent<Sonar>() is not Sonar sonar) { continue; }
                var owner = Mods.Rows.FirstOrDefault(r => r.Found is EnabledMod mod && mod.Package == item.Prefab.ContentPackage);
                if (owner == null || !owner.Does("sonarpings")) { continue; }
                foreach (var effect in sonar.GetAllStatusEffects())
                {
                    var mode = effect.propertyConditionals?.FirstOrDefault(c => c.AttributeName == nameof(Sonar.UseDirectionalPing).ToIdentifier());
                    if (mode == null) { continue; }
                    foreach (var pulse in effect.Explosions)
                    {
                        if (!pulse.IgnoreCover || pulse.Attack?.Afflictions.Count is not (2 or 3) || pulse.force != 0f) { continue; }
                        Check("查看：只略過已啟用轉接的聲納脈衝，失去聲納來源仍算爆炸",
                            Senses.SoundsLikeBlast(pulse, item) == owner.Off && Senses.SoundsLikeBlast(pulse, null), $"{item.Name}（定向 {mode.AttributeValue}）");
                    }
                }
                foreach (var part in item.Components)
                {
                    foreach (var effect in part.GetStatusEffectsOfType(ActionType.OnFailure))
                    {
                        foreach (var fault in effect.Explosions)
                        {
                            if (fault.force > 0f) { Check("查看：聲納終端故障的爆炸聽得見", Senses.SoundsLikeBlast(fault, item), item.Name); }
                        }
                    }
                }
            }
        }

        /// <summary>§9: survey.go, ready.devices and the clue words exist in every language shipped, filled without a bracket left.</summary>
        private static void SurveyLines()
        {
            var missing = new List<string>();
            foreach (string language in Lines.Shipped)
            {
                foreach (string id in SurveyLineIds())
                {
                    string text = Lines.GetIn(language, id, "", ("room", "貨艙"), ("clue", "x"), ("list", "x"), ("pct", "95"));
                    if (!Lines.HasIn(id, language) || text.Contains('[')) { missing.Add($"{language}：{id}"); }
                }
            }
            Check("查看台詞：查看、出港整修和線索名稱在三種語言都有", missing.Count == 0, string.Join("、", missing));
        }

        /// <summary>The ids checked by <see cref="SurveyLines"/>.</summary>
        private static IEnumerable<string> SurveyLineIds()
        {
            yield return "survey.go";
            yield return "ready.devices";
            foreach (string id in Awareness.ClueWordLines) { yield return id; }
        }

        /// <summary>(b) the runs against the clues both ways; (a) the clues on the board.</summary>
        private static void ClueRuns(double now)
        {
            var runs = new List<(int Key, Awareness.Clue Clue, ClueState State, double Since)>();
            Investigation.Runs(runs, out bool onBoard);
            var byId = new Dictionary<int, (Awareness.Clue Clue, ClueState State)>();
            var wrong = new List<string>();
            foreach (var r in runs)
            {
                byId[r.Key] = (r.Clue, r.State);
                if (r.State == ClueState.Seen || r.State == ClueState.Expired) { wrong.Add($"線索 {r.Key}（{Awareness.ClueName(r.Clue.Kind)}）的機器停在 {r.State} 沒結束"); }
            }
            int listed = 0;
            var offBoard = new List<string>();
            foreach (var clue in Awareness.Clues)
            {
                if (clue.Resolved) { continue; }
                listed++;
                string name = $"線索 {clue.Id}（{Awareness.ClueName(clue.Kind)}@{Awareness.RoomName(clue.Hull)}）";
                if (clue.Expired) { wrong.Add($"{name} 標了過期卻還在列"); }
                if (now - clue.First < ClueSettle) { continue; }
                if (!byId.TryGetValue(clue.Id, out var run))
                {
                    wrong.Add($"{name} 沒有狀態機");
                    continue;
                }
                if (onBoard && Investigation.Settings.Enabled && Awareness.Enabled && clue.Hull != null) { ClueOnBoard(clue, run.State, name, offBoard); }
            }
            if (runs.Count > 0 || listed > 0) { Sweep("查看：線索狀態機和線索清單一致", wrong, listed, "條"); }
            if (onBoard && listed > 0) { Sweep("查看：線索都在工作板上（船務層的已派人或是死信）", offBoard, listed, "條"); }
        }

        /// <summary>(a) One clue: on the board unless someone is on it; a Ship-layer one granted, held or a dead letter (dead letters on).</summary>
        private static void ClueOnBoard(Awareness.Clue clue, ClueState state, string name, List<string> wrong)
        {
            if (state == ClueState.Offered || clue.Investigator != null) { return; }
            var key = Investigation.KeyOf(clue);
            var job = BoardJobs.Of(key);
            if (job == null)
            {
                wrong.Add($"{name} 沒上工作板");
                return;
            }
            if (job.Offer.Class != WorkClass.Ship) { return; }
            if (Leases.Holder(key)?.Bot != null || WorkBoard.DeadLetters.ContainsKey(key)) { return; }
            wrong.Add($"{name} 是船務層，卻沒派人也不是死信");
        }
    }
}
