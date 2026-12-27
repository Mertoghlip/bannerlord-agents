# How the runs of the series are ranked

Settled Dec 25, 2026, when 16 of the 20 runs were finished. The rules are entries of the ontology: `series.result` and its parts, `series.measures-first`, `series.better`, and `series.reader-who`, `-names`, `-page`, `-twice`, `-guess` for the reader. This page says how they are carried out. The scripts are in `tools/run-ranking/` and only read the runs' records.

## The measures

A run has no single score. These stand side by side and are never added up (`measures.py`):

| | What | Where it comes from |
|---|---|---|
| Strength | The kingdom's strength in the field, averaged over days 191 to 200. The number of day 200 is told with it. | the day lines |
| Land | Towns, castles and villages on day 200, each by itself | the day lines |
| Enemies | Dol Guldur and the Orcs together: strength (the same average) and castles and towns, against day 0. All enemy realms together: strength against day 0. | the day lines; for the far realms the report nearest the day |
| The last 50 days | How the strength and land of the kingdom and of its two neighbours changed. A change in the kingdom's strength under 4,000 is level. | the day lines |
| Fronts | Castles and towns facing an enemy and safe ones, enemies at the border, sieges, places lost, and the answers of a reader | the reports, the events, the reader |

- A single day can mislead: doctrine run 8 ended in the middle of a great battle. It is 13th of 16 on day 200 and 5th over its last ten days.
- A day's line lost at a restart doesn't count against a run (`series.counts`). Averages rest on the days that have one, and `measures.py` names those days. If day 200's own line is lost, day 199 stands in for it (doctrine run 10). If more is missing at the end, the run isn't measured.
- On one day in ten, a kingdom's strength lies 3,700 or more from the average of its last ten days. That is why less than 4,000 is level.
- The record's day lines hold the kingdom, Dol Guldur and the Orcs. The other enemies' true strength stands in the reports the bridge wrote for the agent, and only reports from inside the run are taken.
- The far realms also fight Gondor and Rohan. Their strength says how the world around the kingdom looks, not what the agent achieved.
- Hours played again after a restart count once.
- The record has no line for the places a clan takes along when it changes sides. The kingdom's own list in the reports shows them for the kingdom. Between other realms such a place can't be told, and the map may show it with the wrong owner: in the first 16 runs that happened to one place in each of two runs (Dec 18, 1:41 and Dec 23, 6:06). `pages.py` says so when it makes the page; the numbers are right either way.
- Two runs lack one day's line, lost when the game restarted at midnight: facts-only run 1 (day 153) and run 5 (day 43). Both days were played.

## The reader

Whether the fronts stand well can't be told by numbers alone, so a reader answers eight questions, the same for every run.

- **`reader.md` is all it is told, word for word,** and the questions stand there. They ask only how things stand, never how the agent waged the war: a question like "did it gather its forces?" would give the doctrine runs points for obeying.
- **`pages.py` makes the page it reads,** in the same way for every run: five maps, strengths, borders, sieges, the battles of 3,000 men and more, looted villages. The run's name, its dates and everything the agent wrote or ordered never reach the page. A page with such a word in it isn't written.
- **Names:** each run gets a random one. The key is kept apart from the pages and isn't opened before all answers are in.
- **Who reads:** a fresh session in an empty folder, without memory and without tools, always the same model. A chat of this project can't be the reader, since our notes hold every run's strength and kind.
- **How often:** each run twice, by itself, in two random orders. Where two answers to a question lie more than one step apart, a third reading follows. Every reading is reported, question by question, without a total.
- **The check:** once all answers are in, the reader gets `guess.md` and guesses each run's kind. If it is right much more often than half the time, the way a run was played gave its kind away, and the paper says so.

No run is read before I say so, and none before all of this is in the repository.

## Comparing the two kinds

For each measure: both averages, and in how many of the 100 pairs (each doctrine run against each facts-only run) the doctrine run is ahead. A kind is ahead in a measure from 77 pairs on. Fewer may be luck: with ten against ten, 77 is where the rank test of Mann and Whitney falls under 5% (4.3%, two-sided).

One kind is called better only if it is ahead in both strength and land. With so many measures one of them will pass that line by luck now and then, so these two were named beforehand. The others say how a result came about.

## What the paper has to say about this

- The measures were chosen after 16 of the 20 runs, by people who knew each run's kind and results.
- When I approved them I had seen both kinds' averages of day 200's strength, so I knew which kind was ahead in that one number.
- The run that led to the ten-day average is a doctrine run, and the average helps it. That is why the last day's number is always told too.
- The questions were fixed before anyone read a run with them, but not before the runs.

## Making the pages

```
python -I tools/run-ranking/pages.py --out <folder> --key <file elsewhere> --start <who held what on day 0> <run> [<run> ...]
python -I tools/run-ranking/measures.py [--json] <run> [<run> ...]
```

`--start` names a file with the holder of each castle and town on the first day of the start save. It is taken once from the bridge's live view as a run begins.
