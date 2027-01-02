# Contract: battle-retreat (which battles allow a retreat, and a full retreat led to its end)

What the builders and the tester agree on: names, shapes and the wording of what is read. What must happen is in the entries (area battle-retreat). Meant is always the enemy's agent; nothing here holds for my lieutenant, and nothing he reads or is told changes. Without game types, namespace `BannerlordAgents.Battle`, in `src/BannerlordAgents/Battle/BattleRetreat.cs`.

**Since 0.45.1 every battle is fought to the death** (battle-retreat.every-battle): in the game nothing sets `open`, so no battle allows a retreat, whatever its kind and side. What stands here of a retreat in the open (the rows marked "check only", sections 3 to 5) lies still (battle-retreat.lies-still): it stays built, and a check wakes it with `OpenRetreat = true` or `open: true`.

## 1. Where it is allowed

```csharp
internal static class BattleRetreat
{
    internal const string InTheOpen = "this battle is fought to the end: there is no \"retreat\" here";
    internal const string WithAGarrison = "the men of a besieged place fight on your side, and it falls when your side loses: there is no \"retreat\" here";
    /// Null: the agent may retreat. Else why not, in words for the agent. kind, side and siege as BattleAbout has them.
    /// open: BattleAbout.OpenRetreat, which only a check sets.
    internal static string Not(string kind, string side, bool siege, bool open = false);
    /// What running and losing bring there: whole sentences for the agent. attack: false when battle_attack is off, then without the attacker's sentences.
    internal static string Means(string kind, string side, bool siege, bool open = false, bool attack = true);
    // the same for one order: why is what Not(kind, side, siege) gave; with null they give null and false
    internal static string Not(BattleOrder o, string why);
    internal static string Not(BattleWritten w, string why);
    internal static bool Cut(BattleOrder o, string why);
}
```

| siege | side | kind | `Not` |
|---|---|---|---|
| yes | attacker | any, also none | `InAStorm`: `a storm of a castle or town is fought to the end: there is no "retreat" here` |
| yes | defender, any other word, or none | any | `BattleGarrison.NoRetreat`, as before for a defender |
| no | attacker | any, also none | `InTheOpen` |
| no, check only (`open`) | attacker | `field battle`, `battle at a village`, `battle at a siege camp` | null: it may retreat |
| no, check only (`open`) | attacker | `sally from a besieged place` | `WithAGarrison` |
| no, check only (`open`) | attacker | any other word, or none | `InTheOpen` |
| no | defender, any other word, or none | any | `InTheOpen` |

- The one place that says so is `Not(kind, side, siege)`; what is offered, refused and told follows from it. The older `Not(storm, attacker)` is gone. Words are compared without regard to capitals.
- `open` counts in the open alone. `BattleAbout.OpenRetreat` (JSON `open_retreat`) is false, and missing means false, in the module and in the battle room. The setting `battle_retreat_open` is gone; a line with it in `battle.txt` is named in the log as not understood and changes nothing.
- `BattleGarrison` keeps its names and words (contract battle-first-battle, section 13).
- Where there is none in the open the refusals are the garrison's with other words: `<why>`; `<order>: the "retreat" that was to follow is left out, <why>`; `its step "x" gives "retreat", and <why>`. A written order with such a step is kept for other battles.

`Means`, by kind (`BattleAbout.Kind`). An attacker's (`BattleAttack.Attacker`) begins with the sentences of contract battle-attack, section 5, and a space:

