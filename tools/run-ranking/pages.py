"""Makes one page for each finished run, for a reader who must not know which instructions the run had (docs/RUN-RANKING.md).

    python -I pages.py --out FOLDER --key FILE --start FILE RUN [RUN ...]

The page holds the war as the record tells it: five maps, the strengths, the borders, sieges, larger battles, looted villages. The run's name, its
dates and everything its agent wrote or ordered never reach it; a page with such a word in it is not written. The runs get random names. Which name
belongs to which run stands only in the key, which must not lie in the pages' folder. Reads the runs, never writes there."""
import argparse, base64, html, json, os, re, secrets, subprocess, sys, tempfile
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import records as R

HERE = os.path.dirname(os.path.abspath(__file__))
CROP = {'x0': 520, 'x1': 1200, 'y0': 730, 'y1': 1310}   # every place the kingdom and its two neighbours held in the first 16 runs, with room around
BATTLE = 3000                                           # a battle is told from this many men on, both sides together
NAMES = {'khuzait': 'Rhun', 'empire': 'Dunland', 'empire_s': 'Mordor', 'bluecraig': 'the Goblins of Blue Craig', 'aserai': 'Harad', 'isengard': 'Isengard',
         'empire_w': 'Gondor', 'vlandia': 'Rohan', 'lindon': 'Lindon', 'battania': 'Khand', 'abanissa': 'Âbanissa', 'shaghana': 'Shaghâna', **R.THREE}
COLOURS = {'kingdom': ('#2b7bff', 'the kingdom'), 'guldur': ('#c2185b', 'Dol Guldur'), 'orcs': ('#ff8f00', 'the Orcs'),
           'far': ('#7a4b2a', 'other enemies, as on the first day'), 'other': ('#f2f2f2', 'allies and others, as on the first day')}
# what would tell the reader more than the war itself
FORBIDDEN = re.compile(r'20\d{6}|\b20\d\d\b|-C[012]\b|doctrine|facts?.only|\bfacts?\b|\bagents?\b|\bAI\b|claude|opus|\bpoke|\border(s|ed)?\b|\bplan(s|ned)?\b|lesson|\bnotes?\b|token|module|instruction|\bwatch(es)?\b|\btools?\b|\$', re.I)


def name(realm): return NAMES.get(realm) or ('a clan without a realm' if str(realm).startswith('clan_') else 'another realm')
def short(n): return {'Misty Mountain Orcs': 'the Orcs', 'Goblins of Blue Craig': 'the Goblins of Blue Craig'}.get(n, n)   # the reports' own names, as the rest of the page has them
def big(n): return f'{round(n):,}'
def cap(s): return s[:1].upper() + s[1:]


def holder(realm):
    if realm in R.THREE: return {R.KINGDOM: 'kingdom', R.GULDUR: 'guldur', R.ORCS: 'orcs'}[realm]
    return 'far' if NAMES.get(realm, realm).replace('the ', '') in R.FAR else 'other'


def table(head, rows): return '\n'.join(['| ' + ' | '.join(head) + ' |', '|' + '---|' * len(head)] + ['| ' + ' | '.join(str(c) for c in r) + ' |' for r in rows])


near = R.near


def marks(rec):
    rows = []
    def row(what, f): rows.append([what] + [f(m) for m in R.MARKS])
    line = lambda m, r: rec['days'][near(rec, m)][r]
    for r, n in R.THREE.items():
        row(f'**{cap(n)}**: strength in the field', lambda m: big(line(m, r)['strength']))
        row(f'{n}: men in garrisons', lambda m: big(line(m, r)['garrisons']))
        row(f'{n}: towns / castles / villages', lambda m: '{towns} / {castles} / {villages}'.format(**line(m, r)))
        row(f'{n}: lords in the field / held by enemies', lambda m: '{} / {}'.format(line(m, r)['lords'], line(m, r)['lords_captive']))
    for n in R.FAR: row(f'**{n}**: strength in the field', lambda m: big(rec['borders'][m]['strength'][n]) if n in rec['borders'][m]['strength'] else 'fallen apart as a realm')
    row('**The kingdom\'s castles and towns** that face an enemy', lambda m: len(rec['borders'][m]['facing']))
    row('the kingdom\'s castles and towns that are safe', lambda m: len(rec['borders'][m]['safe']))
    row('enemies at the border, with how many of their castles and towns lie near', lambda m: '; '.join(f'{short(a)} {b}' for a, b in sorted(rec['borders'][m]['near'].items())) or 'none')
    return table([''] + [f'Day {m}' for m in R.MARKS], rows)


