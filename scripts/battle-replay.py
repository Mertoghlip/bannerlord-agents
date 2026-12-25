#!/usr/bin/env python3
"""
Battle replay (module 0.34.0, docs/BATTLE-DISCOVERY.md): turns a battle recording (battle-<time>.jsonl, written by the module's
battle recorder; format in protocol/README.md) into a top-down replay page and a few still pictures.

    python scripts/battle-replay.py <battle-....jsonl[.gz]> [--out <folder>] [--no-png] [--browser <chrome.exe>] [--check]

A recording may be gzipped (battle-<time>.jsonl.gz, as the full recordings kept in docs/battle-discovery are); it is read as it is.

The page (<name>.html) holds the whole recording and draws it on a canvas, with no libraries and no server: the ground's heights and
the battle's edge, each formation as a box of its width and depth turned to its facing, the soldiers' sample as dots, my orders as
arrows, and the AI's tactic changes as captions. Open it in a browser; #n=<frame> opens at a frame, &snap=1 hides the controls.

The pictures (PNG) are taken from that same page by a headless Chrome or Edge: the start (the first frame after deployment ends), first
contact, the turning point (where my side's share of the men on the field swung most over a minute), the first rout and the end. --check
makes the page and lists those frames without a browser (the smoke test's sample: %TEMP%\\BannerlordAgents-smoketest\\battle-sample.jsonl).
--every N keeps every Nth frame, --agents N caps the soldiers' sample, --trim-out writes the thinned recording.
"""
import argparse
import gzip
import json
import os
import shutil
import subprocess
import sys
# ontology:begin recorder-strikers
from html import escape
# ontology:end recorder-strikers
# ontology:begin recorder-ground
import re
# ontology:end recorder-ground
from pathlib import Path


def load(path):
    """A recording's header, frames, events, end and ground. A crash can cut the file off in the middle of its last line: that line is left out and the
    header says so ("last_line_cut"). A line that can't be read anywhere else is an error."""
    header, frames, events, end, ground, cut = None, [], [], None, None, None
    opener = gzip.open if str(path).endswith(".gz") else open
    with opener(path, "rb") as f:   # as bytes: the cut may lie inside a letter
        for line in f:
            line = line.strip()
            if not line:
                continue
            if cut is not None:
                raise cut   # it wasn't the last one
            try:
                r = json.loads(line.decode("utf-8"))
            except ValueError as e:
                cut = e
                continue
            k = r.get("k")
            if k == "header":
                header = r
            elif k == "frame":
                frames.append(r)
            elif k == "event":
                events.append(r)
            elif k == "end":
                end = r
            elif k == "ground":
                ground = r
    if header is None or not frames:
        raise SystemExit(f"{path}: no header or no frames" + ("; its last line is cut off" if cut else ""))
    if cut is not None:
        header["last_line_cut"] = True
    return header, frames, events, end, ground


LAST_LINE_CUT = "The recording's last line was cut off, as by a crash, and is left out."


def key_frames(header, frames, events):
    """The start, first contact, the turning point and the end, as frame numbers (n)."""
    # ontology:begin recorder-strikers
    frames = [f for f in frames if not only_losses(f)] or frames
    # ontology:end recorder-strikers
    first_n, last_n = frames[0]["n"], frames[-1]["n"]
    dep = next((e for e in events if e.get("what") == "deployment_end"), None)
    start = next((f["n"] for f in frames if dep is None or f["t"] >= dep["t"]), first_n)
    contact = next((e["n"] + 1 for e in events if e.get("what") == "contact"), None)
    rout = next((e["n"] + 1 for e in events if e.get("what") == "rout"), None)
    # the turning point: where my side's share of the men on the field rose or fell most over a minute of battle
    roles = {t["team"]: t.get("role") for t in header.get("teams", [])}

    def share(f):
        mine = sum(t.get("men", 0) for t in f.get("teams", []) if roles.get(t["team"]) in ("player", "ally"))
        total = sum(t.get("men", 0) for t in f.get("teams", []))
        return mine / total if total else 0.5

    best, turn, j = -1.0, None, 0
    for i in range(len(frames)):
        while frames[i]["t"] - frames[j]["t"] > 60:
            j += 1
        d = abs(share(frames[i]) - share(frames[j]))
        if d > best:
            best, turn = d, frames[i]["n"]
    out = {"start": start, "contact": contact, "turning point": turn, "first rout": rout, "end": last_n}
    return {k: min(max(v, first_n), last_n) for k, v in out.items() if v is not None}


# ontology:begin recorder-strikers
SIDES = ("attacker", "defender")


def strikers_named(header):
    """True when this recording names whose blow took each man off the field (since the header's version 3)."""
    return header.get("version", 1) >= 3


def losses_by_striker(header, frames, upto=None):
    """The men each side lost by striker: {"attacker": {striker: men}, "defender": {...}}; up to and including the frame numbered upto, or all of them."""
    lost = {side: {} for side in SIDES}
    if not strikers_named(header):
        return lost
    side_of = {t.get("team", 0): t.get("side") for t in header.get("teams") or []}
    for f in frames:
        if upto is not None and f.get("n", 0) > upto:
            continue
        for r in f.get("f") or []:
            mine = lost.get(side_of.get(r.get("team", 0)))
            if mine is None:
                continue
            for striker, men in (r.get("by") or {}).items():
                mine[striker] = mine.get(striker, 0) + men
    return lost


