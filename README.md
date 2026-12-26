# ninja-tui

A text user interface library for .NET 10 (assembly `ninja-tui.dll`, namespace `NjTui`): screen and input for VT/xterm
terminals, windows, dialogs and controls, a docked workbench, a text editor with TextMate syntax colouring, hex and
Markdown views, debugger windows, a terminal emulator and picture display. It needs only .NET and the files of
`data/syntax/`. The ninja IDE (`surac/ninja`) is built on it.

## Build and test

```
./build.sh          # Linux/macOS: output/ with ninja-tui.dll, XML documentation and data/
.\build.ps1         # Windows
tests/run.sh        # builds and drives demo/ on a virtual terminal, at 80x25 and at 160x45
```

## Use

Reference `ninja-tui.dll` and ship `data/syntax/` in a `data/` folder beside the program (or set `NjTui.UiData.Root`).
`demo/` is a complete program that shows a window of every kind (menu Show); the build puts it into `output/demo/`.
Big text is drawn with half blocks, quadrant blocks or Sixel pixels: `Screen.DefaultBigPixels` sets it for all, and
`BigPixels` of a call, a sheet cell or a paragraph follows that default or chooses its own. Environment variables are `NJTUI_*`.

Sixel is found by asking the terminal (in a Windows console: Windows Terminal by `WT_SESSION`). Where that fails,
`NJTUI_SIXEL=on` or `off` sets it, and `NJTUI_CELL=WxH` (pixels of one cell, e.g. `9x18`) sets the cell size. With
`on`, the whole way to the screen has to pass Sixel on; a part that drops it leaves the big text empty. The console
of Windows 11 drops it over SSH, so leave it unset there.

## Layout

| Path | What |
|---|---|
| `src/Base/` | screen, input, terminal I/O, clipboard, encodings, colour models, pixel fonts, big block fonts for text 3 to 5 rows high (`BigFont`, `Screen.Big`, optional grey steps: per call, `SheetCell.Smooth`, `Screen.SmoothHeadings`), small pictures for buttons, check boxes, arrows, seals and tab edges on Sixel terminals (`IconPicture`; off until the program sets `UiApp.IconPictures`, offered when `UiApp.CanShowIcons`) |
| `src/Controls/` | main loop, windows, dialogs, controls (with the sheet grid `SheetView`: cells with several lines, rows that grow with them, a seal per cell, a big font per cell), themes, docked workbench |
| `src/Editor/` | editor, syntax colouring, hex view, rich text (`RichMemo`, per paragraph a big-font size, alignment and grey steps with `RichFeatures.Layout`, undo; its text is a `RichDocument` that works without a screen, `RichLayout` wraps and draws it), Markdown pages with live preview and big headings (`MarkdownWindow`), line seals in rich text and line lists (`TextView`), help viewer |
| `src/Debug/` | debugger windows, waveforms, device views |
| `src/Term/` | terminal emulator and windows, pty, serial links |
| `src/Art/` | picture display (blocks, Sixel, kitty), dot bitmaps for point and vector screens (`DotBitmap`), pixel art |
| `src/Workbench/` | `WorkbenchApp`, the standard workbench look; `Testing/` holds the input driver and fuzzer |
| `data/syntax/` | TextMate grammars, languages, snippets, word lists |

Licenses of the grammars and fonts: `THIRD-PARTY-NOTICES.md`.
