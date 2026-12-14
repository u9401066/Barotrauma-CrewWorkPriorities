using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who is losing a fight (A's call-back and the helper's own limit), who changes into armour (B's candidates and C's
    /// first pick, the same rule in peace and in a fight), and when a bot is already fighting or busy with something more
    /// urgent than a change of armour (B).
    /// </summary>
    internal static partial class CombatRoles
    {
        /// <summary>Seconds of vitality kept per crewmate in a tangle (1 Hz).</summary>
        private const int RingSeconds = 10;
        /// <summary>This share of the maximum lost within the ring is losing.</summary>
        private const float FastLoss = 0.2f;
        /// <summary>Engaged: an enemy this close (px) with an active combat on it.</summary>
        private const float EngagedRange = 1000f;
        /// <summary>Engaged: hit by someone not of the crew this recently (s).</summary>
        private const double HitRecently = 10.0;

        /// <summary>Vitality samples of crewmates in a tangle: the ring, its next index and how many are in it.</summary>
        private static readonly Dictionary<Character, (float[] Ring, int Next, int Count, double At)> rings = new Dictionary<Character, (float[], int, int, double)>();

        /// <summary>One vitality sample of a crewmate in a tangle (the tangle tick, once a second); others are forgotten after 15 s.</summary>
        internal static void Sample(Character c, double now)
        {
            if (c?.CharacterHealth == null) { return; }
            if (!rings.TryGetValue(c, out var r) || now - r.At > RingSeconds) { r = (new float[RingSeconds], 0, 0, now); }
            if (now - r.At < 0.9 && r.Count > 0) { return; }
            r.Ring[r.Next] = c.Vitality;
            r = (r.Ring, (r.Next + 1) % RingSeconds, Math.Min(r.Count + 1, RingSeconds), now);
            rings[c] = r;
            if (rings.Count > 32)
            {
                foreach (var old in rings.Where(kv => now - kv.Value.At > 15.0 || kv.Key.Removed).Select(kv => kv.Key).ToList()) { rings.Remove(old); }
            }
        }

        /// <summary>
        /// A crewmate losing its fight: vitality below &lt;CombatFixes callbackhurt&gt; of its maximum, or a fifth of its maximum
        /// lost in the last 10 s (sampled while in a tangle), or wounded by the casualty rule. Why in <paramref name="why"/>.
        /// </summary>
        internal static bool Losing(Character c, out string why)
        {
            why = null;
            if (c?.CharacterHealth == null || c.IsDead) { return false; }
            float max = Math.Max(1f, c.MaxVitality);
            if (c.Vitality < Fixes.CallbackHurt.Value * max) { why = $"生命 {c.Vitality / max * 100f:0}%"; return true; }
            if (rings.TryGetValue(c, out var r) && r.Count > 1)
            {
                float best = r.Ring.Take(r.Count).Max();
                if (best - c.Vitality >= FastLoss * max) { why = $"10 秒內掉了 {(best - c.Vitality) / max * 100f:0}%"; return true; }
            }
            if (Casualty.IsWounded(c)) { why = "重傷"; return true; }
            return false;
        }

        /// <summary>
        /// Who changes into armour (B, and C's first pick): a managed bot; never one that stays light (the medic, a fixer, or
        /// a non-security acting medic: <see cref="StaysLight(Character)"/>), even ordered; security yes; a fightintruders
        /// order yes; with no security job in the living crew (players included, inside or not) the lowest &lt;Arm rank&gt;; else no.
        /// </summary>
        internal static bool ArmourCandidate(Character c, out string why)
        {
            if (!Config.IsManagedBot(c)) { why = "不是我們管的 bot"; return false; }
            if (StaysLight(c)) { why = "醫官／技師維持輕裝"; return false; }
            if (IsSecurityJob(c)) { why = "保安"; return true; }
            if (OrderedToFight(c)) { why = "命令"; return true; }
            bool securityInCrew = Character.CharacterList.Any(o => o != null && !o.Removed && !o.IsDead && o.IsHuman && o.OnOurTeam() && IsSecurityJob(o));
            if (!securityInCrew && FirstToArm(c)) { why = $"沒有保安，由{c.Info?.Job?.Name?.Value ?? "這個職務"}頂上"; return true; }
            why = securityInCrew ? "船員裡有保安" : "不是最先配槍的順位";
            return false;
        }

        /// <summary>
        /// Already fighting (B): an active combat on an enemy within 1000 px that it sees or shares a room with; or hit by
        /// someone not of the crew in the last 10 s; or a known intruder in its room. <paramref name="enemy"/>: that enemy (or null).
        /// </summary>
        internal static bool Engaged(Character bot, out Character enemy)
        {
            enemy = null;
            if (bot == null || bot.IsDead) { return false; }
            var combats = (bot.AIController as HumanAIController)?.ObjectiveManager.GetActiveObjectives<AIObjectiveCombat>();
            if (combats != null)
            {
                foreach (var o in combats)
                {
                    var e = o.Enemy;
                    if (o.Abandon || e == null || e.Removed || e.IsDead) { continue; }
                    if (Vector2.DistanceSquared(bot.WorldPosition, e.WorldPosition) > EngagedRange * EngagedRange) { continue; }
                    if ((e.CurrentHull != null && e.CurrentHull == bot.CurrentHull) || bot.CanSeeTarget(e)) { enemy = e; return true; }
                }
            }
            if (Timing.TotalTime - InjuryLog.LastHostileHit(bot) < HitRecently)
            {
                // The hostile one (a friendly hit after it would name a crewmate: review fix).
                InjuryLog.LastHostileHitBy(bot, out enemy, out _);
                return true;
            }
            enemy = bot.CurrentHull == null ? null : WorldState.Intruders.FirstOrDefault(i => i != null && !i.IsDead && i.CurrentHull == bot.CurrentHull);
            return enemy != null;
        }

        /// <summary>
        /// Busy with something more urgent than a change of armour (B): a top-level combat above <paramref name="gearPriority"/>
        /// (self-defence, what vanilla reacts to), or a current objective at or above it that is not a change of clothes (the
        /// seal guard, the recall, a life saver, orders). A fight loop's own combats (91+ for any known intruder, however far)
        /// don't count: closeness is <see cref="Engaged"/>'s (2.21.3 review: else no guard ever armoured once boarded); the
        /// loop itself counts like anything else by its own priority (review fix 2: an ordered loop with targets, 60-70, or one
        /// lifted to 59.75 for a rescue or the seal guard, always outranks the trip, which then never ran).
        /// </summary>
        internal static bool CombatBusy(Character bot, float gearPriority)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null) { return false; }
            if (manager.Objectives.Any(o => o is AIObjectiveCombat c && !c.Abandon && c.Priority > gearPriority)) { return true; }
            if (OrderOutranks(bot, gearPriority)) { return true; }
            var current = manager.CurrentObjective;
            if (current == null || current.Priority < gearPriority || current is AIObjectiveChangeClothes) { return false; }
            return !(Managed.TryGet(current, out var info) && info.Kind is GearKind.Wear or GearKind.Combat);
        }

        /// <summary>
        /// The bot's current order outranks <paramref name="gearPriority"/> (review fix 2): vanilla gives an order its order
        /// priority (60-70) as soon as it has something to do (a fight-intruders order once an intruder is known), so a gear
        /// trip below it never becomes current. Before a boarding the order has no target and its priority is 0.
        /// </summary>
        internal static bool OrderOutranks(Character bot, float gearPriority)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            var order = manager?.CurrentOrder;
            return order != null && !order.Abandon && order.Priority >= gearPriority;
        }
    }
}
