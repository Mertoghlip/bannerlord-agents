"""python -I tests/run-ranking/test_run_ranking.py: the pages for the reader and the measures, on a small made-up war."""
import contextlib, io, json, os, re, sys, tempfile, unittest, zipfile
TOOLS = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'tools', 'run-ranking'); sys.path.insert(0, os.path.abspath(TOOLS))
import measures, pages, records as R

K, G, O = R.KINGDOM, R.GULDUR, R.ORCS
RUN = '20260101-0000-C2'
PLACES = {i: {'id': i, 'name': n, 'kind': k, 'x': 600 + 20 * j, 'y': 1000} for j, (i, n, k) in enumerate([('a', 'Alder', 'town'), ('b', 'Birch', 'castle'), ('c', 'Cedar', 'castle'), ('d', 'Dogwood', 'town'), ('e', 'Elm', 'castle'), ('f', 'Fir', 'castle')])}
START = {'a': K, 'b': K, 'c': G, 'd': G, 'e': O, 'f': 'Rhun'}


def line(realm, strength, forts, **more): return dict({'realm': realm, 'strength': strength, 'towns': 1, 'castles': forts - 1, 'villages': forts * 3, 'garrisons': 100, 'lords': 5, 'lords_captive': 1}, **more)


def view(held, facing, day):
    ls = ['Your lords in the field: strength 1,000. Your enemies\' in all: Dol Guldur 2,000, Rhun 48,000, Misty Mountain Orcs 500.',
          'Dol Guldur (enemy; 9 lords, strength 2,000): it borders you: 2 castles and towns of its lie within two days\' march of yours, the nearest Cedar, about 1.1 days from your Birch. Your castles and towns facing it: ' + ', '.join(f'{PLACES[i]["name"]} [{i}]' for i in facing) + '. Of its strength, seen near your lands: 398 in view now.',
          'Rhun (enemy; 9 lords, strength 48,000): it does not border you: its nearest castle or town, Fir, is about 5.1 days from your Alder.',
          'Your castles and towns with no enemy castle or town within two days\' march (your heartland): ' + ', '.join(f'{PLACES[i]["name"]} [{i}]' for i in held if i not in facing) + '.']
    return {'borders': ls, 'holdings': [{'id': i, 'kind': PLACES[i]['kind'], 'faction': K} for i in held]}


