# Tools

Windows PowerShell scripts and Python used to check CWP before a release. Paths default to a standard Steam install;
override with `BAROTRAUMA_DIR`, `LUACS_DIR` (the LuaCs workshop folder) or `CSC_DLL` (Roslyn's `csc.dll`, from a .NET SDK).
Generated files go to `tools/work/` (git-ignored).

| Script | What it does |
| --- | --- |
| `publicize.ps1` | Publicized copies of the installed game assemblies (run once per game update). |
| `build.ps1 -Target DedicatedServer\|Barotrauma -RefSet luacs\|game` | Compiles the mod like LuaCs does (recursive `CSharp/Shared`, LuaCs's global usings). `luacs` = the references LuaCs ships (what the game uses), `game` = the installed game. |
| `bindcheck.ps1 -Dll <built dll>` | Resolves every game type/member the build references against the installed game (catches what would be a `MissingMethodException` in play). |
| `checkpatch.ps1 patchlist.txt <game dll> <built dll>` | Every Harmony target in `patchlist.txt` exists with those argument types; the patch methods exist with the parameter names Harmony injects. Update `patchlist.txt` when `Core/Modules.cs` changes. |
| `lint_cwp.py <CSharp/Shared>` | Static rules for bugs that shipped once. |
| `check-all.ps1` | All of the above, plus every XML file parses. Exit code 1 on any failure. |
| `make-preview.ps1` | Draws `PreviewImage.png` (the workshop preview). Run with `powershell.exe` (5.1). |
| `sync-from-game.ps1` | Copies `LocalMods/CrewWorkPriorities` (where the mod is developed and played) into the repo. |
| `install-to-game.ps1` | Copies the repo's mod into `LocalMods` (with a backup), for testing a checkout. |

## Live tests

`CrewWorkPriorities/CSharp/Shared/Dev/DevTest.cs` is a harness for a dedicated server, inert unless
`LocalMods/CrewWorkPriorities/devtest.flag` exists. Start `DedicatedServer.exe` (another port, a password), then write
commands into `LocalMods/CrewWorkPriorities/devtest_cmd.txt` (read once a second): server console commands
(`gamemode 0`, `botcount 6`, `startgame`) and `cwp:` commands: `cwp:selftest`, `cwp:bots`, `cwp:inv`, `cwp:orders`,
`cwp:arms`, `cwp:scenario <name>` with `suit`, `recharge`, `refill`, `rotate`, `floor`, `floor2`, `pockets`,
`escortkit guard|assist`, `escortspace` (a helper makes room), `escortout [flood]`, `trail`, `battle [species] [count]`,
`haul`, `mine [near|sub] [threat]` (attached ore outside; no god mode, it counts as immune to pressure and skips the suit),
`aside [off]` (out of the line of fire), `wounded`, `fuel same|heavy|double|keep` (watch the temperature, not just the
rods), `hatch [up] [off]`, `hatchfix [off]`, `chamber [up] [off]` (between two shut hatches; the outer one must stay
shut), `patrol`, `fire [off]`, `brackets`, `check` (departure check), `boss [species]` (an idle boss next to the sub; it must be seen from a periscope),
`medic` (the medic without medicine, a crewmate bleeding); `cwp:quiet` (vanilla noise lines go out once per crew),
`cwp:shelves` (crate shelves and whether their crates count as storage); `cwp:perf` (cost per feature) and
`cwp:cpu [seconds]` (whole process, CWP on and off in turns; that time counts as "on" in `cwp:perf`). `off` runs the
control: compare in the same round, rounds differ a lot. On an empty server monsters are disabled, so a test hostile
needs `Params.DisableDistance` raised; loose items outside sink, hold them in place. Switch the submarine with the console command `submarine <name>` before
`startgame`. Results are
`[CWP 測試]` lines in the server output. Delete `devtest.flag` afterwards.
