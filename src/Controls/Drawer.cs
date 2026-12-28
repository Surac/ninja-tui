// A drawer: a part of a window or dialog (an on-screen keyboard, a device bar) that folds away to one side.
// Open, it shows a title row with a fold button (◄ ► ▲ ▼ towards its side) and its content below; folded, only a
// strip stays: three columns at the left or right side (the open button, then the title down the strip) or one row
// at the top or bottom (the open button and the title), drawn like the IDE's folded side bars. A click on the strip
// or the fold button, or Space/Enter while it has the focus, opens or folds it. Extent says how much room it takes,
// so the layout gives the rest to the neighbour (the picture grows).
using System;

namespace NjTui {

    /// <summary>The side a drawer folds to.</summary>
    public enum DrawerSide {
        /// <summary>Folds to the left edge.</summary>
        Left,
        /// <summary>Folds to the right edge.</summary>
        Right,
        /// <summary>Folds to the top edge.</summary>
        Top,
        /// <summary>Folds to the bottom edge.</summary>
        Bottom
    }

    /// <summary>A folding container for one control (or a drawing callback).</summary>
    public sealed class Drawer : Control {
        /// <summary>The title on the folded strip and the frame.</summary>
        public string Title { get; set; }
        /// <summary>The side the drawer folds to.</summary>
        public DrawerSide Side { get; set; }
        /// <summary>The drawer is open (else only its strip shows).</summary>
        public bool Open { get; set; } = true;
        /// <summary>The content's columns (left, right) or rows (top, bottom) when open</summary>
        public int Size { get; set; } = 10;
        /// <summary>Drawn in the open drawer (its Bounds are set here)</summary>
        public Control Content { get; set; }
        /// <summary>Or a drawing of the program's own</summary>
        public Action<Screen, Rect> DrawContent { get; set; }
        /// <summary>After it opened (true) or folded</summary>
        public event Action<bool> Toggled;
        /// <summary>Width (or height) of the folded strip.</summary>
        public const int StripWidth = 3;

        /// <summary>Drawer with a title on a side.</summary>
        public Drawer(string title, DrawerSide side, int size) {
            Title = title ?? "";
            Side = side;
            Size = size;
            Focusable = false;
        }

        /// <summary>True for a drawer at the left or right.</summary>
        bool Vertical {
            get { return Side == DrawerSide.Left || Side == DrawerSide.Right; }
        }

        /// <summary>
        /// Columns (left, right) or rows (top, bottom) the drawer takes: the strip when folded, else the title row or
        /// strip plus the content.
        /// </summary>
        public int Extent {
            get { return Open ? Size + (Vertical ? 0 : 1) : (Vertical ? StripWidth : 1); }
        }

        /// <summary>The cells of the content (open drawer): below the title row.</summary>
        public Rect ContentRect {
            get {
                Rect b = Bounds;
                return Open ? new Rect(b.X, b.Y + 1, b.W, Math.Max(0, b.H - 1)) : new Rect(b.X, b.Y, 0, 0);
            }
        }

        /// <summary>The mark that opens (folded) or folds (open) the drawer.</summary>
        char Mark(bool ascii) {
            bool toward = Open;         // open: the mark points to the side it folds to
            switch (Side) {
                case DrawerSide.Left: return toward ? (ascii ? '<' : '◄') : (ascii ? '>' : '►');
                case DrawerSide.Right: return toward ? (ascii ? '>' : '►') : (ascii ? '<' : '◄');
                case DrawerSide.Top: return toward ? (ascii ? '^' : '▲') : (ascii ? 'v' : '▼');
                default: return toward ? (ascii ? 'v' : '▼') : (ascii ? '^' : '▲');
            }
        }

        /// <summary>Opens or folds the drawer.</summary>
        public void Toggle() {
            Open = !Open;
            if (Toggled != null) {
                Toggled(Open);
            }
        }

