"""Two sets of mod files: the series' frozen ones and my own game's (docs/RUNS.md, "The mods' files").

The series' tools are frozen in a copy of this repository, but the game loads the other mods, and their settings, from folders my own game uses too.
This keeps both sets in C:\\BannerlordArchive\\agents-tooling\\modsets and compares everything a series run reads with a list made once.

  modset.py show                          which set is in, and the files that differ between the two
  modset.py use series|own [--dry-run] [--when-closed SECONDS]  puts a set in (game closed, no run on); what I changed goes into my own set first, what it replaces is kept
  modset.py check series|own [--planned]  compares everything with the list; exit code 1 and a name for each difference
            [--instructions doctrine|facts [--resume]]  the kingdom's instructions too; a resume must go on with the run's own
  modset.py take FILE --target T --sha S  takes a new file into my own set (never into the game's folder)
  modset.py note start|resume|end         writes the last check into the run's folder (runs\\<id>\\modset.json)
  modset.py list                          makes the list (once; again only with --again --because "...")
  modset.py init                          makes the two sets from the files named in SWAPS (once)

Every kept file is stored under its own fingerprint, so nothing a set ever held is written over. Every write is a copy beside the target, then a rename.
"""
import argparse, concurrent.futures, contextlib, datetime, fnmatch, hashlib, json, msvcrt, os, re, shutil, subprocess, sys, time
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
FROZEN_AT = '2026-12-17T04:55:00+00:00'   # Dec 17, 07:55 in Turkey

