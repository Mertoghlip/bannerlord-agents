using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-stops, as far as it needs no game (ontology/contracts/battle-stops.md): what I read when the Claude plan, the sign-in or a limit ends an agent in a battle, how the module hears of it, and my own numbers in
        /// the lines about my formations. Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract".
        /// </summary>
        private static void BattleStopsUnitTests(string root)
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleStopsBench(Path.Combine(root, "battle-stops"));
                foreach (Action part in new Action[] { bench.Reads, bench.Says, bench.SaysShort, bench.SaysMyWords, bench.OnlyOnce, bench.NoLaterThanTheAnswer, bench.Unreadable, bench.Numbers, bench.NumbersOdd, bench.NumbersByChance })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleStopsBench
        {
            private readonly string _dir;
            public BattleStopsBench(string dir) { _dir = dir; }
            private const string Why = "the Claude plan is used to 90 percent (its week), and the agent stops at 90";
            private static readonly string[] Kinds = { "plan", "limit", "sign-in", "calls", "failed" };
            private static bool Has(string line, string words) => line != null && line.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0;

            // ---------- the news ----------

            public void Reads()
            {
                foreach (string kind in Kinds)
                {
                    BattleStop s = BattleStop.Read("{\"kind\": \"" + kind + "\", \"why\": \"" + Why + "\", \"at\": \"2026-12-26T20:46:03+01:00\"}");
                    Check(s != null && s.Kind == kind && s.Why == Why, "contract, the file: \"" + kind + "\" is read with its reason (" + s?.Kind + ", " + s?.Why + ")");
                }
                BattleStop odd = BattleStop.Read("{\"kind\": \"wombat\", \"why\": \"something new\"}");
                Check(odd != null && odd.Kind == "failed" && odd.Why == "something new", "contract, the file: a kind nobody knows counts as \"failed\", with its reason (" + odd?.Kind + ", " + odd?.Why + ")");
                foreach (string bad in new[] { null, "", " ", "{", "{\"kind\": \"plan\"", "[]", "plan", "7", "null" })
                {
                    BattleStop s;
                    try { s = BattleStop.Read(bad); } catch (Exception e) { Check(false, "contract, the file: what can't be read throws nothing (" + (bad ?? "null") + ": " + e.GetType().Name + ")"); continue; }
                    Check(s == null, "contract, the file: what can't be read is no stop (" + (bad ?? "null") + ")");
                }
            }

            private static string W(bool mine, string kind, bool led = true, string told = null) => BattleStops.Words(mine, new BattleStop { Kind = kind, Why = Why }, led, told) ?? "";

            public void Says()
            {
                var can = new Dictionary<string, string[]> { ["plan"] = new[] { "usage_most", "next battle" }, ["limit"] = new[] { "by itself", "next battle" }, ["sign-in"] = new[] { "sign in", "Claude Code", "next battle" }, ["calls"] = new[] { "calls_most", "next battle" }, ["failed"] = new[] { "next battle", "chat" } };
                foreach (bool mine in new[] { false, true })
                    foreach (string kind in Kinds)
                    {
                        string s = W(mine, kind), who = mine ? "Your lieutenant has stopped" : "The enemy's agent has stopped";
                        int a = s.IndexOf(who, StringComparison.Ordinal), b = s.IndexOf(Why, StringComparison.Ordinal), c = s.IndexOf(mine ? "Your men keep the orders they have, and only you give new ones" : "The game's AI leads the enemy's army", StringComparison.OrdinalIgnoreCase), d = s.IndexOf(can[kind][0], StringComparison.OrdinalIgnoreCase);
                        Check(a == 0 && b > a && c > b && d > c, "battle-safety.stop-says: " + (mine ? "my lieutenant, " : "the enemy's agent, ") + kind + ": who, why, who leads now, and what I can do, in this order (" + s + ")");
                        Check(can[kind].All(w => Has(s, w)), "contract, the words: " + kind + ": it names " + string.Join(", ", can[kind]) + " (" + s + ")");
                        foreach (string other in new[] { "usage_most", "calls_most" }) if (!can[kind].Contains(other)) Check(!Has(s, other), "contract, the words: " + kind + ": no word of " + other + ", which wouldn't help");
                        Check(!s.Contains("\n") && s.EndsWith(".") && !s.Contains("..") && !s.Contains("  "), "contract, the words: " + kind + ": one line of whole sentences (" + s + ")");
                    }
                Check(Has(W(false, "plan", true), "the enemy's army again") && !Has(W(false, "plan", false), "the enemy's army again"), "contract, the words: \"again\" only when it had led (" + W(false, "plan", false) + ")");
                BattleStop bare = BattleStop.Read("{\"kind\": \"limit\"}");
                string none = bare == null ? "has stopped" : BattleStops.Words(false, bare, false, null);
                Check(none != null && Has(none, "has stopped") && !Has(none, "null") && !none.Contains(": .") && !none.Contains("  "), "contract, the words: a file without a reason gives a whole line all the same, or none (" + (bare == null ? "not read" : none) + ")");
            }

            public void SaysShort()
            {
                foreach (bool mine in new[] { false, true })
                    foreach (string kind in Kinds)
                    {
                        string whole = W(mine, kind), brief = W(mine, kind, true, kind), other = W(mine, kind, true, kind == "plan" ? "limit" : "plan");
                        Check(Has(brief, "for the same reason") && !Has(brief, Why) && !Has(brief, "next battle") && !Has(brief, "usage_most") && brief.Length < whole.Length && Has(brief, mine ? "Your men keep the orders they have" : "The game's AI leads the enemy's army"), "battle-safety.stop-says: " + (mine ? "my lieutenant" : "the enemy's agent") + " stops for what the other one stopped for, " + kind + ": short, but who leads is told (" + brief + ")");
                        Check(other == whole, "contract, the words: the other one stopped for something else: the whole line (" + other + ")");
                    }
            }

            /// <summary>My words that got no answer stand right after the reason, before what I can do.</summary>
            public void SaysMyWords()
            {
                const string More = "Your words \"archers to the hill\" and \"cavalry back\" got no answer.";
                foreach (bool mine in new[] { false, true })
                    foreach (string kind in Kinds)
                        foreach (string told in new[] { null, kind })
                        {
                            string s = BattleStops.Words(mine, new BattleStop { Kind = kind, Why = Why }, true, told, More) ?? "", without = BattleStops.Words(mine, new BattleStop { Kind = kind, Why = Why }, true, told) ?? "", reason = told == null ? Why : "for the same reason";
                            int a = s.IndexOf(reason, StringComparison.Ordinal), b = s.IndexOf(More, StringComparison.Ordinal), c = s.IndexOf(mine ? "Your men keep the orders they have" : "The game's AI leads the enemy's army", StringComparison.OrdinalIgnoreCase);
                            Check(a > 0 && b > a && b - a - reason.Length <= 2 && c > b && s.Replace(More, "").Replace("  ", " ").Trim() == without.Trim(), "contract, the words: " + (mine ? "my lieutenant, " : "the enemy's agent, ") + kind + (told == null ? "" : ", told already") + ": my unanswered words right after the reason, and all else as without them (" + s + ")");
                        }
                Check(BattleStops.Words(true, new BattleStop { Kind = "plan", Why = Why }, false, null, null) == W(true, "plan", false), "contract, the words: no words of mine wait: the line stays as it is");
            }

            // ---------- how the module hears of it ----------

            private BattleChannel Channel(string name, out string folder)
            {
                string root = Path.Combine(_dir, name);
                folder = Path.Combine(root, "20261226-204600");
                Directory.CreateDirectory(folder);
                return new BattleChannel("20261226-204600", "", 15, root, "");
            }
            private static BattleStop Await(BattleChannel c, int ms = 4000) { for (int i = 0; i < ms / 20; i++) { BattleStop s = c.TakeStopped(); if (s != null) return s; Thread.Sleep(20); } return null; }

            public void OnlyOnce()
            {
                BattleChannel c = Channel("once", out string f);
                Check(Await(c, 600) == null, "contract, the module: nothing was written: nothing has stopped");
                File.WriteAllText(Path.Combine(f, "stopped.json.tmp"), "{\"kind\": \"sign-in\", \"why\": \"Claude Code is signed out\", \"at\": \"2026-12-26T20:46:03+01:00\"}");
                File.Move(Path.Combine(f, "stopped.json.tmp"), Path.Combine(f, "stopped.json"));
                BattleStop s = Await(c);
                Check(s?.Kind == "sign-in" && s.Why == "Claude Code is signed out", "contract, the module: the file is there: the stop is heard of (" + s?.Kind + ")");
                Check(Await(c, 1500) == null, "contract, the module: once, and not again while the file stays there");
                c.Close();
            }

            private static void Put(string folder, string name, string text) { File.WriteAllText(Path.Combine(folder, name + ".tmp"), text); File.Move(Path.Combine(folder, name + ".tmp"), Path.Combine(folder, name)); }
            private const string TheStop = "{\"kind\": \"plan\", \"why\": \"" + Why + "\"}", Good = "{\"n\": 1, \"ok\": true, \"seconds\": 2, \"answer\": {\"say\": \"yes\"}}", LastOne = "{\"n\": 1, \"ok\": false, \"why\": \"" + Why + "\", \"last\": true}";
            /// <summary>One question is out. What the battle room writes then, in this order; and what the module hands on, and when.</summary>
            private (BattleStop stop, double after, List<BattleReply> with, List<BattleReply> alone) Asked(string name, params (string file, string text)[] files)
            {
                string root = Path.Combine(_dir, name), f = Path.Combine(root, "20261226-204600");
                Directory.CreateDirectory(f);
                File.WriteAllText(Path.Combine(root, "room.json"), "{}");
                var c = new BattleChannel("20261226-204600", "", 15, root, "");
                c.Send(new BattleWake { N = 1, Battle = "20261226-204600", Kind = "words", Asks = "answer" });
                for (int i = 0; i < 400 && !File.Exists(Path.Combine(f, "wake-001.json")); i++) Thread.Sleep(5);
                foreach (var (file, text) in files) Put(f, file, text);
                var since = System.Diagnostics.Stopwatch.StartNew();
                BattleStop s = null; double after = -1; var alone = new List<BattleReply>(); var with = new List<BattleReply>();
                while (since.ElapsedMilliseconds < 5000)
                {
                    if (c.Take(out BattleReply r)) { alone.Add(r); if (s == null && !files.Any(x => x.file == "stopped.json" || x.text == LastOne)) break; }
                    BattleStop now = c.TakeStopped();
                    if (now != null) { s = now; after = since.Elapsed.TotalSeconds; with.AddRange(c.CameWith); since.Restart(); while (since.ElapsedMilliseconds < 400) { if (c.Take(out r)) alone.Add(r); Thread.Sleep(5); } break; }
                    Thread.Sleep(5);
                }
                c.Close();
                return (s, after, with, alone);
            }

            /// <summary>The stop and the answer that came with it are handed on together, whatever comes into the reading.</summary>
            public void NoLaterThanTheAnswer()
            {
                int wrong = 0; string odd = "";
                for (int k = 0; k < 20; k++)
                {
                    var (s, after, with, alone) = Asked("together" + k, ("stopped.json", TheStop), ("answer-001.json", Good));
                    if (s?.Kind == "plan" && with.Count == 1 && with[0].N == 1 && with[0].Ok && alone.Count == 0 && after < 2) continue;
                    wrong++; odd = (s?.Kind ?? "no stop") + " after " + after.ToString("0.0", CultureInfo.InvariantCulture) + " s, " + with.Count + " with it, " + alone.Count + " alone";
                }
                Check(wrong == 0, "contract, the module: the stop and a good answer lie there: both are handed on together, twenty times (" + (wrong == 0 ? "all right" : wrong + " wrong, " + odd) + ")");
                var a = Asked("last alone", ("answer-001.json", LastOne));
                Check(a.stop != null && a.stop.Kind == "plan" && a.stop.Why == Why && a.after > 1.5 && a.after < 4 && a.alone.Count == 0, "contract, the module: an answer marked as the last, and its stopped.json never comes: after two and a half seconds it makes the stop itself (" + a.stop?.Kind + " after " + a.after.ToString("0.0", CultureInfo.InvariantCulture) + " s; " + a.alone.Count + " alone)");
                a = Asked("broken", ("stopped.json", "{\"kind\": \"pl"), ("answer-001.json", LastOne));
                Check(a.stop != null && a.stop.Kind == "plan" && a.alone.Count == 0, "contract, the module: its file can't be read: the last answer makes the stop (" + a.stop?.Kind + ", " + a.stop?.Why + ")");
                a = Asked("no answer", ("stopped.json", TheStop));
                Check(a.stop?.Kind == "plan" && a.after < 4 && a.with.Count == 0, "contract, the module: the question stays open: the stop is told all the same, after two and a half seconds at most (" + a.after.ToString("0.0", CultureInfo.InvariantCulture) + " s)");
                a = Asked("only an answer", ("answer-001.json", Good));
                Check(a.stop == null && a.alone.Count == 1 && a.alone[0].Ok, "contract, the module: without a sign of a stop an answer is handed on as ever (" + a.alone.Count + ")");
                foreach (var (why, kind) in new[] { (Why, "plan"), ("Claude Code is signed out", "sign-in"), ("something nobody has heard of", "failed") })
                {
                    BattleStop s = BattleStop.Of(why);
                    Check(s?.Kind == kind && s.Why == why, "contract, the module: from the reason alone: \"" + why + "\" is " + kind + " (" + s?.Kind + ")");
                }
            }

            public void Unreadable()
            {
                BattleChannel c = Channel("unreadable", out string f);
                File.WriteAllText(Path.Combine(f, "stopped.json"), "{\"kind\": \"pl");
                BattleStop s = null;
                try { s = Await(c, 1500); } catch (Exception e) { Check(false, "contract, the module: a broken file throws nothing (" + e.GetType().Name + ")"); }
                Check(s == null || s.Kind == "failed", "contract, the module: a file that can't be read is no made-up reason (" + s?.Kind + ", " + s?.Why + ")");
                c.Close();
            }

            // ---------- my numbers ----------

            private static readonly Dictionary<string, int> Mine = new Dictionary<string, int> { ["infantry"] = 1, ["archers"] = 2, ["left wing"] = 3, ["infantry 2"] = 4, ["wing"] = 5, ["archers 3"] = 6 };
            private static void Line(string line, string want, string what, Dictionary<string, int> groups = null)
            {
                string got = LieutenantNumbers.In(line, groups ?? Mine);
                if (want == null) { Check(got != null && !got.Contains("(infantry: charge"), "battle-lieutenant.says-numbers: " + what + ": in brackets, too, the formation has its number (" + got + ")"); return; }
                Check(got == want, "battle-lieutenant.says-numbers: " + what + ": \"" + want + "\" (" + (got ?? "null") + ")");
            }

            public void Numbers()
            {
                Line("archers 3 can't get to the yard", "group 6 (archers 3) can't get to the yard", "the contract's example");
                Line("archers: go to spot 2", "group 2 (archers): go to spot 2", "archers beside archers 3");
                Line("infantry 2 has lost its captain, Dramthak", "group 4 (infantry 2) has lost its captain, Dramthak", "infantry 2 is no infantry");
                Line("infantry: go 40 m behind archers 3", "group 1 (infantry): go 40 m behind group 6 (archers 3)", "so many metres behind another one of mine");
                Line("infantry: go 40 m ahead of archers", "group 1 (infantry): go 40 m ahead of group 2 (archers)", "ahead of it");
                Line("infantry: go 7.5 m left of left wing", "group 1 (infantry): go 7.5 m left of group 3 (left wing)", "left of it");
                Line("infantry: go 40 m right of infantry 2", "group 1 (infantry): go 40 m right of group 4 (infantry 2)", "right of it");
                Line("infantry: follow archers 3", "group 1 (infantry): follow group 6 (archers 3)", "following one of mine");
                Line("20 men from infantry to archers 3", "20 men from group 1 (infantry) to group 6 (archers 3)", "men who go from one to another");
                Line("infantry: go to left wall ended: it has arrived; now: archers 3: charge", "group 1 (infantry): go to left wall ended: it has arrived; now: group 6 (archers 3): charge", "after a semicolon and now");
                Line("infantry is yours again; archers 3 holds its ground", "group 1 (infantry) is yours again; group 6 (archers 3) holds its ground", "after a semicolon");
                Line("archers: charge their archers", "group 2 (archers): charge their archers", "theirs have no number of mine");
                Line("infantry: charge their archers 3", "group 1 (infantry): charge their archers 3", "nor when I have one of that name");
                Line("infantry: follow allied archers", "group 1 (infantry): follow allied archers", "nor an ally's");
                Line("Their archers 3 stand on the wall", "Their archers 3 stand on the wall", "theirs at the beginning of a line");
                Line("left wing: go to the yard", "group 3 (left wing): go to the yard", "a name of the lieutenant's own, beside a shorter one that is part of it");
                Line("wing: go to the yard", "group 5 (wing): go to the yard", "and the shorter one by itself");
                Line("the enemy holds the yard", "the enemy holds the yard", "none of mine in it");
                string twice = LieutenantNumbers.In("archers 3: go to the yard; archers 3 holds its ground", Mine);
                Check(twice == "group 6 (archers 3): go to the yard; group 6 holds its ground" || twice == "group 6 (archers 3): go to the yard; group 6 (archers 3) holds its ground", "contract, my numbers: the same one twice in a line (" + twice + ")");
                Line("infantry: charge: not given, archers 3 has to go first", "group 1 (infantry): charge: not given, group 6 (archers 3) has to go first", "right after \"not given\"");
                Line("infantry: placed at spot 2: not done, archers stands there", "group 1 (infantry): placed at spot 2: not done, group 2 (archers) stands there", "right after \"not done\"");
                Line("infantry: go to left wall ended: it has arrived; its next order wasn't given (infantry: charge their archers): there is no formation of theirs called \"their archers\" on the field", null, "a next order that couldn't be given, as our code writes it");
                // a formation whose name is also a word of our lines
                var wall = new Dictionary<string, int> { ["infantry"] = 1, ["wall"] = 5, ["left"] = 3, ["ram"] = 7 };
                Line("infantry: at the left wall, 20 men, nobody fell on the way.", "group 1 (infantry): at the left wall, 20 men, nobody fell on the way.", "a formation called wall, and the left wall is none", wall);
                Line("wall: at the left wall, 20 men, nobody fell on the way.", "group 5 (wall): at the left wall, 20 men, nobody fell on the way.", "the formation called wall itself", wall);
                Line("infantry: work ram ended: it no longer works at ram, which is destroyed", "group 1 (infantry): work ram ended: it no longer works at ram, which is destroyed", "a formation called ram, and the ram", wall);
                Line("infantry: go 20 m behind wall", "group 1 (infantry): go 20 m behind group 5 (wall)", "but behind the formation of that name", wall);
                // words in quotation marks, and kinds of men
                Line("infantry: rules \"archers 3\": not given, there is no written order called \"archers 3\"", "group 1 (infantry): rules \"archers 3\": not given, there is no written order called \"archers 3\"", "words in quotation marks stay");
                Line("No answer to \"archers; infantry back\": it is still thinking.", "No answer to \"archers; infantry back\": it is still thinking.", "my own words in quotation marks stay, also after a semicolon in them");
                Line("infantry: 20 archers and 30 infantry have gone over", "group 1 (infantry): 20 archers and 30 infantry have gone over", "kinds of men are no formations");
            }

            public void NumbersOdd()
            {
                Check(LieutenantNumbers.In(null, Mine) == null && LieutenantNumbers.In("archers: go", null) == "archers: go" && LieutenantNumbers.In("", Mine) == "", "contract, my numbers: no line, no names or an empty line come back as they are");
                Line("archers: go", "archers: go", "nobody has a number", new Dictionary<string, int>());
                Line("guards: hold the ground", "guards: hold the ground", "my guards have none");
                Line("archers 4 is gone", "archers 4 is gone", "archers 4, whom nobody knows, is not archers with a 4 behind it");
                Line("archers 33 is gone", "archers 33 is gone", "nor is archers 33 my archers 3");
                Line("the infantrymen rest, and no wings are left", "the infantrymen rest, and no wings are left", "a name inside a longer word is no name");
                Line("a+b (old): go to x.y", "group 7 (a+b (old)): go to x.y", "a name with signs in it", new Dictionary<string, int> { ["a+b (old)"] = 7, ["x"] = 8 }.Where(p => p.Key != "x").ToDictionary(p => p.Key, p => p.Value));
                Line("archers: go to spot 2", "group 2 (archers): go to spot 2", "what was put in isn't read as a name again", new Dictionary<string, int> { ["archers"] = 2, ["group 2"] = 5 });
                Line("group 2: go to spot 2", "group 5 (group 2): go to spot 2", "a name that looks like a number", new Dictionary<string, int> { ["archers"] = 2, ["group 2"] = 5 });
                Line("sağ kanat: go to the yard", "group 3 (sağ kanat): go to the yard", "a name in another language", new Dictionary<string, int> { ["sağ kanat"] = 3 });
                Line("infantry", "group 1 (infantry)", "nothing but the name");
                Line("20 men of infantry fell", "20 men of infantry fell", "in the middle of a line, where a kind of men may be meant");
            }

            public void NumbersByChance()
            {
                var rnd = new Random(11);
                string[] fill = { "holds the left wall", "can't get to the yard", "has lost 20 men", "charge their archers", "goes to spot 2 with the infantry", "has lost 20 archers", "is yours again" }, names = Mine.Keys.Concat(new[] { "archers 4", "guards", "their archers 3", "allied infantry" }).ToArray();
                var wrong = new List<string>();
                for (int i = 0; i < 2000 && wrong.Count < 3; i++)
                {
                    var line = new List<string>(); var want = new List<string>(); var seen = new HashSet<string>();
                    string N(string w) => Mine.TryGetValue(w, out int n) ? "group " + n + " (" + w + ")" : w;
                    for (int k = rnd.Next(1, 5); k > 0; k--)
                    {
                        string who = names[rnd.Next(names.Length)], other = names[rnd.Next(names.Length)], rest = fill[rnd.Next(fill.Length)];
                        if (!seen.Add(who)) continue;
                        string now = line.Count > 0 && rnd.Next(2) == 0 ? "now: " : "";
                        if (rnd.Next(3) == 0 && other != who && seen.Add(other)) { line.Add(now + who + ": go 40 m behind " + other); want.Add(now + N(who) + ": go 40 m behind " + N(other)); }
                        else { line.Add(now + who + " " + rest); want.Add(now + N(who) + " " + rest); }
                    }
                    string a = string.Join("; ", line), should = string.Join("; ", want), got = LieutenantNumbers.In(a, Mine);
                    if (got != should) wrong.Add("\"" + a + "\" gives \"" + got + "\", not \"" + should + "\"");
                }
                Check(wrong.Count == 0, "battle-lieutenant.says-numbers: two thousand lines put together by chance: each formation of mine with its number, nobody and nothing else (" + (wrong.Count == 0 ? "all right" : string.Join(" | ", wrong)) + ")");
            }
        }
    }
}
