using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.Common;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stj = System.Text.Json.Nodes;

namespace BattleTests
{
    /// <summary>
    /// The battle room's half of the unit battle-spots (ontology/units.yaml): the ground men can get to, the agent's question, the places found in the map's files, and the two tools.
    /// Written from the unit's entries and its contract alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract". The fields are small
    /// ones of my own, written as a map's files into a temporary folder and read back, so that heights and ground are what the reader makes of them. How good the found places are on
    /// a real castle, and how the answer reads, is for a reader; the sight lines themselves are the module's half.
    /// </summary>
    internal static class SpotChecks
    {
        private static string _root;
        private static int _folders;

        internal static void Run(string root)
        {
            _root = root;
            Program.Part("contract: heights at which men can stand", StandAt);
            Program.Part("battle-picture.can-get-there: pieces of ground", Pieces);
            Program.Part("battle-picture.can-get-there: a tenth of the largest", ATenth);
            Program.Part("contract: groups shut and joined", Groups);
            Program.Part("battle-spots.question: how it is read", ReadsFind);
            Program.Part("battle-spots.one-spot: how it is read", ReadsCheck);
            Program.Part("battle-spots.own-trouble: what can't be asked", CantBeAsked);
            Program.Part("battle-spots.told-sight: a hill", Hill);
            Program.Part("battle-spots.told-sight: a rampart and the yard behind it", Rampart);
            Program.Part("battle-spots.told-sight: high ground in between, and a pond", GapAndPond);
            Program.Part("battle-spots.question: hidden from others", Hidden);
            Program.Part("battle-spots.best-first: too small for the men", TooSmall);
            Program.Part("contract: how the found places lie", HowTheyLie);
            Program.Part("battle-spots.best-first: within bowshot", WithinBowshot);
            Program.Part("battle-spots.stands: which men look", MenWhoLook);
            Program.Part("battle-spots.on-the-field: the edge", FieldsEdge);
            Program.Part("battle-spots.one-spot: one place measured", OnePlace);
            Program.Part("battle-spots.in-a-siege: the wall's body and its arch", WallsBody);
            Program.Part("battle-spots.room-on-a-wall: up on it or down on the ground", RoomOnAWall);
            Program.Part("battle-spots.along-a-wall: aslant to the target", AlongAWall);
            Program.Part("contract: the two tools", ToolsList);
            Program.Part("battle-spots.question: what goes to the module", WhatGoesOut);
            Program.Part("battle-spots.one-spot: what goes to the module", WhatGoesOutForOne);
            Program.Part("battle-spots.on-the-field: the edge in a question", EdgeInTools);
            Program.Part("battle-spots.way-for-men: from where the way is looked for", WayForMen);
            Program.Part("contract: a breach's ground in a battle", BreachInBattle);
            Program.Part("battle-spots.told-sight: the answer's words", TheWords);
            Program.Part("battle-spots.width-asked: the width asked for, and the ground's own", WidthAsked);
            Program.Part("battle-picture.crossing-place: a crossing in a question for spots", AtACrossing);
            Program.Part("battle-spots.out-of-reach: told as such", OutOfReach);
            Program.Part("battle-spots.in-a-siege: told as such", InASiege);
            Program.Part("battle-spots.told-ground: what lies in front, and who has room", GroundInWords);
            Program.Part("battle-spots.lines-decide: which come first", LinesDecide);
            Program.Part("battle-spots.may-know: before the fight", BeforeTheFight);
            Program.Part("battle-spots.asks-most: how often", HowOften);
            Program.Part("battle-spots.asks-most: what counts", WhatCounts);
            Program.Part("battle-spots.spot: how long a name holds", NamesHold);
            Program.Part("battle-spots.own-trouble: when it goes wrong", GoesWrong);
        }

        // ---------------------------------------------------------------- the ground men can get to

        private static void StandAt()
        {
            // a floor of 20 by 20, a ramp beside it, and from its top a second floor that reaches back over the first, 6 m higher
            var g = new Mesh();
            g.Quad(0, 0, 10, 20, 1, 1);
            g.Quad(10, 0, 20, 20, 1, 1);
            g.Quad(20, 0, 30, 20, 1, 7);
            g.Quad(30, 0, 40, 20, 7, 7);
            g.Face(P(30, 20, 7), P(40, 20, 7), P(40, 30, 7), P(30, 30, 7));
            g.Face(P(30, 20, 7), P(30, 30, 7), P(10, 30, 7), P(10, 20, 7));
            g.Face(P(10, 20, 7), P(30, 20, 7), P(20, 10, 7));
            FieldMap map = g.ByHand();
            Check(Near(map.StandAt(5, 5), 1), "contract: one floor gives its height (" + Say(map.StandAt(5, 5)) + ")");
            Check(Near(map.StandAt(25, 5), 4), "contract: on a slope the height is that of the place, between the corners (" + Say(map.StandAt(25, 5)) + ")");
            Check(Near(map.StandAt(19, 17), 1, 7), "contract: two floors one above the other give both heights, the lowest first (" + Say(map.StandAt(19, 17)) + ")");
            Check(Near(map.StandAt(10, 5), 1), "contract: where two pieces meet the ground is there once, not twice (" + Say(map.StandAt(10, 5)) + ")");
            Check(map.StandAt(60, 60) != null && map.StandAt(60, 60).Count == 0, "contract: beside all ground there is nothing to stand on, and that is an empty list");
            var none = new FieldMap { X0 = 0, Y0 = 0, Step = 1, Nx = 2, Ny = 2, Walk = new byte[4] };
            Check(none.StandAt(1, 1) != null && none.StandAt(1, 1).Count == 0, "contract: a map without faces gives an empty list too");

            // the same ground through a map's own file, the upper floor listed first
            g.Turn();
            map = g.Read(0, 0, 40, 40);
            Check(map.Walk != null && Near(map.StandAt(5, 5), 1) && Near(map.StandAt(19, 17), 1, 7) && Near(map.StandAt(35, 25), 7), "contract: read from navmesh.bin it is the same, whatever the order of its faces (" + Say(map.StandAt(19, 17)) + "; " + map.Fault + ")");
        }

        private static void Pieces()
        {
            // the field, a corner of a yard no way leads to, and a way that joins it or not
            foreach (string way in new[] { "none", "an edge", "an edge with corners of its own", "a corner only", "an edge at another height" })
            {
                var g = new Mesh();
                g.Quad(0, 0, 100, 60, 0, 0);
                g.Quad(120, 0, 130, 10, 0, 0);
                if (way == "an edge") g.Quad(100, 0, 120, 10, 0, 0, leftTo: 60);
                if (way == "an edge with corners of its own") { g.Own = true; g.Quad(100, 0, 120, 10, 0, 0, leftTo: 60); g.Own = false; }
                if (way == "a corner only") g.Face(P(100, 60, 0), P(120, 10, 0), P(120, 20, 0));      // touches the field at [100, 60] and the corner piece at [120, 10]
                if (way == "an edge at another height") g.Quad(100, 0, 120, 10, 5, 5, leftTo: 60);
                bool joined = way == "an edge" || way == "an edge with corners of its own";
                FieldMap map = g.Read(0, 0, 140, 70);
                string what = way == "none" ? "a small piece that no way leads to" : "a small piece whose way touches the field in " + way;
                Check(Walks(map, 125, 5) == joined && map.StandAt(125, 5).Count == (joined ? 1 : 0), "battle-picture.can-get-there: " + what + (joined ? " counts" : " doesn't: nobody can stand there") + " (walk " + Walks(map, 125, 5) + ", stand " + Say(map.StandAt(125, 5)) + ")");
                Check(Walks(map, 50, 30) && map.StandAt(50, 30).Count == 1, "battle-picture.can-get-there: the field itself always counts, " + way);
                if (way == "none") Check(Math.Abs(map.Shut - 100) < 0.5, "contract: Shut holds its square metres (" + Num(map.Shut) + ", it is 100)");
                if (joined) Check(map.Shut < 0.5, "contract: and nothing when a way leads there, " + way + " (" + Num(map.Shut) + ")");
                Check((g.ByHand().StandAt(125, 5).Count == 1) == joined && Math.Abs(g.Shut - map.Shut) < 0.5, "contract: MapReach judges the same of a map made by hand, " + way + " (" + Num(g.Shut) + " square metres shut)");
            }

            // through a roofed passage: a chain of small pieces, each sharing an edge with the next
            var chain = new Mesh();
            chain.Quad(0, 0, 100, 60, 0, 0);
            chain.Face(P(100, 60, 0), P(100, 0, 0), P(110, 20, 1), P(110, 40, 1));
            chain.Face(P(110, 40, 1), P(110, 20, 1), P(120, 20, 1), P(120, 40, 1));
            chain.Face(P(120, 40, 1), P(120, 20, 1), P(130, 20, 0), P(130, 40, 0));
            FieldMap through = chain.Read(0, 0, 140, 70);
            Check(Walks(through, 128, 30) && through.Shut < 0.5, "recorder.under-a-roof: ground at the end of a passage counts, however many pieces the way has (" + Num(through.Shut) + " square metres shut)");
        }

        private static void ATenth()
        {
            // the largest is one single face of 10,000 square metres; the other lies apart and is cut into forty
            foreach ((double wide, bool counts, string what) in new[] { (40.0, true, "just a tenth of the largest"), (39.6, false, "a little less than a tenth"), (80.0, true, "a fifth") })
            {
                var g = new Mesh();
                g.Quad(0, 0, 100, 100, 0, 0);
                for (int i = 0; i < 40; i++) g.Quad(120 + wide * i / 40, 0, 120 + wide * (i + 1) / 40, 25, 0, 0);
                FieldMap map = g.Read(0, 0, 210, 110);
                Check(Walks(map, 135, 10) == counts && map.StandAt(135.3, 10).Count == (counts ? 1 : 0) && Walks(map, 50, 50), "battle-picture.can-get-there: a second piece " + what + (counts ? " counts" : " doesn't count") + " (" + Num(wide * 25) + " of 10,000 square metres; walk " + Walks(map, 135, 10) + ")");
                Check(Math.Abs(map.Shut - (counts ? 0 : wide * 25)) < 1, "contract: Shut holds what is left out and no more, " + what + " (" + Num(map.Shut) + ")");
            }
        }

        private static void Groups()
        {
            // the field, a breach's rubble of group 7 that touches nothing, and a passage of group 5 with a room behind it
            var g = new Mesh();
            g.Quad(0, 0, 100, 60, 0, 0);
            g.Quad(110, 40, 120, 50, 0, 0, group: 7);
            g.Quad(100, 0, 110, 10, 0, 0, group: 5, leftTo: 60);
            g.Quad(110, 0, 125, 10, 0, 0);
            g.Quad(120, 40, 130, 50, 0, 0);      // a piece that touches nothing but the rubble
            FieldMap With(int[] closed, int[] joined) => g.Read(0, 0, 130, 70, closed, joined);
            FieldMap plain = With(null, null), open = With(null, new[] { 7 }), shut = With(new[] { 7 }, new[] { 7 }), other = With(null, new[] { 3 }), passage = With(new[] { 5 }, null);
            Check(!Walks(plain, 115, 45) && plain.StandAt(115, 45).Count == 0, "contract: a breach's ground that no edge joins to the field doesn't count by itself");
            Check(Walks(open, 115, 45) && open.StandAt(115, 45).Count == 1, "contract: it does when the breach is open and its group comes in 'joined' (" + Say(open.StandAt(115, 45)) + ")");
            Check(!Walks(other, 115, 45), "contract: but not when another group does");
            Check(Walks(open, 125, 45) && !Walks(plain, 125, 45) && !Walks(shut, 125, 45), "contract: ground that hangs together with the joined rubble and with nothing else counts with it, and only then (open " + Walks(open, 125, 45) + ", not joined " + Walks(plain, 125, 45) + ", shut " + Walks(shut, 125, 45) + ")");
            Check(Math.Abs(plain.Shut - 200) < 0.5 && open.Shut < 0.5, "contract: Shut holds the rubble and that piece while nothing joins them, and neither when it is joined (" + Num(plain.Shut) + ", " + Num(open.Shut) + ")");
            Check(Math.Abs(passage.Shut - 350) < 0.5 && Math.Abs(shut.Shut - 100) < 0.5, "contract: a closed group's own ground isn't in Shut, but what is reached only through it is (" + Num(passage.Shut) + ", " + Num(shut.Shut) + ")");
            FieldMap hand = g.ByHand(new[] { 7 });
            Check(hand.StandAt(115, 45).Count == 1 && hand.StandAt(125, 45).Count == 1 && g.ByHand().StandAt(115, 45).Count == 0, "contract: MapReach judges the same of joined groups");
            Check(!Walks(shut, 115, 45) && shut.StandAt(115, 45).Count == 0, "contract: a group that is shut doesn't count, also when it stands among the joined ones");
            Check(Walks(plain, 118, 5) && plain.StandAt(118, 5).Count == 1, "battle-picture.can-get-there: the room behind an open passage counts");
            Check(!Walks(passage, 105, 5) && !Walks(passage, 118, 5) && passage.StandAt(118, 5).Count == 0, "battle-picture.can-get-there: with the passage shut neither it nor the room behind it does (passage " + Walks(passage, 105, 5) + ", room " + Walks(passage, 118, 5) + ")");
        }

        // ---------------------------------------------------------------- the question as the agent writes it

        private static SpotAsk Read(string tool, string json, out string fault) => SpotAsk.Read(tool, json == null ? null : JObject.Parse(json), out fault);

        private static void ReadsFind()
        {
            SpotAsk a = Read("find_spots", "{\"around\": [40, -12.5], \"within\": 80, \"see\": [\"their infantry\", [60, 0]], \"hidden_from\": [\"their archers\", \"left wall\", [10, 20], \"spot 2\"], \"for\": \"archers 2\", \"men\": 90, \"width\": 33.5}", out string fault);
            Check(a != null && fault == null, "battle-spots.question: a whole question is taken (" + fault + ")");
            if (a == null) return;
            Check(!a.One && Same(a.At, "[40, -12.5]") && a.Within == 80, "contract: around and within are what was asked (" + a.At?.ToString(Formatting.None) + ", " + Num(a.Within) + ")");
            Check(All(a.See, "\"their infantry\"", "[60, 0]"), "contract: see holds both, in their order (" + Say(a.See) + ")");
            Check(All(a.Hidden, "\"their archers\"", "\"left wall\"", "[10, 20]", "\"spot 2\""), "contract: hidden_from holds up to four, in their order (" + Say(a.Hidden) + ")");
            Check(a.For == "archers 2" && a.Men == 90 && a.Width == 33.5, "contract: for, men and width are what was asked (" + a.For + ", " + a.Men + ", " + a.Width + ")");

            a = Read("find_spots", "{\"around\": \"archers\", \"see\": \"their infantry\", \"for\": \"archers\"}", out fault);
            Check(a != null && fault == null && a.Within == 60, "battle-spots.within: without a distance it looks 60 m round (" + (a == null ? fault : Num(a.Within)) + ")");
            Check(a != null && Same(a.At, "\"archers\"") && All(a.See, "\"their infantry\"") && a.Men == null && a.Width == null && (a.Hidden == null || a.Hidden.Count == 0) && a.Face == null, "contract: what is left out stays unsaid, and one thing alone to see is a list of one (" + Say(a?.See) + ")");
            a = Read("find_spots", "{\"around\": [0, 0], \"see\": [60, 0], \"hidden_from\": \"their archers\", \"men\": 50}", out fault);
            Check(a != null && fault == null && All(a.See, "[60, 0]") && All(a.Hidden, "\"their archers\""), "contract: a place alone is one place, not two things (" + (a == null ? fault : Say(a.See)) + ")");
            Check(a != null && a.For == null && a.Men == 50, "contract: the number of men is enough without 'for'");

            // limits: beyond them a question is refused in words or held to them, never taken as it is
            foreach ((string within, bool allowed) in new[] { ("10", true), ("200", true), ("9", false), ("201", false), ("-60", false), ("100000", false) })
            {
                a = Read("find_spots", "{\"around\": [0, 0], \"within\": " + within + ", \"see\": [60, 0], \"men\": 50}", out fault);
                Check(allowed ? a != null && fault == null && Num(a.Within) == within : !string.IsNullOrWhiteSpace(fault) || a != null && a.Within >= 10 && a.Within <= 200, "battle-spots.within: " + within + " m " + (allowed ? "is allowed" : "isn't: refused in words, or brought within 10 to 200") + " (" + (fault ?? Num(a.Within)) + ")");
            }
            a = Read("find_spots", "{\"around\": [0, 0], \"see\": [\"a\", \"b\", \"c\"], \"hidden_from\": [\"a\", \"b\", \"c\", \"d\"], \"men\": 50}", out fault);
            Check(a != null && fault == null && a.See.Count == 3 && a.Hidden.Count == 4, "contract: three things to see and four to hide from are allowed (" + fault + ")");
            a = Read("find_spots", "{\"around\": [0, 0], \"see\": [\"a\", \"b\", \"c\", \"d\"], \"men\": 50}", out fault);
            Check(!string.IsNullOrWhiteSpace(fault) || a != null && a.See.Count <= 3, "contract: a fourth thing to see isn't (" + (fault ?? Say(a?.See)) + ")");
            a = Read("find_spots", "{\"around\": [0, 0], \"see\": \"a\", \"hidden_from\": [\"a\", \"b\", \"c\", \"d\", \"e\"], \"men\": 50}", out fault);
            Check(!string.IsNullOrWhiteSpace(fault) || a != null && a.Hidden.Count <= 4, "contract: nor a fifth to hide from (" + (fault ?? Say(a?.Hidden)) + ")");
        }

