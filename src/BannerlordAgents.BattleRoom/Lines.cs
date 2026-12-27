using BannerlordAgents.WarRoom;
using Newtonsoft.Json.Linq;
using Stj = System.Text.Json.Nodes;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// The question for a line, the battle room's half (contract battle-lines, section 4): how many men of a formation would have a place along a wall or between some places, and how many
    /// of them could shoot from there. The game works it out; nobody moves.
    /// </summary>
    internal static class LineAsk
    {
        internal const int PlacesMost = 12;
        private static readonly string[] Fields = { "formation", "along", "shape", "width", "face", "edge" };

        /// <summary>The question as the module reads it: the order that would give the line. Null when it can't be asked like that; fault says why.</summary>
        internal static JObject Read(JObject args, out string fault)
        {
            fault = null;
            JToken Of(string name) => args?.GetValue(name, StringComparison.OrdinalIgnoreCase) is JToken t && t.Type != JTokenType.Null ? t : null;
            if (string.IsNullOrWhiteSpace(Js.Str(Of("formation")))) { fault = "\"formation\" is needed: one of your formations, as your message writes it"; return null; }
            JToken along = Of("along");
            if (along == null || along is JArray { Count: 0 }) { fault = "\"along\" is needed: a wall, a tower or a gate by its name, or the places the line leads by, in order"; return null; }
            if (along is JArray many && Js.Pair(along) == null && many.Count > PlacesMost) { fault = "a line leads by " + PlacesMost + " places at most"; return null; }
            string odd = args.Properties().Select(p => p.Name).FirstOrDefault(n => !Fields.Contains(n, StringComparer.OrdinalIgnoreCase));
            if (odd != null) { fault = "it has no part called \"" + odd + "\""; return null; }
            var order = new JObject { ["do"] = "shape" };
            foreach (string f in Fields) if (Of(f) is JToken t) order[f] = t.DeepClone();
            return new JObject { ["what"] = "line", ["order"] = order };
        }

        /// <summary>The numbers of an answer, and what isn't known when one is missing.</summary>
        private static readonly (string field, string what)[] Numbers =
        {
            ("men", "how many men it has"), ("places", "for how many it has room"), ("can_shoot", "how many could shoot from there"), ("waiting", "how many would wait"), ("other_floors", "how many would stand on other floors"),
            ("length", "how long it is"), ("held_by", "how much of it the enemy holds"), ("left_out", "on how much of it nobody can stand")
        };

        /// <summary>What the game answered, in words for the agent. A number that is missing is said not to be known: it never counts as none.</summary>
        internal static string Words(JObject question, JObject told)
        {
            if (told == null) return "The game has not answered in time, so nothing can be said of that line.";
            if (Js.Str(told["why"]) is string why) return "That line can't be told: " + why + ".";
            JObject o = question["order"] as JObject;
            string N(string f) => Js.N(Js.Num(told[f]));
            bool Some(string f) => Js.Num(told[f]) >= 1;
            string at = o["along"] is JArray a && Js.Pair(a) == null ? string.Join(", ", a.Select(One)) : One(o["along"]);
            bool Known(string f) => !double.IsNaN(Js.Num(told[f]));
            double men = Js.Num(told["men"]), places = Js.Num(told["places"]), waiting = Some("waiting") ? Js.Num(told["waiting"]) : 0, none = Some("no_room") ? Js.Num(told["no_room"]) : 0;
            double have = places < 1 ? 0 : Math.Max(0, Math.Min(places, men - waiting - none));   // not a number while the men or the places aren't known
            bool counted = !double.IsNaN(have);
            var open = Numbers.Where(n => !Known(n.field)).ToList();
            var s = new System.Text.StringBuilder((Js.Str(told["formation"]) ?? Js.Str(o["formation"])) + " along " + at + (Js.Str(o["shape"]) is string shape ? ", " + shape : "") + ": ");
            if (counted) s.Append(have < 1 ? "nobody would have a place" : (have >= men ? "all its " + N("men") + " men" : Js.N(have) + " of its " + N("men") + " men") + " would have a place");
            else if (Known("places")) s.Append("it has room for " + N("places") + " men");
            else { s.Append((Known("men") ? "of its " + N("men") + " men it isn't known how many" : "it isn't known how many") + " would have a place"); open.RemoveAll(n => n.field == "places"); }
            if ((!counted || have >= 1) && Known("can_shoot")) s.Append(", " + (Some("can_shoot") ? N("can_shoot") : "none") + " of them could shoot from there");
            if (Some("other_floors")) s.Append(", " + N("other_floors") + " of them on other floors");
            if (waiting > 0) s.Append(", " + N("waiting") + " would wait" + (Js.Str(told["wait_at"]) is string w ? w == "behind" ? " behind it" : " at " + w : ""));
            if (none > 0) s.Append(", " + N("no_room") + " would find no ground there");
            s.Append('.');
            if (places > have) s.Append(" In this spacing it has room for " + N("places") + ".");
            var of = new List<string>();
            if (Some("length")) of.Add("it is " + N("length") + " m long");
            if (Some("held_by")) of.Add("the enemy holds " + N("held_by") + " m of it");
            if (Some("left_out")) of.Add("on " + N("left_out") + " m " + (of.Count == 0 ? "of it " : "") + "nobody can stand");
            if (of.Count > 0) s.Append(" " + char.ToUpperInvariant(of[0][0]) + of[0].Substring(1) + string.Concat(of.Skip(1).Select(x => ", " + x)) + ".");
            if (told["thin"] is JValue { Type: JTokenType.Boolean } thin && (bool)thin && (!counted || have >= 1)) s.Append(" They would stand far apart.");
            if (open.Count > 0) s.Append(" Not known: " + string.Join(", ", open.Select(n => n.what)) + ".");
            s.Append(" Nobody has moved.");
            if (Js.Str(told["name"]) is string name) s.Append(" \"mark\": [\"" + name + "\"] shows the places on the field.");
            return s.ToString();
        }

        private static string One(JToken t) => t == null ? "?" : t.Type == JTokenType.String ? (string)t : t.ToString(Newtonsoft.Json.Formatting.None).Replace("\"", "").Replace(",", ", ");

        internal static Stj.JsonObject Definition(string name, Func<string, string, Stj.JsonObject> say) => new Stj.JsonObject
        {
            ["name"] = name,
            ["description"] = "Before the fight and in it: how many men of one of your formations would have a place along a wall, a tower, a gate or a line you give, how many of them could shoot from there, and how many would wait. The same places the order \"shape\" would give. Nobody moves.",
            ["inputSchema"] = new Stj.JsonObject
            {
                ["type"] = "object",
                ["properties"] = new Stj.JsonObject
                {
                    ["formation"] = say("Your formation that would stand there.", "string"),
                    ["along"] = say("What the line leads by, in order: names of walls, towers, gates or spots, or [ahead, beside] in metres. One name alone is enough when it has a length.", null),
                    ["shape"] = say("\"shield wall\" or \"line\": how close they stand. Left out: as they stand now.", "string"),
                    ["width"] = say("Only so many metres of it, about its middle.", "number"),
                    ["edge"] = say("On a wall: \"outer\", looking out over the field, or \"inner\", looking down into the castle. Left out: the outer one.", "string"),
                    ["face"] = say("In the open: which way they look, as in an order. Left out: towards the nearest enemy.", null)
                },
                ["required"] = new Stj.JsonArray("formation", "along")
            }
        };
    }
}
