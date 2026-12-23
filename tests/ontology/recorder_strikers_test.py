#!/usr/bin/env python3
"""
The unit recorder-strikers (ontology/units.yaml), the replay's half: scripts/battle-replay.py names whose blow took each man off the field.
Written from the unit's entries and its contract alone, without seeing the code; each check begins with the id of the entry it tests. The
module's half is tests/SmokeTest/RecorderStrikers.cs.

    python tests/ontology/recorder_strikers_test.py [--tool <battle-replay.py>] [--quick] [--jobs 4]

It runs the tool on made-up battles and on the real recordings in docs/battle-discovery, which were made before strikers were named (--quick:
on the two smallest), --jobs of them at a time. What the page shows is read by a headless Chrome or Edge with a profile of its own; without one those checks fail, since
nothing else sees them. Plain Python; ends with code 1 when a check fails.
"""
import argparse
import contextlib
import copy
import gzip
import html as htmllib
import importlib.util
import io
import json
import random
import re
import subprocess
import sys
import tempfile
import traceback
from collections import Counter
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SENTENCE = "This recording doesn't name strikers."
LOSSES = ("killed", "wounded", "fled")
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


# ---- made-up battles

def header(version=3):
    # the teams on purpose not in their numbers' order, two of them on one side
    return {"k": "header", "version": version, "kind": "field", "scene": "scn_test", "date": "Winter 1, 1090", "hz": 2, "teams": [
        {"team": 1, "side": "attacker", "role": "enemy", "tactics": 60, "men": 900},
        {"team": 0, "side": "defender", "role": "player", "tactics": 275, "men": 600},
        {"team": 2, "side": "defender", "role": "ally", "tactics": 100, "men": 300}]}


def row(fid, men, by=None, fled=0, killed=None):
    """A formation's row as the recorder writes it; its killed and knocked out are its `by` added up."""
    fell = sum((by or {}).values())
    k = fell // 3 if killed is None else killed
    team, slot = int(fid[1]), fid[3:]
    r = {"id": fid, "team": team, "slot": -1 if not men or slot == "x" else int(slot), "class": "Infantry", "men": men, "x": 100.0 + 50 * team, "y": 80.0, "dx": 0.0, "dy": 1.0,
         "w": 30.0, "d": 6.0, "ai": team != 0, "morale": 60.0, "routing": 0, "killed": k, "wounded": fell - k, "fled": fled}
    if not men:
        r = {**{key: v for key, v in r.items() if key != "class"}, "x": 0.0, "y": 0.0, "dy": 0.0, "w": 0.0, "d": 0.0, "morale": 0.0, "ai": False}
    if by:
        r["by"] = dict(by)
    return r


def frame(n, rows):
    teams = [{"team": t, "men": sum(r.get("men", 0) for r in rows if r["team"] == t)} for t in (0, 1, 2)]
    return {"k": "frame", "n": n, "t": n * 0.5, "teams": teams, "f": rows, "a": [100.0, 80.0, 0, 150.0, 80.0, 1], "ms": 0.2, "rays": 1}


def last_losses(n, rows):
    """The one last frame for men who fell after the last snapshot: only losses, no place and no men."""
    return {"k": "frame", "n": n, "t": n * 0.5, "teams": [], "f": [{k: r[k] for k in ("id", "team", "slot", "killed", "wounded", "by") if k in r} for r in rows]}


def small():
    """A short battle whose sums, up to each frame and over all of it, are all different numbers; its frames' numbers have gaps and don't begin at 0."""
    return header(), [
        frame(4, [row("t1f0", 400, {"me": 13}), row("t1f1", 90, fled=71), row("t0f0", 500, {"t1f0": 5}), row("t0f1", 95), row("t2f0", 300)]),
        frame(9, [row("t1f0", 346, {"me": 24, "t0f1": 30}), row("t1f1", 60), row("t0f0", 481, {"engines:attacker": 19}), row("t0f1", 95), row("t2f0", 282, {"t1f0": 18})]),
        frame(15, [row("t1f0", 346), row("t1f1", 0, {"engines:defender": 29, "unknown": 31}), row("t0f0", 438, {"t0f1": 43}), row("t0f1", 95), row("t2f0", 282)]),
        last_losses(16, [row("t1fx", 0, {"t0f1": 11}), row("t0f0", 0, {"t1f0": 9})])]


