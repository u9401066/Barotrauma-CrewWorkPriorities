# 其他模組的物品

[English](MOD-ITEMS.md)

CWP 沒有物品名單。遊戲載入完成後，它會讀每個啟用中套件（原版和每個模組）裡每一件物品的定義，
照物品「能做什麼」分類：看它的元件、標籤、狀態效果、配方和治療資料。模組的步槍、繃帶、潛水衣、櫃子，
只要作者照原版定義同類物品的方式寫，bot 就會像用原版的那一件一樣用它。

這一頁逐項說明：CWP 看什麼、不用設定就能用的有哪些、怎麼自己補上或修正、哪些不是自動的。
設定在 `priorities.xml`，醫療知識在 `medical.xml`，兩個檔案裡都有完整的中文說明。文中提到的主控台指令，最後一節有整理。

**CWP 從哪裡知道模組物品能做什麼？你可以改哪些？**

```mermaid
flowchart LR
    PK["啟用中的套件：<br/>Vanilla + 每個模組"] --> DF["物品定義：元件、標籤、<br/>狀態效果、配方、治療資料"]
    FX["ContentFixes：在記憶體裡修正<br/>（每台有 CWP 的電腦）"] --> DF
    DF --> CL["照能做什麼分類：武器、藥品、<br/>工具、潛水裝、電力、收納"]
    MX["medical.xml：每個模組一段 Pack mod=…、<br/>Avoid 條目"] --> CL
    NT["Neurotrauma 的外掛<br/>（啟用時才讀）"] --> CL
    PS["priorities.xml／settings.xml：<br/>Weapon、Carry、Wear、Job"] --> CL
    CL --> WK["施工能力、相容耗材"]
    CL --> BT["bot 的判斷<br/>（伺服器或單人遊戲）"]
    CL --> RP["cwp_catalog、cwp_medical、<br/>cwp_meditems、cwp_compat"]
```

## 所有地方都適用的規則

- 設定裡凡是寫 `items` 的地方，每一項都可以寫物品 ID 或標籤。對不到任何已載入物品的會列為設定警告
  （主控台、`cwp_status`、`cwp_catalog` 的「設定警告」段落）。
- `<Carry>`、`<Wear>` 的 `mod="A,B"`、`notmod="A,B"`，以及 `medical.xml` 的 `<Pack mod="A,B">`，寫的是模組清單上的名稱（不分大小寫）、
  工坊編號（改了名字也不變），或 CWP 認得的模組在 `integration.xml` 的 `key`（`neurotrauma`）。原版核心套件的名稱是 `Vanilla`。
- bot 只從自己的船上拿東西：主艦，以及對接在主艦上、同一隊的船（接駁艇、無人機）。
  不拿別人手上的、不拿貨運任務的貨和商店的貨，也不從前哨站拿；唯一的例外是照顧自家哨站（第 10 節）。
- bot 的判斷在模擬 bot 的那一端執行：伺服器，或單人遊戲。修正寫錯的定義（第 9 節：防護、技能加成）在每台有 CWP 的電腦上都會做
  （PvP 和教學除外，那裡 CWP 不插手），
  所以用戶端的說明欄也顯示改正後的數字；只有滅火器加上的效果在伺服器上算。

## 1. 醫療物品

**CWP 看什麼。** 每一種病症能用什麼治，CWP 從四個來源整理：

1. **`medical.xml`。** 每個模組一段 `<Pack mod="…">`，只在同名套件啟用時才讀。裡面寫的是模組在程式裡處理、
   物品上看不出來的治療（Neurotrauma 的石膏、引流、開刀），對物品宣告的修正，以及下面提到的其他條目。
   出貨的檔案有 Vanilla、Neurotrauma CS、Deep sea Warfare、Artifacts and Ruins Enhanced、NT Medical Records、
   NTCS Mission Expansion、NTCS Gene Adaptation 這幾段；2.21.1 加上 Enhanced Armaments、EK Mods - Definitive Edition、
   Improved Husks、Barotraumatic。
2. **Neurotrauma 本身**（有啟用時）：遊戲進行中從它的外掛讀出縫合和引流能處理什麼、它的血袋、
   能復位脫臼的扳手。Neurotrauma 套件的物品、向它登記的附加模組的物品、它用程式處理的物品，都算 Neurotrauma 自己的。
3. **物品自己的宣告**（`SuitableTreatment`，寫病症 ID 或類型）：原版 bot 用的就是這份資料。
4. **物品自己的效果**（自動判讀，`<Medical derive="true">`）：沒有宣告、也沒有條目的物品，照原版健康介面使用它的方式去讀。
   它的 `OnUse`、`OnSuccess`、`OnTreatment` 狀態效果在病人身上（目標是 `UseTarget`、`Limb` 或 `NearbyCharacters`）
   降了多少（有持續時間的乘上秒數），就是它在原版尺度上的療效，最多 100；它加上的有害病症會扣分。

