using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The suit run's plan, once a second for the whole crew: who goes for which suit, who waits where, and the log.</summary>
    internal static partial class SuitRun
    {
        private const double UpdateInterval = 1.0;
        /// <summary>A suit already claimed stays its bot's unless the crew would have their suits this many seconds sooner in all.</summary>
        private const float Steal = 3f;
        /// <summary>From reaching it to wearing it (vanilla's TakeItem puts a suit on at once; a moment to open the cabinet).</summary>
        private const float PickupSeconds = 0.5f;
        /// <summary>A suit with no air costs this much more (it still keeps the pressure out).</summary>
        private const float NoAirSeconds = 3f;
        /// <summary>A suit vanilla wants bots to avoid (bot priority under 1: exosuits) or kept for a player counts this much later when sharing out.</summary>
        private const float LastResortSeconds = 5f;
        /// <summary>A claimed suit out of time this many plans in a row is let go (one plan's estimate can be off).</summary>
        private const int MaxStrikes = 2;
        /// <summary>On the way to its suit without getting this many px nearer for <see cref="NoProgress"/> s: that suit is left out a while.</summary>
        private const float ProgressPx = 50f;
        private const double NoProgress = 6.0;

        private static ref double nextUpdate => ref Mine.nextUpdate;

        /// <summary>The room a suit is in (a cabinet's, or the room of whoever has it).</summary>
        private static Hull Place(Item item) =>
            item.GetRootInventoryOwner() is Character owner ? owner.CurrentHull : (item.RootContainer ?? item).CurrentHull;

        private static string Where(Item item) => $"{item.Name}@{Storage.HullName(Place(item))}";

        /// <summary>
        /// A managed bot at home (its own sub, our station joined to it) that needs air and isn't protected from the pressure here (a suit fit for this depth
        /// on, or one vanilla still counts as protecting: review, a suit within 500 m of its limit made a bot hide). Bots the
        /// ration sent for a mask are planned too, but only for a room to wait in (<see cref="DivingGear.SuitYielded"/>).
        /// </summary>
        private static bool Needy(Character c) =>
            c.IsBot && !c.IsDead && c.NeedsAir && !c.IsImmuneToPressure && !c.IsProtectedFromPressure && Config.IsManagedBot(c) && WorldState.IsAvailable(c) &&
            Loadout.AtHome(c) && c.CurrentHull != null && !HumanAIController.HasDivingSuit(c, 0f, requireOxygenTank: false);

        private static void Update()
        {
            double now = GameClock.Now;
            if (!Cadence.DueNow(ref nextUpdate, now, UpdateInterval)) { return; }
            if (!DamageControl.SuitUp)
            {
                EvacAllOver();
                plans.Clear();
                return;
            }
            enterable.Clear();
            Sample(now);
            var needy = Character.CharacterList.Where(Needy).ToList();
            foreach (var gone in plans.Keys.Where(c => !needy.Contains(c)).ToList())
            {
                EvacGone(gone);
                plans.Remove(gone);
            }
            if (needy.Count == 0) { return; }
            var needySet = new HashSet<Character>(needy);
            var suits = Item.ItemList.Where(i => !i.Removed && i.Condition > 0f && i.HasTag(Tags.HeavyDivingGear) && Place(i) is Hull h && HomeScope.IsHome(h.Submarine) &&
                (i.GetRootInventoryOwner() is not Character owner || needySet.Contains(owner))).ToList();
            var deep = suits.Where(i => needy.Any(c => AIObjectiveFindDivingGear.IsSuitablePressureProtection(i, Tags.HeavyDivingGear, c))).ToList();
            if (deep.Count > 0) { suits = deep; }
            var seconds = new float[needy.Count, suits.Count];
            var costs = new float[needy.Count, suits.Count];
            var reasons = new string[needy.Count, suits.Count];
            var held = new int[needy.Count];
            var ways = new List<Dictionary<Hull, Leg>>();
            for (int b = 0; b < needy.Count; b++)
            {
                var c = needy[b];
                if (!plans.TryGetValue(c, out var p)) { plans[c] = p = new Plan { ProgressAt = now, FetchedAt = now }; }
                foreach (var gone in p.Rejected.Where(x => x.Value <= now).Select(x => x.Key).ToList()) { p.Rejected.Remove(gone); }
                foreach (var gone in p.Avoid.Where(x => x.Value <= now).Select(x => x.Key).ToList()) { p.Avoid.Remove(gone); }
                var way = Routes(c, Settings.Margin);
                ways.Add(way);
                p.Feasible.Clear();
                held[b] = -1;
                bool rationed = DivingGear.SuitYielded(c);
                if (Fetching(c)) { p.FetchedAt = now; }
                // A claim holds while its bot goes for it (or has to): a bot busy elsewhere doesn't keep it from a crewmate.
                bool holds = Holds(Fetching(c), c.PressureTimer > 0f || Lethal(c.CurrentHull) < UrgentSeconds, now - p.FetchedAt);
                for (int s = 0; s < suits.Count; s++)
                {
                    float extra = 0f;
                    bool hard = true;
                    if (rationed)
                    {
                        seconds[b, s] = float.PositiveInfinity;
                        reasons[b, s] = "潛水衣不夠，讓給別人（戴面罩）";
                    }
                    else { seconds[b, s] = Option(c, p, suits[s], way, out reasons[b, s], out hard, out extra); }
                    if (!float.IsPositiveInfinity(seconds[b, s])) { p.Feasible.Add(suits[s]); }
                    if (suits[s] == p.Suit)
                    {
                        // One plan out of time is not enough to let a claimed suit go (unless it is taken or out for good).
                        if (!float.IsPositiveInfinity(seconds[b, s])) { p.Strikes = 0; }
                        else if (StrikeKeeps(hard, ++p.Strikes, MaxStrikes, !float.IsInfinity(p.Seconds)))
                        {
                            seconds[b, s] = p.Seconds;
                            p.Feasible.Add(suits[s]);
                        }
                        if (holds && !float.IsPositiveInfinity(seconds[b, s])) { held[b] = s; }
                    }
                    costs[b, s] = seconds[b, s] + extra + (p.Suit != null && !holds ? IdleSeconds : 0f);
                }
            }
            var assigned = Assign(costs, held, Steal);
            for (int b = 0; b < needy.Count; b++)
            {
                var c = needy[b];
                var p = plans[c];
                int s = assigned[b];
                // 2.22.3 (K3): due to evacuate (its room turns deadly within its walk out and evacmargin), judged on the plan it has.
                bool due = DueNow(c, p, ways[b], out float slack, out float walkOut);
                var e = Episode(c, due, slack, now);
                bool evac = e != null && e.Giver == null && !e.Risky;
                if (s >= 0) { Commit(c, p, suits[s], seconds[b, s], ways[b], suits, b, reasons, assigned, needy, now); }
                else { Shelter(c, p, ways[b], suits, b, reasons, assigned, needy, evac); }
                Chart(p, ways[b]);
                if (e != null) { EvacTick(c, p, e, ways[b], slack, walkOut); }
            }
        }

        /// <summary>
        /// When the bot would have this suit on (infinite: not in time, or not for it) and why not: someone else has it, it
        /// can't be taken, it was just left out (<paramref name="hard"/>: for now, whatever the time), no way there, its own
        /// room turns deadly before it is out of it, or the suit's room before it has it (<see cref="InTime"/>).
        /// <paramref name="extra"/>: seconds it counts later when sharing out (one vanilla wants bots to avoid, or kept for a player).
        /// </summary>
        private static float Option(Character c, Plan p, Item suit, Dictionary<Hull, Leg> way, out string why, out bool hard, out float extra)
        {
            why = null;
            hard = true;
            extra = 0f;
            var owner = suit.GetRootInventoryOwner();
            if (owner is Character other && other != c) { why = $"在 {other.Name} 身上"; return float.PositiveInfinity; }
            if (p.Rejected.ContainsKey(suit)) { why = "剛才走不通或拿不到"; return float.PositiveInfinity; }
            if (!Takeable(c, suit, owner)) { why = "拿不到（上鎖、留給指定的人、原版不讓 bot 拿或沒有權限）"; return float.PositiveInfinity; }
            // Our station's suits are for those in the station (2.20.6): a bot aboard keeps to the sub's.
            if (owner != c && !HomeScope.MayWear(suit, c)) { why = "是哨站的，留給在站裡的人"; return float.PositiveInfinity; }
            hard = false;
            // One it carries already is always the one to put on.
            if (owner == c) { return PickupSeconds; }
            var hull = Place(suit);
            float t = Arrival(way, hull, (owner ?? suit).WorldPosition, Speed(c), out _);
            if (float.IsPositiveInfinity(t))
            {
                why = "去的路上有房間會先致命、著火或過不去";
                return t;
            }
            bool own = hull == c.CurrentHull;
            if (!own && way.TryGetValue(hull, out var leg) && leg.Late > StartGrace)
            {
                why = $"出 {Storage.HullName(c.CurrentHull)} 前那裡就會致命";
                return float.PositiveInfinity;
            }
            t += PickupSeconds + (SuitChoice.Air(suit) < 10f ? NoAirSeconds : 0f);
            if (suit.Prefab.BotPriority < 1f || SuitChoice.KeptForPlayers(suit)) { extra = LastResortSeconds; }
            float lethal = Lethal(hull);
            if (!InTime(t, lethal, Settings.Margin, own))
            {
                why = $"走到前就會淹滿受壓（{LethalText(lethal)}，要 {t:0} 秒才拿得到）";
                return float.PositiveInfinity;
            }
            return t;
        }

        /// <summary>
        /// What vanilla's search would accept: not one vanilla keeps bots off (bot priority 0: a broken suit), not locked
        /// away or itself not to be touched (review: only its cabinet was looked at), not kept for someone, a cabinet the
        /// bot opens, not one an escort or a bag swap claimed.
        /// </summary>
        private static bool Takeable(Character c, Item suit, Entity owner)
        {
            if (suit.Prefab.BotPriority <= 0f) { return false; }
            if (owner is Character) { return true; }
            if (!suit.IsInteractable(c) || Armory.IsLocked(suit, c) || Precious.IsPrecious(suit) || !suit.HasAccess(c)) { return false; }
            if (Outfit.ReservedBy(suit) is Character by && by != c && !plans.ContainsKey(by)) { return false; }
            if (suit.Container != null && suit.Container.HasTag(Tags.DontTakeItems)) { return false; }
            if (owner is Item box && box != suit)
            {
                if (!box.IsInteractable(c)) { return false; }
                if (box.GetComponent<ItemContainer>() is ItemContainer container && !container.HasRequiredItems(c, addMessage: false)) { return false; }
            }
            return true;
        }

        private static void Commit(Character c, Plan p, Item suit, float seconds, Dictionary<Hull, Leg> way, List<Item> suits, int b, string[,] reasons,
            int[] assigned, List<Character> needy, double now)
        {
            var hull = Place(suit);
            Arrival(way, hull, (suit.GetRootInventoryOwner() ?? suit).WorldPosition, Speed(c), out float px);
            float lethal = Lethal(hull);
            if (p.Suit != suit)
            {
                commits++;
                string line;
                if (p.Suit != null)
                {
                    p.Switches++;
                    switches++;
                    line = $"換目標（第 {p.Switches} 次）：{Where(p.Suit)} {Dropped(c, p, p.Suit, suits, b, reasons, assigned, needy)} → 拿 {Where(suit)}";
                }
                else { line = $"{(p.Refuge != null ? "等到了，" : "")}拿 {Where(suit)}"; }
                var (worst, soonest) = Soonest(way, hull);
                string route = worst != null && worst != hull && !float.IsPositiveInfinity(soonest) ? $"；沿路最早致命：{Storage.HullName(worst)} {LethalText(soonest)}" : "";
                Log.Line($"[CWP 潛水裝] {c.Name}：{line}（走約 {(float.IsInfinity(px) ? 0f : px) / 100f:0} 公尺、約 {seconds:0} 秒拿到；那裡{LethalText(lethal)}{route}）" +
                    Passed(c, suit, suits, b, reasons, assigned, needy), Color.LightBlue);
                p.Suit = suit;
                p.Refuge = null;
                p.Fallback = false;
                p.Best = float.PositiveInfinity;
                p.ProgressAt = p.FetchedAt = now;
                p.Strikes = 0;
                DivingGear.SuitFound(c);
            }
            p.Seconds = seconds;
            p.Px = px;
            p.Lethal = lethal;
            p.RouteLethal = Soonest(way, hull).Lethal;
            Outfit.Reserve(suit, c, UpdateInterval * 3);
            // On its way (a diving gear search is what it does) without getting nearer by the path it walks: that suit is out a while.
            float left = PathLeft(c) ?? px;
            if (!Fetching(c) || left < p.Best - ProgressPx)
            {
                p.Best = left;
                p.ProgressAt = now;
            }
            else if (now - p.ProgressAt > NoProgress)
            {
                Reject(c, p, suit, $"{NoProgress:0} 秒沒有走近");
            }
        }

        /// <summary>A diving gear search is what the bot does right now.</summary>
        private static bool Fetching(Character c) =>
            c.AIController is HumanAIController ai && ai.ObjectiveManager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Any(o => o is AIObjectiveFindDivingGear) == true;

        /// <summary>The px left on the path the bot walks now (vanilla's, round what it goes round; null: none).</summary>
        private static float? PathLeft(Character c)
        {
            var path = (c.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            if (path == null || path.Unreachable || path.Finished || path.Nodes.Count == 0 || path.CurrentNode == null) { return null; }
            return path.GetLength(path.CurrentIndex) + Vector2.Distance(c.WorldPosition, path.CurrentNode.WorldPosition);
        }

        /// <summary>
        /// No suit in time for the bot: while its own room turns deadly within <see cref="DangerSeconds"/>, is over 60 %
        /// water or crushing it already, it waits in the room that stays survivable longest (the nearest other one when its
        /// own is about to crush it: <see cref="Refuge"/>), and takes a suit once one is in time again. Otherwise nothing is
        /// planned (CWP's trip and vanilla as before). 2.22.3 (K3, <paramref name="evac"/>: due to evacuate, no player's order):
        /// in danger whatever the clock, not its own room, and only rooms it reaches without staying in its own room after
        /// that turns deadly (when there are any).
        /// </summary>
        private static void Shelter(Character c, Plan p, Dictionary<Hull, Leg> way, List<Item> suits, int b, string[,] reasons, int[] assigned, List<Character> needy,
            bool evac)
        {
            var here = c.CurrentHull;
            float lethalHere = Lethal(here);
            bool danger = evac || lethalHere < DangerSeconds || c.PressureTimer > 0f || KnownWater(here) > 0.6f * here.Volume;
            string why = p.Suit != null ? $"{Where(p.Suit)} {Dropped(c, p, p.Suit, suits, b, reasons, assigned, needy)}" : Nearest(c, suits, b, reasons, assigned, needy);
            if (!danger)
            {
                if (p.Suit != null) { Log.Line($"[CWP 潛水裝] {c.Name}：{why}，沒有別的潛水衣來得及；這裡{LethalText(lethalHere)} → 先不去拿", Color.Orange); }
                p.Suit = null;
                p.Refuge = null;
                p.Fallback = false;
                return;
            }
            p.Suit = null;
            bool urgent = lethalHere < UrgentSeconds || c.PressureTimer > 0f;
            float speed = Speed(c);
            var rooms = new List<Hull>();
            var options = new List<(float Arrival, float Lethal, float Water, bool Here)>();
            // Evacuating: out of its own room in time when any room allows it (the Late-free rule, SPEC-2.22.3 §3.8).
            bool inTime = evac && way.Any(pair => pair.Key != here && pair.Value.Late <= StartGrace && Shelters(c, pair.Key) && !p.Avoid.ContainsKey(pair.Key));
            foreach (var pair in way)
            {
                if (p.Avoid.ContainsKey(pair.Key) || !Shelters(c, pair.Key)) { continue; }
                if (evac && (pair.Key == here || (inTime && pair.Value.Late > StartGrace))) { continue; }
                rooms.Add(pair.Key);
                options.Add((Arrival(way, pair.Key, pair.Key.WorldPosition, speed, out _), Lethal(pair.Key), KnownWater(pair.Key) / Math.Max(1f, pair.Key.Volume) * 100f, pair.Key == here));
            }
            // Keep the room it goes to while it still does (a plan a second doesn't send it back and forth).
            int kept = p.Refuge == null ? -1 : rooms.IndexOf(p.Refuge);
            int pick = kept >= 0 && !urgent && Refuge(new[] { options[kept] }, false) == 0 ? kept : Refuge(options, urgent);
            var refuge = pick >= 0 ? rooms[pick] : null;
            if (refuge == null)
            {
                // Said once when it starts (it was only said when a room to wait in was lost).
                if (!p.Fallback) { Log.Line($"[CWP 潛水裝] {c.Name}：拿不到潛水衣（{why}），也沒有走得到又撐得住的房間 → 交給原版（哪件都可以拿）", Color.Orange); }
                p.Fallback = true;
                p.Refuge = null;
                return;
            }
            p.Fallback = false;
            if (refuge == p.Refuge) { return; }
            p.Refuge = refuge;
            refuges++;
            string go = refuge == here ? $"留在 {Storage.HullName(refuge)}" : $"先到 {Storage.HullName(refuge)}（約 {options[pick].Arrival:0} 秒）";
            Log.Line($"[CWP 潛水裝] {c.Name}：拿不到潛水衣（{why}）→ {go}躲水壓（那裡{LethalText(options[pick].Lethal)}；這裡{LethalText(lethalHere)}）", Color.Orange);
        }
    }
}
