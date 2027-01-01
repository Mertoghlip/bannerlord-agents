# Follow me: two wings beside and behind me

My bodyguards on "follow me" (entries mods.follow-*). The code lies in my own mod TFAOMFixes, not here; this page says what can be called and what comes back, so that it can be checked without reading how it is done.

Units: metres, seconds, metres a second. The ground is flat here: x and y as the game has them. "Left" and "right" are mine, seen the way I ride.

## 1. The plan for one moment: `TFAOMFixes.FollowPlan`

No game types. One object for one battle; it remembers the way I rode, who rides where, and the way I came.

| Member | What |
|---|---|
| `double Back, LaneWidth, LaneTime, FightNear, TurnPace, Still` | the settings mods.follow-back, -lane-width, -lane-time, -fight-near, -turn-pace (degrees a second), -still; they can be set before the first step |
| `Func<double,double,double,double,bool> Ground` | (fromX, fromY, toX, toY): can a horse ride from the first point to the second in a straight line, over ground it can walk on and inside the field? The plan asks nothing else of the ground: water, a cliff, the side of a bridge and the field's edge are all "no". Not set: yes everywhere |
| `List<Told> Step(double time, double x, double y, double vx, double vy, double lookX, double lookY, IList<Rider> riders)` | one look: the time, where I am, how I ride, the way I look, and every bodyguard it is to steer now. One `Told` for each rider, in the same order |
| `class Rider { int Id; double X, Y, Vx, Vy, Top, Enemy; }` | Id: his own number, the same in every step. Top: what his horse can do. Enemy: how far the nearest enemy is (infinite when none) |
| `class Told { int Id; double X, Y, Speed, FaceX, FaceY; int Wing; bool MakesWay; }` | X, Y: his place now. Speed: the most he may ride, 0 to his Top. Face: the way he is to look. Wing: -1 left, 1 right, 0 in file behind me. MakesWay: he is in my lane and rides out of it; X, Y is then the point he rides out to |

What holds:
- **Places** (mods.follow-places): two wings of the same size, or one man more in one. No place inside my lane; the nearest row `Back` behind me, the others farther back. Two riders never have the same place, nor places nearer to each other than 2 m (in file too).
- **Behind me** (mods.follow-front): against the way I ride; slower than `Still`, the way I rode last; if I have not ridden yet, the way I look.
- **Turning** (mods.follow-turn): the way the wings go by turns after mine by at most `TurnPace` a second, by the shorter side. So after a turn of half a circle a place may lie in front of me for at most 180 / `TurnPace` seconds, and never farther ahead of me than the last row lay behind. Inside my lane never: a place that would lie in it is moved to the lane's side.
- **Changing sides** (mods.follow-sides): all riders together, when the sum of their ways is then at least 15 in a hundred shorter. Never while any of them has an enemy at `FightNear` or nearer.
- **My lane** (mods.follow-lane): from me forwards, the way I really ride at this moment (not the wings' way), my speed times `LaneTime` long, and `LaneWidth` wide. Slower than `Still`: none.
- **Making way** (mods.follow-way): a rider in my lane without an enemy near gets a point outside it on the nearer side; if the ground refuses that, on the other side; if it refuses both, a point straight ahead of me beyond the lane's end or as far as the ground goes, and his full speed. A rider in a fight keeps his place and is not told to make way.
- **Speed** (mods.follow-speed): behind his place, seen the way I ride: more than mine, growing with the distance, his Top from 25 m on at the latest. At his place: mine. Ahead of it: less than mine. Nobody more than his Top. While he makes way: at least mine or 7 m/s, whichever is more, up to his Top.
- **Ground** (mods.follow-ground): `Ground` is asked from me to the place. Refused: he gets a place behind me on the way I came, in file with the others who got none, at least `Back` behind me. The way I came is known from the first step on; while it is still too short he gets its oldest point.
- Numbers that aren't numbers (NaN), no riders, one rider, and steps with the same time or a later one after a pause throw nothing.

## 2. Is it on for this man? `FollowPlan.WhyNot`

`static string WhyNot(bool on, bool storm, bool meUp, bool meRides, bool followsMe, bool guard, bool manUp, bool manRides)`: null when it acts for him, else why it doesn't, in a few words. on: the switch. storm: a storm of a castle or town. followsMe: the order in force in his formation is "follow", and the one followed is me. guard: he is one of my bodyguards.

## 3. In the game: `TFAOMFixes.FollowWings`

| Member | What |
|---|---|
| `static bool Steers(Agent man)` | it has given him his place in the last moment |
| the place and the way to look | through `Agent.GetBaseFormationFrame` |
| the limit | through `HumanAIComponent.GetDesiredSpeedInFormation`, as a share of what his horse can do |
| `static string Cmd(List<string> args)` | the console's word: "on", "off", nothing |
| `follow_wings.txt` | on or off, looked at once a second of a battle |

A frame is let pass by the mission behaviour `FollowWingsBattle.OnMissionTick(dt)`.
