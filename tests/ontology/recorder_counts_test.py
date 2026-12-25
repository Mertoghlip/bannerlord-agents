#!/usr/bin/env python3
"""
The unit recorder-counts (ontology/units.yaml), the replay's half: scripts/battle-replay.py shows how many men are still to come, and what each
formation's men carry, ride and can do. Written from the unit's entries and its contract alone, without seeing the code; each check begins with the
id of the entry it tests, or with "contract". The module's half is tests/SmokeTest/RecorderCounts.cs.

    python tests/ontology/recorder_counts_test.py [--tool <battle-replay.py>] [--quick]

It runs the tool on made-up battles and on two of the real recordings in docs/battle-discovery, which were made before these numbers were noted (--quick:
on the smallest). The made-up battles and the way the tool is run are recorder_strikers_test.py's. What the page shows is read by a headless Chrome or
Edge with a profile of its own; without one those checks fail, since nothing else sees them. Plain Python; ends with code 1 when a check fails.
"""
import argparse
import copy
import gzip
import html as htmllib
import json
import random
import re
import subprocess
import sys
import tempfile
from collections import Counter
from pathlib import Path

sys.dont_write_bytecode = True
import recorder_strikers_test as base
from recorder_strikers_test import check, part, row

SENTENCE = "This recording doesn't count men still to come, arrows and shields."
FIELDS = ("arrows", "archers", "dry", "shields", "spears", "javelins", "throwers", "mounted")
UNKNOWN = {"attacker": -1, "defender": -1}


# ---- a made-up battle

def kit(first, **other):
    """A formation's row in a count: sixteen numbers in a row from this one on, so that every number shown can be told from the others."""
    return {**dict(zip(FIELDS, range(first, first + 8))), "steps": list(range(first + 8, first + 16)), **other}


def count(start, to, rows=None):
    return {"from": float(start), "to": float(to), "known": False} if rows is None else {"from": float(start), "to": float(to), "known": True, "f": rows}


def frame(n, rows, attacker, defender, counted=None):
    f = {**base.frame(n, rows), "to_come": {"attacker": attacker, "defender": defender}}
    return f if counted is None else {**f, "count": counted}


def last_count(n, counted):
    """The one last frame for a count that ended after the last snapshot: no teams, no formations, nothing asked of the game."""
    return {"k": "frame", "n": n, "t": n * 0.5, "teams": [], "f": [], "to_come": dict(UNKNOWN), "count": counted}


FIRST = count(31, 33.25, {"t1f0": kit(110), "t0f0": kit(130), "t1f8": kit(150), "t1f1": kit(170)})
DROPPED = count(41, 46)
SECOND = count(51, 51.75, {"t0f0": kit(210, arrows=0, archers=0, dry=0, steps=[0, 219, 0, 0, 220, 221, 222, 0]), "t2f0": kit(230), "t1f8": kit(250, shields=-1)})
NOBODY = count(61, 61, {})
LAST = count(71, 73)


def small():
    """A short battle in which every kind of count comes up; its frames' numbers have gaps and don't begin at 0. With each frame's number: the latest count by then."""
    field = [row("t1f0", 400), row("t1f1", 90), row("t1f8", 40), row("t0f0", 500), row("t2f0", 300)]
    later = [r for r in field if r["id"] != "t1f1"]   # the men counted there are gone since
    frames = [frame(3, field, 701, 802), frame(5, field, 703, 804, FIRST), frame(8, later, 705, 806), frame(12, later, 707, 808, DROPPED), frame(13, later, 709, 810),
              frame(20, later, 711, 812, SECOND), frame(21, later, 0, -1), frame(25, later, -1, 0, NOBODY), last_count(26, LAST)]
    return base.header(4), frames, {3: None, 5: FIRST, 8: FIRST, 12: DROPPED, 13: DROPPED, 20: SECOND, 21: SECOND, 25: NOBODY, 26: LAST}