**怎麼排先後。** 原版的急救會替正在處理的病症，把拿得到的物品逐一打分數。CWP 依每個病人、每個部位修改這份清單。
同一個物品對同一個病症在 `medical.xml` 有條目時，條目（連同它的條件）取代物品自己的宣告。物品分成四種，由高到低：
`medical.xml`、Neurotrauma 自己的、只宣告自己套件或原版病症的物品；再來是**其他模組的物品**
（宣告治療「別的模組定義或覆寫的病症」，例如 Neurotrauma 改寫了出血之後，任何宣告治出血的物品）；最後是**自動判讀**的物品。
同一個病症、bot 拿得到排名較高的物品時，較低的那個得分最多只有那個物品的 `foreignweight`（0.6）或
`derivedweight`（0.5）倍。拿不到更高的時候，照它自己的分數用。

**技能門檻。** `medical.xml` 寫了 `skill="medical:40" strict="true"` 的條目，只有技能夠的人才用
（病人身上有 `eased` 列的狀態時，只要 `easedskill`）；`medic="true"` 的條目只有醫官或代理醫官用。
自動判讀的物品如果元件有 `RequiredSkill`，一樣當成 strict：只有原版擲骰一定成功的人才用。
一個元件要好幾種技能的不自動判讀：原版的擲骰取平均，只看一種保證不了成功。
治療前的前置步驟（上石膏前先包繃帶）只給「那個物品自己的技能檢定一定過」的人做。
只有宣告的物品沒有額外門檻，照原版自己的擲骰。2.22.10.2 起，`<Treat>` 沒寫技能時讀物品自己的 `SkillRequirementHint`；
`medical.xml` 只留比較嚴或其他技能的值（`cwp_medical` 印出新舊對照表）。

**發現某種治療沒效**（`<Medical learn="true">`）。CWP 的 bot 每用一次藥，`settle` 秒後（預設 8；藥效有持續時間的等到結束，
最多 30）判斷一次。病症比「照它自己的走勢會到的程度」再多降了強度的 5%（至少 1），或物品已知會產生的狀態出現了，就算有效。
同一個物品對同一種病症，在兩個不同時間點都沒效（而且從來沒有效過），這一局就不再用它治那種病症。
同時有兩種藥用在同一件事上、中間病人又受傷、使用的人可能沒通過物品的技能檢定、或物品是可重複用的裝置時，這一次不下結論。

**小傷先觀察**（`<Watch>` 設定；條目 `<Watch affliction below turns within recheck unless>`）。
只有 `medical.xml` 列出的病症會先觀察、不用藥；出貨的條目都在 Neurotrauma 那一段。觀察中的傷只要到了 `below`、
正在上升、照趨勢 `within` 秒內會到 `turns`、`recheck` 秒內沒有變小，或病人危急、倒地、是護送任務的乘客、
（`players="false"` 時）是玩家，就馬上治療。

**最後幾份藥的保留**（`<Watch reserve="1">`）。船上某種藥只剩這麼多時，只給危急、倒地、照 Neurotrauma 生命徵象算嚴重、
玩家下了急救命令，或是傷現在不是「正在自己好」的病人：不在名單上、到了 `turns`、正在上升、`within` 秒內會到 `turns`、
`unless` 成立，或是沒在變小。可重複用的裝置不算。

**禁用清單**（`medical.xml` 裡的 `<Ban item why store loot>`，`priorities.xml` 的 `<Bans>`）。禁用的物品，任何 bot 都不用、
不拿、不帶、不補、不做、不開口要，船上有幾個一律算 0（禁用的畫皮解藥也一樣：不算解藥、不數、不做、不拿）。商店不再賣（`store`），回合開始不再放進櫃子（`loot`）。
已經有的不會刪除：每回合主控台列出它們在哪裡，醫官缺材料時可以拿去分解。禁用不會把物品從遊戲裡拿掉、不會隱藏製造機配方，
也不管起始物資箱、職業初始裝備、怪物掉落和任務獎勵。沒載入的物品，這一行不套用，也不算警告。
`<Avoid item limb why>` 只是不拿它來治療（寫了 limb 就只限那個部位），物品的其他用途照舊。

**製作和分解藥品**（`<Medical craft chains salvage salvagemax salvagewait>`）。平時有空的醫官會做不夠的東西：
整備清單的醫療用品（`medical.xml` 裡不用開刀的條目，數量看每一行的 `kit="N"` 或 `<Medical kit>`；
裝了 Neurotrauma 時還有血庫要的空血袋和卡匣），以及病人現在需要、船上卻沒有的藥。配方就是製造機自己的配方。
缺的材料會先做出來（只往下一層），或把 `<Salvage item tag keep>` 列的東西（或禁用的物品）拿去分解。
不管有沒有列，這些一律不拆：武器、彈藥、工具、潛水裝、氣瓶、電池、穿戴的、要用電的、能裝東西的、藥品（禁用的除外）、
任務物品、商店的貨、珍貴工具、任何人帶在身上的，以及底價超過 `salvagemax` 的。

