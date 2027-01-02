#!/usr/bin/env python3
"""Draw a deck-by-deck HTML/SVG map of a Space Engineers blueprint.

Usage:
    python tools/bpmap.py "Mobile Shipyard"
    python tools/bpmap.py path/to/bp.sbc -o map.html --mark "AI Flight"

The first argument is a blueprint name (looked up in the local blueprints
folder) or a path to a bp.sbc file. Only the first grid of the blueprint is
drawn. Block sizes come from the game's CubeBlocks definitions, so the game
has to be installed (or pass --content). Without them every block is drawn
as a single cell.
"""
import argparse
import glob
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

XSI_TYPE = '{http://www.w3.org/2001/XMLSchema-instance}type'
DEFAULT_CONTENT = r'C:\Program Files (x86)\Steam\steamapps\common\SpaceEngineers\Content\Data'
PREFIX = 'MyObjectBuilder_'

AXIS = {'Forward': 2, 'Backward': 2, 'Left': 0, 'Right': 0, 'Up': 1, 'Down': 1}
SIGN = {'Forward': -1, 'Backward': 1, 'Left': -1, 'Right': 1, 'Up': 1, 'Down': -1}

CATEGORIES = [
    ('Pancerz i konstrukcja', '#3b4860'),
    ('Silniki', '#e8833a'),
    ('Energia', '#f2c744'),
    ('Magazyn i transport', '#4fa3d9'),
    ('Produkcja i narzędzia', '#57b98a'),
    ('Sterowanie i AI', '#b07cf0'),
    ('Uzbrojenie', '#e05a5a'),
    ('Inne', '#8a93a3'),
]

POWER = {'Reactor', 'BatteryBlock', 'SolarPanel', 'HydrogenEngine', 'WindTurbine'}
STORAGE = {'CargoContainer', 'OxygenTank', 'Conveyor', 'ConveyorConnector',
           'ConveyorSorter', 'ShipConnector', 'Collector', 'MergeBlock'}
PRODUCTION = {'Refinery', 'Assembler', 'OxygenGenerator', 'SurvivalKit', 'OxygenFarm',
              'AirVent', 'ShipWelder', 'ShipGrinder', 'Drill', 'Projector', 'MedicalRoom',
              'CryoChamber', 'UpgradeModule'}
CONTROL = {'Cockpit', 'RemoteControl', 'MyProgrammableBlock', 'TimerBlock',
           'EventControllerBlock', 'BasicMissionBlock', 'FlightMovementBlock',
           'DefensiveCombatBlock', 'OffensiveCombatBlock', 'PathRecorderBlock',
           'Gyro', 'RadioAntenna', 'LaserAntenna', 'Beacon', 'SensorBlock',
           'ButtonPanel', 'TextPanel', 'LCDPanelsBlock', 'CameraBlock', 'OreDetector',
           'TurretControlBlock', 'EmotionControllerBlock', 'BroadcastController',
           'TransponderBlock', 'TerminalBlock'}
WEAPON_HINTS = ('Turret', 'Gatling', 'Missile', 'Warhead', 'Decoy', 'Weapon', 'Searchlight')


def category(btype, subtype):
    if btype == 'CubeBlock':
        return 0
    if 'Thrust' in btype:
        return 1
    if btype in POWER:
        return 2
    if btype in STORAGE:
        return 3
    if btype in PRODUCTION:
        return 4
    if btype in CONTROL:
        return 5
    if any(h in btype for h in WEAPON_HINTS):
        return 6
    return 7


def strip(type_name):
    return type_name[len(PREFIX):] if type_name.startswith(PREFIX) else type_name


def humanize(text):
    text = re.sub(r'(?<=[a-z0-9])(?=[A-Z])', ' ', text)
    return text.replace('_', ' ').strip()


def load_sizes(content_dir):
    """Return {(type, subtype): (sx, sy, sz)} from the game's block definitions."""
    sizes = {}
    for path in glob.glob(os.path.join(content_dir, 'CubeBlocks', '*.sbc')):
        try:
            root = ET.parse(path).getroot()
        except ET.ParseError:
            continue
        for d in root.iter('Definition'):
            id_el = d.find('Id')
            size_el = d.find('Size')
            if id_el is None or size_el is None:
                continue
            btype = id_el.findtext('TypeId') or id_el.get('Type') or ''
            subtype = id_el.findtext('SubtypeId') or id_el.get('Subtype') or ''
            try:
                size = tuple(int(size_el.get(a, '1')) for a in 'xyz')
            except ValueError:
                continue
            sizes[(strip(btype), subtype)] = size
    return sizes