def course(rec):
    rows = []
    for a in range(1, 200, 10): rows.append([f'{a} to {a + 9}'] + [big(R.mean(rec, r, a, a + 9)) for r in R.THREE])
    return table(['Days', *[cap(n) for n in R.THREE.values()]], rows)


def fronts(rec, places):
    b = rec['borders'][200]; by = {}
    for i, who in b['facing'].items(): by.setdefault(' and '.join(sorted(short(w) for w in who)), []).append(places[i]['name'])
    out = [f'- Facing {w}: {", ".join(sorted(n))}.' for w, n in sorted(by.items())]
    return '\n'.join(out + ['- Safe: ' + (', '.join(sorted(places[i]['name'] for i in b['safe'])) or 'none') + '.'])


def sieges(rec):
    """Each siege by or against the kingdom in one line, and each place that changed hands without one."""
    ev, out, used = rec['events'], [], set()
    taken = [e for e in ev if e['w'] == 'holding' and e['kind'] in ('town', 'castle') and R.KINGDOM in (e['from'], e['to'])]
    ends = [e for e in ev if e['w'] == 'siege ended']
    def close(place, h):
        e = next((x for x in ends if x['place'] == place and x['h'] >= h and id(x) not in used), None); t = next((x for x in taken if x['place'] == place and x['h'] >= h and id(x) not in used), None)
        if t and (not e or t['h'] <= e['h'] + 1):
            used.add(id(t))
            if e and abs(e['h'] - t['h']) <= 1: used.add(id(e))
            return t['day'], t
        if e: used.add(id(e)); return e['day'], None
        return None, None
    for b in [e for e in ev if e['w'] == 'siege began' and R.KINGDOM in (e['by'], e['of'])]:
        day, t = close(b['place'], b['h']); who = 'the kingdom besieges' if b['by'] == R.KINGDOM else f'{name(b["by"])} besieges'
        end = 'still going on at the end' if day is None else f'taken on day {day}' + (f' by {name(t["to"])}' if t['to'] != b['by'] else '') if t else f'ended on day {day} without success'
        out.append((b['h'], f'- Day {b["day"]}: {who} {b["place"]} ({b["kind"]} of {name(b["of"])}); {end}.'))
    for t in taken:
        if id(t) not in used: out.append((t['h'], f'- Day {t["day"]}: {name(t["to"])} takes {t["place"]} ({t["kind"]}) from {name(t["from"])}.'))
    days = sorted(rec['days'])
    for a, b in zip(days, days[1:]):   # a clan that changes sides takes its places along; the record has no line for them
        ch = sum((e['to'] == R.KINGDOM) - (e['from'] == R.KINGDOM) for e in taken if a < e['day'] <= b); d = R.forts(rec['days'][b][R.KINGDOM]) - R.forts(rec['days'][a][R.KINGDOM]) - ch
        ms = [e for e in ev if e['w'] == 'clan moved' and a < e['day'] <= b and R.KINGDOM in (e.get('from'), e.get('to'))]
        for e in ms:
            joins = e.get('to') == R.KINGDOM
            if d and (d > 0) == joins:
                n = f'{abs(d)} ' + ('castle or town' if abs(d) == 1 else 'castles and towns'); other = e.get('from') if joins else e.get('to')
                what = (f'comes over to the kingdom from {name(other)}' if other else 'joins the kingdom') if joins else (f'leaves the kingdom for {name(other)}' if other else 'leaves the kingdom')
                out.append((e['h'], f'- Day {e["day"]}: a clan {what} and {"brings" if joins else "takes"} {n} along.')); d = 0
    return '\n'.join(l for _, l in sorted(out, key=lambda x: x[0])) or '- none'


