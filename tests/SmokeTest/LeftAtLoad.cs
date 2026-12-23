using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// A save loaded while work of the game before it still waits for the game's clock (Dec 23, GameQueue): the agents' orders and diplomatic acts, the runs' moves and ends,
        /// an answer still being written, one read before the helper has come to the loaded game. None of it lands there and the agent is told; a save alone changes nothing of
        /// what waits; an order carried on from the save, under the number it had, gets its moves. The helper's part runs on the helper's own thread, as in the game.
        /// </summary>
        private static void LeftAtLoadTests(string root)
        {
            string dir = Path.Combine(root, "left_orcs");
            var cfg = new List<AgentConfig> { AgentConfig.FromSettings("orcs", dir, "live", "all") };
            var bolg = new PartyRow { Id = "p_bolg", Leader = "lord_bolg", Name = "Bolg", Faction = "orcs", Kind = "lord", Men = 300, SizeLimit = 400, Strength = 500, Speed = 4.5f, FoodDays = 20, X = 104, Y = 100, Doing = "Hold", Spottable = true, Gold = 5000 };
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            var landed = new List<string>();
            Runner.MoveSink = (id, m) => Background.ToMain.Enqueue(() => landed.Add("move " + id));
            Runner.ReleaseSink = (id, why) => Background.ToMain.Enqueue(() => landed.Add("end " + id));
            void Helper(Action a) { if (!Background.Ask(() => { a(); return true; }, 20000, out bool ran) || !ran) Check(false, "left at load: the helper did its part"); }
            Snapshot World(double h) { Snapshot s = ToolWorld(h, bolg); s.Diplomacy["orcs"] = OrcDiplomacy(); return s; }
            void Hour(double h) => Helper(() => Brain.OnHour(World(h)));
            // the game's thread takes what waits, as at a tick of the clock: how many pieces there were (an agent's own orders and acts need the game, so they are only counted)
            int Take() { List<object> theirs = Background.ToMain.OfAgents(); int n = 0; while (Background.ToMain.TryDequeue(out Action a)) { n++; if (theirs.Count == 0) try { a(); } catch (IOException) { /* an order of a game before, which only the game can carry out: counted */ } } return n; }
            void Write(string file, int poke, string more)
            {
                string f = Path.Combine(dir, "orders", file);
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, "{\"poke\": " + poke + ", " + more + "}");
                File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(-2));   // not "still being written"
            }
            Channel Now() { Channel c = null; Helper(() => { c = AgentChannel.For("orcs"); c.CheckLeftovers(); }); return c; }
            string Receipts() { Helper(Files.FlushAll); return ReadIf(Path.Combine(dir, "receipts.log")); }
            // a load as Bridge.Start makes it: the game's side at once, the helper's in its turn; meanwhile: what happens between the two
            void Load(double at, JObject mark, Action meanwhile = null)
            {
                int game = Background.NewGame();
                meanwhile?.Invoke();
                Background.PostNewGame(game, () => Brain.Reset("smoketest-left", at, cfg, null));
                CarryOn.SetSaveMark(mark);
                Helper(() => { });
            }
            const string two = "\"orders\": [{\"lord\": \"lord_bolg\", \"do\": \"hold\"}, {\"lord\": \"lord_azog\", \"do\": \"hold\"}], \"diplomacy\": [{\"act\": \"hire_mercenary\", \"clan\": \"clan_hill\"}]";
            try
            {
                Take();
                Load(double.NaN, null);
                Hour(150000);
                Channel ch = Now();
                int poke = ch.LastPoke;

                // ---------- the clock stands still: an answer's two orders and its act wait, and a run's end and a move beside them; then another save is loaded ----------
                Write("poke-" + poke + ".json", poke, two);
                Helper(() => { ch.Scan(); Runner.ReleaseSink(907, "its time was over"); Runner.MoveSink(907, default(Move)); });
                int before = Background.ToMain.Count;
                Load(149000, null);
                Check(before == 5 && Take() == 0 && landed.Count == 0, "left at load: two orders, an act, a run's end and its move waited for the clock (" + before + "); none is there in the loaded game");
                string receipts = Receipts();
                Check(receipts.Contains("poke #" + poke + ", poke-" + poke + ".json order 1 (lord_bolg hold): REFUSED. it answers poke #" + poke + ", from before the game was loaded again, and was still waiting for the game's clock")
                      && receipts.Contains("order 2 (lord_azog hold): REFUSED. it answers") && receipts.Contains("diplomacy 1 (") && receipts.Split('\n').Count(l => l.Contains("REFUSED. it answers poke #" + poke)) == 3
                      && !receipts.Contains("Carried out"), "left at load: each order and act is answered as not carried out in receipts.log: " + receipts.Split('\n').LastOrDefault(l => l.Contains("REFUSED")));
                Hour(149000);
                string first = ReadIf(Path.Combine(dir, "poke.txt"));
                string told = "Of your answer to #" + poke + ", 2 orders and 1 diplomatic act were still waiting for the game's clock when the game was loaded, so they are not in force in this game. Give again any that still stands.";
                Check(first.Contains(told), "left at load: the agent's first look at the loaded game tells it: " + (first.Contains("Of your answer") ? first.Substring(first.IndexOf("Of your answer", StringComparison.Ordinal), 120) : first.Substring(0, Math.Min(200, first.Length))));

                // two saves loaded one after the other, before the agent has looked: told once, at its first look
                ch = Now();
                poke = ch.LastPoke;
                Write("poke-" + poke + ".json", poke, two);
                Helper(ch.Scan);
                Load(149000, null);
                Load(148500, null);
                Hour(148500);
                first = ReadIf(Path.Combine(dir, "poke.txt"));
                bool kept = first.Contains("Of your answer to #" + poke + ", 2 orders and 1 diplomatic act were still waiting");
                Load(149000, null);
                Hour(149000);
                first = ReadIf(Path.Combine(dir, "poke.txt"));
                Check(kept && first.Contains("First look since the campaign was loaded") && !first.Contains("Of your answer to #" + poke), "left at load: with a second save loaded before the agent's first look it is still told, and once (" + kept + ")");

                // the lieutenant's orders and acts answer no poke: named by its answer's file
                Background.ToMain.Enqueue(() => landed.Add("order"), new AgentChannel.AgentOrder { Realm = "orcs", File = "chat-12.json", Index = 1, Lord = "lord_bolg", Do = "hold", Received = DateTime.Now });
                Background.ToMain.Enqueue(() => landed.Add("act"), new DiploAct { Realm = "orcs", File = "chat-12.json", Index = 1, Act = "hire_mercenary", Clan = "clan_hill" });
                Load(149000, null);
                string[] his = Receipts().Split('\n').Where(l => l.Contains("chat-12.json")).Select(l => l.Trim()).ToArray();
                Check(his.Length == 2 && his[0].EndsWith("  chat-12.json order 1 (lord_bolg hold): REFUSED. it is of chat-12.json, from before the game was loaded again, and was still waiting for the game's clock then, so it was not carried out.")
                      && his[1].Contains("  chat-12.json diplomacy 1 (") && his[1].Contains("REFUSED. it is of chat-12.json, from before") && !his.Any(l => l.Contains("#-1")) && Take() == 0,
                      "left at load: work that answers no poke is named by its answer's file: " + string.Join(" | ", his));
                Hour(149000);

                // ---------- an answer still being written at the load ----------
                ch = Now();
                poke = ch.LastPoke;
                Load(149000, null);
                Channel loaded = Now();
                Write("poke-" + poke + ".json", poke, two + ", \"tools\": [{\"name\": \"left_tool\", \"retire\": true}], \"watch\": [{\"name\": \"left_watch\", \"me\": \"lord_bolg\", \"check_in\": 10}]");
                Helper(loaded.Scan);
                receipts = Receipts();
                Check(Take() == 0 && loaded.OrdersReceived == 2 && loaded.Refused == 2 && !receipts.Contains("left_watch") && !receipts.Contains("left_tool"),
                      "left at load: an answer written after the load to a wake of the game before gives no order, act, tool or watch there");

                // ---------- between the load and the helper's coming to it: an answer in the folder, a run's end, an hour of the loaded game ----------
                Hour(149001);
                ch = Now();
                poke = ch.LastPoke;
                bool read = false;
                double newest = 0;
                Load(148000, null, () =>
                {
                    Write("poke-" + poke + ".json", poke, two);
                    Helper(() =>
                    {
                        ch.Scan();
                        read = !File.Exists(Path.Combine(dir, "orders", "poke-" + poke + ".json"));
                        Runner.ReleaseSink(907, "its time was over");
                        // an answer the helper was in the middle of when the load came
                        Background.ToMain.Enqueue(() => landed.Add("order"), new AgentChannel.AgentOrder { Realm = "orcs", Poke = poke, File = "poke-" + poke + ".json", Index = 9, Lord = "lord_bolg", Do = "hold", Received = DateTime.Now.AddMinutes(-3) });
                        Brain.Decide(World(148000));
                        newest = Brain.Latest?.Hours ?? 0;
                    });
                });
                int there = Take();
                receipts = Receipts();
                Check(!read && there == 0 && landed.Count == 0, "left at load: before the helper has come to the loaded game it reads no answer for it, and what a run of the game before still sends does not land (" + there + ")");
                Check(receipts.Contains("order 9 (lord_bolg hold): REFUSED. it answers poke #" + poke + ",") && !receipts.Contains("Carried out"),
                      "left at load: an order the helper was just handing over at the load is answered too, and one that had waited three minutes is not said to be carried out");
                Helper(Files.FlushAll);
                string books = string.Join("\n", new[] { dir, Brain.Dir }.SelectMany(d => Directory.GetFiles(d, "chronicle*", SearchOption.AllDirectories)).Select(ReadIf));
                Check(books.Length > 0 && !books.Contains("from before the game was loaded again"), "left at load: the realm's chronicle, which is this game's, says nothing of them");
                Check(newest == 149001, "left at load: an hour of the loaded game is not decided with the agents and runs of the game before (newest " + newest + ")");
                Channel after = Now();
                Helper(after.Scan);
                Check(Take() == 0 && Directory.GetFiles(Path.Combine(dir, "orders"), "*.json").Length == 0, "left at load: that answer is then set aside or refused by the loaded game's own channel");
                // a look at the folder the closed channel had still queued
                Write("poke-" + poke + ".json", poke, two);
                Helper(ch.Scan);
                Check(Take() == 0 && File.Exists(Path.Combine(dir, "orders", "poke-" + poke + ".json")), "left at load: a channel that was closed reads no more answers");
                File.Delete(Path.Combine(dir, "orders", "poke-" + poke + ".json"));

                // ---------- a save (or autosave) while orders wait: they stay, and the save's file says so ----------
                Hour(150100);
                ch = Now();
                poke = ch.LastPoke;
                Write("poke-" + poke + ".json", poke, two);
                Helper(ch.Scan);
                JObject waiting = CarryOn.WaitingNow();
                string file = Path.Combine(root, "left_save.json");
                Helper(() => { CarryOn.Write(file, "left save", 150100, "load", new List<JObject>(), new List<JObject>(), 0, 0, waiting); Files.FlushAll(); });
                JObject saved = JObject.Parse(File.ReadAllText(file));
                Check(Background.ToMain.Count == 3 && (int?)saved["waiting"]?["orcs"]?[0]?["poke"] == poke && (int?)saved["waiting"]["orcs"][0]["orders"] == 2 && (int?)saved["waiting"]["orcs"][0]["acts"] == 1,
                      "left at load: a save leaves what waits in its place, and its file says what it does not hold: " + saved["waiting"]?.ToString(Newtonsoft.Json.Formatting.None));
                // the same save loaded at once, still paused: in the save's file and in the queue both, told once
                Load(150100, saved);
                Hour(150100);
                first = ReadIf(Path.Combine(dir, "poke.txt"));
                Check(Take() == 0 && first.Contains("2 orders and 1 diplomatic act were still waiting for the game's clock when the game was saved, so they are not in force in this game.")
                      && !first.Contains("when the game was loaded, so") && !first.Contains("had reached the game"), "left at load: loaded again, that save's first look says once what it does not hold, and no more that the answer had reached the game");
                // carried out in the game that was left, after the save: still not in the save; and a game started anew says it from the file alone
                Load(150100, saved);
                Helper(() => first = AgentChannel.For("orcs").LoadAnswerNote());
                Check(first.Contains("Of your answer to #" + poke + ", 2 orders and 1 diplomatic act were still waiting for the game's clock when the game was saved"), "left at load: with nothing in the queue the save's file alone tells it");
                Load(150100, null);
                Helper(() => first = AgentChannel.For("orcs").LoadAnswerNote());
                Check(first == "", "left at load: a save that had nothing waiting says nothing of it: '" + first + "'");
                Helper(() => CarryOn.Write(file, "left save", 150100, "load", new List<JObject>(), new List<JObject>()));
                Helper(Files.FlushAll);
                Check(JObject.Parse(File.ReadAllText(file))["waiting"] == null, "left at load: nor does its file");

                // ---------- an order carried on from the save under the number it had: the old game's end of it does not come through, its own moves do ----------
                Hour(150101);
                Helper(() => Runner.Start(9907, new ToolOrder { Tool = "defend", Lord = "lord_bolg", LordName = "Bolg", Party = "p_bolg", At = "castle_orc", Realm = "orcs" }));
                Hour(150102);
                JObject run = null;
                Helper(() => run = Runner.Export(9907));
                Take();
                landed.Clear();
                Helper(() => Runner.ReleaseSink(9907, "its lord was captured, after the save"));
                string why = "not tried";
                Load(150102, null);
                Helper(() => why = Runner.Resume(JObject.Parse(run.ToString()), null));
                Take();
                Check(run != null && why == null && landed.Count > 0 && landed.All(x => x == "move 9907"), "left at load: an order carried on from the save gets its move, and not the end it came to in the game that was left (" + why + "; " + string.Join(", ", landed) + ")");
                landed.Clear();
                Helper(() => Runner.ReleaseSink(9907, "its time was over"));
                Take();
                Check(landed.SequenceEqual(new[] { "end 9907" }), "left at load: its end in the loaded game does come through");
                Helper(() => Runner.Ended(9907, "test over"));

                // ---------- the helper's turn: a save made before it has come to the loaded game is written after its reset, and the reset is never dropped ----------
                var order = new List<string>();
                void Said(string s) { lock (order) order.Add(s); }
                using (var gate = new ManualResetEventSlim(false))
                {
                    Background.Post("test: busy at a load", () => gate.Wait(20000));
                    int game = Background.NewGame();
                    Background.PostNewGame(game, () => { Said("reset"); Brain.Reset("smoketest-left", 150102, cfg, null); });
                    CarryOn.PostSaveWrite("test: a save's file", () => Said("save"));
                    bool pending = CarryOn.SaveWritesPending;
                    gate.Set();
                    Helper(() => { });
                    Check(pending && order.SequenceEqual(new[] { "reset", "save" }) && !CarryOn.SaveWritesPending, "left at load: a save made at once after the load is written once the helper has come to it: " + string.Join(", ", order));
                }
                order.Clear();
                using (var gate = new ManualResetEventSlim(false))
                {
                    Background.Post("test: busy", () => gate.Wait(20000));
                    CarryOn.PostSaveWrite("test: a save's file", () => Said("save"));
                    Background.Post("test: later work", () => Said("work"));
                    gate.Set();
                    Helper(() => { });
                    Check(order.SequenceEqual(new[] { "save", "work" }), "left at load: any other save's file is still written first: " + string.Join(", ", order));
                }
                long dropped = Background.Dropped, droppedBefore = dropped;
                bool reset = false, written = false;
                using (var gate = new ManualResetEventSlim(false))
                {
                    Background.Post("test: busy, the queue full", () => gate.Wait(20000));
                    for (int i = 0; i < 6000 && Background.Dropped == dropped; i++) Background.Post("test: filler", () => { });
                    bool full = Background.Dropped > dropped;
                    int game = Background.NewGame();
                    Task post = Task.Run(() =>
                    {
                        Background.PostNewGame(game, () => reset = true);
                        CarryOn.PostSaveWrite("test: a save's file, the queue full", () => written = reset);
                    });
                    bool waits = !post.Wait(100);
                    gate.Set();
                    bool posted = post.Wait(20000);
                    SpinWait.SpinUntil(() => Background.Queued == 0, 20000);   // room again, else the next question to the helper is dropped too
                    Helper(() => { });
                    Check(full && waits && posted && reset && !Background.HelperBehind, "left at load: with the helper's queue full the load's reset waits for room and is not dropped");
                }
                using (var gate = new ManualResetEventSlim(false))
                {
                    // the reset has its place, then the queue fills, and the save comes before the helper has got to it
                    written = false;
                    dropped = Background.Dropped;
                    Background.Post("test: busy, the queue full", () => gate.Wait(20000));
                    Background.PostNewGame(Background.NewGame(), () => reset = true);
                    for (int i = 0; i < 6000 && Background.Dropped == dropped; i++) Background.Post("test: filler", () => { });
                    bool full = Background.Dropped > dropped;
                    Task save = Task.Run(() => CarryOn.PostSaveWrite("test: a save's file, the queue full", () => written = true));
                    bool waits = !save.Wait(100);
                    gate.Set();
                    bool posted = save.Wait(20000);
                    SpinWait.SpinUntil(() => Background.Queued == 0, 20000);
                    Helper(() => { });
                    Check(full && waits && posted && written && !CarryOn.SaveWritesPending, "left at load: nor is a save's file, which would count as pending until the game closes (" + written + ", pending " + CarryOn.SaveWritesPending + ")");
                }

                // ---------- a later save loaded in the same session, its first hour come before the helper: the map is not held for the hours between the two games ----------
                using (var gate = new ManualResetEventSlim(false))
                {
                    Background.PostHour(150200, () => { });
                    Background.DecidedHours = Background.PublishedHours = 150200;
                    Background.Post("test: busy at a load", () => gate.Wait(20000));
                    Background.PostNewGame(Background.NewGame(), () => Brain.Reset("smoketest-left", 151000, cfg, null));
                    Background.PostHour(151001, () => Brain.Decide(World(151001)));
                    double behindThen = Math.Max(Background.OrdersBehind, Background.ReportsBehind);
                    gate.Set();
                    Helper(() => { });
                    double behindNow = Math.Max(Background.OrdersBehind, Background.ReportsBehind);
                    Check(behindThen == 801 && MapPace.HoldFor(false, behindThen) && behindNow == 0 && !MapPace.HoldFor(true, behindNow), "left at load: once the helper has come to a later save it is not behind by the hours between the two games, and the map goes on ("
                          + behindThen + " before, " + behindNow + " after)");
                    // an earlier save the same: the last hour posted is still the left game's
                    Background.PostHour(151500, () => { });
                    Background.PostNewGame(Background.NewGame(), () => Brain.Reset("smoketest-left", 149000, cfg, null));
                    Helper(() => { });
                    Check(Background.OrdersBehind == 0 && Background.ReportsBehind == 0, "left at load: nor with an earlier save, before its first hour has come");
                    Background.PostHour(double.NaN, () => { });
                }
                Background.Dropped = droppedBefore;

                // ---------- the bridge itself: a load begins by leaving the game before, and hands the helper its reset by that number ----------
                AppDomain own = AppDomain.CreateDomain("the bridge at a load", null, AppDomain.CurrentDomain.SetupInformation);
                try
                {
                    int[] at = ((BridgeStartReader)own.CreateInstanceAndUnwrap(typeof(BridgeStartReader).Assembly.FullName, typeof(BridgeStartReader).FullName)).Read();
                    Check(at[0] >= 0 && at[0] < at[1] && at[1] < at[2], "left at load: Bridge.Start leaves the game before first, then clears the orders, then posts the helper's reset by that number (at " + string.Join(", ", at) + " of its code)");
                }
                finally { AppDomain.Unload(own); }
            }
            finally
            {
                Runner.MoveSink = keptMove;
                Runner.ReleaseSink = keptRelease;
                CarryOn.SetSaveMark(null);
                Take();
            }
        }

        /// <summary>"SmokeTest --left-at-load": the checks above alone, in seconds, in a folder of their own.</summary>
        private static int LeftAtLoadAlone()
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-left");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return LeftAtLoadAloneRun(root);   // a separate method, so nothing of the module is touched before the folder is set
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int LeftAtLoadAloneRun(string root)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.Agent = "shadow";
            Settings.AgentDir = Path.Combine(root, "agent");
            Live.CampaignRunning = true;
            Directory.CreateDirectory(Path.Combine(Settings.AgentDir, "orders"));
            LeftAtLoadTests(root);
            Console.WriteLine(_failures == 0 ? "\nALL LEFT-AT-LOAD CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }
    }

    /// <summary>Reads the bridge's own code in a domain that finds the game's DLLs in the install (its types are the game's; nothing of the game runs).</summary>
    internal sealed class BridgeStartReader : MarshalByRefObject
    {
        /// <summary>Where in Bridge.Start's code Background.NewGame, Orders.Reset and Background.PostNewGame are first called (-1: nowhere).</summary>
        public int[] Read()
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
            string[] folders = new[] { "" }.Concat(new[] { "Native", "SandBoxCore", "SandBox", "TAOM.Dependencies" }.Select(m => Path.Combine("Modules", m))).Select(f => Path.Combine(game, f, "bin", "Win64_Shipping_Client")).ToArray();
            AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
            {
                string file = folders.Select(f => Path.Combine(f, new AssemblyName(e.Name).Name + ".dll")).FirstOrDefault(File.Exists);
                return file != null ? Assembly.LoadFrom(file) : null;
            };
            return Calls();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int[] Calls()
        {
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            byte[] il = typeof(Bridge).GetMethod("Start", any).GetMethodBody().GetILAsByteArray();
            int At(MethodInfo m)
            {
                byte[] t = BitConverter.GetBytes(m.MetadataToken);   // a call is 0x28 and the token of the method called
                for (int i = 0; i + 5 <= il.Length; i++)
                    if (il[i] == 0x28 && il[i + 1] == t[0] && il[i + 2] == t[1] && il[i + 3] == t[2] && il[i + 4] == t[3]) return i;
                return -1;
            }
            return new[] { At(typeof(Background).GetMethod("NewGame", any)), At(typeof(Orders).GetMethod("Reset", any)), At(typeof(Background).GetMethod("PostNewGame", any)) };
        }
    }
}
