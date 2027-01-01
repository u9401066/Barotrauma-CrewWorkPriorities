using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>When to put one on, and who gets it when there aren't enough.</summary>
    internal static partial class DivingGear
    {
        /// <summary>
        /// Between full scans: water coming in sends a bot without a suit for one right away, and a trip vanilla dropped
        /// (given up on: no longer in the bot's list) is cleared and planned again now, not at the next full scan 5 s later
        /// (review: a suit the suit run had found in time waited that long). The bot's own room filling soon counts before
        /// the crew-wide alarm (<see cref="CheckOwn"/>).
        /// </summary>
        public static void FloodCheck(AIObjectiveManager manager, Character character, double now)
        {
            if (!Loadout.AtHome(character)) { return; }
            var state = Get(character);
            CheckOwn(character, state, now);
            if (!SuitsUp(DamageControl.SuitUpAt(character), now - state.OwnAt, OwnHold) || HumanAIController.HasDivingSuit(character)) { return; }
            if (state.Dive == null || !manager.Objectives.Contains(state.Dive)) { Ensure(manager, character, state, now); }
        }

        /// <summary>
        /// The bot's own room (with the rooms linked to it in the editor) fills from its known breaches, or its pool of dry
        /// rooms fills, within <see cref="OwnSoon"/> seconds: it suits up now, before the crew-wide alarm (that waits for 5 %
        /// water in a breached room; live run 128: the water of two holes in 槍炮庫 ran down the hatch, the alarm never came
        /// and the bot treated its cuts first). Held <see cref="OwnHold"/> seconds, so the bot keeps going for the suit once
        /// it has left the room, and for as long as its trip for the suit is under way while that room still fills soon: a
        /// suit more than 30 s away had the trip dropped half-way, and the bot went back to the room and set off again
        /// (2.18.0 review).
        /// </summary>
        private static void CheckOwn(Character character, DiveState state, double now)
        {
            var hull = character.CurrentHull;
            if (hull == null) { return; }
            bool own = DamageControl.OwnBreachSeconds(hull) < OwnSoon;
            bool here = own || DamageControl.PoolSeconds(hull) < OwnSoon;
            var room = state.OwnRoom;
            bool trip = !here && state.Dive != null && state.Dive is not AIObjectiveGetItem && room != null && room != hull && now - state.OwnAt < OwnHold;
            if (!OwnHolds(here, trip, trip && (DamageControl.OwnBreachSeconds(room) < OwnSoon || DamageControl.PoolSeconds(room) < OwnSoon))) { return; }
            state.OwnAt = now;
            if (!here) { return; }
            state.OwnRoom = hull;
            state.OwnBreach = own;
        }

        /// <summary>The own-room trigger holds: the room the bot is in fills soon, or its trip for a suit is under way and the room it left still does. Checked by cwp:selftest.</summary>
        internal static bool OwnHolds(bool hereFloods, bool tripUnderway, bool tripRoomFloods) => hereFloods || (tripUnderway && tripRoomFloods);

        /// <summary>Suit up: the crew-wide alarm, or the bot's own room flooding soon within the hold. Checked by cwp:selftest.</summary>
        internal static bool SuitsUp(bool crewWide, double sinceOwn, double hold) => crewWide || sinceOwn < hold;

        /// <summary>The bot's own room floods soon (or did within <see cref="OwnHold"/> seconds), whatever the crew-wide alarm says.</summary>
        internal static bool OwnFlood(Character character) =>
            character != null && states.TryGetValue(character, out var state) && GameClock.Now - state.OwnAt < OwnHold;

        /// <summary>
        /// This bot should be in a diving suit: the crew-wide alarm, our station's call to the people in it (2.20.6,
        /// <see cref="DamageControl.SuitUpAt"/>), or its own room (<see cref="OwnFlood"/>).
        /// </summary>
        internal static bool SuitUpFor(Character character) => DamageControl.SuitUpAt(character) || OwnFlood(character);

        /// <summary>Why this bot suits up, for the log and its line.</summary>
        private static string SuitReasonFor(DiveState state, Character character) =>
            DamageControl.SuitUp ? DamageControl.SuitReason : DamageControl.SuitUpAt(character) ? "哨站有人的地方在進水" : $"{Storage.HullName(state.OwnRoom)}{(state.OwnBreach ? "有破洞進水" : "一帶快淹滿")}";

        /// <summary>
        /// Flooding: get into a diving suit before the water arrives, and swap the oxygen tank before it runs dry.
        /// Vanilla only looks for gear once the bot's own room is flooding or out of air, often too late (lockers under
        /// water, path cut off), strips it again in the next dry room, and takes the suit off once the tank is empty
        /// instead of fetching a full one. A suit, unlike a mask, also lets the bot keep working in flooded rooms
        /// instead of fleeing them. No reachable suit -> a mask. Returns true while this takes the bot's managed slot.
        /// The tank is swapped at 25%, or below 50% once it would run dry within a minute (slow suits like the slipsuit
        /// need the head start), and a suited bot with nothing else to fetch picks up a spare tank so the swap is instant.
        /// </summary>
        public static bool Ensure(AIObjectiveManager manager, Character character, double now) => Ensure(manager, character, Get(character), now);

        /// <summary>Only an existing loader trip in safe air can finish before a precautionary suit search.</summary>
        internal static bool HoldForAmmo(bool boss, bool flooding, bool airSafe, bool dry, float roomClock, double left) =>
            boss && !flooding && airSafe && dry && float.IsPositiveInfinity(roomClock) && left > 0d;

        private static bool Ensure(AIObjectiveManager manager, Character character, DiveState state, double now)
        {
            Ration(now);
            CheckOwn(character, state, now);
            bool suitUp = SuitsUp(DamageControl.SuitUpAt(character), now - state.OwnAt, OwnHold);
            if (!suitUp) { state.AmmoHoldUntil = 0d; }
            bool yielded = rationed.Contains(character);
            if (state.Dive != null)
            {
                bool spare = state.Dive is AIObjectiveGetItem;
                // Someone who needs it more gets the suit: switch the trip to a mask right away.
                bool yieldSuit = yielded && state.DiveSuit;
                if (manager.Objectives.Contains(state.Dive))
                {
                    // The worn tank running out cuts a spare tank trip short: swapping comes first. A spare tank trip
                    // that never got its turn (busier work all along) stops blocking other restocking after a while.
                    bool dropSpare = spare && (TankRunningOut(character, state, now, out _, out _) ||
                        (now >= state.NextSpare && manager.CurrentObjective != state.Dive));
                    if (suitUp && !dropSpare && !yieldSuit)
                    {
                        // 2.21.0: the suit trip's lease kept, deferred for a seated gunner whose room has no flood clock.
                        SuitTrip(character, state, now);
                        return true;
                    }
                    manager.Objectives.Remove(state.Dive);
                }
                // The suit run decides for this bot: a trip given up on (the suit taken, the way failed, no suit in time) is
                // planned again in a moment, not traded for a mask for the rest of the flood (live run 128).
                else if (state.DiveSuit && !HumanAIController.HasDivingSuit(character) && !SuitRun.Owns(character)) { state.SuitUnavailable = true; }
                if (spare) { state.NextSpare = Math.Max(state.NextSpare, now + SpareRetryInterval); }
                else
                {
                    if (!HumanAIController.HasDivingGear(character) && !yieldSuit) { state.NextDive = now + (SuitRun.Owns(character) ? SuitRun.RetrySeconds : DiveRetryInterval); }
                    if (WornDivingGear(character, out float left) != null && left < TankFullCondition) { state.NextTank = now + DiveRetryInterval; }
                }
                state.Dive = null;
                EndSuitLease(state, HumanAIController.HasDivingSuit(character) ? LeaseEnd.Done : LeaseEnd.Released);
            }
            if (!suitUp)
            {
                state.SuitUnavailable = false;
                state.TankLevel = -1f;
                return false;
            }
            if (!character.NeedsAir) { return false; }
            bool lowTank = TankRunningOut(character, state, now, out Item gear, out float level) && now >= state.NextTank;
            bool needsSuit = !state.SuitUnavailable && !yielded;
            if (!lowTank)
            {
                // A spare tank only for the crew-wide alarm, not for one breached room; and only aboard (the sub's tanks are fetched from the sub).
                if (HumanAIController.HasDivingSuit(character)) { return DamageControl.SuitUp && Loadout.OnOwnSub(character) && FetchSpareTank(manager, character, state, now); }
                // A suit the suit run has found in time is fetched at once, whatever the retry wait.
                if ((!needsSuit && HumanAIController.HasDivingGear(character)) || (now < state.NextDive && SuitRun.Committed(character) == null)) { return false; }
            }
            // No suit in time: the bot waits in a room that stays survivable (SuitRun's AIObjectiveAirPocket) until one is.
            if (!lowTank && SuitRun.Waits(character)) { return false; }
            // Vanilla is already on it (the bot's own room is flooding). Its diving gear search only swaps an empty tank.
            if (!lowTank && (manager.Objectives.Any(o => o is AIObjectiveFindDivingGear) ||
                manager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Any(o => o is AIObjectiveFindDivingGear) == true))
            {
                return true;
            }
            // 2.22.9 (K4, §3.9): a kept evacuation carry in time comes first; the trip is added the moment it ends or runs out of time.
            if (HeldForCarry(character, state, lowTank, level, now)) { return false; }
            // Survival first: whatever the bot was fetching can wait. Boarded, the gun comes first (a few seconds away,
            // and without it the intruders kill as surely as the water), unless the bot is already short of air.
            var current = Executor.Trips.Active(manager, out var currentInfo);
            // A boss warning alone must not cancel the very box the guns are waiting for.
            // Recheck the room and the runner every pass. Changing rooms or retrying cannot renew the delay.
            if (current != null && currentInfo.Kind == GearKind.Load && character.CurrentHull is Hull room && Gunnery.BossActive)
            {
                bool airSafe = !lowTank && !character.IsLowInOxygen && character.OxygenAvailable >= 50f;
                bool dry = !character.AnimController.InWater && !character.AnimController.HeadInWater &&
                    character.PressureTimer <= 0f && room.LethalPressure <= 0f && room.WaterPercentage < 5f;
                if (state.AmmoHoldUntil <= 0d) { state.AmmoHoldUntil = now + 15d; }
                if (HoldForAmmo(Gunnery.BossActive, DamageControl.Flooding || DamageControl.Breaches > 0,
                    airSafe, dry, RoomClock(character), state.AmmoHoldUntil - now)) { return true; }
            }
            if (current != null && currentInfo.Kind is GearKind.Arm or GearKind.Ammo && WorldState.Boarded && !character.IsLowInOxygen) { return true; }
            if (current != null)
            {
                manager.Objectives.Remove(current);
                TaskSpawner.Forget(character, current);
            }
            if (lowTank)
            {
                var container = gear.GetComponent<ItemContainer>();
                var swap = new AIObjectiveToolFill(character, manager, container, null, TankFullCondition, Executor.Trips.DivePriority);
                state.Dive = swap;
                state.DiveSuit = false;
                Executor.Trips.Add(manager, swap, new TripInfo(GearKind.Dive, "換氧氣瓶", Executor.Trips.DivePriority, Cond.None));
                CheckTripAdded(character, state, lowTank, level);
                string eta = state.TankRate > 0f ? $"，約 {level / state.TankRate:0} 秒後用完" : "";
                string spare = HasSpareTank(character, container) ? "用身上的備用瓶" : "先去換氧氣瓶";
                Log.Line($"[CWP] {character.Name}：{gear.Name} 氧氣剩 {level:0}%{eta}，{spare}（不脫裝）", Color.LightBlue);
                Speech.Say(character, Talk.Chatter, Topic.Diving, $"{gear.Name}的氧氣剩 {level:0}%，{spare}。", "cwptank", 60f);
                return true;
            }
            string label = needsSuit ? "潛水衣" : "潛水面罩";
            state.Dive = new AIObjectiveFindDivingGear(character, needsSuit, manager, priorityModifier: 1f);
            state.DiveSuit = needsSuit;
            Executor.Trips.Add(manager, state.Dive, new TripInfo(GearKind.Dive, label, Executor.Trips.DivePriority, Cond.None));
            CheckTripAdded(character, state, lowTank, level);
            SuitTrip(character, state, now);
            string why = needsSuit ? "" : yielded ? "（潛水衣不夠，先讓給別人）" : "（拿不到潛水衣）";
            string reason = SuitReasonFor(state, character);
            bool alarm = DamageControl.SuitUpAt(character);
            if (!alarm) { ownTrips++; }
            Log.Line($"[CWP] {character.Name}：{reason}，先去穿{label}{why}{(alarm ? "" : "（全船警報還沒響）")}", Color.LightBlue);
            Speech.Say(character, Talk.Chatter, Topic.Diving, $"{reason}，我先去穿{label}{why}。", "cwpsuit", 60f);
            return true;
        }

        /// <summary>
        /// Fewer free suits aboard than bots without one during a flood: instead of everyone racing for the lockers
        /// (and whoever is nearest, often the least useful in the water, winning), the suits go to the reactor hand,
        /// then the welders by mechanical skill, then the medics; a bot already on its way keeps its claim. The rest
        /// take a mask at once and so stay out of deep water. Re-evaluated every couple of seconds, so a masked bot
        /// upgrades as soon as a suit frees up.
        /// </summary>
        private static void Ration(double now)
        {
            if (!Cadence.Due(ref nextRation, now, RationInterval)) { return; }
            rationed.Clear();
            if (!DamageControl.SuitUp)
            {
                rationNote = null;
                return;
            }
            var needy = Character.CharacterList.Where(c => c.IsBot && c.NeedsAir && !c.IsImmuneToPressure && Config.IsManagedBot(c) &&
                WorldState.IsAvailable(c) && Loadout.AtHome(c) && !SuitUnavailable(c) && !HumanAIController.HasDivingSuit(c)).ToList();
            if (needy.Count == 0) { return; }
            // A suit a needy bot already picked up (or wears without a tank) still counts as one of the free ones.
            var needySet = needy.ToHashSet();
            var suits = Item.ItemList.Where(i => !i.Removed && i.Condition > 0f && i.HasTag(Tags.HeavyDivingGear) && !HomeScope.NotOurs(i) &&
                HomeScope.IsHome(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine) &&
                (i.GetRootInventoryOwner() is not Character owner || needySet.Contains(owner))).ToList();
            if (needy.Count <= suits.Count)
            {
                rationNote = null;
                return;
            }
            var ranked = needy.OrderByDescending(c => SuitClaim(c, suits)).ToList();
            var masked = ranked.Skip(suits.Count).ToList();
            rationed.UnionWith(masked);
            string note = string.Join("、", masked.Select(c => c.Name).OrderBy(n => n));
            if (note == rationNote || now < lastRationNote + RationNoteInterval) { return; }
            rationNote = note;
            lastRationNote = now;
            string first = suits.Count == 0 ? "船上沒有空的潛水衣" : $"{string.Join("、", ranked.Take(suits.Count).Select(c => c.Name))} 先穿";
            Log.Line($"[CWP] 潛水衣不夠（{suits.Count} 件給 {needy.Count} 人）：{first}；{note} 改戴面罩", Color.LightBlue);
            Speech.Say(Speech.Anyone(), Talk.Report, Topic.Diving, $"潛水衣不夠（{suits.Count} 件給 {needy.Count} 人）：{first}，{note} 改戴面罩。", "cwpsuitration", 300f, crew: true);
        }

        /// <summary>Who needs a suit most: reactor hand, welders (by mechanical skill), medics; nearer suit breaks ties.</summary>
        private static float SuitClaim(Character c, List<Item> suits)
        {
            float claim = 0f;
            if (DamageControl.IsReactorHand(c)) { claim += 300f; }
            if (c.AIController is HumanAIController ai && ai.ObjectiveManager.GetObjective<AIObjectiveFixLeaks>() != null)
            {
                claim += 100f + c.GetSkillLevel(MechanicalSkill);
            }
            if (WorldState.IsCaregiver(c)) { claim += 80f; }
            if (states.TryGetValue(c, out var state) && state.DiveSuit && state.Dive is AIObjectiveFindDivingGear) { claim += 50f; }
            if (suits.Count > 0)
            {
                float nearest = suits.Min(i => Vector2.DistanceSquared(i.WorldPosition, c.WorldPosition));
                claim -= Math.Min(MathF.Sqrt(nearest) / 100f, 20f);
            }
            return claim;
        }
    }
}
