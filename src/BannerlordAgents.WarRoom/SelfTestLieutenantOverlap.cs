using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// Two messages close together (Dec 23): the ruler writes again while the lieutenant's answer to his last words is still being written, so the game writes the second message
        /// without that answer. On Dec 21 the lieutenant took such an answer's 30 orders for lost and gave them again, and 293,973 gold was given away twice. The next message must
        /// say what that answer gave: started, refused, or not started while the clock stands still. No real call: a stand-in for Claude Code answers, and the test writes the
        /// messages and receipts as the game does.
        /// </summary>
        private static void LieutenantOverlapTests(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
            int oldWait = LieutenantRoom.ReceiptWaitMs;
            string data = Path.Combine(root, "overlap-data");
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            PastTalk.ProjectsRoot = Path.Combine(root, "overlap-projects");
            LieutenantRoom.ReceiptWaitMs = 200;
            try
            {
                OverlapFateTests(root);
                OverlapWaitingTests(root);
                OverlapLoadTests(root);
                OverlapWhenTests(root);
                OverlapProposalTests(root);
                OverlapTakenTests(root);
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

        /// <summary>A lieutenant's war room on a scratch channel, with the game's side of it (messages, receipts) written by the test.</summary>
        private sealed class OverlapBench
        {
            public readonly string Channel;
            public readonly LieutenantRoom Room;
            /// <summary>What the lieutenant was sent, call by call.</summary>
            public readonly List<string> Prompts = new List<string>();
            private string _answer;
            private Action _meanwhile;

            /// <summary>record: Claude Code's own record of the conversation is there, so it carries on; without it the war room begins a new one with each message.</summary>
            public OverlapBench(string root, string name, bool continuous = true, bool record = true)
            {
                string dir = Path.Combine(root, "overlap-" + name);
                Channel = Path.Combine(dir, "warroom");
                Directory.CreateDirectory(Channel);
                File.WriteAllText(Path.Combine(Channel, "report.txt"), "SITUATION AT Summer 4, 1089, 09:00 (refreshed every in-game hour)\n\nYOUR ORDERS IN FORCE\n- none\n");
                File.WriteAllText(Path.Combine(Channel, "receipts.log"), "09:00:00  order ended: an older order ended.\n");
                Room = new LieutenantRoom(new Config { AgentDir = dir, Channel = "warroom", MemoryMode = continuous ? "continuous" : "written" }, Path.Combine(dir, "logs"));
                Claude.Fake = (prompt, session) =>
                {
                    Prompts.Add(prompt);
                    if (record && session != null)
                    {
                        Directory.CreateDirectory(KeptTalk.ProjectFolder(Channel));
                        File.AppendAllText(Path.Combine(KeptTalk.ProjectFolder(Channel), session + ".jsonl"), "{\"type\":\"assistant\"}\n");
                    }
                    _meanwhile?.Invoke();
                    _meanwhile = null;
                    return new CallResult { Ok = true, Text = _answer, Raw = "{\"type\":\"assistant\"}", LastUuid = "m" + Prompts.Count, LastContext = 1000 };
                };
            }

            /// <summary>The game writes a message (chat.json), as the module does when the ruler sends his words.</summary>
            public void Write(int n, string said, string[] earlier = null, string load = "L1", int ordersWaiting = 0, int answersWaiting = 0, string pending = null, string[] history = null, string kind = "words", double hours = 100, int? taken = null)
            {
                var chat = new JsonObject
                {
                    ["number"] = n, ["said"] = said, ["earlier"] = new JsonArray((earlier ?? new string[0]).Select(e => (JsonNode)e).ToArray()), ["hours"] = hours, ["date"] = "Summer 4, 1089, 09:00",
                    ["campaign"] = "camp", ["realm"] = "player", ["load_id"] = load, ["history"] = new JsonArray((history ?? new string[0]).Select(h => (JsonNode)h).ToArray()),
                    ["history_total"] = (history ?? new string[0]).Length, ["orders_waiting"] = ordersWaiting, ["answers_waiting"] = answersWaiting, ["kind"] = kind,
                    ["pending"] = pending == null ? null : JsonNode.Parse(pending)
                };
                if (taken != null) chat["answer_taken"] = taken.Value;
                File.WriteAllText(Path.Combine(Channel, "chat.json"), chat.ToJsonString());
            }

            /// <summary>The message on disk answered with this answer; meanwhile happens while the answer is being written. Returns what the lieutenant was sent.</summary>
            public string Answer(string answer, Action meanwhile = null)
            {
                _answer = answer;
                _meanwhile = meanwhile;
                Room.Answer(LieutenantRoom.ReadChat(Channel));
                return Prompts[Prompts.Count - 1];
            }

            /// <summary>The game says what became of one order of an answer.</summary>
            public void Receipt(int chat, int order, string what, string status, string reason) =>
                File.AppendAllText(Path.Combine(Channel, "receipts.log"), "09:00:05  poke #-1, chat-" + chat + ".json order " + order + " (" + what + "): " + status + ". " + reason
                                                                         + ". (The file gave no poke number, so the answer time is unknown.)\n");
        }

        private const string OverlapGifts = "{\"say\": \"Given: Thranduil pays both.\", \"carry_out\": true, \"orders\": ["
            + "{\"lord\": \"lord_M1_1\", \"do\": \"gift\", \"target\": \"lord_E6_1\", \"amount\": 50000}, {\"lord\": \"lord_M1_1\", \"do\": \"gift\", \"target\": \"lord_E7_1\", \"amount\": 50000}, "
            + "{\"lord\": \"lord_M6_5\", \"do\": \"besiege\", \"at\": \"castle_S5\"}, {\"lord\": \"lord_R1_3\", \"do\": \"besiege\", \"at\": \"castle_S5\"}]}";
        private const string OverlapTalk = "{\"say\": \"Understood.\"}";

        /// <summary>The three ends an answer's orders can come to: all started, partly refused, not started while the clock stands still.</summary>
        private static void OverlapFateTests(string root)
        {
            // all started by the time the next message is read
            var b = new OverlapBench(root, "given");
            b.Write(1, "Top up the poor clans and take Torndal.");
            b.Answer(OverlapGifts, () => b.Write(2, "Also send Elrohir to Eastern Moria.", earlier: new[] { "Top up the poor clans and take Torndal." }));
            b.Receipt(1, 1, "lord_M1_1 gift lord_E6_1", "APPLIED", "Thranduil gives 50,000 to Flói");
            b.Receipt(1, 2, "lord_M1_1 gift lord_E7_1", "APPLIED", "Thranduil gives 50,000 to Náran");
            b.Receipt(1, 3, "lord_M6_5 besiege", "APPLIED", "Nimrien besieges Torndal");
            b.Receipt(1, 4, "lord_R1_3 besiege", "APPLIED", "Elladan besieges Torndal");
            string next = b.Answer(OverlapTalk);
            Check(next.Contains("YOUR LAST ANSWER, TO MESSAGE #1, STANDS") && next.Contains("It gave 4 orders") && next.Contains("Started (all 4)")
                  && next.Contains("gift lord_E6_1 (50000): lord_M1_1") && next.Contains("besiege castle_S5: lord_M6_5, lord_R1_3") && next.Contains("Do not give any of these again"),
                  "two messages close together: the second says what the answer to the first gave, and that all of it has started");
            Check(!next.Contains("A NEW CONVERSATION WITH YOUR RULER BEGINS") && !next.Contains("THE CONVERSATION IN THIS SAVE SO FAR"), "told in the conversation as it goes on");
            Check(!next.Contains("(said just before)") && next.TrimEnd().EndsWith("\"Also send Elrohir to Eastern Moria.\"", StringComparison.Ordinal),
                  "words that answer has already answered are not shown again as said just before");

            // some refused
            b = new OverlapBench(root, "refused");
            b.Write(1, "Top up the poor clans and take Torndal.");
            b.Answer(OverlapGifts, () => b.Write(2, "Also send Elrohir to Eastern Moria.", earlier: new[] { "Top up the poor clans and take Torndal." }));
            b.Receipt(1, 1, "lord_M1_1 gift lord_E6_1", "APPLIED", "Thranduil gives 50,000 to Flói");
            b.Receipt(1, 2, "lord_M1_1 gift lord_E7_1", "REFUSED", "Thranduil has 100,000: keeping 100,000, he has nothing to give");
            b.Receipt(1, 3, "lord_M6_5 besiege", "APPLIED", "Nimrien besieges Torndal");
            b.Receipt(1, 4, "lord_R1_3 besiege", "APPLIED", "Elladan besieges Torndal");
            next = b.Answer(OverlapTalk);
            Check(next.Contains("Started (3 of 4)") && next.Contains("Refused (1 of 4)") && next.Contains("gift lord_E7_1 (50000): lord_M1_1: Thranduil has 100,000: keeping 100,000, he has nothing to give")
                  && !next.Contains("Not started yet"),
                  "partly refused: each refused order with the game's reason, apart from those that started");

            // lords who ride together have an order each, so they are not named again with every other; those called into an army are named with it
            b = new OverlapBench(root, "together");
            b.Write(1, "Guard Gwigar, and gather at Dale.");
            b.Answer("{\"say\": \"Done.\", \"carry_out\": true, \"orders\": [{\"lord\": \"lord_a\", \"do\": \"defend\", \"at\": \"castle_M2\", \"lords\": [\"lord_b\"]}, {\"lord\": \"lord_b\", \"do\": \"defend\", \"at\": \"castle_M2\", \"lords\": [\"lord_a\"]}, "
                     + "{\"lord\": \"lord_c\", \"do\": \"gather\", \"at\": \"town_S1\", \"lords\": [\"lord_d\", \"lord_e\"], \"then\": {\"do\": \"besiege\", \"at\": \"castle_S5\"}}, {\"do\": \"my_army\", \"lords\": [\"lord_f\"]}]}", () => b.Write(2, "Good.", earlier: new[] { "Guard Gwigar, and gather at Dale." }));
            next = b.Answer(OverlapTalk);
            Check(next.Contains(": defend castle_M2: lord_a, lord_b; gather town_S1, then besiege castle_S5 with lord_d, lord_e: lord_c; my_army with lord_f. The game"), "the orders in few words: alike ones together, companions named once, the lords called into an army and the order that follows with it");

            // the clock stands still: no receipt yet
            b = new OverlapBench(root, "paused");
            b.Write(1, "Top up the poor clans and take Torndal.");
            b.Answer(OverlapGifts, () => b.Write(2, "Also send Elrohir to Eastern Moria.", earlier: new[] { "Top up the poor clans and take Torndal." }));
            next = b.Answer(OverlapTalk);
            Check(next.Contains("Not started yet (all 4)") && next.Contains("only while its clock runs") && next.Contains("Do not give any of these again") && !next.Contains("- Started ("),
                  "the clock stands still: the orders wait, and are not to be given again");

            // what was to come after an order was refused at once (Dec 25): one that can't be given at all has a receipt of its own, one the game refused stands in the receipt of the order before it
            b = new OverlapBench(root, "next");
            b.Write(1, "Guard Gwigar, pay Brand and let the army go.");
            b.Answer("{\"say\": \"Done.\", \"carry_out\": true, \"orders\": [{\"lord\": \"lord_a\", \"do\": \"defend\", \"at\": \"castle_M2\", \"then\": {\"do\": \"garrison_plan\", \"at\": \"castle_M2\"}}, {\"lord\": \"lord_b\", \"do\": \"gift\", \"target\": \"lord_c\", \"amount\": 5000, \"then\": {\"do\": \"rest\"}}, "
                     + "{\"lord\": \"lord_d\", \"do\": \"disband\", \"then\": {\"do\": \"besiege\", \"at\": \"castle_S5\"}}, {\"lord\": \"lord_e\", \"do\": \"rest\", \"then\": [{\"do\": \"defend\"}]}, {\"lord\": \"lord_f\", \"do\": \"disband\", \"then\": {\"do\": \"rest\"}}, {\"lord\": \"lord_g\", \"do\": \"disband\", \"then\": {\"do\": \"gift\", \"target\": \"lord_c\", \"amount\": 5, \"then\": {\"do\": \"besiege\", \"at\": \"castle_S5\"}}}]}",
                     () => b.Write(2, "Good.", earlier: new[] { "Guard Gwigar, pay Brand and let the army go." }));
            string Own(int i, string what, string chat, string why) => "09:00:05  poke #-1, then order " + i + " (" + what + "): REFUSED. " + why.Replace("ORDER", "written as its next order in chat-" + chat + ".json, was not given") + ". (The file gave no poke number, so the answer time is unknown.)\n";
            File.AppendAllText(Path.Combine(b.Channel, "receipts.log"), Own(1, "lord_a garrison_plan", "1", "garrison_plan, ORDER: an order for a holding stands by itself") + Own(4, "lord_e a list", "1", "a list, ORDER: \"then\" holds one order")
                               + Own(5, "lord_f garrison_plan", "11", "garrison_plan, ORDER: another answer's") + Own(5, "lord_f rest", "1", "a next order of another day, refused when its turn came"));
            b.Receipt(1, 2, "lord_b gift lord_c", "APPLIED", "Balin gives 5,000 to Brand. His next order (then) was not given: he is a prisoner");
            b.Receipt(1, 3, "lord_d disband", "APPLIED", "Dain's army breaks up. His next order, besiege, was refused: Torndal is ours");
            b.Receipt(1, 5, "lord_f disband", "APPLIED", "Fili's army breaks up. His next order, rest, starts now");
            // two links on: the receipt of the one between is its own and names no answer, so the first one's says it too
            b.Receipt(1, 6, "lord_g disband", "APPLIED", "Kili's army breaks up. His next order, gift, starts now. Further on, his next order, besiege, was refused: Torndal is ours");
            next = b.Answer(OverlapTalk);
            string part = next.Contains("- What was to come after") ? next.Substring(next.IndexOf("- What was to come after", StringComparison.Ordinal)).Replace("\r", "") : "(nothing)";
            Check(next.Contains("Started (4 of 6)") && next.Contains("Not started yet (2 of 6)") && part.StartsWith("- What was to come after these 5 was refused; the orders themselves stand:\n"
                  + "  - defend castle_M2, then garrison_plan castle_M2: lord_a: garrison_plan, written as its next order, was not given: an order for a holding stands by itself.\n"
                  + "  - gift lord_c (5000), then rest: lord_b: His next order (then) was not given: he is a prisoner.\n  - disband, then besiege castle_S5: lord_d: His next order, besiege, was refused: Torndal is ours.\n"
                  + "  - rest, then defend: lord_e: a list, written as its next order, was not given: \"then\" holds one order.\n  - disband, then gift lord_c (5), then besiege castle_S5: lord_g: his next order, besiege, was refused: Torndal is ours.\nDo not give any of these again", StringComparison.Ordinal),
                  "what was to come after an order and was refused at once is named as refused, never as started, and only this answer's (" + part.Split("Do not")[0].Trim() + ")");
        }

        /// <summary>The orders-waiting lines beside it, and receipts that come a moment after the answer.</summary>
        private static void OverlapWaitingTests(string root)
        {
            // the game's own count of waiting orders is of the answers before the last one: the two must not contradict each other
            var b = new OverlapBench(root, "waiting");
            b.Write(1, "Take Torndal.");
            b.Answer(OverlapGifts, () => b.Write(2, "And Elrohir?", earlier: new[] { "Take Torndal." }, ordersWaiting: 3, answersWaiting: 1));
            string next = b.Answer(OverlapTalk);
            Check(next.Contains("Not started yet (all 4)") && next.Contains("when your ruler sent the words below 3 orders you gave before that answer had not started") && !next.Contains("of your last answer"),
                  "orders of older answers waiting too: counted apart from the last answer's, never as the last answer's");
            Check(next.IndexOf("YOUR LAST ANSWER, TO MESSAGE #1, STANDS", StringComparison.Ordinal) < next.IndexOf("ORDERS WAITING FOR THE CLOCK", StringComparison.Ordinal), "the last answer first, then the older orders waiting");

            // a message the game wrote after it took the answer: its own count stands, as before
            b.Write(3, "Well?", ordersWaiting: 4, answersWaiting: 1, history: new[] { "Summer 4, 1089, 09:00 · Ruler: And Elrohir?", "  You: Understood." });
            File.SetLastWriteTimeUtc(Path.Combine(b.Channel, "chat.json"), DateTime.UtcNow.AddSeconds(5));
            next = b.Answer(OverlapTalk);
            Check(!next.Contains("YOUR LAST ANSWER, TO MESSAGE") && next.Contains("so 4 orders of your last answer have not started"), "a message written after the answer reached the game is left as it is");

            // the game's receipts come up to some seconds after the answer: the next message waits for them, not longer than it must
            LieutenantRoom.ReceiptWaitMs = SlowMs;
            long all = 0;
            b = new OverlapBench(root, "late");
            b.Write(1, "Take Torndal.");
            b.Answer(OverlapGifts, () => b.Write(2, "And Elrohir?", earlier: new[] { "Take Torndal." }));
            var game = new Thread(() =>
            {
                Thread.Sleep(400);
                for (int i = 1; i <= 4; i++) b.Receipt(1, i, "lord_x order", i == 4 ? "REFUSED" : "APPLIED", i == 4 ? "he is in a battle" : "done");
                all = System.Diagnostics.Stopwatch.GetTimestamp();
            });
            game.Start();
            next = b.Answer(OverlapTalk);
            long sent = System.Diagnostics.Stopwatch.GetTimestamp();
            bool ended = game.Join(SlowMs);
            double after = Math.Max(0, (sent - all) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);   // from the last receipt to the message sent
            Check(next.Contains("Started (3 of 4)") && next.Contains("Refused (1 of 4)") && next.Contains("he is in a battle") && ended && after < 10_000,
                  "receipts that come a moment after the answer are waited for, and the message goes as soon as all are there (" + Math.Round(after) + " ms after the last)");
            LieutenantRoom.ReceiptWaitMs = 200;
        }

        /// <summary>A load between the two messages: the answer belongs to the game that was left, so it is not brought back.</summary>
        private static void OverlapLoadTests(string root)
        {
            var b = new OverlapBench(root, "load");
            b.Write(1, "Take Torndal.");
            // he loads an earlier save while the answer is being written, and speaks there
            b.Answer(OverlapGifts, () => b.Write(2, "Where is Elrohir?", load: "L2", hours: 50));
            string next = b.Answer(OverlapTalk);
            Check(!next.Contains("YOUR LAST ANSWER, TO MESSAGE") && !next.Contains("besiege castle_S5"), "an earlier save loaded in between: the old answer's orders are not told as standing");
            // and two close messages in the loaded game tell only of the answer given there
            b.Write(3, "Send him home.", load: "L2", hours: 51);
            b.Answer("{\"say\": \"He rides.\", \"carry_out\": true, \"orders\": [{\"lord\": \"lord_R1_4\", \"do\": \"garrison\", \"at\": \"town_R1\"}]}", () => b.Write(4, "And his brother.", earlier: new[] { "Send him home." }, load: "L2", hours: 51));
            next = b.Answer(OverlapTalk);
            Check(next.Contains("YOUR LAST ANSWER, TO MESSAGE #3, STANDS") && next.Contains("garrison town_R1: lord_R1_4") && !next.Contains("besiege castle_S5"), "after the load, only the answer given there is told");
            // the save loaded once more, with orders it did not hold: the game's own word on that stands alone
            b.Write(5, "Go on.", load: "L3", hours: 50);
            JsonObject chat = LieutenantRoom.ReadChat(b.Channel);
            chat["not_in_save"] = new JsonObject { ["save"] = "TEST", ["orders"] = 1, ["answers"] = 1 };
            File.WriteAllText(Path.Combine(b.Channel, "chat.json"), chat.ToJsonString());
            next = b.Answer(OverlapTalk);
            Check(next.Contains("ORDERS THE SAVE DID NOT HOLD") && !next.Contains("YOUR LAST ANSWER, TO MESSAGE"), "a load of a save made before the orders started: told as the save's, not as standing");
        }

        /// <summary>When a message counts as written without the last answer, and what becomes of the words.</summary>
        private static void OverlapWhenTests(string root)
        {
            // three in a row: the second's answer is missed by the third, though the game has already cleared the first's words
            var b = new OverlapBench(root, "three");
            b.Write(1, "One.");
            b.Answer(OverlapTalk, () => b.Write(2, "Take Torndal.", earlier: new[] { "One." }));
            b.Answer(OverlapGifts, () => b.Write(3, "Three."));
            string next = b.Answer(OverlapTalk);
            Check(next.Contains("YOUR LAST ANSWER, TO MESSAGE #2, STANDS") && next.Contains("It gave 4 orders") && !next.Contains("TO MESSAGE #1"), "three messages in a row: the third is told of the second's answer");

            // two sent during one answer: only the words that answer did not see are still said just before
            b = new OverlapBench(root, "two-in-one");
            b.Write(1, "Take Torndal.");
            b.Answer(OverlapGifts, () => b.Write(3, "Three.", earlier: new[] { "Take Torndal.", "Two." }));
            next = b.Answer(OverlapTalk);
            Check(next.Contains("(said just before) \"Two.\"") && !next.Contains("(said just before) \"Take Torndal.\"") && next.Contains("TO MESSAGE #1, STANDS"),
                  "two messages sent during one answer: the words never answered are still said just before, those answered are not");

            // an answer that never came (the call failed): its words still wait, and nothing is said to stand
            b = new OverlapBench(root, "failed");
            b.Write(1, "Take Torndal.");
            b.Answer("no JSON here", () => b.Write(2, "Well?", earlier: new[] { "Take Torndal." }));
            next = b.Answer(OverlapTalk);
            Check(next.Contains("(said just before) \"Take Torndal.\"") && !next.Contains("YOUR LAST ANSWER, TO MESSAGE"), "a call that failed answered nothing: its words are still said just before");

            // the message written to disk late, after the answer: the conversation it carries has the words and not their answer
            b = new OverlapBench(root, "late-file");
            b.Write(1, "Take Torndal.");
            b.Answer(OverlapGifts);
            b.Write(2, "Three.", history: new[] { "Summer 4, 1089, 09:00 · Ruler: Take Torndal." }, taken: -1);
            File.SetLastWriteTimeUtc(Path.Combine(b.Channel, "chat.json"), DateTime.UtcNow.AddSeconds(5));
            next = b.Answer(OverlapTalk);
            Check(next.Contains("YOUR LAST ANSWER, TO MESSAGE #1, STANDS"), "a message composed before the answer and written to disk after it is known by the last answer the game had taken");

            // a conversation that begins anew between the two (its record lost, or a handover) opens with the missed words and answer too
            b = new OverlapBench(root, "anew", record: false);
            b.Write(1, "Take Torndal.");
            b.Answer(OverlapGifts, () => b.Write(2, "And Elrohir?", earlier: new[] { "Take Torndal." }, history: new[] { "Summer 3, 1089, 09:00 · Ruler: Good morning.", "  You: My lord." }));
            next = b.Answer(OverlapTalk);
            Check(next.StartsWith("A NEW CONVERSATION WITH YOUR RULER BEGINS", StringComparison.Ordinal) && next.Contains(" · Ruler: Take Torndal.") && next.Contains("  You: Given: Thranduil pays both.") && next.Contains("YOUR LAST ANSWER, TO MESSAGE #1, STANDS"),
                  "a conversation begun anew between the two holds the missed words, the answer, and what it gave");

            // a fresh call per message (memory not continuous) has the answer in its conversation so far
            b = new OverlapBench(root, "fresh", continuous: false);
            b.Write(1, "Take Torndal.");
            b.Answer(OverlapGifts, () => b.Write(2, "And Elrohir?", earlier: new[] { "Take Torndal." }, history: new[] { "Summer 3, 1089, 09:00 · Ruler: Good morning.", "  You: My lord." }));
            next = b.Answer(OverlapTalk);
            int said = next.IndexOf(" · Ruler: Take Torndal.", StringComparison.Ordinal), told = next.IndexOf("  You: Given: Thranduil pays both.", StringComparison.Ordinal);
            Check(said > next.IndexOf("  You: My lord.", StringComparison.Ordinal) && told > said && next.Contains("YOUR LAST ANSWER, TO MESSAGE #1, STANDS"),
                  "a call with the whole conversation in its message has the missed words and answer at its end");
        }

        /// <summary>
        /// The game says which answer it took last, and only that decides (Dec 23, the first repair). Watch news that comes while an answer is awaited cuts the conversation a message
        /// carries at the news, so it holds the words before and not their answer, though the ruler has read it: on Dec 21 his yes to #429's proposal, #430, would have been lost so.
        /// </summary>
        private static void OverlapTakenTests(string root)
        {
            string answer = "{\"say\": \"They meet at Gwigar. Shall I call them into your army?\", \"carry_out\": true, \"orders\": [{\"lord\": \"lord_M6_5\", \"do\": \"garrison\", \"at\": \"castle_M2\"}], "
                            + "\"propose\": [{\"do\": \"my_army\", \"lords\": [\"lord_M6_5\"]}]}";
            const string his = "{\"chat\": 1, \"say\": \"They meet at Gwigar. Shall I call them into your army?\", \"orders\": [{\"do\": \"my_army\", \"lords\": [\"lord_M6_5\"]}]}";
            foreach (int? taken in new int?[] { 1, null })
            {
                string which = taken != null ? "" : ", from a game that does not say which answer it took";
                var b = new OverlapBench(root, "news-" + (taken ?? 0));
                b.Write(1, "Merge the forces.", taken: taken != null ? 0 : null);
                b.Answer(answer);
                // the game took the answer, then he wrote; watch news had come in between, so the conversation is cut before the answer
                b.Write(2, "Yes, do it.", ordersWaiting: 1, answersWaiting: 1, pending: his, history: new[] { "Summer 4, 1089, 09:00 · Ruler: Merge the forces." }, taken: taken);
                File.SetLastWriteTimeUtc(Path.Combine(b.Channel, "chat.json"), DateTime.UtcNow.AddSeconds(5));
                string next = b.Answer(OverlapTalk);
                Check(!next.Contains("YOUR LAST ANSWER, TO MESSAGE") && next.Contains("YOUR PROPOSAL WAITING FOR YOUR RULER'S ANSWER (from message #1)") && !next.Contains("is a yes to it"),
                      "an answer he has read is not taken for missed when watch news cut the conversation, so his yes answers its proposal" + which);
                Check(next.Contains("so 1 order of your last answer has not started"), "and its waiting orders are its own, not an older answer's" + which);
            }

            // the game's word decides against the other signs too: it had taken the answer, whatever the file's time
            var c = new OverlapBench(root, "taken");
            c.Write(1, "Take Torndal.", taken: 0);
            c.Answer(OverlapGifts, () => c.Write(2, "And Elrohir?", earlier: new[] { "Take Torndal." }, taken: 0));
            Check(c.Answer(OverlapTalk).Contains("YOUR LAST ANSWER, TO MESSAGE #1, STANDS"), "an answer the game had not taken is missed, by its word");

            // a receipt the game writes at a load names the answer's file and no poke (Dec 23): read as the refusal it is
            c = new OverlapBench(root, "left");
            c.Write(1, "Take Torndal.", taken: 0);
            c.Answer(OverlapGifts, () => c.Write(2, "And Elrohir?", earlier: new[] { "Take Torndal." }, taken: 0));
            File.AppendAllText(Path.Combine(c.Channel, "receipts.log"), "09:00:05  chat-1.json order 2 (lord_M1_1 gift lord_E7_1): REFUSED. it is of chat-1.json, from before the game was loaded again, and was still waiting for the game's clock then, so it was not carried out.\n");
            string left = c.Answer(OverlapTalk);
            Check(left.Contains("Refused (1 of 4)") && left.Contains("gift lord_E7_1 (50000): lord_M1_1: it is of chat-1.json, from before the game was loaded again") && left.Contains("Not started yet (3 of 4)"), "a receipt without a poke number is read too");

            // an answer of tools, letters or acts alone: waited for, and its refusals told
            c = new OverlapBench(root, "tools");
            c.Write(1, "Write to Rohan, and keep that sweep.", taken: 0);
            c.Answer("{\"say\": \"Done.\", \"carry_out\": true, \"tools\": [{\"name\": \"broken_sweep\", \"keep\": true}], \"letters\": [{\"to\": \"rohan\", \"text\": \"Hold.\"}], \"diplomacy\": [{\"act\": \"peace\", \"with\": \"rhun\"}]}",
                     () => c.Write(2, "Good.", earlier: new[] { "Write to Rohan, and keep that sweep." }, taken: 0));
            File.AppendAllText(Path.Combine(c.Channel, "receipts.log"), "09:00:05  poke #-1, chat-1.json tool 1 (broken_sweep): REFUSED. its start names no state.\n09:00:05  poke #-1, chat-1.json letter 1 (to rohan): SENT. it goes to Theoden.\n");
            string told = c.Answer(OverlapTalk);
            Check(told.Contains("- the tool broken_sweep: refused: its start names no state.") && told.Contains("- the letter to rohan: taken.") && told.Contains("- the diplomatic act peace rhun: no word from the game yet."),
                  "an answer's tools, letters and diplomatic acts are told with what became of each");
        }

        /// <summary>The proposals: the one he had before him, and the one he had not read.</summary>
        private static void OverlapProposalTests(string root)
        {
            const string older = "{\"chat\": 0, \"say\": \"Iminyar could sell his loot. Shall he?\", \"orders\": [{\"lord\": \"lord_M6_1\", \"do\": \"sell\", \"at\": \"town_M2\"}]}";
            // the answer gave orders and proposed: his words can only answer the older proposal
            var b = new OverlapBench(root, "proposal");
            b.Write(1, "Yes, he can sell.", pending: older);
            string answer = "{\"say\": \"He sells. Shall Svana hold Stranding?\", \"carry_out\": true, \"orders\": [{\"lord\": \"lord_M6_1\", \"do\": \"sell\", \"at\": \"town_M2\"}], "
                            + "\"propose\": [{\"lord\": \"lord_S9_2\", \"do\": \"garrison\", \"at\": \"town_S2\"}], \"letters\": [{\"to\": \"rohan\", \"text\": \"Hold.\"}]}";
            b.Answer(answer, () => b.Write(2, "Yes, do it.", earlier: new[] { "Yes, he can sell." }, pending: older));
            string next = b.Answer(OverlapTalk);
            Check(next.Contains("THE PROPOSAL YOUR RULER HAD BEFORE HIM WHEN HE WROTE (from message #0; your answer to #1 has since dealt with it)") && !next.Contains("YOUR PROPOSAL WAITING FOR YOUR RULER'S ANSWER")
                  && next.Contains("nothing in his words is a yes to it") && next.Contains("\"lord_S9_2\"") && next.Contains("- the letter to rohan: no word from the game yet."),
                  "the older proposal is the one his words can answer; the new one, which he had not read, is told apart");

            // an answer of words alone changes nothing: the proposal waits as before
            b = new OverlapBench(root, "proposal-waits");
            b.Write(1, "Where is Iminyar?", pending: older);
            b.Answer(OverlapTalk, () => b.Write(2, "Yes, he can sell.", earlier: new[] { "Where is Iminyar?" }, pending: older));
            next = b.Answer(OverlapTalk);
            Check(next.Contains("YOUR PROPOSAL WAITING FOR YOUR RULER'S ANSWER (from message #0)") && next.Contains("It gave no orders.") && !next.Contains("Do not give any of these again"), "after an answer of words alone the proposal still waits");

            // an answer to its watches gives nothing: what it would have given is a proposal he has not read
            b = new OverlapBench(root, "watch");
            b.Write(1, "", kind: "watch");
            b.Answer(OverlapGifts, () => b.Write(2, "What news?"));
            next = b.Answer(OverlapTalk);
            Check(next.Contains("TO MESSAGE #1, STANDS") && next.Contains("It gave no orders.") && next.Contains("It proposed what follows") && next.Contains("\"castle_S5\"") && next.Contains("No other proposal of yours is waiting."),
                  "an answer to its watches gave nothing: its orders are told as a proposal he had not read");
        }
    }
}
