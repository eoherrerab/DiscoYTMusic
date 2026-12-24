#!/usr/bin/env python3
"""Checks lang/*.lang against src/Common/Text.cs: unknown or missing keys, and lost placeholders ({0}), and formatting tags (none belong in texts)."""
import glob, os, re, sys

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
text_cs = open(os.path.join(root, "src", "Common", "Text.cs"), encoding="utf-8").read()
english = dict(re.findall(r'public static string (\w+) => T\("\w+", "((?:[^"\\]|\\.)*)"\)', text_cs))
not_translated = {"CategoryButton", "OptionsTab", "RowWebView2"}  # brand / product names

ok = True
for path in sorted(glob.glob(os.path.join(root, "lang", "*.lang"))):
    entries = {}
    for line in open(path, encoding="utf-8"):
        line = line.rstrip("\n")
        if line and not line.startswith("#"):
            key, value = line.split(" = ", 1)
            entries[key] = value
    problems = []
    problems += ["unknown key " + k for k in entries if k not in english]
    problems += ["missing " + k for k in english if k not in entries and k not in not_translated]
    for key, value in entries.items():
        if key in english:
            for token in ("{0}", "{1}"):
                if english[key].count(token) != value.count(token):
                    problems.append(key + ": " + token + " does not match English")
            if re.search(r"</?(color|size|b|i)\b", value):
                problems.append(key + ": formatting tag (colors and sizes are set by the mod)")
    print(os.path.basename(path), "OK" if not problems else "")
    for p in problems:
        print("   ", p)
    ok = ok and not problems
sys.exit(0 if ok else 1)
