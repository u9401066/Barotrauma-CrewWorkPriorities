using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The reactors: what they need, and whose hands they are in.</summary>
    internal static partial class DamageControl
    {

        public static ReactorNeed Need(Item reactor) => reactor != null && reactorNeeds.TryGetValue(reactor, out var need) ? need : ReactorNeed.None;

        /// <summary>Some reactor is overheating or not producing while power is needed.</summary>
        public static bool AnyReactorNeed => reactorNeeds.Values.Any(n => n != ReactorNeed.None);

        /// <summary>The one bot that should run this reactor right now (null = anyone / nobody needed).</summary>
        public static Character ReactorHand(Item reactor) => reactor != null && reactorHands.TryGetValue(reactor, out var hand) ? hand : null;

        /// <summary>The bot is the one running an overheating reactor.</summary>
        public static bool IsOverheatHand(Character character) => reactorHands.Any(p => p.Value == character && Need(p.Key) == ReactorNeed.Overheat);

        /// <summary>The bot is the one assigned to some reactor.</summary>
        public static bool IsReactorHand(Character character) => character != null && reactorHands.ContainsValue(character);

        private static ReactorNeed Evaluate(Reactor reactor)
        {
            // A broken reactor is a repair job first.
            if (reactor.Item.Condition <= 0f) { return ReactorNeed.None; }
            // Under automatic control the reactor cools itself (and a bot wouldn't touch it anyway).
            if (ShipFacts.IsOverheating(reactor)) { return reactor.AutoTemp ? ReactorNeed.None : ReactorNeed.Overheat; }
            if (ShipFacts.IsProducing(reactor)) { return ReactorNeed.None; }
            // Another reactor already feeds the grid: leave the spare alone.
            if (ReactorOnline) { return ReactorNeed.None; }
            // Spent and no fuel rod aboard: nothing a bot could do there.
            if (reactor.AvailableFuel <= 0f && !fuelAboard) { return ReactorNeed.None; }
            // Under way on batteries with nobody having touched the reactor (not a deliberate shutdown by the player).
            bool underway = WorldState.UndockedFor >= UnderwayDelay && !reactor.LastUserWasPlayer;
            bool powerNeeded = Active || (Battery >= 0f && Battery < BatteryReserve) || underway;
            return powerNeeded ? ReactorNeed.NoPower : ReactorNeed.None;
        }

        /// <summary>
        /// Picks one bot per reactor in trouble (overheating, or not producing while the sub needs power), and
        /// releases the player's claim on it: vanilla bots never touch a reactor the player used last, even when
        /// the player has walked away and it's melting down.
        /// </summary>
        private static void ScanReactors()
        {
            reactorNeeds.Clear();
            foreach (var reactor in ShipFacts.Reactors)
            {
                var item = reactor.Item;
                var need = Evaluate(reactor);
                // Overheating shows on the reactor panel (and sets off the siren when critical); nobody looking, nobody knows.
                if (need == ReactorNeed.Overheat && !Awareness.Known(Awareness.Kind.Overheat, item)) { need = ReactorNeed.None; }
                reactorNeeds[item] = need;
                reactorHands.TryGetValue(item, out var previous);
                reactorHands.Remove(item);
                if (need == ReactorNeed.None || !Config.IsAuthority) { continue; }
                // The player is at the controls.
                if (Character.CharacterList.Any(c => c.IsPlayer && !c.IsDead && c.SelectedItem == item)) { continue; }
                var hand = PickHand(item, reactor, previous);
                if (hand == null) { continue; }
                reactorHands[item] = hand;
                if (reactor.LastUserWasPlayer && LastUserSetter != null)
                {
                    LastUserSetter.Invoke(reactor, new object[] { null });
                    if (reactor.LastUserWasPlayer) { WasPlayerSetter?.Invoke(reactor, new object[] { false }); }
                    string why = need == ReactorNeed.Overheat ? $"過熱（溫度 {reactor.Temperature:0}）" : "沒有供電";
                    DebugConsole.NewMessage($"[CWP] {item.Name}{why}，玩家不在控制台 → 交給 {hand.Name} 接手", Color.Orange);
                    Speech.Say(hand, Talk.Report, Topic.Damage, $"{item.Name}{why}，我來接手！", $"cwpreactor{item.ID}", 60f, fresh: true);
                }
            }
        }

        private static Character PickHand(Item item, Reactor reactor, Character previous)
        {
            Character best = null;
            float bestScore = float.NegativeInfinity;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                // Someone ordered to run it is the hand.
                if (manager.CurrentOrders.Any(o => o.Objective is AIObjectiveOperateItem op && op.Component == reactor)) { return c; }
                if (!Config.IsManagedBot(c) || Config.GetProfile(c) == null) { continue; }
                var operate = manager.Objectives.OfType<AIObjectiveOperateItem>().FirstOrDefault(o => o.Component == reactor);
                if (operate == null) { continue; }
                if (item.CurrentHull != null && ai.UnsafeHulls.Contains(item.CurrentHull)) { continue; }
                // Vanilla bots below this skill never load fuel rods.
                if (reactor.AvailableFuel <= 0f && reactor.DegreeOfSuccess(c) <= RefuelSkill) { continue; }
                // Skill first; whoever is already at the controls stays; bots tied up by emergencies or orders come last.
                float score = reactor.DegreeOfSuccess(c);
                if (manager.CurrentObjective == operate) { score += 10f; }
                else if (manager.CurrentObjective != null && manager.CurrentObjective.Priority >= AIObjectiveManager.LowestOrderPriority) { score -= 5f; }
                if (c == previous) { score += 0.25f; }
                score -= Vector2.Distance(c.WorldPosition, item.WorldPosition) / 20000f;
                if (score > bestScore)
                {
                    best = c;
                    bestScore = score;
                }
            }
            return best;
        }
    }
}
