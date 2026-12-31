"""Shrink a PB script for pasting into the game.

Takes the code between "/// Copy code from here" and "//Copy to here",
drops comments, "readonly", line breaks and spaces that C# does not need (string and
char literals are kept as they are). Comments inside the "// ------- CONFIG -------" block
stay, so the settings remain explained in game. The result goes to the
clipboard (Windows) and to <script>.min.cs next to the source file.
Fields named _like_this, local variables, the methods, types and constants of the script (not those
in CONFIG) get short names (_a, _b, ... most used first); so do public fields of its classes,
when nothing in lib/*.xml has the same name; --no-rename keeps them.
--no-clip leaves the clipboard alone.

Modules: a script may be a "partial class Program" in several files. Every
other file that the .csproj next to the script compiles and that has the same
copy markers (such as ..\Modules\Service.cs) is put into the same text: its
CONFIG block below the one of the script, its code at the end.

    python tools/pbmin.py src/BastionCopterHUD/Program.cs
"""
import collections, os, re, string, subprocess, sys
import xml.etree.ElementTree as ET

START, END = "/// Copy code from here", "//Copy to here"
CFG_START, CFG_END = "// ------- CONFIG -------", "// ----------------------"
LIMIT = 100000      # characters, of the programmable block
LINE = 160          # a line is broken at the first chance after so many
LONG_LINE = 1000    # the same for a script that would not fit otherwise: clip makes two characters of every line break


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


METHOD = re.compile(r"([\w>\]])\s+([A-Za-z]\w*)\s*\(|([>\]])([A-Za-z]\w*)\s*\(")
WORD = re.compile(r"\w+$")
NOT_TYPES = {"return", "new", "else", "in", "out", "ref", "throw", "case", "await", "is", "as", "do", "public", "private", "protected",
             "internal", "static"}
# The game calls these, or they implement something of the framework.
KEEP = {"Program", "Main", "Save", "ToString", "Equals", "GetHashCode", "Compare", "CompareTo", "Dispose", "GetEnumerator", "MoveNext",
        "Reset"}


def script_methods(spans):
    """Methods that the script declares and never calls as obj.Name (that could be a member of the API)."""
    code = "".join(t if kind == "code" else '""' for kind, t in spans)
    found = set()
    for m in METHOD.finditer(code):
        name = m.group(2) or m.group(4)
        before = WORD.search(code, 0, m.end(1)) if m.group(2) else None
        if name in KEEP or name.startswith("_") or before and before.group(0) in NOT_TYPES:
            continue
        # override: the name belongs to the base class; public: it may implement an interface.
        start = max(code.rfind(ch, 0, m.start()) for ch in ";{}") + 1
        if re.search(r"\b(override|public)\b", code[start:m.end()]):
            continue
        i, depth = m.end(), 1
        while i < len(code) and depth:
            depth += {"(": 1, ")": -1}.get(code[i], 0)
            i += 1
        if re.match(r"\s*(\{|=>)", code[i:i + 40]):
            found.add(name)
    inside = " ".join(p for kind, t in spans for p in code_parts(kind, t))
    return {n for n in found if not re.search(r"\.\s*%s\b" % n, inside)}


TYPE = re.compile(r"\b(?:class|struct|enum)\s+([A-Za-z]\w+)")
CONST = re.compile(r"\b(?:const|static(?:\s+readonly)?)\s+[\w.]+(?:<[^=;(]*>)?(?:\[\])?\s*(?=\b[A-Za-z]\w*\s*=(?![=>]))")
CONST_NAME = re.compile(r"([A-Za-z]\w*)\s*=(?![=>])")


def script_names(src):
    """Types and constants that the script declares outside CONFIG and that never follow a dot (that could be a member of the API)."""
    if CFG_START in src:
        pre, rest = src.split(CFG_START, 1)
        cfg, post = rest.split(CFG_END, 1)
    else:
        pre, cfg, post = "", "", src
    code = "".join(t if kind == "code" else '""' for kind, t in code_spans(pre + "\n" + post))
    found = set(TYPE.findall(code))
    for m in CONST.finditer(code):
        i, depth, name = m.end(), 0, True       # const double A = 1, B = 2;
        while i < len(code) and code[i] != ";" or depth:
            if name:
                n = CONST_NAME.match(code, i)
                if not n:
                    break
                found.add(n.group(1))
                i, name = n.end(), False
                continue
            depth += {"(": 1, "{": 1, "[": 1, ")": -1, "}": -1, "]": -1}.get(code[i], 0)
            name = code[i] == "," and depth == 0
            i += 1
            while name and code[i].isspace():
                i += 1
    every = " ".join(p for kind, t in code_spans(src) for p in code_parts(kind, t))
    return {n for n in found if n not in KEEP and not n.startswith("_") and not re.search(r"\.\s*%s\b" % n, every)
            and not re.search(r"\b%s\b" % n, cfg)}


