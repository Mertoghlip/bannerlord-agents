"""My own checks of the runner, on a stand-in for the test program and for the computer; the real test and its numbers play no part. About half a minute, hardly any work.
    python -I tests/whole/selftest.py"""
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import compare  # noqa: E402
import computer  # noqa: E402

failures = 0
FREE = {"cores": 24, "busy": 0, "memory_gb": 60, "ram_gb": 60, "game": None}


def check(ok, what):
    global failures
    failures += not ok
    print(("  pass: " if ok else "  FAIL: ") + what, flush=True)


class Run:
    def __init__(self, parts, *more, room=None, control=None, keep=None, check=0, during=None):
        self.folder = keep or tempfile.mkdtemp(prefix="whole-")
        self.work = os.path.join(self.folder, "w")
        write(os.path.join(self.folder, "plan.json"), {"check": check, "parts": parts})
        self.room = os.path.join(self.folder, "room.json"); write(self.room, dict(FREE, **(room or {})))
        args = ["--exe", os.path.join(HERE, "standin.py"), "--work", self.work, "--room", self.room, "--set", "look-every=0.25", "--times", os.path.join(self.folder, "times.json")]
        if control: args += ["--control", control]
        if during: threading.Thread(target=during, args=(self,), daemon=True).start()
        r = subprocess.run([sys.executable, "-I", os.path.join(HERE, "run.py")] + args + list(more), env=dict(os.environ, WHOLE_STANDIN=os.path.join(self.folder, "plan.json")), stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        self.code, self.out = r.returncode, r.stdout.decode("utf-8").replace("\r\n", "\n")
        self.events = [json.loads(l) for l in open(os.path.join(self.work, "events.jsonl"), encoding="utf-8")] if os.path.exists(os.path.join(self.work, "events.jsonl")) else []
        self.starts = [e for e in self.events if e["what"] == "start" and not e["again"]]
        path = os.path.join(self.work, "result.json")
        self.result = json.load(open(path, encoding="utf-8")) if os.path.exists(path) else None

    def most(self): return max(e["beside"] + 1 for e in self.starts)
    def why(self): return [e["why"] for e in self.events if e["what"] == "waits"]
    def row(self, name): return next(r for r in self.result["parts"] if r["name"] == name)
    def last(self): return self.out.rstrip().splitlines()[-1]


def write(path, what):
    with open(path + ".new", "w", encoding="utf-8") as f: json.dump(what, f)
    os.replace(path + ".new", path)


def many(n, seconds, marks="-"): return [{"name": "p.%d" % i, "seconds": seconds, "usual": i, "marks": marks} for i in range(1, n + 1)]


def whole():
    r = Run([{"name": "a", "seconds": 0.5, "usual": 3, "pass": 3}, {"name": "b.1", "seconds": 0.8, "usual": 9, "pass": 2, "does": "work"}, {"name": "b.2", "usual": 1, "pass": 4, "does": "utf8"},
             {"name": "clock", "marks": "alone", "seconds": 0.3}, {"name": "kid", "does": "child"}, {"name": "big", "marks": "big", "seconds": 0.6, "does": "memory 0.5"}])
    check(r.code == 0 and r.last() == "ALL CHECKS PASSED" and r.result["clean"] and r.result["checks"] == 12, "a clean test: 12 checks, and it says so")
    check([e["part"] for e in r.starts][0] == "b.1" and r.starts[-1]["part"] == "clock" and r.starts[-1]["beside"] == 0, "the longest first, the one that measures time alone at the end")
    check([l for l in r.out.splitlines() if l.startswith("PART ")][0].startswith("PART a:") and "Ashúrz" in r.out, "the joined lines stand in the order of the list, in UTF-8")
    check(0.45 < r.row("big")["memory_gb"] < 0.8 and r.row("b.1")["cores"] > 0.6, "what a part needed is measured: %s GB, %s cores" % (r.row("big")["memory_gb"], r.row("b.1")["cores"]))
    check(not os.path.exists(os.path.join(r.work, "t")), "a clean test leaves no folders behind")
    child = next(l for l in r.out.splitlines() if l.startswith("child "))[6:]
    check(child not in subprocess.run(["tasklist", "/FI", "PID eq " + child], stdout=subprocess.PIPE).stdout.decode("ascii", "replace").split(), "what a part left running is stopped")
    times = json.load(open(os.path.join(r.folder, "times.json"), encoding="utf-8"))["parts"]
    check(set(times) == {"a", "b.1", "b.2", "clock", "kid", "big"}, "it keeps what each part needed")


def bad():
    parts = [{"name": "brk", "does": "break", "pass": 2}, {"name": "hng", "does": "hang", "usual": 0.1}, {"name": "cnt", "does": "miscount", "pass": 2}, {"name": "cod", "does": "code"}, {"name": "bad", "pass": 3, "fail": 2}, {"name": "good", "pass": 5}]
    r = Run(parts, "--quiet", "--set", "hangs-least=5")
    check(r.code == 1 and r.last() == "6 CHECK(S) FAILED", "every bad end counts as failed")
    for name, why, failed in (("brk", "broke off without its last line", "brk broke off"), ("hng", "stopped after 5 s", "hng hung"), ("cnt", "its last line says 3 passed and 0 failed, its lines 2 and 0", "cnt counted wrong"), ("cod", "exit code 7", "cod broke off")):
        check(r.row(name).get("why") == why and r.row(name)["checks"] == [failed], "%s: %s" % (name, why))
    check(os.path.isdir(r.row("bad")["folder"]) and r.row("good")["folder"] is None, "the folder of a failed part is kept")
    r = Run([{"name": "once", "pass": 2, "does": "once"}, {"name": "a"}], "--quiet")
    check(r.code == 3 and r.last() == "NOT CLEAN: 1 CHECK(S) FAILED BESIDE OTHERS AND PASSED ALONE" and r.row("once")["state"] == "failed beside others, passed alone", "failed beside others and passed alone is not clean")
    r = Run([{"name": "once", "pass": 2, "does": "once"}, {"name": "bad", "fail": 2}], "--quiet")
    check(r.code == 1 and r.last() == "2 CHECK(S) FAILED, 1 MORE BESIDE OTHERS AND PASSED ALONE" and r.result["failed"] == 3, "some failed for good and one only beside others: both are named")


def same_way():
    known = {"name": "known", "pass": 2, "fail": 2}
    r = Run([known, {"name": "a"}], "--quiet")
    again = lambda r: [e["part"] for e in r.events if e["what"] == "start" and e["again"]]
    check(r.code == 1 and again(r) == ["known"] and "same_way" not in r.row("known"), "what fails the first time runs once more")
    r = Run([known, {"name": "a"}], "--quiet", keep=r.folder)
    check(r.code == 1 and again(r) == [] and r.row("known")["same_way"] and r.row("known")["state"] == "failed" and "(the same way as last time, not run again)" in r.out and r.last() == "2 CHECK(S) FAILED", "what fails the same way as last time doesn't, and the test isn't clean")
    r = Run([dict(known, fail=3), {"name": "a"}], "--quiet", keep=r.folder)
    check(again(r) == ["known"] and "changed" not in r.row("known"), "one check more, and it runs once more")
    castle = lambda maps, **more: [dict(known, fail=0, says="no room: those who find no place go down, where there is room within reach on foot (broken on %s)" % maps, **more), {"name": "a"}]
    r = Run(castle("2 maps: dale, erebor"), "--quiet", keep=r.folder)
    r = Run(castle("2 maps: dale, erebor"), "--quiet", keep=r.folder)
    check(again(r) == [] and r.row("known")["same_way"], "the same line again: not run once more")
    r = Run(castle("3 maps: dale, erebor, umbar"), "--quiet", keep=r.folder)
    check(again(r) == ["known"] and r.row("known")["changed"] == [{"now": "no room: those who find no place go down, where there is room within reach on foot (broken on 3 maps: dale, erebor, umbar)", "last": "no room: those who find no place go down, where there is room within reach on foot (broken on 2 maps: dale, erebor)"}]
          and "maps: dale, erebor, umbar)\n    last time: no room: those who find no place go down, where there is room within reach on foot (broken on 2 maps: dale, erebor)\n" in r.out, "one more castle in the same check: it runs once more, and the line of last time stands under the new one")
    r = Run(castle("4 maps: dale, erebor, umbar"), "--quiet", keep=r.folder)
    check(again(r) == ["known"] and len(r.row("known")["changed"]) == 1, "only another number in it: the same")
    r = Run([dict(known, fail=0), {"name": "a"}], "--quiet", keep=r.folder)
    r = Run([dict(known, fail=3), {"name": "a"}], "--quiet", keep=r.folder)
    check(again(r) == ["known"], "once it has passed it is forgotten")
    r = Run([dict(known, fail=3), {"name": "a", "does": "break"}], "--quiet", keep=r.folder)
    r = Run([dict(known, fail=3), {"name": "a", "does": "break"}], "--quiet", keep=r.folder)
    check(again(r) == ["a"], "one that breaks off is always run once more")


def calls():
    a = [{"name": "a", "pass": 3}, {"name": "b", "pass": 2, "fail": 1}]
    for why, r, code in (("a group in no part", Run(a, check=1), 4), ("an unknown mark", Run([{"name": "a", "marks": "odd"}]), 4), ("two parts of one name", Run(a + a), 4), ("no such part", Run(a, "--only", "x"), 2), ("a setting outside its limits", Run(a, "--set", "most=900"), 2)):
        check(r.code == code and r.result is None, "%s ends it before it begins (%d)" % (why, r.code))
    r = Run(a, "--only", "a", "--quiet")
    check(r.code == 0 and "ONLY THESE PARTS, 1 of 2: a" in r.out and r.result["only"], "only some parts, and it says so")
    r = Run(a, "--way", "both", "--quiet")
    check(r.code == 1 and r.last() == "BOTH WAYS AGREE: 6 checks, 1 of them failed in both", "both ways: " + r.last())
    r = Run(a, "--way", "old")
    check(r.code == 1 and r.result["way"] == "old" and r.result["checks"] == 6 and r.last() == "1 CHECK(S) FAILED", "the old way alone")


def over():
    parts = [{"name": "a", "does": "over the field of Dec 23: its files aren't here"}, {"name": "b"}]
    r = Run(parts, "--quiet")
    check(r.code == 0 and r.last() == "ALL CHECKS PASSED, 1 PASSED OVER: a" and "Passed over:\n    a: the field of Dec 23: its files aren't here\n" in r.out and not r.result["passed_over"][0]["new"], "what a part passed over is named, and nothing is new the first time: " + r.last())
    r = Run([parts[0], {"name": "b", "does": "over 12 maps for want of time", "fail": 1}], "--quiet", keep=r.folder)
    check(r.code == 1 and [o["new"] for o in r.result["passed_over"]] == [False, True] and "    b: 12 maps for want of time (new)" in r.out and r.last() == "1 CHECK(S) FAILED, 2 PASSED OVER: a, b", "new is what the same part didn't pass over the last time")
    r = Run([parts[0], {"name": "b", "does": "over 9 maps for want of time"}], "--quiet", keep=r.folder)
    check(not any(o["new"] for o in r.result["passed_over"]), "and the time after it is known, with other numbers too")
    r = Run([{"name": "a", "pass": 3}, {"name": "broken", "marks": "more,big-8", "pass": 2}], "--quiet", "--way", "both")
    check(r.code == 0 and r.last() == "BOTH WAYS AGREE: 3 checks, none of them failed in both" and r.result["checks"] == 5, "checks the old way never had are left out of the comparison")
    check(Run([{"name": "a", "marks": "big-8"}], "--quiet", "--wait", "0.01", room={"memory_gb": 14}).code == 97 and Run([{"name": "a", "marks": "big-8"}], "--quiet", room={"memory_gb": 16}).code == 0, "a part that says it needs 8 GB waits for them")
    r = Run([{"name": "greedy", "does": "memory 1.5"}], "--quiet", "--set", "memory-most=1")
    check(r.code == 1 and r.row("greedy")["why"] == "broke off without its last line" and "MemoryError" in open(os.path.join(r.work, "parts", "greedy.txt"), encoding="utf-8").read(), "a part that wants more than it may have is refused it")


def whose_game():
    """A copy of ping under a name of its own stands for the game."""
    folder, was, local = tempfile.mkdtemp(prefix="whole-"), computer.GAME, os.environ.get("LOCALAPPDATA")
    exe, ap = os.path.join(folder, "whole-test-game.exe"), os.path.join(folder, "BannerlordAgents", "autopilot")
    shutil.copy(os.path.join(os.environ["SystemRoot"], "System32", "PING.EXE"), exe); os.makedirs(ap)
    computer.GAME, os.environ["LOCALAPPDATA"] = re.compile("^whole-test-game$"), folder
    start = lambda: subprocess.Popen([exe, "-n", "60", "127.0.0.1"], stdout=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
    says = lambda pid, auto: write(os.path.join(ap, "status.json"), {"pid": pid, "autopilot": auto})
    games = []
    try:
        check(computer.Computer.game() is None, "no game, nothing of a run: nobody plays")
        write(os.path.join(ap, "on.json"), {"pid": 1})
        check(computer.Computer.game() == "run", "no game, but the switch of a run is there: it is starting its game again")
        os.remove(os.path.join(ap, "on.json"))
        says(1, True); games.append(start()); time.sleep(0.3)
        check(computer.Computer.game() == "mine", "a game that hasn't said anything is mine")
        says(games[0].pid, True); check(computer.Computer.game() == "run", "one that says its autopilot plays is a test run")
        says(games[0].pid, False); check(computer.Computer.game() == "mine", "one that says it doesn't is mine")
        says(games[0].pid, True); os.utime(os.path.join(ap, "status.json"), (time.time() - 3600,) * 2)
        check(computer.Computer.game() == "mine", "what was said before this game began says nothing about it")
        says(games[0].pid, True); games.append(start()); time.sleep(0.3)
        check(computer.Computer.game() == "mine", "with a second game beside the run it is mine")
    finally:
        for g in games: g.kill(); g.wait()
        computer.GAME, os.environ["LOCALAPPDATA"] = was, local
    check(computer.Computer.game() in (None, "run", "mine"), "and on this computer now: %s" % computer.Computer.game())


def stops():
    r = Run([{"name": "a", "does": "proud"}])
    check("priority 0x4000" in r.out, "what a part starts can't raise its priority: " + next((l for l in r.out.splitlines() if l.startswith("priority")), "nothing said"))
    folder = tempfile.mkdtemp(prefix="whole-"); plan = os.path.join(folder, "plan.json"); write(plan, {"parts": [{"name": "long", "seconds": 120}]}); write(os.path.join(folder, "room.json"), FREE)
    owner = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(2)"])
    began = time.time()
    done = subprocess.run([sys.executable, "-I", os.path.join(HERE, "run.py"), "--exe", os.path.join(HERE, "standin.py"), "--work", os.path.join(folder, "w"), "--room", os.path.join(folder, "room.json"), "--while", str(owner.pid)],
                          env=dict(os.environ, WHOLE_STANDIN=plan), stdout=subprocess.PIPE)
    check(done.returncode == 5 and b"STOPPED" in done.stdout and time.time() - began < 20, "when whoever started it is gone, it ends with its parts (%d)" % done.returncode)
    r = Run([{"name": "a", "pass": 2}, {"name": "b", "pass": 2, "does": "code"}], "--quiet", "--way", "both")
    check(r.code == 4 and r.result["agree"] is False and "broke off (1):\n    b: exit code 7" in r.out, "both ways don't agree when a part broke off, though all its checks are there")
    check(Run([{"name": "a", "pass": 2}], "--quiet", "--way", "both").result["agree"] is True, "and agree when nothing did")
    r = Run([{"name": "a"}], "--quiet", "--times", os.path.join(tempfile.mkdtemp(prefix="whole-"), "no", "such", "folder", "times.json"))
    check(r.code == 0 and "could not be kept" in r.out and r.last() == "ALL CHECKS PASSED", "the result stands although the times can't be written")


def room():
    r = Run(many(9, 0.5), "--quiet", room={"cores": 6, "busy": 1.5})
    check(r.most() == 3 and "cores" in r.why() and [e["part"] for e in r.starts][:3] == ["p.9", "p.8", "p.7"], "6 cores, 1.5 busy, 1 left over: 3 side by side (%d)" % r.most())
    again = Run(many(9, 0.5), "--quiet", room={"cores": 6, "busy": 1.5}, keep=r.folder)
    check(again.most() > 3, "once it knows that they hardly work, more of them (%d)" % again.most())
    check(Run(many(6, 0.4), "--quiet", room={"memory_gb": 10.5}).most() == 3, "memory to ask for: 10.5 GB with 7 to be left are 3 parts not measured yet")
    check(Run([{"name": "a", "marks": "big-20"}], "--quiet", "--wait", "0.05", "--set", "memory-most=4", room={"memory_gb": 11.5}).code == 0, "a part that can't get more than 4 GB waits for no more")
    check(Run(many(6, 0.4), "--quiet", room={"ram_gb": 4.5}).most() == 2, "the same for the real memory")
    check(Run(many(4, 0.3, "apart-port"), "--quiet").most() == 1, "parts that would fight over something are kept apart")
    check(Run(many(6, 0.4), "--quiet", "--set", "most=2").most() == 2, "never more than the most")
    check(Run(many(3, 0.3), "--quiet", room={"busy": 24}).code == 0, "a busy computer doesn't keep it from going on, one part at a time")
    check(Run(many(4, 0.3), "--quiet", room={"game": "run"}).most() == 1, "one part at a time while a test run plays")
    r = Run(many(2, 0.3), "--quiet", "--wait", "0.02", room={"game": "mine"})
    check(r.code == 97 and not r.starts and r.last().startswith("NOT FINISHED: no room for") and "(my own game)" in r.last() and "Waiting: my own game" in r.out, "nothing begins while my own game plays: " + r.last())
    control = tempfile.mkdtemp(prefix="whole-")

    def holds(run):
        time.sleep(0.9); open(os.path.join(control, "heavy.hold"), "w").close()
        time.sleep(1.5); os.remove(os.path.join(control, "heavy.hold")); open(os.path.join(control, "heavy.slots"), "w").write("1\n")
    r = Run(many(9, 0.6), "--quiet", room={"cores": 4}, control=control, during=holds)
    check(r.code == 0 and "on hold" in r.why() and "one part at a time" in r.why() and r.why().index("on hold") < r.why().index("one part at a time") and r.result["held_back"].get("on hold", 0) >= 1, "a hold in the middle, then one at a time: " + ", ".join(r.why()))


def names():
    old = "  pass: the first look took 12.5 ms\n  pass: 3 pokes, got 3\n  FAIL: a wall at Ashúrz (4 men)\n  pass: memory.report-waits: what it says of a lord who is gone when a report is asked for: Bolg left\nALL\n"
    new = "  FAIL: a wall at Ash\u00farz (9 men)\n  pass: 7 pokes, got 7\n  pass: the first look took 3 ms\n  pass: memory.report-waits: what it says of a lord who is gone when a report is asked for: nothing at all\nPART x: 3 passed, 1 failed, 0.1 s\n"
    c = compare.Comparison(old, new)
    check(c.agree and len(c.words) == 1 and len(c.failed_both) == 1, "other numbers and other words behind the beginning are the same check")
    c = compare.Comparison(old, new.replace("  pass: 7 pokes, got 7\n", "") + "  pass: something nobody knew\n")
    check(not c.agree and c.only_old == ["3 pokes, got 3"] and c.only_parts == ["something nobody knew"], "a missing check and a new one are named")
    c = compare.Comparison("  pass: memory.report-waits: the first thing\n", "  pass: memory.report-waits: another thing\n")
    check(not c.agree and not c.words, "two checks of one rule are not the same check")
    check(len(list(compare.checks("  pass: a\x0b  pass: b\u2028c\r\n  FAIL: d\n"))) == 2, "only the end of a line ends a check")
    check(compare.Comparison(old, new.replace("FAIL", "pass")).failed_old == ["a wall at Ashúrz (4 men)"], "one that fails only in one way is named")
    check(not compare.Comparison("", "").agree, "nothing agrees with nothing")


sys.stdout.reconfigure(encoding="utf-8")
for group in (names, whole, bad, same_way, calls, over, whose_game, stops, room): group()
print("\nALL CHECKS PASSED" if not failures else "\n%d CHECK(S) FAILED" % failures)
sys.exit(1 if failures else 0)
