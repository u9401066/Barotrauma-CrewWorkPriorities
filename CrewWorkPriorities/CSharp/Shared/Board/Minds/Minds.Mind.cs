// 2.21.0 minds (WP7): one mind per managed bot, its trait and seed, and the strength that acts.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The minds' registry: one mind per managed bot, the trait it reads (never writes), its seed and the strength.</summary>
    internal static partial class Minds
    {
        /// <summary>One managed bot's mind.</summary>
        private sealed class Mind
        {
            /// <summary>The bot.</summary>
            public Character Bot;
            /// <summary>Its numbers (reset with the round).</summary>
            public readonly MindState State = new MindState();
            /// <summary>The trait identifier it uses (lower case; empty: none).</summary>
            public string Trait = "";
            /// <summary>The trait's vector (neutral for an unknown trait).</summary>
            public TraitVector Vector = TraitVector.Neutral;
            /// <summary>The trait is in the table (or the settings).</summary>
            public bool Known;
            /// <summary>Why it is neutral, when it is (no trait, an unknown one).</summary>
            public string Why = "";
            /// <summary>The trait version it was resolved at (settings and overrides bump it).</summary>
            public int Version = -1;
            /// <summary>Vanilla's trait object when the mind was made: the smoke check compares it, the trait is never written.</summary>
            public NPCPersonalityTrait Vanilla;
            /// <summary>Hostiles already appraised (entity ids).</summary>
            public readonly HashSet<int> Seen = new HashSet<int>();
            /// <summary>Crewmates seen down (entity ids; forgotten when they are up again).</summary>
            public readonly HashSet<int> Down = new HashSet<int>();
            /// <summary>Crewmates seen dead (entity ids).</summary>
            public readonly HashSet<int> Dead = new HashSet<int>();
            /// <summary>Game seconds of its last decay step (NaN: none yet).</summary>
            public double LastTick = double.NaN;
            /// <summary>A counter for the line variants (seeded, so a round replays).</summary>
            public int Occasion;
        }

        private static readonly Dictionary<Character, Mind> minds = new Dictionary<Character, Mind>();
        private static readonly HashSet<string> unknownSaid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static int traitVersion;
        private static float strength;
        private static double strengthAt = double.NegativeInfinity;
        private static string strengthLine;
        private static readonly Perf.Slot PerfSlot = Perf.Part("心智（性格）");

        /// <summary>cwp_board minds &lt;0..1&gt;: the round's strength setting instead of &lt;Minds strength&gt; (NaN: the setting).</summary>
        public static float RoundStrength = float.NaN;
        /// <summary>
        /// cwp_board legacy (round-only, set by BoardKinds.Legacy): strength 0 and vanilla's order acknowledgement for the
        /// round, i.e. exactly 2.20.7 (no personal term, no decline, no line in character).
        /// </summary>
        public static bool LegacyRound;
        /// <summary>The smoke check compares with and without the minds: true makes Term 0, Shift neutral and Consider Accept.</summary>
        internal static bool Bypass;
        /// <summary>A boss the crew knows of (connected by the integrator to the gunnery's boss watch; null: none).</summary>
        public static Func<Character> Boss = () => null;

        /// <summary>The strength setting in force: 0 under legacy, the round's override, else &lt;Minds strength&gt;.</summary>
        private static float SettingNow => LegacyRound ? 0f : !float.IsNaN(RoundStrength) ? RoundStrength : Settings.Strength;

        /// <summary>The bot's mind (made on first use; null for anything but a managed bot).</summary>
        private static Mind Of(Character bot)
        {
            if (!Config.IsManagedBot(bot)) { return null; }
            if (!minds.TryGetValue(bot, out var mind))
            {
                mind = new Mind { Bot = bot, Vanilla = bot.Info?.PersonalityTrait };
                mind.State.Seed = SeedOf(bot);
                minds[bot] = mind;
            }
            if (mind.Version != traitVersion) { Resolve(mind); }
            return mind;
        }

        /// <summary>Reads the bot's trait (override, &lt;Character&gt;, vanilla's) and its vector; an unknown trait is said once.</summary>
        private static void Resolve(Mind mind)
        {
            mind.Version = traitVersion;
            string id = (TraitSource.TraitOf(mind.Bot) ?? "").Trim().ToLowerInvariant();
            mind.Trait = id;
            mind.Vector = TraitTable.Of(id, Settings.Traits, out bool known);
            mind.Known = known;
            mind.Why = known ? "" : id.Length == 0 ? "沒有性格特質" : $"不認得的特質 {id}";
            if (!known && id.Length > 0 && unknownSaid.Add(id))
            {
                Journal.Note(Journal.Trait, $"不認得的特質 {id}：用中性值，可在 <Minds> 設定");
            }
        }

        /// <summary>The mind's seed: the level's seed and the bot's name (the round start time without a level), so a round replays.</summary>
        private static int SeedOf(Character bot)
        {
            string level = Level.Loaded?.Seed;
            string basis = string.IsNullOrEmpty(level) ? ((long)WorldState.RoundStart).ToString() : level;
            return ToolBox.StringToInt(basis + (bot.Name ?? ""));
        }

        /// <summary>Recomputes the strength once a second (or now when <paramref name="force"/>); says it when it changes.</summary>
        private static void RefreshStrength(double now, bool force)
        {
            if (!force && now - strengthAt < 1.0 && now >= strengthAt) { return; }
            strengthAt = now;
            if (!Config.Enabled || !Config.IsAuthority)
            {
                strength = 0f;
                return;
            }
            float setting = SettingNow;
            int bots = setting > 0f ? Roster.Hands : 0;
            strength = MindRules.Effective(setting, bots);
            if (setting <= 0f) { return; }
            string line = $"強度 {setting:0.##} × 人少 {MindRules.Few(bots):0.##} = {strength:0.##}（{bots} 個 bot）";
            if (line == strengthLine) { return; }
            strengthLine = line;
            Journal.Note(Journal.Mind, line);
        }

        /// <summary>Players' orders are answered in character: &lt;Minds orders="line"&gt;, a strength above 0, lines on, not legacy.</summary>
        private static bool OrdersInCharacter => Settings.Orders == "line" && SettingNow > 0f && Settings.Lines;

        /// <summary>The trait's line group of a bot ("fearful", "neutral"…).</summary>
        private static string GroupOf(Mind mind) => mind == null ? "neutral" : TraitTable.Group(mind.Trait);

        /// <summary>A room by entity id (null: none or not a room).</summary>
        private static Hull HullById(int id) => id > 0 && id <= ushort.MaxValue ? Entity.FindEntityByID((ushort)id) as Hull : null;

        /// <summary>The same room or one joined to it by a gap.</summary>
        private static bool Near(Hull a, Hull b)
        {
            if (a == null || b == null) { return false; }
            if (a == b) { return true; }
            foreach (var gap in a.ConnectedGaps)
            {
                if (gap.linkedTo.Contains(b)) { return true; }
            }
            return false;
        }

        /// <summary>The bot has a weapon: drawn (held) or anywhere on it.</summary>
        private static bool Armed(Character c, bool drawn)
        {
            if (c == null) { return false; }
            foreach (var item in c.HeldItems)
            {
                if (Weapons.IsWeapon(item)) { return true; }
            }
            if (drawn || c.Inventory == null) { return false; }
            foreach (var item in c.Inventory.AllItems)
            {
                if (Weapons.IsWeapon(item)) { return true; }
            }
            return false;
        }
    }
}
