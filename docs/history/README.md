# History: what is where

[繁體中文](README.zh-TW.md)

The root `CHANGELOG.md` holds only the newest release and the one before it. Everything older was moved here **verbatim** (Constitution
Art. 13: a published section is never rewritten, only moved verbatim to docs/history/): 2.22.8 and older in 2.22.10, 2.22.9 to 2.23.0.1 and
"the 2.22 line in one page" in 2.26.0. The files keep the Keep a Changelog layout, one `## [x.y.z] - date` section per release, newest first
(Ref R142).

| File | What it holds |
| --- | --- |
| [CHANGELOG-2.25-2.26.md](CHANGELOG-2.25-2.26.md) | 2.25.2 – 2.26.2 |
| [CHANGELOG-2.23.md](CHANGELOG-2.23.md) | 2.23.0 and 2.23.0.1 |
| [CHANGELOG-2.22.md](CHANGELOG-2.22.md) | the 2.22 line in one page (the roll-up, as of 2.25.2), then 2.22.0 to 2.22.10.2 |
| [CHANGELOG-2.20-2.21.md](CHANGELOG-2.20-2.21.md) | 2.20.0 to 2.21.3 |
| [CHANGELOG-2.1-2.19.md](CHANGELOG-2.1-2.19.md) | 2.1.0 to 2.19.1, and the short "Earlier" note |
| [TESTING-first-rounds.md](TESTING-first-rounds.md) | the "lines to look for in the first rounds" of 2.21.3 to 2.22.8, moved from `docs/TESTING.md` |

Each file has a Traditional Chinese twin (`*.zh-TW.md`).

How to read an old section:

- The switches and console lines it names are the ones of that version. Many were retired later; the roll-up's "removed
  settings" table and [docs/generated/SETTINGS.md](../generated/SETTINGS.md) say which are left.
- When a later version replaced a behaviour (for example 2.22.2's speech caps by 2.22.3's crisis mode), the note is in
  the roll-up's "superseded by" table, not inside the old section.
- A claim that later proved wrong is corrected in a new release's "Corrections" entry (for example 2.22.9 corrects the
  "D2 not met" statements of 2.22.7 and 2.22.8), never by editing the old text.

The pre-commit hook's HISTORY check (selected when `CHANGELOG*.md` or `docs/history/**` is staged) compares every
`## [x]` section here with the same section at the newest `v*` tag that has it, byte for byte after newline
normalisation. It also compares a published section still in `CHANGELOG.md` with the newest tag, and fails when a
version appears twice, or when a version of the newest tag is in neither `CHANGELOG.md` nor this folder.

Links inside the moved sections are relative to the repository root (they were written for `CHANGELOG.md`): from
this folder, read `docs/X.md` as `../X.md`.
