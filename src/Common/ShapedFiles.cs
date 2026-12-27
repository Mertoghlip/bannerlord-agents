using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The places of a drawn line as the files and ranks the game keeps its men in: who falls is followed by the man behind him in his file, so a place of the second
    /// row lies in the file of the man it stands behind. Never changed once made, for other threads read it.
    /// </summary>
    internal sealed class ShapedFiles
    {
        internal readonly int Files, Ranks;
        private readonly int[] _place;                 // rank by rank: the number of the place, -1 for none

        private ShapedFiles(int files, int ranks)
        {
            Files = files;
            Ranks = ranks;
            _place = new int[files * ranks];
            for (int i = 0; i < _place.Length; i++) _place[i] = -1;
        }

        /// <summary>The number of the place of this file and rank; -1: there is none.</summary>
        internal int At(int file, int rank) { return file < 0 || rank < 0 || file >= Files || rank >= Ranks ? -1 : _place[rank * Files + file]; }

        /// <summary>
        /// Row by row, each from left to right. A row with fewer places than files stands behind the front's places it is nearest to; of one with more, the best views
        /// stay, or every so manieth where nobody shoots.
        /// </summary>
        internal static ShapedFiles Lay(IList<ShapedPlace> places, int files)
        {
            files = Math.Max(1, files);
            var rows = new List<List<int>>();
            for (int i = 0; i < places.Count; i++)
            {
                while (rows.Count <= places[i].Row) rows.Add(new List<int>());
                rows[places[i].Row].Add(i);
            }
            var laid = new ShapedFiles(files, rows.Count);
            double[] front = null;                     // for each file, how far along the line its first man stands
            for (int r = 0; r < rows.Count; r++)
            {
                List<int> row = Fewer(places, rows[r], files);
                if (row.Count == 0) continue;
                row.Sort((a, b) => places[a].Along != places[b].Along ? places[a].Along.CompareTo(places[b].Along) : a.CompareTo(b));
                int[] file = new int[row.Count];
                if (front == null || places[row[0]].Waits || row.Count == files)
                    for (int i = 0; i < file.Length; i++) file[i] = (files - row.Count) / 2 + i;
                else
                    for (int i = 0, f = 0; i < file.Length; i++)
                    {
                        double at = places[row[i]].Along;
                        while (f + 1 < files && !(Math.Abs(front[f + 1] - at) >= Math.Abs(front[f] - at))) f++;
                        file[i] = f;
                    }
                // no two in one file, and all within the front
                for (int i = 1; i < file.Length; i++) file[i] = Math.Max(file[i], file[i - 1] + 1);
                for (int i = file.Length - 1, most = files - 1; i >= 0; i--, most--) file[i] = Math.Min(file[i], most);
                for (int i = file.Length - 2; i >= 0; i--) file[i] = Math.Min(file[i], file[i + 1] - 1);
                for (int i = 0; i < file.Length; i++) laid._place[r * files + file[i]] = row[i];
                if (front != null) continue;
                front = new double[files];
                for (int f = 0; f < files; f++) front[f] = places[row[Math.Max(0, Math.Min(row.Count - 1, f - file[0]))]].Along;
            }
            return laid;
        }

        private static List<int> Fewer(IList<ShapedPlace> places, List<int> row, int files)
        {
            if (row.Count <= files) return row;
            bool views = false;
            foreach (int i in row) views |= places[i].View > 0;
            if (views)
            {
                var best = new List<int>(row);
                best.Sort((a, b) => places[b].View != places[a].View ? places[b].View.CompareTo(places[a].View) : a.CompareTo(b));
                return best.GetRange(0, files);
            }
            var some = new List<int>(files);
            for (int i = 0; i < files; i++) some.Add(row[(int)((i + 0.5) * row.Count / files)]);
            return some;
        }

        /// <summary>
        /// A line shared by several formations side by side: each gets as much of it as it asks for, with a gap between two. Null for one that gets less than a man.
        /// </summary>
        internal static List<List<double[]>> Share(List<double[]> line, IList<double> asks, double gap)
        {
            double all = 0, sum = 0;
            for (int i = 0; i + 1 < line.Count; i++) all += Way(line[i], line[i + 1]);
            foreach (double a in asks) sum += a;
            double open = Math.Max(0, all - gap * (asks.Count - 1)), at = 0;
            var parts = new List<List<double[]>>();
            foreach (double a in asks)
            {
                double length = sum <= 0 ? 0 : open * a / sum;
                parts.Add(length < 0.3 ? null : Cut(line, at, at + length));
                at += length + gap;
            }
            return parts;
        }

        /// <summary>Only so many metres of a line: about the point of it nearest to this place, or about its middle.</summary>
        internal static List<double[]> Trim(List<double[]> line, double width, double[] about)
        {
            double all = 0, mid = 0, least = double.MaxValue;
            for (int i = 0; i + 1 < line.Count; i++) all += Way(line[i], line[i + 1]);
            if (all <= width) return line;
            if (about == null) mid = all / 2;
            else
            {
                double at = 0;
                for (int i = 0; i < line.Count; i++)
                {
                    if (i > 0) at += Way(line[i - 1], line[i]);
                    double d = Way(line[i], about) + 2 * Math.Abs(line[i][2] - about[2]);
                    if (d < least) { least = d; mid = at; }
                }
            }
            double from = Math.Max(0, Math.Min(all - width, mid - width / 2));
            return Cut(line, from, from + width) ?? line;
        }

        /// <summary>So many metres along the line lies the point of it that is nearest to this place. off: how far from the line it is.</summary>
        internal static double Metres(List<double[]> line, double x, double y, out double off)
        {
            double at = 0, best = 0;
            off = double.MaxValue;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                double dx = line[i + 1][0] - line[i][0], dy = line[i + 1][1] - line[i][1], l = Math.Sqrt(dx * dx + dy * dy);
                if (l < 1e-9) continue;
                double t = Math.Max(0, Math.Min(1, ((x - line[i][0]) * dx + (y - line[i][1]) * dy) / (l * l))), px = line[i][0] + dx * t - x, py = line[i][1] + dy * t - y, d = Math.Sqrt(px * px + py * py);
                if (d < off) { off = d; best = at + l * t; }
                at += l;
            }
            return best;
        }

        /// <summary>The point so many metres along it; before its beginning and beyond its end these.</summary>
        internal static double[] Point(List<double[]> line, double metres)
        {
            for (int i = 0; i + 1 < line.Count; i++)
            {
                double l = Way(line[i], line[i + 1]);
                if (l < 1e-9) continue;
                if (metres <= l) return On(line[i], line[i + 1], Math.Max(0, metres / l));
                metres -= l;
            }
            return line[line.Count - 1];
        }

        private static double Way(double[] a, double[] b) { return Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1])); }

        private static List<double[]> Cut(List<double[]> line, double from, double to)
        {
            var part = new List<double[]>();
            double at = 0;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                double l = Way(line[i], line[i + 1]);
                if (l < 1e-9) continue;
                if (at + l >= from && at <= to)
                {
                    double a = Math.Max(0, (from - at) / l), b = Math.Min(1, (to - at) / l);
                    if (part.Count == 0) part.Add(On(line[i], line[i + 1], a));
                    part.Add(On(line[i], line[i + 1], b));
                }
                at += l;
            }
            return part.Count < 2 ? null : part;
        }

        /// <summary>Between two points; the height is that of the nearer one, for the two can lie on two floors.</summary>
        private static double[] On(double[] a, double[] b, double t)
        {
            return new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, Math.Abs(b[2] - a[2]) > 2 ? (t < 0.5 ? a[2] : b[2]) : a[2] + (b[2] - a[2]) * t };
        }
    }
}
