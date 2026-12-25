"""Tests of scripts/modset.py on made-up folders: python -I tests/modset/test_modset.py"""
import json, os, shutil, sys, threading, time, types, unittest
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from made_up import *


class Switching(MadeUp):
    def test_before_the_switch_the_series_is_refused_by_name(self):
        out = self.run_('check', 'series', code=1); self.assertIn('Fix.dll', out); self.assertIn('battle_size.txt', out); self.assertIn('claude_path', out); self.run_('check', 'series', '--planned')
    def test_series_in_and_right(self):
        self.use('series'); self.assertEqual((self.read(DLL), self.read(SIZE), self.read(SHARED), self.read(CUT)), ('frozen', '5000', 'mine', 'on|3')); self.run_('check', 'series')
        self.assertIn('claude_path = ' + m.pinned() + '\r\nchances', self.read(WARROOM))
    def test_and_back(self):
        self.use('own'); before = {f: self.read(f) for f in (DLL, SIZE, SHARED, CUT, WARROOM)}; self.use('series'); self.use('own'); self.assertEqual(before, {f: self.read(f) for f in before}); self.run_('check', 'own')
    def test_a_second_switch_changes_nothing(self): self.use('series'); self.assertIn(' 0 file(s) changed', self.use('series')); self.use('own'); self.assertIn(' 0 file(s) changed', self.use('own'))
    def test_dry_run_changes_nothing(self):
        self.write(CRUSH, 'off'); before = {os.path.join(r, f): m.sha(os.path.join(r, f)) for r, _, fs in os.walk(self.tmp.name) for f in fs}; self.run_('use', 'series', '--dry-run')
        self.assertEqual(before, {os.path.join(r, f): m.sha(os.path.join(r, f)) for r, _, fs in os.walk(self.tmp.name) for f in fs})
    def test_what_i_changed_in_play_is_kept_as_mine(self):
        self.use('own'); self.write(SHARED, 'mine, newer'); self.write(SIZE, '4000'); self.use('series'); self.assertEqual((self.read(SHARED), self.read(SIZE)), ('mine', '5000')); self.use('own'); self.assertEqual((self.read(SHARED), self.read(SIZE)), ('mine, newer', '4000'))
    def test_back_to_a_value_i_had_before(self):
        self.use('own')
        for x in ('4000', '3600'): self.write(SIZE, x); self.use('series'); self.use('own'); self.assertEqual(self.read(SIZE), x)
    def test_own_asked_for_while_own_is_in(self):   # review 1
        self.use('own'); self.write(SHARED, 'mine, newer'); self.take('ARCHIVE/new.dll', DLL); self.use('own'); self.assertEqual((self.read(SHARED), self.read(DLL)), ('mine, newer', 'newer')); self.run_('check', 'own')
        self.use('series'); self.use('own'); self.assertEqual(self.read(SHARED), 'mine, newer')
    def test_a_setting_both_sets_had_alike(self):   # review 4
        self.use('own'); self.write(CRUSH, 'off'); os.remove(m.path('DOCS/TFAOMFixes/cut_through.txt')); self.write('DOCS/TFAOMFixes/newer.txt', 'mine'); self.run_('check', 'series', '--planned')
        self.use('series'); self.assertEqual((self.read(CRUSH), self.read(CUT), self.there('DOCS/TFAOMFixes/newer.txt')), ('on', 'on|3', False)); self.run_('check', 'series')
        self.use('own'); self.assertEqual((self.read(CRUSH), self.there(CUT), self.read('DOCS/TFAOMFixes/newer.txt')), ('off', False, 'mine')); self.run_('check', 'own')
    def test_the_start_save_written_over(self): self.use('own'); self.write(SAVE, 'another'); self.use('series'); self.assertEqual(self.read(SAVE), 'the start'); self.run_('check', 'series'); self.use('own'); self.assertEqual(self.read(SAVE), 'another')
    def test_a_frozen_copy_gone_bad(self):
        self.write(CRUSH, 'off'); f = m.kept('series', CRUSH, m.read_json(m.store('list.json'))['files'][CRUSH]['sha256']); m.open_write(f, b'bad'); self.assertIn('cannot be put back', self.use('series', code=1)); self.assertEqual((self.read(CRUSH), self.set_in()), ('off', 'own'))
        self.assertIn('damaged', self.run_('check', 'series', '--planned', code=1)); self.assertIn('note: the series has no good copy', self.use('own')); self.assertEqual(self.read(CRUSH), 'off'); self.use('series', code=1)   # second reading 8: my own game is not held up by it
    def test_what_a_run_wrote_is_never_taken_as_mine(self):
        self.use('series'); self.write(SHARED, 'by the run'); self.named('GlobalSettings.bin'); self.use('series'); self.assertEqual(self.read(SHARED), 'mine'); self.run_('check', 'series')
        self.write(SHARED, 'by the run'); self.use('own'); self.assertEqual(self.read(SHARED), 'mine'); self.assertIn('by the run', self.kept_texts())
    def test_a_setting_alike_in_both_that_a_run_wrote(self):   # second reading 4
        self.use('series'); self.write(CRUSH, 'by the run'); self.write('DOCS/TFAOMFixes/run.txt', 'by the run'); os.remove(m.path(SAVE)); self.use('own'); self.assertEqual((self.read(CRUSH), self.there('DOCS/TFAOMFixes/run.txt'), self.read(SAVE)), ('on', False, 'the start')); self.assertEqual(self.kept_texts().count('by the run'), 2)
        self.use('series'); self.use('own'); self.assertEqual(self.read(CRUSH), 'on'); self.run_('check', 'own'); self.assertEqual(len(m.sets()['files']), 4)
    def test_and_before_a_resume(self): self.use('series'); self.write(CRUSH, 'by the run'); self.use('series'); self.run_('check', 'series')
    def test_a_build_handed_over_during_a_switch(self):   # second reading 5
        self.use('own'); real, done = m.put, []; h = m.sha(m.path('ARCHIVE/new.dll'))
        def slow(a, b):
            if not done: done.append(threading.Thread(target=lambda: m.take(types.SimpleNamespace(file=m.path('ARCHIVE/new.dll'), sha=h, target=DLL, commit='x')))); done[0].start(); time.sleep(1)
            real(a, b)
        m.put, m.LOCK_WAIT = slow, 20
        try: self.use('series'); done[0].join()
        finally: m.put = real
        self.use('own'); self.assertEqual(self.read(DLL), 'newer')
    def test_two_at_once(self):
        with m.alone():
            with self.assertRaises(SystemExit): self.use('series')
        self.assertEqual(self.read(DLL), 'bow')
    def test_documents_not_there(self):   # second reading 7
        self.use('own'); shutil.move(m.path('DOCS'), m.path('DOCS') + '-away')
        for which in ('series', 'own'): self.assertIn("can't be read", self.use(which, code=1))
        self.assertIn("can't be read", self.take('ARCHIVE/new.dll', DLL, code=1)); self.assertRaises(SystemExit, self.run_, 'check', 'series'); shutil.move(m.path('DOCS') + '-away', m.path('DOCS')); self.use('series'); self.run_('check', 'series'); self.assertEqual(len(m.sets()['files']), 4)
    def test_one_folder_of_settings_missing(self):   # third reading, 1
        self.use('own'); shutil.move(m.path('DOCS/TFAOMFixes'), self.tmp.name + '/away')
        for which in ('series', 'own'): self.assertIn('a whole folder of settings is missing', self.use(which, code=1))
        shutil.move(self.tmp.name + '/away', m.path('DOCS/TFAOMFixes')); self.assertEqual(self.read(CRUSH), 'on'); self.use('series')
    def test_a_build_of_neither_set_stops_it(self):   # review 3
        self.write(DLL, 'neither'); self.write(SHARED, 'mine, newer')
        for which in ('series', 'own'): self.assertIn('belongs to neither set', self.use(which, code=1)); self.assertEqual((self.read(DLL), self.set_in(), self.read(SIZE)), ('neither', 'own', '3600'))
        self.use('series', '--put-aside'); self.assertEqual(self.read(DLL), 'frozen'); self.assertIn('neither', self.kept_texts()); self.write(DLL, 'neither'); self.use('own', code=1)
    def test_a_damaged_set_is_refused(self): m.open_write(m.kept('series', DLL, m.sha(m.path('ARCHIVE/old.dll'))), b'broken'); self.assertIn('damaged', self.use('series', code=1)); self.assertEqual((self.read(DLL), self.set_in()), ('bow', 'own'))
    def test_a_damaged_claude_is_refused(self): m.open_write(m.pinned(), b'x'); self.use('series', code=1); self.assertEqual(self.read(DLL), 'bow')
    def test_no_line_for_claude(self): self.write(WARROOM, 'model = claude-opus-5-5\r\n'); self.assertIn('claude_path', self.use('series', code=1)); self.assertEqual((self.read(DLL), self.set_in()), ('bow', 'own'))


