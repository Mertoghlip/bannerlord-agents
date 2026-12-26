using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.Common;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json.Linq;
using static BattleTests.FirstBattleChecks;

namespace BattleTests
{
    /// <summary>
    /// The battle room's half of battle-stops (ontology/contracts/battle-stops.md, 1 and 3): either room says in stopped.json that no further answer comes in this battle, and my
    /// lieutenant is told the numbers I know my formations by. Written from the contract and the entries alone, without seeing the code; each check begins with the id of the entry it
    /// tests, or with "contract". Claude is a stand-in, so nothing is asked. How the line on my screen reads is the module's half.
    /// </summary>
    internal static class StopChecks
    {
        private const string One = "20260101-100000", Two = "20260101-120000", File_ = "stopped.json";

        internal static void Run(string root)
        {
            In(root);
            string was = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            double grace = Room.OpeningGrace, delay = Room.SessionDelay;
            Room.OpeningGrace = 0.3;
            Room.SessionDelay = 0;
            try
            {
                foreach (string side in new[] { "enemy", "lieutenant" })
                    foreach (Case c in Cases())
                        Program.Part("battle-safety.stop-told: " + c.What + ", " + side, () => Stops(side, c));
                Program.Part("contract: the time and its offset", WithOffset);
                Program.Part("battle-safety.stop-told: no stop", NoStop);
                Program.Part("battle-safety.stop-told: the last call given up", GivenUp);
                Program.Part("contract: a session after the battle", InTheSession);
                foreach (string side in new[] { "enemy", "lieutenant" }) Program.Part("battle-safety.next-battle: " + side, () => NextBattle(side));
                Program.Part("battle-safety.stop-told: the finished program", InTheProgram);
                Program.Part("battle-lieutenant.my-numbers: the table", MyNumbers);
                Program.Part("battle-lieutenant.my-numbers: nobody else's", NobodyElses);
                Program.Part("battle-lieutenant.says-numbers: what is taught", NumbersTaught);
                Program.Part("contract: what goes to the lieutenant", NamesStay);
            }
            finally
            {
                Claude.Fake = null;
                Room.OpeningGrace = grace;
                Room.SessionDelay = delay;
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", was);
            }
        }

        // ---------------------------------------------------------------- what calls bring

        private static CallResult Said(string text = "{\"wake\": 1, \"note\": \"n\", \"say\": \"yes\"}", string news = null) => new CallResult { Ok = true, Text = text, Raw = news, Seconds = 1, LastUuid = Guid.NewGuid().ToString(), LastContext = 5000, Cost = 0.01 };
        /// <summary>A call that brought nothing. Slow, so that it isn't taken for a conversation that can't be carried on.</summary>
        private static CallResult Nothing(string error) => new CallResult { Error = error, Seconds = 60 };

        /// <summary>How full the plan is, as Claude Code reports it with a call.</summary>
        private static string Plan(double used, bool extra = false, string status = "allowed_warning") => new JObject
        {
            ["type"] = "rate_limit_event", ["rate_limit_info"] = new JObject { ["status"] = status, ["rateLimitType"] = "seven_day", ["utilization"] = used, ["isUsingOverage"] = extra }
        }.ToString(Newtonsoft.Json.Formatting.None) + "\n";

        /// <summary>One way to stop: at which wake it happens, whether that call brought an answer too, and what each call brings.</summary>
        private sealed class Case
        {
            public string What, Kind, Settings = "", Holds;
            public int At = 2;
            public bool Answered;
            public Func<int, CallResult> Call;
        }

