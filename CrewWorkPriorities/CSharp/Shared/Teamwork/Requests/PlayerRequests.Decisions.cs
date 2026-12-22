// 2.23.0 K5 (SPEC-2.23.0 §5): the players' answers to what the crew asks them (!買 !不買 !開刀 !不開刀) and the wiring request
// (!接線), handed to their owners. Read also with <HomeFixes requests> off: an answer isn't an item request.
using Barotrauma;
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>The decisions a player gives in chat (2.23.0).</summary>
    internal static partial class PlayerRequests
    {
        /// <summary>The verb answers a question or asks for wiring.</summary>
        internal static bool IsDecision(RequestVerb verb) => verb is RequestVerb.Buy or RequestVerb.Skip or RequestVerb.Operate or RequestVerb.Refuse or RequestVerb.Wire;

        /// <summary>Hands the answer to its owner and tells the player what came of it.</summary>
        private static void Decide(ChatRequest req, Character player, Client client)
        {
            if (!IsDecision(req.Verb)) { return; }
            double now = Timing.TotalTime;
            // The host's console gives no client: his own one pays and is allowed or not, as from the chat.
            client ??= Compat.ClientOf(player);
            string answer;
            if (req.Item.Length > 0)
            {
                // "!買 鋼 5" must not buy the whole list, nor "!開刀 …" stand for a yes: only the bare word counts.
                answer = Lines.Get("decide.bare", "這個指令後面不加東西：單獨打 !買、!不買、!開刀、!不開刀 或 !接線。要東西請用 !拿。");
            }
            else
            {
                answer = req.Verb switch
                {
                    RequestVerb.Buy => Purchase.Confirm(player, client, now),
                    RequestVerb.Operate => Surgery.Consent(player, true, now),
                    RequestVerb.Refuse => Surgery.Consent(player, false, now),
                    RequestVerb.Wire => PowerWiring.Request(player),
                    _ => Skipped(player, now),
                };
            }
            Tell(client, answer);
            Journal.Note(Tag, $"{player.Name} 說「{req.Verb}」：{answer}");
        }

        /// <summary>"!skip": no to the operation this player was asked about, else to the purchase list.</summary>
        private static string Skipped(Character player, double now)
        {
            if (Surgery.ConsentAsked(player, now)) { return Surgery.Consent(player, false, now); }
            string purchase = Purchase.Decline(player);
            return purchase.Length > 0 ? purchase : Lines.Get("decide.none", "現在沒有等你回答的問題。");
        }

        /// <summary>The help's part about the choices that are on ("" when all are off).</summary>
        private static string DecisionHelp()
        {
            string help = "";
            if (Purchase.Settings.Mode == "ask") { help += " " + Lines.Get("purchase.help", "採購：!買 確認清單、!不買 跳過（!buy、!skip）。"); }
            if (Surgery.ConsentMode != "lie") { help += " " + Lines.Get("consent.help", "開刀前會問你：!開刀 同意、!不開刀 拒絕（!operate、!refuse）。"); }
            if (Fixes.HomeWiring.On) { help += " " + Lines.Get("wiring.help", "站在新裝置旁邊打 !接線（!wire），有電氣技能的人會幫忙接電。"); }
            return help;
        }
    }
}