def long_battle(seed, ends):
    """A longer battle by chance with counts of all kinds, some in frames one after the other; ends: what the last frame holds (losses, a count, both or neither)."""
    c = random.Random(seed)
    head, frames = base.long_battle(seed)
    head["version"] = 4
    some = lambda n: count(n * 0.5 - 1, n * 0.5 - 0.25, {f: kit(c.randrange(900), steps=[c.randrange(9) for _ in range(8)]) for f in c.sample(["t0f0", "t0f1", "t1f0", "t1f8", "t2f0"], c.randrange(4))} if c.random() < 0.7 else None)
    come = [300, 200]
    for f in frames[:-1]:
        come = [max(0, v - c.randrange(12)) for v in come]
        f["to_come"] = dict(zip(("attacker", "defender"), come))
        if c.random() < 0.3:
            f["count"] = some(f["n"])
    frames[-1]["to_come"] = dict(UNKNOWN)
    if ends == "a count":
        frames[-1] = last_count(frames[-1]["n"], some(frames[-1]["n"]))
    elif ends == "both":
        frames[-1]["count"] = some(frames[-1]["n"])
    elif ends == "neither":
        frames.pop()
    return head, frames


def latest(frames, n):
    """The latest count up to a frame, reckoned here."""
    found = None
    for f in frames:
        if f["n"] <= n and "count" in f:
            found = f["count"]
    return found


# ---- the page, read as a person would: its words as it opens, then at its last frame, its first, and each one after it

PROBE = """<script>(async () => {
  const words = id => { const e = document.getElementById(id); if (!e) return null; const w = document.createTreeWalker(e, NodeFilter.SHOW_TEXT), out = []; while (w.nextNode()) out.push(w.currentNode.data); return out.join(' '); };
  const wait = () => new Promise(done => setTimeout(done, 20)), seen = [], s = document.getElementById('slider'), read = () => seen.push([words('clock'), words('counts'), words('frame')]);
  await wait(); read();
  const go = async i => { s.value = i; s.dispatchEvent(new Event('input', { bubbles: true })); await wait(); read(); };
  if (s) { await go(+s.max); for (let i = 0; i <= Math.min(+s.max, 12); i++) await go(i); }
  const pre = document.createElement('pre'); pre.id = 'probe'; pre.textContent = JSON.stringify({ seen, errors: window.probeErrors }); document.body.appendChild(pre);
})();</script>"""


def look(page, at=None):
    """[(frame's number, the words in the element `counts`, those in the table of the formations)] and the page's errors."""
    exe = base.replay.browser(None)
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
    return [(number(clock), None if words is None else " ".join(words.split()), field or "") for clock, words, field in got["seen"]], got["errors"]


def numbers(words):
    """Every number standing by itself, a time's `s` allowed; the digits in a formation's id are none."""
    return [float(n) for n in re.findall(r"(?<![\w.])\d+(?:\.\d+)?(?=s?(?!\w))", words)]


def of(counted):
    """All numbers of a count but 0 and not known, with the time it began."""
    return {counted["from"]} | {float(v) for r in (counted.get("f") or {}).values() for v in [r[k] for k in FIELDS] + r["steps"] if v > 0}


def in_order(wanted, among):
    rest = iter(among)
    return all(v in rest for v in wanted)