        private static IEnumerable<Case> Cases()
        {
            CallResult On(int k, int at, CallResult news) => k == at ? news : Said();
            yield return new Case { What = "the plan is used to 91 percent, which comes with an answer", Kind = "plan", Answered = true, Holds = "91|90", Call = k => On(k, 2, Said(news: Plan(0.91))) };
            yield return new Case { What = "the plan is used as far as I set it", Kind = "plan", Settings = "usage_most = 40", Answered = true, Holds = "40", Call = k => On(k, 2, Said(news: Plan(0.4))) };
            yield return new Case { What = "a call would be charged as extra usage", Kind = "limit", Answered = true, Holds = "extra", Call = k => On(k, 2, Said(news: Plan(0.2, true))) };
            yield return new Case { What = "Claude's limit is reached, told instead of an answer", Kind = "limit", Holds = "limit", Call = k => On(k, 2, Nothing("Claude Code reported an error: You've hit your weekly limit · resets Jan 5, 3am (Europe/Berlin)")) };
            yield return new Case { What = "Claude's limit is reached, told as if it were the answer", Kind = "limit", Holds = "limit", Call = k => On(k, 2, Said("You've hit your limit · resets 3am (Europe/Berlin)")) };
            yield return new Case { What = "Claude's limit is reached, reported beside an answer", Kind = "limit", Answered = true, Holds = "limit", Call = k => On(k, 2, Said(news: Plan(1, false, "rejected"))) };
            yield return new Case { What = "Claude Code is signed out", Kind = "sign-in", Holds = "sign", Call = k => On(k, 2, Nothing("Claude Code reported an error: Invalid API key · Please run /login")) };
            yield return new Case { What = "Claude Code is signed out, already as the battle opens", Kind = "sign-in", At = 1, Holds = "sign", Call = k => On(k, 1, Nothing("Claude Code reported an error: Not logged in · Please run /login")) };
            yield return new Case { What = "the last call I allow has brought its answer", Kind = "calls", Settings = "calls_most = 2", Answered = true, Holds = "call", Call = k => Said() };
            yield return new Case { What = "the only call I allow was the opening's", Kind = "calls", Settings = "calls_most = 1", At = 1, Answered = true, Holds = "call", Call = k => Said() };
            yield return new Case { What = "the last call I allow has brought nothing", Kind = "calls", Settings = "calls_most = 2", Holds = "call", Call = k => On(k, 2, Nothing("nothing came for 45 s")) };
            yield return new Case { What = "two calls in a row brought nothing", Kind = "failed", Settings = "fails_most = 2", At = 3, Call = k => k == 1 ? Said() : Nothing("nothing came for 45 s") };
            yield return new Case { What = "two answers in a row can't be read", Kind = "failed", Settings = "fails_most = 2", Call = k => k == 1 ? Said() : Said("I would rather hold the hill.") };
        }

        // ---------------------------------------------------------------- the stop

        private static void Set(Talking t, string more)
        {
            File.WriteAllText(Path.Combine(t.Dir, Settings.FileName), "small_picture = 336\nlarge_picture = 504\n" + more.Replace("; ", "\n") + "\n");
            t.Start();
        }

        private static JObject WakeOf(string side, int n, string kind = null)
        {
            if (side == "lieutenant" && n > 1) return Mine(n, Ground(null));
            JObject w = Wake(n, kind ?? (n == 1 ? "opening" : n == 2 ? "fight" : "event"), n == 1 ? null : Ground(null));
            if (side == "lieutenant") w["war"] = "the war stands well";
            return w;
        }

        private static string Stop(Talking t, string battle = null) => Js.ReadText(Path.Combine(t.Dir, battle ?? t.Battle, File_));
        private static string Field(string file, string name) => Js.Str(Js.Parse(file ?? "")?[name]);
        private static JObject AnswerOf(Talking t, int n) => Js.ReadFile(Path.Combine(t.Folder, "answer-" + n.ToString("000") + ".json"), out _);
        private static DateTime Written(Talking t) => File.GetLastWriteTimeUtc(Path.Combine(t.Folder, File_));