def thin(frames, every):
    """Every Nth frame and the last. A kept frame carries the losses of the frames left out before it, so the battle's numbers stay whole."""
    if every <= 1:
        return frames
    kept, owed = [], {}
    # ontology:begin recorder-counts
    count = None   # the latest count of the frames left out since the kept one before
    # ontology:end recorder-counts
    last = len(frames) - 1
    field = last - 1 if only_losses(frames[last]) else last   # the last look at the field is kept as well
    for i, f in enumerate(frames):
        if i % every and i not in (field, last):
            for r in f.get("f") or []:
                add_losses(owed.setdefault(r["id"], {"team": r.get("team", 0)}), r)
            # ontology:begin recorder-counts
            count = f.get("count") or count
            # ontology:end recorder-counts
            continue
        kept.append(with_losses(f, owed))
        owed = {}
        # ontology:begin recorder-counts
        if count and not f.get("count"):
            kept[-1] = dict(kept[-1], count=count)
        count = None
        # ontology:end recorder-counts
    return kept


def only_losses(f):
    """The recording's last frame may hold nothing but the men lost after the frame before it: no teams, no formation with men, no field to show."""
    rows = f.get("f") or []
    # ontology:begin recorder-counts
    # with no man lost since, that last frame may be there only for the count the battle's end broke off, or one no frame had taken yet
    if f.get("count") and f.get("teams") == [] and f.get("f") == [] and not f.get("a"):
        return True
    # ontology:end recorder-counts
    return bool(rows) and not f.get("teams") and not any(r.get("men") for r in rows)


def add_losses(to, r):
    for k in ("killed", "wounded", "fled"):
        if r.get(k):
            to[k] = to.get(k, 0) + r[k]
    if r.get("by"):
        by = to["by"] = dict(to.get("by") or {})
        for striker, men in r["by"].items():
            by[striker] = by.get(striker, 0) + men


def with_losses(f, owed):
    """The frame with these losses added, itself left as it was. A formation with no row in it any more gets one as the recorder writes it: slot -1, only its losses."""
    owed = {k: v for k, v in owed.items() if len(v) > 1}   # more than its team: it lost someone
    if not owed:
        return f
    rows = [dict(r) for r in f.get("f") or []]
    here = {r["id"]: r for r in rows}
    for fid, loss in owed.items():
        if fid not in here:
            here[fid] = {"id": fid, "team": loss["team"], "slot": -1, "men": 0, "x": 0.0, "y": 0.0, "dx": 0.0, "dy": 0.0, "w": 0.0, "d": 0.0,
                         "ai": False, "morale": 0.0, "routing": 0, "killed": 0, "wounded": 0, "fled": 0}
            rows.append(here[fid])
        add_losses(here[fid], loss)
    return dict(f, f=rows)


def strikers_html(header, frames):
    """What the page's "strikers" element holds: a table for each side's losses, the whole battle's numbers filled in here, those up to the moment shown by the page."""
    if not strikers_named(header):
        return "This recording doesn't name strikers."
    roles = {side: [t.get("role") for t in header.get("teams") or [] if t.get("side") == side] for side in SIDES}
    team = {f"t{t.get('team', 0)}": t for t in header.get("teams") or []}
    kind = {r["id"]: r["class"] for f in frames for r in f.get("f") or [] if r.get("class")}
    my_side = next((side for side in SIDES if "player" in roles[side]), None)

    def about(striker, lost_by):
        if striker == "me":
            side, what = my_side, "in person"
        elif striker.startswith("engines:"):
            side, what = striker.split(":", 1)[1], "catapults and ballistas"
        elif striker == "unknown":
            side, what = None, "nobody, as the game has it"
        else:
            t = team.get(striker.split("f", 1)[0], {})
            side, what = t.get("side"), f"{t.get('role') or ''} {kind.get(striker) or ('in no formation' if striker.endswith('fx') else '')}".strip()
        return what + (", its own side" if side == lost_by else "")

    out = []
    for side, by in losses_by_striker(header, frames).items():
        total = sum(by.values())
        out.append(f'<table><tr><td><b>{side}</b> <span class="t">{escape(", ".join(r for r in roles[side] if r))}</span> lost</td><td class="t" style="white-space:nowrap">so far</td><td class="t" style="white-space:nowrap">in all</td></tr>')
        for striker, men in sorted(by.items(), key=lambda x: (-x[1], x[0])):
            out.append(f'<tr><td>{escape(striker)} <span class="t">{escape(about(striker, side))}</span></td>'
                       f'<td data-by="{side} {escape(striker)}"></td><td>{men}</td></tr>')
        out.append(f'<tr><td>killed or knocked out</td><td data-by="{side}"></td><td>{total}</td></tr></table>')
    return "".join(out)
# ontology:end recorder-strikers


# ontology:begin recorder-counts
def counts_noted(header):
    """True when this recording notes the men still to come and counts what each formation's men have (since the header's version 4)."""
    return header.get("version", 1) >= 4


def count_at(frames, n):
    """The latest count up to and including the frame numbered n, finished or dropped ("known" false); None when there is none yet."""
    latest = None
    for f in frames:
        if f.get("n", 0) <= n and f.get("count"):
            latest = f["count"]
    return latest


def to_come_at(frames, n):
    """The men each side has still to come in the frame numbered n, -1 where not known; None in a recording without them."""
    f = next((f for f in frames if f.get("n", 0) == n), None)
    if f is None or f.get("to_come") is None:
        return None
    return {side: f["to_come"].get(side, -1) for side in SIDES}


def counts_html(header):
    """What the page's "counts" element holds before the page fills it for the moment shown; for a recording without these numbers, that it has none."""
    return "" if counts_noted(header) else "This recording doesn't count men still to come, arrows and shields."
# ontology:end recorder-counts


