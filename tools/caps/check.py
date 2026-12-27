#!/usr/bin/env python3
"""Capitalization of UI text: Chicago title case for menu entries, headings, buttons, labels and titles.

Usage: check.py            every file
       check.py FILE...    these files only
Exit status 1 when a text is not in title case. A text that is right as it stands goes into allow.txt (one per line).
"""
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
# Words Chicago keeps in lower case inside a title, and names that keep their own spelling.
MINOR = set("a an the and but for or nor to as at by in of off on out per up via from with into onto over than vs".split())
KEEP = set("ninja ninja-tui macOS x86".split())
# A string literal of C#.
LITERAL = r'"((?:[^"\\\n]|\\.)*)"'
# The calls whose first string is a window title, menu title or label.
TITLED = re.compile(r'(?:new Menu|InputBox|new Dialog|new MenuItem)\(\s*' + LITERAL)
# A word with its first letter in upper case (the hot letter mark "~" is not a letter).
def cap_part(part):
    for i, c in enumerate(part):
        if c == '~':
            continue
        if c.isalpha():
            return part[:i] + c.upper() + part[i + 1:]
        if c.isdigit():
            return part
    return part


# The title case of one text whose parentheticals and code are put aside; words with their own capitals stay.
def title(hidden):
    tokens = re.split(r'(\s+|/(?=[a-z])|\\n|—|–| - )', hidden)
    words = [i for i in range(0, len(tokens), 2) if re.search(r'[A-Za-z0-9%]', tokens[i])]
    for n, i in enumerate(words):
        word = tokens[i]
        core = re.sub(r'^[^A-Za-z0-9]+|[^A-Za-z0-9=]+$', '', word.replace('~', ''))
        if not core or core in KEEP or '\x00' in word:
            continue
        if re.search(r'[A-Z]', core) and '~' not in word and '-' not in word:
            continue
        if re.search(r'[._=$\\]|^\d+$', core):
            continue
        first = n == 0 or (i >= 2 and tokens[words[n - 1]].rstrip('~').endswith((':', '.', '?', '→')))
        if core.lower() in MINOR and not first and n != len(words) - 1:
            continue
        parts = word.split('-')
        out = []
        for k, part in enumerate(parts):
            plain = part.replace('~', '').lower()
            own = part in KEEP or re.search(r'[A-Z]', part.replace('~', '')[1:])
            if own or (k > 0 and plain in MINOR) or re.fullmatch(r'\d+', plain):
                out.append(part)
            else:
                out.append(cap_part(part))
        tokens[i] = '-'.join(out)
    return ''.join(tokens)


# The part of a text that is a title: questions are sentences, so is the explanation after a colon (in lower case),
# and the arch name of a board reference is an id. A text that ends with a space goes on in the program.
def wrong_case(text):
    if text.endswith('?') or text.startswith('Board Reference: '):
        return None
    holes = []

    # Puts a part that is not to be changed aside.
    def hide(match):
        holes.append(match.group(0))
        return "\x00%d\x00" % (len(holes) - 1)

    hidden = re.sub(r'`[^`]*`|\([^()]*(?:\([^()]*\))?[^()]*(?:\)|$)|\]\([^)]*\)', hide, text)
    head, colon, tail = hidden.partition(': ')
    letter = re.search(r'[A-Za-z]', tail)
    if not (colon and letter and letter.group(0).islower()):
        head, colon, tail = hidden, '', ''
    if head.endswith(' '):
        right = title(head + 'X')[:-1]
    else:
        right = title(head)
    if right == head:
        return None
    return re.sub(r'\x00(\d+)\x00', lambda m: holes[int(m.group(1))], right + colon + tail)


# The UI texts of one file as (line number, text).
def texts(path, lines):
    if path.endswith('.cs'):
        for number, line in enumerate(lines, 1):
            if line.lstrip().startswith('//'):
                continue
            found = []
            for m in re.finditer(LITERAL, line):
                if re.search(r'~\w~', m.group(1)) and re.search(r'[A-Za-z]{2}', m.group(1)):
                    found.append(m.group(1))
            found.extend(TITLED.findall(line))
            for t in dict.fromkeys(found):
                yield number, t


# Checks the files and prints each text that is not in title case.
def main():
    sys.stdout.reconfigure(errors='replace')   # a Windows console may not know every character of a text
    os.chdir(ROOT)
    files = sys.argv[1:]
    if not files:
        files = subprocess.check_output(['git', 'ls-files', 'src', 'demo'], text=True).split('\n')
    with open(os.path.join(HERE, 'allow.txt'), encoding='utf-8') as f:
        allowed = set(line.rstrip('\n') for line in f if line.strip() and not line.startswith('#'))
    wrong = 0
    for path in files:
        if not os.path.isfile(path) or not path.endswith('.cs'):
            continue
        with open(path, encoding='utf-8', errors='replace') as f:
            lines = f.read().split('\n')
        for number, text in texts(path, lines):
            right = wrong_case(text)
            if right is not None and text not in allowed:
                print('%s:%d: "%s" -> "%s"' % (path, number, text, right))
                wrong += 1
    if wrong:
        print('FAIL capitalization: %d texts are not in title case' % wrong)
        return 1
    print('ok   capitalization')
    return 0


if __name__ == '__main__':
    sys.exit(main())
