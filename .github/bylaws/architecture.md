# Bylaw: Architecture

> Parent: [CONSTITUTION](../../CONSTITUTION.md), Chapter 2. [繁體中文](architecture.zh-TW.md)

How the source in `CrewWorkPriorities/CSharp/Shared` is layered, how features plug in, and when the layer check may get
an exception. The reasons behind it are in [ARCHITECTURE](../../docs/ARCHITECTURE.md); who uses what is in the
generated [module index](../../docs/MODULES.md).

**Which folder may use which, and how does a lower layer reach a feature anyway?**

```mermaid
flowchart TD
    APP["6. App, Dev<br/>CrewWorkPrioritiesPlugin, ModuleList, Wiring,<br/>BoardKinds, RosterClaims, cwp_board check"]
    FEAT["5. Features<br/>Work, Combat, Medical, DamageControl, Escort,<br/>Logistics, Navigation, Integrations ..."]
    BOARD["4. Board<br/>WorkFeed, Roster, Leases, Executor,<br/>WorkBoard, Journal, cwp_board"]
    CREW["3. Crew<br/>WorldState, ShipFacts, Awareness, Speech, Lines"]
    FOUND["2. Foundation<br/>module engine, priorities.xml settings,<br/>ItemCatalog, Compat, Audit"]
    DOM["1. Domain, pure<br/>ClearingHouse, LeaseRules, machines,<br/>plain values only"]
    APP --> FEAT --> BOARD --> CREW --> FOUND --> DOM
    APP -.->|connects delegates in App/Wiring.cs| CREW
    APP -.->|KindSpec per kind in App/BoardKinds.cs| BOARD
    BOARD -.->|never names a feature| FEAT
```

**I need something from a higher layer: in which order do I try the ways out, and where do I stop?**

```mermaid
flowchart TD
    N["Code in a lower layer needs a feature"] --> F{"Is it a fact<br/>the features share?"}
    F -->|yes| D["Move the fact down to Crew<br/>as ShipFacts was split from DamageControl"]
    F -->|"no, a decision"| W["Declare a delegate with a safe default,<br/>connect it in App/Wiring.cs"]
    D --> C["Stage, then the pre-commit hook<br/>runs inspect.ps1 check"]
    W --> C
    C -->|structure problem| S["Stop: fix the code.<br/>No allow line in tools/structure.txt<br/>just to pass"]
    C -->|passes| M["Look at the docs/MODULES.md diff:<br/>a new dependency shows there"]
```

## Article 1: Layers

| Layer | Folders | May use |
| --- | --- | --- |
| 6. App | `App`, `Dev` | everything |
| 5. Features | `Work`, `Teamwork`, `Combat`, `Medical`, `DamageControl`, `Logistics`, `Escort`, `Hauling`, `Exploration`, `Navigation`, `Duties`, `Integrations` | each other and layers 1–4 |
| 4. Board | `Board` | layers 1–3; never names a feature |
| 3. Crew | `Crew` | layers 1–2 |
| 2. Foundation | `Foundation` | `Domain`; knows no feature |
| 1. Domain | `Domain` | the .NET base library only |

1. A folder uses its own layer and the ones below it, never one above. `tools/structure.txt` lists the layers and
   `inspect.ps1 check` enforces them.
2. Features may depend on each other; the module index lists who uses whom, so a new dependency shows up in the diff.
3. Inside an area, each subfolder is one submodule (`Medical/Triage`). CWP uses one namespace; the folders and the check
   are the boundaries.
4. `Integrations` holds one folder per other mod. Core and feature code never name another mod (lint R26).

## Article 2: `Domain` stays pure

No game type, no clock or chance (the time is a parameter), no mutable static state. `structure.txt` marks it
`pure Domain`; `inspect.ps1 structure` and lint R13 check it. The replay runner (`tools/replay`) compiles `Domain` alone,
so a game type there breaks the replay build.

## Article 3: Calls from a lower to an upper layer

1. First ask whether the shared part belongs lower: a **fact** usually belongs in `Crew`, a **decision** in the feature
   that makes it.
2. If not, the lower layer declares a delegate with a safe default, and `App/Wiring.cs` connects it. The board's
   connections are in `App/BoardKinds.cs` (a `KindSpec` per kind, the live checks, the legacy round) and
   `App/RosterClaims.cs`.
