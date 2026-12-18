# NOTES-K1 (2.22.5, open water) — for the integrator

K1 touched only its own files plus the generated `docs/MODULES.md` (inspect.ps1 update). Nothing below is required for
CHECK OK; each item is a request for an integrator-owned file.

## 1. tools/hotpaths.txt (SPEC §5 K1 task 4: "this file joins hotpaths.txt")
Add `Escort.UpdateReinforce`. Its body now has 0 R19 hits (the per-second LINQ became reused lists:
`sortieWalk`, `parties`, `partyFoes`; ReadParty/PartiesInto in Escort.Shadow.cs), so R19 stays 12.

## 2. docs/REFERENCES.md
- R48: widen the cited range to `:1081–1104`. Boarding.Water.Build also takes vanilla's own filter at :1081 (IsHandcuffed,
  IsPet, ForceDisableTargetingTimer > 0, IsIncapacitated, !Enabled). Use sites to add: `Dev/DevTest.WaterSmoke.cs` (the
  direct scan of check (a)).
- R49, R50, R51, R52: the use sites are as C0 wrote them (Boarding.Water.cs, Boarding.WaterWay.cs).
- No new reference was needed.

## 3. docs/ARCHITECTURE.md APPROX list (C0 numbering)
- A29: a threat within waterrange counts as known to the crew. There is no line-of-sight test (`Boarding.Water.Read`).
- A30: the outside leg of a water sortie is a straight swim. The swim time is HullChart's straight line at
  HullGraph.DefaultSpeed, because the chart does not know the water; the suited speed class is not used for it. The lanes and
  the hostile term are read at points HostileReach apart, at most 10, with the target last (`HazardMap.AppraiseOutside`).
- A31: an armed human outside weighs BoardThreat 0.3, the same as aboard a vessel. Its outside danger is WaterHumanDanger 0.05.
- A34: a monster weighs 0.3 × min(3, CombatStrength / 100) armed humans. Its outside danger is vanilla's CombatStrength / 5000.
- New, unnumbered:
  - The `water.nobody` StayInside rule: the enemy-vessel line that already said "stay inside" counts as said when the
    StayInside window opened (30 s).
  - Fighters near a water charge are crew who are away from the sub, not crew inside it.

## 4. priorities.xml note (IncidentFixes, waterparty), wording proposal
After "false＝舊的增援觸發（2.22.4）。" add:
"需要 boarding 開著、工作板也管登艦（否則仍用舊的增援觸發）；敵船開火時（不准出艙）船外支援全部擋下，已經出去的人叫回來。"

## 5. Lines (optional, not required)
`water.nobody`'s [why] reuses existing ids:
- risk.term.lane: StayInside and turret lanes;
- risk.term.high: too dangerous;
- incident.why.busy and incident.why.nobody.

If the integrator wants dedicated words, add `water.why.stay` and `water.why.lane` in three languages, and K1's WhyWords
(Boarding.WaterLines.cs) is the one place to switch.

## 6. Contract notes and deviations
- `Boarding.Cover` is now `internal` (it was `private`). The nested `Water` class's internal members take it (`TakeOver`,
  `Granted`), and C# requires consistent accessibility. No signature changed.
- The old send loop is skipped only while `Boarding.Water.Live` holds: waterparty, boarding, the board on for Boarding, and
  the server. With waterparty on but boarding off, the old trigger still sends people, so somebody always can.
- Extra members beyond the C0 contract:
  - Boarding.Water: Live, LastTick, LiveSince, Requests, Nobody, IsCharge, Answered, IsWater, OnVessel, SeenAt, Explain,
    NoteDiff, TopReason, PlaceWords, KeepAboard, ToExit, TakeOver, Granted, Ends, Episode.
  - Escort: LastSendAt, DistanceToCrewSub (moved from Escort.Reinforce.cs, now internal).
- The `[CWP 增援] 舊規則/工作板不同` line is written with `Log.Detail(LogArea.Combat, …)`. The tag 增援 maps to Combat
  in LogAreas.cs:75.
- Escort.cs, Escort.Registry.cs, Escort.Places.cs, PickReinforcement, StayInside and BattleDoors.cs are unchanged.
