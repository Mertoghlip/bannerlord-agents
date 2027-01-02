# Follow me: two wings beside and behind me

My bodyguards on "follow me" (entries mods.follow-*). The code lies in my own mod TFAOMFixes, not here; this page says what can be called and what comes back, so that it can be checked without reading how it is done.

Units: metres, seconds, metres a second. The ground is flat here: x and y as the game has them. "Left" and "right" are mine, seen the way I ride.

## 1. The plan for one moment: `TFAOMFixes.FollowPlan`

No game types. One object for one battle; it remembers the way I rode, who rides where, and the way I came.

| Member | What |
|---|---|
| `double Back, LaneWidth, LaneTime, FightNear, TurnPace, Still, GroundWait` | the settings mods.follow-back, -lane-width, -lane-time, -fight-near, -turn-pace (degrees a second), -still, -ground-wait; they can be set before the first step |
| `Func<double,double,double,double,bool> Ground` | (fromX, fromY, toX, toY): can a horse ride from the first point to the second in a straight line, over ground it can walk on and inside the field? The plan asks nothing else of the ground: water, a cliff, the side of a bridge and the field's edge are all "no". Not set: yes everywhere |
| `List<Told> Step(double time, double x, double y, double vx, double vy, double lookX, double lookY, IList<Rider> riders)` | one look: the time, where I am, how I ride, the way I look, and every bodyguard it is to steer now. One `Told` for each rider, in the same order |
| `class FollowPlan.Rider { int Id; double X, Y, Vx, Vy, Top, Enemy; }` | Id: his own number, the same in every step. Top: what his horse can do. Enemy: how far the nearest enemy is (infinite when none) |
| `class FollowPlan.Told { int Id; double X, Y, Speed, FaceX, FaceY, AimX, AimY; int Wing; bool MakesWay; }` | X, Y: his place now. Speed: the most he may ride, 0 to his Top. Face: the way he is to look. Wing: -1 left, 1 right, 0 in file behind me. MakesWay: he is in my lane and rides out of it; X, Y is then the point he rides out to. Aim: the point to ride for that is handed to the engine, farther ahead of him than his place, because the game's riders brake for a point as if it stood still |

What holds:
- **Places** (mods.follow-places): two wings of the same size, or one man more in one. No place inside my lane; the nearest row `Back` behind me and outside the lane to the side, the others farther back or farther out. Two riders never have the same place, nor places nearer to each other than 2 m (in file too; only whoever stays where he is, is excepted). When men fall, the others move up, but not while any of them has an enemy at `FightNear` or nearer.
- **Behind me** (mods.follow-front): against the way I ride; slower than `Still`, the way I rode last; if I have not ridden yet, the way I look in the first step with riders (it isn't followed while they ride: they would circle with my look). Both the way I rode and the way I came are remembered through steps without riders.
- **Turning** (mods.follow-turn): the way the wings go by turns after mine by at most `TurnPace` a second, by the shorter side. So after a turn of half a circle a place may lie in front of me for at most 180 / `TurnPace` seconds, and never farther ahead of me than the last row lay behind. Inside my lane never: a place that would lie in it is moved to the lane's side.
- **Changing sides** (mods.follow-sides): all riders together, when the sum of their ways is then at least 15 in a hundred shorter. While any of them has an enemy at `FightNear` or nearer, nobody changes his wing or his row.
- **My lane** (mods.follow-lane): from me forwards, the way I really ride at this moment (not the wings' way), my speed times `LaneTime` long, and `LaneWidth` wide. Slower than `Still`: none.
- **Making way** (mods.follow-way): a rider in my lane without an enemy near gets a point outside it on the nearer side (he comes towards me: past me, else ahead of him); if the ground refuses that (`Ground` is asked from him to the point), on the other side; if it refuses both, a point straight ahead of me beyond the lane's end or as far as the ground goes, and his full speed; and if no ground is there either, his place, without being told to make way. A rider in a fight is not told to make way.
- **In a fight** (mods.follow-fight-stay): while I ride at least twice `Still`, his Speed and Aim are like everybody's. Slower than that: Aim is his place itself and his Speed his Top.
- **Speed** (mods.follow-speed): behind his place, seen the way I ride, or level with it: the root of (my speed squared + 7 x his distance to the place), at most his Top. That is as fast as he can ride and still be down to my speed there, braking with 3.5 m/s2 as the game's horses do. At his place: mine. Ahead of it, while I ride at least twice `Still`: less than mine. Slower than that, or when I stand, the same root holds from whatever side he comes. Nobody more than his Top. While he makes way: at least mine or 7 m/s, whichever is more, up to his Top.
- **Ground** (mods.follow-ground): `Ground` is asked from me to the place. Refused: he gets a place behind me on the way I came, in file with the others who got none, at least `Back` behind me. The way I came is known from the first step on. While it is too short: straight on from its oldest point against the way I ride, as far as `Ground` (asked from that point) allows. None there either: he stays where he is. A rider whose place was allowed less than `GroundWait` ago keeps that point and his wing for so long, unless another's place is nearer to it than 2 m or it lies in my lane. A place that jumps more than 15 m in one step (I was put somewhere else) makes that way begin anew.
- **Aim**: never on ground that `Ground` refuses both from him and from me, and never ahead of me inside my lane, except for a rider who can only ride on ahead of me. When I stand: the place itself.
- Numbers that aren't numbers (NaN), no riders, one rider, and steps with the same time or a later one after a pause throw nothing.

## 2. Is it on for this man? `FollowPlan.WhyNot`

`static string WhyNot(bool on, bool storm, bool meUp, bool meRides, bool followsMe, bool guard, bool manUp, bool manRides)`: null when it acts for him, else why it doesn't, in a few words. on: the switch. storm: a storm of a castle or town. followsMe: the order in force in his formation is "follow", and the one followed is me. guard: he is one of my bodyguards.

## 3. In the game: `TFAOMFixes.FollowWings`

| Member | What |
|---|---|
| `static bool Steers(Agent man)` | it has given him his place in the last moment |
| the point to ride for (Aim) and the way to look | through `Agent.GetBaseFormationFrame` |
| his place (X, Y) | through `Formation.GetCurrentGlobalPositionOfUnit` |
| the limit | through `HumanAIComponent.GetDesiredSpeedInFormation`, as a share of what his horse can do |
| `static string Cmd(List<string> args)` | the console's word: "on", "off", nothing |
| `follow_wings.txt` | on or off, looked at once a second of a battle |

It is off while the armies are set up before a battle. A frame is let pass by the mission behaviour `FollowWingsBattle.OnMissionTick(dt)`.
