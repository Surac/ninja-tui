// Tooltips: when the mouse pointer rests on something that has a hint (a tool button, a tab, a footer key, a
// side bar entry: whatever fills UiApp.Hover), a small box with that text appears next to the pointer after
// TooltipDelayMs, besides the hint in the status line. A key, a click or a move to something else hides it.
// UiApp.Tooltips switches them off. Long hints (and all with UiApp.TooltipBalloon) appear as balloon help: a framed,
// word-wrapped box at the bottom right above the status bar.
using System;

namespace NjTui {

    public partial class UiApp {
        /// <summary>Show a tooltip at the pointer for hover hints</summary>
        public bool Tooltips { get; set; } = true;
        /// <summary>Always show tooltips as a balloon at the bottom right (else only long ones)</summary>
        public bool TooltipBalloon { get; set; } = true;
        /// <summary>Hints at least this long go into the balloon</summary>
        public const int BalloonFrom = 48;
        /// <summary>How long the pointer rests before it appears</summary>
        public int TooltipDelayMs { get; set; } = 700;
        string _tipFor = "";                // the hover text the timer waits for
        long _tipAt;                        // when it appears (Environment.TickCount64)
        bool _tipShown;
        bool _tipTimer;

        /// <summary>The pointer moved: a new hover text starts the wait for its tooltip, nothing hides it.</summary>
        void TooltipMoved() {
            if (Hover == _tipFor && Hover.Length > 0) {
                return;
            }
            _tipFor = Hover;
            _tipShown = false;
            if (!Tooltips || Hover.Length == 0) {
                return;
            }
            _tipAt = Environment.TickCount64 + TooltipDelayMs;
            if (!_tipTimer) {
                _tipTimer = true;
                Animate(TooltipTick);
            }
        }

        /// <summary>Hides the tooltip (a key or a click).</summary>
        void TooltipHide() {
            _tipShown = false;
            _tipFor = "";
        }

        /// <summary>Timer: shows the tooltip once the pointer rested long enough; ends when there is nothing to wait for.</summary>
        bool TooltipTick() {
            if (_tipFor.Length == 0 || _tipFor != Hover) {
                _tipTimer = false;
                return false;
            }
            if (Environment.TickCount64 >= _tipAt) {
                _tipShown = true;
                _tipTimer = false;
                return false;
            }
            return true;
        }

        /// <summary>Draws the tooltip below the pointer (above it on the last rows), kept on the screen.</summary>
        void DrawTooltip(Screen s) {
            if (!_tipShown || !Tooltips || Hover.Length == 0 || Hover != _tipFor || PointerX < 0 || PointerY < 0) {
                return;
            }
            if (TooltipBalloon || Hover.Length >= BalloonFrom || Hover.Length + 2 > s.Width) {
                DrawBalloon(s, Hover);
                return;
            }
            string text = " " + Hover + " ";
            if (text.Length > s.Width) {
                text = text.Substring(0, Math.Max(0, s.Width - 2)) + (s.Ascii ? "~ " : "… ");
            }
            int y = PointerY + 1;
            if (y >= s.Height - 1) {
                y = PointerY - 1;
            }
            int x = Math.Max(0, Math.Min(PointerX, s.Width - text.Length));
            if (y < 0) {
                return;
            }
            s.Text(x, y, text, Theme.TabActive);
        }

        /// <summary>
        /// Balloon help: the hint word-wrapped in a framed box at the bottom right, above the status bar (at most 40
        /// columns wide and 8 lines; more is cut with "…").
        /// </summary>
        void DrawBalloon(Screen s, string hint) {
            int width = Math.Max(10, Math.Min(40, s.Width - 4));
            System.Collections.Generic.List<string> lines = new System.Collections.Generic.List<string>();
            string rest = hint.Trim();
            while (rest.Length > 0 && lines.Count < 8) {
                if (rest.Length <= width) {
                    lines.Add(rest);
                    rest = "";
                    break;
                }
                int cut = rest.LastIndexOf(' ', width);
                if (cut <= 0) {
                    cut = width;
                }
                lines.Add(rest.Substring(0, cut).TrimEnd());
                rest = rest.Substring(cut).TrimStart();
            }
            if (rest.Length > 0 && lines.Count > 0) {
                string last = lines[lines.Count - 1];
                lines[lines.Count - 1] = (last.Length >= width ? last.Substring(0, width - 1) : last) + (s.Ascii ? "~" : "…");
            }
            int inner = 0;
            for (int i = 0; i < lines.Count; i++) {
                inner = Math.Max(inner, lines[i].Length);
            }
            int w = inner + 4;
            int h = lines.Count + 2;
            int x = Math.Max(0, s.Width - w - 1);
            int y = Math.Max(1, s.Height - 1 - h);          // the status bar stays visible
            Rect r = new Rect(x, y, w, h);
            s.Fill(r, ' ', Theme.TabActive);
            s.Frame(r, Theme.TabActive, false);
            if (!s.Ascii) {
                s.Put(r.X, r.Y, '╭', Theme.TabActive);
                s.Put(r.X + r.W - 1, r.Y, '╮', Theme.TabActive);
                s.Put(r.X, r.Y + r.H - 1, '╰', Theme.TabActive);
                s.Put(r.X + r.W - 1, r.Y + r.H - 1, '╯', Theme.TabActive);
                s.Put(r.X + 1, r.Y, 'ⓘ', Theme.TabActive);
            }
            for (int i = 0; i < lines.Count; i++) {
                s.Text(x + 2, y + 1 + i, lines[i], Theme.TabActive);
            }
        }
    }
}
