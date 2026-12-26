using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// What my first battle against the agent changes, as far as it needs no game (ontology/contracts/battle-first-battle.md): the ground men really stand on, who has arrived, losses that wake it anew each time,
        /// what has changed since the last wake, places beside a formation, the gate's side, written orders' names and the settings. Written from the entries and the contract alone; each check begins with the id of the
        /// entry it tests, or with "contract".
        /// </summary>
        private static void BattleFirstBattleUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleFirstBattleBench();
                foreach (Action part in new Action[]
                {
                    bench.Blocks, bench.BlocksTurned, bench.BlocksStray, bench.BlocksOdd, bench.There, bench.ThereByHeight, bench.Arrived, bench.Distances,
                    bench.HeavyLosses, bench.HeavyAgain, bench.JoinedSince, bench.AHandful, bench.Retreating, bench.WholeArmy, bench.MovedAway, bench.NotKept, bench.NotKnown, bench.AsAtAshurz, bench.LongBattles,
                    bench.WhatFelledThem, bench.CaptainFalls, bench.ArrivedOnce, bench.Gathering, bench.NobodyMore, bench.NewMen, bench.BesideItself, bench.GateSide, bench.NamesOfOrders, bench.SettingsAsTheyShip
                })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleFirstBattleBench
        {
            private static string N(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);
            private static string Text(IEnumerable<string> l) => l == null ? "no wake" : l.Any() ? string.Join(" / ", l) : "nothing";
            private static string Show(double[] p) => p == null ? "null" : "[" + string.Join(", ", p.Select(N)) + "]";
            private static bool Near(double a, double b, double by) => Math.Abs(a - b) <= by;

            // ---------- the ground men stand on ----------

            /// <summary>Men in ranks: so many in each, so many ranks, so far apart, the middle of the front at x, y, looking along the angle. As x, y one after the other, or with the height too.</summary>
            private static List<double> Ranks(int files, int ranks, double apart, double x, double y, double degrees, double? z = null)
            {
                double a = degrees * Math.PI / 180, fx = Math.Cos(a), fy = Math.Sin(a);
                var l = new List<double>();
                for (int r = 0; r < ranks; r++)
                    for (int f = 0; f < files; f++)
                    {
                        double side = (f - (files - 1) / 2.0) * apart, back = r * apart;
                        l.Add(x - fx * back - fy * side); l.Add(y - fy * back + fx * side);
                        if (z != null) l.Add(z.Value);
                    }
                return l;
            }
            private static double[] Dir(double degrees) => new[] { Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180) };

            public void Blocks()
            {
                foreach (var (files, ranks, apart) in new[] { (20, 5, 1.0), (40, 3, 1.5), (10, 10, 1.0), (4, 30, 1.2) })
                {
                    double w = (files - 1) * apart, d = (ranks - 1) * apart;
                    double[] b = BattleBlocks.Of(Ranks(files, ranks, apart, 100, 50, 0), Dir(0));
                    Check(b != null && b.Length == 4 && Near(b[0], 100 - d / 2, 1.5) && Near(b[1], 50, 1.5) && Near(b[2], w, apart * 2 + w * 0.12) && Near(b[3], d, apart * 2 + d * 0.12), "battle-words.block: " + files + " men in a rank and " + ranks + " ranks, " + N(apart) + " m apart: the ground they stand on is " + N(w) + " m wide and " + N(d) + " m deep (" + Show(b) + ")");
                }
            }

            /// <summary>Its width is across the way it faces, whichever way that is.</summary>
            public void BlocksTurned()
            {
                foreach (double turn in new[] { 0.0, 30, 90, 137, 180, 270, 333 })
                {
                    double[] b = BattleBlocks.Of(Ranks(30, 5, 1, 10, -20, turn), Dir(turn));
                    Check(b != null && b[2] > 24 && b[2] < 33 && b[3] > 2.5 && b[3] < 7, "battle-words.block: 30 wide and 5 deep, facing " + N(turn) + " degrees: wide across it, deep along it (" + Show(b) + ")");
                }
                // men who face sideways to their ranks: what they stand on is then deep and narrow
                double[] s = BattleBlocks.Of(Ranks(30, 5, 1, 0, 0, 0), Dir(90));
                Check(s != null && s[2] < 7 && s[3] > 24, "battle-words.block: the same men facing along their ranks: now narrow and deep (" + Show(s) + ")");
            }

            /// <summary>One who ran off, or three on the stairs, don't make the block a hundred metres deep.</summary>
            public void BlocksStray()
            {
                foreach (int stray in new[] { 1, 3, 6 })
                {
                    List<double> men = Ranks(30, 5, 1, 0, 0, 0);
                    for (int i = 0; i < stray; i++) { men.Add(-90 - i * 25); men.Add(60 - i * 30); }
                    double[] b = BattleBlocks.Of(men, Dir(0));
                    Check(b != null && b[2] < 36 && b[3] < 10 && Near(b[0], -2, 4) && Near(b[1], 0, 4), "battle-words.block: 150 men together and " + stray + " far from all others: they are left out (" + Show(b) + ")");
                }
                // two thirds up on a wall and one third in the yard below, thirty metres off: these are no strays
                List<double> two = Ranks(20, 5, 1, 0, 0, 0);
                two.AddRange(Ranks(10, 5, 1, -30, 0, 0));
                double[] t = BattleBlocks.Of(two, Dir(0));
                Check(t != null && t[3] > 25, "battle-words.block: a hundred men here and fifty there, 30 m behind: they all stand on it (" + Show(t) + ")");
                Check(t != null && t[3] < 38, "battle-words.block: and it ends where the last of them stand, 34 m from the first: a distance measured from it is one to real men (" + Show(t) + ")");
                // two halves, and three groups in a row, near enough to each other to be no strays: never a block that reaches beyond the men
                foreach (double off in new[] { 10.0, 20, 30 })
                {
                    List<double> halves = Ranks(20, 4, 1, 0, 0, 0);
                    halves.AddRange(Ranks(20, 4, 1, -off, 0, 0));
                    double[] h = BattleBlocks.Of(halves, Dir(0));
                    Check(h != null && h[3] < off + 3 + 3, "battle-words.block: two halves, " + off + " m one behind the other: the block is no deeper than they stand (" + Show(h) + ", they stand " + (off + 3) + " m deep)");
                }
            }

            public void BlocksOdd()
            {
                Check(BattleBlocks.Of(new List<double>(), Dir(0)) == null && BattleBlocks.Of(null, Dir(0)) == null, "contract, blocks: without men there is none");
                double[] one = BattleBlocks.Of(new List<double> { 7, 8 }, Dir(45));
                Check(one != null && one[0] == 7 && one[1] == 8 && one[2] == 1 && one[3] == 1, "contract, blocks: one man stands on a metre by a metre (" + Show(one) + ")");
                double[] same = BattleBlocks.Of(new List<double> { 7, 8, 7, 8, 7, 8 }, Dir(0));
                Check(same != null && same.All(v => !double.IsNaN(v) && !double.IsInfinity(v)) && same[2] >= 0 && same[3] >= 0, "contract, blocks: three men on one spot give no endless number (" + Show(same) + ")");
                var rnd = new Random(5);
                bool sound = true;
                string odd = "none";
                for (int i = 0; i < 300; i++)
                {
                    List<double> crowd = Enumerable.Range(0, 2 * rnd.Next(1, 40)).Select(_ => rnd.NextDouble() * 200).ToList();
                    double[] b = BattleBlocks.Of(crowd, Dir(rnd.Next(360)));
                    if (b != null && !b.Any(v => double.IsNaN(v) || double.IsInfinity(v)) && b[2] >= 0 && b[3] >= 0 && b[2] <= 300 && b[3] <= 300) continue;
                    if (sound) odd = crowd.Count / 2 + " men at " + string.Join("/", crowd.Take(8).Select(v => v.ToString("0", CultureInfo.InvariantCulture))) + ": " + (b == null ? "no block" : Show(b));
                    sound = false;
                }
                Check(sound, "contract, blocks: three hundred crowds strewn by chance: always a block of real numbers, never larger than the crowd (first one that isn't: " + odd + ")");
            }

            // ---------- who has arrived ----------

            public void There()
            {
                double[] place = { 100, 50, 10 };
                Check(BattleBlocks.Within == 3 && BattleBlocks.Share == 0.7, "battle-talk.there-within: 3 m beyond their ranks' ground, and battle-talk.arrived-share: seven in ten (" + N(BattleBlocks.Within) + ", " + N(BattleBlocks.Share) + ")");
                List<double> men = Ranks(20, 5, 1, 100, 50, 0, 10);
                Check(BattleBlocks.There(men, place, Dir(0), 20, 5, true) == 100, "battle-talk.arrived: a hundred men in their ranks at their place: all of them stand there (" + BattleBlocks.There(men, place, Dir(0), 20, 5, true) + ")");
                // one man at a time, round a block 20 m wide and 6 m deep that looks along x: it reaches back from the front
                foreach (var (x, y, counts, where) in new[]
                {
                    (100.0, 50.0, true, "in the middle of the front"), (102.9, 50.0, true, "2.9 m before it"), (103.1, 50.0, false, "3.1 m before it"), (91.1, 50.0, true, "2.9 m behind the last rank"), (90.9, 50.0, false, "3.1 m behind the last rank"),
                    (97.0, 62.9, true, "2.9 m beside it"), (97.0, 63.1, false, "3.1 m beside it"), (97.0, 37.1, true, "2.9 m beside it on the other side"), (97.0, 36.9, false, "3.1 m beside it on the other side"), (400.0, 50.0, false, "300 m off")
                })
                    Check(BattleBlocks.There(new List<double> { x, y, 10 }, place, Dir(0), 20, 6, true) == (counts ? 1 : 0), "battle-talk.there-within: a man " + where + (counts ? " is there" : " isn't there"));
                foreach (double turn in new[] { 40.0, 90, 215 })
                {
                    men = Ranks(20, 5, 1, 100, 50, turn, 10);
                    men.AddRange(Ranks(10, 1, 1, 100 + 40 * Dir(turn)[0], 50 + 40 * Dir(turn)[1], turn, 10));
                    Check(BattleBlocks.There(men, place, Dir(turn), 20, 5, true) == 100, "battle-talk.arrived: facing " + N(turn) + " degrees too: a hundred there, and ten who ran 40 m ahead aren't (" + BattleBlocks.There(men, place, Dir(turn), 20, 5, true) + ")");
                }
                Check(BattleBlocks.There(new List<double>(), place, Dir(0), 20, 5, true) == 0 && BattleBlocks.There(null, place, Dir(0), 20, 5, true) == 0, "contract, blocks: nobody is nobody");
            }

            /// <summary>The wall and the yard below it have the same metres.</summary>
            public void ThereByHeight()
            {
                double[] wall = { 0, 0, 20 };
                foreach (var (z, counts) in new[] { (20.0, true), (22.9, true), (17.1, true), (23.1, false), (16.9, false), (12.0, false) })
                {
                    var man = new List<double> { 0, 0, z };
                    Check(BattleBlocks.There(man, wall, Dir(0), 10, 4, true) == (counts ? 1 : 0), "battle-talk.arrived: ordered onto a wall 20 m high, a man at " + N(z) + " m " + (counts ? "is there" : "stands below or above it, not there"));
                    Check(BattleBlocks.There(man, wall, Dir(0), 10, 4, false) == 1, "contract, blocks: in the field the height doesn't count");
                }
                List<double> men = Ranks(11, 2, 1, 0, 0, 0, 20);
                men.AddRange(Ranks(20, 8, 1, 1, 0, 0, 12));   // and 160 in the yard right below
                Check(BattleBlocks.There(men, wall, Dir(0), 11, 2, true) == 22, "battle-talk.arrived: as at Ashúrz: 22 on the stretch of wall and 160 in the yard under it: 22 are there (" + BattleBlocks.There(men, wall, Dir(0), 11, 2, true) + ")");
            }

            public void Arrived()
            {
                foreach (var (there, men, room, so) in new (int, int, int?, bool)[]
                {
                    (70, 100, null, true), (69, 100, null, false), (100, 100, null, true), (0, 100, null, false), (16, 178, 22, true), (15, 178, 22, false), (22, 178, 22, true), (70, 100, 500, true), (69, 100, 500, false), (1, 1, null, true), (0, 1, null, false), (3, 4, null, true), (2, 4, null, false)
                })
                    Check(BattleBlocks.Arrived(there, men, room) == so, "battle-talk.arrived-share: " + there + " of " + men + (room == null ? "" : ", ground for " + room) + ": " + (so ? "arrived" : "not arrived"));
                Check(!BattleBlocks.Arrived(0, 0, null), "contract, blocks: a formation without men hasn't arrived anywhere");
            }

            private static BattleFormation F(string name, int men, double ahead = 0, double beside = 0) => new BattleFormation
            {
                Name = name, Kind = name.Contains("archers") ? "archers" : name.Contains("cavalry") ? "cavalry" : "infantry", Men = men, Had = men, Fallen = 0, Fled = 0, Running = 0, Morale = 60, At = new[] { ahead, beside }, Map = new[] { ahead, -beside }, Facing = new[] { 1.0, 0 }, Heading = new[] { 1.0, 0 },
                Width = 40, Depth = 6, Speed = 0, Shape = "line", Contact = new List<string>()
            };
            private static BattleFormation Theirs(string name, double ahead, double beside) { BattleFormation f = F(name, 300, ahead, beside); f.Facing = new[] { -1.0, 0 }; return f; }
            private static BattleMoment Now(double t, params BattleFormation[] own) => new BattleMoment { T = t, Own = own.ToList(), Theirs = new List<BattleFormation> { Theirs("their infantry", 400, 0) }, General = new BattleGeneral { Name = "Rukhash", At = new[] { -30.0, 0 }, Map = new[] { -30.0, 0 } } };

            /// <summary>151 men were planned 92 m deep. What counts is where they stand.</summary>
            public void Distances()
            {
                BattleFormation a = F("archers", 151), e = Theirs("their infantry", 60, 0);
                a.Depth = 92; a.Width = 34; a.Facing = new[] { -1.0, 0 };   // the planned ranks reach 92 m towards the enemy, who stands at their back
                double planned = BattlePlaces.Gap(a, e);
                a.Centre = new[] { 3.0, 0 }; a.Block = new[] { 30.0, 6 };
                double real = BattlePlaces.Gap(a, e);
                Check(Near(real, 54, 1.5) && planned < 5, "battle-words.block: the ground between two formations is measured from where the men stand, 54 m, and not from ranks that were only planned (" + N(real) + ", planned " + N(planned) + ")");
                double[] m = BattlePlaces.Middle(a);
                Check(m != null && Near(m[0], 3, 0.01) && Near(m[1], 0, 0.01), "battle-words.block: and its middle is theirs (" + Show(m) + ")");
                e.Centre = new[] { 90.0, 0 }; e.Block = new[] { 40.0, 6 };
                Check(Near(BattlePlaces.Gap(a, e), 81, 1.5) && Near(BattlePlaces.Gap(e, a), 81, 1.5), "battle-words.block: the same for either side, from either of the two (" + N(BattlePlaces.Gap(a, e)) + ", " + N(BattlePlaces.Gap(e, a)) + ")");
                var w = new BattleWatch();
                w.Add(BattleWatch.Read(new Newtonsoft.Json.Linq.JObject { ["when"] = "distance('archers', 'their infantry') > 70 and distance('archers', 'their infantry') < 90", ["say"] = "so" }, out string fault), 0);
                var now = new BattleMoment { T = 5, Own = new List<BattleFormation> { a }, Theirs = new List<BattleFormation> { e } };
                Check(fault == null && w.Look(now).Count == 1, "battle-words.block: what orders and conditions ask goes by the same measure (" + fault + ")");
            }

            // ---------- losses that wake it ----------

            private const double Gap = 20, Quiet = 120, Silence = 60;
            private static BattleDesk Desk(double share = 0.25) => new BattleDesk(Gap, Quiet, Silence, share);
            private static readonly string[] None = new string[0];

            /// <summary>The fight has begun; that wake went out at 0 and was answered at 5.</summary>
            private static BattleDesk Begun(params BattleFormation[] own) { BattleDesk d = Desk(); d.Look(Now(0, own), None); d.Sent(0); d.Answered(5); return d; }

            /// <summary>The same formation later: so many fell, fled, joined and were moved away since.</summary>
            private static BattleFormation Then(BattleFormation f, int fallen = 0, int fled = 0, int joined = 0, int moved = 0)
            {
                BattleFormation g = F(f.Name, f.Men - fallen - fled + joined - moved, f.At[0], f.At[1]);
                g.Had = f.Had + joined; g.Fallen = f.Fallen + fallen; g.Fled = f.Fled + fled; g.Retreats = f.Retreats; g.Contact = f.Contact.ToList();
                return g;
            }
            private static bool Heavy(List<string> why, string whose, int lost, int of) => why != null && why.Any(w => w.StartsWith(whose + " has lost ") && w.Contains(" " + lost + " of its " + of + " men since the last wake"));

            public void HeavyLosses()
            {
                foreach (var (fallen, fled, wakes) in new[] { (95, 0, false), (96, 0, true), (60, 36, true), (60, 35, false), (383, 0, true) })
                {
                    BattleFormation inf = F("infantry", 383), rest = F("archers", 900);
                    if (fallen == 383) continue;   // that one is gone, and wakes for that
                    List<string> why = Begun(inf, rest).Look(Now(30, Then(inf, fallen, fled), rest), None);
                    Check(Heavy(why, "infantry", fallen + fled, 383) == wakes && (wakes || why == null), "battle-talk.lost-share: " + fallen + " fallen and " + fled + " fled of 383 since the last wake: " + (wakes ? "heavy, and it is told with both numbers" : "not a quarter of them yet") + " (" + Text(why) + ")");
                }
                BattleFormation a = F("infantry", 400);
                BattleDesk d = new BattleDesk(Gap, Quiet, Silence, 0.5);
                d.Look(Now(0, a, F("archers", 2000)), None); d.Sent(0); d.Answered(5);
                Check(d.Look(Now(30, Then(a, 150), F("archers", 2000)), None) == null, "battle-talk.lost-share: with a share of a half, 150 of 400 are none");
            }

            /// <summary>Each wake begins the count anew.</summary>
            public void HeavyAgain()
            {
                BattleFormation inf = F("infantry", 400), rest = F("archers", 3000);
                BattleDesk d = Begun(inf, rest);
                int wakes = 0;
                BattleFormation now = inf;
                for (int k = 1; k <= 4; k++)
                {
                    int lose = (int)Math.Ceiling(now.Men * 0.3);
                    int of = now.Men;
                    now = Then(now, lose);
                    List<string> why = d.Look(Now(30 * k, now, rest), None);
                    if (Heavy(why, "infantry", lose, of)) wakes++;
                    d.Sent(30 * k); d.Answered(30 * k + 5);
                    if (d.Look(Now(30 * k + 21, now, rest), None) != null) wakes = -100;   // and nothing new: no wake
                }
                Check(wakes == 4, "battle-talk.heavy-losses: three in ten lost, four times over: it is woken each time anew, counted from the wake before, and not in between (" + wakes + ")");
            }

            /// <summary>New men come as others fall: at Ashúrz that hid every loss after the first.</summary>
            public void JoinedSince()
            {
                BattleFormation inf = F("infantry", 300), rest = F("archers", 3000);
                List<string> why = Begun(inf, rest).Look(Now(30, Then(inf, 100, 0, 100), rest), None);
                Check(Heavy(why, "infantry", 100, 400), "battle-talk.lost-share: 300 there, 100 came and 100 fell: a hundred of 400, a quarter, though as many stand there as before (" + Text(why) + ")");
                why = Begun(inf, rest).Look(Now(30, Then(inf, 99, 0, 100), rest), None);
                Check(why == null, "battle-talk.lost-share: one less is less than a quarter (" + Text(why) + ")");
                // a formation that wasn't there at the last wake
                BattleFormation wing = Then(F("left wing", 0), 30, 0, 100);
                why = Begun(inf, rest).Look(Now(30, inf, rest, wing), None);
                Check(why != null && why.Any(w => w.StartsWith("left wing has lost 30 of its 100 men")), "contract, woken: one that is new since the last wake: all its men have joined, 30 of a hundred fell (" + Text(why) + ")");
            }

            public void AHandful()
            {
                foreach (var (men, lost, wakes) in new[] { (20, 9, false), (20, 10, true), (12, 9, false), (40, 10, true), (41, 10, false) })
                {
                    BattleFormation few = F("cavalry", men), rest = F("archers", 3000);
                    List<string> why = Begun(few, rest).Look(Now(30, Then(few, lost), rest), None);
                    Check(why != null == wakes, "battle-talk.least-lost: " + lost + " of " + men + (wakes ? " are ten or more, and a quarter" : lost < 10 ? ": a handful is never heavy" : ": not a quarter") + " (" + Text(why) + ")");
                }
            }

            /// <summary>Men who run because they were told to retreat are no losses.</summary>
            public void Retreating()
            {
                BattleFormation inf = F("infantry", 200), rest = F("archers", 3000);
                inf.Retreats = true;
                List<string> why = Begun(inf, rest).Look(Now(30, Then(inf, 10, 120), rest), None);
                Check(why == null, "contract, woken: told to retreat, 120 are off the field and ten fell: that is what they were told (" + Text(why) + ")");
                why = Begun(inf, rest).Look(Now(30, Then(inf, 60, 100), rest), None);
                Check(Heavy(why, "infantry", 60, 200), "contract, woken: but sixty who fell on the way are heavy, and only they are counted (" + Text(why) + ")");
            }

            public void WholeArmy()
            {
                BattleFormation[] own = { F("infantry", 400), F("archers", 400), F("cavalry", 463) };
                List<string> why = Begun(own).Look(Now(30, Then(own[0], 70), Then(own[1], 70), Then(own[2], 53)), None);
                Check(why != null && why.Count == 1 && why[0].StartsWith("your army has lost 193 of its 1263 men since the last wake"), "battle-talk.army-share: no formation lost a quarter, all together 193 of 1,263, more than 15 in a hundred: that wakes it (" + Text(why) + ")");
                why = Begun(own).Look(Now(30, Then(own[0], 63), Then(own[1], 63), Then(own[2], 63)), None);
                Check(why == null, "battle-talk.army-share: 189 of 1,263 are less than that (" + Text(why) + ")");
                // one of them is gone since: its men count too
                own = new[] { F("infantry", 1000), F("archers", 100), F("cavalry", 100) };
                why = Begun(own).Look(Now(30, Then(own[0], 90), Then(own[1], 100), own[2]), None);
                Check(why != null && why.Any(w => w.Contains("your army has lost 190 of its 1200 men")), "contract, woken: a formation that is gone since counts for the army, as far as its numbers were known (" + Text(why) + ")");
            }

            public void MovedAway()
            {
                BattleFormation inf = F("infantry", 400), rest = F("archers", 1000);
                List<string> why = Begun(inf, rest).Look(Now(30, Then(inf, 0, 0, 0, 300), Then(rest, 0, 0, 300)), None);
                Check(why == null, "battle-talk.heavy-losses: men I would call moved on: 300 went over to the archers, nobody fell: no losses (" + Text(why) + ")");
            }

            /// <summary>What was heavy ten seconds after a wake may be none when it can be told.</summary>
            public void NotKept()
            {
                BattleFormation inf = F("infantry", 300), rest = F("archers", 3000);
                BattleDesk d = Begun(inf, rest);
                List<string> early = d.Look(Now(10, Then(inf, 80), rest), None), later = d.Look(Now(25, Then(inf, 80, 0, 200), rest), None);
                Check(early == null && later == null, "contract, woken: 80 of 300 fell within ten seconds of a wake; until the next may go out 200 joined: 80 of 500 are none (" + Text(early) + "; " + Text(later) + ")");
                d = Begun(inf, rest);
                d.Look(Now(10, Then(inf, 80), rest), None);
                later = d.Look(Now(25, Then(inf, 120), rest), None);
                Check(Heavy(later, "infantry", 120, 300), "contract, woken: and when more fell, it is told with the number of now (" + Text(later) + ")");
                // after everything else, and while an answer is awaited nothing goes out
                d = Begun(inf, rest);
                later = d.Look(Now(25, Then(inf, 120), rest), new[] { "a ladder stands on the left side" });
                Check(later != null && later.Count >= 2 && later[0] == "a ladder stands on the left side" && later.Skip(1).All(w => w.Contains("since the last wake")), "contract, woken: losses stand after the other reasons (" + Text(later) + ")");
                d.Sent(25);
                Check(d.Look(Now(50, Then(inf, 250), rest), None) == null, "battle-talk.gap: while its answer is awaited it isn't woken again");
                d.Answered(51);
                later = d.Look(Now(52, Then(inf, 250), rest), None);
                Check(Heavy(later, "infantry", 130, 180), "contract, woken: then with what was lost since that wake went out: 130 of the 180 it had (" + Text(later) + ")");
            }

            public void NotKnown()
            {
                BattleFormation inf = F("infantry", 300), rest = F("archers", 3000);
                for (int which = 0; which < 4; which++)
                    foreach (bool before in new[] { true, false })
                    {
                        BattleFormation then = F("infantry", 300), now = Then(inf, 150), odd = before ? then : now;
                        if (which == 0) odd.Fallen = -1; else if (which == 1) odd.Fled = -1; else if (which == 2) odd.Had = -1; else odd.Fallen = null;
                        List<string> why = Begun(then, rest).Look(Now(30, now, rest), None);
                        Check(why == null || !why.Any(w => w.StartsWith("infantry has lost")), "contract, woken: " + new[] { "how many fell", "how many fled", "how many it has had", "how many fell" }[which] + " isn't known " + (before ? "at the last wake" : "now") + ": no made-up loss (" + Text(why) + ")");
                    }
            }

            /// <summary>549 to 669 s at Ashúrz: 1,207 men in 120 seconds, refilled all the while, and not one wake.</summary>
            public void AsAtAshurz()
            {
                BattleFormation[] own = { F("infantry", 257), F("infantry 2", 125), F("flank", 169), F("archers", 158), F("archers 2", 168), F("archers 3", 145), F("gate guard", 86) };
                own[0].Had = 1074; own[0].Fallen = 562; own[1].Had = 1076; own[1].Fallen = 836; own[2].Had = 338; own[2].Fallen = 169;
                BattleDesk d = Begun(own);
                var wakes = new List<string>();
                double sent = 0;
                for (double t = 5.5; t <= 120; t += 0.5)
                {
                    // ten men a second fall, nearly as many arrive; nobody formation is ever half empty
                    for (int i = 0; i < 5; i++) { int k = ((int)(t * 2) + i) % own.Length; if (own[k].Men > 20) own[k] = Then(own[k], 1, 0, i < 4 ? 1 : 0); }
                    List<string> why = d.Look(Now(t, own), None);
                    if (why == null) continue;
                    wakes.Add(N(t) + " s: " + string.Join(", ", why));
                    Check(t - sent >= Gap, "battle-talk.gap: never closer than " + N(Gap) + " s together (" + N(t - sent) + ")");
                    d.Sent(t); sent = t; d.Answered(t + 10);
                }
                Check(wakes.Count >= 3 && wakes.Count <= 6, "battle-talk.heavy-losses: ten men a second for two minutes, refilled nearly as fast: it is woken several times, not once in two minutes (" + wakes.Count + ": " + string.Join(" | ", wakes.Take(3)) + ")");
            }

            /// <summary>Three hundred battles made up by chance, against the plainest way of counting.</summary>
            public void LongBattles()
            {
                var wrong = new List<string>();
                int heavy = 0;
                for (int seed = 1; seed <= 300 && wrong.Count < 3; seed++)
                {
                    var r = new Random(seed);
                    var own = Enumerable.Range(1, r.Next(1, 5)).Select(i => F("infantry" + (i == 1 ? "" : " " + i), r.Next(30, 600))).ToArray();
                    BattleDesk d = Begun(own);
                    BattleFormation[] then = own;
                    double sent = 0;
                    for (double t = 5.5; t < 200; t += 0.5)
                    {
                        own = own.Select(f => { int lose = r.Next(4) == 0 ? r.Next(Math.Min(8, Math.Max(1, f.Men - 25))) : 0; return Then(f, lose, r.Next(20) == 0 && f.Men - lose > 40 ? 2 : 0, r.Next(6) == 0 ? r.Next(9) : 0); }).ToArray();
                        List<string> why = d.Look(Now(t, own), None);
                        bool may = t - sent >= Gap;
                        var should = new List<string>();
                        int all = 0, of = 0;
                        for (int i = 0; i < own.Length; i++)
                        {
                            int lost = own[i].Fallen.Value - then[i].Fallen.Value + own[i].Fled.Value - then[i].Fled.Value, had = then[i].Men + own[i].Had.Value - then[i].Had.Value;
                            all += lost; of += had;
                            if (lost >= 10 && lost >= 0.25 * had) should.Add(own[i].Name + " has lost " + lost + " of its " + had + " men");
                        }
                        if (all >= 10 && all >= 0.15 * of) should.Add("your army has lost " + all + " of its " + of + " men");
                        bool quiet = t - sent >= Quiet;
                        if ((why != null) != (may && (should.Count > 0 || quiet))) { wrong.Add("battle " + seed + ", " + N(t) + " s: " + Text(why) + ", should be " + Text(should)); break; }
                        if (why == null) continue;
                        string missing = should.FirstOrDefault(x => !why.Any(w => w.StartsWith(x)));
                        if (missing != null) { wrong.Add("battle " + seed + ", " + N(t) + " s: " + Text(why) + ", without: " + missing); break; }
                        string more = why.FirstOrDefault(w => w.Contains("since the last wake") && !should.Any(x => w.StartsWith(x)));
                        if (more != null) { wrong.Add("battle " + seed + ", " + N(t) + " s: " + more + ", should be " + Text(should)); break; }
                        int army = why.FindIndex(w => w.StartsWith("your army"));
                        if (army >= 0 && army != why.Count - 1) { wrong.Add("battle " + seed + ", " + N(t) + " s: the army stands before a formation: " + Text(why)); break; }
                        heavy += should.Count > 0 ? 1 : 0;
                        d.Sent(t); sent = t; then = own; d.Answered(t + 3);
                    }
                }
                Check(wrong.Count == 0 && heavy > 200, "battle-talk.heavy-losses: three hundred battles made up by chance, " + heavy + " wakes for losses: each when it is due and with the right numbers (" + (wrong.Count == 0 ? "nothing wrong" : string.Join(" | ", wrong)) + ")");
            }

            // ---------- what has changed ----------

            private static List<string> Changed(BattleMoment before, BattleMoment now) => BattleDesk.Changes(before, now) ?? new List<string>();

            public void WhatFelledThem()
            {
                BattleFormation inf = F("infantry", 400);
                inf.Fallen = 100; inf.Had = 500; inf.Felled = new BattleFelled { Arrows = 50, Engines = 30, Hand = 15, Other = 5 };
                BattleFormation now = Then(inf, 153);
                now.Felled = new BattleFelled { Arrows = 160, Engines = 65, Hand = 22, Other = 6 };
                List<string> c = Changed(Now(0, inf), Now(30, now));
                Check(c.Count == 1 && c[0].Contains("infantry") && c[0].EndsWith("; brought down by arrows and javelins 110, engines 35, weapons in the hand 7, something else 1"), "battle-talk.what-felled-them: 153 more fell: by what, since the last wake and not since the beginning (" + Text(c) + ")");
                now.Felled = new BattleFelled { Arrows = 50, Engines = 30, Hand = 168, Other = 5 };
                c = Changed(Now(0, inf), Now(30, now));
                Check(c.Count == 1 && c[0].EndsWith("; brought down by weapons in the hand 153"), "battle-talk.what-felled-them: only what brought somebody down (" + Text(c) + ")");
                now.Felled = null;
                c = Changed(Now(0, inf), Now(30, now));
                Check(c.Count == 1 && !c[0].Contains("brought down"), "battle-talk.sure-numbers: when it isn't known, nothing is said of it (" + Text(c) + ")");
                now = Then(inf); now.Felled = new BattleFelled { Arrows = 50, Engines = 30, Hand = 15, Other = 5 };
                Check(Changed(Now(0, inf), Now(30, now)).Count == 0, "contract, changes: nobody fell: no line");
            }

            public void CaptainFalls()
            {
                BattleFormation inf = F("infantry 2", 400), now = Then(inf);
                inf.Captain = "Dramthak";
                List<string> c = Changed(Now(0, inf), Now(30, now));
                Check(c.SequenceEqual(new[] { "infantry 2 has lost its captain, Dramthak" }), "battle-talk.captain-falls: its captain has fallen: it is told, by name (" + Text(c) + ")");
                now.Captain = "Dramthak";
                Check(Changed(Now(0, inf), Now(30, now)).Count == 0 && Changed(Now(0, Then(inf)), Now(30, Then(inf))).Count == 0, "battle-talk.captain-falls: he leads on, or it never had one: no line");
                c = Changed(Now(0, inf), Now(30));
                Check(!c.Any(l => l.Contains("captain")), "contract, changes: a formation that is gone is gone, nobody says that it lost its captain (" + Text(c) + ")");
            }

            public void ArrivedOnce()
            {
                BattleFormation arc = F("archers", 178), now = Then(arc);
                arc.There = 20; arc.Arrived = false; now.There = 150; now.Arrived = true;
                List<string> c = Changed(Now(0, arc), Now(30, now));
                Check(c.SequenceEqual(new[] { "archers has arrived: 150 of its 178 men stand at its place" }), "battle-talk.arrived: it has arrived: told once, with how many stand there (" + Text(c) + ")");
                now.Room = 22; now.There = 20;
                c = Changed(Now(0, arc), Now(30, now));
                Check(c.SequenceEqual(new[] { "archers has arrived: 20 of its 178 men stand at its place, there is no ground for more" }), "battle-talk.arrived: and that there is no ground for more (" + Text(c) + ")");
                now.Room = 500; now.There = 150;
                c = Changed(Now(0, arc), Now(30, now));
                Check(c.Count == 1 && !c[0].Contains("no ground"), "battle-talk.arrived: with ground for all it isn't said (" + Text(c) + ")");
                BattleFormation still = Then(now); still.There = 160; still.Arrived = true;
                Check(Changed(Now(0, now), Now(30, still)).Count == 0, "battle-talk.arrived: once, not at every wake");
                now.Arrived = false; now.There = 60;
                Check(!Changed(Now(0, arc), Now(30, now)).Any(l => l.Contains("arrived")), "battle-talk.arrived: not while only sixty are there");
                now.Arrived = true; now.There = 150; now.Room = null; arc.Arrived = null; arc.There = null;
                Check(Changed(Now(0, arc), Now(30, now)).Count(l => l.Contains("has arrived")) == 1, "contract, changes: also when it had no place at the last wake");
            }

            /// <summary>Some got there, too few for having arrived, and nobody more comes.</summary>
            public void Gathering()
            {
                double[] place = { 10, 20, 5 };
                foreach (var (there, men, room, so) in new (int, int, int?, bool)[] { (5, 100, null, true), (4, 100, null, false), (69, 100, null, true), (70, 100, null, false), (15, 178, 22, true), (16, 178, 22, false), (0, 100, null, false) })
                {
                    var g = new BattleGathering();
                    bool early = false, late = false;
                    for (double t = 0; t < 9.9; t += 0.5) early |= g.NoMore(place, there, men, room, t);
                    for (double t = 10; t <= 11; t += 0.5) late = g.NoMore(place, there, men, room, t);
                    Check(!early && late == so, "battle-talk.arrived: " + there + " of " + men + (room == null ? "" : ", ground for " + room) + " stand there for ten seconds and nobody more comes: " + (so ? "that is how many got there" : there < 5 ? "too few to say anything" : there == 0 ? "nobody" : "they have arrived, which is something else") + " (" + (early ? "too early; " : "") + late + ")");
                }
                var more = new BattleGathering();
                bool said = false;
                for (double t = 0; t < 60; t += 0.5) said |= more.NoMore(place, 5 + (int)(t / 9), 100, null, t);
                Check(!said, "battle-talk.arrived: one more every nine seconds: they are still coming");
                var fewer = new BattleGathering();
                said = false;
                for (double t = 0; t < 14; t += 0.5) said |= fewer.NoMore(place, 40 - (int)t, 100, null, t);
                Check(said, "battle-talk.arrived: men who fall there are nobody more who comes");
                var other = new BattleGathering();
                for (double t = 0; t <= 12; t += 0.5) other.NoMore(place, 30, 100, null, t);
                bool anew = other.NoMore(new double[] { 200, 20, 5 }, 30, 100, null, 12.5);
                Check(!anew, "battle-talk.arrived: sent to another place, the ten seconds begin anew (" + anew + ")");
                Check(!new BattleGathering().NoMore(null, 30, 100, null, 50), "contract, a formation: sent to no place: nothing to say");
            }

            public void NobodyMore()
            {
                BattleFormation arc = F("archers", 100), now = Then(arc);
                arc.There = 12; arc.Arrived = false; now.There = 34; now.Arrived = false; now.NoMore = true;
                List<string> c = Changed(Now(0, arc), Now(30, now));
                Check(c.SequenceEqual(new[] { "archers: only 34 of its 100 men got to its place, nobody more comes" }), "contract, changes: told as what it is, and not as arrived (" + Text(c) + ")");
                now.Room = 60;
                c = Changed(Now(0, arc), Now(30, now));
                Check(c.SequenceEqual(new[] { "archers: only 34 of its 100 men got to its place, nobody more comes; there is ground for 60" }), "contract, changes: with how many have ground there, when that is fewer than it has (" + Text(c) + ")");
                now.Room = 300;
                Check(Changed(Now(0, arc), Now(30, now)).SequenceEqual(new[] { "archers: only 34 of its 100 men got to its place, nobody more comes" }), "contract, changes: with ground for all it isn't said");
                BattleFormation still = Then(now); still.There = 34; still.Arrived = false; still.NoMore = true;
                Check(Changed(Now(0, now), Now(30, still)).Count == 0, "contract, changes: once");
                BattleFormation all = Then(now); all.There = 80; all.Arrived = true;
                c = Changed(Now(0, now), Now(30, all));
                Check(c.Count == 1 && c[0].Contains("has arrived: 80 of its 100 men"), "contract, changes: and when they come after all, they have arrived (" + Text(c) + ")");
            }

            public void NewMen()
            {
                BattleMoment a = Now(0, F("infantry", 100)), b = Now(30, F("infantry", 100)), c = Now(60, F("infantry", 100));
                b.NewMenAt = new[] { 221.2, -28.9 }; c.NewMenAt = new[] { 221.2, -28.9 };
                Check(Changed(a, b).SequenceEqual(new[] { "your new men arrive at [221, -29]" }) && Changed(b, c).Count == 0, "battle-talk.where-new-men: once it is known where they arrive, once (" + Text(Changed(a, b)) + "; " + Text(Changed(b, c)) + ")");
            }

            // ---------- places, sides, names, settings ----------

            /// <summary>"25 m left of itself" moved a formation by 25 m and its whole width.</summary>
            public void BesideItself()
            {
                BattleFormation f = F("infantry", 200, 60, 10);
                foreach (var (where, ahead, beside) in new[] { ("ahead of", 85.0, 10.0), ("behind", 35.0, 10.0), ("left of", 60.0, -15.0), ("right of", 60.0, 35.0) })
                {
                    double[] p = BattlePlaces.Beside(where, 25, f, 40, 6, true);
                    Check(p != null && Near(p[0], ahead, 0.01) && Near(p[1], beside, 0.01), "battle-words.beside-itself: 25 m " + where + " itself: it moves by 25 m and no more (" + Show(p) + ")");
                }
                double[] other = BattlePlaces.Beside("left of", 25, f, 40, 6, false);
                Check(other != null && Near(other[0], 60, 0.01) && Near(other[1], 10 - 20 - 25 - 20, 0.01), "battle-words.beside: beside another one, 25 m lie between the two (" + Show(other) + ")");
                f.Facing = new[] { 0.0, 1.0 };
                double[] turned = BattlePlaces.Beside("ahead of", 25, f, 40, 6, true);
                Check(turned != null && Near(turned[0], 60, 0.01) && Near(turned[1], 35, 0.01), "battle-words.beside-itself: ahead is the way it faces (" + Show(turned) + ")");
            }

            /// <summary>The gate can lie on any side, and "gate" means that one.</summary>
            public void GateSide()
            {
                foreach (string at in new[] { "left", "middle", "right" })
                {
                    var g = new BattleGround { Siege = true, Ax = 1, GateSide = at, Things = new List<BattleThing>() };
                    foreach (string side in new[] { "left", "middle", "right" }) if (side != "right" || at == "right") g.Things.Add(new BattleThing { Name = side == at ? "outer gate" : side + " wall", Kind = side == at ? "gate" : "wall", Side = side, State = side == at ? "shut" : "breached", X = 100, Y = side == "left" ? -80 : side == "right" ? 80 : 0, Width = 5 });
                    BattleMoment now = Now(10, F("infantry", 200));
                    string Ask(string side) => BattleCheck.Order(new BattleOrder { Formation = "infantry", Do = "hold side", Side = side }, now, g);
                    Check(Ask("gate") == null && Ask(at) == null, "battle-siege.side: the gate is on the " + at + " side: \"hold side gate\" is understood as that one (" + Ask("gate") + ")");
                    if (at != "right") Check(Ask("right") != null && Ask("right").Contains("right"), "battle-siege.side: a side this castle lacks is refused, by its name (" + Ask("right") + ")");
                    Check(Ask("middle") == null, "battle-siege.side: the middle is a side like the others (" + Ask("middle") + ")");
                }
                var none = new BattleGround { Siege = true, Ax = 1, Things = new List<BattleThing> { new BattleThing { Name = "left wall", Kind = "wall", Side = "left", State = "breached", X = 100, Y = -80 } } };
                Check(BattleCheck.Order(new BattleOrder { Formation = "infantry", Do = "hold side", Side = "gate" }, Now(10, F("infantry", 200)), none) != null, "battle-siege.gate-any-side: a castle whose gate nobody knows has no such side");
            }

            private const string Plain = "{'start': 'a', 'steps': {'a': {'order': {'do': 'stop'}, 'rules': [{'if': 'seconds > 5', 'end': true}]}}";
            private static BattleWritten Read(string json, out List<string> faults, string name = null) => BattleWritten.Read(json.Replace('\'', '"'), out faults, name);

            public void NamesOfOrders()
            {
                BattleWritten w = Read(Plain + "}", out List<string> faults, "shoot then keep");
                Check(w != null && w.Name == "shoot then keep" && faults.Count == 0, "battle-written.name-beside: the name stands beside the definition: that is enough (" + w?.Name + "; " + Text(faults) + ")");
                w = Read(Plain + ", 'name': 'shoot then keep'}", out faults, "Shoot then keep ");
                Check(w != null && faults.Count == 0, "battle-written.name-beside: in both places the same, but for capitals and spaces (" + Text(faults) + ")");
                w = Read(Plain + ", 'name': 'plug the gate'}", out faults, "shoot then keep");
                Check(w == null && faults.Any(f => f.Contains("plug the gate") && f.Contains("shoot then keep")), "battle-written.name-beside: two different names: a fault that names both (" + Text(faults) + ")");
                w = Read(Plain + "}", out faults);
                Check(w == null && faults.Count > 0, "battle-written.name-beside: no name anywhere: a fault (" + Text(faults) + ")");
                // 24: refused in the fight for a setting called "near", 204 men lost until the next answer
                foreach (string fn in new[] { "near", "distance", "abs", "coming" })
                {
                    w = Read("{'name': 'x', 'settings': {'" + fn + "': {'value': 30, 'min': 5, 'max': 90, 'says': 'm'}}, 'start': 'a', 'steps': {'a': {'order': {'do': 'stop'}, 'rules': [{'if': 'nearest_distance < " + fn + "', 'end': true}]}}}", out faults);
                    Check(w != null && faults.Count == 0, "battle-written.every-word: a setting may be called " + fn + ", for only what stands before a bracket is a function (" + Text(faults) + ")");
                    w = Read("{'name': 'x', 'init': {'" + fn + "': 'men'}, 'start': 'a', 'steps': {'a': {'order': {'do': 'stop'}, 'rules': [{'if': 'men < " + fn + " and distance(nearest) < 50', 'end': true}]}}}", out faults);
                    Check(w != null && faults.Count == 0, "battle-written.every-word: and so may something it remembers (" + fn + ": " + Text(faults) + ")");
                }
                foreach (string taken in new[] { "men", "nearest", "place", "seconds" })
                {
                    w = Read("{'name': 'x', 'settings': {'" + taken + "': {'value': 30, 'min': 5, 'max': 90, 'says': 'm'}}, 'start': 'a', 'steps': {'a': {'order': {'do': 'stop'}, 'rules': [{'if': 'seconds > 5', 'end': true}]}}}", out faults);
                    Check(w == null && faults.Any(f => f.Contains(taken)), "battle-written.every-word: but not like a word of the rules: " + taken + " (" + Text(faults) + ")");
                }
            }

            public void SettingsAsTheyShip()
            {
                BattleOptions o = BattleOptions.Read(new string[0]);
                Check(o.WaitUnplaced && o.LostShare == 0.25 && o.ArmyShare == 0.15 && o.LeastLost == 10 && string.IsNullOrWhiteSpace(o.Problem), "contract, settings: as they ship: it waits where I place nobody, a quarter, 15 in a hundred, ten men (" + o.WaitUnplaced + ", " + N(o.LostShare) + ", " + N(o.ArmyShare) + ", " + o.LeastLost + ")");
                o = BattleOptions.Read(new[] { "battle_wait_unplaced = off", "battle_army_share = 0.3", "battle_least_lost = 25" });
                Check(!o.WaitUnplaced && o.ArmyShare == 0.3 && o.LeastLost == 25 && string.IsNullOrWhiteSpace(o.Problem), "contract, settings: and each can be set");
                BattleOptions back = BattleOptions.Read(o.Written().Replace("\r\n", "\n").Split('\n'));
                Check(!back.WaitUnplaced && back.ArmyShare == 0.3 && back.LeastLost == 25, "contract, settings: and is read back as it was written");
                foreach (var (line, ok) in new[] { ("battle_army_share = 0.01", 1), ("battle_army_share = 2", 1), ("battle_least_lost = 0", 2), ("battle_least_lost = 5000", 2), ("battle_least_lost = many", 2) })
                {
                    o = BattleOptions.Read(new[] { line });
                    Check(o.ArmyShare >= 0.05 && o.ArmyShare <= 0.9 && o.LeastLost >= 1 && o.LeastLost <= 200, "contract, settings: [" + line + "] never gets out of its limits (" + N(o.ArmyShare) + ", " + o.LeastLost + ")");
                }
            }
        }
    }
}
