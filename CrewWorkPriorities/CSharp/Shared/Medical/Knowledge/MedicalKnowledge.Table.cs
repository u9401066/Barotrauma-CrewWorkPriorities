using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// medical.xml: what CWP knows about treatments a mod keeps in its code, where no item says what it treats. Each
    /// &lt;Pack mod="…"&gt; is only read while a package of that name is enabled, so the file can cover any number of mods
    /// and their add-ons. Besides treatments: what an item makes that the mod's code adds (&lt;Produce&gt;: the state a
    /// later step requires), what never to use (&lt;Avoid&gt;), when nobody treats (&lt;Hold&gt;), what isn't a problem
    /// (&lt;Ignore&gt;), what only a hospital cures (&lt;Chronic&gt;), what may be deconstructed for an ingredient
    /// (&lt;Salvage&gt;), what heals by itself while it is small (&lt;Watch&gt;), corrections to what is derived from
    /// an item's own effects (&lt;Derive&gt;), old dressings and what takes them off (&lt;Dressing&gt;, &lt;Undress&gt;), items banned from the game (&lt;Ban&gt;, read by ItemBans) and procedures. A wrong id or element is reported (cwp_medical), the rest is still read.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        public static string TablePath => Path.Combine(Config.ModDir ?? "", "medical.xml");

        private static void LoadTable()
        {
            fixesRead.Clear();
            watchRows.Clear();
            typeRows.Clear();
            typeExpanded.Clear();
            reusable.Clear();
            reusableRows.Clear();
            if (!File.Exists(TablePath))
            {
                tableWarnings.Add("找不到 medical.xml");
                return;
            }
            leastCondition.Clear();
            XDocument doc;
            try { doc = XDocument.Load(TablePath); }
            catch (Exception e)
            {
                tableWarnings.Add($"medical.xml 讀不了：{e.Message}");
                return;
            }
            foreach (var (pack, mod) in IntegrationData.MedicalPacks(doc.Root, tableWarnings))
            {
                foreach (var e in pack.Elements())
                {
                    if (!FixAllows(e)) { continue; } // 2.22.8 K6: fix="<attr>" / fix="!<attr>"
                    switch (e.Name.LocalName)
                    {
                        case "Treat": Treat(e); break;
                        case "Produce": Produce(e); break;
                        case "Avoid":
                            foreach (var item in Ids(e, "item")) { avoid.Add((item, (string)e.Attribute("limb") ?? "", (string)e.Attribute("why") ?? "")); }
                            break;
                        case "Hold":
                            foreach (var id in Ids(e, "affliction")) { holds.Add((id, (string)e.Attribute("why") ?? "", Ids(e, "item").Where(i => ItemPrefab.Prefabs.ContainsKey(i)).ToArray())); }
                            break;
                        case "Procedure":
                            procedures.Add(((string)e.Attribute("id") ?? "?", (string)e.Attribute("steps") ?? "", (string)e.Attribute("note") ?? ""));
                            break;
                        case "Ignore":
                            foreach (var id in Afflictions(e)) { ignored[id] = (string)e.Attribute("why") ?? ""; }
                            break;
                        case "Station": StationElement(e); break;
                        case "Bed": BedElement(e); break;
                        case "SurgeryRules": SurgeryRulesElement(e); break;
                        case "Open": OpenElement(e); break;
                        case "Operation": OperationElement(e); break;
                        case "Dressing": DressingElement(e); break;
                        case "Undress": UndressElement(e); break;
                        case "Chronic": ChronicElement(e); break;
                        case "Salvage": SalvageElement(e); break;
                        case "Watch": WatchElement(e); break;
                        case "Derive": DeriveElement(e); break;
                        case "Ban": BanElement(e, mod); break;
                        default: tableWarnings.Add($"medical.xml：不認得 <{e.Name.LocalName}>"); break;
                    }
                }
            }
            ExpandTypes();
        }

        /// <summary>
        /// kit="false": not in the port checklist's kit; kit="4": in it, 4 wanted aboard; missing or "true": in it, as
        /// many as &lt;Medical kit&gt; says (<paramref name="need"/> 0). Anything else is reported and counts as "true".
        /// </summary>
        private static bool KitAttribute(XElement e, out int need)
        {
            need = 0;
            string value = ((string)e.Attribute("kit"))?.Trim();
            if (string.IsNullOrEmpty(value) || value.Equals("true", StringComparison.OrdinalIgnoreCase)) { return true; }
            if (value.Equals("false", StringComparison.OrdinalIgnoreCase)) { return false; }
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 0)
            {
                need = Math.Min(n, 99);
                return n > 0;
            }
            tableWarnings.Add($"medical.xml：kit=\"{value}\" 看不懂（true、false 或數量），當成 true（{(string)e.Attribute("item")}）");
            return true;
        }

        private static Identifier[] Ids(XElement e, string attribute) =>
            ((string)e.Attribute(attribute) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.ToIdentifier()).ToArray();

        /// <summary>The element's affliction="…" ids that exist (the others are reported).</summary>
        private static List<Identifier> Afflictions(XElement e)
        {
            var found = new List<Identifier>();
            var ids = Ids(e, "affliction");
            if (ids.Length == 0) { tableWarnings.Add($"medical.xml：<{e.Name.LocalName}> 要有 affliction（{e}）"); }
            foreach (var id in ids)
            {
                if (AfflictionPrefab.Prefabs.ContainsKey(id)) { found.Add(id); }
                else { tableWarnings.Add($"medical.xml：沒有病症 {id}（<{e.Name.LocalName}>，模組版本不同？）"); }
            }
            return found;
        }

        /// <summary>
        /// &lt;Treat item="…" affliction="…" type="…" except="…" limb skill strict medic eased easedskill requires forbids given
        /// givenanywhere ifany temporary then note effect from upto orwith mincondition kit reusable /&gt;. A type="…" row
        /// (2.21.1) is kept until every pack and &lt;Ignore&gt; is read (<see cref="ExpandTypes"/>).
        /// </summary>
        private static void Treat(XElement e)
        {
            var items = Ids(e, "item");
            // Optional patch rows. Check ownership before queuing either direct or type-expanded treatments.
            if (e.Attribute("needsmod") is XAttribute needs && !Mods.Enabled(needs.Value)) { return; }
            if (e.Attribute("owner") is XAttribute owner && (items.Length != 1 || !Mods.OwnsItem(owner.Value, items[0]))) { return; }
            var afflictions = Ids(e, "affliction");
            bool byType = Ids(e, "type").Length > 0;
            if (items.Length == 0 || (afflictions.Length == 0 && !byType))
            {
                tableWarnings.Add($"medical.xml：<Treat> 要有 item 和 affliction 或 type（{e}）");
                return;
            }
            var known = new List<Identifier>();
            foreach (var item in items)
            {
                if (ItemPrefab.Prefabs.ContainsKey(item)) { known.Add(item); }
                else { tableWarnings.Add($"medical.xml：沒有物品 {item}（{(string)e.Attribute("affliction") ?? (string)e.Attribute("type")}）"); }
            }
            ReusableRow(e, known);
            if (byType) { typeRows.Add(e); }
            var targets = new List<Condition>();
            foreach (var id in afflictions)
            {
                if (conditions.TryGetValue(id, out var c)) { targets.Add(c); }
                else { tableWarnings.Add($"medical.xml：沒有病症 {id}（模組版本不同？）"); }
            }
            TreatRow(e, known, targets, Identifier.Empty);
        }

        /// <summary>One &lt;Treat&gt; row's entries for these items and afflictions (<paramref name="byType"/>: expanded from that type).</summary>
        private static void TreatRow(XElement e, IEnumerable<Identifier> items, IEnumerable<Condition> targets, Identifier byType)
        {
            float effect = float.TryParse((string)e.Attribute("effect"), out float f) ? f : 50f;
            bool kit = KitAttribute(e, out int kitNeed);
            float worn = Number(e, "mincondition", 0f);
            foreach (var c in targets)
            {
                foreach (var item in items)
                {
                    // A future override can gain or lose an effect while keeping its package and identifier.
                    if (e.Attribute("backed") is XAttribute evidence && (bool)evidence != Backed(item, c.Prefab)) { continue; }
                    Add(c, new Remedy
                    {
                        Item = item,
                        Effect = effect,
                        Source = Source.Table,
                        ByType = byType,
                        Limb = (string)e.Attribute("limb") ?? "",
                        Requires = (string)e.Attribute("requires") ?? "",
                        Forbids = (string)e.Attribute("forbids") ?? "",
                        Given = (string)e.Attribute("given") ?? "",
                        GivenAnywhere = (bool?)e.Attribute("givenanywhere") ?? false,
                        IfAny = (string)e.Attribute("ifany") ?? "",
                        Skill = (string)e.Attribute("skill") ?? "",
                        Strict = (bool?)e.Attribute("strict") ?? false,
                        Eased = (string)e.Attribute("eased") ?? "",
                        EasedSkill = float.TryParse((string)e.Attribute("easedskill"), NumberStyles.Float, CultureInfo.InvariantCulture, out float eased) ? eased : 0f,
                        Kit = kit,
                        KitNeed = kitNeed,
                        Temporary = (bool?)e.Attribute("temporary") ?? false,
                        Then = (string)e.Attribute("then") ?? "",
                        Note = (string)e.Attribute("note") ?? "",
                        From = float.TryParse((string)e.Attribute("from"), NumberStyles.Float, CultureInfo.InvariantCulture, out float from) ? from : 0f,
                        UpTo = float.TryParse((string)e.Attribute("upto"), NumberStyles.Float, CultureInfo.InvariantCulture, out float upto) ? upto : 0f,
                        MedicOnly = (bool?)e.Attribute("medic") ?? false,
                        OrWith = (string)e.Attribute("orwith") ?? "",
                        MinCondition = worn,
                    });
                    // The item itself does nothing below it, whatever it is used for.
                    if (worn > 0f) { leastCondition[item] = Math.Max(worn, leastCondition.GetValueOrDefault(item)); }
                }
            }
        }

        /// <summary>
        /// &lt;Produce item="…" state="…" limb requires forbids skill strict note /&gt;: what an item puts on the patient that
        /// a mod's code adds and no item says (Neurotrauma's bandage: "bandaged" on the limb it goes on). The step engine
        /// gives it first where an entry still requires that state (MedicalKnowledge.Steps.cs).
        /// </summary>
        private static void Produce(XElement e)
        {
            var items = Ids(e, "item");
            var states = Ids(e, "state");
            if (items.Length == 0 || states.Length == 0)
            {
                tableWarnings.Add($"medical.xml：<Produce> 要有 item 和 state（{e}）");
                return;
            }
            foreach (var state in states)
            {
                if (!AfflictionPrefab.Prefabs.ContainsKey(state))
                {
                    tableWarnings.Add($"medical.xml：沒有病症 {state}（<Produce>，模組版本不同？）");
                    continue;
                }
                foreach (var item in items)
                {
                    if (!ItemPrefab.Prefabs.ContainsKey(item))
                    {
                        tableWarnings.Add($"medical.xml：沒有物品 {item}（<Produce> {state}）");
                        continue;
                    }
                    AddProducer(new Remedy
                    {
                        Item = item,
                        For = state,
                        Source = Source.Table,
                        Limb = (string)e.Attribute("limb") ?? "",
                        Requires = (string)e.Attribute("requires") ?? "",
                        Forbids = (string)e.Attribute("forbids") ?? "",
                        Skill = (string)e.Attribute("skill") ?? "",
                        Strict = (bool?)e.Attribute("strict") ?? false,
                        Note = (string)e.Attribute("note") ?? "",
                    });
                }
            }
        }
    }
}