class CutOff(MadeUp):   # review 2: a switch that really fails
    def fails(self, which, f):
        with open(m.path(f), 'rb'):   # held open, as a program that runs holds its files: Windows lets nobody replace it
            with self.assertRaises(OSError): self.use(which)
    def test_on_the_way_to_the_series(self):
        self.use('own')
        for held in (DLL, SIZE, SHARED):
            self.write(SIZE, '4000'); self.write(SHARED, 'mine, newer'); self.fails('series', held) if held != SHARED else self.fails('series', SIZE); self.assertEqual(self.set_in(), 'changing to series')
            self.use('series'); self.run_('check', 'series'); self.use('own'); self.run_('check', 'own'); self.assertEqual((self.read(SIZE), self.read(SHARED), self.read(DLL)), ('4000', 'mine, newer', 'bow')); self.write(SIZE, '3600'); self.use('own')
    def test_on_the_way_back(self):
        self.write(SHARED, 'mine, newer'); self.use('series'); self.write(SHARED, 'by the run'); self.fails('own', SIZE); self.assertEqual(self.set_in(), 'changing to own'); self.use('own'); self.assertEqual((self.read(SHARED), self.read(SIZE)), ('mine, newer', '3600')); self.run_('check', 'own')
    def test_and_the_other_way_round_instead(self):
        self.write(SHARED, 'mine, newer'); self.fails('series', SIZE); self.use('own'); self.assertEqual((self.read(SHARED), self.read(SIZE), self.read(DLL)), ('mine, newer', '3600', 'bow')); self.run_('check', 'own')
    def test_while_my_set_takes_a_file(self):
        self.use('own'); self.write(SIZE, '4000'); self.write(SHARED, 'mine, newer'); real = m.put
        def broken(a, b):
            if 'GlobalSettings' in b and 'own' in b: raise PermissionError('held')
            real(a, b)
        m.put = broken
        try:
            with self.assertRaises(PermissionError): self.use('series')
        finally: m.put = real
        self.assertEqual((self.set_in(), self.read(SIZE), self.read(DLL)), ('own', '4000', 'bow')); self.use('series'); self.use('own'); self.assertEqual((self.read(SIZE), self.read(SHARED)), ('4000', 'mine, newer')); self.run_('check', 'own')


