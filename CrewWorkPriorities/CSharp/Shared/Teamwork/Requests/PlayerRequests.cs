// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills the chat handler, the request book, the
// deliveries and the fabricator help; the public members are frozen). The LuaCs chatMessage hook calls Chat
// (App/CrewWorkPrioritiesPlugin.cs); cwp_home bring calls FromConsole.
using Barotrauma;
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 玩家要求 (2.22.1, SPEC §5): a human player types "!拿 鋼 5" (or "!bring steel 5") and a free bot brings it; "!缺" at a
    /// fabricator brings what its recipe lacks. Requests become Deliver jobs on the board (HomeJobs), answered in chat.
    /// </summary>
    internal static partial class PlayerRequests
    {
        /// <summary>The module: its step and round reset (switches and numbers in &lt;HomeFixes&gt;).</summary>
        internal static Module Register() => new Module("玩家要求")
        {
            Reset = Reset,
        };

        /// <summary>
        /// A chat line from a connected player (LuaCs chatMessage: text, the sender). Returns what the hook returns: null
        /// leaves the message alone; P2 returns a Lua true (DynValue) to swallow a "BotName; …" line vanilla would drop as
        /// "player not found". Contract stub: null (nothing is read, nothing swallowed).
        /// </summary>
        public static object Chat(string text, Client sender) => null;

        /// <summary>cwp_home bring &lt;item&gt; [n] from the console (the host, single player included): a request for the host's character. Contract stub.</summary>
        public static string FromConsole(string args, Character host) => "[CWP 玩家要求] 還沒有內容";

        /// <summary>The open requests (asked, not yet delivered or given up), for the backlog and the docked summary.</summary>
        public static int Open => 0;

        /// <summary>Round start: no requests.</summary>
        private static void Reset() { }
    }
}
