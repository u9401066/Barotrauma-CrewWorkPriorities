// 2.21.3 review fix 2: the best armour goes to security first, also while a guard is held back for a moment.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3 review fix 2 (C 4.5, "best armour first to the guards"): the planner ranks only this second's fighters, so a
    /// guard held back for a moment (still being armed, busy with something more urgent, or its own trip running) lost the
    /// only vest to the next fighter, for the whole fight. Such a guard's best pick per slot is kept for it for up to 30 s
    /// of the fight (counted and logged "留給保安"); other security still takes what it finds.
    /// </summary>
    internal static partial class CombatGear
    {
        /// <summary>How long in a fight a held-back guard's picks are kept for it (s).</summary>
        private const double GuardHold = 30.0;
        /// <summary>Per guard and fight: when it was first held back.</summary>
        private static readonly Dictionary<(Character, int), double> guardWaits = new Dictionary<(Character, int), double>();
        /// <summary>Items said kept for a guard this fight (one line each).</summary>
        private static readonly HashSet<(Item, int)> guardSaid = new HashSet<(Item, int)>();

        /// <summary>Forgets the guards' waits (round start).</summary>
        private static void ResetGuards()
        {
            guardWaits.Clear();
            guardSaid.Clear();
        }

        /// <summary>
        /// The items kept this second for security bots that may armour but are held back only by arming, a more urgent
        /// objective, or a trip of their own under way (each one's best gain per free slot, not in <paramref name="taken"/>).
        /// </summary>
        private static HashSet<Item> HeldForGuards(List<Character> fighters, HashSet<Item> taken, float priority, double now)
        {
            var held = new HashSet<Item>();
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !Security(c) || c.Inventory == null || !ArmourCandidate(c, out _)) { continue; }
                bool running = records.Values.Any(r => r.Bot == c && (r.State is GearState.Claimed or GearState.Fetching || r.Trip != null || r.Return != null));
                if (fighters.Contains(c) ? !running : !Waits(c, priority, now)) { continue; }
                if (!guardWaits.TryGetValue((c, fightId), out double since))
                {
                    if (guardWaits.Count > 64) { guardWaits.Clear(); }
                    guardWaits[(c, fightId)] = since = now;
                }
                if (now - since > GuardHold) { continue; }
                foreach (var slot in GearSlots)
                {
                    if (swapped.Contains((c, slot, fightId)) || RecordOf(c, slot) != null) { continue; }
                    var worn = c.Inventory.GetItemInLimbSlot(slot);
                    if (Outfit.KeptInFight(c, worn) != null) { continue; }
                    float current = Score(c, worn);
                    Item best = null;
                    float bestGain = Fixes.GearGainMin.Value;
                    foreach (var item in Pool(slot, now))
                    {
                        if (taken.Contains(item) || held.Contains(item) || !Outfit.CombatCandidate(c, item, mix, now, out _)) { continue; }
                        float gain = Score(c, item) - current;
                        if (gain < bestGain) { continue; }
                        best = item;
                        bestGain = gain;
                    }
                    if (best == null) { continue; }
                    held.Add(best);
                    if (guardSaid.Count < 256 && guardSaid.Add((best, fightId)))
                    {
                        Count("留給保安");
                        Log($"[CWP 戰備] {best.Name} 留給保安 {c.Name}（{(running ? "他正在換別件" : "他先拿槍或在忙")}，最多 {GuardHold:0} 秒）（機制：{Mechanism}）");
                    }
                }
            }
            return held;
        }

        /// <summary>The guard is held back now only by something that ends soon: still being armed, or a more urgent objective.</summary>
        private static bool Waits(Character c, float priority, double now)
        {
            Fighter(c, priority, now, out string why);
            return why != null && (why == "先拿槍" || why.StartsWith("還沒拿到槍") || why == "在做更急的事");
        }
    }
}
