#!/usr/bin/env python3
"""Checks of the sliding whole test: the runner (run.py) and the comparison with the old way (compare.py).

Written from the entries of the area whole-test and from ontology/contracts/whole-test.md alone, without seeing the code. Each check begins with the id of the entry it tests, or with "contract" and its section.
The test program is made up: it lies in a folder of each scene, and a plan beside it says what each of its parts does. The computer is made up too (--room), so nothing depends on how busy this one is.

    python -I tests/whole/test_run.py [<words of scenes to run>]        (RUNNER=<folder with run.py and compare.py> for another one)
"""
import concurrent.futures
import ctypes
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import time

HERE = os.environ.get("RUNNER") or os.path.dirname(os.path.abspath(__file__))
RUN, COMPARE = os.path.join(HERE, "run.py"), os.path.join(HERE, "compare.py")
FREE = {"cores": 24, "busy": 0, "memory_gb": 200, "ram_gb": 200, "game": None}

# ---------------------------------------------------------------- the made-up test program

STAND_IN = r'''
import json, os, subprocess, sys, time
here = os.path.dirname(os.path.abspath(__file__))
plan = json.load(open(os.path.join(here, "plan.json"), encoding="utf-8"))
out = sys.stdout.buffer
def say(line):
    out.write((line + "\n").encode("utf-8")); out.flush()
def lines(p):
    for c in p.get("checks", ["a check of " + p["name"]]): say("  pass: " + c)
    for c in p.get("fails", []): say("  FAIL: " + c.replace("{TEMP}", os.environ.get("TEMP", "?")))
a = sys.argv[1:]
with open(os.path.join(here, "calls.txt"), "a", encoding="utf-8") as f: f.write(json.dumps(a) + "\n")
if a == ["--parts"]:
    for p in plan["parts"]: say("%s\t%s\t%s" % (p["name"], p.get("marks", "-"), p.get("usual", 1)))
    sys.exit(0)
if a == ["--parts-check"]:
    for l in plan.get("check", []): say(l)
    sys.exit(1 if plan.get("check") else 0)
if not a:
    for l in plan.get("old", []): say(l)
    if "old_code" in plan: os._exit(plan["old_code"])
    sys.exit(1 if any(l.startswith("  FAIL: ") for l in plan.get("old", [])) else 0)
if len(a) != 2 or a[0] != "--part" or a[1] not in [p["name"] for p in plan["parts"]]: sys.exit(2)
p = [q for q in plan["parts"] if q["name"] == a[1]][0]
began = time.time()
book = os.path.join(here, "j"); os.makedirs(book, exist_ok=True)
mine = os.path.join(book, "%s.%d.json" % (p["name"], os.getpid()))
before = len([f for f in os.listdir(book) if f.startswith(p["name"] + ".") and f.endswith(".json")])      # the how-manieth time this is
me = {"part": p["name"], "pid": os.getpid(), "time": before + 1, "began": began, "temp": os.environ.get("TEMP"), "tmp": os.environ.get("TMP"), "root": os.environ.get("BANNERLORD_AGENTS_ROOT"), "there": os.path.isdir(os.environ.get("TEMP") or "?")}
def note(**more):
    me.update(more)
    with open(mine + ".new", "w", encoding="utf-8") as f: json.dump(me, f)
    for _ in range(100):
        try: os.replace(mine + ".new", mine); return
        except PermissionError: time.sleep(0.02)      # somebody reads it just now
note()
with open(os.path.join(os.environ["TEMP"], "left-by-" + p["name"] + ".txt"), "w") as f: f.write("x")
again = before > 0
if p.get("pushes"):
    import ctypes
    k = ctypes.windll.kernel32; k.GetCurrentProcess.restype = ctypes.c_void_p; me_ = ctypes.c_void_p(k.GetCurrentProcess())
    first = k.GetPriorityClass(me_); k.SetPriorityClass(me_, 0x80); note(priority=[first, k.GetPriorityClass(me_)])
q = dict(p); q.update(p.get("again", {}) if again else {})
if q.get("child"):
    c = subprocess.Popen([sys.executable, "-I", "-c", "import time; time.sleep(120)"], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=0x00000008 | 0x00000200)
    note(child=c.pid)
if q.get("gb"):
    try:
        held = bytearray(int(q["gb"] * 1024 ** 3)); held[0] = 1; note(got=True)
    except MemoryError:
        note(got=False); say("  FAIL: there was no memory for " + p["name"]); say("PART %s: 0 passed, 1 failed, 0.1 s" % p["name"]); sys.exit(1)
until = began + q.get("seconds", 0.3)
if q.get("works"):
    while time.time() < until: sum(range(2000))
elif q.get("hangs"): time.sleep(300)
else: time.sleep(max(0, until - time.time()))
for l in q.get("first", []): say(l)
lines(q)
n, m = len(q.get("checks", ["x"])), len(q.get("fails", []))
n, m = q.get("says", [n, m])
note(ended=time.time())
if q.get("breaks"): os._exit(q.get("code", 0))
if q.get("last", True): say("PART %s: %d passed, %d failed, %.1f s" % (q.get("calls_itself", p["name"]), n, m, time.time() - began))
for l in q.get("after", []): say(l)
sys.exit(q.get("code", 1 if m else 0))
'''

# ---------------------------------------------------------------- one run of the runner

_lock = threading.Lock()
_passed, _failed, _root = [], [], tempfile.mkdtemp(prefix="whole-")


def check(ok, what):
    with _lock:
        (_passed if ok else _failed).append(what)
        text = ("  pass: " if ok else "  FAIL: ") + what.replace("\r", " ").replace("\n", " ")
        sys.stdout.buffer.write((text[:1200] + "\n").encode("utf-8"))
        sys.stdout.buffer.flush()
    return ok


def alive(pid):
    k = ctypes.windll.kernel32
    h = k.OpenProcess(0x1000, False, pid)
    if not h:
        return False
    code = ctypes.c_ulong()
    k.GetExitCodeProcess(h, ctypes.byref(code))
    k.CloseHandle(h)
    return code.value == 259


