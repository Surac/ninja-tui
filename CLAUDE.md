# nj-tui: notes for Claude

nj-tui is a text user interface library for .NET 10 (seven assemblies `nj-tui.*`, one namespace `NjTui`). It is part of
the ninja repository (the root CLAUDE.md holds the layout and rules of the whole program); ninja and dojo reference
it as a project. Paths below are relative to the repository root. Read README.md first.

## Layout

| Path | What |
|---|---|
| `src/NjTui/Base/` | `nj-tui.base`: screen, input, terminal I/O, clipboard, encodings, colour models; needs only .NET |
| `src/NjTui/Controls/` | `nj-tui.controls` (on base): UiApp main loop, windows, dialogs, controls, themes, docked workbench |
| `src/NjTui/Editor/` | `nj-tui.editor` (on controls): editor, syntax colouring, hex view, rich text, Markdown, help viewer |
| `src/NjTui/Debug/` | `nj-tui.debug` (on editor): debugger windows, waveforms, device views |
| `src/NjTui/Term/` | `nj-tui.term` (on editor): terminal emulator and windows, pty, serial links |
| `src/NjTui/Art/` | `nj-tui.art` (on editor): pixel and vector painting, picture windows |
| `src/NjTui/Workbench/` | `nj-tui.workbench` (on all): `WorkbenchApp`, the standard workbench look; `Testing/` holds the input fuzzer |
| `data/syntax/` | TextMate grammars and `languages.json` (names, extensions, comments, brackets, fold markers) for Languages.cs, generated, do not edit by hand; `snippets/` (one `<language id>.snippets` file per language) and `words/` (keyword lists), written by hand |
| `src/NjTui/Base/Resources/` | the pixel fonts and text icons, embedded in the assembly (`UiData.Resource`); the files of `data/syntax/` are read through `UiData`, each on first use |
| `THIRD-PARTY-NOTICES.md` | sources and licenses of the grammars and tables; goes into output/ |
| `tests/perf/` | `dotnet run -c Release --project tests/perf [-- SCENARIO... [--alloc]]`: CPU time, bytes allocated and bytes sent per input event on a terminal that only counts, memory of a loaded file and of a terminal scrollback; `--alloc` lists the allocated types |

## Tests

The library has no suite of its own: its controls are tested through the IDE (`tests/ide/`, see the root CLAUDE.md).
A new control gets an IDE case where the IDE shows it.

## Rules (from the owner)

- English everywhere: code, comments, docs, test names, commit messages (owner's decision, 2026-12-20). The chat with the owner may be in another language.
- C style, explicit statements, no LINQ; the opening brace on the same line as its statement.
- One English `/// <summary>...</summary>` line at the head of every type and function (it goes into the XML file of its assembly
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

- A part never refers to a part above it; what it lets the parts above see is `public`, or `internal` with
  `InternalsVisibleTo` in its project file. Programs reference `NjTui.Workbench.csproj`, which brings the rest.
- The library holds only what any text-mode program needs (an IDE, an emulator or simulator, a tool). Things of
  one program (assembler languages, CPU dialects, build boards, job progress of a tool chain) live in that program
  and plug in through `SourceKinds.Register` and `LanguageServices.Set` (`LanguageService.StartState` for a paint
  state of its own). The logic analyser view (Wave*.cs) is generic (VCD) and stays. Environment variables are
  `NJTUI_*`.
- Never use the retired names (nj-run, xasm, Shoji, ...).
- Every `WorkbenchApp` starts with the workbench look and feel of the ninja IDE (Workbench/WorkbenchDefaults.cs): buttons in the tab
  rows, "…" window menu, right-click menus, welcome text, view and window commands with their keys. Keep it the
  same as in the IDE (`src/Ninja/Ide/IdeLayout.cs`, `IdeWorkbench.cs`); ninja sets its own hooks on top.
- `Theme.ByName` lists the built-in themes; every colour pair should meet WCAG 2 AA contrast (Contrast.cs).
- The fuzzer presses every key, including Save and Delete, and climbs folders in file dialogs: run it in a scratch
  folder. `FileGuard.Root` (set by UiFuzzer.Run) keeps the library's writes in that folder; every new write in the
  library calls `FileGuard.Check(path)` first.
