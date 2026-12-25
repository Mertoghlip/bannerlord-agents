using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// War room 0.26.0 (module 0.30.0, Dec 14): pages made when asked. A book's page held as its first line (onRequest) is asked of the game whole when the agent looks
        /// it up, and the first line comes with a word why when the game gives none; the lieutenant's look_up reads its look-up files and asks the game the same way; and a
        /// request goes to the game and its answer comes back through the channel's folders.
        /// </summary>
        private static void PagesOnRequestTests(string root)
        {
            string dir = Path.Combine(root, "pages-agent"), channel = Path.Combine(dir, "warroom");
            Directory.CreateDirectory(Path.Combine(channel, "book"));
            string book = Path.Combine(channel, "book", "poke-3.json");
            File.WriteAllText(book, new JsonObject
            {
                ["poke"] = 3, ["hours"] = 2000.0, ["date"] = "Autumn 2, 1087, 08:00", ["realm"] = "orcs",
                ["lists"] = new JsonObject
                {
                    ["enemies"] = new JsonArray(new JsonObject { ["t"] = "- SEEN EARLIER Aragorn [main_party], 3,000 men; last seen 5 hours ago.", ["ids"] = new JsonArray("main_party") })
                },
                ["pages"] = new JsonObject
                {
                    ["lord_bolg"] = "Bolg [lord_bolg]: 300 men, strength 420. As of Autumn 2.\nHours to your holdings, nearest first:\n- Orc Keep [castle_two]: about 9 h\n",
                    ["lord_dain"] = "Dáin II Ironfoot [lord_dain] (Erebor): 900 men, strength 1,400; last seen 4 hours ago, Holding. As of Autumn 2, 1087, 08:00.\n"
                },
                ["onRequest"] = new JsonArray("lord_dain")
            }.ToJsonString());
            var asked = new List<string>();
            string give = "Dáin II Ironfoot [lord_dain] (Erebor): 900 men, strength 1,400; last seen 4 hours ago, Holding. As of Autumn 2, 1087, 09:00.\nYour holdings nearest to it:\n- Orc Keep [castle_two]: 30 away\nYour lords who can reach it soonest:\n- Bolg [lord_bolg] (strength 420, about 12 h, free)";
            var tool = new RouteTool(root, Path.Combine(dir, "logs"), "camp-p", "orcs", 3, "answer") { BookOnly = true, BookPath = book, NoCheck = true, ChronicleDir = channel, PageRequest = k => { asked.Add(k); return give; } };
            string Ask(RouteTool t, string name, string args) => (string)t.Handle((JsonObject)JsonNode.Parse("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"" + name + "\",\"arguments\":" + args + "}}"))?["result"]?["content"]?[0]?["text"];
            string dain = Ask(tool, "look_up", "{\"id\": \"[lord_dain]\"}"), byName = Ask(tool, "look_up", "{\"id\": \"Dáin II Ironfoot\"}"), bolg = Ask(tool, "look_up", "{\"id\": \"lord_bolg\"}");
            Check(dain == give && byName == give && bolg.StartsWith("Bolg [lord_bolg]: 300 men") && asked.Count == 2 && asked.All(a => a == "lord_dain") && tool.AskedPages == 2,
                  "0.26.0: a page the book holds as its first line is asked of the game whole when looked up (by id or by name); a page the book holds whole is not (" + string.Join(", ", asked) + ")");
            tool.PageRequest = k => null;
            string missed = Ask(tool, "look_up", "{\"id\": \"lord_dain\"}");
            Check(missed.StartsWith("Dáin II Ironfoot [lord_dain] (Erebor): 900 men") && missed.Contains("could not be had just now") && tool.PagesMissed == 1,
                  "0.26.0: when the game gives no page, look_up gives the first line and says the rest could not be had: " + missed.Replace("\n", " | "));

            // the lieutenant: its look-up files, an enemy's held as its first line and the note the game writes under it
            string lookups = Path.Combine(channel, "lookups");
            Directory.CreateDirectory(lookups);
            File.WriteAllText(Path.Combine(lookups, "lord_vas.txt"), "Halbarad [lord_vas]: 300 men, strength 450. As of Autumn 2.\nHours to your holdings, nearest first:\n- Fornost [castle_men]: about 4 h\n");
            File.WriteAllText(Path.Combine(lookups, "lord_ug.txt"), "Ugluk [lord_ug] (Orcs): 400 men, strength 500; in view now, Holding. As of Autumn 2.\n"
                                                                     + "The rest of this page (its trail, your holdings nearest to it and your lords who can reach it soonest) " + RouteTool.OnRequestMark + "lord_ug].\n");
            var lasked = new List<string>();
            var lt = new RouteTool(root, Path.Combine(dir, "logs"), "camp-p", "player_k", 5, "chat") { BookOnly = true, ChannelDir = channel, LookupsDir = lookups, PageRequest = k => { lasked.Add(k); return "Ugluk [lord_ug] (Orcs): the whole page"; } };
            JsonArray offered = lt.Handle((JsonObject)JsonNode.Parse("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}"))?["result"]?["tools"] as JsonArray;
            List<string> names = offered?.Select(t => (string)t?["name"]).ToList() ?? new List<string>();
            string vas = Ask(lt, "look_up", "{\"id\": \"Halbarad\"}"), ug = Ask(lt, "look_up", "{\"id\": \"[lord_ug]\"}"), nobody = Ask(lt, "look_up", "{\"id\": \"lord_far\"}");
            Check(names.SequenceEqual(new[] { "look_up" }) && vas.StartsWith("Halbarad [lord_vas]: 300 men") && vas.Contains("Fornost") && ug == "Ugluk [lord_ug] (Orcs): the whole page"
                  && lasked.SequenceEqual(new[] { "lord_ug" }) && nobody.StartsWith("You have no look-up for \"lord_far\""),
                  "0.26.0: the lieutenant's look_up reads its look-up files (by id or name) and asks the game for an enemy's whole page; offered on its own without the book (" + string.Join(", ", names) + ")");

            // the request and its answer through the folders, against a stand-in for the game
            string orders = Path.Combine(channel, "orders"), pagesDir = Path.Combine(channel, "book", "pages");
            Directory.CreateDirectory(orders);
            Directory.CreateDirectory(pagesDir);
            using var stop = new CancellationTokenSource();
            var game = new Thread(() =>
            {
                while (!stop.IsCancellationRequested)
                {
                    foreach (string f in Directory.GetFiles(orders, GamePage.Request + "*.json"))
                    {
                        string key = (string)JsonNode.Parse(File.ReadAllText(f))?["page"];
                        File.Delete(f);
                        string id = Path.GetFileNameWithoutExtension(f);
                        PutWhole(Path.Combine(pagesDir, id + ".txt"), key == "lord_dain" ? "ok\n" + give : "none: your realm knows no enemy " + key);
                    }
                    Thread.Sleep(10);
                }
            }) { IsBackground = true };
            game.Start();
            TimeSpan kept = GamePage.Wait;
            GamePage.Wait = TimeSpan.FromMilliseconds(SlowMs);
            string got = GamePage.Ask(channel, "lord_dain", out string p1), none = GamePage.Ask(channel, "lord_gone", out string p2);
            stop.Cancel();
            bool ended = game.Join(SlowMs);   // it answers nothing any more
            GamePage.Wait = TimeSpan.FromMilliseconds(300);
            string silent = GamePage.Ask(channel, "lord_dain", out string p3);
            GamePage.Wait = kept;
            Check(ended && got == give && p1 == null && none == null && p2 == "your realm knows no enemy lord_gone" && silent == null && p3.StartsWith("the game did not answer")
                  && Directory.GetFiles(orders, GamePage.Request + "*").Length == 0 && Directory.GetFiles(pagesDir).Length == 0,
                  "0.26.0: a page request goes into the orders folder and its answer comes back from book\\pages, a page or the game's reason; unanswered, it is taken back (" + p2 + "; " + p3 + ")");
        }
    }
}
