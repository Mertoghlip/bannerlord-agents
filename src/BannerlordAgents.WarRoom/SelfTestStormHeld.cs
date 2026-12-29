using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// The war room's side of the unit storm-held (besiege.held-said, besiege.held-why; ontology/contracts/storm-held.md, "The war room"): an answer on a battle at a siege of ours repeats the siege's
        /// own clock from the report's line, up to the bracket with the besiegers' strength, and what the line says of a held storm goes with it. The line's wording is the game's side to choose, so the
        /// lines here say the hold in the rule's own sentence, in sentences after it, and without the rule's usual first words; nothing but that bracket marks where the clock ends.
        /// </summary>
        private static void StormHeldTests(string root)
        {
            string data = Path.Combine(root, "storm-held-data"), oldRoot = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldOverride = Room.RootOverride;
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            try
            {
                const string Head = "- Edoras [castle_e] (castle, Rohan), besieged by Thalion [lord_thal] (Misty Mountain Orcs) since Summer 9, 1087, 10:00 (72 hours): ", Camp = "preparations done; built: 1 ram",
                             Walls = ". The walls (walls level 1): both stretches whole; the besiegers' throwing engines: none; the defenders': none. The camp builds by the game's own strategy; the walls not down within 10 days. ",
                             Tail = " (besiegers 2,000 against defenders 260 times the walls' worth 2.0). A storm begun now would last about 40 hours: the besiegers would take it with about 700 of their 1,000 men left. Food lasts about 9 days (Summer 21, 1087, 16:00), then a tenth of the garrison falls wounded each day.";
                const string By = "the storm guard", Reason = "2 enemy lords could be there in time, Erkenbrand (4,000) in about 6 hours and Elfhelm (900) in about 14 hours, strength 4,900 against the camp's 2,000, and would turn the storm",
                             Ends = "it ends once no enemy who could come would turn it, or with storm_guard 0", Hour = "by the order's own rule it would be met about Summer 13, 1087, 02:00", Rule = "Your storm rule: storm once ready, 2 engines in place";
                string view = "{\"hours\":1000,\"map\":\"test\",\"own\":[{\"id\":\"p_thal\",\"lord\":\"lord_thal\",\"name\":\"Thalion\",\"x\":40,\"y\":25,\"men\":1000,\"strength\":2000,\"morale\":80,\"tactics\":100,\"pace\":4,\"doing\":\"besieging Edoras\"}],\"seen\":[],"
                              + "\"frontier\":[{\"id\":\"castle_e\",\"name\":\"Edoras\",\"kind\":\"castle\",\"faction_name\":\"Rohan\",\"garrison\":100,\"militia\":50,\"defence\":260,\"wall_level\":1,\"x\":40,\"y\":25}],"
                              + "\"holdings\":[{\"id\":\"castle_k\",\"name\":\"Orc Keep\",\"kind\":\"castle\",\"garrison\":20,\"militia\":0,\"defence\":30,\"wall_level\":1,\"x\":20,\"y\":29}]}";

                JsonObject BookOf(string line) => new JsonObject
                {
                    ["poke"] = 40, ["hours"] = 1000, ["date"] = "Summer 12, 1087, 16:00", ["realm"] = "orcs", ["realm_name"] = "Misty Mountain Orcs",
                    ["lists"] = new JsonObject
                    {
                        ["sieges"] = new JsonArray(new JsonObject { ["t"] = line, ["ids"] = new JsonArray("castle_e", "lord_thal") }),
                        ["lords"] = new JsonArray(new JsonObject { ["t"] = "- Thalion [lord_thal]: 1,000 men, strength 2,000; at Edoras; besieging Edoras.", ["ids"] = new JsonArray("lord_thal") }),
                        ["holdings"] = new JsonArray(new JsonObject { ["t"] = "- ENEMY Edoras [castle_e] (castle, Rohan): garrison 100, militia 50; under siege by Thalion (Misty Mountain Orcs).", ["ids"] = new JsonArray("castle_e") }),
                        ["enemies"] = new JsonArray(), ["orders"] = new JsonArray(), ["captives"] = new JsonArray(), ["realm"] = new JsonArray(), ["purse"] = new JsonArray(), ["allies"] = new JsonArray(), ["diplomacy"] = new JsonArray(), ["votes"] = new JsonArray()
                    },
                    ["pages"] = new JsonObject()
                };
                RouteTool Tool(string line, string id)
                {
                    Directory.CreateDirectory(data);
                    string file = Path.Combine(data, "book-" + id + ".json");
                    File.WriteAllText(file, BookOf(line).ToJsonString());
                    return MapTool(data, "storm-held", view, file);
                }

                // nothing holds the storm, or it is another realm's camp: as before, word for word
                int n = 0;
                foreach (string storm in new[]
                {
                    "Your storm rule: storm once the walls are down (against the player in person under the siege drill: and his engines silenced, four fire onagers in place); by it the camp storms now", "Your storm rule: do not storm; by it the camp storms not within 10 days",
                    "A storm could come from now; chance it comes within a day 40%, two days 70%, three 90%; by Summer 14, 1087, 03:00 more likely than not", "No storm is likely within 10 days", "At this strength the besiegers would not storm within 10 days"
                })
                {
                    string got = Tool(Head + Camp + Walls + storm + Tail, "free" + ++n).SiegeClockOf("castle_e");
                    Check(got == Camp + ". " + storm, "contract, the war room: a line that holds nothing is repeated as before (\"" + storm.Split(';', ':')[0] + " ...\"): " + (got ?? "nothing"));
                }

                foreach (var (how, storm, needs) in new[]
                {
                    ("in the rule's own sentence", Rule + "; the storm is held by " + By + ": " + Reason + "; " + Ends + "; " + Hour, new[] { Rule, By, Reason, Ends, Hour }),
                    ("in sentences of its own after the rule's", Rule + ". The storm is held by " + By + ": " + Reason + ". " + char.ToUpperInvariant(Ends[0]) + Ends.Substring(1) + ". " + char.ToUpperInvariant(Hour[0]) + Hour.Substring(1), new[] { Rule, By, Reason, Ends, Hour }),
                    ("without the rule's usual words, as with storm 0", "The storm is held by " + By + ": " + Reason + "; " + Ends, new[] { By, Reason, Ends })
                })
                {
                    RouteTool tool = Tool(Head + Camp + Walls + storm + Tail, "held" + ++n);
                    string got = tool.SiegeClockOf("castle_e") ?? "";
                    string[] gone = needs.Where(x => got.IndexOf(x, StringComparison.OrdinalIgnoreCase) < 0).ToArray();
                    Check(got.StartsWith(Camp, StringComparison.Ordinal) && gone.Length == 0, "besiege.held-said: a held storm is told " + how + ": the siege's clock in an answer has all of it, by what, why, what would end it and the rule's own hour (" + (gone.Length == 0 ? "all there" : "missing: " + string.Join(" | ", gone)) + "): " + got);
                    Check(got.Length > 0 && !got.Contains("(besiegers") && !got.Contains("A storm begun now") && !got.Contains("Food lasts"), "contract, the war room: a held storm is told " + how + ": the clock ends at the bracket with the besiegers' strength: " + got);
                    string odds = AskTool(tool, "battle_odds", "{\"ours\":[\"lord_thal\"],\"at\":\"castle_e\"}") ?? "";
                    string line = odds.Split('\n').FirstOrDefault(l => l.Contains("The siege's own clock")) ?? "";
                    Check(needs.All(x => line.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0) && !Regex.IsMatch(line, @"\bstorms now\b|storm could come"), "besiege.held-said: a held storm is told " + how + ": an answer on a storm there repeats it, and nowhere beside it that the camp storms now: " + (line.Length > 0 ? line : odds.Replace("\n", " | ")));
                }

                // the pages made of that line: the castle's and the lord's
                string channel = Path.Combine(data, "channel");
                Directory.CreateDirectory(channel);
                var shelf = new Shelf(channel);
                string held = Rule + "; the storm is held by " + By + ": " + Reason + "; " + Ends + "; " + Hour;
                shelf.Build(new ShelfInput
                {
                    Book = BookOf(Head + Camp + Walls + held + Tail), View = (JsonObject)JsonNode.Parse("{\"load_id\":\"load1\",\"hours\":1000,\"own\":[],\"holdings\":[]}"), Poke = 40, Campaign = "c", LoadId = "load1", RealmName = "Misty Mountain Orcs",
                    Date = "Summer 12, 1087, 16:00", Hours = 1000, ToolsText = "ORDERS YOU CAN GIVE\n\nTools:\n- **goto** (at: any holding): goes.\n", Receipts = new List<string>()
                });
                string files = Path.Combine(channel, Shelf.DirName), castle = Path.Combine(files, "intelligence", "enemy-holdings.md");
                string castles = File.Exists(castle) ? File.ReadAllText(castle) : "";
                Check(castles.Contains(held), "besiege.held-said: the besieged castle's page has the hold as the report's line has it: " + castles.Replace("\n", " | "));
                string his = Directory.Exists(Path.Combine(files, "lords")) ? string.Join("\n", Directory.GetFiles(Path.Combine(files, "lords"), "*.md", SearchOption.AllDirectories).Where(f => File.ReadAllText(f).Contains("Siege: ")).Select(File.ReadAllText)) : "";
                Check(his.Contains(held), "besiege.held-said: so has the page of the lord who leads the camp: " + (his.Length == 0 ? "no lord's page tells of a siege" : his.Replace("\n", " | ")));
            }
            finally
            {
                Room.RootOverride = oldOverride;
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRoot);
            }
        }
    }
}
