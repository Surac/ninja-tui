// tui-demo --fuzz-model, Find in the hex view through its dialog: a plain search over the bytes says where the cursor
// and the selection have to land, forward and backward, from the cursor or over the whole text.
using System;
using System.Collections.Generic;
using System.Text;
using NjTui;

namespace TuiDemo {

    /// <summary>Random searches for bytes and texts in a short random file.</summary>
    sealed class HexFindSubject : Subject {
        static bool _sensitive;             // the dialog keeps its options for the whole program
        readonly Random _make;
        UiApp _app;
        HexBox _box;
        byte[] _data;
        byte[] _pattern;
        bool _quoted, _back, _entire, _messageOpen, _walked;
        int _pos, _anchor = -1;

        /// <summary>The file comes from the random source.</summary>
        public HexFindSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "hex find"; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
            _data = new byte[1 + _make.Next(120)];
            for (int i = 0; i < _data.Length; i++) {
                _data[i] = (byte)"aAbB.c\0"[_make.Next(7)];
            }
            _box = new HexBox(1, 1, 72, 16);
            _box.SetData(_data, null, "utf-8");
            d.Add(_box);
            d.FocusOn(_box);
        }

        /// <summary>True when the pattern stands at a place.</summary>
        bool At(int i) {
            if (i < 0 || i + _pattern.Length > _data.Length) {
                return false;
            }
            for (int k = 0; k < _pattern.Length; k++) {
                char have = (char)_data[i + k], want = (char)_pattern[k];
                if (have != want && !(_quoted && !_sensitive && char.ToLowerInvariant(have) == char.ToLowerInvariant(want))) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Searches as the view has to and moves the expected cursor; a miss opens a message.</summary>
        void Search(bool top) {
            int start;
            if (top) {
                start = _back ? _data.Length - _pattern.Length : 0;
            } else if (_back) {
                start = (_anchor >= 0 ? Math.Min(_pos, _anchor) : _pos) - 1;
            } else {
                start = _anchor >= 0 ? Math.Min(_pos, _anchor) + 1 : _pos;
            }
            for (int i = _back ? Math.Min(start, _data.Length - 1) : Math.Max(0, start); i >= 0 && i < _data.Length; i += _back ? -1 : 1) {
                if (At(i)) {
                    _anchor = i;
                    _pos = i + _pattern.Length - 1;
                    return;
                }
            }
            _messageOpen = true;
        }

        public override string Step(Random r, out string what) {
            if (_messageOpen) {
                what = "close the message";
                _messageOpen = false;
                return "\r";
            }
            int pick = r.Next(100);
            if (pick < 30) {
                StringBuilder word = new StringBuilder();
                _quoted = r.Next(2) == 0;
                _pattern = new byte[1 + r.Next(3)];
                for (int i = 0; i < _pattern.Length; i++) {
                    _pattern[i] = (byte)"aAbB.c"[r.Next(6)];
                    word.Append(_quoted ? ((char)_pattern[i]).ToString() : _pattern[i].ToString(r.Next(2) == 0 ? "x2" : "X2") + (r.Next(3) == 0 ? " " : ""));
                }
                string typed = _quoted ? "\"" + word + "\"" : word.ToString();
                _back = r.Next(3) == 0;
                _entire = r.Next(3) == 0;
                bool turn = r.Next(4) == 0;
                if (turn) {
                    _sensitive = !_sensitive;
                }
                what = "find [" + typed + "]" + (_back ? " backward" : "") + (_entire ? " entire" : "") + (_sensitive ? " case" : "") + (turn ? " turned" : "");
                Search(_entire);
                return "\x06" + "\x1b[3~" + typed + (turn ? "\x1b" + "c" : "") + "\x1b" + (_back ? "b" : "d") + "\x1b" + (_entire ? "e" : "f") + "\r";
            }
            if (pick < 60 && _pattern != null) {
                bool shift = r.Next(3) == 0;
                what = shift ? "Shift+F3" : "F3";
                _back = _back != shift;
                Search(false);
                _back = _back != shift;
                return shift ? "\x1b[1;2R" : "\x1bOR";
            }
            int key = r.Next(8);
            string[] names = { "Up", "Down", "Left", "Right", "Home", "End", "Shift+Right", "click" };
            string[] codes = { "\x1b[A", "\x1b[B", "\x1b[D", "\x1b[C", "\x1b[H", "\x1b[F", "\x1b[1;2C", "" };
            what = names[key];
            _walked = true;                                 // where the keys lead is the hex subject's business
            if (key == 7) {
                return Click(_box.Bounds.X + r.Next(60), _box.Bounds.Y + r.Next(8));
            }
            return codes[key];
        }

        public override string Check() {
            if (_messageOpen) {
                return _app.Modal.Count == 2 ? null : "message: expected Not Found";
            }
            if (_app.Modal.Count != 1) {
                return "message: unexpected box";
            }
            if (_walked) {
                _walked = false;
                _pos = _box.Pos;
                _anchor = _box.SelAnchor;
                return null;
            }
            if (_box.Pos != _pos || _box.SelAnchor != _anchor) {
                return "cursor: expected " + _pos + " anchor " + _anchor + ", is " + _box.Pos + " anchor " + _box.SelAnchor + " in " + Quote(Encoding.ASCII.GetString(_data));
            }
            return null;
        }
    }
}
