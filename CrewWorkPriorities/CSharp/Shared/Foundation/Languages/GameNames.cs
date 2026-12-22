using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The game's own names in another language (2.24.0): an item, an affliction, a room, a job or a creature goes into a line
    /// as the server's game writes it; here its tag is found by that name, and the tag's text in the reader's language. The
    /// other language's files are read once, on a background thread (vanilla's own loader would stop the round for them and
    /// print a line per file). Until then, and for a name without a tag or a translation, the name stays as it is: a known
    /// name is never taken for words of a sentence ("有刺鉄線" in a Japanese game is no "有[0]").
    /// </summary>
    internal static partial class GameNames
    {
        /// <summary>The tags that are names.</summary>
        private static readonly string[] kinds =
        {
            "entityname.", "afflictionname.", "roomname.", "jobname.", "character.", "charactername.", "ordername.", "locationname.", "npctitle.", "missionname.",
        };

        /// <summary>The names of a language by tag; null while its files are being read.</summary>
        private static readonly Dictionary<string, Dictionary<string, string>> names = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The tag of each name in the game's own language (null: a mod's name without one), and that language.</summary>
        private static Dictionary<string, string> tags;
        private static string tagsOf;
        private static readonly object gate = new object();

        /// <summary>
        /// The name in a language (else in English); as it is written here without a translation, or while the files are being
        /// read; null: no name at all.
        /// </summary>
        internal static string In(string name, string language)
        {
            lock (gate)
            {
                if (!Tags().TryGetValue(name, out string tag)) { return IsLive(name) ? name : null; }
                if (tag == null || string.Equals(language, tagsOf, StringComparison.OrdinalIgnoreCase)) { return name; }
                Prepare(language);
                return Text(language, tag) ?? Text(Languages.English, tag) ?? name;
            }
        }

        private static string Text(string language, string tag) =>
            names.TryGetValue(language, out var there) && there != null && there.TryGetValue(tag, out string text) ? text : null;

        /// <summary>Starts reading a language's names (and English, the fallback) unless they are here or on their way.</summary>
        internal static void Prepare(string language)
        {
            lock (gate)
            {
                Tags();
                Start(language);
                Start(Languages.English);
            }
        }

        private static void Start(string language)
        {
            if (string.IsNullOrEmpty(language) || names.ContainsKey(language) || string.Equals(language, tagsOf, StringComparison.OrdinalIgnoreCase)) { return; }
            names[language] = null;
            if (!TextManager.TextPacks.TryGetValue(new LanguageIdentifier(language.ToIdentifier()), out var packs)) { return; }
            // The paths are taken here: the background thread touches nothing of the game's.
            var files = packs.Select(p => p?.ContentFile?.Path?.FullPath).Where(p => !string.IsNullOrEmpty(p)).ToList();
            Task.Run(() => Read(language, files));
        }

        /// <summary>Reads the names of the files, in the game's order (the first text of a tag, an override over it).</summary>
        private static void Read(string language, List<string> files)
        {
            var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                try
                {
                    foreach (var x in XDocument.Load(file).Descendants())
                    {
                        string tag = x.Name.LocalName;
                        if (x.HasElements || x.Value.Length == 0 || !IsName(tag)) { continue; }
                        bool over = x.Parent != null && x.Parent.Name.LocalName.Equals("override", StringComparison.OrdinalIgnoreCase);
                        if (over || !found.ContainsKey(tag)) { found[tag] = x.Value; }
                    }
                }
                catch (Exception) { /* a broken file of another mod: its names stay as they are */ }
            }
            lock (gate) { names[language] = found; }
            PhraseTexts.NamesRead();
        }

        private static bool IsName(string tag) => kinds.Any(k => tag.StartsWith(k, StringComparison.OrdinalIgnoreCase));

        /// <summary>The tags by name in the game's language (its packs are loaded: the game shows them).</summary>
        private static Dictionary<string, string> Tags()
        {
            string game = Languages.Game;
            if (tags != null && string.Equals(tagsOf, game, StringComparison.OrdinalIgnoreCase)) { return tags; }
            tags = new Dictionary<string, string>(StringComparer.Ordinal);
            tagsOf = game;
            names.Clear();
            if (!TextManager.TextPacks.TryGetValue(new LanguageIdentifier(game.ToIdentifier()), out var packs)) { return tags; }
            foreach (var pack in packs)
            {
                pack.VerifyLoaded();
                foreach (var pair in pack.Texts)
                {
                    if (!IsName(pair.Key.Value)) { continue; }
                    foreach (var t in pair.Value) { Add(t.String, pair.Key.Value); }
                }
            }
            // Mods that write their names into the item itself.
            foreach (var item in ItemPrefab.Prefabs) { Add(item.Name?.Value, null); }
            foreach (var affliction in AfflictionPrefab.Prefabs) { Add(affliction.Name?.Value, null); }
            Sort();
            return tags;
        }
    }
}
