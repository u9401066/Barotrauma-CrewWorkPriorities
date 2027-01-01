using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1 醫療 hotfix (12-09: the whole ship burned by Ignis Latex, eight tubes of ointment aboard and nobody used one,
    /// the medic kept asking for a UNSC Hemostatic Foam):
    /// - a medical.xml &lt;Treat type="…"&gt; row is put on every affliction of that type that has no row of its own for
    ///   the item (<see cref="ExpandTypes"/>): Neurotrauma's ointment and Plastiseal lower "burn" through vanilla's
    ///   ReduceAfflictionOnLimb, which matches the type too, so they treat Enhanced Armaments' latex burns and EK's frostbite;
    /// - an item's declaration that its own effects don't back (<see cref="Backed"/>) isn't used, and one whose effects
    ///   only reach whoever uses it (the Foam) is used on oneself only (<see cref="NoUse"/>, &lt;Medical verify&gt;);
    /// - what medical.xml says to &lt;Ignore&gt; is nothing to use an item for (<see cref="OnlyForIgnored"/>).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        internal sealed partial class Remedy
        {
            /// <summary>Expanded from a &lt;Treat type="…"&gt; row for this affliction type (empty: by its own id, or not a row).</summary>
            public Identifier ByType;
        }

        internal static partial class Settings
        {
            /// <summary>
            /// &lt;Medical verify&gt; (2.21.1): a declaration the item's own effects don't back isn't used, and one that only
            /// reaches the user is used on oneself only. Off: as 2.21.0 (only what was learnt not to help is left out).
            /// </summary>
            public static bool Verify = true;
        }

        /// <summary>medical.xml &lt;Treat type="…"&gt; rows, expanded once every pack and &lt;Ignore&gt; is read.</summary>
        private static readonly List<XElement> typeRows = new List<XElement>();
        /// <summary>What the type rows were put on, for cwp_medical ("ointment（type burn）→ scp_firelatexburn、freeze").</summary>
        private static readonly List<string> typeExpanded = new List<string>();
        /// <summary>Declarations the item's effects don't back: (item, affliction) → only reaches the user.</summary>
        private static readonly Dictionary<(Identifier Item, Identifier Affliction), bool> unbacked = new Dictionary<(Identifier, Identifier), bool>();

        /// <summary>
        /// Every &lt;Treat type="T"&gt; row on each affliction of type T that isn't T itself (that one has its own rows),
        /// nor in except="…", nor &lt;Ignore&gt;d, nor a symptom or a buff, and has no medical.xml row for the item yet (the
        /// specific row wins). A type nothing has is no warning: that mod isn't there.
        /// </summary>
        private static void ExpandTypes()
        {
            foreach (var e in typeRows)
            {
                var items = Ids(e, "item").Where(i => ItemPrefab.Prefabs.ContainsKey(i)).ToList();
                var except = new HashSet<Identifier>(Ids(e, "except"));
                foreach (var type in Ids(e, "type"))
                {
                    var hits = new List<string>();
                    foreach (var c in conditions.Values.OrderBy(c => c.Prefab.Identifier.Value))
                    {
                        var id = c.Prefab.Identifier;
                        if (c.Prefab.AfflictionType != type || id == type || except.Contains(id) || ignored.ContainsKey(id) || c.Symptom || c.Prefab.IsBuff) { continue; }
                        var fresh = items.Where(i => !c.Remedies.Any(r => r.Item == i && r.Source == Source.Table)).ToList();
                        if (fresh.Count == 0) { continue; }
                        TreatRow(e, fresh, new[] { c }, type);
                        hits.Add(id.Value);
                    }
                    if (hits.Count > 0) { typeExpanded.Add($"{string.Join("、", items.Select(i => i.Value))}（type {type}）→ {string.Join("、", hits)}"); }
                }
            }
            typeRows.Clear();
        }

        /// <summary>
        /// After the build: each item's declaration that no medical.xml or Neurotrauma entry for the same item replaces,
        /// and that its own effects don't back, is noted (kept on the list: cwp_medical and the self-test still show it).
        /// </summary>
        private static void VerifyDeclared()
        {
            unbacked.Clear();
            unknownSaid.Clear();
            foreach (var c in conditions.Values)
            {
                foreach (var r in c.Remedies)
                {
                    // A declaration and a correction coexist in the report. Never let the declaration reintroduce
                    // a treatment excluded in every case. A separate valid case still stands.
                    if (r.Source == Source.Table && r.From >= 999f &&
                        !c.Remedies.Any(o => o.Item == r.Item && o.Source != Source.Declared && o.Effect > 0f && o.From < 999f))
                    {
                        (c.Excluded ??= new HashSet<Identifier>()).Add(r.Item);
                    }
                    if (r.Source != Source.Declared || r.Effect <= 0f || c.Remedies.Any(o => o.Source != Source.Declared && o.Item == r.Item)) { continue; }
                    if (!Backed(r.Item, c.Prefab)) { unbacked[(r.Item, c.Prefab.Identifier)] = OnlyOnUser(r.Item, c.Prefab); }
                }
            }
        }

        /// <summary>
        /// The item's own effects lower it on the patient (by its id or type): directly, or through what they add (stabilozine's
        /// marker lowers every poison). An item Neurotrauma runs code for can't be read from its XML: counted as backed.
        /// </summary>
        internal static bool Backed(Identifier item, AfflictionPrefab p)
        {
            if (!ItemPrefab.Prefabs.TryGet(item, out var prefab) || Derivation.Coded(item)) { return true; }
            var reach = Derivation.ReachOf(prefab);
            if (reach.PatientKeys.Contains(p.Identifier) || reach.PatientKeys.Contains(p.AfflictionType)) { return true; }
            foreach (var added in reach.PatientAdds)
            {
                if (!AfflictionPrefab.Prefabs.TryGet(added, out var marker)) { continue; }
                var keys = Derivation.AfflictionReduces(marker);
                if (keys.Contains(p.Identifier) || keys.Contains(p.AfflictionType)) { return true; }
                // A marker that gives resistance to it (vanilla's antiparalysis: paralysisresistance turns the rise into a fall).
                if (Resists(marker, p)) { return true; }
            }
            return false;
        }

        /// <summary>One of the marker's effects gives resistance for the affliction (by its id or type) above zero.</summary>
        internal static bool Resists(AfflictionPrefab marker, AfflictionPrefab p)
        {
            foreach (var effect in marker.Effects)
            {
                if (System.Math.Max(effect.MinResistance, effect.MaxResistance) <= 0f) { continue; }
                foreach (var id in effect.ResistanceFor)
                {
                    if (id == p.Identifier || id == p.AfflictionType) { return true; }
                }
            }
            return false;
        }

        /// <summary>Not backed on the patient, but its effects lower it on whoever uses it (the Foam: vanilla turns Character onto the user).</summary>
        internal static bool OnlyOnUser(Identifier item, AfflictionPrefab p)
        {
            if (Backed(item, p) || !ItemPrefab.Prefabs.TryGet(item, out var prefab)) { return false; }
            var keys = Derivation.ReachOf(prefab).UserKeys;
            return keys.Contains(p.Identifier) || keys.Contains(p.AfflictionType);
        }

        /// <summary>
        /// Not to be used for this affliction: learnt this round not to help (Efficacy), or (&lt;Medical verify&gt;) a
        /// declaration its effects don't back, unless they reach the user and the user is the patient. With no user or
        /// patient known (the reports) as for someone else.
        /// </summary>
        internal static bool NoUse(Identifier item, Identifier affliction, Character user, Character patient)
        {
            if (Efficacy.Useless(item, affliction)) { return true; }
            if (ExcludedByTable(item, affliction)) { return true; }
            return Settings.Verify && unbacked.TryGetValue((item, affliction), out bool onlyUser) && (!onlyUser || user == null || user != patient);
        }

        /// <summary>A table veto applies independently of automatic effect verification.</summary>
        internal static bool ExcludedByTable(Identifier item, Identifier affliction) =>
            Of(affliction)?.Excluded?.Contains(item) == true;

        /// <summary>Why the declaration isn't used (null: it is).</summary>
        internal static string Unbacked(Identifier item, Identifier affliction)
        {
            Build();
            return !Settings.Verify || !unbacked.TryGetValue((item, affliction), out bool onlyUser) ? null : onlyUser ? "效果只作用在使用的人自己身上" : "物品自己的效果不降這個病症";
        }

        /// <summary>medical.xml &lt;Hold&gt;s this affliction (a stasis bag): nobody treats it.</summary>
        internal static bool HeldAffliction(Identifier affliction)
        {
            Build();
            return holds.Any(h => h.Affliction == affliction);
        }

        /// <summary>The item makes a state some entry requires (a step: the bandage for the cast), for the self-test.</summary>
        internal static bool IsMaker(Identifier item)
        {
            Build();
            return makerItems.Contains(item);
        }

        /// <summary>
        /// Everything there the item would treat is not to be used (<see cref="NoUse"/>): why ("沒有效果" when learnt, else
        /// what is wrong with the declaration), or null.
        /// </summary>
        private static string OnlyForUseless(Identifier item, List<Affliction> on, Character user, Character patient)
        {
            if (!Efficacy.AnyUseless && (!Settings.Verify || unbacked.Count == 0)) { return null; }
            var targets = on.Where(a => Counted(a) && Treats(item, a)).ToList();
            if (!Watch.EveryTargetWatched(targets.Select(a => NoUse(item, a.Identifier, user, patient)))) { return null; }
            return targets.Any(a => Efficacy.Useless(item, a.Identifier)) ? "沒有效果" : Unbacked(item, targets[0].Identifier) ?? "沒有效果";
        }

        /// <summary>2.21.1: everything there the item would treat is &lt;Ignore&gt;d (a sutured wound's marker, an addiction): nothing to use it for.</summary>
        private static bool OnlyForIgnored(Identifier item, List<Affliction> on) =>
            ignored.Count > 0 && Watch.EveryTargetWatched(on.Where(a => Counted(a) && Treats(item, a)).Select(a => ignored.ContainsKey(a.Identifier)));

        /// <summary>The same stock as the port checklist, including devices on cooldown and excluding spent supplies.</summary>
        private static bool Aboard(Identifier item) => CountAboard(item) > 0;

        /// <summary>The item works on this affliction: declared, or known to CWP.</summary>
        private static bool Treats(Identifier item, Affliction a) =>
            (ItemPrefab.Prefabs.TryGet(item, out var prefab) && Math.Max(prefab.GetTreatmentSuitability(a.Identifier), prefab.GetTreatmentSuitability(a.Prefab.AfflictionType)) > 0f) ||
            (Of(a.Identifier)?.Remedies.Any(r => r.Item == item && r.Effect > 0f) ?? false);

        /// <summary>The source's name in the reports.</summary>
        private static string SourceName(Source s) => SourceNames[(int)s];

        /// <summary>cwp_medical: what the type rows were put on, and the declarations not used.</summary>
        private static void WriteVerify(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine($"== 依類型套用（medical.xml <Treat type>）：{(typeExpanded.Count > 0 ? string.Join("；", typeExpanded) : "無")}");
            sb.AppendLine($"== 宣告不實（物品自己的效果不降、或只作用在使用者身上）{(Settings.Verify ? "：不用在別人身上" : "：<Medical verify=\"false\">，照舊使用")}");
            foreach (var g in unbacked.GroupBy(p => (p.Key.Item, p.Value)).OrderBy(g => g.Key.Item.Value))
            {
                sb.AppendLine($"{ItemName(g.Key.Item)}{(g.Key.Value ? "（只作用在使用者）" : "（效果不降）")}：{string.Join("、", g.Select(p => p.Key.Affliction.Value).OrderBy(s => s))}");
            }
        }
    }
}