**依類型，以及照物品自己的效果驗證**（2.21.1）。原版的 `ReduceAffliction`（以及 Neurotrauma 程式呼叫的原版 `ReduceAfflictionOnLimb`）
同時比對病症的 ID 和類型，所以降 `burn` 的物品也會降所有類型是 `burn` 的病症（Enhanced Armaments 的 Ignis Latex 燒傷、EK 的凍傷）。
`<Treat item="ointment" type="burn" from="2" forbids="burn:50" …/>` 會套到那個類型的每個病症，但不包括 ID 就是 `burn` 的那個、
`except="…"` 裡的、被 `<Ignore>` 的、症狀，以及那個物品已經有自己一行的病症；`cwp_medical` 列出每一行套到哪裡。
`<Medical verify="true">` 時，物品的宣告照它自己（原版施用方式下）的效果驗證：效果不降的宣告不用；效果只作用在使用者身上的
（`target="Character"` 的效果，例如 UNSC Hemostatic Foam）只用在自己身上；兩種都不會被說成缺藥。Neurotrauma 程式處理的物品算有根據。
`cwp_medical` 的「宣告不實」列出全部。`<Ignore>` 也表示 bot 不會只為了那個病症用藥。會自己傷到旁人的物品（對附近的人一直有效果的，
例如 Ignis Latex Canister）不會被當成藥品收納；`<Hazards emitters>` 開著時它會被當成船上的來源：沒人收它、搬它，也不在它旁邊拿藥。

**自己補上或修正。** 把條目寫在以模組命名的那一段裡，名稱照模組清單上顯示的：

```xml
<Pack mod="Imaginary Medkits">
  <Treat item="imaginary_splint" affliction="fracturedextremity" effect="40" skill="medical:30" strict="true" kit="false" />
  <Treat item="imaginary_gel" affliction="bleeding" from="999" effect="1" note="宣告了但沒效" />
  <Derive item="imaginary_salve" affliction="burn" effect="30" />
  <Derive item="imaginary_tonic" use="false" why="會讓人睡著" />
  <Avoid item="imaginary_powder" why="用在人身上會爆炸" />
  <Watch affliction="imaginary_rash" below="20" turns="40" within="60" why="會自己好" />
  <Ban item="imaginary_pill" why="在 Neurotrauma 底下什麼都不做" store="false" />
</Pack>
```

`from="999"` 等於取消物品的宣告（條目取代宣告，而且永遠達不到）。`<Treat>` 可以讓任何物品被使用，不管有沒有自動判讀；
`<Derive>` 只能修正或關掉自動判讀用上的物品。每種條目的完整屬性寫在 `medical.xml` 最上面。

**限制。** 自動判讀不採用下列物品，並在 `cwp_meditems` 說明原因：Neurotrauma 用程式處理的、健康介面不能用的、武器、爆裂物、
標了 `poison` 的、不是醫療用品的（沒有 `medical`、`chem`、`syringe` 標籤也不在醫療類：食物、植物、種子）、
要先裝東西才有作用的、只作用在使用者自己身上的、一個元件要好幾種技能的、效果要靠判斷不了的條件的
（它治的病症的門檻，例如 `lt 75`，也算；只讀「有」和「沒有」）、會留下不會自己退的增益或防護的、
興奮劑之類（增益比療效多）、副作用達到療效一半以上的（不會自己退的副作用算兩倍）。病症正在自己好的那一段不用它
（從 0 起、照病症定義裡會讓它下降的範圍；到最大值都會自己退的就完全不用），病症的模組不讓 bot 治的（治療門檻比最大值高）也不用，
不管寫的是名稱還是類型。自動判讀的物品只有 CWP 自己的 bot 會用，不列入整備清單、不會被製作、也不會被說成「缺這個藥」；
關掉的設定重新載入後就從每個人的清單上消失。`<Carry treats>`、`<Need treats>` 只在「有宣告治療」的物品裡找替代品。
開刀、病床、多步驟處置只來自 `medical.xml` 的條目（出貨的是 Neurotrauma 的）。

**其他模組的手術包和器械（2.22.10.2）。** 有 Neurotrauma 時，醫官照 Neurotrauma 的認法算手術包（`NtBridge.KitCarried`：它自己的
`surgerykit`，以及 Neurotrauma 接受的模組手術包，例如 Medkits Assorted 的，Ref R157）。手術包的工具讀自 Neurotrauma 的按鈕表，
手術器械讀自 `surgerytool` 標籤（沒有標籤的用 `<SurgeryRules lockalso>` 補）。模組宣告的鍵對不上已載入的病症時（Enhanced Armaments
用逗號接起來的鍵），改從物品的效果推。每一件都經過同一條物資規則（上鎖、碼頭另一側、站方的、危險源旁、別人手上），
模組的上鎖櫃子和原版的一樣被尊重。

## 2. 武器和彈藥

