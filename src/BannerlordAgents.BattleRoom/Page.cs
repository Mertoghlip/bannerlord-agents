using System.Text;
using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// The agent's message in words: what woke it, what became of its last answer, what changed, and the field as it is now. Everything an order can depend on stands here; the
    /// picture comes on top of it.
    /// </summary>
    internal static class Page
    {
        /// <summary>What a message is made of besides the wake itself.</summary>
        internal sealed class Extra
        {
            /// <summary>The conversation begins with this message: it is told who fights and what it has written down before.</summary>
            public bool First;
            public string Memory, Plan;
            /// <summary>In a conversation that begins in the middle of a battle: what it noted in its answers so far.</summary>
            public List<string> Notes = new List<string>();
            /// <summary>And the written orders it made in this battle, each whole: its folder gets them only after it.</summary>
            public List<string> Written = new List<string>();
            /// <summary>Wakes it never answered, with their numbers: what they told is told now.</summary>
            public List<KeyValuePair<int, JObject>> Missed = new List<KeyValuePair<int, JObject>>();
            public FieldMap Map;
            public bool Picture;
        }

        internal static string Compose(Battle b, int n, JObject wake, Extra x)
        {
            var sb = new StringBuilder();
            string kind = Js.Str(wake["kind"]) ?? "event", asks = Js.Str(wake["asks"]) ?? "orders";
            double t = Js.Num(wake["t"]);
            if (x.First && !string.IsNullOrWhiteSpace(x.Memory)) sb.Append(x.Memory.Trim()).Append("\n\n");
            sb.Append("WAKE ").Append(n).Append(kind == "opening" ? ": a battle opens" : kind == "field" ? ": both armies stand on the field, the fight has not begun" : kind == "fight" ? ": the fight begins"
                : double.IsNaN(t) ? "" : ", " + Js.N(t) + " s into the battle").Append('\n');
            List<string> why = Js.Lines(wake["why"]);
            if (why.Count > 0) sb.Append("Why: ").Append(string.Join("; ", why)).Append('\n');
            if (x.First) Lines(sb, "YOUR OWN NOTES FROM THIS BATTLE SO FAR", x.Notes);
            if (x.First) Lines(sb, "WRITTEN ORDERS YOU MADE IN THIS BATTLE; THEY CAN BE USED", x.Written);
            foreach (KeyValuePair<int, JObject> m in x.Missed) Missed(sb, m.Key, m.Value);
            Lines(sb, "WHAT BECAME OF YOUR LAST ANSWER", Js.Lines(wake["last"]));
            Lines(sb, "WHAT HAS CHANGED SINCE THE LAST WAKE", Js.Lines(wake["changes"]));

            if (kind == "opening" || (x.First && b.About.Count > 0)) About(sb, b, x.Plan);
            else Sent(sb, b.Fresh(n, "their_orders") ? Js.Lines(b.About["their_orders"]) : new List<string>(), b.Fresh(n, "plan_file") ? x.Plan : null);
            if (kind == "opening")
            {
                sb.Append("\nThe field is still loading. Nothing can be ordered yet. The next wake shows the field and asks for the plan.\n");
                sb.Append("Answer now with one short JSON object without orders: {\"wake\": ").Append(n).Append(", \"note\": \"...\"}\n");
                return sb.ToString();
            }

            if (wake["moment"] is JObject moment) Field(sb, b, moment, x.Map, kind == "field" || kind == "fight" || x.First, kind == "field");
            if (x.Picture) sb.Append("\nThe picture shows the same field from above; the numbers along its edges are the metres used here.\n");
            sb.Append('\n').Append(asks == "plan"
                ? "Asked: the plan. \"men\" and \"place\" are carried out now, before the fight; \"orders\" are given when the fight begins. If the fight has begun when your answer arrives, places become marches. Answer with one JSON object and nothing outside it, \"wake\": " + n + ".\n"
                : asks == "nothing" ? "Nothing is asked. Answer with one short JSON object: {\"wake\": " + n + ", \"note\": \"...\"}\n"
                : "Asked: orders. What the answer leaves out stays as it is. Answer with one JSON object and nothing outside it, \"wake\": " + n + ".\n");
            return sb.ToString();
        }

        private static void Missed(StringBuilder sb, int n, JObject w)
        {
            var lines = new List<string>();
            lines.AddRange(Js.Lines(w["why"]).Select(s => "why: " + s));
            lines.AddRange(Js.Lines(w["last"]));
            lines.AddRange(Js.Lines(w["changes"]));
            Lines(sb, "FROM WAKE " + n + (double.IsNaN(Js.Num(w["t"])) ? "" : " AT " + Js.N(Js.Num(w["t"])) + " s") + ", WHICH NEVER REACHED YOU", lines);
        }

        private static void Lines(StringBuilder sb, string head, List<string> lines)
        {
            if (lines.Count == 0) return;
            sb.Append('\n').Append(head).Append('\n');
            foreach (string l in lines) sb.Append("- ").Append(l).Append('\n');
        }

        // ---------- who fights ----------

        internal static void About(StringBuilder sb, Battle b, string plan)
        {
            JObject a = b.About;
            sb.Append("\nTHE BATTLE\n");
            string S(string k) => a[k] is JContainer c ? c.Count > 0 ? Js.Text(c) : null : Js.Str(a[k]) is string v && v.Trim().Length > 0 ? v.Trim() : null;
            string head = string.Join(", ", new[] { S("kind"), S("place"), S("date") }.Where(s => s != null));
            if (head.Length > 0) sb.Append(char.ToUpperInvariant(head[0])).Append(head, 1, head.Length - 1).Append(".\n");
            sb.Append("You lead the army of ").Append(S("realm") ?? "your realm").Append(S("side") is string side ? ", the " + side : "").Append(".\n");
            Lords(sb, "Your lords", a["lords"], "Your men", a["own_men"]);
            Lords(sb, "Their lords", a["their_lords"], "Their men", a["their_men"]);
            if (S("terrain") is string ground) sb.Append("Kind of ground: ").Append(ground).Append(".\n");
            if (S("walls") is string walls) sb.Append("Walls: ").Append(walls).Append(".\n");
            if (S("engines") is string engines) sb.Append("Engines: ").Append(engines).Append(".\n");
            Sent(sb, Js.Lines(a["their_orders"]), plan);
        }

        /// <summary>What the realm's agent wants: what it had its lords doing, and its plan.</summary>
        private static void Sent(StringBuilder sb, List<string> orders, string plan)
        {
            Lines(sb, "WHAT YOUR REALM'S AGENT HAD ITS LORDS DOING ON THE CAMPAIGN MAP", orders);
            if (!string.IsNullOrWhiteSpace(plan)) sb.Append("\nTHE PLAN OF YOUR REALM'S AGENT FOR THE CAMPAIGN\n").Append(plan.Trim()).Append('\n');
        }

        private static void Lords(StringBuilder sb, string who, JToken lords, string men, JToken count)
        {
            List<string> names = Js.Rows(lords).Where(l => Js.Str(l["name"]) != null).Select(l => Js.Str(l["name"]) + (Js.Num(l["men"]) > 0 ? " " + Js.N(Js.Num(l["men"])) : "")).ToList();
            double n = Js.Had(count);
            if (names.Count == 0 && double.IsNaN(n)) return;
            if (names.Count > 0) sb.Append(who).Append(" and their men: ").Append(string.Join(", ", names.Take(30))).Append(names.Count > 30 ? " and " + (names.Count - 30) + " more" : "").Append(". ");
            if (!double.IsNaN(n)) sb.Append(men).Append(" in all: ").Append(Js.N(n)).Append('.');
            sb.Append('\n');
        }

        // ---------- the field ----------

        /// <summary>The field in words: both armies, the general, the men to come, a siege's things, the orders in force; with whole also the ground.</summary>
        internal static void Field(StringBuilder sb, Battle b, JObject moment, FieldMap map, bool whole, bool placing)
        {
            var l = new Laid(b, moment, map);
            sb.Append("\nYOUR FORMATIONS\n");
            if (l.Own.Count == 0) sb.Append("none\n");
            else l.OwnTable(sb, l.Own);
            bool blind = l.Theirs.Count > 0 && l.Theirs.All(r => l.B(r) == null);
            sb.Append("\nTHEIR FORMATIONS").Append(blind || (placing && l.Theirs.Count == 0) ? " (where they stand is not known before the fight begins)" : "").Append('\n');
            if (l.Theirs.Count == 0) sb.Append(placing ? "not known\n" : "none\n");
            else l.TheirTable(sb, l.Theirs);

            if (moment["general"] is JObject gen && (Js.Str(gen["name"]) != null || gen["at"] != null))
                sb.Append("\nYour general: ").Append(Js.Str(gen["name"]) ?? "?").Append(Js.Pair(gen["at"]) is double[] at ? " at " + Js.At(at) : "").Append('\n');
            else sb.Append("\nYour general: not on the field\n");
            double come = Js.Had(moment["to_come"]);
            sb.Append("Your men still to come: ").Append(double.IsNaN(come) ? "not known" : Js.N(come)).Append('\n');

            Things(sb, b, l.F, whole);
            if (whole) GroundWords(sb, b, l.G, l.F, l.Edge, placing);

            sb.Append("\nORDERS IN FORCE\n");
            if (l.Own.Count == 0) sb.Append("none\n");
            foreach (JObject r in l.Own) sb.Append("- ").Append(Js.Str(r["name"])).Append(": ").Append(Js.Str(r["order"]) is string o && o.Trim().Length > 0 ? o.Trim() : "no order, it holds its ground").Append('\n');
        }

        /// <summary>The rows of one side's formations that are asked for.</summary>
        internal static void Rows(StringBuilder sb, Battle b, JObject moment, FieldMap map, Func<JObject, bool> which, bool mine)
        {
            var l = new Laid(b, moment, map);
            if (!mine) { l.TheirTable(sb, l.Theirs.Where(which).ToList()); return; }
            List<JObject> rows = l.Own.Where(which).ToList();
            l.OwnTable(sb, rows);
            foreach (JObject r in rows) sb.Append("Its order: ").Append(Js.Str(r["order"]) is string o && o.Trim().Length > 0 ? o.Trim() : "none, it holds its ground").Append('\n');
        }

        /// <summary>Both armies laid on the ground, for the tables.</summary>
        private sealed class Laid
        {
            public readonly Frame F;
            public readonly Ground G;
            public readonly List<double[]> Edge;
            public readonly List<JObject> Own, Theirs;
            private readonly Dictionary<JObject, BattlePictures.Block> _blocks = new Dictionary<JObject, BattlePictures.Block>(ReferenceEqualityComparer.Instance);

            public Laid(Battle b, JObject moment, FieldMap map)
            {
                F = Frame.Of(b.Frame);
                List<double[]> e = Js.Points(b.Ground?["edge"]);
                Edge = e.Select(p => F.FromMap(p[0], p[1])).ToList();
                if (e.Count >= 3) G = new Ground(b.Ground, map, e.Min(p => p[0]), e.Min(p => p[1]), e.Max(p => p[0]), e.Max(p => p[1]));
                Own = Js.Rows(moment["own"]).ToList();
                Theirs = Js.Rows(moment["theirs"]).ToList();
                foreach (JObject r in Own) _blocks[r] = BattlePictures.Block.Of(r, true, F);
                foreach (JObject r in Theirs) _blocks[r] = BattlePictures.Block.Of(r, false, F);
            }

            public BattlePictures.Block B(JObject r) => _blocks[r];

            public void OwnTable(StringBuilder sb, List<JObject> rows) => Table(sb, rows, new (string, Func<JObject, string>)[]
            {
                ("name", r => Js.Str(r["name"])), ("kind", Kind), ("men", r => Num(r, "men")), ("has had", r => Num(r, "had")), ("fallen", r => Num(r, "fallen")), ("fled", r => Num(r, "fled")), ("running now", r => Num(r, "running")),
                ("front at", r => B(r) is { } q ? Js.At(q.At) : null), ("faces", r => Js.Pair(r["facing"]) is double[] d ? Js.At(d, 1) : null), ("wide x deep, m", Size), ("shape", r => Js.Str(r["shape"])), ("moves", Moves),
                ("morale", r => Num(r, "morale")), ("may shoot", r => r["shooting"] == null || r["shooting"].Type != JTokenType.Boolean ? null : Js.Yes(r["shooting"]) ? "yes" : "no"), ("arrows left", r => Num(r, "arrows")), ("clear shot, % of those aiming", r => Num(r, "clear_shot")), ("own men in the way, %", r => Num(r, "friend_in_way")), ("men with shields", r => Num(r, "shields")),
                ("men with spears", r => Num(r, "spears")), ("javelins left", r => Num(r, "javelins")), ("mounted", r => Num(r, "mounted")), ("captain", r => Js.Str(r["captain"]) ?? "-"),
                ("stands on", r => On(B(r), G, F, r)), ("where", r => Js.Str(r["where"])), ("in contact with", r => Js.Lines(r["contact"]) is { Count: > 0 } c ? string.Join(", ", c) : B(r) == null ? null : "-"), ("nearest of theirs", r => Near(B(r), _blocks.Values, false))
            });

            public void TheirTable(StringBuilder sb, List<JObject> rows) => Table(sb, rows, new (string, Func<JObject, string>)[]
            {
                ("name", r => Js.Str(r["name"])), ("kind", Kind), ("men", r => Num(r, "men")), ("front at", r => B(r) is { } q ? Js.At(q.At) : null), ("faces", r => Js.Pair(r["facing"]) is double[] d ? Js.At(d, 1) : null), ("wide x deep, m", Size),
                ("shape", r => Js.Str(r["shape"])), ("moves", r => B(r) == null ? null : Moves(r)), ("stands on", r => On(B(r), G, F, r)), ("where", r => Js.Str(r["where"])), ("nearest of yours", r => Near(B(r), _blocks.Values, true))
            }, false);
        }

        private static string Kind(JObject r)
        {
            string k = Js.Str(r["kind"]), n = Js.Str(r["name"]);
            return k == null ? null : n != null && (n == k || n == "their " + k) ? "same" : k;
        }

        private static string Num(JObject r, string k) { double v = Js.Had(r[k]); return double.IsNaN(v) ? null : Js.N(v); }

        private static string Size(JObject r)
        {
            double w = Js.Had(r["width"]), d = Js.Had(r["depth"]);
            return double.IsNaN(w) && double.IsNaN(d) ? null : Js.N(w) + " x " + Js.N(d);
        }

        private static string Moves(JObject r)
        {
            double v = Js.Had(r["speed"]);
            if (double.IsNaN(v)) return null;
            return v < 0.3 ? "stands" : Js.N(v, 1) + " m/s" + (Js.Pair(r["heading"]) is double[] h ? " to " + Js.At(h, 1) : "");
        }

        private static string On(BattlePictures.Block q, Ground g, Frame f, JObject r)
        {
            if (q == null || g == null || (!g.HeightKnown && !g.WoodKnown && r["z"] == null)) return null;
            double[] m = f.ToMap(q.Middle[0], q.Middle[1]);
            // in a siege the formation's own height counts: the files' heights are those of the bare ground under a wall
            double own = Js.Num(r["z"]), bare = g.HeightKnown ? g.Height(m[0], m[1]) : double.NaN;
            string s = !double.IsNaN(own) ? Js.N(own) + " m high" + (own - bare > MapFiles.WallAbove ? ", " + Js.N(own - bare) + " m above the bare ground" : "") : double.IsNaN(bare) ? "" : Js.N(bare) + " m high";
            if (g.InWood(m[0], m[1])) s += (s.Length > 0 ? ", " : "") + "wood";
            if (g.Water(m[0], m[1]) > 0.3 && !g.Bridge(m[0], m[1])) s += (s.Length > 0 ? ", " : "") + "water";
            return s.Length > 0 ? s : "open ground";
        }

        private static string Near(BattlePictures.Block q, IEnumerable<BattlePictures.Block> all, bool mine)
        {
            if (q == null) return null;
            BattlePictures.Block near = all.Where(b => b != null && b.Mine == mine).OrderBy(b => BattlePictures.Block.Between(q, b)).FirstOrDefault();
            return near == null ? null : near.Name + ", " + Js.N(BattlePictures.Block.Between(q, near)) + " m";
        }

        /// <summary>Rows with the same columns. A column of which nothing is known is left out; with tell, it is named under the table.</summary>
        private static void Table(StringBuilder sb, List<JObject> rows, (string head, Func<JObject, string> cell)[] columns, bool tell = true, string none = "?")
        {
            var cells = columns.Select(c => (c.head, v: rows.Select(c.cell).ToList())).ToList();
            var known = cells.Where(c => c.v.Any(v => v != null) && !(c.head == "kind" && c.v.All(v => v == "same" || v == null)) && !(c.head == "captain" && c.v.All(v => v == "-"))).ToList();
            sb.Append(string.Join(" | ", known.Select(c => c.head))).Append('\n');
            for (int i = 0; i < rows.Count; i++) sb.Append(string.Join(" | ", known.Select(c => c.v[i] ?? none))).Append('\n');
            string[] silent = { "stands on", "where", "clear shot, % of those aiming", "own men in the way, %", "kind", "nearest of theirs", "nearest of yours", "in contact with" };
            List<string> not = cells.Where(c => c.v.All(v => v == null) && !silent.Contains(c.head)).Select(c => c.head).ToList();
            if (tell && not.Count > 0) sb.Append("not known: ").Append(string.Join(", ", not)).Append('\n');
        }

        /// <summary>
        /// What stands there: gates, walls, ladders and machines at every wake, since they change; the places to stand at only with the whole picture, since they don't. A dash is for
        /// what a thing hasn't got.
        /// </summary>
        private static void Things(StringBuilder sb, Battle b, Frame f, bool whole)
        {
            string[] still = { "place", "post", "stones" };
            List<JObject> all = Js.Rows(b.Ground?["things"]).ToList(), places = all.Where(t => still.Contains(Js.Str(t["kind"]) ?? "place")).ToList(), things = all.Except(places).ToList();
            string At(JObject t) { double x = Js.Num(t["x"]), y = Js.Num(t["y"]); double[] p = double.IsNaN(x) || double.IsNaN(y) ? Js.Pair(t["at"]) : f.FromMap(x, y); return p == null ? null : Js.At(p); }
            string Many(JObject t, string k) => Js.Had(t[k]) > 0 ? Js.N(Js.Num(t[k]), 1) : null;
            string Text(JObject t, string k) => Js.Str(t[k]) is string s && s.Trim().Length > 0 ? s.Trim() : null;
            if (things.Count > 0)
            {
                sb.Append(b.Siege ? "\nTHE CASTLE AND THE ENGINES\n" : "\nTHINGS ON THE FIELD\n");
                Table(sb, things, new (string, Func<JObject, string>)[]
                {
                    ("name", t => Js.Str(t["name"])), ("what", t => Js.Str(t["kind"])), ("side", t => Text(t, "side")), ("state", t => Text(t, "state")), ("at", At), ("wide, m", t => Many(t, "width")),
                    ("still whole", t => Js.Had(t["hp"]) >= 0 ? Js.N(Js.Num(t["hp"]) * 100) + "%" : null), ("shots left", t => Js.Had(t["shots"]) >= 0 ? Js.N(Js.Num(t["shots"])) : null), ("crew", t => Text(t, "crew"))
                }, false, "-");
            }
            if (places.Count == 0 || !whole) return;
            sb.Append("\nNAMED PLACES\n");
            Table(sb, places, new (string, Func<JObject, string>)[]
            {
                ("name", t => Js.Str(t["name"])), ("what", t => Js.Str(t["kind"])), ("side", t => Text(t, "side")), ("state", t => Text(t, "state")), ("at", At), ("wide, m", t => Many(t, "width")), ("deep, m", t => Many(t, "deep")),
                ("most men who can close it in a shield wall", t => Many(t, "plug_men")), ("men in one rank", t => Many(t, "line")), ("where it lies", t => Text(t, "says"))
            }, false, "-");
        }

        /// <summary>The heights on a grid over the field, with wood and ground nobody can cross marked: what the picture shows in lines, once more in numbers.</summary>
        private static void Grid(StringBuilder sb, Ground g, Frame f, List<double[]> edge)
        {
            double a0 = edge.Min(p => p[0]), a1 = edge.Max(p => p[0]), b0 = edge.Min(p => p[1]), b1 = edge.Max(p => p[1]);
            int step = Math.Max(a1 - a0, b1 - b0) > 500 ? 100 : 50;
            var beside = new List<double>();
            for (double b = Math.Ceiling(b0 / step) * step; b <= b1; b += step) beside.Add(b);
            sb.Append("Heights every ").Append(step).Append(" m (rows: metres ahead, columns: metres beside; w wood, x nobody can cross, - outside the field)\n");
            sb.Append("ahead | ").Append(string.Join(" | ", beside.Select(b => Js.N(b)))).Append('\n');
            for (double a = Math.Floor(a1 / step) * step; a >= a0; a -= step)
                sb.Append(Js.N(a)).Append(" | ").Append(string.Join(" | ", beside.Select(b =>
                {
                    if (!GroundPieces.Inside(edge, a, b)) return "-";
                    double[] m = f.ToMap(a, b);
                    return Js.N(g.Height(m[0], m[1])) + (g.InWood(m[0], m[1]) ? "w" : "") + (g.Blocked(m[0], m[1]) ? "x" : "");
                }))).Append('\n');
        }

        /// <summary>The ground in words: the edge, the zone, the heights, and the larger pieces of wood, water and ground nobody can cross.</summary>
        internal static void GroundWords(StringBuilder sb, Battle b, Ground g, Frame f, List<double[]> edge, bool placing)
        {
            if (b.Ground == null) return;
            sb.Append("\nTHE GROUND\n");
            List<double[]> zone = Js.Points(b.Ground["zone"]).Select(p => f.FromMap(p[0], p[1])).ToList();
            if (placing && zone.Count >= 3) sb.Append("Your zone, corner by corner: ").Append(string.Join(" ", zone.Select(p => Js.At(p)))).Append(". Your men can be placed only in it.\n");
            if (edge.Count >= 3) sb.Append("The edge of the field, corner by corner: ").Append(string.Join(" ", (edge.Count > 24 ? edge.Where((p, i) => i % (edge.Count / 20 + 1) == 0) : edge).Select(p => Js.At(p)))).Append('\n');
            var not = new List<string>();
            if (g == null) { sb.Append("Not known: the field's edge, heights, woods, water, bridges, where men can walk.\n"); return; }
            var lay = new GroundPieces(g, f, edge, edge.Min(p => p[0]), edge.Min(p => p[1]), edge.Max(p => p[0]), edge.Max(p => p[1]));
            if (g.HeightKnown)
            {
                var h = new List<double>();
                for (int i = 0; i < lay.Na * lay.Nb; i += 7) { double[] p = lay.Middle(i); if (GroundPieces.Inside(edge, p[0], p[1])) { double[] m = f.ToMap(p[0], p[1]); h.Add(g.Height(m[0], m[1])); } }
                double[] o = f.ToMap(0, 0);
                if (h.Count > 0) sb.Append("Heights: from ").Append(Js.N(h.Min())).Append(" to ").Append(Js.N(h.Max())).Append(" m; ").Append(Js.N(g.Height(o[0], o[1]))).Append(" m at [0, 0].");
                List<double[]> tops = lay.Tops(6);
                if (tops.Count > 0) sb.Append(" Tops: ").Append(string.Join(", ", tops.Select(t => Js.N(t[2]) + " m at " + Js.At(t)))).Append('.');
                sb.Append('\n');
            }
            else not.Add("heights");
            if (g.HeightKnown) Grid(sb, g, f, edge);
            void Pieces(string name, List<Patch> list, int most)
            {
                if (list.Count == 0) { sb.Append(name).Append(": none.\n"); return; }
                sb.Append(name).Append(" (metres ahead, metres beside, about the middle): ")
                  .Append(string.Join("; ", list.Take(most).Select(p => Js.N(p.Ahead0) + " to " + Js.N(p.Ahead1) + ", " + Js.N(p.Beside0) + " to " + Js.N(p.Beside1) + ", " + Js.At(p.Heart)))).Append(list.Count > most ? "; and " + (list.Count - most) + " smaller ones" : "").Append(".\n");
            }
            if (g.WoodKnown) Pieces("Woods", lay.Of((q, x, y) => q.InWood(x, y), 600), 10); else not.Add("woods");
            if (g.WaterKnown)
            {
                Pieces("Water", lay.Of((q, x, y) => q.Water(x, y) > 0.3 && !q.Bridge(x, y), 200), 5);
                List<Patch> bridges = lay.Of((q, x, y) => q.Bridge(x, y), 0);
                if (bridges.Count > 0) Pieces("Bridges", bridges, 4);
            }
            else { not.Add("water"); not.Add("bridges"); }
            if (g.WalkKnown) Pieces("Ground nobody can cross", lay.Of((q, x, y) => q.Blocked(x, y) && !(q.Water(x, y) > 0.3) && !q.Wall(x, y), 600), 8); else not.Add("where men can walk");
            if (not.Count > 0) sb.Append("Not known: ").Append(string.Join(", ", not)).Append(".\n");
        }
    }
}
