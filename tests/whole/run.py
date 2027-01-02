"""The whole test: all checks as many small parts side by side, as many as the computer has room for (contract ontology/contracts/whole-test.md).
    python -I tests/whole/run.py --exe <program> --work <folder> [--way sliding|old|both] [--times <file>] [--control <folder>] [--only <part>[,<part>...]]
                                 [--quiet] [--set <setting>=<number>]... [--room <file>] [--wait <minutes>] [--while <process id>]
Exit code 0: clean; 1: something failed; 3: what failed has passed alone; 4: the parts aren't the whole, or both ways don't agree; 5: the runner was stopped or broke off itself;
97: no room in time; 2: wrong call."""
import argparse
import json
import os
import re
import shutil
import sys
import time
import traceback

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import compare  # noqa: E402
import computer  # noqa: E402

# the settings of area whole-test: usual value, limits
SETTINGS = {"look-every": (2, 0.2, 30), "memory-left": (7, 2, 40), "memory-most": (8, 0.5, 40), "ram-left": (2, 0, 20), "cores-left": (1, 0, 16), "most": (60, 1, 200), "hangs-times": (10, 2, 100), "hangs-least": (600, 5, 7200)}
NAME = re.compile(r"[a-z0-9-]+(\.\d+)?$")
BIG = re.compile(r"big(-\d+)?")
LAST = re.compile(r"PART (\S+): (\d+) passed, (\d+) failed, (\d+(?:\.\d+)?) s$")
PASSED, FAILED, ALONE = "passed", "failed", "failed beside others, passed alone"
UNKNOWN_GB, BIG_GB = 1.0, 3.0
OLD_USUAL, OLD_HANGS = 1200, 3600   # the old way: its usual seconds, and those after which it counts as hanging


class Stop(Exception):
    """The test ends here: its exit code, and the words for it."""
    def __init__(self, code, words): super().__init__(words); self.code = code


class Part:
    def __init__(self, number, name, marks, usual, known, most_gb):
        self.number, self.name, self.usual = number, name, known.get("seconds", usual)
        self.alone, self.more, self.apart = "alone" in marks, "more" in marks, {m for m in marks if m.startswith("apart-")}
        big = [float(m[4:]) if m != "big" else BIG_GB for m in marks if BIG.fullmatch(m)]
        self.cores, self.gb = known.get("cores", 1.0), min(most_gb, known.get("memory_gb", max(big, default=UNKNOWN_GB)))   # more it can't get


def failed_lines(row): return sorted(compare.line(c) for c in row["checks"])


def changed(row, was):
    """The failed checks that failed last time as well, but with another line."""
    _, now, before = compare.pairs(row["checks"], was, compare.line)
    return [{"now": n, "last": l} for n, l in compare.pairs(now, before, lambda c: compare.beginning(compare.name(c)))[0]]


class Running:
    def __init__(self, test, part, again):
        self.part, self.again, self.test = part, again, test
        self.folder = os.path.join(test.work, "t", "%02d%s" % (part.number, "b" if again else ""))
        os.makedirs(self.folder, exist_ok=True)
        self.path = os.path.join(test.work, "parts", part.name + (".again" if again else "") + ".txt")
        env = {k: v for k, v in os.environ.items() if k.upper() not in ("TEMP", "TMP", "BANNERLORD_AGENTS_ROOT")}
        env["TEMP"] = env["TMP"] = self.folder
        with open(self.path, "wb") as out: self.box = computer.Container(test.program + ["--part", part.name], self.folder, env, out, test.set["memory-most"])
        self.began, self.worked, self.used, self.gb, self.most_gb, self.hung = time.monotonic(), 0.0, 0.0, 0.0, 0.0, None

    def look(self, seconds):
        worked = self.box.worked()
        self.used, self.worked = (worked - self.worked) / seconds if seconds > 0 else 0.0, worked
        self.gb, most = self.box.memory()
        self.most_gb = max(self.most_gb, most, self.gb)

    def needs_cores(self): return max(self.used, self.part.cores)
    def still_gb(self, bare): return max(self.part.gb, self.gb) if bare else max(0.0, self.part.gb - self.gb)

    def over(self):
        """True once it has ended or had to be stopped."""
        longest = max(self.test.set["hangs-least"], self.test.set["hangs-times"] * self.part.usual)
        if self.box.ended() is None and time.monotonic() - self.began > longest: self.hung = longest
        return self.hung is not None or self.box.ended() is not None

    def end(self):
        seconds, code = time.monotonic() - self.began, self.box.ended()
        worked, (_, most) = self.box.worked(), self.box.memory()
        self.box.close()
        r = judge(self.part.name, compare.read(self.path), code, self.hung)
        r.update(seconds=round(seconds, 1), cores=round(worked / seconds, 2) if seconds > 0 else 0.0, memory_gb=round(max(most, self.most_gb), 2), began=round(self.began - self.test.began, 1))
        r["folder"] = self.folder if r["state"] == FAILED else None
        if r["state"] == PASSED: shutil.rmtree(self.folder, ignore_errors=True)
        return r


