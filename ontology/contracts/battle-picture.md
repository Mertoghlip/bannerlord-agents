# Contract: battle-picture

Names and shapes only. What must happen is in the entries. The pictures are made by the battle room (`src/BannerlordAgents.BattleRoom/`, net8.0-windows, GDI+) from a wake (contract battle-talk) and the map's files (contract recorder-ground, `BannerlordAgents.Common.MapFiles`). No picture comes from the game's screen.

```csharp
namespace BannerlordAgents.BattleRoom
{
    internal sealed class PictureMark
    {
        public string Kind;      // height, wood, water, bridge, blocked, edge, zone, wall, breach, gate, ladder, tower, ram, engine, post, place, own, theirs, general, ruler, words
        public string Name;      // the name written on it, the same as in the words; null when it has none
        public double X, Y;      // its middle in the picture, in points
        public string Text;      // what is written there, whole ("infantry 905")
    }

    internal sealed class Picture
    {
        public byte[] Png;
        public int Side;                     // points along each side
        public List<PictureMark> Marks;      // all that is drawn, in the order drawn; "ruler" marks are the numbers along the edges
        public List<string> NotKnown;        // what is written on it as not known: "woods", "water" ...
        public double MetresPerPoint;
        public double[] ToPicture(double ahead, double beside);   // the army's own metres to points
    }

    internal static class BattlePictures
    {
        /// The field with everything the wake holds. map may be null (its files couldn't be read or trusted): then what only the files know is not known.
        /// crossings: what Battle.Crossings() gave; null: not known (contract battle-crossings, section 3). named: every place's name is written on it.
        internal static Picture Field(JObject wake, JObject moment, FieldMap map, int side, bool named = false, FieldCrossings crossings = null);

        /// One formation as it stands: every man a dot with the way he faces, its width and depth in metres, the ground under it, its neighbours by name.
        internal static Picture Formation(JObject wake, JObject moment, string name, IList<double[]> men, FieldMap map, int side, FieldCrossings crossings = null);
    }
}
```

- `side` is a whole multiple of 28.
- **Which way up:** in the field ahead is up, so the army's own side is at the bottom. In a siege the castle is at the top.
- **Rulers:** the numbers along the bottom are metres beside, those along the left metres ahead, the numbers the agent uses in its orders. One every 50 or 100 m.
- **The zone** is drawn only in the picture of a message before the fight, and only where men can be set down: for the enemy's commander a wake of the kind `field` without `sets_down` false, for my lieutenant a message before the fight (battle-picture.zone-while-placing). Else there is no mark of the kind `zone`.
- Before the fight begins, my formations aren't drawn, because the moment has no place for them.
- Colours and lettering are the builder's choice, as long as each kind can be told from every other and names can be read at the small size.
- The recordings: `BattleRoom page --recording <file> --t <seconds> --out <folder>` writes `page.txt`, `field.png` and `wake.json` for a moment of a recorded battle, from what that recording holds.

## Asked by the tester, Dec 25

1. (Since Jan 1, 2027: no "bridges" any more, and "crossings" where they aren't known; contract battle-crossings, section 3.) The words in `NotKnown`, exactly: "heights", "woods", "water", "bridges", "where men can walk", "where their formations stand", "the field's edge". Water and bridges are always in it for now, and no such mark is drawn. "woods" when `TreesListed` is false and `Wood` is null. With `map` null: heights, woods, water, bridges, where men can walk. Before the fight also "where their formations stand".
2. `X`, `Y` of formations, things and the general is `ToPicture` of their place. A formation's `at` is the middle of its front rank; its block reaches `depth` back from there. Woods, blocked ground and heights: at least one mark for each patch, on it. Edge and zone: one mark each. `Name` is exactly the wake's name; `Text` holds name and men ("infantry 905"), for a castle's thing also its state ("outer gate, shut"). A breached wall is a `breach` and not a `wall` as well. A ruler's `Text` is the bare number.
3. The picture holds the whole edge and any formation or thing outside it, one scale both ways. The caller hands in a wake filled up with the last known `about`, `frame` and `ground`. Without `ground` nothing throws, the formations are drawn, and "the field's edge" is in `NotKnown`.
4. `men` is [x, y, facing, mounted]: the map's metres, facing in radians counter-clockwise from the map's x, mounted 0 or 1. The dots are no marks. Width and depth stand in a `words` mark. Neighbours are `own` or `theirs` marks when they lie inside the picture.
5. A formation of mine ("their ...") is drawn as a block without dots, whatever `men` holds, and `NotKnown` holds "its single men". The module never sends `men` for one. An unknown name gives null.
6. A hand-made `FieldMap` gives no heights, and then "heights" is not known. A side that is no multiple of 28 is rounded down to one.
7. A thing of the kind `stones` is drawn with the kind `place`, under its own name.
