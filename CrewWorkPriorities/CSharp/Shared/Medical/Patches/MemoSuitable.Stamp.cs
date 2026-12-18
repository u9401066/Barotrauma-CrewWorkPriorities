// 2.22.8 K6 (FIXPLAN-1218 §3.3 8M-11, <CareFixes memokey>): the 12-18 rounds printed 「選藥快取抽查不一致」 twice (selfcheck-8)
// and the line only gave the counts, not what changed. Three changes, all behind memokey:
// - the mismatch line names the differing items first (what the kept answer said, what the fresh one says);
// - the key also holds the item scan's version (the stock and reserve the postfix reads come from that scan) and a stamp of the
//   rescuer's own pockets (what is in each slot and how many: vanilla Inventory.GetItemAt / GetItemsAt, ds 41111-41130, no
//   allocation: ItemSlot.FirstOrDefault is its own method, ds 40639);
// - the memo is skipped while the patient is opened up (a surgery state on: each step changes what may be given, and its
//   afflictions under 1 are not in the fingerprint) or within DoseQuiet seconds of a dose CWP logged for him (a dose's status
//   effect runs for up to 20 s, NT deusizine and DSW enrichedmorphine: duration="20", so the answer may change inside a second
//   while the fingerprint, rounded to 5, does not). APPROX A-8.K6c: doses a player gives are not logged, so they don't skip it;
//   items inside a container in the pockets (a medkit, a toolbelt) are not in the stamp.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The memo's 2.22.8 key parts and skips (8M-11).</summary>
    internal static partial class MemoSuitable
    {
        /// <summary>Seconds after a logged dose during which the memo is skipped for that patient.</summary>
        private const double DoseQuiet = 20.0;

        /// <summary>Calls that skipped the memo this round (patient opened up or just dosed), for the status line.</summary>
        internal static int Skipped { get; private set; }

        /// <summary>
        /// memokey: this call goes past the memo (computed fresh, nothing kept): the patient was dosed by a bot in the last
        /// <see cref="DoseQuiet"/> s, or has a surgery state on.
        /// </summary>
        private static bool Unsettled(CharacterHealth health)
        {
            if (!Fixes.CareMemoKey.On) { return false; }
            var patient = health.Character;
            if (patient != null && Timing.TotalTime - DoseLog.LastDoseAt(patient) < DoseQuiet) { return Count(); }
            if (health.GetAllAfflictions() is not ICollection<Affliction> all) { return false; }
            int n = all.Count;
            if (afflictionBuffer.Length < n) { afflictionBuffer = new Affliction[System.Math.Max(n, afflictionBuffer.Length * 2)]; }
            all.CopyTo(afflictionBuffer, 0);
            bool open = false;
            var states = MedicalKnowledge.SurgeryStates;
            for (int i = 0; i < n; i++)
            {
                var a = afflictionBuffer[i];
                afflictionBuffer[i] = null;
                if (open || a?.Prefab == null || a.Strength <= 0.1f) { continue; }
                string id = a.Identifier.Value;
                for (int s = 0; s < states.Count && !open; s++) { open = string.Equals(states[s], id, System.StringComparison.OrdinalIgnoreCase); }
            }
            return open && Count();
        }

        /// <summary>Counts a skip; always true (the caller returns it).</summary>
        private static bool Count()
        {
            Skipped++;
            return true;
        }

        /// <summary>memokey: the item scan's version (0 with the switch off: the 2.22.7 key).</summary>
        private static int StockStamp() => Fixes.CareMemoKey.On ? ItemScan.Version : 0;

        /// <summary>
        /// memokey: the rescuer's pockets in one number, each slot's first item and how many are stacked there (0 with the
        /// switch off, or no user). No allocation.
        /// </summary>
        private static long PocketStamp(Character user)
        {
            if (!Fixes.CareMemoKey.On || user?.Inventory is not Inventory inv) { return 0L; }
            long h = 17L;
            for (int i = 0; i < inv.Capacity; i++)
            {
                var item = inv.GetItemAt(i);
                int stacked = item == null ? 0 : inv.GetItemsAt(i) is IReadOnlyCollection<Item> list ? list.Count : 1;
                h = Step(Step(h, item?.ID ?? 0), stacked);
            }
            return h;
        }

        /// <summary>The mismatch line's head with memokey: the differing items (kept → fresh), else null.</summary>
        private static string Differences(Entries expected, Dictionary<Identifier, float> fresh) =>
            Fixes.CareMemoKey.On ? expected.Differ(fresh, 4) : null;
    }
}
