// The hex editor under random typing: bytes, cursor, selection and the steps to take back are predicted.
using System;
using System.Collections.Generic;
using System.Text;
using NjTui;

namespace TuiDemo {

    /// <summary>A hex editor: typing digits and characters, moving, selecting, inserting, deleting, undo and redo.</summary>
    sealed class HexSubject : Subject {
        /// <summary>The bytes and the cursor before a change.</summary>
        sealed class State {
            public byte[] Data;
            public int Pos;         // where the change was made
        }

        HexBox _hex;
        List<byte> _data = new List<byte>();
        int _pos, _anchor = -1;
        bool _low, _text;
        readonly List<State> _undo = new List<State>(), _redo = new List<State>();
        readonly Random _make;

        public HexSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "hex editor"; } }

        public override void Build(UiApp app, Dialog d) {
            _hex = new HexBox(1, 1, 74, 16);
            for (int i = _make.Next(80); i > 0; i--) {
                _data.Add((byte)_make.Next(256));
            }
            _hex.SetData(_data.ToArray(), null, "utf-8");
            d.Add(_hex);
            d.FocusOn(_hex);
        }

        /// <summary>Keeps the state for undo before a change at p.</summary>
        void Keep(int p) {
            State s = new State();
            s.Data = _data.ToArray();
            s.Pos = p;
            _undo.Add(s);
            _redo.Clear();
        }

        /// <summary>The cursor to a byte: clamped, on the high digit.</summary>
        void To(int p) {
            _pos = Math.Max(0, Math.Min(_data.Count, p));
            _low = false;
        }

        /// <summary>Removes the selected bytes and puts the cursor where they were.</summary>
        bool Cut() {
            if (_anchor < 0 || _data.Count == 0) {
                return false;
            }
            int from = Math.Min(_anchor, _pos), to = Math.Min(_data.Count, Math.Max(_anchor, _pos) + 1);
            if (to > from) {
                Keep(from);
                _data.RemoveRange(from, to - from);
            }
            _anchor = -1;
            To(from);
            return true;
        }

        /// <summary>The byte at the cursor gets a value (at the end: it is appended).</summary>
        void Set(int value) {
            Keep(_pos);
            if (_pos < _data.Count) {
                _data[_pos] = (byte)value;
            } else {
                _data.Add((byte)value);
            }
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(100), per = _hex.PerRow;
            if (pick < 30) {
                char c = "0123456789abcdefABCDEFxyzq "[r.Next(27)];
                what = "type " + c;
                if (_text) {
                    _anchor = -1;
                    Set(c);
                    To(_pos + 1);
                } else if (Uri.IsHexDigit(c)) {
                    _anchor = -1;
                    int d = Convert.ToInt32(c.ToString(), 16), old = _pos < _data.Count ? _data[_pos] : 0;
                    Set(_low ? (old & 0xF0) | d : (d << 4) | (old & 0x0F));
                    if (_low) {
                        To(_pos + 1);
                    } else {
                        _low = true;
                    }
                }
                return c.ToString();
            }
            if (pick < 55) {
                int k = r.Next(6);
                bool shift = r.Next(3) == 0;
                string[] names = { "Up", "Down", "Left", "Right", "Home", "End" };
                string[] plain = { "\x1b[A", "\x1b[B", "\x1b[D", "\x1b[C", "\x1b[H", "\x1b[F" };
                string[] shifted = { "\x1b[1;2A", "\x1b[1;2B", "\x1b[1;2D", "\x1b[1;2C", "\x1b[1;2H", "\x1b[1;2F" };
                what = (shift ? "Shift+" : "") + names[k];
                if (shift) {
                    if (_anchor < 0) {
                        _anchor = Math.Min(_pos, Math.Max(0, _data.Count - 1));
                    }
                } else {
                    _anchor = -1;
                }
                int start = _pos - _pos % per;
                if (k == 0) {
                    To(_pos - per);
                } else if (k == 1) {
                    To(shift || _pos + per <= _data.Count ? _pos + per : _pos);
                } else if (k == 2) {
                    if (!shift && !_text && _low) {
                        _low = false;
                    } else {
                        To(_pos - 1);
                    }
                } else if (k == 3) {
                    if (!shift && !_text && !_low && _pos < _data.Count) {
                        _low = true;
                    } else {
                        To(_pos + 1);
                    }
                } else if (k == 4) {
                    To(start);
                } else {
                    To(Math.Min(_data.Count, start + per - 1));
                }
                if (shift && _pos >= _data.Count && _data.Count > 0) {
                    _pos = _data.Count - 1;     // a selection ends on the last byte
                }
                return shift ? shifted[k] : plain[k];
            }
            if (pick < 60) {
                what = "Tab";
                _text = !_text;
                _low = false;
                _anchor = -1;
                return "\t";
            }
            if (pick < 68) {
                what = "Ins";
                _anchor = -1;
                Keep(_pos);
                _data.Insert(_pos, 0);
                _low = false;
                return "\x1b[2~";
            }
            if (pick < 76) {
                what = "Del";
                if (!Cut() && _pos < _data.Count) {
                    Keep(_pos);
                    _data.RemoveAt(_pos);
                }
                return "\x1b[3~";
            }
            if (pick < 82) {
                what = "Backspace";
                if (!Cut() && _pos > 0) {
                    To(_pos - 1);
                    Keep(_pos);
                    _data.RemoveAt(_pos);
                }
                return "\x7f";
            }
            if (pick < 84) {
                what = "Ctrl+A";
                if (_data.Count > 0) {
                    _anchor = 0;
                    To(_data.Count - 1);
                }
                return "\x01";
            }
            bool back = pick < 94;
            what = back ? "Ctrl+Z" : "Ctrl+Y";
            List<State> from = back ? _undo : _redo, into = back ? _redo : _undo;
            if (from.Count > 0) {
                State s = from[from.Count - 1];
                from.RemoveAt(from.Count - 1);
                State now = new State();
                now.Data = _data.ToArray();
                now.Pos = s.Pos;
                into.Add(now);
                _data = new List<byte>(s.Data);
                _anchor = -1;
                To(s.Pos);
            }
            return back ? "\x1a" : "\x19";
        }

        public override string Check() {
            if (_hex.Data.Count != _data.Count) {
                return "length: expected " + _data.Count + ", holds " + _hex.Data.Count;
            }
            for (int i = 0; i < _data.Count; i++) {
                if (_hex.Data[i] != _data[i]) {
                    return "byte: " + i + " expected " + _data[i].ToString("x2") + ", holds " + _hex.Data[i].ToString("x2");
                }
            }
            if (_hex.Pos != _pos || _hex.InText != _text || !_text && _hex.Low != _low) {
                return "cursor: expected " + _pos + (_low ? " low" : "") + (_text ? " text" : "") + ", is " + _hex.Pos + (_hex.Low ? " low" : "") + (_hex.InText ? " text" : "");
            }
            if (_hex.HasSelection != (_anchor >= 0 && _data.Count > 0) || _hex.HasSelection && _hex.SelAnchor != _anchor) {
                return "selection: expected anchor " + _anchor + ", is " + _hex.SelAnchor;
            }
            return null;
        }
    }
}
