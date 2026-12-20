# 草稿：2.22.10 收尾時 `CHANGELOG.zh-TW.md` 的開頭

給整合者（K4，SPEC-2.22.10 §3.13 和 §15）。收尾時把下面兩部分搬進 `CHANGELOG.zh-TW.md`，放在檔頭（含 `docs/history/` 指引）和
`## [2.22.9]` 之間。先把每個數字對照合併後的程式：`[2.22.10]` 是 K1-K3 合併前寫的，寫的是規格交給它們的內容。搬完刪掉這個檔案和英文版。
「移除的設定」表是在 C0 上從 `docs/generated/SETTINGS.md`（退役表）產生的；如果 `Fixes.Retired.cs` 改了，先跑 `tools\inspect.ps1 docs`
再抄一次。[English](ROLLUP-draft.md)

---

## 2.22 一頁看完（2.21.3 → 2.22.10）

從 2.21.3 到 2.22.10，CWP 從許多各自的幫手，變成每個船上系統都發布到**一個工作板**。工作板把每件工作交給一個 NPC，當成有人盯著的租約；
用預期的人命計價（每條命一樣重，玩家 = NPC = 乘客），從不派人去變成第二個傷患，把玩家算成人手但從不指派。你的命令永遠優先。
從 2.22.9 起，**關掉功能就是原版**：2.20.7 的路徑和 `cwp_board legacy` 都沒了。2.22.10 把這條線整併起來：除了出港召回，船員沒有新行為。

### 依船上系統，改了什麼

| 系統 | 船員現在做什麼 | 從哪版 |
| --- | --- | --- |
| 損管與水壓 | 破洞事件，每個破洞一個負責人；損管工作由工作板派、原版目標執行；船太重下沉時補壓艙破洞；房間變致命前先撤離；進水艙區關門（不關在玩家身上）；每扇門一個負責人；事件後的收尾清單 | 2.22.0-2.22.8 |
| 火災 | 工作板上每個房間一隊滅火，20 秒沒讓火變小就換人，滅火器放回去 | 2.22.4、2.22.8 |
| 電力與反應爐 | 一個反應爐負責人（降溫、啟動、燃料棒、自動）；每個斷電的重要裝置都有原因；餓電線路去修；電有餘時充電池 | 2.22.3、2.22.8 |
| 醫療 | 每個傷患一份照護計畫；誰治療、誰搬由工作板決定；就地 CPR 和救命藥；主刀和縫合由工作板指派；可稽核的給藥順序；抽血、驗血型、配血；延後的治療在下一個平靜時做 | 2.22.6-2.22.9 |
| 戰鬥 | 敵船事件；戰鬥崗位和一份砲手計畫；射線上有船員不開火；登船隊掩護在敵船上的玩家；玩家在外面被包圍時派武裝支援；出擊前補彈藥 | 2.22.2-2.22.8 |
| 船外 | 陪同命令、找路回船、出艙救援會換出口並說明為什麼放棄；搜刮船員進過的沉船和遺跡（預設關） | 2.22.5-2.22.7 |
| 後勤與庫存 | 整趟航程一本庫存帳；缺貨變成搬、補、回收、製作或搜刮的工作，否則一句「去買這個」；每件後勤雜事都是工作板工作 | 2.22.7 |
| 母港與哨站 | 母港留守、哨站補貨和製作、聊天要求、哨站上限、備品和燃料 | 2.22.2-2.22.8 |
| 航行與出港 | 一個 NPC 掌舵（不亂換手）；船下沉時自動駕駛上浮；**任何哨站都會出港召回**，沒回船的人點名並說明原因 | 2.22.0-2.22.9、**2.22.10** |
| 船員與發話 | NPC 只依船員能知道的事行動；個性來自原版特質；平靜時無線電自由，危機時才限制（D7） | 2.22.3-2.22.6 |

### 還剩下的開關

完整清單、預設值、範圍和說明在 [docs/generated/SETTINGS.md](docs/generated/SETTINGS.md)。2.22.10 的 C0 時：272 個功能開關（false = 那個行為用原版）、
373 個數值、16 個維運設定，以及分頁「進階（暫留，2.23 決定）」上 **48 個暫留的還原開關**，它們的 false 仍跑 2.22.8 的行為。
留著是因為擁有者還沒在 2.22.8 或 2.22.9 玩過一回合（D-10.1），由 2.23 決定。2.22.10 有五個舊還原開關改成功能開關（D-10.2）：
`<HomeFixes stationadvice endtags widthfold stationpatient>` 和 `<CombatFixes armoryammo>`。2.22.10 新增：`<Departure recall="true" recallwait="90">`。

### 重要指令

`cwp_board why <NPC | 工作>`（為什麼是這個 NPC、多救幾條命、第二名是誰）、`cwp_board check`（自檢）、`cwp_config`（你的設定檔：`get`、`set`、
`reset`、`import`、`preset`）、設定視窗（ESC → CWP 設定）、`cwp_items`（CWP 拆掉或合併了什麼、不認得的物品）、`cwp_compat`（改同一個方法的其他模組、
模組轉接）、`cwp_log <區域> key|detail|off`（每個主控台區域印多少）。完整表格在 README。

