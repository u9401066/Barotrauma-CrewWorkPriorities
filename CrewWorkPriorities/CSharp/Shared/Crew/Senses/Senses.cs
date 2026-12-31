// 2.22.4 K3 (SPEC-2.22.4 §5 K3 task 5; 2.22.9: always, breach and events retired): the outer gaps' open and
// close edges as GapChanged events (Ref R16: Map/Gap.cs IsRoomToRoom, Open; Ref R41: Structure.SetDamage creates a
// section's gap and removes it when welded under 10 % damage).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 感官 (senses): how far a sound carries aboard, and where smoke drifts. A sound goes from room to room: an open
    /// door or a hole passes it on, a closed door muffles it (<see cref="Settings.Doors"/> more distance), and through
    /// walls it carries only a fraction as far (<see cref="Settings.Walls"/>). Smoke from a fire spreads every second into
    /// the rooms next to it through open doors and holes, and only seeps past a closed door; a crew member without a mask
    /// smells it from <see cref="Settings.SmellAt"/> on. Brief noises vanilla keeps no record of (an explosion aboard,
    /// something hitting the hull) are kept until the next refresh for whoever may have heard them. Who knows what is
    /// <see cref="Awareness"/>'s business; this is only the physics of it.
    /// </summary>
    internal static partial class Senses
    {
        internal static Module Register() => new Module("感官")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Senses", Settings.Load) },
            Patches = p =>
            {
                p.Patch(typeof(Explosion), nameof(Explosion.Explode), typeof(Senses), postfix: nameof(ExplodePostfix));
                p.Patch(typeof(Structure), nameof(Structure.AddDamage), typeof(Senses), postfix: nameof(HullHitPostfix),
                    args: new[] { typeof(Character), typeof(Vector2), typeof(Attack), typeof(Vector2), typeof(float), typeof(bool) });
            }
        };

        public enum NoiseKind { Blast, Knock }

        /// <summary>A brief noise: where, how far it carries, and what made it (for the logs and the tests).</summary>
        internal sealed class Noise
        {
            public NoiseKind Kind;
            public Vector2 Position;
            /// <summary>The room it starts in (a hit on the hull: the room behind that wall).</summary>
            public Hull Hull;
            public Submarine Sub;
            public float Range;
            public double Time;
            public string What;
        }

        /// <summary>Noises older than this are dropped, heard or not (nobody asked: awareness is off).</summary>
        private const double NoiseTtl = 3.0;
        /// <summary>The same wall hit again within this many seconds is the same noise.</summary>
        private const double KnockMerge = 1.0;

        private static List<Noise> noises => Mine.noises;
        /// <summary>2.22.4: the open outer gaps whose open edge was published, with their room's id (a gap's own id is freed by vanilla).</summary>
        private static readonly Dictionary<Gap, int> openGaps = new Dictionary<Gap, int>();
        /// <summary>2.22.4: scratch, the gaps closed this sweep.</summary>
        private static readonly List<Gap> closedGaps = new List<Gap>();

        /// <summary>A round starts: no smoke and no open gap of the last one's (the world's, whichever crew smells it).</summary>
        private static void Reset()
        {
            openGaps.Clear();
            spreads.Clear();
            smoke.Clear();
            lastSmoke = 0;
        }

        /// <summary>Once a second, before anyone perceives anything: the smoke moves on, and sounds are worked out anew.</summary>
        public static void Update(double now)
        {
            spreads.Clear();
            noises.RemoveAll(n => now - n.Time > NoiseTtl);
            UpdateSmoke(now);
        }

        /// <summary>The noises since the last call; each is handed out once.</summary>
        internal static List<Noise> TakeNoises()
        {
            var taken = new List<Noise>(noises);
            noises.Clear();
            return taken;
        }

        /// <summary>For the test harness, and anything else that makes a noise vanilla doesn't record.</summary>
        internal static Noise MakeNoise(NoiseKind kind, Vector2 position, Submarine sub, float range, string what)
        {
            var hull = Nearest(position, sub);
            if (hull == null || range <= 0f) { return null; }
            double now = GameClock.Now;
            noises.RemoveAll(n => now - n.Time > NoiseTtl);
            var noise = new Noise { Kind = kind, Position = position, Hull = hull, Sub = sub, Range = range, Time = now, What = what };
            noises.Add(noise);
            return noise;
        }

        /// <summary>
        /// A terminal can use an explosion to send a ping's effects to divers. StatusEffect.Apply passes the very
        /// explosion in the component's OnUse list. Matching that instance keeps a fault on the same item audible.
        /// The effects on the divers have already run by the time the postfix asks this.
        /// </summary>
        internal static bool SoundsLikeBlast(Explosion explosion, Entity source)
        {
            var attack = explosion.Attack;
            // A harmless flash or a gun's recoil (2.26.0 B12). A weak push from another source stays audible.
            if (attack == null || (attack.Afflictions.Count == 0 && attack.StructureDamage <= 0f && attack.ItemDamage <= 0f))
            {
                return explosion.force > 0f && !(source is Item gun && (gun.GetComponent<RangedWeapon>() != null || gun.GetComponent<Turret>() != null));
            }
            if (explosion.force != 0f || attack.Stun > 0f || attack.StructureDamage > 0f || attack.ItemDamage > 0f ||
                source is not Item item || item.GetComponent<Sonar>() is not Sonar sonar) { return true; }

            var package = item.Prefab.ContentPackage;
            var signals = Mods.PingEffects(package);
            if (signals.Length == 0) { return true; }
            foreach (var effect in sonar.GetStatusEffectsOfType(ActionType.OnUse))
            {
                if (!effect.Explosions.Contains(explosion)) { continue; }
                // A ping can carry afflictions which trigger further effects under water. Preserve direct wounds and stun.
                foreach (var a in attack.Afflictions.Keys)
                {
                    if (a.Prefab.ContentPackage != package || !signals.Contains(a.Prefab.Identifier.Value, StringComparer.OrdinalIgnoreCase) ||
                        a.Prefab == AfflictionPrefab.Stun || a.Prefab.Effects.Any(e => e.MinVitalityDecrease > 0f || e.MaxVitalityDecrease > 0f)) { return true; }
                }
                return false;
            }
            return true;
        }

        private static void ExplodePostfix(Explosion __instance, Vector2 worldPosition, Entity damageSource)
        {
            try
            {
                if (!Settings.Enabled || !Config.IsAuthority) { return; }
                if (!SoundsLikeBlast(__instance, damageSource)) { return; }
                // Out in the water it's the fight's business; at home (our station too while it is home), nobody knows yet what it did.
                var hull = Hull.FindHull(worldPosition);
                if (hull?.Submarine == null || !HomeScope.IsHome(hull.Submarine)) { return; }
                float range = Math.Max(__instance.Attack?.Range ?? 0f, 100f) * Settings.Blast;
                MakeNoise(NoiseKind.Blast, worldPosition, hull.Submarine, Math.Min(range, 5000f), damageSource is Item source ? $"{source.Name} 爆炸" : "爆炸");
            }
            catch (Exception e) { ModLog.Error("Senses.Explode", e); }
        }

        private static void HullHitPostfix(Structure __instance, Character attacker, Vector2 worldPosition, Attack attack)
        {
            try
            {
                // 2.22.2 (K2, §7.2): the hit on our walls is an event for the board (its solve and the path cache), whatever the senses' switches.
                if (Config.IsAuthority && attack != null && attack.StructureDamage > 0f && __instance.Submarine is Submarine hitSub && HomeScope.IsHome(hitSub))
                {
                    ShipEvents.Publish(ShipEventKind.HullDamaged, __instance.ID, Hull.FindHull(worldPosition)?.ID ?? 0, attack.StructureDamage);
                    // 2.22.4: vanilla's AddDamage has just run SetDamage on each section the attack touched, so a new outer gap is there now.
                    // 2.26.2: a wall that this very blow opened is what makes an enemy outside a threat to the station.
                    if (WallGaps(__instance)) { HomeScope.NoteBroke(attacker); }
                }
                if (!Settings.Enabled || Settings.Knock <= 0f || !Config.IsAuthority || attack == null || attack.StructureDamage <= 0f) { return; }
                var sub = __instance.Submarine;
                // Our station's walls too while it is home (it would stay deaf otherwise); never another outpost's.
                if (sub == null || !HomeScope.IsHome(sub)) { return; }
                double now = GameClock.Now;
                foreach (var n in noises)
                {
                    if (n.Kind == NoiseKind.Knock && now - n.Time < KnockMerge && Vector2.DistanceSquared(n.Position, worldPosition) < 300f * 300f) { return; }
                }
                MakeNoise(NoiseKind.Knock, worldPosition, sub, Settings.Knock, attacker?.DisplayName ?? "撞擊");
            }
            catch (Exception e) { ModLog.Error("Senses.HullHit", e); }
        }

        /// <summary>2.22.4: each open outer gap of a hit wall's sections: its open edge, once (the hull-hit postfix). True: one of them is new.</summary>
        private static bool WallGaps(Structure wall)
        {
            int before = openGaps.Count;
            for (int i = 0; i < wall.SectionCount; i++)
            {
                var gap = wall.GetSection(i)?.gap;
                if (gap != null) { GapOpen(gap); }
            }
            return openGaps.Count > before;
        }

        /// <summary>
        /// 2.22.4 (§5 K3 task 5): an outer gap seen open (the hull-hit postfix, and the breach incidents' feed for the rest:
        /// explosions damage walls by section): GapChanged with its opening, once until it closes.
        /// </summary>
        internal static void GapOpen(Gap gap)
        {
            if (gap == null || gap.Removed || gap.IsRoomToRoom || gap.Open <= 0f || openGaps.ContainsKey(gap)) { return; }
            int hull = 0;
            foreach (var e in gap.linkedTo)
            {
                if (e is Hull h) { hull = h.ID; break; }
            }
            openGaps[gap] = hull;
            ShipEvents.Publish(ShipEventKind.GapChanged, gap.ID, hull, gap.Open);
        }

        /// <summary>
        /// 2.22.4: once a second (the breach incidents' feed, before it reads the gaps): an outer gap seen open that is welded
        /// shut (vanilla removes it from the list) or closed publishes its close edge (GapChanged, value 0). The board's own
        /// scan only ever sees open gaps, so this is the one close edge.
        /// </summary>
        internal static void SweepGaps()
        {
            if (openGaps.Count == 0) { return; }
            closedGaps.Clear();
            foreach (var pair in openGaps)
            {
                if (pair.Key.Removed || pair.Key.Open <= 0f) { closedGaps.Add(pair.Key); }
            }
            foreach (var gap in closedGaps)
            {
                ShipEvents.Publish(ShipEventKind.GapChanged, gap.ID, openGaps[gap], 0f);
                openGaps.Remove(gap);
            }
        }

        /// <summary>The room a position is in, else the nearest room of that sub (a hit on the outer wall).</summary>
        internal static Hull Nearest(Vector2 position, Submarine sub)
        {
            var hull = Hull.FindHull(position);
            if (hull != null && (sub == null || hull.Submarine == sub)) { return hull; }
            Hull best = null;
            float bestDistance = float.MaxValue;
            foreach (var h in Hull.HullList)
            {
                if (h.Submarine != sub) { continue; }
                var rect = h.WorldRect;
                float dx = Math.Max(0f, Math.Max(rect.X - position.X, position.X - (rect.X + rect.Width)));
                float dy = Math.Max(0f, Math.Max((rect.Y - rect.Height) - position.Y, position.Y - rect.Y));
                float d = dx * dx + dy * dy;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = h;
                }
            }
            return best;
        }

        /// <summary>No mask or suit in the way.</summary>
        internal static bool CanSmell(Character c) => c != null && !c.IsUnconscious && !HumanAIController.HasDivingGear(c, 0f, requireOxygenTank: false);

        internal static bool SameSub(Submarine a, Submarine b) => a != null && b != null && (a == b || a.IsConnectedTo(b));

        public static string Summary()
        {
            if (!Settings.Enabled) { return "感官：關閉（聲音照直線距離）"; }
            int smoky = 0;
            foreach (var s in smoke.Values) { if (s >= Settings.SmellAt) { smoky++; } }
            return $"感官：關門 +{Settings.Doors / 100f:0.#} 公尺、隔牆 1/{Settings.Walls:0.#}｜煙味{(Settings.Smell ? $" {smoky} 個房間聞得到" : "關閉")}";
        }
    }
}