MEMBER = re.compile(r"\bpublic\s+(?:static\s+)?(?!class\b|struct\b|enum\b|override\b|const\b)[\w.]+(?:<[^=;(]*?>)?(?:\[\])?\s+(?=[A-Z]\w{3,}\b)([^;({]*)")
SYSTEM = {"Length", "Count", "Value", "HasValue", "Item1", "Item2", "Item3", "Item4", "Item5", "Item6", "Item7", "Item8", "Contains", "Clear",
          "Remove", "Insert", "Append", "Split", "Trim", "Format", "Parse", "Sort", "Capacity", "Message", "Values", "Keys", "Invoke", "Data", "Source"}


def api_names():
    """Every member name in the documentation of the game; None without it."""
    lib = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib")
    names = set()
    for f in os.listdir(lib) if os.path.isdir(lib) else []:
        if f.endswith(".xml"):
            names.update(re.findall(r"[.`]([A-Za-z]\w*)(?=[\"(`~])", open(os.path.join(lib, f), encoding="utf-8", errors="ignore").read()))
    return names or None


def script_members(spans, taken):
    """Public fields and properties of the classes of the script whose names nothing in the game has: they may be renamed after a dot too."""
    api = api_names()
    if api is None:
        return set()
    code = "".join(t if kind == "code" else '""' for kind, t in spans)
    found = set()
    for m in MEMBER.finditer(code):
        for part in m.group(1).split(","):
            n = re.match(r"\s*([A-Z]\w{3,})\s*(=|$)", part)
            if n:
                found.add(n.group(1))
    return found - api - SYSTEM - KEEP - taken


LOCAL = re.compile(r"(?<![\w.@])[a-z][A-Za-z0-9]{2,}\b")
KEYWORDS = set("""abstract add alias and ascending async await base bool break byte case catch char checked class const continue decimal default
delegate descending double dynamic else enum equals event explicit extern false finally fixed float for foreach from get global goto group
implicit int interface internal into join let lock long nameof namespace new not null object operator orderby out override params partial
private protected public readonly ref remove return sbyte sealed select set short sizeof stackalloc static string struct switch this throw
true try typeof uint ulong unchecked unsafe ushort using value var virtual void volatile when where while yield""".split())


def script_locals(spans):
    """Local variables and parameters: whatever begins with a small letter, is no word of C# and never follows a dot."""
    every = " ".join(p for kind, t in spans for p in code_parts(kind, t))
    return {n for n in LOCAL.findall(every) if n not in KEYWORDS and not re.search(r"\.\s*%s\b" % n, every)}


def rename_fields(src):
    spans = list(code_spans(src))
    methods = script_methods(spans) | script_names(src)
    methods |= script_locals(spans)
    members = script_members(spans, methods)
    field = re.compile("|".join([FIELD.pattern] + [r"(?<![\w.])%s(?!\w)" % n for n in sorted(methods)] + [r"\b%s\b" % n for n in sorted(members)]))
    count, dotted = collections.Counter(), set()
    for kind, t in spans:
        for part in code_parts(kind, t):
            count.update(field.findall(part))
            dotted.update(DOTTED.findall(part))
    # A name reached as obj._x may be a member of another class (or the API): keep it,
    # and never hand its spelling to another field.
    names = (nm for nm in short_names() if nm not in dotted)
    new = {}
    for old, _ in count.most_common():
        new[old] = old if old in dotted else next(names)
    sub = lambda t: field.sub(lambda m: new[m.group(0)], t)
    out = []
    for kind, t in spans:
        if kind == "code":
            t = sub(t)
        elif kind == "interp":
            t = HOLE.sub(lambda m: sub(m.group(0)), t)
        out.append(t)
    return "".join(out)


def glue(a, b):
    """Can two pieces of code stand side by side without a space?"""
    word = lambda c: c.isalnum() or c == "_"
    if word(a) and (word(b) or b == "."):
        return False        # "1 .": a number would swallow the dot
    if a == "." and b.isdigit():
        return False
    signs = "+-*/%&|^=<>!?:.~"
    if a in signs and b in signs:
        return b in "!~" or b in "+-" and a != b
    return True


