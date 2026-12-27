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
        /// What I read of a line my lieutenant gave, and what in an order had no use (ontology/contracts/battle-lines.md, sections 1 to 3; battle-my-sieges.md, section 9). No game types. Written from the entries and the contracts
        /// alone; each check begins with the id of the entry it tests, or with "contract".
        /// </summary>
        private static void BattleLinesUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleLinesBench();
                foreach (Action part in new Action[] { bench.InWords, bench.AlongWhat, bench.OnceForALine, bench.Reached, bench.NotReached, bench.Unread, bench.UnreadInTheNext, bench.NoUse, bench.NoUseInAWrittenOne })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleLinesBench
        {
            private static string All(IEnumerable<string> l) => l == null ? "nothing" : string.Join(" / ", l.DefaultIfEmpty("nothing"));

            // ---------- what is told of a line ----------

            private static void Said(string what, BattleLineTold t, string want)
            {
                string got = BattleLines.Words("archers 3", "along the left wall", t);
                Check(got == want, "battle-lieutenant.line-told: " + what + ": \"" + want + "\" (" + got + ")");
            }
            private static BattleLineTold T(int men, int places, int? shoot, int waiting, string at = "yard", int other = 0, double held = 0, double length = 60, bool thin = false, int? arrows = 1000) =>
                new BattleLineTold { Men = men, Places = places, CanShoot = shoot, Waiting = waiting, WaitAt = at, OtherFloors = other, HeldBy = held, Length = length, LeftOut = 0, Thin = thin, Arrows = arrows };

            public void InWords()
            {
                Said("the contract's example", T(108, 82, 64, 26, "yard", 9, 12), "archers 3 along the left wall: 82 of 108 men have a place, 64 of them can shoot from there, 9 of them on other floors, 26 wait at the yard. The enemy holds 12 of its 60 m.");
                Said("everybody has a place", T(60, 60, 60, 0), "archers 3 along the left wall: all 60 men have a place, 60 of them can shoot from there.");
                Said("they have arrows, and nobody can shoot from there", T(60, 60, 0, 0), "archers 3 along the left wall: all 60 men have a place, none of them can shoot from there.");
                Said("no arrows", T(60, 60, 0, 0, arrows: 0), "archers 3 along the left wall: all 60 men have a place.");
                Said("whether they can shoot isn't known", T(60, 60, null, 0, arrows: null), "archers 3 along the left wall: all 60 men have a place.");
                Said("they wait behind it", T(108, 82, 64, 26, "behind"), "archers 3 along the left wall: 82 of 108 men have a place, 64 of them can shoot from there, 26 wait behind it.");
                Said("where they wait isn't known", T(108, 82, 64, 26, null), "archers 3 along the left wall: 82 of 108 men have a place, 64 of them can shoot from there, 26 wait.");
                Said("they stand far apart", T(20, 60, 20, 0, thin: true), "archers 3 along the left wall: all 20 men have a place, 20 of them can shoot from there. They stand far apart.");
                string none = BattleLines.Words("archers 3", "along the left wall", T(60, 0, 0, 60));
                Check(none != null && none.StartsWith("archers 3 along the left wall: nobody finds a place"), "battle-lieutenant.line-told: no place at all (" + none + ")");
            }

            public void AlongWhat()
            {
                BattleSpot N(string n) => new BattleSpot { Name = n };
                string one = BattleLines.Along(new[] { N("left wall") }, 60), two = BattleLines.Along(new[] { N("left wall"), N("outer gate") }, 80), point = BattleLines.Along(new[] { N("left wall"), new BattleSpot { Point = new[] { 40.0, 10 } } }, 40);
                Check(one == "along the left wall", "contract, along: one place by its name (" + one + ")");
                Check(two == "along the left wall and the outer gate", "contract, along: two places (" + two + ")");
                Check(point == "along a line of 40 m", "contract, along: metres in it: only how long it is (" + point + ")");
            }

            private static BattleFormation Row(int men, int? places, int waiting = 0, int? there = null, bool? arrived = null, bool? noMore = null, int fallen = 0) => new BattleFormation
            {
                Name = "archers 3", Kind = "archers", Men = men, Had = men + fallen, Fallen = fallen, Fled = 0, At = new[] { 40.0, -80 }, Map = new[] { 40.0, 80 }, Facing = new[] { 1.0, 0 }, Width = 20, Depth = 6, Speed = 1,
                Places = places, CanShoot = places == null ? (int?)null : 0, Waiting = places == null ? (int?)null : waiting, WaitAt = "yard", Length = 60, HeldBy = 0, LeftOut = 0, There = there, Arrived = arrived, NoMore = noMore, Contact = new List<string>()
            };
            private static BattleMoment M(double t, BattleFormation f) => new BattleMoment { T = t, Own = new List<BattleFormation> { f }, Theirs = new List<BattleFormation>() };
            private static BattleLine L(string key) => new BattleLine { Key = key, Along = new List<BattleSpot> { new BattleSpot { Name = "left wall" } } };

            public void OnceForALine()
            {
                var b = new BattleLines(); var said = new List<string>();
                void Look(double t, int? places, string key) { foreach (MyTold x in b.Look(M(t, Row(100, places, places == null ? 0 : Math.Max(0, 100 - places.Value))), n => n == "archers 3" && key != null ? L(key) : null) ?? new List<MyTold>()) said.Add(t + " s " + x.Kind + ": " + x.Text); }
                Look(1, null, "1"); Look(2, null, "1");
                Check(said.Count == 0, "battle-lieutenant.line-told: its places aren't worked out yet: nothing is told (" + All(said) + ")");
                Look(3, 80, "1"); Look(4, 80, "1"); Look(60, 80, "1");
                Check(said.Count == 1 && said[0].StartsWith("3 s line: archers 3 along the left wall: 80 of 100 men have a place"), "battle-lieutenant.line-told: as soon as they are, and once (" + All(said) + ")");
                Look(61, 90, "1"); Look(62, 65, "1");
                Check(said.Count == 1, "contract, a line: ninety or sixty-five places instead of eighty are less than a fifth: nothing is told (" + All(said) + ")");
                Look(63, 64, "1"); Look(64, 64, "1");
                Check(said.Count == 2 && said[1].Contains("64 of 100 men"), "battle-lieutenant.line-told-again: sixty-four are a fifth fewer: told again, once (" + All(said) + ")");
                Look(65, 76, "1");
                Check(said.Count == 2, "contract, a line: from now on it is measured by what was told last: twelve more than sixty-four are less than a fifth (" + All(said) + ")");
                Look(66, 77, "1");
                Check(said.Count == 3, "contract, a line: thirteen more are a fifth (" + All(said) + ")");
                Look(70, 77, "2"); Look(71, 77, "2");
                Check(said.Count == 4, "contract, a line: a new line is told of anew, also with as many places (" + All(said) + ")");
                Look(80, 77, null); Look(81, null, null);
                Check(said.Count == 4, "contract, a line: it has none any more: nothing is told (" + All(said) + ")");
            }

            // ---------- when it is reached ----------

            private static string Way(BattleFormation on, BattleFormation then, double wait = 1)
            {
                var a = new BattleArrivals(); var said = new List<string>();
                a.Sent("archers 3", "1", "along the left wall", new[] { 100.0, -80 }, M(0, on));
                for (double t = 0.5; t <= wait; t += 0.5) foreach (MyTold x in a.Look(M(t, then)) ?? new List<MyTold>()) said.Add(x.Kind + ": " + x.Text);
                return All(said);
            }

            public void Reached()
            {
                string s = Way(Row(111, 82, 29, 0, false), Row(108, 82, 26, 78, true, fallen: 3));
                Check(s == "arrived: archers 3: along the left wall, 78 of 82 places are taken, 26 wait at the yard, 3 fell on the way.", "battle-lieutenant.line-arrived: counted are places, and who waits isn't missing (" + s + ")");
                s = Way(Row(60, 80, 0, 0, false), Row(60, 80, 0, 52, true));
                Check(s.StartsWith("arrived: archers 3: along the left wall, 52 of 60 places are taken") && !s.Contains("wait"), "contract, reached: fewer men than places: its men are counted (" + s + ")");
            }

            public void NotReached()
            {
                string s = Way(Row(122, 82, 40, 0, false), Row(108, 82, 26, 34, false, true, 14), 3);
                Check(s == "partly: archers 3: only 34 of 82 places along the left wall are taken, nobody more comes, 14 fell on the way.", "contract, reached: only some of its places (" + s + ")");
                BattleFormation stands = Row(108, 82, 26, 0, false, null, 22); stands.Speed = 0;
                s = Way(Row(130, 82, 48, 0, false), stands, 60);
                Check(s == "stuck: archers 3 can't get to its line along the left wall: they get no nearer. 108 men, 22 fell.", "contract, reached: they get no nearer (" + s + ")");
            }

            // ---------- what an order has no use for ----------

            private static BattleAnswer R(string order, bool mine = true) => BattleAnswers.Read(("{'say': 'yes', 'orders': [" + order + "]}").Replace('\'', '"'), mine: mine);

            public void Unread()
            {
                BattleAnswer a = R("{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'speed': 'fast'}");
                Check(a.Orders.Count == 1 && a.Faults.Count == 1 && a.Faults[0] == "infantry: an order has no part called \"speed\"", "battle-lieutenant.nothing-dropped: a part that no order has: named, and the order stands (" + All(a.Faults) + "; " + a.Orders.Count + ")");
                a = R("{'formation': 'infantry', 'do': 'storm', 'side': 'left', 'width': 'broad'}");
                Check(a.Orders.Count == 1 && a.Faults.Any(f => f.StartsWith("infantry:") && f.Contains("width")), "battle-lieutenant.nothing-dropped: a width that is none: named, and the order stands (" + All(a.Faults) + ")");
                a = R("{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'side': 7}");
                Check(a.Orders.Count == 1 && a.Faults.Contains("infantry: its \"side\" can't be read and is left out"), "battle-lieutenant.nothing-dropped: a side that can't be read (" + All(a.Faults) + ")");
                a = R("{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'along': ['left wall']}");
                Check(a.Orders.Count == 1 && a.Faults.Contains("infantry: \"along\" means nothing for \"go\" and is left out"), "battle-lieutenant.nothing-dropped: \"along\" belongs to a line (" + All(a.Faults) + ")");
                a = R("{'formation': 'infantry', 'do': 'charge', 'settings': {'rest': 10}}");
                Check(a.Orders.Count == 1 && a.Faults.Any(f => f.StartsWith("infantry: \"settings\" mean") && f.Contains("nothing for \"charge\"")), "battle-lieutenant.nothing-dropped: settings belong to a written order (" + All(a.Faults) + ")");
                a = R("{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'face': 'enemy', 'width': 30, 'shape': 'line', 'shoot': false, 'ride': 'dismount', 'why': 'to the hill', 'then': {'do': 'charge'}}");
                Check(a.Orders.Count == 1 && a.Faults.Count == 0, "battle-lieutenant.nothing-dropped: an order in which everything has its use: nothing is named (" + All(a.Faults) + ")");
                a = R("{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'speed': 'fast'}", false);
                Check(!a.Faults.Any(f => f.Contains("speed")), "contract, no use: not for the enemy's agent (" + All(a.Faults) + ")");
            }

            public void UnreadInTheNext()
            {
                BattleAnswer a = R("{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'then': {'do': 'charge', 'speed': 'fast'}}");
                Check(a.Orders.Count == 1 && a.Orders[0].Then?.Do == "charge" && a.Faults.Contains("infantry, the order after it: an order has no part called \"speed\""), "battle-lieutenant.nothing-dropped: in the order after it, and said so (" + All(a.Faults) + ")");
            }

            private static string W(BattleOrder o, Func<string, BattleWritten> written = null) { o.Formation = "infantry"; return BattleUnused.Words(o, written ?? (n => BattleWritten.Ours(n))); }

            public void NoUse()
            {
                foreach (var (what, order, whole) in new[]
                {
                    ("a side for a march", new BattleOrder { Do = "go", At = new BattleSpot { Point = new[] { 10.0, 0 } }, Side = "left" }, "infantry: \"side\" (left) means nothing for \"go\", and is left out"),
                    ("a wedge twenty metres wide for a storm", new BattleOrder { Do = "storm", Side = "left", Shape = "wedge", Width = 20 }, "infantry: \"shape\" (wedge), \"width\" (20 m) mean nothing for \"storm\", and are left out"),
                    ("a target for a march", new BattleOrder { Do = "go", At = new BattleSpot { Point = new[] { 10.0, 0 } }, Target = "their infantry" }, "infantry: \"target\" (their infantry) means nothing for \"go\", and is left out"),
                    ("falling back from somebody", new BattleOrder { Do = "fall back", Target = "their infantry" }, null),
                    ("a march with all it needs", new BattleOrder { Do = "go", At = new BattleSpot { Point = new[] { 10.0, 0 } }, Shape = "line", Width = 20 }, null),
                    ("a charge at somebody", new BattleOrder { Do = "charge", Target = "their infantry" }, null),
                    ("a storm of a side", new BattleOrder { Do = "storm", Side = "left" }, null),
                    ("work alone", new BattleOrder { Do = "work", Thing = "ram", Alone = true }, null)
                })
                {
                    string got = W(order);
                    string want = whole?.Substring("infantry: ".Length);   // whose order it is stands before it where it is told
                    Check(got == want, "battle-lieutenant.nothing-dropped: " + what + ": " + (want == null ? "everything has its use" : "\"" + want + "\"") + " (" + (got ?? "nothing") + ")");
                }
            }

            public void NoUseInAWrittenOne()
            {
                BattleWritten own = BattleWritten.Read("{'name': 'to the ford', 'needs': ['at'], 'start': 'a', 'steps': {'a': {'order': {'do': 'go', 'at': '=place'}, 'rules': [{'if': 'seconds_in_step > 9', 'end': true}]}}}".Replace('\'', '"'), out List<string> f);
                Check(own != null, "contract, no use: this written order can be read (" + All(f) + ")");
                BattleSpot at = new BattleSpot { Point = new[] { 10.0, 0 } };
                string none = W(new BattleOrder { Do = "rules", Rules = "to the ford", At = at }, n => own), some = W(new BattleOrder { Do = "rules", Rules = "to the ford", At = at, Target = "their infantry" }, n => own);
                Check(none == null, "battle-lieutenant.nothing-dropped: a written order that asks for a place, and gets one (" + (none ?? "nothing") + ")");
                Check(some != null && some.Contains("\"target\" (their infantry)") && !some.Contains("\"at\""), "battle-lieutenant.nothing-dropped: and a target that none of its steps or rules asks for (" + (some ?? "nothing") + ")");
                foreach (string name in new[] { "storm by a side", "hold a side", "take a side back" })
                {
                    string s = W(new BattleOrder { Do = "rules", Rules = name, Side = "left", Shape = "wedge", Width = 20 });
                    Check(s != null && s.Contains("\"shape\" (wedge)") && s.Contains("\"width\" (20 m)") && !s.Contains("\"side\""), "contract, no use: \"" + name + "\" sets shape and width itself (" + (s ?? "nothing") + ")");
                }
                string reserve = W(new BattleOrder { Do = "rules", Rules = "go where a side is lost", At = at, Side = "left" });
                Check(reserve == null, "battle-my-sieges.reserve: a side for the reserve has its use now (" + (reserve ?? "nothing") + ")");
            }
        }
    }
}
