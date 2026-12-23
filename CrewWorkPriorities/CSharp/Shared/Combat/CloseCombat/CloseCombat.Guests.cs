using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The line of fire of an armed guest (B1, 2.26.0; &lt;CloseCombat guests&gt;). An escort mission's own guard fights with
    /// vanilla's check: one thin ray to the enemy's centre, then the trigger held down. On 12-23 one put a crossbow bolt into the
    /// player's arm in the second four of our own bots held their fire for him. A guest is asked one thing only: is one of ours in
    /// the line, or in the blast. No bursts, no shooter's or melee slots, no least chance to hit: he isn't ours to train, and a
    /// blocked aim makes vanilla move him as it does our bots.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>A passenger at home who fights by himself.</summary>
        private static bool IsGuest(Character c) => Settings.Guests && c.IsBot && Passengers.IsPassenger(c) && HomeScope.IsAtHome(c);

        /// <summary>Whether the guest's UseWeapon may run now (from <see cref="MayUse"/>; anyone else who isn't ours: vanilla).</summary>
        private static bool GuestMayFire(AIObjectiveCombat fight, Character guest, Character enemy, Item weapon)
        {
            if (!Active || fight.WeaponComponent is not RangedWeapon gun || !IsGuest(guest)) { return true; }
            double now = GameClock.Now;
            var blocker = LaneVerdict(guest, enemy, weapon, gun, now, out string reason, out bool duck, out bool cached);
            firingFromMemo = cached;
            if (blocker == null)
            {
                blocked.Remove(guest);
                return true;
            }
            HoldAim(fight, guest, now);
            Hold(guest, blocker, enemy, "開火", reason, duck, now);
            return false;
        }

        /// <summary>
        /// A round about to leave a guest's gun (from <see cref="RangedUsePrefix"/>). Checked this frame: tested again only when the answer was a
        /// kept one. From the held key, a frame after the check: tested, while he has a fight with this gun.
        /// </summary>
        private static bool GuestRound(Character guest, RangedWeapon gun, bool checkedNow, ref bool result)
        {
            if (checkedNow)
            {
                if (!StaleClear(guest, firingEnemy, gun)) { return true; }
                guest.ClearInput(InputType.Shoot);
                result = false;
                return false;
            }
            var fight = FightWith(guest, gun.Item);
            string why = fight == null ? null : InTheWay(guest, fight.Enemy, gun);
            return why == null || Withhold(guest, gun.Item, why, ref result);
        }
    }
}