def squeeze(src, line=LINE):
    """Drop the spaces and line breaks that C# does not need. No comments may be left in src."""
    out, width = [], 0
    last, gap = "", False       # last character written; a space or line break was left out after it

    def put(t):
        nonlocal last, width
        out.append(t)
        last = t[-1]
        width = len(t) - 1 - t.rfind("\n") if "\n" in t else width + len(t)

    def join(c):
        nonlocal gap
        if last and width > line and (gap or last in ";{}"):
            put("\n")
        elif gap and last and last != "\n" and not glue(last, c):
            put(" ")
        gap = False

    for kind, t in code_spans(src):
        if kind != "code":
            join(t[0])
            put(t)
            continue
        if re.search(r"^\s*#", t, re.M):
            sys.exit("pbmin: a line with # (preprocessor) cannot be squeezed")
        # Only the compiler on the PC needs it. CONFIG does not come through here.
        t = re.sub(r"\breadonly\s+", "", t)
        for piece in re.findall(r"\s+|\w+|[^\w\s]", t):
            if piece.isspace():
                gap = True
                continue
            join(piece[0])
            put(piece)
    return "".join(out)


def body_of(path):
    """The code between the copy markers as (before CONFIG, CONFIG, after it); None without markers."""
    text = open(path, encoding="utf-8").read()
    if START not in text:
        return None
    body = text.split(START, 1)[1].split(END, 1)[0]
    if CFG_START not in body:
        return "", "", body
    pre, rest = body.split(CFG_START, 1)
    cfg, post = rest.split(CFG_END, 1)
    return pre, "\n".join(re.sub(r";\s{2,}//", "; //", l.strip()) for l in cfg.split("\n") if l.strip()), post


def modules(path):
    """The other files with copy markers that the project next to the script compiles."""
    folder = os.path.dirname(os.path.abspath(path))
    found = []
    for name in sorted(os.listdir(folder)):
        if not name.endswith(".csproj"):
            continue
        for e in ET.parse(os.path.join(folder, name)).getroot().iter():
            if e.tag.split("}")[-1] != "Compile" or not e.get("Include"):
                continue
            f = os.path.normpath(os.path.join(folder, e.get("Include").replace("\\", os.sep)))
            if os.path.normcase(f) == os.path.normcase(os.path.abspath(path)) or f in found:
                continue
            if not os.path.isfile(f):
                sys.exit("pbmin: %s names a file that is not there: %s" % (name, f))
            if body_of(f):
                found.append(f)
    return found


def pasted(text):
    """Characters the game gets from the clipboard: clip makes CR LF of every line break, and C# counts UTF-16 units."""
    return len(text.encode("utf-16-le")) // 2 + text.count("\n")


def main(path, rename=True, clip=True):
    extra = modules(path)
    bodies = [body_of(p) for p in [path] + extra]
    if bodies[0] is None:
        sys.exit("pbmin: no copy markers in " + path)
    # What does not fit gets longer lines, then CONFIG blocks of the modules without comments, then these as code like
    # any other, with short names, still before the code that may start with their values: the CONFIG of the script itself stays.
    for line, bare, fold in ((LINE, False, False), (LONG_LINE, False, False), (LONG_LINE, True, False), (LONG_LINE, True, True)):
        cfg = "\n".join(strip_code(b[1]) if bare and i else b[1] for i, b in enumerate(bodies) if b[1] and not (fold and i))
        parts = [squeeze(strip_code("\n".join(b[0] for b in bodies)), line)]
        if cfg:
            parts.append(CFG_START + "\n" + cfg + "\n" + CFG_END)
        parts.append(squeeze(strip_code("\n".join([b[1] for b in bodies[1:] if fold] + [b[2] for b in bodies])), line))
        result = "\n".join(p for p in parts if p) + "\n"
        if rename:
            result = rename_fields(result)
        if pasted(result) <= LIMIT:
            break
    dst = os.path.splitext(path)[0] + ".min.cs"
    open(dst, "w", encoding="utf-8", newline="\n").write(result)
    before = sum(len(x) for b in bodies for x in b)
    print("%s: %d -> %d chars (%d%%), saved %s" % (path, before, len(result), 100 * len(result) // before, dst))
    for f in extra:
        print("  with module " + os.path.relpath(f))
    if pasted(result) > LIMIT:
        sys.exit("pbmin: TOO LONG for the programmable block, %d characters over %d; not copied" % (pasted(result) - LIMIT, LIMIT))
    if clip and os.name == "nt":
        subprocess.run(["clip"], input=result.encode("utf-16-le"), check=True)
        print("copied to clipboard")


if __name__ == "__main__":
    main(sys.argv[1], "--no-rename" not in sys.argv[2:], "--no-clip" not in sys.argv[2:])