# ontology:begin recorder-ground
def unpack_runs(text):
    """The recorder's packed grids (walk_runs, wood_runs): each run as its value's letter (a = 0 to p = 15) and its length; "a3b2" -> [0, 0, 0, 1, 1]."""
    text = text or ""
    if not re.fullmatch(r"(?:[a-p]0*[1-9][0-9]*)*", text, re.ASCII):
        raise ValueError(f"not a packed grid: {text[:40]!r}")
    out = []
    for value, length in re.findall(r"([a-p])([0-9]+)", text):
        out.extend([ord(value) - ord("a")] * int(length))
    return out


def woods_known(ground):
    """What a recording knows of the field's woods: "listed", "painted" or "none known"; None for a recording from before they were kept (version 3 and older, or no ground)."""
    return ground.get("woods") if ground else None


def ground_html(ground):
    """What the page's "woods" element holds: what is known of the woods, and where the walking ground is from."""
    known = woods_known(ground)
    trees = len((ground or {}).get("trees") or []) // 2
    if known == "listed":
        out = f"Woods: each of the {trees:,} trees the map lists within the field's edge, by its place."
    elif known == "painted":
        out = "Woods: painted in as areas, the darker the thicker they stand; the map doesn't say where each tree is." + (f" Besides, {trees:,} trees by their place." if trees else "")
    else:
        out = "woods not known" + ("." if ground and ground.get("source") else "")
    if ground and ground.get("source") == "files":
        out += " Walking ground: from the map's own files, greyed where nobody can walk" + (", reddish on a wall." if ground.get("walk_runs") and re.search("[cd]", ground["walk_runs"]) else ".")
    elif ground and ground.get("source"):
        out += " Walking ground: from the recorder's survey."
    if ground and ground.get("fault"):
        out += f" The map's files: {ground['fault']}."
    return escape(out, quote=False)
# ontology:end recorder-ground