| Battle | It says (after that beginning) |
|---|---|
| a storm it leads | `This battle is fought to the end: a storm has no "retreat", and the game's own AI gives it up neither. ` and then `BattleRetreat.StormLost`: `When it is lost, the fallen and those who panicked and ran are gone, the wounded are taken prisoner, and your lords are caught or get away without a party; the siege is over. Only when men of yours never came in does it go on, with them, the wounded and your lords.` |
| in the open, where it may retreat (check only) | `Take the field, and it is yours: the beaten army is gone from the map, and its lords are caught or without a party. Here you may retreat. When your whole army has retreated, the battle is lost and the field is the other side's, with what you came for. Left to you on the map are the men who ran on a "retreat" and those who never came in, with their lords. Gone are the fallen, those who were knocked down, for they become prisoners, those who panic and run, about half of your food and goods, some gold and much of your men's courage, and the prisoners you had. A lord who was knocked down stays with his party while it has a healthy man left. When you lose without a retreat, your whole army is gone from the map: the men who fell, those who ran and those who never came in.`; at a siege camp last ` If the siege there is yours, it is over either way.` |
| its own walls are stormed | `This battle is fought to the end: a garrison has no "retreat". When you lose it the place falls, and nobody of its garrison is left to your side, also not those who ran.` |
| in the open | `This battle is fought to the end: there is no "retreat" here. ` and then `BattleRetreat.OpenLost`: `When you lose it, your whole army is gone from the map: the men who fell, those who ran and those who never came in. Of your lords the wounded are caught, of the others about one in four; whoever gets away has no party any more.` |
| `sally from a besieged place`, attacker | the same, and ` Men of a besieged castle or town fight on your side, and it falls with this battle.` |
| `sally from a besieged place` and `battle at a siege camp`, defender | the same, and ` Your siege is over then.` |
| `battle at a siege camp`, attacker | the same, and ` If the siege there is yours, it is over then.` |

## 2. What the agent reads

- The first message of a battle, and the first of a conversation that begins later in it, have the sentences of `Means` in the part THE BATTLE, on a line of their own. So has the look back, where it tells of the battle anew.
- `Room.Instructions(language, garrison = false, retreat = true, attack = null)`: `(l, true)` is the garrison's text as it was; `(l)` offers `retreat` as it did; `(l, false, false)` is the text for a fight to the death in the open; a last argument `storm = true` gives the text for the one that storms a castle or town; `attack` is the attacker's part (contract battle-attack). The storm's text offers no `retreat` anywhere either. It has the line `- You lead the storm of a castle or town, and a storm is fought to the end. There is no "retreat" here: it isn't given, neither as an order nor as a next one nor in a written order, and the game's own AI gives a storm up neither. Men who panic still run by themselves.`, and keeps the line on the keep (`- Men of a garrison reach the keep only by running away. ...`). Of "fall back" every text without a retreat says `Before the field's edge the order ends, and right at the edge it isn't given.`; only the text with a retreat, and my lieutenant's, keep `At the field's edge this can turn into flight.` Every text without a retreat leaves out the losses a word can name, and says of the word `There is no "retreat" in this battle: where the word speaks of one, that doesn't hold.` Of storms it says `A storm isn't given up by itself, and this one is fought to the end.`; every other text, my lieutenant's too, keeps `A storm isn't given up by itself.`
- The plan of its realm's agent, wherever a message shows it, is followed by the line `There is no "retreat" in this battle, also where this plan speaks of drawing off.`
- The text for a fight to the death in the open offers no `retreat` anywhere, says nothing of a garrison, and has in the part on the end the line `- This battle is fought to the end: there is no "retreat" here. It isn't given, neither as an order nor as a next one nor in a written order. Men who panic still run by themselves.`
- `Role.Enemy.Instructions(language, battle)` chooses by what `Not(kind, side, siege, open)` gives, by whether it is a stormed garrison or storms one (`Battle.Garrison`, `Battle.Storms`), and by `about.attack`. My lieutenant's is the same for every battle, word for word as before.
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

## 5. A retreat made in the open, on the map

Without game types, in `src/BannerlordAgents/Battle/BattleSaved.cs`:

```csharp
/// One party of the army that retreated, as it stands when I leave the field.
internal sealed class SavedParty
{
    public string Name;             // its lord's, or the party's own
    public int Fit;                 // everybody in it who is healthy: who ran on an order, who still does with heart left, who never came in, its lord if he is healthy
    public int Down;                // ordinary men knocked down in this battle
    public int HurtBefore;          // ordinary men who were hurt before it
    public bool HasLord, LordDown;  // LordDown: he was knocked down in this battle, or hurt before it
    public bool LordDead, TakesOver, LedArmy;  // he died in it; another hero in the party leads it from now on; his party led the army
}
internal static class BattleSaved
{
    /// Null: a retreat was made in the open. Else why not, for the log. why: what BattleRetreat.Not gave; storm: a castle or town was stormed; stood: a full retreat stood when the battle was declared;
    /// declared: it was declared; mine: won for me.
    internal static string NotMade(string why, bool storm, bool stood, bool declared, bool mine);
    /// It goes the way of the beaten: nobody healthy is left in it.
    internal static bool Beaten(SavedParty p);
    /// Its ordinary men who become prisoners: those knocked down; of a beaten party also those who were hurt before.
    internal static int Prisoners(SavedParty p);
    /// Its lord stays with it.
    internal static bool LordStays(SavedParty p);
    /// It breaks up, for its lord is dead and nobody there takes over.
    internal static bool BreaksUp(SavedParty p);
    /// How many stay with it on the map, hurt men and its lord included; 0 for a beaten one and for one that breaks up.
    internal static int Stay(SavedParty p);
    /// For the look back and the log.
    internal static string Told(IEnumerable<SavedParty> parties);
}
```

