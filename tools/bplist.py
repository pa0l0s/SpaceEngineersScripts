"""Turn a blueprint into the block list for the welder drone.

Reads the blueprint and the block definitions of the game, puts the list on
the clipboard (Windows) and saves it as <name>.blocks.txt in the folder of
the blueprint. Paste it into the Custom Data of the programmable block that
stands next to the projector.

    python tools/bplist.py "Space Hydro Minner" "Large BP Station"
    python tools/bplist.py "Space Hydro Minner"
    python tools/bplist.py path/to/bp.sbc --no-clip

The second blueprint is the station, with the projector already set to the
place where the ship will grow. Then the list also has the order of building:
every block has something to hang on and a free way for the drone. Without the
station the programmable block finds an order by itself, and may wall some
blocks in. A station blueprint with another ship in the projector gives a
warning and is used all the same, with the offset it has; when the ship does
not fit there, the list comes without the order.

The list, one record a line, numbers in cells of the grid of the blueprint,
counted from the position of the first block (the projector does the same):

    WDL1|name|Large or Small|number of blocks
    C|component,component,...
    T|type/subtype|recipe as component*count,... in welding order|number of the component in the recipe that makes the block work
    B|type;position;lowest cell;highest cell;forward up;blocks it can hang on
    O|block;cell to weld;side the drone comes from          (in the order of building, only with a station)
    E|number of blocks

Types and blocks are numbered from 0 in the order of their lines. "Hang on"
means that the mount points of both touch, as in the game.
Only the first grid counts, the game projects no other. Grids stored inside
projectors are skipped.
"""
import collections, glob, itertools, math, os, re, subprocess, sys
import xml.etree.ElementTree as ET

XSI = "{http://www.w3.org/2001/XMLSchema-instance}type"
BLUEPRINTS = os.path.expandvars(r"%APPDATA%\SpaceEngineers\Blueprints\local")
CONTENT = os.environ.get("SE_CONTENT", r"C:\Program Files (x86)\Steam\steamapps\common\SpaceEngineers\Content")
LIMIT = 100000      # characters of Custom Data

DIRS = {"Forward": (0, 0, -1), "Backward": (0, 0, 1), "Up": (0, 1, 0), "Down": (0, -1, 0), "Left": (-1, 0, 0), "Right": (1, 0, 0)}
# Side: rows for x and y of a mount point, corner of the block it starts from, outward normal.
# From MyCubeBlockDefinition.m_mountPointTransforms and m_mountPointWallOffsets.
SIDES = {
    "Right":  ((0, 0, -1), (0, 1, 0), (1, 0, 1), (1, 0, 0)),
    "Top":    ((1, 0, 0), (0, 0, -1), (0, 1, 1), (0, 1, 0)),
    "Front":  ((-1, 0, 0), (0, 1, 0), (1, 0, 0), (0, 0, -1)),
    "Left":   ((0, 0, 1), (0, 1, 0), (0, 0, 0), (-1, 0, 0)),
    "Bottom": ((1, 0, 0), (0, 0, 1), (0, 0, 0), (0, -1, 0)),
    "Back":   ((1, 0, 0), (0, 1, 0), (0, 0, 1), (0, 0, 1)),
}
SIDE_SIZE = {"Right": (2, 1), "Left": (2, 1), "Top": (0, 2), "Bottom": (0, 2), "Front": (0, 1), "Back": (0, 1)}


def fail(text):
    sys.exit("BLAD: " + text)


def vec(e, cast=int, default=None):
    """x, y, z as attributes, or X, Y, Z as elements: the game writes both."""
    if e is None:
        return default
    return tuple(cast(e.get(k) or e.findtext(k.upper()) or 0) for k in "xyz")


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def add(a, b):
    return tuple(x + y for x, y in zip(a, b))


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def load_defs(wanted):
    """(type, subtype) -> definition, only for the wanted ones."""
    defs = {}
    for path in glob.glob(os.path.join(CONTENT, "Data", "CubeBlocks", "**", "*.sbc"), recursive=True):
        for d in ET.parse(path).getroot().iter("Definition"):
            key = (short(d.findtext("Id/TypeId") or ""), d.findtext("Id/SubtypeId") or "")
            if key in wanted:
                defs[key] = read_def(d)
    return defs


def short(type_id):
    return type_id.replace("MyObjectBuilder_", "")