        private static void Stops(string side, Case c)
        {
            string how = c.What + ", " + (side == "enemy" ? "the enemy's agent" : "my lieutenant");
            using var t = new Talking(side);
            if (c.Settings.Length > 0) Set(t, c.Settings);
            int calls = 0;
            t.Brings = m => c.Call(Interlocked.Increment(ref calls));
            Directory.CreateDirectory(t.Folder);
            // the folder tells itself in which order files come into it
            var came = new List<string>();
            using var watch = new FileSystemWatcher(t.Folder) { NotifyFilter = NotifyFilters.FileName };
            void Came(string name) { lock (came) if (!came.Contains(name)) came.Add(name); }
            watch.Created += (s, e) => Came(e.Name);
            watch.Renamed += (s, e) => Came(e.Name);
            watch.EnableRaisingEvents = true;

            for (int n = 1; n < c.At; n++) t.Ask(WakeOf(side, n));
            bool early = Stop(t) != null;
            DateTimeOffset before = DateTimeOffset.Now.AddSeconds(-1.5);
            t.Ask(WakeOf(side, c.At));
            for (int i = 0; i < 40 && Stop(t) == null; i++) { t.Room.Step(); Thread.Sleep(10); }      // no further wake comes, only time
            string file = Stop(t), kind = Field(file, "kind"), why = Field(file, "why"), at = Regex.Match(file ?? "", "\"at\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Value;
            Check(!early && kind == c.Kind, "battle-safety.stop-told: at once, without another wake, stopped.json says \"" + c.Kind + "\", " + how + " (" + (early ? "it was there before" : Short(file)) + ")");
            // in words
            string code = Regex.Match(why ?? "", @"\w+_\w+|\b[a-z]+[A-Z]\w*|[{}\[\]]|\bnull\b|\\u|Exception").Value;
            Check(!string.IsNullOrWhiteSpace(why) && why.Contains(' ') && code.Length == 0 && (c.Holds == null || Regex.IsMatch(why, c.Holds, RegexOptions.IgnoreCase)), "battle-safety.stop-says: and why, in plain words, " + how + " (" + Short(why) + (code.Length > 0 ? "; no plain word: " + code : "") + ")");
            Check(Regex.IsMatch(at, @"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d") && DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTimeOffset when) && when >= before && when <= DateTimeOffset.Now.AddSeconds(1), "contract: with the time of day, " + how + " (" + (at.Length == 0 ? "none" : at) + ")");

            JObject answer = AnswerOf(t, c.At);
            Thread.Sleep(60);
            int a, b;
            lock (came) { a = came.IndexOf("answer-" + c.At.ToString("000") + ".json"); b = came.IndexOf(File_); }
            Check(a >= 0 && b >= 0 && b < a, "contract: it is there before the answer's file, so whoever finds that one finds the stop, too, " + how + " (" + (b < 0 ? "no " + File_ : a < 0 ? "no answer" : a < b ? "answer, then stop" : "stop, then answer") + ")");
            if (c.Answered) Check(Js.Yes(answer?["ok"]) && answer["answer"] is JObject, "battle-safety.last-answer: the answer that came with it is handed over, " + how);
            else Check(answer != null && !Js.Yes(answer["ok"]) && Js.Yes(answer["last"]), "contract: the answer without one says that it is the last, " + how + " (" + Short(answer?.ToString(Newtonsoft.Json.Formatting.None)) + ")");

            // once in a battle, and no further call: neither with the next wakes nor after a new start of the program
            if (file == null) { Check(false, "contract: once in a battle, " + how + " (never)"); return; }
            DateTime first = Written(t);
            int made = calls;
            Thread.Sleep(30);
            t.Ask(WakeOf(side, c.At + 1));
            JObject later = AnswerOf(t, c.At + 1);
            bool again = Written(t) != first;
            t.Start();
            t.Ask(WakeOf(side, c.At + 2));
            Check(!again && Written(t) == first && Stop(t) == file, "contract: once in a battle, " + how + " (" + (again ? "again with the next wake" : Written(t) != first ? "again after a new start" : "once") + ")");
            Check(calls == made && later != null && !Js.Yes(later["ok"]) && Js.Yes(later["last"]), "battle-safety.stop-told: and it is true: no call follows, and the next wake is told that none comes, " + how + " (" + (calls - made) + " calls; " + Short(later?.ToString(Newtonsoft.Json.Formatting.None)) + ")");
        }

