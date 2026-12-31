// A calendar: a week, a month or a whole year. The program gives the entries of a day; a day shows their words in their
// colors and a seal in its upper right corner. Weeks start on Monday and carry their ISO 8601 numbers.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace NjTui {

    /// <summary>The span a CalendarView shows.</summary>
    public enum CalendarSpan {
        /// <summary>Seven days side by side with their entries</summary>
        Week,
        /// <summary>The days of a month with the first words of their entries</summary>
        Month,
        /// <summary>Twelve small months; a day with entries is marked</summary>
        Year
    }

    /// <summary>One entry of a day in a CalendarView.</summary>
    public struct CalendarEntry {
        /// <summary>The words ("09:00 Meeting")</summary>
        public string Text;
        /// <summary>Its color 0xRRGGBB (-1: the view's own)</summary>
        public int Color;
        /// <summary>A letter for the day's seal ('\0': none); the day shows the first one</summary>
        public char Seal;
    }

    /// <summary>A week, month or year of days with their entries. Arrows move by days and weeks, Page Up and Down by the span,
    /// Home and End to its ends, Enter or a double click activates a day.</summary>
    public sealed class CalendarView : Control {
        const int SmallMonth = 24;              // columns of a month of the year view: week number and seven days
        const int SmallRows = 8;                // its name, the day names and six weeks
        CalendarSpan _span = CalendarSpan.Month;
        DateTime _day = DateTime.Today;
        int _yearTop;                           // the first row of months the year view shows

        /// <summary>The names of the months, January first.</summary>
        public string[] MonthNames { get; set; } = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };
        /// <summary>The names of the days, Monday first; narrow columns show their first letters.</summary>
        public string[] DayNames { get; set; } = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
        /// <summary>The entries of a day (null: none anywhere).</summary>
        public Func<DateTime, IList<CalendarEntry>> Entries { get; set; }
        /// <summary>Another day is selected.</summary>
        public event Action<DateTime> DayChanged;
        /// <summary>Enter or a double click on a day.</summary>
        public event Action<DateTime> DayActivated;

        /// <summary>A calendar at a position.</summary>
        public CalendarView(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <summary>What is shown.</summary>
        public CalendarSpan Span {
            get { return _span; }
            set { _span = value; }
        }

        /// <summary>The selected day; setting it shows its week, month or year.</summary>
        public DateTime Day {
            get { return _day; }
            set {
                DateTime day = value.Date;
                if (day.Year < 2) {
                    day = new DateTime(2, 1, 1);
                } else if (day.Year > 9998) {
                    day = new DateTime(9998, 12, 31);
                }
                if (day != _day) {
                    _day = day;
                    if (DayChanged != null) {
                        DayChanged(_day);
                    }
                }
            }
        }

        /// <summary>The Monday of a day's week.</summary>
        static DateTime MondayOf(DateTime day) {
            return day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        }

        /// <summary>The title over the days: the month, the year, or the week with its first and last day.</summary>
        public string Title {
            get {
                if (_span == CalendarSpan.Month) {
                    return MonthNames[_day.Month - 1] + " " + _day.Year;
                }
                if (_span == CalendarSpan.Year) {
                    return _day.Year.ToString(CultureInfo.InvariantCulture);
                }
                DateTime first = MondayOf(_day), last = first.AddDays(6);
                return "Week " + ISOWeek.GetWeekOfYear(_day) + ", " + first.Day + " " + MonthNames[first.Month - 1] + " – " + last.Day + " " + MonthNames[last.Month - 1] + " " + last.Year;
            }
        }

        /// <summary>The entries of a day, never null.</summary>
        IList<CalendarEntry> Of(DateTime day) {
            IList<CalendarEntry> l = Entries != null ? Entries(day) : null;
            return l ?? Array.Empty<CalendarEntry>();
        }

        /// <summary>Columns of the months side by side in the year view.</summary>
        int MonthsAcross {
            get { return Math.Clamp((Width + 2) / (SmallMonth + 2), 1, 6); }
        }

        /// <summary>The cell of a day in the week or month view; false when the view does not show the day.</summary>
        bool CellOf(DateTime day, out Rect cell) {
            cell = new Rect(0, 0, 0, 0);
            if (_span == CalendarSpan.Week) {
                int n = (day - MondayOf(_day)).Days;
                if (n < 0 || n > 6) {
                    return false;
                }
                int left = n * Width / 7;
                cell = new Rect(Bounds.X + left, Bounds.Y + 1, (n + 1) * Width / 7 - left, Height - 1);
                return true;
            }
            DateTime first = new DateTime(_day.Year, _day.Month, 1), start = MondayOf(first);
            int at = (day - start).Days;
            if (day.Month != _day.Month || day.Year != _day.Year) {
                return false;
            }
            int weeks = (MondayOf(first.AddMonths(1).AddDays(-1)) - start).Days / 7 + 1;
            int room = Math.Max(weeks, Height - 2), x = (at % 7) * (Width - 3) / 7, y = (at / 7) * room / weeks;
            cell = new Rect(Bounds.X + 3 + x, Bounds.Y + 2 + y, (at % 7 + 1) * (Width - 3) / 7 - x, (at / 7 + 1) * room / weeks - y);
            return true;
        }

        /// <summary>Where a day stands in the year view (its two digits); false when it is scrolled away.</summary>
        bool SmallCell(DateTime day, out int x, out int y) {
            int across = MonthsAcross, month = day.Month - 1;
            DateTime start = MondayOf(new DateTime(day.Year, day.Month, 1));
            int at = (day - start).Days;
            x = Bounds.X + (month % across) * (SmallMonth + 2) + 3 + (at % 7) * 3;
            y = Bounds.Y + 1 + (month / across - _yearTop) * SmallRows + 2 + at / 7;
            return day.Year == _day.Year && y > Bounds.Y && y < Bounds.Y + Height && month / across >= _yearTop;
        }

        /// <summary>The day at a screen position; false where none is.</summary>
        bool DayAt(int column, int row, out DateTime day) {
            day = _day;
            if (_span == CalendarSpan.Year) {
                for (DateTime d = new DateTime(_day.Year, 1, 1); d.Year == _day.Year; d = d.AddDays(1)) {
                    int x, y;
                    if (SmallCell(d, out x, out y) && row == y && column >= x && column < x + 3) {
                        day = d;
                        return true;
                    }
                }
                return false;
            }
            DateTime first = _span == CalendarSpan.Week ? MondayOf(_day) : new DateTime(_day.Year, _day.Month, 1);
            int count = _span == CalendarSpan.Week ? 7 : DateTime.DaysInMonth(_day.Year, _day.Month);
            for (int i = 0; i < count; i++) {
                Rect cell;
                if (CellOf(first.AddDays(i), out cell) && cell.Contains(column, row)) {
                    day = first.AddDays(i);
                    return true;
                }
            }
            return false;
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            s.Fill(Bounds, ' ', t.List);
            string title = Title;
            if (title.Length > Width - 4) {
                title = Hot.Shorten(title, Math.Max(0, Width - 4));
            }
            s.Put(Bounds.X, Bounds.Y, '◄', t.List);
            s.Put(Bounds.X + Width - 1, Bounds.Y, '►', t.List);
            int tx = Bounds.X + Math.Max(1, (Width - title.Length) / 2);
            s.Text(tx, Bounds.Y, title, t.List);
            for (int i = 0; i < title.Length; i++) {
                s.SetStyle(tx + i, Bounds.Y, Screen.StyleBold);
            }
            Rect clip = s.Clip;
            int left = Math.Max(clip.X, Bounds.X), top = Math.Max(clip.Y, Bounds.Y);
            s.Clip = new Rect(left, top, Math.Max(0, Math.Min(clip.X + clip.W, Bounds.X + Width) - left), Math.Max(0, Math.Min(clip.Y + clip.H, Bounds.Y + Height) - top));
            if (_span == CalendarSpan.Year) {
                DrawYear(s, t);
            } else {
                DrawDays(s, t);
            }
            s.Clip = clip;
        }

        /// <summary>The attribute of the selected day.</summary>
        byte Chosen(Theme t) {
            return Focused ? t.ListFocusSel : t.ListIdleSel;
        }

        /// <summary>Draws the week or month view.</summary>
        void DrawDays(Screen s, Theme t) {
            bool week = _span == CalendarSpan.Week;
            DateTime first = week ? MondayOf(_day) : new DateTime(_day.Year, _day.Month, 1);
            int count = week ? 7 : DateTime.DaysInMonth(_day.Year, _day.Month);
            for (int i = 0; i < count; i++) {
                DateTime day = first.AddDays(i);
                Rect cell;
                if (!CellOf(day, out cell)) {
                    continue;
                }
                int weekday = ((int)day.DayOfWeek + 6) % 7, room = cell.W - 1;
                if (!week && (day.Day <= 7 || weekday == 0)) {
                    string name = DayNames[weekday];
                    s.Text(cell.X, Bounds.Y + 1, name.Substring(0, Math.Max(0, Math.Min(name.Length, room))), t.List);
                }
                if (!week && (weekday == 0 || day.Day == 1)) {
                    s.Text(Bounds.X, cell.Y, ISOWeek.GetWeekOfYear(day).ToString(CultureInfo.InvariantCulture).PadLeft(2), t.ListScroll);
                }
                IList<CalendarEntry> entries = Of(day);
                string head = day.Day.ToString(CultureInfo.InvariantCulture);
                if (week) {
                    string name = DayNames[weekday];
                    head = name.Substring(0, Math.Min(name.Length, 3)) + " " + head;
                }
                byte a = day == _day ? Chosen(t) : t.List;
                s.Fill(new Rect(cell.X, cell.Y, room, 1), ' ', a);
                s.Text(cell.X, cell.Y, head.Length > room ? head.Substring(0, Math.Max(0, room)) : head, a);
                if (day == DateTime.Today) {
                    for (int k = 0; k < Math.Min(head.Length, room); k++) {
                        s.SetStyle(cell.X + k, cell.Y, Screen.StyleBold | Screen.StyleUnderline);
                    }
                }
                for (int k = 0; k < entries.Count; k++) {
                    if (entries[k].Seal != '\0') {
                        s.PutSeal(cell.X + room - 1, cell.Y, new Seal(entries[k].Seal, a, false));
                        break;
                    }
                }
                // the week has the height to wrap long entries, a month cuts them
                List<(string Text, int Color)> rows = new List<(string, int)>();
                for (int k = 0; k < entries.Count && room > 0; k++) {
                    string text = entries[k].Text ?? "";
                    while (week && text.Length > room) {
                        int cut = text.LastIndexOf(' ', room);
                        cut = cut <= 0 ? room : cut;
                        rows.Add((text.Substring(0, cut), entries[k].Color));
                        text = text.Substring(cut).TrimStart();
                    }
                    rows.Add((text.Length > room ? text.Substring(0, room - 1) + "…" : text, entries[k].Color));
                }
                int lines = cell.H - 1;
                for (int k = 0; k < rows.Count && k < lines; k++) {
                    bool more = k == lines - 1 && rows.Count > lines;
                    string text = more ? "+" + (rows.Count - k) : rows[k].Text;
                    s.Text(cell.X, cell.Y + 1 + k, text, t.List);
                    for (int c = 0; !more && rows[k].Color >= 0 && c < text.Length; c++) {
                        s.SetFgRgb(cell.X + c, cell.Y + 1 + k, rows[k].Color);
                    }
                }
                if (lines <= 0 && entries.Count > 0 && head.Length + 2 < room) {
                    s.Put(cell.X + head.Length, cell.Y, '•', a);
                }
            }
        }

        /// <summary>Draws the twelve months of the year view, scrolled so that the selected day is in it.</summary>
        void DrawYear(Screen s, Theme t) {
            int across = MonthsAcross, shown = Math.Max(1, (Height - 1) / SmallRows), mine = (_day.Month - 1) / across;
            _yearTop = Math.Clamp(_yearTop, mine - shown + 1, mine);
            _yearTop = Math.Clamp(_yearTop, 0, Math.Max(0, (12 + across - 1) / across - shown));
            for (int m = 0; m < 12; m++) {
                int x = Bounds.X + (m % across) * (SmallMonth + 2), y = Bounds.Y + 1 + (m / across - _yearTop) * SmallRows;
                if (y <= Bounds.Y || y >= Bounds.Y + Height) {
                    continue;
                }
                s.Text(x + 3, y, MonthNames[m], t.List);
                for (int i = 0; i < MonthNames[m].Length; i++) {
                    s.SetStyle(x + 3 + i, y, Screen.StyleBold);
                }
                for (int d = 0; d < 7; d++) {
                    s.Text(x + 3 + d * 3, y + 1, DayNames[d].Substring(0, Math.Min(2, DayNames[d].Length)), t.List);
                }
                DateTime first = new DateTime(_day.Year, m + 1, 1);
                for (DateTime day = first; day.Month == m + 1; day = day.AddDays(1)) {
                    int dx, dy;
                    if (day.Day == 1 || day.DayOfWeek == DayOfWeek.Monday) {
                        int row = y + 2 + (day - MondayOf(first)).Days / 7;
                        s.Text(x, row, ISOWeek.GetWeekOfYear(day).ToString(CultureInfo.InvariantCulture).PadLeft(2), t.ListScroll);
                    }
                    if (!SmallCell(day, out dx, out dy)) {
                        continue;
                    }
                    byte a = day == _day ? Chosen(t) : t.List;
                    s.Text(dx, dy, day.Day.ToString(CultureInfo.InvariantCulture).PadLeft(2), a);
                    if (day == DateTime.Today) {
                        s.SetStyle(dx, dy, Screen.StyleBold | Screen.StyleUnderline);
                        s.SetStyle(dx + 1, dy, Screen.StyleBold | Screen.StyleUnderline);
                    }
                    if (Of(day).Count > 0) {
                        s.Put(dx + 2, dy, s.Ascii ? '*' : '•', t.List);
                    }
                }
            }
        }

        /// <summary>Moves by the span: a week, a month or a year, back with -1.</summary>
        public void Page(int by) {
            if (_span == CalendarSpan.Week) {
                Day = _day.AddDays(7 * by);
            } else if (_span == CalendarSpan.Month) {
                Day = _day.AddMonths(by);
            } else {
                Day = _day.AddYears(by);
            }
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            if (e.Ctrl || e.Alt) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Left: Day = _day.AddDays(-1); return true;
                case KeyCode.Right: Day = _day.AddDays(1); return true;
                case KeyCode.Up: Day = _day.AddDays(-7); return true;
                case KeyCode.Down: Day = _day.AddDays(7); return true;
                case KeyCode.PgUp: Page(-1); return true;
                case KeyCode.PgDn: Page(1); return true;
                case KeyCode.Home:
                    Day = _span == CalendarSpan.Week ? MondayOf(_day) : _span == CalendarSpan.Month ? new DateTime(_day.Year, _day.Month, 1) : new DateTime(_day.Year, 1, 1);
                    return true;
                case KeyCode.End:
                    Day = _span == CalendarSpan.Week ? MondayOf(_day).AddDays(6)
                        : _span == CalendarSpan.Month ? new DateTime(_day.Year, _day.Month, DateTime.DaysInMonth(_day.Year, _day.Month)) : new DateTime(_day.Year, 12, 31);
                    return true;
                case KeyCode.Enter:
                    if (DayActivated == null) {
                        return false;
                    }
                    DayActivated(_day);
                    return true;
            }
            return false;
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                Page(e.Mouse == MouseKind.WheelUp ? -1 : 1);
                return true;
            }
            if (e.Mouse != MouseKind.Press || e.Button != 0 || !Bounds.Contains(e.X, e.Y)) {
                return false;
            }
            if (e.Y == Bounds.Y && (e.X == Bounds.X || e.X == Bounds.X + Width - 1)) {
                Page(e.X == Bounds.X ? -1 : 1);
                return true;
            }
            DateTime day;
            if (DayAt(e.X, e.Y, out day)) {
                Day = day;
                if (e.Clicks >= 2 && DayActivated != null) {
                    DayActivated(day);
                }
            }
            return true;
        }
    }
}
