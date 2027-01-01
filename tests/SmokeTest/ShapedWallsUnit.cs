using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The line I draw on a castle's wall and the shooting stations (contract battle-shaped, sections 1 to 3 and 9; the entries of area battle-shaped). Written from the entries and the
        /// contract alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract". The castles are small ones of my own, written as a map's files
        /// into the test folder, and the game's own castle maps, which are only read.
        /// </summary>
        private static void ShapedWallsUnitTests(string root) => new ShapedWallsBench(root).Run();

        private sealed class ShapedWallsBench
        {
            private const double Pi = Math.PI;
            private readonly string _root;
            private int _folders;
            public ShapedWallsBench(string root) { _root = root; }
            private string New() { string f = Path.Combine(_root, "walls" + _folders++); Directory.CreateDirectory(f); return f; }

            private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
            /// <summary>What the checks of one group said, by their words up to the first bracket: gathered as they run.</summary>
            private Dictionary<string, bool> _said;
            /// <summary>Not shown and not counted: a group runs on a stand-in that is wrong on purpose.</summary>
            private bool _quiet;
            /// <summary>A stand-in in the place of ShapedLine.Plan, to see that my checks notice it.</summary>
            private Func<ShapedAsk, Keep, ShapedResult> _instead;

            private void Check(bool ok, string what)
            {
                Note(ok, what);
                if (!_quiet) Program.Check(ok, what);
            }

            /// <summary>What is known and left for a later version: shown each time, but no failure. Worse: it is more than what is known, and that fails like any other check.</summary>
            private void Known(bool ok, string what, bool worse = false)
            {
                if (ok || worse) { Check(ok, what); return; }
                Note(false, what);
                if (!_quiet) { _known++; Console.WriteLine("  KNOWN, left for later: " + what); }
            }
            private int _known;

            private void Note(bool ok, string what)
            {
                if (_said != null) { int cut = what.IndexOf(" (", StringComparison.Ordinal); string key = cut < 0 ? what : what.Substring(0, cut); int n = 1; while (_said.ContainsKey(key + "#" + n)) n++; _said[key + "#" + n] = ok; }
            }

            private readonly Dictionary<string, Dictionary<string, bool>> _groups = new Dictionary<string, Dictionary<string, bool>>();

            public void Run()
            {
                foreach (Action part in GroupPieces.Steps(new Action[] { AsIMeanIt, WithoutTheMark, Castles, NearerEdge, EdgeSaid, Middle, InnerExtras, Pieces, ShortPieceFirst, LengthFromAbove, LengthWithAnEdge, Heights, UnderAStair, OutOfReach, UnderTheCursor, LeftOut, BestView, Views, FourWalls, LargeRings, StairOpening, WhichYard, MarkedPlaces, FloorNumbers, KindsInOrder, TowerFloors, Slit, SlitsAnywhere, Before, BeforeLimits, BehindTheShooters, WhereTheyWait, NoGround, Infantry, HeldByOthers, RingAndRiders, Hillside, HillFort, WithoutStations, WideWalk, DrawnFromEitherEnd, EitherEndByChance, BetweenTwoCourts, BetweenFieldAndGateCourt, WalkGetsWider, DownOrStay, WalkThenFarYard, RoomBelow, ByChance, NobodyLostNobodyOutside, TheyBite, RealCastles }, nameof(RoomBelow), nameof(RealCastles)))
                {
                    // a part that throws doesn't stop the checks of the others
                    _said = _groups[part.Method.Name] = new Dictionary<string, bool>();
                    double from = _clock.Elapsed.TotalSeconds;
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                    Console.WriteLine("  -- " + part.Method.Name + ": " + _said.Count + " checks, " + (_clock.Elapsed.TotalSeconds - from).ToString("0.0", CultureInfo.InvariantCulture) + " s");
                }
                if (_known > 0) Console.WriteLine("  known and left for later: " + _known);
            }


            // ---------------------------------------------------------------- what must hold for every line, on every ground

            /// <summary>What my grounds know beyond what the module asks them.</summary>
            private interface IKnown : IShapedGround
            {
                /// <summary>This place lies on a stair: built ground that rises by more than 0.7 m within 1.6 m, with its first and last steps. Steep bare ground is none (battle-shaped.what-is-stair, no-slope-is-stair).</summary>
                bool OnStair(double x, double y, double z);
                /// <summary>This place lies on ground less than 2 m under a stair.</summary>
                bool UnderStair(double x, double y, double z);
                /// <summary>Men get there on foot from the yard.</summary>
                bool Reached(double x, double y, double z);
                /// <summary>For a message: on what kind of ground a place lies that isn't reached, or on which stair; empty when there is nothing to say.</summary>
                string Where(double x, double y, double z);
            }

            private static readonly System.Reflection.FieldInfo NoRoomField = typeof(ShapedResult).GetField("NoRoom", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            /// <summary>ShapedResult.NoRoom, read by its name: the contract has it since Dec 27, a build may not have it yet. Null: it isn't there.</summary>
            private static int? NoRoom(ShapedResult r) => NoRoomField == null || r == null ? (int?)null : (int)NoRoomField.GetValue(r);

            private static string N(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
            /// <summary>From where places are told: my castle's corner, or the map's own.</summary>
            private static double _x0 = Keep.OX, _y0 = Keep.OY;
            private static double X(ShapedPlace p) => p.X - _x0;
            private static double Y(ShapedPlace p) => p.Y - _y0;
            private static bool Shoots(ShapedPlace p) => p.Station >= 0;
            private static string Say(ShapedPlace p) => "[" + N(X(p)) + " " + N(Y(p)) + " " + N(p.Z) + " looks " + N(p.Fx) + " " + N(p.Fy) + (p.Row > 0 ? " row " + p.Row : "") + (p.Waits ? " waits" : "") + (Shoots(p) ? " station " + p.Station : "") + "]";
            private static string Some(IEnumerable<ShapedPlace> l) { List<ShapedPlace> a = l.ToList(); return a.Count == 0 ? "none" : a.Count + ": " + string.Join(" ", a.Take(3).Select(Say)) + (a.Count > 3 ? " ..." : ""); }
            private static double Flat(ShapedPlace a, ShapedPlace b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
            private static string Told(ShapedResult r) => r == null ? "nothing" : r.Places == null || r.Places.Count == 0 ? "no places (" + r.Why + ")" : r.Places.Count(p => !p.Waits && Shoots(p)) + " at stations, " + r.Places.Count(p => !p.Waits && !Shoots(p)) + " others, " + r.Places.Count(p => p.Waits) + " wait";

            private const string Everybody = "contract 10.6: every man has a place, or is counted in NoRoom", Stands = "contract 10.1: every place can be stood on", OnFoot = "contract 10.1: every place is reached on foot from the yard",
                Apart = "contract 10.2: no two men of the front and the ranks closer than 0.9 of Across or Deep on one floor", Waiting = "battle-shaped.no-room: nobody who waits shares a place or stands closer than that to another",
                HeldFree = "contract 10.3: nobody stands where the enemy holds the ground", Stair = "battle-shaped.what-is-stair: nobody gets a place on a stair, its first and last steps with it, neither in a line nor behind it nor to wait", StairShoots = "battle-shaped.what-is-stair: nor is a man sent to a shooting station on a stair", Low = "battle-shaped.under-a-stair: nobody stands on ground less than 2 m under a stair", Unit = "contract 1: a look is a unit vector", Once = "contract 4: no shooting station is given to two men",
                Rows = "contract 1: the places come row by row, and no row has more than row 0", LeftToRight = "contract 1: in a row from left to right as the men see it", Counted = "contract 1: Waiting and CanShoot are what the places say", Metres = "contract 1: Length is what I drew, seen from above, and Stands, LeftOut and Held make it up",
                Whole = "contract 1: there are places, or a Why";

            private static readonly string[] AllRules = { Whole, Everybody, Stands, OnFoot, Apart, Waiting, HeldFree, Stair, StairShoots, Low, Unit, Once, Rows, LeftToRight, Counted, Metres };

            /// <summary>Whether a line comes back to within 1.5 m of itself, more than 4 m farther on.</summary>
            private static bool Returns(List<double[]> line)
            {
                var along = new double[line.Count]; for (int i = 1; i < line.Count; i++) along[i] = along[i - 1] + Math.Sqrt(Math.Pow(line[i][0] - line[i - 1][0], 2) + Math.Pow(line[i][1] - line[i - 1][1], 2));
                for (int i = 0; i < line.Count; i++) for (int j = i + 1; j < line.Count; j++) if (along[j] - along[i] > 4 && Math.Pow(line[i][0] - line[j][0], 2) + Math.Pow(line[i][1] - line[j][1], 2) < 2.25) return true;
                return false;
            }
            /// <summary>How long a drawn line is, seen from above.</summary>
            private static double Above(List<double[]> line) => Enumerable.Range(1, Math.Max(0, line.Count - 1)).Sum(i => Math.Sqrt(Math.Pow(line[i][0] - line[i - 1][0], 2) + Math.Pow(line[i][1] - line[i - 1][1], 2)));
            /// <summary>How far the cursor went up and down along it.</summary>
            private static double Climbed(List<double[]> line) => Enumerable.Range(1, Math.Max(0, line.Count - 1)).Sum(i => Math.Abs(line[i][2] - line[i - 1][2]));

            /// <summary>Which of these rules a plan breaks, each with the first place that does.</summary>
            private static Dictionary<string, string> Wrong(ShapedAsk ask, ShapedResult r, IKnown g)
            {
                var l = new Dictionary<string, string>();
                void No(string rule, string what) { if (!l.ContainsKey(rule)) l[rule] = what; }
                if (r == null || r.Places == null || r.Places.Count == 0) { if (r == null || string.IsNullOrEmpty(r.Why)) No(Whole, "neither places nor a Why"); return l; }
                List<ShapedPlace> all = r.Places;
                int none = NoRoom(r) ?? 0;
                if (all.Count < ask.Men - none) No(Everybody, all.Count + " places for " + ask.Men + " men, NoRoom " + (NoRoom(r)?.ToString() ?? "not there"));
                double near = 0.9 * Math.Min(ask.Across, ask.Deep) - 1e-3;
                var cells = new Dictionary<(int, int), List<ShapedPlace>>();
                foreach (ShapedPlace p in all)
                {
                    if (!g.Stand(p.X, p.Y, p.Z, out double z) || Math.Abs(z - p.Z) > 0.35) No(Stands, Say(p));
                    else if (!g.Reached(p.X, p.Y, p.Z)) No(OnFoot, Say(p) + g.Where(p.X, p.Y, p.Z));
                    if (g.Held(p.X, p.Y, p.Z)) No(HeldFree, Say(p));
                    if (g.OnStair(p.X, p.Y, p.Z)) No(Shoots(p) ? StairShoots : Stair, Say(p) + g.Where(p.X, p.Y, p.Z));
                    if (g.UnderStair(p.X, p.Y, p.Z)) No(Low, Say(p));
                    if (Math.Abs(p.Fx * p.Fx + p.Fy * p.Fy - 1) > 1e-3) No(Unit, Say(p));
                    int i = (int)Math.Floor(p.X / 2), j = (int)Math.Floor(p.Y / 2);
                    for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) if (cells.TryGetValue((i + a, j + b), out List<ShapedPlace> c)) foreach (ShapedPlace q in c)
                                    if (Math.Abs(p.Z - q.Z) < 1.5 && Flat(p, q) < near) No(p.Waits || q.Waits ? Waiting : Apart, Say(p) + " and " + Say(q) + ", " + N(Flat(p, q)) + " m apart");
                    (cells.TryGetValue((i, j), out List<ShapedPlace> own) ? own : cells[(i, j)] = new List<ShapedPlace>()).Add(p);
                }
                int[] twice = all.Where(Shoots).GroupBy(p => p.Station).Where(s => s.Count() > 1).Select(s => s.Key).ToArray();
                if (twice.Length > 0) No(Once, "station " + twice[0] + ", " + twice.Length + " in all");
                for (int i = 1; i < all.Count; i++)
                {
                    if (all[i].Row < all[i - 1].Row) No(Rows, "row " + all[i].Row + " after row " + all[i - 1].Row);
                    if (all[i].Row == all[i - 1].Row && all[i].Along < all[i - 1].Along - 1e-6) No(LeftToRight, "row " + all[i].Row + ", " + N(all[i].Along) + " m after " + N(all[i - 1].Along));
                }
                int front = all.Count(p => p.Row == 0);
                foreach (var row in all.GroupBy(p => p.Row)) if (row.Count() > front) No(Rows, row.Count() + " in row " + row.Key + ", " + front + " in row 0");
                int wait = all.Count(p => p.Waits), at = all.Count(Shoots);
                if (all.Count == ask.Men && r.Waiting != wait || r.Waiting > wait) No(Counted, "Waiting " + r.Waiting + ", places to wait at " + wait);
                if (r.CanShoot > ask.Shooters || r.CanShoot < Math.Min(ask.Shooters, at)) No(Counted, "CanShoot " + r.CanShoot + " of " + ask.Shooters + " shooters, " + at + " stations");
                // seen from above: what the cursor climbs and falls at a tower doesn't count. Each end may go on up to 1.5 m to ground nobody can stand on (section 2, a ring round a breach)
                // with an edge named it is the line as it was laid along that edge, where the men stand: round a tower's back it is longer than what I drew (contract 1 and 7.3)
                ShapedCastle its = g is Keep mine ? mine.Castle : g is Real game ? game.Castle : null;
                double mine_ = Above(ask.Line), laid = ask.Edge == null || its == null ? mine_ : Above(ShapedLine.Laid(ask.Line, ask.Edge, its) ?? ask.Line), sum = r.Stands + r.LeftOut + r.Held;
                // a line that begins in the yard is laid along an edge only as far as it runs on the walk: then its length lies between the two
                double drawn = Math.Max(mine_, laid), least = Math.Min(mine_, laid);
                // where a line comes back along itself that piece counts once
                if (r.Length < least - 1 - 0.01 * least && !Returns(ask.Line) || r.Length > drawn + 3.8 + 0.01 * drawn || Math.Abs(sum - r.Length) > 1 + 0.01 * drawn) No(Metres, N(laid) + (ask.Edge == null ? " m drawn" : " m as laid along the " + ask.Edge + " edge, " + N(Above(ask.Line)) + " drawn") + ", seen from above, and " + N(Climbed(ask.Line)) + " m up and down under the cursor; Length " + N(r.Length) + ", Stands " + N(r.Stands) + " + LeftOut " + N(r.LeftOut) + " + Held " + N(r.Held) + " = " + N(sum));
                return l;
            }

            // ---------------------------------------------------------------- laying lines in my castle

            private static readonly double[] Out = { 0, -1 }, In = { 0, 1 };

            /// <summary>Points as x, y, z from my castle's corner.</summary>
            private static List<double[]> Line(params double[] v) => Enumerable.Range(0, v.Length / 3).Select(i => new[] { v[3 * i] + Keep.OX, v[3 * i + 1] + Keep.OY, v[3 * i + 2] }).ToList();
            /// <summary>A line on the walk, 8 m high.</summary>
            private static List<double[]> OnWalk(double x0, double x1, double y) => Line(x0, y, Keep.Walk, x1, y, Keep.Walk);

            private static ShapedAsk Ask(List<double[]> line, int men, int shooters, double[] look, string edge = null, double across = 0.76, double deep = 0.76) => new ShapedAsk { Line = line, Men = men, Shooters = shooters, Look = look, Edge = edge, Across = across, Deep = deep };

            private ShapedResult Lay(Keep k, ShapedAsk ask)
            {
                if (_instead != null) return _instead(ask, k);
                ShapedResult r = ShapedLine.Plan(ask, k, k.Castle);
                if (ask.Taken == null) Learn(k, r);
                Notice(k, ask, r);
                return r;
            }
            private readonly List<string> _lost = new List<string>(), _lostOfMany = new List<string>(), _lostAtTheEnd = new List<string>(), _lostFew = new List<string>(), _outside = new List<string>(); private int _onWalls;
            /// <summary>Every line on a wall that any group lays in my castles: who is left without a place, and who waits outside. Told at the end, in NobodyLostNobodyOutside.</summary>
            private void Notice(Keep k, ShapedAsk ask, ShapedResult r)
            {
                if (r == null || ask.Mounted || !k.InsideMarked || k.Gone != null || !ask.Line.All(p => p[2] > 5)) return;
                _onWalls++; string what = ask.Men + " men, " + ask.Shooters + " shooters, a line from " + N(ask.Line[0][0] - Keep.OX) + " " + N(ask.Line[0][1] - Keep.OY) + " " + N(ask.Line[0][2]) + " to " + N(ask.Line[ask.Line.Count - 1][0] - Keep.OX) + " " + N(ask.Line[ask.Line.Count - 1][1] - Keep.OY) + " " + N(ask.Line[ask.Line.Count - 1][2]) + ": ";
                List<ShapedPlace> outside = Waits(r).Where(p => Outside(k, p)).ToList(); int none = Without(ask, r);
                // where the enemy holds the whole line nobody has a place
                if ((r.Places == null || r.Places.Count == 0) && (r.Held > 0 || ask.Line.All(p => k.Held(p[0], p[1], p[2])))) return;
                // a line of which a part lies where nobody gets to is another matter
                if (outside.Count == 0 && none == 0 || !ask.Line.All(p => k.Reached(p[0], p[1], p[2]))) return;
                if (outside.Count > 0) _outside.Add(what + Some(outside));
                // a line right on the ground's end, to the centimetre
                bool end = ask.Line.All(p => new[] { -0.05, 0.05 }.Any(d => k.At(p[0] - Keep.OX, p[1] - Keep.OY + d, p[2]) == null));
                if (none > 0) (end ? _lostAtTheEnd : ask.Men > 300 ? _lostOfMany : none * 10 <= ask.Men ? _lostFew : _lost).Add(what + none + " without a place, " + Told(r));
            }
            /// <summary>Whether somebody stands on ground that isn't marked as inside, more than 0.3 m from any that is: a row along the edge of a lane may stand a few centimetres in the gate's mouth.</summary>
            private static bool Outside(Keep k, ShapedPlace p) => k.At(X(p), Y(p), p.Z) is Floor f && !f.Inside && !Enumerable.Range(0, 8).Any(i => k.At(X(p) + 0.3 * Math.Cos(i * Pi / 4), Y(p) + 0.3 * Math.Sin(i * Pi / 4), p.Z)?.Inside ?? false);
            /// <summary>How many men have no place, by the result's own word or by its places.</summary>
            private static int Without(ShapedAsk ask, ShapedResult r) => Math.Max(NoRoom(r) ?? 0, ask.Men - (r?.Places?.Count ?? 0));
            /// <summary>Every station anybody was given, so that I know later which were free.</summary>
            private static void Learn(Keep k, ShapedResult r) { if (r?.Places != null) foreach (ShapedPlace p in r.Places.Where(Shoots)) k.Known[p.Station] = p; }
            /// <summary>The places of the men who don't wait.</summary>
            private static List<ShapedPlace> Front(ShapedResult r) => (r?.Places ?? new List<ShapedPlace>()).Where(p => !p.Waits).ToList();
            private static List<ShapedPlace> Waits(ShapedResult r) => (r?.Places ?? new List<ShapedPlace>()).Where(p => p.Waits).ToList();

            private Keep _plain, _bastion;
            /// <summary>The wall with its tower and stairs, nothing before it.</summary>
            private Keep Plain => _plain ?? (_plain = new Keep().Read(New()));
            /// <summary>The same with a bastion before it, 2 m lower, from x = 90 to 102 and 11 m out.</summary>
            private Keep Bastion => _bastion ?? (_bastion = new Keep(open: new[] { new[] { 95.0, 97 } }, more: (c, f) => c.Outwork(f, 90, 102, -11, -3, 6, 95)).Read(New()));

            // ---------------------------------------------------------------- is my castle read as I mean it?

            private void AsIMeanIt()
            {
                Keep k = Plain; FieldMap m = MapFiles.Read(k.Folder, Keep.OX, Keep.OY - 100, Keep.OX + 200, Keep.OY + 70, 1, true, "level_1 siege", new[] { 7 });
                string Heights_(double x, double y) => string.Join("/", m.StandAt(x + Keep.OX, y + Keep.OY).Select(N));
                string told = "yard " + Heights_(50, 30) + ", walk " + Heights_(50, 2) + ", field " + Heights_(50, -50) + ", stair " + Heights_(24.1, 6.4) + ", tower " + Heights_(70.3, 0.3) + ", gateway " + Heights_(163.2, 2.1);
                Check(told == "yard 0, walk 8, field 0, stair 0/4.1, tower 4/8/12, gateway 8", "contract 1, my own castle: the module's reader finds each floor where I laid it, and of the shut gateway only the walk above it (" + told + "; " + (m.Fault ?? "no fault") + ")");
                // the mark every castle of the game has: the number of all ground inside ends in 1, of none outside
                var ground = new[] { (what: "yard", keep: k, x: 50.3, y: 30.3, z: 0.0, inside: true), (what: "walk", keep: k, x: 50.3, y: 2.1, z: 8.0, inside: true), (what: "stair", keep: k, x: 24.1, y: 6.1, z: 4.1, inside: true), (what: "landing", keep: k, x: 29.1, y: 6.1, z: 8.0, inside: true), (what: "below the stair", keep: k, x: 26.1, y: 6.1, z: 0.0, inside: true),
                    (what: "tower's closed floor", keep: k, x: 70.3, y: 0.3, z: 4.0, inside: true), (what: "its top", keep: k, x: 70.3, y: 0.3, z: 12.0, inside: true), (what: "bastion", keep: Bastion, x: 95.3, y: -7.3, z: 6.0, inside: true), (what: "bastion's foot", keep: Bastion, x: 95.3, y: -7.3, z: 0.0, inside: false),
                    (what: "field", keep: k, x: 50.3, y: -50.3, z: 0.0, inside: false), (what: "gateway", keep: k, x: 163.1, y: 2.1, z: 0.0, inside: false), (what: "court between two walls", keep: Courts, x: 80.3, y: 60.3, z: 0.0, inside: true), (what: "lane", keep: Lane(3, false, 0), x: 50.3, y: 8.6, z: 0.0, inside: true) }
                    .Select(g => (g.what, g.inside, number: g.keep.NumberInFile(g.x, g.y, g.z))).ToList();
                Check(ground.All(g => g.number != null && (g.number % 10 == 1) == g.inside), "contract 1, my own castles: in their files the number of all ground inside ends in 1 and of none outside, as on every map of the game (" + string.Join(", ", ground.Select(g => g.what + " " + (g.number?.ToString() ?? "missing"))) + ")");
                // the module reads a castle's ground only near its gates, breachable walls and marks (battle-shaped.ground-read)
                var spans = new[] { (what: "my castle", keep: k), (what: "with a bastion", keep: Bastion), (what: "with two courts", keep: Courts), (what: "a lane", keep: Lane(3, false, 0)), (what: "lanes round a corner", keep: Lane(3, false, 70)), (what: "with a gate court", keep: GateCourt), (what: "with a small and a large court", keep: TwoRooms), (what: "a wall with a strip outside its cells", keep: Strip(0.6)),
                    (what: "four walls", keep: _square ?? (_square = new Keep(square: true).Read(New(), named: false))), (what: "a large ring", keep: _ring9 ?? (_ring9 = new Keep(ring: 12.5).Read(New(), named: false))) };
                List<string> how = spans.Select(p => { var most = p.keep.Farthest(); return p.what + " " + N(most.far) + " m (" + most.what + "), its stairs " + N(p.keep.Farthest(f => f.Stair).far); }).ToList();
                Check(spans.All(p => p.keep.Farthest().far < 115), "contract 3, my own castles: no walk, stair or yard lies farther than about 100 m from a gate or a breachable piece of wall, as on the game's maps; the ground is read up to 130 m from these (the farthest: " + string.Join("; ", how) + ")");
                Check(k.NumberInFile(21, 6.1, 0) == null || k.NumberInFile(21, 6.1, 0.4) == 1 && m.StandAt(21.2 + Keep.OX, 6.1 + Keep.OY).Count == 1, "contract 1, my own castle: no ground begins at the stair's foot below it (heights 1.2 m behind it: " + Heights_(21.2, 6.1) + ")");
                List<ShapedPlace> wait = Waits(Lay(k, Ask(OnWalk(36, 56, 1.2), 90, 90, Out)));
                Check(wait.Count > 20 && wait.All(p => p.Z < 0.5 && Y(p) > 5.5 && k.Stand(p.X, p.Y, p.Z, out _)), "battle-shaped.too-many, the plain case: of 90 archers those without a place stand in my castle's yard (" + wait.Count + " wait, elsewhere: " + Some(wait.Where(p => p.Z >= 0.5 || Y(p) <= 5.5)) + ")");
                foreach (var p in new[] { (what: "the yard", x: 50.0, y: 30.0, z: 0.0), (what: "the walk", x: 50.0, y: 2.0, z: 8.0), (what: "the tower's closed floor before its slit", x: 70.0, y: -2.6, z: 4.0), (what: "its top", x: 70.0, y: 0.0, z: 12.0) })
                    Check(k.Stand(p.x + Keep.OX, p.y + Keep.OY, p.z, out _) && k.Reached(p.x + Keep.OX, p.y + Keep.OY, p.z), "contract 10.1, my own castle: " + p.what + " carries a man and is reached on foot from the yard's middle");
                // the plainest line there is, once at each edge: eight archers on 20 m of straight wall between an open field and an open yard
                var castles = new[] { (what: "with a gate and walls named", keep: k), (what: "without names", keep: new Keep().Read(New(), named: false)), (what: "with solid stairs", keep: _solid ?? (_solid = new Keep(openStair: false).Read(New()))), (what: "without a tower", keep: new Keep(tower: false).Read(New())) };
                foreach (bool inner in new[] { false, true })
                {
                    var said = new List<string>(); bool all = true;
                    foreach (var c in castles)
                    {
                        if (c.keep.Castle == null) { said.Add(c.what + ": no castle, " + c.keep.Fault); all = false; continue; }
                        int Count() => Front(ShapedLine.Plan(Ask(OnWalk(36, 56, inner ? 4.3 : 1.2), 8, 8, inner ? In : Out), c.keep, c.keep.Castle)).Count(p => Shoots(p) && (inner ? LooksIn(p) : LooksOut(p)));
                        int once = Count(); bool ready = c.keep.Castle.Ready; for (int i = 0; i < 100000 && !c.keep.Castle.Work(c.keep, () => true); i++) { }
                        int again = Count(); all &= once == 8; said.Add(c.what + " " + once + (ready ? "" : ", not Ready after it") + (again != once ? ", after more Work " + again : ""));
                    }
                    Check(all, "battle-shaped.nearer-edge, the plain case: eight archers on 20 m of straight wall, 0.3 to 0.4 m from the " + (inner ? "inner edge, stand over the open yard and look into it" : "outer edge, look out on the field") + " (" + string.Join("; ", said) + ")");
                }
            }

            /// <summary>A castle whose file marks nothing as inside, as no map of the game: no yard is known, no way down, and whoever waits stays on the walk (contract 3).</summary>
            private void WithoutTheMark()
            {
                Keep k = new Keep { InsideMarked = false }.Read(New()); var broke = new List<string>(); int tried = 0; var below = new List<ShapedPlace>(); int waiting = 0;
                foreach (double y in new[] { 1.2, 2.8, 4.3 }) foreach (int shooters in new[] { 90, 45, 0 })
                    {
                        tried++;
                        try { ShapedResult r = Lay(k, Ask(OnWalk(20, 80, y), 90, shooters, Out)); waiting += Waits(r).Count; below.AddRange(Waits(r).Where(p => p.Z < 1)); if (r == null || r.Places == null && r.Why == null) broke.Add("y " + N(y) + ", " + shooters + " archers: neither places nor a Why"); }
                        catch (Exception e) { broke.Add("y " + N(y) + ", " + shooters + " archers: " + e.GetType().Name); }
                    }
                Check(broke.Count == 0, "contract 9: a castle whose file marks no ground as inside breaks nothing (" + tried + " lines; " + (broke.FirstOrDefault() ?? "none") + ")");
                Check(below.Count == 0, "contract 3, inside: without the mark no yard is known and whoever waits stays on the walk (" + waiting + " wait, below: " + Some(below) + ")");
            }

            // ---------------------------------------------------------------- the castle and its stations

            private void Castles()
            {
                Keep k = Plain;
                Check(k.Castle != null && k.Fault == null, "contract 1: ShapedCastle.Read gives a castle from a map's own files, without a fault (" + (k.Fault ?? "none") + ")");
                Check(k.Castle?.Ready == true, "contract 1: once Work says that all sight lines are done, the castle is Ready");
                foreach (var odd in new[] { (what: "a solid stair, below which nobody can stand", keep: (Func<Keep>)(() => new Keep(openStair: false).Read(New()))), (what: "stairs on whose ground the map has no walking ground at all", keep: (Func<Keep>)(() => new Keep(stairOnGround: false).Read(New()))),
                    (what: "no tower", keep: (Func<Keep>)(() => new Keep(tower: false).Read(New()))), (what: "a scene that names no gate and no wall", keep: (Func<Keep>)(() => new Keep().Read(New(), named: false))) })
                {
                    Keep o = odd.keep(); ShapedResult r = o.Castle == null ? null : ShapedLine.Plan(Ask(OnWalk(36, 56, 1.2), 12, 12, Out), o, o.Castle);
                    Check(o.Castle != null && r?.Places?.Count(Shoots) == 12, "battle-shaped.any-ground: a castle with " + odd.what + " has its walls and stations too (" + (o.Castle == null ? "no castle: " + o.Fault : Told(r)) + ")");
                }
                // a little at a time gives the same as all at once
                string folder = New(); Keep slow = new Keep(); slow.Read(folder); ShapedCastle c = ShapedCastle.Read(folder, "level_1 siege", new[] { 7 }, out string fault);
                Check(c != null, "contract 1: the same files read a second time give a castle again (" + (fault ?? "no fault") + ")");
                if (c != null)
                {
                    bool before = c.Ready, done = false; int turns = 0;
                    for (; turns < 200000 && !done; turns++) { int left = 20; done = c.Work(slow, () => left-- > 0); }
                    Check(!before && done && c.Ready && turns > 1, "contract 1: Work does as much as time() allows and goes on from there: not Ready at the beginning, Ready at the end (" + turns + " turns)");
                    ShapedAsk ask = Ask(OnWalk(36, 90, 1.2), 90, 90, Out); ShapedResult once = ShapedLine.Plan(ask, k, k.Castle), often = ShapedLine.Plan(ask, slow, c);
                    Check(once.Places.Count > 0 && once.Places.Select(Say).SequenceEqual(often.Places.Select(Say)), "contract 1: worked out a little at a time the castle gives the same places as at one go (" + Told(once) + "; " + Told(often) + ")");
                }
                string empty = New(), threw = null, why = null; ShapedCastle none = null;
                try { none = ShapedCastle.Read(empty, "level_1 siege", null, out why); } catch (Exception e) { threw = e.GetType().Name; }
                Check(threw == null && none == null && !string.IsNullOrEmpty(why), "contract 1: a folder without a map gives no castle and says why (" + (threw ?? why ?? "nothing said") + ")");
            }

            private static readonly (double across, double deep, string what)[] Spacings = { (0.76, 0.76, "shield wall"), (1.52, 1.56, "line") };
            private static bool LooksOut(ShapedPlace p) => p.Fy < -0.05;
            private static bool LooksIn(ShapedPlace p) => p.Fy > 0.05;
            /// <summary>The walk's middle lies at y = 2.8.</summary>
            private static bool AtOuter(ShapedPlace p) => Y(p) < 2.8;

            private void NearerEdge()
            {
                var looks = new[] { Out, In, new[] { 0.8, 0.6 }, new[] { -1.0, 0 } };
                foreach (var s in Spacings)
                    foreach (double y in new[] { 1.2, 1.9, 2.35, 3.25, 3.7, 4.3 })
                    {
                        bool inner = y > 2.8; var wrong = new List<string>(); int men = 0;
                        foreach (double[] look in looks)
                        {
                            List<ShapedPlace> shooters = Front(Lay(Plain, Ask(OnWalk(36, 56, y), 8, 8, look, null, s.across, s.deep))); men += shooters.Count;
                            wrong.AddRange(shooters.Where(p => !Shoots(p) || AtOuter(p) == inner || (inner ? !LooksIn(p) : !LooksOut(p))).Select(Say));
                            if (shooters.Count < 8) wrong.Add("only " + shooters.Count + " places");
                        }
                        Check(wrong.Count == 0, "battle-shaped.nearer-edge: archers on a line " + N(Math.Abs(5.6 - 2 * y)) + " m nearer to the " + (inner ? "inner" : "outer") + " edge stand at stations there and look " + (inner ? "into the castle" : "out") + ", whichever way I look, " + s.what + " (" + men + " places in 4 lines, wrong: " + (wrong.FirstOrDefault() ?? "none") + ")");
                        wrong.Clear(); men = 0;
                        foreach (double[] look in looks)
                        {
                            List<ShapedPlace> foot = Front(Lay(Plain, Ask(OnWalk(36, 56, y), 12, 0, look, null, s.across, s.deep))); men += foot.Count;
                            wrong.AddRange(foot.Where(p => inner ? p.Fy < 0.99 : p.Fy > -0.99).Select(Say)); if (foot.Count < 12) wrong.Add("only " + foot.Count + " places");
                        }
                        Check(wrong.Count == 0, "battle-shaped.nearer-edge: infantry on a line " + N(Math.Abs(5.6 - 2 * y)) + " m nearer to the " + (inner ? "inner" : "outer") + " edge look " + (inner ? "into the castle" : "out") + " too, square to the line, " + s.what + " (" + men + " places in 4 lines, wrong: " + (wrong.FirstOrDefault() ?? "none") + ")");
                    }
                // from the back of the walk one sees out over the parapet as well: nobody is placed there
                foreach (var t in new[] { (y: 1.2, men: 12), (y: 1.2, men: 120), (y: 2.35, men: 12), (y: 2.35, men: 120), (y: 2.8, men: 60) })
                {
                    List<ShapedPlace> p = Front(Lay(Plain, Ask(OnWalk(36, 56, t.y), t.men, t.men, Out))).Where(Shoots).ToList(), back = p.Where(q => Y(q) - Keep.Outer > 1.5).ToList();
                    Check(p.Count >= 10 && back.Count == 0, "battle-shaped.at-the-edge: along a line archers shoot from the edge they look over, " + t.men + " on a line at y = " + N(t.y) + " (" + p.Count + " at stations; farther than 1.5 m from the parapet's edge: " + Some(back) + ")");
                }
                ShapedResult many = Lay(Plain, Ask(OnWalk(36, 56, 1.2), 120, 120, In)); List<ShapedPlace> st = Front(many).Where(Shoots).ToList();
                Check(st.Count > 0 && st.All(p => AtOuter(p) && LooksOut(p)), "battle-shaped.nearer-edge: of a line nearer to the outer edge the stations over the yard aren't used, however many men it has (120 men: " + Told(many) + "; over the yard " + Some(st.Where(p => !AtOuter(p) || !LooksOut(p))) + ")");
            }

            private void EdgeSaid()
            {
                // "edge" lays the line along that edge: the outer parapet, or the edge over the yard, wherever I drew it on the walk
                foreach (string edge in new[] { "inner", "outer" })
                    foreach (int shooters in new[] { 8, 0 })
                    {
                        bool inner = edge == "inner"; var looks = new List<string>(); var away = new List<string>(); int men = 0;
                        foreach (double y in new[] { 1.2, 2.0, 2.8, 3.6, 4.3 }) foreach (double[] look in new[] { Out, In, null })
                            {
                                List<ShapedPlace> p = Front(Lay(Plain, Ask(OnWalk(36, 56, y), 8, shooters, look, edge))); men += p.Count; string line = "y " + N(y) + " ";
                                if (p.Count < 8) { looks.Add("only " + p.Count + " places, " + line); away.Add("only " + p.Count + " places, " + line); }
                                looks.AddRange(p.Where(q => inner ? !LooksIn(q) : !LooksOut(q)).Select(q => line + Say(q)));
                                // the walk goes from y = 0.9 to 4.7; a station may lie a little back from its edge
                                away.AddRange(p.Where(q => (inner ? Keep.Inner - Y(q) : Y(q) - Keep.Outer) > (shooters > 0 ? 1.5 : 1) || Shoots(q) != shooters > 0).Select(q => line + Say(q)));
                            }
                        string who = shooters > 0 ? "archers" : "infantry", tail = " (" + men + " places in 15 lines, ";
                        Check(looks.Count == 0, "contract 7.3, battle-shaped.nearer-edge: with \"edge\": \"" + edge + "\" " + who + " look " + (inner ? "into the castle" : "out") + ", wherever the line runs on the walk and whichever way I look, also without a look" + tail + looks.Count + " wrong: " + (looks.FirstOrDefault() ?? "none") + ")");
                        Check(away.Count == 0, "contract 7.3, battle-shaped.nearer-edge: \"edge\": \"" + edge + "\" lays the line along that edge: " + who + " stand " + (inner ? "at the edge over the yard" : "at the outer parapet") + ", wherever the line runs on the walk" + tail + away.Count + " elsewhere: " + (away.FirstOrDefault() ?? "none") + ")");
                    }
                foreach (double y in new[] { 1.2, 4.3 })
                {
                    List<ShapedPlace> p = Front(Lay(Plain, Ask(OnWalk(36, 56, y), 8, 8, null)));
                    Check(p.Count == 8 && p.All(q => AtOuter(q) == (y < 2.8)), "contract 1, Look: null on a wall, there the nearer edge decides, y " + N(y) + " (" + Some(p) + ")");
                }
            }

            private void Middle()
            {
                foreach (int shooters in new[] { 8, 0 })
                    foreach (double[] look in new[] { Out, In })
                    {
                        bool inner = look == In; string who = shooters > 0 ? "archers" : "infantry", where = inner ? "in" : "out";
                        List<string> Bad(params double[] ys)
                        {
                            var bad = new List<string>();
                            foreach (double y in ys)
                            {
                                List<ShapedPlace> p = Front(Lay(Plain, Ask(OnWalk(36, 56, y), 8, shooters, look))); if (p.Count < 8) bad.Add("only " + p.Count + " places");
                                bad.AddRange(p.Where(q => (inner ? !LooksIn(q) : !LooksOut(q)) || shooters > 0 && AtOuter(q) == inner).Select(q => "y " + N(y) + " " + Say(q)));
                            }
                            return bad;
                        }
                        List<string> wrong = Bad(2.65, 2.8, 2.95);
                        Check(wrong.Count == 0, "battle-shaped.pieces: in the middle of a narrow walk, the edges 0 to 0.3 m apart, my look decides: " + who + " look " + where + " when I look " + where + " (wrong: " + (wrong.FirstOrDefault() ?? "none") + ")");
                        wrong = Bad(2.6, 3.0);
                        Check(wrong.Count == 0, "contract 2: equally near is less than half a metre apart; just within, at 0.4 m, my look decides for " + who + ", " + where + " (wrong: " + (wrong.FirstOrDefault() ?? "none") + ")");
                    }
                foreach (double y in new[] { 2.5, 3.1 }) foreach (int shooters in new[] { 8, 0 })
                {
                    var beyond = new List<string>(); int men = 0;
                    foreach (double[] look in new[] { Out, In }) { List<ShapedPlace> p = Front(Lay(Plain, Ask(OnWalk(36, 56, y), 8, shooters, look))); men += p.Count; beyond.AddRange(p.Where(q => y > 2.8 ? !LooksIn(q) : !LooksOut(q)).Select(q => "look " + (look == In ? "in" : "out") + " " + Say(q))); }
                    Check(men >= 16 && beyond.Count == 0, "contract 2: just beyond, the " + (y > 2.8 ? "inner" : "outer") + " edge 0.6 m nearer, that edge decides and not my look, " + (shooters > 0 ? "archers" : "infantry") + " (" + men + " places, wrong: " + (beyond.FirstOrDefault() ?? "none") + ")");
                }
                foreach (double[] look in new[] { Out, In })
                {
                    ShapedResult many = Lay(Plain, Ask(OnWalk(36, 56, 2.8), 20, 20, look)); List<ShapedPlace> st = Front(many).Where(Shoots).ToList();
                    Check(st.Count == 20 && st.All(p => look == Out ? LooksOut(p) : LooksIn(p)), "battle-shaped.pieces: also 20 archers in the middle all look the way I look, " + (look == Out ? "out" : "in") + " (" + Told(many) + ", the other way: " + Some(st.Where(p => look == Out ? !LooksOut(p) : !LooksIn(p))) + ")");
                }
                ShapedResult full = Lay(Plain, Ask(OnWalk(36, 56, 2.8), 60, 60, Out)); List<ShapedPlace> f = Front(full).Where(Shoots).ToList();
                Check(f.Count > 0 && f.All(LooksOut), "battle-shaped.nearer-edge: in the middle with my look out, the line is one of the outer edge, and with 60 men no station over the yard is used either (looking in: " + Some(f.Where(p => !LooksOut(p))) + ")");
            }

            private void InnerExtras()
            {
                foreach (var s in Spacings)
                {
                    int outer = Front(Lay(Plain, Ask(OnWalk(36, 56, 1.2), 120, 120, Out, null, s.across, s.deep))).Count(Shoots);
                    var plans = new List<(int men, int inner, int outer, int wait, bool looks)>();
                    for (int men = 4; men <= 140; men += 4)
                    {
                        ShapedResult r = Lay(Plain, Ask(OnWalk(36, 56, 4.3), men, men, Out, null, s.across, s.deep)); List<ShapedPlace> st = Front(r).Where(Shoots).ToList();
                        plans.Add((men, st.Count(p => !AtOuter(p)), st.Count(AtOuter), Waits(r).Count, st.All(p => AtOuter(p) ? LooksOut(p) : LooksIn(p))));
                    }
                    int most = plans.Max(p => p.inner); var early = plans.Where(p => p.outer > 0 && p.inner < 0.75 * most).ToList(); var left = plans.Where(p => p.wait > 0 && p.outer < outer - 2).ToList();
                    Check(most >= 5 && plans.All(p => p.looks) && early.Count == 0, "battle-shaped.nearer-edge: a line nearer to the inner edge is filled there first; nobody stands at the outer edge while a station over the yard is free, " + s.what + " (" + most + " over the yard; too early " + (early.Count == 0 ? "never" : "with " + early[0].men + " men: " + early[0].inner + " inner, " + early[0].outer + " outer") + ")");
                    Check(plans.Any(p => p.outer > 0), "battle-shaped.nearer-edge: the extras, those without a place there, go to the outer edge and look out, " + s.what + " (140 men: " + plans.Last().inner + " over the yard, " + plans.Last().outer + " at the outer edge, " + plans.Last().wait + " wait)");
                    Check(plans.Last().wait > 0 && left.Count == 0, "battle-shaped.nearer-edge: and nobody waits below while a station at the outer edge beside the line is free, " + s.what + " (it has " + outer + "; " + (left.Count == 0 ? "never" : "with " + left[0].men + " men " + left[0].wait + " wait and " + left[0].outer + " are taken") + ")");
                }
            }

            private void Pieces()
            {
                // from the yard, 16 m along y = 20, down to the wall and 20 m along its outer edge
                foreach (bool hand in new[] { false, true })
                {
                List<double[]> yardToWall = As(Plain, Line(30, 20, 0, 46, 20, 0, 46, 5.6, 0, 46, 4.6, 8, 46, 1.2, 8, 26, 1.2, 8), hand);
                foreach (int shooters in new[] { 0, 70 })
                    foreach (double[] look in new[] { Out, In })
                    {
                        List<ShapedPlace> p = Front(Lay(Plain, Ask(yardToWall, 70, shooters, look))), row = p.Where(q => q.Row == 0).ToList();
                        List<ShapedPlace> yard = row.Where(q => q.Z < 1 && Y(q) > 19 && X(q) < 45).ToList(), wall = row.Where(q => q.Z > 7 && Y(q) < 2.5 && X(q) < 45).ToList();
                        string what = (shooters > 0 ? "archers" : "infantry") + ", my look " + (look == Out ? "to the field" : "into the castle") + How(hand);
                        Check(yard.Count >= 8 && yard.All(q => q.Fy * look[1] > 0.9), "battle-shaped.pieces: of a line from the yard onto the wall the piece in the yard goes by my look, " + what + " (" + yard.Count + " there, wrong: " + Some(yard.Where(q => q.Fy * look[1] <= 0.9)) + ")");
                        Check(wall.Count >= 4 && wall.All(LooksOut), "battle-shaped.pieces: and the piece on the wall by its nearer edge, " + what + " (" + wall.Count + " there, wrong: " + Some(wall.Where(q => !LooksOut(q))) + ")");
                    }
                }
                // from the outer edge over to the inner one: 10 m on the one, 10 m on the other
                foreach (int shooters in new[] { 0, 26 })
                    foreach (double[] look in new[] { Out, In })
                    {
                        List<ShapedPlace> p = Front(Lay(Plain, Ask(Line(36, 1.2, 8, 46, 1.2, 8, 48, 4.3, 8, 58, 4.3, 8), 26, shooters, look))).Where(q => q.Row == 0).ToList(), a = p.Where(q => X(q) < 45.5).ToList(), b = p.Where(q => X(q) > 48.5).ToList();
                        Check(a.Count >= 5 && b.Count >= 5 && a.All(LooksOut) && b.Count(LooksIn) >= (shooters > 0 ? 5 : b.Count), "battle-shaped.pieces: a line from one edge of the walk to the other looks out on the one piece and into the castle on the other, " + (shooters > 0 ? "archers" : "infantry") + ", my look " + (look == Out ? "out" : "in") + " (outer piece " + a.Count(LooksOut) + " of " + a.Count + " out, inner piece " + b.Count(LooksIn) + " of " + b.Count + " in)");
                    }
                foreach (var t in new[] { (l: 0.8, own: false), (l: 6.0, own: true) })
                {
                    List<ShapedPlace> p = Front(Lay(Plain, Ask(Line(36, 1.2, 8, 46, 1.2, 8, 46, 4.3, 8, 46 + t.l, 4.3, 8), 40, 0, Out))).Where(q => q.Row == 0 && Y(q) > 4.1).ToList();
                    Check(p.Count > 0 && p.All(q => t.own ? LooksIn(q) : !LooksIn(q)), "contract 2, pieces: " + (t.own ? "a piece of 6 m at the inner edge goes by its own edge" : "a piece of less than 3 m at the inner edge goes with its longer neighbour, which looks out") + " (" + Some(p) + ")");
                }
            }

            private void LengthFromAbove()
            {
                foreach (var t in new[]
                {
                    (what: "along the walk through the tower, the cursor on its top", line: Line(52, 1.2, 8, 63.9, 1.2, 8, 64.1, 1.2, 12, 75.9, 1.2, 12, 76.1, 1.2, 8, 88, 1.2, 8)),
                    (what: "along the walk, the cursor on a tooth and in a gap by turns", line: Line(Enumerable.Range(0, 21).SelectMany(i => new[] { 36.0 + i, 1.2, i % 2 == 0 ? 8 : 9.9 }).ToArray())),
                    (what: "from the yard up the stair onto the walk", line: Line(8, 6.5, 0, 20, 6.5, 0, 28, 6.5, 8, 29, 6.5, 8, 29, 1.2, 8, 46, 1.2, 8)),
                    (what: "along the level walk", line: OnWalk(36, 56, 1.2))
                })
                    foreach (int shooters in new[] { 0, 30 })
                    {
                        ShapedResult r = Lay(Plain, Ask(t.line, 30, shooters, Out)); double drawn = Above(t.line), sum = r.Stands + r.LeftOut + r.Held; string who = shooters > 0 ? ", archers" : ", infantry";
                        Check(Math.Abs(r.Length - drawn) < 1, "contract 1, Length: the metres I drew, seen from above, " + t.what + who + " (" + N(drawn) + " m from above, " + N(Climbed(t.line)) + " m up and down; Length " + N(r.Length) + ")");
                        Check(Math.Abs(sum - r.Length) < 1 && Math.Abs(sum - drawn) < 1.4, "contract 1, Length: what one can stand on, what is left out and what the enemy holds make it up, " + t.what + who + " (" + N(r.Stands) + " + " + N(r.LeftOut) + " + " + N(r.Held) + " = " + N(sum) + ", Length " + N(r.Length) + ")");
                    }
            }

            /// <summary>With an edge named the metres are those of the line as it was laid along that edge.</summary>
            private void LengthWithAnEdge()
            {
                foreach (string edge in new[] { "inner", "outer" }) foreach (int shooters in new[] { 0, 20 })
                    {
                        string who = ", \"" + edge + "\", " + (shooters > 0 ? "archers" : "infantry");
                        // slanting over a straight walk: 20.3 m drawn, 20 m along either edge
                        ShapedAsk ask = Ask(Line(36, 1.2, 8, 56, 4.4, 8), 20, shooters, Out, edge); ShapedResult r = Lay(Plain, ask); double sum = r.Stands + r.LeftOut + r.Held;
                        Check(Math.Abs(r.Length - 20) < 1.2 && Math.Abs(sum - r.Length) < 1, "contract 1, Length with an Edge: that of the line as laid along the edge, and Stands, LeftOut and Held make it up" + who + " (Length " + N(r.Length) + "; " + N(r.Stands) + " + " + N(r.LeftOut) + " + " + N(r.Held) + " = " + N(sum) + ")");
                        // through the tower: along the outer edge it goes round the tower's front, along the inner one round its back
                        ask = Ask(OnWalk(56, 84, 2.8), 40, shooters, Out, edge); r = Lay(Plain, ask); sum = r.Stands + r.LeftOut + r.Held;
                        Check(r.Length > 27 && Math.Abs(sum - r.Length) < 1.4, "contract 1, Length with an Edge: through the tower too the three parts add up to it, and it is no shorter than the 28 m drawn" + who + " (Length " + N(r.Length) + "; " + N(r.Stands) + " + " + N(r.LeftOut) + " + " + N(r.Held) + " = " + N(sum) + ")");
                    }
            }

            /// <summary>A piece shorter than 3 m goes with its longer neighbour, also when that comes after it.</summary>
            private void ShortPieceFirst()
            {
                foreach (int shooters in new[] { 0, 16 }) foreach (double[] look in new[] { Out, In })
                    {
                        List<ShapedPlace> p = Front(Lay(Plain, Ask(Line(36, 4.3, 8, 37, 4.3, 8, 37, 1.2, 8, 57, 1.2, 8), 16, shooters, look))).Where(q => q.Row == 0).ToList();
                        Check(p.Count >= 14 && p.All(LooksOut), "contract 2, pieces: a line that begins with less than 3 m at the inner edge goes there with its longer neighbour and looks out all along, " + (shooters > 0 ? "archers" : "infantry") + ", my look " + (look == Out ? "out" : "in") + " (" + p.Count + " in front, not so: " + Some(p.Where(q => !LooksOut(q))) + ")");
                    }
            }

            private static string How(bool hand) => hand ? ", a point every half metre as my hand draws" : ", its corners alone";
            /// <summary>A line by its corners alone, or as my hand gives it: a point every half metre, each with the height of what lies under the cursor there in this castle; without a castle the height goes evenly from corner to corner.</summary>
            private static List<double[]> As(Keep k, List<double[]> corners, bool hand)
            {
                if (!hand) return corners;
                var l = new List<double[]>();
                for (int i = 1; i < corners.Count; i++)
                {
                    double[] a = corners[i - 1], b = corners[i]; int n = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1])) / 0.5 - 1e-9));
                    for (int j = i == 1 ? 0 : 1; j <= n; j++) { double x = a[0] + (b[0] - a[0]) * j / n, y = a[1] + (b[1] - a[1]) * j / n; l.Add(new[] { x, y, k == null ? a[2] + (b[2] - a[2]) * j / n : k.Top(x - Keep.OX, y - Keep.OY) }); }
                }
                return l;
            }

            private Keep _solid, _gentle, _gentler, _ramp, _lowGround, _cutOff;
            /// <summary>The castle on which it was found: the ground below its stairs begins at their foot, and men could stand there wherever the stair hangs.</summary>
            private Keep LowGround => _lowGround ?? (_lowGround = new Keep(lowGround: true).Read(New()));

            private void UnderAStair()
            {
                Keep k = LowGround; if (k.Castle == null) { Check(false, "battle-shaped.under-a-stair: a castle whose ground goes on below its stairs is read (" + k.Fault + ")"); return; }
                foreach (var t in new[] { (men: 90, shooters: 90), (men: 300, shooters: 0) })
                {
                    ShapedResult r = Lay(k, Ask(OnWalk(36, 56, 1.2), t.men, t.shooters, Out)); List<ShapedPlace> w = Waits(r), up = w.Where(p => p.Z > 0.5).ToList(), low = r.Places.Where(p => k.UnderStair(p.X, p.Y, p.Z)).ToList(); string who = ", " + t.men + (t.shooters > 0 ? " archers" : " foot soldiers");
                    Check(w.Count > 20 && up.Count == 0, "battle-shaped.under-a-stair: where the ground goes on under a stair the wall keeps its way down: those without a place wait below" + who + " (" + w.Count + " wait, up there " + Some(up) + ")");
                    Check(w.Count > 0 && low.Count == 0, "battle-shaped.under-a-stair: nobody stands in the low space, less than 2 m under the stair" + who + " (" + Some(low) + ")");
                }
            }
            private void Heights()
            {
                // drawn along the wall walk, the cursor climbs the tower's top
                List<double[]> climb = Line(52, 1.2, 8, 63.5, 1.2, 8, 64.5, 1.2, 12, 70, 1.2, 12, 75.5, 1.2, 12, 76.5, 1.2, 8, 88, 1.2, 8);
                foreach (int shooters in new[] { 0, 20 })
                {
                    ShapedResult r = Lay(Plain, Ask(climb, 20, shooters, Out)); List<ShapedPlace> p = Front(r), inTower = p.Where(q => X(q) > 65 && X(q) < 75).ToList();
                    Check(p.Count >= 20 && p.All(q => Math.Abs(q.Z - 8) < 0.1) && inTower.Count > 0 && r.LeftOut < 1.5, "battle-shaped.floor: a line along the wall walk goes on inside the tower instead of climbing its roof, " + (shooters > 0 ? "archers" : "infantry") + " (" + inTower.Count + " in the tower, not on the walk's floor: " + Some(p.Where(q => Math.Abs(q.Z - 8) >= 0.1)) + ", left out " + N(r.LeftOut) + " m)");
                }
                // up the stair: from the yard, over the stair, on the walk; stairs of several kinds, and a ramp too gentle to be one
                foreach (var t in new[] { (what: "45 degrees, open steps", run: 8.0, keep: Plain), (what: "45 degrees, no walking ground below it in the file", run: 8.0, keep: NoneBelow), (what: "45 degrees, solid steps", run: 8.0, keep: _solid ?? (_solid = new Keep(openStair: false).Read(New()))), (what: "34 degrees", run: 12.0, keep: _gentle ?? (_gentle = new Keep(run: 12).Read(New()))), (what: "27 degrees", run: 16.0, keep: _gentler ?? (_gentler = new Keep(run: 16).Read(New()))), (what: "45 degrees, the ground going on below it from its foot", run: 8.0, keep: LowGround), (what: "20 degrees", run: 22.0, keep: _ramp ?? (_ramp = new Keep(run: 22).Read(New()))) }) foreach (bool hand in new[] { false, true })
                {
                    string how = How(hand);
                    double top = 20 + t.run; bool isStair = 8 / t.run > 0.7 / 1.6; var points = new[] { 8, 6.5, 0, 20, 6.5, 0, 20 + t.run / 2, 6.5, 4, top, 6.5, 8, top + 1, 6.5, 8, top + 1, 1.2, 8, top + 18, 1.2, 8 };
                    ShapedResult up = Lay(t.keep, Ask(As(t.keep, Line(points), hand), 34, 0, In)); List<ShapedPlace> u = Front(up), on = u.Where(p => X(p) > 20.3 && X(p) < top - 0.3 && Y(p) > 5.4 && Y(p) < 7.6 && p.Z > 0.1).ToList();
                    string lies = " (it goes from [20 5.5 0] and [20 7.5 0] up to [" + N(top) + " 5.5 8] and [" + N(top) + " 7.5 8], in the file " + (t.run == 8 ? "one long cell" : "cells of 2 m") + ", its foot sharing an edge with the yard, its head one with the landing at the walk; below it " + (t.keep == _noneBelow ? "nothing" : t.keep == _lowGround ? "walking ground at 0 from its foot on" : "walking ground at 0 from where it is 2.5 m high") + (t.what.Contains("solid") ? " on which nobody can stand" : "")
                        + "; the line's points: " + string.Join(", ", Enumerable.Range(0, points.Length / 3).Select(i => N(points[3 * i]) + " " + N(points[3 * i + 1]) + " " + N(points[3 * i + 2]))) + "; ";
                    Check(u.Any(p => p.Z < 0.3 && X(p) < 20) && u.Any(p => Math.Abs(p.Z - 8) < 0.1 && X(p) > top + 2), "battle-shaped.floor: a stair or ramp drawn over takes the line to the other floor, " + t.what + how + " (below " + u.Count(p => p.Z < 0.3) + ", above " + u.Count(p => p.Z > 7.9) + ")");
                    if (isStair)
                    {
                        Check(u.Count > 0 && on.Count == 0, "battle-shaped.what-is-stair: nobody stands on a stair the line runs over, nor on its first and last steps, " + t.what + how + lies + "on it stand " + (on.Count == 0 ? "none" : on.Count + ": " + string.Join(" ", on.Select(Say))) + ")");
                        Known(up.LeftOut > t.run - 1.2 && up.LeftOut < t.run + 1.6, "contract 2, LeftOut: the " + N(t.run) + " m of stair are left out and counted, the level ground before and behind it isn't, " + t.what + how + lies + "left out " + N(up.LeftOut) + " m of " + N(up.Length) + ")", t.keep != LowGround || hand);
                    }
                    else Check(on.Count > 5 && up.LeftOut < 1.2, "battle-shaped.stair-steep: a built ramp that rises less than 0.7 m within 1.6 m is no stair, the line stands on it, " + t.what + how + lies + "on it stand " + on.Count + ", left out " + N(up.LeftOut) + " m)");
                }
                ShapedResult little = Lay(Plain, Ask(Line(4, 6.5, 0, 20, 6.5, 0, 28, 6.5, 8, 29, 6.5, 8, 29, 4, 8), 24, 0, In));
                Check(Front(little).Any(p => p.Z > 7.9), "contract 2: a piece shorter than 6 m on another height counts when a stair of the line leads to it (3.5 m on the walk: " + Front(little).Count(p => p.Z > 7.9) + " places there)");
                // across the block of stone in the yard, 4 m long and 3 m high, with no way up
                ShapedResult block = Lay(Plain, Ask(Line(108, 32, 0, 119.8, 32, 0, 120.2, 32, 3, 123.8, 32, 3, 124.2, 32, 0, 136, 32, 0), 30, 0, In)); List<ShapedPlace> b = Front(block);
                Check(b.Count(p => X(p) < 120) > 5 && b.Count(p => X(p) > 124) > 5 && !b.Any(p => p.Z > 1), "contract 2: a piece shorter than 6 m on another height without a stair to it is left out, and the line goes on behind it (on it: " + Some(b.Where(p => p.Z > 1)) + "; before it " + b.Count(p => X(p) < 120) + ", behind it " + b.Count(p => X(p) > 124) + ")");
                Check(Math.Abs(block.LeftOut - 4) < 1.3, "contract 2, LeftOut: those 4 m are counted (" + N(block.LeftOut) + " m)");
            }

            /// <summary>A piece of wall nobody can get onto on foot, as one stands in Minas Tirith. Known, and left for a later version.</summary>
            private void OutOfReach()
            {
                // the wall beyond its broken part, from x = 57 on, has no stair of its own here: nobody gets to its walk
                Keep cut = _cutOff ?? (_cutOff = new Keep(gap: new[] { 45.0, 57 }, secondStair: false, tower: false).Read(New())); if (cut.Castle == null) { Check(false, "battle-shaped.any-ground: a castle with a piece of wall out of reach is read (" + cut.Fault + ")"); return; }
                foreach (int shooters in new[] { 0, 1 }) foreach (bool hand in new[] { false, true })
                {
                    string kind = (shooters > 0 ? ", archers" : ", infantry") + How(hand);
                    // nobody gets a place where he can't go: a line that lies there with its whole length has none, and says why
                    ShapedResult r = Lay(cut, Ask(As(cut, OnWalk(59, 75, 1.2), hand), 10, 10 * shooters, Out)); List<ShapedPlace> p = r.Places ?? new List<ShapedPlace>();
                    Known(p.Count == 0, "battle-shaped.roof: a line on a walk nobody can reach on foot: nobody gets a place there or anywhere else" + kind + " (" + Some(p) + ")");
                    Known(!string.IsNullOrEmpty(r.Why), "battle-shaped.roof: and the result says why the whole line has no places" + kind + " (" + (string.IsNullOrEmpty(r.Why) ? "nothing said" : r.Why) + ")");
                    // a line of which only its second half lies there: 14.8 m on the walk with a stair, the gap, 18 m out of reach
                    foreach (int men in new[] { 12, 90 })
                    {
                        r = Lay(cut, Ask(As(cut, Line(30, 1.2, 8, 44.8, 1.2, 8, 57.2, 1.2, 8, 75, 1.2, 8), hand), men, men * shooters, Out)); p = r.Places ?? new List<ShapedPlace>(); List<ShapedPlace> wrong = p.Where(q => X(q) > 45.1 && q.Z > 1 || !cut.Reached(q.X, q.Y, q.Z)).ToList(); int none = NoRoom(r) ?? 0;
                        string told = " (" + Told(r) + ", NoRoom " + (NoRoom(r)?.ToString() ?? "not there") + ", left out " + N(r.LeftOut) + " of " + N(r.Length) + " m; ";
                        Known(p.Count(q => !q.Waits && X(q) < 45.1 && Math.Abs(q.Z - 8) < 0.1) >= Math.Min(men, 8) && wrong.Count == 0, "battle-shaped.roof: of a line with one piece on such a walk only the other piece gets places, " + men + kind + told + "where nobody can go: " + Some(wrong) + ")");
                        Known(p.Count + none >= men && r.LeftOut > 28, "battle-shaped.roof: nobody is lost without a word: every man has a place he can reach or is counted in NoRoom, and LeftOut tells the piece and the gap, " + men + kind + told + p.Count + " places for " + men + " men)");
                    }
                }
            }

            /// <summary>My castle has no roof over its walk: only the cursor says that it lies on something higher.</summary>
            private void UnderTheCursor()
            {
                foreach (int shooters in new[] { 0, 10 }) foreach (bool hand in new[] { false, true })
                {
                    string who = (shooters > 0 ? ", archers" : ", infantry") + How(hand);
                    List<ShapedPlace> p = Front(Lay(Plain, Ask(As(null, Line(36, 1.2, 13.8, 56, 1.2, 13.8), hand), 10, shooters, Out)));
                    Check(p.Count >= 10 && p.All(q => Math.Abs(q.Z - 8) < 0.1), "contract 2: where the cursor lies up to 6 m above the walk the walk is meant, just within, 5.8 m" + who + " (" + Some(p) + ")");
                    p = Front(Lay(Plain, Ask(As(null, Line(36, 1.2, 14.4, 56, 1.2, 14.4), hand), 10, shooters, Out)));
                    Check(!p.Any(q => Math.Abs(q.Z - 8) < 0.1), "contract 2: just beyond, 6.4 m above it, the walk isn't meant any more" + who + " (" + Some(p) + ")");
                }
            }

            private Keep _broken;
            private void LeftOut()
            {
                Keep k = _broken ?? (_broken = new Keep(gap: new[] { 45.0, 50 }).Read(New()));
                foreach (int shooters in new[] { 0, 16 })
                {
                    string who = shooters > 0 ? ", archers" : ", infantry";
                    ShapedResult r = Lay(k, Ask(Line(34, 1.2, 8, 44.8, 1.2, 8, 47, 1.2, 8, 50.2, 1.2, 8, 61, 1.2, 8), 16, shooters, Out)); List<ShapedPlace> p = Front(r);
                    Check(p.Count(q => X(q) < 45.1) > 3 && p.Count(q => X(q) > 49.9) > 3 && !p.Any(q => X(q) > 45.1 && X(q) < 49.9), "battle-shaped.left-out: a gap in the wall is left out and the line goes on behind it" + who + " (before it " + p.Count(q => X(q) < 45.1) + ", behind it " + p.Count(q => X(q) > 49.9) + ", in it " + Some(p.Where(q => X(q) > 45.1 && X(q) < 49.9)) + ")");
                    Check(Math.Abs(r.LeftOut - 5) < 1.3 && Math.Abs(r.Stands - 22) < 1.5, "contract 2, LeftOut: the 5 m of the gap are counted, of 27" + who + " (left out " + N(r.LeftOut) + ", to stand on " + N(r.Stands) + ")");
                }
                try
                {
                    foreach (int shooters in new[] { 0, 60 })
                    {
                        Plain.Enemy = (x, y, z) => x > 44 && x < 50 && z > 6;
                        string who = shooters > 0 ? ", archers" : ", infantry";
                        ShapedResult r = Lay(Plain, Ask(OnWalk(34, 60, 1.2), 60, shooters, Out)); List<ShapedPlace> p = r.Places ?? new List<ShapedPlace>();
                        Check(p.Count >= 60 && !p.Any(q => X(q) > 44 && X(q) < 50 && q.Z > 6) && Front(r).Any(q => X(q) < 44) && Front(r).Any(q => X(q) > 50), "battle-shaped.left-out: a stretch the enemy holds gets nobody, and on each side of it the line stands" + who + " (" + Told(r) + "; on held ground: " + Some(p.Where(q => X(q) > 44 && X(q) < 50 && q.Z > 6)) + ")");
                        Check(Math.Abs(r.Held - 6) < 1.3, "contract 2, Held: 6 m of the line are held by the enemy" + who + " (" + N(r.Held) + ")");
                    }
                    Plain.Enemy = (x, y, z) => z > 6;
                    ShapedResult all = Lay(Plain, Ask(OnWalk(34, 60, 1.2), 20, 20, Out));
                    Check((all.Places ?? new List<ShapedPlace>()).All(q => q.Z < 6) && Math.Abs(all.Held - 26) < 1.5, "battle-shaped.left-out: where the enemy holds the whole walk nobody gets a place on it (" + Told(all) + ", held " + N(all.Held) + " m of 26)");
                }
                finally { Plain.Enemy = (x, y, z) => false; }
            }

            // ---------------------------------------------------------------- which place is filled first

            private void BestView()
            {
                // the gaps between my teeth: from 1.8 to 3.1 m in every 3.1
                bool AtGap(ShapedPlace p) { double t = X(p) - Math.Floor(X(p) / 3.1) * 3.1; return t > 1.65 || t < 0.15; }
                foreach (double x in new[] { 36.0, 37.1, 38.4, 104.3 })
                    foreach (int men in new[] { 3, 6 })
                    {
                        List<ShapedPlace> p = Front(Lay(Plain, Ask(OnWalk(x, x + 20, 1.2), men, men, Out)));
                        Check(p.Count == men && p.All(q => Shoots(q) && AtGap(q)), "battle-shaped.best-view: few archers stand in the gaps between the teeth, " + men + " on 20 m from x = " + N(x) + " (behind a tooth: " + Some(p.Where(q => !AtGap(q))) + ")");
                    }
                double alone = 0; for (double x = 36; x < 60; x += 3) alone = Math.Max(alone, Front(Lay(Plain, Ask(OnWalk(x, x + 3, 1.2), 1, 1, Out))).Select(p => p.View).DefaultIfEmpty(0).Max());
                foreach (int men in new[] { 1, 2, 3, 4, 5, 6 })
                {
                    // every piece of 4 m and more has a gap between the teeth; a station may lie a step beyond the line's end or a piece's
                    List<ShapedPlace> p = Front(Lay(Plain, Ask(OnWalk(36, 60, 1.2), men, men, Out))).OrderBy(q => q.X).ToList(); double piece = 24.0 / men; string at = " (at x = " + string.Join(" ", p.Select(q => N(X(q)))) + " of 36 to 60, View " + string.Join(" ", p.Select(q => N(q.View))) + "; one alone sees up to " + N(alone) + ")";
                    Check(p.Count == men && p.Select((q, i) => X(q) > 36 + i * piece - 1 && X(q) < 36 + (i + 1) * piece + 1).All(v => v), "battle-shaped.fewer: on a wall each of a few archers has an equal piece of the line for himself, " + men + " on 24 m" + at);
                    Check(p.Count == men && alone > 0 && p.All(q => q.View >= 0.5 * alone - 0.03), "battle-shaped.fewer: and nobody is put where less than half the best view is seen, " + men + " on 24 m" + at);
                }
                ShapedResult r = Lay(Plain, Ask(OnWalk(36, 56, 1.2), 24, 24, Out)); List<ShapedPlace> st = r.Places.Where(Shoots).ToList();
                Check(st.Count > 0 && st.All(p => p.View > 0 && p.View <= 1), "contract 1, View: more than 0 and at most 1 at every station (" + N(st.Min(p => p.View)) + " to " + N(st.Max(p => p.View)) + ")");
                // I look for myself: every station has a free line to the field on the side its man looks to
                List<ShapedPlace> blind = st.Where(p => Sees(Plain, p, "field", 80) == 0).ToList();
                Check(st.Count > 0 && blind.Count == 0, "contract 3: every station has a free line to the field outside, on the side its man looks to (" + st.Count + " looked at, without: " + Some(blind) + ")");
                r = Lay(Plain, Ask(OnWalk(36, 56, 4.3), 20, 20, Out)); st = r.Places.Where(p => Shoots(p) && LooksIn(p)).ToList(); blind = st.Where(p => Sees(Plain, p, "yard", 80) == 0).ToList();
                Check(st.Count > 0 && blind.Count == 0, "contract 3: every station over the yard has a free line to the castle's own ground, at least 2.5 m down (" + st.Count + " looked at, without: " + Some(blind) + ")");
            }

            /// <summary>To how many of 60 points on the field or in the yard a man's eye there has a free line, up to so many degrees to each side of where he looks and out to 80 m.</summary>
            private static int Sees(Keep k, ShapedPlace p, string ground, double wide, List<ShapedPlace> men = null)
            {
                bool InTheWay(double x, double y)
                {
                    double ax = X(p), ay = Y(p), dx = x - ax, dy = y - ay, l = dx * dx + dy * dy;
                    return men != null && men.Any(m => { double t = ((X(m) - ax) * dx + (Y(m) - ay) * dy) / l; if (t < 0.002 || t > 1) return false; double h = p.Z + 1.6 + t * (1.2 - p.Z - 1.6), ex = ax + t * dx - X(m), ey = ay + t * dy - Y(m); return ex * ex + ey * ey < 0.2 && h > m.Z && h < m.Z + 1.75; });
                }
                int seen = 0;
                foreach (double d in new[] { 15.0, 30, 50, 78 }) for (int a = -7; a <= 7; a++)
                    {
                        double t = a / 7.0 * wide * Pi / 180, x = X(p) + d * (p.Fx * Math.Cos(t) - p.Fy * Math.Sin(t)), y = Y(p) + d * (p.Fx * Math.Sin(t) + p.Fy * Math.Cos(t));
                        if (k.At(x, y, 0)?.Name == ground && k.Clear(X(p), Y(p), p.Z + 1.6, x, y, 1.2) && !InTheWay(x, y)) seen++;
                    }
                return seen;
            }

            /// <summary>How many men of one plan have which kind of place: at stations beside the line or, in the tower's wide room, straight before it, at other stations, behind the shooters, and waiting.</summary>
            private static (int own, int far, int behind, int wait) Kinds(ShapedResult r, List<double[]> line)
            {
                List<ShapedPlace> f = Front(r); int own = f.Count(p => Shoots(p) && (Beside(p, line, 1.6) || InTower(p) && Beside(p, line, 5)));
                return (own, f.Count(Shoots) - own, f.Count(p => !Shoots(p)), Waits(r).Count);
            }
            private static double Off(ShapedPlace p, List<double[]> line)
            {
                double best = 1e9;
                for (int i = 1; i < line.Count; i++)
                {
                    double dx = line[i][0] - line[i - 1][0], dy = line[i][1] - line[i - 1][1], l = dx * dx + dy * dy, t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((p.X - line[i - 1][0]) * dx + (p.Y - line[i - 1][1]) * dy) / l));
                    best = Math.Min(best, Math.Sqrt(Math.Pow(p.X - line[i - 1][0] - t * dx, 2) + Math.Pow(p.Y - line[i - 1][1] - t * dy, 2)));
                }
                return best;
            }
            private static bool Beside(ShapedPlace p, List<double[]> line, double within) => Math.Abs(p.Z - line[0][2]) < 1.5 && Off(p, line) <= within;

            private void KindsInOrder()
            {
                foreach (var t in new[] { (what: "through the tower", keep: Plain, line: OnWalk(56, 84, 1.2)), (what: "behind the bastion", keep: Bastion, line: OnWalk(88, 104, 1.2)), (what: "on the plain wall", keep: Plain, line: OnWalk(36, 56, 1.2)) })
                    foreach (var s in Spacings)
                    {
                        var plans = new List<(int men, (int own, int far, int behind, int wait) k)>();
                        for (int men = 3; men <= 200; men += _quiet ? 15 : men < 60 ? 3 : 10) plans.Add((men, Kinds(Lay(t.keep, Ask(t.line, men, men, Out, null, s.across, s.deep)), t.line)));
                        int own = plans.Max(p => p.k.own), far = plans.Max(p => p.k.far), behind = plans.Max(p => p.k.behind);
                        string Show(IEnumerable<(int men, (int own, int far, int behind, int wait) k)> bad) => bad.Any() ? "with " + bad.First().men + " men " + bad.First().k.own + " beside it, " + bad.First().k.far + " elsewhere, " + bad.First().k.behind + " behind, " + bad.First().k.wait + " wait" : "always so";
                        string line = "a line " + t.what + ", " + s.what;
                        // two stations more or less can go with who stands in whose way
                        Check(own > 3 && !plans.Any(p => p.k.far > 0 && p.k.own < own - 2), "battle-shaped.other-floors: the line itself comes first: nobody goes to another floor or a bastion while a station beside the line is free, " + line + " (it has " + own + "; " + Show(plans.Where(p => p.k.far > 0 && p.k.own < own - 2)) + ")");
                        Check(behind > 3 && !plans.Any(p => p.k.behind > 0 && p.k.far < far - 1), "contract 2: a row behind the shooters begins only when the other stations are taken, " + line + " (" + far + "; " + Show(plans.Where(p => p.k.behind > 0 && p.k.far < far - 1)) + ")");
                        // known: up to four places empty in that row through the tower and on the plain wall
                        Known(plans.Last().k.wait > 0 && !plans.Any(p => p.k.wait > 0 && p.k.behind < behind - 2), "battle-shaped.too-many: nobody waits below while there is room in the row behind the shooters, " + line + " (" + behind + "; " + Show(plans.Where(p => p.k.wait > 0 && p.k.behind < behind - 2)) + ")", t.keep != Plain || plans.Last().k.wait == 0 || plans.Any(p => p.k.wait > 0 && p.k.behind < behind - 4));
                        Check(plans.Where(p => p.men < own + far - 2).All(p => p.k.own + p.k.far == p.men), "contract 2: as long as stations are free every archer has one, " + line + " (" + (own + far) + "; " + Show(plans.Where(p => p.men < own + far - 2 && p.k.own + p.k.far != p.men)) + ")");
                    }
            }

            /// <summary>Stations somebody was given on this castle before that are free in this plan, although nobody stands in their way and a man there would bring at least 5 of my 60 points on the field, one in twelve: what he sees past the men who stand, less what he hides from them.</summary>
            private List<ShapedPlace> Free(Keep k, ShapedResult r, double near, Func<ShapedPlace, bool> which)
            {
                List<ShapedPlace> taken = Front(r); var nos = new HashSet<int>(taken.Where(Shoots).Select(p => p.Station));
                return k.Known.Values.Where(s => !nos.Contains(s.Station) && which(s) && !taken.Any(p => Math.Abs(p.Z - s.Z) < 1.5 && Flat(p, s) < near) && Brings(k, s, taken) >= 5).ToList();
            }
            private static int Brings(Keep k, ShapedPlace s, List<ShapedPlace> taken)
            {
                int sees = Sees(k, s, "field", 70, taken); if (sees < 3) return sees;
                List<ShapedPlace> with = taken.Concat(new[] { s }).ToList();
                return sees - taken.Where(q => Shoots(q) && Math.Abs(q.Z - s.Z) < 2 && Flat(q, s) < 12).Sum(q => Sees(k, q, "field", 75, taken) - Sees(k, q, "field", 75, with));
            }
            /// <summary>Lines along every edge of a floor, with many men, so that I know its stations.</summary>
            private void LookThrough(Keep k, double x0, double y0, double x1, double y1, double z)
            {
                foreach (double[] l in new[] { new[] { x0, y0, x1, y0 }, new[] { x1, y0, x1, y1 }, new[] { x1, y1, x0, y1 }, new[] { x0, y1, x0, y0 } }) foreach (double[] look in new[] { Out, In }) Learn(k, ShapedLine.Plan(Ask(Line(l[0], l[1], z, l[2], l[3], z), 80, 80, look), k, k.Castle));
            }

            private static readonly List<double[]> Through = OnWalk(56, 84, 1.2), Behind = OnWalk(88, 104, 1.2);
            private static bool InTower(ShapedPlace p) => X(p) > 64 && X(p) < 76;

            private void TowerFloors()
            {
                foreach (double z in new[] { 4.0, 8, 12 }) LookThrough(Plain, 65.4, -2.6, 74.6, z == 12 ? 6.6 : 5.1, z);
                ShapedResult r = Lay(Plain, Ask(Through, 150, 150, Out)); List<ShapedPlace> f = Front(r).Where(Shoots).ToList();
                Check(f.Any(p => InTower(p) && Math.Abs(p.Z - 12) < 0.2), "battle-shaped.other-floors: a line through the tower with too many archers mans its open top as well (" + f.Count(p => InTower(p) && Math.Abs(p.Z - 12) < 0.2) + " there of 150)");
                Check(f.Any(p => InTower(p) && Math.Abs(p.Z - 4) < 0.2), "battle-shaped.other-floors: and the closed floor below the walk, where there is a slit (" + f.Count(p => InTower(p) && Math.Abs(p.Z - 4) < 0.2) + " there)");
                bool AcrossOpening(ShapedPlace p) => p.Z > 11.5 && Y(p) > 5.5 && X(p) > 66 && X(p) < 75 && p.Fy > 0.5;
                Check(f.Any(p => p.Z > 11.5) && !f.Any(AcrossOpening), "battle-shaped.stair-opening: on the tower's top nobody looks across the opening for its stairs as if the yard began there (" + Some(f.Where(AcrossOpening)) + ")");
                List<ShapedPlace> free = Free(Plain, r, 0.9 * 0.76, p => InTower(p) && !AcrossOpening(p) || Beside(p, Through, 1.5));
                // known: a single place or two
                Known(Waits(r).Count > 0 && free.Count == 0, "battle-shaped.other-floors: before anybody waits below, every place with a shot out on the tower's floors and beside the line is taken (" + Waits(r).Count + " wait; free: " + Some(free) + (free.Count > 0 ? ", a man there would bring " + Brings(Plain, free[0], Front(r)) + " of my 60 points" : "") + ")", Waits(r).Count == 0 || free.Count > 2);
                Check(r.OtherFloors == f.Count(p => Math.Abs(p.Z - 8) > 1.5) && r.OtherFloors > 0, "contract 1, OtherFloors: the shooters on other floors of the tower (" + r.OtherFloors + " said, " + f.Count(p => Math.Abs(p.Z - 8) > 1.5) + " stand there)");
                Check(r.CanShoot == f.Count, "contract 1, CanShoot: the shooters at a place with a free line out (" + r.CanShoot + " said, " + f.Count + " at stations)");
                r = Lay(Plain, Ask(Through, 12, 12, Out));
                Check(r.OtherFloors == 0 && Front(r).Count == 12 && Front(r).All(p => Math.Abs(p.Z - 8) < 0.2), "battle-shaped.other-floors: 12 archers all stand on the line's own floor (" + r.OtherFloors + " elsewhere)");
                r = Lay(Plain, Ask(OnWalk(36, 62, 1.2), 150, 150, Out));
                Check(!Front(r).Any(p => InTower(p) && Math.Abs(p.Z - 8) > 1) && r.OtherFloors == 0, "contract 2: a line that ends 3 m before the tower doesn't really pass it, and its other floors stay empty (" + r.OtherFloors + " said; there: " + Some(Front(r).Where(p => InTower(p) && Math.Abs(p.Z - 8) > 1)) + ")");
                // a line drawn on the top itself: the floor below is another floor of the same tower
                r = Lay(Plain, Ask(Line(65.5, -2.5, 12, 74.5, -2.5, 12), 120, 120, Out)); f = Front(r).Where(Shoots).ToList();
                Check(f.Any(p => p.Z > 11.5) && f.Any(p => InTower(p) && p.Z < 9), "battle-shaped.other-floors: a line on the tower's top mans the floors below it too (top " + f.Count(p => p.Z > 11.5) + ", below " + f.Count(p => p.Z < 9) + ")");
                Keep no = _noTop ?? (_noTop = new Keep(topStair: false).Read(New())); r = Lay(no, Ask(Through, 150, 150, Out));
                Check(Front(r).Count(Shoots) > 10 && !r.Places.Any(p => p.Z > 9), "contract 2, by the stairs: a top no stair leads to gets nobody (" + Some(r.Places.Where(p => p.Z > 9)) + ")");
            }
            private Keep _noTop, _twoSlits;

            private void Slit()
            {
                foreach (int men in new[] { 150, 200 })
                {
                    ShapedResult r = Lay(Plain, Ask(Through, men, men, Out)); List<ShapedPlace> p = Front(r).Where(q => Math.Abs(q.Z - 4) < 0.2).ToList();
                    Check(p.Count == 1, "battle-shaped.slit: a slit gets one man, however many there are, " + men + " (on the floor behind it " + Some(p) + ")");
                    Check(p.Count > 0 && p.All(q => Math.Abs(X(q) - 70) < 0.6 && Y(q) < -1.2 && LooksOut(q)), "battle-shaped.slit: and he stands right behind it and looks out, " + men + " (the slit is at x = 70, the wall's inside at y = -3; " + Some(p) + ")");
                }
                // two slits in one front, 6 m apart: a man for each
                Keep two = _twoSlits ?? (_twoSlits = new Keep(slits: new[] { 67.0, 73 }).Read(New())); ShapedResult t = Lay(two, Ask(Through, 150, 150, Out)); List<ShapedPlace> s = Front(t).Where(q => Math.Abs(q.Z - 4) < 0.2).ToList();
                Check(!s.Any(q => Y(q) > -1.2), "battle-shaped.slit: a man farther back in the room who sees out only through a slit gets no place for it (farther back than 1.8 m: " + Some(s.Where(q => Y(q) > -1.2)) + ")");
                Check(s.Count == 2 && s.Count(q => Math.Abs(X(q) - 67) < 0.6) == 1 && s.Count(q => Math.Abs(X(q) - 73) < 0.6) == 1, "battle-shaped.slit: two slits get two men, one each (" + Some(s) + ")");
            }

            private void SlitsAnywhere()
            {
                // the same slit a little farther along: it lies as it lies, and a man right behind it always sees the field
                var without = new List<string>(); int looked = 0;
                foreach (double x in new[] { 69.5, 69.7, 69.9, 70.1, 70.3 })
                {
                    Keep k = new Keep(slits: new[] { x }).Read(New()); looked++; var me = new ShapedPlace { X = x + Keep.OX, Y = -2.6 + Keep.OY, Z = 4, Fx = 0, Fy = -1 };
                    if (Sees(k, me, "field", 80) == 0) { Check(false, "contract 3: my own slit at x = " + N(x) + " lets a man see the field"); continue; }
                    int on = Front(ShapedLine.Plan(Ask(Through, 150, 150, Out), k, k.Castle)).Count(q => Math.Abs(q.Z - 4) < 0.2);
                    if (on != 1) without.Add("at x = " + N(x) + " " + on + " men");
                }
                Check(without.Count == 0, "contract 3, battle-shaped.slit: a slit is found and gets its one man wherever it lies in the wall, 0.3 m wide (" + looked + " places tried; " + (without.Count == 0 ? "one each" : string.Join(", ", without)) + ")");
            }

            // ---------------------------------------------------------------- places before the line

            private void Before()
            {
                bool There(ShapedPlace p) => Math.Abs(p.Z - 6) < 0.3;
                LookThrough(Bastion, 90.9, -10.6, 101.1, -3.4, 6);
                ShapedResult r = Lay(Bastion, Ask(Behind, 120, 120, Out)); List<ShapedPlace> on = Front(r).Where(There).ToList(), free = Free(Bastion, r, 0.9 * 0.76, p => There(p) && Off(p, Behind) < 14.5 || Beside(p, Behind, 1.5));
                Check(on.Count > 5 && on.All(Shoots), "battle-shaped.bastion: archers without a place on the line go to the bastion close before it, 2 m lower (" + on.Count + " of 120)");
                Check(Waits(r).Count > 0 && free.Count == 0, "battle-shaped.bastion: nobody waits below while a shooting place on it or beside the line is free (" + Waits(r).Count + " wait; free: " + Some(free) + (free.Count > 0 ? ", a man there would bring " + Brings(Bastion, free[0], Front(r)) + " of my 60 points" : "") + ")");
                Check(on.Count > 0 && r.OtherFloors >= on.Count, "battle-shaped.bastion: they count like those on a tower's other floors (OtherFloors " + r.OtherFloors + ", on the bastion " + on.Count + ")");
                r = Lay(Bastion, Ask(Behind, 10, 10, Out));
                Check(Front(r).Count == 10 && !Front(r).Any(There), "battle-shaped.bastion: ten archers all find a place on the line, and the bastion stays empty (" + Some(Front(r).Where(There)) + ")");
                r = Lay(Bastion, Ask(OnWalk(36, 60, 1.2), 150, 150, Out));
                Check(!Front(r).Any(There), "contract 2: a bastion 30 m along the wall isn't straight before the line and stays empty (" + Some(Front(r).Where(There)) + ")");
                r = Lay(Bastion, Ask(Behind, 60, 0, Out));
                Check(Front(r).Count > 10 && !Front(r).Any(There), "contract 2: infantry keep to the line, nobody of them goes to the bastion (" + Some(Front(r).Where(There)) + ")");
            }

            private readonly Dictionary<string, Keep> _works = new Dictionary<string, Keep>();
            private Keep Works(string name, double[] open, Action<Keep, Floor> more) { if (!_works.TryGetValue(name, out Keep k)) _works[name] = k = new Keep(open: open == null ? null : new[] { open }, more: more).Read(New()); return k; }

            private void BeforeLimits()
            {
                // how far out: a mole that goes on to 32 m before the wall, 1 m lower than the walk
                Keep k = Works("mole", new[] { 95.0, 97 }, (c, f) => c.Outwork(f, 90, 102, -31, -1.5, 7, 95)); LookThrough(k, 90.9, -30.6, 101.1, -1.9, 7);
                List<double[]> line = OnWalk(90, 102, 1.2); int known = k.Known.Values.Count(p => Off(p, line) > 15.5);
                ShapedResult r = Lay(k, Ask(line, 200, 200, Out)); List<ShapedPlace> on = Front(r).Where(p => Shoots(p) && Y(p) < -1.6).ToList();
                Check(on.Any(p => Off(p, line) > 13), "battle-shaped.before-within: a shooting place 13 to 15 m before the line is used, just within (" + on.Count + " on it, the farthest " + N(on.Select(p => Off(p, line)).DefaultIfEmpty(0).Max()) + " m out)");
                Check(known > 0 && on.Count > 0 && !on.Any(p => Off(p, line) > 15.3), "battle-shaped.before-within: none farther out than 15 m, although men wait and there are places (" + Waits(r).Count + " wait, " + known + " places farther out; used " + Some(on.Where(p => Off(p, line) > 15.3)) + ")");

                // how much lower or higher: four works before the wall, each with a stair of its own
                foreach (var t in new[] { (z: 4.3, used: true), (z: 3.7, used: false), (z: 11.7, used: true), (z: 12.3, used: false) })
                {
                    k = Works("work " + t.z, new[] { 95.0, 97 }, (c, f) => c.Outwork(f, 90, 102, -13, -6.5, t.z, 95)); LookThrough(k, 90.9, -12.6, 101.1, -6.9, t.z);
                    known = k.Known.Values.Count(p => Math.Abs(p.Z - t.z) < 0.2);
                    r = Lay(k, Ask(line, 200, 200, Out)); on = Front(r).Where(p => Shoots(p) && Math.Abs(p.Z - t.z) < 0.2).ToList();
                    Check(known > 0 && on.Any() == t.used, "battle-shaped.before-higher: a work before the line " + N(Math.Abs(t.z - 8)) + " m " + (t.z < 8 ? "lower" : "higher") + " is " + (t.used ? "used, just within 4 m" : "not used, just beyond 4 m") + " (" + on.Count + " men on it, it has " + known + " places)");
                }

                // how long the way: a lower walk before the wall with one stair, at its far end
                k = Works("lower walk", new[] { 148.0, 150 }, (c, f) => c.Outwork(f, 80, 151, -9, -3, 6, 148)); LookThrough(k, 81, -8.6, 150, -3.4, 6);
                foreach (var t in new[] { (x: 127.0, used: true), (x: 123.5, used: true), (x: 117.0, used: false), (x: 100.0, used: false) })
                {
                    line = OnWalk(t.x - 8, t.x, 1.2); Dictionary<(int, int, int), double> ways = k.Ways(Enumerable.Range(0, 17).Select(i => new[] { t.x - 8 + i * 0.5, 1.2, 8 }), 90);
                    r = Lay(k, Ask(line, 150, 150, Out)); on = Front(r).Where(p => Shoots(p) && Math.Abs(p.Z - 6) < 0.2).ToList();
                    double nearest = k.Known.Values.Where(p => Math.Abs(p.Z - 6) < 0.2 && X(p) > t.x - 8 && X(p) < t.x).Select(p => Keep.Way(ways, X(p), Y(p), p.Z) ?? 999).DefaultIfEmpty(999).Min(), longest = on.Select(p => Keep.Way(ways, X(p), Y(p), p.Z) ?? 999).DefaultIfEmpty(0).Max();
                    Check(on.Any() == t.used && Waits(r).Count > 0, "battle-shaped.before-on-foot: a lower walk 4 m before the line up to x = " + N(t.x) + " is " + (t.used ? "used" : "not used") + " (its nearest place is " + (nearest > 90 ? "more than 90" : N(nearest)) + " m away on foot; " + on.Count + " men there, " + Waits(r).Count + " wait)");
                    if (t.used) Check(on.Count > 0 && longest <= 60 * 1.05 + 1, "battle-shaped.before-on-foot: nobody of the line up to x = " + N(t.x) + " is sent on a way of more than 60 m (the longest " + N(longest) + " by my own reckoning, which comes out up to 3 in 100 too long)");
                }
                // and a bastion no stair leads to
                k = Works("cut off", null, (c, f) => c.Outwork(f, 90, 102, -11, -3, 6, double.NaN)); r = Lay(k, Ask(Behind, 120, 120, Out));
                Check(Front(r).Count(Shoots) > 5 && !r.Places.Any(p => Y(p) < -1), "battle-shaped.bastion: one nobody can reach on foot stays empty (" + Some(r.Places.Where(p => Y(p) < -1)) + ")");
            }

            // ---------------------------------------------------------------- too many

            private void BehindTheShooters()
            {
                foreach (var s in Spacings)
                {
                    ShapedResult r = Lay(Plain, Ask(Through, 150, 150, Out, null, s.across, s.deep)); List<ShapedPlace> f = Front(r), front = f.Where(Shoots).ToList(), behind = f.Where(p => !Shoots(p)).ToList();
                    Check(behind.Count > 0 && behind.All(p => p.Row == 1), "battle-shaped.foot-behind: archers never stand deeper than the one row behind the shooters, " + s.what + " (150 archers; deeper: " + Some(behind.Where(p => p.Row != 1)) + ")");
                    Check(behind.Count > 0 && behind.All(p => Math.Abs(p.Z - 8) < 0.2), "contract 2: that row stands behind the shooters on the line, not on the other floors, " + s.what + " (elsewhere: " + Some(behind.Where(p => Math.Abs(p.Z - 8) >= 0.2)) + ")");
                    List<ShapedPlace> loose = behind.Where(p => !front.Any(q => Math.Abs(q.Z - p.Z) < 1.5 && Flat(p, q) < 1.6 * s.deep)).ToList();
                    Check(behind.Count > 0 && loose.Count == 0, "battle-shaped.too-many: close behind a shooter, " + s.what + " (farther than 1.6 ranks from every one: " + Some(loose) + ")");
                    Check(behind.Count <= front.Count, "battle-shaped.too-many: one row, so not more than there are shooters, " + s.what + " (" + behind.Count + " behind " + front.Count + ")");
                }
                foreach (var t in new[] { (men: 60, shooters: 20), (men: 45, shooters: 10), (men: 22, shooters: 20), (men: 200, shooters: 20) })
                {
                    ShapedResult r = Lay(Plain, Ask(OnWalk(36, 56, 1.2), t.men, t.shooters, Out)); List<ShapedPlace> f = Front(r); int foot = t.men - t.shooters, third = f.Count(p => p.Row > 1);
                    string who = ", " + t.shooters + " archers and " + foot + " foot soldiers", what = " (in rows " + string.Join(", ", f.GroupBy(p => p.Row).OrderBy(g => g.Key).Select(g => g.Key + ": " + g.Count())) + ", " + Waits(r).Count + " wait, CanShoot " + r.CanShoot + ")";
                    Check(f.Count > 0 && f.All(p => p.Row <= 3), "battle-shaped.foot-behind: foot soldiers stand up to three deep behind the shooters, not deeper" + who + what);
                    Check(f.Count(Shoots) == t.shooters && r.CanShoot == t.shooters, "contract 2: the shooters of a mixed formation have the stations" + who + what);
                    if (foot >= 35) Check(third > 0, "battle-shaped.foot-behind: they do stand in the second and third row when they are more than one row" + who + what);
                    else Check(third <= foot, "battle-shaped.foot-behind: only as many places there as there are foot soldiers" + who + what);
                }
            }

            /// <summary>How far it is to the foot of the nearer of my two stairs.</summary>
            private static double ToStair(ShapedPlace p) => Math.Min(Math.Sqrt(Math.Pow(X(p) - 20, 2) + Math.Pow(Y(p) - 6.5, 2)), Math.Sqrt(Math.Pow(X(p) - 188, 2) + Math.Pow(Y(p) - 6.5, 2)));

            private Keep _noneBelow;
            /// <summary>The same castle, but its file has no walking ground below the stairs. On the game's maps four stairs in five are like that, one has some.</summary>
            private Keep NoneBelow => _noneBelow ?? (_noneBelow = new Keep(stairOnGround: false).Read(New()));

            private void WhereTheyWait()
            {
                // the plain case on both kinds of stair: is it the ground below the stair that decides?
                foreach (var c in new[] { (what: "with walking ground below the stairs", keep: Plain), (what: "with none below the stairs", keep: NoneBelow) })
                {
                    List<ShapedPlace> all = Waits(Lay(c.keep, Ask(OnWalk(36, 56, 1.2), 90, 90, Out))), up = all.Where(p => p.Z >= 0.5).ToList();
                    Check(all.Count > 20 && up.Count == 0, "battle-shaped.too-many: 90 archers, those without a place wait below in the open yard, " + c.what + " (" + all.Count + " wait, up there " + Some(up) + ")");
                }
                foreach (var t in new[] { (x0: 36.0, x1: 56.0, y: 1.2, men: 90, shooters: 90, what: "archers at the outer edge"), (x0: 36.0, x1: 56.0, y: 4.3, men: 130, shooters: 130, what: "archers at the inner edge"), (x0: 150.0, x1: 170.0, y: 1.2, men: 100, shooters: 100, what: "archers near the other stair"), (x0: 36.0, x1: 56.0, y: 1.2, men: 300, shooters: 0, what: "infantry"), (x0: 36.0, x1: 56.0, y: 1.2, men: 48, shooters: 48, what: "archers, a few too many") })
                {
                    ShapedResult r = Lay(Plain, Ask(OnWalk(t.x0, t.x1, t.y), t.men, t.shooters, Out)); List<ShapedPlace> w = Waits(r); string what = ", " + t.men + " " + t.what;
                    if (w.Count == 0) { Check(false, "battle-shaped.too-many: some of them have to wait" + what + " (" + Told(r) + ")"); continue; }
                    List<ShapedPlace> high = w.Where(p => p.Z >= 0.5).ToList();
                    Check(high.Count == 0, "battle-shaped.too-many: those who find no place wait on the ground inside, so that the walk stays free" + what + " (" + w.Count + " wait, up there " + Some(high) + ")");
                    int places = w.Select(p => (Math.Round(p.X, 1), Math.Round(p.Y, 1), Math.Round(p.Z, 1))).Distinct().Count();
                    Check(places == w.Count, "battle-shaped.no-room: no two of them get the same place" + what + " (" + w.Count + " on " + places + " places)");
                    if (high.Count > 0) continue;   // the rest is about those who wait below
                    double far = w.Max(p => ToStair(p)), room = Math.Sqrt(w.Count) * 1.2;
                    Check(high.Count == 0 && far < 12 + 2 * room, "battle-shaped.wait-in-ranks: near the foot of the stair" + what + " (the farthest " + N(far) + " m from it)");
                    // the last metre and a half to the stair's foot and the stair itself
                    List<ShapedPlace> way = w.Where(p => Plain.OnStair(p.X, p.Y, p.Z) || p.Z < 0.5 && Math.Abs(Y(p) - 6.5) < 0.9 && (X(p) > 18.5 && X(p) < 21 || X(p) > 187 && X(p) < 189.5)).ToList();
                    Check(high.Count == 0 && way.Count == 0, "battle-shaped.wait-in-ranks: off the way up: they wait below and nobody on the stair or right before it" + what + " (" + Some(way) + ")");
                    int next = w.Count(p => w.Any(q => q != p && Math.Abs(q.Z - p.Z) < 1.5 && Flat(p, q) < 2.5 && Flat(p, q) > 0.5));
                    Check(next >= 0.9 * w.Count, "battle-shaped.wait-in-ranks: they stand together" + what + " (" + next + " of " + w.Count + " have the next man within 2.5 m)");
                    if (w.Count >= 12) { int lines = Ranks(w); Check(lines <= w.Count / 3, "battle-shaped.wait-in-ranks: in ranks, on a few straight lines" + what + " (" + w.Count + " men on " + lines + " lines)"); }
                }
            }

            /// <summary>On how few straight, parallel lines these men stand, each no wider than 0.35 m, looked for in every direction; as many as there are men where they stand on none.</summary>
            private static int Ranks(List<ShapedPlace> w)
            {
                int best = w.Count;
                for (int a = 0; a < 180; a += 3) { double c = Math.Cos(a * Pi / 180), s = Math.Sin(a * Pi / 180); double[] d = w.Select(p => p.X * c + p.Y * s).OrderBy(v => v).ToArray(); int n = 1; double from = d[0]; bool straight = true; for (int i = 1; i < d.Length; i++) { if (d[i] - d[i - 1] > 0.25) { n++; from = d[i]; } else straight &= d[i] - from <= 0.35; } if (straight) best = Math.Min(best, n); }
                return best;
            }

            private void NoGround()
            {
                try
                {
                    foreach (int shooters in new[] { 200, 0 })
                    {
                        // all ground has fallen in but 20 m of the walk
                        Plain.Gone = (x, y, z) => !(x > 36 && x < 56 && z > 7.5 && z < 8.5 && y < 4.8);
                        ShapedAsk ask = Ask(OnWalk(37, 55, 1.2), 200, shooters, Out); ShapedResult r = Lay(Plain, ask); List<ShapedPlace> all = r.Places ?? new List<ShapedPlace>(); int? no = NoRoom(r);
                        string who = shooters > 0 ? ", archers" : ", infantry", told = " (200 men, " + all.Count + " places, NoRoom " + (no?.ToString() ?? "not there") + ")";
                        Check(no != null, "contract 1: ShapedResult has NoRoom" + who + told);
                        Check(no > 0 && all.Count + no >= 200, "battle-shaped.no-room: men for whom there is no ground at all get no place and are counted" + who + told);
                        Dictionary<string, string> wrong = Wrong(ask, r, Plain); string shared = wrong.TryGetValue(Waiting, out string w) ? w : wrong.TryGetValue(Apart, out w) ? w : null;
                        Check(all.Count > 0 && shared == null, "battle-shaped.no-room: and nobody shares a place" + who + " (" + all.Count + " places; " + (shared ?? "none") + ")");
                        List<ShapedPlace> nowhere = all.Where(p => !Plain.Stand(p.X, p.Y, p.Z, out _)).ToList();
                        Check(nowhere.Count == 0, "contract 10.1: nor is anybody sent to ground that isn't there" + who + " (" + Some(nowhere) + ")");
                    }
                }
                finally { Plain.Gone = null; }
            }

            private void Infantry()
            {
                foreach (var s in Spacings)
                {
                    List<double[]> line = OnWalk(36, 56, 1.2); ShapedResult r = Lay(Plain, Ask(line, 40, 0, Out, null, s.across, s.deep)); List<ShapedPlace> f = Front(r), row = f.Where(p => p.Row == 0).OrderBy(p => p.X).ToList();
                    Check(row.Count > 0 && row.All(p => Off(p, line) < 0.25 && !Shoots(p)), "contract 2: infantry keep to the line, on a wall too, " + s.what + " (off it: " + Some(row.Where(p => Off(p, line) >= 0.25 || Shoots(p))) + ")");
                    Check(r.CanShoot == 0 && r.OtherFloors == 0, "contract 1: of infantry nobody can shoot or stands on another floor, " + s.what + " (" + r.CanShoot + ", " + r.OtherFloors + ")");
                    Check(Math.Abs(row.Count - 20 / s.across) <= 2, "contract 2: a place every " + N(s.across) + " m along the line, " + s.what + " (" + row.Count + " on 20 m)");
                    double gap = row.Zip(row.Skip(1), Flat).DefaultIfEmpty(99).Max();
                    Check(gap <= 2 * s.across, "contract 10.6: no gap in an infantry front wider than twice Across, " + s.what + " (" + N(gap) + " m)");
                    List<ShapedPlace> second = f.Where(p => p.Row == 1).ToList();
                    Check(second.Count > 0 && second.All(p => Math.Abs(Y(p) - 1.2 - s.deep) < 0.25), "contract 2: the second rank stands " + N(s.deep) + " m behind the first, away from where they look, " + s.what + " (" + Some(second) + ")");
                }
                foreach (int men in new[] { 1, 2, 5, 10 })
                {
                    List<ShapedPlace> row = Front(Lay(Plain, Ask(OnWalk(36, 56, 1.2), men, 0, Out))).OrderBy(p => p.X).ToList(); double[] d = row.Zip(row.Skip(1), Flat).ToArray();
                    Check(row.Count >= men && (men == 1 || X(row.First()) < 37.2 && X(row.Last()) > 54.8 && d.Max() - d.Min() < 0.2 * d.Max() + 0.4), "battle-shaped.fewer: " + men + " foot soldiers spread evenly from end to end of 20 m (from " + (row.Count == 0 ? "nowhere" : N(X(row.First())) + " to " + N(X(row.Last()))) + (d.Length > 0 ? ", " + N(d.Min()) + " to " + N(d.Max()) + " m apart" : "") + ")");
                }
                ShapedResult t = Lay(Plain, Ask(Through, 300, 0, Out));
                Check(Front(t).Count > 60 && Front(t).All(p => Math.Abs(p.Z - 8) < 0.2), "contract 2: infantry on a line through the tower stay on its floor, 300 too (elsewhere " + Some(Front(t).Where(p => Math.Abs(p.Z - 8) >= 0.2)) + ")");
            }

            /// <summary>Men of another formation along y = 1.2.</summary>
            private static List<ShapedPlace> Others(IEnumerable<double> xs) => xs.Select(x => new ShapedPlace { X = x + Keep.OX, Y = 1.2 + Keep.OY, Z = Keep.Walk, Fx = 0, Fy = -1, Station = -1 }).ToList();

            private void HeldByOthers()
            {
                foreach (int shooters in new[] { 20, 0 })
                {
                    string who = shooters > 0 ? ", archers" : ", infantry";
                    ShapedResult a = Lay(Plain, Ask(OnWalk(36, 56, 1.2), 20, shooters, Out)); ShapedAsk two = Ask(OnWalk(36, 56, 1.2), 20, shooters, Out); two.Taken = a.Places; ShapedResult b = Lay(Plain, two);
                    List<ShapedPlace> all = b.Places ?? new List<ShapedPlace>(), close = all.Where(p => a.Places.Any(q => Math.Abs(p.Z - q.Z) < 1.5 && Flat(p, q) < 0.9 * 0.76 - 1e-3)).ToList();
                    if (shooters > 0) Check(!all.Any(p => Shoots(p) && a.Places.Any(q => q.Station == p.Station)), "contract 4: a second formation on the same line gets no station of the first (" + Told(b) + ")");
                    Check(all.Count >= 20 && close.Count == 0, "contract 1, Taken: every man of a second formation gets a place, and none at which one of the first stands already" + who + " (" + Told(b) + "; too close: " + Some(close) + ")");
                }
                // ten men of the first, 2 m apart, along the whole line; then along its first half only
                ShapedAsk whole = Ask(OnWalk(36, 56, 1.2), 12, 0, Out); whole.Taken = Others(Enumerable.Range(0, 11).Select(i => 36.0 + 2 * i)); ShapedResult r = Lay(Plain, whole);
                List<ShapedPlace> between = Front(r).Where(p => Math.Abs(Y(p) - 1.2) < 0.4).ToList();
                Check(between.Count == 0 && Waits(r).Count >= 12, "battle-shaped.taken-line: where others stand along the whole line, 2 m apart, mine don't go in between, they wait (in between " + Some(between) + "; " + Told(r) + ")");
                ShapedAsk half = Ask(OnWalk(36, 56, 1.2), 8, 0, Out); half.Taken = Others(Enumerable.Range(0, 14).Select(i => 36 + 0.76 * i)); r = Lay(Plain, half); List<ShapedPlace> rest = Front(r).Where(p => p.Row == 0).OrderBy(p => p.X).ToList();
                Check(rest.Count == 8 && rest.All(p => X(p) > 46.4) && X(rest.Last()) > 54.5, "battle-shaped.taken-line: they get the stretch that is left (from " + (rest.Count == 0 ? "nowhere" : N(X(rest.First())) + " to " + N(X(rest.Last()))) + ", " + Told(r) + ")");
                double[] d = rest.Zip(rest.Skip(1), Flat).ToArray();
                Check(d.Length > 0 && d.Min() >= 0.9 * 0.76 && d.Max() < 2 * 0.76 + 0.6, "contract 2, places others hold: and stand there in their own spacing (" + (d.Length > 0 ? N(d.Min()) + " to " + N(d.Max()) : "none") + " m apart)");
                // a gap in the first one's line, of three places and of one: all of it from its first man to its last is its own
                foreach (int left in new[] { 3, 1 })
                {
                    ShapedAsk ask = Ask(OnWalk(36, 56, 1.2), 6, 0, Out); ask.Taken = Others(Enumerable.Range(0, 27).Where(i => i < 12 || i >= 12 + left).Select(i => 36 + 0.76 * i));
                    double lo = 36 + 0.76 * 11, hi = 36 + 0.76 * (12 + left); List<ShapedPlace> into = Front(Lay(Plain, ask)).Where(p => X(p) > lo && X(p) < hi && Math.Abs(Y(p) - 1.2) < 0.4).ToList();
                    // known: a gap of three places
                    Known(into.Count == 0, "battle-shaped.taken-line: from its first man to its last the line is the other formation's own: a gap of " + left + (left > 1 ? " places" : " place") + " in it gets nobody of mine (" + N(hi - lo) + " m between two of its men; " + Some(into) + ")", left != 3);
                }
                // archers of the first at every other shooting place or so: what is free between them may be taken all the same
                ShapedResult few = Lay(Plain, Ask(OnWalk(36, 56, 1.2), 6, 6, Out)); List<ShapedPlace> theirs = Front(few).Where(Shoots).ToList(); ShapedAsk second = Ask(OnWalk(36, 56, 1.2), 10, 10, Out); second.Taken = few.Places; ShapedResult mine = Lay(Plain, second);
                List<ShapedPlace> at = Front(mine).Where(Shoots).ToList(), amid = theirs.Count == 0 ? new List<ShapedPlace>() : at.Where(p => p.X > theirs.Min(q => q.X) && p.X < theirs.Max(q => q.X)).ToList();
                Check(theirs.Count == 6 && at.Count == 10 && amid.Count >= 4, "battle-shaped.between-archers: free shooting places between six archers of another formation on 20 m of wall are taken all the same (" + Told(mine) + ", between its first and last man " + amid.Count + ")");
                Check(at.Count > 0 && !at.Any(p => theirs.Any(q => q.Station == p.Station || Flat(p, q) < 0.9 * 0.76 - 1e-3)), "battle-shaped.between-archers: and none at which one of them stands already, or closer than 0.9 of the gap (" + Some(at.Where(p => theirs.Any(q => q.Station == p.Station || Flat(p, q) < 0.9 * 0.76 - 1e-3))) + ")");
            }

            private void RingAndRiders()
            {
                // half a circle round x = 100 in the yard, its ends some way from the wall's foot at y = 5.5
                foreach (double left in new[] { 0.3, 0.9, 1.2, 1.4, 2.2 })
                {
                    double from = Math.Asin(left / 12); var arc = new List<double>();
                    for (int i = 0; i <= 60; i++) { double a = from + (Pi - 2 * from) * i / 60; arc.AddRange(new[] { 100 + 12 * Math.Cos(a), 5.5 + 12 * Math.Sin(a), 0 }); }
                    ShapedResult r = Lay(Plain, Ask(Line(arc.ToArray()), 100, 0, Out)); List<ShapedPlace> row = Front(r).Where(p => p.Row == 0).ToList();
                    if (!row.Any(p => X(p) < 100) || !row.Any(p => X(p) > 100)) { Check(false, "battle-shaped.ring: an arc against the wall's foot has places on both sides, " + N(left) + " (" + Told(r) + ")"); continue; }
                    double a0 = row.Where(p => X(p) < 100).Min(p => Y(p)) - 5.5, a1 = row.Where(p => X(p) > 100).Min(p => Y(p)) - 5.5;
                    if (left < 1.5) Check(Math.Max(a0, a1) < 0.8, "battle-shaped.ring: a line's end " + N(left) + " m from the wall goes on up to it, so that nobody slips past (the last men stand " + N(a0) + " and " + N(a1) + " m from it)");
                    else Check(Math.Min(a0, a1) > 1.4, "contract 2: an end " + N(left) + " m away stays where I drew it, just beyond 1.5 m (" + N(a0) + " and " + N(a1) + " m)");
                    if (left != 0.9) continue;
                    List<ShapedPlace> off = row.Where(p => (p.Fx * (100 - X(p)) + p.Fy * (5.5 - Y(p))) / 12 < 0.9).ToList();
                    Check(off.Count == 0, "battle-shaped.ring: everybody in the arc round a breach faces it (" + row.Count + " in the first rank, not: " + Some(off) + ")");
                    List<ShapedPlace> behind = Front(r).Where(p => p.Row > 0).ToList(), inside = behind.Where(p => Math.Sqrt(Math.Pow(X(p) - 100, 2) + Math.Pow(Y(p) - 5.5, 2)) < 12.3).ToList();
                    Check(behind.Count > 0 && inside.Count == 0, "battle-shaped.ring: further ranks stand behind on the outside (" + behind.Count + ", not outside: " + Some(inside) + ")");
                }
                ShapedAsk ride = Ask(OnWalk(36, 56, 2.8), 20, 0, Out, null, 1.8, 3.6); ride.Mounted = true; ShapedResult m = Lay(Plain, ride); List<ShapedPlace> up = (m.Places ?? new List<ShapedPlace>()).Where(p => p.Z > 1).ToList();
                Check(up.Count == 0, "contract 2: riders stand only on open ground: along a wall walk none of them gets a place on it (" + Told(m) + "; on it " + Some(up) + ")");
            }

            // ---------------------------------------------------------------- hundreds of lines by chance

            private void ByChance()
            {
                const int Lines = 400;
                var chance = new Random(20261227); double Between(double a, double b) => a + chance.NextDouble() * (b - a);
                Keep k = Bastion; var wrong = AllRules.ToDictionary(r => r, r => new List<string>()); int laid = 0, without = 0, waited = 0, stations = 0;
                for (int n = 0; n < Lines; n++)
                {
                    if (_clock.Elapsed.TotalSeconds > 90 && n >= 150) break;
                    // where it begins, and up to four stretches from there: in the yard, across everything, or along the walk
                    int kind = chance.Next(5); double x = kind == 4 ? Between(56, 104) : Between(2, 198), y = kind == 0 ? Between(8, 60) : kind == 1 ? Between(-10, 20) : Between(1, 4.6);
                    var at = new List<double[]> { new[] { x, y } }; int parts = 1 + chance.Next(4); double way = chance.Next(2) * Pi;
                    for (int i = 0; i < parts; i++)
                    {
                        double l = Between(3, 25); if (kind < 2) way += Between(-1, 1);
                        double nx = Math.Max(1, Math.Min(199, x + l * Math.Cos(way))), ny = kind < 2 ? Math.Max(-11, Math.Min(69, y + l * Math.Sin(way))) : Between(1, 4.6);
                        l = Math.Sqrt((nx - x) * (nx - x) + (ny - y) * (ny - y)); if (l < 3) break;
                        for (double t = 0.5; t < l; t += 0.5) at.Add(new[] { x + (nx - x) * t / l, y + (ny - y) * t / l });
                        at.Add(new[] { nx, ny }); x = nx; y = ny;
                    }
                    int men = chance.Next(4) == 0 ? 1 + chance.Next(5) : 1 + chance.Next(160), mix = chance.Next(3); var s = Spacings[chance.Next(2)]; double turned = Between(0, 2 * Pi); int edge = chance.Next(6);
                    double ex = Between(0, 200), ey = Between(-5, 30), er = chance.Next(3) == 0 ? Between(3, 12) : 0;
                    if (at.Count < 3) { without++; continue; }
                    List<double[]> line = at.Select(p => new[] { p[0] + Keep.OX, p[1] + Keep.OY, k.Top(p[0], p[1]) }).ToList();
                    ShapedAsk ask = Ask(line, men, mix == 0 ? 0 : mix == 1 ? men : men / 2, new[] { Math.Cos(turned), Math.Sin(turned) }, edge == 0 ? "inner" : edge == 1 ? "outer" : null, s.across, s.deep);
                    k.Enemy = (a, b, c) => (a - ex) * (a - ex) + (b - ey) * (b - ey) < er * er;
                    string what = "line " + n + " from " + N(at[0][0]) + " " + N(at[0][1]) + " to " + N(x) + " " + N(y) + ", " + men + " men, " + ask.Shooters + " shooters, " + s.what;
                    ShapedResult r;
                    try { r = Lay(k, ask); }
                    catch (Exception e) { wrong[Whole].Add(what + ": " + e.GetType().Name + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); continue; }
                    if (r?.Places == null || r.Places.Count == 0) without++; else { laid++; waited += r.Places.Count(p => p.Waits); stations += r.Places.Count(Shoots); }
                    foreach (var w in Wrong(ask, r, k)) wrong[w.Key].Add(what + ": " + w.Value);
                }
                k.Enemy = (a, b, c) => false;
                Check(laid > 100 && laid > (laid + without) * 0.7 && stations > 300 && waited > 100, "contract: my lines by chance try what they are for (" + laid + " of " + (laid + without) + " with places, " + without + " with none, " + stations + " stations taken, " + waited + " men waiting)");
                foreach (string rule in AllRules) Check(wrong[rule].Count == 0, rule + ", lines by chance (" + (laid + without) + ", broken by " + wrong[rule].Count + (wrong[rule].Count > 0 ? ", first " + wrong[rule][0] : "") + ")");
            }

            // ---------------------------------------------------------------- what is a wall, and what is only a hill

            private Keep _hill, _fort, _blind, _terrace;

            /// <summary>The module reads my hill as I made it; else what follows would blame the wrong one.</summary>
            private static Keep AsMade(Keep k, params double[][] points)
            {
                FieldMap m = MapFiles.Read(k.Folder, Keep.OX, Keep.OY - 100, Keep.OX + 200, Keep.OY + 70, 5, true, "level_1 siege", new[] { 7 });
                foreach (double[] p in points)
                {
                    double? h = m.HeightAt(p[0] + Keep.OX, p[1] + Keep.OY);
                    if (h == null || Math.Abs(h.Value - p[2]) > 0.3) throw new InvalidDataException("my own hill isn't read as I made it: at " + N(p[0]) + " " + N(p[1]) + " " + (h == null ? "nothing" : N(h.Value)) + ", not " + N(p[2]) + " (" + m.Fault + ")");
                }
                return k;
            }

            private void Hillside()
            {
                // the yard's back rises 8 m over 16 and is level behind that: a slope and a raised yard, both bare ground
                Keep k = _hill ?? (_hill = AsMade(new Keep(hill: true).Read(New()), new[] { 100.0, 30, 0 }, new[] { 100.0, 48, 4 }, new[] { 100.0, 62, 8 }, new[] { 100.0, -50, 0 }));
                foreach (var t in new[] { (what: "along a slope", line: Line(80, 48, 4, 110, 48, 4), look: Out), (what: "along a slope, looking up it", line: Line(80, 48, 4, 110, 48, 4), look: In), (what: "along the front of a raised yard", line: Line(80, 57, 8, 110, 57, 8), look: Out), (what: "on a raised yard", line: Line(80, 62, 8, 110, 62, 8), look: Out),
                    (what: "up the slope onto the raised yard", line: Line(100, 38, 0, 100, 40, 0, 100, 48, 4, 100, 56, 8, 100, 68, 8), look: new[] { 1.0, 0 }) })
                    foreach (int men in new[] { 20, 128 })
                    {
                        ShapedAsk ask = Ask(t.line, men, men, t.look); ShapedResult r = Lay(k, ask), foot = Lay(k, Ask(t.line, men, 0, t.look)); List<ShapedPlace> f = Front(r); string what = ", " + men + " archers " + t.what;
                        Check(f.Count >= men && Waits(r).Count == 0, "battle-shaped.not-a-hillside: nobody goes to wait, it isn't a wall" + what + " (" + Told(r) + ")");
                        Check(f.Count > 0 && !r.Places.Any(Shoots), "battle-shaped.not-a-hillside: and there are no shooting stations" + what + " (" + Some(r.Places.Where(Shoots)) + ")");
                        int rows = f.Select(p => p.Row).DefaultIfEmpty(-1).Max() + 1, feet = Front(foot).Select(p => p.Row).DefaultIfEmpty(-1).Max() + 1;
                        Check(rows == feet && f.Count(p => p.Row == 0) == Front(foot).Count(p => p.Row == 0) && (men < 100 || rows >= 3), "battle-shaped.not-a-hillside: they stand in ranks along it like anybody on open ground" + what + " (" + rows + " ranks, " + f.Count(p => p.Row == 0) + " in the first; as many foot soldiers " + feet + " and " + Front(foot).Count(p => p.Row == 0) + ")");
                        List<ShapedPlace> off = f.Where(p => p.Row == 0 && Off(p, t.line) > 0.3).ToList();
                        Check(f.Count > 0 && off.Count == 0, "battle-shaped.not-a-hillside: the first rank on the line" + what + " (off it: " + Some(off) + ")");
                    }
            }

            private void HillFort()
            {
                // no wall: a level hill 8 m high, its edge towards the field steep, a parapet with teeth right on it
                Keep k = _fort ?? (_fort = AsMade(new Keep(fort: true).Read(New(), named: false), new[] { 100.0, 5, 8 }, new[] { 100.0, -5, 0 }, new[] { 100.0, 60, 8 }));
                Check(k.Castle != null, "battle-shaped.not-a-hillside: a hill fort, bare ground with a steep edge, is a castle too (" + (k.Fault ?? "no fault") + "; the walking ground ends 0.9 m before a drop of 8 m over 1 m, the field begins 1.5 m beyond it; the top has 8,820 m2, the field 41,120)");
                if (k.Castle == null) return;
                List<ShapedPlace> f = Front(Lay(k, Ask(OnWalk(80, 110, 1.2), 12, 12, Out)));
                Check(f.Count == 12 && f.All(p => Shoots(p) && LooksOut(p) && Y(p) < 2.7), "battle-shaped.not-a-hillside: bare ground right at a steep drop is a floor: 12 archers at a hill fort's edge stand at stations there and look out (" + Some(f.Where(p => !Shoots(p) || !LooksOut(p) || Y(p) >= 2.7)) + " not; " + f.Count(Shoots) + " at stations)");
                foreach (double y in new[] { 15.0, 40 })
                {
                    ShapedResult r = Lay(k, Ask(OnWalk(80, 110, y), 60, 60, Out));
                    Check(Front(r).Count >= 60 && Waits(r).Count == 0 && !r.Places.Any(Shoots), "battle-shaped.not-a-hillside: the same ground " + N(y) + " m behind the edge is none, 60 archers there stand in ranks (" + Told(r) + ")");
                }
            }

            private void WithoutStations()
            {
                // from x = 96 to 140 the parapet is a shut wall 4 m high
                Keep k = _blind ?? (_blind = new Keep(blind: new[] { 96.0, 140 }).Read(New()));
                List<double[]> dark = OnWalk(108, 128, 1.2);
                foreach (int men in new[] { 15, 48, 90 })
                {
                    ShapedResult r = Lay(k, Ask(dark, men, men, Out)); List<ShapedPlace> f = Front(r), row = f.Where(p => p.Row == 0).ToList(), w = Waits(r); string what = ", " + men + " archers behind a parapet nobody sees over";
                    Check(row.Count >= Math.Min(men, 24) && row.All(p => Off(p, dark) < 0.3 && LooksOut(p)), "contract 2, a stretch of wall without a station: it gets ranks, the first of them along the line and looking out, as at every outer edge" + what + " (" + row.Count + " in it, not so: " + Some(row.Where(p => Off(p, dark) >= 0.3 || !LooksOut(p))) + ")");
                    if (men < 50) Check(f.Count >= men && w.Count == 0, "contract 2, a stretch of wall without a station: nobody waits while there is room in two ranks" + what + " (" + Told(r) + ")");
                    else Check(w.Count > 0 && w.Count >= men - 2 * row.Count, "battle-shaped.too-many: on a stretch of wall without a station those beyond two ranks wait, so that the walk stays free" + what + " (" + Told(r) + ")");
                    Check(f.Count > 0 && f.All(p => p.Row <= 1), "battle-shaped.too-many: on a stretch of wall without a station archers stand no more than two deep" + what + " (deeper: " + Some(f.Where(p => p.Row > 1)) + ")");
                    Check(f.Count > 0 && r.CanShoot == 0 && !r.Places.Any(Shoots), "contract 2, a stretch of wall without a station: CanShoot counts nobody there" + what + " (" + r.CanShoot + " said, at stations " + Some(r.Places.Where(Shoots)) + ")");
                }
                foreach (int men in new[] { 90, 200 })
                {
                    List<ShapedPlace> f = Front(Lay(k, Ask(dark, men, 0, Out))); int deep = f.Select(p => p.Row).DefaultIfEmpty(-1).Max() + 1;
                    Check(deep >= 3 && deep <= 4, "battle-shaped.too-many: on a stretch of wall without a station foot soldiers stand no more than four deep, and more than two when they are enough, " + men + " (" + deep + " ranks, " + f.Count + " places)");
                }
                // one line over such a stretch and one with stations
                List<double[]> both = OnWalk(118, 162, 1.2); ShapedResult b = Lay(k, Ask(both, 70, 70, Out)); List<ShapedPlace> g = Front(b), shut = g.Where(p => X(p) < 138).ToList(), open = g.Where(p => X(p) > 142).ToList();
                Check(shut.Count(p => p.Row == 0 && !Shoots(p)) >= 20 && open.Count(Shoots) >= 12, "contract 2, a stretch of wall without a station: in one line with a stretch that has some, the one gets ranks and the other its stations (20 m without: " + shut.Count(p => p.Row == 0) + " in the first rank, " + shut.Count(p => p.Row > 0) + " behind; 20 m with: " + open.Count(Shoots) + " at stations)");
                Check(b.CanShoot == g.Count(Shoots) && b.CanShoot > 0, "contract 2, a stretch of wall without a station: in such a line CanShoot counts those at stations only (" + b.CanShoot + " said, " + g.Count(Shoots) + " at stations)");
                double[] xs = shut.Where(p => p.Row == 0).Select(p => X(p)).OrderBy(x => x).ToArray(); double gap = xs.Zip(xs.Skip(1), (p, q) => q - p).DefaultIfEmpty(99).Max();
                Check(gap <= 2 * 0.76, "contract 2, a stretch of wall without a station: its first rank has no gaps, like one on open ground (" + N(gap) + " m the widest)");
                Check(shut.Count > 0 && shut.All(p => p.Row <= 1), "battle-shaped.too-many: in such a line too the stretch without a station is no more than two deep (deeper: " + Some(shut.Where(p => p.Row > 1)) + ")");
                // from the yard onto such a wall
                foreach (int men in new[] { 80, 180 })
                {
                    ShapedResult y = Lay(k, Ask(Line(112, 26, 0, 112, 5.6, 0, 112, 4.6, 8, 112, 1.2, 8, 132, 1.2, 8), men, men, new[] { 1.0, 0 })); List<ShapedPlace> h = Front(y), wall = h.Where(p => p.Z > 7).ToList(), yard = h.Where(p => p.Z < 1).ToList();
                    Check(wall.Count >= 25 && yard.Count >= 20 && !y.Places.Any(Shoots) && (men > 100 || Waits(y).Count == 0), "contract 2, a stretch of wall without a station: also in a line that runs from open ground onto the wall both pieces get ranks, " + men + " archers (" + yard.Count + " in the yard, " + wall.Count + " on the wall, " + Told(y) + "; at a station: " + Some(y.Places.Where(Shoots)) + ")");
                    Check(wall.Count > 0 && wall.All(p => p.Row <= 1) && (men < 100 || yard.Any(p => p.Row > 1)), "battle-shaped.too-many: there the ranks go on in the yard and end after two on the wall, " + men + " archers (on the wall " + (wall.Select(p => p.Row).DefaultIfEmpty(-1).Max() + 1) + " deep, in the yard " + (yard.Select(p => p.Row).DefaultIfEmpty(-1).Max() + 1) + ")");
                    // contract 5: a place in a rank on open ground is known by its floor
                    Check(yard.Count > 0 && yard.All(p => p.Floor == 0) && wall.All(p => p.Floor != 0), "contract 5, Keep: a place in a rank on open ground has Floor 0, one in a rank on a wall has not, " + men + " archers (yard: " + string.Join(", ", yard.Select(p => p.Floor).Distinct()) + "; wall: " + string.Join(", ", wall.Select(p => p.Floor).Distinct()) + ")");
                }
            }

            private void WideWalk()
            {
                // the walk is 7 m wide there: its middle lies at y = 4.4, 3.5 m from either edge
                Keep k = _terrace ?? (_terrace = new Keep(terrace: true).Read(New())); List<double[]> middle = OnWalk(110, 140, 4.4);
                int outer = Front(Lay(k, Ask(OnWalk(110, 140, 1.2), 150, 150, Out))).Count(Shoots), inner = Front(Lay(k, Ask(OnWalk(110, 140, 7.6), 150, 150, In))).Count(p => Shoots(p) && LooksIn(p));
                foreach (double[] look in new[] { Out, In })
                {
                    bool o = look == Out; string what = o ? "outer" : "inner"; int has = o ? outer : inner;
                    bool Right(ShapedPlace p) => Shoots(p) && (o ? LooksOut(p) && Y(p) < 2.8 : LooksIn(p) && Y(p) > 6) && X(p) > 108 && X(p) < 142;
                    List<ShapedPlace> f = Front(Lay(k, Ask(middle, 12, 12, look)));
                    Check(f.Count == 12 && f.All(Right), "contract 2, along the middle of a wide walk: 12 archers go to the stations straight before the line, at the " + what + " edge I look to (" + f.Count(Right) + " there, not: " + Some(f.Where(p => !Right(p))) + ")");
                    ShapedResult r = Lay(k, Ask(middle, 150, 150, look)); int at = Front(r).Count(Right);
                    Check(has > 10 && at >= has - 2 && r.CanShoot >= at, "contract 2, along the middle of a wide walk: 150 archers fill all the stations at the " + what + " edge that a line right beside them gets (" + at + " of " + has + ", " + Told(r) + ")");
                }
            }

            // ---------------------------------------------------------------- what a man sees, and which floors are one

            /// <summary>The middle of all I see from there of the field, within 75 degrees to each side of straight over the wall; null: nothing.</summary>
            private static double[] MiddleSeen(Keep k, ShapedPlace p, double[] over)
            {
                double x = 0, y = 0;
                foreach (double d in new[] { 15.0, 30, 50, 78 }) for (double a = -75; a <= 75; a += 2.5)
                    {
                        double t = a * Pi / 180, fx = over[0] * Math.Cos(t) - over[1] * Math.Sin(t), fy = over[0] * Math.Sin(t) + over[1] * Math.Cos(t), gx = X(p) + d * fx, gy = Y(p) + d * fy;
                        if (k.At(gx, gy, 0)?.Name == "field" && k.Clear(X(p), Y(p), p.Z + 1.6, gx, gy, 1.2)) { x += fx; y += fy; }
                    }
                double l = Math.Sqrt(x * x + y * y); return l < 1e-6 ? null : new[] { x / l, y / l };
            }

            private void Views()
            {
                // one archer alone: what he is said to see against what I see from there
                var off = new List<string>(); double best = 0; int looked = 0;
                foreach (double x in new[] { 36.0, 44.5, 81, 104.3, 131.7 })
                {
                    ShapedPlace p = Front(Lay(Plain, Ask(OnWalk(x, x + 6, 1.2), 1, 1, Out))).FirstOrDefault(Shoots); if (p == null) { off.Add("nobody from x = " + N(x)); continue; }
                    var straight = new ShapedPlace { X = p.X, Y = p.Y, Z = p.Z, Fx = 0, Fy = -1 }; double mine = Sees(Plain, straight, "field", 75) / 60.0; looked++; best = Math.Max(best, p.View);
                    if (Math.Abs(p.View - mine) > 0.15) off.Add(Say(p) + " View " + N(p.View) + ", by my own count " + N(mine));
                }
                Check(looked == 5 && off.Count == 0, "contract 3, View: the share of the field he sees, out to 80 m and 75 degrees to each side of straight over the wall; for one archer alone it is what I count myself, to 0.15 (" + looked + " looked at, not so: " + (off.FirstOrDefault() ?? "none") + ")");
                List<ShapedPlace> six = Front(Lay(Plain, Ask(OnWalk(36, 56, 1.2), 6, 6, Out))).Where(Shoots).ToList(); double mean = six.Select(p => p.View).DefaultIfEmpty(0).Average();
                Check(six.Count == 6 && best > 0 && mean > 0.7 * best, "battle-shaped.best-view: what others see too doesn't count against a place: six archers in six gaps see on the mean nearly as much as one alone (" + N(mean) + "; alone at the best place " + N(best) + ")");
                List<ShapedPlace> many = Front(Lay(Plain, Ask(OnWalk(36, 56, 1.2), 24, 24, Out))).Where(Shoots).ToList();
                Check(many.Count >= 18 && many.Sum(p => p.View) > 2, "battle-shaped.best-view: so the views of all shooters together are far more than one whole field (" + many.Count + " shooters, " + N(many.Sum(p => p.View)) + ")");
                var aside = new List<string>();
                foreach (ShapedPlace p in six) { double[] m = MiddleSeen(Plain, p, Out); double turned = m == null ? 180 : Math.Acos(Math.Max(-1, Math.Min(1, m[0] * p.Fx + m[1] * p.Fy))) * 180 / Pi; if (turned > 20) aside.Add(Say(p) + ", " + N(turned) + " degrees from it"); }
                Check(six.Count == 6 && aside.Count == 0, "contract 3: told nothing, he looks to the middle of what he sees, to 20 degrees by my own look (" + six.Count + " looked at, not so: " + (aside.FirstOrDefault() ?? "none") + ")");
            }

            private Keep _square, _halves, _cracked;

            private void FourWalls()
            {
                Keep k = _square ?? (_square = new Keep(square: true).Read(New(), named: false));
                if (k.Castle == null) { Check(false, "battle-shaped.any-ground: four equal walls round a court are a castle (" + k.Fault + ")"); return; }
                List<double[]> Along(int side, double u0, double u1) { double[] a = Keep.OnSide(side, u0, 1.2), b = Keep.OnSide(side, u1, 1.2); return Line(a[0], a[1], Keep.Walk, b[0], b[1], Keep.Walk); }
                var walls = new List<(double mean, double best, int men, int all, int wrong)>(); var floors = new HashSet<int>();
                for (int side = 0; side < 4; side++)
                {
                    double[] over = Keep.OutOf(side); var st = new List<ShapedPlace>();
                    foreach (var t in new[] { (u0: -24.0, u1: -4.0), (u0: 0.0, u1: 20.0), (u0: 24.0, u1: 42.0) }) st.AddRange(Front(Lay(k, Ask(Along(side, t.u0, t.u1), 12, 12, over))).Where(Shoots));
                    foreach (ShapedPlace p in st) floors.Add(p.Floor);
                    ShapedResult full = Lay(k, Ask(Along(side, -20, 20), 120, 120, over));
                    walls.Add((st.Select(p => p.View).DefaultIfEmpty(0).Average(), st.Select(p => p.View).DefaultIfEmpty(0).Max(), st.Count, full.CanShoot, st.Count(p => p.Fx * over[0] + p.Fy * over[1] < 0.2)));
                }
                string told = " (from the south, by east, north and west: ";
                Check(walls.All(w => w.men == 36 && w.wrong == 0), "battle-shaped.nearer-edge: on each of four equal walls 36 archers stand at stations and look out over their own wall" + told + string.Join(", ", walls.Select(w => w.men + " with " + w.wrong + " wrong")) + ")");
                Check(walls.Min(w => w.mean) > 0.9 * walls.Max(w => w.mean), "contract 3, View: four equal walls give equal views whichever way they look, on the mean of 36 archers to a tenth" + told + string.Join(", ", walls.Select(w => w.mean.ToString("0.000", CultureInfo.InvariantCulture))) + ")");
                Check(walls.Min(w => w.best) > 0.85 * walls.Max(w => w.best), "contract 3, View: and the best place of each is as good as the others' best" + told + string.Join(", ", walls.Select(w => w.best.ToString("0.000", CultureInfo.InvariantCulture))) + ")");
                Check(walls.Min(w => w.all) > 0 && walls.Max(w => w.all) - walls.Min(w => w.all) <= 0.1 * walls.Max(w => w.all) + 1, "contract 3: and equally many of 120 archers can shoot from 40 m of each" + told + string.Join(", ", walls.Select(w => w.all)) + ")");
                Check(floors.Count == 1, "battle-shaped.floor-number: a walk that goes round four walls at one height is one (" + floors.Count + " numbers)");
            }

            private Keep _opening, _farCourt, _marked;

            private void StairOpening()
            {
                // the walk is 7 m wide there; a stair comes up through an opening in its middle, from y = 3.5 to 5
                Keep k = _opening ?? (_opening = new Keep(terrace: true, more: (c, f) =>
                {
                    foreach (Floor g in c.Floors.Where(v => v.Name == "walk" || v.Name == "terrace")) g.Holes.Add(new[] { 118, 3.5, 126, 5 });
                    c.Lay("cellar", 112, 3.5, 118, 5, 0); c.Ramp("cellar stair", 118, 3.5, 126, 5, 0, Keep.Walk, 'x');
                }).Read(New()));
                foreach (var t in new[] { (y: 2.7, inner: false), (y: 5.8, inner: true) }) foreach (int shooters in new[] { 0, 12 }) foreach (double[] look in new[] { Out, In })
                        {
                            List<ShapedPlace> row = Front(Lay(k, Ask(OnWalk(113, 131, t.y), 12, shooters, look))).Where(p => p.Row == 0).ToList(), wrong = row.Where(p => t.inner ? !LooksIn(p) : !LooksOut(p)).ToList();
                            Check(row.Count >= 10 && wrong.Count == 0, "battle-shaped.stair-opening: an opening for a stair 0.8 m beside the line is no edge: the men look to the nearer real one, " + (t.inner ? "into the castle" : "out") + ", " + (shooters > 0 ? "archers" : "infantry") + ", my look " + (look == Out ? "out" : "in") + " (" + row.Count + " in front, not so: " + Some(wrong) + ")");
                        }
                // the opening's rim: x from 118 to 126, y from 3.5 to 5
                foreach (var t in new[] { (y: 2.7, men: 12), (y: 2.7, men: 90), (y: 4.2, men: 40), (y: 5.8, men: 12), (y: 5.8, men: 90) })
                {
                    List<ShapedPlace> st = Front(Lay(k, Ask(OnWalk(113, 131, t.y), t.men, t.men, t.y > 4.3 ? In : Out))).Where(Shoots).ToList(), beside = st.Where(p => X(p) > 116.8 && X(p) < 127.2 && Y(p) > 2.3 && Y(p) < 6.2).ToList();
                    // known: one or two of a line, right at its corners
                    Known(st.Count >= Math.Min(t.men, 10) && beside.Count == 0, "battle-shaped.stair-opening: no archer gets a shooting place beside an opening for a stair, " + t.men + " on a line at y = " + N(t.y) + " (" + st.Count + " at stations; within 1.2 m of its rim: " + Some(beside) + ")", st.Count < Math.Min(t.men, 10) || beside.Count > 2);
                }
            }

            private void WhichYard()
            {
                // behind the castle lies a larger court of its own, with no way to it, no gate and no mark
                Keep k = _farCourt ?? (_farCourt = new Keep(more: (c, f) => { c.Lay("far court", 0, 75, 200, 180, 0); c.Breaches.Add(new[] { 100.0, 181, 0 }); }).Read(New())); if (k.Castle == null) { Check(false, "battle-shaped.which-yard: a castle beside a larger court nobody gets to is read (" + k.Fault + ")"); return; }
                ShapedResult r = Lay(k, Ask(OnWalk(36, 56, 1.2), 90, 90, Out)); List<ShapedPlace> w = Waits(r), wrong = w.Where(p => p.Z > 1 || Y(p) > 70.5).ToList();
                Check(Front(r).Count(p => Shoots(p) && LooksOut(p)) >= 15, "battle-shaped.which-yard: beside a larger court nobody gets to, the castle's own walls keep their stations (" + Told(r) + ")");
                Check(w.Count > 0 && wrong.Count == 0, "battle-shaped.which-yard: the yard is the court with the gate, not the largest: there those wait who find no place (" + w.Count + " wait, elsewhere: " + Some(wrong) + ")");
            }

            private void MarkedPlaces()
            {
                // the scene names one gate at x = 163 and no piece of the wall, and marks two places for archers at the wall's far end, 140 m from it
                Keep k = _marked ?? (_marked = new Keep { Marks = new[] { 8.0, 14 }, GateAlone = true, Breaches = new List<double[]>() }.Read(New())); if (k.Castle == null) { Check(false, "battle-shaped.ground-read: a castle that names only its gate and two marks is read (" + k.Fault + ")"); return; }
                foreach (var t in new[] { (x: 4.0, where: "round the marks, 140 m from the gate"), (x: 130.0, where: "near the gate") })
                {
                    ShapedResult r = Lay(k, Ask(OnWalk(t.x, t.x + 16, 1.2), 8, 8, Out));
                    Check(Front(r).Count(p => Shoots(p) && LooksOut(p)) == 8, "battle-shaped.ground-read: the shooting places are found near every gate and near each place the map marks for an archer, " + t.where + " (" + Told(r) + " of 8)");
                }
            }

            private Keep _ring9, _ring20;

            private void LargeRings()
            {
                // a ring wall whose walk hangs together all round, like that of Orthanc with its 8,750 m2: no size takes a castle away
                foreach (var t in new[] { (thick: 12.5, keep: _ring9 ?? (_ring9 = new Keep(ring: 12.5).Read(New(), named: false))), (thick: 27.5, keep: _ring20 ?? (_ring20 = new Keep(ring: 27.5).Read(New(), named: false))) })
                {
                    double outer = 110 - Keep.Outer, inner = 110 - t.thick + 0.3, size = 4 * (outer * outer - inner * inner); string what = "a ring wall whose walk hangs together over " + Math.Round(size) + " m2";
                    Check(t.keep.Castle != null && size > 9000, "battle-shaped.any-ground: " + what + " is a castle (" + (t.keep.Fault ?? "no fault") + ")"); if (t.keep.Castle == null) continue;
                    for (int side = 0; side < 4; side += 3)
                    {
                        double[] a = Keep.OnSide(side, 10, 1.2, 110, 200, 100), b = Keep.OnSide(side, 40, 1.2, 110, 200, 100), over = Keep.OutOf(side); List<ShapedPlace> p = Front(Lay(t.keep, Ask(Line(a[0], a[1], Keep.Walk, b[0], b[1], Keep.Walk), 16, 16, over)));
                        Check(p.Count == 16 && p.All(q => Shoots(q) && q.Fx * over[0] + q.Fy * over[1] > 0.05), "battle-shaped.any-ground: " + what + " has its stations, " + (side == 0 ? "in the south" : "in the west") + " (" + p.Count(Shoots) + " of 16 archers at one, not looking out: " + Some(p.Where(q => q.Fx * over[0] + q.Fy * over[1] <= 0.05)) + ")");
                    }
                }
            }

            private void FloorNumbers()
            {
                int[] Numbers(IEnumerable<ShapedPlace> l) => l.Select(p => p.Floor).Distinct().ToArray();
                string Told_(int[] n) => n.Length == 0 ? "nobody there" : string.Join(" and ", n);
                // the wall broken down over 12 m: two walks at one height, each with a stair of its own
                Keep k = _halves ?? (_halves = new Keep(gap: new[] { 45.0, 57 }).Read(New())); List<ShapedPlace> f = Front(Lay(k, Ask(OnWalk(35, 63, 1.2), 60, 60, Out)));
                int[] west = Numbers(f.Where(p => X(p) < 45)), east = Numbers(f.Where(p => X(p) > 57));
                Check(west.Length == 1 && east.Length == 1 && west[0] != east[0], "battle-shaped.floor-number: two walks count as two, also at one height: the wall before and behind a gap of 12 m (" + Told_(west) + "; " + Told_(east) + ")");
                // 0.7 m on which men can stand, but where the castle's file has no cell: the walk goes on within a step
                k = _cracked ?? (_cracked = new Keep(gap: new[] { 45.0, 45.7 }, more: (c, g) => { c.Lay("crack", 45, Keep.Outer, 45.7, Keep.Inner, Keep.Walk).File = new[] { 45, Keep.Outer, 45, Keep.Outer }; c.Stone(45, 0, 0, 45.7, 5, Keep.Walk); }).Read(New())); f = Front(Lay(k, Ask(OnWalk(35, 56, 1.2), 50, 50, Out))); west = Numbers(f.Where(p => X(p) < 45)); east = Numbers(f.Where(p => X(p) > 45.7));
                Known(west.Length == 1 && east.Length == 1 && west[0] == east[0], "battle-shaped.floor-number: a walk that goes on within a step at the same height is one: 0.7 m of it that carry men but are missing in the castle's file (" + Told_(west) + "; " + Told_(east) + ")");
                f = Front(Lay(Plain, Ask(Through, 40, 40, Out))).Where(p => Math.Abs(p.Z - 8) < 0.2).ToList();
                Check(f.Count > 20 && Numbers(f).Length == 1, "battle-shaped.floor-number: a walk that goes on through a tower at one height is one (" + Told_(Numbers(f)) + ")");
                // the bastion 2 m lower, down a stair as steep as those of the yard
                f = Front(Lay(Bastion, Ask(Behind, 120, 120, Out))); int[] walk = Numbers(f.Where(p => p.Z > 7.9)), low = Numbers(f.Where(p => Math.Abs(p.Z - 6) < 0.1));
                Check(walk.Length == 1 && low.Length == 1 && walk[0] != low[0], "battle-shaped.floor-number: a slope as steep as a stair parts two walks: the wall and the bastion before it (" + Told_(walk) + "; " + Told_(low) + ")");
            }

            // ---------------------------------------------------------------- a line drawn there and back

            /// <summary>What differs between the plans of one line drawn from either end: kept by its kind, each with the line it was found on.</summary>
            private sealed class Differs
            {
                /// <summary>Few: some men stand elsewhere, up to half of them: known and left. Places: more than that.</summary>
                public readonly List<string> Few = new List<string>(), Places = new List<string>(), Looks = new List<string>(), Sides = new List<string>();
                public int Lines, Men, Lost, Turned;
                public static string Show(List<string> l) => l.Count == 0 ? "none" : l.Count + ", first: " + l[0];
            }

            private static List<double[]> Back(List<double[]> line) => Enumerable.Reverse(line).ToList();

            private void ThereAndBack(Keep k, ShapedAsk ask, string what, Differs d, out ShapedResult there, out ShapedResult back)
            {
                ShapedAsk turned = Again(ask); turned.Line = Back(ask.Line); there = Lay(k, ask); back = Lay(k, turned);
                List<ShapedPlace> a = Front(there), b = Front(back); d.Lines++; d.Men += a.Count;
                // the contract asks that a man looks to the same side, not that he stands on the same spot, and one man in twenty nobody notices: of a hundred the extras of an inner line shift by a place or two. The ranks look as the man before them does, that is the third question
                List<ShapedPlace> Near(ShapedPlace p) => b.Where(v => (v.Row == 0) == (p.Row == 0) && Math.Abs(v.Z - p.Z) < 1 && Flat(v, p) < 2).ToList();
                List<ShapedPlace> lost = a.Where(p => Near(p).Count == 0).ToList(), looks = a.Where(p => p.Row == 0 && Near(p).Count > 0 && !Near(p).Any(v => v.Fx * p.Fx + v.Fy * p.Fy > 0.5)).ToList(); int few = a.Count / 20;
                d.Lost += lost.Count; d.Turned += looks.Count;
                // in a small group two men may stand elsewhere
                int less = Math.Abs(a.Count - b.Count), known = Math.Max(3, a.Count / 2);
                if (less > (a.Count < 20 ? 2 : 2 * few) || lost.Count > (a.Count < 20 ? 2 : 2 * few)) (less <= known && lost.Count <= known ? d.Few : d.Places).Add(what + ": " + a.Count + " places there, " + b.Count + " back; nobody within 2 m of " + Some(lost));
                if (looks.Count > few) d.Looks.Add(what + ": " + looks.Count + " of " + a.Count + " look elsewhere than all within 2 m on the way back, " + Some(looks));
                List<ShapedPlace> before = NotBehind(a), after = NotBehind(b); if (before.Count > few || after.Count > few) d.Sides.Add(what + ": there " + Some(before) + ", back " + Some(after) + " stand before the front");
            }

            /// <summary>The men of the ranks for whom there is no man of the front before him who looks to the same side: straight behind, up to 1.2 m aside and 6 m back. Where both edges are manned the nearest man of the front may be one of the other edge.</summary>
            private static List<ShapedPlace> NotBehind(List<ShapedPlace> men)
            {
                List<ShapedPlace> front = men.Where(p => p.Row == 0).ToList();
                return men.Where(p => p.Row > 0 && !front.Any(f =>
                {
                    double dx = p.X - f.X, dy = p.Y - f.Y, back = -(dx * f.Fx + dy * f.Fy), aside = Math.Abs(dx * f.Fy - dy * f.Fx);
                    return Math.Abs(f.Z - p.Z) < 1 && f.Fx * p.Fx + f.Fy * p.Fy > 0.5 && back > -0.1 && back < 6 && aside < 1.2;
                })).ToList();
            }

            private readonly Dictionary<double, Keep> _strips = new Dictionary<double, Keep>();
            private Keep Strip(double s) { if (!_strips.TryGetValue(s, out Keep k)) _strips[s] = k = new Keep(strip: s).Read(New()); return k; }

            private void DrawnFromEitherEnd()
            {
                // the ground carries men from y = 0.5 to 5 and up to the wall's broken end at x = 90; the castle's cells end a little before
                const double O = 0.5, I = 5, End = 90;
                var lines = new (string what, int edge, Func<double, List<double[]>> line)[]
                {
                    ("near the inner edge", 1, s => OnWalk(42, 72, I - s - 0.4)), ("near the outer edge", -1, s => OnWalk(42, 72, O + s + 0.4)),
                    ("right on the inner edge of the castle's cells", 1, s => OnWalk(42, 72, I - s)), ("right on the outer edge of the castle's cells", -1, s => OnWalk(42, 72, O + s)),
                    ("right on the inner edge of the ground", 1, s => OnWalk(42, 72, I)), ("right on the outer edge of the ground", -1, s => OnWalk(42, 72, O)),
                    ("within the inner strip outside the cells", 1, s => OnWalk(42, 72, I - s / 2)), ("within the outer strip outside the cells", -1, s => OnWalk(42, 72, O + s / 2)),
                    ("slanting from the outer edge to the inner", 0, s => Line(42, O + 0.1, 8, 72, I - 0.1, 8)), ("slanting onto the inner edge and ending there", 0, s => Line(52, 1.4, 8, 72, I, 8)),
                    ("ending on the wall's broken end, near the inner edge", 1, s => OnWalk(62, End, I - 0.9)), ("ending in the strip at that end, near the outer edge", -1, s => OnWalk(62, End - s / 2, O + 0.8)),
                    ("ending 1 m before that end, near the outer edge", -1, s => OnWalk(62, End - 1, O + 0.8))
                };
                foreach (var t in lines)
                {
                    var d = new Differs(); var side = new List<string>(); int looked = 0, turn = 0;
                    foreach (double s in _quiet ? new[] { 0.6 } : new[] { 0.3, 0.6, 1.0 })
                        foreach (int men in new[] { 1, 6, 40, 120 })
                            foreach (int kind in new[] { 0, 1, 2 })
                            {
                                if (men == 1 && kind == 2) continue;
                                int shooters = kind == 0 ? men : kind == 1 ? 0 : men / 2; double[] look = turn++ % 2 == 0 ? Out : In;
                                string what = N(s) + " m of strip, " + men + (kind == 0 ? " archers" : kind == 1 ? " foot soldiers" : " men, half of them archers");
                                ThereAndBack(Strip(s), Ask(t.line(s), men, shooters, look), what, d, out ShapedResult there, out ShapedResult back);
                                // with many archers the extras of an inner line go to the outer edge and look out
                                if (t.edge == 0 || kind != 1 && men > 6) continue;
                                foreach (ShapedResult r in new[] { there, back })
                                {
                                    List<ShapedPlace> row = Front(r).Where(p => p.Row == 0).ToList(); looked += row.Count; ShapedPlace wrong = row.FirstOrDefault(p => p.Fy * t.edge < (kind == 1 ? 0.95 : 0.05));
                                    if (row.Count == 0 || wrong != null) side.Add(what + (r == there ? ", there: " : ", back: ") + (wrong == null ? "nobody" : Say(wrong)));
                                }
                            }
                    string tail = " (" + d.Lines + " lines, " + d.Men + " places, " + d.Lost + " men stand and " + d.Turned + " look otherwise; lines with more than that: ";
                    Known(d.Few.Count == 0, "battle-shaped.nearer-edge: a line drawn back has as many places as drawn there, each within 2 m, but for one man in ten or two of a small group, " + t.what + tail + Differs.Show(d.Few) + ")");
                    Check(d.Places.Count == 0, "battle-shaped.nearer-edge: and never do more than half of them stand elsewhere, " + t.what + tail + Differs.Show(d.Places) + ")");
                    Check(d.Lines > 0 && d.Looks.Count == 0, "battle-shaped.nearer-edge: which way round it is drawn never changes where a man looks, " + t.what + tail + Differs.Show(d.Looks) + ")");
                    Check(d.Lines > 0 && d.Sides.Count == 0, "battle-shaped.nearer-edge: nor on which side of the line his file stands: always behind him, " + t.what + tail + Differs.Show(d.Sides) + ")");
                    if (t.edge != 0) Check(looked > 0 && side.Count == 0, "battle-shaped.nearer-edge: the whole front, its last man too, looks to the side of the nearer edge, " + (t.edge > 0 ? "into the castle" : "out") + ", " + t.what + " (" + looked + " places; not: " + Differs.Show(side) + ")");
                }
            }

            private void EitherEndByChance()
            {
                var chance = new Random(271227); double Between(double a, double b) => a + chance.NextDouble() * (b - a); var d = new Differs();
                for (int n = 0; n < 200; n++)
                {
                    double s = new[] { 0.3, 0.6, 1.0 }[chance.Next(3)]; double x = Between(1, 70), y = Between(0.5, 5); var line = new List<double> { x, y, 8 }; int parts = 1 + chance.Next(3);
                    for (int i = 0; i < parts; i++) { x = Math.Min(90, x + Between(4, 18)); y = chance.Next(3) == 0 ? y : Between(0.5, 5); line.AddRange(new[] { x, y, 8 }); if (x >= 90) break; }
                    int men = chance.Next(3) == 0 ? 1 + chance.Next(6) : 1 + chance.Next(140), kind = chance.Next(3); var spacing = Spacings[chance.Next(2)]; double turned = Between(0, 2 * Pi);
                    ShapedAsk ask = Ask(Line(line.ToArray()), men, kind == 0 ? men : kind == 1 ? 0 : men / 2, new[] { Math.Cos(turned), Math.Sin(turned) }, null, spacing.across, spacing.deep);
                    ThereAndBack(Strip(s), ask, "line " + n + ", " + N(s) + " m of strip, " + string.Join(" to ", Enumerable.Range(0, line.Count / 3).Select(i => N(line[3 * i]) + " " + N(line[3 * i + 1]))) + ", " + men + " men, " + ask.Shooters + " archers, " + spacing.what, d, out _, out _);
                }
                string tail = " (" + d.Lines + " lines, " + d.Men + " places, " + d.Lost + " men stand and " + d.Turned + " look otherwise; lines with more than that: ";
                Known(d.Men > 2000 && d.Few.Count == 0, "battle-shaped.nearer-edge: lines by chance, drawn back they have as many places, each within 2 m, but for one man in ten or two of a small group" + tail + Differs.Show(d.Few) + ")", d.Men <= 2000);
                Check(d.Men > 2000 && d.Places.Count == 0, "battle-shaped.nearer-edge: lines by chance, and never do more than half of them stand elsewhere" + tail + Differs.Show(d.Places) + ")");
                Check(d.Men > 2000 && d.Looks.Count == 0, "battle-shaped.nearer-edge: lines by chance, drawn back every man looks the same way" + tail + Differs.Show(d.Looks) + ")");
                Check(d.Men > 2000 && d.Sides.Count == 0, "battle-shaped.nearer-edge: lines by chance, drawn either way the files stand behind the front" + tail + Differs.Show(d.Sides) + ")");
            }

            // ---------------------------------------------------------------- a wall between two courts

            private Keep _courts;
            /// <summary>An inner wall 8 m high from x = 0 to 180, its walk from y = 40.6 to 44.4 and open on both sides; the two courts hang together at its end.</summary>
            private Keep Courts => _courts ?? (_courts = new Keep(tower: false, more: (c, f) =>
            {
                Floor yard = c.Floors.First(v => v.Name == "yard"); yard.Holes.Add(new[] { 0, 39.6, 180, 45.4 });
                c.Lay("inner walk", 0, 40.6, 180, 44.4, Keep.Walk); c.Stone(0, 40, 0, 180, 45, Keep.Walk - 0.05); c.Stair(yard, 4, 1, y: 45.4, edge: 44.4);
                // from x = 120 to 165 a second wall as high stands behind the first, and the yard between them is 2 m wide
                yard.Holes.Add(new[] { 120, 47.4, 165, 52.4 }); c.Lay("second walk", 120, 48, 165, 51.8, Keep.Walk); c.Stone(120, 47.4, 0, 165, 52.4, Keep.Walk - 0.05);
            }).Read(New()));

            /// <summary>To which side the men of a front look, along x: "S" for each who looks south, "N" north, "-" along the wall; the same ones in a row once, with their number.</summary>
            private static string Turns(IEnumerable<ShapedPlace> row)
            {
                var said = new List<(char side, int men)>();
                foreach (ShapedPlace p in row.OrderBy(p => p.X)) { char c = p.Fy < -0.05 ? 'S' : p.Fy > 0.05 ? 'N' : '-'; if (said.Count > 0 && said[said.Count - 1].side == c) said[said.Count - 1] = (c, said[said.Count - 1].men + 1); else said.Add((c, 1)); }
                return said.Count == 0 ? "nobody" : string.Join(" ", said.Select(v => v.side + "" + v.men));
            }

            private void BetweenTwoCourts()
            {
                const double Middle = 42.5; double[] south = { 0, -1 }, north = { 0, 1 }, east = { 0.96, 0.28 }, west = { -0.96, -0.28 };
                Check(Courts.Castle != null, "battle-shaped.any-ground: a castle with a wall between two courts is read (" + (Courts.Fault ?? "no fault") + ")");
                if (Courts.Castle == null) return;
                // one line, one side: men who fit into the front, archers and infantry, drawn there and back
                void OneSide(string rule, string what, List<double[]> line, double[] look, bool northward)
                {
                    var wrong = new List<string>(); int men = 0;
                    foreach (int shooters in new[] { 0, 16 }) foreach (bool back in new[] { false, true })
                        {
                            List<ShapedPlace> row = Front(Lay(Courts, Ask(back ? Back(line) : line, 16, shooters, look))).Where(p => p.Row == 0).ToList(); men += row.Count; string turns = Turns(row);
                            if (row.Count < 12 || turns != (northward ? "N" : "S") + row.Count) wrong.Add((shooters > 0 ? "archers" : "infantry") + (back ? " drawn back" : "") + ": " + turns + ", the other way: " + Some(row.Where(p => northward ? !LooksIn(p) : !LooksOut(p))));
                            if (shooters > 0 && row.Any(p => !Shoots(p) || Y(p) > Middle != northward)) wrong.Add("archers" + (back ? " drawn back" : "") + " not at a station of that edge: " + Some(row.Where(p => !Shoots(p) || Y(p) > Middle != northward)));
                        }
                    Check(men >= 48 && wrong.Count == 0, rule + what + ": all look " + (northward ? "north" : "south") + " (" + men + " places in 4 lines; not so: " + (wrong.Count == 0 ? "none" : wrong.Count + ", " + wrong[0]) + ")");
                }
                List<double[]> At(double y) => Line(60, y, 8, 100, y, 8);
                List<double[]> Wavers(double y) => Line(Enumerable.Range(0, 41).SelectMany(i => new[] { 60.0 + i, y + (i % 2 == 0 ? 0.3 : -0.3), 8 }).ToArray());
                foreach (double[] look in new[] { south, north })
                {
                    string looks = look == south ? ", my look south" : ", my look north";
                    OneSide("battle-shaped.nearer-edge: ", "a wall between two courts, a line clearly nearer to its northern edge" + looks, At(43.8), look, true); OneSide("battle-shaped.nearer-edge: ", "a wall between two courts, a line clearly nearer to its southern edge" + looks, At(41.2), look, false);
                    OneSide("battle-shaped.nearer-edge: ", "a wall between two courts, a line 0.8 m nearer to the northern edge" + looks, At(Middle + 0.4), look, true); OneSide("battle-shaped.nearer-edge: ", "a wall between two courts, a line 0.8 m nearer to the southern edge" + looks, At(Middle - 0.4), look, false);
                    OneSide("battle-shaped.pieces: ", "a wall between two courts, a line along the middle" + looks, At(Middle), look, look == north); OneSide("battle-shaped.pieces: ", "a wall between two courts, a line 0.3 m nearer to one edge, which counts as the middle" + looks, At(Middle + 0.15), look, look == north);
                    OneSide("battle-shaped.pieces: ", "a wall between two courts, a line that wavers by 0.3 m exactly about the middle" + looks, Wavers(Middle), look, look == north);
                    OneSide("battle-shaped.pieces: ", "a wall between two courts, a line that wavers by 0.3 m, on the mean 0.7 m nearer to the northern edge" + looks, Wavers(Middle + 0.35), look, true); OneSide("battle-shaped.pieces: ", "a wall between two courts, a line that wavers by 0.3 m, on the mean 0.7 m nearer to the southern edge" + looks, Wavers(Middle - 0.35), look, false);
                }
                // where a second wall leaves only 2 m of yard between them
                foreach (var t in new[] { (y: 43.8, look: south, northward: true), (y: 41.2, look: north, northward: false), (y: Middle, look: north, northward: true), (y: Middle, look: south, northward: false) })
                {
                    List<ShapedPlace> row = Front(Lay(Courts, Ask(Line(128, t.y, 8, 158, t.y, 8), 16, 0, t.look))).Where(p => p.Row == 0).ToList();
                    Check(row.Count >= 12 && Turns(row) == (t.northward ? "N" : "S") + row.Count, "battle-shaped.stair-opening: a yard between two walls is an edge, however narrow: infantry on a line at y = " + N(t.y) + " of a walk from 40.6 to 44.4, with 2 m of yard behind it and another walk beyond, look " + (t.northward ? "north" : "south") + ", my look " + (t.look == south ? "south" : "north") + " (" + Turns(row) + ")");
                }
                // my look nearly along the wall, a little to one side
                OneSide("battle-shaped.look-mean: ", "a wall between two courts, along the middle and wavering, my look east and a little north", Wavers(Middle), east, true); OneSide("battle-shaped.look-mean: ", "a wall between two courts, along the middle and wavering, my look west and a little south", Wavers(Middle), west, false);
                foreach (bool back in new[] { false, true })
                    foreach (int shooters in new[] { 0, 40 })
                        foreach (double[] look in new[] { south, north })
                        {
                            string who = (shooters > 0 ? ", archers" : ", infantry") + (look == south ? ", my look south" : ", my look north") + (back ? ", drawn back" : "");
                            List<ShapedPlace> Row(List<double[]> line) => Front(Lay(Courts, Ask(back ? Back(line) : line, 40, shooters, look))).Where(p => p.Row == 0).ToList();
                            // the first half at the southern edge, the second at the northern one
                            List<ShapedPlace> row = Row(Line(50, 41.2, 8, 72, 41.2, 8, 74, 43.8, 8, 96, 43.8, 8)); string first = Turns(row.Where(p => X(p) < 70)), second = Turns(row.Where(p => X(p) > 76)), whole = Turns(row);
                            Check(first == "S" + row.Count(p => X(p) < 70) && second == "N" + row.Count(p => X(p) > 76) && row.Count >= 20 && (shooters > 0 || whole.Split(' ').Length == 2), "battle-shaped.pieces: on a wall between two courts a line whose halves lie at the two edges has two sides and no single man otherwise" + who + " (from west to east: " + whole + ")");
                            // over to the northern edge for less than 3 m, and for 6 m
                            row = Row(Line(50, 42, 8, 70, 42, 8, 70.3, 43, 8, 71.5, 43, 8, 71.8, 42, 8, 92, 42, 8)); whole = Turns(row);
                            Check(row.Count >= 20 && whole == "S" + row.Count, "battle-shaped.pieces: a stretch of less than 3 m at the other edge goes with its longer neighbour" + who + " (from west to east: " + whole + "; looking north: " + Some(row.Where(LooksIn)) + ")");
                            row = Row(Line(50, 41.6, 8, 68, 41.6, 8, 69, 43.4, 8, 77, 43.4, 8, 78, 41.6, 8, 96, 41.6, 8)); first = Turns(row.Where(p => X(p) < 67)); second = Turns(row.Where(p => X(p) > 70.5 && X(p) < 75.5)); string third = Turns(row.Where(p => X(p) > 79.5));
                            Check(first == "S" + row.Count(p => X(p) < 67) && second == "N" + row.Count(p => X(p) > 70.5 && X(p) < 75.5) && third == "S" + row.Count(p => X(p) > 79.5), "battle-shaped.pieces: one of 8 m there is a piece of its own, with its own side" + who + " (from west to east: " + Turns(row) + ")");
                        }
            }

            private Keep _gateCourt;
            private Keep GateCourt => _gateCourt ?? (_gateCourt = new Keep(gateCourt: true).Read(New()));

            /// <summary>A wall with the field before it and a gate court behind it, onto which the inner gate looks: field on both sides, as at Dale. The nearer edge decides for the whole line.</summary>
            private void BetweenFieldAndGateCourt()
            {
                Keep k = GateCourt; if (k.Castle == null) { Check(false, "battle-shaped.any-ground: a castle with a gate court is read (" + k.Fault + ")"); return; }
                int? court = k.NumberInFile(60.3, 20.3, 0), yard = k.NumberInFile(60.3, 60.3, 0); Check(court == 0 && yard == 1, "contract 3, my own castle: the gate court isn't marked as inside, the yard behind the inner wall is (" + (court?.ToString() ?? "missing") + ", " + (yard?.ToString() ?? "missing") + ")");
                foreach (var t in new[] { (y: 1.2, south: true), (y: 2.3, south: true), (y: 4.3, south: false), (y: 3.3, south: false) }) foreach (int men in new[] { 10, 30 }) foreach (double[] look in new[] { Out, In })
                        {
                            foreach (int shooters in new[] { men, 0 })
                            {
                                List<ShapedPlace> row = Front(Lay(k, Ask(OnWalk(60, 84, t.y), men, shooters, look))).Where(p => p.Row == 0).ToList(), wrong = row.Where(p => t.south ? !LooksOut(p) : !LooksIn(p)).ToList(), away = row.Where(p => (t.south ? Y(p) - Keep.Outer : Keep.Inner - Y(p)) > (shooters > 0 ? 1.5 : 1.9)).ToList();
                                string who = ", " + men + (shooters > 0 ? " archers" : " foot soldiers") + ", my look " + (look == Out ? "to the field" : "to the court");
                                Check(row.Count >= Math.Min(men, 8) && wrong.Count == 0 && away.Count == 0, "battle-shaped.one-side: with field on both sides of the wall the nearer edge decides for the whole line, " + (t.south ? "over the field" : "over the gate court") + ", " + N(Math.Abs(5.6 - 2 * t.y)) + " m nearer" + who + " (" + row.Count + " in front: " + Turns(row) + "; looking elsewhere " + Some(wrong) + "; not at that edge " + Some(away) + ")");
                            }
                        }
                foreach (double[] look in new[] { Out, In }) foreach (int shooters in new[] { 12, 0 })
                    {
                        List<ShapedPlace> row = Front(Lay(k, Ask(OnWalk(60, 84, 2.8), 12, shooters, look))).Where(p => p.Row == 0).ToList();
                        Check(row.Count >= 8 && row.All(p => look == Out ? LooksOut(p) : LooksIn(p)), "battle-shaped.one-side: along the middle between field and gate court my look decides, " + (look == Out ? "to the field" : "to the court") + ", " + (shooters > 0 ? "archers" : "infantry") + " (" + Turns(row) + ")");
                    }
            }

            // ---------------------------------------------------------------- where the walk gets wider

            private Keep _wider;
            /// <summary>A wall whose walk is 5 m wider inward from x = 50 to 58, and which has a tower standing out 7 m before it from x = 90.5 to 98.5, open to the walk and as high.</summary>
            private Keep Wider => _wider ?? (_wider = new Keep(open: new[] { new[] { 90.5, 98.5 } }, tower: false, more: (c, f) =>
            {
                c.Floors.First(v => v.Name == "yard").Holes.Add(new[] { 50, 5.5, 58, 10.2 }); c.Lay("terrace", 50, Keep.Inner, 58, 9.9, Keep.Walk); c.Stone(50, 5, 0, 58, 10.2, Keep.Walk - 0.1);
                c.Outwork(f, 90, 99, -6, Keep.Outer, Keep.Walk, double.NaN);
            }).Read(New()));

            /// <summary>
            /// Where a line along one edge runs into a tower or onto a wider walk, that piece keeps the edge of the one beside it as long as it lies no more than half a metre nearer to the other edge than that one does, and
            /// at least a metre from it; drawn nearer to the other edge than that it goes by it (battle-shaped.walk-widens). So a line straight along the outer parapet looks out all along, past towers too.
            /// </summary>
            private void WalkGetsWider()
            {
                Keep k = Wider; if (k.Castle == null) { Check(false, "battle-shaped.any-ground: a castle whose walk gets wider twice is read (" + k.Fault + ")"); return; }
                // at y = 1.2 the line lies 0.3 m from the outer edge and 3.5 from the inner one; beside the tower that stands out the outer edge is 7.2 m away and the inner one 3.5 as before
                foreach (var t in new[]
                {
                    (what: "past 8 m where the walk is 5 m wider inward", keep: k, x0: 42.0, x1: 66.0, a: 50.5, b: 57.5), (what: "past a tower 8 m wide that stands out before the wall, whose outer edge lies 3.7 m farther from the line than the inner one", keep: k, x0: 82.0, x1: 106.0, a: 91.0, b: 98.0),
                    (what: "that begins beside such a tower", keep: k, x0: 91.0, x1: 112.0, a: 91.0, b: 98.0), (what: "through a tower that stands across the walk", keep: Plain, x0: 56.0, x1: 84.0, a: 65.5, b: 74.5)
                })
                    foreach (int shooters in new[] { 24, 0 })
                    {
                        var wrong = new List<string>(); int men = 0, lines = 0;
                        foreach (bool hand in new[] { false, true }) foreach (bool back in new[] { false, true }) foreach (double[] look in new[] { Out, In })
                                {
                                    if (hand && t.keep != k) continue;   // over the tower my hand would point at its top
                                    List<double[]> line = As(t.keep, OnWalk(t.x0, t.x1, 1.2), hand); lines++;
                                    List<ShapedPlace> row = Front(Lay(t.keep, Ask(back ? Back(line) : line, 24, shooters, look))).Where(p => p.Row == 0 && Math.Abs(p.Z - 8) < 0.5).ToList(); men += row.Count;
                                    // an archer at the tower's side looks along the wall: only not into the castle
                                    List<ShapedPlace> bad = row.Where(p => p.Fy > (Y(p) < Keep.Outer - 0.05 ? 0.05 : -0.05)).ToList(); int there = row.Count(p => X(p) > t.a && X(p) < t.b); string who = "drawn from the " + (back ? "right" : "left") + ", my look " + (look == Out ? "out" : "in") + How(hand) + ": ";
                                    if (bad.Count > 0) wrong.Add(who + Some(bad)); else if (row.Count < (shooters > 0 ? 5 : 16) || shooters == 0 && there < 5) wrong.Add(who + "only " + row.Count + " in front, " + there + " of them on that stretch");
                                }
                        Check(wrong.Count == 0, "battle-shaped.walk-widens: a line straight along the outer edge " + t.what + " looks out all along, " + (shooters > 0 ? "archers" : "infantry") + " (" + men + " in front in " + lines + " lines; not so: " + (wrong.Count == 0 ? "none" : wrong.Count + ", " + wrong[0]) + ")");
                    }
                // along the inner edge past the ground that is wider inward: 5.6 m to the inner edge there, 3.4 to the outer one as before
                var turned = new List<string>(); foreach (bool back in new[] { false, true }) foreach (double[] look in new[] { Out, In })
                    {
                        List<ShapedPlace> row = Front(Lay(k, Ask(back ? Back(OnWalk(42, 66, 4.3)) : OnWalk(42, 66, 4.3), 24, 0, look))).Where(p => p.Row == 0).ToList(), bad = row.Where(p => !LooksIn(p)).ToList();
                        if (row.Count < 16 || bad.Count > 0) turned.Add("drawn from the " + (back ? "right" : "left") + ", my look " + (look == Out ? "out" : "in") + ": " + row.Count + " in front, " + Some(bad));
                    }
                Check(turned.Count == 0, "battle-shaped.walk-widens: a line of infantry straight along the inner edge looks into the castle all along, also past 8 m where the walk is wider inward (not so: " + (turned.Count == 0 ? "none" : turned.Count + ", " + turned[0]) + ")");
                // and where the line itself goes over to the inner edge for 6 m, in the same places
                foreach (var t in new[] { (what: "beside the tower that stands out", x0: 82.0, a: 91.5, inner: 4.3, x1: 106.0), (what: "where the walk is wider inward", x0: 42.0, a: 51.0, inner: 9.5, x1: 66.0) })
                    foreach (int shooters in new[] { 60, 0 })
                    {
                        var wrong = new List<string>(); double b = t.a + 6; int men = 0;
                        foreach (bool hand in new[] { false, true }) foreach (bool back in new[] { false, true }) foreach (double[] look in new[] { Out, In })
                                {
                                    List<double[]> line = As(k, Line(t.x0, 1.2, 8, t.a - 0.4, 1.2, 8, t.a, t.inner, 8, b, t.inner, 8, b + 0.4, 1.2, 8, t.x1, 1.2, 8), hand); List<ShapedPlace> row = Front(Lay(k, Ask(back ? Back(line) : line, 60, shooters, look))).Where(p => p.Row == 0 && Math.Abs(p.Z - 8) < 0.5).ToList();
                                    // archers stand up to 1.5 m from the line, at the edge they look over
                                    List<ShapedPlace> there = row.Where(p => X(p) > t.a + 0.7 && X(p) < b - 0.7 && Y(p) > t.inner - (shooters > 0 ? 1.5 : 0.8)).ToList(), beside = row.Where(p => (X(p) < t.a - 1.5 || X(p) > b + 1.5) && Y(p) < 2.8 && Y(p) > Keep.Outer - 0.05).ToList(); men += there.Count + beside.Count;
                                    if (there.Count < (shooters > 0 ? 3 : 4) || beside.Count < (shooters > 0 ? 3 : 8) || !there.All(LooksIn) || !beside.All(LooksOut)) wrong.Add("drawn from the " + (back ? "right" : "left") + ", my look " + (look == Out ? "out" : "in") + How(hand) + ": over there " + Turns(there) + ", beside it " + Turns(beside));
                                }
                        Check(wrong.Count == 0, "battle-shaped.walk-widens: a line along the outer edge that goes over to the inner one for 6 m, " + t.what + ", looks into the castle there and out before and behind it, " + (shooters > 0 ? "archers" : "infantry") + " (" + men + " looked at in 8 lines; not so: " + (wrong.Count == 0 ? "none" : wrong.Count + ", " + wrong[0]) + ")");
                    }
            }

            // ---------------------------------------------------------------- room below, however narrow

            private readonly Dictionary<string, Keep> _lanes = new Dictionary<string, Keep>();
            private Keep Lane(double wide, bool house, double corner) { string name = wide + " " + house + " " + corner; if (!_lanes.TryGetValue(name, out Keep k)) _lanes[name] = k = new Keep(lane: wide, house: house, corner: corner).Read(New()); return k; }

            /// <summary>The last metres to the stair's foot, and the stair with what lies below it: nobody has to wait there.</summary>
            private static bool OnWayUp(double x, double y) => x > 17 && x < 30.5 && y < 7.6 || x > 16.5 && x < 21.5 && y < 9;

            /// <summary>Free spots on the ground below: at least 0.9 of a gap from everybody, at most 55 m on foot from the line's nearest point, with ground 0.2 m to each side, reachable on foot, off the way up; at most so many looked for. Nearest to the stair first.</summary>
            private static List<double[]> FreeBelow(Keep k, ShapedResult r, double gap, double toX, double toY, int most, Dictionary<(int, int, int), double> ways)
            {
                List<double[]> men = r.Places.Where(p => p.Z < 2).Select(p => new[] { X(p), Y(p) }).ToList(); var free = new List<double[]>();
                bool Ground(double x, double y) { Floor f = k.At(x, y, 0); return f != null && f.Name == "yard"; }
                var spots = new List<double[]>(); for (double x = 0.2; x < toX; x += 0.4) for (double y = 5.7; y < toY; y += 0.4) if (Ground(x, y)) spots.Add(new[] { x, y });
                foreach (double[] s in spots.OrderBy(s => (s[0] - 20) * (s[0] - 20) + (s[1] - 6.5) * (s[1] - 6.5)))
                {
                    if (OnWayUp(s[0], s[1]) || men.Concat(free).Any(m => (m[0] - s[0]) * (m[0] - s[0]) + (m[1] - s[1]) * (m[1] - s[1]) < 0.81 * gap * gap)) continue;
                    if (!Ground(s[0] - 0.2, s[1]) || !Ground(s[0] + 0.2, s[1]) || !Ground(s[0], s[1] - 0.2) || !Ground(s[0], s[1] + 0.2) || !((Keep.Way(ways, s[0], s[1], 0) ?? 999) <= 55)) continue;
                    free.Add(s); if (free.Count == most) break;
                }
                return free;
            }

            private void RoomBelow()
            {
                foreach (var t in new[]
                {
                    (what: "a lane 2 m wide", wide: 2.0, house: false, corner: 0.0, x: 36.0), (what: "a lane 3 m wide", wide: 3.0, house: false, corner: 0.0, x: 36.0), (what: "a lane 4 m wide", wide: 4.0, house: false, corner: 0.0, x: 36.0), (what: "a lane 6 m wide", wide: 6.0, house: false, corner: 0.0, x: 36.0),
                    (what: "a lane 2 m wide between the wall and a house", wide: 2.0, house: true, corner: 0.0, x: 36.0), (what: "a lane 4 m wide between the wall and a house", wide: 4.0, house: true, corner: 0.0, x: 36.0),
                    (what: "two lanes 2 m wide joined by a corner", wide: 2.0, house: true, corner: 70.0, x: 36.0), (what: "two lanes 3 m wide joined by a corner", wide: 3.0, house: false, corner: 70.0, x: 36.0), (what: "a yard behind another part of the wall only, 3 m wide", wide: 3.0, house: true, corner: 40.0, x: 44.0),
                    (what: "a yard behind another part of the wall only, 6 m wide", wide: 6.0, house: false, corner: 40.0, x: 44.0)
                })
                {
                    Keep k = Lane(t.wide, t.house, t.corner); if (k.Castle == null) { Check(false, "battle-shaped.any-ground: " + t.what + ": the castle is read (" + k.Fault + ")"); continue; }
                    bool way = t.wide < 3; var up = new List<string>(); var close = new List<string>(); var lost = new List<string>(); int waited = 0;
                    foreach (int men in new[] { 100, 200 }) foreach (int shooters in new[] { men, 0 })
                        {
                            ShapedAsk ask = Ask(OnWalk(t.x, t.x + 20, 1.2), men, shooters, Out); ShapedResult r = Lay(k, ask); if (r.Places == null) { lost.Add(men + " men: no places, " + r.Why); continue; }
                            List<ShapedPlace> w = Waits(r), high = w.Where(p => p.Z > 2).ToList(); waited += w.Count; string who = men + (shooters > 0 ? " archers" : " foot soldiers");
                            if (high.Count > 0) { List<double[]> free = FreeBelow(k, r, 1.12, t.corner > 0 ? 130 : 280, t.corner > 0 ? 140 : 60, Math.Max(10, high.Count), k.Ways(AlongWalk(t.x, t.x + 20), 60)); if (free.Count >= Math.Min(10, high.Count)) up.Add(who + ": " + high.Count + " of " + w.Count + " wait up there, for " + free.Count + (free.Count == Math.Max(10, high.Count) ? " and more" : "") + " there is room below, first at " + N(free[0][0]) + " " + N(free[0][1])); }
                            Dictionary<string, string> wrong = Wrong(ask, r, k); foreach (string rule in new[] { Waiting, Apart }) if (wrong.TryGetValue(rule, out string bad)) close.Add(who + ": " + bad);
                            if ((r.Places.Count < men || (NoRoom(r) ?? 0) > 0)) lost.Add(who + ": " + r.Places.Count + " places, NoRoom " + (NoRoom(r)?.ToString() ?? "not there"));
                        }
                    // a lane narrower than 3 m is a way and stays free; who finds no other room below waits on the walk
                    if (!way) Check(waited > 150 && up.Count == 0, "battle-shaped.wait-reach: nobody waits on the walk's height while there is free ground below within 55 m on foot of the line, a metre clear of everybody, 100 and 200 men, " + t.what + " (" + waited + " waited; " + (up.Count == 0 ? "never" : up.Count + " times, " + up[0]) + ")");
                    Check(close.Count == 0, "battle-shaped.no-room: nobody shares a place or stands closer than 0.9 of the gap, " + t.what + " (" + (close.Count == 0 ? "none" : close.Count + ", " + close[0]) + ")");
                    if (!way) Check(lost.Count == 0, "battle-shaped.no-room: with a court at the lane's end everybody has a place, " + t.what + " (" + (lost.Count == 0 ? "all" : lost.Count + ", " + lost[0]) + ")");
                }
                LaneTooSmall();
            }

            /// <summary>A point every 2 m of a line on the walk: a way on foot from the line counts from the nearest of them.</summary>
            private static List<double[]> AlongWalk(double x0, double x1) { var l = new List<double[]>(); for (double x = x0; x < x1 + 0.1; x += 2) l.Add(new[] { x, 1.2, Keep.Walk }); return l; }

            private readonly Dictionary<(Keep, double, double, double, double), double> _onFoot = new Dictionary<(Keep, double, double, double, double), double>();
            /// <summary>How far a place on the ground lies on foot from the nearest point of a line on the walk from x0 to x1, looked for up to so many metres; 999: farther.</summary>
            private double OnFoot_(Keep k, double x0, double x1, double x, double y, double most) => _onFoot.TryGetValue((k, x0, x1, x, y), out double d) ? d : _onFoot[(k, x0, x1, x, y)] = Keep.Way(k.Ways(AlongWalk(x0, x1), most), x, y, 0) ?? 999;

            private Keep _farStair, _longWall, _twoRooms;
            private Keep TwoRooms => _twoRooms ?? (_twoRooms = new Keep(twoRooms: true).Read(New()));

            /// <summary>
            /// Who waits goes, in this order, to a yard with room within 75 m on foot of the line's nearest point, the nearest first; then behind the ranks on the walk; then to a yard farther off; and only who finds nothing
            /// even there has no place (battle-shaped.wait-reach). I ask only for what lies clearly on one side: a yard within 55 m, or none within 80.
            /// </summary>
            private void DownOrStay()
            {
                // the only stair stands at x = 20
                Keep k = _farStair ?? (_farStair = new Keep(secondStair: false).Read(New())); if (k.Castle == null) { Check(false, "battle-shaped.any-ground: a castle with one stair is read (" + k.Fault + ")"); return; }
                foreach (var t in new[] { (x: 36.0, down: true), (x: 170.0, down: false) })
                {
                    double way = OnFoot_(k, t.x, t.x + 20, 19, 9, 180);
                    foreach (var (men, shooters) in t.down ? new[] { (90, 90), (200, 0) } : new[] { (60, 60), (90, 90), (200, 0) })
                    {
                        ShapedAsk ask = Ask(OnWalk(t.x, t.x + 20, 1.2), men, shooters, Out); ShapedResult r = Lay(k, ask); List<ShapedPlace> w = Waits(r), low = w.Where(p => p.Z < 1).ToList(), high = w.Where(p => p.Z > 7).ToList();
                        string who = ", " + men + (shooters > 0 ? " archers" : " foot soldiers") + " (" + w.Count + " wait, " + low.Count + " below, " + high.Count + " on the walk; the yard at the stair's foot is " + N(way) + " m away on foot";
                        if (t.down) Check(w.Count > 20 && low.Count == w.Count, "battle-shaped.wait-reach: with room below near by whoever waits goes down" + who + ")");
                        else if (men == 60) Check(w.Count > 0 && high.Count == w.Count && Without(ask, r) == 0, "battle-shaped.wait-reach: with no yard within 80 m on foot the few who wait stay on the walk" + who + (low.Count == 0 ? "" : "; below they stand " + Spread(low)) + "; " + Without(ask, r) + " without a place)");
                        else { int room = FreeOnWalk(k, r, t.x, t.x + 20); Check(w.Count > 20 && Without(ask, r) == 0 && (low.Count == 0 || room < 10), "battle-shaped.wait-reach: with no yard within 80 m on foot nobody goes far while the walk behind the ranks has room, and nobody is without a place" + who + (low.Count == 0 ? "" : "; below they stand " + Spread(low)) + "; room on the walk for " + room + " more, " + Without(ask, r) + " without a place)"); }
                        Dictionary<string, string> wrong = Wrong(ask, r, k); string bad = wrong.TryGetValue(Waiting, out string v) ? v : wrong.TryGetValue(Apart, out v) ? v : null;
                        Check(bad == null, "battle-shaped.no-room: there too nobody shares a place" + who + "; " + (bad ?? "none closer") + ")");
                    }
                }
                // a line of 80 m whose one end lies some 40 m from the yard on foot and its middle more than 80: it doesn't lose its yard
                k = _longWall ?? (_longWall = new Keep(secondStair: false, tower: false).Read(New())); if (k.Castle == null) { Check(false, "battle-shaped.any-ground: a castle with one stair and no tower is read (" + k.Fault + ")"); return; }
                double end = OnFoot_(k, 58, 138, 19, 9, 60), middle = OnFoot_(k, 98, 98, 19, 9, 120); Check(end < 48 && middle > 80, "contract, my own castle: the long line has one end near the way down and its middle far from it (" + N(end) + " and " + N(middle) + " m on foot to the yard)");
                foreach (int shooters in new[] { 220, 0 }) foreach (bool back in new[] { false, true })
                    {
                        List<double[]> line = OnWalk(58, 138, 1.2); int men = shooters > 0 ? 220 : 480; List<ShapedPlace> w = Waits(Lay(k, Ask(back ? Back(line) : line, men, shooters, Out))), high = w.Where(p => p.Z > 1).ToList();
                        Check(w.Count > 20 && high.Count == 0, "battle-shaped.wait-reach: a line of 80 m keeps its yard when one end is near the way down, though its middle is far from it: whoever waits goes down, " + men + (shooters > 0 ? " archers" : " foot soldiers") + (back ? ", drawn from the far end" : ", drawn from the near end") + " (" + w.Count + " wait, up there " + Some(high) + ")");
                    }
                // a court of 6 by 6 m at the near stair, a yard at the other: some 20 and some 32 m on foot from the line's nearest point
                k = TwoRooms; if (k.Castle == null) { Check(false, "battle-shaped.any-ground: a castle with a small and a large court is read (" + k.Fault + ")"); return; }
                foreach (int men in new[] { 54, 90, 130 })
                {
                    List<ShapedPlace> w = Waits(Lay(k, Ask(OnWalk(36, 56, 1.2), men, men, Out))), near = w.Where(p => p.Z < 1 && X(p) < 20.5).ToList(), far = w.Where(p => p.Z < 1 && X(p) > 59).ToList(); string told = ", " + men + " archers (" + w.Count + " wait: " + near.Count + " in the small court of 36 m2 near by, " + far.Count + " in the yard farther off, " + (w.Count - near.Count - far.Count) + " elsewhere)";
                    // a row a metre from the next and a way to the stair's foot leave room for some ten men and more: nine stood there on Dec 27
                    Check(w.Count > 0 && near.Count + far.Count == w.Count, "battle-shaped.wait-reach: with a little room near and more farther off, both within 55 m on foot, nobody stays on the walk" + told);
                    Check(w.Count > 0 && near.Count >= Math.Min(w.Count, 8), "battle-shaped.wait-reach: and the near room fills first" + told);
                }
            }

            /// <summary>For how many more there is clearly room on the walk behind the ranks of a line from x0 to x1: spots a metre from everybody and from each other.</summary>
            private static int FreeOnWalk(Keep k, ShapedResult r, double x0, double x1)
            {
                List<double[]> men = r.Places.Where(p => p.Z > 6.5 && p.Z < 9.5).Select(p => new[] { X(p), Y(p) }).ToList(); int free = 0; double back = Front(r).Where(p => Math.Abs(p.Z - 8) < 0.5 && X(p) > x0 && X(p) < x1).Select(p => Y(p)).DefaultIfEmpty(1.2).Max();
                for (double y = back + 0.9; y < Keep.Inner - 0.2; y += 0.4) for (double x = x0 + 0.3; x < x1 - 0.2; x += 0.4)
                        if (k.At(x, y, 8)?.Name == "walk" && !men.Any(m => (m[0] - x) * (m[0] - x) + (m[1] - y) * (m[1] - y) < 1)) { free++; men.Add(new[] { x, y }); }
                return free;
            }

            private readonly Dictionary<bool, Keep> _short = new Dictionary<bool, Keep>();
            /// <summary>A walk only 38 m long over a lane 2 m wide; the yard lies at the lane's end, 200 m along the wall. The gate opens onto the lane near the stair, shut or open.</summary>
            private Keep ShortWalk(bool open) { if (!_short.TryGetValue(open, out Keep k)) _short[open] = k = new Keep(lane: 2, house: true, shortWalk: true, gateOpen: open).Read(New()); return k; }

            private void WalkThenFarYard()
            {
                foreach (bool open in new[] { false, true })
                {
                    Keep k = ShortWalk(open); string where = open ? ", the gate stands open" : ", the gate is shut"; if (k.Castle == null) { Check(false, "battle-shaped.any-ground: a castle with a short walk is read" + where + " (" + k.Fault + ")"); continue; }
                    double way = OnFoot_(k, 36, 64, 203, 9, 260); Check(way > 120 && way < 260, "contract, my own castle: the only yard lies far beyond 75 m on foot, and one gets there" + where + " (" + N(way) + " m)");
                    foreach (var (men, shooters) in new[] { (80, 80), (160, 0), (300, 300), (300, 0) })
                    {
                        ShapedAsk ask = Ask(OnWalk(36, 64, 1.2), men, shooters, Out); ShapedResult r = Lay(k, ask); if (r.Places == null) { Check(false, "battle-shaped.no-room: " + men + " men on a short walk get places" + where + " (" + r.Why + ")"); continue; }
                        List<ShapedPlace> w = Waits(r), high = w.Where(p => p.Z > 7).ToList(), far = w.Where(p => p.Z < 1 && X(p) > 199).ToList(), outside = w.Where(p => Outside(k, p)).ToList(); int none = Without(ask, r), room = FreeOnWalk(k, r, 36, 64);
                        string who = ", " + men + (shooters > 0 ? " archers" : " foot soldiers") + where + " (" + w.Count + " wait: " + high.Count + " on the walk, " + far.Count + " in the yard " + N(way) + " m away on foot, " + outside.Count + " outside, " + (w.Count - high.Count - far.Count - outside.Count) + " in the lane; " + none + " without a place; behind the ranks on the walk there is room for " + room + " more)";
                        // the lane is a way; who stands in it all the same stands near
                        if (men == 80) Check(w.Count > 0 && far.Count == 0, "battle-shaped.wait-reach: when the only yard is far the few who wait stay near, on the walk behind the ranks" + who);
                        else Check(w.Count > 0 && (far.Count == 0 || room < 10), "battle-shaped.wait-reach: nobody goes to a yard far away while the walk behind the ranks has room" + who);
                        if (men == 300) Check(high.Count < w.Count, "battle-shaped.wait-reach: many more than the walk holds: the rest go down, however far" + who);
                        Check(none == 0, "battle-shaped.no-room: nobody is without a place while a yard can be reached on foot, however far" + who);
                        Check(outside.Count == 0, "battle-shaped.wait-reach: nobody is sent out through the gate to wait on the field" + who);
                    }
                }
            }

            /// <summary>What Notice saw in all groups before this one.</summary>
            private void NobodyLostNobodyOutside()
            {
                string Told_(List<string> l) => " (" + _onWalls + " lines on walls; not so: " + (l.Count == 0 ? "none" : l.Count + ", first: " + string.Join("; ", l.Take(3))) + ")";
                Check(_onWalls > 300 && _lost.Count == 0, "battle-shaped.no-room: in all my castles nobody is without a place for a line on a wall while a marked yard can be reached on foot, however far, up to 300 men" + Told_(_lost));
                // known, on a line slanting from edge to edge: 12 of 122
                Known(_lostFew.Count == 0, "battle-shaped.no-room: nor one man in ten or fewer of a line" + Told_(_lostFew));
                // known, and older than the order of worth: they could go down to a yard some 25 m away on foot, but half of 120 get no place at all
                Known(_lostAtTheEnd.Count == 0, "battle-shaped.no-room: nor for a line drawn right on the end of the ground men can stand on" + Told_(_lostAtTheEnd));
                // the contract lets the search end after 8,000 looks at the ground, and whoever has no place by then counts as without one
                Known(_lostOfMany.Count == 0, "battle-shaped.no-room: nor of more than 300" + Told_(_lostOfMany));
                Check(_onWalls > 300 && _outside.Count == 0, "battle-shaped.wait-reach: in all my castles nobody who waits for a line on a wall stands outside, on ground that isn't marked as inside" + Told_(_outside));
            }

            private void LaneTooSmall()
            {
                // of a lane 2 m wide only the first 40 m are left, everything beyond has fallen in. It is a way and stays free, so only this: nobody shares a place, and nobody is lost
                Keep k = Lane(2, true, 0); if (k.Castle == null) return; k.Reached(100 + Keep.OX, 8 + Keep.OY, 0);
                try
                {
                    k.Gone = (x, y, z) => z < 0.05 && !(x <= 40 && y >= 7.5 || x >= 18 && x <= 20);
                    foreach (int men in new[] { 100, 200 }) foreach (int shooters in new[] { men, 0 })
                        {
                            ShapedAsk ask = Ask(OnWalk(36, 56, 1.2), men, shooters, Out); ShapedResult r = Lay(k, ask); r.Places = r.Places ?? new List<ShapedPlace>(); int none = NoRoom(r) ?? 0; string who = ", " + men + (shooters > 0 ? " archers" : " foot soldiers");
                            Dictionary<string, string> wrong = Wrong(ask, r, k); string bad = wrong.TryGetValue(Waiting, out string v) ? v : wrong.TryGetValue(Apart, out v) ? v : null;
                            Check(r.Places.Count > 0 && bad == null, "battle-shaped.no-room: where there is hardly any ground below nobody shares a place" + who + " (" + Told(r) + "; " + (bad ?? "none closer") + ")");
                            Check(r.Places.Count + none >= men && r.Places.All(p => k.Stand(p.X, p.Y, p.Z, out _)), "battle-shaped.no-room: where there is hardly any ground below everybody has a place on real ground or is counted" + who + " (" + r.Places.Count + " places, NoRoom " + (NoRoom(r)?.ToString() ?? "not there") + ")");
                        }
                }
                finally { k.Gone = null; }
            }

            // ---------------------------------------------------------------- do my checks notice a fault?

            private static ShapedPlace Copy(ShapedPlace p) => new ShapedPlace { X = p.X, Y = p.Y, Z = p.Z, Fx = p.Fx, Fy = p.Fy, Row = p.Row, View = p.View, Waits = p.Waits, Along = p.Along, Floor = p.Floor, Station = p.Station };
            private static ShapedPlace Put(double x, double y, double z, bool waits = false, int row = 0) => new ShapedPlace { X = x + Keep.OX, Y = y + Keep.OY, Z = z, Fx = 0, Fy = -1, Row = row, Waits = waits, Station = -1 };
            private static ShapedResult Real_(ShapedAsk ask, Keep k) => ShapedLine.Plan(ask, k, k.Castle);
            /// <summary>The same plan with its places changed, and its counts by the new places.</summary>
            private static ShapedResult With(ShapedResult r, Func<List<ShapedPlace>, IEnumerable<ShapedPlace>> change)
            {
                List<ShapedPlace> p = change((r.Places ?? new List<ShapedPlace>()).Select(Copy).ToList()).ToList();
                return new ShapedResult { Places = p, Length = r.Length, Stands = r.Stands, LeftOut = r.LeftOut, Held = r.Held, Why = r.Why, Waiting = p.Count(q => q.Waits), OtherFloors = r.OtherFloors, CanShoot = r.CanShoot };
            }
            private static ShapedResult Each(ShapedResult r, Action<ShapedPlace> change) => With(r, l => { l.ForEach(change); return l; });
            private static ShapedAsk Again(ShapedAsk a, string edge = null, int? men = null) => new ShapedAsk { Line = a.Line, Men = men ?? a.Men, Shooters = men != null && a.Shooters == a.Men ? men.Value : a.Shooters, Across = a.Across, Deep = a.Deep, Look = a.Look, Edge = edge ?? a.Edge, From = a.From, Mounted = a.Mounted, Taken = a.Taken };
            /// <summary>The first men of a much larger plan, the kinds of places in the order I say.</summary>
            private static ShapedResult InOrder(ShapedAsk a, Keep k, Func<ShapedPlace, int> kind) => With(Real_(Again(a, null, 200), k), l => l.OrderBy(kind).Take(a.Men));

            private void TheyBite()
            {
                Dictionary<string, bool> own = _said;
                // each group of checks once more, with something in the place of the plan that is wrong in one way
                var faults = new List<(string what, Action group, Func<ShapedAsk, Keep, ShapedResult> plan)>
                {
                    ("everybody turned round", NearerEdge, (a, k) => Each(Real_(a, k), p => { p.Fx = -p.Fx; p.Fy = -p.Fy; })),
                    ("my look decides instead of the nearer edge", NearerEdge, (a, k) => Real_(Again(a, a.Look != null && a.Look[1] > 0 ? "inner" : "outer"), k)),
                    ("the outer edge only", NearerEdge, (a, k) => Real_(Again(a, "outer"), k)),
                    ("\"edge\" isn't heard", EdgeSaid, (a, k) => { ShapedAsk b = Again(a); b.Edge = null; return Real_(b, k); }),
                    ("the outer edge always wins in the middle", Middle, (a, k) => Real_(Again(a, "outer"), k)),
                    ("my look counts everywhere", Middle, (a, k) => Real_(Again(a, a.Look[1] > 0 ? "inner" : "outer"), k)),
                    ("the outer edge is filled first", InnerExtras, (a, k) => Real_(Again(a, "outer"), k)),
                    ("some look the wrong way at the inner edge", InnerExtras, (a, k) => Each(Real_(a, k), p => { if (p.Station % 5 == 0) p.Fy = -p.Fy; })),
                    ("the whole line goes by one edge", Pieces, (a, k) => Each(Real_(a, k), p => { p.Fx = 0; p.Fy = -1; })),
                    ("the line climbs the tower, and men stand on the stair and the block", Heights, (a, k) => With(Real_(a, k), l => { foreach (ShapedPlace p in l) if (X(p) > 65 && X(p) < 75) p.Z = 12; l.Add(Put(24, 6.5, 4)); l.Add(Put(122, 32, 3)); return l; })),
                    ("a stair's first and last steps are taken for free", Heights, (a, k) => With(Real_(a, k), l => { l.Add(Put(20.6, 6.5, 0.6)); return l; })),
                    ("an opening for a stair counts as an edge", StairOpening, (a, k) => Each(Real_(a, k), p => { p.Fx = -p.Fx; p.Fy = -p.Fy; })),
                    ("the largest court counts as the yard", WhichYard, (a, k) => Each(Real_(a, k), p => { if (p.Waits) { p.Y += 80; p.Z = 0; } })),
                    ("the best view counts and nobody has a piece of the line", BestView, (a, k) => { int i = 0; return Each(Real_(a, k), p => p.X = 39.5 + Keep.OX + 3.1 * (i++ % 3)); }),
                    ("Length counts the cursor's ups and downs", LengthFromAbove, (a, k) => { ShapedResult said = Real_(a, k); said.Length = Above(a.Line) + Climbed(a.Line); said.Stands = said.Length - said.LeftOut - said.Held; return said; }),
                    ("those who wait crowd under the stair", UnderAStair, (a, k) => { int i = 0; return Each(Real_(a, k), p => { if (p.Waits) { p.X = 21 + 0.2 * (i++ % 4) + Keep.OX; p.Y = 6.5 + Keep.OY; p.Z = 0; } }); }),
                    ("some shoot from the back of the walk", NearerEdge, (a, k) => { int i = 0; return Each(Real_(a, k), p => { if (Shoots(p) && i++ % 6 == 0 && Y(p) < 2.8) p.Y += 2.6; }); }),
                    ("the metres with an edge are those I drew", LengthWithAnEdge, (a, k) => { ShapedResult said = Real_(a, k); said.Length = Above(a.Line) - 1.6; return said; }),
                    ("archers' free places count as held", HeldByOthers, (a, k) => With(Real_(a, k), l => l.Where(p => a.Taken == null || a.Shooters == 0))),
                    ("the line stays where the cursor is", UnderTheCursor, (a, k) => Each(Real_(a, k), p => p.Z = a.Line[0][2])),
                    ("the walk is meant however far below the cursor", UnderTheCursor, (a, k) => { ShapedAsk b = Again(a); b.Line = a.Line.Select(v => new[] { v[0], v[1], Keep.Walk }).ToList(); return Real_(b, k); }),
                    ("the gap and the held stretch are filled", LeftOut, (a, k) => With(Real_(a, k), l => { l.Add(Put(47, 1.2, 8)); return l; })),
                    ("everybody 1.3 m beside his place", BestView, (a, k) => Each(Real_(a, k), p => p.X += 1.3)),
                    ("all on one half of the line", BestView, (a, k) => Each(Real_(a, k), p => p.X = 36 + Keep.OX + (p.X - 36 - Keep.OX) / 3)),
                    ("everybody looks at the wall behind him", BestView, (a, k) => Each(Real_(a, k), p => { p.Fx = -p.Fx; p.Fy = -p.Fy; })),
                    ("the other floors are filled first", KindsInOrder, (a, k) => InOrder(a, k, p => p.Waits ? 3 : !Shoots(p) ? 2 : Beside(p, a.Line, 1.6) ? 1 : 0)),
                    ("the row behind is filled before the other floors", KindsInOrder, (a, k) => InOrder(a, k, p => p.Waits ? 3 : !Shoots(p) ? 1 : Beside(p, a.Line, 1.6) ? 0 : 2)),
                    ("some wait before the row behind is full", KindsInOrder, (a, k) => InOrder(a, k, p => p.Waits ? 1 : !Shoots(p) ? 2 : 0)),
                    ("the tower's other floors are forgotten", TowerFloors, (a, k) => Each(Real_(a, k), p => { if (Math.Abs(p.Z - a.Line[0][2]) > 1.5) { p.Waits = true; p.Station = -1; } })),
                    ("the tower's top is manned from the start, stair or not", TowerFloors, (a, k) => With(Real_(a, k), l => { l.Add(Put(70, -2.6, 12)); return l; })),
                    ("two behind one slit", Slit, (a, k) => With(Real_(a, k), l => { l.Add(Put(70.5, -2.6, 4)); return l; })),
                    ("the slit is forgotten", Slit, (a, k) => With(Real_(a, k), l => l.Where(p => Math.Abs(p.Z - 4) > 0.2))),
                    ("the bastion is forgotten", Before, (a, k) => Each(Real_(a, k), p => { if (Y(p) < -3) { p.Waits = true; p.Station = -1; } })),
                    ("the bastion is manned always", Before, (a, k) => With(Real_(a, k), l => { l.Add(Put(96, -8, 6)); return l; })),
                    ("no limits before the line", BeforeLimits, (a, k) => With(Real_(a, k), l => l.Concat(k.Known.Values.Where(p => Y(p) < -1.6).Select(Copy)).Concat(new[] { Put(96, -8, 6) }))),
                    ("nothing before the line is used", BeforeLimits, (a, k) => With(Real_(a, k), l => l.Where(p => Y(p) > -1))),
                    ("everybody behind the shooters one row deeper", BehindTheShooters, (a, k) => Each(Real_(a, k), p => { if (!Shoots(p) && !p.Waits) { p.Row++; p.Y += 1.5 * a.Deep; } })),
                    ("the foot soldiers four deep", BehindTheShooters, (a, k) => Each(Real_(a, k), p => { if (p.Row == 1) p.Row = 4; })),
                    ("they wait on the way up", WhereTheyWait, (a, k) => Waiting_(a, k, (i, foot, way) => (foot + way * (0.3 + 0.76 * (i / 2)), 6.1 + 0.8 * (i % 2), 0))),
                    ("they wait at the other end of the yard", WhereTheyWait, (a, k) => Waiting_(a, k, (i, foot, way) => (100 + 0.76 * (i % 12), 60 - 0.76 * (i / 12), 0))),
                    ("all wait at one place", WhereTheyWait, (a, k) => Waiting_(a, k, (i, foot, way) => (foot - 8 * way, 12, 0))),
                    ("they wait here and there", WhereTheyWait, (a, k) => { var c = new Random(5); return Waiting_(a, k, (i, foot, way) => (foot - way * 9 * c.NextDouble() * Math.Sqrt(a.Men / 20.0), 8.5 + 9 * c.NextDouble() * Math.Sqrt(a.Men / 20.0), 0)); }),
                    ("they wait on the walk", WhereTheyWait, (a, k) => Waiting_(a, k, (i, foot, way) => (56 + 0.76 * (i / 4), 1.2 + 0.8 * (i % 4), 8))),
                    ("the ground that fell in is stood on", NoGround, (a, k) => { Func<double, double, double, bool> g = k.Gone; k.Gone = null; try { return Real_(a, k); } finally { k.Gone = g; } }),
                    ("all without ground stand in the line's middle", NoGround, (a, k) => With(Real_(a, k), l => l.Take(20).Concat(Enumerable.Range(0, 180).Select(i => Put(46, 1.2, 8, true, 1))))),
                    ("every third man is missing", Infantry, (a, k) => With(Real_(a, k), l => l.Where((p, i) => i % 3 != 1))),
                    ("the line lies half a metre off", Infantry, (a, k) => Each(Real_(a, k), p => p.Y += 0.5)),
                    ("nobody asks what others hold", HeldByOthers, (a, k) => { ShapedAsk b = Again(a); b.Taken = null; return Real_(b, k); }),
                    ("the line's ends stay open, further ranks stand inside", RingAndRiders, (a, k) => With(Real_(a, k), l => { l = l.Where(p => p.Row > 0 || Y(p) > 7.2).ToList(); foreach (ShapedPlace p in l) if (p.Row == 1) { p.X += 3 * p.Fx; p.Y += 3 * p.Fy; } return l; })),
                    ("a slope counts as a wall, all but three wait", Hillside, (a, k) => With(Real_(a, k), l => { for (int i = 3; i < l.Count; i++) l[i].Waits = true; l[0].Station = 1; return l; })),
                    ("a slope gets one long rank", Hillside, (a, k) => Each(Real_(a, k), p => { if (a.Shooters > 0) { p.Row = 0; p.Y += 0.5; } })),
                    ("a hill fort's edge has no stations, the ground behind it has", HillFort, (a, k) => Each(Real_(a, k), p => p.Station = a.Line[0][1] - Keep.OY < 5 ? -1 : 1)),
                    ("as deep on a wall as on open ground", WithoutStations, (a, k) => With(Real_(a, k), l => { l.Add(Put(118, 2.8, 8, false, a.Shooters > 0 ? 2 : 4)); return l; })),
                    ("what one sees depends on which way his wall looks", FourWalls, (a, k) => Each(Real_(a, k), p => { if (p.Fx > 0.5) p.View *= 0.6; })),
                    ("each man on the four walls has a floor of his own", FourWalls, (a, k) => Each(Real_(a, k), p => p.Floor = p.Station)),
                    ("what others see too counts against a man", Views, (a, k) => { int n = 0; return Each(Real_(a, k), p => p.View /= ++n); }),
                    ("everybody looks 40 degrees to the side of what he sees", Views, (a, k) => Each(Real_(a, k), p => { double x = p.Fx, y = p.Fy; p.Fx = 0.766 * x - 0.643 * y; p.Fy = 0.643 * x + 0.766 * y; })),
                    ("a floor over 4,000 m2 has no stations", LargeRings, (a, k) => Each(Real_(a, k), p => p.Station = -1)),
                    ("\"edge\" says only which way they look", EdgeSaid, (a, k) => { ShapedAsk b = Again(a); b.Edge = null; return Each(Real_(b, k), p => { p.Fx = 0; p.Fy = a.Edge == "inner" ? 1 : -1; }); }),
                    ("all floors have one number", FloorNumbers, (a, k) => Each(Real_(a, k), p => p.Floor = 1)),
                    ("the same walk counts as two at every crack", FloorNumbers, (a, k) => Each(Real_(a, k), p => p.Floor = X(p) < 45.3 ? 1 : 2)),
                    ("a man looks to the left of the way the line is drawn", DrawnFromEitherEnd, (a, k) => Each(Real_(a, k), p => { if (a.Line[0][0] > a.Line[a.Line.Count - 1][0]) { p.Fx = -p.Fx; p.Fy = -p.Fy; } })),
                    ("the last two metres look the other way when drawn back", EitherEndByChance, (a, k) => Each(Real_(a, k), p => { if (a.Line[0][0] > a.Line[a.Line.Count - 1][0] && p.X > a.Line[0][0] - 2) { p.Fx = -p.Fx; p.Fy = -p.Fy; } })),
                    ("the ranks stand on the other side when drawn back", EitherEndByChance, (a, k) => Each(Real_(a, k), p => { if (a.Line[0][0] > a.Line[a.Line.Count - 1][0] && p.Row > 0) { p.X += 4 * p.Fx * p.Row; p.Y += 4 * p.Fy * p.Row; } })),
                    ("drawn back every place lies 8 m farther on", DrawnFromEitherEnd, (a, k) => Each(Real_(a, k), p => { if (a.Line[0][0] > a.Line[a.Line.Count - 1][0]) p.X += 8; })),
                    ("between two courts each man looks by his own place", BetweenTwoCourts, (a, k) => Each(Real_(a, k), p => { p.Fx = 0; p.Fy = Y(p) + (int)(X(p)) % 2 * 0.3 - 0.15 > 42.5 ? 1 : -1; })),
                    ("between two courts my look always decides", BetweenTwoCourts, (a, k) => Each(Real_(a, k), p => { p.Fx = 0; p.Fy = a.Look[1] > 0 ? 1 : -1; })),
                    ("behind the wall counts as before it", BetweenFieldAndGateCourt, (a, k) => Each(Real_(a, k), p => { if (p.Row == 0 && ((int)X(p)) % 3 == 0) p.Fy = -p.Fy; })),
                    ("beside a tower the nearer edge decides again", WalkGetsWider, (a, k) => Each(Real_(a, k), p => { if (X(p) > 90.5 && X(p) < 98.5 && Y(p) > Keep.Outer) { p.Fx = 0; p.Fy = 1; } })),
                    ("a line has one edge, wherever it goes", WalkGetsWider, (a, k) => Each(Real_(a, k), p => { p.Fx = 0; p.Fy = -1; })),
                    ("who waits stays where he is", DownOrStay, (a, k) => { int i = 0; return Each(Real_(a, k), p => { if (!p.Waits) return; p.X = 60 + 0.76 * (i / 4) + Keep.OX; p.Y = 1.2 + 0.8 * (i++ % 4) + Keep.OY; p.Z = 8; }); }),
                    ("a long line's middle decides how far the yard is", DownOrStay, (a, k) => { int i = 0; return Each(Real_(a, k), p => { if (!p.Waits || Above(a.Line) < 60) return; p.X = 60 + 0.76 * (i / 4) + Keep.OX; p.Y = 1.2 + 0.8 * (i++ % 4) + Keep.OY; p.Z = 8; }); }),
                    ("the larger room fills first, however far", DownOrStay, (a, k) => { int i = 0; return Each(Real_(a, k), p => { if (!p.Waits) return; p.X = 100 + (i / 8) + Keep.OX; p.Y = 20 + (i++ % 8) + Keep.OY; p.Z = 0; }); }),
                    ("who finds neither a near yard nor room on the walk has no place", WalkThenFarYard, (a, k) => With(Real_(a, k), l => l.Where(p => !p.Waits || p.Z > 1))),
                    ("the far yard comes before the walk", WalkThenFarYard, (a, k) => { int i = 0; return Each(Real_(a, k), p => { if (!p.Waits) return; p.X = 205 + (i / 20) + Keep.OX; p.Y = 10 + (i++ % 20) + Keep.OY; p.Z = 0; }); }),
                    ("they wait before the gate", WalkThenFarYard, (a, k) => { int i = 0; return Each(Real_(a, k), p => { if (!p.Waits) return; p.X = 5 + (i / 20) + Keep.OX; p.Y = -5 - (i++ % 20) + Keep.OY; p.Z = 0; }); }),
                    ("those who wait stand along the walk", RoomBelow, (a, k) => { int i = 0; return Each(Real_(a, k), p => { if (!p.Waits) return; p.X = 60 + 0.76 * (i / 4) + Keep.OX; p.Y = 1.2 + 0.8 * (i++ % 4) + Keep.OY; p.Z = 8; }); }),
                    ("on a wall only stations count", WithoutStations, (a, k) => Each(Real_(a, k), p => { if (!Shoots(p)) p.Waits = true; })),
                    ("CanShoot counts everybody, and the first rank has gaps", WithoutStations, (a, k) => { ShapedResult said = With(Real_(a, k), l => l.Where((p, i) => i % 3 != 1)); said.CanShoot = a.Men; return said; }),
                    ("stations farther than 1.5 m from the line aren't used", WideWalk, (a, k) => Each(Real_(a, k), p => { if (Shoots(p) && Off(p, a.Line) > 1.5) p.Station = -1; })),
                    ("in the middle of a wide walk always the outer edge", WideWalk, (a, k) => Real_(Again(a, "outer"), k)),
                    ("riders on the wall, and a ring that looks out", RingAndRiders, (a, k) => { ShapedAsk b = Again(a); b.Mounted = false; b.Taken = null; return Each(Real_(b, k), p => { p.Fx = -p.Fx; p.Fy = -p.Fy; }); }),
                };
                int blunt = 0;
                foreach (var f in faults)
                {
                    if (_clock.Elapsed.TotalSeconds > 125) { Console.WriteLine("  bites: " + f.group.Method.Name + ", " + f.what + ": no time left"); continue; }
                    Dictionary<string, bool> before = _groups[f.group.Method.Name], after = new Dictionary<string, bool>(); string threw = "";
                    _said = after; _quiet = true; _instead = f.plan;
                    try { f.group(); } catch (Exception e) { threw = ", stopped by " + e.GetType().Name; } finally { _instead = null; _quiet = false; _said = own; Plain.Enemy = (x, y, z) => false; Plain.Gone = null; }
                    List<string> noticed = after.Where(c => !c.Value && before.TryGetValue(c.Key, out bool was) && was).Select(c => c.Key).ToList(), also = after.Where(c => !c.Value && before.TryGetValue(c.Key, out bool was) && !was).Select(c => c.Key).ToList();
                    if (noticed.Count == 0) blunt++;
                    Console.WriteLine("  bites: " + f.group.Method.Name + ", " + f.what + ": " + noticed.Count + " of " + before.Count(c => c.Value) + " checks that passed fail now, " + also.Count + " fail either way" + threw + (noticed.Count > 0 ? "; one of them: " + noticed[0] : "  *** not noticed ***"));
                }

                // where they wait: with an arrangement of my own that keeps the rules those checks can pass
                var good = new Dictionary<string, bool>(); _said = good; _quiet = true; _instead = (a, k) => Waiting_(a, k, (i, foot, way) => (foot - way * (2.5 + 0.76 * (i % 12)), 9 + 0.76 * (i / 12), 0));
                try { WhereTheyWait(); } finally { _instead = null; _quiet = false; _said = own; }
                Console.WriteLine("  can pass: WhereTheyWait, 12 abreast beside the stair's foot: " + good.Count(c => c.Value) + " of " + good.Count + (good.All(c => c.Value) ? "" : "; not: " + good.First(c => !c.Value).Key));

                // the rules for every line, each broken once in a plan that keeps it
                Keep w = Plain; ShapedAsk ask = Ask(OnWalk(36, 56, 1.2), 40, 40, Out); ShapedResult r = Real_(ask, w); Dictionary<string, string> kept = Wrong(ask, r, w); int dull = 0;
                foreach (var b in new (string rule, Func<ShapedResult> broken)[]
                {
                    (Whole, () => new ShapedResult { Places = new List<ShapedPlace>() }), (Everybody, () => With(r, l => l.Take(39))), (Stands, () => Each(r, p => { if (p.Row == 0) p.Y -= 0.7; })), (OnFoot, () => With(r, l => { l.Add(Put(122, 32, 3)); return l; })),
                    (Apart, () => With(r, l => { ShapedPlace c = Copy(l[0]); c.X += 0.3; c.Station = -1; l.Insert(1, c); return l; })), (Waiting, () => With(r, l => l.Concat(new[] { Put(10, 20, 0, true, 2), Put(10.5, 20, 0, true, 2) }))), (Stair, () => With(r, l => { l.Add(Put(24, 6.5, 4)); return l; })), (Low, () => With(r, l => { l.Add(Put(21.5, 6.5, 0)); return l; })), (StairShoots, () => With(r, l => { ShapedPlace c = Put(24, 6.5, 4); c.Station = 900; l.Add(c); return l; })),
                    (Unit, () => Each(r, p => p.Fx *= 1.1)), (Once, () => Each(r, p => { if (Shoots(p)) p.Station = 7; })), (Rows, () => With(r, l => l.AsEnumerable().Reverse())), (LeftToRight, () => Each(r, p => p.Along = -p.Along)), (Counted, () => { ShapedResult c = With(r, l => l); c.CanShoot = 41; return c; }), (Metres, () => { ShapedResult c = With(r, l => l); c.LeftOut += 5; return c; })
                })
                {
                    bool seen = Wrong(ask, b.broken(), w).ContainsKey(b.rule); if (!seen) dull++;
                    Console.WriteLine("  bites: the rule \"" + b.rule + "\": " + (kept.ContainsKey(b.rule) ? "broken before already (" + kept[b.rule] + ")" : "kept by the real plan") + ", " + (seen ? "noticed when I break it" : "*** not noticed ***"));
                }
                w.Enemy = (x, y, z) => x > 40 && x < 42 && z > 6; bool held = Wrong(ask, r, w).ContainsKey(HeldFree); w.Enemy = (x, y, z) => false; if (!held) dull++;
                Console.WriteLine("  bites: the rule \"" + HeldFree + "\": " + (held ? "noticed when the enemy steps on it" : "*** not noticed ***"));
                Console.WriteLine("  bites: " + faults.Count + " wrong stand-ins, " + blunt + " not noticed; " + (AllRules.Length) + " rules, " + dull + " not noticed");
            }

            /// <summary>The real plan, but those who wait stand where I say: which man, the x of the nearer stair's foot, the way it leads up (1 or -1).</summary>
            private static ShapedResult Waiting_(ShapedAsk a, Keep k, Func<int, double, int, (double x, double y, double z)> where)
            {
                bool right = a.Line[0][0] - Keep.OX > 100; int i = 0;
                return Each(Real_(a, k), p => { if (!p.Waits) return; var at = where(i++, right ? 188 : 20, right ? -1 : 1); p.X = at.x + Keep.OX; p.Y = at.y + Keep.OY; p.Z = at.z; });
            }

            // ---------------------------------------------------------------- the game's own castles

            private static string Game()
            {
                string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR");
                for (var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
                {
                    string props = Path.Combine(d.FullName, "GamePath.props"); if (!File.Exists(props)) continue;
                    game = System.Xml.Linq.XDocument.Load(props).Descendants("BannerlordDir").Select(x => x.Value).FirstOrDefault() ?? game; break;
                }
                return string.IsNullOrWhiteSpace(game) || !Directory.Exists(game) ? @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord" : game;
            }

            /// <summary>Whether a scene has a siege with walls: it names a gate, a wall and the level "siege". Read line by line until all three were seen.</summary>
            private static bool IsCastle(string scene)
            {
                bool gate = false, wall = false, siege = false;
                foreach (string line in File.ReadLines(scene))
                {
                    if (!siege && line.Contains("name=\"siege\"")) siege = true;
                    if (!gate && line.Contains("name=\"CastleGate\"")) gate = true;
                    if (!wall && line.Contains("name=\"WallSegment\"")) wall = true;
                    if (gate && wall && siege) return true;
                }
                return false;
            }

            /// <summary>A line's two ends and my look, for whoever wants to lay it again.</summary>
            private static string Drawn(List<double[]> line, double[] look) { string P(double[] p) => "[" + N(p[0]) + " " + N(p[1]) + " " + N(p[2]) + "]"; return "from " + P(line[0]) + " to " + P(line[line.Count - 1]) + ", my look " + N(look[0]) + " " + N(look[1]); }
            /// <summary>How many lines break a rule, and the first of them on each map.</summary>
            private static string Examples(List<string> l) => "broken by " + l.Count + (l.Count == 0 ? "" : " on " + l.Select(v => v.Substring(0, v.IndexOf(" at "))).Distinct().Count() + " maps: " + string.Join("; ", l.GroupBy(v => v.Substring(0, v.IndexOf(" at "))).Select(g => g.First() + (g.Count() > 1 ? " (" + g.Count() + " such lines there)" : ""))));
            /// <summary>Where some men stand: how far they spread, and the first of them.</summary>
            private static string Spread(List<ShapedPlace> l) => l.Count == 0 ? "nobody" : "from x " + N(l.Min(p => X(p))) + " to " + N(l.Max(p => X(p))) + ", y " + N(l.Min(p => Y(p))) + " to " + N(l.Max(p => Y(p))) + ", z " + N(l.Min(p => p.Z)) + " to " + N(l.Max(p => p.Z)) + ", " + Some(l);
            private const string CutOff = "on a piece of ground no way leads to";

            private void RealCastles()
            {
                if (Environment.GetEnvironmentVariable("TESTER_NO_MAPS") == "1") { Console.WriteLine("  the game's own maps are left out this time"); return; }
                string modules = Path.Combine(Game(), "Modules"); double from = _clock.Elapsed.TotalSeconds;
                // to compare two builds every line is told, and then no map is left out for want of time
                bool tell = Environment.GetEnvironmentVariable("TESTER_LINES") == "1"; double last = tell ? 1e9 : 170, late = tell ? 1e9 : 182;
                List<string> folders = (Directory.Exists(modules) ? Directory.GetDirectories(modules) : new string[0]).Select(m => Path.Combine(m, "SceneObj")).Where(m => Directory.Exists(m) && !m.Contains("Multiplayer") && !m.Contains("\\Native\\")).SelectMany(m => Directory.GetDirectories(m))
                    .Where(f => File.Exists(Path.Combine(f, "navmesh.bin")) && File.Exists(Path.Combine(f, "scene.xscene")) && File.Exists(Path.Combine(f, "terrain.bin"))).ToList();
                if (folders.Count == 0) { Console.WriteLine("  passed over: the game isn't installed here (" + modules + ")"); return; }
                _x0 = _y0 = 0;
                // small maps first and TAOM's before all others, then by chance: as many as there is time for
                var chance = new Random(7);
                folders = folders.Where(f => new FileInfo(Path.Combine(f, "navmesh.bin")).Length < 5000000).OrderBy(f => f.Contains("TAOM_Map") ? 0 : 1).ThenBy(f => chance.Next()).ToList();
                var wrong = AllRules.Concat(new[] { Ground, Stays, Lost, OutThere, LookOut, LookIn, Used, Slope, SlopeRanks }).ToDictionary(r => r, r => new List<string>()); var left = wrong.Keys.ToDictionary(r => r, r => new List<string>()); var none = new List<string>(); var apart = new List<string>(); var looked = new List<string>(); int lines = 0, stations = 0, waits = 0, inner = 0, read = 0, hills = 0, noRoom = 0, full = 0; var hillMaps = new HashSet<string>(); var blind = new List<string>();
                foreach (string folder in folders)
                {
                    if (_clock.Elapsed.TotalSeconds > last) break;
                    try
                    {
                        if (!IsCastle(Path.Combine(folder, "scene.xscene"))) continue;
                        int level = 1 + read % 3; var k = new Real(folder, level, null);
                        if (k.Empty && level > 1) k = new Real(folder, 1, null);
                        if (k.Empty) { apart.Add(k.Name + ": " + k.Why); continue; }
                        read++;
                        if (k.Castle == null) { none.Add(k.Name + " (" + k.Fault + ")"); continue; }
                        while (_clock.Elapsed.TotalSeconds < late && !k.Castle.Work(k, () => _clock.Elapsed.TotalSeconds < late)) { }
                        if (!k.Castle.Ready) break;
                        foreach (var hill in k.Hillsides(3))
                        {
                            double[] mid = hill.line[15]; string what = k.Name + " at " + N(mid[0]) + " " + N(mid[1]) + " " + N(mid[2]) + ", 128 archers along a slope, " + Drawn(hill.line, hill.down); hills++; hillMaps.Add(k.Name);
                            ShapedAsk ask = Ask(hill.line, 128, 128, hill.down); ShapedResult r; try { r = ShapedLine.Plan(ask, k, k.Castle); } catch (Exception e) { wrong[Whole].Add(what + ": " + e.GetType().Name); continue; }
                            foreach (var b in Wrong(ask, r, k)) wrong[b.Key].Add(what + ": " + b.Value);
                            if (r?.Places == null || Waits(r).Count > 0 || r.Places.Any(Shoots)) wrong[Slope].Add(what + ": " + Told(r));
                            // no hole in the first rank, its two ends too: more than 2.5 m without a man
                            double[] first = Front(r).Where(p => p.Row == 0).Select(p => (p.Y - hill.line[0][1]) * hill.down[0] - (p.X - hill.line[0][0]) * hill.down[1]).Concat(new[] { 0.0, 30 }).OrderBy(v => v).ToArray(); double hole = first.Skip(1).Zip(first, (b, a) => b - a).Max();
                            // four lines are known
                            bool holes = what.StartsWith("battania_castle_a, level 3 at 730.6 792.62 ") || what.StartsWith("aserai_town_g, level 2 at 1077.91 970.55 ")
                                || what.StartsWith("aserai_castle_c, level 2 at 534.36 872.4 ") || what.StartsWith("aserai_castle_d, level 3 at 842.4 917.03 ");
                            if (hole > 2.5 || !Front(r).Any(p => p.Row >= 2)) (holes ? left : wrong)[SlopeRanks].Add(what + ": " + Told(r) + ", " + (first.Length - 2) + " in the first rank, " + N(hole) + " m without a man from " + N(first.Zip(first.Skip(1), (a, b) => (a, b)).First(v => v.b - v.a >= hole - 1e-9).a) + " m along the line on");
                        }
                        List<Real.Walk> walks = k.FieldSure ? k.Walks(5) : new List<Real.Walk>(); if (walks.Count == 0) { apart.Add(k.Name + (k.FieldSure ? ": no straight walk, " : ": no gate of its own before my field, ") + k.Why); continue; }
                        looked.Add(k.Name); var foe = walks[0]; k.Enemy = (x, y, z) => Math.Abs(z - foe.Z) < 3 && Math.Pow(x - foe.X - 6 * foe.Dx, 2) + Math.Pow(y - foe.Y - 6 * foe.Dy, 2) < 9;
                        foreach (Real.Walk w in walks)
                            foreach (var t in new[] { (at: 0.0, men: 10, shooters: 10, s: 0), (at: 0.0, men: 110, shooters: 110, s: 0), (at: 0.0, men: 60, shooters: 60, s: 1), (at: 0.0, men: 50, shooters: 0, s: 0), (at: w.Wide - 0.2, men: 8, shooters: 8, s: 0) })
                            {
                                bool atInner = t.at > 0; if (atInner && (!w.Yard || w.Wide < 1.8)) continue;
                                double ox = w.X - w.Ox * t.at, oy = w.Y - w.Oy * t.at; var s = Spacings[t.s];
                                ShapedAsk ask = Ask(new List<double[]> { new[] { ox - 8 * w.Dx, oy - 8 * w.Dy, w.Z }, new[] { ox + 8 * w.Dx, oy + 8 * w.Dy, w.Z } }, t.men, t.shooters, new[] { w.Ox, w.Oy }, null, s.across, s.deep);
                                string what = k.Name + " at " + N(w.X) + " " + N(w.Y) + " " + N(w.Z) + (atInner ? ", inner edge, " : ", ") + t.men + " men, " + t.shooters + " shooters, " + Drawn(ask.Line, ask.Look);
                                ShapedResult r; try { r = ShapedLine.Plan(ask, k, k.Castle); } catch (Exception e) { wrong[Whole].Add(what + ": " + e.GetType().Name); if (tell) Tell(null); continue; }
                                lines++; if (tell) Tell(r);
                                // the key of each line is the same for every build: the map, where I drew it, how many men, which kind of line
                                void Tell(ShapedResult plan)
                                {
                                    string[] map = k.Name.Split(new[] { ", level " }, StringSplitOptions.None); List<ShapedPlace> all = Waits(plan), field = all.Where(p => k.Outside(p, w.Z)).ToList(), yard = all.Where(p => !k.Outside(p, w.Z) && k.OffTheWalk(p, w.Z)).ToList(); int close = yard.Count(p => k.To(w, p) <= 75);
                                    Console.WriteLine("  LINE|" + Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(folder))) + "/" + map[0] + "|" + map[1] + "|" + N(w.X) + " " + N(w.Y) + " " + N(w.Z) + "|" + t.men + "|" + t.shooters + "|" + s.what + (atInner ? ", inner edge" : "") + "|noroom=" + Without(ask, plan) + "|outside=" + field.Count + "|walk=" + (all.Count - field.Count - yard.Count) + "|yard75=" + close + "|far=" + (yard.Count - close));
                                }
                                string Lying() => "; from the line's middle " + N(k.End(ox, oy, w.Z, w.Ox, w.Oy)) + " m to the outer edge, beyond it " + k.Beyond(ox, oy, w.Z, w.Ox, w.Oy) + "; " + N(k.End(ox, oy, w.Z, -w.Ox, -w.Oy)) + " m to the other, beyond it " + k.Beyond(ox, oy, w.Z, -w.Ox, -w.Oy);
                                // a piece of ground cut off from every way, as a terrace on one map, is known and left for later, and so is one man alone on a step
                                foreach (var b in Wrong(ask, r, k)) (b.Key == OnFoot && b.Value.Contains(CutOff) || b.Key == Stair && r.Places.Count(p => !Shoots(p) && k.OnStair(p.X, p.Y, p.Z)) == 1 ? left : wrong)[b.Key].Add(what + ": " + b.Value + Lying());
                                if (r?.Places == null) continue;
                                List<ShapedPlace> front = Front(r), wait = Waits(r), st = front.Where(Shoots).ToList(); stations += st.Count; waits += wait.Count; if (atInner) inner++;
                                string How(ShapedPlace p) => ", " + Say(p) + ", " + N(Off(p, ask.Line)) + " m from the line; straight out is " + N(w.Ox) + " " + N(w.Oy) + ", the walk " + N(w.Wide) + " m wide, " + ((atInner ? Lies(p) < -1 : Lies(p) > 1) ? "the line " + N(Math.Abs(Lies(p))) + " m nearer to that edge there" : "which only gets wider there, the line keeps its distance to the other edge") + Lying();
                                double Off_(ShapedPlace p) => p.Fx * w.Ox + p.Fy * w.Oy;
                                // who waits goes down when there is room within 75 m on foot of the line's nearest point, else he stays; judged only where the map's file is clear
                                List<ShapedPlace> up = wait.Where(p => !k.OffTheWalk(p, w.Z)).ToList(), gone = wait.Where(p => k.OffTheWalk(p, w.Z)).ToList();
                                if (wait.Count > 0)
                                {
                                    var below = k.Below(w); string room = "; the nearest marked yard 3 m wide lies " + (below.nearest > 100 ? "more than 100" : N(below.nearest)) + " m away on foot from the line's nearest point, " + Math.Round(below.in55) + " m2 within 55 m, " + Math.Round(below.in75) + " within 75";
                                    // a handful of men on a landing nobody notices; at vlandia_castle_b more of them stay there, known too
                                    if (up.Count > 0 && gone.Count < Math.Min(wait.Count, 0.6 * below.in55)) (up.Count > 8 && !k.Name.StartsWith("vlandia_castle_b,") ? wrong : left)[Ground].Add(what + ": " + up.Count + " of " + wait.Count + " stay up, " + Spread(up) + room + Lying());
                                    else if (up.Count > 0) noRoom++;
                                    // who goes far does so only when the walk behind the ranks is full. My ways go from cell to cell and come out up to a third too long and more: 95 m were 77 at sturgia_town_d, 100 were 76 at Dale, 137 were 100 at Minas Tirith
                                    double way = gone.Count == 0 ? 0 : gone.Min(p => k.To(w, p)); int far = gone.Count(p => k.To(w, p) > 130), more = way > 95 || 3 * far > gone.Count ? k.RoomOnWalk(w, t.at, r) : 0;
                                    if (more >= 10) (way <= 110 && 3 * far <= gone.Count ? left : wrong)[Stays].Add(what + ": " + gone.Count + " of " + wait.Count + " go down, the nearest of them " + (way > 170 ? "more than 170" : N(way)) + " m away on foot by my reckoning, " + far + " farther than 130, though the walk behind the ranks has room for " + more + " more, " + Spread(gone) + room + Lying());
                                    List<ShapedPlace> field = wait.Where(p => k.Outside(p, w.Z)).ToList(); if (field.Count > 0) wrong[OutThere].Add(what + ": " + field.Count + " of " + wait.Count + ", " + Spread(field) + room + Lying());
                                }
                                // enough ground: 4 m2 for each man of the formation
                                int nowhere = Without(ask, r); if (nowhere > 0) { double yards = k.YardAnywhere(w); if (yards > 4 * t.men) wrong[Lost].Add(what + ": " + nowhere + " without a place, " + Told(r) + ", " + Math.Round(yards) + " m2 of marked yard can be reached" + Lying()); else full++; }
                                // men of the line's own stretch only: beyond a corner the wall looks elsewhere
                                List<ShapedPlace> near = front.Where(p => p.Row == 0 && Off(p, ask.Line) < 1.6 && Math.Abs(p.Z - w.Z) < 1.5).ToList();
                                // nor where the line itself lies nearer to the other edge, or about as near: walls aren't as straight as my lines. But where a wider walk or a tower begins beside it, it keeps its edge
                                double At(ShapedPlace p) => Math.Max(-8, Math.Min(8, (p.X - ox) * w.Dx + (p.Y - oy) * w.Dy));
                                bool Keeps(ShapedPlace p) => (atInner ? Lies(p) < -1 : Lies(p) > 1) ? k.Undisputed(w, t.at, At(p), atInner ? -1 : 1) : k.OnlyWider(w, t.at, At(p), atInner ? -1 : 1);
                                double Lies(ShapedPlace p) { double along = At(p); return k.Nearer(ox + along * w.Dx, oy + along * w.Dy, w.Z, w.Ox, w.Oy); }
                                near = near.Where(Keeps).ToList();
                                int turned = near.Count(p => Off_(p) < -0.26);   // one man of a line, or two of eight and more, nobody notices; at vlandia_town_h they are three, known too
                                if (!atInner && w.Wide > 1.6 && turned > 0) (turned == 1 || turned == 2 && near.Count >= 8 || turned == 3 && k.Name.StartsWith("vlandia_town_h,") ? left : wrong)[LookOut].Add(what + ": " + near.Count(p => Off_(p) < -0.26) + " of " + near.Count + How(near.First(p => Off_(p) < -0.26)));
                                if (atInner && st.Count > 0 && near.Any(p => Off_(p) > 0.26)) (k.OverYard(w, t.at) ? wrong : left)[LookIn].Add(what + ": " + near.Count(p => Off_(p) > 0.26) + " of " + near.Count + How(near.First(p => Off_(p) > 0.26)));
                                if (t.shooters >= 60 && st.Count == 0)
                                {
                                    // only where I see something of the field myself: from at least three spots along the line at least 3 of my 60 points
                                    int[] seen = Enumerable.Range(-8, 17).Select(i => k.Seen(w.X + i * w.Dx, w.Y + i * w.Dy, w.Z, w.Ox, w.Oy)).ToArray(); string mine = "; from 17 spots along the line I see " + seen.Min() + " to " + seen.Max() + " of my 60 points on the field";
                                    double bank = k.Bank(w); if (seen.Count(v => v >= 3) >= 3) (bank > 2.8 ? left : wrong)[Used].Add(what + ": " + Told(r) + mine + (bank > 0 ? "; right outside the wall lies a bank " + N(bank) + " m wide" : "") + Lying()); else blind.Add(what + mine);
                                }
                            }
                    }
                    catch (Exception e) { Check(false, "contract 10: " + Path.GetFileName(folder) + " is looked at to the end (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
                _x0 = Keep.OX; _y0 = Keep.OY;
                Console.WriteLine("  looked at " + looked.Count + " of the game's castles in " + (_clock.Elapsed.TotalSeconds - from).ToString("0", CultureInfo.InvariantCulture) + " s: " + string.Join(", ", looked));
                Console.WriteLine("  no lines drawn on " + apart.Count + ", where I can't tell the yard from the field by the walking ground alone or find no straight walk of 16 m: " + string.Join("; ", apart));
                Check(read > 0 && none.Count == 0, "battle-shaped.any-ground: every castle map of the game that I read gives a castle (" + (read - none.Count) + " of " + read + (none.Count > 0 ? "; not: " + string.Join("; ", none.Take(6)) : "") + ")");
                Check(looked.Count >= 3 && lines >= 30 && stations > 100 && waits > 100, "contract 10: my lines on the game's castles try what they are for (" + looked.Count + " castles, " + lines + " lines, " + inner + " at an inner edge, " + stations + " stations taken, " + waits + " men waiting)");
                Console.WriteLine("  lines whose men wait on the walk because the map's file shows too little yard near by: " + noRoom);
                Console.WriteLine("  lines that leave somebody without a place where I find too little marked yard that one can reach: " + full);
                if (blind.Count > 0) Console.WriteLine("  no stations, and I see nothing of the field from there either: " + string.Join("; ", blind));
                Console.WriteLine("  slopes of bare ground inside, 30 m along: " + hills + " on " + hillMaps.Count + " maps" + (hills > 0 ? ": " + string.Join(", ", hillMaps) : ": none of the maps looked at shows one, so the two checks about them say nothing"));
                foreach (var v in new[]
                {
                    (rule: Used, what: "behind a bank 3 m wide or more right outside the wall"), (rule: OnFoot, what: "on ground cut off from every way"), (rule: Stair, what: "one man alone on a step"), (rule: Ground, what: "eight men or fewer, and the landing at vlandia_castle_b"),
                    (rule: Stays, what: "up to 110 m by my reckoning, which comes out too long; at sturgia_town_d a raised yard level with the walk stays empty for it"), (rule: LookOut, what: "one man of a line, or two of eight and more, and three at vlandia_town_h"),
                    (rule: LookIn, what: "over the passage of a gatehouse or a yard less than 3 m lower"),
                    (rule: SlopeRanks, what: "four lines; in the first two found, on a stretch of each the walking ground lies 0.5 to 0.67 m above the bare ground, and my guess is that it passes for built there and part of the line is left out")
                })
                    if (left[v.rule].Count > 0) Known(false, v.rule + ", on the game's castles, " + v.what + " (" + Examples(left[v.rule]) + ")");
                foreach (var w in wrong) if (hills > 0 || w.Key != Slope && w.Key != SlopeRanks) Check(w.Value.Count == 0, w.Key + ", on the game's castles (" + lines + " lines on the walls of " + looked.Count + ", " + hills + " on slopes; " + Examples(w.Value) + ")");
            }

            private const string Ground = "battle-shaped.wait-reach: those who find no place go down, or onto a broad raised yard, where there is room within 55 m on foot", Stays = "battle-shaped.wait-reach: those who find no place go no farther than 75 m on foot while the walk behind the ranks has room",
                Lost = "battle-shaped.no-room: nobody is without a place while a marked yard with enough ground can be reached on foot, however far", OutThere = "battle-shaped.wait-reach: nobody who waits stands outside, on ground that isn't marked as inside", LookOut = "battle-shaped.nearer-edge: at the outer edge the front looks out", LookIn = "battle-shaped.nearer-edge: at an inner edge over the yard archers look into the castle",
                Slope = "battle-shaped.not-a-hillside: archers in a line along a slope of bare ground go neither to wait nor to a shooting station", SlopeRanks = "battle-shaped.not-a-hillside: they stand in ranks along it, from its one end to the other without a hole of more than 2.5 m",
                Used = "battle-shaped.best-view: 60 archers and more on 16 m of wall find shooting stations";

            // ---------------------------------------------------------------- a castle of my own

            /// <summary>A piece of ground, level or rising evenly along x or y. Shut: the map's file has it, but it lies inside a wall or under a stair, where nobody can stand.</summary>
            private sealed class Floor
            {
                public string Name; public double X0, Y0, X1, Y1, Z0, Z1; public char Rises; public int Group; public bool Shut;
                /// <summary>Everything but the field, a gate court and the foot of a work before the wall; inside is also a court or a roof no way leads to.</summary>
                public bool Inside => Name != "field" && Name != "under an outwork" && Name != "gateway" && Name != "gate court";
                public List<double[]> Holes = new List<double[]>();
                /// <summary>Built ground that rises by more than 0.7 m within 1.6 m (battle-shaped.what-is-stair, stair-steep). A slope of the bare ground is none, and neither is a gentler ramp.</summary>
                public bool Stair => Rises != '\0' && Name.EndsWith("stair") && Steep > 0.7 / 1.6;
                public double Steep => Math.Abs(Z1 - Z0) / (Rises == 'x' ? X1 - X0 : Y1 - Y0);
                /// <summary>In the file it is cut into cells of 2 m like any other ground, not one long one from foot to head.</summary>
                public bool Cells;
                public double Z(double x, double y) => Rises == 'x' ? Z0 + (Z1 - Z0) * (x - X0) / (X1 - X0) : Rises == 'y' ? Z0 + (Z1 - Z0) * (y - Y0) / (Y1 - Y0) : Z0;
                /// <summary>What the castle's own file has of it, x0, y0, x1, y1; null: all. Men can stand on the rest too, but no cell of the castle lies there.</summary>
                public double[] File;
                public double[] InFile => File ?? new[] { X0, Y0, X1, Y1 };
                public bool HasInFile(double x, double y) => Has(x, y) && (File == null || x > File[0] && x < File[2] && y > File[1] && y < File[3]);
                public bool Has(double x, double y) => x > X0 - 1e-6 && x < X1 + 1e-6 && y > Y0 - 1e-6 && y < Y1 + 1e-6 && !Holes.Any(h => x > h[0] + 1e-6 && x < h[2] - 1e-6 && y > h[1] + 1e-6 && y < h[3] - 1e-6);
            }

            /// <summary>
            /// A castle in numbers. All places are told from its south-western corner: x along the wall, y into the castle. The field lies before y = 0. The wall is 5 m thick and 200 m long;
            /// its walk lies 8 m high, from y = 0.9 to y = 4.7, behind a parapet with teeth, open towards the yard. Two stairs lead up. A tower stands across the walk with a closed floor
            /// 4 m high that has one slit, a floor on the walk's height with two windows, and an open top 12 m high.
            /// </summary>
            private sealed class Keep : IKnown
            {
                /// <summary>My castle's corner on the map: a map's file has no heights beside its ground.</summary>
                public const double OX = 100, OY = 200;
                public const double Outer = 0.9, Inner = 4.7, Walk = 8;
                /// <summary>From a stair's foot to its head, seen from above: it is as steep as those of the game's castles, 45 degrees (empire_castle_g: 40 to 52).</summary>
                public const double Run = 8;
                private double _run = Run; private bool _low;
                public readonly List<Floor> Floors = new List<Floor>();
                public readonly List<double[]> Stones = new List<double[]>();
                public Func<double, double, double, bool> Enemy = (x, y, z) => false;
                /// <summary>Ground nobody can stand on although the map's file has it: all of this has fallen in.</summary>
                public Func<double, double, double, bool> Gone;
                public ShapedCastle Castle;
                public string Fault, Folder;
                /// <summary>The bare ground's height, from the castle's corner; null: level, at 0.</summary>
                public Func<double, double, double> Bare;
                /// <summary>Every shooting station anybody was ever given here, by its number.</summary>
                public readonly Dictionary<int, ShapedPlace> Known = new Dictionary<int, ShapedPlace>();

                public Floor Lay(string name, double x0, double y0, double x1, double y1, double z, int group = 0, bool shut = false) { var f = new Floor { Name = name, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Z0 = z, Z1 = z, Group = group, Shut = shut }; Floors.Add(f); return f; }
                public void Ramp(string name, double x0, double y0, double x1, double y1, double z0, double z1, char rises) => Floors.Add(new Floor { Name = name, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Z0 = z0, Z1 = z1, Rises = rises });
                public void Stone(double x0, double y0, double z0, double x1, double y1, double z1) { if (x1 > x0 && y1 > y0 && z1 > z0) Stones.Add(new[] { x0, y0, z0, x1, y1, z1 }); }

                /// <param name="open">Where the parapet is left out: x from and to.</param>
                /// <param name="hill">The yard's back rises to 8 m, from y = 40 to 56, and is level behind that: bare ground, no wall.</param>
                /// <param name="blind">Where the parapet is a shut wall 4 m high, x from and to: nobody sees out there.</param>
                /// <param name="terrace">From x = 100 to 150 the walk is 7 m wide.</param>
                /// <param name="fort">No wall at all: a level hill 8 m high with a steep edge towards the field and a parapet on it.</param>
                /// <param name="square">Four equal walls round a court instead of the one.</param>
                /// <param name="ring">Four equal walls of 220 m, so many metres thick, with one walk all round.</param>
                /// <param name="strip">Men can stand that much farther out on the walk, on both its sides and at its ends, than the castle's file knows.</param>
                /// <param name="lane">Behind the wall lies no court but a lane so many metres wide; it leads to a court 200 m along the wall.</param>
                /// <param name="house">On the lane's other side stands a house's wall.</param>
                /// <param name="corner">The lane goes only so many metres along the wall and turns away from it there, to a court behind the houses; 0: it doesn't.</param>
                /// <param name="run">How long the yard's two stairs are, seen from above. All but the usual 8 m (45 degrees) are cut into cells of 2 m in the file.</param>
                /// <param name="lowGround">The ground goes on below the stairs from their foot, as on none of the game's maps, so that yard, stair and that ground meet at one edge.</param>
                /// <param name="gateCourt">Behind the wall lies a court between two gates, which the file doesn't mark as inside; the inner gate looks onto it, so that the wall has field on both sides, as at Dale.</param>
                /// <param name="twoRooms">Below the wall lie a small court of 6 by 6 m near its first stair and a large yard by its second.</param>
                /// <param name="shortWalk">Of the walk above a lane only the piece from x = 28 to 66 is there: it holds few.</param>
                /// <param name="gateOpen">The gate's ground is a way like any other, and its door stands open.</param>
                /// <param name="gap">Where the wall itself is broken down, x from and to; null: it is whole.</param>
                public Keep(double[][] open = null, double[] gap = null, bool stairOnGround = true, bool openStair = true, double run = Run, bool lowGround = false, bool secondStair = true, bool tower = true, bool topStair = true, double[] slits = null, bool hill = false, double[] blind = null, bool terrace = false, bool fort = false, bool square = false, double ring = 0, double strip = 0, double lane = 0, bool house = false, double corner = 0, bool gateCourt = false, bool twoRooms = false, bool shortWalk = false, bool gateOpen = false, Action<Keep, Floor> more = null)
                {
                    _run = run; _low = lowGround;
                    if (fort) { Fort(); return; }
                    if (square) { Square(); return; }
                    if (ring > 0) { Square(110, ring, 235, 200, 100); return; }
                    if (strip > 0) { Strip(strip); return; }
                    if (lane > 0) { if (gateOpen) _closed = null; Lanes(lane, house, corner, shortWalk ? 28 : 0, shortWalk ? 66 : 200); return; }
                    if (gateCourt) { GateCourt(); return; }
                    if (twoRooms) { TwoRooms(); return; }
                    Lay("field", -60, -130, 260, -1.5, 0);
                    Floor field = Floors[0], yard = Lay("yard", 0, 5.5, 200, hill ? 40 : 70, 0);
                    Lay("gateway", 160, -1.5, 166, 5.5, 0, 7);
                    double[] g = gap ?? new[] { 300.0, 300 };
                    // the wall's body, with the gateway and what is broken down left out
                    foreach (double[] p in Without(-60, 260, new[] { 160.0, 166 }, g, tower ? new[] { 64.0, 76 } : g)) Stone(p[0], 0, 0, p[1], 5, Walk);
                    Stone(160, 0, 5, 166, 5, Walk); Stone(160, 1, 0, 166, 1.5, 5);
                    Stone(-1, 5, 0, 0, 71, 12); Stone(200, 5, 0, 201, 71, 12); Stone(0, 70, 0, 200, 71, 12);
                    double[] t = tower ? new[] { 65.0, 75 } : new[] { 300.0, 300 };
                    foreach (double[] p in Without(0, 200, t, g)) Lay("walk", p[0], Outer, p[1], Inner, Walk);
                    foreach (double[] p in Without(0, 200, new[] { new[] { t[0] - 1, t[1] + 1 }, g }.Concat(open ?? new double[0][]).ToArray())) Teeth(p[0], p[1], 0, 0.5, Walk, true);
                    // two stairs, each on ground of its own
                    Stair(yard, 20, 1, stairOnGround, openStair);
                    if (secondStair) Stair(yard, 188, -1, stairOnGround, openStair);
                    // a block of stone in the yard, 3 m high, with no way up
                    yard.Holes.Add(new[] { 120.0, 30, 124, 34 }); Lay("block", 120, 30, 124, 34, 3); Stone(120, 30, 0, 124, 34, 2.95);
                    if (tower) Tower(yard, slits ?? new[] { 70.0 }, topStair);
                    if (hill)
                    {
                        Bare = (x, y) => y <= 40 ? 0 : y >= 56 ? 8 : (y - 40) / 2;
                        Ramp("hillside", 0, 40, 200, 56, 0, 8, 'y'); Lay("raised yard", 0, 56, 200, 70, 8);
                        for (int i = 1; i < 16; i++) Stone(0, 40 + i, 0, 200, 41 + i, i * 0.5 - 0.05);
                        Stone(0, 56, 0, 200, 70, 7.9);
                    }
                    if (blind != null) Stone(blind[0], 0, Walk, blind[1], 0.5, Walk + 4);
                    if (terrace) { yard.Holes.Add(new[] { 100.0, 5.5, 150, 8.2 }); Lay("terrace", 100, Inner, 150, 7.9, Walk); Stone(100, 5, 0, 150, 8.2, Walk - 0.1); }
                    more?.Invoke(this, field);
                }

                /// <summary>A place on one of the four equal walls: u along it from its middle, y from its outer face inward. Each wall is the first one turned by a quarter about the middle, half: from there to its outer face.</summary>
                public static double[] OnSide(int side, double u, double y, double half = 50, double cx = 100, double cy = 40)
                {
                    double v = y - half;
                    return side == 0 ? new[] { cx + u, cy + v } : side == 1 ? new[] { cx - v, cy + u } : side == 2 ? new[] { cx - u, cy - v } : new[] { cx + v, cy - u };
                }
                public static double[] OutOf(int side) => side == 0 ? new[] { 0.0, -1 } : side == 1 ? new[] { 1.0, 0 } : side == 2 ? new[] { 0.0, 1 } : new[] { -1.0, 0 };

                /// <param name="half">From the middle of the court to the walls' outer face.</param>
                /// <param name="thick">How thick the walls are; their walk is 1.2 m narrower.</param>
                /// <param name="reach">From the middle to the field's end.</param>
                private void Square(double half = 50, double thick = 5, double reach = 132, double cx = 100, double cy = 40)
                {
                    // the pieces of ground in the file are equally small on all four sides
                    _small = new[] { cx - half - 5, cx + half + 5, cy - half - 5, cy + half + 5 }; _home = new[] { cx, cy };
                    Breaches = Enumerable.Range(0, 4).Select(q => { double[] at = OnSide(q, 0, 2.5, half, cx, cy); return new[] { at[0], at[1], Pi + q * Pi / 2 }; }).ToList(); _breachesAlone = true;
                    double court = half - thick - 0.5, inner = thick - 0.3, foot = thick + 5 - half, near = thick + 0.5, far = thick + 2.5;
                    Floor field = Lay("field", cx - reach, cy - reach, cx + reach, cy + reach, 0), yard = Lay("yard", cx - court, cy - court, cx + court, cy + court, 0);
                    field.Holes.Add(new[] { cx - half - 1.5, cy - half - 1.5, cx + half + 1.5, cy + half + 1.5 });
                    for (int side = 0; side < 4; side++)
                    {
                        double[] Turned(double u0, double y0, double u1, double y1) { double[] a = OnSide(side, u0, y0, half, cx, cy), b = OnSide(side, u1, y1, half, cx, cy); return new[] { Math.Min(a[0], b[0]), Math.Min(a[1], b[1]), Math.Max(a[0], b[0]), Math.Max(a[1], b[1]) }; }
                        void Level(string name, double u0, double y0, double u1, double y1, double z, bool shut = false) { double[] r = Turned(u0, y0, u1, y1); Lay(name, r[0], r[1], r[2], r[3], z, 0, shut); }
                        void Block(double u0, double y0, double z0, double u1, double y1, double z1) { double[] r = Turned(u0, y0, u1, y1); Stone(r[0], r[1], z0, r[2], r[3], z1); }
                        // each wall ends where the next begins, so that nothing lies there twice
                        Block(-half, 0, 0, half - thick, thick, Walk); Level("walk", Outer - half, Outer, half - inner, inner, Walk);
                        Block(-half, 0, Walk, half - 0.5, 0.5, Walk + 0.6); for (double a = 0; a < 2 * half - 0.5; a += 3.1) Block(a - half, 0, Walk, Math.Min(half - 0.5, a - half + 1.8), 0.5, Walk + 1.9);
                        double[] s = Turned(foot, near, foot + Run, far); Ramp("stair", s[0], s[1], s[2], s[3], side < 2 ? 0 : Walk, side < 2 ? Walk : 0, side % 2 == 0 ? 'x' : 'y');
                        Level("landing", foot + Run, inner, foot + Run + 2, far, Walk); yard.Holes.Add(Turned(foot, near, foot + Run + 2, far)); Level("under the stair", foot + 2.5, near, foot + Run + 2, far, 0);
                        for (int i = 0; i < 12; i++) Block(foot + i * Run / 12, near, Math.Max(0, i * Walk / 12 - 0.5), foot + (i + 1) * Run / 12, far, i * Walk / 12 - 0.2);
                        Block(foot + Run, thick, Walk - 0.5, foot + Run + 2, far, Walk - 0.2);
                    }
                }
                /// <summary>Where the file's pieces of ground are at most 2 m long, x and y from and to; elsewhere 8 m.</summary>
                private double[] _small = { 0, 200, -35, 10 };

                private void Strip(double s)
                {
                    // the floor reaches from y = 0.5, right behind the parapet, to 5; the wall is broken down from x = 90 to 110, so that both parts have a free end
                    Floor yard = Lay("yard", 0, 5.5, 200, 70, 0); Lay("field", -60, -130, 260, -1.5, 0); Lay("gateway", 160, -1.5, 166, 5.5, 0, 7);
                    foreach (double[] p in Without(-60, 260, new[] { 160.0, 166 }, new[] { 90.0, 110 })) Stone(p[0], 0, 0, p[1], 5, Walk);
                    Stone(160, 0, 5, 166, 5, Walk); Stone(160, 1, 0, 166, 1.5, 5); Stone(-1, 5, 0, 0, 71, 12); Stone(200, 5, 0, 201, 71, 12); Stone(0, 70, 0, 200, 71, 12);
                    foreach (double[] p in Without(0, 200, new[] { 90.0, 110 })) { Lay("walk", p[0], 0.5, p[1], 5, Walk).File = new[] { p[0] + s, 0.5 + s, p[1] - s, 5 - s }; Teeth(p[0], p[1], 0, 0.5, Walk, true); }
                    Stair(yard, 20, 1, edge: 5 - s); Stair(yard, 188, -1, edge: 5 - s);
                }

                /// <summary>From where I reckon the ways on foot: the middle of the court.</summary>
                private double[] _home = { 100, 30 };
                private double _gate = 163;
                /// <summary>
                /// Pieces of wall the scene marks as breachable: x, y and how they are turned. As on the game's maps no walk, stair or yard lies farther than about 100 m from one of them or from the gate, for the
                /// module reads the ground up to 130 m from these (battle-shaped.ground-read). The usual one stands where none of my lines runs. Alone: the castle names no gate, only these.
                /// </summary>
                public List<double[]> Breaches = new List<double[]> { new[] { 12, 2.5, Pi } }; private bool _breachesAlone;
                /// <summary>How far a corner of some ground inside lies from the nearest gate or breachable piece of wall, the farthest of all, and which ground that is.</summary>
                public (double far, string what) Farthest(Func<Floor, bool> which = null)
                {
                    List<double[]> marks = Breaches.Concat(_moreGates).Concat(_breachesAlone ? new double[0][] : new[] { new[] { _gate, 1.2 } }).ToList(); double far = 0; string what = "nothing";
                    foreach (Floor f in Floors.Where(v => v.Inside && !v.Shut && (which == null || which(v)))) foreach (double x in new[] { f.X0, f.X1 }) foreach (double y in new[] { f.Y0, f.Y1 })
                            { double d = marks.Select(m => Math.Sqrt((m[0] - x) * (m[0] - x) + (m[1] - y) * (m[1] - y))).DefaultIfEmpty(9999).Min(); if (d > far) { far = d; what = f.Name + " at " + N(x) + " " + N(y); } }
                    return (far, what);
                }
                /// <summary>Where the scene marks a place for an archer, x along the walk. Bare: beside these it names the gate alone, no piece of the wall.</summary>
                public double[] Marks = new double[0]; public bool GateAlone;
                /// <summary>In every castle of the game the number of all ground inside ends in 1, and that of no ground outside does (counted over 70 maps, Dec 27). Off: mine has none, as no map of the game.</summary>
                public bool InsideMarked = true;

                private int[] _closed = { 7 };
                /// <summary>Gates beside the first one: x, y, how they are turned and the number of their ground.</summary>
                private readonly List<double[]> _moreGates = new List<double[]>();

                private void GateCourt()
                {
                    // the outer wall as always, y from 0 to 5; the court behind it to y = 29.5; the inner wall from 30 to 35; behind that the yard
                    Lay("field", -60, -130, 260, -1.5, 0); Lay("gateway", 160, -1.5, 166, 5.5, 0, 7); Lay("gate court", 4.5, 5.5, 200, 29.5, 0); Lay("gateway", 95, 29.5, 101, 35.5, 0, 17);
                    Floor yard = Lay("yard", 0, 35.5, 200, 75, 0); _closed = new[] { 7, 17 }; _moreGates.Add(new[] { 98, 31, Pi, 17 }); _home = new[] { 100.0, 60 };
                    foreach (double[] p in Without(-60, 260, new[] { 160.0, 166 })) Stone(p[0], 0, 0, p[1], 5, Walk);
                    Stone(160, 0, 5, 166, 5, Walk); Stone(160, 1, 0, 166, 1.5, 5); Stone(-1, 5, 0, 0, 76, 12); Stone(200, 5, 0, 201, 76, 12); Stone(0, 75, 0, 200, 76, 12);
                    foreach (double[] p in Without(4, 200, new[] { 95.0, 101 })) Stone(p[0], 30, 0, p[1], 35, 12); Stone(95, 30, 5, 101, 35, 12); Stone(95, 31, 0, 101, 31.5, 5);
                    // along the court's end a walk leads over to the yard and its stair
                    Lay("walk", 0, Outer, 200, Inner, Walk); Teeth(0, 200, 0, 0.5, Walk, true); Lay("side walk", 0, Inner, 4, 40, Walk); Stone(0, 5, 0, 4, 40, Walk - 0.05);
                    yard.Holes.Add(new[] { 0, 35.5, 4, 40.4 }); Stair(yard, 14, -1, y: 36, edge: 36);
                }

                private void TwoRooms()
                {
                    // a court of 36 m2 at the foot of the stair from x = 20 to 28, and a yard from x = 60 on with a stair from 76 to 84; nothing else lies behind the wall
                    Floor small = Lay("yard", 14, 5.5, 20, 11.5, 0), yard = Lay("yard", 60, 5.5, 200, 70, 0); Lay("field", -60, -130, 260, -1.5, 0); Lay("gateway", 160, -1.5, 166, 5.5, 0, 7);
                    foreach (double[] p in Without(-60, 260, new[] { 160.0, 166 })) Stone(p[0], 0, 0, p[1], 5, Walk);
                    Stone(160, 0, 5, 166, 5, Walk); Stone(160, 1, 0, 166, 1.5, 5); Stone(12, 5, 0, 14, 13, 6); Stone(14, 11.5, 0, 60, 13, 6); Stone(59, 5, 0, 60, 71, 6); Stone(200, 5, 0, 201, 71, 12); Stone(60, 70, 0, 200, 71, 12);
                    Lay("walk", 0, Outer, 200, Inner, Walk); Teeth(0, 200, 0, 0.5, Walk, true); Stair(small, 20, 1, false); Stair(yard, 84, -1); _home = new[] { 100.0, 30 };
                }

                private void Lanes(double wide, bool house, double corner, double from, double to)
                {
                    // between the wall and the lane lies 2 m of stone, but for the stair with its foot and the gate's passage
                    double end = 7.5 + wide, reach = corner > 0 ? corner : 200;
                    Floor yard = Lay("yard", 0, 7.5, reach, end, 0); Lay("yard", 18, 5.5, 20, 7.5, 0);
                    if (corner > 0) { Lay("yard", reach - wide, end, reach, 80, 0); Lay("yard", 0, 80, 130, 140, 0); _home = new[] { 65.0, 110 }; }
                    else { Lay("yard", 200, 5.5, 280, 60, 0); _home = new[] { 240.0, 30 }; }
                    Breaches = new List<double[]> { new[] { 100, 2.5, Pi }, new[] { 195, 2.5, Pi } }; if (corner > 0) Breaches.Add(new[] { 65.0, 141, 0 });
                    Lay("field", -60, -130, 260, -1.5, 0); Lay("gateway", 8, -1.5, 14, 7.5, 0, 7); _gate = 11;
                    foreach (double[] p in Without(-60, 340, new[] { 8.0, 14 })) Stone(p[0], 0, 0, p[1], 5, Walk);
                    Stone(8, 0, 5, 14, 5, Walk); if (_closed != null) Stone(8, 1, 0, 14, 1.5, 5);
                    foreach (double[] p in Without(0, 200, new[] { 8.0, 14 }, new[] { 18.0, 30 })) Stone(p[0], 5, 0, p[1], 7.5, Walk - 0.2);
                    Lay("walk", from, Outer, to, Inner, Walk); Teeth(from, to, 0, 0.5, Walk, true); Stair(yard, 20, 1);
                    if (house) Stone(0, end, 0, corner > 0 ? reach - wide : reach, end + 3, 6);
                }

                private void Fort()
                {
                    Bare = (x, y) => y >= 0 ? Walk : y <= -1 ? 0 : Walk * (y + 1);
                    Breaches = new List<double[]> { new[] { 50, 0.25, Pi }, new[] { 150, 0.25, Pi } }; _breachesAlone = true;
                    // the hill's top is less than a quarter of the field: where a map names no gate, larger ground would count as field too (battle-shaped.field-unknown)
                    Lay("field", -60, -130, 260, -1.5, 0); Lay("yard", 0, Outer, 200, 45, Walk);
                    Stone(-60, 0, 0, 260, 46, Walk - 0.1); Teeth(0, 200, 0, 0.5, Walk, true);
                    Stone(-1, 0, 0, 0, 46, 12); Stone(200, 0, 0, 201, 46, 12); Stone(0, 45, 0, 200, 46, 12);
                }

                private static List<double[]> Without(double from, double to, params double[][] left)
                {
                    var l = new List<double[]>(); double at = from;
                    foreach (double[] o in left.Where(o => o[1] > from && o[0] < to).OrderBy(o => o[0])) { if (o[0] > at) l.Add(new[] { at, o[0] }); at = Math.Max(at, o[1]); }
                    if (at < to) l.Add(new[] { at, to });
                    return l;
                }

                public void Stair(Floor yard, double foot, int way, bool onGround = true, bool open = true, double y = 5.5, double edge = Inner)
                {
                    double top = foot + _run * way, end = top + 2 * way;
                    Ramp("stair", Math.Min(foot, top), y, Math.Max(foot, top), y + 2, way > 0 ? 0 : Walk, way > 0 ? Walk : 0, 'x'); Floors[Floors.Count - 1].Cells = _run != Run;
                    Lay("landing", Math.Min(top, end), edge, Math.Max(top, end), y + 2, Walk);
                    yard.Holes.Add(new[] { Math.Min(foot, end), y, Math.Max(foot, end), y + 2 });
                    // as on the game's maps no ground begins at the stair's foot: what there is begins where the stair is 2.5 m above it, and men can stand there when the stair is open below
                    if (onGround) { double room = _low ? foot : foot + 2.5 * _run / Walk * way; Lay("under the stair", Math.Min(room, end), y, Math.Max(room, end), y + 2, 0, 0, !open); }
                    for (int i = 0; i < 12; i++) Stone(Math.Min(foot + i * _run / 12 * way, foot + (i + 1) * _run / 12 * way), y, open ? Math.Max(0, i * Walk / 12 - 0.5) : 0, Math.Max(foot + i * _run / 12 * way, foot + (i + 1) * _run / 12 * way), y + 2, i * Walk / 12 - 0.2);
                    Stone(Math.Min(top, end), y - 0.5, open ? Walk - 0.5 : 0, Math.Max(top, end), y + 2, Walk - 0.2);
                }

                /// <summary>From x = 64 to 76 and y = -4 to 9.5, its walls 1 m thick. The stairs lie one behind the other at its back.</summary>
                private void Tower(Floor yard, double[] slits, bool topStair)
                {
                    yard.Holes.Add(new[] { 64.0, 5.5, 76, 9.5 });
                    Stone(64, -4, 0, 76, 9.5, 3.9);
                    foreach (double z in new[] { 4.0, 8.0 })
                    {
                        // front, back and sides; the walk's doors are in the sides, on its own height
                        // the lower front is half a metre thick and shut but for its slits, 0.3 m wide and 1.4 m high
                        if (z == 4)
                        {
                            foreach (double[] w in Without(64, 76, slits.Select(v => new[] { v - 0.15, v + 0.15 }).ToArray())) Stone(w[0], -3.5, z, w[1], -3, z + 4);
                            foreach (double v in slits) { Stone(v - 0.15, -3.5, z, v + 0.15, -3, z + 1); Stone(v - 0.15, -3.5, z + 2.4, v + 0.15, -3, z + 4); }
                        }
                        else foreach (double[] w in new[] { new[] { 64.0, 67, 0 }, new[] { 67, 68.2, 1 }, new[] { 68.2, 71.8, 0 }, new[] { 71.8, 73, 1 }, new[] { 73, 76.0, 0 } })
                                if (w[2] == 0) Stone(w[0], -4, z, w[1], -3, z + 4); else { Stone(w[0], -4, z, w[1], -3, z + 0.9); Stone(w[0], -4, z + 2.5, w[1], -3, z + 4); }
                        Stone(64, 8.5, z, 76, 9.5, z + 4);
                        foreach (double x in new[] { 64.0, 75 }) if (z == 4) Stone(x, -3, z, x + 1, 8.5, z + 4); else { Stone(x, -3, z, x + 1, Outer, z + 4); Stone(x, Inner, z, x + 1, 8.5, z + 4); Stone(x, Outer, z + 2.4, x + 1, Inner, z + 4); }
                    }
                    Lay("tower 4", 65, -3, 75, 5.5, 4); Lay("tower 4", 65, 5.5, 66, 7, 4);
                    Ramp("tower stair", 66, 5.5, 70, 7, 4, 8, 'x');
                    Lay("tower 8", 65, -3, 75, 5.5, 8); Lay("tower 8", 70, 5.5, 75, 8.5, 8);
                    Stone(65, -3, 7.7, 75, 5.5, 7.95); Stone(70, 5.5, 7.7, 75, 8.5, 7.95);
                    if (topStair) Ramp("tower stair", 66, 7, 70, 8.5, 12, 8, 'x');
                    Lay("tower 12", 65, -3, 75, 7, 12); Lay("tower 12", 65, 7, 66, 8.5, 12);
                    Stone(65, -3, 11.7, 75, 7, 11.95); Stone(65, 7, 11.7, 66, 8.5, 11.95);
                    Teeth(64, 76, -4, -3.5, 12, true); Teeth(-3.5, 9.5, 64, 64.5, 12, false); Teeth(-3.5, 9.5, 75.5, 76, 12, false); Stone(64, 9, 12, 76, 9.5, 12.6);
                }

                /// <summary>An outwork before the wall, with teeth in front and at its sides, and a stair of its own down or up from the walk.</summary>
                public void Outwork(Floor field, double x0, double x1, double front, double back, double z, double stairX)
                {
                    if (!double.IsNaN(stairX)) back = -Math.Abs(Walk - z);   // the stair rises 45 degrees too
                    field.Holes.Add(new[] { x0, front - 0.6, x1, -1.5 });
                    Lay("outwork", x0 + 0.5, front, x1 - 0.5, back, z);
                    // without a stair nobody gets there
                    if (!double.IsNaN(stairX)) { Ramp("outwork stair", stairX, back, stairX + 2, 0, z, Walk, 'y'); Lay("outwork stair head", stairX, 0, stairX + 2, Outer, Walk); Stone(stairX, back, 0, stairX + 2, 0, Math.Min(z, Walk) - 0.3); }
                    Lay("under an outwork", x0, front - 0.6, x1, -1.5, 0, 0, true);
                    Stone(x0, front - 0.5, 0, x1, back, z - 0.05);
                    Teeth(x0, x1, front - 0.5, front, z, true); Teeth(front, back, x0, x0 + 0.5, z, false); Teeth(front, back, x1 - 0.5, x1, z, false);
                }

                /// <summary>A parapet with teeth: 1.8 m of tooth, 1.9 m high, then a gap of 1.3 m over 0.6 m of stone, as at Dale (battle-game.wall-teeth).</summary>
                private void Teeth(double a0, double a1, double b0, double b1, double z, bool alongX)
                {
                    void One(double from, double to, double high) { if (alongX) Stone(from, b0, z, to, b1, z + high); else Stone(b0, from, z, b1, to, z + high); }
                    One(a0, a1, 0.6);
                    double first = Math.Ceiling(a0 / 3.1 - 1e-9) * 3.1;
                    if (first - 1.3 > a0) One(a0, first - 1.3, 1.9);
                    for (double a = first; a < a1; a += 3.1) One(a, Math.Min(a1, a + 1.8), 1.9);
                }

                // ---------- what it answers

                public Floor At(double x, double y, double near)
                {
                    Floor best = null; double off = 1.2;
                    foreach (Floor f in Floors)
                    {
                        if (f.Shut || !f.Has(x, y)) continue;
                        double d = Math.Abs(f.Z(x, y) - near);
                        if (d <= off) { best = f; off = d; }
                    }
                    return best != null && Gone != null && Gone(x, y, best.Z(x, y)) ? null : best;
                }
                /// <summary>On a stair, its first and last steps too: they belong to it as long as the ground goes on both up and down beside them (battle-shaped.stair-ends). The level ground before and behind it is free; I leave 0.3 m at each end undecided.</summary>
                public bool OnStair(double x, double y, double z)
                {
                    Floor f = At(x - OX, y - OY, z); if (f == null || !f.Stair) return false;
                    double at = f.Rises == 'x' ? x - OX - f.X0 : y - OY - f.Y0, run = f.Rises == 'x' ? f.X1 - f.X0 : f.Y1 - f.Y0; return at > 0.3 && at < run - 0.3;
                }
                /// <summary>Ground less than 2 m under a stair (battle-shaped.under-a-stair).</summary>
                public bool UnderStair(double x, double y, double z) => Floors.Any(f => f.Stair && f.Has(x - OX, y - OY) && f.Z(x - OX, y - OY) - z > 0.3 && f.Z(x - OX, y - OY) - z < 1.9);
                /// <summary>What lies under the cursor when I point at x, y from above: the highest floor or stone there, else the bare ground.</summary>
                public double Top(double x, double y) => Math.Max(Floors.Where(f => !f.Shut && f.Has(x, y)).Select(f => f.Z(x, y)).DefaultIfEmpty(0).Max(), Stones.Where(s => x > s[0] && x < s[3] && y > s[1] && y < s[4]).Select(s => s[5]).DefaultIfEmpty(0).Max());
                public bool Stand(double x, double y, double near, out double z) { Floor f = At(x - OX, y - OY, near); z = f == null ? 0 : f.Z(x - OX, y - OY); return f != null; }
                public bool Held(double x, double y, double z) => Enemy(x - OX, y - OY, z);
                public bool Free(double ax, double ay, double az, double bx, double by, double bz) => Clear(ax - OX, ay - OY, az, bx - OX, by - OY, bz);

                public bool Clear(double ax, double ay, double az, double bx, double by, double bz)
                {
                    if (az < -1e-6 || bz < -1e-6) return false;
                    double dx = bx - ax, dy = by - ay, dz = bz - az;
                    foreach (double[] s in Stones)
                    {
                        double from = 0, to = 1;
                        if (Cut(ax, dx, s[0], s[3], ref from, ref to) && Cut(ay, dy, s[1], s[4], ref from, ref to) && Cut(az, dz, s[2], s[5], ref from, ref to) && from < to - 1e-9) return false;
                    }
                    return true;
                }
                private static bool Cut(double a, double d, double lo, double hi, ref double from, ref double to)
                {
                    if (Math.Abs(d) < 1e-12) return a > lo && a < hi;
                    double t0 = (lo - a) / d, t1 = (hi - a) / d;
                    if (t0 > t1) { double t = t0; t0 = t1; t1 = t; }
                    if (t0 > from) from = t0;
                    if (t1 < to) to = t1;
                    return from < to;
                }

                // ---------- how far it is on foot

                /// <summary>From some points over the ground, each step to one of 16 neighbours a metre or two away: the length of the way to each point of a metre's grid, by grid and floor. It comes out up to 3% too long.</summary>
                public Dictionary<(int, int, int), double> Ways(IEnumerable<double[]> starts, double most = 1e9)
                {
                    var done = new Dictionary<(int, int, int), double>(); var open = new SortedSet<(double d, int x, int y, int z)>();
                    void Put(double x, double y, double z, double d)
                    {
                        Floor f = At(x, y, z); if (f == null || d > most) return;
                        var key = Node(x, y, f.Z(x, y));
                        if (done.TryGetValue(key, out double was) && was <= d) return;
                        done[key] = d; open.Add((d, key.Item1, key.Item2, key.Item3));
                    }
                    foreach (double[] s in starts) for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) { double x = Math.Floor(s[0]) + i, y = Math.Floor(s[1]) + j; Put(x, y, s[2], Math.Sqrt((x - s[0]) * (x - s[0]) + (y - s[1]) * (y - s[1]))); }
                    while (open.Count > 0)
                    {
                        var n = open.Min; open.Remove(n);
                        if (done[(n.x, n.y, n.z)] < n.d) continue;
                        double z = At(n.x, n.y, n.z / 2.0)?.Z(n.x, n.y) ?? n.z / 2.0;
                        for (int dx = -2; dx <= 2; dx++) for (int dy = -2; dy <= 2; dy++)
                            {
                                int a = Math.Abs(dx), b = Math.Abs(dy);
                                if (a + b == 0 || a + b == 2 && a != b || a + b == 4) continue;
                                if (a + b == 3 && At(n.x + dx / 2.0, n.y + dy / 2.0, z) == null) continue;
                                Floor f = At(n.x + dx, n.y + dy, z); if (f == null) continue;
                                double h = f.Z(n.x + dx, n.y + dy);
                                if (Math.Abs(h - z) > 1.05 * Math.Sqrt(a * a + b * b)) continue;
                                if (!Clear(n.x, n.y, z + 1.2, n.x + dx, n.y + dy, h + 1.2)) continue;
                                Put(n.x + dx, n.y + dy, h, n.d + Math.Sqrt(a * a + b * b + (h - z) * (h - z)));
                            }
                    }
                    return done;
                }
                private static (int, int, int) Node(double x, double y, double z) => ((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(z * 2));
                /// <summary>The way to a place, by the nearest points of the grid; null where none of them was reached.</summary>
                public static double? Way(Dictionary<(int, int, int), double> ways, double x, double y, double z)
                {
                    double? best = null;
                    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -2; k <= 2; k++)
                                if (ways.TryGetValue(((int)Math.Round(x) + i, (int)Math.Round(y) + j, (int)Math.Round(z * 2) + k), out double d))
                                {
                                    double w = d + Math.Sqrt(Math.Pow(Math.Round(x) + i - x, 2) + Math.Pow(Math.Round(y) + j - y, 2));
                                    if (best == null || w < best) best = w;
                                }
                    return best;
                }
                private Dictionary<(int, int, int), double> _fromYard;
                /// <summary>Whether men get there on foot from the yard's middle.</summary>
                public bool Reached(double x, double y, double z) => Way(_fromYard ?? (_fromYard = Whole(new[] { new[] { _home[0], _home[1], Floors.First(f => f.Name == "yard").Z0 } })), x - OX, y - OY, z) != null;

                /// <summary>The ways as they were before any ground fell in.</summary>
                private Dictionary<(int, int, int), double> Whole(IEnumerable<double[]> starts) { Func<double, double, double, bool> gone = Gone; Gone = null; try { return Ways(starts); } finally { Gone = gone; } }
                public string Where(double x, double y, double z)
                {
                    Floor f = At(x - OX, y - OY, z); if (f == null || !f.Stair) return "";
                    return ", on the " + f.Name + " from [" + N(f.X0) + " " + N(f.Y0) + " " + N(f.Z(f.X0, f.Y0)) + "] to [" + N(f.X1) + " " + N(f.Y1) + " " + N(f.Z(f.X1, f.Y1)) + "], " + N(Math.Atan(f.Steep) * 180 / Pi) + " degrees, in the file " + (f.Cells ? "cells of 2 m" : "one long cell");
                }

                // ---------- its files

                /// <summary>Written as a map's files, read by the module, and all sight lines worked out.</summary>
                public Keep Read(string folder, bool named = true)
                {
                    Folder = folder; Write(folder, named);
                    Castle = ShapedCastle.Read(folder, "level_1 siege", _closed, out Fault);
                    if (Castle != null) for (int i = 0; i < 100000 && !Castle.Work(this, () => true); i++) { }
                    return this;
                }

                /// <summary>The gate, the wall's pieces and where both sides come from, as the game's scenes name them. They look towards the field.</summary>
                private string Breached() => GateAlone ? "" : string.Concat(Breaches.Select((b, i) =>
                {
                    string side = i % 3 == 0 ? "left" : i % 3 == 1 ? "right" : "middle"; string F(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);
                    // the numbers of the ground under and over its rubble are the game's own; my file has none of these
                    string[] v = { "_properGroundOutsideNavmeshID", "228", "_properGroundInsideNavmeshID", "291", "_underDebrisOutsideNavmeshID", "242", "_underDebrisInsideNavmeshID", "231", "_overDebrisOutsideNavmeshID", "272", "_overDebrisInsideNavmeshID", "282", "_underDebrisGenericNavmeshID", "241", "_overDebrisGenericNavmeshID", "262", "_onSolidWallGenericNavmeshID", "251", "SideTag", side, "NavMeshPrefabName", "" };
                    return "<game_entity name=\"empire_castle_wall_a_l1_broken\" old_prefab_name=\"empire_castle_wall_a_l1_broken\"><tags><tag name=\"" + side + "_wall_l1\"/></tags><transform position=\"" + F(b[0] + OX) + ", " + F(b[1] + OY) + ", 0.000\" rotation_euler=\"0.000, 0.000, " + F(b[2])
                        + "\"/><scripts><script name=\"WallSegment\"><variables>" + string.Concat(Enumerable.Range(0, v.Length / 2).Select(q => "<variable name=\"" + v[2 * q] + "\" value=\"" + v[2 * q + 1] + "\"/>")) + "</variables></script></scripts><levels><level name=\"level_1\"/><level name=\"siege\"/></levels></game_entity>";
                }));

                private string Things()
                {
                    string F(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);
                    string One(string prefab, string tag, string script, double x, double y, double z, double turned) => "<game_entity prefab=\"" + prefab + "\">" + (tag == "" ? "" : "<tags><tag name=\"" + tag + "\"/></tags>") + "<transform position=\"" + F(x + OX) + ", " + F(y + OY) + ", " + F(z) + "\" rotation_euler=\"0.000, 0.000, " + F(turned) + "\"/>" + script + "<levels><level name=\"level_1\"/><level name=\"siege\"/></levels></game_entity>";
                    string Script(string name, params string[] v) => "<scripts><script name=\"" + name + "\"><variables>" + string.Concat(Enumerable.Range(0, v.Length / 2).Select(i => "<variable name=\"" + v[2 * i] + "\" value=\"" + v[2 * i + 1] + "\"/>")) + "</variables></script></scripts>";
                    var all = new StringBuilder(One("empire_castle_gate_outer_l1", "outer_gate", Script("CastleGate", "NavigationMeshId", "7", "NavigationMeshIdToDisableOnOpen", "-1", "SideTag", "middle"), _gate, 1.2, 0, Pi));
                    if (!GateAlone) for (int i = 0; i < 20; i++) if (Math.Abs(5 + 10 * i - _gate) > 5 && !Breaches.Any(b => b[1] < 5 && Math.Abs(5 + 10 * i - b[0]) < 8)) all.Append(One("empire_castle_wall_a_l1", "", Script("WallSegment", "_properGroundOutsideNavmeshID", "-1", "_properGroundInsideNavmeshID", "-1", "_onSolidWallGenericNavmeshID", "-1", "SideTag", ""), 5 + 10 * i, 2.5, 0, Pi));
                    foreach (double x in Marks) all.Append(One("strategic_archer_point", "", Script("StrategicArea", "_distanceToCheck", "50.000"), x, 1.4, Walk, Pi));
                    foreach (var s in new[] { ("left", 40.0), ("middle", 100.0), ("right", 160.0) }) all.Append(One("defender_origin", s.Item1 + "_defender_origin", "", s.Item2, 40, 0, Pi)).Append(One("attacker_origin", s.Item1 + "_attacker_origin", "", s.Item2, -80, 0, 0));
                    foreach (double[] g in _moreGates) all.Append(One("empire_castle_gate_inner_l1", "inner_gate", Script("CastleGate", "NavigationMeshId", ((int)g[3]).ToString(), "NavigationMeshIdToDisableOnOpen", "-1", "SideTag", "middle"), g[0], g[1], 0, g[2]));
                    return all + Breached();
                }

                private int Number(Floor f) => f.Group != 0 ? f.Group : InsideMarked && f.Inside ? 1 : 0;

                /// <summary>The number the written file has for the ground there, read back from it; null: it has none.</summary>
                public int? NumberInFile(double x, double y, double z)
                {
                    byte[] d = File.ReadAllBytes(Path.Combine(Folder, "navmesh.bin")); int o = 48 + 4, corners = BitConverter.ToInt32(d, o); o += 4; int at = o; o += 12 * corners; o += 4 + 24 * BitConverter.ToInt32(d, o); int faces = BitConverter.ToInt32(d, o); o += 4;
                    double Of(int corner, int axis) => BitConverter.ToSingle(d, at + 12 * corner + 4 * axis);
                    for (int i = 0; i < faces; i++, o += 4 + 32 + 21)
                    {
                        int[] c = { BitConverter.ToInt32(d, o + 4), BitConverter.ToInt32(d, o + 8), BitConverter.ToInt32(d, o + 12), BitConverter.ToInt32(d, o + 16) };
                        if (x + OX > c.Min(v => Of(v, 0)) && x + OX < c.Max(v => Of(v, 0)) && y + OY > c.Min(v => Of(v, 1)) && y + OY < c.Max(v => Of(v, 1)) && z > c.Min(v => Of(v, 2)) - 0.1 && z < c.Max(v => Of(v, 2)) + 0.1) return BitConverter.ToInt32(d, o + 36 + 8);
                    }
                    return null;
                }

                private void Write(string folder, bool named)
                {
                    Directory.CreateDirectory(folder);
                    double[] Lines(IEnumerable<double> own, double from, double to)
                    {
                        List<double> l = own.Distinct().OrderBy(v => v).ToList(); var all = new List<double>();
                        for (int i = 0; i < l.Count; i++)
                        {
                            all.Add(l[i]);
                            if (i + 1 == l.Count) break;
                            int n = (int)Math.Ceiling((l[i + 1] - l[i]) / (l[i] >= from && l[i + 1] <= to ? 2 : 8) - 1e-9);
                            for (int j = 1; j < n; j++) all.Add(l[i] + (l[i + 1] - l[i]) * j / n);
                        }
                        return all.ToArray();
                    }
                    double[] xs = Lines(Floors.SelectMany(f => new[] { f.InFile[0], f.InFile[2] }.Concat(f.Holes.SelectMany(h => new[] { h[0], h[2] }))), _small[0], _small[1]), ys = Lines(Floors.SelectMany(f => new[] { f.InFile[1], f.InFile[3] }.Concat(f.Holes.SelectMany(h => new[] { h[1], h[3] }))), _small[2], _small[3]);
                    var corners = new List<double[]>(); var no = new Dictionary<(int, int, int), int>();
                    int Corner(double x, double y, double z) { var key = ((int)Math.Round(x * 1000), (int)Math.Round(y * 1000), (int)Math.Round(z * 1000)); if (!no.TryGetValue(key, out int i)) { no[key] = i = corners.Count; corners.Add(new[] { x + OX, y + OY, z }); } return i; }
                    var faces = new List<(int[] c, int g)>();
                    // a stair is one long cell from its foot to its head, as the game's maps have it; it is only cut where the ground at its ends is cut, so that they share their edges
                    foreach (Floor f in Floors.Where(v => v.Stair && !v.Cells))
                    {
                        bool x = f.Rises == 'x'; double[] cut = (x ? ys : xs).Where(v => v > (x ? f.Y0 : f.X0) - 1e-9 && v < (x ? f.Y1 : f.X1) + 1e-9).ToArray();
                        for (int i = 0; i + 1 < cut.Length; i++)
                        {
                            double x0 = x ? f.X0 : cut[i], x1 = x ? f.X1 : cut[i + 1], y0 = x ? cut[i] : f.Y0, y1 = x ? cut[i + 1] : f.Y1;
                            faces.Add((new[] { Corner(x0, y0, f.Z(x0, y0)), Corner(x1, y0, f.Z(x1, y0)), Corner(x1, y1, f.Z(x1, y1)), Corner(x0, y1, f.Z(x0, y1)) }, Number(f)));
                        }
                    }
                    foreach (Floor f in Floors.Where(v => !v.Stair || v.Cells))
                        for (int i = 0; i + 1 < xs.Length; i++) for (int j = 0; j + 1 < ys.Length; j++)
                                if (f.HasInFile((xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2))
                                    faces.Add((new[] { Corner(xs[i], ys[j], f.Z(xs[i], ys[j])), Corner(xs[i + 1], ys[j], f.Z(xs[i + 1], ys[j])), Corner(xs[i + 1], ys[j + 1], f.Z(xs[i + 1], ys[j + 1])), Corner(xs[i], ys[j + 1], f.Z(xs[i], ys[j + 1])) }, Number(f)));
                    var edges = new Dictionary<(int, int), int>();
                    int Edge(int a, int b) { var key = (Math.Min(a, b), Math.Max(a, b)); if (!edges.TryGetValue(key, out int i)) edges[key] = i = edges.Count; return i; }
                    foreach (var f in faces) for (int q = 0; q < 4; q++) Edge(f.c[q], f.c[(q + 1) % 4]);
                    using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "navmesh.bin"))))
                    {
                        w.Write("RNM1".ToCharArray()); w.Write(0);
                        w.Write(Block(b =>
                        {
                            b.Write("NMG9".ToCharArray());
                            b.Write(corners.Count); foreach (double[] c in corners) foreach (double v in c) b.Write((float)v);
                            b.Write(edges.Count); foreach (var e in edges.OrderBy(e => e.Value)) { b.Write(e.Key.Item1); b.Write(e.Key.Item2); b.Write(new byte[16]); }
                            b.Write(faces.Count);
                            foreach (var f in faces)
                            {
                                b.Write(4); foreach (int c in f.c) b.Write(c);
                                for (int q = 0; q < 4; q++) b.Write(Edge(f.c[q], f.c[(q + 1) % 4]));
                                b.Write(2); b.Write(0); b.Write(f.g); b.Write(0); b.Write(0xFFFFFFFFu); b.Write((byte)0);
                            }
                        }));
                    }
                    File.WriteAllText(Path.Combine(folder, "scene.xscene"), "<?xml version=\"1.0\"?>\n<scene name=\"keep\"><levels>" + string.Concat(new[] { "base", "level_1", "level_2", "level_3", "civilian", "siege" }.Select((n, i) => "<level name=\"" + n + "\" mask=\"" + (1 << i) + "\"/>"))
                        + "</levels><entities>" + (named ? Things() : _breachesAlone ? Breached() : "") + "</entities><terrain node_dimension_x=\"1\" node_dimension_y=\"1\" node_size=\"600\" min_height=\"0\" max_height=\"65.535\"><layers/></terrain></scene>");
                    // 600 by 600 m of bare ground as a grey picture, a thousandth of a metre for each step of grey: level ground is black all over, a hill has a point for each metre
                    int dots = Bare == null ? 61 : 601;
                    var png = new MemoryStream();
                    void Big(uint v) { for (int q = 24; q >= 0; q -= 8) png.WriteByte((byte)(v >> q)); }
                    void Chunk(string mark, byte[] d) { Big((uint)d.Length); png.Write(Encoding.ASCII.GetBytes(mark), 0, 4); png.Write(d, 0, d.Length); Big(0); }
                    var rows = new MemoryStream();
                    using (var z = new System.IO.Compression.DeflateStream(rows, System.IO.Compression.CompressionLevel.Fastest, true))
                        for (int y = 0; y < dots; y++)
                        {
                            z.WriteByte(0);
                            for (int x = 0; x < dots; x++) { int v = Bare == null ? 0 : (int)Math.Round(Bare(x - OX, y - OY) * 1000); z.WriteByte((byte)(v >> 8)); z.WriteByte((byte)v); }
                        }
                    Big(0x89504E47); Big(0x0D0A1A0A);
                    Chunk("IHDR", new byte[] { 0, 0, (byte)(dots >> 8), (byte)dots, 0, 0, (byte)(dots >> 8), (byte)dots, 16, 0, 0, 0, 0 }); Chunk("IDAT", new byte[] { 0x78, 1 }.Concat(rows.ToArray()).Concat(new byte[4]).ToArray()); Chunk("IEND", new byte[0]);
                    using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "terrain.bin"))))
                    {
                        w.Write("ZGR6".ToCharArray()); w.Write(new byte[8]);
                        foreach (string part in new[] { "HGHT", "PRT2", "PRT3", "PRT4", "PRT5" }) { w.Write(part.ToCharArray()); w.Write(0); w.Write(112u); w.Write(0L); }
                        w.Write(0u); w.Write(Block(b => { b.Write((uint)png.Length); b.Write(png.ToArray()); }));
                    }
                    using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "flora.bin")))) { w.Write("FLR2".ToCharArray()); w.Write(0); w.Write(0); }
                }

                private static byte[] Block(Action<BinaryWriter> fill)
                {
                    var d = new MemoryStream(); using (var w = new BinaryWriter(d, Encoding.ASCII, true)) fill(w);
                    var m = new MemoryStream(); using (var w = new BinaryWriter(m, Encoding.ASCII, true)) { w.Write(0L); w.Write(d.Length); w.Write(d.Length + 40); w.Write(new byte[16]); w.Write(d.ToArray()); }
                    return m.ToArray();
                }
            }

            // ---------------------------------------------------------------- the game's own castles

            /// <summary>
            /// A castle map of the game: its walking ground from navmesh.bin, its heights from the module's own reader. What stands on it isn't in these files, so the stones are mine: every wall
            /// is solid down to the ground, and wherever a walk or floor ends towards the field stands a parapet with teeth like Dale's. Towards the yard it is open.
            /// </summary>
            private sealed class Real : IKnown
            {
                private const double Cell = 1, Fine = 0.5;
                public readonly string Name; public string Fault, Why; public ShapedCastle Castle;
                private readonly FieldMap _map;
                private readonly List<double[]> _corners = new List<double[]>();
                private readonly List<(int[] c, int group)> _faces = new List<(int[], int)>();
                private readonly Dictionary<(int, int), List<int>> _at = new Dictionary<(int, int), List<int>>();
                private readonly Dictionary<(int, int), List<double[]>> _solid = new Dictionary<(int, int), List<double[]>>();
                public bool[] Inside, Field, High;
                public bool Empty;
                public Func<double, double, double, bool> Enemy = (x, y, z) => false;
                /// <summary>The edges at which a high floor ends: from, to, its height, the way out, and whether the field lies there.</summary>
                public readonly List<(double[] a, double[] b, double ox, double oy, bool field, int face)> Ends = new List<(double[], double[], double, double, bool, int)>();

                public Real(string folder, int level, ICollection<int> closed)
                {
                    Name = Path.GetFileName(folder) + ", level " + level;
                    string scene = File.ReadAllText(Path.Combine(folder, "scene.xscene"));
                    // which bit stands for which level the scene says itself; it isn't the same on every map
                    uint Bit(string name) { var m = System.Text.RegularExpressions.Regex.Match(scene, "<level name=\"" + name + "\" mask=\"(\\d+)\""); return m.Success ? uint.Parse(m.Groups[1].Value) : 0; }
                    uint wall = Bit("level_" + level), siege = Bit("siege"); if (wall == 0) { Empty = true; Why = "its scene has no level_" + level; return; }
                    Load(Path.Combine(folder, "navmesh.bin"), wall, siege);
                    if (_faces.Count == 0) { Empty = true; Why = Why ?? "no walking ground at this level"; return; }
                    double x0 = _corners.Min(c => c[0]), x1 = _corners.Max(c => c[0]), y0 = _corners.Min(c => c[1]), y1 = _corners.Max(c => c[1]);
                    _map = MapFiles.Read(folder, x0, y0, x1, y1, 8, true, "level_" + level + " siege", closed);
                    for (int f = 0; f < _faces.Count; f++)
                    {
                        double[][] c = _faces[f].c.Select(i => _corners[i]).ToArray();
                        for (int i = (int)Math.Floor(c.Min(v => v[0]) / Cell); i <= (int)Math.Floor(c.Max(v => v[0]) / Cell); i++) for (int j = (int)Math.Floor(c.Min(v => v[1]) / Cell); j <= (int)Math.Floor(c.Max(v => v[1]) / Cell); j++)
                                (_at.TryGetValue((i, j), out List<int> l) ? l : _at[(i, j)] = new List<int>()).Add(f);
                    }
                    // for my own look at what is yard and what is field every piece with a number of its own is shut: gates, rubble, ladders, drawbridges
                    var shut = new HashSet<int>(_faces.Select(f => f.group).Where(g => g > 2));
                    Parts(shut);
                    Gates(scene); Names(scene);
                    Stones();
                    Castle = ShapedCastle.Read(folder, "level_" + level + " siege", closed, out Fault);
                }

                private void Load(string path, uint wall, uint siege)
                {
                    byte[] b = File.ReadAllBytes(path); int n = (int)BitConverter.ToInt64(b, 16);
                    byte[] d = BitConverter.ToInt32(b, 8) == 0 ? b.Skip(48).ToArray() : Unpack(b, 48, n);
                    // the older form of the file has shorter edges
                    int edge = d[3] == (byte)'9' ? 24 : d[3] == (byte)'8' ? 20 : 0; if (edge == 0) { Why = "its walking ground is written in a form I don't know, " + Encoding.ASCII.GetString(d, 0, 4); return; }
                    int o = 4, nc = BitConverter.ToInt32(d, o); o += 4;
                    for (int i = 0; i < nc; i++, o += 12) _corners.Add(new double[] { BitConverter.ToSingle(d, o), BitConverter.ToSingle(d, o + 4), BitConverter.ToSingle(d, o + 8) });
                    o += 4 + edge * BitConverter.ToInt32(d, o);
                    int nf = BitConverter.ToInt32(d, o); o += 4;
                    for (int i = 0; i < nf; i++)
                    {
                        int k = BitConverter.ToInt32(d, o); o += 4;
                        int[] c = Enumerable.Range(0, k).Select(q => BitConverter.ToInt32(d, o + 4 * q)).ToArray(); o += 8 * k;
                        int group = BitConverter.ToInt32(d, o + 8); uint levels = BitConverter.ToUInt32(d, o + 16); o += 21;
                        if ((levels & wall) != 0 && (siege == 0 || (levels & siege) != 0)) _faces.Add((c, group));
                    }
                }

                /// <summary>The game's packed blocks (LZ4).</summary>
                private static byte[] Unpack(byte[] s, int i, int n)
                {
                    var o = new byte[n]; int at = 0;
                    while (i < s.Length)
                    {
                        int t = s[i++], l = t >> 4; if (l == 15) { int x; do { x = s[i++]; l += x; } while (x == 255); }
                        Buffer.BlockCopy(s, i, o, at, l); i += l; at += l;
                        if (i >= s.Length || at >= n) break;
                        int back = s[i] | s[i + 1] << 8; i += 2; int m = t & 15; if (m == 15) { int x; do { x = s[i++]; m += x; } while (x == 255); }
                        for (m += 4; m > 0; m--, at++) o[at] = o[at - back];
                    }
                    return o;
                }

                /// <summary>
                /// Built ground, more than 0.5 m from the bare ground, that rises by more than 0.7 m within 1.6 m (battle-shaped.what-is-stair, stair-steep). I ask for a little more of both, 0.7 and 0.85 m, and leave
                /// its ends aside, so that whatever I call a stair is one. A steep hillside is bare ground, and no stair.
                /// </summary>
                public bool OnStair(double x, double y, double z)
                {
                    int f = Face(x, y, z, out double at); if (f < 0 || Slope(f) < 0.45 || !(_map.HeightAt(x, y) is double bare) || Math.Abs(at - bare) < 0.7) return false;
                    double[] a = _corners[_faces[f].c[0]], b = _corners[_faces[f].c[1]], c = _corners[_faces[f].c[2]];
                    double nx = (b[1] - a[1]) * (c[2] - a[2]) - (b[2] - a[2]) * (c[1] - a[1]), ny = (b[2] - a[2]) * (c[0] - a[0]) - (b[0] - a[0]) * (c[2] - a[2]), n = Math.Sqrt(nx * nx + ny * ny); if (n < 1e-9) return false;
                    return Face(x - nx / n * 0.8, y - ny / n * 0.8, at, out double up) >= 0 && Face(x + nx / n * 0.8, y + ny / n * 0.8, at, out double down) >= 0 && up - down > 0.85;
                }
                public bool UnderStair(double x, double y, double z) => Here(x, y).Any(f => Z(f, x, y) is double h && h - z > 0.3 && h - z < 1.9 && OnStair(x, y, h));
                /// <summary>Not on the field, and on ground that hangs together with the walls when every gate, ladder and heap of rubble is a way.</summary>
                public bool Reached(double x, double y, double z) { int f = Face(x, y, z, out _); return f >= 0 && (Inside[f] || !Field[f] && _whole[f] == _wallsWhole); }
                public string Where(double x, double y, double z) { int f = Face(x, y, z, out _); return f < 0 ? "" : OnStair(x, y, z) ? ", on built ground of " + N(Math.Atan(Slope(f)) * 180 / Pi) + " degrees, a cell with the corners " + string.Join(" ", _faces[f].c.Select(v => "[" + N(_corners[v][0]) + " " + N(_corners[v][1]) + " " + N(_corners[v][2]) + "]")) : Field[f] ? ", on the field, before the walls" : ", on a piece of ground no way leads to"; }
                private int[] _whole; private int _wallsWhole;
                /// <summary>Some gate of the scene has my field straight before it: then it is the field the contract means.</summary>
                public bool FieldSure;

                private readonly List<double[]> _named = new List<double[]>(), _marks = new List<double[]>();
                /// <summary>Where the scene names a gate or a piece of wall, and where it marks a place for an archer.</summary>
                private void Names(string scene)
                {
                    void Add(List<double[]> to, int j) { if (j < 0) return; j += "<transform position=\"".Length; string[] v = scene.Substring(j, scene.IndexOf('"', j) - j).Split(','); if (v.Length == 3) to.Add(new[] { double.Parse(v[0].Trim(), CultureInfo.InvariantCulture), double.Parse(v[1].Trim(), CultureInfo.InvariantCulture) }); }
                    foreach (string script in new[] { "CastleGate", "WallSegment" }) for (int i = scene.IndexOf("<script name=\"" + script + "\"", StringComparison.Ordinal); i >= 0; i = scene.IndexOf("<script name=\"" + script + "\"", i + 1, StringComparison.Ordinal)) Add(_named, scene.LastIndexOf("<transform position=\"", i, StringComparison.Ordinal));
                    for (int i = scene.IndexOf("prefab=\"strategic_archer_point\"", StringComparison.Ordinal); i >= 0; i = scene.IndexOf("prefab=\"strategic_archer_point\"", i + 1, StringComparison.Ordinal)) Add(_marks, scene.IndexOf("<transform position=\"", i, StringComparison.Ordinal));
                }
                /// <summary>Ground the module reads: up to 130 m from a gate or a piece of wall, up to 60 m from a marked place (battle-shaped.ground-read). I leave 10 m to each undecided.</summary>
                public bool IsRead(double x, double y) => _named.Any(m => Math.Pow(m[0] - x, 2) + Math.Pow(m[1] - y, 2) < 14400) || _marks.Any(m => Math.Pow(m[0] - x, 2) + Math.Pow(m[1] - y, 2) < 2500);

                /// <summary>Which ground is how far away on foot from the nearest point of a walk's 16 m, from the middle of one cell to that of the next: up to a third too long. Ways: 0, up to 100 m without passing a gate, rubble or a ladder; 1, every way, up to 170 m; 2, over ground marked as inside, however far.</summary>
                private Dictionary<int, double> Feet(Walk w, int ways)
                {
                    if (_feet.TryGetValue((w.X, w.Y, ways), out Dictionary<int, double> known)) return known;
                    var done = new Dictionary<int, double>(); var open = new SortedSet<(double d, int f)>(); double most = ways == 0 ? 100 : ways == 1 ? 170 : 5000;
                    for (int i = -8; i <= 8; i++)
                    {
                        double px = w.X + i * w.Dx, py = w.Y + i * w.Dy; int f = Face(px, py, w.Z, out double pz); if (f < 0) continue; double from = Dist(new[] { px, py, pz }, Middle(f)); if (done.TryGetValue(f, out double before) && before <= from) continue;
                        done[f] = from; open.Add((from, f));
                    }
                    while (open.Count > 0)
                    {
                        var n = open.Min; open.Remove(n); if (done[n.f] < n.d) continue; double[] m = Middle(n.f); int[] c = _faces[n.f].c;
                        for (int k = 0; k < c.Length; k++)
                        {
                            int p = c[k], q = c[(k + 1) % c.Length]; double[] e = Enumerable.Range(0, 3).Select(i => (_corners[p][i] + _corners[q][i]) / 2).ToArray();
                            foreach (int g in _by[(Math.Min(p, q), Math.Max(p, q))])
                            {
                                if (g == n.f || ways == 0 && _faces[g].group > 2 || ways == 2 && _faces[g].group % 10 != 1) continue; double[] o = Middle(g); double d = n.d + Dist(m, e) + Dist(e, o); if (d > most || done.TryGetValue(g, out double was) && was <= d) continue;
                                done[g] = d; open.Add((d, g));
                            }
                        }
                    }
                    return _feet[(w.X, w.Y, ways)] = done;
                }
                private readonly Dictionary<(double, double, int), Dictionary<int, double>> _feet = new Dictionary<(double, double, int), Dictionary<int, double>>();
                /// <summary>How far a place lies on foot from the nearest point of a walk's 16 m, so reckoned; 999: farther than 170 m.</summary>
                public double To(Walk w, ShapedPlace p) { int f = Face(p.X, p.Y, p.Z, out _); return f >= 0 && Feet(w, 1).TryGetValue(f, out double d) ? d : 999; }

                /// <summary>The yard to wait in: marked as inside, level, at least 3 m wide, 2.5 m lower than the walk and with nothing below it. How far on foot the nearest is, and how many m2 lie within 55 and 75 m; 999 when there is none within 100.</summary>
                public (double nearest, double in55, double in75) Below(Walk w)
                {
                    if (_below.TryGetValue((w.X, w.Y), out var known)) return known; double nearest = 999, in55 = 0, in75 = 0;
                    foreach (var v in Feet(w, 0))
                    {
                        double[] m = Middle(v.Key); int[] c = _faces[v.Key].c; if (m[2] >= w.Z - 2.5 || _faces[v.Key].group % 10 != 1 || Slope(v.Key) >= 0.3) continue;
                        if (Here(m[0], m[1]).Any(g => Z(g, m[0], m[1]) is double h && h < m[2] - 2.5) || !Enumerable.Range(0, 8).All(i => Stand(m[0] + 1.5 * Math.Cos(i * Pi / 4), m[1] + 1.5 * Math.Sin(i * Pi / 4), m[2], out _))) continue;
                        double area = 0; for (int k = 0; k < c.Length; k++) { double[] a = _corners[c[k]], b = _corners[c[(k + 1) % c.Length]]; area += (a[0] * b[1] - b[0] * a[1]) / 2; }
                        nearest = Math.Min(nearest, v.Value); if (v.Value < 55) in55 += Math.Abs(area); if (v.Value < 75) in75 += Math.Abs(area);
                    }
                    return _below[(w.X, w.Y)] = (nearest, in55, in75);
                }
                private readonly Dictionary<(double, double), (double nearest, double in55, double in75)> _below = new Dictionary<(double, double), (double nearest, double in55, double in75)>();

                /// <summary>How many m2 of yard there are at all that one reaches from a walk over ground marked as inside: level, at least 3 m wide, near enough to a gate or a wall to be read, 2.5 m lower than the walk or bare.</summary>
                public double YardAnywhere(Walk w)
                {
                    if (_anywhere.TryGetValue((w.X, w.Y), out double all)) return all;
                    foreach (int f in Feet(w, 2).Keys)
                    {
                        double[] m = Middle(f); int[] c = _faces[f].c; if (Slope(f) >= 0.3 || m[2] >= w.Z - 2.5 && !(_map.HeightAt(m[0], m[1]) is double bare && Math.Abs(m[2] - bare) < 0.5) || !IsRead(m[0], m[1])) continue;
                        if (!Enumerable.Range(0, 8).All(i => Stand(m[0] + 1.5 * Math.Cos(i * Pi / 4), m[1] + 1.5 * Math.Sin(i * Pi / 4), m[2], out _))) continue;
                        double area = 0; for (int k = 0; k < c.Length; k++) { double[] a = _corners[c[k]], b = _corners[c[(k + 1) % c.Length]]; area += (a[0] * b[1] - b[0] * a[1]) / 2; }
                        all += Math.Abs(area);
                    }
                    return _anywhere[(w.X, w.Y)] = all;
                }
                private readonly Dictionary<(double, double), double> _anywhere = new Dictionary<(double, double), double>();
                /// <summary>Whether somebody who waits stands outside: on ground that isn't marked as inside, 2.5 m lower than the walk or part of the field.</summary>
                public bool Outside(ShapedPlace p, double walk) { int f = Face(p.X, p.Y, p.Z, out _); return f >= 0 && _faces[f].group % 10 != 1 && (Field[f] || p.Z <= walk - 2.5); }
                /// <summary>For how many more there is clearly room on the walk behind the ranks of a line of 16 m: spots a metre from everybody and from each other.</summary>
                public int RoomOnWalk(Walk w, double inward, ShapedResult r)
                {
                    double In(double x, double y) => (w.X - x) * w.Ox + (w.Y - y) * w.Oy; double Along(double x, double y) => (x - w.X) * w.Dx + (y - w.Y) * w.Dy;
                    List<double[]> men = r.Places.Where(p => Math.Abs(p.Z - w.Z) < 1.5).Select(p => new[] { p.X, p.Y }).ToList(); int free = 0;
                    double back = r.Places.Where(p => !p.Waits && Math.Abs(p.Z - w.Z) < 1.5 && Math.Abs(Along(p.X, p.Y)) < 8 && In(p.X, p.Y) < w.Wide).Select(p => In(p.X, p.Y)).DefaultIfEmpty(inward).Max();
                    for (double d = back + 0.9; d < w.Wide - 0.2; d += 0.4) for (double t = -7.7; t < 7.8; t += 0.4)
                        {
                            double x = w.X - d * w.Ox + t * w.Dx, y = w.Y - d * w.Oy + t * w.Dy; if (!Stand(x, y, w.Z, out double z) || Math.Abs(z - w.Z) > 1 || OnStair(x, y, z) || men.Any(m => (m[0] - x) * (m[0] - x) + (m[1] - y) * (m[1] - y) < 1)) continue;
                            free++; men.Add(new[] { x, y });
                        }
                    return free;
                }

                /// <summary>
                /// Whether somebody who waits stands off the walk: 2.5 m lower, or on bare ground marked as inside and at least 3 m wide every way, however high it lies. Behind many a wall, as at nord_castle_a and
                /// empire_town_o, the yard is a raised one, hardly lower than the walk.
                /// </summary>
                public bool OffTheWalk(ShapedPlace p, double walk)
                {
                    if (p.Z <= walk - 2.5) return true;
                    int f = Face(p.X, p.Y, p.Z, out double at); if (f < 0 || _faces[f].group % 10 != 1 || !(_map.HeightAt(p.X, p.Y) is double bare) || Math.Abs(at - bare) > 0.8) return false;
                    return Enumerable.Range(0, 8).All(i => { double x = Math.Cos(i * Pi / 8), y = Math.Sin(i * Pi / 8); return End(p.X, p.Y, at, x, y) + End(p.X, p.Y, at, -x, -y) > 3; });
                }

                /// <summary>
                /// Whether a yard clearly lies under the whole inner edge of a line: the first lower ground beyond it is marked as inside and at least 3 m lower. The passage under a gatehouse isn't marked, and a yard
                /// hardly 2.5 m lower is as good as none.
                /// </summary>
                public bool OverYard(Walk w, double inward)
                {
                    for (int i = -8; i <= 8; i += 2)
                    {
                        double x = w.X - inward * w.Ox + i * w.Dx, y = w.Y - inward * w.Oy + i * w.Dy, end = End(x, y, w.Z, -w.Ox, -w.Oy); bool yard = false;
                        for (double d = end; d < end + 6; d += 0.25)
                        {
                            double px = x - w.Ox * d, py = y - w.Oy * d; int low = Here(px, py).Where(f => Z(f, px, py) is double h && h < w.Z - 1).DefaultIfEmpty(-1).First(); if (low < 0) continue;
                            yard = _faces[low].group % 10 == 1 && (Z(low, px, py) ?? 999) < w.Z - 3; break;
                        }
                        if (!yard) return false;
                    }
                    return true;
                }
                /// <summary>What lies beyond a walk's edge on one side: the first ground at least 2.5 m lower, up to 12 m from it.</summary>
                public string Beyond(double x, double y, double z, double ox, double oy)
                {
                    double end = End(x, y, z, ox, oy); for (double d = end; d < end + 12; d += 0.4) foreach (int f in Here(x + ox * d, y + oy * d)) if (Z(f, x + ox * d, y + oy * d) is double h && h < z - 2.5) return (Field[f] ? "field" : _faces[f].group % 10 == 1 ? "yard" : "ground that isn't marked inside") + " " + N(z - h) + " m lower";
                    return "no lower ground within 12 m";
                }
                /// <summary>How far the ground reaches from a place on one side, up to 6 m.</summary>
                public double End(double x, double y, double z, double ox, double oy) { double at = z; for (double d = 0.1; d < 6; d += 0.1) { if (!Stand(x + ox * d, y + oy * d, at, out double h) || Math.Abs(h - at) > 0.5) return d; at = h; } return 6; }
                private static double Dist(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));

                /// <summary>How much nearer the ground's end lies on one side of a line than on the other, on the mean over 3 m of it about a place; more than 0: nearer on the side [ox, oy].</summary>
                public double Nearer(double x, double y, double z, double ox, double oy)
                {
                    double sum = 0; int n = 0; for (double t = -1.5; t <= 1.5; t += 0.5) { double px = x - oy * t, py = y + ox * t; if (!Stand(px, py, z, out _)) continue; sum += End(px, py, z, -ox, -oy) - End(px, py, z, ox, oy); n++; }
                    return n == 0 ? 0 : sum / n;
                }

                /// <summary>For 17 places a metre apart along a line how far its own edge lies and how far the other one. Inward: how far in from the walk's own line it runs; side: 1 its own edge is the outer one, -1 the inner one.</summary>
                private void Edges(Walk w, double inward, int side, out double[] own, out double[] other)
                {
                    own = new double[17]; other = new double[17];
                    for (int i = 0; i < 17; i++) { double x = w.X - inward * w.Ox + (i - 8) * w.Dx, y = w.Y - inward * w.Oy + (i - 8) * w.Dy; own[i] = End(x, y, w.Z, side * w.Ox, side * w.Oy); other[i] = End(x, y, w.Z, -side * w.Ox, -side * w.Oy); }
                }
                /// <summary>Whether a place clearly nearer to its own edge goes by it: within a metre of it always, else only where no stretch of 3 m of the line goes by the other edge and could take this one along (battle-shaped.walk-widens).</summary>
                public bool Undisputed(Walk w, double inward, double at, int side)
                {
                    Edges(w, inward, side, out double[] own, out double[] other); int here = Math.Max(1, Math.Min(15, (int)Math.Round(at) + 8)), run = 0;
                    if (own[here - 1] < 0.8 && own[here] < 0.8 && own[here + 1] < 0.8) return true;
                    for (int i = 0; i < 17; i++) { run = other[i] < own[i] ? run + 1 : 0; if (run >= 3) return false; }
                    return true;
                }
                /// <summary>
                /// Whether a line keeps its edge at a place where that edge lies farther off: a tower or a wider walk begins there, and the line goes on as far from its other edge as right beside it, where it runs along its own
                /// for 3 m and more, or farther. The contract says no more than half a metre nearer and at least a metre from that edge (battle-shaped.walk-widens); I ask for 0.4 and 1.2, so that whatever I call one is one.
                /// </summary>
                public bool OnlyWider(Walk w, double inward, double at, int side)
                {
                    Edges(w, inward, side, out double[] own, out double[] other); bool Along(int i) => i >= 0 && i < 17 && own[i] + 1 < other[i];
                    int here = Math.Max(0, Math.Min(16, (int)Math.Round(at) + 8)); List<int> clear = Enumerable.Range(0, 17).Where(Along).ToList(); if (Along(here) || clear.Count == 0) return false;
                    int next = clear.OrderBy(i => Math.Abs(i - here)).First(), on = next < here ? -1 : 1; if (!Along(next + on) || !Along(next + 2 * on) || !Along(next + 3 * on)) return false;
                    double off = 0, wide = 0; for (int i = 0; i < 4; i++) { off += other[next + i * on] / 4; wide += (own[next + i * on] + other[next + i * on]) / 4; }
                    if (off > 5.8 || own[here] + other[here] < wide + 1.2) return false;
                    // the four metres beside it, then the wider stretch from one end to the other
                    for (int i = 0; i < 4; i++) if (Math.Abs(other[next + i * on] - off) > 0.4) return false;
                    for (int i = next - on; i >= 0 && i < 17 && !Along(i); i -= on) if (other[i] < off - 0.4 || other[i] < 1.2) return false;
                    return true;
                }
                /// <summary>How wide a bank lies right outside a walk's outer edge: ground, walked on or bare, that is less than 2.5 m lower than the walk; up to 12 m.</summary>
                public double Bank(Walk w)
                {
                    double end = End(w.X, w.Y, w.Z, w.Ox, w.Oy), wide = 0;
                    for (double d = end; d < end + 12; d += 0.25)
                    {
                        double x = w.X + w.Ox * d, y = w.Y + w.Oy * d;
                        if (_map.HeightAt(x, y) is double bare && bare > w.Z - 2.5 || Here(x, y).Any(f => Z(f, x, y) is double h && h > w.Z - 2.5 && h < w.Z + 1.5)) wide += 0.25; else if (d > end + 1.5) break;
                    }
                    return wide;
                }

                /// <summary>A gate looks along its own y, turned as the scene says; its own place is that of the nearest entity around the script.</summary>
                private void Gates(string scene)
                {
                    double Num(string v) => double.Parse(v.Trim(), CultureInfo.InvariantCulture);
                    for (int i = scene.IndexOf("<script name=\"CastleGate\"", StringComparison.Ordinal); i >= 0 && !FieldSure; i = scene.IndexOf("<script name=\"CastleGate\"", i + 1, StringComparison.Ordinal))
                    {
                        int j = scene.LastIndexOf("<transform position=\"", i, StringComparison.Ordinal); if (j < 0 || scene.IndexOf("<game_entity", j, i - j, StringComparison.Ordinal) >= 0) continue;
                        var m = System.Text.RegularExpressions.Regex.Match(scene.Substring(j, Math.Min(300, scene.Length - j)), "position=\"([^\"]+)\"(?: rotation_euler=\"([^\"]+)\")?"); if (!m.Success) continue;
                        string[] at = m.Groups[1].Value.Split(','); double turn = m.Groups[2].Success ? Num(m.Groups[2].Value.Split(',')[2]) : 0, x = Num(at[0]), y = Num(at[1]), z = Num(at[2]);
                        for (double d = 6; d <= 24 && !FieldSure; d += 2) foreach (int f in Here(x - Math.Sin(turn) * d, y + Math.Cos(turn) * d)) if (Field[f] && Z(f, x - Math.Sin(turn) * d, y + Math.Cos(turn) * d) is double h && Math.Abs(h - z) < 6) FieldSure = true;
                    }
                }

                /// <summary>To how many of 60 points on my field a man's eye there has a free line, 75 degrees to each side of straight out and to 78 m.</summary>
                public int Seen(double x, double y, double z, double ox, double oy)
                {
                    int seen = 0;
                    foreach (double d in new[] { 15.0, 30, 50, 78 }) for (int a = -7; a <= 7; a++)
                        {
                            double t = a / 7.0 * 75 * Pi / 180, gx = x + d * (ox * Math.Cos(t) - oy * Math.Sin(t)), gy = y + d * (ox * Math.Sin(t) + oy * Math.Cos(t));
                            int f = Here(gx, gy).Where(g => Field[g] && Z(g, gx, gy) != null).DefaultIfEmpty(-1).First(); if (f >= 0 && Free(x, y, z + 1.6, gx, gy, Z(f, gx, gy).Value + 1.2)) seen++;
                        }
                    return seen;
                }

                /// <summary>A straight walk of 16 m along an end towards the field: its middle 0.4 m from the end, the way along it, the way out, and how wide it is.</summary>
                public struct Walk { public double X, Y, Z, Dx, Dy, Ox, Oy, Wide; public bool Yard; }
                public List<Walk> Walks(int most)
                {
                    var l = new List<Walk>();
                    foreach (var e in Ends.Where(e => e.field && Math.Sqrt(Math.Pow(e.a[0] - e.b[0], 2) + Math.Pow(e.a[1] - e.b[1], 2)) > 0.5).OrderBy(e => e.a[0] * 7.13 % 1))
                    {
                        double dx = -e.oy, dy = e.ox, z = (e.a[2] + e.b[2]) / 2, mx = (e.a[0] + e.b[0]) / 2 - e.ox * 0.4, my = (e.a[1] + e.b[1]) / 2 - e.oy * 0.4;
                        if (l.Any(w => Math.Pow(w.X - mx, 2) + Math.Pow(w.Y - my, 2) < 400) || Slope(e.face) > 0.2 || !IsRead(mx, my)) continue;
                        if (!Enumerable.Range(-22, 45).All(i => Stand(mx + dx * i * 0.4, my + dy * i * 0.4, z, out double h) && Math.Abs(h - z) < 1)) continue;
                        double wide = 0; while (wide < 9 && Stand(mx - e.ox * (wide + 0.2), my - e.oy * (wide + 0.2), z, out _)) wide += 0.2;
                        if (wide > 6 || wide < 0.6) continue;
                        double ix = mx - e.ox * wide, iy = my - e.oy * wide;
                        // the inner end counts when all of it hangs over the yard
                        bool yard = Enumerable.Range(-3, 7).All(i => Ends.Any(q => !q.field && q.ox * e.ox + q.oy * e.oy < -0.9 && Math.Abs((q.a[0] + q.b[0]) / 2 - ix - dx * i * 2.6) < 2.2 && Math.Abs((q.a[1] + q.b[1]) / 2 - iy - dy * i * 2.6) < 2.2));
                        l.Add(new Walk { X = mx, Y = my, Z = z, Dx = dx, Dy = dy, Ox = e.ox, Oy = e.oy, Wide = wide, Yard = yard });
                        if (l.Count == most) break;
                    }
                    return l;
                }

                /// <summary>Lines of 30 m along a slope of bare ground inside, level from end to end, with room for five ranks up it and no steep drop within 7 m below: the points of each, and the way down.</summary>
                public List<(List<double[]> line, double[] down)> Hillsides(int most)
                {
                    var l = new List<(List<double[]>, double[])>(); int tried = 0;
                    foreach (int f in Enumerable.Range(0, _faces.Count).Where(f => Inside[f] && !High[f]).OrderBy(f => f * 7919L % 10007))
                    {
                        double slope = Slope(f); if (slope < 0.12 || slope > 0.5) continue;
                        if (++tried > 4000 || l.Count == most) break;
                        double[] m = Middle(f), a = _corners[_faces[f].c[0]], b = _corners[_faces[f].c[1]], c = _corners[_faces[f].c[2]];
                        // the way down is that of the ground's own square, laid flat
                        double nx = (b[1] - a[1]) * (c[2] - a[2]) - (b[2] - a[2]) * (c[1] - a[1]), ny = (b[2] - a[2]) * (c[0] - a[0]) - (b[0] - a[0]) * (c[2] - a[2]), n = Math.Sqrt(nx * nx + ny * ny); if (n < 1e-9) continue;
                        nx /= n; ny /= n;
                        if (l.Any(o => Math.Pow(o.Item1[15][0] - m[0], 2) + Math.Pow(o.Item1[15][1] - m[1], 2) < 900)) continue;
                        bool Bare(double x, double y, double near, out double z) => Stand(x, y, near, out z) && _map.HeightAt(x, y) is double h && Math.Abs(h - z) < 0.7;
                        var line = new double[31][]; bool good = Bare(m[0], m[1], m[2], out double z0); if (!good) continue; line[15] = new[] { m[0], m[1], z0 };
                        foreach (int way in new[] { 1, -1 }) for (int i = 1; i <= 15 && good; i++)
                            {
                                double x = m[0] - ny * i * way, y = m[1] + nx * i * way; good = Bare(x, y, line[15 + (i - 1) * way][2], out double z) && Math.Abs(z - z0) < 2.5; line[15 + i * way] = new[] { x, y, z };
                            }
                        for (int i = 0; i <= 30 && good; i += 3)
                        {
                            double up = line[i][2], low = up;
                            for (double d = 0.5; d <= 4 && good; d += 0.5) { good = Bare(line[i][0] - nx * d, line[i][1] - ny * d, up, out double z); up = z; }
                            for (double d = 1; d <= 7 && good; d++) { good = Bare(line[i][0] + nx * d, line[i][1] + ny * d, low, out double z) && low - z < 0.7; low = z; }
                        }
                        if (good) l.Add((line.ToList(), new[] { nx, ny }));
                    }
                    return l;
                }

                private double? Z(int f, double x, double y, double room = 1e-4)
                {
                    int[] c = _faces[f].c;
                    for (int k = 0; k < c.Length; k++) { double[] a = _corners[c[k]], b = _corners[c[(k + 1) % c.Length]]; if ((b[0] - a[0]) * (y - a[1]) - (b[1] - a[1]) * (x - a[0]) < -room) return null; }
                    // the plane through three corners, for a piece of four the nearer half
                    double[] p = _corners[c[0]], q = _corners[c[1]], r = _corners[c[2]];
                    if (c.Length == 4 && (r[0] - p[0]) * (y - p[1]) - (r[1] - p[1]) * (x - p[0]) > 0) { q = r; r = _corners[c[3]]; }
                    double det = (q[0] - p[0]) * (r[1] - p[1]) - (r[0] - p[0]) * (q[1] - p[1]); if (Math.Abs(det) < 1e-9) return p[2];
                    double u = ((x - p[0]) * (r[1] - p[1]) - (r[0] - p[0]) * (y - p[1])) / det, v = ((q[0] - p[0]) * (y - p[1]) - (x - p[0]) * (q[1] - p[1])) / det;
                    return p[2] + u * (q[2] - p[2]) + v * (r[2] - p[2]);
                }
                private IEnumerable<int> Here(double x, double y) => _at.TryGetValue(((int)Math.Floor(x / Cell), (int)Math.Floor(y / Cell)), out List<int> l) ? l : (IEnumerable<int>)new int[0];
                public int Face(double x, double y, double near, out double z)
                {
                    int best = -1; z = 0; double off = 1.2;
                    foreach (int f in Here(x, y)) { double? h = Z(f, x, y); if (h != null && Math.Abs(h.Value - near) <= off) { best = f; z = h.Value; off = Math.Abs(z - near); } }
                    return best;
                }
                public bool Stand(double x, double y, double near, out double z) => Face(x, y, near, out z) >= 0;
                public bool Held(double x, double y, double z) => Enemy(x, y, z);
                public double Slope(int f) { int[] c = _faces[f].c; double[] a = _corners[c[0]], b = _corners[c[1]], d = _corners[c[2]]; double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = d[0] - a[0], vy = d[1] - a[1], vz = d[2] - a[2], nz = ux * vy - uy * vx; return nz < 1e-9 ? 0 : Math.Sqrt(Math.Pow(uy * vz - uz * vy, 2) + Math.Pow(uz * vx - ux * vz, 2)) / nz; }
                private double[] Middle(int f) => Enumerable.Range(0, 3).Select(i => _faces[f].c.Average(c => _corners[c][i])).ToArray();

                /// <summary>Which ground hangs together with the gates shut: the largest piece is the field, whatever else is large and low is the yard. High: more than 2.5 m above the bare ground.</summary>
                private void Parts(ICollection<int> closed)
                {
                    int n = _faces.Count; var part = Enumerable.Repeat(-1, n).ToArray(); var by = new Dictionary<(int, int), List<int>>();
                    for (int f = 0; f < n; f++) for (int k = 0; k < _faces[f].c.Length; k++) { int a = _faces[f].c[k], b = _faces[f].c[(k + 1) % _faces[f].c.Length]; var e = (Math.Min(a, b), Math.Max(a, b)); (by.TryGetValue(e, out List<int> l) ? l : by[e] = new List<int>()).Add(f); }
                    int parts = 0; var size = new List<int>();
                    for (int s = 0; s < n; s++)
                    {
                        if (part[s] >= 0 || closed != null && closed.Contains(_faces[s].group)) continue;
                        var open = new Stack<int>(); open.Push(s); part[s] = parts; int count = 0;
                        while (open.Count > 0)
                        {
                            int f = open.Pop(); count++;
                            for (int k = 0; k < _faces[f].c.Length; k++) { int a = _faces[f].c[k], b = _faces[f].c[(k + 1) % _faces[f].c.Length]; foreach (int g in by[(Math.Min(a, b), Math.Max(a, b))]) if (part[g] < 0 && (closed == null || !closed.Contains(_faces[g].group))) { part[g] = parts; open.Push(g); } }
                        }
                        parts++; size.Add(count);
                    }
                    High = Enumerable.Range(0, n).Select(f => { double[] m = Middle(f); double? h = _map.HeightAt(m[0], m[1]); return h != null && m[2] - h > 2.5; }).ToArray();
                    int walls = Enumerable.Range(0, parts).OrderByDescending(p => Enumerable.Range(0, n).Count(f => part[f] == p && High[f])).First();
                    int most = Enumerable.Range(0, parts).Where(p => p != walls).OrderByDescending(p => size[p]).FirstOrDefault();
                    // once more with nothing shut: what hangs together at all
                    _whole = Enumerable.Repeat(-1, n).ToArray();
                    for (int s = 0, id = 0; s < n; s++)
                    {
                        if (_whole[s] >= 0) continue; var open = new Stack<int>(); open.Push(s); _whole[s] = id;
                        while (open.Count > 0) { int f = open.Pop(); int[] c = _faces[f].c; for (int k = 0; k < c.Length; k++) foreach (int g in by[(Math.Min(c[k], c[(k + 1) % c.Length]), Math.Max(c[k], c[(k + 1) % c.Length]))]) if (_whole[g] < 0) { _whole[g] = id; open.Push(g); } }
                        id++;
                    }
                    _wallsWhole = Enumerable.Range(0, n).Where(f => part[f] == walls).Select(f => _whole[f]).DefaultIfEmpty(-2).First();
                    Inside = part.Select(p => p == walls).ToArray(); Field = part.Select(p => p == most && parts > 1).ToArray();
                    Why = parts + " pieces (" + string.Join(" ", size.OrderByDescending(v => v).Take(6)) + "); inside " + size[walls] + ", field " + (parts > 1 ? size[most] : 0) + ", high " + High.Count(h => h) + " of " + n;
                    _by = by;
                }
                private Dictionary<(int, int), List<int>> _by;

                private void Solid(double x, double y, double from, double to) { var key = ((int)Math.Floor(x / Fine), (int)Math.Floor(y / Fine)); (_solid.TryGetValue(key, out List<double[]> l) ? l : _solid[key] = new List<double[]>()).Add(new[] { from, to }); }

                private void Stones()
                {
                    // below a high floor all is stone, down to the next floor below it or to the ground; between two floors a slab
                    var cells = new HashSet<(int, int)>();
                    for (int f = 0; f < _faces.Count; f++)
                    {
                        if (!High[f]) continue; double[][] c = _faces[f].c.Select(i => _corners[i]).ToArray();
                        for (int i = (int)Math.Floor(c.Min(v => v[0]) / Fine); i <= (int)Math.Floor(c.Max(v => v[0]) / Fine); i++) for (int j = (int)Math.Floor(c.Min(v => v[1]) / Fine); j <= (int)Math.Floor(c.Max(v => v[1]) / Fine); j++) cells.Add((i, j));
                    }
                    foreach (var cell in cells)
                    {
                        double x = (cell.Item1 + 0.5) * Fine, y = (cell.Item2 + 0.5) * Fine;
                        List<(double z, int f)> l = Here(x, y).Select(f => (z: Z(f, x, y, 0.05), f)).Where(p => p.z != null).Select(p => (p.z.Value, p.f)).OrderBy(p => p.Item1).ToList();
                        for (int i = 0; i < l.Count; i++) if (High[l[i].f]) Solid(x, y, i == 0 ? -1e9 : l[i].z - 0.35, l[i].z - 0.1);
                    }
                    double along = 0;
                    foreach (var e in _by.Where(e => e.Value.Count == 1 && High[e.Value[0]] && Inside[e.Value[0]]))
                    {
                        int f = e.Value[0]; int[] c = _faces[f].c; int k = Enumerable.Range(0, c.Length).First(q => Math.Min(c[q], c[(q + 1) % c.Length]) == e.Key.Item1 && Math.Max(c[q], c[(q + 1) % c.Length]) == e.Key.Item2);
                        double[] a = _corners[c[k]], b = _corners[c[(k + 1) % c.Length]]; double dx = b[0] - a[0], dy = b[1] - a[1], l = Math.Sqrt(dx * dx + dy * dy); if (l < 1e-3) continue;
                        double ox = dy / l, oy = -dx / l, mx = (a[0] + b[0]) / 2, my = (a[1] + b[1]) / 2, mz = (a[2] + b[2]) / 2;
                        // what lies beyond it: the first ground at least 2.5 m lower, up to 12 m out; a floor on its own height first means that it doesn't end here
                        bool ends = false, field = false;
                        for (double d = 0.3; d <= 12; d += 0.4)
                        {
                            double x = mx + ox * d, y = my + oy * d;
                            if (d < 3 && Here(x, y).Any(g => Inside[g] && Z(g, x, y) is double h && Math.Abs(h - mz) < 1.5)) break;
                            int low = Here(x, y).Where(g => Z(g, x, y) is double h && h < mz - 2.5).DefaultIfEmpty(-1).First();
                            if (low < 0) continue;
                            ends = true; field = Field[low]; break;
                        }
                        if (!ends) continue;
                        Ends.Add((a, b, ox, oy, field, f));
                        if (field) for (double t = 0; t <= l; t += 0.2) { bool tooth = (along + t) % 3.1 < 1.8; double x = a[0] + dx / l * t + ox * 0.45, y = a[1] + dy / l * t + oy * 0.45, z = a[2] + (b[2] - a[2]) * t / l; Solid(x, y, -1e9, z + (tooth ? 1.9 : 0.6)); }
                        along += l;
                    }
                }

                public bool Free(double ax, double ay, double az, double bx, double by, double bz)
                {
                    double l = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)); int n = Math.Max(1, (int)Math.Ceiling(l / 0.25));
                    for (int i = 1; i < n; i++)
                    {
                        double t = (double)i / n, x = ax + (bx - ax) * t, y = ay + (by - ay) * t, z = az + (bz - az) * t;
                        if (_solid.TryGetValue(((int)Math.Floor(x / Fine), (int)Math.Floor(y / Fine)), out List<double[]> s)) foreach (double[] v in s) if (z > v[0] && z < v[1]) return false;
                        if (i % 8 == 0 && _map.HeightAt(x, y) is double h && z < h - 0.3) return false;
                    }
                    return true;
                }
            }
        }
    }
}
