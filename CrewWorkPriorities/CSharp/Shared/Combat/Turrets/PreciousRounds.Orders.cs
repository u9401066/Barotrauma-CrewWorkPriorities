using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Security directs the next refill of a gun that can engage the threat. No player decision or extra lease.</summary>
    internal static partial class PreciousRounds
    {
        /// <summary>Refresh once per survey. A shared loader serves any of its guns. A stale bearing alone never counts.</summary>
        internal static void Survey(List<Gunnery.Gun> guns)
        {
            var covered = Mine.covered;
            covered.Clear();
            if (!On || !Worth) { return; }
            bool vessel = IncidentBook.Open(IncidentKind.EnemyVessel);
            foreach (var gun in guns)
            {
                if (!Bearing(gun) && !(vessel && TurretFirst.Reaches(gun.Turret))) { continue; }
                foreach (var loader in TurretAmmo.Loaders(gun.Item)) { covered[loader.Item] = gun; }
            }
        }

        private static bool Bearing(Gunnery.Gun gun) => Gunnery.BossActive && gun.AmmoThreat != null &&
            !gun.AmmoThreat.Removed && !gun.AmmoThreat.IsDead &&
            (gun.Gunner == null || gun.Turret.currentTarget is not Character target || target == gun.AmmoThreat);

        /// <summary>A delayed instruction is specific to the requesting gun and this contact, even on a shared loader.</summary>
        internal static Entity Contact(ItemContainer loader, Item turret)
        {
            if (!On || !Mine.covered.TryGetValue(loader.Item, out var gun) || gun.Item != turret) { return null; }
            if (Bearing(gun)) { return gun.AmmoThreat; }
            return IncidentBook.Open(IncidentKind.EnemyVessel) ? TurretFirst.Target(gun.Turret) : null;
        }

        /// <summary>Prefer the officer on the gun. A runner must hear the order. Nobody leaves a post to give it.</summary>
        internal static Character OfficerFor(Character gunner, Character runner, IReadOnlyList<Character> crew)
        {
            Character best = null;
            for (int i = 0; i < crew.Count; i++)
            {
                var c = crew[i];
                if (!CombatRoles.OfficerOnWatch(c) || !Speech.CanSpeak(c) ||
                    (runner != null && runner != c && !Speech.HandoffHears(c, runner))) { continue; }
                if (c == gunner) { return c; }
                if (best == null || c.ID < best.ID) { best = c; }
            }
            return best;
        }

        /// <summary>Missing or unreachable security leaves the ordinary loading rule in charge, including dry-gun relief.</summary>
        private static Character Order(ItemContainer loader, Character runner = null) =>
            loader?.Item != null && On && Worth && Mine.covered.TryGetValue(loader.Item, out var gun)
                ? OfficerFor(gun.Gunner, runner, Roster.Bots) : null;

        /// <summary>The stock list may be a few seconds old. Never promise or prefer an inaccessible or reserved spare.</summary>
        private static bool Available(ItemContainer loader, Item item, Character runner) =>
            TurretAmmo.IsSpare(item, loader.ContainableItemIdentifiers) && item.ConditionPercentage >= Gunnery.Settings.LowAmmo &&
            AmmoStock.Fetchable(item, runner) && (runner == null || item.HasAccess(runner));

        /// <summary>At a grant recheck the actual runner's access, not just the cached count of boxes aboard.</summary>
        internal static Character Calls(ItemContainer loader, Character runner = null)
        {
            var officer = Order(loader, runner);
            return officer != null && HasBetter(loader, runner) ? officer : null;
        }

        internal static bool HasBetter(ItemContainer loader, Character runner)
        {
            foreach (var item in StockOf(loader).Good)
            {
                if (Available(loader, item, runner) && Judge(loader, item.Prefab).Better)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The hand-off is real only after the runner picked up a suitable box. This never asserts that the gun was loaded.</summary>
        internal static bool CarryingGood(Character bot, ItemContainer loader, Item item) =>
            On && item != null && !item.Removed && item.IsOwnedBy(bot) && item.ConditionPercentage >= Gunnery.Settings.LowAmmo &&
            item.HasIdentifierOrTags(loader.ContainableItemIdentifiers) && Judge(loader, item.Prefab).Better;

        internal static (int Total, int Wrong) Reports => (Mine.GoodReports, Mine.BadReports);

        /// <summary>Independent observation for the round check, made only when a report actually went out.</summary>
        internal static void Reported(Character bot, Item box, float minimum)
        {
            Mine.GoodReports++;
            if (box.Removed || box.GetRootInventoryOwner() != bot || box.ConditionPercentage < minimum) { Mine.BadReports++; }
        }
    }
}
