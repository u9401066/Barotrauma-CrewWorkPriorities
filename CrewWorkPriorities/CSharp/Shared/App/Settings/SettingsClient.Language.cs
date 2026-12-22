#if CLIENT
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>The player's language over the settings sync's link (2.24.0, cwp.lang; LanguageClient decides when).</summary>
    internal static partial class SettingsClient
    {
        /// <summary>2.24.0: tells the server which language the player reads ("auto": his game's).</summary>
        internal static void SendLanguage(string word) => SettingsWindow.Guard("告訴伺服器語言", () =>
        {
            if (!Bind()) { return; }
            var message = Start(SettingsWire.Language);
            message.WriteString(word);
            Send(message);
        });

        /// <summary>LuaCs's receive of cwp.lang: the language the player chose in the chat.</summary>
        private static void OnLanguage(IReadMessage message) => SettingsWindow.Guard("讀取語言", () => LanguageClient.FromServer(message.ReadString()));
    }
}
#endif