        private static void ReadsCheck()
        {
            SpotAsk a = Read("check_spot", "{\"at\": [12, 30], \"face\": [0, -1], \"see\": \"their infantry\", \"hidden_from\": [\"their archers\"], \"for\": \"archers\", \"width\": 20}", out string fault);
            Check(a != null && fault == null && a.One && Same(a.At, "[12, 30]"), "battle-spots.one-spot: one place is asked about by check_spot (" + (fault ?? a?.At?.ToString(Formatting.None)) + ")");
            Check(a?.Face != null && a.Face.Length == 2 && Math.Abs(a.Face[0]) < 1e-6 && a.Face[1] < 0, "contract: with the direction it shall face (" + Say(a?.Face) + ")");
            Check(a != null && All(a.See, "\"their infantry\"") && All(a.Hidden, "\"their archers\"") && a.For == "archers" && a.Width == 20, "contract: and the rest as in the other question");
            a = Read("check_spot", "{\"at\": \"archers\", \"see\": [30, 5], \"for\": \"archers\"}", out fault);
            Check(a != null && fault == null && a.One && Same(a.At, "\"archers\"") && a.Face == null, "battle-spots.one-spot: or about one of its formations as it stands, and without a direction none is made up here (" + fault + ")");
        }

        private static void CantBeAsked()
        {
            foreach ((string tool, string json, string what) in new[]
            {
                ("find_spots", "{\"see\": \"their infantry\", \"men\": 50}", "without a place to look round"),
                ("find_spots", "{\"around\": [0, 0], \"men\": 50}", "without anything to see"),
                ("find_spots", "{\"around\": [0, 0], \"see\": [], \"men\": 50}", "with an empty list to see"),
                ("find_spots", "{\"around\": [0, 0], \"see\": \"their infantry\"}", "without 'for' and without 'men'"),
                ("find_spots", "{\"around\": [0, 0], \"see\": \"their infantry\", \"men\": 0}", "for no men at all"),
                ("find_spots", "{\"around\": [0, 0], \"see\": \"their infantry\", \"men\": -20}", "for fewer than none"),
                ("find_spots", "{}", "with nothing in it"),
                ("find_spots", null, "without any fields"),
                ("check_spot", "{\"see\": \"their infantry\", \"men\": 50}", "about one place, without the place"),
                ("check_spot", "{\"at\": [0, 0], \"men\": 50}", "about one place, without anything to see"),
                ("check_spot", "{\"at\": [0, 0], \"see\": \"their infantry\"}", "about one place, without 'for' and without 'men'"),
                ("check_spot", null, "about one place, without any fields")
            })
                Program.Part("battle-spots.own-trouble: a question " + what, () =>
                {
                    Read(tool, json, out string fault);
                    Check(!string.IsNullOrWhiteSpace(fault), "battle-spots.own-trouble: a question " + what + " is refused in words (" + fault + ")");
                });

            // whatever stands in a field: a fault or a question, never an error
            string[] odd = { "null", "true", "5", "-1", "1e400", "\"\"", "\"  \"", "\"x\"", "[]", "[1]", "[1, 2, 3]", "[null, null]", "[\"a\", 2]", "[[1, 2], [3]]", "{}", "{\"behind\": \"infantry\", \"by\": 40}", "[{}]", "[[[]]]", "\"NaN\"" };
            var threw = new List<string>();
            var silent = new List<string>();
            foreach (string tool in new[] { "find_spots", "check_spot" })
                foreach (string field in new[] { "around", "at", "within", "see", "hidden_from", "for", "men", "width", "face" })
                    foreach (string value in odd)
                    {
                        var q = JObject.Parse("{\"see\": \"their infantry\", \"for\": \"archers\"}");
                        q[tool == "find_spots" ? "around" : "at"] = new JArray(0, 0);
                        try { q[field] = JToken.Parse(value); }
                        catch (Exception e) when (e is JsonException || e is OverflowException) { continue; }
                        try
                        {
                            SpotAsk a = SpotAsk.Read(tool, q, out string fault);
                            if (a == null && string.IsNullOrWhiteSpace(fault)) silent.Add(tool + " " + field + ": " + value);
                        }
                        catch (Exception e) { threw.Add(tool + " " + field + ": " + value + " (" + e.GetType().Name + ")"); }
                    }
            Check(threw.Count == 0, "battle-spots.own-trouble: nothing the agent writes makes the reading fail (" + (threw.Count == 0 ? odd.Length + " odd values in each field" : string.Join("; ", threw.Take(5))) + ")");
            Check(silent.Count == 0, "battle-spots.own-trouble: and what isn't taken is refused with a reason (" + (silent.Count == 0 ? "each" : string.Join("; ", silent.Take(5))) + ")");
        }

        // ---------------------------------------------------------------- places found in the map's files

        /// <summary>Metres from man to man in a rank, and from rank to rank.</summary>
        private const double Gap = 1.5;

        /// <summary>Five men in a row, on the ground.</summary>
        private static List<double[]> Five(double x, double y) => Enumerable.Range(-2, 5).Select(i => P(x, y + i * 3.0, 0)).ToList();

        /// <summary>One question to the finder, and what holds for every answer whatever the field: inside the circle, on ground men can get to, best first.</summary>
        private static List<Candidate> Find(FieldMap map, double x, double y, double within, List<double[]> see, List<double[]> hidden, int men, double width, SpotLimits limits = null)
            => FindFrom(map, x, y, within, see, hidden == null ? new List<List<double[]>>() : new List<List<double[]>> { hidden }, men, width, limits);

        private static List<Candidate> FindFrom(FieldMap map, double x, double y, double within, List<double[]> see, List<List<double[]>> hidden, int men, double width, SpotLimits limits)
        {
            List<Candidate> found = SpotFinder.Find(map, new[] { x, y }, within, new List<List<double[]>> { see }, hidden, men, width, Gap, Gap, 24, out _, limits);
            string where = "circle of " + Num(within) + " m round [" + Num(x) + ", " + Num(y) + "], " + men + " men";
            string[] outside = found.Where(c => Far(c.At, x, y) > within + 0.5).Select(c => Say(c.At)).ToArray();
            if (outside.Length > 0) Check(false, "contract: every place lies in the circle asked for, " + where + " (outside: " + string.Join("; ", outside) + ")");
            string[] floating = found.SelectMany(c => c.Stands.Append(c.At)).Where(s => !map.StandAt(s[0], s[1]).Any(h => Math.Abs(h - s[2]) < 0.6)).Select(s => Say(s)).ToArray();
            if (floating.Length > 0) Check(false, "battle-spots.told-ground: every place and every man's stand is on ground men can get to, " + where + " (not: " + string.Join("; ", floating.Take(4)) + ")");
            int full = found.TakeWhile(c => c.Room >= men).Count(), near = found.Take(full).TakeWhile(c => c.InReach).Count();
            if (!(found.Skip(full).All(c => c.Room < men) && found.Take(full).Skip(near).All(c => !c.InReach) && Falls(found.Take(near)) && Falls(found.Take(full).Skip(near))))
                Check(false, "battle-spots.best-first: those with room for all come first, of them those with something in reach, and then the best of them foremost, " + where + " (" + string.Join("; ", found.Take(8).Select(c => c.Room + " men, " + (c.InReach ? "in reach, " : "only seen, ") + Num(Math.Round(c.Score, 3)))) + ")");
            return found;
        }

        /// <summary>What a question brings beside the map: how far its own men shoot, how far each of those it hides from does (0: nothing to shoot), and what lies on the field.</summary>
        private static SpotLimits Limits(double range = 0, double[] reach = null, Func<double, double, bool> field = null, bool walls = false) => new SpotLimits { Range = range, Reach = reach?.ToList(), Field = field, Walls = walls };

        private static bool Falls(IEnumerable<Candidate> some)
        {
            double was = double.PositiveInfinity;
            foreach (Candidate c in some) { if (c.Score > was + 1e-9) return false; was = c.Score; }
            return true;
        }

        /// <summary>A bank 4 m high between the circle and the target, and a hill of 10 m in the circle, from which one sees over it. Its slopes can be shut off, but for a path.</summary>
        private static Land HillLand(double hillY, bool cutOff = false, bool path = false)
        {
            double From(double x, double y) => Math.Max(Math.Abs(x - 100), Math.Abs(y - hillY));
            return new Land { Height = (x, y) => Math.Max(Slope(Math.Abs(x - 150), 4, 8, 4), Slope(From(x, y), 12, 28, 10)), Walk = (x, y) => !cutOff || From(x, y) < 12 || From(x, y) > 28 || path && Math.Abs(y - hillY) < 4 && x < 100 };
        }

        private static void Hill()
        {
            List<double[]> target = Five(200, 100);
            foreach (double hillY in new[] { 124.0, 76.0 })
            {
                List<Candidate> found = Find(HillLand(hillY).Read(), 100, 100, 40, target, null, 20, 15);
                Check(found.Count > 0 && found[0].At[2] >= 5 && Math.Abs(found[0].At[1] - hillY) <= 28, "battle-spots.told-sight: behind a bank the hill is the best place, for only from there one sees over it, hill at " + Num(hillY) + " (" + Best(found) + ")");
            }
            // the same hill, but no way leads up
            List<Candidate> without = Find(HillLand(124, cutOff: true).Read(), 100, 100, 40, target, null, 20, 15), with = Find(HillLand(124, cutOff: true, path: true).Read(), 100, 100, 40, target, null, 20, 15);
            Check(without.All(c => c.At[2] < 5 && c.Stands.All(s => s[2] < 5)), "battle-picture.can-get-there: a hilltop no way leads to is no place, however good the view (" + Best(without) + ")");
            Check(with.Count > 0 && with[0].At[2] >= 5, "battle-picture.can-get-there: with a path up it is the best one (" + Best(with) + ")");
        }

        /// <summary>A yard, a rampart 8 m high with a way along its top, and the open field beyond; a ramp leads up, or none does.</summary>
        private static Land RampartLand(bool ramp)
        {
            bool OnRamp(double x, double y) => ramp && x >= 112 && x <= 144 && y >= 40 && y <= 48;
            return new Land { Height = (x, y) => x >= 144 && x <= 152 ? 8 : OnRamp(x, y) ? (x - 112) / 4 : 0, Walk = (x, y) => x < 140 && !(ramp && x > 112 && y > 36 && y < 52) || x > 144 && x < 152 || x > 156 || OnRamp(x, y) };
        }

        private static void Rampart()
        {
            List<double[]> outside = Five(200, 160);
            List<Candidate> found = Find(RampartLand(true).Read(), 140, 160, 15, outside, null, 20, 15);
            Check(found.Count > 0 && Math.Abs(found[0].At[2] - 8) < 0.6, "battle-spots.told-sight: men who shall see over a rampart stand on it, not in the yard behind it (" + Best(found) + ")");
            Check(found.Count > 0 && found[0].Room >= 20 && found[0].Stands.All(s => Math.Abs(s[2] - 8) < 0.6 && s[0] >= 143.9 && s[0] <= 152.1), "contract: and all of its stands lie on the rampart, none in the air beside it (" + (found.Count == 0 ? "" : string.Join(" ", found[0].Stands.Select(s => Say(s)))) + ")");
            found = Find(RampartLand(false).Read(), 140, 160, 15, outside, null, 20, 15);
            Check(found.All(c => c.At[2] < 4 && c.Stands.All(s => s[2] < 4)), "battle-picture.can-get-there: without a ramp nobody is sent onto it (" + Best(found) + ")");
        }

        /// <summary>A long bank 4 m high with one gap, through which the target can be seen; in front of the gap a pond, or none.</summary>
        private static Land GapLand(double gapY, bool pond) => new Land
        {
            Height = (x, y) => Math.Abs(y - gapY) < 8 ? 0 : Slope(Math.Abs(x - 150), 4, 8, 4),
            Walk = (x, y) => !(pond && x > 56 && x < 144 && Math.Abs(y - gapY) < 24)
        };

        private static void GapAndPond()
        {
            foreach (double gapY in new[] { 112.0, 88.0 })
            {
                List<double[]> target = Five(200, gapY);
                List<Candidate> found = Find(GapLand(gapY, false).Read(), 100, 100, 40, target, null, 20, 8);
                Check(found.Count > 0 && Math.Abs(found[0].At[1] - gapY) < 20, "battle-spots.told-sight: high ground in between hides the target, so the best place lies before the gap, gap at " + Num(gapY) + " (" + Best(found) + ")");
                found = Find(GapLand(gapY, true).Read(), 100, 100, 40, target, null, 20, 8);
                string[] wet = found.SelectMany(c => c.Stands.Append(c.At)).Where(s => s[0] > 56 && s[0] < 144 && Math.Abs(s[1] - gapY) < 24).Select(s => Say(s)).ToArray();
                Check(wet.Length == 0, "battle-spots.told-ground: with a pond there, where nobody can walk, no man is put into it (" + (wet.Length == 0 ? Best(found) : string.Join("; ", wet.Take(4))) + ")");
            }
        }

        private static void Hidden()
        {
            // a bank runs up the middle and ends before the target, which is seen from both sides of it alike
            FieldMap map = new Land { Height = (x, y) => Slope(Math.Max(Math.Abs(x - 160), Math.Max(80 - y, y - 184)), 4, 8, 6) }.Read();
            foreach ((string side, double enemy, int sign) in new[] { ("left", 60.0, 1), ("right", 260.0, -1) })
            {
                List<Candidate> found = Find(map, 160, 140, 40, Five(160, 230), Five(enemy, 140), 20, 10);
                Check(found.Count > 0 && (found[0].At[0] - 160) * sign > 4, "battle-spots.question: with others to hide from on the " + side + ", the best place lies on the other side of the bank (" + Best(found) + ")");
            }
        }

        private static void TooSmall()
        {
            // behind a mound, out of the others' sight, only one court of 20 by 20 m can be walked on; all the rest lies open to them
            bool Court(double x, double y) => x > 88 && x < 108 && y > 84 && y < 104;
            FieldMap map = new Land
            {
                Height = (x, y) => Slope(Math.Max(Math.Abs(x - 100) - 16, Math.Abs(y - 124)), 4, 8, 6),
                Walk = (x, y) => !(y < 136 && Math.Abs(x - 100) < 36 + 0.3 * Math.Max(0, 94 - y)) || Court(x, y) || x < 88 && x > 60 && y > 92 && y < 96
            }.Read();
            bool InCourt(Candidate c) => c.At[0] >= 87.9 && c.At[0] <= 108.1 && c.At[1] >= 83.9 && c.At[1] <= 104.1;
            List<double[]> target = Five(200, 94), others = Five(100, 240);
            List<Candidate> few = Find(map, 100, 94, 70, target, others, 30, 12), many = Find(map, 100, 94, 70, target, others, 300, 60);
            Check(few.Count > 0 && few[0].Room >= 30 && InCourt(few[0]), "battle-spots.best-first: thirty men find room in the hidden court, the best place (" + Best(few) + ")");
            Check(many.Count > 0 && many[0].Room >= 300 && !InCourt(many[0]), "battle-spots.best-first: three hundred don't, so for them a place with room for all comes first, though it is seen (" + Best(many) + ")");
            Candidate one = SpotFinder.At(map, 98, 94, 0, new[] { 1.0, 0.0 }, 300, 60, Gap, Gap), open = SpotFinder.At(map, 220, 200, 0, new[] { 1.0, 0.0 }, 300, 60, Gap, Gap);
            Check(one != null && one.Room > 0 && one.Room < 250 && open != null && open.Room >= 300, "battle-spots.told-ground: the court holds only some of three hundred men, the open field all of them (" + one?.Room + " and " + open?.Room + ")");
        }

