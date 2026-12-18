# NOTES-K4 (2.22.4, damage paths and posts) — for the integrator

Branch `wf/K4`, on top of C0 (061a0b5). Merge order C0 → **K4** → K1 → K3 → K2.

## 1. Edits made outside K4's file list (unavoidable; please keep them at the merge)

| File | Owner | Edit | Why it could not go through NOTES |
|---|---|---|---|
| `DamageControl/Assessment/DamageControl.cs` (`UpdateTail`, :267/:276 at C0) | integrator | the `Dispatch.Settings.Enabled` term dropped from `tail`; the end text `CWP 或損管分派關掉了` → `CWP 關掉了` | D1 deletes the field: without the edit the build fails (spec §12.1 lists these lines "integrator from NOTES") |
| `Combat/Turrets/Gunnery.Draft.cs` (`OfferFor`) | (unlisted) | `clock: PostClock(…)` around the old clock, `stake: PostStake()` added, one summary sentence | C0 placed the Gun offer's "publish lines" in Gunnery.Posts.cs, but the offer is built in `Gunnery.Draft.cs OfferFor`. Restating it in Posts.cs would publish every Gun key twice a second with two different versions (feed churn: "有事才重算"). |
| `Combat/Turrets/Gunnery.cs` (`Reset`) | (unlisted) | one line `ResetStakes();` | the post-stake journal state must be cleared at round start, else the first round after a fight writes a spurious "戰鬥結束" line |

No other package lists these files, so they should merge cleanly.

## 2. tools/ratchet.txt (baselines to lower at the K4 merge)

`lint_cwp.py` on wf/K4: `R20=127/128 R22=424/425 R29=177/177 R30=4/4 R31=0/19`.

- `R31 19 → 0` (target of the K4 merge; spec A4).
- `R22 425 → 424` (the deleted 2.17.1 Log.Line).
- `R20 128 → 127` (optional; the count moved with the deletion).
- R29 did not grow (new code reads `ShipMode`, `Dispatch.On`, never the old flags).

## 3. priorities.xml text (zh-TW; replace in place)

Line numbers are those at C0 (061a0b5).

**:124** (功能損失排序, 損管時):
`    損管時：關鍵裝置的排序一半看功能損失、一半看供電鏈位置與離基地遠近；破洞照損管調度的排名（最急的那組乾艙、進水最多的洞先）。`

**:270**: delete `據點、` in `（都以船員已知的為準，見「感知」；據點、進水速度、關門隔艙也用船員看到的水位。）`.

