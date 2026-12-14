using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>How many may fight one enemy hand to hand (2.21.3: one more for a melee assist from the far side, IA3).</summary>
    internal static partial class CloseCombat
    {
        /// <summary>
        /// Bots holding a slot plus players already wrapped up with the enemy (they are in melee whatever they hold) fill the
        /// <see cref="Settings.MeleeSlots"/>; a melee assist (<paramref name="assist"/>, 2.21.3) has one slot more.
        /// </summary>
        private static bool SlotTaken(Character bot, Character enemy, double now, bool assist = false)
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
            return others >= Settings.MeleeSlots + (assist ? 1 : 0);
        }

        /// <summary>
        /// Melee fighters on <paramref name="enemy"/> now: bots that swung within the slot's hold and stand within its range,
        /// and players wrapped up with it (M-A3b: never more than <see cref="Settings.MeleeSlots"/> + 1).
        /// </summary>
        internal static int MeleeFighters(Character enemy, double now)
        {
            int n = 0;
            if (slots.TryGetValue(enemy, out var holders))
            {
                n += holders.Count(kv => !kv.Key.Removed && !kv.Key.IsDead && now - kv.Value <= SlotHold &&
                    Vector2.DistanceSquared(kv.Key.WorldPosition, enemy.WorldPosition) <= SlotRange * SlotRange);
            }
            float tangle = TangleRange + Size(enemy);
            foreach (var c in Character.CharacterList)
            {
                if (c.IsBot || c.Removed || c.IsDead || c.IsIncapacitated || !c.IsHuman || !c.OnOurTeam() || c.AnimController == null) { continue; }
                if (Parts(c).Any(p => Vector2.Distance(p.Pos, enemy.WorldPosition) - p.Radius < tangle)) { n++; }
            }
            return n;
        }

        /// <summary>Takes (or renews) a melee slot on the enemy (an assist's too: the slot table doesn't tell them apart).</summary>
        private static void Claim(Character bot, Character enemy, double now, bool assist = false)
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