**CWP 看什麼。** 有 `RangedWeapon` 或 `MeleeWeapon` 元件的物品算「像武器」。戰鬥值（元件的 `combatpriority`）
至少 `<Armory mincombat>`（30）、而且不是投擲物（`Throwable`）的才會配發。遠程武器照戰鬥值排名；
近戰武器取戰鬥值和「依實際攻擊算的分數」中較高的：割傷、燒傷全算，出血算一半，暈眩每秒算 20，其他算四分之一；
一半看每擊、一半看每秒，最多 49，排在槍後面。彈藥是武器自己的 `RequiredItem(s) type="Contained"`
（照原版的讀法：`items`、`item`、`identifiers`、`tags`、`identifier`、`tag`，以及 `excluded…` 排除清單），
再篩成彈匣槽放得進去的（篩完還有剩才篩）。沒有寫的遠程武器，從彈匣槽推測彈藥，跳過配件槽（手電筒、瞄準鏡）。

**不用設定就能用的。** 任何模組的武器都會在被登艦時配發、平時當常備武器（有 `<Arm>` 的 profile），陪同出艙的人也會帶。
槍的價值看補給：裝著彈、身上的備彈、船上還拿得到的彈藥。一個彈匣的強槍比不上彈藥充足的弱槍，
空槍又沒東西可裝就毫無價值。彈匣照裡面剩的子彈算，打空的不算；裝在同一把槍彈匣裡的子彈不另外算成備彈。

**分級（2.25.0）。** `<Sidearm peace="sidearm">`（預設）時，一把武器是平時帶著、留在軍械庫還是不碰，看它自己的定義，不看是哪個模組的：

| 分級 | 是什麼 | 什麼時候帶 |
| --- | --- | --- |
| 隨身（sidearm） | 單手拿、放得進背包格的槍；標了手槍、雙手瞄準的也算 | 一直帶著，上好膛，備 `ammo` 份彈藥 |
| 重火力（heavy） | 雙手拿、放不進背包格，或單手但有衝鋒槍（戰鬥值 75 以上）、霰彈槍（一發 80 傷害）的威力 | 敵人登艦、哨站遭襲、陪同或自行出艙、敵船接近（`heavyfor`），或玩家下令迎戰；之後連彈藥放回去 |
| 特殊（special） | 平常的子彈會爆炸（200 px 以上）、打穿牆或點火；電擊用；幾乎沒有傷害；戰鬥值 0 | 只有 `<Arm items>` 指名或玩家自己交給他 |
| 近戰（melee） | 沒有遠程元件 | 沒有槍的時候 |

槍吃得下一般子彈時，就照一般子彈算：槍管下掛榴彈發射器的步槍還是步槍。`cwp_weapons` 列出載入的每把武器的分級和原因；
`tools\inspect.ps1 weapons` 不用開遊戲，替裝了的每個模組列出同一張表。

**砲塔彈藥。** 砲塔的裝填器是連在砲塔上、砲塔的連線規則允許的容器；能放進這些容器的就是它的彈藥。
有人在操作的砲塔彈藥不到半滿時，有空的船員會送彈過去，砲手最多等 25 秒。平時 `<AmmoStock>` 照顧能放
「標了 `ammobox` 的物品」的裝填器：用剩的補滿裝著的彈藥箱、把打空的（低於 `<Gunnery lowammo>`）換成九成以上的、
合併剩的、用任何「吃空彈藥箱（耐久 10% 以下）」的配方回收空箱、只有 `make="auto"` 而且沒有空箱可回收時才用材料做新的、
每個裝填格保留 `reserve` 箱，並把空的補給箱拿去分解機拆掉（`scrapcrates`）。

**留給大傢伙的彈藥（2.26.0，`<PreciousRounds>`）。** 原版永遠先裝 `botpriority` 最高的，不管外面是什麼；「裝填物品」指令則拿最近的。
符合下面一項的彈藥，CWP 留給 BOSS 或敵船：每一種做法都要用到 `category="Material,Alien"` 的物品（剛素、攝魂礦、雷素、燃素；
再往下一層也算，例如核彈）；或者一發的價錢是同一種裝填器裡最便宜、不用藍圖就能做的那一發的 4 倍以上，而且一箱（一發）250 馬克以上。
一發占一箱多少，從箱子的 `OnUse` 效果讀（`condition="-0.5"` 就是 200 發）。`botpriority` 0.5 以下的照舊，最後才裝。
BOSS 或敵船在的時候、船上沒有普通彈的時候（打仗時要砲裡不到一半）、打仗時砲快空了而它明顯比普通彈近的時候、或玩家自己放進去時才用。BOSS 來時，船員會特地去拿
`botpriority` 大於 1 的；沒設的，要比上面那種最便宜的一發打得重 1.1 倍以上（傷害加爆炸一起算）。爆炸半徑 1,000 px 以上當作核彈：
沒設 `botpriority` 就照原版核彈的 0.2。模組的普通彈什麼都不用設；便宜的彈被留著時，是它的價錢比普通彈高太多。

**射擊規則從武器上讀什麼。** 槍口位置和角度、原版隨技能變化的散布、子彈自己的散布和彈丸數、即時命中的射程、
`friendlyfire="false"`（這種子彈會穿過隊友）、能穿透幾個目標、裝填中的子彈最大的有傷害爆炸範圍。
每發間隔 0.25 秒以內的武器改成點放，一次 3 到 6 發，看技能。射擊錐至少有 `<CloseCombat minhit>`（0.15）
落在敵人身上才開槍，除非敵人在 2.5 公尺內或抓住了自己。近戰揮擊照武器的攻擊距離算。

