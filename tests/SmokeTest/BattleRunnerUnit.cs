using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-runner (ontology/contracts/battle-runner.md): written orders read and refused, their expressions, what a look does with their rules, and when things are
        /// worked out; then my own four orders, played through second by second on a made-up field.
        /// Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract". Words for the agent are looked at for the names
        /// and numbers in them, never for their wording.
        /// </summary>
        private static void BattleRunnerUnitTests() => new BattleRunnerBench().Run();

        private sealed class BattleRunnerBench
        {
            public void Run()
            {
                foreach (Action part in new Action[]
                {
                    Geometry, Definitions, OurOrders, Faults, FaultsInOrders, Taken, Limits, SeveralFaults, NoDefinition, Garbled,
                    NamesOfThis, NamesUnknown, NamesOfField, Arithmetic, Functions, Nearest, GoneOnes, BeforeTheFight, OddValues, Places, Words,
                    FirstLook, FirstRuleWins, CallsOnce, AFreshStep, Memory, SameField,
                    WhenWorkedOut, Again, PlaceAndSpot, NamedPlace, Everywhere, NobodyToAimAt,
                    Refused, GoesWithTheFirst, FormationGone, Done, Ends, OtherLanguage,
                    HoldAPlace, Strike, StayBy, ShootAndKeepAway
                })
                {
                    // a part that throws doesn't stop the checks of the others
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }

            // ---------- helpers ----------

            private static string N(double d) => d.ToString("0.####", CultureInfo.InvariantCulture);
            private static string Text(IEnumerable<string> lines) => lines == null ? "null" : lines.Any() ? string.Join(" / ", lines) : "nothing";
            private static bool Says(string line, params string[] words) => line != null && words.All(w => line.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            private static bool Tells(IEnumerable<string> lines, params string[] words) => lines != null && lines.Any(l => Says(l, words));
            private static bool Same(string a, string b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
            /// <summary>Is this number in the text, however it is written (1,200 or 1200)?</summary>
            private static bool Number(string text, double n) => text != null && Regex.Matches(text, @"(?<![\w.])-?\d{1,3}(,\d{3})+(\.\d+)?|(?<![\w.])-?\d+(\.\d+)?").Cast<Match>()
                                                                      .Any(m => Math.Abs(double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture) - n) < 0.01);
            private static string Point(double[] p) => p == null ? "no point" : "[" + string.Join(", ", p.Select(N)) + "]";
            private static bool At(double[] p, double ahead, double beside, double within = 0.5) => p != null && p.Length == 2 && Math.Abs(p[0] - ahead) <= within && Math.Abs(p[1] - beside) <= within;
            private static string Told(BattleOrder o) => o == null ? "nothing" : o.Do + (o.At == null ? "" : " to " + (o.At.Point != null ? Point(o.At.Point) : o.At.Name ?? N(o.At.By) + " m " + o.At.Where + " " + o.At.Of)) + (o.Target == null ? "" : " " + o.Target) + (o.Whom == null ? "" : " " + o.Whom);

            /// <summary>A definition read, written here with ' for "; an exception is a fault of its own.</summary>
            private static BattleWritten Read(string json, out List<string> faults)
            {
                faults = null;
                BattleWritten w = null;
                try { w = BattleWritten.Read(json?.Replace('\'', '"'), out faults); }
                catch (Exception e) { Check(false, "contract: reading a definition never throws (" + e.GetType().Name + " from " + json + ")"); }
                if (faults == null) faults = new List<string>();
                return w;
            }

            /// <summary>One of these checks' own definitions, which must be free of faults.</summary>
            private static BattleWritten Good(string json)
            {
                BattleWritten w = Read(json, out List<string> faults);
                if (w == null || faults.Count > 0) Check(false, "contract: a definition without a fault is read (" + Text(faults) + " in " + json + ")");
                return faults.Count > 0 ? null : w;
            }

            private static BattleRunner Start(BattleWritten w, BattleOrder order, BattleMoment m, out string refused, BattleGround ground = null)
            {
                refused = null;
                if (w == null) return null;
                try { return BattleRunner.Start(w, order, m, out refused, ground); }
                catch (Exception e) { Check(false, "contract: Start throws nothing (" + e.GetType().Name + ": " + e.Message + ")"); return null; }
            }

            /// <summary>Definition and order begun; a refusal is a failure of its own.</summary>
            private static BattleRunner Begin(string json, BattleMoment m, BattleOrder order = null, BattleGround ground = null)
            {
                BattleRunner r = Start(Good(json), order ?? Order(), m, out string refused, ground);
                if (refused != null) Check(false, "contract: nothing stands against this order, so it isn't refused (" + refused + " in " + json + ")");
                return r;
            }

            private static readonly BattleRun Nothing = new BattleRun { Calls = new List<string>() };

            private static BattleRun Look(BattleRunner r, BattleMoment m, bool done = false)
            {
                if (r == null) return Nothing;
                BattleRun run;
                try { run = r.Look(m, done); }
                catch (Exception e) { Check(false, "contract: Look throws nothing (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); return Nothing; }
                if (run?.Calls == null) { Check(false, "contract: a look gives a run, and its calls are never null"); return Nothing; }
                return run;
            }

            private static BattleOrder Order(string formation = "infantry", string target = null, string whom = null, BattleSpot at = null, Dictionary<string, double> settings = null) =>
                new BattleOrder { Formation = formation, Do = "rules", Rules = "probe", Target = target, Whom = whom, At = at, Settings = settings };
            private static BattleSpot Spot(double ahead, double beside) => new BattleSpot { Point = new[] { ahead, beside } };
            private static BattleSpot Spot(string where, string of, double by) => new BattleSpot { Where = where, Of = of, By = by };

            // ---------- the field ----------

            private static BattleFormation Block(string name, double ahead, double beside, double facingAhead, double facingBeside, double width, double depth, int men)
            {
                double l = Math.Sqrt(facingAhead * facingAhead + facingBeside * facingBeside);
                return new BattleFormation
                {
                    Name = name, Kind = name.Contains("horse archers") ? "horse archers" : name.Contains("cavalry") ? "cavalry" : name.Contains("archers") ? "archers" : "infantry", Shape = "line", Men = men,
                    At = new[] { ahead, beside }, Map = new[] { ahead, beside }, Facing = new[] { facingAhead / l, facingBeside / l }, Heading = new[] { facingAhead / l, facingBeside / l }, Width = width, Depth = depth, Speed = 0
                };
            }

            /// <summary>Its infantry of 780 at [12, -4] and its archers behind; my infantry 100 m before it, my archers 50 m further, my cavalry and horse archers far to the sides.</summary>
            private static BattleMoment Field(double t = 100, Action<BattleMoment> change = null)
            {
                BattleFormation infantry = Block("infantry", 12, -4, 1, 0, 90, 8, 780), archers = Block("archers", -40, 6, 1, 0, 60, 5, 240);
                infantry.Had = 905; infantry.Fallen = 100; infantry.Fled = 25; infantry.Running = 12; infantry.Morale = 71; infantry.Arrows = 0; infantry.Shields = 612; infantry.Spears = 200; infantry.Javelins = 40; infantry.Mounted = 0;
                infantry.Speed = 1.2; infantry.Shooting = true; infantry.Contact = new List<string>(); infantry.Order = "go to [40, 0]";
                archers.Had = 240; archers.Fallen = 0; archers.Fled = 0; archers.Contact = new List<string>();
                var m = new BattleMoment
                {
                    T = t, Own = new List<BattleFormation> { infantry, archers }, General = new BattleGeneral { Name = "Zaya", At = new[] { -60.0, 0 }, Map = new[] { -60.0, 0 } },
                    Theirs = new List<BattleFormation> { Block("their archers", 162, -4, -1, 0, 80, 6, 400), Block("their infantry", 112, -4, -1, 0, 90, 10, 1200), Block("their cavalry", 92, 300, -1, 0, 40, 12, 150), Block("their horse archers", 200, -300, -1, 0, 30, 9, 90) }
                };
                change?.Invoke(m);
                return m;
            }
            private static BattleFormation Of(BattleMoment m, string name) => m.Own.Concat(m.Theirs).First(f => f.Name == name);

            /// <summary>The same field, some seconds later.</summary>
            private static BattleMoment Later(BattleMoment m, double seconds) => new BattleMoment { T = m.T + seconds, ToCome = m.ToCome, Own = m.Own, Theirs = m.Theirs, General = m.General };

            /// <summary>The four corners of a block: its place is the middle of the front rank, and it reaches back from there.</summary>
            private static double[][] Corners(BattleFormation f)
            {
                double fa = f.Facing[0], fb = f.Facing[1], w = (f.Width ?? 0) / 2, d = f.Depth ?? 0;
                return new[] { (w, 0.0), (w, d), (-w, d), (-w, 0.0) }.Select(c => new[] { f.At[0] - fb * c.Item1 - fa * c.Item2, f.At[1] + fa * c.Item1 - fb * c.Item2 }).ToArray();
            }

            private static double Gap(double[][] a, double[][] b)
            {
                bool Inside(double[] p, double[][] q)
                {
                    int left = 0, right = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        double[] s = q[i], e = q[(i + 1) % 4];
                        double cross = (e[0] - s[0]) * (p[1] - s[1]) - (e[1] - s[1]) * (p[0] - s[0]);
                        if (cross > 1e-9) left++; else if (cross < -1e-9) right++;
                    }
                    return left == 0 || right == 0;
                }
                double ToEdge(double[] p, double[] s, double[] e)
                {
                    double x = e[0] - s[0], y = e[1] - s[1], l = x * x + y * y, t = l < 1e-12 ? 0 : Math.Max(0, Math.Min(1, ((p[0] - s[0]) * x + (p[1] - s[1]) * y) / l));
                    double u = p[0] - s[0] - t * x, v = p[1] - s[1] - t * y;
                    return Math.Sqrt(u * u + v * v);
                }
                bool Cross(double[] p, double[] q, double[] s, double[] e)
                {
                    double Side(double[] o, double[] a1, double[] b1) => (a1[0] - o[0]) * (b1[1] - o[1]) - (a1[1] - o[1]) * (b1[0] - o[0]);
                    return Side(p, q, s) * Side(p, q, e) < 0 && Side(s, e, p) * Side(s, e, q) < 0;
                }
                double least = double.MaxValue;
                for (int i = 0; i < 4; i++)
                    for (int j = 0; j < 4; j++)
                    {
                        if (Cross(a[i], a[(i + 1) % 4], b[j], b[(j + 1) % 4])) return 0;
                        least = Math.Min(least, Math.Min(ToEdge(a[i], b[j], b[(j + 1) % 4]), ToEdge(b[j], a[i], a[(i + 1) % 4])));
                    }
                bool area = Corners4(a) && Corners4(b);
                return area && (a.Any(p => Inside(p, b)) || b.Any(p => Inside(p, a))) ? 0 : least;
            }
            private static bool Corners4(double[][] c) => Math.Abs((c[1][0] - c[0][0]) * (c[3][1] - c[0][1]) - (c[1][1] - c[0][1]) * (c[3][0] - c[0][0])) > 1e-9;
            private static double Gap(BattleFormation a, BattleFormation b) => Gap(Corners(a), Corners(b));
            private static double Gap(double[] point, BattleFormation b) => Gap(new[] { point, point, point, point }, Corners(b));

            /// <summary>Where an order to go leads: the point itself, or beside a formation with that much free ground between the two blocks (battle-words.beside).</summary>
            private static double[] Goal(BattleSpot s, BattleMoment m, BattleFormation self)
            {
                if (s?.Point != null) return s.Point;
                BattleFormation of = s?.Of == null ? null : m.Own.Concat(m.Theirs).FirstOrDefault(f => Same(f.Name, s.Of));
                if (of?.At == null) return null;
                double fa = of.Facing[0], fb = of.Facing[1], side = ((of.Width ?? 0) + (self.Width ?? 0)) / 2 + s.By;
                switch (s.Where?.Trim().ToLowerInvariant())
                {
                    case "ahead of": return new[] { of.At[0] + fa * (s.By + (self.Depth ?? 0)), of.At[1] + fb * (s.By + (self.Depth ?? 0)) };
                    case "behind": return new[] { of.At[0] - fa * (s.By + (of.Depth ?? 0)), of.At[1] - fb * (s.By + (of.Depth ?? 0)) };
                    case "right of": return new[] { of.At[0] - fb * side, of.At[1] + fa * side };
                    case "left of": return new[] { of.At[0] + fb * side, of.At[1] - fa * side };
                    default: return null;
                }
            }

            // ---------- an expression looked at from outside ----------

            private static string Probe(string rules, string more = "", string order = null) =>
                "{'name':'probe'," + more + "'start':'a','steps':{'a':{" + (order == null ? "" : "'order':" + order + ",") + "'rules':[" + rules + (rules == "" ? "" : ",") + "{'if':'false','end':true}]}}}";

            /// <summary>What the rules call at the first two looks: the first reads none, but whether that is so is checked elsewhere (FirstLook).</summary>
            private static List<string> Called(string rules, BattleMoment m, BattleOrder o = null, string more = "", BattleGround g = null)
            {
                BattleRunner r = Begin(Probe(rules, more), m, o, g);
                List<string> first = Look(r, m).Calls;
                return first.Concat(Look(r, Later(m, 0.5)).Calls).ToList();
            }
            private static bool Holds(string e, BattleMoment m, BattleOrder o = null, string more = "", BattleGround g = null) => Called("{'if':'" + e + "','call':'yes'}", m, o, more, g).Count == 1;
            private static string Say(string e, BattleMoment m, BattleOrder o = null, string more = "", BattleGround g = null) => Called("{'if':'true','call':'{" + e + "}'}", m, o, more, g).FirstOrDefault() ?? "no call";
            private static void Is(string e, double value, BattleMoment m, string says, double within = 0.01, BattleOrder o = null, string more = "", BattleGround g = null) =>
                Check(Holds("(" + e + ") >= " + N(value - within) + " and (" + e + ") <= " + N(value + within), m, o, more, g), says + ": " + e + " is " + N(value) + " (" + Say(e, m, o, more, g) + ")");
            private static void IsNone(string e, BattleMoment m, string says, BattleOrder o = null, string more = "", BattleGround g = null) =>
                Check(Holds("(" + e + ") == none", m, o, more, g), says + ": " + e + " is none (" + Say(e, m, o, more, g) + ")");
            private static void IsTrue(string e, bool yes, BattleMoment m, string says, BattleOrder o = null, string more = "", BattleGround g = null) =>
                Check(Holds(e, m, o, more, g) == yes, says + ": " + e + (yes ? " holds" : " doesn't hold") + " (" + Say(e, m, o, more, g) + ")");
            /// <summary>The place an expression gives, seen in an order to go there.</summary>
            private static double[] PlaceOf(string e, BattleMoment m, BattleOrder o = null, string more = "", BattleGround g = null)
            {
                BattleOrder give = Look(Begin(Probe("", more, "{'do':'go','at':'=" + e + "'}"), m, o, g), m).Give;
                return Same(give?.Do, "go") ? Goal(give.At, m, m.Own[0]) : null;
            }

            /// <summary>These checks measure the ground between two blocks themselves: by hand first.</summary>
            private void Geometry()
            {
                BattleFormation a = Block("a", 0, 0, 1, 0, 40, 10, 100);
                bool right = Math.Abs(Gap(a, Block("b", 100, 0, -1, 0, 40, 8, 100)) - 100) < 1e-6 && Math.Abs(Gap(a, Block("b", 100, 0, 1, 0, 40, 8, 100)) - 92) < 1e-6 && Math.Abs(Gap(a, Block("b", 0, 60, 1, 0, 40, 10, 100)) - 20) < 1e-6
                             && Gap(a, Block("b", -5, 5, 0, 1, 10, 4, 100)) == 0 && Gap(a, Block("b", -5, 0, 0, 1, 2, 80, 100)) == 0 && Math.Abs(Gap(new[] { 30.0, 60.0 }, a) - 50) < 1e-6;
                Check(right, "contract: the ground between two blocks as these checks measure it agrees with six cases worked out by hand");
            }

            // ---------- definitions ----------

            private const string Post = "{'name':'guard post','does':'Stands at its place and strikes who comes near.','needs':['at'],"
                                        + "'settings':{'reach':{'value':40,'min':10,'max':200,'says':'m: how close an enemy may come'},'rest':{'value':5,'min':0,'max':60,'says':'seconds'}},"
                                        + "'init':{'size':'men'},'start':'stand','steps':{"
                                        + "'stand':{'order':{'do':'go','at':'=place'},'rules':[{'if':'seconds_there >= rest and nearest_distance <= reach','remember':{'foe':'nearest'},'go_on':'strike'},{'if':'men < size / 2','end':'only {men} left'}]},"
                                        + "'strike':{'order':{'do':'charge','target':'=foe'},'again':2,'rules':[{'if':'gone(foe)','call':'{foe} is gone','go_on':'stand'}]}}}";

            /// <summary>The definition above with one thing changed.</summary>
            private static string With(string from, string to)
            {
                int i = Post.IndexOf(from, StringComparison.Ordinal);
                if (i < 0 || Post.IndexOf(from, i + 1, StringComparison.Ordinal) >= 0) throw new ArgumentException("not once in the definition: " + from);
                return Post.Replace(from, to);
            }

            private void Definitions()
            {
                BattleWritten w = Read(Post, out List<string> faults);
                Check(w != null && faults.Count == 0, "contract: a definition that uses every part is read without a fault (" + Text(faults) + ")");
                if (w == null) return;
                Check(w.Name == "guard post" && Says(w.Does, "strikes") && w.Needs != null && w.Needs.SequenceEqual(new[] { "at" }), "contract: its name, what it does and what it needs are kept (" + w.Name + ", " + Text(w.Needs) + ")");
                BattleSetting s = null;
                Check(w.Settings != null && w.Settings.Count == 2 && w.Settings.TryGetValue("reach", out s) && s.Value == 40 && s.Min == 10 && s.Max == 200 && Says(s.Says, "how close"), "contract: a setting keeps its value, its limits and its words (" + (s == null ? "no reach" : N(s.Value) + ", " + N(s.Min) + " to " + N(s.Max)) + ")");

                w = Read("{'name':'x','start':'a','steps':{'a':{'rules':[{'if':'men < 10','end':true}]}}}", out faults);
                Check(w != null && faults.Count == 0, "contract: a definition may do without does, needs, settings, init and an order in its step (" + Text(faults) + ")");
                w = Read(With(",'says':'seconds'", ""), out faults);
                Check(w != null && faults.Count == 0, "contract: a setting may do without its words (" + Text(faults) + ")");
                w = Read(With("'=foe'", "'=target'"), out faults);
                Check(w != null && faults.Count == 0, "contract: target may be used without being needed (" + Text(faults) + ")");
                w = Read(With("'remember':{'foe':'nearest'}", "'remember':{'foe':'nearest','size':'men'}"), out faults);
                Check(w != null && faults.Count == 0, "contract: what init remembered may be remembered anew by a rule (" + Text(faults) + ")");
                w = Read(With("'min':10,'max':200", "'min':40,'max':40"), out faults);
                Check(w != null && faults.Count == 0, "contract: a value may lie exactly at both limits (" + Text(faults) + ")");
            }

            private void OurOrders()
            {
                string[] four = { "hold a place", "strike", "stay by", "shoot and keep away" };
                Check(BattleWritten.OurNames != null && BattleWritten.OurNames.OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(four.OrderBy(n => n, StringComparer.Ordinal)), "contract: the orders I write myself are the four (" + Text(BattleWritten.OurNames) + ")");
                foreach (var (name, needs, settings) in new (string, string[], (string, double)[])[]
                {
                    ("hold a place", new[] { "at" }, new[] { ("reach", 30.0), ("rest", 10), ("leash", 60), ("time", 45) }), ("strike", new[] { "target" }, new[] { ("beaten", 0.5), ("time", 60) }),
                    ("stay by", new[] { "at", "whom" }, new (string, double)[0]), ("shoot and keep away", new string[0], new[] { ("closest", 60.0), ("range", 100) })
                })
                {
                    BattleWritten w = BattleWritten.Ours(name);
                    Check(w != null && Same(w.Name, name) && !string.IsNullOrWhiteSpace(w.Does), "contract: \"" + name + "\" is there and says what it does (" + (w?.Does ?? "missing") + ")");
                    if (w == null) continue;
                    Check((w.Needs ?? new List<string>()).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(needs), "contract, " + name + ": it needs " + (needs.Length == 0 ? "nothing" : string.Join(" and ", needs)) + " (" + Text(w.Needs) + ")");
                    foreach (var (key, value) in settings)
                    {
                        BattleSetting s = null;
                        bool there = w.Settings != null && w.Settings.TryGetValue(key, out s);
                        Check(there && s.Value == value && s.Min <= value && value <= s.Max && s.Min < s.Max && !string.IsNullOrWhiteSpace(s.Says), "contract, " + name + ": " + key + " is " + N(value) + ", can be changed and says what it is (" + (there ? N(s.Value) + ", " + N(s.Min) + " to " + N(s.Max) + ", " + s.Says : "missing") + ")");
                    }
                }
                BattleSetting line = null;
                Check(BattleWritten.Ours("shoot and keep away")?.Settings?.TryGetValue("line", out line) == true && line.Value <= -300 && line.Max >= 0, "contract, shoot and keep away: line is far behind the field, and can be brought up to the army (" + (line == null ? "missing" : N(line.Value) + ", " + N(line.Min) + " to " + N(line.Max)) + ")");
                Check(BattleWritten.Ours(" Hold A Place ") != null, "contract: its names are found without regard to capitals and to spaces at the ends");
                Check(BattleWritten.Ours("stand on one's head") == null && BattleWritten.Ours("") == null && BattleWritten.Ours(null) == null, "contract: no other name gives an order of mine");
            }

            /// <summary>One thing wrong at a time: no order comes of it, and a fault names the thing or the step it is in.</summary>
            private static void Wrong(string what, string json, params string[] anyOf)
            {
                BattleWritten w = Read(json, out List<string> faults);
                Check(w == null && faults.Count > 0 && anyOf.Any(n => Tells(faults, n)), "contract, faults: " + what + " is a fault that names " + string.Join(" or ", anyOf) + " (" + (w == null ? "" : "read all the same; ") + Text(faults) + ")");
            }

            private void Faults()
            {
                Wrong("a missing name", With("'name':'guard post',", ""), "name");
                Wrong("an empty name", With("'guard post'", "''"), "name");
                Wrong("a name of spaces", With("'guard post'", "'   '"), "name");
                Wrong("a missing start", With("'start':'stand',", ""), "start");
                Wrong("a start that is no step", With("'start':'stand'", "'start':'stnad'"), "stnad");
                Wrong("no steps", "{'name':'guard post','start':'stand'}", "step");
                Wrong("an empty list of steps", "{'name':'guard post','start':'stand','steps':{}}", "step");
                Wrong("a rule without if", With("'if':'gone(foe)',", ""), "strike");
                Wrong("a rule with both go_on and end", With("'go_on':'stand'", "'go_on':'stand','end':true"), "strike");
                Wrong("a rule with nothing to do", With("{'if':'men < size / 2','end':'only {men} left'}", "{'if':'men < size / 2'}"), "stand");
                Wrong("a go_on to a step nobody defined", With("'go_on':'stand'", "'go_on':'home'"), "home");
                Wrong("a step that no rule leads to", With("'strike':{'order'", "'spare':{'rules':[{'if':'true','go_on':'stand'}]},'strike':{'order'"), "spare");
                Wrong("a step without a way on", With("'call':'{foe} is gone','go_on':'stand'", "'call':'{foe} is gone'"), "strike");
                Wrong("a step without any rule", With("'rules':[{'if':'gone(foe)','call':'{foe} is gone','go_on':'stand'}]", "'rules':[]"), "strike");
                Wrong("a step whose rules are missing", With(",'rules':[{'if':'gone(foe)','call':'{foe} is gone','go_on':'stand'}]", ""), "strike");
                foreach (var (from, to, name) in new[] { ("'does':", "'odes':", "odes"), ("'again':2", "'agian':2", "agian"), ("'gone(foe)',", "'gone(foe)','goon':'stand',", "goon"), ("'min':10", "'min':10,'maximum':3", "maximum"), ("'target':'=foe'", "'targt':'=foe'", "targt") })
                    Wrong("a field that doesn't exist (" + name + ")", With(from, to), name);
                Wrong("something else than at, target and whom in needs", With("'needs':['at']", "'needs':['at','horse']"), "horse");

                foreach (string e in new[] { "gone(foe", "gone(foe))", "men <", "men & 3", "men = 3", "", "   ", "and men", "men men", "2 +" })
                    Wrong("the expression \"" + e + "\"", With("'if':'gone(foe)'", "'if':'" + e + "'"), "strike");
                Wrong("a name nobody knows in a rule", With("'if':'gone(foe)'", "'if':'gone(foe) or courage < 3'"), "courage");
                Wrong("a name nobody knows in init", With("'size':'men'", "'size':'men + ghosts'"), "ghosts");
                Wrong("a name nobody knows in remember", With("{'foe':'nearest'}", "{'foe':'nearset'}"), "nearset");
                Wrong("a name nobody knows in an order", With("'=foe'", "'=enemy_king'"), "enemy_king");
                Wrong("a name nobody knows in the words of call", With("{foe} is gone", "{fow} is gone"), "fow");
                Wrong("a name nobody knows in the words of end", With("only {men} left", "only {mne} left"), "mne");
                Wrong("half an expression in the words of call", With("{foe} is gone", "{foe +} is gone"), "strike");
                Wrong("a function nobody knows", With("'if':'gone(foe)'", "'if':'vanished(foe)'"), "vanished");
                Wrong("a function nobody knows in the words of end", With("only {men} left", "only {count(men)} left"), "count");
                Wrong("a function's name without its brackets", With("'if':'gone(foe)'", "'if':'nearest_of == foe'"), "nearest_of");
                Wrong("a name used as a function", With("'if':'gone(foe)'", "'if':'morale(foe) < 10'"), "morale");
                foreach (string f in new[] { "men()", "men(foe, 2)", "speed()", "ahead(foe, 1)", "beside(foe, 1)", "kind()", "gone()", "distance(foe, nearest)", "coming()", "nearest_of()", "near(foe)", "near(foe, 1, 2)", "not_behind(place)", "min(1)", "max(1, 2, 3)", "abs()" })
                    Wrong(f + ", with the wrong number of values,", With("'if':'gone(foe)'", "'if':'" + f + " == none'"), f.Substring(0, f.IndexOf('(')));
            }

            private void FaultsInOrders()
            {
                const string whole = "{'do':'charge','target':'=foe'}";
                Wrong("then in a step's order", With(whole, "{'do':'charge','target':'=foe','then':{'do':'stop'}}"), "then");
                Wrong("formation in a step's order", With(whole, "{'formation':'archers','do':'charge','target':'=foe'}"), "formation");
                Wrong("rules as a step's order", With(whole, "{'do':'rules','order':'hold a place'}"), "rules");
                Wrong("something unknown to do", With(whole, "{'do':'dance'}"), "dance");
                Wrong("an order that doesn't say what to do", With(whole, "{'target':'=foe'}"), "strike");
                foreach (string what in new[] { "go", "follow", "storm", "hold side", "take back", "shoot from", "strike", "work", "leave" })
                    Wrong("\"" + what + "\" without what it needs", With(whole, "{'do':'" + what + "'}"), "strike");
                foreach (string order in new[] { "{'do':'stop'}", "{'do':'charge'}", "{'do':'advance'}", "{'do':'fall back'}", "{'do':'retreat'}", "{'do':'go','at':[10, -20]}", "{'do':'go','at':{'behind':'archers','by':20}}", "{'do':'go','at':'north hill'}", "{'do':'follow','whom':'general'}",
                                                 "{'do':'storm','side':'left'}", "{'do':'strike','thing':'outer gate'}", "{'do':'shoot from','at':'north post'}", "{'do':'stop','face':'enemy','width':60,'shape':'loose','shoot':true,'ride':'free','why':'to rest'}" })
                {
                    BattleWritten w = Read(With(whole, order), out List<string> faults);
                    Check(w != null && faults.Count == 0, "contract: a step may order " + order.Replace('\'', '"') + " (" + Text(faults) + ")");
                }
                foreach (string again in new[] { "0", "0.4", "600.5", "-1", "'often'", "true" }) Wrong("again: " + again, With("'again':2", "'again':" + again), "again");
                foreach (string again in new[] { "0.5", "600", "1.5" }) { BattleWritten w = Read(With("'again':2", "'again':" + again), out List<string> faults); Check(w != null && faults.Count == 0, "contract: again may be " + again + " (" + Text(faults) + ")"); }

                foreach (var (from, to, what) in new[]
                {
                    ("'value':40,", "", "without a value"), ("'min':10,", "", "without min"), (",'max':200", "", "without max"), ("'value':40", "'value':'much'", "whose value is no number"), ("'min':10", "'min':'little'", "whose min is no number"),
                    ("'min':10,'max':200", "'min':200,'max':10", "with min above max"), ("'value':40", "'value':9.9", "with its value just under min"), ("'value':40", "'value':200.1", "with its value just over max")
                }) Wrong("a setting " + what, With(from, to), "reach");
                Wrong("a setting that is only a number", With("{'value':40,'min':10,'max':200,'says':'m: how close an enemy may come'}", "40"), "reach");
            }

            /// <summary>A setting or something remembered can't have a name that already means something.</summary>
            private void Taken()
            {
                foreach (string name in new[] { "men", "place", "spot", "seconds_there", "in_contact", "horse_archers", "done" })
                {
                    Wrong("a setting called " + name, With("'rest':{'value':5", "'" + name + "':{'value':5").Replace(">= rest", ">= 5"), name);
                    Wrong("something remembered called " + name, With("{'foe':'nearest'}", "{'foe':'nearest','" + name + "':'men'}"), name);
                    Wrong("something in init called " + name, With("{'size':'men'}", "{'size':'men','" + name + "':'5'}"), name);
                }
                Wrong("something remembered under a setting's name", With("{'foe':'nearest'}", "{'foe':'nearest','reach':'60'}"), "reach");
                Wrong("something in init under a setting's name", With("{'size':'men'}", "{'size':'men','reach':'60'}"), "reach");
            }

            /// <summary>So many steps in a ring, and so many rules in them.</summary>
            private static string Ring(int steps, int rules, string name = "ring", string condition = "false")
            {
                var each = Enumerable.Range(1, steps).Select(i => new List<string> { "{'if':'" + condition + "','go_on':'s" + (i % steps + 1) + "'}" }).ToList();
                for (int i = steps; i < rules; i++) each[i % steps].Add("{'if':'men < " + i + "','call':'few'}");
                return "{'name':'" + name + "','start':'s1','steps':{" + string.Join(",", each.Select((r, i) => "'s" + (i + 1) + "':{'rules':[" + string.Join(",", r) + "]}")) + "}}";
            }

            private void Limits()
            {
                string Long(int length) { string e = "men < 10"; while (e.Length + 12 <= length) e += " or men < 10"; return e.Insert(3, new string(' ', length - e.Length)); }
                foreach (var (what, json, good, names) in new (string, string, bool, string[])[]
                {
                    ("12 steps", Ring(12, 12), true, null), ("13 steps", Ring(13, 13), false, new[] { "12", "13" }), ("40 rules over 12 steps", Ring(12, 40), true, null), ("41 rules over 12 steps", Ring(12, 41), false, new[] { "40", "41" }), ("40 rules in one step", Ring(1, 40), true, null), ("41 rules in one step", Ring(1, 41), false, new[] { "40", "41" }),
                    ("a name of 40 characters", Ring(1, 1, new string('n', 40)), true, null), ("a name of 41 characters", Ring(1, 1, new string('n', 41)), false, new[] { "name" }),
                    ("letters, digits, spaces and hyphens in a name", Ring(1, 1, "Hold-2 the hill"), true, null),
                    ("a stroke in a name", Ring(1, 1, "hold/hill"), false, new[] { "name" }), ("a point in a name", Ring(1, 1, "..hill"), false, new[] { "name" }), ("an underscore in a name", Ring(1, 1, "hold_hill"), false, new[] { "name" }), ("an exclamation mark in a name", Ring(1, 1, "hold!"), false, new[] { "name" }),
                    ("an expression of 400 characters", Ring(1, 1, "ring", Long(400)), true, null), ("an expression of 401 characters", Ring(1, 1, "ring", Long(401)), false, new[] { "400", "401", "s1" })
                })
                {
                    if (good) { BattleWritten w = Read(json, out List<string> faults); Check(w != null && faults.Count == 0, "contract, limits: " + what + " are allowed (" + Text(faults) + ")"); }
                    else Wrong(what, json, names);
                }
            }

            private void SeveralFaults()
            {
                string json = With("'if':'gone(foe)'", "'if':'gone(foe) or courage < 3'").Replace("'does':", "'odes':").Replace("'min':10,'max':200", "'min':200,'max':10").Replace("'go_on':'stand'", "'go_on':'home'").Replace("only {men} left", "only {mne} left").Replace("'do':'charge'", "'do':'dance'");
                BattleWritten w = Read(json, out List<string> faults);
                string[] all = { "courage", "odes", "reach", "home", "mne", "dance" };
                Check(w == null && all.All(n => Tells(faults, n)) && faults.Count >= all.Length, "contract: of six faults in one definition every one is named (missing: " + Text(all.Where(n => !Tells(faults, n))) + "; " + Text(faults) + ")");
                w = Read(With("'if':'gone(foe)'", "'if':'courage < 3 and luck(foe) and gone(foe, 1)'"), out faults);
                Check(w == null && new[] { "courage", "luck", "gone" }.All(n => Tells(faults, n)), "contract: of three faults in one expression every one is named (" + Text(faults) + ")");
            }

            private void NoDefinition()
            {
                foreach (string text in new[] { null, "", "   ", "hold the hill", "[]", "3", "null", "true", "{", "{}", "[{}]", "{'name':'x','start':'a','steps':{'a':3}}", "{'name':'x','start':'a','steps':[]}", "{'name':'x','start':'a','steps':{'a':{'rules':'men < 3'}}}", "{'name':'x','start':'a','steps':{'a':{'rules':[3]}}}",
                                                 "{'name':'x','start':'a','steps':{'a':{'order':'go','rules':[{'if':'true','end':true}]}}}", "{'name':'x','start':['a'],'steps':{'a':{'rules':[{'if':'true','end':true}]}}}", "{'name':7,'start':'a','settings':[],'steps':{'a':{'rules':[{'if':'true','end':true}]}}}",
                                                 "{'name':'x','start':'a','init':'men','steps':{'a':{'rules':[{'if':'true','end':true}]}}}", "{'name':'x','start':'a','steps':{'a':{'rules':[{'if':{},'end':true}]}}}", "{'name':'x','start':'a','steps':{'a':{'rules':[{'if':'true','remember':'men','end':true}]}}}" })
                {
                    BattleWritten w = Read(text, out List<string> faults);
                    Check(w == null && faults.Count > 0, "contract: " + (text == null ? "no text" : "\"" + text.Replace('\'', '"') + "\"") + " is no definition, and a fault says so (" + Text(faults) + ")");
                }
            }

            /// <summary>A definition with a few characters lost, doubled or changed: never an exception, either an order or faults, and an order that was read can be followed.</summary>
            private void Garbled()
            {
                var chance = new Random(7);
                int read = 0, refusedAll = 0, neither = 0, thrown = 0;
                string odd = "";
                for (int i = 0; i < 1500; i++)
                {
                    var s = new System.Text.StringBuilder(Post);
                    for (int k = chance.Next(1, 4); k > 0; k--)
                    {
                        int at = chance.Next(s.Length);
                        switch (chance.Next(4)) { case 0: s.Remove(at, 1); break; case 1: s.Insert(at, s[at]); break; case 2: s[at] = "{}[]',:()=0a -"[chance.Next(14)]; break; default: int n = Math.Min(chance.Next(1, 30), s.Length - at); s.Remove(at, n); break; }
                    }
                    BattleWritten w = null; List<string> faults = null;
                    try { w = BattleWritten.Read(s.ToString().Replace('\'', '"'), out faults); }
                    catch (Exception e) { thrown++; odd = e.GetType().Name + " from " + s; continue; }
                    faults = faults ?? new List<string>();
                    if ((w == null) != (faults.Count > 0)) { neither++; odd = s.ToString(); }
                    if (w == null) { refusedAll++; continue; }
                    read++;
                    BattleMoment m = Field();
                    BattleRunner r = Start(w, Order(at: Spot(0, 0)), m, out _);
                    for (int k = 0; k < 4; k++) Look(r, m = Later(m, 3), k > 0);
                }
                Check(neither == 0 && thrown == 0, "contract: of 1,500 damaged definitions each gives either an order or faults, and none throws (" + read + " read, " + refusedAll + " refused, " + neither + " with both or neither, " + thrown + " thrown" + (odd == "" ? "" : ", as in " + odd) + ")");
            }

            // ---------- names and expressions ----------

            private void NamesOfThis()
            {
                BattleMoment m = Field();
                foreach (var (name, value) in new[] { ("men", 780.0), ("had", 905), ("fallen", 100), ("fled", 25), ("running", 12), ("morale", 71), ("arrows", 0), ("shields", 612), ("spears", 200), ("javelins", 40), ("mounted", 0), ("width", 90), ("depth", 8), ("speed", 1.2), ("ahead", 12), ("beside", -4) })
                    Is(name, value, m, "contract, names");
                IsTrue("general_there", true, m, "contract, names");
                IsTrue("general_there", false, Field(100, x => x.General = null), "contract, names, the general fallen");
                IsTrue("in_contact", false, m, "contract, names, nobody in reach");
                IsTrue("in_contact", true, Field(100, x => x.Own[0].Contact = new List<string> { "their infantry" }), "contract, names, their infantry in reach");
                IsTrue("in_contact", false, Field(100, x => { x.Own[0].Contact = null; x.Own[1].Contact = new List<string> { "their cavalry" }; }), "contract, names, only its archers in reach of somebody");
                Is("enemies", 4, m, "contract, names");
                Is("battle_seconds", 100.5, m, "contract, names, half a second after the start at 100");
                Is("seconds", 0.5, m, "contract, names, half a second after the start");
                Is("seconds_in_step", 0.5, m, "contract, names, half a second after the start");
                IsNone("seconds_there", m, "contract, names, not yet arrived");
                IsTrue("done", false, m, "contract, names, not yet arrived");
                IsNone("target", m, "contract, names, an order without one");
                IsNone("whom", m, "contract, names, an order without one");
                IsTrue("target == nearest and whom == nearest", true, m, "contract, names", Order(target: "their infantry", whom: "their infantry"));
                Is("men(target)", 150, m, "contract, names, a target written in capitals", o: Order(target: " THEIR Cavalry "));
                Is("reach * 2", 80, m, "contract, names, a setting", more: "'settings':{'reach':{'value':40,'min':10,'max':200}},");
                Is("size - 80", 700, m, "contract, names, something remembered", more: "'init':{'size':'men'},");
                Is("from_place", 0, m, "contract, names, a place where it stood");
                Is("from_place", 50, m, "contract, names, [42, 36] from [12, -4]", o: Order(at: Spot(42, 36)));
                foreach (var (kind, name) in new[] { ("infantry", "their infantry"), ("archers", "their archers"), ("cavalry", "their cavalry"), ("horse_archers", "their horse archers") })
                {
                    IsTrue("kind(target) == " + kind, true, m, "contract, names, the kind of " + name, Order(target: name));
                    IsTrue("kind(target) == " + (kind == "archers" ? "horse_archers" : "archers"), false, m, "contract, names, the kind of " + name, Order(target: name));
                }
            }

            private void NamesUnknown()
            {
                var ways = new (string, Action<BattleFormation>)[]
                {
                    ("missing", f => { f.Had = f.Fallen = f.Fled = f.Running = f.Morale = f.Arrows = f.Shields = f.Spears = f.Javelins = f.Mounted = null; f.Width = f.Depth = f.Speed = null; }),
                    ("-1", f => { f.Had = f.Fallen = f.Fled = f.Running = f.Morale = f.Arrows = f.Shields = f.Spears = f.Javelins = f.Mounted = -1; f.Width = f.Depth = f.Speed = -1; f.Men = -1; })
                };
                foreach (var (how, lose) in ways)
                    foreach (string name in new[] { "had", "fallen", "fled", "running", "morale", "arrows", "shields", "spears", "javelins", "mounted", "width", "depth", "speed" }.Concat(how == "-1" ? new[] { "men" } : new string[0]))
                        IsNone(name, Field(100, x => lose(x.Own[0])), "battle-orders.same-field, a number that is " + how);
                BattleMoment one = Field(100, x => { x.Own[0].At = new[] { -1.0, -1.0 }; x.Theirs[1].Speed = 1; x.Theirs[1].Heading = new[] { 1.0, 0.0 }; });
                Is("ahead", -1, one, "contract, names, one metre behind the army's middle is a place, not an unknown number");
                Is("beside", -1, one, "contract, names, one metre to the left is a place, not an unknown number");
                Is("coming(nearest)", -1, one, "contract, functions, one metre a second away is a speed, not an unknown number");
                BattleMoment nowhere = Field(100, x => x.Own[0].At = null);
                foreach (string name in new[] { "ahead", "beside", "from_place", "nearest_distance", "distance(target)" }) IsNone(name, nowhere, "battle-orders.same-field, its own place unknown", Order(target: "their infantry", at: Spot(0, 0)));

                BattleMoment m = Field(100, x => x.Own[0].Morale = null);
                foreach (string e in new[] { "morale < 50", "morale <= 50", "morale > 50", "morale >= 50", "50 < morale", "50 > morale", "morale + 1 > 0", "morale", "morale * 0 == 0", "morale > 50 and men > 10", "min(morale, 3) < 5", "abs(morale) >= 0" })
                    IsTrue(e, false, m, "battle-orders.same-field, morale unknown");
                foreach (string e in new[] { "morale == none", "not (morale > 50)", "morale != 50", "morale > 50 or men > 10" }) IsTrue(e, true, m, "contract, the language, morale unknown");
                IsTrue("morale == none", false, Field(100, x => x.Own[0].Morale = 0), "contract, names, a morale of 0 is known");
            }

            private void NamesOfField()
            {
                BattleMoment empty = Field(100, x => x.Theirs.Clear()), none = Field(100, x => { x.Theirs = null; x.General = null; });
                foreach (var (what, m) in new[] { ("nobody of mine on the field", empty), ("no list of mine at all", none) })
                {
                    Is("enemies", 0, m, "contract, names, " + what);
                    foreach (string name in new[] { "nearest", "nearest_distance", "nearest_of(cavalry)", "near(nearest, 50)", "men(nearest)", "nearest_distance + 1" }) IsNone(name, m, "contract, names, " + what);
                    IsTrue("nearest_distance <= 50", false, m, "battle-orders.same-field, " + what);
                }
                Is("enemies", 3, Field(100, x => x.Theirs[2].Men = 0), "contract, names, one of four without men");
            }

            private void Arithmetic()
            {
                BattleMoment m = Field(100, x => x.Own[0].Morale = null);
                Is("2 + 3 * 4 - 6 / 4", 12.5, m, "contract, the language");
                Is("(2 + 3) * -4", -20, m, "contract, the language");
                IsNone("1 / 0", m, "contract, the language, a division by zero");
                IsNone("men / arrows", m, "contract, the language, a division by no arrows");
                IsTrue("men / arrows > 3 or men / arrows <= 3", false, m, "contract, the language, a division by no arrows");
                IsNone("morale + 1", m, "contract, the language, morale unknown");
                IsNone("-morale", m, "contract, the language, morale unknown");
                IsNone("abs(morale)", m, "contract, functions, morale unknown");
                IsNone("min(morale, 3)", m, "contract, functions, morale unknown");
                IsNone("max(3, morale)", m, "contract, functions, morale unknown");
                Is("min(men, 500)", 500, m, "contract, functions");
                Is("max(men, 500)", 780, m, "contract, functions");
                Is("abs(beside)", 4, m, "contract, functions");
                Is("abs(men)", 780, m, "contract, functions");
                IsTrue("true and not false", true, m, "contract, the language");
                IsTrue("men == 780 and fled != 24", true, m, "contract, the language");
            }

            private void Functions()
            {
                BattleMoment m = Field(100, x => { x.Theirs[1].Speed = 3; x.Theirs[3].Speed = 6; });
                BattleOrder inf = Order(target: "their infantry", whom: "archers");
                Is("men(target)", 1200, m, "contract, functions", o: inf);
                Is("men(whom)", 240, m, "contract, functions, one of its own", o: inf);
                Is("men(whom)", 780, m, "contract, functions, the formation itself", o: Order(whom: "infantry"));
                Is("speed(target)", 3, m, "contract, functions", o: inf);
                Is("ahead(target)", 112, m, "contract, functions", o: inf);
                Is("beside(target)", -4, m, "contract, functions", o: inf);
                Is("beside(whom)", 6, m, "contract, functions, one of its own", o: inf);
                Is("distance(target)", 100, m, "contract, functions, front to front", o: inf);
                Is("distance(whom)", 44, m, "contract, functions, its archers' front to its own back", o: inf);
                Is("distance(target)", 90, Field(100, x => x.Theirs[1].Facing = new[] { 1.0, 0.0 }), "contract, functions, my infantry turned away, so that its back is 10 m nearer", o: inf);
                Is("distance(target)", 20, Field(100, x => x.Theirs[1].At = new[] { 12.0, 106.0 }), "contract 7, blocks side by side: the ground between their ends", o: inf);
                BattleMoment slant = Field(100, x => { x.Theirs[1].At = new[] { 90.0, 90.0 }; x.Theirs[1].Facing = new[] { -Math.Sqrt(0.5), -Math.Sqrt(0.5) }; });
                Is("distance(target)", Gap(slant.Own[0], slant.Theirs[1]), slant, "contract 7, a block that stands aslant", 0.5, inf);
                Is("distance(target)", 0, Field(100, x => x.Theirs[1].At = new[] { 8.0, 10.0 }), "contract 7, two blocks in each other: never below 0", o: inf);
                Is("distance(target)", 0, Field(100, x => x.Theirs[1] = Block("their infantry", 8, 60, 0, 1, 4, 120, 1200)), "contract 7, a column straight through its line: never below 0", o: inf);
                foreach (double? unknown in new double?[] { null, -1 })
                {
                    Is("distance(target)", 100, Field(100, x => { x.Theirs[1].Facing = new[] { 1.0, 0.0 }; x.Theirs[1].Depth = unknown; }), "contract 7, a depth of " + (unknown == null ? "nothing" : "-1") + " counts as 0", o: inf);
                    Is("distance(target)", 65, Field(100, x => { x.Theirs[1].At = new[] { 12.0, 106.0 }; x.Theirs[1].Width = unknown; }), "contract 7, a width of " + (unknown == null ? "nothing" : "-1") + " counts as 0", o: inf);
                }

                BattleMoment March(double a, double b, double? speed) => Field(100, x => { x.Theirs[1].Speed = speed; x.Theirs[1].Heading = new[] { a, b }; });
                Is("coming(target)", 3, March(-1, 0, 3), "contract, functions, straight at it, its own march not counted", o: inf);
                Is("coming(target)", -3, March(1, 0, 3), "contract, functions, straight away from it", o: inf);
                Is("coming(target)", 0, March(-1, 0, 0), "contract, functions, standing", o: inf);
                Is("coming(target)", 0, March(0, 1, 3), "contract, functions, across its front", 0.15, inf);
                Is("coming(target)", 3 * Math.Sqrt(0.5), March(-Math.Sqrt(0.5), Math.Sqrt(0.5), 3), "contract, functions, half towards it and half across", 0.15, inf);
                IsNone("coming(target)", March(-1, 0, null), "contract, functions, its speed unknown", inf);
                IsNone("coming(target)", March(-1, 0, -1), "contract, functions, its speed -1", inf);
                foreach (string f in new[] { "men", "speed", "ahead", "beside", "kind", "distance", "coming" }) IsNone(f + "(5)", m, "contract, functions, a number where a formation belongs");
            }

            private void Nearest()
            {
                BattleMoment m = Field();
                BattleOrder inf = Order(target: "their infantry"), arch = Order(target: "their archers"), cav = Order(target: "their cavalry");
                IsTrue("nearest == target", true, m, "contract, names, my infantry before my archers", inf);
                Is("nearest_distance", 100, m, "contract, names");
                BattleMoment wide = Field(100, x => { x.Theirs[1].At = new[] { 77.0, -4.0 }; x.Theirs[1].Width = 10; x.Theirs[2].At = new[] { 62.0, 130.0 }; x.Theirs[2].Width = 250; });
                IsTrue("nearest == target", true, wide, "contract, names: nearest is by the ground between the blocks, a wide line whose middle is further off", cav);
                Is("nearest_distance", 50, wide, "contract, names: nearest is by the ground between the blocks");
                BattleMoment ghost = Field(100, x => { x.Theirs[1].Men = 0; x.Theirs[2].At = null; });
                IsTrue("nearest == target", true, ghost, "contract, names: a formation without men is not the nearest, nor one whose place is unknown", arch);
                Is("nearest_distance", 150, ghost, "contract, names: a formation without men is not the nearest");
                IsTrue("nearest == target", true, Field(100, x => x.Theirs[1].Men = -1), "contract, names: a formation whose number is unknown can be the nearest", inf);
                IsTrue("nearest_of(cavalry) == target", true, m, "contract, functions", cav);
                IsTrue("nearest_of(horse_archers) == target", true, m, "contract, functions", Order(target: "their horse archers"));
                IsTrue("nearest_of(archers) == target", true, Field(100, x => x.Theirs[3].At = new[] { 40.0, -4.0 }), "contract, functions: horse archers are no archers", arch);
                IsNone("nearest_of(cavalry)", Field(100, x => x.Theirs.RemoveAt(2)), "contract, functions, no cavalry of mine");
                IsNone("nearest_of(cavalry)", Field(100, x => x.Theirs[2].Men = 0), "contract, functions, cavalry of mine without men");
                IsTrue("nearest_of(cavalry) == target", true, Field(100, x => x.Theirs.Insert(0, Block("their cavalry 2", 90, 330, -1, 0, 40, 12, 60))), "contract, functions, the nearer of two", cav);
            }

            private void GoneOnes()
            {
                foreach (var (what, m) in new[] { ("missing from the list", Field(100, x => x.Theirs.RemoveAt(1))), ("there without men", Field(100, x => x.Theirs[1].Men = 0)) })
                {
                    BattleOrder o = Order(target: "their infantry");
                    foreach (string e in new[] { "men(target)", "speed(target)", "ahead(target)", "beside(target)", "kind(target)", "distance(target)", "coming(target)", "near(target, 50)", "men(target) + 1" }) IsNone(e, m, "battle-words.gone, " + what, o);
                    IsTrue("gone(target)", true, m, "battle-words.gone, " + what, o);
                    IsTrue("men(target) <= 5 or distance(target) <= 500", false, m, "battle-orders.same-field, a formation " + what, o);
                }
                IsTrue("gone(target)", false, Field(), "battle-words.gone, a formation with men", Order(target: "their infantry"));
                IsTrue("gone(target)", false, Field(100, x => x.Theirs[1].Men = -1), "battle-words.gone, a formation whose number is unknown", Order(target: "their infantry"));
                IsTrue("gone(whom)", false, Field(), "battle-words.gone, one of its own", Order(whom: "archers"));
                IsTrue("gone(whom)", true, Field(100, x => x.Own.RemoveAt(1)), "battle-words.gone, one of its own", Order(whom: "archers"));
                IsTrue("gone(none)", true, Field(), "contract 6");
                IsTrue("gone(target)", true, Field(), "contract 6, an order without a target");
            }

            private void BeforeTheFight()
            {
                BattleMoment m = Field(0, x => { foreach (BattleFormation f in x.Theirs) { f.At = f.Map = f.Facing = f.Heading = null; f.Width = f.Depth = f.Speed = null; f.Shape = null; } });
                BattleOrder o = Order(target: "their infantry");
                foreach (string e in new[] { "nearest", "nearest_distance", "distance(target)", "ahead(target)", "speed(target)", "coming(target)", "near(target, 40)", "nearest_of(cavalry)" }) IsNone(e, m, "contract, before the fight, their places unknown", o);
                Is("men(target)", 1200, m, "contract, before the fight", o: o);
                Is("enemies", 4, m, "contract, before the fight");
                IsTrue("gone(target)", false, m, "contract, before the fight", o);
                IsTrue("kind(target) == infantry", true, m, "contract, before the fight", o);
            }

            /// <summary>Values where they don't belong, and formations of which next to nothing is known: none, and never an exception.</summary>
            private void OddValues()
            {
                BattleMoment m = Field();
                BattleOrder o = Order(target: "their infantry");
                foreach (string e in new[] { "near(target, target)", "near(5, 5)", "near(place, 5)", "not_behind(5, 5)", "not_behind(place, target)", "not_behind(none, 5)", "distance(place)", "men(men)", "kind(none)", "nearest_of(5)", "nearest_of(none)", "nearest_of(place)", "abs(target)", "min(target, 3)", "max(place, 3)", "place + 1", "target * 2", "-target", "near(target, 1 / 0)" })
                    IsNone(e, m, "contract, Look throws nothing, a value where it doesn't belong", o);
                foreach (string e in new[] { "target > 3", "place <= 5", "none < none", "target == 3", "gone(target) and place > 0" }) IsTrue(e, false, m, "contract, Look throws nothing, a value where it doesn't belong", o);
                foreach (var (what, bare) in new (string, Action<BattleFormation>)[] { ("no facing", f => f.Facing = null), ("no heading", f => f.Heading = null), ("no name", f => f.Name = null), ("no kind", f => f.Kind = null), ("nothing but a name", f => { f.At = f.Map = f.Facing = f.Heading = null; f.Width = f.Depth = f.Speed = null; f.Kind = null; }) })
                    foreach (bool own in new[] { false, true })
                    {
                        if (own && what == "no name") continue;
                        BattleMoment odd = Field(100, x => { if (own) bare(x.Own[0]); else x.Theirs.ForEach(f => bare(f)); });
                        List<string> said = Called("{'if':'true','call':'{nearest} {nearest_distance} {nearest_of(cavalry)} {distance(target)} {coming(target)} {near(target, 50)} {kind(target)} {from_place} {ahead} {place} {spot} here'}", odd, o);
                        Check(said.Count == 1 && Says(said[0], "here"), "contract, Look throws nothing: " + (own ? "its own formation" : "mine") + " with " + what + " (" + Text(said) + ")");
                    }
            }

            private void Places()
            {
                BattleMoment m = Field();
                BattleOrder o = Order(target: "their infantry");
                double[] p = PlaceOf("near(target, 50)", m, o);
                Check(At(p, 62, -4), "contract, near: 50 m from the front of their infantry at 112, on this side (" + Point(p) + ")");
                p = PlaceOf("near(target, 150)", m, o);
                Check(At(p, -38, -4), "contract, near: also further off than it stands now, so that it can draw back (" + Point(p) + ")");
                p = PlaceOf("near(target, 50)", Field(100, x => x.Theirs[1].Facing = new[] { 1.0, 0.0 }), o);
                Check(At(p, 52, -4), "contract, near: from the block, which begins 10 m nearer when they are turned away (" + Point(p) + ")");
                p = PlaceOf("near(target, 50)", Field(100, x => x.Theirs[1].At = new[] { -88.0, -4.0 }), o);
                Check(At(p, -28, -4), "contract, near: 50 m from the back of their infantry when they stand behind it, on its side of them (" + Point(p) + ")");
                foreach (var (a, b, fa, fb) in new[] { (112.0, 90.0, -1.0, 0.0), (80.0, 100.0, -1.0, -1.0), (20.0, 170.0, 0.0, -1.0), (-60.0, -140.0, 1.0, 0.3) })
                    foreach (double off in new[] { 40.0, 100 })
                    {
                        BattleMoment s = Field(100, x => x.Theirs[1] = Block("their infantry", a, b, fa, fb, 60, 10, 1200));
                        BattleFormation them = s.Theirs[1], me = s.Own[0];
                        p = PlaceOf("near(target, " + N(off) + ")", s, o);
                        double[][] c = Corners(them);
                        double gap = p == null ? -1 : Gap(p, them), ma = c.Average(q => q[0]), mb = c.Average(q => q[1]);
                        double Angle(double x, double y) => p == null ? 180 : Math.Abs(Math.Atan2((p[0] - x) * (me.At[1] - y) - (p[1] - y) * (me.At[0] - x), (p[0] - x) * (me.At[0] - x) + (p[1] - y) * (me.At[1] - y))) * 180 / Math.PI;
                        double angle = Math.Min(Angle(ma, mb), Angle(them.At[0], them.At[1]));
                        Check(Math.Abs(gap - off) < 1 && angle < 8, "contract, near: " + N(off) + " m from a block at [" + N(a) + ", " + N(b) + "] that faces [" + N(fa) + ", " + N(fb) + "], on the line to this formation (" + Point(p) + ", " + N(gap) + " m from it, " + N(angle) + " degrees off the line)");
                    }
                foreach (var (line, want) in new[] { (-20.0, 12.0), (12, 12), (12.5, 12.5), (40, 40) })
                {
                    p = PlaceOf("not_behind(place, " + N(line) + ")", m);
                    Check(At(p, want, -4, 0.01), "contract, not_behind: a place at 12 ahead with the line at " + N(line) + " (" + Point(p) + ")");
                }
                p = PlaceOf("not_behind(near(target, 150), -10)", m, o);
                Check(At(p, -10, -4), "contract, not_behind: around another function (" + Point(p) + ")");
                p = PlaceOf("goal", m, o, "'init':{'goal':'near(target, 30)'},");
                Check(At(p, 82, -4), "contract: a place can be remembered (" + Point(p) + ")");
            }

            private void Words()
            {
                BattleMoment m = Field();
                string s = Called("{'if':'true','call':'{men} men of {had}; {nearest} is {nearest_distance} m off, twice that is {nearest_distance * 2}'}", m).FirstOrDefault();
                Check(Number(s, 780) && Number(s, 905) && Number(s, 100) && Number(s, 200) && Says(s, "their infantry") && s.IndexOf('{') < 0 && s.IndexOf('}') < 0, "contract: expressions in the words of a call are filled in (" + s + ")");
                s = Called("{'if':'true','call':'no gaps here'}", m).FirstOrDefault();
                Check(s == "no gaps here", "contract: words without an expression are said as they stand (" + s + ")");
                s = Say("place", m);
                Check(Number(s, 12) && (Number(s, -4) || Number(s, 4)) && !Says(s, "System."), "contract: a place in the words is readable (" + s + ")");
                s = Say("morale", Field(100, x => x.Own[0].Morale = null));
                Check(!string.IsNullOrWhiteSpace(s) && s.IndexOf('{') < 0 && !Number(s, 0) && !Number(s, -1), "contract: something unknown in the words is neither 0 nor -1 (" + s + ")");
            }

            // ---------- a look ----------

            private void FirstLook()
            {
                const string json = "{'name':'x','start':'one','steps':{'one':{'order':{'do':'go','at':[1, 0]},'rules':[{'if':'true','call':'read','go_on':'two'}]},'two':{'order':{'do':'go','at':[2, 0]},'rules':[{'if':'true','call':'read','go_on':'three'}]},'three':{'order':{'do':'go','at':[3, 0]},'rules':[{'if':'false','end':true}]}}}";
                BattleMoment m = Field();
                BattleRunner r = Begin(json, m);
                BattleRun a = Look(r, m);
                string step = r?.Step;
                Check(a.Give != null && Same(a.Give.Do, "go") && At(a.Give.At?.Point, 1, 0) && a.Ended == null && step == "one", "contract 1: the first look gives the first step's order (" + Told(a.Give) + ", step " + step + ")");
                Check(a.Calls.Count == 0, "contract 1: the first look reads no rules (" + Text(a.Calls) + ")");
                Check(a.Give != null && Same(a.Give.Formation, "infantry") && a.Give.Then == null && a.Give.Rules == null, "contract: what is given is a game order for the order's own formation, with nothing after it (" + a.Give?.Formation + ")");
                BattleRun b = Look(r, Later(m, 0.5));
                step = r?.Step;
                Check(At(b.Give?.At?.Point, 2, 0) && step == "two" && b.Calls.Count == 1, "contract 1: a rule that goes on gives the next step's order in the same look, and that step's rules wait (" + Told(b.Give) + ", step " + step + ", " + b.Calls.Count + " calls)");
                BattleRun c = Look(r, Later(m, 1));
                step = r?.Step;
                Check(At(c.Give?.At?.Point, 3, 0) && step == "three" && c.Calls.Count == 1, "contract 1: at most one step in a look (" + Told(c.Give) + ", step " + step + ")");
                BattleRun d = Look(r, Later(m, 1.5));
                Check(d.Give == null && d.Ended == null && d.Calls.Count == 0, "battle-orders.same-again: with no rule come true a look gives nothing, ends nothing and calls nobody (" + Told(d.Give) + ")");
            }

            private void FirstRuleWins()
            {
                BattleMoment m = Field();
                BattleRun Second(string rules)
                {
                    BattleRunner r = Begin("{'name':'x','start':'a','steps':{'a':{'rules':[" + rules + "]},'b':{'order':{'do':'go','at':[2, 0]},'rules':[{'if':'true','go_on':'a'}]},'c':{'order':{'do':'go','at':[3, 0]},'rules':[{'if':'true','go_on':'a'}]}}}", m);
                    Look(r, m);
                    return Look(r, Later(m, 0.5));
                }
                BattleRun x = Second("{'if':'men < 0','go_on':'b'},{'if':'true','go_on':'c'},{'if':'true','go_on':'b'},{'if':'true','end':true}");
                Check(At(x.Give?.At?.Point, 3, 0) && x.Ended == null, "battle-orders.read: of several rules that go on, the first true one from the top counts (" + Told(x.Give) + ")");
                x = Second("{'if':'true','end':'enough'},{'if':'true','go_on':'b'},{'if':'true','go_on':'c'}");
                Check(x.Ended != null && x.Give == null, "battle-orders.read: an end above a go_on counts before it (" + (x.Ended ?? "goes on") + ", " + Told(x.Give) + ")");
                x = Second("{'if':'true','go_on':'b'},{'if':'true','end':'enough'},{'if':'true','go_on':'c'}");
                Check(x.Ended == null && At(x.Give?.At?.Point, 2, 0), "battle-orders.read: an end below a go_on doesn't count (" + (x.Ended ?? "goes on") + ")");
                x = Second("{'if':'true','call':'first'},{'if':'false','call':'never'},{'if':'men > 5','call':'second'},{'if':'true','call':'third','go_on':'b'},{'if':'true','call':'below'},{'if':'true','go_on':'c'}");
                Check(x.Calls.SequenceEqual(new[] { "first", "second", "third" }) && At(x.Give?.At?.Point, 2, 0), "battle-orders.calls-once: the rules that call are read on, in their order, up to the one that goes on; those below it wait (" + Text(x.Calls) + ")");
                x = Second("{'if':'true','remember':{'k':'5'}},{'if':'k == 5','end':'reached'},{'if':'true','go_on':'b'},{'if':'true','go_on':'c'}");
                Check(x.Ended != null, "battle-orders.calls-once: the rules after one that only remembers are still read (" + (x.Ended ?? "goes on") + ")");
            }

            private void CallsOnce()
            {
                BattleMoment m = Field();
                BattleRunner r = Begin(Probe("{'if':'morale < 50','call':'shaken'},{'if':'men < 700','call':'thinned to {men}'}"), m);
                var said = new List<string>();
                int[] morale = { 71, 40, 40, 30, 71, 71, 45, 45 }, men = { 780, 780, 690, 680, 670, 660, 650, 640 };
                for (int i = 0; i < morale.Length; i++)
                {
                    int at = i;
                    BattleRun run = Look(r, Field(100 + i * 0.5, x => { x.Own[0].Morale = morale[at]; x.Own[0].Men = men[at]; }));
                    said.AddRange(run.Calls.Select(c => i + " " + c));
                }
                Check(said.Count(c => Says(c, "shaken")) == 2 && said.Contains("1 shaken") && said.Contains("6 shaken"), "battle-orders.calls-once: a call is made once when its rule comes true, not while it stays true, and again when it comes true again (" + Text(said) + ")");
                Check(said.Count(c => Says(c, "thinned")) == 1 && said.Contains("2 thinned to 690"), "battle-orders.calls-once: each rule by itself, with the numbers of the look at which it came true (" + Text(said) + ")");

                r = Begin(Probe("{'if':'morale < 50','remember':{'then':'men'}},{'if':'then != none and morale > 60','call':'{then}'}"), m);
                said.Clear();
                for (int i = 0; i < morale.Length + 1; i++)
                {
                    int at = Math.Min(i, 7), mor = i == 8 ? 80 : morale[at];
                    said.AddRange(Look(r, Field(100 + i * 0.5, x => { x.Own[0].Morale = mor; x.Own[0].Men = men[at]; })).Calls);
                }
                Check(said.SequenceEqual(new[] { "780", "650" }), "battle-orders.calls-once: a rule that only remembers does so once each time it comes true (" + Text(said) + "; 780 and 650 expected)");

                r = Begin(Probe("{'if':'morale < 50','call':'shaken'}"), m);
                Look(r, m);
                int calls = 0;
                foreach (int? mor in new int?[] { 40, null, 40 }) { int? now = mor; m = Later(m, 0.5); calls += Look(r, Field(m.T, x => x.Own[0].Morale = now)).Calls.Count; }
                Check(calls == 2, "battle-orders.calls-once: a fact that isn't known for a look makes the rule untrue, and it comes true again after it (" + calls + " calls)");
            }

            private void AFreshStep()
            {
                BattleMoment m = Field();
                BattleRunner r = Begin("{'name':'x','start':'a','steps':{'a':{'order':{'do':'go','at':[1, 0]},'rules':[{'if':'men > 5','call':'here'},{'if':'seconds_in_step >= 2','go_on':'b'}]},'b':{'order':{'do':'go','at':[2, 0]},'rules':[{'if':'seconds_in_step >= 1','go_on':'a'}]}}}", m);
                var said = new List<double>(); var gives = new List<string>();
                for (double t = 0; t <= 6.01; t += 0.5)
                {
                    BattleRun run = Look(r, Later(m, t));
                    if (run.Calls.Count > 0) said.Add(t);
                    if (run.Give != null) gives.Add(N(t) + " " + Point(run.Give.At?.Point));
                }
                Check(said.SequenceEqual(new[] { 0.5, 3.5 }), "contract 2: a step entered again starts afresh, so its rule calls again though it was true all along (" + Text(said.Select(N)) + "; 0.5 and 3.5 expected)");
                Check(gives.SequenceEqual(new[] { "0 [1, 0]", "2 [2, 0]", "3 [1, 0]", "5 [2, 0]", "6 [1, 0]" }), "contract, names: seconds_in_step runs from the beginning of each step (" + Text(gives) + ")");

                r = Begin("{'name':'x','start':'a','steps':{'a':{'order':{'do':'go','at':'=near(nearest, 50)'},'rules':[{'if':'true','call':'here'},{'if':'seconds_in_step >= 2','go_on':'a'},{'if':'false','end':true}]}}}", m);
                said.Clear(); gives.Clear();
                for (double t = 0; t <= 5.01; t += 0.5)
                {
                    double way = t;
                    BattleRun run = Look(r, Field(100 + t, x => x.Theirs[1].At[0] = 112 - way));
                    if (run.Calls.Count > 0) said.Add(t);
                    if (run.Give != null) gives.Add(N(t) + " " + Point(run.Give.At?.Point));
                }
                Check(gives.SequenceEqual(new[] { "0 [62, -4]", "2 [60, -4]", "4 [58, -4]" }) && said.SequenceEqual(new[] { 0.5, 2.5, 4.5 }), "contract 1: going on to its own step begins it anew, with its time, its order and its calls (orders " + Text(gives) + "; calls at " + Text(said.Select(N)) + ")");
                double? all = null;
                r = Begin("{'name':'x','start':'a','steps':{'a':{'rules':[{'if':'seconds >= 3','call':'{seconds}'},{'if':'seconds_in_step >= 1','go_on':'b'}]},'b':{'rules':[{'if':'seconds >= 3','call':'{seconds}'},{'if':'true','go_on':'a'}]}}}", m);
                for (double t = 0; t <= 4 && all == null; t += 0.5) if (Look(r, Later(m, t)).Calls.Count > 0) all = t;
                Check(all == 3, "contract, names: seconds runs from the order's start through all steps (" + (all == null ? "never" : N(all.Value)) + ", 3 expected)");
            }

            private void Memory()
            {
                BattleMoment m = Field();
                string s = Called("{'if':'true','call':'{size} {half} {quarter}'}", m, null, "'init':{'size':'men','half':'size / 2','quarter':'half / 2'},").FirstOrDefault();
                Check(Number(s, 780) && Number(s, 390) && Number(s, 195), "contract 2: init is worked out in the order written, each seeing those before it (" + s + ")");
                s = Called("{'if':'true','remember':{'a':'b + 1','b':'a * 10'},'call':'{a} {b}'}", m, null, "'init':{'a':'1','b':'2'},").FirstOrDefault();
                Check(Number(s, 3) && Number(s, 30), "contract 2: remember is worked out in the order written, before the words are filled in (" + s + "; 3 and 30 expected)");
                List<string> said = Called("{'if':'true','remember':{'foe':'nearest'}},{'if':'men(foe) == 1200','call':'{foe}'}", m);
                Check(said.Count == 1 && Says(said[0], "their infantry"), "contract 2: a rule further down sees what was remembered in the same look (" + Text(said) + ")");
                BattleRunner r = Begin(Probe("{'if':'true','call':'{size} at first'},{'if':'men < size','end':'{men} of {size}'}", "'init':{'size':'men'},"), m);
                Look(r, m); Look(r, Later(m, 0.5));
                BattleRun run = Look(r, Field(101, x => x.Own[0].Men = 700));
                Check(Number(run.Ended, 700) && Number(run.Ended, 780), "contract: init is worked out once, when the order starts (" + (run.Ended ?? "goes on") + ")");
                said = Called("{'if':'foe == none','call':'nobody yet'},{'if':'false','remember':{'foe':'nearest'}}", m);
                Check(said.Count == 1, "contract: something that is only remembered later is none until then (" + Text(said) + ")");
            }

            private static string Dump(BattleMoment m)
            {
                string F(BattleFormation f) => string.Join("|", new object[] { f.Name, f.Kind, f.Shape, f.Order, f.Captain, f.Slot, f.Men, f.Had, f.Fallen, f.Fled, f.Morale, f.Running, f.Arrows, f.Shields, f.Spears, f.Javelins, f.Mounted, Point(f.At), Point(f.Map), Point(f.Facing), Point(f.Heading), f.Width, f.Depth, f.Speed, f.Shooting, Text(f.Contact) });
                return m.T + "/" + m.ToCome + "/" + Point(m.General?.At) + "/" + string.Join(";", m.Own.Concat(m.Theirs).Select(F));
            }

            private void SameField()
            {
                BattleMoment m = Field();
                string before = Dump(m);
                BattleWritten w = Good(Post);
                BattleOrder first = Order(at: Spot(20, 0), settings: new Dictionary<string, double> { ["reach"] = 200 }), second = Order("archers", at: Spot(-60, 0));
                BattleRunner a = Start(w, first, m, out _), b = Start(w, second, m, out _);
                BattleRun a1 = Look(a, m), b1 = Look(b, m);
                Check(At(a1.Give?.At?.Point, 20, 0) && Same(a1.Give.Formation, "infantry") && At(b1.Give?.At?.Point, -60, 0) && Same(b1.Give.Formation, "archers"), "battle-orders.same-field: two formations follow the same written order side by side, each its own (" + Told(a1.Give) + "; " + Told(b1.Give) + ")");
                BattleRun a2 = null, b2 = null;
                for (int i = 1; i <= 14; i++) { a2 = Look(a, Later(m, i * 0.5), true); b2 = Look(b, Later(m, i * 0.5), true); if (a2.Give != null) break; }
                Check(Same(a2.Give?.Do, "charge") && b2.Give == null, "battle-orders.same-field: a setting or something remembered of the one isn't the other's (" + Told(a2.Give) + "; " + Told(b2.Give) + ")");
                Check(Dump(m) == before, "battle-orders.same-field: looks change nothing in the picture of the field that the others read too");
                Check(first.At.Point[0] == 20 && first.Settings["reach"] == 200 && first.Do == "rules" && first.Target == null, "contract: the agent's own order stays as it was");

                BattleRunner r = Begin(Probe("{'if':'men > 5','call':'here'}", "", "{'do':'go','at':'=near(nearest, 50)'}").Replace("'rules'", "'again':0.5,'rules'"), m);
                Look(r, m);
                BattleMoment n = Field(100.5, x => x.Theirs[1].At[0] = 100);
                BattleRun one = Look(r, n), two = Look(r, n);
                Check(one.Calls.Count == 1 && one.Give != null && two.Calls.Count == 0 && two.Give == null, "battle-talk.battle-clock: while the battle stands still a second look at the same moment does nothing anew (" + two.Calls.Count + " calls, " + Told(two.Give) + ")");
            }

            // ---------- when things are worked out ----------

            private void WhenWorkedOut()
            {
                BattleMoment m = Field();
                BattleRunner r = Begin("{'name':'x','start':'a','steps':{'a':{'order':{'do':'go','at':'=near(nearest, 50)'},'rules':[{'if':'seconds >= 3','go_on':'b'}]},'b':{'order':{'do':'charge','target':'=nearest'},'rules':[{'if':'seconds >= 60','go_on':'a'}]}}}", m);
                var gives = new List<string>();
                for (double t = 0; t <= 6.01; t += 0.5)
                {
                    double way = t;
                    BattleRun run = Look(r, Field(100 + t, x => { x.Theirs[1].At[0] = 112 - way; if (way > 2) x.Theirs[2].At = new[] { 40.0, -4.0 }; }));
                    if (run.Give != null) gives.Add(N(t) + " " + Told(run.Give));
                }
                Check(gives.Count == 2 && gives[0] == "0 go to [62, -4]" && Says(gives[1], "3 charge", "their cavalry"), "contract: an expression in an order is worked out when its step begins, and not again (" + Text(gives) + ")");
            }

            private void Again()
            {
                BattleMoment Moved(double t, double way) => Field(100 + t, x => x.Theirs[1].At[0] = 112 - way);
                string json = Probe("", "", "{'do':'go','at':'=near(nearest, 50)'}").Replace("'rules'", "'again':2,'rules'");
                BattleRunner r = Begin(json, Field());
                var gives = new List<string>();
                for (double t = 0; t <= 7.01; t += 0.5) { BattleRun run = Look(r, Moved(t, t)); if (run.Give != null) gives.Add(N(t) + " " + Point(run.Give.At?.Point)); }
                Check(gives.SequenceEqual(new[] { "0 [62, -4]", "2 [60, -4]", "4 [58, -4]", "6 [56, -4]" }), "contract, again: worked out anew every 2 seconds, exactly at the time and not before (" + Text(gives) + ")");

                r = Begin(json, Field());
                Look(r, Moved(0, 0));
                BattleRun early = Look(r, Moved(1.9, 5)), due = Look(r, Moved(2.1, 6)), after = Look(r, Moved(3.6, 9)), next = Look(r, Moved(4.2, 10));
                Check(early.Give == null && At(due.Give?.At?.Point, 56, -4) && after.Give == null && At(next.Give?.At?.Point, 52, -4), "contract, again: looks at odd times work it out at the first one after it is due (1.9: " + Told(early.Give) + "; 2.1: " + Told(due.Give) + "; 3.6: " + Told(after.Give) + "; 4.2: " + Told(next.Give) + ")");

                r = Begin(json, Field());
                int given = 0;
                for (double t = 0; t <= 12; t += 0.5) if (Look(r, Moved(t, 0)).Give != null) given++;
                Check(given == 1, "contract 4, battle-orders.same-again: what comes to the same thing isn't given again (" + given + " times in 12 s)");
                r = Begin(json.Replace("=near(nearest, 50)", "north hill"), Field());
                given = 0;
                for (double t = 0; t <= 6; t += 0.5) if (Look(r, Moved(t, t)).Give != null) given++;
                Check(given == 1, "battle-orders.same-again: nor is an order without any expression (" + given + " times in 6 s)");
                r = Begin(Probe("", "", "{'do':'charge','target':'=nearest','shoot':'=men > 700'}").Replace("'rules'", "'again':1,'rules'"), Field());
                Look(r, Field());
                due = Look(r, Field(101, x => x.Own[0].Men = 600));
                Check(due.Give != null && due.Give.Shoot == false && Same(due.Give.Target, "their infantry"), "battle-orders.same-again: something else in the order that has changed is a reason to give it (" + Told(due.Give) + ", shoot " + due.Give?.Shoot + ")");

                r = Begin(Probe("{'if':'seconds_there >= 2.9','call':'{seconds_in_step} {seconds_there}'},{'if':'men < 700','remember':{'foe':'nearest_of(cavalry)'}}", "'init':{'foe':'nearest'},", "{'do':'charge','target':'=foe'}").Replace("'rules'", "'again':2,'rules'"), Field());
                string said = null; gives.Clear();
                for (double t = 0; t <= 8.01; t += 0.5)
                {
                    double at = t;
                    BattleRun run = Look(r, Field(100 + t, x => x.Own[0].Men = at < 2.5 ? 780 : 600), t >= 1);
                    if (run.Give != null) gives.Add(N(t) + " " + run.Give.Target);
                    said = said ?? run.Calls.FirstOrDefault();
                }
                Check(gives.SequenceEqual(new[] { "0 their infantry", "4 their cavalry" }), "contract, again: worked out from what is remembered by then (" + Text(gives) + ")");
                Check(Number(said, 4) && Number(said, 3), "contract, again: the step isn't begun anew by it, so its times run on (" + (said ?? "no call") + "; 4 in the step and 3 there expected)");
            }

            private void PlaceAndSpot()
            {
                BattleMoment m = Field();
                BattleMoment Marched(double t, double way) => Field(100 + t, x => { x.Own[0].At = new[] { 12 + way, -4.0 }; x.Own[1].At = new[] { -40 + way, 6 + way }; });
                const string both = "{'name':'x','start':'a','steps':{'a':{'order':{'do':'go','at':'=place'},'rules':[{'if':'true','go_on':'b'}]},'b':{'order':{'do':'go','at':'=spot'},'rules':[{'if':'true','go_on':'a'}]}}}";
                (double[] place, double[] spot, double[] place2) Three(BattleOrder o)
                {
                    BattleRunner r = Begin(both, m, o);
                    BattleMoment late = Marched(0.5, 30), later = Marched(1, 50);
                    BattleRun x = Look(r, m), y = Look(r, late), z = Look(r, later);
                    return (Goal(x.Give?.At, m, m.Own[0]), Goal(y.Give?.At, late, late.Own[0]), Goal(z.Give?.At, later, later.Own[0]));
                }
                string Show((double[] place, double[] spot, double[] place2) t) => "place " + Point(t.place) + ", spot " + Point(t.spot) + ", place later " + Point(t.place2);

                var s = Three(Order());
                Check(At(s.place, 12, -4) && At(s.place2, 12, -4), "contract, place: without an at it is where the formation stood when the order started, also after it has marched off (" + Show(s) + ")");
                s = Three(Order(at: Spot(70, 9)));
                Check(At(s.place, 70, 9) && At(s.spot, 70, 9) && At(s.place2, 70, 9), "contract, place and spot: a point stays a point (" + Show(s) + ")");
                s = Three(Order(at: Spot(70, 9), whom: "archers"));
                Check(At(s.place, 70, 9) && At(s.spot, 100, 39) && At(s.place2, 70, 9), "contract, spot: with whom a point goes along as far as that one has moved, and place stays (" + Show(s) + "; spot [100, 39] expected)");
                s = Three(Order(at: Spot("behind", "archers", 20)));
                Check(At(s.place, -65, 6) && At(s.spot, -35, 36) && At(s.place2, -65, 6), "battle-words.place: beside a formation, place is where that one stood when the order was given, and spot goes along (" + Show(s) + "; [-65, 6] and [-35, 36] expected)");
                BattleOrder mine = Order(at: Spot("behind", "archers", 20));
                BattleRunner fixedAt = Begin(both, m, mine);
                double[] point = Look(fixedAt, m).Give?.At?.Point;
                Check(At(point, -65, 6), "contract 3: a place beside a formation is given as a point (" + Point(point) + ")");

                foreach (var (fa, fb) in new[] { (1.0, 0.0), (-1.0, 0.0), (0.0, 1.0), (0.6, -0.8) })
                    foreach (string where in new[] { "ahead of", "behind", "left of", "right of" })
                    {
                        BattleMoment f = Field(100, x => x.Own[1] = Block("archers", -40, 6, fa, fb, 60, 5, 240));
                        BattleFormation of = f.Own[1], me = f.Own[0];
                        double[] p = PlaceOf("place", f, Order(at: Spot(where, "archers", 25)));
                        // the block as it would stand there, facing as the other one does
                        BattleFormation there = p == null ? null : Block("infantry", p[0], p[1], fa, fb, me.Width.Value, me.Depth.Value, 780);
                        double gap = there == null ? -1 : Gap(there, of), ahead = p == null ? 0 : (p[0] - of.At[0]) * fa + (p[1] - of.At[1]) * fb, right = p == null ? 0 : -(p[0] - of.At[0]) * fb + (p[1] - of.At[1]) * fa;
                        bool side = where == "ahead of" ? ahead > 0 && Math.Abs(right) < 1 : where == "behind" ? ahead < 0 && Math.Abs(right) < 1 : (where == "right of" ? right > 0 : right < 0) && Math.Abs(ahead) < 6;
                        Check(side && Math.Abs(gap - 25) < 0.6, "battle-words.beside: 25 m " + where + " its archers, who face [" + N(fa) + ", " + N(fb) + "], leaves 25 m free between the two blocks, on the side its men call so (" + Point(p) + ", " + N(gap) + " m free, " + N(ahead) + " ahead and " + N(right) + " to the right)");
                    }

                BattleRunner g = Begin(both, m, Order(at: Spot("behind", "archers", 20)));
                Look(g, m);
                BattleRun lost = Look(g, Field(100.5, x => x.Own.RemoveAt(1)));
                Check(Same(lost.Give?.Do, "stop"), "contract 4: the place beside a formation that is gone leads nowhere, so it stops (" + Told(lost.Give) + ")");
            }

            private void NamedPlace()
            {
                // the army's ahead is the map's north: [ahead, beside] = [y - 200, x - 100]
                var ground = new BattleGround { X = 100, Y = 200, Ax = 0, Ay = 1, Edge = new double[0], Things = new List<BattleThing> { new BattleThing { Name = "south post", Kind = "post", X = 0, Y = 0 }, new BattleThing { Name = "north post", Kind = "post", X = 100 + 36, Y = 200 + 42, Z = 7 } } };
                BattleMoment m = Field();
                BattleOrder o = Order(at: new BattleSpot { Name = "North Post" });
                foreach (string word in new[] { "place", "spot" })
                {
                    BattleOrder give = Look(Begin(Probe("", "", "{'do':'go','at':'=" + word + "'}"), m, o, ground), m).Give;
                    Check(Same(give?.Do, "go") && Same(give.At?.Name, "north post") && give.At.Point == null, "contract 3: a named place stays a name in the order (" + word + ": " + Told(give) + ")");
                }
                Check(Same(Look(Begin(Probe("", "", "{'do':'go','at':'=place'}"), m, o), m).Give?.At?.Name, "north post"), "contract 3: also without the ground");
                Is("from_place", 50, m, "contract 3, a named place at [42, 36] on the ground, this formation at [12, -4]", 0.01, o, "", ground);
                IsNone("from_place", m, "contract 3, a named place without the ground", o);
                IsNone("from_place", m, "contract 3, a place the ground doesn't have", Order(at: new BattleSpot { Name = "east post" }), "", ground);
                Is("from_place", 50, m, "contract 3, a point is a point, with the ground too", 0.01, Order(at: Spot(42, 36)), "", ground);
            }

            private void Everywhere()
            {
                BattleMoment m = Field();
                BattleOrder Given(string order, BattleOrder o = null) => Look(Begin(Probe("", "'settings':{'reach':{'value':40,'min':10,'max':200}},", order), m, o), m).Give;
                BattleOrder g = Given("{'do':'go','at':['=ahead + 10','=beside * 2'],'width':'=width / 2','shoot':'=arrows > 0','face':['=0 - 3', 4],'shape':'loose'}");
                Check(At(g?.At?.Point, 22, -8, 0.01) && g.Width == 45 && g.Shoot == false && g.Shape == "loose", "contract 5: an expression works in a point, a width and in shoot (" + Told(g) + ", width " + g?.Width + ", shoot " + g?.Shoot + ")");
                Check(At(g?.Face?.Dir, -0.6, 0.8, 0.01), "contract 5: and in a direction (" + Point(g?.Face?.Dir) + ")");
                g = Given("{'do':'go','at':{'behind':'=whom','by':'=reach / 2'}}", Order(whom: "archers"));
                double[] p = Goal(g?.At, m, m.Own[0]);
                Check(At(p, -65, 6), "contract 5: and in a place beside a formation (" + Told(g) + ")");
                g = Given("{'do':'follow','whom':'=whom'}", Order(whom: "archers"));
                Check(Same(g?.Do, "follow") && Same(g.Whom, "archers"), "contract 5: and in whom to follow (" + Told(g) + ")");
                g = Given("{'do':'go','at':[5, 6],'width':'=morale / 0'}");
                Check(Same(g?.Do, "go") && At(g.At?.Point, 5, 6) && g.Width == null, "contract: a width that can't be worked out is left out, and the order is given (" + Told(g) + ", width " + g?.Width + ")");
                g = Given("{'do':'go','at':[5, 6],'face':'enemy','width':60,'shape':'shield wall','shoot':false,'ride':'dismount'}");
                Check(g != null && g.Face?.Word == "enemy" && g.Width == 60 && g.Shape == "shield wall" && g.Shoot == false && g.Ride == "dismount", "contract: facing, width, shape, shooting and riding of a step's order are given with it");
            }

            private void NobodyToAimAt()
            {
                BattleMoment m = Field();
                foreach (var (what, order, o) in new (string, string, BattleOrder)[]
                {
                    ("a charge at a target the agent's order doesn't have", "{'do':'charge','target':'=target'}", Order()), ("a charge at one that is gone", "{'do':'charge','target':'=target'}", Order(target: "their cavalry 2")), ("a charge at one written out that is gone", "{'do':'charge','target':'their cavalry 2'}", Order()),
                    ("an advance at nobody", "{'do':'advance','target':'=target'}", Order()), ("falling back from nobody", "{'do':'fall back','target':'=target'}", Order()), ("following nobody", "{'do':'follow','whom':'=whom'}", Order()), ("following one that is gone", "{'do':'follow','whom':'=whom'}", Order(whom: "archers 2")),
                    ("a march to nowhere", "{'do':'go','at':'=near(target, 50)'}", Order()), ("a march to half a point", "{'do':'go','at':['=ahead(target)', 5]}", Order()), ("a march beside nobody", "{'do':'go','at':{'behind':'=whom','by':20}}", Order()), ("a march beside one that is gone", "{'do':'go','at':{'behind':'archers 2','by':20}}", Order()), ("a march to a number", "{'do':'go','at':'=men'}", Order())
                })
                {
                    BattleRunner r = Begin(Probe("{'if':'men < 700','end':true}", "", order), m, o);
                    BattleRun first = Look(r, m), next = Look(r, Later(m, 0.5)), last = Look(r, Field(101, x => x.Own[0].Men = 600));
                    Check(Same(first.Give?.Do, "stop") && first.Give.Target == null && first.Ended == null && next.Give == null && last.Ended != null, "contract 4: " + what + " is never given but a stop, until the rules go on (" + Told(first.Give) + ")");
                }
                foreach (string order in new[] { "charge", "advance", "fall back" })
                {
                    BattleOrder g = Look(Begin(Probe("", "", "{'do':'" + order + "'}"), m), m).Give;
                    Check(Same(g?.Do, order) && g.Target == null, "contract: \"" + order + "\" that names nobody from the start is given as it is (" + Told(g) + ")");
                }

                // the target goes during the step
                foreach (string again in new[] { "", "'again':1," })
                    foreach (bool stays in new[] { false, true })
                    {
                        BattleRunner r = Begin(Probe("{'if':'gone(target) and seconds_in_step >= 5','end':'over'}", "", "{'do':'charge','target':'=target'}").Replace("'rules'", again + "'rules'"), m, Order(target: "their infantry"));
                        Look(r, m);
                        var gives = new List<string>(); string ended = null; double when = 0;
                        for (double t = 0.5; t < 8 && ended == null; t += 0.5)
                        {
                            BattleRun run = Look(r, Field(100 + t, x => { if (t < 2) return; if (stays) x.Theirs[1].Men = 0; else x.Theirs.RemoveAt(1); }), t >= 2);
                            if (run.Give != null) gives.Add(N(t) + " " + Told(run.Give));
                            ended = run.Ended; when = t;
                        }
                        Check((again == "" ? gives.Count == 0 : gives.Count <= 1 && gives.All(g => g.EndsWith(" stop"))) && ended != null && when == 5, "battle-orders.target-gone: when the target goes during the step, nobody else is aimed at and the order goes on by its own rules (" + (again == "" ? "" : "with again, ") + (stays ? "0 men" : "missing") + "; given " + Text(gives) + ", ended at " + N(when) + ")");
                    }

                BattleRunner late = Begin(Probe("", "", "{'do':'charge','target':'=nearest_of(cavalry)'}").Replace("'rules'", "'again':1,'rules'"), Field(100, x => x.Theirs.RemoveAt(2)));
                BattleRun none = Look(late, Field(100, x => x.Theirs.RemoveAt(2))), come = Look(late, Field(101));
                Check(Same(none.Give?.Do, "stop") && Same(come.Give?.Do, "charge") && Same(come.Give.Target, "their cavalry"), "contract, again: what aimed at nobody at first is given once there is somebody (" + Told(none.Give) + "; " + Told(come.Give) + ")");
            }

            // ---------- start and end ----------

            private void Refused()
            {
                BattleMoment m = Field();
                BattleWritten all = Good(With("'needs':['at']", "'needs':['at','target','whom']"));
                var whole = Order(target: "their infantry", whom: "archers", at: Spot(0, 0));
                BattleRunner r = Start(all, whole, m, out string refused);
                Check(r != null && refused == null, "contract, needs: an order that brings all three is taken (" + (refused ?? "taken") + ")");
                foreach (var (need, o) in new[] { ("at", Order(target: "their infantry", whom: "archers")), ("target", Order(whom: "archers", at: Spot(0, 0))), ("whom", Order(target: "their infantry", at: Spot(0, 0))) })
                {
                    r = Start(all, o, m, out refused);
                    Check(r == null && refused != null && Regex.IsMatch(refused, "\\b" + need + "\\b"), "contract, needs: without " + need + " the order is refused, and the reason names it (" + (refused ?? "taken") + ")");
                }
                BattleWritten w = Good(Post);
                BattleRunner With1(string key, double v, out string why) => Start(w, Order(at: Spot(0, 0), settings: new Dictionary<string, double> { ["rest"] = 5, [key] = v }), m, out why);
                foreach (var (key, v) in new[] { ("reach", 200.01), ("reach", 9.99), ("reach", -40), ("reach", double.NaN), ("reach", double.PositiveInfinity), ("raech", 40), ("size", 40), ("men", 40) })
                {
                    r = With1(key, v, out refused);
                    Check(r == null && Says(refused, key), "contract, settings: " + key + " at " + N(v) + " is refused, and the reason names it (" + (refused ?? "taken") + ")");
                }
                foreach (var (key, v) in new[] { ("reach", 200.0), ("reach", 10), ("Reach", 100) })
                {
                    r = With1(key, v, out refused);
                    Check(r != null && refused == null, "contract, settings: " + key + " at " + N(v) + " is taken (" + (refused ?? "taken") + ")");
                }
                const string reach = "'settings':{'reach':{'value':40,'min':10,'max':200}},";
                Is("reach", 40, m, "contract, settings: without a word from the agent", more: reach);
                Is("reach", 120, m, "contract, settings: as the agent sets it", more: reach, o: Order(settings: new Dictionary<string, double> { ["reach"] = 120 }));
                Is("reach", 120, m, "contract, settings: written in capitals", more: reach, o: Order(settings: new Dictionary<string, double> { ["REACH"] = 120 }));
                w = Good(Probe("{'if':'true','call':'{reach}'}", reach));
                string One(Dictionary<string, double> s) { BattleRunner x = Start(w, Order(settings: s), m, out _); Look(x, m); return Look(x, Later(m, 0.5)).Calls.FirstOrDefault(); }
                string set = One(new Dictionary<string, double> { ["reach"] = 120 }), after = One(null);
                Check(Number(set, 120) && Number(after, 40) && w?.Settings["reach"].Value == 40, "contract, settings: what one order sets doesn't stay in the definition for the next (" + set + ", then " + after + ")");
            }

            private void GoesWithTheFirst()
            {
                BattleMoment m = Field();
                BattleOrder Mine(bool fit = false) => new BattleOrder { Formation = "infantry", Do = "rules", Rules = "probe", Shape = "shield wall", Width = fit ? (double?)null : 50, Fit = fit, Face = new BattleFacing { Word = "back" }, Shoot = false, Ride = "dismount", Why = "to hold on", Then = new BattleOrder { Do = "charge" } };
                const string json = "{'name':'x','start':'a','steps':{'a':{'order':{'do':'go','at':[1, 0]},'rules':[{'if':'true','go_on':'b'}]},'b':{'order':{'do':'go','at':[2, 0]},'rules':[{'if':'true','go_on':'a'}]}}}";
                string Show(BattleOrder o) => o == null ? "nothing" : (o.Shape ?? "no shape") + ", " + (o.Width == null ? o.Fit ? "fit" : "no width" : N(o.Width.Value) + " m") + ", " + (o.Face?.Word ?? "no facing") + ", shoot " + (o.Shoot?.ToString() ?? "unset") + ", " + (o.Ride ?? "no riding");
                bool All(BattleOrder o) => o != null && o.Shape == "shield wall" && o.Width == 50 && !o.Fit && o.Face?.Word == "back" && o.Shoot == false && o.Ride == "dismount";
                bool None(BattleOrder o) => o != null && o.Shape == null && o.Width == null && !o.Fit && o.Face == null && o.Shoot == null && o.Ride == null;
                BattleRunner r = Begin(json, m, Mine());
                BattleOrder a = Look(r, m).Give, b = Look(r, Later(m, 0.5)).Give, c = Look(r, Later(m, 1)).Give;
                Check(All(a) && At(a.At?.Point, 1, 0), "contract: the agent's shape, width, facing, shooting and riding go with the first order (" + Show(a) + ")");
                Check(None(b) && None(c), "battle-orders.one-order: they aren't given again with later ones, nor when the first step comes round again (" + Show(b) + "; " + Show(c) + ")");
                Check(a != null && a.Then == null, "contract: what follows the whole order isn't given with a step");
                a = Look(Begin(json, m, Mine(true)), m).Give;
                Check(a != null && a.Fit && a.Width == null, "contract: a width that fits goes along too (" + Show(a) + ")");

                r = Begin(json.Replace("'at':[1, 0]", "'at':[1, 0],'shape':'loose','width':80,'shoot':true"), m, Mine());
                a = Look(r, m).Give;
                Check(a != null && a.Shape == "loose" && a.Width == 80 && a.Shoot == true && a.Face?.Word == "back" && a.Ride == "dismount", "contract: what the step sets itself stands, the rest is the agent's (" + Show(a) + ")");
                a = Look(Begin(json.Replace("'at':[1, 0]", "'at':[1, 0],'width':80"), m, Mine(true)), m).Give;
                Check(a != null && a.Width == 80 && !a.Fit, "contract: a width of the step's own stands against one that fits (" + Show(a) + ")");
                a = Look(Begin(json.Replace("'at':[1, 0]", "'at':'north post','width':'fit','face':'enemy'"), m, Mine()), m).Give;
                Check(a != null && a.Fit && a.Width == null && a.Face?.Word == "enemy", "contract: a step's own width that fits stands against a number of metres (" + Show(a) + ")");

                r = Begin(json.Replace("'order':{'do':'go','at':[1, 0]},", ""), m, Mine());
                a = Look(r, m).Give; b = Look(r, Later(m, 0.5)).Give; Look(r, Later(m, 1)); c = Look(r, Later(m, 1.5)).Give;
                Check(a == null && All(b) && None(c), "contract 4: when the first step has no order, the formation stays as it is and they go with the first order that is given (" + Show(a) + "; " + Show(b) + "; " + Show(c) + ")");
            }

            private void FormationGone()
            {
                BattleMoment m = Field();
                foreach (var (what, gone) in new[] { ("missing from the list", Field(100.5, x => x.Own.RemoveAt(0))), ("there without men", Field(100.5, x => x.Own[0].Men = 0)), ("with no list of its own", Field(100.5, x => x.Own = null)) })
                {
                    BattleRunner r = Begin(Probe("{'if':'true','call':'here'}", "", "{'do':'go','at':'=near(nearest, 50)'}").Replace("'rules'", "'again':0.5,'rules'"), m);
                    Look(r, m);
                    BattleRun run = Look(r, gone);
                    Check(!string.IsNullOrWhiteSpace(run.Ended) && run.Give == null, "battle-orders.gone: with its formation " + what + " the order ends and nothing more is given (" + (run.Ended ?? "goes on") + ", " + Told(run.Give) + ")");
                    run = Look(r, Later(gone, 0.5));
                    Check(run.Give == null, "battle-orders.gone: nor at a later look");
                }
                BattleRunner u = Begin(Probe("{'if':'true','call':'here'}"), m);
                Look(u, m);
                BattleRun on = Look(u, Field(100.5, x => x.Own[0].Men = -1));
                Check(on.Ended == null && on.Calls.Count == 1, "battle-words.gone: a formation whose number is unknown isn't gone (" + (on.Ended ?? "goes on") + ")");
                u = Begin(Probe("{'if':'true','call':'{men}'}"), m, Order(" Archers "));
                BattleRun one = Look(u, m), two = Look(u, Later(m, 0.5));
                Check(one.Ended == null && two.Ended == null && Number(two.Calls.FirstOrDefault(), 240), "contract: its formation is found without regard to capitals and to spaces at the ends (" + (one.Ended ?? Text(two.Calls)) + ")");
            }

            private void Done()
            {
                BattleMoment m = Field();
                BattleRunner r = Begin("{'name':'x','start':'a','steps':{'a':{'order':{'do':'go','at':[1, 0]},'rules':[{'if':'seconds_there != none','call':'there {seconds_there}'},{'if':'seconds_there >= 2','go_on':'b'}]},'b':{'order':{'do':'go','at':[2, 0]},'rules':[{'if':'seconds_there != none','call':'then {seconds_there}'},{'if':'done','call':'done'},{'if':'false','end':true}]}}}", m);
                var said = new List<string>(); double? moved = null;
                // arrives at 1.5, is pushed off its place for a look at 2.5, and goes on at 3.5; the next place is reached at 6
                for (double t = 0; t <= 7.01; t += 0.5)
                {
                    BattleRun run = Look(r, Later(m, t), t >= 1.5 && t <= 3.5 && t != 2.5 || t >= 6);
                    said.AddRange(run.Calls.Select(c => N(t) + " " + c));
                    if (t > 0 && run.Give != null && moved == null) moved = t;
                }
                Check(said.Contains("1.5 there 0"), "contract, seconds_there: none before the formation is there, and 0 at the look it arrives (" + Text(said) + ")");
                Check(moved == 3.5, "contract, seconds_there: it runs from the first arrival in the step, also when the formation is pushed off for a moment (went on at " + (moved == null ? "never" : N(moved.Value)) + ", 3.5 expected)");
                Check(said.Contains("6 then 0") && !said.Any(s => s.StartsWith("4") || s.StartsWith("5")), "contract, seconds_there: in the next step it begins anew, and the arrival before it doesn't count (" + Text(said) + ")");
                Check(said.Count(s => s.EndsWith(" done")) == 1 && said.Contains("6 done"), "contract, done: true from the look at which the order has ended or arrived (" + Text(said) + ")");
            }

            private void Ends()
            {
                BattleMoment m = Field();
                foreach (var (end, words) in new[] { ("true", new string[0]), ("'lost {fallen} of {had}'", new[] { "100", "905" }) })
                {
                    BattleRunner r = Begin("{'name':'x','start':'a','steps':{'a':{'order':{'do':'stop'},'rules':[{'if':'seconds >= 1','call':'over','end':" + end + "},{'if':'false','go_on':'a'}]}}}", m);
                    BattleRun a = Look(r, m), b = Look(r, Later(m, 0.5)), c = Look(r, Later(m, 1));
                    Check(a.Ended == null && b.Ended == null && c.Ended != null && c.Ended.Length > 0 && words.All(n => Number(c.Ended, double.Parse(n))) && c.Ended.IndexOf('{') < 0 && c.Give == null && c.Calls.Count == 1, "contract, end: " + end.Replace('\'', '"') + " ends the order at its look, with its words filled in and its call said (" + (c.Ended ?? "goes on") + "; " + Text(c.Calls) + ")");
                    BattleRun d = Look(r, Later(m, 1.5));
                    Check(d.Give == null && d.Calls.Count == 0, "contract, end: afterwards nothing is given or called (" + Told(d.Give) + ", " + Text(d.Calls) + ")");
                }
            }

            /// <summary>The same on a computer that writes 0,5 and has two letters i.</summary>
            private void OtherLanguage()
            {
                CultureInfo before = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                    BattleMoment m = Field();
                    Is("men(target) / 1000", 1.2, m, "contract, on a Turkish computer, a name in capitals", o: Order(target: "THEIR INFANTRY"));
                    string s = Say("men / 1000", m);
                    Check(Number(s, 0.78), "contract, on a Turkish computer: numbers in the words are written with a point (" + s + ")");
                    BattleRunner r = Begin(Probe("{'if':'men > 0.5','call':'{men}'}"), m, Order("INFANTRY"));
                    BattleRun a = Look(r, m), b = Look(r, Later(m, 0.5));
                    Check(a.Ended == null && Number(b.Calls.FirstOrDefault(), 780), "contract, on a Turkish computer: its formation is found (" + (a.Ended ?? Text(b.Calls)) + ")");
                    Check(BattleWritten.Ours("STRIKE") != null && BattleWritten.Ours("SHOOT AND KEEP AWAY") != null, "contract, on a Turkish computer: my orders are found by name");
                }
                finally { CultureInfo.CurrentCulture = before; }
            }

            // ---------- my four orders played through ----------

            /// <summary>A block of men on a made-up field: its men, how fast it marches, what it loses a second while an enemy is at it, and where it walks.</summary>
            private sealed class Unit
            {
                public BattleFormation F; public double Men, Pace = 2.5, Loses, Speed; public double[] Heading = { 1, 0 }; public Func<Play, double[]> Goes;
            }

            private static Unit Men(string name, double ahead, double beside, double men = 300, double loses = 0, double pace = 2.5, Func<Play, double[]> goes = null, double width = 40, double depth = 8) =>
                new Unit { F = Block(name, ahead, beside, name.StartsWith("their") ? -1 : 1, 0, width, depth, (int)men), Men = men, Loses = loses, Pace = pace, Goes = goes };

            /// <summary>
            /// One of my orders carried out on that field: a look every half second, the marches in between. A march is over within 6 m of its place and at rest, as the entries
            /// battle-orders.arrived-within and at-rest say; Short is how far from it these men come to rest.
            /// </summary>
            private sealed class Play
            {
                public double T, Short, Wall = double.MaxValue, EndedAt = -1;
                public bool Keeps;                       // a formation without men stays in the list
                public Unit Me; public List<Unit> Own, Theirs; public Action<Play> Script;
                public BattleOrder Now; public double[] To; public bool? Shoot; public BattleFacing Face;
                public string Ended, Refused;
                public readonly List<(double T, BattleOrder Give)> Gives = new List<(double, BattleOrder)>();
                public readonly List<double> Arrivals = new List<double>(), Turns = new List<double>();   // Turns: when the order was another than before, or led the other way
                public readonly List<(double T, double[] At, double Gap, double Speed)> Way = new List<(double, double[], double, double)>();

                public Unit Foe(string name) => Theirs.FirstOrDefault(u => Same(u.F.Name, name));
                public Unit Nearest => Theirs.Where(u => u.Men > 0).OrderBy(u => Gap(Me.F, u.F)).FirstOrDefault();
                public string Orders => Text(Gives.Select(g => N(g.T) + " s " + Told(g.Give))) + (Ended == null ? "" : "; ended at " + N(EndedAt) + " s: " + Ended);
                private static double Between(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));
                public double From(double ahead, double beside) => Between(Me.F.At, new[] { ahead, beside });

                private BattleMoment Moment()
                {
                    BattleFormation Seen(Unit u, List<Unit> foes) => new BattleFormation
                    {
                        Name = u.F.Name, Kind = u.F.Kind, Shape = "line", Men = (int)Math.Ceiling(Math.Max(0, u.Men)), At = u.F.At.ToArray(), Map = u.F.At.ToArray(), Facing = u.F.Facing.ToArray(), Heading = u.Heading.ToArray(), Width = u.F.Width, Depth = u.F.Depth, Speed = u.Speed,
                        Contact = foes?.Where(x => x.Men > 0 && Gap(u.F, x.F) <= 15).Select(x => x.F.Name).ToList(),
                        Losses = foes == null ? u.F.Men - (int)Math.Ceiling(Math.Max(0, u.Men)) : (int?)null   // a strike counts them since battle-new-men
                    };
                    return new BattleMoment { T = 1000 + T, Own = Own.Where(u => Keeps || u.Men > 0).Select(u => Seen(u, Theirs)).ToList(), Theirs = Theirs.Where(u => Keeps || u.Men > 0).Select(u => Seen(u, null)).ToList() };
                }

                private static void Walk(Unit u, double[] goal, double way, double stop)
                {
                    double l = Between(u.F.At, goal);
                    if (l <= stop + 1e-9) return;
                    double k = Math.Min(way, l - stop) / l;
                    u.F.At = new[] { u.F.At[0] + (goal[0] - u.F.At[0]) * k, u.F.At[1] + (goal[1] - u.F.At[1]) * k };
                }
                private static double[] Middle(BattleFormation f) { double[][] c = Corners(f); return new[] { c.Average(p => p[0]), c.Average(p => p[1]) }; }
                private static void Turn(BattleFormation f, double[] towards)
                {
                    double x = towards[0] - f.At[0], y = towards[1] - f.At[1], l = Math.Sqrt(x * x + y * y);
                    if (l > 1) f.Facing = new[] { x / l, y / l };
                }

                private void March(double dt)
                {
                    string what = Now?.Do?.Trim().ToLowerInvariant();
                    if (what == "go" && To != null) Walk(Me, To, Me.Pace * dt, Short);
                    else if (what == "charge" || what == "advance" || what == "fall back")
                    {
                        Unit foe = Now.Target == null ? Nearest : Foe(Now.Target);
                        if (foe == null || foe.Men <= 0) return;
                        double gap = Gap(Me.F, foe.F);
                        double[] m = Middle(foe.F);
                        if (what == "fall back") Walk(Me, new[] { 2 * Me.F.At[0] - m[0], 2 * Me.F.At[1] - m[1] }, Me.Pace * dt, 0);
                        else { Turn(Me.F, m); if (gap > 1) Walk(Me, m, Math.Min((what == "charge" ? 1.4 : 1) * Me.Pace * dt, gap - 0.9), 0); }
                    }
                    if (Me.F.At[0] > Wall) Me.F.At[0] = Wall;
                }

                private void Go(double dt)
                {
                    foreach (Unit u in Own.Concat(Theirs).Where(x => x.Men > 0))
                    {
                        double[] before = u.F.At.ToArray();
                        if (u == Me) March(dt); else if (u.Goes?.Invoke(this) is double[] goal) Walk(u, goal, u.Pace * dt, 0);
                        double way = Between(before, u.F.At);
                        u.Speed = way / dt;
                        if (way > 1e-6) u.Heading = new[] { (u.F.At[0] - before[0]) / way, (u.F.At[1] - before[1]) / way };
                    }
                    foreach (Unit x in Theirs.Where(x => x.Men > 0 && Me.Men > 0 && Gap(Me.F, x.F) <= 2)) { x.Men -= x.Loses * dt; Me.Men -= Me.Loses * dt; }
                    T = Math.Round(T + dt, 6);
                }

                public Play Run(string order, BattleOrder agent, double seconds)
                {
                    BattleRunner r = Start(BattleWritten.Ours(order), agent, Moment(), out Refused);
                    if (r == null) return this;
                    bool was = false;
                    for (int look = 0; look <= seconds * 2; look++)
                    {
                        Script?.Invoke(this);
                        string what = Now?.Do?.Trim().ToLowerInvariant();
                        bool done = what == "go" ? To != null && Between(Me.F.At, To) <= 6 && Me.Speed <= 0.5 : (what == "charge" || what == "advance" || what == "fall back") && (Now.Target == null ? Nearest == null : !(Foe(Now.Target)?.Men > 0));
                        if (done && !was && what == "go") Arrivals.Add(T);
                        was = done;
                        BattleMoment m = Moment();
                        Way.Add((T, Me.F.At.ToArray(), Nearest == null ? double.MaxValue : Gap(Me.F, Nearest.F), Me.Speed));
                        BattleRun run = Look(r, m, done);
                        if (run.Give != null)
                        {
                            double[] to = Same(run.Give.Do, "go") ? Goal(run.Give.At, m, Me.F) : null, at = Me.F.At;
                            bool otherWay = to != null && To != null && Between(to, To) > 5 && (to[0] - at[0]) * (To[0] - at[0]) + (to[1] - at[1]) * (To[1] - at[1]) < 0;
                            if (Now == null || otherWay || !Same(Now.Do, run.Give.Do) || !Same(Now.Target ?? "", run.Give.Target ?? "")) Turns.Add(T);
                            Gives.Add((T, run.Give)); Now = run.Give; To = to; was = false;
                            Shoot = Now.Shoot ?? Shoot; Face = Now.Face ?? Face;
                        }
                        if (run.Ended != null && Ended == null) { Ended = run.Ended; EndedAt = T; Now = null; seconds = Math.Min(seconds, T + 5); }
                        if (Face?.Dir != null) Me.F.Facing = Face.Dir; else if (Face?.Word == "enemy" && Nearest != null && Now != null && !Same(Now.Do, "charge")) Turn(Me.F, Middle(Nearest.F));
                        else if (Face?.Word == "ahead" || Face?.Word == "back") Me.F.Facing = new[] { Face.Word == "ahead" ? 1.0 : -1, 0 };
                        for (int k = 0; k < 5; k++) Go(0.1);
                    }
                    return this;
                }
            }

            private static Play Played(string order, BattleOrder agent, double seconds, Unit me, Unit[] theirs, Unit[] own = null, Action<Play> script = null, double shortBy = 0, bool keeps = false, double wall = double.MaxValue) =>
                new Play { Me = me, Own = new[] { me }.Concat(own ?? new Unit[0]).ToList(), Theirs = theirs.ToList(), Script = script, Short = shortBy, Keeps = keeps, Wall = wall }.Run(order, agent, seconds);

            /// <summary>No swinging: it is never sent another way at three looks running, and never more than so often in ten seconds. A place worked out anew on the way counts only when it lies the other way.</summary>
            private static void Steady(Play p, string says, int most = 4)
            {
                int busiest = p.Turns.Count == 0 ? 0 : p.Turns.Max(t => p.Turns.Count(x => x >= t && x < t + 10));
                bool three = p.Turns.Any(t => p.Turns.Any(x => Math.Abs(x - t - 0.5) < 1e-6) && p.Turns.Any(x => Math.Abs(x - t - 1) < 1e-6));
                Check(!three && busiest <= most && p.Gives.All(g => g.Give.Then == null && Same(g.Give.Formation, p.Me.F.Name)), says + ": it doesn't swing between orders (at most " + busiest + " in 10 s" + (three ? ", three looks running" : "") + "; " + p.Gives.Count + " orders in all)");
            }

            /// <summary>Another value than the usual one for a setting, within its limits.</summary>
            private static double Other(string order, string key, double wish)
            {
                BattleSetting s = null;
                if (BattleWritten.Ours(order)?.Settings?.TryGetValue(key, out s) != true) { Check(false, "contract, " + order + ": there is a setting " + key); return wish; }
                if (wish < s.Min || wish > s.Max) Check(false, "contract, " + order + ": " + key + " can be set to " + N(wish) + " (its limits are " + N(s.Min) + " to " + N(s.Max) + ")");
                return Math.Max(s.Min, Math.Min(s.Max, wish));
            }

            private static bool To(BattleOrder o, double ahead, double beside) => Same(o?.Do, "go") && At(o.At?.Point, ahead, beside);
            private static bool Charges(BattleOrder o, string whom) => Same(o?.Do, "charge") && Same(o.Target, whom);
            private static BattleOrder Agent(string order, string formation = "infantry", string target = null, string whom = null, BattleSpot at = null, params (string, double)[] settings) =>
                new BattleOrder { Formation = formation, Do = "rules", Rules = order, Target = target, Whom = whom, At = at, Settings = settings.Length == 0 ? null : settings.ToDictionary(s => s.Item1, s => s.Item2) };

            private void HoldAPlace()
            {
                const string hold = "hold a place", says = "contract, hold a place";
                Play p = Played(hold, Agent(hold, at: Spot(60, 0)), 150, Men("infantry", 0, 0, 400), new[] { Men("their infantry", 85, 0, 300, 60) }, shortBy: 4);
                double there = p.Arrivals.FirstOrDefault();
                Check(p.Gives.Count > 0 && p.Gives[0].T == 0 && To(p.Gives[0].Give, 60, 0), says + ": first it goes to its place (" + p.Orders + ")");
                Check(there > 20 && p.Gives.Count > 1 && Charges(p.Gives[1].Give, "their infantry") && p.Gives[1].T >= there + 10 && p.Gives[1].T <= there + 11, says + ": after it has stood there for 10 s it charges the enemy within 30 m (there at " + N(there) + "; " + p.Orders + ")");
                double gone = p.Gives.Count > 1 ? p.Way.First(w => w.T > p.Gives[1].T && w.Gap == double.MaxValue).T : 0;
                Check(p.Gives.Count == 3 && To(p.Gives[2].Give, 60, 0) && p.Gives[2].T - gone <= 0.5 && p.From(60, 0) <= 6 && p.Ended == null, says + ": when that one is gone it goes back and stays, and the order goes on (gone at " + N(gone) + "; " + p.Orders + "; stands at " + Point(p.Me.F.At) + ")");
                Steady(p, says);

                p = Played(hold, Agent(hold, at: Spot(200, 0)), 150, Men("infantry", 0, 0, 400), new[] { Men("their infantry", 100, 40, width: 20) });
                Check(p.Gives.Count == 1 && p.Way.Count(w => w.Gap <= 30) > 40, says + ": on the march it passes an enemy within 30 m for " + N(p.Way.Count(w => w.Gap <= 30) / 2.0) + " s without charging, since it hasn't stood at its place (" + p.Orders + ")");

                foreach (var (gap, charges) in new[] { (29.5, true), (30.6, false) })
                {
                    p = Played(hold, Agent(hold, at: Spot(0, 0)), 60, Men("infantry", 0, 0, 400), new[] { Men("their infantry", gap, 0) });
                    Check(p.Gives.Any(g => Same(g.Give.Do, "charge")) == charges, says + ": an enemy " + N(gap) + " m away is " + (charges ? "" : "not ") + "charged (" + p.Orders + ")");
                }

                double[] Flees(Play x) => x.Gives.Any(g => Same(g.Give.Do, "charge")) ? new[] { 1000.0, 0 } : null;
                p = Played(hold, Agent(hold, at: Spot(0, 0)), 150, Men("infantry", 0, 0, 400), new[] { Men("their infantry", 25, 0, pace: 3.4, goes: Flees) });
                double[] turned = p.Gives.Count > 2 ? p.Way.First(w => w.T == p.Gives[2].T).At : null;
                Check(p.Gives.Count == 3 && To(p.Gives[2].Give, 0, 0) && turned[0] > 60 && turned[0] < 62.5 && p.From(0, 0) <= 6, says + ": it follows one that runs no further than 60 m from the place, and goes back (turned at " + Point(turned) + "; " + p.Orders + ")");
                Steady(p, says + ", an enemy that runs");

                p = Played(hold, Agent(hold, at: Spot(0, 0)), 220, Men("infantry", 0, 0, 400), new[] { Men("their infantry", 25, 0) }, shortBy: 3);
                var charge = p.Gives.Where(g => Same(g.Give.Do, "charge")).ToList(); var back = p.Gives.Where(g => Same(g.Give.Do, "go")).Skip(1).ToList();
                Check(charge.Count >= 2 && back.Count >= 1 && back[0].T - charge[0].T >= 45 && back[0].T - charge[0].T <= 46 && To(back[0].Give, 0, 0), says + ": a fight without an end is left after 45 s (" + p.Orders + ")");
                double again = charge.Count >= 2 ? p.Arrivals.Where(a => a < charge[1].T).DefaultIfEmpty(-1).Last() : -1;
                Check(charge.Count >= 2 && back.Count >= 1 && again > back[0].T && charge[1].T >= again + 10 && charge[1].T <= again + 11, says + ": back at the place it stands for 10 s again before it charges the next time (back at " + N(again) + "; " + p.Orders + ")");
                Steady(p, says + ", a fight without an end");

                p = Played(hold, Agent(hold, at: Spot(0, 0)), 90, Men("infantry", 0, 0, 400), new[] { Men("their infantry", 28, 0, 300, 10), Men("their cavalry", 20, 0, 100, 10, width: 20, goes: x => null) }, script: x => { if (x.T > 14) x.Foe("their infantry").F.At = new[] { 12.0, 0 }; });
                Check(p.Gives.Count >= 3 && Charges(p.Gives[1].Give, "their cavalry") && To(p.Gives[2].Give, 0, 0) && p.Gives[2].T >= p.Gives[1].T + 5, says + ": of two within reach it charges the nearer, stays with that one though the other comes nearer, and goes back before it charges the other (" + p.Orders + ")");
                Steady(p, says + ", two enemies");

                p = Played(hold, Agent(hold, at: Spot(0, 0)), 200, Men("infantry", 0, 0, 400), new[] { Men("their cavalry", 30, 0, pace: 8, goes: x => new[] { 30 + 8 * Math.Sin(x.T), 0.0 }) });
                Check(p.Gives.Any(g => Same(g.Give.Do, "charge")), says + ": an enemy that comes and goes at the edge of its reach is charged (" + p.Gives.Count + " orders)");
                Steady(p, says + ", an enemy that comes and goes at the edge of its reach");

                p = Played(hold, Agent(hold, at: Spot(60, 0)), 90, Men("infantry", 0, 0, 400), new[] { Men("their infantry", 50, 0) }, wall: 30);
                Check(p.Gives.Count == 1 && p.Ended == null, says + ": a place that can't be reached: it never stood there, so it charges nobody, and gets no order again and again (" + p.Orders + ")");

                p = Played(hold, Agent(hold, at: Spot("behind", "archers", 20)), 90, Men("infantry", 0, 60, 400), new[] { Men("their infantry", 43, 60, 200, 60) }, new[] { Men("archers", 40, 60, depth: 5, goes: x => x.T > 5 ? new[] { 40.0, 300.0 } : null) });
                Check(p.Gives.Count == 3 && Charges(p.Gives[1].Give, "their infantry") && p.From(15, 60) <= 6, says + ": a place behind its archers stays where it was when the order was given, though they march off (stands at " + Point(p.Me.F.At) + ", [15, 60] expected; " + p.Orders + ")");

                double reach = Other(hold, "reach", 60), rest = Other(hold, "rest", 3), leash = Other(hold, "leash", 90), time = Other(hold, "time", 12);
                p = Played(hold, Agent(hold, at: Spot(0, 0), settings: new[] { ("reach", reach), ("rest", rest), ("leash", leash) }), 90, Men("infantry", 0, 0, 400), new[] { Men("their infantry", 50, 0, pace: 3.4, goes: Flees) });
                there = p.Arrivals.FirstOrDefault(); turned = p.Gives.Count > 2 ? p.Way.First(w => w.T == p.Gives[2].T).At : null;
                Check(p.Gives.Count > 1 && Charges(p.Gives[1].Give, "their infantry") && p.Gives[1].T >= there + 3 && p.Gives[1].T <= there + 4, says + ": reach 60 and rest 3 count when the agent sets them (" + p.Orders + ")");
                Check(turned != null && turned[0] > 90 && turned[0] < 92.5, says + ": leash 90 counts when the agent sets it (turned at " + Point(turned) + ")");
                p = Played(hold, Agent(hold, at: Spot(0, 0), settings: new[] { ("time", time) }), 60, Men("infantry", 0, 0, 400), new[] { Men("their infantry", 25, 0) });
                Check(p.Gives.Count > 2 && p.Gives[2].T - p.Gives[1].T >= 12 && p.Gives[2].T - p.Gives[1].T <= 13, says + ": time 12 counts when the agent sets it (" + p.Orders + ")");
            }

            private void Strike()
            {
                const string strike = "strike", says = "contract, strike";
                Unit Target(double men = 300, double loses = 30, Func<Play, double[]> goes = null, double pace = 2.5) => Men("their infantry", 80, 0, men, loses, pace, goes);
                Play p = Played(strike, Agent(strike, target: "their infantry", at: Spot(-30, 20)), 150, Men("infantry", 0, 0, 400), new[] { Target(), Men("their cavalry", 70, 60, 80) }, shortBy: 4);
                Check(p.Gives.Count == 2 && p.Gives[0].T == 0 && Charges(p.Gives[0].Give, "their infantry"), says + ": it charges its target at once, and nobody else (" + p.Orders + ")");
                double left = p.Foe("their infantry").Men;
                Check(p.Gives.Count == 2 && To(p.Gives[1].Give, -30, 20) && left <= 150 && left > 110, says + ": when the target has half its men or less it goes to its place (" + N(left) + " of 300 left; " + p.Orders + ")");
                Check(p.Ended != null && p.Arrivals.Count == 1 && p.EndedAt == p.Arrivals[0] && p.From(-30, 20) <= 6, says + ": the order ends when it has arrived there, not before (there at " + Text(p.Arrivals.Select(N)) + "; " + p.Orders + ")");
                Steady(p, says);

                p = Played(strike, Agent(strike, target: "their infantry"), 150, Men("infantry", 10, 5, 400), new[] { Target() });
                Check(p.Gives.Count == 2 && To(p.Gives[1].Give, 10, 5) && p.Ended != null && p.From(10, 5) <= 6, says + ": without a place it goes back to where it stood when the order began (" + p.Orders + ")");

                p = Played(strike, Agent(strike, target: "their infantry"), 200, Men("infantry", 0, 0, 400), new[] { Target(loses: 0) });
                Check(p.Gives.Count == 2 && p.Gives[1].T >= 60 && p.Gives[1].T <= 61 && p.Ended != null, says + ": it leaves a target it can't beat after 60 s (" + p.Orders + ")");
                p = Played(strike, Agent(strike, target: "their infantry"), 250, Men("infantry", 0, 0, 400), new[] { Target(loses: 0, pace: 5, goes: x => new[] { 80 + 60 * Math.Sin(x.T / 12), 60 * Math.Cos(x.T / 12) - 60 }) });
                Check(p.Gives.Count == 2 && p.Gives[1].T >= 60 && p.Gives[1].T <= 61 && p.Ended != null, says + ": also one that rides in circles (" + p.Orders + ")");
                Steady(p, says + ", a target that rides in circles");

                foreach (bool keeps in new[] { false, true })
                {
                    p = Played(strike, Agent(strike, target: "their infantry"), 100, Men("infantry", 0, 0, 400), new[] { Target(), Men("their cavalry", 60, 50, 80) }, script: x => { if (x.T >= 10) x.Foe("their infantry").Men = 0; }, keeps: keeps);
                    Check(p.Gives.Count == 2 && p.Gives[1].T == 10 && To(p.Gives[1].Give, 0, 0) && p.Ended != null, says + ": a target that is gone (" + (keeps ? "0 men" : "missing") + ") sends it back at the same look, and it takes no other (" + p.Orders + ")");
                }
                p = Played(strike, Agent(strike, target: "their archers", at: Spot(20, 0)), 60, Men("infantry", 0, 0, 400), new[] { Target() });
                Check(!p.Gives.Any(g => Same(g.Give.Do, "charge") || Same(g.Give.Do, "advance")) && (p.Refused != null || p.Ended != null), says + ": a target that is gone from the start is no reason to charge another; it is refused, or it goes to its place and ends (" + (p.Refused ?? p.Orders) + ")");

                p = Played(strike, Agent(strike, target: "their infantry", settings: new[] { ("beaten", Other(strike, "beaten", 0.8)) }), 150, Men("infantry", 0, 0, 400), new[] { Target() });
                left = p.Foe("their infantry").Men;
                Check(p.Gives.Count == 2 && left <= 240 && left > 200, says + ": beaten 0.8 counts when the agent sets it (" + N(left) + " of 300 left; " + p.Orders + ")");
                p = Played(strike, Agent(strike, target: "their infantry", settings: new[] { ("time", Other(strike, "time", 20)) }), 150, Men("infantry", 0, 0, 400), new[] { Target(loses: 0) });
                Check(p.Gives.Count == 2 && p.Gives[1].T >= 20 && p.Gives[1].T <= 21, says + ": time 20 counts when the agent sets it (" + p.Orders + ")");
            }

            private void StayBy()
            {
                const string stay = "stay by", says = "contract, stay by";
                // 20 m of free ground left of 40 m of archers, for a line of 40 m: 60 m from middle to middle
                BattleOrder agent = Agent(stay, whom: "archers", at: Spot("left of", "archers", 20));
                Unit Whom(Func<Play, double[]> goes = null) => Men("archers", 60, 0, pace: 2, goes: goes, depth: 5);
                Unit[] foe = { Men("their infantry", 600, 0) };
                Play p = Played(stay, agent, 90, Men("infantry", 0, 0, 400), foe, new[] { Whom() }, shortBy: 4);
                Check(p.Gives.Count == 1 && p.From(60, -60) <= 6 && p.Ended == null, says + ": beside one that stands it goes to its place, once, and stays (" + p.Orders + "; stands at " + Point(p.Me.F.At) + ")");

                double furthest = 0; double? least = null;
                p = Played(stay, agent, 130, Men("infantry", 0, 0, 400), foe, new[] { Whom(x => x.T > 40 ? new[] { 160.0, 0 } : null) }, script: x => { if (x.T > 50 && x.T < 90) furthest = Math.Max(furthest, x.From(x.Own[1].F.At[0], -60)); });
                for (int i = 1; i < p.Gives.Count; i++) least = Math.Min(least ?? 99, p.Gives[i].T - p.Gives[i - 1].T);
                Check(p.From(160, -60) <= 6 && furthest <= 12, says + ": it goes along with one that marches (at most " + N(furthest) + " m behind its place on the way; stands at " + Point(p.Me.F.At) + ", [160, -60] expected)");
                Check(p.Gives.Count(g => g.T > 41 && g.T < 89) >= 40 && least >= 1 - 1e-6, says + ": its place is worked out anew every second on the way, and not more often (" + p.Gives.Count + " orders, at least " + N(least ?? 0) + " s apart)");
                Check(!p.Gives.Any(g => g.T > 95), says + ": when the other one has come to rest there are no new orders (" + p.Gives.Count(g => g.T > 95) + ")");

                p = Played(stay, agent, 160, Men("infantry", 60, -60, 400), foe, new[] { Whom() }, script: x => { if (x.T >= 20) x.Own[1].F.Facing = new[] { 0.0, 1.0 }; });
                Check(p.From(120, 0) <= 6, says + ": when the other one turns to its right, its left is where ahead was (stands at " + Point(p.Me.F.At) + ", [120, 0] expected)");

                p = Played(stay, Agent(stay, whom: "archers", at: Spot(30, 10)), 130, Men("infantry", 0, 0, 400), foe, new[] { Whom(x => x.T > 20 ? new[] { 120.0, 50 } : null) });
                Check(p.From(90, 60) <= 6, says + ": a place given as a point goes along as far as the other one has marched (stands at " + Point(p.Me.F.At) + ", [90, 60] expected)");

                foreach (bool keeps in new[] { false, true })
                {
                    p = Played(stay, agent, 60, Men("infantry", 0, 0, 400), foe, new[] { Whom(x => new[] { 160.0, 0 }) }, script: x => { if (x.T >= 30) x.Own[1].Men = 0; }, keeps: keeps);
                    Check(p.Ended != null && p.EndedAt == 30 && !p.Gives.Any(g => g.T >= 30), says + ": it ends when the other one is gone (" + (keeps ? "0 men" : "missing") + "; " + (p.Ended == null ? "goes on" : "ended at " + N(p.EndedAt)) + ")");
                }
            }

            private void ShootAndKeepAway()
            {
                const string shoot = "shoot and keep away", says = "contract, shoot and keep away";
                Unit Archers() => Men("archers", 0, 0, pace: 3, depth: 5);
                Unit Foe(double gap, double pace = 1.5, Func<Play, double[]> goes = null, string name = "their infantry", double beside = 0) => Men(name, gap, beside, pace: pace, goes: goes);
                double[] AtMe(Play x) => x.Me.F.At;
                bool Shoots(Play x) => x.Shoot == true && x.Me.Speed <= 0.5 && x.Nearest != null && x.Me.F.Facing[0] * (x.Nearest.F.At[0] - x.Me.F.At[0]) + x.Me.F.Facing[1] * (x.Nearest.F.At[1] - x.Me.F.At[1]) > 0.9 * Math.Sqrt(Math.Pow(x.Nearest.F.At[0] - x.Me.F.At[0], 2) + Math.Pow(x.Nearest.F.At[1] - x.Me.F.At[1], 2));
                string State(Play x) => "at " + Point(x.Me.F.At) + ", nearest " + N(x.Way.Last().Gap) + " m, shoot " + (x.Shoot?.ToString() ?? "never set") + ", facing " + Point(x.Me.F.Facing);
                double Before(Play x, double t) => x.Gives.Count(g => g.T >= t);

                foreach (double rest in new[] { 0.0, 5 })
                {
                    Play n = Played(shoot, Agent(shoot, "archers"), 120, Archers(), new[] { Foe(150) }, shortBy: rest);
                    Check(n.Way.Last().Gap <= 110 && n.Way.Last().Gap >= 80 && Shoots(n), says + ": from an enemy 150 m away it goes nearer until about 100 m lie between them, stops and shoots, facing him (its march ends " + N(rest) + " m short; " + State(n) + ")");
                    Check(Before(n, 60) == 0 && n.Ended == null, says + ": with him standing still no new order comes once it is at rest (" + Before(n, 60) + " after a minute; " + n.Gives.Count + " in all)");
                    Steady(n, says + ", an enemy who stands");
                }
                foreach (var (gap, goes) in new[] { (100.0, false), (109, false), (112, true), (62, false) })
                {
                    Play n = Played(shoot, Agent(shoot, "archers"), 60, Archers(), new[] { Foe(gap) });
                    Check((n.Me.F.At[0] > 1) == goes && n.Me.F.At[0] > -1 && (goes || n.Gives.Count == 1) && Shoots(n), says + ": an enemy who stands " + N(gap) + " m away " + (goes ? "makes it go nearer" : "is shot at from where it stands") + " (" + State(n) + "; " + n.Gives.Count + " orders)");
                }

                Play p = Played(shoot, Agent(shoot, "archers"), 30, Archers(), new[] { Men("their infantry", -70, -50) });
                Check(p.Me.F.Facing[0] < -0.3 && p.Me.F.Facing[1] < -0.3 && Shoots(p), says + ": an enemy behind it, to the left, makes it turn round to shoot (" + State(p) + ")");

                p = Played(shoot, Agent(shoot, "archers"), 300, Archers(), new[] { Foe(130, goes: AtMe) });
                double low = p.Way.Min(w => w.Gap);
                int times = 0; bool under = false; double most = 999, worst = 999;
                foreach (var w in p.Way) { if (w.Gap < 60 && !under) { if (times > 0) worst = Math.Min(worst, most); times++; under = true; most = 0; } if (w.Gap >= 60) under = false; most = Math.Max(most, w.Gap); }
                Check(low < 60 && low >= 57 && times >= 2, says + ": from one who comes on it draws back as soon as he is within 60 m (never nearer than " + N(low) + " m, " + times + " times)");
                Check(times >= 2 && worst >= 90, says + ": and until 100 m lie between them before it stands again (at least " + N(worst) + " m)");
                Steady(p, says + ", an enemy who comes on");

                double line = Other(shoot, "line", -40);
                p = Played(shoot, Agent(shoot, "archers", settings: new[] { ("line", line) }), 240, Archers(), new[] { Foe(100, goes: x => new[] { 0.0, 0 }) });
                double behind = p.Way.Min(w => w.At[0]);
                Check(behind >= -41 && behind <= -30 && p.Gives.All(g => g.Give.At?.Point == null || g.Give.At.Point[0] >= -40.01), says + ": it doesn't draw back behind its line at -40 (furthest back " + N(behind) + ")");
                Check(Before(p, 150) == 0 && Shoots(p) && p.Way.Last().Gap < 60, says + ": at its line it stands and shoots at an enemy 40 m away, without a new order (" + Before(p, 150) + " in the last 90 s; " + State(p) + ")");
                Steady(p, says + ", at its line");
                foreach (var (at, back) in new[] { (-9.0, false), (-12.0, true), (30.0, false) })
                {
                    p = Played(shoot, Agent(shoot, "archers", settings: new[] { ("line", Other(shoot, "line", at)) }), 60, Archers(), new[] { Foe(50) });
                    Check((p.Me.F.At[0] < -1) == back && p.Me.F.At[0] >= Math.Min(0, at) - 1 && p.Me.F.At[0] < 1 && Before(p, 30) == 0 && Shoots(p), says + ": with its line at " + N(at) + " and an enemy 50 m away it " + (back ? "draws back" : "stays where it is") + " (" + State(p) + "; " + p.Gives.Count + " orders)");
                }

                Unit[] Two() => new[] { Foe(200, name: "their archers"), Foe(60, name: "their infantry", beside: -150) };
                p = Played(shoot, Agent(shoot, "archers", target: "their archers"), 120, Archers(), Two());
                double to = Gap(p.Me.F, p.Foe("their archers").F);
                Check(to <= 110 && to >= 80 && Before(p, 90) == 0, says + ": with a target it goes nearer to that one, though another is nearer (" + N(to) + " m from the target; " + State(p) + ")");
                p = Played(shoot, Agent(shoot, "archers"), 120, Archers(), Two());
                to = Gap(p.Me.F, p.Foe("their infantry").F);
                Check(to <= 110 && to >= 80 && Before(p, 90) == 0, says + ": without one it goes nearer to the nearest (" + N(to) + " m from it; " + State(p) + ")");
                foreach (bool keeps in new[] { false, true })
                {
                    p = Played(shoot, Agent(shoot, "archers", target: "their archers"), 150, Archers(), new[] { Foe(140, name: "their archers"), Foe(260) }, script: x => { if (x.T >= 40) x.Foe("their archers").Men = 0; }, keeps: keeps);
                    Check(p.Ended == null && p.Way.Last().Gap <= 110 && p.Way.Last().Gap >= 80, says + ": when its target is gone (" + (keeps ? "0 men" : "missing") + ") it goes nearer to the nearest (" + State(p) + (p.Ended == null ? "" : "; " + p.Ended) + ")");
                    p = Played(shoot, Agent(shoot, "archers"), 60, Archers(), new[] { Foe(140) }, script: x => { if (x.T >= 20) x.Theirs[0].Men = 0; }, keeps: keeps);
                    Check(p.Ended != null && p.EndedAt >= 20 && p.EndedAt <= 21 && p.Gives.All(g => g.T <= 20.5), says + ": it ends when no enemy is left (" + (keeps ? "0 men" : "missing") + "; " + (p.Ended == null ? "goes on" : "ended at " + N(p.EndedAt)) + ")");
                }
                p = Played(shoot, Agent(shoot, "archers", target: "their archers"), 60, Archers(), new[] { Foe(100, name: "their archers"), Foe(90, 8, x => new[] { 40.0, 60 }, "their cavalry", 60) });
                double away = p.Way.Where(w => w.T > 8).Max(w => w.Gap);
                Check(p.Way.Min(w => w.Gap) < 60 && away >= 90, says + ": it draws back from any enemy who comes near, not only from its target (as near as " + N(p.Way.Min(w => w.Gap)) + " m, then " + N(away) + ")");
                Steady(p, says + ", its target on one side and riders on the other");

                p = Played(shoot, Agent(shoot, "archers"), 200, Archers(), new[] { Foe(60, 8, x => new[] { x.Me.F.At[0] + 60 + 6 * Math.Sin(x.T / 1.5), 0.0 }) });
                Steady(p, says + ", an enemy who comes and goes at 60 m");
                p = Played(shoot, Agent(shoot, "archers"), 120, Archers(), new[] { Foe(200, 9, AtMe, "their cavalry") });
                Steady(p, says + ", riders faster than it is");

                double closest = Other(shoot, "closest", 30), range = Other(shoot, "range", 60);
                p = Played(shoot, Agent(shoot, "archers", settings: new[] { ("closest", closest), ("range", range) }), 200, Archers(), new[] { Foe(150, goes: x => x.T > 60 ? x.Me.F.At : null) });
                double stood = p.Way.First(w => w.T == 60).Gap; low = p.Way.Min(w => w.Gap);
                Check(stood <= 70 && stood >= 45 && low >= 27 && low < 30, says + ": closest 30 and range 60 count when the agent sets them (stood " + N(stood) + " m away, let him come as near as " + N(low) + ")");
            }
        }
    }
}
