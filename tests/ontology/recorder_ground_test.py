#!/usr/bin/env python3
"""
The unit recorder-ground (ontology/units.yaml), the replay's half: scripts/battle-replay.py draws the woods and the ground men can walk on
from the recording, and says where the woods aren't known. Written from the unit's entries and its contract alone, without seeing the code;
each check begins with the id of the entry it tests. The module's half is tests/SmokeTest/RecorderGround.cs.

    python tests/ontology/recorder_ground_test.py [--tool <battle-replay.py>] [--quick]

It runs the tool on made-up battles and on real recordings in docs/battle-discovery, which were made before woods were kept (--quick: on
none of them). What the page shows is looked at by a headless Chrome or Edge with a profile of its own, one page at a time; without one
those checks fail, since nothing else sees them. Plain Python; ends with code 1 when a check fails.
"""
import argparse
import copy
import gzip
import html as htmllib
import importlib.util
import json
import math
import re
import subprocess
import sys
import tempfile
import traceback
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
WORDS = "woods not known"
SIDE = 400            # the made-up field, metres
PATCH = (250, 70, 330, 150)   # where something is put on it: in the east and the south, so that no two axes can be taken for each other
failures = 0


def check(ok, what):
    global failures
    print(("  pass: " if ok else "  FAIL: ") + what)
    failures += not ok


def part(test, *args):
    """One part of the test: what it trips over is a failure of that part, not the end of the test."""
    try:
        test(*args)
    except (Exception, SystemExit):
        check(False, f"{test.__name__}: stopped by {traceback.format_exc(limit=-2).strip()}")


def raises(f, *args):
    try:
        f(*args)
        return False
    except Exception:
        return True


# ---- a made-up battle

def inside(x, y):
    return PATCH[0] <= x <= PATCH[2] and PATCH[1] <= y <= PATCH[3]


def grid(step, at):
    """A value for each point of a grid over the whole field, row by row."""
    n = SIDE // step + 1
    return [at(i * step, j * step) for j in range(n) for i in range(n)]


def packed(values):
    runs = []
    for v in values:
        if runs and runs[-1][0] == v:
            runs[-1][1] += 1
        else:
            runs.append([v, 1])
    return "".join(chr(ord("a") + v) + str(n) for v, n in runs)


def survey(stands=lambda x, y: 0.0):
    """The ground line as the recorder wrote it before woods were kept."""
    n = SIDE // 4 + 1
    return {"k": "ground", "x0": 0.0, "y0": 0.0, "step": 4.0, "nx": n, "ny": n, "heights": grid(4, lambda x, y: round(10 + x / 40, 1)), "surface": grid(4, stands),
            "walk": "1" * (n * n), "places": [], "objects": [], "t": 3.0, "ms": 30.0, "frames": 100, "points": n * n}


def files(walk=lambda x, y: 1, **woods):
    """The ground line since version 4, its walking ground from the map's files."""
    n = SIDE // 2 + 1
    return {**survey(), "source": "files", "walk_x0": 0.0, "walk_y0": 0.0, "walk_step": 2.0, "walk_nx": n, "walk_ny": n, "walk_runs": packed(grid(2, walk)), **woods}


def listed(trees):
    return {"woods": "listed", "trees": [v for t in trees for v in t]}


def painted(at):
    n = SIDE // 5 + 1
    return {"woods": "painted", "wood_step": 5.0, "wood_nx": n, "wood_ny": n, "wood_runs": packed(grid(5, at))}


