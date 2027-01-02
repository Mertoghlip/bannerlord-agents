# Contract: battle-attack (as the attacker the enemy's agent attacks)

**Since 0.45.1 no battle allows a retreat** (battle-retreat.every-battle): in the game the words "without a retreat" are the ones that are read, and what stands here of an answer that retreats lies still.

What the builders and the tester agree on: names, shapes and the wording of what is read. What must happen is in the entries (area battle-attack). Meant is always the enemy's agent; nothing here holds for my lieutenant, and nothing he reads or is told changes. Classes without game types stand in `src/BannerlordAgents/Battle/BattleAttack.cs`, namespace `BannerlordAgents.Battle`. Times are the battle's own, in seconds. Nothing here throws.

## 1. The attacker, and an attack under way

```csharp
internal static class BattleAttack
{
    /// It is the attacker, as far as that is known. kind, side and siege as BattleAbout has them.
    internal static bool Attacker(string kind, string side, bool siege);
    /// An attack is under way in a formation. order: what it is doing ("go", "charge" ...; of a written order the step it is in; null: nothing). along: it takes a ram or a tower along.
    internal static bool UnderWay(bool contact, string order, bool along);
    /// It marches nearer. nearer: how many metres nearer to the closest enemy formation its place lies than it stands now; null: its order has no place, or no enemy formation is known.
    internal static bool Marches(string order, double? nearer, double clearly = 20);
    /// Enough men take part. share: 0 to 1.
    internal static bool Enough(int some, int men, double share = 0.25);
    /// What an answer comes to, over all formations that have men, after it was carried out.
    internal static BattleActs Of(IEnumerable<BattleActing> formations, double share = 0.25, double retreat = 0.75);
}
internal sealed class BattleActing { public int Men; public bool Attacks, Marches, Retreats; }
internal enum BattleActs { Neither, Marches, Attacks, Retreats }
```

- `Attacker`: side `attacker` and a kind that `BattleKinds` has, an ambush left out; or side `attacker` and siege. Anything missing or unknown: false.
- `UnderWay`: true in contact, whatever the order; true for `charge`, `advance`, `storm`, `strike`; for `work` when `along`. Else false.
- `Marches`: an order with a place (`go`, `shape`, `shoot from`) whose `nearer` is at least `clearly`. Any other order, no order, or `nearer` null: false.
- `Enough`: `some >= share * men`, and `some > 0`. No men: false.
- `Of`: `Retreats` when the men of the retreating ones are enough for `retreat` of all these men; else `Attacks` when the men of those that attack are enough for `share`; else `Marches` when they are together with those that march nearer; else `Neither`. Formations with no men don't count, and one is counted once.

## 2. Standing idle

```csharp
internal enum BattleStanding { Fights, Moves, Stands, Idle }
internal sealed class BattleIdle
{
    internal BattleIdle(double after = 60, double losses = 0.02, double share = 0.25, double retreat = 0.75);
    /// At each look. men: the agent's on the field; attacking, marching, retreating: those of them in formations that do so (one that attacks counts as attacking only);
    /// mine: all my men in this battle, those still to come included; lost: how many of mine have fallen or fled so far. -1: not known.
    internal BattleStanding Look(double t, int men, int attacking, int marching, int retreating, int mine, int lost);
    internal BattleStanding Stand { get; }
    /// The clock: for so long no attack with enough men was under way, the time in which it moved left out (s).
    internal double For { get; }
}
```

- `Fights`: enough men attack: the clock goes back to 0. Also when of mine at least `losses * mine` were lost in the last `after` seconds; the clock runs on then.
- `Moves`: not that, but enough men attack or march nearer, all together, or enough for `retreat` are on a retreat: the clock stands still.
- `Idle`: none of these, and the clock is at `after` or more. `Stands`: it isn't yet.
- The clock begins at 0 with the first look, which is the beginning of the fight, and again when nobody of the agent's is on the field (`Stands`). Between two looks it takes in the time that the later look stands for.
- My losses not known, or none of my men: they count as none.

## 3. Asked for an attack or a retreat