        /// <summary>A time without its offset says nothing once the clock is set to another zone; room.json, whose time the contract words the same way, has it.</summary>
        private static void WithOffset()
        {
            foreach (string side in new[] { "enemy", "lieutenant" })
                using (var t = new Talking(side))
                {
                    t.Brings = m => Said(news: Plan(0.95));
                    t.Ask(WakeOf(side, 1));
                    t.Room.Beat();
                    string At(string file) => Regex.Match(file ?? "", "\"at\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Value;
                    string at = At(Stop(t)), room = At(Js.ReadText(Path.Combine(t.Dir, "room.json")));
                    Check(Regex.IsMatch(at, @"[+-]\d\d:\d\d$") && DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset when) && when.Offset == DateTimeOffset.Now.Offset, "contract: the time in stopped.json has its offset, as the one in room.json has, " + side + " (" + (at.Length == 0 ? "none" : at) + "; room.json: " + room + ")");
                }
        }

        private static void NoStop()
        {
            foreach (string side in new[] { "enemy", "lieutenant" })
                using (var t = new Talking(side))
                {
                    Set(t, "fails_most = 3; calls_most = 6; usage_most = 90");
                    int k = 0;
                    // a warning, a call without anything, an unreadable answer, a full answer: none of it ends the battle for it
                    t.Brings = m => { k++; return k == 2 ? Said(news: Plan(0.89)) : k == 3 ? Nothing("nothing came for 45 s") : k == 4 ? Said("no orders here") : Said(news: Plan(0.26)); };
                    for (int n = 1; n <= 4; n++) t.Ask(WakeOf(side, n));
                    Check(k == 5 && Stop(t) == null && Js.Yes(AnswerOf(t, 4)?["ok"]), "battle-safety.stop-told: nothing is said of a stop while answers can still come: at 89 of 90 percent, after two failed calls of three, before the last call (" + k + " calls; " + (Stop(t) ?? "no " + File_) + ")");
                    t.Ask(WakeOf(side, 5));
                    Check(k == 6 && Field(Stop(t), "kind") == "calls", "contract: and with the sixth of six calls it is (" + k + " calls; " + Short(Stop(t)) + ")");
                }
        }

        /// <summary>I write on while my lieutenant's only call is under way: that call is given up, and there is none for my new words.</summary>
        private static void GivenUp()
        {
            using var t = new Talking("lieutenant");
            Set(t, "calls_most = 2");
            using var go = new ManualResetEventSlim(false);
            int k = 0;
            t.Brings = m => { if (Interlocked.Increment(ref k) == 2) go.Wait(6000); return Said(); };
            t.Ask(WakeOf("lieutenant", 1));
            t.Lay(WakeOf("lieutenant", 2));
            for (var sw = Stopwatch.StartNew(); k < 2 && sw.Elapsed.TotalSeconds < 5; Thread.Sleep(10)) t.Room.Step();
            bool under = k == 2 && AnswerOf(t, 2) == null;
            t.Lay(WakeOf("lieutenant", 3));
            for (var sw = Stopwatch.StartNew(); (AnswerOf(t, 3) == null || Stop(t) == null) && sw.Elapsed.TotalSeconds < 4; Thread.Sleep(10)) t.Room.Step();
            string file = Stop(t);
            JObject answer = AnswerOf(t, 3);
            go.Set();
            t.Settle();
            Check(under && Field(file, "kind") == "calls", "battle-safety.stop-told: when my next words overtake the last call I allow, my lieutenant has stopped, and I am told (" + (under ? "" : "the call wasn't under way; ") + Short(file) + ")");
            Check(answer != null && (Js.Yes(answer["ok"]) || Js.Yes(answer["last"])) && k == 2, "contract: my new words are told that no answer comes (" + k + " calls; " + Short(answer?.ToString(Newtonsoft.Json.Formatting.None)) + ")");
            Check(file != null && Stop(t) == file, "contract: and what the call given up still brings changes nothing");
        }

