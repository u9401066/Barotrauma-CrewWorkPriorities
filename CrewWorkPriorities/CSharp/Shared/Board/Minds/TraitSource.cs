// target: CrewWorkPriorities/CSharp/Shared/Board/Minds/TraitSource.cs
// 2.21.0 minds (WP7). Reads only; never writes the trait.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Where a bot's personality comes from: a round-only override (cwp_board trait, &lt;Minds&gt;&lt;Character&gt;) first,
    /// else vanilla's own trait (CharacterInfo.PersonalityTrait, drawn once from the name and saved with the character).
    /// The trait is only read: assigning Info.PersonalityTrait would change the campaign's save.
    /// </summary>
    internal static class TraitSource
    {
        private static readonly Dictionary<string, string> overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The trait identifier of a character ("fearful", …), empty when it has none or it isn't a human.</summary>
        public static string TraitOf(Character c)
        {
            if (c == null) { return ""; }
            if (c.Name != null && overrides.TryGetValue(c.Name, out string id)) { return id; }
            if (Minds.Settings.Characters.TryGetValue(c.Name ?? "", out id)) { return id; }
            return c.Info?.PersonalityTrait?.Identifier.Value ?? "";
        }

        /// <summary>The trait's name as the game shows it in its language (放鬆, 膽小…), or the identifier.</summary>
        public static string NameOf(Character c)
        {
            string id = TraitOf(c);
            if (string.IsNullOrEmpty(id)) { return ""; }
            var trait = c?.Info?.PersonalityTrait;
            if (trait != null && trait.Identifier.Value.Equals(id, StringComparison.OrdinalIgnoreCase)) { return trait.DisplayName.Value; }
            // An override: the game's word for that trait when the game has it (a trait of the settings only: its id).
            foreach (var t in NPCPersonalityTrait.Traits)
            {
                if (t.Identifier.Value.Equals(id, StringComparison.OrdinalIgnoreCase)) { return t.DisplayName.Value; }
            }
            return id;
        }

        /// <summary>Sets a round-only override by character name (an empty trait removes it).</summary>
        public static void Override(string name, string trait)
        {
            if (string.IsNullOrEmpty(name)) { return; }
            if (string.IsNullOrEmpty(trait)) { overrides.Remove(name); }
            else { overrides[name] = trait; }
        }

        /// <summary>The character has a round-only override (cwp_board trait).</summary>
        public static bool Overridden(Character c) => c?.Name != null && overrides.ContainsKey(c.Name);

        /// <summary>Forgets the round's overrides.</summary>
        public static void Reset() => overrides.Clear();
    }
}
