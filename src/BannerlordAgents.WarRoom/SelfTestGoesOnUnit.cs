using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// No fault ends an agent's program (memory.goes-on), and an answer in which the same part stands twice is asked for once more (memory.part-twice). Written from the two entries alone. A realm's war
        /// room is run as it runs beside the game, in one long conversation and without one; it gets answers nobody should write, calls that end in an error of ours, and files with rubbish in them. After each
        /// the next message must be answered by the same program.
        /// </summary>
        private static class GoesOnUnit
        {
            public static void Run(string root)
            {
                string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
                int oldReview = Room.ReviewWaitMs, oldPause = Room.RetryPauseMs, oldRead = Room.ReadAgainMs;
                TimeSpan oldBriefing = Room.BriefingWait, oldFresh = Room.FreshWait;
                bool? oldGame = Room.GameRunningForTest;
                string data = Path.Combine(root, "goes-on-data");
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
                Room.RootOverride = data;
                PastTalk.ProjectsRoot = Path.Combine(root, "goes-on-projects");
                Room.ReviewWaitMs = 100;
                Room.RetryPauseMs = 0;
                Room.ReadAgainMs = 300;
                Room.BriefingWait = Room.FreshWait = TimeSpan.FromMilliseconds(100);
                Room.GameRunningForTest = true;
                try
                {
                    foreach (Action<string> t in new Action<string>[] { PartTwice, OddAnswers, FaultsOfOurs, RubbishInFiles, PaidAndLost })
                        try { t(root); }
                        catch (Exception e) { Check(false, "memory.goes-on: " + t.Method.Name + " ran to its end (" + e.GetType().Name + ": " + e.Message + ")"); }
                }
                finally
                {
                    Claude.Fake = null;
                    Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                    Room.RootOverride = oldRoot;
                    PastTalk.ProjectsRoot = oldProjects;
                    Room.ReviewWaitMs = oldReview;
                    Room.RetryPauseMs = oldPause;
                    Room.ReadAgainMs = oldRead;
                    Room.BriefingWait = oldBriefing;
                    Room.FreshWait = oldFresh;
                    Room.GameRunningForTest = oldGame;
                }
            }

            /// <summary>A realm's war room that runs in the background, with what it is asked and what it says of it.</summary>
            private sealed class GoesOn : IDisposable
            {
                public readonly RefusedRealm B;
                public readonly Task Run;
                private readonly CancellationTokenSource _stop = new CancellationTokenSource();
                private int _n;

                public GoesOn(string root, string name, bool continuous)
                {
                    B = new RefusedRealm(root, name + (continuous ? "" : "-older"), continuous);
                    if (!continuous) B.C.Council = false;
                    Run = Task.Run(() => continuous ? B.Room.RunContinuous(_stop.Token) : B.Room.Run(_stop.Token));
                }

                public int Next() { _n++; B.Poke(_n, 1000 + _n); return _n; }
                public bool On => !Run.IsCompleted;
                /// <summary>The line of the log on what became of this message: how many orders, or that and why it got none.</summary>
                public string Said(int n) => LogOf(B.Logs).Split('\n').LastOrDefault(l => Regex.IsMatch(l, "#" + n + @"\b.*(\d+ orders?\b|no answer|not answered|could not|couldn't|fault|error|exception|went wrong)", RegexOptions.IgnoreCase))?.Trim();
                public bool Over(int n, int ms = 20_000) => Until(() => Said(n) != null, Run, ms);
                public bool Given(int n) => JsonOf(B.Orders("poke-" + n + ".json")) != null;
                /// <summary>A message with a sound answer: the same program answers it.</summary>
                public bool Sound(out int n) { B.Reply = null; n = Next(); int m = n; return Until(() => Given(m), Run) && On; }
                public void Dispose() => StopRoom(_stop, Run);
            }

            private const string LekHolds = "{\"lord\": \"lord_lek\", \"do\": \"hold\"}";

            private static void PartTwice(string root)
            {
                foreach (bool continuous in new[] { true, false })
                {
                    string how = continuous ? "" : ", in the war room that keeps no conversation";
                    using var g = new GoesOn(root, "part-twice", continuous);
                    g.Sound(out _);
                    foreach ((string what, Func<int, string> twice, string part) in new (string, Func<int, string>, string)[]
                    {
                        ("its orders", n => "{\"poke\": " + n + ", \"orders\": [" + LekHolds + "], \"orders\": []}", "orders"),
                        ("an order's \"do\"", n => "{\"poke\": " + n + ", \"orders\": [{\"lord\": \"lord_lek\", \"do\": \"hold\", \"do\": \"free\"}]}", "do"),
                        ("its plan", n => "{\"poke\": " + n + ", \"plan\": \"One.\", \"plan\": \"Two.\", \"orders\": []}", "plan"),
                        ("a word's \"say\"", n => "{\"poke\": " + n + ", \"orders\": [], \"battle_word\": [{\"for\": \"realm\", \"say\": \"Go.\", \"say\": \"Stay.\"}]}", "say")
                    })
                    {
                        // the first answer has it, the second is sound
                        int calls = g.B.Prompts.Count, asks = 0;
                        g.B.Reply = p => asks++ == 0 ? twice(g.B.Now) : null;
                        int n = g.Next();
                        bool given = Until(() => g.Given(n), g.Run);
                        string why = null, again = g.B.Prompts.Count > calls + 1 ? g.B.Prompts[calls + 1] : "";
                        try { why = Room.Extract(twice(n), n, out _); } catch (Exception e) { why = e.GetType().Name; }
                        Check(given && g.On && asks == 2 && !string.IsNullOrEmpty(why), "memory.part-twice: an answer with " + what + " twice is asked for once more, and the second one is given" + how + " (" + asks + " calls, " + (given ? "given" : "not given") + ", " + Ended(g.Run) + ")");
                        Check(why != null && again.Contains(why), "memory.part-twice: and the agent is told what was wrong, " + what + how + " (" + why + " / " + again.Split('\n').FirstOrDefault(l => l.Trim().Length > 0) + ")");
                        JsonObject got = JsonOf(g.B.Orders("poke-" + n + ".json"));
                        Check((got?["orders"] as JsonArray)?.Count == 1 && (string)got["orders"][0]?["do"] == "hold" && (((string)got["plan"] ?? "") + " " + ((string)got["note"] ?? "")).Contains("Plan " + n), "memory.part-twice: nothing of the first one is given, for nobody guesses which of the two counts, " + what + how + " (" + got?.ToJsonString() + ")");
                    }
                    // both answers have it: not answered, and the next message says so
                    string mark = "{\"poke\": {0}, \"orders\": [" + LekHolds + "], \"orders\": [" + LekHolds + "]}";
                    g.B.Reply = p => mark.Replace("{0}", g.B.Now.ToString());
                    int lost = g.Next();
                    bool over = g.Over(lost);
                    string said = g.Said(lost);
                    bool kept = g.Given(lost);
                    bool sound = g.Sound(out int next);
                    string told = g.B.Prompts.LastOrDefault() ?? "";
                    Check(over && !kept && sound, "memory.part-twice: the second answer has it, too: the message counts as not answered, and the next one is" + how + " (" + said + "; then " + (sound ? "answered" : "not answered") + ", " + Ended(g.Run) + ")");
                    if (continuous) Check(told.Contains("#" + lost) && Regex.IsMatch(told, "never reached|got no answer|no answer"), "memory.never-reached: and the agent hears with that one that its answer never reached the game (" + (told.Split('\n').FirstOrDefault(l => l.Contains("#" + lost)) ?? "not a word") + ")");
                }
                // a whole one before it in the same answer is taken
                string both = "{\"poke\": 5, \"orders\": [" + LekHolds + "]}\n\nOr rather:\n\n{\"poke\": 5, \"orders\": [], \"orders\": [" + LekHolds + "]}";
                JsonObject first = null;
                string no = null;
                try { no = Room.Extract(both, 5, out first); } catch (Exception e) { no = e.GetType().Name; }
                Check(no == null && (first?["orders"] as JsonArray)?.Count == 1, "memory.part-twice: a whole answer stands before it in the same text: that one is taken (" + (no ?? first?.ToJsonString()) + ")");
            }

            /// <summary>Whatever it answers: the next message is answered by the same program.</summary>
            private static void OddAnswers(string root)
            {
                string Deep(int n, string open, string shut) => string.Concat(Enumerable.Repeat(open, n)) + string.Concat(Enumerable.Repeat(shut, n));
                var odd = new List<(string what, Func<int, string> text)>
                {
                    ("nothing", n => ""), ("blanks", n => " \n\t "), ("a sentence", n => "I'd rather wait."), ("half an answer", n => "{\"poke\": " + n + ", \"orders\": [{\"lord\": \"lord_l"), ("a bare list", n => "[" + LekHolds + "]"), ("a number", n => "7"), ("null", n => "null"),
                    ("an empty object", n => "{}"), ("another message's number", n => "{\"poke\": 999, \"orders\": []}"), ("no number", n => "{\"orders\": []}"), ("a number that is a word", n => "{\"poke\": \"the last\", \"orders\": []}"), ("a number that is an object", n => "{\"poke\": {\"n\": " + n + "}, \"orders\": []}"),
                    ("a number far too large", n => "{\"poke\": 1e400, \"orders\": []}"), ("a whole number too large for any", n => "{\"poke\": 99999999999999999999, \"orders\": []}"), ("lists a thousand deep", n => "{\"poke\": " + n + ", \"orders\": " + Deep(1000, "[", "]") + "}"),
                    ("objects a hundred deep", n => "{\"poke\": " + n + ", \"orders\": [], \"plan\": " + Deep(100, "{\"a\": ", "").TrimEnd() + "1" + new string('}', 100) + "}"), ("half a letter of two", n => "{\"poke\": " + n + ", \"plan\": \"\\ud83d\", \"orders\": []}"),
                    ("a zero in a text", n => "{\"poke\": " + n + ", \"plan\": \"a\\u0000b\", \"orders\": []}"), ("a comma too many", n => "{\"poke\": " + n + ", \"orders\": [" + LekHolds + ",],}"), ("a comment in it", n => "{\"poke\": " + n + ", /* no */ \"orders\": []}"),
                    ("orders that are a word", n => "{\"poke\": " + n + ", \"orders\": \"none\"}"), ("orders that are null", n => "{\"poke\": " + n + ", \"orders\": null}"), ("an order that is null", n => "{\"poke\": " + n + ", \"orders\": [null, " + LekHolds + "]}"),
                    ("an empty name", n => "{\"poke\": " + n + ", \"\": 1, \"orders\": []}"), ("two answers", n => "{\"poke\": " + n + ", \"orders\": []} {\"poke\": " + n + ", \"orders\": []}")
                };
                // each part of an answer with something of every other kind in it
                foreach (string part in new[] { "plan", "notes", "lessons", "pages", "letters", "diplomacy", "tools", "watch", "battle_word", "review", "review_in", "council", "council_in", "note", "handover", "chronicle", "keep", "done", "story_date", "book" })
                    foreach (string value in new[] { "7", "true", "\"x\"", "{\"a\": {\"b\": [1, null]}}", "[1, null, [\"x\"], {\"id\": 5, \"name\": 5, \"text\": [1]}]", "[{\"id\": null, \"text\": null, \"replace\": 3}]" })
                        odd.Add(("\"" + part + "\": " + value, n => "{\"poke\": " + n + ", \"orders\": [], \"" + part + "\": " + value + "}"));

                foreach (bool continuous in new[] { true, false })
                {
                    string how = continuous ? "" : ", in the war room that keeps no conversation";
                    // the long list of parts goes to the one kind; the other gets every seventh of it
                    (string what, Func<int, string> text)[] all = continuous ? odd.ToArray() : odd.Where((_, i) => i < 25 || i % 7 == 0).ToArray();
                    var silent = new List<string>();
                    string ended = null, stuck = null;
                    int tried = 0;
                    var g = new GoesOn(root, "odd-answers", continuous);
                    try
                    {
                        g.Sound(out _);
                        foreach ((string what, Func<int, string> text) in all)
                        {
                            g.B.Reply = p => text(g.B.Now);
                            int n = g.Next();
                            bool over = g.Over(n, 12_000);
                            tried++;
                            if (!g.On) { ended = what + ": " + Ended(g.Run); break; }
                            if (!over) silent.Add(what);
                            if (!g.Sound(out int next)) { stuck = what + " (" + (g.Said(next) ?? "no word of it") + "; " + Ended(g.Run) + ")"; break; }
                        }
                    }
                    finally { g.Dispose(); }
                    Check(ended == null && stuck == null && tried == all.Length, "memory.goes-on: after " + tried + " of " + all.Length + " odd answers the same program answers the next message" + how + (ended != null ? "; ENDED by " + ended : "") + (stuck != null ? "; not asked again after " + stuck : ""));
                    Check(silent.Count == 0, "memory.goes-on: and the log has a line on each of those messages" + how + (silent.Count == 0 ? "" : " (none on " + silent.Count + ", first: " + silent[0] + ")"));
                }
            }

            /// <summary>The call itself ends in an error nobody has foreseen, or brings something without a text.</summary>
            private static void FaultsOfOurs(string root)
            {
                foreach (bool continuous in new[] { true, false })
                {
                    string how = continuous ? "" : ", in the war room that keeps no conversation";
                    using var g = new GoesOn(root, "faults", continuous);
                    g.Sound(out _);
                    Func<string, string, CallResult> works = Claude.Fake;
                    foreach ((string what, Func<CallResult> brings) in new (string, Func<CallResult>)[]
                    {
                        ("an error in our own code", () => throw new InvalidOperationException("made up")), ("something that isn't there", () => throw new NullReferenceException("made up")), ("a name that is there already", () => throw new ArgumentException("An item with the same key has already been added. Key: orders")),
                        ("a file that is in use", () => throw new IOException("made up")), ("a file that may not be read", () => throw new UnauthorizedAccessException("made up")), ("text that is no JSON", () => throw new System.Text.Json.JsonException("made up")), ("a number out of range", () => throw new OverflowException("made up")),
                        ("nothing at all", () => null), ("an answer without a text", () => new CallResult { Ok = true }), ("neither an answer nor an error", () => new CallResult()), ("an error without a word", () => new CallResult { Error = "" })
                    })
                    {
                        Claude.Fake = (p, s) => brings();
                        int n = g.Next();
                        bool over = g.Over(n, 12_000), on = g.On;
                        string said = g.Said(n);
                        Claude.Fake = works;
                        bool sound = on && g.Sound(out _);
                        Check(on && sound && !g.Given(n), "memory.goes-on: the call brings " + what + ": the message counts as not answered, and the next one is" + how + " (" + Ended(g.Run) + ", " + (sound ? "answered" : "not answered") + ")");
                        Check(over, "memory.goes-on: and the log says what went wrong, " + what + how + " (" + (said ?? "not a word") + ")");
                        if (!on) return;
                    }
                }
            }

            /// <summary>Rubbish in each of the files it reads, and the file as it was again before the next message.</summary>
            private static void RubbishInFiles(string root)
            {
                foreach (bool continuous in new[] { true, false })
                {
                    string how = continuous ? "" : ", in the war room that keeps no conversation";
                    var g = new GoesOn(root, "rubbish", continuous);
                    var bad = new List<string>();
                    int tried = 0;
                    try
                    {
                        g.Sound(out _); g.Sound(out _);
                        string agent = Path.GetDirectoryName(g.B.Channel);
                        string[] files = new[] { "poke.json", "poke.txt", "pokes.log", "receipts.log", "clock.txt", "council.txt", "report.txt", "tools.txt", "watches.json" }.Select(f => Path.Combine(g.B.Channel, f))
                            .Concat(new[] { "state.json", "conversation.json", "pages.json", "notes.md", "snapshots.jsonl" }.Select(g.B.MemoryFile)).Concat(new[] { "warroom-system.md", "warroom.txt" }.Select(f => Path.Combine(agent, f))).ToArray();
                        byte[][] rubbish = { new byte[0], Encoding.UTF8.GetBytes("{\"number\": \"x\", \"hours\": [1], \"number\": {}, \"text\": 7"), Encoding.UTF8.GetBytes("[null, 7, {\"a\": {\"b\": null}}]"), Enumerable.Range(0, 400).Select(i => (byte)(i * 37)).ToArray() };
                        foreach (string file in files)
                            foreach (byte[] r in rubbish)
                            {
                                byte[] was = null;
                                try { was = File.Exists(file) ? File.ReadAllBytes(file) : null; } catch (IOException) { continue; }
                                bool ofTheMessage = Path.GetFileName(file) == "poke.json" || Path.GetFileName(file) == "poke.txt";
                                void Put(byte[] b) { for (int i = 0; i < 50; i++) try { if (b == null) File.Delete(file); else { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllBytes(file, b); } return; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Thread.Sleep(20); } }
                                g.B.Reply = null;
                                if (!ofTheMessage) Put(r);
                                int n = g.Next();
                                if (ofTheMessage) Put(r);
                                g.Over(n, 1_500);
                                tried++;
                                if (!g.On) { bad.Add(Path.GetFileName(file) + ": " + Ended(g.Run)); return; }
                                if (!ofTheMessage) Put(was);
                                if (!g.Sound(out int next)) bad.Add(Path.GetFileName(file) + " with " + r.Length + " bytes of rubbish: #" + next + " isn't answered (" + (g.Said(next) ?? "no word of it") + ")");
                                if (!g.On || bad.Count > 3) return;
                            }
                    }
                    finally
                    {
                        Check(bad.Count == 0 && tried > 50, "memory.goes-on: rubbish in the files it reads, " + tried + " times: the same program goes on, and answers the next message once the file is as it was" + how + (bad.Count == 0 ? "" : " (not with " + string.Join("; ", bad) + ")"));
                        g.Dispose();
                    }
                }
            }

            /// <summary>
            /// Answers that were paid for and then lost to a fault of our own: three in a row, and the agent rests. The fault is put into the memory the war room holds while the call is out, and taken out again.
            /// </summary>
            private static void PaidAndLost(string root)
            {
                using var g = new GoesOn(root, "paid-and-lost", true);
                g.Sound(out _);
                FieldInfo[] held = typeof(Memory).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(f => !f.IsInitOnly && !f.FieldType.IsValueType && f.FieldType != typeof(string) && f.GetValue(g.B.Room.Mem) != null).ToArray();
                object[] was = null;
                Memory broken = g.B.Room.Mem;
                g.B.Meanwhile = p => { if (was != null) return; was = held.Select(f => f.GetValue(broken)).ToArray(); foreach (FieldInfo f in held) f.SetValue(broken, null); };
                int lost = 0;
                var said = new List<string>();
                for (int i = 0; i < 3 && g.On; i++)
                {
                    was = null;
                    int n = g.Next();
                    bool over = g.Over(n, 12_000);
                    if (was != null) for (int k = 0; k < held.Length; k++) held[k].SetValue(broken, was[k]);
                    if (over && !g.Given(n)) lost++;
                    said.Add(g.Said(n) ?? "#" + n + ": no word of it");
                }
                g.B.Meanwhile = null;
                Check(g.On, "memory.goes-on: answers that came and then met a fault of our own don't end the program (" + Ended(g.Run) + ")");
                if (lost < 3) { Console.WriteLine("  passed over: with that fault " + lost + " of three answers were lost, so the rest after three can't be tried (" + string.Join(" / ", said) + ")"); return; }
                Check(!g.B.Room.MayAsk(), "memory.rests: three paid answers in a row were lost to a fault of our own: the agent rests (" + string.Join(" / ", said) + ")");
            }
        }
    }
}
