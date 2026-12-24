"""Two sets of mod files: the series' frozen ones and my own game's (docs/RUNS.md, "The mods' files").

The series' tools are frozen in a copy of this repository, but the game loads the other mods, and their settings, from folders my own game uses too.
This keeps both sets in C:\\BannerlordArchive\\agents-tooling\\modsets and compares everything a series run reads with a list made once.

  modset.py show                          which set is in, and the files that differ between the two
  modset.py use series|own [--dry-run]    puts a set in (game closed only); what it replaces is kept first
  modset.py check series|own [--planned]  compares everything with the list; exit code 1 and a name for each difference
  modset.py take FILE --target T --sha S  takes a new file into my own set (never into the game's folder)
  modset.py note start|resume|end         writes the set's fingerprint into the run's folder (runs\\<id>\\modset.json)
  modset.py list                          makes the list (once; again only on purpose, with --again)
  modset.py init                          makes the two sets from the files named in SWAPS (once)

Only Python's own library; every write is a copy beside the target, then a rename.
"""
import argparse, concurrent.futures, datetime, fnmatch, hashlib, json, os, re, shutil, subprocess, sys, time
import xml.etree.ElementTree as ET

HOME = os.path.expanduser('~')
LOCAL = os.environ.get('LOCALAPPDATA', os.path.join(HOME, 'AppData', 'Local'))
STEAM = r'C:\Program Files (x86)\Steam\steamapps'
ROOTS = {
    'GAME': STEAM + r'\common\Mount & Blade II Bannerlord',
    'WORKSHOP': STEAM + r'\workshop\content\261550',
    'STEAMAPPS': STEAM,
    'DOCS': os.path.join(HOME, r'OneDrive\Belgeler\Mount and Blade II Bannerlord'),
    'RECORDS': os.path.join(LOCAL, 'BannerlordAgents'),
    'KINGDOM': os.path.join(HOME, r'Projects\kingdom-war-council'),
    'SERIES': r'C:\BannerlordArchive\agents-tooling\series-0.31.4',
    'STORE': r'C:\BannerlordArchive\agents-tooling\modsets',
    'ARCHIVE': r'C:\BannerlordArchive',
    'EXTENSIONS': os.path.join(HOME, r'.vscode\extensions'),
}
START_SAVE = 'TEST START DGG MERGE PLAYERLESS'
SERIES_COMMIT = 'f69cbb6'
FROZEN_AT = '2026-12-17T04:55:00+00:00'   # Dec 17, 07:55 in Turkey

# the files that differ between the sets. played: the game or I write it while playing, so my own set takes the newest one when it is put away.
BOW = '-20261221-2208-before-ballista-bow'
CLAUDE = 'anthropic.claude-code-2.1.348-win32-x64/resources/native-binary/claude.exe'
SWAPS = [
    dict(target='GAME/Modules/TFAOMFixes/bin/Win64_Shipping_Client/TFAOMFixes.dll', played=False,
         series=('ARCHIVE/TFAOMFixes.dll.148-before-20261221-2208', 'b48e11f5edf53736', 'as on Dec 17'),
         own=('ARCHIVE/src-TFAOMFixes148/bin/Release/TFAOMFixes.dll', '12ed445f8a55ea70', 'commit 888935a')),
    dict(target='GAME/Modules/TFAOMHost/ModuleData/tk_items.xml', played=False,
         series=('GAME/Modules/TFAOMHost/ModuleData/tk_items.xml.bak' + BOW, '73d3acab5fc94c10', 'as on Dec 17'),
         own=('ARCHIVE/staged-TFAOMHost/ModuleData/tk_items.xml', 'ef69b106f26fa733', 'the bow of Dec 21')),
    dict(target='DOCS/TFAOMFixes/battle_size.txt', played=False,
         series=('DOCS/TFAOMFixes/battle_size.txt.was-5000-20261220', '', 'as on Dec 17 (5000)'), own=('', '', 'since Dec 20 (3600)')),
    dict(target='DOCS/TFAOMFixes/battle_size_siege.txt', played=False,
         series=('DOCS/TFAOMFixes/battle_size_siege.txt.was-5000-20261220', '', 'as on Dec 17 (5000)'), own=('', '', 'since Dec 20 (3600)')),
    dict(target='DOCS/TFAOMFixes/cut_through.txt', played=False,
         series=('', '', 'as on Dec 17'), own=('text:on|player|100|chosen', '', 'for the build of commit 888935a')),
    dict(target='DOCS/Configs/ModSettings/Global/Bodyguards/bodyguards_v2.json', played=True,
         series=('', '', 'NOT of Dec 17: changed Dec 21, no older copy; acts only in battles fought in person'), own=('', '', 'as I play')),
    dict(target='DOCS/Configs/ImprovedGarrisons/Saves/GlobalSettings.bin', played=True,
         series=('', '', 'NOT provably of Dec 17: the mod writes it at every save, no older copy; holds three training templates'), own=('', '', 'as I play')),
]

