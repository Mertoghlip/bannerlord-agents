using System.Text;
using BannerlordAgents.Common;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    // The question for spots, the battle room's half (ontology area battle-spots, contract battle-spots): what the agent asks, the places in the map's files that are worth a look, and
    // the words of the answer. What can really be seen, only the game says (src/BannerlordAgents/Battle/BattleSpots.cs).

    /// <summary>The agent's question, read from its tool call.</summary>
    internal sealed class SpotAsk
    {
        internal const double WithinUsual = 60, WithinLeast = 10, WithinMost = 200;
        internal const int SeeMost = 3, HiddenMost = 4, MenMost = 2000;

        /// <summary>One place, or a formation as it stands, instead of a search.</summary>
        public bool One;
        /// <summary>[ahead, beside] or a name: the middle of the search, or the one place.</summary>
        public JToken At;
        public double Within = WithinUsual;
        public List<JToken> See = new(), Hidden = new();
        public string For;
        public int? Men;
        public double? Width;
        public double[] Face;

        /// <summary>Null when it can't be asked like that; fault says why, for the agent.</summary>
        internal static SpotAsk Read(string tool, JObject args, out string fault)
        {
            fault = null;
            bool one = tool == BattleTools.CheckSpot;
            args ??= new JObject();
            var a = new SpotAsk { One = one };
            string at = one ? "at" : "around";
            a.At = Place(args[at]);
            if (a.At == null) { fault = "\"" + at + "\" is needed: [ahead, beside] in metres, or the name of a formation, a named place, a crossing or a spot"; return null; }
            a.See = Places(args["see"], out bool odd);
            if (a.See.Count == 0 || odd) { fault = "\"see\" is needed: what must be seen from there, each [ahead, beside] or a name"; return null; }
            if (a.See.Count > SeeMost) { fault = "\"see\" can hold " + SeeMost + " at most"; return null; }
            a.Hidden = Places(args["hidden_from"], out odd);
            if (odd) { fault = "\"hidden_from\" holds something that is neither [ahead, beside] nor a name"; return null; }
            if (a.Hidden.Count > HiddenMost) { fault = "\"hidden_from\" can hold " + HiddenMost + " at most"; return null; }
            a.For = Js.Str(args["for"]) is string f && f.Trim().Length > 0 ? f.Trim() : null;
            if (Js.Num(args["men"]) is double m && !double.IsNaN(m))
            {
                if (m < 1 || m > MenMost) { fault = "\"men\" must lie between 1 and " + MenMost; return null; }
                a.Men = (int)m;
            }
            if (a.For == null && a.Men == null && !(one && a.At.Type == JTokenType.String)) { fault = "say who shall stand there: \"for\", one of your formations, or \"men\", how many"; return null; }
            if (Js.Num(args["width"]) is double w && !double.IsNaN(w))
            {
                if (w < 1 || w > 300) { fault = "\"width\" must lie between 1 and 300 m"; return null; }
                a.Width = w;
            }
            if (Js.Num(args["within"]) is double r && !double.IsNaN(r)) a.Within = Math.Max(WithinLeast, Math.Min(WithinMost, r));
            if (Js.Pair(args["face"]) is double[] d && d[0] * d[0] + d[1] * d[1] > 1e-6) a.Face = d;
            return a;
        }

        private static JToken Place(JToken t) => Js.Pair(t) != null ? t.DeepClone() : t?.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)t) ? new JValue(((string)t).Trim()) : null;

        private static List<JToken> Places(JToken t, out bool odd)
        {
            odd = false;
            var l = new List<JToken>();
            if (t == null || t.Type == JTokenType.Null) return l;
            if (Place(t) is JToken one) { l.Add(one); return l; }
            if (t is not JArray a) { odd = true; return l; }
            foreach (JToken x in a) { JToken p = Place(x); if (p == null) odd = true; else l.Add(p); }
            return l;
        }
    }

    /// <summary>A place found in the map's files that is worth a look in the game. All on the map, x, y, z.</summary>
    internal sealed class Candidate
    {
        public double[] At, Face;
        public double Width;
        /// <summary>How many of the men have ground under their feet there, in line.</summary>
        public int Room;
        /// <summary>Where six of them would stand, spread over the block.</summary>
        public List<double[]> Stands = new();
        public double Score;
        /// <summary>Something of what must be seen lies in reach from there; also true when nobody there has anything to shoot, for then seeing is all there is.</summary>
        public bool InReach;
    }

    /// <summary>What bounds a search besides the ground: the field's edge, and how far those who shoot reach (m; 0: nothing to shoot, or not known).</summary>
    internal sealed class SpotLimits
    {
        public Func<double, double, bool> Field;
        public double Range;
        /// <summary>Of those the spot hides from, in the order asked.</summary>
        public List<double> Reach;
        /// <summary>It is a castle, where a way along the top of a wall has the wall's body under it.</summary>
        public bool Walls;
    }

    internal static class SpotFinder
    {
        internal const int StandsMost = 6;
        private const double Eyes = 1.7, Breast = 1.2;
        /// <summary>The most places the files are asked for; a larger area is gone over in wider steps.</summary>
        private const int LookedMost = 1500;
        /// <summary>20, 40 and 60 degrees to either side (battle-spots.turn-most).</summary>
        private static readonly double[] Turns = new[] { 20, -20, 40, -40, 60, -60 }.Select(d => d * Math.PI / 180).ToArray();
        /// <summary>On a wall the men of one block stand at most so much higher or lower than the middle of its front (m).</summary>
        private const double SameWalk = 2;

        /// <summary>
        /// The places in an area by what the files let expect, the best first: how much of what must be seen lies open and in reach, by the share of the men who have room, less how much
        /// of the spot lies open to those it hides from and in their reach. No two closer than half a front, 10 m at least. looked: how many places men can stand at were gone over.
        /// </summary>
        internal static List<Candidate> Find(FieldMap map, double[] middle, double within, List<List<double[]>> see, List<List<double[]>> hidden, int men, double width, double file, double rank, int most, out int looked, SpotLimits limits = null)
        {
            looked = 0;
            var all = new List<Candidate>();
            double step = Math.Max(3, within * Math.Sqrt(Math.PI / LookedMost));
            int n = (int)Math.Ceiling(within / step);
            double[] aim = Middle(see);
            for (int iy = -n; iy <= n; iy++)
                for (int ix = -n; ix <= n; ix++)
                {
                    double x = middle[0] + ix * step, y = middle[1] + iy * step, dx = x - middle[0], dy = y - middle[1];
                    if (dx * dx + dy * dy > within * within) continue;
                    if (limits?.Field != null && !limits.Field(x, y)) continue;
                    foreach (double z in map.StandAt(x, y))
                    {
                        looked++;
                        double fx = aim[0] - x, fy = aim[1] - y, far = Math.Sqrt(fx * fx + fy * fy);
                        double[] face = far < 1 ? new[] { 1.0, 0 } : new[] { fx / far, fy / far };
                        Candidate c = At(map, x, y, z, face, men, width, file, rank, limits?.Field, limits?.Walls == true);
                        if (c == null) continue;
                        // a wall seldom runs square to the target: there the block may be turned a little, when more men find room that way
                        if (limits?.Walls == true)
                            foreach (double turn in Turns)
                            {
                                if (c.Room >= men) break;
                                double cos = Math.Cos(turn), sin = Math.Sin(turn);
                                Candidate t = At(map, x, y, z, new[] { face[0] * cos - face[1] * sin, face[0] * sin + face[1] * cos }, men, width, file, rank, limits.Field, true);
                                if (t != null && t.Room > c.Room) c = t;
                            }
                        double[] seen = Open(map, c, see, true, limits?.Walls == true, _ => limits?.Range ?? 0), found = Open(map, c, hidden, false, limits?.Walls == true, i => limits?.Reach != null && i < limits.Reach.Count ? limits.Reach[i] : 0);
                        // what is seen but out of reach counts a little, so that something is told where nothing is in reach
                        c.InReach = seen[1] > 0;
                        c.Score = (seen[1] + 0.05 * seen[0]) * c.Room / Math.Max(1, men) - found[1] + 0.0005 * (z - aim[2]);
                        all.Add(c);
                    }
                }
            // places with room for all come before those with room for some, and those with something in reach before the others, however exposed they are
            List<Candidate> order = all.OrderByDescending(c => c.Room >= men).ThenByDescending(c => c.InReach).ThenByDescending(c => c.Score).ToList();
            var best = new List<Candidate>();
            double apart = Math.Max(10, width / 2);
            foreach (Candidate c in order)
            {
                if (best.Count >= most) break;
                if (best.Any(b => Math.Abs(b.At[2] - c.At[2]) < 3 && Far(b.At, c.At) < apart)) continue;
                best.Add(c);
            }
            return best;
        }

        /// <summary>
        /// One place measured: its room, and where some of the men would stand. z: which floor, null for the lowest. Null when nobody can stand there. walls: it is a castle, where the
        /// ground can be followed from a wall down a stair into the yard: men count only where they stand as the middle of the front does, up on the wall or down on the ground.
        /// </summary>
        internal static Candidate At(FieldMap map, double x, double y, double? z, double[] face, int men, double width, double file, double rank, Func<double, double, bool> field = null, bool walls = false)
        {
            if (field != null && !field(x, y)) return null;
            List<double> floors = map.StandAt(x, y);
            if (floors.Count == 0) return null;
            double h = z.HasValue ? floors.OrderBy(f => Math.Abs(f - z.Value)).First() : floors[0];
            if (z.HasValue && Math.Abs(h - z.Value) > 1.5) return null;
            file = Math.Max(0.5, file); rank = Math.Max(0.5, rank);
            int files = Math.Max(1, (int)(width / file) + 1), ranks = (men + files - 1) / files;
            double rx = face[1], ry = -face[0];   // to the right of those who face that way
            double? bare = walls ? map.HeightAt(x, y) : null;
            bool up = bare.HasValue && h - bare.Value > MapFiles.WallAbove;
            bool Alike(double px, double py, double g)
            {
                if (!walls) return true;
                double? below = map.HeightAt(px, py);
                if (bare == null || below == null) return Math.Abs(g - h) <= SameWalk;   // without the bare ground's height a wall can't be told from a slope
                return g - below.Value > MapFiles.WallAbove == up && (!up || Math.Abs(g - h) <= SameWalk);
            }
            // from the middle of the front the ground is followed from man to man, so that a drop or a wall ends it; one missing place (a trunk, a stone) doesn't
            var at = new Dictionary<(int, int), double[]>();
            var turn = new Queue<(int f, int r)>();
            int mid = files / 2;
            at[(mid, 0)] = new[] { x, y, h };
            turn.Enqueue((mid, 0));
            while (turn.Count > 0)
            {
                (int f, int r) q = turn.Dequeue();
                double[] from = at[q];
                foreach ((int df, int dr) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    for (int far = 1; far <= 2; far++)
                    {
                        (int, int) k = (q.f + df * far, q.r + dr * far);
                        if (k.Item1 < 0 || k.Item1 >= files || k.Item2 < 0 || k.Item2 >= ranks) break;
                        if (at.ContainsKey(k)) break;
                        double px = x + rx * (k.Item1 - mid) * file - face[0] * k.Item2 * rank, py = y + ry * (k.Item1 - mid) * file - face[1] * k.Item2 * rank;
                        if (field != null && !field(px, py)) continue;
                        double can = 0.7 * far * (df != 0 ? file : rank) + 0.3, best = double.NaN;
                        foreach (double g in map.StandAt(px, py)) if (Math.Abs(g - from[2]) <= can && Alike(px, py, g) && !(Math.Abs(best - from[2]) <= Math.Abs(g - from[2]))) best = g;
                        if (double.IsNaN(best)) continue;
                        at[k] = new[] { px, py, best };
                        turn.Enqueue(k);
                        break;
                    }
            }
            List<KeyValuePair<(int f, int r), double[]>> stand = at.OrderBy(p => p.Key.Item2).ThenBy(p => Math.Abs(p.Key.Item1 - mid)).Take(men).ToList();
            var c = new Candidate { At = at[(mid, 0)], Face = face, Width = width, Room = stand.Count };
            // six men spread over the block: both ends and the middle of the front and of the last rank; the first three already lie as far apart as they can
            List<KeyValuePair<(int f, int r), double[]>> front = stand.Where(p => p.Key.r == 0).OrderBy(p => p.Key.f).ToList();
            List<KeyValuePair<(int f, int r), double[]>> rear = stand.GroupBy(p => p.Key.r).OrderByDescending(g => g.Key).First().OrderBy(p => p.Key.f).ToList();
            foreach (KeyValuePair<(int f, int r), double[]> p in new[] { front[0], front[^1], rear[rear.Count / 2], front[front.Count / 2], rear[0], rear[^1] })
                if (!c.Stands.Contains(p.Value)) c.Stands.Add(p.Value);
            return c;
        }

        /// <summary>
        /// By the ground alone: the share of lines between the spot and the points that no hill cuts, and the share of those that are in reach too; the mean over all that was asked. out_:
        /// from the spot, else towards it. range: how far the shooters shoot, 0 when they have nothing to shoot: then seeing counts alone.
        /// </summary>
        private static double[] Open(FieldMap map, Candidate c, List<List<double[]>> asked, bool out_, bool walls, Func<int, double> range)
        {
            var sum = new double[2];
            for (int k = 0; k < asked.Count; k++)
            {
                int open = 0, near = 0, all = 0;
                double most = range(k);
                for (int i = 0; i < c.Stands.Count && i < 3; i++)
                    foreach (double[] p in asked[k])
                    {
                        all++;
                        double[] s = c.Stands[i];
                        if (!Clear(map, s, s[2] + (out_ ? Eyes : Breast), p, p[2] + (out_ ? Breast : Eyes), walls)) continue;
                        open++;
                        double up = p[2] - s[2], flat = Far(s, p);
                        if (!(most > 0) || flat * flat + up * up <= most * most) near++;
                    }
                if (all > 0) { sum[0] += (double)open / all / asked.Count; sum[1] += (double)near / all / asked.Count; }
            }
            return sum;
        }

        private static bool Clear(FieldMap map, double[] a, double az, double[] b, double bz, bool walls)
        {
            double d = Far(a, b);
            int n = (int)(d / (walls ? 1.5 : 3));
            for (int i = 1; i < n; i++)
            {
                double t = (double)i / n, x = a[0] + (b[0] - a[0]) * t, y = a[1] + (b[1] - a[1]) * t, z = az + (bz - az) * t;
                double? ground = map.HeightAt(x, y);
                if (ground > z) return false;
                // one floor well above the bare ground, and the line below it: the wall itself. Two floors are an arch or a passage, and there it may go through
                if (walls && ground.HasValue && map.StandAt(x, y) is { Count: 1 } floor && floor[0] - ground.Value > 2 && z < floor[0] - 0.1) return false;
            }
            return true;
        }

        private static double Far(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

        internal static double[] Middle(List<List<double[]>> asked)
        {
            List<double[]> all = asked.SelectMany(p => p).ToList();
            return all.Count == 0 ? new double[3] : new[] { all.Average(p => p[0]), all.Average(p => p[1]), all.Average(p => p[2]) };
        }
    }

    /// <summary>One question from its reading to the answer's words. look: puts a question to the module and gives its answer, null when none came in time.</summary>
    internal sealed class SpotSearch
    {
        private readonly Battle _b;
        private readonly Settings _c;
        private readonly FieldMap _map;
        private readonly Func<JObject, JObject> _look;
        private readonly Frame _f;
        private JObject _moment;

        public SpotSearch(Battle b, Settings c, FieldMap map, Func<JObject, JObject> look) { _b = b; _c = c; _map = map; _look = look; _f = Frame.Of(b.Frame); }

        private sealed class Fault : Exception { public Fault(string m) : base(m) { } }
        private sealed class NoAnswer : Exception { }

        /// <summary>counted: the game was asked, so it counts among the questions of this answer.</summary>
        public string Answer(SpotAsk ask, out bool counted)
        {
            counted = false;
            try { return Go(ask, ref counted); }
            catch (Fault e) { return "That can't be asked: " + e.Message + "."; }
            catch (NoAnswer)
            {
                counted = false;
                return "The game has not answered within " + Js.N(BattleTools.SpotSeconds) + " seconds; it may be standing still, paused by the player. Nothing could be looked at. This doesn't count as one of your questions.";
            }
        }

        private Fault Closed() => new Fault("this field's files can't be used" + (string.IsNullOrEmpty(_b.MapWhy) ? "" : " (" + _b.MapWhy + ")") + ", so no places can be found on it; only your own formations can be looked at, as they stand");

        /// <summary>The name of a place or an earlier spot, and not of a formation.</summary>
        private bool Place(string name)
        {
            static bool Same(string a, string b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
            lock (_b.Spots) if (_b.Spots.Keys.Any(k => Same(k, name))) return true;
            return Js.Rows(_b.Ground?["things"]).Any(t => Same(Js.Str(t["name"]), name));
        }

        private string Go(SpotAsk ask, ref bool counted)
        {
            // what this field doesn't allow is said at once: the game can stand still, and then no answer of its would ever come to say it
            if (_map?.Faces == null && !(ask.One && ask.At.Type == JTokenType.String && !Place((string)ask.At))) throw Closed();
            // first the formations as they stand at this moment: the places in the message can be minutes old
            string who = ask.For ?? (ask.One && ask.At.Type == JTokenType.String && Row("own", (string)ask.At, _b.Last) != null ? (string)ask.At : null);
            JObject told = Look(new JObject { ["for"] = who, ["hidden"] = new JArray(ask.Hidden.Where(t => t.Type == JTokenType.String && (Row("own", (string)t, _b.Last) ?? Row("theirs", (string)t, _b.Last))?["at"] != null).Select(t => new JObject { ["name"] = t.DeepClone() })) });
            _moment = told["moment"] as JObject ?? _b.Last ?? new JObject();
            if (ask.For != null && Row("own", ask.For, _moment) == null) throw new Fault("\"for\" must be one of your own formations, and you have none called \"" + ask.For + "\"");
            JObject m = told["for"] as JObject;
            int men = ask.Men ?? (int)Or(Js.Num(m?["men"]), 0);
            double file = Or(Js.Num(m?["file"]), 1.52), rank = Or(Js.Num(m?["rank"]), 1.56), range = Or(Js.Num(m?["range"]), 0);
            double width = ask.Width ?? (Js.Num(m?["width"]) > 0 ? Js.Num(m["width"]) : (Math.Ceiling(2 * Math.Sqrt(Math.Max(1, men))) - 1) * file);
            var see = ask.See.Select(t => Target(t)).ToList();
            var hidden = ask.Hidden.Select(t => Target(t)).ToList();
            var question = new JObject { ["for"] = who, ["men"] = men, ["one"] = ask.One, ["see"] = new JArray(see.Select(t => t.Aim)), ["hidden"] = new JArray(hidden.Select(t => t.Aim)) };
            List<List<double[]>> seePoints = see.Select(t => t.Points).ToList();

            // a formation as it stands: its own men are the ones who look
            if (ask.One && ask.At.Type == JTokenType.String && Row("own", (string)ask.At, _moment) != null)
            {
                question["try"] = new JArray(new JObject { ["of"] = (string)ask.At, ["face"] = Facing((string)ask.At) });
                question["keep"] = true;
                counted = true;
                JObject now = Look(question);
                JObject only = Js.Rows(now["spots"]).FirstOrDefault() ?? throw new Fault(Js.Str(now["why"]) ?? "the game told nothing");
                if (Js.Str(only["no"]) is string cant) return "It can't be told: " + cant + ".";
                var sb = new StringBuilder((string)ask.At + " as it stands now, " + Js.N(Js.Num(_moment["t"])) + " s into the battle:\n");
                Told(sb, only, ask, null, men, now, null);
                Basis(sb, ask, who, range, now, null);
                return sb.ToString();
            }
            if (men < 1) throw new Fault("it isn't known how many men shall stand there");
            if (_map?.Faces == null) throw Closed();
            double[] at = Resolve(ask.At, out _, out double? floor);
            // with only a number of men the way is looked for from the nearest formation of its own, and the answer says from which
            string from = who ?? Js.Rows(_moment["own"]).Where(r => Js.Pair(r["at"]) != null).OrderBy(r => { double[] p = Js.Pair(r["at"]), q = _f.ToMap(p[0], p[1]); return (q[0] - at[0]) * (q[0] - at[0]) + (q[1] - at[1]) * (q[1] - at[1]); }).Select(r => Js.Str(r["name"])).FirstOrDefault();
            if (who == null && from != null) question["from"] = from;
            List<double[]> edge = Js.Points(_b.Ground?["edge"]);
            Func<double, double, bool> field = edge.Count >= 3 ? (x, y) => GroundPieces.Inside(edge, x, y) : null;
            var tried = new List<Candidate>();
            int looked = 0;
            counted = true;
            if (ask.One)
            {
                double[] aim = SpotFinder.Middle(seePoints), face = ask.Face != null ? _f.TurnToMap(ask.Face[0], ask.Face[1]) : Unit(aim[0] - at[0], aim[1] - at[1]);
                Candidate c = SpotFinder.At(_map, at[0], at[1], floor, face, men, width, file, rank, field, _b.Siege);
                if (c == null) return "Nobody can stand at " + Said(ask.At) + ", no way leads there, or it lies outside the field, by the map's files.";
                tried.Add(c);
            }
            else
            {
                tried = SpotFinder.Find(_map, at, ask.Within, seePoints, hidden.Select(t => t.Points).ToList(), men, width, file, rank, _c.SpotsTried, out looked,
                    new SpotLimits { Field = field, Range = range, Walls = _b.Siege, Reach = ask.Hidden.Select(t => t.Type == JTokenType.String ? Or(Js.Num((told["reach"] as JObject)?.GetValue((string)t, StringComparison.OrdinalIgnoreCase)), 0) : 0).ToList() });
                if (tried.Count == 0) return "There is no place within " + Js.N(ask.Within) + " m of " + Said(ask.At) + " where men can stand, by the map's files.";
                // a first look at each with a few lines, by which the best are chosen
                question["points"] = Math.Min(5, _c.SpotPoints);
                question["try"] = new JArray(tried.Select(c => Try(c, 3)));
                JObject first = Look(question);
                List<JObject> rows = Js.Rows(first["spots"]).ToList();
                if (rows.Count == 0) throw new Fault(Js.Str(first["why"]) ?? "the game told nothing");
                List<(Candidate c, bool reach, double s)> good = rows.Take(tried.Count).Select((r, i) => (tried[i], Reached(r), Score(r, tried[i], men))).Where(p => p.Item3 > double.MinValue).ToList();
                if (good.Count == 0) return "None of the " + rows.Count + " places looked at within " + Js.N(ask.Within) + " m of " + Said(ask.At) + " can be used: " + string.Join("; ", rows.Select(r => Js.Str(r["no"]) ?? "nothing of the target can be seen from there").GroupBy(w => w).Select(g => g.Count() + " times " + g.Key)) + ".";
                tried = good.OrderByDescending(p => p.c.Room >= men).ThenByDescending(p => p.reach).ThenByDescending(p => p.s).Take(_c.SpotsShown).Select(p => p.c).ToList();
            }
            question["points"] = _c.SpotPoints;
            question["try"] = new JArray(tried.Select(c => Try(c, SpotFinder.StandsMost)));
            question["keep"] = true;
            JObject last = Look(question);
            List<JObject> spots = Js.Rows(last["spots"]).Take(tried.Count).ToList();
            if (spots.Count == 0) throw new Fault(Js.Str(last["why"]) ?? "the game told nothing");
            var say = new StringBuilder();
            if (ask.One)
            {
                if (Js.Str(spots[0]["no"]) is string cant) return Said(ask.At) + ": " + cant + ".";
                say.Append(Said(ask.At)).Append(", looked at ").Append(Js.N(Js.Num(_moment["t"]))).Append(" s into the battle:\n");
            }
            else say.Append("Spots within ").Append(Js.N(ask.Within)).Append(" m of ").Append(Said(ask.At)).Append(", ").Append(Js.N(Js.Num(_moment["t"]))).Append(" s into the battle:\n");
            bool named = false;
            foreach ((JObject r, Candidate c) in spots.Select((r, i) => (r, c: tried[i])).Where(p => Js.Str(p.r["no"]) == null).OrderByDescending(p => p.c.Room >= men).ThenByDescending(p => Reached(p.r)).ThenByDescending(p => Score(p.r, p.c, men)))
            {
                string name = Js.Str(r["name"]);
                if (name != null && r["at"] is JArray p && p.Count == 3) { _b.KeepSpot(name, p.Select(Js.Num).ToArray()); named = true; }
                Told(say, r, ask, c, men, last, who == null ? from : null);
            }
            if (!named) say.Append("none; at the second look nobody could stand at any of them.\n");
            Basis(say, ask, who, range, last, ask.One ? null : looked + " places men can get to were gone over in the map's files, and the best " + _c.SpotsTried + " at most looked at in the game. ");
            return say.ToString();
        }

        /// <summary>
        /// By what the game saw: the share of the targets that is seen and in reach, by the men who have room, less the share of the spot that the others see and reach. Without anything
        /// to shoot, seeing counts alone. The least number there is when nobody can get there, or nothing can be seen; what is seen but out of reach counts a little.
        /// </summary>
        private static double Score(JObject r, Candidate c, int men)
        {
            if (Js.Str(r["no"]) != null) return double.MinValue;
            double Share(JToken rows, bool reached)
            {
                List<JObject> l = Js.Rows(rows).ToList();
                return l.Count == 0 ? 0 : l.Average(s => { double lines = Js.Num(s["lines"]), reach = Js.Num(s["in_range"]); return lines > 0 ? (reached && reach >= 0 ? reach : Js.Num(s["free"])) / lines : 0; });
            }
            double seen = Share(r["see"], false);
            return seen <= 0 ? double.MinValue : (Share(r["see"], true) + 0.05 * seen) * c.Room / Math.Max(1, men) - Share(r["hidden"], true);
        }

        /// <summary>Something of the target is in reach, or nobody there has anything to shoot.</summary>
        private static bool Reached(JObject r) => Js.Rows(r["see"]).Any(s => Js.Num(s["in_range"]) != 0);

        private static JObject Try(Candidate c, int stands)
        {
            int n = Math.Min(stands, c.Stands.Count);
            return new JObject
            {
                ["at"] = Spot(c.At), ["face"] = new JArray(Math.Round(c.Face[0], 4), Math.Round(c.Face[1], 4)), ["width"] = Math.Round(c.Width, 1), ["room"] = c.Room,
                ["stands"] = new JArray(c.Stands.Take(n).Select(Spot))
            };
        }

        private static JArray Spot(double[] p) => new JArray(p.Select(v => Math.Round(v, 2)));
        private static double Or(double v, double otherwise) => double.IsNaN(v) ? otherwise : v;
        private static double[] Unit(double x, double y) { double l = Math.Sqrt(x * x + y * y); return l < 1e-6 ? new[] { 1.0, 0 } : new[] { x / l, y / l }; }

        private JObject Look(JObject q)
        {
            q["what"] = "spots";
            JObject o = _look((JObject)q.DeepClone());
            if (o == null) throw new NoAnswer();
            if (Js.Str(o["why"]) is string why && Js.Rows(o["spots"]).All(r => Js.Str(r["no"]) != null)) throw new Fault(why);
            return o;
        }

        // ---------- names and places ----------

        private static JObject Row(string side, string name, JObject moment) => name == null || moment == null ? null : Js.Rows(moment[side]).FirstOrDefault(r => string.Equals(Js.Str(r["name"])?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

        private JArray Facing(string own) => Js.Pair(Row("own", own, _moment)?["facing"]) is double[] d ? new JArray(_f.TurnToMap(d[0], d[1])) : null;

        private string Said(JToken t) => t is JArray a ? Js.At(new[] { Js.Num(a[0]), Js.Num(a[1]) }) : (string)t;

        /// <summary>A place on the map; what: the formation of that name, null for another thing. floor: its height where the name brings one.</summary>
        private double[] Resolve(JToken t, out JObject formation, out double? floor)
        {
            formation = null;
            floor = null;
            if (t is JArray a) return _f.ToMap(Js.Num(a[0]), Js.Num(a[1]));
            string name = (string)t;
            formation = Row("own", name, _moment) ?? Row("theirs", name, _moment);
            if (formation != null)
            {
                double[] at = Js.Pair(formation["at"]);
                if (at == null) throw new Fault("where " + name + " stands isn't known before the fight begins; name a place instead");
                if (Js.Num(formation["z"]) is double high && !double.IsNaN(high)) floor = high;
                return _f.ToMap(at[0], at[1]);
            }
            double[] spot;
            lock (_b.Spots) _b.Spots.TryGetValue(name, out spot);
            if (spot != null) { floor = spot[2]; return new[] { spot[0], spot[1] }; }
            JObject thing = Js.Rows(_b.Ground?["things"]).FirstOrDefault(r => string.Equals(Js.Str(r["name"])?.Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (thing != null && !double.IsNaN(Js.Num(thing["x"])) && !double.IsNaN(Js.Num(thing["y"])))
            {
                if (Js.Num(thing["z"]) is double z && !double.IsNaN(z) && z != 0) floor = z;
                return new[] { Js.Num(thing["x"]), Js.Num(thing["y"]) };
            }
            if (!_b.Siege && Battle.NamesCrossing(name))
            {
                CrossingsNow now = _b.CrossingsNow();
                if (now.Found != null && _b.CrossingAt(name) is double[] crossing) { floor = crossing[2]; return new[] { crossing[0], crossing[1] }; }
                if (now.Searching) throw new Fault("the crossings of this field are still being looked for, so there is none called \"" + name + "\" yet");
                if (now.Found == null) throw new Fault("the crossings of this field aren't known, so there is none called \"" + name + "\"");
            }
            throw new Fault("there is nothing called \"" + name + "\" on this field");
        }

        /// <summary>What must be seen, or whom to hide from: for the game a formation's name or some points; for the search in the files points in either case.</summary>
        private (JObject Aim, List<double[]> Points) Target(JToken t)
        {
            double[] at = Resolve(t, out JObject f, out double? floor);
            var points = new List<double[]>();
            void Add(double x, double y, double? near, bool must = true)
            {
                List<double> floors = _map?.StandAt(x, y) ?? new List<double>();
                if (must && floors.Count == 0 && near == null && _map?.HeightAt(x, y) == null) throw new Fault("this field's heights aren't known, so a place in metres can't be looked at; name a formation");
                double z = floors.Count == 0 ? near ?? _map?.HeightAt(x, y) ?? 0 : near.HasValue ? floors.OrderBy(h => Math.Abs(h - near.Value)).First() : floors[0];
                points.Add(new[] { x, y, z });
            }
            if (f != null)
            {
                double w = Or(Js.Had(f["width"]), 10), d = Or(Js.Had(f["depth"]), 5);
                double[] face = Js.Pair(f["facing"]) is double[] g ? _f.TurnToMap(g[0], g[1]) : new[] { 1.0, 0 };
                foreach ((double side, double back) in new[] { (0.0, 0.0), (-0.4, 0.2), (0.4, 0.2), (0.0, 0.9) }) Add(at[0] + face[1] * side * w - face[0] * back * d, at[1] - face[0] * side * w - face[1] * back * d, floor, false);   // for the search alone: the game looks at the men themselves
                return (new JObject { ["name"] = Js.Str(f["name"]) }, points);
            }
            // a place: its middle and a ring of 4 m round it, on the same floor
            Add(at[0], at[1], floor);
            double z0 = points[0][2];
            for (int i = 0; i < _c.SpotPoints - 1; i++)
            {
                double turn = 2 * Math.PI * i / Math.Max(1, _c.SpotPoints - 1), x = at[0] + 4 * Math.Cos(turn), y = at[1] + 4 * Math.Sin(turn);
                if (_map != null && _map.StandAt(x, y).Any(h => Math.Abs(h - z0) < 1.5)) Add(x, y, z0);
            }
            return (new JObject { ["points"] = new JArray(points.Select(Spot)) }, points);
        }

        // ---------- the words ----------

        private void Told(StringBuilder sb, JObject r, SpotAsk ask, Candidate c, int men, JObject answer, string from)
        {
            double[] p = (r["at"] as JArray)?.Select(Js.Num).ToArray();
            sb.Append("- ").Append(Js.Str(r["name"]) ?? "the place").Append(p == null ? "" : ", at " + Js.At(_f.FromMap(p[0], p[1])));
            if (r["inside"]?.Type == JTokenType.Boolean)
            {
                double up = p != null && p.Length == 3 && _map?.HeightAt(p[0], p[1]) is double bare ? p[2] - bare : 0;
                sb.Append(Js.Yes(r["inside"]) ? ", inside the castle" : ", outside the castle").Append(up > MapFiles.WallAbove ? ", " + Js.N(up) + " m above the bare ground" : "");
            }
            sb.Append(". ");
            List<JObject> see = Js.Rows(r["see"]).ToList(), hidden = Js.Rows(r["hidden"]).ToList();
            for (int i = 0; i < see.Count && i < ask.See.Count; i++) Seen(sb, "To " + Said(ask.See[i]), see[i], "in reach of its bows", true);
            for (int i = 0; i < hidden.Count && i < ask.Hidden.Count; i++) Seen(sb, "From " + Said(ask.Hidden[i]), hidden[i], "in reach of their bows", false);
            if (c != null)
            {
                sb.Append(c.Room >= men ? "Room for all " + men + " men" : "Room for " + c.Room + " of " + men + " men").Append(Wide(ask, c)).Append(", facing ").Append(Js.At(_f.TurnFromMap(c.Face[0], c.Face[1]), 1)).Append(". ");
                double way = Js.Num(r["way"]), pace = Js.Num((answer["for"] as JObject ?? answer["from"] as JObject)?["pace"]);
                if (!double.IsNaN(way)) sb.Append("The way there is ").Append(Js.N(way)).Append(" m").Append(pace > 0.3 ? ", about " + Js.N(way / pace) + " s in line" : "").Append(from == null ? "" : ", for " + from + ", the nearest of your formations").Append(". ");
                else if (from == null && answer["for"] is not JObject) sb.Append("Whether a way leads there isn't known. ");
            }
            sb.Append(Front(r["front"] as JArray)).Append('\n');
        }

        /// <summary>How wide they stand there. A width the question named is said to be that one, and beside it how wide the ground is (battle-spots.width-asked).</summary>
        private string Wide(SpotAsk ask, Candidate c)
        {
            if (!ask.Width.HasValue) return ", " + Js.N(c.Width) + " m wide";
            string s = " in the " + Js.N(c.Width) + " m of width you asked for";
            double? beside = _b.Siege ? null : _b.Beside(c.At[0], c.At[1], c.Face[0], c.Face[1]);
            return beside is not double w || w <= 0 ? s : s + "; side by side the ground there is " + (w >= 200 ? "more than 200" : Js.N(Math.Round(w))) + " m wide";
        }

        private static void Seen(StringBuilder sb, string what, JObject s, string reach, bool from)
        {
            double lines = Js.Num(s["lines"]), free = Js.Num(s["free"]), near = Js.Num(s["in_range"]), above = Js.Num(s["above"]);
            sb.Append(what).Append(": ").Append(Js.N(free)).Append(" of ").Append(Js.N(lines)).Append(" sight lines are free").Append(near >= 0 ? near == 0 && free > 0 ? ", but none of them " + reach : ", " + Js.N(near) + " of them " + reach : "")
              .Append("; ").Append(Js.N(Js.Num(s["near"]))).Append(" to ").Append(Js.N(Js.Num(s["far"]))).Append(" m away");
            if (from && !double.IsNaN(above)) sb.Append(Math.Abs(above) < 0.5 ? ", as high" : ", " + Js.N(Math.Abs(above), 1) + " m " + (above > 0 ? "above it" : "below it"));
            sb.Append(". ");
        }

        /// <summary>What lies in front, out to 50 m: water, ground nobody can cross, how it falls or rises, and where it is steep.</summary>
        internal static string Front(JArray rows)
        {
            List<double[]> l = rows?.OfType<JArray>().Select(a => a.Select(Js.Num).ToArray()).Where(a => a.Length >= 4 && a.All(double.IsFinite)).ToList();
            if (l == null || l.Count == 0) return "What lies in front isn't known.";
            var say = new List<string>();
            void Stretch(Func<double[], bool> holds, Func<List<double[]>, string> words)
            {
                for (int i = 0; i < l.Count; i++)
                {
                    if (!holds(l[i])) continue;
                    int from = i;
                    while (i + 1 < l.Count && holds(l[i + 1])) i++;
                    say.Add(words(l.GetRange(from, i - from + 1)) + " from " + Js.N(from == 0 ? 0 : l[from - 1][0]) + " to " + Js.N(l[i][0]) + " m");
                }
            }
            Stretch(a => a[2] > 0.2, s => "water up to " + Js.N(s.Max(a => a[2]), 1) + " m deep, which men " + (s.All(a => a[3] > 0.5) ? "can wade," : "can't cross everywhere,"));
            Stretch(a => a[2] <= 0.2 && a[3] < 0.5, s => "ground nobody can cross");
            double[] low = l.OrderBy(a => a[1]).First(), high = l.OrderByDescending(a => a[1]).First();
            if (low[1] <= -1.5) say.Add("the ground falls to " + Js.N(-low[1], 1) + " m below the spot at " + Js.N(low[0]) + " m");
            if (high[1] >= 1.5) say.Add("the ground rises to " + Js.N(high[1], 1) + " m above the spot at " + Js.N(high[0]) + " m");
            var steep = new HashSet<double[]>(ReferenceEqualityComparer.Instance);
            double was = 0, d0 = 0;
            foreach (double[] a in l) { if (Math.Abs(a[1] - was) / Math.Max(0.1, a[0] - d0) >= 0.6) steep.Add(a); was = a[1]; d0 = a[0]; }
            Stretch(steep.Contains, s => "it is steep (more than 30 degrees)");
            return "In front: " + (say.Count == 0 ? "open ground, nearly level, for " + Js.N(l[^1][0]) + " m" : string.Join("; ", say)) + ".";
        }

        private void Basis(StringBuilder sb, SpotAsk ask, string who, double range, JObject answer, string found)
        {
            if (found != null) sb.Append(found).Append("They stand in this order: first those with room for all the men, among them first those with something in reach, then by the share of the target that is seen and in reach, less the share of the spot that those it hides from see and reach. ");
            if (who != null) sb.Append(range > 0 ? "Bows of " + who + " reach " + Js.N(range) + " m on average. " : "No bow of " + who + " has anything to shoot, so only seeing counts. ");
            if (answer["reach"] is JObject reach)
                foreach (JProperty p in reach.Properties().Where(p => !string.Equals(p.Name, who, StringComparison.OrdinalIgnoreCase))) sb.Append(Js.Num(p.Value) > 0 ? "Bows of " + p.Name + " reach " + Js.N(Js.Num(p.Value)) + " m. " : "No bow of " + p.Name + " has anything to shoot. ");
            sb.Append("A sight line runs straight, in the field as it is loaded, from the eyes of a man in the block to the breast of one of the others: ground, trunks, houses and walls cut it. Men in between and the arc of an arrow are not counted. All of this holds only as long as nobody moves.");
            if (!(ask.One && Js.Rows(answer["spots"]).All(r => Js.Str(r["name"]) == (string)(ask.At as JValue)))) sb.Append(" In an order a spot's name can stand as \"at\"; without a \"face\" the men look the way the spot was measured.");
        }
    }
}
