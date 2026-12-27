using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.Common;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stj = System.Text.Json.Nodes;

namespace BattleTests
{
    /// <summary>
    /// The battle room's half of the question for a line (contract battle-lines, section 4; battle-lieutenant.line-asked and what it uses): the tool check_line, by which an agent asks how many men would fit along a line
    /// without moving anybody. How it is offered, what goes to the game, what is refused and what a question costs, how the answer is put into words, and what happens when none comes. Written from the entries and the
    /// contracts alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract". The game's side is played by hand.
    /// </summary>
    internal static class LineChecks
    {
        private static string _root;
        private static int _folders;
        private static FieldMap _flat;

        internal static void Run(string root)
        {
            _root = root;
            FirstBattleChecks.In(root);
            CultureInfo was = CultureInfo.CurrentCulture;
            double wait = BattleTools.WaitSeconds;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");   // where a comma stands in a number, and no full stop
                Group("contract, the question: both agents have the tool", Offered);
                Group("contract, the question: what both are taught", Taught);
                Group("contract, the question: what goes to the game", GoesOut);
                Group("contract, the question: one file for each", FilesApart);
                Group("contract, the question: what can't be asked", CantBeAsked);
                Group("contract, the question: how often", HowOften);
                Group("contract, the question: spots_most", SetOtherwise);
                Group("contract, the question: before the fight", BeforeTheFight);
                Group("battle-shaped.told-numbers: in words", InWords);
                Group("battle-shaped.told-numbers: each number by itself", EachNumber);
                Group("battle-shaped.told-numbers: odd ones", OddNumbers);
                Group("battle-shaped.told-numbers: made by chance", ByChance);
                Group("contract, the question: the line's name", ItsName);
                Group("contract, the question: why it can't be told", Why);
                Group("contract, the question: nothing comes", NothingComes);
                Group("contract, the question: it comes late", ComesLate);
                Group("battle-spots.own-trouble: a broken answer", Broken);
                Group("contract, the question: the finished program", TheProgram);
                Program.Part("contract: these checks notice a fault", Noticed);
            }
            finally
            {
                BattleTools.WaitSeconds = wait;
                CultureInfo.CurrentCulture = was;
            }
        }

        // ---------------------------------------------------------------- that these checks notice a fault

        /// <summary>A fault put on purpose between the tools and the checks; null: none, everything as the tools have it.</summary>
        private static string _fault;
        /// <summary>What each check of a group found, in their order: without a fault, and now.</summary>
        private static readonly Dictionary<string, List<bool>> _found = new Dictionary<string, List<bool>>();
        private static List<bool> _now;

        private static void Group(string what, Action checks)
        {
            _found[checks.Method.Name] = _now = new List<bool>();
            try { Program.Part(what, checks); } finally { _now = null; }
        }

        private const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        /// <summary>How long the room waits for the game: for spots and lines it has a time of its own beside the common one. Field or property, wherever in the room it stands.</summary>
        private static readonly (Func<double> get, Action<double> set)[] Times = new[] { "WaitSeconds", "SpotSeconds" }.SelectMany(n => typeof(BattleTools).Assembly.GetTypes().SelectMany(t => t.GetMember(n, Any))).Select(m =>
            m is System.Reflection.FieldInfo f && !f.IsLiteral && !f.IsInitOnly ? (() => Convert.ToDouble(f.GetValue(null)), v => f.SetValue(null, Convert.ChangeType(v, f.FieldType, CultureInfo.InvariantCulture)))
            : m is System.Reflection.PropertyInfo p && p.CanRead && p.CanWrite ? (() => Convert.ToDouble(p.GetValue(null)), v => p.SetValue(null, Convert.ChangeType(v, p.PropertyType, CultureInfo.InvariantCulture)))
            : ((Func<double>)null, (Action<double>)null)).Where(x => x.Item1 != null).ToArray();
        private static readonly double[] AsTheyAre = Times.Select(x => x.get()).ToArray();
        /// <summary>Sets both. Without seconds: as they are, times so much.</summary>
        private static void Waits(double? seconds, double times = 1) { for (int i = 0; i < Times.Length; i++) Times[i].set(seconds ?? AsTheyAre[i] * times); }

        /// <summary>Each group once more with a fault in its way: at least one check that passes without it has to fail. The finished program isn't tried so.</summary>
        private static void Noticed()
        {
            foreach ((string fault, string what, Action[] groups) in new (string, string, Action[])[]
            {
                ("not offered", "check_line isn't among the tools", new Action[] { Offered }), ("not taught", "nothing of it stands in what they are taught", new Action[] { Taught }), ("another order", "the question goes out as another order, its places turned round", new Action[] { GoesOut }),
                ("one id", "all questions have the same id", new Action[] { FilesApart }), ("no reason", "what can't be asked is answered with numbers", new Action[] { CantBeAsked }), ("costs", "a question that can't be asked costs one", new Action[] { HowOften }),
                ("free", "a question costs nothing", new Action[] { HowOften, SetOtherwise }), ("not before", "before the fight nothing can be asked", new Action[] { BeforeTheFight }), ("one more", "every number is one too large", new Action[] { InWords, EachNumber, OddNumbers, ByChance }),
                ("swapped", "who can shoot and who waits are mixed up", new Action[] { InWords }), ("no ground", "for how many there is no ground isn't told", new Action[] { InWords, EachNumber }), ("null", "what isn't known is told as null", new Action[] { EachNumber, ByChance }), ("a picture", "a picture comes with each answer", new Action[] { GoesOut, InWords }),
                ("wrong side", "the enemy's agent is told a name, my lieutenant isn't", new Action[] { ItsName }), ("why", "why it can't be told is left out", new Action[] { Why }), ("half", "the room waits three seconds instead of six", new Action[] { NothingComes }),
                ("the last one's", "an answer that comes too late is taken for the next", new Action[] { ComesLate }), ("throws", "a broken answer throws", new Action[] { Broken })
            })
                foreach (Action group in groups)
                {
                    string threw = null;
                    _now = new List<bool>();
                    _fault = fault;
                    if (fault == "half") Waits(null, 0.5);
                    List<bool> now = _now, was = _found[group.Method.Name];
                    try { group(); } catch (Exception e) { threw = e.GetType().Name; } finally { _fault = null; _now = null; Waits(null); }
                    int noticed = now.Where((ok, i) => i < was.Count && was[i] && !ok).Count();
                    Program.Check(noticed > 0, "contract: these checks notice a fault: " + what + ": " + noticed + " of the " + was.Count + " checks in " + group.Method.Name + " fail that pass without it" + (threw == null ? "" : " (it threw " + threw + ")"));
                }
        }

        /// <summary>What a tool said, with the fault in it.</summary>
        private static string Twisted(string text, bool mine, bool fight)
        {
            bool refused = text.StartsWith("That can't be asked") || text.StartsWith("That line can't be told");
            switch (_fault)
            {
                case "no reason": return refused ? "82 of its 108 men would have a place." : text;
                case "not before": return fight ? text : "Not before the fight.";
                case "one more": return Regex.Replace(text, @"(?<!archers |line |\[|, )\b\d+\b", m => (int.Parse(m.Value) + 1).ToString());
                case "swapped": return text.Replace("64", "#").Replace("21", "64").Replace("#", "21");
                case "no ground": return Regex.Replace(text, @"\b5\b", "some");
                case "null": return text + " They wait at null.";
                case "wrong side": return mine ? Regex.Replace(text, @"line \d+", "it") : text + " It is line 1.";
                case "why": return refused ? "That line can't be told." : text;
                case "the last one's": return text.Replace("82", "77");
                default: return text;
            }
        }

        private static string Taught(Role role)
        {
            string text = role.Instructions("English") ?? "";
            return _fault == "not taught" ? string.Join("\n", text.Split('\n').Where(l => !l.Contains("check_line"))) : text;
        }

        private const string Good = "{\"formation\": \"archers 3\", \"along\": [\"left wall\"]}", Spot = "{\"at\": [30, -15], \"see\": [90, 0], \"men\": 40}";
        private static readonly string[] Fields = { "formation", "along", "shape", "width", "face", "edge" };