def recording(path, ground, version=4, in_header=False):
    """Two formations in opposite corners, so that the page shows the whole field; `ground` as its own line after the first frames."""
    head = {"k": "header", "version": version, "kind": "field", "scene": "scn_test", "date": "Winter 1, 1090", "hz": 2, "boundary": [0, 0, SIDE, 0, SIDE, SIDE, 0, SIDE], "teams": [
        {"team": 0, "side": "attacker", "role": "player", "tactics": 100, "men": 50}, {"team": 1, "side": "defender", "role": "enemy", "tactics": 60, "men": 50}]}
    lines = [head]
    for n in range(1, 7):
        rows = [{"id": f"t{t}f0", "team": t, "slot": 0, "class": "Infantry", "men": 50, "x": at, "y": at, "dx": 0.0, "dy": 1.0, "w": 30.0, "d": 6.0, "ai": bool(t), "morale": 60.0, "routing": 0, "killed": 0, "wounded": 0, "fled": 0}
                for t, at in ((0, 50.0), (1, 350.0))]
        lines.append({"k": "frame", "n": n, "t": n * 0.5, "teams": [{"team": 0, "men": 50}, {"team": 1, "men": 50}], "f": rows, "a": [50.0, 50.0, 0, 350.0, 350.0, 1], "ms": 0.2, "rays": 1})
        if version >= 4:
            lines[-1]["to_come"] = {"attacker": 0, "defender": 0}
        if n == 2 and ground and not in_header:
            lines.append(ground)
    if in_header:
        head["ground"] = {k: ground[k] for k in ("x0", "y0", "step", "nx", "ny", "heights")}
    lines.append({"k": "end", "t": 3.0, "frames": 6, "events": 0, "result": "player won"})
    path.write_text("".join(json.dumps(r, separators=(",", ":")) + "\n" for r in lines), encoding="utf-8")
    return path


# ---- the tool and its page

def run(rec, out, *args):
    out.mkdir(parents=True, exist_ok=True)
    p = subprocess.run([sys.executable, "-B", str(TOOL), str(rec), "--out", str(out), "--check", *args], capture_output=True, timeout=300)
    if p.returncode:
        raise RuntimeError(f"the tool ended with {p.returncode}: {p.stderr.decode('utf-8', 'replace')[-600:]}")
    return out / (rec.name.removesuffix(".gz").removesuffix(".jsonl") + ".html")


HEAD = """<script>window.probeErrors = []; window.probeWords = [];
window.onerror = (m, u, l) => { window.probeErrors.push(m + ' at line ' + l); };
for (const f of ['fillText', 'strokeText']) { const was = CanvasRenderingContext2D.prototype[f]; CanvasRenderingContext2D.prototype[f] = function (t) { window.probeWords.push(String(t)); return was.apply(this, arguments); }; }</script>"""
PROBE = """<script>setTimeout(() => {
  const c = [...document.querySelectorAll('canvas')].sort((a, b) => b.width * b.height - a.width * a.height)[0], out = { errors: window.probeErrors, words: document.body.innerText + ' ' + window.probeWords.join(' '), blocks: [], across: 0 };
  if (c) { const d = c.getContext('2d').getImageData(0, 0, c.width, c.height).data, s = 10, w = Math.floor(c.width / s), h = Math.floor(c.height / s); out.across = w;
    for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) { let v = [0, 0, 0]; for (let y = 0; y < s; y++) for (let x = 0; x < s; x++) { const k = ((j * s + y) * c.width + i * s + x) * 4; for (let q = 0; q < 3; q++) v[q] += d[k + q] * d[k + 3] / 255; } out.blocks.push(v.map(q => Math.round(q / s / s))); } }
  const pre = document.createElement('pre'); pre.id = 'probe'; pre.textContent = JSON.stringify(out); document.body.appendChild(pre);
}, 200);</script>"""


def look(page):
    """The page as it opens: its errors, the words on it (those drawn on the picture too), and the picture as blocks of 10 by 10 pixels."""
    exe = replay.browser(None)
    if not exe:
        raise RuntimeError("no Chrome or Edge here, so nobody looked at the page")
    text = page.read_text(encoding="utf-8").replace("<head>", "<head>" + HEAD, 1)
    if "window.probeErrors" not in text:
        text = HEAD + text
    probed = page.with_name("probe.html")
    probed.write_text(text.replace("</body>", PROBE + "</body>") if text.count("</body>") == 1 else text + PROBE, encoding="utf-8")
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
        p = subprocess.run([exe, "--headless=new", "--disable-gpu", "--no-first-run", "--window-size=1480,960", f"--user-data-dir={profile}", "--virtual-time-budget=20000", "--dump-dom",
                            probed.resolve().as_uri()], capture_output=True, timeout=180)
    found = re.search(r'<pre id="probe">(.*?)</pre>', p.stdout.decode("utf-8", "replace"), re.S)
    if not found:
        raise RuntimeError(f"the browser gave nothing back ({len(p.stdout)} bytes)")
    got = json.loads(htmllib.unescape(found.group(1)))
    got["says"] = WORDS in " ".join(got["words"].lower().split())
    return got


