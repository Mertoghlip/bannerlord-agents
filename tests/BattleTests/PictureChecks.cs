using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace BattleTests
{
    /// <summary>
    /// The unit battle-picture (ontology/units.yaml): the field from above. Written from the unit's entries and its contract alone, without seeing the code; each check begins with
    /// the id of the entry it tests, or with "contract". Marks, places and sizes are tested, not looks: whether names can be read at the small size and kinds be told apart at a
    /// glance is for a reader, as are when each picture is sent, that a map's file is trusted only after a comparison (battle-picture.file-trusted), and what the module leaves out.
    /// </summary>
    internal static class PictureChecks
    {
        private static readonly string[] Kinds = { "height", "wood", "water", "bridge", "crossing", "blocked", "edge", "zone", "wall", "breach", "gate", "ladder", "tower", "ram", "engine", "post", "place", "own", "theirs", "general", "ruler", "words" };
        private const string Heights = "heights", Woods = "woods", Water = "water", Crossings = "crossings", Walking = "where men can walk", TheirPlaces = "where their formations stand", TheEdge = "the field's edge", SingleMen = "its single men";

        internal static void Run(string root)
        {
            Program.Part("contract: size and file", SizeAndFile);
            foreach (Frame f in new[] { new Frame(0, 0, 0), new Frame(512, 640, 90), new Frame(-300, 1200, 217), new Frame(812.5, 95, 337) })
                Program.Part("battle-picture.which-way-up: " + f, () => PlacesAndNames(f));
            Program.Part("battle-picture.armies-show", BlocksAndWays);
            Program.Part("battle-picture.zone-while-placing", ZoneWhilePlacing);
            Program.Part("battle-picture.edges-numbered", Rulers);
            Program.Part("battle-placing.blind", BeforeTheFight);
            Program.Part("battle-picture.not-known", NotKnown);
            Program.Part("battle-talk.not-where-i-am", NotWhereIAm);
            Program.Part("battle-picture.field-shows", WoodsAndBlockedGround);
            Program.Part("contract: the whole edge", WholeEdge);
            Program.Part("battle-picture.siege-shows", Siege);
            Program.Part("battle-picture.close-look", OneFormation);
            Program.Part("contract: odd rows", OddRows);
            Program.Part("battle-picture.painted-trees", PaintedWoods);
            Program.Part("battle-picture.wall-from-ground", GroundOnWalls);
            Program.Part("battle-picture.field-shows: told apart", ToldApart);
            Program.Part("battle-picture.siege-shows: places found in the map", FoundPlaces);
            Program.Part("battle-picture.close-look: whom it is asked for", AskedFor);
            Program.Part("contract: men that can't be placed", OddMen);
            Program.Part("contract: other language settings", Languages);
            Program.Part("contract: what is handed in", LeftUnchanged);
            Program.Part("battle-picture.map-files: the field of Dec 23, 12:00", RealField);
        }

        // ---------- size and file ----------

        private static void SizeAndFile()
        {
            var f = new Frame(512, 640, 20);
            foreach ((int asked, int side) in new[] { (336, 336), (672, 672), (1008, 1008), (1512, 1512), (1000, 980), (699, 672) })
            {
                Picture p = BattlePictures.Field(Wake(f, "fight"), Fight(f), Map(f), asked);
                Pixels x = Pixels.Of(p.Png);
                Check(p.Side == side && x != null && x.Width == side && x.Height == side && x.IsPng, "contract: asked for " + asked + " points, the picture is a PNG of " + side + " by " + side + " (Side " + p.Side + ", " + (x == null ? "no picture" : x.Width + " by " + x.Height) + ")");
                Check(x != null && x.Colours() >= 8 && p.Marks.All(m => Inside(m.X, m.Y, p.Side)), "battle-picture.ground-picture: something is drawn, and every mark lies inside, " + side + " (" + (x?.Colours() ?? 0) + " colours; outside: " + Words(p.Marks.Where(m => !Inside(m.X, m.Y, p.Side)).Select(m => m.Kind + " " + m.Text)) + ")");
            }
        }

        // ---------- places and names ----------

        private static void PlacesAndNames(Frame f)
        {
            JObject wake = Wake(f, "event"), moment = Fight(f);
            Picture p = BattlePictures.Field(wake, moment, Map(f), 1008);
            double[] o = p.ToPicture(0, 0), ahead = p.ToPicture(100, 0), beside = p.ToPicture(0, 100), both = p.ToPicture(-50, 200);
            Check(Near(ahead[0], o[0]) && ahead[1] < o[1] - 1, "battle-picture.which-way-up: ahead is up, " + f + " (" + Dot(o) + " to " + Dot(ahead) + ")");
            Check(Near(beside[1], o[1]) && beside[0] > o[0] + 1, "contract: beside is to the right, " + f + " (" + Dot(o) + " to " + Dot(beside) + ")");
            Check(Near((o[1] - ahead[1]) * p.MetresPerPoint, 100, 0.5) && Near((beside[0] - o[0]) * p.MetresPerPoint, 100, 0.5) && Near(both[0], 2 * beside[0] - o[0], 0.5) && Near(both[1], o[1] + (o[1] - ahead[1]) / 2, 0.5),
                  "contract: one scale both ways, the one MetresPerPoint tells, " + f + " (" + Num(p.MetresPerPoint) + " m a point)");

            // exactly the formations the moment holds, each at its place, with its name and men
            foreach (string kind in new[] { "own", "theirs" })
            {
                var rows = moment[kind].OfType<JObject>().ToList();
                var marks = p.Marks.Where(m => m.Kind == kind).ToList();
                Check(marks.Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(rows.Select(r => (string)r["name"]).OrderBy(n => n, StringComparer.Ordinal)), "battle-picture.armies-show: every formation of '" + kind + "' is drawn once, with the name it has in the words, " + f + " (" + Words(marks.Select(m => m.Name)) + ")");
                string[] away = rows.Where(r => marks.Any(m => m.Name == (string)r["name"] && !At(p, m, r["at"]))).Select(r => r["name"] + " at " + Dot(marks.First(m => m.Name == (string)r["name"])) + ", not " + Dot(p.ToPicture((double)r["at"][0], (double)r["at"][1]))).ToArray();
                Check(away.Length == 0, "battle-picture.armies-show: each stands where the moment has it, " + kind + ", " + f + " (" + Words(away) + ")");
                string[] texts = rows.Where(r => !marks.Any(m => m.Name == (string)r["name"] && Holds(m.Text, (string)r["name"], (int)r["men"]))).Select(r => (string)r["name"]).ToArray();
                Check(texts.Length == 0, "battle-picture.armies-show: name and men are written on each, " + kind + ", " + f + " (" + Words(marks.Select(m => m.Text)) + ")");
            }
            var general = p.Marks.Where(m => m.Kind == "general").ToList();
            Check(general.Count == 1 && general[0].Name == "Zaya" && At(p, general[0], moment["general"]["at"]), "contract: its general stands at his place, " + f + " (" + Words(general.Select(m => m.Name + " " + Dot(m))) + ")");
            Check(p.Marks.All(m => Kinds.Contains(m.Kind)), "contract: every mark has one of the agreed kinds (" + Words(p.Marks.Select(m => m.Kind).Where(k => !Kinds.Contains(k)).Distinct()) + ")");
            Check(p.Marks.Count(m => m.Kind == "edge") == 1 && p.Marks.All(m => m.Kind != "zone"), "battle-picture.zone-while-placing: the field's edge is one mark, and in the fight no zone is drawn, " + f + " (" + p.Marks.Count(m => m.Kind == "edge") + " and " + p.Marks.Count(m => m.Kind == "zone") + ")");
            Check(p.Marks.All(m => m.Name == null || m.Text != null && m.Text.Contains(m.Name)), "battle-picture.names-same: what has a name has it written on it");

            // later in the battle
            moment["general"] = null;
            ((JArray)moment["theirs"]).RemoveAt(0);
            p = BattlePictures.Field(wake, moment, Map(f), 672);
            Check(p.Marks.All(m => m.Kind != "general") && p.Marks.Count(m => m.Kind == "theirs") == 1, "battle-picture.when-sent: the next picture shows the field as it is then: no fallen general, no formation that is gone");
        }

        // ---------- blocks: how wide and deep, which way ----------

        private static void BlocksAndWays()
        {
            // one large block, 200 m wide and 60 deep, compared point by point with the field without it
            foreach (Frame f in new[] { new Frame(0, 0, 0), new Frame(512, 640, 217) })
                foreach (string side in new[] { "own", "theirs" })
                    foreach (double[] facing in new[] { new[] { 1.0, 0.0 }, new[] { 0.0, 1.0 }, new[] { -0.6, -0.8 } })
                    {
                        JObject moment = Alone(f, side, facing, facing, 0);
                        Picture p = BattlePictures.Field(Wake(f, "fight"), moment, null, 1008);
                        ((JArray)moment[side]).Clear();
                        Pixels with = Pixels.Of(p.Png), without = Pixels.Of(BattlePictures.Field(Wake(f, "fight"), moment, null, 1008).Png);
                        double[] Corner(double forward, double aside) => p.ToPicture(200 + facing[0] * forward - facing[1] * aside, 20 + facing[1] * forward + facing[0] * aside);
                        bool Seen(double forward, double aside) { double[] c = Corner(forward, aside); return with.Changed(without, c[0], c[1], 3); }
                        string what = side + " facing [" + Num(facing[0]) + ", " + Num(facing[1]) + "], " + f;
                        Check(Seen(0, -100) && Seen(0, 100) && Seen(-60, -100) && Seen(-60, 100), "contract: a formation's block is as wide as it is and reaches its depth back from the front rank, " + what + " (front " + Seen(0, -100) + ", " + Seen(0, 100) + "; back " + Seen(-60, -100) + ", " + Seen(-60, 100) + ")");
                        // a block drawn too far reaches past a whole side; its name may stand at some spot beside it, but never all along
                        double[] across = { -95, -45, 0, 45, 95 }, along = { -8, -22, -38, -52 };
                        string[] over = new[] { (across.All(x => Seen(60, x)), "ahead of its front"), (across.All(x => Seen(-90, x)), "behind it"), (along.All(x => Seen(x, -130)), "to its left"), (along.All(x => Seen(x, 130)), "to its right") }.Where(o => o.Item1).Select(o => o.Item2).ToArray();
                        Check(over.Length == 0, "battle-picture.armies-show: and no farther, so that the way it faces is seen, " + what + " (drawn all along: " + Words(over) + ")");
                    }

            var g = new Frame(400, 300, 77);
            Pixels Draw(JObject moment) => Pixels.Of(BattlePictures.Field(Wake(g, "fight"), moment, null, 1008).Png);
            foreach (string side in new[] { "own", "theirs" })
            {
                Pixels ahead = Draw(Alone(g, side, new[] { 1.0, 0.0 }, new[] { 1.0, 0.0 }, 3));
                Check(!ahead.Same(Draw(Alone(g, side, new[] { 1.0, 0.0 }, new[] { 0.0, -1.0 }, 3))), "battle-picture.armies-show: the way it moves is seen, also when it isn't the way it faces, " + side);
                Check(!ahead.Same(Draw(Alone(g, side, new[] { 1.0, 0.0 }, new[] { 1.0, 0.0 }, 0))), "battle-picture.armies-show: one that stands looks other than one that moves, " + side);
            }
            JObject own = Alone(g, "own", new[] { 1.0, 0.0 }, new[] { 1.0, 0.0 }, 0), theirs = Alone(g, "theirs", new[] { 1.0, 0.0 }, new[] { 1.0, 0.0 }, 0);
            Check(!Draw(own).Same(Draw(theirs)), "contract: its own and mine can be told apart by more than the name");
        }

        /// <summary>One large formation alone on the field, its front's middle at [200, 20]; it has the same name on either side.</summary>
        private static JObject Alone(Frame f, string side, double[] facing, double[] heading, double speed)
        {
            JObject row = Row(f, "wing", "infantry", 500, 200, 20, facing, 200, 60, true);
            row["heading"] = new JArray(heading[0], heading[1]);
            row["speed"] = speed;
            return new JObject { ["t"] = 5.0, ["to_come"] = 0, ["own"] = side == "own" ? new JArray(row) : new JArray(), ["theirs"] = side == "own" ? new JArray() : new JArray(row), ["general"] = null };
        }

        // ---------- rulers ----------

        private static void Rulers()
        {
            foreach (int side in new[] { 1008, 672 })
                foreach (Frame f in new[] { new Frame(0, 0, 0), new Frame(300, 700, 143) })
                {
                    Picture p = BattlePictures.Field(Wake(f, "fight"), Fight(f), null, side);
                    var rulers = p.Marks.Where(m => m.Kind == "ruler").ToList();
                    string[] odd = rulers.Where(m => !int.TryParse(m.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)).Select(m => m.Text).ToArray();
                    Check(rulers.Count > 0 && odd.Length == 0, "contract: the numbers along the edges are bare numbers, " + side + ", " + f + " (" + rulers.Count + "; not: " + Words(odd) + ")");
                    // along the bottom metres beside, along the left metres ahead; in the corner a number may be either
                    var bottom = new List<int>();
                    var left = new List<int>();
                    var wrong = new List<string>();
                    foreach (PictureMark m in rulers.Except(rulers.Where(r => odd.Contains(r.Text))))
                    {
                        int v = int.Parse(m.Text, CultureInfo.InvariantCulture);
                        double least = Math.Min(10, 0.3 * 50 / p.MetresPerPoint);
                        bool low = m.Y > 0.9 * p.Side, atLeft = m.X < 0.1 * p.Side;
                        if (low && Math.Abs(p.ToPicture(0, v)[0] - m.X) <= least) bottom.Add(v);
                        else if (atLeft && Math.Abs(p.ToPicture(v, 0)[1] - m.Y) <= least) left.Add(v);
                        else wrong.Add(v + " at " + Dot(m));
                    }
                    Check(wrong.Count == 0, "battle-picture.edges-numbered: each number stands where that many metres are, beside along the bottom, ahead along the left, " + side + ", " + f + " (wrong: " + Words(wrong) + ")");
                    foreach ((string which, List<int> values, double from, double to) in new[] { ("bottom", bottom, Beside(p, 0), Beside(p, p.Side)), ("left", left, Ahead(p, p.Side), Ahead(p, 0)) })
                    {
                        values.Sort();
                        int[] steps = values.Zip(values.Skip(1), (a, b) => b - a).Distinct().ToArray();
                        Check(steps.Length == 1 && (steps[0] == 50 || steps[0] == 100) && values.First() - from <= 1.7 * steps[0] && to - values.Last() <= 1.7 * steps[0], "contract: one every 50 or 100 m along the whole " + which + ", " + side + ", " + f + " (" + Words(values.Select(v => v.ToString())) + "; the picture reaches from " + Num(Math.Round(from)) + " to " + Num(Math.Round(to)) + ")");
                    }
                }
        }

        // ---------- before the fight ----------

        private static void BeforeTheFight()
        {
            var f = new Frame(400, 300, 60);
            JObject moment = Fight(f);
            moment["theirs"] = new JArray(new JObject { ["name"] = "their infantry", ["slot"] = 0, ["kind"] = "infantry", ["men"] = 1200 }, new JObject { ["name"] = "their cavalry", ["slot"] = 2, ["kind"] = "cavalry", ["men"] = 300 });
            foreach (FieldMap map in new[] { Map(f), null })
            {
                Picture p = BattlePictures.Field(Wake(f, "field"), moment, map, 1008);
                Check(p.Marks.All(m => m.Kind != "theirs"), "battle-placing.blind: before the fight begins my formations aren't drawn (" + Words(p.Marks.Where(m => m.Kind == "theirs").Select(m => m.Text)) + ")");
                Check(p.Marks.Count(m => m.Kind == "own") == 3, "battle-talk.full-at-start: its own are");
                Check(p.NotKnown.Contains(TheirPlaces) && Written(p, TheirPlaces), "battle-picture.not-known: and the picture says that their places aren't known (" + Words(p.NotKnown) + ")");
            }
            Picture then = BattlePictures.Field(Wake(f, "fight"), Fight(f), null, 1008);
            Check(!then.NotKnown.Contains(TheirPlaces), "battle-picture.not-known: once the fight has begun it no longer says so (" + Words(then.NotKnown) + ")");
        }

        // ---------- what isn't known ----------

        private static void NotKnown()
        {
            var f = new Frame(400, 300, 200);
            JObject fight = Fight(f);
            var empty = new FieldMap { X0 = 0, Y0 = 0, Step = 5, Nx = 0, Ny = 0, Walk = new byte[0], Trees = new List<double[]>(), TreesListed = false, Wood = null, Fault = "nothing could be read" };
            FieldMap noTrees = Map(f), noWalk = Map(f), treesUnknown = Map(f);
            treesUnknown.TreesListed = false;
            noWalk.Walk = null;
            noWalk.Nx = noWalk.Ny = 0;
            foreach ((string what, FieldMap map, string[] words) in new[]
            {
                ("without the map's files", null, new[] { Heights, Woods, Water, Crossings, Walking }),
                ("with files of which nothing could be read", empty, new[] { Heights, Woods, Water, Crossings, Walking }),
                ("with a map that lists its trees and has none", noTrees, new[] { Heights, Water, Crossings }),
                ("with a map that names no trees", treesUnknown, new[] { Heights, Woods, Water, Crossings }),
                ("without the walking ground", noWalk, new[] { Heights, Water, Crossings, Walking })
            })
            {
                Picture p = BattlePictures.Field(Wake(f, "fight"), fight, map, 1008);
                Check(p.NotKnown.OrderBy(w => w, StringComparer.Ordinal).SequenceEqual(words.OrderBy(w => w, StringComparer.Ordinal)), "battle-picture.not-known: " + what + " these aren't known: " + Words(words) + " (it says: " + Words(p.NotKnown) + ")");
                string[] silent = words.Where(w => !Written(p, w)).ToArray();
                Check(silent.Length == 0, "battle-picture.not-known: each of them is written on the picture, " + what + " (missing: " + Words(silent) + ")");
                var guessed = p.Marks.Where(m => m.Kind == "water" || m.Kind == "bridge" || m.Kind == "crossing" || m.Kind == "height" || m.Kind == "wood" || m.Kind == "blocked").Select(m => m.Kind).Distinct().ToArray();
                Check(guessed.Length == 0, "battle-picture.not-known: and nothing is drawn by guessing, " + what + " (" + Words(guessed) + ")");
            }
        }

        // ---------- where I am ----------

        private static void NotWhereIAm()
        {
            var f = new Frame(400, 300, 200);
            JObject wake = Wake(f, "fight"), plain = Fight(f), more = Fight(f);
            var theirs = (JObject)more["theirs"][1];
            foreach (JProperty extra in JObject.Parse("{\"captain\": \"Aragorn\", \"player\": true, \"me\": true, \"general\": true, \"order\": \"charge\", \"morale\": 90, \"arrows\": 12, \"contact\": [\"infantry\"], \"mounted\": 1}").Properties().ToList()) theirs[extra.Name] = extra.Value;
            Picture a = BattlePictures.Field(wake, plain, Map(f), 1008), again = BattlePictures.Field(wake, plain, Map(f), 1008), b = BattlePictures.Field(wake, more, Map(f), 1008);
            Check(Pixels.Of(a.Png).Same(Pixels.Of(again.Png)), "contract: the same moment gives the same picture");
            Check(Pixels.Of(a.Png).Same(Pixels.Of(b.Png)) && a.Marks.Select(Whole).SequenceEqual(b.Marks.Select(Whole)), "battle-talk.not-where-i-am: whatever else a row of mine should hold (captain, general, order), the picture is the same as without it");
            Check(!b.Marks.Any(m => (m.Text ?? "").Contains("Aragorn")), "battle-talk.not-where-i-am: no captain of mine is named (" + Words(b.Marks.Select(m => m.Text).Where(t => (t ?? "").Contains("Aragorn"))) + ")");
        }

        // ---------- the zone ----------

        /// <summary>An army's zone is drawn while its men can be set down in it, and never else.</summary>
        private static void ZoneWhilePlacing()
        {
            foreach (Frame f in new[] { new Frame(0, 0, 0), new Frame(512, 640, 217) })
            {
                JObject Of(string kind, bool? setsDown = null, bool? mineInTheFight = null, bool zone = true)
                {
                    JObject w = Wake(f, kind);
                    if (setsDown != null) w["sets_down"] = setsDown;
                    if (mineInTheFight != null) { w["asks"] = "answer"; w["said"] = "what do you see"; w["level"] = "orders"; w["given"] = new JArray("archers"); w["fight"] = mineInTheFight; }
                    if (!zone) ((JObject)w["ground"]).Remove("zone");
                    return w;
                }
                Picture Draw(JObject wake) => BattlePictures.Field(wake, Fight(f), Map(f), 672);
                int Zones(JObject wake) => Draw(wake).Marks.Count(m => m.Kind == "zone");
                Check(Zones(Of("field")) == 1, "battle-picture.zone-while-placing: the message that asks for the plan shows the zone, one mark, " + f + " (" + Zones(Of("field")) + ")");
                Check(Zones(Of("field", false)) == 0 && Pixels.Of(Draw(Of("field", false)).Png).Same(Pixels.Of(Draw(Of("field", false, zone: false)).Png)), "battle-placing.none-told: where nobody is set down the same message shows none, in its marks or its points, " + f);
                string[] shown = new[] { "fight", "event", "asked", "reinforcements" }.Where(k => Zones(Of(k)) != 0).ToArray();
                Check(shown.Length == 0, "battle-picture.zone-while-placing: once the fight has begun no message shows it, " + f + " (shown with: " + Words(shown) + ")");
                int before = Zones(Of("words", null, false)), after = Zones(Of("words", null, true));
                Check(before == 1 && after == 0, "battle-picture.zone-while-placing: my lieutenant's picture has it before the fight and not in it, " + f + " (" + before + " and " + after + ")");
            }
        }

        // ---------- woods and blocked ground ----------

        private static void WoodsAndBlockedGround()
        {
            foreach (Frame f in new[] { new Frame(512, 640, 0), new Frame(-200, 900, 128) })
            {
                // two woods of 100 by 100 m, one of them thin; loose trees elsewhere; one tree alone
                var dense = new Patch(330, 200, 50);
                var thin = new Patch(100, -250, 50);
                var trees = new List<double[]>();
                foreach (double[] t in dense.Grid(5)) trees.Add(f.Map(t[0], t[1]));       // 400 a hectare
                foreach (double[] t in thin.Grid(7)) trees.Add(f.Map(t[0], t[1]));        // about 200
                Picture p = BattlePictures.Field(Wake(f, "fight"), Fight(f), Map(f, trees: trees), 1008);
                var wood = p.Marks.Where(m => m.Kind == "wood").ToList();
                Check(wood.Any(m => dense.Holds(p, m, 25)) && wood.Any(m => thin.Holds(p, m, 25)), "battle-picture.field-shows: ground with 200 trees a hectare or more is drawn as wood, where it stands, " + f + " (" + Words(wood.Select(m => Place(p, m))) + ")");
                Check(wood.All(m => dense.Holds(p, m, 25) || thin.Holds(p, m, 25)), "battle-picture.field-shows: and nowhere else, " + f);
                Check(!p.NotKnown.Contains(Woods), "battle-picture.not-known: woods that are listed are known (" + Words(p.NotKnown) + ")");

                trees = new Patch(300, 0, 300).Grid(24).Select(t => f.Map(t[0], t[1])).Append(f.Map(-100, 300)).ToList();       // 17 a hectare
                p = BattlePictures.Field(Wake(f, "fight"), Fight(f), Map(f, trees: trees), 1008);
                Check(p.Marks.All(m => m.Kind != "wood"), "battle-picture.wood-from: loose trees, 17 a hectare, are no wood, nor is a single one, " + f + " (" + Words(p.Marks.Where(m => m.Kind == "wood").Select(m => Place(p, m))) + ")");

                // two pieces nobody can cross
                var rock = new Patch(200, 300, 35);
                var cliff = new Patch(450, -200, 40);
                p = BattlePictures.Field(Wake(f, "fight"), Fight(f), Map(f, walk: (a, b) => rock.Covers(a, b) || cliff.Covers(a, b) ? (byte)0 : (byte)1), 1008);
                var blocked = p.Marks.Where(m => m.Kind == "blocked").ToList();
                Check(blocked.Any(m => rock.Holds(p, m, 8)) && blocked.Any(m => cliff.Holds(p, m, 8)), "battle-picture.field-shows: each piece of ground men can't cross is marked, on it, " + f + " (" + Words(blocked.Select(m => Place(p, m))) + ")");
                Check(blocked.All(m => rock.Holds(p, m, 8) || cliff.Holds(p, m, 8)), "battle-picture.walkable: and no ground where they can, " + f);
            }
        }

        // ---------- how much of the field ----------

        private static void WholeEdge()
        {
            foreach (Frame f in new[] { new Frame(0, 0, 0), new Frame(512, 640, 37) })
            {
                Picture p = BattlePictures.Field(Wake(f, "fight"), Fight(f), Map(f), 672);
                double[][] corners = EdgeCorners.Select(c => p.ToPicture(c[0], c[1])).ToArray();
                Check(corners.All(c => Inside(c[0], c[1], p.Side)), "contract: the whole edge is in the picture, " + f + " (" + Words(corners.Select(Dot)) + ")");
                double most = Math.Max(corners.Max(c => c[0]) - corners.Min(c => c[0]), corners.Max(c => c[1]) - corners.Min(c => c[1]));
                Check(most > 0.6 * p.Side, "battle-picture.ground-picture: and fills most of it, " + f + " (" + Num(Math.Round(most)) + " of " + p.Side + " points)");

                // some of its men stand beyond the edge
                JObject moment = Fight(f);
                ((JArray)moment["own"]).Add(Row(f, "archers 2", "archers", 40, -480, 610, new[] { 1.0, 0.0 }, 30, 4));
                p = BattlePictures.Field(Wake(f, "fight"), moment, Map(f), 672);
                PictureMark far = p.Marks.FirstOrDefault(m => m.Kind == "own" && m.Name == "archers 2");
                Check(far != null && Inside(far.X, far.Y, p.Side) && At(p, far, new JArray(-480, 610)), "contract: a formation outside the edge is in the picture too, " + f + " (" + (far == null ? "not there" : Dot(far)) + ")");

                // without the ground: a wake in the fight carries it only when something changed
                JObject wake = Wake(f, "event");
                wake.Remove("ground");
                foreach (FieldMap map in new[] { null, Map(f) })
                {
                    p = BattlePictures.Field(wake, Fight(f), map, 672);
                    Check(p.NotKnown.Contains(TheEdge) && Written(p, TheEdge) && p.Marks.All(m => m.Kind != "edge" && m.Kind != "zone"), "battle-picture.not-known: without the ground the field's edge isn't known, and the picture says so, " + f + " (" + Words(p.NotKnown) + ")");
                    Check(p.Marks.Count(m => m.Kind == "own") == 3 && p.Marks.Count(m => m.Kind == "theirs") == 2 && p.Marks.All(m => Inside(m.X, m.Y, p.Side)), "contract: and the formations are drawn all the same, " + f);
                }
            }
            Check(!BattlePictures.Field(Wake(new Frame(0, 0, 0), "fight"), Fight(new Frame(0, 0, 0)), null, 672).NotKnown.Contains(TheEdge), "battle-picture.not-known: with the ground the edge is known");
        }

        // ---------- a siege ----------

        private static void Siege()
        {
            foreach (Frame f in new[] { new Frame(0, 0, 0), new Frame(512, 640, 251) })
            {
                var rows = new (string Name, string Kind, string State, double Ahead, double Beside)[]
                {
                    ("outer gate", "gate", "shut", 300, 0), ("inner gate", "gate", "open", 340, 5), ("left wall", "wall", "whole", 300, -80), ("right wall", "wall", "breached", 300, 80), ("left ladder", "ladder", "standing", 290, -60), ("right ladder", "ladder", "on the ground", 200, 60),
                    ("siege tower", "tower", "on its way", 180, 90), ("ram", "ram", "at the gate", 290, 0), ("catapult 1", "engine", null, 60, -120), ("their ballista 1", "engine", "out of use", 330, 60), ("stones over the gate", "stones", null, 305, 12),
                    ("left archers' post", "post", null, 310, -100), ("the yard", "place", null, 400, 0)
                };
                JObject wake = Wake(f, "field", true, rows.Select(r => Thing(f, r.Name, r.Kind, r.State, r.Ahead, r.Beside)).ToArray());
                Picture p = BattlePictures.Field(wake, Fight(f), Map(f), 1008);
                var things = p.Marks.Where(m => m.Name != null && m.Kind != "own" && m.Kind != "theirs" && m.Kind != "general" && m.Kind != "words").ToList();
                foreach (var r in rows)
                {
                    var marks = things.Where(m => m.Name == r.Name).ToList();
                    string kind = r.State == "breached" ? "breach" : r.Kind == "stones" ? "place" : r.Kind;      // a pile of stones is a place under its own name
                    Check(marks.Count == 1 && marks[0].Kind == kind && At(p, marks[0], new JArray(r.Ahead, r.Beside)) && Inside(marks[0].X, marks[0].Y, p.Side), "battle-picture.siege-shows: " + r.Name + " is drawn once as " + kind + " where it stands, " + f + " (" + Words(marks.Select(m => m.Kind + " " + Place(p, m))) + ")");
                    Check(marks.Any(m => m.Text != null && m.Text.Contains(r.Name) && (r.State == null || m.Text.Contains(r.State)) && !m.Text.Contains("null")), "battle-picture.siege-shows: its name" + (r.State == null ? " is" : " and how it stands are") + " written on it, " + r.Name + " (" + Words(marks.Select(m => m.Text)) + ")");
                }
                Check(things.Count == rows.Length, "battle-picture.siege-shows: and nothing else is (" + things.Count + " of " + rows.Length + ")");
                PictureMark gate = things.FirstOrDefault(m => m.Name == "outer gate"), yard = things.FirstOrDefault(m => m.Name == "the yard"), engine = things.FirstOrDefault(m => m.Name == "catapult 1"), wall = things.FirstOrDefault(m => m.Name == "left wall");
                Check(gate != null && yard != null && engine != null && yard.Y < gate.Y && gate.Y < engine.Y && wall != null && wall.X < gate.X, "battle-picture.which-way-up: in a siege the castle is at the top and its left side on the left, " + f);

                // a later wake: the wall has fallen, the gate is open
                foreach (JObject t in wake["ground"]["things"]) { if ((string)t["name"] == "left wall") t["state"] = "breached"; if ((string)t["name"] == "outer gate") t["state"] = "destroyed"; }
                p = BattlePictures.Field(wake, Fight(f), Map(f), 1008);
                Check(p.Marks.Count(m => m.Kind == "breach") == 2 && p.Marks.All(m => m.Kind != "wall") && p.Marks.Any(m => m.Name == "outer gate" && m.Text.Contains("destroyed")), "battle-picture.siege-shows: each as it stands at that moment (" + Words(p.Marks.Where(m => m.Kind == "breach" || m.Kind == "wall" || m.Kind == "gate").Select(m => m.Kind + ": " + m.Text)) + ")");
            }
        }

        // ---------- one formation ----------

        private static void OneFormation()
        {
            foreach (Frame f in new[] { new Frame(0, 0, 0), new Frame(512, 640, 217) })
            {
                JObject wake = Wake(f, "event"), moment = Fight(f);
                var row = (JObject)moment["own"][0];      // infantry at [12, -40], facing ahead
                row["width"] = 93; row["depth"] = 17;
                ((JArray)moment["own"]).Add(Row(f, "beside it", "archers", 60, 5, 20, new[] { 1.0, 0.0 }, 10, 3));
                ((JArray)moment["own"]).Add(Row(f, "far away", "archers", 60, 500, 350, new[] { 1.0, 0.0 }, 10, 3));
                var spots = new List<double[]>();
                for (int file = 0; file < 10; file++) for (int rank = 0; rank < 3; rank++) spots.Add(new[] { 12.0 - rank * 8, -40 - 45 + file * 10 });
                List<double[]> men = spots.Select(s => Man(f, s[0], s[1], 0)).ToList();
                Picture p = BattlePictures.Formation(wake, moment, "infantry", men, Map(f), 1008);
                Pixels with = Pixels.Of(p?.Png);
                Check(p != null && p.Side == 1008 && with != null && with.IsPng && with.Width == 1008 && with.Height == 1008, "battle-picture.close-look: one formation gives a picture of the size asked for, " + f);
                if (p == null || with == null) continue;
                double[] o = p.ToPicture(0, 0), ahead = p.ToPicture(10, 0), beside = p.ToPicture(0, 10);
                Check(ahead[1] < o[1] && Near(ahead[0], o[0]) && beside[0] > o[0] && Near(beside[1], o[1]) && Near((beside[0] - o[0]) * p.MetresPerPoint, 10, 0.1), "battle-picture.close-look: the same way up as the field, " + f);
                Check(p.MetresPerPoint < BattlePictures.Field(wake, moment, null, 1008).MetresPerPoint / 2, "battle-picture.close-look: and from much nearer (" + Num(p.MetresPerPoint) + " m a point)");
                PictureMark it = p.Marks.SingleOrDefault(m => m.Kind == "own" && m.Name == "infantry");
                Check(it != null && At(p, it, row["at"]) && Holds(it.Text, "infantry", 905), "battle-picture.close-look: it stands there under its name, with its men (" + (it == null ? "no mark" : it.Text + " " + Place(p, it)) + ")");
                Check(p.Marks.Any(m => m.Kind == "words" && Numbers(m.Text).Contains(93) && Numbers(m.Text).Contains(17)), "contract: its width and depth in metres are written there, 93 and 17 (" + Words(p.Marks.Where(m => m.Kind == "words").Select(m => m.Text)) + ")");

                Pixels without = Pixels.Of(BattlePictures.Formation(wake, moment, "infantry", new List<double[]>(), Map(f), 1008).Png);
                string[] missing = spots.Select(s => p.ToPicture(s[0], s[1])).Where(s => !Inside(s[0], s[1], p.Side) || !with.Changed(without, s[0], s[1], 3)).Select(Dot).ToArray();
                Check(missing.Length == 0, "battle-picture.close-look: every man is a dot where he stands, " + f + " (" + missing.Length + " of " + spots.Count + " missing: " + Words(missing.Take(4)) + ")");
                Pixels turned = Pixels.Of(BattlePictures.Formation(wake, moment, "infantry", spots.Select(s => Man(f, s[0], s[1], 90)).ToList(), Map(f), 1008).Png);
                int same = spots.Select(s => p.ToPicture(s[0], s[1])).Count(s => !with.Changed(turned, s[0], s[1], 8));
                Check(same == 0, "battle-picture.close-look: which way he faces is seen: turned, he looks other than before, " + f + " (" + same + " look the same)");
                Picture twice = BattlePictures.Formation(wake, moment, "infantry", men.Concat(spots.Select(s => Man(f, s[0] - 1, s[1] + 4, 0))).ToList(), Map(f), 1008);
                Check(twice.Marks.Count == p.Marks.Count && p.Marks.All(m => Kinds.Contains(m.Kind)), "contract: the men are dots, no marks (" + p.Marks.Count + " marks for " + men.Count + " men, " + twice.Marks.Count + " for twice as many)");

                // its neighbours: those in the picture, by name
                var others = moment["own"].Concat(moment["theirs"]).OfType<JObject>().Where(r => r != row).ToList();
                var wrong = new List<string>();
                int seen = 0;
                foreach (JObject r in others)
                {
                    double[] at = p.ToPicture((double)r["at"][0], (double)r["at"][1]);
                    string kind = ((string)r["name"]).StartsWith("their ") ? "theirs" : "own";
                    var marks = p.Marks.Where(m => m.Kind == kind && m.Name == (string)r["name"]).ToList();
                    bool well = at[0] > 30 && at[1] > 30 && at[0] < p.Side - 30 && at[1] < p.Side - 30, out_ = !Inside(at[0], at[1], p.Side);
                    if (well) seen++;
                    if (well && (marks.Count != 1 || !At(p, marks[0], r["at"])) || out_ && marks.Count != 0) wrong.Add(r["name"] + " " + Dot(at) + ": " + marks.Count);
                }
                // the middle of the edge, the zone or a wood may lie outside a picture that shows only a part of it
                wrong.AddRange(p.Marks.Where(m => !new[] { "edge", "zone", "height", "wood", "blocked" }.Contains(m.Kind) && !Inside(m.X, m.Y, p.Side)).Select(m => m.Kind + " " + m.Text + " outside"));
                Check(wrong.Count == 0, "battle-picture.close-look: neighbours in the picture are drawn at their place under their names, those outside aren't, " + f + " (" + seen + " in it; wrong: " + Words(wrong) + ")");
                Check(p.Marks.All(m => m.Name != "far away"), "battle-picture.close-look: a formation 600 m away is no neighbour, " + f);

                // one of mine: no single men, whatever is handed in
                List<double[]> mine = Enumerable.Range(0, 20).Select(i => Man(f, 295 + i % 3 * 4, -30 + i * 4, 180, i == 7)).ToList();
                Picture a = BattlePictures.Formation(wake, moment, "their infantry", mine, Map(f), 1008), b = BattlePictures.Formation(wake, moment, "their infantry", null, Map(f), 1008);
                Check(a != null && b != null && Pixels.Of(a.Png).Same(Pixels.Of(b.Png)) && a.Marks.Select(Whole).SequenceEqual(b.Marks.Select(Whole)), "battle-picture.no-single-men: of a formation of mine no single men are drawn, whatever is handed in, " + f);
                Check(a != null && a.NotKnown.Contains(SingleMen) && Written(a, SingleMen) && a.Marks.Count(m => m.Kind == "theirs" && m.Name == "their infantry") == 1, "battle-picture.no-single-men: and the picture says so (" + Words(a?.NotKnown) + ")");
                Check(!p.NotKnown.Contains(SingleMen), "battle-picture.not-known: of its own the single men are known (" + Words(p.NotKnown) + ")");
            }
            var g = new Frame(0, 0, 0);
            Check(BattlePictures.Formation(Wake(g, "event"), Fight(g), "no such one", new List<double[]>(), null, 672) == null, "contract: a name nobody has gives no picture");
            Picture bare = BattlePictures.Formation(Wake(g, "event"), Fight(g), "infantry", new List<double[]> { Man(g, 12, -40, 0) }, null, 672);
            Check(bare != null && new[] { Heights, Woods, Walking }.All(w => bare.NotKnown.Contains(w) && Written(bare, w)), "battle-picture.not-known: without the map's files the ground under it isn't known, and that is written there (" + Words(bare?.NotKnown) + ")");
        }

        // ---------- odd rows ----------

        private static void OddRows()
        {
            var f = new Frame(400, 300, 77);
            // numbers that couldn't be had
            JObject moment = Fight(f);
            foreach (string field in new[] { "men", "width", "depth", "speed", "had", "fallen", "fled", "morale" }) moment["own"][1][field] = -1;
            foreach (string field in new[] { "men", "width", "depth", "speed" }) moment["theirs"][0][field] = -1;
            Picture p = BattlePictures.Field(Wake(f, "fight"), moment, Map(f), 672);
            PictureMark own = p.Marks.SingleOrDefault(m => m.Kind == "own" && m.Name == "archers"), their = p.Marks.SingleOrDefault(m => m.Kind == "theirs" && m.Name == "their infantry");
            Check(own != null && their != null && At(p, own, moment["own"][1]["at"]) && At(p, their, moment["theirs"][0]["at"]), "contract: a formation whose numbers couldn't be had stands at its place all the same");
            Check(own?.Text != null && !own.Text.Contains("-1") && their?.Text != null && !their.Text.Contains("-1"), "battle-picture.not-known: and nobody has -1 men (" + own?.Text + "; " + their?.Text + ")");

            // rows that lack things, among good ones
            moment = Fight(f);
            ((JArray)moment["own"]).Insert(0, new JObject { ["name"] = "no place", ["men"] = 5 });
            ((JArray)moment["own"]).Insert(1, new JObject { ["name"] = "bare", ["men"] = 5, ["at"] = new JArray(50, 60) });
            ((JArray)moment["theirs"]).Insert(0, JObject.Parse("{\"name\": \"their archers\", \"men\": 7, \"at\": null, \"map\": null, \"facing\": null, \"width\": null}"));
            moment["general"] = JObject.Parse("{\"name\": \"Zaya\", \"at\": null}");
            JObject wake = Wake(f, "fight", false, new JObject { ["name"] = "nowhere", ["kind"] = "gate" }, new JObject { ["name"] = "of no kind known", ["kind"] = "windmill", ["x"] = f.Map(100, 100)[0], ["y"] = f.Map(100, 100)[1] }, Thing(f, "camp hill", "place", null, 150, -150));
            p = null;
            Program.Part("contract: rows that lack things", () => p = BattlePictures.Field(wake, moment, Map(f), 672));
            Check(p != null && p.Marks.Count(m => m.Kind == "own" && m.Name != "no place") == 4 && p.Marks.Count(m => m.Kind == "theirs" && m.Name != "their archers") == 2 && p.Marks.Any(m => m.Name == "camp hill"), "contract: a row that lacks something doesn't take the others with it (" + Words(p?.Marks.Where(m => m.Name != null).Select(m => m.Name)) + ")");
            Check(p != null && p.Marks.All(m => m.Name != "no place" && m.Name != "their archers" && m.Name != "nowhere" && m.Kind != "general" && Inside(m.X, m.Y, p.Side)), "battle-picture.not-known: what has no place is drawn nowhere");

            // an army alone, a moment with nothing in it
            p = null;
            Program.Part("contract: an empty moment", () => p = BattlePictures.Field(Wake(f, "fight"), JObject.Parse("{\"t\": 5, \"to_come\": 0, \"own\": [], \"theirs\": [], \"general\": null}"), null, 336));
            Check(p != null && p.Marks.All(m => m.Kind != "own" && m.Kind != "theirs" && m.Kind != "general") && p.Marks.Any(m => m.Kind == "edge"), "contract: a moment without anybody shows the field alone");
        }

        // ---------- painted woods, ground on walls ----------

        private static void PaintedWoods()
        {
            foreach (Frame f in new[] { new Frame(512, 640, 0), new Frame(-200, 900, 128) })
            {
                Patch left = new Patch(350, -220, 60), right = new Patch(80, 260, 50);
                FieldMap map = Map(f);      // a new one for each picture: a map may be drawn once and kept for the battle
                map.TreesListed = false;
                Paint(map, f, (a, b) => left.Covers(a, b) || right.Covers(a, b) ? (byte)255 : (byte)0);
                Picture p = BattlePictures.Field(Wake(f, "fight"), Fight(f), map, 1008);
                var wood = p.Marks.Where(m => m.Kind == "wood").ToList();
                Check(wood.Any(m => left.Holds(p, m, 20)) && wood.Any(m => right.Holds(p, m, 20)) && wood.All(m => left.Holds(p, m, 20) || right.Holds(p, m, 20)), "battle-picture.painted-trees: painted woods are drawn where they stand and nowhere else, " + f + " (" + Words(wood.Select(m => Place(p, m))) + ")");
                Check(!p.NotKnown.Contains(Woods), "battle-picture.not-known: painted woods are known (" + Words(p.NotKnown) + ")");

                map = Map(f);
                map.TreesListed = false;
                Paint(map, f, (a, b) => 0);
                p = BattlePictures.Field(Wake(f, "fight"), Fight(f), map, 1008);
                Check(p.Marks.All(m => m.Kind != "wood") && !p.NotKnown.Contains(Woods), "battle-picture.not-known: a map that could paint woods and has none here: no wood, and that is known, " + f + " (" + p.Marks.Count(m => m.Kind == "wood") + " woods; " + Words(p.NotKnown) + ")");

                // some trees listed, others painted: neither may be left out without a word
                map = Map(f, trees: left.Grid(5).Select(t => f.Map(t[0], t[1])).ToList());
                Paint(map, f, (a, b) => right.Covers(a, b) ? (byte)255 : (byte)0);
                p = BattlePictures.Field(Wake(f, "fight"), Fight(f), map, 1008);
                wood = p.Marks.Where(m => m.Kind == "wood").ToList();
                Check(wood.Any(m => left.Holds(p, m, 25)) && wood.Any(m => right.Holds(p, m, 25)), "battle-picture.not-known: a map with listed and painted trees shows both, " + f + " (" + Words(wood.Select(m => Place(p, m))) + ")");
            }
        }

        private static void Paint(FieldMap map, Frame f, Func<double, double, byte> thick)
        {
            const double step = 8;      // another one than the walking ground's
            const int n = 251;
            map.WoodStep = step;
            map.WoodNx = map.WoodNy = n;
            map.Wood = new byte[n * n];
            for (int iy = 0; iy < n; iy++) for (int ix = 0; ix < n; ix++)
            {
                double[] own = f.Own(map.X0 + ix * step, map.Y0 + iy * step);
                map.Wood[iy * n + ix] = thick(own[0], own[1]);
            }
        }

        private static void GroundOnWalls()
        {
            var f = new Frame(512, 640, 37);
            Patch walk = new Patch(330, -100, 40), both = new Patch(330, 100, 40), rock = new Patch(120, 280, 40);
            FieldMap map = Map(f, walk: (a, b) => rock.Covers(a, b) ? (byte)0 : walk.Covers(a, b) ? (byte)2 : both.Covers(a, b) ? (byte)3 : (byte)1);
            Picture p = BattlePictures.Field(Wake(f, "field", true, Thing(f, "outer gate", "gate", "shut", 300, 0)), Fight(f), map, 1008);
            var blocked = p.Marks.Where(m => m.Kind == "blocked").ToList();
            Check(blocked.Count > 0 && blocked.All(m => rock.Holds(p, m, 8)), "battle-picture.wall-from-ground: in a siege a wall's walk is ground men can stand on, not blocked, with the yard under it or without (" + Words(blocked.Select(m => Place(p, m))) + ")");
        }

        // ---------- told apart ----------

        private static void ToldApart()
        {
            var f = new Frame(400, 300, 20);
            var spot = new Patch(420, -180, 60);
            Picture none = BattlePictures.Field(Wake(f, "fight"), Nobody(), Map(f), 1008);
            Pixels bare = Pixels.Of(none.Png), wood = Pixels.Of(BattlePictures.Field(Wake(f, "fight"), Nobody(), Map(f, trees: spot.Grid(5).Select(t => f.Map(t[0], t[1])).ToList()), 1008).Png),
                   rock = Pixels.Of(BattlePictures.Field(Wake(f, "fight"), Nobody(), Map(f, walk: (a, b) => spot.Covers(a, b) ? (byte)0 : (byte)1), 1008).Png);
            double[] c = none.ToPicture(420, -180);
            foreach ((string what, Pixels one, Pixels other) in new[] { ("wood and open ground", wood, bare), ("ground men can't cross and open ground", rock, bare), ("wood and ground men can't cross", wood, rock) })
            {
                double share = one.Unlike(other, c, 40 / none.MetresPerPoint);
                Check(share >= 0.05, "battle-picture.field-shows: " + what + " can't be taken for each other (" + Percent(share) + " of the points are of another colour)");
            }

            // one thing with one name at one place: only its kind differs
            string[] kinds = { "gate", "wall", "ladder", "tower", "ram", "engine", "post", "place" };
            Pixels[] drawn = kinds.Select(k => Pixels.Of(BattlePictures.Field(Wake(f, "field", true, Thing(f, "it", k, null, 200, 0)), Nobody(), null, 672).Png)).ToArray();
            var alike = new List<string>();
            for (int i = 0; i < kinds.Length; i++) for (int j = i + 1; j < kinds.Length; j++) if (drawn[i].Same(drawn[j])) alike.Add(kinds[i] + " and " + kinds[j]);
            Check(alike.Count == 0, "contract: each kind of a castle's things looks other than every other (the same: " + Words(alike) + ")");
        }

        // ---------- places found in a castle's map ----------

        /// <summary>What code found in a castle's map comes as a place under its name. More may stand in such a row and in a formation's, for the words alone.</summary>
        private static void FoundPlaces()
        {
            var f = new Frame(512, 640, 251);
            JObject place = Thing(f, "gap by the stables", "place", null, 352, 118), plain = Fight(f), more = Fight(f);
            place["width"] = 9.5;
            var full = (JObject)place.DeepClone();
            foreach (JProperty extra in JObject.Parse("{\"says\": \"a gap between two houses\", \"deep\": 6.0, \"plug_men\": 40, \"line\": [1.0, 2.0, 3.0, 4.0], \"sees\": [\"outer gate\", \"the yard\"]}").Properties().ToList()) full[extra.Name] = extra.Value;
            foreach (JObject r in more["own"]) { r["clear_shot"] = false; r["friend_in_way"] = "infantry"; }
            Picture a = BattlePictures.Field(Wake(f, "field", true, place), plain, Map(f), 1008), b = BattlePictures.Field(Wake(f, "field", true, full), more, Map(f), 1008);
            var marks = b.Marks.Where(m => m.Name == "gap by the stables" && m.Kind != "words").ToList();
            Check(marks.Count == 1 && marks[0].Kind == "place" && At(b, marks[0], new JArray(352, 118)) && (marks[0].Text ?? "").Contains("gap by the stables"), "battle-picture.names-same: a place found in the castle's map stands there once, under its name (" + Words(marks.Select(m => m.Kind + " " + m.Text + " " + Place(b, m))) + ")");
            Check(Pixels.Of(a.Png).Same(Pixels.Of(b.Png)) && a.Marks.Select(Whole).SequenceEqual(b.Marks.Select(Whole)), "contract: what else its row holds (says, deep, plug_men, line, sees), and clear_shot and friend_in_way of a formation, change nothing in the picture (other: " + Words(b.Marks.Select(Whole).Except(a.Marks.Select(Whole)).Take(4)) + ")");
            var men = new List<double[]> { Man(f, 12, -40, 0), Man(f, 8, -30, 0) };
            Check(Pixels.Of(BattlePictures.Formation(Wake(f, "event", true, place), plain, "infantry", men, null, 672).Png).Same(Pixels.Of(BattlePictures.Formation(Wake(f, "event", true, full), more, "infantry", men, null, 672).Png)), "contract: nor in the close look at one formation");
        }

        // ---------- whom a close look is asked for ----------

        private static void AskedFor()
        {
            var f = new Frame(300, 700, 143);
            JObject wake = Wake(f, "event"), moment = Fight(f);
            var men = new List<double[]> { Man(f, 12, -40, 0), Man(f, 8, -30, 0) };
            CultureInfo was = CultureInfo.CurrentCulture;
            foreach (string culture in new[] { "en-US", "tr-TR" })      // in Turkish a small i has another capital
                try
                {
                    CultureInfo.CurrentCulture = new CultureInfo(culture);
                    Picture plain = BattlePictures.Formation(wake, moment, "infantry", men, null, 672), other = BattlePictures.Formation(wake, moment, " INFANTRY ", men, null, 672), mine = BattlePictures.Formation(wake, moment, "Their Infantry", null, null, 672);
                    Check(plain != null && other != null && Pixels.Of(plain.Png).Same(Pixels.Of(other.Png)) && other.Marks.Select(Whole).SequenceEqual(plain.Marks.Select(Whole)), "contract: capitals and spaces at the ends of the name make no other formation, " + culture);
                    Check(mine != null && mine.Marks.Count(m => m.Kind == "theirs" && m.Name == "their infantry") == 1, "contract: nor for one of mine, " + culture);
                }
                finally { CultureInfo.CurrentCulture = was; }
            foreach (string nobody in new[] { null, "", "  ", "infantry 2", "infant", "their", "Zaya" })
                Program.Part("contract: a name nobody has", () => Check(BattlePictures.Formation(wake, moment, nobody, men, null, 672) == null, "contract: no picture for the name " + (nobody == null ? "null" : "'" + nobody + "'")));

            // before the fight: mine stand nowhere yet, as far as the agent knows
            foreach (JObject r in moment["theirs"]) foreach (string field in new[] { "at", "map", "facing", "width", "depth", "shape", "speed", "heading" }) r.Remove(field);
            wake = Wake(f, "field");
            Picture early = BattlePictures.Formation(wake, moment, "their infantry", new List<double[]> { Man(f, 295, -30, 180) }, Map(f), 672);
            Check(early == null || early.Marks.All(m => m.Kind != "theirs") && early.NotKnown.Contains(TheirPlaces) && Written(early, TheirPlaces), "battle-placing.blind: asked for one of mine before the fight, there is no picture, or one that says its place isn't known (" + (early == null ? "no picture" : Words(early.NotKnown)) + ")");
            early = BattlePictures.Formation(wake, moment, "infantry", men, Map(f), 672);
            Check(early != null && early.Marks.Any(m => m.Kind == "own" && m.Name == "infantry") && early.Marks.All(m => m.Kind != "theirs"), "battle-placing.blind: one of its own can be looked at then, without mine");
        }

        private static void OddMen()
        {
            var f = new Frame(300, 700, 143);
            JObject wake = Wake(f, "event"), moment = Fight(f);
            List<double[]> men = Enumerable.Range(0, 12).Select(i => Man(f, 12 - i % 3 * 3, -60 + i * 4, 0)).ToList(), more = men.ToList();
            more.Insert(0, null);
            more.Insert(3, new double[0]);
            more.Insert(5, new[] { 300.0 });
            more.Insert(7, new[] { double.NaN, double.NaN, 0, 0 });
            more.Add(new[] { double.PositiveInfinity, 700, 0, 0 });
            Picture clean = BattlePictures.Formation(wake, moment, "infantry", men, null, 672), odd = null;
            Program.Part("contract: men without a place among the others", () => odd = BattlePictures.Formation(wake, moment, "infantry", more, null, 672));
            Check(odd != null && Pixels.Of(odd.Png).Same(Pixels.Of(clean.Png)), "contract: a man whose place can't be told is passed over, and the others stand as without him");
            Picture none = null;
            Program.Part("contract: no men handed in", () => none = BattlePictures.Formation(wake, moment, "infantry", null, null, 672));
            Check(none != null && none.Marks.Any(m => m.Kind == "own" && m.Name == "infantry"), "contract: without its men the formation itself is still drawn");
        }

        // ---------- language settings, and what is handed in ----------

        private static void Languages()
        {
            var f = new Frame(300.5, 700.25, 143);
            JObject wake = Wake(f, "field", true, Thing(f, "outer gate", "gate", "shut", 300.5, 0.5), Thing(f, "right wall", "wall", "breached", 300, 80)), moment = Fight(f);
            moment["own"][0]["width"] = 93.4;
            moment["own"][0]["depth"] = 7.6;
            var men = new List<double[]> { Man(f, 12, -40, 0), Man(f, 8, -30, 15) };
            CultureInfo was = CultureInfo.CurrentCulture;
            Picture[] first = null;
            foreach (string culture in new[] { "en-US", "tr-TR", "de-DE", "sv-SE", "ar-SA" })      // decimals with a comma, another minus sign, another i, another calendar
                try
                {
                    CultureInfo.CurrentCulture = new CultureInfo(culture);
                    Picture[] now = { BattlePictures.Field(wake, moment, Map(f), 672), BattlePictures.Formation(wake, moment, "infantry", men, Map(f), 672) };
                    if (first == null) { first = now; continue; }
                    string[] other = now.SelectMany((p, i) => p.Marks.Select(Whole).Except(first[i].Marks.Select(Whole))).ToArray();
                    Check(other.Length == 0 && now.Select((p, i) => Pixels.Of(p.Png).Same(Pixels.Of(first[i].Png))).All(s => s), "contract: the pictures are the same under the language settings " + culture + " (other: " + Words(other.Take(4)) + ")");
                }
                finally { CultureInfo.CurrentCulture = was; }
        }

        private static void LeftUnchanged()
        {
            var f = new Frame(300, 700, 143);
            JObject wake = Wake(f, "field", true, Thing(f, "right wall", "wall", "breached", 300, 80), Thing(f, "outer gate", "gate", "shut", 300, 0)), moment = Fight(f);
            var men = new List<double[]> { Man(f, 12, -40, 0), null, Man(f, 8, -30, 15) };
            FieldMap map = Map(f, trees: new Patch(330, 200, 50).Grid(5).Select(t => f.Map(t[0], t[1])).ToList(), walk: (a, b) => a > 400 && b > 0 ? (byte)0 : (byte)1);
            JToken wakeWas = wake.DeepClone(), momentWas = moment.DeepClone();
            double[][] menWere = men.Select(m => m?.ToArray()).ToArray(), treesWere = map.Trees.Select(t => t.ToArray()).ToArray();
            byte[] walkWas = map.Walk.ToArray();
            BattlePictures.Field(wake, moment, map, 672);
            BattlePictures.Formation(wake, moment, "infantry", men, map, 672);
            BattlePictures.Formation(wake, moment, "their infantry", men, map, 672);
            bool AsBefore(double[][] were, IList<double[]> are) => were.Length == are.Count && were.Zip(are, (x, y) => x == null ? y == null : y != null && x.SequenceEqual(y)).All(s => s);
            Check(JToken.DeepEquals(wakeWas, wake) && JToken.DeepEquals(momentWas, moment), "contract: the wake and the moment are left as they were handed in, for the words are made from them too (wake " + (JToken.DeepEquals(wakeWas, wake) ? "unchanged" : "changed") + ", moment " + (JToken.DeepEquals(momentWas, moment) ? "unchanged" : "changed") + ")");
            Check(AsBefore(menWere, men) && AsBefore(treesWere, map.Trees) && walkWas.SequenceEqual(map.Walk), "contract: and so are the men and the map, which serves for every picture of the battle");
        }

        // ---------- a real field ----------

        /// <summary>The field of Dec 23, 12:00, made from the campaign map, read where it lies and never copied. Passed over on a computer that doesn't have it.</summary>
        private static void RealField()
        {
            const string folder = @"C:\BannerlordArchive\battle-agent-notes\field-20261223-120047";
            if (!new[] { "terrain.bin", "navmesh.bin", "flora.bin", "scene.xscene" }.All(n => File.Exists(Path.Combine(folder, n))))
            {
                Console.WriteLine("  passed over: the field of Dec 23, 12:00 isn't on this computer (" + folder + "), so heights and a real wood weren't tested");
                return;
            }

            // a field of my own shape in the middle of its trees
            FieldMap whole = MapFiles.Read(folder, -1000, -1000, 4000, 4000, 50, false);
            Check(whole.Trees != null && whole.Trees.Count > 1000, "battle-picture.every-tree: the map lists its trees (" + whole.Trees?.Count + "; " + (whole.Fault ?? "all could be read") + ")");
            if (whole.Trees == null || whole.Trees.Count <= 1000) return;
            var f = new Frame(Middle(whole.Trees.Select(t => t[0])), Middle(whole.Trees.Select(t => t[1])), 37);
            double[][] corners = EdgeCorners.Select(c => f.Map(c[0], c[1])).ToArray();
            FieldMap ReadIt() => MapFiles.Read(folder, corners.Min(c => c[0]) - 50, corners.Min(c => c[1]) - 50, corners.Max(c => c[0]) + 50, corners.Max(c => c[1]) + 50, 2, false);
            FieldMap map = ReadIt(), treeless = ReadIt();
            treeless.Trees = new List<double[]>();
            Picture p = BattlePictures.Field(Wake(f, "fight"), Nobody(), map, 1008);
            Pixels with = Pixels.Of(p.Png);
            Check(p.NotKnown.OrderBy(w => w, StringComparer.Ordinal).SequenceEqual(new[] { Crossings, Water }), "battle-picture.not-known: with the map's files, and crossings nobody measured, only these and water aren't known (" + Words(p.NotKnown) + "; " + (map.Fault ?? "all could be read") + ")");

            // heights: the lines' numbers against the file's own heights. They may count from another level, so only their differences are compared
            var ground = new List<double>();
            for (double a = -200; a <= 500; a += 10) for (double b = -330; b <= 300; b += 10) { double[] m = f.Map(a, b); if (map.HeightAt(m[0], m[1]) is double h) ground.Add(h); }
            double relief = ground.Count == 0 ? 0 : ground.Max() - ground.Min();
            var heights = p.Marks.Where(m => m.Kind == "height").ToList();
            Check(relief < 10 || heights.Count > 0, "battle-picture.field-shows: the heights are drawn (" + heights.Count + " marks for " + Num(Math.Round(relief)) + " m between the lowest and the highest ground)");
            Check(heights.All(m => Inside(m.X, m.Y, p.Side)), "contract: and their marks lie in the picture");
            var read = heights.Where(m => Numbers(m.Text).Count == 1).Select(m => { double[] at = f.Map(Ahead(p, m.Y), Beside(p, m.X)); return (m.Text, Said: (double)Numbers(m.Text)[0], Real: map.HeightAt(at[0], at[1])); }).Where(r => r.Real != null).ToList();
            if (read.Count < 3) Console.WriteLine("  passed over: too few of the height lines have a number to compare (" + Words(heights.Select(m => m.Text).Take(5)) + ")");
            else
            {
                double from = read.Select(r => r.Said - r.Real.Value).OrderBy(d => d).ElementAt(read.Count / 2);
                string[] off = read.Where(r => Math.Abs(r.Said - r.Real.Value - from) > 3).Select(r => r.Text + " where it is " + Num(Math.Round(r.Real.Value + from, 1))).ToArray();
                Check(off.Length <= read.Count / 20, "battle-picture.field-shows: each line's number is the height there, within 3 m (" + off.Length + " of " + read.Count + " wrong: " + Words(off.Take(4)) + ")");
                int levels = read.Select(r => r.Said).Distinct().Count();
                Check(levels >= Math.Floor(relief / 5) - 2 && levels <= 2 * relief / 5 + 4, "battle-picture.height-lines: a line every 5 m (" + levels + " different numbers for " + Num(Math.Round(relief)) + " m)");
            }

            // woods: thick and bare pieces of the field, compared with the same field without its trees
            const double cell = 25;
            var count = new Dictionary<(int, int), int>();
            foreach (double[] t in map.Trees) { var k = ((int)Math.Floor(t[0] / cell), (int)Math.Floor(t[1] / cell)); count[k] = count.GetValueOrDefault(k) + 1; }
            bool All(int cx, int cy, int around, Func<int, bool> fits)
            {
                for (int i = -around; i <= around; i++) for (int j = -around; j <= around; j++) if (!fits(count.GetValueOrDefault((cx + i, cy + j)))) return false;
                return true;
            }
            var thick = new List<double[]>();
            var clear = new List<double[]>();
            for (double a = -120; a <= 420; a += 20) for (double b = -250; b <= 220; b += 20)
            {
                double[] m = f.Map(a, b);
                int cx = (int)Math.Floor(m[0] / cell), cy = (int)Math.Floor(m[1] / cell);
                double[] middle = f.Own((cx + 0.5) * cell, (cy + 0.5) * cell);
                if (All(cx, cy, 1, n => n >= 10)) thick.Add(middle);      // 75 by 75 m with 160 trees a hectare or more in every part of it
                if (All(cx, cy, 3, n => n == 0)) clear.Add(middle);       // no tree within 75 m
            }
            Pixels without = Pixels.Of(BattlePictures.Field(Wake(f, "fight"), Nobody(), treeless, 1008).Png);
            foreach ((string what, List<double[]> spots, bool wooded) in new[] { ("thick wood", thick, true), ("bare ground", clear, false) })
            {
                if (spots.Count == 0) { Console.WriteLine("  passed over: no piece of " + what + " large enough in this field"); continue; }
                var wrong = spots.Select(s => (Spot: s, Share: with.Unlike(without, p.ToPicture(s[0], s[1]), 25 / p.MetresPerPoint))).Where(s => wooded ? s.Share < 0.05 : s.Share > 0.005).ToList();
                Check(wrong.Count == 0, "battle-picture.every-tree: " + what + " is drawn as " + (wooded ? "wood" : "no wood") + " (" + wrong.Count + " of " + spots.Count + " wrong: " + Words(wrong.Take(4).Select(s => Dot(s.Spot) + " " + Percent(s.Share))) + ")");
            }
            string[] bald = p.Marks.Where(m => m.Kind == "wood").Where(m => { double[] at = f.Map(Ahead(p, m.Y), Beside(p, m.X)); return map.Trees.Count(t => Math.Abs(t[0] - at[0]) < 40 && Math.Abs(t[1] - at[1]) < 40) < 4; }).Select(m => Place(p, m)).ToArray();
            Check(bald.Length == 0, "contract: every wood's mark lies on a wood (" + p.Marks.Count(m => m.Kind == "wood") + " marks; without trees round them: " + Words(bald.Take(4)) + ")");

            // ground men can't cross
            string[] open = p.Marks.Where(m => m.Kind == "blocked").Where(m =>
            {
                double[] at = f.Map(Ahead(p, m.Y), Beside(p, m.X));
                int ix = (int)Math.Round((at[0] - map.X0) / map.Step), iy = (int)Math.Round((at[1] - map.Y0) / map.Step);
                for (int i = -5; i <= 5; i++) for (int j = -5; j <= 5; j++) if (ix + i < 0 || iy + j < 0 || ix + i >= map.Nx || iy + j >= map.Ny || map.Walk[(iy + j) * map.Nx + ix + i] == 0) return false;
                return true;
            }).Select(m => Place(p, m)).ToArray();
            Check(open.Length == 0, "battle-picture.walkable: what is marked as blocked can't be walked on by the map's own file (" + p.Marks.Count(m => m.Kind == "blocked") + " marks; open: " + Words(open.Take(4)) + ")");
        }

        private static double Middle(IEnumerable<double> all) => (all.Min() + all.Max()) / 2;

        // ---------- the made-up field ----------

        private static JObject Nobody() => JObject.Parse("{\"t\": 5.0, \"to_come\": 0, \"own\": [], \"theirs\": [], \"general\": null}");

        /// <summary>The army's own frame on the map: its origin and the way ahead, in degrees counter-clockwise from the map's x.</summary>
        internal sealed class Frame
        {
            public readonly double X, Y, Ax, Ay, Turn;
            public Frame(double x, double y, double degrees) { X = x; Y = y; Turn = degrees; Ax = Math.Cos(degrees * Math.PI / 180); Ay = Math.Sin(degrees * Math.PI / 180); }
            public double[] Map(double ahead, double beside) => new[] { X + ahead * Ax + beside * Ay, Y + ahead * Ay - beside * Ax };
            public double[] Own(double x, double y) => new[] { (x - X) * Ax + (y - Y) * Ay, (x - X) * Ay - (y - Y) * Ax };
            public override string ToString() => "ahead at " + Num(Turn) + " degrees of the map";
        }

        /// <summary>A square piece of ground in the army's own metres.</summary>
        private sealed class Patch
        {
            private readonly double _ahead, _beside, _half;
            public Patch(double ahead, double beside, double half) { _ahead = ahead; _beside = beside; _half = half; }
            public bool Covers(double ahead, double beside) => Math.Abs(ahead - _ahead) <= _half && Math.Abs(beside - _beside) <= _half;
            public bool Holds(Picture p, PictureMark m, double metresMore) => Math.Abs(Ahead(p, m.Y) - _ahead) <= _half + metresMore && Math.Abs(Beside(p, m.X) - _beside) <= _half + metresMore;
            public IEnumerable<double[]> Grid(double step)
            {
                for (double a = -_half + step / 2; a < _half; a += step) for (double b = -_half + step / 2; b < _half; b += step) yield return new[] { _ahead + a, _beside + b };
            }
        }

        private static readonly double[][] EdgeCorners = { new[] { -250.0, -400 }, new[] { -250.0, 380 }, new[] { 300.0, 400 }, new[] { 650.0, 250 }, new[] { 640.0, -380 } };
        private static readonly double[][] ZoneCorners = { new[] { -240.0, -200 }, new[] { -240.0, 200 }, new[] { 30.0, 200 }, new[] { 30.0, -200 } };

        internal static JObject Wake(Frame f, string kind, bool siege = false, params JObject[] things) => new JObject
        {
            ["n"] = 2, ["battle"] = "20261225-091500", ["kind"] = kind, ["t"] = 0.0, ["asks"] = kind == "field" ? "plan" : "orders", ["why"] = new JArray("made up"),
            ["about"] = new JObject { ["kind"] = siege ? "siege" : "field battle", ["siege"] = siege, ["side"] = "attacker", ["realm"] = "Rhûn", ["lords"] = new JArray(new JObject { ["name"] = "Zaya", ["men"] = 310 }), ["their_lords"] = new JArray(new JObject { ["name"] = "Aragorn", ["men"] = 900 }) },
            ["frame"] = new JObject { ["x"] = f.X, ["y"] = f.Y, ["ax"] = f.Ax, ["ay"] = f.Ay },
            ["ground"] = new JObject { ["scene"] = "made_up", ["folder"] = null, ["edge"] = Flat(f, EdgeCorners), ["zone"] = Flat(f, ZoneCorners), ["siege"] = siege, ["things"] = new JArray(things.Cast<object>().ToArray()) }
        };

        private static JArray Flat(Frame f, double[][] corners) => new JArray(corners.SelectMany(c => f.Map(c[0], c[1])).Cast<object>().ToArray());

        private static JObject Thing(Frame f, string name, string kind, string state, double ahead, double beside) => new JObject
        {
            ["name"] = name, ["kind"] = kind, ["side"] = "middle", ["state"] = state, ["x"] = f.Map(ahead, beside)[0], ["y"] = f.Map(ahead, beside)[1], ["z"] = 12.5, ["facing"] = new JArray(-f.Ax, -f.Ay), ["width"] = 4.0, ["hp"] = 0.8, ["crew"] = null
        };

        /// <summary>Three formations of its own and two of mine, 300 m apart, and its general.</summary>
        internal static JObject Fight(Frame f) => new JObject
        {
            ["t"] = 81.5, ["to_come"] = 0,
            ["own"] = new JArray(Row(f, "infantry", "infantry", 905, 12, -40, new[] { 1.0, 0.0 }, 90, 8), Row(f, "archers", "archers", 212, -30, 70.5, new[] { 1.0, 0.0 }, 60, 4), Row(f, "left wing", "cavalry", 77, 0, -210, new[] { 0.8, 0.6 }, 40, 6)),
            ["theirs"] = new JArray(Row(f, "their infantry", "infantry", 1200, 300, -10, new[] { -1.0, 0.0 }, 110, 10, true), Row(f, "their cavalry 2", "cavalry", 45, 260, 240, new[] { -0.6, -0.8 }, 30, 5, true)),
            ["general"] = new JObject { ["name"] = "Zaya", ["at"] = new JArray(-60, 15), ["map"] = new JArray(f.Map(-60, 15).Cast<object>().ToArray()) }
        };

        private static JObject Row(Frame f, string name, string kind, int men, double ahead, double beside, double[] facing, double width, double depth, bool theirs = false)
        {
            var r = new JObject
            {
                ["name"] = name, ["slot"] = 0, ["kind"] = kind, ["men"] = men, ["at"] = new JArray(ahead, beside), ["map"] = new JArray(f.Map(ahead, beside).Cast<object>().ToArray()), ["facing"] = new JArray(facing[0], facing[1]),
                ["width"] = width, ["depth"] = depth, ["shape"] = "line", ["speed"] = 1.2, ["heading"] = new JArray(facing[0], facing[1])
            };
            if (theirs) return r;
            foreach (JProperty more in JObject.Parse("{\"had\": 950, \"fallen\": 30, \"fled\": 15, \"order\": \"go to [40, 0]\", \"morale\": 71, \"running\": 2, \"shooting\": true, \"arrows\": 0, \"shields\": 12, \"spears\": 20, \"javelins\": 4, \"mounted\": 0, \"captain\": \"Zaya\", \"contact\": []}").Properties().ToList()) r[more.Name] = more.Value;
            return r;
        }

        /// <summary>One man in the map's metres, facing so many degrees clockwise from ahead.</summary>
        private static double[] Man(Frame f, double ahead, double beside, double turned, bool mounted = false)
        {
            double[] at = f.Map(ahead, beside);
            return new[] { at[0], at[1], (f.Turn - turned) * Math.PI / 180, mounted ? 1.0 : 0.0 };
        }

        /// <summary>A map that covers far more than the field: ground to walk on everywhere, no trees unless given. Heights can't be made by hand.</summary>
        internal static FieldMap Map(Frame f, List<double[]> trees = null, Func<double, double, byte> walk = null)
        {
            const double step = 5;
            const int n = 401;
            double[] middle = f.Map(200, 0);
            var map = new FieldMap { X0 = middle[0] - 1000, Y0 = middle[1] - 1000, Step = step, Nx = n, Ny = n, Walk = new byte[n * n], Trees = trees ?? new List<double[]>(), TreesListed = true };
            for (int iy = 0; iy < n; iy++) for (int ix = 0; ix < n; ix++)
            {
                double[] own = f.Own(map.X0 + ix * step, map.Y0 + iy * step);
                map.Walk[iy * n + ix] = walk == null ? (byte)1 : walk(own[0], own[1]);
            }
            return map;
        }

        // ---------- reading a picture ----------

        /// <summary>A PNG's points.</summary>
        internal sealed class Pixels
        {
            public int Width, Height;
            public bool IsPng;
            private int[] _argb;

            public static Pixels Of(byte[] png)
            {
                if (png == null || png.Length < 8) return null;
                using (var s = new MemoryStream(png)) using (var b = new Bitmap(s))
                {
                    var p = new Pixels { Width = b.Width, Height = b.Height, IsPng = png[0] == 0x89 && png[1] == 'P' && png[2] == 'N' && png[3] == 'G', _argb = new int[b.Width * b.Height] };
                    BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    for (int y = 0; y < b.Height; y++) Marshal.Copy(d.Scan0 + y * d.Stride, p._argb, y * b.Width, b.Width);
                    b.UnlockBits(d);
                    return p;
                }
            }

            public int Colours() => _argb.Distinct().Count();
            public bool Same(Pixels o) => o != null && Width == o.Width && Height == o.Height && _argb.AsSpan().SequenceEqual(o._argb);

            /// <summary>Whether anything differs within so many points of a spot.</summary>
            public bool Changed(Pixels o, double x, double y, int within)
            {
                for (int iy = Math.Max(0, (int)Math.Round(y) - within); iy <= Math.Min(Height - 1, (int)Math.Round(y) + within); iy++)
                    for (int ix = Math.Max(0, (int)Math.Round(x) - within); ix <= Math.Min(Width - 1, (int)Math.Round(x) + within); ix++)
                        if (_argb[iy * Width + ix] != o._argb[iy * Width + ix]) return true;
                return false;
            }

            /// <summary>The share of points round a spot that have the commonest colour there.</summary>
            public double Plain(double[] at, double within)
            {
                var all = new List<int>();
                for (int iy = Math.Max(0, (int)(at[1] - within)); iy <= Math.Min(Height - 1, (int)(at[1] + within)); iy++)
                    for (int ix = Math.Max(0, (int)(at[0] - within)); ix <= Math.Min(Width - 1, (int)(at[0] + within)); ix++) all.Add(_argb[iy * Width + ix]);
                return all.Count == 0 ? 0 : (double)all.GroupBy(c => c).Max(g => g.Count()) / all.Count;
            }

            /// <summary>The share of points round a spot whose colour is clearly another one, not only a shade at an edge.</summary>
            public double Unlike(Pixels o, double[] at, double within)
            {
                int all = 0, other = 0;
                for (int iy = Math.Max(0, (int)(at[1] - within)); iy <= Math.Min(Height - 1, (int)(at[1] + within)); iy++)
                    for (int ix = Math.Max(0, (int)(at[0] - within)); ix <= Math.Min(Width - 1, (int)(at[0] + within)); ix++)
                    {
                        Color a = Color.FromArgb(_argb[iy * Width + ix]), b = Color.FromArgb(o._argb[iy * Width + ix]);
                        all++;
                        if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 30) other++;
                    }
                return all == 0 ? 0 : (double)other / all;
            }
        }

        /// <summary>The metres ahead and beside that a point of the picture stands for, worked out from ToPicture.</summary>
        private static double Ahead(Picture p, double y) => 1000 * (y - p.ToPicture(0, 0)[1]) / (p.ToPicture(1000, 0)[1] - p.ToPicture(0, 0)[1]);
        private static double Beside(Picture p, double x) => 1000 * (x - p.ToPicture(0, 0)[0]) / (p.ToPicture(0, 1000)[0] - p.ToPicture(0, 0)[0]);

        private static bool At(Picture p, PictureMark m, JToken at)
        {
            double[] should = p.ToPicture((double)at[0], (double)at[1]);
            return Near(m.X, should[0], 1.5) && Near(m.Y, should[1], 1.5);
        }

        private static bool Inside(double x, double y, int side) => x >= 0 && y >= 0 && x <= side && y <= side;

        private static bool Near(double a, double b, double by = 0.05) => Math.Abs(a - b) <= by;

        /// <summary>Whether something is written on the picture, however its lines are broken.</summary>
        internal static bool Written(Picture p, string words) => string.Join(" ", string.Join(" ", p.Marks.Where(m => m.Kind == "words").Select(m => m.Text)).Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).Contains(words);

        private static bool Holds(string text, string name, int men) => text != null && text.Contains(name) && Numbers(text.Replace(name, " ")).Contains(men);

        /// <summary>The whole numbers in a text; 1,200 is one of them.</summary>
        private static List<int> Numbers(string text)
        {
            var found = new List<int>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text ?? "", @"\d{1,3}(,\d{3})+|\d+")) found.Add(int.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture));
            return found;
        }

        // ---------- helpers ----------

        private static void Check(bool ok, string what) => Program.Check(ok, what);
        private static string Whole(PictureMark m) => m.Kind + "|" + m.Name + "|" + m.Text + "|" + Num(m.X) + "|" + Num(m.Y);
        private static string Dot(double[] at) => "(" + Num(Math.Round(at[0], 1)) + ", " + Num(Math.Round(at[1], 1)) + ")";
        private static string Dot(PictureMark m) => Dot(new[] { m.X, m.Y });
        private static string Place(Picture p, PictureMark m) => "[" + Num(Math.Round(Ahead(p, m.Y))) + ", " + Num(Math.Round(Beside(p, m.X))) + "]";
        private static string Words(IEnumerable<string> all) => all == null ? "null" : all.Any() ? string.Join("; ", all.Select(n => n ?? "null")) : "none";
        private static string Num(double d) => d.ToString(CultureInfo.InvariantCulture);
        private static string Percent(double share) => Num(Math.Round(100 * share, 1)) + "%";
    }
}
