"""Whether the parts hold the same checks as the old way (contract ontology/contracts/whole-test.md, section 4).
    python -I tests/whole/compare.py <old output> <whole.txt> [--without <part>[,<part>...]]      exit code 0: both ways agree, 4: they don't"""
import collections
import re
import sys

NUMBER = re.compile(r"\d+(?:[.,:]\d+)*")
TEMP = re.compile(r"[A-Za-z]:[\\/](?:[^\\/:*?\"<>|\r\n]+[\\/])*(?:Temp|t)[\\/][^\s\"'<>|,;)]*", re.I)
SAME = 60   # so many letters at the beginning make two names the same check, when not all of them agree


def checks(text):
    """The checks of an output, in its order: whether each passed, and its text."""
    for line in text.lstrip("\ufeff").split("\n"):   # not splitlines: a check's own words can hold other signs that Python takes for the end of a line
        line = line.rstrip("\r")
        if line.startswith("  pass: "): yield True, line[8:]
        elif line.startswith("  FAIL: "): yield False, line[8:]


def passed_over(text):
    """What it says it left out."""
    return [line[15:].rstrip("\r") for line in text.lstrip("\ufeff").split("\n") if line.startswith("  passed over: ")]


def without(text, parts):
    """The joined lines of all parts without those of some."""
    kept, now = [], []
    for line in text.split("\n"):
        now.append(line)
        if line.startswith("PART "):
            if line[5:].split(":")[0] not in parts: kept += now
            now = []
    return "\n".join(kept + now)


def name(text):
    text = TEMP.sub("<temp>", text)
    return "".join(c if ord(c) < 128 else "?" for c in NUMBER.sub("#", text)).rstrip()


def line(text):
    """A check's whole text, to be compared with that of another day: every word and number counts, only its own folders don't."""
    return TEMP.sub("<temp>", text).rstrip()


def beginning(called): return called[:SAME]


def pairs(one, other, key):
    """Takes off both lists what has the same key, as often as it stands in both; gives the pairs. one, other: lists of (key's source, line)."""
    there, both = collections.defaultdict(list), []
    for c in other: there[key(c)].append(c)
    left = []
    for c in one:
        same = there.get(key(c))
        if same: both.append((c, same.pop(0)))
        else: left.append(c)
    return both, left, [c for c in other if any(c is x for x in there[key(c)])]


class Comparison:
    """broken: what broke off on either side, in words; checks that were never come to can't be compared."""
    def __init__(self, old, parts, broken=()):
        a, b = [[(name(t), ok, t) for ok, t in checks(x)] for x in (old, parts)]
        self.old, self.parts = len(a), len(b)
        # a check that failed in both first, so that of several with one name the failed ones meet
        same, a, b = pairs(a, b, lambda c: (c[0], c[1]))
        more, a, b = pairs(a, b, lambda c: c[0])
        words, self.only_old, self.only_parts = pairs(a, b, lambda c: beginning(c[0]))
        self.words = [(x[2], y[2]) for x, y in words]
        both = same + more + words
        self.failed_both = [x[2] for x, y in both if not x[1] and not y[1]]
        self.failed_old = [x[2] for x, y in both if not x[1] and y[1]]
        self.failed_parts = [y[2] for x, y in both if x[1] and not y[1]]
        self.only_old, self.only_parts = [c[2] for c in self.only_old], [c[2] for c in self.only_parts]
        self.broken = list(broken)
        self.agree = self.old > 0 and not (self.broken or self.only_old or self.only_parts or self.failed_old or self.failed_parts)

    def words_of_it(self):
        if self.agree: out = ["BOTH WAYS AGREE: %d checks, %s of them failed in both" % (self.parts, len(self.failed_both) or "none")]
        else: out = ["BOTH WAYS DON'T AGREE: %d checks in the old way, %d in the parts" % (self.old, self.parts)]
        for what, lines in (("broke off", self.broken), ("only in the old way", self.only_old), ("only in the parts", self.only_parts), ("failed only in the old way", self.failed_old), ("failed only in the parts", self.failed_parts)):
            if lines: out += ["%s (%d):" % (what, len(lines))] + ["    " + l for l in lines]
        if self.words: out += ["the same with other words (%d):" % len(self.words)] + [l for x, y in self.words for l in ("    old:   " + x, "    parts: " + y)]
        return "\n".join(out)


def read(path):
    with open(path, "rb") as f: raw = f.read()
    try: return raw.decode("utf-8-sig")
    except UnicodeDecodeError: return raw.decode("cp1252", "replace")


def main(argv):
    parts = argv[3].split(",") if len(argv) == 4 and argv[2] == "--without" else []
    if len(argv) != 2 and not parts: print(__doc__); return 2
    sys.stdout.reconfigure(encoding="utf-8")
    c = Comparison(read(argv[0]), without(read(argv[1]), parts))
    print(c.words_of_it())
    return 0 if c.agree else 4


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
