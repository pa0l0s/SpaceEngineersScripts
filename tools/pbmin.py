"""Shrink a PB script for pasting into the game.

Takes the code between "/// Copy code from here" and "//Copy to here",
drops comments, indentation and blank lines (string and char literals are
kept as they are). Comments inside the "// ------- CONFIG -------" block
stay, so the settings remain explained in game. The result goes to the
clipboard (Windows) and to <script>.min.cs next to the source file.

    python tools/pbmin.py src/BastionCopterHUD/Program.cs
"""
import os, subprocess, sys

START, END = "/// Copy code from here", "//Copy to here"
CFG_START, CFG_END = "// ------- CONFIG -------", "// ----------------------"


def strip_code(src):
    """Remove // and /* */ comments outside literals; collapse spaces."""
    out, i, n = [], 0, len(src)
    while i < n:
        c = src[i]
        two = src[i:i + 2]
        if two == "//":
            while i < n and src[i] != "\n":
                i += 1
            continue
        if two == "/*":
            j = src.find("*/", i + 2)
            i = n if j < 0 else j + 2
            out.append(" ")
            continue
        if c == "@" and i + 1 < n and src[i + 1] == '"' or src[i:i + 3] in ('$@"', '@$"'):
            # verbatim string: "" is an escaped quote
            q = src.index('"', i)
            j = q + 1
            while True:
                if src[j] == '"' and src[j + 1:j + 2] == '"':
                    j += 2
                elif src[j] == '"':
                    break
                else:
                    j += 1
            out.append(src[i:j + 1]); i = j + 1
            continue
        if c in "\"'":
            j = i + 1
            while src[j] != c:
                j += 2 if src[j] == "\\" else 1
            out.append(src[i:j + 1]); i = j + 1
            continue
        if c in " \t":
            while i < n and src[i] in " \t":
                i += 1
            out.append(" ")
            continue
        out.append(c); i += 1
    lines = [l.strip() for l in "".join(out).split("\n")]
    return "\n".join(l for l in lines if l)


def main(path):
    text = open(path, encoding="utf-8").read()
    body = text.split(START, 1)[1].split(END, 1)[0]
    parts = []
    if CFG_START in body:
        pre, rest = body.split(CFG_START, 1)
        cfg, post = rest.split(CFG_END, 1)
        cfg = "\n".join(l.strip() for l in cfg.split("\n") if l.strip())
        parts = [strip_code(pre), CFG_START + "\n" + cfg + "\n" + CFG_END, strip_code(post)]
    else:
        parts = [strip_code(body)]
    result = "\n".join(p for p in parts if p) + "\n"
    dst = os.path.splitext(path)[0] + ".min.cs"
    open(dst, "w", encoding="utf-8", newline="\n").write(result)
    print("%s: %d -> %d chars (%d%%), saved %s" % (path, len(body), len(result), 100 * len(result) // len(body), dst))
    if os.name == "nt":
        subprocess.run(["clip"], input=result.encode("utf-16-le"), check=True)
        print("copied to clipboard")


if __name__ == "__main__":
    main(sys.argv[1])