- `NotMade`: storm: `a storm called off is the game's own`; a `why`: that; not declared: `I left before it was decided`; not mine: `the battle wasn't won for me`; no full retreat: `no full retreat stood`. The first that holds, in this order.
- `Stay` is `Fit + HurtBefore`, and one more for a lord who is down and stays. A dead lord is in none of the numbers; `LordStays` is false for him.
- `BreaksUp`: `LordDead`, not `TakesOver`, and not `Beaten`.
- `Prisoners` of a party that breaks up: those knocked down, nobody else.
- `Told`, each sentence only when there is something to say in it, in this order:
  1. `Your army is left on the map: 5432 men in 20 parties.` (`in 1 party`), over the parties with a `Stay` above 0. None: `Nothing is left of your army on the map.`
  2. `611 of its men are prisoners.`: what `Prisoners` gives over all parties. (`1 of its men is a prisoner.`)
  3. `Nothing is left of the parties of Rhia and Sevin.` (`of the party of Rhia`): the beaten ones.
  4. `The party of Temun breaks up, for its lord is dead.` (`The parties of Temun and Grisha break up, for their lords are dead.`)
  5. `Grasha is dead, and somebody else leads that party now.`, one sentence for each such party.
  6. `The army breaks up, for its leader is dead.`: a party that led the army and whose lord is dead, whoever takes over. Else `The army breaks up, for nothing is left of its leader's party.`: one that led it and is beaten.

On my screen (battle-retreat.on-my-screen), in yellow, each once when it happens: `The enemy's whole army retreats.`, and when that is called off while the battle is still open `The enemy's army no longer retreats.` After the result nothing.

`over.json` has `saved`: what `Told` gave, null when no retreat was made in the open. The look back has it under HOW IT ENDED, after the retreat.

In `battle.txt`: `battle_retreat_rest` (12, 0 to 72; contract retreat-rest). `battle_retreat_open` is gone (section 1).

In the game (a reader checks it):
- Between the end of the battle and the reckoning of its results the game's own `MapEvent.RetreatingSide` is set to the agent's side, and the result I get says that the enemy retreated. Everything that goes with it is the game's: nobody is caught, no party with men is dissolved, it is set down out of reach and stands there until its next decision.
- What `Prisoners` says is moved from the parties into the prisoners I and those on my side get, shared as the game shares them. A beaten party's lord goes the game's way for the beaten: caught when he is hurt.
- Before anything is changed it is checked that the battle is one of mine, stands in the open, is won for me, and has no garrison on the agent's side. Any fault: nothing is set, the battle ends as before, and the log says `the retreat could not be carried out on the map: <why>; the battle ends as one that was lost`.
- Renown, influence, and loot from the fallen and the baggage come to me as after any battle I win; the prisoners that army had go free.
- With several armies on the agent's side every party of that side is treated the same, also one of a realm without an agent.
- The log: `the battle agent: a retreat in the open was made: <Told>`.

## 6. A battle is given up by nobody (0.45.1)

No order of the agent's can begin a retreat (section 1). `BattleSaved.NotMade` keeps its words.

The game's own plans may not give the battle up either (battle-siege.nobody-gives-up, battle-retreat.nobody-leads-off). There are two that would: `TacticBreachWalls` in a storm, and in the open `TacticCoordinatedRetreat`, which only an attacker's side has whose best lord has a skill of 50 in tactics. The plan for a garrison never leads it off.

```csharp
internal static class BattleOpenPlan
{
    internal const float Never = -1f;
    internal static bool Install();                 // once; false and Fault when the game's plan is another than I know
    internal static string Fault { get; }
    internal static Func<Team, bool> Served;        // asked each time for the plan's own side
}
```

