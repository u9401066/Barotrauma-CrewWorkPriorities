// 2.25.0 W2: the kinds of stock as players say them (the cabinet command) and as they are said back (Texts/Lines,
// storage.kind.<id>). The console keeps KindIds and KindNames (Storage.Kinds.cs).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The kinds of stock in the players' words.</summary>
    internal static partial class Storage
    {
        /// <summary>
        /// What players call the kinds, beside their ids and names: English (singular or plural), Traditional and Simplified
        /// Chinese. A word may mean several kinds ("armory", "medical").
        /// </summary>
        private static readonly Dictionary<string, StoreKind[]> kindWords = Words(
            (new[] { StoreKind.Weapon }, "gun weapon 武器 槍 枪"),
            (new[] { StoreKind.Ammo }, "ammo ammunition magazine bullet 彈藥 弹药 子彈 子弹 彈匣 弹匣"),
            (new[] { StoreKind.Explosive }, "explosive grenade bomb 炸藥 炸药 手榴彈 手榴弹 爆裂物"),
            (new[] { StoreKind.Weapon, StoreKind.Ammo, StoreKind.Explosive }, "armory armoury arms 軍械 军械 軍火 军火"),
            (new[] { StoreKind.Medicine }, "medicine drug meds 藥 药 藥品 药品 藥物 药物"),
            (new[] { StoreKind.MedicalDevice }, "medicaldevice instrument 醫療器材 医疗器材 器材 器械"),
            (new[] { StoreKind.Medicine, StoreKind.MedicalDevice }, "medical med 醫療 医疗 醫療用品 医疗用品"),
            (new[] { StoreKind.Diving }, "diving suit oxygen divinggear gear 潛水 潜水 潛水裝備 潜水装备 潛水衣 潜水衣 潛水服 潜水服 氧氣 氧气 氧氣瓶 氧气瓶"),
            (new[] { StoreKind.ReactorFuel }, "rod fuelrod fuel reactorfuel 燃料棒 反應爐燃料 反应堆燃料 反應堆燃料"),
            (new[] { StoreKind.Battery }, "battery batterie cell 電池 电池"),
            (new[] { StoreKind.Tool }, "tool 工具"),
            (new[] { StoreKind.WeldingFuel }, "weldingfuel weldfuel welding 焊料 焊接燃料 焊接油箱"),
            (new[] { StoreKind.Material }, "material mineral ore 原料 材料 礦物 矿物 礦石 矿石"),
            (new[] { StoreKind.Salvage }, "salvage loot artifact 戰利品 战利品 打撈戰利品 打捞战利品 遺物 遗物"),
            (new[] { StoreKind.Food }, "food plant seed 食物 植物 種子 种子 食物與植物 食物与植物"),
            (new[] { StoreKind.Parts }, "part component electronic 零件 元件 電子零件 电子零件"),
            (new[] { StoreKind.Other }, "other otherthing thing misc clothe clothing 其他 雜物 杂物 衣服 衣物"));

        /// <summary>The table by word.</summary>
        private static Dictionary<string, StoreKind[]> Words(params (StoreKind[] Kinds, string Words)[] rows)
        {
            var d = new Dictionary<string, StoreKind[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var (kinds, words) in rows)
            {
                foreach (string w in words.Split(' ')) { d[w] = kinds; }
            }
            return d;
        }

        /// <summary>What stands between two kinds; within one part, blanks may be inside a name ("diving gear") or between kinds.</summary>
        private static readonly string[] KindCuts = { ",", "，", "、", "+", "/", "&", " and ", "和", "與", "与" };
        private static readonly char[] Blanks = { ' ', '\t', '　' };

        /// <summary>
        /// The kinds named in <paramref name="text"/> ("武器 彈藥", "weapons, ammo", "diving gear"), each once. False: a word that is no kind
        /// (<paramref name="unknown"/>), or none at all.
        /// </summary>
        private static bool ReadKinds(string text, List<StoreKind> into, out string unknown)
        {
            into.Clear();
            unknown = "";
            string whole = (text ?? "").Trim();
            if (whole.Length == 0) { return false; }
            foreach (string part in whole.Split(KindCuts, StringSplitOptions.RemoveEmptyEntries))
            {
                // Two words may be one name ("diving gear", "fuel rods"): the part as a whole first.
                if (KindsOf(part.Replace(" ", "")) is StoreKind[] all)
                {
                    Add(all);
                    continue;
                }
                foreach (string word in part.Split(Blanks, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (KindsOf(word) is not StoreKind[] kinds)
                    {
                        unknown = word;
                        return false;
                    }
                    Add(kinds);
                }
            }
            return into.Count > 0;

            void Add(StoreKind[] kinds)
            {
                foreach (var k in kinds)
                {
                    if (!into.Contains(k)) { into.Add(k); }
                }
            }
        }

        /// <summary>One word's kinds (null: none): the players' words, then the console's id or name; an English plural counts as its singular.</summary>
        private static StoreKind[] KindsOf(string word)
        {
            if (kindWords.TryGetValue(word, out var kinds)) { return kinds; }
            if (word.Length > 3 && (word[^1] == 's' || word[^1] == 'S') && kindWords.TryGetValue(word.Substring(0, word.Length - 1), out kinds)) { return kinds; }
            return TryParseKind(word, out var kind) ? new[] { kind } : null;
        }

        /// <summary>A kind in the speech language.</summary>
        private static string SaidKind(StoreKind kind) => Lines.Get("storage.kind." + KindId(kind), KindName(kind));

        /// <summary>Words joined in the speech language ("A、B" / "A, B").</summary>
        private static string SaidList(IEnumerable<string> words)
        {
            string list = "";
            foreach (string w in words) { list = list.Length == 0 ? w : Lines.Get("list.join", "[a]、[b]", ("a", list), ("b", w)); }
            return list;
        }
    }
}
