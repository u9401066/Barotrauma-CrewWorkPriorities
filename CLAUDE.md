# CLAUDE.md

Instructions for Claude Code in the Crew Work Priorities (CWP) repository. This file only points the way; the rules are
elsewhere.

1. Read [CONSTITUTION.md](CONSTITUTION.md) first: it is the highest rule.
2. Then the bylaw for the task, in [.github/bylaws](.github/bylaws/): `architecture`, `git-workflow`, `memory-bank`,
   `verification`, `docs-visual` (English, with a `.zh-TW.md` version each).
3. Then [AGENTS.md](AGENTS.md): commands, coding rules, safety, and what is easy to get wrong.
4. Where work stands: `memory-bank/activeContext.md` and `memory-bank/progress.md`.

The short version:

- Docs first; English and Traditional Chinese docs change together; every key doc keeps its two Mermaid diagrams.
- Stage, let the pre-commit hook run the checks it selects from the staged files, and report exactly which ran. No CI,
  ever. `tools/check-all.ps1` only after a game or LuaCs update, or when the owner asks.
- Update the memory bank (`progress` > `activeContext` > `decisionLog`) with every important operation.
- Commit messages: `<type>(<scope>): <subject>` with a `Co-Authored-By:` trailer. Don't commit, push, tag or publish
  unless asked.
- The repository is public: no personal names, e-mail addresses, user paths, Steam IDs, server or save names.
