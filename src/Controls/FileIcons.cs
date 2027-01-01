// The one-character sign of a file's type for file trees, told by the name's extension (not by the content). All signs
// are part of code page 437, so terminal fonts have them.
using System;
using System.IO;

namespace NjTui {

    /// <summary>The one-character sign of a file's type, by its extension.</summary>
    public static class FileIcons {
        /// <summary>The sign of an archive or disk image.</summary>
        public const char Container = '◘';

        static readonly string[] Kinds = new string[] {
            // the formats of the ninja programs
            "☼ .njart",
            "┼ .njcad",
            "⌂ .njproj",
            "≡ .txt .log .ini .cfg .conf .toml .yaml .yml .json .xml",
            "¶ .md .markdown .njdoc .rtf .doc .docx .odt .html .htm",
            "# .c .h .cpp .hpp .cs .asm .s .inc .bas .pas .py .js .ts .sh .ps1 .kata .fs .fth .vhd .v .java .rs .go",
            "╬ .csv .tsv .xls .xlsx .ods .db .vcf .ics .njcalc .njdata",
            "A .njfont .ttf .otf .bdf .psf",
            "▒ .png .jpg .jpeg .gif .bmp .ico .svg .iff .ilbm .pcx .tif .tiff .webp .njlayer",
            "♪ .wav .mp3 .ogg .flac .mod .sid .mid .midi",
            "Σ .math .tex .njmath",
            "◘ .zip .tar .gz .7z .lha .lzh .adf .d64 .d81 .img .iso .dsk .hdf .st .atr .tap .t64 .cpm",
            "■ .exe .dll .com .bin .rom .prg .o .elf .hex .uf2 .bit .njmap .njsym"
        };

        /// <summary>The sign of a file; '·' for an extension that is not known.</summary>
        public static char Of(string path) {
            string e = Path.GetExtension(path);
            if (e.Length > 1) {
                for (int i = 0; i < Kinds.Length; i++) {
                    string[] words = Kinds[i].Split(' ');
                    for (int k = 1; k < words.Length; k++) {
                        if (string.Equals(words[k], e, StringComparison.OrdinalIgnoreCase)) {
                            return words[0][0];
                        }
                    }
                }
            }
            return '·';
        }
    }
}
