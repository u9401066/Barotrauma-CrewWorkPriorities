// target: CrewWorkPriorities/CSharp/Shared/Combat/Turrets/TurretReach.cs
// contract 2.21.0 (base commit, revision 2). Owner after fan-out: WP9 farfire (g1).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Far fire (2.21.0, g1): vanilla's turret AI aims and fires only inside Turret.AIRange (35 m) although it picks targets
    /// out to 100 m, and it drops a target beyond AIRange in the same call, so a seated gunner idled while a known hostile
    /// closed in from 40-100 m. Every 2 s a turret is flagged for one hostile (a CWP gunner, a hostile the crew knows,
    /// closing, in the arc, beyond the base range and within the loaded round's reach; never flak); while flagged, AIRange is
    /// raised for each CrewAIOperate call (prefix; captured before each raise, restored in the postfix and in a finalizer),
    /// and beyond the base range the trigger only fires at that flagged hostile with the barrel on it (walls, spires and
    /// target items are never far-fired) and with no crew member in the cone of the round's full travel. AIRange isn't
    /// saved or synced.
    /// </summary>
    internal static partial class TurretReach
    {
        /// <summary>The module (WP9 adds the CrewAIOperate prefix/postfix/finalizer, the &lt;FarFire&gt; section and the reset).</summary>
        internal static Module Register() => new Module("遠距開火")
        {
            Tick = (m, c) => Step(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("FarFire", Settings.Load) },
            // Last: after the ammo runner's wait (First) and the lookout's sweep (Middle); the finalizer restores the range
            // even when vanilla throws, so the threat readers outside the call always see the base value.
            Patches = p => p.Patch(typeof(Turret), nameof(Turret.CrewAIOperate), typeof(TurretReach), prefix: nameof(CrewAIOperatePrefix),
                postfix: nameof(CrewAIOperatePostfix), finalizer: nameof(CrewAIOperateFinalizer), priority: Patcher.Last)
        };

        /// <summary>A turret whose AIRange this module raised at least once this round.</summary>
        private sealed class Touch
        {
            public Turret Turret;
            /// <summary>The gun's name for the console (Gunnery's, with its side).</summary>
            public string Name;
            /// <summary>AIRange as it was before our last raise (captured before each raise).</summary>
            public float Base;
            /// <summary>The value we set (NaN: never raised).</summary>
            public float RaisedTo = float.NaN;
            /// <summary>Inside a CrewAIOperate call we raised (the trigger reads it; false between calls), since when.</summary>
            public bool InCall;
            public double RaisedAt;
            /// <summary>The flagged hostile of the call in progress (or of the last raised call), and the round's reach.</summary>
            public Character Hostile;
            public RoundReach Round;
            /// <summary>The last round this turret fired (a new one = a shot since the last call).</summary>
            public Projectile LastProjectile;
            /// <summary>
            /// The last call: raised or not, what vanilla was aiming at when it ended, at what distance (px), and the flagged
            /// hostile then. A round fired before the next call was fired by that call's trigger.
            /// </summary>
            public bool PrevRaised;
            public ISpatialEntity PrevTarget;
            public Character PrevHostile;
            public float PrevDist;
            /// <summary>Last unsteady hold (episodes are counted, not frames) and its last console line.</summary>
            public double UnsteadyAt = double.NegativeInfinity, UnsteadyLog = double.NegativeInfinity;
            /// <summary>Last hold of anything that isn't the flagged hostile, and the last friendly-fire line.</summary>
            public double OtherAt = double.NegativeInfinity, CrewLog = double.NegativeInfinity;
        }

        /// <summary>One turret's far-fire flag for the next 2 s: one hostile, how far the round reaches, how wide it strays.</summary>
        private sealed class Flag
        {
            public Gunnery.Gun Gun;
            public Character Gunner;
            public Character Hostile;
            /// <summary>The range CrewAIOperate gets (px, before vanilla's OffsetOnSelectedMultiplier).</summary>
            public float Reach;
            public RoundReach Round;
        }

        private static readonly Dictionary<Item, Touch> touched = new Dictionary<Item, Touch>();
        private static readonly Dictionary<Item, Flag> flags = new Dictionary<Item, Flag>();

        /// <summary>Puts every turret we touched back to its base range and forgets the round.</summary>
        public static void Reset()
        {
            foreach (var t in touched.Values)
            {
                if (t.Turret?.Item != null && !t.Turret.Item.Removed && t.Turret.AIRange == t.RaisedTo) { t.Turret.AIRange = t.Base; }
            }
            touched.Clear();
            flags.Clear();
            reachCache.Clear();
            ResetCounters();
            // 2.21.1 (E-06, <StationFixes contentcache>): what an ammo prefab spawns is read again from the loaded content each round.
            if (Fixes.ContentCache.On) { spawnedRound.Clear(); }
        }

        /// <summary>
        /// Prefix of <see cref="Turret.CrewAIOperate"/>: while the turret is flagged and its gunner is the one operating
        /// it, the call gets the round's reach as its AI range, but only when vanilla is aiming at the flagged hostile or is
        /// about to search (no target, search timer run out): with any other target, or between searches with none, the
        /// call keeps the base range (walls, ice spires and target items are never looked for farther than vanilla does).
        /// </summary>
        public static void CrewAIOperatePrefix(Turret __instance, Character character)
        {
            try
            {
                if (flags.Count == 0 || character == null || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
                var item = __instance.Item;
                if (!flags.TryGetValue(item, out var f) || f.Gunner != character || !Alive(f.Hostile)) { return; }
                var current = __instance.currentTarget;
                if (current != f.Hostile && !(current == null && __instance.aiFindTargetTimer <= 0f)) { return; }
                if (!touched.TryGetValue(item, out var t))
                {
                    touched[item] = t = new Touch { Turret = __instance, LastProjectile = __instance.lastProjectile };
                }
                t.Name = f.Gun?.Name ?? item.Name;
                float range = __instance.AIRange;
                // Captured before each raise; a value we somehow left raised is not a base.
                float baseRange = range == t.RaisedTo ? t.Base : range;
                float mult = Multiplier(item);
                float d = Vector2.Distance(item.WorldPosition, f.Hostile.WorldPosition);
                if (d <= baseRange * mult || d > f.Reach) { return; }
                float raised = f.Reach / mult;
                if (raised <= baseRange) { return; }
                t.Base = baseRange;
                t.RaisedTo = raised;
                t.Hostile = f.Hostile;
                t.Round = f.Round;
                t.InCall = true;
                t.RaisedAt = Timing.TotalTime;
                __instance.AIRange = raised;
            }
            catch (Exception e) { ModLog.Error("TurretReach.CrewAIOperatePrefix", e); }
        }

        /// <summary>
        /// Postfix of <see cref="Turret.CrewAIOperate"/>: a round fired since the last call is counted when that call was a
        /// raised one (a far shot; and checked it went at the flagged hostile); then this call is remembered and the base
        /// range restored.
        /// </summary>
        public static void CrewAIOperatePostfix(Turret __instance)
        {
            try
            {
                if (touched.Count == 0 || !touched.TryGetValue(__instance.Item, out var t)) { return; }
                var shot = __instance.lastProjectile;
                if (shot != t.LastProjectile)
                {
                    t.LastProjectile = shot;
                    if (shot != null && t.PrevRaised) { CountShot(t); }
                }
                var target = __instance.currentTarget;
                t.PrevRaised = t.InCall;
                t.PrevTarget = target;
                t.PrevHostile = t.Hostile;
                t.PrevDist = target != null ? Vector2.Distance(__instance.Item.WorldPosition, target.WorldPosition) : 0f;
                Restore(t);
            }
            catch (Exception e) { ModLog.Error("TurretReach.CrewAIOperatePostfix", e); }
        }

        /// <summary>
        /// Finalizer of <see cref="Turret.CrewAIOperate"/>: restores the base range also when vanilla threw (the exception
        /// still goes on: the finalizer returns nothing).
        /// </summary>
        public static void CrewAIOperateFinalizer(Turret __instance)
        {
            try
            {
                if (touched.Count > 0 && __instance?.Item != null && touched.TryGetValue(__instance.Item, out var t)) { Restore(t); }
            }
            catch (Exception e) { ModLog.Error("TurretReach.CrewAIOperateFinalizer", e); }
        }

        /// <summary>Ends a raised call: the base range is back unless someone else changed the value meanwhile.</summary>
        private static void Restore(Touch t)
        {
            if (!t.InCall) { return; }
            t.InCall = false;
            if (t.Turret.AIRange == t.RaisedTo) { t.Turret.AIRange = t.Base; }
        }

        /// <summary>The call in progress raised this turret's range (read by the trigger in <see cref="CloseCombat"/>).</summary>
        internal static bool Raised(Turret turret) =>
            touched.Count > 0 && turret?.Item != null && touched.TryGetValue(turret.Item, out var t) && t.InCall;

        /// <summary>Vanilla multiplies AIRange by the turret item's OffsetOnSelectedMultiplier (1 in vanilla).</summary>
        private static float Multiplier(Item item) => Math.Max(item.OffsetOnSelectedMultiplier, 0.01f);

        /// <summary>Still there to shoot at.</summary>
        private static bool Alive(Character c) => c != null && !c.Removed && !c.IsDead;
    }
}
