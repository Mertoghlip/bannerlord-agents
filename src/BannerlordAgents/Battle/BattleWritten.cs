using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    internal sealed class BattleSetting { public double Value, Min, Max; public string Says; }

    internal sealed class BattleRule
    {
        public Expr If;
        public string GoOn, End, Call;
        public List<KeyValuePair<string, Expr>> Remember = new List<KeyValuePair<string, Expr>>();
    }

    internal sealed class BattleStep
    {
        public string Name;
        /// <summary>The step's order as written, its "=" texts still in it; null: the formation goes on as it is.</summary>
        public JObject Order;
        public double Again;
        public List<BattleRule> Rules = new List<BattleRule>();
    }

    /// <summary>
    /// A written order (ontology/contracts/battle-runner.md): steps with rules, read against the field at each look, so that a formation can act between two answers of the agent.
    /// Read checks all of it before it ever runs: every word known, every step reachable and with a way on, every number within its limits. No game types.
    /// </summary>
    internal sealed class BattleWritten
    {
        internal const int StepsMost = 12, RulesMost = 40;

        public string Name, Does, Start;
        public List<string> Needs = new List<string>();
        public Dictionary<string, BattleSetting> Settings = new Dictionary<string, BattleSetting>(StringComparer.OrdinalIgnoreCase);
        public List<KeyValuePair<string, Expr>> Init = new List<KeyValuePair<string, Expr>>();
        public Dictionary<string, BattleStep> Steps = new Dictionary<string, BattleStep>(StringComparer.OrdinalIgnoreCase);
        /// <summary>It asks about arrows, shields and the like, which takes a look at every man.</summary>
        public bool LooksAtMen;
        /// <summary>Every name its expressions ask for.</summary>
        public readonly HashSet<string> Mentions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _ofOurs;
        private string _called;

        private static readonly string[] MenNames = { "running", "morale", "arrows", "shields", "spears", "javelins", "mounted" };
        internal static readonly HashSet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "place", "spot", "target", "whom", "seconds_there", "seconds", "seconds_in_step", "battle_seconds", "men", "had", "fallen", "fled", "running", "morale", "arrows", "shields", "spears", "javelins", "mounted",
            "width", "depth", "speed", "ahead", "beside", "from_place", "nearest", "nearest_distance", "in_contact", "enemies", "general_there", "infantry", "archers", "cavalry", "horse_archers", "done"
        };
        internal static readonly Dictionary<string, int> Functions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["men"] = 1, ["losses"] = 1, ["speed"] = 1, ["ahead"] = 1, ["beside"] = 1, ["kind"] = 1, ["gone"] = 1, ["distance"] = 1, ["coming"] = 1, ["nearest_of"] = 1, ["near"] = 2, ["not_behind"] = 2, ["min"] = 2, ["max"] = 2, ["abs"] = 1
        };

        /// <summary>What an order in a step may hold; formation and then have faults of their own.</summary>
        private static readonly HashSet<string> OrderParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "do", "at", "along", "edge", "face", "width", "shape", "shoot", "ride", "target", "whom", "side", "thing", "alone", "why", "formation", "then" };
        private static readonly Regex Word = new Regex("^[A-Za-z_][A-Za-z0-9_]*$"), Title = new Regex("^[\\p{L}0-9][\\p{L}0-9 -]{0,39}$"), Hole = new Regex("\\{([^{}]*)\\}");

        /// <summary>On my own side the ways to storm, to hold a side and to take one back are written orders themselves, and none runs inside another: a fault for each step that gives one.</summary>
        internal static IEnumerable<string> NotOnMySide(BattleWritten w)
            => Giving(w, "storm", "hold side", "take back").Select(s => "step \"" + s.Key + "\": \"" + s.Value + "\" can't stand in a written order; give it as an order of its own").ToList();

        /// <summary>The steps that give one of these orders: the step's name, and the order as it is written there.</summary>
        internal static List<KeyValuePair<string, string>> Giving(BattleWritten w, params string[] what)
            => w == null ? new List<KeyValuePair<string, string>>() : w.Steps.Values.Select(s => new KeyValuePair<string, string>(s.Name, s.Order?.GetValue("do", StringComparison.OrdinalIgnoreCase) is JToken d && d.Type == JTokenType.String ? ((string)d).Trim() : null))
                .Where(s => what.Any(w1 => BattleText.Same(w1, s.Value?.Replace('_', ' ')))).ToList();

        internal static BattleWritten Read(string json, out List<string> faults) => Read(json, out faults, false, null);
        /// <summary>name: the one it is given with, for a definition that doesn't say it itself (battle-written.name-beside).</summary>
        internal static BattleWritten Read(string json, out List<string> faults, string name) => Read(json, out faults, false, name);
        /// <summary>ours: one of our own, which may let its men help at the walls.</summary>
        internal static BattleWritten Read(string json, out List<string> faults, bool ours) => Read(json, out faults, ours, null);

        private static BattleWritten Read(string json, out List<string> faults, bool ours, string name)
        {
            var bad = new List<string>();
            faults = bad;
            var w = new BattleWritten { _ofOurs = ours, _called = string.IsNullOrWhiteSpace(name) ? null : name.Trim() };
            try
            {
                JObject o;
                try { using (var r = new JsonTextReader(new System.IO.StringReader(json ?? "")) { DateParseHandling = DateParseHandling.None }) o = JToken.ReadFrom(r) as JObject; }
                catch (JsonException) { o = null; }
                if (o == null) { bad.Add("the order is no JSON object"); return null; }
                w.Fill(o, bad);
            }
            catch (Exception e) { bad.Add("the order could not be read: " + e.Message); }
            return bad.Count == 0 ? w : null;
        }

        private void Fill(JObject o, List<string> bad)
        {
            foreach (JProperty p in o.Properties())
                if (!new[] { "name", "does", "needs", "settings", "init", "start", "steps" }.Contains(p.Name)) bad.Add("there is no part called \"" + p.Name + "\"");
            Name = Str(o["name"]) ?? _called;
            Does = Str(o["does"]);
            if (Name == null) bad.Add("the order has no name");
            else if (_called != null && !BattleText.Same(Name, _called)) bad.Add("it is given the name \"" + _called + "\", but its definition calls it \"" + Name + "\"");
            else if (!Title.IsMatch(Name)) bad.Add("the name \"" + Name + "\" may hold letters, digits, spaces and hyphens, 40 at most");
            if (o["needs"] != null)
            {
                if (!(o["needs"] is JArray needs)) bad.Add("\"needs\" is no list");
                else foreach (JToken n in needs) { string s = Str(n); if (s == "at" || s == "target" || s == "whom" || s == "side") Needs.Add(s); else bad.Add("an order can need at, target, whom or side, not \"" + (s ?? "?") + "\""); }
            }
            foreach (JProperty p in Part(o, "settings", bad))
            {
                if (!(p.Value is JObject so)) { bad.Add("the setting \"" + p.Name + "\" is no object with value, min and max"); continue; }
                foreach (JProperty x in so.Properties()) if (!new[] { "value", "min", "max", "says" }.Contains(x.Name)) bad.Add("the setting \"" + p.Name + "\": there is no part called \"" + x.Name + "\"");
                double? v = Num(p.Value["value"]), min = Num(p.Value["min"]), max = Num(p.Value["max"]);
                if (!Fresh(p.Name, bad)) continue;
                if (v == null || min == null || max == null) { bad.Add("the setting \"" + p.Name + "\" needs numbers for value, min and max"); continue; }
                if (min > max || v < min || v > max) { bad.Add("the setting \"" + p.Name + "\" lies outside its own limits"); continue; }
                Settings[p.Name] = new BattleSetting { Value = v.Value, Min = min.Value, Max = max.Value, Says = Str(p.Value["says"]) };
            }
            // what is remembered anywhere is a name everywhere
            var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JProperty p in Part(o, "init", bad)) if (Fresh(p.Name, bad)) kept.Add(p.Name);
            foreach (JProperty st in Part(o, "steps", bad))
                if (st.Value["rules"] is JArray rules)
                    foreach (JToken r in rules)
                        if ((r as JObject)?["remember"] is JObject m) foreach (JProperty p in m.Properties()) if (kept.Contains(p.Name) || Fresh(p.Name, bad)) kept.Add(p.Name);
            foreach (JProperty p in Part(o, "init", bad)) { Expr e = Parse(Str(p.Value), "init, " + p.Name, kept, bad); if (e != null) Init.Add(new KeyValuePair<string, Expr>(p.Name, e)); }
            int rulesIn = 0;
            foreach (JProperty p in Part(o, "steps", bad)) { BattleStep s = Step(p, kept, bad); Steps[p.Name] = s; rulesIn += s.Rules.Count; }
            if (Steps.Count == 0) { bad.Add("the order has no steps"); return; }
            if (Steps.Count > StepsMost) bad.Add("the order has " + Steps.Count + " steps, more than " + StepsMost);
            if (rulesIn > RulesMost) bad.Add("the order has " + rulesIn + " rules, more than " + RulesMost);
            Start = Str(o["start"]);
            if (Start == null || !Steps.ContainsKey(Start)) { bad.Add("\"start\" names no step" + (Start == null ? "" : ": \"" + Start + "\"")); return; }
            Ways(bad);
        }

        private BattleStep Step(JProperty p, HashSet<string> kept, List<string> bad)
        {
            string at = "step \"" + p.Name + "\"";
            var s = new BattleStep { Name = p.Name };
            if (!Word.IsMatch(p.Name)) bad.Add(at + ": a step's name is one word");
            if (!(p.Value is JObject o)) { bad.Add(at + " is no object"); return s; }
            foreach (JProperty x in o.Properties()) if (x.Name != "order" && x.Name != "rules" && x.Name != "again") bad.Add(at + ": there is no part called \"" + x.Name + "\"");
            if (o["again"] != null)
            {
                double? again = Num(o["again"]);
                if (again == null || again < 0.5 || again > 600) bad.Add(at + ": \"again\" is a number of seconds from 0.5 to 600"); else s.Again = again.Value;
            }
            if (o["order"] is JObject order)
            {
                s.Order = order;
                if (order["formation"] != null || order["then"] != null) bad.Add(at + ": an order in a step names no formation and carries no \"then\"");
                if (string.Equals(Str(order["do"]), "rules", StringComparison.OrdinalIgnoreCase)) bad.Add(at + ": \"rules\" can't stand in a step, a written order doesn't start another one");
                foreach (JProperty x in order.Properties()) if (!OrderParts.Contains(x.Name) && !(_ofOurs && x.Name == "help")) bad.Add(at + ": an order has no part called \"" + x.Name + "\"");
                var trial = (JObject)Filled(order, (text, field) =>
                {
                    Parse(text, at + ", " + field, kept, bad);
                    return field == "at" ? new JArray(0, 0) : field == "width" || field == "by" ? new JValue(20) : field == "face" ? (JToken)"enemy" : field == "shoot" || field == "alone" ? new JValue(true) : field == "side" ? (JToken)"left" : "x";
                });
                var faults = new List<string>();
                BattleAnswers.One(trial, at, faults);
                bad.AddRange(faults);
            }
            else if (o["order"] != null) bad.Add(at + ": \"order\" is no object");
            if (o["rules"] != null && !(o["rules"] is JArray)) bad.Add(at + ": \"rules\" is no list");
            foreach (JToken r in o["rules"] as JArray ?? new JArray())
            {
                string where = at + ", rule " + (s.Rules.Count + 1);
                var rule = new BattleRule();
                s.Rules.Add(rule);
                if (!(r is JObject ro)) { bad.Add(where + " is no object"); continue; }
                foreach (JProperty x in ro.Properties()) if (!new[] { "if", "go_on", "end", "call", "remember" }.Contains(x.Name)) bad.Add(where + ": there is no part called \"" + x.Name + "\"");
                rule.If = Parse(Str(ro["if"]), where, kept, bad);
                rule.GoOn = Str(ro["go_on"]);
                JToken end = ro["end"];
                if (end != null && !(end.Type == JTokenType.Boolean && !(bool)end)) rule.End = end.Type == JTokenType.Boolean ? "it is done" : Str(end) ?? "it is done";
                rule.Call = Str(ro["call"]);
                foreach (string words in new[] { rule.Call, rule.End }) if (words != null) foreach (Match m1 in Hole.Matches(words)) Parse(m1.Groups[1].Value, where + ", its words", kept, bad);
                if (ro["remember"] is JObject m) foreach (JProperty x in m.Properties()) { Expr e = Parse(Str(x.Value), where + ", " + x.Name, kept, bad); if (e != null) rule.Remember.Add(new KeyValuePair<string, Expr>(x.Name, e)); }
                else if (ro["remember"] != null) bad.Add(where + ": \"remember\" is no object");
                if (rule.GoOn != null && rule.End != null) bad.Add(where + " says both \"go_on\" and \"end\"");
                if (rule.GoOn == null && rule.End == null && rule.Call == null && rule.Remember.Count == 0) bad.Add(where + " does nothing");
            }
            return s;
        }

        /// <summary>Every step can be reached from the first one and has a rule that leads on or ends the order.</summary>
        private void Ways(List<string> bad)
        {
            foreach (BattleStep s in Steps.Values)
            {
                foreach (BattleRule r in s.Rules) if (r.GoOn != null && !Steps.ContainsKey(r.GoOn)) bad.Add("step \"" + s.Name + "\": there is no step called \"" + r.GoOn + "\"");
                if (!s.Rules.Any(r => r.GoOn != null || r.End != null)) bad.Add("step \"" + s.Name + "\" has no way on: no rule of it says \"go_on\" or \"end\"");
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Start };
            var next = new Queue<string>(seen);
            while (next.Count > 0) foreach (BattleRule r in Steps[next.Dequeue()].Rules) if (r.GoOn != null && Steps.ContainsKey(r.GoOn) && seen.Add(r.GoOn)) next.Enqueue(r.GoOn);
            foreach (string s in Steps.Keys.Where(k => !seen.Contains(k))) bad.Add("step \"" + s + "\" can't be reached from \"" + Start + "\"");
        }

        private Expr Parse(string text, string where, HashSet<string> kept, List<string> bad)
        {
            if (text == null) { bad.Add(where + ": there is no expression"); return null; }
            // a list that remembers itself twice over doubles at every look: the battle's orders need none
            if (text.IndexOfAny(new[] { '[', ']', '{', '}' }) >= 0) { bad.Add(where + ": there are no lists or tables here"); return null; }
            if (text.Length > 400) { bad.Add(where + ": an expression has 400 characters at most"); return null; }
            Expr e;
            try { e = Expr.Parse(text); }
            catch (FormatException x) { bad.Add(where + ": " + x.Message); return null; }
            e.Walk(n =>
            {
                Mentions.Add(n);
                if (!Names.Contains(n) && !BattleSiegeSides.Words.Contains(n) && !BattleSiegeSides.OrderWords.Contains(n) && !Settings.ContainsKey(n) && !kept.Contains(n)) bad.Add(where + ": there is nothing called \"" + n + "\"");
                if (MenNames.Contains(n, StringComparer.OrdinalIgnoreCase)) LooksAtMen = true;
            }, (f, n) =>
            {
                if (!Functions.TryGetValue(f, out int want) && !BattleSiegeSides.Functions.TryGetValue(f, out want)) bad.Add(where + ": there is no function called \"" + f + "\"");
                else if (n != want) bad.Add(where + ": " + f + " takes " + want + (want == 1 ? " value" : " values") + ", not " + n);
            });
            return e;
        }

        private bool Fresh(string name, List<string> bad)
        {
            // a function is only what stands before a bracket: its name can be a setting's too
            string no = !Word.IsMatch(name) ? "is no single word" : Names.Contains(name) || BattleSiegeSides.Words.Contains(name) || BattleSiegeSides.OrderWords.Contains(name) ? "already means something" : Settings.ContainsKey(name) ? "is a setting already" : null;
            if (no != null) bad.Add("the name \"" + name + "\" " + no);
            return no == null;
        }

        private static IEnumerable<JProperty> Part(JObject o, string name, List<string> bad)
        {
            if (o[name] == null) return new JProperty[0];
            if (o[name] is JObject p) return p.Properties();
            string line = "\"" + name + "\" is no object";
            if (!bad.Contains(line)) bad.Add(line);
            return new JProperty[0];
        }

        /// <summary>The order with each "=" text replaced by what fill makes of it.</summary>
        internal static JToken Filled(JToken t, Func<string, string, JToken> fill, string field = "")
        {
            if (t is JObject o)
            {
                var c = new JObject();
                foreach (JProperty p in o.Properties()) c[p.Name] = Filled(p.Value, fill, p.Name);
                return c;
            }
            if (t is JArray a) return new JArray(a.Select(x => Filled(x, fill, field == "at" || field == "face" ? "by" : field)));
            if (t.Type == JTokenType.String && ((string)t).StartsWith("=", StringComparison.Ordinal)) return fill(((string)t).Substring(1), field) ?? JValue.CreateNull();
            return t.DeepClone();
        }

        private static string Str(JToken t) => t == null || t is JContainer || t.Type == JTokenType.Null ? null : Convert.ToString(((JValue)t).Value, CultureInfo.InvariantCulture)?.Trim() is string s && s.Length > 0 ? s : null;
        private static double? Num(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) && !double.IsNaN((double)t) && !double.IsInfinity((double)t) ? (double)t : (double?)null;

        // ---------------------------------------------------------------- mine

        private static Dictionary<string, BattleWritten> _ours;
        private static readonly List<string> _faulty = new List<string>();
        /// <summary>What is wrong with an order of mine; none is offered that has a fault. Empty in every build that passed its checks.</summary>
        internal static IEnumerable<string> OurFaults { get { All(); return _faulty; } }

        internal static IEnumerable<string> OurNames => All().Keys;
        internal static BattleWritten Ours(string name) => name != null && All().TryGetValue(name.Trim(), out BattleWritten w) ? w : BattleSiegeOrders.Ours(name);

        private static Dictionary<string, BattleWritten> All()
        {
            if (_ours != null) return _ours;
            var d = new Dictionary<string, BattleWritten>(StringComparer.OrdinalIgnoreCase);
            foreach (string text in BattleOurOrders.Texts)
            {
                BattleWritten w = Read(text, out List<string> faults);
                if (w != null) d[w.Name] = w; else _faulty.Add(string.Join("; ", faults));
            }
            return _ours = d;
        }
    }
}
