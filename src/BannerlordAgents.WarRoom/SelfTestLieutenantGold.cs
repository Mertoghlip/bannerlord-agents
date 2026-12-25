using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// Gifts of gold from my own purse (Dec 24), the war room's side: each message says what the purse holds and what of it is promised and waits for the clock, and one sent before the
        /// answer that gave gold had reached the game says it was given. No real call. The payment, and what is refused for being given twice, are the module's (smoke test, gold).
        /// </summary>
        private static void LieutenantGoldTests(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot, data = Path.Combine(root, "gold-data");
            int oldWait = LieutenantRoom.ReceiptWaitMs;
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            PastTalk.ProjectsRoot = Path.Combine(root, "gold-projects");
            LieutenantRoom.ReceiptWaitMs = 200;
            try
            {
                const string gives = "{\"say\": \"Given: 50,000 to Girion.\", \"carry_out\": true, \"orders\": [{\"lord\": \"ruler\", \"do\": \"gift\", \"target\": \"lord_2_1\", \"amount\": 50000}]}";
                foreach (bool continuous in new[] { true, false })
                {
                    string how = continuous ? " (one conversation)" : " (a call each)";
                    var b = new OverlapBench(root, "gold-" + (continuous ? "on" : "each"), continuous);
                    // what the module writes beside the words
                    void Purse(int gold, string waiting, string building = null)
                    {
                        string file = Path.Combine(b.Channel, "chat.json");
                        var chat = (JsonObject)JsonNode.Parse(File.ReadAllText(file));
                        chat["ruler_gold"] = gold;
                        chat["gold_waiting"] = waiting;
                        if (building != null) chat["building_gold"] = building;
                        File.WriteAllText(file, chat.ToJsonString());
                    }
                    b.Write(1, "Give Girion 50,000.", taken: -1);
                    Purse(513859, null);
                    string first = b.Answer(gives, () => { b.Write(2, "And what does Brand hold?", earlier: new[] { "Give Girion 50,000." }, taken: -1); Purse(513859, null); });
                    b.Receipt(1, 1, "ruler gift lord_2_1", "APPLIED", "your ruler gave 50,000 to Girion [lord_2_1], leader of House of Girion: Girion now has 462,409, and 463,859 is left in your ruler's purse");
                    string second = b.Answer(OverlapTalk);
                    b.Write(3, "Give Brand 20,000 too.", ordersWaiting: 1, answersWaiting: 1, taken: 2);
                    Purse(463859, "20,000 to Brand [lord_2_5]", "Baracharn [castle_R4] 42,500");
                    string third = b.Answer(OverlapTalk);
                    b.Write(4, "Well?", taken: 3);
                    string fourth = b.Answer(OverlapTalk);
                    Check(first.Contains("YOUR RULER'S PURSE") && first.Contains("513,859 gold when this message was sent") && !first.Contains("waits for the clock and leaves"), "each message says what the ruler's purse holds" + how);
                    Check(second.Contains("YOUR LAST ANSWER, TO MESSAGE #1, STANDS") && second.Contains("Started (all 1): gift lord_2_1 (50000): ruler") && second.Contains("a gift is paid twice"),
                          "a message sent before the answer that gave the ruler's gold had come says it was given" + how);
                    Check(third.Contains("463,859 gold") && third.Contains("gold from it that waits for the clock and leaves it by itself when it runs: 20,000 to Brand [lord_2_5]. Until then a new gift to one of these lords takes the place of his, so its amount is the new whole")
                          && third.Contains("Set aside for building, out of the purse already: Baracharn [castle_R4] 42,500.") && !first.Contains("Set aside for building") && third.Contains("an amount of 0 takes his back") && !first.Contains("takes the place of his"), "and what is promised and not yet paid, and how it can still be changed" + how);
                    Check(!fourth.Contains("YOUR RULER'S PURSE"), "a game that does not say what the purse holds is told of no purse" + how);
                    // the clock stood still, so the gift of the answer he had not read still waits: it can be changed
                    b.Write(5, "Give Girion 50,000 more.", taken: 4);
                    b.Answer(gives, () => b.Write(6, "No, make it 30,000.", earlier: new[] { "Give Girion 50,000 more." }, taken: 4));
                    string sixth = b.Answer(OverlapTalk);
                    Check(sixth.Contains("Not started yet (all 1): gift lord_2_1 (50000): ruler") && sixth.Contains("a new one to the same lord takes its place (its amount is the new whole), and an amount of 0 takes it back"),
                          "a gift of an answer he had not read, not started yet, is told as one that can still be changed" + how);
                    // words left in a file
                    b.Write(7, "(Left for this load.) Give Girion 10,000.", taken: 6);
                    string chatFile = Path.Combine(b.Channel, "chat.json");
                    var left = (JsonObject)JsonNode.Parse(File.ReadAllText(chatFile));
                    left["gold_only_proposed"] = true;
                    File.WriteAllText(chatFile, left.ToJsonString());
                    string seventh = b.Answer(OverlapTalk);
                    Check(seventh.Contains("were left in a file for this load, not typed by your ruler") && seventh.Contains("it waits as a proposal for your ruler's yes") && !sixth.Contains("left in a file"), "words from a file say so, and that gold asked for there waits for his yes" + how);
                }
                string system = File.Exists(TemplatePath("lieutenant-system.template.md")) ? File.ReadAllText(TemplatePath("lieutenant-system.template.md")) : "";
                Check(system.Contains("**Gold from the ruler's purse**") && system.Contains("\"lord\": \"ruler\"") && system.Contains("YOUR RULER'S PURSE, in each message"), "the lieutenant's instructions say how the ruler's gold is given and where its purse stands");
                Check(system.Contains("`\"reserve\": 50000`") && system.Contains("5,000 more") && !system.Contains("deposit") && !system.Contains("withdraw\""), "the instructions say gold for building as a whole amount, and no more as gold added or taken out");
                Check(system.Contains("An amount of 0 takes it back") && system.Contains("its amount is the new whole"), "and how a gift that still waits is changed or taken back");
                // every instruction a realm's agent can get: the whole one, the one conversation's, the files', the news', and the facts-only ones
                string agents = Path.GetDirectoryName(TemplatePath("warroom-system.template.md"));
                List<string> realms = Directory.Exists(agents) ? Directory.GetFiles(agents, "warroom-*.template.md", SearchOption.AllDirectories).ToList() : new List<string>();
                List<string> telling = realms.Where(f => File.ReadAllText(f) is string t && (t.Contains("\"ruler\"") || t.Contains("ruler's purse", StringComparison.OrdinalIgnoreCase))).Select(Path.GetFileName).ToList();
                Check(new[] { "warroom-system", "warroom-continuous", "warroom-files" }.All(n => realms.Count(f => Path.GetFileName(f) == n + ".template.md") == 2) && telling.Count == 0,
                      "the realms' agents are told of no such gift, in any of their " + realms.Count + " instructions (" + string.Join(", ", telling) + ")");
            }
            finally
            {
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                Room.RootOverride = oldRoot;
                PastTalk.ProjectsRoot = oldProjects;
                LieutenantRoom.ReceiptWaitMs = oldWait;
                Claude.Fake = null;
            }
        }
    }
}
