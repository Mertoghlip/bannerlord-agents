using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Garrisons;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The entry lieutenant.answer-broken (ontology/contracts/broken-answers.md), written from the entry and the contract alone: an answer of my lieutenant's that the game can't read. On the
        /// game's own types, bare, in an application domain of its own, as GarrisonWhoOrdersChecks does.
        /// </summary>
        private static void BrokenLieutenantChecks(string root)
        {
            AppDomain own = AppDomain.CreateDomain("my lieutenant's broken answers", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (BrokenLieutenantBench)own.CreateInstanceAndUnwrap(typeof(BrokenLieutenantBench).Assembly.FullName, typeof(BrokenLieutenantBench).FullName);
                foreach (string line in bench.Run(Path.Combine(root, "broken-lieutenant"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>My lieutenant's broken answers, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class BrokenLieutenantBench : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();

        public string[] Run(string dir)
        {
            InstalledGame.Find();
            return Checks(dir);
        }

        private string[] Checks(string dir)
        {
            try { new Walk(dir, Check).Run(); }
            catch (Exception e) { Check(false, "contract: my lieutenant's broken answers could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);

        private sealed class Walk : LieutenantWorld
        {
            private const string Rule = "lieutenant.answer-broken: ";
            private int _size = 300, _named;

            public Walk(string dir, Action<bool, string> check) : base(dir, check) { }

            public void Run()
            {
                World();
                Part(Sound);
                Part(NoAnswer);
                _check(Answering != null, "contract: AgentChannel.Answering is there for the tests of my lieutenant's answers too");
                if (Answering != null)
                {
                    Part(BreaksOff);
                    Part(BesideTheOthers);
                }
                Part(HeldFast);
                Part(ShutFast);
                Part(HeldIsCounted);
                Hook(null);
                Part(ToTheEnd);
            }

            // ---------- the stage ----------

            private static readonly MemberInfo Answering = (MemberInfo)typeof(AgentChannel).GetField("Answering", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                                                           ?? typeof(AgentChannel).GetProperty("Answering", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            private static void Hook(Action<string> a) { if (Answering is FieldInfo f) f.SetValue(null, a); else if (Answering is PropertyInfo p) p.SetValue(null, a); }

            private string Folder => Path.Combine(_agent.Config.ChannelDir, "orders");
            private bool Lies(int n) => File.Exists(Path.Combine(Folder, "chat-" + n + ".json"));
            private bool Aside(int n) => !Lies(n) && File.Exists(Path.Combine(Folder, "done", "chat-" + n + ".json"));

            /// <summary>Everything an answer of its can change here: purses, the garrison book, the building queue, and what waits for my yes.</summary>
            private string Stands => string.Join(", ", _lords.Select(h => h.StringId + " " + h.Gold)) + "; " + GarrisonKeeper.Book.ToJson().ToString(Formatting.None) + "; " + _mine.BuildingsInProgress.Count + " queued; proposals: " + Lieutenant.ProposalWords();
            private static double? Front => GarrisonKeeper.Book.Templates.TryGetValue("front", out GarrisonPlan p) ? p.Number("max_size") : null;

            private static int Alarms => Diag.AlarmCount("lieutenant_unreadable");
            private static int Others => Diag.AlarmCount("agent_answer_broke_off");
            private static string AlarmText()
            {
                object all = Field(typeof(Diag), "Alarms").GetValue(null);
                var of = new object[] { "lieutenant_unreadable", null };
                return (bool)all.GetType().GetMethod("TryGetValue").Invoke(all, of) ? (string)Field(of[1].GetType(), "LastText").GetValue(of[1]) ?? "" : "";
            }

            /// <summary>A whole answer: an order on my garrisons that shows, a tool and a watch.</summary>
            private string All(int n, int size) => "{\"chat\": " + n + ", \"pending_chat\": -1, \"say\": \"As you say.\", \"carry_out\": true, \"orders\": [{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": " + size + "}}], "
                + "\"tools\": [{\"name\": \"sweep_" + ++_named + "\", \"keep\": true, \"definition\": {\"about\": \"patrols around its holding\", \"takes\": {\"at\": \"own_fort: the holding\"}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"patrol at\"}}}}], "
                + "\"watch\": [{\"name\": \"broken_watch\", \"check_every\": 12}]}";

            private string Drop(string folder, string file, string text, double secondsOld = 0.8)
            {
                string f = Path.Combine(folder, file);
                Directory.CreateDirectory(folder);
                File.WriteAllText(f, text);
                File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(-secondsOld));
                return f;
            }

            private string Threw;
            /// <summary>Looks into every agent's folder, then what came of it runs its course and the clock with it.</summary>
            private void Look(int looks = 1)
            {
                Threw = null;
                Background.Ask(() => { for (int k = 0; k < looks; k++) try { AgentChannel.Scan(); } catch (Exception e) { Threw = e.GetType().Name; } return true; }, 20000, out bool _);
                Clock();
            }

            /// <summary>The first look sets aside what is older than the session; then the session is old enough for files a second old.</summary>
            private void Begin() { Look(); Thread.Sleep(1500); NewLines("lieutenant"); NewLines("mordor"); }

            private static string Told(IEnumerable<string> lines) => lines.Any() ? string.Join(" | ", lines) : "nothing";
            /// <summary>Lines that say something of this answer was carried out.</summary>
            private static List<string> Taken(IEnumerable<string> lines, int n) => lines.Where(l => l.Contains("chat-" + n + ".json") && Regex.IsMatch(l, @"\): (APPLIED|KEPT|CHANGED|UNCHANGED|ONE-OFF|SENT|RECEIVED|CHECKED)|: RECEIVED")).ToList();

            /// <summary>I say the words again, and the sound answer to them is carried out.</summary>
            private void SaidAgain(string what)
            {
                int n = Say("Again, then."), size = ++_size;
                Drop(Folder, "chat-" + n + ".json", All(n, size));
                Look();
                _check(n > 0 && Front == size && Aside(n), Rule + "I can say those words again, and the answer to them is carried out " + what + ": front " + Front + " for " + size + (Threw == null ? "" : "; the look ended with " + Threw));
                Heard();
            }

            // ---------- the cases ----------

            // a sound one, as before: this is what must not happen with a broken one
            private void Sound()
            {
                Begin();
                int alarms = Alarms, size = ++_size, n = Say("Three hundred men for the front.");
                Drop(Folder, "chat-" + n + ".json", All(n, size));
                Look(3);
                List<string> lines = NewLines("lieutenant");
                _check(Front == size && Aside(n) && Alarms == alarms && Taken(lines, n).Any(l => l.Contains(" order 1 (")) && Taken(lines, n).Any(l => l.Contains(" tool 1 (")), Rule + "a sound answer is carried out, its order and its tool, and lies in done: front " + Front + "; " + Told(lines));
            }

            // the game can't read it
            private void NoAnswer()
            {
                Begin();
                foreach (string text in new[] { "", "no answer", "{\"chat\": #N, \"carry_out\": true, \"orders\": [", "\"hold\"", "7", "null", "[1]", "{\"chat\": {\"n\": #N}, \"carry_out\": true, \"orders\": [{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 999}}]}",
                                                "{\"chat\": #N, \"carry_out\": true, \"orders\": [{\"do\": \"garrison_template\", \"name\": \"front\", \"set\": {\"max_size\": 999}}]} and more" })
                {
                    string what = "[" + text + "]", before = Stands;
                    int alarms = Alarms, others = Others, n = Say("Three hundred men for the front.");
                    Drop(Folder, "chat-" + n + ".json", text.Replace("#N", n.ToString()));
                    // it may be half written, so it can be looked at some more times
                    int looks = 0;
                    while (Lies(n) && looks < 12) { Look(); looks++; if (looks > 8) Thread.Sleep(700); }
                    List<string> lines = NewLines("lieutenant");
                    _check(Aside(n) && Threw == null, Rule + "an answer that can't be read is set aside " + what + ": after " + looks + " looks " + (Lies(n) ? "it still lies there" : "it is gone") + (Threw == null ? "" : "; the look ended with " + Threw));
                    _check(Stands == before && Taken(lines, n).Count == 0, Rule + "nothing of it is carried out " + what + ": " + Told(lines));
                    _check(Alarms == alarms + 1 && Others == others && Regex.IsMatch(AlarmText(), "chat-" + n + @"\b"), Rule + "I am told, once, and of which message " + what + ": " + (Alarms - alarms) + " times, \"" + AlarmText() + "\"");
                    alarms = Alarms;
                    Look(4);
                    _check(Alarms == alarms && Stands == before, Rule + "it is not read again " + what);
                    Heard();
                    SaidAgain(what);
                }
            }

            // reading it breaks off for any other reason: set aside at once
            private void BreaksOff()
            {
                Begin();
                foreach (Exception reason in new Exception[] { new InvalidOperationException("Broken on purpose."), new NullReferenceException(), new IOException("The disk is away."), new UnauthorizedAccessException(), new JsonReaderException("Odd."), new InvalidCastException(), new FormatException() })
                {
                    string what = "[" + reason.GetType().Name + "]", before = Stands;
                    int alarms = Alarms, others = Others, n = Say("Three hundred men for the front."), tried = 0;
                    Drop(Folder, "chat-" + n + ".json", All(n, 999));
                    Hook(path => { if (Path.GetFileName(path) == "chat-" + n + ".json") { tried++; throw reason; } });
                    Look();
                    List<string> lines = NewLines("lieutenant");
                    _check(Aside(n) && Threw == null && tried == 1, Rule + "it is set aside at the first look " + what + ": tried " + tried + " times, " + (Lies(n) ? "it still lies there" : "it is gone") + (Threw == null ? "" : "; the look ended with " + Threw));
                    _check(Stands == before && Taken(lines, n).Count == 0, Rule + "nothing of it is carried out " + what + ": " + Told(lines));
                    _check(Alarms == alarms + 1 && Others == others && Regex.IsMatch(AlarmText(), "chat-" + n + @"\b"), Rule + "I am told, once, and of which message " + what + ": " + (Alarms - alarms) + " times, \"" + AlarmText() + "\"");
                    Look(4);
                    _check(tried == 1 && Alarms == alarms + 1 && Stands == before, Rule + "it is never read again " + what + ": tried " + tried + " times, " + (Alarms - alarms) + " alarms");
                    Hook(null);
                    Heard();
                    SaidAgain(what);
                }
            }

            // at the very look that breaks off, the other agents' answers are read, and mine when one of theirs breaks off
            private void BesideTheOthers()
            {
                Begin();
                string Theirs(int poke) => "{\"poke\": " + poke + ", \"orders\": [{\"lord\": \"" + _lords.Last().StringId + "\", \"do\": \"hold\"}]}";
                string mordor = Path.Combine(_enemys.Config.ChannelDir, "orders");
                foreach (bool mineFirst in new[] { true, false })
                {
                    string what = mineFirst ? "[mine is the older file]" : "[theirs is the older file]";
                    int n = Say("Three hundred men for the front."), poke = mineFirst ? 7 : 8;
                    string before = Stands;
                    Drop(Folder, "chat-" + n + ".json", All(n, 999), mineFirst ? 1.1 : 0.5);
                    Drop(mordor, "poke-" + poke + ".json", Theirs(poke), mineFirst ? 0.5 : 1.1);
                    Hook(path => { if (Path.GetFileName(path).StartsWith("chat-", StringComparison.Ordinal)) throw new InvalidOperationException("Broken on purpose."); });
                    Look();
                    Hook(null);
                    List<string> theirs = NewLines("mordor");
                    _check(!File.Exists(Path.Combine(mordor, "poke-" + poke + ".json")) && theirs.Any(l => l.Contains("poke-" + poke + ".json")) && !theirs.Any(l => l.Contains("chat-")) && Stands == before, "orders.broken-answer: with my lieutenant's answer broken off, Mordor's is read at the same look and hears nothing of mine " + what + ": " + Told(theirs));
                    Heard();

                    int alarms = Alarms, others = Others, size = ++_size;
                    n = Say("And now?");
                    Drop(Folder, "chat-" + n + ".json", All(n, size), mineFirst ? 1.1 : 0.5);
                    Drop(mordor, "poke-" + (poke + 10) + ".json", Theirs(poke + 10), mineFirst ? 0.5 : 1.1);
                    Hook(path => { if (Path.GetFileName(path).StartsWith("poke-", StringComparison.Ordinal)) throw new InvalidOperationException("Broken on purpose."); });
                    Look();
                    Hook(null);
                    _check(Front == size && Aside(n) && Alarms == alarms && Others == others + 1, "orders.broken-answer: with Mordor's answer broken off, my lieutenant's is carried out at the same look " + what + ": front " + Front + " for " + size + "; alarms " + (Alarms - alarms) + " and " + (Others - others));
                    NewLines("mordor");
                    Heard();
                }
            }

            // its file can be read but not moved away
            private void HeldFast()
            {
                Begin();
                if (Answering != null)
                {
                    string before = Stands;
                    int alarms = Alarms, n = Say("Three hundred men for the front."), tried = 0;
                    string f = Drop(Folder, "chat-" + n + ".json", All(n, 999));
                    Hook(path => { if (Path.GetFileName(path) == "chat-" + n + ".json") { tried++; throw new InvalidOperationException("Broken on purpose."); } });
                    int notMoved = Diag.AlarmCount("answer_not_moved");
                    using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read)) Look(4);
                    _check(Diag.AlarmCount("answer_not_moved") > notMoved, "contract: that the file of my lieutenant's answer couldn't be moved is counted: " + (Diag.AlarmCount("answer_not_moved") - notMoved));
                    Hook(null);
                    Look(3);
                    _check(Aside(n), "orders.answer-once: once it is let go a later look moves it");
                    _check(tried == 1 && Alarms == alarms + 1 && Stands == before, Rule + "one that broke off and whose file can't be moved away is tried once and told of once, and isn't carried out later either: tried " + tried + " times, " + (Alarms - alarms) + " alarms" + (Stands == before ? "" : ", now " + Stands));
                    Heard();
                }
                int size = ++_size, m = Say("Once more.");
                string g = Drop(Folder, "chat-" + m + ".json", All(m, size));
                NewLines("lieutenant");
                using (new FileStream(g, FileMode.Open, FileAccess.Read, FileShare.Read)) Look(4);
                Look(2);
                List<string> lines = NewLines("lieutenant");
                _check(Front == size && Taken(lines, m).Count(l => l.Contains(" order 1 (")) == 1 && Taken(lines, m).Count(l => l.Contains(" tool 1 (")) == 1, "orders.answer-once: my lieutenant's sound answer whose file can't be moved away is carried out once: " + Told(lines));
            }

            // a file that nobody can open is read once it is let go, however many looks later
            private void ShutFast()
            {
                Begin();
                int size = ++_size, alarms = Alarms, n = Say("Three hundred men for the front.");
                string f = Drop(Folder, "chat-" + n + ".json", All(n, size)), before = Stands;
                bool still;
                using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None)) { Look(14); Thread.Sleep(2500); Look(7); }
                using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Delete)) { Look(7); still = Stands == before && Lies(n); }   // this one could be moved, but not read
                Look(3);
                List<string> lines = NewLines("lieutenant");
                _check(still && Front == size && Aside(n) && Alarms == alarms && Taken(lines, n).Any(l => l.Contains(" tool 1 (")), "orders.answer-once: my lieutenant's answer that could neither be read nor moved for 28 looks is carried out once it is let go, and I am not told that it can't be read: front " + Front + " for " + size + ", " + (Alarms - alarms) + " alarms; " + Told(lines));
            }

            // a file nobody can open for five looks is counted, once for each answer, and not as one that can't be read
            private void HeldIsCounted()
            {
                Begin();
                int Held() => Diag.AlarmCount("lieutenant_held");
                foreach (string what in new[] { "a first answer", "a second one" })
                {
                    int held = Held(), unreadable = Alarms, size = ++_size, n = Say("Three hundred men for the front."), four, five, later;
                    string f = Drop(Folder, "chat-" + n + ".json", All(n, size));
                    using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None)) { Look(4); four = Held() - held; Look(2); five = Held() - held; Look(20); later = Held() - held; }
                    _check(four == 0 && five == 1 && later == 1, "contract, handled once: " + what + " whose file nobody can open: not counted after four looks, counted after five, and once however long it lasts (" + four + ", " + five + ", " + later + ")");
                    Look(3);
                    _check(Alarms == unreadable && Held() - held == 1 && Front == size && Aside(n), "contract, handled once: " + what + ": it isn't counted as unreadable, and is carried out once the file is let go (" + (Alarms - unreadable) + " as unreadable; front " + Front + " for " + size + ")");
                    NewLines("lieutenant");
                }
                int before = Held(), m = Say("Once more.");
                string g = Drop(Folder, "chat-" + m + ".json", All(m, ++_size));
                using (new FileStream(g, FileMode.Open, FileAccess.Read, FileShare.None)) Look(3);
                Look(8);
                _check(Held() == before && Aside(m), "contract, handled once: held for three looks only, as while it is being written: nothing is counted (" + (Held() - before) + ")");
            }

            /// <summary>
            /// Another realm's answers to their end: gifts between two of Mordor's lords, which are done at once, so that the next order starts right then. Read out of the folder, taken by the
            /// game's clock, and the purses show what came of it: a next order written another way is carried out, a broken one costs the lord's own order nothing.
            /// </summary>
            private void ToTheEnd()
            {
                Begin();
                string folder = Path.Combine(_enemys.Config.ChannelDir, "orders");
                Hero from = Of("lord_gothmog"), to = Of("lord_shagrat");
                string first = Gift("lord_gothmog", "lord_shagrat", 1000);
                string Next(string what) => Then(first, what);
                var cases = new (string what, string order, int gold, bool told)[]
                {
                    ("a plain next order", Next("{\"do\": \"gift\", \"target\": \"lord_shagrat\", \"amount\": 500}"), 1500, false),
                    ("its name under order", Next("{\"order\": \"gift\", \"target\": \"lord_shagrat\", \"amount\": 500}"), 1500, false),
                    ("its name under verb", Next("{\"verb\": \"gift\", \"target\": \"lord_shagrat\", \"amount\": 500}"), 1500, false),
                    ("a list in target", Next("{\"do\": \"gift\", \"target\": [\"lord_shagrat\", \"lord_gothmog\"], \"amount\": 500}"), 1500, false),
                    ("the amount in quotes", Next("{\"do\": \"gift\", \"target\": \"lord_shagrat\", \"amount\": \"500\"}"), 1500, false),
                    ("all of it, two links deep", Next("{\"order\": \"gift\", \"target\": [\"lord_shagrat\"], \"amount\": \"500\", \"then\": {\"verb\": \"gift\", \"target\": [\"lord_shagrat\"], \"settings\": {}, \"amount\": \"250\"}}"), 1750, false),
                    ("the first order written so", "{\"lord\": \"lord_gothmog\", \"order\": \"gift\", \"target\": [\"lord_shagrat\"], \"amount\": \"1000\"}", 1000, false),
                    ("a word", Next("\"gift\""), 1000, true),
                    ("a list of orders", Next("[{\"do\": \"gift\", \"target\": \"lord_shagrat\", \"amount\": 500}]"), 1000, true),
                    ("a list as its name", Next("{\"do\": [\"gift\"], \"target\": \"lord_shagrat\", \"amount\": 500}"), 1000, true),
                    ("an object as its name under order", Next("{\"order\": {\"name\": \"gift\"}, \"target\": \"lord_shagrat\", \"amount\": 500}"), 1000, true),
                    ("an object in target", Next("{\"do\": \"gift\", \"target\": {\"id\": \"lord_shagrat\"}, \"amount\": 500}"), 1000, true),
                    ("a reason as a list", Next("{\"do\": \"gift\", \"target\": \"lord_shagrat\", \"amount\": 500, \"why\": [\"a\"]}"), 1000, true),
                    ("no name", Next("{\"target\": \"lord_shagrat\", \"amount\": 500}"), 1000, true),
                    ("a broken second link", Next("{\"do\": \"gift\", \"target\": \"lord_shagrat\", \"amount\": 500, \"then\": {\"do\": [\"gift\"], \"target\": \"lord_shagrat\", \"amount\": 250}}"), 1500, true)
                };
                NewLines("mordor");
                foreach (string kind in new[] { "", "-council-120000", "-lords-120000" })
                    foreach (var c in cases)
                    {
                        Fresh();
                        int had = to.Gold, gave = from.Gold;
                        int n = 100 + ++_named;
                        string file = "poke-" + n + kind + ".json";
                        Drop(folder, file, "{\"poke\": " + n + (kind.StartsWith("-council", StringComparison.Ordinal) ? ", \"kind\": \"council\"" : "") + ", \"orders\": [" + c.order + "]}");
                        Look();
                        List<string> lines = NewLines("mordor");
                        string left = Path.Combine(folder, file);
                        if (File.Exists(left)) File.Move(left, Path.Combine(_dir, "left-" + ++_named + "-" + file));   // out of the way of the next case
                        bool told = lines.Any(l => l.Contains("then order 1 (") && l.Contains("REFUSED"));
                        _check(to.Gold - had == c.gold && gave - from.Gold == c.gold && told == c.told && Threw == null, (c.told ? "orders.next-unreadable: a broken next order costs the lord's own order nothing, to the end" : "contract: an order written another way is carried out, to the end")
                               + " [" + c.what + ", " + (kind.Length == 0 ? "an answer" : kind.StartsWith("-council", StringComparison.Ordinal) ? "a review's answer" : "the lords question's answer") + "]: " + (to.Gold - had) + " gold came over, for " + c.gold + "; " + Told(lines));
                    }
            }
        }
    }
}
