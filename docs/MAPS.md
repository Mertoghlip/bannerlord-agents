# Maps for the agents (war room 0.25.0, Dec 13, 2026)

The realm agents played from words alone: their pages, their questions and the news. Their worst losses were mistakes of space: an army sent to storm a town deep in enemy land while every enemy host could converge on it (Goblin Town, day 164 of run 20261213-0131-C2; Felegoth in the Nov 25 run), and small lords left alone where raiders picked them off. From 0.25.0 the war room can also give them pictures. The research behind the design is in `reports/Visual context for game agents.md` (kept out of git); the mock-ups I approved are the page "What the agent would see".

What the research said, in short: a picture alone does worse than good text, and a picture added to good text is a coin toss that depends on the model. What helped was a simple map drawn by a program from the game's own data, with names and numbers written on the marks and the coordinates along the edges, the exact numbers kept in words, and movement folded into one current picture. Much of the gain in those studies came from working out the right spatial facts, so the test has to compare the pictures with the same facts in words.

## The four parts, each switched on its own (warroom.txt)

| Setting | What the agent gets |
|---|---|
| `maps_pages = on` | Option 1. Its files hold `maps\realm.png` (the realm and its borders) and `maps\front-1.png` and on (up to three fronts: where enemy lords can reach its holdings or lords within two days), drawn afresh at every build of its files, with `maps\maps.md` saying what each shows. It opens them with the Read tool when it wants. |
| `map_tool = on` | Option 2. The question `show_map`, beside "ask the way": an area around a lord, army, holding or the whole realm, at the size and with the layers asked (danger, reach, trails); or a march map (a lord's way to a holding and every enemy lord the realm knows that could be there within 2, 4 and 8 days). One picture and its numbers in words. |
| `decision_maps = on` | Option 3. An answer that besieges, relieves, gathers an army or sets a siege ambush at a holding, at once or after a first step such as a muster (0.25.2), gets the map of that order (two at most) before any of its orders go out, as pictures in the next message of the same conversation; the agent answers again with the same orders or changed ones, and those go out (whatever else the first answer held stays). |
| `danger_page = on` | Option 4. Its files hold `danger.md`: the same danger facts in words (lords in the field with more enemy than help within a day, within two days; each army's nearest threats; where enemy lords close in from several sides). `open` and `find` read it like any page. |
| `maps_placebo = blank` or `stale` | The test's check that the agent looks: the shelf's maps drawn with the ground and ways only (`blank`), or from the realm's view of a day before under today's date (`stale`). |

All are off unless set, so every agent plays as before until a test arm switches them on. The instructions get a "## Maps" section saying only what is on and how to read a map; with nothing on, they are unchanged. Turning one on changes the system prompt, so a carried-on conversation is told YOUR INSTRUCTIONS CHANGED; a new tool (map_tool) is best switched at a handover or a new run.

## The lieutenant (war room 0.27.0, Dec 15)

My lieutenant gets option 2 alone (`map_tool = on` in its own warroom.txt): `show_map` in its calls and a "## Maps" of its own saying what it draws, when to ask and how to read it (docs/LIEUTENANT.md, "Maps and watches"). It has no files, and its answers to me are never held for a decision map, so the other options are not its.

## What every map shows

Drawn only from the realm's own view (the view file "ask the way" reads, or a kept frame's view of the realm) and the places everyone knows: never more than the realm has seen.

- The ground at the walking map's own cells: light where an army can walk, dark for mountain and cliff, blue for river and lake (crossed only at bridges and fords), with a little hill shading.
- The walkable ways between neighbouring towns and castles (each one's three nearest within 140 map units, by the game's own way-finder; a way more than twice the crow's flight left out), worked out once per map and kept beside it (`map\<crc>\map-ways-v1.json`). Their chokepoints: the narrowest place on a way (3 map units across or less) where two ways or more pass it or it is 1.5 across or less, and the bridges and fords on two ways or more, each with its spot name (pX_Y), the names the way answers and watches use.
- The game's map coordinates along the edges, as a road atlas has them.
- Towns (T) and castles (C) in their owner's colour, with the garrison where the realm has seen it and the realm's own lords inside; its lords and armies (A) in blue; enemy lords as triangles, hollow when last seen (with the hours since); allies in green. Lords that crowd together are labelled as one group.
- Danger (fronts, `show_map`): each own lord in the field ringed red (more enemy than help within a day), orange (within two days), green (enemy within two days but less than the help) or grey (none seen), with lines from a red lord to the enemies that can reach him. Reach: shading where enemy lords can be within one and two days. Trails: where enemies were seen going.
- Every picture's sides are whole multiples of 28 pixels, so the model gets it unresized (a picture costs width/28 x height/28 tokens: 1,400 to 3,100 here).

## How the hours are worked out

`MapReach` searches the walking map's cells outward from a party at its own pace (the view's march, else its speed, else the realm's usual pace), each cell's ground by the game's rules with a day's light and dark averaged (`GamePace.DayAverage`), eight neighbours a cell and no corner cut through rock. It is near enough for "within a day or two", not to the hour; the words say so and point to "ask the way" for the exact hours. An enemy seen earlier is counted as if it had marched on toward us since. The danger round every lord of a realm takes 0.3 to 0.6 s.

## Code

- `MapFacts.cs`: `MapView` (a view file or a kept frame), `MapReach`, `MapDanger`, `MapWays`, `MapFacts` (the danger and the danger page), `MapDecision`.
- `MapArt.cs`: `MapCanvas`, the drawing (GDI+, `System.Drawing.Common`).
- `MapMaker.cs`: the overview, the fronts, any area, the decision map.
- `MapShelf.cs`: the shelf's maps and danger page; `WarRoom maps` (draws a view or a kept frame into a scratch folder); `WarRoom mapcheck` (one real short call proving both ways a picture reaches the model).
- `MapTool.cs`: `show_map`. `Room.Maps.cs`: the shelf hook, the decision check, the instructions' section. `Claude.Run(..., images)`: pictures in a message.
- The self-test's `MapsTests` (20 checks on the made-up map).

## Checks done

- `WarRoom selftest`: all checks passed, the 20 map checks among them.
- `WarRoom mapcheck` (Claude Haiku 5.5, Claude Code 2.1.345): the model read back the titles printed on a picture in its message and on a picture `show_map` returned; neither title was in any text it got.
- `WarRoom maps` on the kept frame of run 20261213-0131-C2 at Summer 7, 1089, 10:00 (the hour the Goblin Town siege was ordered) drew the mock-ups' maps, and on the live views of my A game (Dol Guldur, the Orcs) in about a second each.

## Still to do

- The test: freeze the moments before known mistakes (the Goblin Town order, Felegoth) and replay each many times per arm: nothing extra; the plain map; the danger maps; the danger page alone; a blank or stale map; with a short map-reading quiz from the same view. The replay needs the kept frames turned into the view a call reads.
- Bandits are left out of the danger (lords only).
