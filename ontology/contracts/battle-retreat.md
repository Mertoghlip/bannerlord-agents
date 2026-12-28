# Contract: battle-retreat (which battles allow a retreat, and a full retreat led to its end)

What the builders and the tester agree on: names, shapes and the wording of what is read. What must happen is in the entries (area battle-retreat). Meant is always the enemy's agent; nothing here holds for my lieutenant, and nothing he reads or is told changes. Without game types, namespace `BannerlordAgents.Battle`, in `src/BannerlordAgents/Battle/BattleRetreat.cs`.

## 1. Where it is allowed

```csharp
internal static class BattleRetreat
{
    internal const string InTheOpen = "this battle is fought to the end: there is no \"retreat\" here";
    /// Null: the agent may retreat. Else why not, in words for the agent. storm: a castle or town is stormed; attacker: its side.
    internal static string Not(bool storm, bool attacker);
    /// What running and losing bring there: whole sentences for the agent. kind, side and siege as BattleAbout has them.
    internal static string Means(string kind, string side, bool siege);
    // the same for one order: why is what Not(storm, attacker) gave; with null they give null and false
    internal static string Not(BattleOrder o, string why);
    internal static string Not(BattleWritten w, string why);
    internal static bool Cut(BattleOrder o, string why);
}
```

| storm | attacker | `Not` |
|---|---|---|
| yes | yes | null: it may retreat |
| yes | no | `BattleGarrison.NoRetreat`, as before |
| no | either | `InTheOpen` |

- The one place that says so is `Not(storm, attacker)`; what is offered, refused and told follows from it.
- `BattleGarrison` keeps its names and words (contract battle-first-battle, section 13).
- In the open the refusals are the garrison's with other words: `this battle is fought to the end: there is no "retreat" here`; `<order>: the "retreat" that was to follow is left out, this battle is fought to the end: there is no "retreat" here`; `its step "x" gives "retreat", and this battle is fought to the end: there is no "retreat" here`. A written order with such a step is kept for other battles.

`Means`, by kind (`BattleAbout.Kind`; any other word counts as `field battle`):

| Battle | It says |
|---|---|
| a storm it leads | `Here you may retreat. Men who run off the field on a "retreat" stay with your army on the map, and so do those who never came in, the wounded and your lords. Lost are the fallen and those who panic and run. When your whole army has retreated the storm is called off, and the siege goes on with the men who are left.` |
| its own walls are stormed | `This battle is fought to the end: a garrison has no "retreat". When you lose it the place falls, and nobody of its garrison is left to your side, also not those who ran.` |
| in the open | `This battle is fought to the end: there is no "retreat" here. When you lose it, your whole army is gone from the map: the men who fell, those who ran and those who never came in. Of your lords the wounded are caught, of the others about one in four; whoever gets away has no party any more.` |
| `sally from a besieged place`, attacker | the same, and ` The castle or town you came out of falls with it.` |
| `sally from a besieged place` and `battle at a siege camp`, defender | the same, and ` Your siege is over then.` |

## 2. What the agent reads

