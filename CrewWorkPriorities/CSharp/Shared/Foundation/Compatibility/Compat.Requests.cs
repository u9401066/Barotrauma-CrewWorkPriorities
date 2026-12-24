// 2.22.1 P2 (player requests): the calls whose shape is not the game's own or drifts between LuaCs builds. The English item
// name (TextManager's English packs), the private server message (server build only), MoonSharp's DynValue.True (a Lua true
// swallows a chat line; the C# bool does not) and LuaCs's networking receive for the client's "cwp.fabsel" message.
using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The player requests' compatibility calls (2.22.1 P2): looked up once, recorded in the binding report.</summary>
    internal static partial class Compat
    {
        /// <summary>The network id of the client's selected-recipe message (the client Lua block sends it).</summary>
        public const string FabSelId = "cwp.fabsel";

        /// <summary>English names by prefab identifier (lower case), built on first use (the English text packs are read once).</summary>
        private static readonly Dictionary<Identifier, string> englishNames = new Dictionary<Identifier, string>();
        /// <summary>The English packs were read.</summary>
        private static bool englishRead;
        /// <summary>MoonSharp's DynValue.True (null: not found; then a "Name;" line is left to vanilla).</summary>
        private static object luaTrue;
        /// <summary>The lookups for the requests were made (and recorded).</summary>
        private static bool requestsBound;
        /// <summary>The receive for <see cref="FabSelId"/> is registered with LuaCs's networking.</summary>
        public static bool FabSelListening { get; private set; }

        /// <summary>
        /// The prefab's English name ("Steel Bar"), from the English text packs as vanilla names it (EntityName.&lt;nameidentifier
        /// or identifier&gt;, else the fallback name identifier); "" when there is none. Each pack is loaded quietly first
        /// (TextPack.Texts prints a line when read unloaded).
        /// </summary>
        public static string EnglishName(ItemPrefab prefab)
        {
            if (prefab == null) { return ""; }
            if (!englishRead) { ReadEnglish(); }
            var name = prefab.ConfigElement?.GetAttributeIdentifier("nameidentifier", Identifier.Empty) ?? Identifier.Empty;
            string fallback = prefab.ConfigElement?.GetAttributeString("fallbacknameidentifier", "") ?? "";
            return English(name.IsEmpty ? prefab.Identifier : name) ?? (fallback.Length > 0 ? English(fallback.ToIdentifier()) : null) ?? "";
        }

        /// <summary>
        /// A private message to one player (the parse and match errors, the help, the status, a question): a server message to his
        /// client; in single player (2.25.1), where there is none, a line in his chat box. False when it can't be shown.
        /// </summary>
        public static bool DirectMessage(Client client, string text)
        {
            if (string.IsNullOrEmpty(text)) { return false; }
#if SERVER
            try
            {
                if (client == null || GameMain.Server == null) { return false; }
                GameMain.Server.SendDirectChatMessage(PhraseBook.Said(text, Languages.OfClient?.Invoke(client)), client, ChatMessageType.Server);
                return true;
            }
            catch (Exception e)
            {
                ModLog.Error("Compat.DirectMessage", e);
                return false;
            }
#else
            if (GameMain.NetworkMember != null || GameMain.GameSession?.CrewManager?.ChatBox == null) { return false; }
            // After this frame: the line it answers is on its way into the chat box.
            CoroutineManager.Invoke(() =>
            {
                try { GameMain.GameSession?.CrewManager?.AddSinglePlayerChatMessage("", PhraseBook.Said(text), ChatMessageType.Server, null); }
                catch (Exception e) { ModLog.Error("Compat.DirectMessage", e); }
            });
            return true;
#endif
        }

        /// <summary>
        /// 2.25.2: what <paramref name="speaker"/> says for one player's ears: his client alone gets it, in his language, under
        /// the bot's name as vanilla sends a bot's line. False: there is nobody to send it to alone (single player), so it is
        /// simply said.
        /// </summary>
        public static bool Voice(Character speaker, Character player, string text)
        {
#if SERVER
            try
            {
                var client = ClientOf(player);
                if (client == null || speaker == null || GameMain.Server == null) { return false; }
                var type = ChatMessage.CanUseRadio(speaker) ? ChatMessageType.Radio : ChatMessageType.Default;
                GameMain.Server.SendDirectChatMessage(ChatMessage.Create(speaker.Name, PhraseBook.Said(text, Languages.OfClient?.Invoke(client)), type, speaker), client);
                return true;
            }
            catch (Exception e) { ModLog.Error("Compat.Voice", e); }
#endif
            return false;
        }

        /// <summary>The client playing this character (null: a bot, single player, or not the server build). 2.23.0 K5.</summary>
        public static Client ClientOf(Character c)
        {
#if SERVER
            if (c == null || GameMain.Server == null) { return null; }
            foreach (var client in GameMain.Server.ConnectedClients) { if (client.Character == c) { return client; } }
#endif
            return null;
        }

        /// <summary>The player's client left (the character stays behind); only the server build knows (a client: false).</summary>
        public static bool Disconnected(Character c)
        {
#if SERVER
            return c != null && c.ClientDisconnected;
#else
            return false;
#endif
        }

        /// <summary>The character the client of this name plays now (null: no such client, single player, or not the server build). 2.25.1.</summary>
        public static Character CharacterOf(string clientName)
        {
#if SERVER
            if (clientName == null || GameMain.Server == null) { return null; }
            foreach (var client in GameMain.Server.ConnectedClients) { if (client.Name == clientName) { return client.Character; } }
#endif
            return null;
        }

        /// <summary>Seconds without any input from the player's client (0: a bot, single player, the host, or not the server build). 2.25.1.</summary>
        public static float IdleFor(Character c)
        {
#if SERVER
            return ClientOf(c)?.KickAFKTimer ?? 0f;
#else
            return 0f;
#endif
        }

        /// <summary>
        /// What the chatMessage hook returns to swallow a line: MoonSharp's DynValue.True (LuaCs suppresses the message only
        /// for a Lua boolean true); null when MoonSharp isn't found, which leaves the line to vanilla.
        /// </summary>
        public static object LuaTrue
        {
            get
            {
                BindRequests();
                return luaTrue;
            }
        }

        /// <summary>
        /// Registers the server's receive for the client's selected-recipe message (once per round: LuaCs replaces an id's
        /// receiver, so registering again is harmless). The handler gets the sender and the message's one string. Server only.
        /// </summary>
        public static void ListenFabSel(Action<Client, string> handler)
        {
            BindRequests();
            if (handler == null || GameMain.NetworkMember == null || !GameMain.NetworkMember.IsServer) { return; }
            try
            {
                var networking = LuaCsSetup.Instance?.GetType().GetProperty("Networking")?.GetValue(LuaCsSetup.Instance);
                if (networking == null) { return; }
                foreach (var m in networking.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public).Where(m => m.Name == "Receive"))
                {
                    var p = m.GetParameters();
                    if (p.Length != 2 || p[0].ParameterType != typeof(string) || !typeof(Delegate).IsAssignableFrom(p[1].ParameterType)) { continue; }
                    var invoke = p[1].ParameterType.GetMethod("Invoke")?.GetParameters();
                    if (invoke == null || invoke.Length != 2 || invoke[0].ParameterType != typeof(IReadMessage) || invoke[1].ParameterType != typeof(Client)) { continue; }
                    fabSel = handler;
                    var target = typeof(Compat).GetMethod(nameof(OnFabSel), BindingFlags.Static | BindingFlags.NonPublic);
                    m.Invoke(networking, new object[] { FabSelId, Delegate.CreateDelegate(p[1].ParameterType, target) });
                    FabSelListening = true;
                    return;
                }
            }
            catch (Exception e) { ModLog.Error("Compat.ListenFabSel", e); }
        }

        /// <summary>The handler of the client's selected-recipe message.</summary>
        private static Action<Client, string> fabSel;

        /// <summary>LuaCs's receive callback: reads the one string and hands it on (a malformed message is ignored).</summary>
        private static void OnFabSel(IReadMessage message, Client client)
        {
            string text;
            try { text = message.ReadString(); }
            catch (Exception) { return; }
            try { fabSel?.Invoke(client, text ?? ""); }
            catch (Exception e) { ModLog.Error("PlayerRequests.FabSel", e); }
        }

        /// <summary>Looks up MoonSharp's DynValue.True and records the request bindings, once per load.</summary>
        private static void BindRequests()
        {
            if (requestsBound) { return; }
            requestsBound = true;
            try
            {
                var dyn = Type.GetType("MoonSharp.Interpreter.DynValue, MoonSharp.Interpreter") ??
                    AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("MoonSharp.Interpreter.DynValue")).FirstOrDefault(t => t != null);
                luaTrue = dyn?.GetField("True", BindingFlags.Static | BindingFlags.Public)?.GetValue(null) ??
                    dyn?.GetProperty("True", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
            }
            catch (Exception e) { ModLog.Error("Compat.LuaTrue", e); }
            Bindings.Record("MoonSharp DynValue.True", BindingKind.Reflection, "玩家要求（「名字; 拿 鋼」吞掉）", luaTrue != null,
                luaTrue != null ? null : "（找不到）→ 停用：「名字; 指令」那一行不吞掉（原版會說找不到玩家，要求照樣受理）");
            bool networking = LuaCsSetup.Instance?.GetType().GetProperty("Networking") != null;
            Bindings.Record("LuaCs Networking.Receive(string, NetMessageReceived)", BindingKind.Reflection, "玩家要求（加工台自動送料）", networking,
                networking ? null : "（找不到）→ 停用：客戶端回報的配方（!缺 <產品> 照樣可用）");
        }

        /// <summary>Loads the English text packs once, quietly.</summary>
        private static void ReadEnglish()
        {
            englishRead = true;
            try
            {
                if (!TextManager.TextPacks.TryGetValue(TextManager.DefaultLanguage, out var packs)) { return; }
                foreach (var pack in packs) { pack.VerifyLoaded(); }
            }
            catch (Exception e) { ModLog.Error("Compat.EnglishName", e); }
        }

        /// <summary>The English text of "entityname.&lt;id&gt;" (null: none), cached.</summary>
        private static string English(Identifier id)
        {
            if (id.IsEmpty) { return null; }
            if (englishNames.TryGetValue(id, out string known)) { return known.Length > 0 ? known : null; }
            string found = "";
            try
            {
                if (TextManager.TextPacks.TryGetValue(TextManager.DefaultLanguage, out var packs))
                {
                    var tag = ("entityname." + id.Value).ToIdentifier();
                    foreach (var pack in packs)
                    {
                        // The game unloads them when its language changes in play; Texts of an unloaded one prints a line each.
                        pack.VerifyLoaded();
                        if (pack.Texts.TryGetValue(tag, out var texts) && texts.Length > 0 && !string.IsNullOrEmpty(texts[0].String)) { found = texts[0].String; }
                    }
                }
            }
            catch (Exception e) { ModLog.Error("Compat.EnglishName", e); }
            englishNames[id] = found;
            return found.Length > 0 ? found : null;
        }
    }
}
