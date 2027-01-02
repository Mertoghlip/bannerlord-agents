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
        public const string ShowFormation = "show_formation", ShowField = "show_field", FindSpots = "find_spots", CheckSpot = "check_spot", CheckLine = "check_line";

        private readonly Battle _b;
        private readonly Settings _c;
        private readonly Func<FieldMap> _map;
        /// <summary>Why nothing can be seen now, in words; null when it can.</summary>
        private readonly Func<string> _notNow;
        private readonly Action<string> _log;
        private readonly CancellationToken _cancel;
        /// <summary>The question of my own keys these looks belong to; null: an agent asks.</summary>
        internal string Find;
        /// <summary>Where each question and its answer in words are kept, for my reading after the battle; null: nowhere.</summary>
        internal string Keep;
        private void Kept(string tool, string asked, string told)
        {
            if (Keep != null) Disk.Keep("The agent's question", () => Disk.Append(Keep, "ASKED " + tool + " " + asked + "\n" + (told ?? "").Trim() + "\n\n"));
        }
        /// <summary>All that was asked, for the log; the looks and the questions for spots each have a limit of their own.</summary>
        public int Asked;
        private int _looks, _spots;
        /// <summary>How long a look may take.</summary>
        internal static double WaitSeconds = 4;
        /// <summary>And how long the game may take for some spots, which it looks at a little in each frame.</summary>
        internal static double SpotSeconds = 6;

        public BattleTools(Battle b, Settings c, Func<FieldMap> map, Func<string> notNow, Action<string> log, CancellationToken cancel)
        {
            _b = b; _c = c; _map = map; _notNow = notNow; _log = log; _cancel = cancel;
        }

        public string Server => "battle";
        public IEnumerable<string> Tools => new[] { ShowFormation, ShowField, FindSpots, CheckSpot, CheckLine };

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
                    if (name == FindSpots || name == CheckSpot)
                    {
                        result = new Stj.JsonObject { ["content"] = new Stj.JsonArray(new Stj.JsonObject { ["type"] = "text", ["text"] = AskSpots(name == CheckSpot, (msg["params"]?["arguments"] as Stj.JsonObject)?.ToJsonString() ?? "{}") }) };
                        break;
                    }
                    if (name == CheckLine)
                    {
                        string asked = (msg["params"]?["arguments"] as Stj.JsonObject)?.ToJsonString() ?? "{}", told = Line(Js.Parse(asked));
                        Kept(CheckLine, asked, told);
                        result = new Stj.JsonObject { ["content"] = new Stj.JsonArray(new Stj.JsonObject { ["type"] = "text", ["text"] = told }) };
                        break;
                    }
                    string of = msg["params"]?["arguments"] is Stj.JsonObject args && args["name"] is Stj.JsonValue v && v.TryGetValue(out string s) ? s : null;
                    (string text, List<byte[]> png) = Ask(name, of);
                    Kept(name, of, text);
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
            },
            new Stj.JsonObject
            {
                ["name"] = FindSpots,
                ["description"] = "Before the fight and in it: looks through an area for places from which something can be seen and shot at, and which others can't see. Gives the best few with their numbers: how high above the target, how many sight lines to it are free and in reach, how many from the others, the room for the men, the way there, and what lies in front.",
                ["inputSchema"] = new Stj.JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new Stj.JsonObject
                    {
                        ["around"] = Say("The middle of the area: [ahead, beside] in metres, or the name of a formation, a named place, a crossing or a spot."),
                        ["within"] = Say("How many metres round it, 10 to 200. Left out: 60.", "number"),
                        ["see"] = Say("What must be seen: one to three, in a list, each [ahead, beside] or a name."),
                        ["hidden_from"] = Say("Who shall not see the spot: up to four, in a list, each [ahead, beside] or a name. May be left out."),
                        ["for"] = Say("Your formation that shall stand there. It gives the men, their width, their bows' reach and the way.", "string"),
                        ["men"] = Say("How many men must have room. Left out: those of \"for\".", "integer"),
                        ["width"] = Say("How wide they stand, in metres. Left out: as wide as \"for\" stands now.", "number")
                    },
                    ["required"] = new Stj.JsonArray("around", "see")
                }
            },
            new Stj.JsonObject
            {
                ["name"] = CheckSpot,
                ["description"] = "The same numbers for one place of your own choice, or for one of your formations as it stands now.",
                ["inputSchema"] = new Stj.JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new Stj.JsonObject
                    {
                        ["at"] = Say("The place: [ahead, beside] in metres, or the name of one of your formations, a named place, a crossing or a spot."),
                        ["see"] = Say("What must be seen: one to three, in a list, each [ahead, beside] or a name."),
                        ["hidden_from"] = Say("Who shall not see it: up to four, in a list. May be left out."),
                        ["for"] = Say("Your formation that shall stand there.", "string"),
                        ["men"] = Say("How many men must have room. Left out: those of \"for\".", "integer"),
                        ["width"] = Say("How wide they stand, in metres. Left out: as wide as \"for\" stands now.", "number"),
                        ["face"] = Say("The direction they look, [ahead, beside]. Left out: towards what must be seen.", "array")
                    },
                    ["required"] = new Stj.JsonArray("at", "see")
                }
            },
            LineAsk.Definition(CheckLine, Say));

        /// <summary>One field of a tool's form. Without a type it takes a pair of numbers, a name or a list of these.</summary>
        private static Stj.JsonObject Say(string what, string type = null)
        {
            var o = new Stj.JsonObject { ["description"] = what };
            if (type != null) o["type"] = type;
            if (type == "array") o["items"] = new Stj.JsonObject { ["type"] = "number" };
            return o;
        }

        private string AskSpots(bool one, string args)
        {
            string text = Spots(one, Js.Parse(args));
            Kept(one ? CheckSpot : FindSpots, args, text);
            return text;
        }

        /// <summary>The question for spots. One that can't be asked costs nothing.</summary>
        internal string Spots(bool one, JObject args)
        {
            try
            {
                if (_notNow?.Invoke() is string why && why != BeforeTheFight) return why;
                SpotAsk ask = SpotAsk.Read(one ? CheckSpot : FindSpots, args, out string fault);
                if (ask == null) return "That can't be asked: " + fault + ".";
                if (_spots >= _c.SpotsMost) return "You have asked for spots " + _c.SpotsMost + " times for this answer, and no further question is possible before the next wake. Write your answer.";
                string text = new SpotSearch(_b, _c, _map(), q => Look(q, SpotSeconds)).Answer(ask, out bool counted);
                if (counted) { _spots++; Asked++; }
                return text;
            }
            catch (Exception e) { _log?.Invoke((one ? CheckSpot : FindSpots) + " failed: " + e.Message); return "It could not be looked at (" + e.Message + ")."; }
        }

        /// <summary>The question for a line; it counts with those for spots. One that can't be asked costs nothing, nor does one the game doesn't answer in time (battle-spots.own-trouble).</summary>
        internal string Line(JObject args)
        {
            try
            {
                if (_notNow?.Invoke() is string why && why != BeforeTheFight) return why;
                JObject q = LineAsk.Read(args, out string fault);
                if (q == null) return "That can't be asked: " + fault + ".";
                if (_spots >= _c.SpotsMost) return "You have asked for spots and lines " + _c.SpotsMost + " times for this answer, and no further question is possible before the next wake. Write your answer.";
                JObject told = Look(q, SpotSeconds);
                if (told != null && Js.Str(told["why"]) == null) { _spots++; Asked++; }
                return LineAsk.Words(q, told);
            }
            catch (Exception e) { _log?.Invoke(CheckLine + " failed: " + e.Message); return "It could not be looked at (" + e.Message + ")."; }
        }

        /// <summary>Why nothing is shown before the fight; the question for spots can be asked all the same.</summary>
        internal const string BeforeTheFight = "Before the fight nothing moves: your message shows all there is. Write your answer.";

        private static readonly List<byte[]> None = new List<byte[]>();

        internal (string text, List<byte[]> png) Ask(string tool, string name)
        {
            Asked++;
            _looks++;
            try
            {
                if (tool != ShowFormation && tool != ShowField) return ("There is no tool called " + tool + ".", None);
                if (_notNow?.Invoke() is string why) return (why, None);
                if (_looks > _c.LooksMost) return ("You have looked " + _c.LooksMost + " times for this answer, and no further look is possible before the next wake. Write your answer.", None);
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
            var q = new JObject { ["what"] = what };
            if (name != null) q["name"] = name;
            return Look(q, WaitSeconds);
        }

        private JObject Look(JObject q, double seconds)
        {
            string id = null, path = null;
            if (Find != null) q["find"] = Find;
            lock (_b)   // an agent and my own keys can ask at the same moment
            {
                for (int i = 1; id == null; i++)
                {
                    path = Path.Combine(_b.Folder, "look-a" + i + ".json");
                    if (!File.Exists(path) && !File.Exists(path + Late) && !File.Exists(Path.Combine(_b.Folder, "look-a" + i + ".out.json"))) id = "a" + i;
                }
                q["id"] = id;
                Disk.Replace(path, q.ToString(Formatting.None));
            }
            string answer = Path.Combine(_b.Folder, "look-" + id + ".out.json");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds && !_cancel.IsCancellationRequested)
            {
                if (File.Exists(answer) && Js.ReadFile(answer, out _) is JObject o) return o;
                Thread.Sleep(40);
            }
            // nobody shall answer it any more; it stays under another name, so that its number is never used again and an answer that comes late is never taken for the next one's
            try { File.Move(path, path + Late, true); } catch (Exception e) when (Disk.Refused(e)) { }
            _log?.Invoke("no answer to look-" + id + " (" + Js.Str(q["what"]) + (Js.Str(q["name"]) is string n ? " " + n : "") + ") within " + Js.N(seconds, 1) + " s");
            return null;
        }

        private (string, List<byte[]>) Whole(JObject moment)
        {
            FieldMap map = _map();
            var sb = new StringBuilder("The field now, " + Js.N(Js.Num(moment["t"])) + " s into the battle.\n");
            CrossingsNow now = _b.CrossingsNow();
            Page.Field(sb, _b, moment, map, true, false, crossings: now);
            JObject wake = _b.Whole(null);
            Picture near = _b.Siege && _c.SiegeNear ? BattlePictures.Near(wake, moment, map, _c.Large, true, now.Found) : null;
            var png = new List<byte[]> { BattlePictures.Field(wake, moment, map, _c.Large, near == null, now.Found).Png };
            if (near != null) png.Add(near.Png);
            return (sb.ToString(), png);
        }

        private (string, List<byte[]>) One(string name, JObject moment, JArray men)
        {
            List<double[]> dots = men?.OfType<JArray>().Select(m => m.Select(v => v.Type == JTokenType.Boolean ? (bool)v ? 1.0 : 0 : Js.Num(v)).ToArray()).Where(m => m.Length >= 2).ToList();
            Picture p = BattlePictures.Formation(_b.Whole(null), moment, name, dots, _map(), _c.Small, _b.Crossings());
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
