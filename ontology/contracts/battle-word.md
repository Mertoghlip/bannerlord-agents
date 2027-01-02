# Contract: battle-word (the plan and the word of the realm's agent, down to its commander)

What the builders and the tester agree on: names, shapes and the wording of what is read. What must happen is in the entries (areas battle-word and battle-talk). The way up, the report, is in the contract battle-report. Nothing here holds for my lieutenant: what he reads, writes and is told stays as it is, word for word.

"The commander" is the enemy's agent in the battle, "the realm's agent" the one that leads the realm on the campaign map. The battle room is the program beside the game in which the commander answers, the war room the one in which the realm's agent does.

| File | What | Game types |
|---|---|---|
| `src/BannerlordAgents/Battle/BattlePlan.cs` | the plan, read out of the realm's agent's own folder (section 1); also compiled into the battle room, which calls it | none |
| `src/BannerlordAgents/Battle/BattleWord.cs` | one word, which one counts, what the commander reads of it, the reckoning of its losses (sections 4 to 6) | none |
| `src/BannerlordAgents/BattleWords.cs` | the words of one realm: taken, refused, kept with the save, the page (sections 2, 3, 7) | none |

Namespaces: `BannerlordAgents.Battle` for the first two, `BannerlordAgents` for the third. All internal. Nothing in them throws. Numbers and times are handed in, so that no check needs a game or a clock. Dates are written with `Text.When(hours)`.

## 1. The plan

```csharp
/// The plan of the realm's agent for its commander. Reads only.
internal static class BattlePlan
{
    internal const int Most = 8000;                     // battle-talk.plan-most
    /// folder: the agent's memory folder of this campaign. hours: the battle's hour. load: which load of a save this is. near: names and ids of the battle's place and of the lord who leads the army; may be empty or null.
    /// names: id to name. Never null, never empty: always something to read.
    internal static string Read(string folder, double hours, string load, IEnumerable<string> near, IDictionary<string, string> names);
    /// A text with the names beside its ids.
    internal static string Named(string text, IDictionary<string, string> names);
}
```

**What is read.** In `folder`: `pages.json`, one JSON object: `{"plan/the-plan": {"text": "...", "date": "Autumn 3, 1089, 14:00", "why": "...", "by": "you", "hours": 2192540.4}, ...}`; `date` can be empty, `hours` null. Then `state.json`, of it only `load_id`, and `notes.md`, of it only what stands under `## Plan` up to the next `## `. Every other page (`notes/`, `intelligence/`, `chronicle/`, names that begin with a dot) is passed over.

**Which pages.** Those whose name begins with `plan/`, and whose text is neither empty nor `(not set yet)`, spaces and capitals aside. A page whose `hours` is more than 0.01 later than the battle's is left out; one without `hours` stays.

**Their order.** `plan/the-plan` first, then the others by `hours`, the newest first, those without `hours` last.

**The text**

| Case | It reads |
|---|---|
| each page | a line `[the-plan, written Autumn 3, 1089, 14:00]` (its name without `plan/`), its text below, a blank line between two pages. Without a date: `[the-plan, not known when it was written]` |
| no such page | the plan out of `notes.md` under the head `[its notes, not known when they were written]`, unless it is empty or `(not set yet)`. It isn't taken when a page was left out for being later than the battle |
| neither | `Your realm's agent has written no plan yet.` |
| `pages.json` or, without it, `notes.md` is there and can't be read | `The plan of your realm's agent can't be read just now.` |
| `load_id` in `state.json` is another than `load`, and there is a plan | first of all the line `The game has been loaded since your realm's agent last wrote: this may be the plan from before that.` |

A missing or unreadable `state.json` says nothing of a load, and that line stays out.

**When it is too long.** The heads, the texts and the blank lines between them have at most `Most` characters together; the line on the load, `(cut here)` and the last line come on top.
- Everything fits: as above.
- Else the order is `the-plan`, then the pages in whose text one of `near` stands (capitals aside, as a whole word), then the rest; within both groups the newest first.
- The first page that doesn't fit whole is cut at the end of the last line that fits, and a line `(cut here)` follows. No page comes after it. If not even its first line fits, it is left out whole. Only when the very first line of the first page is longer than `Most`, it is cut inside, at a space.
- Every page left out is named in one last line: `Left out for their length: front-south (Autumn 3, 1089, 14:00), harad`. A page that was cut is not among them.

