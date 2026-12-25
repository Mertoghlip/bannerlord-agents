using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using BannerlordAgents;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 23: a save loaded while my lieutenant is still answering. Its answer belongs to the game that was left; until now the loaded game carried its orders out, and orders of an
        /// answer already read, waiting for the clock, came along too. The lieutenant's own code needs the game's types, which this test runs without, so these checks run in an
        /// application domain of their own that finds the game's DLLs in the install (read only, no game started) and leaves the rest of the test as it is.
        /// </summary>
        private static void LieutenantLoadTests(string channel)
        {
            AppDomain own = AppDomain.CreateDomain("lieutenant at a load", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (LieutenantLoadBench)own.CreateInstanceAndUnwrap(typeof(LieutenantLoadBench).Assembly.FullName, typeof(LieutenantLoadBench).FullName);
                foreach (string line in bench.Run(Path.Combine(channel, "load-test"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }

            // the words a save holds with no answer to them
            JObject Line(string kind, int n, string text) => new JObject { ["k"] = kind, ["n"] = n, ["t"] = text };
            var answered = new List<JObject> { Line("you", 322, "Garrison Mirkwood."), Line("lt", 322, "Done."), new JObject { ["k"] = "heard", ["t"] = "an order ended" } };
            var open = answered.Concat(new[] { Line("you", 323, "Strengthen Garjan's army."), Line("you", 324, "More lords freed, station them in mirkwood to recruit. On recruitment: simply have lords stay in the castles and towns their clans own.") }).ToList();
            var both = open.Concat(new[] { Line("lt", 324, "Done, both.") }).ToList();
            var second = open.Concat(new[] { Line("lt", 323, "Done, the first.") }).ToList();
            Check(LieutenantRules.Unanswered(answered).Count == 0 && LieutenantRules.Unanswered(open).Select(l => (int)l["n"]).SequenceEqual(new[] { 323, 324 }) && LieutenantRules.Unanswered(both).Count == 0
                  && LieutenantRules.Unanswered(second).Select(l => (int)l["n"]).SequenceEqual(new[] { 324 }) && LieutenantRules.Unanswered(new List<JObject>()).Count == 0,
                  "the words with no answer in a save's conversation: those after the last one answered");
            string mine = LieutenantRules.UnansweredForRuler(LieutenantRules.Unanswered(open)), its = LieutenantRules.UnansweredForLieutenant(LieutenantRules.Unanswered(open), "TEST A");
            Check(its.Contains("no order, diplomatic act, letter or watch") && its.Contains("A tool it kept is still in your library"), "what the lieutenant hears of an answer given after the save is true of its tools too (" + its + ")");
            Check(mine.Contains("\"Strengthen Garjan's army.\" and \"More lords freed") && mine.Contains("...\"") && mine.Contains("Say it again if you still want it") && its.Contains("(TEST A) made before you had answered message #323")
                  && its.Contains("message #324") && !its.Contains("still answering") && LieutenantRules.UnansweredForRuler(new List<JObject>()) == null && LieutenantRules.UnansweredForLieutenant(new List<JObject>(), null) == null
                  && LieutenantRules.LeftAnswering(new int[0]) == null && LieutenantRules.LeftWaiting(new Dictionary<int, int[]>()) == null
                  && LieutenantRules.LeftWaiting(new SortedDictionary<int, int[]> { [7] = new[] { 25, 1, 0 }, [8] = new[] { 3, 0, 2 } }).StartsWith("28 orders, 1 diplomatic act and 2 letters of your answers to messages #7 and #8 still waited"),
                  "a save made before an answer says so to me and to the lieutenant, and one with every word answered says nothing");
        }
    }

    /// <summary>The lieutenant's answers against a load, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class LieutenantLoadBench : MarshalByRefObject
    {
        /// <summary>The game's folders with DLLs, found as the build finds them: GamePath.props beside the solution, BANNERLORD_DIR, then Steam's usual folder.</summary>
        private static List<string> GameFolders()
        {
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR");
            for (DirectoryInfo d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
            {
                string props = Path.Combine(d.FullName, "GamePath.props");
                if (!File.Exists(props)) continue;
                game = System.Xml.Linq.XDocument.Load(props).Descendants("BannerlordDir").Select(x => x.Value).FirstOrDefault() ?? game;
                break;
            }
            if (string.IsNullOrWhiteSpace(game)) game = @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
            var folders = new List<string> { Path.Combine(game, "bin", "Win64_Shipping_Client") };
            foreach (string m in new[] { "Native", "SandBoxCore", "SandBox" }) folders.Add(Path.Combine(game, "Modules", m, "bin", "Win64_Shipping_Client"));
            return folders;
        }

        public string[] Run(string dir)
        {
            List<string> folders = GameFolders();
            AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
            {
                string file = folders.Select(f => Path.Combine(f, new AssemblyName(e.Name).Name + ".dll")).FirstOrDefault(File.Exists);
                return file != null ? Assembly.LoadFrom(file) : null;
            };
            return Checks(dir);
        }

        private static string[] Checks(string dir)
        {
            var lines = new List<string>();
            void Check(bool ok, string what) => lines.Add((ok ? "+" : "-") + what);
            Directory.CreateDirectory(dir);
            Settings.AgentDir = Path.Combine(dir, "channel");   // the receipts of this domain, apart from the rest of the test's
            var given = new List<string>();
            Lieutenant.GivenForTest = o => given.Add(o.File);
            // the frames of a game, and its ticks while its clock runs, until something has come to pass (ten seconds at most, on a busy machine)
            bool Until(Func<bool> done, bool clock = true)
            {
                for (int w = 0; w < 2000; w++)
                {
                    Background.DrainToUi(50);
                    if (clock) Background.DrainToMain(50);
                    if (done()) return true;
                    Thread.Sleep(5);
                }
                return false;
            }
            // whatever went before has run its course: a marker follows it the whole way an answer goes (frame, tick, helper, tick), each queue in order
            void Settle()
            {
                bool through = false;
                Background.ToUi.Enqueue(() => Background.ToMain.Enqueue(() => Background.PostFirst("marker", () => Background.ToMain.Enqueue(() => through = true))));
                if (!Until(() => through)) lines.Add("-the marker came through the queues within ten seconds");
            }
            // a load as Bridge.Start makes it: what waits stays with the game that was left, then the lieutenant's reset, then the helper's in its turn
            void Load()
            {
                int game = Background.NewGame();
                Lieutenant.Reset();
                Lieutenant.Restore(null);
                Background.PostNewGame(game, () => { });
                Background.Ask(() => true, 20000, out bool ran);
                if (!ran) lines.Add("-the helper came to the loaded game");
            }
            string Receipts() { Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out _); string f = Path.Combine(dir, "channel", "receipts.log"); if (!File.Exists(f)) return ""; using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sr = new StreamReader(fs)) return sr.ReadToEnd(); }
            void Given(int n, string parts)
            {
                string f = Path.Combine(dir, "chat-" + n + ".json");
                File.WriteAllText(f, "{\"chat\": " + n + ", \"pending_chat\": -1, \"say\": \"Done.\", " + parts + "}");
                Lieutenant.ReadAnswer(f, "player_k", out _);
            }
            // the next message carries what must be told of the load, and its answer is taken: how many things it told
            int Tell() { int n = Lieutenant.NotesFor(int.MaxValue).Count; Lieutenant.LoadTold(int.MaxValue); return n; }
            void Answer(int n)
            {
                string f = Path.Combine(dir, "chat-" + n + ".json");
                File.WriteAllText(f, "{\"chat\": " + n + ", \"pending_chat\": -1, \"say\": \"Done.\", \"carry_out\": true, \"orders\": [{\"do\": \"garrison_defaults\", \"vassals\": \"front\"}]}");
                Lieutenant.ReadAnswer(f, "player_k", out _);
            }
            Lieutenant.Reset();
            Lieutenant.Sent(1);
            Answer(1);
            Settle();
            Check(given.SequenceEqual(new[] { "chat-1.json" }), "an answer to words said in this game is carried out (" + string.Join(", ", given) + ")");

            // words said, a save loaded, and only then the answer
            given.Clear();
            Lieutenant.Sent(2);
            Load();
            string note = string.Join(" | ", Lieutenant.LoadNotes());
            Answer(2);
            Settle();
            Check(given.Count == 0, "an answer still being written when a save was loaded gives nothing in the loaded game (" + string.Join(", ", given) + ")");

            Check(note.Contains("while you were still answering message #2") && note.Contains("nothing in it is in force here"), "and the lieutenant is told so with my next words (" + note + ")");
            // words said in the loaded game are answered there, whatever comes late from the game that was left
            Lieutenant.Sent(3);
            Answer(2);
            Answer(3);
            Settle();
            Check(given.SequenceEqual(new[] { "chat-3.json" }), "after the load, only the answer to words said there is carried out (" + string.Join(", ", given) + ")");
            // told with my next words, once
            int told = Tell();
            Load();
            Check(told == 1 && Lieutenant.LoadNotes().Count == 0, "told and answered, it is not told again, and a load with nothing awaited tells nothing (" + told + ")");

            // an answer read, its orders waiting for the clock, and then a save loaded
            given.Clear();
            Load();
            Lieutenant.Carry(new Lieutenant.Proposal { Chat = 3, Orders = JArray.Parse("[{\"do\": \"garrison_defaults\", \"vassals\": \"front\"}]") }, 3, "player_k");
            bool waited = Until(() => !Background.ToMain.IsEmpty, false) && given.Count == 0;
            Load();
            Settle();
            Check(waited && given.Count == 0, "orders waiting for the clock when a save was loaded are not given in the loaded game (" + string.Join(", ", given) + ")");

            // the clock stopped, words said, the answer read and its order waiting, and then a save from before the words loaded: nobody else would tell the lieutenant
            given.Clear();
            Load();
            Lieutenant.Sent(4);
            Answer(4);
            bool agreed = Until(() => Lieutenant.WaitingOrders == 1, false);
            Load();
            string dropped = string.Join(" | ", Lieutenant.LoadNotes());
            Settle();
            string refused = Receipts().Split('\n').LastOrDefault(l => l.Contains("chat-4.json"))?.Trim() ?? "";
            Check(refused.Contains("chat-4.json order 1 (") && refused.Contains(": REFUSED. it is of chat-4.json, from before the game was loaded again"), "each is answered in receipts.log by its answer and place (" + refused + ")");
            Check(agreed && given.Count == 0 && dropped.Contains("1 order of your answer to message #4") && dropped.Contains("will not be carried out here"), "orders dropped while they waited for the clock are told to the lieutenant (" + dropped + ")");

            Tell();
            // the save itself was made while an order waited: it says so by its own count (NotInSave), and what was given after it is told beside, each order once
            Lieutenant.Sent(6);
            Answer(6);
            Until(() => Lieutenant.WaitingOrders == 1, false);
            Lieutenant.SavedWhileWaiting("S", Lieutenant.WaitingOrders, Lieutenant.WaitingAnswers);
            Lieutenant.Sent(7);
            Answer(7);
            Until(() => Lieutenant.WaitingOrders == 2, false);
            Load();
            Lieutenant.NotInSave("S", 1, 1);
            string beside = string.Join(" | ", Lieutenant.LoadNotes());
            Check(beside.Contains("1 order of your answer to message #7") && !beside.Contains("#6"), "orders the save's own count tells of are not told a second time (" + beside + ")");
            Tell();
            // two loads before I speak: still told, once
            Lieutenant.Sent(5);
            Load();
            Load();
            string twice = string.Join(" | ", Lieutenant.LoadNotes());
            Check(twice.Contains("still answering message #5"), "a second load before my next words does not lose what the lieutenant must be told (" + twice + ")");
            Tell();

            // news made on the helper's thread from an hour of the game that was left
            var shown = new List<string>();
            string here = Bridge.LoadId;
            Lieutenant.ShowIfSameGame("before", () => shown.Add("before"));
            Lieutenant.ShowIfSameGame(here, () => shown.Add("here"));
            Lieutenant.ShowIfSameGame(null, () => shown.Add("unknown"));
            Settle();
            Check(shown.SequenceEqual(new[] { "here", "unknown" }), "watch news and order news from an hour before the load are not shown in the loaded game (" + string.Join(", ", shown) + ")");

            // ---------- the second repair: the note kept until read, acts and letters told, campaigns apart, one bad order ----------

            // two messages before the answer comes: the war room reads only the newest, so it must hold the note too
            Load();
            Tell();
            Lieutenant.Sent(20);
            Load();
            Lieutenant.Sent(21);
            string firstNote = string.Join(" | ", Lieutenant.NotesFor(21));
            Lieutenant.Sent(22);
            string secondNote = string.Join(" | ", Lieutenant.NotesFor(22));
            Lieutenant.LoadTold(20);
            bool early = Lieutenant.LoadNotes().Count > 0;
            Lieutenant.LoadTold(22);
            bool done = Lieutenant.LoadNotes().Count == 0;
            Check(firstNote.Contains("#20") && secondNote.Contains("#20") && early && done, "what the lieutenant must hear of a load goes with every message until one that carried it is answered (" + secondNote + ")");

            // a call that failed ("I could not answer that") is no answer: the note stays until a real one
            Lieutenant.Sent(28);
            Load();
            Lieutenant.Sent(29);
            Lieutenant.NotesFor(29);
            Given(29, "\"failed\": true");
            Settle();
            bool kept = Lieutenant.LoadNotes().Count == 1;
            Lieutenant.Sent(30);
            Lieutenant.NotesFor(30);
            Given(30, "\"drop\": false");
            Settle();
            Check(kept && Lieutenant.LoadNotes().Count == 0, "a failed call leaves what must be told of a load untold; a real answer ends it (" + kept + ", " + Lieutenant.LoadNotes().Count + ")");

            // an act and a letter wait for the clock as orders do, are counted at a save, and are told at a load
            Load();
            Tell();
            given.Clear();
            Lieutenant.Sent(23);
            Given(23, "\"carry_out\": true, \"diplomacy\": [{\"act\": \"hire_mercenary\", \"clan\": \"clan_hill\"}], \"letters\": [{\"to\": \"rohan\", \"text\": \"Hold.\"}]");
            Until(() => !Background.ToMain.IsEmpty, false);
            int counted = Lieutenant.WaitingOrders;
            Load();
            string owed = string.Join(" | ", Lieutenant.LoadNotes());
            Settle();
            string act = Receipts().Split('\n').LastOrDefault(l => l.Contains("chat-23.json diplomacy"))?.Trim() ?? "";
            Check(counted == 2, "a diplomatic act and a letter count as waiting while the clock stands still, so a save made then says so (" + counted + ")");
            Check(owed.Contains("1 diplomatic act and 1 letter of your answer to message #23"), "and a load tells of them (" + owed + ")");
            Check(act.Contains("chat-23.json diplomacy 1 (") && act.Contains(": REFUSED. it is of chat-23.json, from before the game was loaded again"), "the act is answered in receipts.log by its answer and place (" + act + ")");

            // another campaign's leftovers are not told here
            Load();
            Tell();
            string campaign = Bridge.CampaignId;
            Lieutenant.Sent(24);
            Answer(24);
            Until(() => Lieutenant.WaitingOrders == 1, false);
            Lieutenant.Sent(25);
            Bridge.CampaignId = "another";
            Load();
            string other = string.Join(" | ", Lieutenant.LoadNotes());
            Bridge.CampaignId = campaign;
            Load();
            Check(other.Length == 0, "what one campaign's game still owed is not told in another's (" + other + ")");
            string home = string.Join(" | ", Lieutenant.LoadNotes());
            Check(home.Contains("still answering message #25") && home.Contains("1 order of your answer to message #24"), "but in its own, once that is loaded again (" + home + ")");

            // Dec 25: words of mine still without an answer when I loaded another game are passed by in the war room. The save that holds them says so to me in the window, an earlier one knows
            // nothing of them
            string[] Window(double saved)
            {
                Lieutenant.Reset();
                Lieutenant.Restore(new History { Load = "LC", Save = "TEST A", Found = "marked", Before = new List<HistoryStep> { new HistoryStep { Load = "LA", Until = saved } } });
                var shown = (List<KeyValuePair<string, uint>>)typeof(LieutenantWindow).GetField("Lines", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                return shown.Select(l => l.Key).ToArray();
            }
            Bridge.CampaignId = "left-words";
            string talk = Path.Combine(Paths.Data("left-words"), "lieutenant");
            Directory.CreateDirectory(talk);
            File.WriteAllLines(Path.Combine(talk, "chat.jsonl"), new[] { ("you", 40, "Garrison Mirkwood.", 10), ("lt", 40, "Done.", 10), ("you", 41, "Send Dain to Goblin Town.", 12) }
                               .Select(l => new JObject { ["k"] = l.Item1, ["n"] = l.Item2, ["t"] = l.Item3, ["say"] = l.Item3, ["h"] = l.Item4, ["load"] = "LA" }.ToString(Newtonsoft.Json.Formatting.None)));
            string[] holds = Window(12.5), earlier = Window(11);
            string last = holds.LastOrDefault() ?? "";
            Check(last.Contains("made before your lieutenant had answered \"Send Dain to Goblin Town.\"") && last.Contains("Say it again if you still want it") && holds.Any(l => l.Contains("Garrison Mirkwood.")),
                  "words of mine that got no answer before I loaded another game: loading the save that holds them again, I see in the window that they got none (" + last + ")");
            Check(earlier.Any(l => l.Contains("Garrison Mirkwood.")) && !earlier.Any(l => l.Contains("Goblin Town") || l.Contains("had answered")), "and a save from before them says nothing of them (" + string.Join(" | ", earlier) + ")");
            Bridge.CampaignId = campaign;
            Load();

            // Dec 25: a save that did not hold orders is loaded, and saved anew before I say a word: the new save does not hold them either
            Tell();
            Lieutenant.NotInSave("S", 2, 1, new List<int> { 24 });
            int missing = 0, answers = 0;
            var chats = new List<int>();
            Lieutenant.NotToldYet(ref missing, ref answers, chats);
            Lieutenant.NotesFor(70);
            Lieutenant.LoadTold(70);
            int later = 0, laterAnswers = 0;
            Lieutenant.NotToldYet(ref later, ref laterAnswers, new List<int>());
            Check(missing == 2 && answers == 1 && chats.SequenceEqual(new[] { 24 }) && later == 0, "orders a save did not hold are missing from the next save too, as long as the lieutenant has not been told (" + missing + ", " + later + ")");

            // Dec 25: "keep": "yes" for a tool, and one that is no tool at all: the answer's orders are given all the same
            given.Clear();
            Lieutenant.Sent(71);
            Given(71, "\"carry_out\": true, \"tools\": [{\"name\": \"my_tool\", \"keep\": \"yes\", \"definition\": {}}, {\"name\": [1], \"keep\": {}, \"definition\": 5}], \"orders\": [{\"do\": \"garrison_defaults\", \"vassals\": \"front\"}]");
            Settle();
            JArray plain = Lieutenant.Readable(JArray.Parse("[{\"keep\": \"yes\"}, {\"keep\": 1}, {\"keep\": \"no\", \"retire\": \"true\"}, {\"keep\": true}, {\"keep\": [true]}]"));
            Check(given.SequenceEqual(new[] { "chat-71.json" }) && plain.ToString(Newtonsoft.Json.Formatting.None) == "[{\"keep\":true},{\"keep\":true},{\"retire\":true},{\"keep\":true},{}]", "a tool whose \"keep\" is a word doesn't cost the answer its orders (" + string.Join(", ", given) + " | " + plain.ToString(Newtonsoft.Json.Formatting.None) + ")");

            // Dec 25: "carry_out": "yes" is a yes; an answer that can't be understood is said to be unreadable, so that its file is put away and those behind it are read
            given.Clear();
            Lieutenant.Sent(710);
            Given(710, "\"carry_out\": \"yes\", \"orders\": [{\"do\": \"garrison_defaults\", \"vassals\": \"front\"}]");
            Settle();
            string odd = Path.Combine(dir, "chat-711.json");
            File.WriteAllText(odd, "{\"chat\": {\"n\": 711}, \"say\": \"Done.\"}");
            bool read = Lieutenant.ReadAnswer(odd, "player_k", out string oddError);
            Lieutenant.Sent(712);
            Given(712, "\"carry_out\": \"perhaps\", \"drop\": [1], \"orders\": [{\"do\": \"garrison_defaults\", \"vassals\": \"front\"}]");
            Settle();
            Check(given.SequenceEqual(new[] { "chat-710.json" }) && !read && !string.IsNullOrEmpty(oddError), "an answer's yes written as a word counts, a perhaps does not, and one that can't be understood is unreadable, not in the way (" + string.Join(", ", given) + " | " + oddError + ")");

            // Dec 25: letters from allies go with every message until one that carried them is answered
            Lieutenant.Letter(new Allies.Letter { Id = "L1", FromName = "Rohan", Text = "We ride." }, null);
            Lieutenant.Sent(720);
            int with72 = Lieutenant.LettersFor(720).Count;
            Lieutenant.Sent(730);
            Lieutenant.Letter(new Allies.Letter { Id = "L2", FromName = "Rohan", Text = "Hold on." }, null);
            int with73 = Lieutenant.LettersFor(730).Count;
            Given(720, "\"drop\": false");
            Settle();
            Lieutenant.Sent(740);
            List<string> with74 = Lieutenant.LettersFor(740);
            Given(740, "\"failed\": true");
            Settle();
            int afterFailed = Lieutenant.LettersFor(750).Count;
            Lieutenant.Sent(750);
            Given(750, "\"drop\": false");
            Settle();
            Check(with72 == 1 && with73 == 2 && with74.Count == 1 && with74[0].Contains("Hold on.") && afterFailed == 1 && Lieutenant.LettersFor(760).Count == 0, "an ally's letter is not lost when I write twice before an answer, or a call fails (" + with72 + ", " + with73 + ", " + with74.Count + ", " + afterFailed + ")");

            // one order that cannot be read: refused, the rest given, and the answer taken whole
            Tell();
            given.Clear();
            Lieutenant.Sent(26);
            Given(26, "\"propose\": [{\"do\": \"garrison_defaults\", \"clan\": \"front\"}]");
            Until(() => Lieutenant.ProposalWords().Length > 0);
            Lieutenant.Sent(27);
            Given(27, "\"carry_out\": true, \"orders\": [{\"do\": \"garrison_defaults\", \"vassals\": \"front\", \"why\": [\"a\", \"list\"]}, {\"do\": \"garrison_defaults\", \"vassals\": \"front\"}]");
            Settle();
            string unread = Receipts().Split('\n').LastOrDefault(l => l.Contains("chat-27.json order 1"))?.Trim() ?? "";
            Check(given.SequenceEqual(new[] { "chat-27.json" }) && unread.Contains(": REFUSED. it could not be read"), "an order that cannot be read is refused and the rest go on (" + string.Join(", ", given) + " | " + unread + ")");
            Check(Lieutenant.ProposalWords().Length == 0 && Lieutenant.WaitingOrders == 0, "and the answer is taken whole: the older proposal is done with, and nothing is left waiting (" + Lieutenant.WaitingOrders + ")");
            return lines.ToArray();
        }
    }
}