        private static void HowTheyLie()
        {
            FieldMap flat = new Land().Read();
            foreach ((string way, double tx, double ty) in new[] { ("right", 300.0, 160.0), ("left", 20.0, 160.0), ("up", 160.0, 300.0) })
            {
                List<Candidate> found = Find(flat, 160, 160, 50, Five(tx, ty), null, 40, 24);
                string[] wrong = found.Where(c => Math.Abs(Far(c.Face, 0, 0) - 1) > 0.01 || Toward(c.Face, c.At, new[] { tx, ty }) < 0.9).Select(c => Say(c.At) + " faces " + Say(c.Face)).ToArray();
                Check(found.Count > 0 && wrong.Length == 0, "battle-spots.in-orders: each place faces what must be seen, here to the " + way + " of the map (" + (wrong.Length == 0 ? Say(found.FirstOrDefault()?.Face) : string.Join("; ", wrong.Take(3))) + ")");
            }

            // the block: 40 men in ranks behind a front of 24 m, so three ranks
            foreach (Candidate c in Find(flat, 160, 160, 50, Five(300, 160), null, 40, 24).Take(3))
            {
                const double deep = 3 * Gap;
                string[] off = c.Stands.Where(s =>
                {
                    double forward = (s[0] - c.At[0]) * c.Face[0] + (s[1] - c.At[1]) * c.Face[1], aside = Math.Abs((s[0] - c.At[0]) * c.Face[1] - (s[1] - c.At[1]) * c.Face[0]);
                    return aside > 12 + Gap || forward > deep / 2 + Gap || forward < -deep - Gap;
                }).Select(s => Say(s)).ToArray();
                Check(c.Stands.Count > 0 && off.Length == 0 && Math.Abs(c.Width - 24) <= Gap + 0.01 && c.Room >= 40, "contract: the stands lie in the block of 24 by 4.5 m that the men make there (" + c.Stands.Count + " stands, " + Num(c.Width) + " m wide, room for " + c.Room + (off.Length == 0 ? "" : ", outside: " + string.Join(" ", off)) + ")");
                Check(c.Stands.Count >= 2 && c.Stands.Max(s => Far(s, c.Stands[0][0], c.Stands[0][1])) > 5, "battle-spots.lines-decide: and are several men's places, not one");
            }

            // how close to each other
            List<Candidate> narrow = Find(flat, 160, 160, 60, Five(300, 160), null, 20, 8), wide = Find(flat, 160, 160, 60, Five(300, 160), null, 20, 60);
            Check(narrow.Count >= 3 && Closest(narrow) >= 9.99 && Closest(narrow) < 30, "contract: no two places lie closer than 10 m (" + narrow.Count + " places, the closest " + Num(Math.Round(Closest(narrow), 1)) + " m apart)");
            Check(wide.Count >= 2 && Closest(wide) >= 29.99, "contract: nor closer than half a front, here 30 m (" + wide.Count + " places, " + Num(Math.Round(Closest(wide), 1)) + " m)");

            // no more than asked for, and how many were looked at
            List<List<double[]>> see = new List<List<double[]>> { Five(300, 160) }, none = new List<List<double[]>>();
            foreach (int most in new[] { 1, 3 })
            {
                int n = SpotFinder.Find(flat, new[] { 160.0, 160 }, 60, see, none, 20, 8, Gap, Gap, most, out _).Count;
                Check(n == most, "contract: never more than asked for, and as many when there are enough: " + most + " (" + n + ")");
            }
            SpotFinder.Find(flat, new[] { 160.0, 160 }, 20, see, none, 20, 8, Gap, Gap, 24, out int few);
            List<Candidate> all = SpotFinder.Find(flat, new[] { 160.0, 160 }, 80, see, none, 20, 8, Gap, Gap, 24, out int lots);
            Check(few > 0 && lots > few && lots >= all.Count, "contract: it says at how many places it looked, more in a wider circle (" + few + " and " + lots + ")");

            // nowhere to stand
            FieldMap pond = new Land { Walk = (x, y) => Math.Abs(x - 160) > 60 || Math.Abs(y - 160) > 60 }.Read();
            Check(Find(pond, 160, 160, 30, Five(300, 160), null, 20, 8).Count == 0, "battle-spots.told-ground: where nobody can stand there is no place, and that is an empty list");
        }

        private static void WithinBowshot()
        {
            // a hill far from the target and open ground near it; then the same with a bank before the target, over which only the hill sees
            List<double[]> target = Five(230, 100);
            List<Candidate> open = null;
            foreach (double hillY in new[] { 124.0, 76.0 })
            {
                FieldMap Ground(bool bank) => new Land { Height = (x, y) => Math.Max(Slope(Math.Max(Math.Abs(x - 100), Math.Abs(y - hillY)), 12, 28, 14), bank ? Slope(Math.Abs(x - 190), 4, 8, 4) : 0) }.Read();
                open = Find(Ground(false), 120, 100, 45, target, null, 20, 12, Limits(80));
                List<Candidate> behind = Find(Ground(true), 120, 100, 45, target, null, 20, 12, Limits(80));
                Check(open.Count > 0 && Far(open[0].At, 230, 100) <= 80.5, "battle-spots.best-first: on open ground a near place comes before a higher one out of bowshot, hill at " + Num(hillY) + " (" + Best(open) + ", " + (open.Count == 0 ? "" : Num(Math.Round(Far(open[0].At, 230, 100)))) + " m from the target, bowshot 80)");
                Check(behind.Count > 0 && behind[0].At[2] >= 5 && Math.Abs(behind[0].At[1] - hillY) <= 28, "battle-spots.out-of-reach: but a target that is only seen counts a little: where nothing in bowshot sees it, the hill comes first, hill at " + Num(hillY) + " (" + Best(behind) + ")");
            }
            int lastIn = open.FindLastIndex(c => c.Room >= 20 && Far(c.At, 230, 100) < 72), firstOut = open.FindIndex(c => c.Room >= 20 && Far(c.At, 230, 100) > 90);
            Check(lastIn >= 0 && firstOut > lastIn, "battle-spots.out-of-reach: every place in bowshot comes before every one from which the target is only seen (last one in bowshot number " + (lastIn + 1) + ", first one out of it " + (firstOut + 1) + ", of " + open.Count + ")");

            Check(open.All(c => c.InReach == Far(c.At, 230, 100) < 80 || Math.Abs(Far(c.At, 230, 100) - 80) < 14), "contract: InReach says of each whether something of the target is in bowshot (" + open.Count(c => c.InReach) + " of " + open.Count + ")");

            // near the target the others shoot at it too, farther off they don't: as long as the men have something to shoot, the near place comes first all the same
            FieldMap bare = new Land().Read();
            List<Candidate> bows = Find(bare, 120, 100, 45, target, Five(200, 100), 20, 12, Limits(80, new[] { 60.0 })), none = Find(bare, 120, 100, 45, target, Five(200, 100), 20, 12, Limits(0, new[] { 60.0 }));
            Check(bows.Count > 0 && bows[0].InReach && Far(bows[0].At, 230, 100) < 86, "battle-spots.best-first: a place with the target in bowshot comes first, however exposed it is (" + Best(bows) + ")");
            Check(none.Count > 0 && none.All(c => c.InReach) && Far(none[0].At, 200, 100) > 60, "battle-spots.best-first: with nothing to shoot seeing alone counts, and then the place out of the others' bowshot comes first (" + Best(none) + ")");

            // the same for those it hides from: on open ground they see everything, but reach only so far
            FieldMap flat = new Land().Read();
            foreach ((string side, double enemy, int sign) in new[] { ("left", 60.0, 1), ("right", 140.0, -1) })
            {
                List<Candidate> found = Find(flat, 100, 160, 40, Five(100, 290), Five(enemy, 160), 20, 8, Limits(0, new[] { 60.0 }));
                Check(found.Count > 0 && Far(found[0].At, enemy, 160) > 60 && (found[0].At[0] - 100) * sign > 0, "battle-spots.best-first: of places they all see, one beyond their bowshot comes first, others on the " + side + " (" + Best(found) + ")");
            }
            // two of them, each with its own reach, in the order asked
            var both = new List<List<double[]>> { Five(60, 160), Five(140, 160) };
            foreach ((double left, double right, int sign) in new[] { (60.0, 1.0, 1), (1.0, 60.0, -1) })
            {
                List<Candidate> found = FindFrom(flat, 100, 160, 40, Five(100, 290), both, 20, 8, Limits(0, new[] { left, right }));
                Check(found.Count > 0 && (found[0].At[0] - 100) * sign > 0, "contract: each of those it hides from has its own reach, in the order asked: " + Num(left) + " m on the left and " + Num(right) + " m on the right (" + Best(found) + ")");
            }
        }

        private static void MenWhoLook()
        {
            FieldMap flat = new Land().Read();
            foreach (int men in new[] { 40, 120, 144, 150, 600 })
                foreach (double width in new[] { 24.0, 46.0, 90.0 }.Where(w => w <= men * Gap))
                    foreach (double[] face in new[] { new[] { 1.0, 0.0 }, new[] { -0.6, 0.8 } })
                    {
                        Candidate c = SpotFinder.At(flat, 160, 160, null, face, men, width, Gap, Gap);
                        // aside of the block's middle, and behind its foremost
                        List<(double aside, double back)> at = c.Stands.Select(s => ((s[0] - 160) * -face[1] + (s[1] - 160) * face[0], -((s[0] - 160) * face[0] + (s[1] - 160) * face[1]))).ToList();
                        double wide = at.Max(p => p.aside) - at.Min(p => p.aside), deep = at.Max(p => p.back) - at.Min(p => p.back), front = width, ranks = Math.Ceiling(men / Math.Floor(width / Gap));
                        string where = string.Join(" ", at.Select(p => "[" + Num(Math.Round(p.aside, 1)) + ", " + Num(Math.Round(p.back, 1)) + "]")), what = men + " men " + Num(width) + " m wide" + (face[0] == 1 ? "" : ", turned");
                        Check(c.Stands.Count <= 6 && c.Stands.Count >= 3 && at.Any(p => p.aside < -front / 4) && at.Any(p => p.aside > front / 4) && at.Any(p => Math.Abs(p.aside) < front / 4) && (ranks < 2 || deep >= 0.6 * (ranks - 1) * Gap),
                              "battle-spots.stands: up to six men look, left, middle and right, front and rear: " + what + " (aside and behind: " + where + ")");
                        var three = at.Take(3).ToList();
                        double least = Enumerable.Range(0, 3).SelectMany(i => Enumerable.Range(i + 1, 2 - i).Select(j => Math.Sqrt(Math.Pow(three[i].aside - three[j].aside, 2) + Math.Pow(three[i].back - three[j].back, 2)))).DefaultIfEmpty(0).Min();
                        Check(three.Count == 3 && least >= front / 5 && three.Max(p => p.aside) - three.Min(p => p.aside) >= front / 3, "contract: and the first three already lie apart: " + what + " (the closest two " + Num(Math.Round(least, 1)) + " m)");
                    }
            Check(SpotFinder.At(flat, 160, 160, null, new[] { 1.0, 0.0 }, 1, 2, Gap, Gap)?.Stands.Count == 1, "battle-spots.stands: one man alone looks once");
        }

        private static void FieldsEdge()
        {
            FieldMap flat = new Land().Read();
            bool Field(double x, double y) => x < 170;
            List<Candidate> all = Find(flat, 160, 160, 40, Five(300, 160), null, 40, 24, Limits(120)), inside = Find(flat, 160, 160, 40, Five(300, 160), null, 40, 24, Limits(120, null, Field));
            Check(all.Count > 0 && all[0].At[0] > 175, "battle-spots.on-the-field: where all is field, the best place lies near the target (" + Best(all) + ")");
            string[] beyond = inside.SelectMany(c => c.Stands.Append(c.At)).Where(s => s[0] >= 170).Select(s => Say(s)).ToArray();
            Check(inside.Count > 0 && beyond.Length == 0, "battle-spots.on-the-field: with the field's edge before it no place is found beyond the edge, and no man stands there (" + (beyond.Length == 0 ? Best(inside) : string.Join("; ", beyond.Take(4))) + ")");

            // one place just inside, its front running over the edge
            double[] up = { 0.0, 1.0 };
            Candidate whole = SpotFinder.At(flat, 166, 160, null, up, 40, 24, Gap, Gap), cut = SpotFinder.At(flat, 166, 160, null, up, 40, 24, Gap, Gap, Field), off = SpotFinder.At(flat, 180, 160, null, up, 40, 24, Gap, Gap, Field);
            Check(whole.Room >= 40 && cut != null && cut.Room > 0 && cut.Room < 34 && cut.Stands.All(s => s[0] < 170), "battle-spots.on-the-field: men beyond the edge have no room (" + whole.Room + " without the edge, " + cut?.Room + " with it)");
            Check(off == null || off.Room == 0, "battle-spots.on-the-field: a place beyond the edge holds nobody (" + (off == null ? "none" : "room for " + off.Room) + ")");
        }

        private static void OnePlace()
        {
            FieldMap rampart = RampartLand(true).Read(), closed = RampartLand(false).Read(), flat = new Land().Read();
            Candidate c = SpotFinder.At(flat, 160, 160, null, new[] { 0.0, 1.0 }, 40, 24, Gap, Gap);
            Check(c != null && Far(c.At, 160, 160) < 0.6 && Math.Abs(c.At[2]) < 0.6 && Far(c.Face, 0, 1) < 0.01 && c.Room >= 40 && c.Stands.Count > 0, "battle-spots.one-spot: a place on open ground is measured where it is and the way it was asked to face (" + (c == null ? "null" : Say(c.At) + " facing " + Say(c.Face) + ", room for " + c.Room) + ")");
            double[] east = { 1.0, 0.0 };
            Check(SpotFinder.At(rampart, 142, 160, null, east, 20, 10, Gap, Gap) == null, "contract: where nobody can stand it gives nothing");
            Check(SpotFinder.At(closed, 148, 160, null, east, 20, 10, Gap, Gap) == null && SpotFinder.At(rampart, 148, 160, null, east, 20, 10, Gap, Gap) != null, "battle-picture.can-get-there: nor on a rampart without a way up; with one it does");

            // a hall, a ramp beside it, and round about to an upper floor that lies over the hall
            var g = new Mesh();
            g.Quad(0, 0, 60, 60, 0, 0);
            g.Quad(60, 0, 100, 60, 0, 6);
            g.Quad(100, 0, 110, 60, 6, 6);
            g.Face(P(100, 60, 6), P(110, 60, 6), P(110, 70, 6), P(100, 70, 6));
            g.Face(P(100, 60, 6), P(100, 70, 6), P(0, 70, 6), P(0, 60, 6));
            g.Face(P(0, 60, 6), P(100, 60, 6), P(60, 0, 6), P(0, 0, 6));
            FieldMap two = g.ByHand();
            Candidate low = SpotFinder.At(two, 30, 30, 0, east, 20, 10, Gap, Gap), high = SpotFinder.At(two, 30, 30, 6, east, 20, 10, Gap, Gap);
            Check(low != null && high != null && Math.Abs(low.At[2]) < 0.1 && Math.Abs(high.At[2] - 6) < 0.1 && low.Stands.All(s => s[2] < 1) && high.Stands.All(s => s[2] > 5), "contract: of two floors the one at the height asked for is measured, with all its stands (" + low?.At[2] + " and " + high?.At[2] + ")");
            Candidate any = SpotFinder.At(two, 30, 30, null, east, 20, 10, Gap, Gap);
            Check(any != null && Math.Abs(any.At[2]) < 0.1, "contract: without a height it is the lowest floor (" + any?.At[2] + ")");
        }

