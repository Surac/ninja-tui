# ninja-tui: notes for Claude

The text user interface library of the ninja IDE, usable on its own (README.md has the layout, build and test).

## Rules (from the owner)

- English everywhere: code, comments, docs, test names, commit messages. The chat with the owner may be in another language.
- C style, explicit statements, no LINQ; the opening brace on the same line as its statement.
- One English `/// <summary>...</summary>` line at the head of every type and function (escape `<`, `>`, `&`). Every
  public member has one; overrides take `/// <inheritdoc/>`. No helper functions that are not needed.
- Text the user sees in menus, headings, buttons, labels and titles is in Chicago title case; sentences, questions and
  hints stay in sentence case. `python3 tools/caps/check.py` checks it (build, `tests/run.sh`, pre-push hook); a text
  that is right as it stands goes into `tools/caps/allow.txt`.
- Keep things small and well documented; docs describe the current state only (no history).
- Implicit state machines are always made explicit (an enum and a switch over all states) unless they are deliberately
  written open.
- The UI must work at 80x24: dialogs and tabs shrink, long labels get "..." cut. Dialogs take at most 75 % x 85 % of the
  main window (below 100 columns or 30 rows: the full room). No shadows; dialog buttons look like `[ OK ]`; scroll lanes
  have arrows; right-click menus where they fit.
- Before stating facts about terminals or standards, check the source and name it.
- Lines and frames never use a character that joins a single and a double line (U+2552 to U+256B).
- The library holds only what any text-mode program needs. Things of one program live in that program and plug in
  through `SourceKinds.Register` and `LanguageServices.Set`. The controls and kits for pictures are part of it (`src/Art`); picture file formats and ASCII art are not (ninja-art).
- Other parts (ninja, ninja-art) use the public API only: no `InternalsVisibleTo`.
- Every new write calls `FileGuard.Check(path)` first.

## Who changes it

Owner's rule: the ninja-tui thread of the ninja project manages this repository and the built copy in ninja. Only it
changes the code and takes the binary into ninja; every other thread sends it a change request.

## ninja

ninja keeps a built copy in its `lib/ninja-tui/`. After a change here, run `tools/take-part.sh ninja-tui` in ninja and
commit there; `data/syntax/` has its source here and is copied along.
