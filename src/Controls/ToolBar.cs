// Tool bar and status bar controls (Windows TOOLBARCLASSNAME and STATUSCLASSNAME): a row of glyph buttons that run
// commands, groups parted by a thin line, whole groups from the end giving way when the row is too narrow; and a
// status row with clickable key items ("~F1~ Help": the key as a coloured block or a hot letter), or a text in their
// place (a hint, a message), and segments at the right end (facts, a hint) that may run a command. Both work in a
// dialog (Owner), alone in a window (Host) and as the program's own menu-bar tool bar and footer (UiApp).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A row of tool buttons.</summary>
    public sealed class ToolBar : Control {
        /// <summary>The buttons, left to right.</summary>
        public List<ToolButton> Buttons { get; set; } = new List<ToolButton>();
        /// <summary>the buttons stand at the right end of the row (the menu bar)</summary>
        public bool AlignRight { get; set; }
        /// <summary>columns kept free before the buttons when aligned right</summary>
        public int Gap { get; set; }
        /// <summary>0: the theme's menu colours</summary>
        public byte Attr { get; set; }
        /// <summary>a button whose Checked is true (0: the theme's selection colours)</summary>
        public byte CheckedAttr { get; set; }
        /// <summary>blank columns between two buttons</summary>
        public int Spacing { get; set; }

        /// <summary>Tool bar at a position with a width (one row).</summary>
        public ToolBar(int x, int y, int w) {
            Left = x;
            Top = y;
            Width = w;
            Height = 1;
            Focusable = false;
        }

        /// <summary>Columns all buttons need (0 without buttons).</summary>
        public int Needed() {
            return Needed(Buttons.Count);
        }

        /// <summary>Columns the first count buttons need.</summary>
        int Needed(int count) {
            if (count == 0) {
                return 0;
            }
            int need = 1;
            for (int i = 0; i < count; i++) {
                need += Buttons[i].Text.Length + 1 + (Buttons[i].Group && i > 0 ? 2 : 0) + (i > 0 ? Spacing : 0);
            }
            return need;
        }

        /// <summary>Draws as many whole groups as fit; a button that is not available is gray, the one under the pointer lit.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            byte attr = Attr != 0 ? Attr : t.Menu;
            for (int i = 0; i < Buttons.Count; i++) {
                Buttons[i].X = -1;
            }
            int count = Buttons.Count;
            while (count > 0 && Gap + Needed(count) > Width) {
                int k = count - 1;
                while (k > 0 && !Buttons[k].Group) {
                    k--;
                }
                count = k;
            }
            if (count == 0) {
                return;
            }
            int x = AlignRight ? Bounds.X + Width - Needed(count) : Bounds.X;
            for (int i = 0; i < count; i++) {
                ToolButton b = Buttons[i];
                if (i > 0) {
                    x += Spacing;
                }
                if (b.Group && i > 0) {
                    s.Put(x + 1, Bounds.Y, s.Ascii ? '|' : '│', attr);
                    x += 2;
                }
                bool on = b.Enabled == null || b.Enabled();
                bool hover = App.PointerY == Bounds.Y && App.PointerX >= x && App.PointerX < x + b.Text.Length + 1 && on;
                bool check = b.Checked != null && b.Checked();
                byte a = hover ? t.Hover : check ? (CheckedAttr != 0 ? CheckedAttr : t.ToolSel) : attr;
                b.X = x;
                b.W = b.Text.Length + 1;
                s.Text(x, Bounds.Y, " " + b.Text, a);
                if (b.Text.Length == 1) {
                    s.Picture(x, Bounds.Y, b.W, b.Picture ?? IconPicture.Of(b.Text[0]));
                }
                if (!on) {
                    for (int k = 0; k < b.W; k++) {
                        s.SetFgRgb(x + k, Bounds.Y, t.DisabledRgb >= 0 ? t.DisabledRgb : 0x808080);
                    }
                }
                x += b.W;
            }
        }

        /// <summary>The button at a screen column of the row, or null.</summary>
        public ToolButton At(int x) {
            for (int i = 0; i < Buttons.Count; i++) {
                if (Buttons[i].X >= 0 && x >= Buttons[i].X && x < Buttons[i].X + Buttons[i].W) {
                    return Buttons[i];
                }
            }
            return null;
        }

        /// <summary>The status line text for the button at a column ("" for none): its hint and key.</summary>
        public string HintAt(int x) {
            ToolButton b = At(x);
            return b != null ? b.Hint + (b.Key.Length > 0 ? " (" + b.Key + ")" : "") : "";
        }

        /// <summary>Runs a button when it is available: its Action, else its command.</summary>
        public void Run(ToolButton b) {
            if (b == null || (b.Enabled != null && !b.Enabled())) {
                return;
            }
            if (b.Action != null) {
                b.Action();
            } else if (b.Command != null) {
                App.Execute(b.Command);
            }
        }

        /// <summary>A click on a button runs it.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press && e.Button == 0 && e.Y == Bounds.Y) {
                ToolButton b = At(e.X);
                if (b != null) {
                    Run(b);
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>A segment at the right end of a status bar.</summary>
    public sealed class StatusSegment {
        /// <summary>The text of the segment.</summary>
        public string Text { get; set; }
        /// <summary>The colors of the segment.</summary>
        public byte Attr { get; set; }
        /// <summary>a click runs it (null: none)</summary>
        public string Command { get; set; }
        /// <summary>a long text is cut with "…" instead of dropped</summary>
        public bool CutLong { get; set; }
        /// <summary>left out first when the bar is too narrow (the leftmost optional one first)</summary>
        public bool Optional { get; set; }
        internal bool Hidden;           // left out in the last drawing
        /// <summary>columns as last drawn</summary>
        public int X0 { get; set; } = -1;
        /// <summary>columns as last drawn</summary>
        public int X1 { get; set; } = -1;

        /// <summary>Segment with its text and colour.</summary>
        public StatusSegment(string text, byte attr) {
            Text = text ?? "";
            Attr = attr;
        }
    }

    /// <summary>A status row: key items, or a text in their place, and segments at the right end.</summary>
    public sealed class StatusBar : Control {
        /// <summary>The key items ("~F1~ Help").</summary>
        public List<StatusItem> Items { get; set; } = new List<StatusItem>();
        /// <summary>from the right edge leftwards</summary>
        public List<StatusSegment> Segments { get; set; } = new List<StatusSegment>();
        /// <summary>its colour (0: the hot colour of the bar)</summary>
        public byte TextAttr { get; set; }
        /// <summary>keys as coloured blocks (modern) or as hot letters (classic)</summary>
        public bool Blocks { get; set; } = true;
        /// <summary>segments get a blank on both sides and one column between them</summary>
        public bool Padded { get; set; } = true;
        /// <summary>a click on an item (null: the item's command runs)</summary>
        public Action<StatusItem> ItemClicked { get; set; }

        /// <summary>Status bar at a position with a width (one row).</summary>
        public StatusBar(int x, int y, int w) {
            Left = x;
            Top = y;
            Width = w;
            Height = 1;
            Focusable = false;
        }

        /// <summary>optional segments give way so that this many keys stay visible</summary>
        public int KeepKeys { get; set; }

        /// <summary>Columns one item takes, with the space after it.</summary>
        public int Step(StatusItem it) {
            return Hot.Length(it.Text) + (Blocks ? 3 : 2);
        }

        /// <summary>The bar's colour and its hot colour.</summary>
        byte BarAttr(Theme t) {
            return Blocks ? t.StatusBar : t.Status;
        }

        /// <summary>Columns the segments take when joined by two blanks (how much room the items leave).</summary>
        public int SegmentsLength() {
            int n = 0;
            int len = 0;
            for (int i = 0; i < Segments.Count; i++) {
                if (Segments[i].Text.Length > 0 && !Segments[i].Hidden) {
                    len += Segments[i].Text.Length + (Padded ? 2 : 0);
                    n++;
                }
            }
            return n > 0 ? len + (Padded ? 1 : 2) * (n - 1) : 0;
        }

        /// <summary>Leaves out optional segments, the leftmost first, until all segments fit into the bar.</summary>
        void FitSegments() {
            for (int i = 0; i < Segments.Count; i++) {
                Segments[i].Hidden = false;
            }
            int keys = 0;
            for (int i = 0; i < Items.Count && i < KeepKeys && Text.Length == 0; i++) {
                keys += Step(Items[i]);
            }
            for (int i = Segments.Count - 1; i >= 0 && SegmentsLength() > Width - 2 - keys; i--) {
                if (Segments[i].Optional) {
                    Segments[i].Hidden = true;
                }
            }
        }

        /// <summary>Draws the items (or the text) and the segments.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            byte bar = BarAttr(t);
            int y = Bounds.Y;
            s.Fill(new Rect(Bounds.X, y, Width, 1), ' ', bar);
            FitSegments();
            int right = SegmentsLength();
            if (Text.Length > 0) {
                string txt = Text;
                if (right > 0 && txt.Length >= Width - right - 3) {
                    txt = txt.Substring(0, Math.Min(txt.Length, Math.Max(0, Width - 2)));
                }
                s.Text(Bounds.X + 1, y, txt, TextAttr != 0 ? TextAttr : (Blocks ? t.StatusBarHot : t.StatusHot));
            } else {
                int x = Bounds.X + 1;
                for (int i = 0; i < Items.Count; i++) {
                    if (right > 0 && x + Step(Items[i]) >= Bounds.X + Width - right - 2) {
                        break;
                    }
                    if (Blocks) {
                        DrawKeyItem(s, t, x, y, Items[i].Text);
                    } else {
                        s.HotText(x, y, Items[i].Text, bar, t.StatusHot);
                    }
                    Items[i].X0 = x;
                    x += Step(Items[i]);
                }
            }
            DrawSegments(s);
        }

        /// <summary>One item: the key as a coloured block, then its label.</summary>
        void DrawKeyItem(Screen s, Theme t, int x, int y, string text) {
            int a = text.IndexOf('~');
            int b = a >= 0 ? text.IndexOf('~', a + 1) : -1;
            if (a < 0 || b < 0) {
                s.Text(x, y, Hot.Plain(text), t.StatusBar);
                return;
            }
            string key = text.Substring(a + 1, b - a - 1);
            string label = (text.Substring(0, a) + text.Substring(b + 1)).Trim();
            s.Text(x, y, " " + key + " ", t.TabActive);
            s.Text(x + key.Length + 2, y, " " + label, t.StatusBar);
        }

        /// <summary>The segments from the right edge leftwards; those that do not fit are left out.</summary>
        void DrawSegments(Screen s) {
            int x = Bounds.X + Width - 1;
            for (int i = 0; i < Segments.Count; i++) {
                StatusSegment g = Segments[i];
                g.X0 = -1;
                g.X1 = -1;
                if (g.Text.Length == 0 || g.Hidden) {
                    continue;
                }
                string txt = Padded ? " " + g.Text + " " : g.Text;
                if (g.CutLong && x - txt.Length < Bounds.X + 1 && x - Bounds.X > 12) {
                    txt = txt.Substring(0, x - Bounds.X - 3) + "… ";
                }
                x -= txt.Length;
                if (x < Bounds.X + 1) {
                    return;
                }
                s.Text(x, Bounds.Y, txt, g.Attr);
                g.X0 = x;
                g.X1 = x + txt.Length;
                if (Padded) {
                    x--;
                }
            }
        }

        /// <summary>The item at a screen column, or null (as last drawn; with a text in their place: none).</summary>
        public StatusItem ItemAt(int x) {
            int at = Bounds.X + 1;
            for (int i = 0; i < Items.Count; i++) {
                if (x >= at && x < at + Step(Items[i]) - 1) {
                    return Items[i];
                }
                at += Step(Items[i]);
            }
            return null;
        }

        /// <summary>The segment at a screen column, or null.</summary>
        public StatusSegment SegmentAt(int x) {
            for (int i = 0; i < Segments.Count; i++) {
                if (Segments[i].X0 >= 0 && x >= Segments[i].X0 && x < Segments[i].X1) {
                    return Segments[i];
                }
            }
            return null;
        }

        /// <summary>A click on an item runs it (Click, else its command); a click on a segment runs the segment's command.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse != MouseKind.Press || e.Button != 0 || e.Y != Bounds.Y) {
                return false;
            }
            StatusSegment g = SegmentAt(e.X);
            if (g != null) {
                if (g.Command != null) {
                    App.Execute(g.Command);
                }
                return true;
            }
            StatusItem it = ItemAt(e.X);
            if (it == null) {
                return false;
            }
            if (ItemClicked != null) {
                ItemClicked(it);
            } else if (it.Command != null) {
                App.Execute(it.Command);
            }
            return true;
        }
    }
}
