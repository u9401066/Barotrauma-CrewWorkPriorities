// 2.22.5 K4 (SPEC-2.22.5 §10.2; contract C0). Registered in Outcomes.Register ("查看") and appended to the [CWP RESULT] line
// (C0, integrator): the clue machine's counts this round (Investigation.Board) and the rooms recovery's upkeep round saw first.
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>The round report's survey line and its RESULT field (2.22.5 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>"查看：線索 N，看過 s、過期 e；事故後先巡 h 間" ("" none this round, or survey off).</summary>
        internal static string SurveyReport()
        {
            int clues = Investigation.ClueCount, first = Investigation.SurveyedFirst;
            if (!Fixes.IncidentSurvey.On || (clues == 0 && first == 0)) { return ""; }
            return $"查看：線索 {clues}，看過 {Investigation.Looked}、過期 {Investigation.Expired}；事故後先巡 {first} 間";
        }

        /// <summary>The ASCII field of the [CWP RESULT] line (" clue_expired=…"; "" with survey off).</summary>
        internal static string SurveyResultFields() =>
            Fixes.IncidentSurvey.On ? string.Format(CultureInfo.InvariantCulture, " clue_expired={0}", Investigation.Expired) : "";
    }
}