PAGE = r"""<!doctype html>
<html lang="en"><head><meta charset="utf-8"><title>__TITLE__</title>
<style>
 :root { --ground:#e9e6dc; --ink:#23262b; --muted:#6c7079; --player:#2f6fb3; --ally:#3f9a6b; --enemy:#b8433a; --line:#c9c4b5; }
 * { box-sizing:border-box; } body { margin:0; background:#f4f2ec; color:var(--ink); font:14px/1.4 "Segoe UI", system-ui, sans-serif; }
 header { padding:10px 16px 4px; } h1 { margin:0; font-size:18px; font-weight:600; } .sub { color:var(--muted); font-size:13px; }
 main { display:grid; grid-template-columns: minmax(0,1fr) 340px; gap:12px; padding:8px 16px 16px; }
 canvas { width:100%; background:var(--ground); border:1px solid var(--line); border-radius:4px; display:block; }
 aside { font-size:12.5px; overflow:auto; max-height:880px; } aside h2 { font-size:13px; margin:10px 0 4px; text-transform:uppercase; letter-spacing:.04em; color:var(--muted); }
 .ev { padding:2px 0; border-bottom:1px dotted var(--line); } .ev.now { background:#fff6d8; } .t { color:var(--muted); font-variant-numeric:tabular-nums; }
 .bar { display:flex; gap:8px; align-items:center; padding:0 16px; } .bar input[type=range] { flex:1; } button { font:inherit; padding:3px 10px; }
 table { border-collapse:collapse; width:100%; font-variant-numeric:tabular-nums; } td { padding:1px 4px; border-bottom:1px solid #e5e1d6; }
 .k { display:inline-block; width:10px; height:10px; border-radius:2px; margin-right:4px; vertical-align:-1px; }
 body.snap .bar, body.snap aside .evs { display:none; } body.snap main { grid-template-columns: minmax(0,1fr) 300px; }
</style></head><body>
<header><h1 id="title"></h1><div class="sub" id="sub"></div><div class="sub" id="cut">__CUT__</div></header>
<div class="bar"><button id="play">Play</button><input id="slider" type="range" min="0" value="0"><span id="clock" class="t"></span>
 <select id="speed"><option value="1">1x</option><option value="4" selected>4x</option><option value="10">10x</option></select></div>
<main><canvas id="c" width="1100" height="860"></canvas>
<!-- ontology:begin recorder-ground -->
<aside><div id="woods">__WOODS__</div><div id="teams"></div>
<!-- ontology:end recorder-ground --><h2>Tactics now</h2><div id="tactics"></div>
<!-- ontology:begin recorder-strikers -->
<h2>Losses by striker</h2><div id="strikers">__STRIKERS__</div>
<!-- ontology:end recorder-strikers -->
<!-- ontology:begin recorder-counts -->
<h2>Men to come, and what the men have</h2><div id="counts">__COUNTS__</div>
<!-- ontology:end recorder-counts -->
<h2>This frame</h2><div id="frame"></div><div class="evs"><h2>Events</h2><div id="events"></div></div></aside></main>
<script>
const REC = __DATA__;
const H = REC.header, F = REC.frames, E = REC.events, G = REC.ground || H.ground || null;
const ROLE = {}; (H.teams||[]).forEach(t => ROLE[t.team] = t.role);
const COL = r => getComputedStyle(document.documentElement).getPropertyValue('--' + (r||'enemy')).trim();
const c = document.getElementById('c'), g = c.getContext('2d');
let i = 0, playing = false, last = 0;
// the view: where the formations went (with a margin), inside the battle's edge
let xs = [], ys = [];
F.forEach(f => (f.f||[]).forEach(r => { if (r.x !== undefined && r.men) { const m = Math.max(r.w||0, r.d||0)/2 + 40; xs.push(r.x - m, r.x + m); ys.push(r.y - m, r.y + m); } }));
if (H.boundary) { const bx = [], by = []; for (let k = 0; k < H.boundary.length; k += 2) { bx.push(H.boundary[k]); by.push(H.boundary[k+1]); }
  if (!xs.length) { xs = bx; ys = by; } else { const cx0 = Math.min(...bx), cx1 = Math.max(...bx), cy0 = Math.min(...by), cy1 = Math.max(...by);
    xs = xs.map(v => Math.min(cx1, Math.max(cx0, v))); ys = ys.map(v => Math.min(cy1, Math.max(cy0, v))); } }
const minX = Math.min(...xs), maxX = Math.max(...xs), minY = Math.min(...ys), maxY = Math.max(...ys);
const pad = 20, sc = Math.min((c.width - 2*pad) / Math.max(1, maxX - minX), (c.height - 2*pad) / Math.max(1, maxY - minY));
const X = x => pad + (x - minX) * sc, Y = y => c.height - pad - (y - minY) * sc;   // north up
// the ground, drawn once into a picture of its own: shaded relief from the heights, the ground's material as a light tint, water, ground soldiers
// cannot walk on, and what stands on the ground (walls, buildings, rocks); v1 files have heights only
let groundPic = null;
function matColour(name) {
  const n = (name||'').toLowerCase();
  if (/stone|rock|cobble|brick|wood_floor|plank/.test(n)) return [150,150,150];
  if (/mud|dirt|soil|earth/.test(n)) return [140,110,80];
  if (/sand|beach|desert/.test(n)) return [215,195,140];
  if (/snow|ice/.test(n)) return [240,240,245];
  if (/forest|leaf|moss/.test(n)) return [90,125,75];
  if (/grass/.test(n)) return [150,180,110];
  return null;
}
function buildGround() {
  if (!G || !G.heights) return null;
  const pc = document.createElement('canvas'); pc.width = c.width; pc.height = c.height; const q = pc.getContext('2d');
  const hs = G.heights, nx = G.nx, ny = G.ny, st = G.step, lo = Math.min(...hs), hi = Math.max(...hs), span = Math.max(1, hi - lo);
  const at = (i, j) => hs[Math.max(0, Math.min(ny-1, j))*nx + Math.max(0, Math.min(nx-1, i))];
  const mats = (G.materials||[]).map(matColour);
  for (let j = 0; j < ny; j++) for (let i = 0; i < nx; i++) {
    const k = j*nx + i;
    // light from the north-west: the slope towards it brightens
    const dzx = (at(i+1,j) - at(i-1,j)) / (2*st), dzy = (at(i,j+1) - at(i,j-1)) / (2*st);
    const shade = Math.max(0.55, Math.min(1.25, 1 + (-dzx*0.7 + dzy*0.7) * 1.4));
    const base = 225 - 55*(hs[k] - lo)/span;
    let rgb = [base+6, base+4, base-12];
    const m = G.material ? mats[G.material[k]] : null;
    if (m) rgb = rgb.map((v, x) => v*0.7 + m[x]*0.3);
    rgb = rgb.map(v => v*shade);
    // ontology:begin recorder-ground
    const water = G.water ? G.water[k] : 0, surf = G.surface ? G.surface[k] : 0, walk = G.walk && !G.walk_runs ? G.walk[k] : '1';   // the files' ground is laid over it below
    // ontology:end recorder-ground
    if (water > 0) rgb = [90, 140, 190 - Math.min(60, water*15)];
    else if (surf > 1.5) rgb = [95, 75, 60];
    else if (walk === '0') rgb = rgb.map(v => v*0.55 + 40);
    q.fillStyle = `rgb(${rgb.map(v => Math.round(Math.max(0, Math.min(255, v)))).join(',')})`;
    const x0 = G.x0 + i*st - st/2, y0 = G.y0 + j*st - st/2;
    q.fillRect(X(x0), Y(y0 + st), st*sc + 1, st*sc + 1);
  }
  // ontology:begin recorder-ground
  mapGround(q);
  // ontology:end recorder-ground
  // contour lines every 2 m (5 m on steep or tall ground), by the marching squares' edges
  const ci = span > 60 ? 5 : 2; q.strokeStyle = 'rgba(70,60,40,.28)'; q.lineWidth = 1; q.beginPath();
  for (let j = 0; j < ny-1; j++) for (let i = 0; i < nx-1; i++) {
    const a = at(i,j), b = at(i+1,j), d = at(i,j+1);
    for (const [v1, v2, dx, dy] of [[a, b, 1, 0], [a, d, 0, 1]]) {
      const l1 = Math.floor(v1/ci), l2 = Math.floor(v2/ci); if (l1 === l2) continue;
      const lvl = Math.max(l1, l2)*ci, f = (lvl - v1)/(v2 - v1), px = G.x0 + (i + f*dx)*st, py = G.y0 + (j + f*dy)*st;
      q.moveTo(X(px) - 0.8, Y(py) - 0.8); q.lineTo(X(px) + 0.8, Y(py) + 0.8);
    }
  }
  q.stroke();
  // the places marked for the game's AI
  (G.places||[]).forEach(p => {
    if (p.what === 'region') {
      q.beginPath(); q.arc(X(p.x), Y(p.y), Math.max(4, (p.radius||5)*sc), 0, 2*Math.PI);
      q.fillStyle = p.kind === 'Forest' ? 'rgba(60,120,60,.25)' : p.kind === 'DifficultTerrain' ? 'rgba(140,100,60,.22)' : 'rgba(200,200,120,.15)'; q.fill();
      q.fillStyle = '#2d4d2d'; q.font = '10px Segoe UI, sans-serif'; q.fillText(p.kind, X(p.x) + 3, Y(p.y));
    } else {
      const w = (p.width||10)/2, dx = p.dx||0, dy = p.dy||1, px = -dy, py = dx;
      q.strokeStyle = p.kind === 'Cliff' ? '#5a2b1a' : p.kind === 'ChokePoint' ? '#7a3fa0' : p.kind === 'Regional' ? 'rgba(192,122,16,.55)' : '#c07a10'; q.lineWidth = p.kind === 'Regional' ? 1.5 : 2.5;
      q.beginPath(); q.moveTo(X(p.x - px*w), Y(p.y - py*w)); q.lineTo(X(p.x + px*w), Y(p.y + py*w)); q.stroke();
      if (p.kind !== 'Regional') { q.fillStyle = q.strokeStyle; q.font = '10px Segoe UI, sans-serif'; q.fillText(p.kind.replace('SpecialMissionPosition','special'), X(p.x) + 4, Y(p.y) - 4); }
    }
  });
  return pc;
}
// ontology:begin recorder-ground
// what the map's own files gave: ground men can't walk on (greyed as the survey's), walls men can stand on, painted woods and listed trees
function mapGround(q) {
  const runs = (text, nx, st, draw) => { let k = 0;
    for (const m of (text||'').matchAll(/([a-p])(\d+)/g)) { const v = m[1].charCodeAt(0) - 97; let n = +m[2];
      while (n > 0) { const i = k % nx, j = (k - i)/nx, len = Math.min(n, nx - i); if (v || draw.zero) draw(v, X(G.walk_x0 + (i - .5)*st), Y(G.walk_y0 + (j + .5)*st), len*st*sc, st*sc); k += len; n -= len; } } };
  const ground = (v, x, y, w, h) => { if (v === 1) return; q.fillStyle = v ? 'rgba(120,70,45,.75)' : 'rgba(89,89,89,.45)'; q.fillRect(x, y, w, h); }; ground.zero = true;
  runs(G.walk_runs, G.walk_nx, G.walk_step, ground);
  runs(G.wood_runs, G.wood_nx, G.wood_step, (v, x, y, w, h) => { q.fillStyle = `rgba(40,95,45,${(v/15*.55).toFixed(2)})`; q.fillRect(x, y, w, h); });
  const T = G.trees || [], r = Math.max(.8, 1.2*sc); q.fillStyle = 'rgba(40,95,45,.6)';
  for (let k = 0; k < T.length; k += 2) { q.beginPath(); q.arc(X(T[k]), Y(T[k+1]), r, 0, 2*Math.PI); q.fill(); }
}
// ontology:end recorder-ground
function objects(f) {
  if (!G || !G.objects) return;
  const state = {}, at = {}; G.objects.forEach(o => { state[o.id] = o.state; at[o.id] = [o.x, o.y]; });
  E.filter(e => e.what === 'object' && e.t <= f.t).forEach(e => { state[e.target] = e.to; if (e.x !== undefined) at[e.target] = [e.x, e.y]; });
  G.objects.forEach(o => {
    const s = state[o.id] || '', down = /destroyed|breached|open/i.test(s);
    if (/inactive/i.test(s)) return;   // the scene's spare engine places, never set up
    // ontology:begin recorder-ground
    if (o.kind === 'obstacle') { g.fillStyle = '#7d776a'; g.fillRect(X(at[o.id][0]) - 3, Y(at[o.id][1]) - 3, 6, 6); return; }   // a castle's walls as scenery: only things in the way
    // ontology:end recorder-ground
    g.fillStyle = o.side === 'attacker' ? '#264f80' : '#6b2a22'; g.strokeStyle = '#111'; g.lineWidth = 1;
    const x = X(at[o.id][0]), y = Y(at[o.id][1]), r = o.kind === 'wall' ? 3 : 5;
    g.globalAlpha = down ? 0.45 : 1; g.fillRect(x - r, y - r, 2*r, 2*r); g.strokeRect(x - r, y - r, 2*r, 2*r); g.globalAlpha = 1;
    if (o.kind !== 'wall' || down) { g.fillStyle = '#111'; g.font = '10px Segoe UI, sans-serif'; g.fillText(`${o.kind} ${s}`, x + 6, y + 3); }
  });
}
function ground() {
  if (groundPic === null) groundPic = buildGround() || false;
  if (groundPic) g.drawImage(groundPic, 0, 0);
}
function edge() {
  if (!H.boundary) return; g.beginPath();
  for (let k = 0; k < H.boundary.length; k += 2) { const px = X(H.boundary[k]), py = Y(H.boundary[k+1]); k ? g.lineTo(px, py) : g.moveTo(px, py); }
  g.closePath(); g.strokeStyle = '#7d776a'; g.lineWidth = 1.5; g.setLineDash([6,4]); g.stroke(); g.setLineDash([]);
}
function arrow(x1, y1, x2, y2, col, w) {
  g.strokeStyle = col; g.fillStyle = col; g.lineWidth = w; g.beginPath(); g.moveTo(x1, y1); g.lineTo(x2, y2); g.stroke();
  const a = Math.atan2(y2 - y1, x2 - x1), s = 6 + 2*w;
  g.beginPath(); g.moveTo(x2, y2); g.lineTo(x2 - s*Math.cos(a-0.4), y2 - s*Math.sin(a-0.4)); g.lineTo(x2 - s*Math.cos(a+0.4), y2 - s*Math.sin(a+0.4)); g.closePath(); g.fill();
}
function formation(r) {
  if (r.x === undefined) return;
  const col = COL(ROLE[r.team]); let dx = r.dx !== undefined ? r.dx : 0, dy = r.dy !== undefined ? r.dy : 1; if (!dx && !dy) dy = 1; const n = Math.hypot(dx, dy) || 1; dx /= n; dy /= n;
  const w = Math.max(4, r.w||10), d = Math.max(3, r.d||4), cx = X(r.x), cy = Y(r.y);
  g.save(); g.translate(cx, cy); g.rotate(-Math.atan2(dy, dx) + Math.PI/2);
  g.globalAlpha = r.routing && r.men ? Math.max(0.35, 1 - r.routing/r.men) : 0.9;
  g.fillStyle = col; g.fillRect(-w*sc/2, -d*sc/2, w*sc, d*sc);
  g.globalAlpha = 1; g.strokeStyle = '#1b1d20'; g.lineWidth = 1; g.strokeRect(-w*sc/2, -d*sc/2, w*sc, d*sc);
  g.beginPath(); g.moveTo(0, -d*sc/2); g.lineTo(0, -d*sc/2 - 10); g.stroke();   // facing
  g.restore();
  if (r.tx !== undefined) { g.setLineDash([3,3]); g.strokeStyle = col; g.beginPath(); g.moveTo(cx, cy); g.lineTo(X(r.tx), Y(r.ty)); g.stroke(); g.setLineDash([]); }
  g.fillStyle = '#1b1d20'; g.font = '11px Segoe UI, sans-serif';
  g.fillText(`${(r.class||'').replace('HorseArcher','HA')} ${r.men||0}${r.routing ? ' (' + r.routing + ' running)' : ''}`, cx + 8, cy - 6);
  if (r.behavior) { g.fillStyle = '#4a4d53'; g.fillText(r.behavior.replace('Behavior',''), cx + 8, cy + 7); }
}
function draw() {
  // ontology:begin recorder-strikers
  // the last frame may hold only the losses since the one before: the field (f) stays as it was then, while the page names and counts the frame it is on (now)
  // ontology:begin recorder-counts
  // (or only a count: see only_losses in the script)
  const now = F[i], bare = now.count && now.teams && now.f && !(now.a||[]).length, f = i && !(now.teams||[]).length && ((now.f||[]).length || bare) && now.f.every(r => !r.men) ? F[i-1] : now;
  // ontology:end recorder-counts
  // ontology:end recorder-strikers
  g.clearRect(0, 0, c.width, c.height); ground(); edge();
  const A = f.a || []; for (let k = 0; k < A.length; k += 3) { g.fillStyle = COL(ROLE[A[k+2]]); g.globalAlpha = .55; g.fillRect(X(A[k]) - 1, Y(A[k+1]) - 1, 2.2, 2.2); } g.globalAlpha = 1;
  objects(f);
  (f.f||[]).forEach(formation);
  // my orders in the last 20 seconds of battle as arrows (from the formation's place when given)
  E.filter(e => e.what === 'order' && e.t <= f.t && e.t > f.t - 20 && e.x !== undefined).forEach(e => {
    const age = (f.t - e.t) / 20, col = `rgba(20,20,20,${1 - 0.8*age})`;
    if (e.x2 !== undefined) { g.strokeStyle = col; g.lineWidth = 3; g.beginPath(); g.moveTo(X(e.x), Y(e.y)); g.lineTo(X(e.x2), Y(e.y2)); g.stroke(); }
    const before = F.slice().reverse().find(q => q.t <= e.t) || f;
    (e.formations||[]).forEach(id => { const r = (before.f||[]).find(q => q.id === id); if (r && r.x !== undefined) arrow(X(r.x), Y(r.y), X(e.x2 !== undefined ? (e.x+e.x2)/2 : e.x), Y(e.y2 !== undefined ? (e.y+e.y2)/2 : e.y), col, 2); });
  });
  // the AI's tactic changes as captions
  const recent = E.filter(e => (e.what === 'tactic' || e.what === 'stage') && e.t <= f.t && e.t > f.t - 15);
  recent.forEach((e, k) => { g.fillStyle = 'rgba(255,255,255,.85)'; g.fillRect(12, 12 + k*26, 520, 22); g.fillStyle = COL(ROLE[e.team]);
    g.font = '600 13px Segoe UI, sans-serif'; g.fillText(`${ROLE[e.team]} team AI${e.what === 'stage' ? ' stage' : ''}: ${(e.from||'none').replace('Tactic','')} \u2192 ${(e.to||'none').replace('Tactic','')}  (t ${e.t.toFixed(0)} s)`, 20, 28 + k*26); });
  // ontology:begin recorder-strikers
  document.getElementById('clock').textContent = `frame ${now.n} \u00b7 ${now.t.toFixed(1)} s` + (f === now ? '' : ` (the field as at frame ${f.n})`);
  // ontology:end recorder-strikers
  document.getElementById('slider').value = i;
  side(f);
  // ontology:begin recorder-strikers
  strikers();
  // ontology:end recorder-strikers
  // ontology:begin recorder-counts
  counts();
  // ontology:end recorder-counts
}
// ontology:begin recorder-strikers
// each side's losses by striker up to the frame shown, summed as the frames go by (from the start again after a step back)
const SIDE = {}; (H.teams||[]).forEach(t => SIDE[t.team||0] = t.side);
let fell = {}, counted = -1;
function strikers() {
  const cells = document.querySelectorAll('#strikers [data-by]'); if (!cells.length) return;
  if (i < counted) { fell = {}; counted = -1; }
  while (counted < i) (F[++counted].f||[]).forEach(r => { const side = SIDE[r.team||0];
    Object.entries(r.by||{}).forEach(([who, men]) => [side, side + ' ' + who].forEach(k => fell[k] = (fell[k]||0) + men)); });
  cells.forEach(td => td.textContent = fell[td.dataset.by] || 0);
}
// ontology:end recorder-strikers
// ontology:begin recorder-counts
// at the frame shown: each side's men still to come, and every number of the latest count with its time; -1 and a dropped count are not known
function counts() {
  if (!((H.version||1) >= 4)) return;
  const num = v => v === undefined || v === null || v < 0 ? 'not known' : v, come = F[i].to_come || {};
  let html = '<table>' + ['attacker', 'defender'].map(s => `<tr><td><b>${s}</b> <span class="t">${(H.teams||[]).filter(t => t.side === s).map(t => t.role).join(', ')}</span> still to come</td><td>${num(come[s])}</td></tr>`).join('') + '</table>';
  let k = i; while (k >= 0 && !F[k].count) k--;
  const q = k < 0 ? null : F[k].count;
  if (!q) html += '<div>What the men have: not known <span class="t">(no count yet)</span></div>';
  else if (!q.known) html += `<div>What the men have: not known <span class="t">(the count begun at ${q.from} s wasn't finished, ended ${q.to} s)</span></div>`;
  else {
    html += `<div>What the men had at ${q.from} s <span class="t">(counted until ${q.to} s)</span></div><table>`;
    Object.keys(q.f||{}).sort().forEach(id => { const r = q.f[id];
      html += `<tr><td style="vertical-align:top;white-space:nowrap"><span class="k" style="background:${COL(ROLE[+id.slice(1, id.indexOf('f'))])}"></span>${id}</td><td>arrows ${num(r.arrows)}, archers ${num(r.archers)} (${num(r.dry)} with none left) \u00b7 shields ${num(r.shields)} \u00b7 spears ${num(r.spears)}`
        + ` \u00b7 javelins ${num(r.javelins)} (${num(r.throwers)} men) \u00b7 mounted ${num(r.mounted)}<div class="t">men on training steps 0 to 7: ${(r.steps||[]).map(num).join(', ')}</div></td></tr>`; });
    html += '</table>';
  }
  document.getElementById('counts').innerHTML = html;
}
// ontology:end recorder-counts
function side(f) {
  const tac = {}; E.filter(e => e.what === 'tactic' && e.t <= f.t).forEach(e => tac[e.team] = e.to);
  document.getElementById('tactics').innerHTML = (f.teams||[]).map(t => `<div><span class="k" style="background:${COL(ROLE[t.team])}"></span>${ROLE[t.team]}: ${(t.tactic||tac[t.team]||'none').replace('Tactic','')}${t.stage ? ' (' + t.stage + ')' : ''} \u00b7 ${t.men} men</div>`).join('');
  document.getElementById('frame').innerHTML = '<table>' + (f.f||[]).filter(r => r.men).map(r => `<tr><td><span class="k" style="background:${COL(ROLE[r.team])}"></span>${r.id}</td><td>${r.class}</td><td>${r.men}</td><td>${r.move||''}</td><td>${(r.behavior||'').replace('Behavior','')}</td><td>${r.morale||''}</td></tr>`).join('') + '</table>'
    + `<div class="t">recorder ${f.ms} ms, ${f.rays||0} rays</div>`;
  // ontology:begin recorder-strikers
  document.getElementById('events').innerHTML = E.map(e => `<div class="ev${Math.abs(e.t - F[i].t) < 1 ? ' now' : ''}"><span class="t">${e.t.toFixed(1)}s</span> ${describe(e)}</div>`).join('');
  // ontology:end recorder-strikers
}
function describe(e) {
  const who = e.team !== undefined ? ROLE[e.team] + ' ' : '', fs = (e.formations||[]).join(', ');
  switch (e.what) {
    case 'order': return `<b>${who}order</b> ${e.order} \u2192 ${fs}${e.x !== undefined ? ` at ${e.x}, ${e.y}` : ''}${e.target ? ' (' + e.target + ')' : ''} <span class="t">${e.path||''}</span>`;
    case 'tactic': return `<b>${who}tactic</b> ${(e.from||'none')} \u2192 ${e.to} <span class="t">${e.text||''}</span>`;
    case 'behavior': return `${who}${fs}: ${(e.from||'none').replace('Behavior','')} \u2192 ${(e.to||'none').replace('Behavior','')}`;
    case 'contact': return `<b>contact</b> ${fs}`;
    case 'rout': return `<b>${who}rout</b> ${fs}: ${e.text||''}`;
    case 'retreat': return `<b>${who}retreat</b> ${fs}: ${e.text||''}`;
    case 'stage': return `<b>${who}tactic stage</b> ${e.from||'none'} \u2192 ${e.to} <span class="t">${e.text||''}</span>`;
    case 'object': return `<b>${e.target}</b> ${e.from||''} \u2192 ${e.to} <span class="t">${e.text||''}</span>`;
    case 'result': return `<b>result</b> ${e.text||''}`;
    default: return `<b>${e.what}</b> ${e.text||''}`;
  }
}
document.getElementById('title').textContent = `${H.kind||'battle'}${H.place ? ' at ' + H.place : ''} \u00b7 ${H.date||''}`;
document.getElementById('sub').textContent = `${H.scene}${H.generated ? ' (generated ground)' : ''} \u00b7 ${F.length} frames shown (recorded at ${H.hz} a second) \u00b7 ` + (REC.end ? `${REC.end.result}; recorder median ${REC.end.frame_ms_median} ms, worst ${REC.end.frame_ms_max} ms` : 'no end line');
const groundInfo = G && G.points ? `<h2>Ground</h2><div>${G.points} points every ${G.step} m; surveyed in ${G.ms} ms over ${G.frames} frames${G.materials && G.materials.length ? '; ground: ' + G.materials.join(', ') : ''}${G.objects && G.objects.length ? '; ' + G.objects.length + ' castle or siege objects' : ''}${G.places && G.places.length ? '; ' + G.places.length + ' marked places' : ''}.</div><div class="t">blue water \u00b7 dark brown walls, buildings, rocks \u00b7 greyed: soldiers cannot walk there \u00b7 lines: contours \u00b7 orange: high ground (faint: other marked positions), purple: choke point, brown: cliff \u00b7 green circles: forest</div>` : '';
document.getElementById('teams').innerHTML = groundInfo + '<h2>Teams</h2>' + (H.teams||[]).map(t => `<div><span class="k" style="background:${COL(t.role)}"></span><b>${t.role}</b> ${t.realm||''}: ${t.general||'no general'} (Tactics ${t.tactics}), ${t.men} men; may choose ${(t.tactic_options||[]).map(s => s.replace('Tactic','')).join(', ')}</div>`).join('');
const slider = document.getElementById('slider'); slider.max = F.length - 1; slider.oninput = () => { i = +slider.value; draw(); };
document.getElementById('play').onclick = () => { playing = !playing; document.getElementById('play').textContent = playing ? 'Pause' : 'Play'; last = performance.now(); if (playing) requestAnimationFrame(tick); };
function tick(now) { if (!playing) return; const sp = +document.getElementById('speed').value; const dt = (now - last) / 1000 * sp; const target = F[i].t + dt;
  while (i < F.length - 1 && F[i+1].t <= target) i++; if (F[i].t <= target - 1) last = now; else last = now; draw(); if (i >= F.length - 1) { playing = false; document.getElementById('play').textContent = 'Play'; return; } requestAnimationFrame(tick); }
const hash = new URLSearchParams(location.hash.slice(1)); if (hash.get('snap')) document.body.classList.add('snap');
if (hash.get('n')) { const n = +hash.get('n'); const k = F.findIndex(f => f.n >= n); i = k < 0 ? F.length - 1 : k; }
draw();
</script></body></html>
"""


