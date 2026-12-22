// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §4 acceptance): the cwp_board check group's entry point, registered in
// DevTest.LiveCheck.cs at C0. Filled by K1 with checks that can fail: the gate order on plain facts, then this round's medicine
// at home against the one supply rule (a locked copy is never taken, one over the dock only by an errand with bringacross on,
// one next to a source of harm never in calm), and each running life-saver errand against its claim.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.22.10.2 K1: the supply source's checks (group 物資).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// 物資 (SPEC K1 acceptance): a locked needle is Locked, one across the dock OtherSide; with Life and bringacross on the other
        /// side passes, off it doesn't; one next to a source of harm only for a life-critical patient without a safe copy; the
        /// runner's errand holds the claim on the very copy it fetches.
        /// </summary>
        private static void SupplySmoke()
        {
            Check("物資規則：上鎖的針 → 上鎖（在這一側、是我們的、可跨碼頭、危險也允許都一樣）",
                SupplyRules.Judge(new SupplyFacts(locked: true, onTreatSide: true, mayCross: true, ownershipOk: true, hazardAllowed: true)) == SupplyMiss.Locked);
            Check("物資規則：碼頭另一側的 → 另一側；救命且可跨碼頭 → 可以拿",
                SupplyRules.Judge(new SupplyFacts(ownershipOk: true)) == SupplyMiss.OtherSide &&
                SupplyRules.Judge(new SupplyFacts(mayCross: true, ownershipOk: true)) == SupplyMiss.None);
            Check("物資規則：危險源旁 → 平時不拿；最後手段才拿",
                SupplyRules.Judge(new SupplyFacts(nearHazard: true, onTreatSide: true, ownershipOk: true)) == SupplyMiss.Hazard &&
                SupplyRules.Judge(new SupplyFacts(nearHazard: true, hazardAllowed: true, onTreatSide: true, ownershipOk: true)) == SupplyMiss.None);
            Check("物資規則：別人手上的、成品槽的 → 不拿；自己身上的 → 可以拿（上鎖照樣不行）",
                SupplyRules.Judge(new SupplyFacts(heldByOther: true, onTreatSide: true, ownershipOk: true)) == SupplyMiss.InHands &&
                SupplyRules.Judge(new SupplyFacts(machineOutput: true, onTreatSide: true, ownershipOk: true)) == SupplyMiss.MachineOutput &&
                SupplyRules.Judge(new SupplyFacts(carried: true)) == SupplyMiss.None && SupplyRules.Judge(new SupplyFacts(carried: true, banned: true)) == SupplyMiss.Banned);
            SupplyLiveSmoke();
            RunnerClaimSmoke();
        }

        /// <summary>This round's medicine at home, judged for a managed bot at home: calm (no life at stake) and a life at stake.</summary>
        private static void SupplyLiveSmoke()
        {
            Character bot = null;
            foreach (var c in Character.CharacterList)
            {
                if (c.IsBot && !c.IsDead && !c.Removed && c.CurrentHull != null && Config.IsManagedBot(c) && HomeScope.IsHome(c.Submarine)) { bot = c; break; }
            }
            if (bot == null) { return; }
            var calm = new SupplyAsk(bot, bot, null, null, DrawNeed.Rescue, life: false);
            var life = new SupplyAsk(bot, bot, null, null, DrawNeed.Rescue, life: true);
            var side = SupplySource.SideOf(calm);
            bool cross = Fixes.CareBringAcross.On && HomeScope.Station != null && HomeScope.Joined;
            int locked = 0, across = 0, risky = 0;
            string lockedBad = null, acrossBad = null, riskyBad = null;
            var world = ItemScan.World;
            for (int i = 0; i < world.Count; i++)
            {
                var item = world[i];
                if (item.Removed || item.Condition <= 0f || item.GetRootInventoryOwner() is Character || ItemCatalog.Of(item)?.IsMedicine != true) { continue; }
                var lying = HomeScope.PlaceOf(item.Submarine);
                if (lying == HomePlace.Away) { continue; }
                if (item.ParentInventory?.Locked == true)
                {
                    locked++;
                    var w = SupplySource.Judge(item, life);
                    if (w != SupplyMiss.Locked && w != SupplyMiss.Stolen && w != SupplyMiss.Broken) { lockedBad ??= $"{SupplySource.Name(item)}：{SupplyRules.Words(w)}"; }
                    continue;
                }
                if (lying != side && HomeScope.Joined)
                {
                    across++;
                    var near = SupplySource.Judge(item, calm);
                    var far = SupplySource.Judge(item, life);
                    // Calm: never over the dock. A life at stake: past the side gate only with bringacross on (another gate may still stop it).
                    bool ok = near != SupplyMiss.None && (cross ? far != SupplyMiss.OtherSide : far != SupplyMiss.None);
                    if (!ok) { acrossBad ??= $"{SupplySource.Name(item)}：平時 {SupplyRules.Words(near)}、救命 {SupplyRules.Words(far)}（bringacross {(cross ? "開" : "關")}）"; }
                }
                if (Hazards.Unsafe(item))
                {
                    risky++;
                    var w = SupplySource.Judge(item, calm);
                    if (w == SupplyMiss.None) { riskyBad ??= $"{SupplySource.Name(item)}：平時判定可以拿"; }
                }
            }
            Check("物資：上鎖的醫療用品，救命也不拿", lockedBad == null, lockedBad ?? $"{locked} 件");
            Check("物資：碼頭另一側的，平時不拿；救命時只有 bringacross 開才可以送過來", acrossBad == null, acrossBad ?? $"{across} 件");
            Check("物資：危險源旁的，平時不拿", riskyBad == null, riskyBad ?? $"{risky} 件");
        }

        /// <summary>Each running life-saver errand: the copy it fetches is claimed by the patient's Help errand and no hard gate stops it.</summary>
        private static void RunnerClaimSmoke()
        {
            int runs = 0;
            string bad = null;
            foreach (var run in Teamwork.LifeSaverRuns())
            {
                if (run.Item == null || run.Item.Removed || run.Item.GetRootInventoryOwner() is Character) { continue; }
                runs++;
                var key = Resuscitation.HelpKey(run.Patient);
                var w = SupplySource.Judge(run.Item, SupplyAsk.Runner(run.Runner, run.Recipient, run.Patient, key));
                bool hard = w == SupplyMiss.Broken || w == SupplyMiss.Stolen || w == SupplyMiss.Locked || w == SupplyMiss.NoAccess || w == SupplyMiss.Banned;
                if (hard || !SupplySource.Claimed(run.Item, out var by) || !by.Equals(key))
                {
                    bad ??= $"{run.Runner?.Name} 送 {SupplySource.Name(run.Item)} 給 {run.Patient.Name}：{(hard ? SupplyRules.Words(w) : "沒有這個跑腿的佔用")}";
                }
            }
            Check("物資：跑腿拿的就是判定的那一件（佔用在、沒被上鎖或禁用擋住）", bad == null, bad ?? $"{runs} 趟");
        }
    }
}