SMALL = {4: {"attacker": {"me": 13}, "defender": {"t1f0": 5}},
         9: {"attacker": {"me": 37, "t0f1": 30}, "defender": {"t1f0": 23, "engines:attacker": 19}},
         15: {"attacker": {"me": 37, "t0f1": 30, "engines:defender": 29, "unknown": 31}, "defender": {"t1f0": 23, "engines:attacker": 19, "t0f1": 43}},
         16: {"attacker": {"me": 37, "t0f1": 41, "engines:defender": 29, "unknown": 31}, "defender": {"t1f0": 32, "engines:attacker": 19, "t0f1": 43}}}


def long_battle(seed, frames=61):
    """A longer battle by chance: formations melt away and are gone from the frames after, some men run, some fall after the last frame."""
    c = random.Random(seed)
    men = {"t0f0": 120, "t0f1": 60, "t0f2": 25, "t1f0": 150, "t1f1": 40, "t1f5": 12, "t2f0": 70}
    strikers = ["t0f0", "t0f1", "t1f0", "t1f1", "t2f0", "t1fx", "me", "engines:attacker", "engines:defender", "unknown"]
    out = []
    for n in range(1, frames + 1):
        rows = []
        for fid in [f for f in men if men[f] > 0]:
            by, fled = Counter(), 0
            for _ in range(c.choice([0, 0, 1, 2, 5])):
                if men[fid] == 0:
                    break
                men[fid] -= 1
                if c.random() < 0.2:
                    fled += 1
                else:
                    by[c.choice(strikers)] += 1
            rows.append(row(fid, men[fid], by, fled, killed=c.randint(0, sum(by.values()))))
        if c.random() < 0.15:
            rows.append(row("t1fx", 0, {c.choice(strikers): 1}))
        out.append(frame(n, rows))
    out.append(last_losses(frames + 1, [row("t0f0", 0, {"t1f0": 2, "unknown": 1}), row("t1f0", 0, {"me": 1})]))
    return header(), out


# ---- what the numbers should be, reckoned here from the frames

def by_side(head, frames, upto=None):
    side = {t["team"]: t["side"] for t in head["teams"]}
    out = {"attacker": Counter(), "defender": Counter()}
    for f in frames:
        if upto is None or f["n"] <= upto:
            for r in f["f"]:
                out[side[r["team"]]].update(r.get("by") or {})
    return {s: dict(c) for s, c in out.items()}


def by_formation(frames, upto=None):
    """Each formation's killed, knocked out, fled and strikers' men, up to a frame."""
    out = {}
    for f in frames:
        if upto is None or f["n"] <= upto:
            for r in f.get("f") or []:
                c = out.setdefault(r["id"], Counter())
                c.update({k: r.get(k, 0) for k in LOSSES})
                c.update({"by " + s: n for s, n in (r.get("by") or {}).items()})
    return {fid: +c for fid, c in out.items() if +c}


def clean(losses):
    """As the contract gives it: both sides, striker to men; a striker with no men says nothing."""
    assert set(losses) == {"attacker", "defender"}, f"the sides are {sorted(losses)}"
    return {s: {k: n for k, n in d.items() if n} for s, d in losses.items()}


# ---- the tool

def write(path, head, frames):
    events = [{"k": "event", "t": 0.1, "n": 0, "what": "deployment_end"}]
    end = {"k": "end", "t": frames[-1]["t"], "frames": len(frames), "result": "player won", "frame_ms_median": 0.2, "frame_ms_max": 0.4}
    path.write_text("".join(json.dumps(r) + "\n" for r in [head, *events, *frames, end]), encoding="utf-8")
    return path


def run(recording, out, *args):
    """The tool as a user runs it, without pictures; the page it made."""
    p = subprocess.run([sys.executable, str(TOOL), str(recording), "--out", str(out), "--check", *args], capture_output=True, text=True, encoding="utf-8", errors="replace")
    pages = list(Path(out).glob("*.html"))
    if p.returncode or len(pages) != 1:
        raise RuntimeError(f"battle-replay.py ended with {p.returncode}, {len(pages)} pages: {p.stderr[-600:]}")
    return pages[0]


