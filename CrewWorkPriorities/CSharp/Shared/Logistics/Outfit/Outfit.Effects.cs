using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1: what a worn item does to its wearer (its OnWearing status effects on the character or its limbs). Harmful:
    /// an affliction that isn't a buff (psychosis, internal damage, radiation, NT's wheelchair and body bag), or locked hands:
    /// never worn (unless it needs something put in first, like a heated mask's fuel). Always on: a speed multiplier counts
    /// as speed, healing (ReduceAffliction) and buffs earn points, a blocked view costs a few. Effects under a condition
    /// count less (healing) or not at all (speed).
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>Afflictions a worn item may give without harm (a modded headset's radio marker).</summary>
        private static readonly HashSet<Identifier> HarmlessAfflictions = new HashSet<Identifier> { "radio".ToIdentifier() };
        private static readonly Identifier LockHandsProperty = "lockhands".ToIdentifier(), SpeedProperty = "speedmultiplier".ToIdentifier(),
            BlindProperty = "obstructvision".ToIdentifier(), BlindAmountProperty = "obstructvisionamount".ToIdentifier();
        /// <summary>Targets that mean the wearer.</summary>
        private const StatusEffect.TargetType OnWearer = StatusEffect.TargetType.Character | StatusEffect.TargetType.Limb |
            StatusEffect.TargetType.AllLimbs | StatusEffect.TargetType.LastLimb;

        /// <summary>Reads the item's OnWearing effects (the wearable's own and the item's) into <paramref name="info"/>.</summary>
        private static void ReadEffects(WearInfo info, Item item, Wearable wearable)
        {
            bool blind = false;
            foreach (var lists in new[] { wearable.statusEffectLists, item.statusEffectLists })
            {
                if (lists == null || !lists.TryGetValue(ActionType.OnWearing, out var effects) || effects == null) { continue; }
                foreach (var effect in effects)
                {
                    if (effect == null || (effect.TargetTypes & OnWearer) == 0) { continue; }
                    blind |= ReadEffect(info, effect);
                }
            }
            if (blind) { info.Extra -= 3f; }
        }

        /// <summary>One effect on the wearer; true if it blocks the view.</summary>
        private static bool ReadEffect(WearInfo info, StatusEffect effect)
        {
            // Needs something put in first (fuel, a filter): only then, and the bot never fills it.
            bool plain = effect.requiredItems == null || effect.requiredItems.Count == 0;
            bool always = plain && !effect.HasConditions;
            bool blind = false;
            foreach (var affliction in effect.Afflictions ?? new List<Affliction>())
            {
                if (affliction?.Prefab == null || affliction.Strength <= 0f || HarmlessAfflictions.Contains(affliction.Prefab.Identifier)) { continue; }
                if (affliction.Prefab.IsBuff) { info.Extra += always ? 2f : 0f; }
                else if (plain) { info.Blocked ??= $"穿上會得 {affliction.Prefab.Identifier}"; }
            }
            bool heals = false;
            foreach (var (_, amount) in effect.ReduceAffliction ?? new List<(Identifier, float)>())
            {
                heals |= amount > 0f;
            }
            if (heals) { info.Extra += always ? 6f : 2f; }
            foreach (var (name, value) in effect.PropertyEffects)
            {
                if (name == LockHandsProperty && plain && AsBool(value)) { info.Blocked ??= "會鎖住雙手"; }
                else if (!always) { continue; }
                else if (name == SpeedProperty && AsFloat(value) is float speed)
                {
                    if (speed <= 0.2f) { info.Blocked ??= "穿上幾乎走不動"; }
                    else { info.Walk += speed - 1f; }
                }
                else if (name == BlindProperty && AsBool(value)) { blind = true; }
                else if (name == BlindAmountProperty && AsFloat(value) is float amount && amount > 0f) { blind = true; }
            }
            return blind;
        }

        /// <summary>A property value as a bool (false if it isn't one).</summary>
        private static bool AsBool(object value) => value is bool b ? b : bool.TryParse(value?.ToString(), out bool parsed) && parsed;

        /// <summary>A property value as a number (null if it isn't one).</summary>
        private static float? AsFloat(object value)
        {
            if (value == null || value is bool) { return null; }
            try { return Convert.ToSingle(value, CultureInfo.InvariantCulture); }
            catch (Exception) { return null; }
        }
    }
}