# never loaded, or rewritten by every start: not compared
SKIP_DIRS = {'shadercache', 'logs', '.git'}
SKIP_FILES = ['*.log', '*.pdb', '*.bak*', '*.was*', '*.before*', '*.thin-build', '*.modset-new', '*.dmp', '*.orig', 'last-good-modlist.txt', 'errorlog.xml', 'imgui.ini', 'steam_appid.txt']
# the settings folders and files a run reads (DOCS); the logs among them are left out by name
SETTINGS = ['TFAOMFixes/*.txt', 'LevelScalingTFAOM/config.txt', 'TFAOMGunshi/*.txt', 'Configs/CheatsForBannerlord.txt', 'Configs/ModSettings/ButterLib/Options.json',
            'Configs/ModSettings/Global/Bodyguards/*.json', 'Configs/ModSettings/Global/Cheats/*.json', 'Configs/ModSettings/Global/ChooseYourTroops/*.json',
            'Configs/ModSettings/Global/DismembermentPlus/*.json', 'Configs/ModSettings/Global/Player Selection Switch/*.json', 'Configs/ModSettings/Global/TAOM/*.json',
            'Configs/ModSettings/Global/TFAOMFixes/*.json', 'Configs/MissionLibrary/GeneralConfig.xml', 'Configs/RTSCamera/RTSCameraConfig.xml',
            'Configs/RTSCamera/CommandSystemConfig.xml', 'Configs/ImprovedGarrisons/Saves/GlobalSettings.bin',
            'Configs/ImprovedGarrisons/Saves/IG*_' + START_SAVE + '_*', 'Game Saves/' + START_SAVE + '.sav']
SETTINGS_LOGS = {'tfaomfixes/boot_log.txt', 'tfaomfixes/pss_log.txt'}
# the game's own config is rewritten at every start: only the lines that could touch a campaign nobody plays
CONFIG_KEYS = ['Language', 'BattleSize', 'ReinforcementWaveCount', 'UnitSpawnPrioritization', 'AutoSaveInterval', 'StopGameOnFocusLost', 'PlayerReceivedDamageDifficulty', 'AutoTrackAttackedSettlements']
# lines the run scripts set themselves (a line the frozen programs do not know is left out by itself)
OUR_KEYS_LEFT = {'run_days', 'map_speed', 'run_rivals', 'fallen_join', 'war_room'}
WARROOM_KEYS_LEFT = {'chances_page', 'claude_path', 'human_player', 'human_battlefields', 'maps_pages', 'map_tool', 'decision_maps', 'maps_placebo', 'danger_page'}
# what a run reads that is told, not compared
TOLD = ['DOCS/Configs/engine_config.txt', 'DOCS/Configs/BannerlordGameKeys.xml', 'DOCS/Configs/RTSCamera/RTSCameraGameKeyConfig.xml', 'DOCS/Configs/MissionLibrary/GeneralGameKeyConfig.xml']
BIG = 4 << 20
ALWAYS_READ = ('.dll', '.exe', '.xml', '.xslt', '.xsl', '.json', '.txt', '.csv', '.config', '.sav')


def path(p):
    root, _, rest = p.partition('/')
    return os.path.join(ROOTS[root], *rest.split('/')) if rest else ROOTS[root]


def sha(f):
    h = hashlib.sha256()
    with open(f, 'rb') as s:
        while True:
            b = s.read(1 << 20)
            if not b: return h.hexdigest()
            h.update(b)


def bytes_of(f):
    with open(f, 'rb') as s: return s.read()


def text_of(f): return bytes_of(f).decode('utf-8-sig', 'replace')


def store(*p): return os.path.join(ROOTS['STORE'], *p)


def read_json(f, default=None):
    try:
        with open(f, encoding='utf-8') as s: return json.load(s)
    except FileNotFoundError: return default