def write(path, text):
    with open(path + ".new", "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    for _ in range(50):
        try:
            os.replace(path + ".new", path)
            return
        except PermissionError:
            time.sleep(0.02)     # the runner reads it just now


class Run:
    """A made-up test program with these parts, and one or more runs of the runner on it. meanwhile: what happens beside it, called with this object every tenth of a second."""

    def __init__(self, name, parts, check=None, old=None, old_code=None, **room):
        self.dir = os.path.join(_root, re.sub(r"\W+", "-", name) + "-" + str(time.time_ns() % 10 ** 9))
        os.makedirs(os.path.join(self.dir, "control"))
        self.parts, self.room, self.name = parts, dict(FREE, **room), name
        self.exe = os.path.join(self.dir, "program.py")
        write(self.exe, STAND_IN)
        write(os.path.join(self.dir, "plan.json"), json.dumps({"parts": parts, "check": check or [], "old": old or [], **({} if old_code is None else {"old_code": old_code})}))
        self.set_room()
        self.times = os.path.join(self.dir, "times.json")
        self.n = 0

    def plan(self, parts, old=None):
        """Another version of the program: its parts do something else from now on."""
        self.parts = parts
        write(os.path.join(self.dir, "plan.json"), json.dumps({"parts": parts, "check": [], "old": old or []}))

    def set_room(self, **room):
        self.room.update(room)
        write(os.path.join(self.dir, "room.json"), json.dumps(self.room))

    def control(self, name, text=None):
        path = os.path.join(self.dir, "control", name)
        if text is None:
            if os.path.exists(path):
                os.remove(path)
        else:
            write(path, text)

    def go(self, *more, meanwhile=None, times=False, control=False, room=True, within=120, kill_after=None, flags=0, **settings):
        self.n += 1
        shutil.rmtree(os.path.join(self.dir, "j"), ignore_errors=True)
        self.work = os.path.join(self.dir, "w%d" % self.n)
        a = [sys.executable, "-I", RUN, "--exe", self.exe, "--work", self.work]
        if room:
            a += ["--room", os.path.join(self.dir, "room.json")]
        if times:
            a += ["--times", self.times]
        if control:
            a += ["--control", os.path.join(self.dir, "control")]
        settings.setdefault("look_every", 0.2)
        for k, v in settings.items():
            a += ["--set", "%s=%s" % (k.replace("_", "-"), v)]
        a += list(more)
        out = open(os.path.join(self.dir, "out%d.txt" % self.n), "wb")
        began = time.time()
        p = subprocess.Popen(a, stdout=out, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL, creationflags=flags)
        self.stopped = False
        while p.poll() is None:
            if meanwhile:
                meanwhile(self)
            if kill_after and kill_after(self):
                p.kill()
                self.stopped = True
            if time.time() - began > within:
                p.kill()
                check(False, "contract 2: %s: the runner comes to its end within %d s" % (self.name, within))
                break
            time.sleep(0.1)
        p.wait()
        out.close()
        self.code, self.took = p.returncode, time.time() - began
        with open(out.name, "rb") as f:
            self.out = f.read().decode("utf-8", "replace").replace("\r\n", "\n")
        self.last = ([l for l in self.out.split("\n") if l.strip()] or [""])[-1]
        try:
            with open(os.path.join(self.work, "result.json"), encoding="utf-8-sig") as f:
                self.result = json.load(f)
        except (OSError, ValueError):
            self.result = None
        try:
            with open(os.path.join(self.work, "events.jsonl"), encoding="utf-8-sig") as f:
                self.events = [json.loads(l) for l in f if l.strip()]
        except (OSError, ValueError):
            self.events = []
        self.book = self.journal()
        return self

    def journal(self):
        """What the parts themselves wrote down: when each began and ended, and where."""
        d, all_ = os.path.join(self.dir, "j"), []
        for f in os.listdir(d) if os.path.isdir(d) else []:
            if f.endswith(".json"):
                try:
                    with open(os.path.join(d, f), encoding="utf-8") as h:
                        all_.append(json.load(h))
                except (OSError, ValueError):
                    pass
        return sorted(all_, key=lambda x: x["began"])

    def calls(self):
        with open(os.path.join(self.dir, "calls.txt"), encoding="utf-8") as f:
            return [json.loads(l) for l in f]

    def called(self):
        return os.path.exists(os.path.join(self.dir, "calls.txt"))

    def part(self, name):
        return next((p for p in (self.result or {}).get("parts", []) if p["name"] == name), {})

    def text(self, *path):
        try:
            with open(os.path.join(self.work, *path), encoding="utf-8") as f:
                return f.read()
        except OSError:
            return None

    def starts(self, again=False):
        return [e["part"] for e in self.events if e.get("what") == "start" and bool(e.get("again")) == again]

    def whys(self):
        return [e.get("why") for e in self.events if e.get("what") == "waits"]

    def beside(self, names=None):
        """The most parts that were at work at the same moment, by their own book."""
        b = [x for x in self.book if "ended" in x and (names is None or x["part"] in names)]
        return max([sum(1 for y in b if y["began"] <= x["began"] < y["ended"]) for x in b] or [0])

    def says(self):
        return "exit %s, last line \"%s\"" % (self.code, self.last[:160])


def P(name, **more):
    return dict(name=name, **more)


def some(n, **more):
    return [P("part-%d" % (i + 1), **more) for i in range(n)]


SCENES = []


def scene(f):
    SCENES.append(f)
    return f


def clean(r):
    return r.code == 0 and bool(r.result) and r.result.get("clean") is True and re.match(r"ALL CHECKS PASSED", r.last) is not None


def looks_clean(r):
    """Anything in it by which somebody could take it for clean."""
    return r.code == 0 or bool(r.result and r.result.get("clean")) or "ALL CHECKS PASSED" in r.out


# ---------------------------------------------------------------- 1. nothing is lost

@scene
def all_pass():
    parts = [P("part-%d" % i, checks=["check %d of part %d" % (k, i) for k in range(i)], seconds=0.2 + 0.05 * (i % 4)) for i in range(1, 15)]
    r = Run("all pass", parts).go()
    want = sum(range(1, 15))
    check(clean(r), "whole-test.result: fourteen parts, all pass: the test is clean (%s)" % r.says())
    if not r.result:
        return
    check(r.result["checks"] == want and r.result["passed"] == want and r.result["failed"] == 0, "whole-test.nothing-lost: it says how many checks there were, %d (%s, %s, %s)" % (want, r.result.get("checks"), r.result.get("passed"), r.result.get("failed")))
    check(re.search(r"(?m)^%d checks, %d passed, 0 failed, \d+ s \(all parts added up: \d+ s\)$" % (want, want), r.out) is not None, "contract 3: and prints it as agreed (%s)" % [l for l in r.out.split("\n") if " checks, " in l])
    check(sorted(x["part"] for x in r.book) == sorted(p["name"] for p in parts), "whole-test.nothing-lost: each part ran once, and none twice (%d times)" % len(r.book))
    lines = [l for l in (r.text("whole.txt") or "").replace("\r", "").split("\n") if l.startswith(("  pass: ", "  FAIL: "))]
    wanted = ["  pass: " + c for p in parts for c in p["checks"]]
    check(lines == wanted, "contract 3: whole.txt has the lines of all parts, in the order of --parts (%d of %d)" % (len(lines), len(wanted)))
    check(all(("  pass: " + p["checks"][-1]) in (r.text("parts", p["name"] + ".txt") or "") for p in parts), "contract 3: and each part has a file with its own lines")
    check(all(l in r.out for l in wanted), "contract 3: the joined lines are printed as well")
    check([p["name"] for p in r.result["parts"]].count("part-3") == 1 and len(r.result["parts"]) == 14 and all(p["state"] == "passed" and p["seconds"] > 0.1 for p in r.result["parts"]), "whole-test.result: and how long each part took")
    times = [float(m) for m in re.findall(r"(?m)^part-\d+: \d+ passed, 0 failed, ([\d.]+) s", r.out)]
    check(len(times) == 14 and times == sorted(times, reverse=True), "contract 3: printed with the longest first (%s)" % times)
    check(r.out.count("THE WHOLE TEST, 14 parts") == 1, "contract 3: and how many parts there were")
    most, said = r.beside(), r.result.get("most_beside")
    check(abs(most - said) <= 1, "whole-test.held-back: how many ran side by side at most is what the parts themselves noted (%s, said %s)" % (most, said))
    check(r.result.get("way") == "sliding" and r.result.get("only") is False, "contract 2: sliding is the way when nothing is said")
    check(r.calls()[0] == ["--parts-check"] and ["--parts"] in r.calls(), "contract 2: first it asks whether the parts are the whole (%s)" % r.calls()[:2])
    q = Run("quiet", some(3)).go("--quiet")
    check(clean(q) and "a check of part-1" not in q.out and "THE WHOLE TEST, 3 parts" in q.out and "a check of part-1" in (q.text("whole.txt") or ""), "contract 2: --quiet prints only the result, and whole.txt has the lines all the same")


@scene
def odd_letters():
    odd = ["Mûmak's men — \"ø\" 1,5 km", "two \\n lines in one", "with a tab\tin it", "  pass: inside its own text", "ends in a blank "]
    r = Run("odd letters", [P("letters", checks=odd, first=["whatever else it likes: FAIL: no check", "FAIL: nor this", " pass: nor this"])]).go()
    check(clean(r) and r.result["checks"] == len(odd), "contract 1: lines that don't begin like a check are none, and odd letters are no matter (%s)" % r.says())
    got = [l[8:] for l in (r.text("whole.txt") or "").split("\n") if l.startswith("  pass: ")]
    check([g.rstrip() for g in got] == [o.rstrip() for o in odd], "contract 1: they come through as they were written (%s)" % got)


@scene
def not_the_whole():
    for what, parts, chk in [("a group stands in no part", some(3), ["orders: in no part"]), ("two parts have one name", some(2) + [P("part-1")], []), ("a mark nobody knows", some(2) + [P("part-9", marks="big,slippery")], [])]:
        r = Run("not the whole", parts, check=chk).go()
        check(r.code == 4 and not r.book and not looks_clean(r), "whole-test.nothing-lost: %s: the test doesn't begin (%s; %d parts ran)" % (what, r.says(), len(r.book)))
        if chk:
            check("orders: in no part" in r.out, "contract 1: and it says which")
        if "mark" in what:
            check("slippery" in r.out, "contract 1: and it names the mark")
    r = Run("known marks", [P("a", marks="alone"), P("b", marks="apart-disk"), P("c", marks="big"), P("d", marks="big-1,more"), P("e", marks="big,apart-disk,alone"), P("f.1"), P("f.2")]).go()
    check(clean(r) and len(r.book) == 7, "contract 1: every mark of the contract is known, also several at once (%s)" % r.says())


# ---------------------------------------------------------------- 2. a failed part can't look clean

@scene
def fails():
    r = Run("one fails", some(6) + [P("bad", checks=["good one"], fails=["the hill is flat", "the river runs up"], seconds=0.4)]).go()
    check(r.code == 1 and not looks_clean(r) and r.last.startswith("2 CHECK(S) FAILED"), "whole-test.failed-again: a part fails, also alone: the test has failed (%s)" % r.says())
    bad = r.part("bad")
    check(bad.get("state") == "failed" and bad.get("checks") is not None and [c.split("FAIL: ")[-1] for c in bad["checks"]] == ["the hill is flat", "the river runs up"], "whole-test.failed-again: it is named with its checks (%s)" % {k: bad.get(k) for k in ("state", "checks")})
    check(r.result["passed"] == 7 and r.result["failed"] == 2 and r.result["checks"] == 9, "contract 3: the counts are those of the first time (%s)" % {k: r.result[k] for k in ("checks", "passed", "failed")})
    check(re.search(r"(?m)^bad: 1 passed, 2 failed, [\d.]+ s$", r.out) is not None and "    FAIL: the hill is flat" in r.out, "contract 3: printed under its part")
    again = [x for x in r.book if x["part"] == "bad"]
    check(len(again) == 2 and len(r.book) == 8 and r.starts(True) == ["bad"], "whole-test.failed-again: it ran once more, and nobody else did (%d times)" % len(again))
    check(len(again) == 2 and all(x["ended"] <= again[1]["began"] for x in r.book if x is not again[1]), "whole-test.failed-again: alone, when all others were through")
    check(r.text("parts", "bad.again.txt") is not None and "the hill is flat" in r.text("parts", "bad.again.txt"), "contract 3: the lines of its second time are kept apart")
    check(bad.get("folder") and os.path.isdir(bad["folder"]) and any("left-by-bad" in f for _, _, fs in os.walk(bad["folder"]) for f in fs), "whole-test.kept: what it wrote is kept (%s)" % bad.get("folder"))
    others = [x["temp"] for x in r.book if x["part"] != "bad"]
    check(not any(os.path.exists(t) for t in others) and all(r.part(x["part"]).get("folder") is None for x in r.book if x["part"] != "bad"), "whole-test.kept: what the others wrote is taken away")


@scene
def fails_beside_others():
    r = Run("fails beside others", some(5, seconds=0.6) + [P("shy", checks=["a", "b"], fails=["it was too slow"], seconds=0.5, again={"fails": [], "checks": ["a", "b", "it was too slow"]})]).go()
    check(r.code == 3 and not looks_clean(r), "whole-test.failed-again: it fails beside others and passes alone: that isn't clean (%s)" % r.says())
    check(r.last.startswith("NOT CLEAN: 1 CHECK(S) FAILED BESIDE OTHERS AND PASSED ALONE"), "contract 3: the last line says so (%s)" % r.last)
    check(r.part("shy").get("state") == "failed beside others, passed alone" and re.search(r"(?m)^shy: 2 passed, 1 failed, [\d.]+ s \(failed beside others, passed alone\)$", r.out) is not None, "whole-test.failed-again: and the result, in these words (%s)" % r.part("shy").get("state"))
    check(r.result and r.result["failed"] == 1 and r.result["passed"] == 7 and r.result["clean"] is False, "contract 3: the counts stay those of the first time")
    both = Run("one of each", some(2) + [P("shy", fails=["x"], again={"fails": []}), P("bad", fails=["y"])]).go()
    check(both.code == 1 and both.last.startswith("1 CHECK(S) FAILED, 1 MORE BESIDE OTHERS AND PASSED ALONE") and both.result["failed"] == 2, "contract 3: one passes alone, another doesn't: the test has failed, and the last line counts both kinds, each by itself (%s)" % both.says())
    more = Run("two of one, three of the other", some(2) + [P("shy", fails=["x", "y", "z"], again={"fails": []}), P("bad", fails=["v", "w"])]).go()
    check(more.code == 1 and more.last.startswith("2 CHECK(S) FAILED, 3 MORE BESIDE OTHERS AND PASSED ALONE") and more.result["failed"] == 5 and "ALL CHECKS PASSED" not in more.out, "contract 3: together they are the failed ones of the line with all checks (%s; %s failed)" % (more.says(), more.result and more.result["failed"]))
    check("MORE BESIDE" not in Run("only bad ones", some(2) + [P("bad", fails=["v"])]).go().last, "contract 3: where none passed alone nothing is said of it")
    worse = Run("breaks the second time", some(2) + [P("shy", fails=["x"], again={"fails": [], "breaks": True})]).go()
    check(worse.code == 1 and worse.part("shy").get("state") == "failed", "whole-test.broken-off: it fails beside others, and alone it breaks off: it has failed (%s)" % worse.says())
    less = Run("loses a check", some(2) + [P("shy", checks=["a", "b", "c"], fails=["x"], again={"fails": [], "checks": ["a"], "says": [4, 0]})]).go()
    check(less.code == 1, "whole-test.broken-off: alone it counts more checks than its lines show: it has failed (%s)" % less.says())


NOT_AGAIN = "(the same way as last time, not run again)"


@scene
def same_way_as_last_time():
    """A part that failed for good the last time, and fails exactly so now, says nothing new when it is run again."""
    def once(r, what, parts, again, same=("bad",), code=1, more=()):
        r.plan(some(2) + parts)
        r.go(*more, times=True)
        ran = sum(1 for x in r.book if x["part"] == "bad")
        told = [p["name"] for p in (r.result or {}).get("parts", []) if p.get("same_way")]
        want = [] if again else list(same)
        check(r.code == code and (ran == 2) == again and told == want and r.out.count(NOT_AGAIN) == len(want) and r.starts(True).count("bad") == (1 if again else 0), "%s: %s: %s (it ran %d times; same_way: %s; %s)" % ("whole-test.failed-again" if again else "whole-test.same-way", what, "it runs once more, alone" if again else "it isn't run again, and the result says so", ran, told or "nobody", r.says()))
        return r
    bad = lambda *fails, **more: [P("bad", checks=["good one"], fails=list(fails), **more)]
    r = Run("same way", some(2))
    once(r, "a part fails for the first time", bad("the hill is flat", "4 of 74 maps"), True)
    once(r, "the next test, and the same two fail", bad("the hill is flat", "4 of 74 maps"), False)
    check(r.part("bad").get("state") == "failed" and r.result["failed"] == 2 and r.last.startswith("2 CHECK(S) FAILED") and not looks_clean(r), "whole-test.same-way: it has failed all the same, and the test with it (%s, %s)" % (r.part("bad").get("state"), r.says()))
    check(re.search(r"(?m)^bad: 1 passed, 2 failed, [\d.]+ s \(the same way as last time, not run again\)$", r.out) is not None and "    FAIL: the hill is flat" in r.out, "contract 3: the words stand behind its seconds, and its failed checks under it (%s)" % [l for l in r.out.split("\n") if l.startswith("bad:")])
    check("same_way" not in r.part("part-1") or not r.part("part-1")["same_way"], "contract 3: same_way is only there for such a part")
    once(r, "and the one after that", bad("the hill is flat", "4 of 74 maps"), False)
    once(r, "its checks fail in another order", bad("4 of 74 maps", "the hill is flat"), False)
    # a known failure that says something else is a new finding
    def other(what, now, last):
        part = r.part("bad")
        under = r.out[r.out.find("    FAIL: " + now):].split("\n")[1:2]
        check(part.get("changed") == [{"now": now, "last": last}], "whole-test.failed-otherwise: %s: result.json has the new line and the one of last time (%s)" % (what, part.get("changed")))
        check(under == ["    last time: " + last], "contract 3: %s: in print the line of last time stands under the new one (%s)" % (what, under))
    once(r, "only its numbers are others", bad("the hill is flat", "7 of 80 maps"), True)
    other("another number", "7 of 80 maps", "4 of 74 maps")
    once(r, "and these numbers the next time", bad("the hill is flat", "7 of 80 maps"), False)
    check(not r.part("bad").get("changed") and "last time:" not in r.out.replace("same way as last time", ""), "contract 3: nothing of another line where there is none")
    castles = "nobody who waits stands outside, on ground that isn't marked as inside, on the game's castles ("
    once(r, "another check fails, which names two castles", bad("the hill is flat", castles + "empire_town_c, vlandia_town_a)"), True)
    check(not r.part("bad").get("changed"), "contract 3: a check that didn't fail last time has no line of last time (%s)" % r.part("bad").get("changed"))
    once(r, "the same check names a third castle", bad("the hill is flat", castles + "empire_town_c, vlandia_town_a, aserai_town_g)"), True)
    other("a third castle", castles + "empire_town_c, vlandia_town_a, aserai_town_g)", castles + "empire_town_c, vlandia_town_a)")
    once(r, "and one castle is another", bad("the hill is flat", castles + "empire_town_c, vlandia_town_b, aserai_town_g)"), True)
    once(r, "a line that names a folder of its own TEMP, which is another in each test", bad("the hill is flat", "{TEMP}\\left.txt isn't there"), True)
    once(r, "the same line with another TEMP", bad("the hill is flat", "{TEMP}\\left.txt isn't there"), False)
    once(r, "back to the two from the beginning", bad("the hill is flat", "4 of 74 maps"), True)
    once(r, "one more check fails", bad("the hill is flat", "4 of 74 maps", "the river runs up"), True)
    once(r, "and the next time the same three", bad("the hill is flat", "4 of 74 maps", "the river runs up"), False)
    once(r, "one check fewer fails", bad("the hill is flat", "4 of 74 maps"), True)
    once(r, "another check fails in the place of one", bad("the hill is flat", "the gate is open"), True)
    once(r, "the same check fails twice where it failed once", bad("the hill is flat", "the gate is open", "the gate is open"), True)
    once(r, "once where it failed twice", bad("the hill is flat", "the gate is open"), True)
    once(r, "and the same two the next time", bad("the hill is flat", "the gate is open"), False)
    # what breaks off, hangs or counts wrong is always run again
    for what, more in [("it breaks off", dict(breaks=True)), ("it counts wrong", dict(says=[9, 2])), ("its exit code is another", dict(code=3))]:
        once(r, what + " with the same checks failed", bad("the hill is flat", "the gate is open", **more), True)
        once(r, what + " once more", bad("the hill is flat", "the gate is open", **more), True)
    # it passes in between
    r = Run("passes between", some(2))
    once(r, "it fails", bad("x"), True)
    r.plan(some(2) + [P("bad", checks=["x"])]); r.go(times=True)
    check(clean(r), "this bench: then it passes (%s)" % r.says())
    once(r, "it has passed since, and fails as it did before", bad("x"), True)
    # it fails beside others and passes alone: that isn't for good
    shy = [P("bad", fails=["x"], again={"fails": [], "checks": ["x"]})]
    r = Run("shy each time", some(2))
    once(r, "it fails beside others and passes alone", shy, True, code=3)
    once(r, "and does so again", shy, True, code=3)
    r = Run("for good, then shy", some(2))
    once(r, "it fails for good", bad("x"), True)
    once(r, "another check fails beside others, and alone it passes", [P("bad", fails=["y"], again={"fails": [], "checks": ["y"]})], True, code=3)
    once(r, "it fails as it did before it passed alone", bad("x"), True)
    # a test in which it doesn't run changes nothing
    r = Run("left out between", some(2))
    once(r, "it fails", bad("x"), True)
    r.plan(some(2) + bad("x")); r.go("--only", "part-1", times=True)
    check(r.code == 0 and not [b for b in r.book if b["part"] == "bad"], "this bench: a test without it (%s)" % r.says())
    once(r, "a test in between was without it", bad("x"), False)
    # nobody knows how it was
    r = Run("nothing kept", some(2) + bad("x"))
    for _ in range(2):
        r.go()
        check(sum(1 for b in r.book if b["part"] == "bad") == 2 and NOT_AGAIN not in r.out, "whole-test.same-way: without --times nobody knows how it was: it runs once more each time (%s)" % r.says())
    # beside one that is new
    r = Run("one old, one new", some(2))
    once(r, "it fails", bad("x"), True)
    once(r, "another one fails beside others and passes alone", bad("x") + [P("shy", fails=["y"], again={"fails": []})], False)
    check(r.starts(True) == ["shy"] and r.last.startswith("1 CHECK(S) FAILED, 1 MORE BESIDE OTHERS AND PASSED ALONE"), "whole-test.failed-again: only the other one runs once more, and the last line names both (%s; %s)" % (r.starts(True), r.last))


@scene
def broken_in_each_way():
    three = ["one", "two", "three"]
    fine = Run("empty lines behind", some(2) + [P("odd", checks=three, after=["", "  ", ""])]).go()
    check(clean(fine), "contract 1: empty lines behind its last line are no matter (%s)" % fine.says())
    for what, part, name, why in [
        ("it breaks off without its last line, and its exit code says all is well", dict(checks=three, breaks=True), "odd broke off", r"broke off without its last line"),
        ("it breaks off with an error", dict(checks=three, breaks=True, code=5), "odd broke off", r"broke off without its last line|exit code 5"),
        ("it writes nothing at all", dict(checks=[], last=False), "odd broke off", r"broke off without its last line"),
        ("its last line has more checks than its lines", dict(checks=three, says=[4, 0]), "odd counted wrong", r"its last line says 4 passed and 0 failed, its lines 3 and 0"),
        ("its last line has fewer", dict(checks=three, says=[2, 0]), "odd counted wrong", r"its last line says 2 passed and 0 failed, its lines 3 and 0"),
        ("its last line keeps a failure to itself", dict(checks=three, fails=["lost"], says=[4, 0], code=0), "odd counted wrong", r"its last line says 4 passed and 0 failed, its lines 3 and 1"),
        ("everything passes, and its exit code is 3", dict(checks=three, code=3), None, r"exit code 3"),
        ("everything passes, and its exit code is 1", dict(checks=three, code=1), None, r"exit code 1"),
        ("something follows its last line", dict(checks=three, after=["  FAIL: a late one"]), None, None),
        ("a check follows its last line", dict(checks=three, after=["  pass: a late one"]), None, None),
        ("its last line has another part's name", dict(checks=three, calls_itself="part-1"), "odd broke off", None),
        ("a check failed, and its exit code is 0", dict(checks=three, fails=["lost"], code=0), None, None),
    ]:
        r = Run("broken", some(2) + [P("odd", **part)]).go()
        odd = r.part("odd")
        check(r.code == 1 and not looks_clean(r) and odd.get("state") == "failed", "whole-test.broken-off: %s: that part has failed (%s; %s)" % (what, r.says(), odd.get("state")))
        if why:
            check(re.search(why, str(odd.get("why"))) is not None, "contract 3: %s: and it says why (%s)" % (what, odd.get("why")))
        if name:
            check(any(name in c for c in odd.get("checks") or []) and name in r.out, "contract 3: %s: named \"%s\" among its failed checks (%s)" % (what, name, odd.get("checks")))
            shown = len(part["checks"]) + len(part.get("fails", []))
            check(r.result and r.result["checks"] - 2 in (shown, shown + 1) and r.result["failed"] == len(part.get("fails", [])) + 1, "contract 3: %s: it counts with the checks its lines show, and one more has failed (%s)" % (what, r.result and {k: r.result[k] for k in ("checks", "passed", "failed")}))


@scene
def hangs():
    r = Run("hangs", some(3) + [P("stuck", hangs=True, child=True, usual=1, checks=["never"])]).go(hangs_times=2, hangs_least=5)
    s = r.part("stuck")
    check(r.code == 1 and not looks_clean(r) and s.get("state") == "failed" and re.search(r"stopped after \d+ s", str(s.get("why"))) is not None and any("stuck hung" in c for c in s.get("checks") or []), "whole-test.broken-off: a part hangs: it is stopped, and has failed (%s; %s)" % (r.says(), {k: s.get(k) for k in ("state", "why", "checks")}))
    first = [x for x in r.book if x["part"] == "stuck"]
    check(5 <= s.get("seconds", 0) <= 9, "whole-test.hangs-least: not before the least time (%s s, 5 are the least)" % s.get("seconds"))
    check(len(first) == 2 and not any(alive(x["pid"]) or alive(x.get("child", 0)) for x in first), "contract 2: and with it everything it had started (%s)" % [(x["pid"], alive(x["pid"]), x.get("child"), alive(x.get("child", 0))) for x in first])
    slow = Run("slow", [P("slow", seconds=7, usual=4), P("quick")]).go(hangs_times=2, hangs_least=5)
    check(clean(slow), "whole-test.hangs-times: a part that takes less than twice its usual time doesn't hang, though the least time is over (%s)" % slow.says())
    left = Run("leaves one", [P("mother", child=True), P("other", seconds=0.5)]).go()
    c = [x.get("child") for x in left.book if x["part"] == "mother"]
    check(clean(left) and c and c[0] and not alive(c[0]), "contract 2: a part ends by itself and leaves a process behind: that is stopped as well (%s)" % c)


@scene
def runner_is_stopped():
    r = Run("stopped", some(4, seconds=60, child=True)).go(kill_after=lambda x: len([b for b in x.journal() if b.get("child")]) == 4)
    time.sleep(2)
    left = [(x["pid"], x.get("child")) for x in r.journal() if alive(x["pid"]) or alive(x.get("child", 0))]
    check(r.stopped and not left, "contract 2: the runner itself is stopped: its parts are, too, with all they had started (%s left)" % left)
    for pid in [p for two in left for p in two if p]:
        subprocess.run(["taskkill", "/F", "/PID", str(pid)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


# ---------------------------------------------------------------- 3. it slides

@scene
def whoever_it_runs_for():
    """--while: the process the test runs for."""
    shell = lambda: subprocess.Popen([sys.executable, "-I", "-c", "import time; time.sleep(100)"], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    s = shell()
    r = Run("its shell stays", some(3)).go("--while", str(s.pid))
    check(clean(r) and alive(s.pid), "contract 2: the process it runs for is there all the time: a test like any other, and it leaves that process alone (%s)" % r.says())
    gone = {}

    def close(x):
        if "t" not in gone and len([b for b in x.journal() if b.get("child")]) == 4:
            s.kill(); s.wait(); gone["t"] = time.time()
    r = Run("its shell goes", some(4, seconds=60, child=True)).go("--while", str(s.pid), meanwhile=close, within=50)
    check("t" in gone and r.code == 5 and time.time() - gone["t"] < 20, "contract 2: that process is gone: the runner ends itself, with exit code 5 (%s, %.0f s later)" % (r.says(), time.time() - gone.get("t", 0)))
    check(not looks_clean(r), "contract 3: which says nothing about the checks, and can't be taken for clean")
    time.sleep(1)
    left = [b["part"] for b in r.book if alive(b["pid"]) or alive(b["child"])]
    check(len(r.book) == 4 and not left, "contract 2: and its parts with all they have started (%s still run)" % (left or "none"))
    late = Run("its shell went before", some(3, seconds=2)).go("--while", str(s.pid), within=50)
    check(late.code == 5 and not looks_clean(late), "contract 2: it is gone before the test begins: the same (%s)" % late.says())


@scene
def low_priority():
    r = Run("pushes", some(3, pushes=True)).go(flags=0x20)         # the runner itself is started as anything else is
    got = [b.get("priority") for b in r.book]
    check(clean(r) and len(got) == 3 and all(g and g[0] in (0x40, 0x4000) for g in got), "whole-test.one-test: all parts run at low priority (%s; %s)" % ([[hex(x) for x in g or []] for g in got], r.says()))
    check(len(got) == 3 and all(g and g[1] in (0x40, 0x4000) for g in got), "contract 2: and none can raise it")


@scene
def as_many_as_the_cores_allow():
    for cores, busy, left, most in [(24, 0, 1, 23), (8, 0, 1, 7), (8, 3.5, 1, 3), (8, 0, 4, 4), (4, 0, 0, 4)]:
        r = Run("cores", some(2 * most + 1, seconds=2.5), cores=cores, busy=busy).go(cores_left=left)
        b = r.beside()
        check(clean(r) and most - 1 <= b <= most, "whole-test.as-room: %d cores, %s of them busy, %d to be left, twice as many parts never measured: %d of them side by side (%d; %s)" % (cores, busy, left, most, b, r.says()))
    r = Run("busy", some(4, seconds=0.5), cores=8, busy=8).go()
    check(clean(r) and r.beside() == 1, "contract 2: all cores are busy with other things: one part begins all the same, and then the next (%d side by side; %s)" % (r.beside(), r.says()))
    check("cores" in r.whys(), "contract 3: and it notes that the cores held it back (%s)" % r.whys())


@scene
def it_slides():
    """The cores are taken for a while and come free again."""
    seen = {}

    def computer(r):
        t = time.time() - seen.setdefault("began", time.time())
        if t > 2.5 and "taken" not in seen and r.journal():
            seen["taken"] = time.time(); r.set_room(busy=16)
        if t > 6.5 and "free" not in seen and "taken" in seen:
            seen["free"] = time.time(); r.set_room(busy=0)
    r = Run("slides", some(70, seconds=1.0), cores=16).go(meanwhile=computer)
    began = [x["began"] for x in r.book]
    taken, free = seen.get("taken", 0), seen.get("free", 0)
    between = [b for b in began if taken + 1 < b < free]
    check(clean(r) and len(r.book) == 70, "whole-test.as-room: seventy parts, the cores are taken for four seconds on the way: all run (%s)" % r.says())
    check(len([b for b in began if b < taken]) >= 15, "whole-test.as-room: while they are idle it starts as many as there is room for (%d)" % len([b for b in began if b < taken]))
    check(len(between) <= 4, "whole-test.as-room: while they are taken it starts none beside another (%d, one at a time)" % len(between))
    check(sum(1 for b in began if free <= b < free + 1.5) >= 12, "whole-test.as-room: as soon as they are free it starts many again (%d within a second and a half)" % sum(1 for b in began if free <= b < free + 1.5))
    check(all("ended" in x for x in r.book), "whole-test.as-room: what ran already went on to its end")
    held = (r.result or {}).get("held_back", {})
    check(held.get("cores", 0) >= 2, "whole-test.held-back: and the end says that the cores held it back, and how long (%s)" % held)
    check(re.search(r"(?m)^Held back by: .*cores \d+ s", r.out) is not None, "contract 3: in print, too")


@scene
def room_ahead():
    """A part that has only begun uses nothing yet; and one that was measured counts with what it needs."""
    work = [P("part-%d" % i, seconds=1.2, works=True) for i in range(1, 7)]
    r = Run("room ahead", work, cores=4)
    r.go(times=True)
    check(clean(r) and r.beside() <= 3, "whole-test.room-ahead: four cores, one to be left: never more than three at once, though nobody has used anything yet when the next is looked at (%d; %s)" % (r.beside(), r.says()))
    check(os.path.isfile(r.times), "contract 2: what each needed is kept")
    r.go(times=True)
    check(clean(r) and r.beside() <= 4, "whole-test.room-ahead: the second time they are known to need a core each: still no more (%d)" % r.beside())
    lazy = Run("lazy", some(20, seconds=2.0), cores=4)
    lazy.go(times=True)
    first = lazy.beside()
    lazy.go(times=True)
    check(clean(lazy) and first <= 3 and lazy.beside() >= 12, "whole-test.as-room: parts that are known to need hardly any cores: far more of them at once than the first time (%d, then %d)" % (first, lazy.beside()))


@scene
def most_of_them():
    r = Run("most", some(12, seconds=0.8)).go(most=5)
    check(clean(r) and r.beside() == 5 and r.result["most_beside"] == 5, "whole-test.most: never more than five, when that is the most (%d, said %s)" % (r.beside(), r.result and r.result.get("most_beside")))
    check("the most allowed" in r.whys(), "contract 3: and it notes that this held it back (%s)" % r.whys())


@scene
def memory():
    for what, room, marks, most, sets in [
        ("ten GB to ask for, seven to be left", dict(memory_gb=10), "-", 3, {}), ("nine GB of real memory, two to be left", dict(ram_gb=9), "-", 7, {}), ("the same for big ones", dict(memory_gb=14), "big", 2, {}), ("for parts of four GB", dict(memory_gb=16), "big-4", 2, {}),
        ("only three to be left", dict(memory_gb=10), "-", 7, dict(memory_left=3)), ("six of real memory to be left", dict(ram_gb=9), "-", 3, dict(ram_left=6))]:
        r = Run("memory", some(12, seconds=1.2, marks=marks), **room).go(**sets)
        check(clean(r) and r.beside() == most, "whole-test.memory-left: %s: %d side by side (%d; %s)" % (what, most, r.beside(), r.says()))
        check("memory" in r.whys(), "contract 3: %s: and it notes that the memory held it back (%s)" % (what, r.whys()))
    r = Run("no memory", some(3), memory_gb=7.5).go("--wait", "0.05", within=60)
    check(r.code == 97 and not r.book and not looks_clean(r) and r.last.startswith("NOT FINISHED: no room for") and "(memory)" in r.last, "contract 2: there is never memory for the first part: it waits its time and ends, and says why (%s)" % r.says())


@scene
def no_more_than_it_may_get():
    r = Run("more than it may get", [P("huge-%d" % i, marks="big-40", seconds=1.0) for i in range(3)], memory_gb=30).go("--wait", "0.3", memory_most=8)
    check(clean(r) and r.beside() == 2, "contract 2, memory-most: three parts marked with 40 GB, 30 GB free, 8 at most for each: 8 are counted for each, so two of them run side by side (%d; %s)" % (r.beside(), r.says()))


@scene
def memory_of_one():
    r = Run("greedy", some(2) + [P("greedy", gb=1.0, seconds=0.5)]).go(memory_most=0.5)
    g = [x for x in r.book if x["part"] == "greedy"]
    check(g and all(x.get("got") is False for x in g) and r.code == 1 and r.part("greedy").get("state") == "failed", "whole-test.memory-most: a part asks for more than one part gets: it is refused, and what fails for that has failed (%s; got it: %s)" % (r.says(), [x.get("got") for x in g]))
    r = Run("content", [P("big-one", gb=0.7, seconds=0.8), P("other")]).go(times=True)
    m = r.part("big-one").get("memory_gb") or 0
    check(clean(r) and 0.65 <= m <= 1.1, "contract 3: a part takes 0.7 GB: that is measured (%s)" % m)


@scene
def first_that_fits():
    r = Run("sizes", [P("huge-1", marks="big-6", usual=90, seconds=2.0), P("huge-2", marks="big-6", usual=80, seconds=0.5)] + some(3, usual=10, seconds=0.4), memory_gb=14).go()
    at = {x["part"]: x for x in r.book}
    check(clean(r) and r.starts()[0] == "huge-1" and r.starts()[1].startswith("part-"), "contract 2: the next in the queue needs more memory than is left, a smaller one doesn't: the first that fits begins (%s; %s)" % (r.starts(), r.says()))
    check("huge-2" in at and at["huge-2"]["began"] >= at["huge-1"]["ended"], "whole-test.memory-left: and the large one waits until there is room for it")


# ---------------------------------------------------------------- 4. it holds back

@scene
def my_own_game():
    seen = {}

    def plays(r):
        t = time.time() - seen.setdefault("began", time.time())
        if "mine" not in seen and len(r.journal()) >= 3:
            seen["mine"] = time.time(); r.set_room(game="mine")
        if "over" not in seen and "mine" in seen and time.time() - seen["mine"] > 3.5:
            seen["over"] = time.time(); r.set_room(game=None)
    r = Run("my game", some(9, seconds=1.2), cores=4).go(meanwhile=plays)
    began = [x["began"] for x in r.book]
    within = [b for b in began if seen.get("mine", 0) + 0.8 < b < seen.get("over", 0)]
    check("over" in seen and not within, "whole-test.others-first: I begin to play: no part begins any more until I have stopped (%d began)" % len(within))
    check(clean(r) and len(r.book) == 9 and all("ended" in x for x in r.book), "whole-test.others-first: what ran goes to its end, and afterwards the rest comes (%s)" % r.says())
    check("my own game" in r.whys() and "Waiting: my own game" in r.out, "contract 2: and it says what it waits for (%s)" % r.whys())
    r = Run("my game all the time", some(3), game="mine").go("--wait", "0.05", within=60)
    check(r.code == 97 and not r.book and not looks_clean(r) and r.last.startswith("NOT FINISHED: no room for") and r.last.endswith("(my own game)"), "whole-test.others-first: I play all the time: nothing begins, and it ends and says why (%s; %d parts ran)" % (r.says(), len(r.book)))
    check(not r.called(), "contract 2: and the program isn't even asked for its parts before one might begin (%s)" % (r.calls() if r.called() else "not asked"))
    r = Run("my game and alone", [P("a", seconds=0.5), P("clock", marks="alone", seconds=0.5)], game=None)
    begun = {}

    def after_a(x):
        if "t" not in begun and x.journal():
            begun["t"] = time.time(); x.set_room(game="mine")
    r.go("--wait", "0.08", meanwhile=after_a, within=60)
    check(r.code == 97 and [x["part"] for x in r.book] == ["a"], "whole-test.others-first: that holds for a part that runs alone as well (%s; %s)" % (r.says(), [x["part"] for x in r.book]))


@scene
def a_test_run_and_the_chats_signs():
    r = Run("a run", some(5, seconds=0.4), game="run").go()
    check(clean(r) and r.beside() == 1 and len(r.book) == 5, "whole-test.others-first: while a test run plays one part runs at a time (%d side by side; %s)" % (r.beside(), r.says()))
    check("one part at a time" in r.whys(), "contract 3: and that is noted (%s)" % r.whys())
    r = Run("one slot", some(5, seconds=0.4))
    r.control("heavy.slots", "1")
    r.go(control=True)
    check(clean(r) and r.beside() == 1, "whole-test.others-first: only one heavy job at a time is allowed: one part at a time (%d; %s)" % (r.beside(), r.says()))
    r = Run("seven slots", some(12, seconds=1.5))
    r.control("heavy.slots", "7\n")
    r.go(control=True)
    check(clean(r) and r.beside() >= 10, "contract 2: seven places at the gate hold nothing back here (%d; %s)" % (r.beside(), r.says()))
    r = Run("slots ignored", some(8, seconds=1.5))
    r.control("heavy.slots", "1"); r.control("heavy.hold", "")
    r.go()
    check(clean(r) and r.beside() >= 6, "contract 2: without --control neither file counts (%d)" % r.beside())
    seen = {}

    def hold(x):
        if "on" not in seen and len(x.journal()) >= 3:
            seen["on"] = time.time(); x.control("heavy.hold", "a run begins")
        if "off" not in seen and "on" in seen and time.time() - seen["on"] > 3.5:
            seen["off"] = time.time(); x.control("heavy.hold")
    r = Run("on hold", some(9, seconds=1.2), cores=4).go(meanwhile=hold, control=True)
    within = [x for x in r.book if seen.get("on", 0) + 0.8 < x["began"] < seen.get("off", 0)]
    check("off" in seen and not within and clean(r) and len(r.book) == 9, "whole-test.others-first: heavy work is put on hold: no part begins until that is over, and then the rest comes (%d began; %s)" % (len(within), r.says()))
    check("on hold" in r.whys() and "Waiting: on hold" in r.out, "contract 2: and it says so (%s)" % r.whys())


# ---------------------------------------------------------------- 5. the queue

@scene
def longest_first():
    usual = [5, 40, 12, 90, 3, 25]
    r = Run("longest first", [P("part-%d" % u, usual=u, seconds=0.25) for u in usual])
    r.go(most=1)
    check(clean(r) and r.starts() == ["part-%d" % u for u in sorted(usual, reverse=True)], "whole-test.longest-first: by what the program names as usual, as long as none was measured (%s)" % r.starts())
    t = Run("measured", [P("short-once", usual=99, seconds=0.2), P("long-once", usual=1, seconds=1.4), P("middle", usual=50, seconds=0.7)])
    t.go(times=True, most=1)
    t.go(times=True, most=1)
    check(clean(t) and t.starts() == ["long-once", "middle", "short-once"], "whole-test.longest-first: the next time by what each really took (%s)" % t.starts())
    # one that fails doesn't bring a new time
    f = Run("failed times", [P("a", seconds=0.3), P("b", seconds=0.8), P("c", seconds=1.3)])
    f.go(times=True, most=1)
    plan = json.load(open(os.path.join(f.dir, "plan.json"), encoding="utf-8"))
    plan["parts"][0].update(seconds=2.0, fails=["x"])
    write(os.path.join(f.dir, "plan.json"), json.dumps(plan))
    f.go(times=True, most=1)
    plan["parts"][0].update(seconds=0.3, fails=[])
    write(os.path.join(f.dir, "plan.json"), json.dumps(plan))
    f.go(times=True, most=1)
    check(clean(f) and f.starts() == ["c", "b", "a"], "whole-test.longest-first: the time of a part is the one of when it last passed (%s)" % f.starts())


@scene
def alone_and_apart():
    r = Run("alone", some(8, seconds=0.5) + [P("clock-1", marks="alone", usual=100, seconds=0.5), P("clock-2", marks="alone", seconds=0.4), P("bad", fails=["x"], seconds=0.3)]).go()
    clocks = [x for x in r.book if x["part"].startswith("clock")]
    others = [x for x in r.book if x["part"].startswith("part") or x["part"] == "bad" and x["time"] == 1]
    check(len(clocks) == 2 and min(c["began"] for c in clocks) >= max(o["ended"] for o in others), "whole-test.time-alone: parts that measure time begin when all others are through, though they are the longest")
    check(r.beside(["clock-1", "clock-2"]) == 1, "whole-test.time-alone: one at a time (%d)" % r.beside(["clock-1", "clock-2"]))
    bad = [x for x in r.book if x["part"] == "bad"]
    check(len(bad) == 2 and bad[1]["began"] >= max(c["ended"] for c in clocks), "contract 2: and what failed runs once more after them")
    check((r.result or {}).get("held_back", {}).get("parts that run alone", 0) > 0.5, "contract 3: how long that took is said (%s)" % (r.result or {}).get("held_back"))
    r = Run("apart", [P("disk-%d" % i, marks="apart-disk", seconds=0.4) for i in range(4)] + [P("port-%d" % i, marks="apart-port", seconds=0.4) for i in range(3)] + some(6, seconds=1.5)).go()
    check(clean(r) and r.beside(["disk-%d" % i for i in range(4)]) == 1 and r.beside(["port-%d" % i for i in range(3)]) == 1, "whole-test.apart: parts with the same word never run side by side (%d, %d)" % (r.beside(["disk-%d" % i for i in range(4)]), r.beside(["port-%d" % i for i in range(3)])))
    check(r.beside() >= 6, "whole-test.apart: with another word, or none, they do (%d)" % r.beside())


@scene
def own_folders():
    r = Run("folders", some(10, seconds=0.4)).go()
    temps = [os.path.normcase(x["temp"] or "") for x in r.book]
    inside = os.path.normcase(os.path.join(r.work, "t")) + os.sep
    check(len(set(temps)) == 10 and all(t.startswith(inside) for t in temps), "whole-test.own-folders: each part has a TEMP of its own, in the folder t of this test (%s)" % temps[:2])
    check(all(x["temp"] == x["tmp"] and x["there"] for x in r.book), "contract 1: its TMP is the same, and the folder is there")
    check(not any(a != b and a.startswith(b + os.sep) for a in temps for b in temps), "whole-test.own-folders: none lies within another's")
    check(max(len(t) for t in temps) - len(r.work) < 40, "contract 3: they are short (%d letters beyond the work folder)" % (max(len(t) for t in temps) - len(r.work)))


# ---------------------------------------------------------------- 6. what is said at the end

@scene
def passed_over():
    with_it = lambda *l: [P("fields", checks=["a"], first=["  passed over: " + x for x in l]), P("ways", first=["  passed over: no water on this map"]), P("plain")]
    r = Run("passed over", with_it("the field of Dec 23, 12:00: its files aren't here", "7 cases: no time"))
    r.go(times=True)
    check(r.code == 0 and r.result["clean"] is True and r.last.startswith("ALL CHECKS PASSED") and re.search(r", 3 PASSED OVER: (fields, ways|ways, fields)$", r.last) is not None, "whole-test.passed-over: three things passed over in two parts: the last line says so, and the test stays clean (%s)" % r.says())
    what = [(o["part"], o["what"]) for o in r.result.get("passed_over", [])]
    check(sorted(what) == sorted([("fields", "the field of Dec 23, 12:00: its files aren't here"), ("fields", "7 cases: no time"), ("ways", "no water on this map")]), "whole-test.passed-over: each with its part and the reason (%s)" % what)
    check("Passed over:" in r.out and "    fields: 7 cases: no time" in r.out, "contract 3: in print, too")
    check(r.result["checks"] == 3, "contract 1: it is no check (%s)" % r.result["checks"])
    check(not any(o["new"] for o in r.result["passed_over"]) and "(new)" not in r.out, "contract 3: of a part that never ran before nothing is new")
    r2 = r
    plan = json.load(open(os.path.join(r.dir, "plan.json"), encoding="utf-8"))
    plan["parts"] = with_it("the field of Dec 24, 13:30: its files aren't here", "a castle without walls")
    write(os.path.join(r.dir, "plan.json"), json.dumps(plan))
    r2.go(times=True)
    new = {o["what"]: o["new"] for o in r2.result.get("passed_over", [])}
    check(new == {"the field of Dec 24, 13:30: its files aren't here": False, "a castle without walls": True, "no water on this map": False}, "whole-test.passed-over: what wasn't passed over the last time is marked as new, other numbers don't make it new (%s)" % new)
    check("    fields: a castle without walls (new)" in r2.out, "contract 3: marked so in print")
    none = Run("nothing passed over", some(2)).go()
    check("Passed over" not in none.out and "PASSED OVER" not in none.last and none.result.get("passed_over") == [], "contract 3: nothing was passed over: not a word of it")
    bad = Run("passed over and failed", with_it("x") + [P("bad", fails=["y"])]).go()
    check(bad.code == 1 and re.match(r"1 CHECK\(S\) FAILED, 2 PASSED OVER: ", bad.last) is not None, "whole-test.passed-over: also when something failed (%s)" % bad.last)
    alone = Run("passed over, failed beside", with_it("x") + [P("shy", fails=["y"], first=["  passed over: at first"], again={"fails": [], "first": []})]).go()
    check(alone.code == 3 and ", 3 PASSED OVER: " in alone.last, "contract 3: those of a part's first time count (%s)" % alone.last)


@scene
def only_some():
    r = Run("only", some(12), check=["a group in no part"]).go("--only", "part-3,part-7")
    lines = [l for l in r.out.split("\n") if l.strip()]
    check(r.code == 0 and sorted(x["part"] for x in r.book) == ["part-3", "part-7"] and r.result["only"] is True, "contract 2: --only runs these parts alone (%s; %s)" % (r.says(), [x["part"] for x in r.book]))
    check(any(re.match(r"ONLY THESE PARTS, 2 of 12: part-3, ?part-7", l) for l in lines) and "THE WHOLE TEST, 2" not in r.out, "contract 3: and the result says so first (%s)" % [l for l in lines if "ONLY" in l])
    check(["--parts-check"] not in r.calls(), "contract 2: without asking whether they are the whole")
    r = Run("only nobody", some(2)).go("--only", "part-9")
    check(r.code == 2 and not r.book and not looks_clean(r), "contract 2: a part nobody knows: a wrong call, and nothing runs (%s)" % r.says())


@scene
def held_back():
    r = Run("last parts", some(6, seconds=0.3, usual=1) + [P("whale", seconds=3.0, usual=50)]).go()
    held = (r.result or {}).get("held_back", {})
    check(clean(r) and held.get("the last parts", 0) >= 2 and r.result.get("last_part") == "whale", "whole-test.held-back: one long part is left at the end: that is said, with its name (%s, %s)" % (held, r.result and r.result.get("last_part")))
    check(re.search(r"(?m)^Held back by: the last parts \d+ s \(whale\)", r.out) is not None, "contract 3: in print (%s)" % [l for l in r.out.split("\n") if l.startswith("Held back")])
    check(re.search(r"(?m)^Side by side: \d+ at most, [\d.]+ on average\. Cores busy: [\d.]+ of 24 on average, [\d.]+ of them with other things\.$", r.out) is not None, "contract 3: how many ran side by side, and how busy the cores were (%s)" % [l for l in r.out.split("\n") if l.startswith("Side by side")])
    b, total = [x for x in r.book if "ended" in x], 0
    marks = sorted([x["began"] for x in b] + [x["ended"] for x in b])
    for s, e in zip(marks, marks[1:]):
        total += (e - s) * sum(1 for x in b if x["began"] <= s and x["ended"] >= e)
    mine = total / (marks[-1] - marks[0])
    check(abs(mine - r.result["average_beside"]) < 0.6, "whole-test.held-back: the average is what the parts themselves noted (%.1f, said %s)" % (mine, r.result["average_beside"]))
    ends = [e for e in r.events if e.get("what") == "end"]
    check(len(ends) == 7 and all(e.get("state") == "passed" for e in ends) and [e["t"] for e in r.events] == sorted(e["t"] for e in r.events), "contract 3: every start and end stands in events.jsonl, in the order of time")


@scene
def wrong_calls():
    r = Run("calls", some(2))
    for what, more, code in [("an unknown word", ["--faster"], 2), ("an unknown way", ["--way", "fast"], 2), ("an unknown setting", ["--set", "speed=3"], 2), ("a setting without a number", ["--set", "most=many"], 2), ("a setting beyond its limits", ["--set", "most=0"], 2), ("another one", ["--set", "hangs-least=1"], 2)]:
        r.go(*more)
        check(r.code == code and not r.book and not looks_clean(r), "contract 2: %s: a wrong call, and nothing runs (%s)" % (what, r.says()))
    p = subprocess.run([sys.executable, "-I", RUN], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL)
    check(p.returncode == 2, "contract 2: without a program: a wrong call (exit %d)" % p.returncode)


# ---------------------------------------------------------------- 7. both ways

def old_lines(parts, without=()):
    return ["a line of its own"] + [("  pass: " + c) for p in parts if p["name"] not in without for c in p.get("checks", [])] + [("  FAIL: " + c) for p in parts if p["name"] not in without for c in p.get("fails", [])]


def compares(name, old, new, *more):
    d = os.path.join(_root, "cmp-" + str(time.time_ns() % 10 ** 9))
    os.makedirs(d)
    write(os.path.join(d, "old.txt"), "\n".join(old) + "\n")
    write(os.path.join(d, "whole.txt"), "\n".join(new) + "\n")
    p = subprocess.run([sys.executable, "-I", COMPARE, os.path.join(d, "old.txt"), os.path.join(d, "whole.txt")] + list(more), stdout=subprocess.PIPE, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL)
    return p.stdout.decode("utf-8", "replace").replace("\r", "")


@scene
def comparison():
    T, F = "  pass: ", "  FAIL: "
    base = ["the gate is shut", "the gate is shut", "a march of 1,250 m took 3.5 s", "Mûmak's men stand"]
    long_ = "orders.held: a lord who waits at the ford for a full day goes on "
    same = compares("same", [T + b for b in base] + [F + "a wall is open"], [T + b for b in reversed(base)] + [F + "a wall is open"])
    check("BOTH WAYS AGREE: 5 checks, 1 of them failed in both" in same and "DON'T" not in same, "whole-test.nothing-lost: the same checks in another order: both ways agree (%s)" % same[:200])
    for what, old, new in [
        ("other numbers", "a march of 1,250 m took 3.5 s", "a march of 980 m took 12 s"), ("an odd letter that came out otherwise", "Mûmak's men", "M?mak's men"),
        ("another folder below TEMP", "read C:\\Users\\x\\AppData\\Local\\Temp\\run-77\\a.txt", "read C:\\Users\\x\\AppData\\Local\\Temp\\other\\t\\3\\a.txt")]:
        got = compares(what, [T + old], [T + new])
        check(re.search(r"BOTH WAYS AGREE: 1 checks?\b", got) is not None, "contract 4: %s: the same check (%s)" % (what, got[:200]))
    got = compares("other words", [T + long_ + "(three lords, at noon)"], [T + long_ + "(nobody was there)"])
    check("BOTH WAYS AGREE" in got and "the same with other words" in got, "contract 4: the same first sixty letters, and other words behind: the same check, and listed so (%s)" % got[:300])
    got = compares("short other", [T + "the gate is shut"], [T + "the gate is open"])
    check("BOTH WAYS DON'T AGREE" in got and "only in the old way" in got and "only in the parts" in got and "the gate is open" in got, "contract 4: a short one with another word is another check (%s)" % got[:300])
    got = compares("one lost", [T + b for b in base], [T + b for b in base[1:]])
    check("BOTH WAYS DON'T AGREE" in got and "only in the old way" in got and "the gate is shut" in got, "whole-test.nothing-lost: a check that stands there twice in the old way and once in the parts is lost (%s)" % got[:300])
    got = compares("one more", [T + b for b in base], [T + b for b in base] + [T + "the gate is shut"])
    check("BOTH WAYS DON'T AGREE" in got and "only in the parts" in got, "whole-test.nothing-lost: nor may one run in two parts (%s)" % got[:300])
    got = compares("failed here only", [T + "the gate is shut"], [F + "the gate is shut"])
    check("BOTH WAYS DON'T AGREE" in got and "failed only in the parts" in got, "whole-test.switch: a check that fails only in the parts: they don't agree (%s)" % got[:300])
    got = compares("failed there only", [F + "the gate is shut"], [T + "the gate is shut"])
    check("BOTH WAYS DON'T AGREE" in got and "failed only in the old way" in got, "whole-test.switch: nor when it fails only in the old way (%s)" % got[:300])
    got = compares("words and failing", [T + long_ + "(three lords)"], [F + long_ + "(no lord)"])
    check("BOTH WAYS DON'T AGREE" in got, "whole-test.switch: other words don't hide that it failed (%s)" % got[:300])
    got = compares("empty", [T + b for b in base], [])
    check("BOTH WAYS DON'T AGREE" in got, "whole-test.nothing-lost: the parts have no check at all (%s)" % got[:200])


@scene
def both_ways():
    parts = [P("a", checks=["a one", "a two 12"]), P("b", checks=["b one"]), P("extra", checks=["a check the old way never had"], marks="more")]
    r = Run("both", parts, old=old_lines(parts, ("extra",))).go("--way", "both")
    check(r.code == 0 and re.search(r"BOTH WAYS AGREE: 3 checks, (0|none) of them failed in both", r.out) is not None and [] in r.calls(), "whole-test.more-than-before: both ways on the same program: they agree, and the part the old way doesn't have is left out (%s; %s)" % (r.says(), [l for l in r.out.split("\n") if "WAYS" in l]))
    check(r.result and r.result.get("agree") is True, "contract 4: result.json says that they agree (%s)" % (r.result and r.result.get("agree")))
    r = Run("both, one lost", parts, old=old_lines(parts, ("extra",)) + ["  pass: a check that got lost"]).go("--way", "both")
    check(r.code == 4 and "BOTH WAYS DON'T AGREE" in r.out and "a check that got lost" in r.out, "whole-test.nothing-lost: a check of the old way stands in no part: they don't agree, and it is named (%s)" % r.says())
    check(r.result and r.result.get("agree") is False, "contract 4: and result.json says that they don't (%s)" % (r.result and r.result.get("agree")))
    off = [P("a", checks=["a one", "a two"]), P("b", checks=["b one"], breaks=True)]
    r = Run("both, a part breaks off", off, old=old_lines(off)).go("--way", "both")
    check(r.code == 4 and "BOTH WAYS DON'T AGREE" in r.out and "BOTH WAYS AGREE" not in r.out and r.result and r.result.get("agree") is False, "contract 4: a part breaks off after all its checks: they don't agree, though every name is there (%s; %s)" % (r.says(), r.result and r.result.get("agree")))
    told = r.out[r.out.find("BOTH WAYS DON'T AGREE"):]
    check(re.search(r"broke off:?[^\n]*\n(.*\n)*?.*\bb\b", told) is not None, "contract 4: and it says which one broke off (%s)" % told[:300])
    wrong = [P("a", checks=["a one", "a two"]), P("b", checks=["b one"], says=[7, 0])]
    r = Run("both, a part counts wrong", wrong, old=old_lines(wrong)).go("--way", "both")
    check(r.code == 4 and "BOTH WAYS DON'T AGREE" in r.out and r.result and r.result.get("agree") is False, "contract 4: nor when one counts wrong (%s)" % r.says())
    fine = [P("a", checks=["a one", "a two"]), P("b", checks=["b one"])]
    r = Run("both, the old way breaks off", fine, old=old_lines(fine), old_code=3).go("--way", "both")
    check(r.code == 4 and "BOTH WAYS DON'T AGREE" in r.out and "BOTH WAYS AGREE" not in r.out and r.result and r.result.get("agree") is False, "contract 4: nor when the old way breaks off after all its checks (%s; %s)" % (r.says(), r.result and r.result.get("agree")))
    r = Run("sliding says nothing of it", fine).go()
    check(clean(r) and "agree" not in r.result, "contract 4: with the sliding way alone result.json says nothing of agreeing")
    bad = [P("a", checks=["a one"], fails=["a wall is open"]), P("b", checks=["b one"])]
    r = Run("both fail", bad, old=old_lines(bad)).go("--way", "both")
    check(r.code == 1 and "BOTH WAYS AGREE: 3 checks, 1 of them failed in both" in r.out, "whole-test.switch: the same check fails in both: they agree, and the test has failed (%s)" % r.says())
    r = Run("old way", bad, old=old_lines(bad)).go("--way", "old")
    check(r.code == 1 and not r.book and not looks_clean(r) and [] in r.calls(), "whole-test.old-way: the old way runs the program in one go, and its failures count (%s)" % r.says())
    good = [P("a", checks=["a one"])]
    r = Run("old way passes", good, old=old_lines(good)).go("--way", "old")
    check(r.code == 0 and not r.book, "whole-test.old-way: and passes when all pass (%s)" % r.says())


@scene
def by_chance():
    """Made-up tests by chance: whatever goes wrong in them is seen, and nothing is seen that wasn't there."""
    import random
    rnd = random.Random(27)
    for k in range(8):
        parts, bad, shy, n = [], 0, 0, rnd.randint(6, 25)
        for i in range(n):
            p = P("p%d" % i, seconds=rnd.choice([0.1, 0.2, 0.4, 0.7]), usual=rnd.randint(1, 60), checks=["c%d of p%d" % (j, i) for j in range(rnd.randint(1, 6))], marks=rnd.choice(["-", "-", "-", "alone", "apart-x", "big"]))
            kind = rnd.random()
            if kind < 0.06: p.update(fails=["f%d" % i]); bad += 1
            elif kind < 0.12: p.update(fails=["f%d" % i], again={"fails": []}); shy += 1
            elif kind < 0.16: p.update(breaks=True); bad += 1
            elif kind < 0.20: p.update(says=[99, 0]); bad += 1
            parts.append(p)
        r = Run("by chance %d" % k, parts, cores=rnd.choice([4, 8, 24]), busy=rnd.choice([0, 2]), memory_gb=rnd.choice([12, 30, 200])).go()
        want = 1 if bad else 3 if shy else 0
        ran = {}
        for x in r.book: ran[x["part"]] = ran.get(x["part"], 0) + 1
        right = {p["name"]: 2 if ("fails" in p or "breaks" in p or "says" in p) else 1 for p in parts}
        states = [(p["name"], p["state"]) for p in (r.result or {}).get("parts", []) if p["state"] != "passed"]
        check(r.code == want and len(states) == bad + shy and (r.result or {}).get("clean") == (want == 0), "whole-test.result: by chance %d: %d parts, %d broken, %d only beside others: exactly these are named (%s; %s)" % (k, n, bad, shy, r.says(), states))
        check(ran == right, "whole-test.nothing-lost: by chance %d: each part ran once, and the broken ones twice" % k)
        shown = sum(len(p["checks"]) for p in parts) + sum(len(p.get("fails", [])) for p in parts)
        check(r.result and shown <= r.result["checks"] <= shown + bad, "whole-test.nothing-lost: by chance %d: no check is missing in the count (%s of %d)" % (k, r.result and r.result["checks"], shown))


# ----------------------------------------------------------------

def main():
    words = sys.argv[1:]
    todo = [s for s in SCENES if not words or any(w in s.__name__ for w in words)]
    began = time.time()

    def one(s):
        try:
            s()
        except Exception as e:                                    # a scene that breaks off is a failed check, not a lost one
            tb = e.__traceback__
            while tb.tb_next:
                tb = tb.tb_next
            check(False, "contract: the scene %s ran to its end (%s: %s, line %d)" % (s.__name__, type(e).__name__, e, tb.tb_lineno))
    # a few at a time: the scenes sleep more than they work, and what they measure has room to spare
    with concurrent.futures.ThreadPoolExecutor(max_workers=int(os.environ.get("SCENES", "3"))) as pool:
        list(pool.map(one, todo))
    shutil.rmtree(_root, ignore_errors=True)
    print("%d scenes: %d passed, %d failed, %.0f s" % (len(todo), len(_passed), len(_failed), time.time() - began))
    return 1 if _failed else 0


if __name__ == "__main__":
    sys.exit(main())
