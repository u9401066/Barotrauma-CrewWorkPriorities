using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Exercise the live handover and vanilla chat queue in an empty sandbox. No patient is harmed or treated.</summary>
    internal static partial class DevTest
    {
        private static void MedHandoffScenario(string[] parts)
        {
            if (!EmptyProductionRound()) { Log("情境 medhandoff：限無真人沙盒"); return; }
            if (parts.Contains("pressure")) { SupplyClaimPressure(); return; }
            if (!Prefab("antibleeding1", out var prefab)) { return; }
            bool stale = parts.Contains("stale");
            var crew = Roster.Bots.Where(c => Speech.HandoffBot(c) && Speech.CanSpeak(c) && c.Inventory != null &&
                !c.LockHands && c.CurrentHull != null && c.Submarine == Submarine.MainSub &&
                c.AIController is HumanAIController ai && !Escort.HasActiveOrders(ai.ObjectiveManager) &&
                !Leases.Holds(c, WorkKind.Help) && !Leases.Holds(c, WorkKind.Treat)).ToList();
            var runner = crew.FirstOrDefault(c => c.Inventory.FindItem(i => i.Prefab == prefab, recursive: true) == null &&
                Teamwork.MayRun(c, null, out _));
            if (runner == null || crew.Count < 4) { Check("送藥換手：至少四名可行動船員、一名未攜帶繃帶", false); return; }
            var hands = crew.Where(c => c != runner).OrderByDescending(WorldState.IsCaregiver).ToList();
            var next = hands[0];
            var old = hands[1];
            var patient = hands[2];
            if (Teamwork.LifeSaverComing(patient) || Leases.Holder(Resuscitation.HelpKey(patient)) != null ||
                Leases.Holder(Patients.TreatKey(patient)) != null) { Check("送藥換手：受測對象沒有現有救治工作", false); return; }
            next.TeleportTo(runner.WorldPosition);
            old.TeleportTo(runner.WorldPosition);
            After(0.3, "medhandoff", () =>
            {
                if (!EmptyProductionRound() || runner.Removed) { return; }
                Entity.Spawner.AddItemToSpawnQueue(prefab, runner.WorldPosition, onSpawned: Start);
            });

            void Start(Item spare)
            {
                if (!EmptyProductionRound() || Teamwork.LifeSaverComing(patient)) { return; }
                // On a new physics tick the spawned spare may still have no hull. The real supply picker
                // can select a different communal bandage. Follow the actual reservation through delivery.
                var hand = Teamwork.RequestLifeSaver(runner, old, patient, new[] { prefab.Identifier }, spare);
                var dose = hand?.Item;
                bool claimed = dose != null && dose.Prefab == prefab && SupplySource.Claimed(dose, out var key) &&
                    key.Equals(Resuscitation.HelpKey(patient));
                if (!claimed || !runner.Inventory.TryPutItem(dose, runner, CharacterInventory.AnySlot) ||
                    dose.GetRootInventoryOwner() != runner)
                {
                    Check("送藥換手：原任務已預留並攜帶指定藥品", false,
                        $"備品 #{spare.ID}，工作選取 #{dose?.ID}，預留 {claimed}，跑腿 {runner.Name}");
                    if (hand != null) { Teamwork.CancelLifeSaver(patient, "結束演練", runner); }
                    return;
                }
                Log($"情境 medhandoff：備品 #{spare.ID}，任務預留 #{dose.ID}，由 {runner.Name} 攜帶");
                next.TeleportTo(runner.WorldPosition);
                old.TeleportTo(runner.WorldPosition);
                hand.Act(0.1f);
                var previous = hand.CurrentSubObjective;
                int receipts = 0;
                bool live = true;
                double started = GameClock.Now;
                bool accepted = Teamwork.PassLifeSaver(patient, next, hand,
                    () => live && EmptyProductionRound() && GameClock.Now - started < 3d, () => receipts++, started + 3d);
                if (!accepted) { Check("送藥換手：通知已送入遊戲對話", false); Teamwork.CancelLifeSaver(patient, "結束演練", runner); return; }
                // The old recipient is close enough to take the dose before a message could possibly be received.
                hand.Act(0.1f);
                previous?.Act(0.1f);
                Check("送藥換手：待確認時原目標不能交付", previous != null && receipts == 0 &&
                    !hand.HandedOver && hand.Recipient == old && dose.GetRootInventoryOwner() == runner);
                if (stale) { live = false; }
                After(0.15, "medhandoff", Sample);

                void Sample()
                {
                    if (!EmptyProductionRound()) { return; }
                    if (!hand.Done && !hand.Abandon && GameClock.Now - started < 6d)
                    {
                        After(0.15, "medhandoff", Sample);
                        return;
                    }
                    string detail = $"藥品 #{dose.ID}，原收件人 {old.Name}，新收件人 {next.Name}，回覆 {receipts}，持有者 {(dose.GetRootInventoryOwner() as Character)?.Name}";
                    if (stale)
                    {
                        Check("送藥換手：失效通知不能改派或交錯人", receipts == 0 && hand.Abandon &&
                            !hand.HandedOver && hand.Recipient == old && dose.GetRootInventoryOwner() == runner, detail);
                    }
                    else
                    {
                        Check("送藥換手：聽見後原任務只改一次，交給新主救", receipts == 1 && hand.Item == dose &&
                            hand.character == runner && hand.HandedOver && hand.Recipient == next && dose.GetRootInventoryOwner() == next, detail);
                    }
                    if (!hand.Done) { Teamwork.CancelLifeSaver(patient, "結束演練", runner); }
                }
            }
        }
    }
}