**自己補上或修正。** 寫在 `<Armory>` 裡（或 `priorities.xml` 的最外層）：

```xml
<Weapon items="somemodrifle" score="80" ammo="somemodmagazine" />
<Weapon items="somemodflaregun" exclude="true" />
<Weapon items="somemodspear" weapon="true" />
<Weapon items="somemodpistol" tier="sidearm" />
```

`tier` 可寫 `sidearm`、`heavy`、`special`、`melee`。某個模組的修正也可以用同樣的元素寫在 `Integrations/<模組>/integration.xml`
隨 CWP 附上；玩家自己的更正（下面）蓋過它，settings.xml 又蓋過兩者。

`<Arm items="…" prefer="list">` 讓某個 profile 只拿這些武器，並照列出的順序挑。

**限制。** 要 ID 卡才能開的櫃子裡的武器，只會由打得開的人拿出來發。推測的彈藥可能猜錯，`cwp_catalog` 會標「推測」。
不吃任何 `ammobox` 物品的裝填器（電磁砲彈、深水炸彈）戰鬥中照樣有人送彈，但平時不補庫存。

## 3. 工具和維修

**CWP 看什麼。** 工具標籤：任何已載入物品的 `Repairable` 會要的標籤，加上 `weldingequipment`、`cuttingequipment`、
`fireextinguisher`、`handlocker`、`mobileradio`、`wrenchitem`、`screwdriveritem`、`wrench`、`screwdriver`、`crowbar`。
焊槍燃料看 `weldingtoolfuel`，電池看 `mobilebattery`，燃料棒看 `reactorfuel`，滅火器架看 `extinguisherholder`。

**不用設定就能用的。** 預設的 profile 用標籤 `wrenchitem`、`screwdriveritem` 帶扳手和螺絲起子，所以有這些標籤的模組工具都算。
其中修得比較快的（`addedrepairspeedmultiplier`）優先，兩個標籤都有的一件工具可以取代兩件。

**自己補上或修正。** `<Carry>`、`<Wear>` 可以寫 ID 或標籤：

```xml
<Carry items="weldingtool,weldingequipment" count="1" prefer="performance" upgrade="true" fill="weldingtoolfuel,mobilebattery" priority="44" />
```

- 沒寫 `prefer` 時，`items` 裡越前面的越優先；`prefer="value"` 改成看價格和品質。
- `upgrade="true"`：船上有明顯更好的就去換，舊的放回新的原本的位置（穿戴的：穿著潛水裝、或裝了東西的包包時不換）。
- `fill`：工具裡要裝的東西。只用這件工具裝得下的（燃料焊槍裝燃料罐、電焊槍裝電池）。裡面沒有一個高於
  `fillmin`%（10）時更換，換上的至少 `fillmin`+1、也至少 50%。
- `<Precious items="…">`：只在危急時才拿的工具。珍貴工具要用 ID 寫在 `<Carry>` 裡才算數。

**為什麼有些工具要寫 ID。** 標籤是所有帶這個標籤的東西共用的：模組的噴射背包、修補包也帶 `weldingequipment`，卻補不了破洞；
`cuttingequipment` 也包含遠古武器。使用 `prefer="performance"` 時，第一個 ID 指定基準工具。只比較可攜帶、施工方向相同且接受指定耗材的工具。評分考慮船體施工量、對應品質加成、射程和可讀的耗材消耗率。燃料剩餘量只影響初次選取與補給。
`fill` 請寫 `weldingtoolfuel`，不要寫 `weldingfuel`：EK 的金屬泡沫罐標籤是 `weldingfuel`。
`catalog.txt` 的「工具」段落列出每個標籤包含哪些物品。

**限制。** 太廣的標籤會拉進不對的東西，這時改寫物品 ID。補貨只在船上進行。

## 4. 潛水裝和氧氣

**CWP 看什麼。** 原版的標籤：`deepdiving`（潛水衣）、`lightdiving`（面罩）、`diving`、`oxygensource`（氧氣瓶）、
`refillableoxygensource`（架子能充的氧氣瓶）、`scooter`（助推器），以及原版算出來的裝備抗壓能力。

**不用設定就能用的。** 挑潛水衣先照原版的深度規則，再看走過去的距離；氧氣瓶快空、或放在淹水房間的會多算成本。
身上的氧氣瓶快空、或照目前用量一分鐘內會用完時就換。在水裡，bot 不會下到比身上裝備的抗壓能力減掉
`<Hazards depthmargin>`（50 公尺）更深的地方。任何模組的助推器，有電時都會在 CWP 的路線上使用。

**玩家留著的。** 船上有玩家沒穿潛水衣時，最貴的 `deepdiving` 潛水衣（每位這樣的玩家一件）排在 bot 的最後選擇
（只是成本，不是禁止）。

**自己補上或修正。** 沒有要設定的；模組的潛水衣需要原版的標籤。`<Readiness>` 的 `<Need>` 可以改出港前整備要數哪些東西。

