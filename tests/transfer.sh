#!/bin/sh
# The file transfers of the terminal against lrzsz, G-Kermit and C-Kermit: tests/transfer.sh DEMO.dll
# A missing program skips its cases.
demo=$(cd "$(dirname "$1")" && pwd)/$(basename "$1")
t=$(mktemp -d)
trap 'rm -rf "$t"' EXIT
fail=0
mkdir "$t/src"
head -c 200000 /dev/urandom > "$t/src/random.bin"
# every byte value in runs, for the prefixes and escapes
python3 -c 'import sys; sys.stdout.buffer.write(b"".join(bytes([i])*(i%7+1) for i in range(256))*20 + b"@\r@\x8d" + b"\x00"*3000)' > "$t/src/runs.bin"
printf '' > "$t/src/empty.bin"
head -c 12800 /dev/urandom > "$t/src/block.bin"      # a whole number of 128 byte blocks, for XMODEM
# check NAME FILE COPY: the transfer went well and the copy is the file
check() {
    if [ "$status" = 0 ] && cmp -s "$2" "$3"; then
        echo "ok   transfer $1"
    else
        echo "FAIL transfer $1 (status $status)"
        cat "$t/log"
        fail=1
    fi
}
# run DIR ARGS...: a fresh folder DIR, then the transfer from inside it
run() {
    d=$t/$1
    shift
    rm -rf "$d"
    mkdir "$d"
    (cd "$d" && timeout 150 dotnet "$demo" --transfer "$@") > "$t/log" 2>&1
    status=$?
}
if command -v sz > /dev/null; then
    for f in block.bin; do
        run a send xmodem "$t/src/$f" -- rx -q out
        check "xmodem checksum-or-crc send" "$t/src/$f" "$t/a/out"
        run a send xmodem "$t/src/$f" -- rx -q -c out
        check "xmodem crc send" "$t/src/$f" "$t/a/out"
        run a send xmodem1k "$t/src/$f" -- rx -q -c out
        check "xmodem 1k send" "$t/src/$f" "$t/a/out"
        run a receive xmodem out -- sx -q "$t/src/$f"
        check "xmodem crc receive" "$t/src/$f" "$t/a/out"
        run a receive xmodemsum out -- sx -q "$t/src/$f"
        check "xmodem checksum receive" "$t/src/$f" "$t/a/out"
        run a receive xmodem out -- sx -q -k "$t/src/$f"
        check "xmodem 1k receive" "$t/src/$f" "$t/a/out"
    done
    for f in random.bin runs.bin empty.bin; do
        run a send ymodem "$t/src/$f" -- rb -q
        check "ymodem send $f" "$t/src/$f" "$t/a/$f"
        run a receive ymodem . -- sb -q "$t/src/$f"
        check "ymodem receive $f" "$t/src/$f" "$t/a/$f"
        run a send zmodem "$t/src/$f" -- rz -q
        check "zmodem send $f" "$t/src/$f" "$t/a/$f"
        run a send zmodem "$t/src/$f" -- rz -q --escape
        check "zmodem send escaped $f" "$t/src/$f" "$t/a/$f"
        run a receive zmodem . -- sz -q "$t/src/$f"
        check "zmodem receive $f" "$t/src/$f" "$t/a/$f"
        run a receive zmodem . -- sz -q --16-bit-crc "$t/src/$f"
        check "zmodem receive crc16 $f" "$t/src/$f" "$t/a/$f"
        run a receive zmodem . -- sz -q -8 -e "$t/src/$f"
        check "zmodem receive 8k escaped $f" "$t/src/$f" "$t/a/$f"
    done
    # a half file is resumed, another file of the same name is not touched
    rm -rf "$t/r"; mkdir "$t/r"
    head -c 70000 "$t/src/random.bin" > "$t/r/random.bin"
    (cd "$t/r" && timeout 150 dotnet "$demo" --transfer receive zmodem . -- sz -q "$t/src/random.bin") > "$t/log" 2>&1
    status=$?
    check "zmodem resume receive" "$t/src/random.bin" "$t/r/random.bin"
    rm -rf "$t/r"; mkdir "$t/r"
    head -c 70000 /dev/urandom > "$t/r/random.bin"
    cp "$t/r/random.bin" "$t/other.bin"
    (cd "$t/r" && timeout 150 dotnet "$demo" --transfer receive zmodem . -- sz -q "$t/src/random.bin") > "$t/log" 2>&1
    status=$?
    check "zmodem other file kept" "$t/other.bin" "$t/r/random.bin"
    check "zmodem other file numbered" "$t/src/random.bin" "$t/r/random (1).bin"
    rm -rf "$t/r"; mkdir "$t/r"
    head -c 70000 "$t/src/random.bin" > "$t/r/random.bin"
    (cd "$t/r" && timeout 150 dotnet "$demo" --transfer send zmodem "$t/src/random.bin" -- rz -q -r) > "$t/log" 2>&1
    status=$?
    check "zmodem resume send" "$t/src/random.bin" "$t/r/random.bin"
