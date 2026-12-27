using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// What scattered men were told to face, by an order of its own: where the enemy stood at that moment, or a direction. It counts for a place as much as its view. Without such an order
    /// scatter goes by the view alone.
    /// </summary>
    internal sealed class ShapedToward
    {
        private const double Far = 120;                // beyond this nobody is shot at from a wall (metres)
        private const double Under = 7.5;              // nearer than this he stands right under the wall, and the parapet hides him, but for a man who sees the ground at a gate (metres)
        private const int Most = 50;                   // so many of the enemies are asked at most: from each place that could see him there is a line to each
        private static readonly double[] Turns = { Math.Tan(Math.PI / 24), Math.Tan(Math.PI / 8), Math.Tan(5 * Math.PI / 24) };
        internal readonly List<double[]> Foes;         // x, y of each, and the height he stands at; without it the field's height before the place counts. Null: a direction
        internal readonly double[] Way;

        internal ShapedToward(IList<double[]> foes, double[] way)
        {
            Way = way;
            if (foes == null) return;
            Foes = new List<double[]>();
            for (int i = 0; i < Math.Min(Most, foes.Count); i++) Foes.Add(foes[(int)((i + 0.5) * foes.Count / Math.Min(Most, foes.Count))]);
        }

        // ---------------------------------------------------------------- the lines to him

        /// <summary>Of one place: how many of the enemies were asked for, how many of them it has a free line to, and the way to the nearest of these.</summary>
        private sealed class Lines { internal int Asked, Free; internal double Near = double.MaxValue; internal double[] Way; }
        private readonly Dictionary<ShapedCastle.Station, Lines> _lines = new Dictionary<ShapedCastle.Station, Lines>();
        private readonly List<ShapedCastle.Station> _from = new List<ShapedCastle.Station>();
        private int _next;

        /// <summary>From these places it is to be known who sees the enemy. What was asked once is known: the enemy counts as he stood when the order came.</summary>
        internal void Want(IEnumerable<ShapedCastle.Station> places)
        {
            if (Foes == null || Foes.Count == 0) return;
            foreach (ShapedCastle.Station s in places) if (!_lines.ContainsKey(s)) { _lines[s] = new Lines(); _from.Add(s); }
        }

        /// <summary>
        /// Asks for the lines from the places wanted, as long as time() says so. What a place sees was looked up in steps of 15 degrees, and between two of them stands a tooth or a gap: only the line to
        /// the man himself tells whether he is seen. True: none is left to ask.
        /// </summary>
        internal bool Look(IShapedGround ground, Func<bool> time)
        {
            for (; _next < _from.Count; _next++)
            {
                ShapedCastle.Station s = _from[_next];
                Lines l = _lines[s];
                for (; l.Asked < Foes.Count; l.Asked++)
                {
                    double[] f = Foes[l.Asked];
                    if (!Could(s, f)) continue;
                    if (!time()) return false;
                    if (!ground.Free(s.X, s.Y, s.Z + ShapedCastle.Eye, f[0], f[1], (f.Length > 2 ? f[2] : s.Low) + ShapedCastle.Breast)) continue;
                    double dx = f[0] - s.X, dy = f[1] - s.Y, d = Math.Sqrt(dx * dx + dy * dy);
                    l.Free++;
                    if (d >= l.Near || d <= 0.5) continue;
                    l.Near = d;
                    l.Way = new[] { dx / d, dy / d };
                }
            }
            return true;
        }

        /// <summary>
        /// Worth a line: he stands no farther than that counts, not hidden right under the wall, and no farther aside than a man looks from there. What the place sees in steps of 15 degrees doesn't
        /// say it: slantwise through the next gap a man sees out where all those steps are shut.
        /// </summary>
        private static bool Could(ShapedCastle.Station s, double[] f)
        {
            double dx = f[0] - s.X, dy = f[1] - s.Y, d = dx * dx + dy * dy;
            if (d > Far * Far || d < Under * Under && s.Gate <= 0) return false;
            int aside = (Direction(dx, dy) - s.Out + ShapedCastle.Ways) % ShapedCastle.Ways;
            return s.Gate > 0 || aside <= ShapedCastle.Wide || aside >= ShapedCastle.Ways - ShapedCastle.Wide;
        }

        // ---------------------------------------------------------------- what comes out of it

        /// <summary>0 to 1: the share of the enemies to whom this place has a free line, or how much it sees in the direction said. Before the lines were asked for what it sees of the ground there counts.</summary>
        internal double Counts(ShapedCastle.Station s)
        {
            int seen = 0;
            if (_lines.TryGetValue(s, out Lines l)) return l.Free / (double)Foes.Count;
            if (Foes != null)
            {
                foreach (double[] f in Foes) if (Sees(s, f)) seen++;
                return Foes.Count == 0 ? 0 : seen / (double)Foes.Count;
            }
            if (Way == null) return 0;
            int to = Direction(Way[0], Way[1]);
            for (int n = -2; n <= 2; n++) for (int b = 0; b < ShapedCastle.Bands; b++) if (s.Sees.Has((to + n + ShapedCastle.Ways) % ShapedCastle.Ways * ShapedCastle.Bands + b)) seen++;
            return seen / (5.0 * ShapedCastle.Bands);
        }

        /// <summary>Where a man at this place looks: at the nearest enemy he sees; null: as the place itself looks.</summary>
        internal double[] Looks(ShapedCastle.Station s)
        {
            if (_lines.TryGetValue(s, out Lines l)) return l.Way;
            double least = double.MaxValue;
            double[] best = null;
            if (Foes != null)
                foreach (double[] f in Foes)
                {
                    double dx = f[0] - s.X, dy = f[1] - s.Y, d = Math.Sqrt(dx * dx + dy * dy);
                    if (d < least && d > 0.5 && Sees(s, f)) { least = d; best = new[] { dx / d, dy / d }; }
                }
            return best;
        }

        /// <summary>Which of the 24 directions, 15 degrees apart, is nearest to this one. Asked for each place and each enemy, so without working out an angle: the result is the same as with one.</summary>
        internal static int Direction(double dx, double dy)
        {
            double ax = Math.Abs(dx), ay = Math.Abs(dy), slope = ax > ay ? ay / ax : ax > 0 ? ax / ay : 0;
            int n = slope < Turns[0] ? 0 : slope < Turns[1] ? 1 : slope < Turns[2] ? 2 : 3;
            if (ay > ax) n = 6 - n;
            if (dx < 0) n = 12 - n;
            if (dy < 0) n = 24 - n;
            return n % ShapedCastle.Ways;
        }

        private static double Half(int band) { return (ShapedCastle.Reach[band] + ShapedCastle.Reach[band + 1]) / 2; }

        private static bool Sees(ShapedCastle.Station s, double[] f)
        {
            double dx = f[0] - s.X, dy = f[1] - s.Y, d = dx * dx + dy * dy;
            if (d > Far * Far) return false;
            if (d < Under * Under) return s.Gate > 0;
            int band = 0;
            while (band + 1 < ShapedCastle.Bands && d > Half(band) * Half(band)) band++;
            return s.Sees.Has(Direction(dx, dy) * ShapedCastle.Bands + band);
        }
    }

    /// <summary>
    /// Scatter in a siege: archers spread along the walls and over the floors from the point of the order, to the stations that add most view. Near a gate those come
    /// first that see the gateway or the ground before it.
    /// </summary>
    internal static class ShapedScatter
    {
        /// <summary>So near to a gate the order means the gate; and what a metre of way counts against the share of the field a man sees.</summary>
        private const double AtGate = 20, Metre = 0.001;
        /// <summary>Said instead of places while the lines to the enemy aren't all asked for.</summary>
        internal const string Later = "who sees the enemy is still being looked at";

        /// <summary>
        /// The places are for shooters only, all in row 0; whoever gets none keeps the game's own place. taken: places other formations hold. No places, and why, when
        /// the point lies on no wall and no floor. reach: metres on foot to each side, stairs included. time: true as long as there is some left for lines to the enemy; when it runs out nothing
        /// comes yet (Later), and toward goes on in the next turn; null: as long as it takes.
        /// </summary>
        internal static ShapedResult Plan(double x, double y, double z, int men, int shooters, double reach, IShapedGround ground, ShapedCastle castle, IList<ShapedPlace> taken = null, ShapedToward toward = null, Func<bool> time = null)
        {
            var r = new ShapedResult();
            if (castle == null || !castle.Ready) { r.Why = "the castle isn't looked through yet"; return r; }
            int start = castle.Meant(x, y, z);
            if (!castle.IsFloor(start)) { r.Why = "no wall walk and no tower within 6 m"; return r; }
            if (castle.Unreached(start)) { r.Why = ShapedCastle.NoWay; return r; }
            // the gates it is given at: an outer and an inner one can both be near. Any other gate in reach is not meant
            var gates = new List<double[]>();
            foreach (double[] g in castle.Gates) if ((g[0] - x) * (g[0] - x) + (g[1] - y) * (g[1] - y) < AtGate * AtGate) gates.Add(g);
            Dictionary<int, float> metres = castle.Metres(castle.Given(x, y, z, start), reach);
            var offered = new List<ShapedCastle.Station>();
            var far = new Dictionary<ShapedCastle.Station, double>();
            foreach (ShapedCastle.Station s in castle.Stations)
            {
                if (s.Inside || s.Sees.Count == 0 && !(s.Ahead != null && Array.Exists(s.Ahead, a => gates.Contains(a.Gate))) || !metres.TryGetValue(castle.Knot(s.Cell), out float d) || ground.Held(s.X, s.Y, s.Z)) continue;
                offered.Add(s);
                far[s] = d;
            }
            toward?.Want(offered);
            if (toward != null && !toward.Look(ground, time ?? (() => true))) { r.Why = Later; return r; }
            var counts = new Dictionary<ShapedCastle.Station, double>();
            if (toward != null) foreach (ShapedCastle.Station s in offered) counts[s] = toward.Counts(s);
            var fill = new ShapedFill(0.7, taken, castle) { Firm = s => ground.Stand(s.X, s.Y, s.Z, out double _) };
            fill.Gates = gates.Count > 0 ? gates : null;
            fill.Take(offered, Math.Min(men, shooters), s => -Metre * far[s] + (counts.TryGetValue(s, out double w) ? w : 0), null, 0);
            foreach (ShapedFill.Man m in fill.Chosen)
            {
                double[] looks = toward == null ? null : toward.Looks(m.At);
                r.Places.Add(new ShapedPlace { X = m.X, Y = m.Y, Z = m.Z, Fx = looks == null ? m.At.Fx : looks[0], Fy = looks == null ? m.At.Fy : looks[1], View = m.View, Along = far[m.At], Floor = m.At.Floor, Station = m.At.Number });
            }
            r.CanShoot = r.Places.Count;
            if (r.Places.Count == 0) r.Why = "no free station within reach";
            return r;
        }
    }
}
