# Contract: retreat-rest (an army that has retreated from me keeps away from me for a while)

**Since 0.45.1 this lies still:** no battle allows a retreat (battle-retreat.every-battle), so none is made and nothing new comes into the table. A rest that a save brings along runs out as before.

What the builders and the tester agree on: names and shapes. What must happen is in the entries battle-retreat.goes-away, rest and rest-*. It touches the map's orders only for lords whose party made a retreat in the open against me (contract battle-retreat, section 5). With an empty table not one move of any lord changes, and no line of the news.

## 1. The table

`src/BannerlordAgents/RetreatRest.cs`, namespace `BannerlordAgents`, without game types. Hours are the campaign's own (`CampaignTime.ToHours`). It is used from the game's thread and from the helper, and guards itself.

```csharp
internal static class RetreatRest
{
    internal sealed class Row { public string Party, Realm; public double From, Until; public int Poke; }
    /// A retreat was made. parties: the ids of the lords' parties of that side that are left; realmOf: a party's realm; lastPoke: the highest number a message to that realm's agent has had in this
    /// campaign, -1 when it has no agent; myRealm: mine, whose parties are never taken in. hours: battle_retreat_rest; 0 or less: nothing new is kept, and older rows stay. A party that is in it already
    /// gets the new row.
    internal static void Made(IEnumerable<string> parties, Func<string, string> realmOf, Func<string, int> lastPoke, string myRealm, double now, double hours);
    /// The row that holds now, null when none does.
    internal static Row Of(string party, double now);
    /// An order that answers message `poke` is held back from me now. -1: an order without a message.
    internal static bool Holds(string party, int poke, double now);
    /// The rows of a realm that still have int.MaxValue get this number; From and Until stay. Gives how many there were.
    internal static int Number(string realm, int poke);
    /// The realms that have such a row that holds now.
    internal static List<string> Unnumbered(double now);
    internal static void Reset();
    /// For the save's orders file, null when nothing holds: [{"party","realm","from","until","poke"}].
    internal static JArray Write(double now);
    /// From the save's orders file, added to what is there (the caller calls Reset first); a row that can't be read is left out. now: the hour loaded.
    internal static void Read(JToken rows, double now);
}
```

- `Of`: a row whose `Until` is later than `now`. `From` isn't later than `now` in a save that holds the battle; a row from after the hour loaded is left out by `Read`.
- The numbers rise for ever, over loads and new starts of the war room too; a session in which no message was sent yet has the highest one of before.
- In the game `Made` is called at once with `int.MaxValue` for each realm, so that every order counts as old, and the helper then puts the right number in, with the same end (`Number`). As long as a row with `int.MaxValue` stands, the helper tries again at each hourly look, also after a load; what it puts in is the highest number of the campaign at the retreat, or, when that is no longer known, the highest one now. When it can't, the log says so once. A number an agent has written into its order that is higher than any given so far counts as the number of the message the answer belongs to.
- `Holds`: there is such a row and `poke` isn't higher than its `Poke`. An order's number is that of the message it answers (`HandOrder.Poke`); it stays with it through next orders, the guard that begins by itself, the time in an army, and a save and a load.
- The save's orders file has the rows under `rests`, beside `hosts`. A load clears the table and then reads the save's. A save without them: nothing holds.
- `PartyRow.RestsTill` (hours, `NaN` when nothing holds) and `PartyRow.RestsPoke` (int, -1 then) give the runner the same, in the hourly copy.

## 2. What it changes

- **Me** here: my own party, and every party of an army I ride in.
- An order that is held doesn't move him at me: no attack on me, no strike at me from a guard or a harassing, no breaking out at me, no relief of a place that I besiege myself, and no joining a fight against me. A siege of a place that I am in stays, but isn't stormed. A village that I am in, or no farther than 3 from, isn't raided. The attack waits and is tried again at each hourly look, so it goes on by itself when the time is up. The hours held don't count for an order's own "comes no closer".
- As the retreat is made, a lord whose move is aimed at me holds his place at once; so does one whose order would send him at me right after a load.
- For him I and those with me are a danger like any other enemy (`orders.shelters`, with his order's own number). When I am that much stronger he goes to shelter; when I am not, and his order is nothing but this attack, he stands where the retreat set him down. A guard goes back to his round and may strike at others; lords who close in on me together stop doing so.
- An attack on another enemy, a siege, and help for another lord against anybody else go on.
- A new order carries a higher number and isn't held. The very same order given again isn't started anew, but it takes the new number, and then it isn't held either; its receipt says that he goes at me again now. `adjust` changes no number.
- Out of sight, an attacking order rides to where its enemy was last seen: that is held too when the enemy is me. One that only shadows me goes on.
- An order's own limits that run on hours ("nobody has seen him for 6 hours", "comes no closer") don't count the hours in which its own move against me is held, and begin anew afterwards. Only then: who gathers an army, brings food or guards elsewhere meanwhile has his limits as always. The rules of the order go on running, so peace, my capture or a fallen place still end it.
- A held order isn't reported as turned away, stuck, given up, given again, not set out, or as a storm that hasn't begun, because of this.
- A new order that leads him at me takes the game's own word back too (the next point), for him and all who march with him: while it stands, a lord who has reached me only talks and lets me go.
- `SetDoNotAttackMainParty` is set for the same hours, rounded up, for these parties, for lords without an order.
- His realm's agent reads until when it rests, with the report of the battle (contract battle-report): `Your orders against <my name>'s party rest until <date and hour> for the lords who retreated with that army; an attack you order anew goes at once, also the same order again (adjust doesn't lift this).` When one of them besieges a place I am in: ` A storm on <place> waits as long.`
- The log: `<n> parties that retreated keep away from the player until day <x>, hour <h>`.
