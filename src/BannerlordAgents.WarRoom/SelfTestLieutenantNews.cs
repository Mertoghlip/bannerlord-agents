using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// Order news in my lieutenant's messages (Dec 30; lieutenant.news-none-lost, contract order-news): what the game drew together stands under a heading of its own in every kind of message,
        /// the receipts hold none of it and say how many more there are, and a message without an answer has told nothing. No real call.
        /// </summary>
        private static void LieutenantNewsTests(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
            int oldWait = LieutenantRoom.ReceiptWaitMs;
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", Path.Combine(root, "news-data"));
            Room.RootOverride = Path.Combine(root, "news-data");
            PastTalk.ProjectsRoot = Path.Combine(root, "news-projects");
            LieutenantRoom.ReceiptWaitMs = 0;
            try
            {
                const string relief = "GRAVE, Summer 6, 1091, 04:00 · A relief is coming to Nanduhirion: 42 enemy lords and armies. (the same for 35 lords: Imák, Táli and 33 others)", waited = "Summer 6, 1091, 03:00 · Imák waited 36 hours near Nanduhirion; 5 of 6 lords came. Besieging now.";
                const string head = "ORDER NEWS SINCE YOUR LAST ANSWER", talk = "{\"say\": \"Understood.\"}";
                void Tell(OverlapBench at, params string[] news)
                {
                    string file = Path.Combine(at.Channel, "chat.json");
                    var chat = (JsonObject)JsonNode.Parse(File.ReadAllText(file));
                    chat["order_news"] = new JsonArray(news.Select(l => (JsonNode)l).ToArray());
                    File.WriteAllText(file, chat.ToJsonString());
                }
                int At(string m, string what) => m.IndexOf(what, StringComparison.Ordinal);
                bool Holds(string m) => m.Contains("\n" + head) && m.Contains("\n- " + relief) && m.Contains("\n- " + waited) && At(m, relief) < At(m, waited) && At(m, "WHAT BECAME OF ORDERS") < At(m, head);

                // the first of a conversation, my words, a wake, and a conversation of single calls
                var b = new OverlapBench(root, "news");
                b.Write(1, "How do we stand?");
                Tell(b, relief, waited);
                string first = b.Answer(talk);
                b.Write(2, "And now?", taken: 1);   // as the game says it: told only by the files' times, a message written in the same instant as the answer can pass for one sent before it
                Tell(b, relief, waited);
                string later = b.Answer(talk);
                b.Write(3, "", kind: "watch", taken: 2);
                Tell(b, relief, waited);
                string wake = b.Answer(talk);
                var single = new OverlapBench(root, "news-single", continuous: false);
                single.Write(1, "How do we stand?");
                Tell(single, relief, waited);
                string alone = single.Answer(talk);
                var other = new OverlapBench(root, "news-wake");
                other.Write(1, "", kind: "watch");
                Tell(other, relief, waited);
                string firstWake = other.Answer(talk);
                Check(first.StartsWith("A NEW CONVERSATION", StringComparison.Ordinal) && Holds(first) && Holds(later) && !later.Contains("A NEW CONVERSATION") && Holds(wake) && wake.Contains("NO WORDS FROM YOUR RULER") && Holds(alone) && Holds(firstWake),
                      "order news stands under a heading of its own, the gravest first, in every kind of message: the first of a conversation, my words, a wake, a call by itself");
                Check(At(later, head) < At(later, "YOUR RULER SAYS") && later.Contains("News is no order"), "it comes before my words, with a word that it is no order");
                b = new OverlapBench(root, "news-none");
                b.Write(1, "How do we stand?");
                string none = b.Answer(talk);
                b.Write(2, "And now?");
                Tell(b);
                Check(!none.Contains(head) && !b.Answer(talk).Contains(head), "without order news there is no such heading");

                // a message written before the last answer was taken: what that one told isn't told again, but a line that only counts can stand for other pieces now
                const string counts = "3 more lines are not shown, older than these and none of them grave: 3 on food. All of it stands word for word in conversation.txt.";
                b = new OverlapBench(root, "news-counts");
                b.Write(1, "How do we stand?");
                Tell(b, relief, counts);
                string toldFirst = b.Answer(talk);
                b.Write(2, "And now?", taken: 0);
                Tell(b, relief, waited, counts);
                string toldThen = b.Answer(talk);
                Check(toldFirst.Contains(relief) && toldFirst.Contains(counts) && toldThen.Contains("TO MESSAGE #1, STANDS") && !toldThen.Contains(relief) && toldThen.Contains(waited) && toldThen.Contains(counts), "what was told isn't told twice, but the line that counts the rest always is");

                // lieutenant.old-sieges
                b = new OverlapBench(root, "news-sieges");
                b.Write(1, "How do we stand?");
                string chatFile = Path.Combine(b.Channel, "chat.json");
                var withSieges = (JsonObject)JsonNode.Parse(File.ReadAllText(chatFile));
                withSieges["sieges_without_limit"] = new JsonArray("Stonewall [castle_stonewall]: Harl [lord_harl], Brenna [lord_brenna]");
                File.WriteAllText(chatFile, withSieges.ToJsonString());
                string sieges = b.Answer(talk);
                b.Write(2, "And now?");
                Check(sieges.Contains("\nSIEGES UNDER WAY WITHOUT A LIMIT") && sieges.Contains("\n- Stonewall [castle_stonewall]: Harl") && sieges.Contains("Nothing changes without their word") && !b.Answer(talk).Contains("SIEGES UNDER WAY"), "sieges a loaded save holds without a limit are named, and only in a message that has them");

                // the receipts: hundreds of lines of orders speaking between them
                string log = Path.Combine(b.Channel, "receipts.log");
                void Speaks(int many) => File.AppendAllText(log, string.Concat(Enumerable.Range(0, many).Select(i => "09:00:0" + i % 10 + (i % 3 == 0 ? "  order ended: Imák's rest ended: Besieging now.\n" : "  tool: Imák waited " + i + " hours near Nanduhirion; 5 of 6 lords came. Besieging now.\n"))));
                b.Receipt(2, 1, "lord_M1_1 gift lord_E6_1", "APPLIED", "Thranduil gives 50,000 to Flói");
                Speaks(300);
                b.Receipt(2, 2, "lord_M6_5 besiege", "REFUSED", "he is in a battle");
                Speaks(300);
                b.Write(3, "Well?");
                string receipts = b.Answer(talk);
                Check(receipts.Contains("Thranduil gives 50,000 to Flói") && receipts.Contains("he is in a battle") && !receipts.Contains("tool: ") && !receipts.Contains("order ended: ") && !receipts.Contains("Besieging now") && !receipts.Contains("not shown here"),
                      "WHAT BECAME OF ORDERS: both receipts since the last answer, though six hundred lines of order news stand around them, and none of those");
                Speaks(40);
                b.Write(4, "Good.");
                Check(b.Answer(talk).Contains("- Nothing new."), "only order news since: no receipt is new");
                File.AppendAllText(log, "09:00:05  order done: Harl's join ended: joined Brenna's army.\n");
                Speaks(5);   // so few that the last line shown before doesn't come again word for word
                b.Write(5, "Is he there?");
                Check(b.Answer(talk).Contains("Harl's join ended: joined Brenna's army"), "an ending that is no order news stands among the receipts");
                for (int i = 1; i <= 75; i++) b.Receipt(4, i, "lord_" + i + " defend", "APPLIED", "number " + i + " of all");
                b.Write(6, "And?");
                string many = b.Answer(talk);
                Check(many.Contains("(15 older ones since then not shown here: receipts.log has them)") && !many.Contains("number 15 of all") && many.Contains("number 16 of all") && many.Contains("number 75 of all"),
                      "more receipts than a message shows: the newest, and how many more there are");
                // a conversation from before Dec 30 may have been shown a line of order news last
                b = new OverlapBench(root, "news-new");
                Speaks2(b, 30);
                b.Receipt(1, 1, "lord_a defend", "APPLIED", "the only one");
                b.Write(1, "Hm?");
                string opened = b.Answer(talk);
                Check(opened.Contains("the only one") && !opened.Contains("an older order ended") && !opened.Contains("tool: "), "a new conversation: the last receipts, looked for behind the order news");

                // no answer: nothing is told
                b.Receipt(1, 2, "lord_b defend", "REFUSED", "he is a prisoner");
                b.Write(2, "Say.");
                Check(b.Answer("no answer at all").Contains("Reply again") && b.Prompts[b.Prompts.Count - 2].Contains("he is a prisoner"), "the message brought the receipt, and no answer to it could be read");
                b.Write(3, "Say!");
                string again = b.Answer(talk);
                Check(again.Contains("he is a prisoner") && !again.Contains("the only one"), "so the next message brings that receipt again, and not those told before");
                b.Write(4, "Thanks.");
                Check(!b.Answer(talk).Contains("he is a prisoner"), "answered, it is told");

                // a message sent before the last answer had reached the game: what that answer's message told isn't told again
                b = new OverlapBench(root, "news-close");
                b.Write(1, "Take Torndal.", taken: -1);
                Tell(b, relief);
                b.Answer(talk, () => { b.Write(2, "And be quick.", earlier: new[] { "Take Torndal." }, taken: -1); Tell(b, relief, waited); });
                string close = b.Answer(talk);
                Check(close.Contains(head) && close.Contains(waited) && !close.Contains(relief), "two messages close together: the second brings only the order news that the first one's answer hadn't read");
            }
            finally
            {
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                Room.RootOverride = oldRoot;
                PastTalk.ProjectsRoot = oldProjects;
                LieutenantRoom.ReceiptWaitMs = oldWait;
                Claude.Fake = null;
            }

            static void Speaks2(OverlapBench at, int many) => File.AppendAllText(Path.Combine(at.Channel, "receipts.log"), string.Concat(Enumerable.Range(0, many).Select(i => "09:00:01  tool: Imák is taken aback, " + i + " times.\n")));
        }
    }
}
