// 2.22.1 P2 (player requests): one carrier load of a player's request (SPEC §5.3): fetch each reserved stack, carry it to the
// player, put it where it helps (an idle fabricator's input for fabricator help, the player's inventory, the input of an idle
// machine the player has open, the feet), or put it back when the player can't be reached for a minute.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Where a delivered item went (the reply says it).</summary>
    internal enum DeliverWhere
    {
        /// <summary>Nowhere yet.</summary>
        None = 0,
        /// <summary>Into the player's inventory.</summary>
        Inventory,
        /// <summary>Into the input of a fabricator or deconstructor (the one the help is for, or one the player has open).</summary>
        Input,
        /// <summary>On the floor at the player's feet (the inventory was full).</summary>
        Feet,
    }

    /// <summary>
    /// 送東西給玩家 (2.22.1 P2): a Deliver lease's objective. Each stack is fetched with vanilla's get-item (that very item, not
    /// equipped), claimed in the carry ledger for "玩家要求" while carried, and handed over within reach of the player; the
    /// walk never goes outside. A player outside or out of reach is waited for <see cref="WaitFor"/> seconds, then the load
    /// goes back where it came from. The results stay on the objective for the request book to read.
    /// </summary>
    internal sealed class AIObjectiveDeliver : AIObjective
    {
        /// <summary>Within this distance (px) the bot hands over.</summary>
        private const float HandRange = 130f;
        /// <summary>Seconds a player out of reach is waited for before the load goes back.</summary>
        private const double WaitFor = 60.0;
        /// <summary>Seconds a load may be worked on (the bot acting on it, not parked or pre-empted) before it goes back.</summary>
        private const double GiveUpAfter = 300.0;
        /// <summary>Seconds between walks after a failed one.</summary>
        private const double RetryWalk = 3.0;
        /// <summary>The carry ledger's owner of a stack being delivered.</summary>
        public const string LedgerOwner = "玩家要求";

        /// <summary>The objective's identifier.</summary>
        public override Identifier Identifier { get; set; } = "cwp deliver".ToIdentifier();
        /// <summary>Aboard and in our station alike (the station is another sub).</summary>
        public override bool AllowInAnySub => true;

        /// <summary>The player it is for.</summary>
        public readonly Character Recipient;
        /// <summary>The fabricator the help is for (its input first while idle); null: the player's inventory first.</summary>
        public readonly Item Machine;
        /// <summary>How many were handed over (or found already with the player).</summary>
        public int Given { get; private set; }
        /// <summary>How many went missing (taken by someone else, gone, or refused by the take gate at pick-up).</summary>
        public int Lost { get; private set; }
        /// <summary>How many the player already had before the bot came (picked up by the player first).</summary>
        public int HadAlready { get; private set; }
        /// <summary>Where the last stack went.</summary>
        public DeliverWhere Where { get; private set; }
        /// <summary>The machine whose input got it (Where == Input).</summary>
        public Item IntoMachine { get; private set; }
        /// <summary>The container the load went back into (the player out of reach); null: none.</summary>
        public Item ReturnedTo { get; private set; }
        /// <summary>Done one way or the other (the book reads the results).</summary>
        public bool Finished { get; private set; }
        /// <summary>Why it stopped early ("" while going or after a delivery).</summary>
        public string Failure { get; private set; } = "";

        /// <summary>The objective's priority while it runs (&lt;HomeFixes deliverpriority&gt;).</summary>
        private readonly float priority;
        /// <summary>The take gate's answer for one stack at pick-up (TakeGate.May for this player).</summary>
        private readonly Func<Item, bool> mayTake;
        /// <summary>Stacks still to fetch, in order.</summary>
        private readonly List<Item> pending;
        /// <summary>Stacks on the bot for this load.</summary>
        private readonly List<Item> carried = new List<Item>();
        /// <summary>Where each stack lay before it was taken (its container), for putting it back.</summary>
        private readonly Dictionary<Item, Item> origins = new Dictionary<Item, Item>();
        /// <summary>The fetch under way.</summary>
        private AIObjectiveGetItem get;
        /// <summary>The walk under way.</summary>
        private AIObjectiveGoTo goTo;
        /// <summary>Seconds the bot has acted on it (Act's delta time: not while parked, pre-empted or behind another objective).</summary>
        private double acted;
        /// <summary>Since when the player has been out of reach (NaN: reachable).</summary>
        private double waitSince = double.NaN;
        /// <summary>No walk before this time (after a failed one).</summary>
        private double nextWalk;
        /// <summary>Going back to put the load away.</summary>
        private bool returning;

        /// <summary>Builds the load's objective: <paramref name="items"/> for <paramref name="recipient"/> at <paramref name="priority"/>.</summary>
        public AIObjectiveDeliver(Character character, AIObjectiveManager objectiveManager, IEnumerable<Item> items, Character recipient, Item machine,
            float priority, Func<Item, bool> mayTake) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Recipient = recipient;
            Machine = machine;
            this.priority = priority;
            this.mayTake = mayTake ?? (i => true);
            pending = new List<Item>(items ?? Array.Empty<Item>());
        }

        /// <summary>The bot and the player are still there (the player alive, connected and ours).</summary>
        private bool RecipientHere => Recipient != null && !Recipient.Removed && !Recipient.IsDead && !Compat.Disconnected(Recipient);

        /// <summary>The lease's band while it runs; 0 when done or not allowed.</summary>
        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            Priority = Finished ? 0f : priority;
            return Priority;
        }

        /// <summary>Completed: finished with something handed over.</summary>
        public override bool CheckObjectiveState() => Finished && Failure.Length == 0;

        /// <summary>One step: prune what went missing, fetch the next stack, carry, hand over or put back.</summary>
        public override void Act(float deltaTime)
        {
            if (Finished) { return; }
            double now = Timing.TotalTime;
            if (!RecipientHere)
            {
                Stop("玩家不在了");
                return;
            }
            Prune();
            if (returning)
            {
                PutBack();
                return;
            }
            acted += deltaTime;
            if (acted > GiveUpAfter)
            {
                StartReturn("太久了");
                return;
            }
            if (pending.Count > 0)
            {
                Fetch();
                return;
            }
            if (carried.Count == 0)
            {
                Finish(Given > 0 || HadAlready > 0 ? "" : "東西不見了");
                return;
            }
            Carry(now);
        }

        /// <summary>Stops the load (the lease ended, the request was cancelled): nothing more is fetched; carried stacks lose their claim and the ledger's tidying puts them away.</summary>
        public void Stop(string why)
        {
            if (Finished) { return; }
            RemoveSubObjective(ref get);
            RemoveSubObjective(ref goTo);
            Finished = true;
            Failure = string.IsNullOrEmpty(why) ? "停了" : why;
            foreach (var item in carried) { CarryLedger.Release(character, item, LedgerOwner); }
            Abandon = true;
        }

        /// <summary>Drops from the lists what someone else took, what is gone, and counts what the player picked up first.</summary>
        private void Prune()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var item = pending[i];
                var root = item.Removed ? null : item.GetRootInventoryOwner();
                if (root == character) { continue; }
                if (item.Removed || root is Character)
                {
                    if (root == Recipient) { HadAlready++; } else { Lost++; }
                    pending.RemoveAt(i);
                }
            }
            for (int i = carried.Count - 1; i >= 0; i--)
            {
                var item = carried[i];
                if (!item.Removed && item.GetRootInventoryOwner() == character) { continue; }
                if (!item.Removed && item.GetRootInventoryOwner() == Recipient) { HadAlready++; } else { Lost++; }
                carried.RemoveAt(i);
            }
        }

        /// <summary>Fetches the next stack (vanilla's get-item for that very item); a refusal by the take gate drops it.</summary>
        private void Fetch()
        {
            var next = pending[0];
            if (next.GetRootInventoryOwner() == character)
            {
                RemoveSubObjective(ref get);
                pending.RemoveAt(0);
                carried.Add(next);
                CarryLedger.Claim(character, next, LedgerOwner, $"送給 {Recipient.Name}", () => !Finished);
                return;
            }
            if (get == null)
            {
                if (!mayTake(next))
                {
                    pending.RemoveAt(0);
                    Lost++;
                    return;
                }
                origins[next] = next.Container;
            }
            TryAddSubObjective(ref get,
                () => new AIObjectiveGetItem(character, next, objectiveManager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false },
                onCompleted: () => RemoveSubObjective(ref get),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref get);
                    if (pending.Remove(next)) { Lost++; }
                });
        }

        /// <summary>Walks to the player (or the fabricator being helped) and hands over within reach; waits when the player is out of reach.</summary>
        private void Carry(double now)
        {
            var target = UseMachine() ? (ISpatialEntity)Machine : Recipient;
            if (Near(target))
            {
                RemoveSubObjective(ref goTo);
                waitSince = double.NaN;
                HandOver();
                return;
            }
            bool outside = Recipient.CurrentHull == null || (character.Submarine != null && Recipient.Submarine != null &&
                Recipient.Submarine != character.Submarine && !Recipient.Submarine.IsConnectedTo(character.Submarine));
            if (outside || now < nextWalk)
            {
                if (double.IsNaN(waitSince)) { waitSince = now; }
                if (now - waitSince > WaitFor) { StartReturn("玩家走遠了"); }
                return;
            }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f,
                    minimumCloseEnoughDistance: HandRange * 0.6f)
                {
                    AllowGoingOutside = false,
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref goTo);
                    // A walk that got there clears an earlier failed one: only a run of failures for WaitFor sends the load back.
                    waitSince = double.NaN;
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    nextWalk = Timing.TotalTime + RetryWalk;
                    if (double.IsNaN(waitSince)) { waitSince = Timing.TotalTime; }
                });
            if (!double.IsNaN(waitSince) && now - waitSince > WaitFor) { StartReturn("走不到玩家那裡"); }
        }

        /// <summary>The fabricator being helped is the place to go: it is still there and idle, and the player is at it or near it.</summary>
        private bool UseMachine() => Machine != null && !Machine.Removed && IdleInput(Machine) != null &&
            Vector2.DistanceSquared(Machine.WorldPosition, Recipient.WorldPosition) < 4f * HandRange * HandRange;

        /// <summary>Within hand-over reach of the target (same sub or connected).</summary>
        private bool Near(ISpatialEntity target) =>
            target != null && Vector2.DistanceSquared(character.WorldPosition, target.WorldPosition) < HandRange * HandRange;

        /// <summary>Puts every carried stack where it helps, then finishes.</summary>
        private void HandOver()
        {
            foreach (var item in carried.ToArray())
            {
                var where = Put(item);
                if (where == DeliverWhere.None) { continue; }
                // What lies in an input or at the player's feet is theirs now: the take gate holds it as a player's move
                // (<HomeFixes playerhold>), so the floor sweep or the station's tidying never carries the delivery off.
                if (where != DeliverWhere.Inventory) { Ownership.NoteGiven(item, Recipient); }
                Given++;
                Where = where;
                CarryLedger.Release(character, item, LedgerOwner);
                carried.Remove(item);
            }
            if (carried.Count == 0 && pending.Count == 0) { Finish(""); }
        }

        /// <summary>One stack: the helped fabricator's input, the inventory, an idle machine the player has open, the feet.</summary>
        private DeliverWhere Put(Item item)
        {
            if (Machine != null && IdleInput(Machine) is ItemContainer help && help.Inventory.TryPutItem(item, character))
            {
                IntoMachine = Machine;
                return DeliverWhere.Input;
            }
            if (Recipient.Inventory != null && Recipient.Inventory.TryPutItem(item, character, CharacterInventory.AnySlot)) { return DeliverWhere.Inventory; }
            foreach (var open in new[] { Recipient.SelectedItem, Recipient.SelectedSecondaryItem })
            {
                if (open == null || open == Machine || HomeScope.IsHarborMachine(open) || IdleInput(open) is not ItemContainer input) { continue; }
                if (input.Inventory.TryPutItem(item, character))
                {
                    IntoMachine = open;
                    return DeliverWhere.Input;
                }
            }
            item.Drop(character);
            return DeliverWhere.Feet;
        }

        /// <summary>The input of a fabricator or deconstructor that isn't running (null: not one, or busy).</summary>
        internal static ItemContainer IdleInput(Item machine)
        {
            if (machine?.GetComponent<Fabricator>() is Fabricator fab) { return fab.IsActive || fab.InputContainer?.Inventory == null || fab.InputContainer.Inventory.Locked ? null : fab.InputContainer; }
            if (machine?.GetComponent<Deconstructor>() is Deconstructor de) { return de.IsActive || de.InputContainer?.Inventory == null || de.InputContainer.Inventory.Locked ? null : de.InputContainer; }
            return null;
        }

        /// <summary>The player can't be reached: carry the load back where it came from.</summary>
        private void StartReturn(string why)
        {
            RemoveSubObjective(ref goTo);
            RemoveSubObjective(ref get);
            pending.Clear();
            Failure = why;
            returning = true;
            if (carried.Count == 0) { Finish(why); }
        }

        /// <summary>Walks to the first carried stack's old container and puts what fits back; what doesn't goes with the ledger's tidying.</summary>
        private void PutBack()
        {
            var home = carried.Count > 0 && origins.TryGetValue(carried[0], out var o) && o != null && !o.Removed && o.OwnInventory != null ? o : null;
            if (home == null)
            {
                Finish(Failure);
                return;
            }
            if (!Near(home))
            {
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(home, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f,
                        minimumCloseEnoughDistance: HandRange * 0.6f) { AllowGoingOutside = false, SpeakIfFails = false, DebugLogWhenFails = false },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref goTo);
                        Finish(Failure);
                    });
                return;
            }
            foreach (var item in carried.ToArray())
            {
                if (origins.TryGetValue(item, out var from) && from == home && home.OwnInventory.TryPutItem(item, character))
                {
                    carried.Remove(item);
                    ReturnedTo = home;
                }
            }
            Finish(Failure);
        }

        /// <summary>Ends the load: the claims on what is still carried lapse (the ledger's tidying puts it away).</summary>
        private void Finish(string failure)
        {
            if (Finished) { return; }
            Finished = true;
            Failure = failure ?? "";
            RemoveSubObjective(ref get);
            RemoveSubObjective(ref goTo);
            foreach (var item in carried) { CarryLedger.Release(character, item, LedgerOwner); }
            if (Failure.Length == 0) { IsCompleted = true; }
            else { Abandon = true; }
        }

        /// <summary>Forgets the sub-objectives (vanilla's reset).</summary>
        public override void Reset()
        {
            base.Reset();
            get = null;
            goTo = null;
        }
    }
}
