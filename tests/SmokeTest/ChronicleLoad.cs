using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// How each realm's history is read after a load (unit chronicle-load, Dec 28): in small pieces, only the lines of the sessions the save came through, with no order waiting
        /// for it and no report going out before it is whole. Written from the entries memory.history-lines, .history-game, .history-broken, .no-order-waits, .piece-most,
        /// .report-waits, .own-sessions, .history-places, .left-reading, .history-held and the contract chronicle-load. All files are made up here.
        /// What a history must be is worked out here once more from the file as it stands (Want), and the old way (Chronicle.Aside = false) is held against it too.
        /// </summary>
        private static void ChronicleLoadTests(string root) => new ChronicleLoads(root).Run();

        /// <summary>
        /// "SmokeTest --chronicle-load [words]": these checks and those on ways into closed ground (WaysClosedGround.cs) alone, in about a minute and a half; with words, only the parts whose
        /// name holds one of them ("meanwhile", "chance", "small file", "held", "ways", ...; each part's name and time is printed after it).
        /// </summary>
        private static int ChronicleLoadAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-chronicle");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return ChronicleLoadAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int ChronicleLoadAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.Agent = "shadow";
            Settings.AgentDir = Path.Combine(root, "agent");
            Live.CampaignRunning = true;
            new ChronicleLoads(root) { Only = only }.Run();
            if (only.Length == 0 || only.Any(w => "ways into closed ground".Contains(w))) WaysClosedGroundTests(root);
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private sealed class ChronicleLoads
        {
            private readonly string _root;
            private int _made;
            /// <summary>Only the parts whose name holds one of these words; none: all.</summary>
            public string[] Only = new string[0];

            public ChronicleLoads(string root) { _root = Path.Combine(root, "chronicle-load"); }

            public void Run()
            {
                bool aside = Chronicle.Aside, notify = Settings.Notify;
                Action<int, Move> move = Runner.MoveSink;
                Action<int, string> release = Runner.ReleaseSink;
                Settings.Notify = false;
                if (Directory.Exists(_root)) Directory.Delete(_root, true);
                Runner.MoveSink = (id, m) => { };
                Runner.ReleaseSink = (id, why) => { };
                try
                {
                    if (aside || GroupPieces.First) Check(!aside, "contract Reading: Chronicle.Aside is false unless the game sets it");
                    Part("the old way", OldWay);
                    Part("the same history", NamedFiles);
                    Part("the same history, made up by chance", ChanceFiles);
                    Part("the first hour", FirstHour);
                    Part("a crash", Crash);
                    Part("the game's records", GameRecords);
                    Part("lines meanwhile", Meanwhile);
                    Part("the small file", SmallFile);
                    Part("the history changed", HistoryChanged);
                    Part("the cost", Cost);
                    Part("small pieces", SmallPieces);
                    Part("another load", LeftReading);
                    Part("three quick loads", QuickLoads);
                    Part("reports wait", ReportsWait);
                    Part("requests wait", RequestsWait);
                    Part("a realm not in the hour", RealmNotThere);
                    Part("at once", AtOnce);
                    Part("the lieutenant's papers", LieutenantsPapers);
                    Part("held", Held);
                    Part("held in the middle", HeldInTheMiddle);
                    Part("held until another load", HeldUntilAnotherLoad);
                    Part("the helper", TheHelper);
                }
                finally
                {
                    Chronicle.Aside = aside;
                    Settings.Notify = notify;
                    Runner.MoveSink = move;
                    Runner.ReleaseSink = release;
                    Brain.Reset("chronicle-load-none", double.NaN, Configs("orcs"), null);
                    foreach (string f in _big) try { File.Delete(f); } catch (IOException) { /* a folder of the test's own: it goes with it */ }
                }
            }

            private void Part(string name, Action a)
            {
                if (Only.Length > 0 && !Only.Any(name.Contains) || !GroupPieces.Has(name, "the same history, made up by chance", "the first hour", "another load", "three quick loads", "held")) return;
                var clock = Stopwatch.StartNew();
                try { a(); }
                catch (Exception e) { Check(false, "contract, " + name + ": ended early: " + e); }
                Console.WriteLine("  (" + name + ": " + clock.ElapsedMilliseconds + " ms)");
            }

            // ---------- made-up saves and their files ----------

            /// <summary>One save to load: its campaign, the sessions it came through, its hour, and what the game itself still knows.</summary>
            private sealed class Save
            {
                public string Campaign;
                public string[] Realms = { "orcs" };
                public History H = History.Unmarked("", double.NaN);
                public double At = double.NaN, First = double.NaN;
                public readonly Dictionary<string, List<ChronicleEntry>> Game = new Dictionary<string, List<ChronicleEntry>>();
                public string Of(string realm = "orcs") => Path.Combine(Paths.Data(Campaign), "chronicle_" + realm + ".jsonl");
                public string Small(string realm = "orcs") => Path.Combine(Paths.Data(Campaign), "chronicle_" + realm + ".index.json");
                /// <summary>The first hour copied after the load.</summary>
                public double Hour => !double.IsNaN(First) ? First : double.IsNaN(At) ? 5000 : At + 1;
            }

            /// <summary>A campaign nobody has played yet: whatever an earlier run of these checks left under its name goes first, or it would count as this one's.</summary>
            private string NewCampaign(string name)
            {
                string campaign = "chronicle-load-" + name + "-" + ++_made, dir = Paths.Data(campaign);
                if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any()) { Files.CloseAll(); Directory.Delete(dir, true); }
                return campaign;
            }

            private List<AgentConfig> Configs(params string[] realms) => realms.Select(r => AgentConfig.FromSettings(r, Folder(r), "live", "all")).ToList();
            private string Folder(string realm) => Path.Combine(_root, realm);
            private static string Name(string realm) => realm == "dg" ? "Dol Guldur" : "Misty Mountain Orcs";

            /// <summary>The sessions a save came through, each up to an hour, and the session that loads it now.</summary>
            private static History Came(string load, params (string Load, double Until)[] before)
                => new History { Load = load, Save = "made up", Found = "marked", Before = before.Select(b => new HistoryStep { Load = b.Load, Until = b.Until }).ToList() };

            private static History Copy(History h) => new History { Load = h.Load, Save = h.Save, Found = h.Found, Before = h.Before.Select(b => new HistoryStep { Load = b.Load, Until = b.Until }).ToList() };

            /// <summary>The save after this one: the same game, played on until that hour and loaded again.</summary>
            private static Save Later(Save s, double until, string load)
            {
                History h = Copy(s.H);
                h.Before.Add(new HistoryStep { Load = s.H.Load, Until = until });
                h.Load = load;
                return new Save { Campaign = s.Campaign, Realms = s.Realms, H = h, At = until };
            }

            private static ChronicleEntry Game(double hours, string text) => new ChronicleEntry { Hours = hours, Kind = "game:" + text.Split(' ')[0], Text = text, From = "game" };

            /// <summary>A history being written: lines as the module writes them, or as somebody else might.</summary>
            private sealed class Written
            {
                private readonly MemoryStream _to = new MemoryStream();
                public string End = "\r\n";
                public Written Raw(string text) { byte[] b = new UTF8Encoding(false).GetBytes(text); _to.Write(b, 0, b.Length); return this; }
                public Written Raw(byte[] b) { _to.Write(b, 0, b.Length); return this; }
                public Written Line(string text) => Raw(text + End);
                public Written Say(string load, double hours, string text, string kind = "news", string date = "", string from = null, string place = null, string party = null)
                    => Line(Json(load, hours, text, kind, date, from, place, party));
                public byte[] Bytes => _to.ToArray();
            }

            private static string Json(string load, double hours, string text, string kind = "news", string date = "", string from = null, string place = null, string party = null)
                => BannerlordAgents.Json.Line(new ChronicleEntry { Hours = hours, Date = date == "" ? Text.When(hours) : date, Kind = kind, Text = text, Place = place, Party = party, From = from, Load = load });

            private static void Put(string path, byte[] bytes)
            {
                Files.Close(path);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var to = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) to.Write(bytes, 0, bytes.Length);
            }

            private static void Drop(string path) { Files.Close(path); if (File.Exists(path)) File.Delete(path); }

            private static byte[] Take(string path)
            {
                Files.FlushAll();
                if (!File.Exists(path)) return new byte[0];
                using (var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var to = new MemoryStream();
                    from.CopyTo(to);
                    return to.ToArray();
                }
            }

            // ---------- what a history must be, worked out from the file ----------

            private sealed class Row { public double Hours; public string Date, Kind, Text, From, Load; }

            private static List<Row> Rows(byte[] bytes, out int broken)
            {
                var rows = new List<Row>();
                broken = 0;
                using (var sr = new StreamReader(new MemoryStream(bytes), Encoding.UTF8))
                    for (string line = sr.ReadLine(); line != null; line = sr.ReadLine())
                    {
                        if (line.Trim().Length == 0) continue;
                        try
                        {
                            JObject o = JObject.Parse(line);
                            rows.Add(new Row { Hours = (double?)o["hours"] ?? 0, Date = (string)o["date"], Kind = (string)o["kind"], Text = (string)o["text"], From = (string)o["from"], Load = (string)o["load"] });
                        }
                        catch (Exception) { broken++; }
                    }
                return rows;
            }

            private static List<Row> Rows(byte[] bytes) => Rows(bytes, out _);

            private static bool Lived(History h, string load, double hours)
            {
                if (!string.IsNullOrEmpty(load) && load == h.Load) return true;
                return h.Before.Any(b => (string.IsNullOrEmpty(b.Load) ? string.IsNullOrEmpty(load) : b.Load == load) && (double.IsNaN(b.Until) || hours <= b.Until + 0.01));
            }

            private static bool OfItsSessions(History h, string load) => Lived(h, load, double.NegativeInfinity);

            /// <summary>The lines the save lived through, with the game's own records before the first of them, by the hour, those of one hour as they stand in the file.</summary>
            private static List<Row> Want(Save s, string realm, byte[] file)
            {
                List<Row> own = Rows(file).Where(r => Lived(s.H, r.Load, r.Hours)).ToList();
                if (s.Game.TryGetValue(realm, out List<ChronicleEntry> game))
                {
                    double first = own.Count > 0 ? own.Min(r => r.Hours) : double.MaxValue, last = double.IsNaN(s.At) ? s.Hour : s.At;
                    own.AddRange(game.Where(e => e.Hours < first - 0.01 && e.Hours <= last + 0.01).Select(e => new Row { Hours = e.Hours, Date = e.Date, Kind = e.Kind, Text = e.Text, From = "game" }).ToList());
                }
                List<Row> sorted = own.OrderBy(r => r.Hours).ToList();
                foreach (Row r in sorted) if (string.IsNullOrEmpty(r.Date)) r.Date = Text.When(r.Hours);
                return sorted;
            }

            private static Row Said(double hours, string text, string kind = "news") => new Row { Hours = hours, Date = Text.When(hours), Kind = kind, Text = text };
            private static string Shown(Row r) => r.Date + " \u00b7 " + r.Text + (r.From == "game" ? " (from the game's records)" : "");

            // ---------- what the module shows ----------

            private sealed class Seen { public bool Open; public int Count, Read; public long Searched; public string Last, Text; public List<string> Recent, Data; }

            private Seen Look(string realm, double now)
            {
                Files.FlushAll();
                ChronicleBook b = Chronicle.For(realm);
                string dir = AgentChannel.For(realm).Dir;
                return new Seen
                {
                    Open = b.Open, Count = b.Count, Read = b.LinesRead, Searched = b.BytesSearched, Last = b.Last(10000000), Recent = b.Recent(now, Common48, 25),
                    Text = ReadIf(Path.Combine(dir, "chronicle.txt")).Replace("\r\n", "\n"), Data = ReadIf(Path.Combine(dir, "chronicle.jsonl")).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList()
                };
            }

            private const double Common48 = 48;

            /// <summary>Null when the module shows exactly these lines, in this order: its count, its latest, and both files in the channel. Otherwise the first difference.</summary>
            private static string Differs(Seen s, List<Row> want, double now)
            {
                if (!s.Open) return "it isn't open";
                if (s.Count != want.Count) return s.Count + " lines instead of " + want.Count + FirstOdd(s, want);
                if (s.Data.Count != want.Count) return "chronicle.jsonl holds " + s.Data.Count + " lines instead of " + want.Count;
                for (int i = 0; i < want.Count; i++)
                {
                    JObject o = BannerlordAgents.Json.Raw(s.Data[i]);
                    if (Math.Abs((double)o["hours"] - want[i].Hours) > 1e-9 || (string)o["date"] != want[i].Date || (string)o["kind"] != want[i].Kind || (string)o["text"] != want[i].Text)
                        return "line " + (i + 1) + " is " + Cut(s.Data[i]) + " instead of " + Cut(Shown(want[i]));
                }
                string body = string.Concat(want.Select(r => Shown(r).Replace("\r\n", "\n") + "\n"));
                if (!s.Text.EndsWith(body, StringComparison.Ordinal) || s.Text.Substring(0, s.Text.Length - body.Length).Contains(" \u00b7 ")) return "chronicle.txt isn't these lines";
                List<int> late = BannerlordAgents.Common.RecentHistory.Pick(want.Select(r => r.Hours).ToList(), want.Select(r => r.Kind).ToList(), now, Common48, 25);
                return s.Recent.SequenceEqual(late.Select(i => Shown(want[i]))) ? null : "its latest lines are " + Cut(string.Join(" | ", s.Recent)) + " instead of " + Cut(string.Join(" | ", late.Select(i => Shown(want[i]))));
            }

            private static string FirstOdd(Seen s, List<Row> want)
            {
                for (int i = 0; i < Math.Max(s.Data.Count, want.Count); i++)
                {
                    string has = i < s.Data.Count ? (string)BannerlordAgents.Json.Raw(s.Data[i])["text"] : null, should = i < want.Count ? want[i].Text : null;
                    if (has != should) return ", the first other one is line " + (i + 1) + ": " + Cut(has ?? "(none)") + " instead of " + Cut(should ?? "(none)");
                }
                return "";
            }

            private static string Differs(Seen a, Seen b)
                => a.Open != b.Open ? "open: " + a.Open + ", " + b.Open : a.Count != b.Count ? a.Count + " lines, " + b.Count : a.Last != b.Last ? "the lines shown" : a.Text != b.Text ? "chronicle.txt"
                   : !a.Data.SequenceEqual(b.Data) ? "chronicle.jsonl" : !a.Recent.SequenceEqual(b.Recent) ? "the latest lines" : null;

            private static string Cut(string s) => s == null ? "nothing" : s.Length > 160 ? s.Substring(0, 160) + "..." : s;

            /// <summary>What was added to a history: null and why when what stood there before isn't there any more byte for byte.</summary>
            private static List<Row> Added(byte[] before, byte[] after, out string wrong)
            {
                wrong = null;
                if (after.Length < before.Length) { wrong = "the history is shorter: " + after.Length + " bytes, " + before.Length + " before"; return null; }
                for (int i = 0; i < before.Length; i++) if (before[i] != after[i]) { wrong = "the history was changed at byte " + i; return null; }
                byte[] more = after.Skip(before.Length).ToArray();
                List<Row> rows = Rows(more, out int broken);
                if (broken > 0) wrong = broken + " of the lines added can't be read";
                if (before.Length > 0 && more.Length > 0 && before[before.Length - 1] != 10 && more[0] != 10 && more[0] != 13) wrong = "the line added stands on the end of the one before";
                return rows;
            }

            // ---------- a load ----------

            private void Begin(Save s, bool aside = true)
            {
                Chronicle.Aside = aside;
                Dictionary<string, List<ChronicleEntry>> game = s.Game.Count == 0 ? null
                    : s.Game.ToDictionary(kv => kv.Key, kv => kv.Value.Select(e => new ChronicleEntry { Hours = e.Hours, Date = e.Date, Kind = e.Kind, Text = e.Text, Place = e.Place, Party = e.Party, From = e.From }).ToList());
                Brain.Reset(s.Campaign, s.At, Configs(s.Realms), game, Copy(s.H));
            }

            private static void FirstHours(Save s) { foreach (string r in s.Realms) Chronicle.Ensure(r, Name(r), s.Hour); }

            /// <summary>Takes pieces until none is left, or that many; how many there were. Never for ever.</summary>
            private static int Pieces(int most = int.MaxValue, Action after = null)
            {
                int n = 0;
                var clock = Stopwatch.StartNew();
                while (n < most)
                {
                    Action a = Chronicle.NextStep();
                    if (a == null) break;
                    a();
                    n++;
                    after?.Invoke();
                    if (clock.ElapsedMilliseconds > 90000) throw new InvalidOperationException("the pieces of a history don't end (" + n + " taken in 90 s)");
                }
                return n;
            }

            private Seen Whole(Save s, string realm = "orcs", bool aside = true)
            {
                Begin(s, aside);
                FirstHours(s);
                Pieces();
                return Look(realm, s.Hour);
            }

            private static bool Until(Func<bool> done, int ms, Action each = null)
            {
                var clock = Stopwatch.StartNew();
                while (true)
                {
                    each?.Invoke();
                    if (done()) return true;
                    if (clock.ElapsedMilliseconds > ms) return false;
                    Thread.Sleep(20);
                }
            }

            // ---------- memory.history-lines ----------

            private void OldWay()
            {
                var s = new Save { Campaign = NewCampaign("old"), H = Came("L2", ("L1", 1100)), At = 1100 };
                Put(s.Of(), new Written().Say("L1", 1000, "One.").Say("L9", 1001, "Of another game.").Say("L1", 1002, "Two.").Bytes);
                Begin(s, false);
                bool before = Chronicle.For("orcs").Open;
                Chronicle.Ensure("orcs", Name("orcs"), s.Hour);
                Seen there = Look("orcs", s.Hour);
                // the game itself has to turn it on, or nothing of all this is so in the game: told from the module's own text, since the game's start can't be run here
                string repo = AppDomain.CurrentDomain.BaseDirectory;
                while (repo != null && !Directory.Exists(Path.Combine(repo, "src", "BannerlordAgents"))) repo = Path.GetDirectoryName(repo);
                if (repo != null)
                    Check(Directory.GetFiles(Path.Combine(repo, "src", "BannerlordAgents"), "*.cs", SearchOption.AllDirectories).Any(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"\bChronicle\.Aside\s*=\s*true\b")),
                          "contract Reading: the game sets Chronicle.Aside (somewhere in the module it says Chronicle.Aside = true)");
                Check(!before && there.Open && there.Count == 2 && Chronicle.NextStep() == null,
                      "contract Reading: with Aside false the whole history is read there and then at the first hour, and no piece is left (" + there.Count + " lines, open before: " + before + ")");
            }

            /// <summary>One history read three ways: the old one, in pieces with no small file there, and in pieces by the next save of that very game. Null when all three are what they must be.</summary>
            private string Three(Save s, byte[] file, List<Act> acts, Random r)
            {
                Put(s.Of(), file ?? new byte[0]);
                if (file == null) Drop(s.Of());
                Begin(s, false);
                Play(s, acts, null);
                Seen old = Look("orcs", s.Hour);
                byte[] oldFile = Take(s.Of());
                string wrong;
                if (acts == null && (wrong = Differs(old, Want(s, "orcs", file ?? new byte[0]), s.Hour)) != null) return "the old way itself: " + wrong;

                Put(s.Of(), file ?? new byte[0]);
                if (file == null) Drop(s.Of());
                Drop(s.Small());
                Begin(s);
                Play(s, acts, r);
                Seen now = Look("orcs", s.Hour);
                if (acts == null && (wrong = Differs(now, Want(s, "orcs", file ?? new byte[0]), s.Hour)) != null) return "in pieces: " + wrong;
                if ((wrong = Differs(now, old)) != null) return "in pieces it isn't as the old way: " + wrong;
                byte[] newFile = Take(s.Of());
                List<Row> added = Added(file ?? new byte[0], newFile, out wrong);
                if (wrong != null) return "in pieces: " + wrong;
                // what was added is what the old way adds: the game's records, and beside them the lines told, in their order
                if (file == null || file.Length == 0 || file[file.Length - 1] == 10)
                {
                    List<Row> oldAdded = Added(file ?? new byte[0], oldFile, out _) ?? new List<Row>();
                    string Of(IEnumerable<Row> rows) => string.Join("\n", rows.Select(x => x.Load + "|" + x.Hours.ToString("R", Text.Inv) + "|" + x.Date + "|" + x.Kind + "|" + x.Text));
                    // the lines told keep their order among themselves; the game's own records may stand behind them, but by the hour, as a load goes by it, and within one hour the order is the old one
                    string told = Of(added.Where(x => x.From != "game")), toldBefore = Of(oldAdded.Where(x => x.From != "game"));
                    if (told != toldBefore) return "in pieces the lines told stand in the file as " + string.Join(", ", added.Where(x => x.From != "game").Select(x => Cut(x.Text))) + " instead of " + string.Join(", ", oldAdded.Where(x => x.From != "game").Select(x => Cut(x.Text)));
                    List<string> has = added.OrderBy(x => x.Hours).Select(x => Of(new[] { x })).ToList(), should = oldAdded.OrderBy(x => x.Hours).Select(x => Of(new[] { x })).ToList();
                    for (int i = 0; i < Math.Max(has.Count, should.Count); i++)
                    {
                        string one = i < has.Count ? has[i] : "nothing", other = i < should.Count ? should[i] : "nothing";
                        if (one != other) return "in pieces the file got " + has.Count + " lines, the old way " + should.Count + "; by the hour number " + (i + 1) + " is " + Cut(one) + " instead of " + Cut(other) + " (in the file they are: " + string.Join(", ", added.Select(x => Cut(x.Text))) + ")";
                    }
                    List<Row> mine = Want(Later(s, double.NaN, "x"), "orcs", newFile), olds = Want(Later(s, double.NaN, "x"), "orcs", oldFile);
                    if (Of(mine) != Of(olds)) return "in pieces the file brings another history at the next load than the old way's";
                }

                double until = Math.Max(s.Hour, now.Count == 0 ? s.Hour : now.Data.Max(l => (double)BannerlordAgents.Json.Raw(l)["hours"])) + 0.5;
                Save next = Later(s, until, "again-" + s.H.Load);
                Seen again = Whole(next);
                if ((wrong = Differs(again, Want(next, "orcs", newFile), next.Hour)) != null) return "loaded once more, with the small file there: " + wrong;
                Added(newFile, Take(s.Of()), out wrong);
                if (wrong != null) return "loaded once more: " + wrong;
                List<Row> all = Rows(newFile, out int broken);
                int own = all.Count(x => OfItsSessions(next.H, x.Load));
                // a last line without a line end may be looked at whosever it is: that single one, no other of another session
                if (newFile.Length > 0 && newFile[newFile.Length - 1] != 10 && all.Count > 0 && !OfItsSessions(next.H, all[all.Count - 1].Load)) own++;
                if (again.Read < again.Count || again.Read > own + broken) return "loaded once more, it took " + again.Read + " lines apart; its sessions have " + own;
                return again.Searched > newFile.Length - (file?.Length ?? 0) + 4096 ? "loaded once more, it searched " + again.Searched + " bytes; " + (newFile.Length - (file?.Length ?? 0)) + " had been added" : null;
            }

            private void NamedFiles()
            {
                void Same(string entry, string what, byte[] file, History h, double at, params ChronicleEntry[] game)
                {
                    var s = new Save { Campaign = NewCampaign("named"), H = h, At = at };
                    if (game.Length > 0) s.Game["orcs"] = game.ToList();
                    string wrong = Three(s, file, null, new Random(7));
                    Check(wrong == null, entry + ": " + what + ": the history is the same as the old way's, line for line, also when loaded once more" + (wrong == null ? "" : ". " + wrong));
                }
                const string lines = "memory.history-lines", broken = "memory.history-broken", game1 = "memory.history-game";
                History marked = Came("D", (null, 1100), ("A", 1210), ("B", 1300));

                Same(lines, "no file yet", null, marked, 1300);
                Same(lines, "an empty file", new byte[0], marked, 1300);
                Same(lines, "a file of empty lines", new Written().Line("").Line("   ").Line("").Bytes, marked, 1300);
                Same(lines, "one line", new Written().Say("A", 1200, "One line.").Bytes, marked, 1300);
                Same(lines, "one line without a line end", new Written().Raw(Json("A", 1200, "One line.")).Bytes, marked, 1300);
                Same(lines, "a new game", new Written().Say(null, 1000, "Old.").Say("A", 1200, "Other game.").Bytes, new History { Load = "N", Found = "new" }, 1000);

                Written many = new Written();
                for (int i = 0; i < 40; i++) many.Say(null, 1000 + i * 5, "Before sessions were noted, " + i + ".");
                for (int i = 0; i < 40; i++) many.Say("A", 1101 + i * 5, "Session A, " + i + ".");
                for (int i = 0; i < 40; i++) many.Say("X", 1101 + i * 5, "Session X, another branch from the same save, " + i + ".");
                for (int i = 0; i < 40; i++) many.Say("B", 1211 + i * 5, "Session B, " + i + ".");
                for (int i = 0; i < 40; i++) many.Say("C", 1301 + i * 5, "Session C, a later save, " + i + ".");
                Same(lines, "a save that came through three sessions, each up to its hour", many.Bytes, marked, 1300);
                Same(lines, "a save with no note: the lines from before sessions were noted, up to its hour", many.Bytes, History.Unmarked("D", 1050), 1050);
                Same(lines, "a save at the very hour of a line, one just before it and one just after", new Written().Say("A", 1200, "In the hour.").Say("A", 1200.005, "Still in it.").Say("A", 1200.5, "After it.").Say("B", 1199.9, "Not of it.").Bytes,
                     Came("D", ("A", 1200)), 1200);
                Same(lines, "one session twice, with two hours", many.Bytes, Came("D", ("A", 1120), ("X", 1150), ("A", 1180)), 1180);
                Same(lines, "a session of the same name already in the file", many.Bytes, Came("B", ("A", 1210)), 1210);

                var apart = new Written();
                for (int k = 0; k < 6; k++)
                    foreach (string load in new[] { "A", "X", null, "B", "C" })
                        for (int i = 0; i < 1 + (k * 7 + (load ?? "n")[0]) % 9; i++) apart.Say(load, 1000 + k * 40 + i, "Stretch " + k + " of " + (load ?? "none") + ", " + i + ".");
                Same(lines, "sessions that come back in stretches apart from each other", apart.Bytes, marked, 1300);

                var mixed = new Written();
                double[] hours = { 1105, 1101.5, 1105, 1090, 1105, 1101.5, 1200, 1000, 1105 };
                for (int i = 0; i < hours.Length; i++) mixed.Say(i % 3 == 2 ? "X" : i % 2 == 0 ? "A" : null, hours[i], "As written, number " + i + ".");
                Same(lines, "lines out of order in time, and several of one hour", mixed.Bytes, marked, 1300);

                var ends = new Written { End = "\n" };
                ends.Say("A", 1101, "Short line end.");
                ends.End = "\r\n";
                ends.Say("X", 1102, "Long line end, of another game.").Say("A", 1103, "Long line end.");
                ends.End = "\n";
                ends.Line("").Say("B", 1104, "Short again.").Line(" \t ").Say("A", 1105, "And once more.");
                Same(lines, "both kinds of line ends, and empty lines between", ends.Bytes, marked, 1300);

                var bare = new Written();
                foreach (string l in new[] { "{\"hours\":1105,\"load\":\"A\"}", "{\"hours\":1106,\"kind\":\"war\",\"load\":\"A\"}", "{\"hours\":1107,\"text\":\"No kind and no date.\",\"load\":\"A\"}", "{\"hours\":1108,\"date\":\"\",\"kind\":\"war\",\"text\":\"An empty date.\",\"load\":\"A\"}",
                                              "{\"hours\":1050}", "{\"hours\":1051,\"load\":null,\"text\":\"No session, said so.\"}", "{\"hours\":1052,\"load\":\"\",\"text\":\"An empty session.\"}" }) bare.Line(l);
                Same(lines, "lines with nothing but an hour, without a date, a kind or a session", bare.Bytes, marked, 1300);

                var spaced = new Written();
                foreach (string l in new[] { "{ \"load\" : \"A\" , \"hours\" : 1110 , \"text\" : \"The session first, and spaces.\" }", "{\"text\":\"The session in the middle.\",\"load\":\"A\",\"hours\":1111}", "  {\"hours\":1112,\"text\":\"Spaces before.\",\"load\":\"A\"}  ",
                                              "{\"load\":\"X\",\"hours\":1113,\"text\":\"Another game's, the session first.\"}" }) spaced.Line(l);
                Same(lines, "lines set out in another way: the session first or in the middle, with spaces", spaced.Bytes, marked, 1300);

                var talk = new Written();
                talk.Say("X", 1120, "He wrote \"load\":\"A\" on the wall.").Say("A", 1121, "She read \"load\":\"X\"} and laughed.").Say("X", 1122, ",\"load\":\"A\"}").Say("A", 1123, "\\\"load\\\":\\\"X\\\"").Say(null, 1080, "No session, but \"load\":\"X\".")
                    .Say("X", 1124, "A line about \r\nB and \n{\"hours\":1125,\"load\":\"A\"}\n on three lines.").Say("A", 1126, "Tab\there, back\\slash, {brace}, [bracket].");
                Same(lines, "texts that speak of sessions, with quotes, braces and line ends of their own", talk.Bytes, marked, 1300);

                var letters = new Written();
                string[] words = { "N\u00edli took Khazad-d\u00fbm.", "\u0414\u043e\u043b \u0413\u0443\u043b\u0434\u0443\u0440 \u043f\u0430\u043b.", "\u9727\u3075\u308a\u5c71\u8108", "Wolves \ud83d\udc3a\ud83d\udc3a came.", "Line\u2028inside\u0085here.", "\u00cb\u00e4rendil \u00b7 \u00c9owyn \u00b7 Azog\u0301" };
                for (int i = 0; i < 60; i++) letters.Say(i % 3 == 1 ? "X" : "A", 1130 + i, words[i % words.Length], "news", "", null, "Khazad-d\u00fbm", "p_\u00eb");
                letters.Line("{\"hours\":1191,\"load\":\"A\",\"text\":\"Line\u2028as it is\u0085and more.\"}");
                Same(lines, "letters outside plain English", letters.Bytes, marked, 1300);
                Same(lines, "sessions whose names begin alike", new Written().Say("A1", 1101, "Of A1.").Say("A", 1102, "Of A.").Say("a", 1103, "Of a.").Say("AA", 1104, "Of AA.").Say("A", 1105, "Of A too.").Say("A ", 1106, "Of A with a space.").Bytes, marked, 1300);

                var big = new Written();
                var r = new Random(20261228);
                for (int i = 0; i < 9000; i++)
                    big.Say(new[] { "A", "X", null, "B", "C", "X" }[i / 700 % 6], 1000 + i / 30.0, words[r.Next(words.Length)] + " " + new string("\u00fba\u9727b"[r.Next(4)], r.Next(700)) + " " + i);
                Same(lines, "a file of " + big.Bytes.Length / 1000000 + " MB with long lines and long letters, so that they lie across every border a reading may have", big.Bytes, marked, 1300);
                // every line 101 bytes long with its line end: 101 is prime, so the borders of blocks of any usual size (4 to 64 KB) fall on every place of a line, between the two signs of its end too
                var even = new Written();
                for (int i = 0; i < 80000; i++)
                {
                    string head = "{\"hours\":" + (1000 + i / 1000).ToString(Text.Inv) + ",\"text\":\"" + i.ToString("000000") + " \u00fb ", tail = "\",\"load\":\"" + (i % 20000 < 15000 ? "A" : "X") + "\"}\r\n";
                    even.Raw(head + new string('o', 101 - 1 - head.Length - tail.Length) + tail);   // the one letter outside plain English takes two bytes
                }
                Check(even.Bytes.Length == 80000 * 101, "contract Files: the made-up file has lines of 101 bytes each (" + even.Bytes.Length + ")");
                Same(lines, "80,000 lines of 101 bytes, so that the borders of what is read at once fall on every place of a line", even.Bytes, marked, 1300);
                Same(lines, "a line of 3 MB among short ones", new Written().Say("A", 1101, "Before it.").Say("X", 1102, "Other.").Say("A", 1103, new string('\u00fb', 1500000)).Say("X", 1104, "Other.").Say("A", 1105, "After it.").Bytes, marked, 1300);
                Same(lines, "a file that begins with the mark some editors put there", new Written().Raw(new byte[] { 0xEF, 0xBB, 0xBF }).Say("A", 1101, "The first line.").Say("X", 1102, "Other.").Say("A", 1103, "The third.").Bytes, marked, 1300);

                // memory.history-broken
                string whole = Json("A", 1150, "A line with N\u00edli and Khazad-d\u00fbm in it, cut off somewhere.");
                byte[] cut = new UTF8Encoding(false).GetBytes(whole);
                Written Around(Action<Written> odd)
                {
                    var w = new Written();
                    w.Say(null, 1090, "Before it, none.").Say("A", 1140, "Before it.");
                    odd(w);
                    return w.Say("A", 1160, "After it.").Say("X", 1161, "Other.").Say("B", 1250, "Later.");
                }
                string[] cannot = { "{", "}", "garbage", "[1,2]", "1234", "null", "\"A\"", "{\"hours\":\"soon\",\"load\":\"A\",\"text\":\"No hour.\"}", "{\"hours\":1151,\"text\":\"Two in one.\",\"load\":\"A\"}{\"hours\":1152,\"text\":\"Two in one.\",\"load\":\"A\"}",
                                    "{\"hours\":1151,\"text\":\"More after it.\",\"load\":\"A\"} and more", "\0\0\0\0\0\0", "{\"hours\":1151,\"load\":\"A\",\"text\":\"No end" };
                Same(broken, "lines that can't be read among the others: " + cannot.Length + " kinds, in its own stretches and in others'", Around(w => { foreach (string c in cannot) w.Line(c).Say("A", 1155, "Between.").Line(c).Say("X", 1156, "Other.").Line(c); }).Bytes, marked, 1300);
                var odd1 = new List<string>();
                for (int n = 1; n < cut.Length; n += 3)
                {
                    var s = new Save { Campaign = NewCampaign("cut"), H = marked, At = 1300 };
                    byte[] part = cut.Take(n).ToArray();
                    string wrong = Three(s, Around(w => { w.Raw(part).Line(""); w.Raw(part).Say("X", 1157, "Stuck to a half line."); w.Raw(part).Say("A", 1158, "Stuck to a half line."); }).Bytes, null, new Random(n));
                    if (wrong != null) odd1.Add("cut after " + n + " bytes: " + wrong);
                }
                Check(odd1.Count == 0, broken + ": a line cut off at any byte, also in the middle of a letter, alone or with the next line stuck to it, is passed over and all others count" + First(odd1));
                Same(broken, "a broken line at the very beginning and one at the very end", new Written().Line("{\"hours\":11").Say("A", 1101, "The first.").Say("X", 1102, "Other.").Say("B", 1103, "The last.").Raw("{\"hours\":1104,\"load\":\"B\",\"te").Bytes, marked, 1300);
                Same(broken, "nothing but broken lines", new Written().Line("{\"hours\":11").Line("what").Raw("{").Bytes, marked, 1300);
                Same(broken, "bytes that are no letters", new Written().Raw(new byte[] { 0x80, 0xFF, 0xFE, 0xC3, 10 }).Say("A", 1101, "The first.").Raw(new byte[] { 0xC3, 13, 10 }).Say("A", 1102, "The second.")
                     .Raw(new UTF8Encoding(false).GetBytes("{\"hours\":1103,\"load\":\"A\",\"text\":\"Odd ")).Raw(new byte[] { 0xC3, 0x28, 0xFF }).Line(" letters.\"}").Say("X", 1104, "Other.").Bytes, marked, 1300);

                // memory.history-game
                ChronicleEntry[] game = { Game(1040, "DeclareWar on Gondor."), Game(990, "TakePrisoner of Grakmaw."), Game(1095, "MakePeace with Rohan."), Game(1300, "KillHero in the very hour."), Game(1301, "KillHero after the save.") };
                Same(game1, "no line of its own yet: all the game's records up to the save's hour, by the hour", null, marked, 1300, game);
                Same(game1, "only other games' lines there: all the game's records too", new Written().Say("X", 1000, "Other.").Say("A", 1250, "After the save's part of A.").Bytes, marked, 1300, game);
                Same(game1, "its own first line at 1040: only the records before it", new Written().Say("A", 1200, "Later.").Say("X", 1001, "Other.").Say(null, 1040, "Its first.").Bytes, marked, 1300, game);
                Same(game1, "its own first line before all records: none of them", new Written().Say(null, 900, "Its first.").Bytes, marked, 1300, game);
                Same(game1, "a new game with records", null, new History { Load = "N", Found = "new" }, 1300, game);
            }

            private static string First(List<string> wrong) => wrong.Count == 0 ? "" : ". " + wrong.Count + " not, the first: " + string.Join("; then: ", wrong.Take(3));

            // ---------- made-up files by chance ----------

            /// <summary>Something that happens after a load: the first hour, a line of the realm's own, a notice.</summary>
            private sealed class Act { public string Do; public double Hours; public string Kind, Text, Quiet; public string[] To = { "orcs" }; }

            /// <summary>Does what is given, in the same order both ways; in pieces, some of them come between.</summary>
            private static void Play(Save s, List<Act> acts, Random r)
            {
                foreach (Act a in acts ?? new List<Act> { new Act { Do = "first", Hours = s.Hour } })
                {
                    if (r != null) Pieces(r.Next(3));
                    if (a.Do == "first") Chronicle.Ensure("orcs", Name("orcs"), a.Hours);
                    else if (a.Do == "line") Chronicle.For("orcs").Line(a.Hours, a.Kind, a.Text, "castle_orc", "p_bolg");
                    else Chronicle.FromNotice(new Notice { Id = 1, Hours = a.Hours, Kind = a.Kind, Text = a.Text, Quiet = a.Quiet, Factions = a.To.ToList() });
                    // the helper writes out what is buffered whenever it has nothing else to do, so a line may lie in the file before its reading comes to it
                    if (r != null && r.Next(2) == 0) Files.FlushAll();
                }
                if (r != null) Pieces();
            }

            private sealed class Made { public byte[] File; public List<(History H, double At)> Saves = new List<(History, double)>(); }

            /// <summary>
            /// A campaign played by chance: some lines from before sessions were noted, then up to eight sessions, each loaded from some earlier save (or from one without a note), each leaving
            /// saves behind; the stretches of a session may lie apart; now and then a line goes back in time, is broken, or sticks to a half one.
            /// </summary>
            private static Made ByChance(Random r)
            {
                string[] words = { "Azog marches on Fornost", "N\u00edli holds Khazad-d\u00fbm", "\u9727 over the pass \ud83d\udc3a", "\"load\":\"S1\"} said the scout", "A raid at \\ Bree, {two} villages", "" };
                string[] kinds = { "war", "battle", "order", "tool", "sighting", "refused", null };
                var made = new Made();
                var stretches = new List<List<string>>();
                string One(string load, double h, bool broken)
                {
                    string text = words[r.Next(words.Length)] + " " + r.Next(1000) + (r.Next(12) == 0 ? new string('\u00fb', r.Next(3000)) : "");
                    string line = Json(load, h, text, kinds[r.Next(kinds.Length)], r.Next(6) == 0 ? null : "", r.Next(25) == 0 ? "game" : null, r.Next(3) == 0 ? "castle_\u00eb" : null, r.Next(3) == 0 ? "p_1" : null);
                    return broken ? line.Substring(0, r.Next(line.Length)) + (r.Next(2) == 0 ? Json(load, h + 1, "Stuck to a half line.") : "") : line;
                }
                double start = 1000 + r.Next(300);
                int sessions = 1 + r.Next(8);
                for (int k = 0; k <= sessions; k++)
                {
                    string load = k == 0 ? null : "S" + k;
                    (History H, double At) from = k == 0 ? (new History(), start) : made.Saves[r.Next(made.Saves.Count)];
                    // a load of a save without a note
                    if (k > 0 && r.Next(5) == 0) from = (History.Unmarked("", start + r.Next(60)), start + r.Next(60));
                    History h = Copy(from.H);
                    h.Load = load ?? "";
                    double now = from.At;
                    var stretch = new List<string>();
                    int n = r.Next(6) == 0 ? 0 : r.Next(45);
                    for (int i = 0; i < n; i++)
                    {
                        now += r.Next(3) * 0.5 + (r.Next(4) == 0 ? r.NextDouble() * 5 : 0);
                        stretch.Add(One(load, r.Next(12) == 0 ? now - r.Next(20) : now, r.Next(18) == 0));
                        if (r.Next(25) == 0) stretch.Add(r.Next(2) == 0 ? "" : "   ");
                        if (r.Next(15) == 0) made.Saves.Add(Saved(h, now + (r.Next(3) == 0 ? 0.005 : 0)));
                        if (r.Next(20) == 0 && stretch.Count > 0) { stretches.Add(stretch); stretch = new List<string>(); }
                    }
                    if (stretch.Count > 0) stretches.Add(stretch);
                    made.Saves.Add(Saved(h, now));
                }
                // now and then a stretch lands elsewhere
                for (int k = 0; k < stretches.Count; k++)
                    if (r.Next(4) == 0) { int to = r.Next(stretches.Count); List<string> t = stretches[k]; stretches.RemoveAt(k); stretches.Insert(to, t); }
                var w = new Written();
                int ends = r.Next(3);
                List<string> all = stretches.SelectMany(x => x).ToList();
                for (int i = 0; i < all.Count; i++)
                {
                    w.End = ends == 0 ? "\n" : ends == 1 ? "\r\n" : r.Next(2) == 0 ? "\n" : "\r\n";
                    if (i == all.Count - 1 && r.Next(6) == 0) w.Raw(all[i]); else w.Line(all[i]);
                }
                made.File = w.Bytes;
                return made;

                (History, double) Saved(History h, double at)
                {
                    History c = Copy(h);
                    c.Before.Add(new HistoryStep { Load = h.Load, Until = at });
                    return (c, at);
                }
            }

            private void ChanceFiles()
            {
                const int files = 220;
                var plain = new List<string>();
                var told = new List<string>();
                int lines = 0;
                for (int seed = 1; seed <= files; seed++)
                {
                    var r = new Random(seed);
                    Made made = ByChance(r);
                    (History h, double at) = made.Saves[r.Next(made.Saves.Count)];
                    h = Copy(h);
                    h.Load = r.Next(8) == 0 ? "" : "N" + seed;
                    var s = new Save { Campaign = NewCampaign("chance"), H = h, At = r.Next(10) == 0 ? double.NaN : at, First = at + 1 };
                    if (r.Next(2) == 0) s.Game["orcs"] = Enumerable.Range(0, r.Next(12)).Select(i => Game(at - r.Next(-3, 400), "Record " + i + " \u00fb.")).ToList();
                    List<Act> acts = null;
                    if (seed % 2 == 0)
                    {
                        // the first hour somewhere among lines and notices, some for the other realm, some kept quiet
                        acts = Enumerable.Range(0, r.Next(14)).Select(i => new Act
                        {
                            Do = r.Next(2) == 0 ? "line" : "notice", Hours = at + r.Next(8) * 0.5, Kind = r.Next(2) == 0 ? "order" : "battle", Text = "Told " + i + " N\u00edli.",
                            Quiet = r.Next(6) == 0 ? "a fight with bandits" : null, To = r.Next(5) == 0 ? new[] { "dg" } : new[] { "dg", "orcs" }
                        }).ToList();
                        acts.Insert(r.Next(acts.Count + 1), new Act { Do = "first", Hours = at + 1 });
                    }
                    lines += Rows(made.File).Count;
                    string wrong = Three(s, made.File, acts, r);
                    if (wrong != null) (acts == null ? plain : told).Add("seed " + seed + ": " + wrong);
                }
                Check(lines > files * 20, "contract Files: the files made up by chance hold lines enough to tell something (" + lines + " in " + files + ")");
                Check(plain.Count == 0, "memory.history-lines: " + files / 2 + " campaigns made up by chance, with branches, stretches apart, broken lines and lines out of order: the same history as the old way's, also when loaded once more" + First(plain));
                Check(told.Count == 0, "memory.report-waits: " + files / 2 + " more, with lines and notices coming before the first hour and while the history is read: the same as the old way's, none lost, doubled or out of order" + First(told));
            }

            // ---------- contract Reading: when it opens ----------

            private void FirstHour()
            {
                var s = new Save { Campaign = NewCampaign("first"), H = Came("L2", ("L1", 1100)), At = 1100 };
                Put(s.Of(), new Written().Say("L1", 1090, "One.").Say("L9", 1091, "Of another game.").Say("L1", 1099, "Two.").Bytes);
                Begin(s);
                int before = Pieces();
                ChronicleBook b = Chronicle.For("orcs");
                Check(before > 0, "memory.no-order-waits: the first piece is there from the moment the save is loaded, before any hour (" + before + " taken before the first hour)");
                Check(!b.Open && b.Count == 0 && b.Recent(1101, 48, 25).Count == 0 && !b.Last(100).Contains("One."), "contract Reading: until the first hour no history is whole, its count is 0 and nothing of it is shown (open: " + b.Open + ", " + b.Count + ")");
                Chronicle.Ensure("orcs", Name("orcs"), s.Hour);
                Pieces();
                Check(b.Open && b.Count == 2 && Chronicle.NextStep() == null, "contract Reading: with the first hour come and the pieces taken it is whole, and no piece is left (open: " + b.Open + ", " + b.Count + ")");
                string head = ReadIf(Path.Combine(AgentChannel.For("orcs").Dir, "chronicle.txt")).Split('\n')[0].Trim();
                Check(head.IndexOf(Name("orcs"), StringComparison.OrdinalIgnoreCase) >= 0, "contract Reading: the channel's chronicle bears the realm's name, as the first hour gave it, not its id (" + Cut(head) + ")");
                for (int h = 2; h < 5; h++) Chronicle.Ensure("orcs", Name("orcs"), s.At + h);
                Check(Chronicle.NextStep() == null && b.Open && b.Count == 2, "contract Reading: the hours after the first begin no new reading");

                // an agent set up without a realm takes the one its first hour names
                Save lone = new Save { Campaign = NewCampaign("lone"), H = Came("L2", ("L1", 1100)), At = 1100 };
                Put(lone.Of(), Take(s.Of()));
                string kept = Settings.AgentDir;
                Settings.AgentDir = Folder("lone");
                try
                {
                    Chronicle.Aside = true;
                    Brain.Reset(lone.Campaign, lone.At, new List<AgentConfig>(), null, Copy(lone.H));
                    Pieces();
                    Chronicle.Ensure("orcs", Name("orcs"), lone.Hour);
                    Pieces();
                    Check(Chronicle.For(null).Open && Chronicle.For(null).Realm == "orcs" && Chronicle.For(null).Count == 2, "contract Reading: an agent set up without a realm reads the history of the realm its first hour names (" + Chronicle.For(null).Count + " lines)");
                }
                finally { Settings.AgentDir = kept; }

                // somebody looks at it from another thread meanwhile: nothing or all, never a half one
                var big = new Save { Campaign = NewCampaign("looked"), H = Came("L2", ("L1", 9000)), At = 9000 };
                var w = new Written();
                for (int i = 0; i < 30000; i++) w.Say("L1", 3000 + i / 5.0, "Line " + i + ".");
                Put(big.Of(), w.Bytes);
                Begin(big);
                ChronicleBook book = Chronicle.For("orcs");
                bool stop = false;
                var odd = new List<string>();
                var watcher = new Thread(() =>
                {
                    while (!Volatile.Read(ref stop))
                        try
                        {
                            int n = book.Count, late = book.Recent(9001, 48, 25).Count;
                            string last = book.Last(1);
                            if (n != 0 && n != 30000 || late != 0 && late != 25 && late != 40) lock (odd) odd.Add(n + " lines, " + late + " of the last two days");
                            if (last == null) lock (odd) odd.Add("no last line");
                        }
                        catch (Exception e) { lock (odd) odd.Add(e.GetType().Name + ": " + e.Message); }
                });
                watcher.Start();
                FirstHours(big);
                Pieces();
                Thread.Sleep(30);
                Volatile.Write(ref stop, true);
                watcher.Join();
                Check(odd.Count == 0 && book.Count == 30000, "contract Reading: looked at from another thread while it is read, a history shows nothing or all of it, never a part" + First(odd));
            }

            // ---------- a crash: the last line half-written ----------

            private void Crash()
            {
                foreach (string end in new[] { "{\"hours\":1099,\"date\":\"x\",\"kind\":\"war\",\"text\":\"Half a li", "{\"hours\":1099,\"kind\":\"war\",\"text\":\"Whole, but without its line end.\",\"load\":\"L1\"}" })
                    foreach (string how in new[] { "a line told before it is whole", "a line told once it is whole", "the game's records" })
                    {
                        var s = new Save { Campaign = NewCampaign("crash"), H = Came("L2", ("L1", 1100)), At = 1100 };
                        if (how == "the game's records") s.Game["orcs"] = new List<ChronicleEntry> { Game(950, "DeclareWar on Gondor.") };
                        byte[] file = new Written().Say("L1", 1000, "One.").Say("L9", 1001, "Of another game.").Raw(end).Bytes;
                        Put(s.Of(), file);
                        Begin(s);
                        Chronicle.Ensure("orcs", Name("orcs"), s.Hour);
                        if (how == "a line told before it is whole") Chronicle.For("orcs").Line(1101, "order", "The next line.");
                        Pieces();
                        if (how == "a line told once it is whole") Chronicle.For("orcs").Line(1101, "order", "The next line.");
                        byte[] after = Take(s.Of());
                        List<Row> added = Added(file, after, out string wrong);
                        Save next = Later(s, 1105, "L3");
                        Seen again = Whole(next);
                        string next1 = how == "the game's records" ? "DeclareWar on Gondor." : "The next line.";
                        bool there = again.Data.Count(l => l.Contains(next1)) == 1;
                        bool whole = end.EndsWith("}") == again.Data.Any(l => l.Contains("Whole, but"));
                        Check(wrong == null && added.Count == 1 && there && whole && Differs(again, Want(next, "orcs", after), next.Hour) == null,
                              "memory.history-broken: after a crash that left the last line " + (end.EndsWith("}") ? "without its line end" : "half-written") + ", " + how + " begin on a line of their own, and are there at the next load ("
                              + (wrong ?? added.Count + " added, there again: " + there) + ")");
                    }
            }

            // ---------- memory.history-game: once ----------

            private void GameRecords()
            {
                List<ChronicleEntry> game = new List<ChronicleEntry> { Game(1040, "DeclareWar on Gondor."), Game(990, "TakePrisoner of Grakmaw."), Game(1095, "MakePeace with Rohan.") };
                var s = new Save { Campaign = NewCampaign("game"), H = Came("L2", ("L1", 1100)), At = 1100 };
                s.Game["orcs"] = game;
                Drop(s.Of());
                Seen one = Whole(s);
                List<Row> filed = Rows(Take(s.Of()));
                Check(one.Count == 3 && filed.Count == 3 && filed.All(r => r.From == "game" && r.Load == "L2" && !string.IsNullOrEmpty(r.Date)), "memory.history-game: the game's records join the history's file, marked as the game's and with this session's name (" + filed.Count + ")");
                // the same game saved and loaded twice more, the game still knowing them all, and one more from before
                Save two = Later(s, 1101, "L3");
                two.Game["orcs"] = game;
                Seen second = Whole(two);
                Save three = Later(two, 1102, "L4");
                three.Game["orcs"] = game.Concat(new[] { Game(980, "KillHero of old.") }).ToList();
                byte[] before = Take(s.Of());
                Seen third = Whole(three);
                Check(second.Count == 3 && third.Count == 4 && Differs(third, Want(three, "orcs", before), three.Hour) == null, "memory.history-game: they are taken once: two loads later each still stands there once (" + second.Count + ", then " + third.Count + " with one record older than all)");
                // the first save loaded again: that game never saw the records written by the others, and takes them itself
                byte[] file = Take(s.Of());
                var again = new Save { Campaign = s.Campaign, H = Came("L5", ("L1", 1100)), At = 1100 };
                again.Game["orcs"] = game;
                Seen other = Whole(again);
                Check(other.Count == 3 && Differs(other, Want(again, "orcs", file), again.Hour) == null, "memory.history-game: a save from before them has none of its own yet and takes them itself (" + other.Count + ")");
                // lines told while it is read are after the save, so they leave the records in
                var busy = new Save { Campaign = NewCampaign("game"), H = Came("L2", ("L1", 1100)), At = 1100 };
                busy.Game["orcs"] = game;
                Begin(busy);
                Chronicle.Ensure("orcs", Name("orcs"), 1101);
                Chronicle.For("orcs").Line(1050, "order", "Told meanwhile, of an earlier hour.");
                Pieces();
                Seen b = Look("orcs", 1101);
                Check(Differs(b, Want(busy, "orcs", new byte[0]).Concat(new[] { Said(1050, "Told meanwhile, of an earlier hour.", "order") }).ToList(), 1101) == null, "memory.history-game: a line told while the history is read keeps none of the records out (" + b.Count + " lines instead of 4)");
                // lines told of the very hour of one of the records, before the first hour, while the history is read and after it
                var odd = new List<string>();
                for (int k = 0; k < 6; k++)
                {
                    var tight = new Save { Campaign = NewCampaign("game"), H = Came("L2", ("L1", 1100)), At = 1100 };
                    tight.Game["orcs"] = new List<ChronicleEntry> { Game(1100, "DeclareWar on Gondor."), Game(1095, "MakePeace with Rohan."), Game(1100, "KillHero of the same hour.") };
                    var acts = new List<Act> { new Act { Do = "line", Hours = 1100, Kind = "order", Text = "Told 1." }, new Act { Do = "notice", Hours = 1100, Kind = "war", Text = "Told 2." }, new Act { Do = "line", Hours = 1100, Kind = "order", Text = "Told 3." },
                                               new Act { Do = "line", Hours = 1095, Kind = "order", Text = "Told 4." }, new Act { Do = "line", Hours = 1100.5, Kind = "order", Text = "Told 5." } };
                    acts.Insert(k, new Act { Do = "first", Hours = 1101 });
                    string wrong = Three(tight, k % 2 == 0 ? null : new Written().Say("X", 1100, "Another game's.").Bytes, acts, new Random(k));
                    if (wrong != null) odd.Add("with " + k + " told before the first hour: " + wrong);
                }
                Check(odd.Count == 0, "contract What waits: lines told of the very hour of one of the game's records stand behind it, in the file and at the next load, in the order they came in" + First(odd));
                // such a line, and the game left before the history was whole: it is in the file all the same
                var gone = new Save { Campaign = NewCampaign("game"), H = Came("L2", ("L1", 1100)), At = 1100 };
                gone.Game["orcs"] = new List<ChronicleEntry> { Game(1100, "DeclareWar on Gondor.") };
                byte[] stood = new Written().Say("L1", 1099, "One.").Say("X", 1100, "Another game's.").Bytes;
                Put(gone.Of(), stood);
                Begin(gone);
                Chronicle.Ensure("orcs", Name("orcs"), 1101);
                Chronicle.For("orcs").Line(1100, "order", "Of the record's hour.");
                Chronicle.For("orcs").Line(1101, "order", "And after it.");
                bool still = !Chronicle.For("orcs").Open;
                Whole(new Save { Campaign = NewCampaign("game"), At = 1000 });
                List<Row> left = Added(stood, Take(gone.Of()), out string how);
                Check(still && how == null && left.Where(r => r.From != "game").Select(r => r.Text).SequenceEqual(new[] { "Of the record's hour.", "And after it." }) && left.All(r => r.Load == "L2"),
                      "memory.history-lines: a line that waits for a record of its hour is in the file too when the game is left before (" + (how ?? string.Join(" ", left.Select(r => r.Text))) + ")");
                // each realm its own
                var both = new Save { Campaign = NewCampaign("game"), Realms = new[] { "orcs", "dg" }, H = Came("L2", ("L1", 1100)), At = 1100 };
                both.Game["orcs"] = game;
                both.Game["dg"] = new List<ChronicleEntry> { Game(1000, "DeclareWar on Lorien.") };
                Put(both.Of("dg"), new Written().Say("L1", 1050, "Khamul rides.").Bytes);
                Begin(both);
                FirstHours(both);
                Pieces();
                Seen o = Look("orcs", both.Hour), d = Look("dg", both.Hour);
                Check(Differs(o, Want(both, "orcs", new byte[0]), both.Hour) == null && Differs(d, Want(both, "dg", new Written().Say("L1", 1050, "Khamul rides.").Bytes), both.Hour) == null,
                      "memory.history-game: each realm gets its own history and its own records (" + o.Count + " and " + d.Count + " lines)");
            }

            // ---------- memory.report-waits: what comes while a history is read ----------

            private void Meanwhile()
            {
                Save s = Big("meanwhile", 50000, 1);
                byte[] file = Take(s.Of());
                Begin(s);
                ChronicleBook b = Chronicle.For("orcs");
                string dir = AgentChannel.For("orcs").Dir;
                // before the first hour: a line, a notice, a line, a notice
                b.Line(5000.5, "order", "Early line 1.");
                Chronicle.FromNotice(new Notice { Id = 1, Hours = 5000.6, Kind = "war", Text = "Early notice 1.", Factions = { "orcs" } });
                b.Line(5000.7, "order", "Early line 2.");
                Chronicle.FromNotice(new Notice { Id = 2, Hours = 5000.8, Kind = "war", Text = "Early notice 2.", Factions = { "orcs" } });
                Pieces(1);
                Chronicle.Ensure("orcs", Name("orcs"), 5001);
                string text0 = ReadIf(Path.Combine(dir, "chronicle.txt")), data0 = ReadIf(Path.Combine(dir, "chronicle.jsonl"));
                List<Row> read = Want(s, "orcs", file);
                string body = string.Concat(read.Select(x => Shown(x) + "\n"));
                List<string> odd = new List<string>(), part = new List<string>();
                int told = 0;
                bool whole = b.Open;
                while (!whole && told < 200)
                {
                    // one line or notice between any two pieces, and it is in the file at once, with this session's name; the realm is shown nothing yet
                    string text = "Meanwhile " + ++told + ".";
                    if (told % 2 == 0) b.Line(5001 + told * 0.001, "order", text);
                    else Chronicle.FromNotice(new Notice { Id = 10 + told, Hours = 5001 + told * 0.001, Kind = "battle", Text = text, Factions = { "orcs" } });
                    Row filed = Rows(Take(s.Of()).Skip(file.Length).ToArray()).LastOrDefault(r => r.From != "game");
                    if (filed == null || filed.Text != text || filed.Load != "L2") odd.Add(text + " isn't in the file at once: " + Cut(filed?.Text) + ", " + filed?.Load);
                    if (b.Count != 0 || b.Recent(5002, 48, 25).Count != 0) odd.Add("with " + text + " " + b.Count + " lines are shown before it is whole");
                    // the channel's two pages stay as they were, both, until the piece that opens the history
                    string text1 = ReadIf(Path.Combine(dir, "chronicle.txt")), data1 = ReadIf(Path.Combine(dir, "chronicle.jsonl"));
                    if (text1 != text0) part.Add("at " + text + " chronicle.txt has " + text1.Length + " characters; it had " + text0.Length + ", and the whole one has at least " + body.Length);
                    if (data1 != data0) part.Add("at " + text + " chronicle.jsonl has " + data1.Split('\n').Count(l => l.Trim().Length > 0) + " lines; it had " + data0.Split('\n').Count(l => l.Trim().Length > 0) + ", and the whole one has " + read.Count);
                    if (Pieces(1) == 0) break;
                    whole = b.Open;
                }
                Pieces();
                b.Line(5002, "order", "After it 1.");
                b.Line(5002, "order", "After it 2.");
                Check(told > 1, "memory.piece-most: a history of 50,000 lines is read in more than one piece, so that something can come between (" + told + ")");
                Check(odd.Count == 0, "contract What waits: a line that comes between the first hour and the whole history is in its file at once, with this session's name, and shown only once it is whole" + First(odd));
                Check(part.Count == 0, "contract What waits: until the history is whole the channel's chronicle.txt and chronicle.jsonl stay as they were, both, so nobody reads a part of it" + First(part));
                List<Row> want = Want(s, "orcs", file);
                want.Add(Said(5000.6, "Early notice 1.", "war"));
                want.Add(Said(5000.8, "Early notice 2.", "war"));
                want.Add(Said(5000.5, "Early line 1.", "order"));
                want.Add(Said(5000.7, "Early line 2.", "order"));
                for (int i = 1; i <= told; i++) want.Add(Said(5001 + i * 0.001, "Meanwhile " + i + ".", i % 2 == 0 ? "order" : "battle"));
                want.Add(Said(5002, "After it 1.", "order"));
                want.Add(Said(5002, "After it 2.", "order"));
                Seen seen = Look("orcs", 5002);
                string wrong = Differs(seen, want, 5002);
                Check(wrong == null, "memory.report-waits: what came meanwhile stands after the history, in its order and once: before the first hour first the notices, then the lines, then what came later" + (wrong == null ? "" : ". " + wrong));
                byte[] after = Take(s.Of());
                List<Row> added = Added(file, after, out wrong);
                Check(wrong == null && added.Count(r => r.From != "game") == told + 6 && added.Select(r => r.Text).Distinct().Count() == added.Count && added.All(r => r.Load == "L2"),
                      "memory.history-lines: each of them is in the file once, with this session's name, and nothing before them was touched (" + (wrong ?? added?.Count + " added") + ")");
                Save next = Later(s, 5003, "L3");
                wrong = Differs(Whole(next), Want(next, "orcs", after), next.Hour);
                Check(wrong == null, "memory.history-lines: and they are there at the next load" + (wrong == null ? "" : ". " + wrong));

                // told and written out before the first piece is taken: not read a second time from the file
                foreach (bool small in new[] { true, false })
                {
                    byte[] was = Take(s.Of());
                    if (!small) Drop(s.Small());
                    var early = Later(s, 5003 + (small ? 1 : 2), small ? "L4" : "L5");
                    Begin(early);
                    Chronicle.Ensure("orcs", Name("orcs"), early.Hour);
                    for (int i = 0; i < 3; i++) Chronicle.For("orcs").Line(early.Hour, "order", "Before the first piece " + i + ".");
                    Files.FlushAll();
                    Pieces();
                    List<Row> all = Want(early, "orcs", was).Concat(Enumerable.Range(0, 3).Select(i => Said(early.Hour, "Before the first piece " + i + ".", "order"))).ToList();
                    wrong = Differs(Look("orcs", early.Hour), all, early.Hour);
                    Check(wrong == null, "memory.report-waits: lines that lie in the file before its reading has begun, " + (small ? "with" : "without") + " the small file, count once" + (wrong == null ? "" : ". " + wrong));
                }

                // a line whose hour isn't known takes the latest hour copied when it came, not when the history was whole
                Begin(s);
                Brain.Decide(One(5001));
                b = Chronicle.For("orcs");
                bool still = !b.Open;
                b.Line(double.NaN, "order", "No hour known.");
                Brain.Decide(One(5004));
                Pieces();
                double at = (double?)Look("orcs", 5004).Data.Select(BannerlordAgents.Json.Raw).FirstOrDefault(o => (string)o["text"] == "No hour known.")?["hours"] ?? -1;
                Check(still && at == 5001, "memory.report-waits: a line without an hour takes the one it came in (" + at + " instead of 5001)");

                // kept quiet, or another realm's: not in it, whenever they come
                Begin(s);
                Chronicle.FromNotice(new Notice { Id = 1, Hours = 5000, Kind = "battle", Text = "Quiet early.", Quiet = "bandits", Factions = { "orcs" } });
                Chronicle.FromNotice(new Notice { Id = 2, Hours = 5000, Kind = "battle", Text = "Elsewhere early.", Factions = { "dg" } });
                FirstHours(s);
                Chronicle.FromNotice(new Notice { Id = 3, Hours = 5001, Kind = "battle", Text = "Quiet meanwhile.", Quiet = "bandits", Factions = { "orcs" } });
                Chronicle.FromNotice(new Notice { Id = 4, Hours = 5001, Kind = "battle", Text = "Elsewhere meanwhile.", Factions = { "dg" } });
                Pieces();
                Seen kept = Look("orcs", 5001);
                Check(!kept.Last.Contains("Quiet") && !kept.Last.Contains("Elsewhere"), "memory.report-waits: a notice kept quiet or of another realm doesn't get in while the history is read");
            }

            private readonly List<string> _big = new List<string>();

            /// <summary>A save with a long history of its own (and as many lines of another game, times others), loaded and saved at 5000. The lines of the last two days stand at its very end.</summary>
            private Save Big(string name, int own, int others, params string[] realms)
            {
                var s = new Save { Campaign = NewCampaign(name), H = Came("L2", ("L1", 5000)), At = 5000 };
                if (realms.Length > 0) s.Realms = realms;
                foreach (string realm in s.Realms) { Put(s.Of(realm), LongHistory(own, others, realm)); _big.Add(s.Of(realm)); }
                return s;
            }

            private static byte[] LongHistory(int own, int others, string realm)
            {
                var sb = new StringBuilder((own + own * others) * 170);
                string Date = Text.When(4000);
                for (int k = 0; k < 10; k++)
                {
                    for (int i = 0; i < own / 10; i++)
                    {
                        int n = k * (own / 10) + i;
                        double h = n >= own - 6 ? 4990 + (own - n - 6) * -1.0 : 2000 + n * (2900.0 / own);
                        sb.Append("{\"hours\":").Append(h.ToString("R", Text.Inv)).Append(",\"date\":\"").Append(Date).Append("\",\"kind\":\"news\",\"text\":\"").Append(n >= own - 6 ? "Lately " : "Own ").Append(realm).Append(' ').Append(n)
                          .Append(", with a few words about the war so that it is as long as a line is.\",\"place\":\"castle_orc\",\"load\":\"L1\"}\r\n");
                    }
                    for (int i = 0; i < own / 10 * others; i++)
                        sb.Append("{\"hours\":").Append((2000 + i * 0.01).ToString("R", Text.Inv)).Append(",\"date\":\"").Append(Date).Append("\",\"kind\":\"news\",\"text\":\"Another game of ").Append(realm).Append(' ').Append(k * 1000000 + i)
                          .Append(", with a few words about the war so that it is as long as a line is.\",\"place\":\"castle_orc\",\"load\":\"X").Append(k).Append("\"}\r\n");
                }
                return new UTF8Encoding(false).GetBytes(sb.ToString());
            }

            // ---------- memory.history-places: the small file ----------

            private void SmallFile()
            {
                byte[] file = Stretches("");
                var s = new Save { Campaign = NewCampaign("small"), H = Came("D", (null, 1100), ("A", 1210), ("B", 1300)), At = 1300 };
                Put(s.Of(), file);
                Seen first = Whole(s);
                List<Row> want = Want(s, "orcs", file);
                Check(File.Exists(s.Small()) && Differs(first, want, s.Hour) == null, "memory.history-places: a small file stands beside the history after its first reading");
                byte[] good = Take(s.Small());
                Seen second = Whole(s);
                Check(second.Searched == 0 && first.Searched > 0 && Differs(second, want, s.Hour) == null && good.Length < file.Length / 2,
                      "memory.history-places: the next load finds every session by it and searches nothing (first " + first.Searched + " bytes of " + file.Length + ", then " + second.Searched + "; the small file has " + good.Length + ")");

                // what each wrong small file brings: the right history, the history untouched, and, where it can be written, a right small file for the next load
                string Try(byte[] small, bool remade = true, Action before = null, Action after = null)
                {
                    Put(s.Of(), file);
                    if (small == null) Drop(s.Small()); else Put(s.Small(), small);
                    before?.Invoke();
                    string wrong;
                    try
                    {
                        wrong = Differs(Whole(s), want, s.Hour);
                        if (wrong == null && !Take(s.Of()).SequenceEqual(file)) wrong = "the history itself was written to";
                    }
                    finally { after?.Invoke(); }
                    if (wrong != null || !remade) return wrong;
                    Seen next = Whole(s);
                    wrong = Differs(next, want, s.Hour);
                    return wrong != null ? "at the next load: " + wrong : next.Searched != 0 ? "at the next load " + next.Searched + " bytes were searched: it hadn't been made anew" : null;
                }
                void Tried(string what, string wrong) => Check(wrong == null, "memory.history-places: " + what + ": the history is right, and the small file is made anew" + (wrong == null ? "" : ". " + wrong));

                Tried("no small file", Try(null));
                Tried("an empty one", Try(new byte[0]));
                var utf = new UTF8Encoding(false);
                var odd = new List<string>();
                foreach (string text in new[] { " ", "{", "{}", "[]", "[[]]", "null", "0", "-1", "\"A\"", "true", "garbage", "{\"a\":1}", "[1,2,3]", "{\"hours\":1000,\"load\":\"A\"}", new string('\0', 500), new string('[', 5000) })
                {
                    string wrong = Try(utf.GetBytes(text));
                    if (wrong != null) odd.Add(Cut(text.Replace('\0', '0')) + ": " + wrong);
                }
                Check(odd.Count == 0, "memory.history-places: a small file with something else in it changes nothing, and is made anew (16 kinds)" + First(odd));
                odd.Clear();
                int step = Math.Max(1, good.Length / 60), cuts = 0;
                for (int n = 1; n < good.Length; n += step, cuts++)
                {
                    string wrong = Try(good.Take(n).ToArray());
                    if (wrong != null) odd.Add("cut after " + n + " bytes: " + wrong);
                }
                Check(odd.Count == 0 && cuts > 5, "memory.history-places: a small file cut off at " + cuts + " places changes nothing, and is made anew" + First(odd));

                // of another realm, of another campaign, of an earlier day and of a later one
                var other = new Save { Campaign = s.Campaign, Realms = new[] { "dg" }, H = s.H, At = s.At };
                Put(other.Of("dg"), new Written().Say("A", 1101, "Khamul rides.").Say("X", 1102, "Other.").Say("B", 1211, "Khamul rests.").Bytes);
                Whole(other, "dg");
                Tried("another realm's", Try(Take(other.Small("dg"))));
                var elsewhere = new Save { Campaign = NewCampaign("small"), H = s.H, At = s.At };
                Put(elsewhere.Of(), Stretches("In another campaign, "));
                Whole(elsewhere);
                Tried("another campaign's, with the same sessions", Try(Take(elsewhere.Small())));
                byte[] Of(byte[] history) { Put(elsewhere.Of(), history); Drop(elsewhere.Small()); Whole(elsewhere); return Take(elsewhere.Small()); }
                int[] ends = LineEnds(file);
                Tried("one from an earlier day, when the history was half as long", Try(Of(file.Take(ends[ends.Length / 2]).ToArray())));
                Tried("one from when it ended in the middle of a line", Try(Of(file.Take(ends[ends.Length / 2] + 11).ToArray())));
                Tried("one of a longer history", Try(Of(file.Concat(new Written().Say("B", 1299, "More.").Say("Y", 1300, "More.").Bytes).ToArray())));
                Tried("one of an empty history", Try(Of(new byte[0])));
                Tried("one of a history as long to the byte, with the sessions the other way round", Try(Of(utf.GetBytes(utf.GetString(file).Replace("\"load\":\"A\"", "\"load\":\"?\"").Replace("\"load\":\"X\"", "\"load\":\"A\"").Replace("\"load\":\"?\"", "\"load\":\"X\"")))));

                // the good one with one thing in it changed
                odd.Clear();
                int changed = 0;
                JToken tree = null;
                try { tree = JToken.Parse(utf.GetString(good)); } catch (Exception) { /* what is in it is free */ }
                if (tree != null)
                {
                    List<JToken> all = Below(tree).ToList();
                    var r = new Random(5);
                    foreach (int at in Enumerable.Range(0, all.Count).OrderBy(i => r.Next()).Take(220))
                        foreach (string how in Ways(all[at]).OrderBy(i => r.Next()).Take(3))
                        {
                            JToken copy = tree.DeepClone();
                            string was = Cut(all[at].ToString(Newtonsoft.Json.Formatting.None));
                            if (!Change(Below(copy).ElementAt(at), how)) continue;
                            changed++;
                            string wrong = Try(utf.GetBytes(copy.ToString(Newtonsoft.Json.Formatting.None)), false);
                            if (wrong != null) odd.Add(all[at].Path + " (" + was + ") " + how + ": " + wrong);
                        }
                }
                Check(odd.Count == 0, "memory.history-places: a small file with one number, name or part in it changed, taken out or doubled never changes the history (" + changed + " tried)" + First(odd));

                // where it can't be read or written at all
                FileStream hold = null;
                Tried("one held by another program", Try(good, false, () => hold = new FileStream(s.Small(), FileMode.Open, FileAccess.ReadWrite, FileShare.None), () => hold.Dispose()));
                Tried("one that may only be read, and is wrong", Try(utf.GetBytes("{}"), false, () => File.SetAttributes(s.Small(), FileAttributes.ReadOnly), () => File.SetAttributes(s.Small(), FileAttributes.Normal)));
                Tried("a folder in its place", Try(null, false, () => Directory.CreateDirectory(s.Small()), () => { if (Directory.Exists(s.Small())) Directory.Delete(s.Small(), true); }));
                Tried("and after all this the good one again", Try(good));
            }

            private static byte[] Stretches(string front)
            {
                var w = new Written();
                string[] order = { null, "A", "X", "A", "Y", "B", "X", null, "B", "C", "A", "Y", "B" };
                for (int k = 0; k < order.Length; k++)
                    for (int i = 0; i < 5 + k * 5 % 13; i++) w.Say(order[k], 1000 + k * 24 + i, front + "Stretch " + k + " of " + (order[k] ?? "none") + ", line " + i + ".");
                return w.Bytes;
            }

            private static int[] LineEnds(byte[] b) => Enumerable.Range(0, b.Length).Where(i => b[i] == 10).Select(i => i + 1).ToArray();

            private static IEnumerable<JToken> Below(JToken t) => new[] { t }.Concat(t.Children().SelectMany(Below)).Where(x => !(x is JProperty));

            private static string[] Ways(JToken t)
            {
                switch (t.Type)
                {
                    case JTokenType.Integer: return new[] { "one more", "one less", "0", "doubled", "less than 0", "very large", "taken out", "a word" };
                    case JTokenType.Float: return new[] { "one more", "0", "taken out" };
                    case JTokenType.String: return new[] { "another word", "empty", "taken out", "null" };
                    case JTokenType.Array: return new[] { "taken out", "emptied", "the first gone", "the last gone", "the last twice", "turned round" };
                    default: return new[] { "taken out", "null" };
                }
            }

            private static bool Change(JToken t, string how)
            {
                void Set(JToken v) { if (t.Parent == null) return; t.Replace(v); }
                switch (how)
                {
                    case "one more": Set((double)t + 1 == Math.Floor((double)t + 1) ? new JValue((long)(double)t + 1) : new JValue((double)t + 1)); return true;
                    case "one less": Set((long)t - 1); return true;
                    case "0": if ((double)t == 0) return false; Set(0); return true;
                    case "doubled": if ((long)t == 0) return false; Set((long)t * 2); return true;
                    case "less than 0": Set(-5); return true;
                    case "very large": Set(4000000000000L); return true;
                    case "a word": Set("word"); return true;
                    case "another word": Set((string)t == "A" ? "X" : "A"); return true;
                    case "empty": Set(""); return true;
                    case "null": Set(JValue.CreateNull()); return true;
                    case "emptied": if (!t.HasValues) return false; ((JArray)t).Clear(); return true;
                    case "the first gone": if (!t.HasValues) return false; ((JArray)t).RemoveAt(0); return true;
                    case "the last gone": if (!t.HasValues) return false; ((JArray)t).RemoveAt(((JArray)t).Count - 1); return true;
                    case "the last twice": if (!t.HasValues) return false; ((JArray)t).Add(((JArray)t).Last.DeepClone()); return true;
                    case "turned round": if (((JArray)t).Count < 2) return false; { List<JToken> back = ((JArray)t).Reverse().Select(x => x.DeepClone()).ToList(); ((JArray)t).Clear(); foreach (JToken x in back) ((JArray)t).Add(x); } return true;
                    case "taken out": if (t.Parent is JProperty p) p.Remove(); else if (t.Parent is JArray) t.Remove(); else return false; return true;
                }
                return false;
            }

            /// <summary>The history itself changed by hand while the small file still tells of the old one.</summary>
            private void HistoryChanged()
            {
                var utf = new UTF8Encoding(false);
                byte[] file = Stretches("");
                string[] lines = utf.GetString(file).Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                byte[] Join(IEnumerable<string> l) => utf.GetBytes(string.Concat(l.Select(x => x + "\r\n")));
                string Load(string line) => (string)JObject.Parse(line)["load"];
                var s = new Save { Campaign = NewCampaign("changed"), H = Came("D", (null, 1100), ("A", 1210), ("B", 1300)), At = 1300 };
                void Now(string what, byte[] changed)
                {
                    Put(s.Of(), file);
                    Drop(s.Small());
                    Whole(s);
                    Put(s.Of(), changed);
                    string wrong = Differs(Whole(s), Want(s, "orcs", changed), s.Hour);
                    if (wrong == null && (wrong = Differs(Whole(s), Want(s, "orcs", changed), s.Hour)) != null) wrong = "at the next load: " + wrong;
                    if (wrong == null && !Take(s.Of()).SequenceEqual(changed)) wrong = "the history was written to";
                    Check(wrong == null, "memory.history-places: the history is the truth: " + what + ": what stands there now counts" + (wrong == null ? "" : ". " + wrong));
                }
                Now("an older copy put back, shorter", Join(lines.Take(lines.Length * 2 / 3)));
                Now("cut off in the middle of a line", file.Take(file.Length / 2 + 7).ToArray());
                Now("emptied", new byte[0]);
                Now("another, longer history in its place", Join(lines.Reverse().Concat(new[] { Json("A", 1200, "Added."), Json("X", 1200, "Added.") })));
                Now("lines taken out in front, as many put at the end", Join(lines.Skip(7).Concat(lines.Take(7))));
                Now("its line ends changed, and lines added until it is longer than before", utf.GetBytes(string.Concat(lines.Select(x => x + "\n")) + string.Concat(Enumerable.Range(0, 5).Select(i => Json("B", 1290 + i, "Added " + i + ".") + "\n"))));

                // the first and the last line of each stretch given to another session, with the length kept
                var begins = Enumerable.Range(0, lines.Length).Where(i => i == 0 || Load(lines[i]) != Load(lines[i - 1])).ToList();
                var wrongs = new List<string>();
                int tried = 0;
                foreach (int at in begins.Concat(begins.Skip(1).Select(i => i - 1)).Concat(new[] { lines.Length - 1 }).Distinct())
                    foreach (string to in new[] { "A", "X", "Z" })
                    {
                        string was = Load(lines[at]);
                        if (was == null || was == to) continue;
                        string[] now = (string[])lines.Clone();
                        now[at] = now[at].Replace("\"load\":\"" + was + "\"", "\"load\":\"" + to + "\"");
                        byte[] changed = Join(now);
                        Put(s.Of(), file);
                        Drop(s.Small());
                        Whole(s);
                        Put(s.Of(), changed);
                        tried++;
                        string wrong = Differs(Whole(s), Want(s, "orcs", changed), s.Hour);
                        if (wrong != null) wrongs.Add("line " + at + " from " + was + " to " + to + ": " + wrong);
                    }
                Check(wrongs.Count == 0 && tried > 20, "contract Files: a stretch that no longer begins or ends with its session's line is noticed, also in another save's stretch and with the length kept (" + tried + " tried)" + First(wrongs));

                // a line in the middle of one of its own stretches
                int own = begins.First(i => Load(lines[i]) == "B") + 2;
                string[] mine = (string[])lines.Clone();
                mine[own] = mine[own].Replace("Stretch", "STRETCH");
                Now("a line in the middle of its own stretch reads otherwise, as long as before", Join(mine));
                mine[own] = lines[own].Replace("\"load\":\"B\"", "\"load\":\"Z\"");
                Now("a line in the middle of its own stretch given to another session, as long as before", Join(mine));
                Put(s.Of(), file);
                Drop(s.Small());
                Whole(s);
                Put(s.Of(), Join(mine));
                Whole(s);
                Seen z = Whole(new Save { Campaign = s.Campaign, H = Came("D2", ("Z", 1300)), At = 1300 });
                Check(z.Count == 1, "contract Files: an own stretch that doesn't read as noted is noticed when it is read, and the small file made anew: the other session's save finds its line at the next load (" + z.Count + ")");
                var put = lines.ToList();
                put.Insert(begins.First(i => Load(lines[i]) == "X") + 3, Json("A", 1205, "Put in by hand."));
                Now("a line of its own put into the middle of another's stretch", Join(put));
                Drop(s.Of());
                Seen gone = Whole(s);
                Check(gone.Open && gone.Count == 0, "memory.history-places: the history taken away, only the small file left: an empty history (" + gone.Count + " lines)");
            }

            // ---------- memory.own-sessions: what a load costs ----------

            [StructLayout(LayoutKind.Sequential)]
            private struct Io { public ulong Reads, Writes, Others, ReadBytes, WriteBytes, OtherBytes; }
            [DllImport("kernel32.dll")] private static extern bool GetProcessIoCounters(IntPtr process, out Io io);
            private static long BytesRead() { GetProcessIoCounters(Process.GetCurrentProcess().Handle, out Io io); return (long)io.ReadBytes; }

            private void Cost()
            {
                const int own = 3000;
                Save few = Big("cost", own, 1), many = Big("cost", own, 40);
                long size = new FileInfo(many.Of()).Length, small = new FileInfo(few.Of()).Length;
                Seen f1 = Whole(few), f2 = Whole(few), m1 = Whole(many);
                long before = BytesRead();
                Seen m2 = Whole(many);
                long took = BytesRead() - before;
                Check(f1.Count == own && m1.Count == own && f2.Count == own && m2.Count == own, "memory.own-sessions: " + own + " lines of its own, among " + own + " and among " + own * 40 + " of other games, are all there (" + f2.Count + ", " + m2.Count + ")");
                Check(f1.Read == own && f2.Read == own && m1.Read == own && m2.Read == own, "memory.own-sessions: a load reads only the lines of its sessions, however many others there are (" + f1.Read + ", " + f2.Read + "; " + m1.Read + ", " + m2.Read + ")");
                Check(f2.Searched == 0 && m2.Searched == 0, "contract Reading: with the noted places fitting and nothing added, no byte is searched (" + f2.Searched + ", " + m2.Searched + ")");
                Check(m1.Searched >= size - 4096 && m1.Searched <= size + 4096 && f1.Searched >= small - 4096, "contract Reading: the first time the whole file is searched, and it is counted so (" + m1.Searched + " of " + size + " bytes)");
                Check(took < 4000000, "memory.own-sessions: and counted by Windows, a load of a history of " + size / 1000000 + " MB reads about its own " + own * 175 / 1000 + " KB, not the rest (" + took / 1000 + " KB)");

                // other games are played, then this one goes on
                var w = new Written();
                for (int i = 0; i < 500; i++) w.Say("Y", 2000 + i, "Played elsewhere, " + i + ".");
                using (var to = new FileStream(many.Of(), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) to.Write(w.Bytes, 0, w.Bytes.Length);
                Seen m3 = Whole(many), m4 = Whole(many);
                Check(m3.Count == own && m3.Read == own && m3.Searched > 0 && m3.Searched <= w.Bytes.Length + 4096 && m4.Searched == 0,
                      "contract Files: lines added at the end are no misfit: only they are looked through, and once (" + m3.Searched + " of " + w.Bytes.Length + " added bytes, then " + m4.Searched + ")");
                Begin(many);
                FirstHours(many);
                Pieces();
                long at = Take(many.Of()).Length;
                for (int i = 0; i < 300; i++) Chronicle.For("orcs").Line(5001 + i * 0.01, "order", "Played on, " + i + ".");
                long added = Take(many.Of()).Length - at;
                Save next = Later(many, 5010, "L3");
                Seen n1 = Whole(next), n2 = Whole(next);
                Check(n1.Count == own + 300 && n1.Read == own + 300 && n1.Searched <= added + 4096 && n2.Count == own + 300 && n2.Searched == 0,
                      "memory.own-sessions: this game played on and loaded again: its own lines and the new ones are read, and at most the new ones searched (" + n1.Read + " lines, " + n1.Searched + " of " + added + " bytes, then " + n2.Searched + ")");
                // a session's lines after the save's hour are its session's: read, but not shown
                var early = new Save { Campaign = many.Campaign, H = Came("L4", ("L1", 3000)), At = 3000 };
                Seen e = Whole(early);
                Check(e.Count > 0 && e.Count < own && e.Read == own && Differs(e, Want(early, "orcs", Take(early.Of())), early.Hour) == null, "memory.own-sessions: a save in the middle of a session shows its lines up to its hour, and LinesRead counts all that had to be taken apart for that (" + e.Count + " of " + own + ", " + e.Read + " read)");
                var none = new Save { Campaign = many.Campaign, H = new History { Load = "L5", Found = "new" }, At = 2000 };
                Seen no = Whole(none);
                Check(no.Open && no.Count == 0 && no.Read == 0, "memory.own-sessions: a new game in the same folder reads no line (" + no.Read + ")");
            }

            // ---------- memory.piece-most ----------

            [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
            [DllImport("kernel32.dll")] private static extern bool GetThreadTimes(IntPtr thread, out long made, out long ended, out long kernel, out long user);
            /// <summary>What this thread itself has worked, in ms (steps of 16): a busy computer doesn't make it longer.</summary>
            private static double Worked() { GetThreadTimes(GetCurrentThread(), out _, out _, out long k, out long u); return (k + u) / 10000.0; }

            private void SmallPieces()
            {
                Save s = Big("pieces", 60000, 3);
                double longest = double.MaxValue, all = 0;
                int pieces = 0, at = 0;
                foreach (string how in new[] { "the first time", "with the small file there" })
                {
                    longest = double.MaxValue;
                    // three tries, the best counts: Windows or the clearing of memory may hold up any one
                    for (int t = 0; t < 3 && longest > 60; t++)
                    {
                        if (how == "the first time") Drop(s.Small());
                        GC.Collect();
                        double most = 0, whole = Worked();
                        int n = 0, where = 0;
                        double b = Worked();
                        Begin(s);
                        double after = Worked();
                        if (after - b > 150) most = after - b;
                        FirstHours(s);
                        for (Action a = Chronicle.NextStep(); a != null; a = Chronicle.NextStep())
                        {
                            b = Worked();
                            a();
                            double ms = Worked() - b;
                            n++;
                            if (ms > most) { most = ms; where = n; }
                        }
                        if (most < longest) { longest = most; pieces = n; at = where; all = Worked() - whole; }
                    }
                    Check(Chronicle.For("orcs").Count == 60000 && longest <= 95, "memory.piece-most: a history of 60,000 lines of its own is read in pieces of about 50 milliseconds, " + how + ": the longest worked " + longest.ToString("0") + " (piece " + at + " of " + pieces + ", " + all.ToString("0") + " in all)");
                    Check(pieces >= 3 && pieces >= all / 95, "memory.piece-most: and there are pieces enough for that, " + how + " (" + pieces + ")");
                }
            }

            // ---------- memory.left-reading ----------

            /// <summary>The two saves of one long campaign and one of another, each with marks of its own in every line.</summary>
            private (Save Old, Save Branch, Save Other) Left()
            {
                Save old = Big("left", 24000, 1, "orcs", "dg");
                foreach (string realm in old.Realms) old.Game[realm] = new List<ChronicleEntry> { Game(1500, "OldRecord of " + realm + ".") };
                var branch = new Save { Campaign = old.Campaign, Realms = old.Realms, H = Came("B1", ("X3", 2005)), At = 2005 };
                branch.Game["dg"] = new List<ChronicleEntry> { Game(1400, "BranchRecord.") };
                var other = new Save { Campaign = NewCampaign("left"), Realms = old.Realms, H = Came("O2", ("O1", 1200)), At = 1200 };
                foreach (string realm in other.Realms) Put(other.Of(realm), new Written().Say("O1", 1100, "Of the other campaign.").Say("L1", 1101, "Not of it.").Say("O1", 1199, "Of it too.").Bytes);
                other.Game["orcs"] = new List<ChronicleEntry> { Game(1000, "OtherRecord.") };
                return (old, branch, other);
            }

            /// <summary>Loads a save and looks at it whole; a line told before its first hour is in it. Null when it is what it must be.</summary>
            private string LoadedRight(Save s, string mark)
            {
                var files = new Dictionary<string, byte[]>();
                Begin(s);
                foreach (string r in s.Realms) files[r] = Take(s.Of(r));
                Chronicle.For("dg").Line(s.Hour, "order", "New " + mark);
                FirstHours(s);
                Pieces();
                return RightNow(s, files, mark);
            }

            private string RightNow(Save s, Dictionary<string, byte[]> files, string mark)
            {
                foreach (string r in s.Realms)
                {
                    List<Row> want = Want(s, r, files[r]);
                    if (r == "dg" && mark != null) want.Add(Said(s.Hour, "New " + mark, "order"));
                    string wrong = Differs(Look(r, s.Hour), want, s.Hour);
                    if (wrong != null) return r + ": " + wrong;
                    Added(files[r], Take(s.Of(r)), out wrong);
                    if (wrong != null) return r + ": " + wrong;
                }
                return Chronicle.NextStep() != null ? "a piece is left" : null;
            }

            private void LeftReading()
            {
                (Save old, Save branch, Save other) = Left();
                int unreadable = Diag.AlarmCount("history_unreadable");
                var odd = new List<string>();
                var lost = new List<string>();
                int k = 0;
                for (bool whole = false; !whole && k < 60; k++)
                {
                    // the old game: k pieces, its first hour somewhere among them, lines before and after it
                    if (k % 2 == 0) foreach (string r in old.Realms) Drop(old.Small(r));
                    Begin(old);
                    foreach (string r in old.Realms) Chronicle.For(r).Line(5001, "order", "Old, waiting, " + k);
                    Pieces(k / 2);
                    FirstHours(old);
                    foreach (string r in old.Realms) Chronicle.For(r).Line(5001, "order", "Old, after the first hour, " + k);
                    Chronicle.FromNotice(new Notice { Id = 1, Hours = 5001, Kind = "war", Text = "Old notice, " + k, Factions = { "orcs", "dg" } });
                    Pieces(k - k / 2);
                    whole = old.Realms.All(r => Chronicle.For(r).Open);
                    Action late = k % 3 == 0 ? Chronicle.NextStep() : null;
                    foreach (string r in old.Realms)
                        if (Rows(Take(old.Of(r))).Count(x => x.Text == "Old, after the first hour, " + k && x.Load == "L2") != 1) lost.Add(r + ", after " + k + " pieces");
                    Save next = k % 3 == 0 ? other : k % 3 == 1 ? branch : new Save { Campaign = old.Campaign, Realms = old.Realms, H = old.H, At = old.At };
                    if (k % 3 == 2) foreach (string r in old.Realms) next.Game[r] = old.Game[r];
                    if (k % 3 == 2) next.H = Came("L" + (100 + k), ("L1", 5000));
                    string wrong;
                    if (late == null) wrong = LoadedRight(next, "line " + k);
                    else
                    {
                        // a piece of the old game that was already handed out
                        var files = next.Realms.ToDictionary(r => r, r => Take(next.Of(r)));
                        Begin(next);
                        late();
                        FirstHours(next);
                        Pieces();
                        wrong = RightNow(next, files, null);
                    }
                    if (wrong != null) odd.Add("after " + k + " pieces, then " + (k % 3 == 0 ? "another campaign" : k % 3 == 1 ? "another branch" : "the same save") + ": " + wrong);
                    if (Chronicle.For("orcs").Count != 0 && Look("orcs", next.Hour).Text.Contains("Old,")) odd.Add("after " + k + " pieces a line of the old game is in the new one");
                }
                Check(k > 3, "contract Reading: the long histories were left at " + k + " points of their reading");
                Check(odd.Count == 0, "memory.left-reading: another save loaded at each of " + k + " points of a reading: nothing of the game before gets into the one now up: no line, no record, no piece" + First(odd));
                Check(lost.Count == 0, "memory.history-lines: a line written while a history was read is in its file, also when the reading was left" + First(lost));
                Check(Diag.AlarmCount("history_unreadable") == unreadable, "memory.left-reading: a reading that is left isn't told as a history that can't be read, not even when a piece already handed out comes after the new load (" + (Diag.AlarmCount("history_unreadable") - unreadable) + " alarms)");
                FileStream alone = null;
                try { alone = new FileStream(old.Of(), FileMode.Open, FileAccess.ReadWrite, FileShare.None); } catch (IOException) { /* still open */ }
                Begin(other);
                FirstHours(other);
                Pieces();
                alone?.Dispose();
                try { alone = new FileStream(old.Of(), FileMode.Open, FileAccess.ReadWrite, FileShare.None); } catch (IOException) { alone = null; }
                Check(alone != null, "memory.left-reading: the history of the game before is let go: once the new one is up, another program can have it");
                alone?.Dispose();
                byte[] file = Take(old.Of());
                var again = new Save { Campaign = old.Campaign, Realms = old.Realms, H = Came("L999", ("L1", 5000), ("L2", 5002)), At = 5002 };
                string right = LoadedRight(again, "at the end");
                Check(right == null, "memory.left-reading: and the long histories, left so often, are right when at last read to their end (" + Rows(file).Count + " lines in one)" + (right == null ? "" : ". " + right));
            }

            private void QuickLoads()
            {
                (Save old, Save branch, Save other) = Left();
                var odd = new List<string>();
                int tried = 0;
                foreach (int a in new[] { 0, 1, 3 })
                    foreach (int b in new[] { 0, 1, 2 })
                        foreach (Save last in new[] { other, branch, old })
                        {
                            foreach (string r in old.Realms) if (tried % 2 == 0) Drop(old.Small(r));
                            Begin(old);
                            if (a % 2 == 1) FirstHours(old);
                            Chronicle.For("dg").Line(5001, "order", "Old 1.");
                            Pieces(a);
                            Save middle = last == branch ? other : branch;
                            Begin(middle);
                            Chronicle.For("dg").Line(middle.Hour, "order", "Old 2.");
                            if (b % 2 == 1) FirstHours(middle);
                            Pieces(b);
                            // the last one has a session of its own each time, as every load has
                            var up = new Save { Campaign = last.Campaign, Realms = last.Realms, H = Copy(last.H), At = last.At };
                            up.H.Load = "Q" + ++tried;
                            foreach (KeyValuePair<string, List<ChronicleEntry>> kv in last.Game) up.Game[kv.Key] = kv.Value;
                            string wrong = LoadedRight(up, "line " + tried);
                            if (wrong != null) odd.Add(a + " and " + b + " pieces, then " + (last == other ? "another campaign" : last == branch ? "a branch" : "the long one") + ": " + wrong);
                        }
                Check(odd.Count == 0, "memory.left-reading: three loads in quick succession, " + tried + " times: only the last one's history is there, and whole" + First(odd));
            }

            // ---------- the world of an hour ----------

            private static PartyRow Lord(string id, string name, string realm, float x, float y, int men) => new PartyRow { Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = realm, Kind = "lord", Men = men, SizeLimit = men + 50, Strength = men * 1.5f, Speed = 5, FoodDays = 20, X = x, Y = y, Doing = "Hold", Spottable = true };

            private static Snapshot One(double hours, params PartyRow[] more) => ToolWorld(hours, new[] { Lord("bolg", "Bolg", "orcs", 104, 100, 300) }.Concat(more).ToArray());

            /// <summary>An hour with both realms in it, each with a lord of its own.</summary>
            private static Snapshot Two(double hours, params PartyRow[] more)
            {
                Snapshot s = One(hours, more);
                s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" } };
                s.FactionNames["dg"] = "Dol Guldur";
                Add(s, new SettlementRow { Id = "town_dg", Name = "Dol Guldur", Kind = "town", Faction = "dg", X = 400, Y = 400, Garrison = 500, Militia = 100 });
                Add(s, Lord("khamul", "Khamul", "dg", 402, 400, 400));
                s.Seats = new List<SeatSight>
                {
                    new SeatSight { Realm = "orcs", Sees = s.WatchedSees, Inspected = s.InspectedByWatched, Hostile = s.HostileToWatched },
                    new SeatSight { Realm = "dg", Sees = new Dictionary<string, Sighting>(), Inspected = new HashSet<string> { "town_dg" }, Hostile = new HashSet<string> { "player_k" } }
                };
                return s;
            }

            /// <summary>Everything in a realm's channel an agent reads as a report, a briefing or an answer, as it stands now.</summary>
            private static Dictionary<string, string> Papers(string dir)
            {
                Files.FlushAll();
                var all = new Dictionary<string, string>();
                foreach (string f in new[] { "poke.txt", "poke.json", "pokes.log", "report.txt", "council.txt" }) all[f] = ReadIf(Path.Combine(dir, f));
                foreach (string sub in new[] { "book", "lookups" })
                    if (Directory.Exists(Path.Combine(dir, sub)))
                        foreach (string f in Directory.GetFiles(Path.Combine(dir, sub), "*", SearchOption.AllDirectories)) all[f] = ReadIf(f) + File.GetLastWriteTimeUtc(f).Ticks;
                return all;
            }

            private static string Changed(Dictionary<string, string> a, Dictionary<string, string> b)
                => string.Join(", ", a.Keys.Union(b.Keys).Where(k => (a.TryGetValue(k, out string x) ? x : null) != (b.TryGetValue(k, out string y) ? y : null)).Select(Path.GetFileName));

            private static List<JObject> Pokes(string realm)
            {
                Files.FlushAll();
                return ReadIf(Path.Combine(Brain.Dir, "pokes_" + realm + ".jsonl")).Split('\n').Where(l => l.Trim().Length > 0).Select(BannerlordAgents.Json.Raw).ToList();
            }

            private static int Report()
            {
                int n = 0;
                for (Action a = Brain.NextStep(); a != null && n < 100000; a = Brain.NextStep()) { a(); n++; }
                return n;
            }

            // ---------- memory.report-waits ----------

            private void ReportsWait()
            {
                Save s = Big("reports", 30000, 1, "orcs", "dg");
                Put(s.Of("orcs"), LongHistory(100, 1, "orcs"));
                Begin(s);
                Dictionary<string, string> o0 = Papers(Folder("orcs")), d0 = Papers(Folder("dg"));
                Brain.Decide(Two(5001));
                bool unread = !Chronicle.For("orcs").Open && !Chronicle.For("dg").Open && Chronicle.For("dg").Count == 0;
                var odd = new List<string>();
                int looks = 0, n = 0;
                void Look1()
                {
                    if (Chronicle.For("orcs").Open && Chronicle.For("dg").Open) return;
                    looks++;
                    if (Brain.NextStep() != null) odd.Add("after " + n + " pieces a report step is there");
                    string c = Changed(o0, Papers(Folder("orcs"))) + Changed(d0, Papers(Folder("dg")));
                    if (c.Length > 0) odd.Add("after " + n + " pieces these papers had changed: " + c);
                }
                Look1();
                // hours go on meanwhile, with an enemy army seen in one of them only, and a raid
                for (Action a = Chronicle.NextStep(); a != null; a = Chronicle.NextStep())
                {
                    a();
                    n++;
                    if (n == 1) Brain.Decide(Two(5002, Lord("comer", "Elladan", "player_k", 108, 100, 700)));
                    if (n == 2) Brain.OnNotice(new Notice { Id = NoticeIds.Next(), Hours = 5002.5, Kind = "raided", Text = "Orc Village is being raided by Elladan.", Factions = { "orcs" }, Party = "p_comer" });
                    if (n == 2) Brain.Decide(Two(5003));
                    Look1();
                }
                Check(unread && looks > 2 && odd.Count == 0, "memory.report-waits: while one realm's history isn't whole no round begins and no realm gets a report, however many hours come (" + looks + " looks, unread at first: " + unread + ")" + First(odd));
                if (n < 2) Brain.Decide(Two(5003));
                int steps = Report();
                List<JObject> orcs = Pokes("orcs"), dg = Pokes("dg");
                string po = ReadIf(Path.Combine(Folder("orcs"), "poke.txt")), pd = ReadIf(Path.Combine(Folder("dg"), "poke.txt"));
                Check(steps > 0 && orcs.Count == 1 && dg.Count == 1 && (double)orcs[0]["hours"] == 5003 && (double)dg[0]["hours"] == 5003, "contract What waits: once both are whole one round reports the newest hour to both (" + orcs.Count + " and " + dg.Count + ", of hour " + orcs.FirstOrDefault()?["hours"] + ")");
                bool all = Enumerable.Range(94, 6).All(i => po.Contains("Lately orcs " + i + ",")) && Enumerable.Range(29994, 6).All(i => pd.Contains("Lately dg " + i + ","));
                Check(all, "memory.report-waits: and each report has the whole history of the last two days in it, to the last line of the file");
                Check(n < 2 || po.Contains("Elladan") && po.Contains("Orc Village is being raided") && Chronicle.For("orcs").Last(1000).Split('\n').Count(l => l.Contains("Orc Village is being raided by Elladan.")) == 1,
                      "memory.report-waits: what was seen and told in the hours meanwhile is in it, and in the history once");
                Brain.Decide(Two(5004));
                Check(Brain.NextStep() != null && Report() >= 0, "contract What waits: the hours after that are reported as ever");
            }

            private static void Ask(string realm, string dir, string id)
            {
                string orders = Path.Combine(dir, "orders");
                Directory.CreateDirectory(orders);
                File.WriteAllText(Path.Combine(orders, Channel.BriefingRequest + "-" + id + ".json"), "{\"asked\":\"now\"}");
                File.WriteAllText(Path.Combine(orders, Channel.BookRequest + "-" + id + ".json"), "{}");
                File.WriteAllText(Path.Combine(orders, "page-request-" + id + ".json"), "{\"page\":\"lord_nobody\"}");
                AgentChannel.For(realm).Scan();
            }

            private static string Answers(string dir, string id)
            {
                Files.FlushAll();
                string stamp = ReadIf(Path.Combine(dir, "book", "now.txt")), page = ReadIf(Path.Combine(dir, "book", "pages", "page-request-" + id + ".txt"));
                return (stamp.StartsWith(Channel.BookRequest + "-" + id + "\n", StringComparison.Ordinal) ? "book" : "") + (page.Length > 0 ? " page" : "") + (ReadIf(Path.Combine(dir, "council.txt")).Length > 0 ? " briefing" : "");
            }

            private static void NoPapers(string dir)
            {
                foreach (string f in new[] { "council.txt", "report.txt" }) Drop(Path.Combine(dir, f));
                if (Directory.Exists(Path.Combine(dir, "book"))) Directory.Delete(Path.Combine(dir, "book"), true);
            }

            private void RequestsWait()
            {
                string dir = Folder("orcs");
                // asked before the first hour: the old answer, that no hour has been copied yet
                Save s = Big("asked", 20000, 1);
                string Told(bool aside)
                {
                    Begin(s);
                    NoPapers(dir);
                    Chronicle.Aside = aside;
                    if (!aside) Begin(s, false);
                    Ask("orcs", dir, "early");
                    Writes.Drain();
                    Files.FlushAll();
                    return ReadIf(Path.Combine(dir, "book", "pages", "page-request-early.txt")) + "|" + ReadIf(Path.Combine(dir, "book", "now.txt")).Contains("no hour of your realm has been copied yet") + "|" + ReadIf(Path.Combine(dir, "council.txt"));
                }
                string old = Told(false), now = Told(true);
                Check(old == now && old.Contains("|True|") && !Chronicle.For("orcs").Open, "contract What waits: a book, a page and a briefing asked for before the first hour get their old answer, that no hour has been copied yet (" + Cut(now.Replace("\n", " ")) + ")");

                Begin(s);
                NoPapers(dir);
                Brain.Decide(One(5001));
                Ask("orcs", dir, "soon");
                int pending = Writes.Pending, n = 0;
                var odd = new List<string>();
                bool pieces = false;
                for (Action a = Writes.Next(); a != null && n < 100000; a = Writes.Next())
                {
                    bool open = Chronicle.For("orcs").Open;
                    a();
                    n++;
                    string there = Answers(dir, "soon") + (ReadIf(Path.Combine(dir, "book", "started.txt")).Length > 0 ? " started" : "");
                    if (!open && there.Length > 0) odd.Add("step " + n + ", the history not whole: " + there);
                    if (!open) pieces = true;
                    if (n > 20 && open) break;
                }
                bool whole = Chronicle.For("orcs").Open;
                Writes.Drain();
                Check(pending > 0 && pieces && whole && odd.Count == 0, "contract Reading: Writes.Next gives the pieces before any write of its own, so a book, a page or a briefing asked for meanwhile comes after them (" + pending + " asked, whole: " + whole + ")" + First(odd));
                Check(Answers(dir, "soon") == "book page briefing", "memory.report-waits: and then each is answered (" + Answers(dir, "soon") + ")");
            }

            private void RealmNotThere()
            {
                Save s = Big("absent", 20000, 1, "orcs", "dg");
                Put(s.Of("orcs"), LongHistory(100, 1, "orcs"));
                Begin(s);
                // Dol Guldur has an agent and a history, but it isn't in the hour (it has fallen, or stands under somebody else's banner)
                Brain.Decide(One(5001));
                Pieces();
                bool open = Chronicle.For("orcs").Open, never = !Chronicle.For("dg").Open;
                int steps = Report();
                Check(open && never && steps > 0 && Pokes("orcs").Count == 1, "contract What waits: a realm that isn't in the newest hour holds up no report of the others (" + steps + " steps, " + Pokes("orcs").Count + " reports)");
            }

            // ---------- memory.no-order-waits ----------

            private void AtOnce()
            {
                Save s = Big("order", 20000, 1, "orcs", "dg");
                var moves = new List<int>();
                Action<int, Move> kept = Runner.MoveSink;
                Runner.MoveSink = (id, m) => moves.Add(id);
                var held = new List<FileStream>();
                try
                {
                    // nobody can open the histories while the hour's orders run: whoever tries is found out
                    Begin(s);
                    foreach (string r in s.Realms) held.Add(new FileStream(s.Of(r), FileMode.Open, FileAccess.ReadWrite, FileShare.None));
                    int alarms = Diag.AlarmCount("history_unreadable");
                    Brain.Decide(Two(5001));
                    Runner.Start(9701, new ToolOrder { Tool = "goto", Lord = "lord_bolg", LordName = "Bolg", Party = "p_bolg", At = "castle_two", Realm = "orcs" });
                    Brain.Decide(Two(5002));
                    bool moved = moves.Contains(9701);
                    Check(moved && !s.Realms.Any(r => Chronicle.For(r).Open), "memory.no-order-waits: with every history still unread an order gets its first move (" + moves.Count + " moves)");
                    Check(Diag.AlarmCount("history_unreadable") == alarms && s.Realms.All(r => Chronicle.For(r).LinesRead == 0), "contract What waits: the hour's work reads nothing of a history: with both held by another program it notices nothing");
                }
                finally
                {
                    Runner.MoveSink = kept;
                    foreach (FileStream f in held) f.Dispose();
                    Runner.Ended(9701, "test over");
                }
                // held, and found so before the first hour: the hour doesn't wait for it. Three tries, the quickest counts, so that a busy computer doesn't make it fail
                long quickest = long.MaxValue;
                using (new FileStream(s.Of("orcs"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    for (int t = 0; t < 3; t++)
                    {
                        Begin(s);
                        Pieces();
                        var clock = Stopwatch.StartNew();
                        Brain.Decide(Two(5001));
                        quickest = Math.Min(quickest, clock.ElapsedMilliseconds);
                    }
                Check(quickest < 300, "memory.no-order-waits: an hour's order work doesn't wait for a history another program holds (" + quickest + " ms)");
            }

            // ---------- the lieutenant ----------

            private List<AgentConfig> WithLieutenant(out string channel)
            {
                string lt = Path.Combine(_root, "lieutenant");
                Directory.CreateDirectory(lt);
                File.WriteAllText(Path.Combine(lt, "agent.txt"), "realm = player_k\nmode = live\nlords = all\nchannel = warroom\nkind = lieutenant\n");
                channel = Path.Combine(lt, "warroom");
                List<AgentConfig> all = Configs("orcs");
                all.Add(AgentConfig.Read(lt));
                return all;
            }

            private static Snapshot Mine(double hours)
            {
                var me = new PartyRow { Id = "main_party", Leader = "main_hero", Name = "Aragorn", Faction = "player_k", Kind = "lord", Men = 500, Strength = 900, X = 165, Y = 105, Doing = "Hold", Spottable = true };
                Snapshot s = One(hours, me);
                s.Seats = new List<SeatSight>
                {
                    new SeatSight { Realm = "orcs", Sees = s.WatchedSees, Inspected = s.InspectedByWatched, Hostile = s.HostileToWatched },
                    new SeatSight { Realm = "player_k", Sees = new Dictionary<string, Sighting>(), Inspected = new HashSet<string> { "castle_men", "village_men" }, Hostile = new HashSet<string> { "orcs" } }
                };
                return s;
            }

            private void LieutenantsPapers()
            {
                var s = new Save { Campaign = NewCampaign("lieutenant"), Realms = new[] { "orcs", "player_k" }, H = Came("L2", ("L1", 5000)), At = 5000 };
                foreach (string r in s.Realms) { Put(s.Of(r), LongHistory(20000, 1, r)); _big.Add(s.Of(r)); }
                byte[] file = Take(s.Of("player_k"));
                void Load1() { Chronicle.Aside = true; Brain.Reset(s.Campaign, s.At, WithLieutenant(out _), null, Copy(s.H)); }
                WithLieutenant(out string channel);
                bool Has(string text) => Enumerable.Range(19994, 6).All(i => text.Contains("Lately player_k " + i + ","));
                string Paper() { Files.FlushAll(); return ReadIf(Path.Combine(channel, "report.txt")); }

                // all that is left for one realm at once, at any point, and only for that one
                var odd = new List<string>();
                int beside = 0;
                foreach (int before in new[] { 0, 1, 2, 4 })
                    foreach (bool hour in new[] { false, true })
                    {
                        Load1();
                        if (hour) { Chronicle.Ensure("player_k", "Kingdom of Arnor and Gondor", 5001); Chronicle.Ensure("orcs", Name("orcs"), 5001); }
                        Chronicle.For("player_k").Line(5001, "order", "Told before.");
                        Pieces(before);
                        int alarms = Diag.AlarmCount("history_unreadable");
                        bool other = Chronicle.For("orcs").Open;
                        if (hour && !other) beside++;
                        Chronicle.ReadNow("player_k", "Kingdom of Arnor and Gondor", 5001);
                        Chronicle.For("player_k").Line(5001, "order", "Told after.");
                        Seen now = Look("player_k", 5001);
                        List<Row> want = Want(s, "player_k", file);
                        want.Add(Said(5001, "Told before.", "order"));
                        want.Add(Said(5001, "Told after.", "order"));
                        string wrong = Differs(now, want, 5001);
                        if (wrong == null && Chronicle.For("orcs").Open != other) wrong = "the other realm's history was read too";
                        if (wrong == null && Diag.AlarmCount("history_unreadable") != alarms) wrong = "an alarm";
                        Chronicle.ReadNow("player_k", "Kingdom of Arnor and Gondor", 5001);
                        Chronicle.Ensure("player_k", "Kingdom of Arnor and Gondor", 5002);
                        Pieces();
                        if (wrong == null) wrong = Differs(Look("player_k", 5001), want, 5001);
                        if (wrong != null) odd.Add("after " + before + " pieces, its first hour come: " + hour + ": " + wrong);
                        Put(s.Of("player_k"), file);
                    }
                Check(odd.Count == 0 && beside > 0, "contract Reading: ReadNow does all that is left for one realm at once, whatever was read before, and once, and leaves the other realm's to its pieces (" + beside + " times that one's was under way)" + First(odd));

                // my words before any hour: the report on the spot
                Load1();
                Brain.LieutenantReportNow(Mine(5000.5), "player_k");
                string paper = Paper();
                Check(paper.StartsWith("SITUATION AT " + Text.When(5000.5), StringComparison.Ordinal) && Has(paper), "memory.report-waits: my lieutenant's report on the spot, before any hour, has the whole history of the last two days");
                // my words after the first hour, the histories still unread
                Load1();
                Brain.Decide(Mine(5001));
                bool unread = !Chronicle.For("player_k").Open;
                Brain.LieutenantPapersNow(Agents.Of("player_k"));
                paper = Paper();
                Check(unread && paper.StartsWith("SITUATION AT " + Text.When(5001), StringComparison.Ordinal) && Has(paper) && Chronicle.For("player_k").Open, "memory.report-waits: and so have its papers written for my words while the clock stands");
                // its hourly report waits like the others'
                Load1();
                Brain.Decide(Mine(5002));
                string was = Paper();
                bool early = Brain.NextStep() != null;
                Pieces(1);
                early |= !(Chronicle.For("player_k").Open && Chronicle.For("orcs").Open) && Brain.NextStep() != null;
                bool same = Paper() == was;
                Pieces();
                Report();
                paper = Paper();
                Check(!early && same && paper.StartsWith("SITUATION AT " + Text.When(5002), StringComparison.Ordinal) && Has(paper), "memory.report-waits: my lieutenant's hourly report waits for the histories too, and then has all of it");

                // held by another program: it answers without
                Load1();
                int a0 = Diag.AlarmCount("history_unreadable");
                using (new FileStream(s.Of("player_k"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Brain.Decide(Mine(5003));
                    var clock = Stopwatch.StartNew();
                    Brain.LieutenantPapersNow(Agents.Of("player_k"));
                    paper = Paper();
                    Check(clock.ElapsedMilliseconds < 3500 && paper.StartsWith("SITUATION AT " + Text.When(5003), StringComparison.Ordinal) && !paper.Contains("Lately player_k") && !Chronicle.For("player_k").Open,
                          "memory.history-held: with the history held by another program my lieutenant answers all the same, without it, and doesn't wait (" + clock.ElapsedMilliseconds + " ms)");
                    Check(Diag.AlarmCount("history_unreadable") == a0 + 1, "memory.history-held: and I'm told, once (" + (Diag.AlarmCount("history_unreadable") - a0) + ")");
                }
                Chronicle.ReadNow("player_k", "Kingdom of Arnor and Gondor", 5003);
                Check(Chronicle.For("player_k").Open && Chronicle.For("player_k").Count >= 20000, "contract A history held: free again, ReadNow has it at once, without waiting for the next try (" + Chronicle.For("player_k").Count + " lines)");
            }

            // ---------- memory.history-held ----------

            private void Held()
            {
                var s = new Save { Campaign = NewCampaign("held"), Realms = new[] { "orcs", "dg" }, H = Came("L2", ("L1", 5000)), At = 5000 };
                foreach (string r in s.Realms) Put(s.Of(r), LongHistory(200, 2, r));
                s.Game["dg"] = new List<ChronicleEntry> { Game(1500, "DeclareWar on Lorien.") };
                byte[] file = Take(s.Of("dg"));
                string dir = Folder("dg");
                int a0 = Diag.AlarmCount("history_unreadable");
                int Alarms() => Diag.AlarmCount("history_unreadable") - a0;
                var hold = new FileStream(s.Of("dg"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                try
                {
                    Begin(s);
                    NoPapers(dir);
                    Brain.Decide(Two(5001));
                    Pieces();
                    ChronicleBook dg = Chronicle.For("dg");
                    Check(Chronicle.For("orcs").Open && !dg.Open && dg.Count == 0 && dg.Recent(5001, 48, 25).Count == 0, "memory.history-held: a history held by another program doesn't count as empty: it isn't open, while the other realm's is (" + Chronicle.For("orcs").Open + ", " + dg.Open + ")");
                    Check(Alarms() == 1, "memory.history-held: I'm told once (" + Alarms() + ")");
                    Check(Brain.NextStep() == null, "memory.report-waits: the rivals' reports of an hour wait for the last history: none goes out while one is held, though the other realm's is whole");
                    var moves = new List<int>();
                    Action<int, Move> kept = Runner.MoveSink;
                    Runner.MoveSink = (id, m) => moves.Add(id);
                    Runner.Start(9702, new ToolOrder { Tool = "goto", Lord = "lord_khamul", LordName = "Khamul", Party = "p_khamul", At = "town_dg", Realm = "dg" });
                    Brain.Decide(Two(5002));
                    Runner.MoveSink = kept;
                    Check(moves.Contains(9702), "memory.history-held: the orders go on");
                    Runner.Ended(9702, "test over");

                    // not again and again: 3 s without a try, and by 7 s one, which finds it held still
                    var clock = Stopwatch.StartNew();
                    int soon = 0, later = 0;
                    while (clock.ElapsedMilliseconds < 7000)
                    {
                        int n = Pieces(1);
                        if (clock.ElapsedMilliseconds < 3000) soon += n; else later += n;
                        Thread.Sleep(25);
                    }
                    Check(soon == 0 && later > 0 && later <= 6 && !dg.Open && Alarms() == 1, "memory.try-again: a held history is tried again about every 5 seconds, not all the time, and I'm not told again (" + soon + " tries in the first 3 s, " + later + " by 7 s, " + Alarms() + " alarms)");

                    // the game loaded again, still held: told once more; what comes meanwhile is kept
                    Begin(s);
                    NoPapers(dir);
                    Brain.Decide(Two(5001));
                    Pieces();
                    dg = Chronicle.For("dg");
                    Check(!dg.Open && Alarms() == 2, "contract A history held: one alarm for each load and realm (" + Alarms() + " after two loads)");
                    dg.Line(5001.1, "order", "Held 1.");
                    Chronicle.FromNotice(new Notice { Id = 1, Hours = 5001.2, Kind = "war", Text = "Held 2.", Factions = { "dg", "orcs" } });
                    dg.Line(5001.3, "order", "Held 3.");
                    var now = Stopwatch.StartNew();
                    Chronicle.ReadNow("dg", Name("dg"), 5001);
                    Check(now.ElapsedMilliseconds < 3000 && !dg.Open && dg.Count == 0 && Alarms() == 2, "contract A history held: ReadNow tries once and goes on without it (" + now.ElapsedMilliseconds + " ms, " + Alarms() + " alarms)");
                    Ask("dg", dir, "held");
                    int steps = 0;
                    for (Action a = Writes.Next(); a != null && steps < 5000; a = Writes.Next()) { a(); steps++; }
                    Check(Answers(dir, "held") == "", "memory.report-waits: a book, a page and a briefing of a realm whose history is held wait too (there: " + Answers(dir, "held") + ")");
                    hold.Dispose();
                    dg.Line(5001.3, "order", "Free again, not read yet.");   // it stands behind those that waited, in the file too
                    bool open = Until(() => dg.Open, 8000, () => Pieces());
                    List<Row> want = Want(s, "dg", file);
                    want.Add(Said(5001.1, "Held 1.", "order"));
                    want.Add(Said(5001.2, "Held 2.", "war"));
                    want.Add(Said(5001.3, "Held 3.", "order"));
                    want.Add(Said(5001.3, "Free again, not read yet.", "order"));
                    Seen seen = Look("dg", 5001);
                    string wrong = Differs(seen, want, 5001);
                    Check(open && wrong == null, "memory.history-held: once it is free it is read within the next tries, whole, with what came meanwhile after it in its order" + (wrong == null ? "" : ". " + wrong));
                    List<Row> added = Added(file, Take(s.Of("dg")), out wrong);
                    Check(wrong == null && added.Where(r => r.From != "game").Select(r => r.Text).SequenceEqual(new[] { "Held 1.", "Held 2.", "Held 3.", "Free again, not read yet." }) && added.Count == 5 && added.All(r => r.Load == "L2"),
                          "memory.history-lines: and what came meanwhile is written to its file then, each once (" + (wrong ?? string.Join(" ", added.Select(r => r.Text))) + ")");
                    Check(Alarms() == 2, "memory.history-held: no further alarm (" + Alarms() + ")");
                    Writes.Drain();
                    int told = Report();
                    Writes.Drain();
                    Check(told > 0 && Pokes("dg").Count == 1 && Pokes("orcs").Count == 1 && ReadIf(Path.Combine(dir, "poke.txt")).Contains("Lately dg 199,") && Answers(dir, "held") == "book page briefing",
                          "memory.report-waits: then the reports go out, whole, and the requests are answered (" + Pokes("dg").Count + ", " + Pokes("orcs").Count + "; " + Answers(dir, "held") + ")");
                    Save next = Later(s, 5010, "L3");
                    byte[] after = Take(s.Of("dg"));
                    wrong = Differs(Whole(next, "dg"), Want(next, "dg", after), next.Hour);
                    Check(wrong == null, "memory.history-held: and all of it is there at the next load" + (wrong == null ? "" : ". " + wrong));

                    // both held at one load, one of them the first in line: an alarm for each
                    Save both = Later(next, 5020, "L4");
                    Files.CloseAll();
                    int a1 = Alarms();
                    using (new FileStream(s.Of("orcs"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    using (new FileStream(s.Of("dg"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        Begin(both);
                        Brain.Decide(Two(both.Hour));
                        Pieces();
                        Check(Alarms() == a1 + 2 && !Chronicle.For("orcs").Open && !Chronicle.For("dg").Open, "contract A history held: with two histories held I'm told of each (" + (Alarms() - a1) + " alarms)");
                    }
                    // and with only the first in line held, the other is read all the same
                    using (new FileStream(s.Of("orcs"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        Begin(both);
                        Brain.Decide(Two(both.Hour));
                        Pieces();
                        Check(!Chronicle.For("orcs").Open && Chronicle.For("dg").Open, "memory.no-order-waits: a held history doesn't keep the other realm's from being read (" + Chronicle.For("orcs").Open + ", " + Chronicle.For("dg").Open + ")");
                    }
                }
                finally { hold.Dispose(); }
            }

            private void HeldInTheMiddle()
            {
                Save s = Big("half-held", 40000, 1);
                byte[] file = Take(s.Of());
                Begin(s);
                Pieces(1);
                Chronicle.Ensure("orcs", Name("orcs"), s.Hour);
                Pieces(1);
                bool open = Chronicle.For("orcs").Open;
                FileStream hold = null;
                try { hold = new FileStream(s.Of(), FileMode.Open, FileAccess.ReadWrite, FileShare.None); } catch (IOException) { /* the reading keeps it open itself: nobody can take it */ }
                Pieces();
                bool half = Chronicle.For("orcs").Count != 0 && Chronicle.For("orcs").Count != 40000;
                hold?.Dispose();
                bool whole = Until(() => Chronicle.For("orcs").Open, 8000, () => Pieces());
                string wrong = Differs(Look("orcs", s.Hour), Want(s, "orcs", file), s.Hour);
                Check(!open && !half && whole && wrong == null, "memory.history-held: taken by another program in the middle of its reading, a history is tried again and comes out whole (taken: " + (hold != null) + ")" + (wrong == null ? "" : ". " + wrong));
            }

            /// <summary>The latest text of an alarm, as it goes to the log (kept by Diag; read here past its lock, since nothing else gives it).</summary>
            private static string AlarmText(string code)
            {
                object all = typeof(Diag).GetField("Alarms", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
                return all is System.Collections.IDictionary d && d.Contains(code) ? ((Diag.AlarmState)d[code]).LastText ?? "" : "";
            }

            /// <summary>Lines told while a history is held, and another game loaded before it was free or tried again: they are tried once more then; what can't be written is counted and said.</summary>
            private void HeldUntilAnotherLoad()
            {
                const string lost = "history_lines_lost";
                foreach (bool free in new[] { true, false })
                {
                    var s = new Save { Campaign = NewCampaign("lost"), Realms = new[] { "orcs", "dg" }, H = Came("L2", ("L1", 5000)), At = 5000 };
                    var other = new Save { Campaign = NewCampaign("lost"), Realms = s.Realms, H = Came("O2", ("O1", 1200)), At = 1200 };
                    foreach (string r in s.Realms) { Put(s.Of(r), LongHistory(100, 1, r)); Put(other.Of(r), new Written().Say("O1", 1100, "Of the other campaign.").Bytes); }
                    byte[] file = Take(s.Of("dg"));
                    int before = Diag.AlarmCount(lost);
                    FileStream hold = new FileStream(s.Of("dg"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    string right;
                    try
                    {
                        Begin(s);
                        FirstHours(s);
                        Pieces();
                        for (int i = 1; i <= 7; i++) Chronicle.For("dg").Line(5001 + i * 0.1, "order", "Held " + i + ".");
                        Chronicle.For("orcs").Line(5001, "order", "Not held.");
                        if (free) hold.Dispose();
                        right = LoadedRight(other, "after it");
                    }
                    finally { hold.Dispose(); }
                    List<Row> added = Added(file, Take(s.Of("dg")), out string wrong);
                    int alarms = Diag.AlarmCount(lost) - before;
                    if (right == null && other.Realms.Any(r => Rows(Take(other.Of(r))).Any(x => x.Text.StartsWith("Held") || x.Text == "Not held."))) right = "they are in the new game's file";
                    Check(right == null, "memory.left-reading: another game loaded while lines wait for a held history: none of them gets into it (" + (free ? "free by then" : "held still") + ")" + (right == null ? "" : ". " + right));
                    if (free)
                        Check(wrong == null && added.Select(r => r.Text).SequenceEqual(Enumerable.Range(1, 7).Select(i => "Held " + i + ".")) && added.All(r => r.Load == "L2") && alarms == 0,
                              "contract A history held: another game loaded before the next try: the lines that waited are tried once more, so with the file free they are in it, each once, and nobody is told of a loss (" + (wrong ?? added.Count + " of 7") + ", " + alarms + " alarms)");
                    else
                        Check(alarms == 1 && System.Text.RegularExpressions.Regex.IsMatch(AlarmText(lost), @"(?<!\d)7(?!\d)") && added.Count == 0,
                              "contract A history held: held still at another load: I'm told once that lines are lost, and how many (" + alarms + " alarms: " + Cut(AlarmText(lost)) + ")");
                }
                // nothing told meanwhile: nothing lost
                var quiet = new Save { Campaign = NewCampaign("lost"), H = Came("L2", ("L1", 5000)), At = 5000 };
                Put(quiet.Of(), LongHistory(100, 1, "orcs"));
                int none = Diag.AlarmCount(lost);
                using (new FileStream(quiet.Of(), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Begin(quiet);
                    FirstHours(quiet);
                    Pieces();
                    Whole(new Save { Campaign = NewCampaign("lost"), At = 1000 });
                }
                Check(Diag.AlarmCount(lost) == none, "contract A history held: with nothing told meanwhile nothing is lost, and nobody is told so (" + (Diag.AlarmCount(lost) - none) + ")");
            }

            // ---------- the helper itself ----------

            /// <summary>On the helper's own thread, wired as in the game: an order given right after a load, the hour's reports, and three loads one after the other.</summary>
            private void TheHelper()
            {
                Save s = Big("helper", 90000, 1, "orcs", "dg");
                Chronicle.Aside = true;
                Background.Start();
                bool Helper(Action a) => Background.Ask(() => { a(); return true; }, 60000, out bool ran) && ran;
                var log = new List<string>();
                int OpenNow() => s.Realms.Count(r => Chronicle.For(r).Open);
                void Said1(string what) { int n = OpenNow(); lock (log) log.Add(what + ":" + n); }
                bool Has(string what) { lock (log) return log.Any(l => l.StartsWith(what + ":", StringComparison.Ordinal)); }
                Action<int, Move> kept = Runner.MoveSink;
                Runner.MoveSink = (id, m) => { if (id == 9703 && !Has("move")) Said1("move"); };
                long errors = Background.Failed;
                Func<Action> report = () =>
                {
                    Action a = Brain.NextStep();
                    if (a != null && !Has("report")) Said1("report");
                    return a;
                };
                void Load1(Save x, bool hour)
                {
                    int game = Background.NewGame();
                    var game1 = x.Game.Count == 0 ? null : x.Game.ToDictionary(kv => kv.Key, kv => kv.Value.Select(e => new ChronicleEntry { Hours = e.Hours, Kind = e.Kind, Text = e.Text, From = e.From }).ToList());
                    Background.PostNewGame(game, () => Brain.Reset(x.Campaign, x.At, Configs(x.Realms), game1, Copy(x.H)));
                    if (hour) { Snapshot w = Two(x.Hour); Background.Post("the hour", () => Background.PostHour(x.Hour, () => Brain.Decide(w))); }
                }
                try
                {
                    Helper(() => { });
                    Background.Writer = Writes.Next;
                    Background.Publisher = report;
                    Load1(s, true);
                    // an order as the game's thread hands one over, and three ordinary jobs
                    Background.Post("the order", () => Background.PostFirst("an order", () => Runner.Start(9703, new ToolOrder { Tool = "goto", Lord = "lord_bolg", LordName = "Bolg", Party = "p_bolg", At = "castle_two", Realm = "orcs" })));
                    for (int i = 0; i < 3; i++) Background.Post("ordinary", () => { if (!Has("ordinary")) Said1("ordinary"); });
                    bool done = Until(() => Has("report"), 60000);
                    string all;
                    lock (log) all = string.Join(", ", log);
                    Check(done && (log.Contains("move:0") || log.Contains("move:1")), "memory.no-order-waits: on the helper's own thread an order given right after a load gets its first move while histories are still being read (whole histories at each point: " + all + ")");
                    Check(log.Contains("ordinary:0") || log.Contains("ordinary:1"), "contract Reading: the pieces come between the helper's other jobs, not before them all (" + all + ")");
                    Check(log.Contains("report:2"), "reports.moves-first: the first report step comes when both histories are whole (" + all + ")");
                    Until(() => Background.Queued == 0 && !Background.UrgentBusy, 20000);
                    Helper(() => { });
                    Until(() => { int n = 0; Helper(() => n = Pokes("dg").Count); return n > 0; }, 30000);

                    // three saves, one after the other, as a player in a hurry loads them
                    (Save old, Save branch, Save other) = Left();
                    var odd = new List<string>();
                    foreach (int wait in new[] { 0, 30, 90 })
                    {
                        Load1(old, true);
                        Thread.Sleep(wait);
                        Load1(branch, wait > 0);
                        Thread.Sleep(wait / 2);
                        var files = other.Realms.ToDictionary(r => r, r => Take(other.Of(r)));
                        Load1(other, true);
                        bool up = Until(() => { bool o = false; Helper(() => o = Brain.Dir == Paths.Data(other.Campaign) && other.Realms.All(r => Chronicle.For(r).Open)); return o; }, 60000);
                        string wrong = null;
                        Helper(() =>
                        {
                            foreach (string r in other.Realms)
                            {
                                Seen now = Look(r, other.Hour);
                                List<Row> want = Want(other, r, files[r]);
                                // the first hour may have told a line of its own, after them
                                if (now.Count < want.Count || !now.Text.Contains(string.Concat(want.Select(x => Shown(x) + "\n"))) || now.Text.Contains("Lately") || now.Text.Contains("Another game") || now.Text.Contains("OldRecord")) wrong = r + ": " + now.Count + " lines, " + want.Count + " of its own";
                            }
                        });
                        if (!up || wrong != null) odd.Add(wait + " ms between: " + (wrong ?? "not up"));
                        other.H.Load = "O" + (10 + wait);
                    }
                    Check(odd.Count == 0, "memory.left-reading: on the helper's own thread, three saves loaded one after the other: only the last one's histories are there" + First(odd));
                    Check(Background.Failed == errors, "contract, the helper: none of its jobs failed on the way (" + (Background.Failed - errors) + ")");
                }
                finally
                {
                    Background.Publisher = null;
                    Background.Writer = null;
                    Helper(() => { });
                    Runner.MoveSink = kept;
                    Runner.Ended(9703, "test over");
                }
            }
        }
    }
}
