#!/usr/bin/env python3
"""The ontology's own tool: reads the entries, checks them, hands them out, and keeps code and entries from drifting apart.

  python ontology/onto.py check                     every check; ends with code 1 if one fails
  python ontology/onto.py show <id>                 one entry, what it uses and what uses it
  python ontology/onto.py pack <unit> [--blind]     all a chat needs to build or test one unit (--blind: only the entries, for a clean rebuild)
  python ontology/onto.py find <words>              entries that say something about these words
  python ontology/onto.py for <file>                the units and entries a file is built from
  python ontology/onto.py pending                   what waits for approval or for an answer
  python ontology/onto.py approve <id>... --by owner|command-center|battle-agent|campaign-agents|lieutenant|testing|my-game
  python ontology/onto.py built <unit> --by <who>   after a build whose tests passed: notes the entries and outputs as they are now
  python ontology/onto.py index                     writes INDEX.md
  python ontology/onto.py page-in entries=<file> units=<file> areas=<file> packs=<file> [--side battle|campaign|lieutenant]
                                                    takes my page's saved documents over into the entries, the approvals and the units, and says what changed; --side: only that agent's part
  python ontology/onto.py page-out <folder> [--all] writes what the page needs to know from here (builds, what the files hold); --all: the entries too, for an empty page

It needs nothing but Python 3.8 or later. The entries are YAML kept to a small part of it (see README.md), so any YAML reader can read them too.
"""
import datetime, hashlib, json, os, re, sys

HERE = os.environ.get("ONTOLOGY_DIR") or os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)
KINDS = {"term": "command-center", "setting": "command-center", "fact": "command-center", "rule": "owner", "decision": "owner"}
FIELDS = {"id", "kind", "says", "example", "uses", "because", "value", "min", "max", "unit", "known_from", "where", "version", "replaces", "since", "faults", "open", "note"}
NEEDS = {"setting": ("value",), "fact": ("known_from", "where", "version")}
KNOWN = {"read", "seen", "tried", "disputed"}
LONGEST, INDEX_MOST, PACK_MOST = 250, 16 * 1024, 48000
LISTS = {"uses", "because", "entries", "outputs", "tests", "references", "faults"}
UNIT_FIELDS = {"id", "what", "entries", "outputs", "tests", "references", "owner", "note"}


class Bad(Exception):
    pass


# ---------- reading ----------

def read_flat(path):
    """A list of flat entries: '- key: value', then '  key: value'. Values: a bare or double-quoted text, or a [list] on one line."""
    out, cur = [], None
    with open(path, encoding="utf-8") as f:
        for no, line in enumerate(f, 1):
            line = line.rstrip("\r\n")
            if not line.strip() or line.lstrip().startswith("#"):
                continue
            m = re.match(r"^(- |  )([a-z_]+):(?: (.*))?$", line)
            at = "%s:%d" % (os.path.relpath(path, REPO).replace("\\", "/"), no)
            if not m:
                raise Bad(at + ": not '- key: value' or '  key: value': " + line[:80])
            if m.group(1) == "- ":
                cur = {"_at": at}
                out.append(cur)
            if cur is None:
                raise Bad(at + ": a field before the first '- '")
            key, raw = m.group(2), (m.group(3) or "").strip()
            if key in cur:
                raise Bad(at + ": '" + key + "' twice in one entry")
            cur[key] = value(raw, key, at)
    return out


def value(raw, key, at):
    if raw.startswith("["):
        if not raw.endswith("]"):
            raise Bad(at + ": a list must end on its own line")
        return [scalar(x.strip(), at) for x in split(raw[1:-1])] if raw[1:-1].strip() else []
    v = scalar(raw, at)
    return [v] if key in LISTS else v


def split(s):
    parts, cur, quoted = [], "", False
    for c in s:
        if c == '"':
            quoted = not quoted
        if c == "," and not quoted:
            parts.append(cur)
            cur = ""
        else:
            cur += c
    return parts + [cur]


def scalar(raw, at):
    if raw.startswith('"'):
        try:
            return json.loads(raw)
        except ValueError:
            raise Bad(at + ": a quoted text that doesn't read: " + raw[:60])
    if not raw:
        raise Bad(at + ": an empty value")
    # what a real YAML reader would take for something else must be quoted, so both read the same
    if ": " in raw or " #" in raw or raw[0] in "&*!|>'%@`{}#" or raw.endswith(":") or raw.lower() in ("yes", "no", "on", "off", "true", "false", "null", "~"):
        raise Bad(at + ": put this value in double quotes: " + raw[:60])
    return raw


