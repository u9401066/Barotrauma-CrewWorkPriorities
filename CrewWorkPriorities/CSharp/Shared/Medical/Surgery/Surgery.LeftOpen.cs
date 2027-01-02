// 2.25.1 (several players): an operation a player began and left. The operating pass doesn't touch a patient someone else opened
// (PlaceGate), and the closing job knew only the bots' own operations, so a patient a player cut and walked away from stayed open
// and nobody said a word. Now: without his hands on the patient or an item of his for a while, he is asked first; then the closing
// goes on the board like any other (SurgeryJobs, the closer's gate), as an operation that is only closed. His hands on the patient
// or an item of his before the first stitch: it is his operation again. 2.25.2 (review P2, P7): a player who cuts himself open is
// at work on himself while he is up, and one who only steps next door for a tool is at work too.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Patients a player (or nobody we know of) left open (2.25.1).</summary>
    internal static partial class Surgery
    {
        /// <summary>Without a player's touch an open patient counts as left after this long (s): nobody's or a stranger's cut; the player's who is out of reach; the player's who is near (or it is his own).</summary>
        private const double LeftAfter = 15.0, AwayFor = 30.0, NearFor = 60.0;
        /// <summary>He is asked then, and the closing is wanted this much later (s): long enough to come back to the patient.</summary>
        private const double LeftGrace = 15.0;
        /// <summary>Near: the patient's room, or this short a walk from it (s).</summary>
        private const float NearWalk = 10f;
        /// <summary>A bot found open this early in a round was open when the last one ended (s): nobody cuts anybody that soon.</summary>
        private const double CarriedOver = 10.0;

        /// <summary>One patient open with no operation of ours.</summary>
        private sealed class LeftCut
        {
            /// <summary>The player who last worked on them (null: none we saw).</summary>
            public Character By;
            /// <summary>The last touch, or when they were first seen open.</summary>
            public double Touched;
            /// <summary>When the player was asked (NaN: not yet).</summary>
            public double AskedAt = double.NaN;
        }

        /// <summary>The patients open with no operation of ours.</summary>
        private static Dictionary<Character, LeftCut> leftCuts => Mine.leftCuts;

        /// <summary>Once a second from the operating pass: who is open, who touched them last, and whose closing is due.</summary>
        private static void WatchLeftCuts(double now)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null || !Settings.CloseUp || !Settings.Operate) { leftCuts.Clear(); return; }
            foreach (var p in Character.CharacterList)
            {
                if (p.IsDead || p.Removed || !p.IsHuman || p.CurrentHull == null || !HomeScope.IsAtHome(p) || ops.ContainsKey(p) ||
                    !(Patients.IsCrew(p) || Passengers.TreatedNow(p)) || !SurgeryStatesOn(p) || OpenLimbs(p, rules).Count == 0)
                {
                    leftCuts.Remove(p);
                    continue;
                }
                if (!leftCuts.TryGetValue(p, out var cut))
                {
                    leftCuts[p] = cut = new LeftCut { Touched = now };
                    // 2.26.0: left at once: away from the bed every second costs him, and nobody is coming back to him.
                    if (now - WorldState.RoundStart < CarriedOver && Config.IsManagedBot(p)) { (cut.Touched, cut.AskedAt) = (now - LeftAfter, now); }
                }
                var last = PlayerWatch.LastTreated(p, out double at);
                if (last != null && at >= cut.Touched) { (cut.By, cut.Touched) = (last, at); }
                if (PlayerWatch.HandsOn(p) is Character hands) { (cut.By, cut.Touched) = (hands, now); }
                // Nobody else touched him: a player who is up and cut open does it himself (or someone we didn't see: he is asked too).
                if (cut.By == null && Players.Able(p)) { cut.By = p; }
                if (now - cut.Touched < Allowed(cut.By, p)) { cut.AskedAt = double.NaN; continue; }
                if (double.IsNaN(cut.AskedAt))
                {
                    cut.AskedAt = now;
                    AskLeftCut(p, cut, now);
                    continue;
                }
                if (now - cut.AskedAt < (cut.By != null ? LeftGrace : 0.0) || !SurgeryJobs.On) { continue; }
                leftCuts.Remove(p);
                CloseLeftCut(p, cut.By, OpenLimbs(p, rules), now);
            }
            if (leftCuts.Count > 16) { foreach (var gone in leftCuts.Keys.Where(c => c.Removed || c.IsDead).ToList()) { leftCuts.Remove(gone); } }
        }

        /// <summary>How long (s) this player may be without a touch before the cut counts as left.</summary>
        private static double Allowed(Character by, Character p)
        {
            if (!Players.Able(by)) { return LeftAfter; }
            if (by == p || (by.CurrentHull != null && OneRoom(by.CurrentHull, p.CurrentHull))) { return NearFor; }
            float walk = HullChart.Seconds(by, p.CurrentHull, running: true, out _);
            return walk <= NearWalk ? NearFor : AwayFor;
        }

        /// <summary>The player who began it hears it first, by name (no line when nobody we saw did it).</summary>
        private static void AskLeftCut(Character p, LeftCut cut, double now)
        {
            Log.Key(LogArea.Medical, $"[CWP 手術] {p.Name} 身上的切口開著，{(cut.By != null ? $"{cut.By.Name} 開到一半，" : "")}{now - cut.Touched:0} 秒沒有人碰 → {(cut.By != null ? "先問他" : "派人縫合")}", Microsoft.Xna.Framework.Color.Orange);
            if (!Players.Present(cut.By) || NearestBot(p) is not Character speaker) { return; }
            string line = cut.By == p
                ? Lines.Get("surgery.left.self", "[player]，你的傷口還開著！你不自己繼續的話，我找人縫合。", ("player", p.DisplayName))
                : Lines.Get("surgery.left.ask", "[player]，[patient]的傷口還開著！你不繼續的話，我找人縫合。", ("player", cut.By.DisplayName), ("patient", p.DisplayName));
            Speech.Say(speaker, Talk.Help, Topic.Medic, line, $"cwpleftcut{p.ID}", $"leftcut:{p.ID}", Speech.LifeWarning, 60f);
        }

        /// <summary>The closing is wanted: an operation that is only closed, with nobody's hands on it yet (the board grants the closer).</summary>
        private static void CloseLeftCut(Character p, Character by, List<LimbType> open, double now)
        {
            var op = new Op { Patient = p, Plan = new OpPlan(), Started = now, Finished = true, By = by, NotPresentSince = now - Settings.CloseUpDelay };
            op.Progress.CloseOnly = true;
            op.Progress.Opened.UnionWith(open);
            ops[p] = op;
            Log.Key(LogArea.Medical, $"[CWP 手術] {p.Name} 的切口沒有人收（{string.Join("、", open.Select(LimbName))}）→ 派人縫合", Microsoft.Xna.Framework.Color.Orange);
        }

        /// <summary>Vanilla sometimes clears SelectedBy while a bot assists, even though the player still holds the patient.</summary>
        private static Character PlayerHolding(Character p) =>
            p.SelectedBy is Character holder && !holder.IsBot ? holder : PlayerWatch.HandsOn(p);

        /// <summary>A new hand can take over before the first incision. CPR cover is help, and closing remains the surgeon's duty.</summary>
        internal static bool YieldBeforeCut(OpProgress progress, bool held, bool playerCpr, bool otherIncision) =>
            progress.Opened.Count == 0 && !progress.CloseOnly && progress.Aborting == null &&
            (otherIncision || (held && !playerCpr));

        /// <summary>Check both during the walk for supplies and at the bedside before a dose, a needle or the first cut.</summary>
        private static bool HandoverBeforeCut(Op op, double now)
        {
            if (op.Finished || op.Progress.Opened.Count != 0) { return false; }
            var p = op.Patient;
            var player = PlayerHolding(p);
            bool cpr = player != null && Resuscitation.PlayerCpr(p) == player;
            if (!YieldBeforeCut(op.Progress, player != null, cpr, SurgeryStatesOn(p))) { return false; }
            string why = player == null ? "身上已有開著的切口（不是 bot 開的），不碰" : $"{player.Name} 正在處理";
            OpNote(p, why);
            Finish(op, why);
            // Nothing was cut. Recheck next pass instead of applying the failure cooldown to a brief hand-off.
            opCooldowns[p] = now + 2.0;
            return true;
        }

        /// <summary>
        /// A closing of a player's cut goes back to a player who has the patient again, or used something on them (himself included)
        /// since, before a closer is at work on it (true: the operation is forgotten; he starts over with his own time).
        /// </summary>
        private static bool BackToPlayer(Op op, double now)
        {
            if (op.By == null || Present(op, now)) { return false; }
            var hands = PlayerWatch.HandsOn(op.Patient) ?? (PlayerWatch.LastTreated(op.Patient, out double at) is Character again && at > op.Started ? again : null);
            if (hands == null) { return false; }
            Log.Key(LogArea.Medical, $"[CWP 手術] {hands.Name} 又在處理 {op.Patient.Name} 的切口 → 不派人縫合");
            Finish(op, "玩家在處理");
            ops.Remove(op.Patient);
            return true;
        }

        /// <summary>
        /// The round ends during an operation (2.26.0; in port the map's button asks nobody at the table). The save keeps the open limb and
        /// the next round knows of no operation: he would stand somewhere aboard, awake and cut open, in growing shock, for ribs that could
        /// have waited. So the last stitch comes first: what a suture takes off a limb of ours comes off here, before the save, and what he
        /// came for is still there next time. An operation that saves his life and isn't done stays open as before: its cure needs that limb.
        /// </summary>
        internal static void RoundEnding()
        {
            if (!Config.IsAuthority) { return; }
            foreach (var op in ops.Values)
            {
                var p = op.Patient;
                if (p == null || p.Removed || p.IsDead || p.CharacterHealth is not CharacterHealth health || !SurgeryStatesOn(p)) { continue; }
                if (op.Plan.Urgent && !op.Finished && op.Progress.Aborting == null) { continue; }
                foreach (var a in health.GetAllAfflictions())
                {
                    if (a.Strength <= 0f || !MedicalKnowledge.SurgeryStates.Contains(a.Identifier.Value)) { continue; }
                    if (op.Progress.Opened.Contains(Normalise(health.GetAfflictionLimb(a)?.type ?? LimbType.None))) { a.SetStrength(0f); }
                }
                Log.Key(LogArea.Medical, $"[CWP 手術] 回合結束，{p.Name} 的刀還沒開完 → 先縫好再走，沒治好的下次再開", Microsoft.Xna.Framework.Color.LightBlue);
            }
        }

        /// <summary>The limbs open now by the opening steps' own states (drilled bones alone are no open wound a suture closes).</summary>
        private static List<LimbType> OpenLimbs(Character p, MedicalKnowledge.SurgeryRulesRow rules)
        {
            var open = new List<LimbType>();
            foreach (var a in p.CharacterHealth.GetAllAfflictions())
            {
                if (a.Strength <= 0.1f || !rules.Open.Any(s => s.State == a.Identifier)) { continue; }
                var limb = Normalise(p.CharacterHealth.GetAfflictionLimb(a)?.type ?? LimbType.None);
                if (limb != LimbType.None && !open.Contains(limb)) { open.Add(limb); }
            }
            return open;
        }
    }
}
