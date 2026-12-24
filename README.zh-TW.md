# Crew Work Priorities（船員工作優先度，CWP）

**讓 Barotrauma 的 bot 船員像真正的船員一樣分工合作。** CWP 是 LuaCs 的 C# 模組。損管從最重要的房間修起；火場要幾個人就派幾個人；
反應爐只有一個負責人；醫護替每個傷患排好救治計畫，能到戰線後面救人；砲手坐上打得到威脅的砲位；陪同的人穿好潛水衣跟你出艙；
戰鬥之間船上有人整理、補給；你要開船離港時，船員會被叫回船上。每件工作都在同一塊工作板上決定，用「預期救回幾條命」計價，
每條命一樣重（玩家＝bot）。玩家會被算進人手，但絕不會被指派；你的命令永遠優先。關掉哪一部分，那部分就回到原版。

[English](README.md) · [更新紀錄](CHANGELOG.zh-TW.md) · [相容性說明](docs/COMPATIBILITY.zh-TW.md) ·
[設定一覽](docs/generated/SETTINGS.md) · [貢獻指南](CONTRIBUTING.zh-TW.md)

![示意動畫，不是遊戲畫面：工作上同一塊板，一件事一個人](workshop/preview.gif)

**目錄：**[看起來像這樣](#看起來像這樣) · [這是什麼](#這是什麼) · [需求與安裝](#需求與安裝) · [各系統的船員](#各系統的船員) · [工作板](#工作板) · [圖解](#圖解) ·
[設定](#設定) · [主控台指令](#主控台指令) · [怎麼看一回合](#怎麼看一回合) · [測試狀況](#測試狀況) · [開發](#開發)

## 看起來像這樣

遊戲實拍（2.26.1，測試伺服器，原版潛艇 Typhon）。地點、傷勢和命令是安排的，船員做的事和說的話都是他們自己的。

<!-- demo -->

![遊戲實拍：玩家用命令輪盤叫人護衛，bot 回答「Aye!」，護衛、醫官和助手一起從氣閘出去](docs/images/demos/escort.gif)

**帶人出艙。**命令輪盤 → 移動 → 陪同出艙 → 護衛、救護或助手，一個一個下。他們會自己去拿潛水衣、槍和燈，再一起出去。船外的光線比實際遊玩時亮。

<!-- demo -->

![遊戲實拍：玩家叫 bot 去採礦，它回答後從氣閘出去，把礦石從岩壁切下來](docs/images/demos/mining.gif)

**派人採礦。**命令輪盤 → 移動 → 採礦 → 潛艇周圍。bot 會拿切割器出去，採完 50 公尺內的礦，帶回船上收好。船外的光線比實際遊玩時亮。

<!-- demo -->

![遊戲實拍：船員心跳停止，醫官做 CPR 並開口要腎上腺素，另一個船員跑去拿](docs/images/demos/first-aid.gif)

**兩個人救一個。**不用下命令：醫官留在旁邊做 CPR，缺什麼就開口，由別人拿來。要有 Neurotrauma；原版遊戲沒有心跳停止這回事。

![示意圖，不是遊戲畫面：爬行者來襲，貨艙破了洞，旁邊沒有敵人之後一個人去焊，砲繼續打](docs/images/scenes/breach.gif)

另外也有畫的：「交戰中的破洞」。其他圖畫故事（示意圖，不是遊戲畫面）：[你在船外倒下的時候](docs/images/scenes/you-are-down.png) ·
[你坐砲位的時候](docs/images/scenes/you-at-the-gun.png) · [你在加工台的時候](docs/images/scenes/you-at-the-fabricator.png) ·
[斷了肋骨](docs/images/scenes/broken-ribs.png) · [真實回合重播](docs/images/scenes/replay.png)。

## 這是什麼

CWP 夾在遊戲原本的 bot AI 和你之間。它只在模擬 bot 的那一端執行（專用伺服器，或你自己開房時的電腦），透過 Harmony 補丁讀取
遊戲狀態，再交給 bot 原版自己的工作目標去做（修理、滅火、救人、移動），優先度永遠低於你的命令。一開始只是想調整 bot 挑工作的
順序，結果每玩一局就看到下一個不對勁的地方：醫師永遠到不了受傷的玩家身邊、只有一個砲手在打其他人站著看、在淹水的房間脫掉
潛水衣……一個一個修下來，名字還是沒改。

**有哪些部分？遊戲、CWP 和你之間傳遞什麼？**

```mermaid
flowchart LR
    subgraph P["你（玩家）"]
        P1["指令輪盤的命令<br/>（含 CWP 的 4 個新指令）"]
        P2["聊天：!拿 鋼 5 / !bring steel 5、<br/>!櫃子、!狀態、!沒空、!語言"]
        P3["F3 主控台：cwp_status、<br/>cwp_board why、cwp_config"]
        P4["CWP 設定視窗（ESC）"]
    end
    subgraph C["CWP（只在伺服器或房主端）"]
        C1["感知：船員看到、<br/>聽到或被告知的事"]
        C2["全船狀態＋事故：<br/>破洞、火災、敵船、傷患、出港"]
        C3["各系統：損管、火災、電力、醫療、<br/>戰鬥、出艙、庫存、母港、駕駛"]
        C4["整合：每個模組一個轉接"]
        C5["工作板：用預期條命計價，<br/>每件事一份租約"]
        C6["設定：priorities.xml＋<br/>ModConfigs 的 settings.xml"]
    end
    subgraph G["Barotrauma（原版）"]
        G1["潛艇：房間、水、<br/>火、物品、角色"]
        G2["命令（CurrentOrders）"]
        G3["原版 AI 排序<br/>每個 bot 的工作目標"]
        G4["原版工作目標：修理、滅火、<br/>救人、護衛、移動"]
    end
    G1 -->|"透過 Harmony 補丁讀取"| C1
    C1 --> C2
    C1 --> C3
    C4 -->|"模組的物品、藥品"| C3
    C2 -->|"全船狀態、未結事故"| C5
    C3 -->|"公告工作"| C5
    C5 -->|"優先度低於 60，<br/>或原版自己的工作目標"| G3
    G3 --> G4
    G4 -->|"結果"| G1
    P1 --> G2
    G2 -->|"一定優先（60 以上）"| G3
    P2 --> C3
    P3 <-->|"報告、改設定"| C5
    P4 --> C6
    C6 --> C3
    C6 --> C5
    C3 -->|"無線電、F3 紅字"| P
```

**一回合裡船上出事時依序發生什麼？在哪裡會停下來？**

```mermaid
flowchart TD
    A["出事了：破洞、火災、受傷、<br/>敵船、玩家在船外被包圍、有人坐上駕駛台要離港"] --> B{"船員有看到<br/>或聽到嗎？"}
    B -->|"沒有，只有味道或敲擊聲"| B1["線索：工作板派人去看"] --> B
    B -->|"有"| C["開事故（F3：察覺）"]
    C --> D["工作板公告工作：<br/>先救命，再顧船，再其他"]
    S["在這裡停：Board mode=off 或 shadow、<br/>某類工作本回合交給原版、<br/>該系統的開關是 false、<br/>根 enabled=false（下一回合）"] -.->|"只剩原版"| D
    D --> E{"有空、到得了、<br/>風險在上限內的 bot？"}
    E -->|"沒有"| E1["沒人：F3 寫原因（沒原因就紅字），<br/>一個 bot 在無線電說出來"]
    E1 -->|"每秒重試"| D
    E -->|"有"| F["派給一個 bot（cwp_board who）"]
    F --> G["原版工作目標執行"]
    O["你的命令（指令輪盤）"] -.->|"租約暫停；bot 先問你，<br/>絕不自己放下你的命令"| G
    G --> H{"每秒盯著"}
    H -->|"停下、離開或倒下"| I["交給另一個 bot<br/>（有紀錄，cwp_board why）"]
    I --> F
    H -->|"風險太高或過不去"| J["放棄，說明原因"]
    J --> D
    H -->|"完成"| K["控制住"]
    K --> L{"破洞、火災<br/>或敵船？"}
    L -->|"是，等船上安靜下來"| M["善後清單：門、巡查、<br/>潛水衣、滅火器、補彈、護甲"]
    L -->|"否"| N["回到戰備"]
    M --> N
```

每個方塊背後的細節在[架構說明](docs/ARCHITECTURE.zh-TW.md)。

## 需求與安裝

- Barotrauma **1.15.x**（以 1.15.40.0 建置）。
- [Lua For Barotrauma（LuaCs）](https://steamcommunity.com/sharedfiles/filedetails/?id=2559634234)，要啟用並**允許執行 C#**：
  遊戲問要不要執行 C# 程式碼時選同意，或把 `Data/Mods/LuaCsForBarotrauma/SettingsData.xml` 的 `CsRunPolicy` 設成 `Enabled`。
- **多人遊戲：**CWP 在伺服器上執行，或在你從遊戲裡開房的電腦上執行。每個人都需要這個模組（它加了指令和文字），加入的
  玩家會從工作坊下載。
- **Steam 工作坊：**訂閱後，在模組清單裡把 CWP 放在 LuaCs 下面並啟用。
- **手動安裝：**把 `CrewWorkPriorities` 複製到 `Barotrauma/LocalMods/` 再啟用。更新時**先刪掉舊資料夾**；你自己的設定在
  `ModConfigs/CrewWorkPriorities/settings.xml`，更新不會動到。舊的原始碼檔案留著的話，模組會載入失敗。

**有裝好嗎？**進大廳或進遊戲時，主控台會出現一行 `[CWP] … 已載入：…`，寫著版本、讀了幾段設定、你改了幾項、補丁綁上幾個。第一回合開始後，
`[CWP 相容]` 會說轉接了幾個模組、和其他模組共用幾個方法（`cwp_compat` 列出是哪些）；單人遊戲在 F3，自己開房時在伺服器那邊的紀錄檔。第一行沒有出現，就是 LuaCs 沒啟用或不允許執行 C#；
出現 `Compilation failed`，多半是遊戲和 LuaCs 的版本對不上。開房或單人遊戲時，CWP 接著在背景把自己準備好，不拖到第一回合才做
（`<RuntimeFixes warmup>`；做完時寫一行到紀錄檔）。

| 遊玩方式 | CWP 在那裡做什麼（2.26.0） |
| --- | --- |
| 單人：戰役、任務、沙盒 | 開；聊天指令在聊天框回答 |
| 從遊戲裡自己開房，一個人或和朋友 | 開；房主和有全部權限的玩家能改設定 |
| 專用伺服器 | 開；有全部權限的玩家能改設定，在視窗裡或用 `cwp_config` |
| PvP、教學 | 那一回合關掉，不管設定寫什麼：全部是原版 |
| 潛艇編輯器的測試 | 開，但在那裡學到的都不留 |

CWP 不改任何遊戲內容，模組的武器、藥品、裝備都依它們的作用來辨認。測過的模組、潛艇和已知限制在
[相容性說明](docs/COMPATIBILITY.zh-TW.md)；CWP 怎麼讀其他模組的物品、模組作者怎麼修正它判斷錯的地方，在
[MOD-ITEMS](docs/MOD-ITEMS.zh-TW.md)。

## 各系統的船員

下面每個系統都寫：bot 做什麼、F3 看得到什麼、關掉它的開關。關掉就是原版。每個開關的預設值和說明都在
[設定一覽](docs/generated/SETTINGS.md)。

### 損管與水壓

- **bot 做什麼：**從最重要的房間往外補破洞，船內焊得到就從裡面焊，焊不到才出去焊。太重而下沉的船，壓艙的
  破洞也會補。戰鬥空檔會派一個人去補壓載艙或氣閘的破洞，附近要沒有敵人、沒有東西正在靠近、也要有路走得回來（2.26.0）。沒穿潛水衣的 bot 會在房間變致命前離開。淹水的區塊，裡面沒有未防護的人以後就關門，絕不關在玩家身上。每扇門只有
  一個決定，綜合淹水、火、水壓、重開、巡邏、救人和戰鬥；玩家動過的門不碰。敵人開火時要緊的房間先補，照樣從船內焊（見[戰鬥](#戰鬥)）。船上安靜下來後，善後清單會打開船員關上的門、再巡
  一次受損的房間、收好潛水衣。
- **F3：**`[CWP 破洞]`（每個破洞事故：察覺、沒人去和原因、派人、處理中、控制住、善後完成）、`[CWP 門]`、`[CWP 收尾]`；
  沒原因卻沒人去的破洞會有一行紅字。
- **已知（讀程式發現的，排在 2.27.0）：**2.22.8 起很少會丟泡沫手榴彈；平時只有從船外才焊得到的破洞，沒有人去補。
- **關掉：**`<ShipFixes pressuredoors>`、`<IncidentFixes recovery>`、`<SealGuard enabled calmballast>`；工作板的各類工作用
  `<Board kinds>`。工作板管的門和補洞（`<BoardFixes doorboard>`、`<BoardFixes weldboard>`）是暫留的還原開關（見[設定](#設定)）。

### 火災

- **bot 做什麼：**每個起火的房間最多三個人，依誰有危險計價；火沒變小的人 20 秒後換人。之後滅火器放回架上。
- **F3：**`[CWP 火場]`、`[CWP 滅火器]`，回合報告的「火場」。
- **關掉：**`<FireSafety enabled>`、`<Extinguishers enabled>`；工作板的滅火隊是暫留開關 `<BoardFixes fireboard>`。

### 電力與反應爐

- **bot 做什麼：**反應爐只有一個負責人：降溫、開機、換燃料棒、切回自動、顧燃料；絕不碰關掉的備用爐或接了電路的反應爐。只能
  一換一的反應爐，大約剩 1 秒才換，每根棒都燒到 0。重要裝置沒電時，F3 會寫原因；缺電線路上的壞接線盒會派人修，開著的繼電器
  只會問一聲，反應爐電力有餘時替電池充電。
- **F3：**`[CWP 反應爐]`、`[CWP 電力]`，回合報告的「反應爐」「電力」。
- **關掉：**`<ReactorFuel enabled>`、`<ShipFixes starvedwhy>`、`<ShipFixes powerfeed>`；單一負責人是暫留開關
  `<BoardFixes reactorowner>`。

### 醫療

[![示意圖，不是遊戲畫面：兩個帶武器的人出來支援你，你倒下就帶你回船，先就地急救，路上安全了再送去病床](docs/images/scenes/you-are-down.png)](docs/images/scenes/you-are-down.png)

- **bot 做什麼：**每個傷患一份救治計畫：下一步、誰去，沒人去時寫一個原因，也告訴在等的玩家。工作板挑誰治療、誰搬運；每條命
  都算 1，救治者的技能算成重試次數。CPR 和救命藥就地施救；只有一個人時，他繼續 CPR，另一個人去拿腎上腺素。手術的主刀和縫合
  由工作板指派。用藥照可以查核的順序，每一劑一行 `[CWP 給藥]`，只有違反規則才出紅字；有 Neurotrauma 時心跳停止不給鴉片類。
  延後的治療在下一段平靜時做完；危急時缺的那一種救命藥會做出來。會向合適的人抽血、驗血型、輸血。
- **你倒下時（2.25.2）：**先就地急救；來得及搬過去再開刀、路上也安全，bot 就把你搬到病床或手術台旁。主動脈或頸動脈破裂、心跳停止、
  大量內出血時就地處理。bot 和乘客也用同一條規則。倒在沉船、遺跡或友善據點裡的人會有人去接。
- **可以等的傷（2.26.0，要有 Neurotrauma）：**肋骨或頸椎斷了、只是包著繃帶的人，巡房時會說這只是先撐著。靠港、平靜、東西都齊時，醫官才叫人到病床旁
  開肋骨、頸椎、顱骨的刀，一次叫一個 bot，在海上不叫；你自己的只提醒你。舊繃帶和骨折好了的石膏，巡房時順便拆掉，因為它們會讓人一直走得比較慢。巡房先看受傷的，只是看到威脅時照樣巡完。
- **你當醫護時（2.25.2）：**bot 把你缺的東西拿來，告訴你什麼能救命；你做的 CPR 算數，你開到一半走開的刀會先問你再縫好。
- **醫官開刀：**快死的病人只開救命的刀；有別人做 CPR 時，心跳停止也照開；器械照同一條物資規則拿（上鎖、碼頭另一側、
  危險源旁、別人手上）；醫官開刀時助手整備手術台；手術耗材是庫存帳的列；停在有診所的前哨站時，醫官說一次診所治得好什麼、大約多少錢。
- **F3：**`[CWP 急救]`、`[CWP 醫療]`、`[CWP 給藥]`、`[CWP 手術]`、`[CWP 手術台]`；`cwp_medreport` 看現在全員的傷勢。
- **關掉：**`<Medical enabled>`、`<Surgery enabled>`、`<Resuscitation cpr>`、`<BloodBank enabled>`、
  `<CareFixes craftincrisis>`；這些也關掉針對 Neurotrauma 的照護。`<Integrations neurotrauma>` 只關轉接的病名別名
  （Neurotrauma 載入時，它的手術、血型、骨折、器官、意識照常認得）。搬倒下的人：`<Surgery carryplayers>`、
  `<Teamwork ashore>`；玩家治療時的幫手：`<Partners medic>`。可以等的傷：`<Surgery elective>`、`<Medical dressings>`、`<Rounds alert>`。醫官的部分逐項關：`<CareFixes urgentonly
  cutinarrest makeroom prepurgent propofol surgerycraft clinic>`、`<StockFixes surgical homelist>`。

### 戰鬥

- **bot 做什麼：**航行時有人在砲塔值班。怪物進入射程前全員就戰鬥崗位，一份計畫替每個砲手安排打得到威脅的砲位；射線上有船員
  就不開砲。
- **邊打邊修（2.25.2）：**挨打時，船員比較船壞得多快、自己補得多快，決定幾個人開砲、幾個人補洞。目標是打得到對方的砲一直有人、有彈藥，
  除非把砲手叫去補洞才保得住船。船會先撐不住時，會告訴你往哪裡撤。
- **好彈留著（2.26.0）：**外星材料做的（剛素這類）、或比普通彈貴很多的砲塔彈藥，留給 BOSS 和敵船；打小怪裝普通彈。架子上沒有普通彈時，平靜時空的格子
  照樣用好彈補滿，打仗時砲裡不到一半就去拿好彈；砲快空了就誰近拿誰。你自己裝的不會動（2.26.0 以前裝著的會換下來一次）。
  算不算好彈看配方和價錢，模組的彈藥也一樣。
- **你坐在砲位時（2.25.2）：**告訴你那座砲打得到什麼、在哪裡、多遠，以及彈藥什麼時候送到。
- **武器分級（2.25.2）：**平時船員帶手槍；步槍、霰彈槍、衝鋒槍上好膛留在軍械庫，敵人登艦、哨站遭襲、有人陪你出艙、敵船接近或你下令迎戰時
  才去拿。火箭筒、噴火器不會拿，除非你交給他。分級看每把武器自己的定義，武器模組不用列清單。
- **登艦和敵船：**沒有武器能用的 bot 會有人拿給他，鎖著的櫃子也開。船員跟入侵者扭打時，射手不開火、非戰鬥人員讓開。船上帶槍的乘客，射線上有我們的人也先不開火（2.26.0）。附近的
  敵船是一個追蹤中的事故；你登上去時，兩個帶槍的 bot 跟著你。玩家在船外被包圍，會在登艦風險上限內派武裝支援。陪同出艙的
  裝備會補足這一趟的彈藥。
- **F3：**`[CWP 攻防]`、`[CWP 射界]`、`[CWP 敵船]`、`[CWP 增援]`、`[CWP 協同]`，回合報告的「戰鬥協助」。
- **關掉：**`<Gunnery watch>`、`<Gunnery plan>`、`<PreciousRounds enabled>`、`<CloseCombat enabled guests>`、`<Armory enabled>`、`<IncidentFixes enemyvessel>`、
  `<CombatFixes fightback armoryammo>`、`<Partners spotter ammo sonar>`；`<Sidearm peace="best">` 平時就帶最好的武器。

### 船外

- **bot 做什麼：**護衛、醫護、幫手跟你出去（「陪同出艙」指令）：穿好裝備、跟隨、保持隊形、戰鬥、治療、採礦、帶燈；每個人都
  找得到回來的路，連洞穴裡也是。過不去的船外救援會換一個出口、怪物在附近時等武裝支援，放棄時一定說原因。船員進去過的沉船和
  遺跡可以打撈；前哨站、友方或中立的財產、玩家的遺體絕不打撈。
- **F3：**`[CWP 陪同]`、`[CWP 出艙救援]`、`[CWP 拾回]`。
- **關掉：**`<Escort enabled>`、`<OutsideRescue enabled>`、`<Mining enabled>`、`<IncidentFixes salvagewrecks>`（預設關）、
  `<IncidentFixes salvage>`（敵船打撈，預設關）。

### 物流與庫存

- **bot 做什麼：**一本庫存帳替潛水衣、氧氣、焊接燃料、滅火器、備用燃料棒和電池設目標。缺了就變成搬、補、回收、製造或打撈的
  工作；船上沒辦法補的，在下一個商店建議一次並附價格（只有你開了 `<Purchase mode="ask">` 並打「!買」才會買）。
  每種物品有一個依區域選的主櫃，散落的會收回去；打開櫃子打 `!櫃子 武器`（`!cabinet weapons`）就能自己指定它放什麼，`!櫃子 別動`（`!cabinet keep`）就誰都不碰它。bot 清地板、
  替氣瓶和電池充填、回收空瓶和用完的燃料棒；去處相同的空罐有六件以上就裝箱一次搬。出海時每種材料留 6 個給你和修理用。戰鬥時沒人收東西，你剛放下的
  東西兩分鐘內也沒人收（2.27.0）。櫃子滿了，能賣的多餘物品放到你用 `cwp_storage sale` 指定的待售區；只在靠港時問。任務的貨不會賣掉，也不會拿去當材料（2.26.0）。
- **F3：**`[CWP 庫存]`、`[CWP 收納]`、`[CWP 回收]`，回合報告的「庫存」。
- **關掉：**`<StockFixes ledger>`、`<Storage enabled>`、`<Refuel enabled>`、`<Recharge enabled>`、`<Empties enabled>`、
  `<StockFixes bulkhaul>`（裝箱搬）、`<StockFixes assign>`（你指定的櫃子）、`<FloorSweep vanillawaits>`（遊戲原本的收拾）。

### 母港與哨站

- **bot 做什麼：**停在你自己的 Home & Harbor 前哨站時，一個 bot 留船值班，其他人把船補到目標量、在我們自己的加工台做缺的東西
  （不動你正在用的），顧哨站的備品和倉庫，做完就休息。在聊天裡說一聲，有空的 bot 就拿來：`!拿 鋼 5` / `!bring steel 5`、
  `!做 潛水衣` / `!craft divingsuit`、在加工台前 `!缺` / `!need`、`!取消`、`!狀態`、`!說明`（`!cancel`、`!status`、`!help`），單人遊戲也可以。
  指名：`!Brady 拿 鋼 5` 或 `!bring steel 5 @Brady`。bot 絕不拿你手上的、你開著的、你剛放下或剛做好的東西。
- **你在加工台前：**選好配方，有空的 bot 就把缺的材料拿來放進加工台。船上湊不齊時沒有人會白跑，會直接說還差什麼、這裡的商店有沒有賣（2.26.0；2.25.2 一次都
  沒送到）。你開著那台的時候，沒有人會拿它做別的，只有救命要用的例外。
- **船和哨站是同一個家（2.26.2）：**缺的那邊由另一邊補。哨站只補它會用掉的：氧氣、燃料、食物、繃帶、彈藥；礦和材料送上船，新模組的箱子放進哨站（2.27.0）。哨站的居民和船員一起做事，
  也會整箱搬，用完的東西會拿去拆。船員會換上那裡更好的裝備。靠港後由哨站管理員向你回報。這些還沒在遊戲裡看過。
- **把哨站當家（2.23.0）：**`!狀態` 列出船上和哨站要處理的事，和誰做：船員在做、排隊、要你決定。船員會說哨站的電夠不夠、該補什麼，
  在通風口長蟲巢前打掃房間、把蟲巢燒掉；閒著的居民會幫忙搬和打掃。有東西闖進哨站時雜事停下，會打的都去打（只在外面游的不理），沒事時守住有人的地方和反應爐；
  真的打不過、而且沒有醒著的玩家在裡面，才帶著倒下的人全部撤回船上。
- **你決定（設定分頁，出廠關）：**照清單買缺的東西（`!買`）、醒著開刀前先問你（`!開刀`）、把新裝置接到最近的接線盒（`!接線`）。
- **F3：**`[CWP 母港]`、`[CWP 玩家要求]`、`[CWP 哨站]`、`[CWP 守站]`、`[CWP 清潔]`、`[CWP 蟲巢]`；`cwp_home` 看停靠摘要。
- **關掉：**`<Home enabled>`（家園範圍：留船值班、補貨、哨站的工作和出港時哨站的規則）、`<HomeFixes requests>`、`<HomeFixes fabhelp fabwhole>`（加工台）、
  `<HomeFixes stock>`、`<BoardFixes dockscope>`（停靠且平靜時，船上的雜事先給船上的人）、
  `<HomeFixes household powersense stationdefence cleaning nests stationhands balance stationgear stationscrap>` 逐項關。

### 航行與出港

- **bot 做什麼：**你不在時有人掌舵；沒人掌舵時下沉的船由自動駕駛上浮，直到你回到駕駛台。卡住的 bot 會換路、切開門或求救。
  開船的人會聽到誰還在外面。出港前船員會回報還缺什麼。
- **路線（2.25.2）：**沉船和信標站裡不相連的路點，在這一回合接起來。你的船上常卡住 bot 的路段會記得（`cwp_route`），船的檔案不會被改。
  閒著的人分散到各個房間。
- **出港召回：**停在任何前哨站、回合開始五分鐘後，玩家在靠港後坐上駕駛台滿 `<Home recalldwell>` 秒，每個在船外、沒有你命令的船員就被派回船上；
  過了 `recallwait` 秒（預設 90）還沒回來的，逐一點名並寫原因（倒下、在執行你的命令、走不到……）。駕駛台 15 秒沒人或離港就結束。離港時還在外面的人
  會點名一次。召回要 `<Board kinds>` 有 `job`。
- **F3：**`[CWP 出港]`（召回、誰沒回來和原因、離港時誰還在外面）、`[CWP 掌舵]`，回合報告的「出港」。
- **關掉：**`<Departure recall>`（召回、沒回船和離港時的點名；不跟 `<Departure enabled>`）、`<Departure enabled>`
  （只關出航安全檢查和它的回報）、`<Helm enabled>`、`<ShipFixes ascend>`、`<SelfRescue enabled routes>`、`<Sites mend offisland>`、
  `<Doorways idlespread>`。

### 船員與說話

- **bot 做什麼：**bot 只對船員看到、聽到、無線電被告知、警報得知或憑技能察覺的事反應。每個 bot 原版的個性影響誰自願、誰拒絕、
  誰要人掩護、怎麼回你的命令；救命、玩家和雜務不能拒絕。平時無線電隨意聊；只有危急時才限制，救命相關的話先說。
- **你是隊伍的一員（2.25.2）：**船員會請玩家幫忙，不指派：請開船的人換個位置，請有空的玩家處理沒人能去的事。不理也可以，或打 `!沒空`。
  `!狀態` 也列出誰在做什麼，你也在裡面。
- **你自己的語言（2.24.0 做的，2.25.2 第一次發布）：**bot 的話、設定視窗和 F3 跟著每位玩家自己的遊戲語言，也可以在視窗第一列或打 `!語言` 選：
  English、繁體中文、简体中文、日本語、Русский。後三種還沒有母語者看過。F3 只有中文和英文（日文、俄文玩家看到英文），很多細節還只有中文。
- **F3：**`[CWP 心智]`、`[CWP 船況]`（全船狀態：停靠、航行、警戒、戰鬥、淹水、棄船）。
- **關掉：**`<Speech enabled>` 或 `<Speech level>`（`off`、`quiet`、`normal`、`chatty`）、`<Minds refuse>`、`<Awareness enabled>`、
  `<Partners asks share split>`、`<Speech perplayer>`。

**新指令**（指令輪盤，五種語言）：「陪同出艙」（護衛、醫護或幫手；下給好幾個 bot 就是一隊）、「去採礦」（我附近或潛艇周圍）、
「探索工作」（搜這個房間、修復信標站）、「搬上船」（在撿得起來的物品上）。你自己的命令永遠比自動工作優先。

## 工作板

上面每個系統都把工作公告在同一塊工作板上，工作板是唯一的派工者。每件事以租約交給一個 bot，每秒盯著；停手的人會被換掉，
每次交接都有紀錄。工作用預期條命計價：現在去比晚一點去多救回多少，減去去的人的風險、離開的崗位、物資和時間。先救命，再顧船，
再其他；每一層都精確求解，每條命一樣重（玩家＝bot）。數字是估計，每個近似都有標示。救人的人風險最多 20 %（財產 1 %），變糟就
退回；絕不派人去變成第二個傷患。玩家算人手但不會被指派：bot 不搶你的座位，你在焊的破洞，損管就少派一個人。執行你命令的 bot，
要去只有他能做的工作前會先問你，絕不自己放下你的命令。`cwp_board why <bot | 工作>` 說明任何一個決定：多救回多少、扣掉了什麼、
第二名是誰。

一直出錯的工作類別，本回合會自動交給原版（一行紅字）；`cwp_board off <類別>` 是手動做同一件事。

## 圖解

依這一版程式碼繪製的示意圖，不是遊戲截圖；每張也做成 1920x1080 的工作坊圖庫卡片（`docs/images/cards/`）。Mermaid 原始檔和每張圖
對照過的檔案在 [docs/diagrams](docs/diagrams/README.md)。

| | |
| --- | --- |
| [![一件工作怎麼交到一個船員手上](docs/images/work-board.png)](docs/images/work-board.png)<br/>**一件工作怎麼交到一個船員手上：**發布、以人命計價、分層求解；每個指派都要通過租約准入。 | [![租約的一生](docs/images/work-board-lease.png)](docs/images/work-board-lease.png)<br/>**租約的一生：**優先度低於命令的原版目標、巡查、玩家的命令、關掉的種類。 |
| [![CWP 的架構](docs/images/architecture.png)](docs/images/architecture.png)<br/>**CWP 的架構：**六層程式，以及每層可以用什麼。 | [![遊戲如何呼叫進來](docs/images/entry-points.png)](docs/images/entry-points.png)<br/>**遊戲如何呼叫進來：**LuaCs 掛鉤、Harmony 補丁、每 tick 掛鉤、你的設定、F3 紀錄。 |
| [![Neurotrauma 醫療照護](docs/images/medical-care.png)](docs/images/medical-care.png)<br/>**醫療照護：**傷勢預測、照護計畫、一條物資規則和跑腿。 | [![搬運、手術與回合鐘](docs/images/medical-surgery.png)](docs/images/medical-surgery.png)<br/>**搬運、手術與回合鐘：**病床或就地開刀、一定縫合；有人在救你時回合會撐住。 |
| [![船上的狀態機](docs/images/state-machines.png)](docs/images/state-machines.png)<br/>**船上的狀態機：**事故決定船況，船況決定收尾與雜務。 | [![船員的狀態機](docs/images/crew-machines.png)](docs/images/crew-machines.png)<br/>**船員的狀態機：**租約帶動每個船員；出港召回再回到工作板。 |
| [![戰鬥與損管](docs/images/combat.png)](docs/images/combat.png)<br/>**戰鬥與損管：**船員知道的事觸發每個應變；控制住之後收尾。 | [![與其他模組相容](docs/images/compatibility.png)](docs/images/compatibility.png)<br/>**與其他模組相容：**轉接器宣告事實；改到同一個方法的補丁會被回報。 |
| [![母港與哨站](docs/images/home-port.png)](docs/images/home-port.png)<br/>**母港與哨站：**家務、值班、居民的東西、出港召回。 | [![物資與裝備](docs/images/logistics.png)](docs/images/logistics.png)<br/>**物資與裝備：**一本庫存帳、每個缺口第一個做得到的補救、收納與裝備。 |
| [![把哨站當家](docs/images/station-home.png)](docs/images/station-home.png)<br/>**把哨站當家：**家務清單、誰做什麼、遇襲時怎麼辦、哪些由你決定。 | |

## 設定

- **視窗：**按 ESC，暫停選單在原版「設定」下面有 **CWP 設定** 按鈕：依系統分頁、可以搜尋，第一列選你自己的語言；按「套用」才生效。
  在大廳或回合裡，同一個視窗也在遊戲的「設置 → 模組設置」裡（`<RuntimeFixes modsettings>`）；主選單的那一頁列出最常用的 100 項，下次開單人遊戲或
  自己開房時生效。多人遊戲只有房主和有全部權限的玩家能改；專用伺服器也可以在它的主控台用 `cwp_config`。
- **預設組：**原版（下一回合起 CWP 的行為都關掉）、平衡（出廠值）、全自動（平衡再加打撈和警報時換戰鬥裝備）。上一份設定會存成
  `settings.prev.xml`（`cwp_config preset prev` 換回來）。
- **你的設定檔：**`ModConfigs/CrewWorkPriorities/settings.xml` 只存和出廠 `priorities.xml` 不同的地方，更新模組不會被蓋掉。
  `cwp_config set <段>.<屬性> <值>` 會替你寫入；`cwp_config import <舊的 priorities.xml>` 把舊版改過的差異搬過來，只是舊版出廠
  預設的值不算你的選擇。
- **關掉就是原版。**每個行為都有自己的開關，`priorities.xml` 裡的說明寫著 false 會怎樣。根 `enabled` 是總開關，下一回合開始才
  生效；`<Board mode="off" />` 把整塊工作板交給原版。
- **暫留的開關：**分頁 **進階（暫留，2.23 決定）** 列出 48 個還沒決定的還原開關，它們的 false 跑 2.22.8 的行為。之前版本退役的開關
  一律開著，舊設定檔還寫著時，每次伺服器啟動提示一行。
- **安靜的主控台：**預設只印問題和重點；`cwp_log <區> detail` 打開某一區的細節，每一行仍寫進 `ModConfigs/CrewWorkPriorities/logs`。
- **F3 收起其他模組的雜訊（預設關）：**打開 **F3 收起雜訊**（`<RuntimeFixes quietf3>`）後，你的 F3 裡遊戲和其他模組的訊息每一種只顯示一次，
  其餘用一行計數；錯誤和你輸入指令的回答一定顯示。全部都在同一個資料夾的 `console_` 檔裡；公開貼出這個檔之前先看過，遊戲會把你的帳號名稱寫進去。
  `cwp_log f3` 又顯示每一行，`cwp_log f3 key` 收起來，沒開這個設定也能用。

2.26.0 有 329 個功能開關、382 個數值、18 個維運設定和 48 個暫留的開關。每個設定的種類、預設、範圍、何時生效和標籤：
[docs/generated/SETTINGS.md](docs/generated/SETTINGS.md)。

## 主控台指令

| 指令 | 顯示什麼 |
| --- | --- |
| `cwp_status` | 每個 bot 正在做和接下來要做的事、帶著什麼、沒人顧的工作、每個功能是否正常，以及本回合的稽核 |
| `cwp_board` | 工作板：待辦、誰拿著什麼、什麼顧不到。`who`、`why <bot \| 工作>`（多救回多少、扣掉什麼、第二名）、`log [n]`、`check`（自檢，唯讀；每回合結束時也會自己跑）、`on`/`off`/`shadow [類別]`、`minds`、`trait <名字> <個性>`、`record on\|off`、`dump` |
| `cwp_config` | 你的 `ModConfigs` 設定檔：`get`、`set`、`reset <段>.<屬性>`、`schema`、`import <檔案>`、`preset vanilla\|balanced\|autonomy\|prev` |
| `cwp_log` | 哪些主控台區域印細節；`cwp_log <區\|all> key\|detail\|off`；`cwp_log f3 [key]`：你自己的 F3 |
| `cwp_compat` | 哪些其他模組（C# 和 Lua）改了同樣的遊戲方法、被其他模組跳過的原版方法、改得太晚所以 CWP 可能看不到的小方法（2.26.0）、每個模組轉接的修正 |
| `cwp_mods` | CWP 怎麼照顧你的每個模組：有專門資料、照功能認、船和地點、對 bot 沒有影響；從它認出什麼、知道會出的問題（也寫到 `reports/mods.txt`） |
| `cwp_medical` | CWP 對每種傷病（原版和模組）知道什麼、什麼能治、這些知識從哪來；完整清單寫進 `medical.txt` |
| `cwp_meditems` | 每個模組的每種醫療物品 CWP 怎麼用（`medical.xml`、Neurotrauma、宣告、自動判讀、不用和原因）；`cwp_meditems <關鍵字>` |
| `cwp_medreport` | 現在全員的傷勢：每個傷患有什麼、醫護要用什麼或缺什麼 |
| `cwp_med` | 船上每種藥在哪、為什麼不能用（`cwp_med stock <傷病\|物品>`） |
| `cwp_items` | `removed [n]`：CWP 拆解或合併了什麼；`unknown`：存檔裡來自沒載入模組的物品 |
| `cwp_route` | 你的船上容易卡住 bot 的路段；站在那裡用 `block`、`link`、`unblock [編號]`；`clear` 清空 |
| `cwp_storage` | 每個櫃子屬於哪一區和原因、每種物品的主櫃；`home <種類> <id>`、`decon [<id> \| off <id>]`、`sale [<id> \| off <id>]` |
| `cwp_home` | 母港：有沒有停靠、誰值班、待辦、母港工作和誰拿著；`cwp_home bring <物品> [數量]` |
| `cwp_weapons` | 每把武器的分級（平時帶著、留在軍械庫、沒交代不拿、近戰）和原因；`cwp_weapons <關鍵字>` 過濾 |
| `cwp_carry` | 每個 bot 帶著什麼、誰要；`cwp_carry <名字>` 看一個 bot |
| `cwp_ready` | 出港前缺什麼：燃料、彈藥、潛水裝備、藥品、維修 |
| `cwp_perf` | 每個功能花多少伺服器時間；紀錄檔每 10 分鐘和回合結束時也會寫一張同樣的表（`[CWP 量測]`） |
| `cwp_catalog` | 寫出 `catalog.txt`：每個物品（含模組的）怎麼分類 |
| `cwp_trace` | 開關工作追蹤：每次換工作，以及為什麼沒人處理某個問題 |
| `cwp_reload` | 重新載入設定 |

## 怎麼看一回合

每回合結束時有一份短報告：`[CWP 回合]` 幾行（每個系統一段，例如出港、手術、庫存、效能）和一行 `[CWP RESULT]`。出問題時才會有
`[CWP 稽核]`，每行寫出是哪個機制動的手。自檢（`cwp_board check`，以及回合結束時自動跑一次）只印失敗和一行總結。回報一回合時
請貼這些行。每個標籤屬於 `cwp_log` 的哪一區在 [docs/generated/F3-TAGS.md](docs/generated/F3-TAGS.md)，怎麼讀報告在
[測試說明](docs/TESTING.zh-TW.md)。`python -I tools/digest.py <紀錄檔>` 會把長長的紀錄整理成每回合一段摘要。

一份紀錄裡有什麼，畫出來就像這樣：2.25.2 實際玩的一回合裡的 160 秒，資料在 `tools/scenes/replay.tsv`。

[![依真實回合的紀錄繪製，不是截圖：潛艇的房間、誰在哪裡做了什麼、時間軸上的八件事](docs/images/scenes/replay.png)](docs/images/scenes/replay.png)

## 測試狀況

- **每次提交的靜態檢查：**pre-commit hook 建置伺服器和客戶端、對照遊戲檢查每個補丁的方法、檢查程式碼規則，以及暫存檔案碰到的
  狀態機、設定標籤、文字和產生的文件（[怎麼做](docs/TESTING.zh-TW.md)）。沒有 CI。
- **擁有者實際玩的回合：**2.22.6 玩了三回合（12-18），那幾回合帶出了 2.22.6.1 到 2.22.8。12-21 在 2.22.10 上玩的一回合帶出了
  2.22.10.1、2.22.10.2 和 2.23.0 的哨站部分。2.23.0 玩了一個晚上（12-22，五回合，一位玩家帶 8 到 10 個 bot，從遊戲裡開房），帶出了 2.25.2。
  2.25.2 玩了兩回合（12-23，在海上打了 9 分鐘、停靠 23 分鐘，一位玩家帶十個 bot）：沒有人死、沒有人倒下、沒有例外錯誤；找到的小毛病有 53 項在 2.26.0 修了，剩下的排在後面。
  2.26.1 玩了三回合（12-24，55 分鐘，一位玩家帶十個 bot、大約 77 個模組）：沒有例外錯誤，帶出了 2.26.2。
  **2.26.2 本身只在測試伺服器開過**，而且沒有哨站（[沒有測到的](CHANGELOG.zh-TW.md#沒有測到的)）。
- **速度，十個 bot 實際量到的：**2.25.2 用掉伺服器 3.6%（在海上）和 3.8%（停靠）的時間；2.26.1 在海上 2.7%，停在大哨站又一直警報時 3.8%。
  其中幾回合同一台電腦還在跑別的程式。目標是 1.5% 以下，還沒有達到。
- **還沒在遊戲裡確認過的：**2.26.2 的新東西；2.25.2 的搬到病床、你坐砲位或治療時的幫手，和挨敵船打時一邊還擊一邊搶修；出港召回、心跳停止中開刀、哨站遇襲、裝箱搬、燒蟲巢、採購和接線；敵對前哨站、Thalamus 和自動砲塔。
  到目前為止每次都是一位玩家自己開房玩戰役：好幾位玩家一起、單人遊戲和專用伺服器都只看過程式碼。其他的見
  [相容性說明](docs/COMPATIBILITY.zh-TW.md)。

發現問題？請[開一個 issue](https://github.com/u9401066/Barotrauma-CrewWorkPriorities/issues/new/choose)，附上主控台紀錄，或
`ModConfigs/CrewWorkPriorities/logs` 裡的檔案。

## 開發

```text
CrewWorkPriorities/            模組本體：放進 LocalMods 或上傳工作坊的就是這個資料夾
  priorities.xml               所有設定，附說明（繁體中文）
  Orders.xml, Texts/           新指令、設定標籤和 bot 台詞，五種語言
  Lua/Autorun/                 主控台指令
  CSharp/Shared/               原始碼，分層（下層絕不引用上層）：
    App, Dev                   把所有東西接起來（App/Wiring.cs），以及自檢
    DamageControl … Work       各個船上系統
    Board                      工作板：公告、名冊、租約、心智、日誌
    Crew                       共用：局勢、船員知道什麼、怎麼說話
    Foundation                 模組引擎、設定、物品的用途
    Domain                     不依賴遊戲的純規則（求解、租約、心智、狀態機）
docs/                          文件；docs/generated/ 由工具產生，docs/history/ 是舊的更新紀錄
tools/                         檢查、產生器、安裝腳本
workshop/                      Steam 工作坊的文字和上傳方式
```

| 文件 | 內容 |
| --- | --- |
| [貢獻指南](CONTRIBUTING.zh-TW.md) | 環境設定、日常工作、新增功能、發布 |
| [架構說明](docs/ARCHITECTURE.zh-TW.md) | 派工者和成本模型、分層、不變式、近似清單（A 清單） |
| [模組索引](docs/MODULES.md) | 每個子模組和類別、註冊了什麼、誰在用（自動產生） |
| [設定](docs/generated/SETTINGS.md)、[狀態機](docs/generated/MACHINES.md)、[F3 標籤](docs/generated/F3-TAGS.md) | 由 `tools/inspect.ps1 docs` 從程式碼產生 |
| [測試說明](docs/TESTING.zh-TW.md) | 靜態檢查、自檢、怎麼看一回合 |
| [原版行為筆記](docs/VANILLA-NOTES.zh-TW.md) | Barotrauma 和 LuaCs 出人意料的行為 |
| [參考資料](docs/REFERENCES.md) | CWP 讀過或改寫的每個外部來源 |
| [tools/README](tools/README.md) | 每個腳本，以及 pre-commit hook 的檢查選擇表 |
| [AGENTS](AGENTS.md)、[憲法](CONSTITUTION.zh-TW.md) | 專案規則 |

在 Windows 上快速開始（需要遊戲、LuaCs、.NET SDK 和 Python 3）：

```powershell
cd tools
.\publicize.ps1         # 一次，每次遊戲更新後再跑
git config core.hooksPath .githooks   # 一次：每次提交只跑暫存檔案需要的檢查
.\install-to-game.ps1   # 取代 LocalMods 裡的版本（舊的會備份）
```

平常的檢查就是 pre-commit hook：只跑暫存的檔案需要的，從不全部跑（[貢獻指南](CONTRIBUTING.zh-TW.md)）。完整跑一次
（`check-all.ps1`）只在遊戲或 LuaCs 更新後，或擁有者要求時（憲法第 20 條）。

**語言：**指令、選單、設定標籤和 bot 台詞有 English、繁體中文、简体中文、日本語和 Русский，每位玩家看到自己的語言。`priorities.xml` 的設定說明是
繁體中文。加一種語言只要一列和它的檔案，不用寫程式（[怎麼加](CONTRIBUTING.zh-TW.md)）；只改一句也歡迎。

## 授權與感謝

[MIT](LICENSE)，LICENSE 裡寫明的兩個部分除外：匈牙利演算法（CC BY-SA 4.0，改寫自 cp-algorithms）和存檔保護的 prefab 查詢
（衍生自 Barotrauma，依其 EULA）。傷勢預測的靈感來自 [HealthTimer](https://steamcommunity.com/sharedfiles/filedetails/?id=3842136273)，
但沒有用到它的程式碼。