def changed(a, b):
    """The blocks in which two pictures differ, as (column, row)."""
    return [(k % a["across"], k // a["across"]) for k, (p, q) in enumerate(zip(a["blocks"], b["blocks"])) if max(abs(x - y) for x, y in zip(p, q)) > 4]


def middle(blocks):
    return tuple(sum(b[i] for b in blocks) / len(blocks) for i in (0, 1))


# ---- the tests

def test_runs():
    got = {t: list(replay.unpack_runs(t)) for t in ("a3b2", "d1", "c1a1c1")}
    check(got == {"a3b2": [0, 0, 0, 1, 1], "d1": [3], "c1a1c1": [2, 0, 2]}, f"contract: each run is its value's letter and its length ({got})")
    check(list(replay.unpack_runs("a1b1c1d1e1f1g1h1i1j1k1l1m1n1o1p1")) == list(range(16)), "contract: the letters go on to p for 15, as painted woods need them")
    check(list(replay.unpack_runs("")) == [] and list(replay.unpack_runs(None)) == [], "contract: an empty text or none is no points")
    values = [(i * i // 7) % 4 for i in range(5000)] + [1] * 700000 + [0]
    check(list(replay.unpack_runs(packed(values))) == values, "recorder.ground-kept: a whole field comes back point for point")
    broken = ["3a", "a", "a-1", "a3b", "ab2", "A3", "q2", "a3?", "?3", "a1.5", "a3b2c-4"]
    taken = [t for t in broken if not raises(lambda t=t: list(replay.unpack_runs(t)))]
    check(not taken, f"contract: broken text stops with an error, never with a shorter or guessed grid ({'taken: ' + ', '.join(taken) if taken else ', '.join(broken)})")


def test_woods_known():
    for says, ground in {"listed": files(**listed([(1.0, 2.0)])), "painted": files(**painted(lambda x, y: 3)), "none known": files(woods="none known")}.items():
        before = copy.deepcopy(ground)
        check(replay.woods_known(ground) == says and ground == before, f"recorder.woods-kept: a ground line that says {says} is taken at its word ({replay.woods_known(ground)})")
    check(replay.woods_known(files(**listed([]))) == "listed", "recorder.woods-kept: a map that lists its trees but has none on this field: that is known")
    check(replay.woods_known({**survey(), "source": "survey", "fault": "navmesh.bin: cut short", "woods": "none known"}) == "none known", "recorder.which-ground: with the survey instead of the files the woods are none known")
    old = {"no ground": None, "an empty one": {}, "the header's of version 1": {k: survey()[k] for k in ("x0", "y0", "step", "nx", "ny", "heights")}, "the survey of version 2 and 3": survey()}
    got = {name: replay.woods_known(g) for name, g in old.items()}
    check(all(v is None for v in got.values()), f"recorder.older-ground: for a recording from before nothing is said of woods, not that there are none ({got})")


def test_page(tmp):
    trees = [(x + 0.5, y + 0.5) for x in range(PATCH[0], PATCH[2], 4) for y in range(PATCH[1], PATCH[3], 4)]   # some 600 a hectare
    pages = {
        "listed trees": (files(**listed(trees)), {}), "listed, none here": (files(**listed([])), {}),
        "painted woods": (files(**painted(lambda x, y: 15 if inside(x, y) else 0)), {}), "painted, none here": (files(**painted(lambda x, y: 0)), {}),
        "closed ground": (files(lambda x, y: 0 if inside(x, y) else 1, **listed([])), {}), "a wall and a gate": (files(lambda x, y: (2 if y < 100 else 3) if inside(x, y) else 1, **listed([])), {}),
        "none known": (files(woods="none known"), {}), "the survey instead": ({**survey(), "source": "survey", "fault": "navmesh.bin: cut short", "woods": "none known", "walk_nx": 0, "walk_ny": 0}, {}),
        "no ground line": (None, {}), "version 3": (survey(), {"version": 3}), "version 2": (survey(), {"version": 2}), "something standing": (survey(lambda x, y: 9.0 if inside(x, y) else 0.0), {"version": 2}),
        "version 1": (survey(), {"version": 1, "in_header": True}),
    }
    seen = {}
    for i, (name, (ground, how)) in enumerate(pages.items()):
        try:
            seen[name] = look(run(recording(tmp / f"page{i}.jsonl", ground, **how), tmp / f"page{i}"))
        except Exception as e:
            check(False, f"recorder.ground-kept: {name}: no page ({e})")
            continue
        check(not seen[name]["errors"], f"recorder.{'older-ground' if how or ground is None else 'ground-kept'}: {name}: the page runs without an error ({'; '.join(seen[name]['errors']) or 'none'})")
    known = [n for n in ("listed trees", "listed, none here", "painted woods", "painted, none here", "closed ground", "a wall and a gate") if n in seen]
    unknown = [n for n in ("none known", "the survey instead", "no ground line", "version 3", "version 2", "version 1") if n in seen]
    for n in unknown:
        check(seen[n]["says"], f"{'battle-picture.not-known' if n in ('none known', 'the survey instead') else 'recorder.older-ground'}: {n}: the page says \"{WORDS}\"")
    for n in known:
        check(not seen[n]["says"], f"recorder.woods-kept: {n}: the page doesn't say so where the woods are known")

    # where on the picture that patch of ground lies, by the survey's own drawing of something standing there
    place = changed(seen["version 2"], seen["something standing"])
    check(len(place) > 20, f"recorder.older-ground: an older recording's own survey is still drawn ({len(place)} blocks)")
    wide = max(max(b[i] for b in place) - min(b[i] for b in place) for i in (0, 1))
    for what, rule, a, b in (("listed trees", "recorder.woods-kept", "listed trees", "listed, none here"), ("painted woods", "recorder.woods-kept", "painted woods", "painted, none here"),
                             ("ground men can't walk on, by the files", "recorder.ground-kept", "closed ground", "listed, none here")):
        got = changed(seen[a], seen[b])
        off = math.dist(middle(got), middle(place)) if got else math.inf
        check(got and off <= wide / 3 and len(got) <= 3 * len(place), f"{rule}: on the picture and at its place: {what} ({len(got)} blocks, {off:.1f} from the middle of {len(place)})")


def test_thinning(tmp):
    for name, ground in {"listed trees": files(**listed([(1.5, 2.5), (301.2, 399.9)])), "painted woods": files(**painted(lambda x, y: (x + y) % 16)), "the survey instead": {**survey(), "source": "survey", "fault": "flora.bin: missing", "woods": "none known"}, "an old one": survey()}.items():
        rec = recording(tmp / "thin.jsonl", ground)
        thin = tmp / "thinned.jsonl"
        run(rec, tmp / "thin", "--every", "3", "--trim-out", str(thin))
        got = replay.load(thin)[4]
        check(got == ground, f"recorder.ground-kept: a thinned recording keeps the ground line as it was: {name} ({'the same' if got == ground else sorted(set(ground) - set(got or {})) or 'other values'})")


def test_real(tmp, quick):
    if quick:
        return
    done = set()
    for rec in sorted((ROOT / "docs" / "battle-discovery").glob("*/battle-*.jsonl.gz"), key=lambda p: p.stat().st_size):
        with gzip.open(rec, "rt", encoding="utf-8") as f:
            version = json.loads(f.readline())["version"]
        if version in done or version >= 4:
            continue
        done.add(version)
        name = rec.name.split(".")[0]
        page = look(run(rec, tmp / name, "--every", "50", "--agents", "20"))
        check(not page["errors"] and page["says"], f"recorder.older-ground: {name} (version {version}) still has its page, and it says \"{WORDS}\" ({'; '.join(page['errors']) or page['says']})")
    check(len(done) >= 2, f"recorder.older-ground: real recordings of older versions are here ({sorted(done)})")


def use(tool):
    global TOOL, replay
    sys.dont_write_bytecode = True
    TOOL = tool
    spec = importlib.util.spec_from_file_location("battle_replay", TOOL)
    replay = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(replay)


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description="Tests of the unit recorder-ground, the replay's half")
    ap.add_argument("--tool", default=str(ROOT / "scripts" / "battle-replay.py"))
    ap.add_argument("--quick", action="store_true", help="none of the real recordings")
    a = ap.parse_args()
    use(Path(a.tool).resolve())
    sys.stdout.reconfigure(encoding="utf-8")
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
        tmp = Path(folder)
        part(test_runs)
        part(test_woods_known)
        part(test_page, tmp)
        part(test_thinning, tmp)
        part(test_real, tmp, a.quick)
    print("ALL CHECKS PASSED" if not failures else f"{failures} CHECK(S) FAILED")
    sys.exit(1 if failures else 0)
