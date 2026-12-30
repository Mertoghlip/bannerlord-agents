using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// When the agent is woken in a fight (ontology area battle-talk): what happens is gathered, and goes out as one wake when the last answer is in and the least gap is over.
    /// Times are the battle's own. No game types.
    /// </summary>
    internal sealed class BattleDesk
    {
        private readonly double _gap, _quiet, _silence, _share, _army;
        private readonly int _least;
        private readonly List<string> _why = new List<string>();
        /// <summary>Each formation as it stood at the last wake, and the moment of the last look, which becomes that when a wake goes out.</summary>
        private Dictionary<string, Then> _then;
        private Dictionary<string, Then> _last;
        /// <summary>What formations that are gone since the last wake had lost and had in all.</summary>
        private readonly Dictionary<string, Then> _goneSince = new Dictionary<string, Then>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Known: none of its numbers was missing. Without them nothing is said of its losses until the next wake.</summary>
        private sealed class Then { public bool Known = true, Retreats; public int Men, Had, Fell, Fled; }
        private readonly HashSet<string> _known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _emptied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _begun, _met, _general;
        private double _sent = double.NegativeInfinity, _quietFrom = double.NaN;

        internal BattleDesk(double leastGap, double quietMost, double silence, double lostShare, double armyShare = 0.15, int leastLost = 10)
        {
            _gap = leastGap; _quiet = quietMost; _silence = silence; _share = lostShare; _army = armyShare; _least = leastLost;
        }

        internal bool Waiting { get; private set; }
        /// <summary>A wake could go out now.</summary>
        internal bool Free(double t) => !Waiting && t - _sent >= _gap;

        /// <summary>Formations the agent emptied itself (all their men moved out): their end is no news.</summary>
        internal void Emptied(string name) { name = name?.Trim() ?? ""; _known.Remove(name); _emptied.Add(name); }

        internal List<string> Look(BattleMoment now, IEnumerable<string> things)
        {
            if (!_begun)
            {
                _begun = true;
                _why.Add("the fight begins");
                _general = now.General != null;
                _quietFrom = now.T;
            }
            if (things != null) foreach (string t in things) if (!string.IsNullOrWhiteSpace(t)) Add(t);
            foreach (string name in _known.Where(n => BattleMoment.Gone(now.OwnBy(n))).ToList())
            {
                _known.Remove(name);
                Add(name + " is gone");
            }
            foreach (BattleFormation f in now.Own)
            {
                if (f.Men == 0) continue;
                if (!_emptied.Contains(f.Name)) _known.Add(f.Name);
            }
            List<string> heavy = Heavy(now);
            if (!_met)
            {
                BattleFormation first = now.Own.FirstOrDefault(f => f.Contact != null && f.Contact.Count > 0);
                if (first != null) { _met = true; Add("the armies meet: " + first.Name + " and " + string.Join(", ", first.Contact)); }
            }
            if (_general && now.General == null) { _general = false; Add("your general has fallen or left the field; you carry on"); }
            if (Waiting) return null;
            if (_why.Count == 0 && heavy.Count == 0)
            {
                double from = double.IsNegativeInfinity(_sent) ? _quietFrom : _sent;
                if (now.T - from < _quiet) return null;
                Add("nothing woke you for " + BattleText.N(now.T - from) + " seconds");
            }
            if (now.T - _sent < _gap) return null;
            var out_ = new List<string>(_why);
            out_.AddRange(heavy.Where(h => !out_.Contains(h)));
            return out_;
        }

        /// <summary>
        /// Heavy losses since the last wake (battle-talk.heavy-losses), of single formations and of the whole army: worked out anew at each look, so that they are told with the numbers of
        /// the moment in which the wake goes out, and can come again.
        /// </summary>
        private List<string> Heavy(BattleMoment now)
        {
            var l = new List<string>();
            var is_ = new Dictionary<string, Then>(StringComparer.OrdinalIgnoreCase);
            foreach (BattleFormation f in now.Own)
            {
                if (f.Name == null) continue;
                if (f.Men < 0 || (f.Had ?? -1) < 0 || (f.Fallen ?? -1) < 0 || (f.Fled ?? -1) < 0) { is_[f.Name] = new Then { Known = false }; continue; }
                // of men who were told to run off the field only those who fall are a loss
                is_[f.Name] = new Then { Men = f.Men, Had = f.Had.Value, Fell = f.Fallen.Value, Fled = f.Fled.Value, Retreats = f.Retreats == true };
            }
            if (_then == null) _then = is_;
            // a formation that is gone counts for the army with what it had when it was last seen
            if (_last != null) foreach (KeyValuePair<string, Then> g in _last) if (!is_.ContainsKey(g.Key)) _goneSince[g.Key] = g.Value;
            foreach (string back in is_.Keys) _goneSince.Remove(back);
            int lostAll = 0, menAll = 0;
            bool all = true;
            foreach (KeyValuePair<string, Then> x in is_.Concat(_goneSince))
            {
                _then.TryGetValue(x.Key, out Then was);
                if (!x.Value.Known || was != null && !was.Known) { all = false; continue; }
                // also when the retreat has been called off since: they ran on an order
                int fell = Math.Max(0, x.Value.Fell - (was?.Fell ?? 0)), lost = x.Value.Retreats || was?.Retreats == true ? fell : fell + Math.Max(0, x.Value.Fled - (was?.Fled ?? 0)), men = (was?.Men ?? 0) + Math.Max(0, x.Value.Had - (was?.Had ?? 0));
                lostAll += lost;
                menAll += men;
                if (is_.ContainsKey(x.Key) && x.Value.Men > 0 && lost >= _least && lost >= _share * men) l.Add(x.Key + " has lost " + lost + " of its " + men + " men since the last wake");
            }
            if (all && lostAll >= _least && menAll > 0 && lostAll >= _army * menAll) l.Add("your army has lost " + lostAll + " of its " + menAll + " men since the last wake");
            _last = is_;
            return l;
        }

        private void Add(string why) { if (!_why.Contains(why)) _why.Add(why); }

        /// <summary>A wake with the gathered reasons went out.</summary>
        internal void Sent(double t) { _sent = _heard = t; Waiting = true; _why.Clear(); _then = _last; _goneSince.Clear(); }
        /// <summary>The agent asks something while it writes its answer: it is there and at work.</summary>
        internal void Asked(double t) { if (Waiting) _heard = Math.Max(_heard, t); }
        private double _heard;
        /// <summary>However much it asks, an answer that takes longer than this comes no more (seconds; the battle room ends it then).</summary>
        internal const double LongestAnswer = 120;
        internal void Answered(double t) => Waiting = false;
        internal bool Silent(double t) => Waiting && (t - _heard > _silence || t - _sent > Math.Max(_silence, LongestAnswer));

        /// <summary>What changed on the field between two moments, a line each; nothing for what is as it was.</summary>
        /// <remarks>refilled: the fallen are replaced one by one, so of theirs too it is told how many were lost and how many joined.</remarks>
        internal static List<string> Changes(BattleMoment before, BattleMoment now, bool refilled = false)
        {
            var c = new List<string>();
            if (before == null || now == null) return c;
            foreach (BattleFormation b in before.Own.Where(f => f.Men != 0))
            {
                BattleFormation f = now.OwnBy(b.Name);
                if (BattleMoment.Gone(f)) { c.Add(b.Name + " is gone (it had " + b.Men + " men)"); continue; }
                int fallen = Up(b.Fallen, f.Fallen), fled = Up(b.Fled, f.Fled), joined = Up(b.Had, f.Had);
                string by = b.Felled == null || f.Felled == null ? "" : f.Felled.Since(b.Felled);
                if (fallen + fled > 0) c.Add(b.Name + ": " + (fallen + fled) + " men lost (" + fallen + " fell, " + fled + " fled), " + f.Men + " left" + (by.Length > 0 ? "; brought down by " + by : ""));
                if (b.Captain != null && f.Captain == null) c.Add(b.Name + " has lost its captain, " + b.Captain);
                if (joined > 0) c.Add(b.Name + ": " + joined + " men joined (" + f.Men + " now)");
                Moved(b, f, c);
                if (f.Arrived == true && b.Arrived != true && f.There.HasValue) c.Add(b.Name + " has arrived: " + BattleBlocks.Said(f.There.Value, f.Men, f.Room));
                if (f.NoMore == true && b.NoMore != true && f.There.HasValue) c.Add(b.Name + ": only " + f.There + " of its " + f.Men + " men got to its place, nobody more comes" + (f.Room < f.Men ? "; there is ground for " + f.Room : ""));
                List<string> was = b.Contact ?? new List<string>(), is_ = f.Contact ?? new List<string>();
                foreach (string x in is_.Where(x => !was.Contains(x))) c.Add(b.Name + " and " + x + " have met");
                foreach (string x in was.Where(x => !is_.Contains(x))) c.Add(b.Name + " and " + x + " are apart again");
            }
            foreach (BattleFormation f in now.Own.Where(f => f.Men != 0 && BattleMoment.Gone(before.OwnBy(f.Name)))) c.Add("new: " + f.Name + ", " + f.Men + " men, at " + BattleText.At(f.At));
            foreach (BattleFormation b in before.Theirs.Where(f => f.Men != 0))
            {
                BattleFormation f = now.TheirsBy(b.Name);
                if (BattleMoment.Gone(f)) { c.Add(b.Name + " is gone (it had " + b.Men + " men)"); continue; }
                if (f.Men < 0 || b.Men < 0) { }
                else if (refilled && Up(b.Losses, f.Losses) is int gone && gone > 0)
                {
                    int came = Math.Max(0, f.Men - b.Men + gone);
                    c.Add(b.Name + ": " + gone + " men lost" + (came > 0 ? ", " + came + " joined" : "") + " (" + f.Men + " now)");
                }
                else if (f.Men < b.Men) c.Add(b.Name + ": " + (b.Men - f.Men) + " men fewer (" + f.Men + " left)");
                else if (f.Men > b.Men) c.Add(b.Name + ": " + (f.Men - b.Men) + " men more (" + f.Men + " now)");
                Moved(b, f, c);
            }
            foreach (BattleFormation f in now.Theirs.Where(f => f.Men != 0 && BattleMoment.Gone(before.TheirsBy(f.Name)))) c.Add("new: " + f.Name + ", " + f.Men + " men" + (f.At != null ? ", at " + BattleText.At(f.At) : ""));
            if (before.General != null && now.General == null) c.Add("your general is no longer on the field");
            if (before.NewMenAt == null && now.NewMenAt != null) c.Add("your new men arrive at " + BattleText.At(now.NewMenAt));
            if (before.ToCome != now.ToCome && now.ToCome >= 0 && before.ToCome >= 0) c.Add("men of yours still to come: " + now.ToCome);
            return c;
        }

        /// <summary>How much a count rose; 0 when one of the two isn't known.</summary>
        private static int Up(int? was, int? now) => (was ?? -1) < 0 || (now ?? -1) < 0 ? 0 : Math.Max(0, now.Value - was.Value);

        private static void Moved(BattleFormation b, BattleFormation f, List<string> c)
        {
            if (b.At != null && f.At != null && Distance(b.At, f.At) > 25) c.Add(b.Name + " moved from " + BattleText.At(b.At) + " to " + BattleText.At(f.At));
            if (b.Shape != null && f.Shape != null && b.Shape != f.Shape) c.Add(b.Name + " stands in " + (f.Shape == "loose" || f.Shape == "scattered" ? f.Shape + " order" : "a " + f.Shape) + " now");
        }

        internal static double Distance(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

        /// <summary>The ground between two standing rectangles, edge to edge (m); 0 when they overlap. at: the middle; facing: the way the front looks.</summary>
        internal static double Between(double[] at1, double[] face1, double width1, double depth1, double[] at2, double[] face2, double width2, double depth2)
        {
            double[][] p = Corners(at1, face1, width1, depth1), q = Corners(at2, face2, width2, depth2);
            if (Inside(p, q[0]) || Inside(q, p[0])) return 0;
            double best = double.MaxValue;
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    if (Cross(p[i], p[(i + 1) % 4], q[j], q[(j + 1) % 4])) return 0;
                    best = Math.Min(best, Math.Min(ToEdge(p[i], q[j], q[(j + 1) % 4]), ToEdge(q[j], p[i], p[(i + 1) % 4])));
                }
            return best;
        }

        internal static double[][] Corners(double[] at, double[] face, double width, double depth)
        {
            double fx = face[0], fy = face[1], l = Math.Sqrt(fx * fx + fy * fy);
            if (l < 1e-6) { fx = 1; fy = 0; } else { fx /= l; fy /= l; }
            double sx = -fy * width / 2, sy = fx * width / 2, dx = fx * depth / 2, dy = fy * depth / 2;
            return new[]
            {
                new[] { at[0] + dx + sx, at[1] + dy + sy }, new[] { at[0] + dx - sx, at[1] + dy - sy }, new[] { at[0] - dx - sx, at[1] - dy - sy }, new[] { at[0] - dx + sx, at[1] - dy + sy }
            };
        }

        private static bool Inside(double[][] c, double[] p)
        {
            bool pos = false, neg = false;
            for (int i = 0; i < 4; i++) { double k = Turn(c[i], c[(i + 1) % 4], p); if (k > 0) pos = true; if (k < 0) neg = true; }
            return pos != neg;   // neither: a block without width or depth, in which nothing lies
        }

        private static double Turn(double[] a, double[] b, double[] p) => (b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0]);
        private static bool Cross(double[] a, double[] b, double[] c, double[] d) => Turn(a, b, c) * Turn(a, b, d) < 0 && Turn(c, d, a) * Turn(c, d, b) < 0;
        private static double ToEdge(double[] p, double[] a, double[] b)
        {
            double vx = b[0] - a[0], vy = b[1] - a[1], l = vx * vx + vy * vy, t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((p[0] - a[0]) * vx + (p[1] - a[1]) * vy) / l));
            return Distance(p, new[] { a[0] + t * vx, a[1] + t * vy });
        }
    }

    /// <summary>The names of formations: kept until the formation is gone, and never given twice in a battle.</summary>
    internal sealed class BattleNames
    {
        private readonly Dictionary<int, string> _own = new Dictionary<int, string>();
        private readonly Dictionary<long, string> _theirs = new Dictionary<long, string>();
        private readonly HashSet<string> _used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "general" };

        internal string Own(int slot, string kind)
        {
            if (!_own.TryGetValue(slot, out string n)) _own[slot] = n = Fresh(kind);
            return n;
        }

        internal string Theirs(int team, int slot, string kind)
        {
            long k = Key(team, slot);
            if (!_theirs.TryGetValue(k, out string n)) _theirs[k] = n = Fresh("their " + kind);
            return n;
        }

        /// <summary>The name the formation in this slot has; null when it has none. Gives no new one.</summary>
        internal string Has(int slot) => _own.TryGetValue(slot, out string n) ? n : null;
        internal void Gone(int slot) => _own.Remove(slot);
        internal void GoneTheirs(int team, int slot) => _theirs.Remove(Key(team, slot));

        /// <summary>The agent's own name for the formation in this slot. False when the name was used before in this battle, or is no name.</summary>
        internal bool Call(int slot, string name)
        {
            name = name?.Trim();
            if (_own.TryGetValue(slot, out string has) && BattleText.Same(has, name)) return true;
            if (string.IsNullOrEmpty(name) || name.Length > 40 || name.StartsWith("their ", StringComparison.OrdinalIgnoreCase) || !_used.Add(name)) return false;
            _own[slot] = name;
            return true;
        }

        internal int? Slot(string name)
        {
            foreach (KeyValuePair<int, string> k in _own) if (BattleText.Same(k.Value, name)) return k.Key;
            return null;
        }

        private static long Key(int team, int slot) => ((long)team << 8) | (uint)slot;

        private string Fresh(string kind)
        {
            if (_used.Add(kind)) return kind;
            for (int i = 2; ; i++) if (_used.Add(kind + " " + i)) return kind + " " + i;
        }
    }
}
