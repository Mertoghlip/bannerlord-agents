using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Where a formation's men really are (battle-words.block, battle-talk.arrived). The game tells the width and depth of the ranks it has planned; in a castle, where many places have no
    /// ground, those reach up to 90 m back from men who stand close together somewhere else. No game types.
    /// </summary>
    internal static class BattleBlocks
    {
        /// <summary>How far beyond the ground its ranks would cover, and how much higher or lower than the place, a man still counts as being there (m); and the share of the men that makes an arrival.</summary>
        internal const double Within = 3, Share = 0.7;
        /// <summary>Who stands further from the middle than so many times the usual distance belongs to nobody's block; and a man takes some ground himself (m).</summary>
        private const double Apart = 2.5, Man = 1;

        /// <summary>men: x, y one after the other. facing: a unit vector. Middle x and y, width and depth; those far from all the others are left out. Null without men.</summary>
        internal static double[] Of(IList<double> men, double[] facing)
        {
            int n = men == null ? 0 : men.Count / 2;
            if (n == 0) return null;
            double fx = facing?[0] ?? 1, fy = facing?[1] ?? 0, l = Math.Sqrt(fx * fx + fy * fy);
            if (!(l > 1e-6)) { fx = 1; fy = 0; } else { fx /= l; fy /= l; }
            double mx = 0, my = 0, far = double.MaxValue;
            // each round goes by those the round before has kept
            for (int round = 0; round < 4; round++)
            {
                double sx = 0, sy = 0, sq = 0;
                int kept = 0;
                for (int i = 0; i < n; i++)
                {
                    double x = men[2 * i], y = men[2 * i + 1];
                    if (round > 0 && (x - mx) * (x - mx) + (y - my) * (y - my) > far) continue;
                    sx += x; sy += y; kept++;
                }
                if (kept == 0) break;
                double ax = sx / kept, ay = sy / kept;
                for (int i = 0; i < n; i++)
                {
                    double x = men[2 * i], y = men[2 * i + 1];
                    if (round > 0 && (x - mx) * (x - mx) + (y - my) * (y - my) > far) continue;
                    sq += (x - ax) * (x - ax) + (y - ay) * (y - ay);
                }
                mx = ax; my = ay;
                far = Math.Max(4, Apart * Apart * sq / kept);
            }
            // from the first to the last of them each way, but for the outermost one in fifty on either side: a man on his way to the ranks doesn't stretch the block
            var along = new List<double>(n);
            var across = new List<double>(n);
            for (int i = 0; i < n; i++)
            {
                double dx = men[2 * i] - mx, dy = men[2 * i + 1] - my;
                if (dx * dx + dy * dy > far) continue;
                along.Add(dx * fx + dy * fy);
                across.Add(dy * fx - dx * fy);
            }
            if (along.Count == 0) return new[] { mx, my, Man, Man };
            Ends(along, out double back, out double front);
            Ends(across, out double left, out double right);
            double a = (back + front) / 2, c = (left + right) / 2;
            return new[] { mx + fx * a - fy * c, my + fy * a + fx * c, right - left + Man, front - back + Man };
        }

        private static void Ends(List<double> l, out double low, out double high)
        {
            l.Sort();
            int cut = l.Count / 50;
            low = l[cut];
            high = l[l.Count - 1 - cut];
        }

        /// <summary>
        /// The men who stand at a place. men: x, y, z one after the other. place: x, y, z of the point where the middle of the front rank belongs. width, depth: the ground its ranks would
        /// cover there. height: a man must also stand as high as the place, on a wall or down in the yard.
        /// </summary>
        internal static int There(IList<double> men, double[] place, double[] facing, double width, double depth, bool height)
        {
            if (men == null || place == null) return 0;
            double fx = facing?[0] ?? 1, fy = facing?[1] ?? 0, l = Math.Sqrt(fx * fx + fy * fy);
            if (!(l > 1e-6)) { fx = 1; fy = 0; } else { fx /= l; fy /= l; }
            int there = 0;
            for (int i = 0; i + 2 < men.Count; i += 3)
            {
                double dx = men[i] - place[0], dy = men[i + 1] - place[1], ahead = dx * fx + dy * fy, side = dy * fx - dx * fy;
                if (ahead > Within || ahead < -depth - Within || Math.Abs(side) > width / 2 + Within) continue;
                if (height && Math.Abs(men[i + 2] - place[2]) > Within) continue;
                there++;
            }
            return there;
        }

        /// <summary>Most of them stand there, or most of as many as have ground there.</summary>
        internal static bool Arrived(int there, int men, int? room)
        {
            int most = room.HasValue && room.Value > 0 ? Math.Min(men, room.Value) : men;
            return most > 0 && there >= 1 && there >= Share * most - 1e-9;
        }

        /// <summary>"22 of its 178 men", and that no more have ground there when that is so.</summary>
        internal static string Said(int there, int men, int? room) => there + " of its " + men + " men stand at its place" + (room.HasValue && room.Value < men ? ", there is no ground for more" : "");
    }

    /// <summary>
    /// Whether anybody still comes to a formation's place (battle-talk.nobody-more): at least a handful stand there, too few to have arrived, and for some seconds no further man has come.
    /// One for each formation, asked at each look. No game types.
    /// </summary>
    internal sealed class BattleGathering
    {
        internal const int Fewest = 5;
        /// <summary>So long without another man (s).</summary>
        internal const double Settled = 10;

        private double[] _place;
        private int _most;
        private double _grew;
        /// <summary>It has arrived at this place once: who is missing there later has fallen or fights, and didn't fail to come.</summary>
        private bool _was;

        internal bool NoMore(double[] place, int there, int men, int? room, double t)
        {
            if (place == null) { _place = null; return false; }
            // another place, or the battle's clock went back: counted afresh
            if (_place == null || Math.Abs(_place[0] - place[0]) > 1 || Math.Abs(_place[1] - place[1]) > 1 || t < _grew) { _place = (double[])place.Clone(); _most = 0; _grew = t; _was = false; }
            if (there > _most) { _most = there; _grew = t; }
            _was |= BattleBlocks.Arrived(there, men, room);
            return !_was && there >= Math.Min(Fewest, Math.Max(1, men)) && t - _grew >= Settled;
        }
    }
}
