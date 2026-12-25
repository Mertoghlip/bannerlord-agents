using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// A message to my lieutenant without words of mine (Dec 25): orders the game refused are told for what they are, and the report has only what has to do with what woke it. Until
        /// then such a message had nearly the whole report, 86,000 letters on average. No real call.
        /// </summary>
        private static void LieutenantWakeTests(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot, data = Path.Combine(root, "wake-data");
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            PastTalk.ProjectsRoot = Path.Combine(root, "wake-projects");
            try
            {
                var b = new OverlapBench(root, "wakes");
                string many = string.Join("\n", Enumerable.Range(1, 20).Select(i => "- line " + i + " of Luda [lord_luda]"));
                // the realm as it stands on a day: every part of it differs from the day before
                void Day(int d) => File.WriteAllText(Path.Combine(b.Channel, "report.txt"), ("SITUATION AT Summer 4, 1089, 09:00 (refreshed every in-game hour)\n\nYOUR RULER\n- Aragorn at Bree.\n\nYOUR LORDS AND ARMIES (2, 900 men)\n- Luda [lord_luda]: 500 men.\n- Dain [lord_dain]: 400 men.\n\n"
                    + "YOUR HOLDINGS (2)\n- Ashurz [castle_ash]: garrison 90.\n- Bree [town_bree]: garrison 300.\n\nSIEGES AND BATTLES (1)\n- Orcs besiege Bree [town_bree].\n\nYOUR GARRISONS (2)\n- Bree [town_bree]; plan top.\n\nRECENT HISTORY\n" + many + "\n").Replace("400 men", 400 + d + " men").Replace("500 men", 500 + d + " men").Replace("garrison 90", "garrison " + (90 + d)).Replace("garrison 300", "garrison " + (300 + d))
                                                                                                 .Replace("besiege Bree", "besiege for " + d + " days Bree").Replace("at Bree", "at Bree since day " + d).Replace("plan top", "plan top, day " + d));
                Day(1);
                void Message(int n, string kind, string[] news, string[] refused, string pending = null, bool panel = true)
                {
                    b.Write(n, kind == "watch" ? "" : "How do we stand?", kind: kind, taken: n - 1, pending: pending, hours: 100 + n * 30);
                    string file = Path.Combine(b.Channel, "chat.json");
                    var chat = (JsonObject)JsonNode.Parse(File.ReadAllText(file));
                    if (news != null) chat["watch_news"] = new JsonArray(news.Select(x => (JsonNode)x).ToArray());
                    if (refused != null) chat["refused"] = new JsonArray(refused.Select(x => (JsonNode)x).ToArray());
                    chat["watches"] = "YOUR WATCHES (2 of 12)\n- ash_report (ash = Ashurz [castle_ash], luda = Luda [lord_luda]): checks in every 10 hours.\n- other (bree = Bree [town_bree]): checks in every 5 hours.";
                    if (panel) chat["party_ai"] = "Luda [lord_luda]: hold.";
                    File.WriteAllText(file, chat.ToJsonString());
                }
                Message(1, "words", null, null);
                b.Answer(OverlapTalk);
                Day(2);
                Message(2, "watch", new[] { "Check-in on your watch \"ash_report\" (every 10 hours): none of its conditions has turned true." }, null);
                string wake = b.Answer(OverlapTalk);
                Check(wake.Contains("THIS MESSAGE IS FROM YOUR WATCHES") && wake.Contains("- Luda [lord_luda]: 502 men.") && !wake.Contains("Dain") && wake.Contains("- Ashurz [castle_ash]: garrison 92.") && !wake.Contains("garrison 302")
                      && wake.Contains("Orcs besiege for 2 days Bree") && wake.Contains("Aragorn at Bree since day 2") && !wake.Contains("PARTY AI CONTROLS NOW"),
                      "a watch's message has the ruler, the fights and the lines on what the watch names, and no more");
                Check(wake.Contains("Not shown, all of it in report.txt: YOUR GARRISONS.") && wake.Contains("RECENT HISTORY (only the lines on what woke you, 12 of 20)") && !wake.Contains("- line 13 "), "it names what is left out, and says where a list is cut");
                Check(wake.Contains("No proposal of yours is waiting.") && !wake.Contains("Orders your ruler's words below tell you to give"), "it doesn't speak of words of the ruler's that aren't there");
                Message(3, "words", null, null);
                string words = b.Answer(OverlapTalk);
                Check(words.Contains("- Dain [lord_dain]: 402 men.") && words.Contains("- Luda [lord_luda]: 502 men.") && words.Contains("- Bree [town_bree]; plan top, day 2.") && !words.Contains("Not shown, all of it"), "the ruler's next words bring the whole report as before");

                Message(4, "watch", null, new[] { "Of the 2 orders in your answer to message #3 (diplomatic acts and letters counted) the game refused 1: Dain [lord_dain] is a prisoner." },
                        "{\"chat\": 3, \"say\": \"Shall Luda march?\", \"orders\": [{\"lord\": \"lord_luda\", \"do\": \"hold\"}], \"tools\": null, \"diplomacy\": null, \"letters\": null, \"hours\": 100}");
                string no = b.Answer(OverlapTalk);
                Check(no.Contains("THIS MESSAGE IS ABOUT ORDERS THE GAME REFUSED (message #4") && no.Contains("WHAT THE GAME REFUSED OF YOUR ORDERS (your ruler has not been told)") && no.Contains("- Of the 2 orders in your answer to message #3")
                      && no.Contains("in one short sentence what did not go through") && no.Contains("Nothing you give in this answer is carried out") && !no.Contains("WHAT YOUR WATCHES TURNED UP") && no.Contains("- Dain [lord_dain]: 402 men."),
                      "orders the game refused are told to it, to say so in a sentence and only propose");
                Check(no.Contains("It still waits, and goes on waiting if you propose nothing. A proposal in this answer takes its place") && !no.Contains("If your ruler's words below agree"), "a proposal that waits is not lost by a message without words");
                Message(5, "watch", new[] { "Your watch \"other\": Bree is besieged." }, new[] { "Of the 1 order in your answer to message #3 the game refused 1: it was late." });
                string both = b.Answer(OverlapTalk);
                Check(both.Contains("ABOUT ORDERS THE GAME REFUSED, AND FROM YOUR WATCHES") && both.Contains("WHAT YOUR WATCHES TURNED UP SINCE YOUR LAST ANSWER") && both.Contains("- Bree [town_bree]: garrison 302."), "both at once are told as both");
                Message(6, "words", null, new[] { "Of the 1 order in your answer to message #5 the game refused 1: no way there." });
                string ride = b.Answer(OverlapTalk);
                Check(ride.Contains("WHAT THE GAME REFUSED OF YOUR ORDERS (your ruler has not been told)") && ride.TrimEnd().EndsWith("\"How do we stand?\"", StringComparison.Ordinal), "with the ruler's words they ride along, and his words are what it answers");

                // an ally's letter: with both of two close messages (the game sends it until one is answered), told once
                void Letter(int n, int taken, params string[] letters)
                {
                    b.Write(n, "Anything new?", taken: taken, hours: 400);
                    string file = Path.Combine(b.Channel, "chat.json");
                    var chat = (JsonObject)JsonNode.Parse(File.ReadAllText(file));
                    chat["letters"] = new JsonArray(letters.Select(x => (JsonNode)x).ToArray());
                    File.WriteAllText(file, chat.ToJsonString());
                }
                Letter(7, 6, "A letter from Rohan (L1): \"We ride.\"");
                string one = b.Answer(OverlapTalk, () => Letter(8, 6, "A letter from Rohan (L1): \"We ride.\"", "A letter from Rohan (L2): \"Hold on.\""));
                string two = b.Answer(OverlapTalk);
                Check(one.Contains("(L1)") && !two.Contains("(L1)") && two.Contains("- A letter from Rohan (L2): \"Hold on.\""), "a letter an answered message has told is not told again by one written before that answer; a newer one is");

                // refused orders the same: told once, though two close messages both carry them
                void Refused(int n, int taken)
                {
                    b.Write(n, "And now?", taken: taken, hours: 500);
                    string file = Path.Combine(b.Channel, "chat.json");
                    var chat = (JsonObject)JsonNode.Parse(File.ReadAllText(file));
                    chat["refused"] = new JsonArray("Of the 1 order in your answer to message #8 the game refused 1: lord_luda recruit castle_ash: his purse is empty.");
                    chat["gold_only_proposed"] = true;
                    File.WriteAllText(file, chat.ToJsonString());
                }
                Refused(9, 8);
                string told = b.Answer(OverlapTalk, () => Refused(10, 8)), toldAgain = b.Answer(OverlapTalk);
                Check(told.Contains("lord_luda recruit castle_ash") && !toldAgain.Contains("WHAT THE GAME REFUSED OF YOUR ORDERS") && told.Contains("or gold for building out of it, is not given by this answer"), "refused orders are not told a second time as news by a message written before that answer; words from a file name both kinds of gold");

                // a yes written as a word: the file for the game has it plain, and so does what the next message says of that answer
                b.Write(11, "Send Luda.", taken: 10, hours: 600);
                b.Answer("{\"say\": \"She goes.\", \"carry_out\": \"yes\", \"drop\": \"no\", \"orders\": [{\"lord\": \"lord_luda\", \"do\": \"hold\"}]}", () => b.Write(12, "Good?", earlier: new[] { "Send Luda." }, taken: 10, hours: 600));
                string after = b.Answer(OverlapTalk);
                var out11 = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(b.Channel, "orders", "chat-11.json")));
                Check(out11["carry_out"]?.ToJsonString() == "true" && out11["drop"] == null && after.Contains("It gave 1 order."), "\"carry_out\": \"yes\" is a yes, in the file and in what is told of that answer");

                // words the ruler wrote in a battle (Dec 25): no yes to the proposal that waits, no refusal of it, and no gold
                b.Write(13, "In the battle (field battle, Osgiliath) I wrote to you, and some of it is about the war: \"Yes. Send Luda to Bree.\"", taken: 12, hours: 700);
                string battleFile = Path.Combine(b.Channel, "chat.json");
                var fromBattle = (JsonObject)JsonNode.Parse(File.ReadAllText(battleFile));
                fromBattle["in_battle"] = true;
                fromBattle["gold_only_proposed"] = true;
                fromBattle["pending"] = new JsonObject { ["chat"] = 11, ["say"] = "Luda could go to Ash.", ["orders"] = new JsonArray(new JsonObject { ["lord"] = "lord_luda", ["do"] = "hold" }) };
                File.WriteAllText(battleFile, fromBattle.ToJsonString());
                string shout = b.Answer(OverlapTalk);
                Check(shout.Contains("They are no yes to a proposal of yours, and no gold is given on them") && shout.Contains("What your ruler wrote in a battle is no yes to it and no refusal") && !shout.Contains("were left in a file") && !shout.Contains("If your ruler's words below agree to all or some of it")
                      && shout.IndexOf("YOUR PROPOSAL WAITING FOR YOUR RULER'S ANSWER") < shout.IndexOf("YOUR RULER SAYS (message #13"), "words written in a battle are told as such: no yes to the proposal that waits, and no gold on them");

                string system = File.Exists(TemplatePath("lieutenant-system.template.md")) ? File.ReadAllText(TemplatePath("lieutenant-system.template.md")) : "";
                Check(system.Contains("## Orders the game refuses") && system.Contains("first hour"), "its instructions tell of refused orders and of watches given right after a load");
            }
            finally
            {
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                Room.RootOverride = oldRoot;
                PastTalk.ProjectsRoot = oldProjects;
                Claude.Fake = null;
            }
        }
    }
}