def thinned(recording, folder, every, *args):
    """The recording with only every Nth frame kept: as --trim-out writes it, and as the page holds it."""
    folder.mkdir()
    page = run(recording, folder, "--every", str(every), "--trim-out", str(folder / "thin.jsonl"), *args)
    held = next(line for line in page.read_text(encoding="utf-8").splitlines() if line.startswith("const REC = "))
    head, frames, *_ = replay.load(folder / "thin.jsonl")
    return head, frames, json.loads(held[len("const REC = "):].rstrip().rstrip(";"))["frames"]


# Reads the page as a person would: its words when it opens, then with the slider moved to each frame. Every piece of text stands apart.
PROBE = """<script>(async () => {
  const words = id => { const e = document.getElementById(id); if (!e) return null; const w = document.createTreeWalker(e, NodeFilter.SHOW_TEXT), out = []; while (w.nextNode()) out.push(w.currentNode.data); return out.join(' '); };
  const wait = () => new Promise(done => setTimeout(done, 20)), seen = [], s = document.getElementById('slider'), read = () => seen.push([words('clock'), words('strikers')]);
  await wait(); read();
  for (let i = 0; s && i <= Math.min(+s.max, 12); i++) { s.value = i; s.dispatchEvent(new Event('input', { bubbles: true })); await wait(); read(); }
  const pre = document.createElement('pre'); pre.id = 'probe'; pre.textContent = JSON.stringify({ seen, errors: window.probeErrors }); document.body.appendChild(pre);
})();</script>"""


def look(page, at=None):
    """[(frame's number, the words in the element `strikers`)]: as the page opens at a frame, then at each of its first 13 frames; and its errors."""
    exe = replay.browser(None)
    if not exe:
        raise RuntimeError("no Chrome or Edge here, so nobody looked at the page")
    text = page.read_text(encoding="utf-8")
    text = text.replace("<head>", "<head><script>window.probeErrors = []; window.onerror = (m, u, l) => { window.probeErrors.push(m + ' at line ' + l); };</script>", 1)
    probed = page.with_name("probe.html")
    probed.write_text(text.replace("</body>", PROBE + "</body>") if text.count("</body>") == 1 else text + PROBE, encoding="utf-8")
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
        p = subprocess.run([exe, "--headless=new", "--disable-gpu", "--no-first-run", f"--user-data-dir={profile}", "--virtual-time-budget=20000", "--dump-dom",
                            probed.resolve().as_uri() + (f"#n={at}" if at else "")], capture_output=True, timeout=180)
    found = re.search(r'<pre id="probe">(.*?)</pre>', p.stdout.decode("utf-8", "replace"), re.S)
    if not found:
        raise RuntimeError(f"the browser gave no words back ({len(p.stdout)} bytes)")
    got = json.loads(htmllib.unescape(found.group(1)))
    number = lambda clock: int(m.group(1)) if (m := re.search(r"frame (\d+)", clock or "")) else None
    return [(number(clock), None if words is None else " ".join(words.split())) for clock, words in got["seen"]], got["errors"]


def missing(words, losses, whole):
    """The numbers the page should show at this moment, and doesn't."""
    shown = {int(n) for n in re.findall(r"(?<!\w)(?<!\d\.)\d+(?!\w|\.\d)", words or "")}
    return sorted({n for part_ in (losses, whole) for d in part_.values() for n in d.values()} - shown)


# ---- the tests

def test_named():
    check(replay.strikers_named(header(3)) is True, "recorder.loss-names-striker: a recording of version 3 names strikers")
    check(replay.strikers_named(header(1)) is False and replay.strikers_named(header(2)) is False, "recorder.old-recordings: one of version 1 or 2 doesn't")


