"""Tests of series.ps1 and arm.ps1 on made-up folders, above all their exit codes: python -I tests/modset/test_scripts.py"""
import ctypes, os, shutil, subprocess, sys, tempfile, time, unittest
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from made_up import *

SETUP = r'''param([string]$Workspace, [string]$Instructions)
if ($env:MADEUP_SETUP) { exit [int]$env:MADEUP_SETUP }
$from = Join-Path (Split-Path -Parent $PSScriptRoot) 'agent'; if ($Instructions -eq 'facts') { $from = Join-Path $from 'facts-only' }
foreach ($n in 'warroom-system', 'warroom-continuous', 'warroom-files') { [IO.File]::WriteAllText("$Workspace\$n.md", [IO.File]::ReadAllText("$from\$n.template.md").Replace(' X', ' Arnor')) }
$f = "$Workspace\warroom.txt"; [IO.File]::WriteAllText($f, ([IO.File]::ReadAllText($f) -replace 'chances_page = \w+', ('chances_page = ' + $(if ($Instructions -eq 'facts') { 'off' } else { 'on' }))))
'''
OVERNIGHT = r'''$b = $env:MADEUP_BASE; New-Item -ItemType Directory -Force "$b\RECORDS\runs\R1-C2" | Out-Null; [IO.File]::WriteAllText("$b\RECORDS\runs\R1-C2\run.json", '{"status":"running"}')
$chances = if ([IO.File]::ReadAllText("$b\KINGDOM\warroom.txt") -match 'chances_page = on') { 'on' } else { 'off' }
if ($args -notcontains '-Resume') { [IO.File]::WriteAllText("$b\RECORDS\runs\R1-C2\setup.json", '{"agents":[{"realm":"new_kingdom","war_room":{"chances_page":"' + $chances + '"}}]}'); [IO.File]::WriteAllText("$b\RECORDS\runs\current.txt", 'R1-C2') }
Copy-Item "$b\SERIES\build\Modules\BannerlordAgents" "$b\GAME\Modules\BannerlordAgents" -Recurse -Force
[IO.File]::WriteAllText("$b\played.txt", [IO.File]::ReadAllText("$b\GAME\Modules\Fix\bin\Fix.dll") + '|' + ($args -join ' '))
if ($env:MADEUP_CHANGE) { [IO.File]::WriteAllText("$b\$($env:MADEUP_CHANGE)", 'by the run') }
if ($env:MADEUP_BREAK) { Remove-Item "$b\STORE\list.json" }
'a line of the run'; exit [int]$env:MADEUP_CODE
'''


