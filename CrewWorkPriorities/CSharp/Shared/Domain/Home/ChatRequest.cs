// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills ChatGrammar.TryParse to SPEC §5.1; the types
// are frozen, members appended). Pure: BCL only.
namespace CrewWorkPriorities
{
    /// <summary>What a player's chat command asks for (SPEC §5.1).</summary>
    internal enum RequestVerb
    {
        /// <summary>Not a command (ordinary chat: left alone).</summary>
        None = 0,
        /// <summary>"!拿 / !bring / !get / !fetch &lt;item&gt; [n]": bring that many of an item to the player.</summary>
        Bring,
        /// <summary>"!做 / !craft &lt;item&gt; [n]": craft it (P3's planner) and bring it.</summary>
        Craft,
        /// <summary>"!缺 / !need": bring what the recipe at the fabricator the player stands at lacks.</summary>
        Need,
        /// <summary>"!取消 / !cancel": drop the player's open requests.</summary>
        Cancel,
        /// <summary>"!狀態 / !status": what the crew is doing at home now (the docked summary, to that player).</summary>
        Status,
        /// <summary>"!說明 / !help": the commands, to that player.</summary>
        Help,
    }

    /// <summary>One parsed chat command: the verb, the item words as typed, the count, and the bot it names (if any).</summary>
    internal readonly struct ChatRequest
    {
        /// <summary>The verb.</summary>
        public readonly RequestVerb Verb;
        /// <summary>The item words as typed, trimmed ("" for verbs without an item).</summary>
        public readonly string Item;
        /// <summary>How many (1 when not given; clamped by the caller to &lt;HomeFixes requestmax&gt;).</summary>
        public readonly int Count;
        /// <summary>The bot's name before "；" or ";" or after "@" ("" for whoever is best placed).</summary>
        public readonly string Addressee;

        /// <summary>Builds a request.</summary>
        public ChatRequest(RequestVerb verb, string item, int count, string addressee)
        {
            Verb = verb;
            Item = item ?? "";
            Count = count < 1 ? 1 : count;
            Addressee = addressee ?? "";
        }

        /// <summary>Not a command.</summary>
        public bool IsNone => Verb == RequestVerb.None;
    }

    /// <summary>The chat grammar of SPEC §5.1 (prefix "!" or "！", zh-TW and English verbs, an optional trailing count).</summary>
    internal static class ChatGrammar
    {
        /// <summary>
        /// Parses one chat line. False (and <paramref name="request"/> None) for anything that is not a command, so ordinary
        /// chat is never touched. Contract stub: always false until P2 fills it.
        /// </summary>
        public static bool TryParse(string text, out ChatRequest request)
        {
            request = default;
            return false;
        }
    }
}