**限制。** 沒有這些標籤的裝備，CWP 不當成潛水裝。面罩永遠擋不了水壓。

## 5. 電力

**CWP 看什麼。** 電池看 `mobilebattery`，充電座看 `batterycellrecharger`，氧氣瓶架和製氧機看 `oxygentankrefiller`。

**不用設定就能用的**（`<Recharge>`）。平時有空的 bot 會找任何可以拿起來的裝備（不是包包），裡面的氧氣瓶或電池低於
`below`%（60）時，換上一個九成以上的，把用過的拿去充電座或氧氣瓶架。身上帶著、電池槽是空的裝備會裝上電池。
櫃子裡用過的氧氣瓶和電池，由收納搬到充電座。

**自己補上或修正。** 在 `<Carry>` 寫 `fill="mobilebattery"`，工具就會一直有電。

**限制。** 只換標了 `refillableoxygensource` 的氧氣瓶和標了 `mobilebattery` 的電池；沒有對應標籤的充電座和架子不會用。
船上的大電池是原版的「充電」指令（`chargebatteries`，電工的 `<Task>`）。

## 6. 收納和整理

**CWP 看什麼。** 自己船上可以互動、標了 `container`、`locker`、`crate`、`cargocontainer`、`suppliescontainer`
或 `weaponholder` 的容器就是收納櫃（放在貨架或棧板上的貨箱也算：櫃子都放不下的就放那裡；任務的貨箱不算；躺在櫃子裡的 `mobilecontainer`（工具箱、醫療箱）也一樣）。每個櫃子屬於一區：先看房間名稱（`med`、
`reactor`/`engine`/`electrical`、`command`/`bridge`、`airlock`/`dock`、`armory`、`cargo`/`stowage`/`storage`），
再看同一間的設備（製造機、分解機、反應爐、引擎、導航台、對接口，以及標了 `medcontainer`、`toxcontainer`、
`divingsuitcontainer`、`oxygentankcontainer`、`weaponholder`、`securecontainer`、`ammoboxcontainer`、
`railgunammocontainer` 的容器），都沒有就跟 `range`（6 公尺）內最近的設備同一區。

**什麼放哪裡。** 物品照它是什麼分區：藥品和醫療類 → 醫療區；潛水裝和氧氣 → 出入口；武器 → 軍械；
工具、焊槍燃料、材料 → 工作檯；燃料棒、電池、燃料、電子零件 → 工程區；砲塔彈藥和認得的武器的彈藥 → 軍械。
原版容器的標記仍然優先，分區決定一般櫃子放哪一個。

**收不好的東西。** 原版的整理不撿「沒寫該放哪個櫃子」的物品（大部分模組物品都是）。`<FloorSweep>` 會把這些，
以及其他在地上放超過 `settle` 秒的東西，收進該區的櫃子。它跳過標了不要整理或要拆解的、接了線或固定住的、
彈藥架還有空位時的砲塔彈藥、著火或淹水過半的房間；同一種物品連續失敗三次，20 分鐘內不再試。
空彈藥箱和空補給箱歸 `<AmmoStock>` 管。它的報告會列出沒有櫃子放得下的東西（例如潛水衣櫃全滿）。

**限制。** 沒有收納標籤的容器不算收納櫃。`cwp_storage` 列出每個櫃子屬於哪一區、為什麼。

**戰鬥用的護甲（2.21.3）。** 戰備換裝照 `<Wearable>` 的傷害修正，依這一場的敵人評單一部位的頭部、外衣、內衣（也能雙手拿著的，例如 Enhanced Armaments
的背心，照穿的位置評）；速度和武器技能算全身加總。身上同時佔好幾個部位的護甲（整套制服，例如 Deep Sea Warfare 的 coalition enforcer uniform）不換。
限制：原版會把 `deflectprojectiles="true"` 的修正依子彈的 `penetration` 往 1 拉回（Limb.AddDamage），評分沒有算這個，所以面對穿甲槍（penetration 1）時，
偏轉型的戰術背心會被評得比一般背心好，排名可能顛倒。

## 7. 製造和分解

**CWP 看什麼。** 自己船上每台製造機會做的配方（從每個套件載入的）。要花錢的、只給叛徒的、還沒學會的、已經做到上限的配方不用。

**不用設定就能用的。** 全船一次只做一批，在最近、有空的製造機，用 bot 可以拿的材料（自己身上的、船上收著的、
留在製造機或分解機輸出格的）。會做的有：砲塔彈藥箱（第 2 節）、畫皮解藥（治 `huskinfection` 最好的物品，`<Husks craft>`）、
藥品（第 1 節）。技能不足會讓一批藥做超過 300 秒時，醫官不開工。分解只有醫官的拆材料（第 1 節）和空補給箱
（`<AmmoStock scrapcrates>`），其他都不拆。

**限制。** 不會買東西。分解機隨機產出的、要搭配另一個物品的、產出不是全新的，都不算是取得材料的辦法。

## 8. 其他模組的職業、profile 和指令

**CWP 看什麼。** 角色的職業 ID、角色名字，以及從每個套件載入的指令。

