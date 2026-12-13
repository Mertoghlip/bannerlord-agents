using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using BannerlordAgents.Routes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// War room 0.25.0 (docs/MAPS.md, option 2): "show me the map", served beside "ask the way" from the same view file (the newest hour, asked afresh before each
    /// question), so it never shows more than the realm has seen. Its answer is one picture and the exact numbers in words.
    /// </summary>
    internal sealed partial class RouteTool
    {
        public const string MapName = "show_map";
        /// <summary>The map question is offered in this call (warroom.txt map_tool = on).</summary>
        public bool MapsOn;
        public int MapsAsked;

        internal static JsonObject MapDefinition() => new JsonObject
        {
            ["name"] = MapName,
            ["description"] = "Draws a map of part of the war from what your realm sees, as a picture, with its exact numbers in words. Either an area: around one of your lords "
                              + "or armies, an enemy your realm knows, or a holding (its id in [brackets]), or \"realm\" for the whole realm; at the size asked; with the layers asked. "
                              + "Or a march: march_lord's way to the holding march_to, and every enemy lord your realm knows that could be there within 2, 4 and 8 days. "
                              + "Every map shows the walkable ground, the ways between towns and castles, and their narrow passes, bridges and fords.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["around"] = new JsonObject { ["type"] = "string", ["description"] = "The id in [brackets] of a lord, army or holding, or \"realm\". Leave out with march_lord." },
                    ["size"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("close", "front", "wide"), ["description"] = "close: about 60 map units each way; front (the default): about 110; wide: about 200." },
                    ["layers"] = new JsonObject
                    {
                        ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("danger", "reach", "trails") },
                        ["description"] = "danger: each of your lords ringed by the enemy that could reach him within a day or two against the help that could be there within a day; "
                                          + "reach: shading where enemy lords could be within one and two days; trails: where enemies were seen going. Default: all three."
                    },
                    ["march_lord"] = new JsonObject { ["type"] = "string", ["description"] = "Optional: the id of one of your lords or armies, for a march map." },
                    ["march_to"] = new JsonObject { ["type"] = "string", ["description"] = "With march_lord: the id of the holding it would march to." }
                }
            }
        };

        /// <summary>One map question: the picture (or null) and its words.</summary>
        internal (string text, byte[] png) ShowMap(JsonObject args)
        {
            MapsAsked++;
            JsonObject view = ReadView();
            if (view == null) return ("Your realm's view is not ready yet; ask again in a moment.", null);
            MapFacts f = MapShelf.Facts(view, _root, null);
            if (f == null) return ("The map is not ready yet.", null);
            string around = Str(args["around"]), size = Str(args["size"]) ?? "front", ml = Str(args["march_lord"]), mt = Str(args["march_to"]);
            string Clean(string s) => s?.Trim().Trim('[', ']').Trim();
            ml = Clean(ml); mt = Clean(mt); around = Clean(around);
            MapMaker.Drawn d;
            if (!string.IsNullOrEmpty(ml))
            {
                MapParty lord = f.View.Own.FirstOrDefault(o => string.Equals(o.Lord, ml, StringComparison.OrdinalIgnoreCase) || string.Equals(o.Id, ml, StringComparison.OrdinalIgnoreCase));
                MapPlace target = f.View.Places.FirstOrDefault(p => string.Equals(p.Id, mt, StringComparison.OrdinalIgnoreCase));
                if (lord == null) return ("Your realm has no lord or army " + Show(ml) + ". Use an id in [brackets] from your pages.", null);
                if (target == null) return ("There is no town or castle " + Show(mt) + ". Use a holding's id in [brackets].", null);
                MapDecision dec = null;
                if (!WithFinder(_root, f.View.Map, finder => dec = MapDecision.Work(f, finder, lord, target, "march", h => Calendar().When(h)))) return ("The map is not ready yet.", null);
                d = MapMaker.Decision(f, dec);
                Log(new { at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"), campaign = _campaign, realm = _realm, poke = _poke, call = _call, map = "march", lord = ml, to = mt, tokens = d.Tokens });
                return (d.Words, d.Png);
            }
            float radius = size == "close" ? 60 : size == "wide" ? 200 : 110;
            var layers = new MapMaker.Layers { Danger = true, Reach = true, Trails = true };
            if (args["layers"] is JsonArray la && la.Count > 0)
            {
                var want = la.Select(Str).Where(s => s != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
                layers = new MapMaker.Layers { Danger = want.Contains("danger"), Reach = want.Contains("reach"), Trails = want.Contains("trails") };
            }
            if (string.IsNullOrEmpty(around) || around.Equals("realm", StringComparison.OrdinalIgnoreCase))
            {
                d = MapMaker.Overview(f);
                if (d == null) return ("Your realm holds no lands and leads no lords to draw.", null);
            }
            else
            {
                MapParty p = f.View.Own.Concat(f.View.Enemies).Concat(f.View.Allies)
                              .FirstOrDefault(o => string.Equals(o.Lord, around, StringComparison.OrdinalIgnoreCase) || string.Equals(o.Id, around, StringComparison.OrdinalIgnoreCase));
                MapPlace pl = p == null ? f.View.Places.FirstOrDefault(q => string.Equals(q.Id, around, StringComparison.OrdinalIgnoreCase)) : null;
                if (p == null && pl == null) return ("Your realm knows no lord, army or holding " + Show(around) + ". Use an id in [brackets] from your pages, or \"realm\".", null);
                d = MapMaker.Area(f, p?.X ?? pl.X, p?.Y ?? pl.Y, radius, p != null ? p.Title : pl.Name, layers);
            }
            var words = new StringBuilder();
            words.AppendLine(d.Title + " (" + d.Width + "x" + d.Height + ").");
            if (layers.Danger)
            {
                var near = f.Danger.Where(z => (z.Level == "high" || z.Level == "some") && z.Lord.Inside == null).OrderByDescending(z => z.T48).Take(8).ToList();
                if (near.Count > 0)
                {
                    words.AppendLine("Your lords in the field with more enemy than help within a day or two:");
                    foreach (MapDanger z in near)
                        words.AppendLine("- " + z.Lord.Ref + " " + MapFacts.W(z.Lord.AllMen) + " men: enemy within a day " + MapFacts.W(z.T24) + ", within two days " + MapFacts.W(z.T48) + "; yours within a day " + MapFacts.W(z.H24)
                                         + (z.Threats.Count > 0 ? "; the soonest: " + string.Join(", ", z.Threats.Take(3).Select(t => t.who.Title + " (about " + Math.Round(t.hours) + " h)")) : "") + ".");
                }
            }
            words.AppendLine("Hours here are near enough, by the walkable ground at each one's own pace; ask the way for the exact hours.");
            Log(new { at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"), campaign = _campaign, realm = _realm, poke = _poke, call = _call, map = "area", around, size, tokens = d.Tokens });
            return (words.ToString(), d.Png);
        }

        private JsonObject MapAnswer(JsonObject args)
        {
            string text; byte[] png;
            try { (text, png) = ShowMap(args); }
            catch (Exception e) { (text, png) = ("The map could not be drawn (" + e.Message + ").", null); }
            var content = new JsonArray();
            if (png != null) content.Add(new JsonObject { ["type"] = "image", ["data"] = Convert.ToBase64String(png), ["mimeType"] = "image/png" });
            content.Add(new JsonObject { ["type"] = "text", ["text"] = text });
            return new JsonObject { ["content"] = content };
        }
    }
}
