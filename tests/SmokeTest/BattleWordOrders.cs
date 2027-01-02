using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// A word moves nobody on the map: the answer to it names the lords of that realm whose orders lead them at me just then (battle-word.moves-nobody, named-lords; contract battle-word, section 3). The whole way on a
        /// made-up map: a realm's agent orders its lords, an hour passes, and it gives its commander a word. Written from the entries and the contract alone.
        /// </summary>
        private static void BattleWordOrdersTests(string root)
        {
            Action<int, Move> moveSink = Runner.MoveSink; Action<int, string> releaseSink = Runner.ReleaseSink;
            InstalledGame.Find();   // what waits for the game's own thread asks the game's own classes
            var bench = new WordOrders(root);
            try { Runner.MoveSink = (id, m) => { }; Runner.ReleaseSink = (id, why) => { }; bench.Run(); }
            catch (Exception e) { Check(false, "contract battle-word 3: the lords under orders against me ended early: " + e.ToString().Replace("\r\n", " | ")); }
            finally { Runner.MoveSink = moveSink; Runner.ReleaseSink = releaseSink; RetreatRest.Reset(); foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over"); }
        }

        private sealed class WordOrders
        {
            private const string Me = "main_party", Mine = "player_k", East = "castle_east", Dale = "town_dale", Vil = "village_dale";
            private readonly string _dir;
            private double _hour = 840000;
            private int _poke = 96000, _stage;
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly Dictionary<string, string> _besieged = new Dictionary<string, string>();
            private bool _unseen;
            private PartyRow _i, _azog, _bolg;
            public WordOrders(string root) { _dir = Path.Combine(root, "word_orders"); }

            private static PartyRow Lord(string id, string leader, string name, string faction, float x, float y, int men) => new PartyRow
            {
                Id = id, Leader = leader, Name = name, Faction = faction, Kind = "lord", Men = men, SizeLimit = men + 300, Strength = men, Speed = 4, FoodDays = 30, Gold = 5000, X = x, Y = y, Doing = "Hold", Spottable = true, Morale = 80
            };
            private PartyRow Ours(string id, string name, float x, float y, int men = 1000) { PartyRow p = Lord("p_" + id, "lord_" + id, name, "orcs", x, y, men); _parties.Add(p); return p; }
            private PartyRow Enemy(string id, string name, float x, float y, int men = 300) { PartyRow p = Lord("p_" + id, "lord_" + id, name, Mine, x, y, men); _parties.Add(p); return p; }
            private static SettlementRow Place(string id, string name, string kind, string faction, float x, float y, int garrison) => new SettlementRow { Id = id, Name = name, Kind = kind, Faction = faction, X = x, Y = y, Garrison = garrison, GarrisonStrength = garrison, WallLevel = 1 };

            private Snapshot World()
            {
                foreach (PartyRow p in _parties) { RetreatRest.Row r = RetreatRest.Of(p.Id, _hour); p.RestsTill = r?.Until ?? double.NaN; p.RestsPoke = r?.Poke ?? -1; }
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-word-orders";
                s.HumanPlays = true;
                Add(s, Place("castle_home", "Home Keep", "castle", "orcs", 500, 600, 2000));
                Add(s, Place(East, "East Keep", "castle", "orcs", 700, 600, 600));
                Add(s, Place(Dale, "Dale", "town", Mine, 600, 500, 10));
                SettlementRow v = Place(Vil, "Lake Village", "village", Mine, 640, 460, 0); v.VillageState = "Normal"; Add(s, v);
                foreach (string id in new[] { "castle_home", East }) s.InspectedByWatched.Add(id);
                foreach (KeyValuePair<string, string> b in _besieged) { s.SettlementById[b.Key].BesiegedBy = s.PartyById[b.Value].Faction; s.SettlementById[b.Key].Besieger = b.Value; }
                if (_unseen) s.WatchedSees.Remove(Me);
                return s;
            }

            /// <summary>Azog and Bolg near me, in the middle of nowhere; nobody has an order.</summary>
            private void Fresh(float x = 606, float y = 600)
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                Runner.Reset();
                RetreatRest.Reset();
                _parties.Clear(); _besieged.Clear(); _waits.Clear(); _unseen = false;
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 3 + 6;
                _azog = Ours("azog", "Azog", 600, 600); _bolg = Ours("bolg", "Bolg", 600, 604);
                _i = Lord(Me, "main_hero", "Aragorn", Mine, x, y, 500); _parties.Add(_i);
                while (Background.ToMain.TryDequeue(out _)) { }
                Brain.Reset("smoketest-word-orders-" + ++_stage, double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", _dir, "live", "all") }, null);
                Hours(1);
                Files.FlushAll();
                if (_stage == 1) Thread.Sleep(1500);
            }
            /// <summary>
            /// The clock runs: the game's own thread takes what waits for it, then the hour comes. Its part of an order asks the whole campaign, which isn't there: so each order I gave is begun here by hand, as the game would have
            /// begun it: a new one ends the lord's last one, "hold" only ends it, "adjust" leaves it as it is.
            /// </summary>
            private void Hours(int n)
            {
                for (; n > 0; n--)
                {
                    while (Background.ToMain.TryDequeue(out Action a)) try { a(); } catch (Exception) { }
                    foreach (Newtonsoft.Json.Linq.JObject o in _waits)
                    {
                        string lord = (string)o["lord"], tool = (string)o["do"];
                        if (tool == "adjust") continue;
                        PartyRow p = _parties.First(x => x.Leader == lord);
                        foreach (ToolInstance t in Runner.All().Where(x => x.Order.Lord == lord).ToList()) Runner.Ended(t.Id, "another order");
                        if (tool == "hold") continue;
                        string target = (string)o["target"];
                        var order = new ToolOrder { Tool = tool, Lord = lord, LordName = p.Name, Party = p.Id, Target = target == null || target == Me ? target : _parties.First(x => x.Leader == target).Id, At = (string)o["at"], Realm = "orcs" };
                        if (order.At != null) order.Places.Add(order.At);
                        foreach (Newtonsoft.Json.Linq.JProperty s in (o["settings"] as Newtonsoft.Json.Linq.JObject)?.Properties() ?? Enumerable.Empty<Newtonsoft.Json.Linq.JProperty>()) order.Settings[s.Name] = (double)s.Value;
                        Runner.Start(++_poke + 500000, order);
                    }
                    _waits.Clear();
                    _hour++;
                    Brain.OnHour(World());
                }
                Files.FlushAll();
            }
            private readonly List<Newtonsoft.Json.Linq.JObject> _waits = new List<Newtonsoft.Json.Linq.JObject>();

            private string Receipts => ReadIf(Path.Combine(_dir, "receipts.log"));
            /// <summary>One answer with this in it; what the receipts say of it, a line each.</summary>
            private string[] Give(string body)
            {
                int n = ++_poke, before = Receipts.Length;
                if (Newtonsoft.Json.Linq.JObject.Parse("{" + body.Replace('\'', '"') + "}")["orders"] is Newtonsoft.Json.Linq.JArray given) _waits.AddRange(given.OfType<Newtonsoft.Json.Linq.JObject>());
                AgentChannel.For("orcs").OnPoke(n, _hour, new List<Trigger> { new Trigger { Hours = _hour, Kind = "quiet_day", Text = "A full day." } }, "report");
                string path = Path.Combine(_dir, "orders", "poke-" + n + ".json");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, "{\"poke\": " + n + ", " + body.Replace('\'', '"') + "}");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(-0.8));
                Files.FlushAll();
                AgentChannel.Scan();
                Files.FlushAll();
                string all = Receipts;
                return all.Substring(Math.Min(before, all.Length)).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            }
            private static string Show(string[] said) => said.Length == 0 ? "no line" : string.Join(" / ", said);
            private static string Word(string[] said, int i) => said.FirstOrDefault(l => l.Contains(" word " + i + " (")) ?? "";
            private const string Starts = ". A word moves nobody on the map. Under orders against Aragorn now: ";
            /// <summary>The lords a line names; "" when it has no such sentence.</summary>
            private static string Named(string line) { int i = line.IndexOf(Starts, StringComparison.Ordinal); return i < 0 ? line.Contains("moves nobody") || line.Contains("Under orders") ? "otherwise: " + line : "" : line.Substring(i + Starts.Length).TrimEnd('.'); }

            private const string ForRealm = "'battle_word': {'for': 'realm', 'say': 'Hold back.'}";
            private void Names(string rule, string what, string want, string word = ForRealm)
            {
                string[] said = Give(word);
                Check(Word(said, 1).Contains(": KEPT. ") || Word(said, 1).Contains(": CHANGED. "), "this bench: " + what + ": the word itself is taken (" + Show(said) + ")");
                Check(Named(Word(said, 1)) == want, rule + ": " + what + ": " + (want.Length == 0 ? "nothing is said of it" : "named are " + want) + " (" + Show(said) + ")");
            }
            private string Order(string who, string rest) => "{'lord': 'lord_" + who + "', " + rest + "}";
            private void Orders(params string[] orders) { string[] said = Give("'orders': [" + string.Join(", ", orders) + "]"); Hours(1); string[] no = said.Where(l => l.Contains("REFUSED")).ToArray(); if (no.Length > 0) Check(false, "this bench: the orders are taken (" + Show(no) + ")"); }

            public void Run()
            {
                const string Azog = "Azog [lord_azog] ", Bolg = "Bolg [lord_bolg] ";
                Fresh();
                Names("battle-word.moves-nobody", "nobody has an order", "");
                Orders(Order("azog", "'do': 'engage', 'target': 'main_party'"), Order("bolg", "'do': 'hold'"));
                Names("battle-word.moves-nobody", "Azog is told to attack me, and Bolg holds", Azog + "(engage)");
                Orders(Order("bolg", "'do': 'hunt', 'target': 'main_party'"));
                Names("battle-word.named-lords", "Bolg hunts me as well", Azog + "(engage), " + Bolg + "(hunt)");

                // whom a word is for
                Names("battle-word.named-lords", "a word for Bolg names only him", Bolg + "(hunt)", "'battle_word': {'for': 'lord_bolg', 'say': 'Go.'}");
                Ours("radbug", "Radbug", 590, 600);
                Hours(1);
                Names("battle-word.named-lords", "a word for a lord who has no such order names nobody", "", "'battle_word': {'for': 'lord_radbug', 'say': 'Go.'}");
                string both = Azog + "(engage), " + Bolg + "(hunt)";
                string[] said = Give("'battle_word': [{'for': 'lord_azog', 'say': 'Go.'}, {'for': 'town_nowhere', 'say': 'Go.'}, {'for': 'castle_east', 'say': 'Go.'}, {'for': 'realm', 'say': 'Go on.'}, {'for': 'lord_bolg', 'say': 'Go on.'}]");
                Check(Named(Word(said, 1)) == Azog + "(engage)" && Named(Word(said, 3)) == both && Named(Word(said, 4)) == "" && Named(Word(said, 5)) == Bolg + "(hunt)", "battle-word.named-lords: several words in one answer: each for a lord names him, the first of the others names all, the next says nothing of it (" + Show(said) + ")");
                Check(Word(said, 2).Contains("REFUSED") && Named(Word(said, 2)) == "", "contract 3: and a refused one says nothing of it");
                said = Give("'battle_word': {'for': 'castle_east', 'end': true}");
                Check(Word(said, 1).Contains("ENDED. ended, as you asked.") && Named(Word(said, 1)) == "", "contract 3: nor does one that is ended (" + Show(said) + ")");
                string line = Word(Give(ForRealm.Replace("'say'", "'odd': 1, 'say'")), 1);
                int parts = line.IndexOf("Nobody knows these parts", StringComparison.Ordinal), goes = line.IndexOf("Of several that fit a battle", StringComparison.Ordinal), under = line.IndexOf(Starts, StringComparison.Ordinal);
                Check(parts > 0 && goes > parts && under > goes && line.EndsWith("(hunt).", StringComparison.Ordinal), "contract 3: it stands at the very end, behind the parts nobody knows and what goes before what (" + line + ")");

                // orders in the same answer
                said = Give("'orders': [" + Order("azog", "'do': 'hold'") + "], " + ForRealm);
                Check(Named(Word(said, 1)) == Bolg + "(hunt)", "battle-word.named-lords: Azog gets another order in the same answer: he is left out (" + Show(said) + ")");
                Hours(1);
                said = Give("'orders': [" + Order("bolg", "'do': 'adjust', 'settings': {'bigger_ratio': 2}") + "], " + ForRealm);
                Check(Named(Word(said, 1)) == Bolg + "(hunt)", "contract 3: Bolg's order is only adjusted: it stands, and he is named (" + Show(said) + ")");
                Hours(1);
                Orders(Order("bolg", "'do': 'hold'"));
                Names("battle-word.moves-nobody", "both hold by now", "");

                // another order in an earlier answer, which the game's clock hasn't reached yet
                Orders(Order("azog", "'do': 'engage', 'target': 'main_party'"), Order("bolg", "'do': 'hunt', 'target': 'main_party'"));
                Names("battle-word.named-lords", "both go at me again", both);
                said = Give("'orders': [" + Order("azog", "'do': 'hold'") + "]");
                Check(!Show(said).Contains("REFUSED"), "this bench: his new order is taken (" + Show(said) + ")");
                Names("battle-word.named-lords", "Azog got another order in an earlier answer, and no hour has passed since: he is left out", Bolg + "(hunt)");
                Hours(1);
                Names("battle-word.named-lords", "and so he is an hour later", Bolg + "(hunt)");

                // one who can only follow or watch
                Fresh();
                Orders(Order("azog", "'do': 'shadow', 'target': 'main_party'"), Order("bolg", "'do': 'engage', 'target': 'main_party'"));
                Names("battle-word.named-lords", "Azog only shadows me, and Bolg attacks", Bolg + "(engage)");
                // another lord of mine, near me or not
                Fresh(640, 600);
                Enemy("foe", "Halbarad", 594, 600);
                Hours(1);
                Orders(Order("azog", "'do': 'engage', 'target': 'lord_foe'"));
                Names("battle-word.named-lords", "Azog attacks a lord of mine whose army I don't ride in", "");

                // he rests after a retreat
                Fresh();
                Orders(Order("azog", "'do': 'engage', 'target': 'main_party'"));
                double until = _hour + 9;
                RetreatRest.Made(new[] { "p_azog" }, p => "orcs", r => _poke, Mine, _hour, 9);
                Hours(1);
                Names("battle-word.named-lords", "Azog has retreated from me and rests", Azog + "(engage, resting until " + Text.When(until) + ")");

                // an army I ride in
                Fresh();
                PartyRow far = Enemy("far", "Faramir", 606, 600, 200);
                foreach (PartyRow p in new[] { far, _i }) { p.ArmyLeader = far.Id; p.Attached = p != far; }
                far.ArmyParties = 2; far.ArmyMen = far.Men + _i.Men; far.ArmyStrength = far.ArmyMen;
                Hours(1);
                Orders(Order("azog", "'do': 'engage', 'target': 'lord_far'"));
                Names("contract 3", "I ride in Faramir's army, and Azog is told to attack Faramir", Azog + "(engage)");
                _unseen = true;
                Hours(1);
                Names("contract 3", "the same, and that realm sees Faramir but not me: it isn't told that I ride with him", "");
                _unseen = false;
                Hours(1);
                Names("contract 3", "and once it sees me again he is named", Azog + "(engage)");

                // a guard: only while he is really going at me
                foreach (bool near in new[] { false, true })
                {
                    Fresh(near ? 706 : 606, 600);
                    _azog.X = 700; _azog.Y = 600; _i.Men = 300; _i.Strength = 300;
                    Hours(1);
                    Orders(Order("azog", "'do': 'defend', 'at': 'castle_east'"));
                    Hours(2);
                    Names("contract 3", near ? "Azog guards East Keep, and I have come beside it: he goes at me" : "Azog guards East Keep, and I am far away: he would strike at me only if I came", near ? Azog + "(defend)" : "");
                }

                // the relief of a place I besiege, the siege of one I am in, a raid at a village I am at
                foreach (bool seen in new[] { true, false })
                {
                    string but = seen ? "" : ", and that realm doesn't see me";
                    Fresh(700, 603);
                    _azog.X = 680; _i.Men = 300; _i.Strength = 300; _i.Besieging = _i.TargetSettlement = East; _i.Doing = "BesiegeSettlement"; _besieged[East] = Me;
                    Hours(1);
                    Orders(Order("azog", "'do': 'relieve', 'at': 'castle_east'"));
                    _unseen = !seen;
                    Hours(1);
                    // his move goes straight at my own party, which counts out of sight, too: a realm reads who besieges a place of its own
                    Names("contract 3", "I besiege East Keep, and Azog is told to relieve it" + but, Azog + "(relieve)");

                    Fresh(600, 500);
                    _azog.X = 600; _azog.Y = 503; _i.InSettlement = Dale; _i.Men = 100; _i.Strength = 100;
                    Hours(1);
                    Orders(Order("azog", "'do': 'besiege', 'at': 'town_dale', 'settings': {'relief_ratio': 5}"));
                    _unseen = !seen;
                    Hours(1);
                    Names("contract 3", "I am in Dale, and Azog is told to besiege it" + but, seen ? Azog + "(besiege)" : "");

                    Fresh(640, 461);
                    _azog.X = 640; _azog.Y = 470; _i.Men = 300; _i.Strength = 300; _i.InSettlement = Vil;
                    Hours(1);
                    Orders(Order("azog", "'do': 'raid', 'at': 'village_dale'"));
                    _unseen = !seen;
                    Hours(1);
                    Names("contract 3", "I am at Lake Village, and Azog is told to raid it" + but, seen ? Azog + "(raid)" : "");
                }
                // a siege elsewhere
                Fresh(606, 600);
                _azog.X = 600; _azog.Y = 503;
                Hours(1);
                Orders(Order("azog", "'do': 'besiege', 'at': 'town_dale', 'settings': {'relief_ratio': 5}"));
                Names("contract 3", "Azog besieges Dale, and I am not in it", "");

                // right after a load, before the realm's first hour
                Fresh();
                Orders(Order("azog", "'do': 'engage', 'target': 'main_party'"));
                Brain.Reset("smoketest-word-orders-load", _hour, new List<AgentConfig> { AgentConfig.FromSettings("orcs", _dir, "live", "all") }, null);
                Thread.Sleep(1500);   // an answer written before the load is set aside
                said = Give(ForRealm);
                Check(Word(said, 1).Contains(": KEPT. \"Hold back.\"; until you change or end it.") && Named(Word(said, 1)) == "", "contract 3: after a load, before the realm's first hour, nothing is said of it (" + Show(said) + ")");
            }
        }
    }
}
