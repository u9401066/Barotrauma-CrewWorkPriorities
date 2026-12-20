// 2.22.7 (K4): the bracket swap's start, split from Extinguishers.cs (the file limit). Start (Extinguishers.cs) chooses the
// bracket and the spare as 2.22.5 did; with <BoardFixes jobswave2> off (or the board's jobs off) the old PickBot chooses the
// bot and the errand claim holds it ("// R34 legacy jobswave2"); on, the pair is offered on the board (Extinguishers.Board.cs)
// and the grant runs Begin with the lease as the claim.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The bracket swap's start: which bot (off the board), the move itself, and the spare and carrier tests.</summary>
    internal static partial class Extinguishers
    {
        /// <summary>
        /// Starts the move of <paramref name="spare"/> into <paramref name="bracket"/> by <paramref name="bot"/> (the spent one,
        /// <paramref name="old"/>, comes out and is tidied away). <paramref name="lease"/>: the board's grant (2.22.7; the lease
        /// is the claim); null: the old pick, claimed as an errand.
        /// </summary>
        private static void Begin(Character bot, Item bracket, Item old, float has, Item spare, float priority, double now, BoardLease lease)
        {
            if (bot?.AIController is not HumanAIController ai) { return; }
            var manager = ai.ObjectiveManager;
            var objective = new AIObjectiveMoveItem(bot, spare, manager, null, bracket.GetComponent<ItemContainer>())
            {
                // Both hands; the spent one comes out and is tidied away like anything else.
                Equip = true,
                DropIfFails = false,
                RemoveExistingWhenNecessary = old != null,
                RemoveExistingPredicate = i => i == old,
                StoreRemovedItems = true
            };
            // 2.22.7 review (jobs-1): refused (another job's objective of the type kept): nothing starts, no job is recorded.
            if (!Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Stow, $"滅火器 {spare.Name}", priority, Cond.Peace))) { return; }
            var started = new Job { Bot = bot, Objective = objective, Spare = spare, Bracket = bracket, From = spare.Container, Started = now, Lease = lease };
            job = started;
            if (lease == null)
            {
                // R34 legacy jobswave2 // R36 kept jobswave2 2.22.10
                RosterSweep.Claim(bot, ErrandSource.Extinguisher, bracket.ID, $"補滅火器@{Storage.HullName(bracket.CurrentHull)}", "Extinguishers", WorkClass.Ship,
                    bracket.CurrentHull, objective, held: () => job == started, lapse: () => started.Lapsed = true);
            }
            string what = old == null ? "補上空架子" : $"換掉剩 {has:0}% 的";
            Log.Line($"[CWP 滅火器] {bot.Name} 把 {spare.Name}（{spare.ConditionPercentage:0}%，在 {spare.Container?.Name ?? Storage.HullName(spare.CurrentHull)}）" +
                $"拿到 {Storage.HullName(bracket.CurrentHull)} 的架子，{what}{(lease != null ? "（工作板）" : "")}", Color.LightBlue);
            Speech.Say(bot, Talk.Chatter, Topic.Tidy, old == null ? $"{Storage.HullName(bracket.CurrentHull)}的滅火器架是空的，我去補一支。" : $"{Storage.HullName(bracket.CurrentHull)}的滅火器快沒了，我換一支。", "cwpextinguisher", 300f);
        }

        /// <summary>2.22.7: the swap's board lease, if still live, is let go (the job is over; out of <see cref="job"/> next, so its Ended finds nothing).</summary>
        private static void LetGo(Job j, string why)
        {
            var lease = j?.Lease;
            if (lease == null || !lease.Live) { return; }
            j.Lease = null;
            Leases.Release(lease, LeaseEnd.Released, why);
        }

        private static bool Skipped(Item item, double now) => skip.TryGetValue(item, out double until) && now < until;

        /// <summary>Not in a bracket, not on anyone, and free to take.</summary>
        private static bool IsSpare(Item i, double now) =>
            !Skipped(i, now) && i.GetRootInventoryOwner() is not Character && i.Container?.HasTag(Holder) != true &&
            i.ParentInventory is not CharacterInventory && !Precious.IsPrecious(i);

        /// <summary>The nearest free bot with both hands free that can take the spare to the bracket, for work at <paramref name="priority"/>.</summary>
        private static Character PickBot(Item spare, Item bracket, float priority)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Ship, priority, bracket.CurrentHull, FreeFlags.MainSub | FreeFlags.BothHands, FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Rescuer);
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                // 2.21: the common part through the roster; only someone with nothing better to do, and with its hands free.
                bool legacy = WorldState.IsAvailable(c) && WorldState.HasHands(c, both: true) && !Escort.HasActiveOrders(ai.ObjectiveManager) && !BuddyAid.IsHelping(c) &&
                    !SelfRescue.IsBreaching(c) && !OutsideRescue.IsRescuer(c) &&
                    !(ai.ObjectiveManager.CurrentObjective is AIObjective current && current is not AIObjectiveIdle && current.Priority >= priority);
                if (!RosterSweep.Free(c, need, "Extinguishers.PickBot", legacy)) { continue; }
                if (!CanCarry(c, spare, bracket)) { continue; }
                float d = Vector2.Distance(c.WorldPosition, spare.WorldPosition);
                if (d >= bestDistance) { continue; }
                best = c;
                bestDistance = d;
            }
            return best;
        }

        /// <summary>
        /// The bot can take this spare to this bracket: on our sub, in a room, not hurt, no hands-only load, the spare a
        /// restock source for it and both items in its reach and access. No allocation (the board asks it per bot each second).
        /// </summary>
        private static bool CanCarry(Character c, Item spare, Item bracket)
        {
            if (!Loadout.OnOwnSub(c) || c.CurrentHull == null || Casualty.IsWounded(c)) { return false; }
            foreach (var held in c.HeldItems)
            {
                if (Haul.HandsOnly(held)) { return false; }
            }
            if (!Loadout.IsRestockSource(spare, c) || !spare.IsInteractable(c) || !bracket.IsInteractable(c)) { return false; }
            return spare.Container == null || spare.Container.HasAccess(c);
        }
    }
}