def write_json(f, o):
    os.makedirs(os.path.dirname(f), exist_ok=True)
    with open(f + '.modset-new', 'w', encoding='utf-8', newline='\n') as s: json.dump(o, s, ensure_ascii=False, indent=1)
    os.replace(f + '.modset-new', f)


def put(source, target):
    """a copy beside the target, read back, then a rename"""
    os.makedirs(os.path.dirname(target), exist_ok=True)
    new = target + '.modset-new'
    shutil.copy2(source, new)
    if sha(new) != sha(source): os.remove(new); raise SystemExit('The copy of ' + source + ' did not come out alike: nothing replaced.')
    os.replace(new, target)


def log(text):
    os.makedirs(ROOTS['STORE'], exist_ok=True)
    with open(store('log.txt'), 'a', encoding='utf-8') as s: s.write(time.strftime('%Y-%m-%d %H:%M:%S  ') + text + '\n')


def keys_of(f):
    o = {}
    try: text = text_of(f)
    except FileNotFoundError: return o
    for l in text.splitlines():
        m = re.match(r'\s*([A-Za-z0-9_.]+)\s*=\s*(.*?)\s*$', l)
        if m: o[m[1]] = m[2]
    return o


def game_open():
    out = subprocess.run(['tasklist', '/FO', 'CSV', '/NH'], capture_output=True, text=True, errors='replace').stdout
    return sorted({m for m in re.findall(r'^"([^"]+)"', out, re.M) if re.match(r'(Bannerlord(\.Native)?|Bannerlord\.BLSE\.\w+|TaleWorlds\.MountAndBlade\.Launcher\w*)\.exe$', m, re.I)})


# ---------------------------------------------------------------- what a run reads

def ticked():
    root = ET.parse(path('DOCS/Configs/LauncherData.xml')).getroot().find('SingleplayerData')
    return [m.findtext('Id') + ' ' + (m.findtext('LastKnownVersion') or '') for m in root.iter('UserModData') if (m.findtext('IsSelected') or '').lower() == 'true']


def module_folders(ids):
    """every folder, in Modules and in the workshop, that holds one of these modules"""
    out = []
    for r in ('GAME/Modules', 'WORKSHOP'):
        base = path(r)
        if not os.path.isdir(base): continue
        for d in sorted(os.listdir(base)):
            f = os.path.join(base, d, 'SubModule.xml')
            if not os.path.isfile(f): continue
            m = re.search(rb'<Id\s+value\s*=\s*"([^"]+)"', bytes_of(f))
            if m and m[1].decode('utf-8', 'replace') in ids: out.append(r + '/' + d)
    return out


def skipped(name): return any(fnmatch.fnmatch(name.lower(), p) for p in SKIP_FILES)


def walk(p, deep=True, only=None):
    """{path in the list: (size, time)} of a folder, without logs, copies and picture caches"""
    out, todo = {}, [(path(p), p)]
    while todo:
        real, name = todo.pop()
        try: entries = list(os.scandir(real))
        except FileNotFoundError: continue
        for e in entries:
            if e.is_dir(follow_symlinks=False):
                if deep and e.name.lower() not in SKIP_DIRS: todo.append((e.path, name + '/' + e.name))
            elif not skipped(e.name) and (only is None or e.name.lower().endswith(only)):
                s = e.stat(); out[name + '/' + e.name] = (s.st_size, int(s.st_mtime))
    return out


def files_read():
    ids = {t.rsplit(' ', 1)[0] for t in ticked()} - {'BannerlordAgents'}   # our own module is the series copy's, below
    out = {}
    for d in module_folders(ids): out.update(walk(d))
    out.update(walk('GAME/bin/Win64_Shipping_Client', deep=False))
    for pattern in SETTINGS:
        folder, name = pattern.rsplit('/', 1)
        for f, s in walk('DOCS/' + folder, deep=False).items():
            if fnmatch.fnmatch(f.rsplit('/', 1)[1].lower(), name.lower()) and f[5:].lower() not in SETTINGS_LOGS: out[f] = s
    for d in ('build/Modules/BannerlordAgents', 'src/BannerlordAgents.WarRoom/bin/Release', 'src/BannerlordAgents.Runs/bin/Release', 'agent', 'scripts'): out.update(walk('SERIES/' + d))
    return out