class Comparing(MadeUp):
    def setUp(self): super().setUp(); self.use('series')
    def test_changed_same_size(self): self.write('GAME/Modules/Big/data.xml', '<b/>'); self.named('data.xml')
    def test_changed_program(self): self.write('GAME/bin/Win64_Shipping_Client/game.exe', 'h'); self.named('game.exe')
    def test_changed_setting(self): self.write(CRUSH, 'off'); self.named('crush.txt')
    def test_new_file(self): self.write('GAME/Modules/Fix/new.xml', 'x'); self.named('new: ')
    def test_missing_file(self): os.remove(m.path('GAME/Modules/Big/data.xml')); self.named('missing: ')
    def test_big_file_newer_but_alike(self): os.utime(m.path('GAME/Modules/Big/scene.tpac'), (1, 1)); self.run_('check', 'series')
    def test_big_file_changed(self): self.write('GAME/Modules/Big/scene.tpac', 'q' * 5000); os.utime(m.path('GAME/Modules/Big/scene.tpac'), (1, 1)); self.named('scene.tpac')
    def test_ticked_order(self): self.launcher('Big Mod', 'Fix', 'BannerlordAgents'); self.named('ticked')
    def test_another_mod_ticked(self): self.launcher('Fix', 'Big Mod', 'BannerlordAgents', 'Not'); self.assertIn('ticked', self.run_('check', 'series', code=1))
    def test_the_launchers_numbers_do_not_count(self): self.launcher('Fix', 'Big Mod', 'BannerlordAgents', version='v2.4.3.251'); self.run_('check', 'series')   # second reading 3
    def test_a_list_that_has_the_numbers(self): f = m.store('list.json'); o = m.read_json(f); o['values']['the ticked mods, in order'] = ['Fix v1.0', 'Big Mod v2.4.2.248', 'BannerlordAgents']; m.write_json(f, o); self.run_('check', 'series'); self.launcher('Big Mod', 'Fix', 'BannerlordAgents'); self.named('ticked')
    def test_a_steam_update(self): self.write('STEAMAPPS/appmanifest_261550.acf', '"buildid" "2"\n"BetaKey" "v1"\n'); self.named('Steam build')
    def test_our_settings(self): self.write('RECORDS/settings.txt', 'memory_tidy = off\nmap_speed = 0.5\n'); self.named('memory_tidy')
    def test_the_maps_pace(self):   # third reading B
        for x in ('1', ''): self.write('RECORDS/settings.txt', 'memory_tidy = on\n' + (f'map_speed = {x}\n' if x else '')); self.named('map_speed'); self.named('map_speed', '--planned')
        self.use('own'); self.run_('check', 'own')
    def test_our_module_after_a_run(self):   # third reading A
        self.write('SERIES/build/Modules/BannerlordAgents/bin/a.dll', 'series'); f = m.store('list.json'); o = m.read_json(f); o['files']['SERIES/build/Modules/BannerlordAgents/bin/a.dll'] = dict(size=6, time=0, sha256=m.sha(m.path('SERIES/build/Modules/BannerlordAgents/bin/a.dll'))); m.write_json(f, o)
        self.run_('check', 'series'); self.named("not the series' module", '--module'); self.write('GAME/Modules/BannerlordAgents/bin/a.dll', 'play'); self.named("not the series' module", '--module'); self.write('GAME/Modules/BannerlordAgents/bin/a.dll', 'series'); self.run_('check', 'series', '--module')
    def test_a_setting_the_series_does_not_know(self):
        self.write('SERIES/src/BannerlordAgents/Settings.cs', 'case "memory_tidy": case "map_speed":'); self.write('RECORDS/settings.txt', 'memory_tidy = on\nmap_speed = 0.5\nbattle_record = on\n'); self.run_('check', 'series')
        self.write('RECORDS/settings.txt', 'memory_tidy = off\nmap_speed = 0.5\nbattle_record = on\n'); self.named('memory_tidy')
    def test_logs_and_the_last_save_do_not_count(self):
        self.write('GAME/Modules/Fix/a.log', 'more'); self.write('DOCS/TFAOMFixes/pss_log.txt', 'more'); self.write('DOCS/Configs/BannerlordConfig.txt', 'BattleSize=6\nLatestSaveGameName=b\n'); self.write('GAME/Modules/Not/x.xml', 'other'); self.run_('check', 'series')
    def test_the_model_of_the_agent(self): self.write(WARROOM, self.read(WARROOM).replace('opus-5-5', 'opus-5-6')); self.named('model')
    def test_the_kept_claude_gone(self): os.remove(m.pinned()); self.named('Claude Code')
    def test_the_fingerprint_stays_and_changes(self):
        mark = lambda out: out.split('fingerprint ')[1][:16]; a = mark(self.run_('check', 'series')); self.assertEqual(a, mark(self.run_('check', 'series', '--planned'))); self.write(CRUSH, 'of'); self.assertNotEqual(a, mark(self.run_('check', 'series', code=1)))
    def test_my_own_game_is_told_but_not_stopped(self): self.use('own'); self.write('GAME/Modules/Big/data.xml', '<c/>'); self.assertIn('note ', self.run_('check', 'own')); self.write(DLL, 'x'); self.run_('check', 'own', code=1)
    # review 6: the kingdom's instructions
    def run_of(self, chances, run='R1-C2', status='running'): self.write(f'RECORDS/runs/{run}/setup.json', '{"agents":[{"realm":"new_kingdom","war_room":{"chances_page":"%s"}}]}' % chances); self.write(f'RECORDS/runs/{run}/run.json', '{"status":"%s"}' % status); self.write('RECORDS/runs/current.txt', run + '\r\n')
    def test_the_right_instructions(self): self.run_('check', 'series', '--instructions', 'facts'); self.write('KINGDOM/warroom-files.md', 'facts, f changed'); self.named('warroom-files.md', '--instructions', 'facts')
    def test_the_other_instructions(self):
        out = self.run_('check', 'series', '--instructions', 'doctrine', code=1)
        for x in ('warroom-system.md', 'warroom-continuous.md', 'warroom-files.md', 'chances_page'): self.assertIn(x, out)
    def test_the_page_that_goes_with_them(self): self.write(WARROOM, self.read(WARROOM).replace('chances_page = off', 'chances_page = on')); self.named('chances_page', '--instructions', 'facts')
    def test_another_realm_in_them(self): self.write('KINGDOM/warroom-system.md', self.read('KINGDOM/warroom-system.md').replace('Arnor', 'Mordor')); self.named('title', '--instructions', 'facts')
    def test_a_resume_with_the_runs_own(self): self.run_of('off'); self.run_('check', 'series', '--instructions', 'facts', '--resume'); self.run_of('on'); self.named('was started on the doctrine', '--instructions', 'facts', '--resume')
    def test_a_resume_of_something_else(self):
        self.run_of('off', 'R2-A'); self.named('not a paused run of the series', '--instructions', 'facts', '--resume'); self.run_of('off', status='finished'); self.named('not a paused run of the series', '--instructions', 'facts', '--resume')
        self.run_of('off'); self.run_('check', 'series', '--instructions', 'facts', '--resume', '--resume-from', 'TEST KEPT C2 R1-C2 d160'); self.named('is not a save of', '--instructions', 'facts', '--resume', '--resume-from', 'TEST KEPT C2 R9-C2 d160')
    def test_a_resume_of_nothing(self): self.named('none', '--instructions', 'facts', '--resume')


