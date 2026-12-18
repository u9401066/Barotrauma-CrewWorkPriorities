using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The reactors: what they need, and whose hands they are in.</summary>
    internal static partial class DamageControl
    {
        /// <summary>When each reactor's hand was picked (it keeps the job a while).</summary>
        private static readonly Dictionary<Item, double> handSince = new Dictionary<Item, double>();

        public static ReactorNeed Need(Item reactor) => reactor != null && reactorNeeds.TryGetValue(reactor, out var need) ? need : ReactorNeed.None;

        /// <summary>Some reactor is overheating or not producing while power is needed.</summary>
        public static bool AnyReactorNeed => reactorNeeds.Values.Any(n => n != ReactorNeed.None);

        /// <summary>The one bot that should run this reactor right now (null = anyone / nobody needed).</summary>
        public static Character ReactorHand(Item reactor) => reactor != null && reactorHands.TryGetValue(reactor, out var hand) ? hand : null;

        /// <summary>The bot is the one running an overheating reactor.</summary>
        public static bool IsOverheatHand(Character character) => reactorHands.Any(p => p.Value == character && Need(p.Key) == ReactorNeed.Overheat);

        /// <summary>The bot is the one assigned to some reactor.</summary>
        public static bool IsReactorHand(Character character) => character != null && reactorHands.ContainsValue(character);

        /// <summary>Seconds since this reactor's hand was picked (infinite: it has none).</summary>
        internal static double HandSeconds(Item reactor) =>
            reactor != null && reactorHands.ContainsKey(reactor) && handSince.TryGetValue(reactor, out double since) ? Timing.TotalTime - since : double.PositiveInfinity;

        private static ReactorNeed Evaluate(Reactor reactor)
        {
            // A broken reactor is a repair job first.
            if (reactor.Item.Condition <= 0f) { return ReactorNeed.None; }
            // Under automatic control the reactor cools itself (and a bot of its own accord leaves that on), unless it
            // can't before the meltdown: then a hand goes, whose skill speeds the control up while it stands there, if
            // that is in time (Meltdown.AutoTooSlow, HandCoolSeconds).
            if (ShipFacts.IsOverheating(reactor)) { return reactor.AutoTemp && !Meltdown.AutoTooSlow(reactor) ? ReactorNeed.None : ReactorNeed.Overheat; }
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
                // 2.22.8 (K3, <BoardFixes reactorowner>): the hand is the reactor's single owner (or a bot ordered to run it);
                // PickHand's own pick is the legacy path.
                var hand = ReactorOwner.On ? OwnerHand(reactor) : PickHand(item, reactor, previous);
                if (hand == null) { continue; }
                if (hand != previous) { handSince[item] = Timing.TotalTime; }
                reactorHands[item] = hand;
                if (reactor.LastUserWasPlayer && WasPlayerSetter != null)
                {
                    // Only the player flag stops vanilla bots (AIObjectiveOperateItem, ReactorBase.CrewAIOperate). Clearing
                    // LastUser too (up to 2.17.1) set the temperature ranges to the narrowest (fire from 60, meltdown from
                    // 70) until the hand reached the controls.
                    WasPlayerSetter.Invoke(reactor, new object[] { false });
                    // 2.22.8 (C0, SPEC-2.22.8 §3.10): the I7 record of the reactor's writes (the hand took the controls over).
                    DeviceWrites.Record(item, ShipWrites.Reactor, ReactorOwner.On ? ReactorFuel.OwnerWriter : "接手", hand, true, Timing.TotalTime);
                    string why = need == ReactorNeed.Overheat ? $"過熱（溫度 {reactor.Temperature:0}）" : "沒有供電";
                    string range = OptimalRange(reactor) is Vector2 optimal ? $"，保留 {reactor.LastUser?.Name ?? "上一位"} 的溫度範圍（最佳 {optimal.X:0}–{optimal.Y:0}）" : "";
                    Log.Line($"[CWP] {item.Name}{why}，玩家不在控制台 → 交給 {hand.Name} 接手（只清「玩家用過」{range}）", Color.Orange);
                    Speech.Say(hand, Talk.Report, Topic.Damage, $"{item.Name}{why}，我來接手！", $"cwpreactor{item.ID}", 60f, fresh: true);
                }
            }
        }

        /// <summary>
        /// 2.22.8 (K3): the reactor's hand with the single owner on: a bot ordered to run it (a player's order always wins),
        /// else the owner lease's holder (null: no owner yet; the owner's offer is on the board).
        /// </summary>
        private static Character OwnerHand(Reactor reactor)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                foreach (var order in ai.ObjectiveManager.CurrentOrders)
                {
                    if (order.Objective is AIObjectiveOperateItem op && op.Component == reactor) { return c; }
                }
            }
            return ReactorOwner.Of(reactor.Item);
        }

        /// <summary>A fuel rod is aboard (the last scan's answer).</summary>
        internal static bool FuelAboard => fuelAboard;

        private static readonly FieldInfo OptimalField = AccessTools.Field(typeof(Reactor), "optimalTemperature");
        private static readonly FieldInfo AllowedField = AccessTools.Field(typeof(Reactor), "allowedTemperature");
        private static readonly FieldInfo MeltdownTimerField = AccessTools.Field(typeof(Reactor), "meltDownTimer");

        private static Vector2? OptimalRange(Reactor reactor) => OptimalField?.GetValue(reactor) is Vector2 v ? v : null;

        /// <summary>The temperature range the meltdown timer doesn't run in (vanilla's private allowedTemperature, by the last user's skill).</summary>
        internal static Vector2? AllowedRange(Reactor reactor) => AllowedField?.GetValue(reactor) is Vector2 v ? v : null;

        /// <summary>
        /// Seconds until the reactor melts down (infinite unless above its allowed temperature): vanilla's meltdown timer
        /// runs 1-2 per second by condition up to <see cref="Reactor.MeltdownDelay"/> (Reactor.UpdateFailures), switched off
        /// too until the temperature is back in range (2.18.0 review: switching it off ended the evacuation at once).
        /// </summary>
        public static float MeltdownSeconds(Reactor reactor)
        {
            if (reactor?.Item == null || reactor.Item.Condition <= 0f) { return float.PositiveInfinity; }
            if (AllowedField?.GetValue(reactor) is not Vector2 allowed || reactor.Temperature <= allowed.Y) { return float.PositiveInfinity; }
            float timer = MeltdownTimerField?.GetValue(reactor) is float t ? t : 0f;
            float rate = MathHelper.Lerp(2f, 1f, reactor.Item.MaxCondition > 0f ? reactor.Item.Condition / reactor.Item.MaxCondition : 1f);
            return Math.Max(0f, reactor.MeltdownDelay - timer) / rate;
        }

        /// <summary>
        /// The reactor's hand: skill first, whoever is at the controls stays. With fire safety, controls in the flames
        /// aren't for the badly hurt or the burnt, and nobody being taken out of the flames is picked while anyone else
        /// can be (2.17.1 picked anyone, and a reactor without a hand keeps the player's claim and melts down). With
        /// damage control dispatching, a reactor without power goes to a bot the dispatch can give the power job to.
        /// </summary>
        private static Character PickHand(Item item, Reactor reactor, Character previous)
        {
            Character best = null, held = null, spare = null;
            float bestScore = float.NegativeInfinity, spareScore = float.NegativeInfinity;
            bool safety = FireSafety.On;
            bool inFlames = safety && !FireSafety.Clear(item);
            bool dispatched = Dispatch.On && Need(item) == ReactorNeed.NoPower;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                // Someone ordered to run it is the hand.
                if (manager.CurrentOrders.Any(o => o.Objective is AIObjectiveOperateItem op && op.Component == reactor)) { return c; }
                if (!Config.IsManagedBot(c) || Config.GetProfile(c) == null) { continue; }
                var operate = manager.Objectives.OfType<AIObjectiveOperateItem>().FirstOrDefault(o => o.Component == reactor);
                if (operate == null) { continue; }
                // A room unsafe only for its fire: the hand goes if the controls are clear or it can touch them and get out
                // (otherwise only the fire-fighters, who ignore fire, could ever be picked).
                if (item.CurrentHull != null && ai.UnsafeHulls.Contains(item.CurrentHull) &&
                    !(safety && FireSafety.UnsafeOnlyForFire(c, item.CurrentHull) && FireSafety.HandMayOverride(c, reactor, Need(item) == ReactorNeed.Overheat)))
                {
                    continue;
                }
                // Vanilla bots below this skill never load fuel rods.
                if (reactor.AvailableFuel <= 0f && reactor.DegreeOfSuccess(c) <= RefuelSkill) { continue; }
                // Skill first; whoever is already at the controls stays; bots tied up by emergencies or orders come last.
                float score = reactor.DegreeOfSuccess(c);
                if (manager.CurrentObjective == operate) { score += 10f; }
                else if (manager.CurrentObjective != null && manager.CurrentObjective.Priority >= AIObjectiveManager.LowestOrderPriority) { score -= 5f; }
                if (c == previous) { score += 0.25f; }
                // The fire team only when nobody else can (it was the fire-fighters taking turns at the controls in the flames).
                if (safety && FireFighting.IsAssigned(c)) { score -= 20f; }
                // Its power job is only for the hand (Dispatch.Job.Designated): one the dispatch can't use only if nobody else.
                if (dispatched && !Dispatch.CanTake(c)) { score -= 15f; }
                score -= Vector2.Distance(c.WorldPosition, item.WorldPosition) / 20000f;
                // Fire safety, and out of a meltdown's blast (held there until it blows or cools): only if nobody else can. With
                // the controls in the flames, one just out of them neither (live run 128: the hand went back and forth between
                // two bots fresh from the flames, each sent back into a growing fire).
                if ((safety && (FireSafety.Escaping(c) || (inFlames && (FireSafety.FreshFromFire(c, item) || Casualty.IsWounded(c) || c.Vitality < FireSafety.Settings.FightVitality / 100f * c.MaxVitality)))) ||
                    Meltdown.Evacuating(c))
                {
                    if (score > spareScore)
                    {
                        spare = c;
                        spareScore = score;
                    }
                    continue;
                }
                // 2.21.0: the reactor warden is the hand only when nobody else can be (at the controls it would flip AutoTemp
                // and the reactor's mode; it has to stay free to swap the rod).
                if (ReactorFuel.IsWarden(c))
                {
                    if (score > spareScore)
                    {
                        spare = c;
                        spareScore = score;
                    }
                    continue;
                }
                if (c == previous) { held = c; }
                if (score > bestScore)
                {
                    best = c;
                    bestScore = score;
                }
            }
            // The hand keeps it a while (two fire-fighters took turns every 1-3 seconds), unless it no longer qualifies.
            if (safety && held != null && best != held && handSince.TryGetValue(item, out double since) && Timing.TotalTime - since < Dispatch.Settings.Hold &&
                !FireFighting.IsAssigned(held) && !(dispatched && !Dispatch.CanTake(held)))
            {
                return held;
            }
            return best ?? spare;
        }
    }
}
