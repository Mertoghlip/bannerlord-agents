using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BannerlordAgents.Common;
using BannerlordAgents.Routes;

namespace BannerlordAgents.WarRoom
{
    // War room 0.25.0 (Dec 13, docs/MAPS.md): the facts the maps are drawn from. Everything here comes from the realm's own view (the view file the
    // "ask the way" tool reads, or a kept frame's view of the realm), the places everyone knows and the walking map: never more than the realm has seen.

    /// <summary>A lord or army the realm knows: its own, or one it sees or saw (Age: hours since it was last seen, 0 in sight).</summary>
    internal sealed class MapParty
    {
        public string Id, Lord, Name, Faction = "", FactionName = "", Relation = "", Doing = "", Inside;
        public float X, Y;
        public int Men, ArmyMen;
        public double Strength, Age;
        public Pace March;
        public bool Army => ArmyMen > Men && ArmyMen > 0;
        public int AllMen => ArmyMen > 0 ? ArmyMen : Men;
        public string Short => string.IsNullOrEmpty(Name) ? Id : Name.Split(',')[0].Trim();
        public string Title => Army ? Short + "'s army" : Short;
        public string Ref => Short + " [" + (Lord ?? Id) + "]";
    }

    /// <summary>A town or castle everyone knows, with its owner (a realm's name) and the garrison where the realm has seen it.</summary>
    internal sealed class MapPlace
    {
        public string Id, Name, Kind, Owner = "";
        public float X, Y, Gx, Gy;
        public int Garrison = -1;
        public bool Own;
        public string Ref => Name + " [" + Id + "]";
    }

    internal sealed class MapTrail
    {
        public string Name;
        public List<float[]> Points = new List<float[]>();
    }

    /// <summary>One realm's view, read for the maps.</summary>
    internal sealed class MapView
    {
        public string Realm = "", RealmName = "", Date = "", Map = "";
        public double Hours = double.NaN;
        public List<MapParty> Own = new List<MapParty>(), Enemies = new List<MapParty>(), Allies = new List<MapParty>();
        public List<MapPlace> Places = new List<MapPlace>();
        public List<MapTrail> Trails = new List<MapTrail>();
        /// <summary>The enemy realms by how many of their lords the realm knows, most first: their colours on the maps.</summary>
        public List<string> EnemyRealms = new List<string>();
        public Pace Usual = Pace.FromSpeed(3.4f);
        /// <summary>Each place's owner (a realm's name) as the realm knows it, and the walking map's places (war room 0.25.3: villages too, by PlaceOf).</summary>
        public Dictionary<string, string> Owners = new Dictionary<string, string>(StringComparer.Ordinal);
        private WalkMap _m;

        /// <summary>A town, castle or village by its id, any case (war room 0.25.3: the agent asked for a march to a village), or null; hideouts are none.</summary>
        public MapPlace PlaceOf(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            id = id.Trim().Trim('[', ']').Trim();
            MapPlace p = Places.FirstOrDefault(q => string.Equals(q.Id, id, StringComparison.OrdinalIgnoreCase));
            if (p != null || _m == null) return p;
            Place v = _m.Places.FirstOrDefault(q => string.Equals(q.Id, id, StringComparison.OrdinalIgnoreCase) && q.Kind != "hideout");
            if (v == null) return null;
            Owners.TryGetValue(v.Id, out string owner);
            bool gate = v.Gx != 0 || v.Gy != 0;
            return new MapPlace { Id = v.Id, Name = v.Name, Kind = v.Kind, Owner = owner ?? "", X = v.X, Y = v.Y, Gx = gate ? v.Gx : v.X, Gy = gate ? v.Gy : v.Y, Own = !string.IsNullOrEmpty(owner) && owner == RealmName };
        }

