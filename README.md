# ninja-tui

A text user interface library for .NET 10 (assembly `ninja-tui.dll`, namespace `NjTui`): screen and input for VT/xterm
terminals, windows, dialogs and controls, a docked workbench, a text editor with TextMate syntax colouring, hex and
Markdown views, debugger windows, a terminal emulator and picture display. It needs only .NET and the files of
`data/syntax/`. The ninja IDE `ninja-ide` (repository `surac/ninja`) is built on it.

The version is in `src/ninja-tui.csproj` (semantic versioning, https://semver.org: below 1.0.0 the API may still
change); `output/VERSION.txt` names it with the commit.

## Build and test

```
./build.sh          # Linux/macOS: output/ with ninja-tui.dll, XML documentation and data/
.\build.ps1         # Windows
tests/run.sh        # builds and drives demo/ on a virtual terminal, at 80x25 and at 160x45
```

## Use

Reference `ninja-tui.dll` and ship `data/syntax/` in a `data/` folder beside the program (or set `NjTui.UiData.Root`).
The library reaches files through three classes that a program may replace, each with the plain disk built in:
`FileSystem.Default` (files and folders), `TextStore.Current` (texts with encoding and line end) and
`SettingsStore.Current` (settings lines). The library opens no serial port: the terminal gets its serial links from `SerialPorts.Current`, which a program
plugs in (ninja-io brings the adapter source `NjTuiSerial`, as for its network and program links in
`TermTransports.Current`). `HexCommands` gives a program the hex view's commands.

While a program runs, the terminal window or tab is titled with the program's name (`UiApp.MenuTitle`, else `UiApp.AppName`); the title from before comes back
when it ends.

A program with one editor window:

```csharp
using NjTui;

class Hello {
    /// <summary>One editor window in the workbench, until Ctrl+Q.</summary>
    static void Main() {
        using WorkbenchApp app = new WorkbenchApp();
        app.Open();
        EditorWindow w = new EditorWindow(app, new EditorOptions());
        w.Box.SetText("Hello, world\n");
        app.AddWindow(w);
        app.Command("app.quit", delegate() { app.Quit = true; });
        app.Bind("Ctrl+Q", "app.quit");
        app.Run();
    }
}
```

Searching (`SearchOptions`, `EditorBox.Find`, `FindAll`, `ReplaceAll`, `MarkAll`; in Markdown and rich text `RichMemo.Find`, `FindAll`, `MarkAll`, `ReplaceAll`) takes plain text, `\n`/`\t` codes or
regular expressions, also across lines; the editor kit adds incremental search, search in open files and folders and the
commands on whole lines (`EditorKit.SearchMenu`; `SearchCommands` for programs without the kit).

Editors, hex views, `FileDialog`, `FileBrowser` and `FileTree` reach files through `FileSystem`: a program mounts its own
places (archives, disk images, a server) with `FileSystem.Register`. A mount answers `Owns` for its paths; a file it
also answers `FolderExists` for is a container that the dialogs and the tree walk into. `demo/MemoryMount.cs` is an
example. `HexBox.ReadOnly` shows bytes that cannot be written; `UiApp.FileSaved` tells which file an editor or a hex
view saved. Where a path is both a file and a folder (a disk image), an open dialog walks into it
and offers Open Container for the file itself (`FileDialogOptions.OpenContainer`).

A rich text image stands on rows of its own or floats: `RichMemo.SetImageFloat(paragraph, side, width, column)` puts it
left, right or from a column on, and the following paragraphs flow around it, in the editor, in `RichLayout`, its sheets
and `RichFlow`. Markdown writes it as `![text](path){height=5 width=18 float=left}`, `float=right` or `column=24`.

Footnotes (`RichFeatures.Footnotes`) are written `text[^1]` with a line `[^1]: note` in Markdown. They are numbered in
the order they stand; their texts stand at the foot of their sheet (`RichPageSetup`), of their `RichFlow` frame, or below
the text. `RichMemo.InsertNote`, `NoteAtCaret`, `SetNote` and `AskNote` (Format menu) edit them, `RichDocument.Notes`
lists them.

