# Contract: whole-test (all checks, as many small parts side by side as there is room for)

What the builders and the tester agree on: names, shapes and the wording of what is read. What must happen is in the entries of the area whole-test.

Two sides: **the test program** (tests/SmokeTest, any other can follow) knows its parts and runs one of them when asked. **The runner** (tests/whole/run.py) has the queue, looks at the computer, starts the parts and puts the result together.

## 1. What a test program knows

| Call | What |
|---|---|
| `<exe> --parts` | one line for each part, in the order of the old way, and nothing else |
| `<exe> --part <name>` | runs that part alone; a name it doesn't know: exit code 2 |
| `<exe> --parts-check` | exit code 0 when every group of the old way is in exactly one part; else 1, and a line for each that isn't |
| `<exe>` | the old way: everything in one go |

As it begins, before anything else and in every call, the program asks Windows for the fine clock (`timeBeginPeriod(1)` of winmm.dll). Without it `Sleep(5)` lasts 15.5 ms instead of 5.8, for this program alone, whatever other programs have asked for; when Windows refuses it, the program goes on.

**A line of `--parts`:** name, tab, marks, tab, usual seconds: `order-besiege.1<tab>big<tab>24`. A name is small letters, digits and hyphens, with `.1`, `.2` ... where a group is cut. Marks stand with commas between them, `-` for none:

- `alone`: it measures time.
- `apart-<word>`: parts with the same word never run side by side.
- `big`: it needs more than 2 GB; `big-<n>`: about so many GB. Counts only until the runner has measured it.
- `more`: the old way doesn't have its checks; the comparison of both ways leaves it out.
- A mark the runner doesn't know stops the whole test before it begins: it would mean something.

**A running part:** it gets a `TEMP` and a `TMP` of its own, makes its folder in there and sets `BANNERLORD_AGENTS_ROOT` itself. It writes nowhere else and leaves no process behind. It writes to its output, in UTF-8 without a mark at the start:

- `  pass: <check>` or `  FAIL: <check>` for each check, one line each. A line break inside a check's text is written as ` \n ` (a backslash and an n).
- `  passed over: <what, and why>` for each thing it leaves out, one line each: a recording that isn't on this computer, cases for which there was no time.
- whatever else it likes, on lines that don't begin so.
- as the very last line `PART <name>: <n> passed, <m> failed, <s> s`, `<s>` in seconds with a point and one digit behind it. Without this line it broke off; so it did when the line names another part, or when anything but empty lines stands behind it.

Exit code 0 when nothing failed, else 1; with any other combination the part has failed, also with 0 although a check failed. Checks of the set-up that another part reports print nothing when they pass; a failed one prints its line and counts.

## 2. The runner

```text
python -I tests/whole/run.py --exe <program> --work <folder> [--way sliding|old|both] [--times <file>] [--control <folder>] [--only <part>[,<part>...]] [--quiet] [--set <setting>=<number>]... [--room <file>] [--wait <minutes>] [--while <process id>]
```

- `--exe`: the test program. One whose name ends in `.py` is started with the same Python (for stand-ins in checks).
- `--work`: a folder of its own for this test; made when it isn't there.
- `--way`: `sliding` when nothing is said. `old`: the program without arguments, as one process. `both`: first the old way, then sliding, then the comparison (section 4).
- `--times`: what each part needed when it last passed; read at the start, written at the end. Without it nothing is known and nothing kept.
- `--control`: the folder with `heavy.hold` and `heavy.slots`. Without it neither counts.
- `--only`: only these parts, without `--parts-check`. The result says so in its first line.
- `--quiet`: the joined lines of all parts aren't printed, only the result.
- `--set`: one of `look-every`, `memory-left`, `memory-most`, `ram-left`, `cores-left`, `most`, `hangs-times`, `hangs-least`, within the limits of its entry.
- `--room`: for checks. A JSON file that is read anew at each look and stands for the computer's own numbers: `{"cores": 24, "busy": 3.5, "memory_gb": 30, "ram_gb": 12, "game": null}`. `game`: `null`, `"run"` (a test run plays) or `"mine"`. `busy`: cores busy with things that are not parts of this test. What is left out is read from the computer. `memory_gb` and `ram_gb`: what is free without any part of this test; the runner takes off what its running parts are known to need.
- `--wait`: so long it waits for room for the first part, or for the next one while none runs (60 minutes).
- `--while`: the process for which the test runs, as a rule the shell that holds the turn. When it is gone, the runner ends its parts and itself (exit code 5).

**Order of things**

1. `--parts-check`, then `--parts`, as soon as one part might begin.
2. All parts without `alone`, as there is room.
3. The parts with `alone`, one at a time.
4. Every part that has failed, once more, one at a time; but not one that fails the same way as last time (whole-test.same-way): the file of `--times` keeps the failed checks of each part that failed for good, until it passes, also alone after having failed beside others; their whole lines are compared, every word and number, only the folders below a TEMP put as `<temp>`; all of them, as often as each stands there. One that broke off, hung or counted wrong is always run again. Only a part that is wholly clean then has passed alone; one that breaks off, hangs or fails again has failed.