        public static MapView FromView(JsonObject view, WalkMap m)
        {
            var v = new MapView { Realm = S(view["realm"]) ?? "", RealmName = S(view["realm_name"]) ?? "", Date = S(view["date"]) ?? "", Map = S(view["map"]) ?? "", Hours = N(view["hours"]) };
            foreach (JsonObject o in A(view["own"])) v.Own.Add(Party(o, "own", v.Realm, v.RealmName));
            v.ReadOthers(A(view["seen"]), A(view["last_seen"]));
            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            if (view["owners"] is JsonObject ow) foreach (var kv in ow) owners[kv.Key] = S(kv.Value) ?? "";
            v.ReadPlaces(m, owners, A(view["holdings"]).Concat(A(view["frontier"])));
            v.ReadTrails(A(view["trails"]));
            v.Finish();
            return v;
        }

        /// <summary>A kept frame's view of one realm (live\(campaign)\(load)\frames\h(hour).json.gz): its own lords are "forces"; owners are the frame's public settlements.</summary>
        public static MapView FromFrame(JsonObject frame, string realm, WalkMap m)
        {
            JsonObject view = frame["realms"]?[realm]?["view"] as JsonObject ?? throw new InvalidDataException("the frame has no view of " + realm);
            var v = new MapView { Realm = realm, RealmName = S(view["faction_name"]) ?? realm, Map = S(frame["map"]) ?? "", Hours = N(frame["hours"]) };
            v.Date = (S(frame["date"]) ?? "") + (double.IsNaN(v.Hours) ? "" : ", " + ((int)(v.Hours % 24)).ToString("00", CultureInfo.InvariantCulture) + ":00");
            foreach (JsonObject o in A(view["forces"])) if (S(o["kind"]) == "lord") v.Own.Add(Party(o, "own", realm, v.RealmName));
            v.ReadOthers(A(view["seen"]), A(view["last_seen"]));
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JsonObject f in A(frame["factions"])) names[S(f["id"]) ?? ""] = S(f["name"]) ?? "";
            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JsonObject s in A(frame["settlements"])) { string fid = S(s["faction"]) ?? ""; owners[S(s["id"]) ?? ""] = names.TryGetValue(fid, out string n) ? n : fid; }
            v.ReadPlaces(m, owners, A(view["holdings"]).Concat(A(view["frontier"])));
            v.ReadTrails(A(view["trails"]));
            v.Finish();
            return v;
        }

        private void ReadOthers(IEnumerable<JsonObject> seen, IEnumerable<JsonObject> last)
        {
            var ids = new HashSet<string>(Own.Select(o => o.Id), StringComparer.Ordinal);
            foreach ((JsonObject o, bool now) in seen.Select(o => (o, true)).Concat(last.Select(o => (o, false))))
            {
                if (S(o["kind"]) != "lord") continue;
                string rel = S(o["relation"]) ?? "";
                MapParty p = Party(o, rel, S(o["faction"]), S(o["faction_name"]));
                if (!ids.Add(p.Id)) continue;
                double seenAt = N(o["seen_hours"]);
                p.Age = now || double.IsNaN(seenAt) || double.IsNaN(Hours) ? 0 : Math.Max(0, Hours - seenAt);
                if (rel == "enemy") Enemies.Add(p); else if (rel == "ally") Allies.Add(p);
            }
        }

        private void ReadPlaces(WalkMap m, Dictionary<string, string> owners, IEnumerable<JsonObject> seenHoldings)
        {
            _m = m;
            Owners = owners;
            var garrison = new Dictionary<string, int>(StringComparer.Ordinal);
            var own = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonObject h in seenHoldings)
            {
                string id = S(h["id"]);
                if (id == null) continue;
                if (h["garrison"] is JsonValue g && g.TryGetValue(out double gv) && gv >= 0) garrison[id] = (int)gv;
                if (S(h["faction"]) == Realm) own.Add(id);
            }
            foreach (Place p in m.Places)
            {
                if (p.Kind != "town" && p.Kind != "castle") continue;
                owners.TryGetValue(p.Id, out string owner);
                var mp = new MapPlace
                {
                    Id = p.Id, Name = p.Name, Kind = p.Kind, Owner = owner ?? "", X = p.X, Y = p.Y, Gx = p.Gx != 0 || p.Gy != 0 ? p.Gx : p.X, Gy = p.Gx != 0 || p.Gy != 0 ? p.Gy : p.Y,
                    Own = own.Contains(p.Id) || (!string.IsNullOrEmpty(owner) && owner == RealmName)
                };
                if (garrison.TryGetValue(p.Id, out int gn)) mp.Garrison = gn;
                Places.Add(mp);
            }
        }

        private void ReadTrails(IEnumerable<JsonObject> trails)
        {
            foreach (JsonObject t in trails)
            {
                var tr = new MapTrail { Name = S(t["name"]) ?? "" };
                foreach (JsonObject q in A(t["points"])) tr.Points.Add(new[] { (float)N(q["x"]), (float)N(q["y"]) });
                if (tr.Points.Count >= 2) Trails.Add(tr);
            }
        }

        private void Finish()
        {
            var paces = Own.Where(o => o.March != null).Select(o => o.March).OrderBy(p => p.OpenSpeed).ToList();
            if (paces.Count > 0) Usual = paces[paces.Count / 2];
            foreach (MapParty p in Own.Concat(Enemies).Concat(Allies)) p.March ??= Usual;
            EnemyRealms = Enemies.GroupBy(e => e.Faction).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
            // who is inside a holding: at its gate or on it, and "inside ..." in what it is doing
            foreach (MapParty p in Own.Concat(Enemies).Concat(Allies))
            {
                if (!(p.Doing ?? "").StartsWith("inside ", StringComparison.Ordinal)) continue;
                string name = p.Doing.Substring(7).Trim();
                MapPlace at = Places.FirstOrDefault(q => q.Name == name) ?? Places.OrderBy(q => WalkMap.Dist(q.X, q.Y, p.X, p.Y)).FirstOrDefault();
                if (at != null && WalkMap.Dist(at.X, at.Y, p.X, p.Y) <= 6) p.Inside = at.Id;
            }
        }

        private static MapParty Party(JsonObject o, string relation, string faction, string factionName)
        {
            var p = new MapParty
            {
                Id = S(o["id"]) ?? "", Lord = S(o["lord"]), Name = S(o["name"]) ?? "", Relation = relation, Faction = faction ?? "", FactionName = factionName ?? "",
                Doing = S(o["doing"]) ?? "", X = (float)N(o["x"]), Y = (float)N(o["y"]), Men = (int)Z(o["men"]), ArmyMen = (int)Z(o["army_men"]), Strength = Z(o["strength"])
            };
            if (o["army_strength"] is JsonValue asv && asv.TryGetValue(out double ast) && ast > p.Strength) p.Strength = ast;
            p.March = RouteTool.MarchOf(o["march"]);
            if (p.March == null)
            {
                double pace = Z(o["pace"]);
                if (pace <= 0.05) pace = Z(o["final_speed"]);
                if (pace > 0.05) p.March = Pace.FromSpeed((float)pace);
            }
            return p;
        }

        internal static IEnumerable<JsonObject> A(JsonNode n) => (n as JsonArray ?? new JsonArray()).OfType<JsonObject>();
        internal static string S(JsonNode n) => n is JsonValue v && v.TryGetValue(out string s) ? s : null;
        internal static double N(JsonNode n) => n is JsonValue v && v.TryGetValue(out double d) ? d : double.NaN;
        private static double Z(JsonNode n) { double d = N(n); return double.IsNaN(d) ? 0 : d; }
    }

    /// <summary>
    /// How soon a party could be anywhere near it: a search over the walking map's cells at its own pace, ground by ground, a day's light and dark averaged (the game's
    /// rules, GamePace.DayAverage), out to a few days. Eight neighbours a cell, no corner cut through rock, so a little slower than the game's own straight-pulled ways:
    /// near enough for "who can be there within a day or two"; the exact hours are the "ask the way" question's.
    /// </summary>
    internal sealed class MapReach
    {
        private readonly WalkMap _m;
        private readonly float[] _t;
        private readonly List<int> _touched = new List<int>();
        /// <summary>The soonest any enemy run since the last ResetEnemies could be at each cell (hours from now), for the reach rings.</summary>
        public readonly float[] EnemySoonest;

        public MapReach(WalkMap m)
        {
            _m = m;
            _t = new float[m.W * m.H];
            Array.Fill(_t, float.PositiveInfinity);
            EnemySoonest = new float[m.W * m.H];
            Array.Fill(EnemySoonest, float.PositiveInfinity);
        }

        public void ResetEnemies() => Array.Fill(EnemySoonest, float.PositiveInfinity);

        /// <summary>Runs from (x, y) out to maxHours. head: hours already gone (an enemy seen earlier) taken off every time, never below 0. Returns false when it stands on no ground.</summary>
        public bool Run(float x, float y, Pace p, float maxHours, float head = 0, bool enemy = false)
        {
            foreach (int i in _touched) _t[i] = float.PositiveInfinity;
            _touched.Clear();
            int start = _m.NearestWalkable(x, y, 12);
            if (start < 0) return false;
            var per = new float[256];
            for (int g = 0; g < 256; g++)
            {
                if (!_m.IsWalkable((byte)g)) { per[g] = float.PositiveInfinity; continue; }
                float u = GamePace.DayAverage(p ?? Pace.FromSpeed(3.4f), g);
                per[g] = u > 0.05f ? _m.Cell / u : float.PositiveInfinity;
            }
            int W = _m.W, H = _m.H;
            var q = new PriorityQueue<int, float>();
            _t[start] = 0; _touched.Add(start); q.Enqueue(start, 0);
            const float D = 1.41421356f;
            while (q.TryDequeue(out int c, out float t))
            {
                if (t > _t[c]) continue;
                if (t > maxHours) break;
                if (enemy) { float s = Math.Max(0, t - head); if (s < EnemySoonest[c]) EnemySoonest[c] = s; }
                int cx = c % W, cy = c / W;
                float pc = per[_m.Ground[c]];
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                    int n = ny * W + nx;
                    if (!_m.Walk[n]) continue;
                    if (dx != 0 && dy != 0 && (!_m.Walk[cy * W + nx] || !_m.Walk[ny * W + cx])) continue;
                    float nt = t + (dx != 0 && dy != 0 ? D : 1f) * 0.5f * (pc + per[_m.Ground[n]]);
                    if (nt < _t[n])
                    {
                        if (float.IsPositiveInfinity(_t[n])) _touched.Add(n);
                        _t[n] = nt;
                        q.Enqueue(n, nt);
                    }
                }
            }
            _head = head;
            return true;
        }

        private float _head;

        /// <summary>Hours from the last run's start to (x, y), less its head start; +inf beyond its reach.</summary>
        public float HoursTo(float x, float y)
        {
            int i = _m.NearestWalkable(x, y, 6);
            return i < 0 ? float.PositiveInfinity : Math.Max(0, _t[i] - _head);
        }
    }

    /// <summary>The danger round one of the realm's lords or armies: the enemy that could be on it within one and two days, and the help that could be there within a day.</summary>
    internal sealed class MapDanger
    {
        public MapParty Lord;
        public List<(MapParty who, double hours)> Threats = new List<(MapParty, double)>();
        public List<(MapParty who, double hours)> Helps = new List<(MapParty, double)>();
        public double T24, T48, H24;
        /// <summary>high: more enemy than help within a day; some: within two days; low: enemy within two days but less than the help; none.</summary>
        public string Level => T48 <= 0 ? "none" : T24 > 1.2 * H24 ? "high" : T48 > 1.2 * H24 ? "some" : "low";
    }

    /// <summary>A walkable way between two neighbouring towns or castles, and the chokepoints those ways go through (worked out once a map and kept beside it).</summary>
    internal sealed class MapWays
    {
        public sealed class Choke { public string Kind; public float X, Y, Width; public int Ways; }
        public List<List<float[]>> Ways = new List<List<float[]>>();
        public List<Choke> Chokes = new List<Choke>();
        public const int Version = 1;

        public static MapWays For(WalkMap m, Action<string> say = null)
        {
            string file = Path.Combine(m.Dir ?? ".", "map-ways-v" + Version + ".json");
            try { if (File.Exists(file)) return JsonSerializer.Deserialize<MapWays>(File.ReadAllText(file), new JsonSerializerOptions { IncludeFields = true }) ?? new MapWays(); }
            catch (JsonException) { }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var w = Build(m);
            try { File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(w, new JsonSerializerOptions { IncludeFields = true })); File.Move(file + ".tmp", file, true); } catch (IOException) { }
            say?.Invoke("Maps: the ways between towns and castles worked out once for this map (" + w.Ways.Count + " ways, " + w.Chokes.Count + " chokepoints, " + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s).");
            return w;
        }

        private static MapWays Build(WalkMap m)
        {
            var places = m.Places.Where(p => p.Kind == "town" || p.Kind == "castle").ToList();
            var pairs = new HashSet<(string, string)>();
            foreach (Place a in places)
                foreach (Place b in places.Where(b => b.Id != a.Id).OrderBy(b => WalkMap.Dist(a.X, a.Y, b.X, b.Y)).Take(3))
                    if (WalkMap.Dist(a.X, a.Y, b.X, b.Y) <= 140) pairs.Add(string.CompareOrdinal(a.Id, b.Id) < 0 ? (a.Id, b.Id) : (b.Id, a.Id));
            var byId = places.ToDictionary(p => p.Id);
            var w = new MapWays();
            var raw = new List<(string kind, float x, float y, float width, (string, string) way)>();
            var finder = new Finder(m);
            foreach ((string ia, string ib) in pairs)
            {
                Place a = byId[ia], b = byId[ib];
                float ax = a.Gx != 0 || a.Gy != 0 ? a.Gx : a.X, ay = a.Gx != 0 || a.Gy != 0 ? a.Gy : a.Y, bx = b.Gx != 0 || b.Gy != 0 ? b.Gx : b.X, by = b.Gx != 0 || b.Gy != 0 ? b.Gy : b.Y;
                RouteResult r = finder.Find(ax, ay, bx, by);
                if (!r.Ok || r.Points.Count < 2) continue;
                if (r.Length > 2.0f * Math.Max(1f, r.Straight) && r.Length > 60) continue;   // a long way round is no neighbour's way
                w.Ways.Add(r.Points.Select(pt => new[] { (float)Math.Round(pt[0], 1), (float)Math.Round(pt[1], 1) }).ToList());
                if (!float.IsInfinity(r.NarrowWidth) && r.NarrowWidth <= 3f) raw.Add(("narrow", r.NarrowX, r.NarrowY, r.NarrowWidth, (ia, ib)));
                foreach (RouteCrossing c in r.Crossings)
                    raw.Add((c.Ground == BannerlordAgents.Routes.Ground.Fording ? "ford" : "bridge", c.X, c.Y, 0, (ia, ib)));
            }
            var merged = new List<(Choke c, HashSet<(string, string)> ways)>();
            foreach (var r in raw)
            {
                var hit = merged.FirstOrDefault(x => x.c.Kind == r.kind && WalkMap.Dist(x.c.X, x.c.Y, r.x, r.y) <= 5);
                if (hit.c != null) { hit.ways.Add(r.way); if (r.width > 0) hit.c.Width = hit.c.Width > 0 ? Math.Min(hit.c.Width, r.width) : r.width; }
                else merged.Add((new Choke { Kind = r.kind, X = (float)Math.Round(r.x, 1), Y = (float)Math.Round(r.y, 1), Width = r.width }, new HashSet<(string, string)> { r.way }));
            }
            foreach (var (c, ways) in merged)
            {
                c.Ways = ways.Count;
                if (ways.Count >= 2 || (c.Kind == "narrow" && c.Width <= 1.5f)) w.Chokes.Add(c);
            }
            return w;
        }

        public static string Spot(float x, float y) => "p" + Math.Round(x).ToString(CultureInfo.InvariantCulture) + "_" + Math.Round(y).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The maps' facts for one view: the danger round every lord of the realm, and the reach rings (MapReach.EnemySoonest).</summary>
    internal sealed class MapFacts
    {
        public readonly MapView View;
        public readonly WalkMap Map;
        public readonly MapReach Reach;
        public readonly List<MapDanger> Danger = new List<MapDanger>();
        public MapWays Ways;
        /// <summary>How long working the danger out took (ms).</summary>
        public double Ms;

        public MapFacts(MapView v, WalkMap m, MapWays ways = null)
        {
            View = v; Map = m; Reach = new MapReach(m); Ways = ways;
        }

        /// <summary>Who could be on each of the realm's lords within two days (enemies in sight or seen in the last day), and whose help could be there within a day.</summary>
        public MapFacts WorkOutDanger()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (MapParty o in View.Own) Danger.Add(new MapDanger { Lord = o, H24 = o.Strength });
            Reach.ResetEnemies();
            foreach (MapParty e in View.Enemies.Where(e => e.Age <= 24))
            {
                if (!Reach.Run(e.X, e.Y, e.March, 48 + (float)e.Age, (float)e.Age, enemy: true)) continue;
                foreach (MapDanger d in Danger)
                {
                    double h = Reach.HoursTo(d.Lord.X, d.Lord.Y);
                    if (h <= 48) { d.Threats.Add((e, h)); d.T48 += e.Strength; if (h <= 24) d.T24 += e.Strength; }
                }
            }
            foreach (MapParty o in View.Own)
            {
                if (!Reach.Run(o.X, o.Y, o.March, 24)) continue;
                foreach (MapDanger d in Danger)
                {
                    if (d.Lord == o) continue;
                    double h = Reach.HoursTo(d.Lord.X, d.Lord.Y);
                    if (h <= 24) { d.Helps.Add((o, h)); d.H24 += o.Strength; }
                }
            }
            foreach (MapDanger d in Danger) { d.Threats.Sort((a, b) => a.hours.CompareTo(b.hours)); d.Helps.Sort((a, b) => a.hours.CompareTo(b.hours)); }
            Ms = sw.Elapsed.TotalMilliseconds;
            return this;
        }

        /// <summary>The danger page (option 4): the same danger facts in words. Facts only.</summary>
        public string DangerPage()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Danger round your lords and armies, " + View.Date);
            sb.AppendLine();
            sb.AppendLine("Worked out from what your realm sees: enemy lords in sight or seen in the last 24 hours (a lord seen earlier counted as if he had marched on toward you since), "
                          + "by the walkable ground at each one's own pace, a day's light and dark averaged; near enough, not to the hour (ask the way for the exact hours). Strength as your other pages give it.");
            string Who(IEnumerable<(MapParty who, double hours)> list, int most)
            {
                var l = list.ToList();
                string s = string.Join(", ", l.Take(most).Select(t => t.who.Title + " " + W(t.who.AllMen) + " (" + Hrs(t.hours) + ")"));
                return l.Count > most ? s + ", and " + (l.Count - most) + " more" : s;
            }
            var field = Danger.Where(d => d.Lord.Inside == null).ToList();
            sb.AppendLine();
            sb.AppendLine("## In the field with more enemy than help within a day");
            var high = field.Where(d => d.Level == "high").OrderByDescending(d => d.T24 / Math.Max(1, d.H24)).ToList();
            if (high.Count == 0) sb.AppendLine("None.");
            foreach (MapDanger d in high)
                sb.AppendLine("- " + d.Lord.Title + " [" + (d.Lord.Lord ?? d.Lord.Id) + "] (" + W(d.Lord.AllMen) + " men, strength " + W(d.Lord.Strength) + "), " + d.Lord.Doing + ": enemy within a day "
                              + W(d.T24) + ": " + Who(d.Threats.Where(t => t.hours <= 24), 6) + ". Yours within a day " + W(d.H24) + "; the nearest help: " + (d.Helps.Count == 0 ? "none" : Who(d.Helps, 3)) + ".");
            sb.AppendLine();
            sb.AppendLine("## In the field with more enemy than help within two days");
            var some = field.Where(d => d.Level == "some").OrderByDescending(d => d.T48 / Math.Max(1, d.H24)).ToList();
            if (some.Count == 0) sb.AppendLine("None.");
            foreach (MapDanger d in some)
                sb.AppendLine("- " + d.Lord.Title + " [" + (d.Lord.Lord ?? d.Lord.Id) + "] (" + W(d.Lord.AllMen) + " men, strength " + W(d.Lord.Strength) + "), " + d.Lord.Doing + ": enemy within two days "
                              + W(d.T48) + ": " + Who(d.Threats, 5) + ". Yours within a day " + W(d.H24) + ".");
            sb.AppendLine();
            sb.AppendLine("## Your armies");
            var armies = Danger.Where(d => d.Lord.Army).ToList();
            if (armies.Count == 0) sb.AppendLine("None.");
            foreach (MapDanger d in armies)
                sb.AppendLine("- " + d.Lord.Title + " [" + (d.Lord.Lord ?? d.Lord.Id) + "] (" + W(d.Lord.AllMen) + " men, strength " + W(d.Lord.Strength) + "), " + d.Lord.Doing + ": enemy within a day " + W(d.T24)
                              + ", within two days " + W(d.T48) + (d.Threats.Count > 0 ? "; the soonest: " + Who(d.Threats, 6) : "") + ".");
            sb.AppendLine();
            sb.AppendLine("## Where enemy lords close in from several sides (three or more able to reach within two days)");
            var seenAt = new HashSet<string>();
            int n = 0;
            foreach (MapDanger d in Danger.Where(d => d.Threats.Count >= 3).OrderByDescending(d => d.T48))
            {
                string where = d.Lord.Inside ?? NearestPlace(d.Lord)?.Id ?? d.Lord.Id;
                if (!seenAt.Add(where)) continue;
                MapPlace at = View.Places.FirstOrDefault(p => p.Id == where);
                sb.AppendLine("- round " + d.Lord.Title + (at != null ? " by " + at.Name : "") + ": " + d.Threats.Count + " enemy lords, strength " + W(d.T48) + ", the first in " + Hrs(d.Threats[0].hours) + ".");
                if (++n >= 6) break;
            }
            if (n == 0) sb.AppendLine("None.");
            return sb.ToString();
        }

        public MapPlace NearestPlace(MapParty p) => View.Places.OrderBy(q => WalkMap.Dist(q.X, q.Y, p.X, p.Y)).FirstOrDefault();

        internal static string W(double n) => Math.Round(n).ToString("#,0", CultureInfo.InvariantCulture);
        internal static string Hrs(double h) => h < 0.5 ? "there now" : Math.Round(h).ToString(CultureInfo.InvariantCulture) + " h";
    }

    /// <summary>The facts of one decision (option 3): a lord's march to a holding, and who else could be there, and when.</summary>
    internal sealed class MapDecision
    {
        public MapParty Lord;
        public MapPlace Target;
        public string Verb = "besiege";
        public RouteResult Way;
        public double Hours = double.NaN;
        public string Arrive = "";
        public List<(MapParty who, double hours, RouteResult way)> Enemies = new List<(MapParty, double, RouteResult)>();
        public List<(MapParty who, double hours)> Helps = new List<(MapParty, double)>();
        public const double Horizon = 192;   // eight days

        public static MapDecision Work(MapFacts f, Finder finder, MapParty lord, MapPlace target, string verb, Func<double, string> when)
        {
            var d = new MapDecision { Lord = lord, Target = target, Verb = verb };

            d.Way = finder.Find(lord.X, lord.Y, target.Gx, target.Gy);
            if (d.Way.Ok)
            {
                d.Hours = Marching.Hours(d.Way, f.Map, lord.March, f.View.Hours, out double arrive);
                d.Arrive = when?.Invoke(arrive) ?? "";
            }
            foreach (MapParty e in f.View.Enemies.Where(e => e.Age <= 48))
            {
                if (WalkMap.Dist(e.X, e.Y, target.Gx, target.Gy) > 600) continue;
                if (!f.Reach.Run(e.X, e.Y, e.March, (float)(Horizon + e.Age), (float)e.Age)) continue;
                double h = f.Reach.HoursTo(target.Gx, target.Gy);
                if (h <= Horizon) d.Enemies.Add((e, h, null));
            }
            d.Enemies.Sort((a, b) => a.hours.CompareTo(b.hours));
            // the ways of the larger hosts that come soonest, for the picture
            for (int i = 0, drawn = 0; i < d.Enemies.Count && drawn < 12; i++)
            {
                var (e, h, _) = d.Enemies[i];
                if (e.AllMen < 300 && !e.Army) continue;
                RouteResult r = finder.Find(e.X, e.Y, target.Gx, target.Gy);
                d.Enemies[i] = (e, h, r.Ok ? r : null);
                drawn++;
            }
            foreach (MapParty o in f.View.Own.Where(o => o != lord && o.Strength >= 600))
            {
                if (!f.Reach.Run(o.X, o.Y, o.March, 96)) continue;
                double h = f.Reach.HoursTo(target.Gx, target.Gy);
                if (h <= 96) d.Helps.Add((o, h));
            }
            d.Helps.Sort((a, b) => a.hours.CompareTo(b.hours));
            return d;
        }

        public IEnumerable<(MapParty who, double hours, RouteResult way)> Within(double hours) => Enemies.Where(e => e.hours <= hours);

        /// <summary>The words that come with the decision's map: the exact numbers the picture only shows.</summary>
        public string Words()
        {
            var sb = new StringBuilder();
            string W(double n) => MapFacts.W(n);
            sb.AppendLine(Lord.Title + " [" + (Lord.Lord ?? Lord.Id) + "] (" + W(Lord.AllMen) + " men, strength " + W(Lord.Strength) + ") to " + Target.Ref + ": "
                          + (double.IsNaN(Hours) ? "no way there over walkable ground." : "about " + Math.Round(Hours) + " h by the shortest way" + (Arrive.Length > 0 ? ", there about " + Arrive : "") + "."));
            if (Target.Garrison >= 0) sb.AppendLine(Target.Name + "'s garrison as last seen: " + W(Target.Garrison) + ".");
            foreach (double band in new[] { 48.0, 96.0, Horizon })
            {
                var l = Within(band).ToList();
                sb.AppendLine("Enemy lords able to be at " + Target.Name + " within " + (band / 24).ToString("0", CultureInfo.InvariantCulture) + " days: " + l.Count + ", " + W(l.Sum(x => x.who.AllMen)) + " men, strength " + W(l.Sum(x => x.who.Strength)) + ".");
            }
            sb.AppendLine("The soonest of them (300 men or more), numbered as on the map:");
            int i = 0;
            foreach (var (e, h, _) in Enemies.Where(x => x.who.AllMen >= 300 || x.who.Army).Take(15))
                sb.AppendLine("  " + (++i) + ". " + e.Title + " [" + (e.Lord ?? e.Id) + "] (" + e.FactionName + ") " + W(e.AllMen) + " men, strength " + W(e.Strength) + ": about " + Math.Round(h) + " h" + (e.Age > 0 ? " (seen " + Math.Round(e.Age) + " h ago)" : ""));
            sb.AppendLine("Yours able to be there within four days (strength 600 or more): " + (Helps.Count == 0 ? "none." : string.Join(", ", Helps.Take(6).Select(x => x.who.Title + " " + W(x.who.AllMen) + " (about " + Math.Round(x.hours) + " h)")) + "."));
            return sb.ToString();
        }
    }
}
