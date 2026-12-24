using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The mods found on the server, as the last field of a state's header (2.27.0, M20): the counts and what they make possible,
    /// then one entry per mod. The texts about them are the reader's own, by the mod's key.
    /// </summary>
    internal static partial class SettingsWire
    {
        /// <summary>"" when the machine that decides told nothing.</summary>
        private static string ModsText(ModsPage page)
        {
            if (page == null) { return ""; }
            string Join(params string[] fields) => string.Join(Field.ToString(), fields.Select(Head));
            return string.Join(Row.ToString(), page.Found.Select(m => Join(m.Key, m.Name, m.Version, m.Tested, string.Join(",", m.Problems)))
                .Prepend(Join(Int(page.Content), Int(page.Places), Int(page.Programs), Int(page.Looks), string.Join(",", page.Can))));
        }

        /// <summary>The page read back; null when nothing was told. An entry this side can't read is left out.</summary>
        private static ModsPage ModsOf(string text)
        {
            string[] List(string s) => s.Split(',', StringSplitOptions.RemoveEmptyEntries);
            var entries = text.Split(Row).Select(e => e.Split(Field)).ToList();
            var h = entries[0];
            if (h.Length != 5 || !TryInt(h[0], out int content) || !TryInt(h[1], out int places) || !TryInt(h[2], out int programs) || !TryInt(h[3], out int looks)) { return null; }
            var page = new ModsPage { Content = content, Places = places, Programs = programs, Looks = looks, Can = List(h[4]) };
            page.Found.AddRange(entries.Skip(1).Where(f => f.Length == 5)
                .Select(f => new ModLine { Key = f[0], Name = f[1], Version = f[2], Tested = f[3], Problems = List(f[4]) }));
            return page;
        }
    }
}
