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
                    Check(Holds(sent[0], grain), "lieutenant.grain-seen: the message says what my grain is, how long my food lasts, what could go and what is on its way" + how + " (" + Told(sent[0]) + ")");
                    Check(Holds(sent[1], grain) && Holds(sent[2], grain), "lieutenant.grain-seen: each message does, though nothing of it has changed" + how + " (" + Told(sent[1]) + ")");
                    Check(Holds(sent[3], grain) && Holds(sent[3], waiting) && Holds(sent[4], grain) && Holds(sent[4], waiting), "lieutenant.grain-seen: and which orders for it still wait, as long as they do" + how + " (" + Told(sent[3]) + " / " + Told(sent[4]) + ")");
                    Check(!sent[0].Contains("lord_2_5") && !sent[5].Contains("lord_2_5"), "contract, grain_waiting: where none waits nothing is said to" + how + " (" + Told(sent[5]) + ")");
                    Check(Holds(sent[5], less) && !sent[5].Contains("7,753"), "lieutenant.grain-seen: it is as the game wrote it for this very message, not for the one before" + how + " (" + Told(sent[5]) + ")");
                    Check(!new[] { "7,753", "6,641", "5,529", "4,417", "3,305", "2,193" }.Any(sent[6].Contains), "contract, grain: when the game says nothing of it, nothing of an earlier message is told as if it still held" + how + " (" + Told(sent[6]) + ")");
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
                // what my lieutenant is told once and for all: its instructions name the order, held here against the facts and not against a wording
                string folder = Path.GetDirectoryName(TemplatePath("lieutenant-system.template.md"));
                var about = new List<string>();
                foreach (string file in Directory.Exists(folder) ? Directory.GetFiles(folder, "lieutenant*.template.md") : new string[0])
                {
                    // each line that speaks of grain, with the lines that belong under it
                    bool under = false;
                    foreach (string line in File.ReadAllLines(file))
                    {
                        bool speaks = line.Contains("grain", StringComparison.OrdinalIgnoreCase);
                        under = speaks || (under && line.Length > 0 && char.IsWhiteSpace(line[0]));
                        if (under) about.Add(line.Trim());
                    }
                }
                string told = string.Join("\n", about), shown = told.Length > 600 ? told.Substring(0, 600) + "..." : told.Length > 0 ? told : "nothing of grain";
                bool Finds(string text, string pattern) => System.Text.RegularExpressions.Regex.IsMatch(text, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                Check(Finds(told, "[\"`']grain[\"`']"), "contract, my lieutenant's order: its instructions name the order for my grain (" + shown + ")");
                List<string> missing = new[] { "target", "amount", "keep_days" }.Where(w => !Finds(told, "\\b" + w + "\\b")).ToList();
                Check(missing.Count == 0, "contract, my lieutenant's order: with its parts, to whom, how much and how many days are kept (missing: " + (missing.Count == 0 ? "none" : string.Join(", ", missing)) + ")");
                Check(about.Any(l => Finds(l, "[\"`']ruler[\"`']")), "contract, my lieutenant's order: that the giver is \"ruler\", I myself (" + shown + ")");
                Check(Finds(told, @"\btyp(e|es|ed|ing)\b|\bpropos\w*[^\n]*\b(file|battle|watch\w*)\b|\b(file|battle|watch\w*)\b[^\n]*\bpropos"),
                      "lieutenant.grain-on-my-word: and that it goes only on words I typed, or that those of a file, a battle or a watch lead to no more than a proposal (" + shown + ")");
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
