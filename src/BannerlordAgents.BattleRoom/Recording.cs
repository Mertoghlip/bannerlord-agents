using System.Globalization;
using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// A moment of a recorded battle (protocol/README.md, "Battle recording") turned into the wake the module would have written then, from what that recording holds. The army of
    /// the recording's enemy is the agent's own.
    /// </summary>
    internal sealed class Recording
    {
        public JObject Header, GroundLine, End;
        public readonly List<JObject> Events = new List<JObject>();
        public JObject FirstFrame, Frame, Before;
        public string Fault;
        private int _own = -1;
        private Frame _f;
        private readonly Dictionary<int, double> _most = new Dictionary<int, double>();

        /// <summary>Reads the recording up to this battle time; the first frame, the frame then and the one about 30 s before it are kept.</summary>
        public static Recording Read(string path, double t)
        {
            var r = new Recording();
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            string line;
            bool past = false;
            while ((line = sr.ReadLine()) != null)
            {
                bool frame = line.StartsWith("{\"k\":\"frame\"", StringComparison.Ordinal);
                if (frame && past) continue;
                JObject o = Js.Parse(line);
                if (o == null) continue;
                switch (Js.Str(o["k"]))
                {
                    case "header": r.Header = o; r._own = (int?)Js.Num(Js.Rows(o["teams"]).FirstOrDefault(x => Js.Str(x["role"]) == "enemy")?["team"]) ?? -1; break;
                    case "ground": r.GroundLine = o; break;
                    case "event": r.Events.Add(o); break;
                    case "end": r.End = o; break;
                    case "frame":
                        double at = Js.Num(o["t"]);
                        if (at > t + 0.6 && r.Frame != null) { past = true; break; }
                        r.FirstFrame ??= o;
                        r.Frame = o;
                        if (at <= t - 30) r.Before = o;
                        foreach (JObject f in Js.Rows(o["f"]).Where(f => Js.Num(f["team"]) == r._own))
                        {
                            int slot = (int)Js.Num(f["slot"]);
                            r._most[slot] = Math.Max(r._most.GetValueOrDefault(slot), N(f["men"]));
                        }
                        break;
                }
            }
            if (r.Header == null) r.Fault = "the recording has no header";
            else if (r._own < 0) r.Fault = "the recording names no enemy";
            else if (r.Frame == null) r.Fault = "the recording has no frame up to then";
            return r;
        }

        private static double N(JToken t) { double v = Js.Num(t); return double.IsNaN(v) ? 0 : v; }

        public bool Siege => Js.Yes(Header["siege"]);
        public JObject OwnTeam => Js.Rows(Header["teams"]).First(x => Js.Num(x["team"]) == _own);
        private IEnumerable<JObject> TheirTeams => Js.Rows(Header["teams"]).Where(x => Js.Str(x["side"]) != Js.Str(OwnTeam["side"]));

        /// <summary>The wake for that moment. kind: field (their places left out), fight or event.</summary>
        public JObject Wake(string kind, string sceneFolder, bool survey)
        {
            _f = Directions();
            JObject own = OwnTeam;
            JObject moment = Moment(Frame, kind == "field");
            string date = Js.Str(Header["date"]);
            var about = new JObject
            {
                ["kind"] = Js.Str(Header["kind"]) == "field" ? "field battle" : Js.Str(Header["kind"]), ["siege"] = Siege, ["side"] = own["side"], ["realm"] = own["realm"], ["place"] = Header["place"], ["date"] = date,
                ["lords"] = new JArray(new JObject { ["name"] = own["general"], ["men"] = own["men"] }),
                ["their_lords"] = new JArray(TheirTeams.Select(x => new JObject { ["name"] = x["general"], ["men"] = x["men"] })),
                ["own_men"] = own["men"], ["their_men"] = TheirTeams.Sum(x => N(x["men"])), ["plan_file"] = null, ["their_orders"] = new JArray(), ["terrain"] = null, ["walls"] = null, ["campaign"] = "test", ["hours"] = Header["hours"], ["load"] = Header["load"], ["undone"] = new JArray()
            };
            var ground = new JObject { ["scene"] = Header["scene"], ["folder"] = sceneFolder, ["edge"] = Header["boundary"] ?? new JArray(), ["zone"] = kind == "field" ? Zone(moment) : null, ["siege"] = Siege, ["things"] = ThingsAt(Js.Num(Frame["t"])) };
            if (survey && Survey() is JObject s) ground["survey"] = s;
            var wake = new JObject
            {
                ["n"] = kind == "field" ? 2 : kind == "fight" ? 3 : 5, ["battle"] = "recorded", ["kind"] = kind, ["t"] = Frame["t"], ["asks"] = kind == "field" ? "plan" : "orders",
                ["why"] = new JArray(kind == "field" ? "the field is loaded and both armies stand on it" : kind == "fight" ? "the fight begins" : "a moment of a recorded battle"),
                ["about"] = about, ["frame"] = _f.ToJson(), ["ground"] = ground, ["moment"] = moment, ["last"] = new JArray(), ["changes"] = kind == "event" ? Changes() : new JArray()
            };
            return wake;
        }

        /// <summary>The survey's fields that the picture can use, as the recording's ground line has them.</summary>
        private JObject Survey()
        {
            JObject g = GroundLine ?? Header["ground"] as JObject;
            if (g == null) return null;
            var s = new JObject();
            foreach (string k in new[] { "x0", "y0", "step", "nx", "ny", "heights", "surface", "walk", "water" }) if (g[k] != null) s[k] = g[k];
            return s;
        }

        /// <summary>The walking ground and the woods, where a recording of version 4 holds them.</summary>
        public FieldMap Map()
        {
            JObject g = GroundLine;
            if (g == null || g["walk_runs"] == null && g["woods"] == null) return null;
            var m = new FieldMap { X0 = N(g["walk_x0"] ?? g["x0"]), Y0 = N(g["walk_y0"] ?? g["y0"]), Step = N(g["walk_step"]), Nx = (int)N(g["walk_nx"]), Ny = (int)N(g["walk_ny"]) };
            if (Js.Str(g["walk_runs"]) is string runs) { byte[] w = Runs.Unpack(runs); if (w.Length == m.Nx * m.Ny) m.Walk = w; }
            m.TreesListed = Js.Str(g["woods"]) == "listed";
            m.Trees = Js.Points(g["trees"]);
            if (Js.Str(g["wood_runs"]) is string wood)
            {
                byte[] w = Runs.Unpack(wood);
                m.WoodStep = N(g["wood_step"]); m.WoodNx = (int)N(g["wood_nx"]); m.WoodNy = (int)N(g["wood_ny"]);
                if (w.Length == m.WoodNx * m.WoodNy) m.Wood = w.Select(v => (byte)Math.Min(255, v * 17)).ToArray();
            }
            return m;
        }

        // ---------- directions ----------

        private Frame Directions()
        {
            (double x, double y, double men) Middle(JObject frame, Func<JObject, bool> of)
            {
                double x = 0, y = 0, men = 0;
                foreach (JObject f in Js.Rows(frame["f"]).Where(f => of(f) && N(f["men"]) > 0 && Js.Num(f["slot"]) is >= 0 and < 8)) { double n = N(f["men"]); x += N(f["x"]) * n; y += N(f["y"]) * n; men += n; }
                return men > 0 ? (x / men, y / men, men) : (0, 0, 0);
            }
            bool Mine(JObject f) => Js.Num(f["team"]) == _own;
            var a = Middle(FirstFrame, Mine);
            var b = Middle(FirstFrame, f => !Mine(f));
            if (Siege)
            {
                bool storm = Js.Str(OwnTeam["side"]) == "attacker";
                var from = storm ? a : b;
                // to the castle's walls, where the survey names them
                List<JObject> walls = Js.Rows(GroundLine?["objects"]).Where(o => Js.Str(o["kind"]) is "wall" or "gate").ToList();
                double cx = walls.Count > 0 ? walls.Average(o => N(o["x"])) : storm ? b.x : a.x, cy = walls.Count > 0 ? walls.Average(o => N(o["y"])) : storm ? b.y : a.y;
                return new Frame(from.x, from.y, cx - from.x, cy - from.y);
            }
            return new Frame(a.x, a.y, b.x - a.x, b.y - a.y);
        }

        private static readonly string[] Kinds = { "infantry", "archers", "cavalry", "horse archers", "infantry", "infantry", "cavalry", "cavalry" };

        private static string Kind(JObject f) => Js.Str(f["class"]) switch
        {
            "Infantry" or "HeavyInfantry" or "Skirmisher" => "infantry", "Ranged" => "archers", "Cavalry" or "LightCavalry" or "HeavyCavalry" => "cavalry", "HorseArcher" => "horse archers",
            _ => Kinds[Math.Max(0, Math.Min(7, (int)N(f["slot"])))]
        };

        private static string Shape(string a) => a switch { "ShieldWall" => "shield wall", "Loose" => "loose", "Circle" => "circle", "Square" => "square", "Skein" => "wedge", "Column" => "column", "Scatter" => "scattered", _ => "line" };

        private JObject Moment(JObject frame, bool blind)
        {
            var own = new JArray();
            var theirs = new JArray();
            var names = new Dictionary<string, int>();
            string Name(string kind, bool mine) { string k = (mine ? "" : "their ") + kind; int n = names[k] = names.GetValueOrDefault(k) + 1; return n == 1 ? k : k + " " + n; }
            JObject general = null;
            // names by the slot, so that a formation has the same one in every frame
            foreach (JObject f in Js.Rows(frame["f"]).OrderBy(f => N(f["team"])).ThenBy(f => N(f["slot"])))
            {
                double slot = Js.Num(f["slot"]);
                if (!(N(f["men"]) > 0) || !(slot >= 0) || Js.Num(f["x"]) is double.NaN) continue;
                bool mine = Js.Num(f["team"]) == _own;
                // a recording holds the middle of the men; the wake names the middle of the front rank
                double half = slot < 8 ? N(f["d"]) / 2 : 0, x = N(f["x"]) + N(f["dx"]) * half, y = N(f["y"]) + N(f["dy"]) * half;
                double[] at = _f.FromMap(x, y), face = _f.TurnFromMap(N(f["dx"]), N(f["dy"]));
                if (slot >= 8)
                {
                    if (mine && slot == 8) general = new JObject { ["name"] = OwnTeam["general"], ["at"] = Two(at), ["map"] = Two(new[] { x, y }) };
                    continue;   // the general's and the guard's formations are no ordinary ones
                }
                string kind = Kind(f);
                var o = new JObject { ["name"] = Name(kind, mine), ["slot"] = slot, ["kind"] = kind, ["men"] = f["men"] };
                double[] go = Heading(f, frame, out double speed);
                if (mine || !blind)
                {
                    o["at"] = Two(at); o["map"] = Two(new[] { x, y }); o["facing"] = Two(face, 2); o["width"] = f["w"] ?? -1; o["depth"] = f["d"] ?? -1; o["shape"] = Shape(Js.Str(f["arrangement"]));
                    o["speed"] = Math.Round(speed, 1); o["heading"] = go == null ? null : Two(go, 2);
                }
                // a recording doesn't say who is inside the castle: its defenders are taken to be, the stormers once they are past the gate's line
                if (Siege && Gate() is double[] g && (mine || !blind)) o["where"] = mine != (Js.Str(OwnTeam["side"]) == "attacker") || _f.FromMap(N(f["x"]), N(f["y"]))[0] > g[0] + 5 ? "inside" : "outside";
                if (mine)
                {
                    double men = N(f["men"]);
                    o["had"] = Math.Max(men, _most.GetValueOrDefault((int)slot)); o["fallen"] = -1; o["fled"] = -1;
                    o["order"] = Order(f); o["morale"] = Math.Round(N(f["morale"])); o["running"] = f["routing"] ?? 0; o["shooting"] = Js.Str(f["firing"]) != "HoldYourFire";
                    foreach (string k in new[] { "arrows", "shields", "spears", "javelins", "mounted" }) o[k] = -1;
                    o["captain"] = f["captain"]; o["contact"] = new JArray();
                    own.Add(o);
                }
                else theirs.Add(o);
            }
            if (!blind)
                foreach (JObject o in own.OfType<JObject>())
                    foreach (JObject e in theirs.OfType<JObject>())
                        if (BattlePictures.Block.Between(BattlePictures.Block.Of(o, true, _f), BattlePictures.Block.Of(e, false, _f)) <= 15) ((JArray)o["contact"]).Add(e["name"]);
            return new JObject { ["t"] = frame["t"], ["to_come"] = -1, ["own"] = own, ["theirs"] = theirs, ["general"] = general };
        }

        private static JArray Two(double[] p, int digits = 1) => new JArray(Math.Round(p[0], digits), Math.Round(p[1], digits));

        /// <summary>Which way and how fast it moved in the last seconds: from where it stood a while before.</summary>
        private double[] Heading(JObject f, JObject frame, out double speed)
        {
            speed = 0;
            if (Before == null || Js.Num(frame["t"]) - Js.Num(Before["t"]) > 60) return null;
            JObject was = Js.Rows(Before["f"]).FirstOrDefault(b => Js.Str(b["id"]) == Js.Str(f["id"]) && N(b["men"]) > 0);
            if (was == null) return null;
            double dx = N(f["x"]) - N(was["x"]), dy = N(f["y"]) - N(was["y"]), len = Math.Sqrt(dx * dx + dy * dy), dt = Js.Num(frame["t"]) - Js.Num(Before["t"]);
            speed = len / Math.Max(1, dt);
            if (speed < 0.3) return null;
            return _f.TurnFromMap(dx / len, dy / len);
        }

        private string Order(JObject f)
        {
            string move = Js.Str(f["move"]);
            switch (move)
            {
                case "Move":
                    double tx = Js.Num(f["tx"]), ty = Js.Num(f["ty"]);
                    return double.IsNaN(tx) || double.IsNaN(ty) ? "go" : "go to " + Js.At(_f.FromMap(tx, ty));
                case "ChargeToTarget": case "Charge": return "charge";
                case "Advance": return "advance";
                case "FallBack": return "fall back";
                case "Follow": case "FollowEntity": return "follow";
                case "Retreat": return "retreat";
                case "AttackEntity": return "strike";
                default: return "stop";
            }
        }

        private JArray Zone(JObject moment)
        {
            // the game's own zone isn't in a recording: a stand-in of the same make, back from the front to the field's edge
            double front = Js.Rows(moment["own"]).Select(o => Js.Pair(o["at"])).Where(p => p != null).Select(p => p[0]).DefaultIfEmpty(0).Max() - 10;
            var pts = new[] { new[] { front, -120.0 }, new[] { front, 120.0 }, new[] { front - 150, 120.0 }, new[] { front - 150, -120.0 } };
            return new JArray(pts.Select(p => _f.ToMap(p[0], p[1])).SelectMany(p => new JToken[] { Math.Round(p[0], 1), Math.Round(p[1], 1) }));
        }

        private JArray Changes()
        {
            var lines = new JArray();
            if (Before == null) return lines;
            Dictionary<string, JObject> now = Js.Rows(Moment(Frame, false)["own"]).ToDictionary(o => Js.Str(o["name"]));
            foreach (JObject was in Js.Rows(Moment(Before, false)["own"]))
            {
                string name = Js.Str(was["name"]);
                if (!now.TryGetValue(name, out JObject o)) { lines.Add(name + " is gone"); continue; }
                double lost = N(was["men"]) - N(o["men"]);
                if (lost > 0.03 * N(was["men"]) && lost >= 5) lines.Add(name + " has " + Js.N(lost) + " men fewer than 30 s ago");
            }
            foreach (JObject e in Events.Where(e => Js.Str(e["what"]) == "object" && Js.Num(e["t"]) > Js.Num(Before["t"]) && Js.Num(e["t"]) <= Js.Num(Frame["t"]) && Js.Str(e["to"]) == "destroyed"))
                lines.Add(Js.Str(e["text"]).Split(',')[0] + " is destroyed");
            return lines;
        }

        // ---------- a siege's things ----------

        /// <summary>The outer gate's place, in the army's own metres; null without one.</summary>
        private double[] Gate() => Js.Rows(GroundLine?["objects"]).Where(o => Js.Str(o["kind"]) == "gate").Select(o => _f.FromMap(N(o["x"]), N(o["y"]))).OrderBy(p => p[0]).FirstOrDefault();

        /// <summary>
        /// The objects of the survey as the module would name them: each wall section once (rows closer than 5 m are one, breached if one of them is), engines that stand ready, and
        /// each thing's state at that time.
        /// </summary>
        private JArray ThingsAt(double t)
        {
            var things = new JArray();
            if (!Siege || GroundLine == null) return things;
            var state = new Dictionary<string, JObject>();
            foreach (JObject e in Events.Where(e => Js.Str(e["what"]) == "object" && Js.Num(e["t"]) <= t)) state[Js.Str(e["target"]) ?? ""] = e;
            var names = new Dictionary<string, int>();
            void Add(string name, string kind, JObject o, string st, double width, double[] facing, string side)
            {
                int n = names[name] = names.GetValueOrDefault(name) + 1;
                state.TryGetValue(Js.Str(o["id"]) ?? "", out JObject e);
                double max = N(o["max_hp"]), hp = max > 0 ? N(o["hp"]) / max : -1;
                if (e != null && Js.Str(e["text"]) is string text && text.Contains("hit points"))
                {
                    string[] w = text.Substring(text.IndexOf("hit points", StringComparison.Ordinal) + 10).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (w.Length >= 3 && double.TryParse(w[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double a) && double.TryParse(w[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double b) && b > 0) hp = a / b;
                }
                things.Add(new JObject
                {
                    ["name"] = n == 1 ? name : name + " " + n, ["kind"] = kind, ["side"] = side, ["state"] = st, ["x"] = e?["x"] ?? o["x"], ["y"] = e?["y"] ?? o["y"], ["z"] = o["z"],
                    ["facing"] = new JArray(facing.Select(v => Math.Round(v, 2))), ["width"] = width, ["hp"] = Math.Round(hp, 2), ["crew"] = null
                });
            }
            double[] back = { -_f.Ax, -_f.Ay }, ahead = { _f.Ax, _f.Ay };
            // left and right of the gate, as the stormers see them
            double[] gate = Gate();
            string Side(JObject o) => _f.FromMap(N(o["x"]), N(o["y"]))[1] < (gate?[1] ?? 0) ? "left" : "right";
            const string GateSide = "middle";   // a recording doesn't say on which side the gate is: walls are told by where they lie from it, so it is the middle of them
            List<JObject> rows = Js.Rows(GroundLine["objects"]).ToList();
            var walls = new List<List<JObject>>();
            foreach (JObject o in rows.Where(o => Js.Str(o["kind"]) == "wall"))
            {
                List<JObject> near = walls.FirstOrDefault(w => Math.Abs(N(w[0]["x"]) - N(o["x"])) + Math.Abs(N(w[0]["y"]) - N(o["y"])) < 5);
                if (near == null) walls.Add(near = new List<JObject>());
                near.Add(o);
            }
            foreach (List<JObject> w in walls.Where(w => w.Any(o => Js.Str(o["state"]) == "breached")))
            {
                JObject o = w.First(x => Js.Str(x["state"]) == "breached");
                Add(Side(o) + " wall", "wall", o, "breached", 12, back, Side(o));
            }
            foreach (JObject o in rows)
            {
                string kind = Js.Str(o["kind"]), st = Js.Str(o["state"]), id = Js.Str(o["id"]) ?? "";
                string now = state.TryGetValue(id, out JObject e) ? Js.Str(e["to"]) : st;
                switch (kind)
                {
                    case "gate":
                        double other = rows.Where(x => Js.Str(x["kind"]) == "gate" && x != o).Select(x => _f.FromMap(N(x["x"]), N(x["y"]))[0]).DefaultIfEmpty(double.MaxValue).Min();
                        Add(_f.FromMap(N(o["x"]), N(o["y"]))[0] <= other ? "outer gate" : "inner gate", "gate", o, now == "Closed" ? "shut" : now?.ToLowerInvariant(), 5, back, GateSide);
                        break;
                    case "ladder": Add(Side(o) + " ladder", "ladder", o, now == "OnLand" ? "on the ground" : now == "OnWall" ? "standing" : now == "destroyed" ? "destroyed" : "on the move", 2, ahead, Side(o)); break;
                    case "tower": Add(Side(o) + " tower", "tower", o, now == "destroyed" ? "destroyed" : now == "Open" ? "ramp down" : "on its way", 6, ahead, Side(o)); break;
                    case "ram": Add("ram", "ram", o, now == "destroyed" ? "destroyed" : "on its way", 4, ahead, GateSide); break;
                    case "wall": break;
                    default:
                        if (st == "inactive") break;
                        string engine = kind.Contains("trebuchet") ? "trebuchet" : kind.Contains("ballista") ? "ballista" : "catapult";
                        Add(Js.Str(o["side"]) == Js.Str(OwnTeam["side"]) ? engine : "their " + engine, "engine", o, now == "destroyed" ? "destroyed" : null, 4, Js.Str(o["side"]) == "attacker" ? ahead : back, null);
                        break;
                }
            }
            return things;
        }
    }
}
