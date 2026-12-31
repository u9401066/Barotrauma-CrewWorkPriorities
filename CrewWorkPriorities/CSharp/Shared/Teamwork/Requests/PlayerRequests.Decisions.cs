// 2.23.0 K5 (SPEC-2.23.0 §5): the players' answers to what the crew asks them (!買 !不買 !開刀 !不開刀) and the wiring request
// (!接線), handed to their owners. Read by DecisionGrammar, never by the item requests' grammar. The words exist only while
// their choice is on (and <HomeFixes requests> reads chat at all): otherwise the line is what it was in 2.22.10.2.
using Barotrauma;
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>The decisions a player gives in chat (2.23.0).</summary>
    internal static partial class PlayerRequests
    {
        /// <summary>The choices that are on: only their words are read.</summary>
        private static DecisionAbout Live =>
            (Purchase.Settings.Mode == "ask" ? DecisionAbout.Purchase : DecisionAbout.None) |
            (Surgery.ConsentMode != "lie" ? DecisionAbout.Surgery : DecisionAbout.None) |
            (Fixes.HomeWiring.On ? DecisionAbout.Wiring : DecisionAbout.None) |
            (Partners.Settings.Asks ? DecisionAbout.Help : DecisionAbout.None);

        /// <summary>
        /// Reads a line as an answer and acts on it. False: it isn't one (no such word, its choice off, an item request, or said
        /// to someone who is no bot of ours), so the caller goes on as before. <paramref name="swallow"/>: vanilla would drop
        /// the line as "player not found". <paramref name="console"/>: typed in the host's console, not chat.
        /// </summary>
        private static bool Decided(string text, Character player, Client client, bool console, out bool swallow)
        {
            swallow = false;
            var cargo = CargoSpace.Read(text);
            if (cargo != CargoSpace.Intent.None)
            {
                // A private, addressed reply. Keep the sender from the hook for the authority check.
                string reply = CargoSpace.Answer(cargo, player, client, console);
                Tell(client ?? Compat.ClientOf(player), reply);
                Journal.Note("貨位", $"{player?.Name ?? client?.Name ?? "?"}（{cargo}）：{reply}");
                swallow = true;
                return true;
            }
            var line = DecisionGrammar.Read(text);
            var about = line.About & Live;
            if (line.Kind == DecisionKind.None || about == DecisionAbout.None) { return false; }
            // "!bring wire 2" asks for an item: a line that isn't an answer stays the request it is.
            if (line.Kind == DecisionKind.Unclear && ChatGrammar.TryParse(text, out _, Fixes.WidthFold.On)) { return false; }
            if (line.Name.Length > 0)
            {
                if (BotNamed(line.Name) == null) { return false; }
                swallow = VanillaNamed(text, line.Name);
            }
            // The host's console gives no client: his own one is told, and pays.
            client ??= Compat.ClientOf(player);
            string answer = Answer(line.Kind, about, player, client, console);
            Tell(client, answer);
            Journal.Note(Tag, $"{player?.Name ?? client?.Name ?? "?"} 回答「{text.Trim()}」（{line.Kind}/{about}）：{answer}");
            return true;
        }

        /// <summary>Acts on the answer; what to tell the player.</summary>
        private static string Answer(DecisionKind kind, DecisionAbout about, Character player, Client client, bool console)
        {
            if (!CanAsk(player)) { return Lines.Get("request.nochar", "要有角色才能叫人。"); }
            double now = GameClock.Now;
            switch (kind)
            {
                case DecisionKind.Yes:
                    // A server's console also runs what other players with console rights send, always as the host: no one's word.
                    if (console && GameMain.NetworkMember != null) { return Lines.Get("decide.chat", "同意要由本人在聊天裡打，主控台分不出是誰打的。什麼都沒做。"); }
                    return about == DecisionAbout.Purchase ? Purchase.Confirm(player, client, now)
                        : about == DecisionAbout.Surgery ? Surgery.Consent(player, true, now) : PowerWiring.Request(player);
                case DecisionKind.No:
                    if (about == DecisionAbout.Help) { return Partners.Busy(player, now); }
                    if (about == DecisionAbout.Surgery || ((about & DecisionAbout.Surgery) != 0 && Surgery.ConsentAsked(player, now))) { return Surgery.Consent(player, false, now); }
                    string purchase = (about & DecisionAbout.Purchase) != 0 ? Purchase.Decline(player) : "";
                    return purchase.Length > 0 ? purchase : Lines.Get("decide.none", "現在沒有等你回答的問題。");
                default:
                    return How(about);
            }
        }

        /// <summary>How to say yes or no, after a line that was neither: nothing was done.</summary>
        private static string How(DecisionAbout about)
        {
            string how = Lines.Get("decide.unclear", "沒看懂，什麼都沒做。");
            if ((about & DecisionAbout.Purchase) != 0) { how += " " + Lines.Get("purchase.how", "要買：只打 !買，前後不加別的字；不要：!不買。"); }
            if ((about & DecisionAbout.Surgery) != 0) { how += " " + Lines.Get("consent.how", "同意開刀：只打 !開刀，前後不加別的字；不要：!不開刀。"); }
            if ((about & DecisionAbout.Wiring) != 0) { how += " " + Lines.Get("wiring.how", "要接線：站在裝置旁邊，只打 !接線。"); }
            if ((about & DecisionAbout.Help) != 0) { how += " " + Lines.Get("partner.ask.how", "不想被找去幫忙：只打 !沒空。"); }
            return how;
        }

        /// <summary>The help's part about the choices that are on ("" when all are off).</summary>
        private static string DecisionHelp()
        {
            var live = Live;
            string help = " " + CargoSpace.Help;
            if ((live & DecisionAbout.Purchase) != 0) { help += " " + Lines.Get("purchase.help", "採購：!買 確認清單、!不買 跳過（!buy、!skip）。"); }
            if ((live & DecisionAbout.Surgery) != 0) { help += " " + Lines.Get("consent.help", "開刀前會問你：!開刀 同意、!不開刀 拒絕（!operate、!refuse）。"); }
            if ((live & DecisionAbout.Wiring) != 0) { help += " " + Lines.Get("wiring.help", "站在新裝置旁邊打 !接線（!wire），有電氣技能的人會幫忙接電。"); }
            if ((live & DecisionAbout.Help) != 0) { help += " " + Lines.Get("partner.ask.help", "船員會請你幫忙（不理也可以）；!沒空（!busy）讓他們一陣子別找你。"); }
            return help;
        }
    }
}
