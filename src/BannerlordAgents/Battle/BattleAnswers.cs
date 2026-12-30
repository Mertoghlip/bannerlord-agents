using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>A place as the agent names it: metres, the name of a thing, or a point beside one of its formations.</summary>
    internal sealed class BattleSpot
    {
        public double[] Point;
        public string Name;
        /// <summary>ahead of, behind, left of, right of (Where) a formation (Of), By metres.</summary>
        public string Where, Of;
        public double By;
        public override string ToString() => Point != null ? BattleText.At(Point) : Name ?? BattleText.N(By) + " m " + Where + " " + Of;
    }

    /// <summary>A facing: a direction in the army's own measure, or enemy, ahead, back.</summary>
    internal sealed class BattleFacing
    {
        public double[] Dir;
        public string Word;
        /// <summary>A place or a side of the castle the men look at; only for a line (contract battle-shaped, section 7).</summary>
        public string At;
        public override string ToString() => At != null ? "towards " + At : Word ?? BattleText.At(Dir);
    }

    internal sealed class BattleMove
    {
        public string From, To;
        /// <summary>Null: all of them.</summary>
        public int? Men;
        public List<string> Kind;
        /// <summary>True: the best trained first; false: the least; null: the rear ranks.</summary>
        public bool? Best;
        public string Said => (Men.HasValue ? Men + " men" + (Kind != null && Kind.Count > 0 ? " (" + string.Join(", ", Kind) + ")" : "") : "all men") + " from " + From + " to " + To;
    }

    internal sealed class BattlePlacing
    {
        public string Formation, Shape;
        /// <summary>Only from my lieutenant, before a siege of mine: an engine instead of a formation, set down at one of the places the game offers for them (BattleMachinePlaces).</summary>
        public string Machine;
        public BattleSpot At;
        public BattleFacing Face;
        public double? Width;
        public bool Fit;
        public string Said => Formation == null && BattleText.Same(Machine, "none") ? At + ": left empty" : (Formation ?? Machine) + ": placed at " + At;
    }

    internal sealed class BattleOrder
    {
        public string Formation, Do, Target, Whom, Side, Thing, Rules, Shape, Ride, Why;
        public BattleSpot At;
        /// <summary>The places a line leads by, in order (battle-shaped.as-points); one alone has a length of its own.</summary>
        public List<BattleSpot> Along;
        /// <summary>Of a line on a wall: "inner", over the yard, or "outer", over the field; null: the outer one.</summary>
        public string Edge;
        public BattleFacing Face;
        public double? Width;
        public bool Fit, Alone;
        public bool? Shoot;
        public Dictionary<string, double> Settings;
        public BattleOrder Then;
        /// <summary>Only in written orders of ours: while it stands, the men also push ladders off, throw stones and shut an open gate of the side they are at.</summary>
        public bool Help;
        /// <summary>What was ordered in the first place, when this order only carries it out (BattleSiegeOrders.Instead).</summary>
        public string Called;

        /// <summary>In words, as the agent hears of it again.</summary>
        public string Said => (Formation == null ? "" : Formation + ": ") + Words;
        internal string Words
        {
            get
            {
                if (Called != null) return Called;
                string s = Do == "rules" ? "rules \"" + Rules + "\"" : Do;
                if (Do == "shape") s = "shape along " + string.Join(", ", Along ?? new List<BattleSpot>()) + (Edge == null ? "" : ", " + Edge + " edge");
                else if (Do == "go") s += " to " + At;
                else if (Do == "shoot from") s += " " + At;
                else if (Target != null) s += " " + Target;
                else if (Whom != null) s += " " + Whom;
                else if (Side != null) s += " " + Side;
                else if (Thing != null) s += " " + Thing;
                if (Fit) s += ", as wide as the place"; else if (Width.HasValue) s += ", " + BattleText.N(Width.Value) + " m wide";
                if (Shape != null) s += ", " + Shape;
                if (Shoot == false) s += ", not shooting";
                return s;
            }
        }
    }

    /// <summary>What an engine of its own shall aim at (sieges). Hold: without shooting. Free: the game chooses again.</summary>
    internal sealed class BattleEngineOrder
    {
        public string Engine;
        public BattleSpot At;
        public bool Hold, Free;
        public string Said => Engine + ": " + (Free ? "free to choose" : At == null ? "hold its fire" : (Hold ? "aim, without shooting, at " : "aim at ") + At);
    }

    internal sealed class BattleAnswer
    {
        public List<BattleMove> Men = new List<BattleMove>();
        public List<BattlePlacing> Place = new List<BattlePlacing>();
        public List<BattleOrder> Orders = new List<BattleOrder>();
        /// <summary>A line for each thing that could not be read. The rest still counts.</summary>
        public List<string> Faults = new List<string>();
        public string Note;
        public List<BattleEngineOrder> Engines = new List<BattleEngineOrder>();
        /// <summary>Written orders of its own, new or changed: the name and the definition as text.</summary>
        public List<KeyValuePair<string, string>> Write = new List<KeyValuePair<string, string>>();
        // only from my lieutenant (contract battle-lieutenant): formations given to it and back to me, whether my words named my guards, and what I want to be told of
        public List<string> Take = new List<string>(), GiveBack = new List<string>();
        public bool Guards;
        /// <summary>Written orders I told it to remember, by name.</summary>
        public List<string> Keep = new List<string>();
        public List<BattleTell> Tell = new List<BattleTell>();
        /// <summary>As the attacker: what it waits for before it attacks, and how long (contract battle-attack, section 4). Null without.</summary>
        public BattleWaits Waits;
        /// <summary>The wake it answers; -1: none.</summary>
        internal int Wake = -1;
        /// <summary>Why it goes against the word of its realm's agent (contract battle-word, section 6). It gives no order. Null without.</summary>
        public string AgainstWord;
        /// <summary>There was something in it, orders or not.</summary>
        internal bool Asks => Leads || Engines.Count + Write.Count > 0 || Note != null || Waits != null;
        /// <summary>It says something to do: with it the agent leads.</summary>
        public bool Leads => Men.Count + Place.Count + Orders.Count > 0;
    }

    /// <summary>Reads what the agent wrote (ontology/contracts/battle-talk.md, "An answer"). Never throws: what can't be read is a fault, and the rest counts.</summary>
    internal static class BattleAnswers
    {
        internal const int LongestChain = 5;
        /// <summary>So many places at most make a line.</summary>
        internal const int LongestLine = 12;
        /// <summary>The two spacings of a drawn line.</summary>
        internal static readonly string[] Spacings = { "shield wall", "line" };
        private static readonly string[] Edges = { "inner", "outer" };
        internal static readonly string[] Shapes = { "line", "shield wall", "loose", "circle", "square", "wedge", "column", "scattered" };
        internal static readonly string[] Kinds = { "shield", "spear", "javelins", "bow", "mounted", "foot" };
        private static readonly string[] Rides = { "mount", "dismount", "free" }, FaceWords = { "enemy", "ahead", "back" }, Besides = { "ahead of", "behind", "left of", "right of" };
        internal static readonly string[] Sides = { "left", "middle", "right", "gate" };
        /// <summary>Each thing to do, and what it needs.</summary>
        internal static readonly Dictionary<string, string> Needs = new Dictionary<string, string>
        {
            ["go"] = "at", ["charge"] = null, ["advance"] = null, ["fall back"] = null, ["follow"] = "whom", ["stop"] = null, ["retreat"] = null,
            ["storm"] = "side", ["hold side"] = "side", ["take back"] = "side", ["shoot from"] = "at", ["strike"] = "thing", ["work"] = "thing", ["leave"] = "thing", ["rules"] = "order", ["shape"] = "along"
        };

        internal static BattleAnswer Read(string json) => Read(json, false);

        /// <summary>mine: it comes from my own lieutenant, who has a few fields more.</summary>
        internal static BattleAnswer Read(string json, bool mine)
        {
            var a = new BattleAnswer();
            try
            {
                JObject o;
                try
                {
                    using (var r = new JsonTextReader(new System.IO.StringReader(json ?? "")) { DateParseHandling = DateParseHandling.None }) o = JToken.ReadFrom(r) as JObject;
                }
                catch (JsonException) { o = null; }
                if (o == null) { a.Faults.Add("the answer is no JSON object"); return a; }
                a.Note = Text(Field(o, "note"));
                if (mine) Mine(o, a);
                else
                {
                    if (Field(o, "waits") is JToken w8) Guard(a, "waits", () => Wait(w8, a));
                    a.AgainstWord = Text(Field(o, "against_word"));
                }
                foreach (JObject w in Rows(o, "write", a))
                {
                    string name = Text(Field(w, "name"));
                    if (name == null || !(Field(w, "definition") is JObject d)) { a.Faults.Add("a written order needs \"name\" and \"definition\""); continue; }
                    a.Write.Add(new KeyValuePair<string, string>(name, d.ToString(Formatting.None)));
                }
                foreach (JObject m in Rows(o, "men", a)) Guard(a, "men", () => { BattleMove x = Move(m, a); if (x != null) a.Men.Add(x); });
                foreach (JObject p in Rows(o, "place", a)) Guard(a, "place", () => { BattlePlacing x = Text(Field(p, "machine")) != null ? Engine(p, a, mine) : Placing(p, a); if (x != null) a.Place.Add(x); });
                foreach (JObject e in Rows(o, "engines", a)) Guard(a, "engines", () =>
                {
                    string engine = Field(e, "engine")?.Type == JTokenType.String ? Text(Field(e, "engine")) : null;
                    if (engine == null) { a.Faults.Add("an order for an engine doesn't name it"); return; }
                    JToken aim = Field(e, "aim");
                    var x = new BattleEngineOrder { Engine = engine, Hold = Yes(Field(e, "hold")) == true, Free = Yes(Field(e, "free")) == true, At = Spot(aim) };
                    foreach (string yes in new[] { "hold", "free" }) if (Field(e, yes) != null && Yes(Field(e, yes)) == null) a.Faults.Add(engine + ": \"" + yes + "\" is true or false");
                    if (aim != null && x.At == null) { a.Faults.Add(engine + ": what it shall aim at can't be read"); return; }
                    if (aim == null && !x.Hold && !x.Free) { a.Faults.Add(engine + ": it needs \"aim\", \"hold\" or \"free\""); return; }
                    a.Engines.Add(x);
                });
                foreach (JObject d in Rows(o, "orders", a)) Guard(a, "orders", () =>
                {
                    string who = Text(Field(d, "formation"));
                    if (who == null) { a.Faults.Add("an order names no formation"); return; }
                    BattleOrder x = Order(d, who, a, 1);
                    if (x == null) return;
                    x.Formation = who;
                    if (mine) BattleUnused.Unread(d, x, a.Faults);
                    for (BattleOrder y = x; y != null; y = y.Then) y.Help = false;   // only our own written orders let men help at the walls
                    a.Orders.Add(x);
                });
            }
            catch (Exception e) { a.Faults.Add("the answer could not be read: " + e.Message); }
            return a;
        }

        /// <summary>A wait with one half missing is kept, so that the agent is told what it needs; one that can't be read is a fault.</summary>
        private static void Wait(JToken t, BattleAnswer a)
        {
            JToken s = t is JObject w ? Field(w, "seconds") : null;
            double? n = s == null ? 0 : Number(s);
            if (!(t is JObject o) || n == null) { a.Faults.Add("\"waits\" needs \"for\" and \"seconds\", a number"); return; }
            a.Waits = new BattleWaits { For = Text(Field(o, "for")), Seconds = n.Value };
        }

        private static void Mine(JObject o, BattleAnswer a)
        {
            a.Take = Texts(o, "take", a);
            a.GiveBack = Texts(o, "give_back", a);
            a.Keep = Texts(o, "keep", a);
            a.Guards = Yes(Field(o, "guards")) == true;
            foreach (JObject t in Rows(o, "tell", a))
            {
                BattleTell x = BattleWatch.Read(t, out string fault);
                if (x == null) a.Faults.Add(fault); else a.Tell.Add(x);
            }
        }

        private static List<string> Texts(JObject o, string name, BattleAnswer a)
        {
            var l = new List<string>();
            JToken t = Field(o, name);
            foreach (JToken x in t is JArray many ? many.ToList() : t == null ? new List<JToken>() : new List<JToken> { t })
                if (x.Type == JTokenType.String && Text(x) != null) l.Add(Text(x));
                else a.Faults.Add("a line of \"" + name + "\" holds no name");
            return l;
        }

        private static void Guard(BattleAnswer a, string part, Action read)
        {
            try { read(); }
            catch (Exception e) { a.Faults.Add("a line of \"" + part + "\" could not be read: " + e.Message); }
        }

        private static JToken Field(JObject o, string name) => o.TryGetValue(name, StringComparison.OrdinalIgnoreCase, out JToken t) && t.Type != JTokenType.Null ? t : null;

        private static IEnumerable<JObject> Rows(JObject o, string name, BattleAnswer a)
        {
            JToken t = Field(o, name);
            if (t == null) yield break;
            if (t is JObject one) { yield return one; yield break; }
            if (!(t is JArray list)) { a.Faults.Add("\"" + name + "\" is no list"); yield break; }
            foreach (JToken x in list)
                if (x is JObject row) yield return row;
                else a.Faults.Add("a line of \"" + name + "\" is no object");
        }

        private static string Text(JToken t)
        {
            if (t == null || t is JContainer) return null;
            string s = Convert.ToString(((JValue)t).Value, CultureInfo.InvariantCulture)?.Trim();
            return string.IsNullOrEmpty(s) ? null : s;
        }

        private static double? Number(JToken t)
        {
            if (t == null || t is JContainer) return null;
            object v = ((JValue)t).Value;
            if (v is string s) return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && Finite(d) ? d : (double?)null;
            if (v is bool || v == null) return null;
            try { double d = Convert.ToDouble(v, CultureInfo.InvariantCulture); return Finite(d) ? d : (double?)null; }
            catch (Exception e) when (e is FormatException || e is InvalidCastException || e is OverflowException) { return null; }
        }

        private static bool Finite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);

        private static bool? Yes(JToken t)
        {
            if (t == null) return null;
            if (t.Type == JTokenType.Boolean) return (bool)t;
            string s = Text(t);
            return Is(s, "true") || Is(s, "yes") ? true : Is(s, "false") || Is(s, "no") ? false : (bool?)null;
        }

        private static bool Is(string a, string b) => BattleText.Same(a, b);
        private static string OneOf(string s, string[] words) => s == null ? null : words.FirstOrDefault(w => Is(w, s.Replace('_', ' ')));

        private static double[] Pair(JToken t)
        {
            if (!(t is JArray a) || a.Count != 2) return null;
            double? x = Number(a[0]), y = Number(a[1]);
            return x.HasValue && y.HasValue ? new[] { x.Value, y.Value } : null;
        }

        private static BattleSpot Spot(JToken t)
        {
            if (t == null) return null;
            double[] p = Pair(t);
            if (p != null) return new BattleSpot { Point = p };
            // worked out by a rule from where a formation stands: the point, and whose height it has
            if (t is JArray by3 && by3.Count == 3 && by3[2].Type == JTokenType.String && Pair(new JArray(by3[0], by3[1])) is double[] q) return new BattleSpot { Point = q, Of = Text(by3[2]) };
            if (t is JObject o)
            {
                foreach (string b in Besides)
                {
                    string f = Text(Field(o, b)) ?? Text(Field(o, b.Replace(' ', '_')));
                    if (f == null) continue;
                    JToken by = Field(o, "by");
                    double? m = by == null ? 20 : Number(by);
                    return m.HasValue ? new BattleSpot { Where = b, Of = f, By = Math.Abs(m.Value) } : null;
                }
                return null;
            }
            string s = t.Type == JTokenType.String ? Text(t) : null;
            return s == null ? null : new BattleSpot { Name = s };
        }

        /// <summary>The places of a line. One that can't be read spoils the whole: the line would run somewhere else. Null: it was a fault.</summary>
        private static List<BattleSpot> Along(JToken t, string who, BattleAnswer a)
        {
            // one place may stand without the list; [40, -10] is one point and not two places
            List<JToken> rows = t == null ? new List<JToken>() : t is JArray many && Pair(t) == null ? many.ToList() : new List<JToken> { t };
            if (rows.Count == 0) { a.Faults.Add(who + ": \"shape\" needs \"along\", the places its front leads by"); return null; }
            if (rows.Count > LongestLine) { a.Faults.Add(who + ": a line leads by " + LongestLine + " places at most"); return null; }
            var l = new List<BattleSpot>();
            foreach (JToken x in rows)
            {
                BattleSpot s = Spot(x);
                if (s == null) { a.Faults.Add(who + ": place " + (l.Count + 1) + " of its line can't be read"); return null; }
                l.Add(s);
            }
            if (l.Count == 1 && l[0].Name == null) { a.Faults.Add(who + ": one point is no line; name a wall, a tower or a gate, or give two points"); return null; }
            return l;
        }

        private static BattleFacing Face(JObject o, string who, BattleAnswer a)
        {
            JToken t = Field(o, "face");
            BattleFacing f = Facing(t);
            // a line's men may look at a place, a side or a formation; whether there is one of that name BattleCheck says
            if (f == null && t?.Type == JTokenType.String && Is(Text(Field(o, "do")), "shape") && Text(t) is string at) f = new BattleFacing { At = at };
            if (t != null && f == null) a.Faults.Add((who ?? "an order") + ": the facing can't be read");
            return f;
        }

        private static BattleFacing Facing(JToken t)
        {
            if (t == null) return null;
            double[] p = Pair(t);
            if (p != null)
            {
                double l = Math.Sqrt(p[0] * p[0] + p[1] * p[1]);
                return l < 1e-6 ? null : new BattleFacing { Dir = new[] { p[0] / l, p[1] / l } };
            }
            string w = OneOf(Text(t), FaceWords);
            return w == null ? null : new BattleFacing { Word = w };
        }

        private static BattleMove Move(JObject o, BattleAnswer a)
        {
            string from = Text(Field(o, "from")), to = Text(Field(o, "to"));
            if (from == null || to == null) { a.Faults.Add("a move of men needs \"from\" and \"to\""); return null; }
            var m = new BattleMove { From = from, To = to, Best = Yes(Field(o, "best")) };
            JToken men = Field(o, "men");
            if (men != null)
            {
                double? n = Number(men);
                if (n.HasValue)
                {
                    if (n.Value < 1) { a.Faults.Add("men from " + from + " to " + to + ": the number is under one"); return null; }
                    m.Men = (int)Math.Min(100000, Math.Round(n.Value));
                }
                else if (!Is(Text(men), "all")) { a.Faults.Add("men from " + from + " to " + to + ": \"men\" is no number"); return null; }
            }
            JToken kind = Field(o, "kind");
            if (kind != null)
            {
                m.Kind = new List<string>();
                foreach (JToken k in kind is JArray list ? list.ToList() : new List<JToken> { kind })
                {
                    string w = OneOf(Text(k), Kinds);
                    if (w == null) { a.Faults.Add("men from " + from + " to " + to + ": there is no kind of men called \"" + (Text(k) ?? "?") + "\""); return null; }
                    if (!m.Kind.Contains(w)) m.Kind.Add(w);
                }
            }
            return m;
        }

        /// <summary>An engine to one of the places for engines, by that place's name.</summary>
        private static BattlePlacing Engine(JObject o, BattleAnswer a, bool mine)
        {
            string machine = Text(Field(o, "machine"));
            if (!mine) { a.Faults.Add(machine + ": the game chooses where your engines stand"); return null; }
            if (Text(Field(o, "formation")) != null) { a.Faults.Add("a placing names a formation or a machine, not both"); return null; }
            var p = new BattlePlacing { Machine = machine, At = Spot(Field(o, "at")) };
            if (p.At?.Name != null) return p;
            a.Faults.Add(machine + ": an engine is placed at one of the places for engines, by its name");
            return null;
        }

        private static BattlePlacing Placing(JObject o, BattleAnswer a)
        {
            string who = Text(Field(o, "formation"));
            if (who == null) { a.Faults.Add("a placing names no formation"); return null; }
            var p = new BattlePlacing { Formation = who, At = Spot(Field(o, "at")), Face = Face(o, who, a) };
            if (p.At == null) { a.Faults.Add(who + ": the placing has no \"at\""); return null; }
            Wide(o, who, a, out p.Width, out p.Fit);
            p.Shape = Shape(o, who, a);
            return p;
        }

        private static void Wide(JObject o, string who, BattleAnswer a, out double? width, out bool fit)
        {
            width = null; fit = false;
            JToken w = Field(o, "width");
            if (w == null) return;
            if (Is(Text(w), "fit")) { fit = true; return; }
            width = Number(w);
            if (width == null) a.Faults.Add((who ?? "an order") + ": the width is no number");
        }

        private static string Shape(JObject o, string who, BattleAnswer a)
        {
            JToken t = Field(o, "shape");
            if (t is JContainer) { a.Faults.Add((who ?? "an order") + ": \"shape\" can't be read: it is one word, such as \"line\""); return null; }
            string said = Text(t);
            if (said == null) return null;
            string s = OneOf(said, Shapes);
            if (s == null) a.Faults.Add((who ?? "an order") + ": there is no shape called \"" + said + "\"");
            return s;
        }

        /// <summary>One order by itself, as a written order's step holds it; faults: what couldn't be read.</summary>
        internal static BattleOrder One(JObject o, string who, List<string> faults)
        {
            var a = new BattleAnswer();
            BattleOrder d = Order(o, who, a, 1);
            if (d != null) d.Formation = who;
            faults?.AddRange(a.Faults);
            return d;
        }

        private static BattleOrder Order(JObject o, string who, BattleAnswer a, int depth)
        {
            string said = Text(Field(o, "do")), what = said == null ? null : Needs.Keys.FirstOrDefault(k => Is(k, said.Replace('_', ' ')));
            if (what == null) { a.Faults.Add(who + ": " + (said == null ? "the order says nothing to do" : "there is no order called \"" + said + "\"")); return null; }
            var d = new BattleOrder
            {
                Do = what, Target = Text(Field(o, "target")), Whom = Text(Field(o, "whom")), Thing = Text(Field(o, "thing")), Rules = Text(Field(o, "order")), Why = Text(Field(o, "why")),
                At = Spot(Field(o, "at")), Face = Face(o, who, a), Shoot = Yes(Field(o, "shoot")), Alone = Yes(Field(o, "alone")) == true,
                Ride = OneOf(Text(Field(o, "ride")), Rides), Help = Yes(Field(o, "help")) == true
            };
            if (Field(o, "ride") != null && d.Ride == null) a.Faults.Add(who + ": \"ride\" is mount, dismount or free");
            if (Field(o, "shoot") != null && d.Shoot == null) a.Faults.Add(who + ": \"shoot\" is true or false");
            string side = Text(Field(o, "side"));
            d.Side = OneOf(side, Sides);
            Wide(o, who, a, out d.Width, out d.Fit);
            d.Shape = Shape(o, who, a);
            if (what == "shape")
            {
                d.Along = Along(Field(o, "along"), who, a);
                if (d.Along == null) return null;
                if (d.Shape != null && !Spacings.Contains(d.Shape)) { a.Faults.Add(who + ": a line stands as a shield wall or as a line, not as \"" + d.Shape + "\""); d.Shape = null; }
                if (d.Fit) { a.Faults.Add(who + ": \"width\" of a line is metres"); d.Fit = false; }
                JToken edge = Field(o, "edge");
                d.Edge = OneOf(Text(edge), Edges);
                if (edge != null && d.Edge == null) a.Faults.Add(who + ": \"edge\" is inner or outer");
            }
            string need = Needs[what];
            bool has = need == null || need == "along" || (need == "at" ? d.At != null : need == "whom" ? d.Whom != null : need == "side" ? d.Side != null : need == "thing" ? d.Thing != null : d.Rules != null);
            if (what == "shoot from" && has && d.At.Name == null) { a.Faults.Add(who + ": \"shoot from\" needs the name of a place"); return null; }
            if (!has)
            {
                a.Faults.Add(who + ": \"" + what + "\" needs \"" + need + "\"" + (need == "side" ? " (left, middle, right or gate)" : ""));
                return null;
            }
            if (Field(o, "settings") is JObject set)
            {
                d.Settings = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (JProperty p in set.Properties())
                {
                    double? v = Number(p.Value);
                    if (v.HasValue) d.Settings[p.Name] = v.Value;
                    else a.Faults.Add(who + ": the setting \"" + p.Name + "\" is no number");
                }
            }
            if (Field(o, "then") is JToken then)
            {
                if (depth >= LongestChain) a.Faults.Add(who + ": more than " + LongestChain + " orders follow one another; the rest is left out");
                else if (then is JObject next) d.Then = Order(next, who, a, depth + 1);
                else a.Faults.Add(who + ": \"then\" is no order");
            }
            return d;
        }
    }

    /// <summary>Whether something can be done now. Null when it can, else why not, in words for the agent.</summary>
    internal static class BattleCheck
    {
        internal const double Narrowest = 1, Widest = 1000;

        internal static string Order(BattleOrder o, BattleMoment now, BattleGround ground)
        {
            string who = Own(o.Formation, now);
            if (who != null) return who;
            if (o.Target != null)
            {
                BattleFormation t = now.TheirsBy(o.Target);
                if (BattleMoment.Gone(t)) return "there is no formation of theirs called \"" + o.Target + "\" on the field";
            }
            if (o.Whom != null && !BattleText.Same(o.Whom, "general"))
            {
                BattleFormation c = now.OwnBy(o.Whom);
                if (BattleMoment.Gone(c)) return "there is no formation called \"" + o.Whom + "\" to follow";
                if (BattleText.Same(o.Whom, o.Formation)) return o.Formation + " can't follow itself";
            }
            if (o.Whom != null && BattleText.Same(o.Whom, "general") && now.General == null) return "the general is not on the field";
            if (o.Side != null)
            {
                if (ground == null || !ground.Siege) return "this is no siege: there is no side \"" + o.Side + "\"";
                if (ground.Things?.Any(t => BattleText.Same(t.Side, ground.SideOf(o.Side))) != true) return "the castle has no side \"" + o.Side + "\"";
            }
            else if (o.Do == "storm" || o.Do == "hold side" || o.Do == "take back") return "it names no side";
            if (o.Thing != null && (ground?.Siege != true || ground.By(o.Thing) == null)) return "there is nothing called \"" + o.Thing + "\" here";
            if (o.Do == "shoot from" && o.At?.Name != null && ground?.By(o.At.Name) is BattleThing from && from.Kind != "post" && from.Kind != "place") return "men shoot from a post or a place, and " + o.At.Name + " is neither";
            if (o.Fit && !((ground?.By(o.At?.Name)?.Width ?? -1) > 0)) return "\"fit\" needs a named place whose width is known, and that of " + (o.At == null ? "the place" : o.At.ToString()) + " isn't";
            foreach (BattleSpot s in o.Along ?? new List<BattleSpot>()) if (Spot(s, now, ground) is string no) return no;
            return Looks(o.Face?.At, now, ground) ?? Spot(o.At, now, ground) ?? Width(o.Width);
        }

        /// <summary>
        /// What the men of a line shall look at by its name: a place, a side of the castle, or a formation whose place whoever asks may know. A formation of theirs that can't be seen is as
        /// unknown as a name nobody has: else the answer would tell that it is there (battle-shaped.face-known).
        /// </summary>
        private static string Looks(string name, BattleMoment now, BattleGround ground)
        {
            if (name == null || ground != null && (Known(name, ground) || ground.Siege && IsSide(name) && ground.Things?.Any(t => BattleText.Same(t.Side, ground.SideOf(name))) == true)) return null;
            BattleFormation f = now.OwnBy(name) ?? now.TheirsBy(name);
            return BattleMoment.Gone(f) ? "there is nothing called \"" + name + "\" here to look at" : f.At == null ? "it is not known where " + name + " stands" : null;
        }

        /// <summary>A side of the castle by its word: left, middle, right, or gate for the one the gate is on.</summary>
        internal static bool IsSide(string name) => BattleAnswers.Sides.Any(s => BattleText.Same(s, name));

        /// <summary>An order for an engine of its own. Whose a gate, ram or tower is the ground doesn't say: the castle's part asks that once more.</summary>
        internal static string Engine(BattleEngineOrder o, BattleMoment now, BattleGround ground)
        {
            if (ground == null || !ground.Siege) return "this is no siege: there is no engine \"" + o.Engine + "\"";
            BattleThing e = ground.By(o.Engine);
            if (e == null || e.Kind != "engine") return "there is no engine called \"" + o.Engine + "\"";
            if (Mine(e.Name)) return o.Engine + " is none of yours";
            if (Broken(e)) return o.Engine + " is " + e.State;
            if (o.Free || (o.At == null && o.Hold)) return null;
            if (o.At == null) return o.Engine + " is told nothing to aim at";
            if (o.At.Name == null || now.TheirsBy(o.At.Name) != null) return o.At.Name == null ? Spot(o.At, now, ground) : BattleMoment.Gone(now.TheirsBy(o.At.Name)) ? "there is no man left in " + o.At.Name : null;
            if (now.OwnBy(o.At.Name) != null) return o.At.Name + " is your own";
            BattleThing at = ground.By(o.At.Name);
            if (at == null) return Spot(o.At, now, ground);
            if (at.Kind == "engine" && !Mine(at.Name)) return o.At.Name + " is your own";
            return Broken(at) ? o.At.Name + " is " + at.State : null;
        }

        private static bool Mine(string name) => name != null && name.Trim().StartsWith("their ", StringComparison.OrdinalIgnoreCase);
        private static bool Broken(BattleThing t) => t.State != null && (t.State.StartsWith("destroyed", StringComparison.OrdinalIgnoreCase) || t.State.StartsWith("out of use", StringComparison.OrdinalIgnoreCase));

        internal static string Move(BattleMove m, BattleMoment now, int freeFormations)
        {
            string who = Own(m.From, now);
            if (who != null) return who;
            if (BattleText.Same(m.From, m.To)) return "the men are in " + m.From + " already";
            if (BattleText.Same(m.To, "general")) return "the general's formation takes no men";
            if (now.TheirsBy(m.To) != null || m.To.Trim().StartsWith("their ", StringComparison.OrdinalIgnoreCase)) return m.To + " is none of yours";
            BattleFormation to = now.OwnBy(m.To);
            if (BattleMoment.Gone(to) && freeFormations <= 0) return "all eight formations are in use, so \"" + m.To + "\" can't be made";
            return null;
        }

        internal static string Placing(BattlePlacing p, BattleMoment now) => Own(p.Formation, now) ?? Spot(p.At, now, null, true) ?? Width(p.Width);

        private static string Own(string name, BattleMoment now)
        {
            BattleFormation f = name == null ? null : now.OwnBy(name);
            return BattleMoment.Gone(f) ? "there is no formation called \"" + name + "\" with men in it" : null;
        }

        private static string Width(double? w) => w.HasValue && (w.Value < Narrowest || w.Value > Widest) ? "a width of " + BattleText.N(w.Value) + " m can't be stood in" : null;

        /// <summary>placing: a place named while men are set down is looked up in the game's part, which knows the ground.</summary>
        private static string Spot(BattleSpot at, BattleMoment now, BattleGround ground, bool placing = false)
        {
            if (at == null) return null;
            if (at.Where != null)
            {
                BattleFormation f = now.OwnBy(at.Of) ?? now.TheirsBy(at.Of);
                return BattleMoment.Gone(f) ? "there is no formation called \"" + at.Of + "\" to stand beside" : f.At == null ? "it is not known where " + at.Of + " stands" : null;
            }
            if (at.Name != null) return !placing && (ground == null || !Known(at.Name, ground)) ? "there is no place called \"" + at.Name + "\" here" : null;
            if (ground?.Edge == null) return null;
            double[] m = ground.ToMap(at.Point);
            return Inside(ground.Edge, m[0], m[1]) ? null : BattleText.At(at.Point) + " lies outside the field";
        }

        /// <summary>A name men can be sent to. On an open field a castle's things are scenery, and only places count.</summary>
        private static bool Known(string name, BattleGround ground)
        {
            BattleThing t = ground.By(name);
            return ground.Siege ? t != null : t?.Kind == "place";
        }

        /// <summary>Whether a point of the map lies inside the field's edge; true when the edge isn't known.</summary>
        internal static bool Inside(IList<double> edge, double x, double y)
        {
            if (edge == null || edge.Count < 6) return true;
            bool inside = false;
            for (int i = 0, n = edge.Count / 2, j = n - 1; i < n; j = i++)
            {
                double xi = edge[2 * i], yi = edge[2 * i + 1], xj = edge[2 * j], yj = edge[2 * j + 1];
                if (yi > y != yj > y && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
            }
            return inside;
        }
    }
}
