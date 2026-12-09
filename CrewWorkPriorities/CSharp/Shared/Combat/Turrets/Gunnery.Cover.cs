using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What the fields of fire (<see cref="FieldsOfFire"/>) read from the gunnery: the turrets, who is at each, who could go.</summary>
    internal static partial class Gunnery
    {
        /// <summary>Our main sub's turrets that have a controller, as of the last scan (refreshed every 2 s while the gunnery runs).</summary>
        internal static IReadOnlyList<Gun> Guns => guns;

        /// <summary>For the roster's smoke check (2.21.0): a player at the turret's controls as 2.20.7 read it (not a bot: !IsBot), without PlayerWatch.</summary>
        internal static bool PlayerAtLegacy(Gun g) => g?.Controller?.Item != null &&
            Character.CharacterList.Any(c => !c.IsDead && !c.IsBot && c.IsAnySelectedItem(g.Controller.Item));

        /// <summary>Who sits at its controls right now, conscious (a player or a bot); null: nobody.</summary>
        internal static Character Seated(Gun g)
        {
            var controls = g?.Controller?.Item;
            if (controls == null || controls.Removed) { return null; }
            return Character.CharacterList.FirstOrDefault(c => !c.Removed && !c.IsDead && !c.IsIncapacitated && c.IsOnPlayerTeam && c.IsAnySelectedItem(controls));
        }

        /// <summary>
        /// Someone has it as their job and is on the way: a gunner whose task it is, an ordered bot, a battle station (2.21.0:
        /// not one the board parked, whose gunner was called away).
        /// </summary>
        internal static bool Coming(Gun g) => g != null && (g.Gunner != null || g.Busy || posts.Values.Any(p => p.Gun == g && !(GunOn && Parked(p.Lease))));

        /// <summary>
        /// The battle stations would send someone to it if cover were asked for now: posts on and not all taken, the turret
        /// in order, free and not given up on, and a managed bot aboard without orders and not fighting a fire.
        /// </summary>
        internal static bool CanMan(Gun g, double now)
        {
            if (g?.Item == null || Settings.CombatGunners <= 0 || posts.Count >= Settings.CombatGunners) { return false; }
            if (g.Item.Removed || g.Item.Condition <= 0f || TurretAmmo.IsDry(g.Item) || Taken(g, null)) { return false; }
            if (failed.TryGetValue(g.Item, out double until) && now < until) { return false; }
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return false; }
            // 2.21.0 with the Gun kind on: the planner's own test (C-F5: cover counted bots the posts would never send).
            if (GunOn)
            {
                var crew = PostCrew();
                bool medics = MedicMayMan(crew.Count(c => !WorldState.IsCaregiver(c)), SeriousPatient());
                return crew.Any(c => !posts.ContainsKey(c) && (medics || !WorldState.IsCaregiver(c)) && BoardFree(c, "Gunnery.CanMan"));
            }
            return Character.CharacterList.Any(c => !posts.ContainsKey(c) && Config.IsManagedBot(c) && WorldState.IsAvailable(c) && HomeScope.IsAtHome(c) &&
                !FireFighting.IsAssigned(c) && ManagerOf(c) is AIObjectiveManager m && !Escort.HasActiveOrders(m));
        }
    }
}
