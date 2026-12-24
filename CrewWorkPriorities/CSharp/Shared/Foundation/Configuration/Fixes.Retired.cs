// 2.22.9 C0 (SPEC-2.22.9 §3.2, §3.3, D1, D-9.2): the retired keys. Integrator-owned (Foundation/Configuration); a package
// that retires nothing new never edits it. Tier A (evidenced on 2.22.6, decisionLog G20) is retired. Retired keys are never
// read: SectionReader.RetireQuiet notes them once. 2.22.10 C0 (SPEC-2.22.10 §3.1, §8.2, §8.3, D-10.1, D-10.2, D-10.23):
// the rows retired in 2.22.2 left the table (an old file naming them gets the generic unknown-key warning); batch B had no
// owner round on 2.22.8/2.22.9, so no key is retired: five pass the reclassification rule and become Features (SchemaLayout),
// the other 48 stay Restore switches until 2.23 decides, each with its reason (KeptRows).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One retired settings key: its element, attribute, the version that retired it and its words for the note.</summary>
    internal readonly struct RetiredKey
    {
        /// <summary>The settings element ("CareFixes").</summary>
        public readonly string Section;
        /// <summary>The attribute ("careplan").</summary>
        public readonly string Attr;
        /// <summary>The version that retired it ("2.22.9").</summary>
        public readonly string Version;
        /// <summary>The switch's old round-start words (the attribute name when it had none).</summary>
        public readonly string Words;

        /// <summary>Builds a row.</summary>
        public RetiredKey(string section, string attr, string version, string words)
        {
            Section = section;
            Attr = attr;
            Version = version;
            Words = string.IsNullOrEmpty(words) ? attr : words;
        }
    }

    /// <summary>2.22.10 (D-10.1): one batch-B Restore switch kept until 2.23, with the version that added it and its reason.</summary>
    internal readonly struct KeptKey
    {
        /// <summary>"section.attr", lower case ("homefixes.handover").</summary>
        public readonly string Key;
        /// <summary>The version that added the switch ("2.22.8").</summary>
        public readonly string From;
        /// <summary>Why it is kept and what its false branch still runs.</summary>
        public readonly string Reason;

        /// <summary>Builds a row; the reason always starts with the batch-B verdict.</summary>
        public KeptKey(string key, string from, string falseRuns)
        {
            Key = key;
            From = from;
            Reason = "kept: no owner round on 2.22.8/2.22.9; " + falseRuns;
        }
    }

    /// <summary>
    /// The retired keys of the fixes (2.22.9 C0, SPEC-2.22.9 §3.2): the rows SectionReader.RetireQuiet notes, the note's words
    /// and the Restore switches kept until 2.23 decides (2.22.10, D-10.1).
    /// </summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// Every retired key (2.22.9's Tier A and &lt;Board claims&gt;; 2.27.0's settings of the old ways; 2.22.10 dropped 2.22.2's combat rows, D-10.23). A section passes its rows to
        /// SectionReader.RetireQuiet (<see cref="RetiredIn"/>); the note names them by <see cref="RetiredKey.Words"/>.
        /// </summary>
        public static readonly RetiredKey[] RetiredKeys = Rows();

        /// <summary>The table (a method so the order of partial initializers cannot matter).</summary>
        private static RetiredKey[] Rows() => new[]
        {
            new RetiredKey("ActuatorFixes", "damage", "2.22.9", "損管交給原版目標執行"),
            new RetiredKey("BoardFixes", "lives", "2.22.9", "以條命計價"),
            new RetiredKey("BoardFixes", "layers", "2.22.9", "人命→船→其他分層"),
            new RetiredKey("BoardFixes", "risk", "2.22.9", "自身風險與上限"),
            new RetiredKey("BoardFixes", "paths", "2.22.9", "原版真實路徑"),
            new RetiredKey("BoardFixes", "events", "2.22.9", "有事才重算"),
            new RetiredKey("BoardFixes", "deadletter", "2.22.9", "死信點名"),
            new RetiredKey("BoardFixes", "damageboard", "2.22.9", "損管由工作板決定"),
            new RetiredKey("BoardFixes", "jobs", "2.22.9", "搬運試點上板"),
            new RetiredKey("BoardFixes", "shadowappraise", "2.22.9", "派工比對"),
            new RetiredKey("BoardFixes", "helmhold", "2.22.9", "掌舵不亂換手"),
            new RetiredKey("BoardFixes", "poststakes", "2.22.9", "戰鬥時砲位與舵位有份量"),
            new RetiredKey("CareFixes", "treatbackoff", "2.22.9", "救治只罰沒到"),
            new RetiredKey("CareFixes", "errandlapse", "2.22.9", "差事被叫走不算逾時"),
            new RetiredKey("CareFixes", "surgeryroster", "2.22.9", "手術走名冊"),
            new RetiredKey("CareFixes", "lendroster", "2.22.9", "借東西走名冊"),
            new RetiredKey("CareFixes", "huskroster", "2.22.9", "畫皮解藥走名冊"),
            new RetiredKey("CareFixes", "bedrange", "2.22.9", "病床範圍寬限"),
            new RetiredKey("CareFixes", "dragpath", "2.22.9", "擔架用能爬梯的人找路"),
            new RetiredKey("CareFixes", "selfloan", "2.22.9", "自己治療也借藥"),
            new RetiredKey("CareFixes", "effectcheck", "2.22.9", "選藥先驗效果"),
            new RetiredKey("CareFixes", "missingwhy", "2.22.9", "缺藥說原因"),
            new RetiredKey("CareFixes", "nobedcall", "2.22.9", "不合時宜的話不說"),
            new RetiredKey("CareFixes", "postbattlecare", "2.22.9", "戰後治小傷"),
            new RetiredKey("CareFixes", "careplan", "2.22.9", "一個病人一張計畫"),
            new RetiredKey("CareFixes", "explicitstakes", "2.22.9", "醫療明訂人命"),
            new RetiredKey("CareFixes", "rescueboard", "2.22.9", "救治交給工作板"),
            new RetiredKey("CareFixes", "evaccarry", "2.22.9", "撤離帶著傷患"),
            new RetiredKey("CareFixes", "casualtymachine", "2.22.9", "傷兵狀態機（不再一秒內來回）"),
            new RetiredKey("CombatFixes", "standaside", "2.22.9", "非戰鬥職務退開"),
            new RetiredKey("CombatFixes", "gatecache", "2.22.9", "開火判斷快取"),
            new RetiredKey("CombatFixes", "encounterteam", "2.22.9", "敵船任務的船員是敵人"),
            new RetiredKey("CombatFixes", "stayinside", "2.22.9", "敵船開火不出艙"),
            new RetiredKey("CombatFixes", "stayholes", "2.22.9", "補破口不游出去"),
            new RetiredKey("CombatFixes", "muzzlelanes", "2.22.9", "砲口射線不站人"),
            new RetiredKey("CombatFixes", "playerguard", "2.22.9", "玩家開砲防誤傷"),
            new RetiredKey("CombatFixes", "turretlane", "2.22.9", "bot 砲手開砲當下查射線"),
            new RetiredKey("CombatFixes", "lanerescue", "2.22.9", "救人避開砲口"),
            new RetiredKey("DamageFixes", "realclocks", "2.22.9", "修理／關門用真時鐘"),
            new RetiredKey("DamageFixes", "fireclock", "2.22.9", "火的代理時鐘"),
            new RetiredKey("DamageFixes", "teamleased", "2.22.9", "只算拿到租約的隊員"),
            new RetiredKey("DamageFixes", "openoffers", "2.22.9", "沒人去的損管上待辦"),
            new RetiredKey("DamageFixes", "leakmemory", "2.22.9", "破洞放棄記在失敗記憶"),
            new RetiredKey("GearFixes", "combatgear", "2.22.9", "戰備換裝"),
            new RetiredKey("HandoverFixes", "endcause", "2.22.9", "結束原因"),
            new RetiredKey("HandoverFixes", "budget", "2.22.9", "缺席預算"),
            new RetiredKey("HandoverFixes", "worthagain", "2.22.9", "重算價值"),
            new RetiredKey("HandoverFixes", "watchdog", "2.22.9", "到達看門狗"),
            new RetiredKey("HandoverFixes", "selected", "2.22.9", "原版選中算在場"),
            new RetiredKey("HandoverFixes", "backlogall", "2.22.9", "大船也回報人手"),
            new RetiredKey("HandoverFixes", "backlogspeaker", "2.22.9", "人手不足由有空的人說"),
            new RetiredKey("HandoverFixes", "claimspecs", "2.22.9", "滅火隊／損管不壓整個迴圈"),
            new RetiredKey("HomeFixes", "surplus", "2.22.9", "多的搬去哨站"),
            new RetiredKey("HomeFixes", "stationstock", "2.22.9", "哨站備品照機器和用量"),
            new RetiredKey("HomeFixes", "stationtidy", "2.22.9", "哨站收納、原版收拾不空轉"),
            new RetiredKey("HomeFixes", "departure", "2.22.9", "離港前收工回船"),
            new RetiredKey("HomeFixes", "loop", "2.22.9", "停靠時照價值做家裡的事"),
            new RetiredKey("HomeFixes", "watch", "2.22.9", "一個人留船值班"),
            new RetiredKey("IncidentFixes", "boarding", "2.22.9", "登艦支援"),
            new RetiredKey("IncidentFixes", "extract", "2.22.9", "倒在敵船拖出來"),
            new RetiredKey("IncidentFixes", "turretfirst", "2.22.9", "先打敵船砲塔"),
            new RetiredKey("IncidentFixes", "breach", "2.22.9", "破洞事故"),
            new RetiredKey("IncidentFixes", "fire", "2.22.9", "火災事故"),
            new RetiredKey("IncidentFixes", "waterparty", "2.22.9", "船外增援經工作板"),
            new RetiredKey("IncidentFixes", "survey", "2.22.9", "線索查看經工作板"),
            new RetiredKey("KnowingFixes", "catchup", "2.22.9", "醒來補聽無線電"),
            new RetiredKey("KnowingFixes", "alerttell", "2.22.9", "船況通報算告知"),
            new RetiredKey("KnowingFixes", "parasite", "2.22.9", "寄生蟲照原版門檻"),
            new RetiredKey("KnowingFixes", "stale", "2.22.9", "沒人看的房間保留水位"),
            new RetiredKey("MachineFixes", "shipmode", "2.22.9", "全船狀態"),
            new RetiredKey("MachineFixes", "botmachine", "2.22.9", "船員狀態機"),
            new RetiredKey("MachineFixes", "leasemachine", "2.22.9", "租約狀態檢查"),
            new RetiredKey("MachineFixes", "mirrors", "2.22.9", "陪同與看守的狀態鏡像"),
            new RetiredKey("MindFixes", "statescale", "2.22.9", "狀態門檻隨強度"),
            new RetiredKey("MindFixes", "coverclass", "2.22.9", "掩護跟著被保護的工作"),
            new RetiredKey("MindFixes", "noguess", "2.22.9", "拒絕不猜名字"),
            new RetiredKey("MindFixes", "cjkspace", "2.22.9", "中文名字不留空格"),
            new RetiredKey("GearFixes", "rating", "2.22.9", "護甲照敵人加權"),
            new RetiredKey("GearFixes", "firstpick", "2.22.9", "最好的戰甲留給前線"),
            new RetiredKey("GearFixes", "fairyield", "2.22.9", "讓出裝備不吃虧"),
            new RetiredKey("HomeFixes", "playerfirst", "2.22.9", "不拿玩家剛放、剛做好的東西"),
            new RetiredKey("HomeFixes", "fabseen", "2.22.9", "看得到玩家在加工台"),
            new RetiredKey("RuntimeFixes", "slicer", "2.22.9", "分格執行"),
            new RetiredKey("ShipFixes", "ballastsinking", "2.22.9", "已過重下沉時壓載照補"),
            new RetiredKey("ShipFixes", "airneed", "2.22.9", "製氧機的空氣需求"),
            new RetiredKey("ShipFixes", "playersuit", "2.22.9", "幫玩家送潛水衣"),
            new RetiredKey("ShipFixes", "outsideedge", "2.22.9", "船外卡點換路"),
            new RetiredKey("ShipFixes", "evacuate", "2.22.9", "致命水壓前先撤離"),
            new RetiredKey("ShipFixes", "suitdeadline", "2.22.9", "潛水衣收好期限"),
            new RetiredKey("StationFixes", "suitlead", "2.22.9", "潛水衣照路程提前"),
            new RetiredKey("StationFixes", "gunpost", "2.22.9", "暫停的砲位不算崗位"),
            new RetiredKey("StationFixes", "recall", "2.22.9", "召回時的空罐規則"),
            new RetiredKey("StationFixes", "contentcache", "2.22.9", "內容快取每回合重建"),
            new RetiredKey("StationFixes", "perf", "2.22.9", "補貨不卡頓"),
            new RetiredKey("StationFixes", "track", "2.22.9", "聲納接觸記久一點"),
            new RetiredKey("StationFixes", "sonarhide", "2.22.9", "聲納看不到的不算"),
            new RetiredKey("StationFixes", "stowfire", "2.22.9", "燒的時候不收滅火器"),
            new RetiredKey("Board", "claims", "2.22.9", "2.20 的工作登記成租約"),
            // 2.27.0 (package R): the old ways beside the board and the harbor are gone, and with them their numbers.
            new RetiredKey("Gunnery", "plan", "2.27.0", "砲位規劃的開關"),
            new RetiredKey("Gunnery", "swap", "2.27.0", "砲手兩兩互換"),
            new RetiredKey("Gunnery", "swaprange", "2.27.0", "砲手互換的距離"),
            new RetiredKey("Gunnery", "hold", "2.27.0", "砲手互換後坐幾秒"),
            new RetiredKey("Storage", "homes", "2.27.0", "主櫃的開關"),
            new RetiredKey("Carry", "ledger", "2.27.0", "攜帶帳本的開關"),
            new RetiredKey("HomePort", "enabled", "2.27.0", "2.20.5 的自家哨站：開關"),
            new RetiredKey("HomePort", "oxygen", "2.27.0", "2.20.5 的自家哨站：氧氣"),
            new RetiredKey("HomePort", "fuel", "2.27.0", "2.20.5 的自家哨站：燃料"),
            new RetiredKey("HomePort", "critical", "2.27.0", "2.20.5 的自家哨站：危急"),
            new RetiredKey("HomePort", "lead", "2.27.0", "2.20.5 的自家哨站：提前量"),
            new RetiredKey("HomePort", "priority", "2.27.0", "2.20.5 的自家哨站：優先度"),
            new RetiredKey("HomePort", "air", "2.27.0", "2.20.5 的自家哨站：空氣警告"),
            new RetiredKey("HomePort", "spareoxygen", "2.27.0", "2.20.5 的自家哨站：備用氧氣"),
            new RetiredKey("HomePort", "sparefuel", "2.27.0", "2.20.5 的自家哨站：備用燃料"),
            new RetiredKey("Upkeep", "restockextra", "2.27.0", "補哨站時多補幾個"),
            new RetiredKey("Integrations", "enhancedimmersion", "2.27.0", "Enhanced Immersion 轉接（它沒有要開關的東西）"),
            new RetiredKey("Integrations", "globaldarkness", "2.27.0", "Global Darkness 轉接（它沒有要開關的東西）"),
            new RetiredKey("Upkeep", "restockpriority", "2.27.0", "補哨站的優先度"),
            new RetiredKey("HomeFixes", "stationcap", "2.27.0", "哨站多的有上限"),
            new RetiredKey("HomeFixes", "handover", "2.27.0", "哨站搬運換手不砍新的人"),
            // 2.27.0 (package W): the reactor warden, the dock watch and the gun watch are one, the ship's watch.
            new RetiredKey("HomeFixes", "keepwatch", "2.27.0", "留船值班不亂換人"),
            new RetiredKey("ReactorFuel", "warden", "2.27.0", "燃料留守（現在由值班的人換燃料棒）"),
            new RetiredKey("ReactorFuel", "horizon", "2.27.0", "燃料留守：最後幾秒開始顧"),
            new RetiredKey("ReactorFuel", "leash", "2.27.0", "燃料留守：離反應爐多遠"),
            new RetiredKey("ReactorFuel", "swapat", "2.27.0", "燃料留守：剩幾秒換"),
            new RetiredKey("ReactorFuel", "stage", "2.27.0", "燃料留守：下一根放哪裡"),
            new RetiredKey("ReactorFuel", "stagewalk", "2.27.0", "燃料留守：櫃子多近算近"),
            new RetiredKey("ReactorFuel", "chain", "2.27.0", "燃料留守：剩棒一根接一根"),
        };

        /// <summary>The retired attributes of one element (read once per settings load; not a per-tick path).</summary>
        public static string[] RetiredIn(string section)
        {
            var list = new List<string>();
            foreach (var k in RetiredKeys) { if (k.Section == section) { list.Add(k.Attr); } }
            return list.ToArray();
        }

        /// <summary>
        /// The note's words for a retired "Tag.name" (its row's words; the key itself when no row has it). 2.22.9 review
        /// (settings-5): a row of an earlier version (2.22.2's combat moves) says it was removed, not that it is always on.
        /// </summary>
        public static string RetiredWords(string key)
        {
            foreach (var k in RetiredKeys)
            {
                if (!string.Equals(k.Section + "." + k.Attr, key, System.StringComparison.OrdinalIgnoreCase)) { continue; }
                string words = string.IsNullOrEmpty(k.Words) ? k.Attr : k.Words;
                return k.Version == "2.22.9" ? words : $"{words}（{k.Version} 已移除）";
            }
            return key;
        }

        /// <summary>The version that retired "Tag.name" (null: no row; another reader retired it).</summary>
        public static string RetiredVersion(string key)
        {
            foreach (var k in RetiredKeys)
            {
                if (string.Equals(k.Section + "." + k.Attr, key, System.StringComparison.OrdinalIgnoreCase)) { return k.Version; }
            }
            return null;
        }

        /// <summary>2.22.9 review (settings-5): "Tag.name" was a fix retired in 2.22.9, so its behaviour is now always on (2.22.2's were deleted).</summary>
        public static bool RetiredForcedOn(string key) => RetiredVersion(key) == "2.22.9";

        /// <summary>
        /// 2.22.10 (D-10.1 "none by settle", §8.2): the batch-B Restore switches kept until 2.23 decides, with the version that
        /// added each and what its false branch still runs. Every row's reason starts "kept: no owner round on 2.22.8/2.22.9".
        /// The five that passed the D-10.2 rule (stationadvice, endtags, widthfold, stationpatient, armoryammo) are Features.
        /// </summary>
        public static readonly KeptKey[] KeptRows = Kept();

        /// <summary>The kept table (a method so the order of partial initializers cannot matter).</summary>
        private static KeptKey[] Kept() => new[]
        {
            new KeptKey("boardfixes.jobswave2", "2.22.7", "false runs each feature's own pick (2.22.6)"),
            new KeptKey("boardfixes.fireboard", "2.22.8", "false runs the old fire team pick"),
            new KeptKey("boardfixes.doorboard", "2.22.8", "false lets each feature open and close doors itself"),
            new KeptKey("boardfixes.reactorowner", "2.22.8", "false runs the four old reactor owners (and ClaimBook)"),
            new KeptKey("boardfixes.weldboard", "2.22.8", "false runs outside welding as a separate errand (2.22.7); no foam"),
            new KeptKey("boardfixes.helpboard", "2.22.8", "false runs the old own pick (2.22.7)"),
            new KeptKey("boardfixes.dockhulls", "2.22.8", "false separates docking-port hulls by hull number only"),
            new KeptKey("carefixes.outsideretry", "2.22.6", "false runs the old outside-rescue wait and retry"),
            new KeptKey("carefixes.playergates", "2.22.6.1", "false runs the 2.22.6 player gates"),
            new KeptKey("carefixes.surgerycall", "2.22.6.1", "false says the surgery call at the 2.22.6 times (failed the D-10.2 rule)"),
            new KeptKey("carefixes.prepsafe", "2.22.6.1", "false runs the 2.22.6 preparation rule"),
            new KeptKey("carefixes.coldstore", "2.22.6.1", "false runs the 2.22.6 cold storage rule"),
            new KeptKey("combatfixes.muzzlefrom", "2.22.6.1", "false measures the lane from the 2.22.6 point"),
            new KeptKey("combatfixes.lanewall", "2.22.6.1", "false runs the 2.22.6 lane without walls"),
            new KeptKey("combatfixes.laneshoo", "2.22.6.1", "false runs the 2.22.6 lane clearing"),
            new KeptKey("combatfixes.combataside", "2.22.6.1", "false runs the 2.22.6 stand-aside"),
            new KeptKey("combatfixes.armedwindow", "2.22.8", "false blocks going outside while an enemy turret works"),
            new KeptKey("incidentfixes.covertenure", "2.22.8", "false runs the 2.22.7 cover tenure"),
            new KeptKey("combatfixes.escortgap", "2.22.8", "false keeps the escort on its route only"),
            new KeptKey("combatfixes.escortammo", "2.22.8", "false: no free slot, no ammo carried (2.22.7)"),
            new KeptKey("combatfixes.gunnergrace", "2.22.8", "false may change the second gunner at every recompute"),
            new KeptKey("combatfixes.stableline", "2.22.8", "false says the 2.22.7 calm line to a downed player (failed the D-10.2 rule)"),
            new KeptKey("homefixes.cleanupcrates", "2.22.7", "false stores into cleanup crates (failed the D-10.2 rule)"),
            new KeptKey("homefixes.stationspares", "2.22.7", "false runs the 2.22.6.1 station spares"),
            new KeptKey("homefixes.stationfuel", "2.22.7", "false runs the 2.22.6.1 station fuel"),
            new KeptKey("homefixes.playercare", "2.22.6.1", "false runs the 2.22.6 player care at home"),
            new KeptKey("incidentfixes.boardwater", "2.22.6.1", "false runs the 2.22.6 boarding water rule"),
            new KeptKey("incidentfixes.ownsortie", "2.22.6.1", "false runs the 2.22.6 sortie rule"),
            new KeptKey("carefixes.opiateguard", "2.22.8", "false blocks opiates only at overdose 25"),
            new KeptKey("carefixes.lifefirst", "2.22.8", "false puts life first only at cardiac arrest"),
            new KeptKey("carefixes.needlerenew", "2.22.8", "false re-inserts the chest needle only when it is gone"),
            new KeptKey("carefixes.deusizine", "2.22.8", "false runs the old deusizine rule"),
            new KeptKey("carefixes.castbandage", "2.22.8", "false takes any bandage before the cast"),
            new KeptKey("carefixes.bloodfit", "2.22.8", "false lists any blood pack"),
            new KeptKey("carefixes.missingnow", "2.22.8", "false runs the 2.22.7 missing reasons"),
            new KeptKey("carefixes.memokey", "2.22.8", "false runs the 2.22.7 treatment cache"),
            new KeptKey("carefixes.arrestfirst", "2.22.8", "false may keep the medic at a gun post"),
            new KeptKey("shipfixes.switchrelay", "2.22.6.1", "false runs the 2.22.6 switch rule"),
            new KeptKey("shipfixes.fuelgens", "2.22.6.1", "false runs the 2.22.6 generator fuel rule"),
            new KeptKey("shipfixes.refilltag", "2.22.6.1", "false runs the 2.22.6 refill tags"),
            new KeptKey("stockfixes.noplace", "2.22.7", "false runs the 2.22.6.1 no-place rule"),
            new KeptKey("stockfixes.mainrepick", "2.22.7", "false runs the 2.22.6.1 main-sub pick"),
            new KeptKey("stockfixes.emptybin", "2.22.7", "false runs the 2.22.6.1 empty-bin rule"),
            new KeptKey("stockfixes.shelfswap", "2.22.7", "false runs the 2.22.6.1 shelf swap"),
            new KeptKey("stockfixes.cellsuse", "2.22.7", "false runs the 2.22.6.1 cell use"),
        };

        /// <summary>
        /// The kept Restore switches ("section.attr", lower case): the settings page shows them on the Advanced tab
        /// ("暫留，2.23 決定"); every other Restore switch is a mistake (the off-vanilla smoke says so).
        /// </summary>
        public static readonly string[] KeptRestore = KeptKeys();

        /// <summary>The keys of <see cref="KeptRows"/>.</summary>
        private static string[] KeptKeys()
        {
            var rows = KeptRows ?? Kept();
            var keys = new string[rows.Length];
            for (int i = 0; i < rows.Length; i++) { keys[i] = rows[i].Key; }
            return keys;
        }
    }
}
