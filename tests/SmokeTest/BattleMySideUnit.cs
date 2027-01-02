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
        /// The unit battle-my-side (ontology/contracts/battle-lieutenant.md, sections 6 and 9): whose men they are. What my lieutenant may do with my own formations, what my hand, a stop, my fall and the end of
        /// the battle do to it, my bodyguards, and the conditions I want to be told of. Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract".
        /// Lines for me are looked at for the names in them, never for their wording.
        /// </summary>
        private static void BattleMySideUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");   // a computer that writes its numbers with a comma
                var bench = new BattleMySideBench();
                foreach (Action part in new Action[]
                {
                    bench.MineAtFirst, bench.GivenByAWord, bench.AsAGuest, bench.OddNames, bench.WritesAndBack, bench.MovesGive, bench.HandEndsIt, bench.HandToAll, bench.HandAndTheOthers, bench.OlderWords, bench.OlderWordsNeverGiven,
                    bench.HandAndMoves, bench.HandBeforeItsTurn, bench.NewWordsGiveBack, bench.Guards, bench.GuardsNamed, bench.GuardsMoves, bench.GuardsAndHand, bench.GuardsLeft, bench.OthersChange, bench.GivesBack, bench.PlacesOnlyBefore, bench.LatePlaces, bench.LatePlaceAndOrder, bench.LatePlaceAndMyHand, bench.LatePlaceOfGuards, bench.LatePlacesElse, bench.BelowOrders,
                    bench.StopEndsAll, bench.OldAnswerAfterStop, bench.Decided, bench.Falls, bench.GoneOnes, bench.Done, bench.NoAnswer, bench.Untouched, bench.EmptyAnswers, bench.LongPlays,
                    bench.Answers, bench.AnswersOfTheEnemy, bench.Told, bench.ToldOnce, bench.ToldTwice, bench.ToldNames, bench.ToldFaults, bench.ToldEnds
                })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleMySideBench
        {
            private const string Guard = "my guards";
            private static readonly string[] Mine = { "infantry", "archers", "archers 2", "cavalry", Guard };
            private static readonly string[] NotGuards = { "infantry", "archers", "archers 2", "cavalry" };

            // ---------- helpers ----------

            private static bool Same(string a, string b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
            private static string Text(IEnumerable<string> lines) => lines == null ? "null" : lines.Any() ? string.Join(" / ", lines) : "nothing";
            private static bool Names(IEnumerable<string> lines, string name) => lines != null && lines.Any(l => l != null && l.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
            private static bool Set(IEnumerable<string> have, params string[] want) => have != null && have.Count() == want.Length && want.All(w => have.Any(h => Same(h, w)));

            private static BattleFormation Block(string name, double ahead, double beside, int men, double width = 40, double depth = 8) => new BattleFormation
            {
                Name = name, Kind = name.Contains("archers") ? "archers" : name.Contains("cavalry") || name.Contains("guards") ? "cavalry" : "infantry", Slot = 0, Men = men, Had = men, Fallen = 0, Fled = 0, Morale = 60, Running = 0,
                Arrows = name.Contains("archers") ? 24 * men : 0, Shields = 0, Spears = 0, Javelins = 0, Mounted = 0, At = new[] { ahead, beside }, Map = new[] { 500 + ahead, 500 - beside }, Facing = new[] { 1.0, 0 }, Heading = new[] { 1.0, 0 },
                Width = width, Depth = depth, Speed = 0, Shape = "line", Shooting = true, Contact = new List<string>()
            };

            private static BattleFormation Theirs(string name, double ahead, double beside, int men) => new BattleFormation
            {
                Name = name, Kind = name.Contains("archers") ? "archers" : name.Contains("cavalry") ? "cavalry" : "infantry", Men = men, At = new[] { ahead, beside }, Map = new[] { 500 + ahead, 500 - beside }, Facing = new[] { -1.0, 0 }, Heading = new[] { -1.0, 0 },
                Width = 40, Depth = 8, Speed = 0, Shape = "line"
            };

            private static BattleMoment Now(double t = 0) => new BattleMoment
            {
                T = t, ToCome = 0, General = new BattleGeneral { Name = "Aragorn", At = new[] { -20.0, 0 }, Map = new[] { 480.0, 500 } },
                Own = new List<BattleFormation> { Block("infantry", 0, 0, 200), Block("archers", -20, 0, 80), Block("archers 2", -20, 50, 60), Block("cavalry", 0, 80, 70), Block(Guard, -30, -10, 30, 12, 6) },
                Theirs = new List<BattleFormation> { Theirs("their infantry", 200, 0, 300), Theirs("their archers", 230, 0, 100), Theirs("their cavalry", 200, 90, 90) }
            };

            private static BattleMyMen Book(MyLevel level = MyLevel.Orders, bool fight = true, string guards = Guard, params string[] mine)
            {
                var b = new BattleMyMen(level);
                Field(b, fight, guards, mine.Length == 0 ? Mine : mine);
                return b;
            }
            private static void Field(BattleMyMen b, bool fight, string guards, params string[] mine) { b.Fight = fight; b.Field(mine, guards); }
            private static void Stop(BattleMyMen b, string why, double t) => b.Stop(why, t);

            private static BattleOrder Go(string formation, double ahead = 60, double beside = 0) => new BattleOrder { Formation = formation, Do = "go", At = new BattleSpot { Point = new[] { ahead, beside } }, Why = "because I say so" };
            private static BattleOrder Charge(string formation, string target = "their infantry") => new BattleOrder { Formation = formation, Do = "charge", Target = target };
            private static BattleOrder Written(string formation) => new BattleOrder { Formation = formation, Do = "rules", Rules = "hold a place", At = new BattleSpot { Point = new[] { 40.0, 0 } } };
            private static BattleOrder Then(BattleOrder o, BattleOrder then) { o.Then = then; return o; }
            private static BattleMove Move(string from, string to, int? men = null) => new BattleMove { From = from, To = to, Men = men };
            private static BattlePlacing Place(string formation) => new BattlePlacing { Formation = formation, At = new BattleSpot { Point = new[] { -30.0, 10 } }, Shape = "line" };
            private static BattleTell TellOf(string when, string say)
            {
                BattleTell t = BattleWatch.Read(new JObject { ["when"] = when, ["say"] = say }, out string fault);
                if (t == null || !string.IsNullOrEmpty(fault)) Check(false, "battle-lieutenant.tell-me: a condition without a fault is read (" + fault + " in " + when + ")");
                return t;
            }

            private static BattleAnswer Says(params object[] parts)
            {
                var a = new BattleAnswer { Men = new List<BattleMove>(), Place = new List<BattlePlacing>(), Orders = new List<BattleOrder>(), Engines = new List<BattleEngineOrder>(), Write = new List<KeyValuePair<string, string>>(), Faults = new List<string>(),
                                           Take = new List<string>(), GiveBack = new List<string>(), Tell = new List<BattleTell>() };
                foreach (object p in parts)
                    if (p is BattleOrder o) a.Orders.Add(o); else if (p is BattleMove m) a.Men.Add(m); else if (p is BattlePlacing l) a.Place.Add(l); else if (p is BattleTell t) a.Tell.Add(t);
                    else if (p is string s && s.StartsWith("take ")) a.Take.Add(s.Substring(5)); else if (p is string b && b.StartsWith("back ")) a.GiveBack.Add(b.Substring(5)); else if (p is string g && g == "guards") a.Guards = true;
                    else if (p is string w && w.StartsWith("write ")) a.Write.Add(new KeyValuePair<string, string>(w.Substring(6), "{}")); else throw new ArgumentException("this check says something it can't: " + p);
                return a;
            }

            /// <summary>What comes out of an answer; the lists are there whatever it held.</summary>
            private static MyPart Take(BattleMyMen b, double wordsAt, params object[] parts) => TakeAt(b, wordsAt, wordsAt + 5, Says(parts));
            private static MyPart TakeAt(BattleMyMen b, double wordsAt, double now, BattleAnswer a)
            {
                MyPart p = b.Take(a, wordsAt, Now(now));
                if (p == null || p.Orders == null || p.Men == null || p.Place == null || p.Tell == null || p.Refused == null || p.Tickets == null || p.Once == null)
                    throw new InvalidOperationException("what comes out of an answer, or one of its lists, is null");
                return p;
            }

            private static int? Ticket(MyPart p, string name) { foreach (KeyValuePair<string, int> t in p.Tickets) if (Same(t.Key, name)) return t.Value; return null; }
            private static bool Stands(BattleMyMen b, MyPart p, string name) => Ticket(p, name) is int t && b.Stands(name, t);
            private static bool Has(MyPart p, string name) => p.Orders.Any(o => Same(o.Formation, name)) || p.Place.Any(l => Same(l.Formation, name)) || p.Men.Any(m => Same(m.From, name) || Same(m.To, name));
            private static bool Empty(MyPart p) => p.Orders.Count == 0 && p.Men.Count == 0 && p.Place.Count == 0;
            private static string Out(MyPart p) => "out: " + Text(p.Orders.Select(o => o.Formation + " " + o.Do + (o.Then != null ? " then " + o.Then.Do : "")).Concat(p.Men.Select(m => m.From + " to " + m.To)).Concat(p.Place.Select(l => "place " + l.Formation))) + "; refused: " + Text(p.Refused);
            private static string Whose(BattleMyMen b) => "given: " + Text(b.Given);
            private static List<MyTold> TakeTold(BattleMyMen b) => b.Told() ?? new List<MyTold>();
            private static string Lines(IEnumerable<MyTold> told) => Text(told.Select(t => t.Kind + " " + (t.Formation ?? "-") + ": " + t.Text));

            // ---------- whose men they are ----------

            public void MineAtFirst()
            {
                foreach (MyLevel level in new[] { MyLevel.Orders, MyLevel.Talk, MyLevel.Marks, MyLevel.Off })
                {
                    BattleMyMen b = Book(level);
                    for (int i = 0; i < 200; i++) Field(b, true, Guard, Mine);
                    Check(b.Given != null && b.Given.Count == 0 && TakeTold(b).Count == 0 && (b.Since() ?? new List<string>()).Count == 0 && (b.Fell() ?? new List<string>()).Count == 0,
                          "battle-lieutenant.whose-men: at level " + level + " all formations are mine at first, and stay it as long as I say nothing (" + Whose(b) + ")");
                }
                BattleMyMen none = new BattleMyMen(MyLevel.Orders);
                MyPart p = Take(none, 10, Go("infantry"), "take all");
                Check(Empty(p) && none.Given.Count == 0, "battle-lieutenant.whose-men: before it is known which formations I command, none is given and none is ordered (" + Out(p) + "; " + Whose(none) + ")");
            }

            public void GivenByAWord()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Go("archers"));
                Check(p.Orders.Count == 1 && Same(p.Orders[0].Formation, "archers") && p.Refused.Count == 0 && Set(b.Given, "archers") && Stands(b, p, "archers"), "battle-lieutenant.whose-men: an order for the archers gives it the archers, and only these (" + Out(p) + "; " + Whose(b) + ")");
                p = Take(b, 20, "take cavalry");
                Check(Empty(p) && p.Refused.Count == 0 && Set(b.Given, "archers", "cavalry"), "battle-lieutenant.whose-men: \"take the cavalry\" gives it the cavalry and moves nobody (" + Out(p) + "; " + Whose(b) + ")");
                p = Take(b, 30, Go("archers", 90), Charge("cavalry"));
                Check(p.Orders.Count == 2 && p.Refused.Count == 0 && Set(b.Given, "archers", "cavalry") && Stands(b, p, "archers") && Stands(b, p, "cavalry"), "battle-lieutenant.whose-men: what it has it can order again (" + Out(p) + "; " + Whose(b) + ")");
                b = Book();
                p = Take(b, 10, "take all");
                Check(Empty(p) && Set(b.Given, NotGuards), "battle-lieutenant.guards: \"take them all\" gives it all but my bodyguards, and moves nobody (" + Out(p) + "; " + Whose(b) + ")");
                p = Take(b, 20, "take ALL ");
                Check(Set(b.Given, NotGuards), "battle-lieutenant.whose-men: said again, and in capitals, it stays so (" + Whose(b) + ")");
                b = Book();
                p = Take(b, 10, "take archers", Go("infantry"), Place("cavalry"));
                Check(p.Orders.Count == 2 && p.Orders.Any(o => Same(o.Formation, "infantry")) && p.Place.Count == 0 && p.Late.Count == 1 && Same(p.Late.Single().Formation, "cavalry") && Set(b.Given, "archers", "infantry", "cavalry"), "battle-lieutenant.whose-men: a word, an order and a place in one answer all count; in the fight the place is an order to go there (" + Out(p) + "; " + Whose(b) + ")");
            }

            public void AsAGuest()
            {
                BattleMyMen b = Book(MyLevel.Orders, true, null, "archers");
                MyPart p = Take(b, 10, Go("infantry"), Go("archers"), Move("infantry", "archers"), "take cavalry");
                Check(p.Orders.Count == 1 && Same(p.Orders[0].Formation, "archers") && p.Men.Count == 0 && Set(b.Given, "archers") && Names(p.Refused, "infantry") && Names(p.Refused, "cavalry"),
                      "battle-lieutenant.as-guest: in another lord's army it may have only the one formation I command there; the others are refused by name (" + Out(p) + "; " + Whose(b) + ")");
                b = Book(MyLevel.Orders, true, null, "archers");
                Take(b, 10, "take all");
                Check(Set(b.Given, "archers"), "battle-lieutenant.as-guest: \"take them all\" is that one, no more (" + Whose(b) + ")");
                b = Book();
                MyPart had = Take(b, 10, Go("archers"), Go("infantry"));
                Field(b, true, Guard, "infantry", "cavalry", Guard);
                p = Take(b, 20, Go("archers", 90));
                Check(!Has(p, "archers") && Set(b.Given, "infantry") && !Stands(b, had, "archers") && Stands(b, had, "infantry"), "battle-lieutenant.as-guest: a formation I no longer command is out of its reach at once, what still waits for its turn too (" + Out(p) + "; " + Whose(b) + ")");
            }

            /// <summary>What the part inside the game leans on: written orders to keep, and formations to let go of.</summary>
            public void WritesAndBack()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, "write my anvil", Written("archers"));
                Check(p.Write != null && p.Write.Count == 1 && p.Write[0].Key == "my anvil", "battle-lieutenant.goes-on: a written order of its own comes through (" + (p.Write == null ? "null" : Text(p.Write.Select(w => w.Key))) + ")");
                p = Take(b, 20, "back archers", "back cavalry");
                Check(p.Back != null && Set(p.Back, "archers"), "contract, whose men: what it had and gives back is named, so that it is let go of; what it never had isn't (" + Text(p.Back) + ")");
                p = Take(Book(MyLevel.Talk), 10, "write my anvil");
                Check(p.Write == null || p.Write.Count == 0, "battle-lieutenant.steps: at level talk no written order is kept either");
                // in another lord's army: his formations stand on the field too
                b = Book(MyLevel.Orders, true, null, "archers");
                p = Take(b, 10, Move("archers", "cavalry", 20));
                Check(p.Men.Count == 0 && Names(p.Refused, "cavalry") && b.Given.Count == 0, "battle-lieutenant.as-guest: my men can't be moved into a formation of his (" + Out(p) + "; " + Whose(b) + ")");
            }

            public void OddNames()
            {
                foreach (string odd in new[] { "their infantry", "reserves", "", " ", "archers 3", "all", "general", "me", "guards" })
                {
                    BattleMyMen b = Book();
                    MyPart p = Take(b, 10, Go(odd), Go("archers"));
                    Check(p.Orders.Count == 1 && Same(p.Orders[0].Formation, "archers") && Set(b.Given, "archers") && p.Refused.Count == 1 && (odd.Trim() == "" || Names(p.Refused, odd)), "battle-lieutenant.whose-men: an order for [" + odd + "], none of my formations, is refused by name; the archers' goes on (" + Out(p) + "; " + Whose(b) + ")");
                }
                BattleMyMen c = Book();
                MyPart q = Take(c, 10, Go(" Archers "), "take CAVALRY");
                Check(q.Orders.Count == 1 && Set(c.Given, "archers", "cavalry") && Stands(c, q, "archers"), "contract: names count without regard to capitals and to spaces at the ends (" + Out(q) + "; " + Whose(c) + ")");
                c.Hand(new[] { "ARCHERS " }, 20);
                Check(Set(c.Given, "cavalry") && !Stands(c, q, "archers"), "battle-lieutenant.my-hand: my hand too, whatever way the name is written (" + Whose(c) + ")");
                q = Take(c, 30, "take reserves", "take their cavalry");
                Check(Set(c.Given, "cavalry") && Names(q.Refused, "reserves") && Names(q.Refused, "their cavalry"), "battle-lieutenant.whose-men: it can't take what isn't mine (" + Out(q) + "; " + Whose(c) + ")");
            }

            public void MovesGive()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Move("archers 2", "archers"));
                Check(p.Men.Count == 1 && p.Refused.Count == 0 && Set(b.Given, "archers", "archers 2") && Stands(b, p, "archers") && Stands(b, p, "archers 2"), "contract, whose men: a move of men gives it both formations it names (" + Out(p) + "; " + Whose(b) + ")");
                b = Book();
                p = Take(b, 10, Move("infantry", "left wing", 60), Go("left wing", 30, -80));
                Field(b, true, Guard, Mine.Concat(new[] { "left wing" }).ToArray());
                Check(p.Men.Count == 1 && p.Orders.Count == 1 && Set(b.Given, "infantry", "left wing"), "contract, whose men: men sent into a new formation, and an order for it in the same answer, which counts because that one is of its own making (" + Out(p) + "; " + Whose(b) + ")");
                b = Book();
                p = Take(b, 10, Move("their infantry", "archers"), Move("reserves", "cavalry"));
                Check(p.Men.Count == 0 && b.Given.Count == 0 && p.Refused.Count == 2, "battle-lieutenant.whose-men: men who aren't mine can't be moved, and a move that isn't made gives nothing (" + Out(p) + "; " + Whose(b) + ")");
            }

            // ---------- my hand ----------

            public void HandEndsIt()
            {
                foreach (var (what, order) in new (string, Func<BattleOrder>)[]
                {
                    ("a march", () => Go("archers")), ("a charge", () => Charge("archers")), ("an order with a then", () => Then(Go("archers"), Charge("archers"))), ("a written order", () => Written("archers")), ("a word alone", null)
                })
                {
                    BattleMyMen b = Book();
                    MyPart p = order == null ? Take(b, 10, "take archers") : Take(b, 10, order());
                    bool had = Set(b.Given, "archers") && (order == null || Stands(b, p, "archers"));
                    TakeTold(b); b.Since();
                    b.Hand(new[] { "archers" }, 30);
                    List<string> given = b.Given;
                    List<MyTold> told = TakeTold(b);
                    List<string> since = b.Since() ?? new List<string>();
                    Check(had && given.Count == 0 && !Stands(b, p, "archers"), "battle-lieutenant.my-hand: it had the archers by " + what + "; I order them by hand, and that is over at once: they are mine (" + (had ? "" : "it never had them; ") + "given: " + Text(given) + ")");
                    Check(told.Count(t => t.Kind == "hand" && Same(t.Formation, "archers") && !string.IsNullOrWhiteSpace(t.Text)) == 1 && told.Count == 1 && Names(since, "archers") && TakeTold(b).Count == 0 && (b.Since() ?? new List<string>()).Count == 0,
                          "battle-lieutenant.my-hand: it is told so, and I read one line, once each (" + what + ": told " + Lines(told) + "; since: " + Text(since) + ")");
                    b.Hand(new[] { "archers" }, 31);
                    Check(b.Given.Count == 0 && TakeTold(b).Count == 0, "battle-lieutenant.my-hand: a second order by hand for what is mine already is no news");
                }
            }

            public void HandToAll()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Go("archers"), Go("infantry"), Written("cavalry"));
                b.Hand(null, 30);
                Check(b.Given.Count == 0 && NotGuards.All(n => !Stands(b, p, n)), "battle-lieutenant.my-hand: an order by hand to all formations at once counts for each of them (" + Whose(b) + ")");
                p = Take(b, 29, Mine.Select(n => (object)Go(n)).ToArray());
                Check(Empty(p) && b.Given.Count == 0, "battle-lieutenant.older-words: and older words move none of them, those it never had included (" + Out(p) + ")");
                b = Book();
                p = Take(b, 10, Go("archers"), Go("infantry"), Go("cavalry"));
                b.Hand(new[] { "archers", "cavalry" }, 30);
                Check(Set(b.Given, "infantry") && Stands(b, p, "infantry") && !Stands(b, p, "archers") && !Stands(b, p, "cavalry"), "battle-lieutenant.my-hand: an order by hand to two of them is over for these two (" + Whose(b) + ")");
                b = Book();
                p = Take(b, 10, Go("archers"));
                b.Hand(new string[0], 30);
                Check(Set(b.Given, "archers") && Stands(b, p, "archers") && TakeTold(b).Count == 0, "battle-lieutenant.my-hand: an order by hand to none of them changes nothing (" + Whose(b) + ")");
            }

            public void HandAndTheOthers()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Go("archers"), Go("infantry"));
                b.Hand(new[] { "cavalry" }, 30);
                Check(Set(b.Given, "archers", "infantry") && Stands(b, p, "archers") && Stands(b, p, "infantry") && TakeTold(b).Count == 0 && (b.Since() ?? new List<string>()).Count == 0, "battle-lieutenant.my-hand: a formation it never had, ordered by hand, changes nothing for the others and is no news (" + Whose(b) + ")");
                b.Hand(new[] { "archers 2" }, 31);
                Check(Set(b.Given, "archers", "infantry") && Stands(b, p, "archers"), "battle-lieutenant.my-hand: my hand on archers 2 is none on the archers (" + Whose(b) + ")");
                b.Hand(new[] { "their infantry", "reserves", null, "" }, 32);
                Check(Set(b.Given, "archers", "infantry"), "battle-lieutenant.my-hand: names it doesn't know do no harm (" + Whose(b) + ")");
            }

            /// <summary>Words went out, my hand came, the answer comes later: to the hundredth of a second.</summary>
            public void OlderWords()
            {
                foreach (var (words, hand, may) in new[] { (10.0, 30.0, false), (29.99, 30.0, false), (30.0, 30.0, false), (30.01, 30.0, true), (31.0, 30.0, true), (0.0, 0.0, false), (0.5, 0.0, true) })
                {
                    BattleMyMen b = Book();
                    b.Hand(new[] { "archers" }, hand);
                    MyPart p = TakeAt(b, words, Math.Max(words, hand) + 50, Says(Go("archers"), Go("infantry")));
                    bool archers = p.Orders.Any(o => Same(o.Formation, "archers")), infantry = p.Orders.Any(o => Same(o.Formation, "infantry"));
                    Check(archers == may && infantry && Set(b.Given, may ? new[] { "archers", "infantry" } : new[] { "infantry" }) && (may || Names(p.Refused, "archers") && Ticket(p, "archers") == null),
                          "battle-lieutenant.older-words: words of " + words.ToString(CultureInfo.InvariantCulture) + " s, my hand on the archers at " + hand.ToString(CultureInfo.InvariantCulture) + " s, the answer long after: the archers " + (may ? "go, the words are newer" : "stay mine, and it is said") + "; the infantry goes either way (" + Out(p) + "; " + Whose(b) + ")");
                }
            }

            public void OlderWordsNeverGiven()
            {
                foreach (var (what, parts) in new (string, object[])[]
                {
                    ("an order", new object[] { Go("archers") }), ("a written order", new object[] { Written("archers") }), ("\"take the archers\"", new object[] { "take archers" }), ("\"take them all\"", new object[] { "take all" }), ("an order with a then", new object[] { Then(Go("archers"), Charge("archers")) })
                })
                {
                    BattleMyMen b = Book();
                    b.Hand(new[] { "archers" }, 30);
                    MyPart p = Take(b, 20, parts);
                    Check(!Has(p, "archers") && !b.Given.Any(g => Same(g, "archers")), "battle-lieutenant.older-words: " + what + " from words older than my hand doesn't give it the archers (" + Out(p) + "; " + Whose(b) + ")");
                }
                BattleMyMen f = Book(MyLevel.Orders, false);
                f.Hand(new[] { "archers" }, 30);
                MyPart q = Take(f, 20, Place("archers"), Place("infantry"));
                Check(q.Place.Count == 1 && Same(q.Place[0].Formation, "infantry"), "battle-lieutenant.older-words: before the fight too: the archers I set down myself stay where I put them (" + Out(q) + ")");
                // the latest hand counts, and an earlier one told late doesn't undo it
                BattleMyMen late = Book();
                late.Hand(new[] { "archers" }, 30);
                late.Hand(new[] { "archers" }, 25);
                Check(Empty(Take(late, 28, Go("archers"))), "battle-lieutenant.older-words: my latest order by hand counts, in whatever order they are told");
            }

            public void HandAndMoves()
            {
                foreach (string mineAgain in new[] { "archers", "infantry" })
                {
                    string other = mineAgain == "archers" ? "infantry" : "archers";
                    BattleMyMen b = Book();
                    b.Hand(new[] { mineAgain }, 30);
                    MyPart p = Take(b, 20, Move("archers", "infantry", 30), Go("cavalry"));
                    Check(p.Men.Count == 0 && Names(p.Refused, mineAgain) && Set(b.Given, "cavalry"), "battle-lieutenant.older-words: my hand on the " + mineAgain + " after the words: men aren't moved from archers to infantry, neither is given by it, and the cavalry's order goes on (" + Out(p) + "; " + Whose(b) + ")");
                    b = Book();
                    p = Take(b, 10, Move("archers", "infantry", 30));
                    bool both = Stands(b, p, "archers") && Stands(b, p, "infantry");
                    b.Hand(new[] { mineAgain }, 30);
                    Check(both && !Stands(b, p, mineAgain) && Stands(b, p, other) && Set(b.Given, other), "battle-lieutenant.my-hand: a move of men under way is over for the " + mineAgain + " I ordered by hand; the " + other + " it keeps (" + (both ? "" : "it never stood; ") + Whose(b) + ")");
                }
            }

            /// <summary>The answer was taken, and its orders wait for their turn. My hand comes first.</summary>
            public void HandBeforeItsTurn()
            {
                BattleMyMen b = Book();
                MyPart first = Take(b, 10, Go("archers"), Go("infantry"));
                b.Hand(new[] { "archers" }, 16);
                MyPart second = Take(b, 20, Go("archers", 90));
                Check(!Stands(b, first, "archers") && Stands(b, second, "archers") && Stands(b, first, "infantry"), "battle-lieutenant.my-hand: an order that waited while I ordered by hand is over for good; newer words don't bring it back, only their own order stands (first " + Ticket(first, "archers") + ", second " + Ticket(second, "archers") + ")");
                b = Book();
                first = Take(b, 10, Go("archers"));
                int t = Ticket(first, "archers") ?? 0;
                string[] others = { "infantry", Guard, "reserves", null };
                Check(others.All(n => !b.Stands(n, t)), "battle-lieutenant.whose-men: the archers' ticket says nothing for a formation it was never given (stands for: " + Text(others.Where(n => b.Stands(n, t)).Select(n => n ?? "no name")) + "; ticket " + t + ")");
                Check(!b.Stands("archers", t + 1000), "contract, whose men: a ticket nobody was given stands for nothing");
            }

            public void NewWordsGiveBack()
            {
                BattleMyMen b = Book();
                Take(b, 10, Go("archers"));
                b.Hand(new[] { "archers" }, 30);
                MyPart p = Take(b, 31, Go("archers", 90));
                Check(p.Orders.Count == 1 && Set(b.Given, "archers") && Stands(b, p, "archers"), "battle-lieutenant.older-words: newer words of mine give the archers back to it (" + Out(p) + "; " + Whose(b) + ")");
                b.Hand(new[] { "archers" }, 40);
                Check(b.Given.Count == 0 && !Stands(b, p, "archers"), "battle-lieutenant.my-hand: and my hand takes them again, as often as I like (" + Whose(b) + ")");
            }

            // ---------- my bodyguards ----------

            public void Guards()
            {
                foreach (var (what, part) in new (string, object)[]
                {
                    ("an order", Go(Guard)), ("a charge", Charge(Guard)), ("a written order", Written(Guard)), ("an order with a then", Then(Go(Guard), Charge(Guard))), ("a word by name", "take " + Guard), ("an order in other letters", Go(" MY Guards "))
                })
                {
                    BattleMyMen b = Book();
                    MyPart p = Take(b, 10, part, Go("infantry"));
                    Check(!Has(p, Guard) && Set(b.Given, "infantry") && Names(p.Refused, "guards") && Ticket(p, Guard) == null, "battle-lieutenant.guards: my words didn't name my bodyguards: " + what + " for them is refused, and the infantry goes on (" + Out(p) + "; " + Whose(b) + ")");
                }
                BattleMyMen f = Book(MyLevel.Orders, false);
                MyPart q = Take(f, 10, Place(Guard), Place("infantry"));
                Check(q.Place.Count == 1 && Same(q.Place[0].Formation, "infantry") && Names(q.Refused, "guards"), "battle-lieutenant.guards: nor are they set down before the fight (" + Out(q) + ")");
                BattleMyMen all = Book();
                Take(all, 10, "take all");
                all.Changed(Guard, 20);
                Check(!all.Given.Any(g => Same(g, Guard)) && !(all.Fell() ?? new List<string>()).Any(g => Same(g, Guard)), "battle-lieutenant.guards: with all my formations given to it, the bodyguards are not among them, not even when I fall (" + Whose(all) + ")");
            }

            public void GuardsNamed()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, "guards", Go(Guard), Go("infantry"));
                Check(p.Orders.Count == 2 && p.Once.Any(o => Same(o, Guard)) && !p.Once.Any(o => Same(o, "infantry")) && Stands(b, p, Guard), "battle-lieutenant.guards: my words named them: the order is given, once (" + Out(p) + "; once: " + Text(p.Once) + ")");
                Check(!b.Given.Any(g => Same(g, Guard)) && Set(b.Given, "infantry"), "battle-lieutenant.guards: and they are mine again (" + Whose(b) + ")");
                p = Take(b, 20, Go(Guard, 90));
                Check(!Has(p, Guard) && Names(p.Refused, "guards"), "battle-lieutenant.guards: the next answer needs my word anew (" + Out(p) + ")");
                b = Book();
                p = Take(b, 10, "guards", "take " + Guard, "take all");
                Check(Set(b.Given, NotGuards) && Empty(p), "battle-lieutenant.guards: even then they aren't handed over for good, by name or with all the others (" + Whose(b) + ")");
                b = Book();
                p = Take(b, 10, "guards", Written(Guard));
                Check(!Has(p, Guard) && Names(p.Refused, "guards"), "contract, whose men: a written order goes on by itself, so they never get one (" + Out(p) + ")");
                b = Book();
                p = Take(b, 10, "guards", Then(Go(Guard), Charge(Guard)));
                Check(p.Orders.All(o => o.Then == null) && Names(p.Refused, "guards"), "contract, whose men: nor an order with a then (" + Out(p) + ")");
                b = Book();
                p = Take(b, 10, "guards", Go("archers"));
                Check(p.Orders.Count == 1 && !p.Once.Any() && Set(b.Given, "archers"), "battle-lieutenant.guards: naming them changes nothing for the others (" + Out(p) + "; once: " + Text(p.Once) + ")");
            }

            public void GuardsMoves()
            {
                foreach (bool named in new[] { false, true })
                    foreach (var (what, move) in new[] { ("men out of them", Move(Guard, "infantry", 5)), ("all of them", Move(Guard, "infantry")), ("men into them", Move("cavalry", Guard, 20)), ("the cavalry merged into them", Move("cavalry", " My guards")), ("their men into a new formation", Move(Guard, "escort", 10)) })
                    {
                        BattleMyMen b = Book();
                        MyPart p = named ? Take(b, 10, "guards", move) : Take(b, 10, move);
                        Check(p.Men.Count == 0 && b.Given.Count == 0 && Names(p.Refused, "guards"), "battle-lieutenant.guards: nobody is moved into their formation or out of it" + (named ? ", even when my words named them" : "") + ": " + what + " (" + Out(p) + "; " + Whose(b) + ")");
                    }
                BattleMyMen c = Book(MyLevel.Orders, true, null, NotGuards);
                Take(c, 10, "take all");
                Field(c, true, "cavalry", NotGuards);   // the formation they stand in is known only now
                MyPart q = Take(c, 20, Go("cavalry"), Move("infantry", "cavalry"));
                Check(Empty(q) && !c.Given.Any(g => Same(g, "cavalry")), "battle-lieutenant.guards: a formation that turns out to be my bodyguards' is mine from that look on, even if it was given before (" + Out(q) + "; " + Whose(c) + ")");
            }

            public void GuardsAndHand()
            {
                BattleMyMen b = Book();
                b.Hand(new[] { Guard }, 30);
                MyPart p = Take(b, 20, "guards", Go(Guard));
                Check(!Has(p, Guard), "battle-lieutenant.older-words: my hand on them counts here too: words from before it move them no more, even if they named them (" + Out(p) + ")");
                b = Book();
                p = Take(b, 10, "guards", Go(Guard));
                b.Hand(new[] { Guard }, 14);
                Check(!Stands(b, p, Guard), "battle-lieutenant.my-hand: and an order for them that waits for its turn is over");
                b = Book();
                p = Take(b, 10, "guards", Go(Guard));
                b.Hand(null, 14);
                Check(!Stands(b, p, Guard), "battle-lieutenant.my-hand: also when my hand was for all formations at once");
            }

            public void GuardsLeft()
            {
                BattleMyMen b = Book(MyLevel.Orders, true, null, NotGuards);
                MyPart p = Take(b, 10, "guards", Go("cavalry"), Move("infantry", "archers"));
                Check(p.Orders.Count == 1 && p.Men.Count == 1 && !p.Once.Any() && Set(b.Given, "cavalry", "infantry", "archers"), "battle-lieutenant.guards: without bodyguards on the field the word means nothing (" + Out(p) + "; " + Whose(b) + ")");
            }

            // ---------- what else ends it ----------

            public void OthersChange()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Go("archers"), Go("infantry"));
                TakeTold(b); b.Since();
                b.Changed("archers", 30);
                List<MyTold> told = TakeTold(b);
                Check(Set(b.Given, "infantry") && !Stands(b, p, "archers") && Stands(b, p, "infantry") && told.Count == 1 && Same(told[0].Formation, "archers") && !string.IsNullOrWhiteSpace(told[0].Text) && Names(b.Since(), "archers"),
                      "battle-lieutenant.others-change: another mod changes the archers' order: they are mine again, I am told, and so is it (" + Whose(b) + "; told " + Lines(told) + ")");
                for (int i = 0; i < 20; i++) { Field(b, true, Guard, Mine); b.Changed("archers", 31 + i); }
                Check(Set(b.Given, "infantry") && TakeTold(b).Count == 0, "battle-lieutenant.others-change: it isn't fought over, and I am told once (" + Whose(b) + ")");
                b.Changed("cavalry", 60);
                Check(TakeTold(b).Count == 0, "battle-lieutenant.others-change: a formation it never had is none of its business");
                p = Take(b, 80, Go("archers"));
                Check(p.Orders.Count == 1 && Set(b.Given, "infantry", "archers"), "battle-lieutenant.whose-men: new words of mine give them again (" + Whose(b) + ")");
            }

            public void GivesBack()
            {
                BattleMyMen b = Book();
                MyPart had = Take(b, 10, Go("archers"), Go("infantry"));
                TakeTold(b);
                MyPart p = Take(b, 20, "back archers");
                Check(Empty(p) && p.Refused.Count == 0 && Set(b.Given, "infantry") && !Stands(b, had, "archers"), "battle-lieutenant.whose-men: I want the archers back and have them; nobody is moved by it (" + Out(p) + "; " + Whose(b) + ")");
                b = Book();
                p = Take(b, 10, Go("archers"), "back archers");
                Check(p.Orders.Count == 1 && p.Once.Any(o => Same(o, "archers")) && Stands(b, p, "archers") && !b.Given.Any(), "contract, whose men: an order and give_back for the same: given once, then they are mine (" + Out(p) + "; " + Whose(b) + ")");
                b = Book();
                p = Take(b, 10, Written("archers"), "back archers");
                Check(!Has(p, "archers") && b.Given.Count == 0 && Names(p.Refused, "archers"), "contract, whose men: with a written order that can't be, because it needs them (" + Out(p) + "; " + Whose(b) + ")");
                b = Book();
                p = Take(b, 10, Then(Go("archers"), Charge("archers")), "back archers");
                Check(p.Orders.All(o => o.Then == null) && b.Given.Count == 0 && Names(p.Refused, "archers"), "contract, whose men: nor is there a then for men who are mine again (" + Out(p) + "; " + Whose(b) + ")");
                b = Book();
                p = Take(b, 10, "take archers", "back archers", "take cavalry");
                Check(Set(b.Given, "cavalry"), "contract, whose men: take and give_back for the same: they are mine (" + Whose(b) + ")");
                b = Book();
                Take(b, 10, Go("archers"));
                b.Hand(new[] { "infantry" }, 30);
                p = Take(b, 20, "back archers", "back infantry", "back reserves", "back " + Guard);
                Check(b.Given.Count == 0 && Empty(p), "battle-lieutenant.whose-men: giving back is never refused for being late, and what it never had stays mine (" + Out(p) + "; " + Whose(b) + ")");
            }

            public void PlacesOnlyBefore()
            {
                BattleMyMen b = Book(MyLevel.Orders, false);
                MyPart p = Take(b, 10, Place("archers"), Go("infantry"));
                Check(p.Place.Count == 1 && p.Orders.Count == 1 && Set(b.Given, "archers", "infantry") && Stands(b, p, "archers"), "battle-lieutenant.my-places: before the fight my word sets the archers down, and gives it them (" + Out(p) + "; " + Whose(b) + ")");
                b.Hand(new[] { "archers" }, 12);
                Check(Set(b.Given, "infantry") && !Stands(b, p, "archers"), "battle-lieutenant.my-hand: I move them myself while I place my men, and that counts (" + Whose(b) + ")");
                Field(b, true, Guard, Mine);
                p = Take(b, 40, Place("archers"), Go("cavalry"));
                Check(p.Place.Count == 0 && p.Orders.Count == 2 && Set(b.Given, "infantry", "archers", "cavalry"), "battle-lieutenant.my-places: once the fight has begun nobody is set down any more; the archers march there instead (" + Out(p) + "; " + Whose(b) + ")");
            }

            // ---------- a place that comes too late ----------

            private static BattleAnswer Says(string json) => BattleAnswers.Read(json.Replace('\'', '"'), mine: true);
            /// <summary>Where, which way, how wide and in which shape: all an order to go there can say.</summary>
            private static string How(BattleOrder o) => o == null ? "none" : Newtonsoft.Json.JsonConvert.SerializeObject(new { o.Formation, o.Do, o.At, o.Face, o.Width, o.Fit, o.Shape, Then = o.Then?.Do }, Newtonsoft.Json.Formatting.None);
            private static string Lates(MyPart p) => p.Late == null ? "null" : p.Late.Count == 0 ? "nobody" : string.Join(", ", p.Late.Select(o => o.Formation));

            /// <summary>In the fight a place is an order to go there, in all it says; before it, it is what it was.</summary>
            public void LatePlaces()
            {
                foreach (var (what, rest) in new[]
                {
                    ("a point", "'at': [30, -12]"), ("a spot by its name", "'at': 'spot 2'"), ("behind a formation", "'at': {'behind': 'infantry', 'by': 30}"), ("with a facing, a width and a shape", "'at': [30, -12], 'face': [0, 1], 'width': 55, 'shape': 'loose'"),
                    ("facing the enemy, as wide as the place", "'at': 'spot 2', 'face': 'enemy', 'width': 'fit', 'shape': 'shield wall'")
                })
                {
                    BattleAnswer a = Says("{'say': 'yes', 'place': [{'formation': 'archers', " + rest + "}]}"), same = Says("{'say': 'yes', 'orders': [{'formation': 'archers', 'do': 'go', " + rest + "}]}");
                    Check(a.Place.Count == 1 && same.Orders.Count == 1, "this check's own answers are read: " + what + " (" + Text(a.Faults.Concat(same.Faults)) + ")");
                    BattleMyMen b = Book();
                    MyPart p = TakeAt(b, 10, 15, a);
                    Check(p.Place.Count == 0 && p.Orders.Count == 1 && How(p.Orders[0]) == How(same.Orders[0]), "battle-lieutenant.place-late: the fight has begun: a place, " + what + ", comes out as an order to go there, with all it says (" + How(p.Orders.FirstOrDefault()) + ")");
                    Check(p.Late != null && p.Late.Count == 1 && p.Orders.Count == 1 && p.Late.Contains(p.Orders[0]), "contract, whose men 7: and stands among the late ones, " + what + " (" + Lates(p) + ")");
                    Check(p.Refused.Count == 0 && Set(b.Given, "archers") && Stands(b, p, "archers"), "battle-lieutenant.place-late: nothing is refused, and it has the archers now, " + what + " (" + Out(p) + "; " + Whose(b) + ")");
                    BattleMyMen f = Book(MyLevel.Orders, false);
                    p = TakeAt(f, 10, 15, Says("{'say': 'yes', 'place': [{'formation': 'archers', " + rest + "}]}"));
                    Check(p.Place.Count == 1 && p.Orders.Count == 0 && (p.Late == null || p.Late.Count == 0), "contract, whose men 7: before the fight it is a place as ever, " + what + " (" + Out(p) + "; late " + Lates(p) + ")");
                }
                // several, and the answer's own orders after them
                BattleMyMen m = Book();
                MyPart q = Take(m, 10, Go("cavalry"), Place("archers"), Charge("archers 2"), Place("infantry"));
                Check(q.Orders.Select(o => o.Formation).SequenceEqual(new[] { "archers", "infantry", "cavalry", "archers 2" }) && q.Late.Count == 2 && q.Late.All(o => o.Do == "go" && (Same(o.Formation, "archers") || Same(o.Formation, "infantry"))), "contract, whose men 7: the marches come before the answer's own orders, and only they are late ones (" + Out(q) + "; late " + Lates(q) + ")");
                Check(q.Place.Count == 0 && q.Refused.Count == 0 && Set(m.Given, NotGuards), "battle-lieutenant.nothing-dropped: nothing of it is lost (" + Out(q) + "; " + Whose(m) + ")");
            }

            /// <summary>A place and an order for the same men in one late answer: the order counts.</summary>
            public void LatePlaceAndOrder()
            {
                BattleMyMen b = Book();
                MyPart p = TakeAt(b, 10, 15, Says("{'say': 'yes', 'place': [{'formation': 'archers', 'at': 'spot 2'}, {'formation': 'infantry', 'at': [30, -12]}], 'orders': [{'formation': 'archers', 'do': 'charge', 'target': 'their archers'}]}"));
                Check(p.Orders.Count == 2 && p.Orders.Count(o => Same(o.Formation, "archers")) == 1 && p.Orders.Single(o => Same(o.Formation, "archers")).Do == "charge" && p.Late.Count == 1 && p.Late.Single().Formation == "infantry", "battle-lieutenant.place-or-order: a place and an order for the archers, both late: the order counts, and the infantry marches (" + Out(p) + "; late " + Lates(p) + ")");
                Check(p.Refused.Count == 1 && p.Refused[0].TrimEnd('.') == "archers: placed at spot 2: left out, the fight has begun, and the order for it in the same answer counts", "battle-lieutenant.place-or-order: and I am told so, word for word (" + Text(p.Refused) + ")");
                b = Book();
                p = TakeAt(b, 10, 15, Says("{'say': 'yes', 'place': [{'formation': 'Archers', 'at': [30.5, -12]}], 'orders': [{'formation': 'archers', 'do': 'rules', 'order': 'hold a place', 'at': [40, 0]}]}"));
                Check(p.Orders.Count == 1 && p.Orders[0].Do == "rules" && p.Late.Count == 0 && p.Refused.Count == 1 && System.Text.RegularExpressions.Regex.IsMatch(p.Refused[0], @"^archers: placed at \[3[01](\.5)?, -12\]: left out", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "battle-lieutenant.place-or-order: a written order counts as well, and a name in other letters is the same formation (" + Out(p) + "; " + Text(p.Refused) + ")");
                // before the fight both hold: the place now, the order as it begins
                BattleMyMen f = Book(MyLevel.Orders, false);
                p = Take(f, 10, Place("archers"), Charge("archers"));
                Check(p.Place.Count == 1 && p.Orders.Count == 1 && p.Refused.Count == 0, "contract, whose men 7: before the fight both stand: set down now, and the charge as it begins (" + Out(p) + ")");
            }

            /// <summary>All that holds for an order holds for it: my hand since those words, a stop, a later hand.</summary>
            public void LatePlaceAndMyHand()
            {
                foreach (double hand in new[] { 5.0, 10, 12 })
                {
                    BattleMyMen b = Book();
                    b.Hand(new[] { "archers" }, hand);
                    MyPart p = Take(b, 10, Place("archers"), Place("infantry"));
                    bool may = hand < 10;
                    Check(Has(p, "archers") == may && Has(p, "infantry") && Names(p.Refused, "archers") == !may && Set(b.Given, may ? new[] { "archers", "infantry" } : new[] { "infantry" }), "battle-lieutenant.place-late: I sent my words at 10 s and ordered the archers by hand at " + N1(hand) + " s: "
                        + (may ? "the words are newer, they march" : "they don't march there, and I am told") + " (" + Out(p) + "; " + Whose(b) + ")");
                }
                BattleMyMen c = Book();
                MyPart q = Take(c, 10, Place("archers"));
                c.Hand(new[] { "archers" }, 20);
                Check(!Stands(c, q, "archers") && c.Given.Count == 0, "battle-lieutenant.my-hand: I order them by hand before the march is given: it is over (" + Whose(c) + ")");
                c = Book();
                Stop(c, "you said stop", 20);
                q = Take(c, 15, Place("archers"));
                Check(Empty(q) && c.Given.Count == 0, "battle-lieutenant.stop: a stop since those words, and the late place moves nobody (" + Out(q) + ")");
                c = Book();
                c.Decided();
                q = Take(c, 15, Place("archers"));
                Check(Empty(q) && q.Refused.Count > 0, "battle-lieutenant.decided: nor after the battle is decided, and it is said (" + Out(q) + ")");
            }
            private static string N1(double d) => d.ToString("0.#", CultureInfo.InvariantCulture);

            public void LatePlaceOfGuards()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Place(Guard), Place("infantry"));
                Check(!Has(p, Guard) && Names(p.Refused, "guards") && Has(p, "infantry"), "battle-lieutenant.guards: my words didn't name my bodyguards: a late place for them is refused like an order (" + Out(p) + ")");
                b = Book();
                p = Take(b, 10, Place(Guard), "guards");
                Check(p.Orders.Count == 1 && Same(p.Orders[0].Formation, Guard) && p.Once.Any(x => Same(x, Guard)) && p.Late.Count == 1, "battle-lieutenant.guards: my words named them: they march there once, and are mine again (" + Out(p) + "; once " + Text(p.Once) + "; late " + Lates(p) + ")");
                b = Book();
                p = Take(b, 10, Place("archers"), "back archers");
                Check(p.Orders.Count == 1 && p.Once.Any(x => Same(x, "archers")) && b.Given.All(g => !Same(g, "archers")), "contract, whose men 5: with give_back in the same answer the march is given once, and then they are mine (" + Out(p) + "; once " + Text(p.Once) + "; " + Whose(b) + ")");
            }

            public void LatePlacesElse()
            {
                // an engine is never placed in the fight
                BattleMyMen b = Book();
                MyPart p = TakeAt(b, 10, 15, Read("{'say': 'yes', 'place': [{'formation': 'catapult 1', 'at': 'left wall'}, {'formation': 'archers', 'at': [30, -12]}]}"));
                Check(p.Orders.Count == 1 && Same(p.Orders[0].Formation, "archers") && Names(p.Refused, "catapult 1"), "battle-lieutenant.place-late: an engine's place is refused in the fight, by its name, and the archers march (" + Out(p) + "; " + Text(p.Refused) + ")");
                b = Book();
                p = Take(b, 10, Place("the seventh host"));
                Check(Empty(p) && Names(p.Refused, "seventh host"), "battle-lieutenant.nothing-dropped: a place for a formation I don't have moves nobody, and is named (" + Out(p) + ")");
                foreach (MyLevel level in new[] { MyLevel.Talk, MyLevel.Marks, MyLevel.Off })
                {
                    b = Book(level);
                    p = Take(b, 10, Place("archers"));
                    Check(Empty(p) && b.Given.Count == 0 && Names(p.Refused, "archers"), "contract, whose men 6: at the level " + level + " a late place moves nobody, and comes back (" + Out(p) + ")");
                }
            }

            /// <summary>At talk it answers and shows, and orders nothing.</summary>
            public void BelowOrders()
            {
                foreach (MyLevel level in new[] { MyLevel.Off, MyLevel.Marks, MyLevel.Talk })
                    foreach (bool fight in new[] { false, true })
                    {
                        BattleMyMen b = Book(level, fight);
                        MyPart p = Take(b, 10, Go("archers"), Written("infantry"), Move("archers 2", "archers"), Place("cavalry"), "take all", "take cavalry", "guards", Go(Guard), "write my anvil", TellOf("battle_seconds > 5", "five seconds"));
                        Check(Empty(p) && b.Given.Count == 0 && p.Tickets.Count == 0 && p.Once.Count == 0, "battle-lieutenant.steps: at level " + level + (fight ? ", in the fight" : ", before the fight") + " nothing at all is ordered, placed, moved or given (" + Out(p) + "; " + Whose(b) + ")");
                        if (level != MyLevel.Talk) continue;
                        Check(new[] { "archers", "infantry", "cavalry", "guards", "my anvil" }.All(n => Names(p.Refused, n)) && p.Refused.Count >= 6, "contract, whose men: and each part comes back by its name (" + Text(p.Refused) + ")");
                        Check(p.Tell.Count == 1, "contract, whose men: what I want to be told of works there, for it moves nobody (" + p.Tell.Count + ")");
                    }
            }

            public void StopEndsAll()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Go("archers"), Written("infantry"), Move("archers 2", "cavalry", 20));
                bool had = b.Given.Count == 4;
                TakeTold(b); b.Since();
                Stop(b, "I pressed the key", 30);
                List<MyTold> told = TakeTold(b);
                Check(had && b.Given.Count == 0 && NotGuards.All(n => !Stands(b, p, n)), "battle-lieutenant.stop: one word or key ends all its orders at once, and all formations are mine (" + Whose(b) + ")");
                Check(told.Count(t => t.Kind == "stopped") == 1 && told.All(t => t.Kind == "stopped") && TakeTold(b).Count == 0, "battle-lieutenant.our-error: a line says so, one and not one for each formation (told " + Lines(told) + ")");
                p = Take(b, 40, Go("archers"));
                Check(p.Orders.Count == 1 && Set(b.Given, "archers") && Stands(b, p, "archers"), "battle-lieutenant.stop: with newer words of mine it goes on (" + Out(p) + "; " + Whose(b) + ")");
                b = Book();
                Stop(b, "nothing to stop", 30);
                Check(b.Given.Count == 0 && TakeTold(b).All(t => t.Kind == "stopped"), "battle-lieutenant.stop: with nothing given a stop does no harm");
            }

            /// <summary>I write, I press the key, and the answer to what I wrote before comes afterwards.</summary>
            public void OldAnswerAfterStop()
            {
                foreach (var (words, may) in new[] { (20.0, false), (30.0, false), (30.5, true) })
                {
                    BattleMyMen b = Book();
                    Take(b, 10, Go("archers"));
                    Stop(b, "I pressed the key", 30);
                    MyPart p = TakeAt(b, words, 45, Says(Go("archers"), Go("cavalry"), "take infantry", Move("archers 2", "infantry")));
                    Check(may ? p.Orders.Count == 2 && p.Men.Count == 1 : Empty(p) && b.Given.Count == 0, "battle-lieutenant.stop: stopped at 30 s; the answer to words of " + words.ToString(CultureInfo.InvariantCulture) + " s comes at 45 s: " + (may ? "these are newer, it is carried out" : "it moves nobody any more, not even a formation it never had") + " (" + Out(p) + "; " + Whose(b) + ")");
                }
            }

            public void Decided()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Go("archers"), Written("infantry"));
                b.Decided();
                Check(b.Given.Count == 0 && !Stands(b, p, "archers") && !Stands(b, p, "infantry") && (b.Fell() ?? new List<string>()).Count == 0, "battle-lieutenant.decided: the battle is decided: its formations are mine again (" + Whose(b) + ")");
                p = Take(b, 40, Go("archers"), "take all", Move("archers", "infantry"), "guards", Go(Guard), TellOf("battle_seconds > 5", "five seconds"));
                Check(Empty(p) && b.Given.Count == 0 && p.Tell.Count == 0, "battle-lieutenant.decided: it gives no more orders, whatever I say (" + Out(p) + "; " + Whose(b) + ")");
                Field(b, true, Guard, Mine);
                p = Take(b, 50, Go("archers"));
                Check(Empty(p) && b.Given.Count == 0, "battle-lieutenant.decided: and it stays so (" + Out(p) + ")");
            }

            public void Falls()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Go("archers"), Written("infantry"));
                List<string> back = b.Fell() ?? new List<string>();
                Check(Set(back, "archers", "infantry") && Set(b.Given, "archers", "infantry") && Stands(b, p, "archers") && Stands(b, p, "infantry"), "battle-lieutenant.i-fall: just the formations it has are taken back from the game's AI, and their orders go on (taken back: " + Text(back) + "; " + Whose(b) + ")");
                p = Take(b, 30, Go("cavalry"));
                Check(p.Orders.Count == 1 && Set(b.Given, "archers", "infantry", "cavalry"), "contract, whose men: afterwards new words of mine may still give it others (" + Whose(b) + ")");
                b = Book();
                Take(b, 10, Go("archers"));
                b.Hand(new[] { "archers" }, 20);
                Check((b.Fell() ?? new List<string>()).Count == 0, "battle-lieutenant.i-fall: what my hand took back before I fell isn't taken from the AI");
                b = Book();
                MyPart guards = Take(b, 10, "guards", Go(Guard));
                Check((b.Fell() ?? new List<string>()).Count == 0, "battle-lieutenant.i-fall: nor are my bodyguards, whom it ordered once");
                b = Book(MyLevel.Talk);
                Take(b, 10, Go("archers"), "take all");
                Check((b.Fell() ?? new List<string>()).Count == 0, "battle-lieutenant.steps: at level talk nothing is taken from the AI when I fall");
            }

            public void GoneOnes()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Go("archers"), Go("infantry"));
                b.Gone("archers");
                Field(b, true, Guard, "infantry", "archers 2", "cavalry", Guard);
                Check(Set(b.Given, "infantry") && !Stands(b, p, "archers"), "contract, whose men: a formation that is gone is no longer given (" + Whose(b) + ")");
            }

            /// <summary>An order that was to be given once has been given.</summary>
            public void Done()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, "guards", Go(Guard), Go("archers"), "back archers", Go("infantry"));
                bool stood = Stands(b, p, Guard) && Stands(b, p, "archers");
                b.Done(Guard, Ticket(p, Guard) ?? 0); b.Done("Archers ", Ticket(p, "archers") ?? 0);
                Check(stood && !Stands(b, p, Guard) && !Stands(b, p, "archers") && Stands(b, p, "infantry") && Set(b.Given, "infantry"), "battle-lieutenant.guards: once their order is given it is over, and can't be given a second time (" + Whose(b) + ")");
                b.Done("reserves", 1); b.Done(null, 1); b.Done("infantry", 9999);
                Check(Set(b.Given, "infantry") && Stands(b, p, "infantry"), "contract, whose men: names and tickets nobody knows do no harm (" + Whose(b) + ")");
                // two of them wait for the fight to begin
                b = Book(MyLevel.Orders, false);
                MyPart first = Take(b, 10, "guards", Go(Guard)), second = Take(b, 20, "guards", Go(Guard, 90));
                bool both = Stands(b, first, Guard) && Stands(b, second, Guard) && Ticket(first, Guard) != Ticket(second, Guard);
                b.Done(Guard, Ticket(first, Guard) ?? 0);
                Check(both && !Stands(b, first, Guard) && Stands(b, second, Guard), "contract, whose men: two orders to be given once are two: when the first is given the second still stands (" + Ticket(first, Guard) + ", " + Ticket(second, Guard) + ")");
            }

            public void NoAnswer()
            {
                BattleMyMen b = Book();
                MyPart p = Take(b, 10, Go("archers"), Written("infantry"));
                TakeTold(b); b.Since();
                for (int i = 0; i < 2000; i++) Field(b, true, Guard, Mine);
                Check(Set(b.Given, "archers", "infantry") && Stands(b, p, "archers") && Stands(b, p, "infantry") && TakeTold(b).Count == 0, "battle-lieutenant.no-answer: a thousand seconds without an answer: its formations keep the orders they have, and nobody says a word (" + Whose(b) + ")");
            }

            /// <summary>The book lets through or refuses. It changes no order.</summary>
            public void Untouched()
            {
                BattleOrder full = Then(new BattleOrder { Formation = "archers", Do = "go", At = new BattleSpot { Name = "spot 2" }, Face = new BattleFacing { Word = "enemy" }, Width = 46, Shape = "loose", Shoot = false, Ride = "free", Why = "to see them" }, new BattleOrder { Do = "charge", Target = "their infantry" });
                MyPart p = Take(Book(), 10, full);
                BattleOrder o = p.Orders.FirstOrDefault();
                Check(o != null && o.Do == "go" && o.At?.Name == "spot 2" && o.Face?.Word == "enemy" && o.Width == 46 && o.Shape == "loose" && o.Shoot == false && o.Ride == "free" && o.Then?.Do == "charge" && o.Then.Target == "their infantry", "contract, whose men: an order that may be carried out comes out as it went in (" + Out(p) + ")");
                p = Take(Book(), 10, Go("archers"));
                o = p.Orders.FirstOrDefault();
                Check(o != null && o.Shoot == null && o.Ride == null && o.Width == null && o.Shape == null && o.Face == null && o.Then == null, "battle-lieutenant.no-ai: and nothing I didn't say is added: not how they shoot, ride or stand");
                MyPart two = Take(Book(), 10, Go("archers"), Go("infantry"), Go("cavalry"));
                Check(two.Orders.Select(x => x.Formation).SequenceEqual(new[] { "archers", "infantry", "cavalry" }), "contract, whose men: several come out in the order in which they were given (" + Out(two) + ")");
            }

            public void EmptyAnswers()
            {
                BattleMyMen b = Book();
                MyPart had = Take(b, 10, Go("archers"));
                foreach (BattleAnswer a in new[] { null, new BattleAnswer(), Says(), BattleAnswers.Read("{\"say\": \"three hundred of them, by the hill\"}", mine: true), BattleAnswers.Read("nothing to read", mine: true) })
                {
                    MyPart p = TakeAt(b, 20, 25, a);
                    Check(Empty(p) && Set(b.Given, "archers") && Stands(b, had, "archers"), "battle-lieutenant.does-what-i-say: an answer that only speaks moves nobody and ends nothing (" + Out(p) + "; " + Whose(b) + ")");
                }
            }

            /// <summary>
            /// Four thousand battles made up by chance: words, answers that come late and out of turn, my hand, the game's changes, stops. After each step the few things that must always hold are looked at. Mine is a second book
            /// kept beside the real one, by the plainest reading of the entries.
            /// </summary>
            public void LongPlays()
            {
                var wrong = new Dictionary<string, string>();
                int steps = 0, orders = 0, refused = 0;
                for (int seed = 1; seed <= 4000; seed++)
                {
                    var r = new Random(seed);
                    BattleMyMen b = Book();
                    double t = 0;
                    var given = new HashSet<string>();
                    var hand = NotGuards.Concat(new[] { Guard }).ToDictionary(n => n, n => -1.0);
                    var waiting = new List<(double at, object[] parts)>();
                    var open = new List<(string name, int ticket)>();   // tickets that must still stand
                    var dead = new List<(string name, int ticket)>();
                    var play = new List<string>();
                    void Wrong(string id, string what) { if (!wrong.ContainsKey(id)) wrong[id] = what + " (battle " + seed + ": " + string.Join("; ", play.Skip(Math.Max(0, play.Count - 8))) + "; " + Whose(b) + ")"; }
                    void Over(IEnumerable<string> names) { foreach (string n in names) { given.Remove(n); foreach (var o in open.Where(o => o.name == n)) dead.Add(o); open.RemoveAll(o => o.name == n); } }
                    for (int step = 0; step < 25; step++, steps++)
                    {
                        t += r.Next(1, 5);
                        int what = r.Next(10);
                        if (what < 3)   // I write
                        {
                            var parts = new List<object>();
                            for (int k = r.Next(1, 4); k > 0; k--)
                            {
                                string n = Mine[r.Next(Mine.Length)], m = Mine[r.Next(Mine.Length)];
                                int kind = r.Next(6);
                                parts.Add(kind == 0 ? "take " + n : kind == 1 ? "take all" : kind == 2 && n != m ? Move(n, m, 10) : kind == 3 ? Written(n) : (object)Go(n));
                            }
                            waiting.Add((t, parts.ToArray()));
                            play.Add(t + " words");
                        }
                        else if (what < 6 && waiting.Count > 0)   // an answer comes, not always the oldest
                        {
                            int i = r.Next(waiting.Count);
                            var (at, parts) = waiting[i];
                            waiting.RemoveAt(i);
                            MyPart p = TakeAt(b, at, t, Says(parts));
                            play.Add(t + " answer to " + at + ": " + string.Join(", ", parts.Select(x => x is BattleOrder o ? o.Do + " " + o.Formation : x is BattleMove m ? m.From + " to " + m.To : x)));
                            foreach (object part in parts)
                            {
                                string[] who = part is BattleOrder o ? new[] { o.Formation } : part is BattleMove m ? new[] { m.From, m.To } : part as string == "take all" ? NotGuards.Where(n => hand[n] < at).ToArray() : new[] { ((string)part).Substring(5) };
                                bool may = who.All(n => n != Guard && hand[n] < at);
                                if (part is BattleOrder ord) { bool came = p.Orders.Contains(ord) || p.Orders.Any(x => Same(x.Formation, ord.Formation) && x.Do == ord.Do); if (came) orders++; else refused++; if (came != may) Wrong(who[0] == Guard ? "battle-lieutenant.guards" : "battle-lieutenant.older-words", "an order for " + who[0] + (came ? " came out" : " was refused")); }
                                if (part is BattleMove mv && p.Men.Any(x => Same(x.From, mv.From) && Same(x.To, mv.To)) != may) Wrong(who.Contains(Guard) ? "battle-lieutenant.guards" : "battle-lieutenant.older-words", "a move from " + who[0] + " to " + who[1] + (may ? " was refused" : " was made"));
                                if (may) foreach (string n in who) given.Add(n);
                            }
                            foreach (KeyValuePair<string, int> k in p.Tickets) open.Add((Mine.First(n => Same(n, k.Key)), k.Value));
                        }
                        else if (what < 8)   // my hand
                        {
                            string[] names = r.Next(5) == 0 ? null : Mine.Where(n => r.Next(3) == 0).ToArray();
                            b.Hand(names, t);
                            play.Add(t + " my hand: " + (names == null ? "all" : string.Join(", ", names)));
                            foreach (string n in names ?? Mine) hand[n] = t;
                            Over(names ?? Mine);
                        }
                        else if (what == 8) { string n = NotGuards[r.Next(4)]; b.Changed(n, t); play.Add(t + " another mod: " + n); if (given.Contains(n)) Over(new[] { n }); }
                        else if (r.Next(4) == 0) { Stop(b, "a key", t); play.Add(t + " stop"); foreach (string n in Mine) hand[n] = t; Over(Mine); }
                        Field(b, true, Guard, Mine);
                        if (!Set(b.Given, given.ToArray())) { Wrong("battle-lieutenant.whose-men", "it should have " + Text(given)); given = new HashSet<string>(b.Given.Select(g => Mine.FirstOrDefault(n => Same(n, g)) ?? g)); }
                        foreach (var d in dead) if (b.Stands(d.name, d.ticket)) { Wrong("battle-lieutenant.my-hand", "an order for " + d.name + " that was over stands again"); break; }
                    }
                }
                foreach (string id in new[] { "battle-lieutenant.whose-men", "battle-lieutenant.my-hand", "battle-lieutenant.older-words", "battle-lieutenant.guards" })
                    Check(!wrong.ContainsKey(id) && orders > 2000 && refused > 2000, id + ": it holds in four thousand battles made up by chance, " + steps + " steps, " + orders + " orders that came out and " + refused + " that didn't" + (wrong.TryGetValue(id, out string w) ? ": " + w : ""));
            }

            // ---------- reading an answer ----------

            private static BattleAnswer Read(string json, bool mine = true)
            {
                json = json.Replace('\'', '"').Replace("~", "\\\"");   // ~: a quotation mark inside a text
                BattleAnswer a = mine ? BattleAnswers.Read(json, mine: true) : BattleAnswers.Read(json);
                if (a == null) { Check(false, "contract: an answer is never null (" + json + ")"); a = new BattleAnswer(); }
                return a;
            }
            private static string Listed(List<string> l) => l == null ? "" : string.Join("|", l);

            public void Answers()
            {
                BattleAnswer a = Read("{'take': ['archers', 'cavalry'], 'give_back': ['infantry'], 'guards': true, 'tell': [{'when': 'men(~archers~) < 40', 'say': 'half of them are gone'}], 'say': 'yes', 'orders': [{'formation': 'archers', 'do': 'stop'}]}");
                Check(Listed(a.Take) == "archers|cavalry" && Listed(a.GiveBack) == "infantry" && a.Guards && a.Tell?.Count == 1 && a.Tell[0].Say == "half of them are gone" && a.Tell[0].Text != null && a.Tell[0].When != null && a.Orders.Count == 1 && a.Faults.Count == 0,
                      "contract, an answer: take, give_back, guards and tell are read beside the orders (" + Listed(a.Take) + "; " + Listed(a.GiveBack) + "; " + a.Guards + "; " + a.Tell?.Count + "; faults: " + Text(a.Faults) + ")");
                a = Read("{'take': 'archers', 'give_back': 'infantry', 'tell': {'when': 'battle_seconds > 60', 'say': 'a minute'}}");
                Check(Listed(a.Take) == "archers" && Listed(a.GiveBack) == "infantry" && a.Tell?.Count == 1 && !a.Guards && a.Faults.Count == 0, "contract, an answer: one where a list is expected is a list of one (" + Listed(a.Take) + "; " + Listed(a.GiveBack) + "; " + a.Tell?.Count + "; faults: " + Text(a.Faults) + ")");
                a = Read("{'say': 'I see them'}");
                Check(Listed(a.Take) == "" && Listed(a.GiveBack) == "" && !a.Guards && (a.Tell == null || a.Tell.Count == 0) && a.Faults.Count == 0, "battle-lieutenant.guards: what isn't said isn't there: no formation, no guards, no fault (faults: " + Text(a.Faults) + ")");
                foreach (string guards in new[] { "false", "null", "0", "'false'", "[]", "{}", "'no'", "''", "[false]" })
                {
                    a = Read("{'guards': " + guards + ", 'orders': [{'formation': 'my guards', 'do': 'stop'}]}");
                    Check(!a.Guards && a.Orders.Count == 1, "battle-lieutenant.guards: \"guards\": " + guards + " is no word for my bodyguards");
                }
                a = Read("{'tell': [{'when': 'wombats > 3', 'say': 'wombats'}, {'when': 'men(~archers~) < 40', 'say': 'few'}, {'say': 'no condition'}, {'when': 'enemies > 2'}, 7], 'orders': [{'formation': 'archers', 'do': 'stop'}]}");
                Check(a.Tell?.Count == 1 && a.Tell[0].Say == "few" && a.Orders.Count == 1 && a.Faults.Count == 4 && Names(a.Faults, "wombats"), "contract, an answer: a condition that can't be read is dropped with a fault that names what is wrong; the rest counts (" + a.Tell?.Count + " read; faults: " + Text(a.Faults) + ")");
                foreach (string odd in new[] { "{'take': 5}", "{'take': [5, null, {}]}", "{'give_back': {}}", "{'tell': 'soon'}", "{'tell': [null]}", "{'take': null, 'give_back': null, 'tell': null}", "[]", "", "{'take': ['archers'", "{'take': [['archers']]}" })
                {
                    BattleAnswer o = Read(odd);
                    MyPart p = TakeAt(Book(), 10, 15, o);
                    Check(Empty(p), "contract, an answer: " + (odd == "" ? "nothing" : odd) + " throws nothing and moves nobody (" + Out(p) + ")");
                }
            }

            /// <summary>The enemy's agent reads its answers as it always did.</summary>
            public void AnswersOfTheEnemy()
            {
                const string plain = "{'men': [{'from': 'infantry', 'to': 'left wing', 'men': 20}], 'orders': [{'formation': 'infantry', 'do': 'charge'}, {'formation': 'archers', 'do': 'fly'}], 'write': [{'name': 'anvil', 'definition': {}}]";
                BattleAnswer before = Read(plain + "}", false), a = Read(plain + ", 'take': ['all'], 'give_back': ['infantry'], 'guards': true, 'tell': [{'when': 'wombats', 'say': 'x'}], 'keep': ['anvil'], 'say': 'now', 'mark': ['spot 1'], 'note': ['he likes archers'], 'war': 'none'}", false);
                Check(Listed(a.Take) == "" && Listed(a.GiveBack) == "" && !a.Guards && (a.Tell == null || a.Tell.Count == 0), "battle-lieutenant.one-set: in an answer of the enemy's agent my lieutenant's fields mean nothing");
                Check(a.Men.Count == before.Men.Count && a.Orders.Count == before.Orders.Count && a.Write.Count == before.Write.Count && Text(a.Faults) == Text(before.Faults) && a.Leads == before.Leads, "battle-lieutenant.one-set: nor do they make a fault or change anything else of it (faults: " + Text(a.Faults) + ")");
                BattleAnswer mine = Read(plain + "}");
                Check(mine.Men.Count == before.Men.Count && mine.Orders.Count == before.Orders.Count && mine.Write.Count == before.Write.Count && Text(mine.Faults) == Text(before.Faults), "battle-lieutenant.one-set: what both write is read the same for both (faults: " + Text(mine.Faults) + ")");
            }

            // ---------- what I want to be told of ----------

            private static List<string> Look(BattleWatch w, BattleMoment m) => w.Look(m) ?? new List<string>();
            private static BattleMoment At(double t, Action<BattleMoment> change = null) { BattleMoment m = Now(t); change?.Invoke(m); return m; }
            private static BattleFormation Of(BattleMoment m, string name) => m.Own.Concat(m.Theirs).First(f => f.Name == name);

            public void Told()
            {
                var w = new BattleWatch();
                w.Add(TellOf("distance(\"their cavalry\", \"archers\") < 120", "their riders are close to the archers"), 10);
                bool quiet = Look(w, At(11)).Count == 0 && Look(w, At(12)).Count == 0;
                List<string> now = Look(w, At(13, m => Of(m, "their cavalry").At = new[] { 60.0, 10 }));
                Check(quiet && now.Count == 1 && now[0] == "their riders are close to the archers", "battle-lieutenant.tell-me: their riders come near the archers, and I am told at that look, in the words agreed (" + (quiet ? "" : "told too early; ") + Text(now) + ")");
                w = new BattleWatch();
                w.Add(TellOf("men(\"archers\") < 100", "fewer than a hundred"), 10);
                now = Look(w, At(10));
                Check(now.Count == 1, "contract, tell: what is true already is told at the next look (" + Text(now) + ")");
                w = new BattleWatch();
                w.Add(TellOf("enemies < 3", "one of theirs is gone"), 10);
                w.Add(TellOf("gone(\"their archers\")", "their archers are gone"), 10);
                w.Add(TellOf("men(\"cavalry\") < 10", "few riders"), 10);
                now = Look(w, At(20, m => m.Theirs.RemoveAll(f => f.Name == "their archers")));
                Check(now.Count == 2 && now.Contains("one of theirs is gone") && now.Contains("their archers are gone") && Look(w, At(21, m => Of(m, "cavalry").Men = 5)).SequenceEqual(new[] { "few riders" }), "battle-lieutenant.tell-me: several at once, and each when its own turn comes (" + Text(now) + ")");
            }

            public void ToldOnce()
            {
                var w = new BattleWatch();
                w.Add(TellOf("in_contact(\"infantry\")", "the infantry fights"), 0);
                int told = 0;
                for (int t = 1; t <= 200; t++) told += Look(w, At(t, m => { if (t / 10 % 2 == 1) Of(m, "infantry").Contact = new List<string> { "their infantry" }; })).Count;
                Check(told == 1, "battle-lieutenant.tell-me: it comes true ten times, and I am told once (" + told + ")");
                w.Add(TellOf("in_contact(\"infantry\")", "the infantry fights"), 201);
                told = Look(w, At(202, m => Of(m, "infantry").Contact = new List<string> { "their infantry" })).Count;
                Check(told == 1, "battle-lieutenant.tell-me: asked anew, I am told anew (" + told + ")");
            }

            public void ToldTwice()
            {
                var w = new BattleWatch();
                w.Add(TellOf("men('archers') < 40", "few archers"), 0);
                w.Add(TellOf("men('archers') < 40", "few archers"), 5);
                List<string> told = Look(w, At(10, m => Of(m, "archers").Men = 20));
                Check(told.Count == 1, "battle-lieutenant.tell-me: asked for twice in the same words, I am told once (" + Text(told) + ")");
            }

            /// <summary>Each name and function, on a field where its value is known: a condition with the value, and one just beside it.</summary>
            public void ToldNames()
            {
                foreach (var (what, value) in new (string, double)[]
                {
                    ("battle_seconds", 50), ("seconds", 40), ("enemies", 3), ("men(\"archers\")", 70), ("men(\"their infantry\")", 300), ("had(\"archers\")", 80), ("fallen(\"archers\")", 8), ("fled(\"archers\")", 2), ("arrows(\"archers\")", 900), ("morale(\"archers\")", 55),
                    ("running(\"archers\")", 4), ("speed(\"archers\")", 3), ("ahead(\"archers\")", -20), ("beside(\"archers 2\")", 50), ("ahead(\"their infantry\")", 200), ("min(3, 7)", 3), ("max(3, 7)", 7), ("abs(-4)", 4),
                    // infantry's front stands at 0 and its block behind it; theirs at 200 looks the other way, so the ground between the two is 200
                    ("distance(\"infantry\", \"their infantry\")", 200), ("distance(\"their infantry\", \"infantry\")", 200),
                    // the archers march at 3 m a second straight at them, they stand still
                    ("coming(\"archers\", \"their infantry\")", 3), ("coming(\"their infantry\", \"archers\")", 0)
                })
                {
                    BattleMoment m = At(50, x => { BattleFormation a = Of(x, "archers"); a.Men = 70; a.Fallen = 8; a.Fled = 2; a.Arrows = 900; a.Morale = 55; a.Running = 4; a.Speed = 3; });
                    var w = new BattleWatch();
                    string v = value.ToString(CultureInfo.InvariantCulture);
                    w.Add(TellOf("abs(" + what + " - (" + v + ")) < 0.6", "it is"), 10);
                    w.Add(TellOf("abs(" + what + " - (" + v + ")) >= 0.6", "it isn't"), 10);
                    List<string> told = Look(w, m);
                    Check(told.SequenceEqual(new[] { "it is" }), "contract, tell: " + what + " is " + v + " (" + Text(told) + ")");
                }
                foreach (var (when, change, may) in new (string, Action<BattleMoment>, bool)[]
                {
                    ("general_there", null, true), ("general_there", m => m.General = null, false), ("not general_there", m => m.General = null, true), ("kind(\"their cavalry\") == cavalry", null, true), ("kind(\"their cavalry\") == infantry", null, false), ("kind(\"archers\") == archers", null, true),
                    ("gone(\"archers\")", null, false), ("gone(\"archers\")", m => m.Own.RemoveAll(f => f.Name == "archers"), true), ("gone(\"archers\")", m => Of(m, "archers").Men = 0, true), ("in_contact(\"archers\")", null, false), ("nearest(\"infantry\") == \"their infantry\"", null, true),
                    ("nearest(\"cavalry\") == \"their cavalry\"", null, true), ("nearest(\"infantry\") == \"their archers\"", null, false), ("men(\"archers\") < 40", m => m.Own.RemoveAll(f => f.Name == "archers"), false), ("men(\"wombats\") < 40", null, false), ("arrows(\"their archers\") < 9999", null, false),
                    ("men(\"archers\") < 90 and enemies == 3", null, true), ("men(\"archers\") < 10 or enemies == 3", null, true), ("men(\" Archers\") < 90", null, true), ("men('archers') < 90", null, true), ("distance('their cavalry', \"archers\") < 400", null, true)
                })
                {
                    var w = new BattleWatch();
                    w.Add(TellOf(when, "now"), 0);
                    List<string> told = Look(w, At(50, change));
                    Check(told.Count == (may ? 1 : 0), (when.StartsWith("arrows(\"their") ? "battle-lieutenant.sees-theirs: how many arrows theirs have left isn't known, so " : "contract, tell: ") + when + (change == null ? "" : ", when things have changed,") + " is " + (may ? "true" : "not true") + " (" + Text(told) + ")");
                }
            }

            public void ToldFaults()
            {
                foreach (string bad in new[] { "wombats > 3", "wombats(\"archers\") > 3", "men(\"archers\"", "men() < 3", "men(\"archers\", \"infantry\") < 3", "distance(\"archers\") < 3", "from_place > 3", "done", "men < 30", "", "   ", "seconds_in_step > 3", "nearest_distance < 30", "men(\"archers\") <", new string('(', 300) + "1" + new string(')', 300) })
                {
                    string fault = null;
                    BattleTell t = null;
                    try { t = BattleWatch.Read(new JObject { ["when"] = bad, ["say"] = "x" }, out fault); }
                    catch (Exception e) { Check(false, "contract, tell: reading throws nothing (" + e.GetType().Name + " from " + bad + ")"); continue; }
                    Check(t == null && !string.IsNullOrWhiteSpace(fault), "contract, tell: [" + (bad.Length > 60 ? bad.Substring(0, 60) + "..." : bad) + "] is no condition, and it is said why (" + fault + ")");
                }
                foreach (JToken odd in new JToken[] { null, JValue.CreateNull(), 5, "soon", new JArray(), new JObject(), new JObject { ["when"] = "enemies > 1" }, new JObject { ["say"] = "x" }, new JObject { ["when"] = 5, ["say"] = 5 }, new JObject { ["when"] = "enemies > 1", ["say"] = "  " } })
                {
                    BattleTell t = BattleWatch.Read(odd, out string fault);
                    Check(t == null == !string.IsNullOrWhiteSpace(fault), "contract, tell: " + (odd?.ToString(Newtonsoft.Json.Formatting.None) ?? "nothing") + " is read, or it is said why not (" + fault + ")");
                    if (odd == null || odd.Type != JTokenType.Object || odd["when"] == null || string.IsNullOrWhiteSpace((string)odd["say"])) Check(t == null, "contract, tell: without a condition or without words there is nothing to tell (" + (odd?.ToString(Newtonsoft.Json.Formatting.None) ?? "nothing") + ")");
                }
                var w = new BattleWatch();
                w.Add(TellOf("men(\"archers\") < 10", "few"), 0);
                var bare = new BattleMoment { T = 5, Own = new List<BattleFormation>(), Theirs = new List<BattleFormation>() };
                Check(Look(w, bare).Count == 0 && Look(w, new BattleMoment { T = 6 }).Count == 0, "contract, tell: a look at a field of which nothing is known throws nothing and tells nothing");
            }

            public void ToldEnds()
            {
                var w = new BattleWatch();
                w.Add(TellOf("men(\"archers\") < 10", "few"), 0);
                w.Clear();
                Check(Look(w, At(5, m => Of(m, "archers").Men = 5)).Count == 0, "contract, tell: a stop, an error of ours and the battle's end clear what I wanted to be told of");
                w.Add(TellOf("men(\"archers\") < 10", "few"), 6);
                Check(Look(w, At(7, m => Of(m, "archers").Men = 5)).Count == 1, "contract, tell: afterwards I can ask anew");
            }
        }
    }
}
