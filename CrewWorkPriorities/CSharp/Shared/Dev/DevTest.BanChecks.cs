using Barotrauma;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for the ban list (2.20.5, medical.xml &lt;Ban&gt;): how a row is read, what it forbids for
    /// which caller (the bots always, the stores and containers as the row and the switches say), that a row whose item
    /// doesn't exist is ignored, how a treatment list loses banned items, and that the medic's salvage takes a banned
    /// medicine but keeps every other rule. All pure; in a round also that no banned item is in the knowledge, the kit
    /// or a count aboard.
    /// </summary>
    internal static partial class DevTest
    {
        private static void BanChecks()
        {
            // Reading a row.
            var warnings = new List<string>();
            var rows = ItemBans.Parse(XElement.Parse("<Ban item=\"aa, bb\" why=\"沒效\" store=\"false\" />"), "Test", warnings);
            Check("禁用：一行兩個物品 → 兩筆，store=false、loot 預設 true、原因照寫、沒有警告",
                rows.Count == 2 && rows[0].Item == Id("aa") && rows[1].Item == Id("bb") && !rows[0].Store && rows[0].Loot && rows[1].Why == "沒效" && warnings.Count == 0,
                string.Join("；", warnings));
            warnings.Clear();
            Check("禁用：沒有 item → 沒有資料、一個警告", ItemBans.Parse(XElement.Parse("<Ban why=\"x\" />"), "Test", warnings).Count == 0 && warnings.Count == 1);
            warnings.Clear();
            var odd = ItemBans.Parse(XElement.Parse("<Ban item=\"aa\" loot=\"maybe\" />"), "Test", warnings);
            Check("禁用：loot=\"maybe\" 看不懂 → 當成 true、一個警告", odd.Count == 1 && odd[0].Loot && odd[0].Store && warnings.Count == 1);

            // What a row forbids, for whom.
            var shelfOnly = new ItemBans.Row { Item = Id("aa"), Store = false, Loot = true };
            Check("禁用：store=false 的物品 bot 照樣不用、商店照賣、不放進櫃子",
                ItemBans.Forbids(shelfOnly, ItemBans.Caller.Bots, true, true, true) && !ItemBans.Forbids(shelfOnly, ItemBans.Caller.Store, true, true, true) &&
                ItemBans.Forbids(shelfOnly, ItemBans.Caller.Loot, true, true, true));
            var full = new ItemBans.Row { Item = Id("aa") };
            Check("禁用：<Bans enabled=\"false\"> → 誰都不禁",
                !ItemBans.Forbids(full, ItemBans.Caller.Bots, false, true, true) && !ItemBans.Forbids(full, ItemBans.Caller.Store, false, true, true) &&
                !ItemBans.Forbids(full, ItemBans.Caller.Loot, false, true, true));
            Check("禁用：stores=\"false\" 只讓商店照賣、loot=\"false\" 只讓櫃子照放，bot 照樣不用",
                !ItemBans.Forbids(full, ItemBans.Caller.Store, true, false, true) && ItemBans.Forbids(full, ItemBans.Caller.Loot, true, false, true) &&
                !ItemBans.Forbids(full, ItemBans.Caller.Loot, true, true, false) && ItemBans.Forbids(full, ItemBans.Caller.Store, true, true, false) &&
                ItemBans.Forbids(full, ItemBans.Caller.Bots, true, false, false));

            // Only items that exist; one item in two rows.
            var parsed = new List<ItemBans.Row>
            {
                new ItemBans.Row { Item = Id("aa"), Why = "沒效", Store = false, Loot = false },
                new ItemBans.Row { Item = Id("zz"), Why = "別的模組" },
                new ItemBans.Row { Item = Id("aa"), Why = "", Store = true, Loot = false },
            };
            var (active, absent) = ItemBans.Resolve(parsed, id => id == Id("aa"));
            Check("禁用：沒有這個物品（別人沒裝的模組）→ 不套用、只列出", active.Count == 1 && !active.ContainsKey(Id("zz")) && absent.Count == 1 && absent[0].Item == Id("zz"));
            Check("禁用：同一個物品兩行 → 商店照任一行禁、櫃子兩行都不禁就照放、原因用第一個",
                active.TryGetValue(Id("aa"), out var merged) && merged.Store && !merged.Loot && merged.Why == "沒效");
            Check("禁用：全部都沒有這個物品 → 清單是空的", ItemBans.Resolve(parsed, id => false).Active.Count == 0);
            Check("禁用：合併不改原本那一行", !parsed[0].Store);

            // A treatment list loses the banned items.
            var list = new Dictionary<Identifier, float> { [Id("aa")] = 50f, [Id("bb")] = 30f, [Id("cc")] = -10f };
            int dropped = ItemBans.Drop(list, id => id == Id("aa") || id == Id("cc"));
            Check("禁用：急救候選拿掉禁用的兩個，只剩 bb", dropped == 2 && list.Count == 1 && list.ContainsKey(Id("bb")));
            Check("禁用：沒有禁用的 → 不動", ItemBans.Drop(list, id => false) == 0 && list.Count == 1);

            // The medic's salvage: a banned medicine is expendable, every other rule holds.
            Check("禁用：沒列在 <Salvage> 的禁用物品可以拆；沒禁用也沒列的不拆",
                ItemBans.Expendable(false, true) && !ItemBans.Expendable(false, false) && ItemBans.Expendable(true, false));
            Check("禁用：禁用的藥不算「藥品」；沒禁用的藥照舊不拆",
                !ItemBans.KeptAsMedicine(true, true) && ItemBans.KeptAsMedicine(true, false) && !ItemBans.KeptAsMedicine(false, true));
            bool medicine = ItemBans.KeptAsMedicine(true, true);
            Check("禁用：閒置、便宜的禁用藥 → 可以拆", MedicalCrafting.Kept(false, medicine, false, false, false, false, 1000.0, 300.0, 10f, 300f) == null);
            Check("禁用：禁用的工具還是裝備 → 不拆", MedicalCrafting.Kept(true, medicine, false, false, false, false, 1000.0, 300.0, 10f, 300f) == "是裝備、武器、彈藥或工具");
            Check("禁用：別人帶在身上、玩家剛放下、太值錢、任務物品 → 照樣不拆",
                MedicalCrafting.Kept(false, medicine, false, false, true, false, 1000.0, 300.0, 10f, 300f) == "有人帶在身上" &&
                MedicalCrafting.Kept(false, medicine, false, false, false, false, 100.0, 300.0, 10f, 300f) == "剛帶上船，或玩家剛放下" &&
                MedicalCrafting.Kept(false, medicine, false, false, false, false, 1000.0, 300.0, 500f, 300f) == "太值錢" &&
                MedicalCrafting.Kept(false, medicine, true, false, false, false, 1000.0, 300.0, 10f, 300f) == "是任務或別人的東西");

            // With the rows in force: nothing banned in the knowledge, the kit or a count.
            var banned = ItemBans.Active.Where(r => ItemBans.Banned(r.Item)).Select(r => r.Item).ToHashSet();
            if (banned.Count == 0)
            {
                Log($"禁用清單：沒有生效的條目（不在這個遊戲的 {ItemBans.Absent.Count} 筆）");
                return;
            }
            var remedies = MedicalKnowledge.Conditions.Values.SelectMany(c => c.Remedies).Where(r => banned.Contains(r.Item)).Select(r => r.Item.Value).Distinct().ToList();
            Check("禁用：醫療知識裡沒有禁用物品的治療", remedies.Count == 0, string.Join(",", remedies.Take(5)));
            var kit = MedicalKnowledge.Kit().Where(k => banned.Contains(k.Item)).Select(k => k.Item.Value).ToList();
            Check("禁用：整備清單沒有禁用物品", kit.Count == 0, string.Join(",", kit));
            var counted = banned.Where(id => MedicalKnowledge.CountAboard(id) > 0).Select(id => id.Value).ToList();
            Check("禁用：船上數量都算 0", counted.Count == 0, string.Join(",", counted));
        }
    }
}