- The first message of a battle, and the first of a conversation that begins later in it, have the sentences of `Means` in the part THE BATTLE, on a line of their own. So has the look back, where it tells of the battle anew.
- `Room.Instructions(language, garrison = false, retreat = true)`: `(l, true)` is the garrison's text as it was; `(l)` offers `retreat` as it did; `(l, false, false)` is the text for a fight to the death in the open. That one offers no `retreat` anywhere, says nothing of a garrison, and has in the part on the end the line `- This battle is fought to the end: there is no "retreat" here. It isn't given, neither as an order nor as a next one nor in a written order. Men who panic still run by themselves.`
- `Role.Enemy.Instructions(language, battle)` chooses by the battle's side and whether it is a storm. My lieutenant's is the same for every battle, word for word as before.
- Where a retreat is allowed, the text says of the full one: no new men arrive while every formation that has men is on a `retreat`; who has just come runs too; they come again as soon as one of these formations gets another order; once the battle is declared lost, nothing calls it off any more, the men run on, and nobody comes in.

## 3. The full retreat

```csharp
/// The retreat of the agent's whole army, from the order that makes it full to its end. Nothing here throws.
internal sealed class BattleFullRetreat
{
    internal bool Stands { get; }
    internal bool Declared { get; }                       // the battle was declared decided while it stood
    internal int Off { get; }  internal int Fell { get; } // men who left the field, and who fell, since it became a full one
    /// At each look: its formations with men, how many of these are on a retreat by its order, the battle's time (s), men of its side still to come (-1: not known). Gives Stands.
    internal bool Look(int withMen, int onRetreat, double t, int toCome);
    internal void Gone(bool fell);                        // a man of its formations is no longer on the field
    internal void Declare(double t, bool won = false);    // the battle is declared decided; won: for the army that runs, which can only be when mine broke at the same time
    internal void End();                                  // the army was handed back out of it, by my key or because I changed sides: over for good, whatever was declared
    /// For the look back, null when none stands. left: its men still on the field.
    internal string Told(int left);
}
```

- It stands from the look on at which all formations with men are on a retreat. Nobody left in any formation: it stays as it was, standing or not.
- One that begins anew counts `Off` and `Fell` from 0 and has a new beginning. `Gone` counts only while it stands.
- Called off: a look at which a formation with men isn't on a retreat. After `Declare` on a standing one no look ends it. `Declare` without one changes nothing. After `End` none stands any more, whatever is looked at or declared later.
- `Told`: `Your whole army was on a retreat from 741 s on. The battle was declared lost at 753 s; your men ran on, and nobody came in any more. 160 of them got off the field, 52 fell on the way and 3 were still on it at the end. 1269 never came in.` With `won` it says `declared won`. Not declared: the second sentence is `The battle was left before it was decided.` The last sentence only when the number is known and above 0; it is the number of the last look.

`BattleLead.Decide(bool fullRetreat = false)`: with true the battle is decided all the same (`Decided`, `Takes` false), but nothing is handed back: it gives false, and `Leads` stays what it was.

`over.json` has `retreat`: what `Told` gave, null without one. The look back has it under HOW IT ENDED.

## 4. In the game (a reader checks it)

- During a full retreat silence, a missing program, lost answers and errors of our code hand nothing back: the formations keep their retreat and nothing else, also one that a written order gave, and their AI stays off. That holds too when the agent is out for the rest of the battle: they are looked after all the same, and counted. My key and a change of sides hand back as always.
- Men who come into an empty formation during a full retreat get the same order at once; that is told as `men came into an empty formation: <name>, <n> so far; your whole army retreats, and they go with it`. An answer's orders can be spread over several frames. When its last one is given and it sent somebody off the field, formations are looked for once that arose by themselves and that neither a wake nor a look of the agent's own has shown it. If all others run, they get the same order, told as `<name>, the formation of men who had just come: your whole army retreats, and they go with it`. One it knew of and gave no order stays.
- The game asks whether a whole army retreats only when an order is given. When it becomes a full one because the last formation that stood has fallen, one of those that run is given the same order again, and the agent is woken: `every formation you have left is on a retreat: no new men come until one of them gets another order`.
- After the result, in every battle the agent is attached to, whoever leads: the game's memory of having stopped the new men for a retreat is cleared, so that no later order starts them again. Should anything else switch them on, they are switched off with the next frame, by the call the game itself uses at the result.
- After the result of a full retreat its formations are looked over as before, and only for this: AI off, order retreat.
- When a limit or the sign-in stops the agent during one, my screen has the usual line with what I can do, and in place of who leads: `Its whole army goes on with its retreat.`
- The log, each when it happens: `the battle agent: the enemy's whole army retreats (741 s); 1271 of its men are still to come and stay out`, `... its retreat was called off (760 s): new men come again` (after the result: `the battle is decided, so no new men come`), `... the battle is decided during the full retreat (753 s): it is led to its end, and 1269 men still to come stay out`, `... the full retreat is at its end (794 s): 160 men got off the field, 52 fell, 3 still on it, 1269 never came in`. And in any battle: `... after the result the game wanted to bring new men of the enemy's side in again (760 s); they were kept out`, the first time it does.
