// The reduced view of the whole text in place of the vertical scroll bar (EditorOptions.Overview): the lines in the colors
// of the highlighting, the part in view shaded; a click or a drag scrolls there. A Sixel picture where the screen shows
// pictures (a pixel a character, three rows a line), else block characters (four lines and eight characters a cell).
using System;
using System.Collections.Generic;

namespace NjTui {

    public sealed partial class EditorBox {
        const int OverviewColumns = 12;
        const int OverviewRoom = 40;            // narrower editors keep the whole width for the text
        const int LineRows = 3;                 // pixel rows of a line in the Sixel picture, the lowest one stays blank
        int _mapFirst;                          // the first line of the overview
        double _mapPer = 4;                     // lines a cell row of it stands for
        (string Data, long Key) _mapPicture;
        int _mapLook;
        static long _mapKeys = 1L << 41;
        int _mapGrabRow, _mapGrabTop;           // where a drag in the overview began

        /// <summary>Columns the overview takes at the right of the text (0: off or no room).</summary>
        int OverviewWidth {
            get { return Options.Overview && Inner.W >= OverviewRoom ? OverviewColumns : 0; }
        }

        /// <summary>A press in the overview: the line under the mouse comes to the middle of the view and a drag begins.</summary>
        void OverviewPress(int row) {
            Rect r = TextArea;
            int line = _mapFirst + (int)((Math.Clamp(row, 0, Math.Max(0, r.H - 1)) + 0.5) * _mapPer);
            ScrollTo(Math.Min(line, Lines.Count - 1) - r.H / 2);
            _mapGrabRow = row;
            _mapGrabTop = TopL;
        }

        /// <summary>A drag in the overview moves the view like the thumb of a scroll bar: the whole text within its height.</summary>
        void OverviewDrag(int row) {
            int h = Math.Max(1, TextArea.H);
            double step = _mapPer;                                          // the text fits: a row is a row of the overview
            if (Lines.Count > h * _mapPer) {
                step = (Lines.Count - h) / Math.Max(1, h - h / _mapPer);    // longer: the shaded part crosses the height
            }
            int top = _mapGrabTop + (int)Math.Round((row - _mapGrabRow) * step);
            ScrollTo(Math.Min(top, Lines.Count - h));
        }

        /// <summary>Puts a line at the top of the view.</summary>
        void ScrollTo(int line) {
            TopL = Math.Max(0, Math.Min(Lines.Count - 1, line));
            TopSub = 0;
        }

        /// <summary>Draws the overview right of the text area.</summary>
        void DrawOverview(Screen s, Theme t) {
            Rect r = TextArea;
            Rect at = new Rect(r.X + r.W, r.Y, OverviewWidth, r.H);
            if (at.W == 0 || at.H == 0) {
                return;
            }
            int cw = Math.Max(1, s.CellPixelW), ch = Math.Max(1, s.CellPixelH);
            // a picture on the screen's last row would scroll it; one cut by the clip would not stay inside
            bool pixels = s.HasSixel && s.GraphicsAllowed && s.Color256 && s.Rgb != null && s.Rgb.Length >= 16 && at.Y + at.H < s.Height
                && at.X >= s.Clip.X && at.Y >= s.Clip.Y && at.X + at.W <= s.Clip.X + s.Clip.W && at.Y + at.H <= s.Clip.Y + s.Clip.H
                && (s.Uses(SixelUse.Pictures) || s.Resolve(SixelUse.Pictures) == PixelRaster.Sixel);
            _mapPer = pixels ? (double)ch / LineRows : 4;
            int shown = (int)(at.H * _mapPer), across = pixels ? at.W * cw : at.W * 8;
            // a longer text moves through the overview as the view moves through the text
            int hidden = Math.Max(0, Lines.Count - shown);
            _mapFirst = hidden == 0 ? 0 : (int)Math.Round((double)hidden * Math.Min(TopL, Math.Max(1, Lines.Count - r.H)) / Math.Max(1, Lines.Count - r.H));
            int count = Math.Max(0, Math.Min(shown, Lines.Count - _mapFirst));
            // the characters and their colors; a block comment that began above the overview is not seen
            byte[][] attrs = new byte[count][];
            LanguageService svc = Service;
            int state = svc.StartState(this);
            for (int i = 0; i < count; i++) {
                string text = Lines[_mapFirst + i];
                attrs[i] = new byte[Math.Max(1, text.Length)];
                Array.Fill(attrs[i], t.EditText);
                if (Options.Highlight && svc.Colors && text.Length > 0 && text.Length < 4000) {
                    svc.Paint(text, attrs[i], t, ref state);
                }
            }
            if (pixels) {
                OverviewPicture(s, t, at, attrs, across, cw, ch);
            } else {
                OverviewBlocks(s, t, at, attrs);
            }
        }