        /// <summary>In a castle a man has room only where he stands as the middle of the front does, up on the wall or down on the ground: the ground isn't followed down a stair.</summary>
        private static void RoomOnAWall()
        {
            double[] east = { 1.0, 0.0 }, west = { -1.0, 0.0 };
            string Say2(Candidate c) => c == null ? "nothing" : "room for " + c.Room + ", men who look stand at " + string.Join(", ", c.Stands.Select(p => Num(Math.Round(p[2], 1))));
            // a stair 8 m wide and 32 long goes up from the yard at x 112 to the wall's walk, 8 m high, at x 144
            FieldMap stair = new Land { Floor = (x, y) => x <= 112 ? 0 : x >= 144 ? 8 : (x - 112) / 4, Walk = (x, y) => x < 112 || y > 280 && y < 288 || x > 144 && x < 152 }.Read();
            Candidate free = SpotFinder.At(stair, 147, 284, null, east, 80, 7, Gap, Gap), wall = SpotFinder.At(stair, 147, 284, null, east, 80, 7, Gap, Gap, null, true);
            Check(free != null && wall != null && wall.Room > 0 && wall.Room <= free.Room - 20, "battle-spots.room-on-a-wall: eighty men in a column on the wall's walk, with a stair to the yard behind them: in a castle those further down the stair have no room (" + Say2(wall) + "; elsewhere " + Say2(free) + ")");
            Check(wall != null && wall.Stands.Count > 0 && wall.Stands.All(p => p[2] >= 5.9), "battle-spots.same-walk-most: nobody who looks stands more than 2 m below the middle of the front (" + Say2(wall) + ")");
            free = SpotFinder.At(stair, 106, 284, null, west, 80, 7, Gap, Gap); wall = SpotFinder.At(stair, 106, 284, null, west, 80, 7, Gap, Gap, null, true);
            Check(free != null && wall != null && wall.Room > 0 && wall.Room <= free.Room - 10 && wall.Stands.All(p => p[2] <= 2.1), "battle-spots.room-on-a-wall: nor do men on the stair for a block down in the yard (" + Say2(wall) + "; elsewhere " + Say2(free) + ")");
            // a level walk, and a slope of bare ground: there all stand as the middle of the front does
            FieldMap level = new Land { Floor = (x, y) => 8, Walk = (x, y) => y > 270 && y < 298 }.Read(), slope = new Land { Height = (x, y) => x / 4 }.Read();
            foreach (var (map, what) in new[] { (level, "on a level walk"), (slope, "on a slope of bare ground, those at the rear 5 m lower") })
            {
                Candidate c = SpotFinder.At(map, 147, 284, null, east, 80, 7, Gap, Gap, null, true);
                Check(c != null && c.Room == 80, "battle-spots.room-on-a-wall: " + what + " all eighty have room, in a castle too (" + Say2(c) + ")");
            }
            // the same slope where the bare ground's height isn't known
            var g = new Mesh();
            g.Quad(0, 0, 100, 60, 0, 25);
            FieldMap unknown = g.ByHand();
            free = SpotFinder.At(unknown, 60, 30, null, east, 80, 7, Gap, Gap); wall = SpotFinder.At(unknown, 60, 30, null, east, 80, 7, Gap, Gap, null, true);
            Check(free != null && free.Room == 80 && wall != null && wall.Room > 0 && wall.Room <= 60 && wall.Stands.All(p => p[2] >= 12.9), "contract: where the bare ground's height isn't known, the 2 m count everywhere (" + Say2(wall) + "; elsewhere " + Say2(free) + ")");
            // the finder goes by the same rule
            // a stair as wide as the field, so that whatever place is found on the wall has its block on it
            FieldMap broad = new Land { Floor = (x, y) => x <= 112 ? 0 : x >= 144 ? 8 : (x - 112) / 4, Walk = (x, y) => x < 152 }.Read();
            List<Candidate> found = Find(broad, 148, 160, 10, Five(260, 160), null, 80, 7, Limits(walls: true)).Where(c => c.At[2] > 7).ToList(), plain = Find(broad, 148, 160, 10, Five(260, 160), null, 80, 7).Where(c => c.At[2] > 7).ToList();
            Check(plain.Any(c => c.Room == 80 && c.Stands.Any(p => p[2] < c.At[2] - 3)), "contract: elsewhere the finder counts the men further down such a stair (" + Best(plain) + ")");
            Check(found.Count > 0 && found.All(c => c.Stands.All(p => p[2] >= c.At[2] - 2.05)), "battle-spots.room-on-a-wall: for the places it finds in a castle it doesn't (" + Best(found) + ")");
        }

        /// <summary>A castle's wall 8 m high on flat ground, that only the walking ground shows: a way along its top, a yard on its left, the field on its right, a passage of 16 m through it, a ramp up.</summary>
        private static Land WallLand(double gateY)
        {
            bool OnRamp(double x, double y) => x >= 112 && x <= 144 && y >= 280 && y <= 288;
            return new Land
            {
                Floor = (x, y) => OnRamp(x, y) ? (x - 112) / 4 : 0,
                Walk = (x, y) => x < 140 && !(x > 112 && y > 276 && y < 292) || x > 156 || OnRamp(x, y) || Math.Abs(y - gateY) < 8,
                Upper = (x, y) => x > 144 && x < 152, UpperFloor = 8
            };
        }

        private static void WallsBody()
        {
            foreach (double gateY in new[] { 140.0, 180.0 })
            {
                FieldMap map = WallLand(gateY).Read();
                Check(Near(map.StandAt(148, 100), 8) && Near(map.StandAt(148, gateY), 0, 8) && map.HeightAt(148, 100) < 0.1, "battle-spots.in-a-siege: my castle has a wall's walk, and under it a passage at " + Num(gateY) + " (" + Say(map.StandAt(148, 100)) + ", " + Say(map.StandAt(148, gateY)) + ")");
                List<Candidate> found = Find(map, 110, 160, 28, Five(200, gateY), null, 20, 8, Limits(walls: true));
                Check(found.Count > 0 && Math.Abs(found[0].At[1] - gateY) < 18, "contract: in a castle the wall's body cuts the lines, so in the yard the best place lies before the passage, passage at " + Num(gateY) + " (" + Best(found) + ")");
                found = Find(map, 140, 220, 16, Five(200, 220), null, 20, 15, Limits(walls: true));
                Check(found.Count > 0 && Math.Abs(found[0].At[2] - 8) < 0.6, "battle-spots.in-a-siege: and away from the passage the best place is on the wall, not in the yard behind it (" + Best(found) + ")");
            }
        }

        private static void AlongAWall()
        {
            // nothing but a strip 5 m wide and 120 long, which runs so many degrees aslant to the front that would face the target
            foreach (int aslant in new[] { 25, -25, 58, -58, 85 })
            {
                double a = (90 + aslant) * Math.PI / 180, ux = Math.Cos(a), uy = Math.Sin(a);
                var strip = new Mesh();
                double[] Corner(double along, double across) => P(160 + along * ux - across * uy, 160 + along * uy + across * ux, 0);
                strip.Face(Corner(-60, -2.5), Corner(60, -2.5), Corner(60, 2.5), Corner(-60, 2.5));
                FieldMap map = new Land { Ground = strip }.Read();
                List<Candidate> field = Find(map, 160, 160, 12, Five(900, 160), null, 40, 45), castle = Find(map, 160, 160, 12, Five(900, 160), null, 40, 45, Limits(walls: true));
                double Turned(Candidate c) => Math.Atan2(c.Face[1], c.Face[0]) * 180 / Math.PI;
                Check(field.Count > 0 && field.All(c => Math.Abs(Turned(c)) < 1.5), "contract: in the field a block never turns from the target, ground aslant by " + aslant + " degrees (turned by " + (field.Count == 0 ? "?" : Num(Math.Round(Turned(field[0])))) + ", room for " + field.FirstOrDefault()?.Room + " of 40)");
                Check(castle.Count > 0 && castle.All(c => Math.Abs(Turned(c)) <= 60.5), "battle-spots.turn-most: in a castle by 60 degrees at most, ground aslant by " + aslant + " (" + (castle.Count == 0 ? "?" : Num(Math.Round(castle.Max(c => Math.Abs(Turned(c)))))) + ")");
                if (Math.Abs(aslant) < 60)
                    Check(field.Count > 0 && castle.Count > 0 && castle[0].Room > field[0].Room + 8 && Math.Abs(Turned(castle[0]) - aslant) <= 16 && (Math.Abs(aslant) < 45 || Math.Abs(Turned(castle[0])) > 45), "battle-spots.along-a-wall: there it turns along the ground when more men find room so, by " + aslant + " degrees (turned by " + Num(Math.Round(Turned(castle.FirstOrDefault() ?? field[0]))) + ": room for " + castle.FirstOrDefault()?.Room + " of 40 instead of " + field.FirstOrDefault()?.Room + ")");
            }
            List<Candidate> open = Find(new Land().Read(), 160, 160, 30, Five(300, 160), null, 40, 24, Limits(walls: true));
            Check(open.Count > 0 && open.All(c => Toward(c.Face, c.At, new[] { 300.0, 160 }) > 0.99), "battle-spots.along-a-wall: where all find room facing the target it doesn't turn, in a castle either");
        }

        // ---------------------------------------------------------------- the two tools

        private static void ToolsList()
        {
            using (var d = new Desk(true))
            {
                Check(new[] { "find_spots", "check_spot", "show_field", "show_formation" }.All(t => d.Tools.Tools.Contains(t)), "battle-spots.question: the agent has both tools beside the two it had (" + string.Join(", ", d.Tools.Tools) + ")");
                JObject list = d.Send("{\"jsonrpc\": \"2.0\", \"id\": 1, \"method\": \"tools/list\"}");
                foreach ((string tool, string[] fields) in new[] { ("find_spots", new[] { "around", "within", "see", "hidden_from", "for", "men", "width" }), ("check_spot", new[] { "at", "face", "see", "hidden_from", "for", "men", "width" }) })
                {
                    var known = (list["result"]?["tools"] as JArray)?.OfType<JObject>().FirstOrDefault(t => (string)t["name"] == tool)?["inputSchema"]?["properties"] as JObject;
                    string[] missing = known == null ? new[] { "the tool itself" } : fields.Where(f => known[f] == null).ToArray();
                    Check(missing.Length == 0, "contract: " + tool + " names every field it takes (missing: " + (missing.Length == 0 ? "none" : string.Join(", ", missing)) + ")");
                }
            }
        }

        private static void WhatGoesOut()
        {
            using (var d = new Desk(true))
            {
                string text = d.Ask("find_spots", "{\"around\": [20, 10], \"within\": 40, \"see\": [\"their infantry\", [90, -10], \"the yard\"], \"hidden_from\": [\"their archers\"], \"for\": \"archers\"}");
                List<JObject> tried = d.Tried();
                Check(tried.Count > 0 && tried.All(q => (string)q["what"] == "spots" && !string.IsNullOrEmpty((string)q["id"])), "battle-spots.lines-decide: what the files found goes out as a look for spots before the answer (" + tried.Sum(q => Tries(q).Count) + " places; " + Short(text) + ")");
                if (tried.Count == 0) return;
                Check(tried.All(q => (string)q["for"] == "archers"), "contract: with the formation that shall stand there");
                foreach (JObject q in tried)
                {
                    var see = q["see"] as JArray ?? new JArray();
                    Check(see.Count == 3 && (string)see[0]["name"] == "their infantry" && Points(see[1], d.Map(90, -10)) && Points(see[2], d.Map(60, -20)), "contract: what must be seen stands there in the order asked: a formation by its name, places as points on the map (" + Short(see.ToString(Formatting.None)) + ")");
                    var hidden = q["hidden"] as JArray ?? new JArray();
                    Check(hidden.Count == 1 && (string)hidden[0]["name"] == "their archers", "contract: and whom to stay hidden from (" + hidden.ToString(Formatting.None) + ")");
                    double[] c = d.Map(20, 10);
                    string[] odd = Tries(q).Where(t => !Three(t["at"]) || Far(Js.Pair(t["at"]), c[0], c[1]) > 40.6 || Math.Abs(Far(Js.Pair(t["face"]), 0, 0) - 1) > 0.02 || !(Js.Num(t["width"]) > 0) || !(t["stands"] is JArray st && st.Count > 0 && st.All(Three))).Select(t => t.ToString(Formatting.None)).ToArray();
                    Check(odd.Length == 0, "contract: each place tried lies in the circle, in the map's metres, with a direction, a width and men's stands (odd: " + (odd.Length == 0 ? "none" : Short(odd[0])) + ")");
                }
                d.Forget();
                d.Ask("find_spots", "{\"around\": [30, 0], \"within\": 100, \"see\": \"their infantry\", \"men\": 20, \"width\": 8}");
                int wide = d.Tried().SelectMany(Tries).Select(t => Say(Js.Pair(t["at"]))).Distinct().Count();
                Check(wide > 5 && wide <= 24, "battle-spots.tried: nor in a wide circle on open ground, where there would be many more (" + wide + ")");
                int places = tried.SelectMany(Tries).Select(t => Say(Js.Pair(t["at"]))).Distinct().Count();
                Check(places <= 24, "battle-spots.tried: no more than 24 places are looked at in the game (" + places + ")");
                List<JObject> kept = tried.Where(q => Js.Yes(q["keep"])).ToList();
                Check(kept.Count > 0, "battle-spots.spot: the spots are kept, so that they get names");
                Check(kept.All(q => Js.Num(q["points"]) == 8), "battle-spots.points: a named spot is measured against eight places of what must be seen (" + string.Join(", ", kept.Select(q => q["points"])) + ")");
                Check(kept.SelectMany(Tries).All(t => ((JArray)t["stands"]).Count <= 6), "battle-spots.stands: and from six men's places at most");
                Check(text.Trim().Length > 0 && d.Images == 0, "contract: the answer is words only");
            }

            // a circle round a formation, and round a spot found before
            using (var d = new Desk(true))
            {
                d.Ask("find_spots", "{\"around\": \"Archers \", \"within\": 30, \"see\": \"their infantry\", \"men\": 40}");
                double[] archers = d.Map(-10, 5);
                List<JObject> tries = d.Tried().SelectMany(Tries).ToList();
                Check(tries.Count > 0 && tries.All(t => Far(Js.Pair(t["at"]), archers[0], archers[1]) <= 30.6), "battle-spots.question: it can look round a formation, whatever the capitals of its name (" + tries.Count + " places)");
                Check(d.Tried().All(q => string.IsNullOrEmpty((string)q["for"])), "contract: with the number of men alone no formation is named to the module");
                (string name, double[] at) spot = d.Named.FirstOrDefault();
                d.Forget();
                d.Ask("find_spots", "{\"around\": \"" + spot.name + "\", \"within\": 15, \"see\": \"their infantry\", \"men\": 40}");
                tries = d.Tried().SelectMany(Tries).ToList();
                Check(spot.name != null && tries.Count > 0 && tries.All(t => Far(Js.Pair(t["at"]), spot.at[0], spot.at[1]) <= 15.6), "battle-spots.spot: and round a spot by the name it got (" + spot.name + ", " + tries.Count + " places)");
            }
        }

        private static void WhatGoesOutForOne()
        {
            using (var d = new Desk(true))
            {
                d.Ask("check_spot", "{\"at\": [30, -15], \"face\": [0, 1], \"see\": \"their infantry\", \"for\": \"archers\", \"width\": 20}");
                List<JObject> tries = d.Tried().SelectMany(Tries).ToList();
                double[] at = d.Map(30, -15), right = { d.Ay, -d.Ax };
                Check(tries.Count > 0 && tries.All(t => string.IsNullOrEmpty((string)t["of"]) && Far(Js.Pair(t["at"]), at[0], at[1]) < 3), "battle-spots.one-spot: one place is looked at, the one asked about (" + string.Join("; ", tries.Select(t => Say(Js.Pair(t["at"])))) + ", asked " + Say(at) + ")");
                Check(tries.Count > 0 && tries.All(t => Far(Js.Pair(t["face"]), right[0], right[1]) < 0.02), "contract: facing the way asked for, turned into the map's directions (" + (tries.Count == 0 ? "" : tries[0]["face"]?.ToString(Formatting.None)) + ")");
                Check(d.Tried().Any(q => Js.Yes(q["keep"])), "battle-spots.spot: and it gets a name");
                d.Forget();
                d.Ask("check_spot", "{\"at\": [30, -15], \"see\": \"their infantry\", \"for\": \"archers\"}");
                tries = d.Tried().SelectMany(Tries).ToList();
                Check(tries.Count > 0 && tries.All(t => Toward(Js.Pair(t["face"]), Js.Pair(t["at"]), d.Map(120, 0)) > 0.9), "contract: without a direction it faces what must be seen");
                // both a number of men and a formation: so many men, as wide as the formation stands
                double Deep(List<JObject> all) => all.SelectMany(t => ((JArray)t["stands"]).Select(p => (Js.Pair(t["at"])[0] - Js.Pair(p)[0]) * Js.Pair(t["face"])[0] + (Js.Pair(t["at"])[1] - Js.Pair(p)[1]) * Js.Pair(t["face"])[1])).DefaultIfEmpty(0).Max();
                double wide = tries.Count == 0 ? 0 : Js.Num(tries[0]["width"]), deep = Deep(tries);
                d.Forget();
                d.Ask("check_spot", "{\"at\": [30, -15], \"see\": \"their infantry\", \"for\": \"archers\", \"men\": 20}");
                List<JObject> few = d.Tried().SelectMany(Tries).ToList();
                Check(few.Count > 0 && wide > 0 && few.All(t => Math.Abs(Js.Num(t["width"]) - wide) < 0.6) && Deep(few) < deep - 1, "contract: asked for 20 men and for the archers, 20 men count, as wide as the archers stand (" + (few.Count == 0 ? "nothing tried" : Num(Js.Num(few[0]["width"])) + " m wide and " + Num(Math.Round(Deep(few), 1)) + " deep, all of them "
                      + Num(wide) + " and " + Num(Math.Round(deep, 1))) + ")");
                d.Forget();
                d.Ask("check_spot", "{\"at\": \"infantry\", \"see\": \"their infantry\", \"for\": \"infantry\"}");
                tries = d.Tried().SelectMany(Tries).ToList();
                Check(tries.Count > 0 && tries.All(t => (string)t["of"] == "infantry"), "battle-spots.one-spot: one of its formations is looked at as it stands now, by its own men's places (" + Short(string.Join("; ", tries.Select(t => t.ToString(Formatting.None)))) + ")");
            }
        }

