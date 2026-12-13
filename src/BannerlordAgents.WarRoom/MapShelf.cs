using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using BannerlordAgents.Routes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// War room 0.25.0 (docs/MAPS.md): the maps on a files agent's shelf (option 1, files\maps\: the realm at a glance and up to three fronts, with maps.md saying
    /// what each shows) and the danger page (option 4, files\danger.md), written after each build of the shelf; and "WarRoom maps", which draws them once into a
    /// scratch folder from a realm's view file or a kept frame (for the mock-ups, the checks and the test's replays).
    /// </summary>
    internal sealed class MapShelf
    {
        public const string Folder = "maps", DangerFile = "danger.md";
        /// <summary>For the self-test: the made-up map in place of the copied one.</summary>
        internal static WalkMap TestMap;
        private readonly List<(double hours, string view)> _past = new List<(double, string)>();
        private string _lastKey;

        /// <summary>The facts of one view: the map, the ways and the danger, or null when the map is not copied.</summary>
        public static MapFacts Facts(JsonObject view, string root, Action<string> say, bool frame = false, string realm = null)
        {
            WalkMap m = TestMap;
            if (m == null)
            {
                string dir = WalkMap.FindDir(root, MapView.S(view["map"]));
                if (dir == null) return null;
                m = MapStore.Get(dir);
            }
            MapView v = frame ? MapView.FromFrame(view, realm, m) : MapView.FromView(view, m);
            return new MapFacts(v, m, MapWays.For(m, say)).WorkOutDanger();
        }

        /// <summary>
        /// Writes what the settings ask for into the shelf's folder: the maps (maps_pages) and the danger page (danger_page); the placebo maps instead when the test asks
        /// for them. Returns a line for the war room's log, or null when nothing was asked or nothing changed (the same hour drawn already).
        /// </summary>
        public string Write(string filesDir, string viewText, Config c, string root, Action<string> say, Shelf shelf = null)
        {
            if (!c.MapsPages && !c.DangerPage) return null;
            if (string.IsNullOrEmpty(viewText) || JsonNode.Parse(viewText) is not JsonObject view) return null;
            double hours = MapView.N(view["hours"]);
            string key = hours.ToString("0.0", CultureInfo.InvariantCulture) + "|" + c.MapsPages + c.DangerPage + c.MapsPlacebo;
            if (key == _lastKey && Directory.Exists(Path.Combine(filesDir, Folder)) == c.MapsPages) return null;
            _lastKey = key;
            _past.Add((hours, viewText));
            _past.RemoveAll(p => p.hours < hours - 72 || p.hours > hours);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            MapFacts f = Facts(view, root, say);
            if (f == null) return "Maps: the walking map is not copied yet, so no maps were drawn.";
            var said = new List<string>();
            if (c.DangerPage)
            {
                string page = f.DangerPage();
                MapCanvas.WriteFile(Path.Combine(filesDir, DangerFile), Encoding.UTF8.GetBytes(page));
                if (shelf != null) shelf.Pages["danger"] = page;
                said.Add("danger page");
            }
            if (c.MapsPages)
            {
                MapFacts drawFrom = f;
                bool blank = c.MapsPlacebo == "blank";
                if (c.MapsPlacebo == "stale")
                {
                    // the test's check that the agent looks: the realm's view of a day before, drawn under today's date
                    var old = _past.Where(p => p.hours <= hours - 24).OrderByDescending(p => p.hours).FirstOrDefault();
                    if (old.view != null && JsonNode.Parse(old.view) is JsonObject ov) { drawFrom = Facts(ov, root, say); drawFrom.View.Date = f.View.Date; }
                    else blank = true;
                }
                string dir = Path.Combine(filesDir, Folder);
                var index = new StringBuilder();
                index.AppendLine("# Maps of your realm, " + f.View.Date);
                index.AppendLine();
                index.AppendLine("Pictures drawn from what your realm sees, afresh at every wake. Open one with the Read tool when you want to see where things lie; the exact numbers are in your pages and questions.");
                index.AppendLine("On every map: light ground is walkable, dark is mountain or cliff (no way through), blue is river or lake (crossed only at bridges and fords). Brown lines are the walkable ways between towns and castles; a black mark ✕ is the narrowest place on a way, with its width; bridges and fords have their own marks; each carries its spot name (pX_Y), as the way answers use. Along the edges: the map's own coordinates.");
                index.AppendLine();
                var written = new List<string>();
                MapMaker.Drawn ov2 = MapMaker.Overview(drawFrom, blank);
                if (ov2 != null)
                {
                    MapCanvas.WriteFile(Path.Combine(dir, "realm.png"), ov2.Png);
                    written.Add("realm.png");
                    index.AppendLine("- realm.png: your realm and its borders at a glance (" + ov2.Width + "x" + ov2.Height + "): holdings with garrisons, your armies and lords, the enemies seen and where they went.");
                }
                int n = 0;
                foreach (var front in MapMaker.Fronts(drawFrom))
                {
                    MapMaker.Drawn fr = MapMaker.Front(drawFrom, front, blank);
                    string name = "front-" + (++n) + ".png";
                    MapCanvas.WriteFile(Path.Combine(dir, name), fr.Png);
                    written.Add(name);
                    index.AppendLine("- " + name + ": the front by " + front.name + " (" + fr.Width + "x" + fr.Height + "): each of your lords ringed by the enemy that can reach him within a day or two against the help that can be there within a day; shaded where enemies can be within one and two days.");
                }
                if (n == 0) index.AppendLine("- No front: no enemy lord your realm knows of can reach your lands within two days.");
                foreach (string old in Directory.Exists(dir) ? Directory.GetFiles(dir, "front-*.png") : Array.Empty<string>())
                    if (!written.Contains(Path.GetFileName(old))) try { File.Delete(old); } catch (IOException) { }
                MapCanvas.WriteFile(Path.Combine(dir, "maps.md"), Encoding.UTF8.GetBytes(index.ToString()));
                said.Add(written.Count + " map" + (written.Count == 1 ? "" : "s") + (c.MapsPlacebo != "off" ? " (placebo: " + (blank ? "blank" : "a day old") + ")" : ""));
            }
            else if (Directory.Exists(Path.Combine(filesDir, Folder)))
                try { Directory.Delete(Path.Combine(filesDir, Folder), true); } catch (IOException) { }
            if (!c.DangerPage && File.Exists(Path.Combine(filesDir, DangerFile))) try { File.Delete(Path.Combine(filesDir, DangerFile)); } catch (IOException) { }
            return "Maps: " + string.Join(" and ", said) + " for " + f.View.Date + " (" + Math.Round(sw.Elapsed.TotalMilliseconds) + " ms, the danger " + Math.Round(f.Ms) + " ms).";
        }

        // ---------- WarRoom maps: drawn once into a scratch folder ----------

        public static int Command(string[] args)
        {
            string Arg(string name) { for (int i = 0; i < args.Length - 1; i++) if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1]; return null; }
            string root = RouteTool.DefaultRoot();
            string realm = Arg("--realm"), framePath = Arg("--frame"), viewPath = Arg("--view");
            string outDir = Arg("--out") ?? Path.Combine(Path.GetTempPath(), "BannerlordAgents-maps-" + (realm ?? "realm"));
            Directory.CreateDirectory(outDir);
            JsonObject view;
            bool frame = framePath != null;
            if (frame)
            {
                using var gz = new GZipStream(File.OpenRead(framePath), CompressionMode.Decompress);
                using var sr = new StreamReader(gz, Encoding.UTF8);
                view = JsonNode.Parse(sr.ReadToEnd()) as JsonObject;
                if (realm == null) { Console.WriteLine("--frame needs --realm"); return 1; }
            }
            else
            {
                if (viewPath == null)
                {
                    if (realm == null) { Console.WriteLine("Usage: WarRoom maps --realm <realm> [--view file | --frame kept-frame.json.gz] [--out dir] [--decision lord:holding[:verb]] [--around id] [--placebo blank]"); return 1; }
                    string cur = Room.ReadShared(Path.Combine(root, "live", "current.json"));
                    string campaign = cur == null ? null : MapView.S(JsonNode.Parse(cur)?["campaign"]);
                    viewPath = Path.Combine(root, "live", campaign ?? "unknown", "view_" + realm + ".json");
                }
                view = JsonNode.Parse(File.ReadAllText(viewPath)) as JsonObject;
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            MapFacts f = Facts(view, root, Console.WriteLine, frame, realm);
            if (f == null) { Console.WriteLine("The walking map named in the view is not copied."); return 1; }
            Console.WriteLine("Facts for " + f.View.RealmName + ", " + f.View.Date + ": " + f.View.Own.Count + " own lords, " + f.View.Enemies.Count + " enemies known; danger in " + Math.Round(f.Ms) + " ms; "
                              + f.Ways.Ways.Count + " ways, " + f.Ways.Chokes.Count + " chokepoints.");
            bool blank = Arg("--placebo") == "blank";
            void Save(string name, MapMaker.Drawn d)
            {
                if (d == null) return;
                MapCanvas.WriteFile(Path.Combine(outDir, name), d.Png);
                Console.WriteLine(name + ": " + d.Width + "x" + d.Height + ", about " + d.Tokens + " image tokens");
                if (d.Words.Length > 0) File.WriteAllText(Path.Combine(outDir, Path.ChangeExtension(name, ".txt")), d.Words);
            }
            Save("realm.png", MapMaker.Overview(f, blank));
            int n = 0;
            foreach (var front in MapMaker.Fronts(f)) Save("front-" + (++n) + ".png", MapMaker.Front(f, front, blank));
            File.WriteAllText(Path.Combine(outDir, "danger.md"), f.DangerPage());
            string around = Arg("--around");
            if (around != null)
            {
                MapParty p = f.View.Own.Concat(f.View.Enemies).FirstOrDefault(q => q.Id == around || q.Lord == around);
                MapPlace pl = f.View.Places.FirstOrDefault(q => q.Id == around);
                if (p != null || pl != null)
                    Save("around.png", MapMaker.Area(f, p?.X ?? pl.X, p?.Y ?? pl.Y, 110, p?.Title ?? pl.Name, new MapMaker.Layers { Danger = true, Reach = true }));
            }
            string decision = Arg("--decision");
            if (decision != null)
            {
                string[] parts = decision.Split(':');
                MapParty lord = f.View.Own.FirstOrDefault(q => q.Lord == parts[0] || q.Id == parts[0]);
                MapPlace target = f.View.Places.FirstOrDefault(q => q.Id == (parts.Length > 1 ? parts[1] : ""));
                if (lord == null || target == null) Console.WriteLine("--decision: no such lord or holding (" + decision + ")");
                else
                {
                    MapDecision d = MapDecision.Work(f, new Finder(f.Map), lord, target, parts.Length > 2 ? parts[2] : "besiege", null);
                    Save("decision.png", MapMaker.Decision(f, d));
                }
            }
            Console.WriteLine("Done in " + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s: " + outDir);
            return 0;
        }
    }

    /// <summary>One walking map a process, loaded once (the shelf's maps, the map question, the decisions).</summary>
    internal static class MapStore
    {
        private static readonly object Gate = new object();
        private static WalkMap _m;
        private static string _dir;

        public static WalkMap Get(string dir)
        {
            lock (Gate)
            {
                if (_m == null || _dir != dir) { _m = WalkMap.Load(dir); _dir = dir; }
                return _m;
            }
        }
    }
}

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// "WarRoom mapcheck [--model m]" (0.25.0, docs/MAPS.md): one real, short call (a small model by default) proving both ways a picture reaches the agent: in the message
    /// (the decision maps) and as a question's answer (show_map). The model is asked what the titles printed on the two pictures say; neither title is in any text it gets.
    /// The made-up map only; no game and no agent folder.
    /// </summary>
    internal sealed class MapCheckHost : IToolHost
    {
        private readonly byte[] _png;
        public int Asked;
        public MapCheckHost(byte[] png) { _png = png; }
        public string Server => "routes";
        public IEnumerable<string> Tools => new[] { RouteTool.MapName };

        public JsonNode Handle(JsonObject msg)
        {
            string method = (string)msg["method"];
            JsonNode id = msg["id"]?.DeepClone();
            if (id == null) return null;
            JsonObject result = method switch
            {
                "initialize" => new JsonObject { ["protocolVersion"] = (string)msg["params"]?["protocolVersion"] ?? "2025-06-18", ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() }, ["serverInfo"] = new JsonObject { ["name"] = Server, ["version"] = "0.25.0" } },
                "tools/list" => new JsonObject { ["tools"] = new JsonArray(RouteTool.MapDefinition()) },
                "tools/call" => Picture(),
                _ => new JsonObject()
            };
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
        }

        private JsonObject Picture()
        {
            Asked++;
            return new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "image", ["data"] = Convert.ToBase64String(_png), ["mimeType"] = "image/png" }, new JsonObject { ["type"] = "text", ["text"] = "Here is the map." }) };
        }

        public static int Run(string model)
        {
            string root = Path.Combine(Path.GetTempPath(), "warroom-mapcheck");
            Directory.CreateDirectory(root);
            WalkMap m = Samples.SmallMap();
            m.Dir = root;
            MapShelf.TestMap = m;
            try
            {
                string view = "{\"realm\":\"new_kingdom\",\"realm_name\":\"Arnor\",\"date\":\"Spring 1, 1090, 10:00\",\"hours\":1000,\"map\":\"test\","
                    + "\"own\":[{\"id\":\"pk\",\"lord\":\"lord_k\",\"name\":\"Kisha\",\"x\":12,\"y\":55,\"men\":300,\"army_men\":2000,\"strength\":4000,\"doing\":\"waiting\",\"pace\":2.5},"
                    + "{\"id\":\"pb\",\"lord\":\"lord_b\",\"name\":\"Bera\",\"x\":60,\"y\":20,\"men\":110,\"strength\":200,\"doing\":\"patrolling\",\"pace\":3.4}],"
                    + "\"seen\":[{\"id\":\"e1\",\"lord\":\"lord_e1\",\"name\":\"Urzok\",\"relation\":\"enemy\",\"kind\":\"lord\",\"faction\":\"dolguldur\",\"faction_name\":\"Dol Guldur\",\"x\":66,\"y\":22,\"men\":800,\"army_men\":2000,\"strength\":4000,\"doing\":\"marching\",\"pace\":3.0}],"
                    + "\"owners\":{\"castle_d\":\"Dol Guldur\",\"town_b\":\"Dol Guldur\"}}";
                MapFacts f = MapShelf.Facts((JsonObject)JsonNode.Parse(view), root, null);
                byte[] inMessage = MapMaker.Overview(f).Png;
                MapDecision d = MapDecision.Work(f, new Finder(m), f.View.Own.First(o => o.Id == "pk"), f.View.Places.First(q => q.Id == "castle_d"), "besiege", null);
                var host = new MapCheckHost(MapMaker.Decision(f, d).Png);
                string system = Path.Combine(root, "mapcheck-system.md");
                File.WriteAllText(system, "You are checking that pictures reach you. Use the show_map tool exactly once, then answer in two short lines.\n");
                string ask = "Call show_map once (around: realm). Then answer: line 1, the title printed at the very top of the picture show_map gave you; line 2, the title printed at the very top of the picture in this message.";
                CallResult r = Claude.Run(Claude.Find(""), system, ask, model, "low", root, false, 180, 1000, tools: host, images: new[] { inMessage });
                string text = r.Text ?? r.Error ?? "";
                bool tool = text.IndexOf("Before it goes out", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Dol Amroth", StringComparison.OrdinalIgnoreCase) >= 0;
                bool message = text.IndexOf("realm at a glance", StringComparison.OrdinalIgnoreCase) >= 0;
                bool ok = r.Ok && host.Asked == 1 && tool && message;
                Console.WriteLine((ok ? "MAP CHECK PASSED" : "MAP CHECK FAILED") + ": show_map asked " + host.Asked + " time(s); the tool's picture " + (tool ? "seen" : "NOT seen")
                                  + ", the message's picture " + (message ? "seen" : "NOT seen") + "; " + Math.Round(r.Seconds, 1) + " s; answer: " + text.Replace("\n", " | "));
                return ok ? 0 : 1;
            }
            finally { MapShelf.TestMap = null; }
        }
    }
}
