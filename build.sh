#!/bin/sh
# Builds ninja-tui into output/: ninja-tui.dll and ninja-media.dll with their XML documentation, data/syntax, README.md,
# THIRD-PARTY-NOTICES.md, VERSION.txt and the demo (output/demo). The build outputs stay in ../test/publish-tui (or $NINJA_TUI_BUILD_DIR).
set -e
here=$(cd "$(dirname "$0")" && pwd)
art=${NINJA_TUI_BUILD_DIR:-$(dirname "$here")/test/publish-tui}
out="$here/output"
# UI text is in Chicago title case (tools/caps/check.py): warns only, and is left out without Python 3
if command -v python3 >/dev/null 2>&1 && ! python3 "$here/tools/caps/check.py"; then
    echo "warning: UI text is not in title case (see the lines above)" >&2
fi
git -C "$here" config core.hooksPath tools/githooks
dotnet build "$here/ninja-tui.slnx" -c Release --artifacts-path "$art" -nologo -v quiet
rm -rf "$out"
mkdir -p "$out"
cp "$art/bin/ninja-tui/release/ninja-tui.dll" "$art/bin/ninja-tui/release/ninja-tui.xml" "$out/"
cp "$here/lib/ninja-media/ninja-media.dll" "$here/lib/ninja-media/ninja-media.xml" "$out/"     # shipped together
cp -r "$here/data" "$out/data"
cp -r "$art/bin/demo/release" "$out/demo"
cp "$here/README.md" "$here/THIRD-PARTY-NOTICES.md" "$out/"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$here/src/ninja-tui.csproj")
printf 'ninja-tui %s\ncommit %s\nbuilt %s\n' "$version" "$(git -C "$here" rev-parse --short HEAD)" "$(date -u '+%Y-%m-%d %H:%M UTC')" > "$out/VERSION.txt"
echo "built ninja-tui in $out"