def extents(size, forward, up):
    """Size of the block along the grid axes after its rotation."""
    fa, ua = AXIS[forward], AXIS[up]
    if fa == ua:
        return size
    ext = [0, 0, 0]
    ext[fa] = size[2]
    ext[ua] = size[1]
    ext[3 - fa - ua] = size[0]
    return tuple(ext)


def read_blueprint(path, sizes):
    root = ET.parse(path).getroot()
    grid = next(root.iter('CubeGrid'))
    blocks = []
    unknown = set()
    for b in grid.find('CubeBlocks'):
        btype = strip(b.get(XSI_TYPE, 'CubeBlock'))
        subtype = b.findtext('SubtypeName') or ''
        mn = b.find('Min')
        pos = [int(mn.get(a, '0')) for a in 'xyz'] if mn is not None else [0, 0, 0]
        ori = b.find('BlockOrientation')
        forward = (ori.get('Forward') if ori is not None else None) or 'Forward'
        up = (ori.get('Up') if ori is not None else None) or 'Up'
        size = sizes.get((btype, subtype))
        if size is None:
            unknown.add((btype, subtype))
            size = (1, 1, 1)
        ext = extents(size, forward, up)
        custom = (b.findtext('CustomName') or '').strip()
        blocks.append({
            'n': custom or humanize(subtype or btype),
            't': btype,
            's': subtype,
            'c': category(btype, subtype),
            'p': pos,
            'e': list(ext),
            'f': forward,
            'k': up,
        })
    name = grid.findtext('DisplayName') or os.path.basename(os.path.dirname(path))
    return name, grid.findtext('GridSizeEnum') or '', blocks, unknown


def guess_front(blocks):
    """Ship front and top as (front axis, sign, up axis, sign), from the seats.

    A ship can be built along any grid axis, so both directions come from how
    the cockpits (or, without them, the remote controls) are placed.
    """
    votes = {}
    for b in blocks:
        if b['t'] == 'Cockpit' and 'Cockpit' in b['s'] and AXIS[b['f']] != AXIS[b['k']]:
            key = (AXIS[b['f']], SIGN[b['f']], AXIS[b['k']], SIGN[b['k']])
            votes[key] = votes.get(key, 0) + 1
    if not votes:
        for b in blocks:
            if b['t'] == 'RemoteControl' and AXIS[b['f']] != AXIS[b['k']]:
                key = (AXIS[b['f']], SIGN[b['f']], AXIS[b['k']], SIGN[b['k']])
                votes[key] = votes.get(key, 0) + 1
    if not votes:
        return None
    return max(votes.items(), key=lambda kv: kv[1])[0]