def read_def(d):
    size = vec(d.find("Size"), default=(1, 1, 1))
    center = vec(d.find("Center"), default=tuple((s - 1) // 2 for s in size))      # as in MyCubeBlockDefinition.Init
    parts = [(c.get("Subtype"), int(c.get("Count"))) for c in d.findall("Components/Component")]
    crit = d.find("CriticalComponent")
    at = 0
    if crit is not None:
        same = [i for i, p in enumerate(parts) if p[0] == crit.get("Subtype")]
        if same:        # a few blocks of the game name one that is not there: the last one, like the game
            at = same[min(int(crit.get("Index", 0)), len(same) - 1)]
    return {"size": size, "center": center, "parts": parts, "crit": at, "mounts": read_mounts(d.find("MountPoints"), size),
            "building": d.find("BuildProgressModels/Model/MountPoints") is not None}


def read_mounts(e, size):
    """Mount points as (lowest corner, highest corner, normal, exclusion mask, properties mask) in the block, one cell = 1."""
    if e is None:       # none given: every side holds in full
        points = [(s, 0, 0, size[a], size[b], 0, 0) for s, (a, b) in SIDE_SIZE.items()]
    else:
        points = [(p.get("Side", "Front"), *(float(p.get(k, 0)) for k in ("StartX", "StartY", "EndX", "EndY")),
                   int(p.get("ExclusionMask", 0)), int(p.get("PropertiesMask", 0)))
                  for p in e.findall("MountPoint") if p.get("Enabled", "true").lower() == "true"]
    out = []
    for side, x0, y0, x1, y1, exclude, props in points:
        rx, ry, corner, normal = SIDES[side]
        ends = [tuple(x * rx[i] + y * ry[i] + corner[i] * size[i] for i in range(3)) for x, y in ((x0, y0), (x1, y1))]
        out.append((tuple(map(min, *ends)), tuple(map(max, *ends)), normal, exclude, props))
    return out


class Block:
    def __init__(self, e, d, key):
        o = e.find("BlockOrientation")
        self.fwd, self.up = (o.get("Forward", "Forward"), o.get("Up", "Up")) if o is not None else ("Forward", "Up")
        f, u = DIRS[self.fwd], DIRS[self.up]
        self.key, self.d = key, d
        self.axes = (cross(f, u), u, tuple(-x for x in f))      # x, y, z of the block in the grid
        self.lo = vec(e.find("Min"), default=(0, 0, 0))
        corners = [self.turn(sub(c, d["center"])) for c in itertools.product(*((0, s - 1) for s in d["size"]))]
        low = tuple(map(min, *corners)) if len(corners) > 1 else corners[0]
        high = tuple(map(max, *corners)) if len(corners) > 1 else corners[0]
        self.pos = sub(self.lo, low)
        self.hi = add(self.pos, high)

    def turn(self, v):
        return tuple(sum(v[k] * self.axes[k][i] for k in range(3)) for i in range(3))

    def cells(self):
        return itertools.product(*(range(a, b + 1) for a, b in zip(self.lo, self.hi)))

    def mounts(self):
        """In the grid; cell p takes p-0.5 to p+0.5."""
        c = add(self.d["center"], (0.5, 0.5, 0.5))
        for a, b, n, exclude, props in self.d["mounts"]:
            p, q = (add(self.turn(sub(x, c)), self.pos) for x in (a, b))
            yield tuple(map(min, p, q)), tuple(map(max, p, q)), self.turn(n), exclude, props


def holds(a, b):
    """Do the mount points of two blocks touch, on a surface and not only on an edge?"""
    for lo, hi, n, exclude, props in a.mounts():
        axis = next(i for i in range(3) if n[i])
        for lo2, hi2, n2, exclude2, props2 in b.mounts():
            if any(n[i] != -n2[i] for i in range(3)) or abs(lo[axis] - lo2[axis]) > 0.01 or exclude & props2 or exclude2 & props:
                continue
            if all(min(hi[i], hi2[i]) - max(lo[i], lo2[i]) > 0.01 for i in range(3) if i != axis):
                return True
    return False


def neighbours(blocks):
    owner = {}
    for i, b in enumerate(blocks):
        for c in b.cells():
            if c in owner:
                fail("bloki %d i %d zajmuja te sama komorke %s" % (owner[c], i, c))
            owner[c] = i
    near = [set() for _ in blocks]
    for i, b in enumerate(blocks):
        for c in b.cells():
            for n in DIRS.values():
                j = owner.get(add(c, n), i)
                if j > i and j not in near[i] and holds(b, blocks[j]):
                    near[i].add(j)
                    near[j].add(i)
    return near


def groups(near):
    """Sets of blocks that hang together, the biggest first."""
    left, out = set(range(len(near))), []
    while left:
        todo, seen = [min(left)], set()
        while todo:
            i = todo.pop()
            if i not in seen:
                seen.add(i)
                todo += near[i] - seen
        left -= seen
        out.append(seen)
    return sorted(out, key=len, reverse=True)


def read_blueprint(path):
    root = ET.parse(path).getroot()
    grids = root.findall("./ShipBlueprints/ShipBlueprint/CubeGrids/CubeGrid")
    if not grids:
        fail("nie ma statku w " + path)
    found = [(e, (short(e.get(XSI, "CubeBlock")), e.findtext("SubtypeName") or "")) for e in grids[0].find("CubeBlocks")]
    defs = load_defs({k for _, k in found})
    unknown = sorted({"/".join(k) for _, k in found if k not in defs})
    if unknown:
        fail("nie znam blokow (mod?): " + ", ".join(unknown))
    return grids, [Block(e, defs[k], k) for e, k in found]


def turned(rot):
    """Rows for x, y, z after the rotation of the projector, in steps of 90 degrees: roll, then pitch, then yaw."""
    (cy, sy), (cp, sp), (cr, sr) = [(round(math.cos(a * math.pi / 2)), round(math.sin(a * math.pi / 2))) for a in rot]
    def one(v):
        x, y, z = v[0] * cr - v[1] * sr, v[0] * sr + v[1] * cr, v[2]
        y, z = y * cp - z * sp, y * sp + z * cp
        return x * cy + z * sy, y, z * cy - x * sy
    return [one(v) for v in ((1, 0, 0), (0, 1, 0), (0, 0, 1))]


def mark(e):
    """What a block of a blueprint is and how it stands."""
    o = e.find("BlockOrientation")
    turn = (o.get("Forward", "Forward"), o.get("Up", "Up")) if o is not None else ("Forward", "Up")
    return ((short(e.get(XSI, "CubeBlock")), e.findtext("SubtypeName") or ""), vec(e.find("Min"), default=(0, 0, 0))) + turn


def station_cells(path, blocks):
    """Cells of the station, and the blocks of the ship that hang on it; both as if the station stood in the grid of the ship."""
    grids, own = read_blueprint(path)
    found = [(e, b) for e, b in zip(grids[0].find("CubeBlocks"), own) if b.key[0] == "Projector"]
    if len(found) != 1:
        fail("stacja ma miec jeden projektor, ma %d" % len(found))
    e, projector = found[0]
    ship = e.find("ProjectedGrids/MyObjectBuilder_CubeGrid")
    if ship is None:
        ship = next(iter(e.find("ProjectedGrids") if e.find("ProjectedGrids") is not None else []), e.find("ProjectedGrid"))
    # The same blocks in the same places, counted from the first one: an older version of the ship may have as many blocks.
    shown = [mark(e) for e in ship.find("CubeBlocks")] if ship is not None else []
    wanted = [(b.key, b.lo, b.fwd, b.up) for b in blocks]
    shown, wanted = ([(k, sub(lo, v[0][1]), f, u) for k, lo, f, u in v] for v in (shown, wanted))
    old = ""
    if shown[:1] != wanted[:1] or collections.Counter(shown) != collections.Counter(wanted):
        extra = sum((collections.Counter(wanted) - collections.Counter(shown)).values())
        old = "inna wersje statku (rozni sie %d blokow)" % max(extra, 1) if shown else "pusty projektor"
    offset, rot = (vec(e.find(k), default=(0, 0, 0)) for k in ("ProjectionOffset", "ProjectionRotation"))
    if old:         # the station itself is still good, only the place of the ship is a guess
        print("UWAGA: blueprint stacji ma %s; plan liczony dla przesuniecia z tego blueprintu: %s, obrot %s" % (old, offset, rot))
    rows = turned(rot)
    zero, at, axes = blocks[0].pos, projector.pos, projector.axes      # kept: the projector itself is turned below

    def back(v, point=True):
        """From the grid of the station: axes of the projector, offset, rotation, first block."""
        d = sub(v, at) if point else v
        d = tuple(sum(d[i] * a[i] for i in range(3)) for a in axes)
        d = add(d, offset) if point else d
        d = tuple(sum(d[i] * a[i] for i in range(3)) for a in rows)
        return add(d, zero) if point else d

    cells = {back(c) for b in own for c in b.cells()}
    clash = [i for i, b in enumerate(blocks) if any(c in cells for c in b.cells())]
    if clash:
        fail("statek nachodzi na stacje, zmien offset projektora: " + ", ".join("/".join(blocks[i].key) for i in clash[:5]))
    for b in own:                       # the station turned into the grid of the ship, for its mount points
        b.pos, b.axes = back(b.pos), tuple(back(a, False) for a in b.axes)
        ends = [back(b.lo), back(b.hi)]
        b.lo, b.hi = tuple(map(min, *ends)), tuple(map(max, *ends))
    return cells, [i for i, b in enumerate(blocks) if any(holds(b, o) for o in own)]


def plan(blocks, near, station, starts, clear=1):
    """The order of building: takes the finished ship apart, always a block the drone can get to and that nothing else needs.

    Blocks far from the station go first, so the ship is built away from it. Returns (order, blocks that have no way).
    """
    taken = {c: i for i, b in enumerate(blocks) for c in b.cells()}
    taken.update((c, -1) for c in station)
    low, high = (tuple(map(f, zip(*taken))) for f in (min, max))
    ship = [tuple(map(f, zip(*(getattr(b, k) for b in blocks)))) for f, k in ((min, "lo"), (max, "hi"))]
    axis = max(range(3), key=lambda i: ship[1][i] - ship[0][i])
    first = blocks[starts[0]].lo[axis]
    far = lambda i: max(abs(blocks[i].lo[axis] - first), abs(blocks[i].hi[axis] - first))

    def free(c, d):
        side = [v for v in ((1, 0, 0), (0, 1, 0), (0, 0, 1)) if not any(x and y for x, y in zip(v, d))]
        steps = range(-clear, clear + 1)
        around = [tuple(side[0][k] * i + side[1][k] * j for k in range(3)) for i in steps for j in steps]
        c = add(c, d)
        while all(low[k] <= c[k] <= high[k] for k in range(3)):
            if any(add(c, a) in taken for a in around):
                return False
            c = add(c, d)
        return True

    def way(i):
        b = blocks[i]
        away = 1 if b.lo[axis] + b.hi[axis] >= 2 * first else -1
        for name, d in sorted(DIRS.items(), key=lambda x: -x[1][axis] * away):
            k = next(k for k in range(3) if d[k])
            for c in b.cells():
                if c[k] == (b.hi if d[k] > 0 else b.lo)[k] and free(c, d):
                    return c, name
        return None

    def needed(i):
        """Would something fall off without it?"""
        seen, todo = {i}, [j for j in starts if j in left and j != i]
        while todo:
            j = todo.pop()
            if j not in seen:
                seen.add(j)
                todo += [n for n in near[j] if n in left and n not in seen]
        return len(seen) < len(left)

    left, order = set(range(len(blocks))), []
    while left:
        for i in sorted(left, key=lambda i: (-far(i), -i)):
            w = way(i)
            if w and (len(left) == 1 or not needed(i)):
                break
        else:
            return order[::-1], sorted(left)
        order.append((i,) + w)
        left.remove(i)
        for c in blocks[i].cells():
            del taken[c]
    return order[::-1], []


def make_list(name, size, blocks, near, order=()):
    types = list(dict.fromkeys(b.key for b in blocks))
    comps = list(dict.fromkeys(p for b in blocks for p, _ in b.d["parts"]))
    of = {b.key: b.d for b in blocks}
    text = lambda v: ",".join(map(str, v))
    zero = blocks[0].pos
    out = ["WDL1|%s|%s|%d" % (re.sub(r"[|\r\n]", " ", name), size, len(blocks)), "C|" + ",".join(comps)]
    for t in types:
        out.append("T|%s|%s|%d" % ("/".join(t), ",".join("%d*%d" % (comps.index(p), n) for p, n in of[t]["parts"]), of[t]["crit"]))
    for i, b in enumerate(blocks):
        out.append("B|" + ";".join([str(types.index(b.key))] + [text(sub(v, zero)) for v in (b.pos, b.lo, b.hi)]
                                   + [b.fwd + " " + b.up, text(sorted(near[i]))]))
    out += ["O|%d;%s;%s" % (i, text(sub(c, zero)), d) for i, c, d in order]
    out.append("E|%d" % len(blocks))
    return "\n".join(out)


def summary(blocks):
    data = {}
    for d in ET.parse(os.path.join(CONTENT, "Data", "Components.sbc")).getroot().iter("Component"):
        data[d.findtext("Id/SubtypeId")] = float(d.findtext("Mass")), float(d.findtext("Volume"))
    need = collections.Counter()
    for b in blocks:
        for p, n in b.d["parts"]:
            need[p] += n
    print("komponenty: %.1f t, %.0f l" % (sum(data[p][0] * n for p, n in need.items()) / 1000, sum(data[p][1] * n for p, n in need.items())))
    for p, n in need.most_common():
        print("  %-22s %6d" % (p, n))


def find(arg):
    path = arg if arg.lower().endswith(".sbc") else os.path.join(BLUEPRINTS, arg, "bp.sbc")
    if not os.path.isfile(path):
        fail("nie ma pliku " + path)
    return path


def main(arg, station, clip):
    path = find(arg)
    folder = os.path.dirname(os.path.abspath(path))
    name = os.path.basename(folder)
    grids, blocks = read_blueprint(path)
    size = grids[0].findtext("GridSizeEnum") or "Large"
    near = neighbours(blocks)
    parts = groups(near)
    low, high = tuple(map(min, zip(*(b.lo for b in blocks)))), tuple(map(max, zip(*(b.hi for b in blocks))))
    print("%s: %d blokow, siatka %s, %s komorek" % (name, len(blocks), size, " x ".join(str(b - a + 1) for a, b in zip(low, high))))
    summary(blocks)
    if len(grids) > 1:
        print("UWAGA: %d siatek, projektor pokaze tylko pierwsza" % len(grids))
    if len(parts) > 1:
        print("UWAGA: %d blokow nie trzyma sie reszty statku: " % sum(map(len, parts[1:]))
              + ", ".join("%d %s" % (i, "/".join(blocks[i].key)) for p in parts[1:] for i in sorted(p))[:400])
    odd = sorted({"/".join(b.key) for b in blocks if b.d["building"]})
    if odd:
        print("UWAGA: w trakcie budowy maja inne mocowania: " + ", ".join(odd))
    order = []
    if station:
        path = find(station)
        try:
            cells, starts = station_cells(path, blocks)
            if not starts:
                fail("statek nie dotyka stacji mocowaniem, zmien offset projektora")
            print("trzyma sie stacji: " + ", ".join("%d %s" % (i, "/".join(blocks[i].key)) for i in starts))
        except SystemExit as e:         # the list is good without the station, only the order is missing
            print("UWAGA: lista bez planu budowy, kolejnosc ulozy skrypt stacji. " + str(e).replace("BLAD: ", "Powod: "))
            starts = []
        order, walled = plan(blocks, near, cells, starts) if starts and len(parts) == 1 else ([], [])
        if walled:
            print("UWAGA: bez planu, nie ma dojscia do %d blokow: " % len(walled) + ", ".join("/".join(blocks[i].key) for i in walled[:8]))
            order = []
        elif order:
            print("plan budowy: %d blokow, kazdy ma dojscie; pierwszy %d %s" % (len(order), order[0][0], "/".join(blocks[order[0][0]].key)))
    text = make_list(name, size, blocks, near, order)
    if len(text) > LIMIT:
        fail("lista ma %d znakow, Custom Data miesci %d" % (len(text), LIMIT))
    out = os.path.join(folder, name + ".blocks.txt")
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("lista: %d znakow, zapisana w %s" % (len(text), out))
    if clip and os.name == "nt":
        subprocess.run(["clip"], input=text.encode("utf-16-le"), check=True)
        print("skopiowana do schowka")


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if a != "--no-clip"]
    if len(args) not in (1, 2):
        sys.exit(__doc__)
    main(args[0], args[1] if len(args) > 1 else None, "--no-clip" not in sys.argv)
