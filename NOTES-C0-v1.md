# NOTES-C0-v1 (2.22.10 C0, SPEC-2.22.10 §3.2 V1, §4.4)

Every `.AddObjective(` outside `Board/Execution/` and `Dev/` at C0 (lint R38). C0 tagged the clear self-safety reflexes
(`// V1 reflex: <why>`) and the player-order site (`// V1 order: <why>`); C0 adds a third tag, `// V1 grant: <why>`, for an
objective a board grant starts (a KindSpec Act / OnGrant, bound by `Executor.Bind`) — the spec names only reflex and
order, but a granted job's own objective is the board's, not an owner pick. The "C0 reading" is a first guess; the owning
package reads each site and either converts it (owner pick → BoardJob) or tags it with a true reason. Removed at settle.

Total 38: tagged 7, untagged 31 (R38 baseline).

```mermaid
flowchart LR
  A["AddObjective site"] --> Q{"who decided?"}
  Q -->|"the bot's own safety"| R["// V1 reflex: why"]
  Q -->|"a player's order"| O["// V1 order: why"]
  Q -->|"a board grant"| G["// V1 grant: why"]
  Q -->|"the feature picked the bot"| B["BoardJob (pinned or offered)"]
```

| file:line | now | package | C0 reading → conversion |
|---|---|---|---|
| Board/Minds/Minds.Cover.cs:218 | untagged | K1 | cover follow started by the board mind's cover pairing → "// V1 grant:" if bound to the cover lease, else a BoardJob |
| Combat/Armory/Armory.Quartermaster.cs:90 | untagged | K3 | owner pick (quartermaster trip) → BoardJob (task: Overhaul/Quartermaster trip tables); the jobswave2=false path stays tagged R36 |
| Combat/Armory/Sidearm.Trip.cs:130 | untagged | K3 | sidearm trip → "// V1 grant:" when started by its BoardJob grant, else BoardJob |
| Combat/Husks/HuskMeds.Doses.cs:65 | untagged | K3 | husk cure dose → "// V1 grant:" when started by its BoardJob grant, else BoardJob |
| Combat/Turrets/Gunnery.Assignment.cs:180 | untagged | K2 | gun seat (Gunnery's own planner) → Gun/Watch on the board (carry-in, task 8); then "// V1 grant:" |
| DamageControl/Doors/DoorControl.FireDoors.cs:101 | untagged | K3 | fire door close → "// V1 grant:" (doorboard on) or reflex if self-safety; read it |
| DamageControl/Doors/DoorControl.cs:171 | untagged | K3 | door job → "// V1 grant:" (doorboard on); the doorboard=false path is kept to 2.23 (R36 kept) |
| DamageControl/Fire/FireSafety.cs:342 | reflex | (C0 tagged) | — |
| DamageControl/Foam/FoamGrenades.cs:190 | untagged | K3 | foam job → "// V1 grant:" (weldboard on); weldboard=false kept to 2.23 |
| DamageControl/Reactor/Meltdown.cs:283 | reflex | (C0 tagged) | — |
| DamageControl/Reactor/ReactorFuel.Owner.cs:276 | untagged | K3 | reactor owner op → "// V1 grant:" (reactorowner on); reactorowner=false kept to 2.23 |
| DamageControl/Reactor/ReactorFuel.WardenSpec.cs:128 | untagged | K3 | warden spec Act → "// V1 grant:" |
| DamageControl/Repairs/WeldReach.Outside.cs:115 | untagged | K3 | outside weld trip → "// V1 grant:" (Seal offer); weldboard=false kept to 2.23 |
| Escort/Order/Escort.Reinforce.cs:268 | untagged | K2 | sortie reinforcement → "// V1 grant:" (helpboard on, Escort.Sortie) ; helpboard=false kept to 2.23 |
| Exploration/Hazards/Hazards.Aboard.cs:212 | reflex | (C0 tagged) | — |
| Logistics/Departure/Departure.Home.cs:214 | untagged | K3 | OWNER PICK: the recall (go aboard) → pinned BoardJob ErrandSource.Recall (§3.3); the line goes |
| Logistics/DivingGear/SuitRun.cs:297 | untagged | K3 | pocket swap inside a suit run → "// V1 grant:" when part of the granted run, else reflex (self-safety: air) |
| Logistics/HomeLoop/HomeJobs.Spec.cs:136 | untagged | K3 | home job KindSpec Act → "// V1 grant:" |
| Logistics/HomeLoop/SubWatch.Keep.cs:67 | untagged | K3 | sub watch keep → "// V1 grant:" (watch lease) |
| Logistics/HomeLoop/SubWatch.Spec.cs:69 | untagged | K3 | sub watch spec Act → "// V1 grant:" |
| Logistics/Upkeep/Upkeep.Round.cs:159 | untagged | K3 | upkeep round (BoardJobs.OldPicks) → BoardJob; the jobswave2=false path stays tagged R36 |
| Medical/Briefing/MedBrief.cs:157 | untagged | K2 | medic stand-by for the briefing → BoardJob or "// V1 order:" if it answers a player's request; read it |
| Medical/Casualty/Casualty.cs:190 | reflex | (C0 tagged) | — |
| Medical/Knowledge/BloodTypes.Board.cs:102 | untagged | K2 | blood typing job → "// V1 grant:" |
| Medical/Supplies/BloodBank.Board.cs:151 | untagged | K2 | blood bank job → "// V1 grant:" |
| Medical/Supplies/BloodBank.Drawing.cs:376 | untagged | K2 | blood drawing → "// V1 grant:" if started by the job, else BoardJob |
| Medical/Surgery/Surgery.Board.cs:136 | untagged | K2 | surgery grant → "// V1 grant:" |
| Medical/Surgery/Surgery.Operate.cs:289 | untagged | K2 | operation start → "// V1 grant:" (surgeon granted by the board, 2.22.9) |
| Medical/Surgery/Surgery.Walk.cs:61 | untagged | K2 | walk to the table → "// V1 grant:" |
| Navigation/Doorways/Doorways.Patrol.cs:154 | untagged | K2 | doorway patrol → intent on the board (doorboard on) / "// V1 grant:"; doorboard=false kept |
| Navigation/Helm/HelmWatch.cs:250 | untagged | K2 | helm grant → "// V1 grant:" |
| Navigation/Return/Stranded.cs:67 | reflex | (C0 tagged) | — |
| Navigation/Return/Stranded.cs:127 | untagged | K2 | SendHome (called by other features) → reflex when self-safety, else a BoardJob for the caller; read the callers |
| Navigation/Stuck/SelfRescue.Cutting.cs:122 | reflex | (C0 tagged) | — |
| Teamwork/Assistance/Teamwork.cs:160 | untagged | K2 | help run → "// V1 grant:" (helpboard on); helpboard=false kept to 2.23 |
| Teamwork/Lending/Lending.cs:111 | untagged | K2 | lend trip → "// V1 grant:" (jobswave2 on) or BoardJob |
| Teamwork/Requests/PlayerRequests.Route.cs:225 | order | (C0 tagged) | — |
| Work/Scheduling/TaskSpawner.cs:207 | untagged | K3 | profile task spawner (the mod's priority tasks) → read: a profile task is the host's standing order ("// V1 order:") or a BoardJob |
