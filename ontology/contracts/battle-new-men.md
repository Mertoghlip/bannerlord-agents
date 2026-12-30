# Contract: battle-new-men (what both commanders are told of new men, and a strike that counts the fallen)

What the builders and the tester agree on: names, shapes and the wording of what is read. What must happen is in the entries battle-talk.new-men-way, new-men-told, where-new-men, battle-written.strike-beaten and lost-of-theirs. How new men come is my mod's matter (entries mods.new-men-*, mods.open-place).

## 1. Which way it is

```csharp
/// src/BannerlordAgents/Battle/BattleNewMen.cs, namespace BannerlordAgents.Battle, no game types
internal static class BattleNewMen
{
    internal const string Behind = "behind";
    /// What the mod says of this battle: its public static property TFAOMFixes.NewMen.BehindFormations. No such type, no such member, false, or an error: null, the old way. Never throws.
    internal static string Way();
    /// The same from a given type, for checks.
    internal static string Way(Type newMen);
}
```

`BattleAbout.NewMen` (JSON `new_men`): `behind`, or left out. It is read as the battle opens, for the enemy's commander and for my lieutenant alike.

## 2. The texts

Both instruction files say either the old way or the new one, chosen by `about.new_men`. With it left out every text is word for word what it was. `Room.Instructions(language, garrison, retreat, attack, newMen = false)`; `Role.Instructions(language, battle)` for both roles goes by `Battle.NewMenBehind`.

The enemy's commander, in place of the three points that begin `- Men who arrive during the battle join`, `- A man who joins a formation follows its order at once. New men come` and `- New men come in a trickle`:

```text
- A man who arrives during the battle takes the place of one who fell or ran off, in that man's formation and by his kind: foot, archer, rider or horse archer. So each formation is filled up again as long as men of its kind are still to come, and shrinks when none are left. When you move men to another formation, their open places go with them. A formation that has lost its last man is gone; its open places go to the nearest one of its kind. Only when nobody of a side stands on the field any more do its next men come where the army, or the castle, had its place at the start. {{retreat:One on a "retreat" gets nobody.}}
- A man who joins a formation follows its order at once. New men come in stacks of up to about 40, some seconds after the others fell, close behind the last rank of their formation, wherever it stands by then. In a storm that holds for the defenders alone, and never outside the ground they still hold. The stormers' new men always come at their siege camp and walk to their formation.
```

In the part on sieges `New men arrive at places the map fixes.` becomes `The defenders' new men come behind their formation, the stormers' at the siege camp.`

My lieutenant, in place of `New men come in a trickle, ... once the first have come.` and of the point that begins `- They join a formation that holds their kind`: the same two points, with `my` and `I` as his text has it: `When I or you move men ...`, and without the sentence on a retreat, where his text has its own.

`Your new men arrive at ...` and the change line `your new men arrive at ...` stand in no message of the new way: `BattleMoment.NewMenAt` stays null.

## 3. A strike

- In written orders `lost(x)` is a new function on a formation, ours or theirs, beside `men(x)`: how many of its men have fallen or fled off the field so far. Not known: none, as for the others. It is named in both instruction files where the functions stand.
- `BattleFormation.Lost` (int, null when not known; JSON `lost`) carries it. For a formation that is gone the count is over; one that later has the same place in the army begins at 0.
- The order `strike` that is always there counts: beaten when `lost(target)` has risen by at least `(1 - beaten)` of the men it had at the start. With 100 men at the start and `beaten` 0.5: after 50 lost, however many have joined it. What it says of itself and its settings stay as they are. This holds in the old way of new men too.
