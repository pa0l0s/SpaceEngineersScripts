"""What a blueprint costs: its components, and the ingots for them.

    python tools/bpcost.py "PaoloStartShipBase"
    python tools/bpcost.py path/to/bp.sbc
    python tools/bpcost.py "PaoloStartShipBase" --as-built

Counts the blocks of every grid of the blueprint, not the grids stored inside
projectors, with the block definitions and the component recipes of the game.
The last line is for the CONFIG of StartShipBase (BaseCost): the ingots to
build the same base once more. Components that are not made of ingots (zone
chips) are listed apart, BaseCost does not cover them.
Every ion and hydrogen thruster is counted in both versions, as if each
were built once as ion and once as hydrogen: the base supplies ships with the
other kind too (platinum and gold are in the ion ones). --as-built counts the
blueprint as it is. Atmospheric thrusters are counted as they are.
The assembler efficiency of the server is not known here: the recipes are
those of the game files, as in the script.
"""
import collections, glob, math, os, sys
import xml.etree.ElementTree as ET

XSI = "{http://www.w3.org/2001/XMLSchema-instance}type"
BLUEPRINTS = os.path.expandvars(r"%APPDATA%\SpaceEngineers\Blueprints\local")
CONTENT = os.environ.get("SE_CONTENT", r"C:\Program Files (x86)\Steam\steamapps\common\SpaceEngineers\Content")


def short(type_id):
    return (type_id or "").replace("MyObjectBuilder_", "")


def twin(key, cost):
    """The same thruster of the other kind, ion for hydrogen and back; None when there is none."""
    t, s = key
    if t != "Thrust" or "Atmospheric" in s:
        return None
    for plain in (s, s.replace("Industrial", "").replace("SciFi", "").replace("Reskin", "")):   # the other kind may have no such variant
        o = plain.replace("Hydrogen", "") if "Hydrogen" in plain else plain.replace("Thrust", "HydrogenThrust", 1)
        if (t, o) in cost and o != s:
            return (t, o)
    return None


def main(arg, both=True):
    path = arg if arg.lower().endswith(".sbc") else os.path.join(BLUEPRINTS, arg, "bp.sbc")
    if not os.path.isfile(path):
        sys.exit("BLAD: nie ma pliku " + path)
    blocks = collections.Counter()
    for b in ET.parse(path).getroot().findall("./ShipBlueprints/ShipBlueprint/CubeGrids/CubeGrid/CubeBlocks/*"):
        blocks[(short(b.get(XSI)), b.findtext("SubtypeName") or "")] += 1
    cost = {}
    for fn in glob.glob(os.path.join(CONTENT, "Data", "CubeBlocks", "*.sbc")):
        for d in ET.parse(fn).getroot().iter("Definition"):
            i = d.find("Id")
            if i is None or d.find("Components") is None:
                continue
            cost[(short(i.findtext("TypeId")), i.findtext("SubtypeId") or "")] = [(c.get("Subtype"), int(c.get("Count"))) for c in d.find("Components").findall("Component")]
    recipe = {}   # component -> ingots (kg) for one piece, None = not made of ingots only
    for b in ET.parse(os.path.join(CONTENT, "Data", "Blueprints.sbc")).getroot().iter("Blueprint"):
        r = b.find("Result")
        if r is None or r.get("TypeId") != "Component" or r.get("SubtypeId") in recipe:
            continue
        items = b.findall("./Prerequisites/Item")
        ok = items and all(i.get("TypeId") == "Ingot" for i in items)
        recipe[r.get("SubtypeId")] = [(i.get("SubtypeId"), float(i.get("Amount")) / float(r.get("Amount"))) for i in items] if ok else None
    comps, ingots, unknown, twins = collections.Counter(), collections.Counter(), [], []
    for key, n in blocks.items():
        if key not in cost:
            unknown.append("%s/%s x%d" % (key[0], key[1], n)); continue
        for c, k in cost[key]:
            comps[c] += k * n
        o = twin(key, cost) if both else None
        if o:
            twins.append("%s x%d" % (o[1], n))
            for c, k in cost[o]:
                comps[c] += k * n
    other = [(c, n) for c, n in comps.most_common() if not recipe.get(c)]
    for c, n in comps.items():
        for s, kg in recipe.get(c) or []:
            ingots[s] += kg * n
    print("%s: %d blokow" % (os.path.basename(os.path.dirname(os.path.abspath(path))), sum(blocks.values())))
    for c, n in comps.most_common():
        print("  %-22s %8d" % (c, n))
    print("Sztabki, kg:")
    for s, kg in ingots.most_common():
        print("  %-10s %10.0f" % (s, kg))
    if twins:
        print("Doliczone silniki drugiego rodzaju: " + ", ".join(twins))
    if other:
        print("Nie ze sztabek, BaseCost ich nie obejmuje: " + ", ".join("%s x%d" % o for o in other))
    if unknown:
        print("Bloki bez definicji (pominiete): " + ", ".join(unknown))
    print('const string BaseCost = "%s";' % ", ".join("%s=%d" % (s, math.ceil(kg)) for s, kg in ingots.most_common()))


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if a != "--as-built"]
    if len(args) != 1:
        sys.exit(__doc__)
    main(args[0], "--as-built" not in sys.argv)
