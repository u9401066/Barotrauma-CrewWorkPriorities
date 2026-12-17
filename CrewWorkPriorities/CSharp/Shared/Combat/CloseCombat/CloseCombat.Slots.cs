using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>How many may fight one enemy hand to hand (2.22.2 M1: the melee assist's extra slot is gone).</summary>
    internal static partial class CloseCombat
    {
        /// <summary>
        /// Bots holding a slot plus players already wrapped up with the enemy (they are in melee whatever they hold) fill the
        /// <see cref="Settings.MeleeSlots"/>.
        /// </summary>
        private static bool SlotTaken(Character bot, Character enemy, double now)
        {
            if (Settings.MeleeSlots <= 0) { return false; }
            int others = 0;
            bool mine = false;
            if (slots.TryGetValue(enemy, out var holders))
            {
                foreach (var kv in holders.ToList())
                {
                    var holder = kv.Key;
                    if (holder.Removed || holder.IsDead || holder.IsIncapacitated || now - kv.Value > SlotHold ||
                        Vector2.DistanceSquared(holder.WorldPosition, enemy.WorldPosition) > SlotRange * SlotRange)
                    {
                        holders.Remove(holder);
                        continue;
                    }
                    if (holder == bot) { mine = true; }
                    else { others++; }
                }
                if (holders.Count == 0) { slots.Remove(enemy); }
            }
            if (mine) { return false; }
            float tangle = TangleRange + Size(enemy);
            foreach (var c in Friends(bot, enemy, enemy.WorldPosition, tangle + MaxLimbRadius * 2f))
            {
                if (c.IsBot || c.IsIncapacitated) { continue; }
                if (Parts(c).Any(p => Vector2.Distance(p.Pos, enemy.WorldPosition) - p.Radius < tangle)) { others++; }
            }
            return others >= Settings.MeleeSlots;
        }

        /// <summary>Takes (or renews) a melee slot on the enemy.</summary>
        private static void Claim(Character bot, Character enemy, double now)
        {
            if (Settings.MeleeSlots <= 0) { return; }
            if (!slots.TryGetValue(enemy, out var holders))
            {
                foreach (var gone in slots.Keys.Where(k => k.Removed || k.IsDead).ToList()) { slots.Remove(gone); }
                slots[enemy] = holders = new Dictionary<Character, double>();
            }
            holders[bot] = now;
        }
    }
}