else
    echo "skip transfer XMODEM, YMODEM, ZMODEM: lrzsz is not installed"
fi
# G-Kermit wants a terminal: script gives it one
if command -v gkermit > /dev/null && command -v script > /dev/null; then
    for f in random.bin runs.bin empty.bin; do
        run a send kermit "$t/src/$f" -- script -qec "gkermit -q -r" /dev/null
        check "g-kermit send $f" "$t/src/$f" "$t/a/$f"
        run a receive kermit . -- script -qec "gkermit -q -i -P -s $t/src/$f" /dev/null
        check "g-kermit receive $f" "$t/src/$f" "$t/a/$f"
    done
else
    echo "skip transfer G-Kermit: not installed"
fi
if command -v kermit > /dev/null; then
    k="set prefixing all, set file type binary, set file names literal, set file collision overwrite, set delay 0"
    # C-Kermit wants a terminal too: ck.sh COMMANDS
    printf '%s\n' 'exec script -qec "kermit -H -Y -q -C \"$1\"" /dev/null' > "$t/ck.sh"
    for f in random.bin runs.bin empty.bin; do
        for block in 1 2 3; do
            run a send kermit "$t/src/$f" -- sh "$t/ck.sh" "$k, set block-check $block, receive, exit"
            check "c-kermit send $f, check $block" "$t/src/$f" "$t/a/$f"
            run a receive kermit . -- sh "$t/ck.sh" "$k, set block-check $block, send $t/src/$f, exit"
            check "c-kermit receive $f, check $block" "$t/src/$f" "$t/a/$f"
        done
        run a send kermit "$t/src/$f" -- sh "$t/ck.sh" "$k, set window 16, set receive packet-length 4000, receive, exit"
        check "c-kermit send $f, window" "$t/src/$f" "$t/a/$f"
        run a receive kermit . -- sh "$t/ck.sh" "$k, set window 16, set send packet-length 4000, send $t/src/$f, exit"
        check "c-kermit receive $f, window" "$t/src/$f" "$t/a/$f"
        run a send kermit7 "$t/src/$f" -- sh "$t/ck.sh" "$k, set parity space, receive, exit"
        check "c-kermit send $f, 7 bit" "$t/src/$f" "$t/a/$f"
        run a receive kermit7 . -- sh "$t/ck.sh" "$k, set parity space, send $t/src/$f, exit"
        check "c-kermit receive $f, 7 bit" "$t/src/$f" "$t/a/$f"
        run a get kermit "$t/src/$f" . -- sh "$t/ck.sh" "$k, server, exit"
        check "c-kermit server get $f" "$t/src/$f" "$t/a/$f"
    done
    run a finish kermit -- sh "$t/ck.sh" "$k, server, exit"
    check "c-kermit server finish" "$t/src/empty.bin" "$t/src/empty.bin"
else
    echo "skip transfer C-Kermit: not installed"
fi
# a line that spoils bytes: every protocol has to ask again
export NJTUI_NOISE=7001
if command -v sz > /dev/null; then
    f=random.bin
    head -c 30000 "$t/src/$f" > "$t/src/noisy.bin"
    run a send ymodem "$t/src/noisy.bin" -- rb -q
    check "ymodem send, noisy line" "$t/src/noisy.bin" "$t/a/noisy.bin"
    run a receive ymodem . -- sb -q "$t/src/noisy.bin"
    check "ymodem receive, noisy line" "$t/src/noisy.bin" "$t/a/noisy.bin"
    run a send zmodem "$t/src/$f" -- rz -q
    check "zmodem send, noisy line" "$t/src/$f" "$t/a/$f"
    run a receive zmodem . -- sz -q "$t/src/$f"
    check "zmodem receive, noisy line" "$t/src/$f" "$t/a/$f"
fi
if command -v kermit > /dev/null; then
    f=runs.bin
    w="$k, set block-check 3, set window 8"
    run a send kermit "$t/src/$f" -- sh "$t/ck.sh" "$w, receive, exit"
    check "c-kermit send, noisy line" "$t/src/$f" "$t/a/$f"
    run a receive kermit . -- sh "$t/ck.sh" "$w, send $t/src/$f, exit"
    check "c-kermit receive, noisy line" "$t/src/$f" "$t/a/$f"
fi
unset NJTUI_NOISE
exit $fail
