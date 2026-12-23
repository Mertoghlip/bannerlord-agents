using System.Globalization;
using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// Windows refuses to replace a file another program has open (Dec 23): "Access to the path is denied", in the war rooms' logs on ten days since Nov 29 and in the self-test's
        /// own runs. A file refused for a moment is written all the same; one refused for good ends no war room, an answer that could not be written counts as not given and is told,
        /// and one that was written is never given again or taken back. The test holds the files open as another program does. No real call: a stand-in for Claude Code answers.
        /// </summary>
        private static void RefusedFileTests(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
            int oldWait = LieutenantRoom.ReceiptWaitMs, oldReview = Room.ReviewWaitMs;
            TimeSpan oldBriefing = Room.BriefingWait;
            bool? oldGame = Room.GameRunningForTest;
            string data = Path.Combine(root, "refused-data");
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            PastTalk.ProjectsRoot = Path.Combine(root, "refused-projects");
            LieutenantRoom.ReceiptWaitMs = 100;
            Room.ReviewWaitMs = 100;
            Room.BriefingWait = TimeSpan.FromMilliseconds(100);
            Room.GameRunningForTest = true;
            try
            {
                foreach (Action<string> t in new Action<string>[] { RefusedWriteTests, RefusedLieutenantAnswers, RefusedLieutenantMemory, RefusedLieutenantHandover, RefusedWakes, RefusedReviews, RefusedHandover, RefusedOlderRoom })
                {
                    try { t(root); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Check(false, "refused files: " + t.Method.Name + " broke off: " + e.Message); }
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                Room.RootOverride = oldRoot;
                PastTalk.ProjectsRoot = oldProjects;
                LieutenantRoom.ReceiptWaitMs = oldWait;
                Room.ReviewWaitMs = oldReview;
                Room.BriefingWait = oldBriefing;
                Room.GameRunningForTest = oldGame;
                Claude.Fake = null;
            }
        }

        /// <summary>"WarRoom selftest refused": these checks alone, in seconds.</summary>
        public static int RefusedAlone()
        {
            string root = Path.Combine(Path.GetTempPath(), "warroom-selftest-refused");
            try { Directory.Delete(root, true); } catch (DirectoryNotFoundException) { }
            Directory.CreateDirectory(root);
            RefusedFileTests(root);
            Console.WriteLine(_failures == 0 ? "\nALL REFUSED-FILE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>A file held open as another program holds it: it can be read, and neither replaced nor deleted (made, empty, when it is not there).</summary>
        private static FileStream HoldOpen(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read);
        }

        private static void LetGo(FileStream held, int afterMs) => Task.Delay(afterMs).ContinueWith(_ => held.Dispose());

        /// <summary>Waits for something to happen while the war room runs; false when it does not in time, or the war room has ended.</summary>
        private static bool Until(Func<bool> what, Task room, int ms = 20000)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                try { if (what()) return true; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Text.Json.JsonException) { }
                if (room != null && room.IsCompleted) return false;
                Thread.Sleep(30);
            }
            return false;
        }

        private static string Ended(Task room) => !room.IsCompleted ? "it runs on" : "the war room ended: " + (room.Exception?.GetBaseException().Message ?? "stopped");

        private static void StopRoom(CancellationTokenSource stop, Task room)
        {
            stop.Cancel();
            try { room.Wait(20000); } catch (AggregateException) { }
        }

        private static JsonObject JsonOf(string file) => Room.ReadShared(file) is string t && t.Length > 0 ? JsonNode.Parse(t) as JsonObject : null;

        private static string LogOf(string logs) => Directory.Exists(logs) ? string.Concat(Directory.GetFiles(logs, "warroom-*.log").Select(f => Room.ReadShared(f) ?? "")) : "";

        // ---------- one file ----------

        private static void RefusedWriteTests(string root)
        {
            string file = Path.Combine(root, "refused-write", "state.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, "old");
            string problem = null;
            LetGo(HoldOpen(file), 300);
            try { Memory.Write(file, "new"); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { problem = e.Message; }
            Check(problem == null && File.ReadAllText(file) == "new", "refused files: one another program has open for a moment is replaced all the same (" + (problem ?? "written") + ")");

            Until(() => { using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return true; }, null, 2000);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using (HoldOpen(file))
            {
                try { Memory.Write(file, "newer"); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { problem = e.Message; }
                sw.Stop();
                Check(problem != null && sw.ElapsedMilliseconds >= 500 && sw.ElapsedMilliseconds < 4000 && Room.ReadShared(file) != "newer" && Directory.GetFiles(Path.GetDirectoryName(file)).Length == 1,
                      "refused files: one held for good gives its error after about a second of tries; the old file stands and nothing half-written is left beside it (" + sw.ElapsedMilliseconds + " ms, " + problem + ")");
            }
        }

        // ---------- the lieutenant ----------

        /// <summary>A lieutenant's war room running on a scratch channel; each message is answered with "Answer N." and a gift.</summary>
        private sealed class RefusedLieutenant : IDisposable
        {
            public readonly OverlapBench Bench;
            public readonly List<string> Prompts = new List<string>();
            public readonly string Logs, Memory;
            public readonly Task Run;
            private readonly CancellationTokenSource _stop = new CancellationTokenSource();
            private int _now;
            /// <summary>What happens while an answer is being written.</summary>
            public Action<int> Meanwhile;

            public RefusedLieutenant(string root, string name)
            {
                Bench = new OverlapBench(root, name);
                Logs = Path.Combine(Path.GetDirectoryName(Bench.Channel), "logs");
                Memory = Path.Combine(new Config { AgentDir = Path.GetDirectoryName(Bench.Channel), Channel = "warroom" }.MemoryDir, "camp");
                Func<string, string, CallResult> transcript = Claude.Fake;
                Claude.Fake = (p, s) =>
                {
                    CallResult r = transcript(p, s);
                    lock (Prompts) Prompts.Add(p);
                    Meanwhile?.Invoke(_now);
                    r.Text = "{\"say\": \"Answer " + _now + ".\", \"carry_out\": true, \"orders\": [{\"lord\": \"lord_M1_1\", \"do\": \"gift\", \"target\": \"lord_E6_1\", \"amount\": 50000}]}";
                    return r;
                };
                Run = Task.Run(() => Bench.Room.Run(_stop.Token));
            }

            public string Chat(int n) => Path.Combine(Bench.Channel, "orders", "chat-" + n + ".json");

            /// <summary>The ruler writes (unanswered: his words before these that no answer has come to, as the game sends them along); true once the war room has answered him in its log.</summary>
            public bool Say(int n, params string[] unanswered)
            {
                _now = n;
                Bench.Write(n, "Words " + n + ".", unanswered);
                return Until(() => System.Text.RegularExpressions.Regex.IsMatch(LogOf(Logs), "Message #" + n + "( \\(a new conversation\\))?: (answered in|could not be answered|its answer reached the game)"), Run);
            }

            public void Dispose() => StopRoom(_stop, Run);
        }

        private static void RefusedLieutenantAnswers(string root)
        {
            using var b = new RefusedLieutenant(root, "refused-answers");
            FileStream held = null;
            b.Meanwhile = n => { if (n == 1) LetGo(HoldOpen(b.Chat(1)), 300); else if (n == 2) held = HoldOpen(b.Chat(2)); };
            b.Say(1);
            JsonObject first = Until(() => JsonOf(b.Chat(1)) != null, b.Run, 3000) ? JsonOf(b.Chat(1)) : null;
            Check((string)first?["say"] == "Answer 1." && (first["orders"] as JsonArray)?.Count == 1, "refused files: the lieutenant's answer refused for a moment reaches the game whole (" + (first?.ToJsonString() ?? "none") + "; " + Ended(b.Run) + ")");
            b.Say(2);
            bool goesOn = b.Say(3, "Words 2.");
            held?.Dispose();
            JsonObject third = JsonOf(b.Chat(3));
            string prompt = b.Prompts.LastOrDefault() ?? "", log = LogOf(b.Logs);
            Check(goesOn && (string)third?["say"] == "Answer 3." && !b.Run.IsCompleted && string.IsNullOrEmpty(Room.ReadShared(b.Chat(2))) && log.Contains("Message #2") && log.Contains("could not be"),
                  "refused files: an answer refused for good does not end the lieutenant's war room: its log says so and the next message is answered (" + Ended(b.Run) + ")");
            string record = Room.ReadShared(Path.Combine(b.Memory, "chat.jsonl")) ?? "";
            Check(prompt.Contains("YOUR ANSWER TO MESSAGE #2 NEVER REACHED YOUR RULER") && !prompt.Contains("YOUR LAST ANSWER, TO MESSAGE #2, STANDS") && !record.Contains("\"chat\":2") && record.Contains("Answer 1."),
                  "refused files: it counts as not given: the lieutenant is told with the next message, and it is not in the record of what was said");
            // refused just long enough that only the word in the answer's place gets through
            b.Meanwhile = n => { if (n == 4) LetGo(HoldOpen(b.Chat(4)), 1500); };
            b.Say(4);
            JsonObject word = JsonOf(b.Chat(4));
            Check(((string)word?["say"] ?? "").Contains("nothing in it was carried out") && word["orders"] == null && (bool?)word["failed"] == true && !b.Run.IsCompleted,
                  "refused files: where that much can be written the ruler is told, in its place, that nothing of the answer counts, marked as a failed call's word (" + (word?.ToJsonString() ?? "none") + ")");
            b.Say(5, "Words 4.");
            b.Say(6);
            Check(b.Prompts.Count == 6 && b.Prompts[4].Contains("YOUR ANSWER TO MESSAGE #4 NEVER REACHED YOUR RULER") && !b.Prompts[3].Contains("NEVER REACHED YOUR RULER") && !b.Prompts[5].Contains("NEVER REACHED YOUR RULER"), "refused files: and the lieutenant is told of each once (" + b.Prompts.Count + " calls for 6 messages)");
        }

        private static void RefusedLieutenantMemory(string root)
        {
            using var b = new RefusedLieutenant(root, "refused-memory");
            b.Say(1);
            // refused just after the answer went out: the record of what was said is the first thing written then, and touched at no other time
            using (HoldOpen(Path.Combine(b.Memory, "chat.jsonl")))
            {
                bool answered = b.Say(2);
                Thread.Sleep(300);
                JsonObject second = JsonOf(b.Chat(2));
                Check(answered && (string)second?["say"] == "Answer 2." && (second["orders"] as JsonArray)?.Count == 1 && !b.Run.IsCompleted,
                      "refused files: an answer already given stands when what is written right after it is refused; \"I could not answer that\" never takes its place ("
                      + ((string)second?["say"] ?? "none") + "; " + Ended(b.Run) + ")");
            }
            string state = Path.Combine(b.Memory, "conversation.json");
            using (HoldOpen(state))
            {
                bool answered = b.Say(3);
                Thread.Sleep(300);
                JsonObject third = JsonOf(b.Chat(3));
                Check(answered && (string)third?["say"] == "Answer 3." && !b.Run.IsCompleted, "refused files: with the conversation's state held from before the call, the answer is given all the same ("
                      + ((string)third?["say"] ?? "none") + "; " + Ended(b.Run) + ")");
                Check(b.Say(4) && (string)JsonOf(b.Chat(4))?["say"] == "Answer 4." && b.Prompts.Count == 4, "refused files: and the lieutenant goes on answering while they are held (" + b.Prompts.Count + " calls for 4 messages)");
            }
            Check(Until(() => (int?)JsonOf(state)?["Number"] == 4, b.Run, 9000), "refused files: once they are free the conversation's state is written, with no new message");
        }

        private static void RefusedLieutenantHandover(string root)
        {
            var bench = new OverlapBench(root, "refused-handover");
            bench.Write(1, "Words.");
            bench.Answer("{\"say\": \"Yes.\"}");
            string memory = Path.Combine(new Config { AgentDir = Path.GetDirectoryName(bench.Channel), Channel = "warroom" }.MemoryDir, "camp");
            Func<string, string, CallResult> before = Claude.Fake;
            Claude.Fake = (p, s) => { CallResult r = before(p, s); r.Text = "HANDOVER, Summer 4, 1089. " + string.Join("\n\n", Enumerable.Range(1, 8).Select(i => i + ". " + new string('w', 120))); return r; };
            bool kept = true;
            string broke = null;
            using (HoldOpen(Path.Combine(memory, LieutenantRoom.HandoverList)))
                try { kept = bench.Room.Handover("a test", 1); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
            bool goesOn = bench.Room.TalkNow.Started;
            bool later = bench.Room.Handover("a test", 1);
            Check(broke == null && !kept && goesOn && later && !bench.Room.TalkNow.Started,
                  "refused files: the lieutenant's handover that cannot be written ends neither its war room nor its conversation, and is written when it can be (" + (broke ?? kept + ", " + goesOn + ", " + later) + ")");
        }

        // ---------- the realms' agents ----------

        /// <summary>A realm's war room on a scratch channel, the game's side of it (wakes, briefings) written by the test.</summary>
        private sealed class RefusedRealm
        {
            public readonly string Channel, Logs;
            public readonly Config C;
            public readonly Room Room;
            public readonly List<string> Prompts = new List<string>();
            public int Now;
            public Action<string> Meanwhile;
            public Func<string, string> Reply;

            public RefusedRealm(string root, string name, bool continuous = true)
            {
                string agent = Path.Combine(root, name);
                Channel = Path.Combine(agent, "warroom");
                Logs = Path.Combine(agent, "logs");
                Directory.CreateDirectory(Path.Combine(Channel, "orders"));
                File.WriteAllText(Path.Combine(agent, "warroom-system.md"), "# War council\n\n## How you are asked\n\nWakes.\n\n## Rules\n\nOnly your lords.\n");
                File.WriteAllText(Path.Combine(Channel, "council.txt"), "COUNCIL BRIEFING FOR ORCS, Summer 1, 1087, 17:00\n");
                File.WriteAllText(Path.Combine(Channel, "report.txt"), "SITUATION\n");
                C = new Config { AgentDir = agent, Channel = "warroom", MemoryMode = continuous ? "continuous" : "written", RouteTool = false };
                Room = new Room(C, Logs);
                string projects = Path.Combine(PastTalk.ProjectsRoot, name);
                Directory.CreateDirectory(projects);
                Claude.Fake = (p, s) =>
                {
                    lock (Prompts) Prompts.Add(p);
                    if (!string.IsNullOrEmpty(s)) File.WriteAllText(Path.Combine(projects, s + ".jsonl"), "{\"type\":\"user\",\"message\":{\"role\":\"user\",\"content\":\"x\"},\"uuid\":\"u1\"}\n");
                    Meanwhile?.Invoke(p);
                    return new CallResult { Ok = true, Raw = "{\"type\":\"assistant\"}", LastContext = 60_000, LastUuid = "u" + Prompts.Count,
                                            Text = Reply?.Invoke(p) ?? "{\"poke\": " + Now + ", \"plan\": \"Plan " + Now + ".\", \"orders\": [{\"lord\": \"lord_lek\", \"do\": \"hold\"}]}" };
                };
            }

            public void Poke(int n, double hours)
            {
                Now = n;
                string date = "Summer 1, 1087, " + (n % 24).ToString("00", CultureInfo.InvariantCulture) + ":00";
                File.WriteAllText(Path.Combine(Channel, "poke.json"), "{\"number\":" + n + ",\"hours\":" + hours.ToString(CultureInfo.InvariantCulture) + ",\"date\":\"" + date + "\",\"campaign\":\"cr\",\"realm\":\"orcs\",\"load_id\":\"L1\",\"loaded_at\":990}");
                File.WriteAllText(Path.Combine(Channel, "poke.txt"), "POKE #" + n + ", " + date + "\nAnswer.\n\nWHY YOU ARE ASKED NOW\n- Lasgalor is quiet.\n");
                File.AppendAllText(Path.Combine(Channel, "pokes.log"), "#" + n + " | " + date + " | news\n");
            }

            public string Orders(string file) => Path.Combine(Channel, "orders", file);
            public string MemoryFile(string file) => Path.Combine(C.MemoryDir, "cr", file);
            public string Text => File.ReadAllText(Path.Combine(Channel, "poke.txt"));
            public bool Answered(int n, Task run) => Until(() => System.Text.RegularExpressions.Regex.IsMatch(LogOf(Logs), "(Wake|Poke) #" + n + "( \\(a new conversation\\))?: (\\d+ order|NO ANSWER|it could not)"), run);
        }

        /// <summary>An orders file named by the second it is written in, held whichever of the next twelve that is.</summary>
        private static List<FileStream> HoldNames(RefusedRealm b, string name) =>
            Enumerable.Range(0, 12).Select(s => HoldOpen(b.Orders(name + DateTime.Now.AddSeconds(s).ToString("HHmmss", CultureInfo.InvariantCulture) + ".json"))).ToList();

        private static void RefusedWakes(string root)
        {
            var b = new RefusedRealm(root, "refused-wakes");
            using var stop = new CancellationTokenSource();
            FileStream held = null;
            b.Meanwhile = p => { if (b.Now == 2 && held == null) held = HoldOpen(b.Orders("poke-2.json")); };
            Task run = Task.Run(() => b.Room.RunContinuous(stop.Token));
            b.Poke(1, 1001);
            b.Answered(1, run);
            b.Poke(2, 1002);
            b.Answered(2, run);
            b.Poke(3, 1003);
            bool goesOn = b.Answered(3, run);
            held?.Dispose();
            string prompt = b.Prompts.LastOrDefault() ?? "", notes = Room.ReadShared(b.MemoryFile("notes.md")) ?? "", log = LogOf(b.Logs);
            Check(goesOn && !run.IsCompleted && JsonOf(b.Orders("poke-3.json")) != null && log.Contains("Wake #2: NO ANSWER") && b.Prompts.Count == 3,
                  "refused files: a wake's answer refused for good does not end the realm's war room: its log says so and the next wake is answered (" + Ended(run) + ")");
            Check(prompt.Contains("Your answer to wake #2 never reached the game") && !notes.Contains("Plan 2."), "refused files: it counts as not given: the agent is told with its next message, and the plan in it is not kept");
            StopRoom(stop, run);

            // the question about lords with no order, its answer refused
            b.Poke(4, 1004);
            var held4 = new List<FileStream>();
            b.Meanwhile = p => { if (held4.Count == 0) held4.AddRange(HoldNames(b, "poke-4-lords-")); };
            b.Reply = p => p.Contains("LORDS WITH NO ORDER OF YOURS") ? "{\"poke\": 4, \"lessons\": [\"A lesson that was lost.\"], \"orders\": [{\"lord\": \"lord_lek\", \"do\": \"hold\"}]}" : null;
            string broke = null;
            try { b.Room.AskAboutLordsForTest(4, new List<Room.Unordered> { new Room.Unordered { Id = "lord_lek", Name = "Lek", Men = 300 } }, new PokeMeta { Number = 4, Hours = 1004, Date = "Summer 1", Campaign = "cr", LoadId = "L1" }); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
            foreach (FileStream f in held4) f.Dispose();
            b.Meanwhile = null;
            b.Room.Wake(4, "Summer 1", b.Text);
            Check(broke == null && b.Prompts[b.Prompts.Count - 1].Contains("Your answer to the question about lords with no order never reached the game") && (Room.ReadShared(b.MemoryFile("notes.md")) ?? "").Contains("Plan 4.") && !(Room.ReadShared(b.MemoryFile("notes.md")) ?? "").Contains("lesson that was lost"),
                  "refused files: the same for the question about lords with no order (" + (broke ?? "told") + ")");
        }

        private static void RefusedReviews(string root)
        {
            var b = new RefusedRealm(root, "refused-reviews");
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            b.Reply = p => p.Contains("review", StringComparison.OrdinalIgnoreCase) && b.Now < 9 ? "{\"poke\": " + b.Now + ", \"plan\": \"Review " + b.Now + ".\", \"orders\": [{\"lord\": \"lord_lek\", \"do\": \"hold\"}], \"review_in\": 24}" : null;
            b.Room.TalkNow.NextReviewHours = 1004;
            b.Poke(4, 1004);
            string[] Given() => Directory.GetFiles(Path.Combine(b.Channel, "orders"), "poke-*-council-*.json").Where(f => new FileInfo(f).Length > 0).ToArray();
            string due = b.Room.ReviewDue(1004), broke = null;
            bool sat = false;
            using (HoldOpen(b.MemoryFile("notes.md")))
                try { sat = b.Room.Review(due); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
            Check(due != null && broke == null && sat && Given().Length == 1 && b.Room.ReviewDue(1005) == null,
                  "refused files: a review whose answer went out has sat, though the memory was refused after it: it does not sit again and give its orders twice (" + (broke ?? "sat " + sat) + ", " + Given().Length + " given, due again: " + (b.Room.ReviewDue(1005) ?? "no") + ")");

            // its orders file itself refused, whatever second it is named by
            b.Room.TalkNow.NextReviewHours = 1006;
            b.Poke(6, 1006);
            var held = new List<FileStream>();
            b.Meanwhile = p => { if (held.Count == 0) held.AddRange(HoldNames(b, "poke-6-council-")); };
            broke = null;
            sat = true;
            try { sat = b.Room.Review("the hour you set for it has come"); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
            foreach (FileStream f in held) f.Dispose();
            b.Meanwhile = null;
            string again = b.Room.ReviewDue(1006);
            b.Poke(7, 1007);
            b.Room.Wake(7, "Summer 1", b.Text);
            string prompt = b.Prompts.LastOrDefault() ?? "";
            Check(broke == null && !sat && again != null && Given().Length == 1 && prompt.Contains("Your answer to your strategy review never reached the game") && prompt.Contains("The review sits again."),
                  "refused files: a review whose answer could not be written has not sat: the agent is told, and it sits again (" + (broke ?? "sat " + sat) + ", due: " + (again ?? "no") + ")");
        }

        private static void RefusedHandover(string root)
        {
            var b = new RefusedRealm(root, "refused-realm-handover");
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            b.Reply = p => "HANDOVER, Orcs, Summer 1. " + string.Join("\n\n", Enumerable.Range(1, 8).Select(i => i + ". " + new string('w', 120)));
            bool kept = true;
            string broke = null;
            using (HoldOpen(b.MemoryFile("story.md")))
                try { kept = b.Room.Handover("a test", null); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
            bool goesOn = b.Room.TalkNow.Started;
            bool later = b.Room.Handover("a test", null);
            Check(broke == null && !kept && goesOn && later && !b.Room.TalkNow.Started && (Room.ReadShared(b.MemoryFile("story.md")) ?? "").StartsWith("HANDOVER"),
                  "refused files: a realm's handover that cannot be written ends neither its war room nor its conversation, and is written when it can be (" + (broke ?? kept + ", " + goesOn + ", " + later) + ")");
        }

        private static void RefusedOlderRoom(string root)
        {
            var b = new RefusedRealm(root, "refused-older", continuous: false);
            using var stop = new CancellationTokenSource();
            FileStream held = null;
            b.Meanwhile = p => { if (b.Now == 1 && held == null) held = HoldOpen(b.Orders("poke-1.json")); };
            Task run = Task.Run(() => b.Room.Run(stop.Token));
            b.Poke(1, 1001);
            b.Answered(1, run);
            b.Poke(2, 1002);
            bool goesOn = b.Answered(2, run);
            held?.Dispose();
            Check(goesOn && !run.IsCompleted && JsonOf(b.Orders("poke-2.json")) != null && LogOf(b.Logs).Contains("Poke #1: NO ANSWER"),
                  "refused files: nor does it end the war room that keeps no conversation (" + Ended(run) + ")");
            using (HoldOpen(b.MemoryFile("notes.md")))
            {
                b.Poke(3, 1003);
                bool given = b.Answered(3, run);
                Check(given && !run.IsCompleted && JsonOf(b.Orders("poke-3.json")) != null && LogOf(b.Logs).Contains("The memory could not be written"), "refused files: nor does its memory refused after an answer (" + Ended(run) + ")");
            }
            StopRoom(stop, run);

            // its council: sat once its orders are out, whatever is refused after them
            b.Poke(5, 1100);
            string[] Councils() => Directory.GetFiles(Path.Combine(b.Channel, "orders"), "poke-*-council-*.json").Where(f => new FileInfo(f).Length > 0).ToArray();
            int already = Councils().Length;   // the running room may have held one of its own
            string due = b.Room.CouncilDue(1100), broke = null;
            bool sat = false;
            using (HoldOpen(b.MemoryFile("notes.md")))
                try { sat = b.Room.SitCouncil("a test"); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
            Check(due != null && broke == null && sat && Councils().Length == already + 1 && b.Room.CouncilDue(1101) == null,
                  "refused files: nor is its council held twice for the memory refused after its orders went out (" + (broke ?? "sat " + sat) + ", " + (Councils().Length - already) + " given, due again: " + (b.Room.CouncilDue(1101) ?? "no") + ")");
        }
    }
}
