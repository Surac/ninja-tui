#!/bin/sh
# Takes the current build of a part that lives in a repository of its own into lib/<part>/ (the DLL, its XML
# documentation and VERSION.txt) and the data it brings into data/. The part's repository lies beside this one.
# Usage: tools/take-part.sh PART [FOLDER]      e.g. tools/take-part.sh ninja-tui
set -e
here=$(cd "$(dirname "$0")/.." && pwd)
part=$1
if [ -z "$part" ]; then
    echo "usage: tools/take-part.sh PART [FOLDER]" >&2
    exit 2
fi
src=${2:-$(dirname "$here")/$part}
# beside this repository "ninja-media" is the folder of the ROMs and media, so that library's clone is ninja-media-dll
if [ -z "$2" ] && [ "$part" = ninja-media ]; then
    src=$(dirname "$here")/ninja-media-dll
fi
if [ -n "$(git -C "$src" status --porcelain)" ]; then
    echo "take-part: $src has uncommitted changes: VERSION.txt would not name what is built" >&2
    exit 1
fi
"$src/build.sh"
mkdir -p "$here/lib/$part"
rm -f "$here/lib/$part"/*.dll                 # a DLL the part no longer builds must go
cp "$src"/output/*.dll "$src/output/$part.xml" "$src/output/VERSION.txt" "$here/lib/$part/"
# the folders of the part's data replace those of the same name here; files only this repository has stay
if [ -d "$src/data" ]; then
    for d in "$src"/data/*/*; do
        rel=${d#"$src"/}
        [ -d "$(dirname "$here/$rel")" ] || continue     # a repository without this data folder does not take it
        rm -rf "${here:?}/$rel"
        cp -r "$d" "$here/$rel"
    done
fi
echo "lib/$part: $(sed -n 2p "$here/lib/$part/VERSION.txt")"