class Onto:
    def __init__(self):
        self.entries, self.units, self.problems = {}, {}, []
        folder = os.path.join(HERE, "entries")
        for name in sorted(os.listdir(folder)):
            if name.endswith(".yaml"):
                self.take(os.path.join(folder, name), self.entries, name[:-5])
        units = os.path.join(HERE, "units.yaml")
        if os.path.exists(units):
            self.take(units, self.units, None)
        self.approvals = load_json("approvals.json")
        self.built = load_json("built.json")

    def take(self, path, into, area):
        try:
            rows = read_flat(path)
        except Bad as e:
            self.problems.append(str(e))
            return
        for r in rows:
            if "id" not in r:
                self.problems.append(r["_at"] + ": no id")
            elif r["id"] in into:
                self.problems.append("%s: the id %s is taken (%s)" % (r["_at"], r["id"], into[r["id"]]["_at"]))
            else:
                r["_area"] = area
                into[r["id"]] = r

    def closure(self, ids):
        """These entries and all they use, in a steady order: a build depends on them all."""
        seen, todo = [], list(ids)
        while todo:
            i = todo.pop(0)
            if i in seen or i not in self.entries:
                continue
            seen.append(i)
            todo += self.entries[i].get("uses", [])
        return sorted(seen)

    def users(self, i):
        return sorted(e["id"] for e in self.entries.values() if i in e.get("uses", []) + e.get("because", []))

    def approved(self, i):
        a = self.approvals.get(i)
        return a if a and a["text"] == digest(self.entries[i]) else None


def load_json(name):
    p = os.path.join(HERE, name)
    if not os.path.exists(p):
        return {}
    with open(p, encoding="utf-8") as f:
        return json.load(f)


