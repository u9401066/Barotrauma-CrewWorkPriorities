# Contributing

Bug reports, ideas and pull requests are welcome. [繁體中文](CONTRIBUTING.zh-TW.md)

How the code is put together is in [ARCHITECTURE](docs/ARCHITECTURE.md), how to test it in
[TESTING](docs/TESTING.md), and what's surprising about the game itself in
[VANILLA-NOTES](docs/VANILLA-NOTES.md).

## How a change gets in

**What can a contribution touch, and which boundaries does it cross?**

```mermaid
flowchart LR
    subgraph R["The repository (the source)"]
        S1["Code: CrewWorkPriorities/CSharp/Shared<br/>App, Features, Board, Crew, Foundation, Domain"]
        S2["Content: priorities.xml, Orders.xml,<br/>Texts/, medical.xml, Integrations/"]
        S3["Docs: README, CHANGELOG, docs/<br/>(English + .zh-TW.md pairs)"]
        S4["Memory bank: memory-bank/"]
        S5["Tool rules: tools/structure.txt,<br/>tools/lint_cwp.py, tools/ratchet.txt"]
        S6["Generated: tools/patchlist.txt,<br/>docs/MODULES.md"]
        S7["Reproducible cases: tools/samples,<br/>cwp_board check groups (Dev/)"]
    end
    H["Pre-commit hook:<br/>.githooks/pre-commit"]
    subgraph X["Outside the repository"]
        X1["The game's copy:<br/>LocalMods/CrewWorkPriorities"]
        X2["Steam Workshop"]
        X3["GitHub: tags and Releases"]
    end
    S5 -->|"layers call down only, lint rules"| S1
    S1 -->|"inspect.ps1 update, never by hand"| S6
    R -->|"git commit: staged files only"| H
    R -->|"install-to-game.ps1"| X1
    X1 -->|"sync-from-game.ps1, settings tuned in play"| R
    R -->|"release"| X2
    R -->|"release"| X3
```

**In what order does a change go from an idea to a release, and where does it stop?**

```mermaid
flowchart TD
    A["A change: docs and spec first, then code"] --> B{"Does it fit its layer?<br/>(a folder uses its own layer and below)"}
    B -->|"needs an upper layer"| B1["Stop: wire it in App<br/>(calls from a lower to an upper layer)"] --> B
    B -->|"yes"| C["inspect.ps1 check while working;<br/>inspect.ps1 update if patches or classes changed"]
    C --> D["git add: the code, generated files,<br/>both docs of a pair, memory bank"]
    D --> E["git commit runs .githooks/pre-commit:<br/>checks picked from the staged files only"]
    E -->|"a selected check fails"| E1["Stop: fix, stage again"]
    E1 --> D
    E -->|"selected checks pass"| F{"Docs, diagrams and memory bank<br/>match the change?"}
    F -->|"no"| F1["Stop: update them in the same commit"]
    F1 --> D
    F -->|"yes"| G["Commit: type(scope): subject"]
    G --> H["install-to-game.ps1, play,<br/>cwp_board check in the round"]
    H --> I["Release: sh .githooks/pre-commit --range<br/>previous tag..HEAD"]
    I -->|"fails"| E1
    I -->|"passes"| J["Tag vX.Y.Z, GitHub Release,<br/>Steam Workshop"]
    U["Game or LuaCs updated,<br/>or the maintainer asks"] -.-> U1["publicize.ps1, then check-all.ps1:<br/>the full run"]
```

## Reporting a bug

Use the issue template, and please attach:

- the console log of the session: `Barotrauma/ConsoleLogs/DebugConsoleLog_*.txt` (if you host, the one with `Server`
  in its name). The game writes it when it closes. Bug reports are much more useful with `cwp_trace` on.
- the output of `cwp_status` and `cwp_compat`, and your mod list.

## Setting up