def faults(words, shown, come, field, every):
    """What is wrong with the words shown at one moment. shown: the count that should be; field: the formations then on the field; every: all counts of the recording."""
    if words is None:
        return ["there is no element `counts`"]
    out, seen, told = [], set(numbers(words)), "not known" in words.lower()
    parts = re.split(r"\b(t\d+f(?:\d+|x))\b", words)
    by = {}
    for fid, after in zip(parts[1::2], parts[2::2]):
        by[fid] = by.get(fid, "") + " " + after
    if SENTENCE in words:
        out.append("it says that nothing was counted")
    if re.search(r"(?<!\d)[-\u2212]\s?1(?![\d.])", words):
        out.append("a -1 is shown")
    out += [f"{v} {side} still to come missing" for side, v in come.items() if v >= 0 and v not in seen]
    if not told and (shown is None or not shown["known"] or -1 in come.values()):
        out.append("it doesn't say what is not known")
    if shown is not None and shown["from"] not in seen:
        out.append(f"the time {shown['from']:g} missing")
    foreign = set().union(*(of(c) for c in every if c is not shown)) - (of(shown) if shown else set())
    if seen & foreign:
        out.append(f"numbers of another count: {sorted(seen & foreign)[:6]}")
    rows = (shown or {}).get("f") or {}
    for fid, r in rows.items():
        have = Counter(numbers(by.get(fid, "")))
        lacking = Counter(float(v) for v in [r[k] for k in FIELDS] + r["steps"] if v >= 0) - have
        if lacking:
            out.append(f"{fid} lacks {[f'{v:g}' for v in sorted(lacking)][:8]}")
        elif not in_order(r["steps"], numbers(by[fid])):
            out.append(f"{fid}: its steps are out of order")
        if -1 in r.values() and "not known" not in by.get(fid, "").lower():
            out.append(f"{fid}: a number that isn't known isn't said to be")
    out += [f"{fid} has no row in the count and yet a 0" for fid in field if fid not in rows and 0 in numbers(by.get(fid, ""))]
    return out


# ---- the tests

def test_noted():
    got = {v: base.replay.counts_noted(base.header(v)) for v in (1, 2, 3, 4, 5)}
    check(got == {1: False, 2: False, 3: False, 4: True, 5: True}, f"recorder.old-without-counts: recordings note these numbers since version 4 ({got})")
    check(base.replay.counts_noted({k: v for k, v in base.header(1).items() if k != "version"}) is False, "recorder.old-without-counts: one whose header names no version doesn't")


def test_count_at():
    _, frames, by_then = small()
    before = copy.deepcopy(frames)
    at = base.replay.count_at
    for n, what in ((3, "before the first count there is none"), (5, "in the frame of a count, that one"), (8, "between two counts, the one before"), (12, "a dropped count is the latest one too"),
                    (13, "after a dropped count no older one takes its place"), (20, "then the next"), (21, "and it stays the latest"), (25, "one that found nobody counts as well"), (26, "and one in the last frame, with nothing else in it")):
        got = at(frames, n)
        check(got == by_then[n], f"recorder.replay-shows-counts: {what} (frame {n}: {got and ('from %g, %s' % (got['from'], 'known' if got['known'] else 'not known'))})")
    early = [frame(0, [row("t0f0", 10)], 1, 2, FIRST), frame(1, [row("t0f0", 10)], 1, 2)]
    check(at(early, 0) == FIRST and at(early, 1) == FIRST, "recorder.replay-shows-counts: a count in a frame numbered 0 is found like any other")
    check(frames == before, "contract: asking leaves the recording as it was")


def test_to_come_at():
    _, frames, _ = small()
    before = copy.deepcopy(frames)
    at = base.replay.to_come_at
    check(at(frames, 3) == {"attacker": 701, "defender": 802} and at(frames, 13) == {"attacker": 709, "defender": 810}, f"recorder.notes-men-to-come: the men still to come are those of the frame asked for ({at(frames, 13)})")
    check(at(frames, 21) == {"attacker": 0, "defender": -1} and at(frames, 25) == {"attacker": -1, "defender": 0}, f"recorder.not-known: none left is 0, not known is -1 ({at(frames, 21)}, {at(frames, 25)})")
    check(at(frames, 26) == UNKNOWN, f"recorder.not-known: not known for both sides in the last frame, and no older number instead ({at(frames, 26)})")
    odd = [dict(frames[0], to_come={"defender": 5}), dict(frames[1], to_come={"attacker": 0}), dict(frames[2], to_come={}), {k: v for k, v in frames[3].items() if k != "to_come"}]
    got = [at(odd, f["n"]) for f in odd]
    check(got[:2] == [{"attacker": -1, "defender": 5}, {"attacker": 0, "defender": -1}], f"recorder.not-known: a side that is missing is not known, never none ({got[:2]})")
    check(got[2:] == [UNKNOWN, None], f"contract: with no side at all both are not known; a frame without the field has none to give ({got[2:]})")
    check(frames == before and odd[0]["to_come"] == {"defender": 5}, "contract: asking leaves the recording as it was")


