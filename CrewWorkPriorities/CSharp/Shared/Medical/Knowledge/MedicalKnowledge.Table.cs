using Barotrauma;
using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// medical.xml: what CWP knows about treatments a mod keeps in its code, where no item says what it treats. Each
    /// &lt;Pack mod="…"&gt; is only read while a package of that name is enabled, so the file can cover any number of mods
    /// and their add-ons. A wrong id or attribute is reported (cwp_medical), the rest is still read.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        public static string TablePath => Path.Combine(Config.ModDir ?? "", "medical.xml");

        private static void LoadTable()
        {
            if (!File.Exists(TablePath))
            {
                tableWarnings.Add("找不到 medical.xml");
                return;
            }
            XDocument doc;
            try { doc = XDocument.Load(TablePath); }
            catch (Exception e)
            {
                tableWarnings.Add($"medical.xml 讀不了：{e.Message}");
                return;
            }
            foreach (var pack in doc.Root?.Elements("Pack") ?? Enumerable.Empty<XElement>())
            {
                string mods = (string)pack.Attribute("mod") ?? "";
                if (!Config.AnyEnabled(mods)) { continue; }
                foreach (var e in pack.Elements())
                {
                    switch (e.Name.LocalName)
                    {
                        case "Treat": Treat(e); break;
                        case "Avoid":
                            foreach (var item in Ids(e, "item")) { avoid.Add((item, (string)e.Attribute("limb") ?? "", (string)e.Attribute("why") ?? "")); }
                            break;
                        case "Hold":
                            foreach (var id in Ids(e, "affliction")) { holds.Add((id, (string)e.Attribute("why") ?? "", Ids(e, "item").Where(i => ItemPrefab.Prefabs.ContainsKey(i)).ToArray())); }
                            break;
                        case "Procedure":
                            procedures.Add(((string)e.Attribute("id") ?? "?", (string)e.Attribute("steps") ?? "", (string)e.Attribute("note") ?? ""));
                            break;
                        default: tableWarnings.Add($"medical.xml：不認得 <{e.Name.LocalName}>"); break;
                    }
                }
            }
        }

        private static Identifier[] Ids(XElement e, string attribute) =>
            ((string)e.Attribute(attribute) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.ToIdentifier()).ToArray();

        /// <summary>&lt;Treat item="…" affliction="…" limb skill requires forbids temporary then note effect /&gt;</summary>
        private static void Treat(XElement e)
        {
            var items = Ids(e, "item");
            var afflictions = Ids(e, "affliction");
            if (items.Length == 0 || afflictions.Length == 0)
            {
                tableWarnings.Add($"medical.xml：<Treat> 要有 item 和 affliction（{e}）");
                return;
            }
            float effect = float.TryParse((string)e.Attribute("effect"), out float f) ? f : 50f;
            foreach (var id in afflictions)
            {
                if (!conditions.TryGetValue(id, out var c))
                {
                    tableWarnings.Add($"medical.xml：沒有病症 {id}（模組版本不同？）");
                    continue;
                }
                foreach (var item in items)
                {
                    if (!ItemPrefab.Prefabs.ContainsKey(item))
                    {
                        tableWarnings.Add($"medical.xml：沒有物品 {item}（{id}）");
                        continue;
                    }
                    Add(c, new Remedy
                    {
                        Item = item,
                        Effect = effect,
                        Source = Source.Table,
                        Limb = (string)e.Attribute("limb") ?? "",
                        Requires = (string)e.Attribute("requires") ?? "",
                        Forbids = (string)e.Attribute("forbids") ?? "",
                        Skill = (string)e.Attribute("skill") ?? "",
                        Temporary = (bool?)e.Attribute("temporary") ?? false,
                        Then = (string)e.Attribute("then") ?? "",
                        Note = (string)e.Attribute("note") ?? "",
                        From = float.TryParse((string)e.Attribute("from"), out float from) ? from : 0f,
                        OrWith = (string)e.Attribute("orwith") ?? "",
                    });
                }
            }
        }
    }
}
