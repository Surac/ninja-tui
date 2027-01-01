#!/bin/sh
# Builds the library and the demo and runs the demo's smoke script on a virtual terminal.
cd "$(dirname "$0")/.." || exit 1
art=$(mktemp -d)
trap 'rm -rf "$art"' EXIT
export NINJA_HOME="$art/home"
dotnet build ninja-tui.slnx -c Release -nologo -v quiet --artifacts-path "$art" || exit 1
fail=0
python3 tools/caps/check.py || fail=1        # UI text in Chicago title case
# script NAME [FILE]: runs demo/NAME.txt against the demo (opened with FILE), at 80x25 and at 160x45
script() {
    for size in "80 25" "160 45"; do
        { echo "resize $size"; cat "demo/$1.txt"; } > "$art/script.txt"
        if NJTUI_COLORS=16 NJTUI_SEXTANTS=on NJTUI_CLIPBOARD=off dotnet "$art/bin/demo/release/tui-demo.dll" --script "$art/script.txt" $2; then
            echo "ok   $1 ${size% *}x${size#* }"
        else
            echo "FAIL $1 ${size% *}x${size#* }"
            fail=1
        fi
    done
}
script smoke demo/Demo.cs
# the gallery: no file argument
script gallery
script empty
script sixel
script sheet sheet:
script filter sheet:
script rich rich:demo/notes.md
script write write:demo/write.md
script number write:demo/number.md
script toc write:demo/toc.md
script gestures write:demo/write.md
script split demo/notes.md
script widths rich:demo/notes.md
script textwidth md:demo/page.md
script textshare share:demo/notes.md
script dialogs demo/notes.md
script list list:demo/layers.md
script mount "mount:$art/box"
script page md:demo/page.md
script paper paper:demo/paper.md
script float rich:demo/float.md
script footnote paper:demo/footnote.md
script spell spell:demo/spell.md
script spell spelledit:demo/spell.md
script words words:demo/words.md
script big big:
script icons icons:
script wave wave:demo/wave.vcd
script semantic demo/semantic.c
script overview overview:demo/overview.c
script calendar calendar:month
script checks checks:
script form form:
script cells cells:
script canvas canvas:
script hexback hexback:
script tree tree:
script files "files:$art/files"
script frame frame:
script start frame:start
script art rich:demo/art.md
script typed typed:demo/typed.md
script hyphen hyphen:demo/hyphen.md
script refs refs:demo/refs.md
script index refs:demo/index.md
script scripts refs:demo/scripts.md
script comments refs:demo/comments.md
script term term:
# the script types into the text: it works on a copy of the page
script wiki notes:demo/wiki.md
script wikiview wikiview:demo/wiki.md
script pageframes pageframes:demo/pageframes.md
script chain chain:demo/chain.md
script pageview pageview:demo/pageview.md
script formula notes:demo/formula.md
script formulaview wikiview:demo/formula.md
script keys
script find demo/Demo.cs
script paste rich:demo/empty.txt
script dots dots:
script frames frames:
sh tests/transfer.sh "$art/bin/demo/release/tui-demo.dll" || fail=1
exit $fail