You need Windows, Barotrauma 1.15.x, [LuaCs](https://steamcommunity.com/sharedfiles/filedetails/?id=2559634234)
(subscribed and started once, so its reference assemblies are on your computer), a .NET SDK (developed with 6.0),
Python 3 and, preferably, PowerShell 7.

```powershell
git clone https://github.com/u9401066/Barotrauma-CrewWorkPriorities.git
cd Barotrauma-CrewWorkPriorities\tools
.\publicize.ps1     # once, and again after every game update
git config core.hooksPath .githooks   # once: turns on the pre-commit hook (the day-to-day check)
# .\check-all.ps1 is not a setup step: only after a game or LuaCs update, or when the owner asks (CONSTITUTION Art. 20)
```

If Steam, LuaCs or the SDK are somewhere else, set `BAROTRAUMA_DIR`, `LUACS_DIR` or `CSC_DLL` (see `tools/env.ps1`).

## How to work

**The repository is the source.** The game runs a copy in `LocalMods/CrewWorkPriorities`.

1. Create a branch and make your changes in the repository.
2. Run `.\inspect.ps1 check` while you work (one build, a few seconds). If you added or changed patches or classes on
   purpose, run `.\inspect.ps1 update` and look at the diff of `tools/patchlist.txt` and `docs/MODULES.md`. Never edit
   either by hand. If you changed a setting, a label, a console tag (`LogAreas`), a state machine or the round report,
   run `.\inspect.ps1 docs`: it rewrites `docs/generated/SETTINGS.md`, `MACHINES.md` and `F3-TAGS.md` from the code, and the
   settings the game's main menu shows (`CrewWorkPriorities/Config/MainMenu.xml`, `Texts/MainMenu/`).
   **Generated docs are never edited by hand**; the hook's DOCGEN check (`inspect.ps1 docs -Check`) fails when one
   differs from what the code gives, and also when a hand-written doc names a setting that doesn't exist.
3. Stage your change (`git add`) and commit. The pre-commit hook picks its checks from the **staged files only**, prints
   which ones it selected, and stops the commit if one fails: fix it and stage again. Never skip it (`--no-verify`).
   A passing hook means the selected checks passed, nothing more; never call it a full pass.
4. Close the game and run `.\install-to-game.ps1`. It replaces the mod in `LocalMods` and keeps the previous one in
   `tools/work/backups`.
5. Test in the game or on a dedicated server ([TESTING](docs/TESTING.md)). LuaCs compiles the code when the game or a
   server starts, so restart it after every change.

Use `sync-from-game.ps1` only for changes made in the game's copy, such as `priorities.xml` tuned while playing. It
mirrors that copy into the repository, so it refuses if that would overwrite your work.

**`check-all.ps1` is not part of daily work.** It runs everything (every build, every check) and is only needed after a
game or LuaCs update, when any binding may break, or when the maintainer asks for it.

**Docs come first, in the same commit.** Update the spec or docs before the code, and commit them together: both files
of a pair (`X.md` and `X.zh-TW.md`), the Mermaid diagrams of the behaviour you changed, the changelogs, and
`memory-bank/` (progress first, then activeContext, then decisionLog).

**Replace, don't keep both.** While CWP is in early development a change replaces the old way: remove the superseded
code, settings and switches, update every caller and doc in the same change, and leave the history to the changelogs
and release tags.

**Commit messages** follow Conventional Commits: `<type>(<scope>): <subject>`, where the type is `feat`, `fix`, `docs`,
`refactor`, `test` or `chore`, and the scope is an area or a version (`feat(medical): …`, `fix(2.22.7): …`). Add a body
that says why, and a `Co-Authored-By:` line when an AI helped write the change.

## Adding a feature

A feature is a static class in the folder of its area. This one is complete and passes the checks. What it counts is the crew's,
so `said` stands in its `CrewState`: written as `private static int said;`, then moved by `.\inspect.ps1 crews convert Thanks`,
which also writes `Thanks.CrewState.cs` ([where a new field goes](#where-do-i-put-a-new-field-2260)). A new round starts with a new
object, so nothing here sets the count back.

```csharp
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>A bot that was just treated thanks whoever did it.</summary>
    internal static partial class Thanks
    {
        internal static Module Register() => new Module("道謝")
        {
            Sections = new[] { new SettingsSection("Thanks", Settings.Load) },
            Patches = p => p.Patch(typeof(AIObjectiveRescue), "OnCompleted", typeof(Thanks), postfix: nameof(TreatedPostfix))
        };

        /// <summary>&lt;Thanks&gt;: whether bots say thank you, and how often.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Cooldown = 120f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Cooldown = r.Float("cooldown", 120f, 10f, 3600f);
            }
        }

        private static ref int said => ref Mine.said;

        /// <summary>For cwp_status.</summary>
        internal static string Summary() => $"道謝 {said} 次";

        public static void TreatedPostfix(AIObjectiveRescue __instance)
        {
            try
            {
                if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
                var patient = __instance.Target;
                if (patient == null || !Config.IsManagedBot(patient)) { return; }
                if (Speech.Say(patient, Talk.Chatter, Topic.Medic, "謝謝，好多了！", "cwpthanks", Settings.Cooldown)) { said++; }
            }
            catch (Exception e) { ModLog.Error("Thanks", e); }
        }
    }
}
```

1. **Put it in the right place**, here `Medical/Thanks/Thanks.cs`. Give the class a `/// <summary>`; it goes into the
   module index.
2. **Register it.** `Register()` returns a `Module` with the name shown in reports (Traditional Chinese, like all in-game
   text). Include only what you need:
   - `Tick`: called whenever a bot re-ranks its work. Use your own timer; hundreds of calls a second are normal.
   - `Release`, `Reset`, `Begin`: only for what a new round's new object can't do; most features have none of them. `Release`
     works on the old round's state and takes back what it put outside itself: a handler on a character, a lease. `Reset`
     starts over what is there once for every crew. `Begin` works on the new state: reading a file, for example.
   - `Sections`: your elements in `priorities.xml`. An element that isn't listed is reported as a typo.
   - `Patches`: see below.
3. **Add it to `App/ModuleList.cs`.** The position decides when its `Tick` runs. It only matters if your feature
   decides what a bot does next.
4. **Document the settings** in `priorities.xml`: in the notes, plus a commented line with the defaults. Every feature
   can be switched off.
5. Add a line to `Reports.Status`, if there's something worth seeing in `cwp_status`.
6. Run `.\inspect.ps1 update` and look at the changes to the index and the patch list. Stage them with your code; the
   hook picks the checks they need.
7. Make it checkable where it runs: a read-only line in a `cwp_board check` group (`Dev/DevTest.*`), and a
   reproducible case as a sample in `tools/samples` (with its expected output), never a throwaway script. Don't write
   unit tests that repeat the logic. A server scenario (`tools/devtest/DevTest.Scenarios.cs`, not in the mod, ideally with an `off` control) only
   when a server run is asked for.

### Where do I put a new field? (2.26.0)

**A value changes while playing: whose is it, and where does it go?**

```mermaid
flowchart TD
    F["a new value that changes"] --> T{"one per bot, task, lease,<br/>objective or device?"}
    T -->|"yes, and such an object exists"| O["a field of that object"]
    T -->|no| W{"the same whoever works for whom?<br/>settings, prefabs, the world, the mod itself"}
    W -->|yes| S["a static field; when the CREWS check<br/>can't see it: a shared line with<br/>the reason in crews.txt"]
    W -->|"no, it is the crew's"| R{"must it outlive the round?"}
    R -->|no| C["CrewState: every round starts<br/>with its first value"]
    R -->|yes| L["SessionState: a session line with<br/>the reason in rounds.txt"]
```

For the last two, write an ordinary `private static` field (and its line in `rounds.txt`, when it must outlive the round),
`git add` both and run `.\inspect.ps1 crews convert <Class>`: it moves the field into `Class.CrewState.cs`, leaves the property in
its place and proves that nothing else changed. A table asked only by a name or a number could be a cache for everyone, so
`convert` first wants to know: its `session` line, or a `crew` line in `crews.txt` when every round starts without it. By hand it
is the same two lines, the field in `CrewState` and `private static ref double next => ref Mine.next;` in the class (a
`readonly` list or table: `private static List<Item> found => Mine.found;`). A static field of the crew's is refused by the
hook (`CWP130`), and so are a field that outlives the round without a reason (`CWP131`), a first value that asks a crew's state
(`CWP137`) and a line in `Release`, `Reset` or `Begin` that sets what is new anyway (`CWP138`). How it works:
[Where state lives](docs/ARCHITECTURE.md#where-state-lives-2260).

What a field has to be when a round starts is its first value, and that may ask the clock, the settings or the world:
`next = GameClock.Now + 30.0`. A feature that must forget something **while playing** (the settings changed, the ship docked) has a
method for that, named after what it does (`PlanAgain`, `ForgetWalks`), not `Reset`.

### Rules that save trouble

- **Only act where bots are simulated:** check `Config.IsAuthority` and `Config.Enabled`. For bots, use
  `Config.IsManagedBot`.
- **Player orders always win.** Keep automatic priorities below 60.
- **Don't make bots all-knowing:** ask `Awareness` before acting on something.
- **Recognise items by what they do,** never by name or identifier (`ItemCatalog`, `Weapons`, tags).
- **Create trips through `Managed`,** never with vanilla's `AddObjective` directly. Otherwise a new trip replaces the
  bot's current one.
- **Speak through `Speech.Say`,** with an identifier (`cwp…`) so repeats are held back.
- **Don't call upwards.** If a lower layer needs a feature, see
  [the architecture notes](docs/ARCHITECTURE.md#calls-from-a-lower-to-an-upper-layer).
- **No static field for what the crew does** (2.26.0): two crews would share it
  ([where it goes](#where-do-i-put-a-new-field-2260)). The same for `Submarine.MainSub` (lint R42): take the sub you are given,
  or ask `HomeScope`.
- **Log decisions, not just errors:** a line like `[CWP 滅火] … → …` saying what happened and why. Most bugs are found
  in players' logs.

### Patching vanilla methods

- Always use `p.Patch` in `Register()`. The check for missing methods, the compatibility report and `patchlist.txt` all
  depend on it.
- Use `nameof` for the vanilla method if it's public, and a string if it's private. If there are overloads, also give
  the argument types (`args`).
- The class passed as the third argument must be the one with the patch methods. Harmony looks them up by name, so a
  mistake compiles but fails at runtime. `inspect.ps1 check` finds it.
- Harmony passes arguments to your patch by **parameter name** (`__instance`, `__result`, `___privateField`, or the same
  name as in vanilla).
- Catch exceptions inside the patch. An exception there breaks vanilla code.
- If another CWP patch is on the same method, set `priority` (`Patcher.First`, `Middle`, `Last`).
- Look at the vanilla code first. `ilspycmd` can decompile `DedicatedServer.dll`. Method signatures change between game
  versions, and LuaCs's references may be older than the game. If your call doesn't exist in both, go through `Compat`.

### Adding an order

Orders are content: add them to `Orders.xml` and to the file of every language in `Texts/`. The four existing orders create their
objectives in a prefix on vanilla's `CreateObjective` (`Escort.CreateObjectivePrefix`). When the same order is given
again, vanilla removes the old one from `CurrentOrders` **before** calling `CreateObjective`. To find a running
objective, keep your own list.

### Adding a language

A language is data: one row and its files. Nothing in the code names a language.

1. **The row.** Add a `<language>` to `CrewWorkPriorities/Texts/Languages.xml`; the comment at its top explains each
   attribute. `name` is the game's own name of the language (`language="…"` in the game's `Content/Texts/<Language>`),
   `file` the part used in CWP's file names, `native` what the settings window shows. Leave `complete` out while you work.
2. **The settings window.** Copy `Texts/Settings/Labels.English.xml` and `Menu.English.xml` to `….<file>.xml`, change the
   `language="…"` at the top and translate the texts between the tags. Tags and `[words in brackets]` stay as they are.
3. **The crew's lines.** The same with every `Texts/Lines/*.English.xml` except `Said`, and with `Texts/English.xml` (the
   orders of the command wheel).
4. **The lines written in the code.** `python tools/texts.py missing <file> said > todo.tsv` lists them (key, Traditional
   Chinese, place, what `[0]`, `[1]`… are, English); write lines of `key<TAB>your text` and give them back with
   `python tools/texts.py fill <file> done.tsv`. It writes `Said.<file>.xml` and its line in `filelist.xml`. The same with
   `log` instead of `said` translates F3 and the log file; that part is optional.
5. **`filelist.xml`.** One `<Text file="…" />` line for each file you copied.
6. **Look at it.** With the files in place the language is in the window's *Language* list. What is missing is shown in
   the row's `fallback` language, then in English, so an unfinished language can be tried and even released.
7. **Say it is whole.** Set `complete="lines"` when everything but F3's lines is there (`complete="true"` with those too): from
   then on the hook asks for every new text before a release.

You don't need the tools to help: a pull request or an issue with one translated file is welcome, and so is a correction of
a single line. Player, item and room names come from the game or the mods and are not translated here.

## Style

- Comments and summaries are in English. In-game text (names, bot lines, the console, settings notes) is written in
  Traditional Chinese in the code; players read it in their own language ([languages](docs/ARCHITECTURE.md#main-ideas)).
- Comments explain *why*, especially when the code works around vanilla behaviour. Don't just restate the code.
- Match the existing style: four spaces, braces on their own line, `var` where the type is obvious. Use UTF-8 without a
  byte order mark.
- Files are at most 400 lines and named `Type.cs` or `Type.Part.cs`. The
  [architecture notes](docs/ARCHITECTURE.md#files) have the details.

## Pull requests

- Every commit passed the pre-commit hook. Name the checks it selected; don't claim a full run you didn't do.
- Describe what changes for the player, and what you tested and how. Say what you didn't test, too.
- For anything that changes bot behaviour, include a log excerpt or scenario result, if possible with an `off` control.
- If code only moves around, include the result of `inspect.ps1 compare` and explain every difference
  ([how to](docs/TESTING.md#checking-a-refactoring)).
- Add an entry to both changelogs if players will notice the change.

## Releasing

1. Set the version in `CrewWorkPriorities/filelist.xml` (`modversion`). Versions are `MAJOR.MINOR.PATCH`; a hotfix
   to a released version adds a fourth number (`2.22.0.2`). If you've tested a newer game version, update
   `gameversion` too.
2. Describe the changes in `CHANGELOG.md`, `CHANGELOG.zh-TW.md`, `workshop/changenote.txt` and the notes in
   `priorities.xml`. `CHANGELOG.md` keeps the new release and the one before (and the current line's
   roll-up, when it has one); move the older section to `docs/history/` unchanged (the HISTORY check compares it with the tag).
   The change note holds **what is new since the last upload to Steam**, one release or several,
   and, like the workshop description, stays within 7,800 UTF-8 bytes (the STEAM check). If needed, update the READMEs,
   `docs/COMPATIBILITY*.md`, the workshop description and `workshop/github-about.txt`, and run `.\inspect.ps1 docs`.
3. Commit (`chore(X.Y.Z): …`), then, on the clean working tree, run the hook over everything the version changed:
   `sh .githooks/pre-commit --range <previous release tag>..HEAD` (for example `v2.22.6..HEAD`). It must end with
   `failed=0` and `skipped=0`. Run `check-all.ps1` as well only if the game or LuaCs changed since the previous
   release. Then test in play ([TESTING](docs/TESTING.md)).
4. On that commit, create the `release-X.Y.Z` branch and the annotated tag (`git tag -a v2.22.7 -m "CWP 2.22.7"`). Push
   them, create the GitHub Release for the tag, then [publish on the Steam Workshop](workshop/README.md)
   ([git workflow bylaw](.github/bylaws/git-workflow.md), Article 4).

## License

Contributions are under the [MIT license](LICENSE) of this project.
