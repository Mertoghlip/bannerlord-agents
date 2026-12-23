using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Garrisons;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 23 (KNOWN-FAULTS 78): "save and exit". The map screen hears that the save is over before this module does and ends the campaign inside its own call, so the save was left
        /// without its orders file, wage caps, garrison plans, run record and history note, and a load of it carried nothing on. These checks run on the game's own events, campaign and
        /// clock, in an application domain of their own that finds the game's DLLs in the install (read only, no game started).
        /// </summary>
        private static void SaveExitTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("save and exit", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (SaveExitBench)own.CreateInstanceAndUnwrap(typeof(SaveExitBench).Assembly.FullName, typeof(SaveExitBench).FullName);
                foreach (string line in bench.Go(root)) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        /// <summary>An hour for the bench's helper: the lord with that id leading his party in the orcs' realm.</summary>
        internal static Snapshot SaveExitWorld(double hour, string id)
            => ToolWorld(hour, new PartyRow { Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = "orcs", Kind = "lord", Men = 200, SizeLimit = 300, Strength = 300, Speed = 5, FoodDays = 20, X = 100, Y = 100, Doing = "Hold", Spottable = true });

        /// <summary>SmokeTest --save-exit: these checks alone, in seconds.</summary>
        private static int SaveExitAlone()
        {
            string root = Path.Combine(Path.GetTempPath(), "save-exit-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(root);
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            SaveExitTests(root);
            Console.WriteLine(_failures == 0 ? "\nALL SAVE AND EXIT CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }
    }

    /// <summary>The save's steps on the game's own events, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class SaveExitBench : MarshalByRefObject
    {
        public string[] Go(string root)
        {
            InstalledGame.Find();
            return Checks(root);
        }

        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

        private static FieldInfo Field(Type from, string name)
        {
            for (Type t = from; t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, All) ?? t.GetField("<" + name + ">k__BackingField", All);
                if (f != null) return f;
            }
            return null;
        }

        private static void Put(object o, string name, object value, Type from = null)
        {
            FieldInfo f = Field(from ?? o.GetType(), name) ?? throw new MissingFieldException((from ?? o.GetType()).Name, name);
            f.SetValue(f.IsStatic ? null : o, value);
        }

        private static string[] Checks(string root)
        {
            var lines = new List<string>();
            void Check(bool ok, string what) => lines.Add((ok ? "+" : "-") + "save and exit: " + what);
            try { Saves(Check); }
            catch (Exception e) { Check(false, "the save's steps on the game's own events could not be tried: " + e.ToString().Replace("\r\n", " | ")); }
            finally { Field(typeof(Run), "_run").SetValue(null, null); }
            return lines.ToArray();
        }

        private const string CampaignName = "save-exit";

        private static Campaign _campaign;
        private static CampaignEvents _events;
        private static double _hour;

        /// <summary>A campaign with a clock, its events and nothing else, the bridge listening to them as in the game.</summary>
        private static void Open(double hour)
        {
            _campaign = Bare<Campaign>();
            _events = new CampaignEvents();
            Put(_campaign, "CampaignEvents", _events);
            var objects = Bare<CampaignObjectManager>();
            Put(objects, "_mobileParties", new MBList<MobileParty>());
            Put(objects, "_lordParties", new MBList<MobileParty>());
            Put(_campaign, "CampaignObjectManager", objects);
            Clock(hour);
            Put(null, "Current", _campaign, typeof(Campaign));
            Bridge.Running = true;
            Bridge.CampaignId = CampaignName;
            Bridge.LoadId = "load-" + hour;
            Bridge.History = new History { Load = Bridge.LoadId };
            Bridge.Configs = new List<AgentConfig> { new AgentConfig { Realm = "orcs", Mode = "live" }, new AgentConfig { Realm = "realm_lt", Kind = "lieutenant", Mode = "live" } };
            new BridgeBehavior().RegisterEvents();
        }

        private static void Clock(double hour)
        {
            _hour = hour;
            object time = FormatterServices.GetUninitializedObject(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker"));
            Put(null, "TimeTicksPerHour", 1000L, typeof(CampaignTime));
            Put(time, "_numTicks", Field(typeof(CampaignTime), "_numTicks").GetValue(CampaignTime.Hours((float)hour)));
            Put(_campaign, "MapTimeTracker", time);
        }

        /// <summary>"Save and exit": the map screen's listener, added after ours and so called before it, ends the campaign there and then (MapScreen.OnSaveOver, Game.Destroy).</summary>
        private static void ExitOnSaveOver() => CampaignEvents.OnSaveOverEvent.AddNonSerializedListener(new object(), (ok, name) =>
        {
            if (!ok) return;
            Bridge.Stop();   // SubModule.OnGameEnd
            Put(null, "Current", null, typeof(Campaign));   // Campaign.OnDestroy
        });

        private static MobileParty Lord(string id, string tool = "hold")
        {
            var p = Bare<MobileParty>();
            p.StringId = "p_" + id;
            p.IsActive = true;
            var ai = Bare<MobilePartyAi>();
            Put(ai, "_mobileParty", p);
            Put(p, "Ai", ai);
            Put(p, "_attachedParties", new MBList<MobileParty>());
            var party = Bare<PartyBase>();
            Put(party, "MobileParty", p);
            Put(party, "MemberRoster", Bare<TroopRoster>());
            Put(p, "Party", party);
            var hero = Bare<Hero>();
            hero.StringId = "lord_" + id;
            Put(p, "_partyComponent", Bare<LordPartyComponent>());
            Put(p.PartyComponent, "_leader", hero);
            var o = new ToolOrder { Tool = tool, Lord = hero.StringId, LordName = hero.StringId, Party = p.StringId, Realm = "orcs" };
            var a = new AgentChannel.AgentOrder { Lord = hero.StringId, Do = tool };
            Background.Ask(() => { Brain.OnHour(Program.SaveExitWorld(_hour, id)); return true; }, 20000, out _);
            var realm = Bare<Kingdom>();
            realm.StringId = "orcs";
            string status = "refused";
            string said = Orders.GiveTool(hero, p, Library.Get(tool), o, a, realm, "agent", tool, hero.StringId + " " + tool, new List<string>(), ref status);
            if (status != "applied") throw new InvalidOperationException("the order was not given: " + said);
            // and a wage cap of his agent's: the game's own was 900
            Type cap = typeof(Wages).GetNestedType("Cap", BindingFlags.NonPublic);
            object c = Activator.CreateInstance(cap);
            Put(c, "Value", 500);
            Put(c, "Game", 900);
            p.SetWagePaymentLimit(500);
            ((System.Collections.IDictionary)Field(typeof(Wages), "Caps").GetValue(null)).Add(p, c);
            return p;
        }

        private static JObject Json(string file) { try { return File.Exists(file) ? JObject.Parse(File.ReadAllText(file)) : null; } catch (Newtonsoft.Json.JsonException) { return null; } }
        private static string Orders_(string save) => CarryOn.FileFor(Paths.Data(CampaignName), save);
        private static string Plans(string save) => Path.Combine(Paths.Data(CampaignName), "garrisons", save + ".json");
        private static List<string> LordsIn(string save) => (Json(Orders_(save))?["orders"] as JArray ?? new JArray()).Select(x => (string)x["hand"]?["lord"]).ToList();
        private static bool AtHour(JObject o, double hour) => o != null && Math.Abs(((double?)o["hours"] ?? -1) - hour) < 0.01;
        private static List<string> Window() => ((IEnumerable<KeyValuePair<string, uint>>)Field(typeof(LieutenantWindow), "Lines").GetValue(null)).Select(l => l.Key).ToList();
        private static bool Alarmed(string code) => (bool)Field(typeof(Diag), "Alarms").FieldType.GetMethod("ContainsKey").Invoke(Field(typeof(Diag), "Alarms").GetValue(null), new object[] { code });
        private static List<JObject> Handbacks(string save)
        {
            string f = Path.Combine(Brain.Dir, "handbacks.jsonl");
            if (!File.Exists(f)) return new List<JObject>();
            using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs)) return sr.ReadToEnd().Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Where(o => (string)o["save"] == save).ToList();
        }
        private static bool Settle() => Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out _);

        private static void Saves(Action<bool, string> check)
        {
            Directory.CreateDirectory(Path.Combine(Paths.Root, "agent", "orders"));
            Settings.AgentDir = Path.Combine(Paths.Root, "agent");
            Settings.Notify = false;
            Settings.Agent = "live";
            Background.Start();
            Open(112000);
            Background.PostNewGame(Background.NewGame(), () => Brain.Reset(CampaignName, double.NaN, "orcs", new List<ChronicleEntry>()));
            Settle();
            GarrisonKeeper.Book.Templates["front"] = GarrisonPlan.FromJson(JObject.Parse("{\"max_size\": 200}"));
            Put(null, "_run", new RunState { Id = "run-save-exit", Status = "running" }, typeof(Run));

            // an ordinary save: the lords and their caps go back to the game for it and are taken again, and its files are written
            MobileParty first = Lord("first");
            Settle();
            _events.OnBeforeSave();
            bool freed = !first.Ai.DoNotMakeNewDecisions && first.PaymentLimit == 900;
            _events.OnSaveOver(true, "ORDINARY");
            bool taken = first.Ai.DoNotMakeNewDecisions && first.PaymentLimit == 500;
            Settle();
            JObject file = Json(Orders_("ORDINARY"));
            check(freed && taken && AtHour(file, 112000) && LordsIn("ORDINARY").SequenceEqual(new[] { "lord_first" }) && (file["wages"] as JArray)?.Count == 1 && AtHour(Json(Plans("ORDINARY")), 112000)
                  && History.Of("x", 112000, "ORDINARY", Paths.Data(CampaignName), false).Found == "marked",
                  "an ordinary save gives the lords and their wage caps back to the game and takes them again after, and writes its files (" + freed + ", " + taken + ", " + file?["orders"]?.Count() + ")");

            // a save that fails, one the game drops without a word, and the next one: each file holds its own save's orders
            Clock(112010);
            _events.OnBeforeSave();
            _events.OnSaveOver(false, "FAILED");
            _events.OnBeforeSave();   // nothing more is heard of this one
            Orders.Reset();
            ((System.Collections.IDictionary)Field(typeof(Wages), "Caps").GetValue(null)).Clear();
            MobileParty second = Lord("second");
            Settle();
            Clock(112020);
            _events.OnBeforeSave();
            _events.OnSaveOver(true, "NEXT");
            _events.OnSaveOver(true, "NEVER BEGUN");
            Settle();
            check(!File.Exists(Orders_("FAILED")) && AtHour(Json(Orders_("NEXT")), 112020) && LordsIn("NEXT").SequenceEqual(new[] { "lord_second" }),
                  "a save that failed or was dropped leaves nothing behind, and the next one's file holds its own hour and orders (" + string.Join(", ", LordsIn("NEXT")) + ")");
            check(!File.Exists(Orders_("NEVER BEGUN")), "what was taken down for a save is that save's alone: one heard of only at its end is given no other's orders");

            // save and exit, twenty hours on, over a save of the same name, the helper busy: the files are there when the game goes on to close
            _events.OnBeforeSave();
            _events.OnSaveOver(true, "EXIT");
            Settle();
            bool older = AtHour(Json(Orders_("EXIT")), 112020) && AtHour(Json(Plans("EXIT")), 112020);
            Clock(112040);
            ExitOnSaveOver();
            Run.Current.Saves.Clear();
            Background.PostFirst("busy", () => Thread.Sleep(700));
            _events.OnBeforeSave();
            _events.OnSaveOver(true, "EXIT");
            // from here on nothing waits for the helper: the process could end now
            JObject orders = Json(Orders_("EXIT")), plans = Json(Plans("EXIT"));
            string found = History.Of("x", 112040, "EXIT", Paths.Data(CampaignName), false).Found;
            JObject run = Json(Path.Combine(Paths.Runs, "run-save-exit", "run.json"));
            check(older && Campaign.Current == null && !Bridge.Running, "the check is the game's: the campaign ends before this module hears that the save is over");
            check(AtHour(orders, 112040) && LordsIn("EXIT").SequenceEqual(new[] { "lord_second" }) && (orders["wages"] as JArray)?.Count == 1 && (int?)orders["wages"][0]["cap"] == 500,
                  "the orders file has the save's own hour, its order and its wage cap (hour " + orders?["hours"] + ", " + orders?["orders"]?.Count() + " order(s), " + orders?["wages"]?.Count() + " cap(s))");
            check(AtHour(plans, 112040) && plans["book"]?.ToString().Contains("front") == true, "the garrison plans have the save's own hour (" + plans?["hours"] + ")");
            check(found == "marked", "the history note is there for the save's hour (" + found + ")");
            check(run?["saves"] is JArray named && named.Count == 1 && (string)named[0] == "EXIT", "the test run's record names the save (" + run?["saves"]?.ToString(Newtonsoft.Json.Formatting.None) + ")");
            check(Handbacks("EXIT").Any(h => AtHour(h, 112040) && (h["lords"] as JArray)?.Count == 1), "the lords handed back for the save are on record with its hour");

            // one step that fails drops none of the others
            Open(112060);
            ExitOnSaveOver();
            Run.Current.Saves = null;
            _events.OnBeforeSave();
            _events.OnSaveOver(true, "ONE STEP FAILS");
            Settle();
            check(AtHour(Json(Orders_("ONE STEP FAILS")), 112060) && AtHour(Json(Plans("ONE STEP FAILS")), 112060) && History.Of("x", 112060, "ONE STEP FAILS", Paths.Data(CampaignName), false).Found == "marked",
                  "a step that fails (here the run's record) drops none of the others");
            Put(null, "_run", null, typeof(Run));

            // a helper that is stuck keeps nobody from closing the game: held for the limit, said so, and written when the helper comes to it after all
            FieldInfo limit = Field(typeof(CarryOn), "ExitWaitMs");
            Open(112080);
            ExitOnSaveOver();
            var stuck = new ManualResetEventSlim(false);
            if (limit != null)
            {
                object was = limit.GetValue(null);
                limit.SetValue(null, 300);
                Background.PostFirst("a stuck disk", () => stuck.Wait(5000));
                _events.OnBeforeSave();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                _events.OnSaveOver(true, "STUCK");
                long held = clock.ElapsedMilliseconds;
                bool notYet = !File.Exists(Orders_("STUCK"));
                stuck.Set();
                limit.SetValue(null, was);
                Settle();
                check(held >= 280 && held < 2500 && notYet && Alarmed("save_files_late") && AtHour(Json(Orders_("STUCK")), 112080) && (int)was >= 2000 && (int)was <= 10000,
                      "a stuck helper holds the exit for the limit only, the log says so, and the file is written once it goes on (held " + held + " ms of 300; in the game at most " + was + ")");
            }
            else check(false, "the exit is held for the save's files, for a few seconds at most");

            // a virus scanner on the old file for a moment as the new one comes: it is swapped in as soon as it is let go
            Open(112090);
            _events.OnBeforeSave();
            _events.OnSaveOver(true, "SCANNED");
            Settle();
            Clock(112100);
            var held2 = new FileStream(Orders_("SCANNED"), FileMode.Open, FileAccess.Read, FileShare.Read);
            new Thread(() => { Thread.Sleep(200); held2.Dispose(); }) { IsBackground = true }.Start();
            _events.OnBeforeSave();
            _events.OnSaveOver(true, "SCANNED");
            Settle();
            check(AtHour(Json(Orders_("SCANNED")), 112100) && !File.Exists(Orders_("SCANNED") + ".new"), "an orders file another program holds for a fifth of a second is still replaced (hour " + Json(Orders_("SCANNED"))?["hours"] + ")");

            // two saves of one name while the helper is still coming to a load: the newer one's file is the one that stays
            var order = new List<string>();
            var atWork = new ManualResetEventSlim(false);
            var gate = new ManualResetEventSlim(false);
            Background.PostNewGame(Background.NewGame(), () => { });
            Background.PostSure("work of the load", () => { atWork.Set(); gate.Wait(5000); });
            CarryOn.PostSaveWrite("the first save", () => order.Add("first"));
            atWork.Wait(5000);
            CarryOn.PostSaveWrite("the second save", () => order.Add("second"));
            gate.Set();
            Settle();
            check(string.Join(", ", order) == "first, second" && !CarryOn.SaveWritesPending, "two saves made while the helper comes to a load are written in their order (" + string.Join(", ", order) + ")");

            RunRecord(check);
            Loads(check);
            PlansAtLoad(check);
            Closing(check);
        }

        /// <summary>The test run's own record (run.json): with a save's files at the exit, never an older one on a newer, whole at every moment, and the same through a pause and a restart.</summary>
        private static void RunRecord(Action<bool, string> check)
        {
            string Folder(string id) => Path.Combine(Paths.Runs, id);
            JObject Record(string id) => Json(Path.Combine(Folder(id), "run.json"));
            void Regular(int jobs, int ms) { for (int i = 0; i < jobs; i++) Background.Post("a regular job", () => Thread.Sleep(ms)); }
            void Hold(int ms) => Field(typeof(CarryOn), "ExitWaitMs").SetValue(null, ms);

            // save and exit with a long queue of ordinary work before it, more than the exit is held for: the record is there all the same, and is still the newer one when the queue is done
            // (the campaign's end asks for one too, just before the save's, without the save's name)
            Open(112500);
            ExitOnSaveOver();
            Put(null, "_run", new RunState { Id = "run-queue", Status = "running", LastHours = 112500 }, typeof(Run));
            Hold(400);
            Regular(40, 40);
            _events.OnBeforeSave();
            _events.OnSaveOver(true, "QUEUE");
            JObject atExit = Record("run-queue");
            Hold(8000);
            Settle();
            JObject after = Record("run-queue");
            check((atExit?["saves"] as JArray)?.Count == 1 && (after?["saves"] as JArray)?.Count == 1, "the test run's record is written with the save's own files, ahead of a long queue, and an older one still in that queue never lands on it ("
                  + (atExit?["saves"]?.ToString(Newtonsoft.Json.Formatting.None) ?? "none at the exit") + ", then " + (after?["saves"]?.ToString(Newtonsoft.Json.Formatting.None) ?? "none") + ")");

            // current.txt names the run though its own state came late
            File.WriteAllText(Path.Combine(Paths.Runs, "current.txt"), "another-run");
            var late = new RunState { Id = "run-late", Status = "running" };
            Regular(1, 100);
            RunFiles.Write(late, current: true);
            late.Saves.Add("NEWER");
            typeof(RunFiles).GetMethod("Write").Invoke(null, typeof(RunFiles).GetMethod("Write").GetParameters().Length == 3 ? new object[] { late, false, true } : new object[] { late, false });
            Settle();
            check(File.ReadAllText(Path.Combine(Paths.Runs, "current.txt")) == "run-late" && (Record("run-late")?["saves"] as JArray)?.Count == 1, "an older state passed over still names the open run in current.txt");

            // read by another program all the while, as the archive keeper reads it (RunData.ReadShared)
            var big = new RunState { Id = "run-read", Status = "running" };
            for (int i = 0; i < 400; i++) big.Flag("2026-12-23 18:00:00", 112500 + i, "cheat mode", "A flag of the usual length, for a record of the usual size, number " + i + ".");
            RunFiles.Write(big);
            Settle();
            string file = Path.Combine(Folder("run-read"), "run.json");
            int reads = 0, broken = 0, missed = 0;
            bool stop = false;
            var reader = new Thread(() =>
            {
                while (!Volatile.Read(ref stop))
                {
                    try
                    {
                        using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var sr = new StreamReader(fs)) if ((string)JObject.Parse(sr.ReadToEnd())["id"] != "run-read") broken++;
                    }
                    catch (Newtonsoft.Json.JsonException) { broken++; }
                    catch (IOException) { missed++; }   // the instant of the swap: the reader looks again
                    catch (UnauthorizedAccessException) { missed++; }
                    reads++;
                }
            }) { IsBackground = true };
            reader.Start();
            for (int i = 0; i < 150; i++) { big.LastHours = i; RunFiles.Write(big); }
            Settle();
            Volatile.Write(ref stop, true);
            reader.Join(5000);
            check(reads > 50 && broken == 0 && (double?)Record("run-read")?["last_hours"] == 149, "another program reading the record all the while never reads half of one (" + reads + " reads, " + broken + " broken, " + missed + " at the instant of a swap), and the last state is the one that stays");
            var holder = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            new Thread(() => { Thread.Sleep(200); holder.Dispose(); }) { IsBackground = true }.Start();
            big.LastHours = 500;
            RunFiles.Write(big);
            Settle();
            check((double?)Record("run-read")?["last_hours"] == 500, "a record another program holds for a fifth of a second is still replaced");

            // a run paused, restarted, taken back to an earlier save and ended: its record through all of it
            const string id3 = "20261223-1805-C2";
            Directory.CreateDirectory(Folder(id3));
            File.WriteAllText(Path.Combine(Folder(id3), "run.json"), BannerlordAgents.Json.Line(new RunState { Id = id3, Arm = "C2", Status = "running", Save = "TEST START", Campaign = CampaignName, Kingdom = "orcs", H0 = 112600, LastHours = 112600, Days = 200, Saves = { "TEST AUTO C2" } }));
            File.WriteAllText(Path.Combine(Paths.Runs, "current.txt"), id3);
            void Start(string save, double at) { Put(null, "_run", null, typeof(Run)); Open(at); Run.OnLoad(save, at, "load-" + at); }
            void SaveAt(double at, string name) { Clock(at); Run.Current.LastHours = at; _events.OnBeforeSave(); _events.OnSaveOver(true, name); }
            Start("TEST AUTO C2", 112600);
            SaveAt(112630, "TEST KEPT C2 d001");
            Bridge.Stop();                              // the pause: saved, then left
            Settle();
            Start("TEST KEPT C2 d001", 112630);         // the restart
            SaveAt(112650, "TEST AUTO C2");
            Clock(112655); Run.Current.LastHours = 112655;
            Bridge.Stop();
            Settle();
            Start("TEST AUTO C2", 112650);              // hours lost after the save, played again
            ExitOnSaveOver();
            SaveAt(112670, "TEST AUTO C2");             // and this time "save and exit"
            Settle();
            Start("TEST AUTO C2", 112670);
            Clock(112700);
            Run.Stop();
            Settle();
            JObject r = Record(id3);
            string wall = "\\d{4}-\\d\\d-\\d\\d \\d\\d:\\d\\d:\\d\\d";
            string told = r == null ? "none" : System.Text.RegularExpressions.Regex.Replace(r.ToString(Newtonsoft.Json.Formatting.None), wall, "T");
            string segments = string.Join("; ", (r?["segments"] as JArray ?? new JArray()).Select(s => s["from"] + "-" + s["to"]));
            check((string)r?["status"] == "stopped" && segments == "112600-112630; 112630-112655; 112650-112670; 112670-112700" && r["saves"].Select(s => (string)s).SequenceEqual(new[] { "TEST KEPT C2 d001", "TEST AUTO C2" })
                  && r["flags"].Select(f => (string)f["kind"]).SequenceEqual(new[] { "replayed", "stopped" }) && File.ReadAllText(Path.Combine(Paths.Runs, "current.txt")) == id3,
                  "a run paused, restarted, played again from an earlier save and ended keeps one whole record: " + told);
            Put(null, "_run", null, typeof(Run));
        }

        /// <summary>A load of a save whose garrison plans are not taken back: told to me and to the lieutenant when there was something to lose.</summary>
        private static void PlansAtLoad(Action<bool, string> check)
        {
            const string Lost = "no garrison plan, template or default you set";
            void Load(string save, double hour, Action<List<AgentConfig>> agents = null)
            {
                Open(hour);
                agents?.Invoke(Bridge.Configs);
                Lieutenant.Reset();
                CarryOn.AtLoad(save, hour);
                GarrisonKeeper.AtLoad(save, hour);
                Settle();
            }
            string Window_() => string.Join(" | ", Window());
            string Note() => string.Join(" | ", Lieutenant.LoadNotes());
            bool Said(string save, string why) => Window_().Contains("The save " + save + " was loaded, but " + why) && Window_().Contains("none of your lieutenant's garrison plans, templates and defaults") && Note().Contains(why) && Note().Contains(Lost);
            bool Silent() => !Window_().Contains("garrison") && !Note().Contains("garrison");
            void Save(string name, double hour, bool plans)
            {
                Open(hour);
                GarrisonKeeper.Book = new GarrisonBook();
                GarrisonKeeper.Recent.Clear();
                if (plans) GarrisonKeeper.Book.Templates["front"] = GarrisonPlan.FromJson(JObject.Parse("{\"max_size\": 200}"));
                _events.OnBeforeSave();
                _events.OnSaveOver(true, name);
                Settle();
            }
            Save("PLANS", 112800, true);
            Load("PLANS", 112800);
            check(Silent() && GarrisonKeeper.Book.Templates.ContainsKey("front"), "a save's own garrison plans are taken back and nothing is said (" + Window_() + ")");
            string whole = File.ReadAllText(Plans("PLANS"));

            JObject older = JObject.Parse(whole);
            older["hours"] = 112700.0;
            File.WriteAllText(Plans("PLANS"), older.ToString());
            Load("PLANS", 112800);
            check(Said("PLANS", "its garrison plans' file is from another hour (") && Alarmed("garrison_plans_not_taken") && !CarryOn.NoteFor("orcs").Contains("garrison") && !Window_().Contains("orders file"),
                  "garrison plans of another hour are told to me and to the lieutenant, not to a realm's agent, whose orders carry on (" + Window_() + " || " + Note() + ")");
            File.WriteAllText(Plans("PLANS"), whole.Substring(0, whole.Length / 2));
            Load("PLANS", 112800);
            check(Said("PLANS", "its garrison plans' file cannot be read"), "and a file cut off half-way");
            File.Delete(Plans("PLANS"));
            Load("PLANS", 112800);
            check(Said("PLANS", "it has no garrison plans' file"), "and a file that is gone, when the save was made with plans set");
            Load("PLANS", 112800, c => c.RemoveAll(x => x.IsLieutenant));
            bool noLieutenant = Silent();
            Load("PLANS", 112800, c => c.First(x => x.IsLieutenant).Mode = "off");
            bool off = Silent();
            Settings.Garrisons = false;
            Load("PLANS", 112800);
            bool switchedOff = Silent();
            Settings.Garrisons = true;
            check(noLieutenant && off && switchedOff, "nothing with no lieutenant switched on, or its garrison plans switched off (" + noLieutenant + ", " + off + ", " + switchedOff + ")");

            // no plan set at the save: nothing to lose, though an older save of that name left its file
            Save("EMPTIED", 112810, true);
            Save("EMPTIED", 112820, false);
            Load("EMPTIED", 112820);
            check(File.Exists(Plans("EMPTIED")) && Silent(), "a save made with no plan set loses none, though an older save of its name left a file (" + Window_() + ")");
            // an orders file from before Dec 23 says nothing of plans: a missing file is then none set, one of another hour a loss
            Save("BEFORE", 112830, true);
            void Before() { JObject o = Json(Orders_("BEFORE")); o.Remove("garrison_plans"); File.WriteAllText(Orders_("BEFORE"), o.ToString()); }
            Before();
            JObject old = Json(Plans("BEFORE")); old["hours"] = 112700.0; File.WriteAllText(Plans("BEFORE"), old.ToString());
            Load("BEFORE", 112830);
            bool hourBefore = Said("BEFORE", "its garrison plans' file is from another hour (");
            File.Delete(Plans("BEFORE"));
            Load("BEFORE", 112830);
            check(hourBefore && Silent(), "a save from before this change: plans of another hour are told, a missing file is not (" + hourBefore + ", " + Window_() + ")");
            // neither file, as "save and exit" left a new save until now: both are said, on screen too
            Load("NEITHER", 112840);
            string screen = (string)Field(typeof(CarryOn), "_onTheMap")?.GetValue(null) ?? "";
            check(Said("NEITHER", "it has no garrison plans' file") && Window_().Contains("it has no orders file") && Note().Contains("no order, wage cap or watch of yours") && screen.Contains("orders file") && screen.Contains("garrison plans' file"),
                  "a save with neither file is told of both, in the window, on screen and to the lieutenant");
            Lieutenant.NotesFor(9);
            Lieutenant.LoadTold(9);
            check(Note() == "", "and the lieutenant hears it until it answers, then no more");

            // ---- the orders' notice: no agents, a copied save, and two moments of one hour ----
            Load("NO MODULE", 112840, c => c.Clear());
            bool none = Window().Count == 0 && CarryOn.NoteFor("orcs") == "";
            Load("NO MODULE", 112840, c => c.ForEach(x => x.Mode = "off"));
            check(none && Window().Count == 0 && CarryOn.NoteFor("orcs") == "" && Field(typeof(CarryOn), "_onTheMap")?.GetValue(null) == null, "a save made without this module, loaded with no agent switched on, brings no notice (" + Window_() + ")");
            File.Copy(Orders_("EXIT"), Orders_("COPIED"), true);
            Load("COPIED", 112040);
            string copied = Window_();
            Load("COPIED", 112060);
            string both = Window_();
            check(copied.Contains("its orders file was written for the save EXIT.") && !copied.Contains("another hour") && both.Contains("its orders file was written for the save EXIT and is from another hour ("),
                  "a copied save's orders file is said to be another save's, with no hour named twice (" + copied + ")");
            Load("EXIT", 112040.5);
            string near = Window_();
            Load("EXIT", 112039.8);
            check(near.Contains("is from 30 minutes before the save, in the same hour (") && !near.Contains("another hour") && Window_().Contains("another hour (") , "two moments of one hour are told apart by the minutes (" + near + ")");
        }

        /// <summary>The game closing (SubModule.OnSubModuleUnloaded) with a save's file still in the helper's queue: last, since it ends this domain's logs.</summary>
        private static void Closing(Action<bool, string> check)
        {
            bool written = false;
            Background.PostFirst("busy", () => Thread.Sleep(400));
            CarryOn.PostSaveWrite("a save's file", () => written = true);
            typeof(SubModule).GetMethod("OnSubModuleUnloaded", All).Invoke(new SubModule(), null);
            check(written, "the game closing waits for a save's file still to be written");
        }

        /// <summary>A load of a save with and without its own orders file: what the agents, the lieutenant and I are told.</summary>
        private static void Loads(Action<bool, string> check)
        {
            string For(string realm) { Settle(); return CarryOn.NoteFor(realm); }
            void Load(string save, double hour)
            {
                Open(hour);
                Lieutenant.Reset();
                CarryOn.AtLoad(save, hour);
                Settle();
            }
            // what I and the agents hear of a load, all at once: the realm's first look, the lieutenant's next message, the window
            (string Agent, string Lieutenant, string Window) Heard() => (For("orcs"), string.Join(" | ", Lieutenant.LoadNotes()), string.Join(" | ", Window()));
            bool Told((string Agent, string Lieutenant, string Window) h, string save, string why)
                => h.Agent.Contains(why) && h.Agent.Contains("no order, wage cap or watch of yours") && h.Lieutenant.Contains(why) && h.Lieutenant.Contains("no order, wage cap or watch of yours")
                   && h.Window.Contains(save) && h.Window.Contains(why) && h.Window.Contains("none of the agents' orders, wage caps and watches");

            Load("EXIT", 112040);
            var own = Heard();
            check(own.Agent.Contains("lord_second") && !own.Agent.Contains("orders file") && own.Lieutenant == "" && !own.Window.Contains("orders file"),
                  "a save with its own orders file says nothing of a missing one, and its order is looked at (" + own.Agent.Trim() + ")");
            Load("EXIT", 112090);
            var hour = Heard();
            check(Told(hour, "EXIT", "its orders file is from another hour") && Alarmed("orders_not_carried"), "a save whose orders file is of another hour is told to me, to each realm's agent and to the lieutenant (" + hour.Agent.Trim() + " || " + hour.Window + ")");
            Load("NO SUCH FILE", 112090);
            var none = Heard();
            check(Told(none, "NO SUCH FILE", "it has no orders file"), "so is a save with none (" + none.Window + ")");
            // on screen once the map has been up for about a second, and once only
            var said = new List<string>();
            Action<InformationMessage> hear = m => said.Add(m.Information);
            InformationManager.DisplayMessageInternal += hear;
            MethodInfo frame = typeof(CarryOn).GetMethod("Frame", All);
            void Frames(int n) { for (int i = 0; i < n; i++) frame?.Invoke(null, null); }
            Frames(200);
            int loading = said.Count;
            var states = Bare<GameStateManager>();
            Put(states, "_gameStates", new List<GameState> { Bare<MapState>() });
            GameStateManager was = GameStateManager.Current;
            Put(null, "_current", states, typeof(GameStateManager));
            Frames(30);
            int soon = said.Count;
            Frames(300);
            Put(null, "_current", was, typeof(GameStateManager));
            InformationManager.DisplayMessageInternal -= hear;
            // the game's every frame asks for it (a call in the method's own code: its other calls need a running game)
            byte[] il = typeof(SubModule).GetMethod("OnApplicationTick", All).GetMethodBody().GetILAsByteArray();
            bool asked = frame != null && Enumerable.Range(0, il.Length - 4).Any(i => il[i] == 0x28 && BitConverter.ToInt32(il, i + 1) == frame.MetadataToken);
            check(asked && loading == 0 && soon == 0 && said.Count == 1 && said[0].Contains("NO SUCH FILE") && said[0].Contains("no orders file"), "I read it on screen too, once, when the map is up (" + string.Join(" | ", said) + ")");
            string whole = File.ReadAllText(Orders_("EXIT"));
            File.WriteAllText(Orders_("HALF"), whole.Substring(0, whole.Length / 2));
            Load("HALF", 112040);
            var half = Heard();
            check(Told(half, "HALF", "its orders file cannot be read"), "and one whose file was cut off half-way (" + half.Window + ")");
            // told until it is answered: a call that failed read nothing (Lieutenant.LoadTold)
            int notes = Lieutenant.NotesFor(5).Count, again = Lieutenant.NotesFor(6).Count;
            Lieutenant.LoadTold(5);
            check(notes == 1 && again == 1 && Lieutenant.LoadNotes().Count == 0, "the lieutenant is told with every message until one is answered, then no more (" + notes + ", " + again + ", " + Lieutenant.LoadNotes().Count + ")");
            Load("HALF", 112040);
            Load("EXIT", 112040);
            check(Lieutenant.LoadNotes().Count == 0 && !For("orcs").Contains("orders file"), "and a later load of a save that has its file takes the word back");
            Load(null, 112040);
            var fresh = Heard();
            check(fresh.Agent == "" && fresh.Lieutenant == "" && !fresh.Window.Contains("orders file"), "a new game, with no save behind it, is told nothing");
            Bridge.Stop();
            Put(null, "Current", null, typeof(Campaign));
        }
    }
}
