using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// What the contract battle-talk holds for sieges: engine orders and written orders read out of an answer, a castle's things and places as aims of an order, and above all that
        /// nothing of a siege gets through in a field battle. Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract".
        /// A reason or a fault is looked at for the name in it, never for its wording.
        /// </summary>
        private static void BattleTalkSiegesUnitTests() => new BattleTalkSiegesBench().Run();

        private sealed class BattleTalkSiegesBench
        {
            public void Run()
            {
                foreach (Action part in new Action[] { ReadEngines, ReadEngineFaults, ReadWritten, ReadFromBefore, ReadDamaged, InTheField, OnNoGround, CastlePlaces, CastleThings, EnginesGiven, EnginesRefused, BareThings })
                {
                    // a part that throws doesn't stop the checks of the others
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }

            // ---------- helpers ----------

            private static string Text(IEnumerable<string> lines) => lines == null ? "null" : lines.Any() ? string.Join(" / ", lines) : "nothing";
            private static bool Says(string line, string words) => line != null && line.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0;
            private static bool Pair(double[] p, double a, double b) => p != null && p.Length == 2 && Math.Abs(p[0] - a) < 1e-6 && Math.Abs(p[1] - b) < 1e-6;
            private static string Told(BattleEngineOrder e) => e == null ? "nothing" : e.Engine + (e.At == null ? "" : e.At.Point != null ? " at [" + string.Join(", ", e.At.Point) + "]" : " at " + (e.At.Name ?? e.At.Where + " " + e.At.Of)) + (e.Hold == true ? ", holds" : "") + (e.Free == true ? ", free" : "");
            private static string Told(BattleAnswer a) => a.Orders.Count + " orders, " + Text(a.Engines.Select(Told)) + "; faults: " + Text(a.Faults);

            /// <summary>An answer read, written here with ' for "; an exception or a list that is null is a fault of its own.</summary>
            private static BattleAnswer Read(string json)
            {
                BattleAnswer a = null; string thrown = null;
                try { a = BattleAnswers.Read(json?.Replace('\'', '"')); }
                catch (Exception e) { thrown = e.GetType().Name; }
                if (a?.Orders != null && a.Men != null && a.Place != null && a.Faults != null && a.Engines != null && a.Write != null) return a;
                Check(false, "contract: Read never throws, and gives no list that is null, Engines and Write neither (" + (thrown ?? "a list is null") + " from " + json + ")");
                return new BattleAnswer { Men = new List<BattleMove>(), Place = new List<BattlePlacing>(), Orders = new List<BattleOrder>(), Engines = new List<BattleEngineOrder>(), Write = new List<KeyValuePair<string, string>>(), Faults = new List<string>() };
            }

            private static BattleFormation F(string name, int men, double ahead, string kind = "infantry") => new BattleFormation
            {
                Name = name, Kind = kind, Men = men, Had = men, Fallen = 0, Fled = 0, At = new[] { ahead, 0 }, Map = new[] { 500, 600 + ahead }, Facing = new[] { 1.0, 0 }, Heading = new[] { 1.0, 0 }, Shape = "line", Width = 60, Depth = 6, Morale = 60, Contact = new List<string>()
            };
            private static BattleMoment Now(int theirs = 1200) => new BattleMoment { T = 50, Own = new List<BattleFormation> { F("infantry", 780, 0), F("archers", 200, -20, "archers"), F("cavalry", 0, 0, "cavalry") }, Theirs = new List<BattleFormation> { F("their infantry", theirs, 200), F("their archers", 0, 220, "archers") } };

            private static BattleThing Thing(string name, string kind, string side, string state, double x, double y, double? width = null) => new BattleThing { Name = name, Kind = kind, Side = side, State = state, X = x, Y = y, Width = width };

            /// <summary>Ground 300 wide and 400 deep; the army stands at 500, 600 and ahead is up the map. The castle lies ahead: it has a left side and a middle one with the gate, and no right side.</summary>
            private static BattleGround Castle(Action<BattleGround> change = null)
            {
                var g = new BattleGround
                {
                    X = 500, Y = 600, Ax = 0, Ay = 1, Siege = true, GateSide = "middle", Edge = new[] { 400.0, 500, 700, 500, 700, 900, 400, 900 }, Things = new List<BattleThing>
                    {
                        Thing("outer gate", "gate", "middle", "shut", 500, 800, 4), Thing("behind the outer gate", "place", "middle", null, 500, 830), Thing("inner gate", "gate", "middle", "destroyed", 500, 820, 4), Thing("left wall", "wall", "left", "breached", 460, 800, 14), Thing("left ladder 1", "ladder", "left", "standing", 455, 795),
                        Thing("left tower", "tower", "left", "ramp down", 450, 790), Thing("ram", "ram", "middle", "at the gate", 500, 790), Thing("catapult 1", "engine", null, null, 480, 600), Thing("catapult 2", "engine", null, "out of use", 490, 600), Thing("ballista 1", "engine", null, "destroyed", 510, 600),
                        Thing("ballista 2", "engine", null, "aims at their infantry", 520, 600), Thing("their catapult 1", "engine", null, null, 500, 850), Thing("their ballista 1", "engine", null, "destroyed", 510, 850), Thing("stones 1", "stones", "left", null, 465, 805),
                        Thing("north post", "post", null, null, 520, 810, 10), Thing("yard", "place", null, null, 500, 860, 30)
                    }
                };
                change?.Invoke(g);
                return g;
            }

            /// <summary>The ground of a field battle: a hill with a name, or a castle that only stands there as scenery, or nothing with a name.</summary>
            private static BattleGround Open(string what) => Castle(g =>
            {
                g.Siege = false;
                if (what == "no list of things") g.Things = null;
                else if (what == "nothing with a name") g.Things = new List<BattleThing>();
                else if (what == "a hill") g.Things = new List<BattleThing> { Thing("north hill", "place", null, null, 520, 800) };
            });
            private static readonly string[] Fields = { "a hill", "nothing with a name", "no list of things", "a castle as scenery" };

            private static BattleOrder One(string order) => Read("{'orders': [" + order + "]}").Orders.SingleOrDefault();
            private static BattleEngineOrder Engine(string order) => Read("{'engines': [" + order + "]}").Engines.SingleOrDefault();

            /// <summary>The reason against an order, null when it can be given; what can't be read or throws is told as such.</summary>
            private static string Ask(string order, BattleGround ground, BattleMoment now = null)
            {
                BattleOrder o = One(order);
                if (o == null) return "?? not read: " + order;
                try { return BattleCheck.Order(o, now ?? Now(), ground); } catch (Exception e) { return "?? " + e.GetType().Name + ": " + e.Message; }
            }
            private static string AskEngine(string order, BattleGround ground, BattleMoment now = null)
            {
                BattleEngineOrder e = Engine(order);
                if (e == null) return "?? not read: " + order;
                try { return BattleCheck.Engine(e, now ?? Now(), ground); } catch (Exception x) { return "?? " + x.GetType().Name + ": " + x.Message; }
            }
            private static void Given(string entry, string what, string why) => Check(why == null, entry + ": " + what + ": it is given (" + (why ?? "yes") + ")");
            private static void Refused(string entry, string what, string why, string names) =>
                Check(why != null && !why.StartsWith("??") && Says(why, names), entry + ": " + what + ": it isn't given, and the reason names " + (names == "" ? "something" : "\"" + names + "\"") + " (" + (why ?? "it was given") + ")");

            // ---------- an answer read ----------

            private void ReadEngines()
            {
                BattleAnswer a = Read("{'wake': 3, 'engines': [{'engine': 'catapult 1', 'aim': 'their infantry'}, {'engine': 'ballista 1', 'aim': [40, 10], 'hold': true}, {'engine': 'catapult 2', 'free': true}]}");
                Check(a.Faults.Count == 0 && a.Engines.Count == 3 && a.Orders.Count == 0, "contract, engines: the three of the contract's example are read without a fault (" + Told(a) + ")");
                if (a.Engines.Count == 3)
                {
                    BattleEngineOrder one = a.Engines[0], two = a.Engines[1], three = a.Engines[2];
                    Check(one.Engine == "catapult 1" && one.At?.Name == "their infantry" && one.At.Point == null && one.Hold != true && one.Free != true, "battle-siege.aims: an engine aimed at a formation by its name, which shoots (" + Told(one) + ")");
                    Check(two.Engine == "ballista 1" && Pair(two.At?.Point, 40, 10) && two.At.Name == null && two.Hold == true && two.Free != true, "battle-siege.aims: an engine aimed at metres on open ground, which holds its fire (" + Told(two) + ")");
                    Check(three.Engine == "catapult 2" && three.At == null && three.Hold != true && three.Free == true, "battle-siege.aims: an engine that chooses by itself again (" + Told(three) + ")");
                }
                BattleEngineOrder e = Engine("{'engine': 'catapult 1', 'hold': true}");
                Check(e != null && e.At == null && e.Hold == true && e.Free != true, "contract, engines: hold without an aim waits (" + Told(e) + ")");
                a = Read("{'engines': [{'engine': 'catapult 1', 'aim': null, 'hold': true, 'free': false, 'why': 'later'}]}");
                Check(a.Faults.Count == 0 && a.Engines.Count == 1 && a.Engines[0].At == null && a.Engines[0].Hold == true && a.Engines[0].Free != true, "contract, odd cases: null counts as left out, and a field nobody knows is passed over (" + Told(a) + ")");
                e = Engine("{'engine': 'catapult 1', 'aim': ['40', '-12.5']}");
                Check(Pair(e?.At?.Point, 40, -12.5), "contract, odd cases: numbers given as text count as numbers in an aim (" + Told(e) + ")");
                a = Read("{'engines': {'engine': 'catapult 1', 'free': true}}");
                Check(a.Engines.Count == 1 && a.Faults.Count == 0, "contract, odd cases: one engine where a list belongs counts as a list of one (" + Told(a) + ")");
                Check(!Read("{'engines': [{'engine': 'catapult 1', 'aim': 'their infantry'}]}").Leads, "battle-words.leads: an answer that only tells engines what to do has no order, place or move of men, so by itself it doesn't make the agent lead");
                Check(Read("{'engines': [{'engine': 'catapult 1', 'free': true}], 'orders': [{'formation': 'infantry', 'do': 'stop'}]}").Leads, "battle-words.leads: with an order beside it, it does");
            }

            private void ReadEngineFaults()
            {
                foreach (var (what, engine, names) in new[]
                {
                    ("an engine without a name", "{'aim': 'their infantry'}", ""), ("an engine with an empty name", "{'engine': '  ', 'free': true}", ""), ("an engine whose name is a number", "{'engine': 7, 'free': true}", ""), ("a word instead of an engine order", "'catapult 1'", ""), ("null instead of an engine order", "null", ""),
                    ("an engine with nothing to do", "{'engine': 'catapult 1'}", "catapult 1"), ("an engine with everything switched off", "{'engine': 'catapult 1', 'hold': false, 'free': false}", "catapult 1"),
                    ("half a point as an aim", "{'engine': 'catapult 1', 'aim': [40]}", "catapult 1"), ("three numbers as an aim", "{'engine': 'catapult 1', 'aim': [40, 10, 3]}", "catapult 1"), ("a word in a point", "{'engine': 'catapult 1', 'aim': ['far', 0]}", "catapult 1"), ("one number as an aim", "{'engine': 'catapult 1', 'aim': 12}", "catapult 1"),
                    ("true as an aim", "{'engine': 'catapult 1', 'aim': true}", "catapult 1"), ("an empty name as an aim", "{'engine': 'catapult 1', 'aim': ''}", "catapult 1")
                })
                {
                    BattleAnswer a = Read("{'engines': [" + engine + ", {'engine': 'ballista 2', 'aim': 'yard'}], 'orders': [{'formation': 'infantry', 'do': 'stop'}]}");
                    Check(a.Engines.Count == 1 && a.Engines[0].Engine == "ballista 2" && a.Engines[0].At?.Name == "yard" && a.Orders.Count == 1 && a.Faults.Count == 1 && Says(a.Faults[0], names), "contract, odd cases: " + what + " is left out with one fault" + (names == "" ? "" : " that names it") + "; the next engine and the order count (" + Told(a) + ")");
                }
                foreach (string part in new[] { "'hold': 'perhaps'", "'free': 'perhaps'", "'hold': 3" })
                {
                    BattleAnswer a = Read("{'engines': [{'engine': 'catapult 1', 'aim': 'their infantry', " + part + "}], 'orders': [{'formation': 'infantry', 'do': 'stop'}]}");
                    Check(a.Faults.Count == 1 && Says(a.Faults[0], "catapult 1") && a.Orders.Count == 1 && a.Engines.All(e => e.Free != true), "contract, odd cases: " + part.Replace('\'', '"') + " is no true or false: a fault that names the engine (" + Told(a) + ")");
                }
                foreach (var (engines, faults) in new[] { ("null", 0), ("[]", 0), ("'all'", 1), ("5", 1) })
                {
                    BattleAnswer a = Read("{'engines': " + engines + ", 'orders': [{'formation': 'infantry', 'do': 'stop'}]}");
                    Check(a.Engines.Count == 0 && a.Orders.Count == 1 && a.Faults.Count == faults, "contract, odd cases: \"engines\": " + engines.Replace('\'', '"') + " is no engine order" + (faults == 0 ? " and no fault" : ", and a fault says so") + "; the order beside it counts (" + Told(a) + ")");
                }
            }

            private void ReadWritten()
            {
                const string hold = "{'name': 'hold the ford', 'start': 'stand', 'steps': {'stand': {'order': {'do': 'go', 'at': '=place'}, 'rules': [{'if': 'men < 10', 'end': 'only {men} left'}]}}}";
                bool Whole(string text, string json) { try { return text != null && JToken.DeepEquals(JToken.Parse(text), JToken.Parse(json.Replace('\'', '"'))); } catch (Exception) { return false; } }
                BattleAnswer a = Read("{'write': [{'name': 'hold the ford', 'definition': " + hold + "}, {'name': 'wait', 'definition': {'name': 'wait'}}]}");
                Check(a.Faults.Count == 0 && a.Write.Count == 2 && a.Write[0].Key == "hold the ford" && Whole(a.Write[0].Value, hold) && a.Write[1].Key == "wait" && Whole(a.Write[1].Value, "{'name': 'wait'}"), "contract, write: written orders keep their name and their whole definition as text, in their order (" + Text(a.Write.Select(w => w.Key)) + "; faults: " + Text(a.Faults) + ")");
                Check(!a.Leads, "battle-words.leads: an answer that only writes orders down doesn't lead");
                a = Read("{'write': {'name': 'wait', 'definition': {'name': 'wait'}}}");
                Check(a.Write.Count == 1 && a.Faults.Count == 0, "contract, odd cases: one written order where a list belongs counts as a list of one (" + a.Write.Count + ")");
                foreach (var (what, bad) in new[] { ("without a name", "{'definition': {'name': 'x'}}"), ("without a definition", "{'name': 'hold the hill'}"), ("whose definition is null", "{'name': 'hold the hill', 'definition': null}"), ("that is only a word", "'hold the hill'") })
                {
                    a = Read("{'write': [" + bad + ", {'name': 'wait', 'definition': {'name': 'wait'}}], 'orders': [{'formation': 'infantry', 'do': 'rules', 'order': 'wait'}]}");
                    Check(a.Write.Count == 1 && a.Write[0].Key == "wait" && a.Orders.Count == 1 && a.Faults.Count == 1, "contract, odd cases: a written order " + what + " is left out with a fault, the next one and the order count (" + Text(a.Write.Select(w => w.Key)) + "; faults: " + Text(a.Faults) + ")");
                }
            }

            /// <summary>An answer as they were before sieges came in.</summary>
            private void ReadFromBefore()
            {
                BattleAnswer a = Read("{'wake': 2, 'men': [{'from': 'infantry', 'to': 'left wing', 'men': 300, 'kind': ['shield'], 'best': true}], 'place': [{'formation': 'left wing', 'at': [0, -80], 'face': 'ahead', 'width': 60, 'shape': 'shield wall'}],"
                                      + "'orders': [{'formation': 'infantry', 'do': 'go', 'at': [60, 0], 'face': 'enemy', 'width': 120, 'then': {'do': 'advance', 'target': 'their infantry'}}], 'note': 'for itself'}");
                Check(a.Faults.Count == 0 && a.Leads && a.Men.Count == 1 && a.Place.Count == 1 && a.Orders.Count == 1 && Pair(a.Orders[0].At?.Point, 60, 0) && a.Orders[0].Then?.Target == "their infantry", "contract: an answer from before the sieges is read as it was (" + Told(a) + ")");
                Check(a.Engines.Count == 0 && a.Write.Count == 0, "contract: without engines and written orders both lists are empty, not null (" + a.Engines.Count + ", " + a.Write.Count + ")");
                foreach (string none in new[] { null, "", "nonsense", "[]", "{}" }) { a = Read(none); Check(a.Engines.Count == 0 && a.Write.Count == 0 && !a.Leads, "contract: " + (none == null ? "no text" : "\"" + none + "\"") + " holds no engine and no written order, and doesn't lead (" + Text(a.Faults) + ")"); }
            }

            private void ReadDamaged()
            {
                const string whole = "{'engines': [{'engine': 'catapult 1', 'aim': 'their infantry'}, {'engine': 'ballista 1', 'aim': [40, 10], 'hold': true}, {'engine': 'catapult 2', 'free': true}], 'write': [{'name': 'wait', 'definition': {'name': 'wait', 'steps': {}}}], 'orders': [{'formation': 'infantry', 'do': 'stop'}]}";
                string[] odd = { "null", "[]", "{}", "''", "-1", "1e300", "true", "[[[]]]", "{'engine': {'aim': []}}" };
                var dice = new Random(1225);
                string wrong = null;
                for (int i = 0; i < 1000 && wrong == null; i++)
                {
                    JObject o = JObject.Parse(whole.Replace('\'', '"'));
                    for (int n = 1 + dice.Next(3); n > 0; n--)
                    {
                        List<JToken> spots = o.Descendants().Where(t => t.Parent != null && !(t is JProperty)).ToList();
                        if (spots.Count > 0) spots[dice.Next(spots.Count)].Replace(JToken.Parse(odd[dice.Next(odd.Length)].Replace('\'', '"')));
                    }
                    string json = o.ToString(Newtonsoft.Json.Formatting.None);
                    if (dice.Next(4) == 0) json = json.Remove(dice.Next(json.Length), 1);
                    try
                    {
                        BattleAnswer a = BattleAnswers.Read(json);
                        if (a?.Engines == null || a.Write == null || a.Engines.Any(e => e == null || string.IsNullOrWhiteSpace(e.Engine) || e.At == null && e.Hold != true && e.Free != true) || a.Write.Any(w => string.IsNullOrWhiteSpace(w.Key) || w.Value == null) || a.Leads != a.Orders.Count + a.Men.Count + a.Place.Count > 0) wrong = "half an answer from " + json;
                    }
                    catch (Exception e) { wrong = e.GetType().Name + " from " + json; }
                }
                Check(wrong == null, "contract: Read never throws and gives no half engine order: 1,000 answers with odd values in them (" + (wrong ?? "each read") + ")");
            }

            // ---------- nothing of a siege in a field battle ----------

            private void InTheField()
            {
                const string f = "'formation': 'infantry', 'do': ";
                foreach (string field in Fields)
                {
                    BattleGround open = Open(field);
                    string where = "in a field battle (" + field + ")";
                    foreach (string thing in new[] { "outer gate", "left wall", "left ladder 1", "left tower", "ram", "catapult 1", "stones 1" })
                    {
                        Refused("battle-orders.checked", "going to the " + thing + " " + where, Ask("{" + f + "'go', 'at': '" + thing + "'}", open), thing);
                        foreach (string what in new[] { "strike", "work", "leave" }) Refused("battle-orders.checked", what + " the " + thing + " " + where, Ask("{" + f + "'" + what + "', 'thing': '" + thing + "'}", open), thing);
                    }
                    if (field != "a castle as scenery") Refused("battle-orders.checked", "going behind the gate " + where, Ask("{" + f + "'go', 'at': 'behind the outer gate'}", open), "outer gate");
                    Refused("battle-orders.checked", "as wide as the gate " + where, Ask("{" + f + "'go', 'at': 'outer gate', 'width': 'fit'}", open), "");
                    Refused("battle-orders.checked", "shooting from a marked post " + where, Ask("{'formation': 'archers', 'do': 'shoot from', 'at': 'north post'}", open), "north post");
                    foreach (string what in new[] { "storm", "hold side", "take back" })
                        foreach (string side in new[] { "left", "gate", "right" }) Refused("battle-orders.checked", what + " " + side + " " + where, Ask("{" + f + "'" + what + "', 'side': '" + side + "'}", open), "");
                    foreach (string engine in new[] { "'aim': 'their infantry'", "'aim': [40, 10]", "'aim': [40, 10], 'hold': true", "'hold': true", "'free': true" })
                        Refused("battle-orders.checked", "an engine told " + engine.Replace('\'', '"') + " " + where, AskEngine("{'engine': 'catapult 1', " + engine + "}", open), "");
                }

                // the rest of such an answer counts
                BattleAnswer a = Read("{'engines': [{'engine': 'catapult 1', 'aim': 'their infantry'}], 'orders': [{'formation': 'infantry', 'do': 'storm', 'side': 'gate'}, {'formation': 'archers', 'do': 'go', 'at': 'north hill'}, {'formation': 'infantry', 'do': 'charge', 'target': 'their infantry'}]}");
                BattleGround hill = Open("a hill");
                Check(a.Faults.Count == 0 && a.Orders.Count == 3 && a.Leads, "battle-orders.checked: an answer that also names engines and a gate is read whole (" + Told(a) + ")");
                if (a.Orders.Count != 3) return;
                string[] why = a.Orders.Select(o => BattleCheck.Order(o, Now(), hill)).ToArray();
                Check(why[0] != null && why[1] == null && why[2] == null, "battle-orders.checked: in a field battle the storm is refused, and the other two orders of the same answer are given (" + string.Join("; ", why.Select(w => w ?? "given")) + ")");
                Given("contract, places", "a hill with a name in a field battle", Ask("{" + f + "'go', 'at': 'North Hill'}", hill));
                Given("contract, places", "a bare point in a field battle where nothing has a name", Ask("{" + f + "'go', 'at': [60, 0]}", Open("no list of things")));
            }

            /// <summary>The ground isn't known: what needs none is given, what names something of a castle isn't, and nothing throws.</summary>
            private void OnNoGround()
            {
                const string f = "{'formation': 'infantry', 'do': ";
                foreach (string order in new[] { "'charge', 'target': 'their infantry'}", "'go', 'at': [60, 0]}", "'stop'}", "'go', 'at': {'behind': 'archers', 'by': 20}}" }) Given("contract, odd cases", order.TrimEnd('}').Replace('\'', '"') + " where the ground isn't known", Ask(f + order, null));
                foreach (var (order, name) in new[] { ("'go', 'at': 'outer gate'}", "outer gate"), ("'strike', 'thing': 'outer gate'}", "outer gate"), ("'work', 'thing': 'ram'}", "ram"), ("'storm', 'side': 'left'}", ""), ("'shoot from', 'at': 'north post'}", "north post") }) Refused("battle-orders.checked", order.TrimEnd('}').Replace('\'', '"') + " where the ground isn't known", Ask(f + order, null), name);
                Refused("battle-orders.checked", "an engine where the ground isn't known", AskEngine("{'engine': 'catapult 1', 'free': true}", null), "");
            }

            // ---------- a castle's places and things ----------

            private void CastlePlaces()
            {
                string Go(string at, string more = "") => "{'formation': 'infantry', 'do': 'go', 'at': '" + at + "'" + more + "}";
                BattleGround castle = Castle();
                foreach (string place in new[] { "outer gate", "left wall", "north post", "yard", "Outer Gate " }) Given("battle-siege.free-orders", "going to \"" + place + "\"", Ask(Go(place), castle));
                foreach (string place in new[] { "behind the outer gate", " Behind the Outer Gate" }) Given("contract, things", "going to \"" + place + "\", where men wait behind it", Ask(Go(place), castle));
                // since my first battle: only a place the map marks apart from the wall is one (battle-siege.behind-only-marked)
                Refused("battle-siege.behind-only-marked", "going behind a wall for which no place to wait is marked", Ask(Go("behind the left wall"), castle), "left wall");
                Refused("battle-siege.behind-only-marked", "going behind a gate for which none is marked", Ask(Go("behind the outer gate"), Castle(g => g.Things.RemoveAll(t => t.Name.StartsWith("behind")))), "outer gate");
                foreach (var (place, name) in new[] { ("east gate", "east gate"), ("behind the east gate", "east gate"), ("behind the ram", "ram"), ("behind the yard", "yard"), ("behind", "behind"), ("gate", "gate"), ("outer", "outer") }) Refused("battle-orders.checked", "going to \"" + place + "\", which the castle doesn't have", Ask(Go(place), castle), name);
                foreach (var (place, width) in new[] { ("outer gate", 4), ("left wall", 14), ("yard", 30) }) Given("battle-siege.as-wide-as-the-place", "as wide as the " + place + ", " + width + " m", Ask(Go(place, ", 'width': 'fit'"), castle));
                foreach (double? unknown in new double?[] { null, -1 }) Refused("battle-siege.as-wide-as-the-place", "as wide as a gate whose width " + (unknown == null ? "is missing" : "is -1"), Ask(Go("outer gate", ", 'width': 'fit'"), Castle(g => g.Things[0].Width = unknown)), "");

                foreach (string from in new[] { "north post", "yard" }) Given("contract, orders", "shooting from the " + from, Ask("{'formation': 'archers', 'do': 'shoot from', 'at': '" + from + "'}", castle));
                foreach (string from in new[] { "ram", "left ladder 1", "their catapult 1", "south post" }) Refused("contract, orders", "shooting from \"" + from + "\", which is no post or place", Ask("{'formation': 'archers', 'do': 'shoot from', 'at': '" + from + "'}", castle), from);
            }

            private void CastleThings()
            {
                string Order(string what, string thing) => "{'formation': 'infantry', 'do': '" + what + "', 'thing': '" + thing + "'}";
                foreach (var (kind, states) in new[]
                {
                    ("gate", new[] { "shut", "open", "destroyed" }), ("ladder", new[] { "on the ground", "on the move", "standing", "destroyed" }), ("tower", new[] { "on its way", "at the wall", "ramp down", "destroyed" }), ("ram", new[] { "on its way", "at the gate", "destroyed" }), ("engine", new[] { null, "out of use", "destroyed" }), ("wall", new[] { "whole", "breached" })
                })
                    foreach (string state in states)
                    {
                        BattleGround g = Castle(x => x.Things.Add(Thing("old one", kind, "left", state, 470, 800)));
                        string where = " " + kind + " that is " + (state ?? "working");
                        if (kind != "wall") Given("contract 9", "striking a" + where + ": its state isn't looked at", Ask(Order("strike", "old one"), g));
                        if (kind != "wall") Given("contract 9", "working a" + where + ": its state isn't looked at", Ask(Order("work", "old one"), g));
                        else Given("contract 9", "going to a" + where + ": its state isn't looked at", Ask("{'formation': 'infantry', 'do': 'go', 'at': 'old one'}", g));
                    }
                BattleGround castle = Castle();
                foreach (string what in new[] { "strike", "work", "leave" })
                {
                    Refused("battle-orders.checked", what + " a thing the castle doesn't have", Ask(Order(what, "right tower"), castle), "right tower");
                    Refused("battle-orders.checked", what + " a formation as if it were a thing", Ask(Order(what, "their infantry"), castle), "their infantry");
                }
                Given("contract, orders", "working a machine alone", Ask("{'formation': 'infantry', 'do': 'work', 'thing': 'catapult 1', 'alone': true}", castle));
                foreach (string what in new[] { "charge", "advance", "fall back" })
                    foreach (string target in new[] { "their catapult 1", "outer gate" }) Refused("contract 9", what + " with \"" + target + "\" as its target, which is no formation of mine", Ask("{'formation': 'infantry', 'do': '" + what + "', 'target': '" + target + "'}", castle), target);

                foreach (string what in new[] { "storm", "hold side", "take back" })
                {
                    string Side(string side) => "{'formation': 'infantry', 'do': '" + what + "', 'side': '" + side + "'}";
                    Given("battle-siege.side", what + " left, where the castle has a wall", Ask(Side("left"), castle));
                    Refused("battle-siege.side", what + " right, a side this castle lacks", Ask(Side("right"), castle), "right");
                    Given("battle-siege.side", what + " right, where only a ladder leads up", Ask(Side("right"), Castle(g => g.Things.Add(Thing("right ladder 1", "ladder", "right", "on the ground", 560, 780)))));
                    Refused("battle-siege.side", what + " left, in a siege where no thing is known", Ask(Side("left"), Castle(g => g.Things = null)), "left");
                }
            }

            // ---------- engines ----------

            private static string Aim(string engine, string rest) => "{'engine': '" + engine + "', " + rest + "}";

            private void EnginesGiven()
            {
                BattleGround castle = Castle();
                foreach (var (what, rest) in new[]
                {
                    ("at one of my formations", "'aim': 'their infantry'"), ("at one of my formations, in capitals and with a space", "'aim': 'THEIR infantry '"), ("at the outer gate", "'aim': 'outer gate'"), ("at a tower", "'aim': 'left tower'"), ("at an engine of mine", "'aim': 'their catapult 1'"),
                    ("at the yard", "'aim': 'yard'"), ("at the place behind the gate", "'aim': 'behind the outer gate'"), ("at a ram, whose the ground doesn't say", "'aim': 'ram'"), ("at a point on open ground", "'aim': [40, 10]"), ("at the outer gate, without shooting", "'aim': 'outer gate', 'hold': true"), ("to hold its fire", "'hold': true"), ("to choose by itself", "'free': true")
                }) Given("battle-siege.aims", "a catapult told " + what, AskEngine(Aim("catapult 1", rest), castle));
                Given("battle-siege.aims", "an engine by its name in capitals", AskEngine(Aim("Catapult 1 ", "'free': true"), castle));
                foreach (string rest in new[] { "'aim': 'yard'", "'hold': true", "'free': true" }) Given("battle-siege.aims", "an engine whose state says the order it has, told something new", AskEngine(Aim("ballista 2", rest), castle));
                Given("contract 7", "at a formation whose number isn't known", AskEngine(Aim("catapult 1", "'aim': 'their infantry'"), castle, Now(-1)));
            }

            private void EnginesRefused()
            {
                BattleGround castle = Castle();
                foreach (string rest in new[] { "'aim': 'their infantry'", "'hold': true", "'free': true" })
                {
                    foreach (var (what, engine) in new[] { ("an engine the castle doesn't have", "trebuchet 1"), ("a ram, which is no engine that shoots,", "ram"), ("a gate", "outer gate"), ("a formation", "archers"), ("an engine of mine", "their catapult 1"), ("an engine that is out of use", "catapult 2"), ("an engine that is destroyed", "ballista 1") })
                        Refused("battle-siege.aims", what + " told " + rest.Replace('\'', '"'), AskEngine(Aim(engine, rest), castle), engine);
                    Refused("battle-siege.aims", "an engine told " + rest.Replace('\'', '"') + " in a siege where no thing is known", AskEngine(Aim("catapult 1", rest), Castle(g => g.Things = null)), "catapult 1");
                }
                foreach (var (what, aim) in new[]
                {
                    ("a formation nobody knows", "their cavalry"), ("a formation of mine that is gone", "their archers"), ("one of its own formations", "archers"), ("one of its own that is gone", "cavalry"), ("a thing nobody knows", "east gate"), ("a gate that is destroyed", "inner gate"), ("an engine of mine that is destroyed", "their ballista 1"),
                    ("an engine of its own", "ballista 2"), ("itself", "catapult 1")
                })
                    foreach (string hold in new[] { "", ", 'hold': true" }) Refused("battle-orders.checked", "a catapult aimed at " + what + (hold == "" ? "" : ", without shooting"), AskEngine(Aim("catapult 1", "'aim': '" + aim + "'" + hold), castle), aim);
                Refused("contract, odd cases", "a catapult aimed at a point outside the field's edge", AskEngine(Aim("catapult 1", "'aim': [900, 0]"), castle), "");
                Given("contract 1", "an edge that isn't known stops no aim", AskEngine(Aim("catapult 1", "'aim': [900, 0]"), Castle(g => g.Edge = null)));
            }

            /// <summary>Things of which hardly anything is known don't make a check throw.</summary>
            private void BareThings()
            {
                BattleGround bare = Castle(g => { g.Things.Insert(0, new BattleThing()); g.Things.Insert(0, new BattleThing { Name = "heap" }); });
                Given("contract, odd cases", "a gate among things without a name or a kind", Ask("{'formation': 'infantry', 'do': 'go', 'at': 'behind the outer gate'}", bare));
                Given("contract, odd cases", "a side among things without one", Ask("{'formation': 'infantry', 'do': 'storm', 'side': 'left'}", bare));
                Given("contract, odd cases", "an engine among things without a name or a kind", AskEngine(Aim("catapult 1", "'aim': 'outer gate'"), bare));
                Refused("contract, odd cases", "a thing without a kind as an engine", AskEngine(Aim("heap", "'free': true"), bare), "heap");
            }
        }
    }
}
