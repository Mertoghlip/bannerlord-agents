# The ontology

An experiment, begun Dec 23, 2026: **the entries here are the source, and the code they cover is built from them.** To change what such code does, change its entries and build it again. Nobody edits it by hand. If built code does something wrong, an entry was missing or unclear.

I want to see how that changes the work. It covers one unit after another. Code that no unit in `units.yaml` builds is edited as before, and the frozen tools of the test series stay out of it.

## Where the entries live

On a page of my own on claude.ai (`page/` holds its code). There I read them, change them, add and remove some, approve a wording and leave remarks. **The page is their home, and the files here are the copy that builds and checks use.** Nobody changes an entry in the files.

- **A tab for each agent:** the campaign agent, the battle agent with its plan, which I approve part by part, and my lieutenant. An area names its side (`side`: `campaign`, `battle`, `lieutenant`, or `both` for choices and facts about the game), and an entry can name its own. Each tab has a page "Decisions" for what was decided in my stead.
- Before any work on the ontology, the command center saves the page's `entries`, `units` and `areas` and runs `onto.py page-in`: it writes the entries, the approvals and each unit's list of entries into the files, and says what changed and which remarks wait.
- New wordings from the chats go onto the page first, where I see them.
- After a build or a merge, `onto.py page-out` gives the page what it needs to know from here: when each unit was built, and which entries the files hold.
- The page never marks a wording as approved by me unless I pressed the button or said so.
- Since Dec 25, 2026 each chat may settle rules and decisions of its own part itself, on my word (`battle-agent`, `campaign-agents`, `lieutenant`, `testing`, `my-game`). They count for building, and the page shows them to me to look over, with the name of the chat. What I have said or approved myself, a chat changes only where I left a remark that asks for it.

## Entries

`entries/*.yaml`, one file per area. An entry says one thing, in at most 250 characters of plain words.

| Kind | Holds | Who approves it |
|---|---|---|
| `rule` | what my system must do | me |
| `decision` | a choice behind several rules | me |
| `term` | a word with a meaning of its own | the command center |
| `setting` | a number, with its limits and unit | the command center |
| `fact` | what the game does that my code depends on, and how I know it | the command center |

- `uses` names the entries this one leans on; `because` names the decision or fact behind it. Links are written one way, and `show` prints the other.
- **One thing in one place.** A rule holds no numbers: they live in a setting or a fact.
- An approval holds for one wording. A changed entry waits for approval again.
- `open` is a question for me. An entry with one can't be approved, so nothing is built from it.
- Facts are in my own words, never copied game code.
- A unit's contract holds only names and shapes. What must happen is an entry, so that it gets approved.
- **Question the entries.** An entry can be wrong, and then all that is built from it is wrong the same way. Whoever finds one that doesn't hold says so before building on.
- The files keep to a small part of YAML: `- key: value`, then `  key: value`; a text with `: ` in it goes in double quotes; a list stands on one line in `[ ]`.

## A change

This holds for every change and every plan, also where no unit builds the code yet: the entries house my rules, so they are asked first.

1. **Say it as entries.** `find` shows what is said already. New or changed entries go to the command center, which looks for clashes.
2. **Approval** of the new wording.
3. **Two chats work from the same `pack`:** one builds the unit's outputs, another writes its tests. Neither sees the other's work before both are done.
4. **Meet.** A failed test means one of them misread an entry, or the entry is unclear. The entry is settled first, then the code or the test.
5. All of the project's tests and `check` pass, a second reader looks, and the command center merges. `built` notes the entries and outputs as they stand.

6. **Look back.** After each feature or part of a plan, the entries it touches are read once more against what was really built. What doesn't fit is mended, in the code or, where the entry was wrong, in the entry. Whatever was decided in my stead, a rule read more exactly than it is written included, goes onto the page "Decisions" of its agent's tab, with why, the other ways and what it affects, for me to look over.

An everyday change alters only what the changed entries ask for. A **clean rebuild** is made by a chat that has only `pack <unit> --blind` and never sees the old code. It shows whether the entries say everything.

If an entry and the code disagree, stop and report it. Until it is settled, the code is what the game does today.

## The tool

`python ontology/onto.py`, with `check`, `show`, `pack`, `find`, `for`, `pending`, `approve`, `built`, `index`, `page-in` and `page-out`; run it alone for what each does. It needs only Python. `check` fails when an entry or an output changed without the other, when an entry's wording isn't approved, when two entries say almost the same, and when a link leads nowhere. It can't tell whether a rule is right, or whether the code does what the rule says: the unit's tests and a reader do that.

`python ontology/test_onto.py` tests the tool itself. An entry's fingerprint is computed twice, in `onto.py` and in `page/logic.js`; `node ontology/page/test_logic.js` checks that both agree.
