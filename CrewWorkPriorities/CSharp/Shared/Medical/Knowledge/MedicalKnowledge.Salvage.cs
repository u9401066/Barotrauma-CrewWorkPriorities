using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// medical.xml's &lt;Salvage&gt; rows (2.20.5): what the medic may deconstruct for an ingredient a medicine lacks,
    /// by item id or tag, with how many of each kind stay aboard. Only what is listed is ever salvaged (creature loot
    /// sold for little, ore and raw plants to begin with), and a row can't make gear or medicine expendable:
    /// <see cref="MedicalCrafting"/> refuses those whatever the list says.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        internal sealed class SalvageRow
        {
            public Identifier[] Items = Array.Empty<Identifier>(), Tags = Array.Empty<Identifier>();
            /// <summary>How many of each kind stay aboard.</summary>
            public int Keep;
            public string Note = "";
        }

        private static readonly List<SalvageRow> salvage = new List<SalvageRow>();
        /// <summary>Every item some entry treats something with (built on the first question, cleared with the table).</summary>
        private static HashSet<Identifier> remedyItems;

        private static void ResetSalvage()
        {
            salvage.Clear();
            remedyItems = null;
        }

        /// <summary>Some entry, the item's own or medical.xml's, treats something with it: never expendable.</summary>
        internal static bool IsRemedy(Identifier item)
        {
            Build();
            remedyItems ??= conditions.Values.SelectMany(c => c.Remedies).Where(r => r.Effect > 0f).Select(r => r.Item).ToHashSet();
            return remedyItems.Contains(item);
        }

        /// <summary>The rows of the packs that are enabled.</summary>
        internal static IReadOnlyList<SalvageRow> SalvageRows
        {
            get
            {
                Build();
                return salvage;
            }
        }

        /// <summary>The row that lists this item, by id before by tag (null: not expendable).</summary>
        internal static SalvageRow SalvageRowOf(Item item)
        {
            SalvageRow byTag = null;
            foreach (var row in SalvageRows)
            {
                if (row.Items.Contains(item.Prefab.Identifier)) { return row; }
                if (byTag == null && row.Tags.Any(item.HasTag)) { byTag = row; }
            }
            return byTag;
        }

        /// <summary>&lt;Salvage item="…" tag="…" keep="N" note="…" /&gt;</summary>
        private static void SalvageElement(XElement e)
        {
            var row = new SalvageRow
            {
                Items = Ids(e, "item"),
                Tags = Ids(e, "tag"),
                Note = (string)e.Attribute("note") ?? "",
            };
            if (row.Items.Length == 0 && row.Tags.Length == 0)
            {
                tableWarnings.Add($"medical.xml：<Salvage> 要有 item 或 tag（{e}）");
                return;
            }
            string keep = ((string)e.Attribute("keep"))?.Trim();
            if (!string.IsNullOrEmpty(keep))
            {
                if (int.TryParse(keep, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 0) { row.Keep = Math.Min(n, 999); }
                else { tableWarnings.Add($"medical.xml：<Salvage> keep=\"{keep}\" 看不懂（要留幾個），當成 0"); }
            }
            foreach (var id in row.Items.Where(id => !ItemPrefab.Prefabs.ContainsKey(id))) { tableWarnings.Add($"medical.xml：沒有物品 {id}（<Salvage>）"); }
            salvage.Add(row);
        }

        /// <summary>For cwp_medical: the rows as read.</summary>
        private static void WriteSalvage(System.Text.StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine($"== 可以拆來當材料的東西（medical.xml <Salvage>；裝備、武器、彈藥、工具、潛水裝、藥品、任務物品、珍貴工具不管有沒有列都不拆）{(Settings.Salvage ? "" : "：已關閉（<Medical salvage=\"false\">）")}");
            foreach (var row in salvage)
            {
                var what = row.Items.Select(ItemName).Concat(row.Tags.Select(t => $"標籤 {t}"));
                sb.AppendLine($"{string.Join("、", what)}：每種留 {row.Keep} 個{(row.Note.Length > 0 ? $"｜{row.Note}" : "")}");
            }
        }
    }
}