class Taking(MadeUp):
    def test_a_build(self):
        self.run_('take', m.path('ARCHIVE/new.dll'), '--target', DLL, '--sha', '0' * 16, code=1); self.take('ARCHIVE/new.dll', DLL); self.assertEqual(self.read(DLL), 'bow'); self.use('series'); self.assertEqual(self.read(DLL), 'frozen'); self.use('own'); self.assertEqual(self.read(DLL), 'newer')
    def test_two_builds_before_a_switch(self): self.take('ARCHIVE/new.dll', DLL); self.take('ARCHIVE/newest.dll', DLL); self.use('own'); self.assertEqual(self.read(DLL), 'newest'); self.run_('check', 'own')
    def test_a_build_while_the_series_is_in(self): self.use('series'); self.take('ARCHIVE/new.dll', DLL); self.assertEqual(self.read(DLL), 'frozen'); self.run_('check', 'series'); self.use('own'); self.assertEqual(self.read(DLL), 'newer')
    def test_a_handed_setting_goes_in_and_my_last_one_is_kept(self):
        self.use('own'); self.write(SIZE, '4000'); self.take('ARCHIVE/new.dll', SIZE); self.use('own'); self.assertEqual(self.read(SIZE), 'newer'); self.assertIn('4000', self.kept_texts())
    def test_a_handed_setting_and_then_i_play(self): self.use('own'); self.take('ARCHIVE/new.dll', SIZE); self.write(SIZE, '4000'); self.assertIn('handed one goes in', self.use('series')); self.use('own'); self.assertEqual(self.read(SIZE), 'newer'); self.assertIn('4000', self.kept_texts())
    def test_the_first_switch_puts_the_waiting_ones_in(self): self.use('own'); self.assertEqual(self.read(CUT), 'on|3|chosen'); self.write(CUT, 'off'); self.use('series'); self.use('own'); self.assertEqual(self.read(CUT), 'off')
    def test_a_file_both_had(self):
        t = 'GAME/Modules/Big/data.xml'; self.take('ARCHIVE/new.dll', t); self.use('own'); self.assertEqual(self.read(t), 'newer'); self.use('series'); self.assertEqual(self.read(t), '<a/>'); self.run_('check', 'series')
    def test_a_file_both_had_that_is_not_the_listed_one(self): t = 'GAME/Modules/Big/data.xml'; self.write(t, '<x/>'); self.assertIn('no copy', self.take('ARCHIVE/new.dll', t, code=1))
    def test_a_setting_both_had_after_i_changed_it(self):   # review 4: the series' side comes from the kept copy
        self.use('own'); self.write(CRUSH, 'off'); self.take('ARCHIVE/new.dll', CRUSH); self.use('series'); self.assertEqual(self.read(CRUSH), 'on'); self.run_('check', 'series'); self.use('own'); self.assertEqual(self.read(CRUSH), 'newer'); self.assertIn('off', self.kept_texts())
    def test_a_file_only_i_have(self):
        t = 'GAME/Modules/Fix/extra.xml'; self.take('ARCHIVE/new.dll', t); self.use('own'); self.assertEqual(self.read(t), 'newer'); self.use('series'); self.assertFalse(self.there(t)); self.run_('check', 'series'); self.use('own'); self.assertEqual(self.read(t), 'newer')
    def test_a_strange_file_in_the_games_folder(self): t = 'GAME/Modules/Fix/extra.xml'; self.write(t, 'other'); self.take('ARCHIVE/new.dll', t, code=1)
    def test_a_target_elsewhere(self):
        for t in ('KINGDOM/x.txt', 'GAME/../x'): self.take('ARCHIVE/new.dll', t, code=1)