TEMPLATE = r'''<!DOCTYPE html>
<html lang="pl">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>__TITLE__ - mapa pokładów</title>
<style>
  :root { --bg:#0c121c; --panel:#141d2b; --line:#24324a; --text:#dbe4f0; --dim:#8494ab; --hi:#ffe14d; }
  * { box-sizing: border-box; }
  body { margin:0; background:var(--bg); color:var(--text); font:14px/1.45 system-ui, "Segoe UI", sans-serif; }
  header { padding:14px 20px 6px; }
  h1 { margin:0; font-size:20px; font-weight:600; }
  header p { margin:2px 0 0; color:var(--dim); }
  main { display:grid; grid-template-columns:minmax(0,1fr) 300px; gap:16px; padding:10px 20px 24px; }
  @media (max-width: 900px) { main { grid-template-columns:1fr; } }
  .card { background:var(--panel); border:1px solid var(--line); border-radius:8px; padding:12px; }
  .card h2 { margin:0 0 8px; font-size:12px; font-weight:600; letter-spacing:.06em; text-transform:uppercase; color:var(--dim); }
  svg { display:block; width:100%; height:auto; }
  .levels { display:flex; flex-wrap:wrap; gap:6px; margin-bottom:10px; }
  .levels button { background:#1b2638; color:var(--text); border:1px solid var(--line); border-radius:6px;
    padding:5px 10px; font:inherit; cursor:pointer; }
  .levels button:hover { border-color:#4a628a; }
  .levels button.on { background:#2b4370; border-color:#6f9bea; }
  .levels button.has { box-shadow:inset 0 -3px 0 var(--hi); }
  .dirs { display:flex; justify-content:space-between; color:var(--dim); font-size:12px; margin:2px 0 4px; }
  select { width:100%; background:#1b2638; color:var(--text); border:1px solid var(--line); border-radius:6px; padding:6px; font:inherit; }
  .legend div { display:flex; align-items:center; gap:8px; margin:3px 0; }
  .legend i { width:14px; height:14px; border-radius:3px; flex:none; }
  .legend span { color:var(--dim); margin-left:auto; }
  #info { min-height:92px; }
  #info b { display:block; font-size:15px; }
  #info small { color:var(--dim); display:block; }
  .side { display:flex; flex-direction:column; gap:12px; }
  .blk { stroke:#0c121c; stroke-width:1; }
  .blk:hover { stroke:#fff; stroke-width:2; }
  .mark { fill:none; stroke:var(--hi); stroke-width:3; pointer-events:none; }
  .ghost { fill:none; stroke:var(--hi); stroke-width:2; stroke-dasharray:5 4; cursor:pointer; }
  .pulse { fill:none; stroke:var(--hi); stroke-width:2; pointer-events:none; animation:pulse 1.6s ease-out infinite; transform-box:fill-box; transform-origin:center; }
  @keyframes pulse { from { transform:scale(.6); opacity:1; } to { transform:scale(1.9); opacity:0; } }
  @media (prefers-reduced-motion: reduce) { .pulse { animation:none; } }
  .lbl { fill:var(--hi); font:600 13px system-ui, sans-serif; paint-order:stroke; stroke:#0c121c; stroke-width:4; pointer-events:none; }
  .axis { fill:var(--dim); font:10px system-ui, sans-serif; }
  .row { cursor:pointer; fill:transparent; }
  .row:hover { fill:rgba(111,155,234,.15); }
</style>
</head>
<body>
<header>
  <h1>__TITLE__</h1>
  <p id="sub"></p>
</header>
<main>
  <section class="card">
    <h2>Pokład z góry</h2>
    <div class="levels" id="levels"></div>
    <div class="dirs"><span id="dl"></span><span id="dt"></span><span id="dr"></span></div>
    <svg id="deck"></svg>
    <div class="dirs"><span></span><span id="db"></span><span></span></div>
  </section>
  <aside class="side">
    <div class="card">
      <h2>Szukany blok</h2>
      <select id="pick"></select>
    </div>
    <div class="card" id="info"></div>
    <div class="card">
      <h2>Widok z boku - kliknij poziom</h2>
      <svg id="sideview"></svg>
    </div>
    <div class="card legend" id="legend"><h2>Legenda</h2></div>
  </aside>
</main>
<script>
const D = __DATA__;
const NS = 'http://www.w3.org/2000/svg';
const B = D.blocks, U = D.u, V = D.v, W = D.w;   // U: along the ship, V: across, W: height
const lo = [0,1,2].map(a => Math.min(...B.map(b => b.p[a])));
const hi = [0,1,2].map(a => Math.max(...B.map(b => b.p[a] + b.e[a] - 1)));
let level = 0, target = D.target;

function el(tag, attrs, parent) {
  const e = document.createElementNS(NS, tag);
  for (const k in attrs) e.setAttribute(k, attrs[k]);
  if (parent) parent.appendChild(e);
  return e;
}
// Screen column / row of a grid cell range. flip=true puts the high end first.
function span(b, axis, flip) {
  const a = b.p[axis], n = b.e[axis];
  return flip ? [hi[axis] - (a + n - 1), n] : [a - lo[axis], n];
}
function onLevel(b, l) { return b.p[W] <= l && l < b.p[W] + b.e[W]; }
function describe(b) {
  const size = b.e[U] + ' x ' + b.e[V] + ' x ' + b.e[W];
  return '<b>' + esc(b.n) + '</b><small>' + esc(b.t) + (b.s ? ' / ' + esc(b.s) : '') + '</small>' +
    '<small>' + D.cats[b.c][0] + '</small>' +
    '<small>pozycja ' + b.p.join(', ') + ' | rozmiar ' + size + ' | poziom ' + b.p[W] +
    (b.e[W] > 1 ? ' do ' + (b.p[W] + b.e[W] - 1) : '') + '</small>';
}
function esc(s) { return String(s).replace(/[&<>"]/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;'}[c])); }
function showInfo(b) { document.getElementById('info').innerHTML = '<h2>Blok</h2>' + describe(b); }

function drawDeck() {
  const C = 30, pad = 22;
  const cols = hi[U] - lo[U] + 1, rows = hi[V] - lo[V] + 1;
  const svg = document.getElementById('deck');
  svg.innerHTML = '';
  svg.setAttribute('viewBox', '0 0 ' + (cols * C + pad * 2) + ' ' + (rows * C + pad * 2));
  const g = el('g', {transform: 'translate(' + pad + ',' + pad + ')'}, svg);
  el('rect', {x:0, y:0, width:cols*C, height:rows*C, fill:'#0f1826'}, g);
  for (let i = 0; i <= cols; i++) el('line', {x1:i*C, y1:0, x2:i*C, y2:rows*C, stroke:'#1a2638'}, g);
  for (let j = 0; j <= rows; j++) el('line', {x1:0, y1:j*C, x2:cols*C, y2:j*C, stroke:'#1a2638'}, g);
  for (let i = 0; i < cols; i += 2) el('text', {x:i*C + C/2, y:-7, 'text-anchor':'middle', class:'axis'}, g)
    .textContent = D.flipU ? hi[U] - i : lo[U] + i;
  for (let j = 0; j < rows; j += 2) el('text', {x:-6, y:j*C + C/2 + 3, 'text-anchor':'end', class:'axis'}, g)
    .textContent = D.flipV ? hi[V] - j : lo[V] + j;
  // armor first, so equipment is drawn on top of it
  const here = B.filter(b => onLevel(b, level)).sort((a, b) => (a.c === 0 ? 0 : 1) - (b.c === 0 ? 0 : 1));
  for (const b of here) {
    const [x, w] = span(b, U, D.flipU), [y, h] = span(b, V, D.flipV);
    const r = el('rect', {x:x*C + 1, y:y*C + 1, width:w*C - 2, height:h*C - 2, rx:3,
      fill:D.cats[b.c][1], class:'blk'}, g);
    el('title', {}, r).textContent = b.n;
    r.addEventListener('mouseenter', () => showInfo(b));
    r.addEventListener('mouseleave', () => { if (B[target]) showInfo(B[target]); });
    r.addEventListener('click', () => { target = B.indexOf(b); sync(); });
  }
  const t = B[target];
  if (t) {
    const [x, w] = span(t, U, D.flipU), [y, h] = span(t, V, D.flipV);
    const cx = (x + w/2) * C, cy = (y + h/2) * C;
    if (onLevel(t, level)) {
      el('rect', {x:x*C, y:y*C, width:w*C, height:h*C, rx:4, class:'mark'}, g);
      el('circle', {cx:cx, cy:cy, r:C * 0.8, class:'pulse'}, g);
      label(g, cx, y*C - 8, t.n, cols * C);
    } else {
      const d = t.p[W] - level;
      const r = el('rect', {x:x*C + 2, y:y*C + 2, width:w*C - 4, height:h*C - 4, rx:4, class:'ghost'}, g);
      r.addEventListener('click', () => { level = t.p[W]; sync(); });
      label(g, cx, y*C - 8, t.n + ': ' + Math.abs(d) + ((d > 0) === D.upPos ? ' wyżej' : ' niżej'), cols * C);
    }
  }
}
function label(g, cx, y, text, maxW) {
  const t = el('text', {x:cx, y:Math.max(y, 12), 'text-anchor':'middle', class:'lbl'}, g);
  t.textContent = text;
  const half = text.length * 3.8;
  if (cx - half < 0) t.setAttribute('x', half);
  if (cx + half > maxW) t.setAttribute('x', maxW - half);
}

function drawSide() {
  const C = 10, pad = 16;
  const cols = hi[U] - lo[U] + 1, rows = hi[W] - lo[W] + 1;
  const svg = document.getElementById('sideview');
  svg.innerHTML = '';
  svg.setAttribute('viewBox', '0 0 ' + (cols * C + pad * 2) + ' ' + (rows * C + 8));
  const g = el('g', {transform: 'translate(' + pad + ',4)'}, svg);
  for (const b of B) {
    const [x, w] = span(b, U, D.flipU), [y, h] = span(b, W, D.upPos);
    el('rect', {x:x*C, y:y*C, width:w*C, height:h*C, fill:D.cats[b.c][1], opacity:b.c === 0 ? 0.35 : 0.5}, g);
  }
  for (let l = lo[W]; l <= hi[W]; l++) {
    const y = (D.upPos ? hi[W] - l : l - lo[W]) * C;
    if (l === level) el('rect', {x:-pad, y:y, width:cols*C + pad*2, height:C, fill:'rgba(111,155,234,.35)', stroke:'#6f9bea'}, g);
    el('text', {x:-3, y:y + C - 2, 'text-anchor':'end', class:'axis'}, g).textContent = l;
    const r = el('rect', {x:-pad, y:y, width:cols*C + pad*2, height:C, class:'row'}, g);
    r.addEventListener('click', () => { level = l; sync(); });
  }
  const t = B[target];
  if (t) {
    const [x, w] = span(t, U, D.flipU), [y, h] = span(t, W, D.upPos);
    el('rect', {x:x*C, y:y*C, width:w*C, height:h*C, class:'mark', 'stroke-width':2}, g);
  }
}

function drawLevels() {
  const box = document.getElementById('levels');
  box.innerHTML = '';
  const t = B[target];
  const all = [];
  for (let l = lo[W]; l <= hi[W]; l++) all.push(l);
  if (D.upPos) all.reverse();   // the top level first
  for (const l of all) {
    const btn = document.createElement('button');
    btn.textContent = 'Poziom ' + l;
    if (l === level) btn.className = 'on';
    if (t && onLevel(t, l)) btn.className += ' has';
    btn.addEventListener('click', () => { level = l; sync(); });
    box.appendChild(btn);
  }
}
function sync() {
  drawLevels(); drawDeck(); drawSide();
  document.getElementById('pick').value = String(target);
  if (B[target]) showInfo(B[target]);
}

(function init() {
  document.getElementById('sub').textContent = D.grid + ' | ' + B.length + ' bloków | siatka ' + D.size +
    ' | żółta ramka = szukany blok, kliknij dowolny blok, żeby go zaznaczyć';
  const dir = D.dirs;
  document.getElementById('dl').textContent = '< ' + dir.left;
  document.getElementById('dr').textContent = dir.right + ' >';
  document.getElementById('dt').textContent = dir.top;
  document.getElementById('db').textContent = dir.bottom;
  const pick = document.getElementById('pick');
  B.map((b, i) => [b, i]).filter(x => x[0].c !== 0)
    .sort((a, b) => a[0].n.localeCompare(b[0].n))
    .forEach(([b, i]) => {
      const o = document.createElement('option');
      o.value = String(i); o.textContent = b.n + '  (' + b.p.join(', ') + ' | poziom ' + b.p[W] + ')';
      pick.appendChild(o);
    });
  pick.addEventListener('change', () => { target = Number(pick.value); level = B[target].p[W]; sync(); });
  const legend = document.getElementById('legend');
  D.cats.forEach((c, i) => {
    const n = B.filter(b => b.c === i).length;
    if (!n) return;
    const row = document.createElement('div');
    row.innerHTML = '<i style="background:' + c[1] + '"></i>' + c[0] + '<span>' + n + '</span>';
    legend.appendChild(row);
  });
  document.addEventListener('keydown', e => {
    if (e.target.tagName === 'SELECT') return;
    const step = e.key === 'ArrowUp' ? 1 : e.key === 'ArrowDown' ? -1 : 0;
    const next = level + (D.upPos ? step : -step);
    if (step && next >= lo[W] && next <= hi[W]) { level = next; sync(); e.preventDefault(); }
  });
  level = B[target] ? B[target].p[W] : Math.max(lo[W], Math.min(hi[W], 0));
  sync();
})();
</script>
</body>
</html>
'''


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('blueprint', help='blueprint name or path to bp.sbc')
    ap.add_argument('-o', '--out', help='output HTML file (default: <name>-map.html in the current folder)')
    ap.add_argument('--mark', default='', help='part of the name or type of the block to highlight')
    ap.add_argument('--content', default=DEFAULT_CONTENT, help='game Content\\Data folder')
    args = ap.parse_args()

    path = args.blueprint
    if not os.path.isfile(path):
        path = os.path.join(os.environ.get('APPDATA', ''), 'SpaceEngineers', 'Blueprints', 'local',
                            args.blueprint, 'bp.sbc')
    if not os.path.isfile(path):
        sys.exit('Blueprint not found: ' + args.blueprint)

    sizes = load_sizes(args.content) if os.path.isdir(args.content) else {}
    if not sizes:
        print('WARNING: no block definitions found, every block is drawn as one cell')
    name, grid_size, blocks, unknown = read_blueprint(path, sizes)
    if sizes and unknown:
        print('Blocks without a known size (drawn as 1 cell): ' +
              ', '.join(sorted(t + '/' + s for t, s in unknown)))

    # Screen axes: U runs along the ship (front on the left), W is height, V is across.
    front = guess_front(blocks) or (0, -1, 1, 1)
    u, w = front[0], front[2]
    v = 3 - u - w
    flip_u = front[1] > 0
    up_pos = front[3] > 0
    # Right-hand side of the ship on top: right = forward x up.
    fwd = [0, 0, 0]
    fwd[u] = front[1]
    up = [0, 0, 0]
    up[w] = front[3]
    right = [fwd[1] * up[2] - fwd[2] * up[1], fwd[2] * up[0] - fwd[0] * up[2], fwd[0] * up[1] - fwd[1] * up[0]]
    flip_v = right[v] > 0

    target = -1
    mark = args.mark.lower()
    for i, b in enumerate(blocks):
        if mark:
            if mark in b['n'].lower() or mark in b['t'].lower() or mark in b['s'].lower():
                target = i
                break
        elif b['t'] == 'FlightMovementBlock':
            target = i
            break
    if mark and target < 0:
        print('WARNING: no block matches --mark ' + args.mark)

    data = {
        'grid': name, 'size': grid_size, 'blocks': blocks, 'cats': CATEGORIES,
        'u': u, 'v': v, 'w': w, 'flipU': flip_u, 'flipV': flip_v, 'upPos': up_pos, 'target': target,
        'dirs': {'left': 'przód', 'right': 'tył', 'top': 'prawa burta', 'bottom': 'lewa burta'},
    }
    payload = json.dumps(data, ensure_ascii=False, separators=(',', ':')).replace('</', '<\\/')
    title = name.replace('&', '&amp;').replace('<', '&lt;')
    out = args.out or (re.sub(r'[^\w.-]+', '', name) + '-map.html')
    with open(out, 'w', encoding='utf-8') as f:
        f.write(TEMPLATE.replace('__TITLE__', title).replace('__DATA__', payload))

    counts = {}
    for b in blocks:
        counts[b['c']] = counts.get(b['c'], 0) + 1
    print('%s: %d blocks, front = %s%s, top = %s%s' % (name, len(blocks), '+' if front[1] > 0 else '-', 'XYZ'[front[0]],
                                                    '+' if front[3] > 0 else '-', 'XYZ'[front[2]]))
    for i, (label, _) in enumerate(CATEGORIES):
        if counts.get(i):
            print('  %-24s %d' % (label, counts[i]))
    other = sorted({b['t'] for b in blocks if b['c'] == 7})
    if other:
        print('  types in "Inne": ' + ', '.join(other))
    if target >= 0:
        t = blocks[target]
        print('Marked: %s at %s' % (t['n'], tuple(t['p'])))
    print('Written: ' + os.path.abspath(out))


if __name__ == '__main__':
    main()