class Scripts(MadeUp):
    more = {'SERIES/scripts/overnight.ps1': OVERNIGHT, 'SERIES/scripts/setup-agent.ps1': SETUP, 'SERIES/build/Modules/BannerlordAgents/bin/Win64_Shipping_Client/BannerlordAgents.dll': 'a', 'SERIES/build/Modules/BannerlordAgents/SubModule.xml': '<Version value="v0"/>',
            'SERIES/src/BannerlordAgents.WarRoom/bin/Release/net8.0-windows/WarRoom.exe': 'w', 'SERIES/scripts/other.txt': 'x'}
    def before_the_list(self):
        git = ['git', '-C', m.ROOTS['SERIES'], '-c', 'user.name=t', '-c', 'user.email=t@t', '-c', 'core.autocrlf=false']
        for a in (['init', '-q'], ['add', '-A'], ['commit', '-qm', 'x']): subprocess.run(git + a, check=True, capture_output=True)
        self.repo = os.path.join(self.tmp.name, 'repo', 'scripts'); os.makedirs(self.repo)
        for f in ('series.ps1', 'arm.ps1', 'modset.py'): shutil.copy(os.path.join(SCRIPTS, f), self.repo)
        for f, x in {'agents.ps1': 'exit 0', 'tooling.ps1': 'if ($env:MADEUP_TOOLS) { exit [int]$env:MADEUP_TOOLS }; [IO.File]::WriteAllText("$env:MADEUP_BASE\\tools.txt", "$args"); exit 0', 'run-on.ps1': "function Get-OtherRun { if ($env:MADEUP_ON) { 'overnight.ps1' } }"}.items():
            with open(os.path.join(self.repo, f), 'w') as s: s.write(x + '\n')
    def script(self, name, *a, code=0, **env):
        e = {**os.environ, 'MADEUP_BASE': self.tmp.name, 'MADEUP_CODE': '0', 'LOCALAPPDATA': os.path.join(self.tmp.name, 'local'), **env}
        p = subprocess.run(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', os.path.join(self.repo, name), *a, '-Roots', self.roots], capture_output=True, text=True, errors='replace', env=e)
        self.assertEqual(p.returncode, code, p.stdout[-3000:] + p.stderr[-2000:]); return p.stdout
    def series(self, *a, code=0, **env): return self.script('series.ps1', '-Copy', m.ROOTS['SERIES'], '-Kingdom', m.ROOTS['KINGDOM'], *a, code=code, **env)
    def played(self):
        f = os.path.join(self.tmp.name, 'played.txt'); return m.text_of(f) if os.path.exists(f) else None
    def mine_again(self): self.assertEqual((self.set_in(), self.read(DLL), self.read(SIZE)), ('own', 'bow', '3600')); self.assertIn('claude_path = \r\n', self.read(WARROOM)); self.run_('check', 'own')
    def notes(self): return [(x['when'], x['set'], x['differences']) for x in m.read_json(m.path('RECORDS/runs/R1-C2/modset.json'), [])]


class Series(Scripts):
    def test_a_run_from_start_to_end(self):
        out = self.series('-Instructions', 'doctrine', '-Days', '200'); self.assertIn('a line of the run', out); self.assertTrue(self.played().startswith('frozen|-Arms C2 -Days 200 -Maps on -DangerPage off'), self.played()); self.mine_again()
        t = time.time()
        while len(self.notes()) < 2 and time.time() - t < 15: time.sleep(.5)
        self.assertEqual(sorted(self.notes()), [('end', 'series', []), ('start', 'series', [])])
    def test_the_runs_own_code_comes_through(self): self.series('-Instructions', 'facts', code=4, MADEUP_CODE='4'); self.mine_again()
    def test_the_reminder_at_the_end(self): self.assertIn('BEFORE MY OWN GAME: arm.ps1 -Arm A', self.series('-Instructions', 'facts'))   # second reading 2
    def test_a_run_that_leaves_the_game_open(self):   # second reading 1: refused because the game is open, so a program of its own waits
        f = os.path.join(self.repo, 'modset.py'); os.rename(f, os.path.join(self.repo, 'real.py')); log = os.path.join(self.tmp.name, 'asked.txt')
        with open(f, 'w') as s: s.write("import runpy, sys, os\nh = os.path.dirname(os.path.abspath(__file__)); open(%r, 'a').write(' '.join(sys.argv[3:]) + '\\n')\nif 'own' in sys.argv and '--when-closed' not in sys.argv: print('The game is open.'); sys.exit(2)\nif '--when-closed' in sys.argv: sys.argv.append('--assume-closed')\nrunpy.run_path(os.path.join(h, 'real.py'), run_name='__main__')\n" % log)
        self.assertIn('go back in by themselves', self.series('-Instructions', 'facts', code=3, MADEUP_CODE='3')); t = time.time()
        while self.set_in() != 'own' and time.time() - t < 20: time.sleep(.5)
        self.assertIn('use own --when-closed 172800', m.text_of(log)); self.assertEqual((self.set_in(), self.read(DLL)), ('own', 'bow'))
    def test_what_changed_under_the_run_is_noted(self):
        self.series('-Instructions', 'facts', MADEUP_CHANGE='GAME\\Modules\\Big\\data.xml'); self.assertTrue(any(w == 'end' and 'data.xml' in str(d) for w, _, d in self.notes()), self.notes()); self.mine_again()
    def test_our_module_changed_under_the_run(self):   # third reading A
        self.series('-Instructions', 'facts', MADEUP_CHANGE='GAME\\Modules\\BannerlordAgents\\bin\\Win64_Shipping_Client\\BannerlordAgents.dll'); self.assertTrue(any(w == 'end' and "series' module" in str(d) for w, _, d in self.notes()), self.notes())
    def test_an_end_that_could_not_be_compared(self):
        self.series('-Instructions', 'facts', MADEUP_BREAK='1'); self.assertTrue(any(w == 'end' and 'NOT COMPARED' in str(d) for w, _, d in self.notes()), self.notes()); self.assertEqual(self.read(DLL), 'bow')
    def test_my_settings_come_back(self): self.use('own'); self.write(SIZE, '4000'); self.write(CRUSH, 'off'); self.series('-Instructions', 'facts', MADEUP_CHANGE='DOCS\\Configs\\ImprovedGarrisons\\Saves\\GlobalSettings.bin'); self.assertEqual((self.read(SIZE), self.read(CRUSH), self.read(SHARED), self.read(DLL)), ('4000', 'off', 'mine', 'bow'))


class Refusals(Scripts):
    def test_one_difference(self): self.write('GAME/Modules/Big/data.xml', '<b/>'); self.assertIn('data.xml', self.series('-Instructions', 'facts', code=3)); self.assertIsNone(self.played()); self.mine_again()
    def test_another_pace_of_the_map(self): self.write('RECORDS/settings.txt', 'memory_tidy = on\nmap_speed = 1\n'); self.assertIn('map_speed = 1', self.series('-Instructions', 'facts', code=3)); self.assertIsNone(self.played()); self.mine_again()
    def test_a_build_of_neither_set(self): self.write(DLL, 'neither'); self.series('-Instructions', 'facts', code=3); self.assertIsNone(self.played()); self.assertEqual((self.read(DLL), self.set_in()), ('neither', 'own'))
    def test_without_instructions(self):
        for a in ([], ['-Resume']): self.assertIn('Say which instructions', self.series(*a, code=1)); self.assertIsNone(self.played())
    def test_another_arm(self): self.series('-Instructions', 'facts', '-Arms', 'C1', code=1); self.assertIsNone(self.played())
    def test_setup_that_fails(self): self.series('-Instructions', 'facts', code=1, MADEUP_SETUP='7'); self.assertIsNone(self.played()); self.assertEqual((self.set_in(), self.read(DLL)), ('own', 'bow'))
    def test_a_file_held_open(self):
        with open(m.path(SIZE), 'rb'): self.series('-Instructions', 'facts', code=3)
        self.assertIsNone(self.played()); self.use('own'); self.mine_again()
    def test_my_own_not_back(self):
        self.use('own'); m.open_write(m.kept('own', DLL, m.sha(m.path(DLL))), b'broken'); self.assertIn('NOT back', self.series('-Instructions', 'facts', code=5)); self.assertIsNotNone(self.played())


class Resumes(Scripts):
    def setUp(self): super().setUp(); self.series('-Instructions', 'doctrine', code=4, MADEUP_CODE='4'); os.remove(os.path.join(self.tmp.name, 'played.txt'))
    def test_with_its_own(self): self.series('-Resume', '-Instructions', 'doctrine'); self.assertIn('-Resume', self.played()); self.mine_again()
    def test_with_the_others(self):
        before = self.read('KINGDOM/warroom-system.md'); self.assertIn('was started on the doctrine', self.series('-Resume', '-Instructions', 'facts', code=3)); self.assertIsNone(self.played()); self.assertEqual(self.read('KINGDOM/warroom-system.md'), before); self.mine_again()
    def test_after_a_facts_run_between(self): self.write('KINGDOM/warroom-system.md', TEXTS['facts'].replace(' X', ' Arnor')); self.series('-Resume', '-Instructions', 'doctrine'); self.assertIn('DOCTRINE', self.read('KINGDOM/warroom-system.md')); self.assertIsNotNone(self.played())
    def test_from_another_runs_save(self): self.assertIn('is not a save of', self.series('-Resume', '-ResumeFrom', 'TEST KEPT C2 R9-C2 d160', '-Instructions', 'doctrine', code=3)); self.assertIsNone(self.played())
    def test_dry_run(self):
        self.assertIn('Dry run', self.series('-DryRun', '-Instructions', 'doctrine', '-Resume')); self.series('-DryRun', '-Instructions', 'facts', '-Resume', code=3); self.write('GAME/Modules/Big/data.xml', '<b/>'); self.series('-DryRun', '-Instructions', 'doctrine', code=3); self.assertIsNone(self.played()); self.assertEqual(self.read(DLL), 'bow')


class Arm(Scripts):
    def arm(self, *a, code=0, **env):
        f = []
        for n in ('Orcs', 'DolGuldur', 'RhunFolder', 'Lieutenant', 'Kingdom'): d = os.path.join(self.tmp.name, 'agents', n); os.makedirs(d, exist_ok=True); m.open_write(os.path.join(d, 'agent.txt'), b'mode = off\r\n'); f += ['-' + n, d]
        return self.script('arm.ps1', '-Arm', *a, *f, code=code, **env)
    def mode(self): return m.text_of(os.path.join(self.tmp.name, 'agents', 'Lieutenant', 'agent.txt')).strip()
    def test_my_game_gets_my_own(self): self.use('series'); self.arm('A'); self.mine_again(); self.assertEqual(self.mode(), 'mode = live')
    def test_not_armed_without_it(self): self.use('series'); self.write(DLL, 'neither'); self.assertIn('belongs to neither set', self.arm('A', code=1)); self.assertEqual((self.read(DLL), self.mode()), ('neither', 'mode = off'))
    def tools(self): return os.path.exists(os.path.join(self.tmp.name, 'tools.txt'))
    def test_while_a_run_is_on(self):   # third reading A: nothing at all is touched
        self.use('series'); self.assertIn('a test run is on (overnight.ps1)', self.arm('A', code=2, MADEUP_ON='1')); self.assertEqual((self.set_in(), self.read(DLL), self.mode(), self.tools()), ('series', 'frozen', 'mode = off', False))
    def test_the_mods_before_the_tools(self): self.use('series'); self.write(DLL, 'neither'); self.arm('A', code=1); self.assertFalse(self.tools()); self.write(DLL, 'frozen'); self.arm('A'); self.assertTrue(self.tools())
    def test_tools_that_do_not_go_in(self): self.use('series'); self.arm('A', code=2, MADEUP_TOOLS='2'); self.assertEqual(self.mode(), 'mode = off')
    def test_the_c_arms_keep_what_is_in(self): self.use('series'); self.arm('C2'); self.assertEqual((self.set_in(), self.read(DLL)), ('series', 'frozen'))
    def test_the_series_by_name(self): self.arm('C2', '-ModSet', 'series', code=0); self.assertEqual(self.set_in(), 'series')



class Tools(unittest.TestCase):   # third reading A
    def seen(self, me, *programs):
        rows = ','.join("[pscustomobject]@{ProcessId=%d;ParentProcessId=%d;Name='%s';CommandLine='%s'}" % p for p in programs)
        return subprocess.run(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', f". '{os.path.join(SCRIPTS, 'run-on.ps1')}'; (Get-OtherRun -Programs @({rows}) -Me {me}) -join ','"], capture_output=True, text=True).stdout.strip()
    def test_who_is_a_run(self):
        ps = lambda i, up, line: (i, up, 'powershell.exe', line); run = (ps(1, 0, 'powershell -File C:\\r\\series.ps1 -Arms C2'), ps(2, 1, 'powershell -File "C:\\a b\\overnight.ps1"'), ps(3, 2, 'powershell -NoProfile -File C:\\c\\arm.ps1'), ps(4, 3, 'powershell -File C:\\c\\tooling.ps1'))
        self.assertEqual(self.seen(9, *run, ps(9, 8, 'powershell -File C:\\r\\arm.ps1 -Arm A')), 'overnight.ps1,series.ps1'); self.assertEqual(self.seen(4, *run), ''); self.assertEqual(self.seen(9, ps(9, 9, 'x'), ps(5, 9, 'powershell -File watch.ps1 -Of C:\\c\\overnight.ps1'), (6, 9, 'notepad.exe', 'notepad -File overnight.ps1'), ps(7, 9, 'powershell -File C:\\start-series.ps1'), ps(8, 9, 'powershell -File C:\\series.ps1 -DryRun')), '')
    def put(self, f, x):
        os.makedirs(os.path.dirname(f), exist_ok=True)
        with open(f, 'w', newline='') as h: h.write(x)
    def tooling(self, b, on, open_rooms=()):
        r = os.path.join(b, 'repo'); s = os.path.join(r, 'scripts'); g = os.path.join(b, 'game', 'Modules', 'BannerlordAgents'); put = self.put
        put(os.path.join(s, 'run-on.ps1'), "function Get-OtherRun { if ($env:MADEUP_ON) { 'series.ps1' } }\nfunction Get-Process { Microsoft.PowerShell.Management\\Get-Process @args | Where-Object { $_.ProcessName -notmatch '^(Bannerlord|TaleWorlds)' } }")   # the real game may be open while the tests run
        put(os.path.join(s, 'agents.ps1'), ''); shutil.copy(os.path.join(SCRIPTS, 'tooling.ps1'), s)
        put(os.path.join(r, 'build/Modules/BannerlordAgents/SubModule.xml'), '<Version value="v9"/>'); put(os.path.join(r, 'build/Modules/BannerlordAgents/bin/Win64_Shipping_Client/BannerlordAgents.dll'), 'play'); put(os.path.join(r, 'src/BannerlordAgents.WarRoom/bin/Release/net8.0-windows/WarRoom.exe'), 'w'); put(os.path.join(g, 'SubModule.xml'), 'frozen'); put(os.path.join(b, 'local/BannerlordAgents/settings.txt'), 'war_room = x\n')
        rooms = []
        for f in open_rooms:
            os.makedirs(os.path.join(b, f), exist_ok=True); shutil.copy(r'C:\Windows\System32\PING.EXE', os.path.join(b, f, 'BattleRoom.exe')); rooms.append(subprocess.Popen([os.path.join(b, f, 'BattleRoom.exe'), '-n', '60', '127.0.0.1'], stdout=subprocess.DEVNULL)); self.addCleanup(rooms[-1].kill)
        p = self.use(b, on)
        return p, m.text_of(os.path.join(g, 'SubModule.xml')), m.text_of(os.path.join(b, 'local/BannerlordAgents/settings.txt')), [r.poll() is None for r in rooms], os.listdir(g)
    def use(self, b, on=''):
        return subprocess.run(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', os.path.join(b, 'repo', 'scripts', 'tooling.ps1'), '-Use', 'fixed', '-NoRestart', '-GameDir', os.path.join(b, 'game')], capture_output=True, text=True, timeout=100, env={**os.environ, 'LOCALAPPDATA': os.path.join(b, 'local'), 'MADEUP_ON': on})
    def test_a_battle_room_rebuilt_alone(self):
        with tempfile.TemporaryDirectory(prefix='tooling-', ignore_cleanup_errors=True) as b:
            of_set, in_game = (os.path.join(b, f, 'BannerlordAgents', 'BattleRoom', 'BattleRoom.dll') for f in ('repo/build/Modules', 'game/Modules')); seen = []
            self.assertEqual(self.tooling(b, '')[0].returncode, 0)
            def go(): p = self.use(b); seen.append((p.returncode, 'Already in use' in p.stdout, 'Now in use' in p.stdout, m.text_of(in_game) if os.path.exists(in_game) else None))
            go(); self.put(of_set, 'room 1'); go(); go(); self.put(of_set, 'room 2'); go(); go(); os.remove(of_set); go(); go()
            already, now = (0, True, False), (0, False, True)
            self.assertEqual(seen, [(*already, None), (*now, 'room 1'), (*already, 'room 1'), (*now, 'room 2'), (*already, 'room 2'), (*now, None), (*already, None)])
    def test_a_file_held_open(self):
        with tempfile.TemporaryDirectory(prefix='tooling-', ignore_cleanup_errors=True) as b:
            of_set, in_game = (os.path.join(b, f, 'BannerlordAgents', 'probe', 'held.txt') for f in ('repo/build/Modules', 'game/Modules')); mark = os.path.join(b, 'local/BannerlordAgents/tooling-unfinished.txt')
            self.put(of_set, 'new and longer'); self.put(in_game, 'old'); k = ctypes.WinDLL('kernel32'); k.CreateFileW.restype = ctypes.c_void_p; k.CloseHandle.argtypes = [ctypes.c_void_p]
            h = k.CreateFileW(in_game, 0x80000000, 0, None, 3, 0, None); self.assertNotEqual(h, ctypes.c_void_p(-1).value)   # held, shared with nobody
            try: t = time.time(); p = self.tooling(b, '')[0]; took = time.time() - t
            finally: k.CloseHandle(h)
            self.assertEqual(p.returncode, 1, p.stdout + p.stderr); self.assertIn('Copy failed', p.stdout); self.assertIn('held.txt', p.stdout); self.assertNotIn('Now in use', p.stdout); self.assertLess(took, 60); self.assertTrue(os.path.exists(mark))
            self.put(os.path.join(b, 'local/BannerlordAgents/tooling.txt'), 'tooling = fixed\n'); self.put(os.path.join(b, 'local/BannerlordAgents/settings.txt'), 'war_room = ' + os.path.join(b, 'repo', *'src BannerlordAgents.WarRoom bin Release net8.0-windows WarRoom.exe'.split()) + '\n')   # both dlls are in and the choice stood already: only the mark tells
            p = self.use(b); self.assertIn('Now in use', p.stdout, p.stdout + p.stderr); self.assertEqual((m.text_of(in_game), os.path.exists(mark)), ('new and longer', False)); self.assertIn('Already in use', self.use(b).stdout)
    def test_tooling_leaves_a_run_alone(self):
        with tempfile.TemporaryDirectory(prefix='tooling-', ignore_cleanup_errors=True) as b:
            p, module, settings, rooms, _ = self.tooling(b, '1', ['game/Modules/BannerlordAgents/battle'])
            self.assertEqual(p.returncode, 2, p.stdout + p.stderr); self.assertIn('A test run is on (series.ps1)', p.stdout); self.assertEqual((module, settings, rooms), ('frozen', 'war_room = x\n', [True]))
    def test_a_battle_room_left_open(self):
        with tempfile.TemporaryDirectory(prefix='tooling-', ignore_cleanup_errors=True) as b:
            p, module, settings, rooms, files = self.tooling(b, '', ['game/Modules/BannerlordAgents/battle', 'elsewhere'])
            self.assertEqual(p.returncode, 0, p.stdout + p.stderr); self.assertIn('Ended 1 battle room', p.stdout); self.assertIn('v9', module); self.assertEqual((rooms, sorted(files)), ([False, True], ['SubModule.xml', 'bin']))


if __name__ == '__main__': unittest.main()
