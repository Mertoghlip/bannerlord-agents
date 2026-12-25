using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    // The question for spots, the game's half (ontology area battle-spots, contract battle-spots): the battle room has found places in the map's files that are worth a look, and here
    // real sight lines through the loaded field say what can be seen from them. No game types in this file: what is needed of the game comes through ISpotScene, so that a test can
    // bring a field of its own. All places are x, y, z on the map, in metres.

    /// <summary>What must be seen, or whom to stay hidden from: a formation by its name, or some points.</summary>
    internal sealed class SpotAim
    {
        public string Name;
        public List<double[]> Points;
    }

    /// <summary>A place to be looked at: where the front's middle is, the way it faces, and where some of the men would stand. Of: a formation's own men, where they stand now.</summary>
    internal sealed class SpotTry
    {
        public double[] At, Face;
        public double? Width;
        /// <summary>How many of the men have room there, by the map's files. Only for my marks.</summary>
        public int? Room;
        public List<double[]> Stands = new List<double[]>();
        public string Of;
    }

    internal sealed class SpotQuestion
    {
        internal const int TriesMost = 60, AimsMost = 4, StandsMost = 12, PointsMost = 16;

        /// <summary>The formation that shall stand there; null when only a number of men was named. From: the formation from which a way is looked for; null for the same one.</summary>
        public string For, From;
        public List<SpotAim> See = new List<SpotAim>(), Hidden = new List<SpotAim>();
        public List<SpotTry> Try = new List<SpotTry>();
        /// <summary>At how many places a formation is looked at.</summary>
        public int Points = 8;
        /// <summary>The spots get names, and the ground in front of them is looked at too.</summary>
        public bool Keep;
        // only for my marks: how many men shall stand there, that one place was asked about and not an area, and which question of my own keys it belongs to
        public int? Men;
        public bool One;
        public string Find;

        /// <summary>Never throws: what is missing or makes no sense is left out.</summary>
        internal static SpotQuestion Read(JObject o)
        {
            var q = new SpotQuestion();
            if (o == null) return q;
            q.For = Text(o["for"]);
            q.From = Text(o["from"]);
            q.See = Aims(o["see"]);
            q.Hidden = Aims(o["hidden"]);
            foreach (JObject t in Rows(o["try"]).Take(TriesMost))
            {
                var s = new SpotTry { At = Place(t["at"]), Of = Text(t["of"]), Stands = Places(t["stands"]).Take(StandsMost).ToList() };
                if (t["face"] is JArray f && f.Count == 2 && Number(f[0]) is double x && Number(f[1]) is double y && x * x + y * y > 1e-6) { double l = Math.Sqrt(x * x + y * y); s.Face = new[] { x / l, y / l }; }
                if (Number(t["width"]) is double w && w > 0) s.Width = w;
                if (Number(t["room"]) is double room && room >= 0 && room < 1e6) s.Room = (int)room;
                if (s.Of != null || s.At != null) q.Try.Add(s);
            }
            if (Number(o["points"]) is double p) q.Points = (int)Math.Max(1, Math.Min(PointsMost, p));
            q.Keep = Yes(o["keep"]);
            q.One = Yes(o["one"]);
            q.Find = Text(o["find"]);
            if (Number(o["men"]) is double men && men >= 1 && men < 1e6) q.Men = (int)men;
            return q;
        }

        private static bool Yes(JToken t) => t?.Type == JTokenType.Boolean && (bool)t;

        private static List<SpotAim> Aims(JToken t)
        {
            var l = new List<SpotAim>();
            foreach (JObject a in Rows(t).Take(AimsMost))
            {
                var aim = new SpotAim { Name = Text(a["name"]) };
                if (aim.Name == null) aim.Points = Places(a["points"]).Take(PointsMost).ToList();
                if (aim.Name != null || aim.Points.Count > 0) l.Add(aim);
            }
            return l;
        }

        private static IEnumerable<JObject> Rows(JToken t) => (t as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>();
        private static IEnumerable<double[]> Places(JToken t) => ((t as JArray) ?? new JArray()).Select(Place).Where(p => p != null);
        private static string Text(JToken t) => t?.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)t) ? ((string)t).Trim() : null;
        private static double? Number(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) && !double.IsNaN((double)t) && !double.IsInfinity((double)t) ? (double)t : (double?)null;
        /// <summary>No map is that large: what lies beyond is no place, and never reaches the engine.</summary>
        private const double Farthest = 100000;
        private static double[] Place(JToken t) => t is JArray a && a.Count == 3 && Number(a[0]) is double x && Number(a[1]) is double y && Number(a[2]) is double z && Math.Abs(x) <= Farthest && Math.Abs(y) <= Farthest && Math.Abs(z) <= Farthest ? new[] { x, y, z } : null;
    }

    /// <summary>One man as a sight line needs him.</summary>
    internal struct SpotMan { public double[] Feet, Eyes, Breast; }

    /// <summary>What the look needs of the game.</summary>
    internal interface ISpotScene
    {
        /// <summary>The ground at this place with its true height; null when nobody can stand there.</summary>
        double[] Ground(double[] p);
        /// <summary>There is a way there for this formation.</summary>
        bool Reach(string formation, double[] to);
        /// <summary>How long that way is (m); below 0 when it can't be told.</summary>
        double Way(string formation, double[] to);
        /// <summary>Up to so many of its men, spread over the formation; null when there is no such formation, or when the agent may not know yet where it stands.</summary>
        List<SpotMan> Men(string formation, int most);
        /// <summary>How far its men can shoot (m); 0 when none of them has anything to shoot.</summary>
        double Range(string formation);
        /// <summary>Nothing of the field stands between the two points.</summary>
        bool Free(double[] from, double[] to);
        /// <summary>The ground's height there, the water's depth, and 1 when men can stand on it, else 0.</summary>
        double[] Look(double x, double y);
    }

    /// <summary>What was seen of one target from one spot, or of one spot by those it hides from.</summary>
    internal sealed class SpotSeen
    {
        /// <summary>The sight lines looked at; those that meet nothing; and of these the ones within the shooters' range, -1 when they have nothing to shoot.</summary>
        public int Lines, Free, InRange;
        /// <summary>The shortest and the longest line, and how much higher the spot lies than the others' middle (m).</summary>
        public double Near, Far, Above;
    }

    internal sealed class SpotRow
    {
        public string Name;
        /// <summary>Why nobody can stand there or get there; then the rest is missing.</summary>
        public string No;
        public double[] At;
        public double? Way;
        /// <summary>In a siege: whether it lies inside the castle, its walls too.</summary>
        public bool? Inside;
        public List<SpotSeen> See, Hidden;
        /// <summary>Along the way it faces: metres from the front, the ground's height against the spot's, the water's depth, 1 or 0 for whether men can stand there.</summary>
        public List<double[]> Front;
        /// <summary>For an order that sends men there. Not written.</summary>
        [Newtonsoft.Json.JsonIgnore] public double[] Face;
        [Newtonsoft.Json.JsonIgnore] public double? Width;
    }

    /// <summary>One question being answered, a little in each frame.</summary>
    internal sealed class SpotCheck
    {
        /// <summary>A breast stands at this share of the eyes' height; and how high above a bare point is looked at, or looked from (m).</summary>
        internal const double Breast = 0.75, PointBreast = 1.2, PointEyes = 1.7;
        internal const double FrontStep = 2.5, FrontMost = 50;

        private readonly SpotQuestion _q;
        private readonly ISpotScene _scene;
        private readonly double _eye;
        private readonly Func<string> _name;
        private readonly IEnumerator<bool> _work;
        private bool _done;

        internal readonly List<SpotRow> Rows = new List<SpotRow>();
        /// <summary>How far the formations named can shoot (m), by name.</summary>
        internal readonly Dictionary<string, double> Reach = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        internal int Lines;
        /// <summary>Why nothing could be looked at at all; null when it could.</summary>
        internal string Why;

        /// <summary>eye: how high the eyes of a man stand who would go there. name: the next spot's name.</summary>
        internal SpotCheck(SpotQuestion q, ISpotScene scene, double eye, Func<string> name)
        {
            _q = q; _scene = scene; _eye = eye > 0.3 ? eye : PointEyes; _name = name;
            _work = Work().GetEnumerator();
        }

        /// <summary>Goes on until it is done (true) or time says that this frame's share is used up; at least one step a call.</summary>
        internal bool Step(Func<bool> time)
        {
            while (!_done)
            {
                if (!_work.MoveNext()) _done = true;
                else if (!time()) return false;
            }
            return true;
        }

        private sealed class Target { internal List<SpotMan> Men; internal double Range, Height; }

        private IEnumerable<bool> Work()
        {
            double range = 0;
            if (_q.For != null) { range = _scene.Range(_q.For); Reach[_q.For] = range; yield return true; }
            var see = new List<Target>();
            var hidden = new List<Target>();
            foreach (KeyValuePair<List<SpotAim>, List<Target>> side in new[] { new KeyValuePair<List<SpotAim>, List<Target>>(_q.See, see), new KeyValuePair<List<SpotAim>, List<Target>>(_q.Hidden, hidden) })
                foreach (SpotAim a in side.Key)
                {
                    var t = new Target { Men = a.Name != null ? _scene.Men(a.Name, _q.Points) : a.Points.Select(Man).ToList() };
                    if (t.Men == null || t.Men.Count == 0) { Why = "there is no formation called \"" + a.Name + "\" with men in it, or where it stands isn't known yet"; yield break; }
                    t.Height = t.Men.Average(m => m.Feet[2]);
                    if (a.Name != null && ReferenceEquals(side.Value, hidden)) { t.Range = _scene.Range(a.Name); Reach[a.Name] = t.Range; }
                    side.Value.Add(t);
                    yield return true;
                }
            foreach (SpotTry s in _q.Try)
            {
                var row = new SpotRow { At = s.At, Face = s.Face, Width = s.Width };
                Rows.Add(row);
                List<SpotMan> stands;
                if (s.Of != null)
                {
                    stands = _scene.Men(s.Of, Math.Max(6, s.Stands.Count));
                    if (stands == null || stands.Count == 0) { row.No = "there is no formation called \"" + s.Of + "\" with men in it"; continue; }
                    if (row.At == null) row.At = new[] { stands.Average(m => m.Feet[0]), stands.Average(m => m.Feet[1]), stands.Average(m => m.Feet[2]) };
                    row.Name = s.Of;
                }
                else
                {
                    double[] at = _scene.Ground(s.At);
                    yield return true;
                    if (at == null) { row.No = "nobody can stand there"; continue; }
                    row.At = at;
                    string from = _q.For ?? _q.From;
                    if (from != null)
                    {
                        bool there = _scene.Reach(from, at);
                        yield return true;
                        if (!there) { row.No = "there is no way there for " + from; continue; }
                        if (_q.Keep) { double way = _scene.Way(from, at); if (way >= 0) row.Way = way; yield return true; }
                    }
                    stands = new List<SpotMan>();
                    foreach (double[] p in s.Stands.Count > 0 ? s.Stands : new List<double[]> { at })
                    {
                        double[] g = _scene.Ground(p);
                        if (g != null) stands.Add(new SpotMan { Feet = g, Eyes = Up(g, _eye), Breast = Up(g, _eye * Breast) });
                        yield return true;
                    }
                    if (stands.Count == 0) { row.No = "there is no room for men there"; continue; }
                }
                row.See = new List<SpotSeen>();
                row.Hidden = new List<SpotSeen>();
                foreach (Target t in see)
                {
                    SpotSeen seen = Begin(row, t);
                    row.See.Add(seen);
                    foreach (SpotMan a in stands) foreach (SpotMan b in t.Men) { Line(seen, a.Eyes, b.Breast, range); yield return true; }
                    End(seen, range);
                }
                foreach (Target t in hidden)
                {
                    SpotSeen seen = Begin(row, t);
                    row.Hidden.Add(seen);
                    foreach (SpotMan b in t.Men) foreach (SpotMan a in stands) { Line(seen, b.Eyes, a.Breast, t.Range); yield return true; }
                    End(seen, t.Range);
                }
                if (!_q.Keep) continue;
                if (s.Face != null)
                {
                    row.Front = new List<double[]>();
                    for (double d = FrontStep; d <= FrontMost; d += FrontStep)
                    {
                        double[] l = _scene.Look(row.At[0] + s.Face[0] * d, row.At[1] + s.Face[1] * d);
                        if (l != null) row.Front.Add(new[] { d, Math.Round(l[0] - row.At[2], 1), Math.Round(l[1], 1), l[2] });
                        yield return true;
                    }
                }
                if (s.Of == null) row.Name = _name();
            }
        }

        private static SpotMan Man(double[] p) => new SpotMan { Feet = p, Eyes = Up(p, PointEyes), Breast = Up(p, PointBreast) };
        private static double[] Up(double[] p, double by) => new[] { p[0], p[1], p[2] + by };
        private static SpotSeen Begin(SpotRow row, Target t) => new SpotSeen { Near = double.MaxValue, Above = Math.Round(row.At[2] - t.Height, 1) };

        private void Line(SpotSeen s, double[] from, double[] to, double range)
        {
            double x = to[0] - from[0], y = to[1] - from[1], z = to[2] - from[2], d = Math.Sqrt(x * x + y * y + z * z);
            Lines++;
            s.Lines++;
            s.Near = Math.Min(s.Near, d);
            s.Far = Math.Max(s.Far, d);
            if (!_scene.Free(from, to)) return;
            s.Free++;
            if (d <= range) s.InRange++;
        }

        private static void End(SpotSeen s, double range)
        {
            s.Near = s.Lines == 0 ? 0 : Math.Round(s.Near, 1);
            s.Far = Math.Round(s.Far, 1);
            if (!(range > 0)) s.InRange = -1;
        }
    }
}
