using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace ShapedBench
{
    /// <summary>What the realm's agent reads of a battle its commander led (contract battle-report): the sentences, the book with what a load does to it, and the way to the agent.</summary>
    internal static class ReportChecks
    {
        internal static void All()
        {
            string dir = Path.Combine(Path.GetTempPath(), "report-checks-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try { Words(); Endings(); Book(dir); Loads(dir); Files(dir); Desk(dir); }
            finally { BattleReportDesk.Reset(null, null, null, 0); try { Directory.Delete(dir, true); } catch (IOException) { } }
        }

        internal static BattleReport One(string name = "20261230-212335", double hours = 2192540.4, string load = "L1", string wall = "2026-12-30 21:23:35.120+03:00") => new BattleReport
        {
            Battle = name, Campaign = "camp", Realm = "rhun", Load = load, Wall = wall, Hours = hours, Date = "Autumn 3, 1089, 14:00", EndedUtc = "2026-12-30T19:41:07Z", Where = "at Osgiliath [town_V2]", Kind = BattleKinds.Field, Side = "attacker",
            Leader = "Khamûl", OwnMen = 11772, TheirMen = 3692, Fallen = 3012, RanOff = 420, NeverCame = 5500, TheirFallen = 812, Lost = 9800, Taken = { "A", "B", "C" }, Ended = BattleReports.Lost, Answered = true
        };

        private static void Is(string what, string told, string wanted) => Check.That(what, told == wanted, told == wanted ? null : told ?? "null");

        private static void Words()
        {
            const string head = "The battle at Osgiliath [town_V2], Autumn 3, 1089, 14:00 (field battle), which the human player fought in person: you lost. You were the attacker, under Khamûl, with 11,772 men against 3,692. "
                + "Yours: 3,012 fell, 420 ran off in panic, 5,500 never came in. Theirs: 812 fell. It cost your realm 9,800 men and 3 lords, who are prisoners now: A, B and C. ";
            BattleReport r = One();
            Is("a lost battle", BattleReports.Text(r), head + "Your commander's own words on it come with a later message, if it writes any.");
            r.Why = "They held the \"bridge\"."; r.Next = "More archers.";
            Is("with the commander's words", BattleReports.Text(r), head + "Your commander says why: \"They held the \"bridge\".\" And what it would take next time: \"More archers.\"");
            Is("its words later", BattleReports.Later(r), "Your commander on the battle at Osgiliath [town_V2], Autumn 3, 1089, 14:00 (lost). Why it went so: \"They held the \"bridge\".\" What it would take next time: \"More archers.\"");
            r.Why = null;
            Is("only what it would take", BattleReports.Text(r), head + "Your commander says what it would take next time: \"More archers.\"");
            Is("and later", BattleReports.Later(r), "Your commander on the battle at Osgiliath [town_V2], Autumn 3, 1089, 14:00 (lost). What it would take next time: \"More archers.\"");
            r.Next = null;
            Check.That("no words, nothing for later", BattleReports.Later(r) == null);
            r.Rests = "Your orders rest."; r.LeftByPlayer = true; r.AiFrom = 1640.4; r.Word = "Your word for the whole realm counted in it.";
            Is("what rests, that I left, the game's AI and the word, in this order", BattleReports.Text(r), head + "Your orders rest. He left the field before it was decided. From 1,640 s into the battle on the game's own AI led your army. "
                + "Your word for the whole realm counted in it. Your commander's own words on it come with a later message, if it writes any.");
            r = One();
            r.Answered = false; r.AiFrom = 12;
            Is("never answered", BattleReports.Text(r), head + "Your commander never answered in it: the game's own AI led your army.");
            r = new BattleReport { Battle = "b", Where = "at the spot 4 west of Osgiliath [p412_388]", Date = "D", Kind = "field battle", Side = "attacker", Leader = "Khamûl", OwnMen = 5, Fallen = 0, Ended = BattleReports.Undecided, Answered = true, Why = "x" };
            Is("what isn't known is left out", BattleReports.Text(r), "The battle at the spot 4 west of Osgiliath [p412_388], D (field battle), which the human player fought in person: it ended without a winner. You were the attacker, under Khamûl. Yours: 0 fell. Your commander says why: \"x\"");
            r = One();
            r.Taken = new List<string> { "A" };
            Check.That("one lord", BattleReports.Text(r).Contains("It cost your realm 9,800 men and 1 lord, who is a prisoner now: A. "));
            r.Taken = Enumerable.Range(1, 24).Select(i => "L" + i).ToList();
            Check.That("twenty names at most", BattleReports.Text(r).Contains(" and 24 lords, who are prisoners now: L1, ") && BattleReports.Text(r).Contains("L19, L20 and 4 more. "), BattleReports.Text(r));
            Check.That("its place, and none in the open", BattleReports.PlaceOf(One()) == "town_V2" && BattleReports.PlaceOf(new BattleReport { Where = "at the spot 4 west of Osgiliath [p412_388]" }) == null && BattleReports.PlaceOf(null) == null);
            Is("the line for others", BattleReports.OthersRest(One(), "Your orders rest."), "Lords of yours retreated with Khamûl's army from the human player at Osgiliath [town_V2], Autumn 3, 1089, 14:00. Your orders rest.");
            Check.That("and none when nothing rests", BattleReports.OthersRest(One(), null) == null);

            string many = string.Join(" ", Enumerable.Repeat("word", 200)), cut = BattleReports.Cut(many);
            Check.That("a long text is cut at the end of a word and marked", cut.EndsWith("word (cut here)") && cut.Length <= 600 + 11 && cut.Length > 580, cut.Length);
            Check.That("line breaks become spaces, and nothing is null", BattleReports.Cut(" a\r\nb\nc ") == "a b c" && BattleReports.Cut(" \n ") == null && BattleReports.Cut(null) == null && BattleReports.Cut(new string('x', 600)).Length == 600 && BattleReports.Cut(new string('x', 700)) == new string('x', 600) + " (cut here)");
        }

        private static void Endings()
        {
            Check.That("won, broken off, lost, without a winner", new[] { BattleReports.Ending(true, true, true), BattleReports.Ending(true, false, true), BattleReports.Ending(false, false, true), BattleReports.Ending(true, false, false), BattleReports.Ending(false, false, false) }
                .SequenceEqual(new[] { "won", "broken off", "broken off", "lost", "without a winner" }));
            BattleReport r = One();
            foreach (var x in new[] { new[] { "won", "you won" }, new[] { "broken off", "your commander broke it off and retreated" } })
            {
                r.Ended = x[0];
                Check.That("told as " + x[0], BattleReports.Text(r).Contains("which the human player fought in person: " + x[1] + ". "));
            }
        }

        // ---------------------------------------------------------------- the book

        private static History Now(string load) => new History { Load = load, Before = new List<HistoryStep>() };
        /// <summary>The history of a game loaded from a save that session was made in.</summary>
        private static History After(string load, string was, double until, string wall) => new History { Load = load, Before = new List<HistoryStep> { new HistoryStep { Load = was, Until = until, Wall = WallTime.Parse(wall) } } };

        private static string Of(List<BattleTelling> l) => string.Join(", ", l.Select(t => t.Battle.Substring(0, Math.Min(2, t.Battle.Length)) + " " + t.Part + " " + t.Wakes));

        private static void Book(string dir)
        {
            var b = new BattleReportBook(null, "camp", Now("L1"));
            BattleReport won = One("b2", 20), other = One("b3", 5), lost = One("b1", 10);
            won.Ended = BattleReports.Won;
            other.Realm = "orcs";
            foreach (BattleReport r in new[] { won, lost, other }) b.Over(r);
            b.Over(new BattleReport { Battle = "b1", Campaign = "camp", Realm = "orcs" });
            Check.That("the oldest first, and the same battle once", string.Join(" ", b.Held.Select(r => r.Battle)) == "b3 b1 b2" && b.Held[1].Realm == "rhun");
            Check.That("a battle of another campaign isn't taken in", Quiet(() => b.Over(new BattleReport { Battle = "b9", Campaign = "other", Realm = "rhun" })) && b.Held.Count == 3);
            Check.That("a battle goes out at once, without its words; only one that wasn't won wakes", Of(b.Due("rhun")) == "b1 battle Soon, b2 battle No");
            Check.That("each part once", b.Due("rhun").Count == 0 && b.Due("nobody").Count == 0 && b.Due(null).Count == 0);
            b.Words("b1", "why", null, 11, "L1", "w");
            b.Words("b2", "why", "next", 11, "L1", "w");
            b.Words("b1", "another", "x", 11, "L1", "w");
            b.Words("nobody's", "why", "next", 11, "L1", "w");
            b.Words("b3", " ", "", 11, "L1", "w");
            List<BattleTelling> later = b.Due("rhun");
            Check.That("the words later: within the hours news may wait, and for a won one not at all", Of(later) == "b1 words Late, b2 words No" && later[0].Text == BattleReports.Later(b.Held[1]) && later[0].Text.Contains("\"why\""), Of(later));
            Check.That("then nothing more", b.Due("rhun").Count == 0);
            b.Words("b3", "why", null, 11, "L1", "w");
            Check.That("with its words there, both go together and wake at once", Of(b.Due("orcs")) == "b3 both Soon");

            for (int i = 0; i < 13; i++) { BattleReport r = One("m" + i.ToString("00"), 100 + i); r.Answered = i != 12; b.Over(r); }
            Check.That("the newest ten that were answered in are looked after", string.Join(" ", b.Missing) == "m02 m03 m04 m05 m06 m07 m08 m09 m10 m11", string.Join(" ", b.Missing));
            string[] page = b.Page("rhun").Split('\n');
            Check.That("the page has the newest ten, whole, and says how many are left out", page[0] == "YOUR COMMANDER'S REPORTS ON BATTLES AGAINST THE HUMAN PLAYER (newest first)" && page.Length == 12 && page[1] == "- " + BattleReports.Text(b.Held.Last()) && page[11] == "(5 older battles are left out here.)", page.Last());
            Check.That("no page without a battle of that realm", b.Page("nobody") == null && b.Page(null) == null && b.Page("orcs").Split('\n').Length == 2);
            Check.That("the ids its agent may know from it", b.Ids("rhun").Contains("town_V2") && !b.Ids("nobody").Any());
        }

        private static bool Quiet(Action a) { try { a(); return true; } catch (Exception) { return false; } }

        /// <summary>The contract's table on what a load does, and the traps beside it.</summary>
        private static void Loads(string dir)
        {
            string file = Path.Combine(dir, "loads.jsonl");
            const string W0 = "2026-12-30 21:23:35.120+03:00";
            var b = new BattleReportBook(file, "camp", Now("L1"));
            b.Over(One("b1", 100, "L1", W0));

            // before the battle, in the same hour of the campaign: only the clock on the wall tells them apart
            var before = new BattleReportBook(file, "camp", After("L2", "L1", 100, "2026-12-30 21:20:00.000+03:00"));
            before.Words("b1", "why", "next", 101, "L2", W0);
            Check.That("a save made before the battle, in the same hour: nothing of it, and its words come to nothing", before.Held.Count == 0 && before.Missing.Count == 0 && before.Due("rhun").Count == 0 && before.Page("rhun") == null && !File.ReadAllText(file).Contains("\"words\""));

            // after the battle, before its message
            List<BattleTelling> given = b.Due("rhun");
            History after = After("L3", "L1", 100.3, "2026-12-30 21:45:00.000+03:00");
            var again = new BattleReportBook(file, "camp", after);
            Check.That("a save made before its message was written: it goes out anew and wakes as at first, though a notice had been made", given.Count == 1 && Of(again.Due("rhun")) == "b1 battle Soon", Of(given));
            b.Words("b1", "why", "next", 101, "L1", "2026-12-30 21:50:00.000+03:00");
            again = new BattleReportBook(file, "camp", after);
            Check.That("with its words, when they are known by now, though they came after the save", Of(again.Due("rhun")) == "b1 both Soon");

            // after code's part was told, before the words were
            b.Told(given[0], 12, 101, "L1", "2026-12-30 21:46:00.000+03:00");
            again = new BattleReportBook(file, "camp", After("L4", "L1", 101, "2026-12-30 21:48:00.000+03:00"));
            Check.That("a save made after code's part was told: only the words", Of(again.Due("rhun")) == "b1 words Late");
            again = new BattleReportBook(file, "camp", After("L4", "L1", 101, "2026-12-30 21:45:30.000+03:00"));
            Check.That("one made in the same hour just before that message: all of it anew", Of(again.Due("rhun")) == "b1 both Soon");

            // after both
            b.Told(b.Due("rhun")[0], 13, 102, "L1", "2026-12-30 21:52:00.000+03:00");
            again = new BattleReportBook(file, "camp", After("L5", "L1", 102.5, "2026-12-30 21:55:00.000+03:00"));
            Check.That("a save made after both: nothing more, and the page has it whole", again.Due("rhun").Count == 0 && again.Page("rhun").Contains("\"why\"") && again.Missing.Count == 0);
            // told again after a load counts for the saves of that game, and the older save still tells it anew
            given = again.Due("rhun");
            var third = new BattleReportBook(file, "camp", after);
            third.Told(third.Due("rhun")[0], 20, 100.5, "L3", "2026-12-30 22:00:00.000+03:00");
            var fourth = new BattleReportBook(file, "camp", new History { Load = "L6", Before = new List<HistoryStep>(after.Before) { new HistoryStep { Load = "L3", Until = 101, Wall = WallTime.Parse("2026-12-30 22:05:00.000+03:00") } } });
            Check.That("what was told after a load counts in a save made from there, and not in the one before it", fourth.Held.Count == 1 && fourth.Due("rhun").Count == 0 && Of(new BattleReportBook(file, "camp", After("L7", "L1", 100.3, "2026-12-30 21:45:00.000+03:00")).Due("rhun")) == "b1 both Soon");
            Check.That("a book of another campaign knows nothing of it", new BattleReportBook(file, "other", after).Held.Count == 0);

            // the line for another realm
            string line = Path.Combine(dir, "rests.jsonl");
            b = new BattleReportBook(line, "camp", Now("L1"));
            BattleReport mine = One("b1", 100, "L1", W0);
            b.Over(mine);
            b.Rests(mine, "orcs", "Lords of yours retreated.");
            b.Rests(mine, "orcs", "Twice.");
            given = b.Due("orcs");
            Check.That("another realm whose lords were there reads its line alone, and it wakes nobody", Of(given) == "b1 rests No" && given[0].Text == "Lords of yours retreated." && b.Due("orcs").Count == 0 && b.Page("orcs") == null);
            Check.That("a save before their message: it is told again", Of(new BattleReportBook(line, "camp", after).Due("orcs")) == "b1 rests No");
            b.Told(given[0], 5, 100.1, "L1", "2026-12-30 21:44:00.000+03:00");
            var held = new BattleReportBook(line, "camp", after);
            Check.That("told before the save it isn't, and the commander's realm has its own part still", held.Due("orcs").Count == 0 && Of(held.Due("rhun")) == "b1 battle Soon");
            Check.That("a save before the battle knows nothing of the line", new BattleReportBook(line, "camp", After("L2", "L1", 100, "2026-12-30 21:20:00.000+03:00")).Due("orcs").Count == 0);
        }

        private static void Files(string dir)
        {
            string file = Path.Combine(dir, "deeper", "battle_reports.jsonl");
            var b = new BattleReportBook(file, "camp", Now("L1"));
            BattleReport r = One();
            r.AiFrom = 640; r.Rests = "Your orders rest."; r.Word = "Your word.";
            b.Over(r);
            JObject o = JObject.Parse(File.ReadAllLines(file)[0]);
            Check.That("a line with the names of the fields", (string)o["type"] == "battle" && (string)o["battle"] == r.Battle && (int)o["own_men"] == 11772 && (int)o["ran_off"] == 420 && (string)o["ended"] == "lost" && (bool)o["left_by_player"] == false
                && (bool)o["answered"] && o["why"] == null && o["taken"].Count() == 3 && (double)o["ai_from"] == 640 && File.ReadAllText(file).Contains("\"ended_utc\":\"2026-12-30T19:41:07Z\"") && File.ReadAllText(file).Contains("\"wall\":\"2026-12-30 21:23:35.120+03:00\""), File.ReadAllText(file));
            b.Words(r.Battle, "why", null, 2192541, "L1", "w");
            b.Told(b.Due("rhun")[0], 214, 2192541, "L1", "w");
            string[] l = File.ReadAllLines(file);
            Check.That("words and a telling, a line each", l.Length == 3 && l[1] == "{\"type\":\"words\",\"battle\":\"20261230-212335\",\"campaign\":\"camp\",\"why\":\"why\",\"hours\":2192541.0,\"load\":\"L1\",\"wall\":\"w\"}"
                && l[2] == "{\"type\":\"told\",\"battle\":\"20261230-212335\",\"campaign\":\"camp\",\"part\":\"both\",\"poke\":214,\"hours\":2192541.0,\"load\":\"L1\",\"wall\":\"w\"}", string.Join(" | ", l.Skip(1)));
            var back = new BattleReportBook(file, "camp", Now("L1"));
            Check.That("read back it is the same", back.Held.Count == 1 && BattleReports.Text(back.Held[0]) == BattleReports.Text(b.Held[0]) && back.Held[0].EndedUtc == r.EndedUtc && back.Held[0].Wall == r.Wall && back.Due("rhun").Count == 0, back.Held.Count == 0 ? "none" : BattleReports.Text(back.Held[0]));

            // half a line of a crash, and one of no sense
            File.AppendAllText(file, "[1, 2]\n{\"type\": \"battle\", \"battle\": 7, \"campaign\": \"camp\"}\n{\"type\": \"battle\", \"battle\": \"x\", \"campaign\": \"camp\", \"load\": \"L1\", \"hours\": 1, \"own_men\": \"many\"}\n{\"type\": \"words\", \"battle\": \"202");
            back = new BattleReportBook(file, "camp", Now("L1"));
            back.Over(One("20261230-230000", 2192545));
            back = new BattleReportBook(file, "camp", Now("L1"));
            Check.That("a line that can't be read is passed over, and the next begins on one of its own", string.Join(" ", back.Held.Select(x => x.Battle)) == "20261230-212335 20261230-230000", string.Join(" ", back.Held.Select(x => x.Battle)));

            // held shut by another program: nothing is lost
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                b = new BattleReportBook(file, "camp", Now("L1"));
                b.Over(One("20261230-235000", 2192546));
                Check.That("with the file held shut a new battle is told all the same", Of(b.Due("rhun")) == "20 battle Soon");
            }
            b.Due("nobody");
            Check.That("and as soon as it opens, what was in it is there and the new line is written", b.Held.Count == 3 && new BattleReportBook(file, "camp", Now("L1")).Held.Count == 3);
        }

        // ---------------------------------------------------------------- the way to the agent

        /// <summary>With the module's own notices, news and lanes: what becomes of a report at a realm's hour.</summary>
        private static void Desk(string dir)
        {
            var config = new AgentConfig { Realm = "rhun", Mode = "live", ChannelDir = Path.Combine(dir, "channel"), Wake = "self" };
            var agent = new RealmAgent(config);
            string data = Path.Combine(dir, "data");
            History h = Now("L1");
            Brain.Reset("camp-desk", 100, new List<AgentConfig> { config, new AgentConfig { Realm = "gondor", Mode = "live", Kind = "lieutenant", ChannelDir = Path.Combine(dir, "lt") } }, null, h);
            agent = Agents.Of("rhun");
            RealmAgent mine = Agents.Of("gondor");
            BattleReportDesk.Reset(data, "camp", h, 100);
            BattleReport won = One("20261230-100002", 99), lost = One("20261230-100001", 98);
            won.Ended = BattleReports.Won;
            BattleReportDesk.Over(lost);
            BattleReportDesk.Over(won);
            BattleReportDesk.Hour(mine, 100);
            Brain.Memory m = agent.Memory;
            Check.That("my lieutenant is told nothing", mine.Memory.Pending.Count + mine.Memory.SinceLast.Count + mine.Memory.News.Count == 0 && m.Pending.Count == 0);
            BattleReportDesk.Hour(agent, 100);
            Notice n = m.Pending.SingleOrDefault();
            Check.That("a lost one is a notice that wakes at once, for that realm alone, with the place it was at", n != null && n.Kind == "battle_report" && n.News == "battle_lost" && n.Hours == 100 && n.Place == "town_V2" && n.Factions.SequenceEqual(new[] { "rhun" }) && n.Since == null
                && n.Text == BattleReports.Text(lost) && Lane(n) == "now", n?.News);
            Check.That("a won one opens the next message", m.SinceLast.SequenceEqual(new[] { BattleReports.Text(won) }) && m.News.Count == 2 && m.News[1].RecordOnly);
            Check.That("nobody else hears of it", mine.Memory.Pending.Count + mine.Memory.SinceLast.Count + mine.Memory.News.Count == 0);

            // told only with the message that holds it
            string book = Path.Combine(data, BattleReportDesk.FileName);
            BattleReportDesk.Written("rhun", 7, 100, new List<Trigger> { new Trigger { Notice = -5 } }, new List<string> { "something else" });
            BattleReportDesk.Written("gondor", 7, 100, new List<Trigger> { new Trigger { Notice = n.Id } }, m.SinceLast.ToList());
            Check.That("a message without it tells nothing", !File.ReadAllText(book).Contains("\"told\""));
            BattleReportDesk.Written("rhun", 8, 100, new List<Trigger> { new Trigger { Notice = n.Id } }, new List<string>());
            Check.That("the one that has it counts, and only for what stands in it", File.ReadAllLines(book).Count(l => l.Contains("\"told\"")) == 1 && File.ReadAllLines(book).Last().Contains("20261230-100001") && File.ReadAllLines(book).Last().Contains("\"poke\":8"));
            BattleReportDesk.Written("rhun", 9, 101, null, m.SinceLast.ToList());
            Check.That("and the other part with its own message", File.ReadAllLines(book).Last().Contains("20261230-100002") && File.ReadAllLines(book).Last().Contains("\"poke\":9"));
            m.Pending.Clear();
            m.SinceLast.Clear();

            // the commander's words, laid down by the battle room
            foreach (string b in new[] { "20261230-100001", "20261230-100002" })
            {
                Directory.CreateDirectory(Path.Combine(BattleOptions.Folder, b));
                File.WriteAllText(Path.Combine(BattleOptions.Folder, b, "report.json"), "{\"battle\": \"" + b + "\", \"why\": \"because\", \"at\": \"2026-12-30T21:00:00+03:00\"}");
            }
            try
            {
                BattleReportDesk.Hour(agent, 102);
                n = m.Pending.SingleOrDefault();
                Check.That("its words come at the next hour, and may wait like other news", n != null && n.News == "battle_words" && Lane(n) == "wait" && n.Text.StartsWith("Your commander on the battle at Osgiliath") && n.Text.Contains("\"because\""), n?.Text);
                Check.That("which are six hours of the map", WakeRules.WaitHours == BattleReports.WordsWait);
                Check.That("those on a won one open the next message", m.SinceLast.Count == 1 && m.SinceLast[0].Contains("(won)"));
                // a load: the message with the words was never written
                BattleReportDesk.Reset(data, "camp", After("L2", "L1", 101.5, "2199-01-01 00:00:00.000+03:00"), 101.5);
                m.Pending.Clear(); m.SinceLast.Clear();
                BattleReportDesk.Hour(agent, 102);
                Check.That("after a load the words nobody read are told again", m.Pending.Count == 1 && m.Pending[0].News == "battle_words" && m.SinceLast.Count == 1);
                Check.That("its look-up has both", BattleReportDesk.Page("rhun").Split('\n').Length == 3 && BattleReportDesk.Page("gondor") == null && BattleReportDesk.Ids("rhun").Contains("town_V2"));
            }
            finally { foreach (string b in new[] { "20261230-100001", "20261230-100002" }) Directory.Delete(Path.Combine(BattleOptions.Folder, b), true); }

            config.Mode = "off";
            BattleReportDesk.Reset(data, "camp", After("L3", "L1", 99.5, "2199-01-01 00:00:00.000+03:00"), 99.5);
            m.Pending.Clear(); m.SinceLast.Clear();
            BattleReportDesk.Hour(agent, 103);
            Check.That("an agent that is switched off is told nothing", m.Pending.Count + m.SinceLast.Count == 0);
        }

        /// <summary>The lane as an agent that sets its own wakes has it.</summary>
        private static string Lane(Notice n)
        {
            var t = new Trigger { Kind = n.Kind, Text = n.Text, News = n.News };
            WakeRules.Sort(t);
            WakeRules.SortSelf(t, null);
            return t.Lane;
        }
    }
}