# the files that differ between the sets. played: the game, a mod or I write it while playing, so my own set takes the newest before any switch.
# The others are builds, handed over with `take`: one in the game that neither set knows stops a switch.
BOW = '-20261221-2208-before-ballista-bow'
CLAUDE = 'anthropic.claude-code-2.1.348-win32-x64/resources/native-binary/claude.exe'
SWAPS = [
    dict(target='GAME/Modules/TFAOMFixes/bin/Win64_Shipping_Client/TFAOMFixes.dll', played=False,
         series=('ARCHIVE/TFAOMFixes.dll.148-before-20261221-2208', 'b48e11f5edf53736', 'as on Dec 17'),
         own=('ARCHIVE/src-TFAOMFixes148/bin/Release/TFAOMFixes.dll', '12ed445f8a55ea70', 'commit 888935a')),
    dict(target='GAME/Modules/TFAOMHost/ModuleData/tk_items.xml', played=False,
         series=('GAME/Modules/TFAOMHost/ModuleData/tk_items.xml.bak' + BOW, '73d3acab5fc94c10', 'as on Dec 17'),
         own=('ARCHIVE/staged-TFAOMHost/ModuleData/tk_items.xml', 'ef69b106f26fa733', 'the bow of Dec 21')),
    dict(target='DOCS/TFAOMFixes/battle_size.txt', played=True,
         series=('DOCS/TFAOMFixes/battle_size.txt.was-5000-20261220', '', 'as on Dec 17 (5000)'), own=('', '', 'since Dec 20 (3600)')),
    dict(target='DOCS/TFAOMFixes/battle_size_siege.txt', played=True,
         series=('DOCS/TFAOMFixes/battle_size_siege.txt.was-5000-20261220', '', 'as on Dec 17 (5000)'), own=('', '', 'since Dec 20 (3600)')),
    dict(target='DOCS/TFAOMFixes/cut_through.txt', played=True,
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
# the map's pace: overnight.ps1 leaves whatever stands there for arm C2, and every run of the series had this
MAP_SPEED = '0.5'
# lines the run scripts set themselves, and the map's pace, which has its own look below (a line the frozen programs do not know is left out by itself)
OUR_KEYS_LEFT = {'run_days', 'map_speed', 'run_rivals', 'fallen_join', 'war_room'}
# the kingdom's instructions: the copy's template, the file in the kingdom's folder (chances_page goes with them: on for doctrine, off for facts)
INSTRUCTIONS = [('warroom-system.template.md', 'warroom-system.md'), ('warroom-continuous.template.md', 'warroom-continuous.md'), ('warroom-files.template.md', 'warroom-files.md')]
TITLE, LINE = re.compile(r'(?m)^# War council of [^\r\n]*'), re.compile(r'(You are the war council of |You command )([^\r\n]*?), in a live campaign')
WARROOM_KEYS_LEFT = {'chances_page', 'claude_path', 'human_player', 'human_battlefields', 'maps_pages', 'map_tool', 'decision_maps', 'maps_placebo', 'danger_page'}
# what a run reads that is told, not compared
TOLD = ['DOCS/Configs/engine_config.txt', 'DOCS/Configs/BannerlordGameKeys.xml', 'DOCS/Configs/RTSCamera/RTSCameraGameKeyConfig.xml', 'DOCS/Configs/MissionLibrary/GeneralGameKeyConfig.xml']
BIG = 4 << 20
LOCK_WAIT = 120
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


def open_write(f, data):
    with open(f + '.modset-new', 'wb') as s: s.write(data)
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


GAME_NAMES = re.compile(r'(Bannerlord(\.Native)?|Bannerlord\.BLSE\.\w+|TaleWorlds\.MountAndBlade\.Launcher\w*|Launcher\.Native)\.exe$', re.I)


def game_open():
    """the game's programs that run now; an answer that can't be read counts as open"""
    p = subprocess.run(['tasklist', '/FO', 'CSV', '/NH'], capture_output=True, text=True, errors='replace')
    names = re.findall(r'^"([^"]+)"', p.stdout or '', re.M)
    if p.returncode != 0 or not names: return ['(the list of running programs could not be read)']
    return sorted({n for n in names if GAME_NAMES.match(n)})


RUN_SCRIPTS = ('autopilot.ps1', 'overnight.ps1', 'series.ps1')


def run_on(but=0):
    """the run scripts that run now: between two starts of the game a run is still on. Only the script a program was started with counts, not one it
    mentions; `but` is the series.ps1 that asks"""
    p = subprocess.run(['powershell', '-NoProfile', '-Command', "ConvertTo-Json -Compress @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object { $_.Name -match '^(powershell|pwsh)\\.exe$' } | ForEach-Object { @{ id = $_.ProcessId; line = [string]$_.CommandLine } })"],
                       capture_output=True, text=True, errors='replace')
    try: programs = json.loads(p.stdout) if p.returncode == 0 else None
    except ValueError: programs = None
    if not programs: return ['(the running scripts could not be read)']   # the question itself runs in one, so an empty answer is none
    out = set()
    for x in programs if isinstance(programs, list) else [programs]:
        m = re.search(r'(?:^|\s)-f(?:ile)?\s+(?:"([^"]+)"|(\S+))', x['line'], re.I); name = os.path.basename((m[1] or m[2]).replace('\\', '/')).lower() if m else ''
        if name in RUN_SCRIPTS and x['id'] != but and not re.search(r'\s-DryRun\b', x['line'], re.I): out.add(name)   # a dry run changes nothing and starts nothing
    return sorted(out)


def busy(but=0):
    o = game_open()
    if o: return 'The game is open (' + ', '.join(o) + '): close it first.'
    o = run_on(but)
    return 'A run is on (' + ', '.join(o) + '): the mod files stay as they are until it ends.' if o else ''


# ---------------------------------------------------------------- what a run reads

def ticked_mods():
    root = ET.parse(path('DOCS/Configs/LauncherData.xml')).getroot().find('SingleplayerData')
    return [(m.findtext('Id'), m.findtext('LastKnownVersion') or '') for m in root.iter('UserModData') if (m.findtext('IsSelected') or '').lower() == 'true']


def ticked():
    """names, in order. Not the version beside them: the launcher rewrites that number, and each mod's own SubModule.xml is compared as a file"""
    return [i for i, _ in ticked_mods()]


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


def settings_read():
    out = {}
    for pattern in SETTINGS:
        folder, name = pattern.rsplit('/', 1)
        for f, s in walk('DOCS/' + folder, deep=False).items():
            if fnmatch.fnmatch(f.rsplit('/', 1)[1].lower(), name.lower()) and f[5:].lower() not in SETTINGS_LOGS: out[f] = s
    return out


def files_read():
    ids = {i for i, _ in ticked_mods()} - {'BannerlordAgents'}   # our own module is the series copy's, below
    out = {}
    for d in module_folders(ids): out.update(walk(d))
    out.update(walk('GAME/bin/Win64_Shipping_Client', deep=False))
    out.update(settings_read())
    for f in ('KINGDOM/chronicler-system.md', 'KINGDOM/warroom-news.md'):
        if os.path.isfile(path(f)): s = os.stat(path(f)); out[f] = (s.st_size, int(s.st_mtime))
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
    for k, x in keys_of(path('KINGDOM/agent.txt')).items():
        if k != 'mode': v["the kingdom's agent.txt: " + k] = x
    f = path('KINGDOM/warroom-system.md'); text = text_of(f) if os.path.isfile(f) else ''; title, line = TITLE.search(text), LINE.search(text)
    v["the kingdom's title in its instructions"] = [title[0] if title else '', line[2] if line else '']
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


def state(): return (read_json(store('in-use.json')) or {}).get('set', '')


def sha_or_missing(f): return sha(f) if os.path.isfile(f) else 'missing'


def want(entry): return 'missing' if entry.get('absent') else entry['sha256']


def kept(which, target, h):
    """where a set keeps this file: a folder of the file's name, each version under its own fingerprint"""
    return store(which, 'files', *target.split('/'), h[:16])


def keep(which, target, real, h):
    f = kept(which, target, h)
    if sha_or_missing(f) != h: put(real, f)


@contextlib.contextmanager
def alone():
    """one switch or take at a time: both read sets.json and write it whole. Windows lets go of the lock when the program ends, however it ends"""
    os.makedirs(ROOTS['STORE'], exist_ok=True); t = time.time()
    with open(store('lock'), 'a+') as f:
        while True:
            try: f.seek(0); msvcrt.locking(f.fileno(), msvcrt.LK_NBLCK, 1); break
            except OSError:
                if time.time() - t > LOCK_WAIT: raise SystemExit('Another switch or take is still at work: nothing changed. Try again in a minute.')
                time.sleep(.3)
        try: yield
        finally: f.seek(0); msvcrt.locking(f.fileno(), msvcrt.LK_UNLCK, 1)


def no_settings():
    """the game's folder in Documents lies on another drive: if it is not there, every setting would look deleted"""
    try: return '' if ticked_mods() else 'LauncherData.xml ticks no mod at all'
    except (OSError, ET.ParseError, AttributeError) as e: return f"the game's folder in Documents can't be read ({type(e).__name__}: {path('DOCS/Configs/LauncherData.xml')})"


def now_stamp(): return time.strftime('%Y%m%d-%H%M%S')


def fingerprint(entries, values):
    h = hashlib.sha256()
    for k in sorted(entries): h.update(f"{k}|{entries[k]}\n".encode())
    for k in sorted(values): h.update(f"{k}|{json.dumps(values[k], ensure_ascii=False)}\n".encode())
    return h.hexdigest()[:16]


def init(a):
    if os.path.exists(store('sets.json')): raise SystemExit('The sets are made already: ' + store('sets.json'))
    made = []
    for w in SWAPS:
        s = dict(target=w['target'], played=w['played']); here = sha_or_missing(path(w['target']))
        for which in ('series', 'own'):
            source, expect, note = w[which]
            if source.startswith('text:'): h = hashlib.sha256(source[5:].encode()).hexdigest(); f = kept(which, w['target'], h); os.makedirs(os.path.dirname(f), exist_ok=True); open_write(f, source[5:].encode())
            else:
                h = sha(path(source or w['target']))
                if not h.startswith(expect): raise SystemExit(f'{source or w["target"]} is {h[:16]}, not {expect}: stopped, no sets made.')
                keep(which, w['target'], path(source or w['target']), h)
            s[which] = dict(sha256=h, source=source or w['target'], note=note)
        # a handed file that is not in the game yet waits for the next `use own`; the one there now is known
        if here not in ('missing', s['own']['sha256']): s['own']['instead_of'] = here; s['own']['earlier'] = [here]; keep('own', w['target'], path(w['target']), here)
        made.append(s)
    exe = path('EXTENSIONS/' + CLAUDE); claude = None
    if os.path.isfile(exe): put(exe, pinned()); claude = dict(version=CLAUDE.split('-')[2], sha256=sha(pinned()))
    write_json(store('sets.json'), dict(made=time.strftime('%Y-%m-%d %H:%M:%S'), files=made, claude=claude))
    write_json(store('in-use.json'), dict(set='own', was='', since=time.strftime('%Y-%m-%d %H:%M:%S'), note="the game's folder as it was when the sets were made"))
    log('sets made: ' + ', '.join(s['target'].rsplit('/', 1)[1] for s in made)); print('Made', len(made), 'files in each set', '' if claude else '(no pinned Claude Code: not found)')


def make_list(a):
    old = read_json(store('list.json'))
    if old and not (a.again and a.because): raise SystemExit('The list is made already: ' + store('list.json') + '. It is the freeze itself; a new one needs --again and --because "<why the frozen state may change>".')
    s = sets(); swap = {w['target']: w for w in s['files']}; found = files_read(); t = time.time(); names = [f for f in found if f not in swap]; hashes = hash_all(names)
    since = datetime.datetime.fromisoformat(FROZEN_AT).timestamp(); entries = {}
    for f in names:
        size, when = found[f]; entries[f] = dict(size=size, time=when, sha256=hashes[f])
        if when > since and not f.startswith('SERIES/'): entries[f]['changed_since_the_freeze'] = True
        if f.startswith(('DOCS/', 'KINGDOM/')): keep('series', f, path(f), hashes[f])   # settings change as I play: with a copy, the frozen one can always come back
    values = values_read()
    if old:
        for f in sorted(set(old['files']) | set(entries)):
            if old['files'].get(f, {}).get('sha256') != entries.get(f, {}).get('sha256') and f not in swap: print('the frozen state changes:', f)
        for k in sorted(set(old['values']) | set(values)):
            if old['values'].get(k) != values.get(k): print('the frozen state changes:', k)
        put(store('list.json'), store('kept', 'list-' + now_stamp() + '.json'))
    write_json(store('list.json'), dict(made=time.strftime('%Y-%m-%d %H:%M:%S'), because=a.because or 'the first', frozen_at=FROZEN_AT, files=entries, values=values))
    log(f'list made: {len(entries)} files' + (', again, because: ' + a.because if old else '')); late = [f for f in entries if entries[f].get('changed_since_the_freeze')]
    print(f'Listed {len(entries)} files ({sum(e["size"] for e in entries.values()) / 2**30:.1f} GB) in {time.time() - t:.0f} s; {sum(f.startswith(("DOCS/", "KINGDOM/")) for f in entries)} of them kept as copies; dated after the freeze: {late or "none"}')


def instructions_wrong(which, resume, planned, resume_from=''):
    """the kingdom's instructions against the frozen copy's templates, with the realm's own title and opening line; and, for a resume, against the run's own"""
    out = []; folder = 'SERIES/agent/' + ('facts-only/' if which == 'facts' else '')
    if not planned:
        for template, name in INSTRUCTIONS:
            f = path('KINGDOM/' + name)
            if not os.path.isfile(f): out.append('missing: KINGDOM/' + name); continue
            text, new = text_of(f), text_of(path(folder + template)); title, line = TITLE.search(text), LINE.search(text)
            if title: new = TITLE.sub(lambda m: title[0], new, count=1)
            if line: new = LINE.sub(lambda m: m[1] + line[2] + ', in a live campaign', new, count=1)
            if new.replace('\r', '') != text.replace('\r', ''): out.append(f'not the {which} instructions: KINGDOM/{name}')
        chances = keys_of(path('KINGDOM/warroom.txt')).get('chances_page')
        if chances != ('off' if which == 'facts' else 'on'): out.append(f"chances_page = {chances} in the kingdom's warroom.txt does not go with the {which} instructions")
    if resume:
        run = current_run(); name = os.path.basename(run) if run else 'none'; setup = read_json(os.path.join(run, 'setup.json')) if run else None; began = None
        status = (read_json(os.path.join(run, 'run.json')) or {}).get('status') if run else None
        if run and (not name.endswith('-C2') or status != 'running'): out.append(f'the run to go on with is not a paused run of the series: {name} ({status})')
        if resume_from and not resume_from.startswith('TEST AUTO') and name not in resume_from: out.append(f'-ResumeFrom {resume_from} is not a save of {name}')
        for g in (setup or {}).get('agents', []):
            if g.get('realm') == 'new_kingdom': began = {'on': 'doctrine', 'off': 'facts'}.get((g.get('war_room') or {}).get('chances_page'))
        if began != which: out.append(f'the run to go on with ({name}) was started on the {began or "?"} instructions, not {which}')
    return out


def module_wrong():
    """after a run: is the series' own module still in the game? Before one it need not be, the run puts it in itself"""
    ours, there = 'SERIES/build/Modules/BannerlordAgents', 'GAME/Modules/BannerlordAgents'
    return ["not the series' module in the game: " + there + f[len(ours):] for f in walk(ours) if sha_or_missing(path(there + f[len(ours):])) != sha(path(f))]


def current_run():
    try: run = text_of(path('RECORDS/runs/current.txt')).strip()
    except FileNotFoundError: return ''
    return path('RECORDS/runs/' + run) if run and '/' not in run and '\\' not in run and os.path.isdir(path('RECORDS/runs/' + run)) else ''


def compare(which, planned):
    """(differences, fingerprint of what was found, how many files were read)"""
    lst = read_json(store('list.json'))
    if lst is None: raise SystemExit('No list yet (modset.py list).')
    if no_settings(): raise SystemExit('Not compared: ' + no_settings())
    all_sets = sets(); swap = {s['target']: s for s in all_sets['files']}; found = files_read(); diff = []; got = {}; to_read = []
    back = lambda f: planned and f.startswith('DOCS/') and which == 'series'   # a switch would put the kept copy back
    for f, e in lst['files'].items():
        if f in swap: continue
        if back(f) and os.path.isfile(kept('series', f, e['sha256'])):
            got[f] = sha(kept('series', f, e['sha256']))
            if got[f] != e['sha256']: diff.append('the kept copy is damaged: ' + f)
            continue
        if f not in found: diff.append('missing: ' + f); continue
        size, when = found[f]
        if size != e['size']: diff.append(f'changed: {f} ({e["size"]} bytes, now {size})'); got[f] = 'other'
        elif size > BIG and not f.lower().endswith(ALWAYS_READ) and when == e['time']: got[f] = e['sha256']   # a big picture, sound or scene file: size and time are enough
        else: to_read.append(f)
    for f, h in hash_all(to_read).items():
        got[f] = h
        if h != lst['files'][f]['sha256']: diff.append('changed: ' + f)
    for f in found:
        if f not in lst['files'] and f not in swap and not back(f): diff.append('new: ' + f)
    for f, w in swap.items():
        e = want(w[which]); h = e if planned and e == 'missing' else sha_or_missing(kept(which, f, e) if planned else path(f)); got[f] = h
        if h != e: diff.append(f"not the {which} set's: {f} ({h[:16]}, should be {e[:16]})")
    now = values_read(); k = 'the ticked mods, in order'; lst['values'][k] = [re.sub(r' v?[0-9][0-9.]*$', '', x) for x in lst['values'].get(k) or []]   # the first lists had the versions
    for k in sorted(set(lst['values']) | set(now)):
        if lst['values'].get(k) != now.get(k): diff.append(f'changed: {k}: {lst["values"].get(k)} -> {now.get(k)}')
    if which == 'series':
        pace = keys_of(path('RECORDS/settings.txt')).get('map_speed')
        if pace != MAP_SPEED: diff.append(f'map_speed = {pace} in settings.txt: the series is played at {MAP_SPEED}')
    if which == 'series' and all_sets.get('claude'):
        if not os.path.isfile(pinned()) or sha(pinned()) != all_sets['claude']['sha256']: diff.append('the kept Claude Code is missing or changed: ' + pinned())
        named = keys_of(path('KINGDOM/warroom.txt')).get('claude_path', '')
        if not planned and os.path.normcase(named) != os.path.normcase(pinned()): diff.append("the kingdom's warroom.txt does not name the kept Claude Code (claude_path = " + named + ')')
        now['Claude Code'] = all_sets['claude']['version']
    return diff, fingerprint(got, now), len(to_read)


def check(a):
    began = time.time(); diff, mark, read = compare(a.set, a.planned)
    if a.instructions: diff += instructions_wrong(a.instructions, a.resume, a.planned, a.resume_from)
    if a.module: diff += module_wrong()
    stops = [d for d in diff if d.startswith("not the own set's")] if a.set == 'own' else diff   # my own game may differ from the series' list: told, but only its own files must be right
    for d in diff: print(('DIFFERENT  ' if d in stops else 'note       ') + d)
    result = dict(at=time.strftime('%Y-%m-%d %H:%M:%S'), began=began, set=a.set, fingerprint=mark, differences=diff, instructions=a.instructions or '',
                  told={f: sha(path(f))[:16] for f in TOLD if os.path.isfile(path(f))})
    if not a.planned: write_json(store('last-check.json'), result)
    print(f"The {a.set} set {'would be' if a.planned else 'is'} {'right' if not stops else 'NOT right'}: {len(stops)} difference(s), fingerprint {mark}, {read} files read in {time.time() - began:.0f} s")
    return 1 if stops else 0


def claude_lines(): f = path('KINGDOM/warroom.txt'); return len(re.findall(r'(?m)^[ \t]*claude_path[ \t]*=', text_of(f))) if os.path.isfile(f) else 0


def set_claude_path(value, dry):
    f = path('KINGDOM/warroom.txt'); raw = bytes_of(f).decode('utf-8'); new = re.sub(r'(?m)^([ \t]*claude_path[ \t]*=)[^\r\n]*', lambda m: m[1] + ' ' + value, raw)
    if new != raw:
        print("claude_path in the kingdom's warroom.txt ->", value or '(empty: the newest)')
        if not dry: open_write(f, new.encode('utf-8'))


def own_takes(s, w, here, note):
    """my own set takes the file as it stands in the game. The copy first, then sets.json at once: nothing that fails later can lose it"""
    if here != 'missing': keep('own', w['target'], path(w['target']), here)
    e = dict(absent=True, note=note) if here == 'missing' else dict(sha256=here, source=w['target'], note=note)
    if want(w['own']) not in ('missing', here): e['earlier'] = w['own'].get('earlier', []) + [want(w['own'])]
    w['own'] = e; write_json(store('sets.json'), s); log(f'own set takes {w["target"]} {here[:16]}: {note}')


def take_what_i_changed(s, dry, going_to):
    """while my own set is in, every settings file I, the game or a mod changed belongs to it"""
    note = 'as I play, taken ' + now_stamp(); lst = read_json(store('list.json')); known_files = {w['target'] for w in s['files']}
    for w in [w for w in s['files'] if w['played']]:
        here = sha_or_missing(path(w['target'])); mine = want(w['own'])
        if here == mine: continue
        if 'instead_of' in w['own']:   # a newer one was handed over and waits for the switch: it goes in; what I changed since is kept beside it
            if here not in ('missing', w['own']['instead_of']): print('changed in play after a newer one was handed over; the handed one goes in, mine is kept:', w['target']); dry or keep('own', w['target'], path(w['target']), here)
            continue
        print('my own set takes the newer', w['target']); dry or own_takes(s, w, here, note)
    if not lst: return True
    # a listed settings file I changed, removed or added is one of the files that differ from now on
    found = settings_read(); listed = {f: e for f, e in lst['files'].items() if f.startswith('DOCS/') and f not in known_files}
    for f in sorted(set(listed) | {f for f in found if f not in known_files}):
        here = sha_or_missing(path(f)); frozen = listed[f]['sha256'] if f in listed else 'missing'
        if here == frozen: continue
        if frozen != 'missing' and sha_or_missing(kept('series', f, frozen)) != frozen:
            print(('No good copy of the frozen file, so it cannot be put back: ' if going_to == 'series' else 'note: the series has no good copy of its own, its next start will be refused until that is mended: ') + f + ' (' + kept('series', f, frozen) + ')')
            if going_to == 'series': return False
        print('my own set takes', f, '(it was alike in both sets)')
        if dry: continue
        w = dict(target=f, played=True, series=dict(absent=True, note='not there in the series') if frozen == 'missing' else dict(sha256=frozen, source=f, note='as in the list'), own=dict(absent=True, note=''))
        s['files'].append(w); own_takes(s, w, here, note)
    return True


def undo_what_a_run_wrote(s, aside, dry):
    """while the series' set is in, a settings file both sets have alike that changed, vanished or appeared is a run's doing: never mine"""
    lst = read_json(store('list.json')); mine = {w['target'] for w in s['files']}
    if not lst: return
    found = settings_read(); listed = {f: e['sha256'] for f, e in lst['files'].items() if f.startswith('DOCS/') and f not in mine}
    for f in sorted(set(listed) | {f for f in found if f not in mine}):
        here, frozen = sha_or_missing(path(f)), listed.get(f, 'missing')
        if here == frozen: continue
        if frozen != 'missing' and sha_or_missing(kept('series', f, frozen)) != frozen: print('note: written by a run, and there is no good copy to put back:', f); continue
        print('written by a run, put back as it was:', f)
        if dry: continue
        if here != 'missing': put(path(f), os.path.join(aside, *f.split('/')))
        if frozen == 'missing': os.remove(path(f))
        else: put(kept('series', f, frozen), path(f))


def use(a):
    t = time.time(); told = False
    while True:
        why = '' if a.dry_run or a.assume_closed else busy(a.caller)
        if not why: break
        if time.time() - t >= a.when_closed: print(why, 'Nothing changed.'); return 2
        if a.when_closed and state() == a.set: print(f'The {a.set} set is in already.'); return 0
        if not told: log(f'use {a.set}: waiting, {why}'); told = True
        time.sleep(20)
    with alone(): return switch(a)


def switch(a):
    if no_settings(): print('Nothing changed:', no_settings()); return 1
    gone = sorted({os.path.dirname(path(f)) for f in (read_json(store('list.json')) or {'files': {}})['files'] if f.startswith('DOCS/') and not os.path.isdir(os.path.dirname(path(f)))})
    if gone: print('Nothing changed: a whole folder of settings is missing, and each of its files would count as deleted by me:', ', '.join(gone)); return 1
    s, was, stamp = sets(), state(), now_stamp(); aside = store('kept', f'{stamp}-before-{a.set}'); moved = 0
    # 1. every reason not to, before anything is touched
    for w in s['files']:
        if w['played']: continue
        here = sha_or_missing(path(w['target']))
        if here not in {'missing', want(w['series']), want(w['own']), *w['own'].get('earlier', [])} and not a.put_aside:
            print(f"{w['target']} in the game ({here[:16]}) belongs to neither set. Take it into my own set (modset.py take), or say --put-aside to keep it in {store('kept')} and go on. Nothing changed."); return 1
    if a.set == 'series' and s.get('claude') and sha_or_missing(pinned()) != s['claude']['sha256']: print('The kept Claude Code is missing or changed. Nothing changed.'); return 1
    if s.get('claude') and claude_lines() != 1: print(f"claude_path stands {claude_lines()} times in the kingdom's warroom.txt, it must stand once. Nothing changed."); return 1
    # 2. what I changed goes into my own set, whichever set is asked for
    if was == 'own' and not take_what_i_changed(s, a.dry_run, a.set): return 1
    if was != 'own': undo_what_a_run_wrote(s, aside, a.dry_run)
    for w in s['files']:
        h = want(w[a.set])
        if h != 'missing' and sha_or_missing(kept(a.set, w['target'], h)) != h: print('The ' + a.set + ' set is damaged: ' + kept(a.set, w['target'], h) + '. Nothing switched.'); return 1
    # 3. the switch; if it is cut off, the same command again finishes it
    if not a.dry_run: write_json(store('in-use.json'), dict(set='changing to ' + a.set, was=was, since=stamp))
    for w in s['files']:
        real, h = path(w['target']), want(w[a.set]); here = sha_or_missing(real)
        if here == h: continue
        belongs = [n for n in ('series', 'own') if want(w[n]) == here] or (['own, an earlier one'] if here in w['own'].get('earlier', []) else ['neither set'])
        print(f"{w['target']}: {here[:16]} ({'none' if here == 'missing' else ' and '.join(belongs)}) -> {h[:16]} ({a.set})"); moved += 1
        if a.dry_run: continue
        if here != 'missing': put(real, os.path.join(aside, *w['target'].split('/')))
        if h == 'missing': os.remove(real)
        else: put(kept(a.set, w['target'], h), real)
    if s.get('claude'): set_claude_path(pinned() if a.set == 'series' else '', a.dry_run)
    if a.dry_run: print(f'Dry run: {moved} file(s) would change; nothing changed.'); return 0
    for w in s['files']: w['own'].pop('instead_of', None)
    write_json(store('sets.json'), s); write_json(store('in-use.json'), dict(set=a.set, was=was, since=time.strftime('%Y-%m-%d %H:%M:%S')))
    log(f'{was or "?"} -> {a.set}: {moved} file(s) changed' + (f', the replaced ones in {aside}' if moved else ''))
    print(f'The {a.set} set is in: {moved} file(s) changed' + (f'; what they replaced is in {aside}' if moved else ''))
    if not a.assume_closed and game_open(): print('The game was started during the switch: close it and do this again.'); return 2
    return 0


def take(a):
    with alone(): return take_in(a)


def take_in(a):
    if no_settings(): print('Not taken:', no_settings()); return 1
    s = sets(); h = sha_or_missing(a.file); part = a.target.split('/'); real = path(a.target) if part[0] in ('GAME', 'DOCS') and '..' not in part else ''; mine_in = state() == 'own'
    if len(a.sha) < 16 or not h.startswith(a.sha.lower()): print(f'{a.file} is {h[:16]}, not {a.sha}: not taken.'); return 1
    if not real: print('The target must begin with GAME/ or DOCS/.'); return 1
    w = next((x for x in s['files'] if x['target'].lower() == a.target.lower()), None); here = sha_or_missing(real)
    if w is None:   # a file both sets had alike so far: the series keeps the listed one
        listed = (read_json(store('list.json')) or {'files': {}})['files'].get(a.target); w = dict(target=a.target, played=part[0] == 'DOCS', own=dict(absent=True, note=''))
        if listed is None:
            if here not in ('missing', h) and part[0] == 'GAME': print(a.target + ' is in the game\'s folder but not in the list, and is not this file: not taken, look at it first.'); return 1
            w['series'] = dict(absent=True, note='not there in the series')
        else:
            if sha_or_missing(kept('series', a.target, listed['sha256'])) != listed['sha256']:
                if here != listed['sha256']: print(a.target + ' in the game\'s folder is not the listed one, and there is no copy of that: not taken, look at it first.'); return 1
                keep('series', a.target, real, here)
            w['series'] = dict(sha256=listed['sha256'], source=a.target, note='as in the list')
            keep('own', a.target, kept('series', a.target, listed['sha256']), listed['sha256']); w['own'] = dict(sha256=listed['sha256'], source=a.target, note='as in the list')
        s['files'].append(w)
    if mine_in and w['played'] and 'instead_of' not in w['own'] and here != want(w['own']): own_takes(s, w, here, 'as I play, before a handed one')
    keep('own', w['target'], a.file, h); e = dict(sha256=h, source=a.file, note=a.commit, earlier=w['own'].get('earlier', []) + [x for x in [want(w['own'])] if x not in ('missing', h)])
    if mine_in and here != h: e['instead_of'] = w['own'].get('instead_of', here)
    w['own'] = e; write_json(store('sets.json'), s); log(f'own set takes {w["target"]} {h[:16]} {a.commit}')
    print(f'My own set has {w["target"]} {h[:16]} now; it goes into the game with: modset.py use own'); return 0


def note(a):
    """the last check, written into the run's own folder; for a new run, once its folder is there. A check older than --checked-since is not this one: then 'not compared' is written"""
    last = read_json(store('last-check.json')); t = time.time()
    if last is None or last['set'] != 'series' or last['began'] < a.checked_since: last = dict(at=time.strftime('%Y-%m-%d %H:%M:%S'), set=state(), fingerprint='', differences=['NOT COMPARED: the comparison did not come to an end'])
    while True:
        run = current_run(); setup = os.path.join(run, 'setup.json') if run else ''
        if setup and os.path.isfile(setup) and (a.when != 'start' or os.path.getmtime(setup) >= a.since): break
        if time.time() - t >= a.wait or not os.path.isdir(ROOTS['STORE']): print('No run folder to write into.'); return 1
        time.sleep(5)
    f = os.path.join(run, 'modset.json'); o = read_json(f, []); o.append(dict(last, when=a.when)); write_json(f, o)
    log(f'{a.when} of {os.path.basename(run)}: {last["set"]} {last["fingerprint"]}, {len(last["differences"])} difference(s)'); print('Noted in', os.path.basename(run)); return 0


def show(a):
    s = sets(); u = read_json(store('in-use.json')) or {}; print('In:', u.get('set', '?'), 'since', u.get('since', '?'))
    for w in s['files']:
        print(f"  {w['target']}{' (changes as I play)' if w['played'] else ''}\n      in the game {sha_or_missing(path(w['target']))[:16]} | series {want(w['series'])[:16]} ({w['series']['note']}) | own {want(w['own'])[:16]} ({w['own']['note']}){' waits for the next `use own`' if 'instead_of' in w['own'] else ''}")
    if s.get('claude'): print('  Claude Code for the series:', s['claude']['version'])
    return 0


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__.split('\n')[0]); p.add_argument('--roots', help='other folders, for a trial on a copy (json)')
    c = p.add_subparsers(dest='what', required=True)
    c.add_parser('init'); c.add_parser('show'); x = c.add_parser('list'); x.add_argument('--again', action='store_true'); x.add_argument('--because', default='')
    x = c.add_parser('use'); x.add_argument('set', choices=['series', 'own']); x.add_argument('--dry-run', action='store_true'); x.add_argument('--when-closed', type=float, default=0, metavar='SECONDS', help='wait this long for the game to be closed and the run to end'); x.add_argument('--caller', type=int, default=0, help='the series.ps1 that asks, by its process number'); x.add_argument('--put-aside', action='store_true', help='a build of neither set in the game is kept aside instead of stopping'); x.add_argument('--assume-closed', action='store_true', help='only with --roots')
    x = c.add_parser('check'); x.add_argument('set', choices=['series', 'own']); x.add_argument('--planned', action='store_true', help='as if the set were in'); x.add_argument('--instructions', choices=['doctrine', 'facts']); x.add_argument('--resume', action='store_true'); x.add_argument('--resume-from', default=''); x.add_argument('--module', action='store_true', help="the series' own module in the game too (after a run)")
    x = c.add_parser('take'); x.add_argument('file'); x.add_argument('--target', required=True); x.add_argument('--sha', required=True); x.add_argument('--commit', default='')
    x = c.add_parser('note'); x.add_argument('when', choices=['start', 'resume', 'end']); x.add_argument('--since', type=float, default=0); x.add_argument('--checked-since', type=float, default=0); x.add_argument('--wait', type=float, default=0)
    a = p.parse_args(argv)
    if a.roots:
        with open(a.roots, encoding='utf-8') as f: ROOTS.update(json.load(f))
    elif getattr(a, 'assume_closed', False): p.error('--assume-closed goes only with --roots')
    if a.what in ('init', 'list'):
        with alone(): return {'init': init, 'list': make_list}[a.what](a) or 0
    return {'show': show, 'use': use, 'check': check, 'take': take, 'note': note}[a.what](a) or 0


if __name__ == '__main__':
    if hasattr(sys.stdout, 'reconfigure'): sys.stdout.reconfigure(encoding='utf-8', errors='replace')
    sys.exit(main())
