# 原版注意事項

這裡記錄 Barotrauma 和 LuaCs 的一些行為。它們曾讓 CWP 出錯，或花了很多時間才弄清楚。內容來自反編譯遊戲
（除非另外註明，都是 1.15.33.2；1.15.34.1 沒有改到這些伺服器端程式碼）和實際測試。原版隨時可能改變，使用前請再確認目前的程式碼。[English](VANILLA-NOTES.md)

想自己看某個類別，可以用：`ilspycmd -t Barotrauma.AIObjectiveGoTo DedicatedServer.dll`

**這些筆記從哪裡來？CWP 的程式在哪裡碰到筆記描述的遊戲？**

```mermaid
flowchart LR
    subgraph N["筆記的來源"]
        OS["官方原始碼<br/>FakeFishGames/Barotrauma（優先）"]
        DC["反編譯安裝的 DLL<br/>（只用來對照，不放進倉庫）"]
        TL["實測和遊戲紀錄"]
    end
    OS --> VN["這一頁 +<br/>REFERENCES 的列"]
    DC --> VN
    TL --> VN
    VN --> CS["CSharp/Shared：所有 .cs，<br/>資料夾幾層都算"]
    CS --> LC["遊戲啟動時 LuaCs<br/>用自帶的遊戲版本編譯"]
    LC -->|"只有安裝的遊戲有的呼叫"| F1["Compilation failed：<br/>CWP 整個不載入"]
    LC -->|"只有 LuaCs 版本有的呼叫"| F2["遊戲中出現<br/>MissingMethodException"]
    LC -->|"兩邊都有"| OK["正常執行；Lua 模組到<br/>回合開始才裝補丁"]
    TB["build.ps1 用兩套參考組件建置、<br/>bindcheck.ps1、有差異的呼叫走 Compat"] -.->|"離線就抓到"| LC
```

**要依賴某一條筆記之前，要確認什麼？什麼時候先停下？**

```mermaid
flowchart TD
    A["筆記說原版會做 X"] --> V["記下它是哪個遊戲版本讀到的"]
    V --> R["重新讀那個類別：官方原始碼，<br/>或用 ilspycmd 讀安裝的 DLL"]
    R --> S{"還是一樣嗎？"}
    S -->|"不一樣"| U["先停下改程式：先更新筆記<br/>（和 REFERENCES 那一列）"]
    U --> C
    S -->|"一樣"| C["寫程式，註明出處（// Ref Rn）"]
    C --> G{"在回合裡看過了嗎？"}
    G -->|"還沒"| NS["在筆記裡寫明<br/>（像 2.22.4 那一節）"]
    G -->|"看過"| OK["筆記成立"]
```

## LuaCs

- **從 1.15.34.1 起，遊戲自己載入程式模組。** LuaCs 1.0.121 是工作坊的外掛（`PluginInfo.xml`），遊戲檔案裡已經沒有 LuaCs，
  所以遊戲更新不會再把它移除。遊戲更新後，請先執行 `publicize.ps1` 再執行 `check-all.ps1`；`tools/work/pub` 和遊戲版本不同時，檢查會失敗。
- **LuaCs 用自帶的遊戲版本編譯模組**，可能比安裝的遊戲舊（LuaCs 1.0.120 是 1.15.24，當時安裝的是 1.15.33.2；1.0.121 是 1.15.33.2，安裝的是 1.15.34.1）。
  只存在於新版遊戲的呼叫會讓模組無法編譯，而且**整個模組**都不會載入（2.6.0 就發生過）；只存在於 LuaCs 版本的，
  遊戲中會出現 `MissingMethodException`。所以每次都要用兩套參考組件建置，並執行綁定檢查。有差異的呼叫請透過 `Compat`。
- **`CSharp/Shared` 底下所有 `.cs` 都會編譯**，資料夾有幾層都可以。檔案順序不固定，所以靜態初始值不能讀取其他檔案裡的欄位。
- **舊檔案也會一起編譯**。搬移或改名後，如果安裝的模組裡還留著舊檔，同一個型別就會定義兩次。`install-to-game.ps1` 會移除舊檔。
- **LuaCs 會自動加入** `Barotrauma`、`Barotrauma.LuaCs`、`Barotrauma.LuaCs.Compatibility` 和 `System.Reflection` 的
  `global using`，並把 `GameMain.LuaCs` 換成 `LuaCsSetup.Instance`。`build.ps1` 也會這樣做。
- **LuaCs 用自己附的 Roslyn 編譯**（LuaCs 1.0.125 是 4.14），不是 SDK 的。同一行程式兩邊可能讀成不同意思，所以 `build.ps1` 會再用 LuaCs 的編一次
  （`tools/luacsc`）。少了這一步，2.26.0 檢查全過，卻載入不了。
- **Lua 模組在回合開始時才安裝補丁**，之前還看不出它們改了哪些方法。
- **讀遊戲語言以外的文字**可以用 `TextManager.TextPacks[語言]`（public），但讀一個還沒載入的文字包的 `TextPack.Texts` 會當場載入它，
  每個檔案在主控台印一行。走過另一種語言的每個文字包，就會把原版那一種語言的文字檔全部載入。`Lines`（2.21.0）只看 CWP 自己的文字包，
  並依語言和 id 快取。

## 工作目標與指令

- **一次只有一趟**：`AddObjective` 會移除所有同類型的工作（例如 `ContainItem`）。允許同時有多個的類型（例如 `GetItem`），
  則會在 `IsDuplicate` 判斷相同時移除第一個；預設只比較選項。所以第二趟通常會取代第一趟，一律使用 `Executor.Trips`（2.22.7；以前叫 `Managed`）：
  `<BoardFixes jobswave2>` 開著時，會丟掉別的工作還在跑的目標的行程會被拒絕（Ref R78）。
- **裝填和整理不需要通報：** `AIObjectiveLoadItems`、`AIObjectiveCleanupItems`、`AIObjectiveChargeBatteries`、`AIObjectivePumpWater`、
  `AIObjectiveGardening` 的 `RequireReports` 都是 false，而且 `ReportedTargets` 只有 `FindTargets` 和 `AddTarget` 會讀（1.15.41 伺服器和客戶端的 IL）。
  把目標放進或不放進那份清單，對它們都沒有作用；要擋一個目標，得在它們的 `IsValidTarget` 擋。
- **`AIObjectiveGoTo` 每一幀都清掉 `SelectedSecondaryItem`**（梯子除外），但不清 `SelectedCharacter`：bot 可以拖著人走到任何地方。
- **上層工作會等子工作**：不是並行的工作有子工作時只執行那個子工作，自己的 `Act` 不會被呼叫，`CheckObjectiveState` 也要等到沒有子工作才執行。
  做不完（`Abandon`）的子工作會讓上層工作一起放棄（`AbandonWhenCannotCompleteSubObjectives`，預設開）。`OnSelected` 會呼叫
  `Reset`，丟掉所有子工作（急救也會放開病人）。
- **只有最上層的工作知道自己被換掉**：`AIObjectiveManager` 只對原本最上層的工作呼叫 `OnDeselected`，急救這類迴圈工作不會往下傳。
  醫官拖著病人時被叫去滅火，除非有別的東西讓他放手，否則會一直拖著病人走。
- **但迴圈工作換自己的子工作時會通知**：`SortSubObjectives` 會對掉出第一位的子工作呼叫 `OnDeselected`。急救換去救更急的病人時，
  `AIObjectiveRescue.OnDeselected` 會立刻放開正在拖的人，在梯子上也一樣（`Reset` 和 `OnAbandon` 也會清掉 `SelectedCharacter`）。
- **迴圈工作建立的子工作沒有 `SourceObjective`**：`AIObjectiveLoop.CreateObjectives`（急救的 `RescueAll`、修理、補漏…）用
  `subObjectives.Add` 加進去；只有 `AddSubObjective`、`TryAddSubObjective` 會設定 `SourceObjective`。所以
  `rescue.SourceObjective is AIObjectiveRescueAll` 永遠不成立：2.19.0、2.19.1 病床掛在急救上的每個地方都這樣判斷，結果什麼都沒做，
  轉送從來沒開始過（第 132 次實測）。別的工作（陪同出艙）加的急救，`SourceObjective` 是那個工作。
- **急救的人去拿東西時會把病人拖著走**：`GiveTreatment` 先加 `GetItem`，再為了 CPR 抓住病人；`GetItem` 走去藥櫃時就拖著病人，
  走什麼路都不管，淹水的房間也一樣。
- **`GetItem` 只看身上的格子判斷拿到了沒**：拿了之後 `CountItems` 數的是 `Inventory.AllItems`（只有格子，不看工具帶、袋子裡面），
  `CheckInventory` 卻會找進容器（`FindItem(…, recursive: true)`）。兩者不一致時它會重來（`ResetInternal`）而不是完成。第 132 次實測有三台
  手術卡在子工作後面不動；是不是就是這個沒有證實（那時紀錄看不到子工作）。不要等原版的取物自己結束：自己看身上有沒有
  （`AIObjectiveOperate` 就是這樣，取物和它同時執行，而且有時限）。
- **急救會把病人拖到櫃子那裡**：沒東西可給、但 CPR 有用時，`AIObjectiveRescue.GiveTreatment` 會加上找物品的子工作，並選取病人做 CPR；
  下一幀找物品的子工作就走開了，手上還抓著病人。
- **拖人時中間隔著牆或地板就放手，只有爬梯子時用力拉**（`HumanoidAnimController.DragCharacter`）：不在梯子上時每一幀、每隻手都用
  `Submarine.CheckVisibility` 看手到病人前臂之間（船內座標；平台和開著的門不算）有沒有東西，有就 `DeselectCharacter`；之後拉著前臂
  往手的位置拖，病人跟拖的人一樣才會穿過平台。爬梯子時不做這個檢查，用 5000 的力把軀幹和前臂拉到拖的人的軀幹，病人也穿過平台。
  拖的人爬下艙口比病人快，下了梯子就把病人留在艙口上面橫躺著（第 133 次實測：高 1.4 公尺、8 秒，然後放手）。
  `CanInteractWith(character)` 不能當依據：它量 200 px，`CanSeeTarget`（從頭看任一肢體）快取一秒，所以從艙口下面抓得到，同一幀又被放開。
  不能邊拖邊跑的人也走不遠：往離開病人的方向走時，移動量乘上 `1.5 − 距離`（公尺）。
- **優先度有兩種算法**：主要工作用 `CalculatePriority`，迴圈類工作（維修、補漏）的子工作則用 `GetPriority`。只改其中一個，就會漏掉一半的情況。
- **迴圈類工作的優先度不會到 60**：沒有指令時，`AIObjectiveLoop.GetPriority` 取目標優先度和目前子工作優先度較大的那個，
  加上投入度後換算到 0–59（急救自己時是 90）。病人快死、子工作 86 的急救整體約 56–59。不過 CWP 的 `PriorityRules`
  會改照 profile 設定受管 bot 整個急救的優先度（醫官的第一項：59；有人倒下時 59.75），所以 59 的自動工作（血庫的緊急抽血）
  要等急救被壓到它下面才輪得到（`BloodBank.HoldsFirstAid`）。
- **通報**：沒有指令時，迴圈類工作只處理已通報的目標。原版 bot 要等裝置低於維修門檻的一半（通常約 40%）才會通報，
  所以只是磨損的裝置從來沒有人修。失敗過一次的目標也會被略過。
- **用程式建立的指令**需要加上 `.WithManualPriority(CharacterInfo.HighestManualOrderPriority)`，否則優先度是 0，永遠不會執行。
- **bot 自己做完的指令下一回合會回來**：`AIObjectiveManager.DismissSelf` 只從工作管理員拿掉指令並通知客戶端，
  `CharacterInfo.CurrentOrders` 還留著；`SaveOrderData` 存的是那份，`ApplyOrderData` 每回合開始再給一次。只有用取消指令呼叫
  `Character.SetOrder` 才兩邊都移除（玩家取消指令就是這樣；CWP：`Haul.OrderDone`）。
- **迴圈對每個已知目標都留著一個子工作**（`AIObjectiveLoop.CreateObjectives`），不只正在做的那個：「這個 bot 有工作指向那件物品」
  不等於他正在處理它。要看 `CurrentObjective` 往下的 `CurrentSubObjective`。
- **重複下達指令**：`SetOrder` 會先移除舊指令，**再**呼叫 `CreateObjective`。不要從 `CurrentOrders` 找正在執行的工作。
- **在船外，`FindSafety` 的優先度是 80**。例外是穿著潛水衣（或不怕水壓且氧氣足夠），而且有前往或返回指令、正在救援、戰鬥或探索的 bot。
  我們自己會在船外執行的指令不在這些例外裡，所以要另外處理（`Escort.KeepsOut`）。
- **`AIObjectiveGoTo` 只用距離判斷是否到達某個房間**，即使隔著牆也算。工作也可以在游泳或船外時放寬距離。
  一定要進到裡面時，請用 `requiredCondition` 檢查 `CurrentHull`。
