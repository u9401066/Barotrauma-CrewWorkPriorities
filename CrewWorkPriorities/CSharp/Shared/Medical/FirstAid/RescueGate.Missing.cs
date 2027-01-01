// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §21.2). Owner after fan-out: K1 (switch <CareFixes missingwhy>: says why per remedy).
// The signature of Explain is frozen: App/Incidents/Incidents.Crew.cs (K3) calls it.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Why a caregiver has nothing usable for a patient (2.22.2 §21.2). The 12-17 log said 「都沒有能用的東西」 seven times and
    /// could not prove that stock ran out: rationing, watched wounds, a dose in a crewmate's pocket and the verification
    /// were folded into one false. With &lt;CareFixes missingwhy&gt; each candidate remedy of each untreated affliction carries
    /// the first gate that stopped it, and the round counts them (「缺藥原因」).
    /// </summary>
    internal static partial class RescueGate
    {
        /// <summary>The first gate that stopped one remedy.</summary>
        internal enum Miss
        {
            /// <summary>None aboard (nor in our station).</summary>
            NoneAboard,
            /// <summary>The crew's last ones, kept for someone in danger (Watch.Reserve).</summary>
            Rationed,
            /// <summary>The wound is being watched (it heals by itself).</summary>
            Watched,
            /// <summary>In a crewmate's inventory.</summary>
            InPocket,
            /// <summary>Locked away (a locked container, the armory, stolen goods).</summary>
            Locked,
            /// <summary>Banned (ItemBans).</summary>
            Banned,
            /// <summary>Next to a source of harm.</summary>
            Unsafe,
            /// <summary>In a fabricator's or deconstructor's output.</summary>
            FabOutput,
            /// <summary>On the other side of the dock, or not ours to draw.</summary>
            OtherSide,
            /// <summary>Turned off by the verification, learnt useless this round, or an adapter's fact.</summary>
            Disabled,
            /// <summary>Its effects don't lower the affliction (§21.4).</summary>
            NotLowering,
            /// <summary>Not usable now (a contraindication, an active dose, a step, the skill or a limit).</summary>
            NotNow,
            /// <summary>Nothing known treats it.</summary>
            NoRemedy,
            /// <summary>2.22.10.2 K1: not ours to draw (the station's, or the sub's for a station dweller), or kept as a source's reserve.</summary>
            NotOurs,
            /// <summary>2.22.10.2 K1: another errand is already fetching it.</summary>
            Claimed,
            /// <summary>2.22.10.2 K1: in no room (outside the hull).</summary>
            Unreachable,
        }

        /// <summary>How many of each this round (distinct patient, affliction, remedy and reason).</summary>
        private static int[] missCounts => Mine.missCounts;
        /// <summary>The cases counted this round.</summary>
        private static HashSet<(int Patient, Identifier Affliction, Identifier Item, Miss Why)> missSeen => Mine.missSeen;
        /// <summary>Afflictions named in one line, remedies per affliction.</summary>
        private const int MissParts = 3, MissRemedies = 2;

        /// <summary>
        /// The "nothing usable" text for <paramref name="bot"/> and <paramref name="patient"/>: with missingwhy the reason per
        /// remedy, else the base text. When no remedy needs to be supplied, CarePlan says the surgery's or the
        /// board's reason instead of 「缺藥」. A dose in effect or a contraindication applies even with no stock.
        /// </summary>
        internal static string Explain(Character bot, Character patient, out bool aboardOnly)
        {
            aboardOnly = false;
            if (Reasons(bot, patient, count: false, out aboardOnly) is not string why)
            {
                aboardOnly = true;
                return "治療條件已變，等待重新評估";
            }
            return why;
        }

        /// <summary>
        /// 「撕裂傷 14 → 繃帶 船上 6（觀察中，剛受傷）｜High-Grade Medical Kit 1（留給危急的人）；…」 for the afflictions nothing is
        /// given for (null: none found). <paramref name="count"/>: add the cases to the round's counts.
        /// </summary>
        private static string Reasons(Character rescuer, Character patient, bool count) => Reasons(rescuer, patient, count, out _);

        /// <summary>
        /// <see cref="Reasons(Character, Character, bool)"/>; <paramref name="aboardOnly"/>: the block is unrelated to
        /// stock or access (8M-9). 2.22.8 bloodfit (8M-8): a blood pack that does not
        /// fit the patient (unknown type: O- only) is not named, and a remedy that waits for more of the affliction says its
        /// threshold (「現在不用（失血不到 40）」).
        /// </summary>
        private static string Reasons(Character rescuer, Character patient, bool count, out bool aboardOnly)
        {
            aboardOnly = false;
            if (rescuer == null || patient?.CharacterHealth == null) { return null; }
            var parts = new List<(Miss Why, string Text)>();
            foreach (var f in MedicalKnowledge.Assess(patient, rescuer))
            {
                if (!f.Item.IsEmpty) { continue; }
                var a = f.Affliction;
                // A finding can also list surgery supplies. Keep the first-aid candidate filters intact.
                var items = MedicalKnowledge.RemediesFor(a.Identifier)
                    .Where(r => r.From < 999f && !MedicalKnowledge.IsSurgical(r) && FitsBlood(r.Item, patient) &&
                        (!MedicalKnowledge.OptionalClaim(r, a, patient) || MedicalKnowledge.CountAboard(r.Item) > 0))
                    .Select(r => r.Item).Distinct().OrderByDescending(f.Missing.Contains).Take(MissRemedies).ToList();
                var said = new List<(Miss Why, string Text)>();
                if (items.Count == 0 && !f.Watched && MedicalKnowledge.RemediesFor(a.Identifier).Any(r => r.From < 999f && !FitsBlood(r.Item, patient)))
                {
                    // Only blood packs that don't fit: say so, not "nothing known".
                    Count(count, patient, a.Identifier, Identifier.Empty, Miss.NoneAboard);
                    said.Add((Miss.NoneAboard, BloodTypes.Known(patient) is string type ? $"沒有合 {BloodTypes.Display(type)} 的血袋" : "血型沒驗過，只能用 O-，船上拿不到"));
                }
                else if (items.Count == 0)
                {
                    var why = f.Watched ? Miss.Watched : Miss.NoRemedy;
                    Count(count, patient, a.Identifier, Identifier.Empty, why);
                    said.Add((why, f.Watched ? f.Problem ?? "觀察中" : $"沒有已知治法{(f.Problem != null ? $"（{f.Problem}）" : "")}"));
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var (why, text) = Gate(items[i], f, rescuer, patient);
                    Count(count, patient, a.Identifier, items[i], why);
                    string name = ItemPrefab.Prefabs.TryGet(items[i], out var prefab) ? prefab.Name.Value : items[i].Value;
                    said.Add((why, why == Miss.NoneAboard ? $"{name}（{text}）" : $"{name} 船上 {MedicalKnowledge.CountAboard(items[i])}（{text}）"));
                }
                string remedies = ReasonLine(said, out var gate, remedies: true);
                parts.Add((gate, $"{f.Name} {a.Strength:0} → {remedies}"));
            }
            string line = ReasonLine(parts, out var first);
            aboardOnly = line != null && !NeedsSupply(first);
            return line;
        }

        /// <summary>Stock and access can be fixed by a delivery. Waiting, contraindications and unproven treatments cannot.</summary>
        internal static bool NeedsSupply(Miss why) => why is not (Miss.NotNow or Miss.Watched or Miss.NoRemedy or Miss.Disabled or Miss.NotLowering or Miss.Banned);

        /// <summary>
        /// Keep the first missing remedy visible even if three earlier findings are waiting. Never put waiting or forbidden
        /// remedies under a shortage heading. Preserve the assessment order within each group and count every case above.
        /// </summary>
        internal static string ReasonLine(List<(Miss Why, string Text)> rows, out Miss first, bool remedies = false)
        {
            first = Miss.NoRemedy;
            if (rows.Count == 0) { return null; }
            var ranked = rows.OrderBy(r => r.Why == Miss.NoneAboard ? 0 : NeedsSupply(r.Why) ? 1 : 2).ToList();
            first = ranked[0].Why;
            bool supply = NeedsSupply(first);
            return string.Join(remedies ? "｜" : "；", ranked.Where(r => NeedsSupply(r.Why) == supply)
                .Take(remedies ? MissRemedies : MissParts).Select(r => r.Text));
        }

        /// <summary>
        /// 8M-8 (&lt;CareFixes bloodfit&gt;): not a blood pack, or one that fits the patient (BloodTypes.Fit; unknown: O- only).
        /// Review medical-6: with &lt;Medical safeblood&gt; off the bots give any pack, so every pack counts.
        /// </summary>
        private static bool FitsBlood(Identifier item, Character patient) => !TypeCounts(item) || BloodTypes.Fit(item, patient) > 0f;

        /// <summary>
        /// 2.26.0: the same rule for someone who isn't here (the rescue brief, Resuscitation.TakeAlong): by the known type of the
        /// one to be brought back, or null when it isn't known or they are several (O- only).
        /// </summary>
        internal static bool FitsBloodType(Identifier item, string type) => !TypeCounts(item) || BloodTypes.FitFor(item, type) > 0f;

        /// <summary>The item is a blood pack and the crew minds the types.</summary>
        private static bool TypeCounts(Identifier item) =>
            Fixes.CareBloodFit.On && MedicalKnowledge.Settings.SafeBlood && MedicalKnowledge.HasBloodTypes && MedicalKnowledge.IsBloodPackItem(item);

        /// <summary>The copies of one remedy with their gates (reused: <see cref="Gate"/> and <see cref="HardGatedOnly"/> don't nest).</summary>
        private static List<(Item Item, SupplyMiss Why)> explained => Mine.explained;

        /// <summary>
        /// The first gate that stopped the remedy, and its words. 2.22.10.2 K1: the gate of each copy is the one supply rule's
        /// (SupplySource.Explain with <see cref="GateAsk"/>), one explicit reason ("在碼頭另一側", "上鎖", "是站方的", "已有人去拿"),
        /// the copy nearest to usable named (<see cref="SupplyRules.Rank"/>).
        /// </summary>
        private static (Miss Why, string Text) Gate(Identifier item, MedicalKnowledge.Finding f, Character rescuer, Character patient)
        {
            var a = f.Affliction;
            if (f.Watched) { return (Miss.Watched, f.Problem ?? "觀察中"); }
            if (EffectScan.Declines(item, a.Identifier, rescuer, patient)) { return (Miss.Disabled, "整合事實：bot 不這樣用"); }
            if (MedicalKnowledge.NoUse(item, a.Identifier, rescuer, patient)) { return (Miss.Disabled, MedicalKnowledge.Unbacked(item, a.Identifier) ?? "這一局學到沒效"); }
            if (EffectScan.Unproven(item, a.Prefab, rescuer, patient)) { return (Miss.NotLowering, "效果不降這個病症"); }
            if (ItemBans.Banned(item)) { return (Miss.Banned, "禁用"); }
            // A missing bottle cannot fix a contraindication, nor justify a second dose while the first is working.
            bool held = false;
            string threshold = MedicalKnowledge.NotYet(item, a, patient.CharacterHealth, out held);
            string notNow = (Fixes.CareBloodFit.On ? threshold : null) ?? f.Problem ?? "現在用不上";
            if (held) { return (Miss.NotNow, notNow); }
            // No stock, but it may lie in a cabinet the players keep: then that is the reason.
            if (MedicalKnowledge.CountAboard(item) + MedicalKnowledge.StationStock(item) <= 0 && SupplySource.Explain(item, GateAsk(rescuer, patient), explained) == 0) { return (Miss.NoneAboard, "船上沒有"); }
            var limb = patient.CharacterHealth.GetAfflictionLimb(a);
            if (Watch.Keeps(patient, rescuer, limb, item)) { return (Miss.Rationed, "留給危急的人"); }
            if (rescuer.Inventory?.FindItem(i => i.Prefab.Identifier == item && i.Condition > 0f, recursive: true) != null) { return (Miss.NotNow, notNow); }
            if (SupplySource.Explain(item, GateAsk(rescuer, patient), explained) == 0) { return (Miss.NoneAboard, "船上沒有"); }
            var best = SupplyMiss.Broken;
            Item copy = null;
            foreach (var (i, why) in explained)
            {
                // Takeable: the remedy is within reach, so what stops it is its own condition (a step, the skill, too early).
                if (why == SupplyMiss.None) { return (Miss.NotNow, notNow); }
                if (copy == null || SupplyRules.Rank(why) < SupplyRules.Rank(best)) { (best, copy) = (why, i); }
            }
            return (ToMiss(best), Words(best, copy, item, patient));
        }

        /// <summary>2.22.10.2 K1: the round's category of a supply gate (2.22.10.1's buckets; NotOurs, Claimed and Unreachable appended).</summary>
        private static Miss ToMiss(SupplyMiss why) => why switch
        {
            SupplyMiss.Stolen or SupplyMiss.Locked or SupplyMiss.NoAccess => Miss.Locked,
            SupplyMiss.Banned => Miss.Banned,
            SupplyMiss.InHands => Miss.InPocket,
            SupplyMiss.MachineOutput => Miss.FabOutput,
            SupplyMiss.Hazard => Miss.Unsafe,
            SupplyMiss.OtherSide => Miss.OtherSide,
            SupplyMiss.NotOurs or SupplyMiss.Reserve => Miss.NotOurs,
            SupplyMiss.Claimed => Miss.Claimed,
            SupplyMiss.Unreachable => Miss.Unreachable,
            _ => Miss.NoneAboard,
        };

        /// <summary>
        /// 2.22.10.2 K1: one explicit reason for the copy nearest to usable: whose pocket, the other side (and whether it is being
        /// brought), whose it is (the station's or the sub's), else the supply rule's words.
        /// </summary>
        private static string Words(SupplyMiss why, Item copy, Identifier id, Character patient) => why switch
        {
            SupplyMiss.Locked when TakeGate.IsKept(copy) => PlayerFirstRule.Words(PlayerFirstVerdict.Kept),
            SupplyMiss.InHands => $"在 {(copy?.GetRootInventoryOwner() as Character)?.Name ?? "別人"} 身上",
            SupplyMiss.OtherSide => Resuscitation.AcrossAsked(patient, id) ? "在碼頭另一側，正在送過來" : "在碼頭另一側",
            SupplyMiss.NotOurs => OwnerOf(copy) == HomePlace.Station ? "是站方的" : "是船上的，不給站方",
            SupplyMiss.Hazard => "放在危險源旁邊",
            SupplyMiss.MachineOutput => "在製造機或分解機的成品槽",
            _ => SupplyRules.Words(why),
        };

        /// <summary>Whose a copy is at home: its record, or (what came from away) the place it lies in (as the supply rule reads it).</summary>
        private static HomePlace OwnerOf(Item copy)
        {
            if (copy == null) { return HomePlace.Away; }
            var origin = HomeScope.Origin(copy, quiet: true);
            return origin != HomePlace.Away ? origin : HomeScope.PlaceOf(copy.Submarine ?? copy.GetRootInventoryOwner()?.Submarine);
        }

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;): every copy of the remedy at home is out of this rescue's reach in a way no
        /// errand solves (<see cref="Stuck"/>): locked away, banned, next to a source of harm for a patient who is no last resort,
        /// not ours, or on the other side of the dock where no errand can bring it (the Help kind or the CPR runner off, our
        /// station not joined, a treatment away, or not that place's to give). Life-critical crafting then counts it as missing
        /// (MedicalKnowledge.Assess: play 12-21 made deusizine but no needle, "the needles are aboard"). False with the switch off,
        /// when the rescuer carries one, or none is known. 2.22.10.2 K1: each copy's gate is SupplySource.Explain's, and an errand
        /// could bring a copy over the dock when the errand's own ask (<see cref="AcrossAsk"/>) passes it.
        /// </summary>
        internal static bool HardGatedOnly(Identifier id, Character rescuer, Character patient)
        {
            if (!Fixes.CareBringAcross.On || rescuer == null || patient == null) { return false; }
            if (rescuer.Inventory?.FindItem(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true) != null) { return false; }
            if (SupplySource.Explain(id, GateAsk(rescuer, patient), explained) == 0) { return false; }
            bool runner = WorkBoard.IsOn(WorkKind.Help) && Resuscitation.Settings.Runner;
            var errandAsk = AcrossAsk(rescuer, patient);
            foreach (var (i, why) in explained)
            {
                if (why == SupplyMiss.None) { return false; }
                // 2.22.10.1 review (correct-r1-6): across counts as reachable only when an errand could bring that copy. Round 2
                // (medical-r2-1): nor when its errand found no runner and the rescuer's own fetch of it failed (AcrossStuck).
                // Round 4 (correct-r4-1): the same for a patient at CPR (CprAcrossStuck). Round 8 (correct-r8-2, r8-4): nor one
                // next to a source of harm unless the patient is a last resort, nor for a treatment away (the errand's ask says both).
                bool errand = why == SupplyMiss.OtherSide && runner && SupplySource.Judge(i, errandAsk) == SupplyMiss.None &&
                    !Resuscitation.AcrossStuck(patient, id) && !Resuscitation.CprAcrossStuck(patient, id);
                if (!Stuck(ToMiss(why), errand)) { return false; }
            }
            return true;
        }

        /// <summary>
        /// 2.22.10.1 (checked by cwp:selftest, pure): a copy that stops at <paramref name="why"/> is out of every rescue's reach:
        /// locked away or banned; on the other side of the dock with no <paramref name="errand"/> to bring it (2.22.10.2 K1: or not
        /// ours, which 2.22.10.1 counted as the other side); or (review round 8, correct-r8-2) next to a source of harm, which the
        /// supply rule says only for a patient who is no last resort. In a pocket, a machine's output or claimed: it can be had.
        /// </summary>
        internal static bool Stuck(Miss why, bool errand) =>
            why == Miss.Locked || why == Miss.Banned || why == Miss.Unsafe || ((why == Miss.OtherSide || why == Miss.NotOurs) && !errand);

        /// <summary>
        /// For cwp_med stock: the gate one item stops at for <paramref name="rescuer"/> treating where it stands ("可以拿" when
        /// none). 2.22.10.2 K1: SupplySource.Judge's single reason (<see cref="Words"/>).
        /// </summary>
        internal static string GateWords(Item item, Character rescuer)
        {
            if (item == null || rescuer == null) { return "?"; }
            var why = SupplySource.Judge(item, GateAsk(rescuer, null));
            return why == SupplyMiss.None ? "可以拿" : Words(why, item, item.Prefab.Identifier, null);
        }

        /// <summary>Counts one case once per round.</summary>
        private static void Count(bool count, Character patient, Identifier affliction, Identifier item, Miss why)
        {
            if (!count || !missSeen.Add((patient.ID, affliction, item, why))) { return; }
            missCounts[(int)why]++;
        }

        /// <summary>
        /// 「[CWP 回合] 缺藥原因：真的沒有 a、留給危急 b、觀察中 c、在別人身上 d、上鎖或禁用 e、不安全 f、驗證停用 g、效果不對 h」, the rest
        /// only when there are any (missingwhy always on since 2.22.9).
        /// </summary>
        internal static string MissingRoundLine()
        {
            int N(Miss m) => missCounts[(int)m];
            string extra = string.Concat(
                N(Miss.FabOutput) > 0 ? $"、成品槽 {N(Miss.FabOutput)}" : "",
                N(Miss.OtherSide) > 0 ? $"、碼頭另一側 {N(Miss.OtherSide)}" : "",
                N(Miss.NotNow) > 0 ? $"、拿得到但現在用不上 {N(Miss.NotNow)}" : "",
                N(Miss.NoRemedy) > 0 ? $"、沒有已知治法 {N(Miss.NoRemedy)}" : "",
                N(Miss.NotOurs) > 0 ? $"、不歸我們拿 {N(Miss.NotOurs)}" : "",
                N(Miss.Claimed) > 0 ? $"、已有人去拿 {N(Miss.Claimed)}" : "",
                N(Miss.Unreachable) > 0 ? $"、走不到 {N(Miss.Unreachable)}" : "");
            return $"[CWP 回合] 缺藥原因：真的沒有 {N(Miss.NoneAboard)}、留給危急 {N(Miss.Rationed)}、觀察中 {N(Miss.Watched)}、在別人身上 {N(Miss.InPocket)}、" +
                $"上鎖或禁用 {N(Miss.Locked) + N(Miss.Banned)}、不安全 {N(Miss.Unsafe)}、驗證停用 {N(Miss.Disabled)}、效果不對 {N(Miss.NotLowering)}{extra}";
        }

        /// <summary>The cases counted this round (each carries a category by construction), for the self-check.</summary>
        internal static int MissingCases => missSeen.Count;

        /// <summary>For the self-check: the categories' counts summed (equals <see cref="MissingCases"/>: every case has one).</summary>
        internal static int MissingCounted => missCounts.Sum();
    }
}
