"""Shrink a PB script for pasting into the game.

Takes the code between "/// Copy code from here" and "//Copy to here",
drops comments, indentation and blank lines (string and char literals are
kept as they are). Comments inside the "// ------- CONFIG -------" block
stay, so the settings remain explained in game. The result goes to the
clipboard (Windows) and to <script>.min.cs next to the source file.
Fields named _like_this get short names (_a, _b, ... most used first);
--no-rename keeps them.

    python tools/pbmin.py src/BastionCopterHUD/Program.cs
"""
import collections, os, re, string, subprocess, sys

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


def code_spans(src):
    """Yield (kind, text): "code", "lit" (string / char literal, comment) or
    "interp" ($"..." - only the {expressions} in it are code)."""
    i, n, start = 0, len(src), 0
    while i < n:
        c, two = src[i], src[i:i + 2]
        j, kind = -1, "lit"
        if two == "//":
            j = src.find("\n", i)
            j = n if j < 0 else j
        elif two == "/*":
            j = src.find("*/", i + 2)
            j = n if j < 0 else j + 2
        elif c == "@" and src[i + 1:i + 2] == '"' or src[i:i + 3] in ('$@"', '@$"'):
            kind = "interp" if "$" in src[i:i + 2] else "lit"
            j = src.index('"', i) + 1
            while not (src[j] == '"' and src[j + 1:j + 2] != '"'):
                j += 2 if src[j] == '"' else 1
            j += 1
        elif c in "\"'" or two == '$"':
            kind = "interp" if c == "$" else "lit"
            q = src[i + 1] if c == "$" else c
            j = i + (2 if c == "$" else 1)
            while src[j] != q:
                j += 2 if src[j] == "\\" else 1
            j += 1
        if j < 0:
            i += 1
            continue
        if start < i:
            yield "code", src[start:i]
        yield kind, src[i:j]
        i = start = j
    if start < n:
        yield "code", src[start:]


FIELD = re.compile(r"(?<![\w.])_[A-Za-z]\w*")
DOTTED = re.compile(r"\.\s*(_[A-Za-z]\w*)")
HOLE = re.compile(r"(?<!\{)\{(?!\{)[^{}\"]*\}")   # {expression} in $"...", not {{


def short_names():
    first = string.ascii_letters
    for a in first:
        yield "_" + a
    for a in first:
        for b in first + string.digits:
            yield "_" + a + b


def code_parts(kind, t):
    """The pieces of a span that are code."""
    if kind == "code":
        return [t]
    if kind == "interp":
        return HOLE.findall(t)
    return []


def rename_fields(src):
    spans = list(code_spans(src))
    count, dotted = collections.Counter(), set()
    for kind, t in spans:
        for part in code_parts(kind, t):
            count.update(FIELD.findall(part))
            dotted.update(DOTTED.findall(part))
    # A name reached as obj._x may be a member of another class (or the API): keep it,
    # and never hand its spelling to another field.
    names = (nm for nm in short_names() if nm not in dotted)
    new = {}
    for old, _ in count.most_common():
        new[old] = old if old in dotted else next(names)
    sub = lambda t: FIELD.sub(lambda m: new[m.group(0)], t)
    out = []
    for kind, t in spans:
        if kind == "code":
            t = sub(t)
        elif kind == "interp":
            t = HOLE.sub(lambda m: sub(m.group(0)), t)
        out.append(t)
    return "".join(out)


def main(path, rename=True):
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
    if rename:
        result = rename_fields(result)
    dst = os.path.splitext(path)[0] + ".min.cs"
    open(dst, "w", encoding="utf-8", newline="\n").write(result)
    print("%s: %d -> %d chars (%d%%), saved %s" % (path, len(body), len(result), 100 * len(result) // len(body), dst))
    if os.name == "nt":
        subprocess.run(["clip"], input=result.encode("utf-16-le"), check=True)
        print("copied to clipboard")


if __name__ == "__main__":
    main(sys.argv[1], "--no-rename" not in sys.argv[2:])
