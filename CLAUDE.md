# nj-tui: notes for Claude

nj-tui is a text user interface library for .NET 10 (one assembly, `nj-tui.dll`, namespace `NjTui`). It is part of
the ninja repository (the root CLAUDE.md holds the layout and rules of the whole program); ninja and dojo reference
it as a project. Paths below are relative to the repository root. Read README.md first, then
docs/tui/.

## Layout

| Path | What |
|---|---|
| `src/NjTui/` | the library, one file per area (UiApp.cs main loop, Screen.cs, Input.cs, Views.cs, Dialogs.cs, Workbench.cs, Editor.cs, ...); `Testing/` holds the input fuzzer |
| `src/NjTui/Languages/` | embedded TextMate grammars and `languages.json` (names, extensions, comments, brackets, fold markers) for Languages.cs; generated, do not edit by hand |
| `tools/import-vscode-grammars.cs` | `dotnet run tools/import-vscode-grammars.cs -- VSCODE_CHECKOUT REPO`: takes the grammars from VS Code extensions, writes Languages/ and THIRD-PARTY-NOTICES.md |
| `tools/import-shiki-grammars.cs` | `dotnet run tools/import-shiki-grammars.cs -- TM_GRAMMARS_PACKAGE REPO`, after the VS Code import: adds the languages of its Take table from the npm package tm-grammars (permissive licenses only) |
| `tools/annotate-grammars.cs` | `dotnet run tools/annotate-grammars.cs -- REPO`, after every import: writes the position keys `ninjaFirst` (start characters) and `ninjaBol` (line start only) into every match/begin rule and compacts `(?x)` patterns; a pattern it cannot read fully gets no key |
| `src/NjTui/Snippets/` | the built-in snippets, one `<language id>.snippets` file per language, written by hand (format in docs/tui/api.md, Snippets) |
| `tools/import-console-fonts.cs` | `dotnet run tools/import-console-fonts.cs -- FONTDIR LICENSE_FILE REPO`: packs the Terminus console fonts (console-setup package, SIL OFL 1.1) into `src/NjTui/Fonts/pixel-fonts.bin` for PixelFont; run it after the grammar imports |
| `assets/text-icons-11x5/` | the text icon set (generator in Python, JSON data, preview); `tools/import-text-icons.cs` packs it into `src/NjTui/Icons/` for TextIcons.cs |
| `THIRD-PARTY-NOTICES.md` | sources and licenses of the embedded grammars; goes into output/ |
| `demos/term/` | `nj-term`: a terminal program in the manner of PuTTY and miniterm on TermWindow (serial port, Telnet, TCP, a shell or ssh in a pseudo terminal, sessions as .term files in %APPDATA%\nj-term\sessions); theme, Keys, About and Exit from AppKit; `nj-term --help` lists its arguments |
| `demos/editor/` | `nj-tui-editor`: a simple text editor on the workbench, built on the library's EditorKit, AppKit and FileKit (file tree left with new file, folder, rename, delete and favorite folders, editor tabs right, File/Edit/Search/View/Format/Help menus with the usual keys, line ends, encoding and highlighter per file, ruler, indent guides and wrap guide at 80 or 132, a Settings dialog (tab size, indent, tabs or spaces) saved to %APPDATA%\nj-tui-editor\settings.ini, split views right and below, a tool bar in the menu bar, about 125 languages guessed on open and chosen in Format > Language, folding per language (F7), an outline tree (F8) with functions, classes, sections and tests, bookmarks (Ctrl+F2, F2) and a bookmark list (Ctrl+F8); outline and bookmarks dock at the right as tabs or stacked (View > Side panels stacked, saved in the settings), or anywhere by dragging their tab), Tab completion, snippets, F12 Go to definition and Shift+F12 Find references from the language service, an icon at the left of every dialog (UiApp.DialogIcon), View > Terminal emulator (Ctrl+T, docked at the bottom, from the library's TermKit), View > Hex view / Hex inspector / Markdown preview (binary files open in a hex view; right click in it for its display options), a Controls menu (Gallery.cs: the controls gallery on Ctrl+F12, pane demo, hex view, a column view over a million rows, a terminal emulator on a loopback link, message and input boxes, the Insert character dialog, the terminal settings dialog, a layouter dialog with icons, a C# source sample, a debugger demo on a made-up CPU in DebugDemo.cs for DebugKit); `--fuzz` / `--replay` (run in a scratch folder); the program the tests drive |
| `tests/perf/` | `dotnet run -c Release --project tests/perf [-- SCENARIO... [--alloc]]`: CPU time, bytes allocated and bytes sent per input event on a terminal that only counts, memory of a loaded file and of a terminal scrollback; `--alloc` lists the allocated types |
| `tests/run-all.sh` | runs every suite `tests/<suite>/run.sh` (`tests/run-all.sh editor` runs one) and lists `ok`/`FAIL` per suite |
| `tests/editor/run.sh` | the suite `editor`: drives nj-tui-editor in a pseudo terminal with the scripts in `tests/editor/cases/`, then replays `tests/editor/fuzz/*.jsonl`; the program comes from `NJTUI_EDITOR`, else the build, else the PATH |
| `tests/drive.py` | the pty driver (Python 3, Linux/macOS): keys in, a VT screen model (scroll margins, left/right margins; answers DA1 and DECRQM 69 like xterm; `early` keys and `late` answers test the start), checks on the text |
| `docs/tui/` | the user manual (README.md, api.md, fuzzing.md) |

## Build and test (Linux or macOS shell; .NET 10 SDK)

```
dotnet build ninja-exe.slnx -c Release
tests/run-all.sh                    # all suites (16 cases at once, under a minute; JOBS=1: one by one)
tests\run-windows.ps1               # Windows without WSL: all cases but startup-keys and file-kit
tests/editor/run.sh controls tree   # some cases of the editor suite
nj-tui-editor --script FILE...      # cases without a pseudo terminal, on Windows too (not startup-keys, file-kit)
cd /tmp/scratch && $REPO/demos/editor/bin/Release/net10.0/nj-tui-editor --fuzz 60 --seed 1 --out /tmp/fz
```

Do not rebuild while tests/editor/run.sh runs (it drives the built program). The suite has 73 cases (all passed on
2026-12-21 on Linux under WSL, editor published self-contained for linux-x64, NJTUI_EDITOR pointing at it); When the SDK lives in a private
folder, set `DOTNET_ROOT` to it, or the editor does not start (drive.py then waits for its timeout).
A 45-second fuzz run (seed 1) found nothing on the same day.

## Writing a test case

A case is a text file in tests/editor/cases/ (the name without .txt is the case name). drive.py starts nj-tui-editor (in an empty folder, its own settings) in a
100x30 pseudo terminal with 16 colours and runs the lines:

- `keys TEXT` sends keys (escapes `\e` `\r` `\t` `\xNN`, and `{F1}`..`{F12}`, `{Up}`, `{C-Home}`, ... from the
  KEYS table in drive.py); `press TEXT` the same with a short read afterwards
- `wait MS`, `resize W H`
- `early TEXT` (keys typed while the program starts, sent with its first terminal query), `late MS` (the terminal answers its queries MS late); both act before the other lines
- `expect TEXT` (must be on the screen), `absent TEXT`, `row N TEXT` (text on row N, 1-based; `-` = blank row)
- `bg ROW COL SGR`, `fg TEXT SGR`, `bgrow ROW`, `dump` (prints the screen: use it to find out what is there)
- Mouse: SGR sequences, e.g. `keys \e[<0;14;7M\e[<0;14;7m` is a left click at column 14, row 7 (1-based)

Every new control gets a page or a field in the gallery (demos/editor/Gallery.cs) and a test case.

## Rules (from the owner)

- English everywhere: code, comments, docs, test names, commit messages (owner's decision, 2026-12-20). The chat with the owner may be in another language.
- C style, explicit statements, no LINQ; the opening brace on the same line as its statement.
- One English `/// <summary>...</summary>` line at the head of every type and function (it goes into nj-tui.xml
  for IntelliSense; escape `<`, `>`, `&` as `&lt;`, `&gt;`, `&amp;`). Every public member of the library has one,
  fields, properties and enum values too (one per line); the build warns (CS1591) where one is missing. Overrides
  take `/// <inheritdoc/>`. Private members may keep trailing `//` comments. Group headers
  between fields stay plain `//`. No helper functions that are not needed.
- Keep things small and well documented; docs describe the current state only (no history).
- The UI must work at 80x24 (the minimum terminal size): dialogs and tabs shrink, long labels get "..." cut.
- Dialogs take at most 75 % x 85 % of the main window (below 100 columns or 30 rows: the full room).
- No shadows; dialog buttons look like `[ OK ]`; scroll lanes always have arrows; right-click menus where they fit.
- Before stating facts about terminals or standards, check the source (spec, vendor docs) and name it.

## Things to know

- The library holds only what any text-mode program needs (an IDE, an emulator or simulator, a tool). Things of
  one program (assembler languages, CPU dialects, build boards, job progress of a tool chain) live in that program
  and plug in through `SourceKinds.Register` and `LanguageServices.Set` (`LanguageService.StartState` for a paint
  state of its own). The logic analyser view (Wave*.cs) is generic (VCD) and stays. Environment variables are
  `NJTUI_*`.
- The family names are in `docs/family.md`; never the retired ones (nj-run, xasm, Shoji, ...).
- Every UiApp starts with the workbench look and feel of the ninja IDE (WorkbenchDefaults.cs): buttons in the tab
  rows, "…" window menu, right-click menus, welcome text, view and window commands with their keys. Keep it the
  same as in the IDE (`src/Ninja/Ide/IdeLayout.cs`, `IdeWorkbench.cs`); ninja sets its own hooks on top.
- `Theme.ByName` lists the built-in themes; every colour pair should meet WCAG 2 AA contrast (Contrast.cs).
- The fuzzer presses every key, including Save and Delete, and climbs folders in file dialogs: run it in a scratch
  folder. `FileGuard.Root` (set by UiFuzzer.Run) keeps the library's writes in that folder; every new write in the
  library or the examples calls `FileGuard.Check(path)` first.
