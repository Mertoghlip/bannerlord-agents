using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-report (ontology/contracts/battle-report.md, sections 1 to 5) as far as it needs no game: what a realm's agent is told of a battle its commander led against me, when, and what a load does to it.
        /// Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract" and its section.
        /// </summary>
        private static void BattleReportUnitTests(string root)
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleReportBench(Path.Combine(root, "battle-report-" + DateTime.Now.ToString("HHmmssfff", CultureInfo.InvariantCulture)));
                foreach (Action part in new Action[]
                {
                    bench.Endings, bench.Cuts, bench.WholeText, bench.Parts, bench.WhatItCost, bench.WhoLed, bench.InItsWords, bench.LaterOn,
                    bench.WhatIsDue, bench.GivenOnce, bench.WhoseBattle, bench.Missing, bench.WordsOnce, bench.TheFile, bench.OddLines, bench.NothingKept,
                    bench.SavedBefore, bench.SavedAfter, bench.ToldInTheSave, bench.OtherBranch, bench.OtherRealms, bench.ThePage, bench.ByChance
                })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: nothing in it throws, but " + part.Method.Name + " ended with " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleReportBench
        {
            private readonly string _root;
            private int _campaigns;
            public BattleReportBench(string root) { _root = root; }
            private static string Q(string s) => s == null ? "nothing" : "\"" + s + "\"";
            private static void Is(string rule, string what, string got, string want) => Check(got == want, rule + ": " + what + " (" + Q(got) + (got == want ? "" : ", and not " + Q(want)) + ")");

            // ---------- 2. how it ended ----------

            public void Endings()
            {
                foreach (var (won, made, winner, want) in new[] { (true, false, true, "won"), (true, true, true, "won"), (false, true, true, "broken off"), (false, true, false, "broken off"), (false, false, true, "lost"), (false, false, false, "without a winner") })
                {
                    string got = BattleReports.Ending(winner, won, made);
                    Check(got == want, (want == "broken off" ? "battle-report.broken-off" : "battle-report.ending") + ": " + (won ? "won" : "not won") + ", " + (made ? "a retreat was made" : "no retreat was made") + ", " + (winner ? "with a winner" : "without one") + " on the map: " + want + " (" + got + ")");
                }
                Check(BattleReports.WordsWait == 6 && BattleReports.WordsMost == 600 && BattleReports.PageMost == 10, "battle-report.words-wait: six hours of the map; 600 characters; ten battles on the page");
            }

            public void Cuts()
            {
                foreach (string none in new[] { null, "", "   ", "\r\n" }) Check(string.IsNullOrEmpty(BattleReports.Cut(none)), "contract 2, Cut: " + (none == null ? "nothing" : "only spaces") + " is nothing (" + Q(BattleReports.Cut(none)) + ")");
                string line = BattleReports.Cut("  The bridge\nwas too narrow.  ");
                Is("contract 2, Cut", "line breaks become spaces, and it is trimmed", line, "The bridge was too narrow.");
                string text = string.Concat(Enumerable.Repeat("bridge ", 200)), just = text.Substring(0, 599) + "x", more = text.Substring(0, 640) + "x";
                Check(BattleReports.Cut(just) == just, "battle-report.words-most: 600 characters stay whole (" + BattleReports.Cut(just)?.Length + ")");
                string cut = BattleReports.Cut(more) ?? "";
                string left = cut.EndsWith(" (cut here)") ? cut.Substring(0, cut.Length - 11) : "";
                Check(left.Length > 580 && left.Length <= 600 && more.StartsWith(left) && left.EndsWith("bridge"), "battle-report.words-cut: more is cut at the end of a word, and marked (" + left.Length + ", ending " + Q(cut.Substring(Math.Max(0, cut.Length - 30))) + ")");
            }

            // ---------- 3. the text ----------

            private const string Head = "The battle at Osgiliath [town_V2], Autumn 3, 1089, 14:00 (field battle), which the human player fought in person: ", Later1 = "Your commander's own words on it come with a later message, if it writes any.";

            private static BattleReport R(Action<BattleReport> more = null)
            {
                var r = new BattleReport
                {
                    Battle = "20261230-212335", Campaign = "camp", Realm = "rhun", Load = "S1", Wall = Wall(DateTimeOffset.Now), Hours = 110, Date = "Autumn 3, 1089, 14:00", EndedUtc = "2026-12-30T19:41:07Z", Where = "at Osgiliath [town_V2]", Kind = "field battle", Side = "attacker",
                    Leader = "Khamûl", OwnMen = 11772, TheirMen = 3692, Fallen = 3012, RanOff = 420, NeverCame = 5500, TheirFallen = 812, Lost = 9800, Taken = new List<string> { "A", "B", "C" }, Ended = "lost", Answered = true
                };
                more?.Invoke(r);
                return r;
            }
            private static string Wall(DateTimeOffset t) => t.ToString("yyyy-MM-dd HH:mm:ss.fffzzz", CultureInfo.InvariantCulture);
            private const string Sides = " You were the attacker, under Khamûl, with 11,772 men against 3,692.", Fell = " Yours: 3,012 fell, 420 ran off in panic, 5,500 never came in. Theirs: 812 fell.", Cost = " It cost your realm 9,800 men and 3 lords, who are prisoners now: A, B and C.";

            public void WholeText()
            {
                Is("battle-report.code-part", "a battle that was lost, with all its numbers", BattleReports.Text(R()), Head + "you lost." + Sides + Fell + Cost + " " + Later1);
                foreach (var (ended, how) in new[] { ("broken off", "your commander broke it off and retreated."), ("won", "you won."), ("without a winner", "it ended without a winner.") })
                    Is("battle-report.ending", ended, BattleReports.Text(R(r => r.Ended = ended)), Head + how + Sides + Fell + Cost + " " + Later1);
                Is("battle-report.two-parts", "everything at once, in the contract's order", BattleReports.Text(R(r => { r.Ended = "broken off"; r.Rests = "Your orders rest."; r.LeftByPlayer = false; r.AiFrom = 640.4; r.Word = "Your word counted."; r.Why = "The bridge was too narrow."; r.Next = "Boats."; })),
                   Head + "your commander broke it off and retreated." + Sides + Fell + Cost + " Your orders rest. From 640 s into the battle on the game's own AI led your army. Your word counted. Your commander says why: \"The bridge was too narrow.\" And what it would take next time: \"Boats.\"");
                string text = BattleReports.Text(R(r => { r.Why = "a"; r.Word = "b"; })) ?? "";
                Check(!text.Contains("\n") && !text.Contains("  "), "contract 3: all on one line, a space between two sentences");
            }

            public void Parts()
            {
                Is("contract 3", "the men of the sides aren't known", BattleReports.Text(R(r => { r.OwnMen = r.TheirMen = -1; })), Head + "you lost. You were the attacker, under Khamûl." + Fell + Cost + " " + Later1);
                Is("contract 3", "a defender, whose place led", BattleReports.Text(R(r => { r.Side = "defender"; r.Leader = "Osgiliath"; })), Head + "you lost. You were the defender, under Osgiliath, with 11,772 men against 3,692." + Fell + Cost + " " + Later1);
                foreach (var (what, set, want) in new (string, Action<BattleReport>, string)[]
                {
                    ("how many fell isn't known", r => r.Fallen = -1, " Yours: 420 ran off in panic, 5,500 never came in. Theirs: 812 fell."), ("how many ran isn't", r => r.RanOff = -1, " Yours: 3,012 fell, 5,500 never came in. Theirs: 812 fell."),
                    ("how many never came isn't", r => r.NeverCame = -1, " Yours: 3,012 fell, 420 ran off in panic. Theirs: 812 fell."), ("nothing is known of mine", r => r.TheirFallen = -1, " Yours: 3,012 fell, 420 ran off in panic, 5,500 never came in."),
                    ("nothing is known of its own", r => { r.Fallen = r.RanOff = r.NeverCame = -1; }, " Theirs: 812 fell."), ("nothing at all is known", r => { r.Fallen = r.RanOff = r.NeverCame = r.TheirFallen = -1; }, ""),
                    ("nobody ran, and all had come", r => { r.RanOff = r.NeverCame = 0; }, " Yours: 3,012 fell, 0 ran off in panic, 0 never came in. Theirs: 812 fell.")
                })
                    Is("contract 3", what, BattleReports.Text(R(set)), Head + "you lost." + Sides + want + Cost + " " + Later1);
            }

            public void WhatItCost()
            {
                string many = string.Join(", ", Enumerable.Range(1, 20).Select(i => "L" + i));
                foreach (var (what, set, want) in new (string, Action<BattleReport>, string)[]
                {
                    ("one lord was caught", r => r.Taken = new List<string> { "A" }, " It cost your realm 9,800 men and 1 lord, who is a prisoner now: A."), ("two were", r => r.Taken = new List<string> { "A", "B" }, " It cost your realm 9,800 men and 2 lords, who are prisoners now: A and B."),
                    ("none was", r => r.Taken = new List<string>(), " It cost your realm 9,800 men."), ("it isn't known what it cost", r => { r.Lost = -1; r.Taken = new List<string>(); }, ""),
                    ("twenty-four were", r => r.Taken = Enumerable.Range(1, 24).Select(i => "L" + i).ToList(), " It cost your realm 9,800 men and 24 lords, who are prisoners now: " + many + " and 4 more.")
                })
                    Is("battle-report.code-part", what, BattleReports.Text(R(set)), Head + "you lost." + Sides + Fell + want + " " + Later1);
            }

            public void WhoLed()
            {
                Is("battle-report.never-answered", "the commander never answered: the game's AI led, and no words are promised", BattleReports.Text(R(r => r.Answered = false)), Head + "you lost." + Sides + Fell + Cost + " Your commander never answered in it: the game's own AI led your army.");
                Is("battle-report.ending", "I left before it was decided", BattleReports.Text(R(r => { r.LeftByPlayer = true; r.Ended = "without a winner"; })), Head + "it ended without a winner." + Sides + Fell + Cost + " He left the field before it was decided. " + Later1);
            }

            public void InItsWords()
            {
                string before = Head + "you lost." + Sides + Fell + Cost;
                Is("battle-report.two-parts", "only why", BattleReports.Text(R(r => r.Why = "It was narrow.")), before + " Your commander says why: \"It was narrow.\"");
                Is("battle-report.two-parts", "only what next", BattleReports.Text(R(r => r.Next = "Boats.")), before + " Your commander says what it would take next time: \"Boats.\"");
            }

            public void LaterOn()
            {
                const string head = "Your commander on the battle at Osgiliath [town_V2], Autumn 3, 1089, 14:00 (lost).";
                Is("battle-report.words-later", "both", BattleReports.Later(R(r => { r.Why = "It was narrow."; r.Next = "Boats."; })), head + " Why it went so: \"It was narrow.\" What it would take next time: \"Boats.\"");
                Is("battle-report.words-later", "only why", BattleReports.Later(R(r => r.Why = "It was narrow.")), head + " Why it went so: \"It was narrow.\"");
                Is("battle-report.words-later", "only what next", BattleReports.Later(R(r => r.Next = "Boats.")), head + " What it would take next time: \"Boats.\"");
                Check(BattleReports.Later(R()) == null, "contract 3, Later: without words there is nothing to tell");
            }

            // ---------- 4. the book ----------

            /// <summary>One campaign of its own: a session S1, in which everything happens, and saves that can be loaded.</summary>
            private sealed class Game
            {
                public string Name, Dir, File;
                public History Now;
                private int _loads = 1;
                public Game(string root, int n)
                {
                    Name = "camp" + n; Dir = Path.Combine(root, Name); Directory.CreateDirectory(Dir);
                    File = Path.Combine(Dir, "battle_reports.jsonl");
                    Now = History.Of("S1", 100, null, Dir, true);
                }
                public BattleReportBook Open() => new BattleReportBook(File, Name, Now);
                public void Save(string name, double hours) => System.IO.File.AppendAllText(History.NotesFile(Dir), Json.Line(Now.NoteFor(name, hours)) + "\n");
                public BattleReportBook Load(string name, double hours) { Now = History.Of("S" + ++_loads, hours, name, Dir, false); return Open(); }
                public string Load1 => Now.Load;
            }
            private Game New() { Directory.CreateDirectory(_root); return new Game(_root, ++_campaigns); }
            private static BattleReport Of(Game g, string battle, double hours = 110, string ended = "lost", bool answered = true, string realm = "rhun", int minutes = 0) =>
                R(r => { r.Battle = battle; r.Campaign = g.Name; r.Realm = realm; r.Load = g.Load1; r.Hours = hours; r.Wall = Wall(DateTimeOffset.Now.AddMinutes(minutes)); r.Ended = ended; r.Answered = answered; r.Where = "at place " + battle; });
            private static void Speaks(Game g, BattleReportBook b, string battle, string why = "It was narrow.", string next = "Boats.", double hours = 112) => b.Words(battle, why, next, hours, g.Load1, Wall(DateTimeOffset.Now));
            private static void Tells(Game g, BattleReportBook b, BattleTelling t, double hours = 111, int poke = 214) => b.Told(t, poke, hours, g.Load1, Wall(DateTimeOffset.Now));
            private static string Show(IEnumerable<BattleTelling> d) => d == null ? "null" : !d.Any() ? "nothing" : string.Join("; ", d.Select(t => t.Battle + " " + t.Part + " " + t.Wakes));
            private static bool Gives(List<BattleTelling> d, string battle, string part, BattleWaking wakes) => d != null && d.Count == 1 && d[0].Battle == battle && d[0].Part == part && d[0].Wakes == wakes;

            public void WhatIsDue()
            {
                foreach (var (ended, first, second) in new[] { ("lost", BattleWaking.Soon, BattleWaking.Late), ("broken off", BattleWaking.Soon, BattleWaking.Late), ("without a winner", BattleWaking.Soon, BattleWaking.Late), ("won", BattleWaking.No, BattleWaking.No) })
                {
                    Game g = New();
                    BattleReportBook b = g.Open();
                    Check(b.Due("rhun").Count == 0, "contract 4: nothing has been fought: nothing is due");
                    BattleReport r = Of(g, "B1", ended: ended);
                    b.Over(r);
                    List<BattleTelling> d = b.Due("rhun");
                    Check(Gives(d, "B1", "battle", first) && d[0].Text == BattleReports.Text(r), "battle-report.together: a battle, " + ended + ", and no words yet: code's part goes at the next hour; it " + (first == BattleWaking.No ? "goes along with the next message" : "wakes the agent") + " (" + Show(d) + ")");
                    if (d.Count != 1) continue;
                    Tells(g, b, d[0]);
                    Check(b.Due("rhun").Count == 0, "contract 4: until the words come nothing more is due");
                    Speaks(g, b, "B1");
                    d = b.Due("rhun");
                    Check(Gives(d, "B1", "words", second) && d[0].Text == BattleReports.Later(b.Held[0]) && d[0].Text.Contains("It was narrow."), "battle-report.words-later: the words come then: they " + (second == BattleWaking.No ? "go along, and never wake it" : "go along, and wake it by themselves after a while") + " (" + Show(d) + ")");
                    if (d.Count == 1) Tells(g, b, d[0], 113);
                    Check(b.Due("rhun").Count == 0, "contract 4: both are told: nothing more");
                    // the words were there first
                    g = New();
                    b = g.Open();
                    b.Over(Of(g, "B1", ended: ended));
                    Speaks(g, b, "B1");
                    d = b.Due("rhun");
                    Check(Gives(d, "B1", "both", first) && d[0].Text.Contains("Your commander says why: \"It was narrow.\"") && !d[0].Text.Contains("later message"), "battle-report.together: " + ended + ", and the words are there by then: both parts go together (" + Show(d) + ")");
                    if (d.Count == 1) Tells(g, b, d[0]);
                    Check(b.Due("rhun").Count == 0 && g.Open().Due("rhun").Count == 0, "contract 4: told together, nothing comes later");
                }
                Game n = New();
                BattleReportBook c = n.Open();
                c.Over(Of(n, "B1", answered: false));
                List<BattleTelling> e = c.Due("rhun");
                Check(Gives(e, "B1", "battle", BattleWaking.Soon) && e[0].Text.Contains("never answered in it") && !e[0].Text.Contains("later message"), "battle-report.never-answered: code's part goes alone and at once, and says that the game's AI led (" + Show(e) + ")");
            }

            public void GivenOnce()
            {
                Game g = New();
                BattleReportBook b = g.Open();
                b.Over(Of(g, "B1"));
                int first = b.Due("rhun").Count, second = b.Due("rhun").Count;
                Check(first == 1 && second == 0, "contract 4: given once, though the message that holds it isn't written yet (" + first + ", " + second + ")");
                Check(g.Open().Due("rhun").Count == 1, "contract 4: a book opened anew gives it again, for nobody was told");
                Speaks(g, b, "B1");
                Check(Gives(b.Due("rhun"), "B1", "words", BattleWaking.Late), "contract 4: given but not told, and the words come: only they are due from this book");
                // two at once, oldest first
                g = New(); b = g.Open();
                b.Over(Of(g, "B2", 115)); b.Over(Of(g, "B1", 110)); b.Over(Of(g, "B3", 120, "won"));
                List<BattleTelling> d = b.Due("rhun");
                Check(string.Join(",", d.Select(t => t.Battle)) == "B1,B2,B3" && d.Select(t => t.Wakes).SequenceEqual(new[] { BattleWaking.Soon, BattleWaking.Soon, BattleWaking.No }), "contract 4: several battles, the oldest first, each with its own right to wake (" + Show(d) + ")");
                Check(string.Join(",", b.Held.Select(r => r.Battle)) == "B1,B2,B3", "contract 4, Held: the oldest first (" + string.Join(",", b.Held.Select(r => r.Battle)) + ")");
            }

            public void WhoseBattle()
            {
                Game g = New();
                BattleReportBook b = g.Open();
                b.Over(Of(g, "B1")); b.Over(Of(g, "B2", realm: "mordor"));
                Check(b.Due("harad").Count == 0 && Gives(b.Due("mordor"), "B2", "battle", BattleWaking.Soon) && Gives(b.Due("rhun"), "B1", "battle", BattleWaking.Soon), "battle-report.goes-up: each report goes to the realm its commander served, and to no other");
                b.Over(R(r => { r.Battle = "B1"; r.Campaign = g.Name; r.Load = g.Load1; r.Ended = "won"; }));
                Check(b.Held.Count == 2 && b.Held.First(r => r.Battle == "B1").Ended == "lost", "contract 4, Over: a battle of that name is there already: nothing changes");
            }

            public void Missing()
            {
                Game g = New();
                BattleReportBook b = g.Open();
                for (int i = 1; i <= 14; i++) b.Over(Of(g, "B" + i.ToString("00"), 100 + i, answered: i != 13));
                Speaks(g, b, "B12");
                string got = string.Join(",", b.Missing.OrderBy(x => x));
                Check(b.Missing.Count <= 10 && b.Missing.Contains("B14") && b.Missing.Contains("B11") && !b.Missing.Contains("B12") && !b.Missing.Contains("B13") && !b.Missing.Contains("B01") && !b.Missing.Contains("B02"), "contract 4, Missing: of the newest ten those that were answered in and have no words yet (" + got + ")");
            }

            public void WordsOnce()
            {
                Game g = New();
                BattleReportBook b = g.Open();
                Speaks(g, b, "B1");
                b.Over(Of(g, "B1"));
                Check(b.Held[0].Why == null, "contract 4, Words: for a battle the book doesn't hold they are nothing");
                Speaks(g, b, "B1", "First.", null);
                Speaks(g, b, "B1", "Second.", "Third.");
                BattleReport r = g.Open().Held.Single();
                Check(b.Held[0].Why == "First." && b.Held[0].Next == null && r.Why == "First." && r.Next == null, "contract 4, Words: the first ones stand, also when the file is read again (" + Q(r.Why) + ", " + Q(r.Next) + ")");
            }

            public void TheFile()
            {
                Game g = New();
                BattleReportBook b = g.Open();
                b.Over(Of(g, "B1"));
                string[] one = File.ReadAllLines(g.File);
                Speaks(g, b, "B1");
                Tells(g, b, b.Due("rhun")[0]);
                string[] all = File.ReadAllLines(g.File);
                Check(all.Length == 3 && all[0] == one[0], "battle-report.kept: the battle, the words and the telling, a line each, and no line is ever changed (" + all.Length + " lines)");
                JObject x = JObject.Parse(all[0]), w = JObject.Parse(all[1]), t = JObject.Parse(all[2]);
                Check((string)x["type"] == "battle" && (string)x["battle"] == "B1" && (string)x["campaign"] == g.Name && (string)x["realm"] == "rhun" && (string)x["load"] == "S1" && (double)x["hours"] == 110 && x["wall"] != null && x["ended_utc"] != null && (int)x["own_men"] == 11772 && (int)x["their_men"] == 3692 && (int)x["fallen"] == 3012
                      && (int)x["ran_off"] == 420 && (int)x["never_came"] == 5500 && (int)x["their_fallen"] == 812 && (int)x["lost"] == 9800 && x["taken"].Count() == 3 && (string)x["ended"] == "lost" && (bool)x["answered"] && (string)x["leader"] == "Khamûl" && (string)x["side"] == "attacker" && (string)x["kind"] == "field battle", "contract 4, the file: a battle under the contract's names (" + all[0] + ")");
                Check(x["word"] == null && x["rests"] == null && x["why"] == null && x["ai_from"] == null, "contract 4, the file: what it doesn't have is left out");
                Check((string)w["type"] == "words" && (string)w["battle"] == "B1" && (string)w["why"] == "It was narrow." && (string)w["next"] == "Boats." && (double)w["hours"] == 112 && w["load"] != null && w["wall"] != null && (string)w["campaign"] == g.Name, "contract 4, the file: its words (" + all[1] + ")");
                Check((string)t["type"] == "told" && (string)t["battle"] == "B1" && (string)t["part"] == "both" && (int)t["poke"] == 214 && (double)t["hours"] == 111 && t["load"] != null && t["wall"] != null, "contract 4, the file: and that it was told, in which message (" + all[2] + ")");
                BattleReport r = g.Open().Held.Single();
                Check(BattleReports.Text(r) == BattleReports.Text(b.Held[0]), "battle-report.kept: read again, the report has the same words");
            }

            public void OddLines()
            {
                Game g = New();
                BattleReportBook b = g.Open();
                b.Over(Of(g, "B1"));
                string good = File.ReadAllLines(g.File)[0];
                JObject other = JObject.Parse(good); other["campaign"] = "another"; other["battle"] = "B9";
                File.WriteAllText(g.File, "rubbish\n" + good.Substring(0, 40) + "\n\n[1, 2]\n{\"type\": \"battle\"}\n{\"type\": \"something new\", \"battle\": \"B1\"}\n" + other.ToString(Newtonsoft.Json.Formatting.None) + "\n" + good + "\n{\"type\": \"words\", \"battle\": \"B1\"");
                b = g.Open();
                Check(b.Held.Count == 1 && b.Held[0].Battle == "B1" && b.Held[0].Why == null, "contract 4, the file: lines that can't be read and those of another campaign are passed over (" + string.Join(",", b.Held.Select(r => r.Battle)) + ")");
                b.Over(Of(g, "B2", 118));
                Check(g.Open().Held.Count == 2, "contract 4, the file: and what is added after half a line can be read (" + g.Open().Held.Count + ")");
            }

            public void NothingKept()
            {
                var b = new BattleReportBook(null, "camp", new History { Load = "S1", Before = new List<HistoryStep>() });
                b.Over(R());
                List<BattleTelling> d = b.Due("rhun");
                Check(d.Count == 1, "contract 4: without a file nothing is kept, and the report goes all the same (" + Show(d) + ")");
                b.Told(d[0], 1, 111, "S1", Wall(DateTimeOffset.Now)); b.Words("20261230-212335", "a", "b", 112, "S1", Wall(DateTimeOffset.Now));
                Check(b.Due("rhun").Count == 1, "contract 4: and so do the words");
            }

            // ---------- what a load does ----------

            public void SavedBefore()
            {
                foreach (double hours in new[] { 109d, 110 })
                {
                    Game g = New();
                    g.Save("save", hours);
                    System.Threading.Thread.Sleep(30);
                    BattleReportBook b = g.Open();
                    b.Over(Of(g, "B1", 110));
                    Tells(g, b, b.Due("rhun")[0]);
                    b = g.Load("save", hours);
                    Check(b.Held.Count == 0 && b.Due("rhun").Count == 0 && b.Page("rhun") == null && b.Missing.Count == 0, "battle-report.undone: a save from before the battle" + (hours == 110 ? ", in its very hour," : "") + " is loaded: nothing of it is left (" + b.Held.Count + " held)");
                    Speaks(g, b, "B1");
                    Check(b.Held.Count == 0 && b.Due("rhun").Count == 0 && g.Open().Held.Count == 0, "battle-report.undone: its words come only now: they are thrown away");
                }
            }

            public void SavedAfter()
            {
                foreach (bool words in new[] { false, true })
                {
                    Game g = New();
                    BattleReportBook b = g.Open();
                    b.Over(Of(g, "B1", 110, minutes: -2));
                    g.Save("save", 111);
                    System.Threading.Thread.Sleep(30);
                    Tells(g, b, b.Due("rhun")[0], 112);
                    if (words) { Speaks(g, b, "B1", hours: 113); Tells(g, b, b.Due("rhun")[0], 114); }
                    List<BattleTelling> d = g.Load("save", 111).Due("rhun");
                    Check(Gives(d, "B1", words ? "both" : "battle", BattleWaking.Soon), "battle-report.told-again: a save between the battle and the message is loaded: it is told again as if for the first time" + (words ? ", with the words that are known by now" : "") + ", and wakes (" + Show(d) + ")");
                }
            }

            public void ToldInTheSave()
            {
                Game g = New();
                BattleReportBook b = g.Open();
                b.Over(Of(g, "B1", 110, minutes: -3));
                b.Told(b.Due("rhun")[0], 7, 111, "S1", Wall(DateTimeOffset.Now.AddMinutes(-2)));
                g.Save("between", 112);
                System.Threading.Thread.Sleep(30);
                Speaks(g, b, "B1", hours: 113);
                Tells(g, b, b.Due("rhun")[0], 114);
                g.Save("after", 115);
                System.Threading.Thread.Sleep(30);
                List<BattleTelling> d = g.Load("between", 112).Due("rhun");
                Check(d.Count == 1 && d[0].Part == "words" && d[0].Wakes != BattleWaking.Soon, "battle-report.told-again: a save after code's part was told, and before the words were: only the words come (" + Show(d) + ")");
                d = g.Load("after", 115).Due("rhun");
                Check(d.Count == 0 && g.Open().Held.Count == 1, "contract 4: a save after both: nothing is told again, and the battle stands (" + Show(d) + ")");
            }

            public void OtherBranch()
            {
                // two games out of one save: in each a battle of the same hour
                Game g = New();
                g.Save("save", 105);
                System.Threading.Thread.Sleep(30);
                BattleReportBook b = g.Open();
                b.Over(Of(g, "B1", 110));
                g.Save("first", 112);
                System.Threading.Thread.Sleep(30);
                b = g.Load("save", 105);
                b.Over(Of(g, "B2", 110));
                Check(b.Held.Single().Battle == "B2", "battle-report.undone: the save is loaded and another battle fought: only that one stands (" + string.Join(",", b.Held.Select(r => r.Battle)) + ")");
                b = g.Load("first", 112);
                Check(b.Held.Single().Battle == "B1", "battle-report.undone: the first game is loaded again: the first battle stands, and not the second (" + string.Join(",", b.Held.Select(r => r.Battle)) + ")");
            }

            public void OtherRealms()
            {
                Game g = New();
                BattleReportBook b = g.Open();
                b.Over(Of(g, "B1", 110, "broken off", minutes: -2));
                const string text = "Lords of yours retreated with Khamûl's army from the human player at Osgiliath [town_V2], Autumn 3, 1089, 14:00. Your orders rest.";
                var line = new JObject { ["type"] = "rests", ["battle"] = "B1", ["campaign"] = g.Name, ["realm"] = "harad", ["text"] = text, ["load"] = "S1", ["wall"] = Wall(DateTimeOffset.Now.AddMinutes(-1)), ["hours"] = 110 };
                File.AppendAllText(g.File, line.ToString(Newtonsoft.Json.Formatting.None) + "\n");
                g.Save("save", 111);
                System.Threading.Thread.Sleep(30);
                b = g.Open();
                List<BattleTelling> d = b.Due("harad");
                Check(d.Count == 1 && d[0].Part == "rests" && d[0].Wakes == BattleWaking.No && d[0].Text == text, "battle-report.others-rest: another realm's lords retreated beside them: its agent gets that one line with its next message (" + Show(d) + ")");
                Check(b.Held.Count == 1 && b.Page("harad") == null && !b.Missing.Contains("harad"), "battle-report.others-rest: and not the report: no battle of its own, no page");
                if (d.Count != 1) return;
                Tells(g, b, d[0], 112);
                Check(b.Due("harad").Count == 0 && g.Open().Due("harad").Count == 0, "contract 4: told once");
                Check(Gives(b.Due("rhun"), "B1", "battle", BattleWaking.Soon), "contract 4: and that told nothing to the commander's own realm");
                d = g.Load("save", 111).Due("harad");
                Check(d.Count == 1 && d[0].Part == "rests", "contract 4: a save from before that message is loaded: it is told again (" + Show(d) + ")");
            }

            // ---------- the page ----------

            public void ThePage()
            {
                Game g = New();
                BattleReportBook b = g.Open();
                Check(b.Page("rhun") == null, "contract 5: without a battle there is no page");
                for (int i = 1; i <= 13; i++) b.Over(Of(g, "B" + i.ToString("00"), 100 + i, realm: i == 5 ? "mordor" : "rhun"));
                Speaks(g, b, "B13");
                string[] lines = (b.Page("rhun") ?? "").Replace("\r", "").TrimEnd().Split('\n');
                string[] rows = lines.Where(l => l.StartsWith("- ")).ToArray();
                Check(lines[0] == "YOUR COMMANDER'S REPORTS ON BATTLES AGAINST THE HUMAN PLAYER (newest first)" && rows.Length == 10 && lines.Last() == "(2 older battles are left out here.)", "battle-report.page-most: twelve battles of this realm: the newest ten, and how many are left out (" + rows.Length + "; " + lines.Last() + ")");
                Check(rows[0].Contains("place B13") && rows[1].Contains("place B12") && rows[9].Contains("place B03") == false && rows[9].Contains("place B0") && !rows.Any(r => r.Contains("place B05")), "battle-report.page: the newest first, and none of another realm (" + rows[0].Substring(0, 40) + " ... " + rows[9].Substring(0, 40) + ")");
                Check(rows[0] == "- " + BattleReports.Text(b.Held.First(r => r.Battle == "B13")) && rows[0].Contains("It was narrow."), "battle-report.page: whole, with the commander's words, also those not told yet");
                Check((b.Page("mordor") ?? "").Contains("place B05"), "battle-report.page: the other realm has its own");
            }

            // ---------- by chance ----------

            /// <summary>Two hundred games by chance, with saves, loads and new starts: what a realm's agent has been told in the game now running is each battle that stands in it once, and each battle's words once.</summary>
            public void ByChance()
            {
                var rnd = new Random(77); int wrong = 0, loads = 0; string first = null;
                for (int k = 0; k < 60; k++)
                {
                    Game g = New();
                    BattleReportBook b = g.Open();
                    double hour = 100; int battles = 0;
                    var now = new State(); var saves = new Dictionary<string, (double Hour, State S)>(); var spoken = new HashSet<string>();
                    for (int step = 0; step < 25; step++)
                    {
                        hour += rnd.Next(3);
                        System.Threading.Thread.Sleep(2);
                        switch (rnd.Next(7))
                        {
                            case 0: case 1: { string n = "B" + ++battles; b.Over(Of(g, n, hour, new[] { "lost", "won", "broken off" }[rnd.Next(3)])); now.Fought.Add(n); break; }
                            case 2: foreach (string m in b.Missing.Take(1).ToList()) { Speaks(g, b, m, "why " + m, "next " + m, hour); spoken.Add(m); } break;
                            case 3: case 4:
                                foreach (BattleTelling t in b.Due("rhun")) { Tells(g, b, t, hour); if (t.Part != "words") now.Told.Add(t.Battle); if (t.Part != "battle") now.Words.Add(t.Battle); }
                                break;
                            case 5: { string n = "save" + step; System.Threading.Thread.Sleep(15); g.Save(n, hour); saves[n] = (hour, now.Copy()); System.Threading.Thread.Sleep(15); break; }
                            default:
                                if (saves.Count == 0) { b = g.Open(); break; }
                                string s = saves.Keys.ElementAt(rnd.Next(saves.Count)); hour = saves[s].Hour; now = saves[s].S.Copy(); b = g.Load(s, hour); loads++; break;
                        }
                        string held = string.Join(",", b.Held.Select(r => r.Battle).OrderBy(x => x)), want = string.Join(",", now.Fought.OrderBy(x => x));
                        if (held != want) { wrong++; first = first ?? "game " + k + ", step " + step + ": it holds " + held + " and not " + want; break; }
                    }
                    var due = g.Open().Due("rhun");
                    string all = string.Join(",", due.Select(t => t.Battle + " " + t.Part).OrderBy(x => x));
                    string should = string.Join(",", now.Fought.Where(n => !now.Told.Contains(n) || spoken.Contains(n) && !now.Words.Contains(n)).Select(n => n + " " + (now.Told.Contains(n) ? "words" : spoken.Contains(n) ? "both" : "battle")).OrderBy(x => x));
                    if (all != should) { wrong++; first = first ?? "game " + k + ": at its end " + Q(all) + " is due and not " + Q(should); }
                }
                Check(wrong == 0 && loads > 60, "battle-report.told-again: sixty games by chance with " + loads + " loads: what stands and what is still to be told is right each time (" + wrong + " otherwise" + (first == null ? "" : ", first " + first) + ")");
            }
            private sealed class State
            {
                public HashSet<string> Fought = new HashSet<string>(), Told = new HashSet<string>(), Words = new HashSet<string>();
                public State Copy() => new State { Fought = new HashSet<string>(Fought), Told = new HashSet<string>(Told), Words = new HashSet<string>(Words) };
            }
        }
    }
}