def kept_right(full, kept, every):
    """What is wrong with a thinned recording: which frames are left, the count each has, and everything else in them."""
    real = [f["n"] for f in full if f["teams"]][-1]
    want = [f["n"] for i, f in enumerate(full) if i % every == 0 or i == len(full) - 1 or f["n"] == real]
    if [f["n"] for f in kept] != want:
        return [f"kept the frames {[f['n'] for f in kept][:8]} and not {want[:8]}"]
    out, since, was = [], -1, {f["n"]: f for f in full}
    for f in kept:
        brought = [g["count"] for g in full if since < g["n"] <= f["n"] and "count" in g]
        if f.get("count") != (brought[-1] if brought else None) or ("count" in f) != bool(brought):
            out.append(f"frame {f['n']} has the count {f.get('count') and f['count'].get('from')} and not {brought[-1]['from'] if brought else None}")
        if base.replay.count_at(kept, f["n"]) != latest(full, f["n"]):
            out.append(f"at frame {f['n']} another count is the latest than in the whole recording")
        if {k: v for k, v in f.items() if k not in ("count", "f")} != {k: v for k, v in was[f["n"]].items() if k not in ("count", "f")}:
            out.append(f"frame {f['n']} is not as it was recorded")
        if base.by_formation(kept, f["n"]) != base.by_formation(full, f["n"]):
            out.append(f"up to frame {f['n']} other losses")
        since = f["n"]
    return out


def test_thinning(tmp):
    thin = base.replay.thin
    row_ = [row("t0f0", 10)]
    plain = [frame(n, row_, 1, 2, c) for n, c in ((1, None), (2, FIRST), (3, None), (4, SECOND), (5, DROPPED), (6, None), (7, None), (8, FIRST), (9, SECOND), (10, None), (11, None), (12, None), (13, None))]
    before = copy.deepcopy(plain)
    got = {f["n"]: f.get("count") for f in thin(plain, 4)}
    check(got.get(5) == DROPPED, "recorder.thinning-keeps-counts: a kept snapshot with a count of its own keeps that one, though it was dropped and the one left out before it was not")
    check(got.get(9) == SECOND and got.get(1) is None, "recorder.thinning-keeps-counts: and a count of its own goes before the older one left out")
    check(got.get(13, "gone") is None, "recorder.count-written: where no count ended since the kept snapshot before, none is written a second time")
    got = {f["n"]: f.get("count") for f in thin(plain, 5)}
    check(got.get(6) == DROPPED, f"recorder.thinning-keeps-counts: of several left out it brings along the latest, also when that one was dropped (from {got.get(6) and got[6]['from']})")
    check(got.get(11) == SECOND, f"recorder.thinning-keeps-counts: the latest, not the first (from {got.get(11) and got[11]['from']})")
    check(plain == before, "contract: thinning leaves the recording it is given as it was")
    for seed, every, ends in ((1, 2, "losses"), (2, 3, "a count"), (3, 7, "both"), (4, 1000, "a count"), (5, 5, "neither"), (6, 1, "a count"), (7, 4, "losses"), (8, 6, "a count")):
        head, full = long_battle(seed, ends)
        before = copy.deepcopy(full)
        wrong = kept_right(full, thin(full, every), every)
        check(not wrong and full == before, f"recorder.thinning-keeps-counts: battle {seed}, every {every} of {len(full)}, the last frame with {ends}: each kept frame has the latest count since the one before, and the rest as recorded "
              f"({'; '.join(wrong[:3]) or ('right' if full == before else 'the recording itself was changed')})")
        twice = thin(thin(full, every), 3)
        check(all(base.replay.count_at(twice, f["n"]) == latest(full, f["n"]) for f in twice), f"recorder.thinning-keeps-counts: battle {seed}: thinned once more, the latest counts are still the same")
        if every in (3, 7):
            head2, trimmed, held = base.thinned(base.write(tmp / f"long{seed}.jsonl", head, full), tmp / f"long{seed}", every)
            for what, frames in (("the file from --trim-out", trimmed), ("the page", held)):
                wrong = kept_right(full, frames, every)
                check(not wrong and head2 == head, f"recorder.thinning-keeps-counts: battle {seed}, {what}, every {every}: the same ({'; '.join(wrong[:3]) or 'right' if head2 == head else 'another header'})")
    head, old = base.long_battle(9)
    check(all("count" not in f and "to_come" not in f for f in thin(old, 4)), "recorder.old-without-counts: thinning an older recording makes no such numbers up")


