// 2.22.10.2 K1 (SPEC-2.22.10.2 K1, the scope proposal's §6.3 "two runners don't race for the same copy"; acceptance: the
// runner's line carries the judged item's #id): claims on a copy by the errand that will fetch it, and the in-game self-check
// of the one rule against vanilla's own gates. A claim lapses after ClaimSeconds, when the copy is in someone's hands (the
// errand got it; InHands is the gate then) or gone. Vanilla (Ref R158): AIObjective raises Abandoned once from OnAbandon
// (official v1.15.40.0 AIObjective.cs :204, :568-572); AIObjectiveGetItem.CheckItem refuses what Item.HasAccess refuses
// (AIObjectiveGetItem.cs :765-776; decompiled Item.HasAccess, ds_all.cs :44983).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.10.2 K1: which errand will fetch which copy, and the "[CWP 自檢] 物資" line when vanilla refuses a copy this rule let through.</summary>
    internal static partial class SupplySource
    {
        /// <summary>A claim holds at most this long (an errand that ended without letting go).</summary>
        private const double ClaimSeconds = 90.0;
        /// <summary>The self-check speaks about one copy at most this often.</summary>
        private const double SelfCheckEvery = 300.0;

        /// <summary>The live claims: the copy, the errand's key, since when.</summary>
        private static Dictionary<Item, (WorkKey By, double At)> claims => Mine.claims;
        /// <summary>When the self-check last spoke about a copy.</summary>
        private static Dictionary<Item, double> checkSaid => Mine.checkSaid;

        /// <summary>Claims <paramref name="item"/> for <paramref name="by"/> so two errands don't run for the same copy; false when another holds it.</summary>
        internal static bool Claim(Item item, WorkKey by)
        {
            if (item == null || item.Removed) { return false; }
            bool held = Claimed(item, out var other);
            if (held && !other.Equals(by)) { return false; }
            // A large crew may still be fetching every copy. Sweep stale entries in batches as the table grows.
            if (!held && claims.Count >= 128 && claims.Count % 32 == 0) { PruneClaims(); }
            claims[item] = (by, GameClock.Now);
            return true;
        }

        private static bool Lapsed(Item item, double at) =>
            item.Removed || GameClock.Now - at >= ClaimSeconds || item.GetRootInventoryOwner() is Character;

        private static void PruneClaims()
        {
            List<Item> stale = null;
            foreach (var entry in claims)
            {
                if (Lapsed(entry.Key, entry.Value.At)) { (stale ??= new List<Item>()).Add(entry.Key); }
            }
            if (stale == null) { return; }
            foreach (var item in stale) { claims.Remove(item); }
        }

        /// <summary>An errand holds this item (<paramref name="by"/>: its key); a lapsed claim is dropped here.</summary>
        internal static bool Claimed(Item item, out WorkKey by)
        {
            by = default;
            if (item == null || !claims.TryGetValue(item, out var c)) { return false; }
            if (Lapsed(item, c.At))
            {
                claims.Remove(item);
                return false;
            }
            by = c.By;
            return true;
        }

        /// <summary>Lets go of a claim of <paramref name="by"/> (the errand ended).</summary>
        internal static void Unclaim(Item item, WorkKey by)
        {
            if (item != null && claims.TryGetValue(item, out var c) && c.By.Equals(by)) { claims.Remove(item); }
        }

        /// <summary>Another errand than <paramref name="key"/> holds the item.</summary>
        private static bool ClaimedByOther(Item item, WorkKey key) => claims.Count > 0 && Claimed(item, out var by) && !by.Equals(key);

        /// <summary>
        /// Watches a fetch of a judged copy (a get-item or a hand-over): when it is abandoned while the copy is still there and free,
        /// and vanilla's own search gates refuse it (<see cref="VanillaRefuses"/>), the rule let through what vanilla can't take:
        /// "[CWP 自檢] 物資" (mechanism: the supply source). Silent otherwise (a fetch given up for a path or a higher priority is normal).
        /// <paramref name="claim"/>: the errand's claim on the copy ends with it.
        /// </summary>
        internal static void Watch(AIObjective objective, Character runner, Item item, WorkKey claim = default)
        {
            if (objective == null || runner == null || item == null) { return; }
            objective.Abandoned += () =>
            {
                if (!claim.Equals(default(WorkKey))) { Unclaim(item, claim); }
                if (item.Removed || item.GetRootInventoryOwner() is Character || runner.Removed) { return; }
                if (VanillaRefuses(item, runner) is string why) { SelfCheck(item, $"{runner.Name} 去拿 {Name(item)} 沒拿到：原版不讓拿（{why}），物資規則卻判定可以拿"); }
            };
        }

        /// <summary>
        /// Vanilla's own reason not to let <paramref name="runner"/> take the copy, or null: Item.HasAccess (AI-ignored, not
        /// interactable, a container's access, a prosthesis, a pickable that can't be picked), which CheckItem asks and this rule's
        /// lock test (Armory.IsLocked: locks, interactable, required items) does not wholly cover.
        /// </summary>
        private static string VanillaRefuses(Item item, Character runner) => item.HasAccess(runner) ? null : "Item.HasAccess：AI 不碰、不能互動或容器不准";

        /// <summary>One "[CWP 自檢] 物資" line about a copy, at most every <see cref="SelfCheckEvery"/> s per copy (only when something is wrong).</summary>
        private static void SelfCheck(Item item, string text)
        {
            double now = GameClock.Now;
            if (item != null && checkSaid.TryGetValue(item, out double at) && now - at < SelfCheckEvery) { return; }
            if (checkSaid.Count > 64) { checkSaid.Clear(); }
            if (item != null) { checkSaid[item] = now; }
            Log.Problem(LogArea.Medical, $"[CWP 自檢] 物資：{text}（機制：物資來源）", Microsoft.Xna.Framework.Color.Orange);
        }
    }
}