        // ---------------------------------------------------------------- how it is offered

        private static void Offered()
        {
            foreach ((string whose, Role role) in new[] { ("the enemy's agent", Role.Enemy), ("my lieutenant", Role.For("lieutenant")) })
                using (var d = new Desk(role: role))
                {
                    Check(d.Offers.Contains("check_line") && d.Offers.Distinct().Count() == 5, "contract, the question: " + whose + " has check_line, the fifth of its tools (" + string.Join(", ", d.Offers) + ")");
                    JObject tool = (d.Send("{\"jsonrpc\": \"2.0\", \"id\": 1, \"method\": \"tools/list\"}")["result"]?["tools"] as JArray)?.OfType<JObject>().FirstOrDefault(t => (string)t["name"] == "check_line");
                    var known = tool?["inputSchema"]?["properties"] as JObject;
                    string[] missing = known == null ? new[] { "the tool itself" } : Fields.Where(f => known[f] == null).ToArray();
                    Check(missing.Length == 0, "contract, the question: " + whose + ": it names every field it takes (missing: " + Words(missing) + ")");
                    string[] needed = (tool?["inputSchema"]?["required"] as JArray ?? new JArray()).Select(f => (string)f).OrderBy(f => f, StringComparer.Ordinal).ToArray();
                    Check(needed.SequenceEqual(new[] { "along", "formation" }), "contract, the question: " + whose + ": the formation and the line are needed, nothing else is (needed: " + Words(needed) + ")");
                    string says = (string)tool?["description"] ?? "";
                    Check(StandsStill(says), "battle-lieutenant.line-asked: " + whose + ": the tool says of itself that nobody moves (" + says + ")");
                }
        }

        /// <summary>That nobody is ordered or moved, however it is said.</summary>
        private static bool StandsStill(string text) => Regex.IsMatch(text, @"\b(nobody|no one|nothing|no man|none|not|without|never|no order)\b[^.;]{0,60}\b(mov|order|march|stir|given|go)|\b(no order|only asks?|just asks?)\b", RegexOptions.IgnoreCase);

        private static void Taught()
        {
            foreach ((string whose, Role role) in new[] { ("the enemy's agent", Role.Enemy), ("my lieutenant", Role.For("lieutenant")) })
            {
                string text = Taught(role);
                string[] about = FirstBattleChecks.Sentences(text).Where(s => s.Contains("check_line")).ToArray();
                Check(about.Length > 0, "contract, the question: " + whose + " is taught that it can ask with check_line (" + Words(about) + ")");
            }
            string[] mark = FirstBattleChecks.Sentences(Taught(Role.For("lieutenant"))).Where(s => Regex.IsMatch(s, @"[""`]mark[""`]") || s.Contains("check_line")).ToArray();
            Check(mark.Any(s => Regex.IsMatch(s, @"\blines?\b", RegexOptions.IgnoreCase) && Regex.IsMatch(s, @"\bmark", RegexOptions.IgnoreCase)), "battle-lieutenant.line-named: my lieutenant is taught that a line it asked about can be marked for me (" + Words(mark) + ")");
        }

        // ---------------------------------------------------------------- what goes to the game

        private static void GoesOut()
        {
            using (var d = new Desk())
            {
                JObject Sent(string json) { d.Forget(); d.NextAnswer(); d.Text = d.Ask("check_line", json); return d.Lines().Count == 1 ? d.Lines()[0] : null; }
                JObject Order(string json) => Sent(json)?["order"] as JObject;

                JObject q = Sent("{\"formation\": \"archers 3\", \"along\": [\"left wall\"], \"shape\": \"line\"}");
                Check(q != null && (string)q["what"] == "line", "contract, the question: it goes to the game as a look for a line, once (" + d.All() + "; " + Short(d.Text) + ")");
                Check(q != null && Same(q["order"], "{\"formation\": \"archers 3\", \"do\": \"shape\", \"along\": [\"left wall\"], \"shape\": \"line\"}"), "contract, the question: with the order as the contract writes it, and nothing else in it (" + J(q?["order"]) + ")");
                Check(q != null && Regex.IsMatch((string)q["id"] ?? "", @"^\w+$") && q["_file"].ToString() == "look-" + q["id"] + ".json", "contract, the question: its file is named by its own id (" + q?["_file"] + ", " + q?["id"] + ")");

                JObject o = Order("{\"formation\": \"archers 3\", \"along\": [\"left wall\"]}");
                Check(o != null && (string)o["do"] == "shape" && (Nothing(o["shape"]) || (string)o["shape"] == "shield wall") && Fields.Skip(3).All(f => Nothing(o[f])), "contract, the question: without a shape it is that of the order: the one they have now, a shield wall; and nothing is made up for the other fields (" + J(o) + ")");
                o = Order("{\"formation\": \"archers 3\", \"along\": \"left wall\"}");
                Check(o != null && (J(o["along"]) == "\"left wall\"" || Same(o["along"], "[\"left wall\"]")), "battle-shaped.one-name: one place alone may stand without a list (" + J(o) + ")");
                o = Order("{\"formation\": \"archers 3\", \"along\": [\"left wall\", \"gate\", \"tower\"], \"shape\": \"shield wall\", \"width\": 30, \"edge\": \"inner\"}");
                Check(o != null && Same(o["along"], "[\"left wall\", \"gate\", \"tower\"]") && (string)o["shape"] == "shield wall" && Js.Num(o["width"]) == 30 && (string)o["edge"] == "inner", "contract, the question: the places in their order, the shape, the width and the edge as asked (" + J(o) + ")");
                o = Order("{\"formation\": \"archers 3\", \"along\": [[12.5, -40], [20, 0], [12.5, 40]], \"face\": [0, 1]}");
                Check(o != null && o["along"] is JArray p && p.Count == 3 && Pair(p[0], 12.5, -40) && Pair(p[1], 20, 0) && Pair(p[2], 12.5, 40) && Pair(o["face"], 0, 1), "contract, the question: metres and a direction go out as the agent wrote them, ahead and beside, as in an order (" + J(o) + ")");
                foreach (string face in new[] { "enemy", "yard" })
                {
                    o = Order("{\"formation\": \"archers 3\", \"along\": [[10, -40], [10, 40]], \"face\": \"" + face + "\"}");
                    Check(o != null && (string)o["face"] == face, "battle-shaped.agent-faces: they may look at \"" + face + "\" (" + J(o) + ")");
                }
                o = Order("{\"formation\": \" Archers 3 \", \"along\": [\"Left Wall\"]}");
                Check(o != null && string.Equals(((string)o["formation"])?.Trim(), "archers 3", StringComparison.OrdinalIgnoreCase), "contract, the question: names are taken whatever their capitals and spaces at the ends (" + J(o) + "; " + Short(d.Text) + ")");
                o = Order("{\"formation\": \"archers 3\", \"along\": [\"left wall\"], \"do\": \"charge\"}");
                Check(d.Lines().Count == 0 && d.Text.Trim().Length > 0 || o != null && (string)o["do"] == "shape", "battle-lieutenant.line-asked: whatever else stands in the question, it asks about a line and never about another order (" + J(o) + "; " + Short(d.Text) + ")");
                string twelve = "{\"formation\": \"archers 3\", \"along\": [" + string.Join(", ", Enumerable.Range(0, 12).Select(i => "[" + i * 5 + ", " + (i % 3 * 6) + "]")) + "]}";
                o = Order(twelve);
                Check(o?["along"] is JArray t && t.Count == 12, "contract, along: twelve places are allowed (" + J(o) + "; " + Short(d.Text) + ")");

                // a spot found before is a place like any other
                d.NextAnswer();
                string spot = Regex.Match(d.Ask("check_spot", Spot), @"spot \d+").Value;
                o = Order("{\"formation\": \"archers 3\", \"along\": [\"" + spot + "\", \"gate\"]}");
                Check(spot.Length > 0 && o != null && Same(o["along"], "[\"" + spot + "\", \"gate\"]"), "contract, along: a spot by the name it got (" + J(o) + "; " + Short(d.Text) + ")");
                Check(d.Pictures == 0 && d.Error == null, "contract, the question: not one of them brought a picture (" + d.Pictures + "; " + (d.Error ?? "nothing thrown") + ")");
            }
        }

