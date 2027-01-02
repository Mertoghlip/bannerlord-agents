using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// The war room's side of a word to the commander of the realm's army (ontology/contracts/battle-word.md, sections 2, 3, 7 and 8): the key out of an answer and into the file for the game, a
        /// refused one told with the next message, the page of those in force, and the same lines in both sets of instructions, gone where nobody plays in person.
        /// </summary>
        private static void BattleWordTests(string root)
        {
            string dir = Path.Combine(root, "battle-word"), channel = Path.Combine(dir, "warroom"), receipts = Path.Combine(channel, "receipts.log");
            Directory.CreateDirectory(channel);
            File.WriteAllText(Path.Combine(dir, "warroom-system.md"), "# War council\n\n## Rules\n\nOrder only your own lords.\n");
            var c = new Config { AgentDir = dir, Channel = "warroom" };
            var room = new Room(c, Path.Combine(root, "battle-word-logs"));

            // out of an answer, and into the file for the game: beside orders, alone, and one object where the list belongs
            JsonObject File_(string answer)
            {
                string why = Room.Extract(answer, 5, out JsonObject a);
                if (why != null) return new JsonObject { ["why"] = why };
                typeof(Room).GetMethod("WriteOrders", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(room, new object[] { 5, a, null, null });
                return (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(channel, "orders", "poke-5.json")));
            }
            JsonObject many = File_("{\"poke\": 5, \"orders\": [{\"lord\": \"lord_a\", \"do\": \"hold\"}], \"battle_word\": [{\"for\": \"realm\", \"say\": \"Hold.\"}, {\"for\": \"lord_a\", \"at_all_costs\": true}]}"),
                       one = File_("{\"poke\": 5, \"battle_word\": {\"for\": \"realm\", \"say\": \"Hold.\"}}"), alone = File_("My word: {\"battle_word\": [{\"for\": \"realm\", \"end\": true}]}"), none = File_("{\"poke\": 5, \"orders\": []}"),
                       bare = File_("{\"poke\": 5, \"lord\": \"lord_a\", \"do\": \"hold\", \"battle_word\": [{\"for\": \"realm\", \"say\": \"Hold.\"}]}");
            Check((many["battle_word"] as JsonArray)?.Count == 2 && (many["orders"] as JsonArray)?.Count == 1 && (one["battle_word"] as JsonArray)?.Count == 1 && (string)one["battle_word"][0]["say"] == "Hold.",
                  "battle-word: an answer's words reach the file for the game, one object as a list of one: " + many.ToJsonString() + " / " + one.ToJsonString());
            Check((alone["battle_word"] as JsonArray)?.Count == 1 && (int?)alone["poke"] == 5 && !none.ContainsKey("battle_word") && (bare["battle_word"] as JsonArray)?.Count == 1 && (bare["orders"] as JsonArray)?.Count == 1 && bare["orders"][0]["battle_word"] == null,
                  "battle-word: an answer that holds nothing else is one too, and one without any writes no such key: " + alone.ToJsonString() + " / " + none.ToJsonString() + " / " + bare.ToJsonString());

            // words alone, written behind the orders, take nothing away from them
            const string hold = "{\"poke\": 5, \"orders\": [{\"lord\": \"lord_a\", \"do\": \"hold\"}]";
            JsonObject behind = File_(hold + "} And my word: {\"battle_word\": {\"for\": \"realm\", \"say\": \"Hold.\"}}"),
                       both = File_(hold + ", \"battle_word\": [{\"for\": \"lord_a\", \"say\": \"First.\"}]} And: {\"battle_word\": [{\"for\": \"realm\", \"say\": \"Hold.\"}]}"),
                       before = File_("{\"battle_word\": [{\"for\": \"realm\", \"say\": \"Hold.\"}]} " + hold + "}");
            Check((behind["orders"] as JsonArray)?.Count == 1 && (behind["battle_word"] as JsonArray)?.Count == 1 && (string)behind["battle_word"][0]["say"] == "Hold.", "battle-word: an object with nothing but a word, behind the orders, leaves the orders and gives its word: " + behind.ToJsonString());
            Check((both["orders"] as JsonArray)?.Count == 1 && (both["battle_word"] as JsonArray)?.Count == 2 && (string)both["battle_word"][0]["say"] == "First." && (string)both["battle_word"][1]["say"] == "Hold.", "battle-word: words in both stand one behind the other: " + both.ToJsonString());
            Check((before["orders"] as JsonArray)?.Count == 1 && !before.ContainsKey("battle_word"), "battle-word: the last object with orders counts, not what came before it: " + before.ToJsonString());

            // a refused one is told; what stands isn't, whatever its text says
            room.TakeRefusals();
            File.AppendAllText(receipts, "20:16:18  poke #5, poke-5.json word 1 (Khamûl [lord_3_1]): REFUSED. \"losses_men\" must be a whole number, 1 or more; \"until\" must be a number of hours from now, above 0.\n"
                                         + "20:16:18  poke #5, poke-5.json word 2 (the whole realm): KEPT. \"Say (loud): REFUSED. We never yield.\"; until you change or end it.\n"
                                         + "20:16:18  poke #5, poke-5.json word 3 (Dale [town_D]): ENDED. ended, as you asked.\n");
            List<string> told = room.TakeRefusals();
            Check(told.Count == 1 && told[0] == "- word (Khamûl [lord_3_1]): \"losses_men\" must be a whole number, 1 or more; \"until\" must be a number of hours from now, above 0.", "battle-word: only a refused word is told as not carried out: " + string.Join(" | ", told));

            // the page of those in force, marked when it changed, and none where nobody plays in person
            const string first = "YOUR WORDS TO THE COMMANDER WHO LEADS YOUR ARMIES AGAINST THE HUMAN PLAYER (1 of 12)\n- the whole realm: \"Hold.\"; until you change or end it. Given Autumn 1, 1089, 09:00.";
            string Shown(Shelf shelf, string page, int poke, out string flags)
            {
                var pages = new JsonObject();
                if (page != null) pages["battle_words"] = page;
                shelf.Build(new ShelfInput
                {
                    Book = new JsonObject { ["poke"] = poke, ["hours"] = 100 + poke, ["date"] = "Autumn 1", ["realm"] = "orcs", ["realm_name"] = "Orcs", ["areas"] = new JsonArray(), ["lists"] = new JsonObject(), ["pages"] = pages },
                    Poke = poke, Campaign = "camp", LoadId = "load1", RealmName = "Orcs", Date = "Autumn 1", Hours = 100 + poke, AgentPages = new Dictionary<string, PageRec>(), Why = "", PokeText = "POKE #" + poke + "\n", ToolsText = ""
                });
                flags = File.ReadAllText(Path.Combine(shelf.Dir, "shelf.md"));
                string f = Path.Combine(shelf.Dir, "plan", "battle-words.md");
                return File.Exists(f) ? File.ReadAllText(f) : null;
            }
            string With(string name) { string d = Path.Combine(root, name); Directory.CreateDirectory(d); return d; }
            var mine = new Shelf(With("battle-word-shelf"));
            string empty = Shown(mine, null, 1, out _), stands = Shown(mine, first, 2, out string flagged), same = Shown(mine, first, 3, out _);
            Check(empty.Contains("Your words to your commander") && empty.Contains("No word is in force.") && stands.Contains(first.Split('\n')[1]) && same.Contains(first.Split('\n')[1]) && flagged.Contains("your words to your commander changed"),
                  "battle-word: the page of the words in force, and that it changed: " + empty.Replace("\n", " | ") + " / " + stands.Replace("\n", " | "));
            Check(Shown(new Shelf(With("battle-word-none")) { NoHumanPlayer = true }, first, 1, out _) == null && Shelf.Reserved.Contains("plan/battle-words"), "battle-word: no such page where nobody plays in person, and no agent writes over it");

            // the lines in both sets
            string agent = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "agent");
            string[] layers = { "warroom-system.template.md", "warroom-continuous.template.md", "warroom-files.template.md" };
            if (!layers.All(l => File.Exists(Path.Combine(agent, l)) && File.Exists(Path.Combine(agent, "facts-only", l)))) return;
            string Joined(string d) { string[] t = layers.Select(l => File.ReadAllText(Path.Combine(d, l)).Replace("\r", "")).ToArray(); return Room.Overlay(Room.Overlay(t[0], t[1]), t[2]); }
            string doctrine = Joined(agent), facts = Joined(Path.Combine(agent, "facts-only"));
            string Line(string text) { int i = text.IndexOf("## The human player\n", StringComparison.Ordinal), j = text.IndexOf("\n## ", i + 5, StringComparison.Ordinal); return text.Substring(i, j - i).TrimEnd().Split('\n').Last(); }
            Check(Line(facts) == Line(doctrine) && Line(facts).Contains("`\"battle_word\": [{\"for\": \"lord_A\"") && Line(facts).Contains("(plan/battle-words)") && Line(File.ReadAllText(Path.Combine(agent, layers[0])).Replace("\r", "")) == Line(facts),
                  "battle-word: both sets of instructions say the same of the commander and its word, as the last point on the human player: " + Line(facts));
            Check(new[] { facts, doctrine }.All(t => t.Contains("No battle against him has a retreat: each is fought to the end") && !t.Contains("It can retreat only as the attacker") && !t.Contains("at_all_costs") && !t.Contains("losses_men")),
                  "reports.to-the-end: both sets of instructions say that no battle against the human player has a retreat, and nothing of a retreat or of losses in a word as they did before");
            Check(new[] { facts, doctrine }.All(t => t.Contains("(once for each battle; where your commander led it: The human player);") && Room.NoHumanPlayer(t) is string n && !n.Contains("battle_word") && !n.Contains("commander led it") && n.Contains("were taken (once for each battle);")),
                  "battle-word: where nobody plays in person they say none of it");
        }
    }
}