        private static void EdgeInTools()
        {
            const string ask = "{\"around\": [30, 0], \"within\": 60, \"see\": \"their infantry\", \"men\": 40}";
            // the battle's edge runs through the circle, or far outside it
            foreach (double west in new[] { 10.0, 150.0 })
                using (var d = new Desk(true, west: west))
                {
                    d.Ask("find_spots", ask);
                    List<JObject> tries = d.Tried().SelectMany(Tries).ToList();
                    int beyond = tries.SelectMany(t => ((JArray)t["stands"]).Append(t["at"])).Count(p => Js.Pair(p)[0] < 149.95);
                    Check(tries.Count > 0 && (beyond > 0) == (west < 100), "battle-spots.on-the-field: the field's edge is the battle's: ground left of 150 is " + (west < 100 ? "looked at when the field reaches to 10" : "not looked at when the field ends there") + " (" + beyond + " men's places there, " + tries.Count + " spots tried)");
                }
        }

        private static void WayForMen()
        {
            // with a number of men alone the way starts at the nearest of its formations; the target is a place, so that no other formation is named
            foreach ((string place, string nearest, string other) in new[] { ("[34, -8]", "infantry", "archers"), ("[-28, 14]", "archers", "infantry") })
                using (var d = new Desk(true))
                {
                    string text = d.Ask("check_spot", "{\"at\": " + place + ", \"see\": [90, 0], \"men\": 40}");
                    List<JObject> tried = d.Tried();
                    Check(tried.Count > 0 && tried.Where(q => Js.Yes(q["keep"])).All(q => string.IsNullOrEmpty((string)q["for"]) && (string)q["from"] == nearest), "battle-spots.way-for-men: for men alone at " + place + " the way is looked for from the " + nearest + ", the nearest (from: " + string.Join(", ", tried.Select(q => q["from"]?.ToString(Formatting.None) ?? "left out")) + ")");
                    Check(text.Contains(nearest) && !text.Contains(other) && Numbers(text).Contains(144) && (Numbers(text).Contains(60) || Regex.IsMatch(text, @"\b(1|a|one) min", RegexOptions.IgnoreCase)), "battle-spots.way-for-men: and the answer says how long it is, how long it takes and from which (" + Short(text) + ")");
                }
            using (var d = new Desk(true))
            {
                d.Ask("check_spot", "{\"at\": [34, -8], \"see\": [90, 0], \"for\": \"archers\"}");
                Check(d.Tried().Count > 0 && d.Tried().All(q => (string)q["for"] == "archers" && string.IsNullOrEmpty((string)q["from"])), "contract: with 'for' it is that formation's way, and no other is named");
            }
        }

        private static void BreachInBattle()
        {
            var g = new Mesh();
            g.Quad(0, 0, 100, 60, 0, 0);
            g.Quad(110, 40, 120, 50, 0, 0, group: 7);
            string folder = Path.Combine(_root, "breach" + _folders++);
            Directory.CreateDirectory(folder);
            g.Write(Path.Combine(folder, "navmesh.bin"));
            foreach (string joined in new[] { "[7]", "[3]", "[]", "null" })
            {
                var b = new Battle(Path.Combine(_root, "battle" + _folders++));
                b.Take(1, JObject.Parse("{\"kind\": \"field\", \"ground\": {\"folder\": " + JsonConvert.ToString(folder) + ", \"siege\": false, \"edge\": [0, 0, 130, 0, 130, 70, 0, 70], \"closed\": [], \"joined\": " + joined + ", \"things\": []}}"));
                FieldMap map = b.Map();
                Check(map != null && map.StandAt(50, 30).Count == 1 && map.StandAt(115, 45).Count == (joined == "[7]" ? 1 : 0), "contract: a breach's ground, group 7, " + (joined == "[7]" ? "counts when the wake names it as joined" : "doesn't when the wake's joined is " + joined) + " (" + Say(map?.StandAt(115, 45)) + "; " + b.MapWhy + ")");
            }
        }

