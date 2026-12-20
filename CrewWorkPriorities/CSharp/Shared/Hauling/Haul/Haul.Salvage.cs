// 2.22.7 (K3, SPEC-2.22.7 §3.9 "Jobs", S2, §4.3; the signature is C0's, frozen): the salvage haul. WreckSalvage's site jobs call
// it for a wet or outside route, a heavy suit or more than one item; the dry single small item keeps AIObjectiveStockMove.
// The haul running for a bot is also what Haul.Of answers when the bot has no haul order (Escort.KeepsOut's FindSafety
// exemption out there, Stranded's "on a trip", Lending's "busy hauling" read it).
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K3): the salvage haul, an explicit list carried across water.</summary>
    internal static partial class Haul
    {
        /// <summary>
        /// 2.22.7 review (salvage-1): a worn suit's tank (percent) a salvager needs to set out from aboard; below it the board
        /// job is blocked and a haul still aboard ends (APPROX A-7.17: half a tank covers a site within the salvage range and back; Ref R98).
        /// </summary>
        internal const float SalvageAirLeave = 50f;
        /// <summary>Out of our subs, below this (percent) the salvager stops fetching and heads home with what it carries.</summary>
        internal const float SalvageAirTurn = 30f;
        /// <summary>
        /// 2.22.8 (K4): the tank a salvager swaps in before it sets out when its worn one is under SalvageAirLeave (percent;
        /// APPROX A-8.15: a fresh-enough tank for the site and back with margin, above the leave mark so it is not swapped twice).
        /// </summary>
        internal const float SalvageTankFull = 80f;

        /// <summary>The salvage haul each bot runs (the latest; a finished or dropped one no longer counts).</summary>
        private static readonly Dictionary<Character, AIObjectiveHaul> salvaging = new Dictionary<Character, AIObjectiveHaul>();

        /// <summary>
        /// The salvage haul (§3.9 S2): an AIObjectiveHaul with exactly <paramref name="items"/> (no same-kind expansion) that suits
        /// up, carries across water and stows at <paramref name="home"/> once inside and dry; null when it can't (the caller keeps
        /// AIObjectiveStockMove). The caller adds it to the bot's objectives (as a registered trip).
        /// </summary>
        internal static AIObjective ForSalvage(Character bot, IReadOnlyList<Item> items, ItemContainer home)
        {
            if (bot?.AIController is not HumanAIController ai || items == null || items.Count == 0 || home == null) { return null; }
            var haul = new AIObjectiveHaul(bot, ai.ObjectiveManager, 1f);
            if (!haul.Salvage(items, home, WreckSalvage.TripPriority)) { return null; }
            salvaging[bot] = haul;
            return haul;
        }

        /// <summary>The bot's salvage haul still in its objectives and going on (null: none).</summary>
        internal static AIObjectiveHaul SalvageOf(Character bot)
        {
            if (bot == null || salvaging.Count == 0 || !salvaging.TryGetValue(bot, out var haul)) { return null; }
            if (haul.IsCompleted || haul.Abandon || (bot.AIController as HumanAIController)?.ObjectiveManager?.Objectives.Contains(haul) != true)
            {
                salvaging.Remove(bot);
                return null;
            }
            return haul;
        }
    }
}
