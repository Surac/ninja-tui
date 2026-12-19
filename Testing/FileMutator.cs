// Mutations of input files for fuzzing the loaders of a program: byte flips, random bytes, cut and doubled pieces,
// very long lines, NUL bytes, broken UTF-8, byte order marks, mixed line ends, lines from other places of the file.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui.Testing {

    /// <summary>Changes file contents at random (a few mutations per call).</summary>
    public sealed class FileMutator {
        readonly Random _r;

        /// <summary>Mutator with its own random source.</summary>
        public FileMutator(int seed) {
            _r = new Random(seed);
        }

        /// <summary>A mutated copy of data: 1 to 8 mutations.</summary>
        public byte[] Mutate(byte[] data) {
            List<byte> b = new List<byte>(data);
            int n = _r.Next(1, 9);
            for (int i = 0; i < n; i++) {
                MutateOnce(b);
            }
            return b.ToArray();
        }

        /// <summary>One mutation in place.</summary>
        void MutateOnce(List<byte> b) {
            int pos = b.Count == 0 ? 0 : _r.Next(b.Count + 1);
            switch (_r.Next(12)) {
                case 0:
                    if (b.Count > 0) {
                        int p = _r.Next(b.Count);
                        b[p] = (byte)(b[p] ^ (1 << _r.Next(8)));         // one bit
                    }
                    break;
                case 1: {
                    byte[] x = new byte[_r.Next(1, 33)];
                    _r.NextBytes(x);
                    b.InsertRange(pos, x);                                // random bytes
                    break;
                }
                case 2:
                    if (b.Count > 0) {
                        int len = Math.Min(b.Count - Math.Min(pos, b.Count - 1), _r.Next(1, 200));
                        b.RemoveRange(Math.Min(pos, b.Count - 1), Math.Max(0, len));   // a cut
                    }
                    break;
                case 3:
                    if (b.Count > 0) {
                        int from = _r.Next(b.Count);
                        int len = Math.Min(b.Count - from, _r.Next(1, 400));
                        b.InsertRange(pos, b.GetRange(from, len));       // a piece doubled elsewhere
                    }
                    break;
                case 4:
                    b.InsertRange(pos, Encoding.ASCII.GetBytes(new string((char)_r.Next(33, 127), _r.Next(1000, 70000))));   // a very long line
                    break;
                case 5:
                    b.Insert(pos, 0);                                     // NUL
                    break;
                case 6: {
                    byte[][] bad = { new byte[] { 0xc3 }, new byte[] { 0xe2, 0x82 }, new byte[] { 0xff, 0xfe }, new byte[] { 0xed, 0xa0, 0x80 }, new byte[] { 0xf0, 0x9f, 0x98, 0x80 } };
                    b.InsertRange(pos, bad[_r.Next(bad.Length)]);        // broken or 4-byte UTF-8
                    break;
                }
                case 7: {
                    byte[][] boms = { new byte[] { 0xef, 0xbb, 0xbf }, new byte[] { 0xff, 0xfe }, new byte[] { 0xfe, 0xff } };
                    b.InsertRange(0, boms[_r.Next(boms.Length)]);        // a byte order mark
                    break;
                }
                case 8:
                    for (int i = 0; i < b.Count; i++) {
                        if (b[i] == (byte)'\n' && _r.Next(3) == 0) {
                            b[i] = (byte)'\r';                            // mixed line ends
                        }
                    }
                    break;
                case 9: {
                    string[] tokens = { "=", "[", "]", "[x", "= =", "0x", "-1", "99999999999999999999", "\"", "\t", "#", ";", ":", "..", "/", "\\", "%", "$", "{", "}" };
                    b.InsertRange(pos, Encoding.ASCII.GetBytes(tokens[_r.Next(tokens.Length)]));   // a token the parsers look for
                    break;
                }
                case 10:
                    if (b.Count > 0) {
                        b.RemoveRange(pos == b.Count ? 0 : pos, b.Count - (pos == b.Count ? 0 : pos));   // truncated
                    }
                    break;
                default: {
                    int count = _r.Next(1, 2000);
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < count; i++) {
                        sb.Append('\n');
                    }
                    b.InsertRange(pos, Encoding.ASCII.GetBytes(sb.ToString()));   // many empty lines
                    break;
                }
            }
        }
    }
}
