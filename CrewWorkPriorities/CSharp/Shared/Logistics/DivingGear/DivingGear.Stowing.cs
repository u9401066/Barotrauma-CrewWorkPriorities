using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Taking a suit off and putting it away.</summary>
    internal static partial class DivingGear
    {
        /// <summary>
        /// Orders that want the gear on even between their steps: preparing for an expedition (vanilla keeps it on while
        /// the order stands), escorting the player out, following someone, waiting where told.
        /// </summary>
        internal static bool OrderKeepsGear(AIObjectiveManager manager) =>
            manager.CurrentOrders.Any(o => o.Objective is AIObjective objective &&
                (objective is AIObjectiveEscort || objective is AIObjectivePrepare || objective.KeepDivingGearOnAlsoWhenInactive || objective.KeepDivingGearOn ||
                 (objective is AIObjectiveGoTo goTo && (goTo.Mimic || goTo.IsFollowOrder || goTo.IsWaitOrder))));

        /// <summary>No locker with room, or the trip failed: 30 s, 1, 2, 4, then 8 minutes before trying again.</summary>
        private static void StowFailed(DiveState state, double now)
        {
            state.NextStow = now + StowRetryInterval * (1 << Math.Min(state.StowFailures, 4));
            state.StowFailures++;
        }

        internal static string StowReason(Character character) => states.TryGetValue(character, out var state) ? state.StowReason : null;

        /// <summary>
        /// Takes the diving suit off once nothing needs it: an expedition order called off ("算了"), back aboard after a
        /// dive, the flood over. Vanilla only takes it off at a moment when no item is being moved, and tidying and
        /// reshelving keep one going most of the time, so a bot kept the suit on aboard and breathed its tanks dry
        /// ("this is my last oxygen tank") for minutes. Here a managed trip puts it into a suit locker (its home by the storage
        /// plan, <see cref="Storage.HomeFor"/>) as soon as nothing above <see cref="StowPriority"/> is due; the mask vanilla pockets itself.
        /// </summary>
        internal static bool TryStowSuit(AIObjectiveManager manager, Character character, double now)
        {
            bool result = StowSuit(manager, character, now, out string reason);
            if (states.TryGetValue(character, out var s)) { s.StowReason = reason; }
            return result;
        }

        private static bool StowSuit(AIObjectiveManager manager, Character character, double now, out string reason)
        {
            reason = "沒穿";
            if (character.Inventory == null || character.CurrentHull == null || character.AIController is not HumanAIController ai) { reason = "不在船艙"; return false; }
            var state = Get(character);
            var suit = character.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
            if (state.Stow != null)
            {
                if (manager.Objectives.Contains(state.Stow))
                {
                    // Water coming in (or a dive) after all: keep it on. Not just for being in a wet room: the airlock
                    // is one, and that's where the suit lockers usually are.
                    bool cancel = suit != null && Endangered(ai, character);
                    // The locker filled up meanwhile: vanilla's move would leave the suit at its feet.
                    if (!cancel && suit != null && state.StowContainer?.Inventory != null && !state.StowContainer.Inventory.CanBePut(suit)) { cancel = true; }
                    if (cancel)
                    {
                        Managed.Drop(manager, state.Stow, ManagedEnd.Removed, "要繼續穿著或櫃子滿了");
                        state.Stow = null;
                        EndStowLease(state, LeaseEnd.Released);
                        StowFailed(state, now);
                        reason = "取消（危險或櫃子滿了）";
                        return false;
                    }
                    // 2.21.0: the stow trip's lease kept, deferred for a gun post or a helm with a player outside.
                    reason = StowTrip(character, state, now) ? "收納中（先守崗位）" : "收納中";
                    return true;
                }
                if (suit != null && character.HasEquippedItem(suit)) { StowFailed(state, now); }
                else
                {
                    state.StowFailures = 0;
                    Log.Line($"[CWP] {character.Name}：潛水裝收好了", Color.LightGreen);
                }
                state.Stow = null;
                EndStowLease(state, suit != null && character.HasEquippedItem(suit) ? LeaseEnd.Released : LeaseEnd.Done);
            }
            if (suit == null) { reason = "沒穿"; return false; }
            if (suit.HasTag(Tags.DivingGearWearableIndoors) || !suit.IsInteractable(character)) { reason = "室內可穿"; return false; }
            if (now < state.NextStow) { reason = $"退避中（{state.NextStow - now:0} 秒）"; return false; }
            if (character.IsLowInOxygen || !Loadout.AtHome(character) || OutsideRescue.IsRescuer(character) || WeldReach.OutsideWelder(character)) { reason = "缺氧/不在自己船/救援或船外焊補中"; return false; }
            // Badly hurt or unfit by Neurotrauma's signs: the suit stays on until treated (in play a crewman in respiratory
            // trouble walked off to stow his suit at 54 while his own care ranked 47.5).
            if (Casualty.IsWounded(character) || Triage.OffDuty(character)) { reason = "傷勢嚴重，治療前不收"; return false; }
            if (NeedsGear(ai, character))
            {
                state.LastNeeded = now;
                reason = "需要潛水裝（進水/濕房間/缺氧/工作要穿）";
                return false;
            }
            double keep = StowDelay(character);
            if (now - state.LastNeeded < keep) { reason = $"剛用過（{keep - (now - state.LastNeeded):0} 秒後）"; return false; }
            // Mid-fight a breach can come any moment: off once it is over.
            if (WorldState.InCombat || WorldState.Boarded) { reason = "戰鬥中（隨時可能進水）先穿著"; return false; }
            if (OrderKeepsGear(manager)) { reason = "有出艙/陪同/跟隨/等待命令"; return false; }
            // Only what it is doing now: find safety and fix leaks sit in every bot's list all the time (priority 0) and
            // both say they keep diving gear on, so looking at the whole list kept every suit on for good (seen in a test).
            var doing = manager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).FirstOrDefault(o => o.KeepDivingGearOn || o is AIObjectiveFindDivingGear);
            if (doing != null || manager.Objectives.Any(o => o is AIObjectiveFindDivingGear && o.Priority > 0))
            {
                reason = $"工作要穿：{doing?.Identifier.Value ?? "find diving gear"}";
                return false;
            }
            Item locker = null;
            var home = HomeScope.Origin(suit);
            if (!HomeScope.MayStore(home, HomeScope.PlaceOf(character.Submarine)))
            {
                // The other home place's suit (a station suit worn aboard): back to a locker there, only while the station
                // is joined and the sub can spare the walk; else it stays on (never into this place's lockers).
                locker = Ownership.ReturnContainer(character, suit, home);
                if (locker == null)
                {
                    reason = $"這套是{HomeScope.PlaceName(home)}的，等能回{HomeScope.PlaceName(home)}時再收";
                    return false;
                }
            }
            // Its home by the storage plan (2.20.7: the suit lockers the other suits go to; the ownership boundary is inside it).
            locker ??= Storage.HomeFor(suit, character)?.Item;
            int index = 0;
            bool done = locker != null || Storage.Settings.Enabled;
            // <Storage enabled="false">: vanilla's own search, 100 containers a call.
            for (int i = 0; i < 64 && !done; i++) { done = HumanAIController.FindSuitableContainer(character, suit, ai.IgnoredItems, ref index, out locker); }
            if (locker?.GetComponent<ItemContainer>() is not ItemContainer container)
            {
                if (state.StowFailures == 0) { Log.Line($"[CWP] {character.Name}：用不到 {suit.Name} 了，但潛水衣櫃都滿了或打不開，先穿著（稍後再試）", Color.Orange); }
                StowFailed(state, now);
                reason = "沒有空的潛水衣櫃";
                return false;
            }
            var move = new AIObjectiveMoveItem(character, suit, manager, null, container)
            {
                // Can't put it in: keep wearing it rather than leave it on the floor.
                DropIfFails = false,
                Equip = false
            };
            // What came off for the suit (body armour in the same slot) goes back on, as vanilla does after its own stow.
            move.Completed += ai.ReequipUnequipped;
            move.Abandoned += ai.ReequipUnequipped;
            state.Stow = move;
            state.StowContainer = container;
            Managed.Add(manager, move, new ManagedInfo(GearKind.Stow, $"收{suit.Name}", StowPriority, Cond.None));
            StowTrip(character, state, now);
            Log.Line($"[CWP] {character.Name}：已經用不到 {suit.Name}（沒有出艙命令、沒進水），收回 {locker.Name} @ {locker.CurrentHull?.DisplayName?.Value}", Color.LightBlue);
            Speech.Say(character, Talk.Chatter, Topic.Diving, $"用不到潛水衣了，我先收回{locker.Name}。", "cwpstowsuit", 120f);
            reason = "開始收納";
            return true;
        }

        /// <summary>
        /// 2.22.5 (C0; K4, SPEC-2.22.5 §3.5, &lt;ShipFixes suitdeadline&gt;): every suit a bot donned since the incident gets the
        /// deadline <paramref name="quietSince"/> + suitminutes; past it the ladder is capped at 30 s and the nearest container
        /// with room is accepted (called by recovery's Suits probe when its run starts). C0: nothing.
        /// </summary>
        internal static void StowDeadline(double quietSince)
        {
        }

        /// <summary>2.22.5 (C0; K4, §3.5): suits worn by bots (never a player's) donned since <paramref name="since"/> (the Suits item's count). C0: 0.</summary>
        internal static int WornSince(double since) => 0;
    }
}
