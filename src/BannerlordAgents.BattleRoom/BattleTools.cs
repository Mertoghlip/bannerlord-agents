using System.Text;
using BannerlordAgents.Common;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stj = System.Text.Json.Nodes;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// What the agent can ask while it writes its answer: one formation from close by, or the whole field as it is now. The question goes to the module as a look file; what the module
    /// answers comes back in words and as a picture. When it doesn't answer, the agent is told so.
    /// </summary>
    internal sealed class BattleTools : IToolHost
    {
        public const string ShowFormation = "show_formation", ShowField = "show_field";

        private readonly Battle _b;
        private readonly Settings _c;
        private readonly Func<FieldMap> _map;
        /// <summary>Why nothing can be seen now, in words; null when it can.</summary>
        private readonly Func<string> _notNow;
        private readonly Action<string> _log;
        private readonly CancellationToken _cancel;
        public int Asked;
        /// <summary>How long a look may take.</summary>
        internal static double WaitSeconds = 4;

        public BattleTools(Battle b, Settings c, Func<FieldMap> map, Func<string> notNow, Action<string> log, CancellationToken cancel)
        {
            _b = b; _c = c; _map = map; _notNow = notNow; _log = log; _cancel = cancel;
        }

        public string Server => "battle";
        public IEnumerable<string> Tools => new[] { ShowFormation, ShowField };

        public Stj.JsonNode Handle(Stj.JsonObject msg)
        {
            string method = (string)msg["method"];
            Stj.JsonNode id = msg["id"]?.DeepClone();
            if (id == null) return null;   // a notification
            Stj.JsonObject result;
            switch (method)
            {
                case "initialize":
                    result = new Stj.JsonObject
                    {
                        ["protocolVersion"] = (string)msg["params"]?["protocolVersion"] ?? "2025-06-18",
                        ["capabilities"] = new Stj.JsonObject { ["tools"] = new Stj.JsonObject() },
                        ["serverInfo"] = new Stj.JsonObject { ["name"] = Server, ["version"] = Program.Version }
                    };
                    break;
                case "tools/list": result = new Stj.JsonObject { ["tools"] = Definitions() }; break;
                case "tools/call":
                    string name = (string)msg["params"]?["name"];
                    string of = msg["params"]?["arguments"] is Stj.JsonObject args && args["name"] is Stj.JsonValue v && v.TryGetValue(out string s) ? s : null;
                    (string text, List<byte[]> png) = Ask(name, of);
                    var content = new Stj.JsonArray();
                    foreach (byte[] p in png) content.Add(new Stj.JsonObject { ["type"] = "image", ["data"] = Convert.ToBase64String(p), ["mimeType"] = "image/png" });
                    content.Add(new Stj.JsonObject { ["type"] = "text", ["text"] = text });
                    result = new Stj.JsonObject { ["content"] = content };
                    break;
                default: result = new Stj.JsonObject(); break;
            }
            return new Stj.JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
        }

        private static Stj.JsonArray Definitions() => new Stj.JsonArray(
            new Stj.JsonObject
            {
                ["name"] = ShowFormation,
                ["description"] = "In the fight: one formation as it is now, from close by: a picture with the ground under it, its width and depth and its neighbours, and its numbers in words. Of your own formations every man is a dot.",
                ["inputSchema"] = new Stj.JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new Stj.JsonObject { ["name"] = new Stj.JsonObject { ["type"] = "string", ["description"] = "The formation's name as your message writes it, yours or theirs." } },
                    ["required"] = new Stj.JsonArray("name")
                }
            },
            new Stj.JsonObject
            {
                ["name"] = ShowField,
                ["description"] = "In the fight: the whole field as it is now: the large picture from above and everything in words.",
                ["inputSchema"] = new Stj.JsonObject { ["type"] = "object", ["properties"] = new Stj.JsonObject() }
            });

        private static readonly List<byte[]> None = new List<byte[]>();

        internal (string text, List<byte[]> png) Ask(string tool, string name)
        {
            Asked++;
            try
            {
                if (tool != ShowFormation && tool != ShowField) return ("There is no tool called " + tool + ".", None);
                if (_notNow?.Invoke() is string why) return (why, None);
                if (Asked > _c.LooksMost) return ("You have looked " + _c.LooksMost + " times for this answer, and no further look is possible before the next wake. Write your answer.", None);
                bool one = tool == ShowFormation;
                if (one &&string.IsNullOrWhiteSpace(name)) return ("Name the formation, as your message writes it.", None);
                JObject o = Look(one ? "formation" : "field", one ? name.Trim() : null);
                if (o == null) return ("The game has not answered within " + Js.N(WaitSeconds, 1) + " seconds, so nothing newer than your message can be shown.", None);
                if (o["moment"] is not JObject moment) return ("The game answered without the field: " + (Js.Str(o["why"]) ?? "no reason given") + ".", None);
                return one ? One(name.Trim(), moment, o["men"] as JArray) : Whole(moment);
            }
            catch (Exception e) { _log?.Invoke(tool + " failed: " + e.Message); return ("It could not be shown (" + e.Message + ").", None); }
        }

        private const string Late = ".late";

        /// <summary>A question to the module, and its answer; null when none came in time.</summary>
        private JObject Look(string what, string name)
        {
            string id = null, path = null;
            for (int i = 1; id == null; i++)
            {
                path = Path.Combine(_b.Folder, "look-a" + i + ".json");
                if (!File.Exists(path) && !File.Exists(path + Late) && !File.Exists(Path.Combine(_b.Folder, "look-a" + i + ".out.json"))) id = "a" + i;
            }
            string answer = Path.Combine(_b.Folder, "look-" + id + ".out.json");
            var q = new JObject { ["id"] = id, ["what"] = what };
            if (name != null) q["name"] = name;
            Disk.Replace(path, q.ToString(Formatting.None));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < WaitSeconds && !_cancel.IsCancellationRequested)
            {
                if (File.Exists(answer) && Js.ReadFile(answer, out _) is JObject o) return o;
                Thread.Sleep(40);
            }
            // nobody shall answer it any more; it stays under another name, so that its number is never used again and an answer that comes late is never taken for the next one's
            try { File.Move(path, path + Late, true); } catch (Exception e) when (Disk.Refused(e)) { }
            _log?.Invoke("no answer to look-" + id + " (" + what + (name == null ? "" : " " + name) + ") within " + Js.N(WaitSeconds, 1) + " s");
            return null;
        }

        private (string, List<byte[]>) Whole(JObject moment)
        {
            FieldMap map = _map();
            var sb = new StringBuilder("The field now, " + Js.N(Js.Num(moment["t"])) + " s into the battle.\n");
            Page.Field(sb, _b, moment, map, true, false);
            JObject wake = _b.Whole(null);
            var png = new List<byte[]> { BattlePictures.Field(wake, moment, map, _c.Large).Png };
            if (_b.Siege && _c.SiegeNear && BattlePictures.Near(wake, moment, map, _c.Small) is Picture near) png.Add(near.Png);
            return (sb.ToString(), png);
        }

        private (string, List<byte[]>) One(string name, JObject moment, JArray men)
        {
            List<double[]> dots = men?.OfType<JArray>().Select(m => m.Select(v => v.Type == JTokenType.Boolean ? (bool)v ? 1.0 : 0 : Js.Num(v)).ToArray()).Where(m => m.Length >= 2).ToList();
            Picture p = BattlePictures.Formation(_b.Whole(null), moment, name, dots, _map(), _c.Small);
            if (p == null)
            {
                string all = string.Join(", ", Js.Rows(moment["own"]).Concat(Js.Rows(moment["theirs"])).Select(r => Js.Str(r["name"])));
                return ("There is no formation \"" + name + "\" on the field now, or where it stands is not known. There are: " + (all.Length > 0 ? all : "none") + ".", None);
            }
            // its own row, and what stands round it
            var sb = new StringBuilder(name + " now, " + Js.N(Js.Num(moment["t"])) + " s into the battle.\n");
            bool Is(JObject r) => string.Equals(Js.Str(r["name"])?.Trim(), name, StringComparison.OrdinalIgnoreCase);
            bool mine = Js.Rows(moment["own"]).Any(Is);
            Page.Rows(sb, _b, moment, _map(), Is, mine);
            return (sb.ToString(), new List<byte[]> { p.Png });
        }
    }
}