        private static void InTheSession()
        {
            foreach ((string what, Func<CallResult> news) in new (string, Func<CallResult>)[] { ("Claude's limit", () => Nothing("Claude Code reported an error: You've hit your weekly limit · resets Jan 5")), ("the sign-in", () => Nothing("Claude Code reported an error: Please run /login")), ("the plan", () => Said("{\"notes\": \"N\", \"summary\": \"S\"}", Plan(0.95))) })
                using (var t = new Talking("enemy"))
                {
                    int sessions = 0;
                    t.Brings = m => { if (!m.Contains("session after it")) return Said(); sessions++; return news(); };
                    t.Ask(WakeOf("enemy", 1));
                    t.Ask(WakeOf("enemy", 2));
                    t.End("they won");
                    Check(sessions > 0 && Stop(t) == null, "contract: when the session after a battle meets the end of " + what + ", no stopped.json is written (" + sessions + " session calls; " + (Stop(t) ?? "none") + ")");
                    // and that end of the session keeps the next battle from nothing
                    t.Battle = Two;
                    t.Brings = m => Said();
                    t.Ask(WakeOf("enemy", 1));
                    Check(Js.Yes(AnswerOf(t, 1)?["ok"]) && Stop(t) == null && Stop(t, One) == null, "battle-safety.next-battle: the next battle tries a call all the same, after " + what + " ran out in a session");
                }
        }

        private static void NextBattle(string side)
        {
            string whose = side == "enemy" ? "the enemy's agent" : "my lieutenant";
            // what I change counts from the next battle, without a new start
            using (var t = new Talking(side))
            {
                Set(t, "usage_most = 50");
                int k = 0;
                t.Brings = m => { k++; return Said(news: Plan(0.6)); };
                t.Ask(WakeOf(side, 1));
                string first = Stop(t);
                File.WriteAllText(Path.Combine(t.Dir, Settings.FileName), "small_picture = 336\nlarge_picture = 504\nusage_most = 90\n");
                t.Ask(WakeOf(side, 2));
                Check(Field(first, "kind") == "plan" && k == 1, "battle-safety.next-battle: a setting changed in the middle of a battle doesn't count in it, " + whose + " (" + k + " calls; " + Short(first) + ")");
                t.Battle = Two;
                t.Ask(WakeOf(side, 1));
                t.Ask(WakeOf(side, 2));
                Check(first != null && k == 3 && Js.Yes(AnswerOf(t, 2)?["ok"]) && Stop(t) == null && Stop(t, One) == first, "battle-safety.next-battle: from the next battle on it does: at 60 of 90 percent it goes on, " + whose + " (" + k + " calls; " + Short(Stop(t) ?? "no stop") + ")");
            }
            // signed out: one call is tried in the next battle
            foreach (bool back in new[] { true, false })
                using (var t = new Talking(side))
                {
                    int k = 0;
                    bool there = false;
                    t.Brings = m => { k++; return there ? Said() : Nothing("Claude Code reported an error: Please run /login"); };
                    t.Ask(WakeOf(side, 1));
                    t.Ask(WakeOf(side, 2));
                    string first = Stop(t);
                    int had = k;
                    there = back;
                    t.Battle = Two;
                    t.Ask(WakeOf(side, 1));
                    t.Ask(WakeOf(side, 2));
                    if (back) Check(Field(first, "kind") == "sign-in" && had == 1 && k == 3 && Js.Yes(AnswerOf(t, 2)?["ok"]) && Stop(t) == null, "battle-safety.next-battle: signed in again, it answers from the next battle on, " + whose + " (" + had + " calls, then " + (k - had) + ")");
                    else Check(had == 1 && k == 2 && first != null && Field(Stop(t), "kind") == "sign-in" && Stop(t, One) == first, "battle-safety.next-battle: still signed out, one call is tried in it, and it says of itself that it has stopped, " + whose + " (" + had + " calls, then " + (k - had) + "; " + Short(Stop(t)) + ")");
                }
            // and the calls are counted anew
            using (var t = new Talking(side))
            {
                Set(t, "calls_most = 2");
                int k = 0;
                t.Brings = m => { if (!m.Contains("session after it")) k++; return Said(m.Contains("session after it") ? "{\"notes\": \"N\", \"summary\": \"S\"}" : "{\"wake\": 1, \"say\": \"yes\"}"); };
                for (int n = 1; n <= 3; n++) t.Ask(WakeOf(side, n));
                int had = k;
                t.End("they won");
                t.Battle = Two;
                t.Ask(WakeOf(side, 1));
                bool early = Stop(t) != null;
                t.Ask(WakeOf(side, 2));
                Check(had == 2 && k == 4 && !early && Field(Stop(t), "kind") == "calls", "battle-safety.next-battle: the calls of a battle are counted anew, " + whose + " (" + had + " and " + (k - had) + "; " + Short(Stop(t)) + ")");
            }
        }

