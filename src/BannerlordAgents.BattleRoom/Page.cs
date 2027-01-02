using System.Text;
using BannerlordAgents.Battle;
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
            /// <summary>The last wake whose message stands in this conversation: places named up to then have been told. -1: every wake before this one.</summary>
            public int LastTold = -1;
            /// <summary>What is known of the crossings as this message goes out, in words and picture alike; null: what the battle says.</summary>
            public CrossingsNow Crossings;
            /// <summary>An earlier message of this conversation told the ground without them, for the search wasn't over. And, set by composing: whether it is so after this one.</summary>
            public bool Owed, Owes;

            /// <summary>Before the ground is told, or not told again: null where nothing is to be said of crossings.</summary>
            internal CrossingsNow Tells(Battle b, bool whole)
            {
                if (!whole && !Owed) return null;
                Crossings ??= b.CrossingsNow();
                Owes = Crossings.Searching;
                return Crossings;
            }
        }

        /// <summary>The names of the places that wakes up to this number brought.</summary>
        internal static HashSet<string> PlacesTold(Battle b, int last)
        {
            var told = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<int, JObject> w in b.Between(0, last + 1))
                foreach (JObject t in Js.Rows(w.Value["ground"]?["things"])) if (Js.Str(t["name"]) is string name) told.Add(name);
            return told;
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
            if (Js.Str(wake["word_passed"]) is string passed && passed.Trim().Length > 0) sb.Append(passed.Trim()).Append('\n');
            if (x.First) Lines(sb, "YOUR OWN NOTES FROM THIS BATTLE SO FAR", x.Notes);
            if (x.First) Lines(sb, "WRITTEN ORDERS YOU MADE IN THIS BATTLE; THEY CAN BE USED", x.Written);
            foreach (KeyValuePair<int, JObject> m in x.Missed) Missed(sb, m.Key, m.Value);
            Lines(sb, "WHAT BECAME OF YOUR LAST ANSWER", Js.Lines(wake["last"]));
            Lines(sb, "WHAT HAS CHANGED SINCE THE LAST WAKE", Js.Lines(wake["changes"]));

            bool whole = kind == "opening" || (x.First && b.About.Count > 0);
            // a conversation that begins here gets the newest word there is; in one under way it stands when no message told it yet: this wake has it, or one that was never answered
            List<string> word = b.Word(whole || x.First ? -1 : Math.Min(x.LastTold >= 0 ? x.LastTold : n - 1, n - 1), n);
            if (whole) About(sb, b, x.Plan, true, word);
            else
            {
                Lines(sb, WordHead, word);
                Sent(sb, b.Fresh(n, "their_orders") ? Js.Lines(b.About["their_orders"]) : new List<string>(), b.FreshPlan(n) ? x.Plan : null, !b.MayRetreat);
            }
            if (kind == "opening")
            {
                sb.Append("\nThe field is still loading. Nothing can be ordered yet. The next wake shows the field and asks for the plan.\n");
                sb.Append("Answer now with one short JSON object without orders: {\"wake\": ").Append(n).Append(", \"note\": \"...\"}\n");
                return sb.ToString();
            }

            x.Owes = x.Owed;
            if (wake["moment"] is JObject moment)
            {
                bool all = kind == "field" || kind == "fight" || x.First;
                Field(sb, b, moment, x.Map, all, kind == "field", PlacesTold(b, x.LastTold >= 0 ? Math.Min(x.LastTold, n - 1) : n - 1), Battle.SetsDown(wake), x.Tells(b, all));
            }
            if (x.Picture) sb.Append("\nThe picture shows the same field from above; the numbers along its edges are the metres used here.\n");
            sb.Append('\n').Append(asks == "plan" && !Battle.SetsDown(wake)
                ? "Asked: the plan. Nobody is set down in this battle: your men begin from where they stand now, and \"place\" can't be used. \"men\" and \"orders\" are carried out when the fight begins. Answer with one JSON object and nothing outside it, \"wake\": " + n + ".\n"
                : asks == "plan" ? "Asked: the plan. \"men\" and \"place\" are carried out now, before the fight; \"orders\" are given when the fight begins. If the fight has begun when your answer arrives, places become marches. Answer with one JSON object and nothing outside it, \"wake\": " + n + ".\n"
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

        private const string WordHead = "THE WORD OF YOUR REALM'S AGENT FOR THIS BATTLE";

        /// <summary>means: with what running and losing bring there (battle-retreat.told-at-start); my lieutenant isn't told that. word: that of its realm's agent, a line each; he never has one.</summary>
        internal static void About(StringBuilder sb, Battle b, string plan, bool means = false, List<string> word = null)
        {
            JObject a = b.About;
            sb.Append("\nTHE BATTLE\n");
            string S(string k) => a[k] is JContainer c ? c.Count > 0 ? Js.Text(c) : null : Js.Str(a[k]) is string v && v.Trim().Length > 0 ? v.Trim() : null;
            string head = string.Join(", ", new[] { S("kind"), S("place"), S("date") }.Where(s => s != null));
            if (head.Length > 0) sb.Append(char.ToUpperInvariant(head[0])).Append(head, 1, head.Length - 1).Append(".\n");
            sb.Append("You lead the army of ").Append(S("realm") ?? "your realm").Append(S("side") is string side ? ", the " + side : "").Append(".\n");
            Lords(sb, "Your lords", a["lords"], "Your men", a["own_men"]);
            Lords(sb, "Their lords", a["their_lords"], "Their men", a["their_men"]);
            if (means) sb.Append(BattleRetreat.Means(S("kind"), S("side"), b.Siege, b.OpenRetreat, b.Attack != null)).Append('\n');
            if (S("terrain") is string ground) sb.Append("Kind of ground: ").Append(ground).Append(".\n");
            if (S("walls") is string walls) sb.Append("Walls: ").Append(walls).Append(".\n");
            if (S("engines") is string engines) sb.Append("Engines: ").Append(engines).Append(".\n");
            if (word != null) Lines(sb, WordHead, word);
            Sent(sb, Js.Lines(a["their_orders"]), plan, !b.MayRetreat);
        }

        /// <summary>What the realm's agent wants: what it had its lords doing, and its plan. toTheEnd: a plan can't bring a retreat either (battle-retreat.every-battle).</summary>
        private static void Sent(StringBuilder sb, List<string> orders, string plan, bool toTheEnd)
        {
            Lines(sb, "WHAT YOUR REALM'S AGENT HAD ITS LORDS DOING ON THE CAMPAIGN MAP", orders);
            if (!string.IsNullOrWhiteSpace(plan)) sb.Append("\nTHE PLAN OF YOUR REALM'S AGENT FOR THE CAMPAIGN\n").Append(plan.Trim()).Append('\n').Append(toTheEnd ? NoneByPlan + "\n" : "");
        }

        internal const string NoneByPlan = "There is no \"retreat\" in this battle, also where this plan speaks of drawing off.";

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

        /// <summary>
        /// The field in words: both armies, the general, the men to come, a siege's things, the orders in force; with whole also the ground. told: the names of places that stand in an
        /// earlier message; without whole, those that aren't among them are told now. Null: nothing is new.
        /// </summary>
        /// <remarks>zone: men can be set down in it now, so its corners are told. crossings: told with the ground; without whole, they are news since an earlier message (null: there is none).</remarks>
        internal static void Field(StringBuilder sb, Battle b, JObject moment, FieldMap map, bool whole, bool placing, HashSet<string> told = null, bool zone = true, CrossingsNow crossings = null)
        {
            var l = new Laid(b, moment, map);
            sb.Append("\nYOUR FORMATIONS\n");
            if (l.Own.Count == 0) sb.Append("none\n");
            else l.OwnTable(sb, l.Own);
            bool blind = l.Theirs.Count > 0 && l.Theirs.All(r => l.B(r) == null);
            sb.Append("\nTHEIR FORMATIONS").Append(blind || (placing && l.Theirs.Count == 0) ? " (where they stand is not known before the fight begins)" : "").Append('\n');
            if (l.Theirs.Count == 0) sb.Append(placing ? "not known\n" : "none\n");
            else l.TheirTable(sb, l.Theirs, b.NewMenBehind);

            if (moment["general"] is JObject gen && (Js.Str(gen["name"]) != null || gen["at"] != null))
                sb.Append("\nYour general: ").Append(Js.Str(gen["name"]) ?? "?").Append(Js.Pair(gen["at"]) is double[] at ? " at " + Js.At(at) : "").Append('\n');
            else sb.Append("\nYour general: not on the field\n");
            double come = Js.Had(moment["to_come"]);
            double theirs = Js.Had(moment["their_to_come"]), fell = Js.Had(moment["fallen"]), theyFell = Js.Had(moment["their_fallen"]), hit = Js.Had(moment["to_engines"]), theyHit = Js.Had(moment["their_to_engines"]);
            string Engines(double n) => n > 0 ? " (" + Js.N(n) + " to engines)" : "";
            // of an army of which it isn't known nothing is said, and the other's number stays
            string[] fallen = { double.IsNaN(fell) ? null : "yours " + Js.N(fell) + Engines(hit), double.IsNaN(theyFell) ? null : "theirs " + Js.N(theyFell) + Engines(theyHit) };
            if (fallen.Any(x => x != null)) sb.Append("Fallen so far: ").Append(string.Join(", ", fallen.Where(x => x != null))).Append('\n');
            if (double.IsNaN(theirs)) sb.Append("Your men still to come: ").Append(double.IsNaN(come) ? "not known" : Js.N(come)).Append('\n');
            else sb.Append("Still to come: yours ").Append(double.IsNaN(come) ? "not known" : Js.N(come)).Append(", theirs ").Append(Js.N(theirs)).Append('\n');
            if (Js.Pair(moment["new_men_at"]) is double[] arrive) sb.Append("Your new men arrive at ").Append(Js.At(arrive)).Append('\n');

            Things(sb, b, l.F, whole, told);
            if (whole) GroundWords(sb, b, l.G, l.F, l.Edge, placing && zone, crossings);
            else if (crossings != null && !crossings.Searching)
            {
                sb.Append("\nCROSSINGS FOUND SINCE\n");
                if (crossings.Found == null) sb.Append("None: the search for them failed, so they stay not known.\n");
                else foreach (string line in Crossings.Lines(crossings.Found, l.F)) sb.Append(line).Append('\n');
            }

            sb.Append("\nORDERS IN FORCE\n");
            if (l.Own.Count == 0) sb.Append("none\n");
            foreach (JObject r in l.Own) sb.Append("- ").Append(Js.Str(r["name"])).Append(": ").Append(Js.Str(r["order"]) is string o && o.Trim().Length > 0 ? o.Trim() : "no order, it holds its ground").Append('\n');
        }

        /// <summary>The rows of one side's formations that are asked for.</summary>
        internal static void Rows(StringBuilder sb, Battle b, JObject moment, FieldMap map, Func<JObject, bool> which, bool mine)
        {
            var l = new Laid(b, moment, map);
            if (!mine) { l.TheirTable(sb, l.Theirs.Where(which).ToList(), b.NewMenBehind); return; }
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
                ("name", r => Js.Str(r["name"])), (MyNumber, r => Num(r, "group")), ("kind", Kind), ("men", r => Num(r, "men")), ("has had", r => Num(r, "had")), ("fallen", r => Num(r, "fallen")), ("fled", r => Num(r, "fled")), ("running now", r => Num(r, "running")),
                ("front at", r => B(r) is { } q ? Js.At(q.Front) : null), ("faces", r => Js.Pair(r["facing"]) is double[] d ? Js.At(d, 1) : null), ("wide x deep, m", Size), ("its men stand", r => Stand(B(r), true)), ("shape", r => Js.Str(r["shape"])), ("moves", Moves),
                ("at its place", Placed), ("on the wall", r => Num(r, "on_wall")),
                ("morale", r => Num(r, "morale")), ("may shoot", r => r["shooting"] == null || r["shooting"].Type != JTokenType.Boolean ? null : Js.Yes(r["shooting"]) ? "yes" : "no"), ("arrows left", r => Num(r, "arrows")), ("men with shields", r => Num(r, "shields")),
                ("men with spears", r => Num(r, "spears")), ("javelins left", r => Num(r, "javelins")), ("mounted", r => Num(r, "mounted")), ("captain", r => Js.Str(r["captain"]) ?? "-"),
                ("stands on", r => On(B(r), G, F, r)), ("where", r => Js.Str(r["where"])), ("in contact with", r => Js.Lines(r["contact"]) is { Count: > 0 } c ? string.Join(", ", c) : B(r) == null ? null : "-"), ("nearest of theirs", r => Near(r, B(r), _blocks.Values, false))
            });

            public void TheirTable(StringBuilder sb, List<JObject> rows, bool refilled = false) => Table(sb, rows, new (string, Func<JObject, string>)[]
            {
                ("name", r => Js.Str(r["name"])), ("kind", Kind), ("men", r => Num(r, "men")), ("lost so far", r => refilled ? Num(r, "losses") : null), ("front at", r => B(r) is { } q ? Js.At(q.Front) : null), ("faces", r => Js.Pair(r["facing"]) is double[] d ? Js.At(d, 1) : null), ("wide x deep, m", Size), ("its men stand", r => Stand(B(r), false)),
                ("shape", r => Js.Str(r["shape"])), ("moves", r => B(r) == null ? null : Moves(r)), ("stands on", r => On(B(r), G, F, r)), ("where", r => Js.Str(r["where"])), ("nearest of yours", r => Near(r, B(r), _blocks.Values, true))
            }, false);
        }

        /// <summary>The number by which I know a formation of mine; only my lieutenant's formations carry it (BattleField.Moment).</summary>
        private const string MyNumber = "my number";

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

        /// <summary>
        /// Where its men really stand, when that isn't where its ranks are planned: more than 8 m from their middle, or over ground more than half as wide or deep again. A dash when both
        /// agree, nothing at all when it isn't known.
        /// </summary>
        private static string Stand(BattlePictures.Block q, bool own)
        {
            if (q == null || ReferenceEquals(q.Front, q.At)) return null;
            double[] ranks = { q.Front[0] - q.Facing[0] * q.RanksDeep / 2, q.Front[1] - q.Facing[1] * q.RanksDeep / 2 };
            bool Off(double real, double plan) => real - plan > 4 && real > 1.5 * plan;
            double dx = q.Middle[0] - ranks[0], dy = q.Middle[1] - ranks[1];
            return dx * dx + dy * dy > 64 || Off(q.Width, q.RanksWide) || Off(q.Depth, q.RanksDeep) ? Js.N(q.Width) + " x " + Js.N(q.Depth) + " m about " + Js.At(q.Middle) : "-";
        }

        /// <summary>
        /// How many of its men stand where its order sends them, and how many have ground there when that is fewer than it has. Along a line places are counted, with who can shoot from them,
        /// who has a free shot now, and who waits (contract battle-shaped, section 7).
        /// </summary>
        private static string Placed(JObject r)
        {
            double there = Js.Had(r["there"]), men = Js.Had(r["men"]), room = Js.Had(r["room"]);
            if (double.IsNaN(there)) return null;
            double places = Js.Had(r["places"]), waits = Js.Had(r["waiting"]), none = Js.Had(r["no_room"]);
            if (!double.IsNaN(places))
            {
                string Some(string field, string says) => Js.Had(r[field]) is double n && !double.IsNaN(n) ? ", " + Js.N(n) + says : "";
                return Js.N(there) + " of " + Js.N(Math.Min(places, men - (waits > 0 ? waits : 0) - (none > 0 ? none : 0))) + " places taken" + Some("can_shoot", " can shoot from there") + Some("free_shots", " have a free shot now")
                       + (waits > 0 ? ", " + Js.N(waits) + " wait" + (Js.Str(r["wait_at"]) is string at ? at == "behind" ? " behind it" : " at " + at : "") : "") + (none > 0 ? ", " + Js.N(none) + " find no ground" : "") + (Js.Had(r["held_by"]) >= 1 ? ", the enemy holds " + Js.N(Js.Had(r["held_by"])) + " m of it" : "");
            }
            return Js.N(there) + " of " + Js.N(men) + (room < men ? ", ground for " + Js.N(room) : "");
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

        private static string Near(JObject r, BattlePictures.Block q, IEnumerable<BattlePictures.Block> all, bool mine)
        {
            if (q == null) return null;
            // the module's own measure, the one that contact and the rules of written orders go by
            if (Js.Str(r["nearest"]) is string name && Js.Had(r["gap"]) is double gap && !double.IsNaN(gap)) return name + ", " + Js.N(gap) + " m";
            BattlePictures.Block near = all.Where(b => b != null && b.Mine == mine).OrderBy(b => BattlePictures.Block.Between(q, b)).FirstOrDefault();
            return near == null ? null : near.Name + ", " + Js.N(BattlePictures.Block.Between(q, near)) + " m";
        }

        /// <summary>Rows with the same columns. A column of which nothing is known is left out; with tell, it is named under the table.</summary>
        private static void Table(StringBuilder sb, List<JObject> rows, (string head, Func<JObject, string> cell)[] columns, bool tell = true, string none = "?")
        {
            var cells = columns.Select(c => (c.head, v: rows.Select(c.cell).ToList())).ToList();
            var known = cells.Where(c => c.v.Any(v => v != null) && !(c.head == "its men stand" && c.v.All(v => v is null or "-")) && !(c.head == "kind" && c.v.All(v => v == "same" || v == null)) && !(c.head == "captain" && c.v.All(v => v == "-"))).ToList();
            sb.Append(string.Join(" | ", known.Select(c => c.head))).Append('\n');
            for (int i = 0; i < rows.Count; i++) sb.Append(string.Join(" | ", known.Select(c => c.v[i] ?? (c.head == MyNumber ? "" : none)))).Append('\n');
            string[] silent = { MyNumber, "stands on", "where", "its men stand", "at its place", "on the wall", "kind", "nearest of theirs", "nearest of yours", "in contact with" };
            List<string> not = cells.Where(c => c.v.All(v => v == null) && !silent.Contains(c.head)).Select(c => c.head).ToList();
            if (tell && not.Count > 0) sb.Append("not known: ").Append(string.Join(", ", not)).Append('\n');
        }

        /// <summary>
        /// What stands there: gates, walls, ladders and machines at every wake, since they change; the places to stand at only with the whole picture, since they don't. A dash is for
        /// what a thing hasn't got.
        /// </summary>
        private static void Things(StringBuilder sb, Battle b, Frame f, bool whole, HashSet<string> told)
        {
            string[] still = { "place", "post", "stones" };
            List<JObject> all = Js.Rows(b.Ground?["things"]).ToList(), places = all.Where(t => still.Contains(Js.Str(t["kind"]) ?? "place")).ToList(), things = all.Except(places).ToList();
            string At(JObject t) { double x = Js.Num(t["x"]), y = Js.Num(t["y"]); double[] p = double.IsNaN(x) || double.IsNaN(y) ? Js.Pair(t["at"]) : f.FromMap(x, y); return p == null ? null : Js.At(p); }
            string Many(JObject t, string k) => Js.Had(t[k]) > 0 ? Js.N(Js.Num(t[k]), 1) : null;
            string Text(JObject t, string k) => Js.Str(t[k]) is string s && s.Trim().Length > 0 ? s.Trim() : null;
            // in a castle one spot can mean the yard, the stairs or the wall above them: the height says which, counted as for the formations
            string High(JObject t) => b.Siege && !double.IsNaN(Js.Had(t["z"])) ? Js.N(Js.Num(t["z"])) : null;
            if (things.Count > 0)
            {
                sb.Append(b.Siege ? "\nTHE CASTLE AND THE ENGINES\n" : "\nTHINGS ON THE FIELD\n");
                Table(sb, things, new (string, Func<JObject, string>)[]
                {
                    ("name", t => Js.Str(t["name"])), ("what", t => Js.Str(t["kind"])), ("side", t => Text(t, "side")), ("state", t => Text(t, "state")), ("at", At), ("height, m", t => Js.Str(t["kind"]) is "gate" or "wall" ? High(t) : null), ("wide, m", t => Many(t, "width")),
                    ("still whole", t => Js.Had(t["hp"]) >= 0 ? Js.N(Js.Num(t["hp"]) * 100) + "%" : null), ("what leads there", t => Text(t, "led_by")), ("shots left", t => Js.Had(t["shots"]) >= 0 ? Js.N(Js.Num(t["shots"])) : null), ("crew", t => Text(t, "crew")),
                    ("which engines fit there", t => Js.Str(t["kind"]) == "engine place" ? Text(t, "says") : null),
                    ("could hit now", t => t["can_hit"] is JArray h ? h.Count > 0 ? string.Join(", ", Js.Lines(h)) : "nothing" : null)
                }, false, "-");
                var names = new HashSet<string>(all.Select(t => Js.Str(t["name"])).Where(n => n != null), StringComparer.OrdinalIgnoreCase);
                List<string> bare = things.Where(t => Js.Str(t["kind"]) is "gate" or "wall").Select(t => Js.Str(t["name"])).Where(n => n != null && !names.Contains("behind the " + n)).ToList();
                if (whole && bare.Count > 0) sb.Append("No place to wait is marked behind: ").Append(string.Join(", ", bare)).Append(". The place of a gate or wall is in the opening or close behind it.\n");
            }
            // places are told once: all of them with the whole field, and those that code finds later as soon as they are known
            if (!whole) places = told == null ? new List<JObject>() : places.Where(t => Js.Str(t["name"]) is string n && !told.Contains(n)).ToList();
            if (places.Count == 0) return;
            sb.Append(whole ? "\nNAMED PLACES\n" : "\nNAMED PLACES FOUND SINCE\n");
            Table(sb, places, new (string, Func<JObject, string>)[]
            {
                ("name", t => Js.Str(t["name"])), ("what", t => Js.Str(t["kind"])), ("side", t => Text(t, "side")), ("state", t => Text(t, "state")), ("at", At), ("height, m", High), ("wide, m", t => Many(t, "width")), ("deep, m", t => Many(t, "deep")),
                ("most men who can close it in a shield wall", t => Many(t, "plug_men")), ("men in one rank", t => Many(t, "line")), ("men who have ground there", t => Many(t, "room")), ("where it lies", t => Text(t, "says"))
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
        internal static void GroundWords(StringBuilder sb, Battle b, Ground g, Frame f, List<double[]> edge, bool placing, CrossingsNow now = null)
        {
            if (b.Ground == null) return;
            sb.Append("\nTHE GROUND\n");
            List<double[]> zone = Js.Points(b.Ground["zone"]).Select(p => f.FromMap(p[0], p[1])).ToList();
            if (placing && zone.Count >= 3) sb.Append("Your zone, corner by corner: ").Append(string.Join(" ", zone.Select(p => Js.At(p)))).Append(". Your men can be placed only in it.\n");
            if (edge.Count >= 3) sb.Append("The edge of the field, corner by corner: ").Append(string.Join(" ", (edge.Count > 24 ? edge.Where((p, i) => i % (edge.Count / 20 + 1) == 0) : edge).Select(p => Js.At(p)))).Append('\n');
            var not = new List<string>();
            if (b.Trouble is { } trouble)
                sb.Append(trouble.what == "map" ? "This field's files can't be used (" + trouble.why + "): no heights, woods or water are known, and find_spots and check_spot don't work here.\n"
                    : "This field's walking ground can't be read (" + trouble.why + "): find_spots and check_spot don't work here.\n");
            if (g == null) { sb.Append("Not known: the field's edge, heights, woods, water, " + (b.Siege ? "" : "crossings, ") + "where men can walk.\n"); return; }
            now = b.Siege || g.WaterKnown ? new CrossingsNow() : now ?? b.CrossingsNow();
            FieldCrossings crossings = now.Found;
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
            else { not.Add("water"); if (!b.Siege && crossings == null && !now.Searching) not.Add("crossings"); }
            if (g.WalkKnown) Pieces("Ground nobody can cross", lay.Of((q, x, y) => q.Blocked(x, y) && !(q.Water(x, y) > 0.3) && !q.Wall(x, y), 600), 8); else not.Add("where men can walk");
            if (crossings != null) foreach (string line in Crossings.Lines(crossings, f)) sb.Append(line).Append('\n');
            if (now.Searching) sb.Append("Crossings, narrow ways with ground nobody can cross on both sides: not known yet. They are still being looked for, and the first message after they are found tells them.\n");
            if (not.Count > 0) sb.Append("Not known: ").Append(string.Join(", ", not)).Append(".\n");
        }
    }
}
