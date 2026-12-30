# Contract: battle-attack (as the attacker the enemy's agent attacks or retreats)

What the builders and the tester agree on: names, shapes and the wording of what is read. What must happen is in the entries (area battle-attack). Meant is always the enemy's agent; nothing here holds for my lieutenant, and nothing he reads or is told changes. Classes without game types stand in `src/BannerlordAgents/Battle/BattleAttack.cs`, namespace `BannerlordAgents.Battle`. Times are the battle's own, in seconds. Nothing here throws.

## 1. The attacker, and an attack under way

```csharp
internal static class BattleAttack
{
    /// It is the attacker, as far as that is known. kind, side and siege as BattleAbout has them.
    internal static bool Attacker(string kind, string side, bool siege);
    /// An attack is under way in a formation. order: what it is doing ("go", "charge" ...; of a written order the step it is in; null: nothing). along: it takes a ram or a tower along.
    /// nearer: how many metres nearer to the closest enemy formation its place lies than it stands now; null: its order has no place, or no enemy formation is known.
    internal static bool UnderWay(bool contact, string order, bool along, double? nearer, double clearly = 20);
    /// Enough men take part. share: 0 to 1.
    internal static bool Enough(int attacking, int men, double share = 0.25);
    /// What an answer comes to, over all formations that have men, after it was carried out.
    internal static BattleActs Of(IEnumerable<BattleActing> formations, double share = 0.25);
}
internal sealed class BattleActing { public int Men; public bool Attacks, Retreats; }
internal enum BattleActs { Neither, Attacks, Retreats }
```

- `Attacker`: side `attacker` and a kind that `BattleKinds` has, an ambush left out; or side `attacker` and siege. Anything missing or unknown: false.
- `UnderWay`: true in contact, whatever the order; true for `charge`, `advance`, `storm`, `strike`; for `work` when `along`; for any order with a place when `nearer` is at least `clearly`. Else false, so also for `stop`, `follow`, `fall back`, `retreat`, `hold side`, `leave`, no order, and a word that isn't known.
- `Enough`: `attacking >= share * men`, and `attacking > 0`. No men: false.
- `Of`: `Retreats` when every formation with men retreats, and there is one; else `Attacks` when the men of the attacking ones are enough of all these men; else `Neither`. Formations with no men don't count.

## 2. Standing idle

```csharp
internal sealed class BattleIdle
{
    internal BattleIdle(double after = 180, double losses = 0.02, double share = 0.25);
    /// At each look. men: the agent's on the field; attacking: those of them in formations with an attack under way; mine: all my men in this battle, those still to come included;
    /// lost: how many of mine have fallen or fled so far. -1: not known. Gives Idle.
    internal bool Look(double t, int men, int attacking, int mine, int lost);
    internal bool Idle { get; }
    /// For how long no attack with enough men was under way, at the last look (s).
    internal double For { get; }
}
```

- The clock begins with the first look, which is the beginning of the fight, and anew at each look at which enough men attack or nobody of the agent's is on the field.
- Idle: `For >= after`, and of mine fewer than `losses * mine` were lost in the last `after` seconds. My losses not known, or none of my men: only the clock counts.
- Losses that come late can end the idling without an attack; when that share is no longer reached, it stands idle again.

## 3. Asked for an attack or a retreat

```csharp
internal sealed class BattleWaits { public string For; public double Seconds; }   // what an answer says of a wait; For null or empty, or Seconds not above 0: it isn't one
internal enum BattleAsked { NotAsked, Acts, Waits, ToldAgain, HandOver }
internal sealed class BattleAsking
{
    internal BattleAsking(bool mayRetreat, double waitMost = 180, int waitsMost = 2, double again = 60);
    /// At each look, after BattleIdle. quiet: nothing may be asked now (battle-attack.no-asking). idleFor: BattleIdle.For. Gives the cause of a wake, each once; null: none.
    internal string Look(double t, bool idle, bool quiet, double idleFor);
    /// An answer to a wake has been carried out; asked: that wake carried one of the causes that Look gave.
    internal BattleAsked Answered(double t, BattleActs acts, BattleWaits waits, bool asked);
    /// What the agent is told of its last answer because of this; null: nothing.
    internal string Told { get; }
    /// Waits since the last attack that ended the idling.
    internal int Waited { get; }
}
```

| What happens | What it gives |
|---|---|
| idle, nothing asked yet, not quiet | `Look` gives cause A once |
| an answer to it attacks or retreats | `Acts`. Nothing is asked until it stands idle anew, for the whole time |
| it waits as it may, and fewer than `waitsMost` waits so far | `Waits`; when its time is up and it still stands idle, `Look` gives cause B once |
| the same with more seconds than `waitMost` | `Waits` for `waitMost`; `Told`: `you may wait 180 s at most: you are asked again then` |
| it does neither, or its wait isn't allowed | `ToldAgain`; `Told` as below; after `again` seconds `Look` gives cause C once |
| the answer to cause C does neither, or waits | `HandOver` |
| an answer to a wake without such a cause | `NotAsked`, unless it acts: then `Acts`, and what was asked is closed |
| while a wait runs or before cause C comes, `idle` becomes false | what was asked is closed; the count goes back to 0 |
| quiet | no cause; what was asked is closed. The count stays |