**不用設定就能用的。** 沒有 `<Job>` 對應的職業，照**主要技能**相同的已列職業做事（2.27.0；職業定義裡標 `primary` 的技能）：主要技能是武器的
用保安的 profile，是醫療的用醫師的。沒有主要技能，或沒有已列的職業有那項技能，才用 `<Default profile>`（`general`）。任何模組的指令都可以寫成
`<Task order="…">`；不存在的指令、回報類指令、`<ManualOnly>` 的指令會被拒絕並警告。
`cwp_catalog` 列出每個指令（來自哪個套件、能不能自動）和每個職業對應的 profile。

**自己補上或修正。**

```xml
<Job identifier="pilot" profile="gunner" />
<Profile id="diver" inherit="crew">
  <Task order="somemodorder" option="someoption" />
</Profile>
```

沒載入的職業寫了 `<Job>` 會保留，並警告一次；模組啟用後就生效。

**限制。** `disableunlisted="true"`（預設）時，屬於「profile 沒列的指令」的自動工作會被關掉；模組的指令要列出來才會做。

## 9. 執行時修正的定義，以及只回報不修的

**會修正的**（`<ContentFixes>`，只改記憶體，不改檔案；每項在主控台說一次，`cwp_compat` 也列得出來）：

- `wearables`：衣服、護甲（和身體部位）的防護，把病症 ID 寫在 `afflictiontypes`、或把類型寫在
  `afflictionidentifiers` 時完全沒作用；改放到正確的那一欄。原本就對的、兩邊都不是的不動。名稱欄不會被移空：
  唯一的一項移走時也留在名稱欄（原版把空的名稱欄當成「全部符合」，全身 `damage` 為 0 的生物會被當成不怕火）。
- `skillaliases`：技能加成寫成「沒有任何職業有的技能」時，照對照表（`medic=medical,…`）改正；
  只在對照到的是真的技能、而且這件物品還沒有那個技能的加成時才改。
- `extinguisher`：滅火器被其他模組覆寫、噴到人時不再撲滅身上的火時，補回原版的效果（被噴到的人燃燒每秒減 15）。

**只回報、不修的：** 沒有對照的技能加成（`cwp_compat`）；其他模組也改了同一個原版方法，C# 和 Lua 都算
（第一回合的 `[CWP 相容]`、`cwp_compat`）；Neurotrauma 版本的成員或 ID 對不上（每回合 `[CWP 相容] Neurotrauma …`）；
其他模組的醫療物品和自動判讀的物品（每回合主控台一行）；`medical.xml` 寫錯的 ID（`cwp_medical`）；
放在容器裡照樣放輻射的物品（`<Hazards aboard>`）。

## 10. 其他模組的潛艇和站點

- **砲塔：** 照原版「操作武器」指令找砲塔的方式找，加上連在每座砲塔的控制台（潛望鏡）；沒有連控制台的砲塔不會有人操作。
  每 10 秒重新掃描。
- **開刀用的病床**（只限 Neurotrauma）：有 `OnNotContained` 或 `Always` 效果、對 `NearbyCharacters` 給
  `medical.xml` 的 `<Station state>` 的物品就是病床，不看名稱；範圍就是那個效果的範圍，而且要在同一個房間。
- **櫃子：** 見第 6 節。**出口：** 有按鈕可以開、通往海裡的門和艙口，敞開的豎井（對接口的艙門不算，只有對接才會打開）。
- **對接的船**：同一隊、不是前哨站的，算自己船的一部分。
- **前哨站**永遠不算自己的船。在自家的 Home & Harbor 哨站（`<Home>`、`<Refuel>`），每台標了 `refuelableitem`、
  燃料槽允許 bot 補充的機器（製氧箱、發電機、任何模組的）都會有人補：用哨站自己的備品，只放機器自己的容器規則允許的東西；
  只有維生的換氧氣、船停靠在哨站時，才拿船上的，而且船上要留整備清單的數量。船上自己的這種機器預設只在船上缺氧時換（`<Refuel sub="critical">`）。
  NPC 前哨站不碰。

## 更正一件事

CWP 從物品的定義讀出它有什麼用，有時定義會誤導。把更正寫成你自己的檔案，放在 `ModConfigs/CrewWorkPriorities/facts/`，名字隨意、結尾是
`.xml`（資料夾和裡面的 `example.txt` 會在你第一次當主機或開始一回合時建好）。更新 CWP 不會動到它，也可以把檔案給別人。由主機（或單人遊戲）在
載入設定和每回合開始時讀；`<Facts player="false">` 就不讀。

```xml
<Facts>
  <Weapon items="somemodrifle" score="75" tier="heavy" />
  <Pack mod="Imaginary Medkits">
    <Treat item="somebandage" affliction="bleeding" effect="40" />
  </Pack>
  <Role items="somemodkit" is="medical" />
</Facts>
```