- **跟隨時會穿過附近的開口**：5 公尺內的開口屬於**任何一艘**船都可能使用。所以 bot 可能從一個艙口出去，又馬上從那裡回來（`SeekGaps`）。
- **整理東西時被打斷，手上的東西會掉在地上**：`AIObjectiveCleanupItem` 在氣閘裡也一樣。
- **`AIObjectiveContainItem` 會拿走身上任何符合條件的物品**，包括正穿著的潛水衣裡的氧氣瓶。請先拿到正確的物品再移動。
- **助推器**：要去超過 5 公尺的地方時，前往工作會拿出助推器；戰鬥則會一直重新拿出武器。兩者在同一個畫面更新裡執行時，bot 就會不停切換。
- **回答命令的那句話沒有 id**（`AIObjectiveManager.SetOrder(Order, bool speak)` 的最後）：建立了工作目標、`speak` 是 true、bot 在玩家隊伍時，
  它說 `TextManager.Get(IsAllowed ? "DialogAffirmative" : "DialogNegative")`，沒有識別碼，隨機挑一句（不看性格）。所以靠 id 運作的
  `Speech.Replaced` 抓不到它；要在 `SetOrder` 上用 prefix（`speak = false`）和 postfix。bot 艦長下的命令還會多一句有 id 的
  `ReceiveOrder.<命令>`。
- **性格特質會存檔**：`CharacterInfo.PersonalityTrait` 在角色建立時抽一次（`NPCPersonalityTrait.GetRandom`，用名字和頭部標籤，
  依 `commonness` 加權），存成 `personality="<id>"` 再讀回來；不認得的 id 會變成 null。它的 setter 是 public，寫了就改到存檔：CWP 只讀
  （本回合覆寫放在 CWP 自己這邊）。原版有八種（專業、放鬆、粗魯、強硬；諧星、大舌頭、膽小、瘋狂的出現率只有一半）；`DisplayName` 有翻譯
  （laid-back 的繁中是「放鬆」）。大舌頭只能用標了 `brokenenglish` 的對話。
- **原版迴圈碰得到的程式裡不要改工作目標清單**：`WorldState.Refresh` 會在 `AIObjectiveRescueAll.IsValidTargetForAI` 裡被呼叫
  （也就是 `AIObjectiveLoop.UpdateTargets` 裡面），`SortObjectives` 也會再走一次它的所有 prefix。在那裡新增或移除工作目標，原版的索引迴圈會跳過
  或重複，或在 CWP 攔不到的地方丟出「collection was modified」。工作板在 `Compute` 決定、在 `SortObjectives` 的 prefix 套用；
  要馬上重排就設 `HumanAIController.SortTimer = 0`。
- **`AIObjective.OnDeselected`** 在目前的工作目標換掉時（反射、命令、更高的優先度）由 `AIObjectiveManager` 呼叫；燃料留守用它在走開前先換棒。
- **目標的 `Selected`、`Deselected`、`Completed`、`Abandoned` 事件只觸發一次**（`AIObjective`）：原版觸發後馬上清掉訂閱，
  所以要繼續聽就得重新訂閱（2.21.3 的租約每秒在原版迴圈之外重新掛上）。它們在 `GetCurrentObjective`、`SortSubObjectives` 和
  `IsCompleted`／`Abandon` 的 setter 裡觸發，所以處理函式不能改工作清單。`AIObjectiveManager` 先換好新的 `CurrentObjective` 才呼叫
  `OnDeselected`／`OnSelected`：在 `Deselected` 的處理函式裡，`CurrentObjective` 已經是取代它的那個。

- **昏迷或被擊暈時 bot 的 AI 不跑**（1.15.40.0，2.22.0）：bot 死亡、昏迷、無法行動（癱瘓）或 `Stun > 0` 時，`AICharacter.Update`
  在 AI 控制器之前就返回。所以 `SortObjectives` 和 CWP 的 `Heartbeat` 都不會為它跑：CWP 每個 bot 記著、靠模組 tick 推進的東西（傷兵狀態機）
  要從每秒一次的地方放下或暫停，不然會在沒人看到時逾時。

## 位置、移動與門

- **通過艙口時，位置資訊可能不完整**：有短暫時間，`Submarine` 已經有值，`CurrentHull` 卻還是 `null`，
  這時 `SimPosition` 是相對於潛艇的位置。計算視線和距離時，請使用 `WorldPosition`。
- **離所有玩家太遠的角色**會停止更新，`CurrentHull` 也不會更新。請使用 `CurrentHull ?? AnimController.CurrentHull`。
- **潛艇之間沒有路線**：原版找不到從沉船裡走到外面的路。
- **轉彎**：bot 離路點還有半個身體時，原版就會當成已經到達並開始轉彎。在開口處，身體可能一直頂住邊緣，直到有其他東西推開它。
- **關卡路點可能在潛艇裡面**，也就是潛艇停在路點上的時候。選擇船外的位置時，請確認 `Hull.FindHull` 在那裡找不到任何艙室。
- **按鈕**：原版開門時會選最近的、以任何方式連到那扇門的按鈕，即使它也會控制另一扇門。大多數按鈕都是切換開關，
  兩個 bot 按同一個按鈕就會互相抵消。如果艙口的動作感測器接到 `set_state`，附近沒有人時，艙口就會立刻關上。
  互鎖的氣閘裡，每根拉桿都經由邏輯閘接到兩扇艙口，所以「以任何方式連到」也包括另一扇的拉桿：按下去會開一扇、關另一扇。
- **卡在艙口中間時不屬於任何潛艇**：`Ragdoll.FindHull` 依目前的艙間設定 `Submarine`，所以 `CurrentHull` 一變成 `null`，
  `Submarine` 也是 `null`。這不代表已經離開潛艇。
- **剛從破洞游出去的人還算在船上**（1.15.40）：角色離開艙間時，只要那艘船有個縫隙在 150 px 內（或某段肢體碰到房間的縫隙），
  `Ragdoll.FindHull` 就提早返回，`CurrentHull` 和 `Submarine` 不變。所以剛游出破洞的人「在船裡」。要知道誰真的在水裡，
  拿 `WorldPosition` 跟艙間的 `WorldRect` 比（2.22.0.2 的 `FiringLanes.Exposed`）。
- **地上的物品不會擋住角色**，因為它們之間沒有碰撞。bot 在有東西的地方卡住時，原因一定是別的，例如縫隙或陷阱。

## 簡化物理

