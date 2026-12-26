using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static void BrokenAnswerTests(string root) { new BrokenAnswersUnit(root).Run(); BrokenLieutenantChecks(root); }

        /// <summary>
        /// The unit read-answer (orders.unreadable, orders.read-alone, orders.next-unreadable, orders.broken-answer, orders.answer-once), written from the entries and ontology/contracts/broken-answers.md:
        /// an answer of a realm's agent goes into its channel's folder as the war room writes it, AgentChannel.Scan looks, and what waits for the game and what the agent is told is read back.
        /// Two realms, allied, each with an agent: the orcs, whose answers are broken, and Dol Guldur, which gets their letters and answers too.
        /// </summary>
        private sealed class BrokenAnswersUnit
        {
            private const string Own = "{\"lord\": \"lord_bolg\", \"do\": \"hold\"}", Last = "{\"lord\": \"lord_azog\", \"do\": \"hold\", \"why\": \"stay\"}";
            private readonly string _root, _orcs, _dg;
            private double _hours = 180000;
            private int _poke = 41000;

            public BrokenAnswersUnit(string root) { _root = root; _orcs = Path.Combine(root, "broken_orcs"); _dg = Path.Combine(root, "broken_dg"); }

            /// <summary>What came of one or several looks into the folders.</summary>
            private sealed class Took
            {
                public int N;
                public string File;
                public List<AgentChannel.AgentOrder> Orders = new List<AgentChannel.AgentOrder>(), Elsewhere = new List<AgentChannel.AgentOrder>();
                public List<DiploAct> Acts = new List<DiploAct>();
                public string[] Said = new string[0];
                public int Alarms, Letters;
                public bool Lies, Done;
                /// <summary>What a look threw at its caller (null: nothing). It should never.</summary>
                public string Threw;
                public string[] No => Said.Where(l => l.Contains("REFUSED")).ToArray();
                public string Went => Orders.Count == 0 ? "none" : string.Join(", ", Orders.Select(o => o.Index + " " + o.Lord + " " + o.Do));
                public override string ToString() => "went: " + Went + "; acts " + Acts.Count + "; letters " + Letters + "; alarms " + Alarms + (Threw == null ? "" : "; the look itself ended with " + Threw) + (Lies ? "; the file still lies there" : "") + "; told: " + (Said.Length == 0 ? "nothing" : string.Join(" | ", Said));
            }

            // ---------- the stage ----------

            private string Dir(string realm) => realm == "dg" ? _dg : _orcs;

            private Snapshot World(double h)
            {
                PartyRow Lord(string id, string name, float x) => new PartyRow { Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = "orcs", Kind = "lord", Men = 300, SizeLimit = 400, Strength = 400, Speed = 5, FoodDays = 20, X = x, Y = 100, Doing = "Hold", Spottable = true };
                Snapshot s = ToolWorld(h, Lord("bolg", "Bolg", 104), Lord("azog", "Azog", 130), Lord("muz", "Muz", 120));
                s.Diplomacy["orcs"] = OrcDiplomacy();
                s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" }, Allies = { "orcs" } };
                s.Factions["orcs"].Allies.Add("dg");
                s.FactionNames["dg"] = "Dol Guldur";
                Add(s, new SettlementRow { Id = "town_dg", Name = "Dol Guldur", Kind = "town", Faction = "dg", X = 400, Y = 400, Garrison = 500, Militia = 100 });
                Add(s, new PartyRow { Id = "p_khamul", Leader = "lord_khamul", Name = "Khamul", Faction = "dg", Kind = "lord", Men = 400, Strength = 800, X = 402, Y = 400, Doing = "Hold", InSettlement = "town_dg" });
                s.Seats = new List<SeatSight>
                {
                    new SeatSight { Realm = "orcs", Sees = s.WatchedSees, Inspected = s.InspectedByWatched, Hostile = s.HostileToWatched },
                    new SeatSight { Realm = "dg", Sees = new Dictionary<string, Sighting>(), Inspected = new HashSet<string> { "town_dg" }, Hostile = new HashSet<string> { "player_k" } }
                };
                return s;
            }

            private void Stage(string mode, string first = "orcs")
            {
                Empty();
                var both = new List<AgentConfig> { AgentConfig.FromSettings("orcs", _orcs, mode, "all"), AgentConfig.FromSettings("dg", _dg, mode, "all") };
                if (first == "dg") both.Reverse();
                Brain.Reset("smoketest-broken-" + mode + "-" + first, double.NaN, both, null);
                _hours += 24;
                Brain.OnHour(World(_hours));
                Files.FlushAll();
                Thread.Sleep(1500);   // an answer written before the session began is set aside unread; these are up to 1.2 seconds old
            }

            private static void Empty() { while (Background.ToMain.TryDequeue(out _)) { } }

            /// <summary>A new wake of the realm, so that the answer to it is the answer to its latest poke.</summary>
            private int Wake(string realm)
            {
                int n = ++_poke;
                AgentChannel.For(realm).OnPoke(n, _hours, new List<Trigger> { new Trigger { Hours = _hours, Kind = "quiet_day", Text = "A full day." } }, "report");
                return n;
            }

            private string Put(string realm, string file, string text, double secondsOld = 0.8)
            {
                string path = Path.Combine(Dir(realm), "orders", file);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, text);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(-secondsOld));
                return path;
            }

            private string Receipts(string realm) => ReadIf(Path.Combine(Dir(realm), "receipts.log"));

            /// <summary>Looks into the folders and gathers what came of it for the realm; what waits for the game is taken away, not run.</summary>
            private Took Look(string realm, int n, string file, int looks = 1)
            {
                Files.FlushAll();
                var t = new Took { N = n, File = file };
                int before = Receipts(realm).Length, letters = Allies.AllLetters().Count, alarms = Diag.AlarmCount("agent_answer_broke_off");
                for (int k = 0; k < looks; k++) try { AgentChannel.Scan(); } catch (Exception e) { t.Threw = e.GetType().Name; }
                Files.FlushAll();
                foreach (object o in Background.ToMain.OfAgents())
                    if (o is AgentChannel.AgentOrder a) ((a.Realm ?? "orcs") == realm ? t.Orders : t.Elsewhere).Add(a);
                    else if (o is DiploAct d && (d.Realm ?? "orcs") == realm) t.Acts.Add(d);
                Empty();
                string all = Receipts(realm);
                t.Said = all.Substring(Math.Min(before, all.Length)).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
                t.Letters = Allies.AllLetters().Count - letters;
                t.Alarms = Diag.AlarmCount("agent_answer_broke_off") - alarms;
                if (file != null)
                {
                    t.Lies = File.Exists(Path.Combine(Dir(realm), "orders", file));
                    t.Done = File.Exists(Path.Combine(Dir(realm), "orders", "done", file));
                    if (t.Threw != null && t.Lies) File.Move(Path.Combine(Dir(realm), "orders", file), Path.Combine(_root, "broken_" + realm + "_" + file));   // out of the way of the next case
                }
                return t;
            }

            private static string Body(int n, string orders, string more = null) => "{\"poke\": " + n + (orders == null ? "" : ", \"orders\": " + orders) + (more == null ? "" : ", " + more) + "}";

            /// <summary>One answer of the orcs, handed in and looked at once.</summary>
            private Took Give(string orders, string more = null)
            {
                int n = Wake("orcs");
                string file = "poke-" + n + ".json";
                Put("orcs", file, Body(n, orders, more));
                return Look("orcs", n, file);
            }

            /// <summary>The whole file as written; #N in it stands for the poke's number.</summary>
            private Took GiveWhole(string text)
            {
                int n = Wake("orcs");
                string file = "poke-" + n + ".json";
                Put("orcs", file, text.Replace("#N", n.ToString()));
                return Look("orcs", n, file);
            }

            /// <summary>The agent is told of this order alone, in the contract's words: what stands in the brackets, and why (null: not told so).</summary>
            private static Match Told(Took t, int i) =>
                t.Said.Select(l => Regex.Match(l, @"poke #" + t.N + ", " + Regex.Escape(t.File) + " order " + i + @" \((?<who>.*?)\): REFUSED\. (?<why>.+)$")).FirstOrDefault(m => m.Success);

            /// <summary>Does the reason name the field? The contract's own fields stand in quotes; for a number, its name or that of the settings it stands in.</summary>
            private static bool Names(string why, string field) => field.Split('|').Any(f => Array.IndexOf(Numbers, f) >= 0 ? why.Contains(f) : why.Contains("\"" + f + "\""));
            private static readonly string[] Numbers = { "radius", "also_lords", "amount", "keep", "cap", "cohesion", "max_days", "pace", "reach" };

            private static Match ToldNext(Took t) =>
                t.Said.Select(l => Regex.Match(l, @"poke #" + t.N + @", then order 1 \((?<who>.*?)\): REFUSED\. (?<why>.+)$")).FirstOrDefault(m => m.Success);

            private static bool None(JObject then) => then == null || !then.HasValues;

            private static string Shape(AgentChannel.AgentOrder o) => string.Join("; ", o.Index, o.Lord, o.Do, "target " + o.Target, "at " + o.At, "why " + o.Why, "lords " + string.Join(",", o.Lords), "places " + string.Join(",", o.Places),
                "settings " + string.Join(",", o.Settings.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key + "=" + s.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))), "then " + (None(o.Then) ? "-" : o.Then.ToString(Formatting.None)));

            // ---------- the cases ----------

            /// <summary>What can't be read (the contract's list): the order, what stands in the brackets, and the field the reason names (null: none known).</summary>
            private static readonly (string json, string who, string field)[] Unreadable =
            {
                ("\"hold\"", "? ?", null),
                ("7", "? ?", null),
                ("[{\"lord\": \"lord_muz\", \"do\": \"hold\"}]", "? ?", null),
                ("null", "? ?", null),
                ("true", "? ?", null),
                ("{\"lord\": \"lord_muz\"}", "lord_muz ?", "do"),
                ("{\"lord\": \"lord_muz\", \"do\": \"\"}", "lord_muz ?", "do"),
                ("{\"lord\": \"lord_muz\", \"do\": null}", "lord_muz ?", "do"),
                ("{\"lord\": \"lord_muz\", \"do\": [\"hold\"]}", "lord_muz ?", "do"),
                ("{\"lord\": \"lord_muz\", \"do\": {\"name\": \"hold\"}}", "lord_muz ?", "do"),
                ("{\"lord\": \"lord_muz\", \"order\": [\"hold\"]}", "lord_muz ?", "order"),
                ("{\"lord\": \"lord_muz\", \"verb\": {\"name\": \"hold\"}}", "lord_muz ?", "verb"),
                ("{\"lord\": [\"lord_muz\"], \"do\": \"hold\"}", "? hold", "lord"),
                ("{\"lord\": {\"id\": \"lord_muz\"}, \"do\": \"hold\"}", "? hold", "lord"),
                ("{\"lord\": \"lord_muz\", \"do\": \"hold\", \"why\": [\"a\", \"b\"]}", "lord_muz hold", "why"),
                ("{\"lord\": \"lord_muz\", \"do\": \"hold\", \"why\": {\"first\": \"a\"}}", "lord_muz hold", "why"),
                ("{\"lord\": \"lord_muz\", \"do\": \"hold\", \"poke\": \"the last one\"}", "lord_muz hold", "poke"),
                ("{\"lord\": \"lord_muz\", \"do\": \"hold\", \"poke\": 1.5}", "lord_muz hold", "poke"),
                ("{\"lord\": \"lord_muz\", \"do\": \"hold\", \"poke\": [1]}", "lord_muz hold", "poke"),
                ("{\"lord\": \"lord_muz\", \"do\": \"hold\", \"poke\": {\"n\": 1}}", "lord_muz hold", "poke"),
                ("{\"lord\": \"lord_muz\", \"do\": \"goto\", \"at\": {\"id\": \"castle_two\"}}", "lord_muz goto", "at"),
                ("{\"lord\": \"lord_muz\", \"do\": \"goto\", \"place\": {\"id\": \"castle_two\"}}", "lord_muz goto", "place"),
                ("{\"lord\": \"lord_muz\", \"do\": \"follow\", \"target\": {\"id\": \"lord_bolg\"}}", "lord_muz follow", "target"),
                ("{\"lord\": \"lord_muz\", \"do\": \"gather\", \"at\": \"castle_two\", \"lords\": [\"lord_bolg\", {\"id\": \"lord_azog\"}]}", "lord_muz gather", "lords"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"places\": [{\"id\": \"village_orc\"}, \"castle_two\"]}", "lord_muz recruit", "places"),
                ("{\"lord\": \"lord_muz\", \"do\": \"goto\", \"at\": [{\"id\": \"castle_two\"}]}", "lord_muz goto", "at"),
                ("{\"lord\": \"lord_muz\", \"do\": \"goto\", \"at\": [[\"castle_two\"], \"castle_orc\"]}", "lord_muz goto", "at"),
                ("{\"lord\": \"lord_muz\", \"do\": \"goto\", \"place\": [{\"id\": \"castle_two\"}]}", "lord_muz goto", "place"),
                ("{\"lord\": \"lord_muz\", \"do\": \"follow\", \"target\": [{\"id\": \"lord_bolg\"}, \"lord_azog\"]}", "lord_muz follow", "target"),
                ("{\"lord\": \"lord_muz\", \"do\": \"gather\", \"at\": \"castle_two\", \"lords\": 2}", "lord_muz gather", "lords"),
                ("{\"lord\": \"lord_muz\", \"do\": \"gather\", \"at\": \"castle_two\", \"lords\": {\"first\": \"lord_bolg\"}}", "lord_muz gather", "lords"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"places\": 3}", "lord_muz recruit", "places"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"places\": {\"first\": \"castle_two\"}}", "lord_muz recruit", "places"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"at\": \"castle_two\", \"settings\": \"until full\"}", "lord_muz recruit", "settings"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"at\": \"castle_two\", \"settings\": 5}", "lord_muz recruit", "settings"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"at\": \"castle_two\", \"settings\": [{\"hours\": 5}]}", "lord_muz recruit", "settings"),
                ("{\"lord\": \"lord_muz\", \"do\": \"gather\", \"at\": \"castle_two\", \"lords\": [\"lord_bolg\", [\"lord_azog\"]]}", "lord_muz gather", "lords"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"places\": [[\"castle_two\"]]}", "lord_muz recruit", "places"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"at\": \"castle_two\", \"settings\": {\"max_days\": \"a few\"}}", "lord_muz recruit", "settings|max_days"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"at\": \"castle_two\", \"settings\": {\"max_days\": [5]}}", "lord_muz recruit", "settings|max_days"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"at\": \"castle_two\", \"settings\": {\"pace\": {\"a\": 1}}}", "lord_muz recruit", "settings|pace"),
                ("{\"lord\": \"lord_muz\", \"do\": \"patrol\", \"at\": \"castle_two\", \"radius\": \"wide\"}", "lord_muz patrol", "radius"),
                ("{\"lord\": \"lord_muz\", \"do\": \"patrol\", \"at\": \"castle_two\", \"radius\": [20]}", "lord_muz patrol", "radius"),
                ("{\"lord\": \"lord_muz\", \"do\": \"gift\", \"target\": \"lord_bolg\", \"amount\": \"3,000\"}", "lord_muz gift", "amount"),
                ("{\"lord\": \"lord_muz\", \"do\": \"gift\", \"target\": \"lord_bolg\", \"amount\": {\"gold\": 3000}}", "lord_muz gift", "amount"),
                ("{\"lord\": \"lord_muz\", \"do\": \"patrol\", \"at\": \"castle_two\", \"radius\": true}", "lord_muz patrol", "radius"),
                ("{\"lord\": \"lord_muz\", \"do\": \"watch\", \"at\": \"castle_two\", \"also_lords\": false}", "lord_muz watch", "also_lords"),
                ("{\"lord\": \"lord_muz\", \"do\": \"recruit\", \"at\": \"castle_two\", \"settings\": {\"max_days\": true}}", "lord_muz recruit", "settings|max_days"),
                ("{\"lord\": \"lord_muz\", \"do\": \"gift\", \"target\": \"lord_bolg\", \"amount\": 3000, \"keep\": \"some\"}", "lord_muz gift", "keep"),
                ("{\"lord\": \"lord_muz\", \"do\": \"wages\", \"cap\": \"as little as can be\"}", "lord_muz wages", "cap"),
                ("{\"lord\": \"lord_muz\", \"do\": \"boost\", \"cohesion\": [10]}", "lord_muz boost", "cohesion"),
                ("{\"lord\": \"lord_muz\", \"do\": \"adjust\", \"radius\": \"wide\"}", "lord_muz adjust", "radius")
            };

            public void Run()
            {
                string keptMode = Settings.Agent;
                try
                {
                    Stage("live");
                    Sound();
                    Alone();
                    NotBroken();
                    PutStraight();
                    Next();
                    AfterAdjust();
                    OwnOrders();
                    Others();
                    WithoutTheList();
                    Acts();
                    Letters();
                    AnyKind();
                    Whole();
                    BreaksOff();
                    OnceOnly();
                    Stage("shadow");
                    Shadow();
                }
                finally
                {
                    Hook(null);
                    Empty();
                    Settings.Agent = keptMode;
                }
            }

            // a sound answer goes through exactly as before the change: these shapes are the old code's own
            private void Sound()
            {
                Took t = Give("[" + Own + ", {\"lord\": \"lord_muz\", \"do\": \"gather\", \"at\": \"castle_two\", \"lords\": [\"lord_bolg\", \"lord_azog\"], \"places\": [\"castle_orc\", \"Orc Keep\"], \"wait_hours\": 36, \"settings\": {\"caution\": 1.5}, \"why\": \"to meet them\", "
                              + "\"then\": {\"do\": \"goto\", \"at\": \"castle_orc\", \"then\": {\"do\": \"hold\", \"hours\": 6}}}, {\"lord\": \"lord_azog\", \"do\": \"follow\", \"target\": \"lord_bolg\", \"poke\": 3}]");
                string[] should =
                {
                    "1; lord_bolg; hold; target ; at ; why ; lords ; places ; settings ; then -",
                    "2; lord_muz; gather; target ; at castle_two; why to meet them; lords lord_bolg,lord_azog; places castle_orc,Orc Keep; settings caution=1.5,wait_hours=36; then {\"do\":\"goto\",\"at\":\"castle_orc\",\"then\":{\"do\":\"hold\",\"hours\":6}}",
                    "3; lord_azog; follow; target lord_bolg; at ; why ; lords ; places ; settings ; then -"
                };
                Check(t.Orders.Select(Shape).SequenceEqual(should), "orders.read-alone: a sound answer's orders go to the game as they are written, in their order: " + string.Join(" // ", t.Orders.Select(Shape)));
                Check(t.No.Length == 0 && t.Alarms == 0 && !t.Lies && t.Done, "orders.read-alone: of a sound answer nothing is refused, no alarm is given, and its file lies in done: " + t);

                t = Give("[" + Own + "]", Rest());
                Check(t.Orders.Count == 1 && t.Acts.Count == 1 && t.Letters == 1 && t.No.Length == 0 && t.Said.Any(l => l.Contains("letter 1 (to dg): SENT")) && t.Said.Any(l => l.Contains(" tool 1 (")) && t.Said.Any(l => l.Contains(" watch 1 (")),
                      "orders.read-alone: a sound answer's order, letter, act, tool and watch are all taken: " + t);

                string own = Tool(), name = Regex.Match(own, "sweep_[0-9]+").Value;
                t = Give("[{\"lord\": \"lord_bolg\", \"do\": \"" + name + "\", \"at\": \"castle_two\", \"radius\": 30}]", "\"tools\": [" + own + "]");
                Check(t.Orders.Count == 1 && t.Orders[0].Tool != null && t.Orders[0].Settings.TryGetValue("radius", out double r) && r == 30 && t.No.Length == 0, "orders.read-alone: an order naming a tool of the agent's own keeps the number at its top, as before: " + t);

                // the forms that were always taken: one order that is itself the answer, one watch without its list, a bare list of orders
                t = GiveWhole("{\"poke\": #N, \"lord\": \"lord_bolg\", \"do\": \"goto\", \"at\": \"castle_two\"}");
                Check(t.Orders.Count == 1 && t.Orders[0].At == "castle_two" && t.No.Length == 0 && t.Done, "orders.read-alone: an answer that is itself one order is taken, as before: " + t);
                t = Give("[]", "\"watch\": " + Watch());
                Check(t.Orders.Count == 0 && t.No.Length == 0 && t.Said.Any(l => l.Contains(" watch 1 (")), "orders.read-alone: one watch without the list is taken, as before: " + t);
                t = GiveWhole("[" + Own + ", " + Last + "]");
                Check(t.Orders.Count == 2 && t.No.Length == 0 && t.Done, "orders.read-alone: a bare list of orders is taken, as before: " + t);

                // younger than 300 ms: it waits for a later look, and is then taken once
                int n = Wake("orcs");
                string file = "poke-" + n + ".json";
                string path = Put("orcs", file, Body(n, "[" + Own + "]"), 0);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(5));   // written this very moment, however slow the test's machine is
                t = Look("orcs", n, file);
                bool waited = t.Lies && t.Orders.Count == 0 && t.Said.Length == 0;
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(-1));
                t = Look("orcs", n, file, 3);
                Check(waited && t.Orders.Count == 1 && t.Done && !t.Lies, "contract: an answer still being written waits for a later look and is then taken once: " + t);

                // the writer still has it in hand
                n = Wake("orcs");
                file = "poke-" + n + ".json";
                path = Put("orcs", file, Body(n, "[" + Own + "]"));
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) t = Look("orcs", n, file);
                waited = t.Lies && t.Orders.Count == 0;
                t = Look("orcs", n, file, 3);
                Check(waited && t.Orders.Count == 1 && t.Done && !t.Lies, "orders.read-alone: an answer that can't be opened at a look, its writer still having it, is taken once at a later one, as before: " + t);
            }

            // letter, act, tool and watch, all sound; the tool and the watch have names of their own each time
            private string Rest() => "\"letters\": [" + Letter() + "], \"diplomacy\": [" + Act + "], \"tools\": [" + Tool() + "], \"watch\": [" + Watch() + "]";
            private int _named;
            private string Letter() => "{\"to\": \"dg\", \"text\": \"Ride with me, " + ++_named + ".\"}";
            private const string Act = "{\"act\": \"hire_mercenary\", \"clan\": \"clan_hill\"}";
            private string Tool() => "{\"name\": \"sweep_" + ++_named + "\", \"keep\": false, \"definition\": {\"about\": \"patrols around its holding\", \"takes\": {\"at\": \"own_fort: the holding\"}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"patrol at\"}}}}";
            private static string Watch() => "{\"name\": \"broken_watch\", \"check_every\": 12}";

            // orders.unreadable, orders.read-alone: each kind of broken order, first, between and last among sound ones
            private void Alone()
            {
                foreach ((string json, string who, string field) in Unreadable)
                {
                    for (int place = 1; place <= 3; place++)
                    {
                        var list = new List<string> { Own, Last };
                        list.Insert(place - 1, json);
                        Took t = Give("[" + string.Join(", ", list) + "]");
                        string where = "[" + json + " in place " + place + " of 3]";
                        int first = place == 1 ? 2 : 1, second = place == 3 ? 2 : 3;
                        Check(t.Orders.Count == 2 && t.Orders[0].Index == first && t.Orders[0].Lord == "lord_bolg" && t.Orders[1].Index == second && t.Orders[1].Lord == "lord_azog" && t.Orders[1].Why == "stay"
                              && t.Orders.All(o => o.Siblings == null || o.Siblings.All(x => x != null)),
                              "orders.read-alone: the sound orders beside a broken one are carried out, each under its own number " + where + ": " + t);
                        Match m = Told(t, place);
                        Check(m != null && m.Groups["who"].Value == who && (field == null ? Regex.IsMatch(m.Groups["why"].Value, @"\b" + place + @"(st|nd|rd|th)?\b") : Names(m.Groups["why"].Value, field)),
                              "orders.unreadable: refused, with its place, (" + who + ") and " + (field == null ? "a reason that names its place" : "the field \"" + field + "\"") + " " + where + ": " + t);
                        Check(t.No.Length == 1 && t.Alarms == 0 && t.Done && !t.Lies, "orders.read-alone: told of once, without an alarm, and the answer is done with " + where + ": " + t);
                    }
                }
                // several at once, and nothing but broken ones
                Took all = Give("[" + string.Join(", ", Unreadable.Select(u => u.json)) + ", " + Own + "]");
                int told = Enumerable.Range(1, Unreadable.Length).Count(i => Told(all, i) != null);
                Check(all.Orders.Count == 1 && all.Orders[0].Index == Unreadable.Length + 1 && told == Unreadable.Length && all.No.Length == told, "orders.read-alone: of " + Unreadable.Length + " broken orders each is told of by itself (" + told + "), and the one sound order behind them goes: " + all.Went);
                all = Give("[" + string.Join(", ", Unreadable.Select(u => u.json)) + "]", Rest());
                Check(all.Orders.Count == 0 && all.No.Length == Unreadable.Length && all.Letters == 1 && all.Acts.Count == 1 && all.Done && all.Alarms == 0, "orders.read-alone: with every order broken the letter and the act still go: letters " + all.Letters + ", acts " + all.Acts.Count + ", refused " + all.No.Length);
                Took after = Give("[" + Own + "]");
                Check(after.Orders.Count == 1 && after.No.Length == 0, "orders.read-alone: the realm's next answer is read as usual: " + after);
                // broken itself and with a broken next order: it isn't carried out
                Took both = Give("[{\"lord\": \"lord_muz\", \"do\": [\"hold\"], \"then\": [1]}, " + Last + "]");
                Check(both.Orders.Count == 1 && both.Orders[0].Index == 2 && Told(both, 1) != null, "orders.unreadable: an order broken in itself and in its next one is refused: " + both);
            }

            // the contract's "Not broken"
            private void NotBroken()
            {
                foreach (string empty in new[] { "{}", "[]", "\"\"", "null" })
                {
                    Took t = Give("[{\"lord\": \"lord_bolg\", \"do\": \"hold\", \"then\": " + empty + "}, " + Last + "]");
                    Check(t.Orders.Count == 2 && None(t.Orders[0].Then) && t.No.Length == 0, "contract: an empty then is none, and nothing is refused [then " + empty + "]: " + t);
                    t = Give("[{\"lord\": \"lord_bolg\", \"do\": \"hold\", \"then\": {\"do\": \"goto\", \"at\": \"castle_two\", \"then\": " + empty + "}}]");
                    Check(t.Orders.Count == 1 && (string)t.Orders[0].Then?["do"] == "goto" && t.No.Length == 0, "contract: an empty then at a next order's end is none [then " + empty + "]: " + t);
                }
                Took at = Give("[{\"lord\": \"lord_bolg\", \"do\": \"goto\", \"at\": [\"castle_two\", \"castle_orc\"]}, {\"lord\": \"lord_azog\", \"do\": \"follow\", \"target\": [\"lord_bolg\", \"lord_muz\"]}]");
                Check(at.Orders.Count == 2 && at.Orders[0].At == "castle_two" && at.Orders[1].Target == "lord_bolg" && at.No.Length == 0, "contract: of a list in at or target the first counts: at " + at.Orders.FirstOrDefault()?.At + ", target " + at.Orders.LastOrDefault()?.Target + "; " + at);
                at = Give("[{\"lord\": \"lord_bolg\", \"do\": \"goto\", \"place\": [\"castle_two\", \"castle_orc\"]}]");
                Check(at.Orders.Count == 1 && at.Orders[0].At == "castle_two" && at.No.Length == 0, "contract: and of a list in place: at " + at.Orders.FirstOrDefault()?.At + "; " + at);
                Took quoted = GiveWhole("{\"poke\": \"#N\", \"orders\": [" + Own + "]}");
                Check(quoted.Orders.Count == 1 && quoted.Orders[0].Poke == quoted.N && quoted.No.Length == 0, "contract: an answer whose own poke is that number in quotes is read as before: " + quoted.Orders.FirstOrDefault()?.Poke + " for " + quoted.N);
                foreach (string word in new[] { "order", "verb" })
                {
                    Took t = Give("[{\"lord\": \"lord_bolg\", \"" + word + "\": \"hold\"}]");
                    Check(t.Orders.Count == 1 && t.Orders[0].Do == "hold" && t.No.Length == 0, "contract: do may be written as " + word + ": " + t);
                }
                Took one = Give(Own);
                Check(one.Orders.Count == 1 && one.Orders[0].Lord == "lord_bolg" && one.Orders[0].Index == 1 && one.No.Length == 0, "contract: one order without the list is taken: " + one);
                one = Give("{\"lord\": \"lord_bolg\", \"do\": [\"hold\"]}");
                Check(one.Orders.Count == 0 && Told(one, 1) != null && one.Done, "orders.unreadable: one broken order without the list is refused as order 1: " + one);
                // the answer's own poke, kind or call of the wrong kind counts as not given
                foreach (string key in new[] { "poke", "kind", "call" })
                {
                    string With(string value) => "{" + string.Join(", ", new[] { "poke", "kind", "call" }.Select(k => k == key ? value == null ? null : "\"" + k + "\": " + value : k == "poke" ? "\"poke\": #N" : null).Where(x => x != null)
                                                                      .Concat(new[] { "\"orders\": [" + Own + ", " + Last + "]", "\"letters\": [" + Letter() + "]" })) + "}";
                    string Plain(Took t) => t.Went + " (poke " + string.Join(",", t.Orders.Select(o => o.Poke == t.N ? "N" : o.Poke.ToString())) + "); letters " + t.Letters + "; refused " + t.No.Length + "; alarms " + t.Alarms + "; done " + t.Done;
                    string without = Plain(GiveWhole(With(null)));
                    foreach (string value in new[] { "[]", "[1, 2]", "{}", "{\"n\": 4}" }.Concat(key == "poke" ? new[] { "\"the last\"", "1.5" } : new string[0]))
                    {
                        string has = Plain(GiveWhole(With(value)));
                        Check(has == without && has.StartsWith("1 lord_bolg hold, 2 lord_azog hold", StringComparison.Ordinal), "contract: an answer whose own " + key + " is " + value + " is read as if it gave none: " + has + " / without: " + without);
                    }
                }
            }

            // the contract: the game gets an order that isn't broken put straight, its name under do, one word in at, numbers as numbers; and each link of its chain
            private void PutStraight()
            {
                Took t = Give("[{\"lord\": \"lord_bolg\", \"order\": \"gather\", \"place\": [\"castle_two\", \"castle_orc\"], \"lords\": \"lord_azog\", \"places\": \"castle_orc\", \"wait_hours\": \"36\", \"settings\": {\"caution\": \"1.5\"}, \"poke\": \"3\"}]");
                string shape = t.Orders.Count == 1 ? Shape(t.Orders[0]) : "none";
                Check(shape == "1; lord_bolg; gather; target ; at castle_two; why ; lords lord_azog; places castle_orc; settings caution=1.5,wait_hours=36; then -" && t.No.Length == 0, "contract: the name under order, the first of a list in place, one word in lords and in places and numbers in quotes all count: " + shape + "; " + t);
                t = Give("[{\"lord\": \"lord_bolg\", \"do\": \"hold\", \"then\": {\"order\": \"patrol\", \"at\": [\"castle_two\", \"castle_orc\"], \"radius\": \"6\", \"then\": {\"verb\": \"follow\", \"target\": [\"lord_azog\"], \"settings\": {\"caution\": \"1.5\"}, "
                         + "\"then\": {\"do\": \"goto\", \"place\": [\"castle_orc\"]}}}}]");
                JObject one = t.Orders.FirstOrDefault()?.Then, two = one?["then"] as JObject, three = two?["then"] as JObject;
                bool Empty(JToken x) => x == null || x.Type == JTokenType.Null;
                bool Word(JToken x, string w) => x?.Type == JTokenType.String && (string)x == w;
                bool Number(JToken x, double n) => (x?.Type == JTokenType.Integer || x?.Type == JTokenType.Float) && Math.Abs((double)x - n) < 1e-9;
                string got = one?.ToString(Formatting.None) ?? "none";
                Check(t.No.Length == 0 && Word(one?["do"], "patrol") && Word(two?["do"], "follow") && Word(three?["do"], "goto"), "contract: in each link of a chain the name stands under do: " + got);
                Check(Word(one?["at"], "castle_two") && Word(two?["target"], "lord_azog") && Word(three?["at"] ?? three?["place"], "castle_orc"), "contract: in each link of a chain one word stands in at and target, the list's first: " + got);
                Check(Number(one?["radius"], 6) && Number(two?["settings"]?["caution"], 1.5), "contract: in each link of a chain a number in quotes is that number: " + got);
                // a place beside an empty at, an empty text for a number, and remarks
                t = Give("[{\"lord\": \"lord_bolg\", \"do\": \"patrol\", \"at\": \"castle_two\", \"radius\": \"\"}, {\"lord\": \"lord_muz\", \"do\": \"patrol\", \"at\": \"castle_two\", \"settings\": {\"radius\": \"\"}}, "
                         + "{\"lord\": \"lord_azog\", \"do\": \"hold\", \"then\": {\"do\": \"patrol\", \"at\": \"castle_two\", \"radius\": \"\"}}]");
                Check(t.Orders.Count == 3 && t.Orders.All(o => o.Settings.Count == 0) && (string)t.Orders[2].Then?["do"] == "patrol" && t.No.Length == 0, "contract: an empty text is no number and no fault, in a next order too: " + t);
                t = Give("[{\"lord\": \"lord_bolg\", \"do\": \"goto\", \"at\": null, \"place\": \"castle_two\"}, {\"lord\": \"lord_azog\", \"do\": \"hold\", \"then\": {\"do\": \"goto\", \"at\": null, \"place\": [\"castle_two\"]}}]");
                one = t.Orders.LastOrDefault()?.Then;
                Check(t.Orders.Count == 2 && t.Orders[0].At == "castle_two" && t.No.Length == 0 && (Word(one?["at"], "castle_two") || Empty(one?["at"]) && Word(one?["place"], "castle_two")), "contract: a place counts beside an at that is null, in a next order too: at " + t.Orders.FirstOrDefault()?.At + ", then " + one?.ToString(Formatting.None));
                const string Remarks = "\"comment\": [\"a\", 1], \"note\": {\"x\": [2]}, \"remark\": \"3,000\", \"radius_why\": \"wide\"";
                t = Give("[{\"lord\": \"lord_bolg\", \"do\": \"goto\", \"at\": \"castle_two\", " + Remarks + "}, {\"lord\": \"lord_azog\", \"do\": \"hold\", \"radius\": \"wide\", \"then\": {\"do\": \"goto\", \"at\": \"castle_two\", " + Remarks + "}}]");
                Check(t.Orders.Count == 2 && t.No.Length == 0 && t.Orders[1].Then != null && t.Orders.All(o => o.Settings.Count == 0), "contract: whatever else stands at the top of an order is a remark and stays unread, a number of another order's too: " + t);

                // the same in a review's answer and in the answer to the lords question, whose files have names of their own
                foreach (string kind in new[] { "council", "lords" })
                {
                    int n = Wake("orcs");
                    string file = "poke-" + n + "-" + kind + "-120000.json";
                    Put("orcs", file, "{\"poke\": " + n + (kind == "council" ? ", \"kind\": \"council\"" : "") + ", \"orders\": [{\"lord\": \"lord_bolg\", \"do\": \"hold\", \"then\": {\"order\": \"patrol\", \"at\": [\"castle_two\"], \"radius\": \"6\"}}, "
                                      + "{\"lord\": \"lord_muz\", \"do\": [\"hold\"]}, {\"lord\": \"lord_azog\", \"do\": \"hold\", \"then\": [{\"do\": \"goto\", \"at\": \"castle_two\"}]}]}");
                    t = Look("orcs", n, file);
                    one = t.Orders.FirstOrDefault()?.Then;
                    Check(t.Orders.Count == 2 && Word(one?["do"], "patrol") && Word(one?["at"], "castle_two") && Number(one?["radius"], 6) && None(t.Orders[1].Then) && Told(t, 2) != null && ToldNext(t) != null && t.No.Length == 2 && t.Done && t.Alarms == 0,
                          "orders.read-alone: an answer in " + file.Replace(n.ToString(), "N") + " is read by the same rules: then " + one?.ToString(Formatting.None) + "; " + t);
                }
            }

            // the contract: after adjust, which takes no next order, any next one is left out and told the same way
            private void AfterAdjust()
            {
                foreach (string name in new[] { "\"do\": \"adjust\"", "\"order\": \"adjust\"", "\"do\": \" Adjust \"" })
                {
                    Took t = Give("[{\"lord\": \"lord_bolg\", " + name + ", \"settings\": {\"radius\": 12}, \"then\": {\"do\": \"goto\", \"at\": \"castle_two\"}}, " + Last + "]");
                    Check(t.Orders.Count == 2 && None(t.Orders[0].Then) && t.No.Length == 1 && ToldNext(t)?.Groups["who"].Value == "lord_bolg goto", "orders.next-at-once: a next order after adjust is left out, the adjust itself goes, and the agent is told [" + name + "]: " + t);
                }
                Took deep = Give("[{\"lord\": \"lord_bolg\", \"do\": \"hold\", \"then\": {\"do\": \"adjust\", \"settings\": {\"radius\": 12}, \"then\": {\"do\": \"goto\", \"at\": \"castle_two\"}}}]");
                Check(deep.Orders.Count == 1 && (string)deep.Orders[0].Then?["do"] == "adjust" && None(deep.Orders[0].Then["then"] as JObject) && deep.No.Length == 1 && ToldNext(deep) != null, "orders.next-at-once: so it is when the adjust is a next order itself: " + deep.Orders.FirstOrDefault()?.Then?.ToString(Formatting.None) + "; " + deep);
                Took empty = Give("[{\"lord\": \"lord_bolg\", \"do\": \"adjust\", \"settings\": {\"radius\": 12}, \"then\": {}}]");
                Check(empty.Orders.Count == 1 && empty.No.Length == 0, "orders.next-at-once: an empty next order after adjust is none, and nothing is told: " + empty);
            }

            // the contract: at the top of an order counts, too, what the agent's own order has a number for, also of one it writes in the same answer
            private void OwnOrders()
            {
                string Own_(string name, bool keep) => "{\"name\": \"" + name + "\", \"keep\": " + (keep ? "true" : "false") + ", \"definition\": {\"about\": \"patrols around its holding\", \"takes\": {\"at\": \"own_fort: the holding\"}, \"settings\": {\"reach\": [15, 3, 40, \"how far it goes\"]}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"patrol at\"}}}}";
                Took kept = Give("[]", "\"tools\": [" + Own_("reacher", true) + "]");
                Check(kept.No.Length == 0 && kept.Said.Any(l => l.Contains(" tool 1 (reacher)")), "contract: the stage: an order of the agent's own with a number is kept: " + kept);
                foreach (bool same in new[] { false, true })
                {
                    string name = same ? "reacher_now" : "reacher", tools = same ? "\"tools\": [" + Own_(name, false) + "]" : null, where = same ? "written in the same answer" : "kept in its library";
                    string Order(string lord, string reach) => "{\"lord\": \"" + lord + "\", \"do\": \"" + name + "\", \"at\": \"castle_two\", " + reach + "}";
                    foreach (string wrong in new[] { "\"far\"", "[20]", "{\"a\": 1}", "true", "\"2,000\"" })
                    {
                        Took t = Give("[" + Own + ", " + Order("lord_muz", "\"reach\": " + wrong) + ", " + Last + "]", tools);
                        Match m = Told(t, 2);
                        Check(t.Orders.Count == 2 && t.Orders[0].Index == 1 && t.Orders[1].Index == 3 && m != null && m.Groups["who"].Value == "lord_muz " + name && Names(m.Groups["why"].Value, "reach") && t.No.Length == 1, "contract: a number of the agent's own order, " + where + ", that is no number refuses that order alone [reach " + wrong + "]: " + t);
                    }
                    Took good = Give("[" + Order("lord_muz", "\"reach\": \"20\", \"comment\": \"far\"") + "]", tools);
                    Check(good.Orders.Count == 1 && good.Orders[0].Tool != null && good.Orders[0].Settings.TryGetValue("reach", out double r) && r == 20 && good.No.Length == 0, "contract: that number in quotes counts, and a remark beside it doesn't matter, " + where + ": " + good);
                    Took next = Give("[{\"lord\": \"lord_bolg\", \"do\": \"hold\", \"then\": " + Order("lord_bolg", "\"reach\": \"far\"") + "}]", tools);
                    Check(next.Orders.Count == 1 && None(next.Orders[0].Then) && ToldNext(next) != null && next.No.Length == 1, "contract: and so in a next order, " + where + ": " + next);
                }
            }

            // the contract: orders, tools, diplomacy, letters or watch holding one without the list
            private void WithoutTheList()
            {
                Took t = Give(Own, "\"letters\": " + Letter() + ", \"diplomacy\": " + Act + ", \"tools\": " + Tool() + ", \"watch\": " + Watch());
                Check(t.Orders.Count == 1 && t.Letters == 1 && t.Acts.Count == 1 && t.Said.Any(l => l.Contains(" tool 1 (") && !l.Contains("REFUSED")) && t.Said.Any(l => l.Contains(" watch 1 (") && !l.Contains("REFUSED")) && t.No.Length == 0,
                      "contract: one order, letter, act, tool and watch, each without its list, are all taken: " + t);
            }

            // the contract: an act with something of the wrong kind in it
            private void Acts()
            {
                const string Peace = "\"act\": \"propose_peace\", \"with\": \"dale\"";
                foreach (string broken in new[] { "{\"act\": \"propose_peace\", \"with\": [\"dale\"]}", "{\"act\": \"propose_peace\", \"with\": {\"id\": \"dale\"}}", "{" + Peace + ", \"why\": [\"a\"]}", "{\"act\": \"vote\", \"vote\": [\"v3\"], \"option\": \"no\"}",
                                                 "{\"act\": \"vote\", \"vote\": \"v3\", \"option\": {\"a\": 1}}", "{\"act\": \"hire_mercenary\", \"clan\": [\"clan_hill\"]}",
                                                 "{" + Peace + ", \"tribute\": \"much\"}", "{" + Peace + ", \"days\": \"ten\"}", "{" + Peace + ", \"tribute\": 99999999999}", "{" + Peace + ", \"days\": 1e300}", "{" + Peace + ", \"tribute\": \"99999999999\"}" })
                {
                    Took t = Give("[" + Own + "]", "\"diplomacy\": [" + Act + ", " + broken + ", " + Act + "], \"letters\": [" + Letter() + "]");
                    Check(t.Acts.Count == 2 && t.Acts.All(a => a.Act == "hire_mercenary") && t.Orders.Count == 1 && t.Letters == 1 && t.No.Length == 1 && t.No[0].Contains(" diplomacy 2 ") && t.Alarms == 0 && t.Done,
                          "orders.read-alone: an act with something of the wrong kind in it is refused by itself, the acts beside it, the letter and the order go [" + broken + "]: " + t);
                }
                Took plain = Give("[]", "\"diplomacy\": [{" + Peace + ", \"tribute\": 200, \"days\": 10}]"), quoted = Give("[]", "\"diplomacy\": [{" + Peace + ", \"tribute\": \"200\", \"days\": \"10\"}]");
                string Says(Took t) => t.Acts.Count == 1 ? "goes with tribute " + t.Acts[0].Tribute + ", days " + t.Acts[0].Days : "refused: " + string.Join(" | ", t.No.Select(l => l.Substring(l.IndexOf("REFUSED", StringComparison.Ordinal))));
                Check(Says(plain) == Says(quoted), "contract: a tribute and days that are numbers in quotes count as those numbers: " + Says(quoted) + " / as numbers: " + Says(plain));
            }

            // the contract: a letter that is refused leaves nothing behind, no joint plan either
            private void Letters()
            {
                const string Plan = "\"plan\": {\"what\": \"siege\", \"where\": \"Lasgalor\", \"when\": \"Summer 12\", \"parts\": {\"orcs\": \"the north\", \"dg\": \"the south\"}}";
                int plans = Allies.AllPlans().Count;
                Took t = Give("[]", "\"letters\": [{\"to\": \"dg\", \"text\": \"Strike with me.\", " + Plan + "}]");
                Check(t.Letters == 1 && Allies.AllPlans().Count == plans + 1, "contract: a sound letter with a joint plan leaves the letter and the plan: " + t);
                foreach (string letter in new[] { "{\"to\": \"dg\", \"text\": {\"a\": 1}, " + Plan + "}", "{\"to\": \"dg\", \"text\": [\"Strike.\"], " + Plan + "}", "{\"to\": [\"dg\"], \"text\": \"Strike.\", " + Plan + "}", "{\"to\": \"nobody\", \"text\": \"Strike.\", " + Plan + "}",
                                                 "{\"to\": \"dg\", " + Plan + "}", "{\"to\": \"dg\", \"text\": \"\", " + Plan + "}",
                                                 "{\"to\": \"dg\", \"text\": \"Strike.\", " + Plan.Replace("\"siege\"", "[\"siege\"]") + "}", "{\"to\": \"dg\", \"text\": \"Strike.\", " + Plan.Replace("\"Lasgalor\"", "{\"a\": 1}") + "}", "{\"to\": \"dg\", \"text\": \"Strike.\", " + Plan.Replace("\"Summer 12\"", "[12]") + "}",
                                                 "{\"to\": \"dg\", \"text\": \"Strike.\", " + Plan.Replace("\"the north\"", "{\"a\": 1}") + "}", "{\"to\": \"dg\", \"text\": \"Strike.\", " + Plan + ", \"state\": [\"agreed\"]}", "{\"to\": \"dg\", \"text\": \"Strike.\", " + Plan + ", \"plan_id\": {\"a\": 1}}",
                                                 "{\"to\": \"dg\", \"text\": \"Strike.\", \"plan\": \"siege\"}", "{\"to\": \"dg\", \"text\": \"Strike.\", \"plan\": [1]}" })
                {
                    plans = Allies.AllPlans().Count;
                    t = Give("[" + Own + "]", "\"letters\": [" + letter + ", " + Letter() + "]");
                    int more = Allies.AllPlans().Count - plans, no = t.No.Count(l => l.Contains(" letter 1 "));
                    Check(t.Orders.Count == 1 && t.Threw == null && t.Alarms == 0 && t.Done && (no == 1 ? t.Letters == 1 && more == 0 : no == 0 && t.Letters == 2), "contract: a letter that is refused leaves nothing behind, no joint plan either, and the next one goes [" + letter + "]: " + (no == 1 ? "refused" : "sent") + ", " + more + " new plans; " + t);
                }
            }

            // orders.next-unreadable
            private void Next()
            {
                var cases = Unreadable.Select(u => (json: u.json, u.field)).ToList();
                cases.Remove(("null", null));   // an empty next order is none
                cases.Add(("[{\"do\": \"goto\", \"at\": \"castle_two\"}, {\"do\": \"hold\"}]", null));
                cases.Add(("{\"at\": \"castle_two\"}", "do"));
                cases.Add(("{\"do\": \"goto\", \"at\": {\"id\": \"castle_two\"}, \"then\": {\"do\": \"hold\"}}", "at"));
                foreach ((string json, string field) in cases)
                {
                    string whats = json[0] == '[' ? "a list" : json[0] == '"' ? "the word" : json[0] == '{' ? NameOf(json) ?? "an order" : null;
                    for (int link = 1; link <= 3; link++)
                    {
                        string then = json;
                        for (int k = 1; k < link; k++) then = "{\"do\": \"goto\", \"at\": \"castle_" + (k == link - 1 ? "two" : "orc") + "\", \"then\": " + then + "}";
                        Took t = Give("[{\"lord\": \"lord_bolg\", \"do\": \"hold\", \"then\": " + then + "}, " + Last + "]");
                        string where = "[next order " + link + ": " + json + "]";
                        bool own = t.Orders.Count == 2 && t.Orders[0].Index == 1 && t.Orders[0].Lord == "lord_bolg" && t.Orders[0].Do == "hold" && t.Orders[1].Lord == "lord_azog";
                        int stays = 0;
                        bool whole = true;
                        for (JObject l = own ? t.Orders[0].Then : null; !None(l); l = l["then"] as JObject)
                        {
                            stays++;
                            whole &= (string)l["do"] == "goto" && (string)l["at"] == (stays == 1 ? "castle_two" : "castle_orc") && (l["then"] == null || l["then"] is JObject || !l["then"].HasValues && string.IsNullOrEmpty((l["then"] as JValue)?.Value as string));
                        }
                        Check(own && stays == link - 1 && whole, "orders.next-unreadable: the lord's own order goes, with the " + (link - 1) + " next ones before the broken one and nothing after them " + where + ": then " + t.Orders.FirstOrDefault()?.Then?.ToString(Formatting.None) + "; " + t);
                        Match m = ToldNext(t);
                        string said = m?.Groups["who"].Value ?? "";
                        Check(m != null && (said.StartsWith("lord_bolg ", StringComparison.Ordinal) || json.Contains("\"lord\": [") || json.Contains("\"lord\": {")) && (whats == null || said.Contains(" " + whats)) && (field == null || Names(m.Groups["why"].Value, field)),
                              "orders.next-unreadable: the agent is told of " + (whats ?? "it") + (field == null ? "" : " and \"" + field + "\"") + " " + where + ": " + t);
                        Check(t.No.Length == 1 && t.Alarms == 0 && t.Done, "orders.next-unreadable: told of once, without an alarm " + where + ": " + t);
                    }
                }
                Took two = Give("[{\"lord\": \"lord_bolg\", \"do\": \"hold\", \"then\": \"goto\"}, {\"lord\": \"lord_azog\", \"do\": \"hold\", \"then\": [1]}]");
                Check(two.Orders.Count == 2 && two.Orders.All(o => None(o.Then)) && two.No.Length == 2 && two.No.Any(l => l.Contains("(lord_bolg ")) && two.No.Any(l => l.Contains("(lord_azog ")), "orders.next-unreadable: two broken next orders are told of each with its lord: " + two);
            }

            /// <summary>The name of the order in it, if that can be read.</summary>
            private static string NameOf(string json)
            {
                JObject o = JObject.Parse(json);
                JToken d = new[] { "do", "order", "verb" }.Select(k => o[k]).FirstOrDefault(x => x != null && x.Type != JTokenType.Null);
                return d?.Type == JTokenType.String && ((string)d).Length > 0 ? (string)d : null;
            }

            // orders.read-alone: letters, acts, tools and watches, each by itself
            private void Others()
            {
                foreach (string list in new[] { "letters", "diplomacy", "tools", "watch" })
                {
                    string label = list == "letters" ? "letter" : list == "tools" ? "tool" : list;
                    string Good() => list == "letters" ? Letter() : list == "tools" ? Tool() : list == "watch" ? Watch() : Act;
                    foreach (string broken in new[] { "\"a word\"", "7", "[1]", "null", "true" }.Concat(
                             list == "letters" ? new[] { "{\"to\": [\"dg\"], \"text\": {\"a\": 1}}", "{\"to\": {\"id\": \"dg\"}, \"text\": \"Ride.\"}" }
                             : list == "diplomacy" ? new[] { "{\"act\": [\"vote\"]}", "{\"act\": {\"a\": 1}, \"with\": [\"dale\"]}" }
                             : list == "tools" ? new[] { "{\"name\": [\"sweep\"], \"definition\": 4}", "{\"name\": \"sweep_x\", \"definition\": [1]}" }
                             : new[] { "{\"name\": [\"w\"]}", "{\"name\": {\"a\": 1}, \"when\": [1]}" }))
                    {
                        Took t = Give("[" + Own + "]", "\"" + list + "\": [" + Good() + ", " + broken + ", " + Good() + "]");
                        string where = "[" + list + ": " + broken + "]";
                        Match m = t.Said.Select(l => Regex.Match(l, @"poke #" + t.N + ", " + Regex.Escape(t.File) + " " + label + @" 2\b.*REFUSED\. (.+)$")).FirstOrDefault(x => x.Success);
                        Check(m != null && t.No.Length == 1, "orders.read-alone: a broken " + label + " is refused by itself, as " + label + " 2, and the agent told why " + where + ": " + t);
                        int taken = list == "letters" ? t.Letters : list == "diplomacy" ? t.Acts.Count : t.Said.Count(l => Regex.IsMatch(l, " " + label + @" [13] \(") && !l.Contains("REFUSED"));
                        Check(taken == 2 && t.Orders.Count == 1 && t.Alarms == 0 && t.Done && !t.Lies, "orders.read-alone: the two sound ones beside the broken " + label + " are taken, and the order (" + taken + " of 2) " + where + ": " + t);
                    }
                    // the whole list of the wrong kind: the rest of the answer goes on, and it isn't passed over in silence
                    foreach (string wrong in new[] { "\"a word\"", "7" })
                    {
                        string rest = string.Join(", ", new[] { "letters", "diplomacy" }.Where(k => k != list).Select(k => "\"" + k + "\": [" + (k == "letters" ? Letter() : Act) + "]"));
                        Took t = Give("[" + Own + "]", "\"" + list + "\": " + wrong + ", " + rest);
                        Check(t.Orders.Count == 1 && t.Letters == (list == "letters" ? 0 : 1) && t.Acts.Count == (list == "diplomacy" ? 0 : 1) && t.Alarms == 0 && t.Done, "orders.read-alone: with " + wrong + " in the place of the " + list + " all the rest is carried out: " + t);
                        Check(t.No.Length == 1, "orders.read-alone: and the agent is told that " + wrong + " in the place of the " + list + " can't be read: " + t);
                    }
                }
                foreach (string wrong in new[] { "\"hold\"", "7" })
                {
                    Took t = Give(wrong, "\"letters\": [" + Letter() + "], \"diplomacy\": [" + Act + "]");
                    Check(t.Orders.Count == 0 && t.Letters == 1 && t.Acts.Count == 1 && t.Alarms == 0 && t.Done && t.No.Length == 1, "orders.read-alone: with " + wrong + " in the place of the orders the letter and the act go, and the agent is told: " + t);
                }
            }

            // orders.read-alone, whatever is written: every field of an order with every kind of thing in it. The orders beside it go, and it either goes itself or is refused aloud
            private void AnyKind()
            {
                string[] keys = { "lord", "do", "order", "verb", "target", "at", "place", "why", "lords", "places", "settings", "then", "poke", "radius", "caution", "tool_hash", "anything" };
                string[] kinds = { "null", "true", "0", "-1", "1.5", "99999999999999999999999", "1e300", "\"\"", "\" \"", "\"a word\"", "[]", "[null]", "[1, \"b\"]", "[[\"a\"]]", "[{\"a\": [1]}]", "{}", "{\"a\": 1}", "{\"a\": {\"b\": [null]}}" };
                foreach (string key in keys)
                {
                    var held = new List<string>();
                    var silent = new List<string>();
                    var twice = new List<string>();
                    foreach (string kind in kinds)
                    {
                        var o = new List<string>();
                        if (key != "lord") o.Add("\"lord\": \"lord_muz\"");
                        if (key != "do" && key != "order" && key != "verb") o.Add("\"do\": \"patrol\"");
                        if (key != "at" && key != "place") o.Add("\"at\": \"castle_two\"");
                        o.Add("\"" + key + "\": " + kind);
                        Took t = Give("[" + Own + ", {" + string.Join(", ", o) + "}, " + Last + "]");
                        if (t.Threw != null || t.Orders.All(x => x.Index != 1) || t.Orders.All(x => x.Index != 3) || t.Lies || !t.Done || t.Alarms != 0) held.Add(kind);
                        int went = t.Orders.Count(x => x.Index == 2), no = t.Said.Count(l => l.Contains(" order 2 (") && l.Contains("REFUSED"));
                        if (went + no == 0) silent.Add(kind);
                        if (went + no > 1) twice.Add(kind);
                    }
                    Check(held.Count == 0, "orders.read-alone: whatever \"" + key + "\" of an order holds, the orders beside it are carried out" + (held.Count == 0 ? "" : "; not with " + string.Join(", ", held)));
                    Check(silent.Count == 0 && twice.Count == 0, "orders.read-alone: and the order itself goes to the game or is refused, one of the two, whatever \"" + key + "\" holds" + (silent.Count == 0 ? "" : "; silent with " + string.Join(", ", silent)) + (twice.Count == 0 ? "" : "; both with " + string.Join(", ", twice)));
                }
            }

            // a file that is no answer at all: it may be half written, so it can be looked at some more times; in the end it is set aside, told of once, and the next one is read
            private void Whole()
            {
                foreach (string text in new[] { "", "no answer", "{\"poke\": #N, \"orders\": [", "[" + Own + "]", "\"hold\"", "7", "null", "{\"poke\": #N, \"orders\": [" + Own + "]} and more" })
                {
                    int n = Wake("orcs");
                    string file = "poke-" + n + ".json";
                    Put("orcs", file, text.Replace("#N", n.ToString()));
                    Took t = Look("orcs", n, file, 8);
                    if (t.Lies) { Thread.Sleep(3000); Took late = Look("orcs", n, file, 8); late.Said = t.Said.Concat(late.Said).ToArray(); late.Orders.AddRange(t.Orders); t = late; }
                    Check(!t.Lies && t.Threw == null && (t.Orders.Count == 1 || t.Orders.Count == 0 && t.Said.Count(l => l.Contains(file)) == 1), "orders.broken-answer: a file that is no answer is set aside in the end and told of once, or what it holds is carried out once [" + text + "]: " + t);
                    Took more = Look("orcs", n, file, 2);
                    Took next = Give("[" + Own + "]");
                    Check(more.Orders.Count == 0 && more.Said.Length == 0 && next.Orders.Count == 1 && next.No.Length == 0, "orders.broken-answer: it is not read again and the next answer is read as usual [" + text + "]: " + next);
                }
            }

            // ---------- an answer whose handling breaks off for any other reason ----------

            private static readonly MemberInfo Answering = (MemberInfo)typeof(AgentChannel).GetField("Answering", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                                                           ?? typeof(AgentChannel).GetProperty("Answering", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            private static void Hook(Action<string> a) { if (Answering is FieldInfo f) f.SetValue(null, a); else if (Answering is PropertyInfo p) p.SetValue(null, a); }

            private void BreaksOff()
            {
                Check(Answering != null, "contract: AgentChannel.Answering is there for the tests");
                if (Answering == null) return;

                // when it is called, and with what
                var calls = new List<string>();
                int lettersBefore = Allies.AllLetters().Count, lettersThen = -1, actsThen = -1, ordersThen = -1;
                Hook(path => { calls.Add(Path.GetFileName(path)); lettersThen = Allies.AllLetters().Count - lettersBefore; actsThen = Background.ToMain.OfAgents().OfType<DiploAct>().Count(); ordersThen = Background.ToMain.OfAgents().OfType<AgentChannel.AgentOrder>().Count(); });
                Took t = Give("[" + Own + "]", Rest());
                Check(calls.Count == 1 && calls[0] == t.File && lettersThen == 1 && actsThen == 1 && ordersThen == 0 && t.Orders.Count == 1, "contract: it is called once for an answer, with its path, after its letter and act and before its orders: " + string.Join(", ", calls) + "; letters " + lettersThen + ", acts " + actsThen + ", orders " + ordersThen);
                Hook(null);

                var reasons = new Exception[] { new InvalidOperationException("Broken on purpose."), new NullReferenceException(), new IOException("The disk is away."), new UnauthorizedAccessException(), new JsonReaderException("Odd."), new InvalidCastException(), new FormatException(), new KeyNotFoundException(), new OperationCanceledException(), new ThreadInterruptedException() };
                foreach (Exception reason in reasons)
                {
                    string what = "[" + reason.GetType().Name + "]";
                    int n = Wake("orcs"), later = Wake("orcs"), other = Wake("dg");
                    string file = "poke-" + n + ".json", laterFile = "poke-" + later + ".json", otherFile = "poke-" + other + ".json";
                    string bad = Put("orcs", file, Body(n, "[" + Own + ", " + Last + "]", Rest()), 1.2);
                    Put("orcs", laterFile, Body(later, "[" + Last + "]", "\"letters\": [" + Letter() + "]"), 0.9);
                    Put("dg", otherFile, Body(other, "[{\"lord\": \"lord_khamul\", \"do\": \"hold\"}]"), 0.6);
                    calls.Clear();
                    Hook(path => { calls.Add(Path.GetFileName(path)); if (Path.GetFileName(path) == file) throw reason; });
                    int dgBefore = Receipts("dg").Length;
                    Took first = Look("orcs", n, file);
                    Check(first.Threw == null, "orders.broken-answer: a look doesn't end over it " + what + ": " + first);
                    string[] ofBad = first.Said.Where(l => l.Contains("poke #" + n + ", " + file) && !Regex.IsMatch(l, " (letter|diplomacy|tool|watch) [0-9]")).ToArray();
                    Check(first.Orders.Count == 1 && first.Orders[0].Poke == later && first.Orders[0].Lord == "lord_azog", "orders.broken-answer: at that very look the realm's later answer is read, and none of the broken one's orders goes " + what + ": " + first);
                    Check(ofBad.Length == 1 && ofBad[0].Contains("REFUSED"), "orders.broken-answer: the agent is told, in one line " + what + ": " + string.Join(" | ", ofBad));
                    Check(!File.Exists(bad) && File.Exists(Path.Combine(_orcs, "orders", "done", file)), "orders.broken-answer: it is set aside after that one try " + what);
                    Check(first.Elsewhere.Count(o => o.Realm == "dg" && o.Lord == "lord_khamul") == 1 && File.Exists(Path.Combine(_dg, "orders", "done", otherFile)) && !Receipts("dg").Substring(dgBefore).Contains("REFUSED"), "orders.broken-answer: the other realm's answer is read at the same look, and that realm is told nothing of it " + what);
                    Check(first.Alarms == 1, "orders.broken-answer: one alarm " + what + ": " + first.Alarms);
                    Check(first.Letters == 2 && first.Acts.Count == 1, "orders.read-alone: its letter and act, handled before it broke off, stand, and so does the later answer's letter " + what + ": letters " + first.Letters + ", acts " + first.Acts.Count);
                    Took again = Look("orcs", n, file, 4);
                    Check(again.Orders.Count == 0 && again.Acts.Count == 0 && again.Letters == 0 && again.Said.Length == 0 && again.Alarms == 0 && calls.Count(c => c == file) == 1, "orders.broken-answer: at four more looks it is never read again " + what + ": " + again + "; tried " + calls.Count(c => c == file) + " times");
                    Hook(null);
                    Took next = Give("[" + Own + "]", Rest());
                    Check(next.Orders.Count == 1 && next.Acts.Count == 1 && next.Letters == 1 && next.No.Length == 0, "orders.broken-answer: the next answer is read as usual " + what + ": " + next);
                }

                // three in a row, each its own alarm and line
                int[] ns = { Wake("orcs"), Wake("orcs"), Wake("orcs") };
                for (int k = 0; k < 3; k++) Put("orcs", "poke-" + ns[k] + ".json", Body(ns[k], "[" + Own + "]", "\"letters\": [" + Letter() + "]"), 1.2 - 0.2 * k);
                Hook(path => throw new InvalidOperationException("Every one."));
                Took three = Look("orcs", ns[0], "poke-" + ns[0] + ".json", 3);
                Hook(null);
                Check(three.Orders.Count == 0 && three.Alarms == 3 && three.Letters == 3 && three.No.Length == 3 && ns.All(x => three.No.Count(l => l.Contains("poke #" + x + ", poke-" + x + ".json")) == 1), "orders.broken-answer: three broken ones in a row, each tried once, told once, one alarm each: " + three);

                // the realm that is listed second breaks off, and the first; the other is read in both
                foreach (string firstRealm in new[] { "orcs", "dg" })
                {
                    Stage("live", firstRealm);
                    int n = Wake("dg"), m = Wake("orcs");
                    Put("dg", "poke-" + n + ".json", Body(n, "[{\"lord\": \"lord_khamul\", \"do\": \"hold\"}]"), 1.2);
                    Put("orcs", "poke-" + m + ".json", Body(m, "[" + Own + "]"), 0.6);
                    Hook(path => { if (path.Contains("broken_dg")) throw new InvalidOperationException("Broken on purpose."); });
                    int before = Receipts("dg").Length;
                    Took orcs = Look("orcs", m, "poke-" + m + ".json");
                    Hook(null);
                    Check(orcs.Orders.Count == 1 && orcs.Said.All(l => !l.Contains("REFUSED")) && Receipts("dg").Substring(before).Contains("poke #" + n + ", poke-" + n + ".json"), "orders.broken-answer: Dol Guldur's broken answer is told to Dol Guldur alone and the orcs' is read, " + firstRealm + " listed first: " + orcs);
                }
                Stage("live");
            }

            // ---------- once only, over several looks ----------

            private void OnceOnly()
            {
                foreach (bool breaks in Answering == null ? new[] { false } : new[] { false, true })
                {
                    string kind = breaks ? "a broken-off answer" : "a sound answer", rule = "orders.answer-once: ";
                    // its file can be read but not moved away, as when a syncing program has it open
                    int n = Wake("orcs");
                    string file = "poke-" + n + ".json";
                    string path = Put("orcs", file, Body(n, "[" + Own + "]", Rest()));
                    if (breaks) Hook(p => { if (Path.GetFileName(p) == file) throw new InvalidOperationException("Broken on purpose."); });
                    Took t;
                    int notMoved = Diag.AlarmCount("answer_not_moved");
                    using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) t = Look("orcs", n, file, 4);
                    Check(Diag.AlarmCount("answer_not_moved") > notMoved, "contract: that the file of " + kind + " couldn't be moved is counted: " + (Diag.AlarmCount("answer_not_moved") - notMoved));
                    Check(t.Letters == 1 && t.Acts.Count == 1 && t.Orders.Count == (breaks ? 0 : 1) && t.Alarms == (breaks ? 1 : 0) && t.No.Length == (breaks ? 1 : 0), rule + kind + " whose file can't be moved away is handled once over four looks: " + t);
                    int next = Wake("orcs");
                    using (new FileStream(File.Exists(path) ? path : Path.Combine(_orcs, "orders", "done", file), FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        Put("orcs", "poke-" + next + ".json", Body(next, "[" + Last + "]"));
                        t = Look("orcs", next, "poke-" + next + ".json", 2);
                    }
                    Check(t.Orders.Count == 1 && t.Orders[0].Poke == next && t.Letters == 0, rule + "and the answer after it is read all the same: " + t);
                    t = Look("orcs", n, file, 3);
                    Check(t.Letters == 0 && t.Acts.Count == 0 && t.Orders.Count == 0 && t.Alarms == 0 && t.Done && !t.Lies, rule + "once it is let go a later look moves it, and it isn't handled once more: " + t);
                    Hook(null);

                    // a file of the same name lies in done already
                    n = Wake("orcs");
                    file = "poke-" + n + ".json";
                    Directory.CreateDirectory(Path.Combine(_orcs, "orders", "done"));
                    File.WriteAllText(Path.Combine(_orcs, "orders", "done", file), "{}");
                    Put("orcs", file, Body(n, "[" + Own + "]", "\"letters\": [" + Letter() + "]"));
                    if (breaks) Hook(p => { if (Path.GetFileName(p) == file) throw new InvalidOperationException("Broken on purpose."); });
                    t = Look("orcs", n, file, 3);
                    Hook(null);
                    Check(t.Letters == 1 && t.Orders.Count == (breaks ? 0 : 1) && t.Alarms == (breaks ? 1 : 0) && !t.Lies, rule + kind + " is handled once when one of its name was set aside before: " + t);
                }
                // a file that nobody can open is another matter: it is read once it is let go, however many looks later, and nothing of it is lost
                int shut = Wake("orcs");
                string shutFile = "poke-" + shut + ".json", shutPath = Put("orcs", shutFile, Body(shut, "[" + Own + "]", Rest()));
                Took behind;
                using (new FileStream(shutPath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    int n = Wake("orcs");
                    Put("orcs", "poke-" + n + ".json", Body(n, "[" + Last + "]"), 0.5);
                    behind = Look("orcs", n, "poke-" + n + ".json");
                    Look("orcs", shut, shutFile, 14);
                    Thread.Sleep(2500);
                    Look("orcs", shut, shutFile, 14);
                }
                Took atLast = Look("orcs", shut, shutFile, 3);
                Check(behind.Orders.Count == 1 && behind.Orders[0].Lord == "lord_azog" && behind.Threw == null, "orders.answer-once: with one file shut, the answer behind it is read at the same look: " + behind);
                Check(atLast.Orders.Count == 1 && atLast.Orders[0].Poke == shut && atLast.Letters == 1 && atLast.Acts.Count == 1 && atLast.Said.Any(l => l.Contains(" tool 1 (")) && atLast.Said.Any(l => l.Contains(" watch 1 (")) && atLast.No.Length == 0 && atLast.Done && !atLast.Lies,
                      "orders.answer-once: a file that could neither be read nor moved for 28 looks is read once it is let go, and nothing of it is lost: " + atLast);

                // one that can't be read but could be moved isn't moved unread
                int blind = Wake("orcs");
                string blindFile = "poke-" + blind + ".json", blindPath = Put("orcs", blindFile, Body(blind, "[" + Own + "]", "\"letters\": [" + Letter() + "]"));
                Took during;
                using (new FileStream(blindPath, FileMode.Open, FileAccess.Read, FileShare.Delete)) { during = Look("orcs", blind, blindFile, 14); }
                atLast = Look("orcs", blind, blindFile, 3);
                Check(during.Lies && !during.Done && during.Orders.Count == 0 && atLast.Orders.Count == 1 && atLast.Letters == 1 && atLast.No.Length == 0 && atLast.Done, "orders.answer-once: a file that nobody can read isn't moved unread, though it could be, and is read when it is let go: " + (during.Lies ? "it stayed" : "it was moved") + "; then " + atLast);

                // a second answer under the same name, once the first is set aside: a new answer, taken as before
                int again = Wake("orcs");
                Put("orcs", "poke-" + again + ".json", Body(again, "[" + Own + "]"));
                Took firstOne = Look("orcs", again, "poke-" + again + ".json", 2);
                Put("orcs", "poke-" + again + ".json", Body(again, "[" + Last + "]"));
                Took second = Look("orcs", again, "poke-" + again + ".json", 2);
                Check(firstOne.Orders.Count == 1 && second.Orders.Count == 1 && second.Orders[0].Lord == "lord_azog", "orders.answer-once: a second answer of the same name, written after the first was set aside, is an answer of its own: " + second);
                // an answer with a broken order, over several looks
                int b = Wake("orcs");
                Put("orcs", "poke-" + b + ".json", Body(b, "[{\"lord\": \"lord_muz\", \"do\": [\"hold\"]}, " + Own + "]", Rest()));
                Took many = Look("orcs", b, "poke-" + b + ".json", 4);
                Check(many.Letters == 1 && many.Acts.Count == 1 && many.Orders.Count == 1 && many.No.Length == 1 && Told(many, 1) != null, "orders.read-alone: an answer with a broken order in it is handled once over four looks: " + many);
            }

            // in shadow mode orders are only checked: a broken one is refused there too
            private void Shadow()
            {
                Took t = Give("[" + Own + ", {\"lord\": \"lord_muz\", \"do\": [\"hold\"]}, {\"lord\": \"lord_azog\", \"do\": \"hold\", \"then\": \"goto\"}]");
                Took sound = Give("[" + Own + "]");
                Check(Told(t, 2) != null && ToldNext(t) != null && t.No.Length == 2 && t.Done && t.Alarms == 0 && sound.No.Length == 0, "orders.read-alone: in shadow mode the broken order and the broken next one are refused, and nothing else: " + t);
            }
        }
    }
}