- While `Served` says yes for its team, `TacticCoordinatedRetreat.GetTacticWeight` gives `Never`, less than any other plan, so that the game never chooses it, however weak the army is. Else it gives what the game has it give.

`BattleStormPlan` does the same for a storm:

```csharp
internal static class BattleStormPlan
{
    internal static bool Install();                 // once; false and Fault when the game's plan is another than I know
    internal static string Fault { get; }           // null: not tried; "": all is well
    internal static Func<Team, bool> Served;        // asked at each look of the plan for its own side: does the agent serve in this battle?
    internal static Action Wished;                  // once in a battle: the plan would have given the storm up now
}
```

- **Switched on** by `BattleAgent.Serves(agent)` (internal static), called once as the agent is attached to a battle: it makes this the agent that is asked, installs the three parts and sets `Served`, `Wished`, `StillToCome` and `Waits`. Where a check allows a retreat it installs and sets nothing.
- **A storm is held** while `Served` says yes for the plan's team: at each of its looks (`TacticBreachWalls.CheckAndChangeState`) the plan never goes into its state `Retreating`, whatever the strengths are. If it is in it already, it leaves it and plans an assault in the same look. So its formations get no retreat, and machines go on calling crews.
- **Served** is yes in every battle the enemy's agent was attached to, for the enemy's team, attacker or defender, from the opening of the battle to its end: before its first answer, while it leads, and when the army is back under the game's AI because the agent is silent, its program is gone, answers were lost, no further one comes, it stood idle, or an error of ours ended it, also for good. It is no after my key (also when the agent is already out for good), after the sides were switched (also not for the army that was mine before), and in a battle the agent doesn't serve in (switched off, a realm without one).
- **After that** the plan for a storm gets back the strength it had begun with, the plan in the open its own weight, and either may give up as the game has it.
- Formations of which only some are led by the agent: the same, the plan is one for the whole side.
- **Falling back** (battle-retreat.stops-at-the-edge): `fall back` of the agent's ends once the point 7 m behind the middle of its men, away from the enemy it backs from, or the point 15 m behind it, lies outside the field. `<order> ended: it has come to the field's edge, and there is no "retreat" in this battle; it holds its ground`, or what was to follow it comes. As a step of a written order it stands there without a word, and the rules are read on. It is halted in the frame in which that is so, also while other orders are still being given; the order's end is told when they are done. Given where that is so already, it is refused: `the field's edge is right behind it, and there is no "retreat" in this battle`. What can't be told counts as inside. For my lieutenant, and where a check allows a retreat, all stays as the game has it.
- **The next men** (battle-retreat.next-men-go-on), `BattleNextMen`: the game's look whether the enemy has anybody on the field who doesn't run (`BattleEndLogic.CheckIsEnemySideRetreatingOrOneSideDepleted`) counts the whole side as retreating when it found nobody for some seconds. While the agent serves in the battle and men of its side are still to come, that count begins anew at each look, until for 60 s (`Longest`) nobody of theirs has come or left the field: new men find room only as those who run get off it. Then the battle ends as the game has it. With nobody still to come, or once the battle is decided, nothing is changed. When it has waited about 2 s I read on the screen: `More of the enemy's men are still on their way: the battle isn't over yet.`

```csharp
internal static class BattleNextMen
{
    internal const float Longest = 60f;
    internal static bool Install();                 // once; false and Fault when the game's look is another than I know
    internal static string Fault { get; }
    internal static void Begin();                   // a new battle
    internal static Func<int> StillToCome;          // asked at each look: men of its side still to come in a battle the agent serves in, else 0
    internal static Action<bool, int> Waits;        // true: the battle waits for them; false: it has waited long enough. With the men still to come
}
```

- **The log** says as the agent is attached: `the battle agent: this battle is fought to the end, there is no retreat in it, and the game's own AI doesn't lead its army off either`; where a part couldn't be installed, instead of the last half `; but the game's own AI may still give it up: <why>`. And in a storm, once: `the battle agent: the game's own siege plan would give the storm up now (<t> s); it goes on, a storm is fought to the end`.
- Men who panic run as ever, and when all of them run or lie and nobody is still to come the battle is lost as ever. Every text without a retreat says so: `..., the battle is lost at once, unless men of yours are still to come: then it waits for them, until for a minute none of yours has come or left.`
- My own retreat, my lieutenant's orders and the battles the game works out by itself are not touched by any of this.
