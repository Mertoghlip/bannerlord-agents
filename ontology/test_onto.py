#!/usr/bin/env python3
"""Tests of onto.py, on a made-up ontology in a scratch folder: python ontology/test_onto.py"""
import json, os, subprocess, sys, tempfile

TOOL = os.path.join(os.path.dirname(os.path.abspath(__file__)), "onto.py")
ENTRIES = """- id: a.side
  kind: term
  says: Our side is the lord and those who would come out to fight beside him.
- id: a.wait
  kind: setting
  says: How long he waits.
  value: 72
  min: 6
  max: 240
- id: a.waits
  kind: rule
  says: He waits where he stands until our side is strong enough.
  uses: [a.side, a.wait]
"""
UNITS = """- id: order
  what: An order.
  owner: someone
  entries: [a.waits]
  outputs: [code.json, "code.cs#part"]
  tests: [tests.cs]
"""
CODE = "before\n// ontology:begin part\nx = 1;\n// ontology:end part\nafter\n"
passed = failed = 0


def test(what, ok):
    global passed, failed
    passed, failed = passed + bool(ok), failed + (not ok)
    print(("  pass: " if ok else "  FAIL: ") + what)


class World:
    """A scratch project; onto() runs the tool on it and returns its exit code and words."""
    def __init__(self, entries=ENTRIES, units=UNITS):
        self.root = tempfile.mkdtemp(prefix="onto-")
        self.write("ontology/entries/a.yaml", entries)
        self.write("ontology/units.yaml", units)
        self.write("code.json", "{}\n")
        self.write("code.cs", CODE)
        self.write("tests.cs", "")
        self.onto("index")

    def write(self, path, text):
        p = os.path.join(self.root, *path.split("/"))
        os.makedirs(os.path.dirname(p), exist_ok=True)
        with open(p, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)

    def onto(self, *args):
        r = subprocess.run([sys.executable, "-B", TOOL] + list(args), capture_output=True, text=True, encoding="utf-8", env=dict(os.environ, ONTOLOGY_DIR=os.path.join(self.root, "ontology")))
        return r.returncode, r.stdout + r.stderr

    def build(self):
        self.onto("approve", "a.waits", "--by", "owner")
        self.onto("approve", "a.side", "a.wait", "--by", "command-center")
        return self.onto("built", "order", "--by", "someone")


def says(entries, words):
    code, out = World(entries).onto("check")
    return code == 1 and words in out


w = World()
test("a sound ontology passes, and its unit counts as not built", w.onto("check")[0] == 0 and "not built from its entries yet" in w.onto("check")[1])
test("nothing is noted as built from wording nobody approved", w.onto("built", "order", "--by", "x")[0] == 1)
test("the command center can't approve a rule", "only the owner" in w.onto("approve", "a.waits", "--by", "command-center")[1])
test("approved and built, everything passes", w.build()[0] == 0 and w.onto("check")[0] == 0)
w.write("code.json", "{ }\n")
test("an output changed by hand is caught", "code.json was changed by hand" in w.onto("check")[1])
w.write("code.json", "{}\n")
w.write("code.cs", CODE.replace("after", "something else"))
test("a change outside the built lines of a file is nobody's business", w.onto("check")[0] == 0)
w.write("code.cs", CODE.replace("x = 1", "x = 2"))
test("a change inside them is caught", "code.cs#part was changed by hand" in w.onto("check")[1])
w.write("code.cs", CODE.replace("// ontology:end part\n", ""))
test("lost marks are caught", "is missing" in w.onto("check")[1])
TWO = CODE + "// ontology:begin part\ny = 1;\n// ontology:end part\n"
two = World()
two.write("code.cs", TWO)
two.build()
sound = two.onto("check")[0] == 0
two.write("code.cs", TWO.replace("y = 1", "y = 2"))
changed = "code.cs#part was changed by hand" in two.onto("check")[1]
two.write("code.cs", TWO[:TWO.rindex("// ontology:end")])
test("a unit may have several stretches in one file, and each is watched", sound and changed and "is missing" in two.onto("check")[1])
w.write("code.cs", CODE)
w.write("ontology/entries/a.yaml", ENTRIES.replace("How long he waits.", "How long he may wait."))
out = w.onto("check")[1]
test("a changed entry the unit only leans on asks for a new build and a new approval", "entry a.wait changed since the last build" in out and "whose present wording nobody approved" in out)
w.write("ontology/entries/a.yaml", ENTRIES + "  note: Only a note.\n")
test("a note changes nothing", w.onto("check")[0] == 0)

os.remove(os.path.join(w.root, "tests.cs"))
test("a built unit without its tests is caught", "its test tests.cs is missing" in w.onto("check")[1])