def war(root, strength=lambda day: 1000, lost=(43,), status='finished'):
    """The kingdom takes Cedar on day 60, loses it with a clan to Dol Guldur on day 120, and beats off a siege of Birch. Hours 2400 to 2500 are played twice."""
    f = os.path.join(root, RUN); os.makedirs(f); held = lambda d: ['a', 'b', 'c'] if 60 <= d < 120 else ['a', 'b']
    with open(os.path.join(f, 'days.jsonl'), 'w', encoding='utf-8') as h:
        for d in range(201):
            if d in lost: continue   # a line lost at a restart
            n = len(held(d)); h.write(json.dumps({'type': 'day', 'day': d, 'realms': [line(K, strength(d), n), line(G, 2000, 4 - n), line(O, 500, 1)]}) + '\n')
    ev = lambda w, hour, t, **d: json.dumps({'t': f'2026-01-01T{t}', 'h': hour, 'k': 'run', 'w': w, 'd': dict(d, run=RUN, day=int(hour // 24) + 1)}, separators=(',', ':')) + '\n'   # as the recorder writes it
    side = lambda realm, men, lost, lords=1: {'realm': realm, 'leader': 'X', 'by': 'agent', 'men': men, 'lost': lost, 'lords': lords}
    with open(os.path.join(f, 'events.jsonl'), 'w', encoding='utf-8') as h:
        h.write(json.dumps({'t': '2026-01-01T00:00:00', 'k': 'order', 'w': 'started', 'd': {'why': 'my doctrine says so'}}) + '\n')
        h.write(ev('siege began', 1200, '01:00:00', place='Cedar', kind='castle', by=K, of=G)); h.write(ev('siege ended', 1430, '01:10:00', place='Cedar', kind='castle', by=K, of=G))
        h.write(ev('holding', 1430, '01:10:00', place='Cedar', id='c', kind='castle', **{'from': G, 'to': K, 'how': 'BySiege'}))
        h.write(ev('battle', 1440, '01:20:00', kind='field', winner='defender', attacker=side(G, 2500, 2500), defender=side(K, 1500, 300)))
        h.write(ev('battle', 1441, '01:20:01', kind='field', winner='defender', attacker=side(G, 100, 100), defender=side(K, 1500, 3)))
        h.write(ev('battle', 1442, '01:20:02', kind='field', winner='attacker', attacker=side(K, 3500, 1), defender=side('looters', 200, 200, 0)))
        h.write(ev('village looted', 2450, '02:00:00', place='Alder Ford', of=K, by=G))    # these hours are lost ...
        h.write(ev('village looted', 2460, '03:00:00', place='Alder Ford', of=K, by=G))    # ... and played again
        h.write(ev('clan moved', 2860, '03:30:00', clan='Y', **{'from': K, 'to': G}))
        h.write(ev('siege began', 4000, '04:00:00', place='Birch', kind='castle', by=G, of=K)); h.write(ev('siege ended', 4100, '04:10:00', place='Birch', kind='castle', by=G, of=K))
    json.dump({'h0': 0, 'status': status, 'segments': [{'from': 0, 'wall_from': '2026-01-01 00:00:00'}, {'from': 2400, 'wall_from': '2026-01-01 02:30:00'}]}, open(os.path.join(f, 'run.json'), 'w'))
    with zipfile.ZipFile(os.path.join(f, 'bundle.zip'), 'w') as z:
        poke = lambda day, run=RUN, v=None: json.dumps({'type': 'poke', 'hours': day * 24.0, 'run': run, 'view': v or view(held(day), ['b'] + (['c'] if len(held(day)) > 2 else []), day)})
        z.writestr('campaign/pokes_new_kingdom.jsonl', '\n'.join([poke(d) for d in (0, 50.2, 100, 150, 199.5)] + [poke(200, 'another', view(['a'], [], 200))]))
    return R.read(RUN, root)


class Case(unittest.TestCase):
    def setUp(self):
        t = tempfile.TemporaryDirectory(); self.addCleanup(t.cleanup); self.root = t.name


class Records(Case):
    def test_hours_played_twice_count_once(self): self.assertEqual([e['h'] for e in war(self.root)['events'] if e['w'] == 'village looted'], [2460])
    def test_only_reports_of_this_run(self): self.assertEqual(war(self.root)['borders'][200]['held'], ['a', 'b'])
    def test_owners(self):
        o = R.owners(war(self.root), START)
        self.assertEqual([o[m]['c'] for m in R.MARKS], [G, G, K, 'other', 'other'])   # gone with a clan: the record has no line of where to
        self.assertEqual(o[200]['f'], 'Rhun')
    def test_a_place_taken_along_shows_later(self):
        rec = war(self.root); rec['events'].append({'w': 'holding', 'h': 4700, 'day': 196, 'id': 'c', 'kind': 'castle', 'from': G, 'to': O})
        self.assertEqual([R.owners(rec, START)[m]['c'] for m in R.MARKS], [G, G, K, G, O])


class Measures(Case):
    def test_all(self):
        m = measures.measure(war(self.root, lambda d: 9000 if d > 190 else 1 if d == 200 else 2000))
        self.assertEqual((m['strength'], m['change'], m['course']), (9000, 7000, 'rising')); self.assertEqual(m['days_without_a_line'], [43])
        self.assertEqual((m['facing'], m['safe'], m['border'], m['kept'], m['new']), (1, 1, 1, 2, 0)); self.assertEqual((m['sieges_ours'], m['sieges_on_us'], m['lost_late']), (0, 1, 0))
        self.assertEqual((m['enemies'], m['neighbours'], m['neighbours_forts']), (50500, 2500, 3))
    def test_one_bad_day_counts_little(self):
        m = measures.measure(war(self.root, lambda d: 1000 if d == 200 else 6000)); self.assertEqual((m['strength'], m['strength_last_day'], m['course']), (5500, 1000, 'level'))

    def test_the_last_day_lost_at_a_restart(self):
        m = measures.measure(war(self.root, lambda d: 9000 if d > 190 else 2000, (143, 195, 200)))
        self.assertEqual((m['strength'], m['strength_last_day'], m['change'], m['neighbours_forts'], m['last_day_told'], m['days_without_a_line']), (9000, 9000, 7000, 3, 199, [143, 195, 200]))
        self.assertEqual((m['strength_over_days'], m['change_against_days']), ('191 to 199 without 195', '141 to 150 without 143'))
    def test_the_days_are_told(self): m = measures.measure(war(self.root)); self.assertEqual((m['last_day_told'], m['strength_over_days'], m['change_against_days']), (200, '191 to 200', '141 to 150'))
    def test_a_day_fifty_before_the_end_lost(self): self.assertEqual(measures.measure(war(self.root, lost=(150,)))['change_forts'], 0)
    def test_only_the_last_line_may_be_missing(self):
        for lost, status in (((199, 200), 'finished'), ((200,), 'running'), ((), 'running')):
            with tempfile.TemporaryDirectory() as t, self.assertRaises(ValueError): measures.measure(war(t, lost=lost, status=status))


class Pages(Case):
    def text(self): return pages.page(war(self.root), PLACES, 'BA')
    def test_what_it_tells(self):
        t = self.text()
        for want in ('Day 51: the kingdom besieges Cedar (castle of Dol Guldur); taken on day 60.', 'a clan leaves the kingdom for Dol Guldur and takes 1 castle or town along.', 'Dol Guldur besieges Birch (castle of the kingdom); ended on day 171 without success.',
                     'the kingdom is attacked and wins. 1,500 men against 2,500 of Dol Guldur; 300 and 2,500 fall.', '- Facing Dol Guldur: Birch.', '- Safe: Alder.', '| 101 to 150 | 1 | 0 |'): self.assertIn(want, t)
        self.assertNotIn('against 100 of', t); self.assertNotIn('against 200 of', t); self.assertNotIn('Misty Mountain', t)
    def test_nothing_of_the_run_on_it(self):
        t = self.text(); self.assertEqual(pages.leaks(t), [])
        for bad in (RUN, 'agent', 'by the agent', 'doctrine', 'facts-only', 'the plan', 'an order', 'poke', '2026', 'Claude'): self.assertTrue(pages.leaks(t + bad + '\n'), bad)
    def test_the_real_instructions_name_no_kinds(self):
        t = open(os.path.join(TOOLS, 'reader.md'), encoding='utf-8').read(); self.assertFalse(re.search(r'doctrine|facts|agent|model|instructions had|ruler', t, re.I))
        self.assertEqual(re.findall(r'^(\d)\. ', t, re.M), list('12345678')); self.assertEqual(len(re.findall(r'^   1: .+ 3: .+ 5: .+$', t, re.M)), 8)
    def test_names(self):
        key = pages.codes({}, [str(i) for i in range(20)]); self.assertEqual(len(set(key.values())), 20); old = dict(key); self.assertEqual({k: v for k, v in pages.codes(key, ['3', 'new']).items() if k != 'new'}, old)
    def run_main(self, *more):
        m = os.path.join(self.root, 'map'); os.makedirs(m, exist_ok=True); json.dump(list(PLACES.values()), open(os.path.join(m, 'places.json'), 'w')); json.dump({'min_x': 500, 'max_y': 1400}, open(os.path.join(m, 'meta.json'), 'w'))
        s = os.path.join(self.root, 'start.json'); json.dump(START, open(s, 'w')); was = sys.argv, pages.subprocess.run; seen = []
        pages.subprocess.run = lambda c, check: seen.extend(json.load(open(c[-1], encoding='utf-8'))['maps']) or [open(x['out'], 'wb').write(b'png') for x in seen]
        sys.argv = ['pages.py', RUN, '--root', self.root, '--map', m, '--start', s, *more]
        try:
            with contextlib.redirect_stdout(io.StringIO()): pages.main()
        finally: sys.argv, pages.subprocess.run = was
        return seen
    def test_whole(self):
        war(self.root); out, kf = os.path.join(self.root, 'pages'), os.path.join(self.root, 'key', 'key.json'); maps = self.run_main('--out', out, '--key', kf); code = json.load(open(kf))[RUN]
        self.assertEqual(sorted(os.listdir(os.path.join(out, code))), ['map-000.png', 'map-050.png', 'map-100.png', 'map-150.png', 'map-200.png', 'page.html', 'page.md'])
        self.assertEqual([p['who'] for p in maps[2]['places']], ['kingdom', 'kingdom', 'kingdom', 'guldur', 'orcs', 'far']); self.assertEqual(os.listdir(out), [code])
        for n in ('page.md', 'page.html'): self.assertNotIn(RUN, open(os.path.join(out, code, n), encoding='utf-8').read())
    def test_a_run_without_its_last_line_gets_its_page(self): war(self.root, lost=(200,)); self.assertEqual(len(self.run_main('--out', os.path.join(self.root, 'pages'), '--key', os.path.join(self.root, 'key', 'key.json'))), 5)
    def test_a_run_that_is_not_over_gets_none(self):
        war(self.root, status='running')
        with self.assertRaises(SystemExit): self.run_main('--out', os.path.join(self.root, 'pages'), '--key', os.path.join(self.root, 'key', 'key.json'))
    def test_the_key_stays_apart(self):
        war(self.root); out = os.path.join(self.root, 'pages')
        for kf in (os.path.join(out, 'key.json'), os.path.join(out, 'deeper', 'key.json')):
            with self.assertRaises(SystemExit): self.run_main('--out', out, '--key', kf)
        self.assertFalse(os.path.exists(out))


if __name__ == '__main__': unittest.main(warnings='ignore')
