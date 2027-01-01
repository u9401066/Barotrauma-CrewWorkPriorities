// 2.21.1 (2a', Q2 lease core): who says the backlog's radio line, and what is true for them to say.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The backlog's radio line said by someone it is true of (&lt;HandoverFixes backlogspeaker&gt;): a late task by the bot the
    /// schedule has for it ("我要晚 N 秒"), an unstaffed one by the nearest free bot aboard the main sub without an order ("沒人
    /// 走得開，誰能去？"); "[left]我先放著" only when new critical work appeared, at most every &lt;HandoverFixes leftgap&gt;.
    /// </summary>
    internal static partial class WorkBoard
    {
        /// <summary>2.25.2: the free player to ask for this work (null: nobody), never the one it is about; App/Wiring.cs connects Partners.AskedByBoard.</summary>
        internal static Func<WorkOffer, Character> PlayerFor = offer => null;
        /// <summary>2.25.2: he was asked, that is, the line was really said; App/Wiring.cs connects Partners.NoteAskedByBoard.</summary>
        internal static Action<Character> PlayerAsked = player => { };
        /// <summary>The critical keys of the last line said (a key not among them is new).</summary>
        private static HashSet<WorkKey> saidKeys => Mine.saidKeys;
        /// <summary>When "[left]我先放著" was last said.</summary>
        private static ref double leftAt => ref Mine.leftAt;
        /// <summary>The critical set nobody could say (its journal line written once).</summary>
        private static ref string silentSet => ref Mine.silentSet;

        /// <summary>
        /// Says the line for the first critical task: late (in the forecast with a scheduled bot) by that bot, else by a free bot
        /// near it; the journal names the speaker and how it was chosen. Nobody fit to say it: one journal line, no speech.
        /// </summary>
        private static void SayTruly(double now, List<WorkOffer> critical, bool firstUnstaffed, string criticalSet, string waitWords)
        {
            var first = critical[0];
            Character speaker = null, asked = null;
            string main = null, how = null, by = null;
            bool nobody = false;
            if (!firstUnstaffed && LateRow(first.Key) is BacklogRow row && Member(row.By) is Character scheduled && Voices(scheduled, needFree: false))
            {
                speaker = scheduled;
                main = Lines.Get("board.late", "[first]我要晚 [n] 秒才到得了，誰比較近？", ("first", Spoken(first)), ("n", $"{row.LateBy:0}"));
                how = $"排程裡的人（晚 {row.LateBy:0} 秒）";
                by = "排程裡的人";
            }
            if (speaker == null)
            {
                // 2.22.4 (§9): a breach's or fire's own line ("[room]破了洞，現在沒人能去補…", IncidentBook.VoicesFor) replaces
                // this one: one line per event. Not marked said, so the board speaks again once the incident is closed.
                // 2.22.4 review: only once the radio delivered that line and while nobody is on the incident (r3a-1: the
                // incident line now speaks first, Detected too; the board's line is the fallback where it could not).
                if (firstUnstaffed && IncidentBook.VoicesFor(first)) { return; }
                // "Nobody can get away, who can go?" is untrue from a bot that could take the task itself: an open offer or a
                // large crew's unplanned row was never checked for who can do it (the small crew's sequencer did), so there
                // such a bot doesn't say it.
                bool unvetted = first.Advisory || Roster.Bots.Count > Settings.SmallCrew;
                speaker = NearestVoice(first, needFree: true, unvetted, out float s);
                how = speaker != null ? $"最近的有空的人（走 {s:0} 秒）" : null;
                by = "有空的人";
                if (speaker == null)
                {
                    speaker = NearestVoice(first, needFree: false, unvetted, out s);
                    how = speaker != null ? $"沒有有空的人，最近的沒被命令、在主船上的人（走 {s:0} 秒）" : null;
                    by = "沒被命令的人";
                }
                // 2.25.2: a free player is asked by name (the same one line); else everyone, as before.
                main = speaker != null && (asked = PlayerFor(first)) is Character player
                    ? Lines.Get("board.ask", "[player]，[first]沒人走得開，你能去嗎？", ("player", player.DisplayName), ("first", Spoken(first)))
                    : Lines.Get("board.nobody", "[first]沒人走得開，誰能去？", ("first", Spoken(first)));
                nobody = true;
            }
            if (speaker == null)
            {
                // Not marked said (as 2.21.0 without a speaker): tried again next second, so a bot free later still says it; the line once per set.
                if (silentSet != criticalSet)
                {
                    silentSet = criticalSet;
                    Journal.Note(Journal.Hands, $"人手不足那句沒人說：能說話的 bot 都被命令、不在主船上、說不了話，或自己就能去（{first.Label}）");
                    Audit.Count(Audit.Mechanism.Backlog, "沒人能說");
                }
                return;
            }
            saidCritical = criticalSet;
            saidAt = now;
            silentSet = "";
            bool fresh = critical.Any(o => !saidKeys.Contains(o.Key));
            bool left = fresh && now - leftAt >= Fixes.LeftGap.Value;
            saidKeys.Clear();
            foreach (var o in critical) { saidKeys.Add(o.Key); }
            string text = main;
            if (left)
            {
                leftAt = now;
                text = Lines.Get("board.left", "人手不足！[left]我先放著。[rest]", ("left", waitWords), ("rest", main));
            }
            float gap = Settings.BacklogGap;
            var who = speaker;
            // 2.22.4 recheck (r2a-1, r2a-7; r3a-1, r3a-2): a delivered "nobody can get away" line for a breach or fire stands for
            // that incident's own line in this spell with nobody on it (IncidentBook.BoardSaid, not its once-per-run mark), so
            // one event gets one line; and the incident's line delivered before this deferred one is not followed by it.
            var said = first;
            Defer(who, () =>
            {
                if (nobody && firstUnstaffed && IncidentBook.VoicesFor(said)) { return; }
                var words = BacklogWords(critical, main, text);
                if (words == null || !Speech.Say(who, Talk.Help, Topic.Board, words, "cwpbacklog", gap, crew: true)) { return; }
                Journal.Note(Journal.Hands, $"無線電：{who.Name} 說「{words}」｜說話的人：{how}{(left && words == text ? "｜含「先放著」（新的危急工作）" : "")}");
                Audit.Count(Audit.Mechanism.Backlog, "說話的人：" + by);
                // Asked only now: a line that was dropped asked nobody.
                if (asked != null) { PlayerAsked(asked); }
                if (nobody) { IncidentBook.BoardSaid(said); }
            });
        }

        /// <summary>At delivery, drop a stale primary call or just its preamble if another patient is already receiving care.</summary>
        internal static string BacklogWords(IReadOnlyList<WorkOffer> critical, string main, string text)
        {
            if (OpenWork.TreatmentHand(critical[0]) != null) { return null; }
            for (int i = 1; i < critical.Count && main != text; i++)
            {
                if (OpenWork.TreatmentHand(critical[i]) != null) { return main; }
            }
            return text;
        }

        /// <summary>The forecast's Late row of a task (null: none).</summary>
        private static BacklogRow? LateRow(WorkKey key)
        {
            foreach (var row in LastBacklog)
            {
                if (row.Status == BacklogStatus.Late && row.Key.Equals(key) && row.By != 0) { return row; }
            }
            return null;
        }

        /// <summary>A crew member by entity id (null: gone or not a character).</summary>
        private static Character Member(int id) => id > 0 && id <= ushort.MaxValue ? Entity.FindEntityByID((ushort)id) as Character : null;

        /// <summary>
        /// A bot the line may come from: a managed bot that can speak, under no order, aboard the main sub; with
        /// <paramref name="needFree"/> also free for a life (Roster.WhyNot) and holding no Life or Ship lease.
        /// </summary>
        private static bool Voices(Character bot, bool needFree)
        {
            if (bot == null || !Config.IsManagedBot(bot) || !Speech.CanSpeak(bot)) { return false; }
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || Roster.Ordered(manager) || !WorldState.IsAboard(bot, Submarine.MainSub)) { return false; }
            if (!needFree) { return true; }
            var need = new FreeNeed(WorkKind.None, WorkClass.Life, float.NaN, null, FreeFlags.Aboard | FreeFlags.MainSub, FreeClaims.Escape);
            if (Roster.WhyNot(bot, need) != null) { return false; }
            return !(Leases.Of(bot) is BoardLease held && held.Class <= WorkClass.Ship);
        }

        /// <summary>
        /// The bot nearest the task's room that <see cref="Voices"/> allows, with its walk (null: none). With
        /// <paramref name="notAble"/> (a row nobody checked for who can do it) also one that couldn't take the task itself: it
        /// holds work at least as important as the task (it truly can't get away), or the task's own need (FreeNeed.For)
        /// refuses it; else "沒人走得開" would be untrue from its mouth. FreeNeed.For has no leased claim, so a bot on a Life
        /// or Ship lease passes it and must not be left out for that (the second pass is those bots).
        /// </summary>
        private static Character NearestVoice(in WorkOffer offer, bool needFree, bool notAble, out float seconds)
        {
            var site = Leases.HullOf(offer.SiteHull);
            var own = FreeNeed.For(offer);
            var cls = offer.Class;
            Character best = null;
            seconds = float.PositiveInfinity;
            foreach (var bot in Roster.Bots)
            {
                if (!Voices(bot, needFree)) { continue; }
                bool tied = Leases.Of(bot) is BoardLease held && held.Class <= cls;
                if (notAble && !tied && Roster.WhyNot(bot, own) == null) { continue; }
                float s = site == null ? 0f : HullChart.Seconds(bot, site);
                if (best == null || s < seconds) { best = bot; seconds = s; }
            }
            return best;
        }
    }
}
