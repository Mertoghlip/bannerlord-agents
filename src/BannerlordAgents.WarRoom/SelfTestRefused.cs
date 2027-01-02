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
        /// <param name="only">Parts of these checks by name; none: all of them.</param>
        private static void RefusedFileTests(string root, params string[] only)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
            int oldWait = LieutenantRoom.ReceiptWaitMs, oldReview = Room.ReviewWaitMs;
            TimeSpan oldBriefing = Room.BriefingWait, oldFresh = Room.FreshWait;
            bool? oldGame = Room.GameRunningForTest;
            string data = Path.Combine(root, "refused-data");
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            PastTalk.ProjectsRoot = Path.Combine(root, "refused-projects");
            LieutenantRoom.ReceiptWaitMs = 100;
            Room.ReviewWaitMs = 100;
            Room.BriefingWait = Room.FreshWait = TimeSpan.FromMilliseconds(100);
            Room.GameRunningForTest = true;
            // what could not be saved is written again after half a second here, not five (a version without that setting keeps its five)
            System.Reflection.FieldInfo saveAgain = typeof(Room).Assembly.GetType("BannerlordAgents.WarRoom.Disk")?.GetField("SaveAgainMs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            object oldSaveAgain = saveAgain?.GetValue(null);
            saveAgain?.SetValue(null, 500);
            int oldReadAgain = Room.ReadAgainMs;
            Room.ReadAgainMs = 300;
            try
            {
                foreach (Action<string> t in new Action<string>[] { RefusedWriteTests, RefusedLieutenantAnswers, RefusedLieutenantMemory, RefusedLieutenantHandover, RefusedWakes, RefusedReviews, RefusedOpenings, RefusedConversation, RefusedHandover, FaultsGoOn, RefusedPaying, RefusedMarks, RefusedOlderRoom, UnreadFiles, UnreadMemory, UnreadBlank, OtherCampaignTests, WakeWithoutDetails, ChroniclerCutBack, HeldCheckpoints, HeldMemory, HeldThroughRestart, HeldNewsOnce, HeldRepeatedCall, HeldPause, HeldHandoverList })
                {
                    if (only.Length > 0 && !only.Any(o => t.Method.Name.Contains(o, StringComparison.OrdinalIgnoreCase))) continue;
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
                Room.FreshWait = oldFresh;
                Room.GameRunningForTest = oldGame;
                saveAgain?.SetValue(null, oldSaveAgain);
                Room.ReadAgainMs = oldReadAgain;
                Claude.Fake = null;
            }
        }

        /// <summary>"WarRoom selftest refused [names]": these checks alone, or those of the parts named (HeldPause).</summary>
        public static int RefusedAlone(string[] only)
        {
            string root = Path.Combine(Path.GetTempPath(), "warroom-selftest-refused");
            try { Disk.Try(() => Directory.Delete(root, true)); } catch (DirectoryNotFoundException) { }
            Directory.CreateDirectory(root);
            RefusedFileTests(root, only);
            Console.WriteLine(_failures == 0 ? "\nALL REFUSED-FILE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>A file held open as another program holds it: it can be read, and neither replaced nor deleted (made, empty, when it is not there).</summary>
        private static FileStream HoldOpen(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read);
        }

        /// <summary>Lets files go once the war room has been refused so many times and is about to try again (Dec 25: not after so many milliseconds, which a busy computer stretched past its tries).</summary>
        private static void LetGoAfter(int refusals, params FileStream[] held)
        {
            int n = 0;
            Disk.Retrying = () =>
            {
                if (Interlocked.Increment(ref n) != refusals) return;
                Disk.Retrying = null;
                foreach (FileStream f in held) f.Dispose();
            };
        }

        /// <summary>How often a refused file is tried again while this is done.</summary>
        private static int RetriesIn(Action what)
        {
            int n = 0;
            Disk.Retrying = () => Interlocked.Increment(ref n);
            try { what(); } finally { Disk.Retrying = null; }
            return n;
        }

        /// <summary>Waits for something to happen while the war room runs; false when it does not in time, or the war room has ended.</summary>
        private static bool Until(Func<bool> what, Task room, int ms = SlowMs)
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
            try { room.Wait(SlowMs); } catch (AggregateException) { }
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
            LetGoAfter(2, HoldOpen(file));
            try { Memory.Write(file, "new"); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { problem = e.Message; }
            Check(problem == null && File.ReadAllText(file) == "new", "refused files: one another program has open for a moment is replaced all the same (" + (problem ?? "written") + ")");

            using (HoldOpen(file))
            {
                int again = RetriesIn(() => { try { Memory.Write(file, "newer"); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { problem = e.Message; } });
                int waits = Disk.Patient.Sum();
                Check(problem != null && again == Disk.Patient.Length && again == 5 && waits >= 500 && waits <= 1500 && Room.ReadShared(file) != "newer" && Directory.GetFiles(Path.GetDirectoryName(file)).Length == 1,
                      "refused files: one held for good gives its error after about a second of tries; the old file stands and nothing half-written is left beside it (" + again + " tries more over " + waits + " ms, " + problem + ")");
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
            b.Meanwhile = n => { if (n == 1) LetGoAfter(2, HoldOpen(b.Chat(1))); else if (n == 2) held = HoldOpen(b.Chat(2)); };
            b.Say(1);
            JsonObject first = Until(() => JsonOf(b.Chat(1)) != null, b.Run) ? JsonOf(b.Chat(1)) : null;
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
            // refused just long enough that only the word in the answer's place gets through: the answer's own tries, and the word's first
            b.Meanwhile = n => { if (n == 4) LetGoAfter(Disk.Patient.Length + 1, HoldOpen(b.Chat(4))); };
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
            Check(Until(() => (int?)JsonOf(state)?["Number"] == 4, b.Run), "refused files: once they are free the conversation's state is written, with no new message");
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

            private readonly bool _files;

            public RefusedRealm(string root, string name, bool continuous = true, bool files = false)
            {
                _files = files;
                string agent = Path.Combine(root, name);
                Channel = Path.Combine(agent, "warroom");
                Logs = Path.Combine(agent, "logs");
                Directory.CreateDirectory(Path.Combine(Channel, "orders"));
                File.WriteAllText(Path.Combine(agent, "warroom-system.md"), "# War council\n\n## How you are asked\n\nWakes.\n\n## Rules\n\nOnly your lords.\n");
                File.WriteAllText(Path.Combine(Channel, "council.txt"), "COUNCIL BRIEFING FOR ORCS, Summer 1, 1087, 17:00\n");
                File.WriteAllText(Path.Combine(Channel, "report.txt"), "SITUATION\n");
                C = new Config { AgentDir = agent, Channel = "warroom", MemoryMode = continuous ? "continuous" : "written", RouteTool = false, Context = files ? "files" : "report", EveryLordOrdered = false };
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

            public void Poke(int n, double hours, string why = "Lasgalor is quiet.", string campaign = "cr", string load = "L1", double loadedAt = 990, string before = null)
            {
                Now = n;
                string date = "Summer 1, 1087, " + (n % 24).ToString("00", CultureInfo.InvariantCulture) + ":00";
                File.WriteAllText(Path.Combine(Channel, "poke.json"), "{\"number\":" + n + ",\"hours\":" + hours.ToString(CultureInfo.InvariantCulture) + ",\"date\":\"" + date + "\",\"campaign\":\"" + campaign + "\",\"realm\":\"orcs\",\"load_id\":\"" + load + "\",\"loaded_at\":"
                                                                      + loadedAt.ToString(CultureInfo.InvariantCulture) + (before != null ? ",\"history\":{\"found\":\"marked\",\"before\":" + before + "}" : "") + "}");
                File.WriteAllText(Path.Combine(Channel, "poke.txt"), "POKE #" + n + ", " + date + "\nAnswer.\n\nWHY YOU ARE ASKED NOW\n- " + why + "\n");
                if (_files)
                {
                    Directory.CreateDirectory(Path.Combine(Channel, "book"));
                    File.WriteAllText(Path.Combine(Channel, "book", "poke-" + n + ".json"), "{\"poke\":" + n + ",\"hours\":" + hours.ToString(CultureInfo.InvariantCulture) + ",\"date\":\"" + date + "\",\"realm\":\"orcs\",\"lists\":{\"lords\":[]},\"pages\":{}}");
                }
                File.AppendAllText(Path.Combine(Channel, "pokes.log"), "#" + n + " | " + date + " | news\n");
            }

            public string Orders(string file) => Path.Combine(Channel, "orders", file);
            public string MemoryFile(string file) => Path.Combine(C.MemoryDir, "cr", file);
            public string Text => File.ReadAllText(Path.Combine(Channel, "poke.txt"));
            public bool Answered(int n, Task run) => Until(() => System.Text.RegularExpressions.Regex.IsMatch(LogOf(Logs), "(Wake|Poke) #" + n + "( \\(a new conversation\\))?: (\\d+ order|NO ANSWER|it could not)"), run);
        }

        /// <summary>An orders file named by the second it is written in, held whichever of the next two minutes that is.</summary>
        private static List<FileStream> HoldNames(RefusedRealm b, string name)
        {
            DateTime now = DateTime.Now;   // once: asked for each name anew, a second that turned over in between left out the very next one, and the answer was written after all
            return Enumerable.Range(0, 120).Select(s => HoldOpen(b.Orders(name + now.AddSeconds(s).ToString("HHmmss", CultureInfo.InvariantCulture) + ".json"))).ToList();
        }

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

        /// <summary>A private field of a war room, set for a check (nothing when this version has no such field).</summary>
        private static void SetField(Room room, string field, object value) => typeof(Room).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(room, value);

        private static object FieldOf(Room room, string field) => typeof(Room).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(room);

        /// <summary>A new conversation's opening answer refused: it has no hour of a review yet, so nothing had it sit again, though the agent was told so.</summary>
        private static void RefusedOpenings(string root)
        {
            // after a hand-over, the new conversation begins with a review
            var b = new RefusedRealm(root, "refused-opening", files: true);
            b.Reply = p => p.Contains("WRITE YOUR HANDOVER NOW") ? "{\"pages\": [], \"handover\": \"HANDOVER, Orcs, Summer 1 (" + new string('w', 400) + ")\"}" : null;
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            var held = new List<FileStream>();
            b.Meanwhile = p => { if (held.Count == 0 && b.Prompts.Count > 0 && !p.Contains("WRITE YOUR HANDOVER NOW")) held.AddRange(HoldNames(b, "poke-1-council-")); };
            bool over = b.Room.HandoverThenOpen("a test", null);
            foreach (FileStream f in held) f.Dispose();
            b.Meanwhile = null;
            string now = b.Room.ReviewDue(1001), later = b.Room.ReviewDue(1001 + 96);
            int calls = b.Prompts.Count;
            bool sat = now != null && b.Room.Review(now);
            Check(over && held.Count > 0 && b.Room.TalkNow.Started && now != null && later != null && sat && b.Prompts.Count == calls + 1 && b.Prompts[calls].Contains("The review sits again.") && b.Room.ReviewDue(1002) == null,
                  "refused files: a new conversation's opening review whose answer could not be written after a handover sits again (due at once: " + (now ?? "no") + "; four days later: " + (later ?? "no") + ")");

            // on a first look, whose one message is the opening and the review in one
            b = new RefusedRealm(root, "refused-first-look", files: true);
            FileStream first = null;
            b.Meanwhile = p => first ??= HoldOpen(b.Orders("poke-1.json"));
            b.Poke(1, 1001, "First look since the campaign was loaded.");
            b.Room.Wake(1, "Summer 1", b.Text);
            first?.Dispose();
            b.Meanwhile = null;
            now = b.Room.ReviewDue(1001);
            later = b.Room.ReviewDue(1001 + 96);
            sat = now != null && b.Room.Review(now);
            Check(b.Room.TalkNow.Started && now != null && later != null && sat && b.Room.ReviewDue(1002) == null, "refused files: and so does a first look's (due at once: " + (now ?? "no") + "; four days later: " + (later ?? "no") + ")");
        }

        /// <summary>conversation.json that cannot be read, not even that: as the war room starts, at its first wakes, and when another campaign is loaded.</summary>
        private static void RefusedConversation(string root)
        {
            var b = new RefusedRealm(root, "refused-conversation");
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            string session = (string)JsonOf(b.MemoryFile("conversation.json"))?["SessionId"];
            var again = new Room(b.C, b.Logs);
            using var stop = new CancellationTokenSource();
            Task run;
            bool second, third;
            using (new FileStream(b.MemoryFile("conversation.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                run = Task.Run(() => again.RunContinuous(stop.Token));
                // a war room just started passes by what was there: this wake comes to it
                Until(() => LogOf(b.Logs).Contains("Waiting for the next wake (last answered #1"), run);
                b.Poke(2, 1002);
                second = b.Answered(2, run);
                b.Poke(3, 1003);
                third = b.Answered(3, run);
            }
            // the newest wake is answered then, with no new one (Dec 25)
            bool carriedOn = Until(() => JsonOf(b.Orders("poke-3.json")) != null, run) && b.Answered(3, run);
            // its next review falls due an hour and a half on: in the other campaign's game, were this conversation still up
            b.Reply = p => b.Now == 4 ? "{\"poke\": 4, \"orders\": [], \"review_in\": 1.5}" : null;
            b.Poke(4, 1004);
            bool fourth = b.Answered(4, run) && JsonOf(b.Orders("poke-4.json")) != null;
            Check(second && third && carriedOn && fourth && !run.IsCompleted && b.Prompts.Count == 3 && !b.Prompts[1].Contains("A NEW CONVERSATION") && (string)JsonOf(b.MemoryFile("conversation.json"))?["SessionId"] == session,
                  "refused files: a conversation that cannot be read ends no war room, at its start or at a wake, and is carried on once it can be (" + Ended(run) + ", " + b.Prompts.Count + " calls)");

            // another campaign loaded, whose conversation cannot be read
            string other = Path.Combine(b.C.MemoryDir, "cother");
            Directory.CreateDirectory(other);
            File.WriteAllText(Path.Combine(other, "notes.md"), "## Plan\nThe other campaign's.\n");
            File.WriteAllText(Path.Combine(other, "conversation.json"), "{\"SessionId\": \"s-other\", \"Number\": 77}");
            using (new FileStream(Path.Combine(other, "conversation.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                b.Poke(5, 1005, campaign: "cother");
                b.Answered(5, run);
                b.Poke(6, 1006, campaign: "cother");
                b.Answered(6, run);
                Thread.Sleep(600);   // a quiet moment or two, with the hour of the other campaign's game
                StopRoom(stop, run);
            }
            JsonObject before = JsonOf(b.MemoryFile("conversation.json"));
            Check((string)before?["SessionId"] == session && (int?)before["Number"] == 4 && (int?)before["Messages"] == 3 && b.Prompts.Count == 3 && (int?)JsonOf(Path.Combine(other, "conversation.json"))?["Number"] == 77,
                  "refused files: nor is the campaign's before written over, or asked in its place, when the loaded one's cannot be read (its last wake #" + before?["Number"] + ", " + before?["Messages"] + " messages)");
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

        /// <summary>No call is paid for again and again whose result cannot be kept: handovers past the size limit, reviews, and every wake or poke.</summary>
        private static void RefusedPaying(string root)
        {
            // a conversation past its ceiling is handed over after every wake until it is
            var b = new RefusedRealm(root, "refused-ceiling");
            b.C.CompactAtTokens = b.C.CompactHardTokens = 50_000;
            b.C.CompactGrowthTokens = 0;
            b.Reply = p => p.Contains("WRITE YOUR HANDOVER NOW") ? "HANDOVER, Orcs, Summer 1. " + string.Join("\n\n", Enumerable.Range(1, 8).Select(i => i + ". " + new string('w', 120))) : null;
            int Handovers() => b.Prompts.Count(p => p.Contains("WRITE YOUR HANDOVER NOW"));
            FileStream story = null;
            // held from the first handover's call on: that one is paid for before anyone can know
            b.Meanwhile = p => { if (p.Contains("WRITE YOUR HANDOVER NOW")) story ??= HoldOpen(b.MemoryFile("story.md")); };
            for (int n = 1; n <= 4; n++)
            {
                b.Poke(n, 1000 + n);
                b.Room.Wake(n, "Summer 1", b.Text);
                SetField(b.Room, "_handoverFailedAt", DateTime.MinValue);   // as if five minutes had passed
            }
            int paid = Handovers();
            string log = LogOf(b.Logs);
            story?.Dispose();
            b.Meanwhile = null;
            b.Poke(5, 1005);
            b.Room.Wake(5, "Summer 1", b.Text);
            Check(paid == 1 && log.Contains("Handover: put off, NOT ASKED for") && Handovers() == 2 && !b.Room.TalkNow.Started,
                  "refused files: a handover that could not be kept is not asked for until it can be (4 wakes past the size limit, " + paid + " paid for; then it is written)");
            // and between two that failed there are five minutes, as in a quiet moment
            b.Reply = p => p.Contains("WRITE YOUR HANDOVER NOW") ? "No." : null;
            int had = Handovers();
            for (int n = 6; n <= 9; n++) { b.Poke(n, 1000 + n); b.Room.Wake(n, "Summer 1", b.Text); }
            Check(Handovers() - had <= 2, "refused files: nor is a failed one asked for again at every wake (" + (Handovers() - had) + " calls in 4 wakes, a handover and its one repeat)");

            // a review whose own file is always refused, though the folder can be written (its pause not ended by the test of that file: HeldPause)
            int look = Room.PlaceLookMs;
            Room.PlaceLookMs = int.MaxValue;
            b = new RefusedRealm(root, "refused-review-paid");
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            int before = b.Prompts.Count;
            for (int k = 0; k < 6; k++)
            {
                var held = new List<FileStream>();
                b.Meanwhile = p => held.AddRange(HoldNames(b, "poke-1-council-"));
                b.Room.Review("a test");
                foreach (FileStream f in held) f.Dispose();
            }
            b.Meanwhile = null;
            paid = b.Prompts.Count - before;
            log = LogOf(b.Logs);
            SetField(b.Room, "_askAgainAt", DateTime.MinValue);   // the pause is over
            bool sat = b.Room.Review("a test"), more = b.Room.Review("a test");
            Check(paid == 3 && log.Contains("NOT ASKING: 3 answers in a row were paid for") && sat && more && LogOf(b.Logs).Contains("ASKING AGAIN"),
                  "refused files: after three answers lost in a row no call is made for a while, and the log says so (" + paid + " of 6 reviews paid for); one handed over ends it");
            Room.PlaceLookMs = look;

            // nothing at all can be written into the orders folder: no wake, poke or review is paid for, and the newest is answered once it can
            foreach (bool continuous in new[] { true, false })
            {
                b = new RefusedRealm(root, "refused-folder-" + (continuous ? "continuous" : "older"), continuous);
                b.C.Council = continuous;   // the older one's council sits on its own, beside the pokes counted here
                using var stop = new CancellationTokenSource();
                Task run = Task.Run(() => continuous ? b.Room.RunContinuous(stop.Token) : b.Room.Run(stop.Token));
                b.Poke(1, 1001);
                b.Answered(1, run);
                before = b.Prompts.Count;
                string orders = Path.Combine(b.Channel, "orders");
                Directory.Delete(orders, true);
                File.WriteAllText(orders, "a file where the folder should be");
                for (int n = 2; n <= 5; n++) { b.Poke(n, 1000 + n); Thread.Sleep(400); }
                Until(() => LogOf(b.Logs).Contains("NOT ASKING"), run);
                paid = b.Prompts.Count - before;
                int said = System.Text.RegularExpressions.Regex.Matches(LogOf(b.Logs), "NOT ASKING").Count;
                bool review = false;
                if (continuous) try { review = b.Room.Review("a test"); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { review = true; }
                int paidReview = b.Prompts.Count - before - paid;
                File.Delete(orders);
                bool answered = Until(() => JsonOf(b.Orders("poke-5.json")) != null, run);
                Check(paid == 0 && !review && paidReview == 0 && said == 1 && answered && !run.IsCompleted && LogOf(b.Logs).Contains("ASKING AGAIN"),
                      "refused files: while nothing can be written into the orders folder the " + (continuous ? "realm's war room" : "one that keeps no conversation") + " asks for nothing, says so once, and answers the newest wake when it can ("
                      + paid + " calls for 4 wakes, said " + said + " times, " + (answered ? "answered" : "not answered") + "; " + Ended(run) + ")");
                StopRoom(stop, run);
            }
        }

        /// <summary>What a wake passes on its way: the busy mark, tried for a tenth of a second only; and what is asked or saved again.</summary>
        private static void RefusedMarks(string root)
        {
            var b = new RefusedRealm(root, "refused-marks");
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            string mark = Path.Combine(Room.BusyDir, "orcs.json");
            int again;
            using (HoldOpen(mark)) again = RetriesIn(() => b.Room.BusyEnter("wake"));
            b.Room.BusyExit("wake");
            Check(LogOf(b.Logs).Contains("The busy mark could not be written") && again == Disk.Brief.Length && again == 2 && Disk.Brief.Sum() >= 60 && Disk.Brief.Sum() <= 200,
                  "refused files: the busy mark, which a wake waits behind, is tried for about a tenth of a second and then let be (" + again + " tries more over " + Disk.Brief.Sum() + " ms)");

            // the question about lords with no order, its answer lost: they are not taken for asked about
            var held = new List<FileStream>();
            b.Meanwhile = p => { if (held.Count == 0) held.AddRange(HoldNames(b, "poke-1-lords-")); };
            var lords = new List<Room.Unordered> { new Room.Unordered { Id = "lord_lek", Name = "Lek", Men = 300 } };
            var meta = new PokeMeta { Number = 1, Hours = 1001, Date = "Summer 1", Campaign = "cr", LoadId = "L1" };
            var asked = (System.Collections.IDictionary)FieldOf(b.Room, "_askedAt");
            b.Room.AskAboutLordsForTest(1, lords, meta);
            bool lost = asked.Contains("lord_lek");
            foreach (FileStream f in held) f.Dispose();
            b.Meanwhile = null;
            b.Room.AskAboutLordsForTest(1, lords, meta);
            Check(!lost && asked.Contains("lord_lek"), "refused files: lords asked about in vain are asked about again, not first a day later");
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
            Check(Until(() => (Room.ReadShared(b.MemoryFile("notes.md")) ?? "").Contains("Plan 3."), run), "refused files: and the memory is written once it can be, with no new poke");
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
            // and in the pause after answers lost in a row none is called, though it is due
            SetField(b.Room, "_askAgainAt", DateTime.UtcNow.AddHours(1));
            File.WriteAllText(Path.Combine(b.Channel, "clock.txt"), "1400\nSummer 18, 1087, 08:00");
            int calls = b.Prompts.Count;
            typeof(Room).GetMethod("CouncilIfDue", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(b.Room, new object[] { CancellationToken.None });
            string dueNow = b.Room.CouncilDue(1400);
            Until(() => b.Prompts.Count > calls, null, 700);
            Check(dueNow != null && b.Prompts.Count == calls, "refused files: a council due in the pause after answers lost in a row waits too (due: " + (dueNow ?? "no") + ", " + (b.Prompts.Count - calls) + " calls)");
        }
    }
}