        /// <summary>The finished program, with this one in Claude Code's place: what comes over the wire ends in the file.</summary>
        private static void InTheProgram()
        {
            foreach ((string kind, string field, JToken news) in new (string, string, JToken)[] { ("plan", "news", JObject.Parse(Plan(0.93))), ("sign-in", "error", "Invalid API key · Please run /login") })
            {
                JObject step = Step(1);
                step[field] = news;
                using var r = new Real(Elsewhere(), step);
                r.Ask(1, Wake(1, "fight", Ground(null)));
                for (int i = 0; i < 100 && !r.Has(File_); i++) Thread.Sleep(20);
                bool answered = Js.Yes(r.Answer(1)?["ok"]);
                Check(Field(r.Read(File_), "kind") == kind && answered == (kind == "plan"), "battle-safety.stop-told: the finished program writes \"" + kind + "\" when Claude Code reports it (" + Short(r.Read(File_)) + "; " + (answered ? "answered" : "no answer") + ")");
                r.Ask(2, Event(2));
                Check(r.Calls.Count == 1 && Js.Yes(r.Answer(2)?["last"]), "contract: and calls it no more in this battle, " + kind + " (" + r.Calls.Count + " calls)");
            }
        }

        // ---------------------------------------------------------------- my numbers

        private const string Number = "my number", Own = "YOUR FORMATIONS", Theirs = "THEIR FORMATIONS", Allies = "OTHERS ON OUR SIDE";

        /// <summary>My eight places in another order than their names say, my guards behind them, and others on my side.</summary>
        private static JObject Army(int n, bool mine)
        {
            JObject F(string name, string kind, object slot, double beside) => new JObject { ["name"] = name, ["slot"] = slot == null ? null : JToken.FromObject(slot), ["kind"] = kind, ["men"] = 40, ["at"] = new JArray(0.0, beside), ["map"] = new JArray(60.0, 160.0 - beside), ["facing"] = new JArray(1.0, 0.0), ["width"] = 20.0, ["depth"] = 5.0, ["shape"] = "line", ["speed"] = 0.0 };
            // only the module on my side gives a number, and none to what stands behind the eight places
            JObject G(string name, string kind, object slot, double beside) { JObject r = F(name, kind, slot, beside); if (mine && slot is int s && s < 8) r["group"] = s + 1; return r; }
            JObject w = mine ? Mine(n, Ground(null)) : Wake(n, n == 1 ? "fight" : "event", Ground(null));
            w["moment"]["own"] = new JArray(G("infantry", "infantry", 0, -70), G("archers", "archers", 7, -50), G("infantry 2", "infantry", 3, -30), G("archers 3", "archers", 5, -10), G("cavalry", "cavalry", 1, 10), G("my guards", "infantry", 9, 30), G("newcomers", "infantry", null, 50));
            if (mine) { w["moment"]["own"][5]["guards"] = true; w["moment"]["allies"] = new JArray(F("allied infantry", "infantry", 2, 90)); }
            w["given"] = new JArray("archers 3", "infantry 2");
            return w;
        }

