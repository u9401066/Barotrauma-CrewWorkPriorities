using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The gunnery settings.</summary>
    internal static partial class Gunnery
    {
        /// <summary>&lt;Gunnery&gt;: the watch, battle stations, gunner swaps, the ammo runner, sweeping and holding fire.</summary>
        internal static class Settings
        {
            /// <summary>Keep one bot at a turret while under way (not docked, not at an outpost).</summary>
            public static bool Watch = true;
            public static float WatchPriority = 50f;
            /// <summary>Seconds of one watch shift before the next on the roster takes over (0 = no rotation: one watcher until called away).</summary>
            public static float Shift = 480f;
            /// <summary>In combat, move better gunners to more threatened turrets close by.</summary>
            public static bool Swap = true;
            public static float SwapRange = 800f;
            public static float SwapSkill = 10f;
            public static float SwapHold = 15f;
            /// <summary>Battle stations: up to this many bots are kept at turrets facing hostiles in combat (0 = off).</summary>
            public static int CombatGunners = 6;
            public static float CombatPriority = 59.2f;
            /// <summary>Share of the crew kept back for damage control and first aid (in a crisis: CrisisShare).</summary>
            public static float RepairShare = 0.4f;
            public static float CrisisShare = 0.6f;
            /// <summary>In combat a free crewmate brings ammo to a manned turret running low.</summary>
            public static bool AmmoRunner = true;
            /// <summary>An ammo box (or shell) below this condition % counts as spent and is swapped in combat.</summary>
            public static float LowAmmo = 25f;
            /// <summary>Bot gunners fire at a destructible rock in the way (vanilla); off: they hold fire and save the ammo.</summary>
            public static bool ShootRocks;
            /// <summary>A bot at a periscope with nothing to aim at sweeps the turret across its arc and sees far along the barrel.</summary>
            public static bool Sweep = true;
            /// <summary>Peace, nothing known out there, underway: the watch takes a turret that can aim ahead.</summary>
            public static bool WatchAhead = true;
            /// <summary>At battle stations a bot radios where the hostiles are, and again when more come from another side.</summary>
            public static bool Callouts = true;
            /// <summary>A hostile this strong (combat strength; vitality when it has none) is a boss (0 = off).</summary>
            public static float BossStrength = 800f;
            /// <summary>Battle stations and diving suits once a known boss is this close (pixels; set in metres).</summary>
            public static float BossRange = 9000f;

            public static void Load(SectionReader r)
            {
                Watch = r.Bool("watch", true);
                WatchPriority = r.Priority("watchpriority", 50f);
                Shift = r.Float("shift", 480f, 0f, 7200f);
                Swap = r.Bool("swap", true);
                SwapRange = r.Float("swaprange", 800f, 0f, 5000f);
                SwapSkill = r.Float("swapskill", 10f, 0f, 100f);
                SwapHold = r.Float("hold", 15f, 3f, 120f);
                CombatGunners = r.Int("combatgunners", 6, 0, 20);
                float combatDefault = Math.Min(Config.TopPriority + 0.2f, AIObjectiveManager.LowestOrderPriority - 0.1f);
                CombatPriority = r.Float("combatpriority", combatDefault, 1f, AIObjectiveManager.LowestOrderPriority - 0.1f);
                RepairShare = r.Float("repairshare", 0.4f, 0f, 0.9f);
                CrisisShare = r.Float("crisisshare", 0.6f, 0f, 0.9f);
                AmmoRunner = r.Bool("ammorunner", true);
                LowAmmo = r.Float("lowammo", 25f, 1f, 90f);
                ShootRocks = r.Bool("shootrocks", false);
                Sweep = r.Bool("sweep", true);
                WatchAhead = r.Bool("ahead", true);
                Callouts = r.Bool("callouts", true);
                BossStrength = r.Float("bossstrength", 800f, 0f, 100000f);
                BossRange = r.Float("bossrange", 90f, 20f, 300f) * 100f;
            }
        }
    }
}
