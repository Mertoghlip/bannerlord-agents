"""The measures of finished runs side by side, without a total (docs/RUN-RANKING.md). Only reads.

    python -I measures.py [--json] RUN [RUN ...]"""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import records as R

LAST, STRETCH, LEVEL = 10, 50, 4000   # series.result-days, series.course-days, series.level-strength


def measure(rec):
    d, b, K = rec['days'], rec['borders'], R.KINGDOM
    last, before = R.last(rec), R.near(rec, 200 - STRETCH); end, start = d[last], d[0]; two = (R.GULDUR, R.ORCS)
    avg = lambda realms, day: sum(R.mean(rec, r, day - LAST + 1, day) for r in realms)
    land = lambda realms, day: sum(R.forts(d[day][r]) for r in realms)
    late = [e for e in rec['events'] if e['day'] > 200 - STRETCH]; change = avg([K], 200) - avg([K], 200 - STRETCH)
    return {'run': rec['run'],
            'strength': round(avg([K], 200)), 'strength_last_day': end[K]['strength'], 'towns': end[K]['towns'], 'castles': end[K]['castles'], 'villages': end[K]['villages'],
            'neighbours': round(avg(two, 200)), 'neighbours_start': sum(start[r]['strength'] for r in two), 'neighbours_forts': land(two, last), 'neighbours_forts_start': land(two, 0),
            'enemies': sum(b[200]['strength'].values()), 'enemies_start': sum(b[0]['strength'].values()), 'enemies_gone': sorted(set(b[0]['strength']) - set(b[200]['strength'])),
            'change': round(change), 'course': 'level' if abs(change) < LEVEL else 'rising' if change > 0 else 'falling',
            'change_forts': land([K], last) - land([K], before), 'change_villages': end[K]['villages'] - d[before][K]['villages'],
            'change_neighbours': round(avg(two, 200) - avg(two, 200 - STRETCH)), 'change_neighbours_forts': land(two, last) - land(two, before),
            'facing': len(b[200]['facing']), 'safe': len(b[200]['safe']), 'border': len(b[200]['near']),
            'kept': len(set(b[0]['held']) & set(b[200]['held'])), 'new': len(set(b[200]['held']) - set(b[0]['held'])),
            'sieges_ours': sum(e['w'] == 'siege began' and e['by'] == K for e in late), 'sieges_on_us': sum(e['w'] == 'siege began' and e['of'] == K for e in late),
            'lost_late': sum(e['w'] == 'holding' and e['kind'] in ('town', 'castle') and e['from'] == K for e in late),
            'last_day_told': last, 'strength_over_days': R.had(rec, 200 - LAST + 1, 200), 'change_against_days': R.had(rec, 200 - STRETCH - LAST + 1, 200 - STRETCH),
            'days_without_a_line': sorted(set(range(201)) - set(d))}


def main():
    try: rows = [measure(R.read(r)) for r in sys.argv[1:] if not r.startswith('--')]
    except ValueError as e: sys.exit(str(e))
    if '--json' in sys.argv: print(json.dumps(rows, indent=1)); return
    print('| ' + ' | '.join(k.replace('_', ' ') for k in rows[0]) + ' |\n|' + '---|' * len(rows[0]))
    for q in rows: print('| ' + ' | '.join(', '.join(map(str, v)) if isinstance(v, list) else str(v) for v in q.values()) + ' |')


if __name__ == '__main__': main()
