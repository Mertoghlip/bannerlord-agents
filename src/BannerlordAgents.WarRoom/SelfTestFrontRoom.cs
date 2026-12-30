using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// A front in the lieutenant's hands (FrontRoom), without a call: a stand-in answers for Claude Code, and the checks write the messages the game would. Two conversations at once,
        /// what a message holds, the answers' files, a call nobody waits for any more, a load, a restart, handovers, broken answers, and "task" in the lieutenant's own answer.
        /// </summary>
        private static void FrontRoomChecks(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot, data = Path.Combine(root, "front-data");
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            PastTalk.ProjectsRoot = Path.Combine(root, "front-projects");
            bool? oldRunning = Room.GameRunningForTest;
            Room.GameRunningForTest = false;
            try
            {
                FrontSettings(root);
                FrontInstructions(root);
                FrontMessage(root);
                FrontAnswers(root);
                FrontSideBySide(root);
                FrontNobodyWaits(root);
                FrontErrors(root);
                FrontLoads(root);
                FrontOtherGame(root);
                FrontRestart(root);
                FrontHandovers(root);
                FrontTask(root);
            }
            finally
            {
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                Room.RootOverride = oldRoot;
                PastTalk.ProjectsRoot = oldProjects;
                Room.GameRunningForTest = oldRunning;
                Claude.Fake = null;
            }
        }

        /// <summary>A lieutenant's folder with both channels, and the game's side of them.</summary>
        private sealed class FrontBench
        {
            public sealed class Call { public string Prompt, Session; public JsonObject State; }

            public readonly string Dir, Channel, Front;
            public readonly Config C;
            /// <summary>The calls of the lieutenant's own conversation and of the front's.</summary>
            public readonly ConcurrentQueue<Call> Mine = new ConcurrentQueue<Call>(), Fronts = new ConcurrentQueue<Call>();
            public Func<string, string> OnMine = p => p.Contains("WRITE YOUR HANDOVER") ? Handover("mine") : "{\"say\": \"Understood.\"}", OnFront = p => p.Contains("WRITE YOUR HANDOVER") ? Handover("the front's") : Quiet;
            public long Tokens = 1000;
            private int _uuid;
            private CancellationTokenSource _stop;
            private Thread _run;

            public const string Quiet = "{\"say\": null, \"orders\": []}";
            public static string Handover(string whose) => "HANDOVER, Summer 5, 1091. This one is " + whose + ". " + string.Concat(Enumerable.Repeat("Harl holds Northgate and Brenna is on her way to him. ", 12));

            public FrontBench(string root, string name, bool instructions = true, string settings = "memory = continuous\ncouncil = off\nroute_tool = off\nthinking_display = summarized\ncache_ttl = 5m\ncompact_at_tokens = 60000\ncompact_hard_tokens = 100000\ncompact_growth_tokens = 0\n")
            {
                Dir = Path.Combine(root, "front-" + name);
                Channel = Path.Combine(Dir, "warroom");
                Front = Path.Combine(Channel, "front");
                Directory.CreateDirectory(Front);
                File.WriteAllText(Path.Combine(Dir, "agent.txt"), "kind = lieutenant\nrealm = player\n");
                File.WriteAllText(Path.Combine(Dir, "warroom.txt"), settings);
                File.Copy(TemplatePath("lieutenant-system.template.md"), Path.Combine(Dir, "warroom-system.md"), true);
                File.Copy(TemplatePath("lieutenant-continuous.template.md"), Path.Combine(Dir, "warroom-continuous.md"), true);
                if (instructions) File.Copy(TemplatePath("lieutenant-front.template.md"), Path.Combine(Dir, "warroom-front.md"), true);
                File.WriteAllText(Path.Combine(Channel, "tools.txt"), "ORDERS YOU CAN GIVE\n\n- **defend** (at): guards a holding.\n");
                File.WriteAllText(Path.Combine(Channel, "report.txt"), Report("Summer 4, 1091, 09:00"));
                File.WriteAllText(Path.Combine(Front, "report.txt"), Report("Summer 4, 1091, 10:00"));
                C = Config.Load(Dir);
                Claude.Fake = Stand;
            }

            private CallResult Stand(string prompt, string session)
            {
                bool front = prompt.StartsWith(FrontRoom.Mark, StringComparison.Ordinal);
                string memory = Path.Combine(Dir, front ? "memory-front" : "memory");
                // the conversation as it was saved just before the call: whether it is taken back, and to where
                JsonObject state = Directory.Exists(memory) ? Directory.GetDirectories(memory).Select(d => Path.Combine(d, "conversation.json")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).Select(f => JsonNode.Parse(Room.ReadShared(f)) as JsonObject).FirstOrDefault() : null;
                (front ? Fronts : Mine).Enqueue(new Call { Prompt = prompt, Session = session, State = state });
                string text = (front ? OnFront : OnMine)(prompt);
                // Claude Code's own record of the session, and of the one a conversation taken back goes on as
                lock (Stands)
                    foreach (string id in new[] { session, (string)state?["SessionId"] }.Where(x => x != null).Distinct())
                    {
                        Directory.CreateDirectory(KeptTalk.ProjectFolder(Channel));
                        File.AppendAllText(Path.Combine(KeptTalk.ProjectFolder(Channel), id + ".jsonl"), "{\"type\":\"assistant\"}\n");
                    }
                return text == null ? new CallResult { Error = "no answer", Raw = "" } : new CallResult { Ok = true, Text = text, Raw = "{\"type\":\"assistant\"}", LastUuid = "u" + Interlocked.Increment(ref _uuid), LastContext = Tokens };
            }

            private static readonly object Stands = new object();

            public static string Report(string date) => "SITUATION AT " + date + " (refreshed every in-game hour)\nYour orders right now: LIVE.\n\nREPORT FOR ARNOR\nRuler: Aragorn.\n\nYOUR RULER (the player, whom you serve)\n- Aragorn: at Dale.\n\n"
                + "YOUR ORDERS IN FORCE\n- Harl [lord_harl]: defend Northgate [town_north].\n- Faraway [lord_far]: rest at Dale [town_dale].\n\n"
                + "YOUR HOLDINGS (2)\n" + new string('R', 170) + "\n- Northgate [town_north] (town): garrison 300.\n- Dale [town_dale] (town): garrison 900.\n\n"
                + "SIEGES AND BATTLES (2), run ahead by the game's own clock\n- Northgate [town_north] (town), besieged by Grub.\n- Dale [town_dale] (town), besieged by Snaga.\n\n"
                + "IN VIEW (2)\n- ENEMY Grub [lord_grub]: 400 men; 4.0 from your Northgate.\n- ENEMY Snaga [lord_snaga]: 90 men; 2.0 from your Dale.\n\nDIPLOMACY, AS YOUR RULER'S SCREENS SHOW IT\n- Rhun: at war.\n\n"
                + "RECENT HISTORY, LAST TWO DAYS (from your chronicle)\n- Summer 3 · Grub was seen near Northgate.\n- Summer 3 · Dale had a feast.\n";

            public JsonObject Message(int n, string kind = "news", double hours = 100, string load = "L1", string name = "north", double since = 90, string news = "Harl was attacked near Northgate.")
                => new JsonObject
                {
                    ["number"] = n, ["kind"] = kind, ["date"] = "Summer 4, 1091, 10:00", ["hours"] = hours, ["campaign"] = "camp", ["load_id"] = load, ["loaded_at"] = 80, ["card_words"] = new JsonArray("It holds Northgate.", "Its lords: Harl."),
                    ["card"] = new JsonObject { ["name"] = name, ["goal"] = "Hold Northgate.", ["hold"] = new JsonArray("town_north"), ["take"] = new JsonArray(), ["lords"] = new JsonArray("lord_harl"), ["given"] = 7, ["since"] = since },
                    ["news"] = new JsonArray(new JsonObject { ["hours"] = hours, ["kind"] = "battle", ["text"] = news, ["lord"] = "lord_harl", ["danger"] = true }), ["words"] = new JsonArray("Keep Harl alive."), ["lords"] = new JsonArray("Harl [lord_harl], 300 men, in Northgate, by your defend."),
                    ["area"] = new JsonObject { ["enemies"] = new JsonArray("Grub [lord_grub], 400 men"), ["places"] = new JsonArray("Northgate [town_north], ours") }, ["orders"] = new JsonArray("Harl's defend has begun."), ["proposals"] = new JsonArray(), ["report_due"] = n % 2 == 1, ["answers_left"] = 12
                };

            public void Write(string channel, JsonObject message)
            {
                File.WriteAllText(Path.Combine(channel, "chat.part"), message.ToJsonString());
                Disk.Move(Path.Combine(channel, "chat.part"), Path.Combine(channel, "chat.json"), true);
            }

            public void Ask(JsonObject message) => Write(Front, message);
            public void Say(int n, string said) => Write(Channel, new JsonObject { ["number"] = n, ["said"] = said, ["date"] = "Summer 4, 1091, 09:00", ["hours"] = 99, ["campaign"] = "camp", ["realm"] = "new_kingdom", ["load_id"] = "L1", ["loaded_at"] = 80, ["history"] = new JsonArray(), ["history_total"] = 0 });

            public string File_(bool front, int n) => Path.Combine(front ? Front : Channel, "orders", "chat-" + n + ".json");
            public JsonObject Got(bool front, int n) => Room.ReadShared(File_(front, n)) is string t ? JsonNode.Parse(t) as JsonObject : null;

            /// <summary>One message about the front, answered here and now.</summary>
            public JsonObject Answer(FrontRoom room, JsonObject message)
            {
                Ask(message);
                room.Answer(LieutenantRoom.ReadChat(Front));
                return Got(true, (int)message["number"]);
            }

            public FrontRoom NewRoom() => new FrontRoom(C, Path.Combine(Dir, "logs"));

            public void Start()
            {
                _stop = new CancellationTokenSource();
                var room = new LieutenantRoom(C, Path.Combine(Dir, "logs"));
                CancellationToken stop = _stop.Token;
                _run = new Thread(() => room.Run(stop)) { IsBackground = true };
                _run.Start();
            }

            public bool Stop() { _stop.Cancel(); return _run.Join(8000); }
        }

        private static bool Until(Func<bool> done, int ms = 6000)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms) { if (done()) return true; Thread.Sleep(20); }
            return done();
        }

        // lieutenant.task-model; the folders of part 4 of the contract
        private static void FrontSettings(string root)
        {
            Config c = new FrontBench(root, "settings").C, f = c.ForFront();
            Check(f.ContinuousModel == c.ContinuousModel && f.ContinuousEffort == c.ContinuousEffort && f.ContinuousThinkingCap == c.ContinuousThinkingCap && f.Continuous && f.IsLieutenant, "a front's conversation has the lieutenant's own model, effort and thinking");
            var fresh = new Config { AgentDir = c.AgentDir, MemoryMode = "written", Model = "m1", Effort = "low", ThinkingCap = 7 };
            Config g = fresh.ForFront();
            Check(g.Continuous && g.ContinuousModel == "m1" && g.ContinuousEffort == "low" && g.ContinuousThinkingCap == 7 && !fresh.Continuous, "also beside a lieutenant asked afresh each time: that one's model and effort");
            Check(f.ChannelDir == Path.Combine(c.ChannelDir, "front") && f.SharedDir == c.ChannelDir && c.SharedDir == c.ChannelDir && f.MemoryDir == Path.Combine(c.AgentDir, "memory-front") && c.MemoryDir == Path.Combine(c.AgentDir, "memory") && f.AgentDir == c.AgentDir,
                  "a channel and a memory of its own in the same folder, the look-ups and the library from the lieutenant's channel");
        }

        // lieutenant.task-asks-first, lieutenant.task-report-says: they are the lieutenant's to keep, so its instructions must say them
        private static void FrontInstructions(string root)
        {
            var b = new FrontBench(root, "instructions");
            b.Answer(b.NewRoom(), b.Message(1, "begin"));
            string text = File.ReadAllText((string)b.Fronts.First().State["SystemFile"]);
            Check(!text.Contains("<<") && text.Contains("How battles are joined on the campaign map") && text.Contains("## Asking the way") == false && text.Contains("- **defend** (at): guards a holding."),
                  "the front's instructions hold the parts taken over from the lieutenant's and the order library; the questions only when they are offered");
            Check(text.Contains("cost more than half of your men") && text.Contains("enemies within reach could still turn, ask your ruler"), "it asks before an attack or a storm that costs too much or could be turned");
            string reports = text.Substring(text.IndexOf("## Your reports", StringComparison.Ordinal));
            int[] order = new[] { "**\"say\" is the first line**, and it says how the front stands", "why it stands so", "what you did", "what that costs", "what comes next", "what you need from your ruler" }.Select(x => reports.IndexOf(x, StringComparison.Ordinal)).ToArray();
            Check(order.All(i => i > 0) && order.SequenceEqual(order.OrderBy(i => i)), "a report: how the front stands first, then why, what was done, what it costs, what comes next and what it needs");
            string shape = text.Substring(text.IndexOf("## Answer format", StringComparison.Ordinal));
            string example = shape.Substring(shape.LastIndexOf("{\"say\": \"Northgate", StringComparison.Ordinal));
            Check(FrontRoom.Extract(example.Substring(0, example.IndexOf('\n')), false, out JsonObject ex) == null && (ex["orders"] as JsonArray)?.Count == 2 && ((string)ex["say"]).Split(' ').Length <= 25, "the example in the instructions is an answer that can be read, its first line short enough");
            // the same order for several lords, written once
            string whole = FrontRoom.Extract("{\"say\": null, \"orders\": [{\"each\": [\"lord_a\", \"lord_b\"], \"do\": \"rest\", \"at\": \"town_x\"}, {\"lord\": \"lord_c\", \"do\": \"hold\"}], \"propose\": [{\"each\": [\"lord_a\"], \"do\": \"free\"}]}", false, out JsonObject many);
            Check(whole == null && many["orders"].ToJsonString() == "[{\"do\":\"rest\",\"at\":\"town_x\",\"lord\":\"lord_a\"},{\"do\":\"rest\",\"at\":\"town_x\",\"lord\":\"lord_b\"},{\"lord\":\"lord_c\",\"do\":\"hold\"}]" && many["propose"].ToJsonString() == "[{\"do\":\"free\",\"lord\":\"lord_a\"}]",
                  "one order written for several lords is one for each of them (" + many?["orders"]?.ToJsonString() + ")");
            Check(FrontRoom.Extract("{\"say\": null, \"orders\": [{\"each\": [], \"do\": \"rest\"}]}", false, out JsonObject nobody) == null && (nobody["orders"] as JsonArray).Count == 0 && FrontRoom.Extract("{\"say\": null, \"orders\": [{\"each\": [1], \"do\": \"rest\"}]}", false, out _) != null, "one for nobody is no order, one for no names is asked for again");
            // an answer that writes a name twice is one that can't be read, and it is told so: nothing breaks
            foreach (string twice in new[] { "{\"say\": \"a\", \"say\": \"b\", \"orders\": []}", "{\"say\": \"a\", \"orders\": [{\"lord\": \"lord_harl\", \"do\": \"defend\", \"at\": \"town_x\", \"at\": \"town_y\"}]}" })
                Check(FrontRoom.Extract(twice, false, out JsonObject no) is string said && said.Contains("twice") && no == null && LieutenantRoom.ExtractAnswer(twice, out JsonObject none) is string also && also.Contains("twice") && none == null, "a name written twice in an answer: said, and nothing of it is taken");
            string setup = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(TemplatePath("lieutenant-front.template.md"))) ?? "", "scripts", "setup-agent.ps1");
            Check(File.Exists(setup) && File.ReadAllText(setup).Contains("@('lieutenant-front.template.md', 'warroom-front.md')"), "the setup script puts them into the lieutenant's folder");
        }

        // lieutenant.task-gets
        private static void FrontMessage(string root)
        {
            var b = new FrontBench(root, "message");
            FrontRoom room = b.NewRoom();
            b.Answer(room, b.Message(1, "begin"));
            string first = b.Fronts.Last().Prompt;
            Check(first.Split('\n')[0].Contains("\"north\"") && first.Split('\n')[0].Contains("#1, begin") && first.Contains("A NEW CONVERSATION ABOUT THIS FRONT BEGINS: your ruler has handed you this front"), "the first line says which conversation it is, and the first message why it begins");
            b.Answer(room, b.Message(2, "danger", 104, news: "Grub's host is a day from Northgate."));
            string next = b.Fronts.Last().Prompt;
            foreach (string p in new[] { first, next })
                Check(p.Contains("It holds Northgate.") && p.Contains("\"hold\":[\"town_north\"]") && p.Contains("\"Keep Harl alive.\"") && p.Contains("Harl [lord_harl], 300 men, in Northgate, by your defend.") && p.Contains("Grub [lord_grub], 400 men") && p.Contains("Northgate [town_north], ours")
                      && p.Contains("Harl's defend has begun."), "each look brings the card, my words, how its lords stand and by which order, the enemies and places of its area, and what became of its orders");
            Check(first.Contains("DANGER: ") && first.Contains("Harl was attacked near Northgate.") && next.Contains("Grub's host is a day from Northgate.") && !next.Contains("Harl was attacked") && next.StartsWith(FrontRoom.Mark, StringComparison.Ordinal) && !next.Contains("A NEW CONVERSATION"), "and its news");
            Check(first.Contains("Your report to your ruler is due") && !next.Contains("is due with this answer") && next.Contains("this hour of your ruler's own time: 12."), "whether a report is due, and how many answers are left");
            Check(first.Contains("besieged by Grub") && !first.Contains("besieged by Snaga") && !first.Contains("Dale had a feast") && first.Contains("Grub was seen near Northgate") && first.Contains("garrison 300") && !first.Contains("garrison 900") && first.Contains(new string('R', 170)) && first.Contains("DIPLOMACY")
                  && !first.Contains("Rhun: at war") && !next.Contains(new string('R', 170)) && !next.Contains("Grub was seen near Northgate"), "of the realm's report only what names its lords, places and enemies, the rest by its name; what it explains, and old news, once");
            Check(b.Fronts.First().Session == b.Fronts.Last().Session && b.Fronts.All(c => c.Session != null), "all in one conversation");
            // the question that stands, and a field nobody here knows: whole, under its own name; one that is empty isn't there
            JsonObject more = b.Message(3, "news", 108);
            more["question"] = "Shall Harl stay?";
            more["weather_there"] = new JsonArray("Snow at Northgate.", "The ford is frozen.");
            more["nothing_new"] = null;
            b.Answer(room, more);
            string third = b.Fronts.Last().Prompt;
            Check(third.Contains("STILL OPEN") && third.Contains("Shall Harl stay?") && !next.Contains("STILL OPEN"), "its question that still stands is shown to it, and none when there is none");
            Check(third.Contains("WEATHER THERE\n- Snow at Northgate.\n- The ford is frozen.") && !third.Contains("NOTHING NEW") && !third.Contains("LOAD ID"), "a field nobody here knows reaches it whole");
            // the game may write its lists as plain text too
            Check(string.Join("|", FrontRoom.Lines(JsonNode.Parse("\"a\\nb\""))) == "a|b" && string.Join("|", FrontRoom.Lines(JsonNode.Parse("[\"a\\nb\", {\"Hours\": 2200000, \"Text\": \"c\", \"Danger\": true}]"))) == "- a|  b|- DANGER: " + Program.When(2200000) + ": c" && FrontRoom.Lines(null).Count == 0,
                  "a text, a list and news as the game writes them");
            Check(string.Join("|", FrontRoom.Lines(JsonNode.Parse("[{\"number\": 4, \"text\": \"Harl: storm Stonewall\", \"why_not\": \"over the card\", \"at\": null}, {\"text\": \"d\", \"danger\": false, \"lord\": \"lord_harl\"}]"))) == "- 4: Harl: storm Stonewall (why not over the card)|- d (lord lord_harl)",
                  "a proposal with its number, and what an item says beside its text");
            Room.GameRunningForTest = true;
            TimeSpan wait = GamePage.Wait;
            GamePage.Wait = TimeSpan.FromSeconds(3);
            string where = null;
            Task game = Task.Run(() => Until(() =>
            {
                string asked = Directory.Exists(Path.Combine(b.Channel, "orders")) ? Directory.GetFiles(Path.Combine(b.Channel, "orders"), "page-request-*.json").FirstOrDefault() : null;
                if (asked == null) return false;
                where = asked;
                Directory.CreateDirectory(Path.Combine(b.Channel, "book", "pages"));
                File.WriteAllText(Path.Combine(b.Channel, "book", "pages", Path.GetFileNameWithoutExtension(asked) + ".txt"), "ok\nGrub's page");
                return true;
            }, 3000));
            string page = room.PageNow("lord_grub");
            game.Wait();
            GamePage.Wait = wait;
            Room.GameRunningForTest = false;
            Check(page == "Grub's page" && where != null, "a page is asked of the game in the lieutenant's own channel, where the game answers");
        }

        // the front's answer, and what can't be read
        private static void FrontAnswers(string root)
        {
            var b = new FrontBench(root, "answers");
            FrontRoom room = b.NewRoom();
            b.OnFront = _ => "Thinking.\n{\"say\": \"North holds.\\nBecause Harl is in.\", \"detail\": \"It cost 20 men.\", \"orders\": [{\"lord\": \"lord_harl\", \"do\": \"defend\", \"at\": \"town_north\"}], \"propose\": [{\"do\": \"garrison_plan\", \"at\": \"town_north\"}], \"ask\": \"May I storm Stonewall at 900 to 700?\", \"ended\": null}";
            JsonObject got = b.Answer(room, b.Message(1, "begin"));
            Check((int)got["chat"] == 1 && (string)got["say"] == "North holds." && (string)got["detail"] == "Because Harl is in.\n\nIt cost 20 men." && (got["orders"] as JsonArray).Count == 1 && (string)got["propose"][0]["do"] == "garrison_plan" && ((string)got["ask"]).StartsWith("May I storm") && got["ended"] == null && !(bool)got["failed"],
                  "an answer's file: the first line for the log, the rest as detail, its orders, what it proposes and what it asks");
            b.OnFront = _ => FrontBench.Quiet;
            got = b.Answer(room, b.Message(2));
            Check(got["say"] == null && got["ask"] == null && !(bool)got["failed"] && b.Fronts.Count == 2, "nothing to report is an answer too, and isn't asked again");
            b.OnFront = _ => "{\"say\": \"Stonewall is ours.\", \"ended\": \"the goal is reached\"}";
            Check((string)b.Answer(room, b.Message(3))["ended"] == "the goal is reached", "why the front ends");

            // one that can't be read is asked for once more, and then the game is told at once
            int before = b.Fronts.Count;
            b.OnFront = p => p.Contains("could not be read") ? "{\"say\": \"Mended.\"}" : "I would say {\"say\": \"half";
            got = b.Answer(room, b.Message(4));
            Check((string)got["say"] == "Mended." && b.Fronts.Count == before + 2 && b.Fronts.Last().Prompt.StartsWith(FrontRoom.Mark, StringComparison.Ordinal), "an answer that can't be read is asked for once more, in the same conversation");
            b.OnFront = _ => "no answer at all";
            got = b.Answer(room, b.Message(5));
            Check(got != null && (bool)got["failed"] && got["say"] == null && (got["orders"] as JsonArray).Count == 0, "still unreadable: the file says that there is no answer, and holds nothing");
            string lastGood = "u" + (b.Fronts.Count - 2);
            b.OnFront = p => "{\"say\": \"Two.\", \"orders\": [{\"lord\": \"lord_harl\"}, {\"lord\": \"lord_harl\", \"do\": \"rest\", \"at\": \"town_north\"}]}";
            got = b.Answer(room, b.Message(6));
            Check((got["orders"] as JsonArray)?.Count == 2 && b.Fronts.Last().Prompt.Contains("order 1 of \"orders\" needs"), "an order that isn't one is asked for once more, and then goes along for the game to refuse alone");
            JsonObject state = b.Fronts.ElementAt(b.Fronts.Count - 2).State;
            Check((string)state["ForkAt"] == lastGood, "what got no answer is taken out of the conversation before the next message (" + (string)state["ForkAt"] + ", " + lastGood + ")");
            b.OnFront = _ => null;
            Check((bool)b.Answer(room, b.Message(7))["failed"], "a call that fails says so at once too");
            Check((string)got["campaign"] == "camp" && (string)got["load_id"] == "L1" && (string)b.Got(true, 7)["campaign"] == "camp" && (string)b.Got(true, 7)["load_id"] == "L1", "the file says which campaign and which load it is for, a failed one too");

            // "lord" beside "each": for whom is it? That order goes to nobody, the others go through, and the front reads so with its next message, once
            b.OnFront = _ => "{\"say\": \"One.\\r\\nTwo.\", \"orders\": [{\"lord\": \"lord_a\", \"each\": [\"lord_b\", \"lord_c\"], \"do\": \"rest\", \"at\": \"town_x\"}, {\"each\": [\"lord_b\", \"LORD_B\", \" lord_c\"], \"do\": \"defend\", \"at\": \"town_x\"}, {\"each\": [], \"do\": \"rest\"}], \"propose\": [{\"lord\": \"lord_a\", \"each\": [\"lord_b\"], \"do\": \"free\"}]}";
            before = b.Fronts.Count;
            got = b.Answer(room, b.Message(8));
            Check(b.Fronts.Count == before + 1 && string.Join(",", (got["orders"] as JsonArray).Select(o => (string)o["lord"] + " " + (string)o["do"])) == "lord_b defend,lord_c defend" && (got["propose"] as JsonArray).Count == 0 && (got["orders"] as JsonArray).All(o => o["each"] == null),
                  "an order for \"lord\" and \"each\" at once goes to nobody, one for nobody is none, and each lord gets his once (" + got["orders"].ToJsonString() + ")");
            Check((string)got["say"] == "One." && (string)got["detail"] == "Two.", "only the first line of \"say\" stands there");
            b.OnFront = _ => FrontBench.Quiet;
            b.Answer(room, b.Message(9));
            string why = b.Fronts.Last().Prompt;
            b.Answer(room, b.Message(10));
            Check(why.Contains("NOT GIVEN, of your answer to message #8") && why.Contains("\"rest\" at town_x") && why.Contains("\"free\"") && !b.Fronts.Last().Prompt.Contains("NOT GIVEN"), "and it reads that with its next message, once");
        }

        // lieutenant.task-own-talk
        private static void FrontSideBySide(string root)
        {
            var b = new FrontBench(root, "beside");
            using var mine = new ManualResetEventSlim(false);
            using var fronts = new ManualResetEventSlim(true);
            b.OnMine = _ => { mine.Wait(8000); return "{\"say\": \"MY-ANSWER.\"}"; };
            b.OnFront = _ => { fronts.Wait(8000); return "{\"say\": \"FRONT-ANSWER.\"}"; };
            b.Start();
            b.Say(1, "How stands Dale?");
            Check(Until(() => b.Mine.Count == 1), "my words are asked about");
            b.Ask(b.Message(1, "begin"));
            Check(Until(() => b.Got(true, 1) != null) && b.Got(false, 1) == null, "the front is answered while the lieutenant still thinks about my words");
            fronts.Reset();
            b.Ask(b.Message(2));
            Check(Until(() => b.Fronts.Count == 2), "the front is asked again");
            mine.Set();
            Check(Until(() => b.Got(false, 1) != null) && b.Got(true, 2) == null, "I am answered while the front's answer is still being written");
            b.Say(2, "And Erebor?");
            Check(Until(() => b.Got(false, 2) != null) && b.Got(true, 2) == null, "and once more");
            fronts.Set();
            Check(Until(() => b.Got(true, 2) != null), "then the front has its answer too");
            Check(b.Fronts.All(c => !c.Prompt.Contains("MY-ANSWER") && !c.Prompt.Contains("How stands Dale?")) && b.Mine.All(c => !c.Prompt.Contains("FRONT-ANSWER") && !c.Prompt.Contains(FrontRoom.Mark)) && !b.Mine.Select(c => c.Session).Intersect(b.Fronts.Select(c => c.Session)).Any(),
                  "neither sees the other's messages or answers");
            Check(File.Exists(Path.Combine(b.Dir, "memory-front", "camp", "conversation.json")) && File.Exists(Path.Combine(b.Dir, "memory", "camp", "conversation.json")), "each keeps a memory of its own");
            Check(b.Stop(), "both end with the war room");
            string log = File.ReadAllText(Path.Combine(b.Dir, "logs", "calls.jsonl"));
            List<JsonObject> lines = log.Split('\n').Where(l => l.Length > 0).Select(l => (JsonObject)JsonNode.Parse(l)).ToList();
            Check(lines.Count(l => (string)l["talk"] == "front" && (string)l["kind"] == "front") == 2 && lines.Count(l => l["talk"] == null && (string)l["kind"] == "chat") == 2, "the calls' record says which are the front's");
            string[] folders = Directory.GetDirectories(Directory.GetDirectories(Path.Combine(b.Dir, "logs", "calls"))[0]).Select(Path.GetFileName).ToArray();
            Check(folders.Count(f => f.Contains("-front-")) == 2 && folders.Length == 4, "and each call has a folder of its own (" + string.Join(", ", folders) + ")");
        }

        /// <summary>A call the game no longer waits for is stopped; one it still waits for isn't.</summary>
        private static void FrontNobodyWaits(string root)
        {
            var b = new FrontBench(root, "again");
            using var hang = new ManualResetEventSlim(false);
            b.Start();
            b.Ask(b.Message(1, "begin"));
            Check(Until(() => b.Got(true, 1) != null), "the front has begun");
            b.OnFront = p => { if (p.Contains("#2,")) hang.Wait(8000); return "{\"say\": \"" + (p.Contains("#2,") ? "LATE" : "IN TIME") + "\"}"; };
            b.Ask(b.Message(2));
            Until(() => b.Fronts.Count == 2);
            b.Ask(b.Message(3, "again"));
            Check(Until(() => b.Got(true, 3) != null, 4000) && (string)b.Got(true, 3)["say"] == "IN TIME" && b.Got(true, 2) == null, "asked once more, the old call is dropped at once and the new one answered");
            Check(b.Fronts.Last().Prompt.Contains("it asks once more") && (string)b.Fronts.Last().State["ForkAt"] == "u1" && b.Fronts.Last().Session == b.Fronts.First().Session, "in the conversation as it stood before the dropped one");
            hang.Set();

            using var slow = new ManualResetEventSlim(false);
            b.OnFront = p => { if (p.Contains("#4,")) slow.Wait(8000); return "{\"say\": \"DONE\"}"; };
            b.Ask(b.Message(4));
            Until(() => b.Fronts.Count == 4);
            b.Ask(b.Message(5, "words"));
            Thread.Sleep(700);
            slow.Set();
            Check(Until(() => b.Got(true, 5) != null) && (string)b.Got(true, 4)?["say"] == "DONE", "other news that comes meanwhile waits: the answer under way is still given");
            Check(!Until(() => b.Got(true, 2) != null, 400), "the dropped one never comes");
            b.Stop();
        }

        /// <summary>An error nobody thought of in one conversation leaves both going on.</summary>
        private static void FrontErrors(string root)
        {
            var b = new FrontBench(root, "errors");
            b.Start();
            b.OnFront = _ => throw new ApplicationException("the front's broke");
            b.Ask(b.Message(1, "begin"));
            Check(Until(() => b.Got(true, 1) != null) && (bool)b.Got(true, 1)["failed"], "an unexpected error in the front's conversation is an answer that failed");
            b.Say(1, "Are you there?");
            Check(Until(() => b.Got(false, 1) != null) && (string)b.Got(false, 1)["say"] == "Understood.", "and the lieutenant still answers me");
            b.OnMine = _ => throw new ApplicationException("mine broke");
            b.Say(2, "And now?");
            Check(Until(() => b.Got(false, 2) != null) && ((string)b.Got(false, 2)["say"]).Contains("could not answer"), "one in mine is told to me");
            b.OnFront = _ => FrontBench.Quiet;
            b.OnMine = _ => "{\"say\": \"Back.\"}";
            b.Ask(b.Message(2));
            b.Say(3, "Well?");
            Check(Until(() => b.Got(true, 2) != null && b.Got(false, 3) != null) && !(bool)b.Got(true, 2)["failed"] && (string)b.Got(false, 3)["say"] == "Back.", "and both go on");
            b.Stop();
        }

        /// <summary>A load of an earlier save takes the front's conversation back with it; a message of the game I left gets no answer.</summary>
        private static void FrontLoads(string root)
        {
            var b = new FrontBench(root, "loads");
            FrontRoom room = b.NewRoom();
            b.Answer(room, b.Message(1, "begin", 100));
            b.Answer(room, b.Message(2, "news", 110));
            b.Answer(room, b.Message(3, "news", 130));
            JsonObject loaded = b.Message(3, "news", 112, "L2");
            loaded["loaded_at"] = 111;
            loaded["save_history"] = JsonNode.Parse("{\"before\": [{\"load\": \"L1\", \"until\": 111}]}");
            b.Answer(room, loaded);
            FrontBench.Call c = b.Fronts.Last();
            Check(c.Prompt.StartsWith(FrontRoom.Mark, StringComparison.Ordinal) && c.Prompt.Contains("THE GAME WAS LOADED FROM AN EARLIER SAVE") && (string)c.State["ForkAt"] == "u2", "an earlier save: the conversation goes back to where it stood then, and is told so");

            // the message lies there, and I load a game before its answer has begun: passed by. The next one, with a number that was there before, is answered
            string lists = Path.Combine(Room.RootOverride, "data", "camp");
            Directory.CreateDirectory(lists);
            b.Ask(b.Message(4, "news", 113, "L2"));
            File.SetLastWriteTimeUtc(Path.Combine(b.Front, "chat.json"), DateTime.UtcNow.AddSeconds(-30));
            File.WriteAllText(Path.Combine(lists, "loads.jsonl"), new JsonObject { ["load_id"] = "L3", ["loaded_at"] = 80, ["wall"] = DateTime.Now.AddSeconds(-10).ToString("yyyy-MM-dd HH:mm:ss.fff"), ["agents"] = new JsonArray(new JsonObject { ["realm"] = "new_kingdom", ["workspace"] = b.Dir }) }.ToJsonString() + "\n");
            int asked = b.Fronts.Count;
            b.Start();
            Thread.Sleep(900);
            Check(b.Fronts.Count == asked && b.Got(true, 4) == null, "a message from before the load is passed by");
            b.Ask(b.Message(2, "news", 90, "L3"));
            Check(Until(() => b.Fronts.Count == asked + 1) && Until(() => File.GetLastWriteTimeUtc(b.File_(true, 2)) >= File.GetLastWriteTimeUtc(Path.Combine(b.Front, "chat.json"))), "one of the game now up is answered, though its number was there before");

            // a load while a call runs
            using var hang = new ManualResetEventSlim(false);
            b.OnFront = p => { if (p.Contains("#5,")) hang.Wait(8000); return "{\"say\": \"" + (p.Contains("#5,") ? "OLD GAME" : "NEW GAME") + "\"}"; };
            b.Ask(b.Message(5, "news", 95, "L3"));
            Until(() => b.Fronts.Count == asked + 2);
            b.Ask(b.Message(1, "news", 81, "L4"));
            Check(Until(() => (string)b.Got(true, 1)?["say"] == "NEW GAME", 4000) && b.Got(true, 5) == null, "a call for the game I left is stopped, and the new one's message answered");
            hang.Set();
            b.Stop();
            Directory.Delete(lists, true);
        }

        // lieutenant.task-with-the-save, and my own talk
        private static void FrontOtherGame(string root)
        {
            // a save of another game that is later than all this conversation knows: it isn't carried on as if that game were this one, my own talk with the lieutenant neither
            JsonObject Other(JsonObject m)
            {
                m["loaded_at"] = 131;
                m["load_id"] = "L9";
                m["hours"] = 132;
                m["save_history"] = JsonNode.Parse("{\"before\": [{\"load\": \"L1\", \"until\": 131}]}");
                return m;
            }
            var o = new FrontBench(root, "other-game");
            FrontRoom others = o.NewRoom();
            o.Answer(others, o.Message(1, "begin", 100));
            o.Answer(others, o.Message(2, "news", 110));
            JsonObject away = o.Message(3, "news", 112, "L2");
            away["loaded_at"] = 111;
            away["save_history"] = JsonNode.Parse("{\"before\": [{\"load\": \"L1\", \"until\": 111}]}");
            o.Answer(others, away);
            o.Answer(others, Other(o.Message(4)));
            FrontBench.Call c = o.Fronts.Last();
            Check(c.Prompt.Contains("A SAVE OF ANOTHER GAME") && (string)c.State["ForkAt"] == "u2", "a save of a game I had left, later than this one: the front's conversation goes back to where the two parted (" + (string)c.State["ForkAt"] + ")");
            o.Answer(others, o.Message(5, "news", 133, "L9"));
            Check(!o.Fronts.Last().Prompt.Contains("ANOTHER GAME") && o.Fronts.Last().State["ForkAt"] == null, "and goes on from there");
            var his = new LieutenantRoom(o.C, Path.Combine(o.Dir, "logs"));
            void Mine(int n, double hours, string load, JsonNode history)
            {
                o.Write(o.Channel, new JsonObject { ["number"] = n, ["said"] = "And now?", ["date"] = "Summer 4, 1091, 09:00", ["hours"] = hours, ["campaign"] = "camp", ["realm"] = "new_kingdom", ["load_id"] = load, ["loaded_at"] = load == "L1" ? 80 : hours, ["history"] = new JsonArray(), ["history_total"] = 0, ["save_history"] = history });
                his.Answer(LieutenantRoom.ReadChat(o.Channel));
            }
            int from = o.Fronts.Count;
            Mine(1, 100, "L1", null);
            string first = (string)JsonNode.Parse(Room.ReadShared(Directory.GetFiles(Path.Combine(o.Dir, "memory"), "conversation.json", SearchOption.AllDirectories)[0]))["LastUuid"];
            Mine(2, 111, "L2", JsonNode.Parse("{\"before\": [{\"load\": \"L1\", \"until\": 110}]}"));
            Check(o.Mine.Last().Prompt.Contains("THE GAME WAS LOADED AGAIN"), "my own talk: the same game loaded later on is carried on");
            Mine(3, 131, "L9", JsonNode.Parse("{\"before\": [{\"load\": \"L1\", \"until\": 131}]}"));
            Check(o.Mine.Last().Prompt.Contains("A SAVE OF ANOTHER GAME") && (string)o.Mine.Last().State["ForkAt"] == first && o.Fronts.Count == from, "my own talk goes back in the same way (" + (string)o.Mine.Last().State["ForkAt"] + ", " + first + ")");
            string kept = Path.Combine(o.Dir, "handovers-kept");
            Directory.CreateDirectory(kept);
            LieutenantRoom.KeepHandover(kept, "HANDOVER of the game I left.", 120, "Summer 5", "L2");
            Check(LieutenantRoom.NewestHandover(kept, 131, out _, Other(o.Message(1))) == null && LieutenantRoom.NewestHandover(kept, 131, out _, o.Message(1, "news", 131, "L2")) != null, "nor is a handover of another game taken for this one's");
        }

        private static void FrontRestart(string root)
        {
            var b = new FrontBench(root, "restart");
            b.Start();
            b.Ask(b.Message(1, "begin"));
            Until(() => b.Got(true, 1) != null);
            b.Stop();
            // the game takes the answer's file away
            File.Delete(b.File_(true, 1));
            b.Start();
            Thread.Sleep(900);
            Check(b.Fronts.Count == 1, "started again, the war room doesn't answer the same message twice");
            using var hang = new ManualResetEventSlim(false);
            b.OnFront = _ => { hang.Wait(8000); return FrontBench.Quiet; };
            b.Ask(b.Message(2));
            Until(() => b.Fronts.Count == 2);
            Check(b.Fronts.Last().Session == b.Fronts.First().Session && !b.Fronts.Last().Prompt.Contains("A NEW CONVERSATION"), "the conversation goes on");
            Check(b.Stop() && b.Got(true, 2) == null, "stopped in the middle of a call, it writes no answer");
            hang.Set();
            b.OnFront = _ => FrontBench.Quiet;
            b.Start();
            Check(Until(() => b.Got(true, 2) != null) && (string)b.Fronts.Last().State["ForkAt"] == "u1", "and answers that message after the next start, from where the conversation stood");
            // yesterday's message, which the game has long given up on
            b.Stop();
            b.Ask(b.Message(3));
            File.SetLastWriteTimeUtc(Path.Combine(b.Front, "chat.json"), DateTime.UtcNow.AddMinutes(-20));
            int asked = b.Fronts.Count;
            b.Start();
            Thread.Sleep(900);
            Check(b.Fronts.Count == asked, "a message nobody has waited for in a long time isn't asked about");
            b.Stop();
        }

        private static void FrontHandovers(string root)
        {
            var b = new FrontBench(root, "handovers");
            void Battle() => File.WriteAllText(Path.Combine(b.Channel, "spare.txt"), "battle");
            b.Start();
            b.Ask(b.Message(1, "begin"));
            Until(() => b.Got(true, 1) != null);
            Battle();
            Thread.Sleep(700);
            Check(b.Fronts.Count == 1, "at my battle a short conversation isn't handed over");
            b.Tokens = 70000;
            b.Ask(b.Message(2));
            Until(() => b.Got(true, 2) != null);
            Battle();
            Check(Until(() => File.Exists(Path.Combine(b.Dir, "memory-front", "camp", "lieutenant-handovers.jsonl")) && File.ReadAllText(Path.Combine(b.Dir, "memory-front", "camp", "lieutenant-handovers.jsonl")).Contains("handover-")), "one that has grown long is");
            string asked = b.Fronts.Last().Prompt;
            Check(asked.StartsWith(FrontRoom.Mark, StringComparison.Ordinal) && asked.Contains("WRITE YOUR HANDOVER NOW") && !asked.Contains("It holds Northgate.") && asked.Contains("- Harl [lord_harl]: defend Northgate") && !asked.Contains("lord_far") && !asked.Contains("conversation.txt"),
                  "asked for in the front's own words, with its lords' orders; its card stands in the conversation");
            b.Ask(b.Message(3));
            Until(() => b.Got(true, 3) != null);
            Check(b.Fronts.Last().Prompt.Contains("A NEW CONVERSATION ABOUT THIS FRONT BEGINS") && b.Fronts.Last().Prompt.Contains("This one is the front's.") && b.Fronts.Last().Session != b.Fronts.First().Session, "the next conversation begins from it");
            Check(b.Mine.IsEmpty, "the lieutenant's own conversation has nothing to do with it");

            // past the most a conversation may hold: the message is answered first, then it is handed over
            b.Tokens = 120000;
            b.OnFront = p => p.Contains("WRITE YOUR HANDOVER") ? (b.Got(true, 4) != null ? FrontBench.Handover("the front's, second") : null) : FrontBench.Quiet;
            b.Ask(b.Message(4, "danger"));
            string list = Path.Combine(b.Dir, "memory-front", "camp", "lieutenant-handovers.jsonl");
            Check(Until(() => File.ReadAllText(list).Split("handover-").Length == 3), "a full conversation answers first and is handed over then");

            // another front: a conversation of its own, without the first one's handover; back in the save from before it, the first one's is there again
            b.Tokens = 1000;
            b.OnFront = _ => FrontBench.Quiet;
            b.Ask(b.Message(5, "begin", 200, name: "south", since: 199));
            Until(() => b.Got(true, 5) != null);
            Check(b.Fronts.Last().Prompt.Contains("your ruler has handed you this front") && !b.Fronts.Last().Prompt.Contains("This one is the front's"), "another front has a conversation of its own, without the first one's handover");
            b.Ask(b.Message(6, "news", 205, name: "south and west", since: 199));
            Until(() => b.Got(true, 6) != null);
            Check(!b.Fronts.Last().Prompt.Contains("A NEW CONVERSATION"), "one that only gets another name goes on");
            b.Ask(b.Message(7, "begin", 205, name: "south", since: 199));
            Until(() => b.Got(true, 7) != null);
            Check(b.Fronts.Last().Prompt.Contains("A NEW CONVERSATION") && b.Fronts.Last().Prompt.Contains("your ruler has handed you this front"), "one handed over in the same hour as the last, while the game stood still, begins its own");
            JsonObject back = b.Message(8, "news", 151, "L2");
            back["loaded_at"] = 150;
            b.Ask(back);
            Until(() => b.Got(true, 8) != null);
            Check(b.Fronts.Last().Prompt.Contains("This one is the front's, second.") && b.Fronts.Last().Prompt.Contains("\"north\""), "and in a save from before it the first front has its own again");
            b.Stop();
        }

        // the lieutenant's own side: "task" in its answer, its instructions, and what it is told of its front
        private static void FrontTask(string root)
        {
            const string Task = "{\"do\":\"card\",\"card\":{\"name\":\"Nörd\",\"hold\":[\"town_north\"],\"pull_back\":0.5,\"odd\":[1,{\"x\":null}]}}";
            var b = new FrontBench(root, "task");
            var room = new LieutenantRoom(b.C, Path.Combine(b.Dir, "logs"));
            string Ask(int n, string said, JsonNode front = null)
            {
                b.Say(n, said);
                JsonObject chat = LieutenantRoom.ReadChat(b.Channel);
                chat["front"] = front;
                room.Answer(chat);
                return b.Mine.Last().Prompt;
            }
            b.OnMine = _ => "{\"say\": \"Here is the card.\", \"task\": " + Task + "}";
            Ask(1, "Take the north off my hands.");
            Check(b.Got(false, 1)["task"]?.ToJsonString() == JsonNode.Parse(Task).ToJsonString(), "the lieutenant's answer carries \"task\" as it wrote it");
            string text = File.ReadAllText((string)b.Mine.First().State["SystemFile"]);
            Check(text.Contains(FrontRoom.Section) && new[] { "\"do\": \"card\"", "\"do\": \"begin\"", "\"do\": \"change\"", "\"do\": \"tell\"", "\"do\": \"take_back\"" }.All(text.Contains) && text.Contains("only in the answer to words your ruler typed here after they could read the card") && text.Contains("\"task\": {"),
                  "its instructions say how a front is handed over, and that it begins only on my yes");
            foreach (string field in new[] { "name", "goal", "hold", "take", "places", "lords", "clan_lords", "pull_back", "stay", "report_days", "ends_when" })
                Check(text.Contains("\"" + field + "\""), "and what stands on a card: " + field);
            b.OnMine = _ => "{\"say\": \"Well enough.\"}";
            Check(Ask(2, "How goes it?", new JsonArray("Harl holds Northgate.")).Contains("YOUR FRONT (the one your ruler handed you; you run it in a conversation of its own)\n- Harl holds Northgate."), "what its front did is told with my words");

            // without the instructions for a front's conversation none can begin, and it knows why
            var w = new FrontBench(root, "task-without", instructions: false);
            var bare = new LieutenantRoom(w.C, Path.Combine(w.Dir, "logs"));
            w.OnMine = p => p.Contains("could not be read") ? "{\"say\": \"I can't take it on.\"}" : "{\"say\": \"I take it.\", \"task\": {\"do\": \"begin\"}}";
            w.Say(1, "Go ahead.");
            bare.Answer(LieutenantRoom.ReadChat(w.Channel));
            Check(w.Got(false, 1)["task"] == null && (string)w.Got(false, 1)["say"] == "I can't take it on." && w.Mine.Last().Prompt.Contains("warroom-front.md"), "without them no front begins, and the lieutenant is told why before it answers me");
            string without = File.ReadAllText((string)w.Mine.First().State["SystemFile"]);
            Check(without.Contains("No front can be handed to you now") && !without.Contains("\"do\": \"begin\""), "its instructions say so from the start");
            w.OnMine = _ => "{\"say\": \"I take it.\", \"task\": {\"do\": \"card\", \"card\": {}}}";
            w.Say(2, "Go ahead!");
            bare.Answer(LieutenantRoom.ReadChat(w.Channel));
            w.OnMine = _ => "{\"say\": \"Sorry.\", \"task\": {\"do\": \"take_back\"}}";
            w.Say(3, "Well?");
            bare.Answer(LieutenantRoom.ReadChat(w.Channel));
            Check(w.Got(false, 2)["task"] == null && w.Mine.Last().Prompt.Contains("THE FRONT IN YOUR LAST ANSWER WAS LEFT OUT") && w.Got(false, 3)["task"] != null, "written all the same, it is left out and the next message says why; taking one back always goes through");
            JsonObject refused = w.Answer(w.NewRoom(), w.Message(1, "begin"));
            Check((bool)refused["failed"] && w.Fronts.IsEmpty, "and a front's message is answered at once with none, without a call");

            // one whose memory is written anew each time has no conversation to keep that with: its next message begins with it, once
            var f = new FrontBench(root, "task-without-written", instructions: false, settings: "memory = written\ncouncil = off\nroute_tool = off\n");
            var fresh = new LieutenantRoom(f.C, Path.Combine(f.Dir, "logs"));
            f.OnMine = p => f.Mine.Count == 1 ? "{\"say\": \"I take it.\", \"task\": {\"do\": \"card\", \"card\": {}}}" : "{\"say\": \"Sorry.\"}";
            for (int n = 1; n <= 3; n++) { f.Say(n, "Take the north."); fresh.Answer(LieutenantRoom.ReadChat(f.Channel)); }
            Check(f.Got(false, 1)["task"] == null && f.Mine.Count(p => p.Prompt.Contains("THE FRONT IN YOUR LAST ANSWER WAS LEFT OUT")) == 1 && f.Mine.ElementAt(1).Prompt.Contains("warroom-front.md"), "with a memory written anew each time it reads that with its next message too");
        }
    }
}