test("a link to nowhere is caught", says(ENTRIES.replace("a.wait]", "a.gone]"), "uses a.gone, which doesn't exist"))
test("a number in a rule is caught", says(ENTRIES.replace("strong enough.", "3 times theirs."), "a number in a rule"))
test("a setting outside its limits is caught", says(ENTRIES.replace("value: 72", "value: 300"), "outside its own limits"))
test("an id used twice is caught", says(ENTRIES + "- id: a.side\n  kind: term\n  says: Again.\n", "is taken"))
test("the same thing said twice is caught", says(ENTRIES + "- id: a.again\n  kind: rule\n  says: He waits where he stands until our side is really strong enough.\n", "say almost the same"))
test("a text too long is caught", says(ENTRIES.replace("Our side is", "Our side is " + "very " * 60), "split it or shorten it"))
test("an unknown field is caught", says(ENTRIES + "  colour: red\n", "unknown field 'colour'"))
test("a fact must say how it is known", says(ENTRIES + "- id: a.fact\n  kind: fact\n  says: The game does it.\n", "needs 'known_from'"))
test("a text another YAML reader would take apart must be quoted", says(ENTRIES.replace("How long he waits.", "The wait: how long."), "in double quotes"))
test("a line that isn't an entry is caught with its place", says(ENTRIES + "loose words\n", "a.yaml:14"))

w = World(ENTRIES + "  open: Is it so?\n")
test("an open question can't be approved, and is listed", "open question" in w.onto("approve", "a.waits", "--by", "owner")[1] and "Is it so?" in w.onto("pending")[1])
w = World()
full, blind = w.onto("pack", "order")[1], w.onto("pack", "order", "--blind")[1]
test("a pack holds what the unit's entries lean on", all(i in full for i in ("a.side", "a.wait", "a.waits", "72", "code.json", "tests.cs")))
test("a blind pack doesn't say where the old code or the tests are", "a.side" in blind and "code.json" not in blind and "tests.cs" not in blind)
test("find and for answer", "a.waits" in w.onto("find", "stands", "strong")[1] and "a.waits" in w.onto("for", "code.cs")[1] and "by hand" in w.onto("for", "other.cs")[1])


def saved(w, change=lambda docs: None):
    """What the page would hold of this world, changed, as three files the way its database gives them."""
    out = os.path.join(w.root, "page")
    w.onto("page-out", out, "--all")
    docs = {k: {n[:-5]: json.load(open(os.path.join(out, k, n), encoding="utf-8")) for n in os.listdir(os.path.join(out, k))} for k in ("entries", "units", "areas")}
    change(docs)
    for k, d in docs.items():
        w.write("page/%s.txt" % k, "".join(json.dumps({"notice": "data", "id": i, "data": x, "version": 1}, ensure_ascii=False) + "\n" for i, x in d.items()))
    return ["page-in"] + ["%s=%s" % (k, os.path.join(out, k + ".txt")) for k in docs]


w = World("# An area: for trying.\n" + ENTRIES + "  note: \"One: two, \\\"three\\\" # four\"\n")
w.build()
said = w.onto(*saved(w))
text = open(os.path.join(w.root, "ontology", "entries", "a.yaml"), encoding="utf-8").read()
test("to the page and back changes nothing", said == (0, "Nothing changed.\n") and w.onto("check")[0] == 0 and text.startswith("# An area: for trying.\n") and '"One: two, \\"three\\" # four"' in text)


def edit(docs):
    e = docs["entries"]
    e["a.wait"]["value"] = "48"
    e["a.waits"]["remark"] = {"text": "Where does he stand?"}
    e["a.food"] = {"kind": "rule", "says": "A lord without food buys some first.", "area": "a", "approval": {"by": "owner", "on": "2026-12-24", "text": "0" * 16}, "history": [], "changed": {"by": "owner"}}
    e["b.new"] = {"kind": "term", "says": "Yes: a word.", "area": "b"}
    del e["a.side"]["approval"]
    e["a.side"]["removed"] = "2026-12-24"
    docs["units"]["order"]["entries"].append("a.food")


said = w.onto(*saved(w, edit))[1]
test("what I did on the page is told", all(x in said for x in ("changed: a.wait: value: 72 -> 48", "REMARK on a.waits: Where does he stand?", "new: a.food", "approved by the owner: a.food (an earlier wording, not this one)", "removed: a.side", "unit order: entries +a.food", "new: b.new")))
out = w.onto("check")[1]
test("and it reaches the files, where the checks see it", all(x in out for x in ("uses a.side, which doesn't exist", "entry a.wait changed since the last build", "entry a.food is new since the last build", "built from a.food, whose present wording nobody approved")) and "Yes: a word." in w.onto("show", "b.new")[1])
before = open(os.path.join(w.root, "ontology", "entries", "a.yaml"), encoding="utf-8").read()
w.write("page/entries.txt", '{"id": "a.wait", "version": 1}\n')
test("documents that came without their content change nothing", w.onto("page-in", "entries=" + os.path.join(w.root, "page", "entries.txt"))[0] == 1 and before == open(os.path.join(w.root, "ontology", "entries", "a.yaml"), encoding="utf-8").read())

print("%d passed, %d failed" % (passed, failed))
sys.exit(1 if failed else 0)
