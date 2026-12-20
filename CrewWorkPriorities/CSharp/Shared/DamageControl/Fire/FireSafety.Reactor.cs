using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fire safety at the reactor's controls: whether they are in the flames, whether its hand holds out to touch them
    /// and get out (or to stay and run them) as the flames will be when it gets there, how long a hand fresh from the
    /// flames is kept away, whether it may cross flames on its way to controls that are clear, and its priority for the job.
    /// </summary>
    internal static partial class FireSafety
    {
        /// <summary>No flame's reach (plus the standoff) comes within 50 px of the reactor's controls.</summary>
        internal static bool Clear(Item reactor)
        {
            if (!On || reactor == null) { return true; }
            float lo = reactor.WorldRect.X - 50f, hi = reactor.WorldRect.Right + 50f, y = reactor.WorldPosition.Y;
            foreach (var f in Fires())
            {
                if (f.Submarine != reactor.Submarine) { continue; }
                float reach = f.DamageRange + Settings.Standoff;
                if (f.WorldPosition.X - reach > hi || f.WorldPosition.X + f.Size.X + reach < lo) { continue; }
                var point = new Vector2(MathHelper.Clamp(f.WorldPosition.X + f.Size.X / 2f, lo, hi), y);
                if (f.IsInDamageRange(point, reach) && Reaches(f, point, reactor.CurrentHull, Settings.Standoff)) { return false; }
            }
            return true;
        }

        /// <summary>Whether the hand holds out long enough to touch the controls in the flames and get out (<see cref="TouchAndGo"/>), as it acts on it (<see cref="Settle"/>).</summary>
        internal static TouchVerdict Verdict(Character hand, Reactor reactor) => Verdict(hand, reactor, out _, out _, out _, out _);

        /// <summary>A verdict to go for the controls holds this long before the hand acts on it (one to stay away: at once).</summary>
        private const double VerdictHold = 1.5;
        /// <summary>A hand that touched the controls, or fled flames that haven't shrunk to this share of what it fled, isn't sent back for this long.</summary>
        private const double TouchedMemory = 30.0;
        private const float ShrunkShare = 0.7f;

        private static readonly Dictionary<Character, (TouchVerdict Held, TouchVerdict Pending, double Since, double Last)> settled =
            new Dictionary<Character, (TouchVerdict, TouchVerdict, double, double)>();

        /// <summary>
        /// The verdict a hand acts on (<paramref name="fresh"/>: the latest one): towards staying away (Wait &lt; Touch &lt;
        /// Stay) at once, towards going only once the same fresh verdict has held <paramref name="hold"/> seconds. Live run
        /// 128: the plan and the hand changed every few seconds as the verdict did. Checked by cwp:selftest.
        /// </summary>
        internal static (TouchVerdict Held, TouchVerdict Pending, double Since) Settle(TouchVerdict held, TouchVerdict pending, double since, TouchVerdict fresh, double now, double hold)
        {
            if (fresh <= held) { return (fresh, fresh, now); }
            if (fresh != pending) { return (held, fresh, now); }
            return now - since >= hold ? (fresh, fresh, now) : (held, pending, since);
        }

        private static TouchVerdict Verdict(Character hand, Reactor reactor, out float life, out float trip, out float width, out float cool)
        {
            var fresh = Fresh(hand, reactor, out life, out trip, out width, out cool);
            double now = Timing.TotalTime;
            // A hand not looked at for a while starts from what it is now.
            var (held, pending, since, _) = settled.TryGetValue(hand, out var s) && now - s.Last < 5.0 ? s : (fresh, fresh, now, now);
            (held, pending, since) = Settle(held, pending, since, fresh, now, VerdictHold);
            if (settled.Count > 64) { settled.Clear(); }
            settled[hand] = (held, pending, since, now);
            return held;
        }

        /// <summary>
        /// <see cref="TouchAndGo"/> for this hand: the flames reaching the controls as they will be once it gets there
        /// (grown for Meltdown.ReachSeconds, as vanilla grows them; live run 128: 199 px when the hand was sent, 315 px when
        /// it got there), those that will have reached them by then too, its way in and out through them, and (with a
        /// meltdown on its way) how long cooling takes with the hand staying at the controls (<paramref name="cool"/>: by
        /// hand, or the automatic control its skill speeds up, as vanilla runs them for it) or on the automatic control once
        /// it has let go, in the range its skill sets. A reactor that can't be saved any more (<see cref="Meltdown.Doomed"/>)
        /// is left to the blast; one whose flames the fire team has given up on (<see cref="Containing"/>, the doors being
        /// shut on them) is not walked into, only a hand already at the controls stays.
        /// </summary>
        private static TouchVerdict Fresh(Character hand, Reactor reactor, out float life, out float trip, out float width, out float cool)
        {
            var item = reactor.Item;
            var console = item.WorldPosition;
            bool there = hand.SelectedItem == item;
            float ahead = there ? 0f : Math.Min(Meltdown.ReachSeconds(hand, item), 30f);
            float burn = 0f, depth = 0f;
            bool contained = false;
            width = 0f;
            foreach (var f in Fires())
            {
                if (f.Submarine != item.Submarine || f.Hull == null) { continue; }
                bool now = f.IsInDamageRange(console, f.DamageRange) && Reaches(f, console, item.CurrentHull, 0f);
                var (l, r) = Grown(f, ahead);
                float w = r - l, reach = DamageRange(w);
                bool later = !now && ahead > 0f && f.Hull == item.CurrentHull && console.X >= l - reach && console.X <= r + reach;
                if (!now && !later) { continue; }
                burn += FlameBurn(w);
                width += w;
                depth = Math.Max(depth, hand.WorldPosition.X < console.X ? console.X - (l - reach) : r + reach - console.X);
                contained |= Containing(f.Hull);
            }
            float speed = hand.AnimController.GetCurrentSpeed(useMaxSpeed: true);
            float tOut = SecondsOut(depth, speed);
            trip = 2f * tOut - ReactTime + 1f;
            life = burn <= 0f ? float.PositiveInfinity : SecondsToDown(hand, burn * BurnFactor(hand), measured: Exposed(hand));
            cool = Meltdown.HandCoolSeconds(reactor, hand);
            if (Meltdown.Doomed(item) || (contained && !there)) { return TouchVerdict.Wait; }
            float meltdown = Meltdown.On ? DamageControl.MeltdownSeconds(reactor) : float.PositiveInfinity;
            return TouchAndGo(life, tOut - ReactTime, tOut, Settings.EscapeMargin, meltdown, Meltdown.ReachSeconds(hand, item), Meltdown.TouchCoolSeconds(reactor, hand), cool);
        }

        /// <summary>A flame's burn per second on a whole body at this width (<see cref="FlameBurn(FireSource)"/>).</summary>
        internal static float FlameBurn(float width) => (float)Math.Sqrt(Math.Min(500f, Math.Max(0f, width)));

        /// <summary>The flames reaching the controls now, px wide in all.</summary>
        private static float ConsoleFire(Item reactor)
        {
            float width = 0f;
            var console = reactor.WorldPosition;
            foreach (var f in Fires())
            {
                if (f.Submarine == reactor.Submarine && f.IsInDamageRange(console, f.DamageRange) && Reaches(f, console, reactor.CurrentHull, 0f)) { width += f.Size.X; }
            }
            return width;
        }

        /// <summary>
        /// The hand has just come out of the flames: being taken out, out less than <see cref="RetreatMemory"/> ago, or less
        /// than <see cref="TouchedMemory"/> ago while the flames at the controls are still at least <see cref="ShrunkShare"/>
        /// of what it fled. Live run 128: a hand out of the flames was picked again at once and sent back into a growing fire.
        /// </summary>
        internal static bool FreshFromFire(Character c, Item reactor) =>
            c != null && (Escaping(c) || (states.TryGetValue(c, out var s) && FreshFromFire(Timing.TotalTime - s.EscapedAt, s.FledWidth, reactor == null ? 0f : ConsoleFire(reactor))));

        /// <summary><see cref="FreshFromFire(Character, Item)"/> on numbers (seconds since it got out, the flames it fled and those at the controls now, px). Checked by cwp:selftest.</summary>
        internal static bool FreshFromFire(double ago, float fled, float now) =>
            ago < RetreatMemory || (ago < TouchedMemory && fled > 0f && now >= ShrunkShare * fled);

        /// <summary>The hand let go of the controls in the flames less than <see cref="TouchedMemory"/> ago (it waits for the automatic control).</summary>
        private static bool Touched(Character hand) => states.TryGetValue(hand, out var s) && Timing.TotalTime - s.Released < TouchedMemory;

        /// <summary>
        /// With the controls in the flames, the hand really goes for them: to stay, or to touch them once while it hasn't yet
        /// and isn't fresh from the flames. Live run 128: the meltdown plan named a hand "in time" whose priority for the
        /// reactor was 0 (it had touched already), and kept the others waiting on it. Checked by cwp:selftest (<see cref="Goes"/>).
        /// </summary>
        internal static bool WouldGo(Character hand, Reactor reactor) =>
            Settings.Touch && Goes(Verdict(hand, reactor), Touched(hand) || reactor.AutoTemp, FreshFromFire(hand, reactor.Item));

        internal static bool Goes(TouchVerdict verdict, bool touched, bool fresh) =>
            verdict == TouchVerdict.Stay || (verdict == TouchVerdict.Touch && !touched && !fresh);

        private static readonly Dictionary<Character, (double At, TouchVerdict Verdict, bool Fresh)> touchNotes = new Dictionary<Character, (double, TouchVerdict, bool)>();

        /// <summary>
        /// The overheat hand's priority for running the reactor: as usual with the controls clear of the flames, unless a
        /// meltdown is coming that it can't stop in time (<see cref="Meltdown.HandMayRun"/>); in them, only to touch them once
        /// (then 0 until they are clear again), to stay at them while that cools the reactor in time and it holds out, and not
        /// at all otherwise (it can help put the fire out first, or leaves the blast: <see cref="Meltdown"/>).
        /// </summary>
        internal static float OverheatPriority(Character hand, Reactor reactor, float normal)
        {
            if (!On) { return normal; }
            if (Clear(reactor.Item)) { return Meltdown.HandMayRun(hand, reactor) && WayToControls(hand, reactor, allow: true) ? normal : 0f; }
            float life = 0f, trip = 0f, width = 0f, cool = 0f;
            var verdict = TouchVerdict.Wait;
            if (Settings.Touch) { verdict = Verdict(hand, reactor, out life, out trip, out width, out cool); }
            // Already on the automatic control (someone touched them): touching them again hands nothing over.
            bool touched = Touched(hand) || reactor.AutoTemp;
            bool fresh = verdict == TouchVerdict.Touch && !touched && FreshFromFire(hand, reactor.Item);
            states.TryGetValue(hand, out var s);
            float result = Goes(verdict, touched, fresh) ? normal : 0f;
            // Staying: what it has been in the flames already, plus the cooling still to do and the way out (the burns are
            // still watched as anywhere: it leaves once it wouldn't hold out).
            if (verdict == TouchVerdict.Stay) { Allow(hand, (s != null && !double.IsNaN(s.Since) ? (float)(Timing.TotalTime - s.Since) : 0f) + trip + cool + 1f, reactor: true); }
            else if (result > 0f) { Allow(hand, trip + 0.5f, reactor: true); }
            double now = Timing.TotalTime;
            if (!touchNotes.TryGetValue(hand, out var note) || note.Verdict != verdict || note.Fresh != fresh || now - note.At > 15.0)
            {
                touchNotes[hand] = (now, verdict, fresh);
                float meltdown = Meltdown.On ? DamageControl.MeltdownSeconds(reactor) : float.PositiveInfinity;
                string when = float.IsPositiveInfinity(meltdown) ? "" : $"約 {meltdown:0} 秒後熔毀，";
                string what = verdict == TouchVerdict.Stay ? $"{when}有人在控制台約 {cool:0} 秒能降回範圍，{hand.Name} 留在控制台操作（撐得住約 {Show(life)} 秒，進出要 {trip:0.0} 秒）"
                    : verdict == TouchVerdict.Touch ? (touched ? (Touched(hand) ? $"{hand.Name} 已經碰過，等自動控溫" : $"已經在自動控溫，{hand.Name} 不用再去碰")
                        : fresh ? $"{hand.Name} 剛退出火場，火沒變小前不再去碰控制台"
                        : $"{when}{hand.Name} 碰一下交給自動控溫（到那裡時火約 {width:0}px，撐得住約 {Show(life)} 秒，進出要 {trip:0.0} 秒）")
                    : when.Length > 0 ? $"{when}{hand.Name} 來不及或撐不住（在控制台約 {cool:0} 秒、撐得住約 {Show(life)} 秒）→ 不去"
                    : "等火滅了再操作";
                Log.Line($"[CWP 火場] 反應爐控制台在火焰範圍內（火 {ConsoleFire(reactor.Item):0}px）→ {what}", Color.Orange);
            }
            return result;
        }

        private static readonly Dictionary<Character, (double At, bool Ok, float Seconds, bool Fire, double Noted)> crossings = new Dictionary<Character, (double, bool, float, bool, double)>();

        /// <summary>A crossing of the flames' reach is affordable: the bot holds out for it with <paramref name="margin"/> to spare (the blast escape's rule). Checked by cwp:selftest.</summary>
        internal static bool CrossOk(float life, float fireSeconds, float margin) => life - fireSeconds >= margin;

        /// <summary>
        /// The overheat hand's way to controls that are clear of the flames: free of them, or through a flame's reach that
        /// it holds out for with the escape margin and a second to spare (<see cref="CrossOk"/>; worked out twice a second
        /// by Meltdown.FireOnWay, the flames as they will be when it gets there). With <paramref name="allow"/> it is then
        /// allowed in the flames for what it has been in them, the rest of the crossing and a second; the burns are still
        /// watched (it leaves once it wouldn't hold out). Live run 135 (burn reactor run): the flames in the 48 px ladder
        /// room every way to K-01's reactor leads through; the exposure watch turned four hands back in turn as each
        /// stepped into the reach, and nobody got to the controls of a reactor 100 s from its meltdown.
        /// </summary>
        internal static bool WayToControls(Character hand, Reactor reactor, bool allow = false)
        {
            if (!On || hand == null || reactor?.Item?.CurrentHull == null || hand.SelectedItem == reactor.Item) { return true; }
            if (Escaping(hand)) { return false; }
            double now = Timing.TotalTime;
            if (!crossings.TryGetValue(hand, out var known) || now - known.At > 0.5 || now < known.At)
            {
                bool fire = Meltdown.FireOnWay(hand, reactor.Item.CurrentHull, out float px, out float burn);
                float seconds = fire ? Math.Max(0f, SecondsOut(px, hand.AnimController.GetCurrentSpeed(useMaxSpeed: true)) - ReactTime) : 0f;
                float life = fire ? SecondsToDown(hand, burn * BurnFactor(hand), measured: Exposed(hand)) : float.PositiveInfinity;
                bool ok = !fire || CrossOk(life, seconds, Settings.EscapeMargin + Meltdown.CrossSlack);
                // Said when it first comes up and when it changes (at most every 5 s).
                double noted = known.Noted;
                if (fire && (!known.Fire || now - known.At > 15.0 || (known.Ok != ok && now - noted > 5.0)))
                {
                    noted = now;
                    Log.Line($"[CWP 火場] 反應爐控制台在火焰範圍外，{hand.Name} 去的路上要穿過火約 {seconds:0.0} 秒、撐得住約 {Show(life)} 秒 → {(ok ? "穿過去操作" : "不去（等火小一點或換人）")}", Color.Orange);
                }
                if (crossings.Count > 64) { crossings.Clear(); }
                crossings[hand] = known = (now, ok, seconds, fire, noted);
            }
            if (allow && known.Ok && known.Fire)
            {
                var s = StateOf(hand);
                Allow(hand, (double.IsNaN(s.Since) ? 0f : (float)(now - s.Since)) + known.Seconds + 1f, reactor: true);
            }
            return known.Ok;
        }

        /// <summary>
        /// Vanilla gives the reactor 0 while its room is unsafe; the hand still goes, but in flames only when the
        /// controls are clear or (overheating) it can touch them and get out.
        /// </summary>
        internal static bool HandMayOverride(Character hand, Reactor reactor, bool overheat) =>
            !On || Clear(reactor.Item) || (overheat && Settings.Touch && Verdict(hand, reactor) != TouchVerdict.Wait);

        /// <summary>
        /// 2.22.8 review (reactor-power-1): the reactor's single owner may run <paramref name="reactor"/> although its room is in
        /// the bot's unsafe set: FireSafety is on, the room is unsafe only for its fire and the hand rule allows it
        /// (<see cref="HandMayOverride"/>, overheating when DamageControl says so). 2.22.7's PickHand rule, now for the owner.
        /// Recheck 2 (r2a-2): only for a reactor in trouble (a need: the owner cools or powers it up), as 2.22.7's PickHand; the
        /// Auto chore stays out of a burning room, and <see cref="ReactorIgnoreUnsafe"/> (which needs the need) agrees.
        /// </summary>
        internal static bool OwnerMayRunInFire(Character bot, Reactor reactor)
        {
            var room = reactor?.Item?.CurrentHull;
            if (!On || bot == null || room == null || !UnsafeOnlyForFire(bot, room)) { return false; }
            var need = DamageControl.Need(reactor.Item);
            return need != DamageControl.ReactorNeed.None && HandMayOverride(bot, reactor, need == DamageControl.ReactorNeed.Overheat);
        }

        /// <summary>
        /// 2.22.2 M4 (SPEC-2.22.2 §4 M4): the one postfix of AIObjective.get_IgnoreUnsafeHulls, an exemption table read in the
        /// base's registration order (the reactor's hand, the suit run, the rear aid). Each part only ever sets true, so
        /// the order changes nothing; each keeps its own try and switch.
        /// </summary>
        public static void ReactorIgnoreUnsafePostfix(AIObjective __instance, ref bool __result)
        {
            ReactorIgnoreUnsafe(__instance, ref __result);
            SuitRun.IgnoreUnsafePostfix(__instance, ref __result);
            RearAid.IgnoreUnsafeHullsPostfix(__instance, ref __result);
        }

        /// <summary>
        /// The reactor's hand goes into its room while that is unsafe only for its fire and the hand may go
        /// (<see cref="HandMayOverride"/>, the rule that gave it the job): to touch the controls in the flames, or to run
        /// them once clear while the room still burns elsewhere (vanilla's finding safety waits then: <see cref="RunsReactor"/>).
        /// Vanilla's go-to gives up on an unsafe room within 3 s for a bot without orders: the touch never happened (2.18.0
        /// review, live run 127: touches 0). Water, air, pressure and enemies still keep it out; its time in the flames
        /// stays bounded by <see cref="Allow"/> and the escape.
        /// </summary>
        private static void ReactorIgnoreUnsafe(AIObjective __instance, ref bool __result)
        {
            if (__result || __instance is not AIObjectiveOperateItem op || op.Component is not Reactor reactor || !On) { return; }
            try
            {
                var hand = op.character;
                var item = reactor.Item;
                var need = DamageControl.Need(item);
                if (hand == null || item?.CurrentHull == null || need == DamageControl.ReactorNeed.None || DamageControl.ReactorHand(item) != hand) { return; }
                if (UnsafeOnlyForFire(hand, item.CurrentHull) && HandMayOverride(hand, reactor, need == DamageControl.ReactorNeed.Overheat)) { __result = true; }
            }
            catch (Exception e) { ModLog.Error("FireSafety.ReactorIgnoreUnsafe", e); }
        }

        /// <summary>
        /// The hand is given the reactor (its priority above 0) with the controls clear of the flames, in its burning room
        /// that is unsafe only for its fire: vanilla's finding safety waits while it runs them (<see cref="ReactorTrip"/>).
        /// In the room it climbed past the job within a second and took the hand out, and back in once out (2.18.0
        /// review: no power, nobody at the controls). Only in that room or on the way through rooms safe for the hand;
        /// the flames are still watched as anywhere (the exposure time, the early escape), and air goes to vanilla first
        /// (<see cref="AirFirst"/>).
        /// </summary>
        internal static void RunsReactor(Character hand, Reactor reactor)
        {
            var room = reactor?.Item?.CurrentHull;
            if (!On || hand?.AIController is not HumanAIController ai || room == null) { return; }
            // Vanilla counts the fire of linked rooms as the room's own.
            bool burns = room.FireSources.Count > 0 || room.linkedTo.Any(e => e is Hull h && h.FireSources.Count > 0);
            if (!burns || !Clear(reactor.Item) || !UnsafeOnlyForFire(hand, room)) { return; }
            var at = hand.CurrentHull;
            if (at != room && !room.linkedTo.Contains(at) && (at == null || ai.UnsafeHulls.Contains(at))) { return; }
            StateOf(hand).RunUntil = Timing.TotalTime + AllowWindow;
        }
    }
}
