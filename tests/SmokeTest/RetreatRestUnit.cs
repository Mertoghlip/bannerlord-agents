using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
        /// The unit retreat-rest (ontology/contracts/retreat-rest.md): an army that has retreated from me keeps away from me for a while. First its table alone, then what it changes in the orders of the lords on the map.
        /// Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract" and its section. Every scene on the map is played twice: without the rest, where his
        /// order must lead him at me, and with it, so that a scene that shows nothing is noticed.
        /// </summary>
        private static void RetreatRestTests(string root) => RetreatRestRun(root, new string[0]);

        /// <summary>"SmokeTest --retreat-rest [words]": these checks alone; with words, only the parts whose name holds one of them.</summary>
        private static int RetreatRestAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-retreat-rest");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return RetreatRestAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int RetreatRestAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.Agent = "shadow";
            Settings.AgentDir = Path.Combine(root, "agent");
            Live.CampaignRunning = true;
            RetreatRestRun(root, only);
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private static void RetreatRestRun(string root, string[] only)
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            var moveSink = Runner.MoveSink;
            var releaseSink = Runner.ReleaseSink;
            var thenSink = Runner.ThenSink;
            var stormSink = Runner.StormSink;
            var drillSink = Runner.DrillSink;
            double danger = Library.DangerHours.Default;
            Library.DangerHours.Default = 3;   // as the orders run in the game
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Brain.Reset("smoketest-rest", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "rest_orcs"), "live", "all") }, null);
                Runner.Reset();
                RetreatRest.Reset();
                new RestBench(only).Run();
            }
            finally
            {
                CultureInfo.CurrentCulture = was;
                RetreatRest.Reset();
                Runner.Reset();
                Runner.MoveSink = moveSink;
                Runner.ReleaseSink = releaseSink;
                Runner.ThenSink = thenSink;
                Runner.StormSink = stormSink;
                Runner.DrillSink = drillSink;
                Library.DangerHours.Default = danger;
            }
        }

        private sealed class RestBench
        {
            private const string Home = "castle_home", East = "castle_east", Dale = "town_dale", Vil = "village_dale", Far = "village_far", Mine = "player_k", Me = "main_party";
            private const int Old = 50;   // the message the orders before the retreat answer: the last one their realm's agent was sent

            private readonly string[] _only;
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            private readonly List<string> _next = new List<string>();
            private readonly Dictionary<string, StormRule> _storm = new Dictionary<string, StormRule>();
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly Dictionary<string, string> _besieged = new Dictionary<string, string>();
            private readonly List<BattleRow> _battles = new List<BattleRow>();
            private readonly HashSet<string> _mine = new HashSet<string>();   // my own party, and those of an army I ride in
            private SiegeRow _siege;
            private bool _human = true, _unseen, _peace, _villages;
            private double _hour = 820008;
            private int _id = 71000, _read;
            private PartyRow _he, _i;

            public RestBench(string[] only) { _only = only; }

            public void Run()
            {
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => _next.Add(id + " let go: " + why);
                Runner.ThenSink = (id, then) => _next.Add(id + " then " + then.ToString(Newtonsoft.Json.Formatting.None));
                Runner.StormSink = (party, r) => { if (party != null) _storm[party] = r; };
                Runner.DrillSink = (party, r) => { };
                Named("the table: a retreat", Table);
                Named("the table: whom it holds for", Whom);
                Named("the table: made again, or for no time", Again);
                Named("the table: numbers", Numbers);
                Named("the table: a save and a load", Saved);
                Named("the table: rows that can't be read", Unread);
                Named("the table: from two threads", TwoThreads);
                Named("the hourly look puts the number in", LookNumbers);
                Named("an attack on me", Attacks);
                Named("the time is up", TimeUp);
                Named("what goes on, and what ends", Untouched);
                Named("an army I ride in", MyArmy);
                Named("others go on", Others);
                Named("a new order", NewOrder);
                Named("a relief", Relief);
                Named("a fight against me", Joins);
                Named("a storm", Storms);
                Named("a raid", Raids);
                Named("a new order, over a load", NewOrderLoaded);
                Named("shelter", Shelters);
                Named("over a load", Loaded);
                Named("not one move without a hold", NotOneMove);
                Named("not one move with others held", NotOneMoveMore);
                Named("not one move about others", NotOneMoveAbout);
            }

            private void Named(string name, Action part)
            {
                if (_only.Length > 0 && !_only.Any(name.Contains) || !GroupPieces.Has(name, "not one move with others held", "not one move about others")) return;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try { RetreatRest.Reset(); part(); }
                catch (Exception e) { Check(false, "contract, " + name + ": ended early: " + e.ToString().Replace("\r\n", " | ")); }
                finally { RetreatRest.Reset(); Fresh(); }
                Console.WriteLine("-- step " + name + ": " + clock.ElapsedMilliseconds + " ms");
            }

            // ---------- the table ----------

            private static void Made(string[] parties, double now, double hours, int poke = Old, string realm = "orcs") => RetreatRest.Made(parties, p => realm, r => poke, Mine, now, hours);
            private static string Show(RetreatRest.Row r) => r == null ? "no row" : r.Party + " of " + r.Realm + ", " + r.From.ToString("0.##", CultureInfo.InvariantCulture) + " to " + r.Until.ToString("0.##", CultureInfo.InvariantCulture) + ", " + r.Poke;

            private void Table()
            {
                Check(RetreatRest.Of("p_a", 1000) == null && !RetreatRest.Holds("p_a", 3, 1000) && !RetreatRest.Holds("p_a", -1, 1000) && RetreatRest.Write(1000) == null, "contract 1: with an empty table nothing holds, and nothing goes into the save");
                Made(new[] { "p_a", "p_b" }, 1000, 12);
                RetreatRest.Row a = RetreatRest.Of("p_a", 1000);
                Check(a != null && a.Party == "p_a" && a.Realm == "orcs" && Math.Abs(a.From - 1000) < 1e-6 && Math.Abs(a.Until - 1012) < 1e-6 && a.Poke == Old, "battle-retreat.rest: a retreat in hour 1000: its row runs from then for the set twelve hours (" + Show(a) + ")");
                Check(RetreatRest.Of("p_b", 1000) != null && RetreatRest.Of("p_c", 1000) == null, "battle-retreat.rest-whom: each party of that side has one, and no other");
                Check(RetreatRest.Holds("p_a", Old, 1000) && RetreatRest.Holds("p_a", Old, 1011.99), "battle-retreat.goes-away: an order from before is held back, from the first hour to the last");
                Check(RetreatRest.Of("p_a", 1012) == null && !RetreatRest.Holds("p_a", Old, 1012) && !RetreatRest.Holds("p_a", Old, 1500), "battle-retreat.rest-after: when the twelve hours are over it no longer is (" + Show(RetreatRest.Of("p_a", 1012)) + ")");
                Check(RetreatRest.Holds("p_a", 3, 1005) && RetreatRest.Holds("p_a", -1, 1005), "contract 1: older ones are held too, and one that answers no message");
                Check(!RetreatRest.Holds("p_a", Old + 1, 1000) && !RetreatRest.Holds("p_a", Old + 700, 1005), "battle-retreat.rest-new-order: one that answers a later message isn't");
                Check(!RetreatRest.Holds("p_c", Old, 1005), "battle-retreat.rest-whom: a lord who wasn't there is held by nothing");
                RetreatRest.Reset();
                Check(RetreatRest.Of("p_a", 1000) == null && !RetreatRest.Holds("p_a", Old, 1000), "contract 1: after Reset nothing holds");
                Made(new[] { "p_a" }, 1000.25, 0.5);
                Check(RetreatRest.Holds("p_a", Old, 1000.7) && !RetreatRest.Holds("p_a", Old, 1000.76), "battle-retreat.rest: parts of an hour count (" + Show(RetreatRest.Of("p_a", 1000.3)) + ")");
            }

            private void Whom()
            {
                var realms = new Dictionary<string, string> { ["p_orc"] = "orcs", ["p_dg"] = "dg", ["p_wild"] = "wild", ["p_mine"] = Mine };
                var pokes = new Dictionary<string, int> { ["orcs"] = Old, ["dg"] = 7, ["wild"] = -1, [Mine] = 900 };
                RetreatRest.Made(realms.Keys.ToArray(), p => realms[p], r => pokes[r], Mine, 2000, 12);
                Check(RetreatRest.Of("p_orc", 2001)?.Poke == Old && RetreatRest.Of("p_dg", 2001)?.Poke == 7 && RetreatRest.Of("p_dg", 2001)?.Realm == "dg", "contract 1: several realms on that side: each row has its own realm's number (" + Show(RetreatRest.Of("p_orc", 2001)) + "; " + Show(RetreatRest.Of("p_dg", 2001)) + ")");
                Check(RetreatRest.Holds("p_orc", 20, 2001) && !RetreatRest.Holds("p_dg", 20, 2001), "battle-retreat.rest-new-order: the number 20 is an old one for one realm and a new one for the other");
                Check(RetreatRest.Of("p_wild", 2001)?.Poke == -1 && RetreatRest.Holds("p_wild", -1, 2001), "battle-retreat.rest-whom: a lord of a realm without an agent is held as well (" + Show(RetreatRest.Of("p_wild", 2001)) + ")");
                Check(RetreatRest.Of("p_mine", 2001) == null, "contract 1: a party of my own realm is never taken in (" + Show(RetreatRest.Of("p_mine", 2001)) + ")");
                RetreatRest.Reset();
                Made(new string[0], 2000, 12);
                Check(RetreatRest.Write(2001) == null, "contract 1: nobody is left of that army: no row");
            }

            private void Again()
            {
                Made(new[] { "p_a", "p_b" }, 1000, 12);
                Made(new[] { "p_a" }, 1005, 12, 60);
                RetreatRest.Row a = RetreatRest.Of("p_a", 1006), b = RetreatRest.Of("p_b", 1006);
                Check(a != null && Math.Abs(a.Until - 1017) < 1e-6 && a.Poke == 60, "contract 1: it retreats a second time five hours later: the new row counts (" + Show(a) + ")");
                Check(RetreatRest.Holds("p_a", 55, 1006) && !RetreatRest.Holds("p_b", 55, 1006) && Math.Abs(b.Until - 1012) < 1e-6, "contract 1: an order given between the two is an old one now, and the other party's row stays as it was (" + Show(b) + ")");
                foreach (double none in new[] { 0d, -5 })
                {
                    Made(new[] { "p_a", "p_new" }, 1007, none, 99);
                    a = RetreatRest.Of("p_a", 1008);
                    Check(a != null && Math.Abs(a.Until - 1017) < 1e-6 && a.Poke == 60 && RetreatRest.Of("p_new", 1007) == null, "battle-retreat.rest: the setting stands at " + none.ToString(CultureInfo.InvariantCulture) + " and it retreats again: nothing new is kept, and the older row stays (" + Show(a) + "; " + Show(RetreatRest.Of("p_new", 1007)) + ")");
                }
            }

            private void Numbers()
            {
                RetreatRest.Made(new[] { "p_a", "p_b", "p_dg" }, p => p == "p_dg" ? "dg" : "orcs", r => int.MaxValue, Mine, 1000, 12);
                Check(new[] { -1, 0, Old, 2000000000 }.All(n => RetreatRest.Holds("p_a", n, 1000)), "contract 1: before the number is known every order counts as an old one");
                Check(string.Join(",", RetreatRest.Unnumbered(1001).OrderBy(x => x)) == "dg,orcs", "contract 1: the realms that still want a number, each once (" + string.Join(", ", RetreatRest.Unnumbered(1001)) + ")");
                int done = RetreatRest.Number("orcs", Old);
                RetreatRest.Row a = RetreatRest.Of("p_a", 1001);
                Check(done == 2 && a.Poke == Old && Math.Abs(a.From - 1000) < 1e-6 && Math.Abs(a.Until - 1012) < 1e-6, "contract 1: the number goes into both rows of that realm, and their hours stay (" + done + "; " + Show(a) + ")");
                Check(RetreatRest.Holds("p_a", Old, 1001) && !RetreatRest.Holds("p_a", Old + 1, 1001) && RetreatRest.Holds("p_dg", Old + 1, 1001), "battle-retreat.rest-new-order: from then on a new order of that realm counts, and the other realm still waits for its number");
                Check(RetreatRest.Unnumbered(1001).SequenceEqual(new[] { "dg" }), "contract 1: only the other realm wants one still (" + string.Join(", ", RetreatRest.Unnumbered(1001)) + ")");
                done = RetreatRest.Number("orcs", 70);
                Check(done == 0 && RetreatRest.Of("p_a", 1001).Poke == Old, "contract 1: a row that has its number keeps it (" + done + "; " + Show(RetreatRest.Of("p_a", 1001)) + ")");
                Check(RetreatRest.Number("nobody", 5) == 0, "contract 1: a realm without a row: nothing is numbered");
                done = RetreatRest.Number("dg", -1);
                Check(done == 1 && RetreatRest.Unnumbered(1001).Count == 0 && RetreatRest.Holds("p_dg", -1, 1001) && !RetreatRest.Holds("p_dg", 0, 1001), "contract 1: a realm without an agent gets -1, and wants none any more (" + done + "; " + Show(RetreatRest.Of("p_dg", 1001)) + ")");
                RetreatRest.Reset();
                Made(new[] { "p_a" }, 1000, 12, int.MaxValue);
                Check(RetreatRest.Unnumbered(1012).Count == 0, "contract 1: a row that no longer holds wants no number (" + string.Join(", ", RetreatRest.Unnumbered(1012)) + ")");
            }

            private static JArray Kept(double now) => RetreatRest.Write(now) is JArray w ? JArray.Parse(w.ToString()) : null;   // as text, the way it lies in the save

            private void Saved()
            {
                RetreatRest.Made(new[] { "p_a", "p_dg" }, p => p == "p_dg" ? "dg" : "orcs", r => r == "dg" ? int.MaxValue : Old, Mine, 1000.125, 12);
                Made(new[] { "p_over" }, 980, 12);
                JArray kept = Kept(1005);
                Check(kept != null && kept.Count == 2 && kept.All(r => new[] { "party", "realm", "from", "until", "poke" }.All(k => r[k] != null)), "contract 1, Write: the two rows that hold, each with its five fields, and none whose time is over (" + kept?.ToString(Newtonsoft.Json.Formatting.None) + ")");
                RetreatRest.Reset();
                RetreatRest.Read(kept, 1005);
                RetreatRest.Row a = RetreatRest.Of("p_a", 1005), d = RetreatRest.Of("p_dg", 1005);
                Check(a != null && Math.Abs(a.From - 1000.125) < 1e-6 && Math.Abs(a.Until - 1012.125) < 1e-6 && a.Poke == Old && a.Realm == "orcs", "battle-retreat.rest-load: a load brings back what held then, with the hours that were left (" + Show(a) + ")");
                Check(d != null && d.Poke == int.MaxValue && RetreatRest.Unnumbered(1005).SequenceEqual(new[] { "dg" }), "contract 1: a save between the retreat and its number: after the load that row still wants one (" + Show(d) + "; " + string.Join(", ", RetreatRest.Unnumbered(1005)) + ")");
                Check(RetreatRest.Number("dg", 7) == 1 && !RetreatRest.Holds("p_dg", 8, 1005) && RetreatRest.Holds("p_dg", 7, 1005), "contract 1: and gets it then (" + Show(RetreatRest.Of("p_dg", 1005)) + ")");
                Check(RetreatRest.Write(1013) == null, "contract 1, Write: once nothing holds any more there is nothing to keep");
                // read again: it adds, and the caller clears
                RetreatRest.Reset();
                Made(new[] { "p_other" }, 1004, 12);
                RetreatRest.Read(kept, 1005);
                Check(RetreatRest.Of("p_other", 1005) != null && RetreatRest.Of("p_a", 1005) != null, "contract 1, Read: it adds to what is there");
                RetreatRest.Reset();
                RetreatRest.Read(null, 1005);
                RetreatRest.Read(new JArray(), 1005);
                Check(RetreatRest.Write(1005) == null, "battle-retreat.rest-load: a save without them, or from before there were any: nothing holds");
            }

            private void Unread()
            {
                Made(new[] { "p_a", "p_b" }, 1000, 12);
                JArray kept = Kept(1005);
                JObject good = (JObject)kept[0];
                JObject With(string name, JToken value) { var r = (JObject)good.DeepClone(); r["party"] = "p_bad"; r[name] = value; return r; }
                JObject Lacks(string name) { var r = (JObject)good.DeepClone(); r["party"] = "p_bad"; r.Remove(name); return r; }
                foreach (var (what, bad) in new (string, JToken)[]
                {
                    ("a word instead of a row", "rubbish"), ("a number", 5), ("null", JValue.CreateNull()), ("a list", new JArray(1, 2)), ("a row without a party", new JObject { ["realm"] = "orcs", ["from"] = 1000, ["until"] = 1012, ["poke"] = 5 }),
                    ("one without its end", Lacks("until")), ("one whose end is a word", With("until", "soon")), ("one from after the hour loaded", With("from", 1005.5))
                })
                {
                    RetreatRest.Reset();
                    RetreatRest.Read(new JArray(kept[0].DeepClone(), bad, kept[1].DeepClone()), 1005);
                    Check(RetreatRest.Of("p_a", 1005) != null && RetreatRest.Of("p_b", 1005) != null && RetreatRest.Of("p_bad", 1005) == null, (what.StartsWith("one from") ? "battle-retreat.rest-load" : "contract 1, Read") + ": " + what + " is left out, and the others are read (" + Show(RetreatRest.Of("p_bad", 1005)) + ")");
                }
                foreach (var (what, bad) in new (string, JToken)[] { ("an object", new JObject { ["p"] = 1 }), ("a word", "rubbish"), ("null", JValue.CreateNull()) })
                {
                    RetreatRest.Reset();
                    RetreatRest.Read(bad, 1005);
                    Check(RetreatRest.Write(1005) == null, "contract 1, Read: " + what + " in place of the list: nothing holds, and nothing is thrown");
                }
            }

            private void TwoThreads()
            {
                Exception wrong = null;
                var stop = new ManualResetEventSlim();
                Task[] all = Enumerable.Range(0, 4).Select(k => Task.Run(() =>
                {
                    try
                    {
                        for (int i = 0; i < 4000 && !stop.IsSet; i++)
                            switch ((i + k) % 6)
                            {
                                case 0: Made(new[] { "p_" + i % 40, "p_x" }, 1000 + i % 5, 12, i % 3 == 0 ? int.MaxValue : i); break;
                                case 1: RetreatRest.Holds("p_" + i % 40, i, 1003); break;
                                case 2: RetreatRest.Write(1003); break;
                                case 3: RetreatRest.Number("orcs", i); break;
                                case 4: RetreatRest.Unnumbered(1003); break;
                                default: if (i % 50 == 0) RetreatRest.Reset(); RetreatRest.Of("p_x", 1003); break;
                            }
                    }
                    catch (Exception e) { wrong = wrong ?? e; stop.Set(); }
                })).ToArray();
                bool ended = Task.WaitAll(all, 30000);
                Check(ended && wrong == null, "contract 1: the game's thread and the helper use it at once: nothing breaks (" + (ended ? wrong == null ? "sixteen thousand steps" : wrong.GetType().Name + ": " + wrong.Message : "it hangs") + ")");
            }

            // ---------- the map ----------

            private static PartyRow Lord(string id, string leader, string name, string faction, float x, float y, double strength) => new PartyRow
            {
                Id = id, Leader = leader, Name = name, Faction = faction, Kind = "lord", Men = (int)strength, SizeLimit = (int)strength + 300, Strength = (float)strength, Speed = 4, FoodDays = 30, Gold = 5000, X = x, Y = y,
                Doing = "Hold", Spottable = true, Morale = 80
            };
            private PartyRow Put(PartyRow p) { _parties.Add(p); return p; }
            private PartyRow Ours(string id, string name, float x, float y, double strength = 700) => Put(Lord("p_" + id, "lord_" + id, name, "orcs", x, y, strength));
            private PartyRow Enemy(string id, string name, float x, float y, double strength = 200) => Put(Lord("p_" + id, "lord_" + id, name, Mine, x, y, strength));

            private static SettlementRow Place(string id, string name, string kind, string faction, float x, float y, int garrison) => new SettlementRow
            {
                Id = id, Name = name, Kind = kind, Faction = faction, X = x, Y = y, Garrison = garrison, GarrisonStrength = garrison, WallLevel = 1, MarketFood = 0
            };

            private Snapshot Picture()
            {
                foreach (PartyRow p in _parties)
                {
                    RetreatRest.Row r = RetreatRest.Of(p.Id, _hour);   // as the hourly copy has it
                    p.RestsTill = r?.Until ?? double.NaN;
                    p.RestsPoke = r?.Poke ?? -1;
                }
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-rest";
                s.HumanPlays = _human;
                if (_unseen) s.WatchedSees.Remove(Me);
                if (_peace) { s.Factions["orcs"].AtWar.Remove(Mine); s.Factions[Mine].AtWar.Remove("orcs"); s.HostileToWatched.Remove(Mine); s.HostileToPlayer.Remove("orcs"); }
                Add(s, Place(Home, "Home Keep", "castle", "orcs", 500, 600, 2000));
                Add(s, Place(East, "East Keep", "castle", "orcs", 700, 600, 600));
                Add(s, Place(Dale, "Dale", "town", Mine, 600, 500, 10));
                if (_villages) foreach (SettlementRow v in new[] { Place(Vil, "Lake Village", "village", Mine, 640, 460, 0), Place(Far, "Far Village", "village", Mine, 560, 460, 0) }) { v.VillageState = "Normal"; Add(s, v); }
                foreach (string id in new[] { Home, East }) s.InspectedByWatched.Add(id);
                foreach (KeyValuePair<string, string> b in _besieged) { s.SettlementById[b.Key].BesiegedBy = s.PartyById[b.Value].Faction; s.SettlementById[b.Key].Besieger = b.Value; }
                s.Battles.AddRange(_battles);
                if (_siege != null)
                {
                    s.SettlementById[Dale].Besieger = _siege.Besieger;
                    s.SettlementById[Dale].BesiegedBy = _siege.BesiegerFaction;
                    _siege.Attackers = _parties.Where(p => p.Besieging == Dale).Sum(p => p.Strength);
                    _siege.AttackerMen = (int)_siege.Attackers;
                    s.Sieges.Add(_siege);
                }
                return s;
            }

            /// <summary>Six in the morning, long after the last scene: Grishnakh in the middle of nowhere with 1,000 men, and I with so many, so near.</summary>
            private void Fresh(double mine = 600, float x = 606, float y = 600, float hisX = 600, float hisY = 600)
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                Runner.Reset();
                RetreatRest.Reset();
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;
                _parties.Clear(); _besieged.Clear(); _battles.Clear(); _storm.Clear(); _moves.Clear(); _next.Clear(); _mine.Clear();
                _siege = null;
                _human = true; _unseen = _peace = _villages = false;
                _he = Ours("he", "Grishnakh", hisX, hisY, 1000);
                _i = Put(Lord(Me, "main_hero", "Aragorn", Mine, x, y, mine));
                _mine.Add(Me);
            }

            private void Look() { Diag.Hours = _hour; Brain.Decide(Picture()); }
            private void Hours(int n) { for (int i = 0; i < n; i++) { _hour++; Look(); } }

            private static ToolOrder Order(PartyRow lord, string tool, string at = null, string target = null, int poke = Old, params (string Name, double Value)[] settings)
            {
                var o = new ToolOrder { Tool = tool, Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = at, Target = target, Realm = "orcs", Poke = poke };
                if (at != null && (tool == "defend" || tool == "harass")) o.Places.Add(at);
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                return o;
            }

            private int Give(ToolOrder o) { Look(); Heard(); _moves.Clear(); _next.Clear(); Runner.Start(++_id, o); return _id; }
            private static ToolInstance Run(int id) => Runner.All().FirstOrDefault(t => t.Id == id);

            /// <summary>What the agent was told of these lords' orders since the last time it was asked.</summary>
            private List<string> Heard()
            {
                Files.FlushAll();
                if (ReadIf(Path.Combine(Brain.Dir, "notices.jsonl")).Length < _read) _read = 0;
                string all = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl")), fresh = all.Length > _read ? all.Substring(_read) : "";
                _read = all.Length;
                return fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Where(j => (string)j["kind"] == "tool").Select(j => (string)j["text"] ?? "").ToList();
            }

            private static string Say(Move m) => m.Verb == null ? "no move" : (m.Verb + " " + (m.Party ?? m.Place ?? (m.Verb == "toward" ? m.X.ToString("0") + "," + m.Y.ToString("0") : ""))).Trim();
            private List<Move> Moves(int id) => _moves.Where(m => m.Key == id).Select(m => m.Value).ToList();
            private Move Last(int id) => Moves(id).LastOrDefault();
            private string Did(int id) => Moves(id).Count == 0 ? "no move" : string.Join(", ", Moves(id).Select(Say).Skip(Math.Max(0, Moves(id).Count - 5)));
            private static bool Goes(Move m) => m.Verb != null && m.Verb != "hold";
            /// <summary>A move at me: at my own party or at one of an army I ride in. Closing in on me and staying near counts, for lords who strike at me together begin with it.</summary>
            private bool AtMe(Move m) => m.Party != null && _mine.Contains(m.Party) && Goes(m);
            private static bool At(Move m, PartyRow p) => m.Party == p.Id && Goes(m);

            /// <summary>He and those named retreated from me this hour.</summary>
            private void Retreats(double hours = 12, params PartyRow[] others) => Made(new[] { _he }.Concat(others).Select(p => p.Id).ToArray(), _hour, hours);

            /// <summary>
            /// One scene, played twice. set: the world and his order. Without a retreat the order must lead him at me within three hours. With one, no move of his in the next eleven hours is at me, and the last of
            /// before no longer stands; then the time is up, and it does.
            /// </summary>
            private void Scene(string what, Func<ToolOrder> set, string rule = "battle-retreat.goes-away", bool quiet = true)
            {
                ToolOrder o = set();
                int id = Give(o);
                Hours(3);
                bool plain = Moves(id).Any(AtMe);
                Check(plain, "this bench: " + what + ": without a retreat his order leads him at me (" + Did(id) + ")");
                if (!plain) return;
                // the order runs, and then he retreats
                id = Give(set());
                Hours(1);
                Retreats();
                Heard();
                int had = _moves.Count;
                Hours(11);
                List<Move> since = _moves.Skip(had).Where(m => m.Key == id).Select(m => m.Value).ToList();
                Check(!since.Any(AtMe) && !AtMe(Last(id)), rule + ": " + what + ": he has retreated from me: for the next eleven hours nothing leads him at me, and the move that did no longer stands (" + (since.Count == 0 ? "no move; the last is " + Say(Last(id)) : string.Join(", ", since.Select(Say).Take(6))) + ")");
                Check(Run(id) != null && !_next.Any(n => n.StartsWith(id + " ")), "battle-retreat.rest-after: " + what + ": his order stands meanwhile (" + (Run(id) == null ? "it is gone" : "it stands") + "; " + string.Join(" / ", _next.Take(3)) + ")");
                if (quiet) { List<string> told = Heard(); Check(told.Count == 0, "battle-retreat.rest-after: " + what + ": and his realm's agent hears nothing of an order given up, stuck or turned away (" + (told.Count == 0 ? "nothing" : string.Join(" / ", told.Take(3))) + ")"); }
                had = _moves.Count;
                Hours(3);
                since = _moves.Skip(had).Where(m => m.Key == id).Select(m => m.Value).ToList();
                Check(since.Any(AtMe), "battle-retreat.rest-after: " + what + ": when the twelve hours are over the order leads him at me again, by itself (" + (since.Count == 0 ? "no move" : string.Join(", ", since.Select(Say).Take(6))) + ")");
            }

            private void Attacks()
            {
                Scene("told to attack me", () => { Fresh(); return Order(_he, "engage", target: Me); });
                Scene("told to hunt me", () => { Fresh(); return Order(_he, "hunt", target: Me); });
                Scene("he guards East Keep, and I come near it", () => { Fresh(300, 706, 600, 700, 600); return Order(_he, "defend", East); }, quiet: false);
                Scene("he harasses Dale, and I ride about there", () => { Fresh(300, 606, 506, 600, 520); return Order(_he, "harass", Dale, settings: ("raids", 0)); }, quiet: false);
            }

            /// <summary>What isn't an attack on me goes on, and what ends an order ends it all the same.</summary>
            private void Untouched()
            {
                Fresh();
                int id = Give(Order(_he, "shadow", target: Me));
                Hours(1);
                Retreats();
                _moves.Clear();
                _i.X += 40;
                Hours(3);
                Check(Moves(id).Any(m => m.Verb == "shadow" && m.Party == Me), "contract 2: an order that only shadows me goes on (" + Did(id) + ")");
                foreach (bool rests in new[] { false, true })
                {
                    Fresh();
                    id = Give(Order(_he, "engage", target: Me));
                    Hours(1);
                    if (rests) Retreats();
                    _peace = true;
                    Hours(3);
                    bool over = Run(id) == null || _next.Any(n => n.StartsWith(id + " "));
                    Check(over, (rests ? "contract 2: his attack is held from me, and our realms make peace: that ends it all the same (" : "this bench: our realms make peace: that ends an attack (") + (over ? string.Join(" / ", _next.Take(2)) : "it stands; " + Did(id)) + ")");
                    _peace = false;
                }
            }

            /// <summary>To the hour: held in the last of them, and free with the first after it. The setting counts, not the twelve.</summary>
            private void TimeUp()
            {
                foreach (int hours in new[] { 1, 5, 12, 30 })
                {
                    Fresh();
                    int id = Give(Order(_he, "engage", target: Me));
                    Hours(1);
                    Retreats(hours + 0.5);
                    int had = _moves.Count;
                    Hours(hours);
                    bool held = !_moves.Skip(had).Any(m => AtMe(m.Value));
                    had = _moves.Count;
                    Hours(1);
                    Check(held && _moves.Skip(had).Any(m => AtMe(m.Value)), "battle-retreat.rest: it is set to " + hours + " hours and a half: he keeps away through hour " + hours + " and goes in the next (" + (held ? "" : "he went earlier; ") + Did(id) + ")");
                }
                // hours without a sight of me don't count either
                foreach (bool rests in new[] { false, true })
                {
                    Fresh();
                    int hunts = Give(Order(_he, "engage", target: Me));
                    Hours(1);
                    if (rests) Retreats();
                    _unseen = true;
                    Heard();
                    int blind = _moves.Count;
                    Hours(9);
                    _unseen = false;
                    string said = string.Join(" / ", Heard().Take(3));
                    if (rests) Check(!_moves.Skip(blind).Any(m => m.Key == hunts && Goes(m.Value)), "contract 2: nobody sees me: an attack held from me doesn't ride to where I was last seen either (" + Did(hunts) + ")");
                    bool stands = Run(hunts) != null && !_next.Any(n => n.StartsWith(hunts + " "));
                    int then = _moves.Count;
                    Hours(4);
                    if (!rests) Check(!stands, "this bench: nobody sees me for nine hours: without a retreat his attack ends by itself (" + string.Join(" / ", _next.Take(2)) + ")");
                    else Check(stands && _moves.Skip(then).Any(m => m.Key == hunts && AtMe(m.Value)), "battle-retreat.rest-after: nobody sees me for nine of the twelve hours: they don't count as lost from sight, and when the time is up he goes at me (" + (stands ? "it stands" : string.Join(" / ", _next.Take(2)) + "; told: " + said) + "; " + Did(hunts) + ")");
                }
                // a day and a quarter without a step: nobody is told that he hasn't set out for it
                Fresh();
                int run = Give(Order(_he, "engage", target: Me));
                Retreats(30);
                Heard();
                Hours(29);
                List<string> told = Heard();
                Check(told.Count == 0 && Run(run) != null, "contract 2: held for thirty hours: those hours don't count as hours in which he came no closer (" + (told.Count == 0 ? "told nothing" : string.Join(" / ", told.Take(3))) + (Run(run) == null ? "; the order is gone" : "") + ")");
            }

            /// <summary>I ride in Faramir's army, with Boromir beside me.</summary>
            private (PartyRow Leader, PartyRow Beside) WithFaramir(double each = 200)
            {
                PartyRow far = Enemy("far", "Faramir", _i.X, _i.Y, each), bor = Enemy("bor", "Boromir", _i.X, _i.Y, each);
                foreach (PartyRow p in new[] { far, bor, _i }) { p.ArmyLeader = far.Id; p.Attached = p != far; }
                far.ArmyParties = 3;
                far.ArmyMen = far.Men + bor.Men + _i.Men;
                far.ArmyStrength = far.Strength + bor.Strength + _i.Strength;
                _mine.Add(far.Id); _mine.Add(bor.Id);
                return (far, bor);
            }

            private void MyArmy()
            {
                Scene("I ride in Faramir's army, and he is told to attack Faramir", () => { Fresh(200); return Order(_he, "engage", target: WithFaramir().Leader.Id); }, "battle-retreat.rest-whom");
                Scene("I ride in Faramir's army, and he is told to attack Boromir, who rides in it too", () => { Fresh(200); return Order(_he, "engage", target: WithFaramir().Beside.Id); }, "battle-retreat.rest-whom");
                Scene("I lead an army, and he is told to attack Boromir, who rides in it", () =>
                {
                    Fresh(200);
                    PartyRow bor = Enemy("bor", "Boromir", _i.X, _i.Y);
                    _i.ArmyLeader = bor.ArmyLeader = Me; bor.Attached = true; _i.ArmyParties = 2; _i.ArmyMen = 400; _i.ArmyStrength = 400;
                    _mine.Add(bor.Id);
                    return Order(_he, "engage", target: bor.Id);
                }, "battle-retreat.rest-whom");
            }

            private void Others()
            {
                // the same lord, another enemy
                Fresh(300, 640, 600);
                PartyRow foe = Enemy("foe", "Halbarad", 594, 600);
                int id = Give(Order(_he, "engage", target: foe.Id));
                Retreats();
                Hours(3);
                Check(Moves(id).Any(m => At(m, foe)), "battle-retreat.rest-whom: he is told to attack Halbarad, far from me: that goes on (" + Did(id) + ")");
                // Faramir's army without me in it
                Fresh(300, 640, 600);
                PartyRow far = Enemy("far", "Faramir", 594, 600);
                id = Give(Order(_he, "engage", target: far.Id));
                Retreats();
                Hours(3);
                Check(Moves(id).Any(m => At(m, far)), "battle-retreat.rest-whom: and an attack on a lord of mine whose army I don't ride in (" + Did(id) + ")");
                // a lord who wasn't in that battle
                Fresh();
                PartyRow other = Ours("other", "Radbug", 600, 604, 1000);
                id = Give(Order(other, "engage", target: Me));
                Retreats();
                Hours(3);
                Check(Moves(id).Any(AtMe), "battle-retreat.rest-whom: another lord of the realm, who wasn't there, is told to attack me: he goes (" + Did(id) + ")");
                // a guard: at others he may strike
                Fresh(200, 712, 600, 700, 600);
                foe = Enemy("foe", "Halbarad", 694, 600);
                id = Give(Order(_he, "defend", East));
                Retreats();
                Hours(6);
                Check(Moves(id).Any(m => At(m, foe)) && !Moves(id).Any(AtMe), "contract 2: he guards East Keep, I am on one side of it and Halbarad on the other: he strikes at Halbarad and not at me (" + Did(id) + ")");
                // where nobody retreated nothing is held: rows of others in the table
                Fresh();
                id = Give(Order(_he, "engage", target: Me));
                Made(new[] { "p_somebody", "p_else" }, _hour, 12);
                Hours(3);
                Check(Moves(id).Any(AtMe), "battle-retreat.rest-whom: other lords are in the table, he isn't: he goes at me (" + Did(id) + ")");
            }

            private void NewOrder()
            {
                foreach (var (what, poke, goes) in new[] { ("an order that answers a message sent after the retreat", Old + 1, true), ("one that answers the last message from before it, though it comes only now", Old, false), ("one that answers a message from long before", 3, false), ("one without a message", -1, false) })
                {
                    Fresh();
                    int id = Give(Order(_he, "engage", target: Me));
                    Hours(1);
                    Retreats();
                    Hours(2);
                    Runner.Ended(id, "a new order");
                    id = Give(Order(_he, "engage", target: Me, poke: poke));
                    Hours(3);
                    Check(Moves(id).Any(AtMe) == goes, "battle-retreat.rest-new-order: " + what + ": " + (goes ? "he goes at me at once" : "he still keeps away") + " (" + Did(id) + ")");
                }
                // the very same order once more: it isn't started anew, and still it is a new one
                foreach (var (what, poke, goes) in new[] { ("in an answer to a new message", Old + 1, true), ("in an answer to the last one from before", Old, false) })
                {
                    Fresh();
                    int id = Give(Order(_he, "engage", target: Me));
                    Hours(1);
                    Retreats();
                    Hours(2);
                    int had = _moves.Count;
                    Runner.GivenAgain(id, Order(_he, "engage", target: Me, poke: poke));
                    Hours(3);
                    Check(_moves.Skip(had).Any(m => m.Key == id && AtMe(m.Value)) == goes && Run(id) != null, "battle-retreat.rest-new-order: the same order is given once more, " + what + ": " + (goes ? "that ends it for him at once" : "nothing changes") + " (" + Did(id) + ")");
                }
                // a changed number is no new order
                Fresh();
                int run = Give(Order(_he, "engage", target: Me));
                Hours(1);
                Retreats();
                Hours(1);
                int from = _moves.Count;
                Runner.Adjust(run, new Dictionary<string, double> { ["give_up_odds"] = 2 }, new AgentChannel.AgentOrder { Poke = Old + 1, File = "rest-" + run, Lord = _he.Leader, Do = "adjust", Received = DateTime.Now });
                Hours(3);
                Check(!_moves.Skip(from).Any(m => AtMe(m.Value)), "contract 2: a number of the running order is changed: that is no new order, and he keeps away (" + Did(run) + ")");
                // one lord's new order is his alone
                Fresh();
                PartyRow two = Ours("two", "Radbug", 600, 604, 1000);
                int a = Give(Order(_he, "engage", target: Me));
                Runner.Start(++_id, Order(two, "engage", target: Me));
                int b = _id;
                Hours(1);
                Retreats(12, two);
                Hours(1);
                Runner.Ended(b, "a new order");
                from = _moves.Count;
                Runner.Start(++_id, Order(two, "engage", target: Me, poke: Old + 1));
                b = _id;
                Hours(3);
                Check(!_moves.Skip(from).Any(m => m.Key == a && AtMe(m.Value)) && _moves.Skip(from).Any(m => m.Key == b && AtMe(m.Value)), "battle-retreat.rest-new-order: two retreated, and one gets a new order: it ends for him alone (" + Did(a) + "; " + Did(b) + ")");
            }

            private void Relief()
            {
                ToolOrder Relieves(Action<PartyRow> more = null)
                {
                    Fresh(300, 700, 603, 680, 600);
                    _i.Besieging = East; _i.TargetSettlement = East; _i.Doing = "BesiegeSettlement";
                    _besieged[East] = Me;
                    more?.Invoke(_i);
                    return Order(_he, "relieve", East);
                }
                Scene("told to relieve East Keep, which I besiege myself", () => Relieves(), quiet: false);
                Scene("told to relieve East Keep, which Faramir besieges, and I ride in his army", () => Relieves(i => { PartyRow far = WithFaramir(100).Leader; _besieged[East] = far.Id; foreach (PartyRow p in _parties.Where(p => _mine.Contains(p.Id))) { p.Besieging = p.TargetSettlement = East; p.Doing = "BesiegeSettlement"; } }), "battle-retreat.rest-whom", false);
                // another besieges it
                Fresh(300, 600, 700, 680, 600);
                PartyRow foe = Enemy("foe", "Halbarad", 700, 603, 300);
                foe.Besieging = foe.TargetSettlement = East; foe.Doing = "BesiegeSettlement";
                _besieged[East] = foe.Id;
                int id = Give(Order(_he, "relieve", East));
                Retreats();
                Hours(3);
                Check(Moves(id).Any(m => At(m, foe)), "contract 2: Halbarad besieges it, and I am far away: the relief goes on (" + Did(id) + ")");
            }

            private void Joins()
            {
                BattleRow Fight(PartyRow ours, PartyRow foe)
                {
                    ours.InBattle = foe.InBattle = true;
                    return new BattleRow
                    {
                        Key = foe.Id + "@" + _hour.ToString("0", CultureInfo.InvariantCulture), Kind = "field", X = ours.X, Y = ours.Y, StartHours = _hour,
                        Attackers = new BattleSideRow { Leader = foe.Id, Faction = foe.Faction, Healthy = foe.Men, StartHealthy = foe.Men, Power = 1f, Advantage = 1f, Morale = 60f, Parties = { foe.Id } },
                        Defenders = new BattleSideRow { Leader = ours.Id, Faction = ours.Faction, Healthy = ours.Men, StartHealthy = ours.Men, Power = 1f, Advantage = 1f, Morale = 60f, Parties = { ours.Id } }
                    };
                }
                foreach (bool me in new[] { true, false })
                    foreach (bool rests in new[] { false, true })
                    {
                        Fresh(900, me ? 602 : 660, 600);
                        PartyRow friend = Ours("friend", "Radbug", 602, 600, 500), foe = me ? _i : Enemy("foe", "Halbarad", 602, 600, 900);
                        int id = Give(Order(_he, "hold"));
                        Hours(1);
                        if (rests) Retreats();
                        _battles.Add(Fight(friend, foe));
                        Hours(2);
                        bool rides = Moves(id).Any(m => At(m, foe) || m.Party == friend.Id);
                        if (!me) Check(rides, "contract 2: Radbug fights Halbarad a short way off, and " + (rests ? "he has retreated from me: he rides to help all the same" : "nobody retreated: he rides to help") + " (" + Did(id) + ")");
                        else if (!rests) continue;   // to a fight of mine nobody rides anyway, retreat or not
                        else Check(!rides, "battle-retreat.goes-away: Radbug fights against me a short way off: he has just retreated from me and doesn't join it (" + Did(id) + ")");
                    }
            }

            private void Storms()
            {
                bool Free() => _storm.TryGetValue(_he.Id, out StormRule r) && r != null && !r.Hold;
                string Rule() => _storm.TryGetValue(_he.Id, out StormRule r) && r != null ? r.Hold ? "the storm is held" : "the camp may storm" : "no word on the storm";
                int Camp(bool inside)
                {
                    Fresh(100, inside ? 600 : 660, inside ? 500 : 560, 600, 503);
                    if (inside) _i.InSettlement = Dale;
                    int id = Give(Order(_he, "besiege", Dale, null, Old, ("relief_ratio", 5), ("storm_guard", 0), ("storm_whole_realm", 2)));
                    Hours(1);
                    _he.Besieging = _he.TargetSettlement = Dale; _he.Doing = "BesiegeSettlement";
                    _siege = new SiegeRow
                    {
                        Settlement = Dale, Besieger = _he.Id, BesiegerFaction = "orcs", StartHours = _hour, Prep = 1, PrepRate = 0, WallLevel = 1, Advantage = 1, Defenders = 300, DefenderMen = 300, AttackerMorale = 80,
                        WallSections = new List<float> { 0, 0 }, WallSectionHp = 1000, WallsDown = true, WallShare = 0
                    };
                    Hours(3);
                    return id;
                }
                int run = Camp(true);
                Check(Free(), "this bench: he besieges Dale, the walls are down, and I am inside: without a retreat his camp may storm (" + Rule() + ")");
                Retreats();
                Heard();
                int had = _moves.Count;
                bool ever = false;
                for (int h = 0; h < 11; h++) { Hours(1); ever |= Free(); }
                List<string> told = Heard();
                Check(told.Count == 0, "battle-retreat.rest-after: and nobody is told that the storm hasn't begun (" + (told.Count == 0 ? "told nothing" : string.Join(" / ", told.Take(2))) + ")");
                Check(!ever, "battle-retreat.rest-no-storm: he has retreated from me, and I am inside Dale: his camp doesn't storm it in all those hours (" + Rule() + ")");
                Check(Run(run) != null && !_moves.Skip(had).Any(m => m.Key == run && Goes(m.Value) && m.Value.Place != Dale), "battle-retreat.rest-no-storm: the camp stays, and so does his order (" + Did(run) + ")");
                Hours(2);
                Check(Free(), "battle-retreat.rest-after: the twelve hours are over: it may storm (" + Rule() + ")");
                Camp(true);
                Retreats();
                Hours(2);
                bool held = !Free();
                _i.InSettlement = null; _i.X = 660; _i.Y = 560;
                Hours(2);
                Check(held && Free(), "battle-retreat.rest-no-storm: I leave Dale before the time is up: from then on it may storm (" + Rule() + ")");
                Camp(false);
                Retreats();
                Hours(2);
                Check(Free(), "contract 2: I am not in Dale: the siege goes on, and its storm with it (" + Rule() + ")");
                Camp(true);
                Retreats();
                Runner.GivenAgain(_id, Order(_he, "besiege", Dale, null, Old + 1, ("relief_ratio", 5), ("storm_guard", 0), ("storm_whole_realm", 2)));
                Hours(2);
                Check(Free(), "battle-retreat.rest-new-order: his realm's agent gives the siege order again after the retreat: it may storm, though I am inside (" + Rule() + ")");
                // I am inside with Faramir, whose army I ride in
                Camp(true);
                PartyRow far = WithFaramir(50).Leader;
                foreach (PartyRow p in _parties.Where(p => _mine.Contains(p.Id))) p.InSettlement = Dale;
                Retreats();
                Hours(2);
                Check(!Free(), "battle-retreat.rest-no-storm: I am inside as one of Faramir's army: it holds too (" + Rule() + "; " + far.Name + ")");
            }

            /// <summary>His army fought me at a village and retreated: he doesn't go back to burn it under my eyes.</summary>
            private void Raids()
            {
                int At(float mine, float his, float x = 640)
                {
                    Fresh(300, x, mine, 640, his);
                    _villages = true;
                    return Give(Order(_he, "raid", Vil));
                }
                bool GoesThere(int id, int from = 0) => _moves.Skip(from).Any(m => m.Key == id && Goes(m.Value) && (m.Value.Place == Vil || m.Value.Party == Me));
                int run = At(461, 470);
                Hours(3);
                Check(GoesThere(run), "this bench: he is told to raid Lake Village, and I stand beside it with 300 men to his 1,000: without a retreat he goes there (" + Did(run) + ")");
                run = At(461, 470);
                Hours(1);
                Retreats();
                Heard();
                int had = _moves.Count;
                Hours(11);
                Check(!GoesThere(run, had) && !(Goes(Last(run)) && Last(run).Place == Vil), "battle-retreat.goes-away: he retreated from me there, and I am still beside the village: he doesn't go back to raid it, and the move that sent him there no longer stands (" + Did(run) + ")");
                List<string> told = Heard();
                Check(Run(run) != null && !_next.Any(n => n.StartsWith(run + " ")) && told.Count == 0, "battle-retreat.rest-after: and his order stands, without a word of being stuck or given up (" + string.Join(" / ", _next.Concat(told).Take(3)) + ")");
                had = _moves.Count;
                Hours(3);
                Check(GoesThere(run, had), "battle-retreat.rest-after: the twelve hours are over: he goes there again by himself (" + Did(run) + ")");
                // I ride away before that
                run = At(461, 470);
                Hours(1);
                Retreats();
                Hours(3);
                had = _moves.Count;
                _i.X = 760; _i.Y = 560;
                Hours(3);
                Check(GoesThere(run, had) || Last(run).Place == Vil, "contract 2: I ride away from the village while the time still runs: the raid is no move at me any more, and goes on (" + Did(run) + ")");
                // a raid elsewhere
                foreach (bool rests in new[] { false, true })
                {
                    Fresh(300, 640, 461, 570, 470);
                    _villages = true;
                    run = Give(Order(_he, "raid", Far));
                    if (rests) Retreats();
                    Hours(4);
                    Check(Moves(run).Any(m => Goes(m) && m.Place == Far), (rests ? "contract 2: he has retreated from me, and I am at Lake Village: his raid on Far Village goes on (" : "this bench: he is told to raid Far Village: he goes there (") + Did(run) + ")");
                }
            }

            /// <summary>A new order after the retreat, and then a save and a load: the rest is still over for him, and only for him.</summary>
            private void NewOrderLoaded()
            {
                Fresh();
                PartyRow two = Ours("two", "Radbug", 600, 604, 1000);
                Give(Order(_he, "engage", target: Me));
                Runner.Start(++_id, Order(two, "engage", target: Me));
                int b = _id;
                Hours(1);
                Retreats(12, two);
                Hours(1);
                Runner.Ended(b - 1, "a new order");
                Runner.Start(++_id, Order(_he, "engage", target: Me, poke: Old + 1));
                int a = _id, had = _moves.Count;
                Hours(1);
                bool goes = Last(a).Party == Me;
                Load(Kept(_hour));
                had = _moves.Count;
                Hours(4);
                Check(goes && _moves.Skip(had).Where(m => m.Key == a).All(m => m.Value.Verb != "hold") && AtMe(Last(a)), "battle-retreat.rest-new-order: a new order leads him at me, and after a save and a load it still does (" + Did(a) + ")");
                Check(!_moves.Skip(had).Any(m => m.Key == b && AtMe(m.Value)) && !AtMe(Last(b)), "battle-retreat.rest-load: the other lord, without a new order, is still held after the load (" + Did(b) + ")");
                Hours(8);
                Check(_moves.Skip(had).Any(m => m.Key == b && AtMe(m.Value)), "battle-retreat.rest-after: and goes when his twelve hours are over (" + Did(b) + ")");
            }

            private void Shelters()
            {
                // how many times his strength mine is, his order's own number (null: as it comes, 1.5), and whether he goes to shelter
                foreach (var (mine, caution, shelters) in new (double, double?, bool)[] { (1300, null, false), (1900, null, true), (1900, 3, false), (3600, 3, true), (3600, 0, false) })
                {
                    Fresh(mine, 505, 609, 505, 600);
                    ToolOrder o = Order(_he, "engage", target: Me);
                    o.Settings["give_up_odds"] = 10;
                    if (caution != null) o.Settings["caution"] = caution.Value;
                    int id = Give(o);
                    Retreats();
                    _moves.Clear();
                    Hours(6);
                    bool went = Moves(id).Any(m => m.Place == Home || m.Place == East);
                    string what = "I have " + mine.ToString("#,0", CultureInfo.InvariantCulture) + " near his 1,000, and his order shelters at " + (caution ?? 1.5).ToString(CultureInfo.InvariantCulture) + " times";
                    Check(went == shelters, "battle-retreat.goes-away: " + what + ": " + (shelters ? "I am a danger like any other enemy, and he goes to shelter" : "he doesn't go to shelter") + " (" + Did(id) + ")");
                    Check(!Moves(id).Any(AtMe), "battle-retreat.goes-away: " + what + ": and he doesn't go at me (" + Did(id) + ")");
                    if (!shelters) Check(!Moves(id).Any(Goes), "battle-retreat.goes-away: " + what + ": he has nothing else to do, so he stands where he is (" + Did(id) + ")");
                }
                // a danger like any other enemy: what I would be for him if my name were Halbarad's
                foreach (double mine in new[] { 1300d, 1900, 2600 })
                {
                    Fresh(mine, 505, 609, 505, 600);
                    Retreats();
                    int id = Give(Order(_he, "hold"));
                    Hours(6);
                    string me = string.Join(", ", Moves(id).Select(Say));
                    Fresh(100, 660, 700, 505, 600);
                    Enemy("foe", "Halbarad", 505, 609, mine);
                    id = Give(Order(_he, "hold"));
                    Hours(6);
                    string he = string.Join(", ", Moves(id).Select(Say));
                    if (mine > 2000) Check(he.Contains(Home), "this bench: Halbarad with " + mine.ToString("#,0", CultureInfo.InvariantCulture) + " near his 1,000, and Home Keep close by, sends him to shelter (" + he + ")");
                    Check(me == he, "battle-retreat.goes-away: he is told to stand, and " + mine.ToString("#,0", CultureInfo.InvariantCulture) + " men are near: he does the same whether they are mine or Halbarad's (" + me + "; " + he + ")");
                }
            }

            // ---------- where nothing holds, nothing changes ----------

            /// <summary>A world by chance: up to five lords of ours, each under some order, up to four of mine and I among them. Everybody rides as his moves say.</summary>
            private string Played(int seed, string how)
            {
                var rnd = new Random(seed);
                float At(int from, int by) => from + rnd.Next(-by, by + 1);
                Brain.Reset("smoketest-rest", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(Settings.AgentDir ?? Path.GetTempPath(), "rest_worlds"), "live", "all") }, null);
                Fresh(rnd.Next(100, 2500), At(610, 60), At(580, 60), At(600, 50), At(580, 50));
                _hour = 900006 + 240 * seed;   // the same day each time, and nothing remembered from the last world
                _read = 0;
                bool far = how.StartsWith("far");   // farplain: the same without a retreat
                if (far) { _i.X = 1400; _i.Y = 1400; }
                var ours = new List<PartyRow> { _he }; var theirs = new List<PartyRow> { _i };
                foreach (string n in new[] { "Radbug", "Shagrat", "Gorbag", "Snaga" }.Take(rnd.Next(5))) ours.Add(Ours(n.ToLowerInvariant(), n, At(620, 90), At(570, 80), rnd.Next(200, 1600)));
                foreach (string n in new[] { "Halbarad", "Faramir", "Boromir" }.Take(1 + rnd.Next(3))) theirs.Add(Enemy(n.ToLowerInvariant(), n, At(620, 90), At(570, 80), rnd.Next(100, 1600)));
                if (rnd.Next(3) == 0) { PartyRow b = theirs[1]; b.X = 700; b.Y = 602; b.Besieging = b.TargetSettlement = East; b.Doing = "BesiegeSettlement"; _besieged[East] = b.Id; }
                Look(); Heard(); _moves.Clear(); _next.Clear();
                _id = 500000 + 100 * seed;   // the same numbers each time, for the orders of an hour are gone through by them
                int first = _id + 1;
                foreach (PartyRow p in ours)
                {
                    PartyRow foe = theirs[far ? 1 + rnd.Next(theirs.Count - 1) : rnd.Next(theirs.Count)];
                    ToolOrder o;
                    switch (rnd.Next(8))
                    {
                        case 0: case 1: o = Order(p, "engage", target: foe.Id); break;
                        case 2: o = Order(p, "hunt", target: foe.Id); break;
                        case 3: o = Order(p, "shadow", target: foe.Id); break;
                        case 4: o = Order(p, "defend", rnd.Next(2) == 0 ? East : Home); break;
                        case 5: o = Order(p, "harass", Dale, settings: ("raids", 0)); break;
                        case 6: o = _besieged.Count > 0 ? Order(p, "relieve", East) : Order(p, "goto", East); break;
                        default: o = Order(p, "hold"); break;
                    }
                    Runner.Start(++_id, o);
                }
                string[] all = ours.Select(p => p.Id).ToArray();
                if (how == "others") Made(new[] { "p_somebody", "p_else" }, _hour, 30);
                if (how == "over") Made(all, _hour - 13, 12);
                if (how == "newer") Made(all, _hour, 30, Old - 1);
                if (how == "far" || how == "held") Made(all, _hour, 30);
                for (int h = 0; h < 14; h++)
                {
                    int had = _moves.Count;
                    Hours(1);
                    foreach (PartyRow p in ours)
                    {
                        Move m = _moves.Where(x => Runner.All().Any(t => t.Id == x.Key && t.Order.Party == p.Id)).Select(x => x.Value).LastOrDefault();
                        PartyRow to = m.Party == null ? null : _parties.FirstOrDefault(q => q.Id == m.Party);
                        if (m.Verb == null || m.Verb == "hold" || to == null && m.Verb != "toward") continue;
                        double dx = (to?.X ?? m.X) - p.X, dy = (to?.Y ?? m.Y) - p.Y, d = Math.Sqrt(dx * dx + dy * dy);
                        if (d < 1.5) continue;
                        p.X += (float)(dx / d * Math.Min(3.3, d - 1)); p.Y += (float)(dy / d * Math.Min(3.3, d - 1));
                    }
                    foreach (PartyRow p in theirs.Where(p => p.Besieging == null && (!far || p != _i))) { p.X += rnd.Next(-3, 4); p.Y += rnd.Next(-3, 4); }
                }
                // who comes first within an hour isn't settled, so each lord's moves stand together, and the messages by their words
                return string.Join("\n", _moves.OrderBy(m => m.Key).Select(m => (m.Key - first) + " " + Say(m.Value) + (m.Value.Party == null && m.Value.Place == null ? " " + m.Value.X.ToString("0.0", CultureInfo.InvariantCulture) + " " + m.Value.Y.ToString("0.0", CultureInfo.InvariantCulture) : "")))
                       + "\n" + string.Join("\n", _next.Select(n => System.Text.RegularExpressions.Regex.Replace(n, "^\\d+", "")).Concat(Heard().Select(x => System.Text.RegularExpressions.Regex.Replace(x, @"\b(Spring|Summer|Autumn|Winter) \d+, \d+", "that day"))).OrderBy(x => x, StringComparer.Ordinal));
            }

            /// <summary>The same worlds over and over: where no order is held from me, not a move and not a word differs.</summary>
            // in three steps, so that they can run side by side; the worlds played plainly are made once for those that run in the same program
            private static string[] _plain;
            private string[] Plain => _plain ?? (_plain = Enumerable.Range(0, 120).Select(s => Played(s, "")).ToArray());

            private void NotOneMove() => NotOneMove(("", "played a second time, with an empty table"), ("others", "with two parties in the table that aren't there"));

            private void NotOneMove(params (string how, string what)[] hows)
            {
                int worlds = Plain.Length;
                string[] plain = Plain;
                int moves = plain.Sum(p => p.Split('\n').Length);
                foreach (var (how, what) in hows)
                {
                    int other = 0; string first = null;
                    for (int s = 0; s < worlds; s++)
                    {
                        string now = Played(s, how);
                        if (now == plain[s]) continue;
                        // a few of these worlds don't run the same twice even without all this: held against several plain ones then
                        var plains = new HashSet<string> { plain[s] }; bool same = false;
                        for (int k = 0; k < 6 && !same; k++) { plains.Add(Played(s, "")); same = plains.Contains(now) || plains.Contains(now = Played(s, how)); }
                        if (same) continue;
                        other++;
                        string[] a = plain[s].Split('\n'), b = now.Split('\n'); int at = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(k => a[k] != b[k]);
                        first = first ?? "world " + s + ", line " + at + ": " + b[Math.Min(at, b.Length - 1)] + " and not " + a[Math.Min(at, a.Length - 1)];
                    }
                    Check(other == 0, "battle-retreat.rest-whom: " + worlds + " worlds by chance, " + moves + " moves and messages, " + what + ": not one move and not one word differs (" + other + " worlds differ" + (first == null ? "" : "; " + first) + ")");
                }
            }

            private void NotOneMoveMore()
            {
                NotOneMove(("over", "with everybody in the table, and their time was over an hour ago"), ("newer", "with everybody in the table, and every order answers a later message"));
                string[] plain = Plain;
                int worlds = plain.Length, mine = plain.Count(p => p.Contains(" " + Me));
                int held = Enumerable.Range(0, worlds).Count(s => Played(s, "held") != plain[s]);
                Check(mine > 20 && held > 20, "this bench: in " + mine + " of these worlds somebody goes at me, and with a hold on every order " + held + " run otherwise: so a change would show");
            }

            private void NotOneMoveAbout()
            {
                const int worlds = 120;
                // held, but I am nowhere near: only orders about others
                int away = 0; string one = null;
                for (int s = 0; s < worlds; s++)
                {
                    string without = Played(s, "farplain"), with = Played(s, "far");
                    if (without == with) continue;
                    var plains = new HashSet<string> { without }; bool same = false;
                    for (int k = 0; k < 6 && !same; k++) { plains.Add(Played(s, "farplain")); same = plains.Contains(with) || plains.Contains(with = Played(s, "far")); }
                    if (same) continue;
                    away++; one = one ?? "world " + s;
                }
                Check(away == 0, "battle-retreat.rest-whom: the same worlds with me far away, and every lord held from me: they do all they would have done (" + away + " worlds differ" + (one == null ? "" : ", first " + one) + ")");
            }

            // ---------- a save and a load ----------

            private void Load(JArray rests)
            {
                List<JObject> kept = Runner.All().OrderBy(t => t.Id).Select(t => Runner.Export(t.Id)).Where(j => j != null).Select(j => JObject.Parse(j.ToString())).ToList();
                Runner.Reset();
                RetreatRest.Reset();
                RetreatRest.Read(rests, _hour);
                foreach (JObject j in kept) if (Runner.Resume(j, null) is string why) Check(false, "contract: an order is carried on over a load (" + why + ")");
            }

            private void Loaded()
            {
                Fresh();
                int id = Give(Order(_he, "engage", target: Me));
                Hours(1);
                Retreats();
                Hours(5);
                Load(Kept(_hour));
                int had = _moves.Count;
                Hours(6);
                bool held = !_moves.Skip(had).Any(m => AtMe(m.Value));
                Hours(2);
                Check(held && _moves.Skip(had).Any(m => AtMe(m.Value)), "battle-retreat.rest-load: a save five hours after the retreat, and its load: he keeps away for the hours that were left, and then goes at me (" + (held ? "" : "he went at once; ") + Did(id) + ")");
                // the battle is undone
                Fresh();
                id = Give(Order(_he, "engage", target: Me));
                Hours(1);
                Retreats();
                Hours(2);
                had = _moves.Count;
                Load(null);
                Hours(2);
                Check(_moves.Skip(had).Any(m => AtMe(m.Value)), "battle-retreat.rest-load: a save from before that battle is loaded: nothing of the retreat holds, and he goes at me (" + Did(id) + ")");
                // his order keeps its number
                Fresh();
                id = Give(Order(_he, "engage", target: Me, poke: Old + 1));
                Hours(1);
                Retreats();
                Load(Kept(_hour));
                had = _moves.Count;
                Hours(3);
                JObject kept = Runner.Export(id);
                Check((int?)kept?["order"]?["poke"] == Old + 1 && _moves.Skip(had).All(m => m.Value.Verb != "hold"), "contract 1: an order that answers a later message keeps its number over a save and a load, and isn't held then either (" + (kept?["order"]?["poke"]?.ToString() ?? "no number") + "; " + Did(id) + ")");
            }

            // ---------- the number, at the hourly look ----------

            private static void Message(string realm, int n, double hour) =>
                AgentChannel.For(realm).OnPoke(n, hour, new List<Trigger> { new Trigger { Hours = hour, Kind = "quiet_day", Text = "A full day." } }, "report");

            /// <summary>The hourly look of the helper: as the orders see it, and as the realms' agents do.</summary>
            private void HourlyLook() { _hour++; Look(); if (RetreatRest.Unnumbered(_hour).Count > 0) { Diag.Hours = _hour; Brain.OnHour(Picture()); } }

            private void LookNumbers()
            {
                Fresh();
                Look();
                Message("orcs", 812, _hour);
                int id = Give(Order(_he, "engage", target: Me, poke: 812));
                Hours(1);
                RetreatRest.Made(new[] { _he.Id, "p_dg" }, p => p == "p_dg" ? "dg" : "orcs", r => int.MaxValue, Mine, _hour, 12);
                HourlyLook();
                RetreatRest.Row a = RetreatRest.Of(_he.Id, _hour), d = RetreatRest.Of("p_dg", _hour);
                Check(a?.Poke == 812, "contract 1: the retreat's rows have no number yet: the next hourly look puts in the last message his realm's agent was sent, 812 (" + Show(a) + ")");
                Check(d?.Poke == -1 && RetreatRest.Unnumbered(_hour).Count == 0, "battle-retreat.rest-whom: a realm without an agent gets -1, and its rows don't stay unnumbered (" + Show(d) + "; " + string.Join(", ", RetreatRest.Unnumbered(_hour)) + ")");
                Check(RetreatRest.Holds(_he.Id, 812, _hour) && !RetreatRest.Holds(_he.Id, 813, _hour), "battle-retreat.rest-new-order: so an answer to the next message counts as a new order (" + Did(id) + ")");
                // a save between the retreat and its number, and a message after it
                RetreatRest.Reset();
                RetreatRest.Made(new[] { _he.Id, "p_dg" }, p => p == "p_dg" ? "dg" : "orcs", r => int.MaxValue, Mine, _hour, 12);
                Load(Kept(_hour));
                HourlyLook();
                a = RetreatRest.Of(_he.Id, _hour); d = RetreatRest.Of("p_dg", _hour);
                Check(a != null && a.Poke != int.MaxValue && a.Poke >= 812 && d?.Poke == -1 && RetreatRest.Unnumbered(_hour).Count == 0, "battle-retreat.rest-load: a save between the retreat and its number is loaded: the next look puts it right, for the realm with an agent and for the one without (" + Show(a) + "; " + Show(d) + ")");
                Message("orcs", 813, _hour);
                Check(a != null && !RetreatRest.Holds(_he.Id, Math.Max(813, a.Poke + 1), _hour), "battle-retreat.rest-new-order: and the answer to a message sent after that isn't held");
            }
        }
    }
}
