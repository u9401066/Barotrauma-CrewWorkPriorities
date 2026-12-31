using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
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

        /// <summary>
        /// No locker with room, or the trip failed: 30 s, 1, 2, 4, then 8 minutes before trying again. 2.22.5 (K4,
        /// &lt;ShipFixes suitdeadline&gt;): past the suit's stow deadline (<paramref name="capped"/>) always 30 s.
        /// </summary>
        private static void StowFailed(DiveState state, double now, bool capped = false)
        {
            state.NextStow = now + (capped ? StowRetryInterval : StowRetryInterval * (1 << Math.Min(state.StowFailures, 4)));
            state.StowFailures++;
        }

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
            NoteWorn(character, suit, now);
            if (state.Stow != null)
            {
                if (manager.Objectives.Contains(state.Stow))
                {
                    // Water coming in (or a dive) after all: keep it on. Not just for being in a wet room: the airlock
                    // is one, and that's where the suit lockers usually are.
                    bool cancel = suit != null && Endangered(ai, character);
                    // The locker filled up meanwhile: vanilla's move would leave the suit at its feet.
                    if (!cancel && suit != null && state.StowContainer?.Inventory != null &&
                        (!Storage.MayStoreOnCargo(state.StowContainer.Item, suit) || !state.StowContainer.Inventory.CanBePut(suit))) { cancel = true; }
                    if (cancel)
                    {
                        Executor.Trips.Drop(manager, state.Stow, TripEnd.Removed, "要繼續穿著或櫃子滿了");
                        state.Stow = null;
                        EndStowLease(state, LeaseEnd.Released);
                        StowFailed(state, now, PastDeadline(character, now));
                        reason = "取消（危險或櫃子滿了）";
                        return false;
                    }
                    // 2.21.0: the stow trip's lease kept, deferred for a gun post or a helm with a player outside.
                    reason = StowTrip(character, state, now) ? "收納中（先守崗位）" : "收納中";
                    return true;
                }
                if (suit != null && character.HasEquippedItem(suit)) { StowFailed(state, now, PastDeadline(character, now)); }
                else
                {
                    state.StowFailures = 0;
                    Log.Line($"[CWP] {character.Name}：潛水裝收好了", Color.LightGreen);
                }
                state.Stow = null;
                EndStowLease(state, suit != null && character.HasEquippedItem(suit) ? LeaseEnd.Released : LeaseEnd.Done);
            }
            if (suit == null) { reason = "沒穿"; return false; }
            if (Harbor.Carries(suit)) { reason = "正在搬這件"; return false; }
            if (suit.HasTag(Tags.DivingGearWearableIndoors) || !suit.IsInteractable(character)) { reason = "室內可穿"; return false; }
            // 2.22.5 (K4, suitdeadline): past the deadline the wait is 30 s at most.
            bool late = PastDeadline(character, now);
            if (late && state.NextStow > now + StowRetryInterval) { state.NextStow = now + StowRetryInterval; }
            if (now < state.NextStow)
            {
                NoteBackoff(character, state.NextStow - now, now);
                reason = $"退避中（{state.NextStow - now:0} 秒）";
                return false;
            }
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
            // 2.22.5 (K4, suitdeadline): past the deadline the nearest container with room that takes the suit will do.
            if (locker == null && late && NearestLocker(character, suit) is Item nearest)
            {
                locker = nearest;
                Log.Detail(LogArea.Logistics, $"[CWP 潛水衣] {character.Name}：過了收好期限，{suit.Name} 沒有自己的櫃子 → 改放最近的 {nearest.Name}", Color.LightBlue);
            }
            int index = 0;
            bool done = locker != null || Storage.Settings.Enabled;
            // <Storage enabled="false">: vanilla's own search, 100 containers a call.
            for (int i = 0; i < 64 && !done; i++) { done = HumanAIController.FindSuitableContainer(character, suit, ai.IgnoredItems, ref index, out locker); }
            if (locker?.GetComponent<ItemContainer>() is not ItemContainer container || !Storage.MayStoreOnCargo(locker, suit))
            {
                if (state.StowFailures == 0) { Log.Line($"[CWP] {character.Name}：用不到 {suit.Name} 了，但潛水衣櫃都滿了或打不開，先穿著（稍後再試）", Color.Orange); }
                StowFailed(state, now, late);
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
            Executor.Trips.Add(manager, move, new TripInfo(GearKind.Stow, $"收{suit.Name}", StowPriority, Cond.None));
            StowTrip(character, state, now);
            Log.Line($"[CWP] {character.Name}：已經用不到 {suit.Name}（沒有出艙命令、沒進水），收回 {locker.Name} @ {locker.CurrentHull?.DisplayName?.Value}", Color.LightBlue);
            Speech.Say(character, Talk.Chatter, Topic.Diving, $"用不到潛水衣了，我先收回{locker.Name}。", "cwpstowsuit", 120f);
            reason = "開始收納";
            return true;
        }

        /// <summary>
        /// 2.22.5 (K4, SPEC-2.22.5 §3.5; suitdeadline retired 2.22.9, always on): recovery's Suits item calls this when its run starts.
        /// Every suit a bot wears now that recovery counts (<see cref="Stowable"/>) gets the deadline
        /// <paramref name="quietSince"/> + &lt;ShipFixes suitminutes&gt; (an earlier one stays). The contract passes no incident
        /// time, so a suit worn since before the incident gets it too (it is unneeded all the same). Past it the stow's
        /// back-off is 30 s at most and the nearest container with room that takes the suit is accepted.
        /// </summary>
        internal static void StowDeadline(double quietSince)
        {
            double now = GameClock.Now;
            SweepWorn(now);
            double deadline = quietSince + Fixes.SuitMinutes.Value * 60.0;
            foreach (var pair in worn)
            {
                if (Stowable(pair.Key)) { pair.Value.Deadline = Math.Min(pair.Value.Deadline, deadline); }
            }
        }

        /// <summary>
        /// 2.22.5 (K4, §3.5): suits worn by bots, first seen worn at or after <paramref name="since"/>, that recovery waits
        /// for (<see cref="Stowable"/>; a player's suit is never counted: players are not assigned). Recovery's Suits item
        /// is Done at 0. Also says the deadline's Detail line once when it passes.
        /// </summary>
        internal static int WornSince(double since)
        {
            double now = GameClock.Now;
            SweepWorn(now);
            int n = 0, late = 0;
            double first = double.PositiveInfinity;
            foreach (var pair in worn)
            {
                if (!Stowable(pair.Key)) { continue; }
                if (pair.Value.Since >= since) { n++; }
                if (now < pair.Value.Deadline) { continue; }
                late++;
                first = Math.Min(first, pair.Value.Deadline);
            }
            if (late > 0 && first != deadlineSaid)
            {
                deadlineSaid = first;
                Log.Detail(LogArea.Logistics, $"[CWP 潛水衣] 平息 {Fixes.SuitMinutes.Value:0} 分鐘：還有 {late} 件沒收 → 改放最近的櫃子", Color.Orange);
            }
            return n;
        }

        /// <summary>2.22.5 (K4): a suit a bot wears: when it was first seen worn, its stow deadline, the last back-off seen.</summary>
        private sealed class WornSuit
        {
            /// <summary>When the suit was first seen on the bot (the stow check, or recovery's sweep).</summary>
            public double Since;
            /// <summary>Stow it by then (&lt;ShipFixes suitdeadline&gt;; +∞: none).</summary>
            public double Deadline = double.PositiveInfinity;
            /// <summary>The wait the stow check last found, and when (the live check: past the deadline at most 30 s).</summary>
            public double Backoff, BackoffAt = double.NegativeInfinity;
        }

        /// <summary>2.22.5 (K4): a deadline this long past is dropped (a suit kept on by an order doesn't keep the short wait for good).</summary>
        private const double DeadlineStale = 1800.0;
        /// <summary>2.22.5 (K4): the bots wearing a suit now, by what the stow check and recovery's sweep saw.</summary>
        private static Dictionary<Character, WornSuit> worn => Mine.worn;
        /// <summary>2.22.5 (K4): entries to drop after a sweep (reused).</summary>
        private static readonly List<Character> wornGone = new List<Character>();
        /// <summary>2.22.5 (K4): the deadline whose Detail line was said.</summary>
        private static ref double deadlineSaid => ref Mine.deadlineSaid;

        /// <summary>2.22.5 (K4): the bot wears <paramref name="suit"/> (first seen now) or none (forgotten).</summary>
        private static void NoteWorn(Character character, Item suit, double now)
        {
            if (suit == null || suit.HasTag(Tags.DivingGearWearableIndoors))
            {
                worn.Remove(character);
                return;
            }
            if (worn.TryGetValue(character, out var w))
            {
                if (now - w.Deadline > DeadlineStale) { w.Deadline = double.PositiveInfinity; }
                return;
            }
            if (worn.Count > 256) { worn.Clear(); }
            worn[character] = new WornSuit { Since = now };
        }

        /// <summary>2.22.5 (K4): the stow check found the bot waiting this long (the live check reads it).</summary>
        private static void NoteBackoff(Character character, double wait, double now)
        {
            if (!worn.TryGetValue(character, out var w)) { return; }
            w.Backoff = wait;
            w.BackoffAt = now;
        }

        /// <summary>2.22.5 (K4): every managed bot's heavy suit now; the gone and the dead are forgotten. No allocation.</summary>
        private static void SweepWorn(double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c == null || !c.IsBot || c.IsDead || c.Removed || c.Inventory == null || !Config.IsManagedBot(c)) { continue; }
                NoteWorn(c, c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear), now);
            }
            wornGone.Clear();
            foreach (var pair in worn)
            {
                if (pair.Key == null || pair.Key.Removed || pair.Key.IsDead || !pair.Key.IsBot) { wornGone.Add(pair.Key); }
            }
            foreach (var c in wornGone) { worn.Remove(c); }
            wornGone.Clear();
        }

        /// <summary>
        /// 2.22.5 (K4): a suit recovery waits for: a managed bot at home wearing it, not kept on by an order (the player's
        /// order wins), not rescuing or welding outside. Wet rooms and work that wants the suit still count (it is stowed
        /// when they are over). 2.22.5 recheck 2 (r2b-2): nor one <see cref="StowSuit"/> keeps on for as long as the
        /// reason lasts: the bot unconscious, low in oxygen, wounded or off duty (kept on until treated), or wearing the
        /// other home place's suit with no locker there to take it back to.
        /// </summary>
        private static bool Stowable(Character c)
        {
            if (c == null || c.Removed || c.IsDead || !c.IsBot || c.AIController is not HumanAIController ai) { return false; }
            if (!Loadout.AtHome(c) || OutsideRescue.IsRescuer(c) || WeldReach.OutsideWelder(c)) { return false; }
            if (c.IsIncapacitated || c.IsLowInOxygen || Casualty.IsWounded(c) || Triage.OffDuty(c)) { return false; }
            if (c.Inventory?.FindEquippedItemByTag(Tags.HeavyDivingGear) is Item suit && !Returnable(c, suit)) { return false; }
            return !OrderKeepsGear(ai.ObjectiveManager);
        }

        /// <summary>2.22.5 recheck 2: the suit can go to a locker from here (its home place's, or one there it can be carried back to), as StowSuit decides.</summary>
        private static bool Returnable(Character c, Item suit)
        {
            var home = HomeScope.Origin(suit);
            return HomeScope.MayStore(home, HomeScope.PlaceOf(c.Submarine)) || Ownership.ReturnContainer(c, suit, home) != null;
        }

        /// <summary>2.22.5 (K4): the bot's suit is past its stow deadline.</summary>
        private static bool PastDeadline(Character c, double now) =>
            worn.TryGetValue(c, out var w) && now >= w.Deadline && now - w.Deadline <= DeadlineStale;

        /// <summary>
        /// 2.22.5 (K4): the nearest container on the bot's sub that takes the suit by vanilla's own rule (vanilla
        /// HumanAIController.FindSuitableContainer, v1.15.40.0 HumanAIController.cs:1044-1108, Ref R60: access, room, no
        /// fabricator or deconstructor, the container's restrictions or the suit's preferred containers, a fallback
        /// locker last; the same score as Storage's label), not one someone carries. Null: none.
        /// </summary>
        private static Item NearestLocker(Character character, Item suit)
        {
            Item best = null;
            float bestDistance = float.MaxValue;
            foreach (var item in Item.ContainerItems)
            {
                if (item == null || item.Removed || item == suit || item.Submarine != character.Submarine || item.GetRootInventoryOwner() is Character || TakeGate.Keeps(item)) { continue; }
                if (Takes(item, suit, character) <= 0f) { continue; }
                float d = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (d >= bestDistance) { continue; }
                best = item;
                bestDistance = d;
            }
            return best;
        }

        /// <summary>2.22.5 (K4): vanilla FindSuitableContainer's score of <paramref name="item"/> for the suit (0: it won't do).</summary>
        private static float Takes(Item item, Item suit, Character character)
        {
            var container = item.GetComponent<ItemContainer>();
            if (container?.Inventory == null || !Storage.MayStoreOnCargo(item, suit) || !item.HasAccess(character) || !container.Inventory.CanBePut(suit)) { return 0f; }
            var root = item.RootContainer ?? item;
            if (root.GetComponent<Fabricator>() != null || root.GetComponent<Deconstructor>() != null) { return 0f; }
            if (!container.ShouldBeContained(suit, out bool restricted)) { return 0f; }
            if (restricted) { return 10f; }
            if (suit.IsContainerPreferred(container, out bool defined, out bool secondary)) { return !defined ? 1f : secondary ? 2f : 5f; }
            if (defined) { return item.HasTag(Tags.FallbackLocker) ? 0.5f : 0f; }
            return 1f;
        }

        /// <summary>
        /// 2.22.5 (K4, live check 查看): each suit past its deadline whose stow check, in the last 5 s, waited longer than the
        /// 30 s cap; <paramref name="late"/>: how many suits are past it.
        /// </summary>
        internal static void DeadlineProblems(List<string> wrong, out int late)
        {
            late = 0;
            double now = GameClock.Now;
            foreach (var pair in worn)
            {
                if (!PastDeadline(pair.Key, now)) { continue; }
                late++;
                var w = pair.Value;
                if (now - w.BackoffAt <= 5.0 && w.Backoff > StowRetryInterval + 1.0)
                {
                    wrong.Add($"{pair.Key.Name}：過了收好期限 {now - w.Deadline:0} 秒，退避還有 {w.Backoff:0} 秒（應 ≤ {StowRetryInterval:0}）");
                }
            }
        }
    }
}
