using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Every scenario ("cwp:scenario name [options]"), what it sets up and what to look for; without a name it lists them.
    /// Each also takes "real" (vanilla's physics distances, as with no player around) and "nofix" (without the outside
    /// rescue's fix for them). "off" is a scenario's control run: without the feature, for comparison in the same round.
    /// </summary>
    internal static partial class DevTest
    {
        private const string SiteOptions = "wreck|beacon|ruin|outpost|ours [enter] [off] [plain] [len=公尺]";

        private static readonly (string Name, string Options, string What, Action<string[]> Run)[] Scenarios =
        {
            // Aboard: putting things away, charging (DevTest.Stowing)
            ("suit", "", "準備出艙後取消：潛水衣有沒有脫下來放回櫃子", SuitScenario),
            ("recharge", "", "櫃子裡的推進器快沒電：有沒有人換電池、舊的拿去充", RechargeScenario),
            ("refill", "", "一般櫃子裡的 20% 氧氣瓶和 10% 電池：有沒有拿去補充", RefillScenario),
            ("rotate", "", "充電座都滿了：沒電的電池有沒有換進去", RotateScenario),
            ("floor", "", "地上的東西：有沒有收進各自的分區", FloorScenario),
            ("floor2", "", "地上的行李袋（裡面有東西）和沒有預設容器的模組物品", Floor2Scenario),
            ("pockets", "", "戴工具腰帶、身上有散裝工具和藥：有沒有收進腰帶", PocketsScenario),
            ("brackets", "", "滅火器架一個空、一個快用完：有沒有補好", BracketsScenario),

            // The escort order: getting ready, getting out, getting back (DevTest.EscortPrep)
            ("production", "[tools|parallel|armory [empty]] [kit=id] [sample=id]", "空沙盒測試請製與領取，或驗證焊槍補給及小包借物", ProductionScenario),
            ("goals", "[medicine]", "空沙盒驗證並行分工、解除前置與撤回戰備", CooperationScenario),
            ("stationwalk", "[combat] [care]", "空沙盒的友善任務站：三名護衛和一名救護自行過門，追蹤接敵、治療、歸隊", StationWalk),
            ("escortkit", "[guard|assist]", "口袋全滿、沒有袋子的新人接到陪同命令：準備得完嗎", EscortkitScenario),
            ("escortspace", "", "要求空出的格子比身上有的還多：留下什麼、會不會又補回來", EscortspaceScenario),
            ("escortout", "[flood]", "玩家先穿好出去，沒潛水衣的陪同者要跟上；flood：出口艙進水", EscortoutScenario),
            ("trail", "", "在看不到船的通道深處被叫回船：走不走記下的路", TrailScenario),

            // Outside: hauling, mining, guards (DevTest.EscortWork, .Outside, .Guards)
            ("haul", "[trace]", "水裡兩套潛水衣和一箱彈藥：一趟帶回來", HaulScenario),
            ("mine", "[near|sub] [threat]", "出口附近的礦：出去採、採完回來；threat：出去後旁邊出現敵人", MineScenario),
            ("minecover", "[cover|nocover|insist]", "出口外的礦旁邊有一隻不會動的爬行者，然後下採礦指令：cover：有砲塔瞄得到 → 馬上出去、一次都不等、有人坐上那座砲塔；nocover：砲塔都當成不能用 → 留在船上、用無線電說等什麼和距離；insist：同 nocover，40 秒後再下一次同樣的指令 → 不再等、120 秒內出去", MineCoverScenario),
            ("gather", "[ion|lend]", "礦、植物和一個採不下來的；ion：只有離子切割槍和電池；lend：唯一的切割槍在別人身上", Gather),
            ("aside", "[off]", "玩家拿切割槍瞄準助手：有沒有讓開", AsideScenario),
            ("escortmate", "[dismiss]", "船外隊友倒下（2.20.4）：陪同對象和兩個護衛在離船約 29 公尺的水裡，其中一個護衛 +12 秒倒下、停止呼吸（附近沒有敵人），另一個帶著助推器。要過：10 秒內有人抓住他、90 秒內拖回船內而且活著；dismiss：倒下 2 秒後把兩人的陪同指令都解除（玩家要繼續採礦），結果要一樣", p => EscortMate(p.Contains("dismiss"))),
            ("escortdown", "[off]", "護衛誤擊與倒地撤離（2.20.2）：陪同對象在船外，護衛帶衝鋒槍貼在 1.4 公尺旁，四隻打不死的敵人圍著（一隻正好在陪同對象後面）；12 秒後陪同對象倒下。要過：陪同對象一槍都沒中、倒下後 10 秒內開始拖、10 秒內船上派出增援、120 秒內拖回船內、醫官沒被派上砲塔；off：關掉開火閘門、撤離和增援對照（不派人、10 秒內不拖才算通過）", p => EscortDown(p.Contains("off"))),
            ("guards", "[off] [dark|lit|far] [mortal]", "兩個護衛在水裡迎敵：切換武器、互相漂開、打到自己人", p => Guards(p.Contains("off"), p.Contains("dark"), p.Contains("far"), p.Contains("lit"), p.Contains("mortal"))),
            ("light", "[head]", "手電筒：裝在槍上，head：戴在頭上", p => LightTest(p.Contains("head"))),
            ("toolkit", "", "助手有一般工具，櫃子裡有更好的：換哪一個", p => ToolkitTest()),
            ("suits", "[off]", "近的空瓶潛水衣、滿瓶的、遠處的戰鬥潛水衣：拿哪一套、走多遠", p => Suits(p.Contains("off"))),

            // Hatches, docking shafts and the way home (DevTest.Hatches, .Home)
            ("hatch", "[up] [off]", "兩個 bot 在對接通道的艙口來回交會：花多久、開關幾次門", HatchScenario),
            ("chamber", "[up] [off]", "人在內外艙口之間、兩個都關著：進得來嗎，外面那個有沒有保持關著", ChamberScenario),
            ("patrol", "", "通海的門沒關、附近沒人：有沒有人去關", PatrolScenario),
            ("hatchfix", "[off]", "對接通道頂端的艙口壞了：修的時候會不會一直開開關關", HatchfixScenario),
            ("home", "[up] [off|plain|notrail] [out] [nosensor] [trace]", "從艙外回到乾的房間五趟：各花多久；out：反過來往外走",
                p => Home(p.Contains("up"), p.Contains("off"), p.Contains("trace"), p.Contains("plain"), p.Contains("notrail"), p.Contains("out"), p.Contains("nosensor"))),
            ("spot", "<艙室> [n] [x] [y]", "把 bot 放在艙室某個路點再叫去別間：出得來嗎、花多久", Spot),

            // Trouble aboard (DevTest.Crisis, .Medical)
            ("wounded", "", "工作中的 bot 大量出血、剩約 20%：會不會放下工作去找醫師", WoundedScenario),
            ("medic", "", "醫師身上沒藥、旁邊有人流血：有沒有人送藥來", MedicScenario),
            ("medhandoff", "[stale]", "無真人沙盒，至少四人，救護換手時原送藥員改交新主救。stale 在收訊前撤回", MedHandoffScenario),
            ("handoff", "", "無真人沙盒，至少四人，驗證聽見者、沒聽見的人和收件人碰面", HandoffScenario),
            ("fuelrelay", "[near|remote|reserve]", "無真人沙盒，兩名以上同隊船員。遠端取消或碰面重查焊槍燃料，驗證未盜用備品", FuelRelayScenario),
            ("forecast", "", "各種傷、沒人治療：每 10 秒預測一次，和真正昏迷、死亡的時間差多少", ForecastTest),
            ("triage", "[off] [swap]", "醫師和兩個倒下的人：先救剩下時間少的嗎；off：不看預測", p => TriageTest(p.Contains("off"), p.Contains("swap"))),
            ("fuel", "[same|heavy|double|keep]", "快用完的燃料棒：該換、換成重的、多了一支要拿出來、不該換", FuelScenario),
            ("fire", "[off] [mortal]", "有一個 bot 的房間起火：派誰去、還有誰會去、多久滅掉；mortal：不開無敵，量燒傷和在火焰範圍內的時間", FireScenario),
            ("burn", "[reactor [touch|run]] [link] [grow=px/s] [solo] [order] [mortal] [off] [sink]", "越燒越大的火（每團至少 (40+grow×t)/團數 px，打不贏是預期的）：沒人被燒倒、站在火焰範圍外噴；整班噴過（最多加派 2 人）或門快被火焰範圍蓋住才判定打不贏、判定不來回翻；判定後 10 秒內隔間裡的人出來、20 秒內邊界門關上（開關在火裡的記「關不了」）、火還在時不收滅火器；reactor：反應爐過熱、一直生火（K-01 熔毀延遲 30 秒：救不回來，爆炸時範圍內沒人）；touch：熔毀延遲至少 120 秒、控制台旁一團小火，接手人碰一下、交給自動控溫 60 秒內降回範圍；run：反應爐房或相連房間的另一頭小火（夠遠才放，不然寫略過），接手人到控制台後不能被原版找安全處帶走；link：火在跟乾燥隔壁沒有門相連的房間，隔壁的 bot 判定後要離開；任何拒絕都印「略過」結果", BurnScenario),
            ("escape", "[closed|open] [grow=px/s] [lowair] [off]", "bot 站在兩團火中間（各 100px、寬 40px，像在崗位上）、整間幾秒內會燒滿：每一幀量，火燒到之前就走（下一幀看到火、決定後 0.3 秒內起步）、往別的房間走、不站在火裡、不再進去；隔壁被火焰範圍伸進去的房間算不安全；lowair：起火房間氧氣壓在 20%，要往有空氣的地方走、不交給原版", EscapeScenario),
            ("reach", "[patient]", "火從開著的門伸進隔壁房間：要去那間房（火焰範圍外）的 bot 走得進去、路過的人算它不安全；patient：有人倒在那間房的火焰範圍外（燒傷不再加重、要一直活著），醫師 20 秒內要走到（沒有醫師、或醫師被派去滅火：略過）", ReachScenario),
            ("meltdown", "[break|hot] [save] [pin] [smallfire] [flat] [near] [holes=N] [fire] [off] [mortal] [sink]", "反應爐爆炸（或過熱）加上破洞、起火（船的垂直移動鎖住，sink：照原版下沉）：破洞先封、反應爐最多 1 人、沒人被燒倒、沒人在致命水壓裡超過 1 秒；hot：救不回來，爆炸時範圍內沒有沒牆擋的人（near：附近的人要及時撤離）；save：過熱、90 秒後熔毀、控制台沒火，接手人要救回來（沒爆炸、沒判定救不回來、沒人撤離）；smallfire：來得及才去碰或留在控制台，否則撤離（不再進火、熔毀撤離最多被退出火場打斷一次、沒有安全網）", MeltdownScenario),
            ("blasttrap", "[weak] [off] [sink]", "熔毀前反應爐房整間著火、反應爐一直過熱，最不會操作反應爐的 bot 在出口只通到反應爐房的房間（K-01 工程艙）：因為困在火後面而提早撤離（還有 20 秒以上、在判定救不回來之前）、不再進火、熔毀撤離最多被退出火場打斷一次、爆炸時在範圍外或有牆擋；weak：先燒傷到一半，同樣規則；先判定救不回來的算不確定（cwp:fixall 復原）", BlastTrapScenario),
            ("suitrun", "[near] [trap] [stay] [order] [off] [sink]", "沒穿潛水衣的 bot，隔壁房間的潛水衣 A 那間水 85%、三個破洞，遠處乾房間有 B（其他潛水衣連櫃子一起鎖住）：要拿到來得及的那件、不在致命水壓裡、不被原版「路不安全」停住、最多換一次；near：隔壁沒破洞 → 拿 A；trap：自己房間也 80% 水；stay：沒有 B → 躲到撐得住的房間，40 秒隔壁封好後拿 A；order：有玩家命令補漏水，同樣規則；off：關掉潛水衣路線對照（cwp:fixall 或換關卡復原）", SuitRunScenario),
            ("breachorder", "[spread] [flat] [holes=N] [reactor=0|5] [ballast] [nopump] [order] [fire] [single] [tail] [off] [sink] [blast]｜high [beam|water|foam|outside|none] [crisis] [open=0.9] [off]｜ballast threat [outside] [unseen] [species=crawler] [holes=N] [time=秒] [off]｜crowd [holes=N] [open=0.3] [time=秒] [off]", "幾間房破洞、反應爐和電箱壞了：照時鐘先封破洞，反應爐不搶人；tail：損管快解除時再開一個破洞，解除後補洞照樣排在維修前、60 秒內封好；high：搆不到的高處破洞 18 秒內放下、放下兩次後換人、其他封好（船的垂直移動鎖住，sink：照原版下沉；cwp:fixall 復原）；" +
                "high（2.20.1 焊補可及）：最高的乾艙高處開一個破洞、別處兩個普通的。beam（預設）：原版判定搆不到、光束搆得到 → 60 秒內站在底下焊好、不用泡沫；其他把光束當成只有原版那麼長：" +
                "water（水位先 60px、+25 秒拉到游得上去的深度）先判定、不站在底下、水到了解除擱置、60 秒內游上去封好；foam（指定危急、給一顆泡沫手榴彈）只用一顆、120 秒內封好；" +
                "outside（小破洞）有人穿潛水衣出艙焊、270 秒內封好、都回到船內；none（關掉船外和泡沫）只判定一次、底下合計站不超過 20 秒；off：關掉焊補可及對照（預期不過）。" +
                "ballast threat（2.20.0 補洞安全）：最大的壓載艙開 3 個破洞、裡面放一隻不會動的敵人（破洞和敵人都照原版回報按鈕通報全船；unseen：敵人不通報，等進去的人發現）：去補的人不超過標準（敵人在時 0 人、清掉後壓載艙 1 人）、沒帶武器的不進去也不去補、受傷紀錄沒有誤傷、" +
                "敵人清掉後（90 秒還在就由測試拿走）破洞都封好；outside：敵人在第一個破洞外面 2 公尺（打不死、60 秒後拿走），最多一個帶武器的去補、有請砲手掩護；crowd：最大的乾艙低處開 6 個小破洞（open=牆壁耐久的比例，預設 0.3），" +
                "同時去補的人不超過那間的名額（2 或 3 人，90 秒內會失去時一洞一人最多 5），都封好，封好的秒數和 off 比；off：關掉補洞安全對照（預期不過）", BreachOrderScenario),
            ("selfcare", "suit|duty [off] [sink]", "輕傷（不急）的 bot（破洞不爆炸、不傷人）：suit：所在房間破洞進水 → 全船警報前 2 秒內就去穿潛水衣、先穿再治療自己；duty：電機最好的 bot，損管中有排得上的分派工作 → 先做工作再治療自己，沒有人拿著排不上的修理超過 5 秒；off：關掉對照（同一回合接著跑；cwp:fixall 復原）", SelfCareScenario),
            ("passenger", "[病症:強度[:部位] …] [urgent=秒]", "任務乘客受傷：醫官先評估報告、只有一位照護者、藥留給船員；危急後才加幫手", PassengerScenario),
            ("hurt", "病症:強度[:部位] …", "任意病症（例如 Neurotrauma 的 dislocation:100:LeftArm pneumothorax:60）放在一個不是醫師的 bot 身上：誰治療、用什麼、病症怎麼變（也列條件相關的狀態與用掉的藥）", HurtScenario),
            ("medrules", "", "醫療規則逐條檢查（Neurotrauma：石膏前先包繃帶、技能不到不上石膏、前置步驟（脫臼依醫療技能：60 直接復位、30–60 先止痛（只用技能夠的止痛藥、溫和的先、鴉片類中毒不打）、30 以下只包繃帶；肋骨包軀幹、身上別處有繃帶就不包；有石膏的髒繃帶換新不剪、沒傷口的髒繃帶不換、剪刀和潛水刀要技能；別隊 bot 也照條件；只在別人身上的不算拿得到）、評估的計畫和實際一樣、物品自己的治療不被擋、藥效還在不再給、沒開胸用針頭不用引流、停滯袋算穩定也不是急救目標、分析儀充能與血型（不留下假捐血卡）、任務主病、基因、禁忌與失血的回報；沒裝：原版不變）", MedRulesScenario),
            ("fracture", "[off] [weak]", "Neurotrauma：不是醫師的 bot 左腳骨折，醫師身上放石膏和繃帶：每秒記錄，先包繃帶再上石膏嗎；weak：醫師醫療 20（不該包也不該上）；off：關掉前置步驟對照", FractureScenario),
            ("dislocation", "[skill=45] [off]", "Neurotrauma：左手脫臼，醫師身上放扳手、鴉片、嗎啡、芬太尼，醫療設成 skill：60 以上直接復位、30–60 先用技能夠的止痛藥再復位（45：鴉片）、30 以下只包繃帶；不能把手弄斷、鴉片類中毒不能超過 30；off：關掉前置步驟對照", DislocationScenario),
            ("infection", "[off]", "Neurotrauma：右手有石膏、髒繃帶和感染，醫師身上放創傷剪、繃帶、藥膏：髒繃帶換新、石膏留著；off：關掉醫療知識對照（原版會用創傷剪連石膏剪掉）", InfectionScenario),
            ("bloodtest", "[nocard]", "醫師幫一個沒驗過的 bot 驗血型：先把卡匣（bloodcollector）裝進分析儀，捐血卡進 ID 卡（Medical Records 看得到）；nocard：不另外放卡匣（船上沒有就用空的分析儀驗）", BloodTestScenario),
            ("donor", "", "Neurotrauma 血庫的規則（一個畫格內檢查）：剛捐過血（失血 30、抽血後的心搏過速 20）不輸血、不補液、不電擊、不算危急，心室顫動、失血 40、出血時照常治療；什麼時候算需要輸血；誰能捐（失血 0.5、敗血症 0.05、停滯袋、任務病人、生命不到 90%、血壓 80、剛捐過：不能；生命上限 ×0.8、×1.2：照樣抽 30、可以捐）、醫療 29 不能抽、玩家不抽、乘客；最後真的抽一次（生命上限 ×0.8：失血要 +30、有記下來、血袋有出現）", DonorScenario),
            ("bloodbank", "[emergency|down|passenger] [off] [time=秒]", "Neurotrauma 血庫實際抽血（醫師旁放 6 個空血袋、bot 的血型當成驗過）：補庫存，捐血者有沒有心室顫動、被輸回去；emergency：一個 bot 失血 65、船上沒有他能用的血 → 抽相容的船員輸給他；down：同 emergency，但病人一直倒著（醫官的急救要先等血，不能站在旁邊等到逾時）；passenger：船員都當成剛捐過，旁邊有個沒驗過的 O- 乘客 → 先驗、說「緊急徵用」、再抽；off：不抽血對照", BloodBankScenario),
            ("bed", "[down|ntdown|breath|shock|awake|cardiac|dying|ladder|wetroute] [far] [farmedic] [busy] [fire|order|firecall|parkedfire] [off] [time=秒]", "Neurotrauma 病床：倒下／呼吸停止／休克／清醒的人有沒有被送到病床 2 公尺內並留在那裡；中途被叫走、起火、惡化會不會放下；床邊起火會不會被救出；off：不送對照", BedScenario),
            ("operate", "ribs|artery|pneumothorax|foreignbody|cavity [nobed|nopain|lowskill|interrupt|kit|off|awake|standby] [time=秒]", "Neurotrauma bot 開刀：倒在病床旁的人只有開刀治得好的傷（ribs 肋骨骨折→鑽骨、骨內固定；artery 左腳動脈→撐開後縫合；pneumothorax 氣胸→引流；foreignbody 右手異物→鑷子；cavity（2.20.0）腹腔感染 40→撐開後用裝食鹽水的噴霧器清洗、感染清掉才縫合、食鹽水用掉一袋；cavity standby 清醒感染 56，醫官待命後開放手術），醫官醫療 60、身上有器械、縫線、植入物和止痛藥：傷好了、打開的部位都縫好、病人活著、沒在沒止痛時下刀、沒在沒 safesurgery 時撐開；nobed：離病床遠、沒昏迷 → 不下刀並寫原因；nopain：先打止痛藥再下刀（中毒 ≤ 30）；lowskill：醫療 20 → 不開並寫原因；interrupt：撐開後下命令 → 20 秒內縫好才走；kit：用手術包代替器械；off：不開刀對照", OperateScenario),
            ("ntcare", "infection|sepsis|organs|arrestsuit [off]|collapse [crew]", "Neurotrauma 的生命徵象（2.20.0）：不是醫師的 bot 生命約 100%，身上只有一種 Neurotrauma 的狀況（infection 腹腔感染 10、sepsis 敗血症 20、organs 心肺 92、肝腎 100、arrestsuit 穿潛水衣呼吸停止），醫官身上放抗生素或硫胺：醫官 60 秒內來（arrestsuit 30 秒，原版找安全處不擋）、抗生素一次一劑（藥效還在時不再給）、病症在退、病人退下來不做砲塔駕駛補洞維修、嚴重時不被送回去工作、organs 的「還剩」說只能移植；off：關掉生命徵象對照。collapse 另測複合重傷 300 秒，crew 需製氧艙、助手和安全官，配發救援物資，測完結束沙盒回合", NtCareScenario),
            ("radiation", "[nomeds|off] [time=秒]", "船上的輻射（2.20.1，要 Neurotrauma）：櫃子裡放一個測試用的輻射來源（1.5 公尺內每秒 +2，由測試加上去），一個 bot 站在旁邊、兩個 bot 已經輻射病 80 和 60，另一個 bot 被叫去那個櫃子：來源 15 秒內被找到並通報、站在裡面的人離開、被叫去的人不進去、醫官確診並做醫療回報；預設：醫官身上有 3 支消輻靈 → 兩人都降到 25 以下、不多打；nomeds：拿走船上所有治輻射病的藥 → 回報說缺什麼、醫官在病床或病人旁待命（最後 30 秒幾乎不動）、病人不做掌舵／砲塔／補洞、等不到藥後改做輕的工作；off：關掉醫療回報和船上危害對照（預期不過）", RadiationScenario),
            ("scanner", "helmet|nohelmet|empty", "醫官的健康掃描器（2.20.0）：先拿走醫官的掃描器；helmet：要戴頭盔（強制）、旁邊有掃描器和頭盔 → 掃描器收在背包、戴上頭盔；nohelmet：頭戴式就戴上、手持式帶著；empty：身上的掃描器電池格是空的、遠處有充飽的電池 → 協作的人送來（或等 90 秒後醫官自己拿）、最後有電；一開始沒電不算有掃描器；掃描器不佔手", ScannerScenario),
            ("watch", "[off]", "先觀察再治療（2.20.5，要 Neurotrauma）：一個不是醫官的 bot 兩手撕裂傷 12（會自己好）→ 40 秒內沒有人去治療（包括自己）、兩處都在觀察；左手加到 30（超過上限 25）→ 15 秒內有人去治療；off：關掉觀察對照（第一項預期失敗）", WatchScenario),
            ("rounds", "[noscanner] [time=秒]", "巡房（2.20.5）：間隔當成已過、所有人當成沒看過，離醫官最遠的 bot 加肝損傷 40（Neurotrauma；隱藏、掃描器才看得到、還不到嚴重）；醫官沒有能用的掃描器就給一台，noscanner：拿走掃描器 → 醫官有空就開始巡、巡得完、有掃描器時那個人算檢查過而且被確診，沒有時紀錄寫明只看外表", RoundsScenario),
            ("smoke", "[closed] [off]", "兩個房間外起火（沒有煙霧偵測器）：聞不聞得到煙、有沒有人照著煙找到火；closed：起火房間的門關著", SmokeScenario),
            ("blast", "", "沒人看得到的房間裡爆炸（沒有傷害）：誰聽到、有沒有人去看", p => NoiseScenario(p, blast: true)),
            ("knock", "", "沒人看得到的房間外殼被撞：誰聽到、有沒有人去看", p => NoiseScenario(p, blast: false)),
            ("check", "", "有通海的艙口開著、有人受傷：出航檢查有沒有說", CheckScenario),
            ("boss", "[物種]", "船右邊有一隻 BOSS：從潛望鏡看到後有沒有進入 BOSS 戰", BossScenario),
            ("gunorders", "[low]", "Humpback 上砲缺彈，右上方有強敵，核對剛素彈箱去向。low 只給 1% 剛素彈，應補普通彈", GunOrderScenario),
            ("gunrelay", "[stale|late]", "無真人沙盒，Humpback 8 名船員。當面轉令後裝剛素箱。stale 轉令前移除強敵，仍送普通彈。late 等開始找普通彈才遇敵，原送彈員改送剛素箱", p => GunOrderScenario(p, relay: true)),
            ("battle", "[物種] [數量]", "船的四周都有怪：有沒有去操作面向牠們的砲塔", BattleScenario),

            // A team in a site (DevTest.Expedition, .SiteTrouble, .SiteFights). What the round has: "cwp:site" before it starts.
            ("explore", SiteOptions + " [oneway|leave]", "帶三個人走到最裡面再回來：誰跟丟、卡住、受傷", Explore),
            ("hazard", "fire|gas|acid [in] " + SiteOptions, "半路的房間起火或漏氣：會不會停下來，真正待在裡面多久", HazardTest),
            ("depth", "[off]", "隊長往下游 60 公尺、上限只多 25 公尺：護衛有沒有停下來", p => DepthTest(p.Contains("off"))),
            ("casualty", "[nomedic] [bad] [steady] [nogrip] " + SiteOptions, "最裡面的房間有人倒下：誰治療、誰拖、活不活得下來", CasualtyTest),
            ("air", SiteOptions + "（要加 enter）", "空氣只剩剛好夠回去：誰說什麼、什麼時候走、活著回來並再出去嗎", AirTest),
            ("restore", "beacon [notools]", "受損的信標站、反應爐沒有燃料：助手修了什麼、剩下什麼", p => WorkTest(p, restore: true)),
            ("search", "wreck|beacon|ruin", "搜索路上東西最多的房間：拿了什麼、之後會不會繼續陪同", p => WorkTest(p, restore: false)),
            ("fight", SiteOptions + " [loose] [species=crawler]", "半路前後各來兩隻怪：誰傷到誰、離隊長多遠、多久打完；loose：關掉隊形", SiteFight),
            ("weld", SiteOptions + " [nocutter]", "隊長走過後門被焊死：切開、繞路還是卡住", WeldTest),
            ("share", SiteOptions, "有一個人空氣只剩 8%、沒有備用：隊友會不會換瓶子給他；45 秒後護衛沒彈藥", ShareTest),
        };

        private static void Scenario(string name, string[] parts)
        {
            if (Submarine.MainSub == null) { Log("沒有進行中的回合", Color.Orange); return; }
            var found = Scenarios.FirstOrDefault(s => s.Name == name);
            if (found.Run != null)
            {
                // No ward round in the middle of another scenario (it would take the medic off what that one times).
                Rounds.Settings.Enabled = name == "rounds";
                // Every other scenario counts on immediate treatment (medrules asks on fresh afflictions, selfcare's light cuts).
                Watch.Settings.Enabled = name == "watch";
                // Afflictions set by hand would teach that the treatments didn't help (Efficacy): nothing is learnt.
                MedicalKnowledge.Settings.Learn = false;
                found.Run(parts);
                return;
            }
            Log($"cwp:scenario <名稱> [選項]，共 {Scenarios.Length} 個（都可以加 real、nofix）：", Color.Orange);
            foreach (var s in Scenarios) { Log($"  {s.Name}{(s.Options.Length > 0 ? " " + s.Options : "")}：{s.What}", Color.Orange); }
        }
    }
}