        private static void FilesApart()
        {
            using (var d = new Desk())
            {
                for (int i = 0; i < 3; i++) { d.Ask("check_line", Good); d.Ask("check_line", "{\"formation\": \"infantry\", \"along\": [\"gate\"]}"); d.NextAnswer(); }
                d.NewStart();
                d.Ask("check_line", Good);
                string[] ids = d.Lines().Select(q => (string)q["id"]).ToArray();
                Check(ids.Length == 7 && ids.Distinct().Count() == 7, "contract, the question: seven questions in several answers, the program started anew in between: each has an id of its own, so none is answered with another one's numbers (" + Words(ids) + ")");
            }
            // two kinds of questions in one answer
            using (var d = new Desk())
            {
                string one = d.Ask("check_spot", Spot), two = d.Ask("check_line", Good);
                Check(Regex.IsMatch(one, @"spot \d") && two.Contains("82"), "contract, the question: after a question for a spot, each is answered with its own (" + Short(one) + " / " + Short(two) + ")");
            }
        }

        // ---------------------------------------------------------------- what can't be asked, and what a question costs

        /// <summary>Questions that can't be asked, each with a word one of which must stand in the reason.</summary>
        private static readonly (string what, string json, string word)[] Bad =
        {
            ("nothing in it", "{}", "formation|along|line"), ("no formation", "{\"along\": [\"left wall\"]}", "formation"), ("no line", "{\"formation\": \"archers 3\"}", "along|line|place"), ("a line without places", "{\"formation\": \"archers 3\", \"along\": []}", "along|line|place"),
            ("a formation nobody has", "{\"formation\": \"archers 9\", \"along\": [\"left wall\"]}", "archers 9"), ("a formation of the enemy", "{\"formation\": \"their infantry\", \"along\": [\"left wall\"]}", "their infantry"),
            ("one point, which has no length", "{\"formation\": \"archers 3\", \"along\": [[10, 0]]}", "point|length|line|place"), ("a place nobody knows", "{\"formation\": \"archers 3\", \"along\": [\"the moon\"]}", "moon"),
            ("thirteen places", "{\"formation\": \"archers 3\", \"along\": [" + "[0, 0], [5, 0], [10, 0], [15, 0], [20, 0], [25, 0], [30, 0], [35, 0], [40, 0], [45, 0], [50, 0], [55, 0], [60, 0]" + "]}", "twelve|12|places|13|thirteen"),
            ("a line that is a number", "{\"formation\": \"archers 3\", \"along\": 5}", "along|line|place|read"), ("a line of things that are no places", "{\"formation\": \"archers 3\", \"along\": [{}, null]}", "along|line|place|read"), ("a formation that is a number", "{\"formation\": 7, \"along\": [\"left wall\"]}", "formation|7")
        };

        private static void CantBeAsked()
        {
            foreach ((string what, string json, string word) in Bad)
                using (var d = new Desk())
                {
                    string text = d.Ask("check_line", json);
                    Check(d.Error == null && Regex.IsMatch(text, @"\b(" + word + @")\b", RegexOptions.IgnoreCase) && !text.Contains("82") && d.Pictures == 0, "battle-spots.own-trouble: " + what + ": it is answered with the reason, and with no numbers (" + (d.Error ?? Short(text)) + "; " + (d.Lines().Count == 0 ? "the game wasn't asked" : "the game said why") + ")");
                }
        }

        private static void HowOften()
        {
            using (var d = new Desk())
            {
                foreach ((string _, string json, string _) in Bad) d.Ask("check_line", json);
                int answered = Enumerable.Range(0, 6).Count(i => d.Ask("check_line", Good).Contains("82"));
                Check(answered == 6, "contract, the question: one that can't be asked costs nothing: after " + Bad.Length + " of them six more are answered (" + answered + " of 6)");
                foreach ((string tool, string json) in new[] { ("check_line", Good), ("check_spot", Spot), ("find_spots", "{\"around\": [30, 0], \"see\": [90, 0], \"men\": 40}") })
                {
                    d.Forget();
                    string text = d.Ask(tool, json);
                    Check(d.Asked().Count == 0 && text.Trim().Length > 0 && !text.Contains("82") && !Regex.IsMatch(text, @"spot \d") && d.Error == null, "battle-spots.asks-most: six lines were asked about: a seventh question is refused in words, by any of the three tools (" + tool + ": " + (d.Error ?? Short(text)) + ")");
                }
                d.NextAnswer();
                Check(d.Ask("check_line", Good).Contains("82"), "battle-spots.asks-most: for the next answer it may ask again");
            }
            // a question for spots and one for a line come out of the same six
            foreach (int spots in new[] { 1, 3, 5, 6 })
                using (var d = new Desk())
                {
                    int found = Enumerable.Range(0, spots).Count(i => Regex.IsMatch(d.Ask("check_spot", Spot), @"spot \d")), lines = Enumerable.Range(0, 7).Count(i => d.Ask("check_line", Good).Contains("82"));
                    Check(found == spots && lines == 6 - spots, "contract, the question: it counts as one of the questions for spots: after " + spots + " of them " + (6 - spots) + " lines are answered (" + found + " spots, " + lines + " lines)");
                }
            using (var d = new Desk())
            {
                int lines = Enumerable.Range(0, 4).Count(i => d.Ask("check_line", Good).Contains("82")), found = Enumerable.Range(0, 4).Count(i => Regex.IsMatch(d.Ask("check_spot", Spot), @"spot \d"));
                Check(lines == 4 && found == 2, "contract, the question: and the other way round: after four lines two spots (" + lines + " lines, " + found + " spots)");
            }
            // looks have a number of their own
            using (var d = new Desk())
            {
                int lines = Enumerable.Range(0, 6).Count(i => d.Ask("check_line", Good).Contains("82")), looks = 0;
                for (int i = 0; i < 4; i++) { int had = d.Pictures; d.Ask("show_field", "{}"); if (d.Pictures > had) looks++; }
                Check(lines == 6 && looks == 3, "contract, the question: it uses up none of the three looks (" + lines + " lines, then " + looks + " looks)");
            }
            using (var d = new Desk())
            {
                for (int i = 0; i < 4; i++) d.Ask("show_field", "{}");
                int lines = Enumerable.Range(0, 7).Count(i => d.Ask("check_line", Good).Contains("82"));
                Check(lines == 6, "contract, the question: nor do looks use up questions (" + lines + " of 6)");
            }
        }

        private static void SetOtherwise()
        {
            foreach (int most in new[] { 0, 1, 2, 9 })
                foreach (Role role in new[] { Role.Enemy, Role.For("lieutenant") })
                    using (var d = new Desk(role: role, settings: "spots_most = " + most + "\n"))
                    {
                        int lines = Enumerable.Range(0, most + 2).Count(i => d.Ask("check_line", Good).Contains("82"));
                        Check(lines == most && d.Lines().Count == most && d.Error == null, "battle-spots.asks-most: set to " + most + ", " + most + " lines are answered, " + (role == Role.Enemy ? "to the enemy's agent" : "to my lieutenant") + " (" + lines + ", " + d.Lines().Count + " went to the game)");
                    }
        }

        private static void BeforeTheFight()
        {
            foreach (Role role in new[] { Role.Enemy, Role.For("lieutenant") })
                using (var d = new Desk(fight: false, role: role))
                {
                    string whose = role == Role.Enemy ? "the enemy's agent" : "my lieutenant", first = null;
                    int lines = 0;
                    for (int i = 0; i < 7; i++) { string text = d.Ask("check_line", Good); if (text.Contains("82") && text.Contains("108")) lines++; else first ??= text; }
                    Check(lines == 6, "contract, the question: before the fight " + whose + " can ask too, and it counts there as well: six are answered, a seventh isn't (" + lines + "; " + Short(first) + ")");
                    d.NextAnswer();
                    string open = d.Ask("check_line", "{\"formation\": \"archers 3\", \"along\": [[10, -40], [10, 40]], \"face\": \"enemy\"}");
                    Check(open.Contains("82"), "contract, the question: also a line in the open that looks towards the enemy, for " + whose + " (" + Short(open) + ")");
                }
        }

