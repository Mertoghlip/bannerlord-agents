# Claude Code's versions in the series, and why they don't explain a result

The series' own tools, its instructions and the model were frozen. Claude Code, the program that carries each message to the model, was not: the war rooms call the newest version in VS Code's extension folder, and that updates by itself. This page says which run used which version, what exactly changed for the agent, how I know, and what stays unknown. Written Dec 25, 2026, after 15 of the 20 runs.

## In short (for the paper)

> Claude Code updated itself during the series: twelve runs began on versions 2.1.345 to 2.1.348, one of them changed to 2.1.357 on day 130, and three were played on 2.1.357 throughout. The versions differ in features the agents do not use. To see what reached the model, I called each version exactly as the agents' program does, with the same scripted conversation, against a stand-in for the API that kept every request. For the ruling agent, 2.1.348 and 2.1.357 sent the same model settings, instructions, tool descriptions and conversation, character for character; only the version's own stamp and one billing-related header differed. The real records agree: with opening messages of equal length, the first requests on both versions have the same number of tokens, and all 3,020 recorded calls on 2.1.357 were answered by the same model with no retry, no fallback and no shortened conversation. The one difference in text is a sentence added to the calls of the chronicler, a helper that writes the war's story, whose pages the agent opened in 23 of 2,642 calls. From Dec 25 the version is pinned to 2.1.348.

The three runs on 2.1.357 count. That was decided on Dec 25, 2026.

## Which run used which version

Read from every recorded answer, not from dates.

| Run | Instructions | Claude Code | Strength on day 200 |
|---|---|---|---|
| 20261215-1041 | facts-only | 2.1.345 (498 answers), then 2.1.347 (19) | 61.9k |
| 20261215-2208 | doctrine | 2.1.347 | 52.9k |
| 20261216-2132 | doctrine | 2.1.348 | 59.5k |
| 20261217-0759 | facts-only | 2.1.348 | 44.8k |
| 20261218-0141 | doctrine | 2.1.348 | 53.0k |
| 20261218-2251 | doctrine | 2.1.348 | 62.5k |
| 20261219-0803 | facts-only | 2.1.348 | 66.9k |
| 20261219-1548 | doctrine | 2.1.348 | 70.4k |
| 20261220-1730 | facts-only | 2.1.348 | 55.3k |
| 20261221-0452 | doctrine | 2.1.348 | 64.8k |
| 20261222-1730 | facts-only | 2.1.348 | 75.4k |
| 20261223-0606 | doctrine | 2.1.348 (384), then 2.1.357 (253) from day 130 | 65.8k |
| 20261223-1805 | facts-only | 2.1.357 | 44.8k |
| 20261224-0128 | doctrine | 2.1.357 | 50.1k |
| 20261224-1643 | facts-only | 2.1.357 | 43.6k |
| from 20261225-0107 on | | 2.1.348, pinned (`docs/RUNS.md`, "The mods' files") | |

## How I compared them

`tests/claude-code-versions/record.py` starts one version of Claude Code with the arguments and settings of `Claude.cs` (war room 0.27.1). It talks to a stand-in for the API on this computer, which answers from a script and keeps every request. No account and no call to Anthropic is involved. The conversation has nine calls of the kinds a run has:

- an opening, a wake, a strategy review, a wake with a map picture, and a wake after a wake, each resuming the same conversation;
- a conversation taken back to an earlier point;
- the chronicler's call without tools;
- files that are too long, missing, empty or out of bounds, and a tool's answer of 318,000 characters.

The instructions, tool descriptions and messages are those of the real runs. `compare.py` then goes through every request place by place. Only the recording's own folder, port and picture folder are taken out first. The same version recorded twice gives the control: it differs from itself only in a random session number and the name of a saved file.

I checked that the recording stands for the real calls:
- the running war room has none of the Claude settings of the chat that starts a run (read from the program itself). With those settings 2.1.348 and 2.1.357 would have described the Read tool differently, so this mattered;
- the comparison is the same with Claude Code's feature switches copied from my real setup;
- the real records show the same equality, below.

## What differs between 2.1.348 and 2.1.357

**In the ruling agent's calls** (wakes, reviews, handovers):

| What the model's service gets | Difference |
|---|---|
| Model, effort (high), thinking (adaptive), longest answer, handling of earlier thinking | none |
| My instructions (103,000 characters for doctrine) | none |
| The 14 tools' descriptions and forms | none |
| The conversation: messages, thinking, tool calls and answers, order, pictures | none |
| Long, missing, empty and refused files; a tool's too long answer | none |
| Claude Code's own stamp, a line of 74 characters | `cc_version=2.1.348.7ca` becomes `cc_version=2.1.357.9c4`; it changes with every version |
| Program name in the headers | the version number |
| Feature header | one more entry, `fallback-credit-2026-06-01` |

