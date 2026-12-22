// 2.24.0 (L1): who reads which language on a server. In order: what the player chose, else his game's language, which his
// client sends when it joins (vanilla's own: NetworkConnection.Language from the auth packet, Client.Language; the host's from
// the server's config; Ref R25). A client with CWP tells its player's choice on joining (cwp.lang, App/Settings/LanguageClient);
// a player without CWP's client part types !lang in the chat. Choices are kept per account in
// ModConfigs/CrewWorkPriorities/player-languages.txt, so a player types it once; what a client tells wins over it.
using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The language of each connected player (2.24.0), and the chat command !lang.</summary>
    internal static class PlayerLanguages
    {
        /// <summary>&lt;Speech perplayer&gt;: every player reads the crew in his own language (false: all in the server's, as in 2.23.0).</summary>
        public static bool PerPlayer = true;

        /// <summary>The chosen languages by account; null: the file wasn't read yet.</summary>
        private static Dictionary<string, string> chosen;
        /// <summary>The clients that told us their choice themselves: they have CWP and are told when the chat changes it.</summary>
        private static readonly HashSet<Client> withCwp = new HashSet<Client>();
        /// <summary>The languages already read for someone (<see cref="PhraseTexts.Warm"/>).</summary>
        private static readonly HashSet<string> warmed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The commands every player can type; each language's own is in Texts/Languages.xml.</summary>
        private static readonly string[] commands = { "language", "lang" };

        private static string FilePath => HostFiles.Path("player-languages.txt");

        /// <summary>The language a player reads; the one the lines are made in for nobody, or with perplayer off.</summary>
        internal static string Of(Client client)
        {
            if (client == null || !PerPlayer) { return Languages.Speech; }
            if (Chosen.TryGetValue(AccountOf(client), out string name) && Languages.IsOffered(name)) { return name; }
            string game = client.Language.Value.Value;
            return string.IsNullOrEmpty(game) || client.Language == LanguageIdentifier.None ? Languages.Speech : game;
        }

        /// <summary>A connected player reads another language than the lines are made in.</summary>
        internal static bool Others()
        {
            if (GameMain.NetworkMember == null || !GameMain.NetworkMember.IsServer) { return false; }
            bool any = false;
            foreach (var client in GameMain.NetworkMember.ConnectedClients)
            {
                string language = Of(client);
                if (string.Equals(language, Languages.Speech, StringComparison.OrdinalIgnoreCase)) { continue; }
                any = true;
                // Its texts are read when he joins, not in the middle of the first line said to him.
                if (warmed.Add(language)) { PhraseTexts.Warm(language); }
            }
            return any;
        }

        /// <summary>Round start: the looked-up texts were dropped (Lines.Forget), so they are read again before anyone speaks.</summary>
        internal static void Forget() => warmed.Clear();

        /// <summary>A client with CWP said which language its player chose ("auto": his game's).</summary>
        internal static void FromClient(Client client, string word)
        {
            withCwp.RemoveWhere(c => GameMain.NetworkMember?.ConnectedClients.Contains(c) != true);
            withCwp.Add(client);
            Set(client, word);
        }

        /// <summary>
        /// A player's choice is kept; the host's rules F3 and the log file on this machine too (Languages.Choose: on a listen
        /// server his client has written the same file). Single player has no client: the choice of this machine is all. False: no
        /// language is called that.
        /// </summary>
        private static bool Set(Client client, string word)
        {
            string name = Languages.Parse(word);
            if (name == null) { return false; }
            if (client == null)
            {
                Languages.Choose(name);
                warmed.Clear();
                return true;
            }
            string account = AccountOf(client);
            Chosen.TryGetValue(account, out string before);
            if (name == Languages.Auto) { Chosen.Remove(account); }
            else { Chosen[account] = name; }
            if (SettingsAccess.IsOwner(client)) { Languages.Choose(name); }
            if ((before ?? Languages.Auto) == name) { return true; }
            Save();
            Languages.Changed();
            warmed.Clear();
            return true;
        }

        /// <summary>
        /// The chat's "!lang 日本語", "!語言 英文", "!lang auto"; alone it says the choice and what there is. The answer is private
        /// and in the new language; the line itself is swallowed. Null: another line, left alone. Without <paramref name="sender"/>:
        /// single player.
        /// </summary>
        internal static object Chat(string text, Client sender)
        {
            try
            {
                if ((sender == null && GameMain.NetworkMember != null) || !Config.IsAuthority || !Config.Enabled || !IsCommand(text, out string word)) { return null; }
                bool ask = word.Length == 0, known = !ask && Set(sender, word);
#if SERVER
                // His window follows: his client knows only what was chosen there.
                if (known && withCwp.Contains(sender)) { Compat.SendLanguage(sender, Languages.Parse(word)); }
#endif
                string name = Languages.NativeName(Of(sender)) ?? Of(sender);
                Compat.DirectMessage(sender,
                    ask ? Lines.Get("lang.now", "船員現在用 [name] 跟你說話。要換就打 !lang 加上語言：[list]，或 !lang auto（跟你的遊戲一樣）。", ("name", name), ("list", Names()))
                    : known ? Lines.Get("lang.set", "好，之後用 [name] 跟你說。", ("name", name))
                    : Lines.Get("lang.unknown", "沒有「[word]」這個語言。可以用：[list]、auto。", ("word", word), ("list", Names())));
                return Compat.LuaTrue;
            }
            catch (Exception e)
            {
                ModLog.Error("PlayerLanguages.Chat", e);
                return null;
            }
        }

        /// <summary>The help's line about !lang.</summary>
        internal static string HelpText() => Lines.Get("lang.help", "換語言：!lang English（或 !語言 英文）、!lang auto。");

        /// <summary>The offered languages by their own names.</summary>
        private static string Names() => string.Join(", ", Languages.Offered.Select(e => e.Native));

        /// <summary>A line that is the command, and the word after it ("" when alone). Full-width letters and marks count too.</summary>
        private static bool IsCommand(string text, out string word)
        {
            word = "";
            string line = ChatGrammar.FoldWidth(text ?? "").Trim();
            if (line.Length < 2 || line[0] != '!') { return false; }
            line = line.Substring(1).TrimStart();
            foreach (var command in commands.Concat(Languages.All.Select(e => e.Command).Where(c => c.Length > 0)))
            {
                if (!line.StartsWith(command, StringComparison.OrdinalIgnoreCase)) { continue; }
                string rest = line.Substring(command.Length);
                // "!languages" is another word; a Chinese command needs no space after it.
                if (rest.Length > 0 && !char.IsWhiteSpace(rest[0]) && !Phrase.IsCjk(command[0])) { continue; }
                word = rest.Trim();
                return true;
            }
            return false;
        }

        /// <summary>What a player is remembered by: his account, else (a server without accounts) his name.</summary>
        private static string AccountOf(Client client) =>
            client.AccountId.TryUnwrap(out var id) ? id.StringRepresentation : "name:" + client.Name;

        /// <summary>The choices, read on the first question ("account=language" a line).</summary>
        private static Dictionary<string, string> Chosen
        {
            get
            {
                if (chosen != null) { return chosen; }
                chosen = new Dictionary<string, string>(StringComparer.Ordinal);
                try
                {
                    if (!File.Exists(FilePath)) { return chosen; }
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        int at = line.LastIndexOf('=');
                        if (at > 0) { chosen[line.Substring(0, at)] = line.Substring(at + 1).Trim(); }
                    }
                }
                catch (Exception e) { ModLog.Error("PlayerLanguages.Read", e); }
                return chosen;
            }
        }

        /// <summary>Writes the choices; a disk that refuses costs them at the next start, nothing now.</summary>
        private static void Save()
        {
            try
            {
                UserSettingsFile.WriteText(FilePath, string.Join("\n", Chosen.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value)));
            }
            catch (Exception e) { ModLog.Error("PlayerLanguages.Save", e); }
        }
    }
}