def test_losses():
    head, frames = small()
    before = copy.deepcopy((head, frames))
    got = {n: clean(replay.losses_by_striker(head, frames, n)) for n in (16, 4, 15, 9)}
    for n in sorted(SMALL):
        check(got[n] == SMALL[n], f"recorder.replay-shows-strikers: up to and including frame {n}: {got[n]}")
    whole = clean(replay.losses_by_striker(head, frames))
    check(whole == SMALL[16], f"recorder.last-losses: the whole battle counts the men who fell after the last snapshot too: {whole}")
    check((head, frames) == before, "recorder.replay-shows-strikers: counting leaves the recording as it was")
    check(whole["defender"].get("t0f1") == 43 and "t0f1" in whole["attacker"], "recorder.own-side-too: the 43 men my archers struck down on their own side are that side's losses, by them")
    check(whole["attacker"].get("engines:defender") == 29 and whole["defender"].get("engines:attacker") == 19, "recorder.engines-apart: each side's engines stand apart from its formations")
    check(whole["defender"].get("t1f0") == 32, "recorder.replay-shows-strikers: my own team's and my ally's men are one side's losses")
    check(sum(whole["attacker"].values()) == 138, "recorder.loss-names-striker: the 71 men who ran away are nobody's")

    mine = [frame(1, [row("t1f0", 100, {"me": 40, "t0f1": 60})])]
    check(clean(replay.losses_by_striker(header(), mine))["attacker"] == {"me": 40, "t0f1": 60}, "recorder.me-apart: my bow kills 40 while my archers kill 60: me 40, the archers 60")

    quiet = [frame(0, [row("t1f0", 100), row("t0f0", 100, fled=3)]), frame(1, [row("t1f0", 90, {"me": 10}), row("t0f0", 100)])]
    check(replay.losses_by_striker(header(), quiet, 0) == {"attacker": {}, "defender": {}}, "recorder.replay-shows-strikers: up to a frame numbered 0, before anybody fell, both sides are there and empty")


def passes_over(name, head, frames, events):
    """A last frame of losses only is counted, and the frames for the pictures are those they would be without it."""
    head = {**head, "version": 3}
    n = frames[-1]["n"] + 1
    longer = frames + [last_losses(n, [row("t1f0", 0, {"me": 2, "t0f0": 1})])]
    was, now = replay.key_frames(head, frames, events), replay.key_frames(head, longer, events)
    check(now == was, f"recorder.last-losses: {name}: a last frame of losses only moves none of the pictures ({now if now == was else f'{was} became {now}'})")
    before, after = clean(replay.losses_by_striker(head, frames)), clean(replay.losses_by_striker(head, longer))
    side = {t["team"]: t["side"] for t in head["teams"]}[1]
    check(sum(after[side].values()) == sum(before[side].values()) + 3 and after[side].get("me", 0) == before[side].get("me", 0) + 2, f"recorder.last-losses: {name}: and its men are counted")


def test_last_losses():
    head, frames = long_battle(21)
    frames = frames[:-1]
    n = frames[-1]["n"]
    # something that happens at the very last snapshot points at the frame after it: with none there, at the snapshot itself
    events = [{"k": "event", "t": 1.0, "n": 1, "what": "deployment_end"}, {"k": "event", "t": 5.0, "n": 9, "what": "contact"}, {"k": "event", "t": n * 0.5, "n": n, "what": "rout"}]
    passes_over("a made-up battle", head, frames, events)


def test_sums():
    for seed in range(5):
        head, frames = long_battle(seed)
        side = {t["team"]: t["side"] for t in head["teams"]}
        wrong = None
        for n in [f["n"] for f in frames] + [None]:
            got = clean(replay.losses_by_striker(head, frames, n))
            fell = Counter()
            for f in frames:
                if n is None or f["n"] <= n:
                    for r in f["f"]:
                        fell[side[r["team"]]] += r.get("killed", 0) + r.get("wounded", 0)
            if got != by_side(head, frames, n) or any(sum(got[s].values()) != fell[s] for s in got):
                wrong = wrong or f"frame {n}: {got} for {by_side(head, frames, n)}"
        check(wrong is None, f"recorder.sums-agree: battle {seed + 1}: at every frame each side's strikers add up to its killed and knocked out ({wrong or str(len(frames)) + ' frames'})")