def judge(name, text, code, hung):
    """What a part's lines, its last one and its exit code say together."""
    lines = text.rstrip().split("\n")
    found = [(ok, t) for ok, t in compare.checks(text)]
    passed, failed = sum(ok for ok, _ in found), [t for ok, t in found if not ok]
    last = LAST.match(lines[-1].rstrip("\r"))
    why = what = None
    if hung is not None: why, what = "stopped after %g s" % hung, "hung"
    elif not last or last[1] != name: why, what = "broke off without its last line", "broke off"
    elif (int(last[2]), int(last[3])) != (passed, len(failed)): why, what = "its last line says %s passed and %s failed, its lines %d and %d" % (last[2], last[3], passed, len(failed)), "counted wrong"
    elif code != (1 if failed else 0): why, what = "exit code %s" % code, "broke off"
    if why: failed.append(name + " " + what)
    r = {"name": name, "state": FAILED if failed else PASSED, "passed": passed, "failed": len(failed), "checks": failed}
    if why: r["why"] = why
    return r


class Test:
    def __init__(self, o):
        self.o, self.work, self.set = o, os.path.abspath(o.work), {k: v[0] for k, v in SETTINGS.items()}
        for s in o.set:
            k, _, v = s.partition("=")
            try: n = float(v)
            except ValueError: n = None
            if k not in SETTINGS or n is None or not SETTINGS[k][1] <= n <= SETTINGS[k][2]: raise Stop(2, "no such setting, or outside its limits: " + s)
            self.set[k] = n
        exe = os.path.abspath(o.exe)
        if not os.path.isfile(exe): raise Stop(2, "there is no program " + exe)
        self.program = [sys.executable, "-I", exe] if exe.lower().endswith(".py") else [exe]
        for folder in ("parts", "t"):
            shutil.rmtree(os.path.join(self.work, folder), ignore_errors=True)
            os.makedirs(os.path.join(self.work, folder), exist_ok=True)
        self.owner, self.note, self.result = computer.Process(o.owner) if o.owner else None, None, None
        self.events = open(os.path.join(self.work, "events.jsonl"), "w", encoding="utf-8", newline="\n")
        self.computer, self.running, self.done, self.again = computer.Computer(o.room), [], {}, {}
        self.began = self.looked = time.monotonic()
        self.now = self.reason = self.said = self.waited_since = None
        self.held, self.last_part, self.most, self.cores = {}, None, 0, os.cpu_count() or 1
        self.ran = self.beside = 0.0        # seconds in which any part ran, and those times how many
        self.looks = self.parts_busy = self.others_busy = 0.0   # the same for the cores, from look to look
        self.leftover = 0.0                 # work of parts that have ended since the last look

    def event(self, **e):
        self.events.write(json.dumps(dict(t=round(time.monotonic() - self.began, 1), **e), ensure_ascii=False) + "\n"); self.events.flush()

    # ---------------------------------------------------------------- what the program knows

    def ask(self, what):
        folder = os.path.join(self.work, "t", "ask"); os.makedirs(folder, exist_ok=True)
        path = os.path.join(folder, "said.txt")
        try:
            code = self.alone([what], folder, path, 300)
            if code is None: raise Stop(4, "the program doesn't answer " + what)
            return code, compare.read(path).replace("\r\n", "\n")
        finally: shutil.rmtree(folder, ignore_errors=True)

    def alone(self, words, folder, path, longest):
        """Runs the program with these words and nothing else; gives its exit code, None when it took too long."""
        env = {k: v for k, v in os.environ.items() if k.upper() not in ("TEMP", "TMP", "BANNERLORD_AGENTS_ROOT")}
        env["TEMP"] = env["TMP"] = folder
        began = time.monotonic()
        with open(path, "wb") as out: box = computer.Container(self.program + words, folder, env, out)
        try:
            while box.ended() is None and time.monotonic() - began < longest: self.goes_on(); time.sleep(0.05)
            return box.ended()
        finally: box.close()

    def goes_on(self):
        """Whoever started this test holds the turn for it; without him another one may already have begun."""
        if self.owner and self.owner.gone(): raise Stop(5, "STOPPED: the process that started this test is gone")

    def until_room(self, part):
        """Waits until this one may begin while nothing runs."""
        while True:
            why = self.may(part, self.look())
            self.waits(why)
            if not why: return
            at = time.monotonic()
            while time.monotonic() < at + self.set["look-every"]: self.goes_on(); time.sleep(0.05)
            self.held[why] = self.held.get(why, 0.0) + time.monotonic() - at

    def parts(self):
        if not self.o.only:
            code, text = self.ask("--parts-check")
            if code: raise Stop(4, "THE PARTS ARE NOT THE WHOLE\n" + text.rstrip())
        code, text = self.ask("--parts")
        if code: raise Stop(4, "the program has no list of its parts (exit code %d)" % code)
        known, parts = self.times(), []
        for line in text.splitlines():
            if not line.strip(): continue
            f = line.split("\t")
            try: name, marks, usual = f[0], [m for m in f[1].split(",") if m and m != "-"], float(f[2])
            except (IndexError, ValueError): raise Stop(4, "a line of --parts can't be read: " + line)
            strange = [m for m in marks if m not in ("alone", "more") and not BIG.fullmatch(m) and not re.match(r"apart-.+", m)]
            if not NAME.match(name) or strange: raise Stop(4, "a line of --parts holds something unknown: " + line)
            if any(p.name == name for p in parts): raise Stop(4, "two parts are called " + name)
            parts.append(Part(len(parts) + 1, name, marks, usual, known.get(name, {}), self.set["memory-most"]))
        if not parts: raise Stop(4, "the program names no parts")
        self.all = len(parts)
        if self.o.only:
            want = [n.strip() for n in self.o.only.split(",") if n.strip()]
            no = [n for n in want if all(p.name != n for p in parts)]
            if no or not want: raise Stop(2, "there is no part called " + ", ".join(no))
            parts = [p for p in parts if p.name in want]
        return parts

    def times(self, what="parts"):
        try:
            with open(self.o.times, encoding="utf-8-sig") as f: return json.load(f)[what]
        except (OSError, ValueError, KeyError, TypeError): return {}

    def over(self, name, text, known):
        """What a part passed over; new: it didn't when it last ran."""
        was = known.get(name)
        return [{"part": name, "what": w, "new": was is not None and compare.name(w) not in was} for w in compare.passed_over(text)]

    def keep_times(self, over):
        if not self.o.times: return
        known, passed, red = self.times(), self.times("passed_over"), self.times("failed")
        passed.update({n: [] for n in self.done})
        for o in over: passed[o["part"]].append(compare.name(o["what"]))
        for r in self.done.values():
            if r["state"] == PASSED: known[r["name"]] = {k: r[k] for k in ("seconds", "cores", "memory_gb")}
            red.pop(r["name"], None)
            if r["state"] == FAILED and "why" not in r: red[r["name"]] = failed_lines(r)
        new = "%s.%d.new" % (self.o.times, os.getpid())
        with open(new, "w", encoding="utf-8") as f: json.dump({"parts": known, "passed_over": passed, "failed": red}, f, indent=1, sort_keys=True)
        os.replace(new, self.o.times)

    # ---------------------------------------------------------------- the queue

    def control(self, name):
        """What the file of that name in the control folder holds; None when it isn't there."""
        if not self.o.control: return None
        try:
            with open(os.path.join(self.o.control, name), encoding="utf-8-sig") as f: return f.read()
        except OSError: return None

    def look(self):
        """The computer as it is now, and how busy its cores were since the last look."""
        at = time.monotonic(); seconds = at - self.looked
        if self.now is None or seconds >= 0.15 or self.leftover and not self.running:
            seconds = max(seconds, 0.01)
            for r in self.running: r.look(seconds)
            used = sum(r.used for r in self.running) + self.leftover / seconds
            if self.running or self.leftover:
                self.looks += seconds; self.parts_busy += used * seconds
            self.now, was = self.computer.look(used), self.running or self.leftover
            if was: self.others_busy += min(self.now["busy"], self.now["cores"]) * seconds
            self.cores, self.looked, self.leftover = self.now["cores"], at, 0.0
        return self.now

    def may(self, part, now):
        """Why this part can't begin now; None when it can. What holds for every part comes first."""
        if self.control("heavy.hold") is not None: return "on hold"
        plays = self.computer.plays()
        if plays == "mine": return "my own game"
        slots = self.control("heavy.slots")
        try: one = slots is not None and int(slots.split()[0]) <= 1
        except (ValueError, IndexError): one = False
        if self.running:
            if one or plays: return "one part at a time"
            if len(self.running) >= self.set["most"]: return "the most allowed"
            if now["cores"] - now["busy"] - sum(r.needs_cores() for r in self.running) - self.set["cores-left"] < part.cores: return "cores"
        for what, left in (("memory_gb", "memory-left"), ("ram_gb", "ram-left")):
            free, bare = now[what]
            if free - sum(r.still_gb(bare) for r in self.running) - part.gb < self.set[left]: return "memory"
        if any(part.apart & r.part.apart for r in self.running): return "parts kept apart"
        return None

    def begin(self, queue, now, again, one):
        """Starts every part of the queue that fits, the first ones first, with one only the first; gives what keeps the first that doesn't."""
        why = None
        for part in list(queue):
            no = self.may(part, now)
            if no: why = why or no
            else:
                queue.remove(part)
                self.running.append(Running(self, part, again))
                self.most = max(self.most, len(self.running))
                self.event(what="start", part=part.name, again=again, beside=len(self.running) - 1)
            if one or no in ("on hold", "my own game", "one part at a time", "the most allowed", "cores"): break
        return why

    def waits(self, why):
        """Notes what holds the test back, and gives up when nothing has run for too long."""
        if why != self.reason:
            self.reason = why
            if why: self.event(what="waits", why=why)
        if not why or self.running: self.said = self.waited_since = None; return
        if why != self.said: print("Waiting: " + why, flush=True); self.said = why
        self.waited_since = self.waited_since or time.monotonic()
        if time.monotonic() - self.waited_since > self.o.wait * 60: raise Stop(97, "NOT FINISHED: no room for %g minutes (%s)" % (self.o.wait, why))

    def drain(self, parts, into, one=False, again=False, counts_as=None):
        """Runs them all and puts their results into into. one: one after the other, nothing of the test beside them; counts_as: what all the time of it stands under."""
        queue, last = parts if one else sorted(parts, key=lambda p: -p.usual), time.monotonic()
        queue = list(queue)
        while queue or self.running:
            now, why = self.look(), None
            if queue and not (one and self.running): why = self.begin(queue, now, again, one)
            elif not queue and not one: why = "the last parts"
            self.waits(why)
            until = time.monotonic() + self.set["look-every"]
            while time.monotonic() < until and not any(r.over() for r in self.running): self.goes_on(); time.sleep(0.05)
            at = time.monotonic(); seconds = at - last; last = at
            held = counts_as or why
            if held: self.held[held] = self.held.get(held, 0.0) + seconds
            if self.running: self.ran += seconds; self.beside += len(self.running) * seconds
            for r in [r for r in self.running if r.over()]:
                self.running.remove(r)
                self.leftover += max(0.0, r.box.worked() - r.worked)
                into[r.part.name] = result = r.end()
                if not one: self.last_part = r.part.name
                self.event(what="end", part=r.part.name, again=again, state=result["state"])
            if not self.running: self.look()   # the last stretch counts too
        self.reason = None

    # ---------------------------------------------------------------- both ways

    def sliding(self):
        self.until_room(Part(0, "the list of parts", [], 1, {}, self.set["memory-most"]))
        parts = self.parts()
        self.drain([p for p in parts if not p.alone], self.done)
        self.drain([p for p in parts if p.alone], self.done, one=True, counts_as="parts that run alone")
        failed, red = [p for p in parts if self.done[p.name]["state"] == FAILED], self.times("failed")
        for p in failed:
            r = self.done[p.name]
            if "why" not in r and red.get(p.name) == failed_lines(r): r["same_way"] = True
            elif p.name in red and changed(r, red[p.name]): r["changed"] = changed(r, red[p.name])
        failed = [p for p in failed if "same_way" not in self.done[p.name]]
        self.drain(failed, self.again, one=True, again=True, counts_as="failed parts once more")
        for p in failed:
            if self.again[p.name]["state"] == PASSED: self.done[p.name]["state"] = ALONE
        rows, texts, known = [self.done[p.name] for p in parts], {p.name: self.lines(p.name) for p in parts}, self.times("passed_over")
        joined, over = "".join(texts.values()), [o for p in parts for o in self.over(p.name, texts[p.name], known)]
        # the result stands whether or not this can be written
        try: self.keep_times(over)
        except OSError as e: self.note = "What each part needed could not be kept: %s" % e
        self.more = [p.name for p in parts if p.more]
        head = "THE WHOLE TEST, %d parts" % len(parts) if not self.o.only else "ONLY THESE PARTS, %d of %d: %s" % (len(parts), self.all, ", ".join(p.name for p in parts))
        return self.finish("sliding", head, rows, joined, over)

    def lines(self, name):
        text = compare.read(os.path.join(self.work, "parts", name + ".txt")).replace("\r\n", "\n")
        return text if not text or text.endswith("\n") else text + "\n"

    def old(self):
        """The program without arguments: one process, one story."""
        folder, path = os.path.join(self.work, "t", "old"), os.path.join(self.work, "old.txt")
        os.makedirs(folder, exist_ok=True)
        self.until_room(Part(0, "the old way", [], OLD_USUAL, {}, self.set["memory-most"]))
        began = time.monotonic()
        code = self.alone([], folder, path, OLD_HANGS)
        text = compare.read(path).replace("\r\n", "\n")
        found = list(compare.checks(text))
        failed = [t for ok, t in found if not ok]
        why = "stopped after %d s" % OLD_HANGS if code is None else "no check in its lines" if not found else "exit code %s" % code if code != (1 if failed else 0) else None
        if why: failed.append("the old way broke off (%s)" % why)
        row = {"name": "the old way", "state": FAILED if failed else PASSED, "passed": sum(ok for ok, _ in found), "failed": len(failed), "checks": failed, "seconds": round(time.monotonic() - began, 1),
               "began": round(began - self.began, 1), "folder": folder if failed else None}
        if why: row["why"] = why
        if not failed: shutil.rmtree(folder, ignore_errors=True)
        return row, text

    def finish(self, way, head, rows, joined, over):
        """Puts the result together, writes it and prints it; gives the exit code."""
        seconds, passed, failed = time.monotonic() - self.began, sum(r["passed"] for r in rows), sum(r["failed"] for r in rows)
        bad = [r for r in rows if r["state"] == FAILED]
        code = 0 if not failed else 1 if bad else 3
        result = {"way": way, "clean": code == 0, "only": bool(self.o.only), "checks": passed + failed, "passed": passed, "failed": failed, "seconds": round(seconds, 1)}
        out = ["", head]
        for r in sorted(rows, key=lambda r: -r["seconds"]):
            more = "; ".join(x for x in (r.get("why"), ALONE if r["state"] == ALONE else "the same way as last time, not run again" if "same_way" in r else None) if x)
            out.append("%s: %d passed, %d failed, %.1f s%s" % (r["name"], r["passed"], r["failed"], r["seconds"], " (" + more + ")" if more else ""))
            last = {c["now"]: c["last"] for c in r.get("changed", [])}
            for c in r["checks"]: out += ["    FAIL: " + c] + (["    last time: " + last[c]] if c in last else [])
        out.append("%d checks, %d passed, %d failed, %.0f s%s" % (passed + failed, passed, failed, seconds, "" if way == "old" else " (all parts added up: %.0f s)" % sum(r["seconds"] for r in rows)))
        if way != "old":
            average, looks = self.beside / self.ran if self.ran else 0.0, self.looks or 1.0
            busy, others = (self.parts_busy + self.others_busy) / looks, self.others_busy / looks
            held = {k: round(v, 1) for k, v in sorted(self.held.items(), key=lambda x: -x[1]) if v >= 1}
            result.update(most_beside=self.most, average_beside=round(average, 1), cores=self.cores, cores_busy=round(busy, 1), cores_others=round(others, 1), held_back=held, last_part=self.last_part)
            out.append("Side by side: %d at most, %.1f on average. Cores busy: %.1f of %d on average, %.1f of them with other things." % (self.most, average, busy, self.cores, others))
            out.append("Held back by: %s." % (", ".join("%s %.0f s%s" % (k, v, " (%s)" % self.last_part if k == "the last parts" else "") for k, v in held.items()) or "nothing"))
        result["passed_over"] = over
        if over: out += ["Passed over:"] + ["    %s: %s%s" % (o["part"], o["what"], " (new)" if o["new"] else "") for o in over]
        if self.note: out.append(self.note)
        result["parts"] = rows
        self.result = result
        lasting = sum(r["failed"] for r in bad)
        last = "ALL CHECKS PASSED" if code == 0 else "%d CHECK(S) FAILED" % lasting if bad else "NOT CLEAN: %d CHECK(S) FAILED BESIDE OTHERS AND PASSED ALONE" % failed
        if bad and failed > lasting: last += ", %d MORE BESIDE OTHERS AND PASSED ALONE" % (failed - lasting)
        if over: last += ", %d PASSED OVER: %s" % (len(over), ", ".join(dict.fromkeys(o["part"] for o in over)))
        words = "\n".join(out + ["", last]) + "\n"
        self.keep_result()
        with open(os.path.join(self.work, "whole.txt"), "w", encoding="utf-8", newline="\n") as f: f.write(joined + words)
        if not self.o.quiet: print(joined, end="")
        print(words, end="", flush=True)
        return code

    def keep_result(self):
        with open(os.path.join(self.work, "result.json"), "w", encoding="utf-8") as f: json.dump(self.result, f, ensure_ascii=False, indent=1)

    def run(self):
        if self.o.way == "old":
            row, text = self.old()
            return self.finish("old", "THE WHOLE TEST, the old way", [row], text, self.over("the old way", text, {}))
        if self.o.way == "sliding": return self.sliding()
        row, text = self.old()
        print("The old way: %d passed, %d failed, %.0f s" % (row["passed"], row["failed"], row["seconds"]), flush=True)
        self.began, self.held = time.monotonic(), {}
        code = self.sliding()
        c = compare.Comparison(text, compare.without(compare.read(os.path.join(self.work, "whole.txt")), self.more),
                               ["%s: %s" % (r["name"], r["why"]) for r in [row] + self.result["parts"] if "why" in r])
        self.result["agree"] = c.agree
        self.keep_result()
        print("\n" + c.words_of_it(), flush=True)
        return code if c.agree else 4

    def close(self):
        for r in self.running: r.box.close()
        self.events.close()
        t = os.path.join(self.work, "t")
        if os.path.isdir(t) and not os.listdir(t): os.rmdir(t)


def main(argv):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    a = argparse.ArgumentParser(prog="run.py", description="The whole test, as many small parts side by side as there is room for.")
    a.add_argument("--exe", required=True); a.add_argument("--work", required=True); a.add_argument("--way", type=str.lower, choices=("sliding", "old", "both"), default="sliding")
    a.add_argument("--while", dest="owner", type=int)
    for name in ("--times", "--control", "--only", "--room"): a.add_argument(name)
    a.add_argument("--quiet", action="store_true"); a.add_argument("--set", action="append", default=[]); a.add_argument("--wait", type=float, default=60)
    o, test = a.parse_args(argv), None
    if o.only is not None and o.way != "sliding": a.error("--only goes with the sliding way alone")
    try:
        test = Test(o)
        return test.run()
    except Stop as s:
        print(s, flush=True)
        return s.code
    except KeyboardInterrupt:
        print("\nSTOPPED", flush=True)
        return 5
    except Exception:
        # never one of the codes that say something about the checks
        traceback.print_exc(file=sys.stdout)
        print("\nNOT FINISHED: the runner itself broke off", flush=True)
        return 5
    finally:
        if test: test.close()


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
