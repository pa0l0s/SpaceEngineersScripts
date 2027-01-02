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
    T|type/subtype|recipe as component*count,... in welding order|number of the component in the recipe that makes the block work|sides
    A|axis of the ship: 0 = x, 1 = y, 2 = z|a cell on it       (the ship is built from there outwards)
    B|type;position;lowest cell;highest cell;forward up;blocks it can hang on
    O|block;cell to weld;side the drone comes from          (in the order of building, only with a station)
    E|number of blocks

Sides: rank*gap for Right, Left, Up, Down, Backward, Forward of the block.
Rank 0 = the best side to weld it from, 3 = the last one, 9 = never. Gap = how
far behind the edge of its cells the model begins while it is built, in 10 cm.
Types and blocks are numbered from 0 in the order of their lines. "Hang on"
means that the mount points of both touch, as in the game.
Only the first grid counts, the game projects no other. Grids stored inside
projectors are skipped.
"""
import collections, glob, itertools, math, os, re, struct, subprocess, sys
import xml.etree.ElementTree as ET

XSI = "{http://www.w3.org/2001/XMLSchema-instance}type"
BLUEPRINTS = os.path.expandvars(r"%APPDATA%\SpaceEngineers\Blueprints\local")
CONTENT = os.environ.get("SE_CONTENT", r"C:\Program Files (x86)\Steam\steamapps\common\SpaceEngineers\Content")
LIMIT = 64000       # characters of Custom Data: the game cuts the rest off without a word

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
WAYS = [DIRS[k] for k in ("Right", "Left", "Up", "Down", "Backward", "Forward")]      # order of the sides in the list
NEVER, FAR = 9, 6   # rank of a side that does not work; gap in 10 cm that the welder still reaches from outside the cell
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
    mounts = read_mounts(d.find("MountPoints"), size)
    return {"size": size, "center": center, "parts": parts, "crit": at, "mounts": mounts,
            "sides": rank_sides(short(d.findtext("Id/TypeId") or ""), size, {m[2] for m in mounts}, read_gaps(d, size)),
            "building": d.find("BuildProgressModels/Model/MountPoints") is not None}


def model_box(name):
    """The bounding box in a model file of the game, in metres: x, y, z of the lowest and of the highest corner."""
    try:
        with open(os.path.join(CONTENT, *name.replace("\\", "/").split("/")), "rb") as f:
            data = f.read()
        def text(p):
            n = shift = 0
            while True:
                c = data[p]
                p, n, shift = p + 1, n | (c & 127) << shift, shift + 7
                if c < 128:
                    return data[p:p + n], p + n
        def number(p):
            return struct.unpack_from("<i", data, p)[0], p + 4
        n, p = number(text(0)[1])           # first a list of texts, then the parts of the file and where they are
        for _ in range(n):
            p = text(p)[1]
        n, p = number(p)
        for _ in range(n):
            tag, p = text(p)
            at, p = number(p)
            if tag == b"BoundingBox":
                return struct.unpack_from("<6f", data, text(at)[1])
    except (OSError, IndexError, struct.error):
        pass
    return None


def read_gaps(d, size):
    """For every side: how far behind the edge of the cells the model begins while the block is built, in 10 cm. No model = 0."""
    cell = 2.5 if d.findtext("CubeSize", "Large") == "Large" else 0.5
    half = [s * cell / 2 for s in size]
    move = vec(d.find("ModelOffset"), float, (0, 0, 0))
    names = [m.get("File") for m in d.findall("BuildProgressModels/Model") if m.get("File")] or [d.findtext("Model") or ""]
    boxes = [b for b in map(model_box, names) if b]
    gap = lambda b, i: half[i // 2] - b[3 + i // 2] - move[i // 2] if i % 2 == 0 else half[i // 2] + b[i // 2] + move[i // 2]
    return [max(0, round(10 * max(gap(b, i) for b in boxes))) if boxes else 0 for i in range(6)]


def rank_sides(kind, size, mounts, gaps):
    """(rank, gap) for the six sides of a block, the lowest rank is the best side to weld it from."""
    front, up = DIRS["Forward"], DIRS["Up"]
    only = {"LargeGatlingTurret": up, "LargeMissileTurret": up, "CameraBlock": up if mounts == {DIRS["Down"]} else front}.get(kind)
    out = []
    for d, gap in zip(WAYS, gaps):
        foot = tuple(-x for x in d) in mounts
        if only:
            rank = 0 if d == only else NEVER
        elif kind == "Drill" and d == front:                # the head is a separate part, there is nothing to weld
            rank = NEVER
        elif d == front and kind in ("Thrust", "ShipConnector", "ShipWelder", "ShipGrinder"):
            rank = 0                                        # the player has to keep that side free anyway
        elif kind == "LandingGear" and foot and d not in mounts or len(mounts) == 1 and foot:
            rank = 0                                        # away from the only thing that holds it
        elif gap > (FAR if kind == "CubeBlock" else 2 * FAR):
            rank = 3                                        # a flat thing at the far side of its cell
        else:                                               # a side of armour without mount points is a slope
            rank = 2 if kind == "CubeBlock" and d not in mounts else 1
        out.append((rank, gap))
    return out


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


def find_axis(blocks):
    """The long axis of the ship: (0, 1 or 2; a cell on it). It runs through the middle of the biggest blocks."""
    low, high = tuple(map(min, zip(*(b.lo for b in blocks)))), tuple(map(max, zip(*(b.hi for b in blocks))))
    # Of the longest side and those at most one cell shorter: the one along which the pilot looks.
    ahead = collections.Counter(next(i for i in range(3) if round(b.turn(DIRS["Forward"])[i])) for b in blocks if b.key[0] in ("Cockpit", "RemoteControl"))
    longest = max(high[i] - low[i] for i in range(3))
    axis = max((i for i in range(3) if high[i] - low[i] >= longest - 1), key=lambda i: (ahead[i], high[i] - low[i]))
    others = [i for i in range(3) if i != axis]
    votes = collections.Counter()
    for b in blocks:
        size = [q - p + 1 for p, q in zip(b.lo, b.hi)]
        if min(size[i] for i in others) >= 3:
            votes[tuple((b.lo[i] + b.hi[i]) // 2 for i in others)] += size[0] * size[1] * size[2]
    middle = [(low[i] + high[i]) / 2 for i in others]
    # Only near the middle: a pair of turrets on the wings is no axis.
    near = {c: n for c, n in votes.items() if all(abs(c[k] - middle[k]) <= (high[i] - low[i] + 1) / 6 for k, i in enumerate(others))}
    best = max(near, key=lambda c: (near[c], -sum(abs(x - m) for x, m in zip(c, middle)))) if near else tuple(map(int, map(math.floor, middle)))
    cell = list(blocks[0].pos)
    for k, i in enumerate(others):
        cell[i] = best[k]
    return axis, tuple(cell)


# The lanes the drone fits in, best first: (is the first layer a hole for the welder alone, room the drone needs on both other axes).
# 0 = on both sides, 1 or -1 = only on that one: the drone then keeps 0.8 m away from the wall on the other side, as in Service.cs.
LANES = [(False, 0, 0), (True, 0, 0)] + [(False, a, b) for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1))]


def plan(blocks, near, station, starts, axis, center):
    """The order of building: takes the finished ship apart, always a block the drone can get to and that nothing else needs.

    The blocks far from the long axis go first, so the ship is built along the axis and then layer by layer outwards.
    Returns (order, blocks that have no way: they are in the order too, for the player).
    """
    taken = {c for b in blocks for c in b.cells()} | set(station)
    low, high = (tuple(map(f, zip(*taken))) for f in (min, max))
    others = [i for i in range(3) if i != axis]
    off = lambda c: max(abs(c[i] - center[i]) for i in others)
    first = blocks[starts[0]].lo[axis]
    rank = []
    for i, b in enumerate(blocks):
        r = [off(c) for c in b.cells()]
        rank.append((-min(r), -max(r), -max(abs(b.lo[axis] - first), abs(b.hi[axis] - first)), -i))

    def lane(c, d, hole, *room):
        """The box of cells that has to be free, None = it ends at once."""
        k = next(k for k in range(3) if d[k])
        a, e = c[k] + d[k] * (2 if hole else 1), high[k] if d[k] > 0 else low[k]
        if (e - a) * d[k] < 0:
            return None
        lo, hi = list(c), list(c)
        for i, v in zip((i for i in range(3) if i != k), room):
            lo[i] -= v <= 0
            hi[i] += v >= 0
        lo[k], hi[k] = min(a, e), max(a, e)
        return lo, hi

    faces = []          # of every block: (strict, gap, cell, direction), best first
    for b in blocks:
        strict, out = any(r == NEVER for r, _ in b.d["sides"]) and b.key[0] != "Drill", []
        for side, (r, gap) in zip(WAYS, b.d["sides"]):
            if r == NEVER:
                continue
            d = tuple(round(x) for x in b.turn(side))
            k = next(k for k in range(3) if d[k])
            outwards = sum(d[i] * ((b.lo[i] + b.hi[i]) / 2 - center[i]) for i in others)
            middle = tuple((p + q) // 2 for p, q in zip(b.lo, b.hi))
            cells = sorted((c for c in b.cells() if c[k] == (b.hi if d[k] > 0 else b.lo)[k]), key=lambda c: sum(abs(x - m) for x, m in zip(c, middle)))
            if strict:
                cells = cells[:1]
            elif b.key[0] == "Thrust" and side == DIRS["Forward"] and len(cells) > 4:
                cells = cells[1:]       # the middle of a big nozzle is a deep hole
            out += [(r, -outwards, n, strict or gap > FAR, c, d) for n, c in enumerate(cells)]
        faces.append([x[3:] for x in sorted(out)])

    def way(i):
        """(cell, direction, boxes of the lane)"""
        for hole, *room in LANES:
            for wide, c, d in faces[i]:
                if wide and any(room) or hole and add(c, d) in taken:
                    continue
                box = lane(c, d, hole, *room)
                if box is None or not any(x in taken for x in itertools.product(*(range(p, q + 1) for p, q in zip(*box)))):
                    return c, d
        return None

    def needed(i):
        """Would something fall off without it?"""
        seen, todo = {i}, [j for j in starts if j in left and j != i]
        while todo:
            j = todo.pop()
            if j not in seen:
                seen.add(j)
                todo += [n for n in near[j] if n in left and n not in seen]
        return len(left) > 1 and len(seen) < len(left)

    names = {d: k for k, d in DIRS.items()}
    left, order, walled = set(range(len(blocks))), [], []
    ways = [way(i) for i in left]           # a way stays: the ship only gets smaller
    line = sorted(left, key=lambda i: rank[i])
    while left:
        i = next((i for i in line if i in left and ways[i] and not needed(i)), None)
        if i is None:
            i = next((i for i in line if i in left and not needed(i)), None)
            if i is None:
                return [], sorted(left)
            walled.append(i)
        c, d = ways[i] or faces[i][0][1:]
        order.append((i, c, names[d]))
        left.remove(i)
        b = blocks[i]
        taken.difference_update(b.cells())
        for j in left:
            # Only a block whose lane may have run through the one that is gone.
            if ways[j] is None and sum(blocks[j].hi[k] + 1 >= b.lo[k] and blocks[j].lo[k] - 1 <= b.hi[k] for k in range(3)) > 1:
                ways[j] = way(j)
    return order[::-1], walled


def make_list(name, size, blocks, near, axis, center, order=()):
    types = list(dict.fromkeys(b.key for b in blocks))
    comps = list(dict.fromkeys(p for b in blocks for p, _ in b.d["parts"]))
    of = {b.key: b.d for b in blocks}
    text = lambda v: ",".join(map(str, v))
    zero = blocks[0].pos
    out = ["WDL1|%s|%s|%d" % (re.sub(r"[|\r\n]", " ", name), size, len(blocks)), "C|" + ",".join(comps)]
    for t in types:
        out.append("T|%s|%s|%d|%s" % ("/".join(t), ",".join("%d*%d" % (comps.index(p), n) for p, n in of[t]["parts"]), of[t]["crit"],
                                      ",".join("%d*%d" % x for x in of[t]["sides"])))
    out.append("A|%d|%s" % (axis, text(sub(center, zero))))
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
    axis, center = find_axis(blocks)
    print("os statku: %s, przez komorke %s: " % ("xyz"[axis], ",".join(str(x - y) for x, y in zip(center, low)))
          + ", ".join(dict.fromkeys(b.key[1] or b.key[0] for b in sorted(blocks, key=lambda b: b.lo[axis])
                                    if all(b.lo[i] <= center[i] <= b.hi[i] for i in range(3) if i != axis))))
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
        order, walled = plan(blocks, near, cells, starts, axis, center) if starts and len(parts) == 1 else ([], [])
        if order:
            print("plan budowy od osi: %d blokow, pierwszy %d %s" % (len(order), order[0][0], "/".join(blocks[order[0][0]].key)))
        if walled:
            print("UWAGA: %sdron nie ma dojscia do %d blokow, zespawaj je recznie: " % ("" if order else "bez planu, ", len(walled))
                  + ", ".join("/".join(blocks[i].key) for i in walled[:8]))
    text = make_list(name, size, blocks, near, axis, center, order)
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
