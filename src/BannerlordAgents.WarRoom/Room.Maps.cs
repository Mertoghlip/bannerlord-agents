using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using BannerlordAgents.Routes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// War room 0.25.0 (Dec 13, docs/MAPS.md): the maps in the room. The shelf's maps and danger page after each build (options 1 and 4), the map of a siege, a relief
    /// or an army's gathering shown before the answer's orders go out (option 3), and the instructions' "## Maps", which says only what this call has: never a tool
    /// or a picture it does not.
    /// </summary>
    internal sealed partial class Room
    {
        private MapShelf _mapShelf;

        /// <summary>The orders that get their map before they go out (option 3): each names a holding in "at".</summary>
        private static readonly HashSet<string> DecisionVerbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "besiege", "relieve", "gather", "siege_ambush" };

        /// <summary>After a build of the shelf: its maps and danger page, from the same view (options 1 and 4).</summary>
        private void ShelfMaps(JsonObject view)
        {
            if (view == null || _shelf == null || (!_c.MapsPages && !_c.DangerPage)) return;
            try
            {
                _mapShelf ??= new MapShelf();
                string said = _mapShelf.Write(_shelf.Dir, view.ToJsonString(), _c, RouteTool.DefaultRoot(), Say, _shelf);
                if (said != null) Say(said);
                string danger = Path.Combine(_shelf.Dir, MapShelf.DangerFile);
                if (_c.DangerPage && File.Exists(danger)) _shelf.Pages["danger"] = File.ReadAllText(danger);
                MarkShelfIndex();
            }
            catch (Exception e) { Say("The maps could not be drawn: " + e.GetType().Name + ": " + e.Message); }
        }

        /// <summary>The shelf's own contents page names the maps and the danger page (added again whenever the shelf writes its page afresh).</summary>
        private void MarkShelfIndex()
        {
            string shelfMd = Path.Combine(_shelf.Dir, "shelf.md");
            if (!File.Exists(shelfMd)) return;
            string text = File.ReadAllText(shelfMd);
            const string mark = "MAPS AND DANGER";
            if (text.Contains(mark)) return;
            var sb = new StringBuilder(text.TrimEnd()).AppendLine().AppendLine().AppendLine(mark);
            if (_c.MapsPages) sb.AppendLine("- maps\\maps.md: the maps of your realm and its fronts (pictures, drawn at every wake; open one with the Read tool).");
            if (_c.DangerPage) sb.AppendLine("- danger.md: the danger round your lords and armies, in words.");
            File.WriteAllText(shelfMd, sb.ToString(), new UTF8Encoding(false));
        }

        /// <summary>One decision an answer holds (option 3): what is to be done at which holding, by which lords, and what they do first when it comes after another step.</summary>
        internal sealed class DecisionPick
        {
            public string Verb, At, FirstDo, FirstAt;
            public List<string> Lords = new List<string>();
            public bool After => FirstDo != null;
        }

        /// <summary>A number as the game reads one of an order's (AgentChannel.BadNumber): written as one or in quotes; nothing at all is no fault.</summary>
        private static bool IsNumber(JsonNode n)
        {
            if (n is null or JsonArray { Count: 0 } or JsonObject { Count: 0 }) return true;
            if (n is not JsonValue v) return false;
            if (MapView.S(n) is not string s) return v.TryGetValue(out double _);
            return s.Trim().Length == 0 || double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) && double.IsFinite(d);
        }

        /// <summary>Has our order of this name a number called so (AgentChannel.HasNumber, which the war room can't reach)? Gifts, wages and a boost have no file in the library.</summary>
        private static bool HasNumber(string verb, string name) => (verb ?? "").Trim().ToLowerInvariant() switch
        {
            "gift" => name is "amount" or "keep",
            "grain" => name is "amount" or "keep_days",
            "wages" => name == "cap",
            "boost" => name == "cohesion",
            "adjust" => Tools.Library.All.Values.Any(d => d.Settings.ContainsKey(name)),
            _ => Tools.Library.Get(verb)?.Settings.ContainsKey(name) == true
        };

        private static string Verb(JsonObject o) => MapView.S(o["do"] ?? o["order"] ?? o["verb"]);

        /// <summary>Can the game read this order (AgentChannel.WrongKind, without what bears on no map)? Its next ones are left out by themselves.</summary>
        private static bool Readable(JsonObject o)
        {
            if (string.IsNullOrWhiteSpace(Verb(o))) return false;
            foreach (string k in new[] { "why", "poke", "lord" }) if (o[k] is JsonArray or JsonObject) return false;
            if (o["poke"] is JsonValue p && !int.TryParse(p.ToString(), out _)) return false;
            foreach (string k in new[] { "at", "place", "target" }) if (o[k] is JsonObject || o[k] is JsonArray a && a.Count > 0 && a[0] is not JsonValue) return false;
            foreach (string k in new[] { "lords", "places" }) if (o[k] is JsonObject || o[k] is JsonValue && MapView.S(o[k]) == null || o[k] is JsonArray l && l.Any(x => x is JsonObject or JsonArray)) return false;
            // at the top only what our order of that name has a number for, since a remark may stand there too; the numbers of an order of the agent's own are the game's to look into
            string verb = Verb(o);
            if (o.Any(kv => HasNumber(verb, kv.Key) && !IsNumber(kv.Value))) return false;
            if (o["settings"] is JsonObject set) return set.All(kv => IsNumber(kv.Value));
            return o["settings"] is null or JsonArray { Count: 0 } || MapView.S(o["settings"]) is string none && none.Trim().Length == 0;
        }

        /// <summary>
        /// The decisions an answer's orders hold, one per what and where, two at most: an order that besieges, relieves, gathers an army or sets a siege ambush at a holding,
        /// or does so in its "then" after a first step, such as mustering, marching or waiting (war room 0.25.2: the agent gave its reliefs as "muster first, then relieve",
        /// which 0.25.0 did not catch). Every lord given the same decision is kept with it.
        /// </summary>
        internal static List<DecisionPick> DecisionPicks(JsonArray orders)
        {
            var picks = new List<DecisionPick>();
            // an order that can't be read is no pick: the game refuses it by itself (Dec 26; it took the whole answer along)
            foreach (JsonObject o in (orders ?? new JsonArray()).OfType<JsonObject>().Where(o => MapView.S(o["lord"]) != null && Readable(o)))
            {
                string lord = MapView.S(o["lord"]);
                JsonObject step = o;
                for (int depth = 0; step != null && depth < 6; depth++)
                {
                    if (depth > 0 && !Readable(step)) break;   // it will be left out, with what follows it
                    string verb = Verb(step).ToLowerInvariant();
                    if (DecisionVerbs.Contains(verb) && MapView.S((step["at"] ?? step["place"]) is JsonArray af && af.Count > 0 ? af[0] : step["at"] ?? step["place"]) is string at && at.Length > 0)
                    {
                        DecisionPick pick = picks.FirstOrDefault(x => x.Verb == verb && x.At == at);
                        if (pick == null)
                        {
                            pick = new DecisionPick { Verb = verb, At = at };
                            if (depth > 0) { pick.FirstDo = Verb(o); pick.FirstAt = o["at"] is JsonValue fv && fv.TryGetValue(out string fa) ? fa : null; }
                            picks.Add(pick);
                        }
                        if (lord != null && !pick.Lords.Contains(lord)) pick.Lords.Add(lord);
                        break;
                    }
                    step = step["then"] as JsonObject;
                }
            }
            return picks.Take(2).ToList();
        }

        /// <summary>
        /// Option 3: an answer that besieges, relieves or gathers an army at a holding (at once, or after a first step such as a muster) gets the map of each such order (two at
        /// most) before its orders go out, and the agent answers again: the same orders or changed ones. Its second answer's orders go out, with whatever else the first held that
        /// the second left out. With several lords given the same decision, the strongest's way is drawn and the words name them all.
        /// </summary>
        private JsonObject DecisionCheck(JsonObject answer, int number, PokeMeta meta, string kind, CallResult r)
        {
            if (!_c.DecisionMaps || answer?["orders"] is not JsonArray orders) return answer;
            List<DecisionPick> picks = DecisionPicks(orders);
            if (picks.Count == 0) return answer;
            var images = new List<byte[]>();
            var words = new StringBuilder();
            try
            {
                string root = RouteTool.DefaultRoot();
                PokeMeta m = meta ?? ReadMeta(-1);
                JsonObject view = ViewFor(m?.Campaign ?? _mem.Campaign, m?.Realm ?? "", m?.LoadId ?? _mem.LoadId, m?.Hours ?? double.NaN, out _) ?? _lastView;
                MapFacts f = view == null ? null : MapShelf.Facts(view, root, Say);
                if (f == null) return answer;
                GameCalendar cal;
                try { cal = GameCalendar.From(JsonNode.Parse(ReadShared(Path.Combine(root, "live", "current.json")) ?? "{}")?["calendar"]); } catch (Exception) { cal = new GameCalendar(); }
                foreach (DecisionPick pick in picks)
                {
                    string at = pick.At, verb = pick.Verb;
                    var given = pick.Lords.Select(id => f.View.Own.FirstOrDefault(p => p.Lord == id || p.Id == id)).Where(p => p != null).Distinct().ToList();
                    MapParty lord = given.OrderByDescending(p => p.Strength).FirstOrDefault();
                    MapPlace target = f.View.PlaceOf(at);
                    if (lord == null || target == null) continue;
                    MapDecision d = null;
                    RouteTool.WithFinder(root, f.View.Map, finder => d = MapDecision.Work(f, finder, lord, target, verb, h => cal.When(h)));
                    if (d == null) continue;
                    MapMaker.Drawn drawn = MapMaker.Decision(f, d);
                    images.Add(drawn.Png);
                    words.AppendLine("MAP " + images.Count + ": " + drawn.Title);
                    if (given.Count > 1 || pick.After)
                    {
                        string first = pick.After ? ", after they " + (pick.FirstDo ?? "first step").Replace('_', ' ') + (pick.FirstAt != null ? " " + (f.Map.Places.FirstOrDefault(q => q.Id == pick.FirstAt)?.Name ?? pick.FirstAt) + " [" + pick.FirstAt + "]" : "") : "";
                        words.AppendLine("Given this order" + first + ": " + string.Join(", ", given.Select(g => g.Ref)) + " (" + given.Count + " of your lords, " + MapFacts.W(given.Sum(g => g.AllMen)) + " men, strength " + MapFacts.W(given.Sum(g => g.Strength)) + "); the map draws " + lord.Title + "'s way.");
                    }
                    words.AppendLine(drawn.Words.TrimEnd()).AppendLine();
                }
            }
            catch (Exception e) { Say("The decision map could not be drawn: " + e.GetType().Name + ": " + e.Message); return answer; }
            if (images.Count == 0) return answer;
            string prompt = "BEFORE YOUR ORDERS GO OUT (none of them has gone yet)\n\n" + words.ToString().TrimEnd()
                            + "\n\nThe map" + (images.Count > 1 ? "s" : "") + " above show" + (images.Count > 1 ? "" : "s") + " this from what your realm sees. Reply again with ONLY the JSON object of your answer: "
                            + "the same orders if they stand, or changed ones. Its orders are the ones that go out.";
            CallResult r2 = Converse(prompt, kind + "-decision", number, _c.ContinuousTimeoutSeconds, meta, out _, out _, images);
            r.Add(r2);
            JsonObject again = null;
            string problem = r2.Ok ? Extract(r2.Text, number, out again) : r2.Error;
            if (again == null)
            {
                Say("Decision maps (" + images.Count + "): the second answer could not be read (" + problem + "); the first answer's orders go out.");
                return answer;
            }
            // the second answer's orders; whatever else the first held that the second left out (its pages, watches, review hour) stays
            foreach (KeyValuePair<string, JsonNode> kv in answer.ToList())
                if (!again.ContainsKey(kv.Key)) again[kv.Key] = kv.Value?.DeepClone();
            string Sig(JsonObject a) => string.Join("|", (a["orders"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(o => MapView.S(o["lord"]) + " " + MapView.S(o["do"]) + " " + MapView.S(o["at"])));
            bool same = Sig(again) == Sig(answer);
            Say("Decision maps (" + images.Count + "): " + (same ? "the orders stand as they were." : "the orders changed: " + Sig(answer) + "  ->  " + Sig(again)));
            Log(new { at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), kind = "decision_maps", number, maps = images.Count, same, before = Sig(answer), after = Sig(again) });
            return again;
        }

        /// <summary>The instructions' "## Maps" for this call's settings: what it has, how to read it; nothing it has not. Null when no map is on.</summary>
        internal string MapsSection(bool routes)
        {
            bool tool = _c.MapTool && routes;
            if (!_c.MapsPages && !_c.DangerPage && !tool && !_c.DecisionMaps) return null;
            var sb = new StringBuilder("## Maps\n\n");
            if (_c.MapsPages) sb.AppendLine("Your files hold maps of your realm, drawn afresh at every wake from what your realm sees: files\\maps\\maps.md lists them (realm.png, the whole realm; front-1.png and on, one for each front). Open a picture with the Read tool to see it.\n");
            if (_c.DangerPage) sb.AppendLine("files\\danger.md gives the danger round your lords and armies in words: the enemy lords that could reach each within one and two days, and your help that could be there within a day.\n");
            if (tool) sb.AppendLine("show_map draws a map for you on asking: around one of your lords or armies, an enemy your realm knows, a town, castle or village, or the whole realm, at the size you ask, with the layers you ask for; or the way one of your lords would take to a town, castle or village, with every enemy lord your realm knows that could be there within 2, 4 and 8 days. The picture comes with its exact numbers in words.\n");
            if (_c.DecisionMaps) sb.AppendLine("When an answer of yours besieges, relieves or gathers an army at a holding, at once or after a first step such as a muster, you are shown the map of that order before any of the answer's orders go out: the lord's way there, and every enemy lord your realm knows that could be there within 2, 4 and 8 days. You then answer again, with the same orders or changed ones, and those go out.\n");
            sb.AppendLine(MapReading);
            return sb.ToString();
        }

        /// <summary>How to read a map, in every "## Maps" (the lieutenant's too, war room 0.27.0).</summary>
        internal const string MapReading =
            "How to read a map: light ground is walkable; dark is mountain or cliff, with no way through; blue is river or lake, crossed only at bridges and fords. Brown lines are the walkable ways between towns and castles; a black ✕ marks the narrowest place on a way, with its width in map units; bridges and fords have their own marks; each carries its spot name (pX_Y), as the way answers use. "
            + "The numbers along the edges are the map's own coordinates. Yours are blue; enemy lords are triangles, hollow when last seen rather than in sight; the numbers are men. "
            + "Hours on the maps are near enough, by the walkable ground at each one's own pace with day and night averaged; the way answers give the exact hours.";

        /// <summary>
        /// War room 0.27.0: the lieutenant's "## Maps" when its calls offer show_map (warroom.txt map_tool = on): what it can draw and how to read it. It has no shelf of files
        /// and its answers are never held back for a map, so the realm agents' other map settings do not apply to it. Null when the call has no map question.
        /// </summary>
        internal static string LieutenantMapsSection(bool mapTool) => !mapTool ? null :
            "## Maps\n\n"
            + "show_map draws a map for you on asking, from what your ruler's realm sees: around one of the ruler's lords or armies, an enemy the realm knows, a town, castle or village, or the whole realm (\"realm\"), "
            + "at the size you ask, with the layers you ask for (danger, reach, trails); or the way one of the ruler's lords would take to a town, castle or village, with every enemy lord the realm knows that could be there within 2, 4 and 8 days. "
            + "The picture comes with its exact numbers in words. Use it when you plan a march, a siege, a relief or a defence, when you weigh where the enemy could strike, and when your ruler asks about a part of the map; "
            + "tell your ruler what you see in it in words, since your window shows no pictures.\n\n" + MapReading + "\n";
    }
}
