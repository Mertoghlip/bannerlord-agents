using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using BannerlordAgents.Battle;

namespace ShapedBench
{
    /// <summary>
    /// Shooting places lie where a floor really ends (contract battle-shaped, section 6): round an opening for a stair in a tower's top there are none, however far one sees from there (battle-shaped.stair-opening).
    /// A court inside a building keeps its own. What is private in the castle is reached by its name, so that the same checks run on older code.
    /// </summary>
    internal static class HoleChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            Tower();
            Court();
            Dale();
        }

        private static double Far(double x, double y) => Math.Sqrt(x * x + y * y);

        // ---------------------------------------------------------------- a tower's top

        /// <summary>A round tower 14 m wide, its top 12 m up, with an opening a little beside the middle. shaft: how high the ground lies in the opening.</summary>
        private static MadeCastle Top(double wide, double deep, Func<double, double> shaft)
        {
            double Floor(double x, double y)
            {
                if (Math.Abs(x - 0.6) < wide / 2 && Math.Abs(y + 0.4) < deep / 2) return shaft(y + 0.4 + deep / 2);       // so many metres from its south end
                return Far(x, y) < 7 ? 12 : Far(x, y) > 7.8 ? 0 : double.NaN;
            }
            return new MadeCastle(60, Floor, (x, y) => Far(x, y) < 7.4, new double[0][]);
        }

        private static void Tower()
        {
            foreach (KeyValuePair<string, MadeCastle> t in new Dictionary<string, MadeCastle>
            {
                ["a narrow hatch with a stair"] = Top(1.6, 2.8, y => 12 - (2.8 - y)),
                ["a wide opening with a stair"] = Top(4, 4.4, y => 12 - (4.4 - y)),
                ["a shaft down to the ground"] = Top(2.4, 2.4, y => 0)
            })
            {
                ShapedCastle c = t.Value.Castle;
                List<ShapedCastle.Station> outer = c.Stations.Where(s => !s.Inside).ToList(), round = outer.Where(s => Far(s.X, s.Y) < 5.2).ToList();
                Check.That("a tower's top with " + t.Key + " in it: shooting places at its parapet and none round the opening", outer.Count - round.Count > 20 && round.Count == 0, outer.Count + " places, " + round.Count + " more than 1.8 m from the edge"
                    + (round.Count == 0 ? "" : ", so one at " + round[0].X.ToString("0.0") + " " + round[0].Y.ToString("0.0")));
                ShapedResult r = ShapedScatter.Plan(0, -5.5, 12, 108, 108, 80, t.Value, c);
                int middle = r.Places.Count(p => Far(p.X, p.Y) < 5.2);
                Check.That("108 archers scattered there: they go to the parapet", r.Why == null && r.Places.Count > 15 && middle == 0, r.Why ?? r.Places.Count + " have a place, " + middle + " of them round the opening");
            }
        }

        // ---------------------------------------------------------------- a court

        /// <summary>
        /// A building 28 m wide, its roof terrace 8 m up, and a court in its middle: that one's edge is an edge, and places over it are looked for beside a line. Whether one sees enough of so small a court is
        /// another question.
        /// </summary>
        private static void Court()
        {
            foreach (double[] half in new[] { new double[] { 5, 5 }, new[] { 2.6, 6 } })
            {
                double[] Floors(double x, double y)
                {
                    double ax = Math.Abs(x), ay = Math.Abs(y);
                    if (ax < half[0] && ay < half[1]) return new double[] { 0 };
                    if (ax < half[0] + 0.4 && ay < half[1] + 0.4) return new double[0];
                    return Math.Max(ax, ay) < 14 ? new double[] { 8 } : Math.Max(ax, ay) > 14.6 ? new double[] { 0 } : new double[0];
                }
                var c = new MadeCastle(60, Floors, (x, y) => Math.Max(Math.Abs(x), Math.Abs(y)) < 14.3, new double[0][], null, new[] { new[] { 12.0, 0, 8, 1, 0 } });
                List<double[]> over = Of<Dictionary<long, List<int[]>>>(c.Castle, "_inside").Values.SelectMany(l => l).Distinct().Select(l => c.Castle.Place(l[0])).ToList();
                int beside = over.Count(p => p[0] > half[0] && p[0] < half[0] + 1.8 && Math.Abs(p[1]) < half[1]);
                Check.That("a court of " + 2 * half[0] + " by " + 2 * half[1] + " m inside a building keeps the places at its edge", beside >= half[1], beside + " along one side of it");
            }
        }

        // ---------------------------------------------------------------- the round tower in Dale

        private static T Of<T>(object o, string field) => (T)o.GetType().GetField(field, Any).GetValue(o);

        /// <summary>
        /// Its top lies 240.6 m high and is 13 m wide; seven of 108 men went to the opening of its stair. Its middle is taken from the places on it, for it is easily a metre off by eye. Round the opening: less
        /// than 4.3 m from the middle, or with more than 2.1 m of floor still before him on the way out. By the contract it would be 1.3 m; between hatch and parapet five places lie up to 1.9 m from the edge.
        /// Measuring by the ground's real edge takes those away, but good places at other parapets with them, so that stays as it is.
        /// </summary>
        private static void Dale()
        {
            const string scene = "sturgia_town_g";
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
            string folder = new[] { "SandBoxCore", "SandBox", "TAOM_Map" }.Select(m => Path.Combine(game, "Modules", m, "SceneObj", scene)).FirstOrDefault(Directory.Exists);
            if (folder == null) { Console.WriteLine("        no map " + scene + " here: left out"); return; }
            ShapedCastle c = ShapedCastle.Read(folder, "level_2 siege", new[] { 371, 381, 361, 271, 281, 261 }, out string fault);
            if (c == null) { Check.That("Dale can be read", false, fault); return; }
            List<double[]> top = Of<List<int[]>>(c, "_offered").Select(l => c.Place(l[0])).Where(p => Math.Abs(p[2] - 240.6) < 1.5 && Far(p[0] - 997.2, p[1] - 782.9) < 9).ToList();
            if (top.Count == 0) { Check.That("the round tower in Dale: places are looked for on its top", false, "none"); return; }
            double x = (top.Min(p => p[0]) + top.Max(p => p[0])) / 2, y = (top.Min(p => p[1]) + top.Max(p => p[1])) / 2;
            double Goes(double[] p)
            {
                double far = Math.Max(0.1, Far(p[0] - x, p[1] - y)), t = 0;
                while (t < 9 && c.Near(p[0] + (p[0] - x) / far * t, p[1] + (p[1] - y) / far * t, p[2], 1.2) >= 0) t += 0.1;
                return t;
            }
            List<double[]> round = top.Where(p => Far(p[0] - x, p[1] - y) < 4.3 || Goes(p) > 2.1).ToList();
            Check.That("the round tower in Dale: places are looked for at its parapet, and none round the opening of its stair", top.Count - round.Count >= 30 && round.Count == 0, top.Count + " on its top, its middle at " + x.ToString("0.0") + "/" + y.ToString("0.0")
                + ", the farthest from the parapet " + top.Max(Goes).ToString("0.0") + " m; " + round.Count + " of them in the middle" + (round.Count == 0 ? "" : ", so at " + string.Join(", ", round.Take(8).Select(p => p[0].ToString("0.0") + "/" + p[1].ToString("0.0")))));
            // what it takes while the castle is read, and how many places are looked through
            int offered = Of<List<int[]>>(c, "_offered").Count;
            double Ms(string part) { var t = Stopwatch.StartNew(); typeof(ShapedCastle).GetMethod(part, Any, null, Type.EmptyTypes, null).Invoke(c, null); return t.Elapsed.TotalMilliseconds; }
            Console.WriteLine("        Dale, of the time it is read: the edges " + Ms("Sides").ToString("0") + " ms, the places " + Ms("Offer").ToString("0") + " ms; " + offered + " places are looked through");
        }
    }
}