**`Named`.** An id counts where it stands as a whole word, so that no letter, digit or `_` touches it, with or without `[ ]` around it. Where its name stands right before it, spaces, `(` and `[` aside, capitals aside, nothing changes. Anywhere else the id becomes `<name> [<id>]`: `lord_3_1 holds [castle_B]` becomes `Khamûl [lord_3_1] holds Caras [castle_B]`. An id that `names` doesn't hold stays as it is. `Read` calls it on every page's text before it counts lengths.

**On its way.** `about` in the wake has, new: `plan_folder` (the full path of `memory\<campaign>` in the realm's agent's folder; left out without a realm's agent), `names` (`{"<id>": "<name>"}` for every castle, town and village and every living lord, and for the spots within `BattleWord.Near` of the battle, named `the place of this battle`), `leader` and `leader_id` (the lord who leads its side; left out when a garrison does), `place_id` (the castle, town or village the battle is at; left out in the open), `realm_agent` (`true` when the realm of the lord who leads has an agent that is switched on, else left out). `plan_file` is no longer written. For a wake from before, which has `plan_file` and no `plan_folder`, the room takes the folder that file lies in.

The room reads the plan as it puts together the first message that has it, under the head it has today, `THE PLAN OF YOUR REALM'S AGENT FOR THE CAMPAIGN`. Without `plan_folder` there is no such part. The file is read by the room, never on the game's thread.

## 2. The word in an answer of the realm's agent

One key, `battle_word`, a list. One object where the list belongs is a list of one. It can stand in an answer to a wake and in one to a strategy review, beside anything else or alone.

```json
"battle_word": [
  {"for": "lord_3_1", "say": "Take the bridge.", "losses_men": 3000, "losses_percent": 40, "until": 48},
  {"for": "town_V2", "at_all_costs": true},
  {"for": "realm", "end": true}]
```

| Part | What | Left out |
|---|---|---|
| `for` | `"realm"`, a lord of the realm (his id, or his party's), a castle, town or village, or a spot `pX_Y`; with or without `[ ]` | refused |
| `say` | free text | no text |
| `losses_men` | a whole number of men, 1 or more | none |
| `losses_percent` | 1 to 99, of all men of its side in the battle | none |
| `at_all_costs` | `true` or `false` | `false` |
| `until` | hours of the game from the answer on, above 0 | it stands until it is changed or ended |
| `end` | `true`: the word for this `for` ends, all other parts count for nothing | `false` |

- A number or a `true` in quotes counts as that number or `true`. `null` counts as left out, and so does an empty `say`. Line breaks in `say` become spaces as it is taken, and it is trimmed; its length counts after that.
- A word is known by its `for`: a second one for the same realm, lord or place replaces the first, all of it. A lord named by his party is the same as named by himself.
- Parts that aren't in the table are named in the receipt (section 3) and left out.
- An answer that holds nothing but `battle_word` is an answer.
- Right after a load, before the realm's first hour, the hour loaded counts as now. The names can't be looked up yet: only a word for `realm` is taken then, any other is refused with `no hour of your realm has been copied yet, so its names cannot be checked`.
- To end a word it is enough that `for` is the one it stands under, also when the realm knows nobody of that id any more.

```csharp
/// Whom an id means for this realm. Null: nobody and nothing it knows, lords of other realms included.
internal sealed class BattleWordWho { public string Id, Kind, Name; public double? X, Y; }   // Kind: "lord" or "place"; Id: the lord's own id also for his party's, a spot as "p412_388"; X, Y: a place's

internal sealed class BattleWordBook
{
    internal const int Most = 12, Longest = 1000;       // battle-word.most, longest
    internal sealed class Taken { public string Who, Status, Reason, Kind, For; }   // Status: "kept", "changed", "ended" or "refused"; Kind, For: whom a kept or changed one is for
    /// hours: the campaign's hour now. load, campaign, poke: written beside the word.
    internal Taken Take(JToken word, double hours, string load, string campaign, int poke, Func<string, BattleWordWho> who);
    /// The words in force at that hour: a finished list of finished words, which any thread may read and nobody changes.
    internal IReadOnlyList<BattleWord> Standing(double hours);
    internal JArray Export(double hours);
    internal void Import(JArray kept, string campaign);  // null: none; what stood before is gone
    internal string Page(double hours);
    /// The sentence of section 3 on the lords under orders against me; null for none. him: my name.
    internal static string UnderOrders(string him, IEnumerable<BattleWordOrder> lords);
}
/// A lord whose order leads him at me now. Do: the order's name. Until: the hour until which it rests after a retreat, else NaN.
internal sealed class BattleWordOrder { public string Lord, Name, Do; public double Until; }
```

**Refused.** `Reason` is all of these that hold, in this order, joined with `; `:

| Fault | Words |
|---|---|
| no object | `write each word as an object, for example {"for": "realm", "say": "Take the bridge."}` (alone) |
| `for` left out, empty or no text | `"for" is missing: write "realm", the id of a lord of yours, or the id of a castle, a town, a village or a spot [pX_Y]` |
| `who` gives null | `"for": <id as written> is no lord of yours and no castle, town, village or spot your realm knows` |
| `end`, and none stands for it | `no word of yours is in force for <who>` (alone) |
| `say` is no text | `"say" must be text` |
| `losses_men` | `"losses_men" must be a whole number, 1 or more` |
| `losses_percent` | `"losses_percent" must be a number from 1 to 99` |
| `at_all_costs` | `"at_all_costs" must be true or false` |
| `at_all_costs` true beside a `losses_men` or `losses_percent` | `"at_all_costs" and losses don't go together: give one of them` |
| `until` | `"until" must be a number of hours from now, above 0` |
| none of `say`, `losses_men`, `losses_percent`, `at_all_costs` is given, and none of these four is at fault | `it says nothing: give "say", "losses_men", "losses_percent" or "at_all_costs"` |
| `Most` stand already, and none of them has this `for` | `12 words of yours are in force, and that is the most: end one first ("end": true)` |

A `say` longer than `Longest` is no fault (`battle-word.limits`): it is cut at the last space so that the text with ` (cut here)` behind it has at most `Longest` characters (without a space in its last half, right there), and the word stands with the cut text. What counts as its length is what is left once line breaks are spaces and the ends are trimmed.

A refused word changes nothing: what stood for the same `for` stands on. Words whose time is up count neither as standing nor for `Most`.

**`Who`**: `the whole realm`, or name and id, `Khamûl [lord_3_1]`; the id as written when nobody knows it; `?` without one.

## 3. The receipt

One line for each word, as for a watch: in `receipts.log`, in the next message of the realm's agent and on its page of order results:

`poke #12, poke-12.json word 1 (Khamûl [lord_3_1]): KEPT. "Take the bridge."; retreat once 3,000 men or 40 percent are lost, which doesn't hold: no battle against him has a retreat; until Autumn 5, 1089, 14:00.`

- The status in capitals: `KEPT`, `CHANGED`, `ENDED`, `REFUSED`; then `Reason`, which ends with one full stop.
- `Reason` for kept and changed: what stands now, its parts joined with `; `: the text in quotes; `at all costs, which changes nothing: no battle against him has a retreat`, or `retreat once 3,000 men are lost`, `retreat once 40 percent of the men are lost`, `retreat once 3,000 men or 40 percent are lost`, each of these with `, which doesn't hold: no battle against him has a retreat` right behind it (0.45.1); `until <date>` or `until you change or end it`. If parts were left out: `. Nobody knows these parts, and they are left out: "losses", "why"`.
- For kept and changed, last, when words of more than one kind (lord, place, realm) are in force now: `. Of several that fit a battle the one for its leading lord counts, then the one for its place, then the one for the realm`
- When `say` was cut, right after what stands now: `. "say" had 1,240 characters, and 1,000 are the most: it was cut where "(cut here)" stands`. It comes before the parts nobody knows.
- For kept and changed, at the very end, when lords of the realm are under orders against me just then (`battle-word.moves-nobody`, `named-lords`): `. A word moves nobody on the map. Under orders against <my name> now: Khamûl [lord_3_1] (engage), Uvatha [lord_3_4] (hunt, resting until Autumn 5, 1089, 14:00)`. In brackets stands the order's name as the agent writes it in `do`. They stand in the order of their names.
  - Under orders against me is a lord whose order in force names my party, or one of the army I ride in, as its target and can attack (one that can only follow or watch me doesn't count), or whose move now leads him at one of these, to the relief of a place I besiege, to the siege of one I am in, or to raid a village I am at. That holds also while he shelters, buys food, helps another or rests after a retreat. My own party counts always where the order names it or the move goes straight at it, also out of sight: the agent wrote that itself, or it relieves a place of its own and reads who besieges it. The parties I ride with, and my siege or my being at a place, count only while that realm's sightings have my own party: seeing the army I ride in isn't enough, for the answer would say that I am in it.
  - An order that is over, one of a lord who got another order in the same answer, or in an earlier one that still waits for the game's clock (`adjust`, `add`, `wages`, `boost`, `gift` and `grain` are none, for they leave his order in force), and a lord without an order of the agent's aren't named.
  - A word for a lord names only him. Of the other words kept or changed in one answer the first names them all, and the later ones say nothing of it.
  - Before the realm's first hour after a load nothing is said of it.
- For ended: `ended, as you asked`.
- A refused word is among `Not carried out from your last answer:` in the next message, as `word (Khamûl [lord_3_1]): <why>`. For that the war room's reader of refusals (`Room.Messages.cs`, `ReceiptRefusal`) learns the word `word`.
- An answer with nothing but words in it isn't told as one that changes nothing.
- An answer that is refused because it is from before a load brings no word either.
- Given on my lieutenant's channel or on that of a front of his: `REFUSED. only the agent of a realm has a commander to give a word to.` His own program never passes the key on.

## 4. One word, and which one counts

```csharp
/// A word as it was given. Never changed once it is made.
internal sealed class BattleWord
{
    public string For, Kind, Name;                      // "realm" or an id; "realm", "lord" or "place"; its name, null for the realm
    public double? X, Y;                                // where a place lies on the map
    public string Say;                                  // null: none
    public int? LossesMen; public double? LossesPercent; public bool AtAllCosts;
    public double? Until;                               // the campaign's hour at which its time is up; null: none
    public double Hours; public string Load, Campaign; public int Poke;   // when it was given, in which load of which campaign, in the answer to which wake

    internal const double Near = 6;                     // battle-word.place-near, map units
    internal const string NoRetreat = "your realm's word is to win here at all costs, so there is no \"retreat\"";

    /// The one that counts; null: none. lord: the id of the lord who leads the side, null for none. place: the id of the castle, town or village the battle is at, null in the open. x, y: where it is on the map.
    internal static BattleWord Counts(IEnumerable<BattleWord> words, double hours, string lord, string place, double x, double y);
    /// The commander would read the same of both, their dates aside. Two nulls are the same.
    internal static bool Same(BattleWord a, BattleWord b);
    /// What the commander reads, a line each (section 5).
    internal static List<string> Told(BattleWord w, bool mayRetreat, IDictionary<string, string> names);
    internal static List<string> Changed(BattleWord was, BattleWord now, bool mayRetreat, IDictionary<string, string> names);
    /// What became of it, for the report (contract battle-report, section 3).
    internal static string Became(BattleWord w, bool mayRetreat, BattleWordCount count, int refused, double? retreat, string against);
}
```

`Counts`, the first that finds one:
1. Words whose `Until` is reached (`hours >= Until`) are out.
2. `Kind` `lord` with `For` the leading lord.
3. `Kind` `place` with `For` the battle's `place`.
4. `Kind` `place` within `Near` of `x, y`, the border included: the nearest.
5. `Kind` `realm`.

The words looked at are those of the realm whose lord leads the side (`BattleAgent.About` gives that realm already). Without an agent of that realm that is switched on there is no word, and the commander reads nothing of one, not even that there is none.

**When.** Counted three times: as the battle opens, for the first wake; when the field is there, for the wake that asks for the plan; and when the fight begins. The last one holds to the end; nothing looks at the words again.

## 5. What the commander reads

`Told`, a line each. `<short>` is `3000 men`, `40 percent` or `3000 men or 40 percent`. Numbers in a battle are written without commas (`BattleText.N`), a percentage with at most one place after the point.

| Case | Lines |
|---|---|
| no word (`w` null) | `Your realm's agent has given no word for this battle. You go by your own judgement.` |
| every word, first | `For <whom>, given <date>: "<say>"`, without text `For <whom>, given <date>.` `<whom>`: `the whole realm`, `every army that Khamûl leads`, `battles at or near Osgiliath`. The text has its ids named (`BattlePlan.Named`) |
| at all costs, second | `It says to win at all costs. That changes nothing: there is no "retreat" in this battle.`; with `mayRetreat` (check only) `At all costs: in this battle you have no "retreat".` |
| losses, second, `mayRetreat` | `You are to retreat once 3000 of your men are lost.` or `... once 40 percent of all your men are lost.` or `... once 3000 of your men or 40 percent of them all are lost, whichever comes first.`; with a percentage then ` All your men are those on the field and those still to come.`; then ` Lost are the fallen and those who panic and run off the field, not men who leave it on a "retreat". You are woken when it has come to that.` |
| losses, second, not `mayRetreat` | `It names losses at which to retreat (<short>), but in this battle there is no "retreat", so that doesn't hold.` |
| a text, not `mayRetreat`, not at all costs; second to last | `There is no "retreat" in this battle: should the text tell you to draw off the field, that doesn't hold.` (0.45.1) |
| every word, last | `It binds you like an order. If you go against it, say why in "against_word": your realm's agent reads that after the battle.` |

- `mayRetreat`: the battle itself allows a retreat, which is what `BattleRetreat.Not` gives for it (contract battle-retreat). The word's own `at_all_costs` doesn't enter into it.
- When several words fit, only the one that counts is read, in the same lines. Nothing is said of the others.
- `Changed`: null when `Same(was, now)`. A word now: `This changed while the field was loading, and is what holds now.`, then the lines of `Told`. None now: only `Your realm's agent has taken its word back while the field was loading. You go by your own judgement.`

**In the wake.** Two new fields beside `why`:
- `word`: a list of lines. It stands in the first wake of the battle (`Told`), and, only if it changed since the last wake that had it, in the wake that asks for the plan and in the first one that goes out after the fight has begun (`Changed`). Left out everywhere else, and in every wake where the realm has no agent.
- `word_passed`: one line, section 6.

**In the message.** The lines of `word`, each after `- `, under the head `THE WORD OF YOUR REALM'S AGENT FOR THIS BATTLE`.
- With who fights: after the part `THE BATTLE`, before the orders of the lords and the plan.
- In a conversation under way: after `WHAT HAS CHANGED SINCE THE LAST WAKE`.
- A conversation that begins later in the battle gets the newest `word` of all wakes so far. So does the next message when the one that held it got no answer.

## 6. In the fight

```csharp
/// The losses in the word that holds, counted. all: the men of its side on the field and still to come as the fight begins (-1: not known).
internal sealed class BattleWordCount
{
    internal BattleWordCount(BattleWord w, bool mayRetreat, int all);
    internal int At { get; }                            // at how many lost men it is reached: the smaller of the number and the share, the share rounded up; -1: nothing is counted
    internal bool Reached { get; }
    internal double Since { get; }                      // the battle's time (s) at which it was reached
    internal int Lost { get; }                          // at the last look
    /// At each look. fallen: men of its side who were killed or knocked down. ranOff: those who panicked and left the field. Either is -1 when not known. Gives the cause for a wake, once; else null.
    internal string Look(int fallen, int ranOff, double t);
    /// For the wakes after that one; null as long as it isn't reached.
    internal string Passed();
}
```

- Nothing is counted (`At` -1, `Look` always null) without a word, without losses in it, and where `mayRetreat` is false. With `all` below 1 a share isn't counted, a number is.
- `Lost` is `fallen + ranOff`. A look with a -1 changes nothing. Reached: `Lost >= At`; it stays reached.
- `ranOff` is the count by which a retreat reckons its own losses (battle-retreat.broke-lost). Whoever left on a retreat, with heart left, is in neither number.
- `Look`: `the losses in your realm's word are reached: 3012 of your 11772 men are lost, and it named <short>`; with `all` not known `3012 of your men are lost`. It goes to `BattleDesk.Look` among its `things`, so the least gap between two wakes holds for it too.
- `Passed`: `The losses in your realm's word are passed since 412 s; 3350 of your 11772 men are lost by now.` It is `word_passed` in every wake after the one that had the cause, and stands in the message on a line of its own right below `Why:`.
- No order, no refusal and no hand-back follows from it.

**At all costs.** Where the battle itself allows a retreat, `BattleWord.NoRetreat` is the reason `why` of the contract battle-retreat, section 1, from the fight's beginning on. So these are refused in its known forms:
- `<order>: not given, your realm's word is to win here at all costs, so there is no "retreat"`
- `<order>: the "retreat" that was to follow is left out, your realm's word is ...`
- `its step "x" gives "retreat", and your realm's word is ...` (such a written order is kept for other battles)

Where the battle allows none, its own reason stands, as without a word. `BattleAsking` (contract battle-attack) gets `mayRetreat` false as well when the word that holds is at all costs. The instructions of the battle room are those of the battle in both cases.

**The answer.** A new part at the top of an answer, `against_word`: text, why it goes against the word. `BattleAnswer.AgainstWord` (`string`, null without one or when it is empty). It gives no order, and alone it doesn't make the commander lead. The last one of a battle counts.

**The commander's instructions** (`src/BannerlordAgents.BattleRoom/Instructions.md`):
- In "How you are asked", point 4, after `your general fallen,`: `the losses that your realm's word names,`, only where a check allows a retreat.
- A paragraph after the one that begins `After the battle there is one session`: `The agent that leads your realm on the campaign map can give you a word for a battle. If there is one, your first message has it. It binds you like an order. There is no "retreat" in this battle: where the word speaks of one, that doesn't hold. Whenever you go against the word, say why in "against_word". After the battle that agent reads what the game counted, and what you tell it in your look back.` Where a check allows a retreat its third sentence goes on `..., and it can name losses at which to retreat. When they are reached you are woken once, and each later message says since when they are passed; what you do then is yours to order.`, and the sentence on "retreat" isn't there
- In "Your answer", before `"note"`: ` "against_word": "<only when you go against your realm's word: why>",`

## 7. Kept, and read by the realm's agent

**With the save.** In the save's own orders file, `data\<campaign id>\orders\<save>.json` (`CarryOn.Write`), the field `battle_words`, by realm:

```json
"battle_words": {"rhun": [{"for": "lord_3_1", "kind": "lord", "name": "Khamûl", "say": "Take the bridge.", "losses_men": 3000, "losses_percent": 40, "until": 2192588.4,
                           "hours": 2192540.4, "load": "20261230-205811-112", "campaign": "Ah2auppicLLJ", "poke": 12},
                          {"for": "p412_388", "kind": "place", "name": "the spot 4 west of Osgiliath", "x": 412, "y": 388, "at_all_costs": true, "hours": ..., "load": ..., "campaign": ..., "poke": 14}]}
```

- What a word doesn't have is left out. Words whose time is up at the save's hour aren't written. A realm without a word is left out, and so is the field when there is none at all; a file without it means none.
- A load takes them back with `Import` in the helper's first work after its reset, before any hour of the realm (`CarryOn.AtLoad`). An entry that can't be read, or whose `campaign` is another, is passed over.
- Without an orders file of that save the realm's agent reads, as a third thing beside orders and watches: `CarryOn.NoFileForAgent(string why, int grain = 0, bool words = false)`; with `words` its second sentence is `So no order, wage cap or watch of yours from before this load is in force, and no word to your commander, whatever you remember giving.` `words` is true for realms' agents only. Without it nothing changes.

**The page.** `Page(hours)`, null when none stands:

```
YOUR WORDS TO THE COMMANDER WHO LEADS YOUR ARMIES AGAINST THE HUMAN PLAYER (2 of 12)
- Khamûl [lord_3_1]: "Take the bridge."; retreat once 3,000 men or 40 percent are lost, which doesn't hold: no battle against him has a retreat; until Autumn 5, 1089, 14:00. Given Autumn 3, 1089, 14:00.
- the whole realm: at all costs, which changes nothing: no battle against him has a retreat; until you change or end it. Given Autumn 1, 1089, 09:00.
```

Lords first, then places, then the realm; the oldest first within each. It is the look-up `battle_words`, written with the realm's other look-ups, and only for the agent of a realm (not my lieutenant) in a game I play in person. Agents that read files have it as the page `plan/battle-words`, titled `Your words to your commander`; without the look-up the page says `No word is in force.` The name joins `Shelf.Reserved`, so that no agent writes over it, and the page is marked as changed when it did (`Fact`). In a game nobody plays in person there is no such page.

## 8. The instructions of the realms' agents

The same words in both sets. All of it stands in `## The human player`, because that section goes as a whole where nobody plays in person: in `agent/facts-only/warroom-system.template.md`, `agent/warroom-system.template.md` and `agent/warroom-continuous.template.md`, as its last point, on one line:

```text
- When a lord of yours leads the army he meets in person, another agent, its commander, leads on the field. It reads your plan pages and your word for the battle, in any answer: `"battle_word": [{"for": "lord_A", "say": "Take the bridge.", "until": 48}]`. `for` is a lord, a castle, town, village or spot (battles within 6) or "realm"; a lord's word goes before a place's, that before the realm's. No battle against him has a retreat: each is fought to the end, and a word to draw off, or at what losses to, doesn't hold. An army that loses in the open is gone from the map, and its lords are caught or get away without a party. So is one that loses a storm, unless men of it never came in: with them the siege goes on. A word stands for `until` hours, else until you change it or send `"end": true`; a fight goes by the one in force at its start (plan/battle-words). Its report wakes you unless you won (intelligence/commander-reports).
```

So it says as well that the commander has no retreat and what is left of an army that loses (contract battle-retreat). `losses_men`, `losses_percent` and `at_all_costs` are still read in a word, but the instructions don't name them any more: nothing comes of them where no battle has a retreat (0.45.1).

In the list of what always wakes it (`agent/facts-only/warroom-system.template.md`, `agent/warroom-continuous.template.md`, `agent/warroom-files.template.md`), the line on a battle with more than 1,000 fallen ends `(once for each battle; where your commander led it: The human player);`. `Room.NoHumanEdits` gets `("; where your commander led it: The human player", "")`.

The facts-only instructions, joined as an agent reads them, have 53,984 characters today and stay below 55,000 with all of this; `SelfTest.cs` gets that limit, with the reason beside it: `0.45.0: to 55,000 (the commander, its word and its report)`.

## 9. On its way through the programs (a reader checks it)

- War room: `battle_word` is in both lists, the one that makes a list of a single object (`Room.Extract`) and the one of what goes into the file for the game (`Room.WriteOrders`).
- Module: `AgentChannel.Answer.WordList`, read from the key `battle_word`, taken right after the watches on the helper, at once and not through `Background.ToMain`. In shadow mode too, as a watch is. The ids in it count as named by the agent. `Brain.WriteOrder` gets a line with `Type` `agent_battle_word`.
- `RealmAgent.Words` is the realm's `BattleWordBook`. The game's thread reads only `Standing`.
- As a battle opens and as its fight begins nothing is read from a file for the word, and nothing waits for the helper.
- Nothing of a word goes onto my screen, into my lieutenant's messages, look-ups or room, or into the talk between us. The log lines aren't shown in the game.
- The log has one line as the fight begins: `the battle agent: the word that holds is <realm's agent's Reason of section 3>` or `... no word holds`; and one when the losses are reached.
- `protocol/README.md` names the new key, the field in the orders file and the two fields of a wake.
