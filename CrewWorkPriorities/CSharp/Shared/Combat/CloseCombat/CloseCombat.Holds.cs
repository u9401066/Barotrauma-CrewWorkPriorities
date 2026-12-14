using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A-H (2.21.3): how a held shot is seen. A shot is held either by CWP's own check (MayUse refused it: a crewmate in the
    /// cone or wrapped up with the target, the shooter cap) or by vanilla's ray test in AIObjectiveCombat.Attack, which
    /// returns before UseWeapon (V11) so CWP's prefix never sees it. The Attack postfix records the second kind
    /// (&lt;CombatFixes holdsee&gt;), so the tangle tick has a hold to act on from both paths. Kinds: TANGLED (a crewmate within
    /// 160 px of the target), CAP (the shooter cap), CONE (anything else in the way). Also the record of shots that did
    /// leave (the outcome monitors' bearings and the "纏鬥中擊發" counter, IA1).
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>What held a shot.</summary>
        internal enum HoldKind
        {
            /// <summary>A crewmate (not wrapped up with the target) in the cone.</summary>
            Cone,
            /// <summary>The shooter cap (RoomShooters) or a pause after a friendly hit.</summary>
            Cap,
            /// <summary>A crewmate within 160 px of the target.</summary>
            Tangled,
        }

        /// <summary>A shooter's current hold: on whom, what kind, since when and last seen (a hold lasts 0.5 s after the last refusal).</summary>
        private sealed class HeldRec
        {
            /// <summary>The target.</summary>
            public Character Enemy;
            /// <summary>The latest kind.</summary>
            public HoldKind Kind;
            /// <summary>When this hold began (same target, no gap of 0.5 s).</summary>
            public double Since;
            /// <summary>The last refused frame.</summary>
            public double Last;
            /// <summary>When the cap kind began (RETARGET waits 3 s of it).</summary>
            public double CapSince = double.NegativeInfinity;
        }

        /// <summary>A hold lasts this long after its last refused frame (s).</summary>
        private const double HeldWindow = 0.5;
        /// <summary>Shots kept for the outcome monitors (seconds).</summary>
        private const double ShotMemory = 5.0;

        private static readonly Dictionary<Character, HeldRec> held = new Dictionary<Character, HeldRec>();
        /// <summary>The frame MayUse last ran per bot (the Attack postfix leaves those frames to it).</summary>
        private static readonly Dictionary<Character, double> mayUseAt = new Dictionary<Character, double>();
        /// <summary>Recent shots: who, at whom, when, from where, and the crewmates wrapped up with the target then.</summary>
        private static readonly List<(Character Shooter, Character Enemy, double At, Vector2 From, Character Tangled)> shots = new List<(Character, Character, double, Vector2, Character)>();

        /// <summary>Forgets the holds and shots (round start).</summary>
        private static void ResetHolds()
        {
            held.Clear();
            mayUseAt.Clear();
            shots.Clear();
        }

        /// <summary>The shooter is held on <paramref name="enemy"/> right now (within 0.5 s).</summary>
        internal static bool Held(Character shooter, Character enemy, double now) =>
            shooter != null && held.TryGetValue(shooter, out var h) && h.Enemy == enemy && now - h.Last < HeldWindow;

        /// <summary>The shooter's hold within <paramref name="window"/> seconds: its target, kind and start (false: none).</summary>
        internal static bool HeldRecently(Character shooter, double now, double window, out Character enemy, out HoldKind kind, out double since)
        {
            enemy = null;
            kind = HoldKind.Cone;
            since = now;
            if (shooter == null || !held.TryGetValue(shooter, out var h) || now - h.Last >= window) { return false; }
            enemy = h.Enemy;
            kind = h.Kind;
            since = h.Since;
            return true;
        }

        /// <summary>How long the shooter has been held by the cap on its target (0: not now).</summary>
        private static double CapHeldFor(Character shooter, double now) =>
            held.TryGetValue(shooter, out var h) && h.Kind == HoldKind.Cap && now - h.Last < 1.0 ? now - h.CapSince : 0.0;

        /// <summary>How long the shooter has been held by a tangle on its target (0: not now; RETARGET's second entry).</summary>
        private static double TangleHeldFor(Character shooter, double now) =>
            held.TryGetValue(shooter, out var h) && h.Kind == HoldKind.Tangled && now - h.Last < 1.0 ? now - h.Since : 0.0;

        /// <summary>Records a held frame; a new hold (another target or a gap) starts over and is counted once.</summary>
        private static void NoteHeld(Character shooter, Character enemy, HoldKind kind, double now, bool vanilla)
        {
            bool fresh = !held.TryGetValue(shooter, out var h) || h.Enemy != enemy || now - h.Last >= HeldWindow;
            if (fresh)
            {
                if (held.Count > 64) { foreach (var gone in held.Keys.Where(k => k.Removed || k.IsDead).ToList()) { held.Remove(gone); } }
                held[shooter] = h = new HeldRec { Enemy = enemy, Since = now };
            }
            if (kind == HoldKind.Cap && (h.Kind != HoldKind.Cap || fresh)) { h.CapSince = now; }
            h.Kind = kind;
            h.Last = now;
            if (!fresh || !CoordOn) { return; }
            if (vanilla) { Coordinate(Rule.VanillaHold, shooter, $"{enemy.DisplayName}，{(kind == HoldKind.Tangled ? "隊友跟它纏在一起" : "隊友在射線上")}", at: now); }
            else if (kind == HoldKind.Tangled) { Coordinate(Rule.TangleHold, shooter, enemy.DisplayName, at: now); }
        }

        /// <summary>The kind of a hold that isn't the cap: TANGLED with a crewmate wrapped up with the target, else CONE.</summary>
        private static HoldKind KindOf(Character shooter, Character enemy) =>
            CombatRoles.Tangle(enemy, shooter).Count > 0 ? HoldKind.Tangled : HoldKind.Cone;

        /// <summary>
        /// Postfix of AIObjectiveCombat.Attack (A-H path b): vanilla's ray met a friendly limb and set isAimBlocked before
        /// UseWeapon; when MayUse didn't run in this frame, that is a hold CWP didn't make, recorded so the rules see it.
        /// </summary>
        public static void AttackPostfix(AIObjectiveCombat __instance)
        {
            try
            {
                if (!__instance.isAimBlocked || !Active || !Fixes.HoldSee.On) { return; }
                var bot = __instance.character;
                var enemy = __instance.Enemy;
                if (enemy == null || !Config.IsManagedBot(bot)) { return; }
                double now = Timing.TotalTime;
                if (mayUseAt.TryGetValue(bot, out double ran) && ran == now) { return; }
                if (!CombatRoles.Inside(bot) || !CombatRoles.Inside(enemy)) { return; }
                NoteHeld(bot, enemy, KindOf(bot, enemy), now, vanilla: true);
            }
            catch (Exception e) { ModLog.Error("CloseCombat.Attack", e); }
        }

        /// <summary>
        /// A round left for <paramref name="enemy"/> (RangedUsePrefix, once per round: the checked frame or the held key): the hold ends, the shot is kept for
        /// the bearings monitor, and a crewmate wrapped up with the target at that moment is IA1's counter "纏鬥中擊發" (never
        /// expected: Lanes' TooClose holds that shot). <paramref name="harmless"/>: friendlyfire="false" rounds (they fly
        /// through crewmates; not counted).
        /// </summary>
        private static void Fired(Character shooter, Character enemy, double now, bool harmless)
        {
            held.Remove(shooter);
            // Live, not the tangle cache: a crewmate stepping in between two cache reads isn't a leak of the enforcer.
            var tangled = CombatRoles.Inside(enemy) ? Character.CharacterList.FirstOrDefault(c => c != shooter && c != enemy && !c.Removed && !c.IsDead &&
                !c.IsIncapacitated && c.IsHuman && c.OnOurTeam() && Vector2.DistanceSquared(c.WorldPosition, enemy.WorldPosition) < CombatRoles.TangledWith * CombatRoles.TangledWith) : null;
            if (tangled != null && !harmless)
            {
                Count("纏鬥中擊發");
                Audit.Count(Coord, "纏鬥中擊發");
            }
            // Old ones go first, so a full list never drops the newest (review fix).
            if (shots.Count > 0 && (now - shots[0].At > ShotMemory || shots.Count >= 512)) { shots.RemoveAll(s => now - s.At > ShotMemory); }
            if (shots.Count >= 512) { shots.RemoveRange(0, 128); }
            // A harmless round keeps no tangled crewmate: M-A1 reads this field (review fix: no false 誤傷 lines for them).
            if (shots.Count < 512) { shots.Add((shooter, enemy, now, shooter.WorldPosition, harmless ? null : tangled)); }
        }

        /// <summary>The shooter let a round go since <paramref name="since"/> (a flank whose lane cleared ends).</summary>
        private static bool FiredSince(Character shooter, double since)
        {
            for (int i = shots.Count - 1; i >= 0 && shots[i].At > since; i--)
            {
                if (shots[i].Shooter == shooter) { return true; }
            }
            return false;
        }

        /// <summary>Shots let go since <paramref name="since"/> (the outcome monitors).</summary>
        internal static IEnumerable<(Character Shooter, Character Enemy, double At, Vector2 From, Character Tangled)> ShotsSince(double since) =>
            shots.Where(s => s.At > since);
    }
}
