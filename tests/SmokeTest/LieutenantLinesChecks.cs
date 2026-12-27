using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 26: my lieutenant and the shaped formation (contract battle-lines), a reserve for one side, and that nothing in an order goes without a word. My own quick checks; the Tester's stand elsewhere.
        /// </summary>
        private static void LieutenantLinesTests()
        {
            BattleFormation Row(int men, int? places = null, int there = 0, int? shoot = null, int? waits = null, string at = null) => new BattleFormation
            { Name = "archers 3", Kind = "archers", Men = men, Had = men, Fallen = 0, Fled = 0, Arrows = 100, At = new double[] { 0, 0 }, Places = places, CanShoot = shoot, Waiting = waits, WaitAt = at, There = there, Length = 60, HeldBy = 0, LeftOut = 0 };
            BattleMoment At(double t, params BattleFormation[] own) => new BattleMoment { T = t, Own = own.ToList(), Theirs = new List<BattleFormation>() };
            var wall = new List<BattleSpot> { new BattleSpot { Name = "left wall" } };
            var lines = new BattleLines();
            BattleLine By(string n) => new BattleLine { Key = "1", Along = wall };
            string Told(List<MyTold> l) => string.Join(" / ", l.Select(x => x.Kind + "| " + x.Text));

            Check(lines.Look(At(1, Row(108)), By).Count == 0, "a line whose places aren't worked out yet: nothing is told");
            BattleFormation full = Row(108, 82, 0, 64, 26, "yard"); full.OtherFloors = 9; full.HeldBy = 12;
            string said = Told(lines.Look(At(2, full), By));
            Check(said == "line| archers 3 along the left wall: 82 of 108 men have a place, 64 of them can shoot from there, 9 of them on other floors, 26 wait at the yard. The enemy holds 12 of its 60 m.", "as soon as they are: the whole line (" + said + ")");
            Check(lines.Look(At(3, full), By).Count == 0 && lines.Look(At(4, Row(108, 70, 0, 60, 38)), By).Count == 0, "the same again, or a few places fewer: nothing");
            said = Told(lines.Look(At(5, Row(108, 60, 0, 50, 48, "behind")), By));
            Check(said.Contains("60 of 108 men") && said.Contains("48 wait behind it."), "a fifth fewer places: told again (" + said + ")");
            said = Told(lines.Look(At(6, Row(40, 60, 0, 0)), n => new BattleLine { Key = "2", Along = wall }));
            Check(said.Contains("all 40 men have a place, none of them can shoot from there."), "another line, fewer men than places, and no way to shoot out (" + said + ")");
            Check(lines.Look(At(7, Row(40, 60)), n => null).Count == 0 && lines.Look(At(8, Row(40, 60)), By).Count == 1, "it had another order meanwhile: the line is a new one");
            Check(BattleLines.Along(new[] { new BattleSpot { Name = "left wall" }, new BattleSpot { Name = "wall stretch 3" }, new BattleSpot { Name = "gate" } }, 90) == "along the left wall, wall stretch 3 and the gate"
                  && BattleLines.Along(new[] { new BattleSpot { Point = new double[] { 0, 0 } }, new BattleSpot { Point = new double[] { 0, 40 } } }, 40) == "along a line of 40 m", "the line in words: by its names, or how long it is");

            // reached by places, and those who wait aren't missing
            var a = new BattleArrivals();
            a.Sent("archers 3", "1", "along the left wall", new double[] { 50, 0 }, At(0, Row(108)));
            BattleFormation up = Row(108, 82, 78, 64, 26, "yard"); up.Arrived = true; up.Fallen = 0;
            said = Told(a.Look(At(20, up)));
            Check(said == "arrived| archers 3: along the left wall, 78 of 82 places are taken, 26 wait at the yard, nobody fell on the way.", "a line is reached: places are counted (" + said + ")");
            a.Sent("archers 3", "2", "along the left wall", new double[] { 50, 0 }, At(30, Row(108)));
            BattleFormation some = Row(108, 82, 34, 20, 26); some.NoMore = true;
            said = Told(a.Look(At(50, some)));
            Check(said.StartsWith("partly| archers 3: only 34 of 82 places along the left wall are taken, nobody more comes"), "nobody more comes to a line (" + said + ")");

            // every kind of place an order can name
            var archers = new BattleFormation { Name = "archers 2", Kind = "archers", Men = 80, Fallen = 0, At = new double[] { 40, 0 } };
            BattleFormation inf = new BattleFormation { Name = "infantry", Kind = "infantry", Men = 100, Fallen = 0, At = new double[] { 0, 0 } };
            var behind = new BattleSpot { Where = "behind", Of = "archers 2", By = 10 };
            a = new BattleArrivals();
            a.Sent("infantry", "1", BattleArrivals.Called(behind), new double[] { 30, 0 }, At(0, inf, archers), behind.Of);
            inf.There = 90; inf.Arrived = true;
            said = Told(a.Look(At(10, inf, archers)));
            Check(said == "arrived| infantry: at its place 10 m behind archers 2, 90 of 100 men, nobody fell on the way.", "a place beside a formation is told (" + said + ")");
            string mine = LieutenantNumbers.In(said.Substring(9), new Dictionary<string, int> { ["archers 2"] = 4, ["infantry"] = 1 });
            Check(mine == "group 1 (infantry): at its place 10 m behind group 4 (archers 2), 90 of 100 men, nobody fell on the way.", "with my numbers (" + mine + ")");
            a.Sent("infantry", "2", BattleArrivals.Called(behind), new double[] { 30, 0 }, At(20, inf, archers), behind.Of);
            said = Told(a.Look(At(30, inf, new BattleFormation { Name = "archers 2", Kind = "archers", Men = 80, At = new double[] { 90, 0 } })));
            Check(said.EndsWith("; archers 2 has gone on since."), "and that the other one has gone on since (" + said + ")");
            a.Sent("infantry", "3", BattleArrivals.Called(new BattleSpot { Point = new double[] { 30, 0 } }), new double[] { 30, 0 }, At(40, inf));
            said = Told(a.Look(At(41, inf)));
            Check(said.StartsWith("arrived| infantry: at the place it was sent to, 90 of 100 men"), "metres have no name (" + said + ")");
            var guards = new BattleArrivals();
            guards.Sent("infantry", "1", "left wall", new double[] { 30, 0 }, At(0, new BattleFormation { Name = "infantry", Men = 100, Fallen = 0, At = new double[] { 0, 0 } }));
            said = Told(guards.Look(At(5, new BattleFormation { Name = "infantry", Men = 100, Fallen = 0, At = new double[] { 0, 0 } }), null, null, n => inf));
            Check(said.StartsWith("arrived| infantry: at the left wall, 90 of 100 men"), "one that was ordered once goes by its own row (" + said + ")");

            // they can't get there, and then some do after all: once more, with how many (battle-my-sieges.after-all)
            BattleFormation Way(int there, bool? all = false, bool? noMore = false) => new BattleFormation { Name = "infantry", Men = 100, Fallen = 0, At = new double[] { 0, 0 }, There = there, Arrived = all, NoMore = noMore };
            BattleArrivals Stuck(Func<string, bool> storm, out string first)
            {
                var w = new BattleArrivals();
                w.Sent("infantry", "1", "left wall", new double[] { 30, 0 }, At(0, Way(0)));
                w.Look(At(0, Way(0)), null, storm);
                first = Told(w.Look(At(41, Way(0)), null, storm));
                return w;
            }
            BattleArrivals late = Stuck(null, out string stuck);
            bool still = late.Look(At(60, Way(4))).Count == 0 && late.Look(At(62, Way(34))).Count == 0 && late.Look(At(70, Way(34))).Count == 0;
            said = Told(late.Look(At(73, Way(34))));
            Check(stuck.StartsWith("stuck| infantry can't get to the left wall: they get no nearer") && still && said == "after all| infantry: 34 of 100 men got to the left wall after all, nobody fell on the way.", "some get there after all: told once nobody more has come for ten seconds (" + said + ")");
            Check(late.Look(At(90, Way(90, true))).Count == 0, "and not a second time");
            late = Stuck(null, out stuck);
            said = Told(late.Look(At(50, Way(80, true))));
            Check(said == "after all| infantry: 80 of 100 men got to the left wall after all, nobody fell on the way.", "most of them do: told at once (" + said + ")");
            int up2 = 0;
            late = Stuck(n => true, out stuck);
            bool foot = late.Look(At(50, Way(60, true)), null, n => true, null, n => up2).Count == 0 && late.Look(At(65, Way(60, true)), null, n => true, null, n => up2).Count == 0;
            up2 = 22;
            late.Look(At(70, Way(60)), null, n => true, null, n => up2);
            said = Told(late.Look(At(80, Way(60)), null, n => true, null, n => up2));
            string won = late.Won("infantry", At(120, Way(30)))?.Text;
            Check(foot && said.StartsWith("after all| infantry: 22 of 100 men got to the left wall after all") && won == "infantry holds the left wall: 30 of 100 men, nobody fell on the way.", "a storm: who waits at the ladder's foot isn't up, and that they have won is told besides (" + said + " / " + won + ")");
            late = Stuck(n => true, out stuck);
            won = late.Won("infantry", At(60, Way(30)))?.Text;
            Check(won.StartsWith("infantry holds the left wall after all: 30 of 100 men") && Stuck(null, out stuck).NoWay("infantry", "the ladder is destroyed", At(60, Way(0))) == null, "won before that was told; and a second reason why they can't is none (" + won + ")");

            // no way leads there any more: told, and then once more of those who stand up there (Dec 27)
            var cut = new BattleArrivals();
            cut.Sent("infantry", "1", "left wall", new double[] { 30, 0 }, At(0, Way(0)));
            string noWay = cut.NoWay("infantry", "the ladder is destroyed", At(20, Way(0)))?.Text;
            bool none = cut.Look(At(25, Way(0)), null, null, null, n => 12).Count == 0 && cut.Look(At(30, Way(0)), null, null, null, n => 12).Count == 0;
            said = Told(cut.Look(At(36, Way(0)), null, null, null, n => 12));
            Check(noWay.StartsWith("infantry can't get to the left wall: the ladder is destroyed") && none && said == "after all| infantry: 12 of 100 men got to the left wall after all, nobody fell on the way." && cut.Look(At(60, Way(0)), null, null, null, n => 40).Count == 0,
                  "no way is left, and twelve stand up there: told once, by who is at the side's own place (" + said + ")");
            cut = new BattleArrivals();
            cut.Sent("infantry", "1", "left wall", new double[] { 30, 0 }, At(0, Way(0)));
            cut.NoWay("infantry", "the ladder is destroyed", At(20, Way(0)));
            cut.Over("infantry");
            Check(cut.Look(At(40, Way(0)), null, null, null, n => 12).Count == 0, "ordered anew since: nothing more of it");
            // holding a side goes to and fro: standing behind it is not having got to the wall
            var hold = new BattleArrivals();
            hold.Sent("infantry", "h", "left wall", new double[] { 30, 0 }, At(0, Way(0)));
            hold.Look(At(0, Way(0)));
            stuck = Told(hold.Look(At(41, Way(0))));
            hold.Sent("infantry", "h", "behind the left wall", new double[] { 10, 0 }, At(80, Way(100, true)));
            bool behindIt = hold.Look(At(81, Way(100, true))).Count == 0 && hold.Look(At(95, Way(100, true))).Count == 0;
            hold.Sent("infantry", "h", "left wall", new double[] { 30, 0 }, At(100, Way(0)));
            said = Told(hold.Look(At(120, Way(100, true))));
            Check(stuck.StartsWith("stuck|") && behindIt && said == "after all| infantry: 100 men got to the left wall after all, nobody fell on the way.", "stuck on the way up, then back behind the wall: only the wall counts (" + said + ")");
            // the other formation has gone on meanwhile, and a place with little ground
            var beside = new BattleArrivals();
            BattleFormation ahead(double x) => new BattleFormation { Name = "archers 2", Kind = "archers", Men = 80, At = new double[] { x, 0 } };
            beside.Sent("infantry", "1", BattleArrivals.Called(behind), new double[] { 30, 0 }, At(0, Way(0), ahead(40)), behind.Of);
            beside.Look(At(0, Way(0), ahead(40)));
            stuck = Told(beside.Look(At(41, Way(0), ahead(40))));
            said = Told(beside.Look(At(50, Way(90, true), ahead(90))));
            Check(stuck.EndsWith("nobody fell.") && said.EndsWith("after all, nobody fell on the way; archers 2 has gone on since."), "after all, and the other one has gone on since (" + said + ")");
            BattleFormation tight = Way(20, true); tight.Room = 20;
            late = Stuck(null, out stuck);
            said = Told(late.Look(At(50, tight)));
            Check(said == "after all| infantry: 20 of 100 men got to the left wall after all, there is no ground for more, nobody fell on the way.", "a full place is told as one (" + said + ")");
            a = new BattleArrivals();
            a.Sent("archers 3", "1", "along the left wall", new double[] { 50, 0 }, At(0, Row(108)));
            BattleFormation plain = Row(108); plain.There = 80; plain.Arrived = true;
            said = Told(a.Look(At(5, plain)));
            Check(said.StartsWith("arrived| archers 3: at its line along the left wall, 80 of 108 men"), "a line whose places aren't known is a line all the same (" + said + ")");

            // what the second fresh reader found (Dec 27)
            hold = new BattleArrivals();
            hold.Sent("infantry", "h", "behind the left wall", new double[] { 10, 0 }, At(0, Way(0)));
            hold.Look(At(0, Way(0)));
            stuck = Told(hold.Look(At(41, Way(0))));
            hold.Sent("infantry", "h", "left wall", new double[] { 30, 0 }, At(60, Way(0)));
            said = Told(hold.Look(At(70, Way(90, true))));
            Check(stuck.Contains("can't get to behind the left wall") && said.StartsWith("arrived| infantry: at the left wall, 90 of 100 men"), "they couldn't get behind the side, and stand on its wall later: told as an arrival there (" + said + ")");
            cut = new BattleArrivals();
            cut.Sent("infantry", "1", "left wall", new double[] { 30, 0 }, At(0, Way(0)));
            cut.Look(At(0, Way(0)));
            cut.Look(At(41, Way(0)), null, n => true, null, n => 0);
            cut.Look(At(50, Way(0)), null, n => true, null, n => 12);
            said = Told(cut.Look(At(61, Way(0)), null, n => true, null, n => 12));
            string second = cut.NoWay("infantry", "the ladder is destroyed", At(70, Way(0)))?.Text;
            Check(said.StartsWith("after all| infantry: 12 of 100") && second != null && cut.Look(At(75, Way(0)), null, null, null, n => 12).Count + cut.Look(At(90, Way(0)), null, null, null, n => 12).Count == 0, "the same twelve aren't told a second time when the ladder breaks (" + said + " / " + second + ")");
            late = Stuck(null, out stuck);
            string reached = late.Reached("infantry", At(50, Way(6)))?.Text;
            Check(reached == "infantry: 6 of 100 men got to the left wall after all, nobody fell on the way." && late.Reached("infantry", At(51, Way(6))) == null && new BattleArrivals().Reached("infantry", At(1, Way(6))) == null, "a march that counts as over with a handful up there says so, once, and only when they had been told as stuck (" + reached + ")");
            var fro = new BattleArrivals();
            fro.Sent("archers", "r", "the place it was sent to", new double[] { 30, 0 }, At(0, Way(0)));
            BattleFormation shooters() { BattleFormation f = Way(90, true); f.Name = "archers"; return f; }
            int first1 = fro.Look(At(5, shooters())).Count;
            fro.Rests("archers");
            fro.Sent("archers", "r", "the place it was sent to", new double[] { 60, 0 }, At(20, shooters()));
            int again1 = fro.Look(At(25, shooters())).Count;
            fro.Sent("archers", "s", "the place it was sent to", new double[] { 60, 0 }, At(30, shooters()));
            Check(first1 == 1 && again1 == 0 && fro.Look(At(35, shooters())).Count == 1, "an order that goes to and fro tells its arrival once, another order anew");
            fro = new BattleArrivals();
            fro.Sent("archers", "r", "spot 2", new double[] { 30, 0 }, At(0, Way(0)));
            fro.Rests("archers");
            fro.Sent("archers", "r", "spot 2", new double[] { 30, 0 }, At(20, shooters()));
            Check(fro.Look(At(25, shooters())).Count == 1, "one that hadn't got there yet is still told");
            fro = new BattleArrivals();
            BattleFormation few() { BattleFormation f = Way(34, false, true); f.Name = "archers"; return f; }
            fro.Sent("archers", "r", "spot 2", new double[] { 30, 0 }, At(0, Way(0)));
            int partly = fro.Look(At(20, few())).Count;
            fro.Rests("archers");
            BattleFormation out1 = Way(0); out1.Name = "archers";
            int sortie = fro.Look(At(90, out1)).Count;
            fro.Sent("archers", "r", "spot 2", new double[] { 30, 0 }, At(100, few()));
            Check(partly == 1 && sortie == 0 && fro.Look(At(120, few())).Count == 0 && fro.Look(At(130, shooters())).Count == 1, "only some got there: told once, not after every sortie; that all have come is still told");

            // what the command center's reader found (Dec 27): metres have one name, and are still different places
            BattleFormation on(double x, int stand = 0, bool all = false) => new BattleFormation { Name = "archers", Men = 100, Fallen = 0, At = new double[] { x, 0 }, There = stand, Arrived = all, NoMore = false };
            fro = new BattleArrivals();
            fro.Sent("archers", "r", BattleArrivals.Metres, new double[] { 30, 0 }, At(0, on(0)));
            fro.Look(At(5, on(5)));
            fro.Rests("archers");
            fro.Sent("archers", "r", BattleArrivals.Metres, new double[] { 400, 0 }, At(20, on(10)));
            string far1 = "";
            for (int t = 30; t <= 180; t += 10) far1 += Told(fro.Look(At(t, on(10 + (t - 20) * 2))));
            said = Told(fro.Look(At(200, on(400, 90, true))));
            Check(far1 == "" && said.StartsWith("arrived| archers: at the place it was sent to, 90 of 100 men"), "a written order that goes somewhere else in metres is measured by where it goes now (" + far1 + " / " + said + ")");
            BattleFormation leader(double x) => new BattleFormation { Name = "archers 2", Kind = "archers", Men = 80, At = new double[] { x, 0 } };
            fro = new BattleArrivals();
            fro.Sent("archers", "r", BattleArrivals.Called(behind), new double[] { 30, 0 }, At(0, on(0), leader(40)), behind.Of);
            fro.Rests("archers");
            fro.Sent("archers", "r", BattleArrivals.Called(behind), new double[] { 190, 0 }, At(20, on(10), leader(200)), behind.Of);
            said = Told(fro.Look(At(90, on(190, 90, true), leader(200))));
            Check(said.StartsWith("arrived|") && !said.Contains("gone on since"), "sent beside the same formation anew, where it stands now: it hasn't gone on since (" + said + ")");
            // hold a side: that they can't get behind it is told once, however often a threat comes and goes
            hold = new BattleArrivals();
            hold.Sent("infantry", "h", "behind the left wall", new double[] { 10, 0 }, At(0, Way(0)));
            hold.Look(At(0, Way(0)));
            stuck = Told(hold.Look(At(41, Way(0))));
            hold.Sent("infantry", "h", "left wall", new double[] { 30, 0 }, At(60, Way(0)));
            hold.Look(At(61, Way(0)));
            hold.Sent("infantry", "h", "behind the left wall", new double[] { 10, 0 }, At(90, Way(0)));
            string twice1 = Told(hold.Look(At(91, Way(0)))) + Told(hold.Look(At(135, Way(0))));
            hold.Sent("infantry", "h", "left wall", new double[] { 30, 0 }, At(150, Way(0)));
            hold.Look(At(151, Way(0)));
            said = Told(hold.Look(At(195, Way(0))));
            Check(stuck.StartsWith("stuck| infantry can't get to behind the left wall") && twice1 == "" && said.StartsWith("stuck| infantry can't get to the left wall"), "hold a side: that they can't get behind it is told once, and the wall itself still is (" + twice1 + " / " + said + ")");

            // the line about a stop: my own words come before the advice, which the chat may cut
            string stop = BattleStops.Words(true, new BattleStop { Kind = "limit", Why = BattleStop.LimitReached }, false, null, "Your words \"archers to the hill\" got no answer.");
            string inChat = LieutenantBattleTalk.InChat(new LieutenantBattleTalk.Line { Kind = "told", Text = stop });
            Check(stop.StartsWith("Your lieutenant has stopped: " + BattleStop.LimitReached + ". Your words \"archers to the hill\" got no answer. Your men keep") && inChat.Contains("got no answer. Your men keep the orders they have"), "in the line about a stop my unanswered words stand before the advice, and the chat shows them (" + inChat + ")");

            // nothing is dropped without a word
            string Unused(string order, out string faults)
            {
                BattleAnswer r = BattleAnswers.Read("{\"orders\": [" + order.Replace('\'', '"') + "]}", true);
                faults = string.Join("; ", r.Faults);
                return r.Orders.Count == 0 ? "no order" : BattleUnused.Words(r.Orders[0], BattleWritten.Ours) ?? "";
            }
            Check(Unused("{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'shape': 'line', 'face': 'enemy', 'width': 30, 'shoot': false, 'why': 'x'}", out string f0) == "" && f0 == "", "an ordinary order has nothing idle in it (" + f0 + ")");
            said = Unused("{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'side': 'left', 'then': {'do': 'charge', 'whom': 'general'}}", out f0);
            Check(said == "\"side\" (left) means nothing for \"go\", and is left out; \"whom\" (general) means nothing for the next order, \"charge\", and is left out", "a side for a march, and in the next order too (" + said + ")");
            said = Unused("{'formation': 'infantry', 'do': 'storm', 'side': 'left', 'shape': 'wedge', 'width': 20}", out f0);
            Check(said == "\"shape\" (wedge), \"width\" (20 m) mean nothing for \"storm\", and are left out", "the steps of a storm choose shape and width (" + said + ")");
            said = Unused("{'formation': 'infantry', 'do': 'rules', 'order': 'go where a side is lost', 'at': 'yard', 'side': 'left'}", out f0);
            Check(said == "" && f0 == "", "a reserve has a use for a side (" + said + f0 + ")");
            Unused("{'formation': 'infantry', 'do': 'rules', 'order': 'go where a side is lost', 'at': 'yard', 'side': 'west', 'speed': 'slow'}", out f0);
            Check(f0 == "infantry: its \"side\" can't be read and is left out; infantry: an order has no part called \"speed\"", "a side that is none, and a word nobody knows (" + f0 + ")");
            Unused("{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'along': ['left wall'], 'settings': {'few': 3}}", out f0);
            Check(f0.Contains("\"along\" means nothing for \"go\"") && f0.Contains("\"settings\" mean nothing for \"go\""), "a line for a march (" + f0 + ")");
            // an edge is for a line only
            foreach (string order in new[] { "'do': 'go', 'at': [10, 0]", "'do': 'charge'", "'do': 'hold side', 'side': 'left'", "'do': 'rules', 'order': 'go where a side is lost', 'at': 'yard', 'side': 'left'" })
            {
                said = Unused("{'formation': 'infantry', " + order + ", 'edge': 'inner'}", out f0);
                Check(said == "" && f0.StartsWith("infantry: \"edge\" means nothing for \"") && f0.EndsWith("\" and is left out"), "an edge beside " + order.Replace('\'', ' ') + " is named to me (" + said + f0 + ")");
            }
            Check(Unused("{'formation': 'infantry', 'do': 'shape', 'along': ['left wall'], 'edge': 'inner'}", out f0) == "" && f0 == "", "and along a line it has its use (" + f0 + ")");
            // the question for a line
            BattleOrder asked = BattleLines.Asked(Newtonsoft.Json.Linq.JObject.Parse("{\"formation\": \"archers 3\", \"along\": \"left wall\", \"shape\": \"line\", \"then\": {\"do\": \"charge\"}}"), out f0);
            Check(f0 == null && asked.Do == "shape" && asked.Formation == "archers 3" && asked.Along.Single().Name == "left wall" && asked.Then == null, "a line that is only asked about is read as its order, without what comes next (" + f0 + ")");
            Check(BattleLines.Asked(null, out f0) == null && f0 != null && BattleLines.Asked(Newtonsoft.Json.Linq.JObject.Parse("{\"formation\": \"archers 3\", \"along\": [[10, 0]]}"), out f0) == null && f0.Contains("one point is no line"), "one that can't be read says why (" + f0 + ")");
            var book = new BattleMarkBook();
            var stood = Enumerable.Range(0, 200).Select(i => new double[] { i, 0, 5 }).ToList();
            var line1 = new BattleLineTold { Formation = "archers 3", Men = 200, Places = 200, CanShoot = 90, Length = 150, Stands = stood };
            book.Lined(asked, line1);
            book.Lined(asked, new BattleLineTold { Why = "no" });
            book.Show(new[] { "line 1" });
            List<double[]> flags = book.Flags();
            Check(line1.Name == "line 1" && book.Shown.Single().Name == "line 1" && book.Shown[0].Lines[1] == "all 200 men have a place, 90 of them can shoot from there.", "it gets a name and can be marked (" + string.Join(" / ", book.Shown.SelectMany(m => m.Lines)) + ")");
            Check(flags.Count == BattleMarkBook.FlagsMost && flags[0][0] == 0 && flags[flags.Count - 1][0] > 195, "with as many flags as may stand, from one end to the other (" + flags.Count + ")");
            Check(BattleSiegeOrders.Faults.Count() == 0, "our own siege orders have no fault (" + string.Join("; ", BattleSiegeOrders.Faults) + ")");
        }
    }
}
