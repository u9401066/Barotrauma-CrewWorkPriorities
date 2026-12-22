// contract 2.23.0 (C0). Owner after fan-out: K4 (the body). The signature of Offer is frozen: K3 (cleaning) and K4 (hauling) call it.
// What a resident does by itself (its job's autonomous objectives, an assigned workstation as an order on top) is in Ref R244:
// nothing of it is changed here.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Idle people of our own station lending a hand with a station chore (2.23.0, &lt;HomeFixes stationhands&gt;): one objective for
    /// one dweller who has no workstation and is idling, below every order and emergency of theirs, withdrawn at any alert. They
    /// never touch the sub, a player's things, medicine or weapons (<see cref="MayTouch"/>); a cleaner may use the ethanol the station has to spare (Cleaning.Supply).
    /// </summary>
    internal static class StationHands
    {
        /// <summary>The module: once a second the chores given out are started, followed and taken back.</summary>
        internal static Module Register() => new Module("哨站幫手") { Tick = (m, c) => Update(), Reset = Reset };

        /// <summary>One chore in a dweller's hands.</summary>
        private sealed class Hand
        {
            /// <summary>The chore's name (one dweller per tag).</summary>
            public string Tag;
            /// <summary>Who.</summary>
            public Character Who;
            /// <summary>The caller's objective.</summary>
            public AIObjective Run;
            /// <summary>It is in the dweller's list (added at the next safe point).</summary>
            public bool Started;
            /// <summary>When it was given.</summary>
            public double Since;
            /// <summary>When it was last the dweller's current work.</summary>
            public double BusyAt;
        }

        /// <summary>Dwellers helping at once at most.</summary>
        private const int MaxHands = 3;
        /// <summary>Something else of theirs came first for this long: the chore is taken back (seconds).</summary>
        private const double AwayFor = 30.0;
        /// <summary>One chore lasts this long at most.</summary>
        private const double Limit = 1200.0;
        /// <summary>A dweller who gave a chore back rests this long; a tag nobody could start waits as long.</summary>
        private const double RestFor = 60.0;

        /// <summary>
        /// A chore's rank: above vanilla's idling (1) and the residents' own tidying (about 3), so a chore begun is finished, and
        /// under every order (60 and more). Everything else of theirs goes first: <see cref="Rank"/>.
        /// </summary>
        private const float ChoreRank = 3.5f;

        /// <summary>The chores given out.</summary>
        private static readonly List<Hand> hands = new List<Hand>();
        /// <summary>Who rests until when.</summary>
        private static readonly Dictionary<Character, double> resting = new Dictionary<Character, double>();
        /// <summary>Tags that wait until when (their objective couldn't be built, or nobody was there).</summary>
        private static readonly Dictionary<string, double> waits = new Dictionary<string, double>();
        /// <summary>When the step is due.</summary>
        private static double nextStep;
        /// <summary>Chores taken this round.</summary>
        private static int taken;

        /// <summary>Round start: nobody helps.</summary>
        private static void Reset()
        {
            hands.Clear();
            resting.Clear();
            waits.Clear();
            nextStep = 0;
            taken = 0;
        }

        /// <summary>
        /// Offers one chore near <paramref name="near"/>; true: a dweller took it. <paramref name="tag"/> names the chore (one
        /// dweller per tag); <paramref name="ok"/> is the caller's own test of the dweller. <paramref name="make"/> is asked at once
        /// (null: nobody took it); its objective joins the dweller's list at the next safe point, within about a second, ranked by
        /// <see cref="Rank"/> whatever it says itself. The caller sees the end in its objective (taken back: abandoned and off the
        /// list) or in <see cref="Holder"/>. False: off, an alert, a recall, not at home, not in our station, or nobody idle.
        /// </summary>
        internal static bool Offer(string tag, Func<Character, AIObjectiveManager, AIObjective> make, Func<Character, bool> ok, Hull near)
        {
            double now = Timing.TotalTime;
            if (string.IsNullOrEmpty(tag) || make == null || near == null || near.Submarine != HomeScope.Station || WhyNot() != null) { return false; }
            if (hands.Count >= MaxHands || Holder(tag) != null || (waits.TryGetValue(tag, out double until) && now < until)) { return false; }
            Character best = null;
            float bestDistance = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Idle(c, now)) { continue; }
                float d = Math.Abs(c.WorldPosition.X - near.WorldPosition.X) + 3f * Math.Abs(c.WorldPosition.Y - near.WorldPosition.Y);
                if (d >= bestDistance || ok?.Invoke(c) == false) { continue; }
                best = c;
                bestDistance = d;
            }
            if (best == null)
            {
                waits[tag] = now + 5.0;
                return false;
            }
            var run = make(best, ((HumanAIController)best.AIController).ObjectiveManager);
            if (run == null)
            {
                waits[tag] = now + RestFor;
                return false;
            }
            hands.Add(new Hand { Tag = tag, Who = best, Run = run, Since = now, BusyAt = now });
            return true;
        }

        /// <summary>The dweller on this chore (null: nobody).</summary>
        internal static Character Holder(string tag)
        {
            foreach (var h in hands) { if (h.Tag == tag) { return h.Who; } }
            return null;
        }

        /// <summary>The caller takes its chore back.</summary>
        internal static void Withdraw(string tag, string why)
        {
            for (int i = hands.Count - 1; i >= 0; i--) { if (hands[i].Tag == tag) { TakeBack(hands[i], why); } }
        }

        /// <summary>
        /// A dweller may handle it: a plain thing of the station (not the sub's, not a player's, not medicine, a weapon, ammunition
        /// or a treasure), lying or stored in the station.
        /// </summary>
        internal static bool MayTouch(Item item) =>
            item != null && !item.Removed && item.Submarine == HomeScope.Station && HomeScope.Origin(item, quiet: true) != HomePlace.Sub &&
            (item.Prefab.Category & (MapEntityCategory.Medical | MapEntityCategory.Weapon | MapEntityCategory.Alien)) == 0 && !Weapons.IsWeapon(item) &&
            ItemCatalog.Of(item)?.TurretAmmo != true && !Ownership.PlayerTouched(item) && !Precious.IsPrecious(item) && !Precious.HasHome(item);

        /// <summary>Why nobody helps now (null: they may): the switch, an alert, trouble at home, a recall, away.</summary>
        private static string WhyNot() =>
            !Fixes.StationHands.On || !Config.Enabled || !Config.IsAuthority ? "stationhands 關了"
            : !HomeScope.Joined || HomeScope.Station == null || !HomeScope.IsHome(HomeScope.Station) ? "不在家"
            : StationAlarm.On || HomeScope.StationIntruders.Count > 0 ? "哨站警報"
            : HomeScope.Recall ? "要出港了"
            : HomeLoop.Stay == HomeMode.Busy ? "有狀況" : null;

        /// <summary>
        /// A dweller with nothing to do: one of the station's own people, on their feet, healthy, no order (a workstation is one), not
        /// a merchant or anyone else players come to talk to, not told to stay where they are, idling right now with free hands.
        /// </summary>
        private static bool Idle(Character c, double now)
        {
            if (!HomeScope.IsDweller(c) || c.IsPlayer || c.IsIncapacitated || c.IsEscorted || c.InWater || c.LockHands || c.Vitality < c.MaxVitality * 0.8f) { return false; }
            if (c.CampaignInteractionType != CampaignMode.InteractionType.None || c.SelectedItem != null || c.SelectedCharacter != null || c.HeldItems.Any()) { return false; }
            if (c.AIController is not HumanAIController ai || Holds(c) || (resting.TryGetValue(c, out double until) && now < until)) { return false; }
            var manager = ai.ObjectiveManager;
            return !manager.HasOrders() && manager.CurrentObjective is AIObjectiveIdle { Behavior: not AIObjectiveIdle.BehaviorType.StayInHull };
        }

        /// <summary>This dweller already helps.</summary>
        private static bool Holds(Character c)
        {
            foreach (var h in hands) { if (h.Who == c) { return true; } }
            return false;
        }

        /// <summary>Once a second (the per-bot hook, a safe point for another character's list): start, follow, take back.</summary>
        private static void Update()
        {
            if (hands.Count == 0) { return; }
            double now = Timing.TotalTime;
            if (!Cadence.Due(ref nextStep, now, 1.0)) { return; }
            for (int i = hands.Count - 1; i >= 0; i--)
            {
                try { Follow(hands[i], now); }
                catch (Exception e)
                {
                    ModLog.Error("StationHands.Update", e);
                    TakeBack(hands[i], "出錯");
                }
            }
        }

        /// <summary>
        /// A chore's priority in place of what its objective says (PriorityRules' postfix on vanilla's CalculatePriority): 0 while
        /// anything of the dweller's own but idling and tidying asks for them (a fire, someone hurt, intruders, a leak, a machine to
        /// refuel, their safety, a fight), else <see cref="ChoreRank"/>. False: not a chore. No allocation.
        /// </summary>
        internal static bool Rank(AIObjective objective, out float priority)
        {
            priority = 0f;
            if (hands.Count == 0 || objective == null) { return false; }
            foreach (var h in hands)
            {
                if (h.Run != objective) { continue; }
                // Vanilla's own 0 stands: where the objective isn't allowed.
                if (objective.Abandon || !objective.IsAllowed || WhyNot() != null) { return true; }
                foreach (var own in objective.objectiveManager.Objectives)
                {
                    if (own != objective && own is not (AIObjectiveIdle or AIObjectiveCleanupItems or AIObjectiveCleanupItem) && own.Priority > 1f) { return true; }
                }
                priority = ChoreRank;
                return true;
            }
            return false;
        }

        /// <summary>One chore's second.</summary>
        private static void Follow(Hand h, double now)
        {
            var manager = (h.Who.AIController as HumanAIController)?.ObjectiveManager;
            string why = WhyNot();
            if (why == null && (manager == null || !HomeScope.IsDweller(h.Who) || h.Who.IsIncapacitated)) { why = "幫不了忙了"; }
            if (why == null && manager.HasOrders()) { why = "有自己的工作了"; }
            if (why == null && now - h.Since > Limit) { why = "做太久"; }
            if (why != null) { TakeBack(h, why); return; }
            if (!h.Started) { Begin(h, manager); return; }
            // Vanilla rebuilds the whole list when an order ends (CreateAutonomousObjectives): then the chore is gone too.
            if (h.Run.IsCompleted) { TakeBack(h, "做完了"); return; }
            if (h.Run.Abandon || !manager.Objectives.Contains(h.Run)) { TakeBack(h, "做不下去"); return; }
            if (manager.CurrentObjective == h.Run) { h.BusyAt = now; }
            else if (now - h.BusyAt > AwayFor) { TakeBack(h, "在忙自己的事"); }
        }

        /// <summary>The objective added to the dweller's own list.</summary>
        private static void Begin(Hand h, AIObjectiveManager manager)
        {
            h.Started = true;
            // V1 grant: a resident's chore (they are never on the board; the offerer keeps the job off it meanwhile)
            manager.AddObjective(h.Run);
            WorkBoard.Rerank(h.Who);
            taken++;
            Journal.Note("哨站", $"居民 {h.Who.Name} 閒著，幫忙：{h.Tag switch { "bulkhaul" => "整箱搬空罐", "clean" => "打掃", _ => h.Tag }}");
        }

        /// <summary>The chore leaves the dweller; what it held is the offerer's to look after.</summary>
        private static void TakeBack(Hand h, string why)
        {
            hands.Remove(h);
            resting[h.Who] = Timing.TotalTime + RestFor;
            if (!h.Run.IsCompleted) { h.Run.Abandon = true; }
            var manager = (h.Who.AIController as HumanAIController)?.ObjectiveManager;
            if (manager != null && manager.Objectives.Contains(h.Run))
            {
                manager.Objectives.Remove(h.Run);
                WorkBoard.Rerank(h.Who);
            }
            Journal.Note("哨站", $"居民 {h.Who.Name} 的幫忙結束（{why}）");
        }

        /// <summary>cwp_status.</summary>
        internal static string Summary() => !Fixes.StationHands.On ? "哨站幫手：關閉"
            : $"哨站幫手：這回合幫過 {taken} 次{(hands.Count > 0 ? $"｜{string.Join("、", hands.Select(h => $"{h.Who.Name}（{h.Tag}）"))}" : "")}";
    }
}