def values_read():
    """what is compared by its value and not as a file"""
    v = {'the ticked mods, in order': ticked()}
    acf = keys_text(path('STEAMAPPS/appmanifest_261550.acf'))
    v['the game (Steam build, branch)'] = [acf.get('buildid', '?'), acf.get('BetaKey', '')]
    c = keys_of(path('DOCS/Configs/BannerlordConfig.txt'))
    for k in CONFIG_KEYS: v['BannerlordConfig.txt: ' + k] = c.get(k)
    ours, theirs = source('BannerlordAgents/Settings.cs'), source('BannerlordAgents.WarRoom/Config.cs')
    for k, x in keys_of(path('RECORDS/settings.txt')).items():
        if k not in OUR_KEYS_LEFT and known(k, ours): v['settings.txt: ' + k] = x
    for k, x in keys_of(path('KINGDOM/warroom.txt')).items():
        if k not in WARROOM_KEYS_LEFT and known(k, theirs): v["the kingdom's warroom.txt: " + k] = x
    git = lambda *a: subprocess.run(['git', '--no-optional-locks', '-C', ROOTS['SERIES'], *a], capture_output=True, text=True).stdout.strip()
    v['the series copy: commit'] = git('rev-parse', '--short=7', 'HEAD')
    v['the series copy: changed files'] = git('status', '--short')
    return v


def source(f):
    f = path('SERIES/src/' + f); return text_of(f) if os.path.isfile(f) else ''


def known(key, text):
    """a line the frozen programs do not know (added since, for my own games) cannot change a run"""
    return not text or '"' + key.split('.')[0] + '"' in text


def keys_text(f):
    try: return dict(re.findall(r'"(\w+)"\s+"([^"]*)"', text_of(f)))
    except FileNotFoundError: return {}


def pinned(): return store('series', 'claude', CLAUDE.split('/')[0], 'claude.exe')


def hash_all(names):
    with concurrent.futures.ThreadPoolExecutor(6) as ex: return dict(zip(names, ex.map(lambda n: sha(path(n)), names)))


# ---------------------------------------------------------------- the sets

def sets():
    s = read_json(store('sets.json'))
    if s is None: raise SystemExit('No sets yet: ' + store('sets.json') + ' is missing (modset.py init).')
    return s


def kept_copy(which, swap): return store(which, 'files', *swap['target'].split('/'))


def fingerprint(entries, values):
    h = hashlib.sha256()
    for k in sorted(entries): h.update(f"{k}|{entries[k]}\n".encode())
    for k in sorted(values): h.update(f"{k}|{json.dumps(values[k], ensure_ascii=False)}\n".encode())
    return h.hexdigest()[:16]


def init(a):
    if os.path.exists(store('sets.json')): raise SystemExit('The sets are made already: ' + store('sets.json'))
    made = []
    for w in SWAPS:
        s = dict(target=w['target'], played=w['played'])
        for which in ('series', 'own'):
            source, expect, note = w[which]; to = kept_copy(which, w); os.makedirs(os.path.dirname(to), exist_ok=True)
            if source.startswith('text:'):
                with open(to, 'wb') as f: f.write(source[5:].encode())
                source = 'written by hand'
            else: put(path(source or w['target']), to)
            got = sha(to)
            if not got.startswith(expect): raise SystemExit(f'{source or w["target"]} is {got[:16]}, not {expect}: stopped, no sets made.')
            s[which] = dict(sha256=got, source=source or w['target'], note=note)
        made.append(s)
    exe = path('EXTENSIONS/' + CLAUDE); claude = None
    if os.path.isfile(exe): put(exe, pinned()); claude = dict(version=CLAUDE.split('-')[2], sha256=sha(pinned()))
    write_json(store('sets.json'), dict(made=time.strftime('%Y-%m-%d %H:%M:%S'), files=made, claude=claude))
    log('sets made: ' + ', '.join(s['target'].rsplit('/', 1)[1] for s in made)); print('Made', len(made), 'files in each set', '' if claude else '(no pinned Claude Code: not found)')


