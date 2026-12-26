using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit my-siege-orders (ontology/contracts/battle-my-sieges.md): a siege's signs, and the orders made of them: storm by a side, hold one, take one back, wait for a way in, go where one is lost. The orders are
        /// played through second by second at a castle made here, whose walls, ladders, gates and men are in the hands of the check. Written from the entries and the contract alone; each check begins with the id of the
        /// entry it tests, or with "contract". What an order's steps are called is its own business: looked at is only what the men are told to do, and when.
        /// </summary>
        private static void BattleSiegeOrdersUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleSiegeOrdersBench();
                foreach (Action part in new Action[]
                {
                    bench.Lost, bench.Signs, bench.NotKnown, bench.InTheField, bench.GateIsASide, bench.LostSide, bench.InWrittenOrders, bench.InTell, bench.FiveOrders, bench.InsteadOfTheGames, bench.Refused,
                    bench.StormABreach, bench.StormWithFew, bench.StormWithATower, bench.StormByALadder, bench.StormAShutGate, bench.StormNoWay, bench.StormShutsAgain, bench.StormAnEmptyPlace, bench.StormNoCount, bench.StormOpenFirst, bench.StormGate, bench.OpenBesideTheirWay, bench.ShutWhileTheyFight, bench.Dropped, bench.DroppedElsewhere, bench.WhatIsWon, bench.StormThen,
                    bench.HoldAQuietSide, bench.HoldSteppedUp, bench.HoldBack, bench.HoldABreach, bench.HoldNoPlaceBehind, bench.TakeBack, bench.TakeBackNobody, bench.TheyLeaveAndComeBack, bench.ReserveNoPlaceBehind, bench.StormersIn, bench.ClearWithSomeOutside, bench.ReserveForOneSide, bench.Waits, bench.WaitsForMen, bench.WaitsInVain,
                    bench.Reserve, bench.ReserveTwoSides, bench.LongSieges
                })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleSiegeOrdersBench
        {
            private const string StormBy = "storm by a side", HoldA = "hold a side", TakeA = "take a side back", WaitFor = "wait for a way in", GoWhere = "go where a side is lost";
            private static bool Same(string a, string b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
            private static string N(double d) => d.ToString("0.#", CultureInfo.InvariantCulture);
            private static string Text(IEnumerable<string> l) => l == null ? "null" : l.Any() ? string.Join(" / ", l) : "nothing";

            // ---------- the castle ----------

            /// <summary>A side with nothing on it: a whole wall, held by whom I say.</summary>
            private static BattleCastleSide Side(string name, int defenders = 0, int stormers = 0) => new BattleCastleSide { Name = name, Place = "the " + name + " wall", Behind = "behind the " + name + " wall", Width = 12, Defenders = defenders, Stormers = stormers };

            private sealed class Castle
            {
                public readonly BattleCastleSide Left = Side("left"), Middle = Side("middle"), Right = Side("right");
                public readonly Dictionary<string, bool> Works = new Dictionary<string, bool>();
                public readonly Dictionary<string, double[]> Where = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase)
                {
                    ["the left wall"] = new[] { 100.0, -80 }, ["behind the left wall"] = new[] { 130.0, -80 }, ["the middle wall"] = new[] { 100.0, 0 }, ["behind the middle wall"] = new[] { 130.0, 0 }, ["the right wall"] = new[] { 100.0, 80 }, ["behind the right wall"] = new[] { 130.0, 80 }, ["the yard"] = new[] { 170.0, 0 },
                    ["tower 1"] = new[] { 40.0, -80 }, ["ram"] = new[] { 40.0, 0 }, ["ladder 1"] = new[] { 95.0, -80 }, ["outer gate"] = new[] { 98.0, 0 }, ["inner gate"] = new[] { 104.0, 0 }
                };
                public List<BattleCastleSide> Sides => new List<BattleCastleSide> { Left, Middle, Right };
                public BattleCastleSide By(string name) => Sides.First(s => s.Name == name);
                public BattleGround Ground()
                {
                    var g = new BattleGround { Siege = true, Ax = 1, Things = new List<BattleThing>() };
                    foreach (KeyValuePair<string, double[]> w in Where) g.Things.Add(new BattleThing { Name = w.Key, Kind = w.Key.Contains("gate") ? "gate" : w.Key.Contains("ladder") ? "ladder" : w.Key == "ram" ? "ram" : w.Key.Contains("tower") ? "tower" : w.Key.EndsWith("wall") && w.Key.StartsWith("the") ? "wall" : "place", X = w.Value[0], Y = -w.Value[1], Width = 12 });
                    return g;
                }
            }

            private static BattleFormation Men(string name, double ahead, double beside, int men, string where) => new BattleFormation
            {
                Name = name, Kind = name.Contains("archers") ? "archers" : "infantry", Shape = "line", Men = men, Had = men, Fallen = 0, Fled = 0, Running = 0, Morale = 60, At = new[] { ahead, beside }, Map = new[] { ahead, -beside }, Facing = new[] { 1.0, 0 }, Heading = new[] { 1.0, 0 },
                Width = 20, Depth = 6, Speed = 0, Contact = new List<string>(), Where = where
            };

            // ---------- an order played through ----------

            /// <summary>One formation, the First, under one written order, looked at twice a second. It walks 2 m a second to where it is told, and does there what can be done.</summary>
            private sealed class Siege
            {
                public readonly Castle C;
                public readonly BattleFormation Me;
                public readonly List<(double T, BattleOrder O)> Gives = new List<(double, BattleOrder)>();
                public readonly List<string> Calls = new List<string>();
                public string Ended, Refused;
                public double EndedAt = -1, T;
                private readonly BattleRunner _run;
                private BattleOrder _doing;
                public readonly Dictionary<string, double> Reached = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);   // when they first stood at a place
                private bool _over;                     // the game has dropped what they were told to do last
                private string _sentTo;                 // the last place they were sent to, by its name
                public int All = 100;                   // how many of the hundred get to stand there: the place may be small
                /// <summary>How many of them stand at the place they were sent to.</summary>
                public int Here => _sentTo != null && IsAt(_sentTo) ? Math.Min(All, Me.Men) : 0;
                private readonly BattleGround _ground;
                public bool CanWalk = true;
                public Func<double, bool> Drops;        // moments at which the game drops what they were told to do, though it isn't done

                public Siege(Castle c, string order, string side, double[] from, string where, string at = null, params (string, double)[] settings)
                {
                    C = c;
                    Me = Men("First", from[0], from[1], 100, where);
                    _ground = c.Ground();
                    var o = new BattleOrder { Formation = "First", Do = "rules", Rules = order, Side = side, At = at == null ? null : new BattleSpot { Name = at }, Settings = settings.Length == 0 ? null : settings.ToDictionary(x => x.Item1, x => x.Item2) };
                    BattleWritten w = BattleSiegeOrders.Ours(order);
                    if (w == null) { Refused = "there is no such order"; return; }
                    _run = BattleRunner.Start(w, o, Now(), out Refused, _ground);
                }

                public BattleMoment Now() => new BattleMoment { T = 100 + T, Own = new List<BattleFormation> { Me }, Theirs = new List<BattleFormation> { Men("their infantry", 500, 300, 200, Me.Where == "inside" ? "outside" : "inside") }, Sides = C.Sides, Works = new Dictionary<string, bool>(C.Works) };

                /// <summary>Where the order now sends them, in metres; null when it sends them nowhere.</summary>
                private double[] Goal()
                {
                    if (_doing == null) return null;
                    if (_doing.At?.Point != null) return _doing.At.Point;
                    string name = _doing.At?.Name ?? _doing.Thing;
                    return name != null && C.Where.TryGetValue(name, out double[] p) ? p : null;
                }

                public bool IsAt(string place) => C.Where.TryGetValue(place, out double[] p) && Math.Abs(Me.At[0] - p[0]) + Math.Abs(Me.At[1] - p[1]) < 2;

                public Siege Play(double seconds, Action<Siege> script = null)
                {
                    for (double end = T + seconds; T < end && Ended == null && _run != null; T += 0.5)
                    {
                        script?.Invoke(this);
                        double[] goal = Goal();
                        bool there = goal != null && Math.Abs(Me.At[0] - goal[0]) + Math.Abs(Me.At[1] - goal[1]) < 1;
                        if (goal != null && !there && CanWalk)
                        {
                            double dx = goal[0] - Me.At[0], dy = goal[1] - Me.At[1], l = Math.Sqrt(dx * dx + dy * dy), go = Math.Min(1, l);
                            Me.At = new[] { Me.At[0] + dx / l * go, Me.At[1] + dy / l * go };
                            Me.Speed = 2;
                        }
                        else Me.Speed = 0;
                        if (Me.At[0] >= 99) Me.Where = "inside"; else Me.Where = "outside";
                        Me.There = Here;
                        foreach (string place in C.Where.Keys) if (!Reached.ContainsKey(place) && IsAt(place)) Reached[place] = T;
                        // a march ends with arriving; at a gate or a machine they are done when it has fallen or works no longer
                        bool done = _doing != null && (Same(_doing.Do, "strike") || Same(_doing.Do, "work")) ? _doing.Thing != null && C.Works.TryGetValue(_doing.Thing, out bool still) && !still : there;
                        if (Drops != null && Drops(T)) { _over = true; _doing = null; }
                        done |= _over;   // over is over, at every look until there is a new one
                        BattleRun r = _run.Look(Now(), done);
                        if (r.Calls != null) Calls.AddRange(r.Calls);
                        if (r.Give != null) { Gives.Add((T, r.Give)); _doing = r.Give; _over = false; if (r.Give.At != null) _sentTo = r.Give.At.Name; }
                        if (r.Ended != null) { Ended = r.Ended; EndedAt = T; }
                    }
                    return this;
                }

                public string Orders => Gives.Count == 0 ? "no order" : string.Join("; ", Gives.Take(9).Select(g => N(g.T) + " s " + Words(g.O))) + (Gives.Count > 9 ? " and " + (Gives.Count - 9) + " more" : "") + (Ended != null ? "; ended at " + N(EndedAt) + " s: " + Ended : "") + (Refused != null ? "; refused: " + Refused : "");
                public (double T, BattleOrder O) Last => Gives.LastOrDefault();
                /// <summary>The first order from then on that is so; its time, or -1.</summary>
                public double When(Func<BattleOrder, bool> so, double from = 0) => Gives.Where(g => g.T >= from && so(g.O)).Select(g => g.T).DefaultIfEmpty(-1).First();
            }

            private static string Words(BattleOrder o) => o == null ? "nothing" : o.Do + (o.At != null ? " " + (o.At.Name ?? (o.At.Point == null ? "?" : N(o.At.Point[0]) + "/" + N(o.At.Point[1]))) : "") + (o.Thing != null ? " " + o.Thing : "") + (o.Target != null ? " " + o.Target : "") + (o.Fit ? ", as wide as the place" : "") + (o.Help ? ", helping" : "");
            private static bool To(BattleOrder o, string place) => o != null && Same(o.At?.Name, place);
            /// <summary>They are sent up or in: to the place itself, or at the enemy.</summary>
            private static bool In(BattleOrder o, string place) => To(o, place) || o != null && (Same(o.Do, "charge") || Same(o.Do, "advance"));

            /// <summary>What holds for each of these orders, whatever happens: nothing that needs the game's AI, no order given over and over.</summary>
            private static void Sound(Siege s, string what, int most = 12)
            {
                string[] ai = { "storm", "hold side", "take back", "rules" };
                Check(!s.Gives.Any(g => ai.Contains(g.O.Do)), "battle-my-sieges.own-steps: " + what + ": only the game's ordinary orders are given, none of its ready ways, which need its AI (" + s.Orders + ")");
                Check(s.Gives.Count <= most, "battle-my-sieges.own-steps: " + what + ": an order stands until there is another, it isn't given over and over (" + s.Gives.Count + " orders: " + s.Orders + ")");
            }

            // ---------- the signs ----------

            public void Lost()
            {
                Check(BattleCastleSide.Held == 15, "battle-my-sieges.counted-at-a-side: 15 men hold a place, as the game counts (" + BattleCastleSide.Held + ")");
                foreach (var (open, stormers, defenders, lost) in new[] { (true, 15, 14, true), (true, 14, 0, false), (true, 15, 15, false), (true, 200, 0, true), (true, 200, 15, false), (false, 200, 0, false), (true, 0, 0, false), (true, 15, -1, true) })
                {
                    if (defenders < 0) continue;   // no count: the contract leaves it open
                    BattleCastleSide s = Side("left", defenders, stormers);
                    s.Open = open;
                    Check(s.Lost == lost, "battle-my-sieges.lost-side: " + (open ? "open" : "shut") + ", " + stormers + " stormers and " + defenders + " defenders at its place: " + (lost ? "lost" : "not lost"));
                }
            }

            private static object Ask(string fn, BattleMoment m, params object[] a) { bool known = BattleSiegeSides.Call(fn, a, m, out object v); if (!known) throw new InvalidOperationException(fn + " isn't known"); return v; }
            private static object Name(string name, BattleMoment m, BattleOrder o = null, BattleFormation me = null) { bool known = BattleSiegeSides.Get(name, m, o, me, out object v); if (!known) throw new InvalidOperationException(name + " isn't known"); return v; }
            private static bool Is(object v, object want) => want == null ? v == null : want is double d ? v != null && !(v is bool) && !(v is string) && Math.Abs(Convert.ToDouble(v, CultureInfo.InvariantCulture) - d) < 0.001 : want is string s ? v != null && Same(Show(v), s) : want.Equals(v);   // a place is something for "at", whatever holds it
            private static string Show(object v) => v == null ? "none" : Convert.ToString(v, CultureInfo.InvariantCulture);

            private static BattleMoment Storm(Action<Castle> change = null, Action<BattleMoment> more = null)
            {
                var c = new Castle();
                c.Left.Breach = c.Left.Open = true; c.Left.Threatened = true; c.Left.Defenders = 8; c.Left.Stormers = 40;
                c.Middle.HasGate = true; c.Middle.Gate = "outer gate"; c.Middle.Machine = "ram"; c.Middle.Threatened = true; c.Middle.Defenders = 60; c.Middle.Stormers = 3; c.Middle.Arrived = false;
                c.Right.Ladder = "ladder 1"; c.Right.Foot = new[] { 90.0, 80 }; c.Right.Threatened = true; c.Right.Defenders = 20;
                c.Works["ram"] = true; c.Works["outer gate"] = true; c.Works["catapult 1"] = false;
                change?.Invoke(c);
                var m = new BattleMoment { T = 100, Own = new List<BattleFormation> { Men("First", 50, 0, 100, "outside"), Men("archers", 105, 0, 80, "inside") }, Theirs = new List<BattleFormation> { Men("their infantry", 110, 0, 200, "inside") }, Sides = c.Sides, Works = c.Works };
                more?.Invoke(m);
                return m;
            }

            public void Signs()
            {
                BattleMoment m = Storm();
                foreach (var (fn, a, want) in new (string, object, object)[]
                {
                    ("open", "left", true), ("open", "middle", false), ("breach", "left", true), ("breach", "right", false), ("threatened", "middle", true), ("lost", "left", true), ("lost", "middle", false), ("wall", "left", "the left wall"), ("behind", "right", "behind the right wall"),
                    ("gate", "middle", "outer gate"), ("gate", "left", null), ("machine", "middle", "ram"), ("machine", "left", null), ("ladder", "right", "ladder 1"), ("ladder", "left", null), ("arrived", "middle", false), ("defenders_at", "left", 8.0), ("stormers_at", "left", 40.0), ("defenders_at", "middle", 60.0),
                    ("inside", "archers", true), ("inside", "First", false), ("inside", "their infantry", true), ("works", "ram", true), ("works", "catapult 1", false), ("open", " LEFT ", true), ("room", "left", 12.0), ("fit", "left", "fit")
                })
                {
                    object v = Ask(fn, m, a);
                    Check(Is(v, want), "contract, a siege's signs: " + fn + "(" + a + ") is " + Show(want) + " (" + Show(v) + ")");
                }
                object foot = Ask("foot", m, "right");
                Check(foot != null && Ask("foot", m, "left") == null, "contract, a siege's signs: foot(right) is a place, foot(left), a side without a ladder, is none (" + Show(foot) + ")");
                m = Storm(c => c.Middle.Arrived = true);
                Check(Is(Ask("arrived", m, "middle"), true), "contract, a siege's signs: the ram stands at the gate: arrived(middle)");
                foreach (string fn in new[] { "open", "breach", "threatened", "lost", "wall", "behind", "foot", "gate", "machine", "ladder", "arrived", "defenders_at", "stormers_at", "stormers_in", "room", "fit", "inside", "works" })
                    Check(BattleSiegeSides.Functions.TryGetValue(fn, out int n) && n == 1, "contract, a siege's signs: " + fn + " is known, with one value");
                Check(BattleSiegeSides.Functions.Count == 18 && !BattleSiegeSides.Call("wombat", new object[] { "left" }, m, out _) && !BattleSiegeSides.Get("wombat", m, null, null, out _), "contract, a siege's signs: these eighteen, and nothing else is taken for one (" + BattleSiegeSides.Functions.Count + ")");
            }

            public void NotKnown()
            {
                BattleMoment m = Storm(null, x => x.Sides.RemoveAll(s => s.Name == "right"));
                foreach (string side in new[] { "right", "wombat", "", "north" })
                {
                    foreach (string fn in new[] { "open", "breach", "threatened", "lost", "arrived" }) { object v = Ask(fn, m, side); Check(Is(v, false), "contract, not known: " + fn + "(" + side + ") for a side this castle lacks is false, never none (" + Show(v) + ")"); }
                    foreach (string fn in new[] { "defenders_at", "stormers_at", "stormers_in", "wall", "behind", "foot", "room", "fit", "gate", "machine", "ladder" }) { object v = Ask(fn, m, side); Check(v == null, "contract, not known: " + fn + "(" + side + ") for a side this castle lacks is none (" + Show(v) + ")"); }
                }
                foreach (object odd in new object[] { null, 5.0, true })
                    Check(Is(Ask("open", m, odd), false) && Ask("wall", m, odd) == null && Ask("inside", m, odd) == null && Ask("works", m, odd) == null, "contract, not known: a value that is no name (" + Show(odd) + ") throws nothing");
                Check(Ask("inside", m, "reserves") == null, "contract, not known: inside of a formation that is gone is none");
                Check(Ask("works", m, "trebuchet 9") == null, "contract, not known: works of a thing this castle doesn't know is none, not false");
                m = Storm(null, x => { x.Own[0].Men = 0; });
                Check(Ask("inside", m, "First") == null, "contract, not known: inside of a formation without men is none");
                m = Storm(c => { c.Left.Width = null; });
                Check(Ask("room", m, "left") == null && Ask("fit", m, "left") == null, "contract, not known: a place whose width nobody knows has none, and nobody is told to fit it");
                m = Storm(c => { c.Left.Behind = null; });
                Check(Ask("behind", m, "left") == null, "contract, not known: a wall with no place of its own behind it has none");
            }

            public void InTheField()
            {
                BattleMoment m = Storm(null, x => { x.Sides = null; x.Works = null; foreach (BattleFormation f in x.Own.Concat(x.Theirs)) f.Where = null; });   // inside and outside there are only in a siege
                foreach (string fn in BattleSiegeSides.Functions.Keys.ToList())
                {
                    object v = Ask(fn, m, fn == "inside" ? "First" : fn == "works" ? "ram" : "left");
                    bool yesNo = new[] { "open", "breach", "threatened", "lost", "arrived" }.Contains(fn);
                    Check(yesNo ? Is(v, false) : v == null, "contract, not known: in a field battle " + fn + " is " + (yesNo ? "false" : "none") + " (" + Show(v) + ")");
                }
                Check(Name("lost_side", m) == null && BattleSiegeSides.By(m, "left") == null, "contract, not known: nor is a side lost there");
                m = new BattleMoment();
                Check(Name("lost_side", m) == null && Is(Ask("open", m, "left"), false) && Ask("inside", m, "First") == null, "contract, not known: a moment of which nothing is known throws nothing");
            }

            /// <summary>The gate can be on any side.</summary>
            public void GateIsASide()
            {
                foreach (string at in new[] { "left", "middle", "right" })
                {
                    BattleMoment m = Storm(c => { foreach (BattleCastleSide s in c.Sides) { s.HasGate = s.Name == at; s.Defenders = s.Name == at ? 77 : 1; } });
                    BattleCastleSide g = BattleSiegeSides.By(m, "gate");
                    Check(g != null && g.Name == at && Is(Ask("defenders_at", m, "gate"), 77.0) && Same(Name("gate", m) as string, "gate") | Same(Name("gate", m) as string, at), "contract, the sides: \"gate\" is the side the outer gate is on, here the " + at + " one (" + g?.Name + ")");
                }
                BattleMoment none = Storm(c => { foreach (BattleCastleSide s in c.Sides) s.HasGate = false; });
                Check(BattleSiegeSides.By(none, "gate") == null && Is(Ask("open", none, "gate"), false), "contract, the sides: a castle without a gate has no such side");
                foreach (string w in new[] { "left", "middle", "right", "gate", "lost_side" }) Check(BattleSiegeSides.Words.Contains(w), "contract, the sides: the word " + w + " can be used in an expression");
                Check(BattleSiegeSides.OrderWords.Contains("side") && BattleSiegeSides.OrderWords.Contains("there") && !BattleSiegeSides.Words.Contains("side"), "contract, the sides: side and there are words of written orders only");
                BattleMoment m2 = Storm(c => { c.Middle.HasGate = false; c.Right.HasGate = true; });
                m2.Own[0].There = 17;
                Check(Is(Name("side", m2, new BattleOrder { Side = "gate" }, m2.Own[0]), "right") && Is(Name("there", m2, new BattleOrder { Side = "gate" }, m2.Own[0]), 17.0), "contract, a siege's signs: side is the order's, with the gate turned into its side, and there how many of them stand where they were sent");
                m2.Own[0].There = null;
                Check(Name("there", m2, new BattleOrder(), m2.Own[0]) == null, "contract, not known: there is none when nobody knows");
            }

            public void LostSide()
            {
                Check(Is(Name("lost_side", Storm()), "left"), "contract, a siege's signs: lost_side is the side that is lost");
                Check(Name("lost_side", Storm(c => c.Left.Defenders = 50)) == null, "contract, a siege's signs: none while none is");
                BattleMoment two = Storm(c => { foreach (BattleCastleSide s in new[] { c.Middle, c.Right }) { s.Open = true; s.Stormers = 30; s.Defenders = 0; } c.Left.Defenders = 50; });
                Check(Is(Name("lost_side", two), "middle"), "contract, a siege's signs: of two the first by left, middle, right (" + Show(Name("lost_side", two)) + ")");
                two.Sides.Reverse();
                Check(Is(Name("lost_side", two), "middle"), "contract, a siege's signs: whatever order the list has (" + Show(Name("lost_side", two)) + ")");
            }

            private static BattleWritten Read(string json, out List<string> faults) => BattleWritten.Read(json.Replace('\'', '"'), out faults);

            public void InWrittenOrders()
            {
                BattleWritten w = Read("{'name': 'my own way', 'needs': ['side'], 'start': 'wait', 'steps': {'wait': {'order': {'do': 'stop'}, 'rules': [{'if': 'open(side) and defenders_at(side) < 30 and not lost(left)', 'go_on': 'up'}]}, 'up': {'order': {'do': 'go', 'at': '=wall(side)', 'width': 'fit'}, 'rules': [{'if': 'inside(infantry) or lost_side == side', 'end': true}]}}}", out List<string> faults);
                Check(w != null && (faults == null || faults.Count == 0), "battle-my-sieges.signs: a written order can go by a siege's signs, and may need a side (" + Text(faults) + ")");
                w = Read("{'name': 'odd', 'start': 'a', 'steps': {'a': {'order': {'do': 'stop'}, 'rules': [{'if': 'open(left, right)', 'end': true}]}}}", out faults);
                Check(w == null && faults.Count > 0, "contract, a siege's signs: with the wrong number of values it is a fault (" + Text(faults) + ")");
                // the same order, played: it goes by the order's own side
                foreach (string side in new[] { "left", "right", "gate" })
                {
                    var c = new Castle();
                    c.Middle.HasGate = true;
                    string real = side == "gate" ? "middle" : side;
                    w = Read("{'name': 'my own way', 'needs': ['side'], 'start': 'wait', 'steps': {'wait': {'order': {'do': 'stop'}, 'rules': [{'if': 'open(side)', 'go_on': 'up'}]}, 'up': {'order': {'do': 'go', 'at': '=wall(side)'}, 'rules': [{'if': 'not open(side)', 'end': 'it is {side}'}]}}}", out faults);
                    var o = new BattleOrder { Formation = "First", Do = "rules", Rules = "my own way", Side = side };
                    BattleMoment M(double t) => new BattleMoment { T = t, Own = new List<BattleFormation> { Men("First", 50, 0, 100, "outside") }, Theirs = new List<BattleFormation>(), Sides = c.Sides, Works = c.Works };
                    BattleRunner r = BattleRunner.Start(w, o, M(0), out string refused, c.Ground());
                    r?.Look(M(0), false);
                    c.By(real).Open = true;
                    BattleRun run = r?.Look(M(1), false);
                    c.By(real).Open = false;
                    BattleRun end = r?.Look(M(2), false);
                    Check(refused == null && To(run?.Give, "the " + real + " wall") && end?.Ended != null && end.Ended.Contains(real), "contract, a siege's signs: \"side\" in it is the order's side" + (side == "gate" ? ", \"gate\" already turned into the one it is on" : "") + " (" + side + ": " + Words(run?.Give) + "; " + end?.Ended + "; " + refused + ")");
                }
            }

            public void InTell()
            {
                foreach (var (when, may) in new[] { ("lost(left)", true), ("lost('left')", true), ("lost(right)", false), ("open(gate)", false), ("stormers_at(left) > 30", true), ("defenders_at(right) < 5", false), ("lost_side == left", true), ("works('ram')", true), ("not works('catapult 1')", true), ("works('trebuchet 9')", false), ("inside('archers')", true), ("inside('First')", false) })
                {
                    BattleTell t = BattleWatch.Read(new JObject { ["when"] = when, ["say"] = "now" }, out string fault);
                    if (t == null) { Check(false, "battle-my-sieges.signs: I can be told when " + when + " (" + fault + ")"); continue; }
                    var w = new BattleWatch();
                    w.Add(t, 90);
                    int told = (w.Look(Storm()) ?? new List<string>()).Count;
                    Check(told == (may ? 1 : 0), "battle-my-sieges.signs: I am told when " + when + ", which here is " + (may ? "so" : "not so") + " (" + told + ")");
                }
                foreach (string only in new[] { "open(side)", "there > 5" })
                {
                    BattleTell own = BattleWatch.Read(new JObject { ["when"] = only, ["say"] = "now" }, out string why);
                    Check(own == null && !string.IsNullOrWhiteSpace(why), "contract, a siege's signs: \"side\" and \"there\" are only words of written orders, not of what I want to be told: " + only + " (" + why + ")");
                }
            }

            // ---------- the five orders ----------

            public void FiveOrders()
            {
                string[] five = { StormBy, HoldA, TakeA, WaitFor, GoWhere };
                Check(BattleSiegeOrders.Names != null && BattleSiegeOrders.Names.OrderBy(x => x).SequenceEqual(five.OrderBy(x => x)), "contract, the orders: these five (" + Text(BattleSiegeOrders.Names) + ")");
                foreach (string n in five) Check(BattleSiegeOrders.Ours(n) != null && BattleWritten.Ours(n) != null && !string.IsNullOrWhiteSpace(BattleSiegeOrders.Ours(n).Does), "contract, the orders: \"" + n + "\" is found among mine, and says what it does (" + BattleSiegeOrders.Ours(n)?.Does + ")");
                Check(BattleSiegeOrders.Ours("hold a place") == null && BattleSiegeOrders.Ours(null) == null && BattleWritten.Ours("hold a place") != null, "contract, the orders: those of the field are none of them, and still there");
                void Setting(string order, string name, double value) { BattleSetting s = null; BattleSiegeOrders.Ours(order)?.Settings?.TryGetValue(name, out s); Check(s != null && s.Value == value, "contract, the orders: " + order + " has " + name + ", " + N(value) + " unless said otherwise (" + (s == null ? "none" : N(s.Value)) + ")"); }
                Setting(StormBy, "few", 5); Setting(HoldA, "quiet", 30); Setting(TakeA, "gather", 20); Setting(WaitFor, "up", 0); Setting(GoWhere, "gather", 20); Setting(GoWhere, "quiet", 30);
            }

            public void InsteadOfTheGames()
            {
                foreach (var (its, mine) in new[] { ("storm", StormBy), ("hold side", HoldA), ("take back", TakeA) })
                {
                    var o = new BattleOrder { Formation = "First", Do = its, Side = "left", Width = 14, Shape = "shield wall", Face = new BattleFacing { Word = "enemy" }, Shoot = false, Why = "because", Then = new BattleOrder { Do = "work", Thing = "outer gate" } };
                    string said = o.Said;
                    BattleOrder i = BattleSiegeOrders.Instead(o);
                    Check(i != null && i.Do == "rules" && i.Rules == mine && i.Side == "left" && i.Formation == "First", "battle-my-sieges.own-steps: \"" + its + "\" is carried out as \"" + mine + "\" (" + i?.Do + " " + i?.Rules + " " + i?.Side + ")");
                    Check(i != null && i.Width == 14 && i.Shape == "shield wall" && i.Face?.Word == "enemy" && i.Shoot == false && i.Why == "because" && i.Then?.Do == "work" && i.Then.Thing == "outer gate", "contract, the orders: with everything else as it was, and what comes then (" + its + ")");
                    Check(i?.Said == said && o.Do == its, "contract, the orders: and it is still called what I said (" + i?.Said + ", " + said + ")");
                }
                foreach (string other in new[] { "go", "charge", "stop", "work", "leave", "strike", "shoot from", "rules", "follow", "retreat" }) Check(BattleSiegeOrders.Instead(new BattleOrder { Formation = "First", Do = other, Side = "left" }) == null, "contract, the orders: \"" + other + "\" stays as it is");
            }

            public void Refused()
            {
                BattleMoment here = Storm(null, x => x.Sides.RemoveAll(z => z.Name == "right")), field = Storm(null, x => { x.Sides = null; x.Works = null; });
                BattleOrder Of(string order, string side) => new BattleOrder { Formation = "First", Do = "rules", Rules = order, Side = side, At = order == WaitFor || order == GoWhere ? new BattleSpot { Name = "the yard" } : null };
                foreach (string order in new[] { StormBy, HoldA, TakeA, WaitFor, GoWhere })
                {
                    string side = order == GoWhere ? null : "left";
                    Check(BattleSiegeOrders.No(Of(order, side), here) == null, "contract, the orders: nothing stands against " + order + " at a side this castle has (" + BattleSiegeOrders.No(Of(order, side), here) + ")");
                    Check(!string.IsNullOrWhiteSpace(BattleSiegeOrders.No(Of(order, side), field)), "contract, the orders: in a field battle " + order + " is refused (" + BattleSiegeOrders.No(Of(order, side), field) + ")");
                    if (order == GoWhere) continue;
                    string no = BattleSiegeOrders.No(Of(order, "right"), here);
                    Check(no != null && no.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0, "contract, the orders: " + order + " at a side this castle lacks is refused, and it says which (" + no + ")");
                }
                foreach (string order in new[] { StormBy, HoldA, TakeA, WaitFor, GoWhere })
                    foreach (bool storms in new[] { true, false })
                    {
                        string why = BattleSiegeOrders.No(Of(order, order == GoWhere ? null : "left"), here, storms);
                        bool may = storms == (order == StormBy || order == WaitFor);
                        Check(string.IsNullOrWhiteSpace(why) == may, "contract, the orders: " + order + (may ? " is" : " is no order") + " for those who " + (storms ? "storm" : "hold the castle") + " (" + why + ")");
                    }
                Check(BattleSiegeOrders.No(new BattleOrder { Formation = "First", Do = "go" }, field, true) == null && BattleSiegeOrders.No(Of("hold a place", null), field) == null, "contract, the orders: other orders are none of its business");
                foreach (string order in new[] { StormBy, HoldA, TakeA, WaitFor })
                {
                    var c = new Castle();
                    c.Left.Open = true;
                    var s = new Siege(c, order, null, new[] { 50.0, 0 }, "outside", order == WaitFor ? "the yard" : null);
                    Check(!string.IsNullOrWhiteSpace(s.Refused), "contract, the orders: " + order + " without a side is refused (" + s.Refused + ")");
                }
                foreach (string order in new[] { WaitFor, GoWhere })
                {
                    var s = new Siege(new Castle(), order, order == WaitFor ? "left" : null, new[] { 50.0, 0 }, "outside");
                    Check(!string.IsNullOrWhiteSpace(s.Refused), "contract, the orders: " + order + " without a place to wait at is refused (" + s.Refused + ")");
                }
            }

            // ---------- storming ----------

            private static readonly double[] Outside = { 40, -40 }, Yard = { 170, 0 };

            /// <summary>The First count as stormers where they stand.</summary>
            private static Action<Siege> Counted(BattleCastleSide side) => x => side.Stormers = x.IsAt(side.Place) ? x.Here : 0;

            public void StormABreach()
            {
                var c = new Castle();
                c.Left.Breach = c.Left.Open = c.Left.Threatened = true; c.Left.Defenders = 60;
                Siege s = new Siege(c, StormBy, "left", Outside, "outside").Play(20, Counted(c.Left));
                Check(s.Gives.Count == 1 && s.Gives[0].T <= 0.5 && To(s.Gives[0].O, "the left wall"), "battle-my-sieges.storm-in: the wall is breached: they go in at once, together, and nobody runs ahead on a charge (" + s.Orders + ")");
                s.Play(70, Counted(c.Left));
                Check(s.Gives.Any(g => Same(g.O.Do, "charge")) && s.Ended == null, "battle-my-sieges.storm-in: they are there, and sixty hold the place: they fight, and it isn't won (" + s.Orders + ")");
                c.Left.Defenders = 6;
                s.Play(20, Counted(c.Left));
                Check(s.Ended == null, "battle-my-sieges.cleared: six of them left: still not (" + s.Orders + ")");
                double t = s.T;
                c.Left.Defenders = 5;
                s.Play(20, Counted(c.Left));
                Check(s.Ended != null && s.EndedAt >= t + 4 && s.EndedAt <= t + 11 && !BattleSiegeOrders.NoWay(s.Ended), "battle-my-sieges.storm-won: five or fewer count as nobody: when it has been so for three seconds while they charge and five more it is won (" + s.Orders + ")");
                Check(To(s.Last.O, "the left wall") && !s.Gives.Any(g => g.O.At?.Name != null && !To(g.O, "the left wall")) && s.IsAt("the left wall"), "battle-my-sieges.storm-won: their last order is to stay at that place; they don't go on into the castle (" + s.Orders + ")");
                Sound(s, "storming a breach");
                c.Left.Defenders = 25;
                s = new Siege(c, StormBy, "left", Outside, "outside", null, ("few", 30)).Play(90, Counted(c.Left));
                Check(s.Ended != null, "contract, the orders: few counts when it is set: 25 are nobody when few is 30 (" + s.Orders + ")");
                // for a moment nobody of theirs is counted there
                c.Left.Defenders = 60;
                s = new Siege(c, StormBy, "left", Outside, "outside").Play(60, Counted(c.Left));
                for (int i = 0; i < 6; i++) { c.Left.Defenders = 0; s.Play(4, Counted(c.Left)); c.Left.Defenders = 60; s.Play(2, Counted(c.Left)); }
                Check(s.Ended == null, "battle-my-sieges.storm-won: empty for four seconds, and full again, six times over: it isn't won (" + s.Orders + ")");
                Sound(s, "a place that empties and fills", 26);
            }

            /// <summary>Some of them have to stand there, or it isn't theirs.</summary>
            public void StormWithFew()
            {
                foreach (var (men, there, won) in new[] { (100, 4, false), (100, 5, true), (3, 3, true), (3, 2, false) })
                {
                    var c = new Castle();
                    c.Left.Breach = c.Left.Open = true;
                    var s = new Siege(c, StormBy, "left", Outside, "outside") { All = there };
                    s.Me.Men = men;
                    s.Play(120, Counted(c.Left));
                    Check(s.Ended != null == won, "battle-my-sieges.storm-won: nobody of theirs there, and " + there + " of " + men + " of mine: " + (won ? "won" : "not won") + " (" + s.Orders + ")");
                }
                // it needn't be open any more
                var shut = new Castle();
                shut.Left.Ladder = "ladder 1"; shut.Left.Foot = new[] { 88.0, -80 }; shut.Left.Open = true;
                Siege up = new Siege(shut, StormBy, "left", Outside, "outside").Play(120, x => { Counted(shut.Left)(x); if (x.IsAt("the left wall")) { shut.Left.Open = false; shut.Left.Ladder = null; shut.Left.Foot = null; } });
                Check(up.Ended != null && !BattleSiegeOrders.NoWay(up.Ended), "contract, the orders: they are up, and the ladder is pushed off behind them: it is won all the same, and nobody says that there is no way (" + up.Orders + ")");
            }

            public void StormWithATower()
            {
                var c = new Castle();
                c.Left.Machine = "tower 1"; c.Left.Threatened = true; c.Left.Defenders = 40; c.Works["tower 1"] = true;
                Siege s = new Siege(c, StormBy, "left", Outside, "outside").Play(60, x => c.Where["tower 1"] = new[] { Math.Min(95, 40 + x.T), -80 });
                Check(s.Gives.Count > 0 && s.Gives[0].T <= 0.5 && Same(s.Gives[0].O.Do, "work") && Same(s.Gives[0].O.Thing, "tower 1"), "battle-my-sieges.storm: a tower goes to that side: they go with it (" + s.Orders + ")");
                Check(!s.Gives.Any(g => In(g.O, "the left wall")) && s.Ended == null, "battle-my-sieges.storm: until it has arrived nobody is sent up a shut wall (" + s.Orders + ")");
                c.Left.Arrived = true;
                s.Play(5);
                Check(!s.Gives.Any(g => In(g.O, "the left wall")), "battle-my-sieges.open-side: it stands at the wall, but its ramp isn't down: the side isn't open yet (" + s.Orders + ")");
                double t = s.T;
                c.Left.Open = true; c.Left.Machine = null; c.Left.Arrived = false;
                s.Play(30);
                double up = s.When(o => In(o, "the left wall"), t);
                Check(up >= 0 && up <= t + 1, "battle-my-sieges.storm-in: the ramp is down: up they go, within a second (" + s.Orders + ")");
                Sound(s, "storming with a tower");
            }

            public void StormByALadder()
            {
                var c = new Castle();
                c.Left.Ladder = "ladder 1"; c.Left.Foot = new[] { 88.0, -80 }; c.Left.Threatened = true; c.Left.Defenders = 40; c.Works["ladder 1"] = true;
                Siege s = new Siege(c, StormBy, "left", Outside, "outside").Play(60);
                BattleOrder first = s.Gives.Count > 0 ? s.Gives[0].O : null;
                Check(first != null && Same(first.Do, "go") && first.At?.Point != null && Math.Abs(first.At.Point[0] - 88) < 1 && Math.Abs(first.At.Point[1] + 80) < 1, "battle-my-sieges.storm: without a machine they gather at the ladder's foot (" + s.Orders + ")");
                Check(!s.Gives.Any(g => Same(g.O.Do, "work")), "contract, the orders: raising it is the ladder's own business once they stand there: nobody is ordered to work it (" + s.Orders + ")");
                Check(!s.Gives.Any(g => In(g.O, "the left wall")), "battle-my-sieges.storm: nobody runs at the wall while it lies on the ground (" + s.Orders + ")");
                double t = s.T;
                c.Left.Open = true;
                s.Play(30);
                double up = s.When(o => In(o, "the left wall"), t);
                Check(up >= 0 && up <= t + 1, "battle-my-sieges.storm-in: it stands: up they go (" + s.Orders + ")");
                Sound(s, "storming by a ladder");
            }

            public void StormAShutGate()
            {
                var c = new Castle();
                c.Middle.HasGate = true; c.Middle.Gate = "outer gate"; c.Middle.Defenders = 40; c.Works["outer gate"] = c.Works["inner gate"] = true;
                Siege s = new Siege(c, StormBy, "middle", Outside, "outside").Play(60);
                Check(s.Gives.Any(g => Same(g.O.Do, "strike") && Same(g.O.Thing, "outer gate")) && !s.Gives.Any(g => In(g.O, "the middle wall")), "battle-my-sieges.storm: a shut gate and no ram: they hack at the gate (" + s.Orders + ")");
                double t = s.T;
                c.Middle.Gate = "inner gate"; c.Works["outer gate"] = false;
                s.Play(30);
                double next = s.When(o => Same(o.Do, "strike") && Same(o.Thing, "inner gate"), t);
                Check(next >= 0 && next <= t + 1 && !s.Gives.Any(g => In(g.O, "the middle wall")), "battle-my-sieges.open-side: the outer one falls, the inner one is shut: at that one next, the side isn't open yet (" + s.Orders + ")");
                t = s.T;
                c.Middle.Gate = null; c.Middle.Open = true; c.Works["inner gate"] = false;
                s.Play(30);
                double up = s.When(o => In(o, "the middle wall"), t);
                Check(up >= 0 && up <= t + 1, "battle-my-sieges.storm-in: both are down: in they go (" + s.Orders + ")");
                Sound(s, "storming a gate");
                // with a ram that works they go with the ram
                c = new Castle();
                c.Middle.HasGate = true; c.Middle.Gate = "outer gate"; c.Middle.Machine = "ram"; c.Middle.Threatened = true; c.Works["ram"] = c.Works["outer gate"] = true;
                s = new Siege(c, StormBy, "middle", Outside, "outside").Play(20);
                Check(s.Gives.Count > 0 && Same(s.Gives[0].O.Do, "work") && Same(s.Gives[0].O.Thing, "ram"), "battle-my-sieges.storm: with a ram they go with the ram, not at the gate with their axes (" + s.Orders + ")");
                t = s.T;
                c.Middle.Machine = null; c.Works["ram"] = false;
                s.Play(20);
                double axes = s.When(o => Same(o.Do, "strike") && Same(o.Thing, "outer gate"), t);
                Check(axes >= 0 && axes <= t + 1 && s.Ended == null, "battle-my-sieges.storm: the ram is destroyed: then with their axes (" + s.Orders + ")");
            }

            /// <summary>A breach opens on their side while the ladder, the tower or the gate they are at is still what it was: an open side comes first, always.</summary>
            public void OpenBesideTheirWay()
            {
                foreach (string way in new[] { "a ladder", "a tower", "a shut gate" })
                {
                    var c = new Castle();
                    BattleCastleSide side = way == "a shut gate" ? c.Middle : c.Left;
                    side.Threatened = true; side.Defenders = 30;
                    if (way == "a ladder") { side.Ladder = "ladder 1"; side.Foot = new[] { 90.0, -80 }; }
                    if (way == "a tower") { side.Machine = "tower 1"; c.Works["tower 1"] = true; }
                    if (way == "a shut gate") { side.HasGate = true; side.Gate = "outer gate"; c.Works["outer gate"] = true; }
                    Siege s = new Siege(c, StormBy, side.Name, Outside, "outside").Play(15);
                    bool before = s.Gives.Count > 0 && !s.Gives.Any(g => In(g.O, side.Place));
                    double t = s.T;
                    side.Breach = side.Open = true;
                    s.Play(10);
                    double into = s.When(o => In(o, side.Place), t);
                    Check(before && into >= t && into <= t + 1, "contract, the orders: they are at " + way + " when the wall beside it is breached: in they go at once, an open side counts first (" + s.Orders + ")");
                }
            }

            /// <summary>Some were up and fighting; the side shuts and nobody of theirs is up there any more.</summary>
            public void ShutWhileTheyFight()
            {
                var c = new Castle();
                c.Left.Ladder = "ladder 1"; c.Left.Foot = new[] { 90.0, -80 }; c.Left.Open = c.Left.Threatened = true; c.Left.Defenders = 40; c.Left.Stormers = 10;
                Siege s = new Siege(c, StormBy, "left", Outside, "outside").Play(20);
                bool charged = s.Gives.Any(g => Same(g.O.Do, "charge"));
                double t = s.T;
                c.Left.Open = false; c.Left.Stormers = 0;
                s.Play(10);
                double foot = s.When(o => Same(o.Do, "go") && o.At?.Point != null && Math.Abs(o.At.Point[0] - 90) < 1, t);
                Check(charged && foot >= t && foot <= t + 2, "contract, the orders: they fight for the place, the side shuts and nobody of mine is up there: back to the ladder, they don't go on charging at a shut wall (" + s.Orders + ")");
            }

            /// <summary>The same for the other orders: a march the game drops before anybody has got there is given again.</summary>
            public void DroppedElsewhere()
            {
                void Again(string what, Siege s, Func<BattleOrder, bool> march)
                {
                    BattleOrder first = s.Last.O;
                    bool on = march(first);
                    double t = s.T;
                    s.Drops = x => x >= t && x < t + 0.4;
                    s.Play(12);
                    double again = s.When(march, t);
                    Check(on && s.Ended == null && again >= t && again <= t + 7, "contract, the orders: " + what + " and the game drops the march: it is given again within a few seconds (" + (on ? "" : "they weren't on it; ") + s.Orders + ")");
                }
                var c = new Castle();
                Again("holding a side, on their way behind it,", new Siege(c, HoldA, "left", new[] { 170.0, 60 }, "inside").Play(5), o => To(o, "behind the left wall"));
                c = new Castle(); c.Left.Threatened = true; c.Left.Ladder = "ladder 1";
                Again("holding a threatened side, on their way up,", new Siege(c, HoldA, "left", new[] { 170.0, 60 }, "inside").Play(5), o => To(o, "the left wall"));
                c = new Castle(); c.Where["the hill"] = new[] { 20.0, -60 }; c.Left.Ladder = "ladder 1"; c.Left.Foot = new[] { 90.0, -80 };
                Again("waiting for a way in, on their way to the hill,", new Siege(c, WaitFor, "left", new[] { -60.0, 60 }, "outside", "the hill").Play(5), o => To(o, "the hill"));
                c = new Castle();
                Again("a reserve on its way to the yard", new Siege(c, GoWhere, null, new[] { 170.0, -150 }, "inside", "the yard").Play(5), o => To(o, "the yard"));
                c = new Castle(); c.Right.Behind = null; c.Where.Remove("behind the right wall"); c.Right.Open = c.Right.Threatened = true; c.Right.Stormers = 40;
                Siege r = new Siege(c, GoWhere, null, new[] { 170.0, -150 }, "inside", "the yard").Play(2);
                c.Right.Stormers = 0;
                Again("a reserve on its way to a lost side whose stormers have fallen meanwhile", r.Play(2), o => To(o, "the right wall"));
            }

            /// <summary>The game ends a step of its own accord, or refuses it: the men stand about, and the storm goes on all the same.</summary>
            public void Dropped()
            {
                foreach (string way in new[] { "a breach", "a ladder", "a shut gate", "a tower" })
                {
                    var c = new Castle();
                    BattleCastleSide side = way == "a shut gate" ? c.Middle : c.Left;
                    side.Threatened = true; side.Defenders = 40;
                    if (way == "a breach") side.Breach = side.Open = true;
                    if (way == "a ladder") { side.Ladder = "ladder 1"; side.Foot = new[] { 90.0, -80 }; }
                    if (way == "a shut gate") { side.HasGate = true; side.Gate = "outer gate"; c.Works["outer gate"] = true; }
                    if (way == "a tower") { side.Machine = "tower 1"; c.Works["tower 1"] = true; }
                    Siege s = new Siege(c, StormBy, side.Name, Outside, "outside");
                    s.Play(5);
                    BattleOrder first = s.Last.O;
                    int before = s.Gives.Count;
                    s.Drops = t => t >= 5 && t < 5.4;
                    s.Play(10);
                    double again = s.When(o => Same(Words(o), Words(first)), 5);
                    Check(first != null && s.Ended == null && again >= 5 && again <= 12, "contract, the orders: a storm at " + way + ", and the game drops the step at 5 s: it is given again within a few seconds, and the storm hasn't ended (" + s.Orders + ")");
                    // it is dropped every time it is given: no order every half second, and never won for that
                    s = new Siege(c, StormBy, side.Name, Outside, "outside") { CanWalk = false, Drops = t => t > 1 };
                    s.Play(60);
                    Check(s.Gives.Count >= 2 && s.Gives.Count <= 31 && !BattleSiegeOrders.Won(s.Ended), "contract, the orders: a storm at " + way + " whose step the game drops each time, for a minute: tried again and again, but not at every look, and never called won (" + s.Gives.Count + " orders; " + s.Orders + ")");
                }
            }

            /// <summary>Which endings are told as a side won: a storm that was won and a side taken back, nothing else.</summary>
            public void WhatIsWon()
            {
                // a storm that wins
                var c = new Castle(); c.Left.Breach = c.Left.Open = c.Left.Threatened = true; c.Left.Defenders = 0;
                Siege s = new Siege(c, StormBy, "left", Outside, "outside").Play(120, Counted(c.Left));
                Check(s.Ended != null && BattleSiegeOrders.Won(s.Ended) && !BattleSiegeOrders.NoWay(s.Ended), "contract, what is told: a storm that takes its place is won (" + s.Orders + ")");
                // a storm that has no way left
                c = new Castle(); c.Left.Ladder = "ladder 1"; c.Left.Foot = new[] { 90.0, -80 }; c.Left.Threatened = true; c.Left.Defenders = 40;
                s = new Siege(c, StormBy, "left", Outside, "outside").Play(10);
                c.Left.Ladder = null; c.Left.Foot = null; c.Left.Threatened = false;
                s.Play(30);
                Check(s.Ended != null && BattleSiegeOrders.NoWay(s.Ended) && !BattleSiegeOrders.Won(s.Ended), "contract, what is told: one whose last ladder falls has no way, and hasn't won (" + s.Orders + ")");
                // a side taken back, and one where nobody was
                c = new Castle(); c.Left.Open = c.Left.Breach = c.Left.Threatened = true; c.Left.Stormers = 30; c.Left.Defenders = 0;
                s = new Siege(c, TakeA, "left", Yard, "inside").Play(60);
                bool early = s.Ended != null;
                c.Left.Stormers = 0;
                s.Play(30);
                Check(!early && s.Ended != null && BattleSiegeOrders.Won(s.Ended) && !BattleSiegeOrders.NoWay(s.Ended), "contract, what is told: a side taken back is one (" + s.Orders + ")");
                c = new Castle();
                s = new Siege(c, TakeA, "left", Yard, "inside").Play(20);
                Check(s.Ended != null && !BattleSiegeOrders.Won(s.Ended) && !BattleSiegeOrders.NoWay(s.Ended), "contract, what is told: a side on which no stormer stood was never taken back (" + s.Orders + ")");
                // the waiting, over because the way is open, and over because none is left
                c = new Castle(); c.Left.Ladder = "ladder 1"; c.Left.Foot = new[] { 90.0, -80 }; c.Left.Threatened = true;
                s = new Siege(c, WaitFor, "left", Outside, "outside", "the yard").Play(10);
                c.Left.Open = c.Left.Breach = true;
                s.Play(20);
                Check(s.Ended != null && !BattleSiegeOrders.Won(s.Ended) && !BattleSiegeOrders.NoWay(s.Ended), "contract, what is told: a way in has opened for those who waited: nothing is won yet (" + s.Orders + ")");
                foreach (string other in new[] { null, "", "it has arrived", "infantry is gone", "my hand" })
                    Check(!BattleSiegeOrders.Won(other) && !BattleSiegeOrders.NoWay(other), "contract, what is told: words that none of the five ended with (" + (other ?? "none") + ") are neither won nor without a way");
            }

            public void StormNoWay()
            {
                var c = new Castle();
                Siege s = new Siege(c, StormBy, "right", Outside, "outside").Play(10);
                Check(s.Ended != null && s.EndedAt <= 1 && BattleSiegeOrders.NoWay(s.Ended) && s.Ended.StartsWith("no way") && !s.Gives.Any(g => In(g.O, "the right wall")), "battle-my-sieges.storm-no-way: a side with no breach, gate, ladder or machine: it ends at once with the reason, and nobody runs at a whole wall (" + s.Orders + ")");
                c = new Castle();
                c.Left.Ladder = "ladder 1"; c.Left.Foot = new[] { 88.0, -80 }; c.Works["ladder 1"] = true;
                s = new Siege(c, StormBy, "left", Outside, "outside").Play(15);
                double t = s.T;
                c.Left.Ladder = null; c.Left.Foot = null; c.Works["ladder 1"] = false;
                s.Play(20);
                Check(s.Ended != null && s.EndedAt <= t + 1.5 && BattleSiegeOrders.NoWay(s.Ended), "battle-my-sieges.storm-no-way: the last ladder is destroyed on their way: it ends, and the words say that no way is left (" + s.Orders + ")");
                Check(!BattleSiegeOrders.NoWay(null) && !BattleSiegeOrders.NoWay("") && !BattleSiegeOrders.NoWay("the left wall is ours"), "contract, the orders: other words don't say that");
                Check(!s.Gives.Any(g => g.T >= t && !Same(g.O.Do, "stop") && !Same(g.O.Do, "go")), "battle-my-sieges.storm-no-way: and they stand where they are (" + s.Orders + ")");
                Sound(s, "no way in any more");
            }

            public void StormShutsAgain()
            {
                var c = new Castle();
                c.Left.Ladder = "ladder 1"; c.Left.Foot = new[] { 88.0, -80 }; c.Left.Defenders = 40; c.Works["ladder 1"] = true;
                Siege s = new Siege(c, StormBy, "left", Outside, "outside").Play(20);
                c.Left.Open = true;
                s.Play(3);
                double t = s.T;
                c.Left.Open = false;   // it is pushed off before they are up
                s.Play(20);
                BattleOrder last = s.Last.O;
                Check(s.Ended == null && !In(last, "the left wall"), "battle-my-sieges.storm: the ladder is pushed off before they are up: they don't run at the wall, but go back to it, and the order goes on (" + s.Orders + ")");
                t = s.T;
                c.Left.Open = true;
                s.Play(20);
                Check(s.When(o => In(o, "the left wall"), t) >= 0, "battle-my-sieges.storm-in: and up again when it stands (" + s.Orders + ")");
            }

            public void StormAnEmptyPlace()
            {
                var c = new Castle();
                c.Left.Breach = c.Left.Open = true; c.Left.Defenders = 0;
                Siege s = new Siege(c, StormBy, "left", Outside, "outside").Play(20, Counted(c.Left));
                Check(s.Ended == null && s.Gives.Any(g => To(g.O, "the left wall")), "battle-my-sieges.storm-won: nobody holds the breach: it isn't won before they stand in it (" + s.Orders + ")");
                s.Play(120, Counted(c.Left));
                Check(s.Ended != null && s.IsAt("the left wall") && !s.Gives.Any(g => Same(g.O.Do, "charge")), "battle-my-sieges.storm-won: then it is, and nobody charges at nobody (" + s.Orders + ")");
            }

            public void StormNoCount()
            {
                var c = new Castle();
                c.Left.Breach = c.Left.Open = true; c.Left.Defenders = -1; c.Left.Stormers = -1;
                object v = Ask("defenders_at", new BattleMoment { Sides = c.Sides }, "left");
                Check(v == null, "contract, not known: the game has no count: defenders_at is none, not -1 (" + Show(v) + ")");
                Siege s = new Siege(c, StormBy, "left", Outside, "outside").Play(120);
                Check(s.Ended == null, "contract, the orders: without a count nobody can say that the place is empty, so it isn't called won (" + s.Orders + ")");
            }

            public void StormOpenFirst()
            {
                var c = new Castle();
                c.Left.Breach = c.Left.Open = true; c.Left.Machine = "tower 1"; c.Left.Ladder = "ladder 1"; c.Left.Foot = new[] { 88.0, -80 }; c.Left.Defenders = 40; c.Works["tower 1"] = c.Works["ladder 1"] = true;
                Siege s = new Siege(c, StormBy, "left", Outside, "outside").Play(30);
                Check(s.Gives.Count > 0 && In(s.Gives[0].O, "the left wall"), "battle-my-sieges.storm-in: a breach, a tower on its way and a ladder: in by what is open, they wait for nothing (" + s.Orders + ")");
            }

            public void StormGate()
            {
                foreach (string at in new[] { "left", "right" })
                {
                    var c = new Castle();
                    BattleCastleSide g = c.By(at);
                    g.HasGate = true; g.Open = true; g.Defenders = 40;
                    c.Middle.Open = true; c.Middle.Defenders = 40;
                    Siege s = new Siege(c, StormBy, "gate", Outside, "outside").Play(30);
                    Check(s.Gives.Count > 0 && In(s.Gives[0].O, "the " + at + " wall") && !s.Gives.Any(x => To(x.O, "the middle wall")), "contract, the sides: \"storm by the gate\" goes to the side the gate is on, here the " + at + " one (" + s.Orders + ")");
                }
            }

            public void StormThen()
            {
                BattleOrder i = BattleSiegeOrders.Instead(new BattleOrder { Formation = "First", Do = "storm", Side = "left", Then = new BattleOrder { Do = "storm", Side = "gate" } });
                Check(i?.Then != null && (i.Then.Do == "storm" || i.Then.Do == "rules" && i.Then.Rules == StormBy) && i.Then.Side == "gate", "contract, the orders: up the left, and then by the gate: what comes then is kept (" + i?.Then?.Do + " " + i?.Then?.Side + ")");
            }

            // ---------- holding ----------

            public void HoldAQuietSide()
            {
                Siege s = new Siege(new Castle(), HoldA, "right", Yard, "inside").Play(300);
                Check(s.Gives.Count == 1 && To(s.Gives[0].O, "behind the right wall") && s.Ended == null, "battle-my-sieges.hold: nothing threatens the side: they wait behind the wall, and nothing else is ordered in five minutes (" + s.Orders + ")");
                Sound(s, "holding a quiet side");
            }

            public void HoldSteppedUp()
            {
                foreach (string why in new[] { "a ladder", "a tower", "open" })
                {
                    var c = new Castle();
                    Siege s = new Siege(c, HoldA, "right", Yard, "inside").Play(60);
                    double t = s.T;
                    if (why == "a ladder") { c.Right.Ladder = "ladder 1"; c.Right.Threatened = true; } else if (why == "a tower") { c.Right.Machine = "tower 1"; c.Right.Threatened = true; } else { c.Right.Open = true; c.Right.Stormers = 30; }
                    s.Play(60);
                    double up = s.When(o => To(o, "the right wall"), t);
                    BattleOrder o1 = s.Gives.Where(g => To(g.O, "the right wall")).Select(g => g.O).FirstOrDefault();
                    Check(up >= 0 && up <= t + 1 && s.Ended == null, "battle-my-sieges.hold: " + why + ": they step up to its place within a second (" + s.Orders + ")");
                    Check(o1 != null && o1.Fit && o1.Help, "battle-my-sieges.hold: as wide as the place, and they push ladders off, throw stones and shut gates (" + Words(o1) + ")");
                    Sound(s, "stepping up for " + why);
                }
                var idle = new Castle();
                Siege h = new Siege(idle, HoldA, "right", Yard, "inside").Play(60);
                Check(!h.Gives.Any(g => g.O.Help), "contract, the orders: behind the wall nobody is called to ladders or stones (" + h.Orders + ")");
            }

            public void HoldBack()
            {
                foreach (double quiet in new[] { 30.0, 8 })
                {
                    var c = new Castle();
                    c.Right.Ladder = "ladder 1"; c.Right.Threatened = true;
                    Siege s = (quiet == 30 ? new Siege(c, HoldA, "right", Yard, "inside") : new Siege(c, HoldA, "right", Yard, "inside", null, ("quiet", quiet))).Play(60);
                    c.Right.Ladder = null; c.Right.Threatened = false;
                    s.Play(quiet - 3);
                    bool stays = To(s.Last.O, "the right wall");
                    c.Right.Threatened = true;    // once more, for a moment
                    s.Play(1);
                    c.Right.Threatened = false;
                    double t = s.T;
                    s.Play(quiet + 20);
                    double back = s.When(o => To(o, "behind the right wall"), t - 1);
                    Check(stays && back >= t + quiet - 1.5 && back <= t + quiet + 1.5, "battle-my-sieges.quiet-after: they step back once nothing has threatened the side for " + N(quiet) + " s, counted anew from the last threat (" + (stays ? "" : "too early; ") + "last threat at " + N(t) + " s; " + s.Orders + ")");
                    if (quiet == 8)
                    {
                        c.Right.Ladder = "ladder 1"; c.Right.Threatened = true; s.Play(20); c.Right.Ladder = null; c.Right.Threatened = false; c.Right.Stormers = 3;
                        s.Play(60);
                        Check(To(s.Last.O, "the right wall"), "contract, the orders: three stormers still stand up there: that is no quiet (" + s.Orders + ")");
                        c.Right.Stormers = 0;
                    }
                    s.Play(120);
                    Check(To(s.Last.O, "behind the right wall") && s.Ended == null, "battle-my-sieges.hold: and wait there again, for as long as it takes (" + s.Orders + ")");
                    Sound(s, "stepping back");
                }
            }

            public void HoldABreach()
            {
                var c = new Castle();
                c.Left.Breach = c.Left.Open = true; c.Left.Threatened = true;
                Siege s = new Siege(c, HoldA, "left", Yard, "inside").Play(400);
                Check(s.Gives.Count > 0 && To(s.Gives[0].O, "the left wall") && !s.Gives.Any(g => To(g.O, "behind the left wall")) && s.Ended == null, "battle-my-sieges.hold: a breach stays open: they stand in it from the first moment on, and don't step back from it (" + s.Orders + ")");
                c.Left.Stormers = 90; c.Left.Defenders = 3;
                s.Play(60);
                Check(s.Ended == null, "contract, the orders: holding never ends by itself, not even when the side is lost (" + s.Orders + ")");
                Sound(s, "holding a breach");
            }

            public void HoldNoPlaceBehind()
            {
                var c = new Castle();
                c.Right.Behind = null; c.Where.Remove("behind the right wall");
                Siege s = new Siege(c, HoldA, "right", Yard, "inside").Play(60);
                Check(s.Refused == null && s.Ended == null && s.Gives.Count >= 1 && To(s.Gives[0].O, "the right wall") && s.Gives.All(g => g.O.At == null || To(g.O, "the right wall")), "battle-my-sieges.hold: this wall has no place of its own behind it: they wait at the wall, not at a made-up spot (" + s.Orders + ")");
                double t = s.T;
                c.Right.Open = true; c.Right.Stormers = 30;
                s.Play(20);
                Check(s.Gives.Any(g => To(g.O, "the right wall") && g.O.Help), "battle-my-sieges.hold: and step up as ever (" + s.Orders + ")");
            }

            // ---------- taking back ----------

            public void TakeBack()
            {
                foreach (var (from, gather, all) in new[] { (new[] { 135.0, 75 }, 20.0, true), (new[] { 170.0, -200 }, 20.0, false), (new[] { 170.0, -200 }, 6.0, false) })
                {
                    var c = new Castle();
                    c.Right.Open = true; c.Right.Stormers = 40; c.Right.Defenders = 2;
                    Siege s = (gather == 20 ? new Siege(c, TakeA, "right", from, "inside") : new Siege(c, TakeA, "right", from, "inside", null, ("gather", gather))).Play(240);   // the farthest have 280 m to go
                    double at = s.When(o => In(o, "the right wall"));
                    Check(s.Gives.Count >= 2 && To(s.Gives[0].O, "behind the right wall"), "battle-my-sieges.retake: they gather behind it first (" + s.Orders + ")");
                    double there = all ? 8 : gather;
                    Check(at > 1 && at <= there + 2 && (all || at >= gather - 1), "battle-my-sieges.gather-most: and go at it " + (all ? "as soon as they are there" : "after " + N(gather) + " s, though not all are there") + " (" + s.Orders + ")");
                    Check(s.Ended == null, "contract, the orders: it goes on while stormers stand there (" + s.Orders + ")");
                    c.Right.Stormers = 1;
                    s.Play(5);
                    bool one = s.Ended == null;
                    double t = s.T;
                    c.Right.Stormers = 0;
                    s.Play(15);
                    Check(one && s.Ended != null && s.EndedAt >= t + 4 && s.EndedAt <= t + 7 && !s.Gives.Any(g => Same(g.O.Do, "charge")), "contract, the orders: it ends when no stormer has been there for five seconds, not while one is, and nobody is ever told to charge (" + (one ? "" : "too early; ") + "none from " + N(t) + " s on; " + s.Orders + ")");
                    Sound(s, "taking a side back");
                }
            }

            public void TakeBackNobody()
            {
                Siege s = new Siege(new Castle(), TakeA, "right", Yard, "inside").Play(20);
                Check(s.Ended != null && s.EndedAt <= 1 && s.IsAt("the yard") && !BattleSiegeOrders.NoWay(s.Ended), "contract, the orders: no stormer there: there is nothing to take back, and nobody marches (" + s.Orders + ")");
                var c = new Castle();
                c.Right.Behind = null; c.Where.Remove("behind the right wall"); c.Right.Open = true; c.Right.Stormers = 40;
                s = new Siege(c, TakeA, "right", Yard, "inside").Play(10);
                Check(s.Gives.Count > 0 && s.Gives[0].T <= 1 && In(s.Gives[0].O, "the right wall"), "contract, the orders: no place to gather behind this wall: they go at it at once (" + s.Orders + ")");
            }

            /// <summary>Stormers who fall or run while the men are on their way, and others who come after them.</summary>
            public void TheyLeaveAndComeBack()
            {
                foreach (bool reserve in new[] { false, true })
                {
                    string who = reserve ? "the reserve" : "taking a side back";
                    var c = new Castle();
                    c.Right.Open = c.Right.Threatened = true; c.Right.Stormers = 40; c.Right.Defenders = 0;
                    Siege Start() => reserve ? new Siege(c, GoWhere, null, new[] { 140.0, 80 }, "inside", "the yard") : new Siege(c, TakeA, "right", new[] { 140.0, 80 }, "inside");
                    Siege s = Start();
                    for (int i = 0; i < 120 && !s.Gives.Any(g => To(g.O, "the right wall")); i++) s.Play(0.5);
                    double t = s.T;
                    c.Right.Stormers = 0;   // the last of them falls just as they start
                    s.Play(20);
                    Check(!s.Gives.Any(g => g.T >= t && Same(g.O.Do, "charge")), "contract, the orders: " + who + ": no stormer is left when they go up: nobody is sent charging at an empty wall (" + s.Orders + ")");
                    double up = s.Reached.TryGetValue("the right wall", out double r0) ? r0 : -1;
                    if (!reserve) Check(up > t && s.Ended != null && s.EndedAt >= Math.Max(t + 4, up) && s.EndedAt <= Math.Max(t + 7, up + 2) && BattleSiegeOrders.Won(s.Ended), "contract, the orders: it isn't ours before some of ours stand there: they go on up, and then it is over (none from " + N(t) + " s on, up there at " + N(up) + " s; " + s.Orders + ")");
                    Check(s.Gives.Where(g => g.O.Help).All(g => up >= 0 && g.T >= up), "contract, the orders: " + who + ": they push and throw only once they stand there, nobody goes alone for the ladder (up there at " + N(up) + " s; " + s.Orders + ")");
                    // three seconds nobody, then others come up
                    c.Right.Stormers = 40;
                    s = Start().Play(60);
                    c.Right.Stormers = 0; s.Play(3);
                    c.Right.Stormers = 20; t = s.T; s.Play(15);
                    double at = s.When(o => In(o, "the right wall"), t);
                    Check(s.Ended == null && In(s.Last.O, "the right wall") && !s.Gives.Any(g => Same(g.O.Do, "charge")), "contract, the orders: " + who + ": three seconds nobody, then twenty more come up: they still go at the place, in ranks, and it isn't over (" + s.Orders + ")");
                    if (reserve) continue;
                    c.Right.Stormers = 0; t = s.T; s.Play(15);
                    Check(s.Ended != null && s.EndedAt >= t + 4, "contract, the orders: it ends five seconds after the last of those (" + s.Orders + ")");
                }
            }

            public void ReserveNoPlaceBehind()
            {
                var c = new Castle();
                c.Right.Behind = null; c.Where.Remove("behind the right wall");
                Siege s = new Siege(c, GoWhere, null, Yard, "inside", "the yard").Play(10);
                double t = s.T;
                c.Right.Open = c.Right.Threatened = true; c.Right.Stormers = 40;
                s.Play(4);
                double at = s.When(o => In(o, "the right wall"), t);
                Check(at >= t && at <= t + 1 && !s.Gives.Any(g => Same(g.O.Do, "go") && g.O.At == null) && !s.Gives.Any(g => g.T >= t && Same(g.O.Do, "stop")), "contract, the orders: a lost side without a place of its own to gather behind: the reserve goes at it at once, it doesn't stand about first (" + s.Orders + ")");
            }

            // ---------- in, or still outside (0.41.0) ----------

            public void StormersIn()
            {
                BattleMoment m = Storm(c => { c.Left.Stormers = 40; c.Left.StormersIn = 12; });
                Check(Is(Ask("stormers_in", m, "left"), 12.0) && Is(Ask("stormers_at", m, "left"), 40.0), "contract, a siege's signs: forty stormers at the left side, twelve of them in (" + Show(Ask("stormers_in", m, "left")) + ")");
                m = Storm(c => { c.Left.Stormers = 40; });
                Check(Is(Ask("stormers_in", m, "left"), 40.0), "contract, a siege's signs: how many are in isn't known: all of them count as there (" + Show(Ask("stormers_in", m, "left")) + ")");
                m = Storm(c => { c.Left.Stormers = -1; c.Left.StormersIn = -1; });
                Check(Ask("stormers_in", m, "left") == null, "contract, not known: the game has no count at all: none (" + Show(Ask("stormers_in", m, "left")) + ")");
            }

            /// <summary>An open breach, with some stormers who stand before it: up to five of them count as nobody, one who is in counts.</summary>
            public void ClearWithSomeOutside()
            {
                foreach (var (at, inside, ends) in new[] { (0, 0, true), (1, 0, true), (5, 0, true), (6, 0, false), (1, 1, false), (5, 1, false) })
                {
                    var c = new Castle();
                    c.Right.Open = c.Right.Breach = c.Right.Threatened = true; c.Right.Stormers = 40; c.Right.StormersIn = 25;
                    Siege s = new Siege(c, TakeA, "right", new[] { 135.0, 75 }, "inside").Play(60);
                    bool goes = s.Ended == null;
                    double t = s.T;
                    c.Right.Stormers = at; c.Right.StormersIn = inside;
                    s.Play(60);
                    Check(goes && (s.Ended != null) == ends && (!ends || s.EndedAt >= t + 4 && s.EndedAt <= t + 7 && BattleSiegeOrders.Won(s.Ended)), "battle-my-sieges.clear-place: the breach stays open, " + at + " stormers at it, " + inside + " of them in: " + (ends ? "five seconds later the side is ours again" : "it isn't clear, they stay at it") + " (" + s.Orders + ")");
                }
                // as I say it
                foreach (var (few, ends) in new[] { (0.0, false), (10.0, true) })
                {
                    var c = new Castle();
                    c.Right.Open = c.Right.Breach = c.Right.Threatened = true; c.Right.Stormers = 40; c.Right.StormersIn = 25;
                    Siege s = new Siege(c, TakeA, "right", new[] { 135.0, 75 }, "inside", null, ("few", few)).Play(60);
                    c.Right.Stormers = 3; c.Right.StormersIn = 0;
                    s.Play(60);
                    Check((s.Ended != null) == ends, "contract, take back: with \"few\" at " + N(few) + " three who stand outside " + (ends ? "are nobody" : "count") + " (" + s.Orders + ")");
                }
                // one stormer outside is enough to begin
                var one = new Castle();
                one.Right.Open = one.Right.Breach = one.Right.Threatened = true; one.Right.Stormers = 1; one.Right.StormersIn = 0;
                Siege b = new Siege(one, TakeA, "right", Yard, "inside").Play(3);
                Check(b.Ended == null && b.Gives.Count > 0, "contract, take back: it still begins as soon as one stormer is there, also outside (" + b.Orders + ")");
            }

            /// <summary>A reserve that waits for one side only.</summary>
            public void ReserveForOneSide()
            {
                var c = new Castle();
                Siege s = new Siege(c, GoWhere, "left", Yard, "inside", "the yard").Play(5);
                c.Right.Open = c.Right.Threatened = true; c.Right.Stormers = 40; c.Right.Defenders = 0;
                s.Play(40);
                bool stays = s.Refused == null && s.Gives.All(g => To(g.O, "the yard"));
                double t = s.T;
                c.Left.Open = c.Left.Threatened = true; c.Left.Stormers = 40; c.Left.Defenders = 0;
                s.Play(40);
                Check(stays && s.When(o => To(o, "behind the left wall") || In(o, "the left wall"), t) >= t && !s.Gives.Any(g => To(g.O, "behind the right wall") || In(g.O, "the right wall")), "battle-my-sieges.reserve: a reserve for the left side: the right one is lost and it stays, the left one is lost and it goes (" + (s.Refused ?? s.Orders) + ")");
                // back again at an open breach with some still outside, once they stand there and fifteen others hold it
                s.Play(40, Others(c.Left, () => 15));
                bool up = s.IsAt("the left wall");
                t = s.T;
                c.Left.Breach = true; c.Left.Stormers = 5; c.Left.StormersIn = 0;
                s.Play(60, Others(c.Left, () => 15));
                double home = s.When(o => To(o, "the yard"), t);
                Check(up && home >= t + 4 && home <= t + 8 && s.Ended == null, "contract, the reserve: five still stand before the open breach, and fifteen others hold it: after five seconds it goes back (" + s.Orders + ")");
                // the gate's side by the word "gate"
                c = new Castle(); c.Middle.HasGate = true;
                s = new Siege(c, GoWhere, "gate", Yard, "inside", "the yard").Play(5);
                c.Middle.Open = c.Middle.Threatened = true; c.Middle.Stormers = 40; c.Middle.Defenders = 0;
                s.Play(40);
                Check(s.Refused == null && s.Gives.Any(g => To(g.O, "behind the middle wall") || In(g.O, "the middle wall")), "contract, the reserve: \"gate\" is the side the gate is on (" + (s.Refused ?? s.Orders) + ")");
                BattleMoment m = Storm(null, x => x.Sides.RemoveAll(y => y.Name == "right"));
                foreach (BattleFormation f in m.Own) f.Where = "inside";
                string no = BattleSiegeOrders.No(new BattleOrder { Formation = "First", Do = "rules", Rules = GoWhere, Side = "right", At = new BattleSpot { Name = "the yard" } }, m);
                Check(no != null && no.Contains("right"), "contract, the reserve: a side the castle lacks refuses the order, and it is named (" + (no ?? "it wasn't refused") + ")");
            }

            // ---------- waiting and the reserve ----------

            public void Waits()
            {
                var c = new Castle();
                c.Left.Ladder = "ladder 1"; c.Left.Foot = new[] { 88.0, -80 };
                c.Where["the hill"] = new[] { 20.0, -60 };
                Siege s = new Siege(c, WaitFor, "left", Outside, "outside", "the hill").Play(200);
                Check(s.Gives.Count == 1 && To(s.Gives[0].O, "the hill") && s.Ended == null, "battle-my-sieges.storm-waits: they wait where I said, for as long as the side is shut (" + s.Orders + ")");
                double t = s.T;
                c.Middle.Open = true;
                s.Play(10);
                bool other = s.Ended == null;
                t = s.T;
                c.Left.Open = true;
                s.Play(10);
                Check(other && s.Ended != null && s.EndedAt <= t + 1, "battle-my-sieges.storm-waits: another side opening is none of theirs; their own ends the waiting, and what I said then can come (" + s.Orders + ")");
                Sound(s, "waiting for a way in");
            }

            public void WaitsForMen()
            {
                var c = new Castle();
                c.Where["the hill"] = new[] { 20.0, -60 };
                c.Left.Breach = c.Left.Open = true; c.Left.Stormers = 29;
                Siege s = new Siege(c, WaitFor, "left", Outside, "outside", "the hill", ("up", 30)).Play(60);
                bool waits = s.Ended == null;
                double t = s.T;
                c.Left.Stormers = 30;
                s.Play(10);
                Check(waits && s.Ended != null && s.EndedAt <= t + 1, "battle-my-sieges.storm-waits: until thirty of mine are up there: with 29 they wait, with 30 they go (" + (waits ? "" : "too early; ") + s.Orders + ")");
                c.Left.Open = c.Left.Breach = false; c.Left.Ladder = "ladder 1"; c.Left.Stormers = 40;
                s = new Siege(c, WaitFor, "left", Outside, "outside", "the hill", ("up", 30)).Play(30);
                Check(s.Ended == null, "battle-my-sieges.storm-waits: forty at the foot of a shut wall are no way in (" + s.Orders + ")");
            }

            public void WaitsInVain()
            {
                var c = new Castle();
                c.Where["the hill"] = new[] { 20.0, -60 };
                c.Left.Ladder = "ladder 1"; c.Left.Foot = new[] { 88.0, -80 };
                Siege s = new Siege(c, WaitFor, "left", Outside, "outside", "the hill").Play(60);
                c.Left.Ladder = null; c.Left.Foot = null;
                s.Play(120);
                Check(s.Ended != null && s.EndedAt <= 62 && BattleSiegeOrders.NoWay(s.Ended) && s.Gives.All(g => To(g.O, "the hill")), "battle-my-sieges.storm-waits: the side has no way in any more: the waiting ends with these words, and nobody runs at the wall (" + s.Orders + ")");
            }

            /// <summary>So many others hold a side's place; the reserve counts there too as soon as it stands in it.</summary>
            private static Action<Siege> Others(BattleCastleSide side, Func<int> others) => x => side.Defenders = others() + (x.IsAt(side.Place) ? x.Here : 0);

            public void Reserve()
            {
                var c = new Castle();
                int others = 15;
                Siege s = new Siege(c, GoWhere, null, Outside, "inside", "the yard").Play(200);
                Check(s.Refused == null && s.Gives.Count == 1 && To(s.Gives[0].O, "the yard") && s.Ended == null, "battle-my-sieges.reserve: while every side holds they wait where I said (" + s.Orders + ")");
                c.Right.Open = c.Right.Threatened = true; c.Right.Stormers = 40;
                s.Play(20, Others(c.Right, () => others));
                bool held = s.Gives.Count == 1;
                double t = s.T;
                others = 14;
                s.Play(90, Others(c.Right, () => others));
                double off = s.When(o => To(o, "behind the right wall") || In(o, "the right wall"), t), at = s.When(o => In(o, "the right wall"), t);
                Check(held && off >= 0 && off <= t + 1 && at >= 0, "battle-my-sieges.reserve: a side is lost: they go there within a second and at it; while 15 still hold it they don't (" + (held ? "" : "too early; ") + s.Orders + ")");
                Check(!s.Gives.Any(g => g.T > at && To(g.O, "the yard")), "contract, the orders: that the side counts as held because they stand there themselves is no reason to go (" + s.Orders + ")");
                t = s.T;
                c.Right.Stormers = 0;                       // no stormer left, but only 14 others, and the side is still open
                s.Play(60, Others(c.Right, () => others));
                Check(!s.Gives.Any(g => g.T >= t && To(g.O, "the yard")), "contract, the orders: no stormer left, but only fourteen others at an open side: they stay (" + s.Orders + ")");
                t = s.T;
                others = 15;
                s.Play(60, Others(c.Right, () => others));
                double home = s.When(o => To(o, "the yard"), t);
                Check(home >= 0 && home <= t + 3 && s.Ended == null, "contract, the orders: fifteen others hold it: they return to where they waited, and the order goes on (" + s.Orders + ")");
                t = s.T;
                c.Left.Open = c.Left.Threatened = true; c.Left.Stormers = 50; c.Left.Defenders = 0;
                s.Play(60, Others(c.Left, () => 0));
                Check(s.When(o => To(o, "behind the left wall") || In(o, "the left wall"), t) >= 0, "battle-my-sieges.reserve: and the next side that is lost calls them again (" + s.Orders + ")");
                t = s.T;
                c.Left.Open = c.Left.Threatened = false; c.Left.Stormers = 0;   // shut again, nobody else there
                s.Play(26, Others(c.Left, () => 0));
                bool early = s.Gives.Any(g => g.T >= t && To(g.O, "the yard"));
                s.Play(20, Others(c.Left, () => 0));
                Check(!early && s.When(o => To(o, "the yard"), t) >= 0, "contract, the orders: nobody else holds it, but nothing has threatened it for thirty seconds: then they go back, not before (" + (early ? "too early; " : "") + s.Orders + ")");
                Sound(s, "the reserve", 20);
            }

            public void ReserveTwoSides()
            {
                var c = new Castle();
                Siege s = new Siege(c, GoWhere, null, Yard, "inside", "the yard").Play(10);
                c.Right.Open = c.Right.Threatened = true; c.Right.Stormers = 40; c.Right.Defenders = 0;
                s.Play(6);
                double t = s.T;
                c.Left.Open = true; c.Left.Stormers = 40; c.Left.Defenders = 0;   // while they are on their way to the right
                s.Play(60);
                Check(s.Gives.Any(g => In(g.O, "the right wall")) && !s.Gives.Any(g => To(g.O, "the left wall") || To(g.O, "behind the left wall")), "battle-my-sieges.reserve: on their way to one lost side they aren't turned round for another (" + s.Orders + ")");
                t = s.T;
                c.Right.Stormers = 0;
                s.Play(90, Others(c.Right, () => 60));   // sixty others hold it, beside the reserve itself
                Check(s.When(o => To(o, "behind the left wall") || In(o, "the left wall"), t) >= 0, "battle-my-sieges.reserve: when that one is held again, the other one is next (" + s.Orders + ")");
            }

            /// <summary>Four hundred sieges made up by chance: sides open and shut, ladders, towers and gates come and go, men at the places. What must always hold is looked at after each look.</summary>
            public void LongSieges()
            {
                var wrong = new List<string>();
                int gives = 0, ended = 0;
                for (int seed = 1; seed <= 400 && wrong.Count < 4; seed++)
                {
                    var r = new Random(seed);
                    var c = new Castle();
                    c.By(new[] { "left", "middle", "right" }[r.Next(3)]).HasGate = true;
                    string order = new[] { StormBy, HoldA, TakeA, WaitFor, GoWhere }[r.Next(5)], side = new[] { "left", "middle", "right", "gate" }[r.Next(4)];
                    void Change()
                    {
                        BattleCastleSide x = c.Sides[r.Next(3)];
                        switch (r.Next(6))
                        {
                            case 0: x.Open = x.Breach || r.Next(2) == 0; break;
                            case 1: x.Ladder = r.Next(2) == 0 ? "ladder 1" : null; x.Foot = x.Ladder == null ? null : new[] { 88.0, 0 }; break;
                            case 2: x.Machine = r.Next(2) == 0 ? "tower 1" : null; x.Arrived = x.Machine != null && r.Next(2) == 0; break;
                            case 3: x.Gate = x.HasGate && r.Next(2) == 0 ? "outer gate" : null; break;
                            case 4: x.Defenders = r.Next(40); break;
                            default: x.Stormers = r.Next(40); break;
                        }
                        x.Threatened = x.Breach || x.Machine != null || x.Ladder != null;
                    }
                    for (int k = 0; k < 6; k++) Change();
                    var s = new Siege(c, order, order == GoWhere ? null : side, order == StormBy || order == WaitFor ? Outside : Yard, order == StormBy || order == WaitFor ? "outside" : "inside", order == WaitFor || order == GoWhere ? "the yard" : null);
                    if (s.Refused != null) { wrong.Add("siege " + seed + ", " + order + " " + side + ": refused, " + s.Refused); continue; }
                    string real = side == "gate" ? c.Sides.First(x => x.HasGate).Name : side;
                    for (int k = 0; k < 60 && s.Ended == null; k++)
                    {
                        Change();
                        int before = s.Gives.Count;
                        s.Play(1 + r.Next(10));
                        foreach ((double T, BattleOrder O) g in s.Gives.Skip(before))
                        {
                            gives++;
                            if (new[] { "storm", "hold side", "take back", "rules" }.Contains(g.O.Do)) wrong.Add("siege " + seed + ", " + order + ": " + Words(g.O) + " needs the game's AI");
                            string place = g.O.At?.Name;
                            if (order != GoWhere && place != null && place.EndsWith("wall") && !place.EndsWith("the " + real + " wall") && !place.EndsWith(real + " wall")) wrong.Add("siege " + seed + ", " + order + " " + side + ": sent to " + place);
                            if (g.O.At == null && g.O.Thing == null && g.O.Do == "go") wrong.Add("siege " + seed + ", " + order + ": a march to nowhere");
                        }
                        if (order == HoldA && s.Ended != null || order == GoWhere && s.Ended != null) wrong.Add("siege " + seed + ", " + order + " ended: " + s.Ended);
                    }
                    if (s.Ended != null) ended++;
                }
                Check(wrong.Count == 0 && gives > 600 && ended > 60, "battle-my-sieges.own-steps: four hundred sieges made up by chance, " + gives + " orders given, " + ended + " ended: never one that needs the game's AI, never to another side, never to nowhere, and holding and the reserve never end (" + (wrong.Count == 0 ? "nothing wrong" : string.Join(" | ", wrong)) + ")");
            }
        }
    }
}