class Closed(MadeUp):   # reviews 7 and 9: only with the game closed and no run on
    def lines(self, *l): return 0, json.dumps([dict(id=i + 10, line=x) for i, x in enumerate(('powershell -NoProfile -Command the question', *l))])
    def answers(self, tasks=(0, '"explorer.exe","1"\n'), scripts=None):
        scripts = scripts or self.lines('powershell -File C:\\x\\play.ps1')

        def run(args, **k): c, o = tasks if args[0] == 'tasklist' else scripts if args[0] == 'powershell' else (0, ''); return types.SimpleNamespace(returncode=c, stdout=o)
        m.subprocess.run = run
    def refused(self, text):
        for which in ('series', 'own'): self.assertIn(text, self.run_('use', which, code=2)); self.assertEqual((self.read(DLL), self.set_in()), ('bow', 'own'))
    def test_closed(self): self.answers(); self.run_('use', 'series'); self.assertEqual(self.read(DLL), 'frozen')
    def test_the_game_is_open(self):
        for n in ('Bannerlord.exe', 'Bannerlord.Native.exe', 'Bannerlord.BLSE.Standalone.exe', 'Bannerlord.BLSE.LauncherEx.exe', 'TaleWorlds.MountAndBlade.Launcher.exe', 'Launcher.Native.exe'): self.answers(tasks=(0, f'"explorer.exe","1"\n"{n}","2"\n')); self.refused(n)
    def test_no_answer_is_not_closed(self): self.answers(tasks=(1, '')); self.refused('could not be read'); self.answers(tasks=(0, '')); self.refused('could not be read')
    def test_a_run_between_two_starts(self):
        for s in ('autopilot.ps1', 'overnight.ps1', 'series.ps1'):
            for line in (f'powershell -NoProfile -File C:\\a\\scripts\\{s} -Arms C2', f'"C:\\x\\powershell.exe" -File "C:\\a b\\{s}" -Days 200'): self.answers(scripts=self.lines(line)); self.refused(s)
    def test_a_script_that_only_mentions_one(self):   # second reading, the doubt
        self.answers(scripts=self.lines('powershell -File C:\\x\\watch.ps1 -Of C:\\a\\autopilot.ps1', 'powershell -Command "Get-Content overnight.ps1"', 'powershell -File "C:\\x\\start-series.ps1"', 'powershell -File C:\\x\\series.ps1 -Instructions facts -DryRun', 'powershell')); self.run_('use', 'series'); self.assertEqual(self.read(DLL), 'frozen')
    def test_series_does_not_stand_in_its_own_way(self):   # second reading 6
        self.answers(scripts=self.lines('powershell -File C:\\x\\series.ps1')); self.run_('use', 'series', code=2); self.run_('use', 'series', '--caller', '99', code=2); self.run_('use', 'series', '--caller', '11')
    def test_waiting_until_it_is_closed(self):   # second reading 1
        self.use('series'); looks = iter(['The game is open.', 'The game is open.', '']); m.busy = lambda but=0: next(looks); sleep, m.time.sleep = m.time.sleep, lambda s: None
        try: m.game_open = lambda: []; self.run_('use', 'own', '--when-closed', '100')
        finally: m.time.sleep = sleep; m.busy = self.real_busy
        self.assertEqual((self.set_in(), self.read(DLL)), ('own', 'bow'))
    def test_waiting_for_nothing(self):
        self.use('series'); self.use('own'); m.busy = lambda but=0: 'The game is open.'
        try: self.assertIn('in already', self.run_('use', 'own', '--when-closed', '100'))
        finally: m.busy = self.real_busy
    real_busy = staticmethod(m.busy)
    def test_no_answer_about_the_scripts(self): [(self.answers(scripts=x), self.refused('could not be read')) for x in ((1, ''), (0, ''), (0, '[]'), (0, 'x'))]
    def test_the_game_starts_during_the_switch(self): self.answers(); looks = iter([[], ['Bannerlord.exe']]); m.game_open = lambda: next(looks); self.assertIn('started during', self.run_('use', 'series', code=2))
    def test_the_real_questions_get_an_answer(self): self.assertNotIn('(', ''.join(m.game_open() + m.run_on()))