3. Every new delegate is added to the table in
   [ARCHITECTURE](../../docs/ARCHITECTURE.md#calls-from-a-lower-to-an-upper-layer) in the same commit.

## Article 4: Features register themselves

1. A feature is a static class in the folder of its area. `Register()` returns a `Module` with the name shown in reports
   (Traditional Chinese) and only what it needs: `Tick`, `Release`/`Reset`/`Begin` (Article 9), `Sections` (its elements in
   `priorities.xml`), `Patches`.
2. It is listed in `App/ModuleList.cs`. The position decides when its `Tick` runs; the list is never sorted.
3. Patches go through `p.Patch` only, and the third argument is the class that contains the patch methods. Patch methods
   catch their own exceptions (`ModLog.Error`).
4. Its settings are documented in `priorities.xml` (notes plus a commented line with the defaults), and it can be
   switched off.
5. After changing classes or patches on purpose, `inspect.ps1 update` regenerates `docs/MODULES.md` and
   `tools/patchlist.txt`; the diff is read before staging. Neither file is edited by hand.

## Article 5: Shared owners

Contested state has one owner, and the others ask it: what a bot carries (`CarryLedger`), where an item belongs
(`Storage.HomeFor`), empties (`Empties.Stow`), turret seats (`Gunnery.Move`), patients (`Patients.KindOf`, `InCare`,
`IsUrgent`), our team (`OnOurTeam()`, lint R14), the combat mode and outfits (lint R15, R16), whether a bot is free
(`Roster.Free`, `Roster.WhyNot`), objective lists (`WorkBoard.Apply`; no `SortObjectives()` anywhere). A new private
copy of such a test is a bug.

## Article 6: Files

`Type.cs` or `Type.Part.cs`, all parts of a class in one folder, at most 400 lines, a `/// <summary>` on every class and
part. Comments are in English and explain why; in-game text is Traditional Chinese with an area tag. A static
initializer never reads a field in another file (LuaCs doesn't order the files).

## Article 7: Exceptions in `tools/structure.txt`

`structure.txt` takes two kinds of exception: `allow <type> <type it uses> | why` (a call upwards) and
`long <file> | why` (a file over 400 lines). There are none today. An exception:

1. is the last resort, after moving the shared part down (Article 3.1), a delegate (Article 3.2) and splitting the file
   have been tried and the reason they don't fit is written down;
2. carries that reason on its own line, naming the version that added it;
3. is recorded in `memory-bank/decisionLog.md` and mentioned in the commit body;
4. is never added only to make the check pass, and is removed in the change that makes it unnecessary.

The same holds for raising a lint ratchet in `tools/ratchet.txt`: only the integrator edits it at a merge, and only
downwards. A line in `tools/crews/crews.txt` or `rounds.txt` (2.26.0: whose state a static field holds, what a new round makes
of it) says a fact about the field, with its reason on the line; one that isn't true just to pass the check is such an
exception too, and worse: two crews would share the state without a word.

## Article 8: Direct rewrite and the 2.22.9 removal

Following [Constitution Article 14](../../CONSTITUTION.md#article-14-rewrite-directly): 2.22.9 (decision D1) deleted the
2.20.7 paths, `cwp_board legacy` and the restore switches with round evidence. Off means vanilla: a feature has a Feature
switch, board code in an owner runs inside `WorkBoard.Guard(kind, board)` (repeated exceptions hand the kind to vanilla
for the round), and a fix to existing behaviour replaces the old code directly, with callers, settings notes and docs
updated in the same commit. The restore switches still kept (`Fixes.KeptRestore`, lint R36's `// R36 kept <key> 2.22.10`
tag) run their old pick only when their own switch is false; 2.22.10 decides them.

## Article 9: State belongs to a crew (2.26.0)

1. What a class remembers about the crew stands in its `CrewState` (for a round) or `SessionState` (from load to unload), one
   object per class and crew, found through `Crews.Now`; what there is one of per thing stands in that thing (the job, the
   lease, the objective). How it works: [ARCHITECTURE](../../docs/ARCHITECTURE.md#where-state-lives-2260); which one a new
   field needs: [CONTRIBUTING](../../CONTRIBUTING.md#where-do-i-put-a-new-field-2260).
2. A static field holds only what is there once whoever works for whom: settings, what prefabs and other mods are, the world,
   the mod itself. `CWP130` in `tools/ratchet.txt` is 0 and stays there: a crew's state in a static field stops the commit.
3. A new round makes a new `CrewState` (`Crews.NewRound`): nothing sets one back. What must outlive the round says so in
   `rounds.txt`, with the reason. A module's `Release` (old state), `Reset` (what is there once for every crew) and `Begin` (new
   state) hold only what a new object can't do (`CWP138`). Nothing that outlives the round holds an object of a `CrewState`.
4. A state's first value may ask the clock, the settings and the world, never a crew's state (`CWP137`). Only the game's own
   thread touches a crew's state, and only `Crews` makes the objects.
5. A change to how state is held is checked with `inspect.ps1 crews prove` (`PROVE the same`, or every difference explained).
