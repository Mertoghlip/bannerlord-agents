using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Garrisons;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    /// <summary>
    /// The same entry, lieutenant.proposal-whole, walked by what can be written in an order: every kind of the game's orders with every number and its limits, every setting of a garrison
    /// plan, every option for Party AI Controls. What the game takes stands in the line as it will take it, what changes nothing is named as not used, and what can't be given is marked.
    /// </summary>
    internal sealed partial class ProposalsAndNextBench
    {
        private sealed partial class Walk
        {
            // ---------- reading many lines at once ----------

            /// <summary>One proposal with all these orders: the line of each, in their order.</summary>
            private List<string> Listed(List<string> orders)
            {
                List<string> lines = Read(orders.ToArray()).Replace("\r", "").Split('\n').Skip(1).ToList();
                if (lines.Count != orders.Count)
                {
                    _check(false, "contract: one line for each of the " + orders.Count + " orders of a proposal (" + lines.Count + " lines)");
                    while (lines.Count < orders.Count) lines.Add("(no line)");
                }
                return lines;
            }

            /// <summary>Orders written one after the other, each with what must hold of its line; read in one proposal, told as one check for each thing that must hold.</summary>
            private sealed class Sheet
            {
                public readonly List<(string what, string order, Func<string, string> wrong)> All = new List<(string what, string order, Func<string, string> wrong)>();
                public void Add(string what, JObject order, Func<string, string> wrong) => All.Add((what, order.ToString(Newtonsoft.Json.Formatting.None), wrong));
            }

            private void Run(Sheet sheet)
            {
                List<string> lines = Listed(sheet.All.Select(x => x.order).ToList());
                foreach (var of in sheet.All.Select((x, i) => (x.what, x.order, wrong: x.wrong(lines[i]), line: lines[i])).GroupBy(x => x.what))
                {
                    var bad = of.Where(x => x.wrong != null).ToList();
                    _check(bad.Count == 0, "lieutenant.proposal-whole: " + of.Key + (of.Count() > 1 ? " (" + of.Count() + " orders)" : "") + (bad.Count == 0 ? " (" + of.First().line + ")"
                           : ": " + bad.Count + " wrong: " + string.Join("; ", bad.Take(3).Select(x => x.wrong + ", for " + x.order + ", in \"" + x.line + "\""))));
                }
            }

            private const string NotUsed = "not used: ";
            /// <summary>What the game takes of the order, and what of it changes nothing.</summary>
            private static string UsedPart(string line) => line.IndexOf(NotUsed, StringComparison.Ordinal) is int i && i >= 0 ? line.Substring(0, i) : line;
            private static string VainPart(string line) => line.IndexOf(NotUsed, StringComparison.Ordinal) is int i && i >= 0 ? line.Substring(i + NotUsed.Length) : "";
            private static string Plain(string text) => text.Replace('_', ' ');

            /// <summary>A number as the list writes it: a comma from 1,000 on, a point before a fraction.</summary>
            private static string Shown(double v) => v == Math.Floor(v) ? v.ToString("#,0", CultureInfo.InvariantCulture) : v.ToString("0.##", CultureInfo.InvariantCulture);

            private static Func<string, string> Takes(params string[] facts) => line =>
            {
                List<string> missing = Missing(Plain(UsedPart(line)), facts.Select(Plain).ToArray());
                return line.Contains(Mark) ? "marked" : missing.Count > 0 ? "not shown as taken: " + string.Join(", ", missing) : VainPart(line).Length > 0 ? "something is called not used" : null;
            };

            private static Func<string, string> Vain(params string[] facts) => line =>
            {
                List<string> missing = Missing(Plain(VainPart(line)), facts.Select(Plain).ToArray());
                return line.Contains(Mark) ? "marked" : missing.Count > 0 ? "not named as not used: " + string.Join(", ", missing) : null;
            };

            /// <summary>Named as not used, whether or not the line is marked for something the game would miss.</summary>
            private static Func<string, string> Named(params string[] facts) => line =>
            {
                List<string> missing = Missing(Plain(VainPart(line)), facts.Select(Plain).ToArray());
                return missing.Count > 0 ? "not named as not used: " + string.Join(", ", missing) : null;
            };

            private static readonly Func<string, string> Cant = line => Marked(line) ? null : line.Contains(Mark) ? "marked without a reason" : "not marked";

            private static JObject O(string json) => JObject.Parse(json);
            private static JObject With(JObject order, string name, JToken value) { var o = (JObject)order.DeepClone(); o[name] = value; return o; }
            private static JObject Without(JObject order, string name) { var o = (JObject)order.DeepClone(); o.Remove(name); return o; }

            // ---------- every kind of the game's orders ----------

            /// <summary>An order of this kind with all it takes but numbers.</summary>
            private static JObject Basis(ToolDef d)
            {
                JObject o = O("{\"lord\": \"lord_girion\", \"do\": \"" + d.Name + "\"}");
                if (d.At != null) o["at"] = d.At.StartsWith("enemy", StringComparison.Ordinal) ? "castle_morgul" : "castle_mine";
                if (d.Target != null) o["target"] = d.Target == "enemy_lord" ? "lord_gothmog" : "lord_beorn";
                if (d.Lords) o["lords"] = new JArray("lord_beorn");
                if (d.Places != null) o["places"] = new JArray("castle_mine", "castle_far");
                return o;
            }

            private void EveryKind()
            {
                var sheet = new Sheet();
                int numbers = 0;
                foreach (ToolDef d in Library.All.Values.OrderBy(x => x.Name))
                {
                    JObject o = Basis(d);
                    var facts = new List<string> { "Girion", d.Name };
                    if (d.At != null) facts.Add((string)o["at"] == "castle_mine" ? "Dale Keep" : "castle_morgul");
                    if (d.Target != null) facts.Add((string)o["target"]);
                    if (d.Lords) facts.Add("lord_beorn");
                    if (d.Places != null) facts.Add("castle_far");
                    sheet.Add("each kind of the game's orders, with all it takes", o, Takes(facts.ToArray()));
                    foreach (SettingDef s in d.Settings.Values)
                    {
                        numbers++;
                        string name = Plain(s.Name);
                        sheet.Add(d.Name + ": every number it has, within its limits", With(o, s.Name, s.Max), Takes(name, Shown(s.Max)));
                        sheet.Add(d.Name + ": every number it has, at its least", With(o, "settings", new JObject { [s.Name] = s.Min }), Takes(name, Shown(s.Min)));
                        string over = name + " " + Shown(s.Max) + ", not " + Shown(s.Max + 1), under = name + " " + Shown(s.Min) + ", not " + Shown(s.Min - 1);
                        sheet.Add(d.Name + ": a number beyond its limits stands there as the game will take it, with the one that was written", With(o, s.Name, s.Max + 1), l => l.Contains(Mark) ? "marked" : UsedPart(l).Contains(over) ? null : "not there: \"" + over + "\"");
                        sheet.Add(d.Name + ": a number beyond its limits stands there as the game will take it, with the one that was written", With(o, "settings", new JObject { [s.Name] = s.Min - 1 }), l => l.Contains(Mark) ? "marked" : UsedPart(l).Contains(under) ? null : "not there: \"" + under + "\"");
                    }
                    sheet.Add(d.Name + ": what the game would refuse for what is written in it is marked, with the reason", With(o, "no_such_number", 5), Cant);
                    sheet.Add(d.Name + ": what the game would refuse for what is written in it is marked, with the reason", With(o, "settings", new JObject { ["no_such_number"] = 5 }), Cant);
                    if (d.At != null) sheet.Add(d.Name + ": what the game would refuse for what is written in it is marked, with the reason", Without(o, "at"), Cant);
                    if (d.Target != null) sheet.Add(d.Name + ": what the game would refuse for what is written in it is marked, with the reason", Without(o, "target"), Cant);
                    if (d.Places != null && d.PlacesDefault == null) sheet.Add(d.Name + ": what the game would refuse for what is written in it is marked, with the reason", Without(o, "places"), Cant);

                    string vain = d.Name + ": what changes nothing is named as not used";
                    if (!d.Lords) sheet.Add(vain, With(o, "lords", new JArray("lord_beorn", "lord_nobody")), Vain("lord_nobody"));
                    if (d.Places == null) sheet.Add(vain, With(o, "places", new JArray("castle_far")), Vain("castle_far"));
                    if (d.Target == null) sheet.Add(vain, With(o, "target", "lord_shagrat"), Vain("lord_shagrat"));
                    if (d.At == null) sheet.Add(vain, With(o, "at", "castle_far"), Vain("castle_far"));
                    sheet.Add(vain, With(o, "mood", "angry"), Vain("mood", "angry"));
                    if (d.Settings.Count > 0) sheet.Add(vain, With(o, d.Settings.Keys.First(), "plenty"), Vain(d.Settings.Keys.First(), "plenty"));
                    string silent = d.Name + ": the reason, the poke and empty values are not named";
                    JObject quiet = O("{\"why\": \"he_asked_for_it\", \"poke\": 77, \"mood\": null, \"temper\": \"\", \"friends\": [], \"notes\": {}}");
                    var with = (JObject)o.DeepClone();
                    with.Merge(quiet, new JsonMergeSettings { MergeNullValueHandling = MergeNullValueHandling.Merge });
                    sheet.Add(silent, with, l => l.Contains(NotUsed) || l.Contains("77") || l.Contains("temper") || l.Contains("friends") || l.Contains("notes") ? "something of it is named" : l.Contains(Mark) ? "marked" : null);
                }
                _check(Library.All.Count > 15 && numbers > 100, "contract: the game's orders are all there to be walked: " + Library.All.Count + " kinds with " + numbers + " numbers");
                Run(sheet);
            }

            /// <summary>The orders that aren't in the library, and one of my lieutenant's own.</summary>
            private void TheOthers()
            {
                var sheet = new Sheet();
                string lacks = "an order that lacks something it needs is marked, with the reason", vain = "what changes nothing for a gift, wages or an army is named as not used";
                foreach (string o in new[]
                {
                    "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_beorn\"}", "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"amount\": 500}", "{\"lord\": \"ruler\", \"do\": \"gift\", \"amount\": 500}", "{\"lord\": \"ruler\", \"do\": \"gift\", \"target\": \"lord_beorn\"}",
                    "{\"lord\": \"lord_girion\", \"do\": \"wages\"}", "{\"lord\": \"lord_girion\", \"do\": \"add\"}", "{\"lord\": \"lord_girion\", \"do\": \"gather\", \"at\": \"castle_mine\"}", "{\"do\": \"my_army\", \"at\": \"castle_mine\"}", "{\"lord\": \"lord_girion\", \"do\": \"party_ai\"}",
                    "{\"do\": \"garrison_plan\", \"set\": {\"max_size\": 300}}", "{\"do\": \"garrison_template\", \"set\": {\"max_size\": 300}}", "{\"do\": \"garrison_defaults\"}", "{\"do\": \"garrison_party\", \"party\": \"guards\", \"action\": \"out\", \"men\": 50}",
                    "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"guards\", \"action\": \"out\"}", "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"transfer\", \"men\": 80}", "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"transfer\", \"to\": \"castle_far\"}",
                    "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"dismiss\"}", "{\"do\": \"projects\", \"at\": \"castle_mine\"}", "{\"do\": \"projects\", \"queue\": []}"
                }) sheet.Add(lacks, O(o), Cant);
                sheet.Add(vain, O("{\"lord\": \"lord_girion\", \"do\": \"free\", \"lords\": [\"lord_beorn\"]}"), Vain("lord_beorn"));
                sheet.Add(vain, O("{\"lord\": \"lord_girion\", \"do\": \"disband\", \"at\": \"castle_far\"}"), Vain("castle_far"));
                sheet.Add(vain, O("{\"lord\": \"lord_girion\", \"do\": \"boost\", \"cohesion\": 20, \"places\": [\"castle_far\"]}"), Vain("castle_far"));
                sheet.Add(vain, O("{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 500, \"lords\": [\"lord_nobody\"]}"), Vain("lord_nobody"));
                sheet.Add(vain, O("{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 500, \"at\": \"castle_far\"}"), Vain("castle_far"));
                sheet.Add(vain, O("{\"lord\": \"lord_girion\", \"do\": \"wages\", \"cap\": 3000, \"target\": \"none\"}"), Vain("none"));
                sheet.Add(vain, O("{\"lord\": \"lord_girion\", \"do\": \"add\", \"lords\": [\"lord_beorn\"], \"at\": \"castle_far\"}"), Vain("castle_far"));
                sheet.Add(vain, O("{\"do\": \"my_army\", \"lords\": [\"lord_beorn\"], \"target\": \"lord_shagrat\"}"), Vain("lord_shagrat"));
                string taken = "what the game takes in place of another word isn't called unused";
                sheet.Add(taken, O("{\"lord\": \"lord_girion\", \"do\": \"goto\", \"target\": \"castle_mine\"}"), Takes("Girion", "goto", "Dale Keep"));
                sheet.Add(taken, O("{\"lord\": \"lord_girion\", \"do\": \"goto\", \"place\": \"castle_mine\"}"), Takes("Girion", "goto", "Dale Keep"));
                sheet.Add(taken, O("{\"lord\": \"lord_girion\", \"do\": \"engage\", \"at\": \"lord_gothmog\"}"), Takes("Girion", "engage", "lord_gothmog"));
                sheet.Add(taken, O("{\"lord\": \"lord_girion\", \"do\": \"wages\", \"cap\": 3000, \"lords\": [\"lord_beorn\"]}"), Takes("Girion", "wages", "3,000", "lord_beorn"));

                // his own, with a number of its own and its limits
                const string circle = "{\"name\": \"ride_round\", \"keep\": true, \"definition\": {\"about\": \"patrols around its holding\", \"takes\": {\"at\": \"own_fort: the holding\"}, \"settings\": {\"radius\": [15, 3, 40, \"how far he rides\"]}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"patrol at\"}}}}";
                Answer(Say("Write that down as an order of your own."), "\"carry_out\": true, \"tools\": [" + circle + "]");
                Clock();
                Heard();
                _check(OwnLibrary.Find("player_k", "ride_round")?.Settings.ContainsKey("radius") == true, "contract: an order of its own with a number is kept");
                JObject own = O("{\"lord\": \"lord_girion\", \"do\": \"ride_round\", \"at\": \"castle_mine\"}");
                string his = "an order of my lieutenant's own goes by the same rules";
                sheet.Add(his, With(own, "radius", 30), Takes("ride round", "Dale Keep", "radius", "30"));
                sheet.Add(his, With(own, "radius", 90), l => UsedPart(l).Contains("radius 40, not 90") && !l.Contains(Mark) ? null : "not there: \"radius 40, not 90\"");
                sheet.Add(his, With(own, "speed", 9), Cant);
                sheet.Add(his, Without(own, "at"), Cant);
                sheet.Add(his, With(own, "lords", new JArray("lord_beorn")), Vain("lord_beorn"));

                // the same behind a "then"
                string next = "what comes next goes by the same rules";
                JObject gift = O(Gift("lord_girion", "lord_beorn", 700));
                sheet.Add(next, With(gift, "then", O("{\"do\": \"gather\", \"at\": \"castle_far\", \"lords\": [\"lord_beorn\"], \"wait_hours\": 500}")), l => Steps(l).Last().Contains("wait hours 120, not 500") && !l.Contains(Mark) ? null : "not there: \"wait hours 120, not 500\"");
                sheet.Add(next, With(gift, "then", O("{\"do\": \"gather\", \"at\": \"castle_far\", \"lords\": [\"lord_beorn\"], \"no_such_number\": 5}")), l => Marked(Steps(l).Last()) ? null : "not marked");
                sheet.Add(next, With(gift, "then", O("{\"do\": \"gather\", \"at\": \"castle_far\"}")), l => Marked(Steps(l).Last()) ? null : "not marked");
                sheet.Add(next, With(gift, "then", O("{\"do\": \"goto\", \"at\": \"castle_far\", \"lords\": [\"lord_shagrat\"]}")), l => Missing(VainPart(Steps(l).Last()), "lord_shagrat").Count == 0 && !l.Contains(Mark) ? null : "not named as not used");
                sheet.Add(next, With(gift, "then", O("{\"do\": \"gift\", \"target\": \"lord_beorn\"}")), l => Marked(Steps(l).Last()) ? null : "not marked");
                // the first of a line marked: what follows it is shown, without a mark of its own
                sheet.Add("a first order that can't be given is marked, and what follows it is shown without a mark", O("{\"lord\": \"lord_girion\", \"do\": \"goto\", \"then\": {\"do\": \"defend\", \"at\": \"castle_far\"}}"),
                          l => Steps(l) is string[] s && s.Length == 2 && Marked(s[0]) && !s[1].Contains(Mark) && Missing(s[1], "defend", "castle_far").Count == 0 ? null : "not so");
                Run(sheet);

                // under whatever word the name of a next order stands
                foreach (string next1 in new[] { "{\"do\": \"defend\", \"at\": \"castle_far\"}", "{\"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 5000}", "{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 300}}", Unknown })
                {
                    string[] said = new[] { "do", "order", "verb" }.Select(w => Line(Then(Goto("lord_girion"), next1.Replace("\"do\"", "\"" + w + "\"")))).ToArray();
                    _check(said.Distinct().Count() == 1 && Missing(Plain(Steps(said[0]).Last()), Plain(Verb(next1).Split('_')[0])).Count == 0, "contract: the name of a next order under \"do\", \"order\" or \"verb\" is the same (" + string.Join(" / ", said) + ")");
                }
                // my own gold is never what comes next
                foreach (var (what, order) in DoneAtOnce.Concat(new[] { ("a ride", Goto("lord_girion")) }))
                {
                    string line = Line(Then(order, Gift("ruler", "lord_beorn", 25000)));
                    _check(Marked(Steps(line).Last()) && Missing(line, "25,000").Count == 0, "lieutenant.proposal-whole: " + what + ", and next a gift from my own purse: marked, with the reason (" + line + ")");
                }
            }

            // ---------- garrisons and buildings ----------

            private static readonly JObject Spears = O("{\"tk_spear\": 60, \"tk_bow\": 1500}");

            /// <summary>A value of its kind for a setting of a plan, and how it may show; null: any way, as long as another value shows otherwise.</summary>
            private static (JToken value, JToken other, string[] facts) ValueOf(PlanField f)
            {
                switch (f.Kind)
                {
                    case FieldKind.Number: double v = f.Max >= 1500 ? 1500 : f.Max - 1; return (v, v + 1, new[] { Shown(v) });
                    case FieldKind.Share: return (0.35, 0.45, new[] { "35" });
                    case FieldKind.Switch: return (true, false, new string[0]);
                    case FieldKind.Word: return (f.Words?[0] ?? "tk_dale", f.Words?[1] ?? "tk_erebor", new[] { f.Words?[0] ?? "tk_dale" });
                    case FieldKind.Troops: return (Spears.DeepClone(), O("{\"tk_spear\": 61, \"tk_bow\": 1500}"), new[] { "tk_spear", "60", "tk_bow", "1,500" });
                    case FieldKind.Holdings: return (new JArray("castle_mine", "castle_far"), new JArray("castle_mine"), new[] { "Dale Keep", "castle_far" });
                    default: return ("misfit and tier < 4", "misfit", new[] { "misfit and tier < 4" });
                }
            }

            private void Garrisons()
            {
                var sheet = new Sheet();
                foreach (var (kind, basis) in new[] { ("a template", O("{\"do\": \"garrison_template\", \"name\": \"front\"}")), ("a holding's plan", O("{\"do\": \"garrison_plan\", \"at\": \"castle_mine\"}")) })
                {
                    string where = kind == "a template" ? "front" : "Dale Keep";
                    foreach (PlanField f in PlanFields.All)
                    {
                        (JToken value, _, string[] facts) = ValueOf(f);
                        Func<string, string> shows = l => Missing(Plain(UsedPart(l)).Replace("0.35", "35"), facts.Concat(new[] { f.Name, where }).Select(Plain).ToArray()) is List<string> m && m.Count > 0 ? "not shown as taken: " + string.Join(", ", m) : null;
                        sheet.Add("every setting of " + kind + ", written in \"set\", is shown with its value", With(basis, "set", new JObject { [f.Name] = value }), shows);
                        sheet.Add("every setting of " + kind + ", written at the top, is shown with its value", With(basis, f.Name, value), shows);
                        sheet.Add("a setting of " + kind + " that is cleared is named", With(With(basis, "set", O("{\"max_size\": 300}")), "clear", new JArray(f.Name == "max_size" ? "size" : f.Name)), l => Missing(Plain(UsedPart(l)), Plain(f.Name == "max_size" ? "size" : f.Name)).Count == 0 ? null : f.Name + " isn't shown");
                    }
                    sheet.Add("with a \"set\", a setting at the top of " + kind + " isn't used", With(With(basis, "set", O("{\"max_size\": 300}")), "draw_floor", 55), l => Vain("draw_floor", "55")(l) ?? (Missing(UsedPart(l), "300").Count == 0 ? null : "the setting in \"set\" isn't shown"));
                    foreach (string wrong in new[] { "{\"max_size\": 200000}", "{\"mood\": 5}", "{\"recruit\": \"perhaps\"}", "{\"role\": \"tavern\"}" })
                        sheet.Add("a setting the game would refuse marks the order for " + kind, With(basis, "set", O(wrong)), Cant);
                    sheet.Add("a name the game doesn't read isn't used in " + kind, With(With(basis, "set", O("{\"max_size\": 300}")), "mood", "angry"), Vain("mood", "angry"));
                    sheet.Add("dropped, nothing else of " + kind + " is used", With(With(basis, "drop", true), "set", O("{\"max_size\": 345}")), Vain("345"));
                }
                sheet.Add("a holding's plan: the template it takes", O("{\"do\": \"garrison_plan\", \"at\": \"castle_mine\", \"use\": \"front\"}"), l => Missing(UsedPart(l), "Dale Keep", "front").Count == 0 ? null : "not shown");
                sheet.Add("a template takes no holding and no other template", O("{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 300}, \"at\": \"castle_far\"}"), Vain("castle_far"));
                sheet.Add("a template takes no holding and no other template", O("{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 300}, \"use\": \"rear\"}"), Vain("rear"));
                sheet.Add("the defaults, both", O("{\"do\": \"garrison_defaults\", \"vassals\": \"front\", \"clan\": \"rear\"}"), l => Missing(UsedPart(l), "front", "rear").Count == 0 ? null : "not shown");
                sheet.Add("the defaults take no settings", O("{\"do\": \"garrison_defaults\", \"vassals\": \"front\", \"set\": {\"max_size\": 345}}"), Named("345"));

                // a party out of a garrison: what each kind takes, and that all else of the others isn't used
                var fields = new Dictionary<string, (JToken value, string[] facts)>
                {
                    ["men"] = (85, new[] { "85" }), ["pick"] = ("best", new[] { "best" }), ["escort"] = ("lord_beorn", new[] { "lord_beorn" }), ["amount"] = (65, new[] { "65" }), ["culture"] = ("tk_dale", new[] { "tk_dale" }), ["elites"] = (true, new[] { "elites" }),
                    ["horses"] = (true, new[] { "horses" }), ["to"] = ("castle_far", new[] { "castle_far" }), ["troops"] = (Spears, new[] { "tk_spear", "60", "tk_bow", "1,500" }), ["rule"] = ("misfit", new[] { "misfit" }), ["floor"] = (205, new[] { "205" })
                };
                JObject Party(string party, string action) { JObject o = O("{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"" + party + "\"}"); if (action != null) o["action"] = action; return o; }
                foreach (var (what, basis, takes) in new[]
                {
                    ("guards going out", With(Party("guards", "out"), "men", 50), new[] { "men", "pick", "escort" }), ("guards called home", Party("guards", "home"), new string[0]), ("guards sent to patrol", Party("guards", "patrol"), new string[0]),
                    ("a recruiter going out", Party("recruiter", "out"), new[] { "amount", "culture", "elites", "horses" }), ("a recruiter called home", Party("recruiter", "home"), new string[0]),
                    ("men sent to another holding", With(With(Party("transfer", null), "to", "castle_far"), "men", 80), new[] { "to", "men", "pick" }), ("troops sent to another holding, each by its number", With(With(Party("transfer", null), "to", "castle_far"), "troops", O("{\"tk_axe\": 30}")), new[] { "to", "troops" }),
                    ("men dismissed by a rule", With(Party("dismiss", null), "rule", "misfit and tier < 4"), new[] { "rule", "floor" }), ("troops dismissed, each by its number", With(Party("dismiss", null), "troops", O("{\"tk_axe\": 30}")), new[] { "troops", "floor" })
                })
                    foreach (KeyValuePair<string, (JToken value, string[] facts)> f in fields)
                    {
                        if (what.StartsWith("men dismissed", StringComparison.Ordinal) && f.Key == "troops" || what.StartsWith("troops dismissed", StringComparison.Ordinal) && f.Key == "rule")
                        {
                            sheet.Add("a rule and troops for the same dismissal: the game takes only one, so it is marked", With(basis, f.Key, f.Value.value), Cant);
                            continue;
                        }
                        // men and troops for the same transfer: the contract leaves open which counts
                        if (what.StartsWith("troops sent", StringComparison.Ordinal) && (f.Key == "men" || f.Key == "pick") || what.StartsWith("men sent", StringComparison.Ordinal) && f.Key == "troops") continue;
                        bool taken = takes.Contains(f.Key);
                        sheet.Add(what + ": " + (taken ? "all it takes is shown" : "what belongs to another kind of party isn't used"), With(basis, f.Key, f.Value.value),
                                  taken ? l => l.Contains(Mark) ? "marked" : f.Value.value.Type == JTokenType.Boolean ? null : Missing(Plain(UsedPart(l)), f.Value.facts.Select(Plain).ToArray()) is List<string> m && m.Count > 0 ? "not shown as taken: " + string.Join(", ", m) : null : Vain(f.Value.facts));
                    }
                foreach (string wrong in new[] { "{\"party\": \"cooks\"}", "{\"party\": \"recruiter\", \"action\": \"out\", \"amount\": 400}", "{\"party\": \"guards\", \"action\": \"out\", \"men\": 50, \"pick\": \"bravest\"}", "{\"party\": \"guards\", \"action\": \"dance\"}" })
                {
                    JObject o = O("{\"do\": \"garrison_party\", \"at\": \"castle_mine\"}");
                    o.Merge(O(wrong));
                    sheet.Add("a party the game would refuse for what is written is marked", o, Cant);
                }
                JObject works = O("{\"do\": \"projects\", \"at\": \"castle_mine\"}");
                foreach (var (name, value, fact) in new (string, JToken, string)[] { ("queue", new JArray("hall_one", "hall_two"), "hall_two"), ("add", new JArray("hall_three"), "hall_three"), ("first", "hall_four", "hall_four"), ("remove", new JArray("hall_five"), "hall_five"), ("daily", "hall_six", "hall_six"), ("reserve", 50000, "50,000") })
                    sheet.Add("what is built: each thing it names is shown", With(works, name, value), l => Missing(Plain(UsedPart(l)), Plain(fact), "Dale Keep").Count == 0 ? null : fact + " isn't shown");
                sheet.Add("what is built: each thing it names is shown", O("{\"do\": \"projects\", \"at\": \"castle_mine\", \"reserve\": 50000, \"keep\": 45000}"), l => Missing(UsedPart(l), "50,000", "45,000").Count == 0 ? null : "the gold isn't shown");
                sheet.Add("what must stay in my purse changes nothing without gold for building", O("{\"do\": \"projects\", \"at\": \"castle_mine\", \"queue\": [], \"keep\": 45000}"), Vain("45,000"));
                Run(sheet);
            }

            // ---------- Party AI Controls ----------

            private void PartyAi()
            {
                var sheet = new Sheet();
                JObject his = O("{\"lord\": \"lord_girion\", \"do\": \"party_ai\"}");
                foreach (PacRules.KindDef k in PacRules.Kinds)
                {
                    bool party = PacRules.UsesParty(k.Kind);
                    JObject o = O("{\"do\": \"" + k.Word + "\"}");
                    string where = party ? "lord_shagrat" : "castle_far";
                    if (k.Needs != null) o[party ? "target" : "at"] = where;
                    string[] facts = k.Needs != null ? new[] { k.Word, where } : new[] { k.Word.Split('_')[0] };
                    sheet.Add("Party AI Controls: each of its orders, as his order, in his queue and as his backup", With(his, "order", o), Takes(facts));
                    sheet.Add("Party AI Controls: each of its orders, as his order, in his queue and as his backup", With(his, "queue", new JArray(O("{\"do\": \"visit\", \"at\": \"castle_mine\"}"), o)), Takes(facts.Concat(new[] { "Dale Keep" }).ToArray()));
                    sheet.Add("Party AI Controls: each of its orders, as his order, in his queue and as his backup", With(his, "fallback", o), Takes(facts));
                    if (k.Needs != null) sheet.Add("Party AI Controls: an order that lacks its place or its lord is marked", With(his, "order", O("{\"do\": \"" + k.Word + "\"}")), Cant);
                }
                sheet.Add("Party AI Controls: an order it doesn't have is marked", With(his, "order", O("{\"do\": \"dance\", \"at\": \"castle_far\"}")), Cant);
                foreach (PacRules.OptionDef x in PacRules.Options)
                {
                    if (x.Type == "bool") sheet.Add("Party AI Controls: each of his options is shown", With(his, "options", new JObject { [x.Word] = false }), Takes(x.Word));
                    else sheet.Add("Party AI Controls: each of his options is shown", With(his, "options", new JObject { [x.Word] = x.Word == "max_troop_tier" ? 7 : 45 }), Takes(x.Word, x.Word == "max_troop_tier" ? "7" : "45"));
                }
                sheet.Add("Party AI Controls: an option it doesn't have is marked", With(his, "options", O("{\"sing\": true}")), Cant);
                sheet.Add("Party AI Controls: a new template with its troops", With(his, "new_template", O("{\"name\": \"Riders\", \"troops\": [\"tk_horse\", \"tk_lance\"]}")), Takes("Riders", "tk_horse", "tk_lance"));
                sheet.Add("Party AI Controls: a template beside a new one isn't used", With(With(his, "new_template", O("{\"name\": \"Riders\", \"troops\": [\"tk_horse\"]}")), "template", "Archers"), l => Vain("Archers")(l) ?? (Missing(UsedPart(l), "Riders").Count == 0 ? null : "the new one isn't shown"));
                sheet.Add("Party AI Controls: a template by its name, and his troop mix", With(With(his, "template", "Archers"), "composition", O("{\"infantry\": 60, \"cavalry\": 40}")), Takes("Archers", "infantry", "60", "cavalry", "40"));
                JObject back = With(his, "managed", false);
                foreach (var (name, value, fact) in new (string, JToken, string)[]
                {
                    ("order", O("{\"do\": \"patrol\", \"at\": \"castle_far\"}"), "castle_far"), ("queue", new JArray(O("{\"do\": \"visit\", \"at\": \"castle_far\"}")), "castle_far"), ("fallback", O("{\"do\": \"visit\", \"at\": \"castle_far\"}"), "castle_far"),
                    ("options", O("{\"horse_budget\": 45}"), "45"), ("template", "Archers", "Archers"), ("composition", O("{\"infantry\": 60, \"cavalry\": 40}"), "60")
                }) sheet.Add("Party AI Controls: handed back to the game's AI, nothing else in that order is used", With(back, name, value), Vain(fact));
                sheet.Add("Party AI Controls: lords and holdings beside it aren't used", With(With(his, "order", O("{\"do\": \"patrol\", \"at\": \"castle_far\"}")), "lords", new JArray("lord_beorn")), Vain("lord_beorn"));
                Run(sheet);

                string one = Line(With(his, "order", O("{\"do\": \"patrol\", \"at\": \"castle_mine\"}")).ToString());
                string[] same = new[] { "{\"order\": \"patrol\", \"at\": \"castle_mine\"}", "{\"do\": \"patrol\", \"place\": \"castle_mine\"}", "{\"do\": \"patrol\", \"target\": \"castle_mine\"}" }.Select(x => Line(With(his, "order", O(x)).ToString())).ToArray();
                _check(Missing(one, "patrol", "Dale Keep").Count == 0 && same.All(x => x == one), "contract: its orders have their name under \"do\" or \"order\", and their place under \"at\", \"place\" or \"target\" (" + one + " / " + string.Join(" / ", same) + ")");
            }

            // ---------- nothing that is written is missing ----------

            /// <summary>Every order the instructions teach, with all it can hold.</summary>
            private static readonly string[] Full =
            {
                "{\"lord\": \"lord_girion\", \"do\": \"gather\", \"at\": \"castle_mine\", \"lords\": [\"lord_beorn\", \"lord_nobody\"], \"wait_hours\": 72, \"caution\": 2.5, \"then\": {\"do\": \"besiege\", \"at\": \"castle_morgul\", \"wait_hours\": 36, \"engines\": 2, \"storm\": 1, \"then\": {\"do\": \"defend\", \"at\": \"castle_far\", \"days\": 12}}}",
                "{\"lord\": \"lord_girion\", \"do\": \"gift\", \"target\": \"lord_beorn\", \"amount\": 60000, \"keep\": 20000, \"then\": {\"do\": \"wages\", \"cap\": 3000, \"lords\": [\"lord_nobody\"]}}",
                "{\"lord\": \"ruler\", \"do\": \"gift\", \"target\": \"lord_girion\", \"amount\": 50000, \"keep\": 40000}",
                "{\"do\": \"my_army\", \"lords\": [\"lord_girion\", \"lord_beorn\"], \"at\": \"castle_mine\"}",
                "{\"lord\": \"lord_girion\", \"do\": \"adjust\", \"caution\": 2.5, \"wait_hours\": 36}",
                "{\"lord\": \"lord_girion\", \"do\": \"add\", \"lords\": [\"lord_beorn\", \"lord_nobody\"]}",
                "{\"lord\": \"lord_girion\", \"do\": \"release\", \"lords\": [\"lord_beorn\", \"lord_nobody\"]}",
                "{\"do\": \"garrison_defaults\", \"vassals\": \"front\", \"clan\": \"rear\"}",
                "{\"do\": \"garrison_plan\", \"at\": \"castle_mine\", \"use\": \"front\", \"set\": {\"max_size\": 300, \"recruit\": true, \"send_to\": [\"castle_far\"], \"troops\": {\"tk_spear\": 60}}, \"clear\": [\"draw\"]}",
                "{\"do\": \"garrison_plan\", \"at\": \"castle_mine\", \"off\": true}",
                "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"guards\", \"action\": \"out\", \"men\": 120, \"pick\": \"mix\", \"escort\": \"lord_beorn\"}",
                "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"recruiter\", \"action\": \"out\", \"amount\": 60, \"culture\": \"tk_dale\", \"elites\": true, \"horses\": false}",
                "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"transfer\", \"to\": \"castle_far\", \"men\": 80, \"pick\": \"mix\"}",
                "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"transfer\", \"to\": \"castle_far\", \"troops\": {\"tk_spear\": 30, \"tk_bow\": 20}}",
                "{\"do\": \"garrison_party\", \"at\": \"castle_mine\", \"party\": \"dismiss\", \"rule\": \"misfit\", \"floor\": 200}",
                "{\"do\": \"projects\", \"at\": \"castle_mine\", \"queue\": [\"hall_one\", \"hall_two\"], \"add\": [\"hall_three\"], \"first\": \"hall_four\", \"remove\": [\"hall_five\"], \"daily\": \"hall_six\", \"reserve\": 50000, \"keep\": 45000}",
                "{\"lord\": \"lord_girion\", \"do\": \"party_ai\", \"order\": {\"do\": \"patrol\", \"at\": \"castle_mine\"}, \"queue\": [{\"do\": \"visit\", \"at\": \"castle_far\"}, {\"do\": \"attack\", \"target\": \"lord_gothmog\"}], \"fallback\": {\"do\": \"defend\", \"at\": \"castle_mine\"}, \"new_template\": {\"name\": \"Riders\", \"troops\": [\"tk_horse\"]}, "
                    + "\"composition\": {\"infantry\": 60, \"cavalry\": 40}, \"options\": {\"raid_villages\": true, \"horse_budget\": 500}}"
            };

            /// <summary>Another value of the same kind for each word that isn't an id or a name.</summary>
            private static readonly Dictionary<string, string> Swap = new Dictionary<string, string> { ["mix"] = "best", ["out"] = "home", ["misfit"] = "misfit and tier < 4", ["patrol"] = "stay", ["visit"] = "patrol", ["attack"] = "follow", ["defend"] = "visit", ["draw"] = "send_min" };

            /// <summary>Whatever is changed in an order, by one value, the line I read changes too: so nothing that is written is missing from it, however it is worded.</summary>
            private void NothingMissing()
            {
                var asked = new List<(string from, string path, string order)>();
                foreach (string order in Full)
                {
                    asked.Add((order, null, order));
                    JObject o = O(order);
                    foreach (JValue leaf in o.Descendants().OfType<JValue>())
                    {
                        string name = leaf.Path.Split('.').Last();
                        if (leaf.Path == "do" || name == "party" || leaf.Path.EndsWith("then.do", StringComparison.Ordinal)) continue;
                        var c = (JObject)o.DeepClone();
                        ((JValue)c.SelectToken(leaf.Path)).Value = leaf.Type == JTokenType.Boolean ? !(bool)leaf : leaf.Type == JTokenType.Integer ? (object)((long)leaf + (leaf.Path.StartsWith("composition", StringComparison.Ordinal) ? 20 : 1)) : leaf.Type == JTokenType.Float ? (object)((double)leaf + 0.5)
                                                                   : Swap.TryGetValue((string)leaf, out string w) ? w : (string)leaf + "_too";
                        asked.Add((order, leaf.Path, c.ToString(Newtonsoft.Json.Formatting.None)));
                        // troops, settings and options have names of their own as well
                        if (leaf.Parent is JProperty p && (leaf.Path.Contains("troops.") || leaf.Path.Contains("composition.")))
                        {
                            var d = (JObject)o.DeepClone();
                            var q = (JProperty)d.SelectToken(leaf.Path).Parent;
                            q.Replace(new JProperty(p.Name == "infantry" ? "ranged" : p.Name == "cavalry" ? "horse_archers" : p.Name + "_too", (long)leaf));
                            asked.Add((order, leaf.Path + " (its name)", d.ToString(Newtonsoft.Json.Formatting.None)));
                        }
                    }
                }
                List<string> lines = Listed(asked.Select(x => x.order).ToList());
                var whole = asked.Select((x, i) => (x, i)).Where(x => x.x.path == null).ToDictionary(x => x.x.from, x => lines[x.i]);
                foreach (string order in Full)
                {
                    var same = asked.Select((x, i) => (x.from, x.path, line: lines[i])).Where(x => x.from == order && x.path != null && x.line == whole[order]).Select(x => x.path).ToList();
                    int all = asked.Count(x => x.from == order && x.path != null);
                    _check(same.Count == 0 && !whole[order].Contains(NotUsed), "lieutenant.proposal-whole: " + Verb(order) + (O(order)["party"] is JToken party ? ", " + party : "") + ": each of the " + all + " things written in it changes the line when it is changed"
                           + (same.Count > 0 ? "; not so: " + string.Join(", ", same) : "") + " (" + whole[order] + ")");
                }
            }

            // ---------- when it is read ----------

            private const string Later = "{\"do\": \"wait_and_see\", \"at\": \"castle_far\"}";

            /// <summary>The list is made each time I read it, from what the game knows then.</summary>
            private void MadeWhenRead()
            {
                Answer(Say("What would you do?"), Proposes(Then(Goto("lord_girion"), Later)));
                Clock();
                string before = Lieutenant.ProposalWords();
                Background.Ask(() => OwnLibrary.For("player_k").Take(JObject.Parse(Tool("wait_and_see", true)), -1, "lieutenant", "chat-1.json", 112000, false).Status, 20000, out string _);
                string after = Lieutenant.ProposalWords();
                Lieutenant.Decline();
                Quiet();
                _check(before.Contains(Mark) && !after.Contains(Mark) && Missing(Plain(after), "wait and see", "castle far").Count == 0, "contract: the list is made each time it is read: an order kept meanwhile isn't unknown any more (" + before.Replace("\n", " / ") + "; then " + after.Replace("\n", " / ") + ")");
            }

            /// <summary>The first load of a session: my lieutenant's talk is brought back before its agent is set up.</summary>
            private void FirstLoad()
            {
                Keeps("ride_at_dawn");
                string[] orders =
                {
                    Then(Goto("lord_girion"), "{\"do\": \"ride_at_dawn\", \"at\": \"castle_far\"}"), Then(Gift("lord_girion", "lord_beorn", 60000), Unknown), "{\"lord\": \"lord_girion\", \"do\": \"gather\", \"at\": \"castle_mine\", \"lords\": [\"lord_beorn\"], \"wait_hours\": 500, \"mood\": \"angry\"}",
                    "{\"do\": \"garrison_plan\", \"at\": \"castle_mine\", \"set\": {\"max_size\": 1500}}", Gift("ruler", "lord_girion", 25000)
                };
                string fresh = Read(orders), campaign = Bridge.CampaignId;
                Bridge.CampaignId = "proposals-first-load";
                var none = new List<RealmAgent>();
                var all = new List<RealmAgent> { _agent, _enemys, _sameRealm };
                try
                {
                    string talk = Path.Combine(Paths.Data(Bridge.CampaignId), "lieutenant");
                    Directory.CreateDirectory(talk);
                    var line = new JObject { ["load"] = "LA", ["h"] = 10, ["k"] = "proposal", ["n"] = 5, ["t"] = "- as it was", ["say"] = "Shall I?", ["o"] = JArray.Parse("[" + string.Join(", ", orders) + "]") };
                    File.WriteAllLines(Path.Combine(talk, "chat.jsonl"), new[] { line.ToString(Newtonsoft.Json.Formatting.None) });
                    // as the game does it: where the library lies is known, the agents aren't there yet
                    Background.Ask(() => { Put(null, "_all", none, typeof(Agents)); OwnLibrary.Reset(); OwnLibrary.SetHomes(new Dictionary<string, string> { ["player_k"] = _agent.Config.ChannelDir }); return true; }, 20000, out bool _);
                    Lieutenant.Reset();
                    Lieutenant.Restore(new History { Load = "LB", Save = "a save", Found = "marked", Before = new List<HistoryStep> { new HistoryStep { Load = "LA", Until = 12.5 } } });
                    string early = Lieutenant.ProposalWords();
                    Background.Ask(() => { OwnLibrary.Reset(); Put(null, "_all", all, typeof(Agents)); return true; }, 20000, out bool _);
                    string words = Lieutenant.ProposalWords();
                    _check(!string.IsNullOrEmpty(early) && early.Split('\n').Length == orders.Length + 1, "contract: at the first load the proposal is there before the agents are (" + early.Replace("\n", " / ") + ")");
                    _check(words == fresh && !words.Split('\n')[1].Contains(Mark) && words.Contains("ride at dawn"), "lieutenant.proposal-whole: after the first load of a session, with the agents set up only behind it, I read the same list as before it, its own kept order known ("
                           + words.Replace("\n", " / ") + (words == fresh ? "" : "; before: " + fresh.Replace("\n", " / ")) + ")");
                    // and what I read is what is given
                    var given = new List<AgentChannel.AgentOrder>();
                    Lieutenant.GivenForTest = given.Add;
                    try { Lieutenant.Approve(); Clock(); } finally { Lieutenant.GivenForTest = null; }
                    Heard();
                    _check(given.Count == orders.Length && given.Count(x => (string)x.Then?["do"] == "ride_at_dawn") == 1 && given.Count(x => x.Then != null) == 1, "lieutenant.refused-next: approved then, it is given as the list said: its own order comes next, the unknown one doesn't (" + Shown(given) + ")");
                }
                finally
                {
                    Bridge.CampaignId = campaign;
                    Background.Ask(() => { OwnLibrary.SetHomes(null); OwnLibrary.Reset(); Put(null, "_all", all, typeof(Agents)); return true; }, 20000, out bool _);
                }
            }
        }
    }
}
