# Contributing

Bug reports, ideas and pull requests are welcome. [繁體中文](CONTRIBUTING.zh-TW.md)

How the code is put together is in [ARCHITECTURE](docs/ARCHITECTURE.md), how to test it in
[TESTING](docs/TESTING.md), and what's surprising about the game itself in
[VANILLA-NOTES](docs/VANILLA-NOTES.md).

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
.\check-all.ps1     # must end with CHECK OK
```

If Steam, LuaCs or the SDK are somewhere else, set `BAROTRAUMA_DIR`, `LUACS_DIR` or `CSC_DLL` (see `tools/env.ps1`).

## How to work

**The repository is the source.** The game runs a copy in `LocalMods/CrewWorkPriorities`.

1. Create a branch and make your changes in the repository.
2. Run `.\inspect.ps1 check` while you work (one build, a few seconds). If you added or changed patches or classes on
   purpose, run `.\inspect.ps1 update` and look at the diff of `tools/patchlist.txt` and `docs/MODULES.md`. Never edit
   either by hand.
3. Run `.\check-all.ps1` before committing.
4. Close the game and run `.\install-to-game.ps1`. It replaces the mod in `LocalMods` and keeps the previous one in
   `tools/work/backups`.
5. Test in the game or on a dedicated server ([TESTING](docs/TESTING.md)). LuaCs compiles the code when the game or a
   server starts, so restart it after every change.

Use `sync-from-game.ps1` only for changes made in the game's copy, such as `priorities.xml` tuned while playing. It
mirrors that copy into the repository, so it refuses if that would overwrite your work.

## Adding a feature

A feature is a static class in the folder of its area. This one is complete and passes the checks:

```csharp
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>A bot that was just treated thanks whoever did it.</summary>
    internal static class Thanks
    {
        internal static Module Register() => new Module("道謝")
        {
            Reset = () => said = 0,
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

        private static int said;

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
   - `Reset`: forget everything that belongs to the round, called when one starts. Forgotten state leads to bugs
     that only show up in the second round.
   - `Sections`: your elements in `priorities.xml`. An element that isn't listed is reported as a typo.
   - `Patches`: see below.
3. **Add it to `App/ModuleList.cs`.** The position decides when its `Tick` runs. It only matters if your feature
   decides what a bot does next.
4. **Document the settings** in `priorities.xml`: in the notes, plus a commented line with the defaults. Every feature
   can be switched off.
5. Add a line to `Reports.Status`, if there's something worth seeing in `cwp_status`.
6. Run `.\inspect.ps1 update`, then `.\check-all.ps1`. Look at the changes to the index and the patch list.
7. Add a scenario (`Dev/DevTest.Scenarios.cs`), ideally with an `off` control that shows what it's like without the
   feature.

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

Orders are content: add them to `Orders.xml` and to all three files in `Texts/`. The four existing orders create their
objectives in a prefix on vanilla's `CreateObjective` (`Escort.CreateObjectivePrefix`). When the same order is given
again, vanilla removes the old one from `CurrentOrders` **before** calling `CreateObjective`. To find a running
objective, keep your own list.

## Style

- Comments and summaries are in English. All in-game text (names, bot lines, the console, settings notes) is in
  Traditional Chinese.
- Comments explain *why*, especially when the code works around vanilla behaviour. Don't just restate the code.
- Match the existing style: four spaces, braces on their own line, `var` where the type is obvious. Use UTF-8 without a
  byte order mark.
- Files are at most 400 lines and named `Type.cs` or `Type.Part.cs`. The
  [architecture notes](docs/ARCHITECTURE.md#files) have the details.

## Pull requests

- `check-all.ps1` must end with `CHECK OK`.
- Describe what changes for the player, and what you tested and how. Say what you didn't test, too.
- For anything that changes bot behaviour, include a log excerpt or scenario result, if possible with an `off` control.
- If code only moves around, include the result of `inspect.ps1 compare` and explain every difference
  ([how to](docs/TESTING.md#checking-a-refactoring)).
- Add an entry to both changelogs if players will notice the change.

## Releasing

1. Set the version in `CrewWorkPriorities/filelist.xml` (`modversion`). If you've tested a newer game version, update
   `gameversion` too.
2. Describe the changes in `CHANGELOG.md`, `CHANGELOG.zh-TW.md`, `workshop/changenote.txt` and the notes in
   `priorities.xml`. If needed, update the READMEs, `docs/COMPATIBILITY*.md` and the workshop description. In
   particular, check the numbers: settings sections (`51/51`) and patched methods (`69`).
3. Run `check-all.ps1` and the [live tests](docs/TESTING.md).
4. Commit and push, then [publish on the Steam Workshop](workshop/README.md).

## License

Contributions are under the [MIT license](LICENSE) of this project.