A program's spelling checker (`ISpellChecker`) set as `EditorBox.Spelling` or `RichMemo.Spelling` marks misspelled
words (their text keeps its colour, on the theme's spelling background: `Theme.Spelling`, `Theme.SpellingRgb`) and offers its suggestions and "Add to Dictionary" on a
right click. A sheet model that answers `Hidden` for a
row filters it away: the row takes no line, the cursor, Copy and filling pass it over.

`demo/` is a complete program that shows a window of every kind (menu Show); the build puts it into `output/demo/`.
`TabLabels.Fit` shortens the names of a tab row that has too little room, so that each tab keeps its name (the longest
are cut first).

Colors go out as the 256 colors. A program with colors of its own (`Screen.PutRgb`) sets `UiApp.TrueColor` to send them
as 24-bit color where the terminal announces it (`COLORTERM`, Windows Terminal).

Graphics are drawn with half blocks, quadrant blocks, sextants or Sixel pixels (`PixelRaster`): `UiApp.Raster` sets it
for all (null: automatic, sextants where the terminal shows them, else quadrants; Sixel only when chosen), and a call, a
sheet cell, a paragraph or a `PictureBox` follows it or chooses its own. All rasters take the same cells.
Big text of 3 rows in half blocks takes formed letters (`UiApp.ShapedHalf3`, on by default), else spaced ones.
`TextIcons` are 256 icons of 11 x 5 cells, drawn by hand for half blocks, quadrants and sextants (`data` in
`src/Base/Resources/text-icons.txt`; Sixel shows the sextant picture, `TextIcons.Picture` gives the pixels).
`UiApp.HasSextants` is guessed from the terminal (`NJTUI_SEXTANTS=on|off` says it). Environment variables are `NJTUI_*`.

Sixel is switched per kind of use (`UiApp.SixelUses`: symbols, seals, tab edges, big text, pictures, mixed cells; big text and pictures by default).
A picture drawn in block characters has two colors a cell; with `SixelUse.MixedCells` on (off by default, never
proposed by Auto detect), `Screen.MixedCell` shows the cells with more colors as Sixel pictures.
A control, window or dialog overrides that for what it draws (`Sixel` = `On`, `Off` or `Setting`); an explicit
`Raster` still says more exactly. `SixelDialog.Show` lets the user choose, and its Auto detect
measures the terminal (test pictures, each followed by a cursor position request) and proposes what stays within
`UiApp.SixelBudgetMs` for a full redraw. While the program runs, the budget stays in force (`UiApp.SixelAutomatic`, on by default): a frame whose pictures
would take longer for a full redraw is drawn again without the dearest kinds (pictures and big text go first, symbols
last) before anything is sent, and they come back once they fit with a fifth to spare. The cost per byte is what Auto
detect measured, raised while writes are slow. A control with `Sixel = On` is never left out. A program keeps
`SixelUses`, `SixelBudgetMs`, `SixelAutomatic` and `SixelMsPerKB` in its settings.

Sixel is found by asking the terminal (in a Windows console: Windows Terminal by `WT_SESSION`). Where that fails,
`NJTUI_SIXEL=on` or `off` sets it, and `NJTUI_CELL=WxH` (pixels of one cell, e.g. `9x18`) sets the cell size. With
`on`, the whole way to the screen has to pass Sixel on; a part that drops it leaves the big text empty. The console
of Windows 11 drops it over SSH, so leave it unset there.

## Semantic colouring

A second colour layer lies over the syntax colours, after VS Code's semantic highlighting: a program that knows what a
name means (from its compiler or index) derives from `SemanticProvider` and sets it as `SourceKind.Semantics`, or
overrides `LanguageService.Semantics`. `Provide` runs on a worker thread and returns tokens (line, column, length,
`SemanticType`, `SemanticModifiers`; the types and modifiers are VS Code's standard ones). The editor asks again when
the text has rested for `Delay` milliseconds, or the shown lines changed when `RangeOnly` is set, and moves the old
tokens with edits until the answer is there; `Invalidate` asks again when the program's knowledge changed. `Attribute`
maps a token to the theme's colours. `EditorOptions.Semantic` switches the layer off. `demo/DemoNames.cs` is a small
example.

## Gestures

The same in every control, window and dialog:

| Gesture | Effect |
|---|---|
| Right click | the control's menu at the pointer; entries that do not apply are grey. A text has Undo, Redo, Cut, Copy, Paste, Select all, Find |
| Double click | opens or edits (`KeyEvent.Clicks`, counted by `UiApp`) |
| Ctrl+F, F3, Shift+F3 | find in text, lists and tables, next and previous |
| Ctrl+C, Ctrl+X, Ctrl+V, Ctrl+A | copy, cut, paste, select all |
| Esc | closes a menu or dialog without doing anything |
| Enter | the default button; `Confirm` preselects Cancel |
| Wheel | scrolls the view under the pointer and leaves the cursor where it is |

## Backups and recovery

With `AppKit.BackupEvery` set, windows with unsaved changes are copied into `AppKit.BackupFolder` (beside the settings
file), never over the user's files. That holds for every window that implements `IBackedUp`: `EditorWindow` (the text
as saving would write it), `DocumentWindow` (override `BackupData` and `DocumentPath`) and a program's own windows,
for example a canvas. Saving, closing and Exit remove the copy. `AppKit.OfferRecovery`, called once at start, offers
what a program that ended otherwise left behind and hands it to `AppKit.Recover`, which opens it as a changed document
(`Modified` true).

## Split views

The keys of the commands every program has come from a key scheme (`KeyScheme`, VS Code at first): `UiApp.BindScheme`
binds them by command name, `UiApp.Bind` is for a program's own commands, and another `UiApp.KeyScheme` rebinds them
while keys the user changed stay. Ctrl+P is Quick Open (the files of the folder in the file tree, `>` for commands),
Ctrl+Shift+P the command list.

Every document window (editor, hex, memory, disassembly, sheet, rich text, Markdown, logic analyser) shows its
content once or twice, side by side or one above the other; the mouse drags the divider. The commands are
`view.panes.columns`, `view.panes.rows` and `view.panes.off` (also in the window menu). Keys and commands go to the view
clicked last (`window.Current`). A page of frames (`FrameBoard`) splits too. A program's own control implements
`ISplittable` and is wrapped in a
`SplitBox`; its window implements `ISplitView`.

## Windows and their views

A window class (`…Window`) is the shell around a control. It does not repeat the control's members: `window.Box`
(`View` in `MarkdownWindow`, `Memo` in `RichTextWindow`, `Tree`, `List`, `Files`, `Picture`) is what the program sets up
and listens to. Windows that split have `window.Current`, the view with the keys: cursor, selection and commands go
there.

## Solo mode

`UiApp.Solo` gives the editor area to one window, for a part of a program that works like an application of its own:
no other tabs stand beside it, it has no close button, and Ctrl+W, Alt+F3 and `CloseWindow` leave it open. The other
editor windows stay in `Windows`, unseen. An editor window that is added or activated meanwhile floats above it. With
`Solo = null` the tabs come back and those windows dock again.

## Wrapped links

`TermBox.LinkFilter` puts something of the program's around every link the terminal connects, to watch or answer what
comes over it; `TermBox.BaseLink` is the link under it.

## Wiki links and tags for notes

With `WikiLinks` on (off unless a program sets it), `RichMemo` and `MarkdownView` show `[[Name]]`,
`[[Name#Heading]]`, `[[Name|Text]]` and `#tag` as links. A click follows one (in `RichMemo` also Ctrl+Enter at the
cursor, where the terminal tells it from Enter; `WikiTargetAtCaret` lets a program bind its own key) and raises
`LinkClicked` with `wiki:Name#Heading` or `tag:name`. `RichMemo` keeps the text as written and editable;
`MarkdownView` shows the name without brackets. `RichMemo.WikiSuggest` gives the names offered after `[[`: arrows
choose, Enter or Tab puts `Name]]`, Esc closes. `GoToAnchor` takes a heading's text or its anchor. Try
`tui-demo notes:demo/wiki.md` and `tui-demo wikiview:demo/wiki.md`.

## Formulas

`MathFormula` sets a one-line source like a math book does: `(a+b)/2` becomes a fraction, `sum_(i=1)^n` a sum with its
limits, `sqrt(x)`, `root(3, x)`, `int_0^1`, `lim_(x->0)`, Greek names, `<= >= != -> +- inf`, `vec(a)`, `[[a,b],[c,d]]`;
LaTeX's `\frac`, `\sqrt`, `\alpha` and braces work too. `Measure` gives its columns and rows, `Lines` the characters,
`Draw` puts it into a rectangle of a screen (a Sixel picture where the user's settings show pictures, characters
elsewhere; a taller rectangle sets the picture larger) and `Cover` gives its ink as pixels of any size.

In rich text (`RichFeatures.Formula`) a formula is a block like an image, `$$source$$` on a line of its own, placed,
sized and floated the same way: `InsertFormula`, `FormulaOf`, `SetFormula` and the event `FormulaClicked` (double click
or Enter). `MarkdownView` shows `$$source$$` lines too.

## Frames on pages

A `RichMemo` with `PageSetup` and `RichFeatures.Frames` has a frame layer: a `RichPageFrame` stands on a sheet at a
column and row (margins included), the text flows around it (`Wrap`), and a `Master` frame stands on every sheet, or with a `Kind` on every sheet of that kind: `SetPageKind` (a step of Undo)
gives a sheet its kind, `PageKinds` and `LoadPageKinds` save and restore them, and sheets without one are of
`DefaultPageKind`.
`AddFrame`, `SetFrame`, `RemoveFrame` and the user's moves are steps of the text's Undo; `Frames` and `LoadFrames` let
the program save them, with its own text in `Data`. `DrawFrame` draws what is in a frame (characters or a Sixel
picture). A click selects a frame, dragging moves it, its lower right corner sizes it; while it is selected the arrows
move it, Shift+arrows size it, Tab goes to the next, Del removes, Enter or a double click raises `FrameActivated`, Esc
goes back to the text. Master frames stay locked to the text's clicks unless `MastersLocked` is off.

`FrameEditor` gives a control for a frame (a `RichMemo` of its text, a sheet, any control): a second click on the
selected frame, a double click or Enter then writes in it right on the page, and Esc or a click elsewhere ends it with
`FrameEditEnded`, where the program takes the content over (`SetFrame`, one step of Undo; while writing, Ctrl+Z is the
editor's own). `FrameState` says where the keys go.

Frames with the same `Story` name are linked: one text runs through them, sheet by sheet and on a sheet in their order,
so columns are frames side by side. When `FrameEditor` gives a `RichMemo` for such a frame, it gets a box in every frame
of the story (`RichMemo.Chain`) and the caret, the selection, the keys and the mouse follow the text from box to box;
the program draws the frames meanwhile with a `RichFlow` of the same sizes. `Chain` also works on its own, for any
`RichMemo` whose text is to run through rectangles; `ChainOverflow` says that the text does not fit. Try
`tui-demo chain:demo/chain.md`. Try
`tui-demo pageframes:demo/pageframes.md`.

`ZoomPercent` of a `RichMemo` with sheets shows one sheet at 25 to 800 percent or whole (`RichMemo.ZoomWholePage`) in
block characters; its frames are selected, moved and sized there with the mouse and the keys, PgUp and PgDn change the
sheet, Esc goes back to 100 percent and the text.

With `PageView` on, a `RichMemo` shows its sheets whole and reduced, side by side: Sixel pictures where the screen shows
pictures, block characters elsewhere. The arrows and PgUp/PgDn choose a sheet (`ViewedPage`), Enter or a double click
goes to it, Esc back to where the caret was. Try `tui-demo pageview:demo/pageview.md`.

## File transfer in the terminal

The terminal sends and receives files over every link with XMODEM (checksum, CRC, 1K blocks), YMODEM, ZMODEM (CRC-16
and CRC-32, resume) and Kermit (block checks 1 to 3, 8th bit and repeat prefixes, long packets, attribute packets,
sliding windows). The menu entries "Send with Modem Protocol" and "Receive with Modem Protocol" ask for the protocol;
Kermit also fetches a file from a Kermit server (GET) and ends its server mode (FINISH). On the other side run `rx`,
`rb`, `rz` or `kermit -r` to receive, `sx`, `sb`, `sz` or `kermit -s` to send. With "ZMODEM Autostart" (on unless
switched off) `sz` starts the download into the terminal's folder by itself and `rz` asks for the file. Received names
are bare file names, and an existing file is never overwritten: it gets a number. Only ZMODEM keeps a half received
file; a second download resumes it when the sender's CRC of that much of the file matches. XMODEM sends no length, so
a received file ends with the padding of its last block. While a transfer runs, XON/XOFF filtering and Telnet's text
translation are off (`ITermBinary`). On a serial line with 7 data bits or parity Kermit prefixes the 8th bit; the other
protocols need an 8 bit line.

`FileTransfer` is the base of the protocol classes (`YmodemTransfer` for XMODEM and YMODEM, `ZmodemTransfer`,
`KermitTransfer`); they know no link and no screen, so a program can run them over its own bytes. The specifications:
Chuck Forsberg, [XMODEM/YMODEM Protocol Reference](https://techheap.packetizer.com/communications/modems/xmodem-ymodem_reference.html)
and [ZMODEM](https://gallium.inria.fr/~doligez/zmodem/zmodem.txt); Frank da Cruz,
[Kermit Protocol Manual](https://www.kermitproject.org/protocol/kproto.pdf). `tests/transfer.sh` runs them against
lrzsz, G-Kermit and C-Kermit (part of `tests/run.sh`; a missing program skips its cases).

## Source overview

`EditorOptions.Overview` (settings key `overview`, View > Source Overview, off by default) puts a reduced view of the
whole text in place of the vertical scroll bar of the source editor: 12 columns at the right, the lines in the colors of
the highlighting, the part in view shaded. A click brings the line to the middle of the view, a drag scrolls like the
thumb of a scroll bar; a long text moves through the overview as the view moves through the text. With Sixel pictures a
character is one pixel wide and a line three pixels high, else a cell holds four lines and eight characters as quadrant
blocks. Editors narrower than 40 columns keep the scroll bar.

## Correcting as you type

`RichMemo.Typed` reports every typed character (`RichTyped`: paragraph, column, character, and the word it ended with
where that word begins). `RichMemo.Replace(paragraph, column, length, text)` changes that text in an undo step of its
own, keeps its look and leaves the caret where it was, so Undo brings back exactly what was typed.

## Hyphenation

`Hyphenator` (of `RichMemo`, `RichFlow` and `RichDocument`) is a function of the program: given a word it returns how
many letters may stand before a hyphen. Lines then end inside such words with a hyphen where the rest does not fit;
compound words also end behind their own hyphen. The text itself stays as it is. Lines of a `RichFlow` list the added
hyphen with `Index` -1.

## Cross references and captions

With `RichFeatures.References` a paragraph can carry a jump mark (`SetAnchor`) and be a numbered caption
(`SetCaption("Figure")`; counted per category, the label "Figure 2:" stands before the words and is not part of them).
`InsertReference(mark, RichReference.Number | Page | Text)` puts in a cross reference that keeps itself up to date: it is
a link `ref:kind:mark#serial` in the Markdown, typed text never becomes part of it, Backspace and Del remove it whole,
Ctrl+click and `GoToAnchor` lead to the mark. `Targets()` lists the marked paragraphs. Page numbers need pages
(`PageSetup`); a program that lays the text out itself calls `RichDocument.UpdateReferences` with its own page numbers.
In the Markdown the paragraph's line `{anchor="name" caption="Figure"}` stands before it.

## Index

With `RichFeatures.Index`, `MarkIndex(term)` marks the selection or the word at the caret (null: the marked words are the
term, "": the mark goes), `InsertIndex()` puts in the index block: every term in order (umlauts as their letters,
DIN 5007-1) with the pages of its marks. A mark is the link `[word](index:term)` in the Markdown and looks like ordinary
text; the block is the line `[INDEX]`. `IndexEntries()` lists the terms with their paragraphs for programs that build
their own.

## Line spacing, superscript and subscript

`SetLineSpace(rows)` puts 0 to 3 empty rows after every line of the selected paragraphs (1 is double spacing; a cell
grid has no half rows), kept as `{space=1}` before the paragraph (needs `RichFeatures.Layout`). With
`RichFeatures.Scripts`, `ToggleSuperscript` and `ToggleSubscript` write `<sup>` and `<sub>`; letters, digits and signs
are drawn with the raised and lowered Unicode characters where there are any, else as they are.

## Comments

With `RichFeatures.Comments`, `AddComment(author, text)` puts a comment on the selection or the word at the caret; the
place is shown on a yellow marker. `Comments()` lists them with their places, `CommentAtCaret` the one there,
`SetComment(id, text)` changes one ("" takes it away). In the Markdown a comment is the link
`[words](comment:author|text#1)`; a place takes either a comment, a link or an index mark.

## Calendar

`CalendarView` shows a week, a month or a year (`Span`), weeks from Monday with their ISO 8601 numbers. `Entries` gives a
day's entries (words, color, a letter for the seal in the day's corner); the week wraps long ones, the month cuts them,
the year only marks days that have some. Arrows move by days and weeks, Page Up and Down (and the wheel, and the arrows in
the title) by the span, Home and End to its ends; `DayChanged`, `DayActivated` (Enter, double click). `MonthNames` and
`DayNames` can be set. No holidays.

## Sheets

`SheetBox` shows an `ISheetModel`; `SheetWindow.Tabs` is a row of sheet names under it (click, a menu per tab,
Ctrl+PgUp/PgDn, a mark for pivot sheets). The program swaps `Box.Model` when `SelectionChanged` comes and keeps each
sheet's place with `SaveView` and `RestoreView`. Boxes that hold the same `SheetClipboard` copy and paste between their
sheets as within one, so formulas move with their cells.

A `SheetCell` has its own RGB text and background colors (16-color terminals take the nearest), underline and strike,
top, middle or bottom alignment, `SheetAlign.Across` over following empty cells, and a line per side (single, double,
thick, dashed, with a color): upright ones lie between the columns, level ones on a screen row of their own.
`Pattern` fills behind the text, `Stacked` sets it one character under the other, `Rows` 2 to 5 draws it in the block
font. A row's height comes from its cells, else from `ISheetModel.RowLines` or a drag at the row's number (`RowResized`,
`SetRowLines`).
`ISheetModel.HiddenColumn` hides columns as `Hidden` hides rows.

While a formula is typed (`ReferenceText` set), another sheet can be chosen where a reference fits: the editing stays
open (`LeaveSheet`), a click or the arrows there write references, the text lies on the bottom line, and
`ReferenceText` adds the sheet's name when `Model` differs from `EditModel`. Enter, Tab and Esc come back to the cell's
sheet through `ReturnToEdit`.

## Layout

| Path | What |
|---|---|
| `src/Base/` | screen, input, terminal I/O, clipboard, encodings, colour models, pixel fonts, big fonts for text 2 rows and more, normal, bold and italic (`BigFont`, `Screen.Big`; on 2 rows the terminal's letters spaced, two columns each, or formed letters (`UiApp.ShapedRows2`; half blocks of 3 rows: `UiApp.ShapedHalf3`), on 2 to 5 rows letters of the vector font in `vektorfont/` (`Vektorfont.dll`, 813 characters, every one N cells wide and high) or, by choice, spaced ones (`UiApp.SpacedRows`), from 6 rows on and in Sixel pictures of every size the same vector font; bold and italic letters where a raster can show them, else the normal ones and a seal behind the run (per size `UiApp.SetStyleLook`: default, letters, seal, both; `UiApp.StyleSeals` off: no seals; italic alone upright with its seal: `UiApp.ItalicSeal`); grey steps, on by default, or black and white: per call, `SheetCell.Smooth`, `Screen.SmoothHeadings`); fonts map Unicode code points to glyphs, and a code point a font lacks shows as its glyph 0, an outlined box (`BigFont.Glyph0`; spaced letters are the terminal's own), small pictures for buttons, check boxes, arrows, seals and tab edges on Sixel terminals (`IconPicture`, shown when `UiApp.CanShowIcons`), Sixel switches and cost measurement (`SixelUse`, `SixelProbe`), a sparing console for programs that write their own frames (`QuietTerminal`: unchanged frames are not sent again, each goes out as one synchronized update) |
| `src/Controls/` | main loop, windows, dialogs, controls (`AppKit.HomeFolder` is the folder the programs share: NINJA_HOME, else "ninja" beside the program, else `~/.ninja`; a tree with optional check boxes, `TreeNode.Check`, and a short text at the right edge of a row, `TreeNode.Note`; `RichMemo.AddFrames` puts several frames as one step of Undo; `FormBox` is a form of labeled fields that lies in a window like any control; a `SheetCell` with `Paint` draws an object in place of its text; `ArtText` writes and reads the exchange text of the programs, visible Markdown with the object in full in a comment `<!-- art … -->` below it, which `RichDocument` keeps and `MarkdownView` leaves out; `SheetBox.ExchangeKind` copies cells as such a Markdown table, with `CopyFull`, `PasteFull` and `CopyPlain` (tabs, for other programs); `TextClipboard.FilePath` names a file programs share their copies through; `AppFrame` is the frame of a program on documents (a settings file `PROGRAM.conf` in that folder for each program, the settings dialog `AppKit.AskSettings` to which a program adds tabs through `AppKit.SettingsPages`, the clipboard of a family of programs, File and Edit commands for `IAppDocument` and editor windows, standard menus File, Edit, Search (`IAppSearch`), View, Programs (`Neighbors`, `ProgramsMenu`) and Help with their keys, `--serve` without a window (`Serve`), a start window for a start without a file (`StartWindow`), command list, help with Back, Contents and Dock Right, command line, `--edit`, `--fuzz-ui` through `AppFrame.Fuzz`), and `UiApp.RunOutside` / `AppFrame.EditOutside` hand the terminal to another program; with the sheet grid `SheetWindow`: cells with several lines, rows that grow with them, a seal per cell, a big font per cell), themes, docked workbench, a page of frames that are moved and resized (`FrameBoard`) |
| `src/Editor/` | editor, syntax colouring, hex view, rich text (`RichMemo`, per paragraph a big-font size, alignment and grey steps with `RichFeatures.Layout`, left, right and first line indents with `Indent`, line and page breaks with `Breaks`, tab characters and stops with `TabStops`, a ruler with `Ruler`, heading numbers with `HeadingNumbers`, list letters and roman numbers with `ListStyles`, a table of contents with `Contents` (with page numbers in a `RichFlow` (`LinesOf` for programs that draw the lines themselves)), a style name per paragraph with `StyleNames`, undo, page width and margins with sideways scrolling, `Fit` picks page, Markdown share or the whole control; its text is a `RichDocument` that works without a screen, `RichLayout` wraps and draws it), Markdown pages with live preview and big headings (`MarkdownWindow`), text widths of rich text, Markdown and help (`TextWidths`, tabs of the settings dialog), line seals in rich text and line lists (`TextWindow`), help viewer, a document set into a chain of frames with text flowing around free parts (`RichFlow`), the spelling checker on dictionaries in the Hunspell format (`SpellDictionary`, for `EditorBox.Spelling` and `RichMemo.Spelling`; affixes, compounds and suggestions, no word lists) |
| `src/Debug/` | debugger windows, waveforms, device views |
| `src/Term/` | terminal emulator and windows, pty, the serial port interface |
| `src/Art/` | picture display (half, quadrant, sextant blocks and Sixel), dot bitmaps for point and vector screens (`DotBitmap`), pixel art, the pixel canvas (`PixelCanvas` on `IPixelDocument`) with layer, history, navigator, colour and tool windows, the kit around them (`ArtKit`), split views (`PaneViews`), tool pictures and the picture clipboard |
| `src/Workbench/` | `WorkbenchApp`, the standard workbench look; `Testing/` holds the input driver and fuzzer |
| `data/syntax/` | TextMate grammars (`grammars.zip`, packed by `tools/pack-grammars.py`; a file in a `grammars/` folder wins over the packed one), languages, snippets, word lists |

Licenses of the grammars and fonts: `THIRD-PARTY-NOTICES.md`.
