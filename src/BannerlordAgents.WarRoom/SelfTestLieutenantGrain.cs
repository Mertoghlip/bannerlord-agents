using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// Grain from my own inventory (Dec 30), the war room's side: each message says what I have, what is on its way and which orders for it still wait, whether that changed or not, and one
        /// sent before the answer that sent some had reached the game says it was sent. No real call. The sending itself, and what is refused, are the module's (smoke test, grain).
        /// </summary>
        private static void LieutenantGrainTests(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot, data = Path.Combine(root, "grain-data");
            int oldWait = LieutenantRoom.ReceiptWaitMs;
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            PastTalk.ProjectsRoot = Path.Combine(root, "grain-projects");
            LieutenantRoom.ReceiptWaitMs = 200;
            try
            {
                const string sends = "{\"say\": \"40 grain goes to Girion.\", \"carry_out\": true, \"orders\": [{\"lord\": \"ruler\", \"do\": \"grain\", \"target\": \"lord_2_1\", \"amount\": 40}]}";
                const string has = "200 grain when this message was sent, and food for 20 days in all.";
                foreach (bool continuous in new[] { true, false })
                {
                    string how = continuous ? " (one conversation)" : " (a call each)";
                    var b = new OverlapBench(root, "grain-" + (continuous ? "on" : "each"), continuous);
                    // what the module writes beside the words
                    void With(params (string Key, JsonNode Value)[] fields)
                    {
                        string file = Path.Combine(b.Channel, "chat.json");
                        var chat = (JsonObject)JsonNode.Parse(File.ReadAllText(file));
                        foreach ((string key, JsonNode value) in fields) chat[key] = value;
                        File.WriteAllText(file, chat.ToJsonString());
                    }
                    b.Write(1, "What do I have?", taken: -1);
                    With(("grain", has), ("grain_waiting", null));
                    string first = b.Answer(OverlapTalk);
                    b.Write(2, "Send Girion 40.", taken: 1);
                    With(("grain", has));
                    string second = b.Answer(sends, () => { b.Write(3, "No, make it 30.", earlier: new[] { "Send Girion 40." }, taken: 1); With(("grain", has), ("grain_waiting", "10 to Brand [lord_2_5]")); });
                    string third = b.Answer(OverlapTalk);
                    b.Write(4, "Well?", taken: 3);
                    string fourth = b.Answer(OverlapTalk);
                    Check(first.Contains("YOUR RULER'S GRAIN") && first.Contains(has) && !first.Contains("orders for it that wait") && second.Contains(has), "each message says how much grain the ruler has, also when it is as it was" + how);
                    Check(third.Contains("wait for the clock and send it by themselves when it runs: 10 to Brand [lord_2_5]") && third.Contains("its amount is the new whole") && third.Contains("an amount of 0 takes his back") && third.Contains("Once it is sent neither can be done"),
                          "and which orders for it still wait, and how they can be changed until then" + how);
                    Check(third.Contains("Not started yet (all 1): grain lord_2_1 (40): ruler") && third.Contains("an order for your ruler's grain that has not started") && third.Contains("grain is sent twice"),
                          "an order for grain of an answer he had not read is told as one that can still be changed, and not to be given again" + how);
                    Check(!fourth.Contains("YOUR RULER'S GRAIN"), "a game that says nothing of grain is told of none" + how);
                    b.Write(5, "(Left for this load.) Send Girion 10.", taken: 4);
                    With(("gold_only_proposed", true));
                    string left = b.Answer(OverlapTalk);
                    b.Write(6, "Send Girion 10.", taken: 5);
                    With(("gold_only_proposed", true), ("in_battle", true));
                    string shout = b.Answer(OverlapTalk);
                    Check(new[] { left, shout }.All(m => m.Contains("waits as a proposal for your ruler's yes. So does grain from his inventory.)")), "words from a file or a battle say that grain asked for there waits for his yes" + how);
                }
                string system = File.Exists(TemplatePath("lieutenant-system.template.md")) ? File.ReadAllText(TemplatePath("lieutenant-system.template.md")) : "";
                Check(system.Contains("**Grain from the ruler's inventory**") && system.Contains("{\"do\": \"grain\", \"lord\": \"ruler\"") && system.Contains("YOUR RULER'S GRAIN, in each message") && system.Contains("\"keep_days\""), "the lieutenant's instructions say how the ruler's grain is sent and where it stands");
                string agents = Path.GetDirectoryName(TemplatePath("warroom-system.template.md"));
                List<string> realms = Directory.Exists(agents) ? Directory.GetFiles(agents, "warroom-*.template.md", SearchOption.AllDirectories).ToList() : new List<string>();
                Check(realms.Count > 0 && !realms.Any(f => File.ReadAllText(f).Contains("RULER'S GRAIN", StringComparison.OrdinalIgnoreCase)), "no other agent's instructions speak of it");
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