def save_json(name, data):
    p = os.path.join(HERE, name)
    with open(p + ".tmp", "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, indent=1, sort_keys=True, ensure_ascii=False)
        f.write("\n")
    os.replace(p + ".tmp", p)


def digest(entry):
    """What an entry means: every field but its note and its open question."""
    keep = {k: v for k, v in entry.items() if not k.startswith("_") and k not in ("note", "open")}
    return hashlib.sha256(json.dumps(keep, sort_keys=True, ensure_ascii=False).encode("utf-8")).hexdigest()[:16]


def output_text(spec):
    """The text of an output: a whole file, or for file#name all the stretches between 'ontology:begin <name>' and 'ontology:end <name>', in their order."""
    path, _, region = spec.partition("#")
    full = os.path.join(REPO, *path.split("/"))
    if not os.path.isfile(full):
        return None
    with open(full, encoding="utf-8-sig") as f:
        text = f.read().replace("\r\n", "\n")
    if not region:
        return text
    name = re.escape(region)
    parts = re.findall(r"ontology:begin %s\b[^\n]*\n(.*?)^[^\n]*ontology:end %s\b" % (name, name), text, re.S | re.M)
    # a begin without its end, or the other way round, is no output at all
    marks = [len(re.findall(r"ontology:%s %s\b" % (w, name), text)) for w in ("begin", "end")]
    return "\n".join(parts) if parts and marks == [len(parts)] * 2 else None


def missing_tests(u):
    return [t for t in u.get("tests", []) if not os.path.isfile(os.path.join(REPO, *t.split("/")))]


def fingerprint(text):
    return hashlib.sha256(text.encode("utf-8")).hexdigest()[:16]


# ---------- checking ----------

def words(s):
    return set(re.findall(r"[a-z]{3,}", s.lower())) - {"the", "and", "that", "with", "for", "his", "are", "its", "not", "has", "was", "when", "they", "from", "than"}


def check(o):
    bad, later = list(o.problems), []
    for e in o.entries.values():
        at, kind = e["_at"] + " " + e["id"], e.get("kind")
        if kind not in KINDS:
            bad.append(at + ": kind must be one of " + ", ".join(KINDS))
            continue
        for k in e:
            if not k.startswith("_") and k not in FIELDS:
                bad.append(at + ": unknown field '" + k + "'")
        if not re.match(r"^[a-z0-9-]+\.[a-z0-9-]+$", e["id"]):
            bad.append(at + ": an id is area.name, in small letters, digits and dashes")
        if not e.get("says"):
            bad.append(at + ": says nothing")
            continue
        if len(e["says"]) > LONGEST:
            bad.append("%s: %d characters; split it or shorten it (at most %d)" % (at, len(e["says"]), LONGEST))
        for k in NEEDS.get(kind, ()):
            if k not in e:
                bad.append(at + ": a " + kind + " needs '" + k + "'")
        if kind == "rule" and re.search(r"\d", e["says"]):
            bad.append(at + ": a number in a rule; put it in a setting or a fact and use that")
        if kind == "fact" and e.get("known_from") not in KNOWN:
            bad.append(at + ": known_from must be " + ", ".join(sorted(KNOWN)))
        if kind == "setting":
            try:
                v, lo, hi = (float(e[k]) if k in e else None for k in ("value", "min", "max"))
                if v is not None and ((lo is not None and v < lo) or (hi is not None and v > hi)):
                    bad.append(at + ": its value is outside its own limits")
            except ValueError:
                bad.append(at + ": value, min and max are numbers")
        for k in ("uses", "because"):
            for i in e.get(k, []):
                if i not in o.entries:
                    bad.append(at + ": " + k + " " + i + ", which doesn't exist")
                elif k == "because" and o.entries[i].get("kind") not in ("decision", "fact"):
                    bad.append(at + ": because must name a decision or a fact, not " + i)
    # one thing in one place
    rows = [e for e in o.entries.values() if e.get("says")]
    for n, a in enumerate(rows):
        for b in rows[n + 1:]:
            x, y = words(a["says"]), words(b["says"])
            if len(x) >= 5 and len(y) >= 5 and len(x & y) >= 0.8 * len(x | y):
                bad.append("%s and %s say almost the same: keep one" % (a["id"], b["id"]))
    covered = set()
    for u in o.units.values():
        at = u["_at"] + " " + u["id"]
        for k in u:
            if not k.startswith("_") and k not in UNIT_FIELDS:
                bad.append(at + ": unknown field '" + k + "'")
        for k in ("what", "entries", "outputs", "tests", "owner"):
            if not u.get(k):
                bad.append(at + ": a unit needs '" + k + "'")
        missing = [i for i in u.get("entries", []) if i not in o.entries]
        if missing:
            bad.append(at + ": names entries that don't exist: " + ", ".join(missing))
        ids = o.closure(u.get("entries", []))
        covered.update(ids)
        b = o.built.get(u["id"])
        if not b:
            later.append(u["id"] + ": not built from its entries yet")
            continue
        now = {i: digest(o.entries[i]) for i in ids}
        for i in sorted(set(now) | set(b["entries"])):
            if now.get(i) != b["entries"].get(i):
                bad.append("%s: entry %s %s since the last build: build the unit again" % (u["id"], i, "is new" if i not in b["entries"] else "is gone" if i not in now else "changed"))
        for spec in sorted(set(u.get("outputs", [])) | set(b["outputs"])):
            text = output_text(spec)
            if text is None:
                bad.append("%s: its output %s is missing" % (u["id"], spec))
            elif spec not in b["outputs"]:
                bad.append("%s: its output %s was never built" % (u["id"], spec))
            elif fingerprint(text) != b["outputs"][spec]:
                bad.append("%s: %s was changed by hand; change the entries and build it again" % (u["id"], spec))
        for t in missing_tests(u):
            bad.append("%s: its test %s is missing" % (u["id"], t))
        for i in ids:
            if not o.approved(i):
                bad.append("%s: built from %s, whose present wording nobody approved" % (u["id"], i))
    for i in sorted(set(o.entries) - covered):
        if o.entries[i].get("kind") != "decision":
            later.append(i + ": no unit is built from it")
    p = os.path.join(HERE, "INDEX.md")
    text = index(o)
    if len(text.encode("utf-8")) > INDEX_MOST:
        bad.append("INDEX.md would be over %d bytes" % INDEX_MOST)
    if not os.path.exists(p) or open(p, encoding="utf-8").read().replace("\r\n", "\n") != text:
        bad.append("INDEX.md is out of date: run 'onto.py index'")
    return bad, later


# ---------- handing out ----------

def full(o, e):
    lines = ["%s  [%s%s]" % (e["id"], e["kind"], "" if o.approved(e["id"]) else ", NOT APPROVED"), "  " + e["says"]]
    if "value" in e:
        lines.append("  value: %s%s%s" % (e["value"], " " + e["unit"] if "unit" in e else "", " (from %s to %s)" % (e["min"], e["max"]) if "min" in e and "max" in e else ""))
    for k in ("example", "known_from", "where", "version", "uses", "because", "replaces", "faults", "note", "open"):
        if k in e:
            v = e[k]
            lines.append("  %s: %s" % ("OPEN QUESTION" if k == "open" else k.replace("_", " "), ", ".join(v) if isinstance(v, list) else v))
    return "\n".join(lines)


def pack(o, name, blind):
    u = o.units.get(name) or die("no unit " + name + "; there are: " + ", ".join(sorted(o.units)))
    ids = o.closure(u["entries"])
    order = {"decision": 0, "term": 1, "fact": 2, "setting": 3, "rule": 4}
    out = ["UNIT " + u["id"] + ": " + u["what"], ""]
    for i in sorted(ids, key=lambda i: (order[o.entries[i]["kind"]], i)):
        out += [full(o, o.entries[i]), ""]
    if not blind:
        why = sorted({b for i in ids for b in o.entries[i].get("because", [])} - set(ids))
        if why:
            out += ["BEHIND THEM"] + ["  %s: %s" % (i, o.entries[i]["says"]) for i in why] + [""]
        out += ["OUTPUTS (built, never edited by hand): " + ", ".join(u["outputs"]), "TESTS: " + ", ".join(u["tests"])]
    if u.get("references"):
        out.append("ALSO READ: " + ", ".join(u["references"]))
    text = "\n".join(out)
    if len(text) > PACK_MOST:
        text += "\n(%d characters: over %d, so this unit is too big; split it)" % (len(text), PACK_MOST)
    return text


def index(o):
    out = ["# Index", "", "Written by `onto.py index`; don't edit. An id is the bold word and a name after it; a name without a kind is a rule. If an entry and the code disagree, stop and report it: what the game does today is what the code says.", ""]
    first = lambda e: e["id"].partition(".")[0]
    for name in sorted({first(e) for e in o.entries.values()}):
        out.append("**" + name + ".** " + ", ".join(e["id"].partition(".")[2] + ("" if e.get("kind") == "rule" else " (%s)" % e.get("kind", "?")) for e in sorted(o.entries.values(), key=lambda e: e["id"]) if first(e) == name))
        out.append("")
    if o.units:
        out.append("**units:** " + ", ".join("%s (%s)" % (u, "built" if u in o.built else "not built yet") for u in sorted(o.units)))
        out.append("")
    return "\n".join(out).rstrip("\n") + "\n"


def write_index(o):
    with open(os.path.join(HERE, "INDEX.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write(index(o))


CHATS = {"battle-agent": "battle", "campaign-agents": "campaign", "lieutenant": "lieutenant", "testing": "campaign", "my-game": "battle"}


def side_of(area, entry=None):
    """Whose tab an entry stands on: its own word for it, else by its area."""
    if entry and entry.get("side"):
        return entry["side"]
    return "battle" if area.startswith("battle-") or area in ("recorder", "mods") else "lieutenant" if area in ("lieutenant", "gold", "plans") else "campaign"


def may_settle(chat, e):
    """Since Dec 25, 2026 each chat may settle rules and decisions of its own part itself, on my word. I look them over afterwards."""
    return e["_area"] in ("decisions", "game") or CHATS.get(chat) == side_of(e["_area"], e)


def pending(o):
    out = []
    for who in ("owner", "command-center"):
        rows = [e for e in o.entries.values() if KINDS.get(e.get("kind")) == who and not o.approved(e["id"])]
        if rows:
            out.append("Waits for the " + who.replace("-", " ") + " (%d):" % len(rows))
            out += ["  %s: %s" % (e["id"], e["says"]) for e in sorted(rows, key=lambda e: e["id"])]
    rows = [e for e in o.entries.values() if o.approved(e["id"]) and o.approvals[e["id"]]["by"] in CHATS]
    for chat in sorted({o.approvals[e["id"]]["by"] for e in rows}):
        out.append("Settled by %s, for the owner to look over (%d)." % (chat, sum(o.approvals[e["id"]]["by"] == chat for e in rows)))
    asks = [e for e in o.entries.values() if "open" in e]
    if asks:
        out.append("Open questions (%d):" % len(asks))
        out += ["  %s: %s" % (e["id"], e["open"]) for e in sorted(asks, key=lambda e: e["id"])]
    return "\n".join(out) or "Nothing waits."


# ---------- my page: the entries' home, where I read, change and approve them ----------

ORDER = ["id", "kind", "says", "example", "uses", "because", "value", "min", "max", "unit", "known_from", "where", "version", "replaces", "since", "faults", "open", "note"]
UNIT_ORDER = ["id", "what", "owner", "entries", "outputs", "tests", "references", "note"]


def quoted(v, in_list=False):
    """The value as it must stand in a file, in quotes only where it needs them."""
    v = " ".join(str(v).split())
    try:
        plain = scalar(v, "") == v and v[0] not in '["-?,' and not (in_list and re.search(r'[,\[\]"]', v))
    except Bad:
        plain = False
    return v if plain else json.dumps(v, ensure_ascii=False)


def written(rows, order):
    out = []
    for r in rows:
        keys = [k for k in order if r.get(k) not in (None, "", [])]
        for n, k in enumerate(keys):
            v = r[k]
            out.append(("- " if n == 0 else "  ") + k + ": " + ("[" + ", ".join(quoted(x, True) for x in v) + "]" if isinstance(v, list) else quoted(v)))
    return "\n".join(out) + "\n"


def heading(path):
    """The comment lines a file begins with."""
    out = []
    if os.path.exists(path):
        with open(path, encoding="utf-8") as f:
            for line in f:
                if not line.startswith("#"):
                    break
                out.append(line.lstrip("# ").rstrip())
    return out


def write_text(path, text):
    with open(path + ".tmp", "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    os.replace(path + ".tmp", path)


def page_docs(args):
    """The page's documents as saved from its database, one on each line: {collection: {id: document}}."""
    out = {}
    for a in args:
        kind, _, path = a.partition("=")
        if kind not in ("entries", "units", "areas", "packs") or not path:
            die("say which is which: entries=<file> units=<file> areas=<file> packs=<file>")
        with open(path, encoding="utf-8-sig") as f:
            rows = [json.loads(x) for x in f if x.strip()]
        out[kind] = {r["id"]: r["data"] for r in rows if isinstance(r.get("data"), dict)}
        if len(out[kind]) != len(rows):
            die(path + ": some documents came without their content: nothing changed")
    # a pack holds many new ones in one document; what has a document of its own counts before it
    for pack in out.pop("packs", {}).values():
        for kind in ("entries", "units", "areas"):
            out[kind] = dict(pack.get(kind, {}), **out.get(kind, {}))
    return out


def page_in(o, paths, side=None):
    """side: only that agent's entries and units; all others, and their approvals, stay as they are."""
    docs = page_docs(paths)
    ours = lambda area, e=None: not side or side_of(area, e) == side
    if not docs.get("entries"):
        die("no entries in those files: nothing changed")
    rows, said, approvals = {}, [], {}
    for i, d in docs["entries"].items():
        if d.get("remark"):
            said.append("REMARK on %s: %s" % (i, d["remark"].get("text", "")))
        if d.get("removed") or not ours(d.get("area", ""), d):
            continue
        row = dict({k: ([str(x) for x in v] if isinstance(v, list) else " ".join(str(v).split())) for k, v in d.items() if k in FIELDS and v not in (None, "", [])}, id=i)
        if not re.match(r"^[a-z0-9-]+$", d.get("area", "")):
            die(i + ": its area is no name for a file: " + repr(d.get("area")))
        rows.setdefault(d["area"], []).append((d.get("order", 10 ** 6), i, row))
        if d.get("approval"):
            approvals[i] = {k: d["approval"][k] for k in ("by", "on", "text")}
        old, a = o.entries.get(i), approvals.get(i)
        if not old:
            said.append("new: %s: %s" % (i, row["says"]))
        elif digest(old) != digest(row):
            said.append("changed: %s: %s" % (i, "; ".join("%s: %s -> %s" % (k, old.get(k, "-"), row.get(k, "-")) for k in ORDER if old.get(k) != row.get(k))))
        elif any(old.get(k) != row.get(k) for k in ("note", "open")):
            said.append("note or question changed: " + i)
        if a and a != o.approvals.get(i):
            said.append("approved by the %s: %s%s" % (a["by"].replace("-", " "), i, "" if a["text"] == digest(row) else " (an earlier wording, not this one)"))
    here = {r[1] for rs in rows.values() for r in rs}
    kept = {i for i, e in o.entries.items() if i not in here and not ours(e["_area"], docs["entries"].get(i))}
    for n, (i, e) in enumerate(o.entries.items()):
        if i in kept and e["_area"] in rows:   # a file that holds entries of several agents keeps the others'
            rows[e["_area"]].append((-10 ** 6 + n, i, {k: v for k, v in e.items() if not k.startswith("_")}))
    approvals.update({i: a for i, a in o.approvals.items() if i in kept})
    here |= kept
    said += ["removed: " + i for i in sorted(set(o.entries) - here)]
    folder = os.path.join(HERE, "entries")
    for area in sorted(set(rows) | {n[:-5] for n in os.listdir(folder) if n.endswith(".yaml")}):
        p = os.path.join(folder, area + ".yaml")
        if side and area not in rows and not any(o.entries[i]["_area"] == area for i in set(o.entries) - here):
            continue
        if area not in rows:
            os.remove(p)
            continue
        a = docs.get("areas", {}).get(area)
        head = [a["title"] + (": " + a["about"] if a.get("about") else "")] if a else heading(p) or [area.capitalize() + "."]
        write_text(p, "".join("# " + h + "\n" for h in head) + written([r[2] for r in sorted(rows[area], key=lambda r: r[:2])], ORDER))
    for i, d in sorted(docs.get("units", {}).items(), key=lambda x: x[1].get("order", 10 ** 6)):
        if side and d.get("side", "campaign") != side:
            continue
        if i not in o.units and all(d.get(k) for k in ("what", "owner", "entries", "outputs", "tests")):
            o.units[i] = dict({k: d[k] for k in UNIT_ORDER if d.get(k)}, id=i)
            said.append("new unit: " + i)
    if o.units:
        for u in o.units.values():
            d = docs.get("units", {}).get(u["id"], {})
            if side and d.get("side", side_of(o.entries[u["entries"][0]]["_area"]) if u["entries"] and u["entries"][0] in o.entries else "campaign") != side:
                continue
            now = [i for i in d.get("entries", u["entries"]) if i in here]
            if now != u["entries"]:
                said.append("unit %s: entries %s" % (u["id"], ", ".join(["+" + i for i in now if i not in u["entries"]] + ["-" + i for i in u["entries"] if i not in now]) or "in another order"))
            u["entries"] = now
        p = os.path.join(HERE, "units.yaml")
        write_text(p, "".join("# " + h + "\n" for h in heading(p)) + written(o.units.values(), UNIT_ORDER))
    save_json("approvals.json", approvals)
    write_index(Onto())
    print("\n".join(said) or "Nothing changed.")


def page_out(o, folder, everything):
    def put(kind, name, data):
        os.makedirs(os.path.join(folder, kind), exist_ok=True)
        write_text(os.path.join(folder, kind, name + ".json"), json.dumps(data, ensure_ascii=False, indent=1) + "\n")
    for n, u in enumerate(o.units.values()):
        b = o.built.get(u["id"])
        put("units", u["id"], dict({k: u[k] for k in ("what", "owner", "entries")}, order=n, **({"built": {k: b[k] for k in ("by", "on", "entries")}} if b else {})))
    put("meta", "project", {"at": datetime.date.today().isoformat(), "entries": {i: digest(e) for i, e in o.entries.items()}})
    if everything:
        areas = []
        for n, e in enumerate(o.entries.values()):
            if e["_area"] not in areas:
                areas.append(e["_area"])
            a = o.approvals.get(e["id"])
            put("entries", e["id"], dict({k: e[k] for k in ORDER if k in e and k != "id"}, area=e["_area"], order=n, **({"approval": a} if a else {})))
        for n, a in enumerate(areas):
            title, _, about = " ".join(heading(os.path.join(HERE, "entries", a + ".yaml"))).partition(": ")
            put("areas", a, dict({"title": title, "order": n}, **({"about": about} if about else {})))


def die(why):
    print(why)
    sys.exit(1)


def option(args, name):
    if name not in args:
        return None
    i = args.index(name)
    if i + 1 >= len(args):
        die(name + " needs a value")
    v = args[i + 1]
    del args[i:i + 2]
    return v


def main(argv):
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    if not argv or argv[0] in ("-h", "--help", "help"):
        print(__doc__)
        return 0
    cmd, args = argv[0], argv[1:]
    by = option(args, "--by")
    o = Onto()
    today = datetime.date.today().isoformat()
    if cmd == "check":
        bad, later = check(o)
        for x in later:
            print("  later: " + x)
        for x in bad:
            print("  FAIL: " + x)
        print("%d entries, %d units, %d built. %s" % (len(o.entries), len(o.units), len(o.built), "ALL CHECKS PASSED" if not bad else "%d FAILED" % len(bad)))
        return 1 if bad else 0
    if o.problems and cmd != "find":
        die("\n".join(o.problems))
    if cmd == "show":
        e = o.entries.get(args[0] if args else "") or die("no such entry; try 'find'")
        print(full(o, e))
        for i in e.get("uses", []) + e.get("because", []):
            print("  -> %s: %s" % (i, o.entries[i]["says"] if i in o.entries else "missing"))
        print("  used by: " + (", ".join(o.users(e["id"])) or "nothing"))
        print("  built into: " + (", ".join(sorted(u["id"] for u in o.units.values() if e["id"] in o.closure(u["entries"]))) or "nothing"))
    elif cmd == "pack":
        blind = "--blind" in args
        args = [a for a in args if a != "--blind"]
        print(pack(o, args[0] if args else "", blind))
    elif cmd == "find":
        want = words(" ".join(args)) or die("say what to look for")
        hits = sorted(((len(want & (words(e.get("says", "")) | words(e["id"].replace(".", " ").replace("-", " ")))), e["id"]) for e in o.entries.values()), key=lambda x: (-x[0], x[1]))
        print("\n".join("%s: %s" % (i, o.entries[i]["says"]) for n, i in hits[:12] if n) or "Nothing says anything about that.")
    elif cmd == "for":
        path = (args[0] if args else die("which file?")).replace("\\", "/")
        hit = [u for u in o.units.values() if any(path.endswith(s.partition("#")[0]) for s in u["outputs"])]
        print("\n".join("%s: %s\n  from: %s" % (u["id"], u["what"], ", ".join(o.closure(u["entries"]))) for u in hit) or "No unit builds that file; it is still edited by hand.")
    elif cmd == "pending":
        print(pending(o))
    elif cmd == "approve":
        if by not in ("owner", "command-center") and by not in CHATS:
            die("--by owner, command-center, " + ", ".join(CHATS))
        for i in args:
            e = o.entries.get(i) or die("no such entry: " + i)
            if "open" in e:
                die(i + " has an open question; answer it first")
            if by in CHATS and not may_settle(by, e):
                die(i + " is none of " + by + "'s entries")
            if KINDS[e["kind"]] == "owner" and by == "command-center":
                die(i + " is a " + e["kind"] + ": only the owner approves it")
            o.approvals[i] = {"by": by, "on": today, "text": digest(e)}
        save_json("approvals.json", o.approvals)
        print("approved: " + ", ".join(args))
    elif cmd == "built":
        u = o.units.get(args[0] if args else "") or die("no such unit")
        if not by:
            die("--by <who built it>")
        ids = o.closure(u["entries"])
        no = [i for i in ids if not o.approved(i)]
        if no:
            die("not approved: " + ", ".join(no))
        outs = {s: output_text(s) for s in u["outputs"]}
        gone = [s for s, t in outs.items() if t is None] + missing_tests(u)
        if gone:
            die("no such output or test: " + ", ".join(gone))
        o.built[u["id"]] = {"by": by, "on": today, "entries": {i: digest(o.entries[i]) for i in ids}, "outputs": {s: fingerprint(t) for s, t in outs.items()}}
        save_json("built.json", o.built)
        write_index(o)
        print("noted: " + u["id"] + " from %d entries" % len(ids))
    elif cmd == "index":
        write_index(o)
        print("INDEX.md written")
    elif cmd == "page-in":
        side = option(args, "--side") or ("battle" if "--battle" in args else None)
        if side not in (None, "battle", "campaign", "lieutenant"):
            die("--side battle, campaign or lieutenant")
        page_in(o, [a for a in args if a != "--battle"] or die("which files?"), side)
    elif cmd == "page-out":
        folder = next((a for a in args if a != "--all"), None) or die("into which folder?")
        page_out(o, folder, "--all" in args)
        print("written: " + folder)
    else:
        die(__doc__)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
