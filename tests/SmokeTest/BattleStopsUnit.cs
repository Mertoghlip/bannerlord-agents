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
                foreach (Action part in new Action[] { bench.Reads, bench.Says, bench.SaysShort, bench.OnlyOnce, bench.Unreadable, bench.Numbers, bench.NumbersOdd, bench.NumbersByChance })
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
                var can = new Dictionary<string, string[]> { ["plan"] = new[] { "usage_most", "next battle" }, ["limit"] = new[] { "wait", "next battle" }, ["sign-in"] = new[] { "sign in", "Claude Code", "next battle" }, ["calls"] = new[] { "calls_most", "next battle" }, ["failed"] = new[] { "next battle", "chat" } };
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
                Check(got == want, "battle-lieutenant.says-numbers: " + what + ": \"" + want + "\" (" + (got ?? "null") + ")");
            }

            public void Numbers()
            {
                Line("archers 3 can't get to the yard", "group 6 (archers 3) can't get to the yard", "the contract's example");
                Line("archers: go to spot 2", "group 2 (archers): go to spot 2", "archers beside archers 3");
                Line("infantry 2 has lost its captain, Dramthak", "group 4 (infantry 2) has lost its captain, Dramthak", "infantry 2 is no infantry");
                Line("infantry: go behind archers 3", "group 1 (infantry): go behind group 6 (archers 3)", "two of mine in one line");
                Line("archers: charge their archers", "group 2 (archers): charge their archers", "theirs have no number of mine");
                Line("infantry: charge their archers 3", "group 1 (infantry): charge their archers 3", "nor when I have one of that name");
                Line("infantry: follow allied archers", "group 1 (infantry): follow allied archers", "nor an ally's");
                Line("Their archers 3 stand on the wall", "Their archers 3 stand on the wall", "theirs at the beginning of a line");
                Line("left wing: go to the yard", "group 3 (left wing): go to the yard", "a name of the lieutenant's own, beside a shorter one that is part of it");
                Line("wing: go to the yard", "group 5 (wing): go to the yard", "and the shorter one by itself");
                Line("archers 3, infantry and left wing hold the wall", "group 6 (archers 3), group 1 (infantry) and group 3 (left wing) hold the wall", "three in a row");
                Line("the enemy holds the yard", "the enemy holds the yard", "none of mine in it");
                string twice = LieutenantNumbers.In("archers 3: go to the yard; archers 3 holds its ground", Mine);
                Check(twice == "group 6 (archers 3): go to the yard; group 6 holds its ground" || twice == "group 6 (archers 3): go to the yard; group 6 (archers 3) holds its ground", "contract, my numbers: the same one twice in a line (" + twice + ")");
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
                Line("20 men of infantry fell", "20 men of group 1 (infantry) fell", "a number of men before it stays what it is");
            }

            public void NumbersByChance()
            {
                var rnd = new Random(11);
                string[] fill = { "goes to", "holds", "behind", "and", "the yard", "20 men", "their", "allied", "spot 2" }, names = Mine.Keys.Concat(new[] { "archers 4", "guards" }).ToArray();
                var wrong = new List<string>();
                for (int i = 0; i < 2000 && wrong.Count < 3; i++)
                {
                    var words = new List<string>(); var want = new List<string>(); var seen = new HashSet<string>();
                    for (int k = rnd.Next(2, 9); k > 0; k--)
                    {
                        string w = rnd.Next(2) == 0 ? fill[rnd.Next(fill.Length)] : names[rnd.Next(names.Length)];
                        if (names.Contains(w) && !seen.Add(w)) continue;
                        bool others = words.Count > 0 && (words[words.Count - 1] == "their" || words[words.Count - 1] == "allied");
                        words.Add(w); want.Add(Mine.TryGetValue(w, out int n) && !others ? "group " + n + " (" + w + ")" : w);
                    }
                    string line = string.Join(" ", words.Select((w, j) => w + (names.Contains(w) ? "," : ""))), should = string.Join(" ", want.Select((w, j) => w + (names.Contains(words[j]) ? "," : "")));
                    string got = LieutenantNumbers.In(line, Mine);
                    if (got != should) wrong.Add("\"" + line + "\" gives \"" + got + "\", not \"" + should + "\"");
                }
                Check(wrong.Count == 0, "battle-lieutenant.says-numbers: two thousand lines put together by chance: each of mine with its number, nobody else (" + (wrong.Count == 0 ? "all right" : string.Join(" | ", wrong)) + ")");
            }
        }
    }
}