def make_list(a):
    if os.path.exists(store('list.json')) and not a.again: raise SystemExit('The list is made already: ' + store('list.json') + ' (--again makes a new one).')
    swap = {s['target']: s for s in sets()['files']}; found = files_read(); t = time.time()
    hashes = hash_all([f for f in found if f not in swap])
    since = datetime.datetime.fromisoformat(FROZEN_AT).timestamp(); entries = {}
    for f, (size, when) in found.items():
        if f in swap: continue
        entries[f] = dict(size=size, time=when, sha256=hashes[f]);
        if when > since and not f.startswith('SERIES/'): entries[f]['changed_since_the_freeze'] = True
    if os.path.exists(store('list.json')): put(store('list.json'), store('kept', 'list-' + time.strftime('%Y%m%d-%H%M%S') + '.json'))
    write_json(store('list.json'), dict(made=time.strftime('%Y-%m-%d %H:%M:%S'), frozen_at=FROZEN_AT, files=entries, values=values_read()))
    log(f'list made: {len(entries)} files'); late = [f for f in entries if entries[f].get('changed_since_the_freeze')]
    print(f'Listed {len(entries)} files ({sum(e["size"] for e in entries.values()) / 2**30:.1f} GB) in {time.time() - t:.0f} s; dated after the freeze: {late or "none"}')


def compare(which, planned):
    """(differences, fingerprint of what was found, how many files were read)"""
    lst = read_json(store('list.json'))
    if lst is None: raise SystemExit('No list yet (modset.py list).')
    all_sets = sets(); swap = {s['target']: s for s in all_sets['files']}; found = files_read(); diff = []; got = {}; to_read = []
    for f, e in lst['files'].items():
        if f in swap: continue
        if f not in found: diff.append('missing: ' + f); continue
        size, when = found[f]
        if size != e['size']: diff.append(f'changed: {f} ({e["size"]} bytes, now {size})'); got[f] = 'other'
        elif size > BIG and not f.lower().endswith(ALWAYS_READ) and when == e['time']: got[f] = e['sha256']   # a big picture, sound or scene file: size and time are enough
        else: to_read.append(f)
    for f, h in hash_all(to_read).items():
        got[f] = h
        if h != lst['files'][f]['sha256']: diff.append('changed: ' + f)
    for f in found:
        if f not in lst['files'] and f not in swap: diff.append('new: ' + f)
    for f, s in swap.items():
        want = s[which]; where = kept_copy(which, s) if planned else path(f)
        if want.get('absent'):
            if not planned and os.path.exists(where): diff.append(f'the {which} set has no such file: {f}')
            got[f] = 'absent'; continue
        h = sha(where) if os.path.isfile(where) else 'missing'; got[f] = h
        if h != want['sha256']: diff.append(f'not the {which} set\'s: {f} ({h[:16]}, should be {want["sha256"][:16]})')
    now = values_read()
    for k in sorted(set(lst['values']) | set(now)):
        if lst['values'].get(k) != now.get(k): diff.append(f'changed: {k}: {lst["values"].get(k)} -> {now.get(k)}')
    if which == 'series' and all_sets.get('claude'):
        if not os.path.isfile(pinned()) or sha(pinned()) != all_sets['claude']['sha256']: diff.append('the kept Claude Code is missing or changed: ' + pinned())
        named = keys_of(path('KINGDOM/warroom.txt')).get('claude_path', '')
        if not planned and os.path.normcase(named) != os.path.normcase(pinned()): diff.append("the kingdom's warroom.txt does not name the kept Claude Code (claude_path = " + named + ')')
        now['Claude Code'] = all_sets['claude']['version']
    return diff, fingerprint(got, now), len(to_read)


def check(a):
    t = time.time(); diff, mark, read = compare(a.set, a.planned)
    own = [d for d in diff if d.startswith("not the own set's") or d.startswith('the own set has')]
    stops = own if a.set == 'own' else diff   # my own game may differ from the series' list: told, but only its own files must be right
    for d in diff: print(('DIFFERENT  ' if d in stops else 'note       ') + d)
    result = dict(at=time.strftime('%Y-%m-%d %H:%M:%S'), set=a.set, fingerprint=mark, differences=diff, planned=a.planned,
                  told={f: sha(path(f))[:16] for f in TOLD if os.path.isfile(path(f))})
    if not a.planned: write_json(store('last-check.json'), result)
    print(f"The {a.set} set {'would be' if a.planned else 'is'} {'right' if not stops else 'NOT right'}: {len(stops)} difference(s), fingerprint {mark}, {read} files read in {time.time() - t:.0f} s")
    return 1 if stops else 0