def test_last_frame():
    """A last frame that holds nothing but a count is no look at the field: the frames for the pictures are those they would be without it."""
    head, frames = long_battle(21, "neither")
    n = frames[-1]["n"]
    events = [{"k": "event", "t": 1.0, "n": 1, "what": "deployment_end"}, {"k": "event", "t": 5.0, "n": 9, "what": "contact"}, {"k": "event", "t": n * 0.5, "n": n, "what": "rout"}]
    was = base.replay.key_frames(head, frames, events)
    for counted in (LAST, FIRST):
        now = base.replay.key_frames(head, frames + [last_count(n + 1, counted)], events)
        check(now == was, f"contract: a last frame with only a count ({'known' if counted['known'] else 'not known'}) moves none of the pictures ({now if now == was else f'{was} became {now}'})")


def page_shows(name, page, frames, by_then, at):
    seen, errors = look(page, at)
    order = [f["n"] for f in frames]
    every = [FIRST, DROPPED, SECOND, NOBODY, LAST]
    check(not errors, f"recorder.replay-shows-counts: {name}: the page runs without an error ({'; '.join(errors) or 'none'})")
    check([n for n, _, _ in seen] == [at, order[-1]] + order, f"recorder.replay-shows-counts: {name}: it opens at frame {at}, and plays every snapshot ({[n for n, _, _ in seen]})")
    was = {f["n"]: f for f in frames}
    for i, (n, words, _) in enumerate(seen):
        if n not in was:
            continue
        f, shown = was[n], by_then[n]
        # the last frame shows no field of its own, so what its page says of men to come is left open
        wrong = faults(words, shown, f["to_come"] if f["teams"] else {}, [r["id"] for r in f["f"]], every)
        what = "no count yet" if shown is None else f"the count begun at {shown['from']:g}" + ("" if shown["known"] else ", not known")
        how = ["as it opens", "gone to the end", "back at the start"][i] if i < 3 else "on the way"
        check(not wrong, f"recorder.replay-shows-counts: {name}: at frame {n} ({how}) it shows the men still to come and {what} ({'; '.join(wrong) + ' in: ' if wrong else ''}{words if wrong else 'all of it'})")
    fields = {n: re.findall(r"\bt\d+f\w+", field) for n, _, field in seen}
    if not frames[-1]["teams"]:
        check(bool(fields[order[-1]]) and fields[order[-1]] == fields[order[-2]], f"contract: {name}: at the last frame, which holds only a count, the field stays as it was ({fields[order[-1]]})")


