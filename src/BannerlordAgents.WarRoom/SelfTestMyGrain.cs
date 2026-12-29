using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// Grain from my own inventory (unit my-grain, Dec 30), the war room's side: what the game writes of it into a message (chat.json, grain and grain_waiting) stands in the message my
        /// lieutenant reads, every time, whether it changed or not. Written from lieutenant.grain-seen and the contract my-grain. No real call.
        /// </summary>
        private static void MyGrainTests(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot, data = Path.Combine(root, "my-grain-data");
            int oldWait = LieutenantRoom.ReceiptWaitMs;
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            PastTalk.ProjectsRoot = Path.Combine(root, "my-grain-projects");
            LieutenantRoom.ReceiptWaitMs = 200;
            try
            {
                const string grain = "Your ruler carries 7,753 grain, food for 31 days, and 6,641 of it could go.\nOn its way: 5,529 to Girion [lord_2_1], there Summer 5, 1089, 08:00.", less = "Your ruler carries 4,417 grain, food for 17 days, and 3,305 of it could go.", waiting = "2,193 to Brand [lord_2_5]";
                foreach (bool continuous in new[] { true, false })
                {
                    string how = continuous ? " (one conversation)" : " (a call each)";
                    var b = new OverlapBench(root, "my-grain-" + (continuous ? "on" : "each"), continuous);
                    // what the module writes beside the words; null: the field isn't there
                    void Grain(string has, string waits)
                    {
                        string file = Path.Combine(b.Channel, "chat.json");
                        var chat = (JsonObject)JsonNode.Parse(File.ReadAllText(file));
                        if (has != null) chat["grain"] = has;
                        if (waits != null) chat["grain_waiting"] = waits;
                        File.WriteAllText(file, chat.ToJsonString());
                    }
                    // all of it stands in the message, line by line, once
                    bool Holds(string message, string text) => text.Split('\n').All(l => message.Contains(l.Trim(), StringComparison.Ordinal));
                    int Times(string message, string text) => message.Split(new[] { text }, StringSplitOptions.None).Length - 1;
                    string Told(string message) => string.Join(" | ", message.Split('\n').Where(l => l.Contains("grain", StringComparison.OrdinalIgnoreCase) || l.Contains("lord_2_5", StringComparison.Ordinal)).Select(l => l.Trim()));
                    var sent = new List<string>();
                    int n = 0;
                    void Says(string words, string has, string waits, string kind = "words") { b.Write(++n, words, taken: n - 1, kind: kind, hours: 100 + n); Grain(has, waits); sent.Add(b.Answer(OverlapTalk)); }
                    Says("How much grain have I?", grain, null);
                    Says("And who needs some?", grain, null);
                    Says("Send Brand 2,193.", grain, null);
                    Says("Well?", grain, waiting);
                    Says("Has it gone?", grain, waiting);
                    Says("And now?", less, null);
                    Says("Anything else?", null, null);
                    Says("And that?", null, waiting);
                    Check(Holds(sent[0], grain) && Times(sent[0], "7,753") == 1, "lieutenant.grain-seen: the message says what my grain is, how long my food lasts, what could go and what is on its way, once" + how + " (" + Told(sent[0]) + ")");
                    Check(Holds(sent[1], grain) && Holds(sent[2], grain), "lieutenant.grain-seen: each message does, though nothing of it has changed" + how + " (" + Told(sent[1]) + ")");
                    Check(Holds(sent[3], grain) && Holds(sent[3], waiting) && Holds(sent[4], grain) && Holds(sent[4], waiting), "lieutenant.grain-seen: and which orders for it still wait, as long as they do" + how + " (" + Told(sent[3]) + " / " + Told(sent[4]) + ")");
                    Check(!sent[0].Contains("lord_2_5") && !sent[5].Contains("lord_2_5"), "contract, grain_waiting: where none waits nothing is said to" + how + " (" + Told(sent[5]) + ")");
                    Check(Holds(sent[5], less) && !sent[5].Contains("7,753"), "lieutenant.grain-seen: it is as the game wrote it for this very message, not for the one before" + how + " (" + Told(sent[5]) + ")");
                    Check(!sent[6].Contains("grain", StringComparison.OrdinalIgnoreCase), "contract, grain: a game that says nothing of it, or I who lead no party, leave no empty heading behind" + how + " (" + Told(sent[6]) + ")");
                    Check(Holds(sent[7], waiting), "contract, grain_waiting: an order that waits is told also when there is nothing to say of what I carry" + how + " (" + Told(sent[7]) + ")");
                    // one its watches write
                    string file = Path.Combine(b.Channel, "chat.json");
                    b.Write(++n, "", taken: n - 1, kind: "watch", hours: 110);
                    var wake = (JsonObject)JsonNode.Parse(File.ReadAllText(file));
                    wake["watch_news"] = new JsonArray("Your watch \"bree\": the orcs come.");
                    File.WriteAllText(file, wake.ToJsonString());
                    Grain(grain, waiting);
                    string woken = b.Answer(OverlapTalk);
                    Check(Holds(woken, grain) && Holds(woken, waiting), "lieutenant.grain-seen: a message that its watches write has it too" + how + " (" + Told(woken) + ")");
                }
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
