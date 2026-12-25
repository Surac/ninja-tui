#!/bin/sh
# Builds ninja-tui into output/: ninja-tui.dll, its XML documentation, data/syntax, README.md,
# THIRD-PARTY-NOTICES.md and VERSION.txt. The build outputs stay in ../test/publish-tui (or $NINJA_TUI_BUILD_DIR).
set -e
here=$(cd "$(dirname "$0")" && pwd)
art=${NINJA_TUI_BUILD_DIR:-$(dirname "$here")/test/publish-tui}
out="$here/output"
dotnet build "$here/src/ninja-tui.csproj" -c Release --artifacts-path "$art" -nologo -v quiet
rm -rf "$out"
mkdir -p "$out"
cp "$art/bin/ninja-tui/release/ninja-tui.dll" "$art/bin/ninja-tui/release/ninja-tui.xml" "$out/"
cp -r "$here/data" "$out/data"
cp "$here/README.md" "$here/THIRD-PARTY-NOTICES.md" "$out/"
printf 'ninja-tui\ncommit %s\nbuilt %s\n' "$(git -C "$here" rev-parse --short HEAD)" "$(date -u '+%Y-%m-%d %H:%M UTC')" > "$out/VERSION.txt"
echo "built ninja-tui in $out"
