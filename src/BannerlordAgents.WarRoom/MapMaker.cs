using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using BannerlordAgents.Routes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// War room 0.25.0 (docs/MAPS.md): the maps the agent sees, composed from MapFacts and drawn by MapCanvas. The overview and the fronts go on the shelf (option 1),
    /// any area with its layers answers "show me the map" (option 2), and the decision map comes before a siege, a relief or an army's gathering goes out (option 3).
    /// A placebo map (the test's check that the agent looks) is the ground and ways alone.
    /// </summary>
    internal static class MapMaker
    {
        public sealed class Drawn
        {
            public string Title = "", About = "", Words = "";
            public byte[] Png;
            public int Width, Height, Tokens;
        }

        public sealed class Layers
        {
            public bool Danger, Reach, Trails = true, Blank;
            public static Layers Plain => new Layers();
        }

        private static string Day(MapView v) => v.Date;

        // ---------- option 1: the realm at a glance, and its fronts ----------

        public static Drawn Overview(MapFacts f, bool blank = false)
        {
            MapView v = f.View;
            var xs = v.Places.Where(p => p.Own).Select(p => p.X).Concat(v.Own.Select(o => o.X)).ToList();
            var ys = v.Places.Where(p => p.Own).Select(p => p.Y).Concat(v.Own.Select(o => o.Y)).ToList();
            if (xs.Count == 0) return null;
            float x0 = xs.Min() - 30, x1 = xs.Max() + 40, y0 = ys.Min() - 25, y1 = ys.Max() + 25;
            // never taller than about 1.8 times its width, so it stays readable
            if (y1 - y0 > 1.8f * (x1 - x0)) { float mid = (x0 + x1) / 2, half = (y1 - y0) / 3.6f; x0 = mid - half; x1 = mid + half; }
            return Draw(f, x0, x1, y0, y1, 1176, "Your realm at a glance  ·  " + Day(v),
                        "What your realm sees now or saw before. Blue: yours. " + EnemyWords(v) + " Numbers: men.",
                        new Layers { Blank = blank }, gridStep: 25);
        }

        /// <summary>The fronts: the realm's holdings and lords with enemies able to reach them within two days, gathered into at most three areas, the most enemy first.</summary>
        public static List<(string name, float x0, float x1, float y0, float y1, double enemy)> Fronts(MapFacts f)
        {
            var hot = new List<(float x, float y, double enemy, string name)>();
            foreach (MapDanger d in f.Danger.Where(d => d.T48 > 0))
                hot.Add((d.Lord.X, d.Lord.Y, d.T48, f.NearestPlace(d.Lord)?.Name ?? d.Lord.Short));
            foreach (MapPlace p in f.View.Places.Where(p => p.Own))
            {
                int i = f.Map.NearestWalkable(p.Gx, p.Gy, 6);
                if (i >= 0 && f.Reach.EnemySoonest[i] <= 48) hot.Add((p.X, p.Y, 1, p.Name));
            }
            var groups = new List<List<(float x, float y, double enemy, string name)>>();
            foreach (var h in hot.OrderByDescending(h => h.enemy))
            {
                var g = groups.FirstOrDefault(gr => gr.Any(q => WalkMap.Dist(q.x, q.y, h.x, h.y) <= 110));
                if (g != null) g.Add(h); else groups.Add(new List<(float, float, double, string)> { h });
            }
            var fronts = new List<(string, float, float, float, float, double)>();
            foreach (var g in groups.OrderByDescending(gr => gr.Sum(q => q.enemy)).Take(3))
            {
                float x0 = g.Min(q => q.x) - 45, x1 = g.Max(q => q.x) + 45, y0 = g.Min(q => q.y) - 40, y1 = g.Max(q => q.y) + 40;
                if (x1 - x0 < 200) { float m = (x0 + x1) / 2; x0 = m - 100; x1 = m + 100; }
                if (y1 - y0 < 160) { float m = (y0 + y1) / 2; y0 = m - 80; y1 = m + 80; }
                if (y1 - y0 > 1.3f * (x1 - x0)) { float m = (x0 + x1) / 2, half = (y1 - y0) / 2.6f; x0 = m - half; x1 = m + half; }
                string name = g.GroupBy(q => q.name).OrderByDescending(q => q.Count()).First().Key;
                fronts.Add((name, x0, x1, y0, y1, g.Sum(q => q.enemy)));
            }
            return fronts;
        }

        public static Drawn Front(MapFacts f, (string name, float x0, float x1, float y0, float y1, double enemy) front, bool blank = false) =>
            Draw(f, front.x0, front.x1, front.y0, front.y1, 1316, "The front by " + front.name + "  ·  " + Day(f.View),
                 "Rings: enemy that can reach a lord of yours (in sight, or seen in the last day) against your help there within a day. Shading: where enemies can be within one and two days.",
                 new Layers { Danger = true, Reach = true, Blank = blank }, gridStep: 20);

        // ---------- option 2: any area the agent asks for ----------

        public static Drawn Area(MapFacts f, float cx, float cy, float radius, string what, Layers layers)
        {
            float rx = radius * 1.15f, ry = radius;
            return Draw(f, cx - rx, cx + rx, cy - ry, cy + ry, 1316, "The map you asked for: " + what + "  ·  " + Day(f.View),
                        (layers.Danger ? "Rings: enemy that can reach a lord of yours within a day or two against your help there within a day. " : "")
                        + (layers.Reach ? "Shading: where enemies can be within one and two days. " : "") + "Blue: yours. " + EnemyWords(f.View),
                        layers, gridStep: radius > 150 ? 25 : 20);
        }

        // ---------- the drawing they share ----------

        private static string EnemyWords(MapView v)
        {
            string[] colours = { "red", "orange", "purple", "brown" };
            var parts = v.EnemyRealms.Take(4).Select((r, i) => colours[i] + ": " + (v.Enemies.FirstOrDefault(e => e.Faction == r)?.FactionName ?? r)).ToList();
            return parts.Count == 0 ? "" : string.Join(", ", parts) + ".";
        }

        private static Drawn Draw(MapFacts f, float x0, float x1, float y0, float y1, int width, string title, string subtitle, Layers layers, float gridStep)
        {
            MapView v = f.View;
            using var c = new MapCanvas(f.Map, x0, x1, y0, y1, width, title, subtitle, layers.Reach && !layers.Blank ? f.Reach.EnemySoonest : null);
            c.Rulers(gridStep);
            if (f.Ways != null) { c.Ways(f.Ways); c.Chokes(f.Ways, labels: false); }
            float px = 1 / c.S;   // one picture pixel in map units
            if (!layers.Blank)
            {
                if (layers.Trails)
                    foreach (MapTrail t in v.Trails)
                        if (WalkMap.Dist(t.Points[0][0], t.Points[0][1], t.Points[^1][0], t.Points[^1][1]) > 3)
                            c.Line(t.Points, Color.FromArgb(190, 179, 38, 30), 2, dash: 6, arrow: true);
                var dz = f.Danger.ToDictionary(d => d.Lord);
                if (layers.Danger)
                    foreach (MapDanger d in f.Danger.Where(d => d.Lord.Inside == null && d.Level == "high" && c.InBox(d.Lord.X, d.Lord.Y)))
                        foreach (var (e, h) in d.Threats.Where(t => t.hours <= 24))
                            c.Line(new List<float[]> { new[] { e.X, e.Y }, new[] { d.Lord.X, d.Lord.Y } }, Color.FromArgb(120, 200, 30, 30), 2, dash: 7);
                Holdings(c, f);
                foreach (MapParty e in v.Enemies.Where(e => c.InBox(e.X, e.Y) && e.Age <= 72)) c.Party(e, c.EnemyColour(v, e.Faction), true, e.Age > 0);
                foreach (MapParty a in v.Allies.Where(a => c.InBox(a.X, a.Y))) c.Party(a, MapCanvas.Ally, false, a.Age > 0);
                var field = v.Own.Where(o => o.Inside == null && c.InBox(o.X, o.Y)).ToList();
                foreach (MapParty o in field)
                {
                    float r = c.Party(o, MapCanvas.Own, false, false);
                    if (layers.Danger && dz.TryGetValue(o, out MapDanger d)) c.Ring(o.X, o.Y, r + 5, LevelColour(d.Level), 4);
                }
                // labels: armies alone, the rest grouped where they crowd
                foreach (MapParty o in field.Where(o => o.Army))
                    c.Label(o.X, o.Y, new[] { o.Title, MapFacts.W(o.AllMen) + " men" }.Concat(DangerLine(layers, dz, o)).ToList(), Tint(layers, dz, o), 14);
                foreach (var g in Cluster(field.Where(o => !o.Army).ToList(), 40 * px))
                {
                    MapParty lead = g[0];
                    var lines = g.Count == 1 ? new List<string> { lead.Short + "  " + MapFacts.W(lead.AllMen) + " men" }.Concat(DangerLine(layers, dz, lead)).ToList()
                                             : new List<string> { g.Count + " of your lords, " + MapFacts.W(g.Sum(o => o.AllMen)) + " men", string.Join(", ", g.Take(3).Select(o => o.Short)) + (g.Count > 3 ? "…" : "") };
                    c.Label(lead.X, lead.Y, lines, g.Count == 1 ? Tint(layers, dz, lead) : MapCanvas.Own, 12);
                }
                foreach (var g in Cluster(v.Enemies.Where(e => c.InBox(e.X, e.Y) && e.Age <= 72).ToList(), 40 * px))
                {
                    MapParty lead = g[0];
                    Color col = c.EnemyColour(v, lead.Faction);
                    if (g.Count == 1)
                    {
                        if (lead.AllMen < 150 && !lead.Army) continue;
                        c.Label(lead.X, lead.Y, new[] { lead.Title + " " + MapFacts.W(lead.AllMen), lead.Age > 0 ? "seen " + Math.Round(lead.Age) + " h ago" : null }.Where(s => s != null).ToList(), col, 11, force: lead.Age == 0);
                    }
                    else c.Label(lead.X, lead.Y, new[] { g.Count + " enemy lords, " + MapFacts.W(g.Sum(e => e.AllMen)) + " men", string.Join(", ", g.Take(3).Select(e => e.Short)) + (g.Count > 3 ? "…" : "") }, col, 12);
                }
            }
            else Holdings(c, f, marksOnly: true);
            if (f.Ways != null) c.Chokes(f.Ways, labels: true);
            var key = new List<MapCanvas.KeyItem>
            {
                MapCanvas.KeySquare(MapCanvas.Own, "your town (T) or castle (C)"), MapCanvas.KeyDot(MapCanvas.Own, "your lord, or army (A)"),
                MapCanvas.KeyTri(c.EnemyColour(v, v.EnemyRealms.FirstOrDefault()), "enemy in sight now"), MapCanvas.KeyTri(c.EnemyColour(v, v.EnemyRealms.FirstOrDefault()), "enemy last seen (hours ago)", true)
            };
            if (layers.Trails) key.Add(MapCanvas.KeyLine(Color.FromArgb(179, 38, 30), "enemy movement seen, last days", 2));
            if (layers.Danger)
                key.AddRange(new[]
                {
                    MapCanvas.KeyRing(MapCanvas.High, "more enemy than help within a day"), MapCanvas.KeyRing(MapCanvas.Some, "more enemy than help within two days"),
                    MapCanvas.KeyRing(MapCanvas.Low, "enemy within two days, less than help"), MapCanvas.KeyRing(MapCanvas.None, "no enemy seen within two days")
                });
            if (layers.Reach) key.Add(MapCanvas.KeySquare(Color.FromArgb(230, 160, 150), "enemy can be here within a day (paler: two)"));
            key.AddRange(MapCanvas.GroundKey());
            c.Key(key);
            return new Drawn { Title = title, Png = c.Png(), Width = c.W, Height = c.H, Tokens = c.Tokens };
        }

        private static IEnumerable<string> DangerLine(Layers layers, Dictionary<MapParty, MapDanger> dz, MapParty o)
        {
            if (!layers.Danger || !dz.TryGetValue(o, out MapDanger d)) yield break;
            if (d.Level == "high") yield return "enemy within a day " + MapFacts.W(d.T24) + " / yours " + MapFacts.W(d.H24);
            else if (d.Level == "some") yield return "enemy within two days " + MapFacts.W(d.T48) + " / yours " + MapFacts.W(d.H24);
        }

        private static Color Tint(Layers layers, Dictionary<MapParty, MapDanger> dz, MapParty o) =>
            layers.Danger && dz.TryGetValue(o, out MapDanger d) && (d.Level == "high" || d.Level == "some") ? LevelColour(d.Level) : MapCanvas.Own;

        public static Color LevelColour(string level) => level == "high" ? MapCanvas.High : level == "some" ? MapCanvas.Some : level == "low" ? MapCanvas.Low : MapCanvas.None;

        private static void Holdings(MapCanvas c, MapFacts f, bool marksOnly = false)
        {
            MapView v = f.View;
            var places = v.Places.Where(p => c.InBox(p.X, p.Y)).ToList();
            var inside = v.Own.Where(o => o.Inside != null).GroupBy(o => o.Inside).ToDictionary(g => g.Key, g => g.ToList());
            Color Of(MapPlace p) => p.Own ? MapCanvas.Own : v.Enemies.FirstOrDefault(e => e.FactionName == p.Owner) is MapParty e ? c.EnemyColour(v, e.Faction)
                                    : v.Allies.Any(a => a.FactionName == p.Owner) ? MapCanvas.Ally : MapCanvas.Grey;
            foreach (MapPlace p in places) c.Holding(p, Of(p));
            foreach (MapPlace p in places)
            {
                var lines = new List<string> { p.Name };
                if (!marksOnly)
                {
                    if (p.Garrison >= 0) lines.Add("garrison " + MapFacts.W(p.Garrison));
                    if (inside.TryGetValue(p.Id, out var ins))
                    {
                        MapParty army = ins.FirstOrDefault(o => o.Army);
                        if (army != null) lines.Add("inside: " + army.Title + ", " + MapFacts.W(army.AllMen) + " men");
                        var rest = ins.Where(o => !o.Army).ToList();
                        if (rest.Count > 0) lines.Add("inside: " + rest.Count + " lord" + (rest.Count > 1 ? "s" : "") + ", " + MapFacts.W(rest.Sum(o => o.AllMen)) + " men");
                    }
                }
                Color col = Of(p);
                c.Label(p.X, p.Y, lines, Color.FromArgb((int)(col.R * 0.8), (int)(col.G * 0.8), (int)(col.B * 0.8)), 11);
            }
        }

        private static List<List<MapParty>> Cluster(List<MapParty> items, float radius)
        {
            var groups = new List<List<MapParty>>();
            foreach (MapParty p in items.OrderByDescending(p => p.AllMen))
            {
                var g = groups.FirstOrDefault(gr => WalkMap.Dist(gr[0].X, gr[0].Y, p.X, p.Y) <= radius);
                if (g != null) g.Add(p); else groups.Add(new List<MapParty> { p });
            }
            return groups;
        }

        // ---------- option 3: the decision ----------

        public static Drawn Decision(MapFacts f, MapDecision d)
        {
            MapView v = f.View;
            var shown = d.Enemies.Where(e => e.way != null).ToList();
            var xs = new List<float> { d.Target.X, d.Lord.X }.Concat(shown.Where(e => e.hours <= 100).Select(e => e.who.X)).ToList();
            var ys = new List<float> { d.Target.Y, d.Lord.Y }.Concat(shown.Where(e => e.hours <= 100).Select(e => e.who.Y)).ToList();
            float x0 = xs.Min() - 25, x1 = xs.Max() + 32, y0 = ys.Min() - 22, y1 = ys.Max() + 22;
            if (x1 - x0 < 160) { float m = (x0 + x1) / 2; x0 = m - 80; x1 = m + 80; }
            if (y1 - y0 < 140) { float m = (y0 + y1) / 2; y0 = m - 70; y1 = m + 70; }
            string verb = d.Verb == "besiege" ? "besieges" : d.Verb == "relieve" ? "relieves" : d.Verb == "gather" ? "gathers an army at" : d.Verb + " at";
            using var c = new MapCanvas(f.Map, x0, x1, y0, y1, 1316, "Before it goes out: " + d.Lord.Title + " " + verb + " " + d.Target.Name + "  ·  " + Day(v),
                                        "Who can be at " + d.Target.Name + " within 2, 4 and 8 days, by the walkable ground at each one's own pace. Numbers: the soonest hosts of 300 men or more.");
            c.Rulers(20);
            if (f.Ways != null) { c.Ways(f.Ways); c.Chokes(f.Ways, labels: false); }
            Holdings(c, f);
            Color Band(double h) => h <= 48 ? Color.FromArgb(200, 30, 30) : h <= 96 ? Color.FromArgb(230, 120, 0) : Color.FromArgb(150, 110, 110);
            if (d.Way != null && d.Way.Ok) c.Line(d.Way.Points, Color.FromArgb(230, 31, 79, 168), 5, arrow: true);
            int n = 0;
            var numbered = new List<(MapParty who, double hours, int n)>();
            foreach (var (e, h, way) in shown) { numbered.Add((e, h, ++n)); c.Line(way.Points, Color.FromArgb(190, Band(h)), 3, dash: 9, arrow: true); }
            c.Party(d.Lord, MapCanvas.Own, false, false);
            foreach (var (o, h) in d.Helps.Take(4)) c.Party(o, MapCanvas.Own, false, false);
            foreach (var (e, h, k) in numbered) c.Party(e, c.EnemyColour(v, e.Faction), true, e.Age > 0);
            c.Ring(d.Target.X, d.Target.Y, 30, Color.FromArgb(255, 200, 30, 30), 3);
            c.Ring(d.Target.X, d.Target.Y, 36, Color.FromArgb(120, 200, 30, 30), 3);
            c.Reserve(d.Target.X, d.Target.Y, 36);
            foreach (var (e, h, k) in numbered) c.Number(e.X, e.Y, k, Band(h));
            foreach (var (e, h, k) in numbered)
                c.Label(e.X, e.Y, new[] { k + "  " + e.Title + " " + MapFacts.W(e.AllMen), "there in about " + Math.Round(h) + " h" + (e.Age > 0 ? ", seen " + Math.Round(e.Age) + " h ago" : "") }, Band(h), 13);
            c.Label(d.Lord.X, d.Lord.Y, new[] { d.Lord.Title + " " + MapFacts.W(d.Lord.AllMen) + " men", double.IsNaN(d.Hours) ? "no way there" : "at " + d.Target.Name + " in about " + Math.Round(d.Hours) + " h" }, MapCanvas.Own, 14);
            foreach (var (o, h) in d.Helps.Take(4)) c.Label(o.X, o.Y, new[] { o.Title + " " + MapFacts.W(o.AllMen), "could be there in about " + Math.Round(h) + " h" }, MapCanvas.Own, 12, force: false);
            if (f.Ways != null) c.Chokes(f.Ways, labels: true);
            string Sum(double band) { var l = d.Within(band).ToList(); return l.Count + " hosts, " + MapFacts.W(l.Sum(x => x.who.AllMen)) + " men"; }
            var key = new List<MapCanvas.KeyItem>
            {
                MapCanvas.KeyLine(MapCanvas.Own, d.Lord.Title + "'s way" + (double.IsNaN(d.Hours) ? ": none" : ": about " + Math.Round(d.Hours) + " h"), 3),
                MapCanvas.KeyLine(Band(1), "enemy there within 2 days: " + Sum(48)),
                MapCanvas.KeyLine(Band(60), "within 4 days: " + Sum(96)),
                MapCanvas.KeyLine(Band(150), "within 8 days: " + Sum(MapDecision.Horizon)),
                MapCanvas.KeyTri(c.EnemyColour(v, v.EnemyRealms.FirstOrDefault()), "hollow: last seen, not in sight now", true)
            };
            key.AddRange(MapCanvas.GroundKey());
            c.Key(key, right: true);
            return new Drawn { Title = "Before it goes out: " + d.Lord.Title + " " + verb + " " + d.Target.Name, Png = c.Png(), Width = c.W, Height = c.H, Tokens = c.Tokens, Words = d.Words() };
        }
    }
}
