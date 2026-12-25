using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>Small helpers for the JSON of the battle's files. Nothing here throws on a missing or odd field: what isn't there is null, NaN or empty.</summary>
    internal static class Js
    {
        /// <summary>One JSON object from a text, or null with the reason. Dates stay text, and nothing may follow the object.</summary>
        public static JObject Parse(string text, out string fault)
        {
            fault = null;
            if (string.IsNullOrWhiteSpace(text)) { fault = "it is empty"; return null; }
            try
            {
                using var r = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double, MaxDepth = 64 };
                JToken t = JToken.ReadFrom(r);
                while (r.Read()) if (r.TokenType != JsonToken.Comment) { fault = "something follows the object"; return null; }
                if (t is JObject o) return o;
                fault = "it is no JSON object";
                return null;
            }
            catch (Exception e) when (e is JsonException || e is OverflowException || e is FormatException || e is ArgumentException) { fault = e.Message; return null; }
        }

        public static JObject Parse(string text) => Parse(text, out _);

        /// <summary>A file read whole while another program may hold it; null when it isn't there or can't be read.</summary>
        public static string ReadText(string path)
        {
            for (int i = 0; ; i++)
            {
                try
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var sr = new StreamReader(fs);
                    return sr.ReadToEnd();
                }
                catch (Exception e) when (e is FileNotFoundException || e is DirectoryNotFoundException) { return null; }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { if (i >= 4) return null; Thread.Sleep(40 * (i + 1)); }
            }
        }

        public static JObject ReadFile(string path, out string fault)
        {
            string text = ReadText(path);
            if (text == null) { fault = "the file can't be read"; return null; }
            return Parse(text, out fault);
        }

        public static string Str(JToken t) => t == null || t.Type == JTokenType.Null || t is JContainer ? null
            : t.Type == JTokenType.String ? (string)t : t.Type == JTokenType.Boolean ? (bool)t ? "true" : "false" : ((JValue)t).Value is IFormattable v ? v.ToString(null, CultureInfo.InvariantCulture) : ((JValue)t).Value?.ToString();

        /// <summary>A number, or NaN.</summary>
        public static double Num(JToken t)
        {
            if (t == null) return double.NaN;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) { try { return (double)t; } catch (OverflowException) { return double.NaN; } }
            return t.Type == JTokenType.String && double.TryParse((string)t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN;
        }

        /// <summary>A count or measure of the moment, where -1 means that it couldn't be had: then NaN.</summary>
        public static double Had(JToken t)
        {
            double v = Num(t);
            return v == -1 ? double.NaN : v;
        }

        public static bool Yes(JToken t) => t != null && t.Type == JTokenType.Boolean && (bool)t;

        /// <summary>A pair of numbers, or null.</summary>
        public static double[] Pair(JToken t)
        {
            if (t is not JArray a || a.Count < 2) return null;
            double x = Num(a[0]), y = Num(a[1]);
            return double.IsFinite(x) && double.IsFinite(y) ? new[] { x, y } : null;
        }

        /// <summary>Points from a flat list (x, y, x, y ...) or a list of pairs.</summary>
        public static List<double[]> Points(JToken t)
        {
            var pts = new List<double[]>();
            if (t is not JArray a) return pts;
            if (a.Count > 0 && a[0] is JArray) { foreach (JToken p in a) { double[] q = Pair(p); if (q != null) pts.Add(q); } return pts; }
            for (int i = 0; i + 1 < a.Count; i += 2)
            {
                double x = Num(a[i]), y = Num(a[i + 1]);
                if (double.IsFinite(x) && double.IsFinite(y)) pts.Add(new[] { x, y });
            }
            return pts;
        }

        public static IEnumerable<JObject> Rows(JToken t) => t is JArray a ? a.OfType<JObject>() : Enumerable.Empty<JObject>();

        public static List<string> Lines(JToken t) => t is JArray a ? a.Select(Str).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList()
            : Str(t) is string one && one.Trim().Length > 0 ? new List<string> { one.Trim() } : new List<string>();

        /// <summary>A number as it is written to the agent: whole when it is large, one decimal when it is small.</summary>
        public static string N(double v, int decimals = 0) => double.IsNaN(v) ? "?" : (Math.Round(v, decimals) + 0.0).ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture);

        public static string At(double[] p, int decimals = 0) => p == null ? "?" : "[" + N(p[0], decimals) + ", " + N(p[1], decimals) + "]";

        public static string Text(JToken t) => t.ToString(Formatting.None);
    }

    /// <summary>
    /// The army's own directions (contract battle-talk): [ahead, beside] in metres from the middle of its planned front, and back to the map's coordinates.
    /// </summary>
    internal sealed class Frame
    {
        public readonly double X, Y, Ax, Ay;

        public Frame(double x, double y, double ax, double ay)
        {
            double len = Math.Sqrt(ax * ax + ay * ay);
            if (!(len > 1e-6) || !double.IsFinite(len)) { ax = 1; ay = 0; len = 1; }
            X = double.IsFinite(x) ? x : 0; Y = double.IsFinite(y) ? y : 0;
            Ax = ax / len; Ay = ay / len;
        }

        public static Frame Of(JToken t) => t is JObject o ? new Frame(Js.Num(o["x"]), Js.Num(o["y"]), Js.Num(o["ax"]), Js.Num(o["ay"])) : new Frame(0, 0, 1, 0);

        public double[] FromMap(double x, double y) => new[] { (x - X) * Ax + (y - Y) * Ay, (x - X) * Ay - (y - Y) * Ax };
        public double[] ToMap(double ahead, double beside) => new[] { X + ahead * Ax + beside * Ay, Y + ahead * Ay - beside * Ax };
        public double[] TurnToMap(double ahead, double beside) { double x = ahead * Ax + beside * Ay, y = ahead * Ay - beside * Ax, l = Math.Sqrt(x * x + y * y); return l < 1e-9 ? new[] { Ax, Ay } : new[] { x / l, y / l }; }
        public double[] TurnFromMap(double dx, double dy) => new[] { dx * Ax + dy * Ay, dx * Ay - dy * Ax };

        public JObject ToJson() => new JObject { ["x"] = Math.Round(X, 2), ["y"] = Math.Round(Y, 2), ["ax"] = Math.Round(Ax, 5), ["ay"] = Math.Round(Ay, 5) };
    }
}