### 被取代

| 以前的行為 | 被什麼取代 |
| --- | --- |
| 2.17.1 先修基地的損管路徑（P0） | 2.22.4：刪除；損管工作由工作板派 |
| 2.20.7 的損管挑人 P1／P2、`cwp_board legacy` | 2.22.9：刪除；關掉就是原版 |
| 2.21.0 遠距開火（`<FarFire>`，拉長砲塔距離） | 2.22.2：移除；用原版 AI 的 35 公尺 |
| 2.21.3 `AIObjectiveCombat` 上的火力協同補丁 | 2.22.2：移除；只留 `UseWeapon` 上的開火判斷 |
| 2.22.2 一直開著的發話上限 | 2.22.3：危機模式（D7：平靜時自由聊天，只有危機時有上限） |
| 2.22.2 戰後工作（PostBattle） | 2.22.5：每次破洞、火災、敵船戰鬥後的收尾清單 |
| 2.22.6 每個後勤功能自己挑人 | 2.22.7：工作板工作（還原開關 `<BoardFixes jobswave2>`，暫留到 2.23） |
| 2.22.6 主刀自己挑人 | 2.22.9：主刀和縫合由工作板指派 |
| 2.22.6 keepaboard 是固定規則 | 2.22.9：工作板上的派工預算 |
| 2.20.6 出港召回（只在自己的站，直接命令每個 NPC） | 2.22.10：出港狀態機，任何哨站，召回是工作板工作 |
| 2.22.0-2.22.8 的修正開關（97 個）和 `<Board claims>` | 2.22.9：退役，一律開 |

### 移除的設定