        /// <summary>Draws the strip (folded) or the title row and the content (open).</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            Rect b = Bounds;
            if (b.W <= 0 || b.H <= 0) {
                return;
            }
            if (!Open) {
                s.Fill(b, ' ', t.TabRow);
                if (Vertical) {
                    s.Put(b.X + 1, b.Y, Mark(s.Ascii), t.RowButtons);
                    string title = Hot.ShortenName(Plain, Math.Max(0, b.H - 4));
                    if (title.Length >= 2) {
                        StripBlock(s, b.X, b.Y + 2, b.W, title, t.RowButtons, true);
                    }
                } else {
                    s.Put(b.X + 1, b.Y, Mark(s.Ascii), t.RowButtons);
                    s.Put(b.X, b.Y, ' ', t.RowButtons);
                    s.Put(b.X + 2, b.Y, ' ', t.RowButtons);
                    int end = TitleText(s, b.X + 3, b.Y, b.W - 5, t.RowButtons);
                    s.Put(end, b.Y, ' ', t.RowButtons);
                }
                return;
            }
            s.Fill(new Rect(b.X, b.Y, b.W, 1), ' ', t.TabRow);
            s.Put(b.X + 1, b.Y, Mark(s.Ascii), t.RowButtons);
            TitleText(s, b.X + 3, b.Y, b.W - 4, t.TabRow);
            Rect c = ContentRect;
            if (Content != null) {
                Content.App = App;
                Content.Parent = Parent;
                Content.Host = Host;
                Content.Bounds = c;
                Content.Width = c.W;
                Content.Height = c.H;
                Content.DrawState(s);
            } else if (DrawContent != null) {
                DrawContent(s, c);
            }
        }

        /// <summary>
        /// Draws one title block of a folded strip, the same in drawers and the workbench's folded areas: vertical, a
        /// block width columns wide with a blank row, the letters down the middle column and a blank row; horizontal,
        /// the text with a blank at each side. Returns the cells the block covers (for clicks).
        /// </summary>
        public static Rect StripBlock(Screen s, int x, int y, int width, string text, byte attr, bool vertical) {
            if (vertical) {
                Rect r = new Rect(x, y, width, text.Length + 2);
                s.Fill(r, ' ', attr);
                for (int k = 0; k < text.Length; k++) {
                    s.Put(x + 1, y + 1 + k, text[k], attr);
                }
                return r;
            }
            s.Text(x, y, " " + text + " ", attr);
            return new Rect(x, y, text.Length + 2, 1);
        }

        /// <summary>The title without its '~' marks.</summary>
        string Plain {
            get { return Title.Replace("~", ""); }
        }

        /// <summary>Writes the title (hot letter marked when it fits, else shortened) and returns the column after it.</summary>
        int TitleText(Screen s, int x, int y, int width, byte attr) {
            if (width <= 0) {
                return x;
            }
            if (Hot.Length(Title) <= width) {
                return s.HotText(x, y, Title, attr, Color.Attr(App.Theme.MenuHot & 15, attr >> 4));
            }
            string cut = Hot.ShortenName(Plain, width);
            s.Text(x, y, cut, attr);
            return x + cut.Length;
        }

        /// <summary>The hot letter of the title (Alt+letter opens or folds the drawer).</summary>
        public override char HotKey {
            get { return Hot.Letter(Title); }
        }

        /// <summary>The hot letter opens or folds the drawer.</summary>
        public override void Press() {
            Toggle();
        }

        /// <summary>True when a cell is on the strip (folded) or on the title row (open).</summary>
        public bool OnHandle(int x, int y) {
            Rect b = Bounds;
            if (!Open) {
                return b.Contains(x, y);
            }
            return y == b.Y && x >= b.X && x < b.X + b.W;
        }

        /// <summary>A click on the strip or the title row opens or folds; other mouse events go to the content.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press && e.Button == 0 && OnHandle(e.X, e.Y)) {
                Toggle();
                return true;
            }
            if (Open && Content != null && ContentRect.Contains(e.X, e.Y)) {
                return Content.OnMouse(e);
            }
            return false;
        }

        /// <summary>Keys go to the content while it is open.</summary>
        public override bool OnKey(KeyEvent e) {
            if (Open && Content != null) {
                return Content.OnKey(e);
            }
            return false;
        }
    }
}
