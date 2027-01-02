using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BannerlordAgents;
using BannerlordAgents.Battle;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using BattleGround = BannerlordAgents.Battle.BattleGround;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The order "shape", with which the enemy's agent and my lieutenant let men stand along a line (ontology/contracts/battle-shaped.md, section 7): how it is read and refused, what comes back, when the line is reached, how several
        /// share one, and what ends it. The first half needs no game types; the second runs on the game's own formations, on the bench of MyFormationsUnit, TheirAgentUnit and MySiegeUnit. Written from the entries and the contracts
        /// alone; each check begins with the id of the entry it tests, or with "contract". A refusal is looked at for the names in it, never for its wording.
        /// </summary>
        private static void ShapedOrdersUnitTests(string root)
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            if (GroupPieces.First) try { CultureInfo.CurrentCulture = new CultureInfo("de-DE"); new ShapedOrdersBench().Run(); }
            finally { CultureInfo.CurrentCulture = was; }
            AppDomain own = AppDomain.CreateDomain("lines the agents give", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunShaped(Path.Combine(root, "shaped-orders"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        /// <summary>The order as it is read and checked, without the game's types.</summary>
        private sealed class ShapedOrdersBench
        {
            public void Run()
            {
                foreach (Action part in new Action[] { Along, NoLine, Shapes, Widths, Edges, Faces, NextOrder, InAWrittenOrder, BesideScatter, NoUse, AnythingAtAll, KnownPlaces, UnknownPlaces, InTheField, OnlyAsked, TheseChecksBite })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }

            // ---------- helpers ----------

            private static readonly bool[] Both = { false, true };
            private static string Who(bool mine) => mine ? "my lieutenant" : "the enemy's agent";
            private static string Text(IEnumerable<string> l) => l == null ? "null" : l.Any() ? string.Join(" / ", l) : "nothing";
            private static bool Says(string line, params string[] any) => line != null && any.Any(w => line.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            private static string Q(string s) => s.Replace('\'', '"');
            private static BattleAnswer Read(string json, bool mine)
            {
                try { return BattleAnswers.Read(Q(json), mine: mine); }
                catch (Exception e)
                {
                    Check(false, "contract: Read never throws (" + e.GetType().Name + " from " + json + ")");
                    return new BattleAnswer { Men = new List<BattleMove>(), Place = new List<BattlePlacing>(), Orders = new List<BattleOrder>(), Faults = new List<string>() };
                }
            }
            /// <summary>A line for the infantry, and after it something else for the archers, which has to count whatever becomes of the line.</summary>
            private static BattleAnswer Line(string rest, bool mine) => Read("{'orders': [{'formation': 'infantry', 'do': 'shape'" + (rest == "" ? "" : ", " + rest) + "}, {'formation': 'archers', 'do': 'stop'}]}", mine);
            private static BattleOrder Of(BattleAnswer a) => a.Orders.FirstOrDefault(o => o.Formation == "infantry");
            private static bool Rest(BattleAnswer a) => a.Orders.Count(o => o.Formation == "archers" && o.Do == "stop") == 1;
            private static string P(BattleSpot s) => s == null ? "null" : s.Point != null ? "[" + string.Join(", ", s.Point.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture))) + "]" : s.Name ?? s.By + " m " + s.Where + " " + s.Of;
            private static string Told(BattleAnswer a) { BattleOrder o = Of(a); return (o == null ? "no order" : (o.Along == null ? "no line" : string.Join(" - ", o.Along.Select(P))) + ", shape " + (o.Shape ?? "open") + ", width " + (o.Width?.ToString("0.##", CultureInfo.InvariantCulture) ?? "open") + ", edge " + (o.Edge ?? "open") + ", face " + Way(o.Face)) + "; faults: " + Text(a.Faults); }
            private static string Way(BattleFacing f) => f == null ? "open" : f.Word ?? f.At ?? (f.Dir == null ? "empty" : string.Join("/", f.Dir.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture))));
            private static bool Is(BattleOrder o, params string[] places) => o?.Along != null && o.Along.Select(P).SequenceEqual(places);

            /// <summary>What is wrong with an order for a line that has been read; null when nothing is.</summary>
            private static string Wrong(BattleOrder o)
            {
                if (o.Along == null || o.Along.Count == 0) return "no places";
                if (o.Along.Count > 12) return o.Along.Count + " places";
                foreach (BattleSpot s in o.Along) if (s == null || (s.Point != null ? 1 : 0) + (!string.IsNullOrWhiteSpace(s.Name) ? 1 : 0) + (s.Of != null ? 1 : 0) != 1 || s.Point != null && (s.Point.Length != 2 || s.Point.Any(v => double.IsNaN(v) || double.IsInfinity(v)))) return "half a place, " + P(s);
                if (o.Along.Count == 1 && o.Along[0].Name == null) return "one point alone";
                if (o.Shape != null && o.Shape != "line" && o.Shape != "shield wall") return "shape " + o.Shape;
                if (o.Edge != null && o.Edge != "inner" && o.Edge != "outer") return "edge " + o.Edge;
                if (o.Width != null && (double.IsNaN(o.Width.Value) || double.IsInfinity(o.Width.Value))) return "width " + o.Width;
                if (o.Face != null && (o.Face.Dir == null && string.IsNullOrWhiteSpace(o.Face.Word) && string.IsNullOrWhiteSpace(o.Face.At) || o.Face.Dir != null && Math.Abs(Math.Sqrt(o.Face.Dir.Sum(v => v * v)) - 1) > 1e-6)) return "half a facing";
                return null;
            }

            private static void Good(string entry, string what, string rest, Func<BattleOrder, bool> test)
            {
                foreach (bool mine in Both)
                {
                    BattleAnswer a = Line(rest, mine);
                    BattleOrder o = Of(a);
                    Check(a.Faults.Count == 0 && Rest(a) && o != null && o.Do == "shape" && Wrong(o) == null && test(o), entry + ": " + Who(mine) + " gives " + what + ": it is read (" + Told(a) + ")");
                }
            }
            /// <summary>The whole order is left out: one fault that names the formation, and the next order counts. Then: the fault says what is wrong.</summary>
            private static void Out(string entry, string what, string rest, params string[] says)
            {
                foreach (bool mine in Both)
                {
                    BattleAnswer a = Line(rest, mine);
                    Check(Of(a) == null && a.Faults.Count == 1 && Says(a.Faults[0], "infantry") && Rest(a), entry + ": " + Who(mine) + " gives " + what + ": no line; it is left out with one fault that names the formation, and the next order counts (" + Told(a) + ")");
                    Check(a.Faults.Any(f => Says(f, says)), "contract, a fault: " + what + ": " + Who(mine) + " is told what is wrong, by the word " + string.Join(" or ", says.Select(s => "\"" + s + "\"")) + " (" + Text(a.Faults) + ")");
                }
            }
            /// <summary>One part can't be read: it is dropped with a fault that names the formation and that part, and the line counts.</summary>
            private static void Dropped(string entry, string what, string rest, Func<BattleOrder, bool> gone, params string[] says)
            {
                foreach (bool mine in Both)
                {
                    BattleAnswer a = Line("'along': ['left wall', 'gate'], " + rest, mine);
                    BattleOrder o = Of(a);
                    Check(o != null && gone(o) && Is(o, "left wall", "gate") && Rest(a), entry + ": " + Who(mine) + " gives " + what + ": that part is dropped, and the line counts (" + Told(a) + ")");
                    Check(a.Faults.Count == 1 && Says(a.Faults[0], "infantry") && Says(a.Faults[0], says), "contract, a fault: " + what + ": " + Who(mine) + " is told so in one fault that names the formation and " + string.Join(" or ", says.Select(s => "\"" + s + "\"")) + " (" + Text(a.Faults) + ")");
                }
            }

            // ---------- the order read ----------

            private static string List(int n, Func<int, string> one) => "'along': [" + string.Join(", ", Enumerable.Range(1, n).Select(one)) + "]";

            private void Along()
            {
                const string id = "battle-shaped.as-points";
                Good(id, "two places by name", "'along': ['left wall', 'gate']", o => Is(o, "left wall", "gate"));
                Good(id, "three spots", "'along': ['spot 3', 'spot 1', 'spot 2']", o => Is(o, "spot 3", "spot 1", "spot 2"));
                Good(id, "two points in metres", "'along': [[40, -20], [40.5, 20]]", o => Is(o, "[40, -20]", "[40.5, 20]"));
                Good(id, "points whose numbers are written as text", "'along': [['40', '-12.5'], ['50', '0']]", o => Is(o, "[40, -12.5]", "[50, 0]"));
                Good(id, "names, spots and metres in one line, in their order", "'along': [[10, 20], 'left wall', 'spot 3', [30, -5], 'gate']", o => Is(o, "[10, 20]", "left wall", "spot 3", "[30, -5]", "gate"));
                Good(id, "the same place twice, for a ring", "'along': [[0, 0], [10, 0], [10, 10], [0, 0]]", o => o.Along.Count == 4 && P(o.Along[0]) == P(o.Along[3]));
                Good("contract 7.1", "one place without the list", "'along': 'left wall'", o => Is(o, "left wall"));
                Good("battle-shaped.one-name", "one name in the list", "'along': ['left wall']", o => Is(o, "left wall"));
                Good("contract 7.1", "eleven places", List(11, i => "'place " + i + "'"), o => o.Along.Count == 11 && P(o.Along[10]) == "place 11");
                Good("contract 7.1", "twelve places, the most there may be", List(12, i => "'place " + i + "'"), o => o.Along.Count == 12 && P(o.Along[0]) == "place 1" && P(o.Along[11]) == "place 12");
                Good("contract 7.1", "twelve points", List(12, i => "[" + 10 * i + ", " + -i + "]"), o => o.Along.Count == 12 && P(o.Along[11]) == "[120, -12]");
                foreach (bool mine in Both)
                {
                    BattleOrder o = Of(Line("'along': ['left wall', [40, -20]], 'shape': 'shield wall', 'width': 30", mine));
                    Check(o != null && Says(o.Said, "infantry") && Says(o.Said, "shape") && Says(o.Said, "left wall") && Says(o.Said, "40") && Says(o.Said, "-20") && Says(o.Said, "shield wall") && Says(o.Said, "30"), "battle-talk.wake-says: said in words, the line of " + Who(mine) + " names the formation, its places, its shape and its width (" + o?.Said + ")");
                }
            }

            private void NoLine()
            {
                Out("contract 7.1", "a line without \"along\"", "", "along");
                Out("contract 7.1", "\"along\" with null", "'along': null", "along");
                Out("contract 7.1", "an empty list", "'along': []", "along");
                Out("contract 7.1", "thirteen places", List(13, i => "'place " + i + "'"), "12", "twelve");
                Out("contract 7.1", "thirteen points", List(13, i => "[" + i + ", 0]"), "12", "twelve");
                Out("contract 7.1", "forty points", List(40, i => "[" + i + ", 0]"), "12", "twelve");
                Out("contract 7.1", "one point in the list, which has no length", "'along': [[40, -20]]", "along", "line");
                Out("contract 7.1", "one point without the list", "'along': [40, -20]", "along", "line");
                foreach (string bad in new[] { "[[10, 0], [30]]", "[[10, 0], []]", "[['far', 0], [10, 0]]", "[[10, 0], [20, 0, 5]]", "[[10, 0], null]", "[[10, 0], true]", "[[10, 0], '']", "[12, [10, 0]]", "[[10, 0], {'by': 4}]", "[['left wall'], 'gate']", "12", "true", "''", "{}" })
                    Out("contract 7.1", "\"along\": " + Q(bad), "'along': " + bad, "along", "line");
            }

            private void Shapes()
            {
                Good("contract 7.2", "no shape", "'along': ['left wall']", o => o.Shape == null);
                Good("contract 7.2", "null for the shape", "'along': ['left wall'], 'shape': null", o => o.Shape == null);
                foreach (string shape in new[] { "line", "shield wall" }) Good("contract 7.2", "the shape \"" + shape + "\"", "'along': ['left wall'], 'shape': '" + shape + "'", o => o.Shape == shape);
                foreach (string shape in new[] { "wedge", "loose", "circle", "square", "column", "scattered", "triangle" }) Dropped("contract 7.2", "the shape \"" + shape + "\"", "'shape': '" + shape + "'", o => o.Shape == null, "shape", shape);
                foreach (string shape in new[] { "5", "['line']", "true" }) Dropped("contract 7.2", "\"shape\": " + Q(shape), "'shape': " + shape, o => o.Shape == null, "shape");
            }

            private void Widths()
            {
                Good("contract 7.1", "a width", "'along': ['left wall'], 'width': 30", o => o.Width == 30 && !o.Fit);
                Good("contract 7.1", "a width written as text", "'along': ['left wall'], 'width': '12.5'", o => o.Width == 12.5);
                Good("contract 7.1", "null for the width", "'along': ['left wall'], 'width': null", o => o.Width == null && !o.Fit);
                foreach (string bad in new[] { "'broad'", "[3]", "true" }) Dropped("contract 7.1", "\"width\": " + Q(bad), "'width': " + bad, o => o.Width == null && !o.Fit, "width");
                Dropped("contract 7.1", "a width of \"fit\", though a line's width is metres", "'width': 'fit'", o => o.Width == null && !o.Fit, "width");
            }

            private void Edges()
            {
                foreach (string edge in new[] { "inner", "outer" }) Good("contract 7.3", "the " + edge + " edge", "'along': ['left wall'], 'edge': '" + edge + "'", o => o.Edge == edge);
                Good("contract 7.3", "no edge", "'along': ['left wall']", o => o.Edge == null);
                foreach (string bad in new[] { "'upper'", "'left'", "''", "5", "['inner']" }) Dropped("contract 7.3", "\"edge\": " + Q(bad), "'edge': " + bad, o => o.Edge == null, "edge");
            }

            private void Faces()
            {
                const string id = "battle-shaped.agent-faces", line = "'along': [[40, -20], [40, 20]], 'face': ";
                Good(id, "a direction", line + "[0.6, -0.8]", o => o.Face?.Dir != null && Math.Abs(o.Face.Dir[0] - 0.6) < 1e-6 && Math.Abs(o.Face.Dir[1] + 0.8) < 1e-6 && o.Face.At == null);
                Good(id, "a direction of another length", line + "[30, 40]", o => o.Face?.Dir != null && Math.Abs(o.Face.Dir[0] - 0.6) < 1e-6 && Math.Abs(o.Face.Dir[1] - 0.8) < 1e-6);
                Good(id, "\"enemy\"", line + "'enemy'", o => o.Face?.Word == "enemy" && o.Face.At == null);
                foreach (string name in new[] { "yard", "outer gate", "left", "right", "spot 3" }) Good(id, "the name of a place or a side they shall look at, \"" + name + "\"", line + "'" + name + "'", o => o.Face?.At == name && o.Face.Dir == null);
                Good(id, "no facing", "'along': [[40, -20], [40, 20]]", o => o.Face == null);
                foreach (string bad in new[] { "[1]", "[0, 0]", "['a', 'b']", "[1, 0, 0]", "''", "5", "{}" }) Dropped("contract 7.3", "\"face\": " + Q(bad), "'face': " + bad, o => o.Face == null, "face", "facing", "look");
            }

            private void NextOrder()
            {
                foreach (bool mine in Both)
                {
                    BattleAnswer a = Line("'along': ['left wall'], 'then': {'do': 'charge', 'target': 'their infantry'}", mine);
                    Check(a.Faults.Count == 0 && Of(a)?.Then?.Do == "charge" && Of(a).Then.Target == "their infantry", "contract 7.6: a line of " + Who(mine) + " with an order that follows it (" + Told(a) + "; then " + Of(a)?.Then?.Do + ")");
                    a = Line("'along': ['left wall'], 'then': {'do': 'dance'}", mine);
                    Check(a.Faults.Count == 1 && Of(a) != null && Of(a).Then == null, "contract, odd cases: a next order that is none is dropped with a fault, and the line of " + Who(mine) + " counts (" + Told(a) + ")");
                    string First(string then) => "{'orders': [{'formation': 'infantry', 'do': 'go', 'at': [10, 0], 'then': " + then + "}]}";
                    a = Read(First("{'do': 'shape', 'along': ['left wall', 'gate'], 'shape': 'shield wall', 'edge': 'inner', 'width': 20}"), mine);
                    BattleOrder n = Of(a)?.Then;
                    Check(a.Faults.Count == 0 && n?.Do == "shape" && Is(n, "left wall", "gate") && n.Shape == "shield wall" && n.Edge == "inner" && n.Width == 20 && n.Formation == null, "battle-shaped.as-points: a line as the next order of " + Who(mine) + ", with all that belongs to it (" + (n == null ? "none" : n.Said) + "; faults: " + Text(a.Faults) + ")");
                    foreach (string bad in new[] { "{'do': 'shape'}", "{'do': 'shape', 'along': [[1, 2]]}", "{'do': 'shape', " + List(13, i => "'p" + i + "'") + "}" })
                    {
                        a = Read(First(bad), mine);
                        Check(a.Faults.Count == 1 && Of(a)?.Do == "go" && Of(a).Then == null, "contract, odd cases: " + (bad.Length > 60 ? "a next line of thirteen places" : Q(bad) + " as the next order") + " of " + Who(mine) + " is dropped with a fault, and the march before it counts (" + (Of(a)?.Then == null ? "no next order" : "next: " + Of(a).Then.Said) + "; " + Text(a.Faults) + ")");
                    }
                }
            }

            private void InAWrittenOrder()
            {
                BattleWritten W(string order, out List<string> f) => BattleWritten.Read(Q("{'name': 'my line', 'start': 'a', 'steps': {'a': {'order': " + order + ", 'rules': [{'if': 'done', 'go_on': 'b'}]}, 'b': {'order': {'do': 'charge'}, 'rules': [{'if': 'seconds_in_step > 9', 'end': true}]}}}"), out f);
                foreach (string rest in new[] { "'along': ['left wall']", "'along': 'left wall', 'shape': 'shield wall'", "'along': [[40, -20], [40, 20]], 'shape': 'line', 'width': 30, 'face': 'enemy'", "'along': ['left wall', 'gate'], 'edge': 'inner'", "'along': [[40, -20], [40, 20]], 'face': 'yard'" })
                {
                    BattleWritten w = W("{'do': 'shape', " + rest + "}", out List<string> f);
                    Check(w != null && (f == null || f.Count == 0), "contract 7.6: a line is allowed in a step of a written order: " + Q(rest) + " (" + (w == null ? "not read" : "read") + "; " + Text(f) + ")");
                }
                foreach (var (what, order) in new[] { ("without its places", "{'do': 'shape'}"), ("of thirteen places", "{'do': 'shape', " + List(13, i => "'p" + i + "'") + "}"), ("of one point", "{'do': 'shape', 'along': [[4, 5]]}") })
                {
                    BattleWritten w = W(order, out List<string> f);
                    Check(w == null && f != null && f.Count >= 1, "contract 7.1: a step with a line " + what + " is a fault of the written order (" + (w == null ? "not read" : "read") + "; " + Text(f) + ")");
                }
            }

            /// <summary>Told to face something beside scatter, or as an order by itself.</summary>
            private void BesideScatter()
            {
                foreach (bool mine in Both)
                    foreach (var (what, rest, test) in new (string, string, Func<BattleOrder, bool>)[]
                    {
                        ("where they stand, the enemy", "'do': 'stop', 'shape': 'scattered', 'face': 'enemy'", o => o.Face?.Word == "enemy"),
                        ("at a place, the enemy", "'do': 'go', 'at': 'left wall', 'shape': 'scattered', 'face': 'enemy'", o => o.Face?.Word == "enemy" && o.At?.Name == "left wall"),
                        ("at a place, a direction", "'do': 'go', 'at': 'left wall', 'shape': 'scattered', 'face': [0, -2]", o => o.Face?.Dir != null && Math.Abs(o.Face.Dir[1] + 1) < 1e-6),
                        ("and nothing to face", "'do': 'go', 'at': 'left wall', 'shape': 'scattered'", o => o.Face == null)
                    })
                    {
                        BattleAnswer a = Read("{'orders': [{'formation': 'archers', " + rest + "}]}", mine);
                        BattleOrder o = a.Orders.SingleOrDefault();
                        Check(a.Faults.Count == 0 && o != null && o.Shape == "scattered" && test(o), "battle-shaped.face-enemy: " + Who(mine) + " scatters men " + what + ": it is read whole (" + (o == null ? "no order" : o.Said + ", face " + Way(o.Face)) + "; " + Text(a.Faults) + ")");
                        if (mine && o != null) Check(BattleUnused.Words(o, BattleWritten.Ours) == null, "battle-lieutenant.nothing-dropped: scattered men " + what + ": everything in it has its use (" + (BattleUnused.Words(o, BattleWritten.Ours) ?? "yes") + ")");
                    }
            }

            /// <summary>What a line has no use for is named to me, and what it uses is not.</summary>
            private void NoUse()
            {
                string Named(BattleAnswer a) { BattleOrder o = Of(a); return Text(a.Faults.Concat(o == null ? new string[0] : new[] { BattleUnused.Words(o, BattleWritten.Ours) }.Where(w => w != null))); }
                foreach (string rest in new[] { "'along': ['left wall', 'gate'], 'shape': 'shield wall', 'width': 20, 'edge': 'inner', 'face': 'yard', 'shoot': false, 'why': 'hold', 'then': {'do': 'charge'}", "'along': 'left wall'", "'along': [[1, 2], [30, 4]], 'face': [1, 0], 'ride': 'dismount'" })
                    Check(Named(Line(rest, true)) == "nothing", "battle-lieutenant.nothing-dropped: " + Q(rest) + ": everything in it has its use for a line (" + Named(Line(rest, true)) + ")");
                foreach (var (what, rest) in new[] { ("at", "'at': [10, 0]"), ("side", "'side': 'left'"), ("target", "'target': 'their infantry'"), ("whom", "'whom': 'general'"), ("thing", "'thing': 'ram'"), ("settings", "'settings': {'few': 3}"), ("speed", "'speed': 'fast'") })
                {
                    BattleAnswer a = Line("'along': ['left wall', 'gate'], " + rest, true);
                    Check(Of(a) != null && Is(Of(a), "left wall", "gate") && Says(Named(a), "\"" + what + "\""), "battle-lieutenant.nothing-dropped: \"" + what + "\" means nothing for a line: it is named to me, and the line counts (" + Named(a) + ")");
                }
                foreach (string rest in new[] { "'do': 'go', 'at': [10, 0], 'edge': 'inner'", "'do': 'charge', 'edge': 'outer'", "'do': 'stop', 'along': ['left wall']" })
                {
                    BattleAnswer a = Read("{'orders': [{'formation': 'infantry', " + rest + "}]}", true);
                    string field = rest.Contains("edge") ? "edge" : "along";
                    Check(Of(a) != null && Says(Named(a), "\"" + field + "\""), "battle-lieutenant.nothing-dropped: " + Q(rest) + ": \"" + field + "\" belongs to a line: it is named to me, and the order counts (" + Named(a) + ")");
                }
            }

            /// <summary>Whatever a model writes: reading it never throws, and a line that is left is whole.</summary>
            private void AnythingAtAll()
            {
                const string whole = "{'orders': [{'formation': 'infantry', 'do': 'shape', 'along': ['left wall', [40, -20], 'spot 3', [10, 5]], 'shape': 'shield wall', 'width': 30, 'edge': 'inner', 'face': [3, 4], 'then': {'do': 'shape', 'along': [[1, 2], [3, 4]], 'face': 'yard'}}, {'formation': 'archers', 'do': 'shape', 'along': 'gate', 'shape': 'line', 'face': 'enemy'}]}";
                string[] odd = { "null", "[]", "{}", "''", "-1", "1e9", "true", "[[[]]]", "'\\u0000'", "'wedge'", "[5, 6]", "'left wall'", "0.5", "[null]" };
                var dice = new Random(2727);
                int lines = 0, faults = 0;
                string wrong = null;
                for (int i = 0; i < 1500 && wrong == null; i++)
                {
                    JObject o = JObject.Parse(Q(whole));
                    for (int n = 1 + dice.Next(3); n > 0; n--)
                    {
                        List<JToken> spots = o.Descendants().Where(t => t.Parent != null && !(t is JProperty)).ToList();
                        if (spots.Count > 0) spots[dice.Next(spots.Count)].Replace(JToken.Parse(Q(odd[dice.Next(odd.Length)])));
                    }
                    string json = o.ToString(Newtonsoft.Json.Formatting.None);
                    if (dice.Next(4) == 0) json = json.Remove(dice.Next(json.Length), 1);
                    try
                    {
                        BattleAnswer a = BattleAnswers.Read(json, mine: i % 2 == 0);
                        faults += a.Faults.Count;
                        foreach (BattleOrder first in a.Orders)
                            for (BattleOrder l = first; l != null; l = l.Then)
                                if (l.Do == "shape") { lines++; if (Wrong(l) != null) wrong = Wrong(l) + " from " + json; }
                    }
                    catch (Exception e) { wrong = e.GetType().Name + " from " + json; }
                }
                Check(wrong == null && lines > 1000 && faults > 500, "contract 7.1: 1,500 answers with odd values in them: none throws, and every line that is left is whole (" + (wrong ?? lines + " lines, " + faults + " faults") + ")");
            }

            // ---------- can it be given? ----------

            private static BattleFormation F(string name, int men, double ahead, string kind = "infantry") => new BattleFormation
            {
                Name = name, Kind = kind, Men = men, Had = men, Fallen = 0, Fled = 0, At = new[] { ahead, 0 }, Map = new[] { 500, 600 + ahead }, Facing = new[] { 1.0, 0 }, Heading = new[] { 1.0, 0 }, Shape = "line", Width = 60, Depth = 6, Morale = 60, Contact = new List<string>()
            };
            private static BattleMoment Now() => new BattleMoment { T = 50, Own = new List<BattleFormation> { F("infantry", 780, 0), F("archers", 200, -20, "archers"), F("cavalry", 0, 0, "cavalry") }, Theirs = new List<BattleFormation> { F("their infantry", 1200, 200) } };
            private static BattleThing T(string name, string kind, string side, double x, double y, double? width = null, string state = null) => new BattleThing { Name = name, Kind = kind, Side = side, State = state, X = x, Y = y, Width = width };
            /// <summary>Ground 300 wide and 400 deep; the army stands at 500, 600, and ahead is up the map. The castle lies ahead.</summary>
            private static BattleGround Castle(bool siege = true) => new BattleGround
            {
                X = 500, Y = 600, Ax = 0, Ay = 1, Siege = siege, GateSide = "middle", Edge = new[] { 400.0, 500, 700, 500, 700, 900, 400, 900 }, Things = new List<BattleThing>
                {
                    T("outer gate", "gate", "middle", 500, 800, 4, "shut"), T("left wall", "wall", "left", 460, 800, 14, "whole"), T("wall stretch 3", "place", null, 440, 810, 20), T("left ladder 1", "ladder", "left", 455, 795, null, "standing"), T("ram", "ram", "middle", 500, 700), T("north post", "post", null, 520, 810, 10),
                    T("yard", "place", null, 500, 860, 30), T("north hill", "place", null, 520, 700)
                },
                Spots = new List<BattleThing> { T("spot 3", "place", null, 520, 700, 12), T("spot 4", "place", null, 540, 700, 12) }
            };

            private static string Ask(string rest, BattleGround ground, bool mine = false, string formation = "infantry")
            {
                BattleOrder o = Read("{'orders': [{'formation': '" + formation + "', 'do': 'shape', " + rest + "}]}", mine).Orders.SingleOrDefault();
                if (o == null) return "?? not read: " + rest;
                try { return BattleCheck.Order(o, Now(), ground); } catch (Exception e) { return "?? " + e.GetType().Name + ": " + e.Message; }
            }
            private static void Given(string entry, string what, string rest, BattleGround ground) { string why = Ask(rest, ground); Check(why == null, entry + ": " + what + ": it is given (" + (why ?? "yes") + ")"); }
            private static void Refused(string entry, string what, string rest, BattleGround ground, params string[] names)
            {
                string why = Ask(rest, ground);
                Check(why != null && !why.StartsWith("??") && (names.Length == 0 || Says(why, names)), entry + ": " + what + ": it isn't given, and the reason names " + (names.Length == 0 ? "something" : string.Join(" or ", names.Select(n => "\"" + n + "\""))) + " (" + (why ?? "it was given") + ")");
            }

            private void KnownPlaces()
            {
                BattleGround c = Castle();
                foreach (var (what, rest) in new[]
                {
                    ("a wall alone", "'along': ['left wall']"), ("a gate alone, for the walk above it", "'along': 'outer gate'"), ("a stretch of wall alone", "'along': ['wall stretch 3']"), ("from the wall to the gate", "'along': ['left wall', 'outer gate']"), ("names in capitals and with a space", "'along': ['Left Wall ', 'OUTER gate']"),
                    ("two spots", "'along': ['spot 3', 'spot 4']"), ("a place, a spot and metres", "'along': ['yard', 'spot 3', [60, 10]]"), ("metres inside the edge", "'along': [[60, 0], [60, 40]]"), ("the look at a place", "'along': [[60, 0], [60, 40]], 'face': 'yard'"), ("the look at a side", "'along': [[60, 0], [60, 40]], 'face': 'left'"),
                    ("the look at the enemy", "'along': [[60, 0], [60, 40]], 'face': 'enemy'"), ("a width of 1 m", "'along': ['left wall'], 'width': 1"), ("a width of 1,000 m", "'along': ['left wall'], 'width': 1000")
                }) Given("battle-shaped.as-points", what, rest, c);
                foreach (var (what, rest) in new[] { ("a width of 0.9 m", "'along': ['left wall'], 'width': 0.9"), ("no width at all", "'along': ['left wall'], 'width': 0"), ("a width below nothing", "'along': ['left wall'], 'width': -20"), ("a width of 1,000.5 m", "'along': ['left wall'], 'width': 1000.5") })
                    Refused("contract, odd cases", what, rest, c, "wid");
            }

            private void UnknownPlaces()
            {
                BattleGround c = Castle();
                foreach (var (what, rest, name) in new[]
                {
                    ("a place nobody knows, alone", "'along': ['east wall']", "east wall"), ("the first of two", "'along': ['east wall', 'left wall']", "east wall"), ("the last of three", "'along': ['left wall', [60, 0], 'east wall']", "east wall"), ("a spot nobody knows", "'along': ['spot 3', 'spot 9']", "spot 9"),
                    ("a point outside the field's edge", "'along': [[60, 0], [900, 0]]", ""), ("the first point outside", "'along': [[60, 400], [60, 0]]", ""), ("a look at a place nobody knows", "'along': [[60, 0], [60, 40]], 'face': 'east tower'", "east tower")
                }) if (name == "") Refused("battle-orders.checked", what, rest, c); else Refused("battle-orders.checked", what, rest, c, name);
                foreach (var (formation, what) in new[] { ("cavalry", "a formation without men"), ("reserve", "a formation nobody knows"), ("their infantry", "one of mine, from the enemy's agent") })
                {
                    string why = Ask("'along': ['left wall']", c, false, formation);
                    Check(why != null && Says(why, formation), "battle-orders.checked: a line for " + what + ": it isn't given, and the reason names it (" + (why ?? "it was given") + ")");
                }
            }

            private void InTheField()
            {
                foreach (var (what, ground) in new[] { ("a castle that only stands there as scenery", Castle(false)), ("nothing with a name", new BattleGround { X = 500, Y = 600, Ax = 0, Ay = 1 }) })
                {
                    Refused("battle-orders.checked", "a line along a wall in the open field, " + what, "'along': ['left wall']", ground, "left wall");
                    Refused("battle-orders.checked", "from open ground to a gate in the open field, " + what, "'along': [[60, 0], 'outer gate']", ground, "outer gate");
                    Given("battle-shaped.any-ground", "a line in metres in the open field, " + what, "'along': [[60, 0], [70, 20], [60, 40]]", ground);
                }
                Given("battle-shaped.as-points", "between two spots in the open field", "'along': ['spot 3', 'spot 4']", Castle(false));
            }

            /// <summary>The question for a line reads the same as its order.</summary>
            private void OnlyAsked()
            {
                BattleOrder o = BattleLines.Asked(JObject.Parse(Q("{'formation': 'archers 3', 'along': ['left wall', [40, -20]], 'shape': 'shield wall', 'width': 30, 'face': 'yard', 'edge': 'inner'}")), out string why);
                Check(why == null && o != null && o.Do == "shape" && o.Formation == "archers 3" && Is(o, "left wall", "[40, -20]") && o.Shape == "shield wall" && o.Width == 30 && o.Face?.At == "yard" && o.Edge == "inner", "contract, the question for a line: it reads every part as the order does (" + (o == null ? "not read: " + why : o.Said) + ")");
                foreach (string bad in new[] { "{'formation': 'archers 3'}", "{'formation': 'archers 3', 'along': []}", "{'formation': 'archers 3', " + List(13, i => "'p" + i + "'") + "}", "{'formation': 'archers 3', 'along': [[1, 2]]}", "{'along': ['left wall']}", "{}" })
                {
                    o = BattleLines.Asked(JObject.Parse(Q(bad)), out why);
                    Check(o == null && !string.IsNullOrWhiteSpace(why), "contract, the question for a line: " + (bad.Length > 70 ? "thirteen places" : Q(bad)) + " can't be asked, and it is said why (" + (o == null ? why ?? "no reason" : o.Said) + ")");
                }
                foreach (var (part, name) in new[] { ("'face': 5", "fac"), ("'shape': ['line']", "shape") })
                {
                    BattleLines.Asked(JObject.Parse(Q("{'formation': 'archers 3', 'along': ['left wall'], " + part + "}")), out why);
                    Check(Says(why, name), "contract 7.3: a question with " + Q(part) + " is refused in words that name it, not passed over (" + (why ?? "nothing said") + ")");
                }
            }

            /// <summary>What these checks go by notices a line that is wrong.</summary>
            private void TheseChecksBite()
            {
                BattleSpot Name(string n) => new BattleSpot { Name = n };
                BattleSpot At(double a, double b) => new BattleSpot { Point = new[] { a, b } };
                foreach (var (what, order, right) in new[]
                {
                    ("a whole one", new BattleOrder { Along = new List<BattleSpot> { Name("left wall"), At(1, 2) }, Shape = "line", Edge = "outer", Width = 4 }, true), ("no places", new BattleOrder(), false), ("an empty list", new BattleOrder { Along = new List<BattleSpot>() }, false),
                    ("thirteen", new BattleOrder { Along = Enumerable.Range(0, 13).Select(i => At(i, 0)).ToList() }, false), ("one point", new BattleOrder { Along = new List<BattleSpot> { At(1, 2) } }, false), ("half a point", new BattleOrder { Along = new List<BattleSpot> { Name("x"), new BattleSpot { Point = new[] { 1.0 } } } }, false),
                    ("a wedge", new BattleOrder { Along = new List<BattleSpot> { Name("x") }, Shape = "wedge" }, false), ("another edge", new BattleOrder { Along = new List<BattleSpot> { Name("x") }, Edge = "upper" }, false), ("a facing without any", new BattleOrder { Along = new List<BattleSpot> { Name("x") }, Face = new BattleFacing() }, false)
                }) Check(Wrong(order) == null == right, "these checks: they " + (right ? "pass " : "notice ") + what + " (" + (Wrong(order) ?? "nothing wrong") + ")");
            }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunShaped(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoShaped(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoShaped(string dir)
        {
            try { new Field(Check, dir).RunShaped(); }
            catch (Exception e) { Check(false, "contract: a line could be given on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        /// <summary>Flat ground, 5 m high, on which men can stand everywhere: what the bench's engine is, for a line drawn on it by hand.</summary>
        private sealed class FlatGround : IShapedGround
        {
            public bool Stand(double x, double y, double near, out double z) { z = 5; return Math.Abs(near - 5) <= 1.2; }
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) => true;
            public bool Held(double x, double y, double z) => false;
        }

        private sealed partial class Field
        {
            // ---------- what this bench needs besides that of my formations ----------

            private BattleShaped _shaped;                      // the part that looks after men along a line; the game adds it to every battle
            private static Field _beat;
            private static void LooksAfter(float dt) => _beat?._shaped?.OnMissionTick(dt);
            private static Func<Vec2, bool> _hole;             // ground nobody can stand on; null: none
            private static void HoleMesh(TaleWorlds.Engine.WorldPosition __instance, ref UIntPtr __result) { if (_hole != null && _hole(__instance.AsVec2)) __result = UIntPtr.Zero; }
            private static void HoleFace3(ref PathFaceRecord __0, Vec3 __1) { if (_hole != null && _hole(__1.AsVec2)) __0 = PathFaceRecord.NullFaceRecord; }
            private static void HoleFace2(ref PathFaceRecord __0, Vec2 __1) { if (_hole != null && _hole(__1)) __0 = PathFaceRecord.NullFaceRecord; }
            private static readonly Dictionary<Agent, int> Sights = new Dictionary<Agent, int>();   // the game's own count: how each man last saw his target
            private static bool Sight(Agent __instance, ref AITargetVisibilityState __result) { __result = (AITargetVisibilityState)(Sights.TryGetValue(__instance, out int s) ? s : 0); return false; }

            private static bool _breaks;                       // our part breaks as soon as an order asks it for a line
            private static void ShapedBreaks() { if (_breaks) throw new InvalidOperationException("made up"); }

            /// <summary>The bench's men are bare: their file and rank would be 0 and 0, the first place of the front. In the game a new man has none, -1, until his formation gives him one.</summary>
            private static void NoRankYet(Agent __instance) { if (__instance.Formation != null) return; var u = (IFormationUnit)__instance; u.FormationFileIndex = -1; u.FormationRankIndex = -1; }

            private void ForLines()
            {
                var h = new Harmony("smoketest.shaped-orders");
                HarmonyMethod Mine(string name) => new HarmonyMethod(typeof(Field).GetMethod(name, All));
                foreach (Type t in new[] { typeof(BattleMine), typeof(BattleAgent) }) h.Patch(AccessTools.DeclaredMethod(t, "OnMissionTick"), prefix: Mine("LooksAfter"));
                h.Patch(AccessTools.Method(typeof(BattleAgent).Assembly.GetType("BannerlordAgents.Ui"), "Say"), prefix: Mine("Shown"));
                foreach (MethodInfo m in typeof(TaleWorlds.Engine.WorldPosition).GetMethods(All).Where(m => m.ReturnType == typeof(UIntPtr) && m.Name.Contains("NavMesh"))) h.Patch(m, postfix: Mine("HoleMesh"));
                foreach (MethodInfo m in typeof(TaleWorlds.Engine.Scene).GetMethods(All).Where(m => m.Name == "GetNavMeshFaceIndex")) h.Patch(m, postfix: Mine(m.GetParameters()[1].ParameterType == typeof(Vec2) ? "HoleFace2" : "HoleFace3"));
                h.Patch(AccessTools.Method(typeof(Agent), "GetLastTargetVisibilityState"), prefix: Mine("Sight"));
                h.Patch(AccessTools.Method(typeof(BattleShaped), "Work"), prefix: Mine("ShapedBreaks"));
                h.Patch(AccessTools.PropertySetter(typeof(Agent), "Formation"), prefix: Mine("NoRankYet"));
                var sizes = (float[])typeof(ManagedParameters).GetFields(All).First(f => f.FieldType == typeof(float[])).GetValue(ManagedParameters.Instance);   // how broad a man and a horse are
                sizes[(int)ManagedParametersEnum.BipedalRadius] = 0.38f; sizes[(int)ManagedParametersEnum.QuadrupedalRadius] = 0.76f;
                GroupPieces.SetUp(_check, ShapedDoors.Install() && string.IsNullOrEmpty(ShapedDoors.Fault), "contract 5: the game's own questions about a man's place are found and answered by us (" + (string.IsNullOrEmpty(ShapedDoors.Fault) ? "all" : ShapedDoors.Fault) + ")");
            }
            private void PartForLines()
            {
                _shaped = (BattleShaped)Activator.CreateInstance(typeof(BattleShaped), All, null, new object[] { BattleOptions.Read(new[] { "battle_shaped = on", "battle_scatter = on" }) }, null);
                Set(_shaped, "Mission", _m);
                ((System.Collections.IList)_m.MissionBehaviors).Add(_shaped); ((System.Collections.IList)_m.MissionLogics).Add(_shaped);
                Set(typeof(BattleShaped), "Now", _shaped);
                _beat = this;
            }

            private static ItemObject _bow, _quiver;
            private static ItemObject Item(ItemObject.ItemTypeEnum type, WeaponClass kind, WeaponClass ammo, WeaponFlags flags, short most)
            {
                var item = Bare<ItemObject>(); var data = Bare<WeaponComponentData>(); var part = Bare<WeaponComponent>();
                foreach (var (name, v) in new (string, object)[] { ("WeaponClass", kind), ("AmmoClass", ammo), ("WeaponFlags", flags), ("MaxDataValue", most) }) try { Set(data, name, v); } catch (MissingFieldException) { }
                FieldInfo list = typeof(WeaponComponent).GetFields(All).First(f => f.FieldType.Name.Contains("List"));
                object l = Activator.CreateInstance(list.FieldType); ((System.Collections.IList)l).Add(data); list.SetValue(part, l);
                foreach (string name in new[] { "ItemComponent", "_itemComponent" }) try { Set(item, name, part); break; } catch (MissingFieldException) { }
                foreach (string name in new[] { "Type", "ItemType" }) try { Set(item, name, type); break; } catch (MissingFieldException) { }
                return item;
            }
            /// <summary>A bow in his hand, and so many arrows.</summary>
            private static void Armed(Agent a, short arrows)
            {
                if (_bow == null) { _bow = Item(ItemObject.ItemTypeEnum.Bow, WeaponClass.Bow, WeaponClass.Arrow, WeaponFlags.RangedWeapon | WeaponFlags.HasString | WeaponFlags.NotUsableWithOneHand, 0); _quiver = Item(ItemObject.ItemTypeEnum.Arrows, WeaponClass.Arrow, WeaponClass.Undefined, WeaponFlags.Consumable | WeaponFlags.AmmoSticksWhenShot, 24); }
                a.Equipment[EquipmentIndex.Weapon0] = new MissionWeapon(_bow, null, null);
                a.Equipment[EquipmentIndex.Weapon1] = new MissionWeapon(_quiver, null, null, arrows);
            }

            /// <summary>A battle on the open field with my lieutenant in it; theirs stand about 180 m ahead of mine.</summary>
            private int _pictures = 10;                        // so many pictures an order gets before anybody looks; at a castle the way between its places is looked for over several (battle-shaped.way-in-steps)
            /// <summary>
            /// The game lets the men be placed: its own part for that is among the battle's, and the placing isn't finished. By this the build knows that the fight hasn't begun, and that theirs are hidden from me when I attack. The part
            /// is bare; only that it is there counts.
            /// </summary>
            private void MenArePlaced()
            {
                bool castle = Of(typeof(Mission), "MissionTeamAIType").GetValue(_m).ToString() == "Siege";
                string name = castle ? "SiegeDeploymentMissionController" : "BattleDeploymentMissionController";
                Type[] known;
                try { known = typeof(Mission).Assembly.GetTypes(); } catch (ReflectionTypeLoadException e) { known = e.Types; }
                Type part = known.FirstOrDefault(t => t != null && t.Name == name) ?? throw new MissingMemberException("the game has no " + name);
                var places = (MissionLogic)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(part);
                Set(places, "Mission", _m);
                ((System.Collections.IList)_m.MissionBehaviors).Add(places); ((System.Collections.IList)_m.MissionLogics).Add(places);
            }

            private void InTheOpen(Action more = null, bool fight = true)
            {
                _pictures = 10;
                _hole = null; Sights.Clear(); Screen.Clear(); ShapedDoors.Clear();
                Army(fight);
                PartForLines();
                if (!fight) MenArePlaced();
                if (more != null) Quietly(more);
                Frames(3);
                _lieutenant.Since();
                Calls.Clear(); _seen.Clear();
            }
            private void AtTheCastle(bool storming, bool fight = true)
            {
                _pictures = 60;
                _hole = null; Sights.Clear(); Screen.Clear(); ShapedDoors.Clear();
                Siege(storming, fight);
                PartForLines();
                if (!fight) MenArePlaced();
                Frames(3);
                _lieutenant.Since();
                Calls.Clear(); _seen.Clear();
            }

            private MySideTaken _taken;
            private string _said = "";                          // what became of it, in the words the lieutenant reads
            private ShapedHeld H1(FormationClass k) => ShapedDoors.Of(F(k));
            private ShapedHeld Lay(FormationClass k, string rest, int frames = 10) { GiveAll("", Order(k, "'do': 'shape', " + rest)); if (frames > _pictures) Frames(frames - _pictures); return H1(k); }
            private void GiveAll(string more, params string[] orders)
            {
                _taken = Give("{'say': 'yes', " + more + "'orders': [" + string.Join(", ", orders) + "]}");
                Frames(_pictures);
                _said = Heard1();
            }
            private string Heard1() => All0((_taken?.Refused ?? new List<string>()).Concat(_lieutenant.Since()));
            /// <summary>What was thrown inside, and what of trouble stood on my screen; nothing when all went well.</summary>
            private string Trouble() { string[] t = _seen.Where(x => !x.StartsWith("MissingField")).Take(2).Concat(Screen.Where(s => Broken.Any(s.Contains))).ToArray(); return t.Length == 0 ? "" : "; trouble: " + All0(t); }

            private static double[] Off(BattleFrameOfReference f, double x, double y) => new[] { (x - f.X) * f.Ax + (y - f.Y) * f.Ay, (x - f.X) * f.Ay - (y - f.Y) * f.Ax };
            private double[] Off(Vec2 p) => Off(_lieutenant.Frame, p.x, p.y);
            private static List<double[]> Stands(ShapedHeld h, BattleFrameOfReference f, bool waits = false) => h.Plan.Places.Where(p => waits || !p.Waits).Select(p => Off(f, p.X, p.Y)).ToList();
            private List<double[]> Stands(ShapedHeld h) => Stands(h, _lieutenant.Frame);
            private static string M(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
            private static string M(double[] p) => p == null ? "none" : "[" + string.Join(", ", p.Select(M)) + "]";
            private static string Line(params double[][] points) => "'along': [" + string.Join(", ", points.Select(p => "[" + string.Join(", ", p.Select(v => v.ToString("0.00", CultureInfo.InvariantCulture))) + "]")) + "]";
            private const string Forty = "'along': [[40, -20], [40, 20]]";
            private string Row(FormationClass k) { BattleFormation f = Own(k); return f == null ? "no row" : f.Men + " men, places " + f.Places + ", there " + f.There + ", arrived " + f.Arrived + ", can shoot " + f.CanShoot + ", waiting " + f.Waiting + " at " + (f.WaitAt ?? "-") + ", without ground " + f.NoRoom + ", other floors " + f.OtherFloors + ", length " + f.Length + ", held by them " + f.HeldBy + ", left out " + f.LeftOut + ", thin " + f.Thin + ", free shots " + (f.FreeShots?.ToString() ?? "-") + ", shape " + f.Shape + ", order " + f.Order; }
            private static double Apart(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

            /// <summary>only: the parts to run, by name; null: all.</summary>
            public void RunShaped(string only = null)
            {
                Set(typeof(Mission), "_current", Bare<Mission>());
                Engine();
                NoScripts();
                Listen();
                ForLines();
                var steps = new Action[] { AsIfDrawn, AsIfDrawnByChance, WhichWay, WhichShape, HowWide, NamesInACastle, LooksInACastle, WhereNobodyStands, FarFromAnyGround, TheNumbers, WhoCanShoot, HeldByThem, TheirsAreHidden, NothingOfThemBeforeTheFight, WhatTheirAgentIsTold, ReachedAtSeven, ReachedWithSomeWaiting, ThereIsPlaces, ThenAtSeven, InAStep, AfterSomethingElse, Shared, SharedForHowLong, WholeLineTaken, PartOfItTaken, NoGroundForSome, WhoHasNoPlace, NewcomersCountForNothing, SharedByTheirs, OneSideForAll, OneSideOfARing, OneSideByHand, OneSideForTheirs, OneSideByChance, StraightAlongTheLook, LaidAnewOnTheSameSide, FourLaidAnewAtOnce, NotShared, EachKind,
                    MyGuards, MyGuardsAndTheOthers, TheirGeneralsOwn, BeforeTheFightMine, BeforeTheFightTheirs, LooksBeforeTheFight, WhatEndsIt, StopWithSomeThere, WhatDoesnt, OtherWords, MyHandEndsIt, MyHandStopsThem, OverTakesNoLine, DrawnByMyHand, OnlyAsked, GivenAgain, ScatterAndFace, AlongSpots, WhenOursFails, AnOrderMeetsAnError, WhatTheseChecksNotice }.Where(p => only == null || only.Split(' ').Contains(p.Method.Name)).ToArray();
                foreach (Action part in only == null ? GroupPieces.Steps(steps, nameof(OneSideForAll)) : steps)
                    try { part(); }
                    catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                _hole = null; _beat = null; _now = null;
                ShapedDoors.Clear();
            }

            // ---------- the same places as by drawing ----------

            /// <summary>The line drawn on flat ground by hand, a point every half metre, and the places it gives.</summary>
            private static ShapedResult Drawn(ShapedHeld h, BattleFrameOfReference f, double[][] points, double[] look)
            {
                var line = new List<double[]>();
                for (int i = 0; i + 1 < points.Length; i++)
                {
                    int n = Math.Max(1, (int)Math.Ceiling(Apart(points[i], points[i + 1]) / 0.5));
                    for (int k = i == 0 ? 0 : 1; k <= n; k++) { double[] at = f.ToMap(new[] { points[i][0] + (points[i + 1][0] - points[i][0]) * k / n, points[i][1] + (points[i + 1][1] - points[i][1]) * k / n }); line.Add(new[] { at[0], at[1], 5 }); }
                }
                return ShapedLine.Plan(new ShapedAsk { Line = line, Men = h.Ask.Men, Shooters = h.Ask.Shooters, Across = h.Ask.Across, Deep = h.Ask.Deep, Look = f.TurnToMap(look) }, new FlatGround(), null);
            }
            /// <summary>What is different between two sets of places; null when they are the same.</summary>
            private static string Different(IList<ShapedPlace> a, IList<ShapedPlace> b, double off = 0.6)
            {
                if (a.Count != b.Count) return a.Count + " places against " + b.Count;
                for (int i = 0; i < a.Count; i++)
                {
                    double d = Apart(new[] { a[i].X, a[i].Y }, new[] { b[i].X, b[i].Y });
                    if (d > off) return "place " + i + " is " + M(d) + " m from the drawn one";
                    if (a[i].Row != b[i].Row) return "place " + i + " is in row " + a[i].Row + ", drawn in " + b[i].Row;
                    if (a[i].Fx * b[i].Fx + a[i].Fy * b[i].Fy < 0.9) return "at place " + i + " he looks " + M(new[] { a[i].Fx, a[i].Fy }) + ", drawn " + M(new[] { b[i].Fx, b[i].Fy });
                }
                return null;
            }

            private static readonly (string what, double[][] points, double[] look)[] Lines3 =
            {
                ("a straight line", new[] { new[] { 40.0, -20 }, new[] { 40.0, 20 } }, new[] { 1.0, 0 }), ("the same from its other end", new[] { new[] { 40.0, 20 }, new[] { 40.0, -20 } }, new[] { 1.0, 0 }), ("a bend", new[] { new[] { 30.0, -20 }, new[] { 50.0, 0 }, new[] { 30.0, 20 } }, new[] { 1.0, 0 }),
                ("the same bend, looking back", new[] { new[] { 30.0, -20 }, new[] { 50.0, 0 }, new[] { 30.0, 20 } }, new[] { -1.0, 0 }), ("a line too short for one rank", new[] { new[] { 40.0, -4 }, new[] { 40.0, 4 } }, new[] { 1.0, 0 }),
                ("twelve points round half a ring", Enumerable.Range(0, 12).Select(i => new[] { 30 + 20 * Math.Sin(Math.PI * i / 11), -20 * Math.Cos(Math.PI * i / 11) }).ToArray(), new[] { 1.0, 0 })
            };

            private void AsIfDrawn()
            {
                foreach (var (what, points, look) in Lines3)
                    foreach (string shape in new[] { "line", "shield wall" })
                    {
                        InTheOpen();
                        ShapedHeld h = Lay(I, Line(points) + ", 'shape': '" + shape + "', 'face': [" + M(look[0]) + ", " + M(look[1]) + "]");
                        string off = h == null ? "no line stands" : Different(h.Plan.Places, Drawn(h, _lieutenant.Frame, points, look).Places);
                        _check(off == null, "battle-shaped.as-points: my lieutenant gives " + what + " as a " + shape + ": the men get the places my drawing there gives (" + (off ?? h.Plan.Places.Count + " places, the same") + "; " + _said + Trouble() + ")");
                    }
                foreach (var (what, points, look) in new[] { Lines3[0], Lines3[2], Lines3[5] })
                {
                    ShapedHeld h = TheirLine(Line(points) + ", 'face': [" + M(look[0]) + ", " + M(look[1]) + "]");
                    string off = h == null ? "no line stands" : Different(h.Plan.Places, Drawn(h, FieldOf().Frame, points, look).Places);
                    _check(off == null, "battle-shaped.as-points: the enemy's agent gives " + what + ": its men get the places my drawing there gives (" + (off ?? h.Plan.Places.Count + " places, the same") + "; " + Texts(Last?["last"]) + Trouble() + ")");
                }
            }

            private void AsIfDrawnByChance()
            {
                var dice = new Random(1227);
                var wrong = new List<string>();
                int tried = 0;
                for (int i = 0; tried < 60 && i < 400; i++)
                {
                    int n = 2 + dice.Next(11);
                    double a = dice.NextDouble() * 2 * Math.PI, x = 10 + dice.Next(60), y = dice.Next(-60, 60);
                    var points = new List<double[]> { new[] { x, y } };
                    for (int k = 1; k < n; k++) { a += (dice.NextDouble() - 0.5) * 1.2; double l = 4 + dice.Next(14); x += l * Math.Cos(a); y += l * Math.Sin(a); points.Add(new[] { Math.Round(x, 2), Math.Round(y, 2) }); }
                    double[] look = { Math.Cos(i * 0.7), Math.Sin(i * 0.7) };
                    double lean = 0, all = 0;                    // where the look doesn't say which side is meant, nothing is asked
                    for (int k = 0; k + 1 < n; k++) { double dx = points[k + 1][0] - points[k][0], dy = points[k + 1][1] - points[k][1]; lean += -dy * look[0] + dx * look[1]; all += Math.Sqrt(dx * dx + dy * dy); }
                    if (Math.Abs(lean) < 0.35 * all) continue;
                    tried++;
                    string shape = dice.Next(2) == 0 ? "line" : "shield wall";
                    InTheOpen();
                    ShapedHeld h = Lay(I, Line(points.ToArray()) + ", 'shape': '" + shape + "', 'face': [" + look[0].ToString("0.0000", CultureInfo.InvariantCulture) + ", " + look[1].ToString("0.0000", CultureInfo.InvariantCulture) + "]");
                    string off = h == null ? "no line stands: " + _said : Different(h.Plan.Places, Drawn(h, _lieutenant.Frame, points.ToArray(), look).Places, 0.8);
                    if (off != null) wrong.Add(n + " points, " + M(all) + " m, " + shape + ", " + Line(points.ToArray()) + ": " + off);
                }
                _check(wrong.Count == 0 && tried == 60, "battle-shaped.as-points: " + tried + " lines of 2 to 12 points made up by chance: the same places as by drawing each (" + wrong.Count + " differ: " + All0(wrong.Take(3)) + ")");
            }

            // ---------- which way, which shape, how wide ----------

            /// <summary>How the men along the line look towards something: 1 all of them straight at that side, -1 away from it.</summary>
            private static double Towards(ShapedHeld h, double x, double y)
            {
                double mx = h.Plan.Places.Average(p => p.X), my = h.Plan.Places.Average(p => p.Y), l = Math.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my));
                return h.Plan.Places.Min(p => Math.Sign(p.Fx * (x - mx) / l + p.Fy * (y - my) / l));
            }

            private void WhichWay()
            {
                const string id = "battle-shaped.agent-faces";
                foreach (string face in new[] { "", ", 'face': 'enemy'" })
                    foreach (bool behind in new[] { false, true })
                    {
                        InTheOpen(() => { if (behind) { double[] at = _lieutenant.Frame.ToMap(new[] { 5.0, 0 }); TheirsTo((float)at[0], (float)at[1]); } });   // their infantry behind the line, their archers 180 m before it
                        ShapedHeld h = Lay(I, Forty + face);
                        double[] foe = MenOf(_theirs.GetFormation(I)).Select(a => new double[] { a.Position.x, a.Position.y }).Aggregate(new double[2], (s, p) => new[] { s[0] + p[0] / 20, s[1] + p[1] / 20 });
                        double to = h == null ? 0 : Towards(h, foe[0], foe[1]);
                        _check(to > 0, id + ": " + (face == "" ? "the order says nothing of where to look" : "\"face\": \"enemy\"") + ", and the nearest of theirs stand " + (behind ? "behind the line, others farther off before it" : "before the line") + ": the men look towards the nearest (" + (h == null ? "no line" : to > 0 ? "they do" : "they look away") + "; " + _said + ")");
                    }
                foreach (var (face, ahead) in new[] { ("[1, 0]", 1), ("[-1, 0]", -1), ("[0.4, 1]", 1), ("[-0.4, -1]", -1) })
                {
                    InTheOpen();
                    ShapedHeld h = Lay(I, Forty + ", 'face': " + face);
                    double[] far = _lieutenant.Frame.ToMap(new[] { 40.0 + 1000 * ahead, 0 });
                    double to = h == null ? 0 : Towards(h, far[0], far[1]);
                    _check(to > 0, id + ": told to look " + face + ": each man stands square to the line at his place, on the side to which that leans (" + (h == null ? "no line" : to > 0 ? "they do" : "they look the other way") + "; " + _said + ")");
                }
                InTheOpen();
                _check(Lay(I, Forty + ", 'face': 'east tower'") == null && _said.Contains("east tower"), "battle-shaped.face-known: in the field, told to look at a name nobody knows: it isn't given, and the reason names it (" + _said + ")");
                InTheOpen(() => { double[] at = _lieutenant.Frame.ToMap(new[] { -60.0, 0 }); int i = 0; foreach (Agent a in MenOf(_theirs.GetFormation(R))) PutAt(a, (float)at[0], (float)at[1] + i++); _theirs.GetFormation(R).OnUnitAddedOrRemoved(); });
                ShapedHeld seen = Lay(I, Forty + ", 'face': 'their archers'");
                double[] rear = _lieutenant.Frame.ToMap(new[] { -60.0, 0 });
                _check(seen != null && Towards(seen, rear[0], rear[1]) > 0, "battle-shaped.face-known: in the fight, told to look at a formation of theirs by its name, which stands behind the line: they do (" + (seen == null ? "no line" : Towards(seen, rear[0], rear[1]) > 0 ? "yes" : "they look away") + "; " + _said + ")");
                ShapedHeld t = TheirLine(Forty);
                Vec2 mine = F(I).CurrentPosition;
                _check(t != null && Towards(t, mine.x, mine.y) > 0, id + ": the enemy's agent says nothing of where to look: its men look towards mine (" + (t == null ? "no line" : Towards(t, mine.x, mine.y) > 0 ? "they do" : "they look away") + ")");
            }

            private void WhichShape()
            {
                foreach (var (now, name, want) in new[] { (OrderType.ArrangementCloseOrder, "a shield wall", "shield wall"), (OrderType.ArrangementLine, "a line", "line"), (OrderType.ArrangementLoose, "loose order", "line"), (OrderType.ArrangementCircular, "a circle", "line") })
                {
                    InTheOpen();
                    Hand(now, I);
                    Frames(5);
                    ShapedHeld h = Lay(I, Forty);
                    _check(h != null && h.Shape == (want == "line" ? ArrangementOrder.ArrangementOrderEnum.Line : ArrangementOrder.ArrangementOrderEnum.ShieldWall) && Own(I)?.Shape == want, "contract 7.2: no shape is said, and the formation stands in " + name + ": along the line it stands as a " + want + " (" + (h == null ? "no line" : h.Shape + ", told " + Own(I)?.Shape) + "; " + _said + ")");
                }
                foreach (string want in new[] { "line", "shield wall" })
                {
                    InTheOpen();
                    Hand(want == "line" ? OrderType.ArrangementCloseOrder : OrderType.ArrangementLine, I);
                    Frames(5);
                    ShapedHeld h = Lay(I, Forty + ", 'shape': '" + want + "'");
                    _check(h != null && Own(I)?.Shape == want, "contract 7.2: it stands in the other one, and \"" + want + "\" is said: that counts (" + (h == null ? "no line" : h.Shape + ", told " + Own(I)?.Shape) + ")");
                }
                InTheOpen();
                double line = Lay(I, Forty + ", 'shape': 'line'").Ask.Across;
                InTheOpen();
                double wall = Lay(I, Forty + ", 'shape': 'shield wall'").Ask.Across;
                _check(wall > 0.5 && wall < line, "battle-shaped.spacings: in a shield wall they stand closer than in a line (" + M(wall) + " and " + M(line) + " m from man to man)");
            }

            private void HowWide()
            {
                foreach (var (what, rest, length, left, right) in new[]
                {
                    ("20 m of 40", Forty + ", 'width': 20", 20.0, -10.0, 10.0), ("1 m of 40", Forty + ", 'width': 1", 1.0, -0.5, 0.5), ("just as long as the line", Forty + ", 'width': 40", 40.0, -20.0, 20.0), ("wider than the line", Forty + ", 'width': 500", 40.0, -20.0, 20.0),
                    ("20 m of a line whose middle lies beside", "'along': [[40, 0], [40, 60]], 'width': 20", 20.0, 20.0, 40.0)
                })
                {
                    InTheOpen();
                    ShapedHeld h = Lay(I, rest);
                    double[] side = h == null ? new double[] { 0 } : Stands(h).Where((p, i) => h.Plan.Places[i].Row == 0).Select(p => p[1]).ToArray();
                    _check(h != null && Math.Abs((Own(I).Length ?? -1) - length) < 0.6 && side.Min() > left - 0.6 && side.Max() < right + 0.6, "contract 7.1: a width of " + what + ": the front takes " + M(length) + " m about the line's middle, from " + M(left) + " to " + M(right) + " beside (" + (h == null ? "no line; " + _said : Own(I).Length + " m, from " + M(side.Min()) + " to " + M(side.Max())) + ")");
                }
            }

            // ---------- places by name, at the castle of the bench ----------

            /// <summary>The bench's castle has no map to read, so a wall and a gate are as long as the game marks them: 12 m of the left wall about 102, 80, 6 m at the gate about 102, 0.</summary>
            private void NamesInACastle()
            {
                foreach (bool storming in new[] { true, false })
                {
                    string where = storming ? ", I storm" : ", I hold the castle";
                    foreach (var (what, rest, y0, y1) in new[] { ("the left wall alone", "'along': ['left wall']", 74.0, 86.0), ("the left wall without the list", "'along': 'left wall'", 74.0, 86.0), ("the right wall", "'along': ['right wall']", -86.0, -74.0), ("the outer gate alone", "'along': ['outer gate']", -3.0, 3.0), ("from the left wall to the outer gate", "'along': ['left wall', 'outer gate']", 0.0, 80.0), ("6 m of the left wall", "'along': ['left wall'], 'width': 6", 77.0, 83.0) })
                    {
                        AtTheCastle(storming);
                        ShapedHeld h = Lay(I, rest);
                        ShapedPlace[] front = h == null ? new ShapedPlace[0] : h.Plan.Places.Where(p => p.Row == 0).ToArray();
                        _check(front.Length > 0 && front.All(p => Math.Abs(p.X - 102) < 1.5 && p.Y > y0 - 1 && p.Y < y1 + 1) && front.Max(p => p.Y) - front.Min(p => p.Y) > (y1 - y0) * 0.6, "battle-shaped.one-name: " + what + where + ": its front stands along it, from " + M(y0) + " to " + M(y1) + " (" + (front.Length == 0 ? "no line; " : front.Length + " in front, from " + M(front.Min(p => p.Y)) + " to " + M(front.Max(p => p.Y)) + " at " + M(front.Average(p => p.X)) + "; ") + _said + Trouble() + ")");
                    }
                    foreach (string none in new[] { "ram", "ballista", "right ladder", "stone pile 1", "left tower", "east wall" })
                    {
                        AtTheCastle(storming);
                        ShapedHeld h = Lay(I, "'along': ['" + none + "']");
                        _check(h == null && _said.Contains(none) && _said.Contains("not given"), "contract 7.1: \"" + none + "\" alone is no wall, tower or gate and has no length" + where + ": it isn't given, and the reason names it (" + (h == null ? "" : "a line of " + M(h.Plan.Length) + " m stands; ") + _said + ")");
                    }
                    AtTheCastle(storming);
                    ShapedHeld two = Lay(I, "'along': ['left wall', 'east wall']");
                    _check(two == null && _said.Contains("east wall"), "battle-orders.checked: the second of two places doesn't exist" + where + ": it isn't given, and the reason names that one (" + _said + ")");
                }
            }

            private void LooksInACastle()
            {
                const string id = "battle-shaped.agent-faces";
                foreach (bool storming in new[] { true, false })
                {
                    AtTheCastle(storming);
                    // a line across the way between the two walls: whoever looks at the left one looks away from the right one
                    double[] a = Off(new Vec2(60, 0)), b = Off(new Vec2(80, 0));
                    foreach (var (face, y) in new[] { ("left wall", 80.0), ("right wall", -80.0), ("left", 80.0), ("right", -80.0) })
                    {
                        AtTheCastle(storming);
                        ShapedHeld h = Lay(I, Line(a, b) + ", 'face': '" + face + "'");
                        double to = h == null ? 0 : Towards(h, 100, y);
                        _check(to > 0, id + ": told to look at \"" + face + "\", " + (storming ? "I storm" : "I hold the castle") + ": they do (" + (h == null ? "no line" : to > 0 ? "yes" : "they look away") + "; " + _said + ")");
                    }
                    foreach (string nowhere in new[] { "east tower", "nowhere" })
                    {
                        AtTheCastle(storming);
                        ShapedHeld h = Lay(I, Line(a, b) + ", 'face': '" + nowhere + "'");
                        _check(h == null && _said.Contains("not given") && _said.Contains("\"" + nowhere + "\""), "battle-shaped.face-known: told to look at \"" + nowhere + "\", which the castle doesn't have, " + (storming ? "I storm" : "I hold the castle") + ": it isn't given, and the reason names it (" + (h == null ? "no line" : "given; they look " + M(_lieutenant.Frame.TurnToMap(new[] { 1.0, 0 })) + ", asked to look " + M(h.Ask.Look)) + "; " + _said + ")");
                    }
                }
            }

            /// <summary>Ground nobody can stand on, in the middle of the line and at its end.</summary>
            private void WhereNobodyStands()
            {
                const string id = "battle-shaped.left-out";
                InTheOpen();
                _hole = p => Math.Abs(Off(p)[1]) < 5;
                ShapedHeld h = Lay(I, Forty);
                BattleFormation f = Own(I);
                _check(h != null && f.LeftOut > 8.5 && f.LeftOut < 11.5 && !Stands(h).Any(p => Math.Abs(p[1]) < 4.9), id + ": ten metres in the middle can't be stood on: the line goes on behind, nobody stands there, and it is told (" + Row(I) + "; " + _said + ")");
                foreach (bool mine in new[] { true, false })
                {
                    if (mine) { InTheOpen(); _hole = p => Off(p)[1] > 14; h = Lay(I, Forty); f = Own(I); }
                    else { h = TheirLine(Forty, () => { BattleFrameOfReference at = FieldOf().Frame; _hole = p => Off(at, p.x, p.y)[1] > 14; }); f = h == null ? null : Now1("infantry"); }
                    _check(h != null && f?.LeftOut > 4 && f.LeftOut < 8, "battle-shaped.end-without-ground: the last six metres lie where nobody can stand, given by " + (mine ? "my lieutenant" : "the enemy's agent") + ": only they are left out, and it is told how much (" + (h == null ? "no line; " + (mine ? _said : Texts(Last?["last"]) + Texts(Last?["changes"])) : "left out " + f?.LeftOut + " m of " + f?.Length) + ")");
                }
                InTheOpen();
                _hole = p => Math.Abs(Off(p)[1]) > 4;
                h = Lay(I, Forty);
                f = Own(I);
                _check(h != null && f.LeftOut > 29 && f.LeftOut < 35 && Stands(h).All(p => Math.Abs(p[1]) < 4.5), "battle-shaped.end-without-ground: both ends lie where nobody can stand, 8 m in the middle are good: the line stands there, and it is told how much is left out (" + (h == null ? "no line" : Row(I)) + "; " + _said + ")");
                InTheOpen();
                _hole = p => true;
                h = Lay(I, Forty);
                _check(h == null && _said.Contains("not given"), "battle-shaped.end-without-ground: nobody can stand anywhere along it: only then it isn't given, and it is said (" + _said + ")");
                // At the bench's castle a strip 7 m wide stands for the ground under a wall. It has no map, so nobody can know that this lies inside a castle: the end may go to the nearest ground, as battle-siege.metres-inside says, or be
                // left out as in the open. Either is right here, and either has to be told. That it must be the first can only be seen with a castle's map.
                AtTheCastle(false);
                double[] a = Off(new Vec2(130, 50)), b = Off(new Vec2(118, 20));
                _hole = p => p.x > 128 && p.x < 135;
                h = Lay(I, Line(a, b));
                string[] named = System.Text.RegularExpressions.Regex.Matches(_said, @"\[-?\d+, -?\d+\]").Cast<System.Text.RegularExpressions.Match>().Select(x => x.Value).Distinct().ToArray();
                string[] ordered = new[] { a, b }.Select(p => "[" + Math.Round(p[0]).ToString("0", CultureInfo.InvariantCulture) + ", " + Math.Round(p[1]).ToString("0", CultureInfo.InvariantCulture) + "]").ToArray();
                _check(h != null && h.Plan.Places.Where(p => !p.Waits).All(p => p.X < 128.5 || p.X > 134.5), "battle-shaped.end-without-ground: at the castle one end in metres lies where nobody can stand, good ground two metres beside: the line is given, and nobody is sent there (" + (h == null ? "no line" : "from " + M(Stands(h).First()) + " to " + M(Stands(h).Last())) + "; " + _said + ")");
                _check(named.Except(ordered).Any() || Own(I)?.LeftOut > 1 && _said.Contains("left out"), "battle-shaped.end-without-ground: and it is told which ground was taken instead, or how much of the line is left out (" + _said + ")");
                _hole = null;
            }

            /// <summary>In a castle an end in metres goes to ground within 15 m of it. Where there is none that near, that stretch is left out as in the open.</summary>
            private void FarFromAnyGround()
            {
                AtTheCastle(false);
                double[] a = Off(new Vec2(130, 20)), b = Off(new Vec2(130, 70));
                _hole = p => p.x > 100 && p.y > 40;
                ShapedHeld h = Lay(I, Line(a, b));
                BattleFormation f = Own(I);
                _check(h != null && f.LeftOut > 26 && f.LeftOut < 34 && h.Plan.Places.Where(p => !p.Waits).All(p => p.Y < 40.5), "battle-shaped.end-without-ground: in a castle one end lies 30 m from the nearest ground: that stretch of the line is left out, and it is told how much (" + (h == null ? "no line" : Row(I)) + "; " + _said + ")");
                _hole = null;
            }

            // ---------- what comes back ----------

            private void More(FormationClass k, int men) { double[] at = _lieutenant.Frame.ToMap(new[] { -30.0, 0 }); for (int i = F(k).CountOfUnits; i < men; i++) Man(_mine, k, (float)at[0] - i / 20, (float)at[1] + i % 20).Formation = F(k); }

            private void TheNumbers()
            {
                foreach (var (men, rest, metres, least, most) in new[]
                {
                    (20, Forty + ", 'shape': 'line'", 40.0, 26, 27), (20, Forty + ", 'shape': 'shield wall'", 40.0, 52, 53), (60, "'along': [[40, -10], [40, 10]], 'shape': 'line'", 20.0, 13, 14), (100, "'along': [[40, -15], [40, 15]], 'shape': 'shield wall'", 30.0, 39, 40), (150, "'along': [[40, -15], [40, 15]], 'shape': 'line'", 30.0, 19, 20), (20, "'along': [[40, -10], [40, 10]], 'width': 10, 'shape': 'line'", 10.0, 6, 7)
                })
                {
                    InTheOpen(() => More(I, men));
                    ShapedHeld h = Lay(I, rest);
                    BattleFormation f = Own(I);
                    if (h == null) { _check(false, "battle-shaped.told-numbers: a line for " + men + " men stands (" + _said + ")"); continue; }
                    int front = h.Plan.Places.Count(p => p.Row == 0), ranks = h.Plan.Places.Max(p => p.Row) + 1;
                    _check(f.Men == men && f.Waiting == 0 && f.NoRoom == 0 && Math.Abs((f.Length ?? -1) - metres) < 0.6 && f.LeftOut < 0.5 && f.HeldBy < 0.5 && f.OtherFloors == 0, "battle-shaped.told-numbers: " + men + " men along " + M(metres) + " m of open ground: all have a place, nothing is left out or held (" + Row(I) + ")");
                    _check(men < least ? f.Places >= least && f.Places <= most : front >= least && front <= most && f.Places == front * ranks && f.Places >= men, "contract 7.5: " + men + " men, " + M(h.Ask.Across) + " m from man to man on " + M(metres) + " m: there is room for " + (men < least ? least + " or " + most + ", also when they are fewer" : "a front of " + least + " or " + most + ", as many ranks deep as they make") + " (places " + f.Places + "; front " + front + ", ranks " + ranks + ")");
                    _check(h.Plan.Places.Count(p => !p.Waits) >= men && _said.Contains(men.ToString()), "battle-shaped.told-numbers: and with its result it is told how many have a place: " + men + " (" + _said + ")");
                }
                InTheOpen();
                Lay(I, Forty + ", 'shape': 'line'");
                bool few = Own(I).Thin == true;
                InTheOpen(() => { foreach (Agent a in MenOf(F(I)).Skip(4).ToList()) a.Formation = F(H); });
                Lay(I, Forty + ", 'shape': 'shield wall'");
                _check(!few && Own(I).Thin == true, "battle-shaped.fewer: twenty men on 40 m aren't thin, four in a shield wall, 13 m apart, are, and that is told (" + few + ", then " + Row(I) + ")");
                foreach (string shape in new[] { "line", "shield wall" })
                    foreach (double times in new[] { 1.9, 2.1 })
                    {
                        InTheOpen(() => More(I, 100));
                        double usual = Lay(I, Forty + ", 'shape': '" + shape + "'")?.Ask.Across ?? 0, half = 99 * times * usual / 2;
                        InTheOpen(() => More(I, 100));
                        ShapedHeld h = Lay(I, Line(new[] { 40.0, -half }, new[] { 40.0, half }) + ", 'shape': '" + shape + "'");
                        double gap = h == null ? 0 : (Stands(h).Max(p => p[1]) - Stands(h).Min(p => p[1])) / 99;
                        _check(h != null && Own(I).Thin == times > 2, "battle-shaped.thin-from: a hundred men in one rank as a " + shape + ", " + times.ToString(CultureInfo.InvariantCulture) + " times the usual gap between two of them: " + (times > 2 ? "thin, just beyond twice" : "not thin yet, just within twice") + " (usual " + usual.ToString("0.00", CultureInfo.InvariantCulture) + " m, here " + gap.ToString("0.00", CultureInfo.InvariantCulture) + " m; thin " + Own(I)?.Thin + "; " + _said + ")");
                    }
                InTheOpen();
                Frames(5);
                BattleFormation none = Own(I);
                _check(none.Places == null && none.CanShoot == null && none.Waiting == null && none.NoRoom == null && none.Length == null && none.HeldBy == null && none.LeftOut == null && none.Thin == null && none.OtherFloors == null && none.FreeShots == null, "contract, the numbers: a formation that stands along no line has none of them (" + Row(I) + ")");
            }

            private void WhoCanShoot()
            {
                InTheOpen(() => { foreach (Agent a in MenOf(F(R))) Armed(a, 24); });
                Lay(R, Forty);
                BattleFormation f = Own(R);
                _check(f.CanShoot == 12 && f.FreeShots == 0, "battle-shaped.told-numbers: twelve archers with arrows in one rank on open ground, nobody has seen a target yet: all twelve can shoot out, none has a free shot (" + Row(R) + ")");
                Agent[] men = MenOf(F(R)).ToArray();
                for (int i = 0; i < 12; i++) Sights[men[i]] = i < 5 ? 3 : i < 9 ? 4 : i < 10 ? 2 : 1;
                Frames(20);
                f = Own(R);
                _check(f.FreeShots == 5 && f.CanShoot == 12, "battle-shaped.told-numbers: by the game's own count five are in state 3, four in 4, the others in 2 and 1: five have a free shot (" + Row(R) + ")");
                InTheOpen(() => { int i = 0; foreach (Agent a in MenOf(F(R))) Armed(a, (short)(i++ < 7 ? 24 : 0)); });
                Lay(R, Forty);
                _check(Own(R).CanShoot == 7, "battle-shaped.told-numbers: seven of the twelve have arrows left: seven can shoot (" + Row(R) + ")");
                InTheOpen();
                Lay(I, Forty);
                _check(Own(I).CanShoot == 0, "battle-shaped.told-numbers: foot soldiers have nothing to shoot: none can (" + Row(I) + ")");
                InTheOpen(() => { foreach (Agent a in MenOf(F(R))) Armed(a, 24); }, false);
                DrawByHand(R, new[] { 40.0, -20 }, new[] { 40.0, 20 }, new[] { 1.0, 0 });
                foreach (Agent a in MenOf(F(R))) Sights[a] = 3;
                Frames(20);
                _check(H1(R) != null && Own(R)?.Places != null && Own(R).FreeShots == null, "contract 7.5: free shots are told in the fight, not while I place my men (" + Row(R) + ")");
            }

            /// <summary>The control for all that is asked before the fight: while I attack and place my men, my lieutenant's own picture doesn't say where any of theirs stand; when I defend, and once the fight has begun, it does.</summary>
            private void TheirsAreHidden()
            {
                string Shown(out bool any) { List<BattleFormation> l = _lieutenant.Moment(true)?.Theirs ?? new List<BattleFormation>(); any = l.Any(f => f.At != null); return l.Count == 0 ? "none of theirs" : string.Join(", ", l.Select(f => f.Name + " at " + M(f.At))); }
                foreach (var (what, start, hides) in new (string, Action, bool)[] { ("in the field, where I attack", () => InTheOpen(null, false), true), ("before a castle I storm", () => AtTheCastle(true, false), true), ("in a castle I hold", () => AtTheCastle(false, false), false) })
                {
                    start();
                    string before = Shown(out bool any);
                    _check(any != hides, "battle-lieutenant.hidden-enemy, the control: I place my men " + what + ": my lieutenant's own picture " + (hides ? "doesn't say where any of theirs stand" : "says where they stand, for the game hides them only from an attacker") + " (" + before + "; fight " + _lieutenant.Fight + ")");
                    if (!hides) continue;
                    TheFightBegins();
                    Frames(20);
                    string after = Shown(out any);
                    _check(any, "battle-lieutenant.hidden-enemy, the control: " + what + ": once the fight has begun it says where they stand (" + after + "; fight " + _lieutenant.Fight + ")");
                }
            }

            /// <summary>While men are still being placed it isn't told how much of a line they hold, though they stand on it: that would give away where they are.</summary>
            private void NothingOfThemBeforeTheFight()
            {
                InTheOpen(() => { double[] at = _lieutenant.Frame.ToMap(new[] { 40.0, 10 }); TheirsTo((float)at[0] - 10, (float)at[1]); }, false);
                DrawByHand(I, new[] { 40.0, -20 }, new[] { 40.0, 20 }, new[] { 1.0, 0 });
                Frames(10);
                BattleFormation f = Own(I);
                _check(H1(I) != null && f?.Places != null && f.HeldBy == null, "contract 7.5: I place my men along a line on which some of theirs stand: how much of it they hold isn't told (" + Row(I) + ")");
                BattleLineTold t = HandsNow().AskLine(BattleAnswers.Read(Orders(Order(R, "'do': 'shape', " + Forty)).Replace('\'', '"'), mine: true).Orders.Single());
                _check(t != null && t.HeldBy == null, "contract 7.5: nor when my lieutenant only asks about such a line (" + (t == null ? "nothing came" : t.Why ?? t.Places + " places, held by them " + (t.HeldBy?.ToString() ?? "not told")) + ")");
                TheFightBegins();
                Frames(30);
                _check(H1(I) != null && Own(I)?.HeldBy != null, "contract 7.5: once the fight has begun it is told (" + Row(I) + ")");
            }

            private void HeldByThem()
            {
                InTheOpen(() => { double[] at = _lieutenant.Frame.ToMap(new[] { 40.0, 10 }); TheirsTo((float)at[0] - 10, (float)at[1]); });
                ShapedHeld h = Lay(I, Forty + ", 'shape': 'line'");
                BattleFormation f = Own(I);
                double near = h == null ? 0 : h.Plan.Places.Min(p => MenOf(_theirs.GetFormation(I)).Min(a => Apart(new[] { p.X, p.Y }, new double[] { a.Position.x, a.Position.y })));
                _check(h != null && f.HeldBy > 3.5 && f.HeldBy < 9 && f.Places < 26, "battle-shaped.told-numbers: a file of theirs crosses the line, and they hold what lies within 3 m of them: about six of its 40 m are told as theirs, and there is room for fewer (" + Row(I) + ")");
                _check(near > 2.4, "battle-shaped.left-out: and nobody is sent there (the nearest place is " + M(near) + " m from one of them)");
                _check(_said.Contains(M(Math.Round(f.HeldBy ?? -1))), "battle-shaped.told-numbers: with its result it is told how much of the line they hold (" + _said + ")");
            }

            /// <summary>A line of the enemy's agent, in its plan; the fight begins with the message that carries what became of it.</summary>
            private ShapedHeld TheirLine(string rest, Action before = null, FormationClass k = FormationClass.Infantry) { TheirOrders(before, "{'formation': '" + (k == I ? "infantry" : "archers") + "', 'do': 'shape', " + rest + ", 'why': 'x'}"); return ShapedDoors.Of(_theirs.GetFormation(k)); }
            private JObject TheirOrders(Action before, params string[] orders)
            {
                _hole = null; Sights.Clear(); ShapedDoors.Clear();
                Theirs();
                PartForLines();
                _seen.Clear();
                if (before != null) before();
                int n = (int)Last["n"];
                Answers("{'wake': " + n + ", 'orders': [" + string.Join(", ", orders) + "]}");
                JObject w = Next(n);
                Until(() => false, 150);
                return w;
            }

            private void WhatTheirAgentIsTold()
            {
                JObject w = TheirOrders(() => { foreach (Agent a in MenOf(_theirs.GetFormation(R))) Armed(a, 24); }, "{'formation': 'infantry', 'do': 'shape', " + Forty + ", 'shape': 'line', 'why': 'x'}", "{'formation': 'archers', 'do': 'shape', 'along': [[20, -10], [20, 10]], 'why': 'x'}", "{'formation': 'archers', 'do': 'shape', 'along': ['left wall'], 'why': 'x'}");
                JObject inf = Own1(w, "infantry"), arc = Own1(w, "archers");
                string last = Texts(w?["last"]);
                _check(last.Contains("infantry") && last.Contains("given") && last.Contains("left wall") && last.Contains("not given"), "contract 7.5: the enemy's agent is told what became of each line: two given, one not, with its reason (" + last + ")");
                string[] keys = { "men", "places", "can_shoot", "waiting", "no_room", "other_floors", "length", "held_by", "left_out", "thin" };
                _check(inf != null && keys.All(k => inf[k] != null && inf[k].Type != JTokenType.Null), "contract 7.5: in the same message the formation's row has every number (missing: " + All0(keys.Where(k => inf?[k] == null || inf[k].Type == JTokenType.Null)) + ")");
                _check((int?)inf?["men"] == 20 && (int?)inf["places"] >= 26 && (int?)inf["places"] <= 27 && (int?)inf["waiting"] == 0 && (double?)inf["length"] == 40 && (int?)inf["can_shoot"] == 0, "battle-shaped.told-numbers: twenty men on 40 m, with room for 26 or 27 (" + (inf == null ? "no row" : string.Join(", ", keys.Select(k => k + " " + inf[k]))) + ")");
                _check((int?)arc?["can_shoot"] == 10, "battle-shaped.told-numbers: ten archers with arrows, and all can shoot out (" + (arc == null ? "no row" : string.Join(", ", keys.Select(k => k + " " + arc[k]))) + ")");
            }

            // ---------- reached ----------

            /// <summary>So many of them stand at their own places, the others where they were.</summary>
            private void AtTheirPlaces(FormationClass k, ShapedHeld h, int n) => Quietly(() =>
            {
                int i = 0;
                foreach (Agent a in MenOf(F(k)))
                {
                    int at = h.At(a);
                    if (at < 0 || h.Plan.Places[at].Waits) continue;
                    if (i++ < n) PutAt(a, (float)h.Plan.Places[at].X, (float)h.Plan.Places[at].Y); else { double[] far = _lieutenant.Frame.ToMap(new[] { -80.0, i }); PutAt(a, (float)far[0], (float)far[1]); }
                }
                F(k).OnUnitAddedOrRemoved();
            });

            private void ReachedAtSeven()
            {
                // so many men, so many places taken, reached or not: exactly seven in ten, and one fewer
                foreach (int men in new[] { 20, 30, 40, 50, 60, 70, 80, 90, 100 })
                    foreach (int there in new[] { men * 7 / 10, men * 7 / 10 - 1 })
                    {
                        InTheOpen(() => More(I, men));
                        ShapedHeld h = Lay(I, "'along': [[40, -30], [40, 30]], 'shape': 'line'");
                        if (h == null) { _check(false, "battle-shaped.reached: a line for " + men + " men stands (" + _said + ")"); continue; }
                        AtTheirPlaces(I, h, there);
                        Frames(6);
                        BattleFormation f = Own(I);
                        _check(f.There == there && f.Arrived == (there == men * 7 / 10), "battle-shaped.reached: " + there + " of " + men + " places are taken, " + (there == men * 7 / 10 ? "exactly seven in ten: reached" : "one fewer than seven in ten: not reached") + " (" + f.There + " there, " + (f.Arrived == true ? "reached" : "not reached") + ")");
                    }
                foreach (var (there, reached) in new[] { (9, true), (8, false), (12, true), (0, false) })
                {
                    InTheOpen();
                    ShapedHeld h = Lay(R, Forty);
                    AtTheirPlaces(R, h, there);
                    Frames(6);
                    _check(Own(R).There == there && Own(R).Arrived == reached, "battle-shaped.reached: " + there + " of twelve: " + (reached ? "reached" : "not reached") + " (" + Row(R) + ")");
                }
            }

            private void ReachedWithSomeWaiting()
            {
                foreach (bool enough in new[] { true, false })
                {
                    InTheOpen();
                    // a ledge one man deep, 26 m long, the field well behind it, and at one end a way back to it
                    _hole = p => { double[] at = Off(p); return at[0] > 25 && (Math.Abs(at[0] - 40) > 0.6 || Math.Abs(at[1]) > 13) && !(at[0] < 40.6 && Math.Abs(at[1] - 12.2) < 0.8); };
                    ShapedHeld h = Lay(I, "'along': [[40, -10], [40, 10]], 'shape': 'line'");
                    BattleFormation f = h == null ? null : Own(I);
                    if (h == null || !(f.Waiting > 0)) { _check(false, "contract 7.6: on a ledge for a dozen some of the twenty wait (" + (h == null ? "no line; " + _said : Row(I)) + ")"); return; }
                    int places = f.Men - f.Waiting.Value - (f.NoRoom ?? 0), need = (int)Math.Ceiling(places * 0.7 - 1e-9), there = enough ? need : need - 1;
                    if (enough) _check(!string.IsNullOrEmpty(f.WaitAt) && _said.Contains(f.Waiting.ToString()), "contract 7.5: where the others wait is told, a place's name or \"behind\" (" + (f.WaitAt ?? "not told") + "; " + _said + ")");
                    AtTheirPlaces(I, h, there);
                    Frames(6);
                    f = Own(I);
                    _check(f.There == there && f.Arrived == enough && f.Waiting > 0, "battle-shaped.reached: twenty men, " + places + " places and " + f.Waiting + " who wait: " + there + " places are taken: " + (enough ? "seven in ten of the places, so it is reached, and nobody who waits is missing" : "one too few") + " (" + Row(I) + ")");
                }
                _hole = null;
            }

            private void ThereIsPlaces()
            {
                InTheOpen();
                ShapedHeld h = Lay(I, Forty);
                Quietly(() => { foreach (Agent a in MenOf(F(I))) PutAt(a, (float)h.Plan.Places[0].X, (float)h.Plan.Places[0].Y); F(I).OnUnitAddedOrRemoved(); });
                Frames(6);
                _check(Own(I).There <= 2 && Own(I).Arrived == false, "contract 7.6: all twenty stand at one place: what counts are places taken, not men (" + Row(I) + ")");
                InTheOpen();
                h = Lay(I, Forty);
                Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(R))) PutAt(a, (float)h.Plan.Places[i].X, (float)h.Plan.Places[i++].Y); F(R).OnUnitAddedOrRemoved(); });
                Frames(6);
                _check(Own(I).There == 0, "contract 7.6: twelve archers of another formation stand on its places: none of them is taken by its own men (" + Row(I) + ")");
            }

            private void ThenAtSeven()
            {
                foreach (int there in new[] { 13, 14 })
                {
                    InTheOpen();
                    ShapedHeld h = Lay(I, Forty + ", 'then': {'do': 'charge'}");
                    AtTheirPlaces(I, h, there);
                    Frames(20);
                    _check(there == 14 ? Does(F(I)).StartsWith("Charge") && H1(I) == null : Does(F(I)) == "Move" && H1(I) != null, "contract 7.6: a line with a charge to follow, " + there + " of twenty places taken: " + (there == 14 ? "it is reached and ends, and they charge" : "it stands on, and nobody charges") + " (" + Does(F(I)) + ", " + (H1(I) == null ? "no line" : "a line") + "; " + Heard1() + ")");
                    if (there == 13) { AtTheirPlaces(I, h, 14); Frames(20); _check(Does(F(I)).StartsWith("Charge"), "contract 7.6: the fourteenth comes, and they charge (" + Does(F(I)) + ")"); }
                }
                InTheOpen();
                ShapedHeld on = Lay(I, Forty);
                AtTheirPlaces(I, on, 20);
                Frames(600);
                _check(H1(I) != null && Own(I).Arrived == true && _lieutenant.Given.Contains(N(I)), "contract 7.6: a line with nothing to follow has been reached: a minute later it stands on (" + Row(I) + "; " + Has() + ")");
                ShapedHeld t = TheirLine(Forty + ", 'then': {'do': 'charge'}");
                Quietly(() => { int i = 0; foreach (Agent a in MenOf(_theirs.GetFormation(I))) { int at = t.At(a); if (at >= 0 && i++ < 14) PutAt(a, (float)t.Plan.Places[at].X, (float)t.Plan.Places[at].Y); } });
                Beats(20);
                _check(Does(_theirs.GetFormation(I)).StartsWith("Charge"), "contract 7.6: the same for the enemy's agent: fourteen of twenty are there, and they charge (" + Does(_theirs.GetFormation(I)) + ")");
            }

            private void InAStep()
            {
                foreach (int there in new[] { 13, 14 })
                {
                    InTheOpen();
                    GiveAll("'write': [{'name': 'my line', 'definition': {'name': 'my line', 'start': 'a', 'steps': {'a': {'order': {'do': 'shape', " + Forty + ", 'shape': 'shield wall'}, 'rules': [{'if': 'done', 'go_on': 'b'}]}, 'b': {'order': {'do': 'charge'}, 'rules': [{'if': 'seconds_in_step > 500', 'end': true}]}}}}], ", Order(I, "'do': 'rules', 'order': 'my line'"));
                    ShapedHeld h = H1(I);
                    if (h == null) { _check(false, "contract 7.6: a step of a written order gives a line (" + _said + Trouble() + ")"); return; }
                    AtTheirPlaces(I, h, there);
                    Frames(30);
                    _check(h.Shape == ArrangementOrder.ArrangementOrderEnum.ShieldWall && (there == 14) == Does(F(I)).StartsWith("Charge"), "contract 7.6: a step of a written order gives a line, " + there + " of twenty places are taken: " + (there == 14 ? "the step's order is done, and the next step comes" : "it isn't done yet") + " (" + Does(F(I)) + "; " + _said + ")");
                }
            }

            /// <summary>At the castle a line comes as the next order, or as a step of a written one. What it needs to know of the walls may take some pictures; until then the men go on with what they do. The bench's castle has no map to search, so
            /// the line may well come at once: seen is only that it comes, and that nobody is stopped or sent elsewhere before.</summary>
            private void AfterSomethingElse()
            {
                foreach (string along in new[] { "'left wall'", "['left wall', 'outer gate']" })
                    foreach (bool written in new[] { false, true })
                    {
                        AtTheCastle(false);
                        string at = Here(R), line = "'do': 'shape', 'along': " + along + ", 'shape': 'line'";
                        if (written) _taken = Give("{'say': 'yes', 'write': [{'name': 'to the wall', 'definition': {'name': 'to the wall', 'start': 'a', 'steps': {'a': {'order': {'do': 'go', 'at': " + at + "}, 'rules': [{'if': 'done or seconds_in_step > 20', 'go_on': 'b'}]}, 'b': {'order': {" + line + "}, 'rules': [{'if': 'seconds_in_step > 500', 'end': true}]}}}}], 'orders': [" + Order(R, "'do': 'rules', 'order': 'to the wall'") + "]}");
                        else _taken = Give(Orders(Order(R, "'do': 'go', 'at': " + at + ", 'then': {" + line + "}")));
                        for (int i = 0; i < 30 && Does(F(R)) != "Move"; i++) Frames(1);
                        bool marched = Does(F(R)) == "Move";
                        Vec2 to = F(R).OrderPosition;
                        string between = null;
                        int pictures = 0;
                        for (; pictures < 900 && H1(R) == null; pictures++)
                        {
                            if (between == null && (Does(F(R)) != "Move" || F(R).OrderPosition.Distance(to) > 1)) between = "after " + pictures + " pictures: " + Does(F(R)) + ", " + M(F(R).OrderPosition.Distance(to)) + " m from where they were sent";
                            Frames(1);
                        }
                        _said = Heard1();
                        _check(marched && H1(R) != null && between == null, "battle-shaped.way-in-steps: the archers march, and " + (written ? "the next step of their written order" : "the order that follows") + " is a line along " + Q0(along) + ": it comes, and until then they go on with their march (" + (marched ? "" : "they never marched; ") + (H1(R) == null ? "no line" : "a line after " + pictures + " pictures") + "; " + (between ?? "nothing in between") + "; " + _said + ")");
                    }
            }

            // ---------- the same line for several ----------

            private const string Eighty = "'do': 'shape', 'along': [[40, -40], [40, 40]], 'shape': 'line'";
            /// <summary>What is wrong with formations that should stand side by side along beside, in this order or just the other way round; null when nothing is.</summary>
            private static string NotSideBySide(IList<List<double[]>> who, double least)
            {
                if (who.Any(p => p == null || p.Count == 0)) return "one has no place";
                double[] from = who.Select(p => p.Min(x => x[1])).ToArray(), to = who.Select(p => p.Max(x => x[1])).ToArray();
                bool up = true, down = true;
                for (int i = 0; i + 1 < who.Count; i++) { if (to[i] >= from[i + 1]) up = false; if (from[i] <= to[i + 1]) down = false; }
                if (!up && !down) return "not side by side in the order of the orders: " + string.Join(", ", who.Select((p, i) => M(from[i]) + " to " + M(to[i])));
                return TooClose(who, least);
            }
            private static string TooClose(IList<List<double[]>> who, double least)
            {
                for (int a = 0; a < who.Count; a++) for (int b = a + 1; b < who.Count; b++) foreach (double[] p in who[a]) foreach (double[] q in who[b]) if (Apart(p, q) < least) return "two men of different formations " + M(Apart(p, q)) + " m apart at " + M(p);
                return null;
            }

            private void Shared()
            {
                foreach (FormationClass[] order in new[] { new[] { I, R, H }, new[] { I, H, R }, new[] { R, I, H }, new[] { R, H, I }, new[] { H, I, R }, new[] { H, R, I } })
                {
                    InTheOpen();
                    GiveAll("", order.Select(k => Order(k, Eighty)).ToArray());
                    ShapedHeld[] h = order.Select(H1).ToArray();
                    string wrong = h.Any(x => x == null) ? "not all stand" : NotSideBySide(h.Select(Stands).ToList(), 1.3);
                    _check(wrong == null, "battle-shaped.same-line: the same line of 80 m for " + string.Join(", ", order.Select(N)) + " in one answer: they stand side by side in the order of their orders (" + (wrong ?? string.Join(", ", h.Select(x => M(Stands(x).Min(p => p[1])) + " to " + M(Stands(x).Max(p => p[1]))))) + "; " + _said + ")");
                    if (h.Any(x => x == null)) continue;
                    double[] share = order.Select(k => (Own(k).Length ?? 0) / 80).ToArray(), men = order.Select(k => F(k).CountOfUnits / 40.0).ToArray();
                    _check(share.Zip(men, (s, m) => Math.Abs(s - m)).Max() < 0.06 && order.All(k => Own(k).Waiting == 0), "battle-shaped.several: each has as much of it as it has men: " + string.Join(", ", men.Select(m => M(m * 100))) + " in a hundred (" + string.Join(", ", share.Select(s => M(s * 100))) + ")");
                }
                // by chance: how many men each has, how long the line, in which order
                var dice = new Random(41);
                var bad = new List<string>();
                for (int i = 0; i < 40; i++)
                {
                    int half = 15 + dice.Next(60), extra = dice.Next(60);
                    FormationClass[] order = new[] { I, R, H, C }.OrderBy(k => dice.Next()).Take(2 + dice.Next(3)).ToArray();
                    string shape = dice.Next(2) == 0 ? "line" : "shield wall";
                    InTheOpen(() => More(order[0], F(order[0]).CountOfUnits + extra));
                    GiveAll("", order.Select(k => Order(k, "'do': 'shape', 'along': [[40, " + -half + "], [40, " + half + "]], 'shape': '" + shape + "'")).ToArray());
                    ShapedHeld[] h = order.Select(H1).ToArray();
                    string wrong = h.Any(x => x == null) ? "not all stand" : NotSideBySide(h.Select(Stands).ToList(), 0.65) ?? (order.Any(k => Own(k).Waiting != 0) ? "some wait on open ground" : null);
                    if (wrong != null) bad.Add(string.Join(", ", order.Select(k => N(k) + " " + F(k).CountOfUnits)) + " on " + 2 * half + " m, " + shape + ": " + wrong);
                }
                _check(bad.Count == 0, "battle-shaped.same-line: forty answers made up by chance, two to four formations on one line: always side by side in the order of the orders, each man with a place (" + bad.Count + " wrong: " + All0(bad.Take(3)) + ")");
            }

            private void SharedForHowLong()
            {
                foreach (var (tenths, shares) in new[] { (5, true), (28, true), (33, false), (100, false) })
                {
                    InTheOpen();
                    _taken = Give(Orders(Order(I, Eighty)));
                    Frames(tenths);
                    _taken = Give(Orders(Order(R, Eighty)));
                    Frames(15);
                    ShapedHeld a = H1(I), b = H1(R);
                    string side = a == null || b == null ? "one has none" : NotSideBySide(new[] { Stands(a), Stands(b) }, 1.3);
                    if (shares) _check(side == null, "battle-shaped.same-answer: the archers get the infantry's line " + M(tenths / 10.0) + " s after it: that counts as one answer, and they share it side by side (" + (side ?? "they do") + ")");
                    else
                    {
                        _check(side != null && a != null && Own(I).Length > 79, "battle-shaped.same-answer: the archers get the infantry's line " + M(tenths / 10.0) + " s after it: that is another answer, and the infantry keeps all of it (the infantry " + Row(I) + ")");
                        RefusedForTheOthers("my lieutenant gives the archers a line of 80 m along which twenty men stand already", Heard1());
                    }
                }
            }

            /// <summary>From its first man to its last the line is the infantry's own, however few they are. Nothing is left beside it, so an agent's order for the archers is refused, saying who stands there (contract 7.5 and 7.10).</summary>
            private void RefusedForTheOthers(string what, string said)
            {
                ShapedHeld h = H1(R);
                bool named = System.Text.RegularExpressions.Regex.IsMatch(said, N(R) + ": [^|]*not given, [^|]*\\b" + N(I) + "\\b");
                _check(h == null && named, "battle-shaped.taken-line: " + what + ": nothing of it is left, so the order is refused by the archers' name, saying that the infantry stands there (" + (h == null ? "no line" : Stands(h).Count + " of them get places on it; " + Row(R)) + "; " + said + ")");
            }
            /// <summary>The same, only asked about.</summary>
            private void NoAnswerForTheOthers(string what, BattleLineTold t) =>
                _check(t?.Why != null && t.Why.Contains("infantry") && t.Places == null, "battle-shaped.taken-line: " + what + " only asks about it for its archers: refused as well, saying that the infantry stands there (" + (t == null ? "nothing came" : t.Why ?? t.Places + " places") + ")");

            /// <summary>The same by the enemy's agent; and by my own hand, where they aren't refused but wait behind the others.</summary>
            private void WholeLineTaken()
            {
                foreach (string shape in new[] { "shield wall", "line" })
                {
                    // as a line it would share with the infantry in one answer, so that one comes 3.3 s later
                    string second = "{'formation': 'archers', 'do': 'shape', 'along': [[40, -40], [40, 40]], 'shape': '" + shape + "', 'why': 'x'}";
                    string[] first = { "{'formation': 'infantry', " + Eighty + ", 'why': 'x'}" };
                    JObject w = TheirOrders(null, shape == "line" ? first : first.Concat(new[] { second }).ToArray());
                    if (shape == "line") { Beats(33); Answers("{'wake': " + Last["n"] + ", 'orders': [" + second + "]}"); Until(() => ShapedDoors.Of(_theirs.GetFormation(R)) != null, 700); }
                    ShapedHeld inf = ShapedDoors.Of(_theirs.GetFormation(I)), arc = ShapedDoors.Of(_theirs.GetFormation(R));
                    string last = Texts(w?["last"]);
                    if (shape == "line")
                    {
                        var hands = (BattleHands)typeof(BattleAgent).GetFields(All).First(x => x.FieldType == typeof(BattleHands)).GetValue(_agent);
                        BattleOrder asks = BattleAnswers.Read(("{'orders': [" + second + "]}").Replace('\'', '"')).Orders.Single();
                        BattleLineTold t = null;
                        for (int i = 0; i < 60 && t == null; i++) { Beats(1); t = hands.AskLine(asks); }
                        NoAnswerForTheOthers("the enemy's agent", t);
                    }
                    _check(inf != null && arc == null, "battle-shaped.taken-line: the enemy's agent gives its archers the infantry's line " + (shape == "line" ? "3.3 s later" : "in the same answer, but as a shield wall") + ": no place is left, so they get none (" + (inf == null ? "the infantry has no line; " : "") + (arc == null ? "no line" : Stands(arc, FieldOf().Frame).Count + " of them get places on it") + "; " + last + ")");
                    if (shape != "line") _check(System.Text.RegularExpressions.Regex.IsMatch(last, "archers: [^/]*not given, [^/]*\\binfantry\\b"), "battle-shaped.taken-line: and it is told so by the archers' name, saying that the infantry stands there (" + last + ")");
                }
                // only four men, 27 m apart: all of it from the first to the last is still theirs
                InTheOpen(() => { foreach (Agent a in MenOf(F(I)).Skip(4).ToList()) a.Formation = F(H); });
                GiveAll("", Order(I, Eighty));
                Frames(35);
                GiveAll("", Order(R, Eighty));
                RefusedForTheOthers("my lieutenant gives the archers a line of 80 m along which only four men of the infantry stand", _said);
                BattleOrder about = BattleAnswers.Read(Orders(Order(R, Eighty)).Replace('\'', '"'), mine: true).Orders.Single();
                BattleLineTold told = null;
                for (int i = 0; i < 60 && told == null; i++) { Frames(1); told = HandsNow().AskLine(about); }
                NoAnswerForTheOthers("my lieutenant", told);
                InTheOpen();
                GiveAll("", Order(I, Eighty));
                Frames(35);
                bool did = DrawByHand(R, new[] { 40.0, -40 }, new[] { 40.0, 40 }, new[] { 1.0, 0 });
                Frames(10);
                ShapedHeld mine = H1(R);
                double[][] wait = mine == null ? new double[0][] : mine.Plan.Places.Where(p => p.Waits).Select(p => Off(_lieutenant.Frame, p.X, p.Y)).ToArray();
                _check(did && mine != null && Stands(mine).Count == 0 && wait.Length == 12 && Own(R)?.Waiting == 12, "battle-shaped.taken-line: by my own hand I draw a line for the archers where the infantry stands along all of it: nobody goes in between, all twelve wait (" + (mine == null ? "no line" : Stands(mine).Count + " get places on it, " + wait.Length + " wait; " + Row(R)) + ")");
                _check(wait.Length > 0 && wait.All(p => p[0] < 39.5), "battle-shaped.taken-line: and they wait behind the others, who look ahead (" + (wait.Length == 0 ? "nobody waits" : "from " + M(wait.Min(p => p[0])) + " to " + M(wait.Max(p => p[0])) + " ahead, the infantry at 40") + ")");
            }

            /// <summary>Somebody stands along part of the line already: from his first man to his last it is his own, and the others get what is left beside it, nothing else.</summary>
            private void PartOfItTaken()
            {
                foreach (var (what, first, ends) in new[] { ("its first half", "'do': 'shape', 'along': [[40, -40], [40, 0]], 'shape': 'line'", 1), ("its second half", "'do': 'shape', 'along': [[40, 0], [40, 40]], 'shape': 'line'", 1), ("the middle 30 m", Eighty + ", 'width': 30", 2) })
                {
                    InTheOpen();
                    GiveAll("", Order(I, first));
                    Frames(35);
                    GiveAll("", Order(R, Eighty));
                    ShapedHeld a = H1(I), b = H1(R);
                    double[] taken = a == null ? new[] { 0.0, 0 } : new[] { Stands(a).Min(p => p[1]), Stands(a).Max(p => p[1]) };
                    double[][] mine = b == null ? new double[0][] : Stands(b).ToArray();
                    double near = a == null || mine.Length == 0 ? 0 : mine.Min(p => Stands(a).Min(q => Apart(p, q)));
                    _check(a != null && mine.Length == 12 && mine.All(p => p[1] < taken[0] - 1.3 || p[1] > taken[1] + 1.3), "battle-shaped.taken-line: the infantry stands along " + what + " of 80 m, and four seconds later the archers get all of it: they stand where nobody does, each of the twelve with a place (theirs from " + M(taken[0]) + " to " + M(taken[1]) + "; " + mine.Length + " archers from " + (mine.Length == 0 ? "-" : M(mine.Min(p => p[1])) + " to " + M(mine.Max(p => p[1]))) + ", the nearest two " + M(near) + " m apart; " + _said + ")");
                    if (mine.Length == 0) continue;
                    double[] row = mine.Where((p, i) => b.Plan.Places.Where(x => !x.Waits).ElementAt(i).Row == 0).Select(p => p[1]).OrderBy(y => y).ToArray();
                    _check(ends == 1 || row.First() < taken[0] && row.Last() > taken[1], "battle-shaped.taken-line: with " + what + " taken both ends are left, and both are used (" + string.Join(", ", row.Select(M)) + ")");
                }
            }

            /// <summary>A ledge for a dozen, and nothing to stand on anywhere else.</summary>
            private void NoGroundForSome()
            {
                bool Ledge(BattleFrameOfReference f, Vec2 p) { double[] at = Off(f, p.x, p.y); return Math.Abs(at[0] - 40) > 0.6 || Math.Abs(at[1]) > 13; }
                foreach (bool mine in new[] { true, false })
                {
                    ShapedHeld h;
                    JObject row = null;
                    string said;
                    if (mine) { InTheOpen(); _hole = p => Ledge(_lieutenant.Frame, p); h = Lay(I, "'along': [[40, -10], [40, 10]], 'shape': 'line'"); said = _said; }
                    else
                    {
                        h = TheirLine("'along': [[40, -10], [40, 10]], 'shape': 'line'", () => { BattleFrameOfReference f = FieldOf().Frame; _hole = p => Ledge(f, p); });
                        JObject w = Wakes().LastOrDefault(x => Texts(x["last"]).Contains("shape along"));
                        row = Own1(w, "infantry"); said = Texts(w?["last"]);
                    }
                    string who = mine ? "my lieutenant" : "the enemy's agent";
                    if (h == null) { _check(false, "battle-shaped.no-room: a line on a ledge for a dozen, given by " + who + ", stands (" + said + ")"); continue; }
                    int stand = h.Plan.Places.Count(p => !p.Waits), left = 20 - stand;
                    int none = h.Plan.NoRoom;
                    _check(none == left && left > 3 && h.Plan.Places.Count == stand, "battle-shaped.no-room: twenty men, a ledge one man deep, and no other ground at all, given by " + who + ": whoever finds no ground gets no place, and nobody shares one (" + stand + " places, " + h.Plan.Places.Count(p => p.Waits) + " who wait, without ground " + none + ")");
                    int? wait = mine ? Own(I)?.Waiting : (int?)row?["waiting"], room = mine ? Own(I)?.NoRoom : (int?)row?["no_room"];
                    _check(room == left && wait == 0, "battle-shaped.told-numbers: in the numbers " + who + " gets they have one of their own, and nobody waits: " + left + " without any ground (no ground " + room + ", waiting " + wait + "; " + said + ")");
                    if (mine) _check(said.Contains(stand + " of 20 men") && said.Contains(left + " find no ground there") && !said.Contains(" wait"), "battle-shaped.no-room: and in words: " + stand + " of 20 have a place, " + left + " find no ground there, and nobody is said to wait (" + said + ")");
                    if (!mine) continue;
                    ShapedResult plan = h.Plan;
                    Frames(100);
                    _check(H1(I) != null && ReferenceEquals(H1(I).Plan, plan), "contract 2, no room: ten seconds later the line hasn't been laid anew because of them (" + (H1(I) == null ? "no line" : "the plan is " + (ReferenceEquals(H1(I).Plan, plan) ? "the same" : "another one")) + ")");
                    // whoever finds no ground isn't missing when the line is reached
                    foreach (int there in new[] { (int)Math.Ceiling(stand * 0.7 - 1e-9) - 1, (int)Math.Ceiling(stand * 0.7 - 1e-9) })
                    {
                        AtTheirPlaces(I, h, there);
                        Frames(6);
                        bool enough = there >= stand * 0.7 - 1e-9;
                        _check(Own(I)?.There == there && Own(I).Arrived == enough, "battle-shaped.reached: " + there + " of the " + stand + " places are taken, and " + left + " men have no ground: " + (enough ? "reached" : "not reached") + " (" + Row(I) + ")");
                    }
                    BattleLineTold asked = HandsNow().AskLine(BattleAnswers.Read(Orders(Order(I, "'do': 'shape', 'along': [[40, -10], [40, 10]], 'shape': 'line'")).Replace('\'', '"'), mine: true).Orders.Single());
                    _check(asked != null && asked.Waiting == 0 && asked.NoRoom == left, "contract 7.9: the same line only asked about: the answer has that number too (" + (asked == null ? "nothing came" : asked.Why ?? "no ground " + asked.NoRoom + ", waiting " + asked.Waiting) + ")");
                }
                _hole = null;
            }

            // ---------- whoever has no place on it ----------

            /// <summary>Where the game sends him, by its own answer: it asks the table of his formation, and for whoever isn't in it gives the order's point. Null, with the reason, when that is no position.</summary>
            private static double[] SentTo(Formation f, Agent a, out string odd)
            {
                odd = null;
                try
                {
                    Vec2 to = f.GetOrderPositionOfUnit(a).AsVec2;
                    if (!float.IsNaN(to.x) && !float.IsNaN(to.y) && !float.IsInfinity(to.x) && !float.IsInfinity(to.y)) return new double[] { to.x, to.y };
                    odd = "an invalid position";
                }
                catch (Exception e) { odd = e.GetType().Name + ": " + e.Message; }
                return null;
            }

            private static double FarFrom(double[] at, ShapedPlace p) => Apart(at, new[] { p.X, p.Y });

            /// <summary>He is sent into the front: to the order's point, which is its middle, or onto a place of the first row. Null when he isn't.</summary>
            private static string IntoTheFront(double[] sent, double[] order, IEnumerable<ShapedPlace> places)
            {
                if (Apart(sent, order) < 0.45) return "the order's point, the middle of the front";
                ShapedPlace at = places.Where(p => p.Row == 0 && !p.Waits).OrderBy(p => FarFrom(sent, p)).FirstOrDefault();
                return at != null && FarFrom(sent, at) < 0.45 ? "a place of the front" : null;
            }

            /// <summary>What there is for whoever has no place: ground behind the line, none at all, or a wall, whose walk has to stay free.</summary>
            private enum GroundFor { Behind, Nobody, Wall }

            /// <summary>With ground behind the line he waits behind the last rank, farther back than it. Without any he stays where he stands, and leaves only when he is in the way of a place. On a wall he stays where he stands;
            /// the bench's wall may be open ground to the build, for its castle has no map, so there behind the last rank is right too. Null when he does as he should.</summary>
            private static string NotBehind(double[] sent, double[] stands, IList<ShapedPlace> places, GroundFor ground)
            {
                if (Apart(sent, stands) <= 1) return ground == GroundFor.Behind ? "where he stands already" : null;
                if (ground == GroundFor.Nobody && places.Where(p => !p.Waits).All(p => FarFrom(stands, p) > 2)) return "away from where he stands, though he is in nobody's way";
                ShapedPlace[] ranks = places.Where(p => !p.Waits).ToArray();
                if (ranks.Length == 0) return "nowhere, for there is no rank";
                int last = ranks.Max(p => p.Row);
                ShapedPlace near = ranks.Where(p => p.Row == last).OrderBy(p => FarFrom(sent, p)).First();
                double back = -((sent[0] - near.X) * near.Fx + (sent[1] - near.Y) * near.Fy);
                return back > 0.3 ? null : back < -0.3 ? M(-back) + " m before the last rank" : "the last rank's own line";
            }

            /// <summary>Two men who are sent to one spot; two who both stay where they stand don't count. Null when there are none.</summary>
            private static string Sharing(IList<(double[] sent, double[] stands)> men)
            {
                for (int i = 0; i < men.Count; i++)
                    for (int j = i + 1; j < men.Count; j++)
                        if (Apart(men[i].sent, men[j].sent) < 0.4 && (Apart(men[i].sent, men[i].stands) > 1 || Apart(men[j].sent, men[j].stands) > 1)) return "two men sent " + Apart(men[i].sent, men[j].sent).ToString("0.00", CultureInfo.InvariantCulture) + " m apart, to " + M(men[i].sent);
                return null;
            }

            /// <summary>What was seen over many looks of those who have no place.</summary>
            private sealed class NoPlaceSeen
            {
                public int Looks, First, Most, Left, Twice;                                        // Twice: men who are told a place that another man has
                public readonly List<string> Front = new List<string>(), Back = new List<string>(), Shared = new List<string>(), Moved = new List<string>();
                public readonly Dictionary<Agent, double[]> Point = new Dictionary<Agent, double[]>();
            }

            /// <summary>The men along a line are looked after every half second (contract, section 5). Until then a newcomer may still stand where he joined; from the first picture after it on he has to be sent behind the last rank.</summary>
            private static bool NotLookedAfterYet(GroundFor ground, int picture, double[] sent, double[] stands) => ground == GroundFor.Behind && picture <= 5 && Apart(sent, stands) <= 1;

            /// <summary>One look at each man of the formation. Whoever has a place by now may go there, also when the line has been laid anew. picture: how many tenths of a second after he joined.</summary>
            private void SeeNoPlace(NoPlaceSeen n, Formation f, GroundFor ground, int picture)
            {
                string when = picture == 0 ? "at once" : M(picture / 10.0) + " s later";
                n.Looks++;
                ShapedHeld h = ShapedDoors.Of(f);
                if (h == null) { n.Front.Add(when + ": there is no line any more"); return; }
                double[] order = { f.OrderPosition.x, f.OrderPosition.y };
                var men = new List<(double[] sent, double[] stands)>();
                int without = 0;
                var owner = new HashSet<int>();
                foreach (Agent a in MenOf(f))                                                                // whoever has been there longer comes first
                {
                    double[] stands = { a.Position.x, a.Position.y };
                    double[] sent = SentTo(f, a, out string odd);
                    int place = h.At(a);
                    bool own = place >= 0 && owner.Add(place), stays = !own && ground == GroundFor.Nobody && sent != null && Apart(sent, stands) <= 1;   // without any ground he stays, also on somebody's place
                    if (sent != null && !stays) men.Add((sent, stands));
                    if (own) { n.Point.Remove(a); continue; }
                    without++;
                    if (place >= 0) n.Twice++;
                    string who = when + ", man " + a.Index + " who stands at " + M(stands) + (place < 0 ? "" : ", told place " + place + ", which another man has") + ": sent to ";
                    if (sent == null) { n.Back.Add(who + odd); continue; }
                    string front = stays ? null : IntoTheFront(sent, order, h.Plan.Places), back = NotLookedAfterYet(ground, picture, sent, stands) ? null : NotBehind(sent, stands, h.Plan.Places, ground);
                    if (front != null) n.Front.Add(who + M(sent) + ", " + front);
                    if (back != null) n.Back.Add(who + M(sent) + ", " + back);
                    // the one change from where he joined to behind the last rank, at the first look after him, is right
                    if (n.Point.TryGetValue(a, out double[] was) && Apart(was, sent) > 0.3 && !NotLookedAfterYet(ground, picture - 1, was, stands)) n.Moved.Add(who + M(sent) + ", before that to " + M(was));
                    n.Point[a] = sent;
                }
                string two = Sharing(men);
                if (two != null) n.Shared.Add(when + ": " + two);
                if (n.Looks == 1) n.First = without;
                n.Most = Math.Max(n.Most, without);
                n.Left = without;
            }

            /// <summary>So many of them have no place of their own: none at all, or one that another man has.</summary>
            private int WithoutPlace(FormationClass k, ShapedHeld h) { List<Agent> l = MenOf(F(k)); return h == null ? l.Count : l.Count - l.Select(a => h.At(a)).Where(p => p >= 0).Distinct().Count(); }

            private static string Times(List<string> l) => l.Count == 0 ? "never seen" : l.Count + " times: " + string.Join(" | ", l.Take(3));
            private void TellNoPlace(NoPlaceSeen n, string what, GroundFor ground)
            {
                string seen = n.Looks + " looks; without a place " + n.First + " at first, " + n.Most + " at most, " + n.Left + " at the end" + (n.Twice == 0 ? "" : "; " + n.Twice + " times a man was told a place that another has");
                _check(n.Front.Count == 0 && (ground != GroundFor.Nobody || n.Most > 0), "battle-shaped.no-place-yet: " + what + ": whoever has no place is never sent into the front, neither to the order's point nor onto a place of the first rank (" + Times(n.Front) + "; " + seen + ")");
                _check(n.Back.Count == 0, "battle-shaped.no-place-yet: " + what + ": he " + (ground == GroundFor.Nobody ? "stays where he stands, also on somebody's place, because there is no ground for him" : ground == GroundFor.Wall ? "stays where he stands, so that the walk stays free" : "waits behind the last rank, farther back than it, from half a second on until the line is laid anew") + " (" + Times(n.Back) + "; " + seen + ")");
                _check(n.Shared.Count == 0, "battle-shaped.no-room: " + what + ": no two men are sent to one spot (" + Times(n.Shared) + "; " + seen + ")");
                _check(n.Moved.Count == 0, "battle-shaped.no-place-yet: " + what + ": as long as he has no place he keeps the point he has (" + Times(n.Moved) + "; " + seen + ")");
            }
            /// <summary>Looked at now, and in each of the next sixty frames.</summary>
            private NoPlaceSeen WatchNoPlace(Formation f, GroundFor ground, bool mine = true)
            {
                var n = new NoPlaceSeen();
                for (int i = 0; i <= 60; i++)
                {
                    if (i > 0) { if (mine) Frames(1); else Beats(1); }
                    SeeNoPlace(n, f, ground, i);
                }
                return n;
            }

            /// <summary>Everything but a ledge one man deep and 26 m long, 40 m ahead.</summary>
            private static bool OffTheLedge(BattleFrameOfReference f, Vec2 p) { double[] at = Off(f, p.x, p.y); return Math.Abs(at[0] - 40) > 0.6 || Math.Abs(at[1]) > 13; }

            /// <summary>
            /// Whoever joins without a free place for him waits behind the last rank until the line is laid anew, on a wall where he stands; whoever finds no ground at all stays where he stands, and goes behind the last rank only when he
            /// is in the way of a place; neither ever gets the order's point or a place in the front, and each keeps the point he has (battle-shaped.no-place-yet). What counts is where the game itself sends each man, for there he walks.
            /// </summary>
            private void WhoHasNoPlace()
            {
                const string inOneRank = "'along': [[40, -40], [40, 40]], 'shape': 'line'", tenWide = "'along': [[40, -5], [40, 5]], 'shape': 'shield wall'", ledge = "'along': [[40, -10], [40, 10]], 'shape': 'line'", wall = "'along': ['left wall']";
                // first of all: can this bench tell where the game sends a man? Whoever has a place must be sent there, or the rest says nothing
                bool answers = false;
                foreach (var (what, men, rest) in new[] { ("twenty men in one rank along 80 m", 20, inOneRank), ("forty men in a shield wall of several ranks on 10 m", 40, tenWide), ("twelve archers on the castle's left wall", 0, wall) })
                {
                    FormationClass k = men == 0 ? R : I;
                    if (men == 0) AtTheCastle(false); else InTheOpen(() => More(I, men));
                    ShapedHeld h = Lay(k, rest);
                    if (h == null) { _check(false, "contract 5, the control: " + what + " have a line (" + _said + ")"); continue; }
                    double worst = 0;
                    int with = 0, zeros = 0;
                    string odd = null;
                    foreach (Agent a in MenOf(F(k)))
                    {
                        int at = h.At(a);
                        if (at < 0) continue;
                        with++;
                        double[] sent = SentTo(F(k), a, out string none);
                        if (sent == null) { odd = odd ?? none; continue; }
                        if (sent[0] == 0 && sent[1] == 0) zeros++; else answers = true;
                        worst = Math.Max(worst, FarFrom(sent, h.Plan.Places[at]));
                    }
                    _check(with > 0 && odd == null && worst < 0.3, "contract 5, the control: " + what + ": the game sends each man who has a place to that place (" + with + " men with a place, at most " + worst.ToString("0.00", CultureInfo.InvariantCulture) + " m off; " + zeros + " sent to 0, 0; " + (odd ?? "no odd answer") + (answers ? "" : "; the bench can't answer this question, so nothing more is asked of whoever has none") + ")");
                }
                if (!answers) return;

                // no ground at all for some of twenty
                foreach (bool mine in new[] { true, false })
                {
                    ShapedHeld h;
                    if (mine) { InTheOpen(); _hole = p => OffTheLedge(_lieutenant.Frame, p); h = Lay(I, ledge); }
                    else h = TheirLine(ledge, () => { BattleFrameOfReference f = FieldOf().Frame; _hole = p => OffTheLedge(f, p); });
                    string what = "twenty men on a ledge for a dozen, given by " + (mine ? "my lieutenant" : "the enemy's agent");
                    if (h == null) { _check(false, "battle-shaped.no-room: " + what + ": a line stands (" + (mine ? _said : Texts(Last?["last"])) + ")"); continue; }
                    TellNoPlace(WatchNoPlace(mine ? F(I) : _theirs.GetFormation(I), GroundFor.Nobody, mine), what, GroundFor.Nobody);
                }

                // somebody joins a line that has ground behind it
                foreach (var (what, men, rest, join) in new[] { ("twenty men stand in one rank along 80 m, and three more join", 20, inOneRank, 3), ("twenty men stand in one rank along 80 m, and one joins alone", 20, inOneRank, 1), ("forty men stand in a shield wall of several ranks on 10 m, and three more join", 40, tenWide, 3), ("forty men stand in a shield wall of several ranks on 10 m, and one joins alone", 40, tenWide, 1) })
                {
                    InTheOpen(() => More(I, men));
                    ShapedHeld h = Lay(I, rest);
                    if (h == null) { _check(false, "battle-shaped.comes-behind: " + what + ": a line stands (" + _said + ")"); continue; }
                    AtTheirPlaces(I, h, men);
                    Frames(6);
                    Quietly(() => More(I, men + join));
                    TellNoPlace(WatchNoPlace(F(I), GroundFor.Behind), what, GroundFor.Behind);
                }

                // somebody joins on the ledge, where there is ground for nobody else
                InTheOpen();
                _hole = p => OffTheLedge(_lieutenant.Frame, p);
                int full = Lay(I, ledge)?.Plan.Places.Count(p => !p.Waits) ?? 0;
                foreach (var (what, men, join) in new[] { ("just as many men as the ledge has places for, and one joins", full, 1), ("just as many men as the ledge has places for, and three join", full, 3), ("twenty men, more than the ledge has places for, and one joins", 20, 1) })
                {
                    if (men == 0) { _check(false, "battle-shaped.no-room: " + what + ": the ledge has places (" + _said + ")"); continue; }
                    InTheOpen(() => { foreach (Agent a in MenOf(F(I)).Skip(men).ToList()) a.Formation = F(H); });
                    _hole = p => OffTheLedge(_lieutenant.Frame, p);
                    ShapedHeld h = Lay(I, ledge);
                    if (h == null) { _check(false, "battle-shaped.no-room: " + what + ": a line stands (" + _said + ")"); continue; }
                    AtTheirPlaces(I, h, men);
                    Frames(6);
                    Quietly(() => More(I, men + join));
                    TellNoPlace(WatchNoPlace(F(I), GroundFor.Nobody), what + " (" + men + " and " + join + ")", GroundFor.Nobody);
                }

                // Twenty stand on the ledge already when the line comes. Six get no place and have no ground: they stay, also on somebody's place. Then there is ground everywhere, and they go behind the last rank or get a place there.
                InTheOpen(() => { int i = 0; foreach (Agent a in MenOf(F(I))) { double[] at = _lieutenant.Frame.ToMap(new[] { 40.0, i++ - 9.5 }); PutAt(a, (float)at[0], (float)at[1]); } F(I).OnUnitAddedOrRemoved(); });
                _hole = p => OffTheLedge(_lieutenant.Frame, p);
                if (Lay(I, ledge) == null) _check(false, "battle-shaped.no-place-yet: twenty men who stand on the ledge: a line stands (" + _said + ")");
                else
                {
                    TellNoPlace(WatchNoPlace(F(I), GroundFor.Nobody), "twenty men stand shoulder to shoulder on the ledge when the line for a dozen comes", GroundFor.Nobody);
                    _hole = null;
                    Frames(80);                                  // nobody has said how soon the ground is asked for again
                    var free = new NoPlaceSeen();
                    for (int i = 0; i < 10; i++) { SeeNoPlace(free, F(I), GroundFor.Behind, 80 + i); Frames(1); }
                    TellNoPlace(free, "the same twenty, eight seconds after there has come to be ground all round the ledge", GroundFor.Behind);
                }
                _hole = null;

                // on the castle's wall: here it is a stretch without shooting places, for the bench's castle has no map to read them from
                AtTheCastle(false);
                Quietly(() => { foreach (Agent a in MenOf(F(R))) Armed(a, 24); });
                ShapedHeld up = Lay(R, wall);
                if (up == null || up.Plan.Places.Count == 0) { _check(false, "battle-shaped.comes-behind: the bench's left wall gives twelve archers no places, so nobody can join there (" + _said + ")"); return; }
                AtTheirPlaces(R, up, 12);
                Frames(6);
                Quietly(() => { More(R, 15); foreach (Agent a in MenOf(F(R)).Skip(12)) Armed(a, 24); });
                TellNoPlace(WatchNoPlace(F(R), GroundFor.Wall), "twelve archers hold the castle's left wall, " + up.Plan.Places.Count(p => p.Station >= 0) + " of them at shooting places, and three join", GroundFor.Wall);
            }

            private void SharedByTheirs()
            {
                foreach (bool turned in new[] { false, true })
                {
                    string[] order = turned ? new[] { "archers", "infantry" } : new[] { "infantry", "archers" };
                    TheirOrders(null, order.Select(n => "{'formation': '" + n + "', " + Eighty + ", 'why': 'x'}").ToArray());
                    ShapedHeld[] h = order.Select(n => ShapedDoors.Of(_theirs.GetFormation(n == "infantry" ? I : R))).ToArray();
                    string wrong = h.Any(x => x == null) ? "not both stand" : NotSideBySide(h.Select(x => Stands(x, FieldOf().Frame)).ToList(), 1.3);
                    _check(wrong == null, "battle-shaped.same-line: the enemy's agent gives " + string.Join(" and then ", order) + " the same line: side by side (" + (wrong ?? string.Join(", ", h.Select(x => M(Stands(x, FieldOf().Frame).Min(p => p[1])) + " to " + M(Stands(x, FieldOf().Frame).Max(p => p[1]))))) + ")");
                }
            }

            /// <summary>Whoever has no place yet counts among no places: not as one who is missing, and not as one who fills the place he happens to stand on.</summary>
            private void NewcomersCountForNothing()
            {
                foreach (int there in new[] { 14, 13 })
                {
                    InTheOpen();
                    ShapedHeld h = Lay(I, "'along': [[40, -40], [40, 40]], 'shape': 'line'");
                    if (h == null) { _check(false, "battle-shaped.no-place-yet: a line for twenty men stands (" + _said + ")"); return; }
                    AtTheirPlaces(I, h, there);
                    Agent away = MenOf(F(I)).Where(a => h.At(a) >= 0).Skip(there).First();   // his place is still empty
                    ShapedPlace free = h.Plan.Places[h.At(away)];
                    Quietly(() => { More(I, 30); PutAt(MenOf(F(I)).Last(), (float)free.X, (float)free.Y); F(I).OnUnitAddedOrRemoved(); });
                    Frames(1);                                                               // the line isn't laid anew yet: that takes two seconds at least
                    int without = WithoutPlace(I, H1(I));
                    BattleFormation f = Own(I);
                    _check(f?.There == there && f.Arrived == (there == 14), "battle-shaped.no-place-yet: " + there + " of twenty stand at their places, ten more have just joined, and one of these stands on a place that is still empty: " + there + " places are taken, and the line is " + (there == 14 ? "reached, though thirty belong to it now" : "not reached") + " (" + without + " without a place; " + Row(I) + ")");
                }
            }

            // ---------- one side for the whole line, whoever shares it ----------

            /// <summary>Twelve points on a circle, from one angle to another, in degrees; 0 lies ahead.</summary>
            private static double[][] ArcOf(double ahead, double radius, double from, double to) => Enumerable.Range(0, 12).Select(i => (from + (to - from) * i / 11) * Math.PI / 180).Select(w => new[] { Math.Round(ahead + radius * Math.Cos(w), 2), Math.Round(radius * Math.Sin(w), 2) }).ToArray();

            /// <summary>How far the squares of a line's pieces, weighed by their length, lean with this look: from -1 to 1. The sign names the side.</summary>
            private static double Lean(double[][] line, double[] look)
            {
                double sum = 0, all = 0;
                for (int i = 0; i + 1 < line.Length; i++) { sum += (line[i + 1][1] - line[i][1]) * look[0] - (line[i + 1][0] - line[i][0]) * look[1]; all += Apart(line[i], line[i + 1]); }
                return sum / all / Math.Sqrt(look[0] * look[0] + look[1] * look[1]);
            }

            /// <summary>The stretch of a line from one share of its length to another.</summary>
            private static double[][] Stretch(double[][] line, double from, double to)
            {
                double all = 0, gone = 0;
                for (int i = 0; i + 1 < line.Length; i++) all += Apart(line[i], line[i + 1]);
                var part = new List<double[]>();
                for (int i = 0; i + 1 < line.Length; i++)
                {
                    double[] p = line[i], q = line[i + 1];
                    double l = Apart(p, q), s = Math.Max(0, (from * all - gone) / l), e = Math.Min(1, (to * all - gone) / l);
                    gone += l;
                    if (e <= 0 || s >= e) continue;
                    if (part.Count == 0) part.Add(new[] { p[0] + (q[0] - p[0]) * s, p[1] + (q[1] - p[1]) * s });
                    part.Add(new[] { p[0] + (q[0] - p[0]) * e, p[1] + (q[1] - p[1]) * e });
                }
                return part.ToArray();
            }

            private static double ToLeg(double[] m, double[] p, double[] q)
            {
                double dx = q[0] - p[0], dy = q[1] - p[1], t = Math.Max(0, Math.Min(1, ((m[0] - p[0]) * dx + (m[1] - p[1]) * dy) / (dx * dx + dy * dy)));
                return Apart(m, new[] { p[0] + dx * t, p[1] + dy * t });
            }
            /// <summary>Within 3 m of a bend of more than 20 degrees a man may look between its two legs; everywhere else he stands square.</summary>
            private static double Square(double[] m, double[][] line)
            {
                for (int i = 1; i + 1 < line.Length; i++)
                {
                    double ax = line[i][0] - line[i - 1][0], ay = line[i][1] - line[i - 1][1], bx = line[i + 1][0] - line[i][0], by = line[i + 1][1] - line[i][1];
                    if (Apart(m, line[i]) < 3 && (ax * bx + ay * by) / Math.Sqrt((ax * ax + ay * ay) * (bx * bx + by * by)) < 0.94) return 0.5;
                }
                return 0.9;
            }

            /// <summary>Of men, each with his place ahead and beside and the way he looks, those who don't stand square to the line on this side of it (1 or -1, as Lean has it). Null when all do.</summary>
            private static string WrongSide(IList<double[]> men, double[][] line, int side)
            {
                if (men.Count == 0) return "nobody has a place";
                var wrong = new List<double[]>();
                foreach (double[] m in men)
                {
                    double near = double.MaxValue, best = -1;
                    for (int i = 0; i + 1 < line.Length; i++) near = Math.Min(near, ToLeg(m, line[i], line[i + 1]));
                    for (int i = 0; i + 1 < line.Length; i++)
                    {
                        if (ToLeg(m, line[i], line[i + 1]) > near + 2) continue;
                        double l = Apart(line[i], line[i + 1]);
                        best = Math.Max(best, side * ((line[i + 1][1] - line[i][1]) * m[2] - (line[i + 1][0] - line[i][0]) * m[3]) / l);
                    }
                    if (best < Square(m, line)) wrong.Add(m);
                }
                return wrong.Count == 0 ? null : wrong.Count + " of " + men.Count + " don't, the first at " + M(new[] { wrong[0][0], wrong[0][1] }) + " looks " + M(new[] { wrong[0][2], wrong[0][3] });
            }

            /// <summary>Men of a shared line who look another way than the men beside them when one formation has the line for itself. Null when none does.</summary>
            private static string OtherThanAlone(IList<double[]> shared, IList<double[]> alone, double[][] line)
            {
                if (shared.Count == 0 || alone.Count == 0) return "nobody has a place";
                var wrong = new List<double[]>();
                foreach (double[] m in shared)
                {
                    double near = alone.Min(p => Apart(p, m));
                    if (alone.Where(p => Apart(p, m) <= near + 3).Max(p => p[2] * m[2] + p[3] * m[3]) < Square(m, line)) wrong.Add(m);
                }
                return wrong.Count == 0 ? null : wrong.Count + " of " + shared.Count + " look another way, the first at " + M(new[] { wrong[0][0], wrong[0][1] }) + " looks " + M(new[] { wrong[0][2], wrong[0][3] });
            }

            /// <summary>Of each place ahead and beside, and the way he looks there, in the same measure.</summary>
            private static List<double[]> LooksOf(ShapedHeld h, BattleFrameOfReference f, bool front = false)
            {
                var l = new List<double[]>();
                if (h != null)
                    foreach (ShapedPlace p in h.Plan.Places)
                        if (!p.Waits && (!front || p.Row == 0)) { double[] at = Off(f, p.X, p.Y); l.Add(new[] { at[0], at[1], p.Fx * f.Ax + p.Fy * f.Ay, p.Fx * f.Ay - p.Fy * f.Ax }); }
                return l;
            }

            /// <summary>Lines whose stretches would choose for themselves otherwise than the whole.</summary>
            private static readonly (string what, double[][] line, double[] look)[] Sided =
            {
                ("a corner whose shorter leg alone would lean the other way", new[] { new[] { 40.0, -40 }, new[] { 40.0, 0 }, new[] { 70.0, 0 } }, new[] { 1.0, 0.3 }),
                ("an arc of 200 degrees, looked at from inside", ArcOf(30, 30, -100, 100), new[] { 1.0, 0 }),
                ("an arc of 200 degrees, looked at from outside", ArcOf(30, 30, -100, 100), new[] { -1.0, 0 }),
                ("an arc of 200 degrees, looked at from inside and aslant", ArcOf(30, 30, -100, 100), new[] { 1.0, 0.7 })
            };
            /// <summary>330 degrees of a circle of 25 m about [40, 0]: its squares lean nowhere.</summary>
            private static readonly double[][] Ring = ArcOf(40, 25, 15, 345);
            private static readonly FormationClass[][] Together = { new[] { FormationClass.Infantry, FormationClass.Ranged }, new[] { FormationClass.HeavyInfantry, FormationClass.Infantry, FormationClass.Ranged }, new[] { FormationClass.Ranged, FormationClass.HeavyInfantry, FormationClass.Cavalry, FormationClass.Infantry } };
            private static double[][] Turned(double[][] line, bool turned) => turned ? line.Reverse().ToArray() : line;
            private static string Facing(double[] look) => ", 'face': [" + look[0].ToString("0.000", CultureInfo.InvariantCulture) + ", " + look[1].ToString("0.000", CultureInfo.InvariantCulture) + "]";

            /// <summary>One formation of a hundred and ten has the line for itself: the way each man of its front looks.</summary>
            private List<double[]> AloneOn(double[][] line, double[] look, string shape = "line")
            {
                InTheOpen(() => More(I, 110));
                return LooksOf(Lay(I, Line(line) + ", 'shape': '" + shape + "'" + Facing(look)), _lieutenant.Frame, true);
            }
            /// <summary>These share it by one answer of my lieutenant.</summary>
            private List<double[]> SharedBy(FormationClass[] who, double[][] line, double[] look, string shape = "line", Action more = null)
            {
                InTheOpen(more);
                GiveAll("", who.Select(k => Order(k, "'do': 'shape', " + Line(line) + ", 'shape': '" + shape + "'" + Facing(look))).ToArray());
                return who.Any(k => H1(k) == null) ? new List<double[]>() : who.SelectMany(k => LooksOf(H1(k), _lieutenant.Frame)).ToList();
            }
            private void TellSides(string how, string what, FormationClass[] who, List<double[]> shared, List<double[]> alone, double[][] line, int side, string where)
            {
                string wrong = WrongSide(shared, line, side), other = OtherThanAlone(shared, alone, line), names = string.Join(", ", who.Select(k => k.ToString()));
                _check(wrong == null, "battle-shaped.look-mean: " + how + " " + what + " for " + names + " together: the side is settled once for the whole line, and each man stands square to it on that side" + where + " (" + (wrong ?? shared.Count + " do") + "; " + _said + ")");
                _check(other == null, "battle-shaped.same-line: " + how + " " + what + " for " + names + " together: each man looks the way the men beside him look when one formation has the line for itself (" + (other ?? shared.Count + " do") + ")");
            }

            private void OneSideForAll()
            {
                foreach (var (what, drawn, look) in Sided)
                    foreach (bool turned in new[] { false, true })
                    {
                        double[][] line = Turned(drawn, turned);
                        int side = Math.Sign(Lean(line, look));
                        string from = turned ? ", from its other end" : "";
                        List<double[]> alone = AloneOn(line, look);
                        string wrong = WrongSide(alone, line, side);
                        _check(wrong == null, "battle-shaped.look-mean: my lieutenant gives " + what + from + " to one formation: each man stands square to it on the side to which the whole line leans (" + (wrong ?? alone.Count + " do") + "; " + _said + ")");
                        foreach (FormationClass[] who in Together) TellSides("my lieutenant gives", what + from, who, SharedBy(who, line, look), alone, line, side, "");
                    }
            }

            /// <summary>In a ring that is nearly closed no look says which side is meant, and where an agent stands nobody knows. So all that must hold of its order: all look out, or all look in, and the same as for one formation.</summary>
            private void OneSideOfARing()
            {
                foreach (bool turned in new[] { false, true })
                {
                    double[][] line = Turned(Ring, turned);
                    double[] look = { 1, 0 };
                    List<double[]> alone = AloneOn(line, look);
                    string what = "a ring of 330 degrees" + (turned ? ", from its other end" : "");
                    int side = WrongSide(alone, line, 1) == null ? 1 : -1;
                    string wrong = WrongSide(alone, line, side);
                    _check(wrong == null, "battle-shaped.closed-ring: my lieutenant gives " + what + " to one formation: all look out, or all look in (" + (wrong ?? alone.Count + " look " + (Outward(alone) ? "out" : "in")) + "; " + _said + ")");
                    foreach (FormationClass[] who in Together) TellSides("my lieutenant gives", what, who, SharedBy(who, line, look), alone, line, side, ", the one a single formation has");
                }
            }
            /// <summary>Most of these men look away from the ring's middle.</summary>
            private static bool Outward(List<double[]> men) => men.Count(m => (m[0] - 40) * m[2] + m[1] * m[3] > 0) * 2 > men.Count;

            /// <summary>What my drawing does when I let go with several formations chosen. from: where I stand; null: not known.</summary>
            private List<double[]> DrawnTogether(FormationClass[] who, double[][] points, double[] look, double[] from, bool front = false, Action more = null)
            {
                InTheOpen(more);
                var line = new List<double[]>();
                for (int i = 0; i + 1 < points.Length; i++)
                {
                    int n = (int)Math.Ceiling(Apart(points[i], points[i + 1]) / 0.5);
                    for (int k = i == 0 ? 0 : 1; k <= n; k++) { double[] at = _lieutenant.Frame.ToMap(new[] { points[i][0] + (points[i + 1][0] - points[i][0]) * k / n, points[i][1] + (points[i + 1][1] - points[i][1]) * k / n }); line.Add(new[] { at[0], at[1], 5 }); }
                }
                double l = Math.Sqrt(look[0] * look[0] + look[1] * look[1]);
                double[] way = _lieutenant.Frame.TurnToMap(new[] { look[0] / l, look[1] / l }), me = from == null ? null : _lieutenant.Frame.ToMap(from);
                int gave = 0;
                Quietly(() => { List<ShapedPart> parts = _shaped.Work(who.Select(k => F(k)).ToArray(), line, ArrangementOrder.ArrangementOrderEnum.Line, way, me == null ? null : new[] { me[0], me[1], 5 }, null); gave = _shaped.Give(parts, ArrangementOrder.ArrangementOrderEnum.Line).Count; });
                Frames(3);                                       // what I let go of is done in the battle's own next turn (battle-shaped.own-turn)
                _said = gave + " of " + who.Length + " formations got their part" + Trouble();
                return who.Any(k => H1(k) == null) ? new List<double[]>() : who.SelectMany(k => LooksOf(H1(k), _lieutenant.Frame, front)).ToList();
            }

            private void OneSideByHand()
            {
                foreach (bool turned in new[] { false, true })
                {
                    string end = turned ? ", from its other end" : "";
                    foreach (var (what, drawn, look) in Sided)
                    {
                        double[][] line = Turned(drawn, turned);
                        int side = Math.Sign(Lean(line, look));
                        List<double[]> alone = DrawnTogether(new[] { I }, line, look, null, true, () => More(I, 110));
                        string wrong = WrongSide(alone, line, side);
                        _check(wrong == null, "battle-shaped.look-mean: I draw " + what + end + " for one formation: each man stands square to it on the side to which the whole line leans (" + (wrong ?? alone.Count + " do") + "; " + _said + ")");
                        foreach (FormationClass[] who in Together) TellSides("I draw", what + end, who, DrawnTogether(who, line, look, null), alone, line, side, "");
                    }
                    foreach (bool inside in new[] { true, false })
                    {
                        double[][] line = Turned(Ring, turned);
                        double[] look = { 1, 0 }, me = inside ? new[] { 40.0, 0 } : new[] { -20.0, 0 };
                        // the middle of the line is the ring's point nearest to my army: there, out of the ring means back
                        int outward = Math.Sign(Lean(Stretch(line, 0.4, 0.6), new[] { -1.0, 0 })), side = inside ? outward : -outward;
                        string what = "a ring of 330 degrees" + end + ", and I stand " + (inside ? "inside" : "outside");
                        List<double[]> alone = DrawnTogether(new[] { I }, line, look, me, true, () => More(I, 110));
                        string wrong = WrongSide(alone, line, side);
                        _check(wrong == null && alone.Count > 0 && Outward(alone) == inside, "battle-shaped.closed-ring: I draw " + what + ", for one formation: all look " + (inside ? "out" : "in") + " (" + (wrong ?? alone.Count + " look " + (Outward(alone) ? "out" : "in")) + "; " + _said + ")");
                        foreach (FormationClass[] who in Together) TellSides("I draw", what + ",", who, DrawnTogether(who, line, look, me), alone, line, side, ": all look " + (inside ? "out" : "in"));
                    }
                }
            }

            private void OneSideForTheirs()
            {
                foreach (var (what, drawn, look) in new[] { Sided[0], Sided[3] })
                    foreach (bool turned in new[] { false, true })
                    {
                        double[][] line = Turned(drawn, turned);
                        int side = Math.Sign(Lean(line, look));
                        string rest = "'do': 'shape', " + Line(line) + ", 'shape': 'line'" + Facing(look) + ", 'why': 'x'}";
                        TheirOrders(null, "{'formation': 'infantry', " + rest, "{'formation': 'archers', " + rest);
                        ShapedHeld[] h = { ShapedDoors.Of(_theirs.GetFormation(I)), ShapedDoors.Of(_theirs.GetFormation(R)) };
                        List<double[]> shared = h.Any(x => x == null) ? new List<double[]>() : h.SelectMany(x => LooksOf(x, FieldOf().Frame)).ToList();
                        _said = Texts(Last?["last"]);
                        TheirOrders(() => Quietly(() => { for (int i = 0; i < 90; i++) Man(_theirs, I, 215 + i / 20, i % 20).Formation = _theirs.GetFormation(I); }), "{'formation': 'infantry', " + rest);
                        List<double[]> alone = LooksOf(ShapedDoors.Of(_theirs.GetFormation(I)), FieldOf().Frame, true);
                        TellSides("the enemy's agent gives", what + (turned ? ", from its other end" : ""), new[] { I, R }, shared, alone, line, side, "");
                    }
            }

            /// <summary>A line that runs straight along the look: they look to the right of it, from whichever end it is given (battle-shaped.either-way).</summary>
            private void StraightAlongTheLook()
            {
                foreach (var (what, drawn, look) in new (string, double[][], double[])[] { ("straight ahead", new[] { new[] { 20.0, 0 }, new[] { 60.0, 0 } }, new[] { 1.0, 0 }), ("straight back", new[] { new[] { 20.0, 0 }, new[] { 60.0, 0 } }, new[] { -1.0, 0 }), ("aslant", new[] { new[] { 20.0, -10 }, new[] { 60.0, 10 } }, new[] { 2.0, 1 }) })
                    foreach (bool turned in new[] { false, true })
                    {
                        double[][] line = Turned(drawn, turned);
                        double[] right = { -look[1], look[0] };
                        int side = Math.Sign(Lean(line, right));
                        string end = turned ? ", from its other end" : "";
                        InTheOpen();
                        string wrong = WrongSide(LooksOf(Lay(I, Line(line) + ", 'shape': 'line'" + Facing(look)), _lieutenant.Frame), line, side);
                        _check(wrong == null, "battle-shaped.either-way: my lieutenant's line runs along its look, " + what + end + ": the men look to the right of it (" + (wrong ?? "they do") + "; " + _said + ")");
                        wrong = WrongSide(SharedBy(Together[1], line, look), line, side);
                        _check(wrong == null, "battle-shaped.either-way: the same line for three formations, " + what + end + ": all of them look to the right of the look (" + (wrong ?? "they do") + "; " + _said + ")");
                        wrong = WrongSide(DrawnTogether(new[] { I, R }, line, look, null), line, side);
                        _check(wrong == null, "battle-shaped.either-way: I draw it along my look for two formations, " + what + end + ": they look to the right of it (" + (wrong ?? "they do") + "; " + _said + ")");
                    }
            }

            /// <summary>The share of one formation is laid anew, because many join it or many of it fall: it keeps the side the whole line has, though its own stretch alone would lean the other way.</summary>
            private void LaidAnewOnTheSameSide()
            {
                foreach (bool hand in new[] { false, true })
                    foreach (var (what, drawn, look) in new[] { Sided[0], Sided[3] })
                        foreach (bool turned in new[] { false, true })
                            foreach (bool more in new[] { true, false })
                            {
                                double[][] line = Turned(drawn, turned);
                                int side = Math.Sign(Lean(line, look));
                                // the archers get the stretch at that end which alone would lean the other way
                                bool first = Lean(Stretch(line, 0, 0.25), look) * side < Lean(Stretch(line, 0.75, 1), look) * side;
                                FormationClass[] who = first ? new[] { R, I } : new[] { I, R };
                                if (hand) DrawnTogether(who, line, look, null); else SharedBy(who, line, look);
                                string about = (hand ? "I draw " : "my lieutenant gives ") + what + (turned ? ", from its other end" : "") + " for the infantry and the archers";
                                if (H1(R) == null) { _check(false, "battle-shaped.one-look: " + about + ": both have a line (" + _said + ")"); continue; }
                                ShapedResult plan = H1(R).Plan;
                                if (more) Quietly(() => More(R, 40)); else foreach (Agent a in MenOf(F(R)).Take(6).ToList()) Dies(a);
                                Frames(80);
                                List<double[]> now = LooksOf(H1(R), _lieutenant.Frame);
                                string wrong = WrongSide(now, line, side) ?? WrongSide(LooksOf(H1(I), _lieutenant.Frame), line, side);
                                bool anew = H1(R) != null && !ReferenceEquals(H1(R).Plan, plan);
                                _check(wrong == null && anew && (!more || now.Count >= 40), "battle-shaped.one-look: " + about + ", and then " + (more ? "28 more archers join" : "half of the archers fall") + ": their share is laid anew, and all keep the side of the whole line (" + (wrong ?? "they do") + "; " + (anew ? "laid anew" : "not laid anew within eight seconds") + ", " + now.Count + " places)");
                            }
            }

            /// <summary>Four lines have to be laid anew in the same moment. The bench can't use up a picture's time, but each of them has to get its turn.</summary>
            private void FourLaidAnewAtOnce()
            {
                InTheOpen();
                FormationClass[] all = { I, R, C, H };
                GiveAll("", Order(I, "'do': 'shape', " + Forty), Order(R, "'do': 'shape', 'along': [[20, -20], [20, 20]]"), Order(C, "'do': 'shape', 'along': [[20, 50], [40, 80]]"), Order(H, "'do': 'shape', 'along': [[20, -50], [40, -80]]"));
                if (all.Any(k => H1(k) == null)) { _check(false, "battle-shaped.put-off: four formations have a line each (" + _said + ")"); return; }
                Quietly(() => { foreach (FormationClass k in all) More(k, 60); });
                Frames(100);
                string left = string.Join(", ", all.Where(k => WithoutPlace(k, H1(k)) > 0).Select(k => N(k) + " " + (H1(k) == null ? "no line" : WithoutPlace(k, H1(k)) + " without a place")));
                _check(left == "", "battle-shaped.put-off: four lines get many more men in the same moment: ten seconds later each has been laid anew, and every man has a place (" + (left == "" ? "they have" : left) + Trouble() + ")");
            }

            /// <summary>Do two pieces of it that don't touch come within 8 m of each other?</summary>
            private static bool Crowded(double[][] line)
            {
                for (int i = 0; i + 1 < line.Length; i++)
                    for (int j = i + 2; j + 1 < line.Length; j++)
                        for (int s = 0; s <= 10; s++)
                            if (ToLeg(new[] { line[i][0] + (line[i + 1][0] - line[i][0]) * s / 10, line[i][1] + (line[i + 1][1] - line[i][1]) * s / 10 }, line[j], line[j + 1]) < 8) return true;
                return false;
            }

            /// <summary>Forty lines made up by chance, each with a quarter at one end that alone would lean the other way, shared by two to four formations.</summary>
            private void OneSideByChance()
            {
                var dice = new Random(330);
                var wrong = new List<string>();
                var other = new List<string>();
                int tried = 0;
                for (int c = 0; tried < 40 && c < 20000; c++)
                {
                    int n = 3 + dice.Next(5);
                    double w = dice.NextDouble() * 2 * Math.PI, x = 20 + dice.Next(40), y = dice.Next(-40, 40);
                    var points = new List<double[]> { new[] { x, y } };
                    for (int k = 1; k < n; k++) { double l = 12 + dice.Next(14); x += l * Math.Cos(w); y += l * Math.Sin(w); w += (dice.NextDouble() - 0.5) * 3.2; points.Add(new[] { Math.Round(x, 2), Math.Round(y, 2) }); }
                    double[][] line = points.ToArray();
                    double turn = dice.NextDouble() * 2 * Math.PI;
                    double[] look = { Math.Round(Math.Cos(turn), 3), Math.Round(Math.Sin(turn), 3) };
                    double lean = Lean(line, look);
                    if (Math.Abs(lean) < 0.35 || line.Any(p => p[0] < -20 || p[0] > 130) || Crowded(line)) continue;
                    if (Math.Min(Lean(Stretch(line, 0, 0.25), look) * Math.Sign(lean), Lean(Stretch(line, 0.75, 1), look) * Math.Sign(lean)) > -0.3) continue;
                    tried++;
                    FormationClass[] who = new[] { I, R, H, C }.OrderBy(k => dice.Next()).Take(2 + dice.Next(3)).ToArray();
                    int extra = dice.Next(25);
                    string shape = dice.Next(2) == 0 ? "line" : "shield wall";
                    List<double[]> alone = AloneOn(line, look, shape), shared = SharedBy(who, line, look, shape, () => More(who[0], F(who[0]).CountOfUnits + extra));
                    string a = WrongSide(shared, line, Math.Sign(lean)), b = OtherThanAlone(shared, alone, line), about = string.Join(", ", who.Select(k => k.ToString())) + ", " + shape + ", " + Line(line) + Facing(look) + ": ";
                    if (a != null) wrong.Add(about + a);
                    if (b != null) other.Add(about + b);
                }
                _check(wrong.Count == 0 && tried == 40, "battle-shaped.look-mean: " + tried + " lines made up by chance and shared by two to four formations, each with a stretch that alone would lean the other way: all men stand square on the side of the whole line (" + wrong.Count + " wrong: " + All0(wrong.Take(3)) + ")");
                _check(other.Count == 0 && tried == 40, "battle-shaped.same-line: the same " + tried + " lines: all men look as they do when one formation has the line for itself (" + other.Count + " wrong: " + All0(other.Take(3)) + ")");
            }

            private void NotShared()
            {
                InTheOpen();
                GiveAll("", Order(I, Eighty), Order(R, Eighty.Replace("'line'", "'shield wall'")));
                _check(H1(I) != null && Own(I).Length > 79, "contract 7.4: the same places in one answer, but another shape: that isn't the same line, and the first has all of it (" + Row(I) + ")");
                RefusedForTheOthers("my lieutenant gives the archers the infantry's line in the same answer, but as a shield wall", _said);
                InTheOpen();
                GiveAll("", Order(I, "'do': 'shape', " + Forty + ", 'shape': 'line'"), Order(R, "'do': 'shape', 'along': [[60, -20], [60, 20]], 'shape': 'line'"));
                _check(Own(I).Length > 39 && Own(R).Length > 39, "contract 7.4: two lines in one answer: each has its own whole (" + Own(I).Length + " and " + Own(R).Length + " m)");
                InTheOpen();
                GiveAll("", Order(I, Eighty));
                double[] first = Stands(H1(I))[0];
                GiveAll("", Order(I, Eighty.Replace("'line'", "'shield wall'")));
                _check(Own(I).Length > 79 && Own(I).Shape == "shield wall" && Apart(first, Stands(H1(I))[0]) < 1, "battle-shaped.ends: the same formation gets the same line in the other spacing: it shares it with nobody, least of all with itself (" + Row(I) + ")");
            }

            // ---------- whoever may be ordered ----------

            private void EachKind()
            {
                foreach (FormationClass k in new[] { I, R, C, H })
                {
                    InTheOpen();
                    string name = N(k);
                    ShapedHeld h = Lay(k, Forty, 60);
                    _check(h != null && h.Plan.Places.Count >= F(k).CountOfUnits && _lieutenant.Given.SequenceEqual(new[] { name }) && Trouble() == "", "battle-shaped.as-points: " + name + " (" + k + ") gets a line, and six seconds later it stands and is the lieutenant's (" + (h == null ? "no line" : h.Plan.Places.Count + " places") + "; " + _said + "; " + Has() + Trouble() + ")");
                    Clean("a line for " + name);
                }
                InTheOpen();
                GiveAll("", Order(I, "'do': 'shape', " + Forty), Order(R, "'do': 'shape', 'along': [[20, -20], [20, 20]]"), Order(C, "'do': 'shape', 'along': [[20, 50], [40, 80]]"), Order(H, "'do': 'shape', 'along': [[20, -50], [40, -80]]"));
                Frames(50);
                _check(new[] { I, R, C, H }.All(k => H1(k) != null) && _lieutenant.Given.Count == 4 && Trouble() == "", "battle-shaped.as-points: all four in one answer, each along a line of its own (" + string.Join(", ", new[] { I, R, C, H }.Select(k => N(k) + (H1(k) == null ? " none" : " " + H1(k).Plan.Places.Count))) + "; " + Has() + Trouble() + ")");
                InTheOpen();
                GiveAll("'men': [{'from': '" + N(I) + "', 'to': 'left wing', 'men': 8}], ", "{'formation': 'left wing', 'do': 'shape', " + Forty + "}");
                Frames(50);
                Formation wing = _mine.FormationsIncludingSpecialAndEmpty.FirstOrDefault(f => f.CountOfUnits == 8 && f != F(H));
                _check(wing != null && ShapedDoors.Of(wing) != null && _lieutenant.Moment(true).Own.Any(f => f.Name == "left wing" && f.Places >= 8) && Trouble() == "", "battle-shaped.as-points: one made in the battle, eight men of the infantry as the left wing, gets its line in the same answer (" + _said + Trouble() + ")");
            }

            private static readonly string[] Broken = { "orders are over", "code failed", "after an error", "stays out of this battle" };
            private bool AllOver() => Broken.Any(b => _said.Contains(b)) || Screen.Any(s => Broken.Any(b => s.Contains(b)));

            private void MyGuards()
            {
                const string id = "battle-shaped.guards-line", named = "'guards': true, ";
                InTheOpen();
                _once = N(G);
                GiveAll(named, Order(G, "'do': 'shape', " + Forty));
                ShapedHeld h = H1(G);
                _check(h != null && h.Plan.Places.Count >= 5 && !AllOver() && Trouble() == "", id + ": my words name my guards, and they alone get a line: they stand along it (" + (h == null ? "no line" : h.Plan.Places.Count + " places") + "; " + _said + Trouble() + ")");
                _check(!_lieutenant.Given.Contains(N(G)), "battle-lieutenant.ordered-once: and they are mine again right after (" + Has() + ")");
                _check(_said.Contains("all 5 men"), "battle-lieutenant.line-told: the lieutenant gave that line, so I am told how many of my guards have a place, as for any other (" + _said + ")");
                Frames(100);
                _check(H1(G) != null && Own(G)?.Places >= 5, "contract 7.8: ten seconds later the line stands on as if I had drawn it (" + Row(G) + ")");
                Hand(OrderType.Charge, G);
                Frames(10);
                _check(H1(G) == null && Does(F(G)).StartsWith("Charge"), "battle-shaped.ends: I send them on a charge by hand: the line is over (" + Does(F(G)) + ")");
                foreach (FormationClass[] order in new[] { new[] { G, I }, new[] { I, G }, new[] { R, G, H }, new[] { H, I, G } })
                {
                    InTheOpen();
                    _once = N(G);
                    GiveAll(named, order.Select(k => Order(k, Eighty)).ToArray());
                    ShapedHeld[] all = order.Select(H1).ToArray();
                    string wrong = all.Any(x => x == null) ? "not all stand" : NotSideBySide(all.Select(Stands).ToList(), 1.3) ?? (order.Any(k => Own(k).Waiting != 0) ? "some wait" : null);
                    _check(wrong == null, id + ": " + string.Join(", ", order.Select(N)) + " get the same line in one answer: side by side in the order of the orders, each on places of its own (" + (wrong ?? string.Join(", ", all.Select(x => M(Stands(x).Min(p => p[1])) + " to " + M(Stands(x).Max(p => p[1]))))) + "; " + _said + Trouble() + ")");
                }
                InTheOpen();
                GiveAll("", Order(G, "'do': 'shape', " + Forty), Order(I, "'do': 'shape', " + Forty));
                _check(H1(G) == null && On(G).Count == 0 && _said.Contains("guards") && Own(I)?.Length > 39, "battle-lieutenant.guards: my words don't name them: they get no line, it is said, and the infantry has the whole line for itself (" + All0(On(G)) + "; " + _said + "; the infantry " + Row(I) + ")");
                InTheOpen();
                _once = N(G);
                GiveAll(named, Order(G, "'do': 'shape', " + Forty + ", 'then': {'do': 'charge'}"));
                h = H1(G);
                if (h != null) AtTheirPlaces(G, h, 5);
                Frames(50);
                _check(h != null && H1(G) != null && !Does(F(G)).StartsWith("Charge") && _said.Contains("guards"), "battle-lieutenant.ordered-once: a line and a charge to follow: they get the line, nothing follows when it is reached, and that is said (" + Does(F(G)) + "; " + _said + ")");
                InTheOpen();
                _once = N(G);
                GiveAll(named + "'write': [{'name': 'my line', 'definition': {'name': 'my line', 'start': 'a', 'steps': {'a': {'order': {'do': 'shape', " + Forty + "}, 'rules': [{'if': 'false', 'end': true}]}}}}], ", Order(G, "'do': 'rules', 'order': 'my line'"));
                _check(H1(G) == null && _said.Contains("guards"), "battle-lieutenant.ordered-once: no written order for them, also when it only gives a line (" + _said + ")");
            }

            /// <summary>A line for my guards once ended all of my lieutenant's orders. So what the others were told in the same answer is looked at, at once and some seconds later.</summary>
            private void MyGuardsAndTheOthers()
            {
                const string id = "battle-shaped.guards-line";
                foreach (bool share in new[] { true, false })
                {
                    InTheOpen();
                    _once = N(G);
                    GiveAll("", Order(H, "'do': 'charge'"));                  // from an answer before
                    GiveAll("'guards': true, ", Order(G, share ? Eighty : "'do': 'shape', 'along': [[25, -20], [25, 20]]"), Order(I, Eighty), Order(R, "'do': 'go', 'at': [10, 60]"), Order(C, "'do': 'shape', 'along': [[60, 50], [60, 90]]"));
                    string first = _said;
                    foreach (int later in new[] { 0, 30, 100 })
                    {
                        Frames(later);
                        string at = share ? "sharing the infantry's line" : "along a line of their own", when = later == 0 ? "at once" : (later == 30 ? "three" : "thirteen") + " seconds later";
                        _check(new[] { I, R, C, H }.All(k => _lieutenant.Given.Contains(N(k))) && !_lieutenant.Given.Contains(N(G)), id + ": my guards " + at + ", " + when + ": the lieutenant still has the other four, and only the guards are mine (" + Has() + "; " + first + Trouble() + ")");
                        _check(H1(I) != null && H1(C) != null && Does(F(R)) == "Move" && Does(F(H)).StartsWith("Charge") && H1(G) != null, id + ": my guards " + at + ", " + when + ": the others' lines, their march and their charge stand, and the guards' line too (" + string.Join(", ", new[] { I, C, G }.Select(k => N(k) + (H1(k) == null ? " none" : " a line"))) + ", " + N(R) + " " + Does(F(R)) + ", " + N(H) + " " + Does(F(H)) + ")");
                    }
                    GiveAll("", Order(I, "'do': 'charge'"));
                    _check(Does(F(I)).StartsWith("Charge") && !AllOver(), id + ": and the next words still move men: the infantry charges (" + Does(F(I)) + "; " + _said + ")");
                    Clean("my guards " + (share ? "sharing a line" : "along their own line"));
                }
            }

            /// <summary>Its general's own formation and his guard are none of the agent's.</summary>
            private void TheirGeneralsOwn()
            {
                Formation his = null, guard = null;
                JObject w = null;
                _hole = null; Sights.Clear(); ShapedDoors.Clear();
                Theirs(() =>
                {
                    his = _theirs.GetFormation(FormationClass.General); guard = _theirs.GetFormation(FormationClass.Bodyguard);
                    Agent general = Man(_theirs, FormationClass.General, 230, 10);
                    general.Formation = his;
                    foreach (string f in new[] { "_generalAgent", "GeneralAgent" }) try { Set(_theirs, f, general); break; } catch (MissingFieldException) { }
                    for (int i = 0; i < 4; i++) Man(_theirs, FormationClass.Bodyguard, 232 + i, 12).Formation = guard;
                });
                // the bench calls every battle a siege for which something is set up beforehand; there is no castle in this one
                PartForLines();
                _seen.Clear();
                string[] own = (Last?["moment"]?["own"] as JArray)?.Select(f => f["name"] + " " + f["slot"]).ToArray() ?? new string[0];
                _check(own.Length == 2 && own.All(x => int.Parse(x.Split(' ').Last()) < 8), "battle-orders.general-apart: his own formation and his guard aren't among the agent's formations (" + All0(own) + ")");
                int n = (int)Last["n"];
                string[] names = { "general", "guards", "guard", "bodyguard", "bodyguards", "infantry 2", "their guards" };
                Answers("{'wake': " + n + ", 'guards': true, 'orders': [" + string.Join(", ", names.Select(x => "{'formation': '" + x + "', 'do': 'shape', " + Forty + "}")) + ", {'formation': 'infantry', 'do': 'shape', " + Forty + "}]}");
                w = Next(n);
                Until(() => false, 150);
                _check(w != null && ShapedDoors.Of(his) == null && ShapedDoors.Of(guard) == null && ShapedDoors.All.All(h => (int)h.F.FormationIndex < 8) && !Calls.Any(c => c.StartsWith("their General ") || c.StartsWith("their Bodyguard ")), "battle-orders.general-apart: whatever name it tries, with \"guards\": true beside it, neither gets a line or any other order (" + All0(Calls.Where(c => c.StartsWith("their General ") || c.StartsWith("their Bodyguard "))) + "; " + Texts(w?["last"]) + ")");
                _check(ShapedDoors.Of(_theirs.GetFormation(I)) != null, "battle-orders.checked: and its infantry's line of the same answer is given (" + Texts(w?["last"]) + ")");
            }

            // ---------- before the fight ----------

            private void TheFightBegins() { Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true); }

            private void BeforeTheFightMine()
            {
                foreach (bool hand in new[] { false, true })
                {
                    InTheOpen(null, false);
                    GiveAll("", Order(I, "'do': 'shape', " + Forty), Order(R, "'do': 'shape', 'along': [[20, -20], [20, 20]]"));
                    Frames(20);
                    bool waits = H1(I) == null && H1(R) == null && !Calls.Any(c => c.Contains("SetMovementOrder"));
                    if (hand) { Hand(OrderType.HoldFire, I); Frames(3); }
                    TheFightBegins();
                    Frames(20);
                    if (!hand) _check(waits && H1(I) != null && H1(R) != null && _lieutenant.Given.Count == 2, "contract 7.7: a line given while I place my men: nobody moves; when the fight begins it is carried out (" + (waits ? "" : "they didn't wait; ") + (H1(I) == null ? "no line" : "a line of " + H1(I).Plan.Places.Count) + "; " + Heard1() + ")");
                    else _check(waits && H1(I) == null && H1(R) != null, "battle-lieutenant.my-hand: I order the infantry by hand before the fight begins: its line never comes, and the archers' does (" + (H1(I) == null ? "none" : "a line") + ", " + (H1(R) == null ? "none" : "a line") + "; " + Heard1() + ")");
                }
                InTheOpen(null, false);
                DrawByHand(I, new[] { 40.0, -20 }, new[] { 40.0, 20 }, new[] { 1.0, 0 });
                Frames(20);
                bool there = H1(I) != null;
                TheFightBegins();
                Frames(20);
                _check(there && H1(I) != null, "contract 7.7: by my own hand it works while I place my men, and it stands on when the fight begins (" + there + ", then " + (H1(I) != null) + ")");
            }

            private void BeforeTheFightTheirs()
            {
                _hole = null; Sights.Clear(); ShapedDoors.Clear();
                _least = 0;
                try { Theirs(); } finally { _least = null; }
                PartForLines();
                MenArePlaced();
                int n = (int)Last["n"];
                Answers("{'wake': " + n + ", 'orders': [{'formation': 'infantry', 'do': 'shape', " + Forty + ", 'why': 'x'}]}");
                Until(() => ShapedDoors.Of(_theirs.GetFormation(I)) != null, 700);
                bool early = ShapedDoors.Of(_theirs.GetFormation(I)) != null;
                TheFightBegins();
                bool then = Until(() => ShapedDoors.Of(_theirs.GetFormation(I)) != null);
                _check(!early && then, "contract 7.7: a line in the plan of the enemy's agent: nobody moves before the fight, and when it begins it is carried out (" + (early ? "it stood before; " : "") + (then ? "it stands" : "it never came") + "; " + Texts(Last?["last"]) + "; " + All0(Screen) + ")");
            }

            /// <summary>
            /// What a line shall look at, ordered before the fight, goes by what the agent knows. A name it hasn't been given, as my lieutenant while I attack and place my men: refused by it. A name it has without a place, as the enemy's
            /// agent: taken, and looked up when the fight begins. "enemy" is always taken. Settled by the command center on Dec 27, 2026.
            /// </summary>
            private void LooksBeforeTheFight()
            {
                foreach (bool enemy in new[] { false, true })
                {
                    string face = enemy ? "enemy" : "their infantry";
                    // my lieutenant
                    InTheOpen(null, false);
                    GiveAll("", Order(I, "'do': 'shape', " + Forty + ", 'face': '" + face + "'"));
                    bool early = H1(I) != null;
                    string said = _said;
                    double[] rear = _lieutenant.Frame.ToMap(new[] { 5.0, 0 });
                    TheirsTo((float)rear[0], (float)rear[1]);                    // their infantry was ahead when the order was given; when the fight begins it stands behind the line
                    TheFightBegins();
                    Frames(20);
                    _taken = null;
                    said += " | then: " + Heard1();
                    ShapedHeld h = H1(I);
                    TellLooks("my lieutenant", face, enemy, early, h, h == null ? 0 : Towards(h, rear[0], rear[1]), said);

                    // the enemy's agent, in its plan: he has the name, so the order is taken, and it is looked up when the fight begins
                    _hole = null; Sights.Clear(); ShapedDoors.Clear();
                    _least = 0;
                    try { Theirs(); } finally { _least = null; }
                    PartForLines();
                    MenArePlaced();
                    int n = (int)Last["n"];
                    Answers("{'wake': " + n + ", 'orders': [{'formation': 'infantry', 'do': 'shape', " + Forty + ", 'face': '" + face + "', 'why': 'x'}]}");
                    Until(() => ShapedDoors.Of(_theirs.GetFormation(I)) != null, 700);
                    early = ShapedDoors.Of(_theirs.GetFormation(I)) != null;
                    rear = FieldOf().Frame.ToMap(new[] { 5.0, 0 });
                    double[] ahead = FieldOf().Frame.ToMap(new[] { 55.0, 0 });
                    Quietly(() =>
                    {
                        int i = 0;
                        foreach (Agent a in MenOf(F(I))) PutAt(a, (float)rear[0] - i / 5, (float)rear[1] + i++ % 5);
                        F(I).OnUnitAddedOrRemoved();
                        if (enemy) return;
                        i = 0;                                   // by name it is the infantry they look at, though others of mine stand nearer, before the line
                        foreach (Agent a in MenOf(F(C))) PutAt(a, (float)ahead[0], (float)ahead[1] + i++);
                        F(C).OnUnitAddedOrRemoved();
                    });
                    TheFightBegins();
                    Until(() => ShapedDoors.Of(_theirs.GetFormation(I)) != null);
                    Next(n);
                    h = ShapedDoors.Of(_theirs.GetFormation(I));
                    TellLooks("the enemy's agent", face, true, early, h, h == null ? 0 : Towards(h, rear[0], rear[1]), string.Join(" | ", Wakes().Select(x => Texts(x["last"]))));
                }
            }
            private void TellLooks(string who, string face, bool taken, bool early, ShapedHeld h, double to, string said)
            {
                string begin = "battle-shaped.face-known: before the fight " + who + " orders a line that looks at \"" + face + "\": ", found = (early ? "it stood before; " : "") + (h == null ? "no line" : to > 0 ? "a line, and they look there" : "a line, and they look the other way") + "; " + said;
                if (taken) _check(!early && h != null && to > 0, begin + "it is taken, and looked up when the fight begins: the men look to where " + (face == "enemy" ? "the nearest of theirs stand" : "that formation stands") + " then, not where it stood when it was ordered (" + found + ")");
                else _check(!early && h == null && System.Text.RegularExpressions.Regex.IsMatch(said, "not given, [^|/]*their infantry"), begin + "that name it hasn't been given, for theirs are hidden from me: refused by it, and no line comes when the fight begins either (" + found + ")");
            }

            // ---------- what ends it ----------

            private void WhatEndsIt()
            {
                const string id = "battle-shaped.ends";
                foreach (var (what, rest) in new[]
                {
                    ("a march", "'do': 'go', 'at': [0, 0]"), ("a charge", "'do': 'charge'"), ("an advance", "'do': 'advance', 'target': 'their infantry'"), ("falling back", "'do': 'fall back'"), ("following me", "'do': 'follow', 'whom': 'general'"), ("running from the field", "'do': 'retreat'"), ("a written order", "'do': 'rules', 'order': 'hold a place', 'at': [0, 0]"),
                    ("a stop in loose order", "'do': 'stop', 'shape': 'loose'"), ("a stop in the shape it has, a line", "'do': 'stop', 'shape': 'line'")
                })
                {
                    InTheOpen();
                    bool stood = Lay(I, Forty + ", 'shape': 'line'") != null;
                    GiveAll("", Order(I, rest));
                    Frames(10);
                    _check(stood && H1(I) == null && Own(I)?.Places == null, id + ": along a line, and then " + what + " (" + Q0(rest) + "): the line is over (" + (H1(I) == null ? "it is" : "it stands; " + Row(I)) + "; " + _said + ")");
                    if (rest.Contains("loose")) _check(Own(I)?.Shape == "loose" || !_said.Contains("loose: given"), "battle-orders.one-order: and the men stand in loose order, or it isn't called given (" + Own(I)?.Shape + "; " + _said + ")");
                }
                // a stop that says nothing of a shape: they stay where they stand, as scattered men do
                InTheOpen();
                ShapedHeld on = Lay(I, Forty + ", 'shape': 'line'");
                if (on != null) AtTheirPlaces(I, on, 20);
                Frames(6);
                List<double[]> before = on == null ? new List<double[]>() : Stands(on);
                GiveAll("", Order(I, "'do': 'stop'"));
                Frames(20);
                ShapedHeld still = H1(I);
                _check(on != null && still != null && Own(I)?.There == 20 && Stands(still).Count == before.Count && Stands(still).Zip(before, (p, q) => Apart(p, q)).Max() < 0.6, id + ": all twenty stand along a line, and then a stop without a shape: that doesn't end it, they stay where they stand (" + (still == null ? "no line; " + Does(F(I)) : Row(I)) + "; " + _said + ")");
                // the same stop while they are still on their way, 30 m before the line: they stop where they are
                InTheOpen();
                bool gone = Lay(I, Forty + ", 'shape': 'line'") != null;
                Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(I))) { double[] way = _lieutenant.Frame.ToMap(new[] { 10.0, i++ - 9.5 }); PutAt(a, (float)way[0], (float)way[1]); } F(I).OnUnitAddedOrRemoved(); });
                Frames(6);
                GiveAll("", Order(I, "'do': 'stop'"));
                Frames(20);
                still = H1(I);
                double[] sent = Off(F(I).OrderPosition);
                _check(gone && Apart(sent, new[] { 10.0, 0 }) < 12 && (still == null || Stands(still).All(p => p[0] < 25)), "battle-shaped.stop-on-the-way: told to stop while they are on their way to a line, 30 m before it: they stop where they are, and no place on that line calls them any more (they are at [10, 0], sent to " + M(sent) + ", " + (still == null ? "no line" : "a line about " + M(Stands(still).Average(p => p[0])) + " ahead") + "; " + _said + ")");
                InTheOpen();
                Lay(I, Forty);
                GiveAll("", Order(I, "'do': 'shape', 'along': [[60, -10], [60, 10]]"));
                _check(H1(I) != null && ShapedDoors.All.Count == 1 && Stands(H1(I)).All(p => p[0] > 50), id + ": a new line takes the place of the old one (" + ShapedDoors.All.Count + " lines; " + Row(I) + ")");
                InTheOpen();
                Lay(I, Forty);
                foreach (Agent a in MenOf(F(I)).ToList()) Dies(a);
                Frames(10);
                _check(H1(I) == null, "contract 5: the last of its men has fallen: the line is over (" + ShapedDoors.All.Count + " lines left)");
                InTheOpen();
                Lay(I, Forty);
                foreach (string m in new[] { "OnEndMission", "OnMissionStateFinalized", "OnRemoveBehavior" }) typeof(MissionBehavior).GetMethod(m, All).Invoke(_shaped, null);
                _check(ShapedDoors.All.Count == 0, "contract 5: the battle is over: no line is left (" + ShapedDoors.All.Count + ")");
            }

            /// <summary>A plain stop while some have reached their places and the others are 20 m behind them. It goes by the whole formation: from seven in ten on the line stands and the others still walk up to it, before that all stop where they are.</summary>
            private void StopWithSomeThere()
            {
                foreach (int there in new[] { 13, 14, 15 })
                {
                    InTheOpen();
                    ShapedHeld h = Lay(I, Forty + ", 'shape': 'line'");
                    if (h == null) { _check(false, "battle-shaped.ends: a line for twenty men stands (" + _said + ")"); return; }
                    List<double[]> places = Stands(h);
                    double[] middle = new double[2];
                    Quietly(() =>
                    {
                        int i = 0;
                        foreach (Agent a in MenOf(F(I)))
                        {
                            int seat = h.At(a);
                            if (seat < 0) continue;
                            double[] at = { places[seat][0] - (i++ < there ? 0 : 20), places[seat][1] }, map = _lieutenant.Frame.ToMap(at);
                            PutAt(a, (float)map[0], (float)map[1]);
                            middle[0] += at[0] / 20; middle[1] += at[1] / 20;
                        }
                        F(I).OnUnitAddedOrRemoved();
                    });
                    Frames(6);
                    int? before = Own(I)?.There;
                    GiveAll("", Order(I, "'do': 'stop'"));
                    Frames(20);
                    ShapedHeld still = H1(I);
                    if (there < 14)
                    {
                        double[] sent = Off(F(I).OrderPosition);
                        _check(before == there && still == null && Apart(sent, middle) < 12, "battle-shaped.stop-on-the-way: " + there + " of twenty have reached their places, just under seven in ten, and then a plain stop: the line is over, and all stop where they are (" + before + " there before; " + (still == null ? "no line" : "it stands; " + Row(I)) + "; about " + M(middle) + ", sent to " + M(sent) + "; " + _said + ")");
                        continue;
                    }
                    bool same = still != null && Stands(still).Count == places.Count && Stands(still).Zip(places, (p, q) => Apart(p, q)).Max() < 0.6;
                    _check(before == there && same && Own(I)?.There == there, "battle-shaped.ends: " + there + " of twenty have reached their places, " + (there == 14 ? "exactly seven in ten" : "a little more than seven in ten") + ", and then a plain stop: the line stands as it was (" + before + " there before; " + (still == null ? "no line; " + Does(F(I)) : same ? Row(I) : "other places; " + Row(I)) + "; " + _said + ")");
                    if (still == null) continue;
                    _check(MenOf(F(I)).All(a => still.At(a) >= 0), "battle-shaped.ends: and each of the " + (20 - there) + " who are still on their way keeps his place on it (" + MenOf(F(I)).Count(a => still.At(a) < 0) + " have none)");
                    AtTheirPlaces(I, still, 20);
                    Frames(6);
                    _check(H1(I) != null && Own(I)?.There == 20, "battle-shaped.ends: they walk up to it after the stop, and then all twenty stand there (" + Row(I) + ")");
                }
            }
            private static string Q0(string s) => s.Replace('\'', '"');

            private void WhatDoesnt()
            {
                foreach (var (what, act) in new (string, Action)[]
                {
                    ("an order for another formation", () => GiveAll("", Order(R, "'do': 'charge'"))), ("an order for it that can't be given", () => GiveAll("", Order(I, "'do': 'shape', 'along': ['nowhere']"))), ("a stop of my lieutenant by a key", () => { StopNow("a key"); Frames(10); }), ("its formation given back to me", () => { Give("{'say': 'yours', 'give_back': ['" + N(I) + "']}"); Frames(10); }), ("a minute in which nothing happens", () => Frames(600))
                })
                {
                    InTheOpen();
                    ShapedHeld h = Lay(I, Forty);
                    Calls.Clear();
                    act();
                    Frames(30);
                    _check(h != null && H1(I) != null && Own(I)?.Places >= 26 && On(I).Count == 0, (what.StartsWith("a stop") || what.StartsWith("its formation") ? "battle-lieutenant.line-stands: " : "battle-shaped.ends: ") + what + ": the line stands on, and nothing is ordered (" + Row(I) + "; " + All0(On(I)) + "; " + Has() + ")");
                }
            }

            /// <summary>Where each man of the infantry has his place.</summary>
            private Dictionary<Agent, double[]> Seats(ShapedHeld h) => MenOf(F(I)).Where(a => h.At(a) >= 0).ToDictionary(a => a, a => new[] { h.Plan.Places[h.At(a)].X, h.Plan.Places[h.At(a)].Y });

            /// <summary>What it was told of horses, as the game keeps it: Free, Mount or Dismount.</summary>
            private static string Rides(Formation f) { object o = typeof(Formation).GetProperty("RidingOrder", All).GetValue(f); return Of(o.GetType(), "OrderEnum").GetValue(o).ToString(); }

            /// <summary>Along a line and told to stop, or the same line given again: what else the order says of shooting, riding and facing is carried out, and nobody gets another place for it.</summary>
            private void OtherWords()
            {
                foreach (bool again in new[] { false, true })
                    foreach (var (what, rest, done) in new (string, string, Func<ShapedHeld, string>)[]
                    {
                        ("to hold their fire", "'shoot': false", h => On(I).Any(c => c.Contains("SetFiringOrder")) && Own(I)?.Shooting == false ? null : "shooting " + Own(I)?.Shooting),
                        ("to get off their horses", "'ride': 'dismount'", h => Rides(F(I)) == "Dismount" ? null : "riding " + Rides(F(I))),
                        ("to look back", "'face': 'back'", h => { double[] rear = _lieutenant.Frame.ToMap(new[] { -1000.0, 0 }); return Towards(h, rear[0], rear[1]) > 0 ? null : "they look as before"; }),
                        ("to look back, as a direction", "'face': [-1, 0]", h => { double[] rear = _lieutenant.Frame.ToMap(new[] { -1000.0, 0 }); return Towards(h, rear[0], rear[1]) > 0 ? null : "they look as before"; })
                    })
                    {
                        string line = Forty + ", 'shape': 'line'", how = again ? "the same line again" : "a stop";
                        InTheOpen();
                        ShapedHeld h = Lay(I, line + ", 'face': 'ahead'");
                        if (h == null) { _check(false, "battle-shaped.other-words: a line for twenty men stands (" + _said + ")"); return; }
                        AtTheirPlaces(I, h, 20);
                        Frames(6);
                        Dictionary<Agent, double[]> had = Seats(h);
                        Calls.Clear();
                        GiveAll("", Order(I, (again ? "'do': 'shape', " + line + (rest.Contains("face") ? "" : ", 'face': 'ahead'") : "'do': 'stop'") + ", " + rest));
                        Frames(20);
                        h = H1(I);
                        string wrong = h == null ? "no line" : done(h);
                        _check(wrong == null && _said.Contains(": given"), "battle-shaped.other-words: along a line, " + how + ", and with it they are told " + what + ": that is carried out (" + (wrong ?? "it is") + "; " + _said + ")");
                        if (h == null) continue;
                        Dictionary<Agent, double[]> has = Seats(h);
                        int moved = had.Count(x => !has.TryGetValue(x.Key, out double[] at) || Apart(at, x.Value) > 0.6);
                        _check(had.Count == 20 && moved == 0, "battle-shaped.other-words: " + how + " with a word more, " + what + ": nobody is laid out anew (" + moved + " of " + had.Count + " have another place)");
                    }
            }

            private void MyHandEndsIt()
            {
                foreach (var (order, ends) in new[] { (OrderType.Charge, true), (OrderType.FallBack, true), (OrderType.Retreat, true), (OrderType.ArrangementLoose, true), (OrderType.ArrangementLine, true), (OrderType.ArrangementCloseOrder, true), (OrderType.LookAtEnemy, false), (OrderType.HoldFire, false), (OrderType.Dismount, false) })
                {
                    InTheOpen();
                    ShapedHeld h = Lay(I, Forty + ", 'shape': 'line'");
                    Hand(order, I);
                    Frames(20);
                    _check(h != null && H1(I) == null == ends && !_lieutenant.Given.Contains(N(I)), (ends ? "battle-shaped.ends" : "contract 5") + ": my hand gives " + order + ": " + (ends ? "an order of movement or of shape: the line is over" : "neither movement nor shape: the line stands on") + ", and the formation is mine (" + (H1(I) == null ? "over" : "it stands") + "; " + Has() + ")");
                }
            }

            /// <summary>My own hand stops them: at their places they stay along the line, on their way there they stop where they are.</summary>
            private void MyHandStopsThem()
            {
                foreach (int there in new[] { 20, 0 })
                {
                    InTheOpen();
                    ShapedHeld h = Lay(I, Forty + ", 'shape': 'line'");
                    if (h != null) AtTheirPlaces(I, h, there);
                    Frames(6);
                    Hand(OrderType.StandYourGround, I);
                    Frames(20);
                    bool over = H1(I) == null;
                    _check(h != null && over == (there == 0) && !_lieutenant.Given.Contains(N(I)), "battle-shaped." + (there == 0 ? "stop-on-the-way: I stop them by hand while nobody has reached the line: it is over" : "ends: I stop them by hand once all stand along the line: it stands") + ", and the formation is mine (" + (over ? "no line" : Row(I)) + "; " + Has() + ")");
                }
            }

            /// <summary>Its line isn't given to a formation that is mine by then, and none after the battle is decided.</summary>
            private void OverTakesNoLine()
            {
                InTheOpen();
                double t = _lieutenant.T;
                Frames(20);
                Hand(OrderType.StandYourGround, I);
                _taken = Give(Orders(Order(I, "'do': 'shape', " + Forty)), _lieutenant.T - t);
                Frames(20);
                _check(H1(I) == null && Does(F(I)) == "Stop", "battle-lieutenant.my-hand: a line of an answer to words from before my order by hand: it isn't given any more (" + Does(F(I)) + "; " + Heard1() + ")");
                InTheOpen();
                Lay(I, Forty);
                _lieutenant.OnMissionResultReady(null);
                GiveAll("", Order(R, "'do': 'shape', " + Forty));
                _check(H1(R) == null, "battle-lieutenant.decided: the battle is decided: no line is given any more (" + (H1(R) == null ? "none" : "one stands") + "; " + _said + ")");
            }

            // ---------- by my own hand ----------

            /// <summary>What my drawing does when I let go: the line is worked out for the chosen formations and given. The mouse itself isn't here.</summary>
            private bool DrawByHand(FormationClass k, double[] from, double[] to, double[] look)
            {
                var line = new List<double[]>();
                for (int i = 0; i <= 80; i++) { double[] at = _lieutenant.Frame.ToMap(new[] { from[0] + (to[0] - from[0]) * i / 80, from[1] + (to[1] - from[1]) * i / 80 }); line.Add(new[] { at[0], at[1], 5 }); }
                bool did = false;
                Quietly(() => { List<ShapedPart> parts = _shaped.Work(new[] { F(k) }, line, ArrangementOrder.ArrangementOrderEnum.Line, _lieutenant.Frame.TurnToMap(look), null, null); did = _shaped.Give(parts, ArrangementOrder.ArrangementOrderEnum.Line).Count == 1; });
                return did;
            }

            private void DrawnByMyHand()
            {
                foreach (string before in new[] { "'do': 'go', 'at': [10, 0]", "'do': 'shape', 'along': [[20, -20], [20, 20]]", "'do': 'rules', 'order': 'hold a place', 'at': [10, 0]", "'do': 'charge'" })
                {
                    InTheOpen();
                    GiveAll("", Order(I, before), Order(R, "'do': 'go', 'at': [10, 60]"));
                    bool had = _lieutenant.Given.Contains(N(I));
                    bool did = DrawByHand(I, new[] { 40.0, -20 }, new[] { 40.0, 20 }, new[] { 1.0, 0 });
                    Calls.Clear();
                    Frames(100);
                    ShapedHeld h = H1(I);
                    _check(had && did && !_lieutenant.Given.Contains(N(I)) && _lieutenant.Given.Contains(N(R)), "battle-shaped.by-hand: I draw a line for the infantry while it is under " + Q0(before) + ": the lieutenant lets it go and keeps the archers (" + (had ? "" : "it never had it; ") + Has() + "; " + Heard1() + ")");
                    _check(h != null && Stands(h).All(p => Math.Abs(p[0] - 40) < 3) && On(I).Count == 0, "battle-shaped.by-hand: and ten seconds later my line stands where I drew it, without a call from the lieutenant (" + (h == null ? "no line" : "about " + M(Stands(h).Average(p => p[0])) + " ahead") + "; " + All0(On(I)) + ")");
                }
            }

            // ---------- only asked ----------

            private BattleHands HandsNow() => (BattleHands)typeof(BattleMine).GetFields(All).First(x => x.FieldType == typeof(BattleHands)).GetValue(_lieutenant);

            private void OnlyAsked()
            {
                BattleLineTold Ask(FormationClass k, string rest)
                {
                    BattleOrder o = BattleAnswers.Read(Orders(Order(k, "'do': 'shape', " + rest)).Replace('\'', '"'), mine: true).Orders.Single();
                    BattleLineTold t = HandsNow().AskLine(o);
                    for (int i = 0; i < 60 && t == null; i++) { Frames(1); t = HandsNow().AskLine(o); }   // null: not known yet, asked again in each picture
                    return t;
                }
                foreach (var (k, rest) in new[] { (I, Forty + ", 'shape': 'line'"), (I, Forty + ", 'shape': 'shield wall', 'width': 20"), (R, "'along': [[40, -3], [40, 3]]") })
                {
                    InTheOpen(() => { foreach (Agent a in MenOf(F(R))) Armed(a, 24); });
                    Frames(2);
                    Calls.Clear();
                    BattleLineTold t = Ask(k, rest);
                    bool still = Calls.Count == 0 && ShapedDoors.All.Count == 0;
                    Lay(k, rest);
                    BattleFormation f = Own(k);
                    _check(t != null && t.Why == null && still, "contract 7.9: a line is only asked about, " + Q0(rest) + ": the numbers come, and nobody moves (" + (t == null ? "nothing came" : t.Why ?? "no reason against it") + "; " + All0(Calls) + ")");
                    if (t == null) continue;
                    _check(t.Men == f.Men && t.Places == f.Places && t.CanShoot == f.CanShoot && t.Waiting == f.Waiting && t.OtherFloors == f.OtherFloors && t.Length == f.Length && t.HeldBy == f.HeldBy && t.LeftOut == f.LeftOut && t.Thin == f.Thin, "contract 7.9: they are those the order brings when it is given (asked: men " + t.Men + ", places " + t.Places + ", can shoot " + t.CanShoot + ", waiting " + t.Waiting + ", length " + t.Length + ", thin " + t.Thin + "; given: " + Row(k) + ")");
                    string off = t.Stands == null ? "none" : t.Stands.Count < f.Men ? "only " + t.Stands.Count : t.Stands.Zip(H1(k).Plan.Places, (a, b) => Apart(a, new[] { b.X, b.Y })).Max() > 0.6 ? "others than the men get" : null;
                    _check(off == null, "contract 7.9: and the places for the flags are those the men get (" + (off ?? t.Stands.Count + " places") + ")");
                }
                InTheOpen();
                BattleLineTold no = Ask(I, "'along': ['nowhere']");
                _check(no?.Why != null && no.Why.Contains("nowhere") && no.Places == null && no.CanShoot == null && no.Length == null, "contract, the question for a line: along a place that doesn't exist: it is said why, and there are no numbers (" + no?.Why + ")");
                foreach (bool castle in new[] { false, true })
                {
                    if (castle) AtTheCastle(true); else InTheOpen();
                    no = Ask(I, (castle ? "'along': ['left wall']" : Forty) + ", 'face': 'east tower'");
                    _check(no?.Why != null && no.Why.Contains("east tower") && no.Places == null, "battle-shaped.face-known: a line is only asked about " + (castle ? "at a castle" : "in the field") + ", to look at a name nobody knows: it can't be told, and the reason names it (" + (no == null ? "nothing came" : no.Why ?? no.Places + " places") + ")");
                }
                // while I place my men as the attacker theirs are hidden from me: no question may give away that they are there
                InTheOpen(null, false);
                BattleLineTold plain = Ask(I, Forty), hidden = Ask(I, Forty + ", 'face': 'their infantry'");
                _check(plain != null && plain.Why == null && plain.Places >= 26, "contract, the question for a line: it can be asked before the fight, too (" + (plain == null ? "nothing came" : plain.Why ?? plain.Places + " places") + ")");
                _check(hidden?.Why != null && hidden.Why.Contains("their infantry") && hidden.Places == null, "battle-shaped.face-known: before the fight I can't see their infantry: a line that shall look at it is refused by that name (" + (hidden == null ? "nothing came" : hidden.Why ?? hidden.Places + " places") + ")");
                _hole = null; Sights.Clear(); ShapedDoors.Clear();
                _least = 0;
                try { Theirs(); } finally { _least = null; }
                PartForLines();
                MenArePlaced();
                var theirHands = (BattleHands)typeof(BattleAgent).GetFields(All).First(x => x.FieldType == typeof(BattleHands)).GetValue(_agent);
                BattleLineTold Asks(string face)
                {
                    BattleOrder o = BattleAnswers.Read(("{'orders': [{'formation': 'infantry', 'do': 'shape', " + Forty + face + "}]}").Replace('\'', '"')).Orders.Single();
                    BattleLineTold t = null;
                    for (int i = 0; i < 60 && t == null && theirHands != null; i++) { Beats(1); t = theirHands.AskLine(o); }
                    return t;
                }
                Beats(10);                                       // the part for lines has to have seen a few pictures of this battle
                plain = Asks("");
                _check(plain?.Why == null && plain?.Places >= 26, "contract, the question for a line, the control: the enemy's agent can ask before the fight, too (" + (theirHands == null ? "it has no hands yet" : plain == null ? "nothing came" : plain.Why ?? plain.Places + " places") + ")");
                _check(plain != null && plain.HeldBy == null, "contract 7.5: and how much of the line mine hold isn't told before the fight (" + (plain == null ? "nothing came" : plain.HeldBy?.ToString() ?? "not told") + ")");
                // the enemy's agent has the name of my infantry, but not its place: there is nothing to reckon with, so a question is refused by that name, here as through the files (LineAskedUnit)
                hidden = Asks(", 'face': 'their infantry'");
                _check(hidden?.Why != null && hidden.Why.Contains("their infantry") && hidden.Places == null, "battle-shaped.face-known: before the fight the enemy's agent knows of my infantry, not where it stands: a question about a line that shall look at it is refused by that name (" + (hidden == null ? "nothing came" : hidden.Why ?? hidden.Places + " places") + ")");
                foreach (bool storming in new[] { true, false })
                {
                    AtTheCastle(storming, false);
                    hidden = Ask(I, "'along': ['left wall'], 'face': 'their infantry'");
                    if (storming) _check(hidden?.Why != null && hidden.Why.Contains("their infantry") && hidden.Places == null, "battle-shaped.face-known: before the storm I can't see their infantry either: refused by that name (" + (hidden == null ? "nothing came" : hidden.Why ?? hidden.Places + " places") + ")");
                    else _check(hidden != null && hidden.Why == null && hidden.Places > 0, "battle-lieutenant.hidden-enemy: I hold the castle and place my men: theirs aren't hidden from me then, so a line may look at their infantry (" + (hidden == null ? "nothing came" : hidden.Why ?? hidden.Places + " places") + ")");
                }
            }

            // ---------- given again, and scattered men ----------

            private void GivenAgain()
            {
                foreach (string rest in new[] { "'do': 'shape', " + Forty, "'do': 'go', 'at': [10, 0]", "'do': 'charge', 'target': 'their infantry'", "'do': 'go', 'at': [10, 0], 'shape': 'scattered'", "'do': 'stop'" })
                {
                    InTheOpen();
                    GiveAll("", Order(I, rest));
                    Frames(20);
                    Calls.Clear();
                    GiveAll("", Order(I, rest));
                    _check(On(I).Count == 0 && _said.Contains("as before"), "battle-orders.same-again: " + Q0(rest) + " word for word again: nothing is given anew, and the answer is \"as before\" (" + All0(On(I)) + "; " + _said + ")");
                }
            }

            /// <summary>Scatter with something to face beside it goes through whole. Which shooting place each man gets can't be seen here: the bench's castle has no map to read them from.</summary>
            private void ScatterAndFace()
            {
                foreach (var (face, what) in new[] { ("'enemy'", "the enemy"), ("[0, -1]", "a direction") })
                    foreach (bool castle in new[] { true, false })
                    {
                        if (castle) AtTheCastle(false); else InTheOpen();
                        GiveAll("", Order(R, "'do': 'go', 'at': " + (castle ? "'left wall'" : "[10, 60]") + ", 'shape': 'scattered', 'face': " + face));
                        _check(Does(F(R)) == "Move" && F(R).ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.Scatter && On(R).Any(c => c.Contains("SetFacingOrder")) && _said.Contains(": given") && Trouble() == "",
                               "battle-shaped.face-enemy: archers are scattered " + (castle ? "on the left wall" : "in the open field") + " and told to face " + what + " in one order: they march there, scatter, and are told where to look (" + Does(F(R)) + ", " + F(R).ArrangementOrder.OrderEnum + "; " + All0(On(R).Where(c => c.Contains("Facing"))) + "; " + _said + Trouble() + ")");
                    }
            }

            /// <summary>Two spots it has asked for, 30 m apart: their names lead the line like points.</summary>
            private void AlongSpots()
            {
                InTheOpen();
                double[] a = _lieutenant.Frame.ToMap(new[] { 40.0, -15 }), b = _lieutenant.Frame.ToMap(new[] { 40.0, 15 });
                var at = new Dictionary<string, double[]> { ["spot 1"] = a, ["spot 2"] = b };
                foreach (var s in at) _lieutenant.Ground.Spots.Add(new BattleThing { Name = s.Key, Kind = "place", X = s.Value[0], Y = s.Value[1], Z = 5, Width = 12 });
                HandsNow().Spots = n => n != null && at.TryGetValue(n.Trim().ToLowerInvariant(), out double[] p) ? new BattleStand { At = new TaleWorlds.Engine.WorldPosition(_m.Scene, new UIntPtr(7), new Vec3((float)p[0], (float)p[1], 5), true), Dir = _lieutenant.Frame.TurnToMap(new[] { 1.0, 0 }) is double[] d ? new Vec2((float)d[0], (float)d[1]) : Vec2.Forward, Width = 12 } : null;
                ShapedHeld h = Lay(I, "'along': ['spot 1', 'spot 2'], 'face': 'ahead'");
                string off = h == null ? "no line" : Different(h.Plan.Places, Drawn(h, _lieutenant.Frame, new[] { new[] { 40.0, -15 }, new[] { 40.0, 15 } }, new[] { 1.0, 0 }).Places);
                _check(off == null, "battle-shaped.as-points: between two spots 30 m apart: the places my drawing from one to the other gives (" + (off ?? h.Plan.Places.Count + " places, the same") + "; " + _said + Trouble() + ")");
            }

            /// <summary>Something in our part for lines fails: it ends for this battle, and my lieutenant goes on.</summary>
            private void WhenOursFails()
            {
                InTheOpen();
                GiveAll("", Order(I, "'do': 'shape', " + Forty), Order(R, "'do': 'go', 'at': [10, 60]"));
                bool stood = H1(I) != null;
                int told = Screen.Count;
                _shaped.Fail("a check", new InvalidOperationException("made up"));
                Frames(20);
                _check(stood && ShapedDoors.All.Count == 0 && Own(I)?.Places == null, "battle-shaped.fails: an error in our part while the infantry stands along a line: no line is left, and the game's own places count again (" + (stood ? "" : "it never stood; ") + ShapedDoors.All.Count + " lines left; " + Row(I) + ")");
                _check(Screen.Count == told + 1, "battle-shaped.fails: one line on my screen says so (" + All0(Screen.Skip(told)) + ")");
                _check(_lieutenant.Given.Contains(N(R)) && Does(F(R)) == "Move", "battle-shaped.fails: it ends nothing else: the archers' march stands, and they are still the lieutenant's (" + Does(F(R)) + "; " + Has() + ")");
                GiveAll("", Order(C, "'do': 'shape', " + Forty), Order(H, "'do': 'charge'"));
                _check(H1(C) == null && _said.Contains("not given") && Does(F(H)).StartsWith("Charge"), "battle-shaped.fails: a line that is ordered later isn't given, it is said, and the other order of that answer is (" + (H1(C) == null ? "no line" : "a line") + ", " + Does(F(H)) + "; " + _said + ")");
            }

            /// <summary>An order for a line runs into an error of ours: that ends the lines for this battle and nothing else, for my lieutenant and for the enemy's agent.</summary>
            private void AnOrderMeetsAnError()
            {
                const string id = "battle-shaped.fails-alone";
                try
                {
                    InTheOpen();
                    GiveAll("", Order(C, "'do': 'shape', 'along': [[20, 50], [40, 80]]"), Order(R, "'do': 'go', 'at': [10, 60]"));
                    bool stood = H1(C) != null;
                    int told = Screen.Count;
                    _breaks = true;
                    GiveAll("", Order(I, "'do': 'shape', " + Forty), Order(H, "'do': 'charge'"));
                    _breaks = false;
                    string first = _said;
                    Frames(30);
                    _check(first.Contains("not given") && H1(I) == null, id + ": my lieutenant's line meets an error of ours: that order counts as not given, and it is said (" + first + ")");
                    _check(!AllOver1(first) && _lieutenant.Given.Contains(N(R)) && Does(F(R)) == "Move" && _lieutenant.Given.Contains(N(H)) && Does(F(H)).StartsWith("Charge"), id + ": nothing else ends: the archers' march of the answer before stands, and the charge of the same answer is given (" + N(R) + " " + Does(F(R)) + ", " + N(H) + " " + Does(F(H)) + "; " + Has() + "; " + first + ")");
                    _check(stood && ShapedDoors.All.Count == 0, id + ": the lines are over for this battle, also one that stood already (" + (stood ? "" : "it never stood; ") + ShapedDoors.All.Count + " left)");
                    _check(Screen.Count == told + 1, "battle-shaped.fails: one line on my screen says so (" + All0(Screen.Skip(told)) + ")");
                    GiveAll("", Order(I, "'do': 'shape', " + Forty), Order(C, "'do': 'charge'"));
                    _check(H1(I) == null && _said.Contains("not given") && Does(F(C)).StartsWith("Charge"), id + ": and later in this battle no line is given, though nothing breaks any more, while other orders are (" + (H1(I) == null ? "no line" : "a line") + ", " + N(C) + " " + Does(F(C)) + "; " + _said + ")");

                    JObject w = TheirOrders(() => _breaks = true, "{'formation': 'infantry', 'do': 'shape', " + Forty + ", 'why': 'x'}", "{'formation': 'archers', 'do': 'go', 'at': [30, 0], 'why': 'x'}");
                    _breaks = false;
                    string last = Texts(w?["last"]);
                    _check(last.Contains("not given") && ShapedDoors.All.Count == 0, id + ": the enemy's agent's line meets one: not given, and it is told so (" + last + ")");
                    Formation arc = _theirs.GetFormation(R);
                    _check(Does(arc) == "Move" && !arc.IsAIControlled, id + ": and it still leads its army: the march of the same answer is given (" + Does(arc) + (arc.IsAIControlled ? ", the game leads" : "") + "; " + last + "; screen " + All0(Screen) + ")");
                }
                finally { _breaks = false; }
            }
            private bool AllOver1(string said) => Broken.Take(2).Any(said.Contains);

            // ---------- these checks themselves ----------

            private void WhatTheseChecksNotice()
            {
                List<double[]> Block(double from, double to) { var l = new List<double[]>(); for (double y = from; y <= to; y += 2) l.Add(new[] { 40.0, y }); return l; }
                List<double[]> a = Block(-40, -2), b = Block(0, 20), c = Block(22, 40);
                _check(NotSideBySide(new[] { a, b, c }, 1.3) == null && NotSideBySide(new[] { c, b, a }, 1.3) == null, "these checks: three side by side pass, from either end");
                _check(NotSideBySide(new[] { b, a, c }, 1.3) != null, "these checks: the second of the orders at the end is noticed (" + NotSideBySide(new[] { b, a, c }, 1.3) + ")");
                _check(NotSideBySide(new[] { a, Block(-3, 20) }, 1.3) != null && TooClose(new[] { a, Block(-3, 20) }, 1.3) != null, "these checks: two formations on the same places are noticed (" + TooClose(new[] { a, Block(-3, 20) }, 1.3) + ")");
                _check(NotSideBySide(new[] { a, new List<double[]>() }, 1.3) != null, "these checks: one without a place is noticed");
                ShapedPlace P(double x, double y, double fx = 1, int row = 0) => new ShapedPlace { X = x, Y = y, Fx = fx, Row = row };
                var right = new[] { P(0, 0), P(0, 2), P(0, 4) };
                foreach (var (what, wrong) in new[] { ("one place fewer", new[] { P(0, 0), P(0, 2) }), ("a place one metre off", new[] { P(0, 0), P(1, 2), P(0, 4) }), ("one who looks the other way", new[] { P(0, 0), P(0, 2, -1), P(0, 4) }), ("one in the second row", new[] { P(0, 0), P(0, 2, 1, 1), P(0, 4) }) })
                    _check(Different(wrong, right) != null && Different(right, right) == null, "these checks: " + what + " is noticed (" + Different(wrong, right) + ")");
                // whoever has no place: five in front along x = 0, who look towards greater x, and three behind them
                ShapedPlace[] ranks = Enumerable.Range(0, 5).Select(i => P(0, 2 * i)).Concat(Enumerable.Range(1, 3).Select(i => P(-1.5, 2 * i, 1, 1))).ToArray();
                double[] point = { 0, 5 }, joined = { -30, 4 };
                foreach (var (what, sent, front, back, backNoGround) in new[] { ("to the order's point", new[] { 0.0, 5 }, true, true, true), ("onto a place of the front", new[] { 0.3, 2.2 }, true, true, true), ("into the last rank", new[] { -1.5, 3.0 }, false, true, true), ("before the front", new[] { 4.0, 3 }, false, true, true), ("two metres behind the last rank", new[] { -3.5, 4.0 }, false, false, true), ("nowhere, he stays where he joined", new[] { -30.0, 4.5 }, false, true, false) })
                    _check(IntoTheFront(sent, point, ranks) != null == front && NotBehind(sent, joined, ranks, GroundFor.Behind) != null == back && NotBehind(sent, joined, ranks, GroundFor.Nobody) != null == backNoGround, "these checks: a man without a place is sent " + what + ": " + (front || back ? "that is noticed" : "that is right") + " (" + (IntoTheFront(sent, point, ranks) ?? "not into the front") + "; " + (NotBehind(sent, joined, ranks, GroundFor.Behind) ?? "behind the last rank") + "; without any ground: " + (NotBehind(sent, joined, ranks, GroundFor.Nobody) ?? "right") + ")");
                _check(NotBehind(joined, joined, ranks, GroundFor.Wall) == null && NotLookedAfterYet(GroundFor.Behind, 5, joined, joined) && !NotLookedAfterYet(GroundFor.Behind, 6, joined, joined) && !NotLookedAfterYet(GroundFor.Behind, 0, new[] { 0.0, 5 }, joined), "these checks: a newcomer may stand still for half a second, not longer, and not a moment may he be sent elsewhere than behind the line");
                _check(Sharing(new[] { (new[] { 5.0, 5 }, joined), (new[] { 5.2, 5 }, joined) }) != null && Sharing(new[] { (new[] { 5.0, 5 }, joined), (new[] { 5.6, 5 }, joined) }) == null && Sharing(new[] { (joined, joined), (new[] { -30.0, 4.1 }, new[] { -30.0, 4.1 }) }) == null, "these checks: two sent to one spot are noticed, two who both stay where they stand aren't");
                // one side for the whole line: the corner, men on both legs
                var (_, corner, view) = Sided[0];
                var good = new List<double[]> { new[] { 40.0, -30, 1, 0 }, new[] { 40.0, -10, 1, 0 }, new[] { 50.0, 0, 0, -1 }, new[] { 65.0, 0, 0, -1 } };
                List<double[]> own = good.Select(m => m[1] == 0 ? new[] { m[0], m[1], 0, 1 } : m).ToList(), all = good.Select(m => new[] { m[0], m[1], -m[2], -m[3] }).ToList();
                _check(Lean(corner, view) > 0.35 && Lean(Stretch(corner, 0.75, 1), view) < -0.2, "these checks: the corner leans one way as a whole and the other way at its end (" + Lean(corner, view).ToString("0.00", CultureInfo.InvariantCulture) + " and " + Lean(Stretch(corner, 0.75, 1), view).ToString("0.00", CultureInfo.InvariantCulture) + ")");
                _check(WrongSide(good, corner, 1) == null && WrongSide(own, corner, 1) != null && WrongSide(all, corner, 1) != null, "these checks: men on the second leg who chose for themselves are noticed, and so are all on the wrong side (" + WrongSide(own, corner, 1) + "; " + WrongSide(all, corner, 1) + ")");
                _check(OtherThanAlone(good, good, corner) == null && OtherThanAlone(own, good, corner) != null, "these checks: men who look otherwise than when one formation has the line are noticed (" + OtherThanAlone(own, good, corner) + ")");
            }
        }
    }
}