        /// <summary>The character of an overview line at a column (tabs as blanks up to their stop) and its attribute.</summary>
        void OverviewLine(int line, byte[] attrs, char[] chars, byte[] colors) {
            string text = Lines[line];
            Array.Fill(chars, ' ');
            int col = 0;
            for (int i = 0; i < text.Length && col < chars.Length; i++) {
                if (text[i] == '\t') {
                    col = (col / Options.TabSize + 1) * Options.TabSize;
                    continue;
                }
                chars[col] = text[i];
                colors[col] = attrs[i];
                col++;
            }
        }

        /// <summary>The background of an overview row: shaded where the view is.</summary>
        int OverviewBack(Screen s, Theme t, double line) {
            int back = s.Rgb[(t.EditText >> 4) & 15];
            if (line < TopL || line >= TopL + TextArea.H) {
                return back;
            }
            int fore = s.Rgb[t.EditText & 15], mixed = 0;
            for (int shift = 0; shift <= 16; shift += 8) {
                mixed |= (((back >> shift) & 255) * 4 + ((fore >> shift) & 255)) / 5 << shift;
            }
            return mixed;
        }

        /// <summary>The overview in block characters.</summary>
        void OverviewBlocks(Screen s, Theme t, Rect at, byte[][] attrs) {
            int width = at.W * 8;
            char[][] chars = new char[attrs.Length][];
            byte[][] colors = new byte[attrs.Length][];
            for (int i = 0; i < attrs.Length; i++) {
                chars[i] = new char[width];
                colors[i] = new byte[width];
                OverviewLine(_mapFirst + i, attrs[i], chars[i], colors[i]);
            }
            for (int y = 0; y < at.H; y++) {
                int first = y * 4;
                double middle = _mapFirst + first + 2;
                bool seen = middle >= TopL && middle < TopL + at.H;
                for (int x = 0; x < at.W; x++) {
                    int bits = 0, ink = -1;
                    for (int quarter = 0; quarter < 4; quarter++) {
                        for (int line = first + (quarter >> 1) * 2; line < first + (quarter >> 1) * 2 + 2 && line < attrs.Length; line++) {
                            for (int c = x * 8 + (quarter & 1) * 4; c < x * 8 + (quarter & 1) * 4 + 4; c++) {
                                if (chars[line][c] != ' ') {
                                    bits |= 1 << quarter;
                                    ink = colors[line][c];
                                }
                            }
                        }
                    }
                    int glyph = s.Ascii ? (bits == 0 ? ' ' : '#') : " ▘▝▀▖▌▞▛▗▚▐▜▄▙▟█"[bits];
                    if (s.Color256 && s.Rgb != null) {
                        s.PutRgb(at.X + x, at.Y + y, glyph, s.Rgb[(ink < 0 ? t.EditText : ink) & 15], OverviewBack(s, t, middle), t.EditText);
                    } else {
                        s.Put(at.X + x, at.Y + y, glyph, seen ? t.EditSel : t.EditText);
                    }
                }
            }
        }

        /// <summary>The overview as a Sixel picture.</summary>
        void OverviewPicture(Screen s, Theme t, Rect at, byte[][] attrs, int width, int cw, int ch) {
            int pw = at.W * cw, ph = at.H * ch;
            char[] chars = new char[width];
            byte[] colors = new byte[width];
            HashCode content = new HashCode();
            content.Add(TopL - _mapFirst);
            content.Add(pw * 4096 + ph);
            content.Add(s.Rgb[t.EditText & 15] * 31 + s.Rgb[(t.EditText >> 4) & 15]);
            for (int i = 0; i < attrs.Length; i++) {
                content.Add(Lines[_mapFirst + i]);
                for (int k = 0; k < attrs[i].Length; k++) {
                    content.Add(attrs[i][k]);
                }
            }
            int look = content.ToHashCode();
            if (look != _mapLook || _mapPicture.Data == null) {
                int[] px = new int[pw * ph];
                for (int y = 0; y < ph; y++) {
                    int back = OverviewBack(s, t, _mapFirst + (double)y / LineRows);
                    Array.Fill(px, back, y * pw, pw);
                }
                for (int i = 0; i < attrs.Length; i++) {
                    OverviewLine(_mapFirst + i, attrs[i], chars, colors);
                    for (int x = 0; x < width && x < pw; x++) {
                        if (chars[x] == ' ') {
                            continue;
                        }
                        for (int row = i * LineRows; row < i * LineRows + LineRows - 1 && row < ph; row++) {
                            px[row * pw + x] = s.Rgb[colors[x] & 15];
                        }
                    }
                }
                _mapPicture = (SixelCodec.Encode(px, pw, ph), ++_mapKeys);
                _mapLook = look;
            }
            s.Fill(at, ' ', t.EditText);
            s.Spend(SixelUse.Pictures, _mapPicture.Data.Length);
            s.AddGraphic(at.X, at.Y, at.W, at.H, _mapPicture.Data, _mapPicture.Key);
        }
    }
}
