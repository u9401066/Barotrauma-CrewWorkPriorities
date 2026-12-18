# NOTES-K2 (2.22.4, wf/K2): edits for the integrator

These changes go in files K2 does not own. Nothing in this list is needed for K2 to compile, and check-all ends CHECK OK
without them.

## 1. priorities.xml `<MachineFixes>` note (replaces the current comment above the element)

```
  <!-- 狀態機（2.22.4）：
       shipmode：全船狀態（靠港、航行、警戒、戰鬥、進水、棄船），每秒依訊號走一步，往下降要先安靜 5 秒；無線電的危急、戰後的補彈與做藥
         （戰後安靜）、潛艇要不要人手都照它；false＝照 2.22.3 的旗標（全船狀態照樣記錄，並記下和舊旗標不一致的次數）；
       botmachine：每個 bot 一個狀態機（有空、工作中、照玩家命令、逃生、休養、倒地、在船外、在前哨站）；找人時先照舊檢查玩家命令、
         不適合工作、逃生，再看狀態（剛照完命令、剛逃生完、剛起來的人多等一下），只會比舊的判斷更嚴；false＝照舊的檢查，狀態機只在旁邊比對；
       leasemachine：工作（租約）狀態的每次改變都照允許的步驟檢查，不合法的照寫，並記一行「[CWP 租約] 不合法的轉移」；false＝直接寫；
       mirrors：保留給陪同出艙和反應爐看守的階段鏡像；2.22.4 沒有做，這個開關目前沒有作用；
       orderask：人命或船的工作快要沒人做，而唯一走得開的 bot 正在照玩家命令時，那個 bot 問下命令的玩家要不要去（只問，絕不改命令；
         同一件工作每分鐘最多問一次）。
       cwp_board legacy 時全部關掉。 -->
```

No setting key was added or removed. The labels of `mirrors` in Texts/Settings may say "(2.22.4 未實作)" / "(not used in
2.22.4)" / "(2.22.4 未实现)". That is optional: the label check passes as it is.

## 2. docs/REFERENCES.md (next free number was R37)

| # | Source | Version | What | Use site | Kind | Notes |
|---|---|---|---|---|---|---|
| R37 | FakeFishGames/Barotrauma | v1.15.40.0 (0d8280eb13) | `BarotraumaShared/SharedSource/Map/SubmarineInfo.cs` `IsOutpost` :180 (Outpost or OutpostModule) | `Board/Roster/BotStates.Tick.cs` `Read` (the AtOutpost signal) (2.22.4, K2) | API use | Also in the DedicatedServer decompile at ds_all.cs:163473 |
| R38 | D. Harel, "Statecharts: a visual formalism for complex systems", Science of Computer Programming 8 (1987) | — | priority (preempting) transitions and the explicit treatment of every (state, event) pair | `Domain/Machines/MachineSpec.Validate.cs` (rules 6, 7), `Domain/Machines/BotMachine.cs` (Preempts) (2.22.4, K2) | idea only | — |

The existing R34 also covers K2's new uses. Add these use sites to its row: `Board/Runtime/WorkBoard.OrderAsk.cs`
(`CurrentOrders`, `OrderGiver`, `IsPlayer`) and `Board/Roster/BotStates.Tick.cs` (`IsIncapacitated`, `IsUnconscious`).

## 3. tools/ratchet.txt

- **R30:** 4 → **0**. All four lease writes now go through `Leases.SetState`.
- **R29:** stays **177**. K2 adds no old-flag read outside the exempt files: `App/ShipSignalSource.cs` reads the flags,
  and Board/Ship/ShipMode.cs reads only the signals.
- **R14:** unchanged at 99. OrderAsk uses `Sides.IsCrew`.

## 4. docs/ARCHITECTURE.md (APPROX)

- **A20:** as reserved. ShipModeRules steps down after 5 s of quiet; the ceilings are timeouts.
- **A21:** as reserved. Add one sentence: "the preempting events (PlayerOrder, ReflexOn, Downed) bypass the dwells; a Reflex
  state blocks only a need with the Escape claim, as the old reflex check did."

## 5. Deviations from the spec / C0 contract (for docs and the settle CHANGELOG)

1. **BotMachine table additions (§3.2):**
   - Outside —ReflexOn→ Reflex, AtOutpost —Downed→ Down, AtOutpost —ReflexOn→ Reflex. Rule 7 needs these: every preempting
     event must leave every state that has a dwell.
   - Outside —Unfit→ OffDuty, AtOutpost —Unfit→ OffDuty. Without them the state could not follow an unfit signal outside
     the sub, and the "looser" self-check would fire.
2. **Rule 7 reading:** a per-pair `Ignore(state, preempting event)` also satisfies rule 7. Down/PlayerOrder, Down/ReflexOn
   and the same-state pairs are ignored on purpose.
3. **`Tracked` additions (owned by K2):**
   - `Alarms` (default true). BotStates and the lease mirror set it to false: their Watched horizons are long leases or long
     walks, which the lease watchdog and expiry already own. These runs are counted in the round line ("超過觀察時限"),
     not raised as I2 red lines.
   - `Silent`, for the lease mirror: the lease journal already says every write.
   - `TimingOut`, `Set` and `PastHorizon`.
4. **`ShipSignals` gained `OldCrisis`, `OldNeedsHands`, `OldQuiet` and `Why`** through `WithOld(...)`. The C0 constructor
   is unchanged.
5. **`bot.ordered.needed` wording:** "[player]，[room]的[what]需要人…" / "…needs someone for [what]…", not the spec's
   "需要人[what]" / "to [what]". The `board.kind.*` values are nouns ("first aid", "the stretcher"), not verbs.
6. **The Combat self-check** accepts any of the engaged sources within 35 s (InCombat, Boarded, or an enemy vessel in
   Assigned/Working). The spec names only InCombat/Boarded, but the mode's Combat target uses all three.
7. **Cut item 1 (escort/warden mirrors) is not shipped.**
   - `MachineFixes mirrors` is inert.
   - AIObjectiveFuelWatch is unchanged; its BotState read was optional.
8. **MachineCatalog's awaiting list:**
   - Until a K3 spec has at least one Ignore, it is checked without rule 6 and without the one-Ground rule.
   - The checker prints a "MACHINE note:" line for each such spec.
   - Once K3's ignore tables land, the full rules apply to those specs automatically.
   - After the K3 merge, `MACHINES … problems=0` needs K3's tables to pass rules 6 and 7. If they don't, the MACHINE
     lines name the pairs.