The count goes back to 0 only at a look at which `idle` is false after it was true. An answer that acts leaves it as it is until then.

The causes, with the numbers of the case:
- A: `you are the attacker, and for 180 s there was no attack: attack, or retreat`
- B: `your wait is over ("the new men"): attack, or retreat`
- C: `still no attack and no retreat: if this answer brings neither, the game's own AI takes your army over`

Without a retreat the end of A and B is `: attack`, and C is `still no attack: if this answer brings none, the game's own AI takes your army over`.

`Told` after an answer that brought neither: `you are the attacker, and this was neither an attack nor a retreat. In 60 s you are asked again; if that answer brings neither, the game's own AI takes your army over`. Without a retreat: `you are the attacker, and this was no attack. In 60 s you are asked again; if that answer brings none, the game's own AI takes your army over`. In front of it, when a wait wasn't allowed: `you have waited 2 times since your last attack, and that is all there is; ` or `a wait needs "for" and "seconds"; `.

## 4. The answer

A field of its own beside `orders`: `"waits": {"for": "the new men", "seconds": 120}`. `BattleAnswer.Waits` has it, null without one. One that can't be read is a fault like any other, and the rest counts. It stands beside orders or alone. It gives no order, and with it alone an answer isn't one that leads.

## 5. What the agent reads

- `BattleRetreat.Means` (contract battle-retreat) begins for an attacker with: `You are the attacker: your side came to fight, and the other side needn't come to you. Waiting takes no field.` Then, where it may retreat, ` You attack and try to take the field, or you retreat.`, else ` You attack and try to take the field.`
- `Room.Instructions(language, garrison = false, retreat = true, attack = null)`: `attack` is a `JObject` with the numbers of section 6, null for no attacker. With null the text is word for word what it was for the same battle without this part. With it, it has a part that begins with the line `You are the attacker` and says: what stands above; when it counts as standing idle and what counts as an attack, with the numbers; that it is asked then; the field `waits`, how long and how often; what follows on an answer that brings none of these; and that the game's own AI leads until an answer attacks or retreats. Where it has no retreat, the part doesn't offer one.
- `Role.Enemy.Instructions(language, battle)` chooses by `about.attack`. It is told facts and rules, no advice on how to attack.

## 6. The numbers

`BattleAbout.Attack` (JSON `attack`), null when nothing is asked: the agent isn't the attacker, or `battle_attack` is off. Fields: `idle_after` (s), `idle_losses` (percent), `enough_men` (percent), `nearer` (m), `wait_most` (s), `waits_most`, `asks_again` (s).

In `battle.txt`, read as each battle opens:

| Key | What | As it comes | Limits |
|---|---|---|---|
| `battle_attack` | the enemy's agent is asked for an attack or a retreat when it stands idle as the attacker | on | on, off |
| `battle_attack_idle` | seconds without an attack after which it is asked | 180 | 60 to 900 |
| `battle_attack_losses` | percent of all my men that must be lost in that time for it not to count as idle | 2 | 1 to 20 |
| `battle_attack_wait` | seconds one wait may last | 180 | 30 to 600 |
| `battle_attack_waits` | waits between two attacks | 2 | 0 to 10 |

The other three (`enough_men` 25, `nearer` 20, `asks_again` 60) are fixed in the code.

## 7. In the game (a reader checks it)

- What a formation does is taken from its order in force, or the step of its written order, and its place as the module knows it. `nearer` is measured from its front to the middle of the enemy formation closest to it, on the ground: that distance less the same from its place.
- A cause goes out like any other of a wake: with the gathered ones, the least gap kept. The answer to it is the one to the wake that carried it.
- `HandOver` gives the army back as silence does, not for good. `BattleLead.Back` gets `it neither attacked nor retreated` (without a retreat `it didn't attack`), and the line on my screen has the same words. From then on the agent is woken as after a silence, and each wake says `the game's own AI leads your army, because you neither attacked nor retreated; an answer that attacks or retreats makes you lead again`.
- An answer that comes then is weighed before anything of it is carried out: what its orders would come to for the formations as they stand, by the same rules. `Neither`: nothing of it is carried out, and it is told `the game's own AI leads your army until an answer attacks or retreats; this one did neither, and nothing of it was carried out`.
- After it leads again the idling begins anew.
- The log, each when it happens: `the battle agent: as the attacker it stood 181 s without an attack (412 s); it is asked`, `... it waits 120 s for "the new men" (1 of 2)`, `... it neither attacked nor retreated; it is asked once more in 60 s`, `... it neither attacked nor retreated a second time: the game's AI takes the army over (540 s)`.
