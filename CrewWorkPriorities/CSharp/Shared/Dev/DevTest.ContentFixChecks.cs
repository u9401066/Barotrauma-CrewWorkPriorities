using Barotrauma;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.5's repairs of other mods' definitions (ContentFixes): the move rule between
    /// afflictiontypes and afflictionidentifiers on made-up sets (wrong way round both ways, valid in both, neither,
    /// duplicates, case), the rewrite on a real DamageModifier, the skill alias rule and its parser, and which
    /// extinguisher definitions lack vanilla's effect on people. All pure except the rewrite, which logs nothing.
    /// </summary>
    internal static partial class DevTest
    {
        private static void ContentFixChecks()
        {
            HashSet<Identifier> Set(params string[] values) => new HashSet<Identifier>(values.Select(v => v.ToIdentifier()));
            Identifier[] L(params string[] values) => values.Select(v => v.ToIdentifier()).ToArray();
            bool Same(List<Identifier> list, params string[] values) => list.Count == values.Length && list.Zip(values, (a, b) => a == b.ToIdentifier()).All(x => x);
            var types = Set("burn", "damage", "bleeding", "stun");
            var ids = Set("burn", "burning", "acidburn", "concussion", "bleeding", "radiationsickness", "stun");
            ContentFixes.KeySort Sort(Identifier[] t, Identifier[] i) => ContentFixes.SortKeys(t, i, types, ids);

            // The move rule.
            var acid = Sort(L("acidburn"), L());
            Check("相容修正：類型欄寫了病症名稱（acidburn）→ 移到名稱欄，類型欄變空", acid != null && Same(acid.Types) && Same(acid.Ids, "acidburn") && Same(acid.ToIds, "acidburn") && acid.ToTypes.Count == 0);
            var damage = Sort(L(), L("damage"));
            Check("相容修正：名稱欄寫了病症類型（damage）→ 移到類型欄；那是名稱欄唯一一項，名稱欄也留著（空的名稱欄原版當成「全部符合」）",
                damage != null && Same(damage.Types, "damage") && Same(damage.Ids, "damage") && Same(damage.ToTypes, "damage") && damage.ToIds.Count == 0);
            Check("相容修正：修過的（類型和名稱欄都有 damage）再看一次 → 不再改寫", Sort(L("damage"), L("damage")) == null);
            var kept = Sort(L(), L("damage", "burning"));
            Check("相容修正：名稱欄還有別的病症（burning）→ damage 只移到類型欄", kept != null && Same(kept.Types, "damage") && Same(kept.Ids, "burning"));
            Check("相容修正：寫對的（burn 類型、bleeding 名稱）不動、不重寫", Sort(L("burn"), L("bleeding")) == null);
            Check("相容修正：類型和名稱都有效的（burn、stun 寫在哪一欄都對）不動", Sort(L("burn", "stun"), L("burn", "stun")) == null);
            Check("相容修正：兩邊都不是的（沒裝的模組的病症）不動", Sort(L("triton_7l"), L("tsm_bl")) == null);
            Check("相容修正：兩欄都空 → 不動", Sort(L(), L()) == null);
            var mixed = Sort(L("burn", "acidburn", "radiationsickness"), L("concussion"));
            Check("相容修正：混在一起 → 有效的留在原欄、原順序，移過去的接在後面",
                mixed != null && Same(mixed.Types, "burn") && Same(mixed.Ids, "concussion", "acidburn", "radiationsickness") && Same(mixed.ToIds, "acidburn", "radiationsickness"));
            var twice = Sort(L("acidburn", "acidburn"), L("acidburn"));
            Check("相容修正：重複的只寫一次（類型欄兩個 acidburn、名稱欄已有 acidburn）", twice != null && Same(twice.Types) && Same(twice.Ids, "acidburn") && Same(twice.ToIds, "acidburn"));
            var upper = Sort(L("AcidBurn"), L());
            Check("相容修正：大小寫不同照樣認得（AcidBurn）", upper != null && upper.Ids.Count == 1 && upper.Ids[0] == "acidburn".ToIdentifier());
            var both = Sort(L("concussion"), L("damage"));
            Check("相容修正：兩欄都寫反 → 對調", both != null && Same(both.Types, "damage") && Same(both.Ids, "concussion"));

            // The rewrite on a real modifier: "burn" is a vanilla type, so the constructor's own repair leaves it alone.
            var modifier = new DamageModifier(new ContentXElement(null, XElement.Parse("<damagemodifier afflictiontypes=\"burn\" damagemultiplier=\"0.5\" />")), "CWP selftest", checkErrors: false);
            Check("相容修正：寫對的防護建好後原封不動", modifier.AfflictionTypes == "burn" && modifier.AfflictionIdentifiers == "" && modifier.parsedAfflictionTypes.Length == 1,
                $"types=\"{modifier.AfflictionTypes}\" ids=\"{modifier.AfflictionIdentifiers}\"");
            var swap = ContentFixes.SortKeys(modifier.parsedAfflictionTypes, modifier.parsedAfflictionIdentifiers, Set("x"), Set("burn"));
            if (swap != null) { ContentFixes.Rewrite(modifier, swap); }
            Check("相容修正：改寫走屬性（原始字串和解析結果一致）→ 依名稱比對：燒傷符合、別的類型是 burn 的不符合",
                swap != null && modifier.AfflictionTypes == "" && modifier.AfflictionIdentifiers == "burn" && modifier.parsedAfflictionTypes.Length == 0 &&
                modifier.parsedAfflictionIdentifiers.Length == 1 && modifier.MatchesAffliction("burn".ToIdentifier(), "other".ToIdentifier()) &&
                !modifier.MatchesAffliction("acidburn".ToIdentifier(), "burn".ToIdentifier()),
                $"types=\"{modifier.AfflictionTypes}\" ids=\"{modifier.AfflictionIdentifiers}\"");

            // The skill aliases.
            var bad = new List<string>();
            var parsed = ContentFixes.ParseAliases("medic=medical, weapon = weapons,bad,=x,y=,a=b=c", bad);
            Check("相容修正：技能對照的寫法（錯的=對的，逗號分開，空白不算；少一邊或兩個等號的報錯）",
                parsed.Count == 2 && parsed["medic".ToIdentifier()] == "medical".ToIdentifier() && parsed["weapon".ToIdentifier()] == "weapons".ToIdentifier() && bad.Count == 4,
                $"{parsed.Count} 個對照、{bad.Count} 個錯：{string.Join("、", bad)}");
            var aliases = ContentFixes.ParseAliases(ContentFixes.Settings.DefaultAliases, null);
            var skills = Set("medical", "weapons", "mechanical", "electrical", "helm");
            Identifier Alias(string key, params string[] present) => ContentFixes.AliasTarget(key.ToIdentifier(), aliases, skills, Set(present.Append(key).ToArray()));
            Check("相容修正：預設對照 7 個", aliases.Count == 7, $"{aliases.Count}");
            Check("相容修正：medic → medical、Medic（大小寫）→ medical、engineering → electrical、helmsman → helm",
                Alias("medic") == "medical".ToIdentifier() && Alias("Medic") == "medical".ToIdentifier() && Alias("engineering") == "electrical".ToIdentifier() && Alias("helmsman") == "helm".ToIdentifier());
            Check("相容修正：本來就是技能的不改（medical）", Alias("medical").IsEmpty);
            Check("相容修正：物品已經有對照到的技能加成 → 不改（不覆蓋、不相加）", Alias("medic", "medical").IsEmpty);
            Check("相容修正：沒有對照的不猜（cooking）", Alias("cooking").IsEmpty);
            var toNothing = ContentFixes.ParseAliases("foo=bar", null);
            Check("相容修正：對照到的不是技能 → 不改", ContentFixes.AliasTarget("foo".ToIdentifier(), toNothing, skills, Set("foo")).IsEmpty);

            // Extinguishers.
            const string Spray = "<RepairTool extinguishamount=\"60.0\" range=\"500\" IgnoreCharacters=\"true\"><StatusEffect type=\"OnUse\" targettype=\"This\" Condition=\"-2.0\" /></RepairTool>";
            const string People = "<RepairTool range=\"500\" IgnoreCharacters=\"false\"><StatusEffect type=\"OnUse\" target=\"UseTarget\"><ReduceAffliction identifier=\"burning\" amount=\"15.0\" /></StatusEffect></RepairTool>";
            bool Lacks(string inner) => ContentFixes.LacksEffect(XElement.Parse($"<Item identifier=\"x\">{inner}</Item>"));
            Check("相容修正：原版滅火器（兩個 RepairTool，第二個會滅人身上的火）→ 不用補", !Lacks(Spray + People));
            Check("相容修正：覆寫後只剩滅火的 RepairTool（Enhanced Immersion）→ 要補", Lacks(Spray));
            Check("相容修正：焊槍（沒有 extinguishamount）、會打到人的噴槍 → 不是滅火器，不補",
                !Lacks("<RepairTool structurefixamount=\"1\" range=\"100\" />") && !Lacks("<RepairTool extinguishamount=\"10\" ignorecharacters=\"false\" />"));
            Check("相容修正：定義裡別處已經會減 Burning（大小寫不同、寫在別的元件）→ 不補，免得加倍",
                !Lacks(Spray + "<Holdable><StatusEffect type=\"OnUse\" target=\"UseTarget\"><ReduceAffliction identifier=\"Burning\" amount=\"5\" /></StatusEffect></Holdable>"));
        }
    }
}