        // ---------------------------------------------------------------- the answer in words

        /// <summary>The numbers of the contract's example, but none twice, so that each can be told from the others.</summary>
        private static JObject Numbers0() => JObject.Parse("{\"why\": null, \"formation\": \"archers 3\", \"men\": 108, \"places\": 82, \"can_shoot\": 64, \"waiting\": 21, \"wait_at\": \"yard\", \"no_room\": 5, \"other_floors\": 9, \"length\": 61, \"held_by\": 12, \"left_out\": 4, \"thin\": false}");

        /// <summary>What the agent is told when the game says this.</summary>
        private static string Told(JObject numbers, out Desk after, Role role = null)
        {
            using (var d = new Desk(role: role) { Says = q => { var o = (JObject)numbers.DeepClone(); o["id"] = q["id"]; return o.ToString(Formatting.None); } })
            {
                string text = d.Ask("check_line", Good);
                after = d;
                return d.Error ?? text;
            }
        }
        private static string Told(JObject numbers) => Told(numbers, out _);
        private static JObject With(string field, JToken value) { JObject o = Numbers0(); o[field] = value; return o; }

        private static readonly (string field, string what)[] Counts = { ("men", "how many men it has"), ("places", "for how many there is room"), ("can_shoot", "how many can shoot from there"), ("waiting", "how many wait"), ("no_room", "for how many there is no ground at all"), ("other_floors", "how many stand on other floors"), ("length", "how long the line is"), ("held_by", "how much of it the enemy holds"), ("left_out", "how much of it is left out") };

        private static void InWords()
        {
            string text = Told(Numbers0(), out Desk d);
            string[] missing = Counts.Where(c => !Has(text, (double)Numbers0()[c.field])).Select(c => c.field + " " + Numbers0()[c.field]).ToArray();
            Check(missing.Length == 0, "battle-shaped.told-numbers: each number is told (missing: " + Words(missing) + "; " + text + ")");
            Check(text.Contains("archers 3"), "contract, the question: and whose they are (" + Short(text) + ")");
            Check(text.Contains("yard"), "battle-shaped.told-numbers: and where the others wait (" + Short(text) + ")");
            Check(d.Pictures == 0 && d.Error == null, "contract, the question: in words, never with a picture (" + d.Pictures + " pictures)");
            Check(!text.Contains("{") && !text.Contains("can_shoot") && !text.Contains("held_by") && !text.Contains("wait_at") && !text.Contains("no_room"), "contract, the question: in words, not as the file has them (" + Short(text) + ")");
            // what each number is said to be: by the words round it, for the same number in another place would be a lie
            Check(Beside(text, 64, @"shoot|shot"), "battle-shaped.told-numbers: 64 are those who can shoot (" + text + ")");
            Check(Beside(text, 21, @"wait"), "battle-shaped.told-numbers: 21 are those who wait");
            Check(Beside(text, 5, @"ground|room|nowhere"), "battle-shaped.no-room: for 5 there is no ground at all (" + text + ")");
            Check(Beside(text, 9, @"floor"), "battle-shaped.told-numbers: 9 stand on other floors");
            Check(Beside(text, 12, @"enem|hold|held"), "battle-shaped.told-numbers: 12 m are held by the enemy");
            Check(Beside(text, 82, @"place|room|fit"), "battle-shaped.told-numbers: 82 are places");
            Check(Beside(text, 4, @"left out|leaves? out|skip|nobody can stand|can't|cannot|stair|gap|without"), "battle-shaped.told-numbers: 4 m are left out");
        }

        /// <summary>One number at a time: another one in its place is told instead, and left out it is neither told nor made up.</summary>
        private static void EachNumber()
        {
            foreach ((string field, string what) in Counts)
            {
                string text = Told(With(field, 37));
                Check(Has(text, 37) && !Has(text, (double)Numbers0()[field]), "battle-shaped.told-numbers: " + what + ": with 37 instead of " + Numbers0()[field] + " it says 37 (" + text + ")");
                JObject gone = With(field, null);
                gone.Remove(field);
                string[] both = { Told(With(field, null)), Told(gone) };   // not known: null, or not in the file at all
                // how many men it has may still be known from the last message
                Check(both.All(t => (field == "men" || !Has(t, (double)Numbers0()[field])) && Clean(t) == null), "battle-shaped.told-numbers: " + what + ": when it isn't known it is left out (" + Words(both.Select(Clean).Where(x => x != null)) + "; " + both[0] + ")");
                string[] rest = both.SelectMany(t => Counts.Where(c => c.field != field && !Has(t, (double)Numbers0()[c.field])).Select(c => c.field)).Distinct().ToArray();
                Check(rest.Length == 0, "battle-shaped.told-numbers: " + what + ": when it isn't known all the others are still told (missing: " + Words(rest) + "; " + both[1] + ")");
            }
            string nowhere = Told(With("wait_at", null));
            Check(Beside(nowhere, 21, @"wait") && !nowhere.Contains("yard") && Clean(nowhere) == null, "battle-shaped.told-numbers: where they wait isn't known: that they wait is told, and no place (" + nowhere + ")");
            string only = Told(JObject.Parse("{\"formation\": \"archers 3\", \"places\": 82}"));
            Check(Has(only, 82) && Clean(only) == null, "battle-shaped.told-numbers: only the places are known: they are told, and nothing else is made up (" + only + ")");
        }

        /// <summary>What must not stand in a text for people: a word of the program for "not known", or a sentence with a hole in it. Null when it is clean.</summary>
        private static string Clean(string text)
        {
            Match m = Regex.Match(text, @"\bnull\b|\bNaN\b|(?<![\w.\]])-1(?![\d.])|Infinity|\bof of\b|\(\s*\)|""\s*""|  +\S| [,.;:](\s|$)|\bat\s*[.,;]|\{|\}", RegexOptions.IgnoreCase);
            return m.Success ? "\"" + text.Substring(Math.Max(0, m.Index - 15), Math.Min(text.Length - Math.Max(0, m.Index - 15), 40)).Replace("\n", " ") + "\"" : null;
        }