def battles(rec):
    out = []
    for e in rec['events']:
        if e['w'] != 'battle': continue
        a, d = e['attacker'], e['defender']
        if R.KINGDOM not in (a['realm'], d['realm']) or a['men'] + d['men'] < BATTLE: continue
        us, foe = (a, d) if a['realm'] == R.KINGDOM else (d, a)
        if not foe.get('lords') and foe['realm'] not in NAMES: continue   # looters and other bands are no part of the war
        won = (e['winner'] == 'attacker') == (us is a)
        kind = {'field': 'in the field', 'siege outside': 'before besieged walls', 'sally': 'a sally from besieged walls', 'storm': 'a storm on walls', 'raid': 'at a village'}.get(e['kind'], e['kind'])
        out.append(f'- Day {e["day"]}, {kind}: the kingdom {"attacks" if us is a else "is attacked"} and {"wins" if won else "loses"}. {big(us["men"])} men against {big(foe["men"])} of {name(foe["realm"])}; {big(us["lost"])} and {big(foe["lost"])} fall.')
    return '\n'.join(out) or '- none'


def looted(rec):
    rows = []
    for a, b in zip(R.MARKS, R.MARKS[1:]):
        v = [e for e in rec['events'] if e['w'] == 'village looted' and a < e['day'] <= b]
        rows.append([f'{a + 1} to {b}', sum(e['of'] == R.KINGDOM for e in v), sum(e['by'] == R.KINGDOM for e in v)])
    return table(['Days', "The kingdom's villages looted", 'Villages looted by the kingdom'], rows)


def page(rec, places, code):
    return f"""# War {code}

## The five days

![The map on day 0](map-000.png)
![The map on day 50](map-050.png)
![The map on day 100](map-100.png)
![The map on day 150](map-150.png)
![The map on day 200](map-200.png)

{marks(rec)}

## Who faces whom on day 200

{fronts(rec, places)}

## Strength in the field, averages of ten days

{course(rec)}

## Sieges and places that changed hands

{sieges(rec)}

## Battles of {BATTLE:,} men and more

{battles(rec)}

## Villages looted

{looted(rec)}
"""


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'w', encoding='utf-8', newline='\n') as f: f.write(text)


def picture(path):
    with open(path, 'rb') as f: return base64.b64encode(f.read()).decode()


def leaks(text): return sorted({m.group(0) for m in FORBIDDEN.finditer(text)})


def to_html(md, pictures):
    out, rows, points = [], [], []
    def flush():
        if rows:
            cells = [[c.strip() for c in r.strip('|').split('|')] for r in rows if not re.fullmatch(r'[|\- ]+', r)]
            out.append('<div class="t"><table>' + ''.join('<tr>' + ''.join(f'<{"th" if i == 0 or j == 0 else "td"}>{ink(c)}</{"th" if i == 0 or j == 0 else "td"}>' for j, c in enumerate(r)) + '</tr>' for i, r in enumerate(cells)) + '</table></div>')
        if points: out.append('<ul>' + ''.join(f'<li>{ink(p)}</li>' for p in points) + '</ul>')
        rows.clear(); points.clear()
    ink = lambda s: re.sub(r'\*\*(.+?)\*\*', r'<b>\1</b>', html.escape(s))
    for l in md.splitlines():
        if l.startswith('|'): rows.append(l); continue
        if l.startswith('- '): points.append(l[2:]); continue
        flush(); m = re.match(r'!\[(.+)\]\((.+)\)', l)
        if m: out.append(f'<img alt="{html.escape(m[1])}" src="data:image/png;base64,{picture(pictures[m[2]])}">')
        elif l.startswith('#'): n = len(l) - len(l.lstrip('#')); out.append(f'<h{n}>{ink(l.lstrip("# "))}</h{n}>')
        elif l.strip(): out.append(f'<p>{ink(l)}</p>')
    flush()
    return ('<!DOCTYPE html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>' + html.escape(md.splitlines()[0].lstrip('# ')) + '</title><style>body{font:16px/1.5 Segoe UI,sans-serif;max-width:1100px;margin:24px auto;padding:0 16px;color:#111;background:#fff}'
            'img{width:100%;border:1px solid #999;margin:8px 0}.t{overflow-x:auto}table{border-collapse:collapse}td,th{border:1px solid #bbb;padding:4px 9px;text-align:left}</style>' + ''.join(out) + '</html>')