        private static void MyNumbers()
        {
            using var t = new Talking("lieutenant");
            string one = t.Ask(Army(1, true)), two = t.Ask(Army(2, true));
            foreach ((string message, string which) in new[] { (one, "the first message"), (two, "a later one") })
            {
                Table own = Table.Of(message, Own);
                foreach ((string name, string number) in new[] { ("infantry", "1"), ("cavalry", "2"), ("infantry 2", "4"), ("archers 3", "6"), ("archers", "8") })
                    Check(own?.Cell(name, Number) == number, "battle-lieutenant.my-numbers: " + name + " is told as my number " + number + ", in " + which + " (" + (own?.Cell(name, Number) ?? "no such column") + ")");
                // "?" is taught to mean that a number couldn't be had; my guards have none
                Check(own?.Cell("my guards", Number) is "" or "-", "contract: nothing stands there for my guards, who are behind the eight places, in " + which + " (" + (own?.Cell("my guards", Number) ?? "no such column") + ")");
                Check(own?.Cell("newcomers", Number) is "" or "-" or "?", "contract: nor a number for a formation whose place isn't known, in " + which + " (" + (own?.Cell("newcomers", Number) ?? "no such column") + ")");
            }
            // the others' formations have none of my numbers
            Table allies = Table.Of(two, Allies), theirs = Table.Of(two, Theirs);
            bool None(Table x, string name) => x?.Row(name) != null && !Regex.IsMatch(x.Cell(name, Number) ?? "", @"\d");
            Check(None(allies, "allied infantry") && None(theirs, "their infantry"), "battle-lieutenant.my-numbers: only my own formations have one, neither others on my side nor the enemy's (" + (allies?.Cell("allied infantry", Number) ?? "no such column") + " / " + (theirs?.Cell("their infantry", Number) ?? "no such column") + ")");

            // and in what its questions bring
            using var r = new Real(Elsewhere(), "lieutenant", Step(1, Tool("show_field", "{}"), Tool("show_formation", "{\"name\": \"archers 3\"}")));
            r.Ask(1, Army(1, true));
            string field = r.Told(1, "show_field").FirstOrDefault(), close = r.Told(1, "show_formation").FirstOrDefault();
            string[] row = (close ?? "").Split('\n'), heads = row.FirstOrDefault(l => l.StartsWith("name | "))?.Split(new[] { " | " }, StringSplitOptions.None), cells = row.FirstOrDefault(l => l.StartsWith("archers 3 | "))?.Split(new[] { " | " }, StringSplitOptions.None);
            int c = heads == null ? -1 : Array.IndexOf(heads, Number);
            Check(Table.Of(field, Own)?.Cell("archers 3", Number) == "6", "contract: the number stands in the field it asks for as well (" + (Table.Of(field, Own)?.Cell("archers 3", Number) ?? (field == null ? "no answer" : "no such column")) + ")");
            Check(c >= 0 && cells?[c] == "6", "contract: and with one formation it looks at (" + (c < 0 ? close == null ? "no answer" : "no such column: " + Short(close) : cells?[c]) + ")");
        }

