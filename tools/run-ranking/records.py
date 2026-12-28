"""What a finished run's own record says about the war: the days, the main events, the borders. Only reads (docs/RUN-RANKING.md)."""
import collections, json, os, re, zipfile

RUNS = os.path.join(os.environ.get('LOCALAPPDATA', ''), 'BannerlordAgents', 'runs')
KINGDOM, GULDUR, ORCS = 'new_kingdom', 'dolguldur', 'mistymountainorcs'
THREE = {KINGDOM: 'the kingdom', GULDUR: 'Dol Guldur', ORCS: 'the Orcs'}
FAR = ['Rhun', 'Dunland', 'Mordor', 'Goblins of Blue Craig', 'Harad', 'Isengard']   # enemies from the first day on, like the two neighbours
KEEP = ('battle', 'siege began', 'siege ended', 'holding', 'village looted', 'clan moved')
MARKS = (0, 50, 100, 150, 200)


def load(path):
    with open(path, encoding='utf-8') as f: return json.load(f)


def lines(path):
    with open(path, encoding='utf-8') as f:
        for l in f:
            if l.strip(): yield l


def read(run, root=RUNS):
    """days: {day: {realm: its line}}; events: the main ones in order, hours played again after a restart only once; borders: at each mark."""
    folder = os.path.join(root, run); info = load(os.path.join(folder, 'run.json'))
    days = {}
    for l in lines(os.path.join(folder, 'days.jsonl')):
        d = json.loads(l)
        if d.get('type') == 'day': days[d['day']] = {r['realm']: r for r in d['realms']}   # a day played again: the later line counts
    events = []
    for l in lines(os.path.join(folder, 'events.jsonl')):
        if '"k":"run"' not in l: continue
        e = json.loads(l)
        if e['w'] in KEEP: events.append(dict(e['d'], w=e['w'], h=e.get('h') or 0, t=e['t'][:19]))
    for s in info.get('segments', [])[1:]:   # the game was loaded again: what came after the save was played a second time
        at = s['wall_from'].replace(' ', 'T'); events = [e for e in events if e['t'] >= at or e['h'] <= s['from']]
    return {'run': run, 'finished': info.get('status') == 'finished', 'days': days, 'events': events, 'borders': borders(folder, run, info['h0'])}


def borders(folder, run, h0):
    best = {}
    with zipfile.ZipFile(os.path.join(folder, 'bundle.zip')) as z, z.open('campaign/pokes_new_kingdom.jsonl') as f:
        for l in f:
            head = l[:900]; hours = re.search(rb'"hours":\s*([0-9.]+)', head); whose = re.search(rb'"run":\s*"([^"]+)"', head)
            if not hours or not whose or whose.group(1).decode() != run: continue
            day = (float(hours.group(1)) - h0) / 24
            for m in MARKS:
                if abs(day - m) < 6 and (m not in best or abs(day - m) <= abs(best[m][0] - m)): best[m] = (day, l)
    return {m: border(json.loads(l)['view']) for m, (_, l) in best.items()}


def border(view):
    """From the report's own lines: every enemy's true strength, which of the kingdom's castles and towns face an enemy, and which face none."""
    ls = view['borders']; out = {'strength': {}, 'facing': {}, 'safe': [], 'near': {}}
    for name, n in re.findall(r'([A-Z][A-Za-z ]+?) ([\d,]+)(?=[,.])', ls[0].split('in all: ')[1]): out['strength'][name.strip()] = int(n.replace(',', ''))
    for l in ls[1:]:
        if '(enemy;' in l and 'it borders you' in l:
            who = l.split(' (enemy')[0]; out['near'][who] = int(re.search(r'borders you: (\d+)', l).group(1))
            for i in re.findall(r'\[(\w+)\]', l.split('facing it:')[1].split('. Of its')[0].split('. None')[0]): out['facing'].setdefault(i, []).append(who)
        if 'no enemy castle or town within' in l: out['safe'] = re.findall(r'\[(\w+)\]', l)
    out['held'] = [h['id'] for h in view['holdings'] if h['faction'] == KINGDOM and h['kind'] in ('town', 'castle')]
    return out


def owners(rec, start):
    """{mark: {place: realm}} for every castle and town. start: who held what on the first day. Changes among the far realms aren't recorded."""
    now, changes = dict(start), []
    moves = [e for e in rec['events'] if e['w'] == 'clan moved']
    for e in rec['events']:
        if e['w'] != 'holding' or e['kind'] not in ('town', 'castle'): continue
        had = now.get(e['id'])
        if had != e['from']:   # its clan had gone over to another realm and taken it along
            m = [x for x in moves if x['h'] <= e['h'] and x.get('from') == had]; m = [x for x in m if x.get('to') == e['from']] or m
            changes.append((m[-1]['h'] if m else e['h'], m[-1]['day'] if m else e['day'], e['id'], had, e['from']))
        changes.append((e['h'], e['day'], e['id'], e['from'], e['to'])); now[e['id']] = e['to']
    changes.sort(key=lambda c: c[0]); out, now, k = {}, dict(start), 0
    for m in MARKS:
        while k < len(changes) and changes[k][1] <= m: now[changes[k][2]] = changes[k][4]; k += 1
        o = dict(now); b = rec['borders'].get(m)
        if b:   # the kingdom's own list at that hour is certain
            for i in [i for i, r in o.items() if r == KINGDOM and i not in b['held']]: o[i] = 'other'
            for i in b['held']: o[i] = KINGDOM
        out[m] = o
    return out


def count(own, realm): return sum(r == realm for r in own.values())


def forts(line): return line['towns'] + line['castles']


def near(rec, m): return min(rec['days'], key=lambda d: (abs(d - m), d))


def last(rec):
    """The run's last day with a line. Only day 200's own line may be missing: a restart in the run's last hour loses it (doctrine run 10)."""
    d = near(rec, 200)
    if not rec['finished'] or d < 199: raise ValueError(f"{rec['run']} is not finished, or more than its last day's line is missing (last line: day {d}).")
    return d


def had(rec, a, b):
    """Which days an average over a to b rests on, in words."""
    v = [d for d in range(a, b + 1) if d in rec['days']]; gone = [d for d in range(v[0], v[-1]) if d not in v]
    return f'{v[0]} to {v[-1]}' + (' without ' + ', '.join(map(str, gone)) if gone else '')


def mean(rec, realm, a, b):
    v = [rec['days'][d][realm]['strength'] for d in range(a, b + 1) if d in rec['days']]
    return sum(v) / len(v)