```csharp
internal sealed class BattleWaits { public string For; public double Seconds; }   // what an answer says of a wait; For null or empty, or Seconds not above 0: it isn't one
internal enum BattleAsked { NotAsked, Acts, Marches, Waits, ToldAgain, HandOver }
internal sealed class BattleAsking
{
    internal BattleAsking(bool mayRetreat, double waitMost = 60, int waitsMost = 1, double again = 60);
    /// At each look, after BattleIdle. quiet: nothing may be asked now (the game's AI leads, a full retreat stands, the battle is decided). idleFor: BattleIdle.For. Gives the cause of a wake, each once; null: none.
    internal string Look(double t, BattleStanding stand, bool quiet, double idleFor);
    /// The answer to a wake that asked never came: the next look gives the same cause once more.
    internal void Unheard();
    /// An answer to a wake has been carried out; asked: that wake carried one of the causes that Look gave.
    internal BattleAsked Answered(double t, BattleActs acts, BattleWaits waits, bool asked);
    /// What the agent is told of its last answer because of this; null: nothing.
    internal string Told { get; }
    /// Waits since the last look at which it fought.
    internal int Waited { get; }
}
```

| What happens | What it gives |
|---|---|
| `Idle`, nothing asked yet, not quiet | `Look` gives cause A once |
| an answer to it attacks or retreats | `Acts`; what was asked is closed. At the next look at which it is `Idle`, cause A comes anew |
| it waits as it may, and fewer than `waitsMost` waits so far | `Waits`; when its time is up and it is still `Idle`, `Look` gives cause B once |
| the same with more seconds than `waitMost` | `Waits` for `waitMost`; `Told`: `you may wait 60 s at most: you are asked again then` |
| it only marches nearer, and fewer than `waitsMost` waits so far | `Marches`: it uses up one wait, and what was asked is closed. With a wait of its own that is allowed it is `Waits`, and one is used up |
| it does neither, or a wait or a march of it isn't allowed any more | `ToldAgain`; `Told` as below; after `again` seconds, once it is `Idle`, `Look` gives cause C once |
| the answer to cause C does neither, waits, or only marches nearer | `HandOver` |
| an answer to a wake without such a cause | `NotAsked`, unless it acts: then `Acts`, and what was asked is closed |
| `Fights` | no cause; what was asked is closed, a wait too, and the count goes back to 0 |
| `Moves` | no cause. Everything stays as it is, and what is due comes at the next look at which it is `Idle` |
| `Stands`, or quiet | no cause; what was asked is closed, a wait too. The count stays |
| an answer after what was asked had been closed | `NotAsked`, unless it acts |

An answer that acts leaves the count as it is. A march in an answer that wasn't asked uses up nothing.

The causes, with the numbers of the case:
- A: `you are the attacker, and for 60 s there was no attack: attack, or retreat`
- B: `your wait is over ("the new men"): attack, or retreat`
- C: `still no attack and no retreat: if this answer brings neither, the game's own AI takes your army over`

Without a retreat the end of A and B is `: attack`, and C is `still no attack: if this answer brings none, the game's own AI takes your army over`.

`Told` after an answer that brought neither: `you are the attacker, and this was neither an attack nor a retreat. In 60 s you are asked again; if that answer brings neither, the game's own AI takes your army over`. Without a retreat: `you are the attacker, and this was no attack. In 60 s you are asked again; if that answer brings none, the game's own AI takes your army over`. In front of it, when a wait or a march nearer wasn't allowed any more: `you have waited 2 times since your last attack, and that is all there is; ` or `a wait needs "for" and "seconds"; `.

## 4. The answer

A field of its own beside `orders`: `"waits": {"for": "the new men", "seconds": 120}`. `BattleAnswer.Waits` has it, null without one. One that can't be read is a fault like any other, and the rest counts. It stands beside orders or alone. It gives no order, and with it alone an answer isn't one that leads.

## 5. What the agent reads

- `BattleRetreat.Means` (contract battle-retreat) begins for an attacker, unless `battle_attack` is off, with: `You are the attacker: your side came to fight, and the other side needn't come to you. Waiting takes no field.` Then, where it may retreat, ` You attack and try to take the field, or you retreat.`, else ` You attack and try to take the field.`
- `Room.Instructions(language, garrison = false, retreat = true, attack = null)`: `attack` is a `JObject` with the numbers of section 6, null for no attacker. With null the text is word for word what it was for the same battle without this part. With it, it has a part that begins with the line `You are the attacker` and says: what stands above; when it counts as standing idle and what counts as an attack, with the numbers; that it is asked then; the field `waits`, how long and how often, and that an answer which only marches nearer counts as one of these waits; what follows on an answer that brings none of these; and that the game's own AI leads until an answer attacks or retreats. Where it has no retreat, the part doesn't offer one.
- `Role.Enemy.Instructions(language, battle)` chooses by `about.attack`. It is told facts and rules, no advice on how to attack.