| 元素 | 寫法同 | 誰優先 |
| --- | --- | --- |
| `<Weapon>` | 第 2 節 | settings.xml，再來是這個資料夾，再來是 CWP 附的 |
| `<Pack mod>` | `medical.xml`（沒寫 `mod`：一直算） | 這個資料夾先讀：`Treat`、`Avoid`、`Derive`、`Ban` 等都是 |
| `<Role items is>` | 模組轉接宣告的角色：`medical`、`weapon`、`ammunition`、`armour`、`suit`、`valuable`、`tool` | 用這個資料夾的取代 |

讀不了的檔案略過並警告；不認得的元素、角色或 ID 也是警告，其他照算。

## 給模組作者的清單

要讓 bot 用你的物品：

- **藥品：** 寫 `SuitableTreatment` 宣告；或不寫，但效果用 `OnUse`/`OnSuccess` 的 `ReduceAffliction`、目標 `UseTarget`
  或 `Limb`，加上 `medical`、`chem` 或 `syringe` 標籤、能在健康介面使用、技能寫在元件上、副作用低於療效的一半。
  裝了 Neurotrauma 時，宣告治療它覆寫的病症，排名會在它自己的物品後面；`medical.xml` 裡有一段 `<Pack mod>` 就等於有人核對過。
- **武器：** `RangedWeapon` 或 `MeleeWeapon`，`combatpriority` 至少 30，並用 `RequiredItems type="Contained"` 寫明彈匣槽放得進的彈藥。
- **砲塔彈藥：** 彈藥箱加 `ammobox` 標籤；回收配方吃耐久 10% 以下的空箱。
- **工具、裝備、電力：** 原版的標籤（`wrenchitem`、`screwdriveritem`、`weldingequipment`、`deepdiving`、`lightdiving`、
  `oxygensource`、`refillableoxygensource`、`mobilebattery`、`scooter`、`fireextinguisher`），充電座和氧氣瓶架用
  `batterycellrecharger`、`oxygentankrefiller`。
- **收納：** 容器照第 6 節加標籤，物品放在正確的類別。
- **衣服：** 病症 ID 寫在 `afflictionidentifiers`、類型寫在 `afflictiontypes`，技能加成寫真的技能。

## 給玩家的清單：某個物品沒人用，怎麼查

**bot 一直不用某個物品：要依序打哪些指令？什麼時候可以停？**

```mermaid
flowchart TD
    S["物品沒人用"] --> M1["1 cwp_meditems 關鍵字<br/>（醫療物品）"]
    M1 -->|"看得到種類或原因：禁用、<br/>不用來治療、療效、技能"| FX
    M1 -->|"不是醫療物品，或沒寫原因"| M2["2 cwp_catalog → catalog.txt"]
    M2 -->|"工具"| TK["確認施工方向、口袋、耗材與工作保留"]
    M2 -->|"沒認出來、沒有彈藥、<br/>戰鬥值低於 30"| FX
    M2 -->|"認出來了"| M3["3 cwp_medical → medical.txt"]
    M3 -->|"宣告不實、ID 寫錯、<br/>生效中的禁用條目"| FX
    M3 -->|"沒問題"| M4["4 cwp_medreport"]
    M4 -->|"「沒效，這一局停用」"| FX
    M4 -->|"沒有"| M5["5 cwp_status、cwp_ready、cwp_storage、<br/>cwp_compat；cwp_trace 看每次換工作"]
    M5 -->|"還是不清楚"| RP["附主控台紀錄回報"]
    FX["停：找到原因了。改設定或資料<br/>（priorities.xml、medical.xml、Pack mod 名稱），<br/>把物品移開，或請模組作者照上面的清單改"]
```

1. `cwp_meditems 關鍵字`：符合套件、名稱或 ID 的每種醫療物品，它屬於哪一種（禁用、不用來治療、`medical.xml`、Neurotrauma、宣告、
   自動判讀）、療效多少，或為什麼不用，以及這一局學到什麼。
2. `cwp_catalog`：輸出 `catalog.txt`，有武器辨識（會不會配發、為什麼、彈藥和彈藥從哪裡認出來）、
   物品目錄（每個標籤有哪些工具、潛水裝、氧氣、電池、砲塔彈藥）、指令、職業和設定警告。
3. `cwp_medical`：輸出 `medical.txt`，每種病症能用什麼治、來自哪個來源，以及 `medical.xml` 的警告、生效和沒套用的禁用條目。
4. `cwp_medreport`：船員現在的傷病、其他模組的物品和學到的結果（「沒效，這一局停用」）。
5. `cwp_status`、`cwp_ready`、`cwp_storage`、`cwp_compat`；`cwp_trace` 會記錄每次換工作和原因。

常見原因：物品被禁用或寫在 `<Avoid>`；它自己的效果不降宣告的病症，或只作用在使用者身上（2.21.1，見 `cwp_medical` 的「宣告不實」）；
它放在船上的傷人來源旁邊；放在前哨站、上鎖的櫃子或別人手上；戰鬥值低於 30；沒有它的彈藥；
它是珍貴工具；它是最後一份、病人又不危急；傷正在觀察；這一局已經兩次沒效；bot 技能不夠；
`<Pack mod>` 的名稱和模組清單上的不一樣。
