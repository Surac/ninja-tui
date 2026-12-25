#!/bin/sh
# Builds the library and the demo and runs the demo's smoke script on a virtual terminal.
cd "$(dirname "$0")/.." || exit 1
art=$(mktemp -d)
trap 'rm -rf "$art"' EXIT
dotnet build ninja-tui.slnx -c Release -nologo -v quiet --artifacts-path "$art" || exit 1
fail=0
# script NAME FILE: runs demo/NAME.txt against the demo opened with FILE
script() {
    if NJTUI_COLORS=16 NJTUI_CLIPBOARD=off dotnet "$art/bin/demo/release/tui-demo.dll" --script "demo/$1.txt" "$2"; then
        echo "ok   $1"
    else
        echo "FAIL $1"
        fail=1
    fi
}
script smoke demo/Demo.cs
# the gallery: no file argument
if NJTUI_COLORS=16 NJTUI_CLIPBOARD=off dotnet "$art/bin/demo/release/tui-demo.dll" --script demo/gallery.txt; then
    echo "ok   gallery"
else
    echo "FAIL gallery"
    fail=1
fi
script sheet sheet:
script rich rich:demo/notes.md
script write write:demo/write.md
script list list:demo/layers.md
script page md:demo/page.md
script big big:
script wave wave:demo/wave.vcd
script term term:
script dots dots:
exit $fail