def set_claude_path(value, dry):
    f = path('KINGDOM/warroom.txt')
    if not os.path.isfile(f): return
    raw = bytes_of(f).decode('utf-8'); new, n = re.subn(r'(?m)^([ \t]*claude_path[ \t]*=)[^\r\n]*', lambda m: m[1] + ' ' + value, raw)
    if n != 1: raise SystemExit(f'claude_path stands {n} times in {f}: not changed.')
    if new != raw:
        print("claude_path in the kingdom's warroom.txt ->", value or '(empty: the newest)')
        if not dry:
            with open(f + '.modset-new', 'wb') as s: s.write(new.encode('utf-8'))
            os.replace(f + '.modset-new', f)


def use(a):
    if not a.dry_run and not a.assume_closed:
        o = game_open()
        if o: print('The game is open (' + ', '.join(o) + '): close it first. Nothing changed.'); return 2
    s = sets(); was = (read_json(store('in-use.json')) or {}).get('set', '')
    for w in s['files']:   # the kept copies first: a damaged set is never put in
        e = w[a.set]
        if not e.get('absent') and (not os.path.isfile(kept_copy(a.set, w)) or sha(kept_copy(a.set, w)) != e['sha256']): print('The ' + a.set + ' set is damaged: ' + kept_copy(a.set, w) + '. Nothing changed.'); return 1
    if a.set == 'series' and s.get('claude') and (not os.path.isfile(pinned()) or sha(pinned()) != s['claude']['sha256']): print('The kept Claude Code is missing or changed. Nothing changed.'); return 1
    stamp = time.strftime('%Y%m%d-%H%M%S'); aside = store('kept', f'{stamp}-before-{a.set}'); moved = 0
    if not a.dry_run: write_json(store('in-use.json'), dict(set='changing to ' + a.set, was=was, since=stamp))
    for w in s['files']:
        real, e = path(w['target']), w[a.set]; here = sha(real) if os.path.isfile(real) else 'missing'; want = 'missing' if e.get('absent') else e['sha256']
        # what I or the game wrote while my own set was in belongs to my own set (after a switch that was cut off nobody can tell whose it is: then it is only kept)
        if a.set == 'series' and was in ('own', '') and w['played'] and here not in ('missing', w['own'].get('sha256')):
            print('my own set takes the newer', w['target'])
            if not a.dry_run:
                if os.path.isfile(kept_copy('own', w)): put(kept_copy('own', w), os.path.join(aside, 'own-set', *w['target'].split('/')))
                put(real, kept_copy('own', w)); w['own'] = dict(sha256=here, source=w['target'], note='as I play, taken ' + stamp)
        if here == want: continue
        belongs = [n for n in ('series', 'own') if w[n].get('sha256') == here]
        print(f"{w['target']}: {here[:16]} ({' and '.join(belongs) or ('none' if here == 'missing' else 'of neither set')}) -> {want[:16]} ({a.set})"); moved += 1
        if a.dry_run: continue
        if here != 'missing': put(real, os.path.join(aside, *w['target'].split('/')))
        if want == 'missing': os.remove(real)
        else: put(kept_copy(a.set, w), real)
    if s.get('claude'): set_claude_path(pinned() if a.set == 'series' else '', a.dry_run)
    if a.dry_run: print(f'Dry run: {moved} file(s) would change; nothing changed.'); return 0
    write_json(store('sets.json'), s); write_json(store('in-use.json'), dict(set=a.set, was=was, since=time.strftime('%Y-%m-%d %H:%M:%S')))
    log(f'{was or "?"} -> {a.set}: {moved} file(s) changed' + (f', the replaced ones in {aside}' if moved else ''))
    print(f'The {a.set} set is in: {moved} file(s) changed' + (f'; what they replaced is in {aside}' if moved else '')); return 0


