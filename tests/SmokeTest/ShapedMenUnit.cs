using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The men of a shaped formation, without the game (ontology/contracts/battle-shaped.md, sections 1, 5 and 9): who goes to which place (ShapedOrder.Who), each man's own place on a castle's walls and who follows
        /// whom there (ShapedSeats), and the three settings in battle.txt. Written from the entries and the contract alone, on places made up here; each check begins with the id of its entry or with the contract's section.
        /// </summary>
        private static void ShapedMenUnitTests(string root)
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                ShapedMade.Root = root;
                new ShapedWhoBench().Run();
                new ShapedSeatsBench().Run();
                new ShapedCarryBench().Run();
                new ShapedSettingsBench().Run();
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        // ---------- what the benches of the men share ----------

        private static class ShapedMade
        {
            /// <summary>The test's own folder: my small castles are written there.</summary>
            internal static string Root;
            // the questions these checks ask, each in one place, where a wrong stand-in can answer too, to see whether they notice
            internal static Func<IList<ShapedPlace>, IList<double[]>, IList<bool>, int[]> AskWho = (places, men, shoots) => ShapedOrder.Who(places, men, shoots);
            internal static Func<IList<ShapedPlace>, IList<double[]>, IList<bool>, ShapedCastle, int[]> AskWhoIn = (places, men, shoots, castle) => ShapedOrder.Who(places, men, shoots, castle);
            internal static Func<IList<ShapedPlace>, IList<double[]>, IList<bool>, IList<int>, int[]> AskKeep = (places, men, shoots, has) => ShapedSeats.Keep(places, men, shoots, has);
            internal static Func<ICollection<int>, IList<ShapedPlace>, IList<double[]>, IList<bool>, IList<int>, int[]> AskKeepOn = (gone, places, men, shoots, has) => ShapedSeats.KeepOn(gone, places, men, shoots, has);
            internal static Func<IList<ShapedPlace>, IList<ShapedPlace>, IList<int>, int[]> AskCarry = (old, places, had) => ShapedSeats.Carry(old, places, had);

            private static int _stations;

            internal static double[] P(double x, double y, double z = 0) => new[] { x, y, z };
            /// <summary>A place; one with a view is a shooting place and gets a number of its own.</summary>
            internal static ShapedPlace S(double x, double y, double z, double view, int row = 0, bool waits = false, int floor = 0, double? along = null) =>
                new ShapedPlace { X = x, Y = y, Z = z, Fx = 0, Fy = 1, View = view, Row = row, Waits = waits, Floor = floor, Along = along ?? x, Station = view > 0 ? _stations++ : -1 };
            internal static ShapedPlace Copy(ShapedPlace p) =>
                new ShapedPlace { X = p.X, Y = p.Y, Z = p.Z, Fx = p.Fx, Fy = p.Fy, View = p.View, Row = p.Row, Waits = p.Waits, Floor = p.Floor, Along = p.Along, Station = p.Station };
            internal static bool Shooting(ShapedPlace p) => p.Station >= 0;
            internal static bool Behind(ShapedPlace p) => p.Station < 0 && !p.Waits;
            /// <summary>The second and third row behind the shooters: for men with nothing to shoot.</summary>
            internal static bool Deep(ShapedPlace p) => Behind(p) && p.Row > 1;
            internal static string L(IEnumerable<int> who) => who == null ? "none" : string.Join(" ", who);
            internal static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            internal static string Wrong(List<string> wrong) => wrong.Count == 0 ? "all right" : string.Join(" | ", wrong.Take(4)) + (wrong.Count > 4 ? " | and " + (wrong.Count - 4) + " more" : "");
            /// <summary>Null when each man has at most one place, no place two men, and every number is one of the list; else what is wrong.</summary>
            internal static string Faulty(int[] who, int men, int places)
            {
                if (who == null || who.Length != men) return "not an answer for each man (" + (who == null ? "none" : who.Length + " for " + men) + ")";
                if (who.Any(w => w < -1 || w >= places)) return "a place that isn't there";
                int[] got = who.Where(w => w >= 0).ToArray();
                return got.Distinct().Count() == got.Length ? null : "one place for two men";
            }
            internal static void Part(string group, Action part)
            {
                try { part(); }
                catch (Exception e) { Check(false, "contract 5: " + group + ", " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
            }
        }

        // ---------- who goes where ----------

        private sealed class ShapedWhoBench
        {
            private static double[] P(double x, double y, double z = 0) => ShapedMade.P(x, y, z);
            /// <summary>Whatever lies higher than the ground is a wall's floor, number 1; the ground's places have 0, the mark of open ground.</summary>
            private static ShapedPlace S(double x, double y, double z, double view, int row = 0, bool waits = false, double? along = null) => ShapedMade.S(x, y, z, view, row, waits, z > 0 ? 1 : 0, along);
            /// <summary>A place on a walk that goes on in the direction dx, dy: he looks square to it, so that Along runs from left to right as he sees it.</summary>
            private static ShapedPlace On(double x, double y, double view, double along, double dx, double dy) { ShapedPlace p = S(x, y, 8, view, along: along); p.Fx = -dy; p.Fy = dx; return p; }
            /// <summary>Without a castle: then it is told from where the men stand by which end they come up.</summary>
            private static int[] Who(IList<ShapedPlace> places, IList<double[]> men, IList<bool> shoots) => ShapedMade.AskWho(places, men, shoots);
            private static bool[] All(int n, bool shoots) => Enumerable.Repeat(shoots, n).ToArray();
            private static string L(IEnumerable<int> who) => ShapedMade.L(who);

            public void Run()
            {
                foreach (Action part in new Action[] { Odd, Stations, TooFewArchers, StationNotView, Ground, GroundFewer, GroundAndWall, ThreeDeep, InAnyOrder, FromTheEnd, UpTheStair, FromTheMiddle, RoundACourt, RoundACorner, TurnedRound, WithItsCastle, AlreadyOnTheWalk, ArchersGoPast, OnTheGround, WallsByChance, GroundByChance, BothByChance, WalksByChance, OnTheWalkByChance }) ShapedMade.Part("who goes where", part);
            }

            private static void Odd()
            {
                var places = Enumerable.Range(0, 5).Select(i => S(i * 2, 0, 8, 0.5 - i * 0.05)).ToList();
                var men = Enumerable.Range(0, 5).Select(i => P(-5 - i, 0, 8)).ToList();
                int[] who = Who(places, new List<double[]>(), new bool[0]);
                Check(who != null && who.Length == 0, "contract 1, who: nobody to be sent: nobody is (" + L(who) + ")");
                who = Who(new List<ShapedPlace>(), men, All(5, true));
                Check(who != null && who.SequenceEqual(new[] { -1, -1, -1, -1, -1 }), "battle-shaped.no-room: five men and no place: none for each, and nobody shares one (" + L(who) + ")");
                who = Who(places, men, All(5, true));
                Check(ShapedMade.Faulty(who, 5, 5) == null && who.All(w => w >= 0), "contract 1, who: five men and five places: each has one of his own (" + L(who) + ")");
                who = Who(places.Take(3).ToList(), men, All(5, false));
                Check(ShapedMade.Faulty(who, 5, 3) == null && who.Count(w => w < 0) == 2, "battle-shaped.no-room: five men and three places: three have one, two have none, and nobody shares one (" + L(who) + ")");
                who = Who(places.Take(1).ToList(), men.Take(1).ToList(), All(1, false));
                Check(who != null && who.SequenceEqual(new[] { 0 }), "battle-shaped.comes-behind: one man with nothing to shoot, and a shooting place is all there is: it is his (" + L(who) + ")");
                who = Who(places, men.Select(m => P(30, 30)).ToList(), All(5, true));
                Check(ShapedMade.Faulty(who, 5, 5) == null && who.All(w => w >= 0), "contract 1, who: five men who all stand on one spot: each still has a place of his own (" + L(who) + ")");
                var same = Enumerable.Range(0, 5).Select(i => S(4, 0, 0, 0)).ToList();
                who = Who(same, men, All(5, false));
                Check(ShapedMade.Faulty(who, 5, 5) == null && who.All(w => w >= 0), "contract 1, who: five places on one spot: each is given once (" + L(who) + ")");
                var many = Enumerable.Range(0, 1200).Select(i => S(i % 100, -(i / 100) * 1.5, 0, 0, i / 100)).ToList();
                who = Who(many, Enumerable.Range(0, 1200).Select(i => P(i % 40, -40 - i / 40)).ToList(), Enumerable.Range(0, 1200).Select(i => i % 3 == 0).ToArray());
                Check(ShapedMade.Faulty(who, 1200, 1200) == null && who.All(w => w >= 0), "contract 1, who: twelve hundred men and as many places: each has one (" + (ShapedMade.Faulty(who, 1200, 1200) ?? who.Count(w => w >= 0) + " have one") + ")");
            }

            private static void Stations()
            {
                // two shooting places among three others; five men, two of them with arrows
                var places = new List<ShapedPlace> { S(0, 0, 8, 0), S(10, 0, 8, 0.6), S(20, 0, 8, 0), S(30, 0, 8, 0.4), S(40, 0, 8, 0) };
                var men = Enumerable.Range(0, 5).Select(i => P(i * 2, -10)).ToList();
                foreach (var (a, b) in new[] { (0, 3), (1, 2), (3, 4), (0, 4) })
                {
                    int[] who = Who(places, men, Enumerable.Range(0, 5).Select(i => i == a || i == b).ToArray());
                    Check(ShapedMade.Faulty(who, 5, 5) == null && new[] { who[a], who[b] }.OrderBy(x => x).SequenceEqual(new[] { 1, 3 }) && who.All(w => w >= 0), "contract 5, who goes where: men " + a + " and " + b + " of five have something to shoot: they get the two shooting places, 1 and 3 (" + L(who) + ")");
                }
                // a wall as it is planned: six stations, the best view first, six places behind them, four that wait
                var wall = Enumerable.Range(0, 6).Select(i => S(i * 3, 0, 8, 0.6 - i * 0.05)).Concat(Enumerable.Range(0, 6).Select(i => S(i * 3, -1, 8, 0, 1))).Concat(Enumerable.Range(0, 4).Select(i => S(i, -20, 0, 0, 2, true))).ToList();
                bool[] shoots = Enumerable.Range(0, 16).Select(i => i % 2 == 1).ToArray();   // eight and eight
                int[] w8 = Who(wall, Enumerable.Range(0, 16).Select(i => P(i, -25)).ToList(), shoots);
                Check(ShapedMade.Faulty(w8, 16, 16) == null && Enumerable.Range(0, 16).Where(i => w8[i] >= 0 && w8[i] < 6).All(i => shoots[i]) && w8.All(w => w >= 0), "battle-shaped.shields-in-front: on a wall archers come first: eight archers and eight others, six shooting places: only archers stand there (" + L(w8) + ")");
            }

            /// <summary>Fewer archers than shooting places: which of them they get, and where the others go. In a row the places stand from left to right.</summary>
            private static void TooFewArchers()
            {
                double[] views = { 0.4, 0.8, 0.3, 0.72, 0.24, 0.64, 0.56, 0.48 };   // the best are 1, 3, 5, 6 and 7
                var wall = Enumerable.Range(0, 8).Select(i => S(i * 3, 0, 8, views[i])).Concat(Enumerable.Range(0, 8).Select(i => S(i * 3, -1, 8, 0, 1))).ToList();
                var men = Enumerable.Range(0, 12).Select(i => P(-6 - i, 0, 8)).ToList();
                bool[] shoots = Enumerable.Range(0, 12).Select(i => i == 1 || i == 6 || i == 11).ToArray();
                int[] who = Who(wall, men, shoots);
                bool fine = ShapedMade.Faulty(who, 12, 16) == null;
                Check(fine && new[] { 1, 6, 11 }.All(i => who[i] >= 0 && who[i] < 8), "contract 5, who goes where: three archers among twelve, eight shooting places: each of the three has one (" + L(who) + ")");
                Check(fine && new[] { who[1], who[6], who[11] }.OrderBy(x => x).SequenceEqual(new[] { 1, 3, 5 }), "battle-shaped.best-view: and theirs are the three with the best view, 1, 3 and 5, for those are filled first (" + (fine ? L(new[] { who[1], who[6], who[11] }) : L(who)) + ")");
                Check(fine && who.All(w => w >= 0) && Enumerable.Range(0, 12).Count(i => !shoots[i] && who[i] < 8) == 1, "battle-shaped.comes-behind: and of the nine with nothing to shoot eight stand behind; one gets a shooting place, for nothing else is left (" + (fine ? Enumerable.Range(0, 12).Count(i => !shoots[i] && who[i] >= 0 && who[i] < 8) + " at shooting places; " : "") + L(who) + ")");
                who = Who(wall, men.Take(5).ToList(), All(5, true));
                Check(ShapedMade.Faulty(who, 5, 16) == null && who.OrderBy(x => x).SequenceEqual(new[] { 1, 3, 5, 6, 7 }), "battle-shaped.best-view: five archers, eight shooting places: they take the five with the best view, 1, 3, 5, 6 and 7 (" + L(who) + ")");
                who = Who(wall, men.Take(5).ToList(), All(5, false));
                Check(ShapedMade.Faulty(who, 5, 16) == null && who.All(w => w >= 8), "battle-shaped.comes-behind: five men with nothing to shoot, eight shooting places and eight behind them: all five stand behind (" + L(who) + ")");
                // the same with places to wait at only
                var yard = wall.Take(8).Concat(Enumerable.Range(0, 5).Select(i => S(i, -20, 0, 0, 2, true))).ToList();
                who = Who(yard, men.Take(6).ToList(), All(6, false));
                Check(ShapedMade.Faulty(who, 6, 13) == null && who.All(w => w >= 0) && who.Count(w => w >= 8) == 5, "battle-shaped.comes-behind: six men with nothing to shoot, eight shooting places and five to wait at: five wait, and the sixth gets a shooting place (" + L(who) + ")");
            }

            /// <summary>What makes a place a shooting place is its number, not its view.</summary>
            private static void StationNotView()
            {
                ShapedPlace sees = S(0, 0, 8, 0.9), blind = S(10, 0, 8, 0.5);
                sees.Station = -1; blind.View = 0; blind.Station = 0;
                var men = new List<double[]> { P(4, -10), P(6, -10) };
                foreach (int archer in new[] { 0, 1 })
                {
                    int[] who = Who(new List<ShapedPlace> { sees, blind }, men, new[] { archer == 0, archer == 1 });
                    Check(ShapedMade.Faulty(who, 2, 2) == null && who[archer] == 1 && who[1 - archer] == 0, "contract 1, a place: a place is a shooting place when Station is 0 or more, and only then: the archer goes to number 0, though the other one has the view (" + L(who) + ")");
                }
            }

            private static void Ground()
            {
                // open ground, three rows of ten; ten men with shields and twenty archers, mixed as they come
                var places = Enumerable.Range(0, 30).Select(i => S(i % 10, -(i / 10) * 1.5, 0, 0, i / 10)).ToList();
                bool[] shoots = Enumerable.Range(0, 30).Select(i => i % 3 != 0).ToArray();
                foreach (var (from, men) in new[] { ("behind", Enumerable.Range(0, 30).Select(i => P(i % 10, -20 - i / 10)).ToList()), ("the left", Enumerable.Range(0, 30).Select(i => P(-20 - i, 0)).ToList()), ("before the line", Enumerable.Range(0, 30).Select(i => P(i % 10, 20 + i / 10)).ToList()) })
                {
                    int[] who = Who(places, men, shoots);
                    string rows = ShapedMade.Faulty(who, 30, 30) ?? string.Join(", ", Enumerable.Range(0, 3).Select(r => "row " + r + ": " + Enumerable.Range(0, 30).Count(i => who[i] >= 0 && who[i] / 10 == r && !shoots[i]) + " with shields"));
                    Check(ShapedMade.Faulty(who, 30, 30) == null && Enumerable.Range(0, 30).All(i => shoots[i] ? who[i] >= 10 : who[i] >= 0 && who[i] < 10), "battle-shaped.shields-in-front: on the ground ten men with shields and twenty archers, who come from " + from + ": the shields are the whole first row (" + rows + ")");
                }
                int[] all = Who(places, Enumerable.Range(0, 30).Select(i => P(i % 10, -20 - i / 10)).ToList(), All(30, true));
                Check(ShapedMade.Faulty(all, 30, 30) == null && all.All(w => w >= 0), "battle-shaped.shields-in-front: archers alone on the ground: they stand in front themselves, nobody is left over (" + all?.Count(w => w >= 0) + " have a place)");
            }

            private static void GroundFewer()
            {
                var places = Enumerable.Range(0, 30).Select(i => S(i % 10, -(i / 10) * 1.5, 0, 0, i / 10)).ToList();
                // fourteen with shields, eight archers: ten and four in front, the archers behind; eight places stay empty, the last ones
                bool[] shoots = Enumerable.Range(0, 22).Select(i => i < 8).ToArray();
                int[] who = Who(places, Enumerable.Range(0, 22).Select(i => P(i % 11, -15 - i / 11)).ToList(), shoots);
                bool fine = ShapedMade.Faulty(who, 22, 30) == null && who.All(w => w >= 0);
                Check(fine && Enumerable.Range(8, 14).Count(i => who[i] < 10) == 10, "battle-shaped.shields-in-front: fourteen shields and eight archers, a front of ten: only shields in front (" + L(who) + ")");
                Check(fine && Enumerable.Range(8, 14).Max(i => places[who[i]].Row) <= Enumerable.Range(0, 8).Min(i => places[who[i]].Row), "battle-shaped.shields-in-front: and no archer stands in a row before a shield (" + L(who) + ")");
                Check(fine && who.Count(w => w < 10) == 10 && who.Count(w => w < 20) == 20, "contract 2, ranks: twenty-two men, thirty places: two whole ranks, and two men in the third (" + (fine ? L(who.OrderBy(x => x)) : L(who)) + ")");
            }

            /// <summary>A line from the yard up onto a wall: from left to right places on the ground and stations, and a row behind both.</summary>
            private static List<ShapedPlace> Both(int ground, int stations) =>
                Enumerable.Range(0, ground).Select(i => S(i, 0, 0, 0)).Concat(Enumerable.Range(0, stations).Select(i => S(100 + i, 0, 8, 0.9 - i * 0.8 / Math.Max(1, stations))))
                    .Concat(Enumerable.Range(0, ground).Select(i => S(i, -1.5, 0, 0, 1))).Concat(Enumerable.Range(0, stations).Select(i => S(100 + i, -1, 8, 0, 1))).ToList();

            private static void GroundAndWall()
            {
                List<ShapedPlace> places = Both(10, 10);
                var men = Enumerable.Range(0, 34).Select(i => P(-5 - i % 5, -10 - i / 5)).ToList();
                bool[] shoots = Enumerable.Range(0, 34).Select(i => i % 17 < 6).ToArray();   // twelve archers, twenty-two others
                int[] who = Who(places, men, shoots);
                bool fine = ShapedMade.Faulty(who, 34, 40) == null;
                Check(fine && Enumerable.Range(0, 34).Count(i => shoots[i] && who[i] >= 10 && who[i] < 20) == 10, "battle-shaped.shields-in-front: a line from the ground onto a wall, twelve archers, ten shooting places: archers stand in all ten (" + L(who) + ")");
                Check(fine && Enumerable.Range(0, 34).Count(i => !shoots[i] && who[i] >= 0 && who[i] < 10) == 10, "battle-shaped.shields-in-front: and on its ground the whole front is men with shields (" + L(who) + ")");
                shoots = Enumerable.Range(0, 34).Select(i => i == 3 || i == 20 || i == 33).ToArray();
                who = Who(places, men, shoots);
                fine = ShapedMade.Faulty(who, 34, 40) == null;
                Check(fine && new[] { 3, 20, 33 }.All(i => who[i] >= 10 && who[i] < 20) && who.All(w => w >= 0), "contract 5, who goes where: the same line and only three archers: each of them has a shooting place, and everybody a place (" + L(who) + ")");
            }

            /// <summary>On a wall foot soldiers may stand three deep behind the shooters, archers one row deep.</summary>
            private static void ThreeDeep()
            {
                var places = Enumerable.Range(0, 10).Select(i => S(i * 2, 0, 8, 0.6 - i * 0.03)).Concat(Enumerable.Range(0, 25).Select(i => S(i % 10 * 2, -1 - i / 10, 8, 0, 1 + i / 10))).Concat(Enumerable.Range(0, 15).Select(i => S(i, -25, 0, 0, 4, true))).ToList();
                bool[] shoots = Enumerable.Range(0, 50).Select(i => i % 5 < 3).ToArray();   // thirty archers, twenty foot soldiers
                var men = Enumerable.Range(0, 50).Select(i => P(i % 10, -30 - i / 10)).ToList();
                int[] who = Who(places, men, shoots);
                bool fine = ShapedMade.Faulty(who, 50, 50) == null && who.All(w => w >= 0);
                Check(fine && Enumerable.Range(0, 50).Count(i => shoots[i] && who[i] < 10) == 10, "battle-shaped.foot-behind: thirty archers and twenty foot soldiers on a wall, ten shooting places, twenty-five behind them three deep, fifteen to wait at: archers have the ten (" + L(who) + ")");
                int deep = fine ? Enumerable.Range(0, 50).Count(i => shoots[i] && ShapedMade.Deep(places[who[i]])) : -1;
                Check(deep == 0, "battle-shaped.foot-behind: and no archer stands in the second or third row behind the shooters, for they may wait (" + deep + " do; " + L(who) + ")");
                who = Who(places, men.Take(35).ToList(), All(35, true));
                fine = ShapedMade.Faulty(who, 35, 50) == null && who.All(w => w >= 0);
                Check(fine && who.Count(w => w < 10) == 10 && who.Count(w => ShapedMade.Behind(places[w]) && places[w].Row == 1) == 10 && who.Count(w => places[w].Waits) == 15, "battle-shaped.foot-behind: thirty-five archers alone on the same wall: ten shoot, ten stand behind them, fifteen wait, and the second and third row stay empty (" + L(who) + ")");
                who = Who(places.Take(35).ToList(), men.Take(35).ToList(), All(35, true));
                Check(ShapedMade.Faulty(who, 35, 35) == null && who.All(w => w >= 0), "contract 5, who goes where: the same and no place to wait at: the second and third row are all there is, and each has a place (" + L(who) + ")");
            }

            // ---------- nobody has to pass anybody ----------

            /// <summary>Men who come closer behind each other than about 2 m aren't told apart; so I count only those at least 3 m apart, and let my files stand a little wider.</summary>
            private const double Apart = 3, Step = 3.2;
            /// <summary>How far behind the first each man of such a file comes.</summary>
            private static double[] InFile(int men) => Enumerable.Range(0, men).Select(i => i * Step).ToArray();

            /// <summary>Who has to pass whom: the first comes earlier, and his place lies between the way in and that of the later one. Only within a row, and only men of one kind, for archers may go past men without bows.</summary>
            private static List<(int First, int Later)> Passes(IList<ShapedPlace> places, int[] who, double[] way, double entry, IList<bool> shoots = null)
            {
                var all = new List<(int First, int Later)>();
                for (int a = 0; a < who.Length; a++) for (int b = 0; b < who.Length; b++)
                    {
                        if (who[a] < 0 || who[b] < 0 || way[a] >= way[b] - 1e-9 || shoots != null && shoots[a] != shoots[b] || places[who[a]].Row != places[who[b]].Row || places[who[a]].Waits) continue;
                        double pa = places[who[a]].Along - entry, pb = places[who[b]].Along - entry;
                        if (Math.Abs(pa) < Math.Abs(pb) - 1e-9 && (Math.Abs(pa) < 1e-9 || Math.Sign(pa) == Math.Sign(pb))) all.Add((a, b));
                    }
                return all;
            }
            /// <summary>How often that happens to men far enough apart.</summary>
            private static int Passed(IList<ShapedPlace> places, int[] who, double[] way, double entry, IList<bool> shoots = null) => Passes(places, who, way, entry, shoots).Count(x => way[x.Later] - way[x.First] >= Apart - 1e-9);
            /// <summary>How many pairs of men who stood on the walk already, at least 3 m apart along it, have changed their order. at: where each stood along it, NaN for whoever didn't.</summary>
            private static int Crossed(IList<ShapedPlace> places, int[] who, double[] at)
            {
                int n = 0;
                for (int a = 0; a < who.Length; a++) for (int b = 0; b < who.Length; b++)
                        if (who[a] >= 0 && who[b] >= 0 && at[a] <= at[b] - Apart && places[who[a]].Along > places[who[b]].Along) n++;   // NaN is never less
                return n;
            }

            private static void FromTheEnd()
            {
                foreach (int side in new[] { -1, 1 })
                {
                    // ten stations on a walk; the men come along it in a file, from its left or its right end; in the list the last of them stands first
                    var places = Enumerable.Range(0, 10).Select(i => S(i * 3, 0, 8, 0.5)).ToList();
                    double end = side < 0 ? 0 : 27;
                    var men = Enumerable.Range(0, 10).Select(i => P(end + side * (6 + (9 - i) * Step), 0, 8)).ToList();
                    double[] order = Enumerable.Range(0, 10).Select(i => (9 - i) * Step).ToArray();
                    int[] who = Who(places, men, All(10, true));
                    string at = "ten archers come along a walk from its " + (side < 0 ? "left" : "right") + " end";
                    bool fine = ShapedMade.Faulty(who, 10, 10) == null && who.All(w => w >= 0);
                    Check(fine && places[who[9]].Along == 27 - end, "battle-shaped.first-goes-farthest, no castle given: " + at + ": the first of them goes to the farthest place (" + (fine ? ShapedMade.N(places[who[9]].Along) + " m along" : L(who)) + ")");
                    Check(fine && Passed(places, who, order, end) == 0, "battle-shaped.first-goes-farthest, no castle given: " + at + ": nobody has to pass a man who stands already (" + (fine ? Passed(places, who, order, end) + " times; " : "") + L(who) + ")");
                }
                // a row of shooters and one behind them, from the same end
                var two = Enumerable.Range(0, 8).Select(i => S(i * 3, 0, 8, 0.5)).Concat(Enumerable.Range(0, 8).Select(i => S(i * 3, -1, 8, 0, 1))).ToList();
                bool[] every = Enumerable.Range(0, 16).Select(i => i % 2 == 0).ToArray();
                int[] w2 = Who(two, Enumerable.Range(0, 16).Select(i => P(-6 - i * Step, 0, 8)).ToList(), every);
                bool f2 = ShapedMade.Faulty(w2, 16, 16) == null && w2.All(w => w >= 0);
                Check(f2 && Passed(two, w2, InFile(16), 0, every) == 0, "battle-shaped.first-goes-farthest, no castle given: archers and others come one after the other, a row of shooting places and one behind it: in neither row anybody has to pass a man of his own kind (" + L(w2) + ")");
            }

            /// <summary>The stair comes up at right angles to the walk; the men stand on it one behind the other.</summary>
            private static void UpTheStair()
            {
                foreach (bool foot in new[] { false, true })
                    foreach (int at in new[] { 0, 33 })
                    {
                        // twelve stations; with foot soldiers, who come mixed with the archers, also a row of twelve behind them
                        var places = Enumerable.Range(0, 12).Select(i => S(i * 3, 0, 8, 0.5)).Concat(Enumerable.Range(0, foot ? 12 : 0).Select(i => S(i * 3, -1, 8, 0, 1))).ToList();
                        int n = places.Count;
                        bool[] shoots = Enumerable.Range(0, n).Select(i => !foot || i % 2 == 0).ToArray();
                        int[] who = Who(places, Enumerable.Range(0, n).Select(i => P(at, -6 - i * Step, Math.Max(0, 7 - i * 0.5))).ToList(), shoots);
                        bool fine = ShapedMade.Faulty(who, n, n) == null && who.All(w => w >= 0);
                        int passed = fine ? Passed(places, who, InFile(n), at, shoots) : -1;
                        Check(fine && places[who[0]].Along == 33 - at && passed == 0, "battle-shaped.first-goes-farthest, no castle given: up a stair at the " + (at == 0 ? "left" : "right") + " end of a walk of 33 m, " + (foot ? "twelve archers and twelve others" : "twelve archers") + " one behind the other: the first goes to the other end, and in no row anybody has to pass (" + (fine ? "the first goes " + ShapedMade.N(Math.Abs(places[who[0]].Along - at)) + " m, " + passed + " times somebody passes; " : "") + L(who) + ")");
                    }
            }

            /// <summary>The walk goes on to both sides of the stair: the farthest first holds for each side.</summary>
            private static void FromTheMiddle()
            {
                foreach (int at in new[] { 20, 6, 32 })
                {
                    var places = Enumerable.Range(0, 21).Select(i => S(i * 2, 0, 8, 0.5)).ToList();
                    int[] who = Who(places, Enumerable.Range(0, 21).Select(i => P(at, -6 - i * Step, Math.Max(0, 7 - i * 0.5))).ToList(), All(21, true));
                    bool fine = ShapedMade.Faulty(who, 21, 21) == null && who.All(w => w >= 0);
                    string what = "battle-shaped.first-goes-farthest, no castle given: a stair comes up " + at + " m along a walk of 40 m: ";
                    double Of(int side) => places[who[Enumerable.Range(0, 21).First(i => Math.Sign(places[who[i]].Along - at) == side)]].Along;
                    Check(fine && Of(-1) == 0 && Of(1) == 40, what + "of those who go to the left and to the right the first goes to the end (" + (fine ? ShapedMade.N(Of(-1)) + " m and " + ShapedMade.N(Of(1)) + " m" : L(who)) + ")");
                    int passed = fine ? Passed(places, who, InFile(21), at) : -1;
                    Check(passed == 0, what + "nobody has to pass a man who stands already (" + passed + " times; " + L(who) + ")");
                }
            }

            /// <summary>A walk that goes round a court and comes back near its beginning: farthest is meant along the walk, for the men have to pass there.</summary>
            private static void RoundACourt()
            {
                var places = new List<ShapedPlace>();
                for (int i = 0; i <= 40; i += 4) places.Add(On(i, 0, 0.5, i, 1, 0));
                for (int i = 4; i <= 12; i += 4) places.Add(On(40, i, 0.5, 40 + i, 0, 1));
                for (int i = 40; i >= 0; i -= 4) places.Add(On(i, 16, 0.5, 56 + 40 - i, -1, 0));
                int n = places.Count;
                foreach (var (what, entry, men) in new[]
                {
                    ("along the walk to its beginning", 0.0, Enumerable.Range(0, n).Select(i => P(-6 - i * Step, 0, 8)).ToList()),
                    ("up a stair at its beginning", 0.0, Enumerable.Range(0, n).Select(i => P(0, -6 - i * Step, Math.Max(0, 7 - i * 0.5))).ToList()),
                    ("up a stair in its middle", 48.0, Enumerable.Range(0, n).Select(i => P(46 + i * Step, 8, Math.Max(0, 7 - i * 0.5))).ToList())
                })
                {
                    int[] who = Who(places, men, All(n, true));
                    bool fine = ShapedMade.Faulty(who, n, n) == null && who.All(w => w >= 0);
                    int passed = fine ? Passed(places, who, InFile(n), entry) : -1;
                    Check(passed == 0, "battle-shaped.first-goes-farthest, no castle given: a walk of 96 m round a court that ends near its beginning again, the men come " + what + ": farthest is meant along the walk, and nobody has to pass (" + (fine ? "the first goes " + ShapedMade.N(Math.Abs(places[who[0]].Along - entry)) + " m, " + passed + " times somebody passes" : L(who)) + ")");
                }
            }

            /// <summary>A walk that turns a corner: 40 m one way, 32 m at right angles to it.</summary>
            private static void RoundACorner()
            {
                var places = new List<ShapedPlace>();
                for (int i = 0; i <= 40; i += 4) places.Add(On(i, 0, 0.5, i, 1, 0));
                for (int i = 4; i <= 32; i += 4) places.Add(On(40, i, 0.5, 40 + i, 0, 1));
                int n = places.Count; double slant = Math.Sqrt(0.5);
                foreach (var (what, entry, men) in new[]
                {
                    ("at its beginning", 0.0, Enumerable.Range(0, n).Select(i => P(0, -6 - i * Step, Math.Max(0, 7 - i * 0.5))).ToList()),
                    ("at its other end", 72.0, Enumerable.Range(0, n).Select(i => P(46 + i * Step, 32, Math.Max(0, 7 - i * 0.5))).ToList()),
                    ("at the corner itself, from outside", 40.0, Enumerable.Range(0, n).Select(i => P(40 + (6 + i * Step) * slant, -(6 + i * Step) * slant, Math.Max(0, 7 - i * 0.5))).ToList())
                })
                {
                    int[] who = Who(places, men, All(n, true));
                    bool fine = ShapedMade.Faulty(who, n, n) == null && who.All(w => w >= 0);
                    int passed = fine ? Passed(places, who, InFile(n), entry) : -1;
                    Check(passed == 0, "battle-shaped.first-goes-farthest, no castle given: a walk that turns a corner, 40 m and 32 m, a stair " + what + ": nobody has to pass a man who stands already (" + (fine ? "the first goes " + ShapedMade.N(Math.Abs(places[who[0]].Along - entry)) + " m, " + passed + " times somebody passes" : L(who)) + ")");
                }
            }

            /// <summary>Where a walk lies on the map: in its middle, and round its corner, where coordinates go below 0. Who goes where can't depend on that.</summary>
            private static readonly (string Where, double Origin)[] Lies = { ("in the middle of a map", 600), ("round a map's corner, where coordinates go below 0", 0) };

            /// <summary>
            /// The same walk with the same men on a stair at its beginning, turned to every side. Without a castle the order holds for men who come up from below, and for men at the walk's own height from 9 m on; nearer than
            /// that I ask only that each has a place of his own: in the game a wall always comes with its castle.
            /// </summary>
            private static void TurnedRound()
            {
                int[] mixed = { 5, 0, 9, 3, 11, 7, 1, 10, 4, 8, 2, 6 };   // in the list of men they stand as chance has it
                foreach (var (where, origin) in Lies)
                    foreach (double drop in new[] { 0.0, 8 })
                        foreach (double near in new[] { 4.0, 6, 9, 12, 18 })
                        {
                            var wrong = new List<string>(); bool order = drop > 0 || near >= 9;
                            for (int turn = 0; turn < 24; turn++)
                            {
                                double dx = Math.Cos(turn * Math.PI / 12 + 0.01), dy = Math.Sin(turn * Math.PI / 12 + 0.01);
                                var places = Enumerable.Range(0, 12).Select(i => On(origin + dx * i * 3, origin + dy * i * 3, 0.5, i * 3, dx, dy)).ToList();
                                int[] who = Who(places, mixed.Select(i => P(origin - dy * (near + i * Step), origin + dx * (near + i * Step), 8 - drop)).ToList(), All(12, true));
                                string to = (turn * 15 + 90) % 360 + " degrees: ", fault = ShapedMade.Faulty(who, 12, 12);
                                if (fault != null || who.Any(w => w < 0)) { wrong.Add(to + (fault ?? "somebody has no place")); continue; }
                                if (!order) continue;
                                var pass = Passes(places, who, mixed.Select(i => i * Step).ToArray(), 0);
                                if (pass.Count > 0) wrong.Add(to + string.Join(", ", pass.GroupBy(two => mixed[two.First]).OrderBy(g => g.Key).Select(g => "man " + (g.Key + 1) + " is passed by " + g.Count())));
                            }
                            Check(wrong.Count == 0, (order ? "battle-shaped.first-goes-farthest" : "battle-shaped.no-room") + ", no castle given: a walk " + where + ", twelve men on a stair at its beginning, " + (drop > 0 ? "8 m lower" : "at its height") + ", the nearest " + ShapedMade.N(near) + " m from it: "
                                + (order ? "nobody passes one who stands already" : "each has a place of his own") + ", to whichever of 24 sides the stair leads (" + (wrong.Count == 0 ? "all right" : wrong.Count + " sides: " + string.Join(" | ", wrong.Take(8))) + ")");
                        }
            }

            // ---------- the same with a castle ----------

            /// <summary>
            /// A small castle of my own: a wall of 60 m in the south and one of 70 m up its east side, one walk 8 m high round their corner, the yard between them, and one stair up along the south wall. It is written as a map's
            /// files and read by the module. All ground inside belongs to group 1, as on the game's maps, and nothing lies below the stair. x runs along the south wall, y into the yard; turned about its middle.
            /// </summary>
            private sealed class MenCastle : IShapedGround
            {
                private const double High = 8, Slant = 8, Inner = 4.7, Yard = 5.5, Back = 7.5, Middle = 300;
                private struct Piece { public double X0, Y0, X1, Y1, Z0, Z1; public int Group; public bool Stair; }   // Z0 at X0, Z1 at X1
                private readonly List<Piece> _pieces = new List<Piece>();
                private readonly double _cos, _sin;
                public readonly ShapedCastle Castle;
                public readonly string Fault;

                /// <param name="head">Where along the south wall the stair comes up; its foot lies 8 m farther east.</param>
                public MenCastle(double head, double turn, string folder)
                {
                    _cos = Math.Cos(turn * Math.PI / 180); _sin = Math.Sin(turn * Math.PI / 180);
                    void Lay(double x0, double y0, double x1, double y1, double z0, double z1, int group, bool stair = false) => _pieces.Add(new Piece { X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Z0 = z0, Z1 = z1, Group = group, Stair = stair });
                    Lay(-40, -60, 110, -1.5, 0, 0, 0); Lay(61.5, -1.5, 110, 80, 0, 0, 0);                                   // the field
                    Lay(0.9, 0.9, 59.1, Inner, High, High, 1); Lay(55.3, Inner, 59.1, 70, High, High, 1);                    // the walk
                    Lay(head - 2, Inner, head, Back, High, High, 1); Lay(head, Yard, head + Slant, Back, High, 0, 1, true);   // the landing and the stair
                    Lay(0, Yard, head - 2, Back, 0, 0, 1); Lay(head + Slant, Yard, 54.5, Back, 0, 0, 1); Lay(0, Back, 54.5, 70, 0, 0, 1);   // the yard
                    Write(folder);
                    Castle = ShapedCastle.Read(folder, "level_1 siege", null, out Fault);
                    if (Castle != null) for (int i = 0; i < 100000 && !Castle.Work(this, () => true); i++) { }
                }

                public double[] ToMap(double x, double y) => new[] { Middle + _cos * (x - 30) - _sin * (y - 35), Middle + _sin * (x - 30) + _cos * (y - 35) };
                public double[] Turned(double x, double y) => new[] { _cos * x - _sin * y, _sin * x + _cos * y };

                public bool Stand(double x, double y, double near, out double z)
                {
                    double u = x - Middle, v = y - Middle, mx = _cos * u + _sin * v + 30, my = -_sin * u + _cos * v + 35, best = 1.2; bool any = false; z = 0;
                    foreach (Piece p in _pieces)
                    {
                        if (mx < p.X0 - 1e-6 || mx > p.X1 + 1e-6 || my < p.Y0 - 1e-6 || my > p.Y1 + 1e-6) continue;
                        double h = p.Z0 + (p.Z1 - p.Z0) * (mx - p.X0) / (p.X1 - p.X0);
                        if (Math.Abs(h - near) <= best) { best = Math.Abs(h - near); z = h; any = true; }
                    }
                    return any;
                }
                /// <summary>Nothing stands in anybody's way here: these checks ask for ways on foot, not for sight.</summary>
                public bool Free(double ax, double ay, double az, double bx, double by, double bz) => true;
                public bool Held(double x, double y, double z) => false;

                /// <summary>Cuts between these numbers so that neighbours share their edges: pieces of at most 2 m inside the castle, of 8 m in the field.</summary>
                private static double[] Cuts(IEnumerable<double> at, double most)
                {
                    double[] l = at.Distinct().OrderBy(v => v).ToArray(); var all = new List<double>();
                    for (int i = 0; i < l.Length; i++)
                    {
                        all.Add(l[i]);
                        if (i + 1 == l.Length) break;
                        int n = (int)Math.Ceiling((l[i + 1] - l[i]) / (l[i] >= 0 && l[i + 1] <= most ? 2 : 8) - 1e-9);
                        for (int k = 1; k < n; k++) all.Add(l[i] + (l[i + 1] - l[i]) * k / n);
                    }
                    return all.ToArray();
                }

                private void Write(string folder)
                {
                    Directory.CreateDirectory(folder);
                    double[] xs = Cuts(_pieces.SelectMany(p => new[] { p.X0, p.X1 }), 61.5), ys = Cuts(_pieces.SelectMany(p => new[] { p.Y0, p.Y1 }), 70);
                    var corners = new List<double[]>(); var number = new Dictionary<(int, int, int), int>(); var faces = new List<(int[] At, int Group)>();
                    int Corner(double x, double y, double z)
                    {
                        var key = ((int)Math.Round(x * 1000), (int)Math.Round(y * 1000), (int)Math.Round(z * 1000));
                        if (!number.TryGetValue(key, out int i)) { number[key] = i = corners.Count; double[] m = ToMap(x, y); corners.Add(new[] { m[0], m[1], z }); }
                        return i;
                    }
                    void Face(Piece p, double x0, double y0, double x1, double y1)
                    {
                        double Z(double x) => p.Z0 + (p.Z1 - p.Z0) * (x - p.X0) / (p.X1 - p.X0);
                        faces.Add((new[] { Corner(x0, y0, Z(x0)), Corner(x1, y0, Z(x1)), Corner(x1, y1, Z(x1)), Corner(x0, y1, Z(x0)) }, p.Group));
                    }
                    foreach (Piece p in _pieces)
                    {
                        // a stair is one long piece from its foot to its head, as the game's maps have it
                        double[] along = p.Stair ? new[] { p.X0, p.X1 } : xs.Where(x => x >= p.X0 - 1e-9 && x <= p.X1 + 1e-9).ToArray(), deep = ys.Where(y => y >= p.Y0 - 1e-9 && y <= p.Y1 + 1e-9).ToArray();
                        for (int i = 0; i + 1 < along.Length; i++) for (int j = 0; j + 1 < deep.Length; j++) Face(p, along[i], deep[j], along[i + 1], deep[j + 1]);
                    }
                    var edges = new Dictionary<(int, int), int>();
                    int Edge(int a, int b) { var key = (Math.Min(a, b), Math.Max(a, b)); if (!edges.TryGetValue(key, out int i)) edges[key] = i = edges.Count; return i; }
                    foreach (var f in faces) for (int k = 0; k < 4; k++) Edge(f.At[k], f.At[(k + 1) % 4]);
                    byte[] mesh = Bytes(w =>
                    {
                        w.Write("NMG9".ToCharArray());
                        w.Write(corners.Count); foreach (double[] c in corners) foreach (double v in c) w.Write((float)v);
                        w.Write(edges.Count); foreach (var e in edges.OrderBy(e => e.Value)) { w.Write(e.Key.Item1); w.Write(e.Key.Item2); w.Write(new byte[16]); }
                        w.Write(faces.Count);
                        foreach (var f in faces)
                        {
                            w.Write(4); foreach (int c in f.At) w.Write(c);
                            for (int k = 0; k < 4; k++) w.Write(Edge(f.At[k], f.At[(k + 1) % 4]));
                            w.Write(2); w.Write(0); w.Write(f.Group); w.Write(0); w.Write(0xFFFFFFFFu); w.Write((byte)0);
                        }
                    });
                    System.IO.File.WriteAllBytes(Path.Combine(folder, "navmesh.bin"), Bytes(w => { w.Write("RNM1".ToCharArray()); w.Write(0); w.Write(Block(mesh)); }));
                    System.IO.File.WriteAllBytes(Path.Combine(folder, "flora.bin"), Bytes(w => { w.Write("FLR2".ToCharArray()); w.Write(0); w.Write(0); }));
                    System.IO.File.WriteAllText(Path.Combine(folder, "scene.xscene"), "<?xml version=\"1.0\"?>\n<scene name=\"men\"><levels>" + string.Concat(new[] { "base", "level_1", "level_2", "level_3", "civilian", "siege" }.Select((n, i) => "<level name=\"" + n + "\" mask=\"" + (1 << i) + "\"/>"))
                        + "</levels><entities></entities><terrain node_dimension_x=\"1\" node_dimension_y=\"1\" node_size=\"600\" min_height=\"0\" max_height=\"65.535\"><layers/></terrain></scene>");
                    // 600 by 600 m of level ground: a black picture of 61 by 61 points
                    const int dots = 61; var rows = new MemoryStream(); var png = new MemoryStream();
                    using (var z = new DeflateStream(rows, CompressionLevel.Fastest, true)) { var black = new byte[dots * (1 + 2 * dots)]; z.Write(black, 0, black.Length); }
                    void Big(uint v) { for (int q = 24; q >= 0; q -= 8) png.WriteByte((byte)(v >> q)); }
                    void Chunk(string name, byte[] d) { Big((uint)d.Length); png.Write(Encoding.ASCII.GetBytes(name), 0, 4); png.Write(d, 0, d.Length); Big(0); }
                    Big(0x89504E47); Big(0x0D0A1A0A);
                    Chunk("IHDR", new byte[] { 0, 0, 0, dots, 0, 0, 0, dots, 16, 0, 0, 0, 0 }); Chunk("IDAT", new byte[] { 0x78, 1 }.Concat(rows.ToArray()).Concat(new byte[4]).ToArray()); Chunk("IEND", new byte[0]);
                    System.IO.File.WriteAllBytes(Path.Combine(folder, "terrain.bin"), Bytes(w =>
                    {
                        w.Write("ZGR6".ToCharArray()); w.Write(new byte[8]);
                        foreach (string part in new[] { "HGHT", "PRT2", "PRT3", "PRT4", "PRT5" }) { w.Write(part.ToCharArray()); w.Write(0); w.Write(112u); w.Write(0L); }
                        w.Write(0u); w.Write(Block(Bytes(b => { b.Write((uint)png.Length); b.Write(png.ToArray()); })));
                    }));
                }
                private static byte[] Bytes(Action<BinaryWriter> fill) { var m = new MemoryStream(); using (var w = new BinaryWriter(m, Encoding.ASCII, true)) fill(w); return m.ToArray(); }
                /// <summary>A block with its head of 40 bytes, not packed.</summary>
                private static byte[] Block(byte[] data) => Bytes(w => { w.Write(0L); w.Write((long)data.Length); w.Write((long)data.Length + 40); w.Write(new byte[16]); w.Write(data); });
            }

            private static readonly Dictionary<(double, double), MenCastle> Built = new Dictionary<(double, double), MenCastle>();

            /// <summary>With its castle the men's way up is known from the ground: up the stair, whichever way the whole lies on the map.</summary>
            private static void WithItsCastle()
            {
                foreach (var (what, head, corner) in new[] { ("a walk of 52 m, its stair at one end", 3.0, false), ("a walk of 52 m, its stair in the middle", 29.0, false), ("a walk of 120 m that turns a corner, its stair at one end", 3.0, true) })
                    foreach (double turn in new[] { 0.0, 100, 150, 200 })
                    {
                        if (!Built.TryGetValue((head, turn), out MenCastle c)) Built[(head, turn)] = c = new MenCastle(head, turn, Path.Combine(ShapedMade.Root, "men_castle_" + (int)head + "_" + (int)turn));
                        string rule = "battle-shaped.first-goes-farthest, with its castle: " + what + ", the yard on the side of " + ((int)turn + 90) % 360 + " degrees: ";
                        if (c.Castle == null) { Check(false, rule + "my castle is read (" + (c.Fault ?? "no castle and no word why") + ")"); continue; }
                        // from the west end of the south wall, and round the corner up the east wall: where, how far along, and which way out
                        double step = corner ? 6 : 4; var line = new List<(double X, double Y, double Way, double Ox, double Oy)>();
                        for (double x = 2; x <= 56 - (corner ? 0 : 2); x += step) line.Add((x, 1.3, x - 2, 0, -1));
                        if (corner) for (double y = 5.3; y <= 66; y += step) line.Add((57.8, y, 55.8 + y - 1.3, 1, 0));
                        int n = line.Count; double all = line[n - 1].Way, entry = all - (head - 1 - 2);
                        // from left to right as the men see it who look out: the other way round
                        var places = line.AsEnumerable().Reverse().Select(l =>
                        {
                            double[] at = c.ToMap(l.X, l.Y), f = c.Turned(l.Ox, l.Oy); ShapedPlace p = ShapedMade.S(at[0], at[1], 8, 0.5, 0, false, 1, all - l.Way); p.Fx = f[0]; p.Fy = f[1]; return p;
                        }).ToList();
                        // one behind the other down the stair and on into the yard, in the list as chance has it
                        int[] mixed = Enumerable.Range(0, n).Select(i => (i * 5 + 3) % n).ToArray();
                        var men = mixed.Select(i =>
                        {
                            double s = 0.5 + i * Step; double[] at = s < 8 ? c.ToMap(head + s, 6.5) : c.ToMap(head + 8, 6.5 + s - 8);
                            return P(at[0], at[1], Math.Max(0, 8 - s));
                        }).ToList();
                        int[] who = ShapedMade.AskWhoIn(places, men, All(n, true), c.Castle);
                        bool fine = ShapedMade.Faulty(who, n, n) == null && who.All(w => w >= 0);
                        double[] way = mixed.Select(i => i * Step).ToArray();
                        int passed = fine ? Passed(places, who, way, entry) : -1;
                        Check(passed == 0, rule + n + " archers come up one behind the other, each has a place, and nobody passes one who stands already (" + (fine ? "the first goes " + ShapedMade.N(Math.Abs(places[who[Array.IndexOf(mixed, 0)]].Along - entry)) + " m, " + passed + " times somebody passes" : ShapedMade.Faulty(who, n, n) ?? "somebody has no place") + ")");
                    }
            }

            /// <summary>Whoever is on the walk already keeps his order along it; those who trail behind in the yard come last.</summary>
            private static void AlreadyOnTheWalk()
            {
                const string rule = "contract 5, who goes where, no castle given: ";
                // ten men along a walk with ten stations, in the list as chance has it
                int[] mixed = { 3, 7, 0, 9, 5, 1, 8, 2, 6, 4 };
                var ten = Enumerable.Range(0, 10).Select(i => S(i * 4, 0, 8, 0.5)).ToList();
                double[] at = mixed.Select(i => 1 + i * 3.5).ToArray();
                int[] who = Who(ten, at.Select(x => P(x, -0.5, 8)).ToList(), All(10, true));
                bool fine = ShapedMade.Faulty(who, 10, 10) == null && who.All(w => w >= 0);
                Check(fine && Crossed(ten, who, at) == 0, rule + "ten men stand along the walk already: they keep their order along it (" + (fine ? Crossed(ten, who, at) + " pairs crossed; " : "") + L(who) + ")");
                // eleven stations, four men on the walk, seven behind each other on a stair
                foreach (var (stair, what, on) in new[] { (0.0, "at its left end", new[] { 25.0, 10, 33, 16 }), (40.0, "at its right end", new[] { 7.0, 30, 21, 13 }), (20.0, "in its middle, two men on each side of it", new[] { 28.0, 4, 34, 10 }),
                                                          (8.0, "8 m from its left end, one man on the short side", new[] { 24.0, 4, 36, 14 }), (20.0, "in its middle, one man right at its head", new[] { 20.0, 4, 34, 10 }) })
                {
                    var places = Enumerable.Range(0, 11).Select(i => S(i * 4, 0, 8, 0.5)).ToList();
                    var men = on.Select(x => P(x, -0.5, 8)).Concat(Enumerable.Range(0, 7).Select(i => P(stair, -8 - i * Step))).ToList();
                    who = Who(places, men, All(11, true));
                    fine = ShapedMade.Faulty(who, 11, 11) == null && who.All(w => w >= 0);
                    at = on.Concat(Enumerable.Repeat(double.NaN, 7)).ToArray();
                    Check(fine && Crossed(places, who, at) == 0, rule + "four men are on the walk, seven come up a stair " + what + ": the four keep their order along it (" + L(who) + ")");
                    double[] way = Enumerable.Repeat(-100.0, 4).Concat(InFile(7)).ToArray();
                    int passed = fine ? Passed(places, who, way, stair) : -1;
                    Check(passed == 0, rule + "four men are on the walk, seven come up a stair " + what + ": those who trail behind come last, and nobody passes one who stands already (" + passed + " times; " + L(who) + ")");
                }
            }

            /// <summary>Archers' places come first: who comes later with a bow goes past men without.</summary>
            private static void ArchersGoPast()
            {
                var places = Enumerable.Range(0, 8).Select(i => S(i * 3, 0, 8, 0.5)).Concat(Enumerable.Range(0, 8).Select(i => S(i * 3, -1, 8, 0, 1))).ToList();
                bool[] shoots = Enumerable.Range(0, 16).Select(i => i >= 8).ToArray();
                int[] who = Who(places, Enumerable.Range(0, 16).Select(i => P(0, -8 - i * Step)).ToList(), shoots);
                bool fine = ShapedMade.Faulty(who, 16, 16) == null && who.All(w => w >= 0);
                Check(fine && Enumerable.Range(0, 16).All(i => shoots[i] == who[i] < 8), "battle-shaped.first-goes-farthest, no castle given: eight men without bows come up the stair first and eight archers after them: the archers still get the eight shooting places (" + L(who) + ")");
                int passed = fine ? Passed(places, who, InFile(16), 0, shoots) : -1;
                Check(passed == 0, "battle-shaped.first-goes-farthest, no castle given: and nobody passes a man of his own kind who stands already (" + passed + " times; " + L(who) + ")");
            }

            /// <summary>In a scatter the list of places has no order from left to right: whoever goes where doesn't lean on it.</summary>
            private static void InAnyOrder()
            {
                var rnd = new Random(9); var wrong = new List<string>();
                for (int k = 0; k < 200; k++)
                {
                    int np = rnd.Next(2, 40), nm = rnd.Next(1, np + 1);
                    var places = Enumerable.Range(0, np).Select(i => S(i * 3, 0, 8, 0.05 + rnd.NextDouble() * 0.9)).OrderBy(p => rnd.Next()).ToList();
                    int[] who = Who(places, Enumerable.Range(0, nm).Select(i => P(rnd.NextDouble() * 60, -8 - rnd.NextDouble() * 30)).ToList(), All(nm, true));
                    string at = "scatter " + k + ", " + nm + " archers, " + np + " stations: ", fault = ShapedMade.Faulty(who, nm, np);
                    if (fault != null || who.Any(w => w < 0)) { wrong.Add(at + (fault ?? "somebody has no place")); continue; }
                    double least = who.Min(w => places[w].View); int better = Enumerable.Range(0, np).Except(who).Count(p => places[p].View > least);
                    if (better > 0) wrong.Add(at + better + " free ones have a better view than the worst that is taken");
                }
                Check(wrong.Count == 0, "battle-shaped.best-view: two hundred scatters by chance, their places listed in no order: each man has one of his own, and the best views are taken (" + ShapedMade.Wrong(wrong) + ")");
            }

            /// <summary>On the ground no such order is asked for: only that each has a place of his own, from wherever they come.</summary>
            private static void OnTheGround()
            {
                var line = Enumerable.Range(0, 12).Select(i => S(i * 3, 0, 0, 0)).ToList();
                var block = Enumerable.Range(0, 16).Select(i => S(i % 2, -(i / 2) * 1.5, 0, 0, i / 2)).ToList();
                foreach (var (what, places, men) in new[]
                {
                    ("a line, they come from its end", line, Enumerable.Range(0, 12).Select(i => P(-6 - i * 2, 0)).ToList()), ("a line, they come one behind the other at right angles to its end", line, Enumerable.Range(0, 12).Select(i => P(0, -6 - i * 2)).ToList()),
                    ("two abreast and eight deep, they come from behind", block, Enumerable.Range(0, 16).Select(i => P(i % 2, -20 - i / 2 * 1.5)).ToList())
                })
                {
                    int[] who = Who(places, men, All(men.Count, false));
                    Check(ShapedMade.Faulty(who, men.Count, places.Count) == null && who.All(w => w >= 0), "contract 5, who goes where: on the ground, " + what + ": each has a place of his own; who goes farthest nobody asks there (" + L(who) + ")");
                }
            }

            // ---------- by chance ----------

            private static void WallsByChance()
            {
                var rnd = new Random(5); List<string> once = new List<string>(), none = new List<string>(), first = new List<string>(), best = new List<string>(), filled = new List<string>(), foot = new List<string>(), deeper = new List<string>(); int mixed = 0, few = 0, three = 0;
                for (int k = 0; k < 400; k++)
                {
                    // in the order of the contract: row by row, in a row from left to right
                    int stations = rnd.Next(0, 50), behind = rnd.Next(0, stations + 1), deep = rnd.Next(3) == 0 && behind == stations ? 0 : rnd.Next(0, behind + 1), wait = rnd.Next(0, 40), np = stations + behind + deep + wait, nm = rnd.Next(0, 130);
                    var xs = Enumerable.Range(0, 100).OrderBy(i => rnd.Next()).Take(stations).OrderBy(x => x).Select(x => x * 3.0).ToArray();
                    var places = xs.Select(x => S(x, 0, 8, 0.05 + rnd.NextDouble() * 0.9)).Concat(xs.Take(behind).Select(x => S(x, -1, 8, 0, 1))).Concat(xs.Take(deep).Select((x, i) => S(x, i < deep / 2 ? -3 : -2, 8, 0, i < deep / 2 ? 3 : 2)).OrderBy(p => p.Row)).Concat(Enumerable.Range(0, wait).Select(i => S(40 + i % 8, -20 - i / 8, 0, 0, 4, true))).ToList();
                    var men = Enumerable.Range(0, nm).Select(i => P(rnd.NextDouble() * 60 - 20, -8 - rnd.NextDouble() * 32)).ToList();
                    int part = rnd.Next(0, 5);
                    bool[] shoots = Enumerable.Range(0, nm).Select(i => rnd.Next(4) < part).ToArray();
                    int[] who = Who(places, men, shoots);
                    int archers = shoots.Count(s => s);
                    string at = "crowd " + k + ", " + nm + " men, " + archers + " archers, " + stations + "+" + behind + "+" + deep + "+" + wait + " places: ", fault = ShapedMade.Faulty(who, nm, np);
                    if (fault != null) { once.Add(at + fault); continue; }
                    if (archers > 0 && archers < nm) mixed++;
                    if (who.Count(w => w >= 0) != Math.Min(np, nm)) none.Add(at + who.Count(w => w >= 0) + " have one");
                    int[] At(bool archer, Func<ShapedPlace, bool> which) => Enumerable.Range(0, nm).Where(i => shoots[i] == archer && who[i] >= 0 && which(places[who[i]])).ToArray();
                    int Free(Func<ShapedPlace, bool> which) => Enumerable.Range(0, np).Except(who).Count(p => which(places[p]));
                    int[] shooting = At(true, ShapedMade.Shooting), needless = At(false, ShapedMade.Shooting);
                    if (shooting.Length < Math.Min(archers, stations)) first.Add(at + shooting.Length + " archers at one");
                    if (shooting.Length > 0 && Enumerable.Range(0, stations).Except(shooting.Select(i => who[i])).Any(p => places[p].View > shooting.Min(i => places[who[i]].View))) best.Add(at + "an archer sees " + ShapedMade.N(shooting.Min(i => places[who[i]].View)) + ", and no archer stands where one sees " + ShapedMade.N(Enumerable.Range(0, stations).Except(shooting.Select(i => who[i])).Max(p => places[p].View)));
                    if (archers < stations) few++;
                    if (needless.Length > 0 && Free(p => !ShapedMade.Shooting(p)) > 0) foot.Add(at + needless.Length + " with nothing to shoot at shooting places, " + Free(p => !ShapedMade.Shooting(p)) + " other places free");
                    // nobody has to stand deeper than one row as an archer unless the archers are more than all other places
                    int must = Math.Max(0, archers - stations - behind - wait), sunk = At(true, ShapedMade.Deep).Length;
                    if (deep > 0 && archers > stations) three++;
                    if (sunk > must) deeper.Add(at + sunk + " archers in the second or third row, " + must + " would have to");
                    bool Row1(ShapedPlace p) => ShapedMade.Behind(p) && p.Row == 1;
                    if (Free(Row1) > 0 && At(true, p => p.Waits).Length + At(false, p => p.Waits).Length > 0) filled.Add(at + "somebody waits, " + Free(Row1) + " places right behind the shooters are free");
                    if (Free(ShapedMade.Deep) > 0 && At(false, p => p.Waits).Length > 0) filled.Add(at + "a foot soldier waits, " + Free(ShapedMade.Deep) + " places in the second and third row are free");
                }
                Check(once.Count == 0 && mixed > 150, "battle-shaped.no-room: four hundred crowds and walls by chance, " + mixed + " with archers and others, also with more men than places: nobody shares a place (" + ShapedMade.Wrong(once) + ")");
                Check(none.Count == 0, "battle-shaped.no-room: and nobody is left without a place while there is one (" + ShapedMade.Wrong(none) + ")");
                Check(first.Count == 0, "contract 5, who goes where: and archers have the shooting places before others (" + ShapedMade.Wrong(first) + ")");
                Check(best.Count == 0, "battle-shaped.best-view: and theirs are those with the best view (" + ShapedMade.Wrong(best) + ")");
                Check(foot.Count == 0 && few > 50, "battle-shaped.comes-behind: and in " + few + " with fewer archers than shooting places, a man with nothing to shoot has one only when nothing else is left (" + ShapedMade.Wrong(foot) + ")");
                Check(deeper.Count == 0 && three > 50, "battle-shaped.foot-behind: and in " + three + " with a second or third row and archers behind the shooters, none of them stands there while there is any other place, one to wait at too (" + ShapedMade.Wrong(deeper) + ")");
                Check(filled.Count == 0, "contract 5, kinds of places: and nobody waits while a place behind the shooters is free that he may take (" + ShapedMade.Wrong(filled) + ")");
            }

            private static void GroundByChance()
            {
                var rnd = new Random(6); List<string> once = new List<string>(), front = new List<string>(), filled = new List<string>(); int mixed = 0;
                for (int k = 0; k < 300; k++)
                {
                    int wide = rnd.Next(1, 40), np = rnd.Next(1, 160), nm = rnd.Next(1, 160), sx = rnd.Next(-60, 60), sy = rnd.Next(-60, 60);
                    var places = Enumerable.Range(0, np).Select(i => S(i % wide, -(i / wide) * 1.5, 0, 0, i / wide)).ToList();
                    var men = Enumerable.Range(0, nm).Select(i => P(sx + rnd.NextDouble() * 20, sy + rnd.NextDouble() * 20)).ToList();
                    bool[] shoots = Enumerable.Range(0, nm).Select(i => rnd.Next(3) == 0).ToArray();
                    int[] who = Who(places, men, shoots);
                    string at = "crowd " + k + ", " + nm + " men, " + shoots.Count(s => s) + " archers, " + np + " places, " + wide + " wide: ", fault = ShapedMade.Faulty(who, nm, np);
                    if (fault != null || who.Count(w => w >= 0) != Math.Min(np, nm)) { once.Add(at + (fault ?? who.Count(w => w >= 0) + " have a place")); continue; }
                    int last = Enumerable.Range(0, nm).Where(i => !shoots[i] && who[i] >= 0).Select(i => places[who[i]].Row).DefaultIfEmpty(-1).Max(), earliest = Enumerable.Range(0, nm).Where(i => shoots[i] && who[i] >= 0).Select(i => places[who[i]].Row).DefaultIfEmpty(2000).Min();
                    if (last >= 0 && earliest < 2000) mixed++;
                    if (last > earliest) front.Add(at + "an archer in row " + earliest + ", a shield in row " + last);
                    if (!who.Where(w => w >= 0).Select(w => places[w].Row).OrderBy(r => r).SequenceEqual(Enumerable.Range(0, Math.Min(np, nm)).Select(i => i / wide))) filled.Add(at + "a row begun before the one in front of it was full");
                }
                Check(once.Count == 0, "battle-shaped.no-room: three hundred crowds on open ground by chance: nobody shares a place, and nobody is without one while there is one (" + ShapedMade.Wrong(once) + ")");
                Check(front.Count == 0 && mixed > 150, "battle-shaped.shields-in-front: and in " + mixed + " with both, no archer stands in a row before a man with a shield (" + ShapedMade.Wrong(front) + ")");
                Check(filled.Count == 0, "contract 2, ranks: and every place of a rank is taken before the next one begins (" + ShapedMade.Wrong(filled) + ")");
            }

            private static void BothByChance()
            {
                var rnd = new Random(7); List<string> once = new List<string>(), first = new List<string>(), front = new List<string>();
                for (int k = 0; k < 300; k++)
                {
                    int ground = rnd.Next(1, 30), stations = rnd.Next(1, 30), nm = rnd.Next(1, 130), np = 2 * (ground + stations), of = rnd.Next(1, 5);
                    List<ShapedPlace> places = Both(ground, stations);
                    var men = Enumerable.Range(0, nm).Select(i => P(rnd.NextDouble() * 60 - 20, rnd.NextDouble() * -40)).ToList();
                    bool[] shoots = Enumerable.Range(0, nm).Select(i => rnd.Next(5) < of).ToArray();
                    int[] who = Who(places, men, shoots);
                    string at = "crowd " + k + ", " + nm + " men, " + shoots.Count(s => s) + " archers, " + stations + " stations, " + ground + " on the ground: ", fault = ShapedMade.Faulty(who, nm, np);
                    if (fault != null || who.Count(w => w >= 0) != Math.Min(np, nm)) { once.Add(at + (fault ?? who.Count(w => w >= 0) + " have a place")); continue; }
                    int archers = shoots.Count(s => s), at1 = Enumerable.Range(0, nm).Count(i => shoots[i] && who[i] >= ground && who[i] < ground + stations);
                    if (at1 < Math.Min(archers, stations)) first.Add(at + at1 + " archers at one");
                    // on the ground: no archer in front while a man with a shield stands behind on the same ground
                    bool Ground(int i, int row) => who[i] >= 0 && places[who[i]].X < 50 && places[who[i]].Row == row;
                    int inFront = Enumerable.Range(0, nm).Count(i => shoots[i] && Ground(i, 0)), shieldBehind = Enumerable.Range(0, nm).Count(i => !shoots[i] && Ground(i, 1));
                    if (inFront > 0 && shieldBehind > 0) front.Add(at + inFront + " archers in front, " + shieldBehind + " shields behind");
                }
                Check(once.Count == 0, "battle-shaped.no-room: three hundred lines from the ground onto a wall by chance: nobody shares a place, and nobody is without one while there is one (" + ShapedMade.Wrong(once) + ")");
                Check(first.Count == 0, "battle-shaped.shields-in-front: and archers come first where the places are shooting places (" + ShapedMade.Wrong(first) + ")");
                Check(front.Count == 0, "battle-shaped.shields-in-front: and on the ground of the same line shields stand before archers (" + ShapedMade.Wrong(front) + ")");
            }

            /// <summary>Walks with men on them already, and others who come up a stair somewhere along them.</summary>
            private static void OnTheWalkByChance() { foreach (var (where, origin) in Lies) OnTheWalk(where, origin); }
            private static void OnTheWalk(string where, double origin)
            {
                var rnd = new Random(10); List<string> crossed = new List<string>(), none = new List<string>(); int all = 0;
                for (int k = 0; k < 300; k++)
                {
                    int np = rnd.Next(4, 50), e = rnd.Next(np); double x = origin, y = origin, way = rnd.NextDouble() * 6.28, along = 0; int side = rnd.Next(2) == 0 ? 1 : -1;
                    double bend = -side * rnd.NextDouble() * 0.6 / np;   // away from the stair, so that its head is the nearest for all who stand on it
                    var places = new List<ShapedPlace>();
                    for (int i = 0; i < np; i++) { places.Add(On(x, y, 0.05 + rnd.NextDouble() * 0.9, along, Math.Cos(way), Math.Sin(way))); double d = 1 + rnd.NextDouble() * 3; along += d; x += d * Math.Cos(way); y += d * Math.Sin(way); way += bend; }
                    // on the walk: at places of the line, 3 m apart and more
                    var on = new List<ShapedPlace>();
                    foreach (ShapedPlace p in places) if (rnd.Next(3) == 0 && (on.Count == 0 || p.Along >= on[on.Count - 1].Along + Step)) on.Add(p);
                    int late = rnd.Next(0, np - on.Count + 1); if (on.Count + late == 0) continue;
                    ShapedPlace head = places[e]; double wx = head.Fx * side, wy = head.Fy * side, off = 8;
                    var men = new List<(double[] At, double Along)>();
                    foreach (ShapedPlace p in on) men.Add((P(p.X, p.Y, 8), p.Along));
                    for (int i = 0; i < late; i++) { men.Add((P(head.X + wx * off, head.Y + wy * off), double.NaN)); off += 0.6 + rnd.NextDouble() * 4; }
                    men = men.OrderBy(m => rnd.Next()).ToList();
                    int[] who = Who(places, men.Select(m => m.At).ToList(), All(men.Count, true));
                    string at = "walk " + k + ", " + on.Count + " men on it, " + late + " on a stair " + ShapedMade.N(head.Along) + " m along, " + np + " places on " + ShapedMade.N(along) + " m: ", fault = ShapedMade.Faulty(who, men.Count, np);
                    if (fault != null || who.Any(w => w < 0)) { none.Add(at + (fault ?? "somebody has no place")); continue; }
                    all++;
                    int n = Crossed(places, who, men.Select(m => m.Along).ToArray()); if (n > 0) crossed.Add(at + n + " pairs of those on it");
                }
                Check(none.Count == 0, "battle-shaped.no-room, no castle given: three hundred walks by chance with men on them already, others come up a stair: each has a place of his own (a walk " + where + "; " + ShapedMade.Wrong(none) + ")");
                Check(crossed.Count == 0 && all > 200, "contract 5, who goes where, no castle given: and those on the walk keep their order along it (a walk " + where + "; " + ShapedMade.Wrong(crossed) + ")");
            }

            /// <summary>Straight walks and some that bend a little, and a file of men that comes to one end of it.</summary>
            private static void WalksByChance() { foreach (var (where, origin) in Lies) { Walks(false, where, origin); Walks(true, where, origin); } }
            private static void Walks(bool bent, string where, double origin)
            {
                var rnd = new Random(8); List<string> wrong = new List<string>(), none = new List<string>(); int along0 = 0;
                for (int k = 0; k < 300; k++)
                {
                    int np = rnd.Next(2, 60), nm = rnd.Next(2, np + 1); double x = origin, y = origin, way = rnd.NextDouble() * 6.28, along = 0, bend = bent ? (rnd.NextDouble() - 0.5) * 1.2 / np : 0;
                    double fx = Math.Cos(way), fy = Math.Sin(way); int up = rnd.Next(3);   // they come along the walk, or up a stair on its left or right side; then it bends away from them, so that its beginning is the nearest for all
                    if (up > 0) bend = up == 1 ? -Math.Abs(bend) : Math.Abs(bend);
                    var places = new List<ShapedPlace>();
                    for (int i = 0; i < np; i++) { places.Add(On(x, y, 0.05 + rnd.NextDouble() * 0.9, along, Math.Cos(way), Math.Sin(way))); double d = 1 + rnd.NextDouble() * 3; along += d; x += d * Math.Cos(way); y += d * Math.Sin(way); way += bend; }
                    double wx = up == 0 ? -fx : up == 1 ? -fy : fy, wy = up == 0 ? -fy : up == 1 ? fx : -fx;
                    double off = 6; var far = new double[nm];
                    for (int i = 0; i < nm; i++) { far[i] = off; off += 0.6 + rnd.NextDouble() * 2; }
                    far = far.OrderBy(f => rnd.Next()).ToArray();
                    int[] who = Who(places, far.Select(f => P(origin + wx * f, origin + wy * f, 8)).ToList(), All(nm, true));
                    string at = "walk " + k + ", " + nm + " men, " + np + " places: ", fault = ShapedMade.Faulty(who, nm, np);
                    if (fault != null || who.Any(w => w < 0)) { none.Add(at + (fault ?? "somebody has no place")); continue; }
                    if (up > 0) continue;   // on a stair at the walk's own height the order is asked for only with its castle
                    along0++;
                    // the way in is the walk's beginning; who passes whom, and how far they were behind each other
                    List<(int First, int Later)> pass = Passes(places, who, far, 0);
                    if (pass.Count == 0) continue;
                    (int first, int later) = pass.OrderByDescending(two => far[two.Later] - far[two.First]).First();
                    if (far[later] - far[first] < Apart) continue;
                    wrong.Add(at + pass.Count + " times somebody passes one who stands: the one " + ShapedMade.N(far[first]) + " m from its beginning goes " + ShapedMade.N(places[who[first]].Along) + " m along, the one " + ShapedMade.N(far[later]) + " m from it " + ShapedMade.N(places[who[later]].Along) + " m; the whole walk " + ShapedMade.N(along) + " m");
                }
                string kind = bent ? "walks that bend a little" : "straight walks";
                Check(none.Count == 0, "battle-shaped.no-room, no castle given: three hundred " + kind + " by chance, men come to their beginning along the walk or up a stair beside it: each has a place of his own (a walk " + where + "; " + ShapedMade.Wrong(none) + ")");
                Check(wrong.Count == 0 && along0 > 50, "battle-shaped.first-goes-farthest, no castle given: and on the " + along0 + " " + kind + " where they come along the walk nobody has to pass a man who stands already and came at least 3 m before him (a walk " + where + "; " + ShapedMade.Wrong(wrong) + ")");
            }
        }

        // ---------- each man his own place on a wall ----------

        private sealed class ShapedMan
        {
            public double[] At; public bool Shoots = true; public int Has = -1; public string Name;
        }

        private sealed class ShapedSeatsBench
        {
            /// <summary>battle-shaped.at-a-time.</summary>
            private const int AtATime = 6;

            private static ShapedPlace S(double x, double y, double z, double view, int row = 0, bool waits = false, int floor = 1) => ShapedMade.S(x, y, z, view, row, waits, floor);
            private static double[] Spot(ShapedPlace p) => new[] { p.X, p.Y, p.Z };
            private static int[] Keep(IList<ShapedPlace> places, IList<ShapedMan> men) => ShapedMade.AskKeep(places, men.Select(m => m.At).ToList(), men.Select(m => m.Shoots).ToList(), men.Select(m => m.Has).ToList());
            private static bool Shooting(ShapedPlace p) => ShapedMade.Shooting(p);
            private static bool Behind(ShapedPlace p) => ShapedMade.Behind(p);
            /// <summary>A man at each of these places, standing there, called by its number.</summary>
            private static List<ShapedMan> Standing(IList<ShapedPlace> places, params int[] at) => at.Select(i => new ShapedMan { At = Spot(places[i]), Has = i, Name = "at " + i }).ToList();
            private static List<ShapedMan> Standing(IList<ShapedPlace> places) => Standing(places, Enumerable.Range(0, places.Count).ToArray());
            private static ShapedMan New(double x, double y, double z, bool shoots, string name) => new ShapedMan { At = new[] { x, y, z }, Shoots = shoots, Name = name };
            private static string Moves(IList<ShapedMan> men, int[] now) => now == null || now.Length != men.Count ? "no answer for each man" : string.Join(", ", Enumerable.Range(0, now.Length).Where(i => now[i] != men[i].Has).Select(i => (men[i].Name ?? "man " + i) + " to " + now[i]).DefaultIfEmpty("nobody moves"));
            private static int Moved(IList<ShapedMan> men, int[] now) => now == null || now.Length != men.Count ? -1 : Enumerable.Range(0, now.Length).Count(i => now[i] != men[i].Has);
            private static int At(IList<ShapedMan> men, int[] now, string name) { if (now != null && now.Length == men.Count) for (int i = 0; i < men.Count; i++) if (men[i].Name == name) return now[i]; return -2; }
            /// <summary>These and nobody else move: "at 8", 2, "at 11", 8.</summary>
            private static bool Only(IList<ShapedMan> men, int[] now, params object[] moves) => Moved(men, now) == moves.Length / 2 && Enumerable.Range(0, moves.Length / 2).All(i => At(men, now, (string)moves[2 * i]) == (int)moves[2 * i + 1]);
            /// <summary>How many leave a place they have; two who change places count once.</summary>
            private static int Leave(IList<ShapedMan> men, int[] now)
            {
                int[] leave = Enumerable.Range(0, now.Length).Where(i => men[i].Has >= 0 && now[i] != men[i].Has).ToArray();
                return leave.Length - leave.Count(a => leave.Any(b => b < a && now[a] == men[b].Has && now[b] == men[a].Has));
            }

            /// <summary>What came of asking again and again until nobody moved any more.</summary>
            private sealed class Rest
            {
                public int Looks = -1, Most; public string Wrong, Back, Seen; public readonly HashSet<ShapedMan> Moved = new HashSet<ShapedMan>();
                public bool Quiet => Looks >= 0;
                public override string ToString() => Quiet ? Moved.Count + " moved in " + Looks + " looks" : Wrong;
            }

            /// <summary>arrive: each man stands at his place by the next look; else he is still where he was. watch: looks at each answer before anybody goes, and says what is wrong with it; the first of that is kept.</summary>
            private static Rest Quiet(IList<ShapedPlace> places, IList<ShapedMan> men, bool arrive = true, int most = 400, Func<int[], string> watch = null)
            {
                var r = new Rest(); var left = new HashSet<(ShapedMan, int)>();
                for (int look = 0; look < most; look++)
                {
                    int[] now = Keep(places, men);
                    string fault = ShapedMade.Faulty(now, men.Count, places.Count);
                    if (fault != null) { r.Wrong = "look " + look + ": " + fault; return r; }
                    if (Moved(men, now) == 0) { r.Looks = look; return r; }
                    r.Most = Math.Max(r.Most, Leave(men, now));
                    string seen = watch?.Invoke(now); if (seen != null && r.Seen == null) r.Seen = "look " + look + ": " + seen;
                    for (int i = 0; i < men.Count; i++)
                    {
                        if (now[i] == men[i].Has) continue;
                        if (men[i].Has >= 0) left.Add((men[i], men[i].Has));
                        if (now[i] >= 0 && left.Contains((men[i], now[i]))) r.Back = "look " + look + ": " + men[i].Name + " goes back to place " + now[i] + ", which he had left";
                        r.Moved.Add(men[i]); men[i].Has = now[i];
                        if (now[i] >= 0 && arrive) men[i].At = Spot(places[now[i]]);
                    }
                }
                r.Wrong = "no rest in " + most + " looks";
                return r;
            }

            /// <summary>A walk 8 m up with stations 4 m apart, the first with the best view, places behind the first of them, and places to wait at in the yard 20 m inside.</summary>
            private static List<ShapedPlace> Wall(int stations, int behind, int wait) =>
                Enumerable.Range(0, stations).Select(i => S(i * 4, 0, 8, 0.6 - i * 0.4 / Math.Max(1, stations))).Concat(Enumerable.Range(0, behind).Select(i => S(i * 4, -1, 8, 0, 1))).Concat(Enumerable.Range(0, wait).Select(i => S(i * 4, -20, 0, 0, 2, true, 0))).ToList();

            public void Run()
            {
                foreach (Action part in new Action[] { Nothing, OneFalls, TheNearest, HowFarApart, TheManBehind, OnAnotherWalk, OnAnotherFloor, StationNotView, NotAShooter, BestViewFirst, NoArrows, ManyWithoutArrows, WhoJoins, MoreJoin, ThreeDeep, AtATimeOnly, WhileTheyWalk, ManyFall, GapCloses, ForemostFirst, ShieldsClose, NobodyChanges, LastRank, WhoJoinsTheLine, ArchersJoin, StretchOfWall, OneFloorForBoth, NoStationAnywhere, NoPlaceYet, PastTheOthers, AnyOrder, GroundGone, ManyGone, GoneByChance, NobodyBehind, SeveralGaps, WallAndGround, AllTogether, ByChance, LinesByChance, HowLong }) ShapedMade.Part("each his own place", part);
            }

            private static void Nothing()
            {
                List<ShapedPlace> places = Wall(10, 5, 5);
                List<ShapedMan> men = Standing(places);
                int[] now = Keep(places, men);
                Check(Only(men, now), "battle-shaped.own-place: nothing has changed: nobody moves (" + Moves(men, now) + ")");
                men = Standing(places, 0, 1, 2);
                now = Keep(places, men);
                Check(Only(men, now), "battle-shaped.own-place: three shooters and many free places, also shooting places: whoever has one keeps it (" + Moves(men, now) + ")");
                men = Standing(places); foreach (ShapedMan m in men) m.At = new[] { m.At[0] + 60, m.At[1] - 50, 0 };
                now = Keep(places, men);
                Check(Only(men, now), "battle-shaped.own-place: all still on their way, far from their places: each keeps the one he has (" + Moves(men, now) + ")");
                now = Keep(places, new List<ShapedMan>());
                Check(now != null && now.Length == 0, "battle-shaped.own-place: nobody is left: no answer and no fault (" + ShapedMade.L(now) + ")");
                men = Enumerable.Range(0, 3).Select(i => New(i, -10, 0, true, "new " + i)).ToList();
                now = Keep(new List<ShapedPlace>(), men);
                Check(now != null && now.SequenceEqual(new[] { -1, -1, -1 }), "battle-shaped.no-room: three men and no place: none for each (" + ShapedMade.L(now) + ")");
                men = new List<ShapedMan> { New(1, -10, 0, true, "new") };
                now = Keep(places.Take(1).ToList(), men);
                Check(now != null && now.SequenceEqual(new[] { 0 }), "battle-shaped.own-place: one man without a place and one free place: it is his (" + ShapedMade.L(now) + ")");
            }

            private static void OneFalls()
            {
                for (int gone = 0; gone < 6; gone++)
                {
                    List<ShapedPlace> places = Wall(6, 0, 4);
                    List<ShapedMan> men = Standing(places);
                    men.RemoveAt(gone);
                    int[] now = Keep(places, men);
                    int comes = now == null ? -1 : Array.IndexOf(now, gone);
                    Check(Moved(men, now) == 1 && comes >= 0 && places[men[comes].Has].Waits, "battle-shaped.own-place: the man at shooting place " + gone + " of six falls, four wait: one of those comes, and nobody else moves (" + Moves(men, now) + ")");
                }
            }

            private static void TheNearest()
            {
                List<ShapedPlace> places = Wall(6, 0, 6);
                List<ShapedMan> men = Standing(places);
                men.RemoveAt(2);
                int[] now = Keep(places, men);
                Check(Only(men, now, "at 8", 2), "contract 5, keep 1: of those who wait the nearest comes, the one right below (" + Moves(men, now) + ")");
                men.First(m => m.Name == "at 8").Shoots = false;
                now = Keep(places, men);
                Check(Moved(men, now) == 1 && (At(men, now, "at 7") == 2 || At(men, now, "at 9") == 2), "contract 5, keep 1: the nearest has nothing left to shoot: the nearest who has comes (" + Moves(men, now) + ")");
                // one stands behind the shooters of the same walk, so many metres along it; another waits below, 21.5 m away
                foreach (var (along, comes, why) in new[] { (12, 31, "the one on the walk is nearer"), (32, 31, "the other is nearer, but his whole way counts double"), (40, 31, "the same, 43 m against 40"), (48, 32, "the one below is nearer also when that counts double, 43 m against 48"), (116, 32, "the one below is much nearer") })
                {
                    places = Enumerable.Range(0, 31).Select(i => S(i * 4, 0, 8, 0.5 - i * 0.01)).ToList();
                    places.Add(S(along, -1, 8, 0, 1)); places.Add(S(0, -20, 0, 0, 2, true, 0));
                    men = Standing(places);
                    men.RemoveAt(0);
                    now = Keep(places, men);
                    Check(At(men, now, "at " + comes) == 0, "battle-shaped.other-floor-double: one stands behind the shooters " + along + " m along the walk, another waits below, 21.5 m away: " + why + " (" + Moves(men, now) + ")");
                }
            }

            /// <summary>Another floor is more than 1.5 m higher or lower: 20 m to there count as 40, against 30 m on the walk itself.</summary>
            private static void HowFarApart()
            {
                foreach (double up in new[] { -1.4, 1.4, -1.6, 1.6, -8, 5 })
                {
                    bool other = Math.Abs(up) > 1.5; string how = ShapedMade.N(Math.Abs(up)) + " m " + (up < 0 ? "lower" : "higher") + ": " + (other ? "that is another floor, and the one on the walk comes" : "that is the same floor, and he comes");
                    // to a free shooting place
                    var places = new List<ShapedPlace> { S(0, 0, 8, 0.6), S(30, 0, 8, 0.5), S(30, -1, 8, 0, 1), S(0, -20, 8 + up, 0, 2, true, 0) };
                    List<ShapedMan> men = Standing(places, 1, 2, 3);
                    int[] now = Keep(places, men);
                    Check(At(men, now, other ? "at 2" : "at 3") == 0, "battle-shaped.floor-apart: a shooting place falls free, one stands behind the shooters 30 m along the walk, one waits 20 m away and " + how + " (" + Moves(men, now) + ")");
                    // one who has only just joined, by where he stands
                    men = Standing(places, 1, 2); men.Add(New(0, -20, 8 + up, true, "new"));
                    now = Keep(places, men);
                    Check(At(men, now, other ? "at 2" : "new") == 0, "battle-shaped.floor-apart: the same with one who has no place yet, 20 m away and " + how + " (" + Moves(men, now) + ")");
                    // whoever changes places with one who has nothing left
                    men = Standing(places); men[0].Shoots = false;
                    now = Keep(places, men);
                    Check(Only(men, now, "at 0", other ? 2 : 3, other ? "at 2" : "at 3", 0), "battle-shaped.other-floor-double: a shooter has nothing left, one behind the shooters 30 m along the walk has, one who waits 20 m away too, " + how + " to change places with him (" + Moves(men, now) + ")");
                    // up to a free place behind the shooters: one waits 30 m off on the walk's own height
                    places = new List<ShapedPlace> { S(0, 0, 8, 0.6), S(0, -1, 8, 0, 1), S(0, -21, 8 + up, 0, 2, true, 0), S(30, -1, 8, 0, 2, true, 0) };
                    men = Standing(places, 0, 2, 3);
                    now = Keep(places, men);
                    Check(Only(men, now, other ? "at 3" : "at 2", 1), "battle-shaped.other-floor-double: a place behind the shooters falls free, one waits 30 m off at its height, one 20 m off, " + how.Replace("the one on the walk", "the other one") + " (" + Moves(men, now) + ")");
                }
            }

            /// <summary>One close behind the shooters goes to the front; his own place, free now, is one that somebody who waits comes up to.</summary>
            private static void TheManBehind()
            {
                List<ShapedPlace> places = Wall(6, 6, 6);
                for (int gone = 0; gone < 6; gone++)
                {
                    List<ShapedMan> men = Standing(places);
                    men.RemoveAt(gone);
                    int[] now = Keep(places, men);
                    Check(At(men, now, "at " + (gone + 6)) == gone, "contract 5, keep 1: the man at shooting place " + gone + " falls: the one close behind him follows (" + Moves(men, now) + ")");
                    Check(Only(men, now, "at " + (gone + 6), gone, "at " + (gone + 12), gone + 6), "battle-shaped.own-place: and up to where he stood comes the nearest of those who wait; nobody else moves (" + Moves(men, now) + ")");
                }
                List<ShapedMan> row = Standing(places);
                row.RemoveAt(8);   // behind station 2
                int[] up = Keep(places, row);
                Check(Only(row, up, "at 14", 8), "battle-shaped.comes-behind: one of the row behind the shooters falls: the nearest of those who wait comes up to his place, and nobody else moves (" + Moves(row, up) + ")");
                foreach (ShapedMan m in row) if (m.Has >= 12) m.Shoots = false;
                up = Keep(places, row);
                Check(Only(row, up, "at 14", 8), "contract 5, keep 5: the same when those who wait have nothing to shoot (" + Moves(row, up) + ")");
                row = Standing(places);
                row.RemoveAt(13);
                int[] below = Keep(places, row);
                Check(Only(row, below), "battle-shaped.own-place: one of those who wait falls: nobody moves for that (" + Moves(row, below) + ")");
            }

            private static void OnAnotherWalk()
            {
                // the line's walk with one man behind the shooters, another walk, and the yard
                foreach (var (what, z, x, yard) in new[] { ("a walk 3.5 m lower, 5 m away", 4.5, 0.0, 20.0), ("a walk 4 m higher, 5 m away", 12, 0.0, 20.0), ("a walk 3.5 m lower, and the yard 60 m away", 4.5, 0.0, 60.0), ("a walk of the same height across a gap of 30 m, and the yard 60 m away", 8, 38, 60) })
                {
                    var places = new List<ShapedPlace> { S(0, 0, 8, 0.6), S(4, 0, 8, 0.5), S(0, -1, 8, 0, 1), S(x, 4, z, 0.4, floor: 2), S(x + 4, 4, z, 0.3, floor: 2), S(2, -yard, 0, 0, 2, true, 0) };
                    List<ShapedMan> men = Standing(places, 0, 1, 2, 4, 5);
                    int[] now = Keep(places, men);
                    Check(Only(men, now, "at 5", 3), "battle-shaped.who-waits-comes: " + what + ": to the place that falls free there comes the one who waits, not the one behind the shooters here (" + Moves(men, now) + ")");
                    men = Standing(places, 0, 1, 2, 4);
                    now = Keep(places, men);
                    Check(Only(men, now, "at 2", 3), "battle-shaped.who-waits-comes: " + what + ": when nobody waits, the one behind the shooters comes (" + Moves(men, now) + ")");
                    men = Standing(places, 0, 1, 2, 4, 5); men[4].Shoots = false;
                    now = Keep(places, men);
                    Check(Only(men, now, "at 2", 3, "at 5", 2), "contract 5, keep 1: " + what + ": the only one who waits has nothing to shoot: the one behind the shooters goes, who has, and the other comes up to his place (" + Moves(men, now) + ")");
                    men = Standing(places, 0, 1, 2, 4); men.Add(New(2, -yard - 5, 0, true, "new"));
                    now = Keep(places, men);
                    Check(Only(men, now, "new", 3), "contract 5, keep 1: " + what + ": nobody waits, but an archer has just joined and has no place yet: he comes, not the one behind the shooters (" + Moves(men, now) + ")");
                    men = Standing(places, 1, 2, 3, 4, 5);
                    now = Keep(places, men);
                    Check(Only(men, now, "at 2", 0, "at 5", 2), "contract 5, keep 1: " + what + ": a place on the walk of the line falls free: the man right behind it follows, he is the nearest (" + Moves(men, now) + ")");
                }
            }

            /// <summary>Elsewhere is another Floor, or the same Floor more than 1.5 m higher or lower, as in a tower whose floors hang together.</summary>
            private static void OnAnotherFloor()
            {
                foreach (var (up, floor) in new[] { (0.0, 2), (1.4, 2), (1.6, 1), (-1.6, 1), (5, 1), (-5, 1), (1.4, 1), (-1.4, 1), (0, 1) })
                {
                    bool elsewhere = floor != 1 || Math.Abs(up) > 1.5;
                    string what = "a shooting place falls free " + (up == 0 ? "at the same height" : ShapedMade.N(Math.Abs(up)) + " m " + (up > 0 ? "higher" : "lower")) + ", " + (floor == 1 ? "with the same number of the floor" : "on another walk");
                    // 0 and 1: a shooter and the man behind him; 2: the free place, 3 m aside; 4: somebody waits 30 m off in the yard
                    var places = new List<ShapedPlace> { S(0, 0, 8, 0.6), S(0, -1, 8, 0, 1), S(3, 0, 8 + up, 0.4, floor: floor), S(6, 0, 8 + up, 0.3, floor: floor), S(3, -30, 0, 0, 2, true, 0) };
                    List<ShapedMan> men = Standing(places, 0, 1, 3, 4);
                    int[] now = Keep(places, men);
                    Check(elsewhere ? Only(men, now, "at 4", 2) : Only(men, now, "at 1", 2, "at 4", 1), "battle-shaped.who-waits-comes: " + what + ": " + (elsewhere ? "that is elsewhere: the one who waits comes, not the man behind the shooter 3 m away" : "that is the same walk: the man behind the shooter comes as always, and the one who waits comes up to his place") + " (" + Moves(men, now) + ")");
                    men = Standing(places, 0, 1, 3);
                    now = Keep(places, men);
                    Check(Only(men, now, "at 1", 2), "battle-shaped.who-waits-comes: " + what + ", and nobody waits: the man behind the shooter comes (" + Moves(men, now) + ")");
                }
            }

            private static void StationNotView()
            {
                // number 3 has a view but no station's number, number 2 a station's number and no view
                List<ShapedPlace> places = Wall(2, 0, 0);
                places.Add(S(20, 0, 8, 0.3)); places[2].View = 0;
                places.Add(S(24, 0, 8, 0.9)); places[3].Station = -1; places[3].Row = 1;
                List<ShapedMan> men = Standing(places, 0, 1); men.Add(New(24, -3, 8, true, "an archer")); men.Add(New(20, -3, 8, false, "a shield"));
                int[] now = Keep(places, men);
                Check(Only(men, now, "an archer", 2, "a shield", 3), "contract 1, a place: a place is a shooting place when Station is 0 or more, and only then: the archer goes there, the man with a shield to the one that only has a view (" + Moves(men, now) + ")");
            }

            private static void NotAShooter()
            {
                List<ShapedPlace> places = Wall(4, 0, 3);
                List<ShapedMan> men = Standing(places);
                foreach (ShapedMan m in men.Skip(4)) m.Shoots = false;
                men.RemoveAt(1);
                int[] now = Keep(places, men);
                Check(Only(men, now), "battle-shaped.comes-behind: a shooter falls and nobody who waits has anything to shoot: the place stays free, and nobody moves (" + Moves(men, now) + ")");
                // an archer and a man with a shield without a place; one shooting place and one behind it are free
                places = Wall(3, 1, 0);
                men = Standing(places, 0, 1);
                men.Add(New(8, -2, 8, false, "a shield beside it")); men.Add(New(0, -30, 0, true, "an archer far away"));
                now = Keep(places, men);
                Check(Only(men, now, "an archer far away", 2, "a shield beside it", 3), "contract 5, keep 1 and 3: a man with a shield and an archer join, a shooting place and one behind the shooters are free: the archer gets the first, though he is farther away (" + Moves(men, now) + ")");
            }

            private static void BestViewFirst()
            {
                List<ShapedPlace> places = Wall(6, 0, 6);   // the farther right, the less one sees
                List<ShapedMan> men = Standing(places, 0, 2, 3, 5, 10);   // 1 and 4 are free; the only one who waits stands right below 4
                int[] now = Keep(places, men);
                Check(Only(men, now, "at 10", 1), "contract 5, keep 1: two shooting places are free and one man waits, nearer to the one with less to see: he goes to the one with the better view (" + Moves(men, now) + ")");
                men = Standing(places, 0, 2, 3, 5, 7, 10);
                now = Keep(places, men);
                Check(Only(men, now, "at 7", 1, "at 10", 4), "contract 5, keep 1: two are free and two wait: to each comes the one who is nearest to it (" + Moves(men, now) + ")");
            }

            private static void NoArrows()
            {
                List<ShapedPlace> places = Wall(6, 3, 3);
                foreach (var (who, others, partner, what) in new[] { (0, new int[0], 6, "the one behind him has"), (4, new int[0], 8, "nobody stands right behind him"), (2, new[] { 8 }, 7, "the one behind him has nothing either"), (5, new[] { 6, 7, 8 }, 11, "only those who wait have") })
                {
                    List<ShapedMan> men = Standing(places);
                    men[who].Shoots = false; foreach (int o in others) men[o].Shoots = false;
                    int[] now = Keep(places, men);
                    Check(Only(men, now, "at " + who, partner, "at " + partner, who), "battle-shaped.no-arrows: the man at shooting place " + who + " has nothing left to shoot, " + what + ": he changes places with the nearest farther back who has, " + partner + ", and nobody else moves (" + Moves(men, now) + ")");
                    if (ShapedMade.Faulty(now, men.Count, places.Count) != null) continue;
                    for (int i = 0; i < men.Count; i++) { men[i].Has = now[i]; men[i].At = Spot(places[now[i]]); }
                    now = Keep(places, men);
                    Check(Only(men, now), "battle-shaped.no-arrows: and then all is quiet (" + Moves(men, now) + ")");
                }
                List<ShapedMan> m2 = Standing(places);
                foreach (int i in new[] { 7, 10 }) m2[i].Shoots = false;
                int[] n2 = Keep(places, m2);
                Check(Only(m2, n2), "battle-shaped.no-arrows: one behind the shooters and one who waits have nothing left: nobody moves (" + Moves(m2, n2) + ")");
                m2 = Standing(places); foreach (int i in Enumerable.Range(6, 6).Concat(new[] { 3 })) m2[i].Shoots = false;
                n2 = Keep(places, m2);
                Check(Only(m2, n2), "battle-shaped.no-arrows: a shooter has nothing left, and nobody farther back has: nobody moves (" + Moves(m2, n2) + ")");
                m2 = Standing(places); foreach (ShapedMan m in m2) m.Shoots = false;
                n2 = Keep(places, m2);
                Check(Only(m2, n2), "battle-shaped.no-arrows: nobody has anything left: nobody moves (" + Moves(m2, n2) + ")");
                // the one who has something to shoot has only just joined and has no place
                m2 = Standing(places, Enumerable.Range(0, 11).ToArray()); m2[1].Shoots = false; foreach (ShapedMan m in m2.Skip(6)) m.Shoots = false;
                m2.Add(New(30, -30, 0, true, "new"));
                n2 = Keep(places, m2);
                Check(Only(m2, n2, "new", 1, "at 1", 11), "contract 5, keep 2 and 3: a shooter has nothing left, an archer joins who has no place: he gets the shooting place, and the other the one that is free below (" + Moves(m2, n2) + ")");
            }

            private static void ManyWithoutArrows()
            {
                List<ShapedPlace> places = Wall(20, 6, 6);
                List<ShapedMan> men = Standing(places);
                for (int i = 0; i < 20; i += 2) men[i].Shoots = false;   // ten shooters without, twelve farther back with
                Rest r = Quiet(places, men);
                Check(r.Quiet && men.Where(m => Shooting(places[m.Has])).All(m => m.Shoots), "battle-shaped.no-arrows: ten of twenty shooters have nothing left, twelve farther back have: in the end everybody at a shooting place has (" + (r.Quiet ? men.Count(m => Shooting(places[m.Has]) && !m.Shoots) + " without; " : "") + r + ")");
                Check(r.Quiet && r.Moved.Count == 20 && Enumerable.Range(0, 20).Where(i => i % 2 == 1).All(i => men[i].Has == i), "battle-shaped.no-arrows: and by that twenty moved, ten there and ten back; the shooters who still have arrows never did (" + r + ")");
                men = Standing(places);
                for (int i = 0; i < 20; i++) men[i].Shoots = false;
                for (int i = 26; i < 32; i++) men[i].Shoots = false;     // only the six behind the shooters have
                r = Quiet(places, men);
                Check(r.Quiet && men.Count(m => m.Shoots && Shooting(places[m.Has])) == 6 && r.Moved.Count == 12, "battle-shaped.no-arrows: twenty have nothing left and six have: the six go to the front, six go back, and the rest stay (" + (r.Quiet ? men.Count(m => m.Shoots && Shooting(places[m.Has])) + " shoot; " : "") + r + ")");
            }

            /// <summary>Whoever has no place yet: behind the shooters, else to wait, and a shooting place only when nothing else is left.</summary>
            private static void WhoJoins()
            {
                List<ShapedPlace> places = Wall(5, 5, 5);
                foreach (var (free, to, what) in new[] { (new[] { 1, 6, 11 }, 6, "a shooting place, one behind the shooters and one to wait at are free: he gets the one behind"), (new[] { 1, 11 }, 11, "a shooting place and one to wait at are free: he waits"), (new[] { 1 }, 1, "only a shooting place is free: he gets that"), (new int[0], -1, "nothing is free: he has none") })
                {
                    List<ShapedMan> men = Standing(places, Enumerable.Range(0, 15).Except(free).ToArray());
                    foreach (ShapedMan m in men) if (m.Has >= 5) m.Shoots = false;   // else they would come to the shooting place first
                    men.Add(New(4, -2, 8, false, "new"));
                    int[] now = Keep(places, men);
                    Check(to < 0 ? Only(men, now) : Only(men, now, "new", to), "battle-shaped.comes-behind: a man with nothing to shoot joins, " + what + ", and nobody else moves (" + Moves(men, now) + ")");
                }
                List<ShapedMan> near = Standing(places, Enumerable.Range(0, 15).Except(new[] { 5, 9 }).ToArray());   // free behind the shooters at 0 and at 16 m
                foreach (ShapedMan m in near) if (m.Has >= 5) m.Shoots = false;
                near.RemoveAll(m => m.Has >= 10);
                near.Add(New(15, -4, 8, false, "new"));
                int[] n = Keep(places, near);
                Check(Only(near, n, "new", 9), "contract 5, keep 3: two places behind the shooters are free: he gets the nearest (" + Moves(near, n) + ")");
                near = Standing(places, Enumerable.Range(0, 15).Except(new[] { 7 }).ToArray());
                near.Add(New(8, -40, 0, true, "new"));
                n = Keep(places, near);
                Check(Only(near, n, "new", 7), "contract 5, keep 3 before 5: one place behind the shooters is free, one joins and others wait: whoever has no place yet has the first turn (" + Moves(near, n) + ")");
            }

            private static void MoreJoin()
            {
                foreach (int more in new[] { 1, 5, 9, 14 })
                {
                    List<ShapedPlace> places = Wall(8, 4, 12);
                    List<ShapedMan> men = Standing(places, Enumerable.Range(0, 15).ToArray());   // nine places to wait at are free
                    for (int i = 0; i < more; i++) men.Insert(i * 2, New(3 * i, -8, 0, i % 3 != 0, "new " + i));
                    int[] now = Keep(places, men);
                    bool fine = ShapedMade.Faulty(now, men.Count, places.Count) == null;
                    Check(fine && Enumerable.Range(0, men.Count).All(i => men[i].Has < 0 || now[i] == men[i].Has), "battle-shaped.own-place: " + more + " more men join fifteen: whoever has a place keeps it (" + Moves(men, now) + ")");
                    int got = fine ? Enumerable.Range(0, men.Count).Count(i => men[i].Has < 0 && now[i] >= 15) : -1;
                    Check(got == Math.Min(more, 9), "contract 5, keep 3: " + more + " more men join, nine places are free: " + Math.Min(more, 9) + " have one at the first look, for whoever had none doesn't count among the six (" + got + ")");
                }
                // a wall laid longer: the new shooting places go to those who wait and can shoot, whoever shoots already stays
                List<ShapedPlace> longer = Wall(8, 0, 4); List<ShapedMan> old = Standing(longer);
                for (int i = 0; i < 3; i++) longer.Add(S(40 + i * 4, 0, 8, 0.9));
                Rest r = Quiet(longer, old);
                Check(r.Quiet && r.Moved.Count == 3 && old.Take(8).All(m => m.Name == "at " + m.Has) && old.Count(m => m.Has >= 12) == 3, "battle-shaped.own-place: three more shooting places with a better view: three who wait come, and none of the eight shooters leaves his (" + string.Join(", ", r.Moved.Select(m => m.Name + " to " + m.Has)) + "; " + r + ")");
            }

            /// <summary>Foot soldiers may stand three deep behind the shooters, archers never deeper than one row while there is any other place.</summary>
            private static void ThreeDeep()
            {
                List<ShapedPlace> places = Enumerable.Range(0, 4).Select(i => S(i * 4, 0, 8, 0.6 - i * 0.05)).Concat(Enumerable.Range(0, 12).Select(i => S(i % 4 * 4, -1 - i / 4, 8, 0, 1 + i / 4))).Concat(Enumerable.Range(0, 4).Select(i => S(i * 4, -20, 0, 0, 4, true, 0))).ToList();
                foreach (int free in new[] { 9, 13 })
                {
                    // the place at 4 m in the second or third row falls free; right below it waits an archer, farther off a foot soldier
                    string row = free == 9 ? "second" : "third";
                    List<ShapedMan> men = Standing(places, Enumerable.Range(0, 16).Except(new[] { free }).Concat(new[] { 17, 19 }).ToArray());
                    foreach (ShapedMan m in men) m.Shoots = m.Has < 8 || m.Has == 17;
                    int[] now = Keep(places, men);
                    Check(Only(men, now, "at 19", free), "battle-shaped.foot-behind: a place in the " + row + " row behind the shooters falls free, an archer and a foot soldier wait: the foot soldier comes up, archers never stand deeper than one row (" + Moves(men, now) + ")");
                    men.RemoveAll(m => m.Has == 19);
                    now = Keep(places, men);
                    Check(Only(men, now), "battle-shaped.foot-behind: the same, and only an archer waits: he stays below (" + Moves(men, now) + ")");
                    men = Standing(places, Enumerable.Range(0, 16).Except(new[] { free }).ToArray());
                    foreach (ShapedMan m in men) m.Shoots = m.Has < 8;
                    men.Add(New(4, -5, 8, true, "an archer"));
                    now = Keep(places, men);
                    Check(At(men, now, "an archer") >= 16 && Moved(men, now) == 1, "battle-shaped.foot-behind: an archer joins, free are one place in the " + row + " row behind the shooters and some to wait at: he waits (" + Moves(men, now) + ")");
                    men[men.Count - 1].Shoots = false;
                    now = Keep(places, men);
                    Check(Only(men, now, "an archer", free), "battle-shaped.foot-behind: and one with nothing to shoot goes there (" + Moves(men, now).Replace("an archer", "he") + ")");
                    men = Standing(places, Enumerable.Range(0, 20).Except(new[] { free }).ToArray());
                    foreach (ShapedMan m in men) m.Shoots = m.Has < 8 || m.Has >= 16;
                    men.Add(New(4, -5, 8, true, "an archer"));
                    now = Keep(places, men);
                    Check(Only(men, now, "an archer", free), "battle-shaped.foot-behind: an archer joins and that place is the only one free: he gets it, for there is no other (" + Moves(men, now) + ")");
                }
            }

            /// <summary>No more than six leave a place they have in one look; two who change places count once; whoever had none doesn't count.</summary>
            private static void AtATimeOnly()
            {
                List<ShapedPlace> places = Wall(30, 0, 40);
                foreach (int fall in new[] { 5, 6, 7, 20 })
                {
                    List<ShapedMan> men = Standing(places); men.RemoveRange(4, fall);
                    int[] now = Keep(places, men);
                    int leave = ShapedMade.Faulty(now, men.Count, places.Count) == null ? Leave(men, now) : -1;
                    Check(leave == Math.Min(fall, AtATime), "battle-shaped.at-a-time: " + fall + " shooters fall at once, forty wait: " + Math.Min(fall, AtATime) + " come at the first look (" + leave + " leave their places)");
                    if (fall == 20 && leave > 0) Check(now.Where((w, i) => w != men[i].Has).OrderBy(w => w).SequenceEqual(Enumerable.Range(4, leave)), "contract 5, keep 1: and those to the free places with the best view (" + string.Join(" ", now.Where((w, i) => w != men[i].Has).OrderBy(w => w)) + ")");
                }
                // nobody has arrows left at the walls, forty below have
                List<ShapedMan> dry = Standing(places); foreach (ShapedMan m in dry.Take(30)) m.Shoots = false;
                int[] n = Keep(places, dry);
                bool fine = ShapedMade.Faulty(n, dry.Count, places.Count) == null;
                Check(fine && Leave(dry, n) == AtATime && Moved(dry, n) == 2 * AtATime, "battle-shaped.at-a-time: thirty shooters have nothing left, forty below have: six pairs change places at the first look, for two who change count once (" + (fine ? Leave(dry, n) + " counted, " + Moved(dry, n) + " men" : "no answer") + ")");
                // four free, four without arrows, and four free places behind the shooters: together no more than six
                places = Wall(20, 10, 30);
                dry = Standing(places); dry.RemoveAll(m => m.Has < 4 || m.Has >= 24 && m.Has < 28); foreach (ShapedMan m in dry) m.Shoots = m.Has >= 8;
                n = Keep(places, dry); fine = ShapedMade.Faulty(n, dry.Count, places.Count) == null;
                Check(fine && Leave(dry, n) <= AtATime && Leave(dry, n) > 0, "battle-shaped.at-a-time: four shooting places free, four men without arrows, four places free behind the shooters: all together no more than six at one look (" + (fine ? Leave(dry, n) + " counted, " + Moved(dry, n) + " men" : "no answer") + ")");
                // twenty join, twenty shooting places are free: whoever had none doesn't count
                places = Wall(20, 0, 0);
                dry = Enumerable.Range(0, 20).Select(i => New(i * 4, -10, 0, true, "new " + i)).ToList();
                n = Keep(places, dry);
                Check(ShapedMade.Faulty(n, 20, 20) == null && n.All(w => w >= 0), "battle-shaped.at-a-time: twenty archers without a place, twenty shooting places: all have one at the first look (" + n?.Count(w => w >= 0) + ")");
            }

            private static void WhileTheyWalk()
            {
                List<ShapedPlace> places = Wall(6, 0, 6);
                List<ShapedMan> men = Standing(places);
                men.RemoveAt(2);
                int[] now = Keep(places, men);
                if (!Only(men, now, "at 8", 2)) { Check(false, "battle-shaped.own-place: one falls, one comes (" + Moves(men, now) + ")"); return; }
                for (int i = 0; i < men.Count; i++) men[i].Has = now[i];
                // he has only just started; another one who waits is nearer by now
                men.First(m => m.Name == "at 9").At = new[] { 8.0, -2, 8 };
                now = Keep(places, men);
                Check(Only(men, now), "battle-shaped.own-place: he is on his way there, and by now another who waits is nearer: the place stays his (" + Moves(men, now) + ")");
                men.RemoveAll(m => m.Name == "at 8");
                now = Keep(places, men);
                Check(Only(men, now, "at 9", 2), "battle-shaped.own-place: he falls on his way: another one comes, and nobody else moves (" + Moves(men, now) + ")");
            }

            private static void ManyFall()
            {
                foreach (bool arrive in new[] { true, false })
                {
                    List<ShapedPlace> places = Wall(40, 20, 40);
                    List<ShapedMan> men = Standing(places);
                    men.RemoveRange(5, 30);
                    Rest r = Quiet(places, men, arrive);
                    string at = "thirty of forty shooters fall at once" + (arrive ? "" : ", and nobody has got anywhere yet when it is looked at again") + ": ";
                    Check(r.Quiet && men.Count(m => Shooting(places[m.Has])) == 40, "battle-shaped.own-place: " + at + "in the end all forty shooting places are taken again (" + (r.Quiet ? men.Count(m => Shooting(places[m.Has])) + "; " : "") + r + ")");
                    Check(r.Quiet && Enumerable.Range(0, 5).Concat(Enumerable.Range(35, 5)).All(i => men.Any(m => m.Name == "at " + i && m.Has == i)), "battle-shaped.own-place: " + at + "the ten who were left never move (" + r.Moved.Count(m => Shooting(places[int.Parse(m.Name.Substring(3))])) + " of them do)");
                    Check(r.Quiet && r.Most <= AtATime, "battle-shaped.at-a-time: " + at + "never more than six leave their places at one look (" + r.Most + ")");
                    int[] free = Enumerable.Range(0, 60).Except(men.Select(m => m.Has)).ToArray();
                    Check(r.Quiet && !(men.Any(m => places[m.Has].Waits) && free.Length > 0), "battle-shaped.too-many: " + at + "in the end nobody waits below while a place on the wall is free (" + men.Count(m => m.Has >= 0 && places[m.Has].Waits) + " wait, " + free.Length + " are free)");
                    Check(r.Quiet && r.Back == null, "contract 5, keep: " + at + "nobody goes back to a place he has left (" + (r.Back ?? "nobody does") + ")");
                }
            }

            // ---------- a line that runs over open ground and a wall ----------

            /// <summary>From left to right: open ground, so many files wide and ranks deep, a metre from man to man and 1.5 m from rank to rank; then a wall with stations 3 m apart, some places behind them; and places to wait at in the yard.</summary>
            private static List<ShapedPlace> Line(int files, int ranks, int stations, int behind, int wait, double wallAt = 100, double high = 8)
            {
                var all = new List<ShapedPlace>();
                for (int r = 0; r < ranks; r++) for (int f = 0; f < files; f++) all.Add(OnGround(f, -1.5 * r, r));
                for (int i = 0; i < stations; i++) all.Add(S(wallAt + i * 3, 0, high, 0.6 - i * 0.4 / stations));
                for (int i = 0; i < behind; i++) all.Add(S(wallAt + i * 3, -1, high, 0, 1));
                for (int i = 0; i < wait; i++) all.Add(S(40 + i % 10, -30 - i / 10, 0, 0, ranks + 1, true, 0));
                return all.OrderBy(p => p.Waits).ThenBy(p => p.Row).ThenBy(p => p.X).ToList();
            }
            private static ShapedPlace OnGround(double x, double y, int row) => S(x, y, 0, 0, row, floor: 0);
            /// <summary>The contract's mark of a place in a rank on open ground.</summary>
            private static bool Open(ShapedPlace p) => p.Station == -1 && p.Floor == 0 && !p.Waits;
            /// <summary>On the shooters' wall: floor 1 in these lines.</summary>
            private static bool OnWall(ShapedPlace p) => p.Floor == 1 && !p.Waits;
            /// <summary>In a rank without stations, on open ground or on a stretch of wall that has none: floor 2 in these lines.</summary>
            private static bool InRanks(ShapedPlace p) => p.Station == -1 && p.Floor != 1 && !p.Waits;
            /// <summary>The line goes on over a stretch of wall without a station, so many files wide and ranks deep.</summary>
            private static List<ShapedPlace> WithStretch(List<ShapedPlace> line, int files, int ranks, double at = 60, double high = 8) =>
                line.Concat(Enumerable.Range(0, files * ranks).Select(i => S(at + i % files, -1.2 * (i / files), high, 0, i / files, floor: 2))).OrderBy(p => p.Waits).ThenBy(p => p.Row).ThenBy(p => p.X).ToList();
            /// <summary>The number of the place on that stretch in this file and rank, both counted from 0.</summary>
            private static int W(List<ShapedPlace> places, int file, int rank) => places.FindIndex(p => p.Floor == 2 && p.Row == rank) + file;
            /// <summary>The number of the place on open ground in this file and rank, both counted from 0.</summary>
            private static int G(List<ShapedPlace> places, int file, int rank) => places.FindIndex(p => Open(p) && p.X == file && p.Row == rank);
            /// <summary>A man at every place but those to wait at, and so many who wait; only those at shooting places have something to shoot.</summary>
            private static List<ShapedMan> Manned(List<ShapedPlace> places, int waiting = 0)
            {
                List<ShapedMan> men = Standing(places, Enumerable.Range(0, places.Count(p => !p.Waits) + waiting).ToArray());
                foreach (ShapedMan m in men) m.Shoots = Shooting(places[m.Has]);
                return men;
            }
            private static void Fall(List<ShapedMan> men, params int[] at) => men.RemoveAll(m => at.Contains(m.Has));
            /// <summary>Everybody has gone where he was sent. False when the answer can't be used.</summary>
            private static bool Went(List<ShapedPlace> places, List<ShapedMan> men, int[] now)
            {
                if (ShapedMade.Faulty(now, men.Count, places.Count) != null) return false;
                for (int i = 0; i < men.Count; i++) { men[i].Has = now[i]; if (now[i] >= 0) men[i].At = Spot(places[now[i]]); }
                return true;
            }
            /// <summary>Free places in the ranks while somebody still stands in a rank behind them, each floor by itself.</summary>
            private static int Gaps(List<ShapedPlace> places, List<ShapedMan> men)
            {
                int all = 0;
                foreach (int floor in new[] { 0, 2 })
                {
                    int last = men.Where(m => m.Has >= 0 && InRanks(places[m.Has]) && places[m.Has].Floor == floor).Select(m => places[m.Has].Row).DefaultIfEmpty(-1).Max();
                    all += Enumerable.Range(0, places.Count).Except(men.Select(m => m.Has)).Count(p => InRanks(places[p]) && places[p].Floor == floor && places[p].Row < last);
                }
                return all;
            }

            /// <summary>Somebody steps into a gap in a rank, and one in a rank before it on the same floor, open since before this look, stays open: he could have gone there. Null when nobody does.</summary>
            private static string Skipped(List<ShapedPlace> places, List<ShapedMan> men, int[] now)
            {
                var taken = new HashSet<int>(men.Select(m => m.Has).Concat(now));
                for (int i = 0; i < men.Count; i++)
                {
                    int from = men[i].Has, to = now[i];
                    if (from < 0 || to < 0 || from == to || !InRanks(places[from]) || !InRanks(places[to]) || places[from].Floor != places[to].Floor || places[to].Row >= places[from].Row) continue;
                    int open = Enumerable.Range(0, places.Count).Where(p => !taken.Contains(p) && InRanks(places[p]) && places[p].Floor == places[to].Floor && places[p].Row < places[to].Row).DefaultIfEmpty(-1).First();
                    if (open >= 0) return men[i].Name + " steps into rank " + (places[to].Row + 1) + ", and a gap in rank " + (places[open].Row + 1) + " stays open";
                }
                return null;
            }

            /// <summary>One gap: the man behind steps up, and his place is filled in the same way at the next look, rank by rank.</summary>
            private static void GapCloses()
            {
                List<ShapedPlace> places = Line(8, 4, 4, 2, 0);
                foreach (int rank in new[] { 0, 1 })
                    foreach (int file in new[] { 0, 3, 7 })
                    {
                        List<ShapedMan> men = Manned(places); Fall(men, G(places, file, rank));
                        string at = "battle-shaped.gap-closes: a line over open ground, eight wide and four deep, and a wall; the man in file " + (file + 1) + " of the " + (rank == 0 ? "front" : "second rank") + " falls: ";
                        int[] now = Keep(places, men);
                        Check(Only(men, now, "at " + G(places, file, rank + 1), G(places, file, rank)), at + "the man behind him steps up, and at this look nobody else moves (" + Moves(men, now) + ")");
                        var seen = new List<string>(); bool right = true;
                        for (int r = rank; r < 3 && right; r++)
                        {
                            now = Keep(places, men); seen.Add(Moves(men, now));
                            right = Only(men, now, "at " + G(places, file, r + 1), G(places, file, r)) && Went(places, men, now);
                        }
                        if (right) { now = Keep(places, men); seen.Add(Moves(men, now)); right = Only(men, now); }
                        Check(right, at + "one more steps up at each look until the last rank, and then all is quiet (" + string.Join("; ", seen) + ")");
                    }
            }

            /// <summary>One man for many gaps: he goes into the foremost.</summary>
            private static void ForemostFirst()
            {
                List<ShapedPlace> places = Line(8, 3, 4, 2, 0);
                List<ShapedMan> men = Manned(places);
                Fall(men, Enumerable.Range(0, 8).SelectMany(f => new[] { G(places, f, 1), f == 4 ? G(places, 4, 0) : G(places, f, 2) }).ToArray());
                int[] now = Keep(places, men);
                Check(Only(men, now, "at " + G(places, 4, 2), G(places, 4, 0)), "contract 5, keep 4: a gap in the front, the second rank empty, one man left in the third: he goes into the front, not into the second rank (" + Moves(men, now) + ")");
                // the front and the man behind him fall in one file: the front is closed from the second rank, the second at the same look from the third
                men = Manned(places); Fall(men, G(places, 0, 0), G(places, 0, 1));
                now = Keep(places, men);
                Check(Only(men, now, "at " + G(places, 1, 1), G(places, 0, 0), "at " + G(places, 0, 2), G(places, 0, 1)), "contract 5, keep 4: the first two men of the outermost file fall: into the front comes the nearest behind it, from the file beside it in the second rank, and the third man of the file into the second (" + Moves(men, now) + ")");
                // twelve gaps, six in the front and six in the second rank under other files: at the first look only six may move
                places = Line(12, 4, 3, 0, 0);
                men = Manned(places); Fall(men, Enumerable.Range(0, 6).Select(f => G(places, f, 0)).Concat(Enumerable.Range(6, 6).Select(f => G(places, f, 1))).ToArray());
                now = Keep(places, men);
                Check(Only(men, now, Enumerable.Range(0, 6).SelectMany(f => new object[] { "at " + G(places, f, 1), G(places, f, 0) }).ToArray()), "contract 5, keep 4: six gaps in the front and six in the second rank, and six may move at one look: the six in the front are closed, those behind them wait for the next look (" + Moves(men, now) + ")");
            }

            /// <summary>Two men never change places for a gap or for the front.</summary>
            private static void NobodyChanges()
            {
                List<ShapedPlace> places = Line(8, 3, 4, 2, 2);
                List<ShapedMan> men = Manned(places, 2);
                foreach (int file in new[] { 2, 3, 6 }) men.First(m => m.Has == G(places, file, 0)).Shoots = true;
                int[] now = Keep(places, men);
                Check(Only(men, now), "contract 5, keep 4: three archers stand in the front on open ground, men with shields behind them, and there is no gap: two men never change places for it (" + Moves(men, now) + ")");
                // in the ranks behind simply the nearest comes, archer or not
                foreach (bool archer in new[] { true, false })
                {
                    men = Manned(places); Fall(men, G(places, 3, 1));
                    foreach (ShapedMan m in men) if (Open(places[m.Has]) && places[m.Has].Row == 2) m.Shoots = m.Has == G(places, 3, 2) == archer;
                    now = Keep(places, men);
                    Check(Only(men, now, "at " + G(places, 3, 2), G(places, 3, 1)), "contract 5, keep 4: a gap in the second rank, " + (archer ? "an archer right behind it and shields beside him" : "a shield right behind it and archers beside him") + ": there simply the nearest comes (" + Moves(men, now) + ")");
                }
            }

            /// <summary>A man with a shield closes a gap in the front, wherever he stands behind it; an archer only when no such man is there.</summary>
            private static void ShieldsClose()
            {
                List<ShapedPlace> places = Line(8, 3, 4, 2, 0);
                foreach (var (what, shield, comes) in new[]
                {
                    ("the man right behind it has a shield, all others behind are archers", (3, 1), (3, 1)), ("an archer stands right behind it, the only shield four files aside in the last rank", (7, 2), (7, 2)),
                    ("an archer stands right behind it, the only shield behind him", (3, 2), (3, 2)), ("only archers stand behind, and the only shields behind anybody are on the wall", (-1, -1), (3, 1))
                })
                {
                    List<ShapedMan> men = Manned(places); Fall(men, G(places, 3, 0));
                    foreach (ShapedMan m in men) if (Open(places[m.Has]) && places[m.Has].Row > 0) m.Shoots = m.Has != G(places, shield.Item1, shield.Item2);
                    int[] now = Keep(places, men);
                    Check(Only(men, now, "at " + G(places, comes.Item1, comes.Item2), G(places, 3, 0)), "battle-shaped.shields-in-front: a gap in the front of three ranks on open ground, " + what + ": " + (shield.Item1 < 0 ? "the nearest archer steps up" : "the shield closes it") + ", and nobody else moves (" + Moves(men, now) + ")");
                    Rest r = Quiet(places, men);
                    Check(r.Quiet && r.Back == null && Gaps(places, men) == 0, "battle-shaped.gap-closes: the same, " + what + ": in the end no gap is left before the last rank (" + Gaps(places, men) + " gaps; " + r + (r.Back == null ? "" : "; " + r.Back) + ")");
                }
                foreach (int shields in new[] { 1, 2 })
                {
                    // gaps in file 2 and 7; the shields stand in the last rank, archers right behind both gaps
                    List<ShapedMan> men = Manned(places); Fall(men, G(places, 1, 0), G(places, 6, 0));
                    foreach (ShapedMan m in men) if (Open(places[m.Has]) && places[m.Has].Row > 0) m.Shoots = m.Has != G(places, 4, 2) && (shields == 1 || m.Has != G(places, 3, 2));
                    int[] now = Keep(places, men);
                    int[] came = Moved(men, now) == 2 ? Enumerable.Range(0, men.Count).Where(i => now[i] != men[i].Has).ToArray() : new int[0];
                    bool closed = came.Length == 2 && came.Select(i => now[i]).OrderBy(i => i).SequenceEqual(new[] { G(places, 1, 0), G(places, 6, 0) });
                    // the archer who closes the other gap is the one right behind it
                    bool right = closed && came.Count(i => !men[i].Shoots) == shields && came.Where(i => men[i].Shoots).All(i => men[i].Has == G(places, (int)places[now[i]].X, 1));
                    Check(right, "battle-shaped.shields-in-front: two gaps in the front, archers right behind both and " + (shields == 1 ? "one shield in the last rank: he closes one, and the archer right behind it the other" : "two shields in the last rank: they close both") + " (" + Moves(men, now) + ")");
                }
            }

            /// <summary>Whoever joins gets a free place in a rank on the ground before he waits, at the same look.</summary>
            private static void WhoJoinsTheLine()
            {
                List<ShapedPlace> places = Line(8, 3, 4, 2, 5);
                foreach (bool archer in new[] { false, true })
                {
                    List<ShapedMan> men = Manned(places, 2); Fall(men, G(places, 5, 2));
                    foreach (ShapedMan m in men) if (places[m.Has].Waits) m.At = new[] { 60.0, -60, 0 };
                    men.Add(New(44, -31, 0, archer, "new"));   // right beside the free places to wait at
                    int[] now = Keep(places, men);
                    Check(Only(men, now, "new", G(places, 5, 2)), "battle-shaped.comes-behind: " + (archer ? "an archer" : "a man with a shield") + " joins, a place in the last rank on the ground and some to wait at are free: he goes into the rank, though he stands right beside the others (" + Moves(men, now) + ")");
                }
                // whoever has no place yet has his turn before the ranks close
                List<ShapedMan> gap = Manned(places); Fall(gap, G(places, 3, 0)); gap.Add(New(44, -31, 0, false, "new"));
                int[] to = Keep(places, gap);
                Check(Only(gap, to, "new", G(places, 3, 0)), "contract 5, keep 3 before 4: a man with a shield joins, and the only free place in a rank is a gap in the front: he gets it, and nobody has to step up (" + Moves(gap, to) + ")");
                // behind the shooters or in a rank on the ground: whichever is nearer
                places = Line(8, 3, 4, 4, 5, 10, 4);
                int second = places.FindIndex(p => Behind(p) && OnWall(p) && p.X == 10), rank = G(places, 0, 2);
                foreach (var (what, x, y, z, goes) in new[] { ("he stands on the wall, 2 m from the first", 12.0, -2.0, 4.0, second), ("he stands on the ground, 3 m from the second", 0.0, -6.0, 0.0, rank) })
                {
                    gap = Manned(places); Fall(gap, second, rank); gap.Add(New(x, y, z, false, "new"));
                    to = Keep(places, gap);
                    Check(Only(gap, to, "new", goes), "contract 5, keep 3: a man with a shield joins, a place behind the shooters and one in the last rank on the ground are free; " + what + ": he gets the nearest (" + Moves(gap, to) + ")");
                }
            }

            private static void LastRank()
            {
                List<ShapedPlace> places = Line(8, 4, 4, 2, 3);
                int gone = G(places, 3, 3), waits = places.Count - 3;
                List<ShapedMan> men = Manned(places); Fall(men, gone);
                int[] now = Keep(places, men);
                Check(Only(men, now), "battle-shaped.gap-closes: a man of the last rank falls and nobody waits: nobody moves (" + Moves(men, now) + ")");
                foreach (bool archer in new[] { false, true })
                {
                    men = Manned(places, 1); Fall(men, gone); men.First(m => m.Has == waits).Shoots = archer;
                    now = Keep(places, men);
                    Check(Only(men, now, "at " + waits, gone), "contract 5, keep 5: a man of the fourth rank on open ground falls, and " + (archer ? "an archer waits: he comes up too, for no shooters stand before that rank" : "a foot soldier waits: he comes up") + " (" + Moves(men, now) + ")");
                    // a gap in the front, and one waits: as long as somebody stands behind he keeps waiting; in the end the front is closed and nobody waits
                    men = Manned(places, 1); Fall(men, G(places, 3, 0)); men.First(m => m.Has == waits).Shoots = archer;
                    now = Keep(places, men);
                    Check(Only(men, now, "at " + G(places, 3, 1), G(places, 3, 0)), "contract 5, keep 4 and 5: a man of the front falls and " + (archer ? "an archer" : "a foot soldier") + " waits: the man behind steps up; the one who waits doesn't come yet, for men still stand behind the place that is free now (" + Moves(men, now) + ")");
                    Rest r = Quiet(places, men);
                    Check(r.Quiet && r.Back == null && men.All(m => m.Has >= 0 && !places[m.Has].Waits), "contract 5, keep 4 and 5: a man of the front falls and " + (archer ? "an archer" : "a foot soldier") + " waits: in the end every place of the line is taken and nobody waits (" + men.Count(m => m.Has >= 0 && places[m.Has].Waits) + " wait; " + r + ")");
                }
            }

            private static void NobodyBehind()
            {
                // one rank on the ground; the wall begins right beside it, and those behind its shooters are nearer than anybody else
                List<ShapedPlace> places = Line(8, 1, 4, 4, 3, 10, 4);
                int gone = G(places, 7, 0), waits = places.Count - 3;
                foreach (bool archers in new[] { false, true })
                {
                    List<ShapedMan> men = Manned(places); Fall(men, gone); if (archers) foreach (ShapedMan m in men) if (Behind(places[m.Has]) && OnWall(places[m.Has])) m.Shoots = true;
                    int[] now = Keep(places, men);
                    Check(Only(men, now), "battle-shaped.gap-closes: a gap in the front, nobody stands behind it on the ground and nobody waits: nobody moves, and none of the " + (archers ? "archers" : "foot soldiers") + " behind the shooters comes down from the wall for it (" + Moves(men, now) + ")");
                }
                List<ShapedMan> one = Manned(places, 1); Fall(one, gone);
                int[] up = Keep(places, one);
                Check(Only(one, up, "at " + waits, gone), "contract 5, keep 5: the same, and one waits: he comes, for the front is a rank too (" + Moves(one, up) + ")");
                // the only man of the second rank stands 11 m away, one behind the shooters on the wall 5 m
                places = Line(12, 2, 3, 3, 0, 13, 4);
                one = Manned(places); Fall(one, Enumerable.Range(1, 11).Select(f => G(places, f, 1)).Concat(new[] { G(places, 11, 0) }).ToArray());
                up = Keep(places, one);
                Check(Only(one, up, "at " + G(places, 0, 1), G(places, 11, 0)), "battle-shaped.gap-closes: the only man in a rank behind stands 11 m away, one on the wall is nearer: the one on the ground steps up (" + Moves(one, up) + ")");
            }

            private static void SeveralGaps()
            {
                List<ShapedPlace> places = Line(8, 4, 4, 2, 0);
                List<ShapedMan> men = Manned(places); Fall(men, G(places, 1, 0), G(places, 4, 0), G(places, 6, 0));
                int[] now = Keep(places, men);
                Check(Only(men, now, "at " + G(places, 1, 1), G(places, 1, 0), "at " + G(places, 4, 1), G(places, 4, 0), "at " + G(places, 6, 1), G(places, 6, 0)), "battle-shaped.gap-closes: three gaps in the front: into each steps the man behind it, all at the same look (" + Moves(men, now) + ")");
                Rest r = Quiet(places, men);
                Check(r.Quiet && Gaps(places, men) == 0 && r.Moved.Count == 9 && r.Back == null, "battle-shaped.gap-closes: three gaps in the front of four ranks: in the end the last rank has three men fewer, and nine have moved up by one (" + Gaps(places, men) + " gaps; " + r + (r.Back == null ? "" : "; " + r.Back) + ")");
                men = Manned(places); Fall(men, G(places, 3, 0), G(places, 3, 1));
                r = Quiet(places, men);
                Check(r.Quiet && Gaps(places, men) == 0 && r.Back == null, "battle-shaped.gap-closes: a man of the front and the one behind him fall: in the end no gap is left before the last rank (" + Gaps(places, men) + " gaps; " + r + (r.Back == null ? "" : "; " + r.Back) + ")");
                places = Line(12, 4, 3, 0, 0);
                men = Manned(places); Fall(men, Enumerable.Range(1, 9).Select(f => G(places, f, 0)).ToArray());
                now = Keep(places, men);
                int leave = ShapedMade.Faulty(now, men.Count, places.Count) == null ? Leave(men, now) : -1;
                Check(leave == AtATime, "battle-shaped.at-a-time: nine of twelve in the front fall: six step up at the first look (" + leave + ")");
                r = Quiet(places, men);
                Check(r.Quiet && r.Most <= AtATime && Gaps(places, men) == 0 && r.Back == null, "battle-shaped.gap-closes: and in the end no gap is left before the last rank, never more than six at one look (" + Gaps(places, men) + " gaps, at most " + r.Most + "; " + r + (r.Back == null ? "" : "; " + r.Back) + ")");
            }

            /// <summary>Who joins: an archer gets no place in the front while a man with nothing to shoot stands behind the line.</summary>
            private static void ArchersJoin()
            {
                const string rule = "battle-shaped.shields-in-front: ";
                List<ShapedPlace> places = Line(8, 3, 4, 0, 5);
                int front = G(places, 3, 0), behind = G(places, 3, 1), last = G(places, 6, 2);
                List<ShapedMan> men = Manned(places); Fall(men, front); men.Add(New(3, 3, 0, true, "new"));   // right before the gap
                int[] now = Keep(places, men);
                int at = At(men, now, "new");
                Check(at >= 0 && places[at].Waits && At(men, now, "at " + behind) == front && Moved(men, now) == 2, rule + "an archer joins, the only free place in a rank is a gap in the front, men with shields stand behind: he waits, and the man behind closes it (" + Moves(men, now) + ")");
                Rest r = Quiet(places, men); int has = men[men.Count - 1].Has;
                Check(r.Quiet && Gaps(places, men) == 0 && has >= 0 && InRanks(places[has]) && places[has].Row > 0, rule + "and in the end he stands in a rank behind, and no gap is left (at " + has + "; " + r + ")");
                men = Manned(places); Fall(men, front, last); men.Add(New(3, 3, 0, true, "new"));
                now = Keep(places, men);
                Check(Only(men, now, "new", last, "at " + behind, front), rule + "an archer joins, a gap in the front and a place in the last rank are free, men with shields stand behind: he gets the place in the last rank, though the front is nearer (" + Moves(men, now) + ")");
                // nobody behind who has nothing to shoot
                men = Manned(places); Fall(men, front); foreach (ShapedMan m in men) if (Open(places[m.Has]) && places[m.Has].Row > 0) m.Shoots = true;
                men.Add(New(3, 3, 0, true, "new"));
                now = Keep(places, men);
                Check(Only(men, now, "new", front), rule + "an archer joins, a gap in the front, and only archers stand behind: he gets it (" + Moves(men, now) + ")");
                places = Line(8, 1, 4, 0, 5); front = G(places, 3, 0);
                men = Manned(places); Fall(men, front); men.Add(New(3, 3, 0, true, "new"));
                now = Keep(places, men);
                Check(Only(men, now, "new", front), rule + "an archer joins, a gap in a line of one rank: he gets it (" + Moves(men, now) + ")");
            }

            /// <summary>Ranks on a stretch of wall without a station close like those on the ground, each on its own floor.</summary>
            private static void StretchOfWall()
            {
                const string rule = "battle-shaped.gap-closes: ";
                List<ShapedPlace> places = WithStretch(Line(6, 3, 4, 3, 2), 6, 3);
                foreach (int rank in new[] { 0, 1 })
                {
                    List<ShapedMan> men = Manned(places, 2); Fall(men, W(places, 2, rank));
                    int[] now = Keep(places, men);
                    Check(Only(men, now, "at " + W(places, 2, rank + 1), W(places, 2, rank)) || rank == 1 && Leave(men, now) == 2 && At(men, now, "at " + W(places, 2, 2)) == W(places, 2, 1), rule + "a gap in the " + (rank == 0 ? "front" : "second rank") + " of a stretch of wall without a station, two men wait: the man behind it on that floor closes it, and nobody comes for it from another (" + Moves(men, now) + ")");
                    Rest r = Quiet(places, men);
                    Check(r.Quiet && r.Back == null && Gaps(places, men) == 0 && men.Count(m => m.Has >= 0 && places[m.Has].Waits) == 1, rule + "and in the end no gap is left, and one of the two who waited has come up (" + Gaps(places, men) + " gaps, " + men.Count(m => m.Has >= 0 && places[m.Has].Waits) + " wait; " + r + ")");
                }
                // shields first into its front
                List<ShapedMan> few = Manned(places); Fall(few, W(places, 2, 0));
                foreach (ShapedMan m in few) if (places[m.Has].Floor == 2 && places[m.Has].Row > 0) m.Shoots = m.Has != W(places, 5, 2);
                int[] to = Keep(places, few);
                Check(Only(few, to, "at " + W(places, 5, 2), W(places, 2, 0)), rule + "a gap in the front there, an archer right behind it, the only shield of that floor three files aside in the last rank: the shield closes it (" + Moves(few, to) + ")");
                // the ground right beside it: its men are nearer, and don't come
                places = WithStretch(Line(6, 3, 4, 3, 2), 14, 3, 7, 4);
                few = Manned(places); Fall(few, Enumerable.Range(0, 14).Select(f => W(places, f, 1)).Concat(Enumerable.Range(0, 13).Select(f => W(places, f, 2))).Concat(new[] { W(places, 0, 0) }).ToArray());
                to = Keep(places, few);
                Check(Only(few, to, "at " + W(places, 13, 2), W(places, 0, 0)), rule + "the only man behind on that floor stands 13 m away, men on the ground stand 5 m from the gap: the one on that floor closes it (" + Moves(few, to) + ")");
                few = Manned(places); Fall(few, W(places, 0, 0)); foreach (ShapedMan m in few) if (places[m.Has].Floor == 2 && places[m.Has].Row > 0) m.Shoots = true;
                to = Keep(places, few);
                Check(Only(few, to, "at " + W(places, 0, 1), W(places, 0, 0)), rule + "only archers stand behind on that floor, the shields stand on the ground: the archer right behind closes the gap (" + Moves(few, to) + ")");
                // nobody behind on that floor
                places = WithStretch(Line(6, 3, 4, 3, 2), 6, 1, 7, 4);
                few = Manned(places); Fall(few, W(places, 0, 0));
                to = Keep(places, few);
                Check(Only(few, to), rule + "a stretch of one rank, men stand in ranks on the ground beside it, nobody waits: nobody moves (" + Moves(few, to) + ")");
                int waits = places.Count - 2;
                few = Manned(places, 1); Fall(few, W(places, 0, 0));
                to = Keep(places, few);
                Check(Only(few, to, "at " + waits, W(places, 0, 0)), rule + "the same, and one waits: he comes (" + Moves(few, to) + ")");
                // and the other way round
                places = WithStretch(Line(6, 1, 4, 3, 2), 6, 3, 7, 4);
                few = Manned(places); Fall(few, G(places, 5, 0));
                to = Keep(places, few);
                Check(Only(few, to), rule + "a gap in one rank on the ground, men stand three deep on the wall beside it, nobody waits: nobody moves (" + Moves(few, to) + ")");
            }

            /// <summary>One floor with shooters, and beside them a stretch without a station: a place belongs to the front it stands nearest to.</summary>
            private static void OneFloorForBoth()
            {
                // shooters at 100 to 109 m with a man behind each, then a stretch six wide and three deep from 113 m on, all of floor 1
                List<ShapedPlace> places = Line(6, 2, 4, 4, 0).Concat(Enumerable.Range(0, 18).Select(i => S(113 + i % 6, -1.2 * (i / 6), 8, 0, i / 6))).OrderBy(p => p.Row).ThenBy(p => p.X).ToList();
                int At1(double x, int row) => places.FindIndex(p => p.Floor == 1 && p.X == x && p.Row == row);
                List<ShapedMan> men = Manned(places); Fall(men, At1(115, 0));
                int[] now = Keep(places, men);
                Check(Only(men, now, "at " + At1(115, 1), At1(115, 0)), "battle-shaped.gap-closes: shooters and a stretch without a station on one floor, a gap in the front of the stretch: the man behind it steps up (" + Moves(men, now) + ")");
                men = Manned(places); Fall(men, Enumerable.Range(0, 6).Select(f => At1(113 + f, 1)).Concat(Enumerable.Range(0, 5).Select(f => At1(113 + f, 2))).Concat(new[] { At1(113, 0) }).ToArray());
                now = Keep(places, men);
                Check(Only(men, now, "at " + At1(118, 2), At1(113, 0)), "battle-shaped.gap-closes: the same, the only man behind stands 5.5 m away in the last rank, one behind the shooters 4 m: the one of the stretch steps up, the other stays with his shooters (" + Moves(men, now) + ")");
                men = Manned(places); Fall(men, At1(109, 1));
                now = Keep(places, men);
                Check(Only(men, now), "contract 5, keep 5: a place behind the shooters falls free there and nobody waits: nobody comes from the ranks of the stretch (" + Moves(men, now) + ")");
            }

            /// <summary>A wall nobody can shoot from: no station in the whole line.</summary>
            private static void NoStationAnywhere()
            {
                List<ShapedPlace> places = WithStretch(new List<ShapedPlace>(), 8, 3);
                List<ShapedMan> men = Manned(places); Fall(men, W(places, 3, 0));
                int[] now = Keep(places, men);
                Check(Only(men, now, "at " + W(places, 3, 1), W(places, 3, 0)), "battle-shaped.gap-closes: a line over a wall nobody can shoot from, a gap in the front: the man behind it steps up (" + Moves(men, now) + ")");
                Rest r = Quiet(places, men);
                Check(r.Quiet && r.Back == null && Gaps(places, men) == 0 && r.Moved.Count == 2, "battle-shaped.gap-closes: and his place is closed in the same way (" + Gaps(places, men) + " gaps; " + r + ")");
            }

            /// <summary>A newcomer for whom the line has no free place has none, and nobody makes room for him.</summary>
            private static void NoPlaceYet()
            {
                foreach (var (what, places) in new[] { ("a wall", Wall(5, 3, 2)), ("a line over open ground and a wall", Line(6, 2, 3, 2, 1)), ("a line over a wall nobody can shoot from", WithStretch(new List<ShapedPlace>(), 6, 2)) })
                    foreach (bool archer in new[] { true, false })
                    {
                        List<ShapedMan> men = Manned(places, places.Count(p => p.Waits));
                        men.Insert(2, New(places[0].X + 1, places[0].Y - 3, places[0].Z, archer, "new")); men.Add(New(300, 300, 0, archer, "one far away"));
                        var seen = new List<string>(); bool right = true;
                        for (int look = 0; look < 3 && right; look++) { int[] now = Keep(places, men); seen.Add(Moves(men, now)); right = Only(men, now); }
                        Check(right, "battle-shaped.no-place-yet: " + what + " with a man at every place, two " + (archer ? "archers" : "men with shields") + " join: they have none, and nobody makes room for them, look after look (" + string.Join("; ", seen) + ")");
                    }
            }

            /// <summary>Whoever has a place keeps it, also when somebody has to go past him.</summary>
            private static void PastTheOthers()
            {
                List<ShapedPlace> places = Wall(8, 0, 0);
                List<ShapedMan> men = Standing(places, Enumerable.Range(0, 7).ToArray()); men.Add(New(-6, 0, 8, true, "new"));
                int[] now = Keep(places, men);
                Check(Only(men, now, "new", 7), "battle-shaped.first-goes-farthest: an archer joins at one end of a walk, and only the shooting place at its other end is free: he goes past the seven, and each of them keeps his (" + Moves(men, now) + ")");
                places = Wall(8, 1, 0);
                men = Standing(places, 0, 1, 2, 3, 4, 5, 6, 8);
                now = Keep(places, men);
                Check(Only(men, now, "at 8", 7), "battle-shaped.first-goes-farthest: the last shooter of a walk falls, and the only man behind stands behind the first: he goes past the others, and each of them keeps his place (" + Moves(men, now) + ")");
            }

            /// <summary>A scatter's places are listed in no order.</summary>
            private static void AnyOrder()
            {
                var rnd = new Random(14); var wrong = new List<string>();
                for (int k = 0; k < 100; k++)
                {
                    int stations = rnd.Next(2, 30);
                    List<ShapedPlace> places = Enumerable.Range(0, stations).Select(i => S(i * 3, 0, 8, 0.05 + rnd.NextDouble() * 0.9)).Concat(Enumerable.Range(0, 5).Select(i => S(i * 3, -20, 0, 0, 4, true, 0))).OrderBy(p => rnd.Next()).ToList();
                    int[] shooting = Enumerable.Range(0, places.Count).Where(i => Shooting(places[i])).ToArray(), waits = Enumerable.Range(0, places.Count).Where(i => places[i].Waits).ToArray();
                    int free = shooting.OrderByDescending(i => places[i].View).ElementAt(rnd.Next(stations)), also = shooting.First(i => i != free), better = places[free].View > places[also].View ? free : also;
                    // two shooting places are free, and one man waits
                    List<ShapedMan> men = Standing(places, shooting.Where(i => i != free && i != also).Concat(new[] { waits[rnd.Next(5)] }).ToArray());
                    int[] now = Keep(places, men);
                    if (!Only(men, now, men[men.Count - 1].Name, better)) wrong.Add("scatter " + k + ", " + stations + " stations: " + Moves(men, now) + ", but the better of the two is " + better);
                }
                Check(wrong.Count == 0, "contract 5, keep 1: a hundred scatters by chance, their places listed in no order, two free and one man waits: he goes to the one with the better view, and nobody else moves (" + ShapedMade.Wrong(wrong) + ")");
            }

            // ---------- the ground of some places is gone ----------

            private static int[] KeepOn(ICollection<int> gone, IList<ShapedPlace> places, IList<ShapedMan> men) => ShapedMade.AskKeepOn(gone, places, men.Select(m => m.At).ToList(), men.Select(m => m.Shoots).ToList(), men.Select(m => m.Has).ToList());

            private static void GroundGone()
            {
                const string rule = "battle-shaped.ground-gone: ";
                // whoever has such a place gets another
                List<ShapedPlace> places = Wall(6, 0, 4); var gone = new HashSet<int> { 2 };
                List<ShapedMan> men = Standing(places, 0, 1, 2, 3, 4);
                int[] now = KeepOn(gone, places, men);
                Check(Only(men, now, "at 2", 5), rule + "the ground under a shooter is gone, another shooting place is free: he goes there, and nobody else moves (" + Moves(men, now) + ")");
                men = Standing(places, 0, 1, 2, 3, 4, 5);
                now = KeepOn(gone, places, men);
                Check(Moved(men, now) == 1 && At(men, now, "at 2") >= 6, rule + "the same and no other shooting place is free: he waits (" + Moves(men, now) + ")");
                men[4].Shoots = false;
                now = KeepOn(gone, places, men);
                Check(Moved(men, now) == 2 && At(men, now, "at 2") == 4 && At(men, now, "at 4") >= 6, rule + "the same, and one of the others has nothing left to shoot: he gets that man's place, and the other waits (" + Moves(men, now) + ")");
                places = Wall(6, 6, 4);
                men = Standing(places, Enumerable.Range(0, 12).Where(i => i != 9).ToArray());
                now = KeepOn(gone, places, men);
                Check(Only(men, now, "at 2", 9), rule + "the same, and a place behind the shooters is free: he goes there (" + Moves(men, now) + ")");
                places = Wall(6, 0, 0);
                men = Standing(places);
                now = KeepOn(gone, places, men);
                Check(Only(men, now, "at 2", -1), rule + "the same, and no place is free at all: he has none, and nobody makes room for him (" + Moves(men, now) + ")");
                // nobody is sent there
                places = Wall(6, 0, 4);
                men = Standing(places, 0, 1, 3, 4, 5, 6, 7, 8, 9);
                now = KeepOn(gone, places, men);
                Check(Only(men, now), rule + "a shooter fell and the wall under his place with him, four wait: nobody comes (" + Moves(men, now) + ")");
                men = Standing(places, 0, 1, 3, 5, 6, 7, 8, 9);
                now = KeepOn(gone, places, men);
                Check(Only(men, now, "at 9", 4), rule + "two shooting places are free, the ground of the better one is gone: one who waits comes to the other, and nobody to that (" + Moves(men, now) + ")");
                men = Standing(places, 0, 1, 3, 4, 5, 6, 7, 8, 9); men.Add(New(8, -2, 8, true, "new"));
                now = KeepOn(gone, places, men);
                Check(Only(men, now), rule + "an archer joins right beside it, and it is the only free place: he has none (" + Moves(men, now) + ")");
                places = Wall(4, 4, 3);
                men = Standing(places, 0, 1, 2, 3, 4, 6, 7, 8, 9, 10);
                now = KeepOn(new HashSet<int> { 5 }, places, men);
                Check(Only(men, now), rule + "a place behind the shooters is free and its ground gone, three wait: nobody comes up (" + Moves(men, now) + ")");
                places = Line(8, 3, 4, 2, 2);
                men = Manned(places, 2); Fall(men, G(places, 3, 0));
                now = KeepOn(new HashSet<int> { G(places, 3, 0) }, places, men);
                Check(Only(men, now), rule + "a gap in the front of a line over open ground and a wall, and the ground there is gone: nobody steps up into it (" + Moves(men, now) + ")");
                // one who has nothing left to shoot stands there: no archer changes places with him
                places = Wall(4, 0, 4);
                men = Standing(places, 0, 1, 2, 3, 4, 5); men[1].Shoots = false;
                now = KeepOn(new HashSet<int> { 1 }, places, men);
                Check(Moved(men, now) == 1 && At(men, now, "at 1") >= 6, rule + "the ground under a man at a shooting place is gone who has nothing left to shoot, two archers wait: he goes to wait, and neither of them comes (" + Moves(men, now) + ")");
            }

            private static void ManyGone()
            {
                const string rule = "battle-shaped.ground-gone: ";
                List<ShapedPlace> places = Wall(20, 10, 30);
                List<ShapedMan> men = Standing(places, Enumerable.Range(0, 35).ToArray());
                int[] now = KeepOn(new HashSet<int>(), places, men), same = Keep(places, men);
                Check(now != null && same != null && now.SequenceEqual(same), rule + "no ground is gone: the same as ever (" + Moves(men, now) + ")");
                now = KeepOn(new HashSet<int>(Enumerable.Range(0, places.Count)), places, men);
                Check(now != null && now.Length == 35 && now.All(w => w == -1), rule + "all ground is gone: nobody has a place (" + (now == null ? "no answer" : now.Count(w => w >= 0) + " have one") + ")");
                // half the shooters' ground and half of the row behind them, all at the same moment
                var gone = new HashSet<int>(Enumerable.Range(0, 10).Concat(Enumerable.Range(20, 5)));
                now = KeepOn(gone, places, men);
                string fault = ShapedMade.Faulty(now, 35, places.Count); int first = fault == null ? now.Count(gone.Contains) : -1;
                Gone r = Until(gone, places, men);
                Check(r.Wrong == null && men.All(m => m.Has >= 0 && !gone.Contains(m.Has)), rule + "ten of twenty shooters and five of the ten behind them lose the ground under them at once: in the end each has another place (" + (r.Wrong ?? men.Count(m => m.Has < 0) + " have none, " + men.Count(m => gone.Contains(m.Has)) + " still have the old one") + "; after the first look " + (fault ?? first + " still had it") + ")");
                Check(r.Wrong == null && r.Sent == null && Enumerable.Range(10, 10).All(i => men[i].Has == i), rule + "and nobody was ever sent to a place without ground, and the ten shooters who still have theirs stayed (" + (r.Sent ?? "nobody was; ") + string.Join(" ", Enumerable.Range(10, 10).Select(i => men[i].Has)) + ")");
            }

            /// <summary>What came of asking until nobody moved any more, while some ground is gone.</summary>
            private sealed class Gone
            {
                public string Wrong, Sent; public int Most; public readonly HashSet<ShapedMan> Moved = new HashSet<ShapedMan>();
            }
            private static Gone Until(ICollection<int> gone, IList<ShapedPlace> places, IList<ShapedMan> men)
            {
                var r = new Gone();
                for (int look = 0; look < 400; look++)
                {
                    int[] now = KeepOn(gone, places, men);
                    string fault = ShapedMade.Faulty(now, men.Count, places.Count);
                    if (fault != null) { r.Wrong = "look " + look + ": " + fault; return r; }
                    if (Moved(men, now) == 0) return r;
                    // whoever loses his place with the ground doesn't count among those who leave one
                    int[] sound = Enumerable.Range(0, men.Count).Where(i => !gone.Contains(men[i].Has)).ToArray();
                    r.Most = Math.Max(r.Most, Leave(sound.Select(i => men[i]).ToList(), sound.Select(i => now[i]).ToArray()));
                    for (int i = 0; i < men.Count; i++)
                    {
                        if (now[i] == men[i].Has) continue;
                        if (gone.Contains(now[i])) r.Sent = "look " + look + ": " + men[i].Name + " is sent to " + now[i] + ", where the ground is gone; ";
                        r.Moved.Add(men[i]); men[i].Has = now[i];
                        if (now[i] >= 0) men[i].At = Spot(places[now[i]]);
                    }
                }
                r.Wrong = "no rest in 400 looks";
                return r;
            }

            private static void GoneByChance()
            {
                var rnd = new Random(15);
                List<string> same = new List<string>(), quiet = new List<string>(), sent = new List<string>(), still = new List<string>(), none = new List<string>(), stay = new List<string>(), six = new List<string>();
                int lost = 0;
                for (int k = 0; k < 300; k++)
                {
                    int stations = rnd.Next(1, 15);
                    List<ShapedPlace> places = rnd.Next(2) == 0 ? Castle(rnd) : Line(rnd.Next(1, 15), rnd.Next(1, 4), stations, rnd.Next(0, stations + 1), rnd.Next(0, 12));
                    List<ShapedMan> men = Standing(places, Enumerable.Range(0, places.Count).OrderBy(i => Shooting(places[i]) ? 0 : places[i].Waits ? 2 : 1).ThenBy(i => i).Take(rnd.Next(1, places.Count + 1)).ToArray());
                    foreach (ShapedMan m in men) m.Shoots = Shooting(places[m.Has]) || rnd.Next(4) == 0;
                    var gone = new HashSet<int>();
                    for (int step = 0; step < 8 && men.Count > 0; step++)
                    {
                        string at = (places.Any(Open) ? "line " : "castle ") + k + ", " + men.Count + " men, " + places.Count + " places, step " + step + ", " + gone.Count + " without ground: ";
                        if (step < 2 && rnd.Next(2) == 0) men.RemoveAt(rnd.Next(men.Count));
                        if (gone.Count == 0)
                        {
                            int[] a = Keep(places, men), b = KeepOn(gone, places, men);
                            if (a == null || b == null || !a.SequenceEqual(b)) same.Add(at + Moves(men, a) + " / " + Moves(men, b));
                        }
                        else if (rnd.Next(3) == 0 && men.Count > 1) men.RemoveAt(rnd.Next(men.Count));
                        else if (rnd.Next(3) == 0) men.Add(New(rnd.NextDouble() * 60, -30, 0, rnd.Next(2) == 0, "new"));
                        if (step > 0) for (int i = rnd.Next(5) == 0 ? places.Count / 3 : rnd.Next(0, 3); i > 0; i--) gone.Add(rnd.Next(places.Count));
                        lost += men.Count(m => gone.Contains(m.Has));
                        var before = men.ToDictionary(m => m, m => m.Has);
                        Gone r = Until(gone, places, men);
                        if (r.Wrong != null) { quiet.Add(at + r.Wrong); break; }
                        if (r.Sent != null) sent.Add(at + r.Sent);
                        if (men.Any(m => gone.Contains(m.Has))) still.Add(at + men.Count(m => gone.Contains(m.Has)) + " still have such a place");
                        int free = Enumerable.Range(0, places.Count).Except(gone).Except(men.Select(m => m.Has)).Count();
                        if (free > 0 && men.Any(m => m.Has < 0)) none.Add(at + men.Count(m => m.Has < 0) + " have none, " + free + " are free and have their ground");
                        int left = r.Moved.Count(m => m.Shoots && before[m] >= 0 && Shooting(places[before[m]]) && !gone.Contains(before[m]));
                        if (left > 0) stay.Add(at + left + " shooters whose ground is there leave it");
                        if (r.Most > AtATime) six.Add(at + r.Most + " leave places that still have their ground, at one look");
                    }
                }
                Check(same.Count == 0, "battle-shaped.ground-gone: three hundred castles and lines by chance: as long as no ground is gone it is the same as ever (" + ShapedMade.Wrong(same) + ")");
                Check(quiet.Count == 0 && lost > 200, "battle-shaped.ground-gone: then more and more of it goes, " + lost + " times under a man: no place for two, and it always comes to rest (" + ShapedMade.Wrong(quiet) + ")");
                Check(sent.Count == 0, "battle-shaped.ground-gone: and nobody is ever sent where the ground is gone (" + ShapedMade.Wrong(sent) + ")");
                Check(still.Count == 0, "battle-shaped.ground-gone: and nobody keeps such a place (" + ShapedMade.Wrong(still) + ")");
                Check(none.Count == 0, "battle-shaped.ground-gone: and whoever had one gets another while one is free that has its ground (" + ShapedMade.Wrong(none) + ")");
                Check(stay.Count == 0, "battle-shaped.own-place: and whoever shoots from a place that still has its ground stays (" + ShapedMade.Wrong(stay) + ")");
                Check(six.Count == 0, "battle-shaped.at-a-time: and never more than six leave places that still have their ground, at one look (" + ShapedMade.Wrong(six) + ")");
            }

            /// <summary>The ground's men don't fill the wall's second row, and the wall's men don't fill the ground; but an archer goes to a free shooting place from anywhere.</summary>
            private static void WallAndGround()
            {
                List<ShapedPlace> places = Line(8, 3, 4, 4, 0, 10, 4);
                int second = places.FindIndex(p => Behind(p) && OnWall(p) && p.X == 10), station = places.FindIndex(p => Shooting(p) && p.X == 13);
                List<ShapedMan> men = Manned(places); Fall(men, second);
                int[] now = Keep(places, men);
                Check(Only(men, now), "contract 5, keep 5: a place behind the shooters on the wall falls free and nobody waits: whoever stands on the ground keeps his place (" + Moves(men, now) + ")");
                men = Manned(places); Fall(men, station);
                ShapedMan archer = men.First(m => m.Has == G(places, 5, 1)); archer.Shoots = true;
                Rest r = Quiet(places, men);
                Check(r.Quiet && archer.Has == station && Gaps(places, men) == 0 && r.Moved.Count == 2, "contract 5, keep 1 and 4: a shooter falls, and the only other archer stands in the second rank on the ground: he goes up, and the man behind him takes his place (" + string.Join(", ", r.Moved.Select(m => m.Name + " to " + m.Has)) + "; " + r + ")");
            }

            /// <summary>Something to do for each step at once: together no more than six leave their places.</summary>
            private static void AllTogether()
            {
                List<ShapedPlace> places = Line(10, 3, 6, 4, 10);
                int[] stations = Enumerable.Range(0, places.Count).Where(i => Shooting(places[i])).ToArray(), second = Enumerable.Range(0, places.Count).Where(i => Behind(places[i]) && OnWall(places[i])).ToArray();
                List<ShapedMan> men = Manned(places, 10);
                foreach (ShapedMan m in men) if (places[m.Has].Waits) m.Shoots = m.Has % 2 == 0;
                foreach (ShapedMan m in men) if (m.Has == stations[2] || m.Has == stations[3]) m.Shoots = false;
                Fall(men, stations[0], stations[1], second[2], second[3], G(places, 2, 0), G(places, 5, 0), G(places, 8, 0));
                int[] now = Keep(places, men);
                int leave = ShapedMade.Faulty(now, men.Count, places.Count) == null ? Leave(men, now) : -1;
                Check(leave > 0 && leave <= AtATime, "battle-shaped.at-a-time: two shooting places free, two men without arrows, three gaps in the front on the ground, two places free behind the shooters, ten who wait: all together no more than six at one look (" + leave + "; " + Moves(men, now) + ")");
                Rest r = Quiet(places, men);
                Check(r.Quiet && r.Most <= AtATime && r.Back == null && Gaps(places, men) == 0 && men.Where(m => m.Has >= 0 && Shooting(places[m.Has])).Count(m => m.Shoots) == 6 && Enumerable.Range(0, places.Count).Except(men.Select(m => m.Has)).All(p => places[p].Waits), "contract 5, keep: and it comes to rest with six archers at the six shooting places and nothing free but places to wait at (" + Gaps(places, men) + " gaps; " + r + (r.Back == null ? "" : "; " + r.Back) + ")");
            }

            // ---------- by chance ----------

            /// <summary>One to three walks of their own, mostly at different heights, each with stations and some places behind them, up to three deep, and a yard where the others wait. Row by row, and from left to right.</summary>
            internal static List<ShapedPlace> Castle(Random rnd)
            {
                var all = new List<ShapedPlace>();
                int walks = rnd.Next(1, 4); bool level = rnd.Next(3) == 0;   // now and then all of the same height
                for (int w = 0; w < walks; w++)
                {
                    int stations = rnd.Next(1, 25), behind = rnd.Next(0, stations + 1), deep = rnd.Next(1, 4); double z = level ? 8 : 6 + w * 4, y = w * 12, x = rnd.Next(0, 40);
                    for (int i = 0; i < stations; i++) { x += 1 + rnd.Next(0, 4); all.Add(S(x, y, z, 0.05 + rnd.NextDouble() * 0.9, floor: w + 1)); if (i < behind) all.Add(S(x, y - 1, z, 0, 1, floor: w + 1)); for (int d = 2; d <= deep; d++) if (i < behind / d) all.Add(S(x, y - d, z, 0, d, floor: w + 1)); }
                }
                for (int i = rnd.Next(0, 40); i > 0; i--) all.Add(S(10 + i % 8, -25 - i / 8, 0, 0, 4, true, 0));
                return all.OrderBy(p => p.Row).ThenBy(p => p.Floor).ThenBy(p => p.X).ToList();
            }

            /// <summary>Castles and crowds by chance. In each one man after the other falls, runs out of arrows or joins, or many fall, and after each I look how many had to move and who.</summary>
            private static void ByChance()
            {
                var rnd = new Random(11);
                List<string> begin = new List<string>(), quiet = new List<string>(), back = new List<string>(), six = new List<string>(), few = new List<string>(), stay = new List<string>(), taken = new List<string>(), waits = new List<string>(), empty = new List<string>(), sunk = new List<string>(), none = new List<string>(), up = new List<string>(), foot = new List<string>();
                int falls = 0, many = 0, dry = 0, joins = 0, most = 0, elsewhere = 0, looks = 0;
                for (int k = 0; k < 400; k++)
                {
                    List<ShapedPlace> places = Castle(rnd);
                    int nm = rnd.Next(1, places.Count + 6); bool arrive = rnd.Next(2) == 0;
                    var men = Enumerable.Range(0, nm).Select(i => New(rnd.NextDouble() * 80, -15 - rnd.NextDouble() * 30, 0, rnd.Next(6) > 0, "man " + i)).ToList();
                    int[] who = ShapedMade.AskWho(places, men.Select(m => m.At).ToList(), men.Select(m => m.Shoots).ToList());
                    string at = "castle " + k + ", " + nm + " men: ", fault = ShapedMade.Faulty(who, nm, places.Count);
                    if (fault != null) { begin.Add(at + fault); continue; }
                    for (int i = 0; i < nm; i++) men[i].Has = who[i];
                    int[] first = Keep(places, men);
                    if (Moved(men, first) != 0) begin.Add(at + Moves(men, first));
                    if (arrive) for (int i = 0; i < nm; i++) if (who[i] >= 0) men[i].At = Spot(places[who[i]]);
                    Rest r = Quiet(places, men, arrive);
                    if (!r.Quiet) { quiet.Add(at + "at first, " + r.Wrong); continue; }
                    for (int step = 0; step < 14 && men.Count > 0; step++)
                    {
                        Dictionary<ShapedMan, int> before = men.ToDictionary(m => m, m => m.Has);
                        bool ShootsThere(ShapedMan m) => m.Shoots && before.TryGetValue(m, out int b) && b >= 0 && Shooting(places[b]);
                        int what = rnd.Next(8); string now = at + "step " + step + ", ";
                        ShapedMan gone = null, without = null; ShapedMan[] could = null; bool matters = false;
                        if (what < 4) { gone = men[rnd.Next(men.Count)]; falls++; men.Remove(gone); now += "one " + (gone.Has < 0 ? "without a place" : Shooting(places[gone.Has]) ? "at a shooting place" : places[gone.Has].Waits ? "who waits" : "behind the shooters") + " falls: "; }
                        else if (what == 4) { many++; int n = rnd.Next(2, men.Count / 2 + 3); for (int i = 0; i < n && men.Count > 0; i++) men.RemoveAt(rnd.Next(men.Count)); now += n + " fall: "; }
                        else if (what < 7) { without = men[rnd.Next(men.Count)]; dry++; matters = ShootsThere(without); without.Shoots = false; now += "one " + (matters ? "at a shooting place" : "farther back") + " has nothing left to shoot: "; }
                        else { int more = rnd.Next(1, 9); joins++; for (int i = 0; i < more; i++) men.Add(New(rnd.NextDouble() * 80, -20 - rnd.NextDouble() * 20, 0, rnd.Next(5) > 0, "new")); now += more + " join: "; }
                        could = men.Where(m => m.Shoots && !(m.Has >= 0 && Shooting(places[m.Has]))).ToArray();
                        r = Quiet(places, men, arrive);
                        if (!r.Quiet) { quiet.Add(now + r.Wrong); break; }
                        looks += r.Looks;
                        if (r.Back != null) back.Add(now + r.Back);
                        if (r.Most > AtATime) six.Add(now + r.Most + " leave their places at one look");
                        if (r.Moved.Any(ShootsThere)) stay.Add(now + r.Moved.Count(ShootsThere) + " who shoot from their places move");
                        if (gone != null || without != null) { if (r.Moved.Count > 2) few.Add(now + r.Moved.Count + " move"); if (gone != null) most = Math.Max(most, r.Moved.Count); }
                        if (gone != null && gone.Has >= 0 && Shooting(places[gone.Has]) && could.Length > 0)
                        {
                            ShapedMan follows = men.FirstOrDefault(m => m.Has == gone.Has); int floor = places[gone.Has].Floor;
                            if (follows == null || !follows.Shoots) taken.Add(now + could.Length + " could come, " + (follows == null ? "nobody does" : "one with nothing to shoot does"));
                            else if (before[follows] >= 0 && Behind(places[before[follows]]) && places[before[follows]].Floor != floor)
                            {
                                elsewhere++;
                                int others = could.Count(m => before[m] < 0 || places[before[m]].Waits || places[before[m]].Floor == floor);
                                if (others > 0) waits.Add(now + "one comes from behind the shooters of another walk, though " + others + " others could");
                            }
                        }
                        if (matters && could.Length > 0 && without.Has >= 0 && Shooting(places[without.Has]) && men.Any(m => m.Shoots && !(m.Has >= 0 && Shooting(places[m.Has])))) empty.Add(now + "he stays, though " + could.Length + " farther back have");
                        if (matters && could.Length == 0 && r.Moved.Count > 0) empty.Add(now + "nobody farther back has, and " + r.Moved.Count + " move");
                        ShapedPlace[] free = Enumerable.Range(0, places.Count).Except(men.Select(m => m.Has)).Select(i => places[i]).ToArray();
                        if (men.Any(m => m.Has < 0) && free.Length > 0) none.Add(now + men.Count(m => m.Has < 0) + " have none, " + free.Length + " are free");
                        if (men.Any(m => m.Has >= 0 && places[m.Has].Waits && (free.Any(p => Behind(p) && (!m.Shoots || !ShapedMade.Deep(p))) || m.Shoots && free.Any(Shooting)))) up.Add(now + "somebody waits below, " + free.Count(p => !p.Waits) + " places on the walls are free");
                        ShapedMan[] low = r.Moved.Where(m => m.Shoots && m.Has >= 0 && ShapedMade.Deep(places[m.Has])).ToArray();
                        if (low.Length > 0 && free.Any(p => !ShapedMade.Deep(p))) sunk.Add(now + low.Length + " archers got places in the second or third row, " + free.Count(p => !ShapedMade.Deep(p)) + " others are free");
                        ShapedMan[] needless = r.Moved.Where(m => !m.Shoots && m.Has >= 0 && Shooting(places[m.Has])).ToArray();
                        if (needless.Length > 0 && free.Any(p => !Shooting(p))) foot.Add(now + needless.Length + " with nothing to shoot got shooting places, " + free.Count(p => !Shooting(p)) + " others are free");
                    }
                }
                string seen = falls + " fell alone, " + many + " times many, " + dry + " ran out of arrows, " + joins + " times others joined";
                Check(begin.Count == 0, "battle-shaped.own-place: four hundred castles by chance: with the places that who goes where gave them nobody has to change at the first look (" + ShapedMade.Wrong(begin) + ")");
                Check(quiet.Count == 0, "contract 5, keep: " + seen + ": at every look each place is one man's at most, and it always comes to rest; " + looks + " looks with something to do (" + ShapedMade.Wrong(quiet) + ")");
                Check(back.Count == 0, "contract 5, keep: and nobody goes back to a place he has just left (" + ShapedMade.Wrong(back) + ")");
                Check(six.Count == 0, "battle-shaped.at-a-time: and never more than six leave their places at one look (" + ShapedMade.Wrong(six) + ")");
                Check(few.Count == 0, "battle-shaped.own-place: when one falls or has nothing left to shoot, no more than two move: whoever comes, and one who comes up to where he stood or goes back for him (" + ShapedMade.Wrong(few) + "; at most " + most + " when one fell)");
                Check(stay.Count == 0, "battle-shaped.own-place: whoever shoots from his place never moves, whoever falls or joins (" + ShapedMade.Wrong(stay) + ")");
                Check(taken.Count == 0, "contract 5, keep 1: a shooting place that falls free is taken by one who can shoot, while there is one without such a place (" + ShapedMade.Wrong(taken) + ")");
                Check(waits.Count == 0 && elsewhere > 0, "battle-shaped.who-waits-comes: nobody from behind the shooters of another walk comes while somebody else could; " + elsewhere + " times one came from there (" + ShapedMade.Wrong(waits) + ")");
                Check(empty.Count == 0, "battle-shaped.no-arrows: whoever has nothing left to shoot makes room for one who has (" + ShapedMade.Wrong(empty) + ")");
                Check(none.Count == 0, "battle-shaped.no-room: nobody is left without a place while there is a free one (" + ShapedMade.Wrong(none) + ")");
                Check(up.Count == 0, "battle-shaped.too-many: nobody waits below while a place on a wall is free that he may take (" + ShapedMade.Wrong(up) + ")");
                Check(sunk.Count == 0, "battle-shaped.foot-behind: no archer is given a place in the second or third row while any other is free, one to wait at too (" + ShapedMade.Wrong(sunk) + ")");
                Check(foot.Count == 0, "battle-shaped.comes-behind: nobody with nothing to shoot is given a shooting place while anything else is free (" + ShapedMade.Wrong(foot) + ")");
            }

            /// <summary>Lines over open ground and a wall by chance, whose men fall, run out of arrows or join.</summary>
            private static void LinesByChance() { Lines(false); Lines(true); }
            /// <summary>stretch: the line also runs over a stretch of wall without a station; then its checks say so.</summary>
            private static void Lines(bool stretch)
            {
                var rnd = new Random(13); string tag = stretch ? ", with a stretch of wall without a station: " : ": ";
                List<string> begin = new List<string>(), quiet = new List<string>(), back = new List<string>(), six = new List<string>(), few = new List<string>(), gaps = new List<string>(), led = new List<string>(), skipped = new List<string>(), young = new List<string>(), below = new List<string>(), down = new List<string>(), none = new List<string>();
                int falls = 0, closed = 0;
                for (int k = 0; k < 300; k++)
                {
                    int files = rnd.Next(1, 20), ranks = rnd.Next(1, 5), stations = rnd.Next(1, 15); bool near = rnd.Next(2) == 0, arrive = rnd.Next(2) == 0;
                    List<ShapedPlace> places = Line(files, ranks, stations, rnd.Next(0, stations + 1), rnd.Next(0, 15), near ? files + 2 : 100, near ? 4 : 8);
                    if (stretch) { int more = rnd.Next(1, 5); places = WithStretch(places, rnd.Next(1, 12), more, near ? -20 : 200, near ? 4 : 8); ranks = Math.Max(ranks, more); }
                    // shooting places first, then the ranks one after the other, then behind the shooters; the rest wait
                    int nm = rnd.Next(1, places.Count + 1);
                    List<ShapedMan> men = Standing(places, Enumerable.Range(0, places.Count).OrderBy(i => Shooting(places[i]) ? 0 : InRanks(places[i]) ? 1 : places[i].Waits ? 3 : 2).ThenBy(i => i).Take(nm).ToArray());
                    foreach (ShapedMan m in men) m.Shoots = Shooting(places[m.Has]) || rnd.Next(5) == 0;
                    string at = "line " + k + ", " + files + " x " + ranks + " on the ground, " + stations + " stations, " + nm + " men: ";
                    int[] first = Keep(places, men);
                    if (Moved(men, first) != 0) begin.Add(at + Moves(men, first));
                    Rest r = Quiet(places, men, arrive);
                    if (!r.Quiet) { quiet.Add(at + "at first, " + r.Wrong); continue; }
                    for (int step = 0; step < 12 && men.Count > 0; step++)
                    {
                        Dictionary<ShapedMan, int> before = men.ToDictionary(m => m, m => m.Has);
                        int what = rnd.Next(8); string now = at + "step " + step + ", "; bool one = false;
                        if (what < 5) { ShapedMan gone = men[rnd.Next(men.Count)]; men.Remove(gone); falls++; one = true; now += "one " + (gone.Has < 0 ? "without a place" : InRanks(places[gone.Has]) ? "in rank " + (places[gone.Has].Row + 1) + (Open(places[gone.Has]) ? " on the ground" : " on the stretch") : places[gone.Has].Waits ? "who waits" : "on the wall") + " falls: "; if (Gaps(places, men) > 0) closed++; }
                        else if (what == 5) { int n = rnd.Next(2, men.Count / 3 + 3); for (int i = 0; i < n && men.Count > 0; i++) men.RemoveAt(rnd.Next(men.Count)); now += n + " fall: "; }
                        else if (what == 6) { men[rnd.Next(men.Count)].Shoots = false; now += "one has nothing left to shoot: "; }
                        else { int n = rnd.Next(1, 6); for (int i = 0; i < n; i++) men.Add(New(rnd.NextDouble() * 60, -25 - rnd.NextDouble() * 20, 0, rnd.Next(3) == 0, "new")); now += n + " join: "; }
                        r = Quiet(places, men, arrive, watch: next => Skipped(places, men, next));
                        if (!r.Quiet) { quiet.Add(now + r.Wrong); break; }
                        if (r.Back != null) back.Add(now + r.Back);
                        if (r.Seen != null) skipped.Add(now + r.Seen);
                        if (r.Most > AtATime) six.Add(now + r.Most + " leave their places at one look");
                        // an archer who goes up to the wall, one from each rank behind him, one who waits, and one who had no place and waits now
                        int may = ranks + 1 + (before.Values.Any(h => h < 0) ? 1 : 0);
                        if (one && r.Moved.Count > may) few.Add(now + r.Moved.Count + " move, and there are " + ranks + " ranks");
                        if (Gaps(places, men) > 0) gaps.Add(now + Gaps(places, men) + " gaps before the last rank");
                        // stood and stands in the ranks of one floor, and wasn't in its front before
                        bool Stood(ShapedMan m) => before.TryGetValue(m, out int b) && b >= 0 && InRanks(places[b]) && places[b].Row > 0 && m.Has >= 0 && InRanks(places[m.Has]) && places[m.Has].Floor == places[b].Floor;
                        bool ShieldBehind(ShapedMan m) => men.Any(o => !o.Shoots && Stood(o) && places[o.Has].Row > 0 && places[o.Has].Floor == places[m.Has].Floor);
                        ShapedMan[] archers = r.Moved.Where(m => m.Shoots && m.Has >= 0 && InRanks(places[m.Has]) && places[m.Has].Row == 0 && ShieldBehind(m)).ToArray();
                        if (archers.Any(Stood)) led.Add(now + archers.Count(Stood) + " archers step into the front, and men with shields stand behind");
                        int joined = archers.Count(m => !before.TryGetValue(m, out int b) || b < 0);
                        if (joined > 0) young.Add(now + joined + " archers who had no place get one in the front, and men with shields stand behind");
                        int free = Enumerable.Range(0, places.Count).Except(men.Select(m => m.Has)).Count(p => !places[p].Waits && !Shooting(places[p]));
                        if (free > 0 && men.Any(m => m.Has >= 0 && places[m.Has].Waits)) below.Add(now + "somebody waits, " + free + " places in the ranks or behind the shooters are free");
                        if (men.Any(m => m.Has < 0) && men.Count(m => m.Has >= 0) < places.Count) none.Add(now + men.Count(m => m.Has < 0) + " have none");
                        // whoever shoots, or stands behind the shooters, never goes into the ranks; whoever has nothing left to shoot may, for he changes places
                        int came = r.Moved.Count(m => before.TryGetValue(m, out int b) && b >= 0 && OnWall(places[b]) && (m.Shoots || Behind(places[b])) && m.Has >= 0 && InRanks(places[m.Has]));
                        int went = r.Moved.Count(m => before.TryGetValue(m, out int b) && b >= 0 && InRanks(places[b]) && m.Has >= 0 && !places[m.Has].Waits && !Shooting(places[m.Has]) && places[m.Has].Floor != places[b].Floor);
                        if (came + went > 0) down.Add(now + came + " come down from behind the shooters or from among them, " + went + " go from the ranks of one floor to another");
                    }
                }
                Check(begin.Count == 0, "battle-shaped.own-place" + tag + "three hundred lines over open ground and a wall by chance, every rank full but the last: nobody has to change at the first look (" + ShapedMade.Wrong(begin) + ")");
                Check(quiet.Count == 0, "battle-shaped.gap-closes" + tag + falls + " times one fell, " + closed + " times that left a gap with men behind it: it always comes to rest (" + ShapedMade.Wrong(quiet) + ")");
                Check(gaps.Count == 0 && closed > 100, "battle-shaped.gap-closes" + tag + "and then no gap is left before the last rank (" + ShapedMade.Wrong(gaps) + ")");
                Check(skipped.Count == 0, "battle-shaped.gap-closes" + tag + "the foremost gap closes first: at no look anybody steps into a rank while a gap in a rank before it stays open (" + ShapedMade.Wrong(skipped) + ")");
                Check(young.Count == 0, "battle-shaped.shields-in-front: " + (stretch ? "with a stretch of wall without a station, " : "") + "no archer who had no place gets one in the front while a man with a shield stands in a rank behind (" + ShapedMade.Wrong(young) + ")");
                Check(led.Count == 0, "battle-shaped.shields-in-front" + tag + "and no archer steps into the front while a man with a shield stands in a rank behind (" + ShapedMade.Wrong(led) + ")");
                Check(back.Count == 0, "contract 5, keep" + tag + "and nobody goes back to a place he has just left (" + ShapedMade.Wrong(back) + ")");
                Check(six.Count == 0, "battle-shaped.at-a-time" + tag + "and never more than six leave their places at one look (" + ShapedMade.Wrong(six) + ")");
                Check(few.Count == 0, "battle-shaped.gap-closes" + tag + "when one falls, no more than one of each rank moves up, one who waits, and one who had no place (" + ShapedMade.Wrong(few) + ")");
                Check(down.Count == 0, "battle-shaped.gap-closes" + tag + "nobody leaves the shooters' wall for a gap, and nobody goes from the ranks of one floor to another, or behind the shooters (" + ShapedMade.Wrong(down) + ")");
                Check(below.Count == 0, "contract 5, keep 5" + tag + "nobody waits while a place in a rank or behind the shooters is free (" + ShapedMade.Wrong(below) + ")");
                Check(none.Count == 0, "battle-shaped.no-room" + tag + "and nobody is without a place while there is one (" + ShapedMade.Wrong(none) + ")");
            }

            private static void HowLong()
            {
                List<ShapedPlace> places = Wall(200, 100, 200);
                List<ShapedMan> men = Standing(places);
                var took = new List<double>();
                for (int i = 0; i < 60; i++) { var t = Stopwatch.StartNew(); Keep(places, men); took.Add(t.Elapsed.TotalMilliseconds); }
                double half = took.OrderBy(t => t).ElementAt(30);
                Check(half <= 2, "contract 9, work in a frame: a look at five hundred men on a wall takes no more than the 2 ms all of it may take (" + ShapedMade.N(half) + " ms, half of sixty looks took less)");
            }
        }

        // ---------- the same line, laid anew ----------

        private sealed class ShapedCarryBench
        {
            private static ShapedPlace S(double x, double y, double z, double view, int row = 0, bool waits = false, int floor = 1) => ShapedMade.S(x, y, z, view, row, waits, floor);
            private static int[] Carry(IList<ShapedPlace> old, IList<ShapedPlace> places, params int[] had) => ShapedMade.AskCarry(old, places, had);
            private static string L(IEnumerable<int> now) => ShapedMade.L(now);
            private static List<ShapedPlace> Copies(IEnumerable<ShapedPlace> places) => places.Select(ShapedMade.Copy).ToList();
            private static double Far(ShapedPlace a, ShapedPlace b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
            /// <summary>Six stations 4 m apart, a row of three behind them, three to wait at.</summary>
            private static List<ShapedPlace> Wall() => Enumerable.Range(0, 6).Select(i => S(i * 4, 0, 8, 0.6 - i * 0.05)).Concat(Enumerable.Range(0, 3).Select(i => S(i * 4, -1.2, 8, 0, 1))).Concat(Enumerable.Range(0, 3).Select(i => S(i * 4, -20, 0, 0, 2, true, 0))).ToList();

            public void Run()
            {
                foreach (Action part in new Action[] { TheSame, Limits, Stations, Close, Odd, ByChance }) ShapedMade.Part("laid anew", part);
            }

            private static void TheSame()
            {
                List<ShapedPlace> old = Wall(); int[] had = { 4, 0, 11, -1, 7, 2 };
                int[] now = Carry(old, Copies(old), had);
                Check(now != null && now.SequenceEqual(had), "battle-shaped.own-place: laid anew and nothing is different: the same numbers, and none for whoever had none (" + L(now) + ")");
                // the same places the other way round, seen a little worse, for more men look at the same field now
                List<ShapedPlace> turned = Copies(old); turned.Reverse();
                foreach (ShapedPlace p in turned) { p.View *= 0.7; p.Along += 3; }
                now = Carry(old, turned, had);
                Check(now != null && now.SequenceEqual(had.Select(h => h < 0 ? -1 : 11 - h)), "battle-shaped.own-place: the same places in another order, with less to see: each man has the number his place has now (" + L(now) + ")");
                // laid for more men: new places before, between and behind
                List<ShapedPlace> more = Copies(old);
                more.Insert(0, S(50, 0, 8, 0.9)); more.Insert(4, S(54, 0, 8, 0.45)); more.Add(S(58, -1, 8, 0, 1));
                now = Carry(old, more, had);
                Check(now != null && now.SequenceEqual(had.Select(h => h < 0 ? -1 : h < 3 ? h + 1 : h + 2)), "battle-shaped.own-place: laid anew with more places: whoever has a place keeps it (" + L(now) + ")");
                // a place that is none any more
                List<ShapedPlace> without = Copies(old.Where((p, i) => i != 3 && i != 10));
                now = Carry(old, without, 4, 3, 10, 2, 11);
                Check(now != null && now.SequenceEqual(new[] { 3, -1, -1, 2, 9 }), "contract 1, carry: two places are none any more: those two men have none, the others keep theirs (" + L(now) + ")");
            }

            /// <summary>A place without a station is the same when it is less than 1 m away and less than 1.5 m higher or lower.</summary>
            private static void Limits()
            {
                foreach (var (dx, dy, dz, same) in new[] { (0.95, 0.0, 0.0, true), (0, -0.95, 0, true), (0.6, 0.6, 0, true), (0, 0, 1.45, true), (0, 0, -1.45, true), (0.6, 0.6, 1.4, true), (1.05, 0, 0, false), (0, 1.05, 0, false), (0.8, 0.8, 0, false), (0, 0, 1.55, false), (0, 0, -1.55, false), (3, 0, 0, false) })
                    foreach (bool waits in new[] { false, true })
                    {
                        var old = new List<ShapedPlace> { S(0, 0, 8, 0, 1, waits), S(40, 0, 8, 0, 1, waits) };
                        List<ShapedPlace> anew = Copies(old); anew[0].X += dx; anew[0].Y += dy; anew[0].Z += dz;
                        int[] now = Carry(old, anew, 0, 1);
                        Check(now != null && now.SequenceEqual(new[] { same ? 0 : -1, 1 }), "contract 1, carry: a place " + (waits ? "to wait at" : "behind the shooters") + " lies " + ShapedMade.N(dx) + " and " + ShapedMade.N(dy) + " m beside the old one and " + ShapedMade.N(dz) + " m higher: " + (same ? "it is still his" : "that is another one, he has none") + " (" + L(now) + ")");
                    }
            }

            private static void Stations()
            {
                // the number decides, not the spot
                var old = new List<ShapedPlace> { S(0, 0, 8, 0.5), S(4, 0, 8, 0.4) };
                List<ShapedPlace> swapped = Copies(old); int first = swapped[0].Station; swapped[0].Station = swapped[1].Station; swapped[1].Station = first;
                int[] now = Carry(old, swapped, 0, 1);
                Check(now != null && now.SequenceEqual(new[] { 1, 0 }), "contract 1, carry: the same station is the one with the same number (" + L(now) + ")");
                List<ShapedPlace> others = Copies(old); foreach (ShapedPlace p in others) p.Station += 1000;
                now = Carry(old, others, 0, 1);
                Check(now != null && now.SequenceEqual(new[] { -1, -1 }), "contract 1, carry: other stations on the same spot aren't his (" + L(now) + ")");
                // whoever stood behind the shooters doesn't get a station beside him, however near
                var row = new List<ShapedPlace> { S(0, -0.8, 8, 0, 1) };
                now = Carry(row, new List<ShapedPlace> { S(0, 0, 8, 0.9), S(0, -0.8, 8, 0, 1) }, 0);
                Check(now != null && now.SequenceEqual(new[] { 1 }), "contract 1, carry: a man behind the shooters keeps his place there; the station 0.8 m before him isn't it (" + L(now) + ")");
                now = Carry(row, new List<ShapedPlace> { S(0, 0, 8, 0.9) }, 0);
                Check(now != null && now.SequenceEqual(new[] { -1 }), "contract 1, carry: his place is gone, and only a station lies 0.8 m from it: he has none (" + L(now) + ")");
                // three floors of a tower, right over each other
                var tower = new List<ShapedPlace> { S(0, 0, 8, 0.5), S(0, 0, 13, 0.4), S(0, 0, 18, 0.3), S(0, -1, 8, 0, 1), S(0, -1, 13, 0, 1), S(0, -1, 18, 0, 1) };
                List<ShapedPlace> upside = Copies(tower); upside.Reverse();
                now = Carry(tower, upside, 0, 1, 2, 3, 4, 5);
                Check(now != null && now.SequenceEqual(new[] { 5, 4, 3, 2, 1, 0 }), "battle-shaped.own-place: three floors right over each other: each man keeps his floor (" + L(now) + ")");
            }

            /// <summary>Men stand closer than a metre in a shield wall: two old places can be less than a metre from the same new one.</summary>
            private static void Close()
            {
                List<ShapedPlace> old = Enumerable.Range(0, 12).Select(i => S(i % 6 * 0.76, -1 - i / 6 * 0.76, 8, 0, 1 + i / 6)).ToList();
                foreach (var (what, order) in new[] { ("the same way round", Enumerable.Range(0, 12).ToArray()), ("the other way round", Enumerable.Range(0, 12).Reverse().ToArray()), ("mixed", new[] { 7, 2, 11, 0, 5, 9, 1, 10, 3, 8, 6, 4 }) })
                {
                    List<ShapedPlace> anew = Copies(order.Select(i => old[i]));
                    int[] now = Carry(old, anew, Enumerable.Range(0, 12).ToArray());
                    int kept = ShapedMade.Faulty(now, 12, 12) == null ? Enumerable.Range(0, 12).Count(i => now[i] >= 0 && order[now[i]] == i) : -1;
                    Check(kept == 12, "battle-shaped.own-place: twelve places 0.76 m apart, the same ones again, listed " + what + ": each man keeps his own, not his neighbour's (" + kept + " of 12; " + L(now) + ")");
                }
                var two = new List<ShapedPlace> { S(0, 0, 8, 0, 1), S(1.2, 0, 8, 0, 1) };
                int[] one = Carry(two, new List<ShapedPlace> { S(0.5, 0, 8, 0, 1) }, 0, 1);
                Check(ShapedMade.Faulty(one, 2, 1) == null && one.Count(w => w == 0) == 1, "contract 1, carry: one new place, less than a metre from two old ones: one man has it, the other none (" + L(one) + ")");
            }

            private static void Odd()
            {
                List<ShapedPlace> old = Wall();
                int[] now = Carry(old, old);
                Check(now != null && now.Length == 0, "contract 1, carry: laid anew for nobody: no fault (" + L(now) + ")");
                now = Carry(old, new List<ShapedPlace>(), 0, 3, -1);
                Check(now != null && now.SequenceEqual(new[] { -1, -1, -1 }), "contract 1, carry: there is no place any more: nobody has one (" + L(now) + ")");
                now = Carry(new List<ShapedPlace>(), old, -1, -1);
                Check(now != null && now.SequenceEqual(new[] { -1, -1 }), "contract 1, carry: there was no place before: nobody has one (" + L(now) + ")");
            }

            private static void ByChance()
            {
                var rnd = new Random(12); List<string> kept = new List<string>(), once = new List<string>(), near = new List<string>(), after = new List<string>(), end = new List<string>(), back = new List<string>();
                for (int k = 0; k < 300; k++)
                {
                    List<ShapedPlace> old = ShapedSeatsBench.Castle(rnd);
                    int[] had = Enumerable.Range(0, old.Count).OrderBy(i => rnd.Next()).Take(rnd.Next(1, old.Count + 1)).Select(i => rnd.Next(8) == 0 ? -1 : i).ToArray();
                    double lose = rnd.Next(3) * 0.1;
                    List<ShapedPlace> anew = Copies(old.Where(p => rnd.NextDouble() >= lose));
                    foreach (ShapedPlace p in anew) if (p.Station >= 0) p.View = Math.Max(0.01, p.View * (0.5 + rnd.NextDouble()));
                    for (int i = rnd.Next(0, 15); i > 0; i--) anew.Add(rnd.Next(2) == 0 ? S(400 + i * 2, 0, 8, 0.05 + rnd.NextDouble() * 0.5) : S(400 + i * 2, -20, 0, 0, 4, true, 0));
                    anew = anew.OrderBy(p => p.Row).ThenBy(p => p.Floor).ThenBy(p => p.X).ToList();
                    int[] now = Carry(old, anew, had);
                    string at = "castle " + k + ", " + had.Length + " men: ", fault = ShapedMade.Faulty(now, had.Length, anew.Count);
                    if (fault != null) { once.Add(at + fault); continue; }
                    bool Same(ShapedPlace a, ShapedPlace b) => b.Station >= 0 ? a.Station == b.Station : a.Station < 0 && Far(a, b) < 0.001 && Math.Abs(a.Z - b.Z) < 0.001;
                    bool[] still = had.Select(h => h >= 0 && anew.Any(p => Same(p, old[h]))).ToArray();
                    int lost = Enumerable.Range(0, had.Length).Count(i => still[i] && (now[i] < 0 || !Same(anew[now[i]], old[had[i]])));
                    if (lost > 0) kept.Add(at + lost + " of " + still.Count(s => s) + " have another place");
                    int wrong = Enumerable.Range(0, had.Length).Count(i => now[i] >= 0 && (had[i] < 0 || !(anew[now[i]].Station >= 0 ? anew[now[i]].Station == old[had[i]].Station : Far(anew[now[i]], old[had[i]]) < 1 && Math.Abs(anew[now[i]].Z - old[had[i]].Z) < 1.5)));
                    if (wrong > 0) near.Add(at + wrong + " have a place that isn't theirs");
                    // and then looked after: whoever shoots stays, and nobody ends without a place while there is one
                    int[] has = now.ToArray(); bool[] shoots = had.Select(h => true).ToArray(); bool rest = false;
                    var spots = had.Select((h, i) => h >= 0 ? new[] { old[h].X, old[h].Y, old[h].Z } : new[] { rnd.NextDouble() * 60, -25, 0 }).ToList();
                    for (int look = 0; look < 400 && !rest; look++) { int[] next = ShapedMade.AskKeep(anew, spots, shoots, has); rest = next.SequenceEqual(has); has = next; }
                    if (!rest || ShapedMade.Faulty(has, had.Length, anew.Count) != null) { end.Add(at + (ShapedMade.Faulty(has, had.Length, anew.Count) ?? "no rest in 400 looks")); continue; }
                    int left = Enumerable.Range(0, had.Length).Count(i => now[i] >= 0 && anew[now[i]].Station >= 0 && has[i] != now[i]);
                    if (left > 0) after.Add(at + left + " shooters left their places");
                    if (has.Any(h => h < 0) && has.Count(h => h >= 0) < anew.Count) end.Add(at + has.Count(h => h < 0) + " without a place, " + (anew.Count - has.Count(h => h >= 0)) + " free");
                }
                Check(once.Count == 0, "contract 1, carry: three hundred castles by chance, laid anew with some places gone and some new: no place for two (" + ShapedMade.Wrong(once) + ")");
                Check(kept.Count == 0, "battle-shaped.own-place: and whoever has a place that still is one keeps it (" + ShapedMade.Wrong(kept) + ")");
                Check(near.Count == 0, "contract 1, carry: and nobody gets one that is neither his station nor within a metre of his old place (" + ShapedMade.Wrong(near) + ")");
                Check(after.Count == 0, "battle-shaped.own-place: and when they are looked after next, those at shooting places stay (" + ShapedMade.Wrong(after) + ")");
                Check(end.Count == 0, "battle-shaped.laid-anew: and in the end nobody is without a place while one is free (" + ShapedMade.Wrong(end) + ")");
            }
        }

        // ---------- the settings ----------

        /// <summary>battle_shaped, battle_scatter and scatter_reach in battle.txt (contract 9, battle-shaped.fails, scatter-reach). What their fields are called the contract doesn't say, so I find them by what a line changes.</summary>
        private sealed class ShapedSettingsBench
        {
            // no constants, so that I can try wrong ones
            internal static double Reach = 80, Least = 20, Most = 200;
            internal static string[] Switches = { "battle_shaped", "battle_scatter" };
            internal static string Far = "scatter_reach";
            private static readonly BattleKind[] Kinds = { BattleKind.Field, BattleKind.Storm, BattleKind.Ambush, BattleKind.Hideout, BattleKind.Sea, BattleKind.LordsHall };

            private static BattleOptions Read(params string[] lines) => BattleOptions.Read(lines);
            private static string[] Lines(BattleOptions o) => o.Written().Replace("\r\n", "\n").Split('\n');
            private static bool Fine(BattleOptions o) => string.IsNullOrWhiteSpace(o.Problem);
            private static string Named(BattleOptions o) => Fine(o) ? "no problem named" : o.Problem;
            /// <summary>Everything it holds but Problem, by name.</summary>
            private static Dictionary<string, object> All(BattleOptions o) => typeof(BattleOptions).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(f => f.Name != "Problem" && f.Name != "<Problem>k__BackingField").ToDictionary(f => f.Name, f => Plain(f.GetValue(o)));
            private static object Plain(object v) => v is System.Collections.IEnumerable many && !(v is string) ? string.Join(",", many.Cast<object>()) : v;
            private static string[] Differ(BattleOptions a, BattleOptions b) { Dictionary<string, object> x = All(a), y = All(b); return x.Keys.Where(n => !Equals(x[n], y[n])).ToArray(); }
            private static string Say(BattleOptions o, BattleOptions from) => string.Join(", ", Differ(o, from).Select(n => n + " " + Convert.ToString(All(from)[n], CultureInfo.InvariantCulture) + " -> " + Convert.ToString(All(o)[n], CultureInfo.InvariantCulture)).DefaultIfEmpty("nothing is different")) + "; " + Named(o);

            private readonly Dictionary<string, string> _field = new Dictionary<string, string>();
            private object Of(BattleOptions o, string setting) => All(o)[_field[setting]];
            private bool On(BattleOptions o, string setting) => Of(o, setting) is bool b && b;
            private double Metres(BattleOptions o) => Convert.ToDouble(Of(o, Far), CultureInfo.InvariantCulture);

            public void Run()
            {
                ShapedMade.Part("settings", Found);
                if (_field.Count < 3) return;   // a line changes nothing I could look at: said there
                foreach (Action part in new Action[] { AtFirst, Words, OddWords, Numbers, OddNumbers, OddLines, WrittenAndRead, ByHand, OlderFile }) ShapedMade.Part("settings", part);
            }

            private void Found()
            {
                foreach (string s in Switches)
                {
                    BattleOptions off = Read(s + " = off");
                    string[] d = Differ(off, Read());
                    bool ok = d.Length == 1 && Equals(All(Read())[d[0]], true) && Equals(All(off)[d[0]], false);
                    if (d.Length == 1) _field[s] = d[0];
                    Check(ok && Fine(off), "battle-shaped.fails: " + s + " = off switches that off and changes nothing else; from the start it is on (" + Say(off, Read()) + ")");
                }
                BattleOptions other = Read(Far + " = 137");
                string[] r = Differ(other, Read());
                if (r.Length == 1) _field[Far] = r[0];
                Check(r.Length == 1 && Fine(other) && Metres(other) == 137, "battle-shaped.scatter-reach: " + Far + " = 137 sets that and nothing else (" + Say(other, Read()) + ")");
                Check(_field.Values.Distinct().Count() == 3, "battle-shaped.fails: each of the two can be switched off by itself: three lines, three settings (" + string.Join(", ", _field.Select(f => f.Key + ": " + f.Value)) + ")");
            }

            private void AtFirst()
            {
                foreach (var (what, o) in new[] { ("a new one", new BattleOptions()), ("one read from an empty file", Read()), ("one read from no lines at all", BattleOptions.Read(null)), ("one read from blank lines", Read("", "  ", "\t")) })
                {
                    Check(On(o, Switches[0]) && On(o, Switches[1]), "battle-shaped.fails: " + what + ": both are on until I switch one off (" + Of(o, Switches[0]) + ", " + Of(o, Switches[1]) + ")");
                    Check(Metres(o) == Reach, "battle-shaped.scatter-reach: " + what + ": " + ShapedMade.N(Reach) + " m (" + ShapedMade.N(Metres(o)) + ")");
                }
                BattleOptions said = Read(Switches[0] + " = on", Switches[1] + " = on", Far + " = 80");
                Check(Fine(said) && Differ(said, Read()).Length == 0, "contract 9, settings: said as they are at first they change nothing (" + Say(said, Read()) + ")");
                BattleOptions all = Read(Switches[0] + " = off", Switches[1] + " = off", Far + " = 55");
                Check(!On(all, Switches[0]) && !On(all, Switches[1]) && Metres(all) == 55 && Fine(all), "contract 9, settings: all three set at once (" + Say(all, Read()) + ")");
                foreach (BattleOptions o in new[] { said, all }) Check(Kinds.All(k => o.StaysOut(k) == Read().StaysOut(k)), "battle-safety.off: the three have no say in which battles the agent joins (" + string.Join(", ", Kinds.Where(k => o.StaysOut(k) == null).Select(k => k.ToString()).DefaultIfEmpty("none")) + ")");
            }

            private static void InCultures(Action<string> part)
            {
                CultureInfo was = CultureInfo.CurrentCulture;
                foreach (string culture in new[] { "en-US", "tr-TR", "de-DE", "ar-SA" })
                    try { CultureInfo.CurrentCulture = new CultureInfo(culture); part(culture); }
                    finally { CultureInfo.CurrentCulture = was; }
            }

            /// <summary>Written otherwise, but meant as it says.</summary>
            private void Words() => InCultures(culture =>
            {
                var wrong = new List<string>();
                foreach (string s in Switches)
                {
                    foreach (string off in new[] { "off", "off ", "OFF", "Off", "\toff\t", "oFF" })
                        foreach (string line in new[] { s + " = " + off, s + "=" + off, "  " + s + "   =   " + off, s.ToUpperInvariant() + " = " + off })
                        { BattleOptions o = Read("battle_agent = on", line); if (On(o, s) || !Fine(o) || Differ(o, Read("battle_agent = on")).Length != 1) wrong.Add("[" + line.Replace("\t", "<tab>") + "]: " + Say(o, Read("battle_agent = on"))); }
                    foreach (string on in new[] { "on", "ON", "On ", "\ton" }) { BattleOptions o = Read(s + " = off", s + " = " + on); if (!On(o, s) || !Fine(o)) wrong.Add("off, further down [" + on.Replace("\t", "<tab>") + "]: " + Say(o, Read())); }
                }
                foreach (string line in new[] { Far + "=137", "  " + Far + "   =  137  ", Far.ToUpperInvariant() + " = 137", Far + "\t=\t137" }) { BattleOptions o = Read(line); if (Metres(o) != 137 || !Fine(o)) wrong.Add("[" + line.Replace("\t", "<tab>") + "]: " + Say(o, Read())); }
                Check(wrong.Count == 0, "contract battle-loading, settings: in capitals, with spaces round them and with none the three are read as what they say, " + culture + " (" + ShapedMade.Wrong(wrong) + ")");
            });

            private void OddWords()
            {
                foreach (string s in Switches)
                {
                    var wrong = new List<string>();
                    foreach (string word in new[] { "of", "offf", "onn", "o n", "", "maybe", "not off", "off?", "off on", "on off", "=", "= off", "2", "-1", "nope", "none", "80", "\u043eff" })
                    {
                        BattleOptions o = Read(s + " = " + word, "battle_agent = on");
                        if (On(o, s) && !Fine(o) && o.Problem.Contains(s) && Differ(o, Read("battle_agent = on")).Length == 0) continue;
                        wrong.Add("[" + word + "]: " + Say(o, Read("battle_agent = on")));
                    }
                    Check(wrong.Count == 0, "contract battle-loading, settings: a word for " + s + " that is neither on nor off: it stays on, is named, and the lines after it count (" + ShapedMade.Wrong(wrong) + ")");
                }
            }

            private void Numbers()
            {
                foreach (double at in new[] { Least, Least + 1, 79, 81, Most - 1, Most })
                {
                    BattleOptions o = Read(Far + " = " + at.ToString(CultureInfo.InvariantCulture));
                    Check(Metres(o) == at && Fine(o), "battle-shaped.scatter-reach: " + ShapedMade.N(at) + " m is between its limits and is taken as it stands (" + ShapedMade.N(Metres(o)) + "; " + Named(o) + ")");
                }
                foreach (string far in new[] { "19", "19.9", "0", "-5", "-80", "1", "200.1", "201", "1000", "1000000000000", "1e30" })
                {
                    BattleOptions o = Read(Far + " = " + far, "battle_agent = on");
                    double v = Metres(o);
                    Check(v >= Least && v <= Most && o.Agent, "battle-shaped.scatter-reach: " + far + " m is beyond its limits: never less than " + ShapedMade.N(Least) + " nor more than " + ShapedMade.N(Most) + " (" + ShapedMade.N(v) + "; " + Named(o) + ")");
                }
            }

            private void OddNumbers()
            {
                var wrong = new List<string>();
                foreach (string word in new[] { "", "abc", "NaN", "Infinity", "-Infinity", "ten", "12 3", "on", "off", "=", "0x50", "1..2", "--90" })
                {
                    BattleOptions o = Read(Far + " = " + word, "battle_agent = on");
                    if (Metres(o) == Reach && !Fine(o) && o.Problem.Contains(Far) && o.Agent) continue;
                    wrong.Add("[" + word + "]: " + ShapedMade.N(Metres(o)) + ", " + Named(o));
                }
                Check(wrong.Count == 0, "contract battle-loading, settings: what is no number for " + Far + ": it stays " + ShapedMade.N(Reach) + ", is named, and the lines after it count (" + ShapedMade.Wrong(wrong) + ")");
                InCultures(culture =>
                {
                    BattleOptions o = Read(Far + " = 92.5"), comma = Read(Far + " = 92,5");
                    Check(Math.Abs(Metres(o) - 92.5) <= 0.5 || Metres(o) == Reach && !Fine(o), "battle-shaped.scatter-reach: 92.5 is never read as something else, " + culture + " (" + ShapedMade.N(Metres(o)) + "; " + Named(o) + ")");
                    Check(Math.Abs(Metres(comma) - 92.5) <= 0.5 || Metres(comma) == Reach && !Fine(comma), "contract battle-loading, settings: 92,5 with a comma is that, or it isn't understood and is named, " + culture + " (" + ShapedMade.N(Metres(comma)) + "; " + Named(comma) + ")");
                });
            }

            private void OddLines()
            {
                foreach (string line in new[] { "# battle_shaped = off", "#battle_scatter = off", "   # scatter_reach = 150", "battle_shape = off", "battle_shapes = off", "scatter = off", "battle_scatters = off", "battle_scatter_reach = 150", "reach = 150", "scatter reach = 150", "xbattle_shaped = off", "scatter_reach", "battle_shaped" })
                {
                    BattleOptions o = Read(line);
                    Check(On(o, Switches[0]) && On(o, Switches[1]) && Metres(o) == Reach, "contract battle-loading, settings: the line [" + line + "] changes none of the three (" + Say(o, Read()) + ")");
                }
                foreach (string line in new[] { "battle_shape = off", "battle_scater = off", "scater_reach = 150" })
                { BattleOptions o = Read(line); Check(!Fine(o) && o.Problem.Contains(line.Split(' ')[0]), "contract battle-loading, settings: a setting nobody knows, " + line.Split(' ')[0] + ", is named (" + Named(o) + ")"); }
                BattleOptions twice = Read(Far + " = 50", Switches[0] + " = on", Far + " = 150", Switches[0] + " = off");
                Check(Metres(twice) == 150 && !On(twice, Switches[0]), "contract battle-loading, settings: said twice, the later line counts (" + Say(twice, Read()) + ")");
            }

            private void WrittenAndRead() => InCultures(culture =>
            {
                var wrong = new List<string>();
                foreach (string first in new[] { "on", "off" }) foreach (string second in new[] { "on", "off" }) foreach (string reach in new[] { "20", "80", "137", "200", "92.5" })
                        {
                            BattleOptions o = Read(Switches[0] + " = " + first, Switches[1] + " = " + second, Far + " = " + reach, "battle_sieges = on", "battle_least_gap = 12.5"), back = BattleOptions.Read(Lines(o));
                            if (Differ(back, o).Length > 0 || !Fine(back) || On(back, Switches[0]) != (first == "on") || On(back, Switches[1]) != (second == "on")) wrong.Add(first + ", " + second + ", " + reach + ": " + Say(back, o));
                        }
                Check(wrong.Count == 0, "contract battle-loading, settings: the three set, written and read back are as they were, and so is the rest, " + culture + " (" + ShapedMade.Wrong(wrong) + ")");
                BattleOptions plain = new BattleOptions(), again = BattleOptions.Read(Lines(plain));
                Check(Differ(again, plain).Length == 0 && Fine(again), "contract battle-loading, settings: the file as first written is read back without a problem, " + culture + " (" + Say(again, plain) + ")");
            });

            private static int[] LinesOf(string[] file, string setting) => Enumerable.Range(0, file.Length).Where(i => file[i].TrimStart().StartsWith(setting, StringComparison.Ordinal) && file[i].TrimStart().Substring(setting.Length).TrimStart().StartsWith("=", StringComparison.Ordinal)).ToArray();

            private void ByHand()
            {
                string[] file = Lines(new BattleOptions());
                foreach (var (s, value) in new[] { (Switches[0], "off"), (Switches[1], "off"), (Far, "137") })
                {
                    int[] at = LinesOf(file, s); string[] mine = file.ToArray();
                    if (at.Length == 1) mine[at[0]] = s + " = " + value;
                    BattleOptions o = BattleOptions.Read(mine);
                    Check(at.Length == 1 && Differ(o, new BattleOptions()).SequenceEqual(new[] { _field[s] }) && Fine(o), "contract battle-loading, settings: the file as written has one line for " + s + ", and changed there by hand it counts (" + at.Length + " lines; " + Say(o, new BattleOptions()) + ")");
                }
            }

            /// <summary>The file as an earlier version left it: it knows nothing of the three.</summary>
            private void OlderFile()
            {
                string[] file = Lines(Read("battle_agent = on", "battle_sieges = on"));
                string[] older = file.Where(l => !l.Contains(Switches[0]) && !l.Contains(Switches[1]) && !l.Contains(Far)).ToArray();
                BattleOptions o = BattleOptions.Read(older);
                Check(older.Length < file.Length && On(o, Switches[0]) && On(o, Switches[1]) && Metres(o) == Reach && Fine(o) && o.Agent && o.Sieges, "contract 9, settings: a file from before that has none of the three lines: they are as from the start, and nothing is named (" + Say(o, Read("battle_agent = on", "battle_sieges = on")) + ")");
            }
        }
    }
}