退役的設定一律開；舊設定檔裡寫到的，每次啟動提醒一次並忽略那個值。每個設定和它自己的說明在
[docs/generated/SETTINGS.md](docs/generated/SETTINGS.md#retired-keys--已退役的設定)。

| 區段 | 退役版本 | 設定 |
| --- | --- | --- |
| `<ActuatorFixes>` | 2.22.9 | damage |
| `<BoardFixes>` | 2.22.9 | lives, layers, risk, paths, events, deadletter, damageboard, jobs, shadowappraise, helmhold, poststakes |
| `<Board>` | 2.22.9 | claims |
| `<CareFixes>` | 2.22.9 | treatbackoff, errandlapse, surgeryroster, lendroster, huskroster, bedrange, dragpath, selfloan, effectcheck, missingwhy, nobedcall, postbattlecare, careplan, explicitstakes, rescueboard, evaccarry, casualtymachine |
| `<CombatFixes>` | 2.22.9 | standaside, gatecache, encounterteam, stayinside, stayholes, muzzlelanes, playerguard, turretlane, lanerescue |
| `<DamageFixes>` | 2.22.9 | realclocks, fireclock, teamleased, openoffers, leakmemory |
| `<GearFixes>` | 2.22.9 | combatgear, rating, firstpick, fairyield |
| `<HandoverFixes>` | 2.22.9 | endcause, budget, worthagain, watchdog, selected, backlogall, backlogspeaker, claimspecs |
| `<HomeFixes>` | 2.22.9 | surplus, stationstock, stationtidy, departure, loop, watch, playerfirst, fabseen |
| `<IncidentFixes>` | 2.22.9 | boarding, extract, turretfirst, breach, fire, waterparty, survey |
| `<KnowingFixes>` | 2.22.9 | catchup, alerttell, parasite, stale |
| `<MachineFixes>` | 2.22.9 | shipmode, botmachine, leasemachine, mirrors |
| `<MindFixes>` | 2.22.9 | statescale, coverclass, noguess, cjkspace |
| `<RuntimeFixes>` | 2.22.9 | slicer |
| `<ShipFixes>` | 2.22.9 | ballastsinking, airneed, playersuit, outsideedge, evacuate, suitdeadline |
| `<StationFixes>` | 2.22.9 | suitlead, gunpost, recall, contentcache, perf, track, sonarhide, stowfire |
| `<Dispatch>` | （自己的說明） | margin |

2.22.10 從退役表拿掉（D-10.23）：2.22.2 隨 2.21.3 戰鬥補丁一起退役的十二個 `<CombatFixes>` 設定（meleeassist、assistrange、meleestick、callback、
callbackhurt、standoff、standoffrange、backoff、flank、flanktime、retarget、holdsee）和 `<Dispatch enabled>`。舊檔還寫著的，改成一般的「不認得的屬性」
警告，每次載入每個設定一行。

---

## [2.22.10] - （發布日期）

整併，2.22 的最後一版。只有一個新行為：**出港召回**在任何哨站都有，而且是工作板工作，沒回船的人都點名並說明原因。其他都是把 2.22 這條線
整成一體：每條跨版本的規則都有會失敗的檢查，文件依船上系統重寫、部分從程式產生，2.22.9 暫留的還原開關也做了決定。
**玩家算人手但從不被指派。你的命令永遠優先。**

**測試：只有靜態檢查，從沒在遊戲裡跑過。** 一個契約步驟（C0）、四個工作包（K1-K4）和一次整合，每一步都通過 pre-commit 的選定檢查；
沒有完整的 check-all（擁有者的規則）、沒有測試伺服器、沒有單元測試、沒有遊玩。

### 更正
- F-28（2.22.7 和 2.22.8 的「D2 仍未達成」）已經在 2.22.9 的「更正」裡更正；那兩段現在原文搬到 `docs/history/CHANGELOG-2.22.zh-TW.md`。
  沒有其他要更正的。

### 你會注意到
- **出港召回**（`<Departure recall="true" recallwait="90">`，新）：玩家在船員潛艇的駕駛台待一陣子後，停靠任何哨站或自己的站時，在船外的每個船員 NPC
  都會拿到一件釘住的工作板工作回船。照玩家命令做事的 NPC 只點名、不移動；正在做救命工作的 NPC 有寬限時間。`recallwait` 秒後，沒回來的人點名一次並說明
  原因（倒下了、受傷、被命令了、走不到、在救人），離港時還在外面的人也會點名。關掉：任何地方都不召回、不點名（原版）。
- **原因用你的語言說。** 為什麼沒人來（工作板的拒絕、水中救援隊、手術、駕駛台）改用三種語言的行 id，不再是繁體中文文字。
- **B 批暫留。** 擁有者還沒在 2.22.8 或 2.22.9 玩過一回合，所以 48 個暫留的還原開關一個都沒退役；每個的原因寫在 `Fixes.Retired.cs`，分頁是
  進階（暫留，2.23 決定），ROADMAP 2.23 列出它們。五個改成功能開關（`stationadvice`、`endtags`、`widthfold`、`stationpatient`、`armoryammo`）。
- **`cwp_config import`** 不再把舊版的出廠預設值當成你的選擇（依檔案的 `version` 比對）。
- **`<Integrations neurotrauma>`** 現在只關掉轉接的額外部分（症狀別名、危害來源）。Neurotrauma 下 CWP 的手術、血型、器官和意識，跟以前一樣依
  Neurotrauma 有沒有載入，開關開或關都一樣。

### F3 要看什麼
- `[CWP 出港]`：召回（誰在外面、誰有寬限、玩家只點名）、誰沒回來和原因、離港時誰還在外面。
- 回合報告多了「出港」（`召回 n 次、回船 a 人、沒回 m 人（…）、離港時在外面 l 人`），「效能」多了「計時器」（錯開的計時器、同一幀最多幾個），
  「庫存」多了重算時間。RESULT 多了 `recalls recall_back recall_missing recall_left recall_unknown timers_peak why_none invariant_fail`。
- 新的自檢群組（只在失敗時印）：不變式（每個租約都有工作種類規格、沒有人在有生命工作沒人做時拿休息租約、沒有派工超過風險上限、玩家身上沒有租約）、
  出港、計時器、文字。

### 給開發者
- 文件：README 依船上系統重寫；`docs/generated/SETTINGS.md`、`MACHINES.md`、`F3-TAGS.md` 由 `tools\inspect.ps1 docs` 產生（從不手改）；
  這份 CHANGELOG 拆到 `docs/history/`（段落原文搬過去）；ARCHITECTURE 有完整的 A 清單、分層、V1-V14、主機檔案、單一寫入者和出港狀態機；
  `workshop/github-about.txt` 是儲存庫的說明。
- 四個新的 pre-commit 檢查：DOCGEN（產生的文件等於程式；手寫文件提到的設定存在；A 清單對得上程式；模組轉接和參考資料完整）、TEXTS（三種語言、
  同樣的 id、佔位符、家族）、HISTORY（搬過去的段落和標籤逐位元組相同）、STEAM（工作坊文字最多 7,800 位元組、預覽圖最多 1 MiB、GitHub 說明最多
  350 個字元）。
- `tools/digest.py` 讀得懂 2.22.9 和 2.22.10 的回合行和 RESULT 欄位。
- D10 寫下來了：「固定」狀態（玩家命令、倒下、停靠、附近有敵船）和每個狀態機的一個「平時」狀態不受狀態逾時規則限制；出港狀態機各有一個。

### 已知問題和近似（→ 2.23）
- 48 個暫留的還原開關，以及只有它們還在跑的程式（ClaimBook、2.20.7 的門工作、`BoardJobs.Legacy`、`WeldWatch`、反應爐燃料差事）等擁有者玩一回合。
- 優先順序登記表、哨位用真正的原版命令、CombatGear 包裝是 2.23（不在 2.22）。
- 截圖和示範段落需要擁有者（清單在 `workshop/README.md`）。
- A-10.1 到 A-10.8 是 2.22.10 的近似（ARCHITECTURE）。
