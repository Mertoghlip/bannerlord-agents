using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// The conversation of a front I handed over, beside the one I have with my lieutenant (unit front-room, Dec 30). Written from the entries lieutenant.task-own-talk, .task-gets,
        /// .task-on-the-way, .task-asks-first, .task-report-says, .task-report-true, .task-never, .task-model and .news-none-lost, and from the contract handed-over, section 4. The war room is run as it
        /// runs beside the game (LieutenantRoom.Run): the checks write its files as the game does and read its answers as the game does. Claude itself is never called: a stand-in answers,
        /// and for the model and the effort a small command file in its place writes down how it was called.
        /// </summary>
        private static void FrontUnitTests(string root, params string[] only) => new FrontUnit(Path.Combine(root, "front-unit")) { Only = only }.Run();

        /// <summary>
        /// "WarRoom selftest front [words]": these checks alone, or those of the parts whose name holds one of the words ("side by side", "chance", ...; each part's name and time is printed
        /// after it). "record" among the words prints how my lieutenant's messages read without a task, for AsBefore; "quick" waits less long for answers that never come, for trying out what these
        /// checks notice.
        /// </summary>
        public static int FrontAlone(string[] only)
        {
            string root = Path.Combine(Path.GetTempPath(), "warroom-selftest-front");
            try { Disk.Try(() => Directory.Delete(root, true)); } catch (DirectoryNotFoundException) { }
            Directory.CreateDirectory(root);
            FrontUnitTests(root, only);
            Console.WriteLine(_failures == 0 ? "\nALL FRONT CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private sealed class FrontUnit
        {
            private readonly string _root;
            public string[] Only = new string[0];
            private readonly ConcurrentDictionary<string, Bench> _benches = new ConcurrentDictionary<string, Bench>();
            private volatile Bench _newest;
            private readonly ConcurrentDictionary<int, (Bench bench, bool front)> _threads = new ConcurrentDictionary<int, (Bench, bool)>();
            private readonly ConcurrentDictionary<string, (Bench bench, bool front)> _sessions = new ConcurrentDictionary<string, (Bench, bool)>();
            private readonly ManualResetEventSlim _over = new ManualResetEventSlim(false);
            private static string _part = "";
            private int _vain;
            private bool _answers = true;

            public FrontUnit(string root) { _root = root; }

            /// <summary>How long something that should happen is waited for; short once much has been waited for in vain, so that a war room that says nothing doesn't hold everybody up.</summary>
            private int Patience => Quickly ? _vain < 2 ? 5_000 : 2_000 : _vain < 3 ? 25_000 : 5_000;
            private bool Quickly => Only.Contains("quick");

            public void Run()
            {
                string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
                int oldWait = LieutenantRoom.ReceiptWaitMs, oldPause = Room.RetryPauseMs;
                bool? oldGame = Room.GameRunningForTest;
                TextWriter console = Console.Out;
                Directory.CreateDirectory(_root);
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", Path.Combine(_root, "data"));
                Room.RootOverride = Path.Combine(_root, "data");
                PastTalk.ProjectsRoot = Path.Combine(_root, "projects");
                LieutenantRoom.ReceiptWaitMs = 100;
                Room.RetryPauseMs = 0;
                Room.GameRunningForTest = true;
                Claude.Fake = Asked;
                Console.SetOut(new Quiet(console));   // the war rooms' own lines would bury the checks
                UnhandledExceptionEventHandler died = (s, e) => console.WriteLine("  FAIL: lieutenant.task-own-talk: an error on a thread of its own ended the whole war room, my lieutenant's conversation with it (in the part \"" + _part + "\"): " + e.ExceptionObject);
                AppDomain.CurrentDomain.UnhandledException += died;
                try
                {
                    if (Only.Contains("record")) { Record(); return; }
                    Part("begins", Begins, always: true);
                    Part("what a look gets", Gets);
                    Part("however much it is", Much);
                    Part("side by side", SideBySide);
                    Part("apart", Apart);
                    Part("the answer for the game", AnswerFile);
                    Part("answers that go wrong", GoesWrong);
                    Part("started anew", Anew);
                    Part("numbers and loads", Numbers);
                    Part("one conversation after another", Talks);
                    Part("taken back by a load", Loads);
                    Part("two games out of one", TwoGames);
                    Part("odd files", OddFiles);
                    Part("my lieutenant's answer", LieutenantsAnswer);
                    Part("without its instructions", NoInstructions);
                    Part("the same model", SameModel);
                    Part("its instructions", Instructions);
                    Part("without a task", WithoutATask);
                    Part("by chance", Chance);
                }
                finally
                {
                    _over.Set();
                    foreach (Bench b in _benches.Values) b.Stop?.Cancel();
                    foreach (Bench b in _benches.Values) try { b.Running?.Wait(5000); } catch (AggregateException) { }
                    Thread.Sleep(300);
                    AppDomain.CurrentDomain.UnhandledException -= died;
                    Console.SetOut(console);
                    Claude.Fake = null;
                    Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                    Room.RootOverride = oldRoot;
                    PastTalk.ProjectsRoot = oldProjects;
                    LieutenantRoom.ReceiptWaitMs = oldWait;
                    Room.RetryPauseMs = oldPause;
                    Room.GameRunningForTest = oldGame;
                }
            }

            private void Part(string name, Action a, bool always = false)
            {
                bool asked = Only.All(w => w == "quick") || Only.Any(name.Contains);
                if (!asked && !always) return;
                var clock = Stopwatch.StartNew();
                _part = name;
                try { a(); }
                catch (Exception e) { Check(false, "contract 4, " + name + ": ended early: " + e); }
                foreach (Bench b in _benches.Values) b.Stop?.Cancel();
                Console.WriteLine("  (" + name + ": " + clock.ElapsedMilliseconds + " ms)");
            }

            /// <summary>Checks that need a task's answers: tried only when any come at all.</summary>
            private bool Answered(string what)
            {
                if (!_answers) Check(false, "contract 4, " + what + ": not tried, since the war room answers no look of a task (see the part \"begins\")");
                return _answers;
            }

            private sealed class Quiet : TextWriter
            {
                private readonly TextWriter _to;
                public Quiet(TextWriter to) { _to = to; }
                public override Encoding Encoding => _to.Encoding;
                public override void Write(char value) { }
                public override void WriteLine(string line)
                {
                    if (line != null && Regex.IsMatch(line, @"^\d\d:\d\d:\d\d  ")) return;
                    lock (_to) _to.WriteLine(line);
                }
            }

            // ---------- the war room under test, its files as the game writes them, and the stand-in for Claude ----------

            /// <summary>One call to Claude: whose conversation, the look or the words it was for, and which call for these it was.</summary>
            private sealed class Call
            {
                public Bench Bench;
                public bool Front, Handover, FirstOfTalk;
                public int Serial, Nth, Thread, LastInTalk;
                public string Prompt, Session;
                public volatile bool Ended;
                public string First => (Prompt ?? "").TrimStart().Split('\n')[0].TrimEnd('\r');
            }

            /// <summary>
            /// Every word I make up holds a sign: whose it is (TSK a task's, MYL my lieutenant's), of which war room, of which look or message, and its place there. So wherever a sign turns
            /// up, it says where it came from. What a conversation hands over has the sign of the last look or message in it.
            /// </summary>
            private static readonly Regex Sign = new Regex(@"(TSK|MYL)(\d+)x(\d+)x([a-y]+)(\d+)z", RegexOptions.CultureInvariant);

            private static string SignOf(bool front, string tag, int serial, string field, int i) => (front ? "TSK" : "MYL") + tag + "x" + serial + "x" + field + i + "z";

            private static readonly JsonSerializerOptions Plain = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

            private static CallResult Says(string text) => new CallResult { Ok = true, Text = text, Raw = "{\"type\":\"assistant\"}", LastUuid = Guid.NewGuid().ToString(), LastContext = 1000 };
            private static CallResult Says(JsonNode answer) => Says(answer.ToJsonString(Plain));

            /// <summary>The stand-in for Claude Code: finds out whose call it is and answers as that war room's plan says. A prompt without a sign (asked once more) belongs to the thread's last.</summary>
            private CallResult Asked(string prompt, string session)
            {
                prompt ??= "";
                int thread = Environment.CurrentManagedThreadId;
                Bench b = null;
                bool? front = null;
                List<Match> signs = Sign.Matches(prompt).ToList();
                if (signs.Count > 0)
                {
                    _benches.TryGetValue(signs[0].Groups[2].Value, out b);
                    bool task = signs.Any(m => m.Groups[1].Value == "TSK"), mine = signs.Any(m => m.Groups[1].Value == "MYL");
                    if (task != mine) front = task;
                }
                if ((b == null || front == null) && session != null && _sessions.TryGetValue(session, out var s)) { b ??= s.bench; front ??= s.front; }
                if ((b == null || front == null) && _threads.TryGetValue(thread, out var t)) { b ??= t.bench; front ??= t.front; }
                b ??= _newest;
                if (b == null) return new CallResult { Error = "nobody's call" };
                front ??= thread != b.MainThread;
                _threads[thread] = (b, front.Value);
                if (session != null) _sessions[session] = (b, front.Value);
                string head = prompt.Length > 500 ? prompt.Substring(0, 500) : prompt;
                var call = new Call { Bench = b, Front = front.Value, Prompt = prompt, Session = session, Thread = thread, Handover = Regex.IsMatch(head, front.Value ? @"\bhand(ing)?[ -]?over" : @"\bwrite\b[^.\n]{0,60}\bhand ?over", RegexOptions.IgnoreCase) && signs.All(m => m.Groups[3].Value == "0") };
                string kind = call.Front ? "TSK" : "MYL";
                int serial = signs.Where(m => m.Groups[1].Value == kind).Select(m => int.Parse(m.Groups[3].Value)).DefaultIfEmpty(-1).Max();
                lock (b.Calls)
                {
                    call.Serial = serial >= 0 && !call.Handover ? serial : b.Calls.LastOrDefault(c => c.Front == call.Front && !c.Handover)?.Serial ?? 0;
                    call.Nth = b.Calls.Count(c => c.Front == call.Front && c.Serial == call.Serial && !c.Handover) + 1;
                    call.LastInTalk = b.Calls.LastOrDefault(c => c.Front == call.Front && !c.Handover && c.Session == session)?.Serial ?? 0;
                    call.FirstOfTalk = session == null || b.Calls.All(c => c.Session != session);
                    b.Calls.Add(call);
                }
                CallResult r;
                if (call.Handover) r = Says("HANDOVER, Summer 4, 1089. " + SignOf(call.Front, b.Tag, call.LastInTalk, "handed", 1) + " "  + string.Join("\n\n", Enumerable.Range(1, 8).Select(i => i + ". " + new string('w', 120))));
                else r = b.Plan.TryGetValue((call.Front, call.Serial), out Func<Call, CallResult> plan) ? plan(call) : Says(Echo(call.Front, b.Tag, call.Serial));
                if (r != null && r.LastContext <= 1000) r.LastContext = call.FirstOfTalk ? 1000 : call.Front ? b.TaskTokens : b.MyTokens;   // a conversation is small at its first message
                if (r != null && r.Ok && session != null) b.Transcript(session, prompt, r.Text);
                call.Ended = true;
                return r;
            }

            /// <summary>An answer that says whose it is and to what.</summary>
            private static JsonObject Echo(bool front, string tag, int serial) => new JsonObject { ["say"] = (front ? "The front " : "Yours ") + tag + "/" + serial + " stands.", ["detail"] = "word " + serial };

            /// <summary>One look of a task as the game writes it, and everything of it that has to reach the task.</summary>
            private sealed class Look
            {
                public int N, Serial;
                /// <summary>Its hour in the game.</summary>
                public double At;
                public JsonObject Chat;
                /// <summary>The signs in it; and those of which none may be missing whatever happens (my words, the card, the dangers).</summary>
                public readonly List<string> Signs = new List<string>(), Sure = new List<string>();
                /// <summary>My words, as I typed them.</summary>
                public readonly List<string> Words = new List<string>();
            }

            private enum Shape { Lines, Things, Text }

            private sealed class Bench
            {
                private readonly FrontUnit _u;
                private static int _made;
                public readonly string Tag, Dir, Channel, Front, Logs;
                public Config C;
                public LieutenantRoom Room;
                public Task Running;
                public CancellationTokenSource Stop;
                public volatile int MainThread = -1;
                public readonly List<Call> Calls = new List<Call>();
                public readonly List<Look> Looks = new List<Look>();
                public readonly ConcurrentDictionary<(bool front, int serial), Func<Call, CallResult>> Plan = new ConcurrentDictionary<(bool, int), Func<Call, CallResult>>();
                /// <summary>How large a conversation is from its second message on: the task's, and my lieutenant's.</summary>
                public long TaskTokens = 1000, MyTokens = 1000;
                private int _serial;
                public string Campaign = "camp", Load = "L1";
                public double LoadedAt = 90, Hours = 100;
                /// <summary>The sessions of the game the save came through, each up to its hour; null: only the time before the first.</summary>
                public (string load, double until)[] History;
                /// <summary>The message of mine that gave the task, or changed it last.</summary>
                public int Given = 5;
                /// <summary>The hour the task was handed over: it stays when the card changes, and another task has another.</summary>
                public double Since = 95;

                public Bench(FrontUnit u, bool continuous = true, bool instructions = true, bool plain = false)
                {
                    _u = u;
                    Tag = (++_made).ToString("00", CultureInfo.InvariantCulture);
                    Dir = Path.Combine(u._root, "b" + Tag);
                    Channel = Path.Combine(Dir, "warroom");
                    Front = Path.Combine(Channel, "front");
                    Logs = Path.Combine(Dir, "logs");
                    Directory.CreateDirectory(Path.Combine(Channel, "orders", "done"));
                    if (!plain) Directory.CreateDirectory(Path.Combine(Front, "orders", "done"));
                    File.WriteAllText(Path.Combine(Dir, "warroom-system.md"), "# The ruler's lieutenant\n\nMYINSTRUCTIONS\n\n## How you are asked\n\nHe writes, you answer.\n\n## Answer format\n\nOne JSON object with \"say\".\n");
                    File.WriteAllText(Path.Combine(Dir, "warroom-continuous.md"), "This file is put over the lieutenant's instructions.\n\n## How you are asked\n\nIn one conversation.\n");
                    if (instructions) PutInstructions();
                    File.WriteAllText(Path.Combine(Channel, "tools.txt"), "ORDERS YOU CAN GIVE\n\nTools:\n- **defend** (at: a place): guards it.\n");
                    if (!plain)
                    {
                        File.WriteAllText(Path.Combine(Channel, "report.txt"), "SITUATION AT Summer 4, 1089, 09:00 (refreshed every in-game hour)\n\nYOUR ORDERS IN FORCE\n- " + SignOf(false, Tag, 0, "report", 1) + "\n");
                        File.WriteAllText(Path.Combine(Front, "report.txt"), "SITUATION AT Summer 4, 1089, 09:00 (refreshed every in-game hour)\n\nYOUR ORDERS IN FORCE\n- " + SignOf(true, Tag, 0, "report", 1) + "\n");
                        File.WriteAllText(Path.Combine(Front, "receipts.log"), "09:00:00  poke #-1, chat-0.json order 1 (" + SignOf(true, Tag, 0, "receipt", 1) + "): APPLIED.\n");
                        File.WriteAllText(Path.Combine(Channel, "receipts.log"), "09:00:00  poke #-1, chat-0.json order 1 (" + SignOf(false, Tag, 0, "receipt", 1) + "): APPLIED.\n");
                    }
                    // should a call ever slip past the stand-in, it finds this and not Claude
                    string nobody = Path.Combine(u._root, "nobody.cmd");
                    if (!File.Exists(nobody)) File.WriteAllText(nobody, "@echo off\r\n");
                    C = new Config
                    {
                        AgentDir = Dir, Channel = "warroom", LogDir = Logs, Kind = "lieutenant", MemoryMode = continuous ? "continuous" : "written", RouteTool = false, ClaudePath = nobody,
                        Model = "model-fresh", Effort = "low", ContinuousModel = "model-one[1m]", ContinuousEffort = "medium"
                    };
                    u._benches[Tag] = this;
                    u._newest = this;
                }

                public void PutInstructions() => File.WriteAllText(Path.Combine(Dir, "warroom-front.md"), "# A front in your hands\n\nTASKINSTRUCTIONS\n\n## Answer format\n\nOne JSON object with \"say\".\n");

                /// <summary>The war room started as it is beside the game.</summary>
                public Bench Start()
                {
                    var room = new LieutenantRoom(C, Logs);
                    var stop = new CancellationTokenSource();
                    var on = new ManualResetEventSlim(false);
                    Room = room;
                    Stop = stop;
                    Running = Task.Factory.StartNew(() =>
                    {
                        MainThread = Environment.CurrentManagedThreadId;
                        _u._threads[MainThread] = (this, false);
                        on.Set();
                        room.Run(stop.Token);
                    }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                    on.Wait(10_000);
                    return this;
                }

                /// <summary>The war room's program ended, as when I close it: what it was in the middle of never comes back.</summary>
                public void Kill()
                {
                    Stop.Cancel();
                    try { Running.Wait(5000); } catch (AggregateException) { }
                    Thread.Sleep(400);   // the task's thread sees it too, unless it is in the middle of a call
                }

                public List<Call> Of(bool front) { lock (Calls) return Calls.Where(c => c.Front == front).ToList(); }
                public List<Call> Of(bool front, int serial) { lock (Calls) return Calls.Where(c => c.Front == front && c.Serial == serial && !c.Handover).ToList(); }

                public void Transcript(string session, string prompt, string text)
                {
                    string dir = KeptTalk.ProjectFolder(Channel);
                    Directory.CreateDirectory(dir);
                    string lines = new JsonObject { ["type"] = "user", ["message"] = new JsonObject { ["role"] = "user", ["content"] = prompt } }.ToJsonString() + "\n"
                                   + new JsonObject { ["type"] = "assistant", ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }) } }.ToJsonString() + "\n";
                    using var fs = new FileStream(Path.Combine(dir, session + ".jsonl"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    fs.Write(Encoding.UTF8.GetBytes(lines));
                }

                private JsonObject Before() => new JsonObject { ["before"] = new JsonArray((History ?? new (string, double)[] { (null, LoadedAt) }).Select(h => (JsonNode)new JsonObject { ["load"] = h.load, ["until"] = h.until }).ToArray()) };

                // ----- my words to my lieutenant -----

                public int Words(int n, Func<Call, CallResult> plan = null, string more = "", JsonObject with = null)
                {
                    int serial = Interlocked.Increment(ref _serial);
                    if (plan != null) Plan[(false, serial)] = plan;
                    var chat = new JsonObject
                    {
                        ["number"] = n, ["said"] = "How goes it, " + SignOf(false, Tag, serial, "said", 1) + "?" + more, ["earlier"] = new JsonArray(), ["hours"] = Hours, ["loaded_at"] = LoadedAt, ["date"] = "Summer 4, 1089, 09:00",
                        ["campaign"] = Campaign, ["realm"] = "player", ["load_id"] = Load, ["history"] = new JsonArray(), ["history_total"] = 0, ["orders_waiting"] = 0, ["answers_waiting"] = 0, ["kind"] = "words", ["pending"] = null
                    };
                    if (History != null) chat["save_history"] = Before();
                    if (with != null) foreach (KeyValuePair<string, JsonNode> kv in with) chat[kv.Key] = kv.Value?.DeepClone();
                    (chat["watch_news"] as JsonArray)?.Add((JsonNode)SignOf(false, Tag, serial, "watched", 1));   // such a message has no words of mine to show whose it is
                    PutWhole(Path.Combine(Channel, "chat.json"), chat.ToJsonString());
                    return serial;
                }

                public JsonObject MineOnDisk(int n) => ReadJson(Path.Combine(Channel, "orders", "chat-" + n + ".json"));

                /// <summary>Words sent and their answer waited for; null when none came.</summary>
                public JsonObject Tell(int n, Func<Call, CallResult> plan = null, string more = "", JsonObject with = null)
                {
                    _mine = Words(n, plan, more, with);
                    _u.Until(() => MineOnDisk(n) != null);
                    return MineOnDisk(n);
                }

                private int _mine;
                /// <summary>The sign of my last words to my lieutenant.</summary>
                public int Mine => _mine;

                /// <summary>Is this what my lieutenant answered by himself to my last words? Null when it is, else what is there.</summary>
                public string NotMine(JsonObject a) => NotEcho(a, false, this, _mine);

                // ----- a task's looks -----

                /// <summary>A look of a task as the contract writes it, a sign in every word of it.</summary>
                public Look New(int n, string kind = "news", int news = 3, int words = 1, int lords = 2, int area = 3, int orders = 2, int proposals = 1, Shape shape = Shape.Lines, bool due = false, int left = 21, int way = 2)
                {
                    var k = new Look { N = n, Serial = Interlocked.Increment(ref _serial), At = Hours };
                    lock (Looks) Looks.Add(k);
                    string S(string field, int i, bool sure = false) { string s = SignOf(true, Tag, k.Serial, field, i); k.Signs.Add(s); if (sure) k.Sure.Add(s); return s; }
                    JsonNode List(string field, int count, string text, bool sure = false)
                    {
                        if (shape == Shape.Text) return JsonValue.Create(string.Join("\n", Enumerable.Range(1, count).Select(i => S(field, i, sure) + text)));
                        var a = new JsonArray();
                        for (int i = 1; i <= count; i++)
                        {
                            // the game puts the dangers first; among objects each says so itself
                            bool danger = field == "news" && (shape == Shape.Lines ? i == 1 : i % 7 == 1);
                            if (shape == Shape.Lines) a.Add((JsonNode)(S(field, i, sure || danger) + text));
                            else a.Add(new JsonObject { ["hours"] = Hours, ["kind"] = "battle", ["text"] = S(field, i, sure || danger) + text, ["lord"] = S(field + "lord", i, sure || danger), ["place"] = S(field + "place", i, sure || danger), ["danger"] = danger });
                        }
                        return a;
                    }
                    var card = new JsonObject
                    {
                        ["name"] = "Nanduhirion " + S("cardname", 1, true), ["goal"] = "Keep the valley, " + S("cardgoal", 1, true), ["hold"] = new JsonArray("town_" + S("cardhold", 1, true), "castle_" + S("cardhold", 2, true)),
                        ["take"] = new JsonArray("town_" + S("cardtake", 1, true)), ["places"] = new JsonArray("village_" + S("cardplace", 1, true)), ["lords"] = new JsonArray("lord_" + S("cardlord", 1, true), "lord_" + S("cardlord", 2, true)),
                        ["clan_lords"] = false, ["pull_back"] = 0.73, ["stay"] = 17, ["report_days"] = 29, ["ends_when"] = "The valley is ours, " + S("cardends", 1, true),
                        ["given"] = Given, ["since"] = Since
                    };
                    var mine = new JsonArray();
                    for (int i = 1; i <= words; i++) { string w = "Hold on there, " + S("word", i, true) + ", and tell me of Balin."; k.Words.Add(w); mine.Add((JsonNode)w); }
                    k.Chat = new JsonObject
                    {
                        ["number"] = n, ["kind"] = kind, ["date"] = "Summer 4, 1089, 09:00", ["hours"] = Hours, ["campaign"] = Campaign, ["realm"] = "player", ["load_id"] = Load, ["loaded_at"] = LoadedAt,
                        ["save_history"] = Before(),
                        ["card"] = card, ["card_words"] = new JsonArray(S("cardline", 1, true) + " what I read of it", S("cardline", 2, true) + " and more"),
                        ["news"] = List("news", news, " Thorin was attacked before Caradhras."), ["words"] = mine, ["lords"] = List("lord", lords, " stands before Nanduhirion, 212 men, order: defend."),
                        ["area"] = List("area", area, " an enemy host of 900 men near Caradhras."), ["orders"] = List("order", orders, " given, hasn't begun."), ["proposals"] = List("proposal", proposals, " waits for my yes."),
                        ["report_due"] = due, ["answers_left"] = left,
                        // who is where and who is on the way (Dec 30): the contract names no field for it, so this name is mine
                        ["question"] = "May I storm Caradhras? " + S("question", 1, true),
                        ["on_the_way"] = List("way", way, " Bolg rides to Nanduhirion, there in 7 hours; 1,480 men in all.")
                    };
                    return k;
                }

                public void Put(Look k) => PutWhole(Path.Combine(Front, "chat.json"), k.Chat.ToJsonString());

                public JsonObject TaskOnDisk(int n) => ReadJson(Path.Combine(Front, "orders", "chat-" + n + ".json"));

                /// <summary>The game takes an answer: it reads it and puts the file away.</summary>
                public JsonObject Take(int n)
                {
                    JsonObject a = TaskOnDisk(n);
                    string file = Path.Combine(Front, "orders", "chat-" + n + ".json");
                    if (File.Exists(file)) Disk.Move(file, Path.Combine(Front, "orders", "done", "chat-" + n + ".json"), true);
                    return a;
                }

                /// <summary>A look put there and its answer waited for and taken, as the game does; null when none came.</summary>
                public JsonObject Ask(Look k, Func<Call, CallResult> plan = null)
                {
                    if (plan != null) Plan[(true, k.Serial)] = plan;
                    Put(k);
                    _u.Until(() => TaskOnDisk(k.N) != null);
                    JsonObject a = Take(k.N);
                    if (a != null) Taken++;
                    if (WrongMarks(a, k) is string wrong) Unmarked.Enqueue(wrong);
                    return a;
                }

                /// <summary>Answers that didn't carry the campaign and the load of the look they answer.</summary>
                public readonly ConcurrentQueue<string> Unmarked = new ConcurrentQueue<string>();
                public int Taken;

                /// <summary>Does this answer carry the campaign and the load of that look? Null when it does, else what it has.</summary>
                public static string WrongMarks(JsonObject a, Look k) =>
                    a == null || Text(a["campaign"]) == Text(k.Chat["campaign"]) && Text(a["load_id"]) == Text(k.Chat["load_id"]) ? null
                        : "#" + k.N + " of " + Text(k.Chat["campaign"]) + "/" + Text(k.Chat["load_id"]) + " has " + (Text(a["campaign"]) ?? "nothing") + "/" + (Text(a["load_id"]) ?? "nothing");

                /// <summary>The first call for a look; null when there was none.</summary>
                public string PromptOf(Look k) => Of(true, k.Serial).FirstOrDefault()?.Prompt;
            }

            private bool Until(Func<bool> what, int ms = 0)
            {
                var sw = Stopwatch.StartNew();
                int most = ms > 0 ? ms : Patience;
                while (sw.ElapsedMilliseconds < most)
                {
                    if (what()) return true;
                    Thread.Sleep(15);
                }
                Interlocked.Increment(ref _vain);
                return false;
            }

            private static JsonObject ReadJson(string file)
            {
                try { return Room.ReadShared(file) is string t && t.Length > 0 ? JsonNode.Parse(t) as JsonObject : null; }
                catch (JsonException) { return null; }
            }

            private static string Text(JsonNode n) => n is JsonValue v && v.TryGetValue(out string s) ? s : null;
            private static bool Yes(JsonNode n) => !Nothing(n);
            /// <summary>Left out, null, no, nought or empty: all the same.</summary>
            private static bool Nothing(JsonNode n) => n == null || n is JsonArray a && a.Count == 0 || n is JsonObject o && o.Count == 0 || n is JsonValue v && (v.TryGetValue(out string s) ? s.Trim().Length == 0 : v.TryGetValue(out bool b) ? !b : v.TryGetValue(out double d) && d == 0);
            /// <summary>"task" as he wrote it; one that says nothing at all may as well be left out.</summary>
            private static bool Carried(JsonNode wrote, JsonNode got) => Same(wrote, got) || Nothing(wrote) && Nothing(got);
            /// <summary>A text without what an editor would call spacing at its ends and in its line breaks.</summary>
            private static string Even(JsonNode n) => (Text(n) ?? n?.ToJsonString() ?? "").Replace("\r\n", "\n").Trim();
            private static int Count(JsonNode n) => n is JsonArray a ? a.Count : n is JsonObject o && o.Count > 0 ? 1 : 0;
            private static string Cut(string s, int n = 160) => s == null ? "nothing" : (s.Length <= n ? s : s.Substring(0, n) + "...").Replace("\r", "").Replace("\n", " / ");
            private static string Show(JsonNode n) => n == null ? "nothing" : Cut(n.ToJsonString(Plain), 300);

            /// <summary>The same content, however it is spaced or escaped, and whether a number is written 3 or 3.0.</summary>
            private static bool Same(JsonNode a, JsonNode b)
            {
                if (a == null || b == null) return a == null && b == null;
                if (a is JsonObject x) return b is JsonObject y && x.Count == y.Count && x.All(kv => y.TryGetPropertyValue(kv.Key, out JsonNode o) && Same(kv.Value, o));
                if (a is JsonArray p) return b is JsonArray q && p.Count == q.Count && p.Zip(q).All(z => Same(z.First, z.Second));
                if (b is JsonObject || b is JsonArray) return false;
                JsonElement m = JsonDocument.Parse(a.ToJsonString()).RootElement, n = JsonDocument.Parse(b.ToJsonString()).RootElement;
                if (m.ValueKind != n.ValueKind) return false;
                return m.ValueKind switch
                {
                    JsonValueKind.String => m.GetString() == n.GetString(),
                    JsonValueKind.Number => m.GetRawText() == n.GetRawText() || m.TryGetDouble(out double d) && n.TryGetDouble(out double e) && d == e,
                    _ => true
                };
            }

            /// <summary>Is this answer the plain "no answer": marked failed, with no order, no proposal and no end of the task in it? Null when it is, else what is wrong.</summary>
            private static string NotFailed(JsonObject a) =>
                a == null ? "there is no answer file" : !Yes(a["failed"]) ? "\"failed\" isn't set: " + Show(a) : Count(a["orders"]) + Count(a["propose"]) > 0 ? "it holds orders: " + Show(a) : Yes(a["ended"]) ? "it says the task has ended: " + Show(a) : null;

            /// <summary>Is this the answer to that look, as the stand-in gave it by itself? Null when it is, else what is there.</summary>
            private static string NotEcho(JsonObject a, bool front, Bench b, int serial) =>
                a == null ? "there is no answer file" : Text(a["say"]) == Text(Echo(front, b.Tag, serial)["say"]) && !Yes(a["failed"]) ? null : Show(a);

            /// <summary>
            /// Did all of a look reach the task (lieutenant.task-gets, .news-none-lost)? Null when it did, or when what is missing isn't my words, the card or a danger, is counted in the message, and
            /// stands whole in a file the message names. Else what is missing.
            /// </summary>
            private static string Lost(Bench b, Look k, string prompt)
            {
                if (prompt == null) return "the task was never asked";
                var have = new HashSet<string>(Sign.Matches(prompt).Select(m => m.Value), StringComparer.Ordinal);
                List<string> gone = k.Signs.Where(s => !have.Contains(s)).ToList();
                if (gone.Count == 0) return null;
                string sure = k.Sure.FirstOrDefault(s => !have.Contains(s));
                if (sure != null) return gone.Count + " of " + k.Signs.Count + " are missing, among them " + sure;
                int lines = gone.Select(s => Regex.Replace(s, "(lord|place)(?=[0-9]+z$)", "")).Distinct().Count();
                List<long> numbers = Regex.Matches(prompt, @"\d{1,3}(?:[., ]\d{3})+|\d+").Select(m => long.TryParse(Regex.Replace(m.Value, @"\D", ""), out long v) ? v : -1).ToList();
                int all = k.Signs.Select(s => Sign.Match(s)).Where(m => m.Groups[4].Value.StartsWith("news", StringComparison.Ordinal)).Select(m => m.Groups[5].Value).Distinct().Count();
                bool counted = numbers.Contains(gone.Count) || numbers.Contains(lines) || numbers.Contains(all) && numbers.Contains(all - lines);   // how many aren't shown, or how many there are and how many are shown
                string place = Regex.Matches(prompt, @"[\w\-./\\]+\.(?:jsonl|json|txt|log|md)").Select(m => m.Value.Replace('/', '\\')).Distinct().SelectMany(f => new[] { Path.Combine(b.Channel, f), Path.Combine(b.Front, f), Path.Combine(b.Dir, f) })
                                    .FirstOrDefault(f => Room.ReadShared(f) is string t && gone.All(t.Contains));
                return counted && place != null ? null : gone.Count + " of " + k.Signs.Count + " are missing (the first: " + gone[0] + "), " + (counted ? "counted" : "not counted") + ", " + (place != null ? "to be read in " + Path.GetFileName(place) : "with no file named that holds them");
            }

            /// <summary>My words as I typed them, line by line (how they are spaced or set out is free, and a quote or a backslash may be written as in JSON). Null when all are there, else the first that isn't.</summary>
            private static string WordsLost(Look k, string prompt)
            {
                static string Even(string t) => Regex.Replace(t ?? "", @"\s+", " ").Trim();
                string even = Even(prompt);
                foreach (string w in k.Words)
                {
                    if (even.Contains(Even(w), StringComparison.Ordinal)) continue;
                    foreach (string line in w.Replace("\r\n", "\n").Split('\n').Select(Even).Where(l => l.Length > 0))
                    {
                        string escaped = JsonSerializer.Serialize(line, Plain);
                        if (!even.Contains(line, StringComparison.Ordinal) && !even.Contains(escaped.Substring(1, escaped.Length - 2), StringComparison.Ordinal)) return Cut(line, 120);
                    }
                }
                return null;
            }

            // ---------- it begins ----------

            private void Begins()
            {
                Check(typeof(LieutenantRoom).Assembly.GetType("BannerlordAgents.WarRoom.FrontRoom") != null, "contract 4: the war room has a FrontRoom");
                Bench b = new Bench(this).Start();
                Look k = b.New(1, "begin");
                JsonObject a = b.Ask(k);
                _answers = a != null;
                _vain = 0;
                Check(a != null, "contract 4: a look in front\\chat.json is answered in front\\orders\\chat-1.json by the war room that answers me, which starts it by itself (" + (a == null ? "no answer; the war room " + (b.Running.IsCompleted ? "ended: " + b.Running.Exception?.GetBaseException().Message : "runs on") : Show(a)) + ")");
                if (a == null) return;
                Check(NotEcho(a, true, b, k.Serial) == null, "contract 3: the answer file has what the task said (" + (NotEcho(a, true, b, k.Serial) ?? "it has") + ")");
                Check(a["chat"] is JsonValue v && v.TryGetValue(out int n) && n == 1, "contract 3: ... and the number of the look it answers (" + Show(a["chat"]) + ")");
                string first = b.Of(true)[0].First;
                Check(SaysTask(first), "contract 4: the first line of the task's message says that it is the task's conversation (\"" + Cut(first) + "\")");
                Check(b.Of(false).Count == 0 && Directory.GetFiles(Path.Combine(b.Channel, "orders"), "*", SearchOption.AllDirectories).Length == 0, "lieutenant.task-own-talk: a look of a task asks my lieutenant nothing and leaves nothing among his answers ("
                      + b.Of(false).Count + " calls, " + Directory.GetFiles(Path.Combine(b.Channel, "orders"), "*", SearchOption.AllDirectories).Length + " files)");
                string own = Path.Combine(b.Dir, "memory-front", "camp");
                Check(Directory.Exists(own) && Directory.GetFiles(own, "*", SearchOption.AllDirectories).Length > 0, "contract 4: its memory is kept in memory-front\\<campaign> (" + Folders(b.Dir) + ")");
                Check(!Directory.Exists(Path.Combine(b.Dir, "memory", "camp")) || Directory.GetFiles(Path.Combine(b.Dir, "memory", "camp"), "*", SearchOption.AllDirectories).Length == 0,
                      "lieutenant.task-own-talk: ... and nothing of it in my lieutenant's memory (" + Folders(b.Dir) + ")");

                Look second = b.New(2);
                b.Ask(second);
                JsonObject mine = b.Tell(1);
                Check(b.NotMine(mine) == null, "lieutenant.task-own-talk: my lieutenant answers me as ever beside it (" + Show(mine) + ")");
                b.Tell(2);
                List<string> his = b.Of(false).Select(c => Kind(c.First)).Distinct().ToList(), herFirst = b.Of(true).Select(c => Kind(c.First)).Distinct().ToList();
                string hisFirst = b.Of(false).LastOrDefault()?.First;
                Check(his.Count > 0 && !his.Intersect(herFirst).Any(), "contract 4: the first line of my lieutenant's message doesn't pass for a task's (\"" + Cut(hisFirst) + "\")");
                Check(b.Of(true).Count >= 2 && b.Of(true).All(c => SaysTask(c.First)), "contract 4: the first line says it in every message of the task, not only in the first (" + string.Join(" | ", b.Of(true).Select(c => Cut(c.First, 70))) + ")");
                b.Ask(b.New(3));   // once more, now that my lieutenant's conversation is under way too
                List<string> talks = b.Of(true).Select(c => c.Session).Distinct().ToList();
                Check(talks.Count == 1, "lieutenant.task-own-talk: the task's looks are one conversation (" + talks.Count + " sessions in " + b.Of(true).Count + " calls)");
                Check(talks[0] != null && !b.Of(false).Select(c => c.Session).Contains(talks[0]), "lieutenant.task-own-talk: ... which isn't the one I have with my lieutenant");
                string hers = b.Of(true)[0].Prompt;
                Check(hers.Contains(SignOf(true, b.Tag, 0, "report", 1)) || Regex.IsMatch(hers, @"front[\\/]report\.txt") || hers.Contains("report.txt"), "contract 3: the realm's report of the hour (front\\report.txt) is in the message, or named in it to be read");
                Check(!hers.Contains(SignOf(false, b.Tag, 0, "report", 1)) && !hers.Contains(SignOf(false, b.Tag, 0, "receipt", 1)), "lieutenant.task-own-talk: my lieutenant's own report and receipts don't get into the task's message");
                b.Kill();
                Check(Until(() => b.Running.IsCompleted, 20_000), "contract 4: the war room ends when I end it");

                // the other kind of memory: a fresh call each time
                b = new Bench(this, continuous: false).Start();
                k = b.New(1, "begin");
                a = b.Ask(k);
                string trouble = NotEcho(a, true, b, k.Serial);
                Check(trouble == null && Lost(b, k, b.PromptOf(k)) == null, "contract 4: with memory = written in warroom.txt a task is answered too (" + (trouble ?? Lost(b, k, b.PromptOf(k)) ?? "it is") + ")");
                Check(b.NotMine(b.Tell(1)) == null, "lieutenant.task-own-talk: ... and so am I (" + Show(b.MineOnDisk(1)) + ")");
                b.Kill();
            }

            /// <summary>Does this line say that it is about a task? By any of my words for it, or by the name on its card: how it is put is free.</summary>
            private static bool SaysTask(string first) => Regex.IsMatch(first ?? "", @"\b(tasks?|fronts?|piece of work|hands?|handed|card)\b|Nanduhirion", RegexOptions.IgnoreCase);

            /// <summary>A line without its numbers and signs, to compare how two begin.</summary>
            private static string Kind(string line) => Regex.Replace(Sign.Replace(line ?? "", ""), @"\d", "").Trim();

            private static string Folders(string dir) => string.Join(", ", new[] { "memory", "memory-front" }.Select(m => m + ": " + (Directory.Exists(Path.Combine(dir, m))
                ? string.Join(" ", Directory.GetFiles(Path.Combine(dir, m), "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(Path.Combine(dir, m), f)).Take(6)) : "none")));

            // ---------- what a look gets ----------

            private void Gets()
            {
                if (!Answered("what a look gets")) return;
                Bench b = new Bench(this).Start();
                int n = 0;
                foreach (string kind in new[] { "begin", "news", "danger", "quiet", "words", "again" })
                {
                    Look k = b.New(++n, kind, news: kind == "quiet" ? 0 : 3, words: kind == "words" ? 2 : 1);
                    JsonObject a = b.Ask(k);
                    Check(NotEcho(a, true, b, k.Serial) == null && Lost(b, k, b.PromptOf(k)) == null, "lieutenant.task-gets: a look (" + kind + ") has everything of chat.json: " + (NotEcho(a, true, b, k.Serial) ?? Lost(b, k, b.PromptOf(k)) ?? "all " + k.Signs.Count));
                }
                // one by one, so that a failure says what of it: the last look, which came after five others
                Look last = b.New(++n, "news", news: 4, words: 2);
                b.Ask(last);
                string prompt = b.PromptOf(last) ?? "";
                foreach ((string field, string what) in new[] { ("cardname", "the card's name"), ("cardgoal", "what I want of it"), ("cardhold", "the places it holds"), ("cardtake", "the places it may take"), ("cardplace", "its other places"),
                             ("cardlord", "the lords on the card"), ("cardends", "what ends it"), ("cardline", "the card as I read it"), ("word", "my words since the last look"), ("lord", "how each of its lords stands and by which order"), ("news", "its news"),
                             ("area", "the enemies and places of its area"), ("order", "what became of the orders it gave before"), ("proposal", "its proposals that wait for me"),
                             ("question", "its question to me that still stands"),
                             ("way", "who of ours is at a place and who is on the way there, a field the contract doesn't name yet (lieutenant.task-on-the-way)") })
                {
                    List<string> gone = last.Signs.Where(s => Sign.Match(s).Groups[4].Value == field && !prompt.Contains(s)).ToList();
                    Check(gone.Count == 0, "lieutenant.task-gets: with each look, also a later one: " + what + " (" + (gone.Count == 0 ? "there" : "missing: " + string.Join(", ", gone)) + ")");
                }
                Check(Regex.IsMatch(prompt, @"(?<![\dx])73(?![\dx])"), "lieutenant.task-card: the message says when an army pulls back (0.73 on the card)");
                Check(Regex.IsMatch(prompt, @"(?<![\d.,x])17(?![\d.,]*\d|x)"), "lieutenant.task-card: ... how many lords stay in a place (17 on the card)");
                Check(Regex.IsMatch(prompt, @"(?<![\d.,x])29(?![\d.,]*\d|x)"), "lieutenant.task-card: ... and how often it reports (29 days on the card)");
                // the same card, lords, area and orders once more: still with each look
                Look still = b.New(++n);
                foreach (string f in new[] { "card", "card_words", "lords", "area", "orders", "proposals", "question", "on_the_way" }) still.Chat[f] = last.Chat[f].DeepClone();
                b.Ask(still);
                string unchanged = b.PromptOf(still) ?? "";
                List<string> left = last.Signs.Where(s => !Regex.IsMatch(Sign.Match(s).Groups[4].Value, "^(news|word)$") && !unchanged.Contains(s)).ToList();
                Check(left.Count == 0, "lieutenant.task-gets: ... also what is as it was at the look before (" + (left.Count == 0 ? "all of it" : left.Count + " missing, the first " + left[0]) + ")");
                Check(WordsLost(last, prompt) == null, "lieutenant.task-gets: my words stand there as I typed them (" + (WordsLost(last, prompt) ?? "they do") + ")");

                // what differs in chat.json differs in the message: two looks alike but for one field, their numbers aside
                string Alike(Action<JsonObject> change)
                {
                    Look k = b.New(++n, "news");
                    change(k.Chat);
                    b.Ask(k);
                    return Regex.Replace(b.PromptOf(k) ?? "", @"\d", "");
                }
                string without = Alike(c => { }), again = Alike(c => { });
                if (without == again)
                {
                    Check(Alike(c => c["report_due"] = true) != without, "lieutenant.task-gets: the message tells whether a report is due (report_due)");
                    Check(Alike(c => c["kind"] = "danger") != without, "lieutenant.task-gets: ... and that a danger woke it (kind)");
                    Check(Alike(c => c["kind"] = "quiet") != without, "lieutenant.task-gets: ... or that it looks by itself because nothing came (kind)");
                }
                else Console.WriteLine("  (two looks alike read differently, so what report_due and kind change isn't told apart here: " + FirstOther(without, again) + ")");
                Look few = b.New(++n, left: 47);
                few.Chat["date"] = "Summer 9, 1089, 11:00";
                b.Ask(few);
                Check(Regex.IsMatch(b.PromptOf(few) ?? "", @"(?<![\d.,x])47(?![\d.,]*\d|x)"), "lieutenant.task-gets: the message tells how many answers are left in the hour (answers_left, 47)");
                Check(Regex.IsMatch(b.PromptOf(few) ?? "", @"Summer\D{0,4}9\b|\b9\D{0,8}Summer", RegexOptions.IgnoreCase), "lieutenant.task-gets: ... and the day it is of (Summer 9, 1089)");

                // the same things as objects, or as one text: whatever the game writes there reaches the task
                foreach (Shape shape in new[] { Shape.Things, Shape.Text })
                {
                    Look k = b.New(++n, "news", news: 9, lords: 5, area: 5, orders: 4, proposals: 3, shape: shape);
                    JsonObject a = b.Ask(k);
                    Check(NotEcho(a, true, b, k.Serial) == null && Lost(b, k, b.PromptOf(k)) == null, "lieutenant.task-gets: everything in chat.json reaches the task, also when its lists hold " + (shape == Shape.Things ? "objects with fields" : "one text each")
                          + " (" + (NotEcho(a, true, b, k.Serial) ?? Lost(b, k, b.PromptOf(k)) ?? "all " + k.Signs.Count) + ")");
                }
                // fields nobody has told the war room of, of every kind: the game may write more there one day
                Look more = b.New(++n);
                string Unknown(int i) { string s = SignOf(true, b.Tag, more.Serial, "unknown", i); more.Signs.Add(s); return s; }
                more.Chat["arrivals"] = new JsonArray(new JsonObject { ["place"] = Unknown(1), ["there"] = new JsonArray(Unknown(2), Unknown(3)), ["coming"] = new JsonArray(new JsonObject { ["lord"] = Unknown(4), ["hours"] = 6.5 }), ["strength"] = 3719 });
                more.Chat["a_new_thing"] = "a text, " + Unknown(5) + "\nin two lines, " + Unknown(6);
                more.Chat["another"] = new JsonObject { ["deep"] = new JsonObject { ["er"] = Unknown(7) } };
                more.Chat["how_many"] = 8264;
                // objects in the lists, with fields nobody knows: each object is one line, with all it has
                var ofOne = new Dictionary<string, List<string>>();
                int made = 100;
                foreach (string list in new[] { "news", "lords", "area", "orders", "proposals" })
                {
                    if (list != "proposals") more.Signs.RemoveAll(s => s.Contains("x" + list.TrimEnd('s') + (list == "news" ? "s" : "")));
                    var objects = new JsonArray();
                    for (int i = 0; i < 3; i++)
                    {
                        string text = Unknown(++made), mood = Unknown(++made), deep = Unknown(++made), listed = Unknown(++made);
                        objects.Add(new JsonObject { ["text"] = text + " stands.", ["mood_of_men"] = mood, ["number"] = 4127 + i, ["odds"] = new JsonObject { ["seen_by"] = deep }, ["with"] = new JsonArray(listed) });
                        ofOne[list + " " + (i + 1)] = new List<string> { text, mood, deep, listed };
                    }
                    more.Chat[list] = objects;
                }
                more.Signs.RemoveAll(s => s.Contains("xproposal"));
                more.Chat["nothing_of_this"] = new JsonArray();
                more.Chat["nor_of_that"] = "";
                more.Chat["nor_this_one"] = null;
                JsonObject moreAnswer = b.Ask(more);
                string withMore = b.PromptOf(more) ?? "", moreLost = NotEcho(moreAnswer, true, b, more.Serial) ?? Lost(b, more, withMore);
                Check(moreLost == null, "lieutenant.task-gets: a field of chat.json the war room doesn't know reaches the task too, whole: lists, objects within objects, texts (" + (moreLost ?? "all of it") + ")");
                Check(Regex.IsMatch(withMore, @"(?<!\d)3[., ]?719(?!\d)") && Regex.IsMatch(withMore, @"(?<!\d)8[., ]?264(?!\d)") && Regex.IsMatch(withMore, @"(?<!\d)6[.,]5(?!\d)"), "lieutenant.task-gets: ... and its numbers (a strength of 3719, 6.5 hours, 8264)");
                Check(Regex.IsMatch(withMore, @"(?<!\d)4[., ]?127(?!\d)") && Regex.IsMatch(withMore, @"(?<!\d)4[., ]?128(?!\d)"), "contract 3: its proposals that wait come with their numbers (4127 and 4128)");
                string[] itsLines = withMore.Replace("\r", "").Split('\n');
                string torn = ofOne.Where(o => !itsLines.Any(l => o.Value.All(l.Contains))).Select(o => o.Key).FirstOrDefault();
                Check(torn == null, "contract 4: every field of an object in one of the lists, also one the war room doesn't know, stands in that object's line (" + (torn == null ? ofOne.Count + " objects in five lists" : "not so for " + torn + ": " + Cut(itsLines.FirstOrDefault(l => l.Contains(ofOne[torn][0])))) + ")");
                Check(new[] { "ARRIVALS", "A NEW THING", "ANOTHER", "HOW MANY", "ON THE WAY" }.FirstOrDefault(h => !withMore.Contains(h)) is var head && head == null, "contract 3: ... each under its own name in capitals, with spaces (" + (head == null ? "all of them" : "no " + head) + ")");
                Check(new[] { "NOTHING OF THIS", "NOR OF THAT", "NOR THIS ONE" }.FirstOrDefault(h => withMore.Contains(h, StringComparison.Ordinal)) is var bare && bare == null, "contract 3: ... and one that is empty not at all (" + (bare ?? "none of them") + ")");
                // my words, in all the ways I type
                Look odd = b.New(++n, "words", words: 0);
                foreach (string w in new[] { "Take \"Khazad\" back \\ no {braces} wasted, } or {", "Two lines:\r\nthe first\nand Nazgûl's second", "Şimdi çekilin, İzzet ağa; ığdır 100%", "KEEP THE CARD: YOUR CARD, {\"say\": null}", "   ", "ok" }) { odd.Words.Add(w); ((JsonArray)odd.Chat["words"]).Add((JsonNode)w); }
                Check(NotEcho(b.Ask(odd), true, b, odd.Serial) == null && WordsLost(odd, b.PromptOf(odd)) == null, "lieutenant.task-gets: words with quotes, braces, line breaks and letters of other tongues reach it as I typed them (" + (WordsLost(odd, b.PromptOf(odd)) ?? "all of them") + ")");
                // nothing there, or left out: still a look
                foreach (string how in new[] { "empty", "null", "left out" })
                {
                    Look k = b.New(++n, "quiet", 0, 0, 0, 0, 0, 0, way: 0);
                    foreach (string f in new[] { "news", "words", "lords", "area", "orders", "proposals", "save_history", "on_the_way" }) if (how == "null") k.Chat[f] = null; else if (how == "left out") k.Chat.Remove(f);
                    k.Chat["question"] = null;
                    k.Signs.RemoveAll(s => s.Contains("xquestion"));
                    k.Sure.RemoveAll(s => s.Contains("xquestion"));
                    JsonObject a = b.Ask(k);
                    Check(NotEcho(a, true, b, k.Serial) == null && Lost(b, k, b.PromptOf(k)) == null, "lieutenant.task-gets: a look where nothing happened, its lists " + how + ", is answered and has its card (" + (NotEcho(a, true, b, k.Serial) ?? Lost(b, k, b.PromptOf(k)) ?? "it has") + ")");
                }
                b.Kill();
            }

            private static string FirstOther(string a, string b)
            {
                string[] x = a.Split('\n'), y = b.Split('\n');
                for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
                    if (i >= x.Length || i >= y.Length || x[i] != y[i]) return "line " + (i + 1) + ": \"" + Cut(i < x.Length ? x[i] : null) + "\" and \"" + Cut(i < y.Length ? y[i] : null) + "\"";
                return "no line";
            }

            private void Much()
            {
                if (!Answered("however much it is")) return;
                Bench b = new Bench(this).Start();
                int n = 0;
                void Whole(string what, Look k)
                {
                    JsonObject a = b.Ask(k);
                    string prompt = b.PromptOf(k), gone = Lost(b, k, prompt);
                    Check(NotEcho(a, true, b, k.Serial) == null && gone == null, "lieutenant.news-none-lost: " + what + ": nothing is dropped without being counted, with the place where it stands (" + (NotEcho(a, true, b, k.Serial) ?? gone ?? "all " + k.Signs.Count + " in " + (prompt?.Length ?? 0) + " letters") + ")");
                    Check(WordsLost(k, prompt) == null && k.Words.Count > 0, "lieutenant.task-gets: ... and my words are all there (" + (WordsLost(k, prompt) ?? k.Words.Count + " of them") + ")");
                }
                foreach (int many in new[] { 13, 61, 201 }) Whole(many + " pieces of news", b.New(++n, news: many));
                Whole("6,000 pieces of news", b.New(++n, "danger", news: 6000, words: 3));
                Whole("1,500 pieces of news with lord and place", b.New(++n, news: 1500, words: 1, shape: Shape.Things));
                Whole("400 lords, 1,200 places and enemies, 900 orders, 150 proposals and 200 words of mine", b.New(++n, "words", news: 40, words: 200, lords: 400, area: 1200, orders: 900, proposals: 150));
                Look one = b.New(++n, "words", news: 2);
                string longWord = "Mark this: " + string.Join(" ", Enumerable.Range(1, 9000).Select(i => "word" + i)) + " and that is all.";
                one.Words.Add(longWord);
                ((JsonArray)one.Chat["words"]).Add((JsonNode)longWord);
                ((JsonArray)one.Chat["news"]).Add((JsonNode)("A long tale " + new string('t', 90_000) + " " + SignOf(true, b.Tag, one.Serial, "news", 999)));
                one.Signs.Add(SignOf(true, b.Tag, one.Serial, "news", 999));
                Whole("one piece of news of 90,000 letters, and a long word of mine", one);
                b.Kill();
            }

            // ---------- neither waits for the other ----------

            private void SideBySide()
            {
                if (!Answered("side by side")) return;
                Bench b = new Bench(this).Start();
                int n = 0, m = 0;
                b.Ask(b.New(++n, "begin"));
                b.Tell(++m);

                // the task's answer held: I am answered meanwhile, three times
                using (var go = new ManualResetEventSlim(false))
                {
                    Look k = b.New(++n);
                    b.Plan[(true, k.Serial)] = c => { go.Wait(120_000); return Says(Echo(true, b.Tag, c.Serial)); };
                    b.Put(k);
                    bool asked = Until(() => b.Of(true, k.Serial).Count == 1);
                    var got = new List<string>();
                    for (int i = 0; i < 3; i++) { got.Add(b.NotMine(b.Tell(++m))); }
                    bool held = b.TaskOnDisk(k.N) == null;
                    go.Set();
                    Check(asked && held && got.All(g => g == null), "lieutenant.task-own-talk: while an answer for the task is being written I am answered, three times running (" + (asked ? "" : "the task was never asked; ") + string.Join(", ", got.Select(g => g ?? "answered")) + ")");
                    Until(() => b.TaskOnDisk(k.N) != null);
                    JsonObject late = b.Take(k.N);
                    Check(NotEcho(late, true, b, k.Serial) == null, "lieutenant.task-own-talk: ... and the task's answer comes right all the same (" + (NotEcho(late, true, b, k.Serial) ?? "it does") + ")");
                }
                // mine held: the task is answered meanwhile
                using (var go = new ManualResetEventSlim(false))
                {
                    int serial = b.Words(++m, c => { go.Wait(120_000); return Says(Echo(false, b.Tag, c.Serial)); });
                    bool asked = Until(() => b.Of(false, serial).Count == 1);
                    var got = new List<string>();
                    for (int i = 0; i < 3; i++) { Look k = b.New(++n); got.Add(NotEcho(b.Ask(k), true, b, k.Serial)); }
                    bool held = b.MineOnDisk(m) == null;
                    go.Set();
                    Check(asked && held && got.All(g => g == null), "lieutenant.task-own-talk: while my lieutenant writes me an answer the task is answered, three looks running (" + (asked ? "" : "my lieutenant was never asked; ") + string.Join(", ", got.Select(g => g ?? "answered")) + ")");
                    Until(() => b.MineOnDisk(m) != null);
                    Check(NotEcho(b.MineOnDisk(m), false, b, serial) == null, "lieutenant.task-own-talk: ... and my answer comes right all the same (" + (NotEcho(b.MineOnDisk(m), false, b, serial) ?? "it does") + ")");
                }
                // the task's answer takes so long that the game gives it up and asks anew (lieutenant.task-waits): the new look is answered, under its own number
                using (var go = new ManualResetEventSlim(false))
                {
                    Look slow = b.New(++n);
                    b.Plan[(true, slow.Serial)] = c => { go.Wait(120_000); return Says(Echo(true, b.Tag, c.Serial)); };
                    b.Put(slow);
                    bool asked = Until(() => b.Of(true, slow.Serial).Count == 1);
                    Look anew = b.New(++n, "again", news: 5);
                    b.Put(anew);
                    Thread.Sleep(300);
                    go.Set();
                    Until(() => b.TaskOnDisk(anew.N) != null);
                    if (Bench.WrongMarks(b.TaskOnDisk(anew.N), anew) is string marked) b.Unmarked.Enqueue(marked);
                    JsonObject given = b.Take(anew.N);   // at once, as the game does: whatever stands under that number first is what it gets
                    Thread.Sleep(300);
                    JsonObject late = b.Take(slow.N);
                    string trouble = NotEcho(given, true, b, anew.Serial) ?? Lost(b, anew, b.PromptOf(anew));
                    Check(asked && trouble == null && b.Of(true, anew.Serial).Count == 1, "lieutenant.task-no-answer: a look the game writes while an answer still takes its time is answered next, once, with all of it (" + (trouble ?? b.Of(true, anew.Serial).Count + " calls") + ")");
                    Check(late == null || NotEcho(late, true, b, slow.Serial) == null, "lieutenant.task-no-answer: ... and the late answer never stands under the new number, nor the new one under the old (#" + slow.N + ": " + (late == null ? "none" : NotEcho(late, true, b, slow.Serial) ?? "its own") + ")");
                }
                // both in the same moment, with the same number: each waits in Claude until the other is there too
                for (int round = 0; round < 3; round++)
                {
                    using var both = new Barrier(2);
                    int number = 100 + round;
                    bool together = false;
                    Look k = b.New(number);
                    CallResult Meet(Call c) { if (c.Nth == 1 && both.SignalAndWait(Patience)) together = true; return Says(Echo(c.Front, b.Tag, c.Serial)); }
                    b.Plan[(true, k.Serial)] = Meet;
                    b.Put(k);
                    int serial = b.Words(number, Meet);
                    Until(() => b.TaskOnDisk(number) != null && b.MineOnDisk(number) != null, 2 * Patience);
                    JsonObject hers = b.Take(number), mine = b.MineOnDisk(number);
                    Check(together && NotEcho(hers, true, b, k.Serial) == null && NotEcho(mine, false, b, serial) == null, "lieutenant.task-own-talk: both begun in the same moment, with the same number " + number + ", both are being written at the same time and each comes to its own ("
                          + (together ? "at the same time" : "never at the same time") + "; the task: " + (NotEcho(hers, true, b, k.Serial) ?? "right") + "; mine: " + (NotEcho(mine, false, b, serial) ?? "right") + ")");
                    if (!together) break;   // no need to wait for it twice more
                }
                n = m = 102;
                Check(CallFolders(b) == null, "lieutenant.task-own-talk: what the war room keeps of each call holds that call alone, also for two calls of the same number in the same second (" + (CallFolders(b) ?? "it does") + ")");

                // one that fails, look after look
                var mineGot = new List<string>();
                for (int i = 0; i < 3; i++)
                {
                    Look k = b.New(++n);
                    b.Plan[(true, k.Serial)] = c => new CallResult { Error = "Claude Code reported an error: overloaded", Reported = true, Raw = "" };
                    b.Put(k);
                    mineGot.Add(b.NotMine(b.Tell(++m)));
                    Until(() => b.TaskOnDisk(k.N) != null);
                    b.Take(k.N);
                }
                Check(mineGot.All(g => g == null), "lieutenant.task-own-talk: a task whose calls fail doesn't keep me from my answers (" + string.Join(", ", mineGot.Select(g => g ?? "answered")) + ")");
                Look after = b.New(++n);
                Check(NotEcho(b.Ask(after), true, b, after.Serial) == null, "lieutenant.task-own-talk: ... and the task is answered again once they don't");
                var hersGot = new List<string>();
                for (int i = 0; i < 3; i++)
                {
                    b.Words(++m, c => new CallResult { Error = "Claude Code reported an error: overloaded", Reported = true, Raw = "" });
                    Look k = b.New(++n);
                    hersGot.Add(NotEcho(b.Ask(k), true, b, k.Serial));
                    Until(() => b.MineOnDisk(m) != null);
                }
                Check(hersGot.All(g => g == null), "lieutenant.task-own-talk: my lieutenant's failing calls don't keep the task from its answers (" + string.Join(", ", hersGot.Select(g => g ?? "answered")) + ")");

                // one that never comes back
                Look never = b.New(++n);
                b.Plan[(true, never.Serial)] = c => { _over.Wait(); return new CallResult { Error = "never" }; };
                b.Put(never);
                Until(() => b.Of(true, never.Serial).Count == 1);
                mineGot.Clear();
                for (int i = 0; i < 4; i++) mineGot.Add(b.NotMine(b.Tell(++m)));
                Check(mineGot.All(g => g == null), "lieutenant.task-own-talk: a task's answer that never comes back never keeps me waiting (" + string.Join(", ", mineGot.Select(g => g ?? "answered")) + ")");
                Check(b.Taken > 0 && b.Unmarked.IsEmpty, "contract 3: every answer's file carries the campaign and the load of the look it answers, also a late one and one asked anew (" + (b.Unmarked.IsEmpty ? b.Taken + " answers" : string.Join("; ", b.Unmarked.Take(3))) + ")");
                string cross = Mixed(b);
                Check(cross == null, "lieutenant.task-own-talk: after all that nothing of one conversation is in the other (" + (cross ?? "nothing") + ")");
                b.Stop.Cancel();
                bool ended = Until(() => b.Running.IsCompleted, Quickly ? 5_000 : 20_000);
                Check(ended, "lieutenant.task-own-talk: ... and the war room ends when I end it, without waiting for that answer (" + (ended ? "it did" : "it ran on") + ")");
            }

            /// <summary>The kept calls (logs\calls\...\prompt.txt): each holds one conversation's words, and every call of my lieutenant's is there as it was sent. Null when so, else what isn't.</summary>
            private static string CallFolders(Bench b)
            {
                List<string> kept = Directory.Exists(b.Logs) ? Directory.GetFiles(b.Logs, "prompt*.txt", SearchOption.AllDirectories).Select(f => Room.ReadShared(f) ?? "").ToList() : new List<string>();
                foreach (string p in kept) if (p.Contains("TSK") && p.Contains("MYL")) return "one holds both";
                List<Call> mine = b.Of(false).Where(c => c.Nth == 1 && !c.Handover).ToList();
                int there = mine.Count(c => kept.Contains(c.Prompt));
                return there == mine.Count ? null : (mine.Count - there) + " of my lieutenant's " + mine.Count + " calls are gone or written over";
            }

            /// <summary>Has anything of one conversation got into the other: into its messages, its answers, its memory, its sessions? Null when not, else what.</summary>
            private static string Mixed(Bench b)
            {
                foreach (Call c in b.Of(true)) if (Regex.Match(c.Prompt, "MYL" + b.Tag + "x[^ ]*") is { Success: true } m) return "in the task's message: " + m.Value;
                foreach (Call c in b.Of(false)) if (Regex.Match(c.Prompt, "TSK" + b.Tag + "x[^ ]*") is { Success: true } m) return "in my lieutenant's message: " + m.Value;
                foreach (Call c in b.Of(true)) if (c.Prompt.Contains("Yours " + b.Tag + "/")) return "in the task's message: my lieutenant's answer";
                foreach (Call c in b.Of(false)) if (c.Prompt.Contains("The front " + b.Tag + "/")) return "in my lieutenant's message: the task's answer";
                IEnumerable<string> Files(params string[] parts) { string d = Path.Combine(new[] { b.Dir }.Concat(parts).ToArray()); return Directory.Exists(d) ? Directory.GetFiles(d, "*", SearchOption.AllDirectories) : new string[0]; }
                foreach (string f in Files("warroom", "orders").Concat(Files("memory"))) if (Room.ReadShared(f) is string t && (t.Contains("TSK" + b.Tag + "x") || t.Contains("The front " + b.Tag + "/"))) return "the task's words in " + Path.GetRelativePath(b.Dir, f);
                foreach (string f in Files("warroom", "front", "orders").Concat(Files("memory-front"))) if (Room.ReadShared(f) is string t && (t.Contains("MYL" + b.Tag + "x") || t.Contains("Yours " + b.Tag + "/"))) return "my lieutenant's words in " + Path.GetRelativePath(b.Dir, f);
                string shared = b.Of(true).Select(c => c.Session).Where(s => s != null).Intersect(b.Of(false).Select(c => c.Session)).FirstOrDefault();
                return shared != null ? "one session of Claude for both: " + shared : null;
            }

            private void Apart()
            {
                if (!Answered("apart")) return;
                // the same words to my lieutenant twice: once with a busy, large and partly failing task beside him, once without any
                List<string> Read(bool task, out Bench b, out string trouble)
                {
                    b = new Bench(this) { TaskTokens = 900_000 };
                    trouble = null;
                    if (!task) foreach (string f in Directory.GetFiles(b.Front, "*", SearchOption.AllDirectories)) File.Delete(f);
                    b.Start();
                    for (int i = 1; i <= 7; i++)
                    {
                        Look k = null;
                        if (task)
                        {
                            k = b.New(i, news: 5 * i, words: i % 3);
                            int at = i;
                            b.Plan[(true, k.Serial)] = c => at == 3 ? new CallResult { Error = "no answer: boom", Died = true, Raw = "" } : at == 5 ? Says("no answer in here") : Says(new JsonObject
                            {
                                ["say"] = "The front " + c.Bench.Tag + "/" + c.Serial + " stands.", ["orders"] = JsonNode.Parse("[{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_1\"}]"), ["propose"] = JsonNode.Parse("[{\"do\": \"besiege\", \"lord\": \"lord_2\", \"at\": \"town_2\"}]")
                            });
                            b.Put(k);
                        }
                        JsonObject mine = b.Tell(i, c => Says(new JsonObject { ["say"] = "Yours " + c.Bench.Tag + "/" + c.Serial + " stands.", ["propose"] = JsonNode.Parse("[{\"do\": \"defend\", \"lord\": \"lord_9\", \"at\": \"town_9\"}]") }));
                        if (mine == null) trouble ??= "no answer to my message #" + i;
                        if (k != null) { Look put = k; Bench at = b; if (!Until(() => at.TaskOnDisk(put.N) != null)) trouble ??= "no answer to look #" + i; b.Take(k.N); }
                    }
                    b.Kill();
                    return b.Of(false).Select(c => Regex.Replace(Regex.Replace(c.Prompt, @"MYL\d+x\d+x", "MYLx"), @"Yours \d+/\d+", "Yours")).ToList();
                }
                List<string> beside = Read(true, out Bench busy, out string wrong), alone = Read(false, out _, out string wrongToo);
                Check(wrong == null && wrongToo == null, "lieutenant.task-own-talk: seven messages of mine and seven looks of a task are all answered (" + (wrong ?? wrongToo ?? "they are") + ")");
                Check(beside.Count == alone.Count && beside.SequenceEqual(alone), "lieutenant.task-own-talk: my lieutenant's messages read the same with a busy task beside him as without one: no word, number, size or trouble of the task gets there ("
                      + (beside.Count != alone.Count ? beside.Count + " calls against " + alone.Count : beside.SequenceEqual(alone) ? "word for word" : FirstOther(string.Join("\n", alone), string.Join("\n", beside))) + ")");
                Check(!busy.Of(false).Any(c => c.Handover), "lieutenant.task-own-talk: a task's long conversation makes my lieutenant hand over nothing");
                Check(Mixed(busy) == null, "lieutenant.task-own-talk: nothing of one conversation is in the messages, answers, memory or sessions of the other (" + (Mixed(busy) ?? "nothing") + ")");
                List<string> looks = busy.Of(true).Where(c => !c.Handover).Select(c => c.Serial).Distinct().Select(s => busy.Of(true, s)[0].Prompt).ToList();
                Check(looks.Count == 7, "lieutenant.task-gets: a task whose conversation has grown very long still gets every look (" + looks.Count + " of 7)");

                // the numbers of one say nothing about the other's, also after the war room was started anew
                Bench b2 = new Bench(this).Start();
                JsonObject far = b2.Tell(50);
                Look near = b2.New(3);
                JsonObject a = b2.Ask(near);
                Check(far != null && NotEcho(a, true, b2, near.Serial) == null, "lieutenant.task-own-talk: look #3 of the task is answered though I am at message #50 (" + (NotEcho(a, true, b2, near.Serial) ?? "it is") + ")");
                Look high = b2.New(80);
                b2.Ask(high);
                JsonObject next = b2.Tell(51);
                Check(b2.NotMine(next) == null, "lieutenant.task-own-talk: my message #51 is answered though the task is at look #80 (" + Show(next) + ")");
                b2.Kill();
                b2.Start();
                string mine52 = b2.NotMine(next = b2.Tell(52));
                Look on = b2.New(81);
                a = b2.Ask(on);
                Check(mine52 == null && NotEcho(a, true, b2, on.Serial) == null, "lieutenant.task-own-talk: the same after the war room was started anew (mine: " + Show(next) + "; the task: " + (NotEcho(a, true, b2, on.Serial) ?? "right") + ")");
                Check(Mixed(b2) == null, "lieutenant.task-own-talk: ... and nothing got across (" + (Mixed(b2) ?? "nothing") + ")");
                b2.Kill();
            }

            // ---------- the answer written for the game ----------

            /// <summary>What a task may write that is none of its own: the contract's answer has no such field, and no task may do any of it.</summary>
            private static readonly string[] Fields = { "chat", "campaign", "load_id", "say", "detail", "orders", "propose", "ask", "ended", "failed" }, NotATasks = { "diplomacy", "tools", "letters", "watch", "carry_out", "task", "drop" };

            /// <summary>
            /// "say" is one line, the first that has anything in it; what stands after it goes to the front of "detail", before what that has. Held are the text and its order, not the blanks between.
            /// Null when it is so, else what isn't.
            /// </summary>
            private static string NotOneLine(JsonObject said, JsonObject file)
            {
                static string Plainly(string t) => Regex.Replace(t ?? "", @"\s+", " ").Trim();
                string say = Text(said["say"]) ?? "", first = say.Replace("\r\n", "\n").Split('\n').FirstOrDefault(l => l.Trim().Length > 0) ?? "", got = Text(file["say"]) ?? "";
                if (got.Trim().IndexOfAny(new[] { '\r', '\n' }) >= 0) return "\"say\" is more than one line: " + Show(file["say"]);
                if (Plainly(got) != Plainly(first)) return "\"say\" was " + Show(said["say"]) + " and is " + Show(file["say"]);
                string all = Plainly(say + "\n" + Text(said["detail"])), kept = Plainly(got + "\n" + Text(file["detail"]));
                return all == kept ? null : "\"say\" and \"detail\" were \"" + Cut(all) + "\" and are \"" + Cut(kept) + "\"";
            }

            private static string Differs(JsonObject said, JsonObject file)
            {
                if (file == null) return "there is no answer file";
                if (NotOneLine(said, file) is string cut) return cut;
                foreach (string k in new[] { "ask", "ended" })
                    if (!(Nothing(said[k]) && Nothing(file[k])) && Even(said[k]) != Even(file[k])) return "\"" + k + "\" was " + Show(said[k]) + " and is " + Show(file[k]);
                foreach (string k in new[] { "orders", "propose" })
                    if (!(Nothing(said[k]) && Nothing(file[k])) && !Same(said[k], file[k])) return "\"" + k + "\" was " + Show(said[k]) + " and is " + Show(file[k]);
                if (Yes(file["failed"])) return "it is marked failed: " + Show(file);
                string stray = NotATasks.FirstOrDefault(k => !Nothing(file[k]));
                return stray != null ? "it has \"" + stray + "\": " + Show(file[stray]) : null;
            }

            private void AnswerFile()
            {
                if (!Answered("the answer for the game")) return;
                Bench b = new Bench(this).Start();
                int n = 0;
                const string order = "{\"do\": \"defend\", \"lord\": \"lord_E3_4\", \"at\": \"town_R1\"}";
                foreach ((string what, string said) in new[]
                {
                    ("say, detail, orders, propose and ask", "{\"say\": \"The front holds.\", \"detail\": \"Two lords stand at Torndal.\", \"orders\": [" + order + "], \"propose\": [{\"do\": \"besiege\", \"lord\": \"lord_2\", \"at\": \"castle_S5\", \"why\": \"it is weak\"}], \"ask\": \"May I storm?\", \"ended\": null}"),
                    ("nothing to report (say null) but orders", "{\"say\": null, \"orders\": [" + order + "], \"propose\": [], \"ask\": null, \"ended\": null}"),
                    ("nothing at all: say null, no orders", "{\"say\": null, \"orders\": []}"),
                    ("a question alone", "{\"say\": \"I need you.\", \"ask\": \"Storm it at the cost of 600 men?\"}"),
                    ("a question with nothing to report", "{\"say\": null, \"ask\": \"Storm it?\", \"orders\": []}"),
                    ("the end of the task", "{\"say\": \"Nanduhirion is ours.\", \"detail\": \"We lost 312 men.\", \"ended\": \"the goal is reached\"}"),
                    ("line breaks, quotes and other tongues", "{\"say\": \"Nazgûl over \\\"Barad-dûr\\\"; İzzet çekildi.\\nTwo lines <b>&amp; 100%\", \"detail\": \"a\\tb\\\\c\\r\\nd \\ud83d\\udee1\"}"),
                    ("a say of three lines and a detail of its own", "{\"say\": \"The front holds.\\nTwo lords fell back.\\nI need grain.\", \"detail\": \"Bolg lost 40 men.\\nThe rest stand.\"}"),
                    ("a say of two lines and a detail that is null", "{\"say\": \"The front holds.\\r\\nTwo lords fell back.\", \"detail\": null, \"orders\": [" + order + "]}"), ("a say of two lines and no detail", "{\"say\": \"The front holds.\\nTwo lords fell back.\"}"),
                    ("a say whose first line is empty", "{\"say\": \"\\r\\n\\nThe front holds.\\r\\nTwo lords fell back.\", \"detail\": \"More.\"}"), ("a say of one line with a break after it", "{\"say\": \"The front holds.\\n\", \"detail\": \"More.\"}"),
                    ("a say of one line, which stays as it is", "{\"say\": \"The front holds: Bolg stands at Torndal, 212 men.\", \"detail\": \"More.\"}"),
                    ("orders with then, lists and settings of all kinds", "{\"say\": \"Given.\", \"orders\": [{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"castle_S5\", \"lords\": [\"lord_2\", \"lord_3\"], \"storm\": 1.50, \"pull_back\": 0.75, \"n\": 3.0, \"flag\": false, \"none\": null, \"then\": [{\"do\": \"defend\", \"at\": \"town_R1\", \"then\": {\"do\": \"free\"}}], \"why\": \"Küçük \\\"plan\\\"\"}, " + order + "]}")
                })
                {
                    Look k = b.New(++n);
                    JsonObject a = b.Ask(k, c => Says(said));
                    string wrong = Differs((JsonObject)JsonNode.Parse(said), a);
                    Check(wrong == null, "contract 3: the answer written for the game has what the task wrote, " + what + " (" + (wrong ?? "word for word") + ")");
                    if (n == 1) Check(b.Of(true, k.Serial).Count == 1, "contract 4: an answer that can be read is asked for once (" + b.Of(true, k.Serial).Count + " calls)");
                    if (n == 2) Check(b.Of(true, k.Serial).Count == 1, "contract 3: ... also one with nothing to report (" + b.Of(true, k.Serial).Count + " calls)");
                }
                // one order for several lords
                string Of(string lord, string rest) => "{\"do\": \"defend\", \"lord\": \"" + lord + "\", " + rest + "}";
                const string at = "\"at\": \"town_R1\", \"pull_back\": 0.75, \"then\": [{\"do\": \"free\"}]", raid = "{\"do\": \"raid\", \"lord\": \"lord_7\", \"at\": \"village_7\"}";
                foreach ((string what, string each, string[] orders) in new[]
                {
                    ("three", "{\"do\": \"defend\", \"each\": [\"lord_1\", \"lord_2\", \"lord_3\"], " + at + "}", new[] { Of("lord_1", at), Of("lord_2", at), Of("lord_3", at) }),
                    ("one", "{\"do\": \"defend\", \"each\": [\"lord_1\"], " + at + "}", new[] { Of("lord_1", at) }), ("none", "{\"do\": \"defend\", \"each\": [], " + at + "}", new string[0]),
                    ("sixty", "{\"do\": \"defend\", \"each\": [" + string.Join(", ", Enumerable.Range(1, 60).Select(i => "\"lord_" + i + "\"")) + "], " + at + "}", Enumerable.Range(1, 60).Select(i => Of("lord_" + i, at)).ToArray())
                })
                    foreach (string list in new[] { "orders", "propose" })
                    {
                        Look k = b.New(++n);
                        JsonObject a = b.Ask(k, c => Says("{\"say\": \"Given.\", \"" + list + "\": [" + raid + ", " + each + ", " + raid.Replace("7", "8") + "]}"));
                        JsonNode want = JsonNode.Parse("[" + string.Join(", ", new[] { raid }.Concat(orders).Append(raid.Replace("7", "8"))) + "]");
                        Check(a != null && !Yes(a["failed"]) && Same(want, a[list]), "contract 4: one order written once for " + what + " lords (each), in \"" + list + "\", is one order for each of them in the file, in its place among the others and with all it says (" + Show(a?[list]) + ")");
                    }
                // a name twice is one order for him; a lord beside the list: nobody gets it, and the task is told
                foreach (string list in new[] { "orders", "propose" })
                {
                    Look k = b.New(++n);
                    JsonObject a = b.Ask(k, c => Says("{\"say\": \"Given.\", \"" + list + "\": [" + raid + ", {\"do\": \"defend\", \"each\": [\"lord_1\", \"lord_2\", \"lord_1\", \"lord_1\"], " + at + "}]}"));
                    Check(a != null && !Yes(a["failed"]) && Same(JsonNode.Parse("[" + raid + ", " + Of("lord_1", at) + ", " + Of("lord_2", at) + "]"), a[list]), "contract 4: a name that stands in the list more than once gets one order, in \"" + list + "\" (" + Show(a?[list]) + ")");
                    Look usual = b.New(++n);
                    b.Ask(usual);
                    var plain = new HashSet<string>((b.PromptOf(usual) ?? "").Replace("\r", "").Split('\n').Select(Kind));
                    foreach ((string who, string beside) in new[] { ("who isn't in it", "lord_5"), ("who stands in it too", "lord_1") })
                    {
                        Look mixed = b.New(++n), next = b.New(++n);
                        a = b.Ask(mixed, c => Says("{\"say\": \"Given.\", \"" + list + "\": [" + raid + ", {\"do\": \"defend\", \"lord\": \"" + beside + "\", \"each\": [\"lord_1\", \"lord_2\"], " + at + "}, " + raid.Replace("7", "8") + "]}"));
                        Check(a != null && !Yes(a["failed"]) && Same(JsonNode.Parse("[" + raid + ", " + raid.Replace("7", "8") + "]"), a[list]), "contract 4: an order with a lord beside the list, " + who + ", goes to nobody, and the other orders of the answer go through, in \"" + list + "\" (" + Show(a?[list]) + ")");
                        b.Ask(next);
                        string told = (b.PromptOf(next) ?? "").Replace("\r", "").Split('\n').FirstOrDefault(l => Kind(l).Length > 0 && !plain.Contains(Kind(l)));
                        Check(told != null, "contract 4: ... and the task reads why with its next message (" + (told == null ? "nothing there that an ordinary message doesn't have" : Cut(told)) + ")");
                    }
                }
                // every field is there, whatever the answer had; and a field named twice makes it unreadable
                foreach ((string what, string said, bool reads) in new[]
                {
                    ("an answer with a word only", "{\"say\": \"All quiet.\"}", true), ("an answer with orders only", "{\"say\": null, \"orders\": [" + order + "]}", true), ("an answer that can't be read", "I would hold.", false),
                    ("an answer that names \"orders\" twice", "{\"say\": \"Given.\", \"orders\": [" + order + "], \"orders\": [" + raid + "]}", false), ("an answer that names \"say\" twice", "{\"say\": \"Given.\", \"orders\": [" + order + "], \"say\": \"Not given.\"}", false)
                })
                {
                    Look k = b.New(++n);
                    JsonObject a = b.Ask(k, c => Says(said));
                    string[] gone = Fields.Where(f => a?.ContainsKey(f) != true).ToArray();
                    Check(gone.Length == 0, "contract 4: the file of " + what + " has all its fields (" + (a == null ? "there is no file" : gone.Length == 0 ? "all of them" : "missing: " + string.Join(", ", gone)) + ")");
                    Check(reads ? a != null && !Yes(a["failed"]) : NotFailed(a) == null, "contract 4: ... and \"failed\" is " + (reads ? "false" : "true, with no order in it") + " (" + Show(a) + ")");
                }
                // what the task writes under these names is not theirs
                Look named = b.New(++n);
                JsonObject marks = b.Ask(named, c => Says("{\"say\": \"Given.\", \"campaign\": \"another\", \"load_id\": \"L99\", \"chat\": 77, \"failed\": true, \"orders\": [" + order + "]}"));
                Check(marks != null && Bench.WrongMarks(marks, named) == null && marks["chat"] is JsonValue mv && mv.TryGetValue(out int mn) && mn == named.N && !Yes(marks["failed"]) && Count(marks["orders"]) == 1, "contract 3: what the task itself writes as campaign, load_id, chat or failed never takes their place (" + Show(marks) + ")");
                const string more = "{\"say\": \"Done.\", \"orders\": [" + order + "], \"carry_out\": true, \"drop\": true, \"diplomacy\": [{\"act\": \"propose_peace\", \"with\": \"gondor\"}], \"letters\": [{\"to\": \"rohan\", \"text\": \"x\"}], \"tools\": [{\"name\": \"t\"}], \"watch\": [{\"name\": \"w\"}], \"task\": {\"do\": \"begin\"}}";
                Look extra = b.New(++n);
                JsonObject given = b.Ask(extra, c => Says(more));
                Check(given != null && Differs((JsonObject)JsonNode.Parse(more), given) == null, "lieutenant.task-never: what a task writes beside its own fields (treaties, letters, tools, watches, another task) doesn't reach the game (" + (Differs((JsonObject)JsonNode.Parse(more), given) ?? "none of it, and its orders do") + ")");

                // read over and over from the moment the file is there, as the game may at any moment: every reading of it is whole
                void Watch(string what, Look k, Func<Call, CallResult> plan)
                {
                    string file = Path.Combine(b.Front, "orders", "chat-" + k.N + ".json"), half = null;
                    int readings = 0, refused = 0;
                    b.Plan[(true, k.Serial)] = plan;
                    b.Put(k);
                    var since = Stopwatch.StartNew();
                    long there = -1;
                    while (there < 0 ? since.ElapsedMilliseconds < Patience : since.ElapsedMilliseconds < there + 800)
                    {
                        if (!File.Exists(file)) continue;
                        if (there < 0) there = since.ElapsedMilliseconds;
                        string t;
                        try
                        {
                            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                            using var reader = new StreamReader(fs, Encoding.UTF8);
                            t = reader.ReadToEnd();
                        }
                        catch (Exception e) when (Disk.Refused(e)) { refused++; continue; }   // just being put there: that is no half answer, the game reads it again
                        readings++;
                        try { if (!(JsonNode.Parse(t) is JsonObject o) || !Fields.All(o.ContainsKey)) half ??= "a file without all its fields: " + Cut(t, 80); }
                        catch (JsonException) { half ??= t.Length.ToString("N0", CultureInfo.InvariantCulture) + " letters of it: " + Cut(t, 60); }
                    }
                    Check(readings > 0 && half == null, "contract 4: the file of an answer is put there whole: from the moment it is there, every reading of it is whole, " + what + " (" + (half != null ? "one reading found " + half : readings == 0 ? "there was none" : "all of them") + "; " + readings + " readings, " + refused + " refused)");
                }
                Watch("an ordinary one", b.New(++n), c => Says("{\"say\": \"The front holds.\", \"orders\": [" + order + "]}"));
                Watch("one of a call that failed", b.New(++n), c => new CallResult { Error = "the call took over 240 s and was stopped", Raw = "" });
                var many = new JsonArray(Enumerable.Range(1, 40_000).Select(i => (JsonNode)new JsonObject { ["do"] = "defend", ["lord"] = "lord_" + i, ["at"] = "town_" + i }).ToArray());
                var big = new JsonObject { ["say"] = "Many orders.", ["orders"] = many };
                Look whole = b.New(++n);
                Watch("a very long one", whole, c => Says(big));
                Check(Differs(big, b.TaskOnDisk(whole.N)) == null, "contract 3: 40,000 orders in one answer reach the game (" + (Differs(big, b.TaskOnDisk(whole.N)) ?? "all") + ")");
                b.Kill();
            }

            // ---------- answers that go wrong ----------

            private void GoesWrong()
            {
                if (!Answered("answers that go wrong")) return;
                Bench b = new Bench(this).Start();
                int n = 0, m = 0;
                b.Ask(b.New(++n, "begin"));
                const string good = "{\"say\": \"The front holds.\", \"orders\": [{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_1\"}, {\"do\": \"defend\", \"lord\": \"lord_2\", \"at\": \"town_2\"}], \"ask\": \"May I?\"}";
                const string other = "{\"say\": \"No, this.\", \"orders\": [{\"do\": \"raid\", \"lord\": \"lord_7\", \"at\": \"village_7\"}]}";
                var goodAnswer = (JsonObject)JsonNode.Parse(good);
                int Calls(Look k) => b.Of(true, k.Serial).Count;
                void NextOne(string after)
                {
                    Look k = b.New(++n);
                    JsonObject a = b.Ask(k);
                    string prompt = b.PromptOf(k);
                    Check(NotEcho(a, true, b, k.Serial) == null && Lost(b, k, prompt) == null, "lieutenant.task-gets: the look after " + after + " is answered, with its card and all of its news (" + (NotEcho(a, true, b, k.Serial) ?? Lost(b, k, prompt) ?? "it is") + ")");
                }

                // it can be read: wrapped in text
                foreach ((string what, string text) in new[] { ("in a code block", "```json\n" + good + "\n```"), ("with words before and after it", "Here is my answer, {as you asked}:\n\n" + good + "\n\nThat is all."), ("with line breaks inside", good.Replace(", ", ",\r\n   ")) })
                {
                    Look k = b.New(++n);
                    JsonObject a = b.Ask(k, c => Says(text));
                    Check(Differs(goodAnswer, a) == null, "contract 4: an answer " + what + " is read (" + (Differs(goodAnswer, a) ?? "it is") + ")");
                }
                // two objects: one of them, whole, or none; never something of both
                foreach (string text in new[] { good + "\n" + other, "First " + good + " but rather " + other + "." })
                {
                    Look k = b.New(++n);
                    JsonObject a = b.Ask(k, c => Says(text));
                    bool one = Differs(goodAnswer, a) == null || Differs((JsonObject)JsonNode.Parse(other), a) == null;
                    Check(one || NotFailed(a) == null, "contract 4: of two answers in one, one counts whole or none does, never a mixture (" + Show(a) + ")");
                }
                // it can't be read, again and again: no answer, and nothing half of it
                foreach ((string what, string text) in new[]
                {
                    ("without any object", "I would hold the line, my lord."), ("empty", ""), ("only blanks", "  \n "), ("cut off in its orders", good.Substring(0, good.IndexOf("lord_2", StringComparison.Ordinal))),
                    ("cut off in its last word", good.Substring(0, good.Length - 6)), ("broken inside", good.Replace("\"lord_1\",", "\"lord_1\"")), ("a list, no object", "[1, 2, 3]"), ("that says only that Claude's limit is reached", "You've hit your limit · resets 3pm (Europe/Istanbul)")
                })
                {
                    Look k = b.New(++n);
                    JsonObject a = b.Ask(k, c => Says(text));
                    Check(NotFailed(a) == null, "contract 3: an answer " + what + " counts as none: \"failed\", and not a single order of it is given (" + (NotFailed(a) ?? "so it is, after " + Calls(k) + " calls") + ")");
                    if (what == "cut off in its orders") NextOne("an answer that was cut off");
                }
                // the call itself fails
                foreach ((string what, Func<CallResult> r) in new (string, Func<CallResult>)[]
                {
                    ("Claude Code reports an error", () => new CallResult { Error = "Claude Code reported an error: overloaded", Reported = true, Raw = "" }),
                    ("my limit at Claude is reached", () => new CallResult { Error = "Claude Code reported an error: You've hit your session limit · resets 3pm (Europe/Istanbul)", Text = "You've hit your session limit · resets 3pm (Europe/Istanbul)", Reported = true, Raw = "{\"type\":\"result\",\"is_error\":true}" }),
                    ("Claude Code dies", () => new CallResult { Error = "no answer: boom", Died = true, Raw = "", ErrorOutput = "boom" }),
                    ("nothing comes for too long", () => new CallResult { Error = "stalled: nothing came for 45 s", Stalled = true, Raw = "" }),
                    ("it takes longer than it may", () => new CallResult { Error = "the call took over 240 s and was stopped", Raw = "" }),
                    ("it is stopped after half an answer", () => new CallResult { Error = "the call took over 240 s and was stopped", Text = good, Raw = "{\"type\":\"assistant\"}\n--- the text written before it was stopped ---\n" + good.Substring(0, 90) }),
                    ("there is no result at all", () => null)
                })
                {
                    Look k = b.New(++n);
                    b.Plan[(true, k.Serial)] = c => r();
                    b.Put(k);
                    string mine = b.NotMine(b.Tell(++m));
                    Until(() => b.TaskOnDisk(k.N) != null);
                    JsonObject a = b.Take(k.N);
                    Check(NotFailed(a) == null, "contract 3: when " + what + ", the game is told that there is no answer (" + (NotFailed(a) ?? "it is, after " + Calls(k) + " calls") + ")");
                    Check(Calls(k) >= 1 && Calls(k) <= 6, "contract 4: ... and Claude isn't asked for ever (" + Calls(k) + " calls for one look)");
                    Check(mine == null, "lieutenant.task-own-talk: ... while I am answered (" + (mine ?? "I am") + ")");
                    if (what.StartsWith("my limit", StringComparison.Ordinal) || what.StartsWith("it takes", StringComparison.Ordinal)) NextOne("one where " + what);
                }
                // wrong at first, right when asked once more: the right one or none
                foreach ((string what, Func<CallResult> r) in new (string, Func<CallResult>)[] { ("cut off", () => Says(good.Substring(0, 120))), ("nothing", () => Says("")), ("an error", () => new CallResult { Error = "no answer: boom", Died = true, Raw = "" }) })
                {
                    Look k = b.New(++n);
                    JsonObject a = b.Ask(k, c => c.Nth == 1 ? r() : Says(other));
                    Check(Calls(k) == 1 ? NotFailed(a) == null : Differs((JsonObject)JsonNode.Parse(other), a) == null, "contract 4: first " + what + ", then a good answer: " + (Calls(k) == 1 ? "not asked again, so none" : "the good one") + " (" + (Calls(k) == 1 ? NotFailed(a) : Differs((JsonObject)JsonNode.Parse(other), a)) + ")");
                }
                List<Call> asked = b.Of(true).Where(c => c.Nth > 1).ToList();
                if (asked.Count > 0) Check(asked.All(c => SaysTask(c.First)), "contract 4: the first line says whose conversation it is also when it is asked once more (\"" + Cut(asked.FirstOrDefault(c => !SaysTask(c.First))?.First ?? asked[0].First) + "\")");
                NextOne("all of these");
                Check(b.Taken > 0 && b.Unmarked.IsEmpty, "contract 3: every answer's file carries the campaign and the load of the look it answers, also when it failed (" + (b.Unmarked.IsEmpty ? b.Taken + " answers" : string.Join("; ", b.Unmarked.Take(3))) + ")");
                Check(Mixed(b) == null, "lieutenant.task-own-talk: nothing got across meanwhile (" + (Mixed(b) ?? "nothing") + ")");
                b.Kill();
            }

            // ---------- the war room started anew ----------

            private void Anew()
            {
                if (!Answered("started anew")) return;
                foreach (bool continuous in new[] { true, false })
                {
                    string mode = continuous ? "" : ", with memory = written";
                    Bench b = new Bench(this, continuous).Start();
                    Look k1 = b.New(1, "begin");
                    b.Ask(k1);
                    b.Tell(1);
                    string talk = b.Of(true).LastOrDefault()?.Session;
                    b.Kill();
                    b.Start();
                    Look quiet = b.New(2);
                    JsonObject calm = b.Ask(quiet);
                    Check(NotEcho(calm, true, b, quiet.Serial) == null && (!continuous || talk != null && b.Of(true, quiet.Serial).LastOrDefault()?.Session == talk), "lieutenant.task-own-talk: started anew between two looks, the war room answers the next" + (continuous ? " in the task's same conversation" : mode)
                          + " (" + (NotEcho(calm, true, b, quiet.Serial) ?? (!continuous || b.Of(true, quiet.Serial).LastOrDefault()?.Session == talk ? "it does" : "in another conversation")) + ")");
                    // in the middle of an answer
                    Look k2 = b.New(3, "danger", news: 8);
                    b.Plan[(true, k2.Serial)] = c => { if (c.Nth > 1) return Says(Echo(true, b.Tag, c.Serial)); _over.Wait(); return new CallResult { Error = "cancelled" }; };
                    b.Put(k2);
                    Until(() => b.Of(true, k2.Serial).Count == 1);
                    b.Kill();
                    b.Start();
                    Until(() => b.TaskOnDisk(3) != null);
                    JsonObject a = b.TaskOnDisk(3);
                    List<Call> calls = b.Of(true, k2.Serial);
                    string trouble = NotEcho(a, true, b, k2.Serial) ?? Lost(b, k2, calls.LastOrDefault()?.Prompt);
                    Check(trouble == null && calls.Count == 2, "lieutenant.task-gets: the war room started anew in the middle of an answer answers that look, once, with all of it" + mode + " (" + (trouble ?? calls.Count + " calls in all") + ")");
                    // again, with the answer lying there; and once the game has put it away
                    b.Kill();
                    b.Start();
                    Look k3 = b.New(4);
                    JsonObject third = b.Tell(2);
                    Thread.Sleep(600);   // time enough to look at front\\chat.json again
                    Check(third != null && b.Of(true, k2.Serial).Count == 2, "contract 4: started anew, it doesn't answer a second time what it has answered" + mode + " (" + b.Of(true, k2.Serial).Count + " calls for look #3, 2 expected)");
                    b.Take(3);
                    a = b.Ask(k3);
                    b.Kill();
                    b.Start();
                    b.Tell(3);
                    Thread.Sleep(600);
                    Look k4 = b.New(5);
                    JsonObject fourth = b.Ask(k4);
                    Check(NotEcho(a, true, b, k3.Serial) == null && NotEcho(fourth, true, b, k4.Serial) == null && b.Of(true, k3.Serial).Count == 1 && b.Of(true, k2.Serial).Count == 2,
                          "contract 4: ... nor when the game has put the answer into orders\\done, and the looks after it are answered" + mode + " (" + b.Of(true, k3.Serial).Count + " calls for #4; " + (NotEcho(fourth, true, b, k4.Serial) ?? "#5 answered") + ")");
                    Check(Mixed(b) == null, "lieutenant.task-own-talk: nothing got across" + mode + " (" + (Mixed(b) ?? "nothing") + ")");
                    b.Kill();
                }
            }

            // ---------- numbers, loads, other campaigns ----------

            private void Numbers()
            {
                if (!Answered("numbers and loads")) return;
                Bench b = new Bench(this).Start();
                string Try(Look k, Func<Call, CallResult> plan = null) { JsonObject a = b.Ask(k, plan); return NotEcho(a, true, b, k.Serial) ?? Lost(b, k, b.PromptOf(k)); }
                var got = new List<string>();
                for (int i = 1; i <= 4; i++) { b.Hours = 100 * i; got.Add(Try(b.New(i, i == 1 ? "begin" : "news"))); }
                Check(got.All(g => g == null), "contract 3: four looks, numbered from 1, are answered (" + string.Join(", ", got.Select(g => g ?? "yes")) + ")");

                // the same number once more: written again as it was
                Look same = b.New(5);
                Try(same);
                for (int i = 0; i < 3; i++) { b.Put(same); Thread.Sleep(120); }
                b.Tell(1);
                Look next = b.New(6);
                string six = Try(next);
                Check(six == null && b.Of(true, same.Serial).Count == 1, "contract 4: a look that is written again as it was is answered once (" + b.Of(true, same.Serial).Count + " calls; the next: " + (six ?? "answered") + ")");

                // an earlier save loaded: the numbers go back
                b.Load = "L2"; b.LoadedAt = 200; b.Hours = 203; b.History = new[] { ((string)null, 90.0), ("L1", 200.0) };
                Look back = b.New(3, "news");
                string three = Try(back);
                Check(three == null, "contract 3: after I loaded an earlier save, look #3 is answered though #6 was before (" + (three ?? "it is") + ")");
                string later = After(b, back, 200);
                Check(later == null, "lieutenant.task-with-the-save: ... and its message holds nothing of what came after that save (" + (later ?? "nothing") + ")");
                b.Load = "L3"; b.LoadedAt = 203; b.Hours = 204; b.History = new[] { ((string)null, 90.0), ("L1", 200.0), ("L2", 203.0) };
                Look again = b.New(3, "news");
                string threeAgain = Try(again);
                Check(threeAgain == null, "contract 3: the same number after another load is another look (" + (threeAgain ?? "answered") + ")");
                Look four = b.New(4);
                string fourth = Try(four);
                Check(fourth == null, "contract 3: ... and it goes on from there (" + (fourth ?? "it does") + ")");

                // a load while an answer is still being written
                using (var go = new ManualResetEventSlim(false))
                {
                    Look left = b.New(5);
                    b.Plan[(true, left.Serial)] = c => { go.Wait(120_000); return Says(Echo(true, b.Tag, c.Serial)); };
                    b.Put(left);
                    Until(() => b.Of(true, left.Serial).Count == 1);
                    b.Load = "L3b"; b.LoadedAt = 203.5; b.Hours = 205; b.History = new[] { ((string)null, 90.0), ("L1", 200.0), ("L2", 203.0), ("L3", 203.5) };
                    Look here = b.New(4, "danger");
                    b.Put(here);
                    Thread.Sleep(300);
                    go.Set();
                    Until(() => b.TaskOnDisk(4) != null);
                    string got4 = NotEcho(b.Take(4), true, b, here.Serial) ?? Lost(b, here, b.PromptOf(here));
                    string words = After(b, here, 203.5);
                    Check(got4 == null && words == null, "lieutenant.task-with-the-save: a load while an answer is being written: the look of the loaded game is answered after it, and its message holds nothing of what came after the save (" + (got4 ?? words ?? "so it is") + ")");
                    Thread.Sleep(300);
                    b.Take(5);
                }

                // another campaign: from 1 on, with a memory of its own
                List<string> talksOfA = b.Of(true).Select(c => c.Session).Distinct().ToList();
                b.Campaign = "campB"; b.Load = "M1"; b.LoadedAt = 10; b.Hours = 11; b.History = null;
                Look one = b.New(1, "begin");
                string oneB = Try(one);
                Check(oneB == null, "contract 3: in another campaign look #1 is answered (" + (oneB ?? "it is") + ")");
                Check(NewTalk(b, one, null) == null && !talksOfA.Contains(b.Of(true, one.Serial).FirstOrDefault()?.Session), "contract 4: ... and knows nothing of the first campaign: no word of its looks, another conversation");
                Thread.Sleep(600);   // what is kept after an answer is kept by now
                string Kept(string campaign) => !Directory.Exists(Path.Combine(b.Dir, "memory-front", campaign)) ? "" : string.Concat(Directory.GetFiles(Path.Combine(b.Dir, "memory-front", campaign), "*", SearchOption.AllDirectories).Select(f => Room.ReadShared(f)));
                string ofA = Kept("camp"), ofB = Kept("campB");
                Check(ofA.Length > 0 && ofB.Length > 0 && !ofA.Contains("TSK" + b.Tag + "x" + one.Serial + "x") && !Sign.Matches(ofB).Any(x => x.Groups[3].Value != "0" && int.Parse(x.Groups[3].Value) != one.Serial), "contract 4: each campaign has its own memory-front\\<campaign>, with nothing of the other's in it (" + Folders(b.Dir) + ")");
                b.Tell(2);
                Check(b.MineOnDisk(2) != null && Mixed(b) == null, "lieutenant.task-own-talk: nothing got across over all this (" + (Mixed(b) ?? "nothing") + ")");

                // another campaign's look with the same number, while an answer is still being written: whatever stands in the file at any moment carries the marks of the look it answers
                using (var go = new ManualResetEventSlim(false))
                {
                    Look here = b.New(7);
                    b.Plan[(true, here.Serial)] = c => { go.Wait(120_000); return Says(Echo(true, b.Tag, c.Serial)); };
                    b.Put(here);
                    Until(() => b.Of(true, here.Serial).Count == 1);
                    b.Campaign = "campD"; b.Load = "D1";
                    Look there = b.New(7, "begin");
                    b.Put(there);
                    Thread.Sleep(300);
                    go.Set();
                    string mismatch = null;
                    bool came = Until(() =>
                    {
                        JsonObject now = b.TaskOnDisk(7);
                        if (now == null) return false;
                        bool isNew = NotEcho(now, true, b, there.Serial) == null, isOld = NotEcho(now, true, b, here.Serial) == null;
                        if (isNew || isOld) mismatch ??= Bench.WrongMarks(now, isNew ? there : here);
                        return isNew;
                    });
                    Check(came && mismatch == null, "contract 3: a look of another campaign with the same number, come while an answer is being written: whatever stands in the file carries the campaign and the load of the look it answers, never those of the newer one (" + (mismatch ?? (came ? "so it is" : "the new look was never answered")) + ")");
                    b.Take(7);
                }
                Check(b.Taken > 0 && b.Unmarked.IsEmpty, "contract 3: every answer's file carries the campaign and the load of the look it answers, over all these loads and campaigns (" + (b.Unmarked.IsEmpty ? b.Taken + " answers" : string.Join("; ", b.Unmarked.Take(3))) + ")");

                // the war room started anew while the answers of the other campaign, with higher numbers and the same, still lie there
                b.Kill();
                b.Campaign = "campC"; b.Load = "N1";
                b.Start();
                Look c1 = b.New(1, "begin");
                string oneC = Try(c1);
                Check(oneC == null, "contract 3: numbers are each campaign's own also for a war room just started: look #1 of a third campaign is answered though #1 to #6 of others lie in front\\orders\\done (" + (oneC ?? "it is") + ")");
                b.Kill();
                b.Campaign = "camp"; b.Load = "L4"; b.LoadedAt = 150; b.Hours = 151;
                Look put = b.New(2, "news");
                b.Put(put);
                b.Start();
                Until(() => b.TaskOnDisk(2) != null);
                string two = NotEcho(b.Take(2), true, b, put.Serial);
                Check(two == null, "contract 3: ... and look #2 of a save just loaded, though #2 of the game I left was answered (" + (two ?? "it is") + ")");
                b.Kill();
            }

            /// <summary>Is this look the first of a new conversation (not the session before), with no word in it of an earlier look, of the task's own earlier answers or of a handover? Null when so, else what isn't.</summary>
            private static string NewTalk(Bench b, Look k, string before)
            {
                Call c = b.Of(true, k.Serial).FirstOrDefault();
                if (c == null) return "it was never asked";
                if (before != null && c.Session == before) return "it went on in the session of before";
                Match old = Sign.Matches(c.Prompt).FirstOrDefault(m => m.Groups[3].Value != "0" && int.Parse(m.Groups[3].Value) != k.Serial);
                return old != null ? "it holds " + old.Value + " from before" : c.Prompt.Contains("The front " + b.Tag + "/") ? "it holds an answer from before" : null;
            }

            /// <summary>When a task's conversation goes on and when a new one begins: a long one hands over as my lieutenant's does, a changed card goes on, a save older than all of it and a second task begin anew.</summary>
            private void Talks()
            {
                if (!Answered("one conversation after another")) return;
                Bench b = new Bench(this) { TaskTokens = 900_000 };
                b.Start();
                string Try(Look k, Func<Call, CallResult> plan = null) { JsonObject a = b.Ask(k, plan); return plan != null && a != null ? null : NotEcho(a, true, b, k.Serial) ?? Lost(b, k, b.PromptOf(k)); }
                string Session(Look k) => b.Of(true, k.Serial).FirstOrDefault()?.Session;
                Look k1 = b.New(1, "begin"), k2 = b.New(2), k3 = b.New(3);
                string trouble = Try(k1) ?? Try(k2) ?? Try(k3);
                bool handed = b.Of(true).Any(c => c.Handover);
                Check(trouble == null && handed && Session(k3) != Session(k1) && Session(k2) == Session(k1), "contract 4: a task's conversation that has grown past its size is handed over, as my lieutenant's is, and the next look begins a new one (" + (trouble ?? (handed ? "handed over; " : "never handed over; ") + (Session(k3) != Session(k1) ? "a new one" : "the same one")) + ")");
                string third = b.PromptOf(k3) ?? "";
                Check(!handed || Regex.IsMatch(third, "TSK" + b.Tag + @"x\d+xhanded1z"), "contract 4: ... which begins with what the last one handed over");

                // a save from before the task: nothing of the handover either
                b.TaskTokens = 1000;
                b.Load = "L2"; b.LoadedAt = 60; b.Hours = 61;
                Look k4 = b.New(2);
                trouble = Try(k4) ?? NewTalk(b, k4, Session(k3));
                Check(trouble == null, "lieutenant.task-with-the-save: a save older than the whole conversation begins a new one, with nothing of what the old one handed over (" + (trouble ?? "nothing") + ")");

                // I change the card: the same task, the same conversation
                Look k5 = b.New(3, "words");
                ((JsonObject)k5.Chat["card"])["stay"] = 18;
                ((JsonObject)k5.Chat["card"])["given"] = 7;
                trouble = Try(k5);
                Check(trouble == null && Session(k5) == Session(k4), "lieutenant.task: a card I changed is the same task: its conversation goes on (" + (trouble ?? (Session(k5) == Session(k4) ? "it does" : "it began anew")) + ")");

                // the task ends, and I hand over another one in the same campaign
                b.Given = 11;
                Look k6 = b.New(4);
                b.Hours = 64;
                b.Since = 63;
                Look k7 = b.New(5, "begin");
                trouble = Try(k6, c => Says("{\"say\": \"The front " + b.Tag + "/" + c.Serial + " is ours.\", \"ended\": \"the goal is reached\"}"));
                ((JsonObject)k7.Chat["card"])["name"] = "Caradhras " + SignOf(true, b.Tag, k7.Serial, "cardname", 1);
                trouble ??= Try(k7) ?? NewTalk(b, k7, Session(k6));
                Check(trouble == null, "lieutenant.task: a second task in the same campaign begins a new conversation, with not a word of the first (" + (trouble ?? "so it is") + ")");
                // and one that I took back, so that no answer ever said it was over
                b.Given = 15;
                Look k8 = b.New(6);
                b.Hours = 67;
                b.Since = 66;
                Look k9 = b.New(7, "begin");
                ((JsonObject)k9.Chat["card"])["name"] = "Torndal " + SignOf(true, b.Tag, k9.Serial, "cardname", 1);
                trouble = Try(k8) ?? (Session(k8) != Session(k7) ? "its second look began another conversation" : null) ?? Try(k9) ?? NewTalk(b, k9, Session(k8));
                Check(trouble == null, "lieutenant.task: ... also after one that I took back (" + (trouble ?? "so it is") + ")");
                Check(Mixed(b) == null, "lieutenant.task-own-talk: nothing got across (" + (Mixed(b) ?? "nothing") + ")");
                b.Kill();
            }

            /// <summary>The first word in a look's message that stems from a look of a later hour than this save's (or from an answer to one); null when there is none.</summary>
            private static string After(Bench b, Look k, double saved)
            {
                string prompt = b.PromptOf(k) ?? "";
                foreach (Look o in b.Looks.Where(o => o != k && o.At > saved))
                    if (Regex.Match(prompt, "TSK" + b.Tag + "x" + o.Serial + "x[a-y]+[0-9]+z|The front " + b.Tag + "/" + o.Serial + "\\b") is { Success: true } m) return m.Value + ", of hour " + o.At.ToString("0", CultureInfo.InvariantCulture);
                return null;
            }

            // ---------- a stand-in program in Claude Code's place, which writes down how it was called ----------

            /// <summary>One call as the program saw it: its settings and arguments, the session it was in, the message it got, and the name it gave its answer.</summary>
            private sealed class StubCall
            {
                public string Id, Line, Resumed, At, Session, Prompt, System;
                public bool Front;
                public static string SystemIn(string line) => Regex.Match(line ?? "", "--system-prompt-file \"?([^\"]+?\\.md)\"?( |$)") is { Success: true } m ? Room.ReadShared(m.Groups[1].Value) ?? "" : "";
            }

            /// <summary>The program put into a bench's folder. While hold.txt lies there, it doesn't answer.</summary>
            private string Stub(Bench b)
            {
                string kept = Path.Combine(PastTalk.ProjectsRoot, "stub-" + b.Tag);
                Directory.CreateDirectory(kept);
                File.WriteAllText(Path.Combine(b.Dir, "answer.jsonl"), "{\"type\":\"result\",\"is_error\":false,\"num_turns\":1,\"total_cost_usd\":0,\"result\":\"{\\\"say\\\": \\\"It stands.\\\"}\",\"usage\":{\"input_tokens\":9,\"output_tokens\":9}}\r\n");
                File.WriteAllText(Path.Combine(b.Dir, "claude.cmd"), string.Join("\r\n", new[]
                {
                    "@echo off", "setlocal", "set D=%~dp0", "set U=%TIME: =0%", "set U=%U::=%", "set U=%U:,=%", "set U=%U:.=%", "set U=u%U%-%RANDOM%", "set RES=", "set AT=", "set SID=", "set LINE=CAP=%MAX_THINKING_TOKENS%; ARGS=%*",
                    ":next", "if [%1]==[] goto done", "if \"%~1\"==\"--resume\" set RES=%~2", "if \"%~1\"==\"--resume-session-at\" set AT=%~2", "if \"%~1\"==\"--session-id\" set SID=%~2", "shift /1", "goto next", ":done",
                    "more > \"%D%in-%U%.txt\"", "set S=%SID%", "if \"%S%\"==\"\" set S=%RES%", "if not \"%S%\"==\"\" >>\"" + kept + "\\%S%.jsonl\" echo {\"type\":\"assistant\"}",
                    ">>\"%D%calls.txt\" echo %U%;%RES%;%AT%;%SID%;%LINE%", ":hold", "if exist \"%D%hold.txt\" (", "  ping -n 2 127.0.0.1 >nul", "  goto hold", ")",
                    // hold-one.txt: only the call that finds it first never answers
                    "if exist \"%D%hold-one.txt\" move \"%D%hold-one.txt\" \"%D%held-%U%.txt\" >nul", ":held", "if exist \"%D%held-%U%.txt\" (", "  ping -n 2 127.0.0.1 >nul", "  goto held", ")",
                    "echo {\"type\":\"assistant\",\"uuid\":\"%U%\",\"message\":{\"usage\":{\"input_tokens\":9,\"output_tokens\":9},\"content\":[{\"type\":\"text\",\"text\":\"x\"}]}}", "type \"%D%answer.jsonl\"", ""
                }));
                File.WriteAllText(Path.Combine(b.Dir, "agent.txt"), "kind = lieutenant\r\n");
                return Path.Combine(b.Dir, "claude.cmd");
            }

            private static List<StubCall> StubCalls(Bench b)
            {
                string all = Room.ReadShared(Path.Combine(b.Dir, "calls.txt")) ?? "";
                var calls = new List<StubCall>();
                foreach (string line in all.Replace("\r", "").Split('\n').Where(l => l.Contains(";CAP=")))
                {
                    string[] f = line.Split(';', 5);
                    string system = StubCall.SystemIn(f[4]);
                    string Or(string s) => s.Trim().Length == 0 ? null : s.Trim();
                    calls.Add(new StubCall { Id = f[0], Resumed = Or(f[1]), At = Or(f[2]), Session = Or(f[3]), Line = f[4], System = system, Front = system.Contains("TASKINSTRUCTIONS"), Prompt = Room.ReadShared(Path.Combine(b.Dir, "in-" + f[0] + ".txt")) ?? "" });
                }
                return calls;
            }

            /// <summary>
            /// The looks a task's conversation holds in the call for this one, its own message with them: followed back from call to call as Claude Code carries conversations on (a session resumed
            /// where it stands, or taken back to just after one of its answers and carried on as a new one). Null when it was never asked.
            /// </summary>
            private static HashSet<int> Holds(Bench b, Look k, out string message) => Holds(b, true, k.Serial, out message);

            /// <summary>The same for a look of the task or for words of mine, by their sign.</summary>
            private static HashSet<int> Holds(Bench b, bool front, int serial, out string message)
            {
                var last = new Dictionary<string, string>();
                var parent = new Dictionary<string, string>();
                var looks = new Dictionary<string, HashSet<int>>();
                HashSet<int> held = null;
                message = null;
                foreach (StubCall c in StubCalls(b).Where(c => c.Front == front))
                {
                    string from = c.At ?? (c.Resumed != null && last.TryGetValue(c.Resumed, out string l) ? l : null);
                    parent[c.Id] = from;
                    looks[c.Id] = Sign.Matches(c.Prompt).Select(m => int.Parse(m.Groups[3].Value)).Where(s => s != 0).ToHashSet();
                    if ((c.Session ?? c.Resumed) is string session) last[session] = c.Id;
                    if (!looks[c.Id].Contains(serial) || held != null) continue;
                    held = new HashSet<int>();
                    message = c.Prompt;
                    for (string at = c.Id; at != null && looks.TryGetValue(at, out HashSet<int> own); parent.TryGetValue(at, out at)) held.UnionWith(own);
                }
                return held;
            }

            /// <summary>What a load does to the task's conversation (lieutenant.task-with-the-save): taken back to the last answer the save holds, as my lieutenant's own.</summary>
            private void Loads()
            {
                if (!Answered("taken back by a load")) return;
                var fake = Claude.Fake;
                Claude.Fake = null;
                try
                {
                    var b = new Bench(this);
                    b.C.ClaudePath = Stub(b);
                    b.Start();
                    Look At(double hours, int n, string kind = "news") { b.Hours = hours; return b.New(n, kind); }
                    void Load(string id, double at, params (string, double)[] before) { b.Load = id; b.LoadedAt = at; b.History = new[] { ((string)null, 90.0) }.Concat(before).ToArray(); }
                    string Lines(string message) => string.Join("\n", (message ?? "").Replace("\r", "").Split('\n').Select(Kind).Where(l => l.Length > 0));
                    Look k1 = At(100, 1, "begin"), k2 = At(200, 2), k3 = At(300, 3), k4 = At(400, 4);
                    foreach (Look k in new[] { k1, k2, k3, k4 }) { b.Hours = k.At; b.Ask(k); }
                    HashSet<int> four = Holds(b, k4, out _);
                    Check(four != null && new[] { k1, k2, k3, k4 }.All(k => four.Contains(k.Serial)), "lieutenant.task-own-talk: the fourth look of a task has the three before it in its conversation (" + (four == null ? "never asked" : four.Count + " looks") + ")");
                    Holds(b, k3, out string usual);
                    usual = Lines(usual);

                    // with: what the save holds and the conversation has to; without: what came after it, or in a game I left
                    void Expect(string what, Look k, Look[] with, Look[] without, bool? told)
                    {
                        JsonObject a = b.TaskOnDisk(k.N) != null ? b.Take(k.N) : b.Ask(k);
                        HashSet<int> held = Holds(b, k, out string message);
                        string Hour(Look o) => o.At.ToString("0.#", CultureInfo.InvariantCulture);
                        string trouble = a == null || Yes(a["failed"]) || held == null ? "no answer: " + Show(a) : with.FirstOrDefault(o => !held.Contains(o.Serial)) is Look lost ? "the look of hour " + Hour(lost) + ", which the save holds, is gone"
                            : without.FirstOrDefault(o => held.Contains(o.Serial)) is Look left ? "the look of hour " + Hour(left) + ", which the save doesn't hold, is still in it" : null;
                        Check(trouble == null, "lieutenant.task-with-the-save: " + what + " (" + (trouble ?? (with.Length == 0 ? "nothing of before" : "it holds the looks of hours " + string.Join(", ", with.Select(Hour)))) + ")");
                        if (told == null || message == null) return;
                        int more = Lines(message).Split('\n').Except(usual.Split('\n')).Count();
                        Check(told.Value == more > 0, "lieutenant.task-with-the-save: ... " + (told.Value ? "and its message tells it of the load" : "and its message is an ordinary one again") + " (" + more + " lines an ordinary one doesn't have)");
                    }
                    Load("L2", 250, ("L1", 250));
                    Look k5 = At(255, 3);
                    Expect("a save of hour 250 loaded at hour 400 takes the conversation back to the answer of hour 200", k5, new[] { k1, k2 }, new[] { k3, k4 }, true);
                    Look k6 = At(265, 4);
                    Expect("it goes on from there", k6, new[] { k1, k2, k5 }, new[] { k3, k4 }, false);
                    Load("L3", 262, ("L1", 250), ("L2", 262));
                    Look k7 = At(263, 4);
                    Expect("a save made in the game that was itself loaded", k7, new[] { k1, k2, k5 }, new[] { k3, k4, k6 }, true);
                    // two loads in a row, with no look between them; then two with one between
                    Load("L4", 150, ("L1", 150));
                    Load("L5", 210, ("L1", 210));
                    Look k8 = At(211, 3);
                    Expect("two loads in a row, the second save later than the first", k8, new[] { k1, k2 }, new[] { k3, k4, k5, k6, k7 }, true);
                    Load("L6", 150, ("L1", 150));
                    Look k9 = At(151, 2);
                    Expect("and an earlier one after that", k9, new[] { k1 }, new[] { k2, k3, k4, k5, k6, k7, k8 }, true);
                    Load("L7", 205, ("L1", 150), ("L6", 205));
                    Look k10 = At(206, 3);
                    Expect("a save made right after the last answer: all of it stays", k10, new[] { k1, k9 }, new[] { k2, k3, k4, k5, k6, k7, k8 }, true);
                    Load("L8", 208, ("L1", 150), ("L6", 205), ("L7", 208));
                    Look k11 = At(212, 4);
                    Expect("and again", k11, new[] { k1, k9, k10 }, new[] { k8, k7 }, true);
                    // a load while an answer is being written
                    string hold = Path.Combine(b.Dir, "hold.txt");
                    File.WriteAllText(hold, "");
                    Look k12 = At(220, 5);
                    b.Put(k12);
                    Until(() => StubCalls(b).Any(c => c.Front && c.Prompt.Contains("x" + k12.Serial + "xword")));
                    Load("L9", 210, ("L1", 150), ("L6", 205), ("L7", 208), ("L8", 210));
                    Look k13 = At(211, 4);
                    b.Put(k13);
                    Thread.Sleep(300);
                    File.Delete(hold);
                    Until(() => b.TaskOnDisk(4) != null);
                    Expect("a load while an answer is being written: neither that look nor its answer is in it", k13, new[] { k1, k9, k10 }, new[] { k11, k12, k8 }, true);
                    Thread.Sleep(200);
                    b.Take(5);
                    // a call that never ends, and a new look after it: the game no longer waits for the first, so it is stopped
                    File.WriteAllText(Path.Combine(b.Dir, "hold-one.txt"), "");
                    Look endless = At(213, 5);
                    b.Put(endless);
                    Until(() => Directory.GetFiles(b.Dir, "held-*.txt").Length > 0);
                    Look after = At(214, 6, "again");
                    JsonObject freed = b.Ask(after);
                    Check(freed != null && !Yes(freed["failed"]), "contract 4: a call the game no longer waits for is stopped: the look written after it is answered though the first never ends (" + Show(freed) + ")");
                    foreach (string f in Directory.GetFiles(b.Dir, "held-*.txt")) File.Delete(f);
                    b.Take(5);
                    // the war room started anew, and a save of the game I had left long before: later by its hour, but none of what came since happened in it
                    b.Kill();
                    b.Start();
                    Load("L10", 380, ("L1", 380));
                    Look k14 = At(381, 4);
                    Expect("a save of a game I had left, later by its hour than anything since, with the war room started anew: nothing of the other game is in it", k14, new[] { k1 }, new[] { k5, k6, k7, k8, k9, k10, k11, k12, k13, endless, after }, null);
                    // older than the conversation
                    Load("L11", 50);
                    b.History = new[] { ((string)null, 50.0) };
                    Look k15 = At(51, 1);
                    Look[] all = { k1, k2, k3, k4, k5, k6, k7, k8, k9, k10, k11, k12, k13, k14, endless, after };
                    Expect("a save older than the conversation begins a new one, though nothing calls it a new task", k15, new Look[0], all, null);
                    Holds(b, k15, out string full);
                    Check(Lost(b, k15, full) == null, "lieutenant.task-gets: ... with a full first look (" + (Lost(b, k15, full) ?? "all of it") + ")");
                    b.Kill();
                }
                finally { Claude.Fake = fake; }
            }

            /// <summary>
            /// Two games out of one save, and then a save of the one I had left, made at a later hour than anything said in the other (contract 4): the conversation goes back to where the two
            /// parted, and nothing the other game handed over is shown. The task's conversation and my lieutenant's own alike.
            /// </summary>
            private void TwoGames()
            {
                foreach (bool front in new[] { true, false })
                {
                    if (front && !Answered("two games out of one")) continue;
                    string whose = front ? "the task's conversation" : "my lieutenant's own conversation";
                    int number = 0;
                    void Load(Bench b, string id, double at, params (string, double)[] before) { b.Load = id; b.LoadedAt = at; b.History = new[] { ((string)null, 90.0) }.Concat(before).ToArray(); }
                    // one look of the task, or words of mine, at that hour; its sign
                    int Say(Bench b, double hours)
                    {
                        b.Hours = hours;
                        if (!front) { b.Tell(++number); return b.Mine; }
                        Look k = b.New(++number);
                        b.Ask(k);
                        return k.Serial;
                    }

                    var fake = Claude.Fake;
                    Claude.Fake = null;
                    try
                    {
                        var b = new Bench(this);
                        b.C.ClaudePath = Stub(b);
                        b.Start();
                        void Expect(string what, int said, int[] with, int[] without)
                        {
                            HashSet<int> held = Holds(b, front, said, out _);
                            string trouble = held == null ? "it was never asked" : with.Any(s => !held.Contains(s)) ? "what both games had is gone" : without.Any(s => held.Contains(s)) ? "it holds what was said in the other game" : null;
                            Check(trouble == null, "contract 4: " + whose + ": " + what + " (" + (trouble ?? "so it is") + ")");
                        }
                        Load(b, "L1", 90);
                        int a1 = Say(b, 100), a2 = Say(b, 200), a3 = Say(b, 300);
                        Load(b, "L2", 250, ("L1", 250));
                        int b1 = Say(b, 255), b2 = Say(b, 265);
                        Expect("a game loaded from hour 250 goes on from there", b2, new[] { a1, a2, b1 }, new[] { a3 });
                        Load(b, "L3", 380, ("L1", 380));
                        int c1 = Say(b, 381), c2 = Say(b, 390);
                        Expect("then a save of the first game, of hour 380: it goes back to where the two parted", c1, new[] { a1, a2 }, new[] { b1, b2 });
                        Expect("and goes on from there", c2, new[] { a1, a2, c1 }, new[] { b1, b2 });
                        Load(b, "L4", 262, ("L1", 250), ("L2", 262));
                        int d1 = Say(b, 400);
                        Expect("and back to the second game: nothing of the first since then", d1, new[] { a1, a2 }, new[] { a3, b2, c1, c2 });
                        b.Kill();
                    }
                    finally { Claude.Fake = fake; }

                    // what the other game handed over: both begin with the same save, before a word was said
                    var h = new Bench(this) { TaskTokens = 900_000, MyTokens = 900_000 };
                    h.Start();
                    string PromptOf(int serial) => h.Of(front, serial).FirstOrDefault()?.Prompt ?? "";
                    string SessionOf(int serial) => h.Of(front, serial).FirstOrDefault()?.Session;
                    string Handed = "x[0-9]+xhanded1z";
                    Load(h, "L2", 93, ("L1", 93));
                    int e1 = Say(h, 100), e2 = Say(h, 110), e3 = Say(h, 120);
                    bool handed = h.Of(front).Any(c => c.Handover) && Regex.IsMatch(PromptOf(e3), Handed);
                    Check(handed, "contract 4: " + whose + ": grown long, it is handed over, and the next one begins with that (" + (handed ? "so it is" : "it wasn't") + ")");
                    Load(h, "L3", 380, ("L1", 380));
                    int f1 = Say(h, 381);
                    string old = Regex.IsMatch(PromptOf(f1), Handed) ? "it begins with what the other game handed over" : Sign.Matches(PromptOf(f1)).Any(m => m.Groups[3].Value != "0" && int.Parse(m.Groups[3].Value) != f1) ? "it holds words of the other game"
                        : SessionOf(f1) == SessionOf(e3) ? "it goes on in the other game's session" : PromptOf(f1).Length == 0 ? "it was never asked" : null;
                    Check(old == null, "contract 4: " + whose + ": a later save of a game in which nothing was said yet: what the other game handed over isn't shown (" + (old ?? "nothing of it") + ")");
                    h.Kill();

                    // and what this game itself handed over is
                    h = new Bench(this) { TaskTokens = 900_000, MyTokens = 900_000 };
                    h.Start();
                    Load(h, "L1", 90);
                    int g1 = Say(h, 100), g2 = Say(h, 110), g3 = Say(h, 120);
                    Load(h, "L2", 115, ("L1", 115));
                    int g4 = Say(h, 116);
                    bool knows = Regex.IsMatch(PromptOf(g4), Handed) || SessionOf(g4) != null && SessionOf(g4) == SessionOf(g2), later = Sign.Matches(PromptOf(g4)).Any(m => int.Parse(m.Groups[3].Value) == g3) || SessionOf(g4) == SessionOf(g3);
                    Check(knows && !later, "contract 4: " + whose + ": a save made after its own game handed over knows what was handed over, or still has it, and nothing said since (" + (!knows ? "it knows nothing of it" : later ? "it holds what was said after the save" : "so it is") + ")");
                    h.Kill();
                }
            }

            // ---------- half and odd files ----------

            private void OddFiles()
            {
                if (!Answered("odd files")) return;
                Bench b = new Bench(this).Start();
                int n = 0;
                string file = Path.Combine(b.Front, "chat.json");
                b.Ask(b.New(++n, "begin"));
                var wrong = new List<string>();
                foreach (double part in new[] { 0.0, 0.02, 0.3, 0.6, 0.9, 0.999 })
                {
                    Look k = b.New(++n, news: 30);
                    string text = k.Chat.ToJsonString();
                    Disk.Write(file, text.Substring(0, (int)(text.Length * part)));
                    Thread.Sleep(400);
                    int early = b.Of(true, k.Serial).Count;
                    JsonObject a = b.Ask(k);
                    string trouble = early > 0 ? "asked with half of it" : NotEcho(a, true, b, k.Serial) ?? Lost(b, k, b.PromptOf(k)) ?? (b.Of(true, k.Serial).Count != 1 ? b.Of(true, k.Serial).Count + " calls" : null);
                    if (trouble != null) wrong.Add("the first " + (int)(part * 100) + "%: " + trouble);
                }
                Check(wrong.Count == 0, "contract 4: a chat.json found half written is let be, and answered once when it is whole (" + (wrong.Count == 0 ? "six times" : string.Join("; ", wrong)) + ")");

                // the game holds the file for a moment
                Look held = b.New(++n);
                PutWhole(file, held.Chat.ToJsonString());
                FileStream hold = null;
                Disk.Try(() => hold = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None));
                using (hold) { b.Tell(1); Thread.Sleep(300); }
                bool came = Until(() => b.TaskOnDisk(held.N) != null);
                Check(came && NotEcho(b.Take(held.N), true, b, held.Serial) == null && b.MineOnDisk(1) != null, "contract 4: a chat.json the game holds for a moment is answered when it lets go, and I am answered meanwhile");

                // things that are no look at all
                foreach (string odd in new[] { "null", "[]", "\"a word\"", "{}", "{\"number\": null}", "{\"number\": \"seven\"}", "{\"number\": 900, \"card\": \"no card\", \"news\": 5, \"words\": {\"a\": [null]}, \"lords\": true}", "{\"number\": [1], \"campaign\": 7}", "\u0000\u0000\u0000" })
                {
                    Disk.Write(file, odd);
                    Thread.Sleep(300);
                }
                b.Load = "L2";   // whatever number it took from these, a load begins anew
                Look after = b.New(++n);
                JsonObject last = b.Ask(after);
                JsonObject mine = b.Tell(2);
                Check(NotEcho(last, true, b, after.Serial) == null, "contract 4: files that are no look (null, a list, no number, nothing but holes) don't end the task's conversation: the next look is answered (" + (NotEcho(last, true, b, after.Serial) ?? "it is") + ")");
                Check(b.NotMine(mine) == null, "lieutenant.task-own-talk: ... nor mine (" + Show(mine) + ")");
                b.Kill();
            }

            // ---------- "task" in my lieutenant's answer ----------

            private void LieutenantsAnswer()
            {
                foreach (bool continuous in new[] { true, false })
                {
                    string mode = continuous ? "" : ", with memory = written";
                    Bench b = new Bench(this, continuous).Start();
                    int n = 0;
                    string deep = string.Concat(Enumerable.Repeat("{\"a\": [", 14)) + "1" + string.Concat(Enumerable.Repeat("]}", 14));
                    var rows = new List<(string what, string task)>
                    {
                        ("a card to show", "{\"do\": \"card\", \"card\": {\"name\": \"orc front\", \"goal\": \"hold Moria\", \"hold\": [\"town_R1\"], \"take\": [\"town_MM3\"], \"places\": [], \"lords\": [\"lord_E3_4\"], \"clan_lords\": false, \"pull_back\": 0.75, \"stay\": 3, \"report_days\": 3, \"ends_when\": \"the orcs make peace\"}}"),
                        ("begin", "{\"do\": \"begin\"}"), ("a change", "{\"do\": \"change\", \"card\": {\"stay\": 5}}"), ("taken back", "{\"do\": \"take_back\", \"lords\": \"guard\"}"), ("my yes to its proposals", "{\"do\": \"agree\", \"proposals\": [2, 3]}"), ("my no to one", "{\"do\": \"refuse\", \"proposals\": [1]}"), ("my words for it", "{\"do\": \"tell\", \"words\": \"Şimdi \\\"çekilin\\\", } or { \\\\ no\\nmore\"}"),
                    };
                    if (continuous) rows.AddRange(new[]
                    {
                        ("a do nobody knows and fields nobody knows", "{\"do\": \"dance\", \"card\": {\"name\": \"x\", \"colour\": \"red\", \"hold\": \"town_R1\"}, \"extra\": [1, null, {\"b\": false}], \"Do\": 3}"),
                        ("a word", "\"begin\""), ("a number", "42"), ("yes", "true"), ("no", "false"), ("a list", "[{\"do\": \"begin\"}, {\"do\": \"tell\", \"words\": \"x\"}]"), ("an empty object", "{}"), ("an empty text", "\"\""), ("an empty list", "[]"),
                        ("many levels deep", deep), ("odd numbers", "{\"card\": {\"pull_back\": 0.7500, \"stay\": 3.0, \"a\": 1e21, \"b\": -0.0, \"c\": 12345678901234567890}}"),
                        ("a card in words, with an answer of its own in it", "{\"do\": \"tell\", \"words\": \"{\\\"say\\\": \\\"no\\\", \\\"orders\\\": []}\", \"say\": \"mine\", \"orders\": [1]}"),
                        ("very long words", "{\"do\": \"tell\", \"words\": \"" + new string('w', 200_000) + "\"}"), ("signs of the web and beyond", "{\"do\": \"tell\", \"words\": \"<b>&amp; '+' \\u0001 \\ud83d\\udee1 \\u2028\"}")
                    });
                    var wrong = new List<string>();
                    foreach ((string what, string task) in rows)
                    {
                        string said = "{\"say\": \"As you say.\", \"task\": " + task + ", \"propose\": [{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_1\"}], \"detail\": \"More.\"}";
                        JsonObject a = b.Tell(++n, c => Says(said));
                        string trouble = a == null ? "no answer" : !Carried(JsonNode.Parse(task), a["task"]) ? "is " + Show(a["task"]) : Text(a["say"]) != "As you say." || Count(a["propose"]) != 1 || Text(a["detail"]) != "More." || Yes(a["failed"]) ? "the rest of the answer changed: " + Show(a) : null;
                        if (trouble != null) wrong.Add(what + ": " + trouble);
                    }
                    Check(wrong.Count == 0, "contract 4: the answer my lieutenant's room writes for the game carries \"task\" as he wrote it" + mode + " (" + (wrong.Count == 0 ? rows.Count + " kinds of it" : string.Join("; ", wrong.Take(5))) + ")");
                    foreach ((string what, string said) in new[] { ("leaves it out", "{\"say\": \"Nothing of the sort.\"}"), ("writes null", "{\"say\": \"Nothing of the sort.\", \"task\": null}") })
                    {
                        JsonObject a = b.Tell(++n, c => Says(said));
                        Check(a != null && a["task"] == null && Text(a["say"]) == "Nothing of the sort.", "contract 4: when he " + what + ", there is none" + mode + " (" + Show(a) + ")");
                    }
                    // an answer that couldn't be read begins no task
                    const string whole = "{\"say\": \"It begins.\", \"task\": {\"do\": \"begin\"}, \"orders\": [{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_1\"}]}";
                    foreach ((string what, Func<Call, CallResult> r) in new (string, Func<Call, CallResult>)[]
                    {
                        ("was cut off", c => Says(whole.Substring(0, whole.Length - 20))), ("has orders without a lord", c => Says("{\"say\": \"It begins.\", \"task\": {\"do\": \"begin\"}, \"orders\": [{\"do\": \"defend\"}]}")),
                        ("came from a call that failed", c => new CallResult { Error = "the call took over 240 s and was stopped", Text = whole, Raw = "" })
                    })
                    {
                        JsonObject a = b.Tell(++n, r);
                        Check(a != null && a["task"] == null && Yes(a["failed"]), "contract 4: an answer of his that " + what + " begins no task" + mode + " (" + Show(a) + ")");
                    }
                    // a message from his watches, and words from a battle: the game judges what may come of them
                    JsonObject watch = b.Tell(++n, c => Says(whole), with: (JsonObject)JsonNode.Parse("{\"kind\": \"watch\", \"watch_news\": [\"lord_1 is attacked\"]}"));
                    Check(Same(watch?["task"], JsonNode.Parse("{\"do\": \"begin\"}")), "contract 4: ... also in an answer to his watches: what may come of it is the game's to judge" + mode + " (" + Show(watch) + ")");
                    // what he is told of the task: the lines of "front" in his own chat.json, in every kind of message
                    foreach ((string what, string kind) in new[] { ("my words", "{}"), ("his watches", "{\"kind\": \"watch\", \"watch_news\": [\"lord_1 is attacked\"]}") })
                    {
                        var with = (JsonObject)JsonNode.Parse(kind);
                        string first = SignOf(false, b.Tag, 0, "told", ++n), second = SignOf(false, b.Tag, 0, "told", 1000 + n);
                        with["front"] = new JsonArray("Nanduhirion holds, " + first, "It asks whether it may storm, " + second);
                        b.Tell(n, null, "", with);
                        string heard = b.Of(false).LastOrDefault()?.Prompt ?? "";
                        Check(heard.Contains(first) && heard.Contains(second), "contract 3: what my lieutenant is told of the task (\"front\" in his chat.json) is in his message, with " + what + mode + " (" + (heard.Contains(first) && heard.Contains(second) ? "both lines" : "it isn't") + ")");
                    }
                    JsonObject lastly = b.Tell(++n);
                    Check(b.NotMine(lastly) == null, "lieutenant.task-own-talk: after all of these he answers me as ever" + mode + " (" + Show(lastly) + ")");
                    b.Kill();
                }
            }

            // ---------- without warroom-front.md ----------

            private void NoInstructions()
            {
                if (!Answered("without its instructions")) return;
                const string begins = "{\"say\": \"It begins.\", \"task\": {\"do\": \"begin\", \"card\": {\"name\": \"Nanduhirion\", \"hold\": [\"town_R1\"], \"lords\": [\"lord_1\"]}}}";
                // the same words of mine and the same answer, with the file there: every line my lieutenant hears then
                List<string> Heard(bool continuous)
                {
                    Bench b = new Bench(this, continuous).Start();
                    b.Tell(1, c => Says(begins), " Take it over.");
                    b.Tell(2, more: " Has it begun?");
                    b.Tell(3);
                    b.Kill();
                    return b.Of(false).SelectMany(c => c.Prompt.Replace("\r", "").Split('\n')).Select(Kind).Distinct().ToList();
                }
                foreach (bool continuous in new[] { true, false })
                {
                    string mode = continuous ? "" : ", with memory = written";
                    Bench b = new Bench(this, continuous, instructions: false).Start();
                    JsonObject one = b.Tell(1, c => Says(begins), " Take it over.");
                    Look k = b.New(1, "begin");
                    b.Put(k);
                    Thread.Sleep(600);
                    JsonObject two = b.Tell(2, more: " Has it begun?");
                    int nextWords = b.Of(false).LastOrDefault()?.Serial ?? 0;
                    string twoWrong = b.NotMine(two);
                    Until(() => b.TaskOnDisk(1) != null, 6000);
                    JsonObject a = b.TaskOnDisk(1);
                    JsonObject three = b.Tell(3);
                    Check(Nothing(one?["task"]) || Text((one["task"] as JsonObject)?["do"]) != "begin" && (one["task"] as JsonObject)?["card"] == null, "contract 4: without warroom-front.md \"begin\" is left out of my lieutenant's answer" + mode + " (" + Show(one?["task"]) + ")");
                    JsonObject shown = b.Tell(4, c => Says(begins.Replace("\"begin\"", "\"card\""))), back = b.Tell(5, c => Says("{\"say\": \"Taken back.\", \"task\": {\"do\": \"take_back\", \"lords\": \"guard\"}}"));
                    Check(shown != null && (Nothing(shown["task"]) || Text((shown["task"] as JsonObject)?["do"]) != "card" && (shown["task"] as JsonObject)?["card"] == null), "contract 4: ... and so is \"card\"" + mode + " (" + Show(shown?["task"]) + ")");
                    Check(back != null && Same(back["task"], JsonNode.Parse("{\"do\": \"take_back\", \"lords\": \"guard\"}")), "contract 4: ... but a task that runs can still be taken back" + mode + " (" + Show(back?["task"]) + ")");
                    Check(a != null && Yes(a["failed"]), "contract 4: the task that asks all the same gets an answer, that it failed, and doesn't wait in vain" + mode + " (" + Show(a) + ")");
                    Check(a == null || Bench.WrongMarks(a, k) == null, "contract 3: the failed answer without the instructions carries its campaign and load too" + mode + " (" + (Bench.WrongMarks(a, k) ?? "it does") + ")");
                    Check(b.Of(true).Count == 0 && (a == null || NotFailed(a) == null || Yes(a["ended"]) && Count(a["orders"]) == 0), "contract 4: without warroom-front.md no task begins: Claude isn't asked, no order comes" + mode + " (" + b.Of(true).Count + " calls; " + Show(a) + ")");
                    // he hears something he wouldn't with the file there, and it has to do with a file or instructions that aren't there
                    List<string> with = Heard(continuous);
                    var reason = new Regex(@"warroom-front|instruction|\bfile\b|missing|install|set ?up", RegexOptions.IgnoreCase);
                    string told = b.Of(false, nextWords).SelectMany(c => c.Prompt.Replace("\r", "").Split('\n')).Where(l => !with.Contains(Kind(l))).FirstOrDefault(l => reason.IsMatch(l));
                    Check(told != null, "contract 4: ... and my lieutenant is told why in his next message" + mode + " (" + (told != null ? Cut(told) : "it has nothing of it; the task's answer is " + Show(a)) + ")");
                    Check(one != null && !Yes(one["failed"]) && twoWrong == null && three != null && !Yes(three["failed"]),
                          "contract 4: ... while his own conversation with me goes on (" + Show(one) + ", " + Show(two) + ", " + Show(three) + ")");
                    if (Directory.Exists(Path.Combine(b.Front, "orders"))) b.Take(1);
                    b.PutInstructions();
                    Look later = b.New(2, "begin");
                    JsonObject now = b.Ask(later);
                    Check(NotEcho(now, true, b, later.Serial) == null, "contract 4: once the file is there, a task can begin (" + (NotEcho(now, true, b, later.Serial) ?? "it does") + ")" + mode);
                    b.Kill();
                }
            }

            // ---------- the same model and effort ----------

            private void SameModel()
            {
                if (!Answered("the same model")) return;
                var fake = Claude.Fake;
                Claude.Fake = null;
                try
                {
                    foreach (bool continuous in new[] { true, false })
                    {
                        string mode = continuous ? " (one conversation)" : " (a fresh call each time)";
                        Bench b = new Bench(this, continuous);
                        string exe = Stub(b);
                        File.WriteAllText(Path.Combine(b.Dir, "agent.txt"), "kind = lieutenant\r\n");
                        void Settings(string one, string other, string effort, string otherEffort, int cap)
                        {
                            // the settings as they stand in warroom.txt; what the running war room has in its hands stays as it is
                            var file = new Config
                            {
                                AgentDir = b.Dir, Channel = "warroom", LogDir = b.Logs, RouteTool = false, MemoryMode = continuous ? "continuous" : "written", ClaudePath = exe, ContinuousModel = one, Model = other, ContinuousEffort = effort,
                                Effort = otherEffort, ContinuousThinkingCap = cap, ThinkingCap = cap + 111, UrgentEffort = "max", CouncilEffort = "max", StoryEffort = "max", StoryModel = "haiku-story"
                            };
                            file.Save();
                        }
                        int n = 0;
                        (string mine, string hers) Both()
                        {
                            n++;
                            b.Tell(n);
                            b.Ask(b.New(n));
                            List<StubCall> calls = StubCalls(b);
                            return (calls.LastOrDefault(c => !c.Front)?.Line, calls.LastOrDefault(c => c.Front)?.Line);
                        }
                        string SystemOf(string line) => StubCall.SystemIn(line);
                        string Setting(string line) => line == null ? "never called" : string.Join(", ", Regex.Match(line, "--model (\\S+)").Groups[1].Value, Regex.Match(line, "--effort (\\S+)").Groups[1].Value, "thinking " + Regex.Match(line, "CAP=([^;]*);").Groups[1].Value);

                        Settings("opus-one[1m]", "opus-fresh", "medium", "low", 4321);
                        b.C = Config.Load(b.Dir);
                        b.Start();
                        (string mine, string hers) = Both();
                        Check(hers != null && Setting(mine) == Setting(hers), "lieutenant.task-model: the task's conversation runs on my lieutenant's model with the same effort and the same thinking" + mode + " (his: " + Setting(mine) + "; the task's: " + Setting(hers) + ")");
                        Check(Setting(mine).StartsWith(continuous ? "opus-one[1m], medium" : "opus-fresh, low", StringComparison.Ordinal), "lieutenant.task-model: ... which are those warroom.txt names" + mode + " (" + Setting(mine) + ")");
                        Check(hers != null && SystemOf(hers).Contains("- **defend** (at: a place)") && mine != null && SystemOf(mine).Contains("- **defend** (at: a place)"), "contract 4: both have the list of orders there are (tools.txt)" + mode);
                        Check(hers != null && !SystemOf(hers).Contains("MYINSTRUCTIONS") && mine != null && !SystemOf(mine).Contains("TASKINSTRUCTIONS"), "contract 4: the task has the instructions of warroom-front.md and my lieutenant his own" + mode);
                        // warroom.txt changed while it runs: it is read once, when the war room starts, for both alike
                        Settings("sonnet-two[1m]", "sonnet-fresh", "xhigh", "high", 9876);
                        (mine, hers) = Both();
                        Check(hers != null && Setting(mine) == Setting(hers) && Setting(hers).StartsWith(continuous ? "opus-one[1m], medium" : "opus-fresh, low", StringComparison.Ordinal), "lieutenant.task-model: warroom.txt changed while the war room runs changes neither of the two until the next start" + mode + " (his: " + Setting(mine) + "; the task's: " + Setting(hers) + ")");
                        // the task's instructions changed while it runs: read for every call, so its next one has the new ones, or is told what is new in them
                        File.AppendAllText(Path.Combine(b.Dir, "warroom-front.md"), "\n## A new rule\n\nNEWRULE88: never march at night.\n");
                        Look ruled = b.New(++n);
                        b.Ask(ruled);
                        StubCall told = StubCalls(b).LastOrDefault(c => c.Front);
                        Check(told != null && (told.System + told.Prompt).Contains("NEWRULE88"), "contract 4: warroom-front.md changed while the war room runs: the task's next call knows it" + mode + " (" + (told == null ? "never called" : told.System.Contains("NEWRULE88") ? "in its instructions" : told.Prompt.Contains("NEWRULE88") ? "told in the message" : "nothing of it") + ")");
                        b.Kill();
                        b.C = Config.Load(b.Dir);
                        b.Start();
                        (mine, hers) = Both();
                        Check(hers != null && Setting(mine) == Setting(hers) && Setting(hers).StartsWith(continuous ? "sonnet-two[1m], xhigh" : "sonnet-fresh, high", StringComparison.Ordinal), "lieutenant.task-model: ... and the new ones once it was started anew" + mode + " (his: " + Setting(mine) + "; the task's: " + Setting(hers) + ")");
                        b.Kill();
                        Until(() => b.Running.IsCompleted, 10_000);
                    }
                }
                finally { Claude.Fake = fake; }
            }

            // ---------- the instructions: held against facts, not against wording ----------

            private void Instructions()
            {
                string file = TemplatePath("lieutenant-front.template.md");
                Check(File.Exists(file), "contract 4: the task's instructions are agent/lieutenant-front.template.md (" + file + ")");
                if (File.Exists(file))
                {
                    string text = File.ReadAllText(file).Replace("\r", "");
                    // each fact: patterns that must all be met within one section (## ...) of it, in any order
                    void Fact(string what, params string[] all) => Check(Within(text, all, out string best), what + " (" + (best == null ? "said" : "not found: no part of it has all of this; the nearest lacks " + best) + ")");
                    const string fight = @"\b(attack|storm|assault|battle|siege|besieg|fight)", enemies = @"\b(enem(y|ies)|hosts?|relief|relie\w+|reinforce\w*|arm(y|ies))\b", near = @"\b(reach\w*|near\w*|close|arriv\w+|com(e|es|ing)|march\w*|on (its|their|the) way|within)\b";
                    Fact("lieutenant.task-asks-first: before an attack or a storm that by its own reckoning costs more than half of our men it asks me", @"\b(ask|question)", fight, @"\bhalf\b|\b50 ?%", @"\b(los\w+|costs?|men|dead|fall\w*|casualt\w+|troops)\b");
                    Fact("lieutenant.task-asks-first: ... and before one that enemies within reach could still turn", @"\b(ask|question)", fight, enemies + "[^.]{0,160}" + near + "|" + near + "[^.]{0,160}" + enemies, @"\b(turn|tip|chang|undo|overturn|revers|swing|spoil|decid|los|win|break|save|reliev|upset)");
                    Fact("lieutenant.task-report-says: a report's first line, \"say\", says how the front stands", Field("say"), @"\b(first|one|single|short)\b[^.\n]{0,30}\b(lines?|sentences?|words?)\b|\bin a (line|sentence|word)\b", @"\b(stands?|goes|going|fares|doing|state|standing|situation|how it is|how things)\b");
                    Fact("lieutenant.task-report-says: then why, what it did, what that costs, what comes next and what it needs from me", @"\bwhy\b|\breasons?\b|\bbecause\b", @"\b(did|do|done|gave|given|ordered|orders)\b", @"\b(costs?|los\w+|price|paid)\b", @"\b(next|then|will do|going to)\b", @"\b(needs?|wants?|requires?)\b");
                    Fact("contract 3: \"say\" is null, or left out, when there is nothing to report", "(" + Field("say") + @")[^\n]{0,240}\b(null|empty|leave|left|nothing|omit)|\b(null|empty|leave|nothing|omit)[^\n]{0,240}(" + Field("say") + ")");
                    Fact("lieutenant.task-report-true: it says of an order that it runs only when the game says so", @"\border", @"\b(game|report|receipts?|news|messages?|look|what became)\b", @"\b(only|never|not|n't|until|unless|before)\b", @"\b(runs?|running|under way|begun|began|begins?|started|starts?|storms?|storming|besieg\w+|in force|carried out)\b");
                    Fact("lieutenant.task-report-true: ... and names one that was given and hasn't begun as that", @"\b(given|give|gave|ordered|sent)\b", @"\b(not|hasn't|haven't|isn't|never|yet|still|waits?|waiting|before)\b[^\n]{0,60}\b(begun|began|begins?|started|starts?|moved|under way|running|runs?|carried out|clock)\b|\b(waits?|waiting)\b");
                    const string never = @"\b(never|not|no|none|nothing|don't|can't|mustn't|cannot|nor|without|outside|leave|only)\b", offers = @"\bpropos";
                    foreach ((string thing, string pattern) in new[]
                    {
                        ("my gold", @"\b(gold|purse|money|denars)\b"), ("my grain", @"\b(grain|food|supplies)\b"), ("garrisons", @"\bgarrison"), ("buildings", @"\bbuild"), ("wages", @"\b(wages?|pay)\b"), ("plans", @"\b(plans?|projects?|templates?)\b"),
                        ("lords called into my army", @"\b(my|your|his|their|ruler'?s?|player'?s?)\b[^.\n]{0,20}\b(army|party)\b|my_army"), ("another realm", @"\b(another|other|others|foreign|any) (realms?|kingdoms?)\b|\bdiploma\w+|\btreat(y|ies)\b|\bpeace\b")
                    })
                        Fact("lieutenant.task-never: a task never touches " + thing + "; what it thinks right there it proposes", pattern, never, offers);
                    Fact("lieutenant.task-alone: inside its card it gives orders without asking me", @"\borders?\b", @"\bcard\b", @"\bwithout\b|\b(don't|do not|not|needn't|no)( need)?( to)? (ask|wait|yes)|\b(by yourself|on your own|of your own|your own|yours|you decide|you run|at once|by itself)\b");
                    Fact("contract 4: one order for several lords is written once, with \"each\"", Field("each"), @"\blords?\b");
                    foreach (string field in new[] { "say", "detail", "orders", "propose", "ask", "ended" }) Check(Regex.IsMatch(text, Field(field)), "contract 3: its instructions name the answer's field \"" + field + "\"");
                    // the same facts close together: far apart in a section their words can stand for something else (found by planted mistakes)
                    void Near(string what, int letters, params string[] all) => Check(Close(text, letters, all), what + " (" + (Close(text, letters, all) ? "said" : "not found close together") + ")");
                    Near("lieutenant.task-asks-first: that question goes to me, in \"ask\"", 500, @"\bhalf\b|\b50 ?%", fight, "\"ask\"");
                    Near("lieutenant.task-report-says: why, what it did, what it cost, what comes next and what it needs, in one breath", 320, @"\bwhy\b", @"\b(did|done)\b", @"\b(cost|costs|lost|losses)\b", @"\bnext\b", @"\bneeds?\b");
                    Near("contract 3: the answer is shown with all its fields", 900, "\"say\"", "\"detail\"", "\"orders\"", "\"propose\"", "\"ask\"", "\"ended\"\\s*:");
                }
                string sys = File.Exists(TemplatePath("lieutenant-system.template.md")) ? File.ReadAllText(TemplatePath("lieutenant-system.template.md")).Replace("\r", "") : "", over = File.Exists(TemplatePath("lieutenant-continuous.template.md")) ? File.ReadAllText(TemplatePath("lieutenant-continuous.template.md")).Replace("\r", "") : "";
                string his = Room.Overlay(sys, over);
                void His(string what, params string[] all) => Check(Within(his, all, out string best), what + " (" + (best == null ? "said" : "not found: no part of it has all of this; the nearest lacks " + best) + ")");
                His("contract 4: my lieutenant's own instructions say how \"task\" is written: card, begin, change, take_back, tell", Field("task"), @"\bcard\b", Field("begin"), Field("change"), @"\btake_back\b", Field("tell"));
                Check(Regex.IsMatch(his, "\"task\"\\s*:"), "contract 4: ... with the field itself, \"task\":, as he has to write it");
                Check(his.Split('\n').SelectMany(l => Regex.Split(l, @"(?<=[.:;])\s+")).Any(x => new[] { @"\b(begin|begins|starts?)\b", @"\bonly\b|\bnever\b|\buntil\b|\bnot\b|n't\b", @"\byes\b|\bagree\w*", @"\bcard\b|\bread\b|\bseen\b" }.All(p => Regex.IsMatch(x, p, RegexOptions.IgnoreCase))), "lieutenant.task-begins: ... and in one sentence that it begins only on my yes to a card I could read");
                foreach (string field in new[] { "name", "goal", "hold", "take", "places", "lords", "clan_lords", "pull_back", "stay", "report_days", "ends_when" }) His("contract 1: ... and the card's field \"" + field + "\"", Field("task"), Field(field));
                His("lieutenant.task-asked: ... and when to show a card: when I ask him to take over a front or a piece of work", @"\bcard\b", @"\b(fronts?|pieces? of work|tasks?)\b", @"\b(take|takes|taken|taking|hand|hands|handed|handing|give|gives|given|control|run|runs|look after|manage)\b", @"\b(show|shows|shown|offer|offers|write|put|propose|lay|draw)\b");
                His("lieutenant.task-begins: ... and that a task begins only when I have agreed to the card I could read", @"\bcard\b", @"\b(begin|begins|begun|starts?)\b", @"\b(yes|agree|agrees|agreed|consent|approve|approves|confirm|confirms|say so|word)\b", @"\b(only|never|until|not before|unless|without|waits?|first)\b");
                His("contract 3: ... and how my yes and my no to what the task proposed are written: agree and refuse, with the numbers", Field("agree"), Field("refuse"), Field("proposals"));
                His("contract 3: ... and what becomes of its lords when I take it back: guard, keep or free", @"\btake_back\b", @"\bguard\b", @"\bkeep\b", @"\bfree\b");
                string scripts = null;
                for (DirectoryInfo d = new DirectoryInfo(AppContext.BaseDirectory); d != null && scripts == null; d = d.Parent) if (Directory.Exists(Path.Combine(d.FullName, "scripts"))) scripts = Path.Combine(d.FullName, "scripts");
                string puts = scripts == null ? null : Directory.GetFiles(scripts, "*.ps1").FirstOrDefault(f => File.ReadAllText(f) is string t && t.Contains("lieutenant-front.template.md") && t.Contains("warroom-front.md"));
                Check(puts != null, "contract 4: one of the scripts puts these instructions into my lieutenant's folder, as warroom-front.md (" + (scripts == null ? "no scripts found" : puts == null ? "none names both files; setup-agent.ps1 does it for his others" : Path.GetFileName(puts)) + ")");
            }

            /// <summary>Do all of these stand within so many letters of each other somewhere?</summary>
            private static bool Close(string text, int letters, params string[] all)
            {
                for (int at = 0; at < text.Length; at += 20)
                {
                    string part = text.Substring(at, Math.Min(letters, text.Length - at));
                    if (all.All(p => Regex.IsMatch(part, p, RegexOptions.IgnoreCase))) return true;
                }
                return false;
            }

            /// <summary>The name of a field as instructions write it: in quotes, in backticks, in bold, or with its colon.</summary>
            private static string Field(string name) => "\"" + name + "\"|`" + name + "`|\\*\\*" + name + "\\*\\*|\\b" + name + ":";

            /// <summary>Is there one part of it (a section from "## " to the next, or some 2,500 letters running) that has all of these, in any order and wording? missing: what the nearest one lacks.</summary>
            private static bool Within(string text, string[] all, out string missing)
            {
                missing = "all of it";
                int least = int.MaxValue;
                foreach (string part in Regex.Split(text, @"(?m)^(?=## )").Concat(Enumerable.Range(0, text.Length / 800 + 1).Select(i => text.Substring(i * 800, Math.Min(2500, text.Length - i * 800)))))
                {
                    List<string> gone = all.Where(p => !Regex.IsMatch(part, p, RegexOptions.IgnoreCase)).ToList();
                    if (gone.Count == 0) { missing = null; return true; }
                    if (gone.Count < least) { least = gone.Count; missing = string.Join(" and ", gone); }
                }
                return false;
            }

            // ---------- without a task ----------

            /// <summary>
            /// How my lieutenant's messages, answers, instructions and files read before there were tasks (commit 837a4fa9, module 0.43.0, war room 0.35.0): four signs for every line, in order, for the conversation of
            /// PlainWords. When a change of his messages is meant, "WarRoom selftest front record" prints them anew.
            /// </summary>
            private const string AsBefore =
                "0F42DE7CC2BEE3B044C0E3B0DBB97D4CB4F5E3B041ECE685E3B0C39AE3B0CE1136FCE3B086D58748E3B09FD1DC87E3B047F7FD88E3B0FD2002C4E3B0CF8BC4760F4230D78D3BE3B0AC88242CCD5264D5"
                + "1501E3B045B46A55E3B0DECCC643E3B06BBB35B4E3B070921501767AE3B0291436FCE3B00EF3E3B03011E3B056E2E3B0074C29A0E3B0F94048B3E3B06EAC664E0F4230D71D31E3B01E4DE3B079EC36FC"
                + "E3B00EF3E3B03EE1A750E3B03302E3B0E058ED02E3B0F3CAEAFBE3B09F9655F8E3B09D0844EA91E0D8940F4230D71D31E3B0C39AE3B0291436FCE3B00EF3E3B03011E3B0AE2FE3B06944E3B09D952B7B"
                + "2D240F42D12D0F4230D71D31E3B0C39AE3B0291436FCE3B00EF3E3B03011E3B09039E3B06944E3B0AFC5A2860F4230D71D31E3B0C39AE3B0291436FCE3B00EF3E3B03011E3B09039E3B06944E3B0AFC5"
                + "A2860F4230D71D31E3B0C39AE3B0291436FCE3B00EF3E3B03011E3B09039E3B06944E3B0AFC5A2860F427758E3B030D71D31E3B03765A31FE3B0C39AE3B0291436FCE3B00EF3E3B03011E3B0117CE3B0"
                + "6944E3B0E1AF8AE01056021F0C4C0C659D8E38300D3D36C3AF54CD9028D8EF54623D27200D3DF39928D867E9D10B38FF021F7A4F5C8D86F9483122220D3D36C3AF54CD9028D8EF549BC6AA6B0D3D1AC5"
                + "28D8EF547B8D0D3DBFA0857E28D8EF54E7FB0D3D3B4650D128D867E9D10BFD22021F013C0C65A0B3D10B47BB021FE5F50C652BC4D10B719A021F17EC0C65D16C6313D10B65C5021F95710C659B1FD10B"
                + "933506867D3C2A9FF165EA85AEF925AC51EAE3B0EEA7E3B02B10E3B0765FE3B0E3A3E3B093D7E3B0EDBEE3B038D089012CF19AE796C6AA5B6646E107CE308D04CCD87F0F9F3FF0AF3D71E9D06A2B02F1"
                + "B4330F42DBB97D4CB4F5E3B041ECE685E3B0C39AE3B0CE1136FCE3B086D58748E3B09FD1DC87E3B047F7FD88E3B0FD2002C4E3B0CF8BC4760F42DBB97D4CB4F52D0F9DABE3B041ECE6858D3BE3B0AC88"
                + "242CCD5264D51501E3B045B46A55E3B0DECCC643E3B06BBB35B4E3B070921501767AE3B0CE1136FCE3B086D58748E3B09FD1DC87E3B047F7A750E3B0FD2002C429A0E3B0F94048B3E3B06EAC664E0F42"
                + "DBB97D4CB4F5E3B041ECE6858D3BE3B01E4DE3B0CE1136FCE3B086D58748E3B09FD1DC87E3B047F7A750E3B0FD2002C429A0E3B0E058ED02E3B0F3CAEAFBE3B09F9655F8E3B09D0844EA91E0D8940F42"
                + "DBB97D4CB4F5E3B041ECE6858D3BE3B0C39AE3B0CE1136FCE3B086D58748E3B09FD1DC87E3B047F7A750E3B0FD2002C429A0E3B09D952B7B2D240F426C6484BB7B11E3B0972A0F42DBB97D4CB4F5E3B0"
                + "41ECE6858D3BE3B0C39AE3B0CE1136FCE3B086D58748E3B09FD1DC87E3B047F7A750E3B0FD2002C429A0E3B0AFC5A2860F42DBB97D4CB4F5E3B041ECE6858D3BE3B03765A31FE3B0C39AE3B0CE1136FC"
                + "E3B086D58748E3B09FD1DC87E3B047F7A750E3B0FD2002C429A0E3B0E1AF8AE01056021F0C4C0C659D8E38300D3D36C3AF54CD9028D8EF54623D27200D3DF39928D867E9D10B38FF021F7A4F5C8D86F9"
                + "483122220D3D36C3AF54CD9028D8EF549BC6AA6B0D3D1AC528D8EF547B8D0D3DBFA0857E28D8EF54E7FB0D3D3B4650D128D867E9D10BFD22021F013C0C65A0B3D10B47BB021FE5F50C652BC4D10B719A"
                + "021F17EC0C65D16C6313D10B65C5021F95710C659B1FD10B933506867D3C2A9FF165EA85AEF925AC51EAE3B0EEA7E3B02B10E3B03837E3B0E3A3E3B093D7E3B0EDBEE3B038D089012CF19AE7E107CE30"
                + "8D04CCD87F0F9F3FF0AF3D71E9D06A2B02F1B433";

            /// <summary>One conversation with my lieutenant as he had them all along, with everything in it that a message can bring; no task, nor a word of one. Every line of what was sent, written and kept.</summary>
            private List<string> PlainWords(bool continuous, Action<Bench> prepared, out string trouble)
            {
                var b = new Bench(this, continuous, instructions: false, plain: true);
                prepared?.Invoke(b);
                string report = "SITUATION AT Summer 4, 1089, 09:00 (refreshed every in-game hour)\n\nYOUR RULER\nHe is at Torndal.\n\nYOUR ORDERS IN FORCE\n- Bolg defends Moria.\n\nYOUR LORDS AND ARMIES\n- Bolg [lord_1], 212 men\n\nRECENT HISTORY\n- Summer 3: a battle.\n";
                File.WriteAllText(Path.Combine(b.Channel, "report.txt"), report);
                File.WriteAllText(Path.Combine(b.Channel, "receipts.log"), "09:00:00  poke #-1, chat-0.json order 1 (lord_1 defend): APPLIED. Bolg defends Moria.\n");
                const string order = "{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_1\"}";
                b.Start();
                string wrong = null;
                int n = 0, calls = 0;
                void Say(string with, params CallResult[] results)
                {
                    var chat = new JsonObject
                    {
                        ["number"] = ++n, ["said"] = "Word " + n, ["earlier"] = new JsonArray(), ["hours"] = 100 + n, ["loaded_at"] = 90, ["date"] = "Summer 4, 1089, 09:00", ["campaign"] = "camp", ["realm"] = "player", ["load_id"] = "L1",
                        ["history"] = new JsonArray("- Summer 3 · Ruler: hold.", "  You: we hold."), ["history_total"] = 2, ["orders_waiting"] = 0, ["answers_waiting"] = 0, ["kind"] = "words", ["pending"] = null
                    };
                    foreach (KeyValuePair<string, JsonNode> kv in (JsonObject)JsonNode.Parse(with)) chat[kv.Key] = kv.Value?.DeepClone();
                    int at = 0;
                    b.Plan[(false, 0)] = c => results[Math.Min(at++, results.Length - 1)];
                    PutWhole(Path.Combine(b.Channel, "chat.json"), chat.ToJsonString());
                    int number = n;
                    if (!Until(() => b.MineOnDisk(number) != null)) wrong ??= "no answer to message #" + number;
                    calls += at;
                }
                Say("{}", Says("{\"say\": \"We hold.\", \"propose\": [" + order + "], \"detail\": \"More.\", \"watch\": [{\"name\": \"w\"}]}"));
                File.AppendAllText(Path.Combine(b.Channel, "receipts.log"), "09:10:00  poke #-1, chat-1.json order 1 (lord_1 defend): APPLIED. Bolg defends Moria.\n");
                File.WriteAllText(Path.Combine(b.Channel, "report.txt"), report.Replace("212 men", "188 men").Replace("- Summer 3: a battle.", "- Summer 3: a battle.\n- Summer 4: another."));
                Say("{\"pending\": {\"chat\": 1, \"say\": \"We hold.\", \"orders\": [" + order + "]}, \"notes\": [\"The ruler closed the window.\"], \"letters\": [\"Rohan: ride with us.\"], \"ruler_gold\": 12345, \"earlier\": [\"Well?\"], \"party_ai\": \"Bolg: off\"}",
                    Says("{\"say\": \"Given.\", \"carry_out\": true, \"orders\": [" + order + "], \"tools\": [{\"name\": \"t\"}], \"diplomacy\": [{\"act\": \"propose_peace\", \"with\": \"gondor\"}], \"letters\": [{\"to\": \"rohan\", \"text\": \"We come.\"}], \"drop\": false}"));
                Say("{\"kind\": \"watch\", \"said\": \"\", \"watch_news\": [\"w: lord_1 is attacked\"], \"watches\": \"YOUR WATCHES\\n- w: when lord_1 is attacked\", \"refused\": [\"lord_1 defend town_1: he is a prisoner\"]}", Says("{\"say\": \"Bolg is attacked.\"}"));
                Say("{\"in_battle\": true}", Says("not a word of JSON"), Says("{\"say\": \"Read at last.\"}"));
                Say("{}", new CallResult { Error = "Claude Code reported an error: overloaded", Reported = true, Raw = "" });
                Say("{\"load_id\": \"L2\", \"loaded_at\": 106, \"not_in_save\": {\"save\": \"A\", \"orders\": 2}}", Says("{\"say\": \"After the load.\"}"));
                b.Kill();
                Until(() => b.Running.IsCompleted, 20_000);
                trouble = wrong;
                var lines = new List<string>();
                void Add(string head, string text) { lines.Add("== " + head); lines.AddRange((text ?? "nothing").Replace("\r", "").TrimEnd('\n').Split('\n')); }
                foreach (Call c in b.Of(false)) Add("sent", c.Prompt);
                for (int i = 1; i <= n; i++) Add("orders\\chat-" + i + ".json", Room.ReadShared(Path.Combine(b.Channel, "orders", "chat-" + i + ".json")));
                Add("memory\\camp\\chat.jsonl", Room.ReadShared(Path.Combine(b.Dir, "memory", "camp", "chat.jsonl")));
                foreach (string s in Directory.GetFiles(b.Logs, "system-*.md").Select(f => Room.ReadShared(f) ?? "").Where(t => !t.Contains("TASKINSTRUCTIONS")).OrderBy(t => t, StringComparer.Ordinal)) Add("instructions", s);
                Add("files", string.Join("\n", Directory.GetFiles(b.Dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(b.Dir, f)).Where(f => !f.StartsWith("logs\\", StringComparison.Ordinal) && !IsATasks(f))
                    .Select(f => Regex.Replace(f, "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", "(id)")).Distinct().OrderBy(f => f, StringComparer.Ordinal)));
                string stray = b.Of(true).Count > 0 ? b.Of(true).Count + " calls for a task there isn't" : null;
                trouble ??= stray;
                return lines;
            }

            /// <summary>What a check itself put there.</summary>
            private static bool IsATasks(string file) => file == "warroom-front.md";

            private static string Four(string line) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(line))).Substring(0, 4);

            private void Record()
            {
                List<string> lines = PlainWords(true, null, out string trouble).Concat(PlainWords(false, null, out string other)).ToList();
                Console.WriteLine("AS BEFORE " + (trouble ?? other ?? "") + ": " + string.Concat(lines.Select(Four)));
                foreach (string l in lines) Console.WriteLine("    | " + l);
            }

            private void WithoutATask()
            {
                List<string> before = Enumerable.Range(0, AsBefore.Length / 4).Select(i => AsBefore.Substring(4 * i, 4)).ToList();
                List<string> first = null;
                foreach ((string how, Action<Bench> prepared) in new (string, Action<Bench>)[]
                {
                    ("no trace of tasks in his folder", null),
                    ("the task's instructions in his folder", b => b.PutInstructions()),
                    ("a task long ended, its last look answered", b =>
                    {
                        b.PutInstructions();
                        Directory.CreateDirectory(Path.Combine(b.Front, "orders", "done"));
                        Look k = b.New(7);
                        File.WriteAllText(Path.Combine(b.Front, "orders", "done", "chat-7.json"), "{\"chat\": 7, \"say\": \"It is over.\", \"ended\": \"the goal is reached\"}");
                        b.Put(k);
                        File.SetLastWriteTimeUtc(Path.Combine(b.Front, "chat.json"), DateTime.UtcNow.AddMinutes(-3));
                        File.SetLastWriteTimeUtc(Path.Combine(b.Front, "orders", "done", "chat-7.json"), DateTime.UtcNow.AddMinutes(-2));
                    })
                })
                {
                    bool ended = how.StartsWith("a task", StringComparison.Ordinal);
                    List<string> lines = PlainWords(true, prepared, out string trouble).Concat(PlainWords(false, prepared, out string other)).Where(l => !ended || !Regex.IsMatch(l, @"^(warroom\\front\\|memory-front\\)")).ToList();
                    Check(trouble == null && other == null, "lieutenant.task-alone: without a task he answers as he did (" + how + "): " + (trouble ?? other ?? "every message"));
                    if (first == null)
                    {
                        int at = 0;
                        while (at < before.Count && at < lines.Count && Four(lines[at]) == before[at]) at++;
                        bool same = at == before.Count && at == lines.Count;
                        Check(same, "lieutenant.task-alone: outside of a task nothing changes: his messages, answers, instructions and files are what they were before there were tasks: " + (same ? "line for line, " + lines.Count + " of them" : "line " + (at + 1) + " of " + before.Count + " reads otherwise, after \""
                              + Cut(lines.Take(at).LastOrDefault(l => l.StartsWith("== ", StringComparison.Ordinal))) + "\": \"" + (at < lines.Count ? Cut(lines[at]) : "(nothing more)") + "\". If another change of his messages is meant by it, record them anew (AsBefore)"));
                    }
                    if (first != null) Check(first.SequenceEqual(lines), "lieutenant.task-alone: ... and the same as with no trace of tasks in his folder (" + how + "): " + (first.SequenceEqual(lines) ? "line for line" : FirstOther(string.Join("\n", first), string.Join("\n", lines))));
                    first ??= lines;
                }
            }

            // ---------- by chance ----------

            /// <summary>
            /// Some five hundred and fifty looks and messages by chance (seed 1230), in six war rooms at once, my lieutenant's conversation and the task's going on side by side in each: lists of all sizes and
            /// kinds, my words, loads and other campaigns in between, answers good, wrapped, cut off, empty, doubled or none, quick and slow. For each it is worked out here what the game has to find.
            /// </summary>
            private void Chance()
            {
                if (!Answered("by chance")) return;
                const int rooms = 6, looks = 55, words = 36;
                var wrong = new ConcurrentDictionary<string, ConcurrentQueue<string>>();
                void Wrong(string what, string detail) => wrong.GetOrAdd(what, _ => new ConcurrentQueue<string>()).Enqueue(detail);
                int done = 0, mine = 0, calls = 0;
                var tasks = new List<Task>();
                var benches = new List<Bench>();
                for (int r = 0; r < rooms; r++)
                {
                    var b = new Bench(this, continuous: r % 3 != 2) { TaskTokens = r == 1 ? 900_000 : 1000 };
                    benches.Add(b);
                    b.Start();
                    int seed = 1230 + r;
                    tasks.Add(Task.Factory.StartNew(() =>
                    {
                        var rnd = new Random(seed);
                        int n = 0;
                        for (int i = 0; i < looks && _vain < 12; i++)
                        {
                            // a load now and then, back to an earlier look or the same; another campaign; a war room started anew is a check of its own
                            int roll = rnd.Next(100);
                            if (roll < 6) { b.Load = "L" + seed + "-" + i; b.LoadedAt = b.Hours; n = Math.Max(0, n - rnd.Next(0, 6)); }
                            else if (roll < 10) { b.Campaign = "camp" + rnd.Next(4); b.Load = "C" + seed + "-" + i; b.LoadedAt = b.Hours; n = 0; }
                            b.Hours += rnd.Next(1, 30);
                            int Size() => rnd.Next(5) switch { 0 => 0, 1 => 1, 2 => rnd.Next(2, 15), 3 => rnd.Next(2, 60), _ => rnd.Next(100) < 8 ? rnd.Next(500, 2500) : rnd.Next(3, 9) };
                            Look k = b.New(++n, new[] { "begin", "news", "danger", "quiet", "words", "again" }[rnd.Next(6)], Size(), Size(), Size(), Size(), Size(), Size(), (Shape)rnd.Next(3), rnd.Next(2) == 0, rnd.Next(31), Size());
                            string odd = OddText(rnd);
                            k.Words.Add(odd);
                            ((JsonArray)k.Chat["words"]).Add((JsonNode)odd);
                            var answers = new List<(string text, JsonObject reads, JsonObject orElse, CallResult error)>();
                            for (int t = 0; t < 4; t++) answers.Add(OneAnswer(rnd, t == 0 ? rnd.Next(100) : rnd.Next(60)));
                            int wait = rnd.Next(3) == 0 ? rnd.Next(1, 150) : 0;
                            JsonObject a = b.Ask(k, c =>
                            {
                                if (wait > 0) Thread.Sleep(wait);
                                (string text, _, _, CallResult error) = answers[Math.Min(c.Nth, 4) - 1];
                                return error != null ? new CallResult { Error = error.Error, Died = error.Died, Reported = error.Reported, Stalled = error.Stalled, Raw = "" } : Says(text);
                            });
                            string at = b.Tag + "/" + i + " (#" + n + ")";
                            List<Call> asked = b.Of(true, k.Serial);
                            Interlocked.Add(ref calls, asked.Count);
                            Interlocked.Increment(ref done);
                            if (a == null) { Wrong("answer", at + ": no answer"); continue; }
                            (string lastText, JsonObject reads, JsonObject orElse, _) = answers[Math.Min(Math.Max(asked.Count, 1), 4) - 1];
                            string trouble = reads == null ? NotFailed(a) : Differs(reads, a);
                            if (trouble != null && orElse != null && (Differs(orElse, a) == null || NotFailed(a) == null)) trouble = null;
                            if (trouble != null) Wrong("answer", at + ": " + trouble + "; the task wrote " + Cut(lastText, 120));
                            if (!(a["chat"] is JsonValue v && v.TryGetValue(out int num) && num == n)) Wrong("answer", at + ": its number is " + Show(a["chat"]));
                            if (answers[0].reads != null && answers[0].orElse == null && asked.Count != 1) Wrong("answer", at + ": a good answer, and yet " + asked.Count + " calls");
                            string lost = Lost(b, k, asked.FirstOrDefault()?.Prompt);
                            if (lost != null) Wrong("look", at + ": " + lost);
                            if (WordsLost(k, asked.FirstOrDefault()?.Prompt) is string word) Wrong("look", at + ": my words are missing: " + word);
                            if (asked.Count > 0 && !SaysTask(asked[0].First)) Wrong("look", at + ": its first line is \"" + Cut(asked[0].First, 80) + "\"");
                        }
                    }, TaskCreationOptions.LongRunning));
                    tasks.Add(Task.Factory.StartNew(() =>
                    {
                        var rnd = new Random(seed + 500);
                        for (int i = 1; i <= words && _vain < 12; i++)
                        {
                            JsonNode task = rnd.Next(3) == 0 ? null : OddNode(rnd, 3);
                            var said = new JsonObject { ["say"] = OddText(rnd) + "." };
                            if (task != null) said["task"] = task.DeepClone();
                            int wait = rnd.Next(3) == 0 ? rnd.Next(1, 150) : 0;
                            int n = i;
                            JsonObject a = b.Tell(n, c => { if (wait > 0) Thread.Sleep(wait); return Says(said); });
                            Interlocked.Increment(ref mine);
                            if (a == null || !Same(a["say"], said["say"]) || !Carried(task, a["task"])) Wrong("mine", b.Tag + "/" + i + ": wrote " + Show(said) + ", the game got " + Show(a));
                            Thread.Sleep(rnd.Next(40));
                        }
                    }, TaskCreationOptions.LongRunning));
                }
                Task.WaitAll(tasks.ToArray());
                string First(string what) => wrong.TryGetValue(what, out ConcurrentQueue<string> q) ? q.Count + " wrong: " + string.Join("; ", q.Take(3)) : null;
                Check(done == rooms * looks && First("answer") == null, "contract 3 and 4: by chance: every look is answered once under its number, with what the task wrote or as failed (" + done + " looks, " + calls + " calls; " + (First("answer") ?? "all right") + ")");
                Check(benches.All(x => x.Unmarked.IsEmpty), "contract 3: by chance: every answer carries the campaign and the load of its look (" + (benches.SelectMany(x => x.Unmarked).FirstOrDefault() ?? "all " + done) + ")");
                Check(First("look") == null, "lieutenant.task-gets: by chance: each look has everything of its chat.json, my words as I typed them and its first line (" + (First("look") ?? "all " + done) + ")");
                Check(mine == rooms * words && First("mine") == null, "contract 4: by chance: every message of mine is answered beside it, with \"task\" as my lieutenant wrote it (" + mine + " messages; " + (First("mine") ?? "all right") + ")");
                string mixed = benches.Select(x => Mixed(x) is string t ? x.Tag + ": " + t : null).FirstOrDefault(t => t != null);
                Check(mixed == null, "lieutenant.task-own-talk: by chance: nothing of one conversation got into the other, in six war rooms (" + (mixed ?? "nothing") + ")");
                string kept = benches.Select(x => CallFolders(x) is string t ? x.Tag + ": " + t : null).FirstOrDefault(t => t != null);
                Check(kept == null, "lieutenant.task-own-talk: by chance: each call is kept by itself (" + (kept ?? "it is") + ")");
                var strays = benches.SelectMany(x => Directory.Exists(Path.Combine(x.Dir, "memory-front")) ? Directory.GetDirectories(Path.Combine(x.Dir, "memory-front")).Select(Path.GetFileName) : new string[0]).Distinct().Where(d => !Regex.IsMatch(d, "^camp[0-3]?$")).ToList();
                Check(strays.Count == 0, "contract 4: by chance: memory-front has a folder for each campaign and no other (" + (strays.Count == 0 ? "so it is" : string.Join(", ", strays)) + ")");
                foreach (Bench b in benches) b.Kill();
            }

            private static string OddText(Random rnd)
            {
                string[] bits = { "Hold", "the ford", "\"Khazad\"", "{", "}", "\\", "\n", "İzzet", "çekil", "Nazgûl", "100%", "'", "<b>", "🛡", ":", "[1]", "say", "null", ",", "\t", "-", "…" };
                return "w" + rnd.Next(1000) + " " + string.Join(" ", Enumerable.Range(0, rnd.Next(1, 12)).Select(_ => bits[rnd.Next(bits.Length)])) + " e";
            }

            private static JsonNode OddNode(Random rnd, int deep)
            {
                switch (rnd.Next(deep > 0 ? 7 : 4))
                {
                    case 0: return JsonValue.Create(OddText(rnd));
                    case 1: return JsonValue.Create(rnd.Next(-1000, 1000));
                    case 2: return JsonValue.Create(rnd.Next(2) == 0);
                    case 3: return JsonValue.Create(Math.Round(rnd.NextDouble() * 10, 3));
                    case 4: return new JsonArray(Enumerable.Range(0, rnd.Next(4)).Select(_ => OddNode(rnd, deep - 1)).ToArray());
                    default:
                        var o = new JsonObject();
                        foreach (string k in new[] { "do", "card", "lords", "words", "hold", "say", "x y", "" }.Where(_ => rnd.Next(3) == 0)) o[k] = OddNode(rnd, deep - 1);
                        return o;
                }
            }

            /// <summary>
            /// One answer of a task by chance: its text; what it reads as (null: it can't be read); what else may stand there (the other of two answers, or none); or the call's error.
            /// </summary>
            private static (string text, JsonObject reads, JsonObject orElse, CallResult error) OneAnswer(Random rnd, int kind)
            {
                JsonObject Order() => new JsonObject { ["do"] = new[] { "defend", "besiege", "raid", "gather" }[rnd.Next(4)], ["lord"] = "lord_" + rnd.Next(99), ["at"] = "town_" + rnd.Next(99), ["why"] = OddText(rnd), ["pull_back"] = Math.Round(rnd.NextDouble(), 2) };
                JsonObject Make()
                {
                    var o = new JsonObject { ["say"] = rnd.Next(4) == 0 ? null : JsonValue.Create(OddText(rnd)), ["orders"] = new JsonArray(Enumerable.Range(0, rnd.Next(5)).Select(_ => (JsonNode)Order()).ToArray()) };
                    if (rnd.Next(3) == 0) o["propose"] = new JsonArray(Enumerable.Range(0, rnd.Next(3)).Select(_ => (JsonNode)Order()).ToArray());
                    if (rnd.Next(3) == 0) o["detail"] = OddText(rnd);
                    if (rnd.Next(4) == 0) o["ask"] = OddText(rnd);
                    if (rnd.Next(12) == 0) o["ended"] = OddText(rnd);
                    return o;
                }
                JsonObject one = Make();
                string text = one.ToJsonString(rnd.Next(2) == 0 ? Plain : new JsonSerializerOptions { WriteIndented = true });
                if (kind < 55) return (text, one, null, null);
                if (kind < 63) return ("```json\n" + text + "\n```", one, null, null);
                if (kind < 71) return ("My answer:\n" + text + "\nSo be it.", one, null, null);
                if (kind < 76) { JsonObject two = Make(); return (text + "\n" + two.ToJsonString(Plain), two, one, null); }
                if (kind < 84) return (text.Substring(0, rnd.Next(1, text.Length - 1)), null, null, null);
                if (kind < 88) return (rnd.Next(2) == 0 ? "" : "I would hold.", null, null, null);
                return (null, null, null, rnd.Next(4) switch
                {
                    0 => new CallResult { Error = "no answer: boom", Died = true }, 1 => new CallResult { Error = "stalled: nothing came for 45 s", Stalled = true },
                    2 => new CallResult { Error = "Claude Code reported an error: You've hit your session limit", Reported = true }, _ => new CallResult { Error = "the call took over 240 s and was stopped" }
                });
            }
        }
    }
}