**Room**, looked at every `look-every` seconds and whenever a part ends:

- Cores: of all cores what is busy with other things, what the running parts need, and `cores-left` are taken off. A running part counts with the larger of what it used since the last look and what it used on average when it last passed; one never measured counts as one core. The first part is an exception, see below.
- Memory: a part never measured counts with 1 GB, with `big` with 3 GB, with `big-<n>` with n GB; a measured one with the most it ever took the last time. After it has taken that, and the running ones what they are still to take, `memory-left` of memory to ask for and `ram-left` of real memory must be left.
- The first part in the queue that fits is started, then the next, until none fits or `most` run.
- A game: a process that scripts/autopilot.ps1 takes for the game (`Game-Process`): `Bannerlord`, `Bannerlord.Native`, `Bannerlord.BLSE.<anything>` or the game's launcher. It is a test run only when it is the only such process, `%LOCALAPPDATA%\BannerlordAgents\autopilot\status.json` names it as its `pid`, says `"autopilot": true` and was written after it had begun. Everything else is mine, also when it can't be seen what runs, and for the first minute of a run's game, which says so only then. With no game at all, `on.json` in the same folder means that a run is starting its game again: a test run too. It is asked anew before each start.
- While a test run plays, or while `heavy.slots` holds 1, at most one part runs at a time. While my own game plays, or `heavy.hold` is there, none begins. Parts that run already go on.
- While no part runs, the first one that the memory allows begins whatever the cores do: else a busy computer would never let it begin.
- While none runs and none may begin, a line says so as soon as the reason is there or changes: `Waiting: my own game`, with the words of `waits` (section 3). After `--wait` minutes of that the test ends without a result.

**No part gets more than `memory-most`:** what it asks for beyond that is refused. So no more than that is counted for it either, whatever its mark says.

**Hanging:** a part is stopped after `hangs-times` times its usual seconds, but never before `hangs-least` seconds. The old way counts as hanging after an hour. With a part everything it has started is stopped, also when it ends by itself; all of it has low priority and can't raise it. When the runner itself is stopped, its parts are too.

## 3. What it leaves

In the work folder:

- `whole.txt`: the lines of all parts, in the order of `--parts`, then the result as it was printed.
- `parts\<name>.txt`: the lines of each part; `parts\<name>.again.txt`: those of its second time.
- `result.json`:

```json
{"way": "sliding", "clean": false, "only": false, "checks": 27690, "passed": 27688, "failed": 2, "seconds": 74.2, "most_beside": 23, "average_beside": 17.4,
 "cores": 24, "cores_busy": 20.1, "cores_others": 1.2, "held_back": {"cores": 41.0, "the last parts": 20.1, "parts that run alone": 12.3}, "last_part": "front-talk.2",
 "passed_over": [{"part": "recorder-ground", "what": "the field of Dec 23, 12:00: its files aren't here", "new": true}],
 "parts": [{"name": "order-besiege.1", "state": "passed", "passed": 412, "failed": 0, "seconds": 24.1, "cores": 0.9, "memory_gb": 0.4, "began": 1.2, "checks": [], "folder": null}]}
```

  `state`: `passed`; `failed`; `failed beside others, passed alone`. `checks`: its failed checks, those of the first time. `same_way`: true, only for a part that wasn't run again because it failed the same way last time. `changed`: only when a check that failed last time fails now with another line (the same check as in section 4): a list of `{"now": ..., "last": ...}`. `folder`: its TEMP when it is kept. `seconds`: by the clock, from its start to its end; `cores`: its seconds of work by that; `memory_gb`: the most it took, or asked for when that was refused. `began`: seconds after the test began. `most_beside` and `average_beside`: how many ran at the same time, over the time in which any ran. `cores_busy`: cores busy over that time, `cores_others` of them with other things. `held_back`: seconds in which no further part was started, by reason; besides those of `waits` also `parts that run alone` and `failed parts once more`. `last_part`: the one that ended last before the parts that run alone. `passed_over`: each line of that kind, of a part's first time. `new`: that part didn't pass it over when it last ran; the texts are compared as in section 4. What was passed over is kept in the file of `--times`; of a part that isn't in there yet nothing is new. `why`, only when it broke off: `broke off without its last line`, `stopped after 600 s`, `its last line says 40 passed and 0 failed, its lines 41 and 0`, `exit code 3`.