def test_page(tmp):
    head, frames, by_then = small()
    rec = base.write(tmp / "small.jsonl", head, frames)
    (tmp / "small").mkdir()
    page_shows("a short battle", base.run(rec, tmp / "small"), frames, by_then, 20)
    (tmp / "small2").mkdir()
    page_shows("the same thinned", base.run(rec, tmp / "small2", "--every", "2"), [f for f in frames if f["n"] in (3, 8, 13, 21, 25, 26)], by_then, 13)

    # which side's men are which, and that none and not known don't look alike
    texts = {}
    for a, d in ((640, 90), (90, 640), (0, 90), (-1, 90), (90, 0), (90, -1)):
        folder = tmp / f"come{a}_{d}"
        folder.mkdir()
        one = [frame(1, [row("t1f0", 100), row("t0f0", 100)], a, d), frame(2, [row("t1f0", 100), row("t0f0", 100)], a, d)]
        seen, errors = look(base.run(base.write(tmp / f"come{a}_{d}.jsonl", head, one), folder))
        texts[a, d] = seen[-1][1]
        wrong = faults(seen[-1][1], None, {"attacker": a, "defender": d}, ["t1f0", "t0f0"], [])
        check(not wrong and not errors, f"recorder.not-known: a battle without a single count, {a} and {d} still to come: the page shows these, that the rest isn't known, and doesn't take it for an old one ({'; '.join(wrong + errors) or seen[-1][1]})")
    named = re.search(r"attack|defend|player|enem|\b(my|mine)\b", texts[640, 90], re.I)
    check(bool(named) and texts[640, 90] != texts[90, 640], f"recorder.replay-shows-counts: the page tells whose men are still to come ({texts[640, 90]} / {texts[90, 640]})")
    check(texts[0, 90] != texts[-1, 90] and texts[90, 0] != texts[90, -1], f"recorder.not-known: none still to come and not known look different on the page ({texts[0, 90]} / {texts[-1, 90]})")


def says_so(name, page, at=None):
    seen, errors = look(page, at)
    check(not errors and len(seen) > 3 and all(n is not None for n, _, _ in seen), f"recorder.old-without-counts: {name} still plays ({'; '.join(errors) or [n for n, _, _ in seen]})")
    check(all(SENTENCE in (w or "") for _, w, _ in seen), f"recorder.old-without-counts: and its page says that these numbers weren't counted ({seen[0][1]})")


def test_old(tmp, quick):
    head, frames = base.long_battle(31)
    at = base.replay
    check(all(at.count_at(frames, f["n"]) is None and at.to_come_at(frames, f["n"]) is None for f in frames), "recorder.old-without-counts: a recording of version 3 has no count and no men still to come, neither none nor not known")
    (tmp / "old").mkdir()
    says_so("a made-up battle of version 3", base.run(base.write(tmp / "old.jsonl", head, frames), tmp / "old"))
    smallest = {}   # of each version from before
    for rec in sorted((base.ROOT / "docs" / "battle-discovery").glob("*/battle-*.jsonl.gz"), key=lambda p: p.stat().st_size):
        with gzip.open(rec, "rt", encoding="utf-8") as f:
            version = json.loads(f.readline())["version"]
        if version < 4:
            smallest.setdefault(version, rec)
    check({1, 2} <= set(smallest), f"recorder.old-without-counts: the real recordings are here (versions {sorted(smallest)})")
    for version, rec in list(smallest.items())[:1 if quick else None]:
        head, frames, *_ = at.load(rec)
        name = rec.name.split(".")[0]
        none = all(at.count_at(frames, n) is None and at.to_come_at(frames, n) is None for n in (frames[0]["n"], frames[len(frames) // 2]["n"], frames[-1]["n"]))
        _, trimmed, held = base.thinned(rec, tmp / name, 50, "--agents", "20")
        check(at.counts_noted(head) is False and none and not any("count" in f or "to_come" in f for f in trimmed + held), f"recorder.old-without-counts: {name} (version {version}): no such numbers in it, and none made up when it is thinned")
        says_so(name, tmp / name / (name + ".html"), frames[100]["n"])


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description="Tests of the unit recorder-counts, the replay's half")
    ap.add_argument("--tool", default=str(base.ROOT / "scripts" / "battle-replay.py"))
    ap.add_argument("--quick", action="store_true", help="only the smallest real recording")
    a = ap.parse_args()
    base.use(Path(a.tool).resolve())
    sys.stdout.reconfigure(encoding="utf-8")
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
        tmp = Path(folder)
        part(test_noted)
        part(test_count_at)
        part(test_to_come_at)
        part(test_thinning, tmp)
        part(test_last_frame)
        part(test_page, tmp)
        part(test_old, tmp, a.quick)
    print("ALL CHECKS PASSED" if not base.failures else f"{base.failures} CHECK(S) FAILED")
    sys.exit(1 if base.failures else 0)
