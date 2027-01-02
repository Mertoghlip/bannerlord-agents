using System.Text.RegularExpressions;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>The crossings of a field as far as they are known: Found null means not known, or not yet while Searching.</summary>
    internal sealed class CrossingsNow { public FieldCrossings Found; public bool Searching; }

    /// <summary>
    /// One battle as its wakes have told it so far: who fights, the directions, the ground and its things, the field at each wake. Later wakes add to it or change it.
    /// </summary>
    internal sealed class Battle
    {
        public readonly string Name, Folder;
        public JObject About = new JObject(), Frame, Ground, First, Last;
        /// <summary>Every wake read so far, by number.</summary>
        public readonly SortedDictionary<int, JObject> Wakes = new SortedDictionary<int, JObject>();
        /// <summary>The spots the agent has been told by name, on the map with their height.</summary>
        public readonly Dictionary<string, double[]> Spots = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
        private string SpotsPath => Path.Combine(Folder, "spots.json");

        /// <summary>A named spot is written down as well, so that a new start of the program knows it still.</summary>
        public void KeepSpot(string name, double[] at)
        {
            lock (Spots)
            {
                Spots[name] = at;
                Disk.Keep("The battle's spots", () => Disk.Replace(SpotsPath, new JObject(Spots.Select(s => new JProperty(s.Key, new JArray(s.Value)))).ToString(Newtonsoft.Json.Formatting.None)));
            }
        }

        private FieldMap _map;
        private string _mapKey;
        /// <summary>Why the map's files aren't used, or "" when they are; null when no wake has had a ground yet.</summary>
        public string MapWhy;

        private static readonly Regex Wake = new Regex(@"^wake-(\d{1,6})\.json$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public Battle(string folder)
        {
            Folder = folder;
            Name = Path.GetFileName(folder.TrimEnd('\\', '/'));
            foreach (JProperty p in (Js.ReadFile(SpotsPath, out _) ?? new JObject()).Properties()) if (p.Value is JArray a && a.Count == 3 && a.Select(Js.Num).All(double.IsFinite)) Spots[p.Name] = a.Select(Js.Num).ToArray();
        }

        public string WakePath(int n) => Path.Combine(Folder, "wake-" + n.ToString("000") + ".json");
        public string AnswerPath(int n) => Path.Combine(Folder, "answer-" + n.ToString("000") + ".json");
        public string OverPath => Path.Combine(Folder, "over.json");
        public bool IsOver => File.Exists(OverPath);
        public string Campaign => Js.Str(About["campaign"]) is string c && c.Trim().Length > 0 ? c.Trim() : "test";
        public double Hours => Js.Num(About["hours"]);

        /// <summary>The numbers of the wakes that lie in the folder, and of those not answered yet, in order.</summary>
        public static (List<int> all, List<int> open) Numbers(string folder)
        {
            var all = new List<int>();
            var open = new List<int>();
            try
            {
                var names = new HashSet<string>(Directory.EnumerateFiles(folder, "*.json").Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase);
                foreach (string f in names)
                {
                    Match m = Wake.Match(f);
                    if (!m.Success) continue;
                    all.Add(int.Parse(m.Groups[1].Value));
                    if (!names.Contains("answer-" + m.Groups[1].Value + ".json")) open.Add(int.Parse(m.Groups[1].Value));
                }
            }
            catch (Exception e) when (Disk.Refused(e)) { }
            all.Sort();
            open.Sort();
            return (all, open);
        }

        /// <summary>Reads the wakes up to this number that haven't been read yet. Gives the wake of this number, or null with the reason.</summary>
        public JObject ReadTo(int n, out string fault)
        {
            fault = null;
            lock (Wakes)
            {
                foreach (int k in Numbers(Folder).all.Where(k => k < n && !Wakes.ContainsKey(k)))
                {
                    JObject w = Js.ReadFile(WakePath(k), out _);
                    if (w != null) Take(k, w);
                }
                if (Wakes.TryGetValue(n, out JObject had)) return had;
                JObject wake = Js.ReadFile(WakePath(n), out fault);
                if (wake != null) Take(n, wake);
                return wake;
            }
        }

        /// <summary>The wakes after one number and before another.</summary>
        public List<KeyValuePair<int, JObject>> Between(int after, int before) { lock (Wakes) return Wakes.Where(w => w.Key > after && w.Key < before).ToList(); }

        /// <summary>What a wake tells is taken over.</summary>
        public void Take(int n, JObject wake)
        {
            Wakes[n] = wake;
            Learn(wake);
        }

        /// <summary>The same from something that is no wake.</summary>
        public void Learn(JObject wake)
        {
            if (wake["about"] is JObject a) foreach (JProperty p in a.Properties()) if (p.Value.Type != JTokenType.Null || About[p.Name] == null) About[p.Name] = p.Value.DeepClone();
            if (wake["frame"] is JObject f) Frame = f;
            if (wake["ground"] is JObject g) Ground = Merge(Ground, g);
            // once the siege has begun no engine is placed any more, and its places are none that anybody is told of (battle-my-sieges, section 8)
            if (Js.Yes(wake["fight"]) && Ground?["things"] is JArray things)
                foreach (JObject t in things.OfType<JObject>().Where(t => Js.Str(t["kind"]) == "engine place").ToList()) t.Remove();
            if (wake["moment"] is JObject m) { First ??= m; Last = m; }
        }

        /// <summary>A later ground: what it names replaces what was known; of the things, those it names, for it may hold only what changed.</summary>
        private static JObject Merge(JObject was, JObject now)
        {
            if (was == null) return (JObject)now.DeepClone();
            var g = (JObject)was.DeepClone();
            foreach (JProperty p in now.Properties())
            {
                if (p.Value.Type == JTokenType.Null) continue;
                if (p.Name != "things" || g["things"] is not JArray old || p.Value is not JArray fresh) { g[p.Name] = p.Value.DeepClone(); continue; }
                foreach (JObject t in fresh.OfType<JObject>())
                {
                    string name = Js.Str(t["name"]);
                    JObject same = name == null ? null : old.OfType<JObject>().FirstOrDefault(o => string.Equals(Js.Str(o["name"]), name, StringComparison.OrdinalIgnoreCase));
                    if (same == null) { old.Add(t.DeepClone()); continue; }
                    foreach (JProperty q in t.Properties()) same[q.Name] = q.Value.DeepClone();
                }
            }
            return g;
        }

        /// <summary>A wake with everything the earlier ones told: what the pictures are drawn from. null: as the newest wake left it, for a look at the field.</summary>
        public JObject Whole(JObject wake)
        {
            if (wake == null) lock (Wakes) wake = Wakes.Count > 0 ? Wakes.Values.Last() : null;
            var w = new JObject { ["kind"] = wake?["kind"]?.DeepClone(), ["about"] = About, ["frame"] = Frame, ["ground"] = Ground };
            foreach (string k in new[] { "sets_down", "fight" }) if (wake?[k] is JToken t) w[k] = t.DeepClone();
            return w;
        }

        /// <summary>Can men be set down in answer to this wake (battle-placing.none-told, battle-picture.zone-while-placing)? For the enemy's commander the wake that shows the field, unless it says no; for my lieutenant one before the fight.</summary>
        internal static bool SetsDown(JObject wake) => Js.Str(wake?["kind"]) switch
        {
            "field" => !(wake["sets_down"] is JValue v && v.Type == JTokenType.Boolean && !(bool)v),
            "words" => !Js.Yes(wake["fight"]),
            _ => false
        };

        /// <summary>This wake is the first to tell this of the battle.</summary>
        public bool Fresh(int n, string key)
        {
            bool Has(JObject w) => w["about"]?[key] is JToken t && t.Type != JTokenType.Null && !(t is JArray a && a.Count == 0);
            return Wakes.TryGetValue(n, out JObject now) && Has(now) && !Wakes.Any(w => w.Key < n && Has(w.Value));
        }

        /// <summary>This wake is the first to say where the plan of its realm's agent lies (plan_file: a wake from before 0.45.0).</summary>
        public bool FreshPlan(int n) => Fresh(n, "plan_folder") || Fresh(n, "plan_file");

        /// <summary>The newest word of its realm's agent among the wakes after one number and up to another, a line each; empty when none of them has one.</summary>
        public List<string> Word(int after, int upTo)
        {
            lock (Wakes) return Wakes.Where(w => w.Key > after && w.Key <= upTo).Select(w => Js.Lines(w.Value["word"])).LastOrDefault(l => l.Count > 0) ?? new List<string>();
        }

        /// <summary>How it ended, in the words of now: battles from before 0.39.0 can hold the game's own word (battle-after.end-in-words). Null when that isn't known.</summary>
        public string Ended(JObject over)
        {
            string r = Js.Str(over?["result"]);
            bool storms = Js.Str(About["side"]) == "attacker";
            return r switch
            {
                "None" => "it ended undecided",
                "AttackerVictory" => storms ? "you won" : "they won",
                "DefenderVictory" => storms ? "they won" : "you won",
                "DefenderPullBack" => storms ? "the walls are won, and enough of theirs got away to the keep: a fight there follows, which you don't command" : "the walls are lost, and enough of your men got away to the keep: a fight there follows, which you don't command",
                _ => r
            };
        }

        public bool Siege => Js.Yes(Ground?["siege"]) || Js.Yes(About["siege"]);
        /// <summary>The agent of this battle holds a castle or town that is stormed.</summary>
        public bool Garrison => Siege && Js.Str(About["side"]) == "defender";
        /// <summary>It storms a castle or town: that is fought to the end (battle-retreat.every-battle).</summary>
        public bool Storms => Siege && BattleText.Same(Js.Str(About["side"]), "attacker");
        /// <summary>The agent of this battle may retreat (battle-retreat.where-allowed).</summary>
        public bool MayRetreat => BattleRetreat.Not(Js.Str(About["kind"]), Js.Str(About["side"]), Siege, OpenRetreat) == null;
        /// <summary>A retreat in the open is allowed: only a check sets that (battle-retreat.lies-still).</summary>
        public bool OpenRetreat => Js.Yes(About["open_retreat"]);
        /// <summary>New men come behind their formation, a mod of mine brings them (contract battle-new-men).</summary>
        public bool NewMenBehind => Js.Str(About["new_men"]) == BattleNewMen.Behind;
        /// <summary>What is asked of it as the attacker, in numbers; null when nothing is (contract battle-attack, section 6).</summary>
        public JObject Attack => About["attack"] as JObject;

        /// <summary>
        /// The map's own files, read once for the battle. They are trusted only when their heights agree with the game's at the points the wake brings (ground.points, or its
        /// survey); a wake that brings none has had them checked by the module, which names no folder when they failed.
        /// </summary>
        public FieldMap Map() { lock (_reading) return ReadMap(); }

        // _reading while files are read, _searching only while the search for the crossings is begun: who only wants the map, such as a question by a key of mine, never waits for that search
        // _fining while the walking ground is read in fine steps: who only wants the map doesn't wait for that either. Who holds it may ask for _reading, never the other way round.
        private readonly object _reading = new object(), _searching = new object(), _fining = new object();

        /// <summary>By which a crossing is found: the settings of this program.</summary>
        internal Settings Measures = new Settings();
        private FieldMap _fine;
        private bool _fineRead;
        // the search runs by itself, once a battle, and is never given up because the machine is slow: only the waiting for it has an end (battle-picture.crossing-time, crossing-late)
        private Task<FieldCrossings> _search;
        private System.Diagnostics.Stopwatch _since;
        /// <summary>Against a search that would never end (seconds).</summary>
        private const double GivesUp = 600;
        /// <summary>Why the crossings of this field aren't known; null when they are, and as long as the search isn't over.</summary>
        internal string CrossingsWhy { get; private set; }

        /// <summary>
        /// The narrow ways over ground nobody can cross, measured once for the battle, on the walking ground in steps of a metre (contract battle-crossings, section 2). Null in a storm, before the
        /// ground has come, when they can't be known, and while the search isn't over: then CrossingsNow says so.
        /// </summary>
        public FieldCrossings Crossings() => CrossingsNow().Found;

        /// <summary>The same with whether the search still goes on. It waits for it until `crossing_seconds` after it began, and not at all after that.</summary>
        internal CrossingsNow CrossingsNow()
        {
            if (Siege || Search() is not { } s) return new CrossingsNow();
            double left = Measures.CrossingSeconds - _since.Elapsed.TotalSeconds;
            if (!s.IsCompleted && left > 0) s.Wait(TimeSpan.FromSeconds(left));
            return s.IsCompleted ? new CrossingsNow { Found = s.Result } : new CrossingsNow { Searching = true };
        }

        /// <summary>The search, begun when it isn't yet; null before the ground has come. It ends in no error: why nothing was found stands in CrossingsWhy.</summary>
        internal Task<FieldCrossings> Search()
        {
            lock (_searching)
            {
                if (_search != null || Ground == null || Frame == null) return _search;
                JObject frame = Frame, ground = Ground;
                _since = System.Diagnostics.Stopwatch.StartNew();
                return _search = Fake?.Invoke() ?? Task.Factory.StartNew(() => Find(frame, ground), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
        }

        private FieldCrossings Find(JObject frame, JObject ground)
        {
            try
            {
                FieldMap m = Fine();
                if (m?.Walk == null) { CrossingsWhy = m == null ? "the walking ground isn't known" : m.Fault ?? "the walking ground couldn't be read"; return null; }
                BattleRoom.Frame f = BattleRoom.Frame.Of(frame);
                FieldCrossings c = FieldCrossings.Find(m.Walk, m.Nx, m.Ny, m.X0, m.Y0, m.Step, Js.Points(ground["edge"]), new[] { f.X, f.Y }, new[] { f.Ax, f.Ay },
                    Measures.CrossingNarrow, Measures.CrossingRocks, Measures.CrossingDetour, Measures.CrossingsMost, GivesUp);
                if (c == null) CrossingsWhy = "the search took longer than " + Js.N(GivesUp) + " s, or the ground is too broken";
                return c;
            }
            catch (Exception e) { CrossingsWhy = "an error, " + e.Message; return null; }
        }

        /// <summary>For tests: stands in for the search, also for one that isn't over.</summary>
        internal void Knows(FieldCrossings c) { lock (_searching) { _since = System.Diagnostics.Stopwatch.StartNew(); _search = Task.FromResult(c); } }
        internal static Func<Task<FieldCrossings>> Fake;

        // what the log has said of it
        internal bool CrossingsSaid, CrossingsLate;

        /// <summary>A crossing or one of its ends by its name, on the map with the height at which men stand there (battle-picture.crossing-place); null for any other name.</summary>
        public double[] CrossingAt(string name)
        {
            if (!NamesCrossing(name) || Crossings() is not { } c) return null;
            bool Same(string other) => string.Equals(name.Trim(), other, StringComparison.OrdinalIgnoreCase);
            foreach (FieldCrossing x in c.Told)
            {
                double[] p = Same(x.Name) ? x.Middle : Same(x.Name + BattleCrossings.NearEnd) ? x.Near : Same(x.Name + BattleCrossings.FarEnd) ? x.Far : null;
                if (p != null) return new[] { p[0], p[1], Standing(p[0], p[1]) };
            }
            return null;
        }

        /// <summary>It is said as a crossing's name is, whether there is such a one or not.</summary>
        internal static bool NamesCrossing(string name) => name != null && name.TrimStart().StartsWith("crossing ", StringComparison.OrdinalIgnoreCase);

        /// <summary>How far men can stand side by side through a place, across the way they look (battle-spots.width-asked); null where the walking ground isn't known, or isn't read within two seconds.</summary>
        public double? Beside(double x, double y, double dx, double dy)
        {
            FieldMap m;
            if (!Monitor.TryEnter(_fining, 2000)) return null;
            try { m = Fine(); } finally { Monitor.Exit(_fining); }
            return m?.Walk == null ? null : FieldCrossings.Beside(m.Walk, m.Nx, m.Ny, m.X0, m.Y0, m.Step, x, y, dx, dy);
        }

        /// <summary>Where somebody can walk, in steps of a metre, read once; null in a storm, before the ground has come, and where the map itself isn't known or can't be trusted.</summary>
        private FieldMap Fine()
        {
            lock (_fining)
            {
                if (_fineRead || Ground == null || Siege) return _fine;
                _fineRead = true;
                if (Map()?.Walk == null) return null;
                List<double[]> edge = Js.Points(Ground["edge"]);
                return _fine = MapFiles.ReadWalking(Js.Str(Ground["folder"]), edge.Min(p => p[0]), edge.Min(p => p[1]), edge.Max(p => p[0]), edge.Max(p => p[1]), 1, Js.Str(Ground["levels"]), Groups("closed"), Groups("joined"));
            }
        }

        /// <summary>How high men stand at a place: on the highest of its floors, for a bridge lies over what is under it.</summary>
        internal double Standing(double x, double y)
        {
            lock (_reading)
            {
                List<double> floors = (_fine ?? _map)?.StandAt(x, y);
                return floors != null && floors.Count > 0 ? floors[^1] : _map?.HeightAt(x, y) ?? 0;
            }
        }

        /// <summary>What can't be done in this battle because of its map's files, for the agent's message, the log and my screen: "map" (nothing is known of the ground) or "spots" (only no places can be looked for).</summary>
        public (string what, string why)? Trouble { get; private set; }

        private FieldMap ReadMap()
        {
            if (Ground == null) return null;
            FieldMap m = ReadFiles();
            Trouble = m == null ? ("map", MapWhy ?? "not known why") : m.Faces == null ? ("spots", m.Fault ?? "its walking ground isn't in the files") : null;
            return m;
        }

        /// <summary>The groups of walking ground that are shut in this battle, or that the game joins; null when the wake names none.</summary>
        private List<int> Groups(string field) => (Ground[field] as JArray)?.Select(Js.Num).Where(double.IsFinite).Select(v => (int)v).ToList();

        private FieldMap ReadFiles()
        {
            string folder = Js.Str(Ground["folder"]);
            string key = folder ?? "";
            if (key == _mapKey) return _map;
            _mapKey = key;
            _map = null;
            if (string.IsNullOrWhiteSpace(folder)) { MapWhy = "the wake names no folder for the map"; return null; }
            // the module sees its paths from the game's own folder, this program from another
            if (!Path.IsPathFullyQualified(folder)) { MapWhy = "the wake names the map's folder without a full path: " + folder; return null; }
            if (!Directory.Exists(folder)) { MapWhy = "the map's folder is not there: " + folder; return null; }
            List<double[]> edge = Js.Points(Ground["edge"]);
            if (edge.Count < 3) { MapWhy = "the wake names no edge of the field"; return null; }
            FieldMap m;
            try
            {
                m = MapFiles.Read(folder, edge.Min(p => p[0]), edge.Min(p => p[1]), edge.Max(p => p[0]), edge.Max(p => p[1]), Siege ? 1 : 2, Siege, Js.Str(Ground["levels"]), Groups("closed"), Groups("joined"));
                if (m == null) { MapWhy = "the map's files couldn't be read"; return null; }
                List<double[]> points = Points(Ground);
                if (points.Count > 0 && m.Fault != null && points.All(p => m.HeightAt(p[0], p[1]) == null)) { MapWhy = "the map's heights couldn't be read (" + m.Fault + ")"; return null; }
                if (points.Count > 0 && !MapFiles.Agrees(m, points)) { MapWhy = "the heights in the map's files don't agree with the game's" + (m.Fault == null ? "" : " (" + m.Fault + ")"); return null; }
            }
            catch (Exception e) { MapWhy = "the map's files couldn't be read: " + e.Message; return null; }
            MapWhy = m.Fault == null ? "" : "in part: " + m.Fault;
            if (Siege && string.IsNullOrWhiteSpace(Js.Str(Ground["levels"])) && m.Walk != null)
            {
                // a castle's files hold every stage its walls were ever built to; which one stands only the game knows, and a wall drawn where none is would be a guess
                m.Walk = null;
                MapWhy = (MapWhy.Length == 0 ? "" : MapWhy + "; ") + "the walls are left out: the wake doesn't say which stage of them stands (ground.levels)";
            }
            return _map = m;
        }

        /// <summary>The game's own heights at some points, as x, y, height: named by the wake, or taken from its survey (20 of them, spread over it).</summary>
        internal static List<double[]> Points(JObject ground)
        {
            var pts = new List<double[]>();
            foreach (JArray p in (ground?["points"] as JArray ?? new JArray()).OfType<JArray>())
                if (p.Count >= 3 && double.IsFinite(Js.Num(p[2]))) pts.Add(new[] { Js.Num(p[0]), Js.Num(p[1]), Js.Num(p[2]) });
            if (pts.Count > 0 || ground?["survey"] is not JObject s || s["heights"] is not JArray h) return pts;
            double x0 = Js.Num(s["x0"]), y0 = Js.Num(s["y0"]), step = Js.Num(s["step"]);
            int nx = (int)Js.Num(s["nx"]), ny = (int)Js.Num(s["ny"]);
            if (!(step > 0) || nx < 2 || ny < 2 || h.Count != nx * ny) return pts;
            List<double[]> edge = Js.Points(ground["edge"]);
            for (int i = 1; i <= 400 && pts.Count < 20; i++)
            {
                int k = (int)((long)i * 7919 % h.Count);
                double x = x0 + k % nx * step, y = y0 + k / nx * step;
                if (GroundPieces.Inside(edge, x, y)) pts.Add(new[] { x, y, Js.Num(h[k]) });
            }
            return pts;
        }
    }
}
