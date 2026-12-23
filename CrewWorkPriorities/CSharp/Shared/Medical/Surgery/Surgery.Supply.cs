// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §2 C0, K2.2, K2.5, K3.2, K5.3): what the operation tells the others. Signatures frozen
// at C0; owner after C0: K2 (this file is also where K2 moves the surgeon's supply code: Surgery.Operating.cs and
// Surgery.Operate.cs are near 400 lines). Callers: HandsOn by the Treat offer, the care plan, the CPR watch, BeingTreated and
// the 手術 (b) check (wired at C0); Keeps by K3's floor sweep and cleanup filters; MissingFor by K5's surgical crafting.
// 2.22.10.2 K2 fills them: HandsOn is AtWork without a fetch or an arrest nobody covers (a fix, no switch: SPEC K2.5); Keeps
// holds a planned or surgery tool by a live operation; MissingFor answers from the surgeon's last refused gate.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The operation's answers to the other packages (2.22.10.2 C0 contract, K2 fills).</summary>
    internal static partial class Surgery
    {
        /// <summary>2.22.10.2 K2: what the operation knows about its supplies (the rest of the Op is in Surgery.Operate.cs).</summary>
        internal sealed partial class Op
        {
            /// <summary>Every item the plan uses, the kit and a needle put in first (Keeps reads it; set at the start).</summary>
            public readonly HashSet<Identifier> Needs = new HashSet<Identifier>();
            /// <summary>The supply question of this operation (the surgeon, the patient, the bed: set at the start).</summary>
            public SupplyAsk Ask;
            /// <summary>The very item the surgeon went to get (null: none); the last one an abandoned fetch gave up on.</summary>
            public Item Picked, GaveUp;
            /// <summary>How many of each planned item the surgeon carried when the fetch started (the eviction check).</summary>
            public readonly Dictionary<Identifier, int> CarriedBefore = new Dictionary<Identifier, int>();
            /// <summary>Re-picks after an abandoned fetch, fetched items that turned out not to be the picked one, planned tools evicted.</summary>
            public int Repicks, Mismatches, Evictions;
            /// <summary>&lt;CareFixes makeroom&gt;: a planned tool was evicted, so room is made (and the kit taken) before every fetch.</summary>
            public bool RoomFirst;
            /// <summary>&lt;CareFixes urgentonly&gt;: the plan was cut to the urgent operations at the start.</summary>
            public bool UrgentOnly;
            /// <summary>&lt;CareFixes cutinarrest&gt;: who covered the arrest last (a name, or AutoPulse).</summary>
            public string CoverBy;
            /// <summary>When the arrest was last seen covered (NaN: never).</summary>
            public double CoverAt = double.NaN;
            /// <summary>The cut-in-arrest line was said; the needle went in first (or there was none to put in).</summary>
            public bool ArrestSaid, NeedleDone;
            /// <summary>2.22.10.2 review (medical-3): the arrest needle ToFetch asked for (empty: none); its failed fetch goes on without it.</summary>
            public Identifier Needle = Identifier.Empty;
            /// <summary>2.22.10.2 review (supply-2): the fetch waits for a copy another errand claimed (said once per item).</summary>
            public Identifier WaitSaid = Identifier.Empty;
        }

        /// <summary>
        /// Items a refused gate found missing, by patient, with when and (2.22.10.2 review supply-4) how many of the closing item the
        /// gate wanted and (recheck 2, r2a-4) whose gate it was (MissingFor; forgotten after <see cref="MissingKeep"/> s).
        /// </summary>
        private static Dictionary<Character, (double At, List<Identifier> Ids, int CloseNeed, Character Surgeon)> missing => Mine.missing;
        /// <summary>The sutures the gate being asked wanted (1 for every other item); SurgeonGate sets it with gateMissing.</summary>
        private static ref int gateNeed => ref Mine.gateNeed;
        /// <summary>2.22.10.2 recheck 2 (r2a-4): the surgeon whose gate is being asked; SurgeonGate sets it with gateMissing.</summary>
        private static ref Character gateSurgeon => ref Mine.gateSurgeon;
        /// <summary>A refused gate's missing items count this long (s).</summary>
        private const double MissingKeep = 60.0;
        /// <summary>2.22.10.2 recheck 3 (r3a-2): when a caregiver's gate last passed, by patient (another's refusal then writes no record).</summary>
        private static Dictionary<Character, double> gatePassed => Mine.gatePassed;
        /// <summary>APPROX: one appraisal round of the board (1 s) and its jitter: a pass this recent outweighs another caregiver's refusal.</summary>
        private const double PassHold = 1.5;
        /// <summary>The surgery tools of Neurotrauma's tag (NtBridge.SurgeryTools), copied so Keeps needs no interface enumerator.</summary>
        private static HashSet<Identifier> surgeryTools => Mine.surgeryTools;
        /// <summary>Within this of the operation's hands a planned or surgery tool is kept (px; the kit's own reach is 200).</summary>
        private const float KeepReach = 300f;

        /// <summary>
        /// The operation's hands are at the patient now (cutting, closing, dosing at the table), not away fetching tools: the
        /// Treat offer, the care plan's Treat step, the CPR watch's "nobody at CPR" and BeingTreated ask this (SPEC K2.5).
        /// <see cref="AtWork"/> itself stays as it is (holdround's Worker reads it). 2.22.10.2 K2: not while the surgeon is
        /// fetching (<see cref="Op.FetchId"/>), nor while the patient is in an arrest nobody covers (the CPR call must go out).
        /// </summary>
        internal static bool HandsOn(Character p)
        {
            if (!AtWork(p) || OpOf(p) is not Op op || op.FetchId != null) { return false; }
            return Resuscitation.UncoveredArrest(p) == null || CprCover(p, op.Hands) != null;
        }

        /// <summary>
        /// A surgery tool (NtBridge.SurgeryTools) or an item a live operation plans, that no cleanup may take now: the picked one,
        /// or one lying in the patient's or the hands' room or within <see cref="KeepReach"/> of the hands (SPEC K3.2; FloorSweep,
        /// vanilla's cleanup filter and the carry ledger's return ask). No allocation.
        /// </summary>
        internal static bool Keeps(Item item)
        {
            if (item == null || item.Removed || ops.Count == 0) { return false; }
            var id = item.Prefab.Identifier;
            RefreshTools();
            foreach (var op in ops.Values)
            {
                if (op.Finished && !OpenCheap(op)) { continue; }
                if (item == op.Picked) { return true; }
                if (!op.Needs.Contains(id) && !surgeryTools.Contains(id)) { continue; }
                var hands = op.Hands;
                var hull = item.CurrentHull;
                if (hull != null && (hull == op.Patient.CurrentHull || hull == hands?.CurrentHull)) { return true; }
                if (hands != null && Vector2.DistanceSquared(item.WorldPosition, hands.WorldPosition) < KeepReach * KeepReach) { return true; }
            }
            return false;
        }

        /// <summary>NtBridge.SurgeryTools copied when its size changed (K4 fills it at load).</summary>
        private static void RefreshTools()
        {
            var tools = NtBridge.SurgeryTools;
            if (tools.Count == surgeryTools.Count) { return; }
            surgeryTools.Clear();
            foreach (var t in tools) { surgeryTools.Add(t); }
        }

        /// <summary>Something this operation opened is still open, by its own record (no allocation, unlike <see cref="Op.Open"/>).</summary>
        private static bool OpenCheap(Op op)
        {
            foreach (var l in op.Progress.Opened)
            {
                if (!op.Progress.Closed.Contains(l)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The items whose lack stopped <paramref name="p"/>'s operation at its last gate, into <paramref name="into"/> (cleared first);
        /// the count. K5's surgical crafting reads it (SPEC K5.3). 2.22.10.2 K2: from the surgeon's last refused gate within a
        /// minute. 2.22.10.2 review (supply-4): an item is listed when fewer copies pass the supply rule (SupplySource.Explain, None)
        /// than the gate wanted (the sutures for the limbs left, else one): locked, banned, pocketed or not ours count as missing,
        /// as RescueGate.HardGatedOnly counts a remedy; never one on the other side of the dock (bringacross brings that). Recheck 2
        /// (r2a-4): asked as the gate's surgeon, so one that surgeon may not open counts as missing and its own pocket as usable.
        /// </summary>
        internal static int MissingFor(Character p, List<Identifier> into) => MissingFor(p, into, null);

        /// <summary><see cref="MissingFor(Character, List{Identifier})"/> with how many more usable copies of each it takes (2.25.0).</summary>
        internal static int MissingFor(Character p, List<Identifier> into, List<int> more)
        {
            into?.Clear();
            more?.Clear();
            if (into == null || p == null || !missing.TryGetValue(p, out var record)) { return 0; }
            if (GameClock.Now - record.At > MissingKeep || p.Removed || p.IsDead)
            {
                missing.Remove(p);
                return 0;
            }
            // 2.22.10.2 recheck 2 (r2a-4): asked as the gate's surgeon, so a copy that surgeon may not open (NoAccess) counts as missing.
            var surgeon = record.Surgeon != null && !record.Surgeon.Removed && !record.Surgeon.IsDead ? record.Surgeon : null;
            var ask = AskFor(surgeon, p, null);
            var close = MedicalKnowledge.SurgeryRules?.Close ?? Identifier.Empty;
            foreach (var id in record.Ids)
            {
                int need = id == close ? System.Math.Max(1, record.CloseNeed) : 1, usable = 0;
                bool across = false;
                SupplySource.Explain(id, ask, explained);
                foreach (var (_, why) in explained)
                {
                    if (why == SupplyMiss.None) { usable++; }
                    else if (why == SupplyMiss.OtherSide) { across = true; }
                }
                explained.Clear();
                if (usable >= need || across) { continue; }
                into.Add(id);
                more?.Add(need - usable);
            }
            return into.Count;
        }

        /// <summary>
        /// 2.26.0 (X1): what the operation for this one affliction still lacks aboard, into <paramref name="into"/>, however busy or skilled the
        /// surgeons are now: the instruments (two or more of a missing kit's: the kit), what it uses up, a suture, a painkiller. Never what only
        /// lies on the other side of the dock. The same supply question as the surgeon's gate (<see cref="SurgeonGate"/>).
        /// </summary>
        internal static int Lacks(Character p, Character m, Affliction a, List<Identifier> into)
        {
            into.Clear();
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null || p == null || m == null || !Settings.Operate || !Capabilities.Has(Capability.Surgery)) { return 0; }
            var limb = a.Prefab.LimbSpecific ? p.CharacterHealth.GetAfflictionLimb(a)?.type ?? LimbType.None : LimbType.None;
            var plan = PlanFor(new[] { new Finding(a.Identifier, a.Strength, limb) }, MedicalKnowledge.Operations, SettingOn, Settings.Procedures);
            if (plan.Empty) { return 0; }
            var ask = AskFor(m, p, plan);
            bool kit = KitAboard(m, rules, ask);
            int kitTools = 0;
            foreach (var (id, count) in ItemsFor(plan, rules))
            {
                bool inKit = rules.KitTools.Contains(id) && NtBridge.HasKitTool(id.Value);
                if ((inKit && kit) || SupplySource.Count(id, ask) >= count || AcrossTheDock(id, ask)) { continue; }
                into.Add(id);
                if (inKit && Settings.Kit && !rules.Kit.IsEmpty) { kitTools++; }
            }
            if (kitTools > 1)
            {
                into.RemoveAll(rules.KitTools.Contains);
                into.Insert(0, rules.Kit);
            }
            if (!NumbOk(MedicalKnowledge.Strongest(p, Analgesia), MedicalKnowledge.Strongest(p, Unconsciousness), StartBar(p)) && Painkiller(m, p, carriedOnly: false) == null &&
                FirstAidRules.AnaesthesiaBar(p.CharacterHealth) == null && FirstPainkiller(m, rules) is Identifier pain && !AcrossTheDock(pain, ask))
            {
                into.Add(pain);
            }
            return into.Count;
        }

        /// <summary>A usable copy lies on the other side of the dock only: brought over, not missing.</summary>
        private static bool AcrossTheDock(Identifier id, in SupplyAsk ask)
        {
            SupplySource.Explain(id, ask, explained);
            bool across = false;
            foreach (var (_, why) in explained) { across |= why == SupplyMiss.OtherSide; }
            explained.Clear();
            return across;
        }

        /// <summary>2.25.0: a caregiver's gate for this patient passed after <paramref name="at"/>, or the operation is under way: nothing is missing any more.</summary>
        internal static bool Supplied(Character p, double at) => OpOf(p) != null || (gatePassed.TryGetValue(p, out double passed) && passed > at);

        /// <summary>
        /// A surgeon's gate answered <paramref name="why"/> (null: it may operate): the items it missed are kept for MissingFor.
        /// Recheck 3 (r3a-2): a refusal while another caregiver's gate for <paramref name="p"/> passed within <see cref="PassHold"/>
        /// writes nothing (the record would follow whichever bot the board appraised last, not one that can operate).
        /// </summary>
        private static string Missed(Character p, string why)
        {
            if (p == null) { return why; }
            double now = GameClock.Now;
            if (why == null)
            {
                missing.Remove(p);
                if (gatePassed.Count > 32) { gatePassed.Clear(); }
                gatePassed[p] = now;
                return why;
            }
            if (gateMissing.Count == 0 || (gatePassed.TryGetValue(p, out double passed) && now - passed < PassHold)) { return why; }
            if (missing.Count > 32) { missing.Clear(); }
            var ids = missing.TryGetValue(p, out var record) ? record.Ids : new List<Identifier>();
            ids.Clear();
            ids.AddRange(gateMissing);
            missing[p] = (now, ids, gateNeed, gateSurgeon);
            return why;
        }

        /// <summary>
        /// The supply question of an operation: <paramref name="m"/> takes and uses it, for <paramref name="p"/>, at their bed when they
        /// are by one (else where they lie); a life is at stake when the plan is urgent, the patient dying or on a deadline (a hold's
        /// lapse, the round's end): both sides of the dock count then (SPEC §1.2, with &lt;CareFixes bringacross&gt;).
        /// </summary>
        internal static SupplyAsk AskFor(Character m, Character p, OpPlan plan)
        {
            var site = p != null && InZone(p) ? BedOf(p)?.Item : null;
            return SupplyAsk.Surgery(m, p, site, LifeAt(p, plan));
        }

        /// <summary>A life hangs on this operation: an urgent plan, a death forecast or a deadline (Triage.Deadline finite).</summary>
        internal static bool LifeAt(Character p, OpPlan plan)
        {
            if (plan != null && plan.Urgent) { return true; }
            return p != null && (Dying(p) || Triage.Deadline(p) < double.PositiveInfinity);
        }

        /// <summary>
        /// 2.22.10.2 K2 (&lt;CareFixes prepurgent&gt;): a life waits for an operation now: a fresh Life want on the board, or an urgent
        /// operation under way. No allocation (struct enumerators).
        /// </summary>
        internal static bool LifeAwaits(double now)
        {
            foreach (var w in wants.Values)
            {
                if (w.Life && now - w.At <= WantFresh && !ops.ContainsKey(w.Patient)) { return true; }
            }
            foreach (var op in ops.Values)
            {
                if (!op.Finished && op.Plan != null && op.Plan.Urgent) { return true; }
            }
            return false;
        }
    }
}
