using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Pass an officer's resupply order through one witness on a runner's current trip.</summary>
    internal static partial class TurretAmmo
    {
        /// <summary>One spoken order on one trip. Only original witnesses can pass it on, once, in person.</summary>
        private sealed class SupplyOrder
        {
            public Character Officer, Messenger;
            public readonly List<Character> Heard = new List<Character>();
            public AIChatMessage Call, Reply;
            public Entity Contact;
            public BoardLease Lease;
            public int Slot;
            public double Until;
            public bool Direct, Silent, Confirmed, Sent, Changed, Closed;
        }

        private static bool Witness(SupplyOrder order, Character listener) =>
            Speech.CanSpeak(listener) && Speech.HandoffHears(order.Officer, listener, order.Call.MessageType);

        private static bool AlreadyCarrying(Run run) => run.PickedUp || run.Objective.ItemToContain != null ||
            run.Bot.Inventory?.FindItem(item => item.HasIdentifierOrTags(run.Loader.ContainableItemIdentifiers) &&
                item.ConditionPercentage >= Gunnery.Settings.LowAmmo, recursive: true) != null;

        /// <summary>A contact can appear after departure. Let the first qualifying order amend the existing trip.</summary>
        private static void ConsiderOrder(Item turret, Run run, bool underway)
        {
            if (run.Relay != null || run.PickedUp || run.Delivered || turret.Removed || !Dispatching ||
                run.Objective.TargetSlot is not int slot || run.Loader.Item.Removed || !Speech.HandoffBot(run.Bot) ||
                (run.Loader.Inventory.GetItemAt(slot)?.ConditionPercentage ?? 0f) >= Gunnery.Settings.LowAmmo) { return; }
            var loader = run.Loader;
            var contact = PreciousRounds.Contact(loader, turret);
            if (contact == null || AlreadyCarrying(run) || (underway && ManagerOf(run.Bot)?.CurrentObjective != run.Objective)) { return; }
            var direct = PreciousRounds.Calls(loader, run.Bot);
            var officer = direct ?? PreciousRounds.Calls(loader);
            if (officer == null || (direct == null && !PreciousRounds.HasBetter(loader, run.Bot))) { return; }
            var order = new SupplyOrder { Officer = officer, Contact = contact, Slot = slot, Lease = run.Lease,
                Direct = direct != null, Until = GameClock.Now + 20d };
            if (direct != null && (direct == run.Bot || !Speech.Enabled || Speech.Level == SpeechLevel.Off))
            {
                // A self-decision or a globally silent game still has a tactical preference. No speech was delivered.
                AIObjectiveGetItem search = null;
                if (underway && !Ready(run, out search)) { return; }
                run.Relay = order;
                order.Changed = true;
                order.Silent = true;
                search?.Reset();
                return;
            }
            run.Relay = order;
            if (direct != null)
            {
                bool local = !Speech.HandoffHears(direct, run.Bot, ChatMessageType.Radio);
                if (!Speech.RequestSupply(direct, Lines.Get("combat.ammo.direct",
                    "[runner]，[gun]打得到強敵，下一箱優先用好彈！", ("runner", run.Bot.DisplayName), ("gun", run.Gun)),
                    $"cwpammodirect{turret.ID}", local, () => Live(turret, run, order) &&
                        Speech.HandoffHears(direct, run.Bot, local ? ChatMessageType.Default : ChatMessageType.Radio),
                    message => order.Call = message)) { order.Closed = true; return; }
                Mine.relayUntil = order.Until;
                return;
            }
            // Select the channel that the potential witnesses actually use, preferring the crew radio.
            bool radio = false;
            foreach (var listener in Roster.Bots)
            {
                if (listener == officer || listener == run.Bot || !Speech.CanSpeak(listener)) { continue; }
                if (Speech.HandoffHears(officer, listener, ChatMessageType.Radio)) { radio = true; break; }
            }
            bool accepted = Speech.RequestSupply(officer,
                Lines.Get("combat.ammo.order", "[gun]打得到強敵，下一箱優先用好彈，請轉告送彈員！", ("gun", run.Gun)),
                $"cwpammocall{turret.ID}", !radio, () => Live(turret, run, order), message =>
                {
                    order.Call = message;
                    foreach (var listener in Roster.Bots)
                    {
                        if (listener != officer && listener != run.Bot && Witness(order, listener)) { order.Heard.Add(listener); }
                    }
                });
            if (!accepted) { order.Closed = true; return; }
            Mine.relayUntil = order.Until;
        }

        private static bool Live(Item turret, Run run, SupplyOrder order)
        {
            if (order.Closed || GameClock.Now >= order.Until || run.Lapsed || run.PickedUp || run.Delivered ||
                turret.Removed || RunOf(turret) != run || !Dispatching || !CombatRoles.OfficerOnWatch(order.Officer) ||
                !Speech.HandoffBot(run.Bot) || run.Objective.Abandon || run.Lease != order.Lease || run.Lease?.Live == false ||
                ManagerOf(run.Bot) is not AIObjectiveManager manager || !manager.Objectives.Contains(run.Objective) ||
                Escort.HasActiveOrders(manager) || Gunnery.IsGunner(run.Bot) ||
                (WorldState.IsCaregiver(run.Bot) && Gunnery.SeriousPatient())) { return false; }
            var item = run.Loader.Item;
            return !item.Removed && item.Condition > 0f && turret.linkedTo.Contains(item) &&
                (run.Loader.Inventory.GetItemAt(order.Slot)?.ConditionPercentage ?? 0f) < Gunnery.Settings.LowAmmo &&
                PreciousRounds.Contact(run.Loader, turret) == order.Contact;
        }

        /// <summary>Observe brief encounters only during an outstanding order. No new jobs, pathfinding or global scan.</summary>
        internal static void PassOrders(double now)
        {
            if (now >= Mine.relayUntil || !Cadence.Due(ref Mine.nextRelay, now, 0.1f)) { return; }
            Mine.relayUntil = 0d;
            foreach (var (turret, entry) in turretJobs)
            {
                if (entry.Job.State is not Run run || run.Relay is not SupplyOrder order || order.Closed || order.Changed) { continue; }
                if (!Live(turret, run, order)) { order.Closed = true; continue; }
                if (order.Until > Mine.relayUntil) { Mine.relayUntil = order.Until; }
                if (order.Direct)
                {
                    if (!(order.Call?.SendTime > 0d)) { continue; }
                    if (!order.Confirmed)
                    {
                        if (!Speech.HandoffHears(order.Officer, run.Bot, order.Call.MessageType)) { order.Closed = true; continue; }
                        order.Confirmed = true;
                    }
                    if (!Ready(run, out var search)) { continue; }
                    order.Changed = true;
                    search?.Reset();
                    Journal.Note("戰備", $"安全官 {order.Officer.Name} 指示 {run.Bot.Name} 優先為 {run.Gun} 補好彈");
                    continue;
                }
                if (!order.Confirmed)
                {
                    if (!(order.Call?.SendTime > 0d)) { continue; }
                    order.Heard.RemoveAll(c => !Witness(order, c));
                    order.Confirmed = true;
                    if (order.Heard.Count == 0) { order.Closed = true; }
                    continue;
                }
                if (order.Messenger == null)
                {
                    foreach (var c in order.Heard)
                    {
                        if (!Speech.HandoffNear(c, run.Bot)) { continue; }
                        if (!Ready(run, out _)) { break; }
                        order.Messenger = c;
                        if (!Speech.RequestSupply(c,
                            Lines.Get("combat.ammo.relay", "[runner]，安全官交代，[gun]下一箱優先用好彈！",
                                ("runner", run.Bot.DisplayName), ("gun", run.Gun)), $"cwpammorelay{turret.ID}", true,
                            () => Live(turret, run, order) && Speech.HandoffNear(c, run.Bot) && Ready(run, out _),
                            message => order.Reply = message)) { order.Closed = true; }
                        break;
                    }
                    continue;
                }
                if (!(order.Reply?.SendTime > 0d)) { continue; }
                order.Sent = true;
                if (order.Reply.MessageType != ChatMessageType.Default ||
                    !Speech.HandoffNear(order.Messenger, run.Bot) || !Ready(run, out var get))
                {
                    order.Closed = true;
                    continue;
                }
                order.Changed = true;
                get?.Reset();
                Journal.Note("戰備", $"{order.Messenger.Name} 當面轉告 {order.Officer.Name} 的命令，{run.Bot.Name} 改為優先替 {run.Gun} 拿好彈");
                Speech.AcknowledgeSupply(run.Bot, order.Messenger, Lines.Get("combat.ammo.ack", "收到，我去給[gun]拿好彈！",
                    ("gun", run.Gun)), $"cwpammoack{turret.ID}", () => Live(turret, run, order));
            }
        }

        /// <summary>Only the vanilla search belonging to this trip may restart. Leave survival gear and other tasks alone.</summary>
        private static bool Ready(Run run, out AIObjectiveGetItem get)
        {
            get = run.Objective.CurrentSubObjective as AIObjectiveGetItem;
            if (ManagerOf(run.Bot)?.CurrentObjective != run.Objective || AlreadyCarrying(run) ||
                !PreciousRounds.HasBetter(run.Loader, run.Bot)) { return false; }
            if (get == null) { return run.Objective.CurrentSubObjective == null; }
            return !get.Abandon && get.IdentifiersOrTags != null && get.ContainTarget == run.Loader &&
                (get.CurrentSubObjective == null || (get.CurrentSubObjective is AIObjectiveGoTo walk && walk.CurrentSubObjective == null));
        }

        /// <summary>Keep a passing security witness from implicitly ordering this search before the message arrives.</summary>
        internal static bool? Relayed(AIObjectiveGetItem search, ItemContainer loader)
        {
            foreach (var (turret, entry) in turretJobs)
            {
                if (entry.Job.State is not Run run || run.Bot != search.character || run.Loader != loader ||
                    run.Objective.CurrentSubObjective != search) { continue; }
                return run.Relay is SupplyOrder order && order.Changed && Live(turret, run, order) && PreciousRounds.HasBetter(loader, run.Bot);
            }
            return null;
        }

        /// <summary>The isolated drill observes actual transmission and acceptance without driving the order.</summary>
        internal static AIObjectiveContainItem SupplyTrip(Item turret) => RunOf(turret)?.Objective;

        /// <summary>Raw vanilla timestamps for the independent in-round check, including a dropped or queued line.</summary>
        internal static (bool Changed, bool Direct, bool Silent, double Call, double Relay)? Traffic(Item turret)
        {
            if (RunOf(turret)?.Relay is not SupplyOrder order) { return null; }
            return (order.Changed, order.Direct, order.Silent, order.Call?.SendTime ?? 0d, order.Reply?.SendTime ?? 0d);
        }

        internal static (Character Officer, Character Listener, Character Runner, bool Sent, bool Changed) RelayFor(Item turret)
        {
            var run = RunOf(turret);
            if (run?.Relay is not SupplyOrder order || !order.Confirmed || order.Heard.Count == 0) { return default; }
            return (order.Officer, order.Messenger ?? order.Heard[0], run.Bot, order.Sent, order.Changed);
        }
    }
}