        private static void NobodyElses()
        {
            using (var t = new Talking("enemy"))
            {
                string all = t.Ask(Army(1, false)) + t.Ask(Army(2, false));
                Check(Table.Of(all, Own)?.Row("archers 3") != null && !Regex.IsMatch(all, "my number|your number", RegexOptions.IgnoreCase), "contract: the enemy's agent is told no such number (" + Short(string.Join(" | ", Table.Of(all, Own)?.Heads ?? new string[0])) + ")");
            }
            // nor when it asks
            using var r = new Real(Elsewhere(), Step(1, Tool("show_field", "{}"), Tool("show_formation", "{\"name\": \"archers 3\"}")));
            r.Ask(1, Army(1, false));
            string told = string.Join("\n", r.Told(1, "show_field").Concat(r.Told(1, "show_formation")));
            Check(told.Contains("archers 3") && !Regex.IsMatch(told, "my number|your number", RegexOptions.IgnoreCase), "contract: nor when it looks at the field or at one formation (" + r.Told(1, "show_field").Count + " and " + r.Told(1, "show_formation").Count + " answers)");
            Check(!Regex.IsMatch(Role.Enemy.Instructions("English"), "my number|your number|group 6", RegexOptions.IgnoreCase), "contract: nor do its instructions speak of them");
        }

        private static void NumbersTaught()
        {
            string text = Role.For("lieutenant").Instructions("English");
            string[] all = Sentences(text).ToArray(), pairs = all.Concat(all.Zip(all.Skip(1), (a, b) => a + " " + b)).OrderBy(s => s.Length).ToArray();
            string One(params string[] words) => pairs.FirstOrDefault(s => words.All(w => Regex.IsMatch(s, w, RegexOptions.IgnoreCase)));
            string means = One(@"\bgroup\b", @"\bnumbers?\b", @"\bformation\b|\btable\b");
            Check(means != null, "battle-lieutenant.my-numbers: it is taught that a group with a number in my words is the formation with that number (" + (means ?? "not found") + ")");
            string says = One(@"\bmy numbers?\b", "\"say\"|\\bsay\\b|\\bspeak\\b|\\bname\\b|\\btell me\\b|\\buse\\b");
            Check(says != null, "battle-lieutenant.says-numbers: and to name my formations to me by my numbers (" + (says ?? "not found") + ")");
            // orders still go by the tables' names
            string orders = One(@"\bnames?\b", @"\btables?\b|\bmessage writes\b|\bas (the|your|my) (message|table)", @"\borders?\b|\banswer\b|\bformations?\b");
            Check(orders != null, "contract: while its orders name them as the tables do (" + (orders ?? "not found") + ")");
        }

        private static void NamesStay()
        {
            using var t = new Talking("lieutenant");
            string[] last = { "archers 3: go to the yard: given", "infantry 2 can't get to the left wall: the ladder is destroyed" }, changes = { "archers 3 has lost 12 of its 40 men since the last wake", "infantry 2 has arrived: 31 of its 40 men stand at its place" };
            t.Ask(Army(1, true));
            JObject w = Army(2, true);
            w["last"] = new JArray(last); w["changes"] = new JArray(changes); w["said"] = "group 4 and 6 to the yard";
            string message = t.Ask(w);
            Check(last.Concat(changes).All(l => message.Split('\n').Any(x => x.Trim() == "- " + l)) && !Regex.IsMatch(message, @"group \d+ \("), "contract: what goes to my lieutenant keeps the names of the tables (" + Short(Line(message, null, "archers 3 has lost")) + ")");
            Check(message.Contains("group 4 and 6 to the yard"), "battle-lieutenant.my-numbers: and my words reach it as I wrote them (" + Short(Line(message, "MY WORDS NOW", ".")) + ")");
            Check(message.Split('\n').Any(l => l.Contains("Yours now") && l.Contains("archers 3") && l.Contains("infantry 2")), "contract: also the list of those it commands (" + Short(Line(message, null, "Yours now")) + ")");
        }

        private static void Check(bool ok, string what) => Program.Check(ok, what);
    }
}
