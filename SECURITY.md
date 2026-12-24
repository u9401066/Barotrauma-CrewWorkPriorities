# Security policy

[繁體中文](SECURITY.zh-TW.md)

## What runs where

CWP is C# code that LuaCs compiles and runs inside the game when C# is allowed (`CsRunPolicy`). It runs with the game's
own rights, on the machine that hosts the round: the dedicated server, or your computer when you host from the game. The
game client also runs the settings window. Anyone who installs CWP trusts this code as much as the game itself, so a bug
here can matter to everyone who hosts with it.

## Supported versions

| Version | Fixes |
| --- | --- |
| The latest release (2.22.x) | Yes: a fix comes in the next version (a hotfix is a four-part version such as 2.22.6.1) |
| Older releases | No: update to the latest release |

## What to report privately

- A way for a player who isn't the host to change the settings, run a `cwp_*` console command, or get more than the
  chat requests (`!bring`, `!craft`, `!need`, `!cancel`, `!status`, `!help`; 2.23.0: `!buy`, `!skip`, `!operate`, `!refuse`, `!wire`)
  allow; above all, spending money without vanilla's permission, or answering for another player.
- A chat line, an item or a settings file that crashes the host or makes CWP read or write files outside its own
  places (`ModConfigs/CrewWorkPriorities/settings.xml` and `settings.prev.xml`; `medical.txt`, `catalog.txt` and the
  board's `record_*.jsonl` written by console commands).
- The dev test harness (`tools/devtest`, `devtest.flag`) in a shipped mod.
- Personal data in the repository or in a release: player names, Steam IDs, save names, Windows user paths.

Bugs in vanilla Barotrauma or in LuaCs go to those projects. That LuaCs runs C# mods with full trust is how it works,
not a CWP issue.

## How to report

1. Use GitHub's private vulnerability reporting on this repository: the **Security** tab, then **Report a
   vulnerability**.
2. If that isn't offered, open an issue that only says you have a security report, with no details. The owner will
   find a private way to talk.

Please include the CWP version (`modversion` in the mod's `filelist.xml`), the game and LuaCs versions, what you did and
what happened. Don't post exploit details, unedited logs or save files in public. Replace player names and Steam IDs in
any log you share (`Player1…`, `Bot1…`, as in `tools/samples`). Look through a `console_` file (2.27.0, `logs/`) before you post it: it
holds everything the game's console got, your account's name included (the Windows user name in paths is written as `%USERPROFILE%`).

This is a hobby project with one owner: there is no fixed response time. A confirmed problem is fixed in the next
version, and its CHANGELOG entry lists it under **Security** once the fix is released.

## No secrets in the repository

The repository is public and holds no keys, tokens or passwords: the Steam Workshop upload is done by the owner in the
game, not from here. Never commit secrets, personal paths, Steam IDs or save names, and de-identify a log before it
becomes a sample.
