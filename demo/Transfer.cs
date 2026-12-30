// tui-demo --transfer MODE PROTOCOL ITEMS... -- PROGRAM ARGS...: runs a file transfer of the library against another
// program over its standard streams (the tests use lrzsz, G-Kermit and C-Kermit).
// MODE send: ITEMS are files; receive: a folder (XMODEM: a file); get: a name on a Kermit server and a folder; finish.
// PROTOCOL: xmodem, xmodemsum, xmodem1k, ymodem, zmodem, kermit, kermit7.
// NJTUI_NOISE=N spoils every N-th byte in both directions, as a bad line does.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using NjTui;

namespace TuiDemo {

    // The --transfer mode.
    static class Transfer {
        // Starts the program and the transfer and passes the bytes until both are done.
        public static int Run(string[] args) {
            int split = Array.IndexOf(args, "--");
            if (split < 3 || split + 1 >= args.Length) {
                Stdio.Error.WriteLine("usage: --transfer send|receive|get|finish PROTOCOL ITEMS... -- PROGRAM ARGS...");
                return 2;
            }
            List<string> items = new List<string>();
            for (int i = 3; i < split; i++) {
                items.Add(args[i]);
            }
            ProcessStartInfo start = new ProcessStartInfo(args[split + 1]);
            for (int i = split + 2; i < args.Length; i++) {
                start.ArgumentList.Add(args[i]);
            }
            start.RedirectStandardInput = true;
            start.RedirectStandardOutput = true;
            Process p = Process.Start(start);
            BlockingCollection<byte[]> got = new BlockingCollection<byte[]>();
            Thread reader = new Thread(delegate() {
                byte[] buffer = new byte[4096];
                int n;
                while ((n = p.StandardOutput.BaseStream.Read(buffer, 0, buffer.Length)) > 0) {
                    byte[] data = new byte[n];
                    Array.Copy(buffer, data, n);
                    got.Add(data);
                }
            });
            reader.IsBackground = true;
            reader.Start();
            int noise;
            int.TryParse(Environment.GetEnvironmentVariable("NJTUI_NOISE"), out noise);
            long sent = 0, received = 0;
            Action<byte[]> send = delegate(byte[] data) {
                data = Spoil(data, noise, ref sent);
                try {
                    p.StandardInput.BaseStream.Write(data, 0, data.Length);
                    p.StandardInput.BaseStream.Flush();
                } catch (IOException) {
                }
            };
            FileTransfer t = Make(args[1], args[2], items, send);
            Drive(t, got, noise, ref received);
            if (args[1] == "get" && t.Succeeded) {
                FileTransfer finish = KermitTransfer.Finishing(send, Environment.TickCount64);   // the server waits for more
                Drive(finish, got, noise, ref received);
                if (!finish.Succeeded) {
                    Stdio.Error.WriteLine("finish failed: " + finish.Error);
                }
            }
            if (!p.WaitForExit(15000)) {
                p.Kill();
                Stdio.Error.WriteLine("the program did not end");
                return 1;
            }
            Stdio.Error.WriteLine(t.Succeeded ? "done: " + string.Join(", ", t.Finished) : "failed: " + t.Error);
            return t.Succeeded ? 0 : 1;
        }

        // Passes the received bytes and the time to a transfer until it is over.
        static void Drive(FileTransfer t, BlockingCollection<byte[]> got, int noise, ref long received) {
            long begin = Environment.TickCount64;
            while (!t.Over && Environment.TickCount64 - begin < 120000) {
                byte[] data;
                if (got.TryTake(out data, 100)) {
                    t.Input(Spoil(data, noise, ref received), Environment.TickCount64);
                }
                t.Tick(Environment.TickCount64);
            }
            if (!t.Over) {
                t.Cancel();
            }
        }

        // A copy of the bytes with every noise-th one of the stream changed (noise 0: the bytes themselves).
        static byte[] Spoil(byte[] data, int noise, ref long count) {
            if (noise <= 0) {
                return data;
            }
            byte[] copy = (byte[])data.Clone();
            for (int i = 0; i < copy.Length; i++) {
                if (++count % noise == 0) {
                    copy[i] ^= 0x04;
                }
            }
            return copy;
        }

        // The transfer a mode and a protocol name.
        static FileTransfer Make(string mode, string protocol, List<string> items, Action<byte[]> send) {
            long now = Environment.TickCount64;
            bool seven = protocol == "kermit7";
            if (mode == "finish") {
                return KermitTransfer.Finishing(send, now);
            }
            if (mode == "get") {
                return KermitTransfer.Getting(items[0], items[1], seven, send, now);
            }
            bool sending = mode == "send";
            switch (protocol) {
                case "xmodem":
                case "xmodemsum":
                case "xmodem1k":
                    if (sending) {
                        return YmodemTransfer.XmodemSending(items[0], protocol == "xmodem1k", send, now);
                    }
                    return YmodemTransfer.XmodemReceiving(items[0], protocol != "xmodemsum", send, now);
                case "ymodem":
                    return sending ? YmodemTransfer.Sending(items, send, now) : YmodemTransfer.Receiving(items[0], send, now);
                case "zmodem":
                    return sending ? ZmodemTransfer.Sending(items, send, now) : ZmodemTransfer.Receiving(items[0], send, now);
                default:
                    return sending ? KermitTransfer.Sending(items, seven, send, now) : KermitTransfer.Receiving(items[0], seven, send, now);
            }
        }
    }
}
