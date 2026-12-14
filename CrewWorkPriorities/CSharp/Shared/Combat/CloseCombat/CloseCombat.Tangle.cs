using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A-S (2.21.3): the coordination's tick, once a second. A shooter held because a crewmate is wrapped up with its target
    /// (HOLD_TANGLED) first asks (a non-fighter to step aside, a losing crewmate to fall back), then moves, first match: a
    /// melee assist from the far side; round to the far side when it could assist; back off to the standoff range; keep
    /// that range. A shooter held by the cone or the cap that piles up with another shooter (held or firing) goes round to another
    /// door (CloseCombat.Flank.cs). No rule here lets a shot go (IA8): each only withholds, moves or asks.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>What a held shooter does about its hold.</summary>
        internal enum Stance
        {
            /// <summary>Held, standing (the old hold: vanilla's own moves).</summary>
            Hold,
            /// <summary>Held by a tangle, keeping the standoff range.</summary>
            Standoff,
            /// <summary>Backing away from a tangle it is too close to.</summary>
            BackOff,
            /// <summary>Walking to a flank post.</summary>
            Flank,
            /// <summary>Fighting hand to hand from the far side.</summary>
            Assist,
        }

        /// <summary>One held shooter's state on its target.</summary>
        private sealed class ShooterRec
        {
            /// <summary>The target.</summary>
            public Character Enemy;
            /// <summary>What it does now.</summary>
            public Stance Stance;
            /// <summary>When it began.</summary>
            public double Since;
            /// <summary>The combat objective whose Engage is steered (set by the Engage prefix).</summary>
            public AIObjectiveCombat Combat;
            /// <summary>FLANK: the post, its room, a far-side post (for an assist) or a firing post, the target's room at the start.</summary>
            public WayPoint Post;
            /// <summary>FLANK: the post's room.</summary>
            public Hull PostHull;
            /// <summary>FLANK: a far-side post (an assist from there) rather than a firing post.</summary>
            public bool FarPost;
            /// <summary>FLANK: the target's room when the post was chosen.</summary>
            public Hull EnemyHull;
            /// <summary>FLANK: vanilla's follow was removed once on entry.</summary>
            public bool FollowRemoved;
            /// <summary>FLANK: the post was chosen again once after the target changed rooms.</summary>
            public bool Recomputed;
            /// <summary>FLANK: the go-to reached the post / gave up (no way there).</summary>
            public bool Reached, Failed;
            /// <summary>ASSIST: since when the target is too far / the helper not on the far side (exits after 2 s / 3 s).</summary>
            public double AwaySince = double.NegativeInfinity, FarLostSince = double.NegativeInfinity;
            /// <summary>ASSIST: swings let go and swings refused (M-A6).</summary>
            public int Swings, Refused;
            /// <summary>ASSIST: refused without a swing since (exits after 3 s); no new assist before this.</summary>
            public double RefusedSince = double.NegativeInfinity, NoAssistUntil = double.NegativeInfinity;
            /// <summary>Pile-up with another held shooter since (FLANK after 2 s).</summary>
            public double PileSince = double.NegativeInfinity;
            /// <summary>No new flank before this (after reaching a post, or after "no post").</summary>
            public double NoFlankUntil = double.NegativeInfinity;
            /// <summary>The last tick it was held.</summary>
            public double LastHeld;
        }

        /// <summary>The tick's gap (s).</summary>
        private const double CoordGap = 1.0;
        /// <summary>One request per (shooter, crewmate) this often (IA9).</summary>
        private const double RequestGap = 10.0;
        /// <summary>A gun's weapon priority while its holder assists hand to hand.</summary>
        private const float AssistGunFactor = 0.1f;
        /// <summary>A helper below this share of its vitality stops (and is asked aside).</summary>
        private const float AssistQuit = 0.35f;
        /// <summary>A helper needs at least this share of its vitality.</summary>
        private const float AssistFit = 0.5f;
        /// <summary>A melee weapon weaker than this (vanilla goes to fetch a better one beyond 3 m) assists only within 300 px.</summary>
        private const float WeakMelee = 30f;
        /// <summary>Shooters this close to each other on one target pile up (px).</summary>
        private const float PileRange = 120f;
        /// <summary>Two shooters both this close to one gap pile up (px).</summary>
        private const float GapPile = 80f;

        private static readonly Dictionary<Character, ShooterRec> stances = new Dictionary<Character, ShooterRec>();
        private static readonly Dictionary<(Character, Character), double> requested = new Dictionary<(Character, Character), double>();
        private static double nextCoord;
        private static Perf.Slot coordPerf;

        /// <summary>Forgets every coordination state (round start).</summary>
        private static void ResetCoord()
        {
            stances.Clear();
            requested.Clear();
            nextCoord = 0;
            coordLog.Clear();
            lastRule.Clear();
            ResetAside();
            ResetAssist();
            ResetFlank();
            ResetRetarget();
        }

        /// <summary>Any coordination switch is on (all off, or a legacy round: 2.21.2, not even the new log lines).</summary>
        private static bool CoordOn =>
            Fixes.MeleeAssist.On || Fixes.StandAside.On || Fixes.Callback.On || Fixes.Standoff.On || Fixes.BackOff.On || Fixes.Flank.On || Fixes.Retarget.On || Fixes.HoldSee.On;

        /// <summary>The shooter's coordination state on <paramref name="enemy"/> (null: none).</summary>
        internal static Stance? StanceOf(Character shooter, Character enemy) =>
            shooter != null && stances.TryGetValue(shooter, out var r) && r.Enemy == enemy ? r.Stance : null;

        /// <summary>Every shooter with a coordination state: who, on whom, what, since when, swings and refusals (the monitors).</summary>
        internal static IEnumerable<(Character Shooter, Character Enemy, Stance Stance, double Since, int Swings, int Refused)> Stances() =>
            stances.Select(kv => (kv.Key, kv.Value.Enemy, kv.Value.Stance, kv.Value.Since, kv.Value.Swings, kv.Value.Refused));

        /// <summary>The bot assists hand to hand against <paramref name="enemy"/> now (MELEE_ASSIST).</summary>
        private static bool IsAssist(Character bot, Character enemy) =>
            stances.Count > 0 && stances.TryGetValue(bot, out var r) && r.Stance == Stance.Assist && r.Enemy == enemy && Fixes.MeleeAssist.On;

        /// <summary>A tangle hold doesn't walk the shooter in (STANDOFF: no isAimBlocked from MayUse, V1).</summary>
        private static bool KeepsOff(Character bot, Character enemy) => Fixes.Standoff.On;

        /// <summary>The module's tick (per bot, from vanilla's sort): the coordination runs once a second for the whole crew.</summary>
        public static void CoordTick(AIObjectiveManager manager, Character bot)
        {
            if (!Active) { return; }
            double now = Timing.TotalTime;
            if (now < nextCoord) { return; }
            nextCoord = now + CoordGap;
            long started = Perf.Begin();
            try
            {
                AsideTick(now);
                if (CoordOn) { ShootersTick(now); }
                else { foreach (var s in stances.Keys.ToList()) { EndStance(s, "關掉", now); } }
                RetargetTick(now);
            }
            catch (Exception e) { ModLog.Error("CloseCombat.Coord", e); }
            finally { Perf.End(coordPerf ??= Perf.Part(Coord), started); }
        }

        /// <summary>Every recently held shooter and every one with a state: exits first, then a new decision while held.</summary>
        private static void ShootersTick(double now)
        {
            var who = held.Where(kv => now - kv.Value.Last < 1.5).Select(kv => kv.Key).Union(stances.Keys).ToList();
            foreach (var s in who)
            {
                stances.TryGetValue(s, out var rec);
                bool heldNow = HeldRecently(s, now, CoordGap, out var target, out var kind, out _);
                var e = rec?.Enemy ?? target;
                if (!Config.IsManagedBot(s) || s.IsIncapacitated || e == null || e.Removed || e.IsDead || !CombatRoles.Inside(e) || !CombatRoles.Inside(s))
                {
                    EndStance(s, "目標不在或不在船內", now);
                    continue;
                }
                if (heldNow && target != e)
                {
                    EndStance(s, "換目標", now);
                    rec = null;
                    e = target;
                    // Review fix: the new target is checked like the old one (MayUse records holds on any target).
                    if (e == null || e.Removed || e.IsDead || !CombatRoles.Inside(e)) { continue; }
                }
                var tangle = CombatRoles.Tangle(e, s);
                foreach (var t in tangle) { CombatRoles.Sample(t, now); }
                if (rec != null && heldNow) { rec.LastHeld = now; }
                if (rec != null && !StillActing(s, e, rec, tangle, heldNow, now)) { continue; }
                if (!heldNow) { continue; }
                if (kind == HoldKind.Tangled && tangle.Count > 0)
                {
                    Requests(s, e, tangle, now);
                    DecideTangled(s, e, tangle, stances.TryGetValue(s, out var r) ? r : null, now);
                }
                else { PileUp(s, e, stances.TryGetValue(s, out var r) ? r : null, now); }
            }
        }

        /// <summary>
        /// Exits of the current state. False: the state stays and nothing is decided this tick (an assist inside its minimum
        /// time, a flank on its way, a back-off); true: decide again (or nothing, when no longer held).
        /// </summary>
        private static bool StillActing(Character s, Character e, ShooterRec rec, IReadOnlyList<Character> tangle, bool heldNow, double now)
        {
            // A switch turned off mid-round (or cwp_board legacy): its state ends at once.
            if ((rec.Stance == Stance.Assist && !Fixes.MeleeAssist.On) || (rec.Stance == Stance.Flank && !Fixes.Flank.On) ||
                (rec.Stance == Stance.BackOff && !Fixes.BackOff.On))
            {
                EndStance(s, "關掉", now);
                return true;
            }
            switch (rec.Stance)
            {
                case Stance.Assist:
                    AssistExits(s, e, rec, tangle, now);
                    return false;
                case Stance.Flank:
                    return FlankExits(s, e, rec, heldNow, now);
                case Stance.BackOff:
                    if (now - rec.Since > 6.0) { SetStance(s, rec, Stance.Standoff, "後退逾時", now); }
                    return false;
                default:
                    if (!heldNow && now - rec.LastHeld >= 1.0)
                    {
                        EndStance(s, null, now);
                        return false;
                    }
                    return true;
            }
        }

        /// <summary>
        /// HOLD_TANGLED's requests (instant, never in the way of moving): a non-fighter bot is asked aside from an armed
        /// boarder; a losing crewmate is called back (a bot: asked aside even if front line; a player: told). Not one in
        /// self-defence, except a losing one that is only pursued (review fix 1: the call-back ends that self-defence). Not a
        /// helper assisting against the enemy above the assist's own limit (review fix 2: one exchange's 20 % ended the assist
        /// the helper had just started from the far side; under 35 % its own exit asks it aside).
        /// </summary>
        private static void Requests(Character s, Character e, IReadOnlyList<Character> tangle, double now)
        {
            foreach (var t in tangle)
            {
                if (requested.TryGetValue((s, t), out double last) && now - last < RequestGap) { continue; }
                if (requested.Count > 128) { requested.Clear(); }
                bool bot = Config.IsManagedBot(t);
                bool self = bot && InSelfDefence(t, e);
                if (self && SelfMeleeAllowed(t, e)) { continue; }
                if (bot && IsAssist(t, e) && t.Vitality >= AssistQuit * Math.Max(1f, t.MaxVitality)) { continue; }
                // Review fix 2: shooting back (or chased) with the enemy on it: a retreat clears no lane, the call-back would only stop its fire.
                if (self && OnItsBack(e, t)) { continue; }
                if (bot && !self && Fixes.StandAside.On && CombatRoles.IsNonFighter(t) && CombatRoles.ArmedHostile(e))
                {
                    requested[(s, t)] = now;
                    Ask(t, e, s, $"{s.Name} 要開槍", 5.0, now);
                    continue;
                }
                if (!Fixes.Callback.On || !CombatRoles.Losing(t, out string why)) { continue; }
                requested[(s, t)] = now;
                if (bot)
                {
                    Ask(t, e, s, $"居下風（{why}）", 5.0, now, overSelf: true);
                    SayLine(s, Talk.Alert, "combat.callback", "[name]，退開！我來打。", (float)RequestGap, ("name", t.Name));
                    Coordinate(Rule.CallBot, s, $"{t.Name}（{why}）跟 {e.DisplayName} 纏鬥", at: now);
                }
                else if (!t.IsBot)
                {
                    SayLine(s, Talk.Alert, "combat.callback.player", "[name]，退後一點，讓我開槍！", (float)RequestGap, ("name", t.Name));
                    Coordinate(Rule.CallPlayer, s, $"{t.Name}（{why}）跟 {e.DisplayName} 纏鬥", at: now);
                }
            }
        }

        /// <summary>HOLD_TANGLED's move, first match: assist; round to the far side to assist; back off; keep the range; else hold.</summary>
        private static void DecideTangled(Character s, Character e, IReadOnlyList<Character> tangle, ShooterRec rec, double now)
        {
            rec ??= NewStance(s, e, now);
            if (now >= rec.NoAssistUntil && AssistAllowed(s, e, tangle, out var melee, out _))
            {
                StartAssist(s, e, rec, tangle, melee, now);
                return;
            }
            if (now >= rec.NoFlankUntil && !CombatRoles.FarSide(s, e) && AssistWeapon(s) != null && CombatRoles.FrontLine(s, out _) && FlankAllowed(s, e, now))
            {
                var post = FindPost(s, e, farSide: true, tangle, out string none);
                if (post != null)
                {
                    StartFlank(s, e, rec, post, true, now);
                    return;
                }
                NoPost(s, e, rec, none, now);
            }
            float d = Vector2.Distance(s.WorldPosition, e.WorldPosition);
            bool tooClose = Fixes.BackOff.On && d < Fixes.StandoffRange.Value - 50f && !OnMe(s, e);
            if (tooClose && RoomBehind(s, e))
            {
                SetStance(s, rec, Stance.BackOff, $"離 {e.DisplayName} {d / 100f:0.#} 公尺", now);
                return;
            }
            // Too close with no room behind: the standoff says so ("退不了", counted for the scenario's phase 1b).
            if (tooClose && rec.Stance != Stance.Standoff) { Count("退不了"); }
            SetStance(s, rec, Fixes.Standoff.On ? Stance.Standoff : Stance.Hold, tooClose ? "退不了" : null, now);
        }

        /// <summary>A shooter held by the cone or the cap, together with another shooter (held or firing) on one target for 2 s, goes round (a firing post).</summary>
        private static void PileUp(Character s, Character e, ShooterRec rec, double now)
        {
            rec ??= NewStance(s, e, now);
            if (rec.Stance != Stance.Hold && rec.Stance != Stance.Standoff) { return; }
            if (!PiledWith(s, e, HeldRecently(s, now, CoordGap, out _, out var kind, out _) && kind == HoldKind.Cone, now))
            {
                rec.PileSince = double.NegativeInfinity;
                return;
            }
            if (rec.PileSince == double.NegativeInfinity) { rec.PileSince = now; }
            if (now - rec.PileSince < 2.0 || now < rec.NoFlankUntil || !FlankAllowed(s, e, now)) { return; }
            var post = FindPost(s, e, farSide: false, CombatRoles.Tangle(e, s), out string none);
            if (post != null) { StartFlank(s, e, rec, post, false, now); }
            else { NoPost(s, e, rec, none, now); }
        }

        /// <summary>
        /// Another shooter on the same target within 120 px, or both within 80 px of one gap of either room: one held, or (a
        /// shooter held by the cone) one firing (2.21.3 review: the usual pile-up is one firing in the doorway and one held behind it).
        /// </summary>
        private static bool PiledWith(Character s, Character e, bool cone, double now)
        {
            foreach (var o in OtherShooters(s, e, now))
            {
                if (!cone && !(held.TryGetValue(o, out var h) && h.Enemy == e && now - h.Last < CoordGap)) { continue; }
                if (Vector2.DistanceSquared(o.WorldPosition, s.WorldPosition) < PileRange * PileRange) { return true; }
                foreach (var gap in Gaps(s.CurrentHull).Concat(Gaps(e.CurrentHull)))
                {
                    if (Vector2.DistanceSquared(gap.WorldPosition, s.WorldPosition) < GapPile * GapPile &&
                        Vector2.DistanceSquared(gap.WorldPosition, o.WorldPosition) < GapPile * GapPile) { return true; }
                }
            }
            return false;
        }

        /// <summary>A room's gaps (none without a room).</summary>
        private static IEnumerable<Gap> Gaps(Hull hull) => hull?.ConnectedGaps ?? Enumerable.Empty<Gap>();

        /// <summary>Room to back away from the enemy along the floor: 60 px left before the room's 50 px margin (vanilla's, V12).</summary>
        private static bool RoomBehind(Character s, Character e)
        {
            var hull = s.CurrentHull;
            if (hull == null || s.IsClimbing) { return false; }
            float dir = Math.Sign(s.WorldPosition.X - e.WorldPosition.X);
            if (dir == 0f) { return false; }
            var rect = hull.WorldRect;
            float room = dir > 0f ? rect.X + rect.Width - 50f - s.WorldPosition.X : s.WorldPosition.X - (rect.X + 50f);
            return room > 60f;
        }

        /// <summary>The shooter has room to back away from <paramref name="e"/> (the monitors: "停火還往前擠" only with room behind).</summary>
        internal static bool RoomToBackOff(Character s, Character e) => s != null && e != null && RoomBehind(s, e);

        /// <summary>A new state record (HOLD) for a shooter on its target.</summary>
        private static ShooterRec NewStance(Character s, Character e, double now)
        {
            var rec = new ShooterRec { Enemy = e, Stance = Stance.Hold, Since = now, LastHeld = now };
            if (assistAgain.TryGetValue((s, e), out double again) && now < again) { rec.NoAssistUntil = again; }
            if (stances.Count > 64) { foreach (var gone in stances.Keys.Where(k => k.Removed || k.IsDead).ToList()) { stances.Remove(gone); } }
            stances[s] = rec;
            return rec;
        }

        /// <summary>Changes a shooter's state (counted and logged when it changes; ending a flank removes its go-to).</summary>
        private static void SetStance(Character s, ShooterRec rec, Stance stance, string detail, double now)
        {
            if (rec.Stance == stance) { return; }
            if (rec.Stance == Stance.Flank) { EndFlank(rec); }
            rec.Stance = stance;
            rec.Since = now;
            string target = rec.Enemy?.DisplayName ?? "?";
            switch (stance)
            {
                case Stance.Standoff:
                    Coordinate(Rule.Standoff, s, $"{target}，留在 {Fixes.StandoffRange.Value / 100f:0.#} 公尺外{(detail == null ? "" : "；" + detail)}", at: now);
                    break;
                case Stance.BackOff:
                    Coordinate(Rule.BackOff, s, $"{target}，{detail}", at: now);
                    break;
            }
        }

        /// <summary>Ends a shooter's state (FIRE or gone): a flank's go-to is removed, an assist's weapons are chosen again at once.</summary>
        private static void EndStance(Character s, string why, double now)
        {
            if (!stances.TryGetValue(s, out var rec)) { return; }
            if (rec.Stance == Stance.Flank) { EndFlank(rec); }
            if (rec.Stance == Stance.Assist && rec.Combat != null) { rec.Combat.checkWeaponsTimer = 0f; }
            // Review fix 2: an assist's cool-down outlives the record (else the next hold could start the assist again at once).
            if (rec.NoAssistUntil > now && rec.Enemy != null)
            {
                if (assistAgain.Count > 64) { assistAgain.Clear(); }
                assistAgain[(s, rec.Enemy)] = rec.NoAssistUntil;
            }
            stances.Remove(s);
        }
    }
}