- `events.jsonl`: a line for each start and end, for checks and for looking back: `{"t": 1.2, "what": "start", "part": "order-besiege.1", "again": false, "beside": 7}`, `{"t": 25.3, "what": "end", "part": "order-besiege.1", "again": false, "state": "passed"}`; `beside`: how many others run at that moment. Also `{"t": 30.0, "what": "waits", "why": "on hold"}`, once each time the reason changes. Reasons: `my own game`, `on hold`, `one part at a time`, `memory`, `cores`, `the most allowed` (`most`), `parts kept apart`; and, when no part waits any more, `the last parts`.
- `t\`: the TEMP folders of the parts, short because of the 260 letters a path may have. Only those of failed parts are still there at the end.

The counts in the result are those of the first time. A part that broke off counts with the checks its lines show, and `failed` with one more, named `<name> broke off`, `<name> hung` or `<name> counted wrong`.

**What is printed** at the end, after the joined lines of all parts:

```text

THE WHOLE TEST, 48 parts
order-besiege.1: 412 passed, 0 failed, 24.1 s
front-talk.2: 380 passed, 1 failed, 18.0 s (failed beside others, passed alone)
    FAIL: the check as the part wrote it
...
27690 checks, 27689 passed, 1 failed, 74 s (all parts added up: 1052 s)
Side by side: 23 at most, 17.4 on average. Cores busy: 20.1 of 24 on average, 1.2 of them with other things.
Held back by: cores 41 s, the last parts 20 s (front-talk.2), parts that run alone 12 s.
Passed over:
    recorder-ground: the field of Dec 23, 12:00: its files aren't here (new)

1 CHECK(S) FAILED
```

- The parts with the longest first. Under each its failed checks. Behind the seconds of one that wasn't run again stands `(the same way as last time, not run again)`. Under a failed check whose line was another one last time stands that line: `    last time: <check>`.
- `Held back by:` names every reason that made up at least one second, the longest first; `nothing` when there is none.
- `Passed over:` and its lines stand there only when something was. Then the last line, whatever else it says, ends with `, 3 PASSED OVER: recorder-ground, ways-closed-ground`: how many, and in which parts. It changes nothing in the exit code.
- The last line is `ALL CHECKS PASSED`, `<n> CHECK(S) FAILED`, or, when every part that failed has passed alone, `NOT CLEAN: <n> CHECK(S) FAILED BESIDE OTHERS AND PASSED ALONE`. When only some of them have, it names both: `<n> CHECK(S) FAILED, <m> MORE BESIDE OTHERS AND PASSED ALONE`; together they are the failed ones of the line with all checks.
- With `--only` the first line is `ONLY THESE PARTS, 2 of 48`, with a colon and the names behind it.

**Exit codes:** 0 clean; 1 something failed; 3 all that failed has passed alone; 4 the parts are not the whole (`--parts-check`, an unknown mark, two parts of one name) or both ways don't agree; 5 the runner was stopped or broke off itself, which says nothing about the checks; 97 no room within `--wait` minutes, and the last line says why: `NOT FINISHED: no room for 60 minutes (my own game)`; 2 wrong call: an unknown word, way or setting, a setting outside its limits, a name that `--only` doesn't know, a program that isn't there. With 2 and 4 no part has run (but for both ways that don't agree). With `--way both` 4 goes before 1 and 3: when the two don't agree, neither says anything for sure.

## 4. Both ways

`--way both` ends with the comparison; `python -I tests/whole/compare.py <old output> <whole.txt> [--without <part>[,<part>...]]` makes it from two files. Parts with the mark `more` are left out; by hand with `--without`.

- A check's name is its text with every run of digits (also with points or commas between them) put as `#`, every folder below a TEMP as `<temp>`, and every letter outside ASCII as `?`.
- First the same names are taken off both sides, as often as they stand there. What is left is matched by its first 60 letters (all of them when it has fewer): the same check with other words in it. What is still left is missing or new.
- When a part or the old way broke off, hung or counted wrong, both ways don't agree, whatever the names say: under `broke off` stand which and why. `result.json` has `agree`, true or false, only with `--way both`.
- It prints `BOTH WAYS AGREE: 27690 checks, 2 of them failed in both` (`none of them` when none did) or `BOTH WAYS DON'T AGREE`, and then, each with its lines, `only in the old way`, `only in the parts`, `failed only in the old way`, `failed only in the parts`. Same checks with other words are listed under `the same with other words` and don't count against it.

## 5. What the chats call

`.claude\chats\whole-test.ps1` stays what every chat calls, with the same words as until now; it is not in the repository. It keeps the turn (one whole test at a time), the low priority and the folder, and calls the runner that belongs to the program's own copy of the repository (`tests\whole\run.py`, seen from `tests\SmokeTest\bin\Release`). New: `-Way old|sliding|both`. Also new: `-Only <part>[,<part>...]`. `old` is the usual one until both ways have agreed twice. An agreement is noted only when `result.json` says `"agree": true`. Where a copy has no runner, it is the old way whatever is said.
