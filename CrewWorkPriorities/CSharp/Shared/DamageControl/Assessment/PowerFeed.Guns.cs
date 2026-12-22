// 2.25.2 (package F, <CombatFixes fightback>): what keeps a gun that fights back without power. A turret shoots from the batteries and
// supercapacitors wired to it (Ref R17: Turret.HasPowerToShoot, GetDirectlyConnectedBatteries), so the starved-load diagnosis,
// which asks a load's own voltage, doesn't see an empty one. Under fire, once a second, per gun that reaches the attacker and
// can't shoot: its broken capacitor, or the broken link the capacitor hangs on (the diagnosis' own walk), is wanted repaired for
// that gun, at the price of the gun (Weights has none: GunShare, APPROX A-25.22) instead of a worn device's.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The power of the guns under fire.</summary>
    internal static partial class PowerFeed
    {
        /// <summary>What cuts a fighting gun off its power is worth this share of everyone aboard (APPROX A-25.22).</summary>
        internal const float GunShare = 0.5f;

        /// <summary>The broken items a fighting gun hangs on this second.</summary>
        private static readonly HashSet<Item> gunBlockers = new HashSet<Item>();

        /// <summary>A fighting gun has no power because of this item (the dispatch prices its device job by it).</summary>
        internal static bool CutsGun(Item item) => gunBlockers.Count > 0 && gunBlockers.Contains(item);

        /// <summary>Once a second from Dispatch.PublishPowerFeed, before the starved loads' answers.</summary>
        internal static void FeedGuns(double now)
        {
            gunBlockers.Clear();
            if (!Gunnery.Balanced) { return; }
            foreach (var g in Gunnery.Fighting(now))
            {
                if (g.Turret.HasPowerToShoot()) { continue; }
                foreach (var battery in g.Turret.GetDirectlyConnectedBatteries())
                {
                    var blocker = DamageControl.Broken(battery.Item) ? battery.Item : DamageControl.BrokenLinkOf(battery.Item, now);
                    if (blocker == null) { continue; }
                    gunBlockers.Add(blocker);
                    if (!Dispatch.HasDeviceJob(blocker)) { WantRepair(g.Item, blocker, now); }
                }
            }
        }
    }
}
