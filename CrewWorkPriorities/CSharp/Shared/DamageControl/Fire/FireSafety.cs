using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 火場安全 (fire safety). Vanilla bots fighting a fire leave fire out of every room's safety, stand inside the flames'
    /// reach to spray (the distance is measured to the fire's left edge) and never weigh their own burns, so a growing
    /// fire burns them down where they stand; finding safety doesn't get them out either. Managed bots spray from
    /// outside the flames' reach, go only to fires they can win and stand clear of, are taken out by CWP itself
    /// (<see cref="AIObjectiveLeaveFire"/>) when they stay in the flames too long or wouldn't hold out on the way out,
    /// stay out a while after, leave the downed in the flames to the fire team, and shut the doors on a fire they
    /// can't win. An overheating reactor whose controls are in the flames is touched and left to its automatic control,
    /// or run with the hand staying at it while that still stops a meltdown in time and the hand holds out (<see cref="Meltdown"/>).
    /// </summary>
    internal static partial class FireSafety
    {
        internal static Module Register() => new Module("火場安全")
        {
            Tick = Tick,
            Reset = Reset,
            Sections = new[] { new SettingsSection("FireSafety", Settings.Load) },
            Patches = p =>
            {
                p.Patch(typeof(HumanAIController), nameof(HumanAIController.CalculateHullSafety), typeof(FireSafety), postfix: nameof(HullSafetyPostfix),
                    args: new[] { typeof(Hull), typeof(Character), typeof(IEnumerable<Hull>) });
                p.Patch(typeof(AIObjectiveExtinguishFires), nameof(AIObjectiveExtinguishFires.IsValidTarget), typeof(FireSafety), postfix: nameof(FireTargetPostfix),
                    args: new[] { typeof(Hull), typeof(Character) });
                // 2.22.2 M4: one patch on the method: the spray-spot prefix, and FireFighting's extinguisher choice as the postfix.
                p.Patch(typeof(AIObjectiveExtinguishFire), "Act", typeof(FireSafety), prefix: nameof(ExtinguishActPrefix), postfix: nameof(ExtinguishActPostfix), priority: Patcher.First);
                // After vanilla has set the next re-rank a second away: bots near a fire are re-ranked four times a second, and
                // on the next frame when the watch says they have to leave (FireSafety.Watch).
                p.Patch(typeof(HumanAIController), nameof(HumanAIController.Update), typeof(FireSafety), postfix: nameof(BotUpdatePostfix), args: new[] { typeof(float) });
                // A new flame is seen on the next frame, not when the fire list is next refreshed.
                p.Patch(typeof(Hull), nameof(Hull.AddFireSource), typeof(FireSafety), postfix: nameof(AddFireSourcePostfix));
                // The reactor's hand into its unsafe room (RearAid's postfix on the same getter only concerns first aid; both only ever set true).
                p.Patch(typeof(AIObjective), "get_IgnoreUnsafeHulls", typeof(FireSafety), postfix: nameof(ReactorIgnoreUnsafePostfix));
            }
        };

        /// <summary>Above player orders (60-70) and the priority rules (≥ 90 is left alone), below vanilla's fleeing (100).</summary>
        internal const float EscapePriority = 95f;
        /// <summary>A bot taken out because it wouldn't have held out isn't sent back to a fire for this long.</summary>
        private const double RetreatMemory = 10.0;
        /// <summary>
        /// How often a bot near a fire is re-ranked (seconds). Vanilla re-ranks once a second (HumanAIController.SortTimer),
        /// and CWP's per-bot checks (<see cref="Tick"/>) run then: a second in the flames before anything is noticed.
        /// </summary>
        internal const float SortPeriod = 0.25f;
        /// <summary>Re-ranked that often from this far (px) beyond a flame's reach: about a second's run.</summary>
        private const float NearMargin = 500f;
        /// <summary>An allowance lasts this long: longer than a second's re-rank, as it is given while ranking.</summary>
        private const double AllowWindow = 1.5;
        /// <summary>At the reactor's controls in the flames this long at most, even if vanilla hasn't run them yet.</summary>
        private const double TouchLimit = 1.0;

        private sealed class State
        {
            public double Since = double.NaN;
            public readonly List<(double At, float Vitality)> Samples = new List<(double, float)>();
            public AIObjectiveLeaveFire Escape;
            public double EscapedAt = double.NegativeInfinity;
            public bool ForLife;
            /// <summary>Extra seconds allowed in the flames right now (spraying a small fire, touching the reactor).</summary>
            public float Allowance;
            public double AllowedUntil = double.NegativeInfinity;
            /// <summary>The allowance is for the reactor's controls (<see cref="ReactorTrip"/>).</summary>
            public bool ForReactor;
            /// <summary>Running the reactor's controls clear of the flames in its burning room until then (<see cref="RunsReactor"/>).</summary>
            public double RunUntil = double.NegativeInfinity;
            /// <summary>At the reactor's controls since; let go of them (after touching them in the flames) at.</summary>
            public double SelectedAt = double.NegativeInfinity, Released = double.NegativeInfinity;
            /// <summary>The flames that reached it when it was last taken out, px wide in all (<see cref="FreshFromFire(Character, Item)"/>).</summary>
            public float FledWidth;
            /// <summary>Last looked at by the per-frame watch, and last re-ranked by it (<see cref="Watch"/>).</summary>
            public double WatchedAt = double.NegativeInfinity, ForcedAt = double.NegativeInfinity;
            /// <summary>What decided the last escape (for the test harness).</summary>
            public string Why = "";
        }

        private static Dictionary<Character, State> states => Mine.states;
        /// <summary>Bots being taken out (looked up first thing in the hull safety patch, which runs very often).</summary>
        private static HashSet<Character> leaving => Mine.leaving;
        /// <summary>Whether a flame reaches a bot along the rooms (vanilla's second test), for a fifth of a second.</summary>
        private static Dictionary<(Character, FireSource), (double At, bool Ok)> reaches => Mine.reaches;
        private static List<FireSource> fires => Mine.fires;
        private static ref double firesAt => ref Mine.firesAt;
        private static ref int escapes => ref Mine.escapes;
        private static ref int refusals => ref Mine.refusals;
        private static ref int touches => ref Mine.touches;
        private static ref int holds => ref Mine.holds;

        public static void Reset()
        {
            states.Clear();
            leaving.Clear();
            reaches.Clear();
            fires.Clear();
            firesAt = double.NegativeInfinity;
            burnFactors.Clear();
            touchNotes.Clear();
            settled.Clear();
            crossings.Clear();
            spots.Clear();
            spray = default;
            sprayAt = double.NegativeInfinity;
            escapes = refusals = touches = holds = 0;
            ResetRooms();
        }

        /// <summary>Every flame aboard any sub, refreshed at most five times a second.</summary>
        internal static List<FireSource> Fires()
        {
            double now = GameClock.Now;
            if (now - firesAt < 0.2) { return fires; } // R20 hold: the flame list's 0.2 s cache age
            firesAt = now;
            fires.Clear();
            foreach (var hull in Hull.HullList)
            {
                if (hull.FireSources.Count == 0) { continue; }
                foreach (var f in hull.FireSources)
                {
                    if (f != null && !f.Removed && f.Size.X > 0f) { fires.Add(f); }
                }
            }
            return fires;
        }

        /// <summary>
        /// Vanilla's second test (FireSource.DamageCharacters): a flame only burns what it reaches through the rooms within
        /// its width, reach and height (Hull.GetApproximateDistance: shut doors and gaps under 75 % open block it), so
        /// not through a wall, a shut door or from the deck below beyond that.
        /// </summary>
        private static bool Reaches(FireSource f, Vector2 world, Hull hull, float margin)
        {
            if (hull == null || f.Hull == null) { return false; }
            float limit = f.Size.X + f.DamageRange + f.FlameHeight + margin;
            if (hull == f.Hull) { return Vector2.Distance(f.WorldPosition, world) <= limit; }
            return f.Hull.GetApproximateDistance(f.WorldPosition, world, hull, limit, 0f, 0.75f) <= limit;
        }

        /// <summary>The flame burns the bot where it stands, by both of vanilla's tests (the path one cached a fifth of a second).</summary>
        internal static bool Burns(FireSource f, Character c)
        {
            if (f.Submarine != c.Submarine || !f.IsInDamageRange(c, f.DamageRange)) { return false; }
            double now = GameClock.Now;
            var key = (c, f);
            if (reaches.TryGetValue(key, out var known) && now - known.At < 0.2) { return known.Ok; }
            bool ok = Reaches(f, c.WorldPosition, c.CurrentHull, 0f);
            if (reaches.Count > 512) { reaches.Clear(); }
            reaches[key] = (now, ok);
            return ok;
        }

        /// <summary>Some flame burns the bot where it stands, as vanilla burns it.</summary>
        internal static bool Exposed(Character c)
        {
            if (c?.CurrentHull == null || c.IsDead) { return false; }
            foreach (var f in Fires())
            {
                if (Burns(f, c)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Someone standing at this point would be burned by some flame whose reach is widened by <paramref name="margin"/>
        /// (<paramref name="hull"/>: the point's room, found if not given; outside every room only the reach counts).
        /// </summary>
        internal static bool InDanger(Vector2 world, float margin, Hull hull = null)
        {
            var list = Fires();
            if (list.Count == 0) { return false; }
            hull ??= Hull.FindHull(world);
            foreach (var f in list)
            {
                if (f.IsInDamageRange(world, f.DamageRange + margin) && (hull == null || Reaches(f, world, hull, margin))) { return true; }
            }
            return false;
        }

        /// <summary>Burn strength per second the bot takes where it stands (all limbs together, after what it wears).</summary>
        internal static float BurnRate(Character c)
        {
            float burn = 0f;
            foreach (var f in Fires())
            {
                if (Burns(f, c)) { burn += FlameBurn(f); }
            }
            return burn * BurnFactor(c);
        }

        /// <summary>Within about a second's run of some flame's reach on the bot's sub.</summary>
        private static bool NearFire(Character c)
        {
            if (c.CurrentHull == null) { return false; }
            foreach (var f in Fires())
            {
                if (f.Submarine == c.Submarine && f.IsInDamageRange(c, f.DamageRange + NearMargin)) { return true; }
            }
            return false;
        }

        /// <summary>How fast the bot's vitality fell over the last second in the flames (per second; null: not measured).</summary>
        private static float? MeasuredLoss(Character c)
        {
            if (!states.TryGetValue(c, out var s) || s.Samples.Count < 2) { return null; }
            var first = s.Samples[0];
            var last = s.Samples[s.Samples.Count - 1];
            double span = last.At - first.At;
            return span < 0.25 ? null : (float)((first.Vitality - last.Vitality) / span);
        }

        /// <summary>The bot is being taken out of the flames, or kept out after that (<see cref="AIObjectiveLeaveFire"/>).</summary>
        internal static bool Escaping(Character c) => c != null && leaving.Contains(c);

        /// <summary>CWP is taking the bot out itself: vanilla's finding safety stands down (not while CWP finds no way out).</summary>
        internal static bool Guiding(Character c) => Escaping(c) && states.TryGetValue(c, out var s) && s.Escape != null && !s.Escape.Lost;

        /// <summary>Taken out of a fire because it wouldn't have held out, a short while ago: not sent back yet.</summary>
        internal static bool RetreatedForLife(Character c) =>
            states.TryGetValue(c, out var s) && s.ForLife && GameClock.Now - s.EscapedAt < RetreatMemory;

        /// <summary>Lets a bot stay in the flames a little longer than <see cref="Settings.Exposure"/> for a job it can afford.</summary>
        internal static void Allow(Character c, float seconds, bool reactor = false)
        {
            var s = StateOf(c);
            s.Allowance = Math.Max(0f, seconds);
            s.AllowedUntil = GameClock.Now + AllowWindow;
            s.ForReactor = reactor;
        }

        /// <summary>
        /// The reactor's hand is on its way to touch the controls in the flames, or stays at them (allowed right now), or
        /// runs them clear of the flames in its burning room (<see cref="RunsReactor"/>), and isn't being taken out:
        /// vanilla's finding safety waits meanwhile. In the unsafe room it reaches 100 within a second and took the hand
        /// away before the touch (live run 127), or from the controls and back again (2.18.0 review).
        /// </summary>
        internal static bool ReactorTrip(Character c) =>
            On && c != null && states.TryGetValue(c, out var s) && s.Escape == null &&
            GameClock.Now < Math.Max(s.ForReactor ? s.AllowedUntil : double.NegativeInfinity, s.RunUntil);

        /// <summary>
        /// Vanilla's finding safety goes before CWP's way out of the flames (and the reactor trip) only for air: drowning,
        /// or short of air once out of the flames while CWP isn't taking the bot where it can breathe (<paramref name="toAir"/>:
        /// vanilla's fetched a mask through the flames and was turned round in them, back and forth: 2.18.0 review).
        /// Checked by cwp:selftest.
        /// </summary>
        internal static bool AirFirst(bool shortOfAir, bool headInWater, bool exposed, bool toAir) => shortOfAir && (headInWater || (!exposed && !toAir));

        /// <summary>
        /// CWP is taking the bot out of the flames to where it can breathe without diving gear, and that helps: not while
        /// it is losing air in gear it wears (an empty tank: vanilla's finding safety swaps it).
        /// </summary>
        internal static bool GuidingToAir(Character c) =>
            Guiding(c) && states.TryGetValue(c, out var s) && s.Escape.ToAir && !(c.IsLowInOxygen && HumanAIController.HasDivingGear(c, 0f, requireOxygenTank: false));

        /// <summary>Short of air: losing oxygen, or in a room vanilla wants diving gear for (under 31 % oxygen, deep water) without any.</summary>
        internal static bool ShortOfAir(Character c) =>
            c.IsLowInOxygen || (c.CurrentHull != null && c.AIController is HumanAIController ai && ai.NeedsDivingGear(c.CurrentHull, out _) && !HumanAIController.HasDivingGear(c));

        private static State StateOf(Character c)
        {
            if (!states.TryGetValue(c, out var s)) { states[c] = s = new State(); }
            return s;
        }

        /// <summary>Per bot, before vanilla ranks its work: how long it has been in the flames, and taking it out.</summary>
        private static void Tick(AIObjectiveManager manager, Character c)
        {
            if (!On || !Config.IsManagedBot(c) || c.IsIncapacitated)
            {
                if (states.Remove(c)) { leaving.Remove(c); }
                return;
            }
            double now = GameClock.Now;
            var s = StateOf(c);
            // The escape still running (or holding the bot out)?
            if (s.Escape != null && (s.Escape.IsCompleted || s.Escape.Abandon || !manager.Objectives.Contains(s.Escape)))
            {
                // Out of a contained compartment: its rooms are worked out afresh, now as shut in (KeptOut), not only their fire.
                if (s.Escape.Evacuating && c.AIController is HumanAIController ai) { foreach (var h in containedArea) { ai.AskToRecalculateHullSafety(h); } }
                s.Escape = null;
                s.EscapedAt = now;
                leaving.Remove(c);
                // Finding safety rose every frame while the room counted as unsafe; it would run a moment in a safe room.
                if (manager.GetObjective<AIObjectiveFindSafety>() is AIObjectiveFindSafety safety) { safety.Priority = 0f; }
            }
            bool exposed = Exposed(c);
            if (!exposed)
            {
                s.Since = double.NaN;
                s.Samples.Clear();
                TouchedReactor(c, s, now);
                if (s.Escape == null && Cornered(c, s, manager, now, out string why, out string kind)) { StartEscape(c, s, manager, SecondsOut(OutDistance(c), c.AnimController.GetCurrentSpeed(useMaxSpeed: true)), false, kind, why); }
                return;
            }
            if (double.IsNaN(s.Since)) { s.Since = now; }
            s.Samples.Add((now, c.Vitality));
            while (s.Samples.Count > 2 && now - s.Samples[0].At > 1.5) { s.Samples.RemoveAt(0); }
            TouchedReactor(c, s, now);
            if (s.Escape != null) { return; }

            float speed = c.AnimController.GetCurrentSpeed(useMaxSpeed: true);
            float tOut = SecondsOut(OutDistance(c), speed);
            // Touched the controls in the flames and let go: straight out, not on to whatever comes next in them (live run 128:
            // the hand stayed to spray, 1.7 s in all).
            if (s.Released == now) { StartEscape(c, s, manager, tOut, false, "碰完控制台", null); return; }
            float down = SecondsToDown(c, BurnRate(c), measured: true);
            float life = down - tOut;
            float allowed = Allowed(s, now);
            bool tooLong = now - s.Since > allowed;
            bool tooHot = life < Settings.EscapeMargin;
            // The allowance is for walking past: standing or stopping in the flames, it leaves now (live run 128: 1.1 s in them first).
            float rest = 0f;
            bool stays = !tooLong && !tooHot && Stays(c, s, manager, now, allowed - (float)(now - s.Since), out rest);
            if (!tooLong && !tooHot && !stays) { return; }
            StartEscape(c, s, manager, tOut, tooHot, tooHot ? "撐不住" : stays ? "已在範圍內" : "超時", null);
            Log.Line(stays
                ? $"[CWP 火場] {c.Name} 在火焰範圍內，照現在的走法 {rest:0.0} 秒後還在火裡（{Storage.HullName(c.CurrentHull)}，火 {s.FledWidth:0}px）→ 不等 {Settings.Exposure:0.#} 秒，先退出"
                : $"[CWP 火場] {c.Name} 在火焰範圍內 {now - s.Since:0.0} 秒（{Storage.HullName(c.CurrentHull)}，火 {s.FledWidth:0}px，燒傷 {BurnRate(c):0.0}/s，" +
                $"約 {Show(down)} 秒昏迷，出去要 {tOut:0.0} 秒）→ 退出{(tooHot ? "（撐不住）" : "")}", Color.Orange);
            if (tooHot) { Speech.Say(c, Talk.Alert, Topic.Damage, "火太大了，我先退出來！", "cwpfireout", $"fireout:{c.ID}", Speech.LifeWarning, 20f, fresh: true); }
        }

        /// <summary>Seconds the bot may stay in the flames right now: <see cref="Settings.Exposure"/>, or more for an allowed job.</summary>
        private static float Allowed(State s, double now) => now < s.AllowedUntil ? Math.Max(Settings.Exposure, s.Allowance) : Settings.Exposure;

        /// <summary>
        /// Takes the bot out of the flames (<see cref="AIObjectiveLeaveFire"/>): <paramref name="forLife"/>, it wouldn't have
        /// held out; <paramref name="kind"/>, what decided it (for the test harness); <paramref name="why"/>, the log line for
        /// leaving before the flames got to it (null: none); <paramref name="keepOut"/>, a contained compartment it leaves (<see cref="Evacuate"/>).
        /// </summary>
        private static void StartEscape(Character c, State s, AIObjectiveManager manager, float tOut, bool forLife, string kind, string why, HashSet<Hull> keepOut = null)
        {
            s.Escape = new AIObjectiveLeaveFire(c, manager, tOut, c.CurrentHull, keepOut);
            s.ForLife = forLife;
            s.Why = kind;
            s.FledWidth = Fires().Where(f => f.Submarine == c.Submarine && f.IsInDamageRange(c, f.DamageRange)).Sum(f => f.Size.X);
            // V1 reflex: leave the fire (self-safety, 2.22.10 C0 tag)
            manager.AddObjective(s.Escape);
            leaving.Add(c);
            escapes++;
            if (why != null) { Log.Line($"[CWP 火場] {c.Name} {why}", Color.Orange); }
        }

        private static string Show(float seconds) => float.IsInfinity(seconds) || seconds > 999f ? "∞" : seconds.ToString("0");

        /// <summary>
        /// The hand of an overheating reactor whose controls are in the flames lets go once it has touched them, while
        /// still within reach: vanilla then switches on the automatic control (ReactorBase.Update) and it can get out.
        /// </summary>
        private static void TouchedReactor(Character c, State s, double now)
        {
            if (c.SelectedItem?.GetComponent<Reactor>() is not Reactor reactor)
            {
                s.SelectedAt = double.NegativeInfinity;
                return;
            }
            if (!DamageControl.IsOverheatHand(c) || DamageControl.ReactorHand(reactor.Item) != c || Clear(reactor.Item)) { return; }
            if (double.IsNegativeInfinity(s.SelectedAt)) { s.SelectedAt = now; }
            // Vanilla has run the controls for this bot (ReactorBase.CrewAIOperate sets LastAIUser; a skilled bot switches
            // the automatic control off then): letting go within reach now switches it back on. Not later than TouchLimit.
            if ((reactor.LastAIUser != c && now - s.SelectedAt < TouchLimit) || Verdict(c, reactor) == TouchVerdict.Stay) { return; }
            c.SelectedItem = null;
            s.SelectedAt = double.NegativeInfinity;
            s.Released = now;
            touches++;
            Log.Line($"[CWP 火場] {c.Name} 碰過 {reactor.Item.Name} 的控制台（火焰範圍內）→ 放開，交給自動控溫，馬上退開", Color.LightBlue);
        }

        /// <summary>For cwp_status.</summary>
        internal static string Summary() =>
            !Settings.Enabled ? "火場安全：關閉" :
            $"火場安全：撤離 {escapes} 次、不派去 {refusals} 次、碰一下交給自動控溫 {touches} 次、撐不住留在外面 {holds} 次｜撤離中 {leaving.Count} 人｜圍堵中 {containing.Count} 間、圍堵撤出 {evacuated} 人、判定翻轉 {flips} 次";

        /// <summary>A bot under orders is kept out of the fire it left (<see cref="AIObjectiveLeaveFire"/>), for cwp_status.</summary>
        internal static void HeldForLife() => holds++;

        /// <summary>For the test harness: the escape taking this bot out of the flames right now (null: none).</summary>
        internal static AIObjectiveLeaveFire EscapeOf(Character c) => c != null && states.TryGetValue(c, out var s) ? s.Escape : null;

        /// <summary>For the test harness: how often the reactor's hand touched the controls in the flames this round.</summary>
        internal static int Touches => touches;

        /// <summary>For the test harness: what decided the bot's last escape (預測, 原版找安全處往火裡帶, 已在範圍內, 超時, 撐不住…).</summary>
        internal static string EscapeReason(Character c) => c != null && states.TryGetValue(c, out var s) ? s.Why : "";
    }
}