The new entry goes with a new field in the answer's usage, `fallback_credit`. It was empty in all 3,020 recorded calls on 2.1.357, and no call fell back to another model.

**In the chronicler's calls** one sentence was added to the note about the computer it runs on (it is there from 2.1.353 at the latest): "You have no tools that can run commands or read or write files. The only exception is a tool that your instructions describe together with the text to write to call it."

**In time:** from the program's start to its first request 0.6 seconds on both.

**Between the older versions:** 2.1.347 and 2.1.348 differ only in the stamp. 2.1.345 describes the Read tool with one other phrase, about PDF files, which the agents don't have.

**The public change notes** for 2.1.349 to 2.1.357 fit this. The large changes are new default models and efforts, which don't touch a call that names both. Two fixes in 2.1.352 concern calls like the war rooms': a resumed conversation losing its earlier part, and an answer returned only in its last part. Neither fault shows in the records on any version.

## Why this can't carry a difference in play

1. **The model saw the same thing.** The agent's behaviour comes from the model and from what it is sent. For the ruling agent everything it is sent is the same, apart from the stamp, which also differed among the earlier versions.
2. **The real runs agree.** With an opening message of 5,947 characters, the first request had 43,121 tokens in a doctrine run on 2.1.348 (`20261219-1548`) and on 2.1.357 (`20261224-0128`); in a facts-only run 27,435 on 2.1.348 (`20261219-0803`) and on 2.1.357 (`20261224-1643`). One added sentence would show.
3. **Nothing went another way.** In 13,185 recorded calls, no retry, no fallback, no shortened conversation. Every finished answer came from claude-opus-5-5. (Eight calls were cut off without an answer, all on 2.1.347 and 2.1.348; two records can't be read.)
4. **The game's clock was not touched.** The map runs on while the agent thinks, so a slower program could cost it. Orders landed 1.3, 2.5 and 2.5 game hours after the wake in the three runs (median), against 1.2 to 5.1 in the others. The three share a version and not a speed: the service's own pace differs from night to night. Over all 15 runs, late orders and strength hardly go together (rank correlation -0.19).
5. **The agent worked the same way.** Thinking, length of answers, orders and look-ups per answer lie within the range of the earlier runs.
6. **The chronicler is far from the decisions.** It gives no orders. All its pages came out on both versions, 9,200 to 11,600 tokens on average per run. The ruling agent opened one in 23 of 2,642 calls in the three runs.
7. **The one run with both versions shows no drop.** `20261223-0606` was third of 15 on day 130, when it changed, and fourth on day 200. Lord battles 236-43 before, 125-12 after.

## Then why are three of the four weakest runs on 2.1.357?

Their mean on day 200 is 46.2k, that of the other twelve, the mixed run among them, 61.1k (standard deviation 8.5k). Of all 455 ways to pick three runs of 15, three give a gap as large (0.7%). That number looks stronger than it is:

- **I looked for it after seeing the results.** It is not a test planned beforehand.
- **It appears only in the last five days.** On day 195 a gap as large comes up in 9.5% of the picks, on day 160 in 42%, on day 130 in 19%. `20261224-0128` was third of 15 on day 195 with 69.1k, and fell to 50.1k in a battle at Dale that was still undecided when the run ended.
- **By castles and towns there is no gap** on any of the nine days I looked at, from day 50 to day 200 (day 200: 47% of the picks).
- **Each of the three has its own lost siege battle:** days 179 and 107 in the other two (8,425 and 8,125 men). An older run on 2.1.348, `20261217-0759`, ended as low, with 44.8k.

## What I can't exclude

- **A change on the service's side in those days.** Such a change would not depend on the version, and pinning the version does not guard against it. Every answer names the same model; more can't be seen from here.
- **What the service does with the stamp and the feature header.** I know what is sent, not how it is treated.
- **Calls unlike those I recorded.** The nine cover every kind a run makes, not every content.
- **The chronicler's sentence.** Its reach is small and measured, not zero.

For the paper I would report the results with all runs, and once more without the three (and without the second part of `20261223-0606`), as a check that the conclusion does not hang on them.

## Seen on the way

- **The thinking cap is not in the requests.** The war room sets 6,000 tokens (`continuous_thinking_cap`), but for this model Claude Code sends "adaptive" thinking with no number, on every version. The paper should give effort high and adaptive thinking, not a cap.
- **`20261221-0452` worked unlike the others** under the same instructions and version: 3,449 pages opened, the others 333 to 556. Not looked into.

## To repeat it

`python -I tests/claude-code-versions/record.py <claude.exe> <out.json> <instructions.md> <folder with the messages> --long`, once for each version, then `compare.py <a.json> <b.json> --all`. The folder holds `opening.txt`, `wake.txt`, `review.txt`, `shelf.md` and `tools.json`; `tool-definitions.cs` reads the last out of a built war room. The recordings of Dec 25 and their messages are in `C:\BannerlordArchive\claude-code-versions`, outside this repository.
