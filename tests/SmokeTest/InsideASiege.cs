using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// An order given to a lord who is inside a besieged castle or town of ours (Dec 30, from my own game: five guards at Dale and Westoft got their guard order anew during the siege and
        /// were outside an hour later). Written from guard.looks-first, guard.inside-already, orders.out-of-a-siege and recruit.in-a-siege and the last part of the contract order-any alone.
        /// Every order there is, one after the other: who has to stay, who may go, and what the answer says of it. No game: the moves the lords are given are caught.
        /// </summary>
        private static void InsideASiegeTests(string root)
        {
            var moveSink = Runner.MoveSink;
            var releaseSink = Runner.ReleaseSink;
            var thenSink = Runner.ThenSink;
            var nextSink = Runner.NextSink;
            double danger = Library.DangerHours.Default;
            Library.DangerHours.Default = 3;   // as the orders run in the game
            try
            {
                Brain.Reset("smoketest-inside", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "inside_orcs"), "live", "all") }, null);
                Runner.Reset();
                new InsideBench().Run();
            }
            catch (Exception e) { Check(false, "contract: an order given inside a besieged place: the checks ended early with " + e); }
            finally
            {
                Runner.Reset();
                Runner.MoveSink = moveSink;
                Runner.ReleaseSink = releaseSink;
                Runner.ThenSink = thenSink;
                Runner.NextSink = nextSink;
                Library.DangerHours.Default = danger;
            }
        }

        /// <summary>"SmokeTest --inside-a-siege": these checks alone, in seconds.</summary>
        private static int InsideASiegeAlone()
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-inside");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return InsideASiegeAloneRun(root);   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int InsideASiegeAloneRun(string root)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.Agent = "live";
            Settings.AgentDir = Path.Combine(root, "agent");
            Live.CampaignRunning = true;
            InsideASiegeTests(root);
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>Lords of the orcs inside Orc Castle (100, 100) or Orc Town (130, 160), with an enemy's camp before it; Orc Keep (140, 100) is free.</summary>
        private sealed class InsideBench
        {
            private const string Castle = "castle_orc", Town = "town_orc", Keep = "castle_two", CastleVillage = "village_orc", TownVillage = "village_town";
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            private readonly List<KeyValuePair<string, JObject>> _next = new List<KeyValuePair<string, JObject>>();
            private readonly HashSet<string> _besieged = new HashSet<string>();
            private double _hour = 700000;
            private int _id = 9900;
            private PartyRow _camp;
            private float _food = 100;   // in the stores of our places: there is something to bring

            // ---------- the world ----------

            private PartyRow Party(string id, string name, string faction, double strength, double x, double y, float speed = 4)
            {
                var p = new PartyRow
                {
                    Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = (int)strength, SizeLimit = (int)strength, Strength = (float)strength, Speed = speed, FoodDays = 30, FoodItems = 200,
                    FoodEats = 5, Gold = 50000, X = (float)x, Y = (float)y, Doing = "Hold", Spottable = true
                };
                _parties.Add(p);
                return p;
            }

            private Snapshot Picture()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-inside";
                Add(s, new SettlementRow { Id = Town, Name = "Orc Town", Kind = "town", Faction = "orcs", X = 130, Y = 160, Garrison = 300, GarrisonStrength = 400, Militia = 100, WallLevel = 1, MarketFood = 200 });
                Add(s, new SettlementRow { Id = TownVillage, Name = "Orc Farms", Kind = "village", Faction = "orcs", X = 139, Y = 166, Militia = 30, Bound = Town, VillageState = "Normal" });
                s.InspectedByWatched.Add(Town);
                s.InspectedByWatched.Add(TownVillage);
                foreach (string id in new[] { Castle, Keep, Town }) { SettlementRow c = s.SettlementById[id]; c.Food = _food; c.FoodCap = 400; c.FoodPerDay = 30; }
                foreach (string id in _besieged) { s.SettlementById[id].BesiegedBy = "player_k"; s.SettlementById[id].Besieger = _parties.FirstOrDefault(p => p.Besieging == id)?.Id ?? _camp?.Id; }
                return s;
            }

            private void Look() { Diag.Hours = _hour; Brain.Decide(Picture()); }
            private void Hours(int n) { for (; n > 0; n--) { _hour++; Look(); } }

            private static (double X, double Y) Spot(string place) => place == Castle ? (100, 100) : place == Keep ? (140, 100) : (130.0, 160.0);

            /// <summary>Another day, long after the last one; nobody about but the bystanders whom some orders name.</summary>
            private void Fresh()
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;
                _parties.Clear();
                _besieged.Clear();
                _camp = null;
                _next.Clear();
                Look();
                _moves.Clear();
                Party("back", "Lagduf", "orcs", 100, 60, 60);
                PartyRow head = Party("head", "Gorbag", "orcs", 100, 62, 58);
                head.ArmyLeader = head.Id; head.ArmyMen = head.Men; head.ArmyParties = 1; head.ArmyStrength = head.Strength;
                Party("stray", "Denethor", "player_k", 50, 60, 250, 0.3f);
            }

            /// <summary>One of ours inside that place.</summary>
            private PartyRow In(string place, double strength = 300, string id = "me", string name = "Grishnakh")
            {
                PartyRow p = Party(id, name, "orcs", strength, Spot(place).X, Spot(place).Y);
                p.InSettlement = place;
                p.SizeLimit = p.Men * 3;
                return p;
            }

            /// <summary>An enemy's camp before that place.</summary>
            private void Siege(string place, double strength)
            {
                _camp = Party("camp", "Boromir", "player_k", strength, Spot(place).X + 1, Spot(place).Y + 1, 0.3f);
                _camp.Besieging = _camp.TargetSettlement = place;
                _camp.Doing = "BesiegeSettlement";
                _besieged.Add(place);
            }

            /// <summary>He leads an army of his own, as one who gathers does; without it his gathering ends at once.</summary>
            private static PartyRow Leading(PartyRow p) { p.ArmyLeader = p.Id; p.ArmyMen = p.Men; p.ArmyParties = 1; p.ArmyStrength = p.Strength; return p; }

            private void Lift() { _besieged.Clear(); _parties.Remove(_camp); _camp = null; }

            // ---------- the orders ----------

            /// <summary>An order as an agent writes it: its name, where or at whom, and its numbers.</summary>
            private sealed class Given
            {
                public string Tool, At, Target;
                public string[] Places = new string[0], Lords = new string[0];
                public (string Name, double Value)[] Numbers = new (string, double)[0];
                public JObject Then;
                public string Shown => Tool + (At != null ? " " + At : "") + (Target != null ? " " + Target : "") + string.Concat(Numbers.Select(n => ", " + n.Name + " " + n.Value.ToString(CultureInfo.InvariantCulture)));
            }

            private static Given An(string tool, string at = null, string target = null, params (string, double)[] numbers) => new Given { Tool = tool, At = at, Target = target, Numbers = numbers, Places = tool == "defend" ? Loop(at) : new string[0] };
            /// <summary>What a guard of that holding rides round: its village first, then itself.</summary>
            private static string[] Loop(string at) => at == Castle ? new[] { CastleVillage, Castle } : at == Town ? new[] { TownVillage, Town } : new[] { at };

            private int Give(PartyRow lord, Given g, params (string Name, double Value)[] more)
            {
                var o = new ToolOrder { Tool = g.Tool, Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = g.At, Target = g.Target, Realm = "orcs", Then = g.Then };
                o.Places.AddRange(g.Places);
                o.Lords.AddRange(g.Lords);
                foreach ((string name, double value) in g.Numbers.Concat(more)) o.Settings[name] = value;
                Runner.Start(++_id, o);
                return _id;
            }

            private List<Move> Moves(int id) => _moves.Where(m => m.Key == id).Select(m => m.Value).ToList();
            private static string Say(Move m) => (m.Verb + " " + (m.Party ?? m.Place ?? (m.Verb == "toward" ? m.X.ToString("0") + "," + m.Y.ToString("0") : ""))).Trim();
            private string Did(int id) => Moves(id).Count == 0 ? "no move" : string.Join(", ", Moves(id).Select(Say));
            /// <summary>Does this move leave him where he is, inside that place? A recruiting tour is led on the game's side, which keeps him in while the place is besieged (Recruits).</summary>
            private static bool Inside(Move m, string place) => m.Party == null && (m.Place == null ? m.Verb == "hold" : m.Place == place && (m.Verb == "hold" || m.Verb == "goto" || m.Verb == "enter" || m.Verb == "supply" || m.Verb == "tour" || m.Verb == "recruit"));
            /// <summary>He is inside, and none of the moves since then takes him out.</summary>
            private bool Stays(int id, string place) => Moves(id).All(m => Inside(m, place));
            private bool Goes(int id, string place) => Moves(id).Count > 0 && !Inside(Moves(id)[0], place);
            /// <summary>The line on this in the order's answer: he goes out, and there are besiegers. How it is said is free.</summary>
            private static bool SaysOut(string note) => note != null && Regex.IsMatch(note, @"besieg|\bsieges?\b|\bthe camp\b", RegexOptions.IgnoreCase) && Regex.IsMatch(note, @"\b(out|past|through|leaves?|leaving)\b", RegexOptions.IgnoreCase);

            public void Run()
            {
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => { };
                Runner.ThenSink = (id, then) => _next.Add(new KeyValuePair<string, JObject>(id.ToString(), then));
                Runner.NextSink = (o, then) => _next.Add(new KeyValuePair<string, JObject>(o?.LordName, then));
                foreach (Action part in new Action[] { WhoStays, WhoGoes, NotBesieged, Guards, GuardAnew, GuardElsewhere, GuardGoesAtTheCamp, GuardWhoStands, LooksFirst, SameHour, NextOrders, OverALoad, OnesOwnPlace, Recruits })
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " could be walked to its end: " + e); }
            }

            // ---------- every order ----------

            /// <summary>Orders that are carried out where he is: he has no reason to go.</summary>
            private static IEnumerable<Given> Here(string place)
            {
                yield return An("defend", place);
                yield return An("defend", place, null, ("stay_inside", 1));
                yield return An("garrison", place);
                yield return An("garrison", place, null, ("stay_inside", 1));
                yield return An("goto", place);
                yield return An("hold");
                yield return An("rest", place);
                yield return An("recruit", place);
                yield return An("relieve", place);
                yield return An("supply", place);
                if (place == Town) yield return An("sell", place);
                yield return new Given { Tool = "gather", At = place, Lords = new[] { "p_back" } };   // they gather there: he waits for them inside
            }

            /// <summary>Orders that are carried out at another place, or outside.</summary>
            private static IEnumerable<Given> Elsewhere(string place)
            {
                string other = Keep;
                yield return An("defend", other);
                yield return An("garrison", other);
                yield return An("goto", other);
                yield return An("rest", other);
                yield return An("recruit", other);
                yield return An("supply", other);
                yield return An("sell", place == Town ? other : Town);
                yield return An("patrol", other);
                yield return An("patrol", place);
                yield return An("screen", other);
                yield return An("screen", place);
                yield return An("watch", other);
                yield return An("watch", place);
                yield return An("engage", null, "p_camp", ("give_up_odds", 10));
                yield return An("engage", null, "p_stray", ("give_up_odds", 10));
                yield return An("hunt", null, "p_stray");
                yield return An("shadow", null, "p_stray");
                yield return An("follow", null, "p_back");
                yield return An("reserve", null, "p_back");
                yield return An("join", null, "p_head");
                yield return An("raid", "village_men");
                yield return An("besiege", "castle_men");
                yield return new Given { Tool = "harass", At = "castle_men", Places = new[] { place } };
                yield return new Given { Tool = "gather", At = other, Lords = new[] { "p_back" } };
                yield return An("leave");
            }

            private static string NameOf(string place) => place == Castle ? "Orc Castle" : place == Town ? "Orc Town" : "Orc Keep";

            private void WhoStays()
            {
                foreach (string place in new[] { Castle, Town })
                    foreach (bool calm in new[] { false, true })
                        foreach (Given g in Here(place))
                        {
                            Fresh();
                            PartyRow me = g.Tool == "gather" ? Leading(In(place)) : In(place);
                            Siege(place, 3000);
                            Look();
                            int id = calm ? Give(me, g, ("caution", 0)) : Give(me, g);
                            string note = Runner.TakeReceiptNote(id), first = Did(id);
                            bool at = Stays(id, place);
                            Hours(6);
                            string rule = g.Tool == "defend" ? "guard.inside-already" : g.Tool == "recruit" ? "recruit.in-a-siege" : g.Tool == "gather" ? "orders.stays-with-him" : "orders.out-of-a-siege";
                            Check(at && Stays(id, place), rule + ": inside besieged " + NameOf(place) + ", ordered " + g.Shown + (calm ? ", caution 0" : "") + ": he stays inside (at once: " + first + "; after six hours: " + Did(id) + ")");
                            Check(!SaysOut(note), "contract, an order given inside a besieged place: " + g.Shown + (calm ? ", caution 0" : "") + " at " + NameOf(place) + ": the answer has no line that he goes out (" + (note ?? "no note") + ")");
                        }
            }

            private void WhoGoes()
            {
                foreach (string place in new[] { Castle, Town })
                    foreach (Given g in Elsewhere(place))
                    {
                        Fresh();
                        PartyRow me = In(place, 1000);
                        Siege(place, g.Tool == "engage" || g.Tool == "harass" || g.Tool == "raid" ? 400 : 3000);   // a strong camp close by would be a reason to give these up
                        Look();
                        int id = Give(me, g, ("caution", 0));   // danger would be a reason of its own to stay
                        string note = Runner.TakeReceiptNote(id), again = Runner.TakeReceiptNote(id);
                        Check(Goes(id, place), "orders.out-of-a-siege: inside besieged " + NameOf(place) + ", ordered " + g.Shown + ": he goes out and carries it out (" + Did(id) + ")");
                        Check(SaysOut(note), "orders.out-of-a-siege: " + g.Shown + " out of " + NameOf(place) + ": the answer says that he goes out past the besiegers (" + (note ?? "no note") + ")");
                        Check(note != null && note.Contains("caution"), "contract, an order given inside a besieged place: what else the answer has to say of " + g.Shown + ", here that he never shelters, stands there as well (" + (note ?? "no note") + ")");
                        Check(again == null, "contract, an order given inside a besieged place: the line comes once (" + (again ?? "nothing more") + ")");
                    }
            }

            /// <summary>No siege, or not where he is: the answer says nothing of besiegers.</summary>
            private void NotBesieged()
            {
                var said = new List<string>();
                int asked = 0;
                foreach (string how in new[] { "inside, no siege", "outside besieged Orc Castle", "inside Orc Town, Orc Castle besieged" })
                    foreach (Given g in Here(how.Contains("Town") ? Town : Castle).Concat(Elsewhere(how.Contains("Town") ? Town : Castle)))
                    {
                        if (g.Target == "p_camp" || g.Tool == "relieve") continue;   // these have to do with the siege themselves
                        Fresh();
                        PartyRow me = In(how.Contains("Town") ? Town : Castle, 1000);
                        if (how.StartsWith("outside", StringComparison.Ordinal)) { me.InSettlement = null; me.X = 60; me.Y = 100; }
                        if (!how.EndsWith("no siege", StringComparison.Ordinal)) Siege(Castle, 3000);
                        Look();
                        int id = Give(me, g, ("caution", 0));
                        string note = Runner.TakeReceiptNote(id);
                        asked++;
                        if (note != null && Regex.IsMatch(note, "past the besieger|goes out", RegexOptions.IgnoreCase)) said.Add(how + ", " + g.Shown + ": " + note);
                    }
                Check(said.Count == 0 && asked > 90, "orders.out-of-a-siege: a lord who isn't inside a besieged place gets no such line, whatever his order (" + asked + " orders; " + (said.Count == 0 ? "none" : string.Join(" / ", said.Take(4))) + ")");
            }

            // ---------- the guard ----------

            /// <summary>Five lords in one place, as in my game: each gets his guard anew, one after the other.</summary>
            private void Guards()
            {
                foreach (string place in new[] { Castle, Town })
                    foreach (bool group in new[] { false, true })
                    {
                        Fresh();
                        string[] names = { "Grishnakh", "Ufthak", "Snaga", "Radbug", "Muzgash" };
                        PartyRow[] five = names.Select((n, i) => In(place, 200 + 40 * i, "g" + i, n)).ToArray();
                        Look();
                        Given Guard() => new Given { Tool = "defend", At = place, Places = Loop(place), Lords = group ? five.Select(p => p.Id).ToArray() : new string[0] };
                        int[] before = five.Select(p => Give(p, Guard())).ToArray();
                        Hours(2);
                        foreach (PartyRow p in five) p.InSettlement = place;
                        Siege(place, 4000);
                        Hours(5);
                        bool caught = before.All(id => Moves(id).Count == 0 || Inside(Moves(id).Last(), place));
                        int[] anew = five.Select(p => Give(p, Guard())).ToArray();
                        string first = string.Join("; ", anew.Select((id, i) => names[i] + ": " + Did(id)));
                        string notes = string.Join(" / ", anew.Select(Runner.TakeReceiptNote).Where(SaysOut));
                        bool at = anew.All(id => Stays(id, place));
                        Hours(12);
                        Check(caught && at && anew.All(id => Stays(id, place)) && notes == "", "guard.inside-already: five guards inside besieged " + NameOf(place) + (group ? ", one group," : "") + " get their guard order anew: all five stay in (" + first + "; twelve hours later: "
                              + string.Join("; ", anew.Select((id, i) => names[i] + ": " + Did(id))) + (caught ? "" : "; the siege hadn't found them inside") + (notes == "" ? "" : "; " + notes) + ")");
                    }
            }

            private void GuardAnew()
            {
                (string, double)[][] changes =
                {
                    new (string, double)[0], new[] { ("strike_below", 0.5) }, new[] { ("shelter_at", 3.0) }, new[] { ("stay_inside", 1.0) }, new[] { ("inside_hours", 2.0) }, new[] { ("strike_below", 0.4), ("inside_hours", 24.0), ("caution", 0.0) }
                };
                foreach (var numbers in changes)
                {
                    Fresh();
                    PartyRow me = In(Castle);
                    Siege(Castle, 3000);
                    Look();
                    int id = Give(me, An("defend", Castle));
                    Hours(3);
                    bool stood = Stays(id, Castle);
                    int anew = Give(me, An("defend", Castle, null, numbers));
                    bool at = Stays(anew, Castle);
                    string first = Did(anew);
                    Hours(8);
                    Check(stood && at && Stays(anew, Castle), "guard.looks-first: a guard who stands the siege gets his order again " + (numbers.Length == 0 ? "as it was" : "with " + string.Join(", ", numbers.Select(n => n.Item1 + " " + n.Item2.ToString(CultureInfo.InvariantCulture))))
                          + ": he stays inside, from the first moment on (" + first + "; then " + Did(anew) + (stood ? "" : "; he hadn't stood it before: " + Did(id)) + ")");
                }
                // a loop over more places than this one
                Fresh();
                PartyRow loops = In(Castle);
                Siege(Castle, 3000);
                Look();
                int more = Give(loops, new Given { Tool = "defend", At = Castle, Places = new[] { Keep, CastleVillage, Castle } });
                Hours(4);
                Check(Stays(more, Castle), "guard.inside-already: with a loop that begins at another castle, he stands the siege all the same (" + Did(more) + ")");
                // it wouldn't hold with him: he is inside all the same
                Fresh();
                PartyRow weak = In(Castle, 50);
                Siege(Castle, 30000);
                Look();
                int lost = Give(weak, An("defend", Castle));
                Hours(4);
                Check(Stays(lost, Castle), "guard.inside-already: like one whom the siege caught there he stands it also where it can't hold (" + Did(lost) + ")");
                Fresh();
                weak = In(Castle, 50);
                Siege(Castle, 30000);
                Look();
                int lies = Give(weak, An("garrison", Castle));
                Hours(4);
                Check(Stays(lies, Castle), "orders.out-of-a-siege: ordered into the garrison of the besieged castle he is in, though it can't hold: the siege has begun, so he doesn't leave any more (" + Did(lies) + ")");
            }

            private void GuardElsewhere()
            {
                Fresh();
                PartyRow me = In(Castle, 1000);
                Siege(Castle, 3000);
                Look();
                int id = Give(me, An("defend", Castle));
                Hours(3);
                bool stood = Stays(id, Castle);
                int other = Give(me, An("defend", Keep), ("caution", 0));
                string note = Runner.TakeReceiptNote(other);
                Check(stood && Goes(other, Castle) && SaysOut(note), "orders.out-of-a-siege: a guard of besieged Orc Castle is ordered to guard Orc Keep: he goes, and the answer says that he goes out past the besiegers (" + Did(other) + "; " + (note ?? "no note") + ")");
                // the other way round: from outside he doesn't count as inside
                Fresh();
                me = In(Keep, 300);
                Siege(Castle, 3000);
                Look();
                id = Give(me, An("defend", Castle));
                note = Runner.TakeReceiptNote(id);
                Check(!SaysOut(note) && Moves(id).All(m => m.Place != Castle), "guard.inside-already: a guard in Orc Keep, ordered to besieged Orc Castle, isn't inside there: he doesn't ride into the camp, and no line says that he comes out of a siege (" + Did(id) + "; " + (note ?? "no note") + ")");
            }

            private void GuardGoesAtTheCamp()
            {
                Fresh();
                PartyRow me = In(Castle, 2000);
                Siege(Castle, 300);
                Look();
                int id = Give(me, An("defend", Castle));
                Hours(2);
                Check(Moves(id).Any(m => m.Verb == "engage" && m.Party == "p_camp"), "guard.comes-out: a guard inside whose bar lets him go at the camp comes out at it, given his order in the siege as well (" + Did(id) + ")");
                // only once it does
                Fresh();
                me = In(Castle, 300);
                Siege(Castle, 3000);
                Look();
                id = Give(me, An("defend", Castle));
                Hours(4);
                bool in_ = Stays(id, Castle);
                _camp.Strength = 60; _camp.Men = 60;
                Hours(2);
                Check(in_ && Moves(id).Any(m => m.Verb == "engage" && m.Party == "p_camp"), "guard.comes-out: and one who has to stay at first, once the camp has shrunk (" + Did(id) + ")");
            }

            private void GuardWhoStands()
            {
                // the siege is over: he isn't stuck inside
                Fresh();
                PartyRow me = In(Castle, 300);
                Siege(Castle, 3000);
                Look();
                int id = Give(me, An("defend", Castle));
                Hours(5);
                bool in_ = Stays(id, Castle);
                int before = Moves(id).Count;
                Lift();
                Hours(72);
                Check(in_ && Moves(id).Skip(before).Any(m => !Inside(m, Castle)), "guard.inside-already: once the siege is over he goes back to his loop as a guard does (" + Did(id) + ")");
            }

            /// <summary>What a guard looks at first, without a siege: he acts on it in the very moment of his order.</summary>
            private void LooksFirst()
            {
                // an enemy marching on it who can be struck
                foreach (string how in new[] { "a first order", "one that follows another", "one given anew", "one with other numbers" })
                {
                    Fresh();
                    PartyRow me = In(Castle, 1000);
                    PartyRow foe = Party("foe", "Halbarad", "player_k", 300, 112, 100);
                    foe.Doing = "BesiegeSettlement"; foe.TargetSettlement = Castle; foe.Tx = 100; foe.Ty = 100;
                    Look();
                    Hours(3);   // he has headed for it for hours
                    if (how == "one that follows another") { int h = Give(me, An("hold", null, null, ("caution", 0))); Hours(1); Runner.Ended(h, "test: it is over"); }
                    int was = how.StartsWith("one given", StringComparison.Ordinal) || how.StartsWith("one with", StringComparison.Ordinal) ? Give(me, An("defend", Castle, null, ("strike_below", 0.1), ("shelter_at", 0))) : 0;
                    if (was > 0) Hours(2);
                    int id = Give(me, how == "one with other numbers" ? An("defend", Castle, null, ("strike_below", 0.9)) : An("defend", Castle));
                    bool waits = Moves(id).All(m => Inside(m, Castle));
                    string first = Did(id);
                    Hours(1);
                    Move? then = Moves(id).Count > 0 ? Moves(id).Last() : (Move?)null;
                    Check(waits && Moves(id).All(m => Inside(m, Castle) || m.Party == foe.Id) && then?.Verb == "engage" && then.Value.Party == foe.Id, "guard.looks-first: " + how
                          + ": an enemy marches on the holding whom he can beat: he doesn't ride out to the first stop of his loop, he looks in the hour after his order and goes at the enemy (at once: " + first + "; an hour later: " + Did(id) + ")");
                }
                // a danger he can't meet: he stays behind the walls he is in
                Fresh();
                PartyRow small = In(Castle, 100);
                PartyRow big = Party("big", "Theoden", "player_k", 4000, 108, 100);
                Look();
                Hours(1);
                int s1 = Give(small, An("defend", Castle));
                Check(Stays(s1, Castle), "guard.looks-first: too strong an enemy close by: he stays inside from the moment he gets his order (" + Did(s1) + ")");
                Hours(3);
                int s2 = Give(small, An("defend", Castle, null, ("inside_hours", 8)));
                Check(Stays(s1, Castle) && Stays(s2, Castle), "guard.looks-first: and one who shelters gets it with other numbers: he doesn't ride out first (" + Did(s1) + "; " + Did(s2) + ")");
                // one who is outside rides toward his loop meanwhile
                Fresh();
                PartyRow outside = Party("me", "Grishnakh", "orcs", 100, 92, 100);
                PartyRow near = Party("big", "Theoden", "player_k", 4000, 108, 100);
                Look();
                Hours(1);
                int o1 = Give(outside, An("defend", Castle));
                Check(Moves(o1).Count > 0, "guard.looks-first: a guard who is outside isn't held back by this: he gets a move at once (" + Did(o1) + ")");
                // with nobody about he does ride his loop
                Fresh();
                PartyRow calm = In(Castle, 300);
                _food = 400;
                Look();
                int l = Give(calm, An("defend", Castle));
                Hours(1);
                _food = 100;
                Check(Moves(l).Any(m => m.Place == "village_orc"), "guard.looks-first: with nothing else to do he rides his loop (" + Did(l) + ")");
            }

            // ---------- when ----------

            private void SameHour()
            {
                foreach (Given g in Here(Castle).Where(x => x.Tool != "gather"))
                {
                    // the order is given, and in the same hour the siege begins: the next look finds him inside a besieged place
                    Fresh();
                    PartyRow me = In(Castle);
                    Look();
                    int id = Give(me, g);
                    string first = Did(id);
                    Siege(Castle, 3000);
                    Hours(1);
                    int from = Moves(id).Count;
                    Move? now = from > 0 ? Moves(id)[from - 1] : (Move?)null;
                    Hours(5);
                    Check((now == null || Inside(now.Value, Castle)) && Moves(id).Skip(from).All(m => Inside(m, Castle)), (g.Tool == "defend" ? "guard.caught-inside" : g.Tool == "recruit" ? "recruit.in-a-siege" : "orders.out-of-a-siege") + ": " + g.Shown
                          + ", and the siege begins in the same hour while he is still inside: he stays (" + first + "; " + Did(id) + ")");
                }
                // the siege stands only in the newest hour there is
                Fresh();
                PartyRow late = In(Castle);
                Look();
                _hour++;
                Siege(Castle, 3000);
                Brain.Decide(Picture());
                int at = Give(late, An("defend", Castle));
                Check(Stays(at, Castle), "contract, an order given inside a besieged place: it weighs the newest hour there is, in which the siege has just begun (" + Did(at) + ")");
                // and gone in the newest hour: nothing is said of it
                Fresh();
                late = In(Castle, 1000);
                Siege(Castle, 3000);
                Look();
                _hour++;
                Lift();
                Brain.Decide(Picture());
                at = Give(late, An("goto", Keep), ("caution", 0));
                string note = Runner.TakeReceiptNote(at);
                Check(Goes(at, Castle) && !SaysOut(note), "contract, an order given inside a besieged place: a siege that is over in the newest hour is none any more (" + Did(at) + "; " + (note ?? "no note") + ")");
            }

            /// <summary>One order after the other, to the same lord in the same siege.</summary>
            private void NextOrders()
            {
                Fresh();
                PartyRow me = In(Castle);
                Siege(Castle, 3000);
                Look();
                var out_ = new List<string>();
                string all = "";
                foreach (Given g in Here(Castle).Concat(Here(Castle).Reverse()))
                {
                    int id = Give(me, g);
                    string note = Runner.TakeReceiptNote(id);
                    bool at = Stays(id, Castle);
                    Hours(2);
                    if (!at || !Stays(id, Castle) || SaysOut(note)) out_.Add(g.Shown + ": " + Did(id) + (note != null ? " (" + note + ")" : ""));
                    all += (all == "" ? "" : ", ") + g.Tool;
                }
                Check(out_.Count == 0, "orders.out-of-a-siege: every order that is carried out where he is, one after the other in one siege: none takes him out (" + all + (out_.Count == 0 ? "" : "; OUT: " + string.Join(" | ", out_)) + ")");
                // an order that is done inside leaves him there until the siege is over
                foreach (Given g in new[] { An("goto", Castle), An("supply", Castle) })
                {
                    Fresh();
                    me = In(Castle);
                    Siege(Castle, 3000);
                    Look();
                    int id = Give(me, g);
                    Hours(8);
                    Check(Stays(id, Castle) && !_next.Any(n => (string)n.Value?["do"] == "defend" && (string)n.Value["at"] != Castle), "orders.over-in-siege: " + g.Shown + " is done at once: he stays inside, and goes on guard elsewhere only when the siege is over (" + Did(id) + "; "
                          + string.Join(", ", _next.Select(n => n.Key + ": " + (n.Value?.ToString(Newtonsoft.Json.Formatting.None) ?? "nothing"))) + ")");
                }
            }

            private void OverALoad()
            {
                string refused = null;
                bool Again(int id)
                {
                    JObject saved = Runner.Export(id);
                    saved = saved == null ? null : JObject.Parse(saved.ToString());
                    Runner.Ended(id, "test: the game was closed");
                    refused = saved == null ? "nothing was kept of it" : Runner.Resume(saved, null);
                    return refused == null;
                }
                foreach (Given g in new[] { An("defend", Castle), An("garrison", Castle), An("rest", Castle), An("hold") })
                {
                    Fresh();
                    PartyRow me = In(Castle);
                    Siege(Castle, 3000);
                    Look();
                    int id = Give(me, g);
                    Hours(3);
                    bool stood = Stays(id, Castle), kept = Again(id);
                    Hours(1);
                    bool on = Stays(id, Castle);
                    int anew = Give(me, An(g.Tool, g.At, null, ("caution", 0)));
                    bool at = Stays(anew, Castle);
                    Hours(6);
                    Check(stood && kept && on && at && Stays(anew, Castle), (g.Tool == "defend" ? "guard.looks-first" : "orders.out-of-a-siege") + ": " + g.Shown + " over a load in the siege: he stays inside, and so when the order is given anew after it (" + stood + ", " + (refused ?? "taken up again") + "; " + Did(id) + "; anew: " + Did(anew) + ")");
                }
                // the first order he gets after a load, before anything else is known of him
                Fresh();
                PartyRow first = In(Town);
                Siege(Town, 3000);
                Look();
                int f = Give(first, An("defend", Town));
                Check(Stays(f, Town), "guard.inside-already: the first order after a load finds him inside a besieged town (" + Did(f) + ")");
            }

            /// <summary>Inside with others: whom he follows or joins is where he is.</summary>
            private void OnesOwnPlace()
            {
                // whom he follows or is held ready for is inside with him: he stays as long as that one does, and goes out with him
                foreach (string tool in new[] { "follow", "reserve", "join" })
                {
                    Fresh();
                    PartyRow him = In(Castle, 300), chief = Leading(In(Castle, 600, "chief", "Ugluk"));
                    Siege(Castle, 3000);
                    Look();
                    int with = Give(him, An(tool, null, "p_chief"), ("caution", 0));
                    string line = Runner.TakeReceiptNote(with), first = Did(with);
                    Hours(4);
                    bool in_ = Stays(with, Castle), enters = Moves(with).Count > 0 && Say(Moves(with)[0]) == "enter " + Castle;
                    Check(enters, "contract, an order given inside a besieged place: the move handed over for " + tool + " is enter, that place (" + first + ")");
                    Check(in_ && !SaysOut(line), "orders.stays-with-him: inside besieged Orc Castle, ordered to " + tool + " a lord who is inside there too: he stays with him, and the answer says nothing of besiegers (" + first + "; after four hours: " + Did(with) + "; " + (line ?? "no note") + ")");
                    chief.InSettlement = null;
                    chief.X = 80; chief.Y = 80;
                    Hours(2);
                    Check(in_ && Moves(with).Count > 0 && Moves(with).Last().Party == "p_chief", "orders.stays-with-him: and when that lord goes out, he goes with him (" + tool + "; " + Did(with) + ")");
                }
                foreach (string tool in new[] { "follow", "reserve", "gather" })
                {
                    Fresh();
                    PartyRow him = tool == "gather" ? Leading(In(Castle, 300)) : In(Castle, 300);
                    In(Castle, 600, "chief", "Ugluk");
                    Siege(Castle, 3000);
                    Look();
                    int with = Give(him, tool == "gather" ? new Given { Tool = "gather", At = Castle, Lords = new[] { "p_back" } } : An(tool, null, "p_chief"), ("caution", 0));
                    bool enters = Moves(with).Count > 0 && Say(Moves(with)[0]) == "enter " + Castle;
                    Hours(5);
                    bool in_ = Stays(with, Castle);
                    int before = Moves(with).Count;
                    Lift();
                    Hours(1);
                    Check(enters && in_ && Moves(with).Count > before && (tool == "gather" ? Moves(with).Last().Place == Castle && Moves(with).Last().Verb != "enter" : Moves(with).Last().Party == "p_chief"),
                          "orders.stays-with-him: " + tool + ": in the hour after the siege it is the order's own move again (" + Did(with) + ")");
                    // the siege comes to him while he is inside with that lord
                    Fresh();
                    him = tool == "gather" ? Leading(In(Castle, 300)) : In(Castle, 300);
                    In(Castle, 600, "chief", "Ugluk");
                    Look();
                    with = Give(him, tool == "gather" ? new Given { Tool = "gather", At = Castle, Lords = new[] { "p_back" } } : An(tool, null, "p_chief"), ("caution", 0));
                    Siege(Castle, 3000);
                    Hours(1);
                    before = Math.Max(0, Moves(with).Count - 1);
                    Hours(4);
                    Check(Moves(with).Skip(before).All(m => Inside(m, Castle)), "orders.stays-with-him: " + tool + ", and the siege begins while he is still inside: he waits inside (" + Did(with) + ")");
                }
                // one of them inside, the other outside: the rule doesn't hold for him
                Fresh();
                PartyRow alone = In(Castle, 1000);
                Siege(Castle, 3000);
                Look();
                int away = Give(alone, An("follow", null, "p_back"), ("caution", 0));
                Check(Goes(away, Castle) && SaysOut(Runner.TakeReceiptNote(away)), "orders.out-of-a-siege: ordered to follow a lord who is outside, he goes out to him, and the answer says so (" + Did(away) + ")");
                // to relieve another besieged place he has to go out: with a side strong enough at once, and the answer says so
                Fresh();
                PartyRow me = In(Castle, 6000);
                Siege(Castle, 300);
                PartyRow camp = Party("camp2", "Theoden", "player_k", 300, Spot(Town).X + 1, Spot(Town).Y + 1, 0.3f);
                camp.Besieging = camp.TargetSettlement = Town;
                camp.Doing = "BesiegeSettlement";
                _besieged.Add(Town);
                Look();
                int relief = Give(me, An("relieve", Town), ("caution", 0));
                string said = Runner.TakeReceiptNote(relief), at = Did(relief);
                Hours(3);
                Check(Moves(relief).Any(m => !Inside(m, Castle)), "orders.out-of-a-siege: inside besieged Orc Castle, ordered to relieve besieged Orc Town, and strong enough for it: he goes out (at once: " + at + "; within three hours: " + Did(relief) + ")");
                Check(SaysOut(said), "orders.out-of-a-siege: and the answer says that he goes out past the besiegers (" + (said ?? "no note") + ")");
                // still too weak for it: he waits where he is, and the answer says both, that he waits and that he goes out later
                Fresh();
                me = In(Castle, 200);
                Siege(Castle, 3000);
                camp = Party("camp2", "Theoden", "player_k", 6000, Spot(Town).X + 1, Spot(Town).Y + 1, 0.3f);
                camp.Besieging = camp.TargetSettlement = Town;
                camp.Doing = "BesiegeSettlement";
                _besieged.Add(Town);
                Look();
                relief = Give(me, An("relieve", Town), ("caution", 0));
                said = Runner.TakeReceiptNote(relief);
                Hours(4);
                Check(Stays(relief, Castle) && SaysOut(said) && Regex.IsMatch(said, @"\b(waits?|waiting|stays?|until|once|when)\b", RegexOptions.IgnoreCase),
                      "orders.out-of-a-siege: the same with a side too weak for it: he waits inside, and the answer says that he does and goes out past the besiegers once our side is strong enough (" + Did(relief) + "; " + (said ?? "no note") + ")");
                // two places besieged, and he is in one of them
                Fresh();
                me = In(Castle, 300);
                Siege(Castle, 3000);
                _besieged.Add(Town);
                Look();
                int g = Give(me, An("defend", Castle));
                Hours(4);
                Check(Stays(g, Castle), "guard.inside-already: another town of ours is besieged as well: he stands the siege he is in (" + Did(g) + ")");
            }

            // ---------- the recruiting lord ----------

            /// <summary>His tour is led on the game's side; what decides there is one question (contract ten-orders, recruit).</summary>
            private void Recruits()
            {
                foreach (var x in new (string Here, bool Besieged, string Named, bool Onward, bool Stays, string What)[]
                {
                    (Castle, true, Castle, false, true, "inside the besieged castle he is to recruit in"),
                    (Castle, true, Castle, true, true, "back in it later on his tour, and it is besieged"),
                    (Town, true, Castle, true, true, "his tour has gone on, and the town he has come to is besieged"),
                    (Town, true, Castle, false, false, "inside a besieged town, and his order names a castle he hasn't been to yet"),
                    (Castle, false, Castle, false, false, "nobody besieges it"),
                    (Town, false, Castle, true, false, "nobody besieges the town he has come to"),
                    (Town, false, Castle, false, false, "nobody besieges the town, and he is to go to the castle"),
                    (null, false, Castle, false, false, "on the road to the first place"),
                    (null, false, Castle, true, false, "on the road later")
                })
                {
                    bool stays = OrderRules.TourStays(x.Here, x.Besieged, x.Named, x.Onward);
                    Check(stays == x.Stays, "recruit.in-a-siege: " + x.What + ": he " + (x.Stays ? "stays inside until the siege is over" : "rides on") + " (" + (stays ? "stays" : "rides") + ")");
                }
            }
        }
    }
}