**:273–:293**: replace the "據點" explanation of steps 2–4 with:
```
    2. 誰先做什麼由「損管調度」（<Dispatch>，見下方）依每個威脅「多久會失去」（秒）決定，反應爐最多 1 人。
       （2.17.1 的「據點」順序在 2.22.4 刪除：從 2.18.0 起它只在 <Dispatch enabled="false"> 時用，實際回合都沒開過。）
    3. 恢復供電鏈：反應爐 → 配電箱/電池 → 泵浦 → 製氧機（之後才是導航、引擎）；非關鍵裝置（門、製造機…）排最後。
```
then keep the existing sub-paragraphs that follow (別處還有破洞時…, 供電路徑…, 先恢復運作…, 沒修完就停手…, 損管中還有破洞時…, 泡在水裡…), with these two changes:
- in `例外：破洞全封好後完全壞掉的關鍵裝置（損管調度開著時：它所在那一組相連的乾艙封好就算）、…` → `例外：它所在那一組相連的乾艙封好後完全壞掉的關鍵裝置、…`;
- delete `據點封好、有電、還有淹水房間時，開泵浦抽水排在修理之前（設定一下就好）。` (the dispatch's pump job does this);
and replace old step 4 with:
```
    4. 電池：電池不夠（25% 以下或沒有電池）時，電力的時鐘就是電池，反應爐通常排第一，但還是只派 1 人，其他人繼續封破洞。
```

**:301**: drop `（2.22.4 起 &lt;Dispatch enabled&gt; 已退休，一律照上面放下。）` → nothing (the behaviour is the only one now).

**:345–:347** (<Crisis>):
```
    已沒有乾燥房間且破洞仍在進水；依目前進水速度所有還沒滿的乾艙 floodeta 秒（預設 60）內會淹滿；
    破洞數 ≥ breachesperhand（預設 3）× 正在補漏水的 bot 數（不算壓載艙、氣閘的破洞）；沒有電力且一半以上房間缺氧。
```

**:349** (損管調度): keep the history sentence; it is still true (`以前損管靠「據點」決定先後…`).

**:382**: `cwp_status 有「損管調度」行。enabled="false" 回到 2.17.1 的據點順序（時鐘照算、威脅行照寫，方便對照）。` →
`cwp_status 有「損管調度」行。（enabled 2.22.4 起已退休：2.17.1 的據點順序刪除。）`

**:411**: `…（<Dispatch enabled> 2.22.4 起已退休。）` → keep as is (still correct).

**<BoardFixes> poststakes sentence (:3204)** → replace with:
```
       poststakes（2.22.4）：全船狀態是「戰鬥」時，砲位和舵位的工作算船的份量（船上人數 × 0.15／0.2，近似值），時鐘是領頭敵人的到達時間，
         沒有就 60 秒（舵：玩家在水裡時取他剩下的空氣和 60 秒較短的）；值班和待命照舊；全船狀態沒上線（<MachineFixes shipmode="false">）時不作用；
         主控台工作板「戰鬥：砲位和舵位改算全船層…」「戰鬥結束：砲位和舵位回到平常的份量」；false＝照 2.22.3。
```

**:3285** (<Crisis> comment): `<!-- 危急等級：所有還沒滿的乾艙幾秒內會淹滿、每個能焊的人要對付幾個破洞 -->`

**:3287–:3288** (<Dispatch> comment): keep (already says enabled is retired).

Also (optional, one sentence in the 損管 section, after the 主控台 line of 損管調度):
```
    舊路徑計數（2.22.4）：回合結束「損管舊路徑：Rank 抬升 a 秒、A3 強修 b 秒、A5/A6 權重 c 秒、A2 派工 d 秒（A2 封洞安全 e 秒，仍在用）、
      Dispatch 自己派 f 次、執行器退回 g 次｜工作板授予 h 次」，[CWP RESULT] 多 oldpath=a/b/c/d/e/f/g/h：決定 2.22.9 能不能刪掉 P1/P2 的根據。
```

## 4. Settings

No new key. `poststakes` already has its key, schema row (Restore, Board tab, applies Now) and labels from C0.
The retirement warning for `<Dispatch enabled>` is C0's standard text; the spec's exact wording
`設定 Dispatch.enabled 已退休（2.17.1 據點路徑已刪除）` would need `SectionReader.Retire` to take a custom text (not K4's file).

## 5. docs/REFERENCES.md

No new number (avoids a clash with K1/K3 over R37). Extend **R3**'s files column with:
`AIObjectiveFixLeaks.cs` (`GetTargetPriority`: the "enough others" cut-off; `IsValidTarget`), `AIObjectiveRepairItems.cs`
(`GetTargetPriority(item, character, requiredSuccessFactor)`, `RequiredSuccessFactor = 0.4`), `AIObjectiveExtinguishFires.cs`,
`AIObjectiveExtinguishFire.cs` (`targetHull`), `AIObjective.cs` (`CurrentSubObjective`); use sites add
`DamageControl/Dispatch/Dispatch.Why.cs`, `DamageControl/Fire/FireFighting.Why.cs` (2.22.4 K4); API use only.

## 6. docs/ARCHITECTURE.md

- A23 (post stakes) add: "clock: the lead threat's arrival, else 60 s (`Gunnery.PostClockSeconds`; the spec's enemy-vessel
  Unstaffed horizon has no accessor); helm: min(player's air, 60 s)".
- Old damage paths: P0 (2.17.1 base-first) deleted in 2.22.4 (D1); P1/P2 kept behind `ActuatorFixes damage` /
  `BoardFixes damageboard`, metered by `OldPathMeter` (D2 decides in 2.22.9).
- "Calls from lower to upper layer": none added by K4 (`Dispatch.WhyUnstaffed`, `FireFighting.WhyUnstaffed` are read by
  K3's App feeds, upper → lower).
