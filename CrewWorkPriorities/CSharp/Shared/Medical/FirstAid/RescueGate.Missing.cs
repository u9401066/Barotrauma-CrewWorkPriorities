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
            /// <summary>Within reach, but not usable now (a step first, the skill, too early or too late).</summary>
            NotNow,
            /// <summary>Nothing known treats it.</summary>
            NoRemedy,
        }

        /// <summary>How many of each this round (distinct patient, affliction, remedy and reason).</summary>
        private static readonly int[] missCounts = new int[(int)Miss.NoRemedy + 1];
        /// <summary>The cases counted this round.</summary>
        private static readonly HashSet<(int Patient, Identifier Affliction, Identifier Item, Miss Why)> missSeen = new HashSet<(int, Identifier, Identifier, Miss)>();
        /// <summary>Afflictions named in one line, remedies per affliction.</summary>
        private const int MissParts = 3, MissRemedies = 2;

        /// <summary>
        /// The "nothing usable" text for <paramref name="bot"/> and <paramref name="patient"/>: with missingwhy the reason per
        /// remedy, else the base text.
        /// </summary>
        internal static string Explain(Character bot, Character patient) => Explain(bot, patient, out _);

        /// <summary>
        /// <see cref="Explain(Character, Character)"/>, and (2.22.8 missingnow, 8M-9) whether every remedy it names is aboard and
        /// within reach but not usable now (given already and waiting to work, a temporary measure on, too early): nothing is
        /// missing then, and CarePlan says the surgery's or the board's reason instead of 「缺藥」.
        /// </summary>
        internal static string Explain(Character bot, Character patient, out bool aboardOnly)
        {
            aboardOnly = false;
            if (Reasons(bot, patient, count: false, out aboardOnly) is not string why)
            {
                aboardOnly = false;
                return $"身上和船上拿得到的地方都沒有能用的東西：{MedicalKnowledge.Brief(patient, bot) ?? "?"}";
            }
            return why;
        }

        /// <summary>Clears the round's counts (Outcomes at the round start).</summary>
        internal static void ResetMissing()
        {
            System.Array.Clear(missCounts, 0, missCounts.Length);
            missSeen.Clear();
        }

        /// <summary>
        /// 「撕裂傷 14 → 繃帶 船上 6（觀察中，剛受傷）｜High-Grade Medical Kit 1（留給危急的人）；…」 for the afflictions nothing is
        /// given for (null: none found). <paramref name="count"/>: add the cases to the round's counts.
        /// </summary>
        private static string Reasons(Character rescuer, Character patient, bool count) => Reasons(rescuer, patient, count, out _);

        /// <summary>
        /// <see cref="Reasons(Character, Character, bool)"/>; <paramref name="aboardOnly"/>: every remedy named stopped at
        /// <see cref="Miss.NotNow"/> or <see cref="Miss.Watched"/> (8M-9). 2.22.8 bloodfit (8M-8): a blood pack that does not
        /// fit the patient (unknown type: O- only) is not named, and a remedy that waits for more of the affliction says its
        /// threshold (「現在不用（失血不到 40）」).
        /// </summary>
        private static string Reasons(Character rescuer, Character patient, bool count, out bool aboardOnly)
        {
            aboardOnly = false;
            if (rescuer == null || patient?.CharacterHealth == null) { return null; }
            var parts = new List<string>();
            bool onlyNow = true;
            foreach (var f in MedicalKnowledge.Assess(patient, rescuer))
            {
                if (!f.Item.IsEmpty) { continue; }
                var a = f.Affliction;
                var items = MedicalKnowledge.RemediesFor(a.Identifier).Where(r => r.From < 999f && !MedicalKnowledge.IsSurgical(r) && FitsBlood(r.Item, patient)).Select(r => r.Item).Distinct().Take(MissRemedies).ToList();
                var said = new List<string>();
                if (items.Count == 0 && !f.Watched && MedicalKnowledge.RemediesFor(a.Identifier).Any(r => r.From < 999f && !FitsBlood(r.Item, patient)))
                {
                    // Only blood packs that don't fit: say so, not "nothing known".
                    Count(count, patient, a.Identifier, Identifier.Empty, Miss.NoneAboard);
                    onlyNow = false;
                    said.Add(BloodTypes.Known(patient) is string type ? $"沒有合 {BloodTypes.Display(type)} 的血袋" : "血型沒驗過，只能用 O-，船上拿不到");
                }
                else if (items.Count == 0)
                {
                    Count(count, patient, a.Identifier, Identifier.Empty, f.Watched ? Miss.Watched : Miss.NoRemedy);
                    onlyNow &= f.Watched;
                    said.Add(f.Watched ? f.Problem ?? "觀察中" : $"沒有已知治法{(f.Problem != null ? $"（{f.Problem}）" : "")}");
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var (why, text) = Gate(items[i], f, rescuer, patient);
                    onlyNow &= why == Miss.NotNow || why == Miss.Watched;
                    Count(count, patient, a.Identifier, items[i], why);
                    string name = ItemPrefab.Prefabs.TryGet(items[i], out var prefab) ? prefab.Name.Value : items[i].Value;
                    said.Add(why == Miss.NoneAboard ? $"{name}（{text}）" : $"{name} {(i == 0 ? "船上 " : "")}{MedicalKnowledge.CountAboard(items[i])}（{text}）");
                }
                if (parts.Count < MissParts) { parts.Add($"{f.Name} {a.Strength:0} → {string.Join("｜", said)}"); }
            }
            aboardOnly = parts.Count > 0 && onlyNow;
            return parts.Count > 0 ? string.Join("；", parts) : null;
        }

        /// <summary>
        /// 8M-8 (&lt;CareFixes bloodfit&gt;): not a blood pack, or one that fits the patient (BloodTypes.Fit; unknown: O- only).
        /// Review medical-6: with &lt;Medical safeblood&gt; off the bots give any pack, so every pack counts.
        /// </summary>
        private static bool FitsBlood(Identifier item, Character patient) =>
            !Fixes.CareBloodFit.On || !MedicalKnowledge.Settings.SafeBlood || !MedicalKnowledge.HasBloodTypes || !MedicalKnowledge.IsBloodPackItem(item) ||
            BloodTypes.Fit(item, patient) > 0f;

        /// <summary>The words of a remedy within reach that is not usable now: with bloodfit the threshold it waits for, else the finding's.</summary>
        private static string NotNowWords(Identifier item, MedicalKnowledge.Finding f, Character patient) =>
            (Fixes.CareBloodFit.On ? MedicalKnowledge.NotYet(item, f.Affliction, patient.CharacterHealth) : null) ?? f.Problem ?? "現在用不上";

        /// <summary>The first gate that stopped the remedy, and its words.</summary>
        private static (Miss Why, string Text) Gate(Identifier item, MedicalKnowledge.Finding f, Character rescuer, Character patient)
        {
            var a = f.Affliction;
            if (f.Watched) { return (Miss.Watched, f.Problem ?? "觀察中"); }
            if (EffectScan.Declines(item, a.Identifier, rescuer, patient)) { return (Miss.Disabled, "整合事實：bot 不這樣用"); }
            if (MedicalKnowledge.NoUse(item, a.Identifier, rescuer, patient)) { return (Miss.Disabled, MedicalKnowledge.Unbacked(item, a.Identifier) ?? "這一局學到沒效"); }
            if (EffectScan.Unproven(item, a.Prefab, rescuer, patient)) { return (Miss.NotLowering, "效果不降這個病症"); }
            if (ItemBans.Banned(item)) { return (Miss.Banned, "禁用"); }
            if (MedicalKnowledge.CountAboard(item) + MedicalKnowledge.StationStock(item) <= 0) { return (Miss.NoneAboard, "船上沒有"); }
            var limb = patient.CharacterHealth.GetAfflictionLimb(a);
            if (Watch.Keeps(patient, rescuer, limb, item)) { return (Miss.Rationed, "留給危急的人"); }
            if (rescuer.Inventory?.FindItem(i => i.Prefab.Identifier == item && i.Condition > 0f, recursive: true) != null) { return (Miss.NotNow, NotNowWords(item, f, patient)); }
            RefreshAboard();
            var (side, consumer) = Where(rescuer, patient);
            Miss best = Miss.NoneAboard;
            string holder = null;
            bool any = false;
            foreach (var i in Aboard(item, out var list) ? list : Enumerable.Empty<Item>())
            {
                var root = i.GetRootInventoryOwner();
                // Only ours: what lies on a sub that is neither ours nor our station, and isn't on one of us, isn't stock.
                if (HomeScope.PlaceOf(i.Submarine ?? root?.Submarine) == HomePlace.Away && !(root is Character c && Patients.IsCrew(c))) { continue; }
                var why = ItemGate(i, rescuer, patient, side, consumer, out var who);
                // Takeable: the remedy is within reach, so what stops it is its own condition (a step, the skill, too early).
                if (why == null) { return (Miss.NotNow, NotNowWords(item, f, patient)); }
                if (!any || Rank(why.Value) < Rank(best)) { (best, holder) = (why.Value, who); }
                any = true;
            }
            if (!any) { return (Miss.NoneAboard, "船上沒有"); }
            return (best, best switch
            {
                Miss.InPocket => $"在 {holder} 身上",
                Miss.OtherSide => Resuscitation.AcrossAsked(patient, item) ? "在碼頭另一側，正在送過來" : "在碼頭另一側或不是我們的",
                Miss.Unsafe => "放在危險源旁邊",
                Miss.FabOutput => "在製造機或分解機的成品槽",
                Miss.Banned => "禁用",
                _ => "上鎖",
            });
        }

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;): every copy of the remedy at home is out of this rescue's reach in a way no
        /// errand solves (<see cref="Stuck"/>): locked away, banned, next to a source of harm for a patient who is no last resort,
        /// or on the other side of the dock where no errand can bring it (the Help kind or the CPR runner off, our station not
        /// joined, a treatment away, or not that place's to give: <see cref="HomeScope.RescueAcross"/>). Life-critical crafting then counts it as missing (MedicalKnowledge.Assess: play 12-21 made
        /// deusizine but no needle, "the needles are aboard"). False with the switch off, when the rescuer carries one, or none is known.
        /// </summary>
        internal static bool HardGatedOnly(Identifier id, Character rescuer, Character patient)
        {
            if (!Fixes.CareBringAcross.On || rescuer == null || patient == null) { return false; }
            if (rescuer.Inventory?.FindItem(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true) != null) { return false; }
            RefreshAboard();
            if (!Aboard(id, out var list)) { return false; }
            var (side, consumer) = Where(rescuer, patient, out var place);
            bool runner = WorkBoard.IsOn(WorkKind.Help) && Resuscitation.Settings.Runner;
            bool last = LastResort(patient);
            bool any = false;
            foreach (var i in list)
            {
                var root = i.GetRootInventoryOwner();
                if (HomeScope.PlaceOf(i.Submarine ?? root?.Submarine) == HomePlace.Away && !(root is Character c && Patients.IsCrew(c))) { continue; }
                var why = ItemGate(i, rescuer, patient, side, consumer, out _);
                // 2.22.10.1 review (correct-r1-6): across counts as reachable only when an errand could bring that copy. Round 2
                // (medical-r2-1): nor when its errand found no runner and the rescuer's own fetch of it failed (AcrossStuck).
                // Round 4 (correct-r4-1): the same for a patient at CPR (CprAcrossStuck). Round 8 (correct-r8-2, r8-4): nor one
                // next to a source of harm unless the patient is a last resort (NearestAcross's rule), nor for a treatment away.
                bool errand = why == Miss.OtherSide && runner && HomeScope.Station != null && HomeScope.Joined && Loose(i, rescuer, risky: last) &&
                    HomeScope.RescueAcross(Lying(i), place, HomeScope.Origin(i, quiet: true), consumer, false) &&
                    !Resuscitation.AcrossStuck(patient, id) && !Resuscitation.CprAcrossStuck(patient, id);
                if (why == null || !Stuck(why.Value, errand)) { return false; }
                any = true;
            }
            return any;
        }

        /// <summary>
        /// 2.22.10.1 (checked by cwp:selftest, pure): a copy that stops at <paramref name="why"/> is out of every rescue's reach:
        /// locked away or banned; on the other side of the dock with no <paramref name="errand"/> to bring it; or (review round
        /// 8, correct-r8-2) next to a source of harm, which <see cref="ItemGate"/> says only for a patient who is no last resort
        /// and nobody takes for him (on the treatment's side or over the dock). In a pocket or a machine's output: it can be had.
        /// </summary>
        internal static bool Stuck(Miss why, bool errand) =>
            why == Miss.Locked || why == Miss.Banned || why == Miss.Unsafe || (why == Miss.OtherSide && !errand);

        /// <summary>The gate one item stops at, in <see cref="MayTake"/>'s order (null: it may be taken).</summary>
        private static Miss? ItemGate(Item item, Character rescuer, Character patient, HomePlace side, HomePlace consumer, out string holder)
        {
            holder = null;
            if (item.Illegitimate || item.ParentInventory?.Locked == true || Armory.IsLocked(item, rescuer)) { return Miss.Locked; }
            if (ItemBans.Banned(item.Prefab)) { return Miss.Banned; }
            var root = item.GetRootInventoryOwner();
            if (root is Character other && other != rescuer)
            {
                holder = other.Name;
                return Miss.InPocket;
            }
            if (root != rescuer && Fabrication.NotForTaking(item)) { return Miss.FabOutput; }
            // A life-critical patient may draw from next to a source of harm (Reachable's last resort): not a gate then.
            if (root != rescuer && !LastResort(patient) && Hazards.Unsafe(item)) { return Miss.Unsafe; }
            var lying = HomeScope.PlaceOf(item.Submarine ?? root?.Submarine);
            return HomeScope.RescueSource(lying, side, HomeScope.Origin(item, quiet: true), consumer, false) ? (Miss?)null : Miss.OtherSide;
        }

        /// <summary>
        /// The usable items of a prefab (after <see cref="RefreshAboard"/>): the walked table, or (snapshot) the prefab's items
        /// from the per-second snapshot, kept with the table for its <see cref="CacheTime"/>. APPROX with the snapshot: up to a
        /// game second older than the table alone.
        /// </summary>
        private static bool Aboard(Identifier id, out List<Item> items)
        {
            if (aboard.TryGetValue(id, out items)) { return items.Count > 0; }
            if (!ItemScan.Snapshot) { return false; }
            items = new List<Item>();
            foreach (var item in ItemScan.ByPrefab(id))
            {
                if (!item.Removed && item.Condition > 0f) { items.Add(item); }
            }
            aboard[id] = items;
            return items.Count > 0;
        }

        /// <summary>For cwp_med stock: the gate one item stops at for <paramref name="rescuer"/> treating where it stands ("可以拿" when none).</summary>
        internal static string GateWords(Item item, Character rescuer)
        {
            if (item == null || rescuer == null) { return "?"; }
            var (side, consumer) = Where(rescuer, null);
            return ItemGate(item, rescuer, null, side, consumer, out var holder) switch
            {
                null => "可以拿",
                Miss.InPocket => $"在 {holder} 身上",
                Miss.OtherSide => "碼頭另一側或不是我們的",
                Miss.Unsafe => "危險源旁",
                Miss.FabOutput => "成品槽",
                Miss.Banned => "禁用",
                _ => "上鎖",
            };
        }

        /// <summary>Which gate to name when the remedy's items stop at different ones: the one nearest to being usable.</summary>
        private static int Rank(Miss m) => m switch
        {
            Miss.InPocket => 0,
            Miss.OtherSide => 1,
            Miss.Unsafe => 2,
            Miss.FabOutput => 3,
            Miss.Locked => 4,
            _ => 5,
        };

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
                N(Miss.NoRemedy) > 0 ? $"、沒有已知治法 {N(Miss.NoRemedy)}" : "");
            return $"[CWP 回合] 缺藥原因：真的沒有 {N(Miss.NoneAboard)}、留給危急 {N(Miss.Rationed)}、觀察中 {N(Miss.Watched)}、在別人身上 {N(Miss.InPocket)}、" +
                $"上鎖或禁用 {N(Miss.Locked) + N(Miss.Banned)}、不安全 {N(Miss.Unsafe)}、驗證停用 {N(Miss.Disabled)}、效果不對 {N(Miss.NotLowering)}{extra}";
        }

        /// <summary>The cases counted this round (each carries a category by construction), for the self-check.</summary>
        internal static int MissingCases => missSeen.Count;

        /// <summary>For the self-check: the categories' counts summed (equals <see cref="MissingCases"/>: every case has one).</summary>
        internal static int MissingCounted => missCounts.Sum();
    }
}
