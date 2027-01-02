using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>A crossing as the battle room has measured it: its two ends and its middle as x, y and the height at which men stand there, and the way from near to far.</summary>
    internal sealed class BattleCrossing
    {
        public string Name;
        public double[] Near, Far, Middle, Ahead;
        /// <summary>At its narrowest.</summary>
        public double? Width;
        /// <summary>What a mark says of it.</summary>
        public List<string> Lines = new List<string>();

        /// <summary>The three places it gives for orders and marks: itself, and each of its ends (battle-picture.crossing-place).</summary>
        internal IEnumerable<KeyValuePair<string, double[]>> Places()
        {
            yield return new KeyValuePair<string, double[]>(Name, Middle);
            yield return new KeyValuePair<string, double[]>(Name + BattleCrossings.NearEnd, Near);
            yield return new KeyValuePair<string, double[]>(Name + BattleCrossings.FarEnd, Far);
        }
    }

    /// <summary>The crossings the battle room hands to the game (crossings.json; contract battle-crossings, sections 2 and 4). No game types, and nothing here throws.</summary>
    internal static class BattleCrossings
    {
        /// <summary>Field: what the module writes as soon as both armies stand there, where no wake goes out while the battle loads.</summary>
        internal const string File = "crossings.json", Field = "field.json", NearEnd = ", near end", FarEnd = ", far end";

        /// <summary>What can't be read is left out: a crossing without its name or one of its places.</summary>
        internal static List<BattleCrossing> Read(string json)
        {
            var l = new List<BattleCrossing>();
            JObject all;
            try { all = JObject.Parse(json); }
            catch (Exception) { return l; }
            foreach (JObject o in (all["crossings"] as JArray ?? new JArray()).OfType<JObject>())
            {
                string name = o["name"]?.Type == JTokenType.String ? ((string)o["name"]).Trim() : "";
                var c = new BattleCrossing
                {
                    Name = name, Near = Numbers(o["near"], 3), Far = Numbers(o["far"], 3), Middle = Numbers(o["middle"], 3), Ahead = Numbers(o["ahead"], 2), Width = Number(o["width"]),
                    Lines = (o["lines"] as JArray ?? new JArray()).Where(t => t.Type == JTokenType.String).Select(t => (string)t).ToList()
                };
                if (name.Length == 0 || c.Near == null || c.Far == null || c.Middle == null || l.Any(x => BattleText.Same(x.Name, name))) continue;
                if (c.Width.HasValue && !(c.Width.Value > 0)) c.Width = null;
                l.Add(c);
            }
            return l;
        }

        private static double? Number(JToken t)
        {
            if (t == null || t.Type != JTokenType.Integer && t.Type != JTokenType.Float) return null;
            double v = (double)t;
            return double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : v;
        }

        private static double[] Numbers(JToken t, int count)
        {
            if (!(t is JArray a) || a.Count != count) return null;
            double?[] v = a.Select(Number).ToArray();
            return v.All(x => x.HasValue) ? v.Select(x => x.Value).ToArray() : null;
        }
    }
}
