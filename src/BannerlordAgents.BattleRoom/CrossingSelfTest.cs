using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>Crossings on made-up ground, a metre a cell: what counts as one, how wide it is, what is said of it and how it is drawn (contract battle-crossings).</summary>
    internal static class CrossingSelfTest
    {
        private const int W = 400, H = 300;

        /// <summary>The field is 400 by 300 m; the army stands at [200, 40] and looks up it. A river runs across between 140 and 170 but for where `over` holds.</summary>
        private static byte[] Ground(Func<double, double, bool> blocked)
        {
            var walk = new byte[W * H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) walk[y * W + x] = (byte)(blocked(x, y) ? 0 : 1);
            return walk;
        }

        private static readonly List<double[]> Edge = new() { new[] { 0.0, 0 }, new[] { W - 1.0, 0 }, new[] { W - 1.0, H - 1 }, new[] { 0.0, H - 1 } };
        private static FieldCrossings Find(Func<double, double, bool> blocked, int most = 5, double narrow = 40, double[] start = null)
            => FieldCrossings.Find(Ground(blocked), W, H, 0, 0, 1, Edge, start ?? new[] { 200.0, 40 }, new[] { 0.0, 1 }, narrow, 30, 150, most);
        /// <summary>The same ground turned about [200, 155]: u across the river's ways, v along them.</summary>
        private static Func<double, double, bool> Turned(double by, Func<double, double, bool> blocked)
        {
            double sn = Math.Sin(by * Math.PI / 180), k = Math.Cos(by * Math.PI / 180);
            return (x, y) => blocked((x - 200) * k + (y - 155) * sn, -(x - 200) * sn + (y - 155) * k);
        }

        private static bool River(double y) => y >= 140 && y < 170;
        private static bool Near(double a, double b, double by) => Math.Abs(a - b) <= by;
        private static string Is(FieldCrossings c) => string.Join("; ", c.Told.Select(x => x.Name + " " + Js.At(x.Near) + " to " + Js.At(x.Far) + ", " + x.Length.ToString("0.0") + " long, " + x.Width.ToString("0.0") + " wide, round " + x.Round + ", others " + string.Join("+", x.Others)))
            + ", left out " + c.LeftOut + ", cut off " + c.CutOff;

        internal static void Run(Action<bool, string> check)
        {
            FieldCrossings c = Find((x, y) => River(y) && !(x >= 200 && x < 213));
            check(c.Told.Count == 1 && Near(c.Told[0].Width, 13, 1) && Near(c.Told[0].Length, 30, 6) && Near(c.Told[0].Near[1], 139, 4) && Near(c.Told[0].Far[1], 170, 4) && Near(c.Told[0].Narrow[0], 206, 2)
                && c.Told[0].Only && !c.CutOff && c.LeftOut == 0, "one bridge 13 m wide: " + Is(c));
            check(c.Told[0].Path.Count > 4 && c.Told[0].Path.All(p => p.Length == 3 && p[2] > 0) && Near(c.Told[0].Middle[1], 154.5, 4), "its way from end to end");
            c = Find((x, y) => River(y) && !(x >= 200 && x < 203));
            check(c.Told.Count == 1 && Near(c.Told[0].Width, 3, 1), "a bridge three metres wide: " + Is(c));

            // the same bridge over a river that runs aslant, by several angles
            foreach (double turn in new[] { 20.0, 45, 70 })
            {
                double s = Math.Sin(turn * Math.PI / 180), k = Math.Cos(turn * Math.PI / 180);
                c = Find((x, y) => { double u = (x - 200) * k + (y - 155) * s, v = -(x - 200) * s + (y - 155) * k; return Math.Abs(v) < 15 && Math.Abs(u) > 6.5; });
                check(c.Told.Count == 1 && Near(c.Told[0].Width, 13, 1.5) && Near(c.Told[0].Length, 30, 7), "aslant by " + turn + " degrees: " + Is(c));
            }

            // wide ones, straight and aslant: the ground beyond reaches into their mouths, and still each is as long as it is
            foreach ((double broad, double over) in new[] { (22.0, 40.0), (27, 30), (35, 30), (37, 30), (35, 70) })
                foreach (double turn in new[] { 0.0, 35, 90 })
                {
                    c = Find(Turned(turn, (u, v) => Math.Abs(v) < over / 2 && Math.Abs(u) > broad / 2));
                    check(c.Told.Count == 1 && Near(c.Told[0].Width, broad, 2) && Near(c.Told[0].Length, over, 7), "a way " + broad + " m wide over a river of " + over + " m, turned by " + turn + ": " + Is(c));
                }
            // two bridges of 12 m with 20 m of water between them, whichever way the river runs
            foreach (double turn in new[] { 0.0, 20, 35, 90, 200 })
            {
                c = Find(Turned(turn, (u, v) => Math.Abs(v) < 12.5 && !(Math.Abs(u) > 10 && Math.Abs(u) < 22)));
                check(c.Told.Count == 2 && c.Told.All(x => Near(x.Width, 12, 2) && x.Others.Count == 1 && Near(x.Length, 25, 7)), "two of 12 m with 20 m between them, turned by " + turn + ": " + Is(c));
            }
            // the same over narrower rivers, wider ones, and a ford with an island: none of them vanishes
            foreach ((double over, double water, double each) in new[] { (15.0, 20.0, 12.0), (15, 26, 9), (20, 20, 16), (20, 26, 12), (25, 20, 18), (28, 29, 14), (20, 14, 30), (60, 20, 12) })
                foreach (double turn in new[] { 0.0, 35, 90 })
                {
                    c = Find(Turned(turn, (u, v) => Math.Abs(v) < over / 2 && !(Math.Abs(u) > water / 2 && Math.Abs(u) < water / 2 + each)));
                    check(c.Told.Count == 2 && c.Told.All(x => Near(x.Width, each, 2.1) && x.Others.Count == 1), "two of " + each + " m with " + water + " m between them over " + over + " m, turned by " + turn + ": " + Is(c));
                }
            c = Find((x, y) => y >= 145 && y < 165 && !(x >= 175 && x < 225) || Math.Abs(x - 200) < 13 && Math.Abs(y - 155) < 8);
            check(c.Told.Count == 2 && c.Told.All(x => Near(x.Width, 12, 1.5)), "an island in a ford 50 m wide: " + Is(c));
            // a way that bends, with a rock that takes a small part of it
            c = Find((x, y) => y >= 90 && y < 230 && !(x >= 190 && x < 214 && y < 170) && !(x >= 190 && x < 270 && y >= 146 && y < 170) && !(x >= 246 && x < 270 && y >= 146) || Math.Abs(x - 202) < 4 && Math.Abs(y - 110) < 9);
            check(c.Told.Count == 1 && Near(c.Told[0].Width, 16, 2.5), "a rock in a way that bends only narrows it: " + Is(c));
            // a pillar near the end of a wide bridge counts as one in its middle does
            foreach (double off in new[] { -11.0, 0, 11 })
            {
                c = Find(Turned(0, (u, v) => Math.Abs(v) < 15 && Math.Abs(u) > 15 || Math.Abs(u) < 4 && Math.Abs(v - off) < 4));
                check(c.Told.Count == 1 && Near(c.Told[0].Width, 23, 2) && Near(c.Told[0].Length, 30, 5), "a pillar " + off + " m from the middle of a wide bridge: " + Is(c));
            }
            // a pillar takes its width off, and makes the bridge no shorter
            foreach (double turn in new[] { 0.0, 35 })
            {
                c = Find(Turned(turn, (u, v) => Math.Abs(v) < 30 && Math.Abs(u) > 15 || Math.Abs(u) < 4 && Math.Abs(v) < 4));
                check(c.Told.Count == 1 && Near(c.Told[0].Width, 22, 2) && Near(c.Told[0].Length, 60, 7), "a pillar of 8 m on a bridge 30 m wide, turned by " + turn + ": " + Is(c));
            }
            // a rock on the bank before a wide bridge doesn't lie in it
            c = Find((x, y) => River(y) && !(x >= 183 && x < 218) || Math.Abs(x - 200) < 12 && Math.Abs(y - 185) < 12);
            check(c.Told.Count == 1 && Near(c.Told[0].Width, 35, 2), "a rock before the bridge: " + Is(c));
            // with its back to the river, the one nearest to it comes first
            c = FieldCrossings.Find(Ground((x, y) => River(y) && !(x >= 100 && x < 110) && !(x >= 220 && x < 230) && !(x >= 300 && x < 310)), W, H, 0, 0, 1, Edge, new[] { 200.0, 60 }, new[] { 0.5, -1 });
            check(c.Told.Count == 3 && Near(c.Told[0].Narrow[0], 225, 5), "behind the army the nearest to it comes first: " + Is(c));

            c = Find((x, y) => River(y) && !(x >= 200 && x < 213) && !(x >= 270 && x < 276));
            check(c.Told.Count == 2 && c.Told[0].Name == "crossing 1" && Near(c.Told[0].Width, 13, 1) && Near(c.Told[1].Width, 6, 1) && c.Told[0].Others.SequenceEqual(new[] { "crossing 2" }) && c.Told[1].Others.SequenceEqual(new[] { "crossing 1" })
                && c.Told.All(x => x.Round == null && !x.Only), "two bridges, the one nearer to the line ahead first: " + Is(c));
            c = Find((x, y) => River(y) && !(x % 60 >= 20 && x % 60 < 30), 3);
            check(c.Told.Count == 3 && c.LeftOut > 0 && c.Told.All(x => x.Others.Count == 2 && x.OthersLeftOut == c.LeftOut), "more than are told: " + Is(c));

            c = Find((x, y) => River(y) && x < 250 && !(x >= 100 && x < 110));
            check(c.Told.Count == 1 && Near(c.Told[0].Width, 10, 1) && c.Told[0].Round is double r && r > 200 && !c.Told[0].Only, "a river that ends on the field leaves a way round: " + Is(c));
            c = Find((x, y) => River(y) && x < 375);
            check(c.Told.Count == 1 && Near(c.Told[0].Width, 25, 2) && c.Told[0].Only, "the gap between the river's end and the field's edge: " + Is(c));

            check(Find((x, y) => false).Told.Count == 0 && !Find((x, y) => false).CutOff, "open ground has none");
            check(Find((x, y) => River(y) && !(x >= 150 && x < 210)).Told.Count == 0, "a gap 60 m wide is none");
            check(Find((x, y) => River(y) && !(x >= 150 && x < 210), narrow: 80).Told.Count == 1, "but it is when so much counts as narrow");
            c = Find((x, y) => River(y));
            check(c.Told.Count == 0 && c.CutOff, "a river without a bridge cuts part of the field off: " + Is(c));
            c = Find((x, y) => River(y) && !(x >= 200 && x < 213) || Math.Abs(x - 100) < 25 && Math.Abs(y - 105) < 18);
            check(c.Told.Count == 1 && Near(c.Told[0].Width, 13, 1), "a rock beside the river makes none of the gap between them: " + Is(c));
            c = Find((x, y) => River(y) && !(x >= 200 && x < 213) || Math.Abs(x - 206) < 3 && Math.Abs(y - 155) < 3);
            check(c.Told.Count == 1 && Near(c.Told[0].Width, 8, 1.5), "what a pillar on the bridge takes is off its width: " + Is(c));
            bool Small(double y) => y >= 140 && y < 160;
            c = Find((x, y) => Small(y) && !(x >= 190 && x < 199) && !(x >= 213 && x < 222));
            check(c.Told.Count == 2 && c.Told.All(x => Near(x.Width, 9, 1) && x.Others.Count == 1 && x.Round == null), "two bridges of 9 m with 14 m of water between them are two: " + Is(c));
            c = Find((x, y) => Small(y) && !(x >= 180 && x < 192) && !(x >= 212 && x < 224));
            check(c.Told.Count == 2 && c.Told.All(x => Near(x.Width, 12, 1)), "also when they would be too wide together: " + Is(c));
            c = Find((x, y) => y >= 120 && y < 190 && !(x >= 190 && x < 210) || Math.Abs(x - 200) < 3 && Math.Abs(y - 155) < 12);
            check(c.Told.Count == 1 && Near(c.Told[0].Width, 15, 1.5), "what runs along a third of a long one only narrows it: " + Is(c));
            c = Find((x, y) => y >= 120 && y < 190 && !(x >= 190 && x < 210) || Math.Abs(x - 200) < 3 && Math.Abs(y - 155) < 25);
            check(c.Told.Count == 2 && c.Told.All(x => Near(x.Width, 7.5, 1.5) && x.Others.Count == 1), "what runs along most of it leaves two: " + Is(c));
            c = Find((x, y) => River(y) && !(x >= 170 && x < 214) || Math.Abs(x - 192) < 3 && Math.Abs(y - 155) < 3);
            check(c.Told.Count == 0, "a single rock in a wide gap makes no crossing: " + Is(c));
            c = Find((x, y) => River(y) && !(x >= 200 && x < 213) || y >= 230 && y < 260 && !(x >= 80 && x < 100 && y < 252));
            check(c.Told.Count == 1 && c.CutOff, "a bay is none: " + Is(c));
            c = Find((x, y) => River(y) && !(x >= 200 && x < 213), start: new[] { 200.0, 155 });
            check(c.Told.Count == 1, "a start nobody can stand on is moved to where somebody can: " + Is(c));
            // the army stands below a first river without a bridge, the crossing lies over a second one: neither end can be reached
            c = Find((x, y) => y >= 90 && y < 100 || y >= 180 && y < 210 && !(x >= 200 && x < 213));
            check(c.Told.Count == 1 && c.CutOff && Near(c.Told[0].Near[1], 179, 4) && Near(c.Told[0].Far[1], 210, 4), "where neither end can be reached the nearer in a straight line is near: " + Is(c));
            // every one is counted, and none that isn't told passes for a way round without a crossing
            c = Find((x, y) => River(y) && !(x % 28 >= 10 && x % 28 < 15));
            check(c.Told.Count == 5 && c.LeftOut == 9 && c.Told.All(x => x.Round == null && x.Others.Count == 4 && x.OthersLeftOut == 9), "fourteen bridges: " + Is(c));
            // thirty-two gaps between two rocks lie nearer to the line ahead than the two bridges: they are none, and the bridges are told all the same
            const int wide = 1000, deep = 600;
            var broken = new byte[wide * deep];
            for (int y = 0; y < deep; y++)
                for (int x = 0; x < wide; x++)
                {
                    int u = (x - 48) % 118, v = (y - 60) % 79;
                    bool rocks = x >= 48 && x < 48 + 8 * 118 && y >= 60 && y < 60 + 4 * 79 && v < 31 && (u < 31 || u >= 39 && u < 70), river = y >= 420 && y < 450 && !(x >= 20 && x < 30) && !(x >= 970 && x < 980);
                    broken[y * wide + x] = (byte)(rocks || river ? 0 : 1);
                }
            double[][] corners = { new[] { 0.0, 0 }, new[] { wide - 1.0, 0 }, new[] { wide - 1.0, deep - 1 }, new[] { 0.0, deep - 1 } };
            FieldCrossings Broken(double seconds) => FieldCrossings.Find(broken, wide, deep, 0, 0, 1, corners, new[] { 500.0, 20 }, new[] { 0.0, 1 }, seconds: seconds);
            c = Broken(0);
            check(c.Told.Count == 2 && c.LeftOut == 0 && c.Ways >= 34 && c.Told.All(x => Near(x.Width, 10, 1) && x.Others.Count == 1 && x.Round == null), "two bridges behind many small gaps: " + Is(c) + "; " + c.Ways + " looked at in " + c.Took.ToString("0.0") + " s");
            check(Broken(0.000001) == null, "a search that takes too long knows nothing");
            check(FieldCrossings.Find(null, 10, 10, 0, 0, 1, Edge, new[] { 0.0, 0 }, new[] { 1.0, 0 }).Told.Count == 0 && FieldCrossings.Find(new byte[9], 3, 3, 0, 0, 1, null, new[] { 0.0, 0 }, new[] { 1.0, 0 }).Told.Count == 0, "no walking ground, no crossings");

            // what is read of them
            var f = new Frame(200, 40, 0, 1);
            FieldCrossings Made(int left, bool cut, params FieldCrossing[] l) => new() { Told = l.ToList(), LeftOut = left, CutOff = cut };
            FieldCrossing One(int n, double width, double? round = null, int leftOut = 0, params string[] others) => new() { Name = "crossing " + n, Near = new[] { 200.0, 140 }, Far = new[] { 200.0, 170 }, Middle = new[] { 200.0, 155 }, Narrow = new[] { 200.0, 155 }, Length = 30.2, Width = width, Round = round, Others = others.ToList(), OthersLeftOut = leftOut };
            const string size = "near end [100, 0], far end [130, 0], 30 m long, 9 m wide at its narrowest: 6 men abreast in a line, 12 in a shield wall. ", names = "Whether one is a bridge or a ford isn't known. In an order \"crossing 1\" can stand as a place, and so can \"crossing 1, near end\" and \"crossing 1, far end\".",
                head = "Crossings, narrow ways with ground nobody can cross on both sides:", cutOff = "Part of the field can't be reached on foot from where you stood at the start.";
            void Same(FieldCrossings m, string what, params string[] want) { List<string> got = Crossings.Lines(m, f); check(got.SequenceEqual(want), what + ": " + string.Join(" / ", got)); }
            Same(Made(0, false), "none", "Crossings: none.");
            Same(Made(0, true), "none, and cut off", "Crossings: none. " + cutOff);
            Same(Made(0, false, One(1, 9.2)), "the only way", head, "- crossing 1: " + size + "There is no other way to the ground beyond it.", names);
            Same(Made(2, true, One(1, 9.2, 640.4, 0, "crossing 2"), One(2, 9.2, null, 2, "crossing 1")), "others, a way round, some left out", head, "- crossing 1: " + size + "Crossing 2 leads there too. There is also a way round without a crossing, 640 m.",
                "- crossing 2: " + size + "Crossing 1, and 2 more that aren't told here, lead there too.", "2 more crossings lie farther to the side.", cutOff, names);
            Same(Made(1, false, One(1, 0.9, null, 1)), "one man wide, one left out", head, "- crossing 1: near end [100, 0], far end [130, 0], 30 m long, 1 m wide at its narrowest: 1 man abreast in a line, 1 in a shield wall. 1 crossing that isn't told here leads there too.", "1 more crossing lies farther to the side.", names);
            check(Crossings.OtherWays(One(1, 9, 300)) == "There is a way round without a crossing, 300 m." && Crossings.OtherWays(One(1, 9, null, 0, "crossing 2", "crossing 3")) == "Crossings 2 and 3 lead there too.", "other ways");

            // for the game
            JObject j = Crossings.ForTheGame(Made(0, false, One(1, 9.2)), (x, y) => 3);
            List<BannerlordAgents.Battle.BattleCrossing> back = BannerlordAgents.Battle.BattleCrossings.Read(j.ToString());
            check(back.Count == 1 && back[0].Name == "crossing 1" && back[0].Near.SequenceEqual(new[] { 200.0, 140, 3 }) && back[0].Ahead.SequenceEqual(new[] { 0.0, 1 }) && back[0].Width == 9.2 && back[0].Lines.Count == 2
                && back[0].Places().Select(p => p.Key).SequenceEqual(new[] { "crossing 1", "crossing 1, near end", "crossing 1, far end" }), "the game reads what was written for it: " + j.ToString(Newtonsoft.Json.Formatting.None));
            check(BannerlordAgents.Battle.BattleCrossings.Read("{\"crossings\": [{\"name\": \"crossing 1\"}, 5, {\"near\": [1, 2, 3]}]}").Count == 0 && BannerlordAgents.Battle.BattleCrossings.Read("no").Count == 0 && BannerlordAgents.Battle.BattleCrossings.Read("{}").Count == 0, "what can't be read is left out");

            // drawn
            var map = new FieldMap { X0 = 0, Y0 = 0, Step = 1, Nx = W, Ny = H, Walk = Ground((x, y) => River(y) && !(x >= 200 && x < 213)) };
            JObject wake = new() { ["kind"] = "field", ["frame"] = f.ToJson(), ["ground"] = new JObject { ["edge"] = new JArray(0, 0, W - 1, 0, W - 1, H - 1, 0, H - 1), ["zone"] = new JArray(100, 10, 300, 10, 300, 80, 100, 80) } };
            var moment = new JObject { ["t"] = 1, ["own"] = new JArray(), ["theirs"] = new JArray() };
            FieldCrossings real = Find((x, y) => River(y) && !(x >= 200 && x < 213));
            Picture with = BattlePictures.Field(wake, moment, map, 672, false, real), without = BattlePictures.Field(wake, moment, map, 672);
            PictureMark mark = with.Marks.SingleOrDefault(m => m.Kind == "crossing");
            double[] at = f.FromMap(real.Told[0].Middle[0], real.Told[0].Middle[1]), there = with.ToPicture(at[0], at[1]);
            check(mark != null && mark.Name == "crossing 1" && Near(mark.X, there[0], 2) && Near(mark.Y, there[1], 2) && !with.NotKnown.Contains("crossings") && without.NotKnown.Contains("crossings") && !with.NotKnown.Contains("bridges"), "a crossing in the picture");
            Picture Close(double ahead)
            {
                var one = new JObject { ["name"] = "a", ["kind"] = "infantry", ["men"] = 30, ["at"] = new JArray(ahead, 0), ["facing"] = new JArray(1, 0), ["width"] = 20, ["depth"] = 5, ["speed"] = 0, ["heading"] = new JArray(1, 0) };
                return BattlePictures.Formation(wake, new JObject { ["t"] = 1, ["own"] = new JArray(one), ["theirs"] = new JArray() }, "a", null, map, 672, real);
            }
            Picture far = Close(0), part = Close(70), by = Close(115);
            PictureMark seen = part.Marks.SingleOrDefault(m => m.Kind == "crossing");
            check(far.Marks.All(m => m.Kind != "crossing") && !far.NotKnown.Contains("crossings") && by.Marks.Any(m => m.Kind == "crossing"), "a picture of a part of the field names only what lies in it");
            check(seen != null && (part.OriginY - seen.Y) * part.MetresPerPoint is double up && up > 95 && up < 114 && Near((seen.X - part.OriginX) * part.MetresPerPoint, real.Told[0].Middle[0] - 200, 10), "of a crossing that lies half in it the name stands at the half that does");
            bool Zone(JObject w) => BattlePictures.Field(w, moment, map, 672).Marks.Any(m => m.Kind == "zone");
            JObject Of(string kind, params (string k, JToken v)[] more) { var w = (JObject)wake.DeepClone(); w["kind"] = kind; foreach ((string k, JToken v) in more) w[k] = v; return w; }
            check(Zone(wake) && !Zone(Of("field", ("sets_down", false))) && !Zone(Of("fight")) && !Zone(Of("event")) && Zone(Of("words")) && !Zone(Of("words", ("fight", true))), "the zone is drawn only while men can be set down");
            check(FieldCrossings.Beside(map.Walk, W, H, 0, 0, 1, 206, 155, 0, 1) is double w1 && Near(w1, 13, 1.5) && FieldCrossings.Beside(map.Walk, W, H, 0, 0, 1, 206, 60, 0, 1) >= 200 && FieldCrossings.Beside(map.Walk, W, H, 0, 0, 1, 20, 155, 0, 1) == 0, "how wide men can stand side by side");
        }
    }
}