def take(a):
    s = sets(); h = sha(a.file) if os.path.isfile(a.file) else ''
    if len(a.sha) < 16 or not h.startswith(a.sha.lower()): print(f'{a.file} is {h[:16] or "missing"}, not {a.sha}: not taken.'); return 1
    if a.target.split('/')[0] not in ('GAME', 'DOCS') or '..' in a.target.split('/'): print('The target must begin with GAME/ or DOCS/.'); return 1
    w = next((x for x in s['files'] if x['target'].lower() == a.target.lower()), None)
    if w is None:   # a file both sets had alike so far: the series keeps the listed one
        w = dict(target=a.target, played=False); listed = (read_json(store('list.json')) or {'files': {}})['files'].get(a.target); real = path(a.target)
        if listed is None:
            if os.path.exists(real) and sha(real) != h: print(a.target + ' is in the game\'s folder but not in the list, and is not this file: not taken, look at it first.'); return 1
            w['series'] = dict(absent=True, note='not there in the series')
        else:
            if not os.path.isfile(real) or sha(real) != listed['sha256']: print(a.target + ' in the game\'s folder is not the listed one: not taken, look at it first.'); return 1
            put(real, kept_copy('series', w)); w['series'] = dict(sha256=listed['sha256'], source=a.target, note='as in the list')
        s['files'].append(w)
    elif os.path.isfile(kept_copy('own', w)): put(kept_copy('own', w), store('kept', time.strftime('%Y%m%d-%H%M%S') + '-own-before-take', *w['target'].split('/')))
    put(a.file, kept_copy('own', w)); w['own'] = dict(sha256=h, source=a.file, note=a.commit)
    write_json(store('sets.json'), s); log(f'own set takes {w["target"]} {h[:16]} {a.commit}')
    print(f'My own set has {w["target"]} {h[:16]} now; it goes into the game with: modset.py use own'); return 0


def note(a):
    """the last check, written into the run's own folder; for a new run, once its folder is there"""
    last = read_json(store('last-check.json')); t = time.time(); run = ''
    if last is None: print('No check yet.'); return 1
    while True:
        try: run = text_of(path('RECORDS/runs/current.txt')).strip()
        except FileNotFoundError: run = ''
        f = path('RECORDS/runs/' + run) if run and '/' not in run and '\\' not in run else ''
        if f and os.path.isfile(os.path.join(f, 'setup.json')) and (a.when != 'start' or os.path.getmtime(os.path.join(f, 'setup.json')) >= a.since): break
        if time.time() - t > a.wait: print('No run folder to write into.'); return 1
        time.sleep(5)
    o = read_json(os.path.join(f, 'modset.json'), []); o.append(dict(last, when=a.when)); write_json(os.path.join(f, 'modset.json'), o)
    log(f'{a.when} of {run}: {last["set"]} {last["fingerprint"]}, {len(last["differences"])} difference(s)'); print('Noted in', run); return 0


def show(a):
    s = sets(); u = read_json(store('in-use.json')) or {}; print('In:', u.get('set', '(never switched)'), 'since', u.get('since', '?'))
    for w in s['files']:
        real = path(w['target']); h = sha(real) if os.path.isfile(real) else 'missing'
        print(f"  {w['target']}\n      in the game {h[:16]} | series {w['series'].get('sha256', 'absent')[:16]} ({w['series']['note']}) | own {w['own'].get('sha256', 'absent')[:16]} ({w['own']['note']})")
    if s.get('claude'): print('  Claude Code for the series:', s['claude']['version'])
    return 0


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__.split('\n')[0]); p.add_argument('--roots', help='other folders, for a trial on a copy (json)')
    c = p.add_subparsers(dest='what', required=True)
    c.add_parser('init'); c.add_parser('show'); x = c.add_parser('list'); x.add_argument('--again', action='store_true')
    x = c.add_parser('use'); x.add_argument('set', choices=['series', 'own']); x.add_argument('--dry-run', action='store_true'); x.add_argument('--assume-closed', action='store_true', help='only with --roots')
    x = c.add_parser('check'); x.add_argument('set', choices=['series', 'own']); x.add_argument('--planned', action='store_true', help='as if the set were in')
    x = c.add_parser('take'); x.add_argument('file'); x.add_argument('--target', required=True); x.add_argument('--sha', required=True); x.add_argument('--commit', default='')
    x = c.add_parser('note'); x.add_argument('when', choices=['start', 'resume', 'end']); x.add_argument('--since', type=float, default=0); x.add_argument('--wait', type=float, default=0)
    a = p.parse_args(argv)
    if a.roots:
        with open(a.roots, encoding='utf-8') as f: ROOTS.update(json.load(f))
    elif getattr(a, 'assume_closed', False): p.error('--assume-closed goes only with --roots')
    return {'init': init, 'show': show, 'list': make_list, 'use': use, 'check': check, 'take': take, 'note': note}[a.what](a) or 0


if __name__ == '__main__':
    if hasattr(sys.stdout, 'reconfigure'): sys.stdout.reconfigure(encoding='utf-8', errors='replace')
    sys.exit(main())
