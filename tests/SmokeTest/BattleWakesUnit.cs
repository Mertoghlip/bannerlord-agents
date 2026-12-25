using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-talk, the module's half without game types (ontology/contracts/battle-talk.md): the battle agent's answer read, its orders checked against the field, when it is
        /// woken, what has changed, and the names of the formations. Written from the entries and the contract alone; each check begins with the id of the entry it tests. What a line for
        /// the agent must say is looked for by the names and numbers in it, never by its wording.
        /// </summary>
        private static void BattleWakesUnitTests() => new BattleWakesBench().Run();

        private sealed class BattleWakesBench
        {
            public void Run()
            {
                foreach (Action part in new Action[]
                {
                    ReadWhole, ReadEachOrder, ReadPlacesAndFaces, ReadSmallFaults, ReadNext, ReadMoves, ReadNoAnswer, ReadAnything,
                    CheckOrders, CheckPlaces, CheckSiege, CheckMoves, CheckPlacings, Beginning, Gap, Quiet,
                    Contact, FormationsGone, HeavilyHit, GeneralFalls, OtherThings, Silence, ChangesOwn, ChangesTheirs,
                    ChangesUnknown, Names, NamesCalled
                })
                {
                    // one class that throws doesn't stop the checks of the others
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }

            // ---------- helpers ----------

            private static string Text(IEnumerable<string> lines) => lines == null ? "null" : lines.Any() ? string.Join(" / ", lines) : "nothing";
            private static bool Says(string line, params string[] words) => line != null && words.All(w => line.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            private static bool Tells(IEnumerable<string> lines, params string[] words) => lines != null && lines.Any(l => Says(l, words));
            /// <summary>Is this number in the text, however it is written (1,200 or 1200)?</summary>
            private static bool Number(string text, double n) => text != null && System.Text.RegularExpressions.Regex.Matches(text, @"(?<![\w.])-?\d{1,3}(,\d{3})+(\.\d+)?|(?<![\w.])-?\d+(\.\d+)?").Cast<System.Text.RegularExpressions.Match>()
                                                                      .Any(m => Math.Abs(double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture) - n) < 0.01);
            /// <summary>An answer read, written here with ' for "; an exception is a fault of its own, since Read never throws.</summary>
            private static BattleAnswer Read(string json)
            {
                try { return BattleAnswers.Read(json?.Replace('\'', '"')); }
                catch (Exception e)
                {
                    Check(false, "contract: Read never throws (" + e.GetType().Name + " from " + json + ")");
                    return new BattleAnswer { Men = new List<BattleMove>(), Place = new List<BattlePlacing>(), Orders = new List<BattleOrder>(), Faults = new List<string>() };
                }
            }
            private static BattleOrder One(string order) => Read("{'orders': [" + order + "]}").Orders.SingleOrDefault();
            private static bool Pair(double[] p, double a, double b) => p != null && p.Length == 2 && Math.Abs(p[0] - a) < 1e-6 && Math.Abs(p[1] - b) < 1e-6;
            private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

            // ---------- an answer read ----------

            private void ReadWhole()
            {
                BattleAnswer a = Read("{'wake': 2, 'men': [{'from': 'infantry', 'to': 'left wing', 'men': 300, 'kind': ['shield'], 'best': true}, {'from': 'archers 2', 'to': 'archers'}],"
                                      + "'place': [{'formation': 'left wing', 'at': [0, -80], 'face': 'ahead', 'width': 60, 'shape': 'shield wall'}],"
                                      + "'orders': [{'formation': 'infantry', 'do': 'go', 'at': [60, 0], 'face': 'enemy', 'width': 120, 'shape': 'line', 'shoot': true, 'then': {'do': 'advance', 'target': 'their infantry'}, 'why': 'three to eight words'}],"
                                      + "'note': 'for itself'}");
                Check(a.Faults.Count == 0 && a.Leads && a.Men.Count == 2 && a.Place.Count == 1 && a.Orders.Count == 1, "contract: the answer the contract shows is read whole, without a fault (" + a.Men.Count + " moves, " + a.Place.Count + " placings, " + a.Orders.Count + " orders; " + Text(a.Faults) + ")");
                if (a.Men.Count != 2 || a.Place.Count != 1 || a.Orders.Count != 1) return;
                BattleMove m = a.Men[0], all = a.Men[1];
                Check(m.From == "infantry" && m.To == "left wing" && m.Men == 300 && m.Kind != null && m.Kind.SequenceEqual(new[] { "shield" }) && m.Best == true, "contract, men: 300 shield bearers, the best first, from infantry to left wing");
                Check(all.From == "archers 2" && all.To == "archers" && all.Men == null && (all.Kind == null || all.Kind.Count == 0) && all.Best == null, "contract, men: without a number, a kind or best these stay open (all go, the rear ranks first)");
                BattlePlacing p = a.Place[0];
                Check(p.Formation == "left wing" && p.At != null && Pair(p.At.Point, 0, -80) && p.Face != null && p.Face.Word == "ahead" && p.Width == 60 && !p.Fit && p.Shape == "shield wall", "contract, place: a placing with its place, facing, width and shape");
                BattleOrder o = a.Orders[0];
                Check(o.Formation == "infantry" && o.Do == "go" && o.At != null && Pair(o.At.Point, 60, 0) && o.Face != null && o.Face.Word == "enemy" && o.Width == 120 && !o.Fit && o.Shape == "line" && o.Shoot == true && o.Why == "three to eight words"
                      && o.Then != null && o.Then.Do == "advance" && o.Then.Target == "their infantry" && o.Then.Then == null, "contract, orders: an order with everything it holds, and the one that follows it");
                Check(o.Then != null && o.Then.Formation == null, "contract, orders: the one that follows carries no formation's name of its own (" + (o.Then?.Formation ?? "none") + ")");
                Check(Says(o.Said, "infantry", "go") && Number(o.Said, 60) && Number(o.Said, 0), "battle-talk.wake-says: said in words, the order names the formation, what it does and where (" + o.Said + ")");
            }

            /// <summary>Every order the contract knows: with what it needs it is read, and without it left out with a fault that names the formation.</summary>
            private void ReadEachOrder()
            {
                foreach (var (what, needs, read) in new (string, string, Func<BattleOrder, bool>)[]
                {
                    ("go", "'at': [60, -20]", o => Pair(o.At?.Point, 60, -20)), ("charge", "", o => o.Target == null), ("charge", "'target': 'their archers'|", o => o.Target == "their archers"), ("advance", "'target': 'their cavalry 2'|", o => o.Target == "their cavalry 2"),
                    ("fall back", "", o => o.Target == null), ("follow", "'whom': 'general'", o => o.Whom == "general"), ("follow", "'whom': 'infantry 2'", o => o.Whom == "infantry 2"), ("stop", "", o => true), ("retreat", "", o => true),
                    ("storm", "'side': 'left'", o => o.Side == "left"), ("hold side", "'side': 'gate'", o => o.Side == "gate"), ("take back", "'side': 'right'", o => o.Side == "right"), ("shoot from", "'at': 'north post'", o => o.At?.Name == "north post"),
                    ("strike", "'thing': 'outer gate'", o => o.Thing == "outer gate"), ("work", "'thing': 'ram', 'alone': true", o => o.Thing == "ram" && o.Alone), ("leave", "'thing': 'ram'", o => o.Thing == "ram" && !o.Alone),
                    ("rules", "'order': 'hold the hill', 'settings': {'near': 40, 'far': '12.5'}", o => o.Rules == "hold the hill" && o.Settings != null && o.Settings.Count == 2 && o.Settings["near"] == 40 && o.Settings["far"] == 12.5)
                })
                {
                    bool may = needs.EndsWith("|");
                    string more = needs.TrimEnd('|');
                    BattleAnswer a = Read("{'orders': [{'formation': 'infantry', 'do': '" + what + "'" + (more == "" ? "" : ", " + more) + "}]}");
                    BattleOrder got = a.Orders.SingleOrDefault();
                    Check(a.Faults.Count == 0 && got != null && Same(got.Do, what) && got.Formation == "infantry" && read(got), "contract, orders: \"" + what + "\"" + (more == "" ? "" : " with " + more.Replace('\'', '"')) + " is read (" + Text(a.Faults) + ")");
                    if (got != null) Check(Says(got.Said, "infantry", what) && (got.Target == null || Says(got.Said, got.Target)) && (got.Whom == null || Says(got.Said, got.Whom)) && (got.Side == null || Says(got.Said, got.Side)) && (got.Thing == null || Says(got.Said, got.Thing)) && (got.Rules == null || Says(got.Said, got.Rules)),
                                           "battle-talk.wake-says: said in words, \"" + what + "\" names the formation and what it goes at (" + got.Said + ")");
                    if (more == "" || may) continue;
                    a = Read("{'orders': [{'formation': 'left wing', 'do': '" + what + "'}, {'formation': 'archers', 'do': 'stop'}]}");
                    Check(a.Orders.Count == 1 && a.Orders[0].Formation == "archers" && a.Faults.Count == 1 && Says(a.Faults[0], "left wing"), "contract, odd cases: \"" + what + "\" without what it needs is left out with a fault that names the formation, and the order after it counts (" + Text(a.Faults) + ")");
                }
                foreach (var (order, name) in new[] { ("{'do': 'stop'}", ""), ("{'formation': '  ', 'do': 'stop'}", ""), ("{'formation': 'infantry'}", "infantry"), ("{'formation': 'infantry', 'do': 'dance'}", "infantry"), ("{'formation': 'infantry', 'do': 7}", "infantry"), ("{'formation': 'infantry', 'do': null}", "infantry"), ("'charge'", ""), ("null", "") })
                {
                    BattleAnswer a = Read("{'orders': [" + order + ", {'formation': 'archers', 'do': 'stop'}]}");
                    Check(a.Orders.Count == 1 && a.Orders[0].Formation == "archers" && a.Faults.Count == 1 && Says(a.Faults[0], name), "contract, odd cases: " + order.Replace('\'', '"') + " is no order: it is left out with one fault" + (name == "" ? "" : " that names the formation") + ", and the next one counts (" + Text(a.Faults) + ")");
                }
                BattleOrder big = One("{'formation': 'Infantry', 'do': 'FALL Back'}");
                Check(big != null && Same(big.Do, "fall back"), "contract, names: what to do is read without regard to capitals");
                BattleAnswer two = Read("{'orders': [{'formation': 'infantry', 'do': 'stop'}, {'formation': 'infantry', 'do': 'charge'}]}");
                Check(two.Faults.Count == 0 && two.Orders.Count == 2 && Same(two.Orders[1].Do, "charge"), "contract, orders: two orders for one formation both stay, in their order (" + two.Orders.Count + ")");
                BattleAnswer single = Read("{'orders': {'formation': 'infantry', 'do': 'stop'}}");
                Check(single.Orders.Count == 1 && single.Leads, "contract, odd cases: one order where a list belongs counts as a list of one (" + single.Orders.Count + "; " + Text(single.Faults) + ")");
            }

            private void ReadPlacesAndFaces()
            {
                foreach (string where in new[] { "ahead of", "behind", "left of", "right of" })
                {
                    BattleOrder o = One("{'formation': 'archers', 'do': 'go', 'at': {'" + where + "': 'infantry', 'by': 40}}");
                    Check(o?.At != null && o.At.Point == null && o.At.Name == null && Same(o.At.Where, where) && o.At.Of == "infantry" && o.At.By == 40, "contract, places: 40 m " + where + " infantry");
                }
                BattleOrder named = One("{'formation': 'archers', 'do': 'go', 'at': 'north hill'}");
                Check(named?.At != null && named.At.Name == "north hill" && named.At.Point == null, "contract, places: a place by its name");
                BattleOrder text = One("{'formation': 'archers', 'do': 'go', 'at': ['60', '-12.5'], 'width': '90'}");
                Check(text != null && Pair(text.At?.Point, 60, -12.5) && text.Width == 90, "contract, odd cases: numbers given as text count as numbers, with a point for the decimals whatever the computer's language");
                foreach (string bad in new[] { "[60]", "[]", "[60, 0, 5]", "['far', 0]", "[null, 0]", "12", "{'behind': 'infantry', 'by': 'much'}", "{'by': 40}", "{'near': 'infantry', 'by': 40}", "''", "null", "true" })
                {
                    BattleAnswer a = Read("{'orders': [{'formation': 'archers', 'do': 'go', 'at': " + bad + "}]}");
                    Check(a.Orders.Count == 0 && a.Faults.Count == 1 && Says(a.Faults[0], "archers"), "contract, odd cases: " + bad.Replace('\'', '"') + " is no place, so the order to go there is left out with a fault (" + Text(a.Faults) + ")");
                }
                BattleAnswer post = Read("{'orders': [{'formation': 'archers', 'do': 'shoot from', 'at': [10, 20]}]}");
                Check(post.Orders.Count == 0 && post.Faults.Count == 1, "contract, orders: \"shoot from\" needs the name of a post or place, not a point (" + Text(post.Faults) + ")");

                foreach (string word in new[] { "enemy", "ahead", "back" }) Check(One("{'formation': 'infantry', 'do': 'stop', 'face': '" + word + "'}")?.Face?.Word == word, "contract, facings: \"" + word + "\"");
                BattleOrder dir = One("{'formation': 'infantry', 'do': 'stop', 'face': [0.6, -0.8]}");
                Check(dir?.Face != null && Pair(dir.Face.Dir, 0.6, -0.8) && dir.Face.Word == null, "contract, facings: a direction as [ahead, beside]");
                BattleOrder longer = One("{'formation': 'infantry', 'do': 'stop', 'face': [30, 40]}");
                Check(longer?.Face != null && Pair(longer.Face.Dir, 0.6, 0.8), "contract, facings: a direction of any length is kept as a unit vector");
                BattleOrder fit = One("{'formation': 'infantry', 'do': 'go', 'at': 'gate passage', 'width': 'fit'}");
                Check(fit != null && fit.Fit && fit.Width == null, "contract, orders: a width of \"fit\"");
                BattleOrder rest = One("{'formation': 'cavalry', 'do': 'stop', 'shoot': false, 'ride': 'dismount'}"), none = One("{'formation': 'cavalry', 'do': 'stop'}");
                Check(rest != null && rest.Shoot == false && rest.Ride == "dismount", "contract, orders: shooting off, and dismount");
                Check(none != null && none.Shoot == null && none.Ride == null && none.Width == null && !none.Fit && none.Shape == null && none.Face == null && none.At == null && none.Then == null, "battle-orders.one-order: what an order doesn't set stays open, so that it stays as it was");
            }

            /// <summary>A small part that can't be read is dropped with a fault, and the order still counts.</summary>
            private void ReadSmallFaults()
            {
                foreach (var (part, gone) in new (string, Func<BattleOrder, bool>)[]
                {
                    ("'shape': 'triangle'", o => o.Shape == null), ("'shape': 5", o => o.Shape == null), ("'ride': 'fly'", o => o.Ride == null), ("'face': 'north'", o => o.Face == null), ("'face': [1]", o => o.Face == null), ("'face': [0, 0]", o => o.Face == null), ("'width': 'wide'", o => o.Width == null && !o.Fit),
                    ("'width': [3]", o => o.Width == null && !o.Fit), ("'shoot': 'perhaps'", o => o.Shoot == null)
                })
                {
                    BattleAnswer a = Read("{'orders': [{'formation': 'infantry', 'do': 'stop', " + part + "}]}");
                    Check(a.Orders.Count == 1 && gone(a.Orders[0]) && a.Faults.Count == 1 && Says(a.Faults[0], "infantry"), "contract, odd cases: " + part.Replace('\'', '"') + " can't be read: that part is dropped with a fault, and the order still counts (" + a.Orders.Count + "; " + Text(a.Faults) + ")");
                }
                BattleAnswer set = Read("{'orders': [{'formation': 'infantry', 'do': 'rules', 'order': 'hill', 'settings': {'near': 'close', 'far': 9}}]}");
                Check(set.Orders.Count == 1 && set.Orders[0].Settings != null && set.Orders[0].Settings.Count == 1 && set.Orders[0].Settings["far"] == 9 && set.Faults.Count == 1, "contract, odd cases: a setting that is no number is dropped with a fault, the others stay (" + Text(set.Faults) + ")");
                BattleAnswer more = Read("{'wake': 3, 'mood': 'calm', 'orders': [{'formation': 'infantry', 'do': 'stop', 'speed': 'slow', 'priority': 3}]}");
                Check(more.Orders.Count == 1 && more.Faults.Count == 0, "contract, odd cases: fields nobody knows are passed over without a fault (" + Text(more.Faults) + ")");
                foreach (string shape in new[] { "line", "shield wall", "loose", "circle", "square", "wedge", "column", "scattered" }) Check(One("{'formation': 'infantry', 'do': 'stop', 'shape': '" + shape + "'}")?.Shape == shape, "contract, shapes: " + shape);
                foreach (string ride in new[] { "mount", "dismount", "free" }) Check(One("{'formation': 'cavalry', 'do': 'stop', 'ride': '" + ride + "'}")?.Ride == ride, "contract, orders: ride " + ride);
            }

            private void ReadNext()
            {
                int Length(BattleOrder o) { int n = 0; for (; o != null; o = o.Then) n++; return n; }
                string Chain(int n, string last = "{'do': 'stop'}") => n <= 1 ? last : "{'do': 'charge', 'then': " + Chain(n - 1, last) + "}";
                string First(string then) => "{'orders': [{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'then': " + then + "}]}";
                foreach (int n in new[] { 2, 5, 6, 9 })
                {
                    BattleAnswer a = Read(First(Chain(n - 1)));
                    Check(a.Orders.Count == 1 && Length(a.Orders[0]) == Math.Min(n, 5) && (n > 5) == (a.Faults.Count > 0), "contract, odd cases: a chain of " + n + " orders: " + (n > 5 ? "the first five count, the rest is dropped with a fault" : "all count") + " (" + (a.Orders.Count == 1 ? Length(a.Orders[0]) : 0) + "; " + Text(a.Faults) + ")");
                }
                foreach (string bad in new[] { "{'do': 'dance'}", "{'do': 'go'}", "{}", "'charge'", "7", "[]" })
                {
                    BattleAnswer a = Read(First(bad));
                    Check(a.Orders.Count == 1 && a.Orders[0].Then == null && a.Faults.Count == 1, "contract, odd cases: " + bad.Replace('\'', '"') + " is no next order: it is dropped with a fault, and the order before it still counts (" + Text(a.Faults) + ")");
                }
                BattleAnswer deep = Read(First("{'do': 'advance', 'then': {'do': 'follow'}}"));
                Check(deep.Orders.Count == 1 && Length(deep.Orders[0]) == 2 && deep.Faults.Count == 1, "contract, odd cases: only the faulty order in a chain goes, with what came after it (" + Text(deep.Faults) + ")");
                BattleAnswer nothing = Read(First("null"));
                Check(nothing.Orders.Count == 1 && nothing.Orders[0].Then == null && nothing.Faults.Count == 0, "contract, odd cases: a next order of null is none, and no fault (" + Text(nothing.Faults) + ")");
            }

            private void ReadMoves()
            {
                foreach (string bad in new[] { "{'to': 'left wing'}", "{'from': 'infantry'}", "{'from': 'infantry', 'to': 'left wing', 'men': 'many'}", "{'from': 'infantry', 'to': 'left wing', 'men': 0}", "{'from': 'infantry', 'to': 'left wing', 'men': -5}", "{'from': 'infantry', 'to': 'left wing', 'kind': ['wizard']}", "'all'" })
                {
                    BattleAnswer a = Read("{'men': [" + bad + ", {'from': 'archers', 'to': 'screen'}]}");
                    Check(a.Men.Count == 1 && a.Men[0].From == "archers" && a.Faults.Count == 1, "contract, odd cases: " + bad.Replace('\'', '"') + " is no move of men: the whole move is left out with a fault, so that not all of them go by mistake, and the next one counts (" + a.Men.Count + "; " + Text(a.Faults) + ")");
                }
                BattleMove many = Read("{'men': [{'from': 'infantry', 'to': 'left wing', 'men': '250', 'kind': ['shield', 'spear', 'javelins', 'bow', 'mounted', 'foot'], 'best': false}]}").Men.SingleOrDefault();
                Check(many != null && many.Men == 250 && many.Kind.Count == 6 && many.Best == false, "contract, men: every kind there is, a number as text, and the least trained first");
                foreach (string bad in new[] { "{'at': [0, 0]}", "{'formation': 'infantry', 'at': 'x'  , 'width': 'wide'}", "3" })
                {
                    BattleAnswer a = Read("{'place': [" + bad + "]}");
                    Check(a.Faults.Count >= 1, "contract, odd cases: a placing that can't be read, " + bad.Replace('\'', '"') + ", gives a fault (" + Text(a.Faults) + ")");
                }
            }

            private void ReadNoAnswer()
            {
                foreach (string no in new[] { null, "", "   ", "I hold the hill.", "[]", "[{'formation': 'infantry', 'do': 'stop'}]", "12", "'stop'", "null", "{", "{'orders': [", "{'orders': [{'formation': 'infantry', 'do': 'stop'}]" })
                {
                    BattleAnswer a = Read(no);
                    Check(a != null && a.Men.Count + a.Place.Count + a.Orders.Count == 0 && a.Faults.Count == 1 && !a.Leads, "contract, odd cases: " + (no == null ? "no text at all" : "\"" + no.Replace('\'', '"') + "\"") + " is no JSON object: an answer with nothing in it and one fault (" + (a == null ? "null" : Text(a.Faults)) + ")");
                }
                foreach (string empty in new[] { "{}", "{'wake': 4, 'note': 'I wait.'}", "{'orders': [], 'men': [], 'place': []}", "{'orders': null, 'men': null, 'place': null}" })
                {
                    BattleAnswer a = Read(empty);
                    Check(a.Faults.Count == 0 && !a.Leads && a.Orders != null && a.Men != null && a.Place != null, "battle-words.leads: " + empty.Replace('\'', '"') + " is an answer without orders, placings or moves: no fault, and nobody leads by it (" + Text(a.Faults) + ")");
                }
                Check(Read("{'orders': [{'formation': 'infantry', 'do': 'stop'}]}").Leads && Read("{'place': [{'formation': 'infantry', 'at': [0, 0]}]}").Leads && Read("{'men': [{'from': 'infantry', 'to': 'archers'}]}").Leads, "battle-words.leads: one order, one placing or one move of men is enough to lead");
                Check(!Read("{'orders': [{'formation': 'infantry', 'do': 'dance'}]}").Leads, "battle-words.leads: an answer whose only order can't be read doesn't lead");
            }

            /// <summary>Whatever a model writes, reading it never throws, and what is left is whole.</summary>
            private void ReadAnything()
            {
                const string whole = "{'men': [{'from': 'infantry', 'to': 'left', 'men': 30, 'kind': ['bow'], 'best': true}], 'place': [{'formation': 'left', 'at': [0, -8], 'face': 'back', 'width': 6, 'shape': 'line'}], 'orders': [{'formation': 'infantry', 'do': 'go', 'at': {'behind': 'left', 'by': 4}, 'then': {'do': 'rules', 'order': 'x', 'settings': {'a': 1}}}]}";
                var dice = new Random(2512);
                string[] odd = { "null", "[]", "{}", "''", "-1", "1e400", "true", "[[[]]]", "'\\u0000'", "{'do': {'do': []}}", "99999999999999999999" };
                string wrong = null;
                for (int i = 0; i < 1500 && wrong == null; i++)
                {
                    string json = whole;
                    for (int n = 1 + dice.Next(3); n > 0; n--)
                    {
                        if (dice.Next(2) == 0) json = json.Remove(dice.Next(json.Length), Math.Min(1 + dice.Next(4), 1));
                        else
                        {
                            // one value in place of another
                            List<JValue> values;
                            JObject o;
                            try { o = JObject.Parse(json.Replace('\'', '"')); values = o.Descendants().OfType<JValue>().ToList(); } catch (Exception) { break; }
                            if (values.Count == 0) break;
                            JToken with;
                            try { with = JToken.Parse(odd[dice.Next(odd.Length)].Replace('\'', '"')); } catch (Exception) { continue; }
                            values[dice.Next(values.Count)].Replace(with);
                            json = o.ToString(Newtonsoft.Json.Formatting.None).Replace('"', '\'');
                        }
                    }
                    try
                    {
                        BattleAnswer a = BattleAnswers.Read(json.Replace('\'', '"'));
                        if (a == null || a.Faults == null || a.Orders == null || a.Men == null || a.Place == null || a.Orders.Any(o => string.IsNullOrWhiteSpace(o.Formation) || o.Do == null || o.Said == null) || a.Men.Any(m => string.IsNullOrWhiteSpace(m.From) || string.IsNullOrWhiteSpace(m.To)) || a.Leads != a.Orders.Count + a.Men.Count + a.Place.Count > 0) wrong = "half an answer from " + json;
                    }
                    catch (Exception e) { wrong = e.GetType().Name + " from " + json; }
                }
                Check(wrong == null, "contract: Read never throws: 1,500 answers with letters missing or odd values in them (" + (wrong ?? "each read") + ")");
                string nested = null;
                try { BattleAnswers.Read("{\"orders\": " + new string('[', 3000) + new string(']', 3000) + "}"); BattleAnswers.Read("{\"orders\": " + new string('[', 3000)); } catch (Exception e) { nested = e.GetType().Name; }
                Check(nested == null, "contract: Read never throws: lists nested 3,000 deep (" + (nested ?? "read") + ")");
            }

            // ---------- can an order be given now? ----------

            private static BattleFormation F(string name, int men, double ahead = 0, double beside = 0, string kind = "infantry") => new BattleFormation
            {
                Name = name, Kind = kind, Men = men, Had = men, Fallen = 0, Fled = 0, At = new[] { ahead, beside }, Map = new[] { 500 + beside, 600 + ahead }, Facing = new[] { 1.0, 0 }, Heading = new[] { 1.0, 0 }, Shape = "line", Width = 60, Depth = 6, Morale = 60, Contact = new List<string>()
            };

            private static BattleMoment Now(double t, BattleFormation[] own, params BattleFormation[] theirs) => new BattleMoment { T = t, Own = own.ToList(), Theirs = theirs.ToList(), General = new BattleGeneral { Name = "Zaya", At = new[] { -30.0, 0 }, Map = new[] { 500.0, 570 } } };

            /// <summary>A field 300 wide and 400 deep. Its army stands at 500, 600 and looks north, so ahead is up the map and beside is to the east.</summary>
            private static BattleGround Field() => new BattleGround { X = 500, Y = 600, Ax = 0, Ay = 1, Edge = new[] { 400.0, 500, 700, 500, 700, 900, 400, 900 }, Things = new List<BattleThing> { new BattleThing { Name = "north hill", Kind = "place", X = 520, Y = 800 }, new BattleThing { Name = "south pass", Kind = "place", X = 520, Y = 520, Width = -1 }, new BattleThing { Name = "ford", Kind = "place", X = 520, Y = 700, Width = 12 } } };

            private static BattleGround Castle() => new BattleGround
            {
                X = 500, Y = 600, Ax = 0, Ay = 1, Edge = new[] { 400.0, 500, 700, 500, 700, 900, 400, 900 }, Siege = true, Things = new List<BattleThing>
                {
                    new BattleThing { Name = "outer gate", Kind = "gate", Side = "gate", State = "shut", X = 500, Y = 800, Width = 4 }, new BattleThing { Name = "left wall", Kind = "wall", Side = "left", State = "whole", X = 460, Y = 800 },
                    new BattleThing { Name = "ram", Kind = "ram", Side = "gate", X = 500, Y = 700 }, new BattleThing { Name = "north post", Kind = "post", X = 520, Y = 810, Width = 10 }
                }
            };

            private static readonly BattleFormation[] Army = { F("infantry", 780), F("archers", 200, -20, 0, "archers"), F("cavalry", 0, 0, 80, "cavalry") }, Enemies = { F("their infantry", 1200, 200), F("their archers", 0, 220, 0, "archers") };

            private static string Ask(string order, BattleGround ground = null, BattleMoment now = null)
            {
                BattleOrder o = One(order);
                if (o == null) return "not read: " + order;
                return BattleCheck.Order(o, now ?? Now(50, Army, Enemies), ground ?? Field());
            }

            private static void Given(string entry, string what, string order, BattleGround ground = null, BattleMoment now = null)
            {
                string why = Ask(order, ground, now);
                Check(why == null, entry + ": " + what + ": it is given (" + (why ?? "yes") + ")");
            }

            private static void Refused(string entry, string what, string order, string names, BattleGround ground = null, BattleMoment now = null)
            {
                string why = Ask(order, ground, now);
                Check(why != null && !why.StartsWith("not read") && Says(why, names), entry + ": " + what + ": it isn't given, and the reason names " + (names == "" ? "something" : "\"" + names + "\"") + " (" + (why ?? "it was given") + ")");
            }

            private void CheckOrders()
            {
                Given("battle-orders.checked", "a formation with men and a target with men", "{'formation': 'infantry', 'do': 'charge', 'target': 'their infantry'}");
                Given("battle-orders.checked", "names in capitals and with spaces at the ends", "{'formation': ' Infantry ', 'do': 'charge', 'target': 'THEIR infantry '}");
                Given("battle-orders.checked", "an attack without a target", "{'formation': 'infantry', 'do': 'charge'}");
                foreach (string what in new[] { "stop", "retreat", "fall back", "advance" }) Given("battle-orders.checked", what, "{'formation': 'archers', 'do': '" + what + "'}");
                Refused("battle-orders.checked", "a formation nobody knows", "{'formation': 'left wing', 'do': 'stop'}", "left wing");
                Refused("battle-orders.checked", "a formation without men", "{'formation': 'cavalry', 'do': 'stop'}", "cavalry");
                Refused("battle-orders.checked", "an enemy formation by its name as the one to act", "{'formation': 'their infantry', 'do': 'stop'}", "their infantry");
                Refused("battle-orders.checked", "a target nobody knows", "{'formation': 'infantry', 'do': 'charge', 'target': 'their cavalry'}", "their cavalry");
                Refused("battle-orders.checked", "a target that is gone", "{'formation': 'infantry', 'do': 'charge', 'target': 'their archers'}", "their archers");
                Refused("battle-orders.checked", "a target of its own", "{'formation': 'infantry', 'do': 'charge', 'target': 'archers'}", "archers");
                Given("contract, odd cases", "how many men it has isn't known", "{'formation': 'infantry', 'do': 'charge', 'target': 'their infantry'}", null, Now(50, new[] { F("infantry", -1) }, F("their infantry", -1)));
                Given("contract, odd cases", "the next order's target is gone, but it is looked at only when its turn comes", "{'formation': 'infantry', 'do': 'stop', 'then': {'do': 'charge', 'target': 'their archers'}}");

                Given("battle-orders.checked", "following the general", "{'formation': 'infantry', 'do': 'follow', 'whom': 'general'}");
                Given("battle-orders.checked", "following another formation", "{'formation': 'infantry', 'do': 'follow', 'whom': 'archers'}");
                Refused("battle-orders.checked", "following a formation that is gone", "{'formation': 'infantry', 'do': 'follow', 'whom': 'cavalry'}", "cavalry");
                Refused("battle-orders.checked", "following itself", "{'formation': 'infantry', 'do': 'follow', 'whom': 'infantry'}", "infantry");
                BattleMoment fallen = Now(50, Army, Enemies);
                fallen.General = null;
                Refused("battle-orders.checked", "following a general who has fallen", "{'formation': 'infantry', 'do': 'follow', 'whom': 'general'}", "general", null, fallen);

                foreach (var (width, ok) in new[] { ("1", true), ("0.9", false), ("0", false), ("-20", false), ("1000", true), ("1000.5", false) })
                    if (ok) Given("contract, odd cases", "a width of " + width, "{'formation': 'infantry', 'do': 'stop', 'width': " + width + "}"); else Refused("contract, odd cases", "a width of " + width, "{'formation': 'infantry', 'do': 'stop', 'width': " + width + "}", "wid");
            }

            private void CheckPlaces()
            {
                foreach (var (ahead, beside, inside) in new[] { (60, 0, true), (290, 0, true), (310, 0, false), (-90, 0, true), (-110, 0, false), (0, 190, true), (0, 210, false), (0, -90, true), (0, -110, false) })
                {
                    string order = "{'formation': 'infantry', 'do': 'go', 'at': [" + ahead + ", " + beside + "]}", what = "a place " + ahead + " ahead and " + beside + " beside, " + (inside ? "within" : "outside") + " the field's edge";
                    if (inside) Given("contract, odd cases", what, order); else Refused("contract, odd cases", what, order, "");
                }
                foreach (double[] edge in new[] { null, new double[0], new double[] { 400, 500, 700, 500 } })
                {
                    BattleGround open = Field();
                    open.Edge = edge;
                    Given("contract, odd cases", "an edge " + (edge == null ? "that isn't known" : "of " + edge.Length / 2 + " points") + " stops nobody", "{'formation': 'infantry', 'do': 'go', 'at': [5000, 0]}", open);
                }
                Given("contract, places", "a named place", "{'formation': 'infantry', 'do': 'go', 'at': 'North Hill'}");
                Refused("contract, odd cases", "a place nobody knows", "{'formation': 'infantry', 'do': 'go', 'at': 'south hill'}", "south hill");
                Given("contract, places", "a place behind one of its formations", "{'formation': 'archers', 'do': 'go', 'at': {'behind': 'infantry', 'by': 30}}");
                Refused("contract, odd cases", "a place beside a formation that is gone", "{'formation': 'archers', 'do': 'go', 'at': {'left of': 'cavalry', 'by': 30}}", "cavalry");
                Refused("contract, odd cases", "a place beside a formation nobody knows", "{'formation': 'archers', 'do': 'go', 'at': {'left of': 'reserve', 'by': 30}}", "reserve");
                Given("contract, orders", "as wide as a named place that has a width", "{'formation': 'infantry', 'do': 'go', 'at': 'ford', 'width': 'fit'}");
                Refused("contract, orders", "as wide as a place that has no width", "{'formation': 'infantry', 'do': 'go', 'at': 'north hill', 'width': 'fit'}", "");
                Refused("contract, orders", "as wide as a place whose width couldn't be had", "{'formation': 'infantry', 'do': 'go', 'at': 'south pass', 'width': 'fit'}", "");
                Refused("contract, orders", "as wide as a place that is only a point", "{'formation': 'infantry', 'do': 'go', 'at': [60, 0], 'width': 'fit'}", "");
                Refused("contract, odd cases", "shooting from a post nobody knows", "{'formation': 'archers', 'do': 'shoot from', 'at': 'east post'}", "east post", Castle());
                Given("contract, orders", "shooting from a marked post", "{'formation': 'archers', 'do': 'shoot from', 'at': 'north post'}", Castle());
            }

            private void CheckSiege()
            {
                foreach (string what in new[] { "storm", "hold side", "take back" })
                {
                    foreach (string side in new[] { "left", "gate" }) Given("battle-orders.checked", what + " " + side + ", a side the castle has", "{'formation': 'infantry', 'do': '" + what + "', 'side': '" + side + "'}", Castle());
                    Refused("battle-orders.checked", what + " on a side the castle doesn't have", "{'formation': 'infantry', 'do': '" + what + "', 'side': 'right'}", "right", Castle());
                    Refused("battle-orders.checked", what + " in the open field", "{'formation': 'infantry', 'do': '" + what + "', 'side': 'left'}", "");
                    BattleGround scenery = Castle();
                    scenery.Siege = false;
                    Refused("battle-orders.checked", what + " where a castle only stands as scenery on an open field", "{'formation': 'infantry', 'do': '" + what + "', 'side': 'left'}", "", scenery);
                }
                foreach (string what in new[] { "strike", "work", "leave" })
                {
                    Given("contract, orders", what + " a thing that is there", "{'formation': 'infantry', 'do': '" + what + "', 'thing': 'Ram'}", Castle());
                    Refused("contract, odd cases", what + " a thing the castle doesn't have", "{'formation': 'infantry', 'do': '" + what + "', 'thing': 'tower'}", "tower", Castle());
                }
                Given("contract, orders", "a written order, whose name is looked up elsewhere", "{'formation': 'infantry', 'do': 'rules', 'order': 'anything'}");
            }

            private void CheckMoves()
            {
                string Move(string move, int free = 3)
                {
                    BattleMove m = Read("{'men': [" + move + "]}").Men.SingleOrDefault();
                    return m == null ? "not read" : BattleCheck.Move(m, Now(0, Army, Enemies), free);
                }
                void Goes(string what, string move, int free = 3) { string why = Move(move, free); Check(why == null, "contract, moves: " + what + ": the men are moved (" + (why ?? "yes") + ")"); }
                void Stays(string what, string move, string names, int free = 3) { string why = Move(move, free); Check(why != null && why != "not read" && Says(why, names), "contract, moves: " + what + ": no move, and the reason names " + (names == "" ? "something" : "\"" + names + "\"") + " (" + (why ?? "they were moved") + ")"); }
                Goes("into another of its formations", "{'from': 'infantry', 'to': 'archers', 'men': 50}");
                Goes("into one that is known but has no men, with one free", "{'from': 'infantry', 'to': 'cavalry', 'men': 50}", 1);
                Goes("into a new formation, with one free", "{'from': 'infantry', 'to': 'left wing', 'men': 50}", 1);
                Stays("into a new formation, with none free", "{'from': 'infantry', 'to': 'left wing', 'men': 50}", "", 0);
                Goes("into another of its formations, with none free", "{'from': 'infantry', 'to': 'archers'}", 0);
                Goes("more men than there are: all of them go", "{'from': 'archers', 'to': 'infantry', 'men': 5000}");
                Stays("from a formation to itself", "{'from': 'infantry', 'to': 'Infantry ', 'men': 50}", "infantry");
                Stays("from a formation without men", "{'from': 'cavalry', 'to': 'infantry'}", "cavalry");
                Stays("from a formation nobody knows", "{'from': 'reserve', 'to': 'infantry'}", "reserve");
                Stays("from one of mine", "{'from': 'their infantry', 'to': 'infantry'}", "their infantry");
                Stays("into one of mine", "{'from': 'infantry', 'to': 'their infantry'}", "their infantry");
            }

            private void CheckPlacings()
            {
                string Place(string placing)
                {
                    BattlePlacing p = Read("{'place': [" + placing + "]}").Place.SingleOrDefault();
                    return p == null ? "not read" : BattleCheck.Placing(p, Now(0, Army));
                }
                string good = Place("{'formation': 'infantry', 'at': [20, -40], 'face': 'enemy', 'width': 80, 'shape': 'line'}");
                Check(good == null, "contract, placings: a formation with men, a place and a width of 80 (" + (good ?? "placed") + ")");
                foreach (var (what, placing, names) in new[] { ("a formation nobody knows", "{'formation': 'reserve', 'at': [0, 0]}", "reserve"), ("a formation without men", "{'formation': 'cavalry', 'at': [0, 0]}", "cavalry"), ("a width of 1,500", "{'formation': 'infantry', 'at': [0, 0], 'width': 1500}", "wid"), ("a place beside a formation that is gone", "{'formation': 'infantry', 'at': {'behind': 'cavalry', 'by': 5}}", "cavalry") })
                {
                    string why = Place(placing);
                    Check(why != null && why != "not read" && Says(why, names), "contract, placings: " + what + ": not placed, and the reason names it (" + (why ?? "it was placed") + ")");
                }
            }

            // ---------- when it is woken ----------

            private const double Least = 20, Most = 120, Long = 60, Share = 0.5;
            private static BattleDesk Desk() => new BattleDesk(Least, Most, Long, Share);
            private static readonly string[] None = new string[0];

            /// <summary>A desk past the fight's beginning: that wake went out at 0 and was answered at 5, with these formations on the field.</summary>
            private static BattleDesk Begun(BattleFormation[] own, params BattleFormation[] theirs)
            {
                BattleDesk d = Desk();
                d.Look(Now(0, own, theirs), None);
                d.Sent(0);
                d.Answered(5);
                return d;
            }

            private static BattleFormation Lost(BattleFormation f, int fallen, int fled = 0, int moved = 0)
            {
                BattleFormation g = F(f.Name, f.Men - fallen - fled - moved, f.At[0], f.At[1], f.Kind);
                g.Had = f.Had;
                g.Fallen = (f.Fallen ?? 0) + fallen;
                g.Fled = (f.Fled ?? 0) + fled;
                g.Contact = f.Contact.ToList();
                return g;
            }

            private static BattleFormation Touching(BattleFormation f, params string[] whom) { BattleFormation g = Lost(f, 0); g.Contact = whom.ToList(); return g; }

            private void Beginning()
            {
                BattleDesk d = Desk();
                Check(!d.Waiting && !d.Silent(1000), "battle-talk.silent: before any wake went out nobody waits for an answer");
                List<string> first = d.Look(Now(0, Army, Enemies), None);
                Check(first != null && first.Count >= 1 && !d.Waiting, "battle-talk.causes: the first look of a battle gives the fight's beginning (" + Text(first) + ")");
                List<string> again = d.Look(Now(0.5, Army, Enemies), new[] { "the hill is taken" });
                Check(again != null && first != null && again.Count == first.Count + 1 && again[0] == first[0] && Says(again.Last(), "the hill is taken"), "contract, odd cases: as long as no wake went out the reasons stay, and new ones come after them (" + Text(again) + ")");
                d.Sent(0.5);
                Check(d.Waiting, "battle-talk.gap: a wake went out, and its answer is awaited");
                Check(d.Look(Now(1, Army, Enemies), None) == null, "battle-talk.gap: never two wakes at once");
                d.Answered(8);
                Check(!d.Waiting && d.Look(Now(30, Army, Enemies), None) == null, "battle-talk.causes: answered, and nothing new has happened: no wake, and the beginning isn't told again");
            }

            private void Gap()
            {
                BattleDesk d = Begun(Army, Enemies);
                List<string> soon = d.Look(Now(10, Army, Enemies), new[] { "order ended: archers" }), before = d.Look(Now(19.5, Army, Enemies), new[] { "a ladder stands on the left side" }), at = d.Look(Now(20, Army, Enemies), None);
                Check(soon == null && before == null, "battle-talk.gap: 10 and 19.5 seconds after the last wake it is too early for the next, whatever happens (" + Text(soon) + "; " + Text(before) + ")");
                Check(at != null && at.Count == 2 && Says(at[0], "order ended: archers") && Says(at[1], "a ladder stands on the left side"), "battle-talk.gap: after 20 seconds what happened in between is told, in the order in which it happened (" + Text(at) + ")");
                d.Sent(20);
                // while a wake is unanswered nothing goes out, however long it takes
                List<string> busy = d.Look(Now(45, Army, Enemies), new[] { "the ram arrives" }), late = d.Look(Now(300, Army, Enemies), new[] { "a gate falls" });
                d.Answered(301);
                List<string> then = d.Look(Now(301.5, Army, Enemies), None);
                Check(busy == null && late == null, "battle-talk.gap: while a wake is unanswered no other goes out (" + Text(busy) + "; " + Text(late) + ")");
                Check(then != null && then.Count >= 2 && Says(then[0], "the ram arrives") && then.FindIndex(x => Says(x, "a gate falls")) > 0 && !Tells(then, "order ended"), "battle-talk.gap: with the answer there, what happened meanwhile is told, and nothing twice (" + Text(then) + ")");
                // the gap runs from when the wake went out, not from its answer
                d = Begun(Army, Enemies);
                d.Look(Now(30, Army, Enemies), new[] { "one" });
                d.Sent(30);
                d.Answered(49);
                Check(d.Look(Now(49.5, Army, Enemies), new[] { "two" }) == null && d.Look(Now(50, Army, Enemies), None) != null, "battle-talk.least-gap: the 20 seconds run from when the last wake went out");
            }

            private void Quiet()
            {
                BattleDesk d = Begun(Army, Enemies);
                string early = null;
                for (double t = 5.5; t < 120 && early == null; t += 0.5) if (d.Look(Now(t, Army, Enemies), None) is List<string> r) early = t + ": " + Text(r);
                List<string> due = d.Look(Now(120, Army, Enemies), None);
                Check(early == null && due != null && due.Count == 1, "battle-talk.quiet-most: nothing happens for 120 seconds: then a wake goes out, and not before (" + (early ?? "none before") + "; " + Text(due) + ")");
                d.Sent(120);
                d.Answered(130);
                d.Look(Now(150, Army, Enemies), new[] { "the hill is taken" });
                d.Sent(150);
                d.Answered(155);
                Check(d.Look(Now(269.5, Army, Enemies), None) == null && d.Look(Now(270, Army, Enemies), None) != null, "battle-talk.quiet-most: the quiet time runs anew from every wake, whatever its cause");
                d = Begun(Army, Enemies);
                d.Look(Now(25, Army, Enemies), new[] { "x" });
                d.Sent(25);
                Check(d.Look(Now(400, Army, Enemies), None) == null, "battle-talk.gap: a quiet time is no reason either while a wake is unanswered");
            }

            private void Contact()
            {
                BattleFormation[] calm = { F("infantry", 780), F("archers", 200) }, touch = { Touching(calm[0], "their infantry"), calm[1] };
                BattleDesk d = Begun(calm, Enemies);
                List<string> none = d.Look(Now(30, calm, Enemies), None), first = d.Look(Now(40, touch, Enemies), None);
                Check(none == null && first != null && first.Count == 1, "battle-talk.causes: the first contact of the battle wakes it (" + Text(first) + ")");
                d.Sent(40);
                d.Answered(45);
                List<string> stays = d.Look(Now(65, touch, Enemies), None), apart = d.Look(Now(66, calm, Enemies), None), second = d.Look(Now(70, new[] { calm[0], Touching(calm[1], "their cavalry") }, Enemies), None);
                Check(stays == null && apart == null && second == null, "battle-talk.causes: a contact that goes on, that ends, or a later one is no first contact (" + Text(stays) + "; " + Text(apart) + "; " + Text(second) + ")");
                // it happened while nobody could be woken, and is over again
                d = Begun(calm, Enemies);
                d.Look(Now(8, touch, Enemies), None);
                d.Look(Now(12, calm, Enemies), None);
                List<string> kept = d.Look(Now(20, calm, Enemies), None);
                Check(kept != null && kept.Count == 1, "battle-talk.gap: the first contact in the time between two wakes is told in the next, also when it is over by then (" + Text(kept) + ")");
            }

            private void FormationsGone()
            {
                BattleFormation inf = F("infantry", 100), arc = F("archers", 200);
                void After(string what, bool wakes, string emptied, params BattleFormation[][] looks)
                {
                    BattleDesk d = Begun(new[] { inf, arc }, Enemies);
                    List<string> got = null;
                    double t = 30;
                    foreach (BattleFormation[] own in looks)
                    {
                        if (emptied != null && own == looks.Last()) d.Emptied(emptied);
                        got = d.Look(Now(t++, own, Enemies), None) ?? got;
                    }
                    Check(wakes ? Tells(got, "infantry") : got == null, "battle-talk.causes: " + what + (wakes ? ": it is woken" : ": that is no cause") + " (" + Text(got) + ")");
                }
                BattleFormation some = Lost(inf, 40), all = Lost(some, 50, 10);
                After("a formation of its loses its last men, some fallen, some fled", true, null, new[] { some, arc }, new[] { all, arc });
                After("a formation of its is no longer on the field at all", true, null, new[] { some, arc }, new[] { arc });
                After("a formation whose men it moved away itself, all of them", false, "infantry", new[] { Lost(inf, 0, 0, 100), arc });
                After("the same, and it is no longer in the list", false, " Infantry ", new[] { arc });
                After("a formation that lost 40, and then it moved the other 60 away itself", false, "infantry", new[] { some, arc }, new[] { Lost(some, 0, 0, 60), arc });
                After("it emptied its archers itself, and infantry is gone by the enemy's hand", true, "archers", new[] { some, arc }, new[] { all, Lost(arc, 0, 0, 200) });
                // gone is told once
                BattleDesk one = Begun(new[] { inf, arc }, Enemies);
                one.Look(Now(30, new[] { all, arc }, Enemies), None);
                one.Sent(30);
                one.Answered(35);
                List<string> again = one.Look(Now(55, new[] { all, arc }, Enemies), None) ?? one.Look(Now(56, new[] { arc }, Enemies), None);
                Check(again == null, "battle-talk.causes: a formation that is gone is told of once (" + Text(again) + ")");
                BattleDesk mine = Begun(new[] { inf, arc }, F("their infantry", 300));
                List<string> theirs = mine.Look(Now(30, new[] { inf, arc }, F("their infantry", 0)), None);
                Check(theirs == null, "battle-talk.causes: a formation of mine that is gone is no cause (" + Text(theirs) + ")");
            }

            private void HeavilyHit()
            {
                BattleFormation inf = F("infantry", 100), arc = F("archers", 200);
                foreach (var (fallen, fled, wakes) in new[] { (49, 0, false), (50, 0, true), (30, 20, true), (30, 19, false) })
                {
                    BattleDesk d = Begun(new[] { inf, arc }, Enemies);
                    List<string> got = d.Look(Now(30, new[] { Lost(inf, fallen, fled), arc }, Enemies), None);
                    Check(wakes ? got != null && got.Count == 1 && Says(got[0], "infantry") : got == null, "battle-talk.lost-share: " + fallen + " fallen and " + fled + " fled of 100: " + (wakes ? "heavily hit, so it is woken" : "not half of them yet") + " (" + Text(got) + ")");
                }
                // of all the men it has had, not of those it has now
                BattleFormation joined = F("infantry", 160);
                joined.Had = 300;
                joined.Fallen = 140;
                BattleDesk many = Begun(new[] { joined, arc }, Enemies);
                BattleFormation nearly = Lost(joined, 9), half = Lost(joined, 10);
                Check(many.Look(Now(30, new[] { nearly, arc }, Enemies), None) == null && many.Look(Now(31, new[] { half, arc }, Enemies), None) != null, "battle-talk.men-it-has-had: 300 have stood in it: 149 lost isn't half of them, 150 is");
                // once for each formation
                BattleDesk once = Begun(new[] { inf, arc }, Enemies);
                once.Look(Now(30, new[] { Lost(inf, 55), arc }, Enemies), None);
                once.Sent(30);
                once.Answered(35);
                List<string> more = once.Look(Now(55, new[] { Lost(inf, 80), arc }, Enemies), None), other = once.Look(Now(60, new[] { Lost(inf, 80), Lost(arc, 120) }, Enemies), None);
                Check(more == null && Tells(other, "archers") && !Tells(other, "infantry"), "battle-talk.causes: heavily hit for the first time, once for each formation (" + Text(more) + "; " + Text(other) + ")");
                foreach (int? no in new int?[] { -1, null })
                    foreach (int which in new[] { 0, 1, 2 })
                    {
                        BattleFormation unknown = Lost(inf, 60);
                        if (which == 0) unknown.Had = no; else if (which == 1) unknown.Fallen = no; else unknown.Fled = no;
                        List<string> got = Begun(new[] { inf, arc }, Enemies).Look(Now(30, new[] { unknown, arc }, Enemies), None);
                        Check(got == null, "contract, odd cases: " + new[] { "how many it has had", "how many fell", "how many fled" }[which] + " isn't known (" + (no == null ? "missing" : "-1") + "): that is no heavy hit (" + Text(got) + ")");
                    }
                BattleFormation men = Lost(inf, 0);
                men.Men = -1;
                Check(Begun(new[] { inf, arc }, Enemies).Look(Now(30, new[] { men, arc }, Enemies), None) == null, "contract, odd cases: how many men it has isn't known: it isn't gone");
                BattleDesk mine = Begun(new[] { inf, arc }, F("their infantry", 300));
                Check(mine.Look(Now(30, new[] { inf, arc }, F("their infantry", 20)), None) == null, "battle-talk.causes: heavy losses of mine are no cause");
            }

            private void GeneralFalls()
            {
                BattleDesk d = Begun(Army, Enemies);
                BattleMoment Without(double t) { BattleMoment m = Now(t, Army, Enemies); m.General = null; return m; }
                List<string> falls = d.Look(Without(30), None);
                d.Sent(30);
                d.Answered(35);
                List<string> later = d.Look(Without(55), None);
                Check(falls != null && falls.Count == 1 && later == null, "battle-talk.causes: its general falls: it is woken, once (" + Text(falls) + "; " + Text(later) + ")");
                BattleDesk never = Desk();
                never.Look(Without(0), None);
                never.Sent(0);
                never.Answered(5);
                Check(never.Look(Without(30), None) == null, "battle-talk.causes: an army that never had a general on the field loses none");
            }

            private void OtherThings()
            {
                BattleDesk d = Begun(Army, Enemies);
                string[] things = { "order ended: archers are where they were sent", "infantry calls: the enemy is within 80 m", "stormers stand on the wall" };
                List<string> got = d.Look(Now(30, Army, Enemies), things);
                Check(got != null && got.Count == 3 && things.All(x => Tells(got, x)), "battle-talk.causes: an order that ended, one that calls, and what happens at the castle wake it, each with its own reason (" + Text(got) + ")");
                // contact, losses and the general in one look
                BattleFormation inf = F("infantry", 100), arc = F("archers", 200);
                d = Begun(new[] { inf, arc }, Enemies);
                BattleMoment all = Now(30, new[] { Touching(Lost(inf, 60), "their infantry"), Lost(arc, 200) }, Enemies);
                all.General = null;
                got = d.Look(all, new[] { "a gate falls" });
                Check(got != null && got.Count >= 5 && Tells(got, "infantry") && Tells(got, "archers") && Tells(got, "general") && Tells(got, "a gate falls") && got.Distinct().Count() == got.Count, "battle-talk.causes: several causes in one look are all told, none twice (" + Text(got) + ")");
                Check(Begun(Army, Enemies).Look(Now(30, Army, Enemies), null) == null, "contract, odd cases: no list of other things is like an empty one");
            }

            private void Silence()
            {
                BattleDesk d = Begun(Army, Enemies);
                d.Look(Now(30, Army, Enemies), new[] { "x" });
                d.Sent(30);
                Check(!d.Silent(30) && !d.Silent(89.9) && !d.Silent(90) && d.Silent(90.1) && d.Waiting, "battle-talk.silence: a wake went out at 30: at 90 it has been unanswered for 60 seconds and no longer, after that it is silent");
                d.Answered(200);
                Check(!d.Silent(201) && !d.Silent(900) && !d.Waiting, "battle-talk.silent: with the answer, however late, it isn't silent any more");
                d.Look(Now(210, Army, Enemies), new[] { "y" });
                d.Sent(210);
                Check(!d.Silent(260) && d.Silent(271), "battle-talk.silence: the next wake has its own 60 seconds");
            }

            // ---------- what has changed ----------

            private static List<string> Changed(BattleFormation[] before, BattleFormation[] now, BattleFormation[] theirsBefore = null, BattleFormation[] theirsNow = null) =>
                BattleDesk.Changes(Now(10, before, theirsBefore ?? None2), Now(40, now, theirsNow ?? theirsBefore ?? None2));
            private static readonly BattleFormation[] None2 = new BattleFormation[0];

            private void ChangesOwn()
            {
                BattleFormation inf = F("infantry", 900), arc = F("archers", 200, -20);
                List<string> none = Changed(new[] { inf, arc }, new[] { Lost(inf, 0), Lost(arc, 0) }, Enemies);
                Check(none != null && none.Count == 0, "battle-talk.wake-says: nothing has changed: no line (" + Text(none) + ")");
                List<string> lost = Changed(new[] { inf, arc }, new[] { Lost(inf, 100, 20), arc });
                Check(lost.Count == 1 && Says(lost[0], "infantry") && Number(lost[0], 120) && Number(lost[0], 780), "battle-talk.wake-says: infantry lost 100 fallen and 20 fled: one line with the 120, and the 780 who are left (" + Text(lost) + ")");
                List<string> gone = Changed(new[] { inf, arc }, new[] { inf, Lost(arc, 200) }), missing = Changed(new[] { inf, arc }, new[] { inf });
                Check(gone.Count >= 1 && Tells(gone, "archers") && !Tells(gone, "infantry") && missing.Count >= 1 && Tells(missing, "archers"), "battle-talk.wake-says: archers are gone, with no men left or no longer there at all (" + Text(gone) + "; " + Text(missing) + ")");
                List<string> still = Changed(new[] { inf, Lost(arc, 200) }, new[] { inf, Lost(arc, 200) }), after = Changed(new[] { inf, Lost(arc, 200) }, new[] { inf });
                Check(still.Count == 0 && after.Count == 0, "battle-talk.wake-says: a formation that was gone before isn't told of again (" + Text(still) + "; " + Text(after) + ")");
                List<string> fresh = Changed(new[] { inf }, new[] { inf, F("left wing", 300) });
                Check(fresh.Count == 1 && Says(fresh[0], "left wing") && Number(fresh[0], 300), "battle-talk.wake-says: a new formation, with its men (" + Text(fresh) + ")");
                BattleFormation more = Lost(inf, 0);
                more.Men = 950;
                more.Had = 950;
                List<string> came = Changed(new[] { inf }, new[] { more });
                Check(came.Count == 1 && Says(came[0], "infantry") && Number(came[0], 50), "battle-orders.new-men: 50 men joined infantry (" + Text(came) + ")");
                BattleFormation both = Lost(more, 30);
                List<string> mixed = Changed(new[] { inf }, new[] { both });
                Check(Tells(mixed, "infantry") && mixed.Any(l => Number(l, 50)) && mixed.Any(l => Number(l, 30)), "battle-talk.wake-says: 50 joined and 30 were lost in the same time: both are told (" + Text(mixed) + ")");
                List<string> moved = Changed(new[] { inf, arc }, new[] { Lost(inf, 0, 0, 300), arc });
                Check(!moved.Any(l => Says(l, "lost")), "contract, changes: 300 men were moved out of infantry: they aren't lost (" + Text(moved) + ")");

                foreach (var (ahead, beside, told) in new[] { (25.0, 0.0, false), (25.5, 0.0, true), (0.0, -40.0, true), (18.0, 18.0, true), (17.0, 17.0, false) })
                {
                    BattleFormation walks = Lost(inf, 0);
                    walks.At = new[] { ahead, beside };
                    List<string> place = Changed(new[] { inf }, new[] { walks });
                    Check(told ? place.Count == 1 && Says(place[0], "infantry") && Number(place[0], Math.Round(ahead)) && Number(place[0], Math.Round(beside)) || told && ahead == 25.5 && place.Count == 1 && Says(place[0], "infantry") : place.Count == 0, "contract, changes: infantry moved " + ahead.ToString(CultureInfo.InvariantCulture) + " ahead and " + beside.ToString(CultureInfo.InvariantCulture) + " beside: "
                          + (told ? "more than 25 m, so its new place is told" : "not more than 25 m, so nothing is told") + " (" + Text(place) + ")");
                }
                BattleFormation wall = Lost(inf, 0);
                wall.Shape = "shield wall";
                List<string> shape = Changed(new[] { inf }, new[] { wall });
                Check(shape.Count == 1 && Says(shape[0], "infantry", "shield wall"), "contract, changes: a new shape (" + Text(shape) + ")");
                List<string> begins = Changed(new[] { inf }, new[] { Touching(inf, "their infantry") }), ends = Changed(new[] { Touching(inf, "their infantry") }, new[] { inf }), goes = Changed(new[] { Touching(inf, "their infantry") }, new[] { Touching(inf, "their infantry") });
                Check(begins.Count == 1 && Says(begins[0], "infantry", "their infantry") && ends.Count == 1 && Says(ends[0], "infantry", "their infantry") && ends[0] != begins[0] && goes.Count == 0, "contract, changes: contact begun, ended, and gone on (" + Text(begins) + "; " + Text(ends) + "; " + Text(goes) + ")");
                BattleMoment a = Now(10, new[] { inf }), b = Now(40, new[] { inf });
                a.ToCome = 300;
                b.ToCome = 180;
                List<string> come = BattleDesk.Changes(a, b);
                Check(come.Count == 1 && Number(come[0], 180), "contract, changes: 180 men still to come, and no longer 300 (" + Text(come) + ")");
            }

            private void ChangesTheirs()
            {
                BattleFormation inf = F("infantry", 900);
                List<string> Of(BattleFormation[] was, BattleFormation[] now) => Changed(new[] { inf }, new[] { inf }, was, now);
                BattleFormation t = F("their infantry", 1200, 200), far = F("their infantry", 1200, 140);
                List<string> fewer = Of(new[] { t }, new[] { F("their infantry", 1100, 200) });
                Check(fewer.Count == 1 && Says(fewer[0], "their infantry") && Number(fewer[0], 100) && Number(fewer[0], 1100), "battle-talk.wake-says: their infantry has 100 men fewer, 1,100 now (" + Text(fewer) + ")");
                List<string> gone = Of(new[] { t, F("their cavalry 2", 60) }, new[] { t }), fresh = Of(new[] { t }, new[] { t, F("their cavalry 2", 60) });
                Check(gone.Count == 1 && Says(gone[0], "their cavalry 2") && fresh.Count == 1 && Says(fresh[0], "their cavalry 2") && gone[0] != fresh[0], "battle-talk.wake-says: a formation of mine is gone, or new (" + Text(gone) + "; " + Text(fresh) + ")");
                List<string> moved = Of(new[] { t }, new[] { far });
                Check(moved.Count == 1 && Says(moved[0], "their infantry") && Number(moved[0], 140), "contract, changes: their infantry moved 60 m: its new place (" + Text(moved) + ")");
                // before the fight nobody says where mine stand: when it begins, that is no movement
                BattleFormation blind = F("their infantry", 1200);
                blind.At = blind.Map = blind.Facing = blind.Heading = null;
                blind.Shape = null;
                List<string> seen = Of(new[] { blind }, new[] { t }), unseen = Of(new[] { t }, new[] { blind });
                Check(seen.Count == 0 && unseen.Count == 0, "contract, changes: a formation of mine whose place wasn't told before: no line about places or shapes (" + Text(seen) + "; " + Text(unseen) + ")");
            }

            private void ChangesUnknown()
            {
                BattleFormation inf = F("infantry", 900);
                foreach (int? no in new int?[] { -1, null })
                {
                    BattleFormation odd = Lost(inf, 0);
                    odd.Men = -1;
                    odd.Had = odd.Fallen = odd.Fled = no;
                    List<string> from = Changed(new[] { odd }, new[] { inf }), to = Changed(new[] { inf }, new[] { odd });
                    Check(from.Count == 0 && to.Count == 0, "contract, changes: numbers that aren't known in one of the two moments (" + (no == null ? "missing" : "-1") + ") give no line, and are no formation gone (" + Text(from) + "; " + Text(to) + ")");
                }
                BattleFormation half = Lost(inf, 30);
                half.Fled = -1;
                List<string> lost = Changed(new[] { inf }, new[] { half });
                Check(!lost.Any(l => Number(l, -1) || Number(l, 29)), "contract, changes: 30 fell and how many fled isn't known: no line reckons with the -1 (" + Text(lost) + ")");
                BattleFormation mine = F("their infantry", 1200, 200), blurred = F("their infantry", -1, 200);
                List<string> theirs = Changed(new[] { inf }, new[] { inf }, new[] { mine }, new[] { blurred }), back = Changed(new[] { inf }, new[] { inf }, new[] { blurred }, new[] { mine });
                Check(theirs.Count == 0 && back.Count == 0, "contract, changes: nor for one of mine whose men can't be counted for a while (" + Text(theirs) + "; " + Text(back) + ")");
                BattleMoment a = Now(10, new[] { inf }), b = Now(40, new[] { inf });
                a.ToCome = -1;
                b.ToCome = 200;
                List<string> come = BattleDesk.Changes(a, b), first = BattleDesk.Changes(null, b);
                Check(come.Count == 0 && first != null && first.Count == 0, "contract, changes: nothing to compare with: no line (" + Text(come) + "; " + Text(first) + ")");
            }

            // ---------- names ----------

            private void Names()
            {
                var n = new BattleNames();
                string inf = n.Own(0, "infantry"), arc = n.Own(1, "archers"), two = n.Own(4, "infantry"), horse = n.Own(3, "horse archers");
                Check(inf == "infantry" && arc == "archers" && horse == "horse archers" && two == "infantry 2", "contract, names: the first of a kind bears its kind, the second a 2 (" + string.Join(", ", inf, arc, two, horse) + ")");
                Check(n.Own(0, "infantry") == inf && n.Own(4, "infantry") == two && n.Own(0, "cavalry") == inf, "contract, names: a formation keeps its name as long as it is there, also when its men change");
                Check(n.Slot(inf) == 0 && n.Slot(" " + two.ToUpperInvariant() + " ") == 4 && n.Slot("left wing") == null && n.Slot(null) == null, "contract, names: from a name back to its formation, without regard to capitals and to spaces at the ends");
                n.Gone(0);
                string next = n.Own(0, "infantry");
                Check(n.Slot(inf) == null && !Same(next, inf) && !Same(next, two) && next == "infantry 3" && n.Slot(next) == 0, "contract, names: once it is gone its name leads nowhere, and the next formation in that slot gets a new one (" + next + ")");
                var given = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { inf, arc, two, horse, next };
                bool twice = false;
                for (int i = 0; i < 40; i++) { n.Gone(i % 3); twice |= !given.Add(n.Own(i % 3, "infantry")); }
                Check(!twice, "contract, names: forty formations later no name was given twice");
                n.Gone(77);

                string their = n.Theirs(1, 0, "infantry"), other = n.Theirs(2, 0, "infantry"), bows = n.Theirs(1, 1, "archers");
                Check(their == "their infantry" && bows == "their archers" && other == "their infantry 2" && n.Theirs(1, 0, "infantry") == their && n.Theirs(2, 0, "cavalry") == other, "contract, names: mine are \"their ...\", each team's apart, and kept (" + string.Join(", ", their, other, bows) + ")");
                n.GoneTheirs(1, 0);
                string later = n.Theirs(1, 0, "infantry");
                Check(later == "their infantry 3" && n.Theirs(2, 0, "infantry") == other, "contract, names: a formation of mine that is gone gives its name to nobody (" + later + ")");
                Check(n.Slot(other) == null, "contract, names: a name of mine leads to none of its own formations");
            }

            private void NamesCalled()
            {
                var n = new BattleNames();
                string inf = n.Own(0, "infantry"), arc = n.Own(1, "archers");
                Check(n.Call(0, "Left Wing") && Same(n.Own(0, "infantry"), "left wing") && n.Slot("left wing") == 0 && n.Slot(inf) == null, "contract, names: the agent calls a formation as it likes, and from then on that is its name (" + n.Own(0, "infantry") + ")");
                Check(!n.Call(1, "left wing ") && n.Own(1, "archers") == arc && !n.Call(1, "INFANTRY"), "contract, names: a name that was used before in this battle isn't given again, nor one it had itself");
                Check(n.Call(0, "left wing") && n.Slot("left wing") == 0, "contract, names: the name it has already is no fault");
                n.Gone(0);
                Check(!n.Call(1, "left wing") && !Same(n.Own(0, "infantry"), "left wing") && !Same(n.Own(5, "infantry"), "infantry"), "contract, names: also after that formation is gone, and its first name isn't free again either");
                Check(!n.Call(1, "") && !n.Call(1, "  ") && !n.Call(1, null) && !n.Call(1, "general") && !n.Call(1, "their hill") && n.Own(1, "archers") == arc, "contract, names: an empty name, \"general\" and names that would read as mine are refused");
                Check(n.Call(1, "cavalry") && !Same(n.Own(2, "cavalry"), "cavalry"), "contract, names: a formation that bears another kind's name keeps that name from the next one (" + n.Own(2, "cavalry") + ")");
            }
        }
    }
}
