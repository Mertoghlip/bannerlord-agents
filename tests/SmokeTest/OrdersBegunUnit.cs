using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Common;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// An order, a gathering or a storm that hasn't begun, a lord who can't come any more, and a battle at a camp of ours (unit orders-begun, Dec 30). Written from the entries orders.not-set-out, .begin-told, .cant-come,
        /// .can-bring, .named-lost, gather.nobody-comes, besiege.storm-allowed, .storm-not-begun, .camp-attacked and the contract safer-orders alone. The orders run on a made-up world through Runner, an hour at
        /// a time, with the game's thread replaced by catchers. A message is known by its kind and its reason, never by its words. What an order is without all this was taken down as marks from
        /// the code as it was, for new orders and for those out of a save from before.
        /// </summary>
        private static void OrdersBegunTests(string root) => OrdersBegunRun(root, new string[0]);

        /// <summary>
        /// "SmokeTest --orders-begun [words]": these checks alone, in under two minutes; with words, only the parts whose name holds one of them ("every order", "holds him", "lost", "storm",
        /// "before", ...; each part's name and time is printed after it).
        /// </summary>
        private static int OrdersBegunAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-orders-begun");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return OrdersBegunAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int OrdersBegunAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.Agent = "shadow";
            Settings.AgentDir = Path.Combine(root, "agent");
            Live.CampaignRunning = true;
            OrdersBegunRun(root, only);
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private static void OrdersBegunRun(string root, string[] only)
        {
            var moveSink = Runner.MoveSink;
            var releaseSink = Runner.ReleaseSink;
            var thenSink = Runner.ThenSink;
            var stormSink = Runner.StormSink;
            var drillSink = Runner.DrillSink;
            double danger = Library.DangerHours.Default;
            Library.DangerHours.Default = 3;   // as the orders run in the game
            try
            {
                void Anew() { Brain.Reset("smoketest-begun", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "begun_orcs"), "live", "all") }, null); Runner.Reset(); }
                Anew();
                new BegunBench(Path.Combine(root, "begun-ways"), only, Anew).Run();
            }
            finally
            {
                Runner.Reset();
                Runner.MoveSink = moveSink;
                Runner.ReleaseSink = releaseSink;
                Runner.ThenSink = thenSink;
                Runner.StormSink = stormSink;
                Runner.DrillSink = drillSink;
                Library.DangerHours.Default = danger;
            }
            if (only.Length == 0 || only.Any("a battle at our camp, over a save".Contains)) CampOverASave(Path.Combine(root, "begun-camp"));
        }

        /// <summary>A battle at our camp, and the game is saved and loaded while it is fought: the save's own files, written and read by the module, in a domain that has the game's DLLs.</summary>
        private static void CampOverASave(string dir)
        {
            AppDomain own = AppDomain.CreateDomain("a battle at our camp, over a save", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (CampSavedBench)own.CreateInstanceAndUnwrap(typeof(CampSavedBench).Assembly.FullName, typeof(CampSavedBench).FullName);
                foreach (string line in bench.Run(dir)) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        /// <summary>The names the code from before doesn't have, looked up, so that this file builds on both.</summary>
        private static class Begun
        {
            private const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            private static readonly MethodInfo Asks = typeof(Runner).GetMethod("NotBegun", Any, null, new[] { typeof(ToolInstance), typeof(World) }, null);
            private static readonly FieldInfo Kind = typeof(Trigger).GetField("News");

            public static bool There => Asks != null;

            /// <summary>What holds him ("": it isn't known; null: his order has begun, isn't due or is never meant).</summary>
            public static string Not(ToolInstance t, World w) => t == null ? null : (string)Asks?.Invoke(null, new object[] { t, w });

            /// <summary>In which lane a message of that kind comes (null: a trigger has no kind).</summary>
            public static string Lane(string news, string text)
            {
                if (Kind == null) return null;
                var t = new Trigger { Hours = 5000, Kind = "tool", Text = text, Party = "p_me" };
                Kind.SetValue(t, news);
                WakeRules.Sort(t);
                WakeRules.SortSelf(t, null);
                return t.Lane;
            }
        }

        /// <summary>Grishnakh and other lords of ours under one order after another, an hour at a time. Each is where the check puts him: his moves are orders, nobody rides by himself here.</summary>
        private sealed class BegunBench
        {
            private const string Home = "castle_home", East = "castle_east", Town = "town_ours", Dale = "town_dale", Vil = "village_dale", OurVil = "village_home";
            private const string Hidden = "Nightshade";   // whoever goes by this name is never in anybody's sight
            private readonly string _ways;
            private readonly string[] _only;
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            private readonly List<KeyValuePair<int, string>> _next = new List<KeyValuePair<int, string>>();
            private readonly Dictionary<string, StormRule> _storm = new Dictionary<string, StormRule>();
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly Dictionary<string, string> _besieged = new Dictionary<string, string>();   // a castle or town of ours, and the party that besieges it
            private readonly List<CaptiveRow> _captives = new List<CaptiveRow>();
            private readonly List<UnledRow> _unled = new List<UnledRow>();
            private readonly List<BattleRow> _battles = new List<BattleRow>();
            private readonly List<string> _hiddenNamed = new List<string>();
            private Action<Snapshot> _more;
            private SiegeRow _siege;
            private double _hour = 610008, _start;
            private int _id = 52000, _read, _newOnes;
            private PartyRow _me;

            private readonly Action _anew;

            public BegunBench(string ways, string[] only, Action anew) { _ways = ways; _only = only; _anew = anew; }

            public void Run()
            {
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => _next.Add(new KeyValuePair<int, string>(id, "let go"));
                Runner.ThenSink = (id, then) => _next.Add(new KeyValuePair<int, string>(id, then.ToString(Newtonsoft.Json.Formatting.None)));
                Runner.StormSink = (party, r) => { if (party != null) _storm[party] = r; };
                Runner.DrillSink = (party, r) => { };
                Named("every order that takes him somewhere", EveryOrder);
                Named("orders never meant", NeverMeant);
                Named("begun and gone on", GoneOn);
                Named("behind one who moves", Behind);
                Named("orders of an agent's own", OwnOrders);
                Named("what holds him", WhatHolds);
                Named("what holds him, no way", NoWay);
                Named("what he was told already", ToldAlready);
                Named("told once", ToldOnce);
                Named("nobody comes", NobodyComes);
                Named("a lord lost, why", LostWhy);
                Named("a lord lost, not so", NotLost);
                Named("a lord lost, once", LostOnce);
                Named("a lord lost, an agent's own order", LostOwn);
                Named("the language, who can come", WhoCanCome);
                Named("the language, what a relief can bring", CanBring);
                Named("a storm held", StormHeld);
                Named("a storm, what counts as allowed", StormAllowed);
                Named("a storm, when", StormWhen);
                Named("a storm, whose camp", StormWhose);
                Named("a battle at our camp", CampAttacked);
                Named("from before", FromBefore);
                Named("in no hurry", Lanes);
                Named("as before", AsBefore);
                Named("as before, out of a save", AsBeforeSaved);
                Check(_hiddenNamed.Count == 0, "orders.sight: none of the " + _newOnes + " new messages of all these checks names an enemy nobody sees" + (_hiddenNamed.Count == 0 ? "" : " (" + string.Join(" / ", _hiddenNamed.Take(3)) + ")"));
            }

            private void Named(string name, Action part)
            {
                if (_only.Length > 0 && !_only.Any(name.Contains)) return;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try { part(); }
                catch (Exception e) { Check(false, "contract, " + name + ": ended early: " + e.ToString().Replace("\r\n", " | ")); }
                finally { Ways.Load(null); Fresh(); }
                Console.WriteLine("  (" + name + ": " + clock.ElapsedMilliseconds + " ms)");
            }

            // ---------- the world: all of it far from the made-up world's own corner, a day's ride and more between any two places ----------

            private static PartyRow Lord(string id, string name, string faction, float x, float y, double strength = 700) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = (int)strength, SizeLimit = (int)strength + 300, Strength = (float)strength, Speed = 4, FoodDays = 30, Gold = 5000, X = x, Y = y,
                Doing = "Hold", Spottable = true, Morale = 80
            };

            private PartyRow Put(PartyRow p) { _parties.Add(p); return p; }
            private PartyRow Ours(string id, string name, float x, float y, double strength = 700) => Put(Lord(id, name, "orcs", x, y, strength));
            private PartyRow Enemy(string id, string name, float x, float y, double strength = 100) => Put(Lord(id, name, "player_k", x, y, strength));

            private static SettlementRow Place(string id, string name, string kind, string faction, float x, float y, int garrison) => new SettlementRow
            {
                Id = id, Name = name, Kind = kind, Faction = faction, X = x, Y = y, Garrison = garrison, GarrisonStrength = garrison, WallLevel = 1, VillageState = kind == "village" ? "Normal" : null, MarketFood = 0
            };

            private Snapshot Picture()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-begun";
                Add(s, Place(Home, "Home Keep", "castle", "orcs", 500, 600, 2000));
                Add(s, Place(East, "East Keep", "castle", "orcs", 700, 600, 600));
                Add(s, Place(Town, "Orc Town", "town", "orcs", 600, 700, 900));
                Add(s, Place(OurVil, "Mud Village", "village", "orcs", 508, 612, 0));
                Add(s, Place(Dale, "Dale", "town", "player_k", 600, 500, 10));
                Add(s, Place(Vil, "Lake Village", "village", "player_k", 640, 460, 0));
                foreach (string id in new[] { Home, East, Town, OurVil }) s.InspectedByWatched.Add(id);
                foreach (KeyValuePair<string, string> b in _besieged)
                {
                    PartyRow by = s.PartyById.TryGetValue(b.Value, out PartyRow r) ? r : null;
                    s.SettlementById[b.Key].BesiegedBy = by?.Faction ?? "player_k";
                    s.SettlementById[b.Key].Besieger = b.Value;
                }
                s.Captives.AddRange(_captives);
                s.Unled.AddRange(_unled);
                s.Battles.AddRange(_battles);
                _more?.Invoke(s);
                if (_siege != null)
                {
                    s.SettlementById[Dale].Besieger = _siege.Besieger;
                    s.SettlementById[Dale].BesiegedBy = _siege.BesiegerFaction;
                    _siege.Attackers = _parties.Where(p => p.Besieging == Dale).Sum(p => p.Strength);
                    _siege.AttackerMen = (int)_siege.Attackers;
                    s.Sieges.Add(_siege);
                }
                foreach (PartyRow p in _parties.Where(p => p.Name == Hidden)) s.WatchedSees.Remove(p.Id);
                return s;
            }

            private World Now() => Runner.WorldFor(Picture());

            /// <summary>Six in the morning of a day long after the last: Grishnakh alone, in the middle of nowhere.</summary>
            private PartyRow Fresh(float x = 600, float y = 600)
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                Runner.Reset();
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;
                _parties.Clear();
                _besieged.Clear();
                _captives.Clear();
                _unled.Clear();
                _battles.Clear();
                _storm.Clear();
                _moves.Clear();
                _next.Clear();
                _more = null;
                _siege = null;
                _me = Ours("me", "Grishnakh", x, y);
                return _me;
            }

            private void Look()
            {
                Diag.Hours = _hour;
                Brain.Decide(Picture());
            }

            private void Hours(int n, Action<int> each = null) { for (int i = 1; i <= n; i++) { _hour++; each?.Invoke((int)Math.Round(_hour - _start)); Look(); } }

            private static ToolOrder Order(PartyRow lord, string tool, string at = null, string target = null, string[] lords = null, JObject then = null, params (string Name, double Value)[] settings)
            {
                var o = new ToolOrder { Tool = tool, Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = at, Target = target, Then = then };
                if (lords != null) o.Lords.AddRange(lords);
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                return o;
            }

            /// <summary>The order given this hour. What came before is forgotten.</summary>
            private int Give(ToolOrder o)
            {
                Look();
                Heard();
                _moves.Clear();
                _next.Clear();
                _start = _hour;
                Runner.Start(++_id, o);
                return _id;
            }

            private static ToolInstance Run(int id) => Runner.All().FirstOrDefault(t => t.Id == id);

            // ---------- what the agent is told ----------

            /// <summary>One message: how many hours after the order, whose, its kind and its reason (null: none, as every message from before), and its text.</summary>
            private sealed class Said
            {
                public int Hour;
                public string Party, Place, News, Reason, Text;
                public override string ToString() => "hour " + Hour + (News == null ? "" : ", " + News + (Reason == null ? "" : " (" + Reason + ")")) + ": " + Text;
            }

            private List<Said> Heard()
            {
                Files.FlushAll();
                string all = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl"));
                string fresh = all.Length > _read ? all.Substring(_read) : "";
                _read = all.Length;
                List<Said> said = fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Where(j => (string)j["kind"] == "tool")
                    .Select(j => new Said { Hour = (int)Math.Round((double)j["hours"] - _start), Party = (string)j["party"], Place = (string)j["place"], News = (string)j["news"], Reason = (string)j["reason"], Text = (string)j["text"] ?? "" }).ToList();
                foreach (Said m in said.Where(m => m.News != null))
                {
                    _newOnes++;
                    if (m.Text.IndexOf(Hidden, StringComparison.OrdinalIgnoreCase) >= 0) _hiddenNamed.Add(m.ToString());
                }
                return said;
            }

            private static List<Said> Of(IEnumerable<Said> said, string news) => said.Where(m => m.News == news).ToList();
            private static string Show(IEnumerable<Said> said) => said.Any() ? "told: " + string.Join(" / ", said.Take(6)) : "told nothing";
            private static bool Names(string text, params string[] names) => names.All(n => text != null && text.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0);

            /// <summary>Does this number stand in it, as itself, rounded or cut off?</summary>
            private static bool Number(string text, double n, double give = 1) => Regex.Matches(text ?? "", @"(?<![\w.])\d{1,3}(,\d{3})+(\.\d+)?|(?<![\w.])\d+(\.\d+)?").Cast<Match>().Any(m => Math.Abs(double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture) - n) <= give);

            private const string NotBegun = "not_begun", Lost = "lord_lost", NoStorm = "storm_not_begun";

            /// <summary>Once in all these hours, in the sixth or the seventh hour after it (a set time later is six hours later).</summary>
            private static bool Due(List<Said> told, int from = 0) => told.Count == 1 && told[0].Hour >= from + 6 && told[0].Hour <= from + 7;

            // ---------- orders.not-set-out ----------

            /// <summary>An order that takes him somewhere: how it is set up, and where what it names is.</summary>
            private sealed class Way
            {
                public string Tool, What;
                public Func<BegunBench, ToolOrder> Set;
                public Func<BegunBench, (float X, float Y)> To;
                public string Inside;   // the place he can be in from the start
            }

            private static (float, float) Spot(string id) => id == Home ? (500, 600) : id == East ? (700, 600) : id == Town ? (600, 700) : id == Dale ? (600, 500) : id == Vil ? (640, 460) : (508, 612);
            private static Way To(string tool, string at, bool inside = true, params (string, double)[] settings) => new Way { Tool = tool, What = tool + " " + at, Set = b => Order(b._me, tool, at, settings: settings), To = b => Spot(at), Inside = inside ? at : null };
            private static Way At(string tool, bool ours, float strength = 100) => new Way
            {
                Tool = tool, What = tool + (ours ? " a lord of ours" : " an enemy"),
                Set = b => { PartyRow p = ours ? b.Ours("friend", "Radbug", 600, 660) : b.Enemy("foe", "Halbarad", 600, 660, strength); p.Speed = 3; if (tool == "join") b.Leads(p); return Order(b._me, tool, target: p.Id); }, To = b => (600, 660)
            };

            /// <summary>He leads an army; those named are called to it and still on their way.</summary>
            private void Leads(PartyRow leader, params PartyRow[] called)
            {
                leader.ArmyLeader = leader.Id;
                foreach (PartyRow p in called) p.ArmyLeader = leader.Id;
                leader.ArmyParties = 1 + called.Length;
                leader.ArmyMen = leader.Men;
                leader.ArmyStrength = leader.Strength;
            }

            private static List<Way> Meant()
            {
                var ways = new List<Way>
                {
                    To("goto", East), To("goto", Dale, false), To("garrison", East), To("sell", Town), To("supply", East), To("rest", East), To("recruit", Town), To("patrol", East, false), To("screen", East, false), To("watch", East, false),
                    To("besiege", Dale, false), At("engage", false), At("hunt", false), At("shadow", false), At("follow", true), At("reserve", true), At("join", true)
                };
                ways.Add(To("raid", Vil, false));
                ways.Add(new Way { Tool = "defend", What = "defend " + East, Set = b => { ToolOrder o = Order(b._me, "defend", East); o.Places.Add(East); return o; }, To = b => Spot(East) });
                ways.Add(new Way { Tool = "harass", What = "harass " + Dale, Set = b => { ToolOrder o = Order(b._me, "harass", Dale, settings: ("raids", 0)); o.Places.Add(Town); return o; }, To = b => Spot(Dale) });
                ways.Add(new Way
                {
                    Tool = "relieve", What = "relieve " + East + ", strong enough", To = b => Spot(East),
                    Set = b => { PartyRow foe = b.Enemy("foe", "Halbarad", 700, 602, 300); foe.Besieging = East; foe.Doing = "BesiegeSettlement"; b._besieged[East] = foe.Id; return Order(b._me, "relieve", East); }
                });
                ways.Add(new Way
                {
                    Tool = "gather", What = "gather at " + East, To = b => Spot(East),
                    Set = b => { PartyRow a = b.Ours("a", "Radbug", 700, 640), c = b.Ours("b", "Lugdush", 700, 560); b.Leads(b._me, a, c); return Order(b._me, "gather", East, lords: new[] { a.Id, c.Id }); }
                });
                return ways;
            }

            /// <summary>He has come so much nearer to what his order names, straight at it.</summary>
            private void Nearer((float X, float Y) to, double by)
            {
                double dx = to.X - _me.X, dy = to.Y - _me.Y, d = Math.Sqrt(dx * dx + dy * dy);
                if (d < 1e-6) return;
                _me.X += (float)(dx / d * by);
                _me.Y += (float)(dy / d * by);
            }

            /// <summary>The lords called to his army ride on, so that somebody is on his way.</summary>
            private void OthersRide() { foreach (PartyRow p in _parties.Where(p => p != _me && p.ArmyLeader == _me.Id && !p.Attached)) if (Math.Abs(p.Y - 600) > 3) p.Y += p.Y > 600 ? -2.9f : 2.9f; }

            private void EveryOrder()
            {
                var places = new List<string>();
                foreach (Way way in Meant())
                {
                    foreach (double by in new[] { 0, 1.5, 2.6 })
                    {
                        Fresh();
                        ToolOrder o = way.Set(this);
                        int id = Give(o);
                        string five = null, seven = null;
                        for (int h = 1; h <= 20; h++)
                        {
                            int at = h;
                            Hours(1, _ => { OthersRide(); if (at == 3) Nearer(way.To(this), by); });
                            if (h == 5) five = Begun.Not(Run(id), Now());
                            if (h == 7) seven = Begun.Not(Run(id), Now());
                        }
                        List<Said> all = Heard(), told = Of(all, NotBegun);
                        bool begun = by > 2;
                        if (by == 0 && o.At != null && told.Count > 0 && (told[0].Place != o.At || told[0].Party != _me.Id)) places.Add(way.What + ": " + (told[0].Party ?? "nobody") + ", " + (told[0].Place ?? "no place"));
                        string where = by == 0 ? "he hasn't moved" : "he has come " + by.ToString(CultureInfo.InvariantCulture) + " nearer";
                        Check(begun ? told.Count == 0 : Due(told) && told[0].Party == _me.Id && told[0].Reason == "unknown" && told[0].Text.Length > 0,
                              "orders.not-set-out: " + way.What + ", and " + where + ": " + (begun ? "he has set out, and nobody is told in 20 hours" : "six hours after it the agent is told, once in 20 hours, that nothing is known of why") + " (" + Show(told.Count > 0 ? told : all) + ")");
                        if (by == 1.5) continue;
                        Check(five == null && (begun ? seven == null : seven == ""), "contract, Runner.NotBegun: " + way.What + ", " + where + ": null after five hours, and after seven " + (begun ? "null, for he has set out" : "\"\", for it isn't known")
                              + " (" + (Begun.There ? "" : "there is no such function; ") + (five ?? "null") + ", " + (seven == "" ? "\"\"" : seven ?? "null") + ")");
                    }
                    // he is there from the start, and stays
                    Fresh();
                    ToolOrder there = way.Set(this);
                    (float x, float y) = way.To(this);
                    bool target = there.Target != null;
                    _me.X = target ? x + 1 : x;
                    _me.Y = way.Inside != null ? y : target ? y + 1 : y + 2.5f;
                    if (way.Inside != null) _me.InSettlement = way.Inside;
                    Give(there);
                    Hours(16, _ => OthersRide());
                    List<Said> none = Of(Heard(), NotBegun);
                    Check(none.Count == 0, "orders.not-set-out: " + way.What + ", and he is there already: nobody is told in 16 hours (" + Show(none) + ")");
                }
                Check(Begun.There && places.Count == 0, "contract, Messages: each of these messages names our lord and the place of his order (" + (places.Count == 0 ? "all do" : string.Join("; ", places)) + ")");
            }

            private void NeverMeant()
            {
                void Never(string what, Func<ToolOrder> set, Action<int> each = null, int hours = 30)
                {
                    Fresh();
                    int id = Give(set());
                    bool never = true;
                    for (int h = 1; h <= hours; h++) { Hours(1, each); never &= Begun.Not(Run(id), Now()) == null; }
                    List<Said> told = Of(Heard(), NotBegun);
                    Check(told.Count == 0, "orders.not-set-out: " + what + ": never meant, nobody is told in " + hours + " hours (" + Show(told) + ")");
                    Check(Begun.There && never, "contract, Runner.NotBegun: " + what + ": null in every one of these hours" + (Begun.There ? "" : " (there is no such function)"));
                }
                PartyRow Sieger(double strength, string name = "Halbarad") { PartyRow foe = Enemy("foe", name, 700, 602, strength); foe.Besieging = East; foe.Doing = "BesiegeSettlement"; _besieged[East] = foe.Id; return foe; }
                Never("hold", () => Order(_me, "hold"));
                Never("a relief that is too weak and waits where he is", () => { Sieger(9000); return Order(_me, "relieve", East); });
                Never("a relief for a siege that hasn't begun", () => Order(_me, "relieve", East));
                Never("a guard at his castle", () => { _me.X = 700; _me.InSettlement = East; ToolOrder o = Order(_me, "defend", East, settings: ("idle_days", 0)); o.Places.Add(East); return o; });
                Never("a harasser at his post", () => { _me.Y = 508; ToolOrder o = Order(_me, "harass", Dale, settings: ("raids", 0)); o.Places.Add(Town); return o; });
                Never("a lord in his garrison", () => { _me.X = 700; _me.InSettlement = East; return Order(_me, "garrison", East, settings: ("idle_days", 0)); });
                Never("a leader at his meeting place, with one lord there and one on his way", () =>
                {
                    _me.X = 700;
                    PartyRow a = Ours("a", "Radbug", 700, 600), c = Ours("b", "Lugdush", 700, 690);
                    Leads(_me, a, c);
                    a.Attached = true;
                    return Order(_me, "gather", East, lords: new[] { a.Id, c.Id });
                }, _ => OthersRide(), 24);
                Never("a lord near the walls who waits for another on his way", () =>
                {
                    _me.Y = 504;
                    PartyRow a = Ours("a", "Radbug", 600, 595);
                    return Order(_me, "besiege", Dale, lords: new[] { a.Id });
                }, _ => { if (_parties[1].Y > 512) _parties[1].Y -= 2.9f; }, 20);
                Never("an army that has gathered and stands ready", () =>
                {
                    _me.X = 700;
                    PartyRow a = Ours("a", "Radbug", 700, 600);
                    Leads(_me, a);
                    a.Attached = true;
                    return Order(_me, "gather", East, lords: new[] { a.Id });
                });
            }

            /// <summary>Begun is begun: once he was there or on his way, where his order takes him from there says nothing.</summary>
            private void GoneOn()
            {
                foreach (var (what, set, there) in new (string, Func<ToolOrder>, (float, float))[]
                {
                    ("a recruit order: he starts close to the town, is there in the second hour and rides on to other places", () => { _me.Y = 694; return Order(_me, "recruit", Town); }, Spot(Town)),
                    ("a guard: he starts close to his castle, is there in the second hour and rides on around it", () => { _me.X = 694; ToolOrder o = Order(_me, "defend", East); o.Places.Add(East); return o; }, Spot(East)),
                    ("a patrol: the same", () => { _me.X = 694; return Order(_me, "patrol", East); }, Spot(East))
                })
                {
                    Fresh();
                    Give(set());
                    Hours(24, h =>
                    {
                        if (h == 2) { _me.X = there.Item1; _me.Y = there.Item2; }
                        else if (h > 2 && h < 8) _me.X -= 4;
                    });
                    List<Said> told = Of(Heard(), NotBegun);
                    Check(told.Count == 0, "orders.not-set-out: " + what + ": in the sixth hour he is farther off than when he got the order, and yet it began long ago: nobody is told (" + Show(told) + ")");
                }
                // within the ground he watches, though never close to the place itself
                foreach (string tool in new[] { "patrol", "screen" })
                {
                    Fresh(715, 600);
                    int id = Give(Order(_me, tool, East));
                    bool never = true;
                    Hours(20, h => { _me.X = (float)(700 + 15 * Math.Cos(h * 0.2)); _me.Y = (float)(600 + 15 * Math.Sin(h * 0.2)); never &= Begun.Not(Run(id), Now()) == null; });
                    List<Said> rides = Of(Heard(), NotBegun);
                    Check(rides.Count == 0 && never, "orders.not-set-out: a " + tool + ", and he rides around East Keep, 15 from it, within the ground he watches and never closer: he has begun, nobody is told (" + Show(rides) + ")");
                }
                // the wrong way: a long ride that brings him no nearer
                Fresh();
                Give(Order(_me, "goto", East));
                Hours(12, h => _me.X -= 3);
                List<Said> away = Of(Heard(), NotBegun);
                Check(Due(away), "orders.not-set-out: he rides, but away from the castle his order names: he hasn't set out (" + Show(away) + ")");
            }

            private void Behind()
            {
                foreach (string tool in new[] { "engage", "hunt", "shadow" })
                    foreach (var (mine, his, told) in new[] { (6f, 14f, false), (1f, 9f, true), (0f, 0f, true) })
                    {
                        Fresh();
                        PartyRow foe = Enemy("foe", "Halbarad", 600, 660);
                        foe.Speed = 3;
                        Give(Order(_me, tool, target: foe.Id));
                        Hours(7, h => { if (h <= 5) { _me.Y += mine / 5; foe.Y += his / 5; } });
                        List<Said> said = Of(Heard(), NotBegun);
                        Check(told ? Due(said) : said.Count == 0, "orders.not-set-out: " + tool + ": the enemy has moved on by " + his + " and he behind him by " + mine + ": " + (told ? "he hasn't set out, and the agent is told" : "the way he has gone himself counts, though he is no nearer") + " (" + Show(said) + ")");
                    }
            }

            // ---------- orders an agent has written ----------

            private static ToolDef Own(string json) => ToolDef.FromJson(json, (string)JObject.Parse(json)["name"], "orcs");
            private ToolOrder OwnOrder(string json, PartyRow lord, string at = null, string target = null, params string[] lords)
            {
                ToolDef d = Own(json);
                if (!d.Valid) Check(false, "contract: an order of an agent's own passes the checker (" + string.Join("; ", d.Problems) + ")");
                ToolOrder o = Order(lord, d.Name, at, target, lords);
                o.Def = d;
                return o;
            }

            private const string Rides = "{\"name\": \"ride_there\", \"about\": \"goes there\", \"takes\": {\"at\": \"own_fort: where\"}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"goto at\", \"when\": [{\"if\": \"inside(at)\", \"go\": \"b\"}]}, \"b\": {\"do\": \"hold\"}}}";
            private const string Strikes = "{\"name\": \"strike_him\", \"about\": \"goes at him\", \"takes\": {\"target\": \"enemy_lord: whom\"}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"engage target\", \"when\": [{\"if\": \"gone(target)\", \"go\": \"b\"}]}, \"b\": {\"end\": \"free\"}}}";
            private const string Stays = "{\"name\": \"stay_put\", \"about\": \"stands\", \"takes\": {\"at\": \"own_fort: what he looks after\"}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"hold\", \"when\": [{\"if\": \"not ours(at)\", \"go\": \"b\"}]}, \"b\": {\"end\": \"free\"}}}";
            private const string Waits = "{\"name\": \"wait_first\", \"about\": \"waits a day, then goes\", \"takes\": {\"at\": \"own_fort: where\"}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"wait 24\", \"when\": [{\"if\": \"arrived\", \"go\": \"c\"}]}, \"c\": {\"do\": \"goto at\", \"when\": [{\"if\": \"inside(at)\", \"go\": \"b\"}]}, \"b\": {\"end\": \"free\"}}}";

            private void OwnOrders()
            {
                foreach (var (what, json, meant) in new[] { ("takes him to a castle", Rides, true), ("sends him at an enemy", Strikes, true), ("keeps him where he is", Stays, false), ("lets him wait for a day first", Waits, false) })
                    foreach (double by in meant ? new[] { 0, 2.6 } : new[] { 0d })
                    {
                        Fresh();
                        PartyRow foe = json == Strikes ? Enemy("foe", "Halbarad", 600, 660) : null;
                        int id = Give(OwnOrder(json, _me, foe == null ? East : null, foe?.Id));
                        Hours(20, h => { if (h == 3) Nearer(foe == null ? Spot(East) : (foe.X, foe.Y), by); });
                        List<Said> told = Of(Heard(), NotBegun);
                        Check(meant && by == 0 ? Due(told) && told[0].Party == _me.Id : told.Count == 0, "orders.not-set-out: an order of an agent's own that " + what + (meant ? by == 0 ? ", and he hasn't moved: the agent is told" : ", and he has come nearer: nobody is told" : ": never meant") + " (" + Show(told) + ")");
                    }
            }

            // ---------- orders.begin-told ----------

            private BattleRow Fight(PartyRow ours, PartyRow foe, string kind = "field")
            {
                ours.InBattle = foe.InBattle = true;
                return new BattleRow
                {
                    Key = foe.Id + "@" + _hour.ToString("0", CultureInfo.InvariantCulture), Kind = kind, X = ours.X, Y = ours.Y, StartHours = _hour,
                    Attackers = new BattleSideRow { Leader = foe.Id, Faction = foe.Faction, Healthy = foe.Men, StartHealthy = foe.Men, Power = 1f, Advantage = 1f, Morale = 60f, Parties = { foe.Id } },
                    Defenders = new BattleSideRow { Leader = ours.Id, Faction = ours.Faction, Healthy = ours.Men, StartHealthy = ours.Men, Power = 1f, Advantage = 1f, Morale = 60f, Parties = { ours.Id } }
                };
            }

            /// <summary>What can hold him, one at a time or two at once; and by which reasons it may be told.</summary>
            private (string What, Action Set, string[] Reasons, string Named)[] Holds() => new (string, Action, string[], string)[]
            {
                ("he is in a fight", () => _battles.Add(Fight(_me, Enemy("foe", "Halbarad", _me.X, _me.Y, 600))), new[] { "fight" }, null),
                ("he is in a fight with one nobody sees", () => _battles.Add(Fight(_me, Enemy("foe", Hidden, _me.X, _me.Y, 600))), new[] { "fight" }, null),
                ("the castle he is in is besieged", () => { _me.X = 500; _me.InSettlement = Home; PartyRow f = Enemy("foe", "Halbarad", 502, 601, 900); f.Besieging = Home; _besieged[Home] = f.Id; }, new[] { "siege" }, "Home Keep"),
                ("the castle he is in is besieged by one nobody sees", () => { _me.X = 500; _me.InSettlement = Home; PartyRow f = Enemy("foe", Hidden, 502, 601, 900); f.Besieging = Home; _besieged[Home] = f.Id; }, new[] { "siege" }, "Home Keep"),
                ("he marches in another lord's army", () => { PartyRow l = Ours("lead", "Shagrat", _me.X, _me.Y, 2000); Leads(l); l.ArmyParties = 2; _me.ArmyLeader = l.Id; _me.Attached = true; }, new[] { "army" }, "Shagrat"),
                ("he is in a fight inside a besieged castle", () => { _me.X = 500; _me.InSettlement = Home; PartyRow f = Enemy("foe", "Halbarad", 502, 601, 900); f.Besieging = Home; _besieged[Home] = f.Id; _battles.Add(Fight(_me, f, "siege")); }, new[] { "fight", "siege" }, null),
                ("he is in a fight in another lord's army", () => { PartyRow l = Ours("lead", "Shagrat", _me.X, _me.Y, 2000); Leads(l); l.ArmyParties = 2; _me.ArmyLeader = l.Id; _me.Attached = true; _battles.Add(Fight(l, Enemy("foe", "Halbarad", _me.X, _me.Y, 1500))); _me.InBattle = true; }, new[] { "fight", "army" }, null)
            };

            private void WhatHolds()
            {
                foreach (var (what, set, reasons, named) in Holds())
                {
                    Fresh();
                    int id = Give(Order(_me, "goto", East));
                    set();
                    Hours(7);
                    string holds = Begun.Not(Run(id), Now());
                    Hours(13);
                    List<Said> told = Of(Heard(), NotBegun);
                    Check(Due(told) && reasons.Contains(told[0].Reason) && (named == null || Names(told[0].Text, named)), "orders.begin-told: " + what + ": the agent is told once that his order hasn't begun, and that this holds him (" + string.Join(" or ", reasons)
                          + (named == null ? "" : ", " + named) + ") (" + Show(told) + ")");
                    Check(!string.IsNullOrEmpty(holds) && !Names(holds, Hidden), "contract, Runner.NotBegun: " + what + ": it says what holds him (" + (holds == "" ? "\"\"" : holds ?? "null") + ")");
                }
                // a ride for food, of which he is told nothing otherwise
                Fresh();
                int run = Give(Order(_me, "goto", East));
                _me.FoodDays = 0;
                _more = s => s.SettlementById[Town].MarketFood = 500;
                Hours(7, h => _me.Y += 1);   // on his way to the town that sells it, and no nearer to East Keep
                bool buys = Run(run)?.SupplyAt != null;
                List<Said> food = Of(Heard(), NotBegun);
                Check(buys && Due(food) && food[0].Reason == "food", "orders.begin-told: he is on a ride for food: that is what holds him (" + (buys ? "" : "he didn't ride for food; ") + Show(food) + ")");
                // what held him is over in time, and he still stands there
                Fresh();
                Give(Order(_me, "goto", East));
                PartyRow foe = Enemy("foe", "Halbarad", _me.X, _me.Y, 300);
                _battles.Add(Fight(_me, foe));
                Hours(3);
                _battles.Clear();
                _me.InBattle = foe.InBattle = false;
                foe.X = 900;
                Hours(15);
                List<Said> over = Of(Heard(), NotBegun);
                Check(over.Count == 1 && over[0].Reason == "unknown", "orders.begin-told: the fight that held him has been over for hours when it is told: it isn't named any more, nothing is known (" + Show(over) + ")");
            }

            private void NoWay()
            {
                Directory.CreateDirectory(_ways);
                NavMesh map = (NavMesh)typeof(ClosedGround).GetMethod("Map", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { 100, 90, (Func<int, int, bool>)((x, y) => x == 65), null });
                map.Save(Path.Combine(_ways, "navmesh.bin"));
                File.WriteAllText(Path.Combine(_ways, "navcopy-proof.json"), "{\"copy_version\":" + NavCopy.Version + ",\"rate\":1.0}");
                foreach (var (at, name, reason) in new[] { (East, "East Keep", "no_way"), (Home, "Home Keep", "unknown") })
                {
                    Fresh(605, 605);
                    Ways.Load(_ways);
                    bool cut = Ways.Proven && Ways.Between(605, 605, 700, 600, out _) == null && Ways.Between(605, 605, 500, 600, out _) != null;
                    int id = Give(Order(_me, "goto", at));
                    Hours(9);
                    List<Said> told = Of(Heard(), NotBegun);
                    string holds = Begun.Not(Run(id), Now());
                    Check(cut && Due(told) && told[0].Reason == reason && (reason == "unknown" || Names(told[0].Text, name)), "orders.begin-told: he is sent to " + name + ", and " + (reason == "no_way" ? "there is no way there by land: that is named" : "there is one: nothing is known") + " (" + (cut ? "" : "the made-up map wasn't taken; ") + Show(told) + ")");
                    Check(reason == "no_way" ? !string.IsNullOrEmpty(holds) : holds == "", "contract, Runner.NotBegun: the same: " + (reason == "no_way" ? "it says so" : "\"\"") + " (" + (holds == "" ? "\"\"" : holds ?? "null") + ")");
                    Ways.Load(null);
                }
            }

            private void ToldAlready()
            {
                // he shelters, and was told so
                Fresh();
                int id = Give(Order(_me, "goto", East));
                Hours(1);
                PartyRow host = Enemy("host", "Theoden", 595, 600, 6000);
                Hours(9);
                bool shelters = Run(id)?.Shelter != null;
                List<Said> first = Heard();
                string holds = Begun.Not(Run(id), Now());
                Check(shelters && first.Count(m => m.News == null) >= 1 && Of(first, NotBegun).Count == 0, "orders.begin-told: he shelters from an enemy, and the agent was told so: that his order hasn't begun isn't said beside it (" + (shelters ? "" : "he doesn't shelter; ") + Show(first) + ")");
                Check(!string.IsNullOrEmpty(holds), "contract, Runner.NotBegun: he shelters: it says what holds him all the same (" + (holds == "" ? "\"\"" : holds ?? "null") + ")");
                host.X = 1100;
                Hours(20);
                List<Said> later = Of(Heard(), NotBegun);
                Check(Run(id)?.Shelter == null && later.Count == 1, "orders.begin-told: the enemy is gone and he has come out, and still he doesn't set out: now it is told, once (" + Show(later) + ")");
                // by their own orders' rules a guard and a harasser shelter without a word (guard.tells, harass.tells), but a guard tells of a siege of his castle and what he does about it: what counts is
                // whether the agent was told of what keeps him there, not whose rule sent him in
                foreach (var (what, tool, besieged) in new[] { ("a guard whose castle is besieged by too strong a camp, and the agent was told of that siege", "defend", true), ("a guard with too strong a host near him", "defend", false), ("a harasser with too strong an enemy near him", "harass", false) })
                {
                    Fresh(besieged ? 600 : 560, 600);
                    PartyRow strong = Enemy("host", "Theoden", besieged ? 701 : 565, 602, 6000);
                    if (besieged) { strong.Besieging = East; strong.Doing = "BesiegeSettlement"; _besieged[East] = strong.Id; }
                    ToolOrder o = Order(_me, tool, tool == "defend" ? East : Dale);
                    o.Places.Add(tool == "defend" ? East : Town);
                    id = Give(o);
                    Hours(20);
                    List<Said> all = Heard(), told = Of(all, NotBegun);
                    bool hides = _moves.Any(m => m.Key == id && m.Value.Verb == "enter" && m.Value.Place != East), ofIt = all.Any(m => m.News == null && m.Hour <= 5);
                    Check(hides && ofIt == besieged && (besieged ? told.Count == 0 : Due(told) && told[0].Reason == "shelter"), "orders.begin-told: " + what + ", goes into shelter elsewhere by his order's own rule: "
                          + (besieged ? "that his order hasn't begun isn't said beside it" : "of that nobody was told, so it is told now, once, that the shelter holds him") + " (" + (hides ? "" : "he doesn't shelter; ") + (ofIt == besieged ? "" : besieged ? "no word of the siege; " : "told of something before; ") + Show(told.Count > 0 ? told : all) + ")");
                }
                // he rides to help, and was told so; held in a raid the game began, and told so: at most the reason itself is given
                Fresh();
                id = Give(Order(_me, "goto", East));
                PartyRow friend = Ours("friend", "Radbug", 610, 600, 600), foe = Enemy("foe", "Halbarad", 610, 600, 500);
                _battles.Add(Fight(friend, foe));
                Hours(1);
                bool helps = Run(id)?.ReliefOf != null;
                Hours(8);
                List<Said> help = Heard();
                List<Said> begun = Of(help, NotBegun);
                Check(helps && Run(id)?.ReliefOf != null && begun.Count <= 1 && begun.All(m => m.Reason == "help"), "orders.begin-told: he rides to a fight nearby, and the agent was told so: if it is told at all that his order hasn't begun, then that this holds him (" + (helps ? "" : "he doesn't ride to help; ") + Show(help) + ")");
                Fresh();
                Give(Order(_me, "goto", East));
                _me.Raiding = Vil;
                Hours(9);
                List<Said> raid = Of(Heard(), NotBegun);
                Check(raid.Count <= 1 && raid.All(m => m.Reason == "raid" && Names(m.Text, "Lake Village")), "orders.begin-told: he is held in a raid the game began, and the agent was told so: if it is told at all, then that this holds him (" + Show(raid) + ")");
            }

            /// <summary>The game is saved, closed and loaded: every order in force carried on, as the code writes it now or as the code from before wrote it.</summary>
            private void Loaded(bool old = false)
            {
                List<JObject> kept = Runner.All().OrderBy(t => t.Id).Select(t => Runner.Export(t.Id)).Where(j => j != null).Select(j => JObject.Parse(j.ToString())).ToList();
                if (old) foreach (JObject j in kept) Age(j);
                Runner.Reset();
                foreach (JObject j in kept) if (Runner.Resume(j, null) is string why) Check(false, "contract: an order is carried on over a load (" + why + ")");
            }

            private void ToldOnce()
            {
                Fresh();
                Give(Order(_me, "goto", East));
                Hours(50);
                List<Said> told = Of(Heard(), NotBegun);
                Check(Due(told), "orders.begin-told: he stands there for fifty hours: told once, after six (" + Show(told) + ")");
                Loaded();
                Hours(30);
                told = Of(Heard(), NotBegun);
                Check(told.Count == 0, "orders.begin-told: a save is loaded after that: not told again (" + Show(told) + ")");
                Give(Order(_me, "goto", Home));
                Hours(12);
                told = Of(Heard(), NotBegun);
                Check(Due(told), "orders.begin-told: a new order, and he still stands there: told again, for that one (" + Show(told) + ")");
                // over a load, the hours run on, and so does the way from where he was
                foreach (var (before, after) in new[] { (0d, 0d), (2.6, 0), (1.4, 0), (1.4, 1.4) })
                {
                    Fresh();
                    Give(Order(_me, "goto", East));
                    Hours(3, h => { if (h == 2) Nearer(Spot(East), before); });
                    Loaded();
                    Hours(12, h => { if (h == 5) Nearer(Spot(East), after); });
                    told = Of(Heard(), NotBegun);
                    bool out_ = before + after > 2;
                    Check(out_ ? told.Count == 0 : Due(told), "contract, begin_told and begin_from: a save is loaded in the third hour, when he had come " + before.ToString(CultureInfo.InvariantCulture) + " nearer, and in the fifth he comes " + after.ToString(CultureInfo.InvariantCulture) + " nearer: "
                          + (out_ ? "counted from where he was when he got the order, he has set out" : "told in the sixth hour after the order, not after the load") + " (" + Show(told) + ")");
                }
                Fresh();
                int id = Give(Order(_me, "goto", East));
                Hours(1);
                JObject saved = Runner.Export(id);
                Check(saved?["begin_told"] != null && saved["begin_from"] != null && saved["begin_from"].Type != JTokenType.Null && Math.Abs((double)saved["begin_from"] - 100) < 0.6, "contract, begin_from: the distance to what the order names when it was given, 100, is kept with the run in a save, and whether it was told ("
                      + (saved?["begin_from"]?.ToString() ?? "none") + ", " + (saved?["begin_told"]?.ToString() ?? "none") + ")");
                // it sets out late, after it was told
                Fresh();
                Give(Order(_me, "goto", East));
                Hours(30, h => { if (h > 9) _me.X = Math.Min(690, _me.X + 3); });
                told = Of(Heard(), NotBegun);
                Check(Due(told), "orders.begin-told: he sets out in the tenth hour: it stays with that one message (" + Show(told) + ")");
            }

            // ---------- gather.nobody-comes ----------

            private const int WaitOfArmy = 48, WaitOfSiege = 24;
            private PartyRow _a, _b, _c;

            /// <summary>Grishnakh has gathered at East Keep, or waits before Dale, for three lords far off; an agent's own order waits like that too.</summary>
            private int Musters(string how, params (string, double)[] settings)
            {
                Fresh();
                bool siege = how == "besiege";
                _me.X = siege ? 600 : 700;
                _me.Y = siege ? 504 : 600;
                _a = Ours("a", "Radbug", _me.X, siege ? 600 : 700);
                _b = Ours("b", "Lugdush", _me.X, siege ? 610 : 710);
                _c = Ours("c", "Muzgash", _me.X, siege ? 620 : 720);
                string[] lords = { _a.Id, _b.Id, _c.Id };
                if (how == "gather") { Leads(_me, _a, _b, _c); return Give(Order(_me, "gather", East, lords: lords, settings: settings)); }
                if (siege) return Give(Order(_me, "besiege", Dale, lords: lords, settings: settings));
                return Give(OwnOrder(Muster, _me, East, null, lords));
            }

            private const string Muster = "{\"name\": \"muster_here\", \"about\": \"waits for lords\", \"takes\": {\"at\": \"own_fort: where\", \"lords\": \"for whom\"}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"near at\", \"when\": [{\"if\": \"lords_near(at, 5) >= count(lords) or hours_in_state >= 160\", \"go\": \"b\"}]}, \"b\": {\"end\": \"free\"}}}";

            private void Shut(PartyRow p, string at = Home, string by = "Halbarad")
            {
                (float x, float y) = Spot(at);
                p.X = x;
                p.Y = y;
                p.InSettlement = at;
                if (_besieged.ContainsKey(at)) return;
                PartyRow f = Enemy("sieger_" + at, by, x + 2, y + 1, 900);
                f.Besieging = at;
                f.Doing = "BesiegeSettlement";
                _besieged[at] = f.Id;
            }

            private void InAFight(PartyRow p, string with = "Halbarad") => _battles.Add(Fight(p, Enemy("foe_" + p.Id, with, p.X, p.Y, 400)));

            private static void Closer(PartyRow p, float x, float y)
            {
                double dx = x - p.X, dy = y - p.Y, d = Math.Sqrt(dx * dx + dy * dy), by = Math.Min(d, 2.9);
                if (d > 1e-6) { p.X += (float)(dx / d * by); p.Y += (float)(dy / d * by); }
            }

            private void NobodyComes()
            {
                foreach (string how in new[] { "gather", "besiege" })
                {
                    string where = how == "gather" ? "an army gathers at East Keep" : "a lord waits near Dale before the siege";
                    Musters(how);
                    InAFight(_a);
                    InAFight(_b);
                    Shut(_c);
                    Hours(20);
                    List<Said> told = Of(Heard(), NotBegun);
                    Check(Due(told) && told[0].Reason == "nobody_came" && told[0].Party == _me.Id && Names(told[0].Text, "Radbug", "Lugdush", "Muzgash"), "gather.nobody-comes: " + where + ", two of his three lords are in fights and one is shut in: after six hours the agent is told once, with what keeps each of the three ("
                          + Show(told) + ")");
                    Musters(how);
                    InAFight(_a);
                    Hours(20, _ => { Closer(_b, _me.X, _me.Y); });
                    told = Of(Heard(), NotBegun);
                    Check(told.Count == 0, "gather.nobody-comes: " + where + ", and one of the three is on his way: it has begun, nobody is told (" + Show(told) + ")");
                    Musters(how);
                    InAFight(_a);
                    InAFight(_b);
                    _c.X = _me.X;
                    _c.Y = _me.Y;
                    if (how == "gather") { _c.Attached = true; _c.InSettlement = null; }
                    Hours(20);
                    told = Of(Heard(), NotBegun);
                    Check(told.Count == 0, "gather.nobody-comes: " + where + ", and one of the three is there: nobody is told (" + Show(told) + ")");
                    Musters(how);
                    InAFight(_a, Hidden);
                    InAFight(_b, Hidden);
                    Shut(_c, Home, Hidden);
                    Hours(8);
                    told = Of(Heard(), NotBegun);
                    Check(told.Count == 1 && !Names(told[0].Text, Hidden), "orders.sight: " + where + ", and those who keep his lords are out of everybody's sight: it is told without their names (" + Show(told) + ")");
                }
                Musters("gather");
                InAFight(_a);
                InAFight(_b);
                InAFight(_c);
                Hours(3);
                Loaded();
                Hours(3 + 1);
                List<Said> after = Of(Heard(), NotBegun);
                Hours(3);
                Loaded();
                Hours(20);
                List<Said> later = Of(Heard(), NotBegun);
                Check(Due(after) && later.Count == 0, "gather.nobody-comes: a save loaded in the third hour, and another in the tenth: told once, six hours after the order (" + Show(after.Concat(later)) + ")");
            }

            // ---------- orders.cant-come, orders.named-lost ----------

            /// <summary>Does it say until when the others wait: the hours that are left, all of them, or the day?</summary>
            private bool Until(string text, double hours, int all)
            {
                double left = all - hours;
                if (Number(text, left, 1.01) || Number(text, all, 0.01) || Number(text, Math.Round(left / 24, 1), 0.11)) return true;
                foreach (double h in new[] { -1d, 0, 1 }) if (Names(text, Regex.Match(Text.When(_start + all + h), @"^\w+ \d+").Value)) return true;
                return false;
            }

            /// <summary>Ways in which a lord can't come any more.</summary>
            private (string What, Action<PartyRow> Falls)[] Losses() => new (string, Action<PartyRow>)[]
            {
                ("he is taken prisoner", p => { _parties.Remove(p); _captives.Add(new CaptiveRow { Hero = p.Leader, Name = p.Name, Holding = Dale, Faction = "player_k", Since = _hour }); }),
                ("he is dead", p => _parties.Remove(p)),
                ("he leads no party any more", p => { _parties.Remove(p); _unled.Add(new UnledRow { Hero = p.Leader, Name = p.Name, Holding = Town }); }),
                ("he is shut in at another castle by a siege", p => Shut(p)),
                ("he is shut in there by one nobody sees", p => Shut(p, Home, Hidden)),
                ("he gets an order that takes him elsewhere", p => Runner.Start(++_id, Order(p, "goto", Home))),
                ("he gets an order to besiege another place", p => Runner.Start(++_id, Order(p, "besiege", "castle_men")))
            };

            private void LostWhy()
            {
                foreach (string how in new[] { "gather", "besiege" })
                {
                    var texts = new List<string>();
                    foreach (var (what, falls) in Losses())
                    {
                        Musters(how);
                        Hours(2);
                        Heard();
                        falls(_a);
                        Hours(1);
                        List<Said> first = Of(Heard(), Lost);
                        Hours(9);
                        List<Said> later = Of(Heard(), Lost);
                        int all = how == "gather" ? WaitOfArmy : WaitOfSiege;
                        bool who = first.Count == 1 && first[0].Party == _me.Id && Names(first[0].Text, "Radbug") && !Names(first[0].Text, Hidden);
                        Check(who && later.Count == 0, "orders.named-lost: " + (how == "gather" ? "an army gathers" : "a lord waits before the siege") + " for Radbug and two others, and " + what + ": the agent is told in that very hour, once, who it is (" + Show(first.Concat(later)) + ")");
                        Check(first.Count == 1 && Until(first[0].Text, 3, all), "orders.named-lost: the same, " + (how == "gather" ? "an army" : "a siege") + ", " + what + ": and until when the others wait, " + (all - 3) + " more hours (" + Show(first) + ")");
                        texts.Add(first.Count == 1 && first[0].Place == (how == "gather" ? East : Dale) ? first[0].Text : "");
                    }
                    Check(texts.All(t => t.Length > 0), "contract, Messages: each of these names the meeting place, " + (how == "gather" ? "East Keep" : "Dale") + " (" + texts.Count(t => t.Length > 0) + " of " + texts.Count + ")");
                    string[] why = { texts[0], texts[3], texts[5] };
                    Check(why.All(t => t.Length > 0) && why.Distinct().Count() == 3 && Names(texts[3], "Home Keep"), "orders.named-lost: and why: taken, shut in at Home Keep and ordered elsewhere read each in its own way (" + string.Join(" / ", why) + ")");
                }
                // one after another, and all at once
                Musters("gather");
                Hours(2);
                Losses()[0].Falls(_a);
                Hours(3);
                Losses()[3].Falls(_b);
                Hours(3);
                List<Said> two = Of(Heard(), Lost);
                Check(two.Count == 2 && Names(two[0].Text, "Radbug") && Names(two[1].Text, "Lugdush"), "orders.named-lost: two of them, three hours apart: each is told when it happens (" + Show(two) + ")");
                Musters("gather");
                Hours(2);
                foreach (PartyRow p in new[] { _a, _b, _c }) Losses()[0].Falls(p);
                Hours(1);
                List<Said> every = Of(Heard(), Lost);
                Hours(8);
                List<Said> more = Of(Heard(), Lost);
                Check(every.Count >= 1 && every.Count <= 3 && new[] { "Radbug", "Lugdush", "Muzgash" }.All(n => every.Any(m => Names(m.Text, n))) && more.Count == 0, "orders.named-lost: all three at once: all three are named in that hour, and none again (" + Show(every.Concat(more)) + ")");
            }

            private void NotLost()
            {
                void None(string what, Func<int> set, Action falls, int before = 2)
                {
                    int id = set();
                    Hours(before);
                    Heard();
                    falls();
                    Hours(10);
                    List<Said> told = Of(Heard(), Lost);
                    Check(told.Count == 0, "orders.named-lost: " + what + ": nobody is told that a lord can't come (" + Show(told) + (Run(id) == null ? "; the order is gone" : "") + ")");
                }
                None("a lord he waits for is in a fight, after which he can come", () => Musters("gather"), () => InAFight(_a));
                None("a lord he waits for is inside a castle nobody besieges", () => Musters("gather"), () => { _a.X = 500; _a.Y = 600; _a.InSettlement = Home; });
                None("a lord he waits for gets the order to join him", () => Musters("gather"), () => Runner.Start(++_id, Order(_a, "join", target: _me.Id)));
                None("a lord he waits for gets the order to go to the meeting place", () => Musters("gather"), () => Runner.Start(++_id, Order(_a, "goto", East)));
                None("a lord he waits for before the siege has the order to besiege the same place", () => Musters("besiege"), () => Runner.Start(++_id, Order(_a, "besiege", Dale)));
                None("one who is no lord of this gathering is taken", () => { int id = Musters("gather"); Ours("other", "Shagrat", 560, 640); return id; }, () => Losses()[0].Falls(_parties.First(p => p.Id == "p_other")));
                // the meeting place itself is besieged, with the leader and one of his lords inside
                None("the meeting place is besieged, and he is shut in there with one of the lords", () => { int id = Musters("gather"); _me.InSettlement = East; _a.X = 700; _a.Y = 600; _a.InSettlement = East; return id; }, () => { Shut(_a, East); });
                None("he is inside the meeting place, a lord he waits for rides in, and in that very hour the siege of it begins", () => { int id = Musters("gather"); _me.InSettlement = East; return id; }, () => Shut(_a, East));
                // the lords a guard or a harasser names ride with him
                foreach (string tool in new[] { "defend", "harass" })
                    None("a lord who rides with a " + (tool == "defend" ? "guard" : "harasser") + " is taken", () =>
                    {
                        Fresh();
                        _me.X = tool == "defend" ? 700 : 600;
                        _me.Y = tool == "defend" ? 600 : 508;
                        _a = Ours("a", "Radbug", _me.X, _me.Y + 2);
                        ToolOrder o = Order(_me, tool, tool == "defend" ? East : Dale, lords: new[] { _a.Id });
                        o.Places.Add(tool == "defend" ? East : Town);
                        if (tool == "harass") o.Settings["raids"] = 0;
                        return Give(o);
                    }, () => Losses()[0].Falls(_a));
                // the wait before the siege is over
                None("the lords have come and the siege is laid; then one of them is taken", () =>
                {
                    int id = Musters("besiege");
                    foreach (PartyRow p in new[] { _a, _b, _c }) p.Y = 503;
                    Hours(2);
                    Camp(_me);
                    return id;
                }, () => Losses()[0].Falls(_a), 3);
                None("he has waited his six hours before the siege, laid it with those who came, and one who never came is taken", () =>
                {
                    int id = Musters("besiege", ("wait_hours", 6));
                    _b.Y = _c.Y = 503;
                    Hours(8);
                    Camp(_me, _b, _c);
                    return id;
                }, () => Losses()[0].Falls(_a), 3);
            }

            private void LostOnce()
            {
                foreach (bool after in new[] { true, false })
                {
                    Musters("gather");
                    Hours(2);
                    if (after) { Losses()[0].Falls(_a); Hours(1); }
                    List<Said> before = Of(Heard(), Lost);
                    Loaded();
                    if (!after) { Hours(1); Losses()[0].Falls(_a); }
                    Hours(12);
                    List<Said> told = Of(Heard(), Lost);
                    Check(after ? before.Count == 1 && told.Count == 0 : before.Count == 0 && told.Count == 1 && Names(told[0].Text, "Radbug"), "orders.named-lost: a save is loaded " + (after ? "after a lord was lost and told of: not told again" : "before he is lost: told once") + " (" + Show(before.Concat(told)) + ")");
                }
            }

            private void LostOwn()
            {
                foreach (var (what, falls) in Losses().Take(5))
                {
                    Musters("own");
                    Hours(2);
                    Heard();
                    falls(_a);
                    Hours(1);
                    List<Said> first = Of(Heard(), Lost);
                    Hours(9);
                    List<Said> later = Of(Heard(), Lost);
                    Check(first.Count == 1 && first[0].Party == _me.Id && Names(first[0].Text, "Radbug") && !Names(first[0].Text, Hidden) && later.Count == 0, "orders.named-lost: lords gather by an order an agent has written itself, and " + what + ": the agent is told in that very hour, once (" + Show(first.Concat(later)) + ")");
                }
                // one who is at its place already isn't waited for
                Musters("own");
                _a.X = 700;
                _a.Y = 601;
                Hours(3);
                Heard();
                Losses()[0].Falls(_a);
                Hours(9);
                List<Said> none = Of(Heard(), Lost);
                Check(none.Count == 0, "orders.named-lost: the same, and he was at its place already when he is taken: he isn't one it waits for (" + Show(none) + ")");
            }

            // ---------- the language ----------

            private static object Asked(int id, World w, string words)
            {
                try { return Expr.Parse(words).Eval(Runner.ScopeOf(id, w)); }
                catch (Exception e) { return "can't be asked: " + (e.InnerException ?? e).Message; }
            }

            private static string Value(object v) => v == null ? "none" : v is double d ? d.ToString("#,0.###", CultureInfo.InvariantCulture) : v.ToString();

            private void WhoCanCome()
            {
                bool Is(object v, double n) => v is double d && Math.Abs(d - n) < 0.01;
                bool None(object v) => v == null || v is string s && (s.Length == 0 || string.Equals(s, "none", StringComparison.OrdinalIgnoreCase));
                foreach (string how in new[] { "gather", "besiege", "own" })
                {
                    int id = Musters(how);
                    Hours(1);
                    object can = Asked(id, Now(), "lords_can_come()"), lost = Asked(id, Now(), "lost_text()");
                    Check(Is(can, 3) && None(lost), "contract, lords_can_come and lost_text: " + how + ", three lords named and all can come: 3, and none (" + Value(can) + ", " + Value(lost) + ")");
                    Losses()[0].Falls(_a);
                    Hours(1);
                    can = Asked(id, Now(), "lords_can_come()");
                    lost = Asked(id, Now(), "lost_text()");
                    Check(Is(can, 2) && Names(lost as string, "Radbug") && !Names(lost as string, "Lugdush"), "contract, lords_can_come and lost_text: " + how + ", one is taken: 2, and his name (" + Value(can) + ", " + Value(lost) + ")");
                    Shut(_b);
                    Runner.Start(++_id, Order(_c, "goto", Home));
                    Hours(1);
                    can = Asked(id, Now(), "lords_can_come()");
                    lost = Asked(id, Now(), "lost_text()");
                    Check(Is(can, 0) && Names(lost as string, "Radbug", "Lugdush", "Muzgash"), "orders.cant-come: " + how + ", another is shut in and the third sent elsewhere: 0, and all three names (" + Value(can) + ", " + Value(lost) + ")");
                }
                int army = Musters("gather");
                _a.Attached = true;
                _a.X = 700;
                _a.Y = 600;
                InAFight(_b);
                Hours(1);
                object there = Asked(army, Now(), "lords_can_come()");
                Check(Is(there, 3), "contract, lords_can_come: one is there, one in a fight and one on his way: all three count (" + Value(there) + ")");
            }

            private void CanBring()
            {
                // the camp before East Keep; inside, its garrison of 600 and Muzgash's 300
                PartyRow Besieged(double camp, double inside = 300)
                {
                    Fresh(690, 640);
                    PartyRow f = Enemy("sieger", "Halbarad", 701, 602, camp);
                    f.Besieging = East;
                    f.Doing = "BesiegeSettlement";
                    _besieged[East] = f.Id;
                    if (inside > 0) Ours("in", "Muzgash", 700, 600, inside).InSettlement = East;
                    _me.Strength = 400;
                    return f;
                }
                void Brings(string what, int id, double want, double camp)
                {
                    World w = Now();
                    object all = Asked(id, w, "can_bring(\"" + East + "\")"), odds = Asked(id, w, "can_bring_odds(\"" + East + "\")");
                    if (!(all is double)) { all = Asked(id, w, "can_bring(at)"); odds = Asked(id, w, "can_bring_odds(at)"); }
                    Check(all is double a && Math.Abs(a - want) <= 0.01 * want + 1, "orders.can-bring: " + what + ": " + want + " (" + Value(all) + ")");
                    Check(odds is double o && Math.Abs(o - camp / want) <= 0.02 * camp / want + 0.005, "contract, can_bring_odds: " + what + ": their " + camp + " are " + Math.Round(camp / want, 2).ToString(CultureInfo.InvariantCulture) + " of it (" + Value(odds) + ")");
                }
                int Relieves(PartyRow p, string at = East) { Runner.Start(++_id, Order(p, "relieve", at, settings: ("strike_at", 0.3))); return _id; }
                Besieged(9000);
                int run = Give(Order(_me, "relieve", East));
                Brings("he alone, against a camp the defenders don't come out at", run, 400, 9000);
                PartyRow far = Ours("far", "Radbug", 60, 900, 500);
                Relieves(far);
                Brings("and Radbug's 500, sent to break that siege from the other end of the world", run, 900, 9000);
                Ours("idle", "Lugdush", 690, 645, 800);
                PartyRow else_ = Ours("else", "Shagrat", 690, 650, 700);
                Relieves(else_, Town);
                Brings("two others close by, one without an order and one sent to another place, bring nothing", run, 900, 9000);
                PartyRow gatherer = Ours("gatherer", "Bolg", 600, 640, 350);
                Leads(gatherer);
                Runner.Start(++_id, Order(gatherer, "gather", Town, lords: new[] { "p_nobody" }, then: JObject.Parse("{\"do\": \"relieve\", \"at\": \"" + East + "\"}")));
                Brings("and Bolg's 350, who gathers for it", run, 1250, 9000);
                PartyRow other = Ours("other", "Gorbag", 600, 650, 330);
                Leads(other);
                Runner.Start(++_id, Order(other, "gather", Town, lords: new[] { "p_nobody" }, then: JObject.Parse("{\"do\": \"goto\", \"at\": \"" + Home + "\"}")));
                Brings("one who gathers for something else brings nothing", run, 1250, 9000);
                Shut(far);
                Brings("Radbug is shut in elsewhere: he can't come any more, and doesn't count", run, 750, 9000);
                foreach (var (camp, want) in new[] { (800d, 1300d), (950d, 400d) })
                {
                    Besieged(camp);
                    run = Give(Order(_me, "relieve", East, settings: ("strike_at", 0.3)));
                    Brings("he with 400, the 900 inside, and a camp of " + camp + ": the defenders would " + (want > 400 ? "" : "not ") + "come out", run, want, camp);
                }
                // enough only with one who is still far away
                Besieged(1050);
                run = Give(Order(_me, "relieve", East, settings: ("strike_at", 0.3)));
                Relieves(Ours("far", "Radbug", 60, 900, 500));
                Brings("with Radbug's 500 from the other end of the world the 900 inside would come out at a camp of 1,050", run, 1800, 1050);
            }

            // ---------- besiege.storm-allowed, besiege.storm-not-begun ----------

            /// <summary>Our camp stands before Dale from this hour on, that lord its leader and the others in it; its preparations take 200 hours, so nobody thinks of a storm yet.</summary>
            private void Camp(PartyRow leader, params PartyRow[] others)
            {
                foreach (PartyRow p in others.Concat(new[] { leader })) Joins(p);
                _siege = new SiegeRow
                {
                    Settlement = Dale, Besieger = leader.Id, BesiegerFaction = "orcs", StartHours = _hour, Prep = 0, PrepRate = 0.005f, WallLevel = 1, Advantage = 1, Defenders = 100, DefenderMen = 100, AttackerMorale = 80,
                    WallSections = new List<float> { 1, 1 }, WallSectionHp = 1000
                };
            }

            private static void Joins(PartyRow p) { p.X = 600; p.Y = 503; p.InSettlement = null; p.Besieging = p.TargetSettlement = Dale; p.Doing = "BesiegeSettlement"; }

            /// <summary>The camp could storm: its preparations are done, and both stretches of wall are down or still stand.</summary>
            private void Ready(bool down = true)
            {
                _siege.Prep = 1;
                _siege.PrepRate = 0;
                _siege.WallsDown = down;
                _siege.WallShare = down ? 0 : 1;
                _siege.WallSections = new List<float> { down ? 0 : 1, down ? 0 : 1 };
                _siege.Defenders = _siege.DefenderMen = 300;
            }

            /// <summary>He besieges Dale with 1,000 men by that order, and our camp has stood three hours. What was told so far no longer counts, and the hours run from now.</summary>
            private int Camped(params (string, double)[] settings)
            {
                Fresh(600, 504);
                _me.Strength = _me.Men = 1000;
                var all = settings.ToList();
                if (!all.Any(s => s.Item1 == "relief_ratio")) all.Add(("relief_ratio", 5));
                int id = Give(Order(_me, "besiege", Dale, settings: all.ToArray()));
                Hours(1);
                Camp(_me);
                Hours(3);
                Heard();
                _start = _hour;
                return id;
            }

            private void Adjust(int id, string name, double value) =>
                Runner.Adjust(id, new Dictionary<string, double> { [name] = value }, new AgentChannel.AgentOrder { Poke = -1, File = "begun-" + id + "-" + _hour, Lord = _me.Leader, Do = "adjust", Received = DateTime.Now });

            private World.StormCheckResult Ahead() => Now().StormCheck(Dale);

            /// <summary>An enemy so strong and so near that the storm guard holds a storm: he could be there after some hours of it.</summary>
            private PartyRow Threat(string name = "Halbarad", double strength = 9000) => Enemy("threat", name, 620, 500, strength);

            /// <summary>The enemy's realm has another castle, so near that all its lords could come before a storm's end.</summary>
            private void Realm() => _more = s =>
            {
                Add(s, Place("castle_hill", "Amon Sul", "castle", "player_k", 612, 500, 300));
                s.SettlementById["castle_men"].Faction = "orcs";   // or it would be their farthest
            };

            private void StormHeld()
            {
                // the guard: allowed by a number the agent has changed, though it knew of the guard
                int id = Camped(("storm_whole_realm", 2));
                Ready();
                PartyRow foe = Threat();
                Hours(2);
                bool held = _storm.TryGetValue(_me.Id, out StormRule rule) && rule?.Hold == true;
                Heard();
                _start = _hour;
                Adjust(id, "storm_ratio", 1);
                Hours(20);
                List<Said> told = Of(Heard(), NoStorm);
                Check(held && Due(told) && told[0].Reason == "guard" && told[0].Party == _me.Id && Names(told[0].Text, "Dale"), "besiege.storm-not-begun: the agent has changed a number of the storm, and the storm guard goes on holding it: six hours later it is told, once, though it had heard of the guard (" + (held ? "" : "the guard doesn't hold it; ") + Show(told) + ")");
                Check(told.Count == 1 && Names(told[0].Text, "Halbarad") && Number(told[0].Text, foe.Strength, 100), "besiege.held-why: with the strongest of those who could come, Halbarad, and their strength, 9,000 (" + Show(told) + ")");
                // whole realms
                id = Camped(("storm_guard", 0));
                Ready();
                Realm();
                Hours(2);
                held = _storm.TryGetValue(_me.Id, out rule) && rule?.Hold == true;
                Heard();
                _start = _hour;
                Adjust(id, "storm_ratio", 1);
                Hours(20);
                told = Of(Heard(), NoStorm);
                Check(held && Due(told) && told[0].Reason == "realms", "besiege.storm-not-begun: the camp holds the storm because the whole realm could come, and the agent changes another number of it: six hours later it is told that this still holds it (" + (held ? "" : "nothing holds it; ") + Show(told) + ")");
                // the order's own rule: the walls still stand
                id = Camped(("storm_guard", 0), ("storm_whole_realm", 0));
                Ready(false);
                Adjust(id, "storm_whole_realm", 2);
                Hours(20);
                told = Of(Heard(), NoStorm);
                Check(Due(told) && told[0].Reason == "rule", "besiege.storm-not-begun: the agent lets the camp storm, but its order waits for the walls to come down: six hours later it is told that this is what it waits for (" + Show(told) + ")");
                // the leader: another leads the camp now
                foreach (bool orders in new[] { false, true })
                {
                    id = Camped(("storm_guard", 0), ("storm_whole_realm", 1));
                    Ready();
                    Adjust(id, "storm_whole_realm", 2);
                    PartyRow boss = Ours("boss", "Shagrat", 600, 503, 3000);
                    Joins(boss);
                    _siege.Besieger = boss.Id;
                    if (orders) Runner.Start(++_id, Order(boss, "besiege", Dale, settings: new[] { ("storm", 2d), ("relief_ratio", 5) }));
                    Hours(20);
                    told = Of(Heard(), NoStorm);
                    Check(told.Count <= 1 && told.All(m => m.Reason == "leader" && Names(m.Text, "Shagrat")) && (orders || Due(told)), "besiege.storm-not-begun: the agent lets the camp storm, and in the same hour Shagrat, " + (orders ? "told not to storm" : "without a siege order") + ", takes its lead: " + (orders ? "if it is told, then" : "six hours later it is told, once,")
                          + " that he leads it (" + Show(told) + ")");
                }
            }

            private void StormAllowed()
            {
                // nothing holds it, and its rule is met: allowed without a word from the agent
                Camped(("storm_guard", 0), ("storm_whole_realm", 2));
                Ready();
                Hours(20);
                List<Said> told = Of(Heard(), NoStorm);
                Check(Due(told) && told[0].Reason == null, "besiege.storm-allowed: the walls are down and nothing holds the storm, and still nobody fights it: told once, six hours after the rule was met, with no reason, for none is known (" + Show(told) + ")");
                foreach (var (what, set, name, value) in new (string, (string, double)[], string, double)[]
                {
                    ("the camp holds the storm by the guard, and the agent changes nothing", new (string, double)[] { ("storm_whole_realm", 2) }, null, 0), ("it changes relief_ratio, which is no number of the storm", new (string, double)[] { ("storm_whole_realm", 2) }, "relief_ratio", 4),
                    ("it changes trebuchets, which is none either", new (string, double)[] { ("storm_whole_realm", 2) }, "trebuchets", 2), ("it sets storm to 2, nobody storms", new (string, double)[] { ("storm_whole_realm", 2) }, "storm", 2)
                })
                {
                    int id = Camped(set);
                    Ready();
                    Threat();
                    Hours(1);
                    if (name != null) Adjust(id, name, value);
                    Hours(20);
                    told = Of(Heard(), NoStorm);
                    Check(told.Count == 0, "besiege.storm-allowed: " + what + ": the storm was never allowed, and nobody is told that it hasn't begun (" + Show(told) + ")");
                }
                int none = Camped(("storm", 2));
                Ready();
                Adjust(none, "storm_guard", 0);
                Hours(20);
                told = Of(Heard(), NoStorm);
                Check(told.Count == 0, "besiege.storm-allowed: by its order nobody storms, and the agent switches the guard off: the camp isn't free to storm, and nobody is told (" + Show(told) + ")");
                // the numbers changed by the order given again
                foreach (bool storm in new[] { true, false })
                {
                    int id = Camped(("storm_whole_realm", 2));
                    Ready();
                    Threat();
                    Hours(2);
                    Heard();
                    _start = _hour;
                    Runner.GivenAgain(id, Order(_me, "besiege", Dale, settings: new[] { ("storm_whole_realm", 2d), storm ? ("storm_ratio", 1) : ("trebuchets", 2), ("relief_ratio", 5) }));
                    Hours(20);
                    told = Of(Heard(), NoStorm);
                    Check(storm ? Due(told) && told[0].Reason == "guard" : told.Count == 0, "besiege.storm-allowed: the agent gives the siege order again, with another number " + (storm ? "of the storm: it lets it storm, and is told that the guard holds it" : "that has nothing to do with the storm: nobody is told") + " (" + Show(told) + ")");
                }
            }

            private void StormWhen()
            {
                foreach (int begins in new[] { 1, 4, 5 })
                {
                    Camped(("storm_guard", 0), ("storm_whole_realm", 2));
                    Ready();
                    Hours(24, h => { if (h == begins) { _siege.Storming = true; _siege.CampBattle = "storm"; _me.InBattle = true; } if (h == begins + 9) { _siege.Storming = false; _siege.CampBattle = null; _me.InBattle = false; } });
                    List<Said> told = Of(Heard(), NoStorm).Where(m => m.Hour <= begins + 9).ToList();
                    Check(told.Count == 0, "besiege.storm-not-begun: the storm begins " + begins + (begins == 1 ? " hour" : " hours") + " after it was allowed: nobody is told that it hasn't (" + Show(told) + ")");
                }
                // over a load, before and after it was told
                Camped(("storm_guard", 0), ("storm_whole_realm", 2));
                Ready();
                Hours(3);
                Loaded();
                Hours(5);
                List<Said> first = Of(Heard(), NoStorm);
                Loaded();
                Hours(20);
                List<Said> later = Of(Heard(), NoStorm);
                Check(Due(first) && later.Count == 0, "besiege.storm-not-begun: a save is loaded in the third hour after it was allowed, and another in the eighth: told once, six hours after it was allowed (" + Show(first.Concat(later)) + ")");
            }

            private void StormWhose()
            {
                // a camp I lead: no order decides there, so what was allowed is told of by the order it was allowed to
                foreach (bool adjusts in new[] { true, false })
                {
                    int id = Camped(("storm_guard", 0), ("storm_whole_realm", 1));
                    PartyRow boss = Ours("boss", "Aragorn", 600, 503, 3000);
                    Joins(boss);
                    _siege.Besieger = boss.Id;
                    _more = s => s.PlayerParty = boss.Id;
                    Ready();
                    Hours(1);
                    if (adjusts) Adjust(id, "storm_whole_realm", 2);
                    Hours(20);
                    List<Said> mine = Of(Heard(), NoStorm);
                    Check(adjusts ? Due(mine, 1) && mine[0].Reason == "leader" && mine[0].Party == _me.Id : mine.Count <= 1 && mine.All(m => m.Reason == "leader"), "besiege.leader-decides: I lead that camp myself, and no order of ours decides on its storm: "
                          + (adjusts ? "the agent lets it storm by a lord's order there, and six hours later that order tells, once, that it hasn't begun and that the leader decides" : "nobody let it storm; if anything is told, then that the leader decides") + " (" + Show(mine) + ")");
                }
                // two orders in one camp: the leader's tells, and it alone
                Camped(("storm_guard", 0), ("storm_whole_realm", 2));
                PartyRow other = Ours("other", "Radbug", 600, 503, 500);
                Joins(other);
                Runner.Start(++_id, Order(other, "besiege", Dale, settings: new[] { ("storm_guard", 0d), ("storm_whole_realm", 2), ("relief_ratio", 5) }));
                Ready();
                Hours(20);
                List<Said> told = Of(Heard(), NoStorm);
                Check(Due(told) && told[0].Party == _me.Id, "besiege.storm-not-begun: two lords in that camp have siege orders: it is told once, by the order of its leader (" + Show(told) + ")");
                // the siege order itself has begun long ago
                Camped();
                Hours(30);
                List<Said> begun = Of(Heard(), NotBegun);
                Check(begun.Count == 0, "orders.not-set-out: a camp stands: the siege order has begun (" + Show(begun) + ")");
            }

            // ---------- besiege.camp-attacked ----------

            private const string Attacked = "camp_attacked";

            /// <summary>
            /// Halbarad with 1,300 men, 1,700 strong, and Grishnakh with 800, 1,000 strong, are in a battle at that place, of that kind. The game names the place of some battles outside the walls and
            /// not of others (at: null), so where it is must be known without.
            /// </summary>
            private BattleRow AtCamp(string kind, bool weAttack = false, string at = Dale)
            {
                PartyRow foe = _parties.FirstOrDefault(p => p.Name == "Halbarad") ?? Enemy("foe", "Halbarad", _me.X, _me.Y, 1700);
                foe.Men = 1300;
                _me.Men = 800;
                BattleRow b = Fight(_me, foe, kind);
                if (weAttack) { (b.Attackers, b.Defenders) = (b.Defenders, b.Attackers); b.Key = b.Key.Replace(foe.Id, _me.Id); }
                b.Settlement = at;
                _battles.Add(b);
                if (_siege != null) { _siege.CampBattle = kind == "siege" ? "storm" : kind == "sally" ? "sally" : "outside"; _siege.Storming = kind == "siege"; }
                return b;
            }

            private void Over()
            {
                _battles.Clear();
                foreach (PartyRow p in _parties) p.InBattle = false;
                if (_siege != null) { _siege.CampBattle = null; _siege.Storming = false; }
            }

            private void CampAttacked()
            {
                bool Numbers(Said m) => new[] { 800d, 1300, 1000, 1700 }.All(n => Number(m.Text, n, 0.02 * n));
                (string, double)[] quiet = { ("storm_guard", 0), ("storm_whole_realm", 2), ("storm", 2) };
                foreach (var (what, kind, at, inside) in new[] { ("a relief attacks our camp", "siege_outside", Dale, false), ("a relief attacks our camp, and the game doesn't name the place", "siege_outside", null, false), ("the defenders come out at our camp", "sally", Dale, true) })
                {
                    Camped(quiet);
                    AtCamp(kind, at: at);
                    if (inside) _parties.First(p => p.Name == "Halbarad").InSettlement = Dale;
                    Hours(1);
                    List<Said> first = Of(Heard(), Attacked);
                    Hours(12);
                    List<Said> later = Of(Heard(), Attacked);
                    Check(first.Count == 1 && later.Count == 0 && first[0].Party == _me.Id && first[0].Reason == null, "besiege.camp-attacked: " + what + ": the agent is told in that very hour, once in thirteen, by its leader's name (" + Show(first.Concat(later)) + ")");
                    Check(first.Count == 1 && Names(first[0].Text, "Halbarad") && Numbers(first[0]), "besiege.camp-attacked: the same: with who attacks, Halbarad, the men of both sides, 1,300 and 800, and their strength, 1,700 and 1,000 (" + Show(first) + ")");
                    Over();
                    Hours(3);
                    AtCamp(kind, at: at);
                    Hours(3);
                    List<Said> second = Of(Heard(), Attacked);
                    Check(second.Count == 1, "besiege.camp-attacked: " + what + ", is beaten off and comes again three hours later: another battle, told once too (" + Show(second) + ")");
                }
                // our own storm, and one that a relief turns into a battle outside the walls, whose place the game no longer names
                Camped(("storm_guard", 0), ("storm_whole_realm", 2));
                Ready();
                BattleRow storm = AtCamp("siege", weAttack: true);
                Hours(4);
                List<Said> own = Of(Heard(), Attacked);
                storm.Kind = "siege_outside";
                storm.Settlement = null;
                _siege.CampBattle = "outside";
                _siege.Storming = false;
                Hours(1);
                List<Said> turned = Of(Heard(), Attacked);
                Hours(6);
                List<Said> after = Of(Heard(), Attacked);
                Check(own.Count == 0, "besiege.camp-attacked: our own storm is no attack on the camp: nobody is told (" + Show(own) + ")");
                Check(turned.Count == 1 && after.Count == 0, "besiege.camp-attacked: a relief joins that storm, and it becomes a battle outside the walls: told then, once (" + Show(turned.Concat(after)) + ")");
                // a camp I lead, one whose leader has no order, and one of orders from before
                foreach (string whose in new[] { "I lead that camp myself", "nobody in that camp has an order", "the siege order there comes out of a save from before" })
                {
                    Camped(quiet);
                    string leader = _me.Id;
                    if (whose.Contains("save")) Loaded(true);
                    else
                    {
                        PartyRow boss = Ours("boss", whose[0] == 'I' ? "Aragorn" : "Shagrat", 600, 503, 3000);
                        Joins(boss);
                        _siege.Besieger = leader = boss.Id;
                        if (whose[0] == 'I') _more = s => s.PlayerParty = boss.Id;
                        else foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test: let go");
                    }
                    Hours(2);
                    Heard();
                    AtCamp("siege_outside");
                    Hours(6);
                    List<Said> told = Of(Heard(), Attacked);
                    Check(told.Count == 1 && told[0].Party == leader, "besiege.camp-attacked: " + whose + ": the agent is told of the battle all the same, once (" + Show(told) + ")");
                }
                // no camp of ours
                foreach (string whose in new[] { "an enemy's camp before our castle", "an ally's camp before Dale" })
                {
                    bool ally = whose.StartsWith("an ally");
                    Fresh(ally ? 600 : 700, 503 + (ally ? 0 : 100));
                    Give(Order(_me, "hold"));
                    if (ally)
                    {
                        PartyRow friend = Put(Lord("ally", "Khamul", "dg", 600, 503, 2000));
                        Camp(friend);
                        _siege.BesiegerFaction = "dg";
                        _more = s => { s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" }, Allies = { "orcs" } }; s.FactionNames["dg"] = "Dol Guldur"; s.Factions["orcs"].Allies.Add("dg"); s.Factions["player_k"].AtWar.Add("dg"); };
                    }
                    else
                    {
                        PartyRow sieger = Enemy("foe", "Halbarad", 701, 602, 1700);
                        sieger.Besieging = East;
                        sieger.Doing = "BesiegeSettlement";
                        _besieged[East] = sieger.Id;
                    }
                    Hours(1);
                    AtCamp("siege_outside", weAttack: !ally, at: ally ? Dale : East);
                    Hours(6);
                    List<Said> none = Of(Heard(), Attacked);
                    Check(none.Count == 0, "besiege.camp-attacked: a battle at " + whose + ", with a lord of ours in it: no camp of ours, nobody is told (" + Show(none) + ")");
                }
                // and one in the open, by a lord of ours who besieges nothing
                Fresh();
                Give(Order(_me, "hold"));
                AtCamp("field", at: null);
                Hours(6);
                List<Said> field = Of(Heard(), Attacked);
                Check(field.Count == 0, "besiege.camp-attacked: a battle in the open field: nobody is told that a camp is attacked (" + Show(field) + ")");
            }

            // ---------- orders from before ----------

            private static readonly HashSet<string> OfOrders = new HashSet<string>
            {
                "tool", "lord", "lord_name", "party", "at", "target", "why", "source", "words", "by_itself", "realm", "lords", "places", "settings", "then", "poke"
            };
            private static readonly HashSet<string> OfRuns = new HashSet<string>
            {
                "id", "owner", "realm", "def", "order", "settings", "memory", "finished", "stand", "going_back", "guard_due", "next", "on_guard", "nowhere", "guard_refused", "guard_from", "from_camp", "shelter_reach", "shelter_floor", "supply_best",
                "supply_best_at", "food_bought", "hungry_since", "hungry_men", "hungry_told", "raid_told", "detour_until", "detour_tried", "detour_x", "detour_y", "close_on", "struck", "close_since", "state", "state_since", "started", "move_since", "current",
                "pending", "shelter", "shelter_from", "supply_at", "running", "aside_since", "relief_of", "relief_target", "siege_left", "sally", "steps", "last_step", "still_x", "still_y", "still_since", "stall_told", "call_back_day", "day_call_backs",
                "slow_hours", "held", "idle_at", "idle_since", "food_start_items", "food_start_days", "camp_food_told"
            };
            private static readonly string[] NewOptions = { "pull_back", "near_hours", "food_home", "ask_hours", "stand_hours" };
            private static readonly string[] OwnMemory = { "(hours aside)", "(enemy last seen)", "(changed)" };

            private static void Only(JObject of, ICollection<string> known) { foreach (JProperty p in of.Properties().Where(p => !known.Contains(p.Name)).ToList()) p.Remove(); }

            /// <summary>A run's record as the code from before wrote it: its fields, its options, and for the three orders that have new ones the definition they had.</summary>
            private static void Age(JObject run)
            {
                Only(run, OfRuns);
                Only((JObject)run["order"], OfOrders);
                foreach (JToken numbers in new[] { run["settings"], run["order"]["settings"] }) foreach (string k in NewOptions) (numbers as JObject)?.Remove(k);
                string name = (string)run["def"]["name"];
                if ((string)run["def"]["author"] == "ours" && Old.TryGetValue(name, out string packed)) run["def"]["json"] = Unpacked(packed);
                var had = new HashSet<string>((JObject.Parse((string)run["def"]["json"])["init"] as JObject ?? new JObject()).Properties().Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
                JObject def = JObject.Parse((string)run["def"]["json"]);
                foreach (JObject st in ((JObject)def["states"]).Properties().Select(p => p.Value).OfType<JObject>())
                    foreach (JObject when in (st["when"] as JArray ?? new JArray()).OfType<JObject>())
                        if (when["set"] is JObject set) foreach (JProperty p in set.Properties()) had.Add(p.Name.Split('[')[0]);
                if (run["memory"] is JObject memory) foreach (JProperty p in memory.Properties().Where(p => !had.Contains(p.Name) && !OwnMemory.Contains(p.Name)).ToList()) p.Remove();
            }

            private void FromBefore()
            {
                List<Said> New() => Heard().Where(m => m.News != null).ToList();
                void Nothing(string what, Action set, int hours = 30)
                {
                    set();
                    Loaded(true);
                    Heard();
                    Hours(hours);
                    List<Said> first = New();
                    Loaded();
                    Hours(12);
                    List<Said> later = New();
                    Check(first.Count == 0 && later.Count == 0, "contract, an order from before: " + what + ": nothing new is told of it in " + hours + " hours, nor after it was saved and loaded once more (" + Show(first.Concat(later)) + ")");
                }
                Nothing("a ride on which he never sets out", () => { Fresh(); Give(Order(_me, "goto", East)); Hours(2); });
                Nothing("an attack on which he never sets out", () => { Fresh(); PartyRow foe = Enemy("foe", "Halbarad", 600, 660); Give(Order(_me, "engage", target: foe.Id)); Hours(2); });
                Nothing("a siege for which he never sets out", () => { Fresh(); Give(Order(_me, "besiege", Dale)); Hours(2); });
                Nothing("an agent's own order on which he never sets out", () => { Fresh(); Give(OwnOrder(Rides, _me, East)); Hours(2); });
                Nothing("a gathering to which nobody comes, and one of its lords is taken", () => { Musters("gather"); InAFight(_a); InAFight(_b); Hours(2); });
                foreach (string how in new[] { "gather", "besiege", "own" })
                {
                    Musters(how);
                    Hours(2);
                    Loaded(true);
                    Heard();
                    Losses()[0].Falls(_a);
                    Losses()[3].Falls(_b);
                    Hours(10);
                    List<Said> lost = New();
                    Check(lost.Count == 0, "contract, an order from before: " + how + ", and two of its lords can't come any more: nothing new is told of it (" + Show(lost) + ")");
                }
                Nothing("a storm that its rule allows and nobody fights", () => { Camped(("storm_guard", 0), ("storm_whole_realm", 2)); Ready(); });
                int id = Camped(("storm_whole_realm", 2));
                Ready();
                Threat();
                Hours(1);
                Loaded(true);
                Heard();
                Adjust(id, "storm_ratio", 1);
                Hours(20);
                List<Said> storm = New();
                Check(storm.Count == 0, "contract, an order from before: a storm the agent allows after the load, and the guard holds it: nothing new is told of it (" + Show(storm) + ")");
                // given again it is an order of today
                Fresh();
                Give(Order(_me, "goto", East));
                Hours(2);
                Loaded(true);
                Hours(20);
                Heard();
                Give(Order(_me, "goto", Home));
                Hours(9);
                List<Said> anew = Of(Heard(), NotBegun);
                Check(Due(anew), "orders.older-version: a new order after that load is one of today's, and its beginning is watched (" + Show(anew) + ")");
            }

            // ---------- wakes.not-begun ----------

            private void Lanes()
            {
                foreach (var (news, want) in new[] { (NotBegun, WakeRules.Digest), (NoStorm, WakeRules.Digest), ("storm_begun", WakeRules.Digest), (Lost, WakeRules.Wait), (Attacked, WakeRules.Now) })
                    foreach (string text in new[] { "Grishnakh's order hasn't begun.", "A relief is coming to Dale: 3 enemy lords and armies within 15 of it.", "" })
                    {
                        string lane = Begun.Lane(news, text);
                        Check(lane == want, (news == Attacked || news == Lost ? "contract, Messages" : "wakes.not-begun") + ": a message of the kind " + news + " comes in the lane " + want + ", whatever its words are (" + (lane ?? "a message has no kind") + "; \"" + text + "\")");
                    }
            }

            // ---------- as before ----------

            /// <summary>Marks taken from the code as it was ("facts": moves, storm rules, ends and how many messages; "words": what they said).</summary>
            private static readonly Dictionary<string, string> Marks = new Dictionary<string, string>
            {
                ["new/facts/0"] = "2f36b2b211e9",
                ["new/words/0"] = "1e14ded82820",
                ["new/facts/1"] = "d0142a13cd43",
                ["new/words/1"] = "081be987cdf6",
                ["new/facts/2"] = "b5dcd3e62842",
                ["new/words/2"] = "5777c7021e4f",
                ["new/facts/3"] = "d721a91af542",
                ["new/words/3"] = "eea84cc483ba",
                ["new/facts/4"] = "c37dcbf4a73c",
                ["new/words/4"] = "2533854332a6",
                ["new/facts/5"] = "380bbde8f787",
                ["new/words/5"] = "09d1ab27e8b2",
                ["new/facts/6"] = "a7dce11b17c2",
                ["new/words/6"] = "0290fea1afe7",
                ["new/facts/7"] = "9d64c55e00f0",
                ["new/words/7"] = "5bfbdf25cb57",
                ["new/facts/8"] = "6c098f5b8ebb",
                ["new/words/8"] = "33935d3d97ec",
                ["new/facts/9"] = "4bd664c9f1a7",
                ["new/words/9"] = "10fbbf655cde",
                ["new/facts/10"] = "54d74b4d0504",
                ["new/words/10"] = "9ae7bf71328a",
                ["new/facts/11"] = "ffc47c1ab415",
                ["new/words/11"] = "002720ab029c",
                ["saved/facts/0"] = "2f36b2b211e9",
                ["saved/words/0"] = "1e14ded82820",
                ["saved/facts/1"] = "d0142a13cd43",
                ["saved/words/1"] = "081be987cdf6",
                ["saved/facts/2"] = "b5dcd3e62842",
                ["saved/words/2"] = "5777c7021e4f",
                ["saved/facts/3"] = "d721a91af542",
                ["saved/words/3"] = "eea84cc483ba",
                ["saved/facts/4"] = "c37dcbf4a73c",
                ["saved/words/4"] = "2533854332a6",
                ["saved/facts/5"] = "380bbde8f787",
                ["saved/words/5"] = "09d1ab27e8b2",
                ["saved/facts/6"] = "a7dce11b17c2",
                ["saved/words/6"] = "0290fea1afe7",
                ["saved/facts/7"] = "9d64c55e00f0",
                ["saved/words/7"] = "5bfbdf25cb57",
                ["saved/facts/8"] = "6c098f5b8ebb",
                ["saved/words/8"] = "33935d3d97ec",
                ["saved/facts/9"] = "4bd664c9f1a7",
                ["saved/words/9"] = "10fbbf655cde",
                ["saved/facts/10"] = "54d74b4d0504",
                ["saved/words/10"] = "9ae7bf71328a",
                ["saved/facts/11"] = "ffc47c1ab415",
                ["saved/words/11"] = "002720ab029c",
            };

            private static string Mark(string text)
            {
                using (var sha = System.Security.Cryptography.SHA256.Create()) return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Take(6).Select(b => b.ToString("x2")));
            }

            private void AsItWas(string name, string what, string text)
            {
                string mark = Mark(text);
                if (_only.Contains("marks")) Console.WriteLine("  MARK [\"" + name + "\"] = \"" + mark + "\",\r\n  (" + name + ": " + text.Count(c => c == '\n') + " lines, " + Regex.Matches(text, " told ").Count + " told, " + Regex.Matches(text, " storm ").Count + " storm rules)");
                bool same = Marks.TryGetValue(name, out string was) && was == mark;
                string file = null;
                if (!same) File.WriteAllText(file = Path.Combine(Paths.Root, "begun-" + name.Replace('/', '-') + ".txt"), text);
                Check(same, "orders without anything new: " + what + (same ? "" : " (" + (was == null ? "no mark was taken" : "they aren't what they were") + "; all of it: " + file + "; its end: " + text.Substring(Math.Max(0, text.Length - 1500)).Replace("\n", " / ") + ")"));
            }

            /// <summary>
            /// A made-up world of its own from that seed: four lords of ours under orders by chance, enemies who wander, sieges, fights and prisoners that come and go. Everybody rides where he is told
            /// to. Down goes all that comes of the orders; old: they are carried on in the sixth hour out of a save from before, and then nothing new may be told of them.
            /// </summary>
            private void Chance(int seed, bool old, StringBuilder facts, StringBuilder words)
            {
                var dice = new Random(seed);
                Fresh();
                _start = _hour = 900006 + (seed + (old ? 10000 : 0)) * 1200;   // the same days whatever ran before
                double Any(double most) => dice.Next(4) == 0 ? 0 : Math.Round(dice.NextDouble() * most, 2);
                var ours = new List<PartyRow> { _me };
                foreach (string n in new[] { "Radbug", "Lugdush", "Muzgash" }) ours.Add(Ours(n.ToLowerInvariant(), n, 480 + dice.Next(240), 500 + dice.Next(220), 200 + dice.Next(1500)));
                _me.X = 480 + dice.Next(240);
                _me.Y = 500 + dice.Next(220);
                foreach (PartyRow p in ours) p.FoodDays = dice.Next(6) == 0 ? 1 : 6 + dice.Next(20);
                var foes = new List<PartyRow>();
                foreach (string n in new[] { "Halbarad", "Theoden", "Imrahil" }) foes.Add(Enemy(n.ToLowerInvariant(), n, 480 + dice.Next(240), 480 + dice.Next(240), 100 + dice.Next(1800)));
                _more = s => { s.SettlementById[Town].MarketFood = 400; s.SettlementById[OurVil].MarketFood = 60; };
                var heading = foes.ToDictionary(f => f.Id, f => (X: 480d + dice.Next(240), Y: 480d + dice.Next(240)));
                Look();
                Heard();
                _moves.Clear();
                _next.Clear();
                string[] tools = { "goto", "garrison", "besiege", "besiege", "besiege", "relieve", "relieve", "gather", "gather", "defend", "engage", "hunt", "shadow", "follow", "reserve", "harass", "raid", "rest", "sell", "supply", "recruit", "patrol", "screen", "watch", "hold" };
                var given = new Dictionary<int, PartyRow>();
                foreach (PartyRow p in ours)
                {
                    string tool = tools[dice.Next(tools.Length)];
                    PartyRow foe = foes[dice.Next(foes.Count)], mate = ours[(ours.IndexOf(p) + 1) % ours.Count];
                    string fort = dice.Next(2) == 0 ? East : Home;
                    if (tool == "besiege") { p.X = 580 + dice.Next(40); p.Y = 506 + dice.Next(20); }   // near enough for a camp to stand before long
                    ToolOrder o;
                    if (tool == "engage" || tool == "hunt" || tool == "shadow") o = Order(p, tool, target: foe.Id);
                    else if (tool == "follow" || tool == "reserve") o = Order(p, tool, target: mate.Id);
                    else o = Order(p, tool, tool == "besiege" || tool == "harass" ? Dale : tool == "raid" ? Vil : tool == "sell" || tool == "recruit" ? Town : tool == "hold" ? null : fort);
                    if (tool == "besiege") foreach (var (name, most) in new[] { ("wait_hours", 20d), ("relief_ratio", 3), ("storm", 3), ("storm_guard", 0.8), ("storm_whole_realm", 2), ("withdraw_on_relief", 3), ("storm_on_relief", 3), ("relief_hours", 30) }) if (dice.Next(3) == 0) o.Settings[name] = name == "storm" || name == "storm_whole_realm" ? dice.Next((int)most + 1) : Any(most);
                    if (tool == "relieve" && dice.Next(2) == 0) o.Settings["wait_hours"] = 6 + dice.Next(20);
                    if (tool == "gather") { Leads(p, mate); if (dice.Next(2) == 0) o.Settings["wait_hours"] = 6 + dice.Next(20); }
                    if ((tool == "gather" || tool == "besiege" || tool == "defend") && dice.Next(tool == "gather" ? 1 : 2) == 0) o.Lords.Add(mate.Id);
                    if (tool == "defend") o.Places.Add(fort);
                    if (tool == "harass") { o.Places.Add(Town); if (dice.Next(2) == 0) o.Settings["raids"] = 0; }
                    if (dice.Next(3) == 0) o.Then = JObject.Parse("{\"do\": \"goto\", \"at\": \"" + Town + "\"}");
                    Runner.Start(++_id, o);
                    given[_id] = p;
                }
                int first = given.Keys.Min();
                facts.Append("world ").Append(seed).Append('\n');
                for (int h = 1; h <= 40; h++)
                {
                    _hour++;
                    foreach (PartyRow f in foes.Where(_parties.Contains))
                    {
                        if (f.InBattle || f.Besieging != null) continue;
                        (double X, double Y) to = heading[f.Id];
                        double dx = to.X - f.X, dy = to.Y - f.Y, d = Math.Sqrt(dx * dx + dy * dy);
                        if (d < 4) heading[f.Id] = (480d + dice.Next(240), 480d + dice.Next(240)); else { f.X += (float)(dx / d * 2.7); f.Y += (float)(dy / d * 2.7); }
                    }
                    foreach (KeyValuePair<int, PartyRow> kv in given.Where(kv => _parties.Contains(kv.Value))) Ride(kv.Value, _moves.LastOrDefault(m => m.Key == kv.Key).Value);
                    int chance = dice.Next(60);
                    if (chance == 0 && _besieged.Count == 0 && _parties.Contains(foes[0])) { foes[0].X = 701; foes[0].Y = 602; foes[0].Besieging = East; foes[0].Doing = "BesiegeSettlement"; _besieged[East] = foes[0].Id; }
                    else if (chance == 1 && _besieged.Count > 0) { _besieged.Clear(); foes[0].Besieging = null; foes[0].Doing = "Hold"; }
                    else if (chance == 2 && _battles.Count == 0 && _parties.Contains(ours[3]) && !foes[1].InBattle) { foes[1].X = ours[3].X; foes[1].Y = ours[3].Y; _battles.Add(Fight(ours[3], foes[1])); }
                    else if (chance == 3 && _battles.Count > 0) { _battles.Clear(); ours[3].InBattle = foes[1].InBattle = false; heading[foes[1].Id] = (900, 900); }
                    else if (chance == 4 && _parties.Contains(ours[2]) && !ours[2].InBattle) { _parties.Remove(ours[2]); _captives.Add(new CaptiveRow { Hero = ours[2].Leader, Name = ours[2].Name, Holding = Dale, Faction = "player_k", Since = _hour }); }
                    if (_siege == null && ours.FirstOrDefault(p => _parties.Contains(p) && p.Besieging == Dale) is PartyRow leader) { Camp(leader, ours.Where(p => p != leader && p.Besieging == Dale).ToArray()); if (dice.Next(4) != 0) Ready(dice.Next(3) != 0); }
                    if (_siege != null && !ours.Any(p => _parties.Contains(p) && p.Besieging == Dale)) _siege = null;
                    else if (_siege != null && !_parties.Any(p => p.Id == _siege.Besieger && p.Besieging == Dale)) _siege.Besieger = ours.First(p => _parties.Contains(p) && p.Besieging == Dale).Id;
                    int moves = _moves.Count, next = _next.Count;
                    bool held = Held();
                    if (h == 6 && old) Loaded(true);
                    else if (h == 6) Loaded();
                    moves = Math.Min(moves, _moves.Count);
                    Look();
                    held |= Held();
                    foreach (KeyValuePair<int, Move> m in _moves.Skip(moves)) facts.Append(h).Append(" #").Append(m.Key - first).Append(' ').Append(m.Value.Verb).Append(' ').Append(m.Value.Place).Append(' ').Append(m.Value.Party).Append(' ').Append(Math.Round(m.Value.X)).Append(',').Append(Math.Round(m.Value.Y)).Append('\n');
                    foreach (KeyValuePair<int, string> n in _next.Skip(next)) facts.Append(h).Append(" #").Append(n.Key - first).Append(" then ").Append(n.Value).Append('\n');
                    foreach (KeyValuePair<string, StormRule> r in _storm.Where(r => r.Value != null).OrderBy(r => r.Key, StringComparer.Ordinal)) facts.Append(h).Append(' ').Append(r.Key).Append(" storm ").Append(r.Value.Mode).Append(r.Value.Now ? " now" : "").Append(r.Value.Hold ? " held" : "").Append('\n');
                    foreach (Said s in Heard().Where(s => old && h >= 6 && s.News != Attacked || s.News == null)) { facts.Append(h).Append(" told ").Append(s.Party).Append('\n'); words.Append(h).Append(' ').Append(s.Party).Append(s.News == null ? "" : " " + s.News).Append(": ").Append(held && Names(s.Text, "storm") ? "(of a storm that is held)" : s.Text).Append('\n'); }
                }
                foreach (ToolInstance t in Runner.All().OrderBy(t => t.Id)) facts.Append("in the end #").Append(t.Id - first).Append(' ').Append(t.Def.Name).Append(' ').Append(t.State).Append(t.Finished ? " finished" : "").Append('\n');
            }

            /// <summary>
            /// Something holds the storm of our camp this hour: a guard, a question, a load, or that its leader has no order. What is told of such a storm says so since the unit storm-held (besiege.held-said),
            /// so its words are left out here; without a hold they stay as they were.
            /// </summary>
            private bool Held() => _storm.Values.Any(r => r?.Hold == true) || (_siege != null && !(_storm.TryGetValue(_siege.Besieger, out StormRule its) && its != null));

            /// <summary>He rides an hour as his last move says; one who besieges has laid the siege once he is there.</summary>
            private void Ride(PartyRow p, Move m)
            {
                if (p.InBattle || p.Attached || m.Verb == null || m.Verb == "hold" || m.Verb == "wait") return;
                float x = m.X, y = m.Y;
                PartyRow to = m.Party == null ? null : _parties.FirstOrDefault(q => q.Id == m.Party);
                if (m.Place != null) (x, y) = Spot(m.Place);
                else if (m.Verb != "toward" && m.Verb != "post" && m.Verb != "shadow") { if (to == null) return; x = to.X; y = to.Y; }
                double dx = x - p.X, dy = y - p.Y, d = Math.Sqrt(dx * dx + dy * dy), stop = m.Verb == "near" || m.Verb == "patrol" ? 4 : m.Verb == "engage" || m.Verb == "follow" ? 1 : 0;
                if (m.Verb != "besiege") { p.Besieging = null; if (p.Doing == "BesiegeSettlement") p.Doing = "Hold"; }
                if (d > stop + 0.01)
                {
                    p.InSettlement = null;
                    double by = Math.Min(3.3, d - stop);
                    p.X += (float)(dx / d * by);
                    p.Y += (float)(dy / d * by);
                    d -= by;
                }
                if (d > stop + 0.01) return;
                if (m.Verb == "besiege") { p.Besieging = m.Place; p.Doing = "BesiegeSettlement"; }
                else if (m.Place != null && (m.Verb == "goto" || m.Verb == "enter" || m.Verb == "recruit" || m.Verb == "sell" || m.Verb == "supply" || m.Verb == "buy" || m.Verb == "tour") && m.Place != Dale && m.Place != Vil && m.Place != OurVil) p.InSettlement = m.Place;
            }

            private void AsBefore() => Worlds(false);
            private void AsBeforeSaved() => Worlds(true);

            private void Worlds(bool old)
            {
                const int Groups = 12, Each = 6;
                for (int g = 0; g < Groups; g++)
                {
                    StringBuilder facts = new StringBuilder(), words = new StringBuilder();
                    Fresh();
                    _anew();
                    _read = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl")).Length;
                    for (int i = 0; i < Each; i++) Chance(4000 + g * 100 + i, old, facts, words);
                    string which = "six made-up worlds of four orders each, 40 hours (" + (g + 1) + " of " + Groups + ")" + (old ? ", their orders carried on out of a save from before" : ", the new kinds of messages left out");
                    AsItWas((old ? "saved/" : "new/") + "facts/" + g, which + ": moves, storms, ends and the number of messages are what they were", facts.ToString());
                    AsItWas((old ? "saved/" : "new/") + "words/" + g, which + ": and so are the words", words.ToString());
                }
            }

            // ---------- the three orders as they were ----------

            private static string Unpacked(string packed)
            {
                using (var from = new DeflateStream(new MemoryStream(Convert.FromBase64String(packed)), CompressionMode.Decompress))
                using (var text = new StreamReader(from, Encoding.UTF8)) return text.ReadToEnd();
            }

            /// <summary>besiege.json, relieve.json and gather.json before the safer orders, packed.</summary>
            private static readonly Dictionary<string, string> Old = new Dictionary<string, string>
            {
                ["besiege"] =
                    "7V1bbytHcn5fYP9DR0BwOPZYkeRLsqR9gF0kSPKweckCwSIwiBHZJGdFzmhnhocmBP331FdVfZsZUtQ5Rxsba8Cwxbl0V9f166rq8dNvf2PMVVfX26upubq3bWnX9irnqw9ltcRVviuXivt63+HaH4tmsbGtqStTVMZWdnc0i6LtttbUjenqQ5WbQ1F2rals0ZiyMytc31hTFTu7NNu6WbamXJljvTfr8" +
                    "oOlYY45HqiMUkG3u2vznzTEotg9mvt9uaVX7o88Cj9hlk253Zp9tbVtyyMtNnXdEgn0SHMo6a+JrdZlZdtsarrG3u+JaBpwVTZtl5td0bZES1mZxra2YSKWpqm3W7pKC6V1rC2Gyk1B6zjQai2vwxaLDZFR0KqK7bZ1dNO0WLptWh4IdDbFzkwOuItfm/2OuPW4LY62MUu7shWtCDfo0sKCkEd6ua54QK" +
                    "yj2h5NseqssI7IxrViTQ9l1+ZPGzB7STfrFd8Hn961ZmuLJY+/KJciItxURnjK2q5udjP+0w9CMhDesXxwjyYM4xAxvBSspNy1drsyh7LbLJvi0Ao5axKueSwXD7IsoYS4B+bhVfuBxi5k9L/UZdVCW+ipD7b1K5iFSQpSn1plzUQyY3gWWicpmVnUO2LpyHJ5edfmz0EpDpvaPyQSqeUpM+H/kIqQcpF" +
                    "Uiv22o2FIICzRA4mYHmxsxxpfgCWYelKsC1pBN5Ssl6Mptm0tjOPxNmUb5NBAi7eWri9ZKKt63yQipknpes43wWcZKFKwgtWLRxZ9wZiwky6bGTW3MV5Bne8LlrijhqcqqzXTzsqICbDqat2prsPAWkt2Q0NX9X29PIJzBeyGZtrBYjLhOC+bH2VGexv3yiZybOy2tCsZfFc8sMWrSAqVgLejsUed8k3x" +
                    "o1h0Tvg7EQn4iQGtKNcu5xdg1/BMWCxs+YjHiqolrl6b34uvWZAsRVeFmntLT5J90gyPjX0smqIr68rpAjmFScTqZr+1xIf/wcoLP8B6T0PWhxw+T5lHU1miqd5vyR+S7ySzIJpsVe/XG3EzRMFRjEUtnEWDOWyx3bEg2GrFZvki1Jw0QfyrjL0q15uOvepS1iCeB1o0KcCMRtQLYmK16kh9oQJ8dTBtl" +
                    "sNyGvaBJYmYqKzMqql3PPaqaKCL3SAaOPMmucCP41kVNU25gBtlAu6LxQPGF0vNVQvMsjiSn+/Krbr5ooJLIM4rY1ir3rkhSfUg31Yte0482dq5UD+j0ZiOjuggUXR9P2DuMlO0D21kt5EGwiftrKrpvK7mch2q09IijsIJvHDgNamd8kNEX9F1WCA7FrJHWlrkRJisQq2AXmynhuwInNLJyWhJqJbkKe" +
                    "6VhYy3rDprqASMjvxKGLEEWxAoSad2xBbIAtfgVhEuRFVI1mT73yWaBmWlH0dW9F2N8cUs5B2RNXRwJYHEGSR7l1JJRSxNOClaULCw6qW5Y0vlSCCqQfpHIYF4sikowtRq9dBeFrC4pBm4JMSQcSGSBFgQ1h+7jQUbg+itUwEOcMWWLpI97iywQX8dWHLJy5RADHHsgH5AMH7AmZAeNS7ysClrvIBueV3" +
                    "IyTd3MSoKfIaWeNjTVzli5J5DXNnN+Em1CbHrokuZyq4mdz5GY2vZTb0WCjck+jr/1O2bivWurIhiRIeOjXffsdOIlkC8hd23CFeYvuY4iiWRS5kp64EjdIjwZEyoj9BmvS/IvTkWiwKAmQuivCFU8e/lBwnVihoQxZ3AxEgQsqDPQaI5VvJg7WMLnIL7iA/EuHUtAMHZKB5lJ0coQ2SKp+gHhMQmzfq0" +
                    "LUnyS6ADlndPyWvSwam3RxkHLAcnObhA1kOPKGIo2+pd50S/TIgUziiVwJ8/dYrUlvQEXkPw7fKA6JhYF7foViveRQknuBbDvTUzVh7Qp8El/BYsF8tH/Sj/yJyZyhNQiZrndOCKhpkUkcui5dZZ7JVku0DeaMGRuWebXkk06jodlWBGWtYLoXoDKszxSHcIh7ppJTwcIM9jK55sR4EEjncqIB5mACSAN" +
                    "0JYJDPaAE01xKOWwywwIJaNZzlEKTwqH/ht3ScE02UnIK50ByURTzPxPDjyaBrtfLBghU4ROvlQOH38Vi2hX8CfBDH+DStgNmIK4mGlaoqnRZ8X25pmmJCMP5SEwaFxnaDBR/gdv5lx/opIXjc0kFABxzwDgKItXtGQPBsxnQOvBggMXpxu525kHpV3QxL4OluRea2IGww72YNKNAew3wLLQgNIBR8t0X" +
                    "53/S9uO7evMPB8ta1rNrObnIO12w011mKYdsZxScZYAWPiIiKSVwRaWsGecktI19HJFJGIQC9DAmF2iVC7eCBgsTR7QATz9Y1O46Bp67ZiCFAwb7VjLAgADsZXY0QWMFRHfJnzVj66adzL3YJliynihIb6mMxmcW3+m34uNozRoVorMrLlX/atgyJiqDcZSBE4a5cBwfEzFD5ZH6bG70jZ0GAT3pYj1Oo" +
                    "tTvcg5HrFUBm5qHlC2NeaHmAYN4dSI0cgZi5QgbWB0IcNCQHEe3LjDofDdJ0KR/vuhgUYAeMOrrqDEkx4UHZg4jjKndoWqfAB4mcAwT64hx5Y5OqhGIjwDEUbHmY2apyh5YJKMd6NDYBKI34IHcG96t4V7g+rc0GDxolVKbrDqQ2ePgJ7eUBFkLh4gEBLBBLGwctMbIZIDXixFAxil0wYPOhsEI/7GH3F" +
                    "ejxEU97p+ogtICVRoNG9DUNy2VC0kCmr1OST0H42G2zF37XRDhcSo6jwoD7kW+cq4twJ9t+zBDpvxaU6+KE7yCLOSgjdOr1cB/hFHocVG7/um/rBImkgA9eilw4DKxBFbGsJAFRWNvDCCSEXQ9O+A5O7VJoEDdKy/pCF5pVozCO9M4mivoCLzOXzOm+ocxq108usKFdIme2tXHE8potPuECXoERzdmF08" +
                    "X/vvsnhon/3XW6uNmR9LO+uVnR8Ogd49WOu44l2zXlvjRFvr2m8m+u73Hybi2uRcOl91wn/4r2mDrcs9yzlMZcj4Yzg6kFhFk0ydEIOl5RA/gRt4WjUVajaRIkSjvOD3VlZxRCtPkz1duxHygY4ReZPt0yyASuDy87VIke3nJGthh2nRJSzu81sRBZgHguDZPA1SeJGxcsSZUpbL1V5KQedu+KRDBj+g1" +
                    "iBfARjiB7vZaHM+Q+S4eR1RmSwfWP6r1m56N9XcRbPe62p+Vp4rtm7TD3Di0m8mXl1blb3Yr0kdN5P9VXqruKUH5xPey7X57Nvs5D0cy/f5dFyRrLMPvc3Mzens6STZBf+7lQ+i6RD2BaMuuc8OMMtUXtiEoxeEjrb8sEyLOQwqHAgAqr0ckhXBHztYAlrPG8r2X5DopsmoCfg/BCtMEIbKbjAJXoDf4A" +
                    "QAQY+hslmJ3qP94Cr/XZLbvXWpZ2I5zVStCrlMT7kiq18DGGBJznTNGGarl7ACwbggZWBCStmBAN1L6OQYJBS9QCxl3Ii4z9iDcFclDC2VzaYO7VWb+6SCtfIHi9mSnxJLain4GP1E3aLG7tNSyitRrwV7axaZH8myE/C7pFWbYmCTmpGmDh6M9OQH80DBjIE0woLjHikPJO4Nc/ad4OSR6xrvp7DNjNW" +
                    "1ZlFVR1hxGep7Yj9w/SJR7d5Lzc29AnZiD1jS9PZ9ZE2dh0zpBXilacMULZY3EAYue7dTnAKEkL5RrcYGdRTqg6b8eVXyG8R2i4Z3WGQHDnLZEtLWO5xqgHrr3uMLvWWoLhB5NBdQhLEl2/g7GMHeDs10GWJwEFHGGBE+he2JUdmTaopk2+IFcwvzq23j3UX0QHuB+u5HVCQf0S4mHCu1e0uXS6sDUk2e" +
                    "efYOtHEKvCO1JNMjQRDi1hK1ogcra1c7VKTavcMUbjMeTsSXNa1pKO8jXpPGxiZR5yjgO1Yp+ml4sGqw+b1tWI6RwHlZ+NdrilLUaJKgP64OkHTkbbrUdbDA/OBm/tnJyhhc6woqcfeyXZ54LZ5VxCWL77S+eM68VJGEr2S+D263Cf0yKflGNfIsofV6jzWpnSdosqdU4IWkXyqkZVE3p2OU33IFED0jc" +
                    "SBmwGHHECKnY+PXO8CoC2jjEUfAfecyISolS3vgB7eVTI913ffMkk3178jmnr7Ts3GyhVYILj9tWqQlI6jtCLKMJNeUMymkneJ8meSkR4W4sS02Q2EnYTbSBxfzksCmZxISbqq3j12AS3vO3QrjHR8DyVwbOf8lZRlNpCq7EpLLLL6Oac0L09CTs0vKQnJWIhk1ZAD1cuaKNAwvCuXX8H6N4Qxv/LWwip" +
                    "E9tkRds4cboszFoOs5myQ0ZSUDWdtPkNyk6sY53ObaLJ5RW4TOYzPm9vMrsnxt5zeVK8iWShaaN+RRJXcyL2RJ7lJ4es0zWT+Wn9/w/p7GMpliWYhwiC3Qu8+VIIRB6tRF3vfSGK75W1aL58ihVNJlbDmOZIDxRBXu+csbCQMgq8pHbknRGTrc4qQmSYjLyBIdC1OmGp2MexUXe22k12PHcZoH7OCIt8i" +
                    "To9uT32evl8cPh2mJuQiNI8jBfZ7S64uO5vkYvO7PM2FgA9GZpJnduX+NORGifR7K+kfYOBhkTEIWKuCaQB/ccFjcTmpDSZlzJMuJxKUS6WflBUqwwHh5RrvGGtznlMrv5qalVwM22XrDLM9UwceVIE/Wfjnpexq/Ylop4NWk6gjLZniRnJgI80lI1lOLiYV1UCGihvK5VKdFyd6vQPWPVPEg0Mw15nXQ" +
                    "FWFQZPOf0FLE+1EEFOXEToWYj2d9lopQnNEJfs8+GDd8gKVSn+HpjhJD4j4QV7VZ81vQtI8WpIzTkmswjUB8KEeNMXjJ6GgrwUFQHgS3p6swp0zsMuFIxjCocVIRkhZtL2KmbynuQ0FDjpX1FPXZh62epc9nusfLOmTYW4eYvEaGNrlcaKqWtVyvJQi6c5q2oHReHBeUUIfm4Y4hdXYCOxx7oaxK5cwe5" +
                    "542G6Iklu13933OislCcQCFRHQZGrgyjltqKyO2oSFNBrx7upHKOyz1H5oO4Ey0ZPTXjTOoWx0c5VDoyloppfYmtr0mlgixd7oxdV+jWzLFVIHuIJMor9NqIiAqv+JZc+lWvXVrXvYX7iRZwBFR6953y2DwWvPYacxeXVELLnKlHxxBTp2fCV5CoW7+BmkG1CG9xeAhpfRO8pgbr/BFTaLK3+xs3G9TW7" +
                    "S76gNn69Bj0kfn4ruGZMsa2Yq7LvQgp4EMwLE8DnugsFIJXMFoicomski+Ao5Dvx6rB9YRhicraF4QLlfVaM3DDAAmSU5e3vZaGFb4Q4RvGvZmT7t7PM7l6KW2p12Wp2aW+qo7xGEKmnrDMVyd4WWOechQZ3GWJZY9N7BvP/BX/7S3IZFSAU3XsaffGqHSOQ1YSsqz52iU/Ta/PCDzjiEGOZ7d0/tTdoP" +
                    "iOY8dXQZSN0VP01uc07aTpL15XyL7cbBNneZ9Cq+lpvvMroO/5U8mkUSVM3kQjD7gmCft6TGgSe/965uFeDi00sreR5ptyDnCZ7mPrsfN3I8vcmCn12XGvQvafMApuF8H5znjH+GPo8RGd54TMAOW7tmye/EfapxVwVhEwWLHDqnnmf1aoxfJ9WL3bquMRIfe6I3MR1o8hk9iXwivP/zOAl9O5wECrDHj" +
                    "ifPLpvs5tRUslpvfxz25s2+4pzZe3MrycZ4xjMT+rhxi+nMj35Kx/HUXbtzB+yc2WFABZ4YQcwZ9U3IFARQTPSypOyWuKF/ZsHLA9j86uJ/bi5+6A5OE81+LNlGvYfz0CuROcfPDALBP71tHMglhzWvl0tWIo48I8vkmrwDV33PIAYRGU8Cw9Iowv53rO8NIphe3tpPGvXEmeQJ4UHzxS+U29nzP/oUwl" +
                    "vHP5/CHRHv5Gl48TnT3Qm2wW4PXHR6TiA6kyFpVhL5tfkP2zsbetnxBxY1Df8ZQ+XfpZleCAvc7oW5UuuZHxelJID6qxCkkoY5k0fDdHq4OHiAeIN0eypgS4QuqznviHhJofNwOHbiQrTR9Sm88awbXR+CZy7+Rmt4Zm8/GpZRNLg2f/DKQeHk+tVL+qyIa+BX3xRynZvtbTDXYMbToEuUIMVcaewI0En" +
                    "9za975F84gMIVcg6ae5TKEOeKzPf6Tk/7xlf5d+jgtY22xwg9BPsPP6D1Sw9Az1nmOFyi/EwrsSFjMQnpQB8hJqow0a0vzd03kSfYV1JQpE0OzYLHv4qezrJEqu/dXHxBxM7E03yrYtvaPo3uJprZz8SiNJHJjjNS439lXiUfF3AKPR1WmeOisnTQKgoVsjbOl2QuGvWL0ucr0U/a5AOKMczzRxWEdZQV" +
                    "Rz2GfkKpH3yxkcH1eO5qJSW70SJyqA2LVhFT4sNJsbLchgPXUVX4mNRdpU40Wgom+n2PmHpwpNH4wOYfkUBHd9yyZjNvN3XTRW0Ak16X0/22PrRyWki+buGS/FFXk6TVM99mvHNzELNEwOoEZnyM8sOw9QZ9YaHxGuuCP9KDHr49xbeXaHmBe1ChSDTIUvpjlsUxk+IbuX9a4soefPOhxWHZP2OH4MpT5" +
                    "CPMX/ck+bLmttuDa3pEHstxRJi+rq//Fj5C4vwkqg8MnER87wIvET3+CW5CRuG7tCRXjjjhJ3rVjZ+1o4haIVre2r3QazJwLPmr2llONqao2qeeKJTAp27iIIjnz+Nr7t7O13x+W0txTYRizmhjVBeDJsalrJO7j1CFCqBoYDY805wfTXHqgIS0qNXL4zhnK5EE3wPyvQZgp5xB6gQYsqkPPvkTjuFLwr" +
                    "136Gj0s0bRt4oEFa/dVwT8MX3UaYWccKZKM/b+6yE6B58eiYhmOvjQYvhWkjtuJ2eaVvyFHDn0wE1njrqzXy5KPkr0kdh4HAl7qTo36258KQ58gErNF3RDq0sXQ9Y3AdKvo+DVANndS5Ggr0xLnmlO8uLjkZNsmKXsF3XcNsed5r0vmullPTtvnKz8RE6OJSFfNeSzO6ygvVI+0ziWVfRJxZGzlME5v/A" +
                    "dG9j+igHbTPtFoi/WcMcFTEa7bTLOSyZf75Ak61AJHErIzfAe1pU9n/qQx2dKXY6jsv75sPdh/6vwLNkDp67i52e2/S7J0xEoaS4ZKSRob7MEmfG+yvxXe73cXnuS+f8xVqWisz91Ai7e3LLEjn2+9MU9EJ+M9CaHgzsB0GM7dHfp/oSbmHgVyWd4kid9ZNcmKBfaHaLH6nl8/4zq9xfm9vru23MAz/Vl" +
                    "9fuu+lufqGg32PsMOqazqbYlhiaRPqnPF30WqL+XGjuNc8nWikFa7k/PxOfbmrSBkCFaU+JEnD9WmPZkbrhjM8vT9uNXnrOYxV6Iv/wm3Sh81uJ1+sua+P6SDXHSIf2925y/pIZIrcW5YVUS6GB2iWYN2vd0L9Pv3utryED9/DdBnNrhSBIGGdt70z7t0zbf+rGwqL0WDT3ortWjTuz3+ORSGX0bLhz1y" +
                    "V/uZudjTIkaOffICa7TY/dd5us0JmpvDC7Md0F6XdLd15xjT5xojbUhvPalub07t5vtNVX2Osv4nJSKaCL5Hz804ubdNySpE990MU/ykRMlWNyLPnbigzGltFRGH46JchL+S3Il5xAkUu6GR2T82a/Z+HcjJO/CFN7G3wUafEdC+6ibh3YY+k5IdljkuKShMEYxLP4YxGhe7lU4giLMzfW3+atfir8Hk5" +
                    "1N3CddyS+tcbxbkY8uxm2H06hpEQXgsZ7F8x+geUoefz71CZr8VW2S0ZexxroiPwHg/S2x2+ug2qX6/jmr6gMte8ui+rnJPramfnOupj62g6pf24WhyfkeHb53/iWGJk32Y5u20Y9dubiuYSClygfqYl274BzlGc98IGsTt4otSzywsBOO8Rz/tZqWfHRdQ8CpuBqinufNyWj5ckh8UfMujM2M9C6d7qb" +
                    "fX+GzZb221vBxO+GUQC9OoUgyLeq7sFXHNQnOsV3UeSHPgvpK4fhE8hfwehO5m7lNEJt466/WjT9U567FlmeJG3yO/PL83zj7U2Kirg7iUF+zS3dayHMnZ01XOOK/3HUojlCuWACB3gsk8CruDgpfXtbjC+6pbdcgl728GsuO2uUwPSpHevnTdclHcb2N4lsp/NGpOnzQEBo15f8xAG8y5QMAbLqCxV3y" +
                    "Dpl5+fhNlOqRblC63ueppz1lqdvyRbNE301JFjP9mIV8TBP36VTkp2S0U3bI8seUq4pVC4a81Dj0yLNjN6iOQ+cLg2pfUDouvlwyjVtEfWNQNPyqKLfRQNwlNRwmfoGYTS/w+bXf/ob++T8=",
                ["relieve"] =
                    "7VlRj9s2DH4v0P/AGRh6GYzgrmu74boO6Nv2sgFbgT0Mh0CJlViLLQWS3Cw45L+PpCRbSZzrdevaYjug6CWyLJIfP36kndvHjwAKb0xTXENhZaPkW1mUvLpWuqJVYdtdXBJz03la+yXsdCBgLp2SK1nBQjjfSDAWvNlqMEswnQUrRdNeQy3BebFzsK2llfRVOei0Vw3vcqriFeetWsuZ8OBVi8f7WirrS" +
                    "vqrQXgvFmteBLaJJttNCUJXYHSzGy48cSBp0fLSphELWlqKpkELZuOgVu0Ufo6G0Ts0vRHW716yN42xFfoitQexEko7dKdGn4K5rVBe6RVGCRGwwQqZXHXCVrRBeXLcOElY4JYWgzewNV1Twcrg/QbmuxAiMGK2ktZxOMJahedula+VhhdQo1uOjkHHX/IOMrmibc5oXghOo7MYUcmWFqZF050nT/8weA" +
                    "6DpNiXXUCtC5Y5SYSQsQtKqufjKVz0BMMzK4kLuPct/nc1fR6zQ3hKLVsVMmXRbmADRY9IaOPJWdq3w9ODhwuDaY9+spktXsYU42ZyNrhPzrWqQaAFaElWUzBTeMOcuA731qZJNKBtO/YHg9TwVsltAvDbAOATaIVd1IQj5YaM5DfVUnDeljlvSgokHvMc798ga5V36YwhozFlIaMwR7I2RLpWVVWoCmT" +
                    "kFH70RHOj044Uco4EHrFUEo+0XSPdS0RmbqodRqmhkQJtKEThNZkjb6vO0h9BzLYt4uS8O2QHuctHE+Wm8INkCmP5bYgZ9HkW+EWBYwVKvfI1XCwRZSwAylsERYTqKiOHLJesxmAmsULJLLOYg0Ro0RptkX/6uH5B+yakBdazGOisnONNgTqa8yoDMfqNocpqEapZUtEAx4qwdJtp1KkFRTubo1qQWL0O" +
                    "dGabcMGfSGUQ6SBDVIhbKdZlFIwUV/RqJ/2kDB5EAKAOEKLoESxzIryLW4bjQSw9BhPlItBte4gSUiIS+Tiu8hSWMguU7eIta+JhSlkZgBu0USY8BIs2VvoM7/Nx0UlPjjm8dEsLtJTkF9d+vyrhcvp1Cc9KKGqzRe7rXS7LQbR79W47ZMsceS3RRuAzFXxCo7gpo5GBcGTlm6clvCjh6bPL3EzgY39G4" +
                    "OuSi8h0q3pgabRGyCjqR90GFadxJt6rVxK9qmV2QsohUp8TV9yQX/uICXGEsGqMWRf9mpc5Snyt/5q3RbrCxeiz9GGGboXfF2W/vzK0GaWryhaJGgRIWgC4hUItaWeQRusuhJ8UCNOK718K1cjsBD5lY9aSLpLFjE7XKAKR1AyK5fOmcNvKPYpUYGPW0MJuruAiYjPiU2r9h35pM+PluzxjVzxKKdmNoo" +
                    "JJI3fYa7xYH/VYLMPgbxwkUI9D0XBdnaY39CNe8tCiKsLtwLx9YNi54JZqVfuZqSp3EWO0FOMEvsomlO9ewdUQdVin71hXxA4cq4Rd8eciP+TQZA4MxRZmIBLcyHSKDk903Mg11gdCEgahozmIwiRsp/BrLI7roThvLXbd6iLERSuHcU32ZU8FHAfi7lRkdLWfB9I1unmWdvAh+9iaIU4g2DMP2msYSah" +
                    "V4riBXXhok5RLEpaSwj9wdTQFV5eXk/2XccBEEv9mLM1YuBWN4khCzPKdJaFVLoFFzeBcur3t5JBJYknxrhSRndQ3HlJykpKxOj2d9hEeHGioMvuq2p90mNA4k7rHpjpeyilnN+FDyvWgSKOiTW7yuK7TxJcm/FxPoooPbeO/Jee5lDPgn0YC+96wzXtD5NPf18YHTXxvTRzv7Xdp43juQvm+p3A+COaH" +
                    "E8xTqYSlNS3l6VzueddM6RmPvvD9q+whceACyckZLvxkjlSTpAtls9MME4I24hVDkD1W4RPgfRXtnPAzXe8l+uPvojKtyWx/1tM8IpjKLG9jR89NTPMPO/bfQYc3x89C/ZN+epMVctALxEcL55MO+qSUdzS0h6nygze1+wnb3aWYqVSM4PDUSa+yI68rjlSkPO2Jh+o97csl7DoYiv5v6b9HjZ9rBLFoR" +
                    "1tB4A2/bRitsxOpRygEvWEIVf95jPyR/EaP/jrix5DLXnHTS/7PSfU/SkBYsJGWdGJOPvjiVXgBPXYhpf2wH8y03M5wNqsIjvu0hndxNT/wgbYPtP13aPtPuco4jtLTn4OxPPh5J+OhDD83L62UxZGZyLhRQ0eEKw9/EYooh59jR4zhwckY/wzw+BH++ws=",
                ["gather"] =
                    "1Vjfa+NGEH4/uP9h6pdzQDVJKUfJNX0sLfSxUEo5zNpaW9vIu0ZaRzXG/3u/mVnJkhwnF5LCFQy2ZnfnxzffzKx8eP+OaBJDKCe3NFmbWNhqkonw3vmchaba7JPILMIusuznUG1qMp54kXY+txXFwtVUhiq/xU9L3mxsLs81bUy1LCgGWdhYG51f07Y0SwsdOf0dnCcXebWyM/qjMPJblefB1hQ8tmJHY" +
                    "WpSJ6Eb5ngXLNjqQ03e/hP1gaaQ+6tP1LhYwGMcl9N1hLWaKmvyPSUbQ292PrqS9mFHa/dgTyFxqKJ6Rr/j0Bqx0bIw1dqqDyVUihPL0nAoNe3qnSnJ+VW5s+z8KlRkDVAQdUtTljaf0W8CD+CnlanINGbPKC1s2kB7G4GCpdr6qCiyrzE0Bko6iPoYClLLMtSWrA+7dUFTo4sKDfuQ0da4nBqAxEr2sg" +
                    "64NFlNEWDe+xBpGRAngIIzNIUKQwsTY2kzBFa73LLA1s6u4WoRyhzOZUkiP02pWPNR5cqVhFPaFTzdxRn9CahZEnFaLcMkchmaTB4lZghWrqpjJpGO/JvRryuBQqBPC1sAyYhLbiSqBKhRhDKgASOegfaiJsOjoomUL+x655mIAMiHRUAIzDyFYxUBY2NcnINbVZ0RE0JJioChUzmicK+MK2v1m1nR46j" +
                    "wmn0FK6uYddlQJxYA7h4s2sIXBHJGfgmAj2TthigP55R2bAUg+DWM7tljPsrpKMv9B3mQiFMam8KVlkOCEBmSLLs4Sw2AUaznC7O85y7QVZ8Uu9jpF2GHdVuG1jNDQLQuzGFIvI/sg632WiWc6UZx53jY7RH4egTaQXflBWdSWeJQbOoJsAOhsFhVzkpYn7CSJX9OTSTjnYsq3Nsx8PkQeE7lEGV2E0XH" +
                    "sXdYtk1TOuYKpn1e7uepTtKikBPrsdpZldQ2sl4WHlgA0SleCP/6/oeMPmZ08911RpMCcXFuuW3wthHrUwzrIPh5hQtAMcgC1uQz2ziqaecd+3qgSWWBeG6l/19P2nVhKovY0qSTRTt2VpV004JF7AAIcTDx2PnIFMBO/pqLv0d1O0syzfsRFeLQgPSpXeOWJYu9rih9bAJU8sBmveWemhxV31AjDGErI" +
                    "HbTrXizwDt3fi4B0U93dCM84grl7l7PdQ5iSIpyoQk/bvkbgsPGHlFOqXrPOIRvzMNZi+XIeos33d3RtdpFIc2VvpBxqzrZVviFKufpumETQ7cSeU8DOyUCvQNVyTNu3JLQPpsvnMI6a29Z3nCaZMimGStbxkNVPOrm6QVA2vxvSxv1ktDP+qMwfTOGSXy4lCKOQXPS0fLp9nOBqBvrwUFuvXWsrF9Dxa" +
                    "H9dcRsOms9ozkAtacYjq+A46uLmy0NJgK2hrNr2GWK8CS9AAdztG2oGDNXp9i5Bw9CF5o3YkS0Nh13GTjmPkeXkdP+LTx+ZmRKHFGuga0eLqGHy2xuJwL72nUVvUJ1orSnEsEZl18TVzfbF3s69M0cadpLHovn7bMsX124Dbw5AG8c5+Ne05RTybQrN71WZy3jAs5vrl4e1/nU6N1NujLVWfwt9YYa/dg" +
                    "NmJd2MDGBKA8nU0dKFlNFK8LDe+t0OFN9dwU4m6g6bsdzVdEZ33Vvn+0Ev9izDshZe2kHfB3SXymkt4mkAmX2JVA+3lSh5fmmWrjNUz31WYD/A6LqVb0t4o5Zj1zqB1NomOBj+97KpzjIZUDkfFN/Gs/Xp+/NxvtT2L81yIPL2/8K6Te6UNDnLgkJ0uHbSnfndb2/itIcSi8y/AIjw0Tc4JRY/a+MX+5O" +
                    "OdZpNtR++dWxp4b/Neip0XeNC1627xrnx+XN7v07fP4F"
            };
        }
    }

    /// <summary>A battle at our siege camp over a save and a load, on the game's own types, bare. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class CampSavedBench : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();

        public override object InitializeLifetimeService() => null;

        public string[] Run(string dir)
        {
            InstalledGame.Find();
            return Checks(dir);
        }

        private string[] Checks(string dir)
        {
            void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what.Replace("\r", "").Replace("\n", " / "));
            try { new Walk(dir, Check).Run(); }
            catch (Exception e) { Check(false, "besiege.camp-attacked: a save and a load could not be tried on the game's own types: " + e); }
            return _lines.ToArray();
        }

        private sealed class Walk : LieutenantWorld
        {
            private const double At = 112000;   // the hour of the game's clock here, and of the save
            private const string Campaign = "camp-over-a-save", Dale = "castle_dale";
            private int _read;

            public Walk(string dir, Action<bool, string> check) : base(dir, check) { }

            /// <summary>My realm's hour: Girion besieges a castle of Mordor's, and fights at his camp there with Gothmog, who attacked at that hour (none: no battle).</summary>
            private static Snapshot Hour(double hours, double? began)
            {
                Snapshot s = Picture("player_k", "lord_girion", "castle_mine", hours);
                s.Campaign = Campaign;
                s.Factions["player_k"].AtWar.Add("mordor");
                s.Factions["mordor"].AtWar.Add("player_k");
                s.HostileToWatched.Add("mordor");
                var place = new SettlementRow { Id = Dale, Name = "Dale", Kind = "castle", Faction = "mordor", X = 400, Y = 100, Garrison = 300, GarrisonStrength = 300, WallLevel = 1, BesiegedBy = "player_k", Besieger = "p_girion" };
                s.Settlements.Add(place);
                s.SettlementById[Dale] = place;
                PartyRow girion = s.PartyById["p_girion"];
                girion.X = 401;
                girion.Besieging = girion.TargetSettlement = Dale;
                girion.Doing = "BesiegeSettlement";
                var foe = new PartyRow { Id = "p_gothmog", Leader = "lord_gothmog", Name = "Gothmog", Faction = "mordor", Kind = "lord", Men = 1300, SizeLimit = 1300, Strength = 1700, Speed = 4, FoodDays = 30, X = 401, Y = 101, Doing = "Hold", Spottable = true };
                s.Parties.Add(foe);
                s.PartyById[foe.Id] = foe;
                s.WatchedSees[foe.Id] = new Sighting { Party = foe.Id, By = "Girion", Distance = 1f };
                s.Sieges.Add(new SiegeRow { Settlement = Dale, Besieger = "p_girion", BesiegerFaction = "player_k", StartHours = At - 100, Prep = 1, Attackers = 200, AttackerMen = 200, Defenders = 300, DefenderMen = 300, WallSections = new List<float> { 1, 1 }, WallSectionHp = 1000, CampBattle = began == null ? null : "outside" });
                if (began == null) return s;
                girion.InBattle = foe.InBattle = true;
                s.Battles.Add(new BattleRow
                {
                    Key = "p_gothmog@" + began.Value.ToString("0.00", CultureInfo.InvariantCulture), Kind = "siege_outside", Settlement = Dale, X = 401, Y = 100, StartHours = began.Value,
                    Attackers = new BattleSideRow { Leader = "p_gothmog", Faction = "mordor", Healthy = 1300, StartHealthy = 1300, Parties = { "p_gothmog" } }, Defenders = new BattleSideRow { Leader = "p_girion", Faction = "player_k", Healthy = 200, StartHealthy = 200, Parties = { "p_girion" } }
                });
                return s;
            }

            private void Look(double hours, double? began)
            {
                Snapshot s = Hour(hours, began);
                Background.Ask(() => { Diag.Hours = hours; Brain.Decide(s); return true; }, 20000, out bool _);
                Quiet();
            }

            /// <summary>How often my realm's agent was told that a camp is attacked, since I last looked.</summary>
            private int Told()
            {
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
                string f = Path.Combine(Paths.Data(Campaign), "notices.jsonl");
                if (!File.Exists(f)) return 0;
                string all;
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs)) all = sr.ReadToEnd();
                string fresh = all.Length > _read ? all.Substring(_read) : "";
                _read = all.Length;
                return fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Count(j => (string)j["news"] == "camp_attacked" && (string)j["party"] == "p_girion");
            }

            /// <summary>A game begins, or that save is loaded: the helper's side starts anew, as at every load, and then the save's own files are read.</summary>
            private void Begins(string save)
            {
                Load();
                List<AgentConfig> configs = Bridge.Configs;
                Background.Ask(() => { Brain.Reset(Campaign, save == null ? double.NaN : At, configs, null); Runner.Reset(); return true; }, 20000, out bool _);
                if (save != null) CarryOn.AtLoad(save, At);
                Quiet();
            }

            private string Saved(string name)
            {
                CarryOn.OnSaved(name, SaveMoment.Take());
                Quiet();
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
                return name;
            }

            public void Run()
            {
                Bridge.CampaignId = Campaign;
                World();
                Begins(null);
                Look(At - 3, null);
                Look(At - 2, At - 2);
                Look(At - 1, At - 2);
                Look(At, At - 2);
                int before = Told();
                Begins(Saved("in the battle"));
                Look(At + 1, At - 2);
                Look(At + 2, At - 2);
                int again = Told();
                Look(At + 3, null);
                Look(At + 4, At + 4);
                int another = Told();
                _check(before == 1 && again == 0, "besiege.camp-attacked: a battle at our camp, and the game is saved and loaded while it is fought: told once, not again after the load (told " + before + " before, " + again + " after)");
                _check(another == 1, "besiege.camp-attacked: another battle there after the load is told (" + another + ")");
                // a save made before the battle, loaded after it was told
                Begins(null);
                Look(At - 1, null);
                string save = Saved("before the battle");
                Look(At + 1, At + 1);
                int first = Told();
                Begins(save);
                Look(At + 0.5, null);
                Look(At + 1, At + 1);   // the same enemy comes in the same hour, as he well may
                int second = Told();
                _check(first == 1 && second == 1, "besiege.camp-attacked: a save from before the battle is loaded after it was told, and it begins again: told in the loaded game too (told " + first + ", then " + second + ")");
            }
        }
    }
}