def page(header, frames, events, end, ground, title):
    data = json.dumps({"header": header, "frames": frames, "events": events, "end": end, "ground": ground}, separators=(",", ":"))
    # ontology:begin recorder-strikers
    named = PAGE.replace("__STRIKERS__", strikers_html(header, frames))
    # ontology:begin recorder-counts
    named = named.replace("__COUNTS__", counts_html(header))
    # ontology:end recorder-counts
    # ontology:begin recorder-ground
    named = named.replace("__WOODS__", ground_html(ground))
    # ontology:end recorder-ground
    # ontology:end recorder-strikers
    named = named.replace("__CUT__", LAST_LINE_CUT if header.get("last_line_cut") else "")
    # ontology:begin recorder-strikers
    return named.replace("__TITLE__", title).replace("__DATA__", data.replace("</", "<\\/"))
    # ontology:end recorder-strikers


def browser(given):
    for p in [given, r"C:\Program Files\Google\Chrome\Application\chrome.exe", r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
              r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", shutil.which("chrome"), shutil.which("msedge")]:
        if p and os.path.exists(p):
            return p
    return None


def main():
    ap = argparse.ArgumentParser(description="Battle recording -> replay page and still pictures")
    ap.add_argument("recording")
    ap.add_argument("--out", help="folder for the page and pictures (default: beside the recording)")
    ap.add_argument("--no-png", action="store_true")
    ap.add_argument("--browser")
    ap.add_argument("--check", action="store_true", help="make the page, list the key frames, take no pictures")
    ap.add_argument("--every", type=int, default=1, help="keep every Nth frame (and the last); events are all kept")
    ap.add_argument("--agents", type=int, default=0, help="cap each frame's soldiers' sample at N soldiers (0: as recorded)")
    ap.add_argument("--trim-out", help="also write the thinned recording to this file (JSON Lines, same format)")
    a = ap.parse_args()
    rec = Path(a.recording)
    header, frames, events, end, ground = load(rec)
    if header.get("last_line_cut"):
        print(LAST_LINE_CUT)
    # ontology:begin recorder-strikers
    frames = thin(frames, a.every)
    # ontology:end recorder-strikers
    if a.agents > 0:
        for f in frames:
            s = f.get("a") or []
            n = len(s) // 3
            if n > a.agents:
                step = n / a.agents
                f["a"] = [v for k in range(a.agents) for v in s[int(k * step) * 3:int(k * step) * 3 + 3]]
    if a.trim_out:
        with open(a.trim_out, "w", encoding="utf-8", newline="\n") as w:
            for r in [header] + ([ground] if ground else []) + sorted(frames + events, key=lambda r: (r["t"], 0 if r["k"] == "frame" else 1)) + ([end] if end else []):
                w.write(json.dumps(r, separators=(",", ":")) + "\n")
        print(f"thinned recording: {a.trim_out}")
    out = Path(a.out) if a.out else rec.parent
    out.mkdir(parents=True, exist_ok=True)
    name = rec.name.removesuffix(".gz").removesuffix(".jsonl")
    html = out / (name + ".html")
    html.write_text(page(header, frames, events, end, ground, name), encoding="utf-8")
    keys = key_frames(header, frames, events)
    orders = sum(1 for e in events if e.get("what") == "order")
    print(f"{html}  ({len(frames)} frames, {len(events)} events, {orders} orders)")
    for k, n in keys.items():
        print(f"  {k}: frame {n}")
    if a.check or a.no_png:
        return 0
    exe = browser(a.browser)
    if not exe:
        print("no Chrome or Edge found: pictures skipped (open the page instead)")
        return 0
    for k, n in keys.items():
        png = out / f"{name}-{k.replace(' ', '-')}.png"
        url = html.resolve().as_uri() + f"#n={n}&snap=1"
        subprocess.run([exe, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--window-size=1480,960",
                        f"--screenshot={png}", url], check=False, capture_output=True, timeout=120)
        print(f"  {png.name}: {'ok' if png.exists() else 'NOT MADE'}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