class Records(MadeUp):
    def notes(self): return [(x['when'], x['set'], len(x['differences'])) for x in m.read_json(m.path('RECORDS/runs/R1/modset.json'))]
    def test_note(self):
        self.use('series'); t = time.time(); self.run_('check', 'series', '--instructions', 'facts'); self.run_('note', 'start', code=1); self.write('RECORDS/runs/R1/setup.json', '{}'); self.write('RECORDS/runs/current.txt', 'R1\r\n')
        self.run_('note', 'start', '--since', str(time.time() + 60), code=1); self.run_('note', 'start', '--since', str(time.time() - 60), '--checked-since', str(t)); self.run_('check', 'series'); self.run_('note', 'end'); self.assertEqual(self.notes(), [('start', 'series', 0), ('end', 'series', 0)])
        self.assertEqual(m.read_json(m.path('RECORDS/runs/R1/modset.json'))[0]['instructions'], 'facts')
    def test_an_end_that_was_not_compared(self):   # review 8
        self.use('series'); self.run_('check', 'series'); self.write('RECORDS/runs/R1/setup.json', '{}'); self.write('RECORDS/runs/current.txt', 'R1'); self.run_('note', 'end', '--checked-since', str(time.time() + 1))
        x = m.read_json(m.path('RECORDS/runs/R1/modset.json'))[0]; self.assertIn('NOT COMPARED', x['differences'][0]); self.assertEqual(x['fingerprint'], '')
    def test_a_check_of_my_own_set_is_not_the_runs(self): self.run_('check', 'own', code=1); self.write('RECORDS/runs/R1/setup.json', '{}'); self.write('RECORDS/runs/current.txt', 'R1'); self.run_('note', 'end'); self.assertEqual(self.notes(), [('end', 'own', 1)])
    def test_the_list_is_the_freeze(self):   # review 4
        for a in (['list'], ['list', '--again'], ['init']):
            with self.assertRaises(SystemExit): self.run_(*a)
        self.write('GAME/Modules/Big/data.xml', '<b/>'); self.assertIn('the frozen state changes: GAME/Modules/Big/data.xml', self.run_('list', '--again', '--because', 'a test')); self.assertTrue(any(f.startswith('list-') for f in os.listdir(m.store('kept'))))


if __name__ == '__main__': unittest.main()
