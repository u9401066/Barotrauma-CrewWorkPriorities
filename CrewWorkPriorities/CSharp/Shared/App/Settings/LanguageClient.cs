#if CLIENT
// 2.24.0 (L1): the player's own language on his machine: chosen in the settings window's first row (SettingsWindow.Language.cs),
// kept by Languages.Choose, and told to every server he joins (cwp.lang; a server without CWP ignores it). When he chose it in
// the chat, the server tells it back and the window follows. Whole file client only (lint R28). Ref R31 (LuaCs networking),
// Ref R25 (NetworkMember.ConnectedClients: filled once the server has let the client in).
using Barotrauma;
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>The client's half of the per-player language (2.24.0).</summary>
    internal static class LanguageClient
    {
        /// <summary>The connection that was told (null: none, or again).</summary>
        private static GameClient told;

        /// <summary>Every frame: a server just joined is told once.</summary>
        internal static void Tick()
        {
            CargoPrompt.Tick();
            var client = GameMain.Client;
            if (client == null)
            {
                told = null;
                return;
            }
            if (ReferenceEquals(client, told) || client.ConnectedClients.Count == 0) { return; }
            told = client;
            Announce(client, 3);
        }

        /// <summary>Rebind after a transient join failure. Old servers still need the original (0,0) announcement.</summary>
        private static void Announce(GameClient client, int retries)
        {
            if (!ReferenceEquals(client, told) || !ReferenceEquals(client, GameMain.Client)) { return; }
            SettingsClient.SendLanguage(Languages.Choice);
            if (!CargoPrompt.Available || (SettingsClient.SendCargo(0, Compat.CargoShown) && SettingsClient.SendCargo(0, 0))) { return; }
            if (retries > 0) { CoroutineManager.Invoke(() => Announce(client, retries - 1), 2f); }
        }

        /// <summary>A round starts: the server is told again (LuaCs may have reset its handlers in between).</summary>
        internal static void Again()
        {
            told = null;
            SettingsClient.RebindNextTime();
        }

        /// <summary>The player chose a language in the window: kept, told to the server, and the window shown in it at once.</summary>
        internal static void Choose(string word)
        {
            Languages.Choose(word);
            if (GameMain.Client != null) { SettingsClient.SendLanguage(Languages.Choice); }
            Shown();
        }

        /// <summary>The server says what the player chose in its chat.</summary>
        internal static void FromServer(string word)
        {
            if (Languages.Parse(word) != null && Languages.Choose(word)) { Shown(); }
        }

        /// <summary>The window is built anew after this frame's updates: the drop-down that was clicked is part of what is replaced.</summary>
        private static void Shown() => CoroutineManager.Invoke(() => SettingsWindow.Guard("切換語言", SettingsWindow.InNewLanguage), 0.01f);
    }
}
#endif
