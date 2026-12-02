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
            ("escortkit", "[guard|assist]", "口袋全滿、沒有袋子的新人接到陪同命令：準備得完嗎", EscortkitScenario),
            ("escortspace", "", "要求空出的格子比身上有的還多：留下什麼、會不會又補回來", EscortspaceScenario),
            ("escortout", "[flood]", "玩家先穿好出去，沒潛水衣的陪同者要跟上；flood：出口艙進水", EscortoutScenario),
            ("trail", "", "在看不到船的通道深處被叫回船：走不走記下的路", TrailScenario),

            // Outside: hauling, mining, guards (DevTest.EscortWork, .Outside, .Guards)
            ("haul", "[trace]", "水裡兩套潛水衣和一箱彈藥：一趟帶回來", HaulScenario),
            ("mine", "[near|sub] [threat]", "出口附近的礦：出去採、採完回來；threat：出去後旁邊出現敵人", MineScenario),
            ("gather", "[ion|lend]", "礦、植物和一個採不下來的；ion：只有離子切割槍和電池；lend：唯一的切割槍在別人身上", Gather),
            ("aside", "[off]", "玩家拿切割槍瞄準助手：有沒有讓開", AsideScenario),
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
            ("forecast", "", "各種傷、沒人治療：每 10 秒預測一次，和真正昏迷、死亡的時間差多少", ForecastTest),
            ("triage", "[off] [swap]", "醫師和兩個倒下的人：先救剩下時間少的嗎；off：不看預測", p => TriageTest(p.Contains("off"), p.Contains("swap"))),
            ("fuel", "[same|heavy|double|keep]", "快用完的燃料棒：該換、換成重的、多了一支要拿出來、不該換", FuelScenario),
            ("fire", "[off]", "有一個 bot 的房間起火：派誰去、還有誰會去、多久滅掉", FireScenario),
            ("passenger", "[病症:強度[:部位] …] [urgent=秒]", "任務乘客受傷：醫官先評估報告、只有一位照護者、藥留給船員；危急後才加幫手", PassengerScenario),
            ("hurt", "病症:強度[:部位] …", "任意病症（例如 Neurotrauma 的 dislocation:100:LeftArm pneumothorax:60）放在一個不是醫師的 bot 身上：誰治療、用什麼、病症怎麼變", HurtScenario),
            ("smoke", "[closed] [off]", "兩個房間外起火（沒有煙霧偵測器）：聞不聞得到煙、有沒有人照著煙找到火；closed：起火房間的門關著", SmokeScenario),
            ("blast", "", "沒人看得到的房間裡爆炸（沒有傷害）：誰聽到、有沒有人去看", p => NoiseScenario(p, blast: true)),
            ("knock", "", "沒人看得到的房間外殼被撞：誰聽到、有沒有人去看", p => NoiseScenario(p, blast: false)),
            ("check", "", "有通海的艙口開著、有人受傷：出航檢查有沒有說", CheckScenario),
            ("boss", "[物種]", "船右邊有一隻 BOSS：從潛望鏡看到後有沒有進入 BOSS 戰", BossScenario),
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
            if (found.Run != null) { found.Run(parts); return; }
            Log($"cwp:scenario <名稱> [選項]，共 {Scenarios.Length} 個（都可以加 real、nofix）：", Color.Orange);
            foreach (var s in Scenarios) { Log($"  {s.Name}{(s.Options.Length > 0 ? " " + s.Options : "")}：{s.What}", Color.Orange); }
        }
    }
}
