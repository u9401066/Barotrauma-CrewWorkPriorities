using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 自動危險迴避 (2.20.4): what hurts out in the water without being a creature. Bots swim straight at their goal, and
    /// through whatever the level has in between: in play escorts kept brushing a cave's spikes on the way and nobody knew
    /// what had hurt them. Two sources, nothing by name: the level's own triggers that carry an attack or an affliction for
    /// people (found when the round starts), and any spot where one of ours got hurt out there by something with no
    /// attacker (learnt, kept for <see cref="Settings.Memory"/> seconds). Managed bots swimming outside steer round them,
    /// swim out when they touch one, and the first one hurt says where.
    /// </summary>
    internal static partial class LevelDangers
    {
        internal static Module Register() => new Module("自動危險迴避")
        {
            Sections = new[] { new SettingsSection("Dangers", Settings.Load) },
            // 2.22.2 M4: the steering runs inside FireSafety.BotUpdatePostfix (the one HumanAIController.Update postfix), second.
        };

        /// <summary>&lt;Dangers&gt;: steering round what hurts out in the water.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Kept clear of by this much beyond the danger's own size (px).</summary>
            public static float Margin = 150f;
            /// <summary>A spot learnt from an injury is avoided this long (seconds).</summary>
            public static float Memory = 600f;
            /// <summary>The size given to a learnt spot (px).</summary>
            public static float LearntRadius = 150f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Margin = r.Float("margin", 150f, 0f, 1000f);
                Memory = r.Float("memory", 600f, 30f, 7200f);
                LearntRadius = r.Float("radius", 150f, 50f, 1000f);
            }
        }

        private sealed class Spot
        {
            public Vector2 At;
            public float Radius;
            public string Name;
            /// <summary>Learnt from an injury: forgotten after this (infinity for the level's own).</summary>
            public double Until = double.PositiveInfinity;
            /// <summary>2.26.1: something that bursts when touched (LevelDangers.Brittle.cs), and what it is part of (null: any other spot).</summary>
            public LevelTrigger Trigger;
            public LevelObject Object;
        }

        private const float NearRange = 2500f;
        private const double NearEvery = 0.5;
        private static List<Spot> spots => Mine.spots;
        private static Dictionary<Character, (double At, List<Spot> Near)> nearby => Mine.nearby;
        private static Dictionary<Character, double> touched => Mine.touched;
        private static ref Level scanned => ref Mine.scanned;
        private static ref int learnt => ref Mine.learnt;
        private static ref int avoided => ref Mine.avoided;

        public static string Summary() =>
            !Settings.Enabled ? "自動危險迴避：關閉" : $"自動危險迴避：地圖上會傷人的地形 {spots.Count(s => double.IsInfinity(s.Until))} 處、受傷後記下 {learnt} 處、繞開 {avoided} 次";

        /// <summary>
        /// The push away from one danger (pure): nothing beyond its size plus the margin, growing to 1 at its edge and inside.
        /// Checked by cwp:selftest.
        /// </summary>
        internal static Vector2 Push(Vector2 from, Vector2 danger, float radius, float margin)
        {
            Vector2 away = from - danger;
            float distance = away.Length();
            if (distance >= radius + margin) { return Vector2.Zero; }
            Vector2 dir = distance > 1f ? away / distance : Vector2.UnitY;
            float strength = margin <= 0f || distance <= radius ? 1f : 1f - (distance - radius) / margin;
            return dir * strength;
        }

        /// <summary>
        /// The movement with the push worked in (pure): what went into the danger is taken out, the push is added, the
        /// speed stays what it was. Checked by cwp:selftest.
        /// </summary>
        internal static Vector2 Steer(Vector2 movement, Vector2 push)
        {
            float strength = push.Length();
            if (strength < 0.001f) { return movement; }
            Vector2 dir = push / strength;
            float speed = Math.Max(movement.Length(), 1f);
            float into = Vector2.Dot(movement, -dir);
            if (into > 0f) { movement += dir * into; }
            movement += dir * speed * Math.Min(strength, 1f);
            float length = movement.Length();
            return length > speed ? movement / length * speed : movement;
        }

        private static void Scan()
        {
            scanned = Level.Loaded;
            spots.RemoveAll(s => double.IsInfinity(s.Until));
            var manager = scanned?.LevelObjectManager;
            if (manager == null) { return; }
            foreach (var obj in manager.GetAllObjects())
            {
                if (obj?.Triggers == null) { continue; }
                foreach (var trigger in obj.Triggers)
                {
                    if (trigger == null || (trigger.triggeredBy & LevelTrigger.TriggererType.Human) == 0) { continue; }
                    if (!Hurts(trigger, out bool bursts)) { continue; }
                    float radius = trigger.PhysicsBody != null ? ConvertUnits.ToDisplayUnits(trigger.PhysicsBody.GetMaxExtent()) : trigger.ColliderRadius;
                    spots.Add(new Spot { At = trigger.WorldPosition, Radius = MathHelper.Clamp(radius, 50f, 1500f), Name = obj.Name, Trigger = bursts ? trigger : null, Object = obj });
                }
            }
            int count = spots.Count(s => double.IsInfinity(s.Until));
            if (count > 0)
            {
                Log.Line($"[CWP 危險迴避] 這張地圖有 {count} 處會傷人的地形（{string.Join("、", spots.Where(s => double.IsInfinity(s.Until)).GroupBy(s => s.Name).Select(g => $"{g.Key} ×{g.Count()}").Take(5))}），bot 在船外會繞開", Color.LightBlue);
            }
        }

        /// <summary>
        /// One of ours got hurt out in the water by something with no attacker (from <see cref="InjuryLog"/>): the spot is
        /// remembered and said once.
        /// </summary>
        internal static void Learn(Character victim, string what)
        {
            if (!Settings.Enabled || victim == null || victim.CurrentHull != null || victim.Submarine != null) { return; }
            double now = GameClock.Now;
            Vector2 at = victim.WorldPosition;
            // Known already (the level's own, or learnt a moment ago). A shard counts until it has burst, and it is this very burst: learnt as a
            // spot it would push everybody back from there for ten minutes, also from the ore beside it.
            if (spots.Any(s => !Spent(s) && now < s.Until && Vector2.DistanceSquared(s.At, at) < (s.Radius + Settings.Margin) * (s.Radius + Settings.Margin))) { return; }
            spots.RemoveAll(s => now >= s.Until);
            if (spots.Count(s => !double.IsInfinity(s.Until)) >= 64) { return; }
            spots.Add(new Spot { At = at, Radius = Settings.LearntRadius, Name = what, Until = now + Settings.Memory });
            nearby.Clear();
            learnt++;
            var sub = Submarine.MainSub;
            string where = sub == null ? "" : $"（離船 {Vector2.Distance(at, sub.WorldPosition) / 100f:0} 公尺，{Gunnery.Bearing(at - sub.WorldPosition)}方）";
            Log.Line($"[CWP 危險迴避] {victim.Name} 在船外被{what}弄傷{where} → 記下這個位置，{Settings.Memory / 60f:0} 分鐘內大家繞開", Color.Orange);
            var speaker = victim.IsBot && Speech.CanSpeak(victim) ? victim : Speech.Anyone();
            if (speaker != null)
            {
                Speech.Say(speaker, Talk.Alert, Topic.Escort, $"小心！{(speaker == victim ? "我" : victim.DisplayName)}在這裡被{what}弄傷了{where}，大家繞開。", "cwpdanger", 20f, crew: true);
            }
        }

        /// <summary>Out in the water, a bot steers round the dangers it knows (2.22.2 M4: called by FireSafety.BotUpdatePostfix).</summary>
        internal static void SteerPostfix(HumanAIController __instance)
        {
            try
            {
                var c = __instance?.Character;
                if (!Settings.Enabled || c == null || c.CurrentHull != null || c.Submarine != null || !Config.Enabled || !Config.IsAuthority) { return; }
                if (Level.Loaded == null || c.IsIncapacitated || !Config.IsManagedBot(c)) { return; }
                if (scanned != Level.Loaded) { Scan(); }
                if (spots.Count == 0) { return; }
                double now = GameClock.Now;
                if (!nearby.TryGetValue(c, out var known) || now - known.At >= NearEvery || now < known.At)
                {
                    var list = known.Near ?? new List<Spot>();
                    list.Clear();
                    Vector2 here = c.WorldPosition;
                    var goal = GoalOf(c);
                    foreach (var s in spots)
                    {
                        if (now < s.Until && Vector2.DistanceSquared(s.At, here) < NearRange * NearRange && Counts(s, goal)) { list.Add(s); }
                    }
                    if (nearby.Count > 64) { nearby.Clear(); }
                    nearby[c] = known = (now, list);
                }
                if (known.Near.Count == 0) { return; }
                Vector2 push = Vector2.Zero, brittle = Vector2.Zero;
                Spot inside = null;
                Vector2 at = c.WorldPosition, movement = c.AnimController.TargetMovement;
                foreach (var s in known.Near)
                {
                    if (s.Trigger != null)
                    {
                        brittle += Ahead(s, at, movement);
                        continue;
                    }
                    push += Push(at, s.At, s.Radius, Settings.Margin);
                    if (inside == null && Vector2.DistanceSquared(at, s.At) < s.Radius * s.Radius) { inside = s; }
                }
                if (push.LengthSquared() < 0.0001f && brittle.LengthSquared() < 0.0001f) { return; }
                c.AnimController.TargetMovement = Steer(TurnAside(movement, brittle), push);
                if (!touched.TryGetValue(c, out double last) || now - last >= 20.0)
                {
                    if (touched.Count > 64) { touched.Clear(); }
                    touched[c] = now;
                    avoided++;
                    if (inside != null) { Log.Line($"[CWP 危險迴避] {c.Name} 碰到會傷人的地方（{inside.Name}）→ 往外游", Color.Orange); }
                }
            }
            catch (Exception e) { ModLog.Error("LevelDangers.Steer", e); }
        }
    }
}