## 6. The numbers

`BattleAbout.Attack` (JSON `attack`), null when nothing is asked: the agent isn't the attacker, or `battle_attack` is off. Fields: `idle_after` (s), `idle_losses` (percent), `enough_men` (percent), `retreat_men` (percent), `nearer` (m), `wait_most` (s), `waits_most`, `asks_again` (s).

In `battle.txt`, read as each battle opens:

| Key | What | As it comes | Limits |
|---|---|---|---|
| `battle_attack` | the enemy's agent is asked for an attack when it stands idle as the attacker | on | on, off |
| `battle_attack_idle` | seconds without an attack after which it is asked | 60 | 60 to 900 |
| `battle_attack_losses` | percent of all my men that must be lost in that time for it not to count as idle | 2 | 1 to 20 |
| `battle_attack_wait` | seconds one wait may last | 60 | 30 to 600 |
| `battle_attack_waits` | waits between two attacks | 1 | 0 to 10 |

The other four (`enough_men` 25, `retreat_men` 75, `nearer` 20, `asks_again` 60) are fixed in the code. With `battle_attack = off` everything the agent reads, and all that happens, is word for word as it was before this part.

## 7. In the game (a reader checks it)

- What a formation does is taken from its order in force, or the step of its written order, and its place as the module knows it. `nearer` is measured from its front to the middle of the enemy formation closest to it, on the ground: that distance less the same from its place.
- A cause goes out like any other of a wake: with the gathered ones, the least gap kept. The answer to it is the one to the wake that carried it.
- `HandOver` gives the army back as silence does, not for good. `BattleLead.Back` gets `it neither attacked nor retreated` (without a retreat `it didn't attack`), and the line on my screen has the same words. From then on the agent is woken as after a silence, and each wake says `the game's own AI leads your army, because you neither attacked nor retreated; an answer that attacks or retreats makes you lead again`; where this battle has no retreat, `the game's own AI leads your army, because you didn't attack; an answer that attacks makes you lead again`. Whether it retreats there is, for the log and my screen, goes by the battle alone, not by its realm's word: a line there would tell me of the word.
- When an answer is weighed, contact doesn't count for a formation that its order leads away: `fall back`, `retreat`, or a place farther from the enemy than it stands.
- An answer that comes then is weighed before anything of it is carried out: what its orders would come to for the formations as they stand, by the same rules. The written orders it brings are kept first, for one of its orders may go by them, and men it moves count in the formation they would go to, also in one that isn't there yet. `Neither`: nothing else of it is carried out, and it is told `the game's own AI leads your army until an answer attacks or retreats; this one did neither, and nothing of it was carried out`, where it has no retreat `the game's own AI leads your army until an answer attacks; this one didn't, and nothing of it was carried out`.
- Its places count in that as the marches they become, as if each were an order `go` there (battle-attack.late-place). What became of them is told after the weighing, never before: refused with the answer, each is told as in contract battle-loading, `nothing of that answer was carried out`, and no line says that somebody marches there.
- After it leads again the idling begins anew.
- Since Jan 1, 2027 (ticket B29) the usual numbers are 60 s, one wait, 60 s; before that 180 s, two waits, 180 s. They are the defaults of `BattleOptions`, `BattleAttackNumbers`, `BattleIdle` and `BattleAsking` alike.
- The attacker's part of the instructions has after its first point one more sentence (battle-attack.luring-idle): `Pulling back and standing until they come counts as standing idle, not as preparing an attack.` With one wait it reads `There can be one such wait until you attack again, ...`, with more `There can be 2 such waits until you attack again, ...`.
- The log, each when it happens: `the battle agent: as the attacker it stood 181 s without an attack (412 s); it is asked`, `... it waits 120 s for "the new men" (1 of 2)`, `... it neither attacked nor retreated; it is asked once more in 60 s`, `... it neither attacked nor retreated a second time: the game's AI takes the army over (540 s)`.
