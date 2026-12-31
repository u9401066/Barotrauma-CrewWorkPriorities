namespace CrewWorkPriorities
{
    /// <summary>Check speech routing without sending a message or starting an errand.</summary>
    internal static partial class DevTest
    {
        private static void ConversationSmoke()
        {
            // PlayerRequests.Voice and Supplies identify the recipient in their text, never in the broadcast's To field.
            Check("交談：玩家請求和船外氧氣提醒不能繞去找船長",
                !Speech.Routine(Talk.Report, Topic.Teamwork, fresh: false, addressed: false)
                && !Speech.Routine(Talk.Report, Topic.Escort, fresh: false, addressed: false));
            Check("交談：已抵達的船員私下提問時不會再次出發",
                !Speech.Routine(Talk.Report, Topic.Teamwork, fresh: true, addressed: true));
            Check("交談：警告、求救、救援和即時回報不等船員走到",
                !Speech.Routine(Talk.Alert, Topic.Tidy, fresh: false, addressed: true)
                && !Speech.Routine(Talk.Help, Topic.Work, fresh: false, addressed: false)
                && !Speech.Routine(Talk.Report, Topic.Rescue, fresh: false, addressed: false)
                && !Speech.Routine(Talk.Report, Topic.Work, fresh: true, addressed: false));
            Check("交談：貨架詢問和日常閒聊可以走近再說",
                Speech.Routine(Talk.Report, Topic.Tidy, fresh: false, addressed: true)
                && Speech.Routine(Talk.Chatter, Topic.Outfit, fresh: false, addressed: false));
            if (Conversation.AssignmentProblem() is string problem)
            {
                Check("交談：工作板指派原說話者去找指定玩家", problem.Length == 0, problem);
            }
        }
    }
}
