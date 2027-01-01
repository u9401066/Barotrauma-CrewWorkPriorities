using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Medicine doesn't stay in a machine (review of 2.20.5). A fabricator makes into its own output and a deconstructor
    /// leaves its products there, and vanilla tags both as not to be taken from: first aid, restocking and the blood
    /// draw search by identifier and skip them (<see cref="Fabrication.NotForTaking"/>). So the thiamine the medic made
    /// for a patient counted as aboard, the standby ended, first aid took the patient, found nothing to fetch, said it
    /// couldn't treat and tried again a minute later, for as long as the three doses sat in the medical fabricator.
    /// Now the medic takes out what its own job left (a finished batch, remedies among a salvage run's products) as
    /// soon as the machine is done, and any other remedy (<see cref="Remedy"/>) that has sat in an output for
    /// <see cref="LeftFor"/> seconds with nobody at the machine (a player may come for what it made). In the medic's pockets its own first aid uses
    /// it at once, and tidying stows the rest in the medical cabinet.
    /// </summary>
    internal static partial class MedicalCrafting
    {
        /// <summary>Medicine someone else left in a machine is theirs to fetch for this long.</summary>
        internal const double LeftFor = 60.0;

        /// <summary>What a job of ours leaves in a machine's output.</summary>
        private sealed class Left
        {
            /// <summary>The kind made (null: any remedy, a salvage run's products).</summary>
            public ItemPrefab Prefab;
            /// <summary>For a patient who needs it now.</summary>
            public bool Patient;
            public double Until;
        }

        private static Dictionary<Item, Left> expected => Mine.expected;
        /// <summary>When medicine was first seen in a machine's output.</summary>
        private static Dictionary<Item, double> sitting => Mine.sitting;
        /// <summary>Not tried again before then (the trip failed, or the medic's pockets are full).</summary>
        private static Dictionary<Item, double> leftAlone => Mine.leftAlone;

        /// <summary>A job of ours leaves this in that machine: taken out as soon as it is there.</summary>
        private static void Expect(Item machine, ItemPrefab prefab, bool patient, double until) =>
            expected[machine] = new Left { Prefab = prefab, Patient = patient, Until = until };

        /// <summary>
        /// Whether something in a machine's output is taken out now (pure): what our own job left, at once; other
        /// medicine once it has sat there <see cref="LeftFor"/> seconds and nobody is at the machine; nothing else (an
        /// ingredient is used from where it lies). Checked by cwp:selftest.
        /// </summary>
        internal static bool TakenOut(bool ours, bool medicine, bool machineInUse, double satFor) => ours || (medicine && !machineInUse && satFor >= LeftFor);

        /// <summary>
        /// Sends the medic for one item of medicine waiting in a machine that isn't running (the nearest machine first);
        /// the rest of its kind comes along once the medic stands there (<see cref="TakeRest"/>).
        /// </summary>
        private static bool TryCollect(Character medic, HumanAIController ai, Duty duty, List<Fabricator> fabs, List<Deconstructor> decons, double now,
            Identifier direct = default)
        {
            var outputs = fabs.Where(f => f.fabricatedItem == null).Select(f => (Machine: f.Item, Output: f.OutputContainer.Inventory))
                .Concat(decons.Where(d => !d.IsActive).Select(d => (Machine: d.Item, Output: d.OutputContainer.Inventory)))
                .OrderBy(o => Vector2.DistanceSquared(o.Machine.WorldPosition, medic.WorldPosition)).ToList();
            var there = new HashSet<Item>();
            Item pick = null, from = null;
            foreach (var (machine, output) in outputs)
            {
                if (expected.TryGetValue(machine, out var left) && now >= left.Until)
                {
                    expected.Remove(machine);
                    left = null;
                }
                if (output.Locked) { continue; }
                bool inUse = Character.CharacterList.Any(c => c.SelectedItem == machine && !c.IsDead);
                foreach (var item in output.AllItems)
                {
                    // In our station's fabricator only what the crew made there (2.20.6).
                    if (item.Removed || item.Condition <= 0f || !Fabrication.Ours(item)) { continue; }
                    bool medicine = Remedy(item.Prefab);
                    bool ours = left != null && (left.Prefab == null ? medicine : item.Prefab == left.Prefab);
                    if (!ours && !medicine) { continue; }
                    there.Add(item);
                    if (!sitting.TryGetValue(item, out double since)) { sitting[item] = since = now; }
                    if (!direct.IsEmpty && (inUse || !ours || !left.Patient || left.Prefab != item.Prefab ||
                        item.Prefab.Identifier != direct || machine.GetComponent<Fabricator>() == null)) { continue; }
                    if (pick != null || !TakenOut(ours, medicine, inUse, now - since) || !Takes(duty, ours && left.Patient, indirect: false)) { continue; }
                    if ((leftAlone.TryGetValue(item, out double until) && now < until) || !machine.IsInteractable(medic) || medic.IsItemTakenBySomeoneElse(item)) { continue; }
                    // 2.22.1: never what a player made or has open there (the logged 60-s grab of a player's gel): the take gate decides.
                    if (!TakeGate.May(item, medic, Audit.Mechanism.Stock)) { continue; }
                    if (medic.Inventory?.CanBePut(item) != true)
                    {
                        leftAlone[item] = now + RetryAfter;
                        Log.Problem(LogArea.Medical, $"[CWP 醫療] {medic.Name} 身上放不下，{item.Name} 先留在{machine.Name}（{RetryAfter:0} 秒後再看；留在機器裡急救拿不到）", Color.Orange);
                        continue;
                    }
                    (pick, from) = (item, machine);
                }
            }
            foreach (var gone in sitting.Keys.Where(i => !there.Contains(i)).ToList()) { sitting.Remove(gone); }
            foreach (var gone in leftAlone.Keys.Where(i => !there.Contains(i)).ToList()) { leftAlone.Remove(gone); }
            return pick != null && Collect(medic, ai, pick, from, now, crisis: false, single: !direct.IsEmpty);
        }

        /// <summary>
        /// Sends the medic to take <paramref name="pick"/> out of <paramref name="from"/> (the job; false: vanilla didn't take
        /// the objective). 2.22.6 (§3.7): also the crisis craft's second step, what it made for a patient (<paramref name="crisis"/>).
        /// </summary>
        private static bool Collect(Character medic, HumanAIController ai, Item pick, Item from, double now, bool crisis, bool single = false)
        {
            var manager = ai.ObjectiveManager;
            var objective = new AIObjectiveGetItem(medic, pick, manager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false };
            if (!Assign(manager, objective, $"取出{pick.Name}", crisis)) { return false; }
            var j = new Job { Bot = medic, Objective = objective, Kind = JobKind.Collect, Target = pick.Prefab.Identifier, Item = pick.Prefab.Identifier, Started = now, Output = pick, Machine = from };
            if (!single) { objective.Completed += () => TakeRest(j); }
            job = j;
            string sat = sitting.TryGetValue(pick, out double since) ? $"在那裡 {now - since:0} 秒了" : "剛做好";
            Log.Detail(LogArea.Medical, $"[CWP 醫療] {medic.Name} 去{from.Name}取出 {pick.Name}（留在機器裡急救拿不到；{sat}）", Color.LightBlue);
            return true;
        }

        /// <summary>
        /// The medic has just taken the one it went for: the others of its kind in the same output come along while it
        /// stands at the machine and has room (a batch makes three doses; one walk, not three).
        /// </summary>
        private static void TakeRest(Job j)
        {
            var medic = j.Bot;
            var output = j.Machine?.GetComponent<Fabricator>()?.OutputContainer?.Inventory ?? j.Machine?.GetComponent<Deconstructor>()?.OutputContainer?.Inventory;
            if (output == null || output.Locked || medic.Inventory == null || !medic.CanInteractWith(j.Machine, checkLinked: false)) { return; }
            foreach (var item in output.AllItems.Where(i => i.Prefab == j.Output.Prefab && !i.Removed).ToList())
            {
                if (Fabrication.PlayerMade(item) || !StockTargets.SameDelivery(j.Output, item) ||
                    medic.IsItemTakenBySomeoneElse(item) || !TakeGate.May(item, medic, Audit.Mechanism.Stock)) { continue; }
                if (medic.Inventory.TryPutItem(item, medic, CharacterInventory.AnySlot)) { j.Extra++; }
            }
        }

        /// <summary>The medic came back from the machine: with the medicine (it is within first aid's reach now), or without.</summary>
        private static void Collected(Job j)
        {
            bool got = !j.Output.Removed && j.Output.GetRootInventoryOwner() == j.Bot;
            if (!got)
            {
                leftAlone[j.Output] = GameClock.Now + ShortRetry;
                Log.Problem(LogArea.Medical, $"[CWP 醫療] {j.Bot.Name} 沒取出 {Name(j.Item)}（被別人拿走了，或拿不到）", Color.Orange);
                return;
            }
            StockTargets.ObserveMedicine();
            collected += 1 + j.Extra;
            Log.Detail(LogArea.Medical, $"[CWP 醫療] {j.Bot.Name} 從{j.Machine.Name}取出 {Name(j.Item)}×{1 + j.Extra}：帶在身上可以直接用，多的之後收進櫃子", Color.LightGreen);
        }
    }
}
