"""Tests of scripts/modset.py on made-up folders: python -I tests/modset/test_modset.py"""
import contextlib, io, json, os, sys, tempfile, time, unittest
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'scripts'))
import modset as m

LAUNCHER = '<UserData><SingleplayerData><ModDatas>{}</ModDatas></SingleplayerData></UserData>'
MOD = '<UserModData><Id>{}</Id><LastKnownVersion>v1</LastKnownVersion><IsSelected>{}</IsSelected></UserModData>'
DLL = 'GAME/Modules/Fix/bin/Fix.dll'; SIZE = 'DOCS/TFAOMFixes/battle_size.txt'; SHARED = 'DOCS/Configs/ImprovedGarrisons/Saves/GlobalSettings.bin'


class Sets(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix='modset-'); self.keep = (dict(m.ROOTS), m.SWAPS, m.BIG, m.game_open)
        roots = {k: os.path.join(self.tmp.name, k) for k in m.ROOTS}; self.roots = os.path.join(self.tmp.name, 'roots.json'); self.dump(roots); m.ROOTS.update(roots)
        m.BIG = 1000
        for f, x in {'GAME/Modules/Fix/SubModule.xml': '<Module><Id value="Fix"/></Module>', DLL: 'bow', 'GAME/Modules/Fix/a.log': 'x', 'GAME/Modules/Big/SubModule.xml': '<Module><Id value="Big"/></Module>',
                     'GAME/Modules/Big/scene.tpac': 'p' * 5000, 'GAME/Modules/Big/data.xml': '<a/>', 'GAME/Modules/Not/SubModule.xml': '<Module><Id value="Not"/></Module>', 'GAME/Modules/Not/x.xml': 'n',
                     'GAME/bin/Win64_Shipping_Client/game.exe': 'g', SIZE: '3600', SHARED: 'mine', 'DOCS/TFAOMFixes/pss_log.txt': 'log', 'DOCS/TFAOMFixes/crush.txt': 'on',
                     'DOCS/Configs/BannerlordConfig.txt': 'BattleSize=6\nLatestSaveGameName=a\n', 'RECORDS/settings.txt': '# x\nmemory_tidy = on\nmap_speed = 0.5\n',
                     'KINGDOM/warroom.txt': 'model = claude-opus-5-5\r\nclaude_path = \r\nchances_page = off\r\n', 'ARCHIVE/old.dll': 'frozen', 'ARCHIVE/old_size.txt': '5000', 'ARCHIVE/new.dll': 'newer',
                     'EXTENSIONS/' + m.CLAUDE: 'claude'}.items(): self.write(f, x)
        self.launcher('Fix', 'Big')
        m.SWAPS = [dict(target=DLL, played=False, series=('ARCHIVE/old.dll', '', 'frozen'), own=('', '', 'mine')), dict(target=SIZE, played=False, series=('ARCHIVE/old_size.txt', '', 'frozen'), own=('', '', 'mine')),
                   dict(target=SHARED, played=True, series=('', '', 'not of Dec 17'), own=('', '', 'as I play'))]
        self.run_('init'); self.run_('list')

    def dump(self, roots):
        with open(self.roots, 'w') as f: json.dump(roots, f)
    def tearDown(self): m.ROOTS.update(self.keep[0]); m.SWAPS, m.BIG, m.game_open = self.keep[1:]; self.tmp.cleanup()
    def write(self, f, x):
        p = m.path(f); os.makedirs(os.path.dirname(p), exist_ok=True)
        with open(p, 'wb') as s: s.write(x.encode())
    def read(self, f):
        with open(m.path(f), 'rb') as s: return s.read().decode()
    def launcher(self, *ids): self.write('DOCS/Configs/LauncherData.xml', LAUNCHER.format(''.join(MOD.format(i, 'true') for i in ids) + MOD.format('Not', 'false')))
    def run_(self, *a, code=0):
        o = io.StringIO()
        with contextlib.redirect_stdout(o): got = m.main(['--roots', self.roots, *a])
        self.assertEqual(got, code, o.getvalue()); return o.getvalue()
    def use(self, which, code=0): return self.run_('use', which, '--assume-closed', code=code)
    def named(self, text):
        out = self.run_('check', 'series', code=1); lines = [l for l in out.splitlines() if l.startswith('DIFFERENT')]
        self.assertEqual(len(lines), 1, out); self.assertIn(text, lines[0])

    def test_before_the_switch_the_series_is_refused_by_name(self):
        out = self.run_('check', 'series', code=1); self.assertIn('Fix.dll', out); self.assertIn('battle_size.txt', out); self.assertIn('claude_path', out); self.run_('check', 'series', '--planned')
    def test_series_in_and_right(self):
        self.use('series'); self.assertEqual((self.read(DLL), self.read(SIZE), self.read(SHARED)), ('frozen', '5000', 'mine')); self.run_('check', 'series')
        self.assertIn('claude_path = ' + m.pinned() + '\r\nchances', self.read('KINGDOM/warroom.txt'))
    def test_and_back(self):
        before = {f: self.read(f) for f in (DLL, SIZE, SHARED, 'KINGDOM/warroom.txt')}; self.use('series'); self.use('own'); self.assertEqual(before, {f: self.read(f) for f in before}); self.run_('check', 'own')
    def test_a_second_switch_changes_nothing(self): self.use('series'); self.assertIn('0 file(s) changed', self.use('series'))
    def test_what_i_changed_in_play_is_kept_as_mine(self):
        self.use('own'); self.write(SHARED, 'mine, newer'); self.use('series'); self.assertEqual(self.read(SHARED), 'mine'); self.use('own'); self.assertEqual(self.read(SHARED), 'mine, newer')
    def test_what_a_run_wrote_is_never_taken_as_mine(self):
        self.use('series'); self.write(SHARED, 'by the run'); self.named('GlobalSettings.bin'); self.use('series'); self.assertEqual(self.read(SHARED), 'mine'); self.run_('check', 'series')
        self.write(SHARED, 'by the run'); self.use('own'); self.assertEqual(self.read(SHARED), 'mine')
    def test_a_switch_cut_off_halfway(self):
        self.use('own'); self.write(SHARED, 'mine, newer'); self.use('series'); self.write(SHARED, 'by the run')
        for state in ('changing to own', 'changing to series'):
            m.write_json(m.store('in-use.json'), dict(set=state)); self.write(SHARED, 'by the run'); self.use('series'); self.assertEqual(self.read(SHARED), 'mine')
        self.use('own'); self.assertEqual(self.read(SHARED), 'mine, newer'); self.assertIn('by the run', [m.text_of(os.path.join(r, f)) for r, _, fs in os.walk(m.store('kept')) for f in fs])
    def test_a_file_of_neither_set_is_kept(self):
        self.write(DLL, 'neither'); self.assertIn('of neither set', self.use('series')); kept = [os.path.join(r, f) for r, _, fs in os.walk(m.store('kept')) for f in fs if f == 'Fix.dll']
        self.assertEqual(m.text_of(kept[0]), 'neither')
    def test_dry_run_changes_nothing(self): self.run_('use', 'series', '--dry-run'); self.assertEqual(self.read(DLL), 'bow'); self.assertFalse(os.path.exists(m.store('in-use.json')))
    def test_changed_same_size(self): self.use('series'); self.write('GAME/Modules/Big/data.xml', '<b/>'); self.named('data.xml')
    def test_changed_program(self): self.use('series'); self.write('GAME/bin/Win64_Shipping_Client/game.exe', 'h'); self.named('game.exe')
    def test_changed_setting(self): self.use('series'); self.write('DOCS/TFAOMFixes/crush.txt', 'off'); self.named('crush.txt')
    def test_new_file(self): self.use('series'); self.write('GAME/Modules/Fix/new.xml', 'x'); self.named('new: ')
    def test_missing_file(self): self.use('series'); os.remove(m.path('GAME/Modules/Big/data.xml')); self.named('missing: ')
    def test_big_file_newer_but_alike(self): self.use('series'); os.utime(m.path('GAME/Modules/Big/scene.tpac'), (1, 1)); self.run_('check', 'series')
    def test_big_file_changed(self): self.use('series'); self.write('GAME/Modules/Big/scene.tpac', 'q' * 5000); os.utime(m.path('GAME/Modules/Big/scene.tpac'), (1, 1)); self.named('scene.tpac')
    def test_ticked_order(self): self.use('series'); self.launcher('Big', 'Fix'); self.named('ticked')
    def test_another_mod_ticked(self): self.use('series'); self.launcher('Fix', 'Big', 'Not'); self.assertIn('ticked', self.run_('check', 'series', code=1))
    def test_our_settings(self): self.use('series'); self.write('RECORDS/settings.txt', 'memory_tidy = off\nmap_speed = 4\n'); self.named('memory_tidy')
    def test_a_setting_the_series_does_not_know(self):
        self.write('SERIES/src/BannerlordAgents/Settings.cs', 'case "memory_tidy": case "map_speed":'); self.use('series'); self.write('RECORDS/settings.txt', 'memory_tidy = on\nmap_speed = 0.5\nbattle_record = on\n'); self.run_('check', 'series')
        self.write('RECORDS/settings.txt', 'memory_tidy = off\nbattle_record = on\n'); self.named('memory_tidy')
    def test_logs_and_the_last_save_do_not_count(self):
        self.use('series'); self.write('GAME/Modules/Fix/a.log', 'more'); self.write('DOCS/TFAOMFixes/pss_log.txt', 'more'); self.write('DOCS/Configs/BannerlordConfig.txt', 'BattleSize=6\nLatestSaveGameName=b\n'); self.write('GAME/Modules/Not/x.xml', 'other')
        self.run_('check', 'series')
    def test_the_model_of_the_agent(self): self.use('series'); self.write('KINGDOM/warroom.txt', self.read('KINGDOM/warroom.txt').replace('opus-5-5', 'opus-5-6')); self.named('model')
    def test_a_damaged_set_is_refused(self): self.write('STORE/series/files/' + DLL, 'broken'); self.use('series', code=1); self.assertEqual(self.read(DLL), 'bow')
    def test_a_damaged_claude_is_refused(self):
        with open(m.pinned(), 'w') as f: f.write('x')
        self.use('series', code=1); self.assertEqual(self.read(DLL), 'bow')
    def test_the_open_game_is_refused(self): m.game_open = lambda: ['Bannerlord.exe']; self.assertIn('close it', self.run_('use', 'series', code=2)); self.assertEqual(self.read(DLL), 'bow')
    def test_take(self):
        h = m.sha(m.path('ARCHIVE/new.dll')); self.run_('take', m.path('ARCHIVE/new.dll'), '--target', DLL, '--sha', '0' * 16, code=1); self.run_('take', m.path('ARCHIVE/new.dll'), '--target', DLL, '--sha', h[:16], '--commit', 'abc')
        self.assertEqual(self.read(DLL), 'bow'); self.use('series'); self.assertEqual(self.read(DLL), 'frozen'); self.use('own'); self.assertEqual(self.read(DLL), 'newer')
    def test_take_a_file_both_had(self):
        h = m.sha(m.path('ARCHIVE/new.dll')); t = 'GAME/Modules/Big/data.xml'; self.run_('take', m.path('ARCHIVE/new.dll'), '--target', t, '--sha', h); self.use('own'); self.assertEqual(self.read(t), 'newer')
        self.run_('check', 'series', code=1); self.use('series'); self.assertEqual(self.read(t), '<a/>'); self.run_('check', 'series')
    def test_take_a_file_only_i_have(self):
        h = m.sha(m.path('ARCHIVE/new.dll')); t = 'GAME/Modules/Fix/extra.xml'; self.run_('take', m.path('ARCHIVE/new.dll'), '--target', t, '--sha', h); self.use('own'); self.assertEqual(self.read(t), 'newer')
        self.use('series'); self.assertFalse(os.path.exists(m.path(t))); self.run_('check', 'series')
    def test_take_a_file_my_own_mods_wrote(self):
        t = 'DOCS/TFAOMFixes/newer.txt'; self.use('own'); self.write(t, 'on'); self.assertIn('new: ' + t, self.run_('check', 'series', '--planned', code=1)); self.run_('take', m.path(t), '--target', t, '--sha', m.sha(m.path(t)))
        self.use('series'); self.assertFalse(os.path.exists(m.path(t))); self.run_('check', 'series'); self.use('own'); self.assertEqual(self.read(t), 'on')
        self.write('DOCS/TFAOMFixes/other.txt', 'a'); self.run_('take', m.path('ARCHIVE/new.dll'), '--target', 'DOCS/TFAOMFixes/other.txt', '--sha', m.sha(m.path('ARCHIVE/new.dll')), code=1)
    def test_the_fingerprint_stays_and_changes(self):
        mark = lambda out: out.split('fingerprint ')[1][:16]; planned = mark(self.run_('check', 'series', '--planned')); self.use('series'); a = mark(self.run_('check', 'series')); self.assertEqual(planned, a)
        self.write('DOCS/TFAOMFixes/crush.txt', 'of'); self.assertNotEqual(a, mark(self.run_('check', 'series', code=1)))
    def test_my_own_game_is_told_but_not_stopped(self): self.use('own'); self.write('GAME/Modules/Big/data.xml', '<c/>'); self.assertIn('note ', self.run_('check', 'own')); self.write(DLL, 'x'); self.run_('check', 'own', code=1)
    def test_note(self):
        self.use('series'); self.run_('check', 'series'); self.run_('note', 'start', code=1); self.write('RECORDS/runs/R1/setup.json', '{}'); self.write('RECORDS/runs/current.txt', 'R1\r\n')
        self.run_('note', 'start', '--since', str(time.time() + 60), code=1); self.run_('note', 'start', '--since', str(time.time() - 60)); self.run_('note', 'end'); o = m.read_json(m.path('RECORDS/runs/R1/modset.json'))
        self.assertEqual([(x['when'], x['set'], x['differences']) for x in o], [('start', 'series', []), ('end', 'series', [])])
    def test_the_list_is_not_made_twice(self):
        with self.assertRaises(SystemExit): self.run_('list')
        with self.assertRaises(SystemExit): self.run_('init')


if __name__ == '__main__': unittest.main()
