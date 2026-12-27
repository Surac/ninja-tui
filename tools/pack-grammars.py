#!/usr/bin/env python3
# Packs TextMate grammars into data/syntax/grammars.zip: only what the engine reads is kept (no comments, editor
# metadata or layout). Usage: tools/pack-grammars.py FOLDER [ZIP]   (FOLDER: *.tmLanguage.json and other grammar files)
# To change a grammar: unzip grammars.zip into a folder, edit, pack the folder again.
import json
import os
import plistlib
import sys
import zipfile

RULE_TEXT = ("name", "contentName", "match", "begin", "end", "while", "include", "applyEndPatternLast")
RULE_CAPTURES = ("captures", "beginCaptures", "endCaptures")
ROOT_TEXT = ("scopeName", "lineComment", "ninjaPairs", "fileTypes")


# Keeps what TextMate.ReadCaptures reads: the name and the patterns of each numbered group.
def pack_captures(captures):
    result = {}
    for number, capture in captures.items():
        if not number.isdigit() or not isinstance(capture, dict):
            continue
        kept = {}
        if "name" in capture:
            kept["name"] = capture["name"]
        if "patterns" in capture:
            kept["patterns"] = [pack_rule(rule) for rule in capture["patterns"]]
        if kept:
            result[number] = kept
    return result


# Keeps what TextMate.Rule reads of one rule.
def pack_rule(rule):
    result = {}
    for key in RULE_TEXT:
        if key in rule:
            result[key] = rule[key]
    for key in RULE_CAPTURES:
        if key in rule and isinstance(rule[key], dict):
            result[key] = pack_captures(rule[key])
    if "patterns" in rule:
        result["patterns"] = [pack_rule(child) for child in rule["patterns"]]
    return result


# Points the "#name" includes below a node at the new names.
def rename_includes(node, names):
    if isinstance(node, dict):
        include = node.get("include")
        if isinstance(include, str) and include.startswith("#") and include[1:] in names:
            node["include"] = "#" + names[include[1:]]
        for value in node.values():
            rename_includes(value, names)
    elif isinstance(node, list):
        for value in node:
            rename_includes(value, names)


# Moves the repositories of single rules (the engine reads the root one only) to the root under names of their own.
def hoist(node, root):
    if isinstance(node, list):
        for value in node:
            hoist(value, root)
    if not isinstance(node, dict):
        return
    local = node.pop("repository", None)
    if local is not None:
        names = {name: "%s@%d" % (name, len(root)) for name in local}
        rename_includes(node, names)
        rename_includes(local, names)
        for name, rule in local.items():
            root[names[name]] = rule
        for rule in local.values():
            hoist(rule, root)
    for value in node.values():
        hoist(value, root)


# Packs one grammar file into JSON; an Apple property list (.tmLanguage) is read too.
def pack_grammar(data):
    if data.lstrip().startswith(b"<"):
        grammar = plistlib.loads(data)
    else:
        grammar = json.loads(data.decode("utf-8-sig"))
    root = grammar.pop("repository", {})
    for name in list(root):
        hoist(root[name], root)
    hoist(grammar, root)
    if root:
        grammar["repository"] = root
    result = pack_rule(grammar)
    for key in ROOT_TEXT:
        if key in grammar:
            result[key] = grammar[key]
    if "repository" in grammar:
        result["repository"] = {name: pack_rule(rule) for name, rule in grammar["repository"].items()}
    if "injections" in grammar:
        result["injections"] = {selector: pack_rule(rule) for selector, rule in grammar["injections"].items()}
    return json.dumps(result, separators=(",", ":"), ensure_ascii=False).encode("utf-8")


# Writes the ZIP with fixed order and times, so the same grammars give the same file.
def main():
    if len(sys.argv) < 2:
        sys.exit("usage: tools/pack-grammars.py FOLDER [ZIP]")
    folder = sys.argv[1]
    here = os.path.dirname(os.path.abspath(__file__))
    target = sys.argv[2] if len(sys.argv) > 2 else os.path.join(here, "..", "data", "syntax", "grammars.zip")
    with zipfile.ZipFile(target, "w") as archive:
        for name in sorted(os.listdir(folder)):
            with open(os.path.join(folder, name), "rb") as source:
                data = source.read()
            entry = zipfile.ZipInfo(name, (2000, 1, 1, 0, 0, 0))
            entry.compress_type = zipfile.ZIP_DEFLATED
            entry.external_attr = 0o644 << 16
            archive.writestr(entry, pack_grammar(data), compresslevel=9)


main()
