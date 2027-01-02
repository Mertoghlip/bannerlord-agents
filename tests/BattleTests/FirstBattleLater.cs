using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents.Battle;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.Common;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BattleTests
{
    /// <summary>
    /// What the contracts battle-first-battle (3, 6, 8, 10, 11) and battle-my-sieges (6, 8) gained afterwards, as far as the battle room shows or reads it: that nobody more comes, metres
    /// inside a castle, a picture with many places, engines placed before a siege, and recordings of older versions. From the contracts and entries alone, as the rest.
    /// </summary>
    internal static partial class FirstBattleChecks
    {
        private static void Later()
        {
            Program.Part("battle-my-sieges.only-some: nobody more comes", NobodyMore);
            Program.Part("battle-siege.metres-inside: what is taught", MetresTaught);
            Program.Part("battle-siege.metres-inside: what is told", MetresTold);
            Program.Part("contract: how high a place lies", Heights);
            Program.Part("battle-picture.many-places: the pictures", ManyPlaces);
            Program.Part("battle-picture.many-places: what the agent gets", ManyPlacesInTheRoom);
            Program.Part("battle-my-sieges.engines-before: the places", EnginePlaces);
            Program.Part("battle-my-sieges.engines-before: the answer", EnginesInAnAnswer);
            Program.Part("battle-my-sieges.engines-before: what is taught", EnginesTaught);
            Program.Part("contract: older recordings, side by side", RecordingsSideBySide);
        }

        /// <summary>The siege with all its numbers, as either side's wake.</summary>
        private static JObject SiegeOf(string side, int n, bool fight = true)
        {
            JObject w = Siege();
            w["n"] = n;
            w["changes"] = new JArray();
            if (n > 1) w["kind"] = "event";
            if (side == "enemy") return w;
            w["kind"] = "words"; w["asks"] = "answer"; w["said"] = "what do you see"; w["level"] = "orders"; w["fight"] = fight; w["given"] = new JArray("archers", "infantry");
            return w;
        }

        // ---------------------------------------------------------------- nobody more comes

        private static void NobodyMore()
        {
            string[] lines = { "archers: only 14 of its 191 men got to its place, nobody more comes; there is ground for 60", "infantry: only 9 of its 367 men got to its place, nobody more comes" };
            JObject W(string side, int n)
            {
                JObject w = SiegeOf(side, n), archers = (JObject)w["moment"]["own"][1], infantry = (JObject)w["moment"]["own"][0];
                w["changes"] = new JArray(lines);
                archers["there"] = 14; archers["room"] = 60; archers["arrived"] = false; archers["no_more"] = true;
                infantry["there"] = 9; infantry["arrived"] = false; infantry["no_more"] = true;
                return w;
            }
            foreach (string side in new[] { "enemy", "lieutenant" })
                using (var t = new Talking(side))
                {
                    // a talk that begins in the middle of a battle has nothing to compare with: my lieutenant hears of changes from its second message on
                    if (side == "lieutenant") t.Ask(SiegeOf(side, 1));
                    string message = t.Ask(W(side, side == "lieutenant" ? 2 : 1)), whose = side == "enemy" ? "the agent" : "my lieutenant";
                    Check(lines.All(l => message.Split('\n').Count(x => x.Trim() == "- " + l) == 1), "battle-my-sieges.only-some: " + whose + " is told in the contract's words, each line once, that nobody more comes and for how many there is ground (" + Short(Line(message, null, "nobody more")) + ")");
                    Table own = Table.Of(message, Own);
                    Check(own?.Cell("archers", "at its place") == "14 of 191, ground for 60" && own.Cell("infantry", "at its place") == "9 of 367", "contract: the table still gives the numbers of " + whose + "'s men there (" + (own?.Cell("archers", "at its place") ?? "no such column") + " / " + (own?.Cell("infantry", "at its place") ?? "no such column") + ")");
                    string raw = Regex.Match(message, @"no_more|NoMore|\b[Tt]rue\b|\b[Ff]alse\b|has arrived").Value;
                    Check(raw.Length == 0, "contract: and nothing of how the file writes it, nor that they have arrived, " + whose + " (" + (raw.Length == 0 ? "none" : raw) + ")");
                }
            // told in a wake that got no answer: the next one brings it
            using (var t = new Talking("enemy"))
            {
                t.Ask(SiegeOf("enemy", 1));
                t.Fails = 1;
                t.Slow = true;
                t.Ask(W("enemy", 2));
                JObject next = SiegeOf("enemy", 3);
                string message = t.Ask(next), after = t.Ask(SiegeOf("enemy", 4));
                Check(lines.All(message.Contains) && !lines.Any(after.Contains), "battle-my-sieges.only-some: it is told once, so when that wake got no answer the next one tells it, and no later one (" + Short(Line(message, null, "nobody more")) + ")");
            }
        }

        // ---------------------------------------------------------------- metres inside a castle

        private static void MetresTaught()
        {
            foreach ((string whose, string text) in new[] { ("the agent", Role.Enemy.Instructions("English")), ("my lieutenant", Role.For("lieutenant").Instructions("English")) })
            {
                string[] all = Sentences(text).ToArray();
                IEnumerable<string> pairs = all.Zip(all.Skip(1), (a, b) => a + " " + b);
                string One(params string[] words) => all.Concat(pairs).Where(s => words.All(w => Regex.IsMatch(s, w, RegexOptions.IgnoreCase))).OrderBy(s => s.Length).FirstOrDefault();
                string old = Regex.Match(text, @"[^.;]*metres are only for the open ground[^.;]*|[^.;]*[Oo]nly for the open ground outside[^.;]*").Value;
                Check(old.Length == 0, "battle-siege.metres-inside: " + whose + " is no longer told that metres are only for the open ground outside (" + (old.Length == 0 ? "not said" : old.Trim()) + ")");
                string ground = One(@"\bmetres\b", @"\bground\b|\byard\b", @"\b(inside|castle|yard)\b", @"\bwalls?\b", @"\b(never|not|no)\b");
                Check(ground != null, "battle-siege.metres-inside: " + whose + " is told that metres inside a castle mean the ground, and never the top of a wall (" + (ground ?? "not found") + ")");
                string near = One(@"\b15 m\b", @"\bnearest\b", @"\btold\b");
                Check(near != null, "contract: " + whose + " is told that the nearest ground within 15 m is taken where men can't stand, and that it hears of it (" + (near ?? "not found") + ")");
                string name = One(@"\bwall\b", @"\bnam(e|ed|es)\b", @"\b(place|post|spot|side)\b", @"\bcastle\b|\bwalls\b|\bwall\b");
                Check(name != null, "battle-siege.metres-inside: " + whose + " is told that a place on a wall is named (" + (name ?? "not found") + ")");
            }
        }

        private static void MetresTold()
        {
            // the first line stands in the contract; how the other is worded is the module's
            string[] lines = { "infantry: go to [140, 3]: nobody can stand on the ground at [140, 3] or near it; a place on a wall is named, not given in metres", "archers: go to [121, 44]: nobody can stand there, so it goes to the nearest ground, [117, 39]" };
            foreach (string side in new[] { "enemy", "lieutenant" })
                using (var t = new Talking(side))
                {
                    string whose = side == "enemy" ? "the agent" : "my lieutenant";
                    t.Reply = m => m.Contains("session after it") ? "{\"notes\": \"N\", \"summary\": \"S\"}" : "{\"wake\": 1, \"say\": \"yes\", \"orders\": [{\"formation\": \"infantry\", \"do\": \"go\", \"at\": [140, 3], \"why\": \"to hold\"}, {\"formation\": \"archers\", \"do\": \"go\", \"at\": [121, 44], \"why\": \"to shoot\"}]}";
                    t.Ask(SiegeOf(side, 1));
                    JObject w = SiegeOf(side, 2);
                    w["last"] = new JArray(lines);
                    string message = t.Ask(w), told = Part(message, side == "enemy" ? "WHAT BECAME OF YOUR LAST ANSWER" : "WHAT BECAME OF YOUR ORDERS SINCE YOUR LAST MESSAGE") ?? "";
                    Check(lines.All(l => told.Split('\n').Contains("- " + l)), "battle-siege.metres-inside: " + whose + " is told word for word where men couldn't stand and which ground was taken instead (" + Short(told.Length == 0 ? "nothing" : told) + ")");
                    t.End("they won");
                    // without what is folded away, for the whole message lies there too
                    string page = Review.Write(t.Folder, out _) is string path ? System.Net.WebUtility.HtmlDecode(Regex.Replace(File.ReadAllText(path), "(?s)<details.*?</details>", "")) : "";
                    Check(lines.All(page.Contains), "battle-lieutenant.afterwards: and I can read it on the page about " + whose + ", beside the order it belongs to (" + lines.Count(page.Contains) + " of 2 lines)");
                    if (side != "enemy") continue;
                    string session = t.Messages.LastOrDefault(m => m.Contains("session after it")) ?? "";
                    Check(lines.All(session.Contains), "battle-after.look-back: and the agent when it looks back (" + Short(Line(session, "YOUR ORDERS AND WHAT BECAME OF THEM", "Wake 1")) + ")");
                }
        }

        // ---------------------------------------------------------------- how high a place lies

        private static void Heights()
        {
            JObject Siege(int n, bool siege, params JObject[] more)
            {
                JObject w = SiegeOf("enemy", n);
                w["ground"]["siege"] = siege; w["about"]["siege"] = siege;
                foreach (JObject t in w["ground"]["things"]) if ((string)t["kind"] == "gate") t["z"] = 233; else if ((string)t["kind"] == "wall") t["z"] = 244;
                foreach (JObject m in more) ((JArray)w["ground"]["things"]).Add(m.DeepClone());
                if (!siege) foreach (JToken t in w["ground"]["things"].Where(t => (string)t["kind"] != "place").ToList()) t.Remove();
                return w;
            }
            JObject low = Place("low place", 11), high = Place("high place", 12), unknown = Place("some place", 13);
            low["z"] = 231; high["z"] = 249; unknown.Remove("z");
            using var t = new Talking("enemy");
            string one = t.Ask(Siege(1, true, low, unknown)), two = t.Ask(Siege(2, true, low, unknown, high));
            string Cell(string m, string heading, string name) => Table.Of(m, heading)?.Cell(name, "height, m");
            Check(Cell(one, Named, "low place") == "231" && Cell(two, Since, "high place") == "249", "battle-siege.place-facts: with each named place its height is told, also with one found later (" + (Cell(one, Named, "low place") ?? "no such column") + " / " + (Cell(two, Since, "high place") ?? "no such column") + ")");
            Check(Cell(one, Castle, "outer gate") == "233" && Cell(one, Castle, "right wall") == "244", "contract: and of gates and walls in the castle's table (" + (Cell(one, Castle, "outer gate") ?? "no such column") + " / " + (Cell(one, Castle, "right wall") ?? "no such column") + ")");
            Check(Cell(one, Named, "low place") != null && Regex.IsMatch(Cell(one, Named, "some place") ?? "", "^[-?]?$"), "contract: of a place whose height isn't known nothing is told (" + (Cell(one, Named, "some place") ?? "no such column") + ")");
            using var open = new Talking("enemy");
            string field = open.Ask(Siege(1, false, low));
            Check(Table.Of(field, Named)?.Row("low place") != null && !field.Contains("height, m"), "contract: in a siege only");
        }

        // ---------------------------------------------------------------- pictures with many places

        /// <summary>So many places in the castle, on a grid apart from each other, a gate, a wall and an engine beside them; how the places are called is handed in.</summary>
        private static JObject Stronghold(int places, Func<int, string> name, int posts = 0)
        {
            JObject g = Ground(null);
            g["siege"] = true;
            var things = new JArray(
                JObject.Parse("{\"name\": \"outer gate\", \"kind\": \"gate\", \"side\": \"middle\", \"state\": \"shut\", \"x\": 200.0, \"y\": 160.0, \"z\": 3.0, \"width\": 9.0, \"hp\": 0.83}"),
                JObject.Parse("{\"name\": \"right wall\", \"kind\": \"wall\", \"side\": \"right\", \"state\": \"breached\", \"x\": 200.0, \"y\": 90.0, \"z\": 3.0, \"width\": 12.0}"),
                JObject.Parse("{\"name\": \"catapult\", \"kind\": \"engine\", \"state\": \"the game chooses\", \"x\": 205.0, \"y\": 215.0, \"z\": 3.0, \"hp\": 0.74, \"shots\": 19}"));
            for (int i = 0; i < places; i++)
                things.Add(new JObject { ["name"] = name(i + 1), ["kind"] = i < places - posts ? "place" : "post", ["side"] = "right", ["x"] = 215.0 + i % 4 * 22, ["y"] = 80.0 + i / 4 * 32, ["z"] = 3.0, ["width"] = 6.0 });
            g["things"] = things;
            return g;
        }

        private static string Stretch(int i) => "wall stretch " + i;
        private static string Walk(int i) => "tower walk " + (char)('a' + i);

        /// <summary>The four pictures there can be: the whole field and the castle from closer by, each large and small.</summary>
        private static List<(string what, bool large, Picture p)> Drawn(JObject ground, string order = null)
        {
            JObject w = SiegeOf("enemy", 1);
            w["ground"] = ground;
            foreach (JObject r in w["moment"]["own"]) r["order"] = "holds its ground";
            if (order != null) w["moment"]["own"][0]["order"] = order;
            var b = new Battle(New("draw"));
            b.Take(1, w);
            JObject whole = b.Whole(w), moment = (JObject)w["moment"];
            var all = new List<(string, bool, Picture)>();
            foreach ((int side, string size, bool large) in new[] { (1008, "large", true), (672, "small", false) })
            {
                all.Add(("the " + size + " picture of the field", large, BattlePictures.Field(whole, moment, null, side)));
                all.Add(("the " + size + " picture of the castle", large, BattlePictures.Near(whole, moment, null, side)));
            }
            return all;
        }

        private static string[] Written(Picture p, IEnumerable<string> names) => p == null ? new string[0] : names.Where(n => p.Marks.Any(m => m.Text != null && Regex.IsMatch(m.Text, "(?<![\\w])" + Regex.Escape(n) + "(?![\\w])"))).ToArray();
        private static bool SamePicture(Picture a, Picture b) => a != null && b != null && Convert.ToBase64String(a.Png) == Convert.ToBase64String(b.Png);

        /// <summary>Whether a name is really drawn is asked of the picture itself: with another name in its place it is another picture, or it is the same.</summary>
        private static void ManyPlaces()
        {
            string[] stretches = Enumerable.Range(1, 13).Select(Stretch).ToArray(), others = { "outer gate", "right wall", "catapult" };
            // twelve: names in every picture, as before
            List<(string what, bool large, Picture p)> twelve = Drawn(Stronghold(12, Stretch));
            for (int k = 0; k < twelve.Count; k++)
            {
                int silent = Enumerable.Range(1, 12).Count(i => SamePicture(twelve[k].p, Drawn(Stronghold(12, n => n == i ? Walk(n) : Stretch(n)))[k].p));
                Check(silent == 0 && Written(twelve[k].p, stretches.Take(12)).Length == 12, "battle-picture.names-most: with 12 places each name stands in " + twelve[k].what + " (" + (12 - silent) + " of 12 drawn)");
            }

            // thirteen: names in the large picture of the castle alone
            List<(string what, bool large, Picture p)> many = Drawn(Stronghold(13, Stretch)), renamed = Drawn(Stronghold(13, Walk));
            for (int k = 0; k < many.Count; k++)
            {
                (string what, bool large, Picture p) = many[k];
                bool named = large && what.Contains("castle"), same = SamePicture(p, renamed[k].p);
                Check(p != null && same != named, "battle-picture.many-places: with 13 places " + what + (named ? " shows their names" : " shows none of their names") + " (with other names it is " + (same ? "the same picture" : "another picture") + ")");
                int points = p == null ? 0 : Stronghold(13, Stretch)["things"].Skip(3).Count(t => { double[] at = p.ToPicture((double)t["x"] - 60, 160 - (double)t["y"]); return p.Marks.Any(m => m.Kind == "place" && Math.Abs(m.X - at[0]) < 1 && Math.Abs(m.Y - at[1]) < 1); });
                Check(points == 13, "battle-picture.many-places: each place is still marked where it lies, in " + what + " (" + points + " of 13)");
                Check(Written(p, others).Length == 3, "battle-picture.names-same: gates, walls and engines keep their names, in " + what + " (missing: " + Words(others.Except(Written(p, others))) + ")");
                if (!named) Check(Written(p, stretches).Length == 0, "contract: and its marks don't say that names are written there, in " + what + " (" + Written(p, stretches).Length + " names)");
            }

            // what an order in force names is written on, that one alone; "wall stretch 1" isn't meant by "wall stretch 12"
            foreach ((string order, int[] named) in new[] { ("go to wall stretch 12", new[] { 12 }), ("shoots from Wall Stretch 5, facing the enemy", new[] { 5 }), ("go to wall stretch 3, then hold wall stretch 13", new[] { 3, 13 }) })
            {
                List<(string what, bool large, Picture p)> ordered = Drawn(Stronghold(13, Stretch), order), rest = Drawn(Stronghold(13, n => named.Contains(n) ? Stretch(n) : Walk(n)), order);
                for (int k = 0; k < many.Count; k++)
                {
                    (string what, bool large, Picture p) = ordered[k];
                    if (large && what.Contains("castle")) continue;
                    // the same order, but one of the places it names is called something else: its name is gone from the picture
                    int[] missing = named.Where(i => SamePicture(p, Drawn(Stronghold(13, n => n == i ? Walk(n) : Stretch(n)), order)[k].p)).ToArray();
                    Check(missing.Length == 0 && SamePicture(p, rest[k].p), "battle-picture.many-places: with the order \"" + order + "\" the name of what it goes to is written, and no other, in " + what + " (not written: " + Words(missing.Select(Stretch)) + "; others: " + (SamePicture(p, rest[k].p) ? "none" : "some") + ")");
                }
            }
        }

        /// <summary>The pictures as they go out with a wake: two rooms whose castles differ only in the places' names.</summary>
        private static void ManyPlacesInTheRoom()
        {
            int Side(byte[] png) => (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
            foreach ((string side, int large, int small) in new[] { ("enemy", 1008, 672), ("enemy", 504, 336), ("lieutenant", 1008, 672) })
            {
                byte[][][] Get(Func<int, string> name)
                {
                    using var t = new Talking(side);
                    File.WriteAllText(Path.Combine(t.Dir, Settings.FileName), "small_picture = " + small + "\nlarge_picture = " + large + "\n");
                    t.Start();
                    for (int n = 1; n <= 2; n++)
                    {
                        JObject w = SiegeOf(side, n);
                        w["ground"] = Stronghold(13, name);
                        foreach (JObject r in w["moment"]["own"]) r["order"] = "holds its ground";
                        t.Ask(w);
                    }
                    return new[] { 1, 2 }.Select(n => Directory.GetFiles(Path.Combine(t.Folder, "talk"), n.ToString("000") + "-picture*.png").OrderBy(f => f.Length).Select(File.ReadAllBytes).ToArray()).ToArray();
                }
                byte[][][] a = Get(Stretch), b = Get(Walk);
                string whose = side == "enemy" ? "the agent" : "my lieutenant";
                string Sizes(byte[][] all) => Words(all.Select(x => Side(x) + " points"));
                // my lieutenant's first message comes with the small pictures: whether it shall get the large ones stands nowhere
                if (side == "enemy")
                {
                    int[] named = a[0].Zip(b[0], (x, y) => x.SequenceEqual(y) ? 0 : Side(x)).Where(s => s > 0).ToArray();
                    Check(a[0].Length == b[0].Length && named.Length == 1 && named[0] == large, "battle-picture.many-places: when the fight begins " + whose + " gets one picture with the places' names, a large one, also when large is " + large + " points (pictures: " + Sizes(a[0]) + "; with names: " + Words(named.Select(s => s.ToString())) + ")");
                }
                Check(a[1].Length > 0 && a[1].Length == b[1].Length && a[1].Zip(b[1], (x, y) => x.SequenceEqual(y)).All(s => s), "battle-picture.many-places: with a later wake " + whose + " gets none with them (" + Sizes(a[1]) + ")");
            }
            // asked for, it is the whole picture again
            string[] Shown(Func<int, string> name)
            {
                using var r = new Real(Elsewhere(), Step(1, Tool("show_field", "{}")));
                File.WriteAllText(Path.Combine(r.Dir, "battle", Settings.FileName), File.ReadAllText(Path.Combine(r.Dir, "battle", Settings.FileName)).Replace("336", "672").Replace("504", "1008"));
                r.Start();
                JObject w = SiegeOf("enemy", 1);
                w["ground"] = Stronghold(13, name);
                foreach (JObject x in w["moment"]["own"]) x["order"] = "holds its ground";
                r.Ask(1, w);
                return Js.Rows(r.Calls.FirstOrDefault()?["used"]).SelectMany(u => Js.Lines(u["pictures"])).ToArray();
            }
            string[] c = Shown(Stretch), d = Shown(Walk);
            string[] with = c.Zip(d, (x, y) => x == y ? null : x.Split(' ')[0]).Where(x => x != null).ToArray();
            Check(c.Length > 0 && c.Length == d.Length && with.Length == 1 && with[0] == "1008", "battle-picture.many-places: and when the agent asks for the whole field one of the pictures, a large one, has the names (" + Words(c.Select(x => x.Split(' ')[0] + " points")) + "; with names: " + Words(with) + ")");
        }

        // ---------------------------------------------------------------- engines before a siege

        private static JObject EnginePlace(int k, string side, string state, string says) => new JObject { ["name"] = "engine place " + k, ["kind"] = "engine place", ["side"] = side, ["state"] = state, ["says"] = says, ["x"] = 140.0 + k * 10, ["y"] = 100.0 + k * 20, ["z"] = 2.0 };

        /// <summary>My words while I place my men before a siege, or once it has begun.</summary>
        private static JObject Placing(int n, bool fight, params JObject[] engines)
        {
            JObject g = Ground(null);
            g["siege"] = true;
            g["things"] = new JArray(new[] { JObject.Parse("{\"name\": \"outer gate\", \"kind\": \"gate\", \"side\": \"left\", \"state\": \"shut\", \"x\": 250.0, \"y\": 230.0, \"z\": 3.0, \"width\": 9.0}") }.Concat(engines.Select(e => (JObject)e.DeepClone())));
            JObject w = Mine(n, g);
            w["about"]["siege"] = true; w["about"]["side"] = "attacker"; w["fight"] = fight;
            return w;
        }

        private static void EnginePlaces()
        {
            JObject[] before = { EnginePlace(1, "left", "empty: ladders are used on this side", "takes siege tower (2 left)"), EnginePlace(2, "right", "siege tower", "takes siege tower (2 left)"), EnginePlace(3, null, "empty", "takes ballista (1 left), catapult (3 left)") };
            JObject[] later = { EnginePlace(1, "left", "siege tower", "takes siege tower (1 left)"), before[1], before[2] };
            string Row(string message, JObject e) => message.Split('\n').FirstOrDefault(l => l.StartsWith((string)e["name"] + " | "));
            string Lacks(string message, JObject e)
            {
                string row = Row(message, e);
                if (row == null) return (string)e["name"] + ": no row";
                string[] cells = row.Split(new[] { " | " }, StringSplitOptions.None).Select(c => c.Trim()).ToArray();
                string[] missing = new[] { (string)e["side"], (string)e["state"], (string)e["says"], Js.At(new[] { (double)e["x"] - 60, 160 - (double)e["y"] }) }.Where(v => v != null && !cells.Contains(v)).ToArray();
                return missing.Length == 0 && !row.Contains("null") ? null : (string)e["name"] + " lacks " + string.Join(", ", missing) + ": " + row;
            }
            using var t = new Talking("lieutenant");
            string one = t.Ask(Placing(1, false, before)), two = t.Ask(Placing(2, false, later)), three = t.Ask(Placing(3, true)), four = t.Ask(Placing(4, true));
            Check(before.All(e => Lacks(one, e) == null), "battle-my-sieges.engines-before: while I place my men my lieutenant is told each place for an engine, with its side, what stands there and what it takes (" + Words(before.Select(e => Lacks(one, e)).Where(l => l != null)) + ")");
            Check(before.All(e => Rows(one, (string)e["name"]) == 1), "contract: each once");
            Check(later.Where((e, i) => i == 0).All(e => Lacks(two, e) == null), "battle-my-sieges.engines-before: and with my next words as it is then: where a tower was put one stands now, and one fewer is left (" + (Lacks(two, later[0]) ?? "as it should") + ")");
            Check(Row(one, before[0]) != null && !Regex.IsMatch(three + four, @"engine place|takes siege tower"), "contract: once the siege has begun no engine can be placed any more, and it is told of no such place (" + Short(Line(three + "\n" + four, null, "engine place")) + ")");
            // a conversation that begins in between
            using var anew = new Talking("lieutenant");
            anew.Tokens = 190000;
            anew.Ask(Placing(1, false, before));
            anew.Tokens = 5000;
            string begun = anew.Ask(Placing(2, false, later));
            Check(later.All(e => Lacks(begun, e) == null && Rows(begun, (string)e["name"]) == 1), "battle-my-sieges.engines-before: a conversation begun anew is told them all as they are then (" + Words(later.Select(e => Lacks(begun, e)).Where(l => l != null)) + ")");
        }

        private static void EnginesInAnAnswer()
        {
            string Json(string place) => "{\"wake\": 1, \"say\": \"yes\", \"place\": [" + place + "]}";
            JObject[] Places(BattleAnswer a) => a.Place.Select(p => JObject.FromObject(p)).ToArray();
            const string good = "{\"formation\": \"infantry\", \"at\": [40, 5]}";
            Role mine = Role.For("lieutenant");
            foreach (string engine in new[] { "ram", "siege tower", "ballista", "fire ballista", "catapult", "fire catapult", "trebuchet", "none" })
            {
                BattleAnswer a = mine.Read(Json("{\"machine\": \"" + engine + "\", \"at\": \"engine place 2\"}"));
                JObject p = Places(a).FirstOrDefault();
                Check(a.Faults.Count == 0 && Places(a).Length == 1 && Js.Str(p["Machine"]) == engine && Js.Str(p["Formation"]) == null && p.ToString().Contains("engine place 2"), "contract: my lieutenant's answer can put \"" + engine + "\" at a place for engines (" + (p == null ? "nothing read" : "machine " + (Js.Str(p["Machine"]) ?? "null") + ", formation " + (Js.Str(p["Formation"]) ?? "null")) + "; " + Words(a.Faults) + ")");
            }
            foreach ((string what, string bad, string word) in new[] { ("an entry with both a formation and a machine", "{\"formation\": \"archers\", \"machine\": \"ram\", \"at\": \"engine place 2\"}", "machine|formation|both"), ("an engine without a place", "{\"machine\": \"ram\"}", "ram|\\bat\\b|place") })
            {
                BattleAnswer a = mine.Read(Json(bad + ", " + good));
                JObject[] p = Places(a);
                Check(a.Faults.Any(f => Regex.IsMatch(f, word, RegexOptions.IgnoreCase)) && p.Length == 1 && Js.Str(p[0]["Formation"]) == "infantry" && Js.Str(p[0]["Machine"]) == null, "contract: " + what + " is a fault, and nothing of it is carried out, while the rest of the answer is (" + p.Length + " places; " + Words(a.Faults) + ")");
            }
            BattleAnswer theirs = Role.Enemy.Read(Json("{\"machine\": \"ram\", \"at\": \"engine place 2\"}, " + good));
            Check(theirs.Faults.Count > 0 && Places(theirs).Length == 1 && Js.Str(Places(theirs)[0]["Formation"]) == "infantry", "contract: from the enemy's agent an entry with a machine is refused, and the rest of its answer stands (" + Places(theirs).Length + " places; " + Words(theirs.Faults) + ")");

            // through the room: the module gets it as it was written, and I can read it afterwards
            using var t = new Talking("lieutenant");
            string said = Json("{\"machine\": \"siege tower\", \"at\": \"engine place 1\"}, " + good);
            t.Reply = m => said;
            t.Ask(Placing(1, false, EnginePlace(1, "left", "empty", "takes siege tower (2 left)")));
            JObject file = Js.ReadFile(Path.Combine(t.Folder, "answer-001.json"), out _);
            Check(Js.Yes(file?["ok"]) && JToken.DeepEquals(file["answer"], JObject.Parse(said)), "contract: the module gets the answer as it was written");
            t.End("you won");
            string page = Review.Write(t.Folder, out string fault) is string path ? System.Net.WebUtility.HtmlDecode(File.ReadAllText(path)) : fault;
            string listed = Regex.Match(page ?? "", @"(?s)<ul class=""orders"">.*?</ul>").Value;
            Check(listed.Contains("siege tower") && listed.Contains("engine place 1") && !page.Contains("Not understood") && !listed.Contains("null"), "battle-lieutenant.afterwards: the page after the battle says in words which engine it put where (" + Short(Regex.Replace(listed, "<[^>]+>", " ").Trim()) + ")");
        }

        private static void EnginesTaught()
        {
            string mine = Role.For("lieutenant").Instructions("English"), enemy = Role.Enemy.Instructions("English");
            // which engines there are at a place, its row says; how to take one away stands nowhere else
            Check(mine.Contains("\"machine\"") && mine.Contains("\"none\"") && mine.Contains("engine place"), "battle-my-sieges.engines-before: my lieutenant is taught how to place an engine, and with \"none\" how to take one away (" + (mine.Contains("\"machine\"") ? "" : "no \"machine\"; ") + (mine.Contains("\"none\"") ? "" : "no \"none\"; ") + Short(Line(mine, null, "\"machine\"")) + ")");
            string when = Sentences(mine).FirstOrDefault(s => Regex.IsMatch(s, @"engine", RegexOptions.IgnoreCase) && Regex.IsMatch(s, @"\bbefore\b|\bwhile I place\b|\bplacing\b", RegexOptions.IgnoreCase) && Regex.IsMatch(s, @"siege|storm|fight|place my men|placing", RegexOptions.IgnoreCase));
            Check(when != null, "battle-my-sieges.engines-before: and that it can be done only before the siege (" + (when ?? "not found") + ")");
            Check(!enemy.Contains("\"machine\"") && !enemy.Contains("engine place"), "contract: the enemy's agent, from which it is refused, isn't taught it");
        }

        // ---------------------------------------------------------------- recordings of older versions

        /// <summary>The same made-up battle as recorders of four versions wrote it: every tool of the room tells the same of it, and nothing of what the older ones don't hold.</summary>
        private static void RecordingsSideBySide()
        {
            var pages = new Dictionary<int, string>();
            var pictures = new Dictionary<int, string>();
            var sessions = new Dictionary<int, string>();
            var reviews = new Dictionary<int, string>();
            var fights = new Dictionary<int, string>();
            foreach (int version in new[] { 2, 3, 4, 5 })
            {
                string rec = Recorded(version), dir = New("side");
                foreach (string kind in new[] { "event", "field" })
                {
                    (int code, string said) = Exe(dir, dir, "page", "--recording", rec, "--t", "29.5", "--kind", kind, "--out", Path.Combine(dir, kind));
                    string page = Js.ReadText(Path.Combine(dir, kind, "page.txt"));
                    Check(code == 0 && page != null && !Regex.IsMatch(said, "Exception|   at "), "contract: a " + kind + " message is made from a recording of version " + version + " (" + code + "; " + Short(said) + ")");
                    if (kind == "field") { fights[version] = page ?? "none"; continue; }
                    pages[version] = page ?? "none";
                    pictures[version] = File.Exists(Path.Combine(dir, kind, "field.png")) ? Convert.ToBase64String(File.ReadAllBytes(Path.Combine(dir, kind, "field.png"))) : "none";
                }
                using var t = new Talking("enemy");
                t.Ask(Wake(1, "fight", Ground(null)));
                t.End("they won", rec);
                sessions[version] = Part(t.Messages.Last(), "LOSSES, AND WHO STRUCK THEM DOWN") ?? "none";
                string path = Review.Write(t.Folder, out string fault);
                reviews[version] = path == null ? fault : Regex.Replace(File.ReadAllText(path), @"Answered in [\d.]+ s|rec\d-\d+", "");
            }
            // a column the newer version doesn't know more of says the same
            foreach (int version in new[] { 2, 3, 4 })
            {
                var differs = new List<string>();
                foreach (string heading in new[] { Own, Theirs })
                {
                    Table old = Table.Of(pages[version], heading), now = Table.Of(pages[5], heading);
                    if (old == null || now == null) { differs.Add(heading + " is missing"); continue; }
                    foreach (string[] row in old.Rows)
                        foreach (string head in old.Heads.Where(h => h != "stands on" && h != "on the wall"))      // with the men's height a newer one can say more of these
                            if (old.Cell(row[0], head) != now.Cell(row[0], head)) differs.Add(row[0] + ", " + head + ": " + old.Cell(row[0], head) + " / " + now.Cell(row[0], head));
                }
                Check(differs.Count == 0, "contract: a recording of version " + version + " gives the same tables as one of version 5 (" + Words(differs) + ")");
                Check(!Regex.IsMatch(pages[version] + fights[version], @"\bnull\b|\bNaN\b|(?<![\w.])-1 (m|of|men)\b|fallen so far.*-1|\b0 of \d+"), "contract: and what it lacks is left out, version " + version + " (" + Short(Regex.Match(pages[version] + fights[version], @".*(\bnull\b|\bNaN\b|(?<![\w.])-1 (m|of|men)\b|\b0 of \d+).*").Value) + ")");
                Check(pictures[version].Length > 1000 && pictures[version] == pictures[5], "contract: and the same picture, version " + version);
                Check(reviews[version] == reviews[5], "contract: and the same page after the battle, version " + version);
            }
            Check(sessions[2].Contains("80") && sessions[3] == sessions[5] && sessions[4] == sessions[5], "battle-after.look-back: and the same losses in the session's message, also from version 2, which doesn't know who struck (" + Short(sessions[2]) + ")");
        }
    }
}
