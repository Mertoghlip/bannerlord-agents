using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// The crossings of a field as both commanders read them and as the game gets them (contract battle-crossings, sections 2 and 3). What they are and how they are measured: FieldCrossings.
    /// Facts only: nothing here says what a crossing is good for.
    /// </summary>
    internal static class Crossings
    {
        /// <summary>The front one man takes in a line and in a shield wall (metres); the instructions say the same.</summary>
        internal const double InLine = 1.52, InWall = 0.76;
        private const string Cut = "Part of the field can't be reached on foot from where you stood at the start.";

        private static string M(double metres) => Js.N(Math.Round(metres));
        private static string Men(double n) => n == 1 ? "1 man" : Js.N(n) + " men";

        internal static string Size(FieldCrossing c) => M(c.Length) + " m long, " + M(c.Width) + " m wide at its narrowest";

        internal static string Abreast(double width)
        {
            double line = Math.Max(1, Math.Floor(width / InLine + 1e-9)), wall = Math.Max(1, Math.Floor(width / InWall + 1e-9));
            return Men(line) + " abreast in a line, " + Js.N(wall) + " in a shield wall";
        }

        /// <summary>What else leads to the ground beyond it.</summary>
        internal static string OtherWays(FieldCrossing c)
        {
            if (c.Only) return "There is no other way to the ground beyond it.";
            var l = new List<string>();
            int left = c.OthersLeftOut;
            if (c.Others.Count > 0)
            {
                List<string> n = c.Others.Select(o => o.Substring(o.LastIndexOf(' ') + 1)).ToList();
                string names = n.Count == 1 ? "Crossing " + n[0] : "Crossings " + string.Join(", ", n.Take(n.Count - 1)) + " and " + n[^1];
                l.Add(names + (left > 0 ? ", and " + left + " more that " + (left == 1 ? "isn't" : "aren't") + " told here, lead there too." : n.Count == 1 ? " leads there too." : " lead there too."));
            }
            else if (left > 0) l.Add(left == 1 ? "1 crossing that isn't told here leads there too." : left + " crossings that aren't told here lead there too.");
            if (c.Round is double round) l.Add("There is " + (l.Count > 0 ? "also " : "") + "a way round without a crossing, " + M(round) + " m.");
            return string.Join(" ", l);
        }

        /// <summary>The part of THE GROUND that tells of them, a line each; never empty.</summary>
        internal static List<string> Lines(FieldCrossings c, Frame f)
        {
            var l = new List<string>();
            if (c.Told.Count == 0) { l.Add("Crossings: none." + (c.CutOff ? " " + Cut : "")); return l; }
            string At(double[] p) => Js.At(f.FromMap(p[0], p[1]));
            l.Add("Crossings, narrow ways with ground nobody can cross on both sides:");
            foreach (FieldCrossing x in c.Told)
                l.Add("- " + x.Name + ": near end " + At(x.Near) + ", far end " + At(x.Far) + ", " + Size(x) + ": " + Abreast(x.Width) + ". " + OtherWays(x));
            if (c.LeftOut > 0) l.Add(c.LeftOut == 1 ? "1 more crossing lies farther to the side." : c.LeftOut + " more crossings lie farther to the side.");
            if (c.CutOff) l.Add(Cut);
            string first = c.Told[0].Name;
            l.Add("Whether one is a bridge or a ford isn't known. In an order \"" + first + "\" can stand as a place, and so can \"" + first + ", near end\" and \"" + first + ", far end\".");
            return l;
        }

        /// <summary>For the game: crossings.json. height: how high men stand at a place; 0 where the files don't say.</summary>
        internal static JObject ForTheGame(FieldCrossings c, Func<double, double, double> height)
        {
            JArray P(double[] p) => new JArray(Math.Round(p[0], 2), Math.Round(p[1], 2), Math.Round(height(p[0], p[1]), 2));
            return new JObject
            {
                ["crossings"] = new JArray(c.Told.Select(x =>
                {
                    double dx = x.Far[0] - x.Near[0], dy = x.Far[1] - x.Near[1], d = Math.Sqrt(dx * dx + dy * dy);
                    return new JObject
                    {
                        ["name"] = x.Name, ["near"] = P(x.Near), ["far"] = P(x.Far), ["middle"] = P(x.Middle), ["ahead"] = d < 1e-6 ? new JArray(1.0, 0.0) : new JArray(Math.Round(dx / d, 3), Math.Round(dy / d, 3)),
                        ["width"] = Math.Round(x.Width, 1), ["lines"] = new JArray(Size(x), Abreast(x.Width))
                    };
                }))
            };
        }
    }
}
