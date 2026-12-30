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
        /// The nine simple orders (ontology/units.yaml: order-goto, -hold, -patrol, -join, -rest, -sell, -supply, -screen and -watch) as the module runs them. Written from the units'
        /// entries and their contract alone, without seeing the orders built from them; each check begins with the id of the entry it tests. The orders run on a made-up world through
        /// Runner, with the game's thread replaced by catchers. What a message must tell is looked for by the names and numbers in it, never by its wording. What the moves themselves do
        /// in the game (selling, bringing food, recruiting, joining an army) doesn't happen here: only that the right move is given.
        /// </summary>
        private static void SimpleOrdersTests(string root)
        {
            var moveSink = Runner.MoveSink;
            var releaseSink = Runner.ReleaseSink;
            var thenSink = Runner.ThenSink;
            double danger = Library.DangerHours.Default;
            Library.DangerHours.Default = 3;   // as the orders run in the game
            try
            {
                Brain.Reset("smoketest-simple", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "simple_orcs"), "live", "all") }, null);
                Runner.Reset();
                new SimpleBench().Run();
            }
            finally
            {
                Runner.Reset();
                Runner.MoveSink = moveSink;
                Runner.ReleaseSink = releaseSink;
                Runner.ThenSink = thenSink;
                Library.DangerHours.Default = danger;
            }
        }

        /// <summary>One lord, Grishnakh, under one order after another, an hour at a time: the moves he gets, what the agent is told and how the order ends.</summary>
        private sealed class SimpleBench
        {
            private const string Me = "p_me";
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            private readonly List<int> _released = new List<int>(), _next = new List<int>(), _guards = new List<int>();
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly HashSet<string> _hidden = new HashSet<string>(), _unknown = new HashSet<string>();
            private readonly Dictionary<string, string> _holder = new Dictionary<string, string>();
            private double _hour = 180000;
            private int _id = 9900, _read;
            private bool _allied, _seen;
            private PartyRow _me;

            // ---------- the world ----------

            private static PartyRow Lord(string id, string name, string faction, float x, float y, float strength = 700) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = 500, SizeLimit = 1000, Strength = strength, Speed = 4, FoodDays = 30, Gold = 5000, X = x, Y = y,
                Doing = "Hold", Spottable = true
            };

            /// <summary>An army, seen as its leader's party: the men and the strength are the whole army's.</summary>
            private PartyRow Army(string id, string name, float x, float y, float strength, string faction = "player_k")
            {
                PartyRow p = Lord(id, name, faction, x, y, strength / 3);
                p.ArmyLeader = p.Id;
                p.ArmyMen = (int)(strength * 0.7f);
                p.ArmyParties = 3;
                p.ArmyStrength = strength;
                _parties.Add(p);
                return p;
            }

            private PartyRow Enemy(string id, string name, float x, float y, float strength = 900)
            {
                PartyRow p = Lord(id, name, "player_k", x, y, strength);
                _parties.Add(p);
                return p;
            }

            private Snapshot Picture()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-simple";
                void Place(string id, string name, string kind, string faction, float x, float y, string bound = null) => Add(s, new SettlementRow
                {
                    Id = id, Name = name, Kind = kind, Faction = faction, X = x, Y = y, Garrison = kind == "village" ? 0 : 300, GarrisonStrength = kind == "village" ? 0 : 400, Militia = 100, WallLevel = 1, MarketFood = 200, Bound = bound, VillageState = kind == "village" ? "Normal" : null
                });
                Place("town_orc", "Orc Town", "town", "orcs", 130, 160);
                Place("castle_dg", "Dark Keep", "castle", "dg", 60, 160);
                Place("village_dg", "Dark Village", "village", "dg", 66, 168, "castle_dg");
                Place("town_dg", "Dark Town", "town", "dg", 40, 130);
                Place("castle_far", "Easterling Hold", "castle", "rhun", 100, 230);   // of a realm neither at war nor allied with ours
                s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" } };
                s.Factions["rhun"] = new FactionRow { Id = "rhun", Name = "Rhun", Ruler = "Ovatha" };
                s.FactionNames["dg"] = "Dol Guldur";
                s.FactionNames["rhun"] = "Rhun";
                s.Factions["player_k"].AtWar.Add("dg");
                if (_allied) { s.Factions["dg"].Allies.Add("orcs"); s.Factions["orcs"].Allies.Add("dg"); }
                foreach (KeyValuePair<string, string> h in _holder) s.SettlementById[h.Key].Faction = h.Value;
                foreach (string id in _hidden) s.WatchedSees.Remove(id);   // no lord of ours sees that one now
                foreach (string id in _unknown)   // a place the realm knows nothing of
                {
                    s.Settlements.Remove(s.SettlementById[id]);
                    s.SettlementById.Remove(id);
                }
                return s;
            }

            /// <summary>A new day, long after the last: Grishnakh alone, and every place its first holder's.</summary>
            private PartyRow Fresh(float x = 100, float y = 130)
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;
                _parties.Clear();
                _hidden.Clear();
                _unknown.Clear();
                _holder.Clear();
                _allied = true;
                _me = Lord("me", "Grishnakh", "orcs", x, y);
                _parties.Add(_me);
                _seen = false;
                return _me;
            }

            private void Look()
            {
                Diag.Hours = _hour;
                Brain.Decide(Picture());
                _seen = true;
            }

            private void Hours(int n) { for (; n > 0; n--) { _hour++; Look(); } }

            private void To(string place, float off = 0, bool inside = false)
            {
                SettlementRow h = Picture().SettlementById[place];
                _me.X = h.X + off;
                _me.Y = h.Y;
                _me.InSettlement = inside ? place : null;
            }

            /// <summary>The order given to Grishnakh. No enemy near makes him shelter: what holds under any order is not of these units.</summary>
            private int Order(string tool, string at = null, string target = null, bool next = false, params (string Name, double Value)[] settings)
            {
                if (!_seen) Look();
                Told();
                _moves.Clear();
                _released.Clear();
                _next.Clear();
                _guards.Clear();
                var o = new ToolOrder { Tool = tool, Lord = _me.Leader, LordName = _me.Name, Party = _me.Id, At = at, Target = target };
                o.Settings["caution"] = 0;
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                if (next) o.Then = JObject.Parse("{\"do\":\"goto\",\"at\":\"castle_two\"}");
                Runner.Start(++_id, o);
                return _id;
            }

            // ---------- what came of it ----------

            /// <summary>What the orders told the agent since the last look, message by message.</summary>
            private List<string> Told()
            {
                Files.FlushAll();
                string all = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl"));
                string fresh = all.Length > _read ? all.Substring(_read) : "";
                _read = all.Length;
                return fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Where(j => (string)j["kind"] == "tool" && !OfBeginning(j)).Select(j => (string)j["text"]).ToList();
            }

            private static ToolInstance Now(int id) => Runner.All().FirstOrDefault(t => t.Id == id);
            private static bool Runs(int id) => Now(id) is ToolInstance t && !t.Finished;
            private Move Last(int id) => _moves.LastOrDefault(m => m.Key == id).Value;
            private bool Stands(int id) => !Runs(id) && Last(id).Verb == "hold" && !_released.Contains(id) && !_next.Contains(id) && !_guards.Contains(id);
            /// <summary>His order is over and none starts, so he goes on guard at a holding of ours (orders.over); he is never handed back to the game.</summary>
            private bool Free(int id) => !Runs(id) && _guards.Contains(id) && !_next.Contains(id) && !_released.Contains(id);
            private bool NextStarts(int id) => !Runs(id) && _next.Contains(id) && !_released.Contains(id) && !_guards.Contains(id);
            private static int Of(IEnumerable<string> told, params string[] names) => told.Count(t => names.All(n => t.IndexOf(n, StringComparison.Ordinal) >= 0));
            /// <summary>Is this number in the text, however it is written (1,234 or 1234), to within one?</summary>
            internal static bool Has(string text, double number) => Regex.Matches(text, @"(?<![\w.])\d{1,3}(,\d{3})+(\.\d+)?|(?<![\w.])\d+(\.\d+)?").Cast<Match>().Any(m => Math.Abs(double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture) - number) <= 1);
            private static string Say(IEnumerable<string> told) => told.Any() ? "told: " + string.Join(" / ", told) : "told nothing";
            private string Did(int id) => string.Join(", ", _moves.Where(m => m.Key == id).Select(m => m.Value.Verb + " " + (m.Value.Party ?? m.Value.Place ?? (m.Value.Verb == "post" ? m.Value.X + ", " + m.Value.Y : ""))).DefaultIfEmpty("no move"))
                                          + (Runs(id) ? ", goes on" : _next.Contains(id) ? ", next order" : _guards.Contains(id) ? ", goes on guard" : _released.Contains(id) ? ", handed back to the game" : ", over");

            /// <summary>Every move so far leads into that place, or keeps him in it.</summary>
            private bool GoesInto(int id, string place) => _moves.Any(m => m.Key == id) && _moves.Where(m => m.Key == id).All(m => m.Value.Place == place && (m.Value.Verb == "goto" || m.Value.Verb == "enter" || m.Value.Verb == "recruit"));

            public void Run()
            {
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => _released.Add(id);
                Runner.ThenSink = (id, then) => ((string)then["do"] == "defend" ? _guards : _next).Add(id);   // no order here has a guard as its next one
                Shapes();
                GoTo();
                WayBack();
                Unknown();
                Hold();
                Patrol();
                Join();
                Rest();
                Sell();
                Supply();
                Screen();
                WatchPost();
                WatchTells();
                WatchGone();
            }

            /// <summary>The contract's table, and the settings' values and limits.</summary>
            private void Shapes()
            {
                (string, string, double, double, double) S(string entry, string name, double value, double min, double max) => (entry, name, value, min, max);
                foreach (var (order, kind, at, target, settings) in new[]
                {
                    ("goto", "move", "any_holding", (string)null, new (string, string, double, double, double)[0]),
                    ("hold", "move", null, null, new (string, string, double, double, double)[0]),
                    ("patrol", "move", "any_holding", null, new[] { S("patrol.radius", "radius", 40, 0, 80) }),
                    ("join", "army", null, "own_lord", new (string, string, double, double, double)[0]),
                    ("rest", "tool", "friendly_holding", null, new[] { S("rest.full", "full", 0.95, 0.3, 1), S("rest.max-days", "max_days", 5, 1, 15) }),
                    ("sell", "tool", "friendly_fort", null, new (string, string, double, double, double)[0]),
                    ("supply", "move", "friendly_fort", null, new[] { S("supply.days", "days", 10, 1, 30), S("supply.keep-days", "keep_days", 3, 0, 10) }),
                    ("screen", "tool", "any_holding", null, new[] { S("screen.reach", "reach_hours", 6, 1, 24) }),
                    ("watch", "tool", "spot_or_holding", null, new[] { S("watch.radius", "watch_radius", 12, 3, 30), S("watch.also-lords", "also_lords", 0, 0, 1) })
                })
                {
                    ToolDef d = Library.Get(order);
                    string[] own = d == null ? new string[0] : d.Settings.Keys.Where(k => !Library.Shared(k)).OrderBy(k => k).ToArray();
                    Check(d != null && d.Valid && d.Kind == kind && d.At == at && d.Target == target, "contract: " + order + " is an order of the kind " + kind + ", given at " + (at ?? "nothing") + ", for " + (target ?? "nobody")
                          + " (" + (d == null ? "there is none" : d.Kind + ", " + (d.At ?? "nothing") + ", " + (d.Target ?? "nobody") + (d.Valid ? "" : "; " + string.Join("; ", d.Problems))) + ")");
                    Check(own.SequenceEqual(settings.Select(x => x.Item2).OrderBy(k => k)), "contract: " + order + " has these options of its own and no others: " + (settings.Length == 0 ? "none" : string.Join(", ", settings.Select(x => x.Item2))) + " (" + string.Join(", ", own) + ")");
                    foreach (var (entry, name, value, min, max) in settings)
                    {
                        SettingDef o = d != null && d.Settings.TryGetValue(name, out SettingDef found) ? found : null;
                        Check(o != null && Math.Abs(o.Default - value) < 1e-9 && Math.Abs(o.Min - min) < 1e-9 && Math.Abs(o.Max - max) < 1e-9, entry + ": the option " + name + " of " + order + " is " + value + ", from " + min + " to " + max + " (" + (o == null ? "there is none" : o.Default + ", " + o.Min + " to " + o.Max) + ")");
                    }
                }
            }

            // ---------- goto ----------

            private void GoTo()
            {
                // friendly castles and towns: he goes inside, and only then has he arrived
                foreach (var (place, name) in new[] { ("castle_orc", "Orc Castle"), ("town_orc", "Orc Town"), ("castle_dg", "Dark Keep"), ("town_dg", "Dark Town") })
                {
                    Fresh();
                    int id = Order("goto", place);
                    Hours(3);
                    bool rides = Runs(id) && GoesInto(id, place);
                    To(place, 1);   // before its gate
                    Hours(1);
                    bool notYet = Runs(id) && Told().Count == 0;
                    To(place, 0, true);
                    Hours(2);
                    List<string> told = Told();
                    Check(rides && notYet && Stands(id) && Of(told, "Grishnakh", name) == 1, "goto.arrives: " + name + " is friendly: he rides into it, and once inside he stands there and the agent is told, once (" + (notYet ? "" : "it was over before he was inside; ") + Did(id) + "; " + Say(told) + ")");
                }
                // friendly villages: reached once he has been in it, though the hour's picture finds him outside again
                foreach (var (place, name) in new[] { ("village_orc", "Orc Village"), ("village_dg", "Dark Village") })
                foreach (bool inside in new[] { false, true })
                {
                    Fresh();
                    int id = Order("goto", place);
                    To(place, 8);
                    Hours(2);
                    bool rides = Runs(id) && GoesInto(id, place) && Told().Count == 0;
                    To(place, 0.4f, inside);
                    Hours(2);
                    List<string> told = Told();
                    Check(rides && Stands(id) && Of(told, "Grishnakh", name) == 1, "goto.arrives: " + name + " is friendly: once he has been in it, " + (inside ? "and is still inside" : "and stands at it again") + ", it counts as reached: he stands there and the agent is told, once ("
                                                                                   + (rides ? "" : "he wasn't riding there before; ") + Did(id) + "; " + Say(told) + ")");
                }
                // a place that isn't friendly, an enemy's or a stranger's: close to it, never inside
                foreach (var (place, name) in new[] { ("castle_men", "Fornost"), ("village_men", "Bree"), ("castle_far", "Easterling Hold") })
                {
                    Fresh();
                    int id = Order("goto", place);
                    To(place, -8);
                    Hours(2);
                    bool rides = Runs(id) && Told().Count == 0 && _moves.Any(m => m.Key == id && m.Value.Verb != "hold");
                    To(place, -5.5f);
                    Hours(2);
                    List<string> told = Told();
                    Check(rides && Stands(id) && Of(told, "Grishnakh", name) == 1 && !_moves.Any(m => m.Key == id && (m.Value.Verb == "goto" || m.Value.Verb == "enter" || m.Value.Verb == "recruit")),
                          "goto.arrives: " + name + " isn't friendly: he rides on 8 units from it, stops within 6 without going in, stands there, and the agent is told, once (" + Did(id) + "; " + Say(told) + ")");
                }
                // a place that becomes friendly while he rides there: he goes inside after all
                foreach (var (place, name, how) in new[] { ("castle_men", "Fornost", "is taken by ours"), ("village_men", "Bree", "is taken by ours"), ("castle_dg", "Dark Keep", "becomes an ally's") })
                {
                    Fresh();
                    if (place == "castle_dg") _allied = false;
                    int id = Order("goto", place);
                    To(place, -12);
                    Hours(2);
                    bool rides = Runs(id) && !_moves.Any(m => m.Key == id && (m.Value.Verb == "goto" || m.Value.Verb == "enter"));
                    if (place == "castle_dg") _allied = true; else _holder[place] = "orcs";
                    Hours(1);
                    To(place, -5);   // where he would have stopped before
                    Hours(2);
                    bool goesOn = Runs(id) && Last(id).Place == place && (Last(id).Verb == "goto" || Last(id).Verb == "enter") && Told().Count == 0;
                    To(place, 0, true);
                    Hours(2);
                    List<string> told = Told();
                    Check(rides && goesOn && Stands(id) && Of(told, "Grishnakh", name) == 1, "goto.arrives: " + name + " " + how + " while he rides there: he doesn't stop 5 units from it but goes inside, stands there, and the agent is told, once ("
                                                                                             + (rides ? "" : "he was to go inside from the start; ") + (goesOn ? "" : "he stopped outside; ") + Did(id) + "; " + Say(told) + ")");
                }
                // already there
                Fresh();
                To("castle_orc", 0, true);
                int there = Order("goto", "castle_orc");
                Hours(1);
                List<string> said = Told();
                Check(Stands(there) && Of(said, "Orc Castle") == 1, "goto.arrives: he is in Orc Castle already when the order comes: he stands and the agent is told (" + Did(there) + "; " + Say(said) + ")");
                // his next order
                Fresh();
                int first = Order("goto", "castle_orc", null, true);
                Hours(1);
                bool early = _next.Count > 0;
                To("castle_orc", 0, true);
                Hours(2);
                Check(!early && NextStarts(first), "orders.stands: with a next order, that one starts when he has arrived, and not before (" + Did(first) + ")");

                Lost("goto", null);
            }

            /// <summary>The place he is ordered to is no longer friendly: taken by the enemy, or its realm no longer our ally.</summary>
            private void Lost(string tool, Action<string> atPlace)
            {
                foreach (var (place, name, how) in new[] { ("castle_orc", "Orc Castle", "falls to the enemy"), ("village_orc", "Orc Village", "falls to the enemy"), ("castle_dg", "Dark Keep", "falls to the enemy"), ("town_dg", "Dark Town", "is no longer an ally's") })
                {
                    if (tool == "sell" && place == "village_orc") continue;
                    Fresh();
                    int id = Order(tool, place, null, true);
                    Hours(2);
                    atPlace?.Invoke(place);
                    if (atPlace != null) Hours(2);
                    bool before = Runs(id);
                    Told();
                    if (how.StartsWith("falls")) _holder[place] = "player_k"; else _allied = false;
                    if (atPlace != null) To(place, 1);   // nobody stays inside a place that isn't friendly any more
                    Hours(2);
                    List<string> told = Told();
                    Check(before && Free(id) && Of(told, name) >= 1, "orders.place-lost: " + tool + ": " + (atPlace == null ? "on his way to " : "while he is at ") + name + ", it " + how + ": the order has failed, so he goes on guard and his next order doesn't start, and the agent is told (" + (before ? "" : "the order was over before; ") + Did(id) + "; " + Say(told) + ")");
                }
            }

            /// <summary>
            /// What holds under any order takes a lord away from the place his goto brought him to. Once it is over he goes back there. How he shelters or eats isn't of these units, so each
            /// case first makes sure that he was really taken away.
            /// </summary>
            private void WayBack()
            {
                foreach (var (what, place, name) in new[] { ("food", "village_orc", "Orc Village"), ("food", "castle_orc", "Orc Castle"), ("food", "castle_far", "Easterling Hold"), ("shelter", "village_orc", "Orc Village") })
                {
                    Fresh();
                    bool fort = place == "castle_orc", strange = place == "castle_far";
                    To(place, strange ? -5 : fort ? 0 : 0.4f, fort);
                    int id = Order("goto", place, null, false, ("caution", 1.5));
                    Hours(2);
                    bool reached = Stands(id);
                    string away = null;
                    if (what == "food")
                    {
                        _me.FoodDays = 1;
                        Hours(2);
                        away = Now(id)?.SupplyAt;
                        if (away != null) To(away, 0, true);
                        _me.FoodDays = 20;
                    }
                    else
                    {
                        PartyRow host = Enemy("host", "Theoden", _me.X + 3, _me.Y + 3, 5000);
                        host.Speed = 0.3f;
                        Hours(2);
                        away = Now(id)?.Shelter;
                        if (away != null) To(away, 0, true);
                        Hours(2);
                        _parties.Remove(host);
                    }
                    Hours(14);
                    Move back = Last(id);
                    bool returns = back.Place == place && (strange ? back.Verb != "goto" && back.Verb != "enter" : back.Verb == "goto" || back.Verb == "enter");
                    Check(reached && away != null && returns, "goto.arrives: he has reached " + name + ", " + (what == "food" ? "goes to buy food" : "takes shelter from a host") + ", and when that is over he goes back to " + name + " ("
                                                              + (reached ? "" : "he hadn't reached it; ") + (away != null ? "" : "nothing took him away; ") + Did(id) + ")");
                    // there again he stays
                    To(place, strange ? -5 : fort ? 0 : 0.4f, fort);
                    int moves = _moves.Count;
                    Hours(6);
                    Check(_moves.Skip(moves).All(m => m.Value.Verb == "hold" || m.Value.Place == place) && !_released.Contains(id) && !_guards.Contains(id), "goto.arrives: and there he stays (" + Did(id) + ")");
                }
                // the same order again: when he isn't there it sends him there, when he is he stands
                foreach (var (place, name) in new[] { ("castle_orc", "Orc Castle"), ("village_orc", "Orc Village") })
                {
                    Fresh();
                    bool fort = place == "castle_orc";
                    To(place, fort ? 0 : 0.4f, fort);
                    int first = Order("goto", place);
                    Hours(2);
                    bool reached = Stands(first);
                    _me.InSettlement = null;
                    _me.X += 20;
                    _me.Y += 20;
                    Hours(1);
                    int again = Order("goto", place);
                    Hours(2);
                    bool rides = Runs(again) && GoesInto(again, place) && Told().Count == 0;
                    To(place, fort ? 0 : 0.4f, fort);
                    Hours(2);
                    List<string> told = Told();
                    Check(reached && rides && Stands(again) && Of(told, name) == 1, "goto.arrives: he had reached " + name + ", has been drawn 28 away, and gets the same order again: he rides there, stands and the agent is told (" + Did(again) + "; " + Say(told) + ")");
                }
            }

            /// <summary>
            /// A place that isn't in the hour's picture at all. It isn't friendly then, so an order to be there ends as for a place that is lost; only what screen and watch ask of the armies
            /// round such a place has no answer.
            /// </summary>
            private void Unknown()
            {
                foreach (string tool in new[] { "goto", "rest", "sell" })
                foreach (string when in new[] { "from the start", "on the way", "while he is there" })
                {
                    if (when == "while he is there" && tool != "rest") continue;
                    Fresh();
                    Ranks(0.5, 0.2);
                    bool start = when == "from the start";
                    if (start) _unknown.Add("castle_orc");
                    int id = Order(tool, "castle_orc");
                    Hours(start ? 4 : 2);
                    if (when == "while he is there") { To("castle_orc", 0, true); Hours(3); }
                    bool before = start || Runs(id);
                    if (!start)
                    {
                        Told();
                        _unknown.Add("castle_orc");
                        Hours(4);
                    }
                    List<string> told = Told();
                    // a goto to a place that was never friendly only leads near it, so there is nothing to lose, and nobody knows where near it is
                    bool ends = !(tool == "goto" && start);
                    Check(before && Runs(id) != ends && (ends ? told.Count >= 1 : told.Count == 0), "orders.place-lost: " + tool + ": nothing is known of Orc Castle " + when + ", so it counts as not friendly: " + (ends ? "the order ends and the agent is told" : "he has nowhere to stop near, so the order goes on, and nobody is told that he is there")
                                                                                                    + " (" + Did(id) + "; " + Say(told) + ")");
                }
                // armies round a place nobody knows, and one that is known again
                foreach (string tool in new[] { "screen", "watch" })
                {
                    Fresh();
                    int id = Order(tool, "castle_orc");
                    To("castle_orc", 1);
                    Hours(2);
                    Told();
                    _unknown.Add("castle_orc");
                    Army("one", "Halbarad", 104, 100, 3000);
                    Hours(3);
                    List<string> told = Told();
                    _unknown.Clear();
                    Hours(2);
                    List<string> later = Told();
                    Check(Runs(id) && told.Count == 0 && Of(later, "Halbarad") == 1, "contract, a new question about a place that isn't known: " + tool + ": an army stands by Orc Castle while nothing is known of the castle: nobody is told until it is known again (" + Say(told) + "; then " + Say(later) + ")");
                }
            }

            // ---------- hold, patrol, join ----------

            private void Hold()
            {
                Fresh();
                int id = Order("hold");
                Hours(24 * 10);
                List<string> told = Told();
                Check(Runs(id) && _moves.Where(m => m.Key == id).Any() && _moves.Where(m => m.Key == id).All(m => m.Value.Verb == "hold"), "hold.stands: he stops where he is, and ten days later still stands there (" + Did(id) + ")");
                Check(told.Count == 0, "hold.stands: and nobody is told anything meanwhile (" + Say(told) + ")");
                int other = Order("goto", "castle_orc");
                Hours(1);
                Check(!Runs(id) && Runs(other), "hold.stands: until he gets another order (" + Did(other) + ")");
            }

            private void Patrol()
            {
                foreach (var (place, name) in new[] { ("castle_orc", "a castle of ours"), ("village_orc", "a village of ours"), ("castle_men", "an enemy's castle") })
                {
                    Fresh();
                    int id = Order("patrol", place);
                    Hours(24 * 10);
                    Move m = Last(id);
                    Check(Runs(id) && _moves.Where(x => x.Key == id).All(x => x.Value.Verb == "patrol" && x.Value.Place == place) && m.Verb != null && Math.Abs(m.R - 40) < 0.01, "patrol.rides: he patrols round " + name + ", within 40 of it unless the order says otherwise, and does so ten days later ("
                                                                                                                                                                     + Did(id) + ", within " + (m.Verb == null ? "?" : m.R.ToString()) + ")");
                }
                foreach (var (radius, r, what) in new[] { (25.0, 25f, "25: within 25"), (0.0, 0f, "0: as far as the game ranges"), (200.0, 80f, "200: within 80, the most there is") })
                {
                    Fresh();
                    int id = Order("patrol", "castle_orc", null, false, ("radius", radius));
                    Hours(1);
                    Move m = Last(id);
                    Check(m.Verb != null && m.Verb == "patrol" && Math.Abs(m.R - r) < 0.01, "patrol.radius: with a radius of " + what + " (" + (m.Verb == null ? "no move" : m.Verb + " within " + m.R) + ")");
                }
            }

            private void Join()
            {
                // the army of another of our lords, whether its leader is named or a lord marching in it
                foreach (bool member in new[] { false, true })
                {
                    Fresh();
                    PartyRow head = Army("head", "Shagrat", 140, 140, 2000, "orcs"), tail = Lord("tail", "Radbug", "orcs", 140, 140);
                    tail.ArmyLeader = head.Id;
                    tail.Attached = true;
                    _parties.Add(tail);
                    int id = Order("join", null, member ? tail.Id : head.Id);
                    Hours(4);
                    Check(Runs(id) && _moves.Any(m => m.Key == id) && _moves.Where(m => m.Key == id).All(m => m.Value.Verb == "join" && m.Value.Party == head.Id), "join.marches: he marches to Shagrat's army to join it" + (member ? ", when Radbug, who marches in it, is named" : "") + " (" + Did(id) + ")");
                    Check(Told().Count == 0, "join.marches: and nobody is told of a failure meanwhile");
                }
                // the lord he was to join is gone
                foreach (bool next in new[] { false, true })
                {
                    Fresh();
                    PartyRow head = Army("head", "Shagrat", 140, 140, 2000, "orcs");
                    int id = Order("join", null, head.Id, next);
                    Hours(2);
                    bool before = Runs(id);
                    Told();
                    _parties.Remove(head);
                    Hours(2);
                    List<string> told = Told();
                    Check(before && Free(id) && told.Count >= 1 && Of(told, "Grishnakh") >= 1, "join.cant: Shagrat is gone: the order fails, he is free" + (next ? ", his next order doesn't start," : "") + " and the agent is told (" + Did(id) + "; " + Say(told) + ")");
                }
            }

            // ---------- rest ----------

            private void Ranks(double full, double wounded)
            {
                _me.Men = (int)Math.Round(full * _me.SizeLimit);
                _me.Wounded = (int)Math.Round(_me.Men * wounded / (1 - wounded));
            }

            private void Rest()
            {
                // the places he may rest in, and that he stays until he is fit
                foreach (var (place, name, village) in new[] { ("castle_orc", "Orc Castle", false), ("town_orc", "Orc Town", false), ("castle_dg", "Dark Keep", false), ("village_orc", "Orc Village", true), ("village_dg", "Dark Village", true) })
                {
                    Fresh();
                    Ranks(0.5, 0.4);
                    int id = Order("rest", place);
                    Hours(3);
                    bool rides = Runs(id) && GoesInto(id, place);
                    To(place, village ? 0.4f : 0, !village);
                    Hours(20);
                    Ranks(0.8, 0.05);   // healed, but not yet full
                    Hours(5);
                    Ranks(0.97, 0.2);   // full, but not yet healed
                    Hours(5);
                    bool stays = Runs(id) && GoesInto(id, place);
                    Told();
                    Ranks(0.97, 0.05);
                    Hours(2);
                    List<string> told = Told();
                    Check(rides && stays, "rest.rests: he goes to " + name + " and stays, healed but not full, then full but not healed (" + Did(id) + ")");
                    Check(stays && Free(id) && Of(told, "Grishnakh", name) == 1, "rest.rests: full and healed at " + name + ", he is free and the agent is told (" + Did(id) + "; " + Say(told) + ")");
                    Check(_moves.Any(m => m.Key == id && m.Value.Verb == "recruit" && m.Value.Place == place) && _moves.Where(m => m.Key == id && m.Value.Place != null).All(m => m.Value.Place == place), "rest.recruits-there: he takes recruits at " + name + " and nowhere else (" + Did(id) + ")");
                }

                // how full and how healed: at the bar is enough, just short of it isn't
                foreach (var (ranks, wounded, full, fit) in new[] { (0.95, 0.0, 0.0, true), (0.94, 0.0, 0.0, false), (0.96, 0.1, 0.0, true), (0.96, 0.11, 0.0, false), (0.5, 0.0, 0.5, true), (0.49, 0.0, 0.5, false), (0.97, 0.0, 1.0, false) })
                {
                    Fresh();
                    Ranks(0.3, 0.3);
                    int id = full > 0 ? Order("rest", "castle_orc", null, false, ("full", full)) : Order("rest", "castle_orc");
                    To("castle_orc", 0, true);
                    Hours(3);
                    bool rests = Runs(id);
                    _me.Men = (int)Math.Round(ranks * 1000);
                    _me.Wounded = 0;
                    if (wounded > 0)
                    {
                        // whole numbers that give the share itself
                        int all = wounded == 0.1 ? 1060 : 1080;
                        _me.Wounded = (int)Math.Round(all * wounded);
                        _me.Men = all - _me.Wounded;
                    }
                    Hours(2);
                    Check(rests && Runs(id) != fit, (wounded > 0 ? "rest.healed" : "rest.full") + ": " + _me.Men + " of 1,000 men and " + _me.Wounded + " wounded" + (full > 0 ? ", with full at " + full * 100 + "%," : "") + (fit ? " are fit: the rest is over" : " aren't fit yet: he rests on") + " (" + Did(id) + ")");
                }

                // the longest he rests, counted from the hour he is there
                foreach (var (place, days, village) in new[] { ("castle_orc", 0, false), ("castle_orc", 1, false), ("village_orc", 0, true), ("village_orc", 2, true) })
                {
                    int hours = (days == 0 ? 5 : days) * 24;
                    Fresh(100, 112);
                    Ranks(0.5, 0.4);
                    int id = days == 0 ? Order("rest", place) : Order("rest", place, null, false, ("max_days", days));
                    Hours(10);
                    To(place, village ? 0.4f : 0, !village);
                    Hours(hours - 3);
                    bool rests = Runs(id);
                    Told();
                    Hours(7);
                    List<string> told = Told();
                    Check(rests && Free(id) && Of(told, "Grishnakh") == 1, "rest.max-days: ten hours on the way to " + (village ? "a village" : "a castle") + " and never fit: he rests " + hours + " hours there" + (days == 0 ? " unless the order says otherwise" : "") + ", then he is free and the agent is told ("
                                                                           + (rests ? "" : "over too early; ") + Did(id) + "; " + Say(told) + ")");
                }

                // his next order
                Fresh();
                Ranks(0.5, 0);
                int first = Order("rest", "castle_orc", null, true);
                To("castle_orc", 0, true);
                Hours(3);
                bool early = _next.Count > 0;
                Ranks(1, 0);
                Hours(2);
                Check(!early && NextStarts(first), "orders.free: with a next order, that one starts when he has rested, and not before (" + Did(first) + ")");

                TellsFit();
                Lost("rest", null);
                Lost("rest", p => To(p, p.StartsWith("village") ? 0.4f : 0, !p.StartsWith("village")));
            }

            private void TellsFit()
            {
                foreach (var (place, village) in new[] { ("castle_orc", false), ("village_orc", true) })
                {
                    // too many wounded, and still slowed by a battle; one passes after the other
                    Fresh();
                    Ranks(0.5, 0.4);
                    int id = Order("rest", place);
                    To(place, village ? 0.4f : 0, !village);
                    _me.DisorganizedUntil = _hour + 12;
                    Hours(6);
                    int slow = Told().Count;
                    Ranks(0.5, 0.2);
                    Hours(4);
                    slow += Told().Count;
                    Hours(4);
                    List<string> told = Told();
                    Hours(30);
                    List<string> later = Told();
                    Check(slow == 0 && Of(told, "Grishnakh") == 1 && later.Count == 0 && Runs(id), "rest.tells-fit: resting at " + (village ? "a village" : "a castle") + ", 40% of his men wounded and slowed by a battle: the agent isn't told while either holds, is told once when both have passed, and he rests on ("
                                                                                                    + slow + " too early; " + Say(told) + "; later " + Say(later) + "; " + Did(id) + ")");
                }
                // slowed by a battle alone, with few wounded: told once it has passed
                Fresh();
                Ranks(0.5, 0.1);
                int only = Order("rest", "castle_orc");
                To("castle_orc", 0, true);
                _me.DisorganizedUntil = _hour + 8;
                Hours(6);
                int before = Told().Count;
                Hours(5);
                List<string> passed = Told();
                Check(before == 0 && passed.Count == 1 && Of(passed, "Grishnakh") == 1 && Runs(only), "rest.tells-fit: slowed by a battle alone, with a tenth of his men wounded: the agent is told once, when it has passed (" + before + " too early; " + Say(passed) + ")");
                // a lord who was never slowed can't march at full pace "again"
                foreach (var (place, village, wounded) in new[] { ("castle_orc", false, 0.0), ("castle_orc", false, 0.2), ("village_orc", true, 0.2) })
                {
                    Fresh();
                    Ranks(0.5, wounded);
                    int id = Order("rest", place);
                    Hours(4);
                    To(place, village ? 0.4f : 0, !village);
                    Hours(40);
                    List<string> told = Told();
                    Check(Runs(id) && told.Count == 0, "rest.tells-fit: a lord with " + wounded * 100 + "% wounded, slowed by nothing, rests at " + (village ? "a village" : "a castle") + ": the agent isn't told that he can march again (" + Say(told) + "; " + Did(id) + ")");
                }
                // at a quarter he is no longer slowed, just over it he is
                foreach (var (wounded, fit) in new[] { (250, true), (260, false) })
                {
                    Fresh();
                    Ranks(0.5, 0.5);
                    int id = Order("rest", "castle_orc");
                    To("castle_orc", 0, true);
                    Hours(3);
                    Told();
                    _me.Wounded = wounded;
                    _me.Men = 1000 - wounded;
                    Hours(3);
                    List<string> told = Told();
                    Check(Runs(id) && told.Count == (fit ? 1 : 0), "rest.tells-fit: " + wounded + " wounded of 1,000 men " + (fit ? "no longer slow him: the agent is told" : "still slow him: the agent isn't told") + " (" + Say(told) + ")");
                }
            }

            // ---------- sell, supply ----------

            private void Sell()
            {
                foreach (var (place, name) in new[] { ("town_orc", "Orc Town"), ("castle_orc", "Orc Castle"), ("town_dg", "Dark Town"), ("castle_dg", "Dark Keep") })
                {
                    Fresh();
                    int id = Order("sell", place);
                    Hours(4);
                    To(place, 1);
                    Hours(1);
                    bool rides = Runs(id) && GoesInto(id, place) && Told().Count == 0;
                    To(place, 0, true);
                    _me.SaleHours = _hour + 0.5;
                    _me.SaleGold = 4321;
                    _me.SaleText = "4,321 denars for his loot";
                    Hours(3);
                    List<string> told = Told();
                    Check(rides && Free(id), "sell.purse: he goes into " + name + ", and once he has sold there he is free (" + Did(id) + ")");
                    Check(Of(told, "Grishnakh") == 1 && Has(string.Join(" ", told), 4321), "sell.purse: and the agent is told what he got, 4,321 denars, once (" + Say(told) + ")");
                }
                // nothing to sell: he is free all the same, and an older sale isn't told as this one
                Fresh();
                _me.SaleHours = _hour - 50;
                _me.SaleGold = 4321;
                _me.SaleText = "4,321 denars for his loot";
                int none = Order("sell", "town_orc");
                To("town_orc", 0, true);
                Hours(4);
                List<string> said = Told();
                Check(Free(none) && said.Count == 1 && !Has(said[0], 4321), "sell.purse: with nothing to sell he is free too and the agent is told, without the gold of an older sale (" + Did(none) + "; " + Say(said) + ")");
                // his next order
                Fresh();
                int first = Order("sell", "town_orc", null, true);
                Hours(1);
                bool early = _next.Count > 0;
                To("town_orc", 0, true);
                Hours(3);
                Check(!early && NextStarts(first), "orders.free: with a next order, that one starts when he has sold, and not before (" + Did(first) + ")");

                Lost("sell", null);
            }

            private void Supply()
            {
                foreach (var (place, name) in new[] { ("castle_orc", "a castle of ours"), ("town_orc", "a town of ours"), ("castle_dg", "an ally's castle") })
                {
                    Fresh();
                    int id = Order("supply", place);
                    Hours(8);
                    ToolInstance t = Now(id);
                    Check(Runs(id) && _moves.Any(m => m.Key == id) && _moves.Where(m => m.Key == id).All(m => m.Value.Verb == "supply" && m.Value.Place == place) && t.Settings["days"] == 10 && t.Settings["keep_days"] == 3,
                          "supply.brings: he is sent to bring food into " + name + ", for 10 days of siege, with 3 days kept for his men (" + Did(id) + ")");
                }
                Fresh();
                int own = Order("supply", "castle_orc", null, false, ("days", 20), ("keep_days", 0));
                Hours(1);
                Check(Last(own).Verb == "supply" && Now(own).Settings["days"] == 20 && Now(own).Settings["keep_days"] == 0, "supply.days: with 20 and 0 in the order, those hold (" + Did(own) + ")");
            }

            private static readonly string[] FiveNames = { "Halbarad", "Theoden", "Faramir", "Denethor", "Aragorn" };   // the first three are the screen's own three

            /// <summary>Five enemy armies round a place, each weaker than the last.</summary>
            private void Five(float x, float y, float off)
            {
                for (int i = 0; i < 5; i++) Army("five" + i, FiveNames[i], x + off * (float)Math.Cos(i * 1.256), y + off * (float)Math.Sin(i * 1.256), 3000 - 500 * i);
            }

            // ---------- screen ----------

            private double Reach(double hours) => hours * Runner.WorldFor(Picture()).PerHour(_me);

            private void Screen()
            {
                foreach (var (hours, place) in new[] { (0.0, "castle_orc"), (12.0, "castle_orc"), (3.0, "castle_men") })
                {
                    Fresh();
                    int id = hours == 0 ? Order("screen", place) : Order("screen", place, null, false, ("reach_hours", hours));
                    double r = Reach(hours == 0 ? 6 : hours);
                    Hours(24);
                    Move m = Last(id);
                    Check(Runs(id) && _moves.Where(x => x.Key == id).All(x => x.Value.Verb == "patrol" && x.Value.Place == place) && m.Verb != null && Math.Abs(m.R - r) <= 0.05 * r, "screen.patrols: he patrols round " + (place == "castle_men" ? "an enemy's castle" : "Orc Castle") + " as far as "
                                                                                                                                                                   + (hours == 0 ? "6" : hours.ToString()) + " hours of his march, " + Math.Round(r, 1) + " units (" + Did(id) + ", within " + (m.Verb == null ? "?" : m.R.ToString()) + ")");
                }

                // who is told of: every army within the reach, not only the strongest
                Fresh();
                float near = (float)Reach(6) * 0.5f, far = (float)Reach(6) * 1.6f;
                int screen = Order("screen", "castle_orc");
                Hours(2);
                bool quiet = Told().Count == 0;
                Army("one", "Halbarad", 100 + near, 100, 3000);
                Army("two", "Theoden", 100, 100 + near, 1500);
                Army("out", "Denethor", 100 + far, 100, 5000);
                Army("rhun", "Ovatha", 100 - near, 100, 4000, "rhun");
                Army("ally", "Khamul", 100, 100 - near, 4000, "dg");
                Army("dark", "Aragorn", 100 - near, 101, 2500);
                _hidden.Add("p_dark");
                Enemy("lone", "Eomer", 100 + near, 101);
                Hours(3);
                List<string> told = Told();
                Check(quiet && told.Count == 1 && Of(told, "Halbarad", "Theoden") == 1, "screen.one-message: armies of 3,000 and of 1,500 come within the reach: one message tells the agent of both (" + Say(told) + ")");
                Check(Of(told, "Denethor") == 0, "screen.tells: but not of an army of 5,000 beyond the reach (" + Say(told) + ")");
                Check(Of(told, "Eomer") == 0, "screen.tells: nor of a lord without an army (" + Say(told) + ")");
                Check(Of(told, "Ovatha") + Of(told, "Khamul") == 0, "screen.tells: nor of an ally's army, or one of a realm at peace with ours (" + Say(told) + ")");
                Check(Of(told, "Aragorn") == 0, "orders.sight: nor of an army that nobody of ours sees (" + Say(told) + ")");
                Check(Runs(screen), "screen.tells: and the order goes on (" + Did(screen) + ")");

                // a newcomer brings one message that names all who are there, and then all of them are quiet for a day
                Hours(9);
                int again = Told().Count;
                PartyRow late = Army("late", "Faramir", 100 - near, 100, 1000);
                Hours(3);
                told = Told();
                Check(again == 0 && told.Count == 1 && Of(told, "Faramir", "Halbarad", "Theoden") == 1, "screen.one-message: 12 hours later nothing more is told until a third, weaker army comes: then one message names all three (" + again + " before; " + Say(told) + ")");
                Hours(20);
                told = Told();
                Check(told.Count == 0, "screen.again: that counts as word of all three: the first two aren't told of again a day after they came, but a day after the third did (" + Say(told) + ")");
                Hours(4);
                told = Told();
                Check(told.Count == 1 && Of(told, "Faramir", "Halbarad", "Theoden") == 1, "screen.again: and then all three again, in one message (" + Say(told) + ")");
                Hours(24 * 3);
                told = Told();
                Check(told.Count == 3 && told.All(t => FiveNames.Take(3).All(t.Contains)), "screen.again: in three more days, one message a day with all three (" + told.Count + " messages)");
                // the reach empties, and the two who come back are told of by the clock of their last word
                late.X = 100 - far;
                Hours(2);
                foreach (PartyRow p in new[] { late, _parties.First(x => x.Id == "p_one"), _parties.First(x => x.Id == "p_two") }) { p.X = 100 + far; p.Y = 100; }
                Hours(48);
                int empty = Told().Count;
                _parties.First(x => x.Id == "p_one").X = 100 + near;
                Hours(2);
                told = Told();
                Check(empty == 0 && told.Count == 1 && Of(told, "Halbarad") == 1 && Of(told, "Theoden") + Of(told, "Faramir") == 0, "screen.one-message: two days nobody is within the reach, then the first comes back alone: the agent is told of it, and the message names nobody who isn't there (" + empty + " meanwhile; " + Say(told) + ")");
                // one who was told of, left, and is back while another's word is newer
                Hours(12);
                PartyRow fourth = Army("four", "Denethor", 100, 100 - near, 900);
                _parties.First(x => x.Id == "p_one").X = 100 + far;
                Hours(2);
                told = Told();
                bool alone = told.Count == 1 && Of(told, "Denethor") == 1 && Of(told, "Halbarad") == 0;
                Hours(4);
                _parties.First(x => x.Id == "p_one").X = 100 + near;
                Hours(3);
                int soon = Told().Count;
                Hours(5);
                told.AddRange(Told());
                Check(alone && soon == 0 && told.Count == 2 && Of(told.Skip(1), "Denethor", "Halbarad") == 1, "screen.one-message: a newcomer is told of while the first is away: the first, back after a few hours, is quiet until its own day is over, and then one message names both (" + soon + " too early; " + Say(told) + ")");

                // out of the reach and back within the day
                Fresh();
                Order("screen", "castle_orc");
                PartyRow roams = Army("one", "Halbarad", 100 + near, 100, 3000);
                Hours(2);
                int before = Of(Told(), "Halbarad");
                roams.X = 100 + far;
                Hours(4);
                roams.X = 100 + near;
                Hours(4);
                told = Told();
                Check(before == 1 && told.Count == 0, "screen.tells: an army that leaves the reach and is back within the day isn't told of again (" + before + "; " + Say(told) + ")");

                // three at once, and only for one hour
                Fresh();
                Order("screen", "castle_orc");
                Hours(1);
                Told();
                PartyRow[] three = { Army("one", "Halbarad", 100 + near, 100, 3000), Army("two", "Theoden", 100, 100 + near, 1500), Army("late", "Faramir", 100 - near, 100, 1000) };
                Hours(1);
                foreach (PartyRow p in three) p.X = 100 + far;
                Hours(3);
                told = Told();
                Check(told.Count == 1 && Of(told, "Halbarad", "Theoden", "Faramir") == 1, "screen.one-message: three armies are within the reach in one and the same hour and gone the next: one message names all three (" + Say(told) + ")");

                // five who stay
                Fresh();
                Order("screen", "castle_orc");
                Five(100, 100, near);
                Hours(6);
                told = Told();
                Check(told.Count == 1 && FiveNames.All(told[0].Contains), "screen.one-message: five armies stand within the reach: one message names all five (" + Say(told) + ")");

                // the reach is the order's own
                Fresh();
                Order("screen", "castle_orc", null, false, ("reach_hours", 12));
                Army("out", "Denethor", 100 + far, 100, 5000);
                Hours(2);
                told = Told();
                Check(Of(told, "Denethor") == 1, "screen.reach: with 12 hours in the order, an army " + Math.Round(far) + " units away is told of (" + Say(told) + ")");
            }

            // ---------- watch ----------

            private bool KeepsPost(int id, float x, float y) => _moves.Any(m => m.Key == id) && _moves.Where(m => m.Key == id).All(m => m.Value.Verb == "post" && Math.Abs(m.Value.X - x) < 1 && Math.Abs(m.Value.Y - y) < 1);

            private void WatchPost()
            {
                foreach (var (at, x, y, what) in new[] { ("p150_140", 150f, 140f, "a spot"), ("castle_orc", 100f, 100f, "a castle of ours"), ("castle_men", 170f, 100f, "an enemy's castle") })
                {
                    Fresh();
                    int id = Order("watch", at);
                    Hours(3);
                    _me.X = x + 8;   // near it, but not there yet
                    _me.Y = y;
                    Hours(2);
                    bool rides = Runs(id) && KeepsPost(id, x, y);
                    int early = Told().Count;
                    _me.X = x + 0.5f;
                    _me.Y = y;
                    Hours(2);
                    List<string> told = Told();
                    Hours(24 * 5);
                    List<string> later = Told();
                    Check(rides && Runs(id) && KeepsPost(id, x, y), "watch.post: he takes up his post at " + what + ", never goes in, and is there five days later (" + Did(id) + ")");
                    Check(early == 0 && Of(told, "Grishnakh") == 1 && later.Count == 0, "watch.post: the agent is told when he has reached it, and not before or again (" + early + " too early; " + Say(told) + "; later " + Say(later) + ")");
                }
            }

            /// <summary>Grishnakh at his post at a spot in the open, and the agent told so.</summary>
            private int AtPost(params (string, double)[] settings)
            {
                Fresh(150, 140);
                int id = Order("watch", "p150_140", null, false, settings);
                Hours(3);
                Told();
                return id;
            }

            private void WatchTells()
            {
                // each army that comes near, once, with its strength, where it is and what it does
                int id = AtPost();
                Army("one", "Halbarad", 156, 140, 3000);
                Army("two", "Theoden", 150, 149, 1510);
                Army("out", "Denethor", 150, 126, 5000);
                Army("rhun", "Ovatha", 145, 140, 4000, "rhun");
                Army("ally", "Khamul", 150, 135, 4000, "dg");
                Enemy("lone", "Eomer", 153, 140);
                Hours(3);
                List<string> told = Told();
                Check(Of(told, "Halbarad") == 1 && Of(told, "Theoden") == 1, "watch.tells: armies of 3,000 and of 1,510 come within 12 of his post: the agent is told of each, once (" + Say(told) + ")");
                string one = told.FirstOrDefault(t => t.Contains("Halbarad")) ?? "", two = told.FirstOrDefault(t => t.Contains("Theoden")) ?? "";
                Check(Has(one, 3000) && Has(two, 1510), "watch.tells: each with its strength (" + Say(told) + ")");
                Check(Of(told, "Denethor") == 0, "watch.radius: but not of an army 14 from it (" + Say(told) + ")");
                Check(Of(told, "Ovatha") + Of(told, "Khamul") == 0, "watch.tells: nor of an ally's army, or one of a realm at peace with ours (" + Say(told) + ")");
                Check(Of(told, "Eomer") == 0, "watch.also-lords: nor of a lord without an army, unless the order asks for them (" + Say(told) + ")");
                Hours(24 * 3);
                told = Told();
                Check(told.Count == 0 && Runs(id), "watch.tells: three days later they are still there, and the agent has been told nothing more (" + Say(told) + ")");

                // the strongest goes a little way off and comes back, never out of sight: nothing is new
                PartyRow strong = _parties.First(p => p.Id == "p_one");
                for (int i = 0; i < 3; i++)
                {
                    strong.X = 180;
                    Hours(3);
                    strong.X = 156;
                    Hours(3);
                }
                told = Told();
                Check(told.Count == 0, "watch.tells: the stronger army goes 30 away and comes back three times, always in sight: the agent isn't told of either again (" + Say(told) + ")");
                Army("late", "Faramir", 150, 131, 900);
                Hours(3);
                told = Told();
                Check(told.Count == 1 && Of(told, "Faramir") == 1, "watch.tells: a third, weaker army comes: the agent is told of that one alone (" + Say(told) + ")");

                // three in the very same hour, and only for that hour
                AtPost();
                PartyRow[] three = { Army("one", "Halbarad", 156, 140, 3000), Army("two", "Theoden", 150, 149, 1500), Army("late", "Faramir", 150, 131, 900) };
                Hours(1);
                foreach (PartyRow p in three) p.X = 190;
                Hours(3);
                told = Told();
                Check(new[] { "Halbarad", "Theoden", "Faramir" }.All(n => Of(told, n) == 1), "watch.tells: three armies come near in one and the same hour and are off the next: the agent is told of all three (" + Say(told) + ")");

                // five who stay
                AtPost();
                Five(150, 140, 8);
                Hours(6);
                told = Told();
                Check(FiveNames.All(n => Of(told, n) == 1), "watch.tells: five armies stand near his post: within six hours the agent is told of each, once (" + Say(told) + ")");

                // where it is and what it does: the same army elsewhere, or about something else, is told of differently
                string Word(float x, float y, string doing, string toward)
                {
                    AtPost(("watch_radius", 30));
                    PartyRow p = Army("one", "Halbarad", x, y, 3000);
                    p.Doing = doing;
                    p.TargetSettlement = toward;
                    if (doing == "BesiegeSettlement" && toward == "castle_two") p.Besieging = null;
                    Hours(2);
                    return Told().FirstOrDefault(t => t.Contains("Halbarad")) ?? "";
                }
                string west = Word(135, 130, "Hold", null), east = Word(165, 150, "Hold", null), goes = Word(135, 130, "BesiegeSettlement", "castle_two"), other = Word(135, 130, "BesiegeSettlement", "castle_orc");
                Check(west != "" && east != "" && west != east, "watch.tells: the message says where the army is: 18 to the west and 18 to the east of him are told of differently (" + west + " / " + east + ")");
                Check(goes.Contains("Orc Keep") && other.Contains("Orc Castle") && goes != west && goes != other, "watch.tells: and what it does: on its way to besiege Orc Keep, or Orc Castle (" + goes + " / " + other + ")");

                // the radius of the order
                foreach (var (radius, x, seen) in new[] { (20.0, 165f, true), (5.0, 158f, false) })
                {
                    AtPost(("watch_radius", radius));
                    Army("one", "Halbarad", x, 140, 3000);
                    Hours(2);
                    told = Told();
                    Check(Of(told, "Halbarad") == (seen ? 1 : 0), "watch.radius: with a radius of " + radius + ", an army " + (x - 150) + " away is " + (seen ? "told of" : "not told of") + " (" + Say(told) + ")");
                }

                // single lords too, when the order asks for them
                AtPost(("also_lords", 1));
                Enemy("lone", "Eomer", 153, 140, 910);
                Enemy("lone2", "Imrahil", 150, 147, 620);
                Enemy("lone3", "Beregond", 150, 120, 620);
                Army("one", "Halbarad", 158, 140, 3000);
                Hours(4);
                told = Told();
                Check(Of(told, "Eomer") == 1 && Of(told, "Imrahil") == 1 && Of(told, "Halbarad") == 1 && Of(told, "Beregond") == 0, "watch.also-lords: with 1, the agent is told once of each of two lords near his post as well as of the army, and not of a lord 20 away (" + Say(told) + ")");
                string lone = told.FirstOrDefault(t => t.Contains("Eomer")) ?? "", lone2 = told.FirstOrDefault(t => t.Contains("Imrahil")) ?? "";
                Check(Has(lone, 910) && Has(lone2, 620), "watch.also-lords: and of each lord his strength (" + lone + " / " + lone2 + ")");
                Hours(24 * 2);
                told = Told();
                Check(told.Count == 0, "watch.also-lords: two days later nothing more is told of them (" + Say(told) + ")");

                // one who was there before him
                Fresh(150, 160);
                Army("one", "Halbarad", 156, 140, 3000);
                int late = Order("watch", "p150_140");
                Hours(2);
                _me.Y = 141;
                Hours(3);
                told = Told();
                Check(Runs(late) && Of(told, "Halbarad") == 1, "watch.tells: an army already near the post when he takes it up is told of too, once (" + Say(told) + ")");
            }

            private void WatchGone()
            {
                // both armies told of go out of sight, one after the other
                foreach (bool weakFirst in new[] { false, true })
                {
                    int id = AtPost();
                    Army("one", "Halbarad", 156, 140, 3000);
                    Army("two", "Theoden", 150, 149, 1500);
                    Hours(3);
                    int first = Of(Told(), "Halbarad", "Grishnakh");
                    string a = weakFirst ? "p_two" : "p_one", b = weakFirst ? "p_one" : "p_two", an = weakFirst ? "Theoden" : "Halbarad", bn = weakFirst ? "Halbarad" : "Theoden";
                    _hidden.Add(a);
                    Hours(11);
                    int early = Told().Count;
                    Hours(3);
                    List<string> told = Told();
                    Check(early == 0 && told.Count == 1 && Of(told, an) == 1 && Of(told, bn) == 0, "watch.gone: the " + (weakFirst ? "weaker" : "stronger") + " of two armies he told of goes out of sight: 11 hours later nothing is told, after 12 the agent is told that it is gone, once, and nothing of the other (" + early + " too early; " + Say(told) + ")");
                    Hours(24);
                    int more = Told().Count;
                    _hidden.Add(b);
                    Hours(14);
                    told = Told();
                    Check(more == 0 && Of(told, bn) == 1 && Of(told, an) == 0 && Runs(id), "watch.tells-gone: a day later the other goes too: the agent is told of that one, once (" + more + " meanwhile; " + Say(told) + ")");
                }
                // three in the same hour
                AtPost();
                Army("one", "Halbarad", 156, 140, 3000);
                Army("two", "Theoden", 150, 149, 1500);
                Army("late", "Faramir", 150, 131, 900);
                Hours(4);
                Told();
                foreach (string p in new[] { "p_one", "p_two", "p_late" }) _hidden.Add(p);
                Hours(16);
                List<string> all = Told();
                Check(new[] { "Halbarad", "Theoden", "Faramir" }.All(n => Of(all, n) == 1), "watch.tells-gone: three armies he told of go out of sight in the same hour: the agent is told of each, once (" + Say(all) + ")");

                // away from the post, but still seen by another of ours: not gone; then really out of sight
                AtPost();
                PartyRow off = Army("one", "Halbarad", 156, 140, 3000);
                Hours(2);
                Told();
                off.X = 220;
                Hours(30);
                int away = Told().Count;
                _hidden.Add("p_one");
                Hours(14);
                all = Told();
                Check(away == 0 && Of(all, "Halbarad") == 1, "watch.tells-gone: an army goes 70 away, where another of our lords still sees it: it isn't gone until he doesn't either, and then the agent is told (" + away + " too early; " + Say(all) + ")");

                // out of sight for less than twelve hours, again and again, as at night: neither gone nor new
                foreach (bool lord in new[] { false, true })
                {
                    int id = AtPost(("also_lords", lord ? 1 : 0));
                    if (lord) Enemy("one", "Halbarad", 156, 140, 3000); else Army("one", "Halbarad", 156, 140, 3000);
                    Hours(2);
                    int first = Of(Told(), "Halbarad");
                    foreach (int night in new[] { 10, 11, 8 })
                    {
                        _hidden.Add("p_one");
                        Hours(night);
                        _hidden.Clear();
                        Hours(night == 11 ? 1 : 5);
                    }
                    List<string> told = Told();
                    Check(first == 1 && told.Count == 0 && Runs(id), "watch.gone: " + (lord ? "a lord" : "an army") + " he told of is out of sight for 10, 11 and 8 hours and back near his post in between: it is neither reported gone nor told of anew (" + Say(told) + ")");
                }
                // beaten or taken: at once
                foreach (bool lord in new[] { false, true })
                {
                    AtPost(("also_lords", lord ? 1 : 0));
                    PartyRow lost = lord ? Enemy("one", "Halbarad", 156, 140, 3000) : Army("one", "Halbarad", 156, 140, 3000);
                    Army("two", "Theoden", 150, 149, 1500);
                    Hours(3);
                    Told();
                    _parties.Remove(lost);
                    Hours(2);
                    List<string> told = Told();
                    Hours(24);
                    int more = Told().Count;
                    Check(told.Count == 1 && Of(told, "Halbarad") == 1 && Of(told, "Theoden") == 0 && more == 0, "watch.gone: " + (lord ? "a lord" : "an army") + " he told of is beaten or taken: the agent is told at once, not twelve hours later, and only once (" + Say(told) + "; " + more + " later)");
                }

                // gone, and later near again: told of again, and again when it goes
                foreach (bool lord in new[] { false, true })
                {
                    int id = AtPost(("also_lords", lord ? 1 : 0));
                    PartyRow back = lord ? Enemy("one", "Halbarad", 156, 140, 3000) : Army("one", "Halbarad", 156, 140, 3000);
                    Hours(2);
                    _hidden.Add("p_one");
                    Hours(14);
                    int first = Of(Told(), "Halbarad");
                    // seen again, but far off: nothing yet
                    back.X = 190;
                    _hidden.Clear();
                    Hours(3);
                    int far = Told().Count;
                    back.X = 156;
                    if (lord) back.Strength = 2500; else back.ArmyStrength = 2500;
                    Hours(3);
                    List<string> again = Told();
                    _hidden.Add("p_one");
                    Hours(14);
                    List<string> last = Told();
                    Check(first == 2 && far == 0 && again.Count == 1 && Of(again, "Halbarad") == 1 && Has(again[0], 2500) && last.Count == 1 && Of(last, "Halbarad") == 1 && Runs(id), "watch.tells: " + (lord ? "a lord" : "an army") + " he told of goes out of sight for 14 hours and later comes near again: the agent is told of it again, once, with the 2,500 it has now, not while it is still far off, and once more when it goes out of sight ("
                          + first + " messages the first time, " + far + " while far off; " + Say(again) + "; then " + Say(last) + ")");
                }

                // one he never told of
                AtPost();
                Army("out", "Denethor", 150, 100, 5000);
                Enemy("lone", "Eomer", 153, 140);
                Hours(3);
                _hidden.Add("p_out");
                _hidden.Add("p_lone");
                Hours(16);
                all = Told();
                Check(all.Count == 0, "watch.tells-gone: an army that never came near, or a lord the order didn't ask for, goes out of sight without a word (" + Say(all) + ")");

                // single lords, when the order asks for them
                AtPost(("also_lords", 1));
                Enemy("lone", "Eomer", 153, 140, 910);
                Enemy("lone2", "Imrahil", 150, 147, 620);
                Hours(4);
                Told();
                _hidden.Add("p_lone");
                Hours(14);
                all = Told();
                Check(Of(all, "Eomer") == 1 && Of(all, "Imrahil") == 0, "watch.tells-gone: with also_lords 1, one of two lords he told of goes out of sight: the agent is told, once (" + Say(all) + ")");
                _hidden.Add("p_lone2");
                Hours(14);
                all = Told();
                Check(Of(all, "Imrahil") == 1 && Of(all, "Eomer") == 0, "watch.tells-gone: and then of the other (" + Say(all) + ")");
            }
        }
    }
}
