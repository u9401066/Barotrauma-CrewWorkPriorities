using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>A decision about this excursion, never a change to supply settings or a command to a player.</summary>
    internal static partial class Supplies
    {
        /// <summary>Actual hypoxia overrides the optimistic estimate from carried spares.</summary>
        internal static float WarningSlack(float estimate, bool low) => low ? Math.Min(0f, estimate) : estimate;

        /// <summary>Even with zero configured reserve, an escort cannot wait longer than the air for its own swim.</summary>
        internal static bool MustTurn(float slack, float air, float home, bool low) =>
            slack <= -LeaveAfter || air <= home || low;

        /// <summary>Only a real warning window allows deliberation. A critical shortage follows the autonomous safety path.</summary>
        internal static bool OfferReturn(float slack, float notice, bool headingBack, bool recalled) =>
            !headingBack && !recalled && slack > 0f && slack <= notice && !float.IsInfinity(slack);

        /// <summary>Sampled at the existing air cadence. Loss of leader, contact, warning or outing cancels the question.</summary>
        private static void AskToReturn(Character charge, List<AIObjectiveEscort> team, ReturnTrack track,
            Character first, float least, double now)
        {
            track.Limiting = OfferReturn(least, Settings.Notice, track.Returning, track.Recalled) ? first : null;
            if (track.Limiting == null || track.Asked || !Players.Able(charge) || !CrewDecisions.CanAskUrgent ||
                !CrewDecisions.CanShow(charge) || first.IsIncapacitated || first.IsLowInOxygen) { return; }
            var speaker = team.Find(e => !e.TeamRecalled && !e.IsDragging && !e.Avoiding && e.Treating == null &&
                (first == charge ? e.SeesLeaderAir(charge) : e.character == first) && Speech.Hears(e.character, charge));
            if (speaker == null) { return; }
            var bot = speaker.character;

            bool Valid() => Settings.Enabled && Settings.Leave && progress.TryGetValue(charge, out var current) && current == track &&
                track.Limiting == first && !track.Recalled && GameClock.Now - track.LastAt <= Interval + 1 &&
                GameClock.Now - now < Math.Min(least, 12f) &&
                !first.Removed && !first.IsDead && !first.IsIncapacitated && !first.IsLowInOxygen && Escort.IsAway(charge) &&
                speaker.Charge == charge && speaker.OutsideWithTeam && !speaker.IsDragging && !speaker.Avoiding &&
                speaker.Treating == null && !speaker.TeamRecalled && Escort.Of(bot) == speaker &&
                (first != charge || speaker.SeesLeaderAir(charge));

            void Decide(byte choice)
            {
                if (choice != 1 || !Valid() || !Speech.Hears(bot, charge)) { return; }
                float remaining = Spare(AirLeft(first), WayHome(first));
                if (!OfferReturn(remaining, Settings.Notice, track.Returning, track.Recalled)) { return; }
                int heard = 0;
                foreach (var escort in FieldTeam(charge))
                {
                    if (escort != speaker && !Speech.Hears(bot, escort.character)) { continue; }
                    if (escort.RecallForAir(charge)) { heard++; }
                }
                if (heard == 0) { return; }
                track.Recalled = true;
                Journal.Note(Journal.Board, $"外勤：{charge.Name} 同意返船，{heard} 人收到，最低餘裕 {remaining:0} 秒");
                Speech.Say(bot, Talk.Alert, Topic.Escort,
                    Lines.Get("escort.return.yes", "收到，隊伍開始返船。正在救援的人先顧好傷患。"),
                    $"cwprecall{charge.ID}", 10f, crew: true, fresh: true);
            }

            string Question(string lang) => Lines.GetIn(lang, "escort.return.ask", "氧氣扣掉回程與預備量，約能再留 [seconds] 秒。現在一起回船嗎？",
                ("seconds", Math.Max(0, (int)Math.Floor(least - (GameClock.Now - now))).ToString()));
            track.Asked = CrewDecisions.Ask($"escort.return.{charge.ID}", bot, Question, Valid, Decide,
                urgent: true, recipient: charge, field: true);
        }
    }
}
