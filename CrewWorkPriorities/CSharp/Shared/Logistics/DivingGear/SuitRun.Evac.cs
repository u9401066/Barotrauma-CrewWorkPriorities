// contract 2.22.3 C0 (SPEC-2.22.3 §3.8); written by K3. Pressure evacuation: an unprotected bot leaves a room before the
// crew-known ETA to lethal pressure (ETA < walk-out + evacmargin, APPROX A16), as a Life stake on the pinned SuitUp offer
// (DivingGear.Board); the run itself stays the suit run's (a suit, else a room to wait in, at EscapePriority through Urgent).
// A player's order holds the bot (one question to the player). <ShipFixes evacuate>, <ShipFixes evacmargin>; off: 2.22.2.
// Ref R26: Character.cs (pressure damage :3884-3918, PressureTimer :1290), Hull.cs (LethalPressure :277) @ v1.15.40.0.
// Ref R34: AIObjectiveManager.cs (CurrentOrders :79, CurrentOrder :83, ForcedOrder :95), Order.cs (OrderGiver :534,
// IsDismissal :522), Character.cs (IsPlayer :175) @ v1.15.40.0: whose order a bot is on.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The suit run's pressure evacuation (2.22.3 §3.8): when a bot must leave, what it gives up for it, and the round's counts.</summary>
    internal static partial class SuitRun
    {
        /// <summary>One bot's evacuation, from the second it was due until it no longer is.</summary>
        private sealed class Evac
        {
            /// <summary>The room it was in when it became due.</summary>
            public Hull Room;
            /// <summary>Game seconds it became due.</summary>
            public double Since;
            /// <summary>Seconds to spare at the last plan (the soonest room's clock less the walk out of it).</summary>
            public float Slack;
            /// <summary>Seconds to walk out of its room by the planned way (NaN: no way out known).</summary>
            public float WalkOut = float.NaN;
            /// <summary>The room it goes to now (null: none).</summary>
            public Hull Dest;
            /// <summary>It goes for a suit (else a room to wait in).</summary>
            public bool ToSuit;
            /// <summary>The destination's leg: seconds still in its own room after that turns deadly (0: out in time).</summary>
            public float DestLate;
            /// <summary>The player whose order holds it (null: none).</summary>
            public Character Giver;
            /// <summary>The way out is above the Life cap (HazardMap): the old rules go on while it is (judged again: recheck r4b-1).</summary>
            public bool Risky;
            /// <summary>The destination the way was last judged for (recheck r4b-1).</summary>
            public Hull RiskyDest;
            /// <summary>When the way was last judged (game seconds; recheck r4b-1).</summary>
            public double RiskyAt = double.NaN;
            /// <summary>Why there is no destination (null: there is one).</summary>
            public string NoDest;
            /// <summary>It was sent on its way (its other work given up).</summary>
            public bool Started;
            /// <summary>It left the room it became due in.</summary>
            public bool Moved;
            /// <summary>Its pressure clock ran before it got out (counted once).</summary>
            public bool Late;
            /// <summary>The player's order was counted for this episode.</summary>
            public bool Held;
            /// <summary>Since when the bot, still in its room, has had slack above margin + band (NaN: not now; review, pressure-2).</summary>
            public double ClearSince = double.NaN;
            /// <summary>2.22.6 (§3.8): the casualty lease kept through the evacuation, and its patient (null: none).</summary>
            public BoardLease Carry;
            /// <summary>The patient dragged out with the bot (stays set for the line and the log once the carry ends).</summary>
            public Character Carried;
        }

        /// <summary>
        /// APPROX A16 (2.22.3 review, pressure-2 / experience-4): an episode started stays while the bot is still in its room
        /// and the room turns deadly, until its slack has stayed this many seconds above evacmargin for <see cref="EvacHold"/>:
        /// the clock moves by a few seconds with pumps, doors and the inflow's sample, and the bot must not turn back and forth.
        /// </summary>
        private const float EvacBand = 10f;
        /// <summary>APPROX A16: seconds the slack must stay above margin + band before an episode in the room ends.</summary>
        private const double EvacHold = 3.0;
        /// <summary>APPROX A16: seconds after which a risky way out is judged again before the bot starts (recheck r4b-1).</summary>
        private const double RiskAgain = 3.0;

        /// <summary>The bots due to evacuate now.</summary>
        private static readonly Dictionary<Character, Evac> evacs = new Dictionary<Character, Evac>();
        /// <summary>The (bot, room, ordered) lines said once each this round.</summary>
        private static readonly HashSet<(Character, Hull, bool)> evacTold = new HashSet<(Character, Hull, bool)>();
        /// <summary>The (bot, room, ordered) key lines written once each this round (later ones are detail lines; review, experience-4).</summary>
        private static readonly HashSet<(Character, Hull, bool)> evacLogged = new HashSet<(Character, Hull, bool)>();
        /// <summary>
        /// The round's people (review, experience-4: people, not episodes): sent, out in time, too late (wins over in time),
        /// the danger over before they had to move, held by a player's order.
        /// </summary>
        private static readonly HashSet<Character> evacSent = new HashSet<Character>(), evacInTime = new HashSet<Character>(),
            evacTooLate = new HashSet<Character>(), evacCleared = new HashSet<Character>(), evacHeld = new HashSet<Character>();

        /// <summary>Round start: no episodes, no counts.</summary>
        private static void ResetEvac()
        {
            evacs.Clear();
            evacTold.Clear();
            evacLogged.Clear();
            foreach (var set in new[] { evacSent, evacInTime, evacTooLate, evacCleared, evacHeld }) { set.Clear(); }
            ResetCarry();
        }

        /// <summary>A key line the first time for this (bot, room, ordered) this round, a detail line after.</summary>
        private static void EvacLog(Character c, Hull room, bool ordered, string text, Color color)
        {
            if (evacLogged.Add((c, room, ordered))) { Log.Key(LogArea.Damage, text, color); }
            else { Log.Detail(LogArea.Damage, text, color); }
        }

        /// <summary>The bot is due to evacuate this second (a player's order or a risky way included).</summary>
        internal static bool EvacDue(Character c) => On && c != null && evacs.ContainsKey(c);

        /// <summary>
        /// The bot evacuates: due, not held by a player's order, its way out within the Life cap, and the run has somewhere for
        /// it to go. Read by <see cref="Urgent"/> (the run at <see cref="EscapePriority"/>, the board's reflex) and DivingGear's
        /// SuitUp offer (the Life stake).
        /// </summary>
        internal static bool Evacuating(Character c) =>
            On && Fixes.Evacuate.On && c != null && evacs.TryGetValue(c, out var e) && e.Started && e.Giver == null && !e.Risky && e.Carry == null &&
            plans.TryGetValue(c, out var p) && p.Active;

        /// <summary>The seconds of the bot's walk out of its room by the planned way (0: unknown or not evacuating).</summary>
        internal static float EvacWalkOut(Character c) =>
            c != null && evacs.TryGetValue(c, out var e) && !float.IsNaN(e.WalkOut) && !float.IsInfinity(e.WalkOut) ? e.WalkOut : 0f;

        /// <summary>The bot's planned way goes through this opening (PressureDoors: a door on it stays open).</summary>
        internal static bool RouteCrosses(Character c, Gap gap) => On && c != null && gap != null && plans.TryGetValue(c, out var p) && p.Active && p.Route.Contains(gap);

        /// <summary>The room the plan leads to and the openings on the way (rebuilt every plan from that plan's routes).</summary>
        private static void Chart(Plan p, Dictionary<Hull, Leg> way)
        {
            p.Route.Clear();
            p.Dest = p.Suit != null ? Place(p.Suit) : p.Refuge;
            var h = p.Dest;
            for (int guard = 0; h != null && guard < 64 && way.TryGetValue(h, out var leg) && leg.Via != null; guard++)
            {
                p.Route.Add(leg.Via);
                h = leg.Prev;
            }
        }

        /// <summary>
        /// Due to evacuate (§3.8, evacuate on): its pressure clock runs, its room is crushing already (V21: 80), or its room
        /// turns deadly (a finite crew-known clock) with less than evacmargin to spare: the sooner of its room's clock less
        /// the walk out of it (by the planned way, else the quickest opening) and each planned room's clock less the time it
        /// leaves that room. <paramref name="walkOut"/>: that walk (+infinity: no way out).
        /// </summary>
        private static bool DueNow(Character c, Plan p, Dictionary<Hull, Leg> way, out float slack, out float walkOut)
        {
            slack = float.PositiveInfinity;
            walkOut = float.NaN;
            var here = c.CurrentHull;
            if (!Fixes.Evacuate.On || here == null) { return false; }
            float speed = EvacSpeed(c);
            float lethalHere = Lethal(here);
            var dest = p.Active ? (p.Suit != null ? Place(p.Suit) : p.Refuge) : null;
            walkOut = dest == here && p.Suit != null && !float.IsInfinity(p.Seconds) ? p.Seconds : WalkOut(way, here, dest, speed);
            if (!float.IsInfinity(lethalHere)) { slack = lethalHere - walkOut; }
            if (dest != null && dest != here) { slack = Math.Min(slack, RouteSlack(way, here, dest, p.Suit, speed)); }
            bool crushing = c.PressureTimer > 0f || here.LethalPressure >= DeadlyPressure;
            return crushing || (!float.IsInfinity(lethalHere) && slack < Fixes.EvacMargin.Value);
        }

        /// <summary>Seconds until the bot is out of <paramref name="here"/>: on the way to <paramref name="dest"/>, else through the nearest opening (+infinity: none).</summary>
        private static float WalkOut(Dictionary<Hull, Leg> way, Hull here, Hull dest, float speed)
        {
            var h = dest;
            for (int guard = 0; h != null && h != here && guard < 64 && way.TryGetValue(h, out var leg); guard++)
            {
                if (leg.Prev == here) { return Seconds(leg.Px, speed); }
                h = leg.Prev;
            }
            float best = float.PositiveInfinity;
            foreach (var leg in way.Values)
            {
                if (leg.Prev == here) { best = Math.Min(best, Seconds(leg.Px, speed)); }
            }
            return best;
        }

        /// <summary>The least seconds to spare among the planned rooms after its own: each room's clock less when the bot is out of it (the last: when it is at the suit or in the room).</summary>
        private static float RouteSlack(Dictionary<Hull, Leg> way, Hull here, Hull dest, Item suit, float speed)
        {
            float least = float.PositiveInfinity;
            var at = suit == null ? dest.WorldPosition : (suit.GetRootInventoryOwner() ?? suit).WorldPosition;
            float leave = Arrival(way, dest, at, speed, out _);
            var h = dest;
            for (int guard = 0; h != null && h != here && guard < 64 && way.TryGetValue(h, out var leg); guard++)
            {
                float lethal = Lethal(h);
                if (!float.IsInfinity(lethal)) { least = Math.Min(least, lethal - leave); }
                leave = Seconds(leg.Px, speed);
                h = leg.Prev;
            }
            return least;
        }

        /// <summary>
        /// The bot's episode this second: started when it becomes due (with the player whose order holds it); ended when it no
        /// longer is and it is out of its room (moved: in time), its room no longer turns deadly, or its slack stayed above
        /// evacmargin + <see cref="EvacBand"/> for <see cref="EvacHold"/> s (review, pressure-2: hysteresis).
        /// </summary>
        private static Evac Episode(Character c, bool due, float slack, double now)
        {
            evacs.TryGetValue(c, out var e);
            if (!due)
            {
                if (e == null) { return null; }
                var here = c.CurrentHull;
                // Review (pressure-4): out of its room before the episode ends: that is what "in time" means.
                if (here != e.Room) { e.Moved = true; }
                bool keep = Fixes.Evacuate.On && here != null && here == e.Room && !float.IsInfinity(Lethal(here));
                if (keep && slack >= Fixes.EvacMargin.Value + EvacBand)
                {
                    if (double.IsNaN(e.ClearSince)) { e.ClearSince = now; }
                    keep = now - e.ClearSince < EvacHold;
                }
                else if (keep) { e.ClearSince = double.NaN; }
                if (!keep)
                {
                    EvacOver(c, e, dead: false);
                    return null;
                }
                e.Giver = PlayerOrder(c);
                return e;
            }
            if (e == null) { evacs[c] = e = new Evac { Room = c.CurrentHull, Since = now }; }
            e.ClearSince = double.NaN;
            e.Giver = PlayerOrder(c);
            return e;
        }

        /// <summary>
        /// The player whose order the bot is on now (an order objective of its CurrentOrders given by a player, not a
        /// dismissal); null: none, a bot's or a forced order (those don't hold it: survival first, as 2.22.2's run).
        /// </summary>
        private static Character PlayerOrder(Character c)
        {
            if (c.AIController is not HumanAIController ai) { return null; }
            var manager = ai.ObjectiveManager;
            var current = manager.CurrentOrder;
            if (current == null || manager.ForcedOrder != null) { return null; }
            foreach (var order in manager.CurrentOrders)
            {
                if (order.Objective == current && !order.IsDismissal && order.OrderGiver is Character giver && giver.IsPlayer) { return giver; }
            }
            return null;
        }

        /// <summary>
        /// One second of a due bot's episode, after its plan: where it goes, a player's order (asked once, counted once), the
        /// way's risk before it starts (above the Life cap: the old rules), the start (its other work released, said once)
        /// and a pressure clock that runs before it is out (too late, once).
        /// </summary>
        private static void EvacTick(Character c, Plan p, Evac e, Dictionary<Hull, Leg> way, float slack, float walkOut)
        {
            if (e.Carry != null) { CarryTick(c, e); }
            e.Slack = slack;
            e.WalkOut = walkOut;
            e.Dest = p.Dest;
            e.ToSuit = p.Suit != null;
            e.DestLate = p.Dest != null && way.TryGetValue(p.Dest, out var leg) ? leg.Late : 0f;
            e.NoDest = !p.Active ? (p.Fallback ? "沒有來得及的潛水衣，也沒有走得到又撐得住的房間（交給原版）" : "還沒有計畫")
                : e.DestLate > StartGrace ? $"沒有能在 {Storage.HullName(e.Room)} 致命前走出去的去處（挑最好的一個）" : null;
            if (c.CurrentHull != e.Room) { e.Moved = true; }
            if (e.Giver != null)
            {
                if (!e.Held) { Hold(c, e); }
                return;
            }
            // 2.22.3 recheck (r4b-1): a risky way is judged again every RiskAgain s and for a new destination until the bot starts
            // (a fire put out or a crawler gone no longer keeps the old rules for the whole episode).
            double now = Timing.TotalTime;
            if (!e.Started && e.Dest != null && (!e.Risky || e.Dest != e.RiskyDest || now - e.RiskyAt >= RiskAgain))
            {
                bool risky = WayRisky(c, e.Dest, out string risk);
                if (risky && !e.Risky) { Log.Detail(LogArea.Damage, $"[CWP 撤離] {c.Name}：去 {Storage.HullName(e.Dest)} 的路太危險（{risk}）→ 照舊規則", Color.Orange); }
                else if (!risky && e.Risky) { Log.Detail(LogArea.Damage, $"[CWP 撤離] {c.Name}：去 {Storage.HullName(e.Dest)} 的路現在可以走了 → 撤離", Color.LightBlue); }
                (e.Risky, e.RiskyDest, e.RiskyAt) = (risky, e.Dest, now);
            }
            if (e.Risky) { return; }
            if (!e.Started && p.Active && e.Dest != null) { Start(c, e); }
            if (e.Started && !e.Late && c.PressureTimer > 0f)
            {
                e.Late = true;
                evacTooLate.Add(c);
                Log.Key(LogArea.Damage, $"[CWP 撤離] {c.Name}：{Storage.HullName(c.CurrentHull)} 來不及（已經在受水壓，還沒到 {Storage.HullName(e.Dest)}）", Color.Red);
            }
        }

        /// <summary>The way out above the Life cap for one life (HazardMap's route from the bot: the room it leaves isn't counted, APPROX A4), or a hard rule broken.</summary>
        private static bool WayRisky(Character c, Hull dest, out string why)
        {
            why = null;
            if (!Fixes.Risk.On || dest == c.CurrentHull) { return false; }
            var parts = HazardMap.Appraise(c, dest.ID, 0f, running: true, fireWork: false, out string block);
            if (block != null)
            {
                why = block;
                return true;
            }
            return !Risk.WithinCap(WorkClass.Life, Risk.Combine(parts), 1f, Weights.Default, out why);
        }

        /// <summary>A player's order holds the bot: counted once per bot, logged (a key line once per room), and the bot asks that player once per room.</summary>
        private static void Hold(Character c, Evac e)
        {
            e.Held = true;
            evacHeld.Add(c);
            string room = Storage.HullName(e.Room), n = $"{Math.Max(0f, Lethal(e.Room)):0}";
            EvacLog(c, e.Room, true, $"[CWP 撤離] {c.Name} 照玩家 {e.Giver.Name} 的命令留在 {room}（{LethalText(Lethal(e.Room))}）→ 只提醒", Color.Orange);
            if (!evacTold.Add((c, e.Room, true))) { return; }
            string line = Lines.Get("ship.evac.ordered", "[player]，[room]大約 [n] 秒後水壓致命，我還在照你的命令做，要我撤嗎？", ("player", e.Giver.Name), ("room", room), ("n", n));
            Speech.Say(c, Talk.Alert, Topic.Diving, line, "cwpevacorder", $"evacorder:{c.ID}:{e.Room?.ID ?? 0}", Speech.LifeWarning, 60f);
        }

        /// <summary>
        /// The bot is sent: every lease it holds but its own needs (pinned: its suit, its self-care) is released as Preempted
        /// "撤離" (a pinned lease is granted beside them, never instead), the line logged, and said once per room when it gave
        /// something up.
        /// </summary>
        private static void Start(Character c, Evac e)
        {
            e.Started = true;
            evacSent.Add(c);
            var dropped = EvacRelease(c, e);
            string room = Storage.HullName(e.Room), dest = Storage.HullName(e.Dest);
            string go = e.Carried != null ? $"帶著 {e.Carried.Name} 撤出（拖人走出去 {CarrySeconds(c, e):0} 秒）" : e.ToSuit ? $"去 {dest} 拿潛水衣" : $"躲到 {dest}";
            string why = c.PressureTimer > 0f || e.Room?.LethalPressure >= DeadlyPressure ? "已經是致命水壓"
                : $"{LethalText(Lethal(e.Room))}（走出去 {e.WalkOut:0} 秒，餘裕 {e.Slack:0} < {Fixes.EvacMargin.Value:0}）";
            string replaced = dropped.Count > 0 ? $"，取代 {string.Join("、", dropped.Select(l => l.Label))}" : "";
            EvacLog(c, e.Room, false, $"[CWP 撤離] {c.Name}：{room} {why} → {go}（人命 {(e.Carried != null ? 2 : 1)}{replaced}）", Color.Orange);
            if (e.Carried != null)
            {
                SayCarry(c, e, room);
                return;
            }
            if (dropped.Count == 0 || !evacTold.Add((c, e.Room, false))) { return; }
            string line = Lines.Get("ship.evac.going", "[room]大約 [n] 秒後水壓致命，我先撤到[dest]！", ("room", room), ("n", $"{Math.Max(0f, Lethal(e.Room)):0}"), ("dest", dest));
            Speech.Say(c, Talk.Report, Topic.Diving, line, "cwpevacgo", $"evacgo:{c.ID}:{e.Room?.ID ?? 0}", new Stake(Layer.Ship, 1f, 1f, 0f), 60f);
        }

        /// <summary>
        /// An episode ends (no longer due, out of the run, dead): sent and out of its room (or suited) → in time; dead before
        /// it was out → too late; still in its room alive and unsuited → the danger passed first.
        /// </summary>
        private static void EvacOver(Character c, Evac e, bool dead)
        {
            evacs.Remove(c);
            if (c.CurrentHull != e.Room) { e.Moved = true; }
            if (!e.Started || e.Giver != null || e.Risky || e.Late) { return; }
            if (dead)
            {
                evacTooLate.Add(c);
                Log.Key(LogArea.Damage, $"[CWP 撤離] {c.Name}：{Storage.HullName(e.Room)} 來不及（撤離途中死亡）", Color.Red);
                return;
            }
            if (e.Moved || HumanAIController.HasDivingSuit(c, 0f, requireOxygenTank: false)) { evacInTime.Add(c); }
            else { evacCleared.Add(c); }
        }

        /// <summary>The bot left the run (a suit on, dead, no longer managed or at home): its episode ends.</summary>
        private static void EvacGone(Character c)
        {
            if (c != null && evacs.TryGetValue(c, out var e)) { EvacOver(c, e, c.IsDead); }
        }

        /// <summary>Suiting up is over (no flood): every episode ends.</summary>
        private static void EvacAllOver()
        {
            foreach (var pair in evacs.ToList()) { EvacOver(pair.Key, pair.Value, pair.Key.IsDead); }
        }

        /// <summary>For the live check: every episode now (its room, destination, why none, the order, the risk, sent, since, the destination leg's lateness).</summary>
        internal static List<(Character Bot, Hull Room, Hull Dest, string NoDest, bool Ordered, bool Risky, bool Started, double Since, float DestLate)> Evacuations() =>
            evacs.Select(p => (p.Key, p.Value.Room, p.Value.Dest, p.Value.NoDest, p.Value.Giver != null, p.Value.Risky, p.Value.Started, p.Value.Since, p.Value.DestLate)).ToList();

        /// <summary>
        /// The round's line, in people ("撤離 N 人（及時 a、來不及 b、危險先解除 d）、照命令留下 c 人", 2.22.6: "；帶著傷患撤 c、放下傷患 dp（來得及卻放下 0）"; a person late once is late,
        /// one still on the way is in none of the brackets); null when nobody was sent or held.
        /// </summary>
        internal static string EvacRoundLine()
        {
            if (evacSent.Count + evacHeld.Count == 0) { return null; }
            int late = evacTooLate.Count(evacSent.Contains);
            int inTime = evacInTime.Count(b => evacSent.Contains(b) && !evacTooLate.Contains(b));
            int cleared = evacCleared.Count(b => evacSent.Contains(b) && !evacTooLate.Contains(b) && !evacInTime.Contains(b));
            // 2.22.6 (§10.2): the carried casualties, when any was kept or let go.
            string carry = CarriesKept + CarriesDropped > 0 ? $"；帶著傷患撤 {CarriesKept}、放下傷患 {CarriesDropped}（來得及卻放下 {DroppedInTime}）" : "";
            return $"撤離 {evacSent.Count} 人（及時 {inTime}、來不及 {late}、危險先解除 {cleared}）、照命令留下 {evacHeld.Count} 人{carry}";
        }
    }
}