def codes(key, runs):
    """Random names, kept for runs that have one. Nothing about a run can be read from its name or from the order."""
    left = [a + b for a in 'BDFGKLMNPRSTVZ' for b in 'AEIOU' if a + b not in key.values()]
    for r in runs:
        if r not in key: key[r] = left.pop(secrets.randbelow(len(left)))
    return key


def main():
    a = argparse.ArgumentParser(); a.add_argument('runs', nargs='+'); a.add_argument('--out', required=True); a.add_argument('--key', required=True); a.add_argument('--start', required=True)
    a.add_argument('--root', default=R.RUNS); a.add_argument('--map', default=os.path.join(os.path.dirname(R.RUNS), 'map', 'b8dc7db0')); a = a.parse_args()
    out, kf = os.path.abspath(a.out), os.path.abspath(a.key)
    if os.path.commonpath([out, os.path.dirname(kf)]) == out: sys.exit("The key must not lie in the pages' folder.")
    places = {p['id']: p for p in R.load(os.path.join(a.map, 'places.json'))}; meta = R.load(os.path.join(a.map, 'meta.json')); start = R.load(a.start)
    key = codes(R.load(kf) if os.path.exists(kf) else {}, a.runs); made, maps = [], []
    for run in a.runs:
        rec = R.read(run, a.root); lack = [m for m in R.MARKS if m not in rec['borders']]
        if lack: sys.exit(f'{run} is not finished, or its record has no report near day {lack}.')
        try: end = R.last(rec)
        except ValueError as e: sys.exit(str(e))
        if end < 200: print(f"{run}: day 200 has no line of its own, day {end}'s stands in for it")
        own = R.owners(rec, start); folder = os.path.join(out, key[run]); text = page(rec, places, key[run]); bad = leaks(text)
        if bad: sys.exit(f'{run}: nothing written, these words would give too much away: {", ".join(bad)}')
        for m in R.MARKS:
            off = {n: (R.count(own[m], r), R.forts(rec['days'][near(rec, m)][r])) for r, n in R.THREE.items() if R.count(own[m], r) != R.forts(rec['days'][near(rec, m)][r])}
            if off: print(f'{run}, day {m}: the map and the day\'s line differ (map, line): {off}')
            maps.append({'title': f'War {key[run]}, day {m}', 'out': os.path.join(folder, f'map-{m:03d}.png'), 'places': [
                {'x': p['x'], 'y': p['y'], 'kind': p['kind'], 'name': p['name'], 'who': holder(own[m].get(i, 'other'))} for i, p in places.items()
                if p['kind'] in ('town', 'castle') and CROP['x0'] <= p['x'] <= CROP['x1'] and CROP['y0'] <= p['y'] <= CROP['y1']]})
        made.append((folder, text))
    for folder, _ in made: os.makedirs(folder)   # a page is never written over: the reader may have read it
    write(kf, json.dumps(key, indent=1))
    with tempfile.TemporaryDirectory() as t:
        f = os.path.join(t, 'maps.json'); write(f, json.dumps({'picture': os.path.join(a.map, 'picture-v1.png'), 'west': meta['min_x'], 'north': meta['max_y'], 'scale': 2.2, 'crop': CROP, 'maps': maps,
                                                     'colours': {k: {'colour': c, 'name': n} for k, (c, n) in COLOURS.items()}}))
        subprocess.run(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', os.path.join(HERE, 'draw-map.ps1'), '-List', f], check=True)
    for folder, text in made:
        write(os.path.join(folder, 'page.md'), text)
        write(os.path.join(folder, 'page.html'), to_html(text, {f'map-{m:03d}.png': os.path.join(folder, f'map-{m:03d}.png') for m in R.MARKS}))
    print(f'{len(made)} pages in {out}; the key is {kf}')


if __name__ == '__main__': main()
