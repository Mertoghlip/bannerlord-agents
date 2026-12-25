using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BannerlordAgents.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-spots, the module's half (ontology/contracts/battle-spots.md): a question for spots, checked with sight lines a little at a time. Written from the entries and the contract
        /// alone. The game is a field made here, of ground, walls and water, small enough that each answer can be worked out by hand. Each check begins with the id of the entry it tests.
        /// </summary>
        private static void BattleSpotsUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");   // a computer that writes its numbers with a comma
                var bench = new BattleSpotsBench();
                foreach (Action part in new Action[] { bench.Reading, bench.FarAway, bench.OddQuestions, bench.Seeing, bench.EyesAndBreasts, bench.PointsAndEyes, bench.InReach, bench.RowsInOrder, bench.ALittleAtATime, bench.CantStand, bench.WhatIsAsked, bench.FromWhere, bench.Kept, bench.AsItStands, bench.NotToBeKnown, bench.NothingToCheck, bench.InOrders })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n')[0].Trim() + ")"); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleSpotsBench
        {
            private const double Eye = 1.7;

            /// <summary>A field of my own: how high the ground lies, where water stands, where men can stand, walls as boxes, and formations of men.</summary>
            private class Field : ISpotScene
            {
                public Func<double, double, double> High = (x, y) => 0, Deep = (x, y) => 0;
                public Func<double, double, bool> Stands = (x, y) => true;
                public readonly List<(double x0, double y0, double x1, double y1, double top)> Walls = new List<(double, double, double, double, double)>();
                public readonly Dictionary<string, List<double[]>> Who = new Dictionary<string, List<double[]>>();
                public readonly Dictionary<string, double> Bows = new Dictionary<string, double>();
                public Func<string, double[], bool> Way0 = (f, to) => true;
                public double Long = 100;
                /// <summary>What was asked of the game, and how many lines.</summary>
                public readonly List<string> Asked = new List<string>();
                public int Lines;

                public double[] Ground(double[] p) => Stands(p[0], p[1]) ? new[] { p[0], p[1], High(p[0], p[1]) } : null;
                public bool Reach(string formation, double[] to) { Asked.Add("reach " + (formation ?? "nobody")); return Way0(formation, to); }
                public double Way(string formation, double[] to) { Asked.Add("way " + (formation ?? "nobody")); return Long; }
                public double Range(string formation) { Asked.Add("range " + (formation ?? "nobody")); return formation != null && Bows.TryGetValue(formation, out double r) ? r : 0; }
                public double[] Look(double x, double y) { Asked.Add("look"); return new[] { High(x, y), Deep(x, y), Stands(x, y) ? 1.0 : 0 }; }
                protected virtual double EyesOf(string formation) => Eye;
                public List<SpotMan> Men(string formation, int most)
                {
                    Asked.Add("men " + formation + " " + most);
                    if (formation == null || !Who.TryGetValue(formation, out List<double[]> all)) return null;
                    // spread over the formation: the first, the last and those between
                    IEnumerable<double[]> some = all.Count <= most ? all : Enumerable.Range(0, most).Select(i => all[(int)Math.Round(i * (all.Count - 1.0) / Math.Max(1, most - 1))]);
                    return some.Select(p => Man(p[0], p[1], High(p[0], p[1]), EyesOf(formation))).ToList();
                }
                public bool Free(double[] a, double[] b)
                {
                    Lines++;
                    double far = Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]) + (b[2] - a[2]) * (b[2] - a[2]));
                    for (double s = 0.05; s < far - 0.05; s += 0.05)
                    {
                        double t = s / far, x = a[0] + (b[0] - a[0]) * t, y = a[1] + (b[1] - a[1]) * t, z = a[2] + (b[2] - a[2]) * t;
                        if (z < High(x, y) || Walls.Any(w => x >= w.x0 && x <= w.x1 && y >= w.y0 && y <= w.y1 && z < High(x, y) + w.top)) return false;
                    }
                    return true;
                }

                /// <summary>So many men side by side, 2 m apart, across the way to them.</summary>
                public Field With(string name, int men, double x, double y = 0, double bow = 0)
                {
                    Who[name] = Enumerable.Range(0, men).Select(i => new[] { x, y + (i - (men - 1) / 2.0) * 2 }).ToList();
                    Bows[name] = bow;
                    return this;
                }
                public Field Wall(double x, double top, double y0 = -100, double y1 = 100, double thick = 0.4) { Walls.Add((x, y0, x + thick, y1, top)); return this; }
            }

            /// <summary>The same, with a formation of riders whose eyes are 3.2 m high.</summary>
            private sealed class Riders : Field { protected override double EyesOf(string formation) => formation == "horsemen" ? 3.2 : Eye; }

            private static SpotMan Man(double x, double y, double z, double eyes = Eye) => new SpotMan { Feet = new[] { x, y, z }, Eyes = new[] { x, y, z + eyes }, Breast = new[] { x, y, z + 0.75 * eyes } };

            /// <summary>A spot with six men's places in it, 4 m apart, looking along the map's x.</summary>
            private static SpotTry At(double x, double y = 0, int stands = 6, double z = 0) => new SpotTry
            {
                At = new[] { x, y, z }, Face = new[] { 1.0, 0 }, Width = 24, Stands = Enumerable.Range(0, stands).Select(i => new[] { x, y + (i - (stands - 1) / 2.0) * 4, z }).ToList()
            };

            private static SpotAim Who(string name) => new SpotAim { Name = name };
            private static SpotAim Places(params double[][] p) => new SpotAim { Points = p.ToList() };

            private static SpotQuestion Ask(string who, SpotAim[] see, SpotAim[] hidden, params SpotTry[] at) => new SpotQuestion { For = who, See = see.ToList(), Hidden = (hidden ?? new SpotAim[0]).ToList(), Try = at.ToList(), Points = 8 };

            /// <summary>The whole question answered in one go; names are "spot 1", "spot 2" and so on.</summary>
            private static SpotCheck Whole(SpotQuestion q, Field f, double eye = Eye)
            {
                int n = 0;
                var c = new SpotCheck(q, f, eye, () => "spot " + ++n);
                for (int i = 0; i < 100000 && !c.Step(() => true); i++) { }
                return c;
            }

            private static string N(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);
            private static string Say(SpotSeen s) => s == null ? "nothing" : s.Free + " of " + s.Lines + " free, " + N(s.Near) + " to " + N(s.Far) + " m, " + N(s.Above) + " above, in range " + s.InRange;
            private static string Say(SpotRow r) => r == null ? "no row" : (r.Name ?? "no name") + (r.No != null ? ", no: " + r.No : "") + ", sees " + (r.See == null ? "null" : string.Join(" | ", r.See.Select(Say))) + ", hidden " + (r.Hidden == null ? "null" : string.Join(" | ", r.Hidden.Select(Say)));
            private static string Say(SpotCheck c) => c.Rows == null ? "no rows" : string.Join(" // ", c.Rows.Select(Say)) + "; " + c.Lines + " lines" + (c.Why != null ? "; why: " + c.Why : "");
            private static bool Near(double a, double b, double by = 0.05) => Math.Abs(a - b) <= by;

            // ---------- reading a question ----------

            public void Reading()
            {
                SpotQuestion q = SpotQuestion.Read(JObject.Parse("{\"id\": \"a3\", \"what\": \"spots\", \"for\": \"archers 2\", \"see\": [{\"name\": \"their infantry\"}, {\"points\": [[1.5, 2, 3], [4, 5, 6.25]]}], \"hidden\": [{\"name\": \"their archers\"}], "
                    + "\"try\": [{\"at\": [10, 20, 30.5], \"face\": [0.6, 0.8], \"width\": 46, \"stands\": [[11, 21, 31], [12, 22, 32]]}, {\"of\": \"archers 2\"}], \"points\": 5, \"keep\": true}"));
                Check(q.For == "archers 2" && q.From == null && q.Points == 5 && q.Keep, "contract, the question: for, points and keep (" + q.For + ", " + q.Points + ", " + q.Keep + ")");
                Check(q.See.Count == 2 && q.See[0].Name == "their infantry" && q.See[1].Name == null && q.See[1].Points.Count == 2 && q.See[1].Points[1].SequenceEqual(new[] { 4, 5, 6.25 }) && q.Hidden.Count == 1 && q.Hidden[0].Name == "their archers", "contract, the question: what must be seen, a formation or points, and whom to hide from");
                Check(q.Try.Count == 2 && q.Try[0].At.SequenceEqual(new[] { 10, 20, 30.5 }) && q.Try[0].Face.SequenceEqual(new[] { 0.6, 0.8 }) && q.Try[0].Width == 46 && q.Try[0].Stands.Count == 2 && q.Try[0].Stands[1].SequenceEqual(new[] { 12.0, 22, 32 }) && q.Try[0].Of == null && q.Try[1].Of == "archers 2",
                      "contract, the question: the places to try, or a formation as it stands");
                q = SpotQuestion.Read(JObject.Parse("{\"from\": \"infantry\", \"see\": [{\"name\": \"their infantry\"}]}"));
                Check(q.From == "infantry" && string.IsNullOrEmpty(q.For), "contract, the question: from where a way is looked for when nobody is named to stand there (" + q.From + ")");
                foreach (string bare in new[] { "{}", "{\"id\": \"a1\", \"what\": \"spots\"}", "{\"see\": null, \"hidden\": null, \"try\": null, \"points\": null, \"keep\": null, \"for\": null}" })
                {
                    SpotQuestion b = SpotQuestion.Read(JObject.Parse(bare));
                    Check(b != null && b.See != null && b.See.Count == 0 && b.Hidden != null && b.Hidden.Count == 0 && b.Try != null && b.Try.Count == 0 && b.Points == 8 && !b.Keep && string.IsNullOrEmpty(b.For), "contract, the question: what is missing is empty, points are 8, and nothing is kept (" + bare + ")");
                }
            }

            /// <summary>A place far off every map is no place; it is left out, and those beside it stay.</summary>
            public void FarAway()
            {
                foreach (string far in new[] { "[100001, 0, 0]", "[0, -100001, 0]", "[0, 0, 100001]", "[-1e300, 5, 5]" })
                {
                    SpotQuestion q = SpotQuestion.Read(JObject.Parse("{\"see\": [{\"points\": [[1, 2, 3], " + far + ", [99999, -99999, 0]]}], \"hidden\": [{\"points\": [" + far + ", [4, 5, 6]]}], \"try\": [{\"at\": [7, 8, 9], \"face\": [1, 0], \"stands\": [[7, 8, 9], " + far + "]}, {\"at\": " + far
                                                     + ", \"face\": [1, 0], \"stands\": [[7, 8, 9]]}]}"));
                    Check(q.See[0].Points.Count == 2 && q.See[0].Points[1][0] == 99999 && q.Hidden[0].Points.Count == 1 && q.Hidden[0].Points[0][0] == 4 && q.Try[0].At[0] == 7 && q.Try[0].Stands.Count == 1, "contract, the question: a place further than 100,000 m from 0 in any direction is left out, and those beside it stay (" + far + ")");
                    Check(q.Try.Skip(1).All(t => t.At == null), "contract, the question: nor is such a place tried (" + far + ")");
                }
            }

            public void OddQuestions()
            {
                string[] odd = { "null", "5", "-1", "1e300", "true", "\"x\"", "\"\"", "[]", "{}", "[null]", "[5]", "[\"x\"]", "[[]]", "[[1]]", "[[1, \"a\", null]]", "[{\"name\": 5}]", "[{\"name\": null, \"points\": null}]", "[{\"points\": 7}]", "[{\"points\": [[1, 2]]}]", "[{\"at\": \"x\", \"stands\": 5, \"face\": {}, \"width\": \"w\", \"of\": [1]}]" };
                var threw = new List<string>();
                int asked = 0;
                foreach (string field in new[] { "for", "from", "see", "hidden", "try", "points", "keep" })
                    foreach (string value in odd)
                    {
                        JObject o = JObject.Parse("{\"for\": \"archers\", \"see\": [{\"name\": \"foe\"}], \"hidden\": [], \"try\": [{\"at\": [0, 0, 0], \"face\": [1, 0], \"stands\": [[0, 0, 0]]}], \"points\": 3}");
                        o[field] = JToken.Parse(value);
                        asked++;
                        try
                        {
                            SpotQuestion q = SpotQuestion.Read(o);
                            if (q?.See == null || q.Hidden == null || q.Try == null) threw.Add(field + " = " + value + ": something is null");
                        }
                        catch (Exception e) { threw.Add(field + " = " + value + ": " + e.GetType().Name); }
                    }
                try { SpotQuestion.Read(null); } catch (Exception e) { threw.Add("no question at all: " + e.GetType().Name); }
                Check(threw.Count == 0, "contract, the question: reading never throws, whatever is written in it (" + asked + " tried" + (threw.Count > 0 ? "; " + string.Join("; ", threw.Take(6)) : "") + ")");
            }

            // ---------- what is seen ----------

            public void Seeing()
            {
                Field flat = new Field().With("archers", 20, -50, 0, 100).With("foe", 8, 50);
                SpotCheck c = Whole(Ask("archers", new[] { Who("foe") }, null, At(0)), flat);
                SpotSeen s = c.Rows.Single().See.Single();
                Check(s.Lines == 48 && s.Free == 48 && s.InRange == 48 && c.Lines == 48, "battle-spots.told-sight: on open flat ground eight men 50 m off are seen on every line, from six places in the block (" + Say(c) + ")");
                Check(s.Near <= s.Far && Near(s.Near, 50, 0.3) && Near(s.Far, Math.Sqrt(50 * 50 + 17 * 17), 0.6) && Near(s.Above, 0), "battle-spots.told-sight: how far, the nearest and the farthest, and as high as they stand (" + Say(s) + ")");
                Check(flat.Lines == c.Lines, "battle-spots.lines-decide: as many lines as the answer says went through the field (" + flat.Lines + ")");

                // a wall in between, and a hill from which one sees over it
                Field walled = new Field().With("foe", 8, 50).Wall(45, 5);
                s = Whole(Ask(null, new[] { Who("foe") }, null, At(0)), walled).Rows.Single().See.Single();
                Check(s.Lines == 48 && s.Free == 0, "battle-spots.sight-line: a wall of 5 m right before them: not one line is free (" + Say(s) + ")");
                walled.High = (x, y) => x < 10 ? 60 : 0;
                s = Whole(Ask(null, new[] { Who("foe") }, null, At(9.5)), walled).Rows.Single().See.Single();
                Check(s.Free == 48 && Near(s.Above, 60) && Near(s.Near, Math.Sqrt(40.5 * 40.5 + 60.4 * 60.4), 0.6), "battle-spots.told-sight: from a hill of 60 m they are seen over that wall; the hill's height is told, though the question gave none, and the distance is that of the line itself (" + Say(s) + ")");
                // the edge of a hill of one's own hides who stands below it
                s = Whole(Ask(null, new[] { Who("foe") }, null, At(-40)), walled).Rows.Single().See.Single();
                Check(s.Free == 0, "battle-spots.sight-line: from the middle of the same hill its own edge cuts every line (" + Say(s) + ")");
                // half of them behind a house
                Field house = new Field().With("foe", 8, 50).Wall(49, 5, -100, 0);
                s = Whole(Ask(null, new[] { Who("foe") }, null, At(0)), house).Rows.Single().See.Single();
                Check(s.Lines == 48 && s.Free > 0 && s.Free < 48 && Near(s.Free, 24, 6), "battle-spots.told-sight: four of the eight stand close behind a house: about half the lines are free (" + Say(s) + ")");
                // from below
                Field up = new Field { High = (x, y) => x > 40 ? 12 : 0 }.With("foe", 8, 41);
                s = Whole(Ask(null, new[] { Who("foe") }, null, At(0)), up).Rows.Single().See.Single();
                Check(Near(s.Above, -12), "battle-spots.told-sight: a target 12 m higher: the spot lies 12 m below it (" + Say(s) + ")");
            }

            /// <summary>A line runs from the shooter's eyes to the target's breast; the others look from their eyes at the breast of who stands on the spot.</summary>
            public void EyesAndBreasts()
            {
                // half way, a line from eyes at 1.7 to a breast at 1.275 lies 1.49 above the ground
                foreach (var (top, sees) in new[] { (1.3, true), (1.45, true), (1.55, false), (1.65, false) })
                {
                    Field f = new Field().With("foe", 1, 60).Wall(30, top, thick: 0.1);
                    SpotSeen s = Whole(Ask(null, new[] { Who("foe") }, null, At(0, 0, 1)), f).Rows.Single().See.Single();
                    Check(s.Lines == 1 && s.Free == (sees ? 1 : 0), "battle-spots.sight-line: a wall of " + N(top) + " m half way: " + (sees ? "the line passes over it" : "it cuts the line") + ", which runs from the eyes to the breast (" + Say(s) + ")");
                }
                // a low wall right before the spot: they look at its men's breasts, its men look out over it
                foreach (var (top, seen) in new[] { (1.2, true), (1.4, false) })
                {
                    Field f = new Field().With("foe", 1, 60).Wall(1, top, thick: 0.1);
                    SpotRow r = Whole(Ask(null, new[] { Who("foe") }, new[] { Who("foe") }, At(0, 0, 1)), f).Rows.Single();
                    Check(r.See.Single().Free == 1 && r.Hidden.Single().Free == (seen ? 1 : 0), "battle-spots.sight-line: behind a wall of " + N(top) + " m the spot's men look out over it, and the others " + (seen ? "see their breasts" : "don't see their breasts") + " (" + Say(r) + ")");
                }
                // riders' eyes, as the question's own formation has them
                Field high = new Field().With("foe", 1, 60).Wall(1, 2.2, thick: 0.1);
                SpotRow foot = Whole(Ask(null, new[] { Who("foe") }, new[] { Who("foe") }, At(0, 0, 1)), high).Rows.Single(), riders = Whole(Ask(null, new[] { Who("foe") }, new[] { Who("foe") }, At(0, 0, 1)), high, 3.2).Rows.Single();
                Check(foot.See.Single().Free == 0 && riders.See.Single().Free == 1 && riders.Hidden.Single().Free == 1, "contract: eyes 3.2 m high look over a wall of 2.2 m, those at 1.7 don't, and a breast at three quarters of 3.2 is seen over it (" + Say(foot) + " / " + Say(riders) + ")");
            }

            public void PointsAndEyes()
            {
                // half way a line from eyes at 1.7 lies 1.49 above the ground
                foreach (double eye in new[] { 0.3, 0, -1 })
                {
                    Field[] f = { new Field().With("foe", 1, 60).Wall(30, 1.45, thick: 0.1), new Field().With("foe", 1, 60).Wall(30, 1.55, thick: 0.1) };
                    int[] free = f.Select(x => Whole(Ask(null, new[] { Who("foe") }, null, At(0, 0, 1)), x, eye).Rows.Single().See.Single().Free).ToArray();
                    Check(free[0] == 1 && free[1] == 0, "contract: eyes of " + N(eye) + " m count as not known, and are taken at 1.7 (" + free[0] + ", " + free[1] + ")");
                }
                // a place to be seen is looked at 1.2 m above the ground there
                foreach (var (top, sees) in new[] { (1.1, true), (1.35, false) })
                {
                    Field f = new Field().Wall(59, top, thick: 0.1);
                    SpotSeen s = Whole(Ask(null, new[] { Places(new[] { 60.0, 0, 0 }) }, null, At(0, 0, 1)), f).Rows.Single().See.Single();
                    Check(s.Lines == 1 && s.Free == (sees ? 1 : 0), "contract: a place given as a point is looked at 1.2 m above it: a wall of " + N(top) + " m right before it " + (sees ? "doesn't hide it" : "hides it") + " (" + Say(s) + ")");
                }
                Field yard = new Field().Wall(40, 6, -100, 0);
                double[][] places = { new[] { 60.0, -10, 0 }, new[] { 60.0, -8, 0 }, new[] { 60.0, 30, 0 } };
                SpotSeen three = Whole(Ask(null, new[] { Places(places) }, null, At(0, 0, 2)), yard).Rows.Single().See.Single();
                Check(three.Lines == 6 && three.Free == 2, "battle-spots.told-sight: three places, two of them behind a wall: two of six lines are free (" + Say(three) + ")");
                // watchers given as places: is the spot seen from there?
                SpotRow r = Whole(Ask(null, new SpotAim[0], new[] { Places(places) }, At(0, 0, 2)), yard).Rows.Single();
                Check(r.Hidden.Single().Lines == 6 && r.Hidden.Single().Free == 2 && r.Hidden.Single().InRange == -1, "battle-spots.question: hidden from places instead of a formation: as many lines, and nobody there is known to shoot (" + Say(r) + ")");
            }

            public void InReach()
            {
                foreach (var (bow, reach) in new[] { (100.0, 48), (40.0, 0) })
                {
                    Field f = new Field().With("archers", 20, -50, 0, bow).With("foe", 8, 60);
                    SpotSeen s = Whole(Ask("archers", new[] { Who("foe") }, null, At(0)), f).Rows.Single().See.Single();
                    Check(s.Free == 48 && s.InRange == reach, "battle-spots.told-sight: men with bows that carry " + N(bow) + " m, and a target 60 m off: seen on every line, " + (reach > 0 ? "all within bowshot" : "none within bowshot") + " (" + Say(s) + ")");
                }
                // some near, some far; and only what is seen counts
                Field two = new Field().With("archers", 20, -50, 0, 80).With("foe", 0, 0);
                two.Who["foe"] = new List<double[]> { new[] { 50.0, 0 }, new[] { 50.0, 2 }, new[] { 110.0, 0 }, new[] { 110.0, 2 } };
                SpotSeen near = Whole(Ask("archers", new[] { Who("foe") }, null, At(0)), two).Rows.Single().See.Single();
                Check(near.Lines == 24 && near.Free == 24 && near.InRange == 12, "battle-spots.told-sight: two men at 50 m and two at 110, bows of 80 m: half the lines are within bowshot (" + Say(near) + ")");
                two.Wall(48, 5);
                near = Whole(Ask("archers", new[] { Who("foe") }, null, At(0)), two).Rows.Single().See.Single();
                Check(near.Free == 0 && near.InRange == 0, "battle-spots.told-sight: behind a wall nothing is in reach, however near (" + Say(near) + ")");
                // the others' own bows count for what they can hit on the spot
                Field theirs = new Field().With("archers", 20, -50, 0, 200).With("foe", 8, 60, 0, 40).With("far bows", 8, 60, 0, 90).With("spears", 8, 60);
                SpotRow r = Whole(Ask("archers", new[] { Who("foe") }, new[] { Who("foe"), Who("far bows"), Who("spears") }, At(0)), theirs).Rows.Single();
                Check(r.Hidden.All(h => h.Free == 48) && r.Hidden[0].InRange == 0 && r.Hidden[1].InRange == 48 && r.Hidden[2].InRange == -1, "battle-spots.told-sight: how much of the spot the others reach goes by their own bows: 40 m, 90 m, and none at all (" + Say(r) + ")");
                // nothing to shoot
                Field spears = new Field().With("infantry", 20, -50).With("foe", 8, 60);
                foreach (string who in new[] { "infantry", null })
                {
                    SpotSeen s = Whole(Ask(who, new[] { Who("foe") }, null, At(0)), spears).Rows.Single().See.Single();
                    Check(s.InRange == -1 && s.Free == 48, "contract: " + (who == null ? "nobody is named who shall stand there" : "men without anything to shoot") + ": in_range is -1, and what they see is told all the same (" + Say(s) + ")");
                }
                SpotCheck c = Whole(Ask("archers", new[] { Who("foe") }, new[] { Who("foe"), Who("far bows"), Who("spears") }, At(0)), theirs);
                Check(c.Reach != null && new[] { ("foe", 40.0), ("far bows", 90.0), ("spears", 0.0), ("archers", 200.0) }.All(x => c.Reach.TryGetValue(x.Item1, out double m) && m == x.Item2), "contract: how far those can shoot from whom it hides, and those who shall stand there, by their names; 0 for men with nothing to shoot (" + (c.Reach == null ? "null" : string.Join(", ", c.Reach.Select(k => k.Key + " " + N(k.Value)))) + ")");
            }

            /// <summary>Whatever becomes of one place or one formation, every row stands where it was asked.</summary>
            public void RowsInOrder()
            {
                Field f = new Field().With("one", 3, 30).With("two", 5, 60, 0, 70).With("three", 8, 90).Wall(80, 9);
                SpotRow r = Whole(Ask(null, new[] { Who("three"), Who("two"), Who("one") }, new[] { Who("two"), Who("three"), Who("one") }, At(0)), f).Rows.Single();
                Check(r.See.Count == 3 && r.See[0].Lines == 48 && r.See[0].Free == 0 && r.See[1].Lines == 30 && r.See[1].Free == 30 && r.See[2].Lines == 18 && r.See[2].Free == 18, "contract: what must be seen stands in the order asked (" + Say(r) + ")");
                Check(r.Hidden.Count == 3 && r.Hidden[0].Lines == 30 && r.Hidden[0].InRange == 30 && r.Hidden[1].Lines == 48 && r.Hidden[1].Free == 0 && r.Hidden[2].Lines == 18, "contract: so do those it hides from (" + Say(r) + ")");
                f.Stands = (x, y) => x < 10 || x > 14;
                List<SpotRow> rows = Whole(Ask(null, new[] { Who("one") }, null, At(0), At(12), At(20), At(-40)), f).Rows;
                Check(rows.Count == 4 && rows[1].No != null && new[] { 0, 2, 3 }.All(i => rows[i].No == null) && Near(rows[0].See[0].Near, 30, 1) && Near(rows[2].See[0].Near, 10, 1) && Near(rows[3].See[0].Near, 70, 1), "contract: one row for each place, in the order asked, also when nobody can stand at one (" + string.Join(" // ", rows.Select(Say)) + ")");
            }

            // ---------- a little in each picture ----------

            public void ALittleAtATime()
            {
                Field Made() => new Field().With("archers", 30, -50, 0, 80).With("foe", 12, 60, 0, 65).With("others", 5, 70, 20).Wall(50, 4, -6, 6);
                SpotQuestion Asks() { SpotQuestion q = Ask("archers", new[] { Who("foe"), Places(new[] { 40.0, 5, 0 }, new[] { 55.0, 0, 0 }) }, new[] { Who("foe"), Who("others") }, At(0), At(5, 12), At(-20, 3)); q.Keep = true; return q; }
                Field once = Made();
                SpotCheck whole = Whole(Asks(), once);
                string right = Told(whole);
                foreach (int most in new[] { 1, 7, 50 })
                {
                    Field f = Made();
                    int n = 0, steps = 0, over = 0;
                    var c = new SpotCheck(Asks(), f, Eye, () => "spot " + ++n);
                    bool done = false;
                    while (!done && steps < 100000)
                    {
                        int before = f.Lines;
                        done = c.Step(() => f.Lines - before < most);
                        steps++;
                        if (f.Lines - before > most + 1) over++;
                    }
                    Check(done && Told(c) == right, "battle-spots.light: there is time for " + most + " line" + (most == 1 ? "" : "s") + " in each picture: " + steps + " pictures later the answer is the same as in one go" + (Told(c) == right ? "" : " (" + Told(c) + " instead of " + right + ")"));
                    Check(over == 0 && steps >= whole.Lines / (most + 1), "battle-spots.light: it stops when no time is left (" + most + " lines a picture: " + steps + " pictures for " + whole.Lines + " lines, " + over + " of them with too many)");
                    int all = f.Lines;
                    Check(c.Step(() => true) && c.Step(() => false) && f.Lines == all && Told(c) == right, "contract: asked again when it is done it says so and looks at nothing more");
                }
                Field late = Made();
                int k = 0;
                var up = new SpotCheck(Asks(), late, Eye, () => "spot " + ++k);
                int pictures = 0;
                while (!up.Step(() => false) && pictures < 100000) pictures++;
                Check(pictures > 0 && pictures <= whole.Lines + 500 && Told(up) == right, "contract: with no time left from the start it still gets on, one step at least each time (" + pictures + " pictures for " + whole.Lines + " lines)");
                Check(whole.Lines == once.Lines && whole.Lines == whole.Rows.Sum(r => r.See.Sum(s => s.Lines) + r.Hidden.Sum(s => s.Lines)), "battle-spots.lines-decide: the number of lines is that of all rows together (" + whole.Lines + ")");
            }

            /// <summary>All of an answer in words, so that two can be compared.</summary>
            private static string Told(SpotCheck c) => string.Join(" // ", (c.Rows ?? new List<SpotRow>()).Select(r => Say(r) + ", way " + (r.Way == null ? "none" : N(r.Way.Value)) + ", front " + (r.Front == null ? "none" : string.Join(";", r.Front.Select(p => string.Join("/", p.Select(N)))))))
                + " | " + c.Lines + " | " + (c.Why ?? "") + " | " + (c.Reach == null ? "" : string.Join(", ", c.Reach.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + " " + N(x.Value))));

            // ---------- where nobody can stand or get to ----------

            public void CantStand()
            {
                Field f = new Field { Stands = (x, y) => x < 100 }.With("archers", 20, -50, 0, 100).With("foe", 8, 50);
                f.Way0 = (who, to) => to[1] < 50;
                SpotQuestion q = Ask("archers", new[] { Who("foe") }, new[] { Who("foe") }, At(120), At(0, 80), At(0));
                q.Keep = true;
                SpotCheck c = Whole(q, f);
                bool Bare(SpotRow r) => !string.IsNullOrWhiteSpace(r.No) && r.Name == null && r.See == null && r.Hidden == null && r.Way == null && r.Front == null;
                Check(c.Rows.Count == 3 && Bare(c.Rows[0]), "battle-spots.told-ground: a place where nobody can stand: the row says so, and the rest is left out (" + Say(c.Rows[0]) + ")");
                Check(Bare(c.Rows[1]), "battle-spots.told-ground: a place no way leads to for that formation: the row says so, and the rest is left out (" + Say(c.Rows[1]) + ")");
                Check(c.Rows[2].No == null && c.Rows[2].See[0].Free == 48 && c.Lines == 96, "battle-spots.told-ground: the one they can get to is told in full, and no line is spent on the others (" + Say(c.Rows[2]) + "; " + c.Lines + " lines)");
                Check(c.Rows[2].Name == "spot 1" && c.Rows[0].Name == null && c.Rows[1].Name == null, "contract: only a place where men can stand gets a name (" + string.Join(", ", c.Rows.Select(r => r.Name ?? "none")) + ")");
                // some of the block's places are in the water
                Field shore = new Field { Stands = (x, y) => y > -4 }.With("foe", 8, 50);
                SpotSeen s = Whole(Ask(null, new[] { Who("foe") }, null, At(0)), shore).Rows.Single().See.Single();
                Check(s.Lines == 32 && s.Free == 32, "battle-spots.lines-decide: two of the block's six places can't be stood on: the numbers rest on the lines from the other four (" + Say(s) + ")");
                SpotTry none = At(0);
                none.Stands = none.Stands.Select(p => new[] { p[0], p[1] - 40, p[2] }).ToList();
                SpotRow nowhere = Whole(Ask(null, new[] { Who("foe") }, null, none), shore).Rows.Single();
                Check(!string.IsNullOrWhiteSpace(nowhere.No), "contract: none of the block's places can be stood on: the row says so (" + Say(nowhere) + ")");
            }

            public void WhatIsAsked()
            {
                foreach (bool keep in new[] { true, false })
                    foreach (string who in new[] { "archers", null })
                    {
                        Field f = new Field().With("archers", 20, -50, 0, 100).With("foe", 8, 50);
                        SpotQuestion q = Ask(who, new[] { Who("foe") }, null, At(0), At(5));
                        q.Keep = keep;
                        SpotCheck c = Whole(q, f);
                        int reach = f.Asked.Count(a => a.StartsWith("reach ", StringComparison.Ordinal)), way = f.Asked.Count(a => a.StartsWith("way ", StringComparison.Ordinal)), look = f.Asked.Count(a => a == "look");
                        Check((who != null ? reach > 0 : reach == 0) && (who != null && keep ? way > 0 : way == 0) && (keep ? look > 0 : look == 0), "contract: " + (who == null ? "nobody named to stand there" : "a formation named") + (keep ? ", spots kept" : ", nothing kept") + ": whether there is a way is asked "
                              + (who != null ? "" : "not at all") + ", how long it is " + (who != null && keep ? "too" : "not") + ", and what lies in front " + (keep ? "too" : "not") + " (" + reach + ", " + way + ", " + look + ")");
                        Check(c.Rows.All(r => keep ? r.Name != null && r.Front != null && r.Front.Count > 0 : r.Name == null && (r.Front == null || r.Front.Count == 0)) && c.Rows.All(r => (r.Way != null) == (who != null && keep)), "contract: names, the way and what lies in front are told only for spots that are kept (" + Say(c) + ")");
                    }
                // as many places of a formation as the question says
                Field many = new Field().With("foe", 40, 50).With("others", 40, 60);
                SpotQuestion three = Ask(null, new[] { Who("foe") }, new[] { Who("others") }, At(0));
                three.Points = 3;
                SpotRow row = Whole(three, many).Rows.Single();
                Check(row.See[0].Lines == 18 && row.Hidden[0].Lines == 18, "contract: with points 3 a formation is looked at in three places, whoever looks (" + Say(row) + ")");
            }

            /// <summary>Nobody is named to stand there: a way is looked for from the formation the question names for that, and from none when it names none.</summary>
            public void FromWhere()
            {
                foreach (var (who, from, looks) in new[] { ("archers", null, "archers"), (null, "infantry", "infantry"), ("archers", "infantry", "archers"), (null, (string)null, null) })
                {
                    Field f = new Field().With("archers", 20, -50, 0, 100).With("infantry", 20, -60).With("foe", 8, 50);
                    f.Way0 = (name, to) => to[1] < 20;
                    f.Long = 77;
                    SpotQuestion q = Ask(who, new[] { Who("foe") }, null, At(0, 40), At(0));
                    q.From = from;
                    q.Keep = true;
                    SpotCheck c = Whole(q, f);
                    string[] asked = f.Asked.Where(a => a.StartsWith("reach ", StringComparison.Ordinal) || a.StartsWith("way ", StringComparison.Ordinal)).Select(a => a.Split(new[] { ' ' }, 2)[1]).Distinct().ToArray();
                    string what = (who == null ? "nobody is named to stand there" : who + " shall stand there") + (from == null ? "" : ", and " + from + " named to go from");
                    Check(looks == null ? asked.Length == 0 : asked.SequenceEqual(new[] { looks }), "contract, from: " + what + ": a way is looked for " + (looks == null ? "from nowhere" : "for " + looks) + " (" + (asked.Length > 0 ? string.Join(", ", asked) : "none asked") + ")");
                    Check(c.Rows.Count == 2 && (c.Rows[0].No != null) == (looks != null) && c.Rows[1].No == null && (looks == null ? c.Rows[1].Way == null : c.Rows[1].Way == 77), "contract, from: " + what + ": the place without a way " + (looks == null ? "is told like any other" : "gets a \"no\", and the other one its way") + " (" + Say(c) + ")");
                    Check(c.Rows[1].See[0].InRange == (who == null ? -1 : 48), "contract, from: whose bows count is still a matter of who shall stand there (" + Say(c.Rows[1]) + ")");
                }
            }

            public void Kept()
            {
                // ahead: a ditch of water from 20 to 25 m, a step up of 3 m at 40, and ground nobody can stand on from 45
                Field f = new Field { High = (x, y) => x >= 40 ? 13 : 10, Deep = (x, y) => x >= 19 && x <= 26 ? 1.5 : 0, Stands = (x, y) => x < 44 }.With("archers", 20, -50, 0, 100).With("foe", 8, 50);
                f.Long = 140.2;
                SpotQuestion q = Ask("archers", new[] { Who("foe") }, null, At(0), At(3));
                q.Keep = true;
                SpotCheck c = Whole(q, f);
                SpotRow r = c.Rows[0];
                Check(c.Rows.All(x => x.Inside == null), "contract: whether a spot lies inside a castle is not for the check of its lines to say, and stays open");
                Check(c.Rows.Select(x => x.Name).SequenceEqual(new[] { "spot 1", "spot 2" }), "battle-spots.spot: each kept spot gets a name of its own, in their order (" + string.Join(", ", c.Rows.Select(x => x.Name ?? "none")) + ")");
                Check(r.Way != null && Near(r.Way.Value, 140.2) && r.At != null && Near(r.At[0], 0) && Near(r.At[1], 0) && Near(r.At[2], 10), "battle-spots.told-ground: how long the way is, and where the spot lies, at the ground's true height (" + (r.Way == null ? "no way" : N(r.Way.Value)) + ", " + (r.At == null ? "nowhere" : string.Join("/", r.At.Select(N))) + ")");
                string front = r.Front == null ? "null" : string.Join("; ", r.Front.Select(p => string.Join("/", p.Select(N))));
                Check(r.Front != null && r.Front.Count == 20 && r.Front.Select((p, i) => p.Length == 4 && Near(p[0], 2.5 * (i + 1), 1e-6)).All(x => x), "contract, front: each 2.5 m up to 50, four numbers each (" + front + ")");
                Check(r.Front != null && r.Front.All(p => p[2] > 0 == (p[0] >= 19 && p[0] <= 26)), "battle-spots.told-ground: water ahead is told where it lies (" + front + ")");
                Check(r.Front != null && r.Front.All(p => Near(p[1], p[0] >= 40 ? 3 : 0)), "battle-spots.told-ground: a step of 3 m up is told against the spot's own height (" + front + ")");
                Check(r.Front != null && r.Front.All(p => p[3] == (p[0] < 44 ? 1 : 0)), "battle-spots.told-ground: and where men can't stand (" + front + ")");
                // it goes along the way the spot faces
                SpotTry side = At(0);
                side.Face = new[] { 0.0, 1 };
                Field left = new Field { High = (x, y) => y > 9 ? 5 : 0 }.With("foe", 8, 50);
                q = Ask(null, new[] { Who("foe") }, null, side);
                q.Keep = true;
                r = Whole(q, left).Rows.Single();
                Check(r.Front != null && r.Front.Count == 20 && r.Front.All(p => Near(p[1], p[0] > 9 ? 5 : 0)), "contract, front: it lies along the way the spot faces (" + (r.Front == null ? "null" : string.Join("; ", r.Front.Take(6).Select(p => string.Join("/", p.Select(N))))) + ")");
                f.Long = -1;
                q = Ask("archers", new[] { Who("foe") }, null, At(0));
                q.Keep = true;
                r = Whole(q, f).Rows.Single();
                Check(r.No == null && r.Way == null && r.See[0].Lines > 0, "contract: a way whose length can't be told is left out, and the spot is as good as before (" + (r.Way == null ? "none" : N(r.Way.Value)) + ")");
            }

            /// <summary>A formation of its own as it stands at that moment.</summary>
            public void AsItStands()
            {
                Field f = new Field().With("archers", 4, 0, 0, 100).With("foe", 8, 50).Wall(45, 5);
                SpotRow behind = Whole(Ask("archers", new[] { Who("foe") }, null, new SpotTry { Of = "archers" }), f).Rows.Single();
                Check(behind.No == null && behind.See.Single().Lines == 32 && behind.See.Single().Free == 0, "battle-spots.one-spot: a formation as it stands, with a wall before the target: from none of its men's places can they be seen (" + Say(behind) + ")");
                f.With("archers", 4, 46.5, 0, 100);
                SpotRow past = Whole(Ask("archers", new[] { Who("foe") }, null, new SpotTry { Of = "archers" }), f).Rows.Single();
                Check(past.See.Single().Free == past.See.Single().Lines && past.See.Single().Free > 0, "battle-spots.one-spot: it has gone past the wall: the same question is answered from where it stands now (" + Say(past) + ")");
                f.With("archers", 30, 47, 0, 100);
                int looks = Whole(Ask("archers", new[] { Who("foe") }, null, new SpotTry { Of = "archers" }), f).Rows.Single().See.Single().Lines;
                Check(looks >= 48 && looks % 8 == 0, "contract: of a large formation at least six men's places are looked from (" + looks + " lines for eight men to be seen)");
                // its men bring their own eyes: riders look over a wall that hides them from men on foot
                var riders = new Riders().With("horsemen", 4, 0, 0, 0).With("foe", 1, 60).Wall(1, 2.2, thick: 0.1);
                SpotRow high = Whole(Ask(null, new[] { Who("foe") }, new[] { Who("foe") }, new SpotTry { Of = "horsemen" }), riders).Rows.Single();
                Check(high.See.Single().Free == 4 && high.Hidden.Single().Free == 4, "contract: a formation as it stands looks with its own men's eyes and is seen at their own breasts (" + Say(high) + ")");
                f.Who["nobody left"] = new List<double[]>();
                SpotRow empty = Whole(Ask("archers", new[] { Who("foe") }, null, new SpotTry { Of = "nobody left" }), f).Rows.Single();
                Check(!string.IsNullOrWhiteSpace(empty.No), "contract: a formation with no man left: its row says so (" + Say(empty) + ")");
                SpotCheck gone = Whole(Ask("archers", new[] { Who("foe") }, null, new SpotTry { Of = "horsemen" }, At(47)), f);
                Check(gone.Rows.Count == 2 && !string.IsNullOrWhiteSpace(gone.Rows[0].No) && gone.Rows[1].No == null && gone.Rows[1].See[0].Free > 0, "battle-spots.one-spot: a formation that isn't there: its row says so, and the next place is answered (" + Say(gone) + ")");
            }

            /// <summary>Before the fight nobody tells where a formation of mine stands: the scene has no men of it to give, and then nothing is looked at, for half an answer would look like a whole one.</summary>
            public void NotToBeKnown()
            {
                foreach (bool seen in new[] { true, false })
                {
                    Field f = new Field().With("archers", 20, -50, 0, 100).With("foe", 8, 50);
                    SpotAim[] all = { Who("foe"), Who("their infantry") }, one = { Who("foe") };
                    SpotQuestion q = Ask("archers", seen ? all : one, seen ? one : all, At(0), At(5));
                    q.Keep = true;
                    SpotCheck c = Whole(q, f);
                    Check(!string.IsNullOrWhiteSpace(c.Why) && (c.Rows == null || c.Rows.Count == 0) && c.Lines == 0 && f.Lines == 0, "battle-spots.may-know: before the fight, a formation of mine " + (seen ? "is to be seen" : "is to be hidden from") + ": nothing is looked at, and the answer says why (" + Say(c) + ")");
                }
            }

            public void NothingToCheck()
            {
                Field f = new Field().With("archers", 20, -50, 0, 100).With("foe", 8, 50, 0, 60);
                SpotCheck c = Whole(Ask("archers", new[] { Who("foe") }, new[] { Who("foe") }), f);
                Check(c.Rows != null && c.Rows.Count == 0 && c.Lines == 0 && f.Lines == 0 && c.Why == null, "contract: no place to try: nothing is checked, and nothing is wrong (" + Say(c) + ")");
                Check(c.Reach != null && c.Reach.TryGetValue("foe", out double reach) && reach == 60 && c.Reach.TryGetValue("archers", out double own) && own == 100, "contract: the formations are told all the same (" + (c.Reach == null ? "null" : string.Join(", ", c.Reach.Select(k => k.Key + " " + N(k.Value)))) + ")");
                c = Whole(Ask("archers", new[] { Who("foe") }, null, At(0)), f);
                Check(c.Why == null && c.Rows.Single().Hidden != null && c.Rows.Single().Hidden.Count == 0, "battle-spots.question: whom to hide from may be left out (" + Say(c) + ")");
            }

            // ---------- a spot in an order ----------

            public void InOrders()
            {
                var ground = new BattleGround { Things = new List<BattleThing> { new BattleThing { Name = "gate", Kind = "place", X = 5, Y = 5 } } };
                Check(ground.Spots != null && ground.Spots.Count == 0 && ground.By("spot 3") == null, "contract: no spots before the agent has asked for any");
                ground.Spots.Add(new BattleThing { Name = "spot 3", Kind = "place", X = 40, Y = 20, Z = 7, Width = 46, Facing = new[] { 1.0, 0 } });
                Check(ground.By("spot 3")?.X == 40 && ground.By("SPOT 3")?.X == 40 && ground.By("gate")?.X == 5 && ground.By("spot 4") == null, "contract: a spot is found by its name, like a thing");
                ground.Spots.Add(new BattleThing { Name = "gate", Kind = "place", X = 99 });
                Check(ground.By("gate").X == 5, "contract: a thing of that name comes before a spot");
                string wake = JsonConvert.SerializeObject(ground);
                Check(!wake.Contains("spot 3") && wake.Contains("gate"), "contract: the spots are never written into a wake");
                var now = new BattleMoment();
                now.Own.Add(new BattleFormation { Name = "archers", Men = 120, At = new[] { 0.0, 0 }, Width = 40 });
                BattleOrder To(string place, bool fit = false) => new BattleOrder { Formation = "archers", Do = "go", At = new BattleSpot { Name = place }, Fit = fit };
                Check(BattleCheck.Order(To("spot 3"), now, ground) == null, "battle-spots.in-orders: a formation can be sent to a spot by its name (" + (BattleCheck.Order(To("spot 3"), now, ground) ?? "fine") + ")");
                Check(BattleCheck.Order(To("spot 3", true), now, ground) == null, "contract: \"fit\" can be used at a spot, for it has a width (" + (BattleCheck.Order(To("spot 3", true), now, ground) ?? "fine") + ")");
                string no = BattleCheck.Order(To("spot 8"), now, ground);
                Check(no != null && no.Contains("spot 8"), "battle-spots.in-orders: a spot nobody named is refused, by that name (" + (no ?? "not refused") + ")");
            }
        }
    }
}