        private static List<JObject> Tries(JObject q) => (q["try"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
        private static bool Three(JToken t) => t is JArray a && a.Count == 3 && a.All(v => double.IsFinite(Js.Num(v)));
        private static bool Points(JToken row, double[] near) => row?["points"] is JArray p && p.Count > 0 && p.All(Three) && p.All(q => Far(Js.Pair(q), near[0], near[1]) <= 12 && Math.Abs(Js.Num(q[2])) < 1);

        // ---------- what the answer says ----------

        private static void TheWords()
        {
            using (var d = new Desk(true))
            {
                string text = d.Ask("check_spot", "{\"at\": [30, -15], \"see\": \"their infantry\", \"hidden_from\": \"their archers\", \"for\": \"archers\"}");
                List<double> n = Numbers(text);
                bool Has(params double[] all) => all.All(v => n.Any(m => Math.Abs(m - v) <= 0.5));
                Check(d.Images == 0 && text.Contains("spot 7"), "battle-spots.spot: the answer is words only and names the spot as the game did (" + text + ")");
                Check(Regex.Matches(text, @"\[(-?\d+(?:\.\d+)?), (-?\d+(?:\.\d+)?)\]").Any(m => Math.Abs(V(m.Groups[1]) - 30) <= 3 && Math.Abs(V(m.Groups[2]) + 15) <= 3), "contract: where it is, in the army's own metres");
                Check(Has(9.3), "battle-spots.told-sight: how high it lies above the target, 9.3 m");
                Check(Has(64) || Has(118), "contract: how far the target is, 64 to 118 m");
                Check(Has(83, 97), "battle-spots.lines-decide: how many lines are free, and of how many: 83 of 97");
                Check(Has(71), "battle-spots.told-sight: how many of them are within bowshot, 71");
                Check(Has(29) && Has(13), "battle-spots.told-sight: and how much of the spot the others can see and reach, 29 and 13 lines");
                Check(text.Contains("their infantry") && text.Contains("their archers"), "contract: each with the name of the one it is about");
                Check(Has(144) && (Has(60) || Regex.IsMatch(text, @"\b(1|a|one) min", RegexOptions.IgnoreCase)), "battle-spots.told-ground: how long the way is, 144 m, and that it takes a minute");
                Check(Has(120) || Regex.IsMatch(text, @"\ball\b[^.]*\b(men|room)\b|room for all", RegexOptions.IgnoreCase), "battle-spots.told-ground: that all 120 men have room");
                Check(Regex.IsMatch(text, @"\b(move|moves|moved|moving)\b", RegexOptions.IgnoreCase), "battle-spots.hidden-now: that it holds only as long as nobody moves");
                Check(Regex.IsMatch(text, @"\barcs?\b", RegexOptions.IgnoreCase) && Regex.IsMatch(text, @"between|in the way", RegexOptions.IgnoreCase), "battle-spots.straight: that men in between and an arrow's arc aren't counted");

                // the same said of found spots: each has its own numbers beside it
                d.Forget();
                text = d.Ask("find_spots", "{\"around\": [30, 0], \"see\": \"their infantry\", \"hidden_from\": \"their archers\", \"for\": \"archers\"}");
                n = Numbers(text);
                Check(d.Images == 0 && d.Shown(text).Count >= 2 && Has(83, 97, 71, 29, 13, 144, 9.3), "battle-spots.told-sight: found spots are told with the same facts (" + Short(text) + ")");
                Check(d.Shown(text).All(s => { double[] own = d.Own(s.at[0], s.at[1]); return Regex.Matches(text, @"\[(-?\d+(?:\.\d+)?), (-?\d+(?:\.\d+)?)\]").Any(m => Math.Abs(V(m.Groups[1]) - own[0]) <= 1 && Math.Abs(V(m.Groups[2]) - own[1]) <= 1); }), "contract: each with its own place");
                Check(Regex.IsMatch(text, @"\b(move|moves|moved|moving)\b", RegexOptions.IgnoreCase) && Regex.IsMatch(text, @"\barcs?\b", RegexOptions.IgnoreCase), "battle-spots.hidden-now: and with the same warnings");
            }

            // numbers that couldn't be had: a way of unknown length, and men with nothing to shoot
            using (var d = new Desk(true))
            {
                d.Way = null;
                d.InRange = -1;
                string text = d.Ask("check_spot", "{\"at\": [30, -15], \"see\": \"their infantry\", \"hidden_from\": \"their archers\", \"for\": \"archers\"}");
                Check(text.Contains("spot 7") && !Regex.IsMatch(Regex.Replace(text, @"\[[^\]]*\]", ""), @"(?<!\d)-1(?![\d.])|\bNaN\b|\bnull\b"), "contract: a way that can't be told and men with nothing to shoot don't come out as -1 or null (" + Short(text) + ")");
            }
        }

        /// <summary>Nine men asked for on four metres stand on four, whatever the ground is wide: so the answer says whose number that is, and how many metres of ground there are.</summary>
        private static void WidthAsked()
        {
            const string Asked = @"Room for all 9 men in the 4 m of width you asked for; side by side the ground there is (?<wide>more than 200|\d+) m wide";
            // a strip of ground round [20, -10], so wide across the way ahead and 60 m along it
            FieldMap Strip(double wide, string into)
            {
                using var d = new Desk(true);
                double[] m = d.Map(20, -10);
                double[] Corner(double ahead, double beside) => P(m[0] + ahead * d.Ax + beside * d.Ay, m[1] + ahead * d.Ay - beside * d.Ax, 0);
                var g = new Mesh();
                g.Face(Corner(-30, -wide / 2), Corner(30, -wide / 2), Corner(30, wide / 2), Corner(-30, wide / 2));
                var land = new Land { Ground = g };
                land.Write(into);
                return land.Read();
            }
            string Ask(FieldMap map, string files, string tool, string place, string more)
            {
                using var d = new Desk(true, map: map, files: files);
                return d.Ask(tool, "{" + place + ", \"see\": \"their infantry\", \"men\": 9" + more + "}");
            }
            foreach (double wide in new[] { 9.0, 17, 60 })
            {
                // the walking ground is known where the battle has the files of its map
                string files = Path.Combine(_root, "strip" + _folders++);
                FieldMap strip = Strip(wide, files);
                string across = Ask(strip, files, "check_spot", "\"at\": [20, -10], \"face\": [1, 0]", ", \"width\": 4"), along = Ask(strip, files, "check_spot", "\"at\": [20, -10], \"face\": [0, 1]", ", \"width\": 4");
                double? Told(string text) { Match m = Regex.Match(text, Asked); return m.Success && m.Groups["wide"].Value != "more than 200" ? V(m.Groups["wide"]) : null; }
                Check(Told(across) is double a && Math.Abs(a - wide) <= 2, "battle-spots.width-asked: nine men on the 4 m asked for, on a strip " + wide + " m wide: the answer says that 4 m were asked for, and how wide the ground is (" + Short(across) + ")");
                Check(Told(along) is double b && Math.Abs(b - 60) <= 2, "contract battle-crossings 3: measured across the way the block faces: turned by a quarter they have the strip's 60 m side by side (" + Short(along) + ")");
                string left = Ask(strip, files, "check_spot", "\"at\": [20, -10], \"face\": [1, 0]", "");
                Check(!left.Contains("asked for") && !left.Contains("side by side the ground") && Regex.IsMatch(left, @"Room for all 9 men, \d+(\.\d+)? m wide"), "contract battle-crossings 3: without a width in the question the words are as they were (" + Short(left) + ")");
                string found = Ask(strip, files, "find_spots", "\"around\": [20, -10], \"within\": 12", ", \"width\": 4");
                Check(Regex.IsMatch(found, Asked), "battle-spots.width-asked: found spots say it as well (" + Short(found) + ")");
            }
            // open ground all round: the middle of a field 300 m wide
            var open = new Land();
            string whole = Path.Combine(_root, "open" + _folders++);
            open.Write(whole);
            using (var d = new Desk(true, map: open.Read(), files: whole))
            {
                double[] own = d.Own(160, 160);
                string text = d.Ask("check_spot", "{\"at\": [" + Num(own[0]) + ", " + Num(own[1]) + "], \"face\": [1, 0], \"see\": \"their infantry\", \"men\": 9, \"width\": 4}");
                Match m = Regex.Match(text, Asked);
                Check(m.Success && m.Groups["wide"].Value == "more than 200", "contract battle-crossings 3: on open ground it is more than 200 m (" + Short(text) + ")");
            }
        }

        /// <summary>A crossing and its ends can be named in a question for spots, as in an order.</summary>
        private static void AtACrossing()
        {
            // a river from y = 160 to 192 across the map, with a bridge of 8 m from x = 160 to 168
            var land = new Land { Walk = (x, y) => y < 160 || y > 192 || x > 160 && x < 168 };
            string files = Path.Combine(_root, "crossing" + _folders++);
            land.Write(files);
            FieldMap map = land.Read();
            double Off(JObject t, double x, double y) { double[] at = Js.Pair(t["at"]); return at == null ? 1000 : Far(at, x, y); }
            foreach ((string name, double x, double y) in new[] { ("crossing 1", 164.0, 176.0), ("crossing 1, near end", 164, 160), ("Crossing 1, far end", 164, 192) })
                using (var d = new Desk(true, map: map, files: files))
                {
                    string text = d.Ask("check_spot", "{\"at\": \"" + name + "\", \"see\": \"their infantry\", \"men\": 9, \"width\": 4}");
                    JObject[] tries = d.Tried().SelectMany(Tries).ToArray();
                    Check(tries.Length > 0 && tries.All(t => Off(t, x, y) <= 7), "battle-picture.crossing-place: \"" + name + "\" as the one place asked about: it is measured there (" + (tries.Length == 0 ? Short(text) : tries[0]["at"].ToString(Formatting.None)) + ", and it lies at [" + Num(x) + ", " + Num(y) + "])");
                    d.Forget();
                    text = d.Ask("find_spots", "{\"around\": \"" + name + "\", \"within\": 20, \"see\": \"their infantry\", \"men\": 4, \"width\": 4}");
                    tries = d.Tried().SelectMany(Tries).ToArray();
                    Check(tries.Length > 0 && tries.All(t => Off(t, x, y) <= 24), "battle-picture.crossing-place: and as the place to look around (" + tries.Length + " tried; " + Short(text) + ")");
                    d.Forget();
                    text = d.Ask("check_spot", "{\"at\": [30, -15], \"see\": \"" + name + "\", \"hidden_from\": \"" + name + "\", \"men\": 9}");
                    JObject q = d.Tried().FirstOrDefault();
                    double[] Seen(string part) => (q?[part] as JArray)?.OfType<JObject>().SelectMany(r => (r["points"] as JArray ?? new JArray()).OfType<JArray>()).Select(p => new[] { (double)p[0], (double)p[1] }).OrderBy(p => Far(p, x, y)).LastOrDefault();
                    double[] see = Seen("see"), hide = Seen("hidden");
                    Check(see != null && Far(see, x, y) <= 12 && hide != null && Far(hide, x, y) <= 12, "contract battle-crossings 3: and as what must be seen, and from where nobody may see (" + (see == null ? "no points to see" : Say(see)) + ", " + (hide == null ? "no points to hide from" : Say(hide)) + "; " + Short(text) + ")");
                }
            using (var d = new Desk(true, map: map, files: files))
            {
                string text = d.Ask("check_spot", "{\"at\": \"crossing 7\", \"see\": \"their infantry\", \"men\": 9}");
                Check(text.Contains("there is nothing called \"crossing 7\" on this field.") && d.Tried().Count == 0, "contract battle-crossings 3: a number that isn't there is refused, as any other name is (" + Short(text) + ")");
            }
            // a field whose crossings aren't known
            using (var d = new Desk(true, map: map))
                foreach (string ask in new[] { "{\"at\": \"crossing 1\", \"see\": \"their infantry\", \"men\": 9}", "{\"at\": [30, -15], \"see\": \"crossing 1\", \"men\": 9}" })
                {
                    string text = d.Ask("check_spot", ask);
                    Check(text.Contains("That can't be asked: the crossings of this field aren't known, so there is none called \"crossing 1\".") && d.Tried().Count == 0, "contract battle-crossings 3: where the crossings aren't known the answer says that, and not that there is none (" + Short(text) + ")");
                }
        }

        private static void OutOfReach()
        {
            const string ask = "{\"at\": [30, -15], \"see\": \"their infantry\", \"for\": \"archers\"}";
            // the words for it are free, so any way of saying that nothing is in reach will do; with 71 lines in reach none may stand there
            bool Says(string t) => Regex.IsMatch(t, @"\b(nothing|none|no|not|nobody|0)\b[^.;\n]{0,80}\b(reach|bowshot|range)\b|\b(out of|beyond|outside|too far)\b[^.;\n]{0,40}(reach|bowshot|range|shoot)", RegexOptions.IgnoreCase);
            using (var d = new Desk(true))
            {
                string near = d.Ask("check_spot", ask);
                d.InRange = 0;
                string far = d.Ask("check_spot", ask);
                Check(Says(far) && !Says(near), "battle-spots.out-of-reach: where the target is seen but out of bowshot, the answer says that nothing there is in reach, and only there (" + Short(far) + ")");
                Check(Numbers(far).Contains(83), "battle-spots.told-sight: and still how much of it is seen");
            }
        }

        private static void InASiege()
        {
            const string ask = "{\"at\": [30, -15], \"see\": \"their infantry\", \"for\": \"archers\"}";
            string Told(bool? inside) { using (var d = new Desk(true, siege: inside != null)) { d.Inside = inside; return d.Ask("check_spot", ask); } }
            string inner = Told(true), outer = Told(false), field = Told(null);
            Check(Regex.IsMatch(inner, @"\b(inside|in|within) the (castle|walls?)\b|\binside\b", RegexOptions.IgnoreCase) && inner != outer && inner.Contains("spot 7") && outer.Contains("spot 7"), "battle-spots.in-a-siege: of a spot in a castle it is told whether it lies inside (" + Short(inner) + ")");
            Check(!Regex.IsMatch(field, @"\b(inside|outside)\b|castle", RegexOptions.IgnoreCase), "battle-spots.in-a-siege: and in the field nothing of the kind (" + Short(field) + ")");

            // on a strip aslant to the target the block is turned, and the answer says which way it faces
            using (var probe = new Desk(true))
            {
                double[] m = probe.Map(20, -10), to = probe.Map(120, 0), f = { to[0] - m[0], to[1] - m[1] };
                double l = Far(f, 0, 0), turn = 25 * Math.PI / 180;
                f = new[] { f[0] / l, f[1] / l };
                double[] face = { f[0] * Math.Cos(turn) - f[1] * Math.Sin(turn), f[0] * Math.Sin(turn) + f[1] * Math.Cos(turn) }, along = { -face[1], face[0] };
                double[] Corner(double u, double v) => P(m[0] + along[0] * u + face[0] * v, m[1] + along[1] * u + face[1] * v, 0);
                var strip = new Mesh();
                strip.Face(Corner(-50, -2.5), Corner(-50, 2.5), Corner(50, 2.5), Corner(50, -2.5));
                using (var d = new Desk(true, map: new Land { Ground = strip }.Read(), siege: true))
                {
                    d.Inside = true;
                    string text = d.Ask("find_spots", "{\"around\": [20, -10], \"within\": 10, \"see\": \"their infantry\", \"men\": 40, \"width\": 45}");
                    List<JObject> tries = d.Tried().SelectMany(Tries).ToList();
                    Check(tries.Count > 0 && tries.Any(t => Math.Abs(Toward(Js.Pair(t["face"]), new[] { 0.0, 0 }, new[] { face[0] * 1000, face[1] * 1000 })) > 0.96), "battle-spots.along-a-wall: in a siege the room looks along the walls too (" + (tries.Count == 0 ? Short(text) : tries[0]["face"].ToString(Formatting.None)) + ", the ground faces " + Say(face) + ")");
                    Check(d.Shown(text).Count > 0 && Regex.IsMatch(text, @"\b(fac\w+|turned|aslant)\b", RegexOptions.IgnoreCase), "battle-spots.along-a-wall: and the agent is told which way the block faces (" + Short(text) + ")");
                }
            }
        }

        private static void GroundInWords()
        {
            // what lies in front: each thing changes the words, and water is called water
            var fronts = new Dictionary<string, string>();
            foreach ((string what, string rows) in new[] { ("flat ground", "[[2.5, 0, 0, 1], [5, 0, 0, 1], [7.5, 0, 0, 1], [10, 0, 0, 1], [12.5, 0, 0, 1]]"), ("water", "[[2.5, 0, 0, 1], [5, -1, 1.4, 1], [7.5, -1.5, 2.2, 0], [10, -1, 1.4, 1], [12.5, 0, 0, 1]]"),
                                                           ("a steep slope", "[[2.5, -3, 0, 1], [5, -6, 0, 1], [7.5, -9, 0, 1], [10, -9, 0, 1], [12.5, -9, 0, 1]]"), ("a wall", "[[2.5, 0, 0, 1], [5, 0, 0, 0], [7.5, 0, 0, 0], [10, 0, 0, 1], [12.5, 0, 0, 1]]") })
                using (var d = new Desk(true))
                {
                    d.Front = JArray.Parse(rows);
                    fronts[what] = d.Ask("check_spot", "{\"at\": [30, -15], \"see\": \"their infantry\", \"men\": 50}");
                }
            Check(fronts["water"].IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0, "battle-spots.told-ground: water in front is told (" + Short(fronts["water"]) + ")");
            string[] same = fronts.Where(f => f.Key != "flat ground" && f.Value == fronts["flat ground"]).Select(f => f.Key).ToArray();
            Check(fronts.Values.All(f => f.Contains("spot 7")) && same.Length == 0 && fronts.Values.Distinct().Count() == 4, "battle-spots.told-ground: so are a steep slope and a wall; each reads otherwise, and none like flat ground (like it: " + (same.Length == 0 ? "none" : string.Join(", ", same)) + ")");

            // a court too small for the men
            FieldMap court = new Land { Walk = (x, y) => !(Math.Abs(x - 190) < 40 && Math.Abs(y - 94) < 40) || Math.Abs(x - 190) < 6 && Math.Abs(y - 94) < 6 || Math.Abs(y - 94) < 2 && x > 190 }.Read();
            using (var d = new Desk(true, map: court))
            {
                double[] own = d.Own(190, 94);
                string text = d.Ask("check_spot", "{\"at\": [" + Num(own[0]) + ", " + Num(own[1]) + "], \"see\": \"their infantry\", \"for\": \"archers\"}");
                JObject t = d.Tried().SelectMany(Tries).LastOrDefault();
                double[] at = Js.Pair(t?["at"]);
                Candidate c = at == null ? null : SpotFinder.At(court, at[0], at[1], 0, Js.Pair(t["face"]), 120, Js.Num(t["width"]), Gap, Gap);
                Check(c != null && c.Room < 120 && Numbers(text).Any(v => Math.Abs(v - c.Room) <= 0.5), "battle-spots.told-ground: when only some of the men have room, their number is told (" + c?.Room + " of 120; " + Short(text) + ")");
            }

            // nobody gets there
            using (var d = new Desk(true))
            {
                d.NoAt = at => "no way leads up there";
                string text = d.Ask("check_spot", "{\"at\": [30, -15], \"see\": \"their infantry\", \"for\": \"archers\"}");
                Check(text.Contains("no way leads up there"), "battle-spots.told-ground: when nobody can get there, that is told with the game's reason (" + Short(text) + ")");
                text = d.Ask("find_spots", "{\"around\": [30, 0], \"see\": \"their infantry\", \"for\": \"archers\"}");
                Check(text.Trim().Length > 0 && d.Error == null && !Regex.IsMatch(text, @"spot \d"), "battle-spots.told-ground: and when that holds for every place found, no spot is named (" + Short(text) + ")");
            }
        }

        private static void LinesDecide()
        {
            const string round = "{\"around\": [30, 0], \"within\": 60, \"see\": \"their infantry\", ";
            // what the game sees depends on the place alone: the farther to the right (or to the left), the more
            foreach ((bool left, string who) in new[] { (false, "\"for\": \"archers\"}"), (true, "\"for\": \"archers\"}"), (false, "\"men\": 40}") })
                using (var d = new Desk(true))
                {
                    double Of(double[] at) { double s = Math.Max(0, Math.Min(1, (d.Own(at[0], at[1])[1] + 60) / 120)); return left ? 1 - s : s; }
                    d.Share = Of;
                    string text = d.Ask("find_spots", round + who), what = "best to the " + (left ? "left" : "right") + (who.Contains("men") ? ", nobody named who could shoot" : "");
                    List<int> shown = d.Shown(text).Select(s => Desk.Lines(Of(s.at))).ToList(), tried = d.Tried().SelectMany(Tries).Select(t => Desk.Lines(Of(Js.Pair(t["at"])))).Distinct().ToList();
                    Check(shown.Count >= 2 && shown.Count <= 5 && tried.Count > shown.Count, "battle-spots.shown: the answer names five spots at most of all that were looked at, " + what + " (" + shown.Count + " of " + tried.Count + ")");
                    Check(shown.Count >= 2 && shown[0] == tried.Max() && shown.Zip(shown.Skip(1), (a, b) => a >= b).All(s => s), "battle-spots.lines-decide: the game's own sight lines decide which comes first, not the map's files, " + what + " (free lines " + string.Join(", ", shown) + "; most of all tried " + tried.DefaultIfEmpty(-1).Max() + ")");
                }

            // seen alike from everywhere, but in reach from some places only
            using (var d = new Desk(true))
            {
                double Of(double[] at) => Math.Max(0, Math.Min(1, (d.Own(at[0], at[1])[1] + 60) / 120));
                d.Share = at => 0.9;
                d.ReachAt = at => Desk.Lines(0.9 * Of(at));
                string text = d.Ask("find_spots", round + "\"for\": \"archers\"}");
                List<int> shown = d.Shown(text).Select(s => d.ReachAt(s.at)).ToList(), tried = d.Tried().SelectMany(Tries).Select(t => d.ReachAt(Js.Pair(t["at"]))).ToList();
                Check(shown.Count >= 2 && shown[0] == tried.Max(), "battle-spots.best-first: of places that see alike, the one with the most in bowshot comes first (lines in reach " + string.Join(", ", shown) + "; most of all tried " + tried.DefaultIfEmpty(-1).Max() + ")");
            }

            // on the right a little is in bowshot, but the others see and reach all of it; on the left nothing is in bowshot and nobody sees it
            foreach (bool bows in new[] { true, false })
                using (var d = new Desk(true))
                {
                    bool Right(double[] at) => d.Own(at[0], at[1])[1] > 0;
                    d.Share = at => 0.9;
                    d.Seen = at => Right(at) ? 1 : 0;
                    d.ReachAt = at => Right(at) ? 10 : 0;
                    string text = d.Ask("find_spots", round + "\"hidden_from\": \"their archers\", " + (bows ? "\"for\": \"archers\"}" : "\"men\": 40}"));
                    List<bool> shown = d.Shown(text).Select(s => Right(s.at)).ToList();
                    Check(shown.Count >= 2 && shown[0] == bows, "battle-spots.best-first: " + (bows ? "a spot with something in bowshot comes before one that only sees, however exposed it is" : "but with nobody named who could shoot, the one the others don't see comes first") + " (exposed: " + string.Join(", ", shown.Select(r => r ? "yes" : "no")) + ")");
                }

            // less what the others see and reach
            using (var d = new Desk(true))
            {
                double Of(double[] at) => Math.Max(0, Math.Min(1, (d.Own(at[0], at[1])[1] + 60) / 120));
                d.Share = at => 0.8;
                d.Seen = Of;
                string text = d.Ask("find_spots", round + "\"hidden_from\": \"their archers\", \"for\": \"archers\"}");
                List<int> shown = d.Shown(text).Select(s => Desk.Lines(Of(s.at))).ToList(), tried = d.Tried().SelectMany(Tries).Select(t => Desk.Lines(Of(Js.Pair(t["at"])))).ToList();
                Check(shown.Count >= 2 && shown[0] == tried.Min(), "battle-spots.best-first: of places that see alike, the one the others see and reach least comes first (lines the others have to them " + string.Join(", ", shown) + "; fewest of all tried " + tried.DefaultIfEmpty(-1).Min() + ")");
            }

            // a place nobody can get to isn't offered
            using (var d = new Desk(true))
            {
                double Right(double[] at) => d.Own(at[0], at[1])[1];
                d.Share = at => Math.Max(0, Math.Min(1, (Right(at) + 60) / 120));
                d.NoAt = at => Right(at) > 0 ? "a fence bars the way" : null;
                string text = d.Ask("find_spots", round + "\"for\": \"archers\"}");
                Check(d.Shown(text).Count > 0 && d.Tried().SelectMany(Tries).Any(t => Right(Js.Pair(t["at"])) > 0) && d.Shown(text).All(s => Right(s.at) <= 0.01), "battle-spots.told-ground: places the game says nobody gets to aren't offered, though the most would be seen from there (" + d.Shown(text).Count + " offered)");
            }
        }

        // ---------- when it may be asked ----------

        private static void BeforeTheFight()
        {
            using (var d = new Desk(false))
            {
                foreach ((string tool, string json, string what) in new[]
                {
                    ("find_spots", "{\"around\": [20, 0], \"see\": \"their infantry\", \"men\": 40}", "to see it"), ("find_spots", "{\"around\": \"their infantry\", \"see\": [90, 0], \"men\": 40}", "to look round it"),
                    ("find_spots", "{\"around\": [20, 0], \"see\": [90, 0], \"hidden_from\": [[80, 10], \"Their Archers\"], \"men\": 40}", "to hide from it"), ("check_spot", "{\"at\": [20, 0], \"see\": \"their infantry\", \"for\": \"archers\"}", "to see it from one place"),
                    ("check_spot", "{\"at\": \"their infantry\", \"see\": [90, 0], \"men\": 40}", "to stand where it stands")
                })
                {
                    d.Forget();
                    string text = d.Ask(tool, json);
                    Check(d.Tried().Count == 0 && d.Named.Count == 0 && text.Trim().Length > 0 && d.Error == null, "battle-spots.may-know: before the fight a question that names a formation of mine is refused, " + what + " (" + Short(text) + ")");
                }
                d.Forget();
                string open = d.Ask("find_spots", "{\"around\": [20, 0], \"see\": [90, 0], \"hidden_from\": [[80, 10]], \"for\": \"archers\"}");
                Check(d.Shown(open).Count > 0, "battle-spots.question: with places alone it can be asked then, too (" + Short(open) + ")");
            }
            using (var d = new Desk(true))
            {
                string text = d.Ask("find_spots", "{\"around\": [20, 0], \"see\": \"their infantry\", \"hidden_from\": \"their archers\", \"men\": 40}");
                Check(d.Shown(text).Count > 0, "battle-spots.may-know: once the fight has begun it may name mine (" + Short(text) + ")");
            }
        }

        private static void HowOften()
        {
            using (var d = new Desk(true))
            {
                const string good = "{\"at\": [30, -15], \"see\": \"their infantry\", \"men\": 40}";
                // refused ones first: they don't count
                foreach (string bad in new[] { "{\"at\": [30, -15], \"men\": 40}", "{\"see\": \"their infantry\", \"men\": 40}", "{\"at\": [30, -15], \"see\": \"their infantry\"}", "{}", "{\"at\": 5, \"see\": 7, \"men\": \"x\"}", "{\"at\": [30, -15], \"see\": [{}, [1]], \"men\": 40}", "{\"at\": [30, -15], \"see\": \"nobody of this name\", \"men\": 40}",
                                               "{\"at\": \"no such place\", \"see\": \"their infantry\", \"men\": 40}", "{\"at\": [30, -15], \"see\": \"their infantry\", \"for\": \"no such formation\"}", "{\"at\": [30, -15], \"see\": \"their infantry\", \"for\": \"their archers\"}" })
                {
                    string said = d.Ask("check_spot", bad);
                    Check(said.Trim().Length > 0 && d.Named.Count == 0 && d.Error == null, "battle-spots.own-trouble: a question that can't be asked is answered with the reason: " + bad + " (" + Short(said) + ")");
                }
                int answered = 0;
                string first = null;
                for (int i = 0; i < 6; i++) { d.Forget(); string said = d.Ask("check_spot", good); if (d.Shown(said).Count == 1) answered++; else first ??= said; }
                Check(answered == 6, "battle-spots.asks-most: after ten refused questions six more are answered, for the refused ones don't count (" + answered + " of 6; " + Short(first) + ")");
                foreach (string tool in new[] { "check_spot", "find_spots" })
                {
                    d.Forget();
                    string seventh = d.Ask(tool, tool == "check_spot" ? good : "{\"around\": [30, 0], \"see\": \"their infantry\", \"men\": 40}");
                    Check(d.Tried().Count == 0 && d.Named.Count == 0 && seventh.Trim().Length > 0 && d.Error == null, "battle-spots.asks-most: a seventh question for one answer is refused in words, by either tool (" + tool + ": " + Short(seventh) + ")");
                }
                d.NextAnswer();
                d.Forget();
                Check(d.Shown(d.Ask("check_spot", good)).Count == 1, "battle-spots.asks-most: for the next answer it may ask again");
            }
        }

        private static void WhatCounts()
        {
            const string good = "{\"at\": [30, -15], \"see\": \"their infantry\", \"men\": 40}";
            // looks and questions for spots each have their own limit
            using (var d = new Desk(true))
            {
                int looks = 0;
                for (int i = 0; i < 4; i++) { int had = d.Images; d.Ask("show_field", "{}"); if (d.Images > had) looks++; }
                int answered = 0;
                for (int i = 0; i < 6; i++) if (d.Shown(d.Ask("check_spot", good)).Count == 1) answered++;
                Check(looks == 3 && answered == 6, "contract: looks don't use up questions for spots (" + looks + " looks, then " + answered + " of 6 questions)");
            }
            using (var d = new Desk(true))
            {
                int answered = 0, looks = 0;
                for (int i = 0; i < 7; i++) if (d.Shown(d.Ask("check_spot", good)).Count == 1) answered++;
                for (int i = 0; i < 4; i++) { int had = d.Images; d.Ask("show_field", "{}"); if (d.Images > had) looks++; }
                Check(looks == 3 && answered == 6, "contract: nor do questions for spots use up looks (" + answered + " questions, then " + looks + " of 3 looks)");
            }

            // no answer from the game: that isn't the agent's doing, and it may ask as often as before
            double wait = BattleTools.WaitSeconds;
            try
            {
                BattleTools.WaitSeconds = 0.15;
                using (var d = new Desk(true))
                {
                    d.Silent = true;
                    string[] said = Enumerable.Range(0, 6).Select(i => d.Ask("check_spot", good)).ToArray();
                    Check(said.All(t => t.IndexOf("answer", StringComparison.OrdinalIgnoreCase) >= 0) && d.Error == null, "battle-spots.own-trouble: no answer from the game is told as what it is (" + Short(said[0]) + ")");
                    BattleTools.WaitSeconds = wait;
                    d.Silent = false;
                    d.Forget();
                    int answered = 0;
                    for (int i = 0; i < 7; i++) if (d.Shown(d.Ask("check_spot", good)).Count == 1) answered++;
                    Check(answered == 6, "battle-spots.own-trouble: a question the game didn't answer doesn't count: after six of them six more are answered, and no seventh (" + answered + ")");
                    Check(said.All(t => !Regex.IsMatch(t, @"(?<!n't )(?<!not )\bcounts? as\b", RegexOptions.IgnoreCase)), "battle-spots.own-trouble: and the agent isn't told that it counted (" + Short(said[0]) + ")");
                }
            }
            finally { BattleTools.WaitSeconds = wait; }
        }

        private static void NamesHold()
        {
            const string find = "{\"around\": [30, 0], \"see\": \"their infantry\", \"men\": 40}";
            using (var d = new Desk(true))
            {
                d.Ask("find_spots", find);
                (string name, double[] at) spot = d.Named.LastOrDefault();
                string round = "{\"around\": \"" + spot.name + "\", \"within\": 12, \"see\": \"their infantry\", \"men\": 40}";
                foreach ((string when, Action then) in new (string, Action)[] { ("in the next answer", d.NextAnswer), ("after a new start of the program", d.NewStart) })
                {
                    d.Forget();
                    then();
                    string text = d.Ask("find_spots", round);
                    List<JObject> tries = d.Tried().SelectMany(Tries).ToList();
                    Check(spot.name != null && tries.Count > 0 && tries.All(t => Far(Js.Pair(t["at"]), spot.at[0], spot.at[1]) <= 12.6), "battle-spots.spot: a spot's name still holds " + when + " (" + spot.name + ", " + tries.Count + " places; " + Short(text) + ")");
                }
                Check(File.Exists(Path.Combine(d.Folder, "spots.json")), "contract: they are kept in spots.json in the battle's folder");

                // the file broken by a crash: the names are gone, the asking goes on
                File.WriteAllText(Path.Combine(d.Folder, "spots.json"), "{\"spot 7\": [1");
                d.NewStart();
                d.Forget();
                string after = d.Ask("find_spots", find);
                Check(d.Shown(after).Count > 0 && d.Error == null, "battle-spots.own-trouble: a broken spots.json stops nothing (" + (d.Error ?? Short(after)) + ")");
            }
            using (var d = new Desk(true))
            {
                string text = d.Ask("check_spot", "{\"at\": \"spot 7\", \"see\": \"their infantry\", \"men\": 40}");
                Check(d.Tried().Count == 0 && text.Trim().Length > 0, "battle-spots.spot: in another battle the name is unknown (" + Short(text) + ")");
            }
        }

        // ---------- when it goes wrong ----------

        private static void GoesWrong()
        {
            const string rest = "\"see\": \"their infantry\", \"hidden_from\": \"their archers\", \"for\": \"archers\"}";
            var questions = new[] { ("check_spot", "{\"at\": [30, -15], " + rest), ("find_spots", "{\"around\": [30, 0], " + rest) };
            double wait = BattleTools.WaitSeconds;
            try
            {
                BattleTools.WaitSeconds = 0.4;
                foreach ((string tool, string ask) in questions)
                {
                    using (var d = new Desk(true, q => null))
                    {
                        string text = d.Ask(tool, ask);
                        Check(text.Trim().Length > 0 && !Regex.IsMatch(text, @"spot \d") && d.Error == null, "battle-spots.own-trouble: when the game doesn't answer in time, the agent is told so, " + tool + " (" + (d.Error ?? Short(text)) + ")");
                    }
                    using (var d = new Desk(true, q => "{\"id\": \"" + q["id"] + "\", \"moment\": null, \"spots\": [], \"why\": \"the field has no walking ground\"}"))
                    {
                        string text = d.Ask(tool, ask);
                        Check(text.Contains("the field has no walking ground") && d.Error == null, "battle-spots.own-trouble: why nothing could be looked at is told in the game's own words, " + tool + " (" + (d.Error ?? Short(text)) + ")");
                    }

                    // an answer that isn't what was agreed
                    foreach ((string what, string answer) in new[]
                    {
                        ("no JSON", "spots, many of them"), ("half of one", "{\"id\": \"a1\", \"spots\": [{\"na"), ("nothing in it", "{}"), ("a list", "[]"), ("spots that are no list", "{\"moment\": 5, \"for\": 7, \"spots\": 3, \"reach\": []}"),
                        ("rows that are none", "{\"moment\": {}, \"for\": null, \"spots\": [null, 4, \"x\", [], {}]}"), ("a row without its numbers", "{\"moment\": {}, \"for\": {}, \"spots\": [{\"name\": \"spot 7\", \"at\": [1], \"see\": [{}], \"hidden\": {}, \"front\": [[1], null, 3]}]}"),
                        ("numbers that are none", "{\"moment\": {}, \"for\": {\"men\": \"x\", \"file\": null, \"rank\": 0, \"pace\": 0, \"range\": \"far\"}, \"spots\": [{\"name\": 7, \"at\": \"here\", \"way\": \"long\", \"see\": [{\"lines\": 0, \"free\": 0, \"near\": null}], \"hidden\": [null], \"front\": \"water\"}]}")
                    })
                        using (var d = new Desk(true, q => answer.Replace("\"a1\"", "\"" + q["id"] + "\"")))
                        {
                            string text = d.Ask(tool, ask);
                            Check(text.Trim().Length > 0 && d.Error == null, "battle-spots.own-trouble: a broken answer from the game (" + what + ") is told and throws nothing, " + tool + " (" + (d.Error ?? Short(text)) + ")");
                        }
                }

                // without the map's files nothing can be found; that is said, too
                using (var d = new Desk(true, noMap: true))
                {
                    string text = d.Ask("find_spots", questions[1].Item2);
                    Check(text.Trim().Length > 0 && d.Error == null && d.Named.Count == 0, "battle-spots.own-trouble: without the map's files the agent is told that nothing can be found (" + (d.Error ?? Short(text)) + ")");
                }
            }
            finally { BattleTools.WaitSeconds = wait; }
        }

        // ---------------------------------------------------------------- the desk: a battle, the tools, and a thread that plays the module

        /// <summary>A battle on flat ground with both armies on it, the agent's tools, and a stand-in for the module that answers every look for spots and keeps what it was asked.</summary>
        private sealed class Desk : IDisposable
        {
            /// <summary>The army's own frame on the map: where it stands and the way ahead.</summary>
            public readonly double X = 160, Y = 80, Ax = 0.6, Ay = 0.8;
            public BattleTools Tools;
            public int Images;
            /// <summary>The game answers nothing for now.</summary>
            public volatile bool Silent;
            public string Folder => _b.Folder;
            /// <summary>What a tool's call threw, if it did.</summary>
            public string Error;
            public JArray Front = JArray.Parse("[[2.5, 0, 0, 1], [5, 0, 0, 1], [7.5, 0, 0, 1], [10, 0, 0, 1], [12.5, 0, 0, 1]]");
            public double? Way = 144;
            public int? InRange;
            /// <summary>The share of the target seen from a place, and of the place seen by the others; null: the fixed numbers.</summary>
            public Func<double[], double> Share, Seen;
            /// <summary>Of the lines free from a place those within bowshot; null: all of them, or the fixed number.</summary>
            public Func<double[], int> ReachAt;
            /// <summary>In a siege: whether the spots lie inside the castle.</summary>
            public bool? Inside;
            /// <summary>Why nobody gets to a place; null where they do.</summary>
            public Func<double[], string> NoAt;
            /// <summary>The spots that got names, in the order in which they got them.</summary>
            public readonly List<(string name, double[] at)> Named = new List<(string, double[])>();

            private readonly List<JObject> _asked = new List<JObject>();
            private Battle _b;
            private readonly FieldMap _map;
            private readonly bool _fight;
            private readonly double _west;
            private readonly bool _siege;
            /// <summary>The folder of the map's files, for what the battle itself reads out of them; null: it has none.</summary>
            private readonly string _files;
            private readonly Func<JObject, string> _answer;
            private readonly Thread _module;
            private readonly JObject _moment;
            private int _name = 7;
            private volatile bool _stop;
            private static FieldMap _flat;

            /// <summary>answer: what the game says instead of the usual; west: where the field ends on the map's left.</summary>
            public Desk(bool fight, Func<JObject, string> answer = null, FieldMap map = null, bool noMap = false, double west = 10, bool siege = false, string files = null)
            {
                _files = files;
                _answer = answer ?? Checked;
                _map = noMap ? null : map ?? (_flat ??= new Land().Read());
                _fight = fight;
                _west = west;
                _siege = siege;
                _moment = Moment(fight);
                _b = Begin(Path.Combine(_root, "battle" + _folders++));
                NextAnswer();
                _module = new Thread(Play) { IsBackground = true };
                _module.Start();
            }

            private Battle Begin(string folder)
            {
                Directory.CreateDirectory(folder);
                var b = new Battle(folder);
                b.Take(1, Wake("field", Moment(false)));
                if (_fight) b.Take(2, Wake("fight", _moment));
                return b;
            }

            /// <summary>The next wake: the agent writes another answer and gets its tools anew.</summary>
            public void NextAnswer() => Tools = new BattleTools(_b, new Settings(), () => _map, () => null, null, default);
            /// <summary>The program was closed and started again in the middle of the battle.</summary>
            public void NewStart() { _b = Begin(_b.Folder); NextAnswer(); }

            public double[] Map(double ahead, double beside) => new[] { X + ahead * Ax + beside * Ay, Y + ahead * Ay - beside * Ax };
            public double[] Own(double x, double y) => new[] { (x - X) * Ax + (y - Y) * Ay, (x - X) * Ay - (y - Y) * Ax };
            /// <summary>The looks at which places were tried, in their order.</summary>
            public List<JObject> Tried() { lock (_asked) return _asked.Where(q => Tries(q).Count > 0).ToList(); }
            public void Forget() { lock (_asked) { _asked.Clear(); Named.Clear(); } }
            /// <summary>The spots an answer names, in the order in which it first names them.</summary>
            public List<(string name, double[] at)> Shown(string text) => Regex.Matches(text, @"spot \d+").Select(m => m.Value).Distinct().Where(n => Named.Any(s => s.name == n)).Select(n => Named.Last(s => s.name == n)).ToList();
            /// <summary>Of 97 lines the free ones at this share.</summary>
            public static int Lines(double share) => (int)Math.Round(97 * share);

            public JObject Send(string message) => JObject.Parse(Tools.Handle((Stj.JsonObject)Stj.JsonNode.Parse(message)).ToJsonString());

            /// <summary>One call of a tool, as Claude Code makes it. Gives the words of the answer.</summary>
            public string Ask(string tool, string json)
            {
                Error = null;
                try
                {
                    JObject r = Send("{\"jsonrpc\": \"2.0\", \"id\": 5, \"method\": \"tools/call\", \"params\": {\"name\": \"" + tool + "\", \"arguments\": " + json + "}}");
                    var content = (r["result"]?["content"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                    Images += content.Count(c => (string)c["type"] != "text");
                    return string.Join("\n", content.Where(c => (string)c["type"] == "text").Select(c => (string)c["text"]));
                }
                catch (Exception e) { Error = "it threw " + e.GetType().Name + ": " + e.Message; return Error; }
            }

            private void Play()
            {
                var done = new HashSet<string>();
                while (!_stop)
                {
                    try
                    {
                        foreach (string f in Directory.GetFiles(_b.Folder, "look-*.json").Where(f => !f.EndsWith(".out.json") && !done.Contains(f)))
                        {
                            if (Js.ReadFile(f, out _) is not JObject q) continue;
                            done.Add(f);
                            string a, to = f.Substring(0, f.Length - 5) + ".out.json";
                            lock (_asked) { _asked.Add(q); a = Silent ? null : _answer(q); }
                            if (a == null) continue;
                            File.WriteAllText(to + ".part", a, new UTF8Encoding(false));
                            for (int i = 0; ; i++) try { File.Move(to + ".part", to, true); break; } catch (Exception e) when (i < 20 && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(20); }
                        }
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                    Thread.Sleep(5);
                }
            }

            public void Dispose() { _stop = true; _module.Join(); }

            /// <summary>The answer the module would give, in the contract's shape.</summary>
            private string Checked(JObject q)
            {
                string who = (string)q["for"], from = string.IsNullOrEmpty(who) ? (string)q["from"] : who;
                JArray see = q["see"] as JArray ?? new JArray(), hidden = q["hidden"] as JArray ?? new JArray();
                var o = new JObject { ["id"] = q["id"], ["moment"] = _moment.DeepClone(), ["for"] = null, ["reach"] = new JObject(), ["spots"] = new JArray(), ["lines"] = 0, ["ms"] = 1.4, ["frames"] = 2, ["why"] = null };
                // a formation that isn't there or may not be known: nothing is looked at
                string missing = see.Concat(hidden).Select(r => Js.Str(r["name"])).Append(who).Append(from).Concat(Tries(q).Select(t => Js.Str(t["of"]))).FirstOrDefault(n => !string.IsNullOrEmpty(n) && Row(n)?["map"] == null);
                if (missing != null) { o["why"] = "there is no formation \"" + missing + "\" that may be looked at"; return o.ToString(Formatting.None); }
                bool keep = Js.Yes(q["keep"]);
                foreach (JObject t in Tries(q))
                {
                    double[] at = Js.Pair(t["at"]) ?? Js.Pair(Row(Js.Str(t["of"]))?["map"]) ?? new[] { X, Y };
                    string no = NoAt?.Invoke(at), name = null;
                    if (keep && no == null) { name = "spot " + _name++; Named.Add((name, at)); }
                    int free = Share == null ? 83 : Lines(Share(at)), seen = Seen == null ? 29 : Lines(Seen(at));
                    // with shares of my own all that is seen is also in reach; nobody named, nobody to shoot
                    int reach = string.IsNullOrEmpty(who) ? -1 : InRange ?? ReachAt?.Invoke(at) ?? (Share == null ? 71 : free), theirs = InRange ?? (Seen == null ? 13 : seen);
                    var row = new JObject
                    {
                        ["name"] = name, ["at"] = new JArray(at[0], at[1], 0), ["no"] = no, ["way"] = no == null && keep && !string.IsNullOrEmpty(from) ? Way : null,
                        ["see"] = no != null ? null : new JArray(see.Select(_ => new JObject { ["lines"] = 97, ["free"] = free, ["near"] = 64, ["far"] = 118, ["above"] = 9.3, ["in_range"] = reach })),
                        ["hidden"] = no != null ? null : new JArray(hidden.Select(h => new JObject { ["lines"] = 97, ["free"] = seen, ["in_range"] = h["name"] == null ? -1 : theirs })),
                        ["front"] = no == null && keep ? Front.DeepClone() : null
                    };
                    if (Inside != null) row["inside"] = no == null ? Inside : null;
                    ((JArray)o["spots"]).Add(row);
                }
                foreach (string n in hidden.Select(r => Js.Str(r["name"])).Append(who)) if (!string.IsNullOrEmpty(n)) o["reach"][n] = 125;
                o["from"] = null;
                if (!string.IsNullOrEmpty(from)) { JObject r = Row(from); o[string.IsNullOrEmpty(who) ? "from" : "for"] = new JObject { ["men"] = r["men"], ["file"] = Gap, ["rank"] = Gap, ["range"] = 131, ["pace"] = 2.4, ["eye"] = 1.7, ["width"] = r["width"], ["at"] = new JArray(r["map"][0], r["map"][1], 0) }; }
                return o.ToString(Formatting.None);
            }

            private JObject Row(string name) => name == null ? null : (JObject)_moment["own"].Concat(_moment["theirs"]).FirstOrDefault(r => string.Equals((string)r["name"], name.Trim(), StringComparison.OrdinalIgnoreCase));

            private JObject Wake(string kind, JObject moment)
            {
                double[] yard = Map(60, -20);
                return new JObject
                {
                    ["n"] = 1, ["kind"] = kind, ["about"] = new JObject { ["siege"] = _siege, ["campaign"] = "made up" }, ["frame"] = new JObject { ["x"] = X, ["y"] = Y, ["ax"] = Ax, ["ay"] = Ay },
                    ["ground"] = new JObject { ["scene"] = "made_up", ["folder"] = _files, ["edge"] = new JArray(_west, 10.0, 310.0, 10.0, 310.0, 310.0, _west, 310.0), ["siege"] = _siege, ["things"] = new JArray(new JObject { ["name"] = "the yard", ["kind"] = "place", ["x"] = yard[0], ["y"] = yard[1], ["z"] = 0.0 }) },
                    ["moment"] = moment
                };
            }

            private JObject Moment(bool fight) => new JObject
            {
                ["t"] = fight ? 90 : 0, ["to_come"] = 0, ["own"] = new JArray(One("archers", "archers", 120, -10, 5, 46, 1, true), One("infantry", "infantry", 300, 20, 0, 80, 1, true)),
                ["theirs"] = new JArray(One("their infantry", "infantry", 400, 120, 0, 90, -1, fight), One("their archers", "archers", 150, 130, 40, 60, -1, fight)), ["general"] = null
            };

            private JObject One(string name, string kind, int men, double ahead, double beside, double width, int facing, bool placed)
            {
                var r = new JObject { ["name"] = name, ["slot"] = 0, ["kind"] = kind, ["men"] = men };
                if (!placed) return r;
                double[] at = Map(ahead, beside);
                r["at"] = new JArray(ahead, beside); r["map"] = new JArray(at[0], at[1]); r["facing"] = new JArray(facing, 0); r["heading"] = new JArray(facing, 0);
                r["width"] = width; r["depth"] = 6.0; r["shape"] = "line"; r["speed"] = 0.0;
                return r;
            }
        }

        // ---------------------------------------------------------------- made-up ground

        private static double[] P(double x, double y, double z) => new[] { x, y, z };

        /// <summary>Full height as far as `flat` metres, then falling evenly to nothing at `end`.</summary>
        private static double Slope(double from, double flat, double end, double high) => from <= flat ? high : from >= end ? 0 : high * (end - from) / (end - flat);

        /// <summary>Walking ground piece by piece, given to a map by hand or written as its navmesh.bin.</summary>
        internal sealed class Mesh
        {
            private readonly List<double[]> _corners = new List<double[]>();
            private readonly List<(int[] corners, int group)> _faces = new List<(int[], int)>();
            /// <summary>The next faces get corners of their own, also where others lie at the same place.</summary>
            public bool Own;

            private int Corner(double[] p)
            {
                int i = Own ? -1 : _corners.FindIndex(c => c[0] == p[0] && c[1] == p[1] && c[2] == p[2]);
                if (i >= 0) return i;
                _corners.Add(p);
                return _corners.Count - 1;
            }

            public void Face(params double[][] corners) => _faces.Add((corners.Select(Corner).ToArray(), 0));

            /// <summary>A piece between two corners, z0 high at its left side and z1 at its right. leftTo: its left side reaches up to there instead, so that it shares the whole side of a larger piece.</summary>
            public void Quad(double x0, double y0, double x1, double y1, double z0, double z1, int group = 0, double? leftTo = null)
                => _faces.Add((new[] { P(x0, y0, z0), P(x1, y0, z1), P(x1, y1, z1), P(x0, leftTo ?? y1, z0) }.Select(Corner).ToArray(), group));

            /// <summary>Many at once, their corners already numbered.</summary>
            public void Take(List<double[]> corners, List<int[]> faces) { _corners.AddRange(corners); _faces.AddRange(faces.Select(f => (f, 0))); }

            public void Turn() => _faces.Reverse();

            /// <summary>What of this ground was shut in the last map made by hand.</summary>
            public double Shut;

            /// <summary>A map made by hand: all of this ground can be walked on by its grid; which of it men can get to MapReach says, and only that is given to the map. Its bare heights aren't known.</summary>
            public FieldMap ByHand(int[] joined = null)
            {
                var map = new FieldMap { X0 = 0, Y0 = 0, Step = 2, Nx = 71, Ny = 51, Walk = new byte[71 * 51] };
                for (int iy = 0; iy < map.Ny; iy++) for (int ix = 0; ix < map.Nx; ix++) if (_faces.Any(f => Over(f.corners, ix * 2, iy * 2))) map.Walk[iy * map.Nx + ix] = 1;
                float[] at = _corners.SelectMany(c => c).Select(v => (float)v).ToArray();
                List<int[]> faces = _faces.Select(f => f.corners).ToList();
                bool[] counts = MapReach.Of(at, faces, _faces.Select(f => f.group).ToList(), joined, out Shut);
                if (counts.Length != faces.Count) throw new InvalidDataException("MapReach.Of answers for " + counts.Length + " of " + faces.Count + " faces");
                map.Faces = new MapFaces(at, faces.Where((f, i) => counts[i]).ToList());
                return map;
            }

            private bool Over(int[] face, double x, double y)
            {
                int left = 0, right = 0;
                for (int k = 0; k < face.Length; k++)
                {
                    double[] a = _corners[face[k]], b = _corners[face[(k + 1) % face.Length]];
                    double s = (b[0] - a[0]) * (y - a[1]) - (b[1] - a[1]) * (x - a[0]);
                    if (s > 1e-9) left++; else if (s < -1e-9) right++;
                }
                return left == 0 || right == 0;
            }

            public FieldMap Read(double x0, double y0, double x1, double y1, int[] closed = null, int[] joined = null)
            {
                string folder = Path.Combine(_root, "map" + _folders++);
                Directory.CreateDirectory(folder);
                Write(Path.Combine(folder, "navmesh.bin"));
                return MapFiles.Read(folder, x0, y0, x1, y1, 1, false, null, closed, joined);
            }

            /// <summary>The file as the reader knows it: its mark, then one block, and in it corners, edges and faces.</summary>
            public void Write(string path)
            {
                var edges = new Dictionary<(int, int), int>();
                int Edge(int a, int b) { var k = (Math.Min(a, b), Math.Max(a, b)); if (!edges.TryGetValue(k, out int i)) edges[k] = i = edges.Count; return i; }
                foreach (var f in _faces) for (int k = 0; k < f.corners.Length; k++) Edge(f.corners[k], f.corners[(k + 1) % f.corners.Length]);
                var data = new MemoryStream();
                using (var w = new BinaryWriter(data, Encoding.ASCII, true))
                {
                    w.Write("NMG9".ToCharArray());
                    w.Write(_corners.Count);
                    foreach (double[] c in _corners) foreach (double v in c) w.Write((float)v);
                    w.Write(edges.Count);
                    foreach (var e in edges.OrderBy(e => e.Value)) { w.Write(e.Key.Item1); w.Write(e.Key.Item2); w.Write(new byte[16]); }
                    w.Write(_faces.Count);
                    foreach (var f in _faces)
                    {
                        w.Write(f.corners.Length);
                        foreach (int c in f.corners) w.Write(c);
                        for (int k = 0; k < f.corners.Length; k++) w.Write(Edge(f.corners[k], f.corners[(k + 1) % f.corners.Length]));
                        w.Write(0); w.Write(0); w.Write(f.group); w.Write(0); w.Write(0xFFFFFFFFu); w.Write((byte)0);
                    }
                }
                using (var w = new BinaryWriter(File.Create(path))) { w.Write("RNM1".ToCharArray()); w.Write(0); w.Write(Block(data.ToArray())); }
            }
        }

        /// <summary>A block with its head of 40 bytes, not packed.</summary>
        private static byte[] Block(byte[] data)
        {
            var m = new MemoryStream();
            using (var w = new BinaryWriter(m)) { w.Write(0); w.Write(0); w.Write((long)data.Length); w.Write((long)data.Length + 40); w.Write(new byte[16]); w.Write(data); }
            return m.ToArray();
        }

        /// <summary>A field of 320 by 320 m: its heights and where men can walk, in squares of 4 m, written as a map's files and read back.</summary>
        internal sealed class Land
        {
            private const int Cell = 4;
            /// <summary>How long each side of it is, in metres.</summary>
            public int Side = 320;
            public Func<double, double, double> Height = (x, y) => 0;
            public Func<double, double, bool> Walk = (x, y) => true;
            /// <summary>How high the walking ground lies, where that isn't the bare ground itself.</summary>
            public Func<double, double, double> Floor;
            /// <summary>A second floor above the first, with its height.</summary>
            public Func<double, double, bool> Upper;
            public double UpperFloor;
            /// <summary>Walking ground of any shape instead of the squares.</summary>
            public Mesh Ground;

            /// <summary>The map's files, as the game has them.</summary>
            public void Write(string folder)
            {
                Directory.CreateDirectory(folder);
                int n = Side / Cell;
                Mesh g = Ground;
                if (g == null)
                {
                    var corners = new List<double[]>();
                    var faces = new List<int[]>();
                    void Lay(Func<double, double, bool> walk, Func<double, double, double> floor)
                    {
                        int first = corners.Count;
                        for (int iy = 0; iy <= n; iy++) for (int ix = 0; ix <= n; ix++) corners.Add(P(ix * Cell, iy * Cell, floor(ix * Cell, iy * Cell)));
                        for (int iy = 0; iy < n; iy++) for (int ix = 0; ix < n; ix++)
                            if (walk((ix + 0.5) * Cell, (iy + 0.5) * Cell)) { int a = first + iy * (n + 1) + ix; faces.Add(new[] { a, a + 1, a + n + 2, a + n + 1 }); }
                    }
                    Lay(Walk, Floor ?? Height);
                    if (Upper != null) Lay(Upper, (x, y) => UpperFloor);
                    g = new Mesh();
                    g.Take(corners, faces);
                }
                g.Write(Path.Combine(folder, "navmesh.bin"));
                File.WriteAllText(Path.Combine(folder, "scene.xscene"), "<scene><levels><level name=\"base\" mask=\"1\"/></levels><terrain node_dimension_x=\"1\" node_dimension_y=\"1\" node_size=\"" + Side + "\" min_height=\"0\" max_height=\"65.535\"><layers/></terrain></scene>");
                Terrain(Path.Combine(folder, "terrain.bin"));
                using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "flora.bin")))) { w.Write("FLR2".ToCharArray()); w.Write(0); w.Write(0); }
            }

            public FieldMap Read()
            {
                string folder = Path.Combine(_root, "land" + _folders++);
                Write(folder);
                FieldMap map = MapFiles.Read(folder, 0, 0, Side, Side, 2, false, null, null, null);
                if (map.Fault != null || map.Walk == null || map.HeightAt(10, 10) == null) throw new InvalidDataException("my own made-up field can't be read: " + map.Fault);
                return map;
            }

            /// <summary>The heights as one grey picture of 16 bits, a point each metre.</summary>
            private void Terrain(string path)
            {
                int n = Side + 1;
                var rows = new MemoryStream();
                using (var z = new DeflateStream(rows, CompressionLevel.Fastest, true))
                    for (int y = 0; y < n; y++)
                    {
                        z.WriteByte(0);
                        for (int x = 0; x < n; x++) { int v = (int)Math.Round(Height(x, y) * 1000); z.WriteByte((byte)(v >> 8)); z.WriteByte((byte)v); }
                    }
                var png = new MemoryStream();
                void Big(uint v) { for (int s = 24; s >= 0; s -= 8) png.WriteByte((byte)(v >> s)); }
                void Chunk(string mark, byte[] d) { Big((uint)d.Length); png.Write(Encoding.ASCII.GetBytes(mark)); png.Write(d); Big(0); }
                Big(0x89504E47); Big(0x0D0A1A0A);
                Chunk("IHDR", new byte[] { 0, 0, n >> 8, n & 255, 0, 0, n >> 8, n & 255, 16, 0, 0, 0, 0 });
                Chunk("IDAT", new byte[] { 0x78, 0x01 }.Concat(rows.ToArray()).Concat(new byte[4]).ToArray());
                Chunk("IEND", new byte[0]);
                var square = new MemoryStream();
                using (var w = new BinaryWriter(square, Encoding.ASCII, true)) { w.Write((uint)png.Length); w.Write(png.ToArray()); }
                using (var w = new BinaryWriter(File.Create(path)))
                {
                    w.Write("ZGR6".ToCharArray()); w.Write(new byte[8]);
                    foreach (string part in new[] { "HGHT", "PRT2", "PRT3", "PRT4", "PRT5" }) { w.Write(part.ToCharArray()); w.Write(0); w.Write(112u); w.Write(0); w.Write(0); }
                    w.Write(0u);      // where the one square begins in the block
                    w.Write(Block(square.ToArray()));
                }
            }
        }

        // ---------------------------------------------------------------- helpers

        private static void Check(bool ok, string what) => Program.Check(ok, what);

        private static bool Walks(FieldMap map, double x, double y) => map.Walk != null && map.Walk[(int)Math.Round((y - map.Y0) / map.Step) * map.Nx + (int)Math.Round((x - map.X0) / map.Step)] != 0;
        private static bool Near(List<double> heights, params double[] should) => heights != null && heights.Count == should.Length && heights.Zip(should, (a, b) => Math.Abs(a - b) < 0.05).All(s => s);
        private static double Far(double[] a, double x, double y) => a == null ? double.PositiveInfinity : Math.Sqrt((a[0] - x) * (a[0] - x) + (a[1] - y) * (a[1] - y));
        private static double Closest(List<Candidate> all) => all.SelectMany((a, i) => all.Skip(i + 1).Select(b => Far(a.At, b.At[0], b.At[1]))).DefaultIfEmpty(double.PositiveInfinity).Min();
        /// <summary>1 when a direction leads straight to a place, 0 when square to it.</summary>
        private static double Toward(double[] face, double[] at, double[] to) => face == null || at == null ? -1 : (face[0] * (to[0] - at[0]) + face[1] * (to[1] - at[1])) / Far(at, to[0], to[1]);

        private static bool Same(JToken t, string json) => t != null && JToken.DeepEquals(t, JToken.Parse(json));
        private static bool All(List<JToken> all, params string[] json) => all != null && all.Count == json.Length && all.Zip(json, Same).All(s => s);

        /// <summary>The numbers in a text; a thousand may be written with a comma.</summary>
        private static List<double> Numbers(string text) => Regex.Matches(text ?? "", @"(?<![\w.])\d{1,3}(?:,\d{3})+(?!\d)|\d+(?:\.\d+)?").Select(m => double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture)).ToList();
        private static double V(Group g) => double.Parse(g.Value, CultureInfo.InvariantCulture);

        private static string Best(List<Candidate> all) => all.Count == 0 ? "none found" : "best of " + all.Count + ": " + Say(all[0].At) + ", room for " + all[0].Room;
        private static string Say(IEnumerable<double> p) => p == null ? "null" : "[" + string.Join(", ", p.Select(v => Num(Math.Round(v, 2)))) + "]";
        private static string Say(List<JToken> all) => all == null ? "null" : string.Join(", ", all.Select(t => t.ToString(Formatting.None)));
        private static string Short(string text) => text == null ? "null" : text.Length <= 220 ? text : text.Substring(0, 220) + "...";
        private static string Num(double d) => d.ToString(CultureInfo.InvariantCulture);
    }
}
