using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BannerlordAgents.Routes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>One army or place the agent may ask about, as its realm knows it: where, how fast, since when.</summary>
    internal sealed class Known
    {
        public string Id, Lord, Name, What;
        public float X, Y;
        /// <summary>Its march as the game reckons it (GamePace, from the bridge's view file), or a pace known only by its trail.</summary>
        public BannerlordAgents.Common.Pace March;
        public string PaceFrom;
        /// <summary>The in-game hour this position is from (an enemy's last sighting); NaN for a holding.</summary>
        public double At = double.NaN;
        public bool Place, Own;
        public string Toward;
        /// <summary>Its men and, leading an army, the army's (0.21.0: an army out of sight is counted at its own pace or its leader's alone, whichever is faster).</summary>
        public int Men, ArmyMen;

        /// <summary>
        /// An enemy seen earlier as the march clock counts it (0.21.0, docs/PLAN-ways.md): from where and when it was seen, at its pace then; null for one in view,
        /// one of the realm's own and a place, which are timed at their own pace as before.
        /// </summary>
        public BannerlordAgents.Common.ClockParty Unseen(double now)
        {
            if (Place || Own || March == null || double.IsNaN(At) || At >= now - 0.5) return null;
            var cp = new BannerlordAgents.Common.ClockParty { Id = Id, X = X, Y = Y, SeenHours = At, InView = false, Pace = March };
            if (ArmyMen > Men && Men > 0) cp.AlonePace = BannerlordAgents.Common.MarchClock.AlonePace(March, ArmyMen, Men);
            return cp;
        }
    }

    /// <summary>
    /// The agent's "ask the way" tool (0.7, docs/ROUTES.md), served by the war room inside each answer and council. It reads
    /// only the realm's own view file (live\(campaign)\view_(realm).json, written each hour by the bridge: its own lords with their
    /// pace, and only the enemies its report shows, where it last saw them), the holdings everyone knows, and the walking map.
    /// So it can never tell the agent more than its realm saw. Each question and answer goes to logs\warroom\routes.jsonl, which
    /// the dashboard shows beside the agent's moves. How marching works comes with the first answer in a call.
    /// </summary>
    internal sealed partial class RouteTool : IToolHost
    {
        public const string ToolName = "ask_the_way";
        private static readonly object Gate = new object();
        private static WalkMap _map;
        private static Finder _finder;
        private static string _mapCrc;

        private readonly string _root, _logDir, _campaign, _realm, _call;
        private readonly int _poke;
        private bool _toldRules;
        public int Asked;

        public string Server => "routes";
        public IEnumerable<string> Tools => ToolNames().ToList();

        public RouteTool(string root, string logDir, string campaign, string realm, int poke, string call)
        {
            _root = root;
            _logDir = logDir;
            _campaign = campaign;
            _realm = realm;
            _poke = poke;
            _call = call;
        }

        public static string DefaultRoot()
        {
            string over = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            return !string.IsNullOrWhiteSpace(over) ? over.Trim() : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BannerlordAgents");
        }

        /// <summary>The walking map's folder, once Ready found it.</summary>
        public string MapDir { get; private set; }

        /// <summary>
        /// The way-finder of a map, for the shelf's march hours (war room 0.20: the places around each holding and the enemy near it, by a way over land): run under the
        /// tool's own lock, since one finder serves every question. False when the map is not copied.
        /// </summary>
        internal static bool WithFinder(string root, string crc, Action<Finder> act)
        {
            if (string.IsNullOrEmpty(crc)) return false;
            lock (Gate)
            {
                if (MapFor(root, crc) == null || _finder == null) return false;
                act(_finder);
                return true;
            }
        }

        public string ViewPath => Path.Combine(_root, "live", _campaign ?? "unknown", "view_" + (_realm ?? "unknown") + ".json");

        /// <summary>The tool can answer: the realm's view file is there and the map it names has been copied.</summary>
        public bool Ready(out string why)
        {
            why = null;
            if (_campaign == null || _realm == null) { why = "no campaign or realm yet"; return false; }
            JsonObject view = ReadView();
            if (view == null) { why = "no view file for the realm yet (" + ViewPath + ")"; return false; }
            MapDir = WalkMap.FindDir(_root, (string)view["map"]);
            if (MapDir == null) { why = "the walking map is not copied yet"; return false; }
            return true;
        }

        private JsonObject ReadView()
        {
            try { return Room.ReadShared(ViewPath) is string t ? JsonNode.Parse(t) as JsonObject : null; }
            catch (JsonException) { return null; }
        }

        private static WalkMap MapFor(string root, string crc)
        {
            lock (Gate)
            {
                // read again when the dashboard has taught the map more (learned.bin, from the game's own planned ways)
                DateTime learned = _map?.Dir != null && File.Exists(Path.Combine(_map.Dir, "learned.bin")) ? File.GetLastWriteTimeUtc(Path.Combine(_map.Dir, "learned.bin")) : DateTime.MinValue;
                if (_map != null && _mapCrc == crc && learned == _learnedAt) return _map;
                string dir = WalkMap.FindDir(root, crc);
                if (dir == null) return null;
                _map = WalkMap.Load(dir);
                _finder = new Finder(_map);
                _mapCrc = crc;
                string lp = Path.Combine(dir, "learned.bin");
                _learnedAt = File.Exists(lp) ? File.GetLastWriteTimeUtc(lp) : DateTime.MinValue;
                return _map;
            }
        }

        private static DateTime _learnedAt = DateTime.MinValue;

        // ---------- the protocol ----------

        public JsonNode Handle(JsonObject msg)
        {
            string method = (string)msg["method"];
            JsonNode id = msg["id"]?.DeepClone();
            if (id == null) return null;   // a notification
            JsonObject result;
            switch (method)
            {
                case "initialize":
                    result = new JsonObject
                    {
                        ["protocolVersion"] = (string)msg["params"]?["protocolVersion"] ?? "2025-06-18",
                        ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                        ["serverInfo"] = new JsonObject { ["name"] = Server, ["version"] = typeof(RouteTool).Assembly.GetName().Version.ToString(3) }
                    };
                    break;
                case "tools/list":
                    result = new JsonObject { ["tools"] = Definitions() };
                    break;
                case "tools/call":
                {
                    string name = (string)msg["params"]?["name"];
                    JsonObject args = msg["params"]?["arguments"] as JsonObject ?? new JsonObject();
                    // the newest hour before every question (0.18.1): the game writes the question book and the view file afresh, so the answer is never older than its last
                    // copied hour, whenever the question comes; check_tool asks the game itself
                    if (Refresh != null && name != CheckName && name != PastTalk.ToolName && name != OpenName && name != FindName && name != HistoryName)
                    {
                        string fresh = Refresh();
                        if (fresh != null) { BookPath = fresh; _bookRead = false; }
                    }
                    if (name == MapName && MapsOn && !BookOnly) { result = MapAnswer(args); break; }   // 0.25.0: a picture and its words
                    string text = name == ToolName ? Ask(args) : name == OddsName ? Safe(() => Odds(args)) : name == RoadsName ? Safe(() => RoadsIn(args))
                                  : name == ChaseName ? Safe(() => Chase(args)) : name == EngageName ? Safe(() => Engagement(args)) : name == MusterName ? Safe(() => Muster(args))
                                  : name == CheckName && !NoCheck ? Safe(() => CheckTool(args))
                                  : name == LookName && BookPath != null ? LookUp(args) : name == LookName && LookupsDir != null ? Safe(() => LookUpFiles(args))
                                  : name == ListName && BookPath != null ? List(args) : name == ChronicleName && BookPath != null ? Chronicle(args)
                                  : name == PastTalk.ToolName && PastMem != null ? PastAnswer(args)
                                  : name == OpenName && Shelf != null ? Safe(() => OpenAnswer(args)) : name == FindName && Shelf != null ? Safe(() => FindAnswer(args))
                                  : name == HistoryName && Shelf != null ? Safe(() => HistoryAnswer(args))
                                  : "There is no tool called " + name + " in this call.";
                    result = new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }) };
                    break;
                }
                default:
                    result = new JsonObject();
                    break;
            }
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
        }

        public static JsonObject Definition() => new JsonObject
        {
            ["name"] = ToolName,
            ["description"] = "The way one army would march to a holding or to another army, found as the game itself finds ways: its length, the hours it takes at "
                              + "that army's pace (an enemy's from where your realm last saw it), the ground it crosses, and the bridges, fords and narrow passes on it with "
                              + "what closing each would cost, and spots [pX_Y] on the way where a watch can be posted. Optionally, who would get there first, and whether a lord or army of the other "
                              + "side could get onto the way before the first one passes there (cut it off), and where. How marching works is in the first answer, and in marching.txt.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["from"] = new JsonObject { ["type"] = "string", ["description"] = "The id in [brackets] of one of your lords or armies, of an enemy your report shows, or of a holding." },
                    ["to"] = new JsonObject { ["type"] = "string", ["description"] = "The id in [brackets] of a holding, or of a lord or army your report shows." },
                    ["also_from"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "Optional: other lords' or armies' ids, to see who would get there first; for each of the other side, also whether and where it could cut the way off." }
                },
                ["required"] = new JsonArray("from", "to")
            }
        };

        // ---------- the answer ----------

        /// <summary>One question, answered in plain words, and logged.</summary>
        public string Ask(JsonObject args)
        {
            var sw = Stopwatch.StartNew();
            string fromQ = Str(args["from"]), toQ = Str(args["to"]);
            var also = (args["also_from"] as JsonArray)?.Select(Str).Where(s => !string.IsNullOrWhiteSpace(s)).Take(5).ToList() ?? new List<string>();
            var lines = new List<string>();
            string error = null;
            Known from = null, to = null;
            double hours = double.NaN;
            JsonObject view = null;
            try
            {
                view = ReadView();
                if (view == null) error = "Your realm's view is not ready yet; ask again in a moment.";
                WalkMap m = view == null ? null : MapFor(_root, (string)view["map"]);
                if (error == null && m == null) error = "The map is not ready yet, so the way cannot be worked out.";
                if (error == null)
                {
                    hours = Num(view["hours"]);
                    var known = Gather(view, m);
                    from = Find(known, m, fromQ);
                    to = Find(known, m, toQ);
                    if (from == null) error = "Your realm knows no lord, army or holding called " + Show(fromQ) + ". Use an id in [brackets] from your report.";
                    else if (to == null) error = "Your realm knows no holding, lord or army called " + Show(toQ) + ". Use an id in [brackets] from your report.";
                    else lines = Answer(m, view, known, from, to, also, hours);
                }
            }
            catch (Exception e) { error = "The way could not be worked out (" + e.Message + ")."; }
            Asked++;
            string text = error ?? string.Join("\n", lines);
            if (error == null && !_toldRules)
            {
                _toldRules = true;
                text += "\n\n" + Marching.Rules(People(view));
            }
            Log(new
            {
                at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), campaign = _campaign, realm = _realm, poke = _poke, call = _call,
                hours = double.IsNaN(hours) ? (double?)null : hours, from = from?.Name ?? fromQ, from_id = from?.Id, to = to?.Name ?? toQ, to_id = to?.Id, also,
                lines = error == null ? lines : null, error, ms = Math.Round(sw.Elapsed.TotalMilliseconds)
            });
            return text;
        }

        private List<string> Answer(WalkMap m, JsonObject view, List<Known> known, Known from, Known to, List<string> also, double now)
        {
            Atlas atlas = Atlas.Load(m.Dir);
            GameCalendar cal = Calendar();
            var lines = new List<string> { "THE WAY FROM " + Head(from) + " TO " + Head(to) };
            lines.Add("- " + Describe(from, now));
            if (!to.Place) lines.Add("- " + Describe(to, now) + " The way runs to where it was then.");
            RouteResult r;
            lock (Gate) r = _finder.Find(from.X, from.Y, to.X, to.Y);
            double start = double.IsNaN(from.At) ? now : from.At;
            List<string> way = Explain.Way(m, atlas, r, from.March, from.PaceFrom, start, cal.When, out double _, out double arrive, from.Unseen(now), now);
            foreach (string l in way) lines.Add("- " + l);
            if (r.Ok && !double.IsNaN(from.At) && from.At < now - 0.5)
                lines.Add("- That is the soonest it could be there, had it marched on from where it was seen " + Words.N(now - from.At) + " hours ago, at once and without turning aside.");
            if (also.Count > 0 && r.Ok)
            {
                var race = new List<(string who, double arrive, string note)>();
                if (!double.IsNaN(arrive)) race.Add((from.Name, arrive, ""));
                foreach (string q in also)
                {
                    Known k = Find(known, m, q);
                    if (k == null || k.Place) { lines.Add("- (" + Show(q) + ": your realm knows no lord or army by that id.)"); continue; }
                    RouteResult rk;
                    lock (Gate) rk = _finder.Find(k.X, k.Y, to.X, to.Y);
                    if (!rk.Ok) { lines.Add("- " + k.Name + ": no way there (" + rk.Why + ")."); continue; }
                    BannerlordAgents.Common.ClockParty ck = k.Unseen(now);
                    if (ck != null)
                    {
                        // 0.21.0: seen earlier, by the march clock
                        BannerlordAgents.Common.MarchTime mt = Marching.Clock(rk, m, ck, now);
                        if (mt.Reached) race.Add((k.Name, mt.At, " (" + Words.N(rk.Length) + " by the shortest way, " + BannerlordAgents.Common.MarchClock.Basis(mt) + ", from where it was seen; the soonest)"));
                        continue;
                    }
                    double hk = Marching.Hours(rk, m, k.March, double.IsNaN(k.At) ? now : k.At, out double ak);
                    race.Add((k.Name, ak, " (" + Words.N(rk.Length) + " by the shortest way " + Explain.PaceWords(k.March) + ", " + k.PaceFrom + ")"));
                    _ = hk;
                }
                if (race.Count > 1)
                {
                    lines.Add("WHO GETS THERE FIRST, marching at once by the shortest way");
                    foreach ((string who, double a, string note) in race.OrderBy(x => x.arrive))
                        lines.Add("- " + who + ": " + (a <= now + 0.01 ? "could be there already (by about " + cal.When(a) + ")" : "about " + cal.When(a)) + note + ".");
                }
                // 0.13.22: whether one of the other side could get onto the way before it passes (CutOff.cs)
                lines.AddRange(CutOff(m, known, from, r, also, start, now, cal));
            }
            return lines;
        }

        private static string Head(Known k) => k.Name + " [" + (k.Lord ?? k.Id) + "]";

        private static string Describe(Known k, double now)
        {
            if (k.Place) return k.Name + " is a " + k.What + ".";
            if (k.Own) return k.Name + ": " + k.What + ".";
            bool fresh = double.IsNaN(k.At) || k.At >= now - 0.5;
            return k.Name + ": " + k.What + (fresh ? ", in view now." : ", as your realm last saw it " + Words.N(now - k.At) + " hours ago.");
        }

        private static string Show(string q) => string.IsNullOrWhiteSpace(q) ? "(nothing given)" : "\"" + q + "\"";

        /// <summary>Everything the realm knows of, from its view file: its own lords, the enemies its report shows (in view, seen earlier, trails), its holdings, and every place on the map.</summary>
        private static List<Known> Gather(JsonObject view, WalkMap m)
        {
            var list = new List<Known>();
            var ownPaces = new List<BannerlordAgents.Common.Pace>();
            foreach (JsonObject o in (view["own"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                // its march as the game reckons it; a view from before 0.7.3 gave only its speed number
                BannerlordAgents.Common.Pace march = MarchOf(o["march"]);
                if (march == null)
                {
                    float pace = F(o["pace"]);
                    if (pace <= 0.05f) pace = F(o["final_speed"]);
                    if (pace > 0.05f) march = BannerlordAgents.Common.Pace.FromSpeed(pace);
                }
                if (march != null) ownPaces.Add(march);
                int men = I(o["army_men"]) > 0 ? I(o["army_men"]) : I(o["men"]);
                list.Add(new Known
                {
                    Id = Str(o["id"]), Lord = Str(o["lord"]), Name = Str(o["name"]), X = F(o["x"]), Y = F(o["y"]), March = march, PaceFrom = "its own pace, by the game's rules", Own = true,
                    What = "your own" + (I(o["army_men"]) > 0 ? " army" : "") + ", " + Words.N(men) + " men, " + (Str(o["doing"]) ?? "")
                });
            }
            BannerlordAgents.Common.Pace usual = ownPaces.Count > 0 ? ownPaces.OrderBy(x => x.OpenSpeed).ElementAt(ownPaces.Count / 2) : BannerlordAgents.Common.Pace.FromSpeed(3.4f);
            var trails = (view["trails"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().ToList();
            void Enemy(JsonObject o, bool inView)
            {
                string id = Str(o["id"]);
                if (id == null || list.Any(k => k.Id == id)) return;
                // an enemy in view: its march as the game reckons it (its speed shows on the map); seen earlier: as it was then;
                // else the pace its trail shows; else the usual pace of the realm's own lords
                BannerlordAgents.Common.Pace march = MarchOf(o["march"]);
                string from = inView ? "its own pace as the map shows it, by the game's rules" : "its own pace when last seen, by the game's rules";
                if (march == null) (march, from) = TrailPace(trails.FirstOrDefault(t => Str(t["id"]) == id), usual);
                int men = I(o["army_men"]) > 0 ? I(o["army_men"]) : I(o["men"]);
                list.Add(new Known
                {
                    Id = id, Lord = Str(o["lord"]), Name = Str(o["name"]), X = F(o["x"]), Y = F(o["y"]), At = Num(o["seen_hours"]), March = march, PaceFrom = from, Toward = Str(o["toward"]),
                    Men = I(o["men"]), ArmyMen = I(o["army_men"]),
                    What = (Str(o["relation"]) ?? "seen") + (I(o["army_men"]) > 0 ? " army" : "") + " of " + (Str(o["faction_name"]) ?? "?") + ", " + Words.N(men) + " men, " + (Str(o["doing"]) ?? "")
                           
                });
            }
            foreach (JsonObject o in (view["seen"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()) Enemy(o, true);
            foreach (JsonObject o in (view["last_seen"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()) Enemy(o, false);
            foreach (Place p in m.Places)
            {
                if (p.Kind == "hideout") continue;
                list.Add(new Known { Id = p.Id, Name = p.Name, X = p.Gx != 0 || p.Gy != 0 ? p.Gx : p.X, Y = p.Gx != 0 || p.Gy != 0 ? p.Gy : p.Y, Place = true, What = p.Kind });
            }
            return list;
        }

        /// <summary>An enemy's pace from the trail the realm saw (map units marched over the hours between its first and last points, all in), else the usual pace of the realm's own lords.</summary>
        private static (BannerlordAgents.Common.Pace, string) TrailPace(JsonObject trail, BannerlordAgents.Common.Pace usual)
        {
            var pts = (trail?["points"] as JsonArray)?.OfType<JsonObject>().ToList();
            if (pts != null && pts.Count >= 2)
            {
                double span = Num(pts[pts.Count - 1]["hours"]) - Num(pts[0]["hours"]);
                float d = 0;
                for (int i = 1; i < pts.Count; i++) d += WalkMap.Dist(F(pts[i - 1]["x"]), F(pts[i - 1]["y"]), F(pts[i]["x"]), F(pts[i]["y"]));
                if (span >= 2 && d >= 3) return (BannerlordAgents.Common.Pace.FromUnitsPerHour((float)Math.Max(0.5, d / span)), "the pace its trail shows, errands included");
            }
            return (usual, "its own pace is not known; this is the usual pace of your lords");
        }

        /// <summary>A march from the bridge's view file (GamePace's parts, snake_case), or null.</summary>
        public static BannerlordAgents.Common.Pace MarchOf(JsonNode n)
        {
            if (n is not JsonObject o) return null;
            float b = F(o["base"]);
            if (b <= 0.05f) return null;
            var p = new BannerlordAgents.Common.Pace { Base = b, Factors = F(o["factors"]), Other = F(o["other"]), Perks = I(o["perks"]), Flat = F(o["flat"]) };
            float foot = F(o["foot_share"]);
            if (foot > 0) p.FootShare = foot;
            if (o["feats"] is JsonArray fa) p.Feats = fa.Select(x => F(x)).ToArray();
            return p;
        }

        /// <summary>The peoples' march bonuses in words, from the view file's table of the rules in force.</summary>
        private static Dictionary<string, string> People(JsonObject view)
        {
            var table = new Dictionary<string, float[]>();
            var names = new Dictionary<string, string>();
            if (view?["culture_speeds"] is JsonObject cs)
                foreach (KeyValuePair<string, JsonNode> kv in cs)
                    if (kv.Value is JsonArray a) table[kv.Key] = a.Select(x => F(x)).ToArray();
            if (view?["culture_names"] is JsonObject cn)
                foreach (KeyValuePair<string, JsonNode> kv in cn) names[kv.Key] = Str(kv.Value);
            return Marching.PeopleBonuses(table, names);
        }

        private static Known Find(List<Known> known, WalkMap m, string q)
        {
            if (string.IsNullOrWhiteSpace(q)) return null;
            string id = q.Trim().Trim('[', ']').Trim();
            Known k = known.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase))
                      ?? known.FirstOrDefault(x => !x.Place && string.Equals(x.Lord, id, StringComparison.OrdinalIgnoreCase));
            if (k != null) return k;
            string plain = Words.Plain(id);
            return known.FirstOrDefault(x => Words.Plain(x.Name) == plain) ?? known.FirstOrDefault(x => x.Place && Words.Plain(x.Name).StartsWith(plain, StringComparison.Ordinal));
        }

        private GameCalendar Calendar()
        {
            try { return GameCalendar.From(JsonNode.Parse(Room.ReadShared(Path.Combine(_root, "live", "current.json")) ?? "{}")?["calendar"]); }
            catch (JsonException) { return new GameCalendar(); }
        }

        /// <summary>marching.txt in the agent's channel: how marching works, for it to read when it wants.</summary>
        public static void WriteRules(string root, string channelDir)
        {
            try
            {
                // the peoples' march bonuses come from the newest view file the bridge wrote (the rules in force in that game)
                string live = Path.Combine(root, "live");
                FileInfo newest = Directory.Exists(live) ? new DirectoryInfo(live).GetFiles("view_*.json", SearchOption.AllDirectories).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() : null;
                JsonObject view = newest == null ? null : JsonNode.Parse(Room.ReadShared(newest.FullName) ?? "{}") as JsonObject;
                string text = Marching.Rules(People(view)) + "\n";
                string path = Path.Combine(channelDir, "marching.txt");
                if (Room.ReadShared(path) != text) File.WriteAllText(path, text, new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException || e is JsonException || e is InvalidDataException) { }
        }

        private void Log(object record)
        {
            try
            {
                Directory.CreateDirectory(_logDir);
                lock (Gate) File.AppendAllText(Path.Combine(_logDir, "routes.jsonl"), JsonSerializer.Serialize(record) + "\n");
            }
            catch (Exception e) when (Disk.Refused(e)) { }
        }

        private static string Str(JsonNode n) => n is JsonValue v && v.TryGetValue(out string s) ? s : null;
        private static float F(JsonNode n) => n is JsonValue v && v.TryGetValue(out double d) ? (float)d : 0f;
        private static int I(JsonNode n) => n is JsonValue v && v.TryGetValue(out double d) ? (int)d : 0;
        private static double Num(JsonNode n) => n is JsonValue v && v.TryGetValue(out double d) ? d : double.NaN;
        /// <summary>A force's parties' traits from the view file (war room 0.23.4, Common.ForceTraits: one array a party); null when not given.</summary>
        private static List<float[]> Tr(JsonNode n)
        {
            if (!(n is JsonArray a) || a.Count == 0) return null;
            var list = new List<float[]>();
            foreach (JsonNode x in a) { float[] f = Sp(x); if (f != null) list.Add(f); }
            return list.Count > 0 ? list : null;
        }

        /// <summary>A force's men by troop power from the view file (war room 0.23.3, Common.TroopSpread: power, men, power, men ...); null when not given.</summary>
        private static float[] Sp(JsonNode n)
        {
            if (!(n is JsonArray a) || a.Count < 2) return null;
            var f = new float[a.Count];
            for (int i = 0; i < a.Count; i++) f[i] = a[i] is JsonValue v && v.TryGetValue(out double d) ? (float)d : 0f;
            return f;
        }
    }
}
