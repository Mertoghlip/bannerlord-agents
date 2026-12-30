using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// The war room's side of the unit order-news (ontology/contracts/order-news.md, "On the way"; lieutenant.news-none-lost, .news-beyond): the lines of chat.json's order_news stand in
        /// every kind of message under a heading of their own, whole and in their order, and WHAT BECAME OF ORDERS keeps the game's receipts, without the order news that receipts.log has
        /// too (its lines "tool: " and "order ended: "), and says how many it doesn't show. No real call: the stand-in for Claude Code of the overlap checks answers.
        /// </summary>
        private static void OrderNewsTests(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
            int oldWait = LieutenantRoom.ReceiptWaitMs;
            string data = Path.Combine(root, "order-news-data");
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            PastTalk.ProjectsRoot = Path.Combine(root, "order-news-projects");
            LieutenantRoom.ReceiptWaitMs = 50;
            try
            {
                NewsInEveryMessage(root);
                NewsWhole(root);
                NewsToldOnce(root);
                NewsThatLooksAlike(root);
                ReceiptsWithoutNews(root);
                ReceiptsCounted(root);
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

        private const string NewsHeading = "ORDER NEWS SINCE YOUR LAST ANSWER", ReceiptsHeading = "WHAT BECAME OF ORDERS";

        /// <summary>The game writes a message (chat.json) with this order news; refused: what the game refused, for a message without words of mine; taken: the last answer the game had taken by then.</summary>
        private static JsonObject NewsChat(OverlapBench b, int n, string said, string[] news, string[] refused = null, int? taken = null)
        {
            JsonNode[] All(string[] of) => of.Select(x => (JsonNode)x).ToArray();
            var chat = new JsonObject
            {
                ["number"] = n, ["said"] = said, ["earlier"] = new JsonArray(), ["hours"] = 100 + n, ["date"] = "Summer 4, 1089, 09:00", ["campaign"] = "camp", ["realm"] = "player", ["load_id"] = "L1",
                ["history"] = new JsonArray("Summer 3, 1089, 08:00 \u00b7 Ruler: Hold the fords.", "  You: They are held."), ["history_total"] = 2, ["orders_waiting"] = 0, ["answers_waiting"] = 0,
                ["kind"] = refused == null ? "words" : "watch", ["pending"] = null, ["order_news"] = news == null ? null : new JsonArray(All(news))
            };
            if (refused != null) chat["refused"] = new JsonArray(All(refused));
            if (taken != null) chat["answer_taken"] = taken.Value;
            File.WriteAllText(Path.Combine(b.Channel, "chat.json"), chat.ToJsonString());
            return chat;
        }

        /// <summary>The lines under a heading, up to the next empty one, on asking with the heading itself (null: no such heading, or it stands there more than once).</summary>
        private static List<string> Under(string message, string heading, bool withIt = false)
        {
            string[] lines = message.Replace("\r", "").Split('\n');
            int[] at = Enumerable.Range(0, lines.Length).Where(i => lines[i].StartsWith(heading, StringComparison.Ordinal)).ToArray();
            return at.Length != 1 ? null : lines.Skip(at[0] + (withIt ? 0 : 1)).TakeWhile(l => l.Trim().Length > 0).ToList();
        }

        /// <summary>What is wrong with the order news of a message (null: every line stands under the heading, whole, once and in its order).</summary>
        private static string NewsWrong(string message, string[] news)
        {
            List<string> under = Under(message, NewsHeading);
            if (under == null) return "the heading stands there " + Regex.Matches(message, NewsHeading).Count + " times";
            int from = 0;
            foreach (string l in news)
            {
                int at = under.FindIndex(from, x => x.Contains(l, StringComparison.Ordinal));
                if (at < 0) return "not under it, not whole or not in its place: " + (l.Length > 90 ? l.Substring(0, 90) + "..." : l);
                from = at + 1;
            }
            return news.FirstOrDefault(l => under.Count(x => x.Contains(l, StringComparison.Ordinal)) > 1) is string twice ? "it stands there more than once: " + twice : null;
        }

        private static readonly string[] ThreeNews =
        {
            "Summer 6, 13:00: A relief is coming to Nanduhirion: 42 enemy lords and armies within 15 of it or heading for it, strength 19,156 together, against your side's 18,225 at the siege.",
            "Summer 5, 09:00: Idren, Lek, Galyk and 3 more waited 36 hours near Nanduhirion; 5 of 6 lords came. Besieging now.",
            "And 23 more: 20 of lords rested, 3 of orders done. All of them stand word for word in the conversation's file (conversation.txt)."
        };

        private static void NewsInEveryMessage(string root)
        {
            string[] refused = { "Of the 2 orders in your answer to message #2 the game refused 1: Dain is a prisoner." };
            string[] Other(int n) => new[] { "Summer 7, 0" + n + ":00: Westoft is besieged by strength 1,64" + n + ", too strong for Lek to break." };
            // one conversation: its first message, a later one, a wake, and my words after it
            var b = new OverlapBench(root, "news-kinds");
            NewsChat(b, 1, "How do we stand?", ThreeNews);
            string first = b.Answer(OverlapTalk);
            Check(first.Contains("A NEW CONVERSATION WITH YOUR RULER BEGINS") && NewsWrong(first, ThreeNews) == null, "contract On the way: the first message of a new conversation has the order news under its heading (" + (NewsWrong(first, ThreeNews) ?? "all three lines") + ")");
            NewsChat(b, 2, "And now?", Other(2));
            string later = b.Answer(OverlapTalk);
            Check(!later.Contains("A NEW CONVERSATION WITH YOUR RULER BEGINS") && NewsWrong(later, Other(2)) == null, "contract On the way: a later message of my words has it too (" + (NewsWrong(later, Other(2)) ?? "its line") + ")");
            Check(!later.Contains("19,156"), "lieutenant.news-answered: and only its own, none of the message before");
            NewsChat(b, 3, "", Other(3), refused);
            string wake = b.Answer(OverlapTalk);
            Check(wake.Contains("NO WORDS FROM YOUR RULER") && !wake.Contains("A NEW CONVERSATION WITH YOUR RULER BEGINS") && NewsWrong(wake, Other(3)) == null, "contract On the way: so has a wake, a message without words of mine (" + (NewsWrong(wake, Other(3)) ?? "its line") + ")");
            Check(wake.Contains(refused[0]) && wake.TrimEnd().EndsWith("waits for their yes.", StringComparison.Ordinal), "lieutenant.news-no-new-right: a wake with order news still tells what woke it, and that what it would do only waits for my yes");
            NewsChat(b, 4, "Good.", null);
            string without = b.Answer(OverlapTalk);
            Check(!without.Contains("besieged by strength") && !without.Contains("19,156"), "contract On the way: order_news null: the message has none");
            NewsChat(b, 5, "Good.", new string[0]);
            Check(!b.Answer(OverlapTalk).Contains("besieged by strength"), "contract On the way: nor with an empty list");
            // the first message of a new conversation is a wake
            b = new OverlapBench(root, "news-wake-first");
            NewsChat(b, 6, "", ThreeNews, refused);
            wake = b.Answer(OverlapTalk);
            Check(wake.Contains("A NEW CONVERSATION WITH YOUR RULER BEGINS") && wake.Contains("NO WORDS FROM YOUR RULER") && NewsWrong(wake, ThreeNews) == null, "contract On the way: a wake that begins a conversation has it (" + (NewsWrong(wake, ThreeNews) ?? "all three lines") + ")");
            // a call for each message, no conversation
            b = new OverlapBench(root, "news-fresh", continuous: false);
            NewsChat(b, 7, "How do we stand?", ThreeNews);
            string fresh = b.Answer(OverlapTalk);
            NewsChat(b, 8, "", Other(8), refused);
            wake = b.Answer(OverlapTalk);
            Check(NewsWrong(fresh, ThreeNews) == null && NewsWrong(wake, Other(8)) == null, "contract On the way: a lieutenant without one conversation gets it with my words and with a wake (" + (NewsWrong(fresh, ThreeNews) ?? NewsWrong(wake, Other(8)) ?? "both") + ")");
            // the same, as the message is made
            string made = LieutenantRoom.Message(NewsChat(b, 9, "How do we stand?", ThreeNews), new List<JsonObject>(), "THE REPORT", new List<string> { "09:00:05  poke #-1, chat-3.json order 1 (lord_a besiege): APPLIED. Dain besieges Torndal." });
            Check(NewsWrong(made, ThreeNews) == null && made.Contains("THE CONVERSATION IN THIS SAVE SO FAR") && made.Contains("They are held.") && made.TrimEnd().EndsWith("\"How do we stand?\"", StringComparison.Ordinal)
                  && Under(made, ReceiptsHeading)?.Any(l => l.Contains("Dain besieges Torndal")) == true, "contract LieutenantRoom.Message: the order news beside our talk, the receipts and my words, which still end it (" + (NewsWrong(made, ThreeNews) ?? "all there") + ")");
        }

        private static void NewsWhole(string root)
        {
            // 200 grave lines, thirty others and the count; one of them very long, one with signs of its own
            string[] Many(int day) => Enumerable.Range(1, 200).Select(i => "Summer " + day + ", 13:00: Place" + i + "x is besieged by strength " + (1000 + i) + ", too strong for Lek to break.").Concat(Enumerable.Range(1, 30).Select(i => "Summer " + day + ", 09:00: Lord" + i + "x rested 5 days at Dale."))
                .Concat(new[] { "Summer " + day + ", 08:00: Decide on the storm of Nanduhirion: " + string.Join(" ", Enumerable.Repeat("a storm begun now would last long", 90)) + " (the end of it).", "Summer " + day + ", 07:00: \u00c6lfwynn \"the {0} old\" \u00b7 100% <b>", "And 512 more since Summer " + day + ", 01:00: 512 of lords rested. All of them stand in conversation.txt." }).ToArray();
            string[] many = Many(6), more = Many(7), most = Many(8);   // each message has news of its own
            var b = new OverlapBench(root, "news-many");
            NewsChat(b, 1, "How do we stand?", many);
            string first = b.Answer(OverlapTalk);
            NewsChat(b, 2, "And now?", more);
            string later = b.Answer(OverlapTalk);
            NewsChat(b, 3, "", most, new[] { "The game refused 1." });
            string wake = b.Answer(OverlapTalk);
            Check(NewsWrong(first, many) == null, "lieutenant.news-beyond: " + many.Length + " lines, 200 of them grave, are all in the message, each whole and in its order (" + (NewsWrong(first, many) ?? "all") + ")");
            Check(NewsWrong(later, more) == null && NewsWrong(wake, most) == null, "lieutenant.news-beyond: in a later message and in a wake as well (" + (NewsWrong(later, more) ?? NewsWrong(wake, most) ?? "all") + ")");
        }

        /// <summary>
        /// The game may write a message before the last answer has reached it (answer_taken in chat.json, the last answer it had taken, is below that one), so with news that answer has already
        /// told: the war room leaves that out, and nothing else. News in a message written after the answer was taken is there because the game sends it, and is told.
        /// </summary>
        private static void NewsToldOnce(string root)
        {
            string[] ten = Enumerable.Range(1, 10).Select(i => "Summer 6, 1" + i % 10 + ":00: Place" + i + "x is besieged by strength " + (1000 + i) + ", too strong for Lek to break.").ToArray(), three = ten.Take(3).ToArray(), seven = ten.Skip(3).ToArray();
            string Again(string message, string[] told) => told.FirstOrDefault(l => message.Contains(l, StringComparison.Ordinal));
            foreach (bool continuous in new[] { true, false })
            {
                string how = continuous ? "" : ", without one conversation";
                var b = new OverlapBench(root, "news-once-" + continuous, continuous);
                NewsChat(b, 1, "How do we stand?", three);
                b.Answer(OverlapTalk);
                NewsChat(b, 2, "And now?", ten, taken: 0);
                string next = b.Answer(OverlapTalk);
                Check(Again(next, three) == null, "lieutenant.news-answered: a line whose message was answered isn't told a second time in a message written before that answer had come" + how + " (" + (Again(next, three) ?? "none of the three") + ")");
                Check(NewsWrong(next, seven) == null, "lieutenant.news-none-lost: of ten lines three were answered: the seven others all come, whole and in their order" + how + " (" + (NewsWrong(next, seven) ?? "all seven") + ")");
                // the game had taken that answer and sends the lines all the same: it has its reason
                b = new OverlapBench(root, "news-sent-again-" + continuous, continuous);
                NewsChat(b, 1, "How do we stand?", three);
                b.Answer(OverlapTalk);
                NewsChat(b, 2, "And now?", ten, taken: 1);
                next = b.Answer(OverlapTalk);
                Check(NewsWrong(next, ten) == null, "contract On the way: news the game sends after it took the answer is told, also the lines that answer had" + how + " (" + (NewsWrong(next, ten) ?? "all ten") + ")");
                // nobody answered: a call that failed, and an answer that couldn't be read
                b = new OverlapBench(root, "news-failed-" + continuous, continuous);
                Func<string, string, CallResult> answers = Claude.Fake;
                Claude.Fake = (prompt, session) => new CallResult { Ok = false, Error = "made up: no answer came", Raw = "" };
                NewsChat(b, 1, "How do we stand?", three);
                b.Room.Answer(LieutenantRoom.ReadChat(b.Channel));
                Claude.Fake = answers;
                NewsChat(b, 2, "And now?", ten, taken: 0);
                int asked = b.Prompts.Count;
                b.Answer("no JSON here");
                next = b.Prompts[asked];   // the message itself; after it the war room asks once more for an answer it can read
                Check(NewsWrong(next, ten) == null, "lieutenant.news-answered: a line whose message got no answer is told again" + how + " (" + (NewsWrong(next, ten) ?? "all ten") + ")");
                NewsChat(b, 3, "Well?", ten, taken: 0);
                next = b.Answer(OverlapTalk);
                Check(NewsWrong(next, ten) == null, "lieutenant.news-answered: and so is one whose message's answer couldn't be read" + how + " (" + (NewsWrong(next, ten) ?? "all ten") + ")");
                NewsChat(b, 4, "Good.", ten, taken: 2);
                next = b.Answer(OverlapTalk);
                Check(Again(next, ten) == null, "lieutenant.news-answered: answered at last, it isn't told again in a message written before that answer had come" + how + " (" + (Again(next, ten) ?? "none of the ten") + ")");
            }
        }

        /// <summary>News that only looks like what was answered is new: the same words with a later hour, another number or a higher count.</summary>
        private static void NewsThatLooksAlike(string root)
        {
            const string relief = "Summer 6, 13:00: A relief is coming to Nanduhirion: 42 enemy lords and armies within 15 of it or heading for it, strength 19,156 together, against your side's 18,225 at the siege. (the same 35 times)";
            const string waited = "Summer 5, 09:00: Idren, Lek, Galyk and 3 more waited 36 hours near Nanduhirion; 5 of 6 lords came. Besieging now. (the same 6 times)";
            const string rest = "And 7 more since Summer 5, 01:00: 7 of lords rested. All of them stand word for word in the conversation's file (conversation.txt).";
            foreach (bool continuous in new[] { true, false })
                foreach ((string what, string line) in new[]
                {
                    ("a later hour", relief.Replace("Summer 6, 13:00", "Summer 6, 14:00")), ("a later day", relief.Replace("Summer 6, 13:00", "Summer 7, 13:00")), ("another number", relief.Replace("19,156", "19,157")), ("a higher count", relief.Replace("35 times", "36 times")),
                    ("one lord more in the count of the others", waited.Replace("3 more", "4 more")), ("a line drawn together that has grown by one piece", waited.Replace("the same 6 times", "the same 7 times")), ("one more that isn't shown", rest.Replace("7 more", "8 more").Replace("7 of", "8 of")),
                    ("the same count since a later hour", rest.Replace("Summer 5, 01:00", "Summer 6, 14:00"))
                })
                {
                    var b = new OverlapBench(root, "news-alike-" + continuous + "-" + what.Replace(' ', '-').Replace("'", ""), continuous);
                    NewsChat(b, 1, "How do we stand?", new[] { relief, waited, rest });
                    b.Answer(OverlapTalk);
                    NewsChat(b, 2, "And now?", new[] { line }, taken: 0);
                    string next = b.Answer(OverlapTalk);
                    Check(NewsWrong(next, new[] { line }) == null, "lieutenant.news-none-lost: the same words with " + what + " are new, so they are told" + (continuous ? "" : ", without one conversation") + " (" + (NewsWrong(next, new[] { line }) ?? "told") + ")");
                }
            // the line that counts what isn't shown can be worded alike with other news behind it: it is told every time, letter for letter the same or not; so is the one on the watches' news
            const string watches = "Your watches: And 7 more since Summer 5, 01:00: 7 of lords rested. All of them stand word for word in the conversation's file (conversation.txt).";
            foreach (bool continuous in new[] { true, false })
            {
                string how = continuous ? "" : ", without one conversation";
                var b = new OverlapBench(root, "news-counts-" + continuous, continuous);
                string Ask(int n, string line, string watched)
                {
                    JsonObject chat = NewsChat(b, n, "And now?", new[] { line, rest }, taken: 0);
                    chat["watch_news"] = new JsonArray(watched, watches);
                    File.WriteAllText(Path.Combine(b.Channel, "chat.json"), chat.ToJsonString());
                    return b.Answer(OverlapTalk);
                }
                string other = waited.Replace("Nanduhirion", "Torndal"), first = Ask(1, waited, "Your watch \"east\": Lek waited 36 hours near Dale."), second = Ask(2, other, "Your watch \"east\": Lek waited 36 hours near Westoft.");
                Check(NewsWrong(first, new[] { waited, rest }) == null && NewsWrong(second, new[] { other, rest }) == null, "lieutenant.news-none-lost: two messages in a row with the very same count and other news before it: the count is told in both" + how + " ("
                      + (NewsWrong(first, new[] { waited, rest }) ?? NewsWrong(second, new[] { other, rest }) ?? "both") + ")");
                Check(first.Contains(watches, StringComparison.Ordinal) && second.Contains(watches, StringComparison.Ordinal) && second.Contains("near Westoft", StringComparison.Ordinal), "lieutenant.news-watched: and so is the count of the watches' news" + how
                      + " (" + (first.Contains(watches, StringComparison.Ordinal) ? "" : "not in the first") + (second.Contains(watches, StringComparison.Ordinal) ? "in the second" : "not in the second") + ")");
            }
        }

        // ---------- receipts.log: the game's receipts and, between them, the words of the order tools ----------

        private static string ReceiptLine(int i) => "09:00:05  poke #-1, chat-" + i + ".json order 1 (lord_r" + i + "x besiege): " + (i % 4 == 0 ? "REFUSED. the lord is a prisoner." : "APPLIED. he besieges Torndal.");
        private static string ToolLine(int i) => i % 3 == 0 ? "09:00:06  order ended: Lord" + i + "x's besiege ended: the lord was taken prisoner, so its next order does not start." : "09:00:06  tool: Lord" + i + "x waited 36 hours near Nanduhirion; 5 of 6 lords came. Besieging now.";
        private static bool IsNews(string l) => l.Contains("waited 36 hours") || l.Contains("was taken prisoner, so") || l.Contains("an older order ended");
        private static void Log(OverlapBench b, IEnumerable<string> lines) => File.AppendAllText(Path.Combine(b.Channel, "receipts.log"), string.Concat(lines.Select(l => l + "\n")));
        private static List<int> ReceiptsIn(IEnumerable<string> lines) => (lines ?? new string[0]).SelectMany(l => Regex.Matches(l, @"\(lord_r(\d+)x ").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))).ToList();
        private static bool SaysNumber(IEnumerable<string> lines, params int[] any) => lines.Where(l => ReceiptsIn(new[] { l }).Count == 0).Any(l => Regex.Matches(l, @"(?<!\w)\d[\d,]*(?!\w)").Any(m => any.Contains(int.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture))));

        private static void ReceiptsWithoutNews(string root)
        {
            foreach (bool continuous in new[] { true, false })
            {
                string how = continuous ? "" : ", without one conversation";
                var b = new OverlapBench(root, "news-receipts-" + continuous, continuous);
                // five receipts, then five hundred lines of the order tools
                Log(b, Enumerable.Range(1, 5).Select(ReceiptLine).Concat(Enumerable.Range(1, 500).Select(ToolLine)));
                NewsChat(b, 1, "How do we stand?", ThreeNews);
                string first = b.Answer(OverlapTalk);
                List<string> under = Under(first, ReceiptsHeading) ?? new List<string>();
                Check(!under.Any(l => IsNews(l)) && !first.Contains("tool: Lord"), "contract On the way: WHAT BECAME OF ORDERS has no order news in it" + how + " (" + under.Count(l => IsNews(l)) + " such lines)");
                Check(ReceiptsIn(under).SequenceEqual(new[] { 1, 2, 3, 4, 5 }), "contract On the way: it keeps the game's receipts, given and refused, though 500 lines of order news came after them" + how + " (" + string.Join(", ", ReceiptsIn(under)) + " of 1 to 5)");
                if (!continuous) continue;
                // a later message: what came since, the news between and after it
                Log(b, Enumerable.Range(6, 8).SelectMany(i => new[] { ToolLine(i), ReceiptLine(i), ToolLine(i + 100) }).Concat(Enumerable.Range(1, 300).Select(ToolLine)));
                NewsChat(b, 2, "And now?", null);
                under = Under(b.Answer(OverlapTalk), ReceiptsHeading) ?? new List<string>();
                Check(ReceiptsIn(under).SequenceEqual(Enumerable.Range(6, 8)) && !under.Any(l => IsNews(l)), "contract On the way: a later message has the receipts since the last one, each once, and no news (" + string.Join(", ", ReceiptsIn(under)) + " of 6 to 13)");
                // nothing but news since
                Log(b, Enumerable.Range(1, 90).Select(ToolLine));
                NewsChat(b, 3, "And now?", null);
                under = Under(b.Answer(OverlapTalk), ReceiptsHeading) ?? new List<string>();
                Check(ReceiptsIn(under).Count == 0 && !under.Any(l => IsNews(l)), "contract On the way: after nothing but order news there is no receipt to tell, new or old (" + string.Join(" / ", under.Take(3)) + ")");
                Log(b, new[] { ReceiptLine(14) });
                NewsChat(b, 4, "", ThreeNews, new[] { "The game refused 1." });
                under = Under(b.Answer(OverlapTalk), ReceiptsHeading) ?? new List<string>();
                Check(ReceiptsIn(under).SequenceEqual(new[] { 14 }), "contract On the way: and the next receipt is told in the message after it, a wake, alone (" + string.Join(", ", ReceiptsIn(under)) + ")");
            }
            // a receipt that speaks of a tool is one all the same
            string[] speak = { "09:00:07  poke #-1, chat-3.json tool 1 (night_watch): KEPT. Your own tool: it passes the checker.", "09:00:08  poke #-1, chat-3.json order 2 (lord_b night_watc): REFUSED. there is no such tool: night_watc.",
                "09:00:09  poke #-1, chat-3.json order 3 (lord_c adjust): REFUSED. his order ended: there is nothing left to adjust." };
            var c = new OverlapBench(root, "news-receipts-speak");
            Log(c, new[] { ToolLine(1) }.Concat(speak).Concat(new[] { ToolLine(2) }));
            NewsChat(c, 1, "How do we stand?", null);
            List<string> part = Under(c.Answer(OverlapTalk), ReceiptsHeading) ?? new List<string>();
            Check(speak.All(s => part.Any(l => l.Contains(s.Substring(10)))), "contract On the way: a receipt that speaks of a tool or of an order that ended stays (" + speak.Count(s => part.Any(l => l.Contains(s.Substring(10)))) + " of 3)");
        }

        private static void ReceiptsCounted(string root)
        {
            foreach (bool continuous in new[] { true, false })
            {
                string how = continuous ? "the first message" : "a message without one conversation";
                var b = new OverlapBench(root, "news-count-" + continuous, continuous);
                Log(b, Enumerable.Range(1, 700).SelectMany(i => new[] { ReceiptLine(i), ToolLine(i) }));
                NewsChat(b, 1, "How do we stand?", null);
                List<string> under = Under(b.Answer(OverlapTalk), ReceiptsHeading, true) ?? new List<string>();
                List<int> shown = ReceiptsIn(under);
                int left = 700 - shown.Count;
                Check(shown.Count > 0 && shown.SequenceEqual(Enumerable.Range(701 - shown.Count, shown.Count)), "contract On the way: of 700 receipts " + how + " shows the newest (" + shown.Count + ", from the " + shown.FirstOrDefault() + "th on)");
                Check(shown.Count == 700 || SaysNumber(under, left, 700), "contract On the way: when there are more receipts than it shows, it says how many, order news not counted: " + how + " (" + left + " more of 700" + ": " + string.Join(" / ", under.Where(l => ReceiptsIn(new[] { l }).Count == 0)) + ")");
                if (!continuous) continue;
                Log(b, Enumerable.Range(701, 400).SelectMany(i => new[] { ToolLine(i), ReceiptLine(i) }));
                NewsChat(b, 2, "And now?", null);
                under = Under(b.Answer(OverlapTalk), ReceiptsHeading, true) ?? new List<string>();
                shown = ReceiptsIn(under);
                Check(shown.Count > 0 && shown.SequenceEqual(Enumerable.Range(1101 - shown.Count, shown.Count)) && shown[0] > 700, "contract On the way: of 400 receipts since the last answer a later message shows the newest (" + shown.Count + ", from the " + shown.FirstOrDefault() + "th on)");
                Check(shown.Count == 400 || SaysNumber(under, 400 - shown.Count, 400), "contract On the way: and says how many more there were (" + (400 - shown.Count) + " more of 400: " + string.Join(" / ", under.Where(l => ReceiptsIn(new[] { l }).Count == 0)) + ")");
            }
            // when it shows them all it counts none
            var few = new OverlapBench(root, "news-count-few");
            NewsChat(few, 1, "How do we stand?", null);
            few.Answer(OverlapTalk);
            Log(few, Enumerable.Range(1, 3).Select(ReceiptLine));
            NewsChat(few, 2, "And now?", null);
            List<string> three = Under(few.Answer(OverlapTalk), ReceiptsHeading) ?? new List<string>();
            Check(ReceiptsIn(three).SequenceEqual(new[] { 1, 2, 3 }) && !three.Any(l => ReceiptsIn(new[] { l }).Count == 0 && l.Any(char.IsDigit)), "contract On the way: three receipts since the last answer are three lines and no count (" + three.Count + ")");
        }
    }
}
