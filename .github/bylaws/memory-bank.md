# Bylaw: Memory bank

> Parent: [CONSTITUTION](../../CONSTITUTION.md), Chapter 3, Article 9. [繁體中文](memory-bank.zh-TW.md)

`memory-bank/` is the project's long-term memory: where work stands, why things were decided, and how the code is
shaped, so the next session (a person or a coding agent) doesn't start from nothing. It complements the published docs;
it never replaces them.

**Which memory file holds what, and where does it stop and a published doc begin?**

```mermaid
flowchart LR
    subgraph MB["memory-bank/ (working memory)"]
        PB["projectBrief.md<br/>what CWP is, goals"]
        PC["productContext.md<br/>players, game, LuaCs, other mods"]
        AC["activeContext.md<br/>current focus, open questions"]
        PR["progress.md<br/>Done, Doing, Next, Blocked"]
        DL["decisionLog.md<br/>D1, D2 ... and amendments"]
        AR["architect.md<br/>layers, board, wiring"]
        SP["systemPatterns.md<br/>recurring patterns"]
    end
    subgraph PUB["published docs (for readers)"]
        CL["CHANGELOG pair"]
        RM["README pair, ROADMAP pair"]
        DOC["docs/ARCHITECTURE, docs/TESTING,<br/>docs/design"]
    end
    PR -->|a finished version becomes| CL
    DL -->|a decision that changes behaviour is described in| DOC
    AR -->|"summarises, links to"| DOC
```

**When I do something important, which file do I update first, and when do I stop?**

```mermaid
flowchart TD
    O["Important operation:<br/>a step starts or ends, a merge, a decision,<br/>a release, a play report"] --> P["1 progress.md"]
    P --> A["2 activeContext.md"]
    A --> Q{"Was something decided?"}
    Q -->|yes| D["3 decisionLog.md"]
    Q -->|no| R{"Did layers, wiring or<br/>a pattern change?"}
    D --> R
    R -->|yes| S["architect.md, systemPatterns.md"]
    R -->|no| C{"Private detail in the text?<br/>names, paths, Steam IDs, save names"}
    S --> C
    C -->|yes| X["Stop: de-identify before staging"]
    C -->|no| G["Stage with the change it describes"]
```

## Article 1: The files

| File | Holds | Changes |
| --- | --- | --- |
| `projectBrief.md` | What CWP is and what it is for; the owner's goals | Rarely |
| `productContext.md` | Who plays it, the game and LuaCs versions it targets, mods it works with, the testing policy | When a requirement changes |
| `activeContext.md` | The current focus: version step, branch, open questions, the next concrete action | Every session that works |
| `progress.md` | `Done` (with date and version), `Doing`, `Next`, `Blocked` (with the reason) | Every step |
| `decisionLog.md` | Decisions with an ID, newest first: the design doc's `D1`, `D2`, `D-6.x` keep their IDs, project and policy decisions are `G1`, `G2`…; every amendment of the constitution is recorded here before it is made | Every decision |
| `architect.md` | The layers, the work board, the wiring, the frame driver, in short, linking to ARCHITECTURE | When the architecture changes |
| `systemPatterns.md` | Patterns that recur: shared owners, `Register()`, kind specs, self-check groups, decide-then-apply | When a pattern is added or retired |

## Article 2: When to update which

✅ required, ⚪ when relevant, – not needed.

| Operation | progress | activeContext | decisionLog | architect | systemPatterns | productContext |
| --- | :-: | :-: | :-: | :-: | :-: | :-: |
| A version step or package starts | ✅ | ✅ | – | – | – | – |
| A package or step is finished | ✅ | ✅ | – | ⚪ | ⚪ | – |
| A merge or integration round | ✅ | ✅ | ⚪ | ⚪ | – | – |
| A decision (design, a removal like D1, a policy) | – | ⚪ | ✅ | ⚪ | – | – |
| A layer, delegate or `structure.txt` exception | – | – | ✅ | ✅ | ⚪ | – |
| A release or hotfix | ✅ | ✅ | ⚪ | – | – | – |
| The owner's play report or a log read with `digest.py` | ✅ | ✅ | ⚪ | – | – | – |
| A game or LuaCs update and its `check-all.ps1` run | ✅ | ✅ | ⚪ | – | – | ✅ |
| An amendment of the constitution or a bylaw | – | – | ✅ | – | – | – |

**Order:** `progress` > `activeContext` > `decisionLog`. If there is time for only one, update `progress`.

## Article 3: Formats

`progress.md`:

```markdown
## Done
- [x] 2.22.6 medical care on the work board (2026-12-18, release-2.22.6)
## Doing
- [ ] 2.22.7: outside rescue settled and turned on
## Next
- [ ] 2.22.9: delete the 2.20.7 paths and Fixes switches (D1)
## Blocked
- [ ] D2 (delete P1/P2): needs a played round of 2.22.2 or later
```

`decisionLog.md`, one section per decision:

```markdown
## D1 - 2026-12-18 - Delete the 2.20.7 paths and Fixes switches
- Context: why it came up
- Options: what was considered
- Decision: what was chosen
- Consequences: what changes, in which version
- Status: open / decided / done (version)
```

`activeContext.md`: the focus, the branch and worktree, the files involved, open questions, the next action, the date.

## Article 4: Rules

1. **Write it down here, not elsewhere.** A note that would go into a scratch file goes into the memory bank instead.
2. **Facts from the repository.** Versions, counts and states are copied from the CHANGELOG, the checks' output or the
   code, never guessed. An unchecked statement says so.
3. **Honest scope.** A record of a check names the checks that ran and the files or range; never "all checks pass" for a
   selected run ([verification bylaw](verification.md)).
4. **Public.** The memory bank is committed: no personal names, e-mail addresses, user paths, Steam IDs, server or save
   names; log excerpts are de-identified (`Player1…`, `Bot1…`).
5. **Before a long pause** (or before a conversation is summarised), write a checkpoint into `activeContext.md`: the
   files, what changed, the next step, the decisions taken.
6. **Same commit.** The memory bank update is staged with the change it describes. A memory-bank-only commit is
   `docs(memory-bank): …`.
7. Memory bank files are working notes, not reader docs: English, with a one-line Traditional Chinese summary
   (`> 中文摘要：…`) under the title; no `.zh-TW.md` pair, not registered in `.githooks/visual-docs.tsv`.
