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
                    void Purse(int gold, string waiting)
                    {
                        string file = Path.Combine(b.Channel, "chat.json");
                        var chat = (JsonObject)JsonNode.Parse(File.ReadAllText(file));
                        chat["ruler_gold"] = gold;
                        chat["gold_waiting"] = waiting;
                        File.WriteAllText(file, chat.ToJsonString());
                    }
                    b.Write(1, "Give Girion 50,000.", taken: -1);
                    Purse(513859, null);
                    string first = b.Answer(gives, () => { b.Write(2, "And what does Brand hold?", earlier: new[] { "Give Girion 50,000." }, taken: -1); Purse(513859, null); });
                    b.Receipt(1, 1, "ruler gift lord_2_1", "APPLIED", "your ruler gave 50,000 to Girion [lord_2_1], leader of House of Girion: Girion now has 462,409, and 463,859 is left in your ruler's purse");
                    string second = b.Answer(OverlapTalk);
                    b.Write(3, "Give Brand 20,000 too.", ordersWaiting: 1, answersWaiting: 1, taken: 2);
                    Purse(463859, "20,000 to Brand [lord_2_5]");
                    string third = b.Answer(OverlapTalk);
                    b.Write(4, "Well?", taken: 3);
                    string fourth = b.Answer(OverlapTalk);
                    Check(first.Contains("YOUR RULER'S PURSE") && first.Contains("513,859 gold when this message was sent") && !first.Contains("wait for the clock and are paid"), "each message says what the ruler's purse holds" + how);
                    Check(second.Contains("YOUR LAST ANSWER, TO MESSAGE #1, STANDS") && second.Contains("Started (all 1): gift lord_2_1 (50000): ruler") && second.Contains("a gift is paid twice"),
                          "a message sent before the answer that gave the ruler's gold had come says it was given" + how);
                    Check(third.Contains("463,859 gold") && third.Contains("gifts from it that wait for the clock and are paid by themselves when it runs: 20,000 to Brand [lord_2_5]."), "and what is promised and not yet paid" + how);
                    Check(!fourth.Contains("YOUR RULER'S PURSE"), "a game that does not say what the purse holds is told of no purse" + how);
                }
                string system = File.Exists(TemplatePath("lieutenant-system.template.md")) ? File.ReadAllText(TemplatePath("lieutenant-system.template.md")) : "";
                Check(system.Contains("**Gold from the ruler's purse**") && system.Contains("\"lord\": \"ruler\"") && system.Contains("YOUR RULER'S PURSE, in each message"), "the lieutenant's instructions say how the ruler's gold is given and where its purse stands");
                string realms = File.Exists(TemplatePath("warroom-system.template.md")) ? File.ReadAllText(TemplatePath("warroom-system.template.md")) : "";
                Check(realms.Length > 0 && !realms.Contains("\"lord\": \"ruler\""), "the realms' agents are told of no such gift");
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