        private static void OddNumbers()
        {
            JObject few = Numbers0();
            few["men"] = 40; few["places"] = 57; few["can_shoot"] = 33; few["waiting"] = 0; few["no_room"] = 0; few["other_floors"] = 0; few["held_by"] = 0; few["left_out"] = 0;
            string text = Told(few);
            Check(Has(text, 57), "battle-lieutenant.line-asked: forty men and room for 57: how many would fit is what was asked, so the 57 are told (" + text + ")");
            Check(Has(text, 40), "battle-shaped.told-numbers: and that they are 40 (" + text + ")");
            Check(!Regex.IsMatch(text, @"enem[^.]{0,30}\bholds?\b[^.]{0,12}[1-9]", RegexOptions.IgnoreCase), "battle-shaped.told-numbers: nobody waits and the enemy holds nothing: nothing else is said (" + text + ")");
            Check(!Regex.IsMatch(text, @"\bground\b|\bnowhere\b", RegexOptions.IgnoreCase), "contract, numbers: there is ground for everybody: nothing is said of it (" + text + ")");
            text = Told(With("can_shoot", 0));
            Check(!Has(text, 64) && Regex.IsMatch(text, @"\b(none|nobody|no one|0|not one|no man)\b[^.;,]{0,40}\b(shoot|shot)", RegexOptions.IgnoreCase), "battle-shaped.told-numbers: nobody can shoot from there: that is told, as it is known (" + text + ")");
            JObject none = Numbers0();
            none["places"] = 0; none["can_shoot"] = 0; none["waiting"] = 108; none["no_room"] = 0; none["other_floors"] = 0;
            text = Told(none);
            Check(!text.Contains("82") && Regex.IsMatch(text, @"\b(nobody|none|no one|no place|no room|0|no man)\b", RegexOptions.IgnoreCase), "battle-shaped.told-numbers: not one place: it is told so (" + text + ")");
            text = Told(With("wait_at", "behind"));
            Check(Beside(text, 21, "wait") && Regex.IsMatch(text, @"wait[^.;]{0,20}\bbehind\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(text, @"\bat (the )?behind\b", RegexOptions.IgnoreCase), "contract, numbers: they wait behind it, which is no place's name (" + text + ")");
            // who has a place: neither those who wait nor those for whom there is no ground
            JObject both = Numbers0();
            both["places"] = 100; both["waiting"] = 10; both["no_room"] = 16;
            text = Told(both);
            Check(Has(text, 82) && Has(text, 100) && !Has(text, 98) && Beside(text, 10, "wait") && Beside(text, 16, "ground|room|nowhere"), "contract, numbers: of 108 men 10 wait and 16 find no ground: 82 have a place, not 98 (" + text + ")");
            both["places"] = 82; both["waiting"] = 0; both["no_room"] = 26;
            text = Told(both);
            Check(Has(text, 82) && Beside(text, 26, "ground|room|nowhere") && !Regex.IsMatch(text, @"\b26 (would |will |can |could )?waits?\b", RegexOptions.IgnoreCase), "contract, numbers: for 26 there is no ground and nobody waits: they aren't told as waiting (" + text + ")");
            foreach (JToken unknownHeld in new JToken[] { null, JValue.CreateNull() })
            {
                JObject placing = Numbers0();
                if (unknownHeld == null) placing.Remove("held_by"); else placing["held_by"] = unknownHeld;
                text = Told(placing);
                string rest = Regex.Replace(text ?? "", @"\bnot known:[^.]*(\.|$)", "", RegexOptions.IgnoreCase);   // told as not known, like every number that is missing; more than that isn't said of him
                Check(rest != (text ?? "") && !Regex.IsMatch(rest, @"\benem", RegexOptions.IgnoreCase) && Has(text, 82) && Clean(text) == null, "contract, numbers: while the men are still being placed what the enemy holds is told as not known, and nothing else is said of him, " + (unknownHeld == null ? "not in the file" : "null") + " (" + text + ")");
            }
            string thin = Told(With("thin", true)), thick = Told(With("thin", false)), unknown = Told(With("thin", null));
            Regex apart = new Regex(@"\bapart\b|\bthin", RegexOptions.IgnoreCase);
            Check(apart.IsMatch(thin) && !apart.IsMatch(thick) && !apart.IsMatch(unknown), "contract, numbers: that they would stand far apart is told, and only when it is so (" + Short(thin) + " / " + Short(thick) + ")");
            text = Told(With("length", 60.7));
            Check((Has(text, 60.7) || Has(text, 61)) && !text.Contains("60,7"), "contract, numbers: 60.7 m, with a full stop or as 61, whatever language the computer has (" + text + ")");
            text = Told(With("length", 60.123456789));
            Check(!Regex.IsMatch(text, @"\d[.,]\d{3,}"), "contract, numbers: no more digits than anybody needs (" + text + ")");
            JObject big = Numbers0();
            big["men"] = 1200; big["places"] = 1100; big["can_shoot"] = 1000; big["waiting"] = 90; big["no_room"] = 10;
            text = Told(big);
            Check(new[] { 1200.0, 1100, 1000, 90, 10 }.All(n => Has(text, n)) && !Regex.IsMatch(text, @"\d\.\d{3}\b"), "contract, numbers: more than a thousand (" + text + ")");
        }

        private static void ByChance()
        {
            Made(new[] { "men", "places", "length" }, "its men, its places and its length always known");
            Made(new string[0], "any of them not known");
        }

        private static void Made(string[] known, string which)
        {
            var r = new Random(4);
            var wrong = new List<string>();
            int asked = 0;
            using (var d = new Desk())
            {
                JObject now = null;
                d.Says = q => { var o = (JObject)now.DeepClone(); o["id"] = q["id"]; return o.ToString(Formatting.None); };
                for (int i = 0; i < 300; i++)
                {
                    // each number out of a range of its own, so that one can't be taken for another
                    int waiting = r.Next(201, 300), men = r.Next(601, 900), ground = r.Next(11, 20);
                    now = new JObject { ["why"] = null, ["formation"] = "archers 3", ["men"] = men, ["places"] = r.Next(401, 600), ["can_shoot"] = r.Next(301, 400), ["waiting"] = waiting, ["no_room"] = ground, ["wait_at"] = r.Next(3) == 0 ? "behind" : r.Next(2) == 0 ? "yard" : "gate", ["other_floors"] = r.Next(101, 200), ["length"] = r.Next(1001, 1200), ["held_by"] = r.Next(21, 60), ["left_out"] = r.Next(61, 100), ["thin"] = r.Next(2) == 0 };
                    foreach (string f in Counts.Select(c => c.field).Concat(new[] { "wait_at", "thin" })) { if (r.Next(4) != 0 || known.Contains(f)) continue; if (r.Next(2) == 0) now[f] = null; else now.Remove(f); }
                    d.NextAnswer();
                    string text = d.Ask("check_line", Good);
                    asked++;
                    if (d.Error != null) { wrong.Add(d.Error); continue; }
                    string[] missing = Counts.Where(c => !Nothing(now[c.field]) && !Has(text, (double)now[c.field])).Select(c => c.field + " " + now[c.field]).ToArray();
                    // a number that nobody gave: in one of the ranges, and none of those given
                    double[] given = Counts.Where(c => !Nothing(now[c.field])).Select(c => (double)now[c.field]).ToArray();
                    // a man has a place when he neither waits nor finds no ground; of the two only what is known can be taken off
                    if (!Nothing(now["men"])) given = given.Append(men - (Nothing(now["waiting"]) ? 0 : waiting) - (Nothing(now["no_room"]) ? 0 : ground)).ToArray();
                    double[] madeUp = Numbers(text).Where(n => n > 10 && !given.Contains(n)).ToArray();
                    string dirty = Clean(text);
                    if (missing.Length > 0 || madeUp.Length > 0 && !(madeUp.Length == 1 && madeUp[0] == 108 && Nothing(now["men"])) || dirty != null || d.Pictures > 0) wrong.Add(J(now) + ": " + text + " (missing " + Words(missing) + ", made up " + Words(madeUp.Select(Num)) + ", " + dirty + ")");
                }
            }
            Check(asked == 300 && wrong.Count == 0, "battle-shaped.told-numbers: three hundred answers made by chance, " + which + ": every number the game gave is told, none it didn't give, and what isn't known is left out (" + wrong.Count + " wrong of " + asked + "; " + (wrong.FirstOrDefault() ?? "none") + ")");
        }

        private static void ItsName()
        {
            JObject named = Numbers0();
            named["name"] = "line 1";
            string mine = Told(named, out _, Role.For("lieutenant")), theirs = Told(Numbers0(), out _, Role.Enemy);
            Check(mine.Contains("line 1"), "battle-lieutenant.line-named: on my side the line has a name, and my lieutenant is told it (" + mine + ")");
            Check(!Regex.IsMatch(theirs, @"\bline \d+\b|\bmark", RegexOptions.IgnoreCase) && Clean(theirs) == null, "contract, the question: on the enemy's side it has none, and nothing is said of one (" + theirs + ")");
            named["name"] = "line 12";
            Check(Told(named, out _, Role.For("lieutenant")).Contains("line 12"), "battle-lieutenant.line-named: it is the name the game gave it");
            JObject empty = With("name", null);
            Check(!Regex.IsMatch(Told(empty, out _, Role.For("lieutenant")), @"\bline \d+\b") && Clean(Told(empty)) == null, "battle-lieutenant.line-named: without a name none is made up (" + Short(Told(empty)) + ")");
        }

        private static void Why()
        {
            const string why = "the wall between the towers has fallen";
            using (var d = new Desk { Says = q => new JObject { ["id"] = q["id"], ["why"] = why, ["formation"] = "archers 3" }.ToString() })
            {
                string text = d.Ask("check_line", Good);
                Check(text.Contains(why) && d.Error == null && d.Pictures == 0, "contract, the question: why it can't be told is told in the game's own words (" + (d.Error ?? text) + ")");
                Check(!Regex.IsMatch(text, @"\bplaces?\b[^.]*\d|\d[^.]*\bplaces?\b") && Clean(text) == null, "contract, the question: and no numbers with it (" + text + ")");
                for (int i = 0; i < 6; i++) d.Ask("check_line", Good);
                d.Says = null;
                int lines = Enumerable.Range(0, 7).Count(i => d.Ask("check_line", Good).Contains("82"));
                Check(lines == 6, "battle-spots.own-trouble: a question that went wrong doesn't count: after seven the game couldn't answer, six are answered (" + lines + " of 6)");
            }
            // the same with a question for a spot, to compare
            using (var d = new Desk { Says = q => new JObject { ["id"] = q["id"], ["why"] = why, ["spots"] = new JArray() }.ToString(), SpotsToo = true })
            {
                for (int i = 0; i < 7; i++) d.Ask("check_spot", Spot);
                d.Says = null;
                int spots = Enumerable.Range(0, 7).Count(i => Regex.IsMatch(d.Ask("check_spot", Spot), @"spot \d"));
                Check(spots == 6, "battle-spots.own-trouble: nor does one for a spot (" + spots + " of 6)");
            }
        }

        // ---------------------------------------------------------------- when nothing comes

        private static void NothingComes()
        {
            // the real six seconds, once
            using (var d = new Desk { Silent = true })
            {
                var sw = Stopwatch.StartNew();
                string text = d.Ask("check_line", Good);
                double s = sw.Elapsed.TotalSeconds;
                Check(s > 5 && s < 8 && text.Trim().Length > 0 && !text.Contains("82") && d.Error == null && d.Pictures == 0, "contract, the question: after six seconds without an answer nobody waits any more, and the agent is told so (" + s.ToString("0.0", CultureInfo.InvariantCulture) + " s; " + (d.Error ?? text) + ")");
                Check(Regex.IsMatch(text, @"answer|repl", RegexOptions.IgnoreCase) && Clean(text) == null, "battle-spots.own-trouble: as what it is: the game didn't answer (" + text + ")");
            }
            try
            {
                foreach (int silent in new[] { 1, 6 })
                    using (var d = new Desk { Silent = true })
                    {
                        Waits(0.15);
                        string[] said = Enumerable.Range(0, silent).Select(i => d.Ask("check_line", Good)).ToArray();
                        Waits(null);
                        d.Silent = false;
                        string first = null;
                        int lines = 0;
                        for (int i = 0; i < 7; i++) { string text = d.Ask("check_line", Good); if (text.Contains("82")) lines++; else first ??= text; }
                        Check(lines == 6 && said.All(t => t.Trim().Length > 0), "battle-spots.own-trouble: a question the game didn't answer doesn't count: after " + silent + " of them six are answered, and no seventh (" + lines + "; " + Short(first) + ")");
                    }
            }
            finally { Waits(null); }
        }

        private static void ComesLate()
        {
            // the castle is being looked through: the answer takes its time, and still comes
            using (var d = new Desk { Delay = 1500 })
            {
                var sw = Stopwatch.StartNew();
                string text = d.Ask("check_line", Good);
                Check(text.Contains("82"), "contract, the question: an answer that takes a second and a half is waited for (" + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s; " + Short(text) + ")");
            }
            // too late: it isn't taken for the answer to the next question
            try
            {
                using (var d = new Desk { Silent = true })
                {
                    Waits(0.2);
                    d.Ask("check_line", Good);
                    JObject first = d.Lines().FirstOrDefault(), late = With("places", 77);
                    Waits(null);
                    if (first == null) { Check(false, "contract, the question: it went to the game"); return; }
                    late["id"] = first["id"];
                    File.WriteAllText(Path.Combine(d.Folder, "look-" + first["id"] + ".out.json"), late.ToString());
                    d.Silent = false;
                    string text = d.Ask("check_line", "{\"formation\": \"infantry\", \"along\": [\"gate\"]}");
                    Check(text.Contains("82") && !text.Contains("77"), "contract, the question: an answer that comes too late isn't taken for that to the next question (" + Short(text) + ")");
                }
            }
            finally { Waits(null); }
        }

        private static void Broken()
        {
            try
            {
                foreach ((string what, string answer) in new[]
                {
                    ("no JSON", "a line, a long one"), ("half of one", "{\"id\": \"a1\", \"men\": 10"), ("nothing in it", "{}"), ("a list", "[]"), ("a number", "5"), ("an empty file", ""), ("nothing but null", "null"),
                    ("numbers that are none", "{\"id\": \"a1\", \"why\": null, \"formation\": 7, \"men\": \"many\", \"places\": [82], \"can_shoot\": {}, \"waiting\": \"x\", \"no_room\": [], \"wait_at\": 5, \"length\": \"long\", \"thin\": \"perhaps\"}"), ("a reason that is none", "{\"id\": \"a1\", \"why\": [], \"men\": null}")
                })
                    using (var d = new Desk { Says = q => answer.Replace("\"a1\"", "\"" + q["id"] + "\"") })
                    {
                        Waits(0.4);
                        string text = d.Ask("check_line", Good);
                        Check(text.Trim().Length > 0 && d.Error == null && d.Pictures == 0 && !Regex.IsMatch(text, @"\bnull\b|\bNaN\b|Exception|Newtonsoft"), "battle-spots.own-trouble: a broken answer from the game (" + what + ") is told, and throws nothing (" + (d.Error ?? Short(text)) + ")");
                        Check(!Regex.IsMatch(text, @"\b(nobody|none|no one|no man|0)\b[^.]{0,40}\bplace", RegexOptions.IgnoreCase), "battle-shaped.told-numbers: and it isn't taken for a line on which nobody has a place (" + what + ": " + Short(text) + ")");
                        Waits(null);
                        d.Says = null;
                        Check(d.Ask("check_line", Good).Contains("82"), "battle-spots.own-trouble: after it (" + what + ") the next question is answered");
                    }
            }
            finally { Waits(null); }
        }

        // ---------------------------------------------------------------- the finished program

        /// <summary>BattleRoom.exe itself, with a stand-in for Claude Code that uses the tools, for either side, before the fight and in it.</summary>
        private static void TheProgram()
        {
            foreach (string whom in new[] { null, "lieutenant" })
            {
                string whose = whom == null ? "the enemy's agent" : "my lieutenant";
                JObject Line(string json) => FirstBattleChecks.Tool("check_line", json);
                JObject[] script = { FirstBattleChecks.Step(1, Line(Good)), FirstBattleChecks.Step(2, new[] { Line("{\"formation\": \"archers 3\"}"), FirstBattleChecks.Tool("check_spot", Spot) }.Concat(Enumerable.Repeat(Line(Good), 7)).ToArray()) };
                using (var r = whom == null ? new FirstBattleChecks.Real(FirstBattleChecks.Elsewhere(), script) : new FirstBattleChecks.Real(FirstBattleChecks.Elsewhere(), whom, script))
                {
                    r.Silent = true;   // it knows no lines; the game is played here
                    string folder = Directory.GetDirectories(whom == null ? Path.Combine(r.Dir, "battle") : Path.Combine(r.Dir, "battle", whom)).Single(p => Regex.IsMatch(Path.GetFileName(p), @"^\d{8}-"));
                    using (var game = new Game(folder, q => Answer(q, whom != null)))
                    {
                        string map = Path.Combine(r.Dir, "map");
                        new SpotChecks.Land().Write(map);
                        r.Ask(1, WakeOf(1, false, whom != null, map));
                        r.Ask(2, WakeOf(2, true, whom != null, map));
                        string[] offered = Js.Rows(r.Calls.FirstOrDefault()?["list"]?["tools"]).Select(t => Js.Str(t["name"])).ToArray();
                        Check(offered.Contains("check_line"), "contract, the question: the finished program offers it to " + whose + " (" + Words(offered) + ")");
                        string args = string.Join(" ", (r.Calls.FirstOrDefault()?["args"] as JArray ?? new JArray()).Select(a => (string)a));
                        Check(!args.Contains("check_spot") || args.Contains("check_line"), "contract, the question: and Claude Code lets " + whose + " use it as it does the other tools (" + Short(Regex.Match(args, @"\S*check_spot\S*").Value) + ")");
                        string before = r.Told(1, "check_line").FirstOrDefault();
                        Check(before != null && before.Contains("82"), "contract, the question: " + whose + " asks before the fight and is answered (" + Short(before) + ")");
                        List<string> fight = r.Told(2, "check_line");
                        int lines = fight.Skip(1).Count(t => t.Contains("82")), spots = r.Told(2, "check_spot").Count(t => Regex.IsMatch(t, @"spot \d"));
                        Check(fight.Count == 8 && !fight[0].Contains("82") && spots == 1 && lines == 5 && !fight[7].Contains("82"), "contract, the question: in the fight: one that can't be asked, a spot, and seven lines: with the spot they are six (" + spots + " spot, " + lines + " lines answered; " + Short(r.Told(2, "check_spot").FirstOrDefault()) + " / " + Short(fight.LastOrDefault()) + ")");
                        Check(whom == null ? !fight.Any(t => Regex.IsMatch(t, @"\bline \d")) : lines > 0 && fight.Count(t => Regex.IsMatch(t, @"\bline \d")) == lines, "battle-lieutenant.line-named: " + (whom == null ? "no line has a name on the enemy's side" : "on my side each has its name") + " (" + Short(fight.ElementAtOrDefault(1)) + ")");
                        string kept = r.Read(Path.Combine("talk", "001-questions.txt"));
                        Check(kept != null && Regex.IsMatch(kept, @"ASKED check_line\b.*left wall") && kept.Contains("82"), "contract, a battle to be read: what " + whose + " asked and was answered stands in the battle's folder (" + Short(kept) + ")");
                    }
                }
            }
        }

        // ---------------------------------------------------------------- the desk: a battle, the tools, and a thread that plays the game

        private static JObject WakeOf(int n, bool fight, bool mine, string map)
        {
            JObject ground = FirstBattleChecks.Ground(map);
            ground["siege"] = true;
            foreach (JArray p in ground["points"]) p[2] = 0.0;   // the field here is flat
            ground["things"] = JArray.Parse("[{\"name\": \"left wall\", \"kind\": \"wall\", \"side\": \"left\", \"state\": \"whole\", \"x\": 150.0, \"y\": 200.0, \"z\": 9.0, \"width\": 60.0}, {\"name\": \"gate\", \"kind\": \"gate\", \"side\": \"gate\", \"state\": \"shut\", \"x\": 150.0, \"y\": 160.0, \"z\": 0.0, \"width\": 4.0}, "
                + "{\"name\": \"tower\", \"kind\": \"place\", \"side\": \"left\", \"x\": 150.0, \"y\": 230.0, \"z\": 12.0, \"width\": 8.0}, {\"name\": \"yard\", \"kind\": \"place\", \"x\": 120.0, \"y\": 160.0, \"z\": 0.0}]");
            JObject w = mine ? FirstBattleChecks.Mine(n, ground) : FirstBattleChecks.Wake(n, fight ? "fight" : "field", ground);
            if (mine) { w["fight"] = fight; w["given"] = new JArray("archers 3"); }
            w["about"]["siege"] = true; w["about"]["kind"] = "siege";
            JObject archers = (JObject)w["moment"]["own"][0];
            archers["name"] = "archers 3"; archers["men"] = 108; archers["shape"] = "shield wall"; archers["arrows"] = 900;
            if (!fight) foreach (JObject f in w["moment"]["theirs"]) foreach (string p in new[] { "at", "map", "facing", "width", "depth", "shape", "speed", "heading" }) f.Remove(p);
            return w;
        }

        /// <summary>What the game says to a line: the numbers, or why it can't be told. It reads the order as strictly as the contract writes it, so that a question the room lets through isn't answered as if it were good.</summary>
        private static JObject Answer(JObject q, bool named, string name = "line 1")
        {
            var o = q["order"] as JObject;
            string who = (Js.Str(o?["formation"]) ?? "").Trim(), why = null;
            string[] places = { "left wall", "gate", "tower", "yard" };
            JToken a = o?["along"];
            List<JToken> along = a == null || a.Type == JTokenType.Null ? new List<JToken>() : a is JArray l && !Pair(l) ? l.ToList() : new List<JToken> { a };
            bool Known(JToken t) => t.Type == JTokenType.String && (places.Contains(((string)t).Trim(), StringComparer.OrdinalIgnoreCase) || Regex.IsMatch((string)t, @"^spot \d+$"));
            if (o == null || Js.Str(o["do"]) != "shape") why = "that is no question for a line";
            else if (!new[] { "archers 3", "infantry" }.Contains(who, StringComparer.OrdinalIgnoreCase)) why = "there is no formation \"" + who + "\" of its own";
            else if (along.Count == 0 || along.Count > 12) why = "\"along\" needs one to twelve places";
            else if (along.Any(t => !Known(t) && !Pair(t))) why = "\"along\": there is no place " + J(along.First(t => !Known(t) && !Pair(t)));
            else if (along.Count == 1 && !Known(along[0])) why = "one point is no line";
            if (why != null) return new JObject { ["id"] = q["id"], ["why"] = why };
            JObject r = Numbers0();
            r["id"] = q["id"]; r["formation"] = who; r["name"] = named ? name : null;
            return r;
        }

        /// <summary>The game's side: a thread that answers what lies in the battle's folder.</summary>
        private sealed class Game : IDisposable
        {
            private readonly string _folder;
            private readonly Func<JObject, JToken> _answer;
            private readonly Thread _thread;
            private volatile bool _stop;
            public Game(string folder, Func<JObject, JToken> answer) { _folder = folder; _answer = answer; _thread = new Thread(Play) { IsBackground = true }; _thread.Start(); }

            private void Play()
            {
                var done = new HashSet<string>();
                int spots = 0;
                while (!_stop)
                {
                    try
                    {
                        foreach (string f in Directory.GetFiles(_folder, "look-*.json").Where(f => !f.EndsWith(".out.json") && !done.Contains(f)))
                        {
                            if (Js.ReadFile(f, out _) is not JObject q) continue;
                            done.Add(f);
                            JToken a = Js.Str(q["what"]) == "line" ? _answer(q) : Js.Str(q["what"]) == "spots" ? Seen(q, ref spots) : null;
                            if (a != null) Disk.Replace(f.Substring(0, f.Length - 5) + ".out.json", a.ToString(Formatting.None));
                        }
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                    Thread.Sleep(5);
                }
            }
            public void Dispose() { _stop = true; _thread.Join(); }
        }

        /// <summary>What the game says to a question for spots: every place can be stood on and sees its target.</summary>
        private static JObject Seen(JObject q, ref int named)
        {
            var rows = new JArray();
            foreach (JObject t in Js.Rows(q["try"]))
                rows.Add(new JObject
                {
                    ["name"] = Js.Yes(q["keep"]) ? "spot " + ++named : null, ["at"] = t["at"]?.DeepClone(), ["no"] = null, ["way"] = null, ["hidden"] = new JArray(), ["front"] = Js.Yes(q["keep"]) ? JArray.Parse("[[2.5, 0, 0, 1], [5, 0, 0, 1]]") : null,
                    ["see"] = new JArray((q["see"] as JArray ?? new JArray()).Select(_ => new JObject { ["lines"] = 48, ["free"] = 41, ["near"] = 72, ["far"] = 118, ["above"] = 1.1, ["in_range"] = -1 }))
                });
            return new JObject { ["id"] = q["id"], ["moment"] = null, ["for"] = null, ["from"] = null, ["reach"] = new JObject(), ["why"] = null, ["spots"] = rows };
        }

        private sealed class Desk : IDisposable
        {
            public BattleTools Tools;
            public int Pictures;
            /// <summary>What a call of a tool threw; null: nothing.</summary>
            public string Error;
            public string Text = "";
            /// <summary>The game answers nothing for now.</summary>
            public volatile bool Silent;
            /// <summary>So long it takes to answer, in thousandths of a second.</summary>
            public volatile int Delay;
            /// <summary>What it answers instead of the usual; also to questions for spots when SpotsToo is set.</summary>
            public volatile Func<JObject, string> Says;
            public volatile bool SpotsToo;
            public string Folder { get; }
            private readonly List<JObject> _asked = new List<JObject>();
            private readonly bool _fight, _mine;
            private readonly Settings _settings;
            private readonly Thread _game;
            private volatile bool _stop;
            private int _spots, _lines;
            private Battle _b;

            public Desk(bool fight = true, Role role = null, string settings = "")
            {
                role ??= Role.Enemy;
                _fight = fight;
                _mine = role is LieutenantRole;
                string dir = Path.Combine(_root, "line" + _folders++);
                Folder = Path.Combine(dir, "20260101-100000");
                Directory.CreateDirectory(Folder);
                if (settings.Length > 0) File.WriteAllText(Path.Combine(dir, Settings.FileName), settings);
                _settings = settings.Length > 0 ? Settings.Load(dir) : role.Fresh();
                if (_flat == null)
                {
                    string land = Path.Combine(_root, "line-land");
                    new SpotChecks.Land().Write(land);
                    _flat = MapFiles.Read(land, 0, 0, 320, 320, 2, false, null, null, null);
                }
                NewStart();
                _game = new Thread(Play) { IsBackground = true };
                _game.Start();
            }

            /// <summary>The program begins, or was closed and begins again.</summary>
            public void NewStart()
            {
                _b = new Battle(Folder);
                _b.Take(1, WakeOf(1, false, _mine, null));
                if (_fight) _b.Take(2, WakeOf(2, true, _mine, null));
                NextAnswer();
            }
            /// <summary>The agent writes another answer and gets its tools anew.</summary>
            public void NextAnswer() => Tools = new BattleTools(_b, _settings, () => _flat, () => null, null, default);

            public string[] Offers => Tools.Tools.Where(t => _fault != "not offered" || t != "check_line").ToArray();
            public List<JObject> Asked() { lock (_asked) return _asked.ToList(); }
            public List<JObject> Lines() => Asked().Where(q => Js.Str(q["what"]) == "line").ToList();
            public string All() => Words(Asked().Select(J));
            public void Forget() { lock (_asked) _asked.Clear(); }

            public JObject Send(string message) => JObject.Parse(Tools.Handle((Stj.JsonObject)Stj.JsonNode.Parse(message)).ToJsonString());

            /// <summary>One call of a tool, as Claude Code makes it. Gives the words of the answer.</summary>
            public string Ask(string tool, string json)
            {
                bool line = tool == "check_line";
                if (line && _fault == "free") NextAnswer();
                try
                {
                    if (line && _fault == "throws") throw new InvalidDataException("a fault put here on purpose");
                    JObject r = Send("{\"jsonrpc\": \"2.0\", \"id\": 5, \"method\": \"tools/call\", \"params\": {\"name\": \"" + tool + "\", \"arguments\": " + json + "}}");
                    var content = (r["result"]?["content"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                    Pictures += content.Count(c => (string)c["type"] != "text");
                    string text = string.Join("\n", content.Where(c => (string)c["type"] == "text").Select(c => (string)c["text"]));
                    if (!line || _fault == null) return text;
                    if (_fault == "a picture") Pictures++;
                    if (_fault == "costs" && json != Good && !text.Contains("82")) Send("{\"jsonrpc\": \"2.0\", \"id\": 6, \"method\": \"tools/call\", \"params\": {\"name\": \"check_line\", \"arguments\": " + Good + "}}");
                    return Twisted(text, _mine, _fight);
                }
                catch (Exception e) { Error = "it threw " + e.GetType().Name + ": " + e.Message; return ""; }
            }

            private void Play()
            {
                var done = new HashSet<string>();
                while (!_stop)
                {
                    try
                    {
                        foreach (string f in Directory.GetFiles(Folder, "look-*.json").Where(f => !f.EndsWith(".out.json") && !done.Contains(f)))
                        {
                            if (Js.ReadFile(f, out _) is not JObject q) continue;
                            done.Add(f);
                            bool line = Js.Str(q["what"]) == "line";
                            string a = null;
                            if (Says != null && (line || SpotsToo)) a = Says(q);
                            else if (line) { JObject o = Answer(q, _mine, "line " + (_lines + 1)); if (Nothing(o["why"])) _lines++; a = o.ToString(Formatting.None); }
                            else if (Js.Str(q["what"]) == "spots") a = Seen(q, ref _spots).ToString(Formatting.None);
                            else a = new JObject { ["id"] = q["id"], ["moment"] = WakeOf(2, _fight, _mine, null)["moment"] }.ToString(Formatting.None);
                            q["_file"] = Path.GetFileName(f);
                            if (_fault == "one id") q["id"] = "a1";
                            if (_fault == "another order" && q["order"] is JObject o1) { o1["do"] = "charge"; if (o1["along"] is JArray way) o1["along"] = new JArray(way.Reverse()); }
                            lock (_asked) _asked.Add(q);
                            if (Silent) continue;
                            if (Delay > 0) Thread.Sleep(Delay);
                            string to = f.Substring(0, f.Length - 5) + ".out.json";
                            File.WriteAllText(to + ".part", a, new UTF8Encoding(false));
                            for (int i = 0; ; i++) try { File.Move(to + ".part", to, true); break; } catch (Exception e) when (i < 20 && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(20); }
                        }
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                    Thread.Sleep(3);
                }
            }

            public void Dispose() { _stop = true; _game.Join(); }
        }

        // ---------------------------------------------------------------- helpers

        private static void Check(bool ok, string what)
        {
            _now?.Add(ok);
            if (_fault == null) Program.Check(ok, what);
        }

        private static bool Nothing(JToken t) => t == null || t.Type == JTokenType.Null;
        private static bool Pair(JToken t) => t is JArray a && a.Count == 2 && a.All(v => v.Type == JTokenType.Integer || v.Type == JTokenType.Float);
        private static bool Pair(JToken t, double x, double y) => Pair(t) && Math.Abs((double)t[0] - x) < 0.01 && Math.Abs((double)t[1] - y) < 0.01;
        private static string J(JToken t) => t == null ? "nothing" : t.ToString(Formatting.None);
        /// <summary>The same object, whatever the order of its parts; a part that is null isn't there.</summary>
        private static bool Same(JToken t, string json)
        {
            JToken Bare(JToken x) => x is JObject o ? new JObject(o.Properties().Where(p => !Nothing(p.Value)).OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => new JProperty(p.Name, Bare(p.Value)))) : x is JArray a ? new JArray(a.Select(Bare)) : x;
            return t != null && JToken.DeepEquals(Bare(t), Bare(JToken.Parse(json)));
        }

        /// <summary>The numbers in a text; the one in a formation's or line's own name isn't one of them. A thousand may be written with a comma.</summary>
        private static List<double> Numbers(string text) => Regex.Matches(Regex.Replace(text ?? "", @"\b(archers|line|spot) \d+", "$1", RegexOptions.IgnoreCase), @"(?<![\w.])\d{1,3}(?:,\d{3})+(?!\d)|(?<![\w.,])\d+(?:\.\d+)?").Select(m => double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture)).ToList();
        private static bool Has(string text, double n) => Numbers(text).Any(m => Math.Abs(m - n) < 0.001);
        /// <summary>A number and what it is said to be: both in one part of a sentence.</summary>
        private static bool Beside(string text, int n, string word) => Regex.Split(text, @"[.;,:\n](?!\d)").Any(p => Has(p, n) && Regex.IsMatch(p, word, RegexOptions.IgnoreCase));

        private static string Num(double d) => d.ToString(CultureInfo.InvariantCulture);
        private static string Words(IEnumerable<string> all) => all == null ? "null" : all.Any() ? string.Join("; ", all.Take(8).Select(n => n ?? "null")) : "none";
        private static string Short(string text) => text == null ? "null" : text.Length <= 260 ? text : text.Substring(0, 260) + "...";
    }
}
