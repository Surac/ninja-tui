// A window around a HexBox (HexBox.cs): title, scroll bar, status line, footer keys, saving on close and the way back
// to the edit window whose text it shows. HexInspector shows what the bytes at the cursor mean.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>The hex editor window: a shell around a HexBox.</summary>
    public sealed class HexView : Window {
        /// <summary>The hex editor that fills the window.</summary>
        public readonly HexBox Box = new HexBox(0, 0, 1, 1);
        /// <summary>The edit window this view stands for (its text as the bytes of its file), or null</summary>
        public EditorWindow Source { get; set; }

        /// <summary>Hex window on an app.</summary>
        public HexView(UiApp app) {
            App = app;
            Box.App = app;
            Box.Host = this;
            Title = "Hex";
            ColorRole = "edit";
            UseTheme(app.Theme);
            HelpContext = "window:hex";
            VBar = true;
        }

        /// <summary>The box, laid into the window as it is now.</summary>
        HexBox Fit() {
            Box.App = App;
            Box.Bounds = Inner;
            return Box;
        }

        /// <summary>The bytes shown and edited.</summary>
        public List<byte> Data {
            get { return Box.Data; }
            set { Box.Data = value; }
        }

        /// <summary>The file the bytes came from (null: none).</summary>
        public string FileName {
            get { return Box.FileName; }
            set { Box.FileName = value; }
        }

        /// <summary>The bytes changed since loading or saving.</summary>
        public bool Modified {
            get { return Box.Modified; }
            set { Box.Modified = value; }
        }

        /// <summary>Encoding of the text the bytes stand for.</summary>
        public string SourceEncoding {
            get { return Box.SourceEncoding; }
            set { Box.SourceEncoding = value; }
        }

        /// <summary>Cursor byte</summary>
        public int Pos {
            get { return Box.Pos; }
            set { Box.Pos = value; }
        }

        /// <summary>Cursor on the low nibble</summary>
        public bool Low {
            get { return Box.Low; }
            set { Box.Low = value; }
        }

        /// <summary>Cursor in the character column</summary>
        public bool InText {
            get { return Box.InText; }
            set { Box.InText = value; }
        }

        /// <summary>The other end of the selection, -1: none</summary>
        public int Anchor {
            get { return Box.SelAnchor; }
            set { Box.SelAnchor = value; }
        }

        /// <summary>Bytes shown as one value: 1, 2, 4 or 8</summary>
        public int Unit {
            get { return Box.Unit; }
            set { Box.Unit = value; }
        }

        /// <summary>Values of 2+ bytes: most significant byte first</summary>
        public bool BigEndian {
            get { return Box.BigEndian; }
            set { Box.BigEndian = value; }
        }

        /// <summary>Bytes per row: 0 picks by the width</summary>
        public int RowBytes {
            get { return Box.RowBytes; }
            set { Box.RowBytes = value; }
        }

        /// <summary>A wider gap after every 8 bytes of a row</summary>
        public bool GroupGap {
            get { return Box.GroupGap; }
            set { Box.GroupGap = value; }
        }

        /// <summary>Offsets in decimal instead of hex</summary>
        public bool DecimalOffsets {
            get { return Box.DecimalOffsets; }
            set { Box.DecimalOffsets = value; }
        }

        /// <summary>How the value column writes a value: "hex", "dec", "oct" or "bin"</summary>
        public string Format {
            get { return Box.Format; }
            set { Box.Format = value; }
        }

        /// <summary>Code page of the character column</summary>
        public string Charset {
            get { return Box.Charset; }
            set { Box.Charset = value; }
        }

        /// <summary>Bytes colored by kind</summary>
        public bool ClassColors {
            get { return Box.ClassColors; }
            set { Box.ClassColors = value; }
        }

        /// <summary>First row shown</summary>
        public int Top {
            get { return Box.FirstRow; }
            set { Box.FirstRow = value; }
        }

        /// <summary>The unit new hex windows start with</summary>
        public static int DefaultUnit {
            get { return HexBox.DefaultUnit; }
            set { HexBox.DefaultUnit = value; }
        }

        /// <summary>New hex windows show values big-endian.</summary>
        public static bool DefaultBig {
            get { return HexBox.DefaultBig; }
            set { HexBox.DefaultBig = value; }
        }

        /// <summary>Bytes per row in the window as it is now.</summary>
        public int PerRow {
            get { return Fit().PerRow; }
        }

        /// <summary>The first selected byte.</summary>
        public int SelStart {
            get { return Fit().SelStart; }
        }

        /// <summary>The byte behind the selection.</summary>
        public int SelEnd {
            get { return Fit().SelEnd; }
        }

        /// <summary>True while bytes are selected.</summary>
        public bool HasSelection {
            get { return Fit().HasSelection; }
        }

        /// <summary>Loads a file's bytes.</summary>
        public void Load(string path) {
            Box.Load(path);
            UpdateTitle();
        }

        /// <summary>Shows the text of an edit window as the bytes Save would write (its encoding and line ends).</summary>
        public void LoadText(EditorWindow e) {
            Source = e;
            Box.SetData(e.FileBytes(), e.FileName, e.Format.Encoding);
            UpdateTitle();
        }

        /// <summary>The title: "Hex - name", with the edit window's name when it stands for one.</summary>
        public void UpdateTitle() {
            Title = "Hex - " + (FileName != null ? Path.GetFileName(FileName) : Source != null ? Source.Title : "untitled");
        }

        /// <summary>Saves the bytes into the file; false (with a message box) when that fails.</summary>
        public bool Save() {
            return Fit().Save();
        }

        /// <summary>Asks to save changed bytes before closing (not when the view stands for an edit window: they go back to it).</summary>
        public override bool CanClose() {
            if (!Modified || Source != null) {
                return true;
            }
            int r = App.MessageBox("Unsaved changes", "Save the changes to " + (FileName != null ? System.IO.Path.GetFileName(FileName) : Title) + "?", "~S~ave", "~D~on't save", "Cancel");
            if (r == 0) {
                return FileName != null && Save();
            }
            return r == 1;
        }

        /// <summary>The character a byte shows as in the character column.</summary>
        public char CharOf(byte b) {
            return Box.CharOf(b);
        }

        /// <summary>Sets the unit (1, 2, 4, 8 bytes) and the byte order; new windows take them over.</summary>
        public void SetUnit(int unit, bool big) {
            Fit().SetUnit(unit, big);
        }

        /// <summary>The value of Unit bytes at p in the chosen byte order; n: the bytes it took.</summary>
        public ulong ValueAt(int p, out int n) {
            return Box.ValueAt(p, out n);
        }

        /// <summary>Moves the cursor to a byte and keeps it visible.</summary>
        public void MoveTo(int p) {
            Fit().MoveTo(p);
        }

        /// <summary>The display switches and copy formats as a menu.</summary>
        public Menu OptionsMenu() {
            return Fit().OptionsMenu();
        }

        /// <summary>Sets the format of the value column ("hex", "dec", "oct", "bin").</summary>
        public void SetFormat(string format) {
            Fit().SetFormat(format);
        }

        /// <summary>Copies the selected bytes to the clipboard: "hex", "c", "base64" or "text".</summary>
        public void Copy(string kind) {
            Fit().Copy(kind);
        }

        /// <summary>True when a file looks binary (programs open such files in a hex view).</summary>
        public static bool LooksBinary(string path) {
            return HexBox.LooksBinary(path);
        }

        /// <summary>Asks for bytes or text and finds them.</summary>
        public void Find() {
            Fit().Find();
        }

        /// <summary>F3: finds the last bytes again (from the start when top).</summary>
        public void FindNext(bool top) {
            Fit().FindNext(top);
        }

        /// <summary>The bytes as text in SourceEncoding.</summary>
        public string Text() {
            return Box.BytesText();
        }

        /// <inheritdoc/>
        public override void VScroll(out int total, out int top, out int visible) {
            Fit().VScroll(out total, out top, out visible);
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            Fit().SetVTop(top);
        }

        /// <inheritdoc/>
        public override string StatusInfo() {
            return Fit().StatusText();
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            return Box.FooterItems();
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Fit().DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Fit().OnKey(e) || base.OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (!Dragging && Fit().OnMouse(e)) {
                return true;
            }
            return base.OnMouse(e);
        }
    }
}