- 離所有玩家太遠，而且清醒的 bot，會進入**簡化物理**（`SimplePhysicsEnabled`）。預設距離是室內 20 公尺、室外 100 公尺。
- 這時 `HumanoidAnimController.UpdateAnim` 會提早結束，所以**完全拖不動人**，bot 移動時也只用簡化的碰撞體。
- **伺服器上沒有玩家時，所有清醒的 bot 都是這樣。** 這時測到的移動、拖人和戰鬥，都不代表玩家實際看到的情況。
  請參考[測試說明](TESTING.zh-TW.md#使用哪一種物理)。
- 在遊戲中，bot 在離你很遠的地方救人時也會受影響。`<OutsideRescue fullphysics>` 可以避免。
- **在水裡拖人**：原版只拉一隻前臂，而且傷患落後越遠，速度越慢：落後 1 公尺時剩一半，1.5 公尺時就停下來。
  `<OutsideRescue grip>` 會像原版爬梯子時一樣，也拉住軀幹。

## 戰鬥與武器

- **彈藥需求**可能寫成 `items=` 或 `tags=`。只有 `type="Contained"` 的需求才是彈藥；手電筒或瞄準鏡的插槽不算。
- **射線被擋住時，原版會讓 bot 再靠近一點**，所以好幾個 bot 會擠在一起。`Engage` 裡遠程射擊被自己人擋住時，跟隨距離從 1000 px 縮到
  `BlockedDistance`（300–390 px），停火的射手就走到打鬥旁邊；2.21.3 的守距讓它停在 `standoffrange`。
- **原版自己擋下的射擊到不了 `UseWeapon`**：`AIObjectiveCombat.Attack` 對敵人做射線測試（`PickBodies`），碰到自己人的肢體就設 `isAimBlocked`，
  在 `UseWeapon` 之前 return；`Update` 每一幀清掉這個旗標。`UseWeapon` 的 prefix 看不到這種停火，2.21.3 用 `Attack` 的 postfix 記下（`holdsee`）。
  `Act` 先操作武器（→ `Attack`）再移動（→ `Engage`），所以 `Engage` 的補丁看得到同一幀的旗標。
- **從外面設的 Retreat 會自己結束**：`Mode` 的 setter 是 private；`Mode` 和 `initialMode` 不同時 `AllowCoolDown` 就成立（生來是 Defensive 的一律成立），
  接著 `coolDownTimer`（10 秒）倒數完，目標就完成。迎戰迴圈裡的戰鬥這樣結束時，迴圈會把那個敵人從目標裡拿掉。另外 `AddCombatObjective`
  在舊的不是 Offensive（或新的是）而且舊敵人離新目標 3 公尺以上時，會取代上層的戰鬥。所以「退開」必須是每個 bot 和敵人一個、每一幀重新套上的鎖定，
  結束時把原本的模式還回去（2.21.3 的退開）。
- **原版只在一種情況自己後退**：Offensive、有好的遠程武器、敵人在 3 公尺內、一側有空間（`BackOff`，反編譯會弄丟的區域函式，要看 IL）。其他時候停火的射手站著不動。
- **戰鬥的跟隨是 private**：`ConcurrentObjectives` 是 true；跟隨是 private 的 `followTargetObjective`，由 private 的 `RemoveFollowTarget()` 移除，
  `Engage(float)` 也是 private。有玩家的前往或待命命令時，戰鬥跟著命令走；Defensive 就是 Retreat。
- **上層戰鬥依距離 91–100；迎戰入侵者的迴圈沒命令時最多 59**。每個目標一個 Offensive 的戰鬥子目標，最高的先做（`SortSubObjectives` 直接呼叫
  `GetPriority`，所以 `GetPriority` 的 postfix 要同時設回傳值和 `Priority`）。只要有任何在職船員 `IsSecurity`（玩家也算），
  `AIObjectiveFightIntruders.GetTargetPriority` 對不是保安的 bot 就是 0。`AIObjectiveLoop.CreateObjectives` 不設 `SourceObjective`：
  迴圈的子目標要用「不在 manager 的目標裡、也不是命令的目標」來認。
- **每秒重新選一次武器**（常數）。沒有能用的武器就撤退，在自己的船上進攻時改去找武器；最好的武器戰鬥優先值低於 30、敵人又在 3 公尺外時，
  `TryArm` 會讓進攻中的 bot 去拿別的武器，所以弱的近戰武器只能在近距離幫忙。
- **在我們船上的 Team2 人類不算友方**：`SpotEnemies`／`ReportProblems` 一看到就加戰鬥（沒有戰鬥在跑時，對每個看得到的入侵者加 Offensive 或 Defensive）。
- **`Submarine.MainSubs[1]` 不只是 PvP**（1.15.40）：`SubmarineEncounterMission` 在那一格空著時把敵船設成 `Submarine.AnotherMainSub`（＝`MainSubs[1]`），
  所以「有第二艘主船」也可能是敵船任務。PvP 要看遊戲模式（`PvPMode` 是 internal；它的預設 `GameModePreset.PvP`）。
- **牆段沒打穿之前擋得住子彈**（1.15.40）：`Structure.SectionBodyDisabled` 是 `damage >= MaxHealth`；`UpdateSections` 為其他每一段建碰撞體，
  所以漏水的牆段（損傷 10% 起就有破洞，`SectionIsLeaking`，最多開到 0.75）照樣擋子彈。子彈碰到船體時會在那一點找牆或物品的碰撞體
  （`Projectile.ShouldIgnoreSubmarineCollision`），找不到才穿過去：整段打穿的地方，或在船殼外。電磁槍矢打到東西就消失。
- **穿著潛水衣的 bot「找安全處」會走船外**：`AIObjectiveFindSafety` 在 bot 抗壓（或在氣閘裡）時讓它的 go-to `AllowGoingOutside`；
  其他 go-to 從船內出發時只走船內的路點。12-17 兩個補洞的人就是這樣出去被敵船打死；2.22.0.1（`<CombatFixes stayinside>`）在有武裝的敵船靠近時不准走船外路點。
- **原版從船內補船殼破洞**：`AIObjectiveFixLeak` 的 go-to 終點是跟破洞相連房間裡的路點，也要求 bot 在這種房間裡；只有 CWP 的 `AIObjectiveOutsideWeld` 會出艙。
- **在水裡焊破洞是手動轉向，不走路點**：`RepairTool.CrewAIOperate` 在水裡時，離破洞超過焊槍射程的 0.75 倍就直直朝破洞游，
  近了就沿著破洞橫移（`SteeringManual`，不經路點）。牆段打穿時，這樣可能把 bot 帶出船殼，只管路點的規則看不到；
  2.22.0.2（`<CombatFixes stayholes>`）在不出艙的期間把這種 bot 帶回房間。
- **原版開槍前只檢查一條線**（`AIObjectiveCombat.Attack`）：槍管朝向敵人 45°（加上 bot 的不準度）以內後，從武器到敵人位置的一條線上有沒有自己人的肢體。
  同一隻敵人幾個 bot 開槍、在哪種房間，完全沒有限制。CWP 的近身混戰檢查真正的錐形，船內同一隻敵人只讓少數人開槍（`<CloseCombat roomshooters>`）。
- **有戰鬥優先值的物品對 bot 都是武器，工具也是**：`GetWeaponPriority` 接受所有 `CombatPriority` 大於 0 的 `ItemComponent`，`RepairTool`
  （焊槍、切割器）也算（只檢查 `UsableIn`）。完全沒有武器的 bot 會說沒有武器、改成 `CombatMode.Retreat`（`TryArm`）；
  只有在自己隊伍的船上主動進攻（打入侵者）時改成去找武器。所以把工具當成「不是武器」，沒武器的 bot 就會退開。
- **打入侵者的優先度不是 100 就是 0，而且最高 59**：`AIObjectiveFightIntruders.GetTargetPriority` 對保全、有命令、或船上沒有保全時是 100，
  其他是 0（CWP 讓 profile 有列這項的人照樣加入）；它是 `AIObjectiveLoop`，沒有命令時最高到 59，所以 CWP 59.15 的工作（損管分派）或 59.2 的
  砲塔崗位會排在它前面。補洞安全把一個帶武器的 bot 的打入侵者提到 59.75。
- **昏迷的怪物通常不是目標**。除非會自行回復，否則原版會把它們從入侵者目標中移除；`WorldState.IsHostile` 也不算（會再爬起來的畫皮例外）。
  怪物死亡前常常已經昏迷，所以要判斷誰殺了什麼，請在 `Character.Kill` 的 prefix 裡處理。
- **離玩家太遠的怪物會停止更新**。伺服器沒有玩家時，怪物不會移動，砲塔幾乎不會開火。
- **砲塔的旋轉範圍是世界座標的角度**：`Turret.IsWithinAimingRadius` 拿 `-atan2(dy, dx)`（y 向上，所以正下方是 +90°）和
  `minRotation..maxRotation` 比。翻轉擺放的砲塔在載入時把範圍轉一次（`FlipX`/`FlipY`），物品本身的旋轉不另外加。
  船頂的砲塔是 180–360，翻到船底的是 0–180。
- **固定的砲塔幾乎過不了射界檢查**：深水炸彈管是 `rotationlimits="90,90"`（正下方），`IsWithinAimingRadius(Vector2)`
  只有剛好在那條線上才成立（只有帶目標大小的那個版本會把固定砲管當成穿過方框的一條線）。砲塔值班的威脅計算用前者，
  所以從來不算深水炸彈；CWP 的射界改用一個錐形範圍。
- **砲塔的射程是 `AIRange`**：預設 3500 px（35 公尺），深水炸彈管 2000。bot 在這個距離內才開火；
  聲納看得到的遠得多（約 100 公尺），所以聲納上的光點通常遠在射程外。
- **有些生物永遠不會出現在聲納上**（`CharacterParams.HideInSonar`）。2.21.3 不把牠們算成「聲納發現」（`<StationFixes sonarhide>`）；
  潛望鏡、目視、聽到照常。只確認了這個成員存在（reflection 和介面核對）：反編譯的檔案裡沒有原版的 `Sonar`。
- **`AIRange` 不存檔也不同步**（`IsPropertySaveable.No`，沒有 `[Editable]`）：改了只在記憶體裡。其他讀它的地方（戰鬥崗位、
  `WorldState.Threats` 的 `AIRange × 1.1`、威脅掃描）看到的是當下的值，所以遠距開火只在一次 `CrewAIOperate` 呼叫裡拉長，
  在 postfix 和 finalizer 改回來。
- **`Turret.CrewAIOperate` 會在同一次呼叫裡丟掉遠的目標**：它的角色迴圈挑 100 公尺內的目標，但只在 `AIRange × OffsetOnSelectedMultiplier`
  內瞄準；超過時（l.1720-1724）設 `aiFindTargetTimer = 0.2` 並呼叫 `ResetTarget()` 才返回，所以下一次 prefix 看到的 `currentTarget` 是 null。
  物品迴圈用同一個距離，牆和冰刺那一段用 `AIRange + 1000`，開火的射線也只到這個距離。所以拉長射程也會讓牆和目標物跟著變遠：
  遠距扳機只打被標記的那隻敵人，其他一律不開。
- **砲彈的速度是砲塔的發射衝量加上砲彈的 `launchimpulse`**（公尺／秒）；存在時間是會移除它（或把狀態設到 −100 以下）的延遲效果中最短的。
  閃焰砲約 0.25 秒就爆開。砲塔的彈藥箱開火時才生出砲彈，所以第一發之前砲彈的資料從遊戲內容讀。
- **每一發砲都在伺服器的 `Turret.TryLaunch` 發射**（1.15.40）：玩家按扳機（潛望鏡或控制器的 `trigger_in`）呼叫 `item.Use`，
  不能讓角色直接用的砲塔（脈衝鐳射）直接呼叫 `TryLaunch`；bot 也一樣，經 `CrewAIOperate` → `SetInput(Shoot)` → 控制器。
  `TryLaunch` 先設 `tryingToCharge`，在用戶端馬上回傳 false，然後檢查裝填、充能和電力，之後才扣彈藥或電；網路事件由 `Launch` 產生。
  所以在伺服器上用 prefix 回傳 false，這一砲就取消，什麼都沒用掉、也沒有東西要同步；`tryingToCharge` 保持 true 就保住充能
  （2.22.0.2 `<CombatFixes playerguard turretlane>`）。
- **脈衝鐳射是瞬間命中的光束，末端會爆**：`pulselaser.xml`：單發充能（1 秒）、`MaxAngleOffset` 10°（槍管離瞄準點 10° 以內 bot 就開火）、
  彈體 `hitscan="true"`（射程 `HitScanMaxRange`，預設 50000 px），命中時有範圍 150 px（1.5 公尺）的 `Explosion`。
  打偏會一路飛到目標後面很遠，所以只看砲塔到目標（加一點餘量）的檢查，光束的其餘部分都沒管到。
- **CWP 自己派的增援算成命令**：`Escort.HasActiveOrders` 也包括 CWP 增援派出的 bot（`Escort.AutoOf`，不在待命）。
  所以 2.22.0.1 的不出艙例外把它寫成「玩家的命令」；2.22.0.2 改標成船員自己派的，並在被救的人躺在沒有防誤傷的射線上時先不派。
  2.22.6.1（`<IncidentFixes ownsortie>`）：工作板只在玩家真的下了命令（`Escort.HasPlayerOrders`，不算自動護衛）時才讓登艦、拖出的租約暫停；
  12-18 舊的判斷把工作板自己派的掩護當成「玩家命令」，3 秒內抽走 7 個人。同一個開關也讓名冊的 `Roster.Ordered` 對持有登艦、拖出租約的人
  （`Leases.HoldsOwnSortie`）只看 `HasPlayerOrders`，他的名冊列仍可派、對自己的工作照樣出價；只改暫停時，下一次分派仍會以「沒出價」把掩護換手。
- **執行時的路點編號不是檔案裡的**：K-01 Nautilus（工作坊 2777383405）執行時的路點編號是 `.sub` 檔裡的編號 + 57（用槍炮庫的路點對出來），
  所以紀錄裡的 `#1262→#1263` 是檔案的 1319→1320：一串貼在 25° 外殼板下 0.1–0.4 公尺的船外路點，就在左下脈衝鐳射正下方。
  讀潛艇檔案時記得這個差（差多少取決於潛艇載入前建了什麼）。

## 工具、潛水衣與醫療

- **切割和焊接**：光束從 `TransformedBarrelPos` 發出，方向是工具實際指的方向，不是目標的方向。啟動前先確認會打到什麼。
- **礦物和植物**：工具只能採下設定了所需工具（`RequiredItems`）的東西。植物沒有這項需求，只能徒手採，而且不能按住瞄準鍵。
  分離時間設為 `Infinity` 或 999 的礦物採不下來。
- **電漿切割器使用氧氣；離子切割槍和鑽頭使用電池。** 請從工具本身讀取燃料，不要猜。把焊槍燃料裝進電漿切割器會爆炸。
- **選潛水衣**：原版用 `BotPriority` 乘上距離（最遠 100 公尺），不看剩下多少氧氣。有一次，身旁 1.5 公尺就有一套裝滿氧氣的，
  bot 卻走了 33 公尺去拿另一套。
- **維修速度**看的是工具種類和機器的品質，不看工具的品質。
- **急救**：原版的 `GetVitalityFactor` 會把出血加倍計算，並推算 10 秒後的狀況，但最低只到 0。
  所以重傷患者的分數可能一樣，即使其中一個剩下的時間少很多。`Triage` 改為比較剩餘時間。
- **急救優先度是 100 減最低的生命係數**：生命 100% 的病人排 0，沒有人會去，所以不扣生命值的傷（NT 的器官損傷）
  除非有別的東西拉高優先度，否則永遠不會被處理。
- **替別人急救最高 59，而且不救在忙的病人**：`AIObjectiveLoop` 把替別人急救的優先度最多拉到 59（自己才到 90），
  所以 59.2 的砲塔崗位會贏。`IsValidTargetForAI` 不救「自己正在戰鬥、找安全處或急救」的 bot。裝了 Neurotrauma，
  穿著潛水衣呼吸停止的船員會以 100 跑「找安全處」（`AIObjectiveFindSafety`：穿著潛水衣又缺氧），自己吃沒用的藥也算在治療：
  醫官一直沒來（2.20.0 的死亡分析）。CWP 讓醫官有嚴重傷患時的急救是 59.35，並讓這種病人照樣算目標
  （`NeurotraumaCare.FleesOnlyForBreath`、`SelfCareFutile`）。
- **治療門檻預設 10**（`max(ActivationThreshold, 10)`）：低於它原版什麼都不給，所以 Neurotrauma 的腹腔感染（一劑抗生素只在 20 以下有效）
  只有 10 到 20 這段能治。medical.xml 的 `from` 低於 10 時 CWP 會提早給。
- **`Inventory.EmptySlotCount` 算的是「不是空的」格子**（`slots.Count(i => !i.Empty())`）。要用物品數和容量比。
- **急救的人怎麼挑要用的東西**：對每個病症，用那個病症的部位問 `GetSuitableTreatments`（不在部位上的病症就不指定部位，
  所以全身的病症都算進去），再把每樣物品的分數乘上那個病症自己的 `GetTreatmentSuitability(item)`，最高的用在那個病症的部位上
  （不在部位上的就不指定部位）。所以因為手上傷口才可以用的物品，可能被挑去「治中風」、用在沒有部位的地方；如果在那裡沒有作用
  （Neurotrauma 的縫合線這時不會用掉），每 2 秒就再來一次。CWP 的 suitability postfix 只算在剛剛問的那個病人身上條件成立的項目。
  `GetTreatmentSuitability(Item)` 只有這裡（和 CWP 的 `SelfAid`）會呼叫，而且每次都緊接在自己的那次詢問後面，
  所以 CWP 為別的病人做的查詢不會改掉它。
- **物品只會用在它治得了的地方**：原版沒有「為了讓下一步可以做而先用某樣東西」。Neurotrauma 的石膏要先包繃帶，
  可是繃帶只會包在流血的地方，所以骨折一直沒人治。CWP 的前置步驟（`MedicalKnowledge.Steps.cs`）補上這一步。
- **Neurotrauma 的技能檢定是機率**：技能/要求（開了 `NT_vanillaSkillCheck` 則是 (100 − (要求 − 技能))/100）。
  醫療 30 上石膏（要 40）四次有一次失敗，石膏照樣用掉；醫療 20 用扳手復位（要 60）三次只成功一次，其他時候會把那隻手腳弄斷。
  只有百分之百的檢定才安全。
- **物品自己的 `RequiredSkill` 也是機率**：`Item.ApplyTreatment` 用 `Rand(0, 0.5)` 對 `DegreeOfSuccess`
  ＝(技能 − 要求 + 100)/200 擲骰，失敗時套用 `OnFailure` 而不是 `OnSuccess`，所以技能低於要求就有機會失敗：成功率是
  (技能 − 要求 + 100)/100。Neurotrauma 的芬太尼（要 72）在醫療 45 時四次有一次失敗，失敗的鴉片類中毒是 40 而不是 25
  （30 以上呼吸變淺，60 以上呼吸停止）。
- **創傷剪會把那個部位的東西全剪掉**：繃帶、髒繃帶、止血帶和石膏。它宣告能處理髒繃帶，所以原版會為了髒繃帶連石膏一起剪掉；
  潛水刀也一樣會割掉止血帶。兩者的醫療檢定（10、30）都是機率，失敗會割傷病人（出血 +15、割傷 +10）。
- **Neurotrauma 的繃帶最後都會變髒**：`bandaged` 會慢慢消退（每秒至少 0.1），變成 `bandageddirty` 後又會變多；
  髒繃帶對骨折、脫臼、肋骨照樣算有繃帶。只有超過 10、而且那個部位有傷口或感染時，才會讓感染變重。
  每個包著繃帶的部位（乾淨的、髒的都算）走路慢 10%，腿上的石膏慢 20%（相乘，總和看 `slowdown`），而且都不會自己掉。
- **部位病症的部位是那個部位生命的第一個肢體**：`GetAfflictionLimb` 照 ID 順序找 `Limbs`，所以腿上的病症回傳的是大腿
  （`LeftThigh` 的 ID 6 排在 `LeftLeg` 的 7 前面），手臂的回傳手臂。記錄或比對時照 Neurotrauma 的方式命名（`HF.NormalizeLimbType`）。
- **從角色身上看部位病症的條件**：病症效果裡的 `<Conditional bandaged="eq 0">` 讀的是任何部位上第一個找到的 `bandaged`。
  所以身上任何一處有繃帶，Neurotrauma 的肋骨骨折就不再引發氣胸（頸椎骨折也不再傷脊髓）。
- **沒東西可用、病人又昏迷時，急救的人不會走**：`GiveTreatment` 只對清醒的病人放棄。病人氧氣低於 0 時改做 CPR，
  否則就站在旁邊，而 `CheckObjectiveState` 要等生命回到門檻。Neurotrauma 停滯袋裡的人（每次更新都被加心跳停止與呼吸停止）
  會這樣耗掉整段停滯（停滯中氧氣會不會低於 0 還沒實測）；Neurotrauma 的 CPR 失敗還會加鈍傷、可能斷肋骨。CWP 在這段時間不把他當急救目標。
- **bot 無害的「攻擊」**：`RespondToAttack` 忽略 bot（或同隊）造成的 ≤ 0 傷害，所以不扣生命值的病症（NT 抽血造成的失血）
  不會讓任何人敵對，也不扣聲望。
- **Neurotrauma 的抽血**（對人用 `emptybloodpack`，在它的 `ApplyTreatment` prefix 裡）：只要對方是人類、失血不到 31、空袋耐久大於 0；
  不檢查同意、清醒或間隔。失血 +30（使用者醫療 30 的檢定失敗時 +40，機率是技能/30：30 以上一定成功）。`HF.AddAffliction`
  是設成「原本的量加上這些」，再乘上 生命上限/100/(1 − 軀幹的失血抗性)；可是原版的 `AddLimbAffliction` 接著又乘上
  100/生命上限 ×(1 − 落點的抗性；失血不在部位上，所有失血抗性都算)。生命上限互相抵掉（戰役的船員生命倍率、職業、天賦都不影響）：
  實際抽的是 30 ×(1 − 全身的抗性)/(1 − 軀幹的抗性)，沒有抗性就是 30。
  血袋（O- 是 `antibloodloss2`，其他是 `bloodpack` + 血型）35 毫秒後經生成佇列放進使用者背包（滿了就掉在腳邊）；
  捐血者的酸中毒、鹼中毒或敗血症只要大於 0，血袋就帶 `acid:N`、`alkal:N` 或 `sepsis` 標籤，而且照樣和乾淨的疊在一起。沒裝 Neurotrauma 時這些都不存在。
- **Neurotrauma 裝置的耐久是冷卻，不是剩多少**（對照 2.0.14h1）：AED 用一次歸 0，`OnBroken` 效果 5 秒後加回 100
  （甦醒球 1 秒、血液分析儀 5 秒；手動電擊器和消毒噴霧在它的 C# 程式裡也一樣）。AutoPulse 穿在外衣欄（Neurotrauma 用在病人身上時放的位置）
  會脈動：回到 100 後 0.3 秒扣 100，3 秒後再加回來，所以只要穿著，每 3.3 秒有 3 秒是 0（bot 不會脫下來，病人死了也一樣；玩家可以對穿著的人用扳手取下）。
  它的 `<Condition Condition="gte 99"/>` 子元素不會被讀（原版只讀 `Conditional`）。耐久 0 時 `ItemComponent.ApplyStatusEffects`
  只套用 `OnBroken` 和允許壞掉時套用的效果；延遲效果照樣會跑。Neurotrauma 在這些裝置生成和回合開始時會把耐久設回 100。
  CWP 把「物品 XML 寫了壞了會把自己的耐久加回來」的物品，不管耐久多少都算船上有。
- **穿著的護甲不看耐久**：`Limb.AddDamage` 取 `WearingItems` 的傷害修正，沒有耐久項，所以 1% 的背心和新的一樣擋；2.21.3 只在同分時看耐久
  （以及狀態效果依耐久變的模組物品）。
- **穿上東西可能把舊的丟到地上**：`AIController.TakeItem(wear, dropOtherIfCannotMove: true)` 把格子裡原本的東西移到 `Any` 格，沒有就 `Drop()`；
  原版拿潛水裝就用它，所以沒有 `Any` 格的背心在穿上潛水衣時會掉到地上。
- **同一種目標只留一個**：`AIObjectiveManager.AddObjective` 除非 `AllowMultipleInstances`，否則移除同類型的所有目標：第二個 `AIObjectiveChangeClothes`
  會無聲地取代第一個。
- **`GodMode` 擋住 `ApplyAffliction`**：`CharacterHealth.ApplyAffliction` 一開始就 return，所以情境要傷害無敵的 bot 時，那一次呼叫要先關掉無敵。
- **無敵（`GodMode`）也不怕水壓**，所以這時 bot 不會去找潛水衣。
- **病床看距離，不用躺上去**：`target="NearbyCharacters"` 的效果作用在離物品位置 `range` 內的所有人，是穿牆、穿天花板的圓，
  除非有 `onlysharedhull`（`StatusEffect.CheckDistance`）。Controller 的效果會併進 `Item.statusEffectLists`，
  `OnNotContained` 在沒人用床時也一直執行。Neurotrauma 的醫院床和手術台就是這樣每秒對 2 公尺內的人給安全手術 70、人工通氣 100。
- **倒下的人留不在床上**：`Character.Update` 每一幀都會清掉倒下的人選取的東西，醫院床又沒有 `ForceUserToStayAttached`
  和 `AllowPuttingInOtherCharacters`。拖人的人選取這張床時會放開病人、自己躺上去。
- **Neurotrauma 的手術工具失敗時沒有任何反應**（對照 2.0.14h1 的 `NTItemsData.cs`）：手術刀、止血鉗、撐開器、骨鑽、植入物和鑷子，
  病人沒有止痛（analgesia ≥ 1）也沒有昏迷症狀（`unconsciousness` ≥ 0.1，`HF.CanPerformSurgeryOn`）時完全不作用，而且每一步都要那個部位的
  前一個狀態到 99。不會用掉東西、也不會提示，所以開刀的 bot 每用一次都要看病症確認。每次使用各擲一次 `clamp(技能/要求)`
  （沒裝 NT Surgery Plus 時看醫療），失敗會傷到病人，所以 bot 只在 100% 時做。手術狀態永遠不會自己關，只有縫線能關；
  那個部位撐開到 99 時縫合還會順便治好動脈、主動脈破裂和內出血。引流管、針頭和器官刀直接比對部位類型，要給真正的軀幹或頭部
  （不是腰、下巴）。手術包的按鈕跑的是同一段程式、沒有物品（`NTItemsLoader.Get(id)`），伺服器先檢查使用者身上有手術包、
  `CanInteractWith(目標, 200)`。
- **Neurotrauma 的腹腔清洗**（對照 2.0.14h1：`NTItemsData.cs` 的 `antisepticspray`、`NTAfflictionsToAdd.cs` 的 `caviclean` 與 `infectedcavity`、
  `Surgical.xml`）：噴霧器看的是自己第一格裝的東西。裝食鹽水（`antibloodloss1`）、用在真正的軀幹上、病人腹腔感染至少 1、
  `retractedskin` 99（它查的是任何部位第一個找到的）時，食鹽水用掉、軀幹加上 `caviclean`（醫療/2，至少 10）；沒有技能檢定，停滯袋裡不作用，
  噴霧器每用一次耐久歸 0、2 秒後回滿。`caviclean` 每秒 +10，剛好到 100 時 Neurotrauma 的更新（每 2 秒）把它和感染一起清成 0。
  縫合不管強度都會清掉 `caviclean`，所以感染清掉前縫合，清洗就白做了。第一格裝消毒水時噴霧器是治傷口感染。感染超過 20 時抗生素沒用、照樣變重，
  70 以上開始引發敗血症。
- **躺床**：對已經選取的副物品再 `TryInteract` 會取消選取（bot 又起來了）。有 `UserPos` 的 Controller 會先自己把使用者在 X 方向
  帶到位置（自己設 `TargetMovement`，並在 `OnActive` 效果之前就返回），AI 的轉向也在寫 `TargetMovement`：躺的時候要重設轉向。
  `Stun` 會清掉 `SelectedSecondaryItem` 和 `SelectedCharacter`。
- **bot 不會從製造機、分解機拿東西**：用識別碼或標籤找物品時（`AIObjectiveGetItem.FindTargetItem`），直接容器有 `donttakeitems`
  標籤的一律跳過；沒有 `AllowStealing` 時 `donttakeitemsunlessemergency` 也跳過。所有製造機和分解機都有 `donttakeitems`，
  而製造機的成品就生在自己的輸出格（`Fabricator.Fabricate`）。急救（`AIObjectiveRescue`）、補給、抽血都是這樣找，
  所以做好的東西要有人取出來它們才拿得到；指定單一物品的取物（`MustBeSpecificItem`）不走這個搜尋，拿得到。
- **採礦任務在回合結束時才判定**：`MineralMission.DetermineCompleted` 用 `EnoughHaveBeenCollected` 數任務自己的礦石
  有幾個在船員身上或船上，已移除的物品不算（`HasBeenCollected`）；原版沒有任何任務設 `CompleteOnCollection`。
  這些礦石沒有任何標記（不是 `Illegitimate`，也沒有 `ignorebyai` 標籤），和貨運任務的貨不一樣：拆掉一個當材料，任務就失敗。
  任務要的種類在 `resourceAmounts`。
- **拆解機拆不出東西也照吃**：只要那台機器的清單上有任何產物，`Deconstructor.Update` 就把輸入的物品拿掉（`list.Any() || !DeconstructItems.Any()`），
  但只有物品的狀態比例落在產物的 `MinCondition..MaxCondition` 內才真的做出東西。`DeconstructItem.MinCondition` 預設 −0.1（都可以），
  配方材料的 `RequiredItem.MinCondition` 預設 1（要滿的）。`SetActive` 只拒絕空的輸入，不檢查有沒有電。原版的滅火器
  （由 `OnUse targettype="This" Condition="-2"` 用掉、沒有配方收它、沒有東西能充它）拆得出鋁：`<Empties scrap="safe">` 在原版只會拆這一種。
- **物品標籤會存檔**（`Item.Tags`，`IsPropertySaveable.Yes`；`AddTag`／`RemoveTag` 作用在那一件上），原版會忽略不認得的標籤。
  CWP 的 `cwphome:`、`cwpemptybin`、`cwpplayerplaced` 和 `cwporigin_*` 都放在這裡。
- **負的適用度一定算進去**：`AfflictionPrefab.RefreshTreatmentSuitabilities` 把每個物品的 `SuitableTreatment` 抄到病症上，
  `CharacterHealth.GetSuitableTreatments` 對病人身上每個病症（增益也算）加上適用度 × 強度；治療門檻只過濾正的值。
  Neurotrauma 的針頭宣告 `needlec` −100（「避免 bot 濫用」），所以舊針還插著（needlec 25）時，新針的分數約 −2500，
  不管心包填塞或氣胸加了多少，原版的救人者都不會給。2.22.10.1 第 8 輪審查在換針這時可以用的時候拿掉這個扣分
  （`<CareFixes needlerenew>` 和 `<CareFixes wearoff>`）。

## 火、水和反應爐

2.18.0（緊急維修核心）對照 1.15.34.1 確認過。

- **滅火中的 bot 會忽略所有房間的火**：`AIObjectiveExtinguishFire` 在目前的目標鏈裡，或有滅火命令時，
  算安全度時所有房間都不看火，所以不管火多大都不會逃離自己在滅的火。逃生（FindSafety）在安全度 100 時直接歸 0（不是每秒 −10），
  而且安全度的火只看本房和編輯器裡連結的房間，但火會燒到隔壁房間的人。
- **原版滅火量的是火的左緣**，走到射程 0.8 倍的地方，一進射程就原地噴，在火裡也一樣；從右邊來的人會走進火裡。
  每次只瞄房間裡的第一團火。
- **逃生的簡易閃避**只往遠離火的左緣的方向、只走水平，離牆 50 px 就停：站在左緣右邊的人會穿過整團火。
  氧氣低於 31% 時會先去拿潛水裝備。
- **破洞每秒進水 500 × 大小 × 開口²，和深度無關**（`Gap`）；房間滿了就不再進水。牆上的洞最多開 0.75。
- **船裡的水低於全船容量 7% 時才穩得住深度**（`SubmarineBody.CalculateBuoyancy`，壓載艙也算在內）。
  乾艙的水超過這個量時，壓載怎麼抽都沒用。
- **`Reactor.LastUser = null` 會讓溫度範圍變成最窄**（60 度起火、70 度開始熔毀計時），因為範圍跟著上一位使用者的技能。
  擋住 bot 的只有 `LastUserWasPlayer`。AI 使用者在控制台旁放開時，原版會自動開「自動控溫」（`ReactorBase.Update`）。
- **bot 自己排的反應爐工作不會關掉自動控溫**：`ReactorBase.CrewAIOperate` 只在 `objective.Override || !autoTemp` 時手動，
  而自動排的工作 `Override` 是 false（命令者是 bot 自己，`IsCommanding` 只對玩家或 AI 艦長成立）。自動控溫開著時，
  它只成為上一位使用者（容許範圍跟著它的技能），並讓自動控溫在它站在控制台時加快 `Lerp(0.5, 2, 技能)` 倍（`Reactor.UpdateAutoTemp`）。
- **反應爐關掉時熔毀計時照跑**：`Reactor.Update` 不管開關都呼叫 `UpdateFailures`，溫度降回容許範圍前計時都會往上加；
  關掉後分裂率約每秒降到剩 1/e、渦輪更快。降回範圍後計時每秒只退 1（上升是每秒 1–2），所以把 `MeltdownDelay` 調低到
  已累積的計時以下，下一次過熱的那一幀就熔毀。
- **通風口照樣送氧，門關不關都一樣**：製氧機照房間容量把產量分給每個通風口。關門擋得住火的蔓延（只經過開著的開口）和隔壁的空氣，擋不住通風口。
- **`AnimController.GetCurrentSpeed` 是 sim 單位／秒**，火的位置和範圍是顯示單位（大 100 倍），相除前要先換算。
- **bot 每秒只重排一次工作**（`HumanAIController.Update`：每次 `SortObjectives` 後 `SortTimer = 1`；0.225–0.375 秒的是
  `reactTimer`，只重算安全度和回報）。CWP 的每個 bot 的 hook 就在這時跑，所以逐個 bot 量的東西最多慢一秒；
  `FireSafety` 在火附近會把 `SortTimer` 調低，原版戰鬥也這樣做。`SortTimer` 設 0.25 時每 17 格重排一次（0.25 − 15/60
  在浮點數裡還比 0 大一點點），設成 0 就在下一格重排。在 `SortObjectives` 的 prefix（CWP 每個 bot 的 hook）裡加進去的目標，
  同一次排序就會算出優先度、成為目前的目標，並在那一格開始動作。
- **路徑只在路徑計時器跑完後才重新搜尋**（`IndoorsSteeringManager.CalculateSteeringSeek`：`findPathTimer < 0`，
  人每次搜尋後重設成 1.0–1.2 秒）。新的走路不會重設它，在房間裡這段時間 bot 照舊的路走或站著不動。
- **新起的火在起火點右邊 5 px、寬 10 px**（`FireSource` 建構子），`Size` 的 setter 和原版的成長都保持火的中心不動
  （兩邊各移動寬度成長的一半）。
- **逃生（FindSafety）用跑的**（`ForceRun`），房間安全度 ≤ 40 時優先度每秒加 100 × (1 − 安全度 / 100)：在著火的房間裡
  大約一秒就超過 bot 手上的工作。
- **打破牆段會爆開**（`Structure.AddDamage` → `SetDamage(createExplosionEffect: true)`）：通海的開口一次開大超過 0.25 時呼叫
  `CreateWallDamageExplosion`：撕裂傷 5 × 開口（附近有別的破洞時較少）、範圍 500 × 開口 px、只在船內、不隨距離減弱、會暈眩。
  撞到海底（`SubmarineBody.ApplyImpact`）會把船上所有人往後推、撞擊 5 以上給鈍器傷，並損壞撞擊點 撞擊 × 50 px 內的牆，
  所以每個被撞開的牆段也會爆開。測試開破洞時用 `SetDamage(createExplosionEffect: false)`。反應爐 2000 px 的 EMP 帶輻射、
  隨距離減弱。從破洞進來的水只往裡面推，不會把人吸出去。
- **破洞會讓原版要潛水衣**（2.22.10 更正；之前寫「光有破洞不會」是錯的）：`HumanAIController.NeedsDivingGear`（v1.15.40.0 :1987-2017，
  Ref R52）把這個房間、或經開著的開口 5 跳內相連的房間裡，開超過 0.55（`Structure.SmallGapOpenness` 0.35 和 `LargeGapOpenness` 0.75
  的中間）的通外開口算進去。有這種開口、水超過 90%、致命水壓或根本不在房間裡，就要潛水衣（不耐水壓的角色）；水超過 60%（濕房間
  超過 10%）或氧氣低於 31%，需要呼吸的角色要任何潛水裝。
- **自動維修要成功率 0.4**：沒有命令時，`AIObjectiveRepairItems.GetTargetPriority`（整個迴圈）和 `AIObjectiveRepairItem.GetPriority`
  都用 `GetTargetPriority(item, character, 0.4)`，而 `DegreeOfSuccess` = (技能 − 要求 + 100) / 200，所以技能比要求低 20 的 bot
  自己什麼都不修。`IsValidTarget` 不看技能：裝置照樣在它的 `Targets` 裡，優先度 0。
- **補漏水在焊槍可及距離的兩倍內永遠不會放棄**（`AIObjectiveFixLeak.Act`）：搆不到但在兩倍內時，走路（`CloseEnough` = 可及距離）
  走到破洞下面就停；走完的路徑仍算有效（`AIObjectiveGoTo`），在那裡放棄的走路只會換一個新的。`RepairTool.CrewAIOperate` 5 秒後放棄，
  但隔著卡住超過 90% 的門時根本不會開始。自動的 `AIObjectiveFixLeaks` 每個通海破洞只派一個 bot，它的忽略清單只在重新被選上時清掉（`OnSelected` → `Reset`），不會定時清。
- **bot 的焊槍可及距離是 186 px，光束其實到 245 px 左右**（2.20.1）。`RepairTool.CalculateReach` 是
  `Range + BarrelPos.X + 2 × ArmLength`，`ArmLength` 的單位是公尺，所以手臂只加了 1 px：焊槍是 150 + 35 + 1。
  `AIObjectiveFixLeak.Act` 要破洞中心在 `AimSourceWorldPos`（碰撞體頂端，站著的人離地板 140 px；在水裡再高 40 px）的這個距離內才開始焊，
  走路的 `CloseEnough` 也是它；`RepairTool.CrewAIOperate` 只在這個距離內瞄準開火（爬梯子時不看距離），超過四分之三就再走近
  （不在水裡只會左右走，在水裡兩個方向都游：bot 會游到破洞旁邊），瞄準 5 秒後結束。光束本身（`RepairTool.Use`）從物品位置加
  `TransformedBarrelPos` 出發，沿物品的方向射 `Range`；物品舉在肩膀前 `Holdable.AimPos`（60 px）的地方。所以玩家站在破洞正下方，
  從肩膀算搆得到約 245 px，bot 只有 186：離地 3.4 公尺的天花板（離瞄準點 222 px）玩家往上瞄就焊得到，原版 bot 永遠焊不到。
  `Repair` → `FixBody` 修的是光束打到的那一段牆（96 px 一段，`Structure.FindSectionIndex`）、在牆的兩端或那段很短時連旁邊一段，
  以及 `MaxOverlappingWallDist`（100 px）內重疊的牆；只要碰到牆就算，而牆上破洞的框是牆的碰撞體每邊加 10 px（`Structure.SetDamage`），
  所以牆面比破洞中心近半個牆厚。CWP 會把光束的距離告訴站在破洞底下的受管理 bot（`WeldReach`）。
- **原版 bot 不會從船外焊。** 補漏水的走路要 `Leak.Submarine == character.Submarine`、而且 bot 在破洞那間房（或相連的房間），
  `CrewAIOperate` 在 `gap.Submarine != character.Submarine` 時直接結束（在水裡的角色沒有所屬的船）。工具本身在船外可以用：
  `Use` 會沿光束修補射程五倍內每一艘船。CWP 用自己的目標做（`AIObjectiveOutsideWeld`）。
- **泡沫手榴彈會修補 10 公尺內所有的牆，不管中間隔著什麼**（`fixfoamgrenade`：範圍 1000、`structuredamage` −200 的爆炸；
  `Explosion.RangedStructureDamage` 對範圍內每一段牆減 200 × (1 − 距離 / 1000)，不檢查視線）。丟在地板上就能封住正上方任何高度的天花板破洞。
- **原版對補洞人數的限制**（`AIObjectiveFixLeaks.GetTargetPriority`，沒有命令時）：同一艘船已經有別的 bot 在補時，
  「在補的人數 ≥ 這個 bot 的目標裡通海破洞數」、「超過 5 人在補」或「超過船上 bot 的四分之三」就是 0。`AIObjectiveFixLeak.GetPriority`
  對別的 bot 正在補的那個洞是 0，別的 bot 在補通往同一間房（`FlowTargetHull`）的洞時乘 0.1。就這樣：完全不看房間裡或破洞外有沒有敵人，
  也沒有「每間房幾個人」。2.19.1 以前 CWP 對損管調度指派補洞的人把第一條整個繞過，一個破洞派一個人。第一條算的是這個 bot 自己的目標，
  所以目標只有一間房的破洞時，只要別處有同樣多的人在補就變成 0：補洞安全分到房間的人不受這一條限制（人數由補洞安全自己管）。
- **「這個破洞是不是這個 bot 的目標」大約每秒問一次**（`AIObjectiveLoop`：每 1 / 優先度係數 秒用 `IsValidTarget` 重建目標清單，
  被拿掉的目標的子工作再 1 秒內消失）。`AIObjectiveFixLeaks.IsValidTarget(gap, character, …)` 是靜態方法，bot 回報破洞前也問它；
  CWP 在它的 postfix 讓 bot 不去某個破洞（擱置的、在火焰範圍內的、補洞安全沒分給它的房間）。
- **火只燒得到沿著房間走得到的人**：`FireSource.DamageCharacters` 除了 `IsInDamageRange`，還要從火到人的
  `Hull.GetApproximateDistance` 不超過火寬 + 範圍 + 火焰高度。關著的門、開口小於 75% 都算不通，所以只看範圍會把牆後、門後、
  豎井上方太遠的人也算進去。
- **`Pump.CurrFlow` 是流量的絕對值**（泵浦關著時是 0），抽出還是灌入要看 `FlowPercentage` 的正負。
- **`Gap.IsHorizontal` 是 true 的是左右相鄰房間之間的開口**（門和通道：高大於寬，`Gap.AutoOrient`）；地板、天花板的艙口是 false。
- **只有滿水的房間有水壓**（`Gap.cs`、`Hull.cs`）：水量 ≥ 容量 / 1.05 時，每個通海的破洞每秒加 15（到壓壞深度 100）×
  大小 / 100 × 開口；兩間滿水的房間開口相通時，壓力每秒以「15 × 開口」拉平，水再溢進滿水的房間時每一格拉近差距的十分之一
  （一秒內就跟上）；沒滿的房間壓力每秒往下掉。沒有抗壓保護（`PressureProtection` 低於深度；潛水衣離極限不到 500 公尺時仍然有保護，
  只是原版找潛水衣時已經想換更深的）的人在壓力 80 以上的房間裡，水壓計時每秒加「壓力 / 5」，計時超過 0.5
  （`PressureKillDelay` × 0.1，實際上馬上）就開始器官損傷，100 就壓死（壓力 100 時約 5 秒）；離開那間計時就歸 0。
- **原版走路的「不安全房間」規則**（`AIObjectiveGoTo.Act`）：沒有命令、目前的目標沒有 `IgnoreUnsafeHulls` 的 bot，要去的房間
  或路上任何一間（包括自己所在的）在 `UnsafeHulls` 裡，就原地停住、3 秒後放棄。沒穿潛水衣時，房間水約 75% 以上或有水壓就算不安全
  （`CalculateHullSafety`），而且看到的房間的安全度全船共用。`AIObjectiveFindDivingGear` 沒有覆寫 `IgnoreUnsafeHulls`，所以
  去拿潛水衣的路一淹水就停住、放棄；`AIObjectiveGetItem` 接著把那件記為不要、改找另一件（live run 128：潛水服目標換了五次）。
- **船員在船內的「找安全處」不會挑安全的房間**（反編譯 1.15.34.1 的 `FindBestHull`：`allowChangingSubmarine` 是 true 時，
  船內每間房的分數都設成 0，而 `Act` 對船員傳的就是 true；還沒用實測確認）。它只會去拿潛水裝備
  （`AllowDangerousPressure`，路徑只檢查 `CurrentHull` 不是 null，完全不看水壓），或簡易閃避、亂走。房間有水壓、又沒有
  潛水衣時，它的優先度是 100，而且在看命令之前就設好，玩家命令不會讓它降下來。
- **叫它不要拿潛水裝的走路，遇到要潛水裝的房間就放棄**（`AIObjectiveGoTo.Act`，`getDivingGearIfNeeded: false`）：
  `NeedsDivingGear(目標房間)`（有水壓、水超過 90% 或 5 個房間內有開超過 0.55 的通外開口：要潛水衣；水超過 60% 或氧氣低於 31%：
  要任何潛水裝；見上）
  而 bot 沒有時，第一格就放棄。進水期間身上沒有任何潛水裝的受管理 bot，CWP 的 postfix 在那裡也要潛水衣。
  在這種房間等是開始不了的，所以 CWP 選躲水壓的房間時不選它們。
- **牆擋得住爆炸**（`Explosion.GetObstacleDamageMultiplier`）：爆炸和肢體之間每一段完好的牆或關著的門讓傷害乘 0.01
  （漏水的牆段乘 0.1，其他擋在中間的東西乘 0.1）。反應爐 750 px 範圍內、隔著反應堆機房地板的 bot 大約只受百分之一。
- **管道（ductblock）也是門**（`doors.xml`），但是 `Impassable`：人過不去，只有水和空氣過得去。比 `AIController.MinGapSize`
  窄的開口原版的路徑也不走（`Gap.CanFitThrough`）。
- **閒著的 bot 會把手上的東西收起來**（`HumanAIController.UnequipUnnecessaryItems`，每個反應週期）：目前和正在做的目標
  允許時（`AllowAutomaticItemUnequipping`：閒著、抽水、充電、操作裝置），放不進格子也放不進袋子的手持物品會用
  `AIObjectiveMoveItem` 收進櫃子。滅火器只能雙手拿（`Holdable` `RightHand+LeftHand`），所以滅火班一解散就馬上收起來。
  `UnequipAutomatically` 為 false 的物品（職業裝備）不收；知道有火時，CWP 對手上的滅火器設成 false。
- **重疊的火會合併**（`FireSource.UpdateAll`）：後面那團被移除，前面那團加寬到蓋住兩團。逐團量寬度變化時，合併會被當成變大
  或變小；CWP 改量被蓋住的地板長度。
- **滅火器沿著噴的方向作用**（`RepairTool`）：沿著瞄準的方向每十分之一長度取一點，熄滅離這些點 100 px 內的每團火，
  到射線打到的東西為止；噴的人背後的火不受影響。
- **火只會從火焰本體蓋到的、開著的開口蔓延**（`FireSource.TrySpreadToNearbyHulls`）：每 5 秒，每個這種開口 15%，
  在隔壁房間離牆 20 px 處起一團新火。關上的門擋得住；火焰範圍照樣從開著的門燒過去。
- **火焰在氧氣充足時每秒每側長 10 px**（`FireSource.Update`），會燒到 √(寬度) × 10 px 內的物品（`DamageItems`），防火容器裡的不算。
  2.21.3 火的時鐘就是到最近的開著的門縫、會爆的物品、會燒的關鍵裝置或人的距離，除以這個成長速度。
- **`DialogFindExtinguisher` 會延遲 2 秒才說**：bot 開始去拿滅火器時（`AIObjectiveExtinguishFire`），所以紀錄裡的
  「得找個滅火器！」比開始拿晚 2 秒，不是開始噴的時候。
- **每根在燒的燃料棒消耗一樣多**（`ReactorBase`）：每根有 `reactorfuel` 標籤、狀態大於 0 的棒子，每秒少 `FissionRate / 100 × GetFuelConsumption()`
  點耐久，不管有幾根、磨損多少；停靠友方前哨站時（`Level.IsLoadedOutpost`、我方、接著）不消耗。`GetFuelConsumption()` 是
  `FuelConsumptionRate` 再依天賦的 `ReactorFuelConsumption` 調整。燃料棒的點數：鈾 100、fulgurium 150、釷 200，品質每一級 +10%；
  還沒燒完時的發熱：鈾 80、釷 100、fulgurium 150。所以剩幾秒要用耐久點數算，不能用百分比（2.20.7 把釷棒和有品質的棒子算少了）。
- **分裂率能升多快**：自動控制時往平衡值 `min(100, 發熱, 50 (負載 + 50) / 發熱)` 移動，每秒最多 5（`Reactor.UpdateAutoTemp`）；
  手動或訊號控制時，任何人都能一下子調到 `min(100, 發熱)`，所以那時的安全時鐘照最壞情況算。好幾根中有一根燒完時，平衡會把分裂率拉高，
  剩下的燒得更快。
- **最後一根在燒的棒子到 0**：發熱立刻變 0，沒有電池撐著的話約 5 秒內停電；只有一個畫面是 0 沒有關係。
- **原版的反應爐操作員**（反應爐上的 `AIObjectiveOperateItem`）要到快 0 才補燃料（`NeedMoreFuel(0.5, ~0)`），多的棒子會丟掉
  （`TooMuchFuel` → `DropFuel`），所以對反應爐下的常駐命令會讓它在去拿棒的整段時間沒電。技能夠的 AI 操作員坐在那裡時會關掉自動控制；
  那個 bot 走開後 `ReactorBase.Update` 會再打開。

- **自動駕駛帶動壓載**（1.15.40.0，2.22.0 的上浮）：`Steering.Update` 沒電時在送出任何訊號之前就返回。自動駕駛開著、一秒內沒有
  `velocity_in` 訊號時跑 `UpdateAutoPilot`；有要維持的位置時，`TargetVelocity` 往 `GetSteeringVelocity(pos, 10)` 靠（目標在 500 單位以外就是全長），
  再把長度限制在 `lerp(100, lerp(0.5, 1, 坐著的人的駕駛技能) × 100, 船朝目標的速度 / 100)`。每一格送出
  `velocity_y_out = lerp((中性壓載 × 100 − 50) × 2, −100 × sign(y), |y| / 100)`；泵浦的 `set_targetlevel` 把它變成目標水位
  `InverseLerp(−100, 100, v) × 100`，全速「往上」就是 0%；被劫持的泵浦不理這些訊號。手動駕駛每一格都把 `TargetVelocity` 拉回玩家的輸入，
  所以從外面寫 `TargetVelocity` 會被蓋掉：要寫 `AutoPilot`、`MaintainPos`、`PosToMaintain`。多人時 `unsentChanges`（兩種建置都有這個欄位）
  讓終端最多每 0.1 秒送一次伺服器事件，帶著自動駕駛、使用者和位置；泵浦和船都在伺服器上模擬。玩家在終端操作時用 `ServerEventRead` 蓋掉自動駕駛。
  一艘船的駕駛台接不接得到泵浦，看它的接線（從 `velocity_y_out` 用 `Item.GetConnectedComponentsRecursive<Pump>`）。
- **製氧機的出力照耐久的平方下降**（1.15.40.0）：`OxygenGenerator.Update` 把流量乘上 `(Condition / MaxCondition)²`；在原版的維修線（80%）時是 64%。
  只有在產氧時才會磨損（`CurrFlow > 0.1`）。

## 母港、加工台和收拾（2.22.1）

從反編譯的遊戲 1.15.40.0 和內容 XML 讀出來的。

- **原版的氧氣瓶配方做出來是空瓶。** `Content/Items/Tools/tools.xml`：`oxygentank` 的加工台配方是 `displayname="OxygenTankEmpty" outcondition="0.0"`
  （2 個鋁）。做氧氣瓶不會增加能用的（半瓶以上）氧氣瓶，要放上架子充氣。`batterycell`、`weldingfueltank`、`extinguisher`、`fuelrod`、
  `divingsuit` 做出來是滿的。
- 1.15.41 的加工台在開工與完工時重讀材料。`MoveIngredientsToInputContainer` 與 `Fabricate` 都呼叫
  `GetSortedSuitableIngredients`。衝鋒槍彈匣的銅既可做彈芯又可做彈殼，重新排序可能多取連接櫃中的一件銅，
  留下一件鋼堵住輸入格。有開工授權的單批請製要保留實物和順序，取消、完成或換手就解除。
- **加工台運轉時會鎖住輸入格和輸出格。** `Fabricator.StartFabricating` 設 `inputContainer.Inventory.Locked` 和 `outputContainer.Inventory.Locked`，
  `CancelFabricating` 解開。每個做出來的東西都經 `OnItemFabricated(item, user)` 通知，帶著開這次的人（`Fabricator.cs:682`）；
  解構儀把開的人記在 `user`。
- **`AIObjectiveGetItem` 指定某一件東西時不看容器的規則。** `DontTakeItems`／`DontTakeItemsUnlessEmergency` 和忽略容器的判斷在搜尋候選的迴圈裡，
  只有用 `IdentifiersOrTags` 時才跑；直接給目標物品時，bot 會走過去從哪裡都拿。CWP 指定物品派人拿時要自己檢查容器（拿東西的把關會做）。
- **原版解構儀有一個不能選的 `Controller`**（`fabricators.xml:257`，`canbeselectedbycharacters="false"`）。`Controller.Select` 只在可以選時設 `User`，
  但 `GetConnectedComponents<Turret>(recursive: true)` 會順著電線找到探照燈（標籤 `searchlight` 的 `Turret`）。以前玩家在解構儀前被當成「在砲塔」。
- **收拾空轉。** `AIObjectiveCleanupItems` 沒有命令時優先度 49.5。`AIObjectiveCleanupItem.Act` 在 `FindSuitableContainer` 找不到地方時放棄；
  `AIObjectiveLoop.CreateObjectives` 把放棄的目標放進忽略清單，但這個清單定時清掉、`Reset`（`OnSelected` 會呼叫）也清掉，
  所以迴圈一直挑同一件：拿起、放下、再來。
- **居民也會修東西。** `AIObjective` 允許 `FriendlyNPC` 在 Team1 的哨站裡做事，所以哨站居民可能正對船員想整修的裝置做 `AIObjectiveRepairItem`。
- **`RelatedItem.AllowBotRefills` 預設是 true**，所以乙醇發電機的 `refuelableitem` 格子 bot 會補（算哨站的燃料機器）。

## 敵船、路徑和物品效果（2.22.2）

對照 1.15.40.0 核對過（反編譯的 DedicatedServer 和該版的官方原始碼，見 `docs/REFERENCES.md`）。

- **重生穿梭艇沒有隊伍。** `RespawnManager` 用 `new Submarine(shuttleInfo, true)` 建出它（`Networking/RespawnManager.cs`），從不設
  `TeamID`，所以是 `None`，跟沒有任務認領的船一樣。可靠的判斷只有 `Submarine.IsRespawnShuttle`；CWP 的 `Sides.PlaceOf` 先看它，再把隊伍不明的船當敵船。
- **任務敵船的隊伍來自任務。** `SubmarineEncounterMission` 擺好位置後設 `MissionSub.TeamID = Team`，所以判斷「敵船」看隊伍，不看船的類型。
- **`Turret.LastFiredTime`** 每次開火都用 `Timing.TotalTimeUnpaused` 設定，AI 和玩家都一樣；CWP 用同一個時鐘比較，分辨在開火和沉默的砲塔。
- **對別人用的物品可能作用在使用者身上。** 有給使用者時，`ItemComponent.ApplyStatusEffects` 會把目標是 `Character`（而且不是
  `UseTarget`）的效果換成使用者。這樣寫的 mod 物品（UNSC Hemostatic Foam）治的是醫官自己而不是病人，所以 CWP 的 bot 只對自己用。
- **`AIObjectiveMoveItem` 被放棄時會把東西丟下**（`OnAbandon`，`DropIfFails` 預設 true）。不這麼做的子類別或替代品，在 bot 拿著東西時不能
  從外面放棄，否則東西會留在它口袋裡。
- **`PathFinder.GetNodePenalty`**：回傳 `null` 表示那一步走不過（+∞）；數值會加進成本，船艙外的一步另外再加。這個委派是每個 finder 一個，
  所以替某個 bot 走路寫的懲罰（CWP 留在船內的屏障），拿那個 bot 只是量路線時也會套用。

## 暫停選單、設定同步、水壓、門和電力（2.22.3）

讀自 v1.15.40.0 的官方原始碼和 LuaCs 1.0.125（見 `docs/REFERENCES.md` R22–R35）；都還沒在遊戲裡看過。

- **暫停選單每次打開都重建。** `GUI.TogglePauseMenu()` 在主選單和 `PreventPauseMenuToggle` 設定時提早返回（後置補丁照樣執行，所以按鈕
  要每個選單實例只加一次）；`PauseMenu` 的第 0 個子元件是背景遮罩，第 1 個是外框，外框裡第一個 `GUILayoutGroup` 放按鈕；加完按鈕原版會
  統一文字大小並重算外框高度。`CreateButton` 把 `PauseMenuOpen` 設成 false，不經過 `TogglePauseMenu`。
- **LuaCs 網路**：`Receive(id, callback)` 存成 `netReceives[id] = callback`，同一個 id 再綁一次是取代，不是多一個；處理函式丟出的例外由
  `HandleNetMessage` 接住；伺服器端從 `ConnectedClients` 找送出的人，所以不會是 null。
- **房主。** `GameServer.OwnerConnection` 是自己開房的那個玩家的連線；專用伺服器沒有（CWP 這時接受有全部權限的玩家，`ClientPermissions.All`）。玩家端看的是
  `GameClient.IsServerOwner`。
- **水壓。** 房間滿了、`LethalPressure` 到門檻就會壓死人；沒保護的角色 `PressureTimer` 上升，過了 `PressureKillDelay` 就死。密封的潛水衣
  算 `IsProtectedFromPressure`。
- **`Door.lastUser` 只在 `ToggleState` 和 `ReceiveSignal` 的「toggle」輸入時設定。**「set_state」（很多船的面板、感應器）改變門的狀態卻
  不動它，所以最後使用者可能是舊的。正在關的門會推開站在門口的人（`PushCharactersAway`）。
- **電力。** 電網重建時拿到新的隨機 id（`PropagateGrid`），所以 id 不是版本號。壞掉或跳脫的東西不在任何電網裡（`ValidPowerConnection`：
  耐久度大於 0、`CanTransfer`），所以往電源路上第一個壞掉的接線盒只能沿電線走（`Connection.Recipients`）才找得到。繼電器的輸出永遠把自己
  當電源；電池的輸出只在有電時才算電源。過載看 `GridInfo.Load` 和 `GridInfo.Power`。

## 畫格、製造機、滅火和破洞（2.22.4）

讀自 v1.15.40.0 的官方原始碼、反編譯的 1.15.40.0 伺服器和 LuaCs 1.0.125（見 `docs/REFERENCES.md` R36–R47）；都還沒在遊戲裡看過。

- **伺服器每一格呼叫一次 `think`，在那一格的 bot 之後。** 專用伺服器的迴圈把 `Timing.TotalTime` 加 1/60 秒、更新畫面（bot 的 AI），
  再呼叫 `CoroutineManager.Update`，LuaCs 在它的後置補丁裡發出 `think`。回合是在協程（`GameServer.StartGame`）裡開始的，LuaCs 的
  roundStart 之前會先讓出，所以重設之前就有畫格；畫格驅動要等重設才開始。
- **bot 每秒重新排序一次工作，彼此錯開。** `HumanAIController.SortTimer` 從 `Rand.Range(0, 1)` 開始，每次 `SortObjectives()` 後設回 1 秒。
  CWP 每秒一輪的節奏照這個速度。
- **做好的東西不會馬上出現在物品清單裡。** `Fabricator` 用 `Entity.Spawner.AddItemToSpawnQueue(...)` 排進生成佇列，然後呼叫
  `CancelFabricating()`，所以 `fabricatedItem` 變成 null 時東西還不存在。前後比較數量要直接數，也要容許生成佇列（CWP 醫護做裝置時直接數）。
- **滅火器在房間外就能噴。** `AIObjectiveExtinguishFire.Act` 在火在 `extinguisher.Range` 內、bot `CanSeeTarget(targetHull)` 時就噴；
  它的 `AIObjectiveGoTo` 在 `Range * 0.8` 停下，常常停在門口或隔壁房間。CWP 把在著火的房間、或和它有通道相連的房間裡的滅火隊員算到場。
- **焊好的破洞會從通道清單消失。** `Structure.SetDamage` 低於漏水門檻時把那一段的通道設成 Open 0 並 `Remove()`，所以補好的洞不在
  `Gap.GapList` 裡，不只是關上。補洞租約一個通道一份；同一間有好幾個洞時，焊工會一份接一份拿。

## go-to、濕艙和重生穿梭艇（2.22.5）

- **重複的 go-to 會完成。** `AIObjectiveGoTo.CheckObjectiveState` 永遠不會讓 `repeat: true` 的 go-to 完成，但 `Act` 會：
  `IsDoneFollowing()` 成立（夠近、看得到目標、沒在爬梯）時呼叫 `OnCompleted()`，停下移動並觸發 `Completed`
  （AIObjectiveGoTo.cs :517–521、:810–826、:1017）。沒有完成處理時 go-to 一直留著，把 bot 停在目標；處理裡把它移掉的話，
  上層下一次 `Act` 會再建一個。（Ref R62）
- **有些房間照名字就是濕艙。** 名字含 ballast、bilge、airlock 或 dockingport 的艙，不管潛艇檔怎麼寫都是濕艙（`Hull.ForceAsWetRoom`）。
  Humpback 18 個艙裡有 9 個。CWP 的巡視從不走濕艙，所以收尾也不要它巡。（Ref R63）
- **重生穿梭艇不屬於任何一方。** 它的 TeamID 是 None，`IsCrewSub` 是 false，裡面的玩家不管靠港沒有都算「在外面」；
  用 `Submarine.IsRespawnShuttle`（重生管理員的清單）分辨。（Ref R63）
- **沒有人會從角色身上拿東西。** 玩家拿走架上的滅火器不放回，那支就一直在他身上：原版 AI 和 CWP 的換滅火器都只拿容器裡或地上的。

## 急救目標、原地治療和製造機的產出（2.22.6）

- **原版急救不收幫不上的病人**：`AIObjectiveRescueAll.IsValidTarget` 要生命值低於救護者的門檻、而且有能治的病症（AIObjectiveRescueAll.cs
  :149–176），所以只剩暫時處置標記的病人不是目標：派 bot 過去只會站在旁邊。CWP 的延後治療先問它（含 CWP 的 postfix）才發工作。（Ref R79）
- **原地治療看起來像在拖人**：`AIObjectiveRescue.GiveTreatment` 用藥時會選取病人（`SelectCharacter`，AIObjectiveRescue.cs :257 起），而
  `Character.CanRunWhileDragging` 對任何被選取、沒有倒地的人都是 false（Character.cs :2306–2312）。所以站著不動的醫官也是「拖人不能跑」；
  CWP 的撤離只在病人倒地、路走得出房間時才算在拖。（Ref R67、R68）
- **沒有人從製造機的產出拿藥**：原版急救只看能拿的物品欄和容器，不看製造機的產出格，雖然那個東西已經算在船上；CWP 的危機做藥會把自己那批取出來。
- **租約結束時，執行器已經放棄了目標**：CWP 的執行器先跑執行器的結束（放棄還在跑的目標、記一次失敗），再跑工作種類自己的結束；想分辨「被叫走」和
  「失敗」的種類要看租約的結束原因，不是看 `Abandon`。

## 火、門、反應爐和死亡的順序（2.22.8）

- **bot 會自己放棄遠處的大火。** `AIObjectiveExtinguishFire.GetPriority` 對沒有命令的 bot：房間裡有活著的敵人就放棄；火勢大於
  0.75、不在傷害範圍、看不到也不近，而房名沒有 reactor、engine、command 時也放棄（AIObjectiveExtinguishFire.cs :29–74）。CWP 的
  救火手保留敵人那條，拿掉遠火放棄：路程工作板已經算過了。（V1；Ref R100、R105）
- **「set_state」不會在門上留下操作者。** `Door.ReceiveSignal` 收到「toggle」會記下送訊號的人，「set_state」不會；切換型的
  `Controller` 每一格都送出狀態、沒有送出者；`Item.SendSignal` 沿著線路保留最早的 `signal.source`；動作感應器送訊號沒有送出者；
  `Item.TryInteract` 用按的人（包括玩家）呼叫每個元件的 `Pick`/`Select`。所以要知道誰真的動了門，得在一秒內從門沿著線路往回找
  （Door.cs :368–394、:856–886；Controller.cs :343–353、:599–630、:725–748）。（V5–V8；Ref R108、R109）
- **AI 離開反應爐時，反應爐會回到自動。** 最後一個 AI 操作者離開時，`ReactorBase.Update` 設 `AutoTemp = true`；`CrewAIOperate`
  只有技能成功率高於 0.3 才加燃料，會自己裝燃料棒（`NeedMoreFuel`），沒有 `Override` 時讓給玩家的設定
  （ReactorBase.cs :168–180、:401–571）。（V9、V10；Ref R110）
- **操作目標的 `Override` 預設是 true，房間不安全時不管怎樣都是 0。** `AIObjectiveOperateItem.GetPriority` 對最後由玩家操作的反應爐
  （不是命令）、已經在運轉的反應爐的自主上電、以及在 bot `UnsafeHulls` 裡的目標都給 0，就算有 `OverridePriority` 也一樣
  （AIObjectiveOperateItem.cs :34、:113、:123–192）。反應爐房著火時所有 bot 都不會去碰控制台，除非 CWP 替唯一的主人解開。
  （V11；Ref R111、R127）
- **電路控制的反應爐不算「手動」。** 最近一秒有 `set_fissionrate`／`set_turbineoutput` 訊號時 `CurrentlyControlledBySignals` 是 true，
  `Reactor.Update` 每一格把目標推向訊號值；這時再開 `AutoTemp` 兩邊會打架（Reactor.cs :115、:162–185）。（Ref R126）
- **電池充到一半。** `PowerContainer.CrewAIOperate` 的「charge」把充電速度調向 `aiRechargeTargetRatio` 0.5；運轉中調整會標
  `HasBeenTuned`（PowerContainer.cs :88–139、:314–344）。（V12；Ref R112）
- **破洞永遠不會全開。** `Structure.SetDamage` 讓壞掉的牆段的缺口最多開到 `LargeGapOpenness` 0.75，而 `AIObjectiveGoTo.SeekGaps`
  只走 `Open ≥ 1` 的缺口：原版從不從破洞游進去（Structure.cs :63、:1389；AIObjectiveGoTo.cs :876–885）。（Ref R116、R117）
- **`CurrentHull` 在缺口旁會慢半拍。** 角色離自己船的缺口 150 px 內時，`Ragdoll.FindHull` 保留原來的房間，所以剛游出破洞的人
  還「在」房間裡（Ragdoll.cs :1180、:1240）。（Ref R128）
- **死亡在傷害呼叫裡面發生。** `CharacterHealth.ApplyDamage` → `KillIfOutOfVitality` → `Character.Kill` 在 `Character.DamageLimb`
  回傳前就觸發 `OnDeath`，所以 `DamageLimb` 的 postfix 在死亡之後才跑：致命的那一槍要在攻擊的 prefix 記下
  （Character.cs :5593–5706；CharacterHealth.cs :663、:1184–1191、:1231）。（Ref R120）

## 工作目標的取消選取（2.22.9）

- **只有最上層的工作目標會被取消選取。** `AIObjectiveManager` 只對前一個目前目標呼叫 `OnDeselected`（AIObjectiveManager.cs :263）；
  子目標只在它自己的上層重排子目標、而且被兄弟目標取代時才收到 `OnDeselected`（AIObjective.cs :294），基底的 `OnDeselected`（:556）
  不會往下傳。所以 CWP 的行程排在 `AIObjectiveRescueAll` 前面時，底下的 `AIObjectiveRescue` 不會直接被通知；拖著的病人會不會因此
  被放下還沒證實（2.22.9 審查 board-2；2.22.10 留到 2.23，要一局來觀察）。（Ref R136）

## 停靠、出港和拿在手上的東西（2.22.10）

- **離港馬上看得到。** `DockingPort.Undock` 在回傳前就移除兩艘船的 `ConnectedDockingPorts`，並呼叫 `RefreshConnectedSubs`；
  `Submarine.IsConnectedTo` 讀的就是那份快取清單（`GetConnectedSubs` 直接回傳它，不配置記憶體）。每秒才抄一次的「停在自家哨站」在離港後
  可能晚一秒，所以出港狀態機即時問哨站（2.22.10 複查 departure-4）。（Ref R150）
- **有些拿在手上的東西放不下。** 卡在手上的物品（`IsStuckInHandSlot`：`CanBeUnheld` 為 false 且拿著；義肢的手持部分就是這樣設的），
  `Item.Drop` 會直接回傳。放下東西後以為它已經離手的程式，要檢查它真的離開了手；出港時的放回現在會把這種東西帶上船，不再重試
  （2.22.10 複查 cleanup-1）。（Ref R149）
- **用名稱找東西只找碼頭這一側；指定一件東西去拿就會走過去。** `AIObjectiveGetItem` 用 identifier 找時搜的是
  `Submarine.GetItems(alsoFromConnectedSubs: true)`，而 `IsEntityFoundOnThisSub` 對相連的船要求隊伍**和類型**都相同：停在主船上的哨站
  不算。所以在自家哨站裡的 bot 這樣永遠找不到船上的藥，反過來也一樣。指定一件物品的建構子沒有這個篩選，會直接走過去；停靠時
  `DockingPort` 把兩邊艙門的 waypoint 接起來，所以走得過去。原版急救先走到病人旁邊，再從那裡找。2.22.10.1（`<CareFixes bringacross>`）
  改成把那一件救命品送過來，不放寬側別規則。（Ref R151）

## 拿東西、急救、交東西和診所（2.22.10.2）

- **指定一件東西去拿，被別人拿走就放棄。** 為一件物品建的 `AIObjectiveGetItem` 把它記成 `originalTarget`；別人一拿著它，目標就放棄，
  不會找另一件。兩趟跑腿挑到同一件時，慢的那個整趟白走，所以醫官挑好的那件現在用手術的鍵認領，手術台整備也會跳過它
  （2.22.10.2 複查 medical-2、supply-5）。（Ref R158）
- **拿東西可能把手上的擠掉。** `AIController.TakeItem` 帶 equip 時，把手上那格的東西移到空的 Any 格，沒有空格就丟在地上；拿失敗會改用
  equip 再試。口袋滿的醫官可能丟掉下一步要用的器械，所以有 `<CareFixes makeroom>`；2.23.1 起會擠掉計畫器械的那一次直接不拿。（Ref R160）
- **別人抓著病人時，急救的人會等。** 病人被別人選取時，`AIObjectiveRescue.Act` 直接回傳或放棄。被拖著走的病人，走在旁邊的醫官不會替他
  做 CPR，所以病人需要 CPR、醫官又在旁邊時，拖運馬上結束（2.22.10.2 複查 medical-1）。CPR 本身就是急救的人選取病人並播 CPR 動作，
  不用任何物品。（Ref R162、R167）
- **交東西兩邊都可能失敗。** `CharacterInventory.TryPutItem` 沒有格子放得下時回傳 false，`Item.Drop` 把東西留在丟的人腳邊。交東西
  現在先放進收件人那間的櫃子。（Ref R165）
- **已經開始的清理不會再檢查一次。** 目標篩選變成 false 後，`AIObjectiveCleanupItems` 仍保留已開始的那次；`AIObjectiveCleanupItem`
  只在 `IgnoreByAI`、要拆解或別人拿著時才放棄：要保留的手術器械得從外面擋。（Ref R166）
- **診所的清單和價格在伺服器上。** `MedicalClinic.PendingHeals` 是伺服器的；價格是第一個實例在無條件進位後的強度下的價格，再經
  `Location.GetAdjustedHealCost`（聲望和價格倍數）調整；沒有前哨站的地點是 `int.MaxValue`。CWP 只讀：從不治療也不付錢。
  （Ref R168、R169）

## 髒污、噴灑器和通風口蟲巢（2.23.0）

- **bot 的噴灑器什麼都不會清。** 伺服器的 `Sprayer.Use` 只回傳 true；上色和清潔只有客戶端替它操控的角色做，再把改過的格子送出去。
  液體在伺服器上照樣會用掉（使用效果：乙醇每秒 0.75）。所以 CWP 在伺服器上直接呼叫 `Hull.CleanSection`。(Ref R232)
- **`Hull.CleanSection` 也會磨掉污漬。** 蓋到那一格的每個貼花少「力道 ÷ 它的大小（每 10,000 px 一份，1 到 25）」；到 0.001 以下時房間下次更新就拿掉，
  `DecalCount` 會變少。它也會把油漆洗掉，不管什麼顏色。(Ref R232)
- **成本**：每次呼叫都走過整個房間的格子算平均髒度。改過的格子 16 個一組、一組一個事件，最快每 0.5 秒、附近有客戶端才送；一個房間的貼花一起一個事件。(Ref R232)
- **`Hull.AverageDirtiness` 只算牆本身髒污顏色的格子**，油漆過的格子從不算髒。
- **Home & Harbor 只弄髒哨站、只在哨站長巢**，不含停靠的船：`Submarine.GetItems(true)` 和 `GetHulls(true)` 不算接在一起但種類不同的船。
  兩件事都在到達時發生：進哨站時變髒、回合開始時長巢，所以離開時掃乾淨，下次就從乾淨開始。(Ref R230)
- **修理工具的火焰只有在通風口有蟲巢時才打得到它**（元件那時才加一個牆類的物體）。任何有 FireDamage 的修理工具都算；會切結構的會傷到後面的牆。
  每一幀丟 0 到 0.5 的數字，高於使用者的成功度就失敗：技能不到的手燒得慢。(Ref R231、R233)
- **原版的火焰工具也吃氧氣瓶當燃料，然後爆炸。** 它們要的內容物有 `oxygensource`，使用效果一秒後把瓶子炸掉：不要替 bot 裝。(Ref R233)
## 從程式買東西和改線（2.23.0）

- **伺服器上買東西一定要有客戶端，而且先扣他的錢。** `MultiPlayerCampaign.GetWallet(null)` 會丟例外。`TryDeductFunds` 先扣客戶端自己的錢包，
  `AllowedToManageWallets` 成立時（ManageMoney、ManageCampaign、房主；沒有能行動的人有權限時放寬給所有人）不夠的才扣船隊帳戶。
  單機只有一個帳戶，沒有客戶端。（Ref R251）
- **`CargoManager.PurchaseItems` 檢查得很少。** 它照商店價格一行一行扣款，付不出的行從傳進去的清單拿掉；不檢查庫存、聲望、解鎖或商人，
  那是商店選單和 `ServerRead` 做的。從選單買還要買的人離商人 250 像素內，除非伺服器允許遠端戰役互動。（Ref R250）
- **買的貨在下一回合開始時才到**，裝箱放在主潛艇的貨艙（`StartGame` 裡的 `CreatePurchasedItems`），除非買的人能用而且選了立即交貨。（Ref R250）
- **改一條線是三個寫入和三個網路事件。** 伺服器收玩家的改線時，每一端先 `Wire.TryConnect`（這一端、一個節點、電線事件），再 `Connection.TryAddLink`，
  每個面板再送一個事件。兩端都接上後電線自己離開物品欄。接線盒的電源腳宣告成輸出，但兩個方向都接。技能達到面板要求的 bot 不會被電：
  `DegreeOfSuccess` 至少 0.5。（Ref R253）
## 箱子、拆解機和居民（2.23.0）

- **箱子裝得下的氧氣瓶比格數看起來少很多。** `ItemPrefab.GetMaxStackSize(Inventory)` 對手提（不能裝在牆上的）或穿戴的容器用
  `maxstacksizeholdableorwearableinventory`；氧氣瓶在那裡是 1，所以金屬箱（20 格、每格最多 32）只裝 20 個。在櫃子或機器裡是一格 8 個。（Ref R241）
- **拆解機會自己把整個輸入拆完**：從最後一格一件一件拆，其他的往後移（`MoveInputQueue`）。運轉時輸入格是 `Locked`，但只有
  `Character.CanAccessInventory` 會看：玩家加不進去，直接呼叫 `TryPutItem` 的程式可以。（Ref R240、R242）
- **拆解一個容器不會拆它裡面的東西**：內容物掉到輸出格（或地上），容器消失。（Ref R240）
- **原版的收拾會清空每個放著的、有 `allowcleanup` 標籤的箱子**（金屬箱、爆裂物箱、化學藥劑箱、醫療箱），一趟一件；拆解命令自己的目標判斷也是問
  `AIObjectiveCleanupItems.IsValidTarget`。（Ref R240）
- **兩手拿滿東西照樣能爬梯、開門**：`BothHandsDisabled` 是被銬住或沒有手。（Ref R243）
- **Home & Harbor 閒著的居民**：閒晃的優先度是 1，他職業最弱的自主工作大約 1.5（59 × 49.5 % × 0.05）；指派的工作站是另外一個命令。（Ref R244）

## 模式和回合的結束（2.25.1）

- **LuaCs 從大廳、回合或編輯器開始才執行模組**（LuaCs 1.0.125 `LuaCsSetup.OnScreenSelected`）。教學和快速開始先呼叫 `StartRound`、再選遊戲畫面，
  所以模組收不到那一回合的 `roundStart`；單人戰役（新開或讀檔）在回合之前就啟動模組。
- **單人遊戲的回合可以不經過 `EndRound` 就結束。** 「儲存並離開」和「離開」走 `GameMain.QuitToMainMenu(bool)`，存檔後丟掉整個 session，沒有
  `roundEnd`。輸掉的回合則會觸發兩次：全滅時的 `EndRound`，接著是 `LoadPreviousSave`。
- **戰役什麼時候存檔。** 有人活著、前往下一個關卡時，在 `EndRound` 之後；單人遊戲的「儲存並離開」；伺服器的 `SaveAndQuitRound`（暫停選單的「儲存並回大廳」，
  只有在友善前哨站）。選單單純的「結束回合」、輸掉的回合、「離開」、關掉遊戲都不存。伺服器在回合開始途中也會存一次（`StartGame`，第一次生成船員 bot 時），
  載入戰役時也會寫一次（`isSavingOnLoading`）。
- **自己開房的玩家離開或關掉遊戲，不會結束回合。** `GameClient.OnClientPeerDisconnect` 請伺服器程式關閉（`ChildServerRelay.AttemptGracefulShutDown`），
  等 2 秒後強制結束；伺服器下一次更新時呼叫 `GameMain.CloseServer` → `GameServer.Quit`，沒有 `EndRound`、也不存檔。「exit」和「restart」也是同一條路。
- **單人遊戲的聊天框會丟掉「;」前面的字**（`CrewManager` 的 `OnEnterMessage`、`GetChatMessageCommand`：當成無線電或私訊指令），所以 LuaCs 的 `chatMessage`
  收到的那一行沒有前面的名字；原本打的那一行是 `ChatBox.ChatManager.messageList` 最新的一筆（索引 1）。單人遊戲的這個事件沒有 client，
  而且每一行進聊天框的都會觸發，bot 說的也是。
- **單人遊戲暫停時 `Timing.TotalTime` 照走**（暫停選單、F3、開著 `PauseOnFocusLost` 而視窗沒有焦點），LuaCs 的 `think` 也照樣觸發；
  `Timing.TotalTimeUnpaused` 會停。伺服器上兩個一起走。多人遊戲的大廳裡開著選單時，玩家端也算暫停。
- **`GameSession.StartRound` 會重算每種病症的治療清單**（`AfflictionPrefab.LoadAllEffectsAndTreatmentSuitabilities`），也在這時擺放物品；補丁在這裡加的東西
  整個回合都在，所以「這一回合沒有 CWP」要在它之前決定。

## 伺服器

- **所有玩家都倒下、也沒有人能重生時，回合會在 120 秒後結束。** 「倒下」是原版的 `IsIncapacitated`（昏迷也算，不只死亡）；
  只要有一個連線的人在用自由視角，回合就不會結束（鐘不走：原版的條件是「每個人都不在自由視角而且倒下」）。
  條件成立時 `GameServer.Update` 一直累加 `EndRoundTimer`，到 `EndRoundDelay` 就結束回合；`EndRoundDelay` 取第一個成立的分支，順序是：
  1. 永久死亡（`RespawnMode.Permadeath`）：120 秒，倒下或死亡都一樣（「沒有及時取得新角色」）。
  2. `AutoRestart`：有人倒下但還活著是 120 秒，全部死亡是 5 秒。
  3. （不是戰役、船到了出口或終點哨站：5 秒，不管玩家有沒有倒下。）
  4. 沒有人能重生（沒有 `RespawnManager`，或兩隊的 `CanRespawnAgain` 都是 false）：120 秒，聊天室說 `CrewDeadNoRespawns`；
     全部死亡也一樣，戰役也是（12-21 那一回合）。
  5. 還能重生的戰役：有人倒下但還活著是 120 秒，全部死亡是 2 秒。
  6. 其他情況計時歸零；只要有一個玩家醒來也是歸零。

  沒有人連線的伺服器也一樣，測試通道會阻止這種情況。`EndRoundTimeRemaining` 是公開的。2.22.10.1 起 CWP 用它替倒下的玩家計價
  （`<CareFixes roundclock>`，只算 120 秒的分支），有 bot 在救時把它停在剩 45 秒（`<CareFixes holdround>`，一回合最多 300 秒）。（Ref R152）
- **停用 AI 的角色不再算是 bot**（`IsBot`）。離所有玩家太遠時會完全停止更新，健康狀況也不會變化。
- **地點可能自己受損**：回合開始 60 秒後，承受不住水壓的牆會隨機受損（`SubmarineBody.UpdateDepthDamage`）。
  測試用的信標站一直淹水，但還沒有確認是不是這個原因。站裡沒有 bot 時也會淹水，所以先確認，再懷疑是 bot 造成的。
