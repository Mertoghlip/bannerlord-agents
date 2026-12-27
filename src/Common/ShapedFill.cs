using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Fills shooting stations one by one: always the one that adds most view, less what the man there takes from those who stand already. An archer shoots only when
    /// nothing stands between him and the enemy he aims at, his own men included; so length of wall counts and depth hardly does.
    /// </summary>
    internal sealed class ShapedFill
    {
        /// <summary>Beyond this one man hardly hides anything from another (metres).</summary>
        private const double Close = 3;
        /// <summary>A man who adds less than this share of the field brings nothing there.</summary>
        internal const double Least = 0.015;
        /// <summary>Of several places at one slit the one right behind it is meant: each metre farther back counts against a place as much as this share of the field. Else he could stand in the next slit's way.</summary>
        private const double AtSlit = 0.1;

        internal sealed class Man
        {
            internal ShapedCastle.Station At;
            internal double X, Y, Z, View;
            internal bool Other;                       // of another formation
            internal ShapedCastle.Sight Now;
        }

        private readonly double _apart;
        private readonly Dictionary<long, List<Man>> _near = new Dictionary<long, List<Man>>();
        private readonly List<Man> _beside = new List<Man>();
        private readonly List<Man> _all = new List<Man>();
        internal readonly List<Man> Chosen = new List<Man>();
        /// <summary>
        /// The gates the order was given at; null: at none. Whoever sees the ground of one of them past his own men comes before every other place (battle-shaped.gate-first). The ground of any other gate counts
        /// nothing: men would be sent there past the wall between.
        /// </summary>
        internal ICollection<double[]> Gates;
        /// <summary>Whether a man can still stand at a place: the wall under it can have been shot down since the castle was looked through. Asked once, right before it is given. Null: it isn't asked.</summary>
        internal Func<ShapedCastle.Station, bool> Firm;

        /// <summary>1 and how much he sees of the ground at a gate that is meant; 0: nothing of it. past: only what those who stand beside him already leave him.</summary>
        private double AtGate(ShapedCastle.Station s, bool past)
        {
            double most = 0;
            if (Gates == null || s.Ahead == null) return 0;
            foreach (ShapedCastle.GateGround g in s.Ahead)
            {
                if (!Gates.Contains(g.Gate)) continue;
                int left = 0;
                foreach (double[] p in g.Seen) if (!past || !Hidden(s, p)) left++;
                if (left > 0) most = Math.Max(most, 1 + g.Share * left / g.Seen.Length);
            }
            return most;
        }

        /// <summary>One of those beside him stands before this point of the ground.</summary>
        private bool Hidden(ShapedCastle.Station s, double[] p)
        {
            double dx = p[0] - s.X, dy = p[1] - s.Y, far = Math.Sqrt(dx * dx + dy * dy), eye = s.Z + ShapedCastle.Eye;
            foreach (Man m in _beside)
            {
                double rx = m.X - s.X, ry = m.Y - s.Y, along = far < 0.1 ? 0 : (rx * dx + ry * dy) / far;
                if (along < 0.35 || along > far || Math.Abs(rx * dy - ry * dx) / far > 0.45) continue;
                double line = eye + (p[2] + ShapedCastle.Breast - eye) * along / far;
                if (line > m.Z && line < m.Z + ShapedCastle.Tall) return true;
            }
            return false;
        }
        /// <summary>Another formation holds places somewhere.</summary>
        internal readonly bool Others;

        internal ShapedFill(double apart, IList<ShapedPlace> taken, ShapedCastle castle = null)
        {
            _apart = apart;
            if (taken == null) return;
            foreach (ShapedPlace p in taken)
            {
                // who stands at a station sees something, and that a new man beside him may take from him
                ShapedCastle.Station at = castle != null && p.Station >= 0 && p.Station < castle.Stations.Count ? castle.Stations[p.Station] : null;
                Put(new Man { At = at, X = p.X, Y = p.Y, Z = p.Z, Other = true, View = p.View, Now = at == null ? new ShapedCastle.Sight() : at.Sees });
            }
            Others = _all.Count > 0;
            foreach (Man m in _all)
            {
                if (m.At == null) continue;
                Gather(m.X, m.Y, m.Z);
                foreach (Man o in _beside) if (o != m) m.Now = m.Now.Without(ShapedCastle.Hides(m.At, o.X, o.Y, o.Z));
            }
        }

        private static long Key(double x, double y) { return ((long)Math.Floor(x / Close) << 32) ^ (uint)(int)Math.Floor(y / Close); }

        private void Put(Man m)
        {
            long key = Key(m.X, m.Y);
            if (!_near.TryGetValue(key, out List<Man> l)) _near[key] = l = new List<Man>();
            l.Add(m);
            _all.Add(m);
        }

        /// <summary>So many men stand here, those of other formations with them.</summary>
        internal int Count { get { return _all.Count; } }

        /// <summary>Whoever came after so many goes again: a row was only tried.</summary>
        internal void Back(int count)
        {
            for (int i = _all.Count - 1; i >= count; i--)
            {
                List<Man> l = _near[Key(_all[i].X, _all[i].Y)];
                l.RemoveAt(l.Count - 1);               // the last to come is the last in his square
                _all.RemoveAt(i);
            }
        }

        /// <summary>Gathers those who stand within 3 m; false when one stands too close.</summary>
        private bool Beside(double x, double y, double z)
        {
            Gather(x, y, z);
            foreach (Man m in _beside) if ((m.X - x) * (m.X - x) + (m.Y - y) * (m.Y - y) < _apart * _apart && Math.Abs(m.Z - z) < 1.8) return false;
            return true;
        }

        private void Gather(double x, double y, double z)
        {
            _beside.Clear();
            for (int u = -1; u <= 1; u++)
                for (int v = -1; v <= 1; v++)
                {
                    if (!_near.TryGetValue(Key(x + u * Close, y + v * Close), out List<Man> l)) continue;
                    foreach (Man m in l) if (Math.Abs(m.Z - z) <= 3 && (m.X - x) * (m.X - x) + (m.Y - y) * (m.Y - y) <= Close * Close) _beside.Add(m);
                }
        }

        /// <summary>So far he stands from the slit he looks through (metres); 0 where there is none.</summary>
        private static double Off(ShapedCastle.Station s) { return !s.Slit || s.Slot == null ? 0 : Math.Sqrt((s.X - s.Slot[0]) * (s.X - s.Slot[0]) + (s.Y - s.Slot[1]) * (s.Y - s.Slot[1])); }

        /// <summary>One man to a slit: two of them look through the same one when it is at one place for both. Where that isn't known: so near to each other, and looking the same way.</summary>
        private static bool Same(Man m, ShapedCastle.Station s)
        {
            if (Math.Abs(m.Z - s.Z) >= 1.8) return false;
            double[] a = m.At.Slot, b = s.Slot;
            if (a != null && b != null) return (a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) < 0.6 * 0.6;
            return m.At.Fx * s.Fx + m.At.Fy * s.Fy > 0.7 && (m.X - s.X) * (m.X - s.X) + (m.Y - s.Y) * (m.Y - s.Y) < 4;
        }

        /// <summary>Nobody stands closer than allowed.</summary>
        internal bool Room(double x, double y, double z) { return !Stands(x, y, z, _apart, false); }

        /// <summary>Another formation's man stands closer than allowed, or closer than this many metres.</summary>
        internal bool Other(double x, double y, double z, double within = 0) { return Others && Stands(x, y, z, Math.Max(_apart, within), true); }

        private bool Stands(double x, double y, double z, double within, bool other)
        {
            for (double u = Math.Floor((x - within) / Close); u <= Math.Floor((x + within) / Close); u++)
                for (double v = Math.Floor((y - within) / Close); v <= Math.Floor((y + within) / Close); v++)
                {
                    if (!_near.TryGetValue(((long)u << 32) ^ (uint)(int)v, out List<Man> l)) continue;
                    foreach (Man m in l)
                        if ((m.Other || !other) && (m.X - x) * (m.X - x) + (m.Y - y) * (m.Y - y) < within * within && Math.Abs(m.Z - z) < 1.8) return true;
                }
            return false;
        }

        /// <summary>A man who only stands there.</summary>
        internal void Stand(double x, double y, double z) { Put(new Man { X = x, Y = y, Z = z }); }

        /// <summary>
        /// Takes up to so many of the stations offered. worth: what a station gets on top of its view, or less. piece, most: no more than most in each numbered piece
        /// of a line, so that few men still hold all of it; null: no such bound.
        /// </summary>
        internal int Take(IList<ShapedCastle.Station> offered, int men, Func<ShapedCastle.Station, double> worth, Func<ShapedCastle.Station, int> piece, int most)
        {
            var heap = new ShapedHeap();
            var extra = new double[offered.Count];
            var held = piece == null ? null : new Dictionary<int, int>();
            for (int i = 0; i < offered.Count; i++)
            {
                extra[i] = (worth == null ? 0 : worth(offered[i])) - AtSlit * Off(offered[i]);
                heap.Push(i, offered[i].Sees.Count / (double)offered[i].Field + extra[i] + AtGate(offered[i], false));
            }
            int taken = 0;
            while (taken < men && heap.Pop(out int i, out double _))
            {
                ShapedCastle.Station s = offered[i];
                int part = 0;
                if (held != null) { part = piece(s); held.TryGetValue(part, out int n); if (n >= most) continue; }
                if (!Beside(s.X, s.Y, s.Z) || s.Slit && _beside.Exists(m => m.At != null && m.At.Slit && Same(m, s))) continue;
                ShapedCastle.Sight sees = s.Sees;
                double lost = 0;
                foreach (Man m in _beside)
                {
                    sees = sees.Without(ShapedCastle.Hides(s, m.X, m.Y, m.Z));
                    if (m.At != null) lost += ShapedCastle.Hides(m.At, s.X, s.Y, s.Z).Both(m.Now).Count / (double)m.At.Field;
                }
                double view = sees.Count / (double)s.Field, adds = view - lost, gate = AtGate(s, true), weight = adds + extra[i] + gate;
                // a slit with a free line is filled as long as men are left, also when its man stands in another's view: it comes last by its weight, but it comes
                if ((s.Slit ? view : adds) + Math.Max(0, extra[i]) + gate < Least) continue;
                if (heap.Count > 0 && heap.Top > weight + 1e-9) { heap.Push(i, weight); continue; }
                if (Firm != null && !Firm(s)) continue;
                var man = new Man { At = s, X = s.X, Y = s.Y, Z = s.Z, View = Math.Max(0, adds), Now = sees };
                foreach (Man m in _beside) if (m.At != null) m.Now = m.Now.Without(ShapedCastle.Hides(m.At, s.X, s.Y, s.Z));
                Put(man);
                Chosen.Add(man);
                if (held != null) held[part] = held.TryGetValue(part, out int had) ? had + 1 : 1;
                taken++;
            }
            return taken;
        }
    }
}