def thinning(name, recording, folder, every, *args, loaded=None):
    """However a recording is thinned, a kept frame carries the losses of those left out before it."""
    head, full, *_ = loaded or replay.load(recording)
    must = {f["n"] for i, f in enumerate(full) if i % every == 0 or i == len(full) - 1}
    may = must | {[f["n"] for f in full if f["teams"]][-1]}   # the last snapshot, before a frame of losses only
    _, trimmed, held = thinned(recording, folder, every, *args)
    whole = by_formation(full)
    for what, frames in (("the file from --trim-out", trimmed), ("the page", held)):
        wrong = []
        keep = [f["n"] for f in frames]
        if keep != sorted(keep) or not must <= set(keep) <= may:
            wrong.append(f"kept {len(frames)} frames, not {len(must)}")
        for n in keep if len(keep) < 200 else keep[:: len(keep) // 60] + keep[-1:]:
            if by_formation(frames, n) != by_formation(full, n):
                wrong.append(f"up to frame {n} other losses")
        if head["version"] < 3 and any("by" in r for f in frames for r in f["f"]):
            wrong.append("strikers made up")
        rows = {f["n"]: {r["id"]: r for r in f["f"]} for f in full}
        for f in frames:
            if len(f["f"]) != len({r["id"] for r in f["f"]}):
                wrong.append(f"frame {f['n']}: a formation twice")
            for r in f["f"]:
                was = rows[f["n"]].get(r["id"])
                if was is None and (r.get("men", 0) != 0 or r.get("slot") != -1 or r.get("team") != int(r["id"][1])):
                    wrong.append(f"frame {f['n']}: {r['id']} came back as {r}")
                elif was is not None and {k: v for k, v in r.items() if k not in LOSSES + ("by",)} != {k: v for k, v in was.items() if k not in LOSSES + ("by",)}:
                    wrong.append(f"frame {f['n']}: {r['id']} is not as it was recorded")
        if head["version"] >= 3 and clean(replay.losses_by_striker(head, frames)) != by_side(head, full):
            wrong.append("other strikers over the whole battle")
        total = Counter()
        for c in whole.values():
            total.update({k: c[k] for k in LOSSES})
        check(not wrong, f"recorder.thinning-loses-no-one: {name}, every {every} of {len(full)} frames, {what}: no loss is lost ({'; '.join(wrong[:3]) or ', '.join(f'{total[k]} {k}' for k in LOSSES)})")


def test_thinning(tmp):
    for seed, every in ((11, 2), (12, 3), (13, 7), (14, 1000)):
        head, frames = long_battle(seed)
        thinning("a made-up battle", write(tmp / f"thin{seed}.jsonl", head, frames), tmp / f"thin{seed}", every)
    head, frames = long_battle(15)
    head["version"] = 2
    for f in frames:
        for r in f["f"]:
            r.pop("by", None)
    thinning("the same without strikers", write(tmp / "thin15.jsonl", head, frames), tmp / "thin15", 4)


def page_shows(name, page, expected, at=None):
    seen, errors = look(page, at)
    whole = expected[max(expected)]
    check(not errors, f"recorder.replay-shows-strikers: {name}: the page runs without an error ({'; '.join(errors) or 'none'})")
    check([n for n, _ in seen[1:]] in (sorted(expected), sorted(expected)[:-1]) and (at is None or seen[0][0] == at), f"recorder.replay-shows-strikers: {name}: it plays every snapshot ({[n for n, _ in seen]})")
    for n, words in seen[:1] + seen[1:]:
        gone = missing(words, expected[n], whole)
        check(bool(words) and not gone, f"recorder.replay-shows-strikers: {name}: at frame {n} it shows each striker's men up to then and over the whole battle ({f'{gone} missing in: {words}' if gone else words})")
    check(all(words and SENTENCE not in words for _, words in seen), f"recorder.old-recordings: {name}: it doesn't say that strikers aren't named")


def test_page(tmp):
    head, frames = small()
    rec = write(tmp / "small.jsonl", head, frames)
    (tmp / "small").mkdir()
    page_shows("a short battle", run(rec, tmp / "small"), SMALL, at=9)
    (tmp / "small2").mkdir()
    page_shows("the same thinned", run(rec, tmp / "small2", "--every", "2"), {n: SMALL[n] for n in (4, 15, 16)}, at=15)
    texts = []
    for i, fid in enumerate(("t1f0", "t0f0")):
        (tmp / f"side{i}").mkdir()
        one = [frame(1, [row("t1f0", 100), row("t0f0", 100)]), frame(2, [row(f, 88 if f == fid else 100, {"unknown": 12} if f == fid else None) for f in ("t1f0", "t0f0")])]
        texts.append(look(run(write(tmp / f"side{i}.jsonl", header(), one), tmp / f"side{i}"))[0][-1][1])
    check(all(texts) and texts[0] != texts[1], f"recorder.replay-shows-strikers: the page tells which side lost the men ({texts[0]} / {texts[1]})")
    quiet = [frame(1, [row("t1f0", 100), row("t0f0", 100)]), frame(2, [row("t1f0", 100), row("t0f0", 97, fled=3)])]
    (tmp / "quiet").mkdir()
    seen, errors = look(run(write(tmp / "quiet.jsonl", header(), quiet), tmp / "quiet"))
    check(not errors and all(w is not None and SENTENCE not in w for _, w in seen), "recorder.old-recordings: a new recording in which nobody fell isn't taken for an old one")


def one_real(tmp, rec, looked_at):
    name = rec.name.split(".")[0]
    loaded = replay.load(rec)
    head, frames, events, *_ = loaded
    passes_over(name, head, frames, events)
    got = [replay.losses_by_striker(head, frames, n) for n in (None, frames[0]["n"], frames[len(frames) // 2]["n"])]
    check(replay.strikers_named(head) is False and all(g == {"attacker": {}, "defender": {}} for g in got), f"recorder.old-recordings: {name} (version {head['version']}): no strikers named, both sides there and empty, nobody unknown")
    thinning(name, rec, tmp / name, 50, "--agents", "20", loaded=loaded)
    if not looked_at:
        return
    seen, errors = look(tmp / name / (name + ".html"), at=frames[100]["n"])
    check(not errors and len(seen) > 5 and all(n is not None for n, _ in seen), f"recorder.old-recordings: {name} still plays ({'; '.join(errors) or [n for n, _ in seen]})")
    check(all(w == SENTENCE for _, w in seen), f"recorder.old-recordings: and its page says that strikers aren't named ({seen[0][1]})")


def real_alone(tool, tmp, rec, looked_at):
    """One real recording in a process of its own: what it printed, and how many checks failed."""
    use(tool)
    said = io.StringIO()
    with contextlib.redirect_stdout(said):
        part(one_real, tmp, rec, looked_at)
    return said.getvalue(), failures


def test_real(tmp, quick, jobs):
    global failures
    recordings = sorted((ROOT / "docs" / "battle-discovery").glob("*/battle-*.jsonl.gz"), key=lambda p: p.stat().st_size)
    check(len(recordings) >= 7, f"recorder.old-recordings: the real recordings are here ({len(recordings)})")
    looked, work = set(), []
    for rec in recordings[:2] if quick else recordings:
        with gzip.open(rec, "rt", encoding="utf-8") as f:
            version = json.loads(f.readline())["version"]
        work.append((TOOL, tmp, rec, version not in looked))   # the page of one recording of each version is looked at
        looked.add(version)
    with ProcessPoolExecutor(jobs) as pool:
        for said, failed in [f.result() for f in [pool.submit(real_alone, *w) for w in reversed(work)]][::-1]:   # the longest first
            print(said, end="")
            failures += failed


def use(tool):
    global TOOL, replay
    sys.dont_write_bytecode = True
    TOOL = tool
    spec = importlib.util.spec_from_file_location("battle_replay", TOOL)
    replay = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(replay)


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description="Tests of the unit recorder-strikers, the replay's half")
    ap.add_argument("--tool", default=str(ROOT / "scripts" / "battle-replay.py"))
    ap.add_argument("--quick", action="store_true", help="only the two smallest real recordings")
    ap.add_argument("--jobs", type=int, default=4, help="how many real recordings at a time")
    a = ap.parse_args()
    use(Path(a.tool).resolve())
    sys.stdout.reconfigure(encoding="utf-8")
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
        tmp = Path(folder)
        part(test_named)
        part(test_losses)
        part(test_sums)
        part(test_last_losses)
        part(test_thinning, tmp)
        part(test_page, tmp)
        part(test_real, tmp, a.quick, a.jobs)
    print("ALL CHECKS PASSED" if not failures else f"{failures} CHECK(S) FAILED")
    sys.exit(1 if failures else 0)
