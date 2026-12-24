"""The made-up folders the tests of scripts/modset.py, series.ps1 and arm.ps1 work on. Never the game's."""
import contextlib, io, json, os, sys, tempfile, unittest
sys.dont_write_bytecode = True
SCRIPTS = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'scripts')
sys.path.insert(0, SCRIPTS)
import modset as m

LAUNCHER = '<UserData><SingleplayerData><ModDatas>{}</ModDatas></SingleplayerData></UserData>'
MOD = '<UserModData><Id>{}</Id><LastKnownVersion>{}</LastKnownVersion><IsSelected>{}</IsSelected></UserModData>'
DLL = 'GAME/Modules/Fix/bin/Fix.dll'; SIZE = 'DOCS/TFAOMFixes/battle_size.txt'; SHARED = 'DOCS/Configs/ImprovedGarrisons/Saves/GlobalSettings.bin'; CUT = 'DOCS/TFAOMFixes/cut_through.txt'
CRUSH = 'DOCS/TFAOMFixes/crush.txt'; SAVE = 'DOCS/Game Saves/' + m.START_SAVE + '.sav'; WARROOM = 'KINGDOM/warroom.txt'
TEXTS = {'doctrine': '# War council of X\nYou are the war council of X, in a live campaign.\nDOCTRINE\n', 'facts': '# War council of X\nYou are the war council of X, in a live campaign.\nFACTS\n'}
FILES = {'GAME/Modules/Fix/SubModule.xml': '<Module><Id value="Fix"/></Module>', DLL: 'bow', 'GAME/Modules/Fix/a.log': 'x', 'GAME/Modules/Big/SubModule.xml': '<Module><Id value="Big Mod"/></Module>',
         'GAME/Modules/Big/scene.tpac': 'p' * 5000, 'GAME/Modules/Big/data.xml': '<a/>', 'GAME/Modules/Not/SubModule.xml': '<Module><Id value="Not"/></Module>', 'GAME/Modules/Not/x.xml': 'n',
         'GAME/bin/Win64_Shipping_Client/game.exe': 'g', SIZE: '3600', SHARED: 'mine', CUT: 'on|3', 'DOCS/TFAOMFixes/pss_log.txt': 'log', CRUSH: 'on', SAVE: 'the start',
         'DOCS/Configs/BannerlordConfig.txt': 'BattleSize=6\nLatestSaveGameName=a\n', 'RECORDS/settings.txt': '# x\nmemory_tidy = on\nmap_speed = 0.5\n', 'STEAMAPPS/appmanifest_261550.acf': '"AppState"\n{\n "buildid" "1"\n "BetaKey" "v1"\n}\n',
         WARROOM: 'model = claude-opus-5-5\r\nclaude_path = \r\nchances_page = off\r\n', 'KINGDOM/agent.txt': 'realm = new_kingdom\nmode = live\n', 'KINGDOM/chronicler-system.md': 'c', 'KINGDOM/warroom-news.md': 'n',
         'KINGDOM/warroom-system.md': TEXTS['facts'].replace(' X', ' Arnor'), 'KINGDOM/warroom-continuous.md': 'facts, c', 'KINGDOM/warroom-files.md': 'facts, f',
         'SERIES/agent/warroom-system.template.md': TEXTS['doctrine'], 'SERIES/agent/warroom-continuous.template.md': 'doctrine, c', 'SERIES/agent/warroom-files.template.md': 'doctrine, f',
         'SERIES/agent/facts-only/warroom-system.template.md': TEXTS['facts'], 'SERIES/agent/facts-only/warroom-continuous.template.md': 'facts, c', 'SERIES/agent/facts-only/warroom-files.template.md': 'facts, f',
         'ARCHIVE/old.dll': 'frozen', 'ARCHIVE/old_size.txt': '5000', 'ARCHIVE/new.dll': 'newer', 'ARCHIVE/newest.dll': 'newest', 'EXTENSIONS/' + m.CLAUDE: 'claude'}


class MadeUp(unittest.TestCase):
    more = {}
    def before_the_list(self): pass

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix='modset-', ignore_cleanup_errors=True); self.keep = (dict(m.ROOTS), m.SWAPS, m.BIG, m.game_open, m.run_on, m.subprocess.run)
        roots = {k: os.path.join(self.tmp.name, k) for k in m.ROOTS}; self.roots = os.path.join(self.tmp.name, 'roots.json')
        with open(self.roots, 'w') as f: json.dump(roots, f)
        m.ROOTS.update(roots); m.BIG = 1000
        for f, x in {**FILES, **self.more}.items(): self.write(f, x)
        self.before_the_list()
        self.launcher('Fix', 'Big Mod', 'BannerlordAgents')
        m.SWAPS = [dict(target=DLL, played=False, series=('ARCHIVE/old.dll', '', 'frozen'), own=('', '', 'mine')), dict(target=SIZE, played=True, series=('ARCHIVE/old_size.txt', '', 'frozen'), own=('', '', 'mine')),
                   dict(target=CUT, played=True, series=('', '', 'frozen'), own=('text:on|3|chosen', '', 'for the newer build')), dict(target=SHARED, played=True, series=('', '', 'not of Dec 17'), own=('', '', 'as I play'))]
        self.run_('init'); self.run_('list')

    def tearDown(self):
        m.ROOTS.update(self.keep[0]); m.SWAPS, m.BIG, m.game_open, m.run_on, m.subprocess.run = self.keep[1:]; self.tmp.cleanup()

    def write(self, f, x):
        p = m.path(f); os.makedirs(os.path.dirname(p), exist_ok=True)
        with open(p, 'wb') as s: s.write(x.encode())
    def read(self, f): return m.bytes_of(m.path(f)).decode()
    def there(self, f): return os.path.exists(m.path(f))
    def launcher(self, *ids, version='v1'): self.write('DOCS/Configs/LauncherData.xml', LAUNCHER.format(''.join(MOD.format(i, version if i == 'BannerlordAgents' else 'v1', 'true') for i in ids) + MOD.format('Not', 'v1', 'false')))
    def run_(self, *a, code=0):
        o = io.StringIO()
        with contextlib.redirect_stdout(o): got = m.main(['--roots', self.roots, *a])
        self.assertEqual(got, code, o.getvalue()); return o.getvalue()
    def use(self, which, *more, code=0): return self.run_('use', which, '--assume-closed', *more, code=code)
    def set_in(self): return m.state()
    def kept_texts(self): return [m.text_of(os.path.join(r, f)) for d in ('kept', 'own') for r, _, fs in os.walk(m.store(d)) for f in fs]
    def take(self, source, target, code=0): return self.run_('take', m.path(source), '--target', target, '--sha', m.sha(m.path(source)), '--commit', 'abc', code=code)
    def named(self, text, *more):
        out = self.run_('check', 'series', *more, code=1); lines = [l for l in out.splitlines() if l.startswith('DIFFERENT')]
        self.assertEqual(len(lines), 1, out); self.assertIn(text, lines[0])
