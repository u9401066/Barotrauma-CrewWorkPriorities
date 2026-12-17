// contract 2.22.0 (base commit), filled by P3 invariants. The API of the base commit is kept: P4 (the ascend, HelmWatch) asks
// Since/Who through Actuate; DomainHost calls Refresh once a second before the stages. AtNow and Refreshed are additive.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 玩家碰過 (2.22 design I5): which doors, helms, switches and devices a human player used lately, so CWP never changes
    /// what a player just set (within <see cref="Window"/> seconds) without saying so first. Read-only observation; it never
    /// changes anything itself. Seen once a second from what every human player has selected (the primary and the secondary
    /// item), with no item walk: an item counts as touched when a player had it, or an item linked to it, selected; a helm
    /// also when a player sat at any nav terminal steering the same sub (HelmWatch's AtHelm rule). A door or switch only
    /// pressed, never held selected, is not seen by this polling (2.22.0 writes only the helm).
    /// </summary>
    internal static class PlayerTouch
    {
        /// <summary>Seconds after a player's touch during which CWP leaves the device alone (I5).</summary>
        public const double Window = 10.0;
        /// <summary>Touches kept before removed items are pruned (a round's selections; containers count too).</summary>
        private const int PruneAbove = 1024;

        /// <summary>One touch: when (game seconds) and by whom.</summary>
        private struct Touch
        {
            /// <summary>Game seconds of the refresh that saw it.</summary>
            public double At;
            /// <summary>The player.</summary>
            public Character Who;
        }

        /// <summary>The last touch of each item this round.</summary>
        private static readonly Dictionary<Item, Touch> touched = new Dictionary<Item, Touch>();
        /// <summary>The last time a player sat at a nav terminal steering each sub (any terminal steers the sub's helm).</summary>
        private static readonly Dictionary<Submarine, Touch> steered = new Dictionary<Submarine, Touch>();

        /// <summary>Game seconds of the last refresh (−infinity: none this round).</summary>
        public static double Refreshed { get; private set; } = double.NegativeInfinity;

        /// <summary>Seconds since a human player last used <paramref name="item"/> (+infinity: not this round, or the item is gone).</summary>
        public static double Since(Item item, double now)
        {
            if (!Last(item, out var touch)) { return double.PositiveInfinity; }
            return now > touch.At ? now - touch.At : 0.0;
        }

        /// <summary>The player who last used <paramref name="item"/> (null: nobody this round).</summary>
        public static Character Who(Item item) => Last(item, out var touch) ? touch.Who : null;

        /// <summary>
        /// The human player using <paramref name="item"/> right now (read now, not at the last refresh): it, an item linked to
        /// it, or for a helm any nav terminal steering the same sub, selected as primary or secondary item; null: none. For a
        /// write: <see cref="Actuate.Wrote"/> asks it once per write.
        /// </summary>
        public static Character AtNow(Item item)
        {
            if (item == null || item.Removed) { return null; }
            foreach (var c in Character.CharacterList)
            {
                if (!IsHumanPlayer(c)) { continue; }
                if (Uses(c.SelectedItem, item) || Uses(c.SelectedSecondaryItem, item)) { return c; }
            }
            return null;
        }

        /// <summary>Once a second, from DomainHost before the stages: notes what every human player is using now.</summary>
        internal static void Refresh(double now)
        {
            Refreshed = now;
            foreach (var c in Character.CharacterList)
            {
                if (!IsHumanPlayer(c)) { continue; }
                Note(c.SelectedItem, c, now);
                Note(c.SelectedSecondaryItem, c, now);
            }
            if (touched.Count > PruneAbove) { Prune(); }
        }

        /// <summary>Round start: forgets every touch.</summary>
        internal static void Reset()
        {
            touched.Clear();
            steered.Clear();
            Refreshed = double.NegativeInfinity;
        }

        /// <summary>A human player's living character: the same definition as the board's PlayerWatch.IsHuman (a lower layer can't ask it).</summary>
        private static bool IsHumanPlayer(Character c) => c != null && c.IsPlayer && c.IsHuman && !c.IsDead && !c.Removed;

        /// <summary>A selected item, the items linked to it and, for a nav terminal, the sub it steers are touched now.</summary>
        private static void Note(Item selected, Character who, double now)
        {
            if (selected == null || selected.Removed) { return; }
            var touch = new Touch { At = now, Who = who };
            touched[selected] = touch;
            foreach (var linked in selected.linkedTo)
            {
                if (linked is Item other && !other.Removed) { touched[other] = touch; }
            }
            if (SteeredSub(selected) is Submarine sub) { steered[sub] = touch; }
        }

        /// <summary>The latest touch of the item: its own, one of an item linked to it (either direction of the link), or of its sub's steering.</summary>
        private static bool Last(Item item, out Touch last)
        {
            last = default;
            if (item == null || item.Removed) { return false; }
            bool found = touched.TryGetValue(item, out last);
            foreach (var linked in item.linkedTo)
            {
                if (linked is Item other && touched.TryGetValue(other, out var t) && (!found || t.At > last.At)) { last = t; found = true; }
            }
            if (SteeredSub(item) is Submarine sub && steered.TryGetValue(sub, out var s) && (!found || s.At > last.At)) { last = s; found = true; }
            return found;
        }

        /// <summary>The selected item works <paramref name="item"/>: it is the item, linked to it either way, or a nav terminal steering the same sub.</summary>
        private static bool Uses(Item selected, Item item)
        {
            if (selected == null) { return false; }
            if (selected == item || item.linkedTo.Contains(selected) || selected.linkedTo.Contains(item)) { return true; }
            var sub = SteeredSub(item);
            return sub != null && SteeredSub(selected) == sub;
        }

        /// <summary>The sub a nav terminal steers (its controlled sub, else its own; null: not a nav terminal).</summary>
        private static Submarine SteeredSub(Item item) =>
            item?.GetComponent<Steering>() is Steering steering ? steering.ControlledSub ?? item.Submarine : null;

        /// <summary>Drops the touches of removed items (a long round with many containers opened).</summary>
        private static void Prune()
        {
            var gone = new List<Item>();
            foreach (var item in touched.Keys)
            {
                if (item.Removed) { gone.Add(item); }
            }
            foreach (var item in gone) { touched.Remove(item); }
        }
    }
}
