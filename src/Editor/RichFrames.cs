// The frame layer of rich text shown on pages: frames placed on a sheet in cells, the text flows around them, the program
// draws what is in them. A frame is selected, moved and resized with the mouse and the keys; its changes are steps of the
// same Undo as the text's.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A frame on a sheet (RichFeatures.Frames with RichMemo.PageSetup).</summary>
    public sealed class RichPageFrame {
        /// <summary>The sheet it stands on, from 0 (not used by a master frame).</summary>
        public int Page { get; set; }
        /// <summary>Its first column, counted from the sheet's left edge (the margin included).</summary>
        public int Column { get; set; }
        /// <summary>Its first row, counted from the sheet's top edge (the margin included).</summary>
        public int Row { get; set; }
        /// <summary>Its columns.</summary>
        public int Width { get; set; } = 20;
        /// <summary>Its rows.</summary>
        public int Height { get; set; } = 6;
        /// <summary>The program's own text about what is in the frame.</summary>
        public string Data { get; set; } = "";
        /// <summary>It stands on every sheet (a master page's frame).</summary>
        public bool Master { get; set; }
        /// <summary>A master frame's kind of sheet: it stands only on sheets of that kind; empty: on every sheet.</summary>
        public string Kind { get; set; } = "";
        /// <summary>Frames of one story name are linked: one text runs through them, sheet by sheet and on a sheet in their
        /// order (columns are frames side by side). Empty: the frame stands alone; master frames are never linked.</summary>
        public string Story { get; set; } = "";
        /// <summary>The text flows around it; else it lies over the text.</summary>
        public bool Wrap { get; set; } = true;
        /// <summary>It can be selected but not moved or sized.</summary>
        public bool Locked { get; set; }
        /// <summary>It is not drawn and the text does not flow around it.</summary>
        public bool Hidden { get; set; }
        /// <summary>What lies in front: a higher number is drawn later; equal numbers keep the order of Frames.</summary>
        public int Z { get; set; }
        /// <summary>A master frame's name, given when a sheet first overrides it (for saving).</summary>
        public string Key { get; set; } = "";
        /// <summary>The Key of the master frame this one takes the place of on its sheet (empty: none).</summary>
        public string Overrides { get; set; } = "";

        /// <summary>A copy of its own.</summary>
        public RichPageFrame Clone() {
            return (RichPageFrame)MemberwiseClone();
        }

        /// <summary>A copy with its values brought into range.</summary>
        internal RichPageFrame Kept() {
            RichPageFrame f = Clone();
            f.Page = Math.Max(0, f.Page);
            f.Column = Math.Clamp(f.Column, 0, 1000);
            f.Row = Math.Clamp(f.Row, 0, 1000);
            f.Width = Math.Clamp(f.Width, 1, 1000);
            f.Height = Math.Clamp(f.Height, 1, 1000);
            f.Data = f.Data ?? "";
            f.Kind = f.Kind ?? "";
            f.Story = f.Story ?? "";
            f.Key = f.Key ?? "";
            f.Overrides = f.Overrides ?? "";
            return f;
        }
    }

    public sealed partial class RichDocument {
        /// <summary>The frames as they are: never changed in place, so that the steps of Undo can share them.</summary>
        internal RichPageFrame[] PageFrames = new RichPageFrame[0];
        /// <summary>The kind of each sheet from the first (empty: the default); never changed in place either.</summary>
        internal string[] PageKinds = new string[0];
        /// <summary>The kind of the sheets that have none of their own.</summary>
        internal string DefaultKind = "";

        /// <summary>The kind of a sheet, from 0.</summary>
        internal string KindOfPage(int page) {
            return page >= 0 && page < PageKinds.Length && PageKinds[page].Length > 0 ? PageKinds[page] : DefaultKind;
        }

        /// <summary>True when a frame stands on a sheet: its own one, or for a master frame one of its kind.</summary>
        internal bool StandsOn(RichPageFrame f, int page) {
            if (f.Hidden) {
                return false;
            }
            if (!f.Master) {
                return f.Page == page;
            }
            return (f.Kind.Length == 0 || f.Kind == KindOfPage(page)) && (f.Key.Length == 0 || OverrideOf(f.Key, page) < 0);
        }

        /// <summary>The frame that takes the place of the master frame named key on a sheet (-1: none).</summary>
        internal int OverrideOf(string key, int page) {
            for (int i = 0; i < PageFrames.Length; i++) {
                if (!PageFrames[i].Master && PageFrames[i].Page == page && PageFrames[i].Overrides == key) {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>The numbers of the frames from the back to the front.</summary>
        internal int[] FrameOrder() {
            int[] order = new int[PageFrames.Length];
            for (int i = 0; i < order.Length; i++) {
                int at = i;
                while (at > 0 && PageFrames[order[at - 1]].Z > PageFrames[i].Z) {
                    order[at] = order[at - 1];
                    at--;
                }
                order[at] = i;
            }
            return order;
        }

        /// <summary>True when a frame makes the text flow around it.</summary>
        internal bool HasWrappingFrames {
            get {
                for (int i = 0; i < PageFrames.Length; i++) {
                    if (PageFrames[i].Wrap) {
                        return true;
                    }
                }
                return false;
            }
        }
    }

    /// <summary>What the mouse does with the selected frame.</summary>
    enum RichFrameDrag {
        /// <summary>Nothing</summary>
        None,
        /// <summary>It moves with the pointer</summary>
        Move,
        /// <summary>Its bottom right corner follows the pointer</summary>
        Resize
    }

    /// <summary>Where the keys of a text with frames go (RichMemo.FrameState).</summary>
    public enum RichFrameState {
        /// <summary>Into the text</summary>
        Text,
        /// <summary>A frame is selected: the keys move and size it</summary>
        Selected,
        /// <summary>The frame's editor has them</summary>
        Editing
    }

    public sealed partial class RichMemo {
        RichFrameState _frameState;
        Control _editor;                        // the control in the frame that is edited
        bool _editClick;                        // a press on the selected frame: released where it was, it edits
        int _framePage;                         // the sheet a master frame was last touched on
        int _frame = -1;                        // the selected frame
        RichFrameDrag _frameDrag;
        int _grabX, _grabY;                     // where in the frame the drag began
        int _pressX, _pressY;                   // where the button went down

        /// <summary>A frame was double clicked, or Enter pressed while it is selected.</summary>
        public event Action<int> FrameActivated;
        /// <summary>Another frame or none is selected.</summary>
        public event Action FrameSelected;

        /// <summary>Gives the control that edits frame i in place (a RichMemo of its text, a sheet, any control), or null
        /// when the frame has none; then Enter and a double click raise FrameActivated. The control is put over the frame
        /// and gets the keys and the mouse until Esc or a click elsewhere.</summary>
        public Func<int, Control> FrameEditor { get; set; }
        /// <summary>The editor of a frame was closed; the program takes its content over (SetFrame makes it a step of
        /// Undo).</summary>
        public event Action<int> FrameEditEnded;

        /// <summary>Where the keys go now.</summary>
        public RichFrameState FrameState {
            get { return _frameState; }
        }

        /// <summary>The control that edits a frame now (null: none).</summary>
        public Control EditingControl {
            get { return _editor; }
        }

        /// <summary>Puts the editor of frame i over it and gives it the keys; false when FrameEditor has none.</summary>
        public bool BeginFrameEdit(int i) {
            if (i < 0 || i >= _doc.PageFrames.Length || PageSetup == null || FrameEditor == null) {
                return false;
            }
            Control editor = FrameEditor(i);
            if (editor == null) {
                return false;
            }
            SelectedFrame = i;
            EndFrameEdit();
            editor.App = App;
            editor.Host = Host;
            editor.FocusRule = delegate() {
                return Focused;
            };
            _editor = editor;
            _frameState = RichFrameState.Editing;
            RichMemo memo = editor as RichMemo;
            if (memo != null) {
                memo.Chain = null;
            }
            PlaceEditor();
            if (memo != null && memo.Chain != null) {
                memo.ChainEnter(StoryFrames(_doc.PageFrames[i].Story).IndexOf(i));
            }
            return true;
        }

        /// <summary>Closes the editor; the frame stays selected.</summary>
        public void EndFrameEdit() {
            if (_frameState != RichFrameState.Editing) {
                return;
            }
            if (App != null && App.Capture == _editor) {
                App.Capture = null;
            }
            _editor = null;
            _frameState = RichFrameState.Selected;
            FrameEditEnded?.Invoke(_frame);
        }

        /// <summary>The frames of a story in the order its text runs through them.</summary>
        List<int> StoryFrames(string story) {
            List<int> linked = new List<int>();
            for (int i = 0; i < _doc.PageFrames.Length; i++) {
                RichPageFrame f = _doc.PageFrames[i];
                if (f.Master || f.Hidden || f.Story != story) {
                    continue;
                }
                int at = linked.Count;
                while (at > 0 && _doc.PageFrames[linked[at - 1]].Page > f.Page) {
                    at--;
                }
                linked.Insert(at, i);
            }
            return linked;
        }

        /// <summary>The sheet the keys mean with frame i: its own one; for a master frame the sheet it was touched on, else
        /// the first of its kind (-1: there is none).</summary>
        int PageOfFrame(int i) {
            RichPageFrame f = _doc.PageFrames[i];
            int count = _layout.PageCount;
            if (!f.Master) {
                return Math.Min(f.Page, count - 1);
            }
            if (_framePage < count && _doc.StandsOn(f, _framePage)) {
                return _framePage;
            }
            for (int page = 0; page < count; page++) {
                if (_doc.StandsOn(f, page)) {
                    return page;
                }
            }
            return -1;
        }

        /// <summary>Puts the editor where the selected frame stands on the screen.</summary>
        void PlaceEditor() {
            RichPageFrame f = _doc.PageFrames[_frame];
            int page = Math.Max(0, PageOfFrame(_frame));
            Rect at = new Rect(PageX + f.Column, TextOrigin() + _layout.SheetTop(page) + f.Row, f.Width, f.Height);
            RichMemo memo = _editor as RichMemo;
            if (memo != null && !f.Master && f.Story.Length > 0) {
                // a linked frame: the editor lies over the text area and has a box in every frame of the story
                List<int> linked = StoryFrames(f.Story);
                Rect[] boxes = new Rect[linked.Count];
                at = new Rect(Bounds.X, TextY, Width, Rows);
                for (int k = 0; k < boxes.Length; k++) {
                    RichPageFrame g = _doc.PageFrames[linked[k]];
                    int sheet = Math.Min(g.Page, _layout.PageCount - 1);
                    boxes[k] = new Rect(PageX + g.Column - at.X, TextOrigin() + _layout.SheetTop(sheet) + g.Row - at.Y, g.Width, g.Height);
                }
                memo.Chain = boxes;
            }
            _editor.Width = at.W;
            _editor.Height = at.H;
            _editor.Bounds = at;
        }

        /// <summary>Draws what is in a frame: the screen (clipped to what is in view), the frame and its rectangle, which
        /// may reach outside the view. Without it a frame shows its Data in a box.</summary>
        public Action<Screen, RichPageFrame, Rect> DrawFrame {
            get { return _layout.DrawFrame; }
            set { _layout.DrawFrame = value; }
        }

        /// <summary>Master frames are not selected with the mouse or the keys (the default): clicks go to the text.</summary>
        public bool MastersLocked { get; set; } = true;

        /// <summary>Copies of the frames, in the order they are drawn.</summary>
        public List<RichPageFrame> Frames {
            get {
                List<RichPageFrame> all = new List<RichPageFrame>(_doc.PageFrames.Length);
                for (int i = 0; i < _doc.PageFrames.Length; i++) {
                    all.Add(_doc.PageFrames[i].Clone());
                }
                return all;
            }
        }

        /// <summary>The selected frame (-1: none, the keys write text).</summary>
        public int SelectedFrame {
            get { return _frame >= _doc.PageFrames.Length ? -1 : _frame; }
            set {
                int frame = value >= 0 && value < _doc.PageFrames.Length ? value : -1;
                if (frame == _frame) {
                    return;
                }
                EndFrameEdit();
                _frame = frame;
                _frameState = frame < 0 ? RichFrameState.Text : RichFrameState.Selected;
                _frameDrag = RichFrameDrag.None;
                _doc.Break();
                FrameSelected?.Invoke();
            }
        }

        /// <summary>The frames of a loaded document: no step for Undo, the text stays unchanged.</summary>
        public void LoadFrames(IEnumerable<RichPageFrame> frames) {
            List<RichPageFrame> all = new List<RichPageFrame>();
            if (Has(RichFeatures.Frames) && frames != null) {
                foreach (RichPageFrame f in frames) {
                    all.Add(f.Kept());
                }
            }
            SelectedFrame = -1;
            _doc.PageFrames = all.ToArray();
            _doc.Touched();
        }

        /// <summary>The kind of the sheets that were given none (empty at first); master frames of that kind stand on them.</summary>
        public string DefaultPageKind {
            get { return _doc.DefaultKind; }
            set {
                _doc.DefaultKind = value ?? "";
                _doc.Touched();
            }
        }

        /// <summary>The kinds given to the sheets, from the first one (empty: DefaultPageKind); for saving.</summary>
        public List<string> PageKinds {
            get { return new List<string>(_doc.PageKinds); }
        }

        /// <summary>The kind of sheet page, from 0.</summary>
        public string PageKindOf(int page) {
            return _doc.KindOfPage(page);
        }

        /// <summary>The kinds of the sheets of a loaded document: no step for Undo.</summary>
        public void LoadPageKinds(IEnumerable<string> kinds) {
            List<string> all = new List<string>();
            if (Has(RichFeatures.Frames) && kinds != null) {
                foreach (string kind in kinds) {
                    all.Add(kind ?? "");
                }
            }
            _doc.PageKinds = all.ToArray();
            _doc.Touched();
        }

        /// <summary>Gives sheet page (from 0) a kind, or with an empty one the default again; a step of Undo.</summary>
        public void SetPageKind(int page, string kind) {
            kind = kind ?? "";
            if (!Has(RichFeatures.Frames) || page < 0 || page > 100000) {
                return;
            }
            string[] all = new string[Math.Max(_doc.PageKinds.Length, page + 1)];
            for (int i = 0; i < all.Length; i++) {
                all[i] = i < _doc.PageKinds.Length ? _doc.PageKinds[i] : "";
            }
            if (all[page] == kind) {
                return;
            }
            all[page] = kind;
            _doc.Break();
            _doc.Begin(_row, _col, "");
            _doc.End(_row, _col);
            _doc.PageKinds = all;
            Changed();
        }

        /// <summary>Puts an empty sheet in before sheet page (from 0; PageCount: behind the last one) as one step of Undo: the text
        /// from there on, the frames and the page kinds move one sheet down. Needs PageSetup and the Breaks feature.</summary>
        public bool InsertSheet(int page, string kind = "") {
            if (PageSetup == null || !Has(RichFeatures.Breaks)) {
                return false;
            }
            Rewrap();
            int count = _layout.PageCount;
            if (page < 0 || page > count) {
                return false;
            }
            int row = _pars.Count - 1;
            int col = _pars[row].Text.Length;
            if (page < count) {
                for (int k = 0; k < _layout.Lines.Count; k++) {
                    if (_layout.Lines[k].Page == page) {
                        row = _layout.Lines[k].Par;
                        col = _layout.Lines[k].At;
                        break;
                    }
                }
            }
            if (_pars[row].Table && row > 0 && _pars[row - 1].Table) {
                return false;                       // a table is not cut in two
            }
            _doc.Break();
            _doc.Begin(_row, _col, "");

            RichPageFrame[] frames = (RichPageFrame[])_doc.PageFrames.Clone();
            for (int i = 0; i < frames.Length; i++) {
                if (!frames[i].Master && frames[i].Page >= page) {
                    frames[i] = frames[i].Clone();
                    frames[i].Page++;
                }
            }
            _doc.PageFrames = frames;
            List<string> kinds = new List<string>(_doc.PageKinds);
            if (page < kinds.Count || !string.IsNullOrEmpty(kind)) {
                while (kinds.Count < page) {
                    kinds.Add("");
                }
                kinds.Insert(page, kind ?? "");
                _doc.PageKinds = kinds.ToArray();
            }

            // one break is enough unless the sheet before has room left for it
            if (page < count) {
                if (col > 0) {
                    _doc.InsertPage(ref row, ref col);
                } else {
                    _doc.InsertBreak(row);
                    row++;
                }
                _doc.Touched();
                Rewrap();
                if (_layout.PageOf(row) < page + 2) {
                    _doc.InsertBreak(row);
                    row++;
                }
            } else {
                _doc.InsertPage(ref row, ref col);
                _doc.Touched();
                Rewrap();
                if (_layout.PageCount < count + 1) {
                    _doc.InsertPage(ref row, ref col);
                }
            }
            _row = row;
            _col = col;
            _ar = -1;
            _doc.End(_row, _col);
            SelectedFrame = -1;
            Changed();
            return true;
        }

        /// <summary>Puts a frame on top of the others (Features.Frames) and returns its number (-1: not possible).</summary>
        public int AddFrame(RichPageFrame frame) {
            if (!Has(RichFeatures.Frames) || frame == null) {
                return -1;
            }
            RichPageFrame[] all = new RichPageFrame[_doc.PageFrames.Length + 1];
            _doc.PageFrames.CopyTo(all, 0);
            all[all.Length - 1] = frame.Kept();
            PutFrames(all, "");
            return all.Length - 1;
        }

        /// <summary>Puts several frames on top of the others in one step of Undo, as the columns of one text, and returns the
        /// number of the first (-1: not possible).</summary>
        public int AddFrames(IList<RichPageFrame> frames) {
            if (!Has(RichFeatures.Frames) || frames == null || frames.Count == 0) {
                return -1;
            }
            int first = _doc.PageFrames.Length;
            RichPageFrame[] all = new RichPageFrame[first + frames.Count];
            _doc.PageFrames.CopyTo(all, 0);
            for (int i = 0; i < frames.Count; i++) {
                all[first + i] = frames[i].Kept();
            }
            PutFrames(all, "");
            return first;
        }

        /// <summary>Gives frame i another place, size or content.</summary>
        public void SetFrame(int i, RichPageFrame frame) {
            if (i < 0 || i >= _doc.PageFrames.Length || frame == null) {
                return;
            }
            RichPageFrame[] all = (RichPageFrame[])_doc.PageFrames.Clone();
            all[i] = frame.Kept();
            PutFrames(all, "");
        }

        /// <summary>Takes frame i away.</summary>
        public void RemoveFrame(int i) {
            if (i < 0 || i >= _doc.PageFrames.Length) {
                return;
            }
            List<RichPageFrame> all = new List<RichPageFrame>(_doc.PageFrames);
            all.RemoveAt(i);
            SelectedFrame = -1;
            PutFrames(all.ToArray(), "");
        }

        /// <summary>Brings frame i one step to the front or the back, as one step of Undo. The numbers of the frames and with
        /// them the order of linked text stay as they are; only Z changes. False when it is there already.</summary>
        public bool MoveFrame(int i, bool front) {
            if (i < 0 || i >= _doc.PageFrames.Length) {
                return false;
            }
            int[] order = _doc.FrameOrder();
            int at = Array.IndexOf(order, i);
            int to = front ? at + 1 : at - 1;
            if (to < 0 || to >= order.Length) {
                return false;
            }
            order[at] = order[to];
            order[to] = i;
            RichPageFrame[] all = (RichPageFrame[])_doc.PageFrames.Clone();
            for (int k = 0; k < order.Length; k++) {
                if (all[order[k]].Z != k) {
                    all[order[k]] = all[order[k]].Clone();
                    all[order[k]].Z = k;
                }
            }
            PutFrames(all, "");
            return true;
        }

        /// <summary>Gives sheet page its own copy of master frame i, behind the sheet's frames, as one step of Undo; the
        /// master is not shown on that sheet then. Returns the number of the copy, which is selected (-1: not possible).
        /// Removing the copy (Del, ReturnToMaster) shows the master again.</summary>
        public int OverrideMaster(int i, int page) {
            if (i < 0 || i >= _doc.PageFrames.Length || !_doc.PageFrames[i].Master || !_doc.StandsOn(_doc.PageFrames[i], page)) {
                return -1;
            }
            RichPageFrame[] all = new RichPageFrame[_doc.PageFrames.Length + 1];
            _doc.PageFrames.CopyTo(all, 0);
            RichPageFrame master = all[i].Clone();
            if (master.Key.Length == 0) {
                int n = 1;
                for (int k = 0; k < _doc.PageFrames.Length; k++) {
                    if (_doc.PageFrames[k].Key == "m" + n) {
                        n++;
                        k = -1;
                    }
                }
                master.Key = "m" + n;
                all[i] = master;
            }
            RichPageFrame copy = master.Clone();
            copy.Master = false;
            copy.Kind = "";
            copy.Page = page;
            copy.Overrides = master.Key;
            copy.Key = "";
            int[] order = _doc.FrameOrder();
            copy.Z = _doc.PageFrames[order[0]].Z - 1;
            all[all.Length - 1] = copy;
            PutFrames(all, "");
            SelectedFrame = all.Length - 1;
            return all.Length - 1;
        }

        /// <summary>Removes the copy i of a master frame, so that the master shows again; false when it is no such copy.</summary>
        public bool ReturnToMaster(int i) {
            if (i < 0 || i >= _doc.PageFrames.Length || _doc.PageFrames[i].Overrides.Length == 0) {
                return false;
            }
            RemoveFrame(i);
            return true;
        }

        /// <summary>The sheet the selected frame is meant on (a master frame: the one it was touched on; -1: none).</summary>
        public int SelectedFramePage {
            get { return SelectedFrame < 0 ? -1 : PageOfFrame(_frame); }
        }

        /// <summary>A change of the frames as a step of Undo; changes of one kind in a row are one step.</summary>
        void PutFrames(RichPageFrame[] all, string kind) {
            if (kind.Length == 0) {
                _doc.Break();
            }
            _doc.Begin(_row, _col, kind);
            _doc.End(_row, _col);
            _doc.PageFrames = all;
            Changed();
        }

        /// <summary>Moves or sizes the selected frame.</summary>
        void PlaceFrame(int column, int row, int width, int height) {
            RichPageFrame old = _doc.PageFrames[_frame];
            if (old.Locked) {
                return;
            }
            RichPageFrame f = old.Clone();
            f.Column = Math.Clamp(column, 0, Math.Max(0, PageSetup.Columns - 1));
            f.Row = Math.Clamp(row, 0, Math.Max(0, PageSetup.Rows - 1));
            f.Width = Math.Clamp(width, 1, Math.Max(1, PageSetup.Columns - f.Column));
            f.Height = Math.Clamp(height, 1, Math.Max(1, PageSetup.Rows - f.Row));
            if (f.Column == old.Column && f.Row == old.Row && f.Width == old.Width && f.Height == old.Height) {
                return;
            }
            RichPageFrame[] all = (RichPageFrame[])_doc.PageFrames.Clone();
            all[_frame] = f;
            PutFrames(all, "frame" + _frame);
        }

        /// <summary>The screen row the first sheet of the text starts on, which lies above the view when scrolled.</summary>
        int TextOrigin() {
            int y = TextY - _over;
            for (int k = 0; k < _top && k < _lines.Count; k++) {
                y -= _lines[k].Rows;
            }
            return y;
        }

        /// <summary>The frame at a screen cell, the topmost first (-1: none), and its rectangle there.</summary>
        int FrameAt(int x, int y, out Rect at, out int sheet) {
            at = new Rect(0, 0, 0, 0);
            sheet = 0;
            if (PageSetup == null || y < TextY || y >= TextY + Rows) {
                return -1;
            }
            int origin = TextOrigin();
            int[] order = _doc.FrameOrder();
            for (int n = order.Length - 1; n >= 0; n--) {
                int i = order[n];
                RichPageFrame f = _doc.PageFrames[i];
                if (f.Master && MastersLocked) {
                    continue;
                }
                for (int page = 0; page < _layout.PageCount; page++) {
                    if (!_doc.StandsOn(f, page)) {
                        continue;
                    }
                    Rect r = new Rect(PageX + f.Column, origin + _layout.SheetTop(page) + f.Row, f.Width, f.Height);
                    if (x >= r.X && x < r.X + r.W && y >= r.Y && y < r.Y + r.H) {
                        at = r;
                        sheet = page;
                        return i;
                    }
                }
            }
            return -1;
        }

        /// <summary>The mouse on the frames: selects, moves, sizes, activates. False when the click is the text's.</summary>
        bool FrameMouse(KeyEvent e) {
            if (_frameState == RichFrameState.Editing) {
                Rect b = _editor.Bounds;
                RichMemo memo = _editor as RichMemo;
                bool inside = e.X >= b.X && e.X < b.X + b.W && e.Y >= b.Y && e.Y < b.Y + b.H && e.Y >= TextY && e.Y < TextY + Rows
                    && (memo == null || memo.Chain == null || memo.ChainBoxAt(e.X, e.Y) >= 0);
                if (inside || App.Capture == _editor) {
                    _editor.OnMouse(e);
                    return true;
                }
                if (e.Mouse != MouseKind.Press) {
                    return false;
                }
                EndFrameEdit();
            }
            if (_frameDrag != RichFrameDrag.None && App.Capture == this && (e.Mouse == MouseKind.Drag || e.Mouse == MouseKind.Release)) {
                if (SelectedFrame >= 0) {
                    RichPageFrame f = _doc.PageFrames[_frame];
                    int page = Math.Max(0, PageOfFrame(_frame));
                    int column = e.X - PageX, row = e.Y - TextOrigin() - _layout.SheetTop(page);
                    if (e.X - PageX != _pressX || e.Y != _pressY) {
                        _editClick = false;
                    }
                    if (_frameDrag == RichFrameDrag.Move) {
                        PlaceFrame(column - _grabX, row - _grabY, f.Width, f.Height);
                    } else {
                        PlaceFrame(f.Column, f.Row, column - f.Column + 1, row - f.Row + 1);
                    }
                }
                if (e.Mouse == MouseKind.Release) {
                    _frameDrag = RichFrameDrag.None;
                    App.Capture = null;
                    _doc.Break();
                    if (_editClick) {
                        _editClick = false;
                        if (BeginFrameEdit(_frame)) {
                            ClickEditor(e.X, e.Y);
                        }
                    }
                }
                return true;
            }
            if (e.Mouse != MouseKind.Press || e.Button != 0 && e.Button != 2) {
                return false;
            }
            Rect at;
            int sheet;
            int i = FrameAt(e.X, e.Y, out at, out sheet);
            if (i < 0) {
                if (e.Y >= TextY && e.Y < TextY + Rows) {
                    SelectedFrame = -1;
                }
                return false;
            }
            bool again = i == SelectedFrame;
            SelectedFrame = i;
            _framePage = sheet;
            if (e.Button != 0) {
                return false;                       // the program's context menu
            }
            if (e.Clicks >= 2) {
                if (BeginFrameEdit(i)) {
                    ClickEditor(e.X, e.Y);
                } else {
                    FrameActivated?.Invoke(i);
                }
                return true;
            }
            _editClick = again;
            _pressX = e.X - PageX;
            _pressY = e.Y;
            _frameDrag = e.X == at.X + at.W - 1 && e.Y == at.Y + at.H - 1 ? RichFrameDrag.Resize : RichFrameDrag.Move;
            _grabX = e.X - at.X;
            _grabY = e.Y - at.Y;
            _doc.Break();
            App.Capture = this;
            return true;
        }

        /// <summary>The keys while a frame is selected: arrows move, with Shift size, Del removes, Enter activates, Tab goes
        /// to the next frame, Esc back to the text; typing is not for the text then. False for keys of the whole text.</summary>
        bool FrameKey(KeyEvent e) {
            if (_frameState == RichFrameState.Editing) {
                if (_editor.OnKey(e)) {
                    ShowEditorCaret();
                    return true;
                }
                if (e.Code == KeyCode.Esc) {
                    EndFrameEdit();
                    return true;
                }
                return false;
            }
            if (SelectedFrame < 0 || PageSetup == null || e.Alt) {
                return false;
            }
            RichPageFrame f = _doc.PageFrames[_frame];
            int dx = e.Code == KeyCode.Left ? -1 : e.Code == KeyCode.Right ? 1 : 0;
            int dy = e.Code == KeyCode.Up ? -1 : e.Code == KeyCode.Down ? 1 : 0;
            if ((dx != 0 || dy != 0) && !e.Ctrl) {
                if (e.Shift) {
                    PlaceFrame(f.Column, f.Row, f.Width + dx, f.Height + dy);
                } else {
                    PlaceFrame(f.Column + dx, f.Row + dy, f.Width, f.Height);
                }
                ShowFrame();
                return true;
            }
            switch (e.Code) {
                case KeyCode.Esc:
                    SelectedFrame = -1;
                    return true;
                case KeyCode.Enter:
                    if (!BeginFrameEdit(_frame)) {
                        FrameActivated?.Invoke(_frame);
                    }
                    return true;
                case KeyCode.Del:
                case KeyCode.Backspace:
                    RemoveFrame(_frame);
                    return true;
                case KeyCode.Tab:
                    for (int n = 1; n <= _doc.PageFrames.Length; n++) {
                        int i = (_frame + (e.Shift ? _doc.PageFrames.Length - n % _doc.PageFrames.Length : n)) % _doc.PageFrames.Length;
                        if (!_doc.PageFrames[i].Master || !MastersLocked) {
                            SelectedFrame = i;
                            ShowFrame();
                            break;
                        }
                    }
                    return true;
                case KeyCode.Char:
                    if (!e.Ctrl && (e.Ch == '+' || e.Ch == '-')) {
                        MoveFrame(_frame, e.Ch == '+');
                    }
                    return !e.Ctrl;                 // Ctrl+Z and the like stay
                case KeyCode.Paste:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Puts the caret of a linked story where the mouse was.</summary>
        void ClickEditor(int x, int y) {
            RichMemo memo = _editor as RichMemo;
            if (memo == null || memo.Chain == null) {
                return;
            }
            int box = memo.ChainBoxAt(x, y);
            if (box < 0) {
                return;
            }
            int line = memo.Flow().LineNear(box, x - memo.Bounds.X - memo.Chain[box].X, y - memo.Bounds.Y - memo.Chain[box].Y);
            if (line >= 0) {
                int par, col;
                memo.Flow().PositionIn(box, line, x - memo.Bounds.X - memo.Chain[box].X, out par, out col);
                memo.Go(par, col, false, false);
            }
        }

        /// <summary>Scrolls so that the caret of a linked story stays in view.</summary>
        void ShowEditorCaret() {
            RichMemo memo = _editor as RichMemo;
            if (memo == null || _frameState != RichFrameState.Editing || memo.Chain == null) {
                return;
            }
            Rewrap();
            PlaceEditor();
            int x, y;
            if (!memo.ChainCaret(out x, out y)) {
                return;
            }
            y += memo.Bounds.Y - TextY;                 // the row in the view
            int seen = TextY - TextOrigin();
            if (y < 0) {
                ScrollRows(seen + y);
            } else if (y >= Rows) {
                ScrollRows(seen + y - Rows + 1);
            }
        }

        /// <summary>Puts so many rows of the text above the view.</summary>
        void ScrollRows(int rows) {
            rows = Math.Max(0, rows);
            _top = 0;
            while (_top + 1 < _lines.Count && rows >= _lines[_top].Rows) {
                rows -= _lines[_top].Rows;
                _top++;
            }
            _over = Math.Max(0, Math.Min(rows, _lines[_top].Rows - Rows));
        }

        /// <summary>Scrolls so that the selected frame's top is in view.</summary>
        void ShowFrame() {
            Rewrap();
            if (SelectedFrame < 0 || _lines.Count == 0) {
                return;
            }
            RichPageFrame f = _doc.PageFrames[_frame];
            int want = _layout.SheetTop(Math.Max(0, PageOfFrame(_frame))) + f.Row;
            int seen = TextY - TextOrigin();        // the text's rows above the view
            if (want >= seen && want + Math.Min(f.Height, Rows) <= seen + Rows) {
                return;
            }
            ScrollRows(want - Math.Max(0, (Rows - f.Height) / 2));
        }
    }
}
