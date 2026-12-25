#!/bin/sh
# Builds the library and the demo and runs the demo's smoke script on a virtual terminal.
cd "$(dirname "$0")/.." || exit 1
art=$(mktemp -d)
trap 'rm -rf "$art"' EXIT
dotnet build ninja-tui.slnx -c Release -nologo -v quiet --artifacts-path "$art" || exit 1
if NJTUI_COLORS=16 NJTUI_CLIPBOARD=off dotnet "$art/bin/demo/release/tui-demo.dll" --script demo/smoke.txt demo/Demo.cs; then
    echo "ok   smoke"
else
    echo "FAIL smoke"
    exit 1
fi
