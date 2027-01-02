"""A stand-in for a test program, for trying the runner without the real test. Its parts stand in the JSON file that WHOLE_STANDIN names:
{"check": 0, "parts": [{"name": "a", "marks": "-", "usual": 1, "seconds": 0.5, "pass": 3, "fail": 0, "does": "..."}]}
does: nothing, or one of: break, hang, miscount, code, memory <GB>, work (keeps a core busy), child (leaves a process behind), over <why> (passes something over), proud (starts a process that asks for a high priority), once (fails only the first time), utf8, writes."""
import json
import os
import subprocess
import sys
import time

plan = json.load(open(os.environ["WHOLE_STANDIN"], encoding="utf-8"))
out = lambda s: (sys.stdout.buffer.write((s + "\n").encode("utf-8")), sys.stdout.flush())


def part(p):
    began, does = time.time(), p.get("does", "").split()
    what, kept = does[0] if does else "", None
    ok, bad = p.get("pass", 1), p.get("fail", 0)
    if p.get("seconds", 0) and what == "work":
        while time.time() - began < p["seconds"]: pass
    elif what != "memory": time.sleep(p.get("seconds", 0))
    if what == "memory": kept = bytearray(int(float(does[1]) * 2 ** 30)); time.sleep(p.get("seconds", 0))
    if what == "once":
        mark = os.path.join(os.path.dirname(os.environ["WHOLE_STANDIN"]), p["name"] + ".been")
        if not os.path.exists(mark): open(mark, "w").close(); bad += 1; ok -= 1
    if what == "child": out("child %d" % subprocess.Popen([sys.executable, "-c", "import time; time.sleep(600)"]).pid)
    if what == "proud":
        say = "import ctypes; k = ctypes.windll.kernel32; k.GetCurrentProcess.restype = ctypes.c_void_p; h = ctypes.c_void_p(k.GetCurrentProcess()); k.SetPriorityClass(h, 0x80); print('priority', hex(k.GetPriorityClass(h)))"
        out(subprocess.run([sys.executable, "-c", say], stdout=subprocess.PIPE, creationflags=subprocess.HIGH_PRIORITY_CLASS).stdout.decode("ascii").strip())
    if what == "over": out("  passed over: " + " ".join(does[1:]))
    if what == "writes": open(os.path.join(os.environ["TEMP"], "left.txt"), "w").close()
    for i in range(ok): out("  pass: %s holds, check %d of %s%s" % (p["name"], i + 1, ok, " at Ashúrz" if what == "utf8" else ""))
    if p.get("says"): out("  FAIL: " + p["says"]); bad_said = 1
    else: bad_said = 0
    for i in range(bad): out("  FAIL: %s breaks, check %d" % (p["name"], i + 1))
    if what == "break": os._exit(5)
    if what == "hang": time.sleep(600)
    return ok + (what == "miscount"), bad + bad_said, time.time() - began, 7 if what == "code" else None


a = sys.argv[1:]
if a == ["--parts-check"]:
    if plan.get("check"): out("  FAIL: group x is in no part")
    sys.exit(plan.get("check", 0))
if a == ["--parts"]:
    for p in plan["parts"]: out("%s\t%s\t%s" % (p["name"], p.get("marks", "-"), p.get("usual", 1)))
    sys.exit(0)
if a[:1] == ["--part"]:
    p = next((p for p in plan["parts"] if p["name"] == a[1]), None)
    if not p: sys.exit(2)
    ok, bad, s, code = part(p)
    out("PART %s: %d passed, %d failed, %.1f s" % (p["name"], ok, bad, s))
    sys.exit(code if code is not None else 1 if bad else 0)
fails = 0
for p in plan["parts"]:
    if "more" in p.get("marks", ""): continue
    fails += part(dict(p, does="utf8" if p.get("does") == "utf8" else "", seconds=0))[1]
sys.exit(1 if fails else 0)
