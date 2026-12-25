using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit order-defend (ontology/units.yaml): a lord guards a holding of ours and its villages. Written from the unit's entries and the contract
        /// (ontology/contracts/last-three-orders.md) alone, without reading the order's file; each check begins with the id of the entry it tests, or with "contract". What holds under any
        /// order (help, a lord's own food, leaving a weak place) is order-any's and stays out of the way here: nobody else fights, and he has food for a month.
        /// </summary>
        private static void OrderDefendTests(string root)
        {
            Library.SwapForTest("defend", null);   // the one that ships
            double danger = Library.DangerHours.Default;
            var moveSink = Runner.MoveSink;
            var releaseSink = Runner.ReleaseSink;
            var thenSink = Runner.ThenSink;
            var nextSink = Runner.NextSink;
            Runner.Reset();
            Brain.Get("orcs").Hideouts.Clear();
            try { new GuardBench().Run(); }
            catch (Exception e) { Check(false, "the guard order's checks ended early: " + e); }
            finally
            {
                Runner.Reset();
                Brain.Get("orcs").Hideouts.Clear();
                Runner.MoveSink = moveSink;
                Runner.ReleaseSink = releaseSink;
                Runner.ThenSink = thenSink;
                Runner.NextSink = nextSink;
                Library.DangerHours.Default = danger;
            }
        }

        /// <summary>
        /// Lords of the orcs who guard Orc Castle (100, 100), with Orc Village ten units from it and Orc Hamlet eighteen; Orc Keep is forty to the east. An hour at a time: a lord who
        /// rides somewhere is there after some hours, stands inside, and his moves are noted with their hour.
        /// </summary>
        private sealed class GuardBench
        {
            private const string Castle = "castle_orc", Village = "village_orc", Hamlet = "village_far", Keep = "castle_two";
            private sealed class Did1 { public int Id; public double Hour; public Move Move; }

            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly List<Did1> _moves = new List<Did1>();
            private readonly Dictionary<int, JObject> _then = new Dictionary<int, JObject>();
            private readonly Dictionary<int, PartyRow> _riders = new Dictionary<int, PartyRow>();   // the lords who really ride
            private readonly Dictionary<int, double> _since = new Dictionary<int, double>();          // since when each has his present move
            private readonly List<string> _freed = new List<string>();
            private readonly List<HideoutRow> _hideouts = new List<HideoutRow>();
            private double _hour = 500000, _start;
            private int _id = 9500, _read, _leg = 2;
            private bool _seen;
            private Action<Snapshot> _more;

            // ---------- the world ----------

            private PartyRow Party(string id, string name, string faction, double strength, double x, double y, float speed = 4)
            {
                var p = new PartyRow
                {
                    Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = (int)strength, SizeLimit = (int)strength, Strength = (float)strength, Speed = speed, FoodDays = 30, FoodItems = 20,
                    FoodEats = 5, Gold = 50000, X = (float)x, Y = (float)y, Doing = "Hold", Spottable = true
                };
                _parties.Add(p);
                _seen = false;
                return p;
            }

            private PartyRow Ours(string id, string name, double strength, double x = 100, double y = 100) { PartyRow p = Party(id, name, "orcs", strength, x, y); if (x == 100 && y == 100) p.InSettlement = Castle; return p; }
            private PartyRow Enemy(string id, string name, double strength, double hours, double bearing = 90, float speed = 4) => Away(Party(id, name, "player_k", strength, 0, 0, speed), hours, bearing);
            private PartyRow Band(string id, string name, double strength, double hours, double bearing = 0) { PartyRow p = Away(Party(id, name, "stalkers", strength, 0, 0), hours, bearing); p.Kind = "bandit"; p.Leader = null; return p; }

            /// <summary>A bandit hideout, seen by one of ours.</summary>
            private HideoutRow Hideout(string id, double strength, double x, double y)
            {
                var h = new HideoutRow { Id = "hideout_" + id, Name = "the bandit hideout near Orc Village", X = (float)x, Y = (float)y, Bands = 3, Men = (int)strength, Strength = (float)strength, Faction = "looters" };
                _hideouts.Add(h);
                Brain.Get("orcs").Hideouts[h.Id] = new KeyValuePair<double, HideoutRow>(_hour, h);   // one of ours has seen it already
                _seen = false;
                return h;
            }

            private Snapshot Picture()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-guard";
                foreach (string kin in new[] { "stalkers", "looters" })
                {
                    s.Factions[kin] = new FactionRow { Id = kin, Name = kin, AtWar = { "orcs", "player_k" } };
                    s.FactionNames[kin] = kin;
                    s.HostileToWatched.Add(kin);
                    s.HostileToPlayer.Add(kin);
                }
                Add(s, new SettlementRow { Id = Hamlet, Name = "Orc Hamlet", Kind = "village", Faction = "orcs", X = 84, Y = 108, Militia = 20, Bound = Castle, VillageState = "Normal" });
                s.InspectedByWatched.Add(Hamlet);
                foreach (string id in new[] { Castle, Keep }) { SettlementRow c = s.SettlementById[id]; c.Food = 400; c.FoodCap = 400; c.FoodPerDay = 30; }
                foreach (HideoutRow h in _hideouts) { s.Hideouts.Add(h); s.HideoutById[h.Id] = h; }
                s.WatchedHideouts = _hideouts.ToDictionary(h => h.Id, h => "Bolg");
                _more?.Invoke(s);
                return s;
            }

            private World Now() => Runner.WorldFor(Picture());

            private void Look()
            {
                Diag.Hours = _hour;
                Brain.Decide(Picture());
                _seen = true;
            }

            /// <summary>So many hours go by. Whoever rides to a place is inside it after _leg hours, unless he is told to stay on the road.</summary>
            private void Hours(int n)
            {
                for (; n > 0; n--)
                {
                    _hour++;
                    foreach (KeyValuePair<int, PartyRow> r in _riders)
                    {
                        if (!(Last(r.Key) is Move m)) continue;
                        bool rides = m.Place != null && (m.Verb == "goto" || m.Verb == "enter" || m.Verb == "supply");
                        if (rides && _hour - _since[r.Key] >= _leg) Stand(r.Value, m.Place);
                        else if (!rides && m.Verb != "hold" && m.Verb != "recruit" || rides && r.Value.InSettlement != m.Place) r.Value.InSettlement = null;
                    }
                    Look();
                }
            }

            private void Stand(PartyRow p, string place)
            {
                SettlementRow at = Picture().SettlementById[place];
                p.X = at.X;
                p.Y = at.Y;
                p.InSettlement = place;
            }

            /// <summary>Another day, long after the last one, with nobody about. Always six in the morning, so that a way takes as long every time.</summary>
            private void Fresh()
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;
                _start = _hour;
                _more = null;
                _leg = 2;
                _parties.Clear();
                _hideouts.Clear();
                _riders.Clear();
                Brain.Get("orcs").Hideouts.Clear();
                Look();
                _then.Clear();
                Told();
                _moves.Clear();
            }

            /// <summary>Put where he needs so many hours to a spot by the march clock, in a direction (degrees from the east).</summary>
            private PartyRow Away(PartyRow p, double hours, double bearing, double x = 100, double y = 100)
            {
                double dx = Math.Cos(bearing * Math.PI / 180), dy = Math.Sin(bearing * Math.PI / 180), near = 0, far = 12 * hours * Math.Max(1, p.Speed / 4);
                for (int i = 0; i < 14; i++)
                {
                    double d = (near + far) / 2;
                    p.X = (float)(x + dx * d);
                    p.Y = (float)(y + dy * d);
                    if (Now().HoursTo(p, (float)x, (float)y) < hours) near = d; else far = d;
                }
                _seen = false;
                return p;
            }

            /// <summary>He heads for a holding to besiege it.</summary>
            private static void Marches(PartyRow p, string on, double x = 100, double y = 100) { p.Doing = "BesiegeSettlement"; p.TargetSettlement = on; p.Tx = (float)x; p.Ty = (float)y; }
            private static void Stops(PartyRow p) { p.Doing = "Hold"; p.TargetSettlement = null; p.Besieging = null; }

            /// <summary>A siege camp before a holding of ours.</summary>
            private PartyRow Camp(double strength, string at = Castle, string id = "camp", string name = "Boromir")
            {
                SettlementRow place = Picture().SettlementById[at];
                PartyRow c = Party(id, name, "player_k", strength, place.X + 1, place.Y + 1, 0.3f);
                c.Besieging = c.TargetSettlement = at;
                c.Doing = "BesiegeSettlement";
                _more += s => { if (_parties.Contains(c) && c.Besieging == at) { s.SettlementById[at].BesiegedBy = "player_k"; s.SettlementById[at].Besieger = c.Id; } };
                return c;
            }

            /// <summary>So strong are the garrison and the militia of a holding.</summary>
            private void Garrison(double strength, string at = Castle) => _more += s =>
            {
                SettlementRow c = s.SettlementById[at];
                c.Garrison = (int)strength;
                c.GarrisonStrength = (float)strength;
                c.Militia = 0;
                c.MilitiaStrength = 0;
            };

            // ---------- the orders ----------

            private int Guard(PartyRow lord, string[] loop = null, PartyRow[] group = null, JObject then = null, string at = Castle, bool rides = true, params (string Name, double Value)[] settings)
            {
                var o = new ToolOrder { Tool = "defend", Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = at, Realm = "orcs", Then = then };
                o.Places.AddRange(loop ?? new[] { at });
                if (group != null) o.Lords.AddRange(group.Where(g => g != lord).Select(g => g.Id));
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                if (!_seen) Look();
                _id++;
                if (rides) _riders[_id] = lord;
                Runner.Start(_id, o);
                return _id;
            }

            private int Simple(PartyRow lord, params (string Name, double Value)[] settings) => Guard(lord, null, null, null, Castle, true, settings);

            private static ToolInstance Run(int id) => Runner.All().FirstOrDefault(t => t.Id == id);
            private string NameOf(int id) => Run(id)?.Order.LordName ?? "?";
            private Move? Last(int id) => _moves.Any(m => m.Id == id) ? _moves.Last(m => m.Id == id).Move : (Move?)null;
            private bool Goes(int id, string verb, string party = null, string place = null) => Last(id) is Move m && m.Verb == verb && (party == null || m.Party == party) && (place == null || m.Place == place);
            private bool At(int id, PartyRow p) => Goes(id, "engage", p.Id);
            private bool Ever(int id, string verb, string party = null, string place = null, double from = 0) => _moves.Any(m => m.Id == id && m.Hour >= from && m.Move.Verb == verb && (party == null || m.Move.Party == party) && (place == null || m.Move.Place == place));
            /// <summary>He keeps to his loop: he rides to a stop, stands at it or takes its volunteers.</summary>
            private bool Loops(int id) => Last(id) is Move m && (m.Verb == "goto" || m.Verb == "hold" || m.Verb == "recruit");
            private static string Say(Move m) => m.Verb + " " + (m.Party ?? m.Place ?? (m.Verb == "toward" ? m.X.ToString("0") + "," + m.Y.ToString("0") : ""));
            private string Did(params int[] ids) => string.Join("; ", ids.Select(id => NameOf(id) + ": " + string.Join(", ", _moves.Where(m => m.Id == id).Select(m => "h" + N(m.Hour - _start) + " " + Say(m.Move).Trim()).DefaultIfEmpty("nothing"))));
            private static string N(double d) => double.IsNaN(d) ? "none" : Math.Round(d, 2).ToString(CultureInfo.InvariantCulture);
            private static string Show(JObject then) => then == null ? "nothing" : then.ToString(Newtonsoft.Json.Formatting.None);
            private JObject Then(int id) => _then.TryGetValue(id, out JObject t) ? t : null;
            private static bool OnGuard(JObject then, string not = Castle) => then != null && (string)then["do"] == "defend" && (string)then["at"] != not;

            private List<string> Told()
            {
                Files.FlushAll();
                string all = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl"));
                string fresh = all.Length > _read ? all.Substring(_read) : "";
                _read = all.Length;
                return fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Where(j => (string)j["kind"] == "tool").Select(j => (string)j["text"]).ToList();
            }

            private static string Words(IEnumerable<string> told) => told.Any() ? "told: " + string.Join(" / ", told) : "told nothing";

            private void Expect(bool ok, string what, string found) => Check(ok, what + " (" + found + ")");

            public void Run()
            {
                Runner.MoveSink = (id, m) =>
                {
                    bool same = Last(id) is Move was && was.Verb == m.Verb && was.Place == m.Place && was.Party == m.Party;
                    _moves.Add(new Did1 { Id = id, Hour = _hour, Move = m });
                    if (!same) _since[id] = _hour;
                };
                Runner.ReleaseSink = (id, why) => _freed.Add(NameOf(id) + ": " + why);
                Runner.ThenSink = (id, then) => _then[id] = then;
                Runner.NextSink = (o, then) => _then[-1] = then;
                foreach (Action part in new Action[] { TheLoop, StopsLeftOut, TheGroup, TheBar, HowFar, WhomFirst, TheRuler, Hideouts, EnoughGo, LooksAgain, Chases, BehindWalls, SightLost, BreaksASiege, NotFit, InsideWhenItBegins,
                                                       Shelters, WhereHeShelters, ComesOut, OutTogether, StandsASiege, CantGetIn, MovesOn, MovesOnFromShelter, NowhereBetter, NowhereBetterOnce, NoWayToAny, OverWithNowhereToGuard, Food, FoodNotWorth, MarketTooFar, WhoMarches, SameHours, RideToTheCamp, WhatComesFirst, HoldingLost, Idle, AfterALoad })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: the guard order's checks in " + part.Method.Name + " ended with " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
                }
                Check(_freed.Count == 0, "orders.over: in all of this no guard was handed back to the game (" + (_freed.Count == 0 ? "none" : string.Join("; ", _freed.Distinct())) + ")");
            }

            // ---------- the loop ----------

            /// <summary>The stops he rode to, in order, each with the hour he set out for it.</summary>
            private List<(string Place, double Hour)> Stops(int id)
            {
                var stops = new List<(string, double)>();
                foreach (Did1 m in _moves.Where(m => m.Id == id && m.Move.Verb == "goto"))
                    if (stops.Count == 0 || stops[stops.Count - 1].Item1 != m.Move.Place) stops.Add((m.Move.Place, m.Hour - _start));
                return stops;
            }
            private static string Say(IEnumerable<(string Place, double Hour)> stops) => string.Join(", ", stops.Select(s => s.Place + " from hour " + N(s.Hour)).DefaultIfEmpty("no stop"));

            private void TheLoop()
            {
                string[] all = { Castle, Village, Hamlet };
                ToolDef def = Library.Get("defend");
                Check(def != null && def.Valid && def.PlacesDefault == "at_and_villages" && def.Lords, "guard.loop: the order takes a group and a loop, and one that names no loop gets the holding and its villages (" + string.Join("; ", def?.Problems ?? new List<string> { "no such order" }) + ")");
                foreach (var (name, value) in new[] { ("reach_hours", 10.0), ("stay_hours", 1), ("start_stop", 0), ("turn", 0), ("strike_below", 0.75), ("shelter_at", 1.2), ("days", 10), ("enough", 2), ("stay_inside", 0), ("idle_days", 4) })
                {
                    Fresh();
                    int id = Simple(Ours("me", "Grishnakh", 1000));
                    double has = Run(id) != null && Run(id).Settings.TryGetValue(name, out double v) ? v : double.NaN;
                    Check(Math.Abs(has - value) < 1e-9, "contract, options: " + name + " is " + N(value) + " when the order says nothing (" + N(has) + ")");
                }

                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 1000, 118, 100);
                int loop = Guard(me, all);
                Hours(24);
                var stops = Stops(loop);
                Expect(stops.Count >= 5 && stops.Take(5).Select(s => s.Place).SequenceEqual(new[] { Castle, Village, Hamlet, Castle, Village }), "guard.rides-loop: he rides from stop to stop in the order of his loop, and round again", Say(stops) + "; " + Did(loop));
                Check(!Told().Any(t => t.Contains("Grishnakh")), "guard.tells: and nobody is told of his rounds");

                // how long he stays at a stop: he is there two hours after he set out for it
                foreach (var (stay, least, most) in new[] { (1.0, 3, 5), (3, 5, 7), (8, 10, 12) })
                {
                    Fresh();
                    me = Ours("me", "Grishnakh", 1000, 118, 100);
                    loop = Guard(me, all, null, null, Castle, true, ("stay_hours", stay));
                    _more = s => { };
                    me.Offers = all.ToDictionary(p => p, p => 5);   // there are always more volunteers, so nothing sends him on sooner
                    Hours(40);
                    stops = Stops(loop);
                    double[] legs = stops.Zip(stops.Skip(1), (a, b) => b.Hour - a.Hour).ToArray();
                    Expect(legs.Length >= 2 && legs.All(l => l >= least && l <= most), "guard.stay-hours: told to stay " + N(stay) + " hours at each stop, two hours' ride apart, he sets out again " + least + " to " + most + " hours after he set out for it", "after " + string.Join(", ", legs.Select(N)));
                }

                // volunteers
                Fresh();
                me = Ours("me", "Grishnakh", 1000, 118, 100);
                me.SizeLimit = 2000;
                me.Offers = new Dictionary<string, int> { [Castle] = 0, [Village] = 5, [Hamlet] = 3 };
                loop = Guard(me, all);
                Hours(16);
                Expect(Ever(loop, "recruit", null, Village) && Ever(loop, "recruit", null, Hamlet), "guard.rides-loop: he takes the volunteers at each stop that has some", Did(loop));

                // where he begins
                foreach (var (start, first) in new[] { (0.0, Castle), (1, Village), (2, Hamlet) })
                {
                    Fresh();
                    loop = Guard(Ours("me", "Grishnakh", 1000, 118, 100), all, null, null, Castle, true, ("start_stop", start));
                    Hours(1);
                    Expect(Stops(loop).FirstOrDefault().Place == first, "guard.start-stop: told to begin at stop " + N(start) + " of three, counted from 0, he rides to " + first + " first", Did(loop));
                }
                Fresh();
                loop = Guard(Ours("me", "Grishnakh", 1000, 118, 100), all, null, null, Castle, true, ("start_stop", 7));
                Hours(20);
                Expect(Run(loop) != null && Stops(loop).Select(s => s.Place).Distinct().Count() == 3, "guard.start-stop: a number beyond the last stop doesn't stop him: he rides his whole loop", Did(loop));
                foreach (int start in new[] { 1, 2, 9 })
                {
                    Fresh();
                    me = Ours("me", "Grishnakh", 1000, 118, 100);
                    me.SizeLimit = 2000;
                    me.Offers = new Dictionary<string, int> { [Castle] = 5 };
                    loop = Guard(me, new[] { Castle }, null, null, Castle, true, ("start_stop", start));
                    Hours(12);
                    Expect(Run(loop) != null && Stops(loop).FirstOrDefault().Place == Castle && Loops(loop) && Ever(loop, "recruit", null, Castle), "guard.start-stop: a loop of one stop, and the order says to begin at stop " + start + ": he rides to the one there is and guards from it", Did(loop));
                }
            }

            private void StopsLeftOut()
            {
                string[] all = { Castle, Village, Hamlet };
                // one he can't reach
                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 1000, 118, 100);
                int id = Guard(me, all);
                _leg = 1000;   // he never gets there
                Hours(46);
                bool still = Goes(id, "goto", null, Castle);
                Hours(4);
                Expect(still && Goes(id, "goto", null, Village), "guard.leg-hours: he can't reach the castle: he tries for two days, then rides for the next stop", (still ? "" : "he gave up too soon; ") + Did(id));

                // besieged or lost while he rides there
                foreach (string why in new[] { "is lost", "is besieged" })
                {
                    Fresh();
                    me = Ours("me", "Grishnakh", 1000, 135, 100);
                    string[] loop = { Castle, Keep, Village };
                    id = Guard(me, loop, null, null, Castle, true, ("start_stop", 1), ("strike_below", 0.1), ("shelter_at", 5));
                    _leg = 6;
                    Hours(2);
                    still = Goes(id, "goto", null, Keep);
                    if (why == "is lost") _more = s => s.SettlementById[Keep].Faction = "player_k"; else Camp(600, Keep);
                    Hours(2);
                    double from = _hour + 1;
                    bool next = Goes(id, "goto", null, Village);
                    _leg = 1;
                    Hours(20);
                    Expect(still && next && !Ever(id, "goto", null, Keep, from), "contract, defend: a stop of his loop " + why + " while he rides there: he leaves it out at once, and on his next rounds too", (still ? "" : "he wasn't on his way there; ") + Did(id));
                }
            }

            private void TheGroup()
            {
                string[] all = { Castle, Village };
                // they wait for each other
                foreach (var (late, waits) in new[] { (4, true), (30, false) })
                {
                    Fresh();
                    PartyRow a = Ours("a", "Grishnakh", 700), b = Ours("b", "Lagduf", 700, 100, 130);
                    var both = new[] { a, b };
                    a.Offers = b.Offers = new Dictionary<string, int> { [Castle] = 9, [Village] = 9 };
                    int one = Guard(a, all, both, null, Castle, true, ("turn", 0)), two = Guard(b, all, both, null, Castle, false, ("turn", 1));
                    for (int h = 0; h < 24; h++) { if (h == late) { Stand(b, Castle); } Hours(1); if (Goes(one, "goto", null, Village)) break; }
                    double left = _hour - _start;
                    Expect(Goes(one, "goto", null, Village) && (waits ? left >= late && left <= late + 4 : left >= 8 && left <= 12), "guard.group-wait: the other lord of his group " + (waits ? "comes to the castle after " + late + " hours: he waits for him there, and then rides on"
                           : "doesn't come: he waits for him eight hours, no longer"), "he left after " + N(left) + " hours; " + Did(one));
                }

                // who takes the volunteers
                Fresh();
                PartyRow x = Ours("a", "Grishnakh", 700), y = Ours("b", "Lagduf", 700);
                x.SizeLimit = y.SizeLimit = 2000;
                x.Offers = new Dictionary<string, int> { [Castle] = 9, [Village] = 9 };
                y.Offers = new Dictionary<string, int> { [Castle] = 9, [Village] = 9 };
                var pair = new[] { x, y };
                int first = Guard(x, all, pair, null, Castle, true, ("turn", 0)), second = Guard(y, all, pair, null, Castle, true, ("turn", 1));
                Hours(24);
                List<(string Who, string Place)> took = new List<(string, string)>();
                foreach (Did1 m in _moves.Where(m => m.Move.Verb == "recruit"))
                {
                    var t = (m.Id == first ? "first" : "second", m.Move.Place);
                    if (took.Count == 0 || took[took.Count - 1] != t) took.Add(t);
                }
                Expect(took.Count >= 2 && took[0] == ("first", Castle) && took[1] == ("second", Village) && took.Zip(took.Skip(1), (p, q) => p.Who != q.Who && p.Place != q.Place).All(ok => ok),
                       "guard.takes-turns: two lords ride the loop together: the one with turn 0 takes the volunteers at the first stop, the other at the second, and so on in turn", string.Join(", ", took.Select(t => t.Who + " at " + t.Place)) + "; " + Did(first, second));

                // nothing left to take: on after an hour, however long they were to stay
                foreach (bool some in new[] { false, true })
                {
                    Fresh();
                    x = Ours("a", "Grishnakh", 700);
                    y = Ours("b", "Lagduf", 700);
                    x.SizeLimit = y.SizeLimit = 2000;
                    x.Offers = new Dictionary<string, int> { [Castle] = 0, [Village] = 0 };
                    y.Offers = new Dictionary<string, int> { [Castle] = some ? 6 : 0, [Village] = 0 };
                    pair = new[] { x, y };
                    first = Guard(x, all, pair, null, Castle, true, ("turn", 0), ("stay_hours", 10));
                    second = Guard(y, all, pair, null, Castle, true, ("turn", 1), ("stay_hours", 10));
                    Hours(6);
                    bool one = Ever(first, "goto", null, Village), two = Ever(second, "goto", null, Village);
                    Expect(some ? !one && !two : one && two, "guard.rides-on: told to stay ten hours at each stop, and " + (some ? "one of the two still has volunteers to take here: they stay" : "neither has a volunteer left to take here: they ride on after an hour"), Did(first, second));
                }
            }

            // ---------- strikes ----------

            /// <summary>Grishnakh, 1,000, stands in the castle he guards. Whom does he go at within four hours? foe null: nobody, he keeps to his loop.</summary>
            private void Strikes(string entry, string what, Action who, string foe, params (string Name, double Value)[] settings)
            {
                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 1000);
                int id = Simple(me, settings);
                Hours(1);
                who();
                Hours(3);
                List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                bool ok = foe == null ? !Ever(id, "engage") && Loops(id) : Ever(id, "engage", foe) && _moves.First(m => m.Id == id && m.Move.Verb == "engage").Move.Party == foe;
                Expect(ok, entry + ": a guard of 1,000; " + what + ": he " + (foe == null ? "keeps to his loop" : "strikes " + (_parties.FirstOrDefault(p => p.Id == foe)?.Name ?? foe)), Did(id));
                if (foe != null && ok) Expect(told.Count == 0, "guard.tells: the agent isn't told when he strikes; " + what, Words(told));
            }

            private void TheBar()
            {
                Strikes("guard.strikes", "an enemy lord of 600 four hours off", () => Enemy("a", "Theoden", 600, 4), "p_a");
                Strikes("guard.strike-below", "an enemy lord of 720", () => Enemy("a", "Theoden", 720, 4), "p_a");
                Strikes("guard.strike-below", "an enemy lord of 800", () => Enemy("a", "Theoden", 800, 4), null);
                Strikes("guard.strike-below", "an enemy lord of 800, his bar 0.9", () => Enemy("a", "Theoden", 800, 4), "p_a", ("strike_below", 0.9));
                Strikes("guard.strike-below", "an enemy lord of 500, his bar 0.4", () => Enemy("a", "Theoden", 500, 4), null, ("strike_below", 0.4));
                Strikes("orders.odds", "an enemy lord of 500 and another of 500 two hours from that one, who could join him", () => { Enemy("a", "Theoden", 500, 4, 90); Enemy("b", "Boromir", 500, 5, 95); }, null);
                Strikes("guard.strikes", "a band of 600", () => Band("a", "Mirkwood Stalkers", 600, 4), "p_a");
                Strikes("guard.strikes", "a band of 900", () => Band("a", "Mirkwood Stalkers", 900, 4), null);
                Strikes("orders.bandit-fight", "a band of 600 and an enemy lord of 900 beside it, who never fight side by side", () => { Band("a", "Mirkwood Stalkers", 600, 4, 90); Enemy("b", "Boromir", 900, 4, 92); }, "p_a");
                Strikes("guard.strikes", "an enemy lord of 100 inside Fornost, his own castle", () => { PartyRow e = Enemy("a", "Theoden", 100, 4); e.InSettlement = "castle_men"; e.X = 170; e.Y = 100; }, null, ("reach_hours", 40));
            }

            private void HowFar()
            {
                Strikes("guard.reach", "an enemy lord of 300 eight hours off, who stands there", () => Enemy("a", "Theoden", 300, 8), "p_a");
                Strikes("guard.reach", "an enemy lord of 300 thirteen hours off", () => Enemy("a", "Theoden", 300, 13), null);
                Strikes("guard.reach", "an enemy lord of 300 eight hours off, his reach 5 hours", () => Enemy("a", "Theoden", 300, 8), null, ("reach_hours", 5));
                Strikes("guard.reach", "an enemy lord of 300 sixteen hours off, his reach 20 hours", () => Enemy("a", "Theoden", 300, 16), "p_a", ("reach_hours", 20));
                Strikes("guard.strikes", "an enemy lord of 300 five hours off who rides away much faster than he can", () => { PartyRow e = Enemy("a", "Theoden", 300, 5, 90, 9); e.Doing = "GoToPoint"; e.Tx = e.X; e.Ty = e.Y + 300; }, null);

                // out of his area he looks for nobody: his area is round the holding, or the stop he is at or rides to
                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 1000, 100, 190);
                int id = Guard(me, null, null, null, Castle, false);
                Hours(1);
                PartyRow near = Party("a", "Theoden", "player_k", 300, 100, 198);
                Hours(3);
                Expect(!Ever(id, "engage") && Goes(id, "goto", null, Castle), "guard.strikes: on his way to the castle from more than a day off, he passes an enemy of 300: not in his area yet, so he rides on", Did(id));
                me.Y = 125;
                near.Y = 130;
                Hours(3);
                Expect(At(id, near), "guard.strikes: and strikes him once they are both near the castle", Did(id));

                // the enemy is in his area, he himself isn't yet
                Fresh();
                me = Ours("me", "Grishnakh", 1000, 100, 162);
                id = Guard(me, null, null, null, Castle, false);
                Hours(1);
                near = Party("a", "Theoden", "player_k", 300, 100, 140);
                Hours(3);
                bool passes = !Ever(id, "engage");
                me.Y = 130;
                near.Y = 125;
                Hours(3);
                Expect(passes && At(id, near), "guard.strikes: an enemy of 300 stands in his area, but he himself is still outside it: only once he is inside does he strike him", (passes ? "" : "he struck from outside; ") + Did(id));

                // the stop he is at counts as well as the holding
                Fresh();
                me = Ours("me", "Grishnakh", 1000, 140, 100);
                me.InSettlement = Keep;
                id = Guard(me, new[] { Castle, Keep }, null, null, Castle, true, ("start_stop", 1), ("reach_hours", 4), ("stay_hours", 12));
                Hours(1);
                PartyRow by = Party("a", "Theoden", "player_k", 300, 148, 100);
                Hours(2);
                Expect(At(id, by), "guard.area: at a stop of his loop far from the holding he strikes an enemy near that stop", Did(id));
            }

            private void WhomFirst()
            {
                Strikes("guard.whom-first", "one enemy lord of 600 and another of 300, far apart", () => { Enemy("a", "Theoden", 600, 3, 90); Enemy("b", "Boromir", 300, 6, 270); }, "p_b");
                Strikes("guard.whom-first", "one of 300 whom one of 350 could join, and one of 450 alone on the other side: the weakest is the one who is weakest together with his friends", () => { Enemy("a", "Theoden", 300, 6, 90); Enemy("c", "Imrahil", 350, 7, 93); Enemy("b", "Boromir", 450, 7, 270, 2); }, "p_b", ("reach_hours", 8));
                Strikes("guard.whom-first", "an enemy lord of 600 and a band of 100: the lord first", () => { Enemy("a", "Theoden", 600, 4, 90); Band("b", "Mirkwood Stalkers", 100, 2, 270); }, "p_a");
                Strikes("guard.whom-first", "bands of 500 and of 200", () => { Band("a", "Mirkwood Stalkers", 500, 2, 90); Band("b", "More Stalkers", 200, 6, 270); }, "p_b");
                Strikes("guard.whom-first", "a hideout of 300 and a band of 100: the hideout first", () => { Hideout("a", 300, 108, 92); Band("b", "Mirkwood Stalkers", 100, 2, 180); }, "hideout_a");
                Strikes("guard.whom-first", "an enemy lord of 900, too strong for him, and a band of 200: the band", () => { Enemy("a", "Theoden", 900, 8, 90, 2); Band("b", "Mirkwood Stalkers", 200, 3, 270); }, "p_b");
                Strikes("guard.next-weakest", "the weakest enemy lord, 100, is thirty hours off, and one of 400 four hours off: that one", () => { Enemy("b", "Boromir", 100, 30, 270); Enemy("a", "Theoden", 400, 4, 90); }, "p_a");
                Strikes("guard.next-weakest", "the three weakest bands are far outside his area, and a fourth is near: the near one", () => { Band("b", "One", 50, 30, 270); Band("c", "Two", 60, 30, 180); Band("d", "Three", 70, 30, 225); Band("a", "Four", 300, 4, 90); }, "p_a");

                // the weakest is one he leaves alone for a while
                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 1000);
                int id = Simple(me);
                Hours(1);
                PartyRow weak = Enemy("a", "Theoden", 100, 5, 90), other = Enemy("b", "Boromir", 400, 8, 270);
                Hours(1);
                bool went = At(id, weak);
                for (int h = 0; h < 14 && !Ever(id, "engage", other.Id); h++) { weak.Y += 4; me.Y += 3; Hours(1); if (!At(id, weak)) break; }   // it runs from him and never gets nearer
                me.X = 100;
                me.Y = 100;
                Hours(3);
                Expect(went && At(id, other), "guard.next-weakest: he has given up the chase of the weakest, whom he now leaves alone: he goes at the next weakest", (went ? "" : "he never went at the weakest; ") + Did(id));
            }

            private void TheRuler()
            {
                // Azog, our ruler, goes at somebody himself; how far from the castle, and how strong that one is
                void Ruler(string what, double foe, double hours, bool joins, bool weaker = false, params (string Name, double Value)[] settings)
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000);
                    int id = Simple(me, settings);
                    Hours(1);
                    PartyRow prey = Enemy("prey", "Denethor", foe, hours), azog = Away(Party("azog", "Azog", "orcs", 1000, 0, 0), hours + 1, 90);
                    azog.Doing = "EngageParty";
                    azog.TargetParty = prey.Id;
                    prey.Speed = 2;
                    if (weaker) Enemy("weak", "Boromir", 100, 3, 270);
                    _more = s => s.Clans.Add(new ClanRow { Id = "clan_azog", Name = "Azog's own", Leader = azog.Leader, Ruler = true });
                    Hours(3);
                    Expect(_moves.FirstOrDefault(m => m.Id == id && m.Move.Verb == "engage")?.Move.Party == (joins ? prey.Id : weaker ? "p_weak" : null), "guard.ruler: a guard of 1,000, and his ruler with 1,000 goes at Denethor, " + what + ": he " + (joins ? "joins him" : "doesn't"), Did(id));
                }
                Ruler("who has 1,100 and is five hours from the castle", 1100, 5, true);
                Ruler("who has 1,000 and is five hours off, though a lord of 100 is nearer", 1000, 5, true, true);
                Ruler("who has 1,800, too many for both by his bar", 1800, 5, false);
                Ruler("who has 1,100 and is forty hours off", 1100, 40, false);
                // farther from the castle than he would strike anybody else, but within his own reach: 13 hours out he comes on an enemy 20 hours from the castle
                foreach (bool ruler in new[] { true, false })
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, 100, 143);
                    int id = Guard(me, null, null, null, Castle, false);
                    Hours(1);
                    PartyRow prey = Party("prey", "Denethor", "player_k", ruler ? 1100 : 500, 100, 166, 2);
                    if (ruler)
                    {
                        PartyRow azog = Party("azog", "Azog", "orcs", 1000, 100, 176);
                        azog.Doing = "EngageParty";
                        azog.TargetParty = prey.Id;
                        _more = s => s.Clans.Add(new ClanRow { Id = "clan_azog", Name = "Azog's own", Leader = azog.Leader, Ruler = true });
                    }
                    Hours(3);
                    Expect(At(id, prey) == ruler, "guard.ruler: he is 43 from the castle, and Denethor 66, outside his area but in his reach: " + (ruler ? "his ruler goes at Denethor, so he joins him" : "nobody goes at Denethor, who has only 500, and he lets him be"), Did(id));
                }
            }

            private void Hideouts()
            {
                Strikes("guard.hideout", "a hideout of 300 four hours off, and nobody about", () => Hideout("a", 300, 108, 92), "hideout_a");
                Strikes("guard.hideout", "a hideout of 900", () => Hideout("a", 900, 108, 92), null);
                Strikes("guard.hideout", "a hideout of 300 thirty hours off", () => Hideout("a", 300, 190, 60), null);
                Strikes("guard.hideout", "a hideout of 300, and an enemy lord of 900 sixteen hours from the castle, within twice his reach", () => { Hideout("a", 300, 108, 92); Enemy("b", "Boromir", 900, 16, 90, 2); }, null);
                Strikes("guard.hideout", "a hideout of 300, and an enemy lord of 900 thirty hours from the castle", () => { Hideout("a", 300, 108, 92); Enemy("b", "Boromir", 900, 30, 90); }, "hideout_a");
                Strikes("guard.whom-first", "hideouts of 400 and 200: the weaker one", () => { Hideout("a", 400, 106, 95); Hideout("b", 200, 88, 90); }, "hideout_b");
            }

            private void EnoughGo()
            {
                // guards at different distances from an enemy; who goes at him?
                void Go(string what, double foe, double[] strengths, double[] hours, bool[] go, params (string Name, double Value)[] settings)
                {
                    Fresh();
                    string[] names = { "Grishnakh", "Lagduf", "Radbug", "Muzgash" };
                    PartyRow enemy = Party("foe", "Theoden", "player_k", foe, 100, 112, 1);
                    _parties.Remove(enemy);
                    PartyRow[] p = strengths.Select((s, i) => Away(Party("g" + i, names[i], "orcs", s, 0, 0), hours[i], 200 + 40 * i, 100, 112)).ToArray();
                    int[] ids = p.Select(x => Guard(x, null, p, null, Castle, false, settings)).ToArray();
                    Hours(1);
                    _parties.Add(enemy);
                    Hours(2);
                    Expect(ids.Select((id, i) => At(id, enemy) == go[i]).All(ok => ok), "guard.enough-go: an enemy of " + foe + "; " + what, Did(ids));
                }
                Go("four guards of 500, one after another farther off: the nearest two are twice as strong, so the other two keep to their loop", 450, new double[] { 500, 500, 500, 500 }, new[] { 2.0, 3, 4, 5 }, new[] { true, true, false, false });
                Go("the same guards, the farthest named first", 450, new double[] { 500, 500, 500, 500 }, new[] { 5.0, 4, 3, 2 }, new[] { false, false, true, true });
                Go("the same guards, told that three times is enough: three go", 450, new double[] { 500, 500, 500, 500 }, new[] { 2.0, 3, 4, 5 }, new[] { true, true, true, false }, ("enough", 3));
                Go("together four of 300 are not twice as strong: all go", 700, new double[] { 300, 300, 300, 300 }, new[] { 2.0, 3, 4, 5 }, new[] { true, true, true, true });
                Go("one of 1,000 near by is enough alone", 400, new double[] { 1000, 500, 500 }, new[] { 2.0, 3, 4 }, new[] { true, false, false });
                Go("equally far off, the strongest goes first", 400, new double[] { 300, 900, 300 }, new[] { 3.0, 3, 3 }, new[] { false, true, false });
                // breaking a siege takes them all
                Fresh();
                PartyRow[] all = { Party("g0", "Grishnakh", "orcs", 1000, 110, 104), Party("g1", "Lagduf", "orcs", 1000, 110, 104), Party("g2", "Radbug", "orcs", 1000, 110, 104) };
                foreach (PartyRow g in all) g.InSettlement = Village;
                int[] run = all.Select(x => Guard(x, null, all, null, Castle, false, ("start_stop", 0))).ToArray();
                Hours(1);
                PartyRow camp = Camp(400);
                Hours(3);
                Expect(run.All(id => At(id, camp)), "guard.enough-go: a camp of 400 before the castle, and three guards of 1,000 outside: breaking a siege takes them all", Did(run));
            }

            private void LooksAgain()
            {
                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 1000);
                int id = Simple(me);
                Hours(1);
                PartyRow foe = Enemy("a", "Theoden", 900, 5, 90, 2);
                Hours(1);
                bool not = !Ever(id, "engage");
                foe.Strength = 300;
                foe.Men = 300;
                Hours(3);
                Expect(not && At(id, foe), "guard.look-again: an enemy of 900 is too strong for him; an hour later he has only 300 left: he looks at him again two hours after the first time, and strikes", (not ? "" : "he struck at once; ") + Did(id));

                // one who wasn't needed looks each hour
                Fresh();
                PartyRow a = Party("a", "Grishnakh", "orcs", 1000, 100, 106), b = Party("b", "Lagduf", "orcs", 1000, 100, 90);
                PartyRow[] both = { a, b };
                int one = Guard(a, null, both, null, Castle, false), two = Guard(b, null, both, null, Castle, false);
                Hours(1);
                foe = Party("foe", "Theoden", "player_k", 450, 100, 116, 1);
                Hours(1);
                bool spared = At(one, foe) && !Ever(two, "engage");
                foe.Strength = 700;
                foe.Men = 700;
                Hours(2);
                Expect(spared && At(one, foe) && At(two, foe), "contract, defend: one guard was enough against 450, and the other stayed; the enemy grows to 700: the other looks again each hour, and goes too", (spared ? "" : "it wasn't one alone at first; ") + Did(one, two));
            }

            // ---------- chases ----------

            /// <summary>Grishnakh, 1,000, has set out after an enemy of 500 five hours off.</summary>
            private int Chase(out PartyRow me, out PartyRow foe, double strength = 500, params (string Name, double Value)[] settings)
            {
                Fresh();
                me = Ours("me", "Grishnakh", 1000);
                int id = Guard(me, null, null, null, Castle, false, settings);
                Hours(1);
                foe = Enemy("a", "Theoden", strength, 5, 90, 3.9f);
                Hours(1);
                me.InSettlement = null;
                return id;
            }

            private void Chases()
            {
                // the odds change on the way
                foreach (var (grown, stops, bar) in new[] { (900.0, false, 0.75), (1200, true, 0.75), (1200, false, 1.3), (1400, true, 1.3) })
                {
                    int id = Chase(out PartyRow me, out PartyRow foe, 500, ("strike_below", bar), ("shelter_at", 5));
                    bool went = At(id, foe);
                    foe.Strength = (float)grown;
                    foe.Men = (int)grown;
                    for (int h = 0; h < 4; h++) { me.Y += 1; Hours(1); }
                    Expect(went && At(id, foe) != stops, "guard.weighs-again: he chases an enemy of 500, his bar for striking " + N(bar) + ", and that one grows to " + N(grown) + ": within three hours he weighs it again and " + (stops ? "breaks off" : "goes on, for the odds are still under the bar for breaking off"),
                           (went ? "" : "he never set out; ") + Did(id));
                    if (!stops || !went) continue;
                    // and then he leaves him alone for six hours, though the odds are good again
                    foe.Strength = 200;
                    foe.Men = 200;
                    double off = _moves.Last(m => m.Id == id && m.Move.Verb != "engage").Hour;
                    int n = _moves.Count;
                    while (_hour < off + 5) Hours(1);
                    bool alone = !_moves.Skip(n).Any(m => m.Id == id && m.Move.Verb == "engage");
                    Hours(5);
                    Expect(alone && At(id, foe), "guard.chase-ends: after breaking off he leaves that enemy alone for six hours, though he has only 200 left, and then goes at him again", (alone ? "" : "he went at him again too soon; ") + Did(id));
                }

                // never closer
                {
                    int id = Chase(out PartyRow me, out PartyRow foe);
                    bool went = At(id, foe);
                    int hours = 0;
                    for (; hours < 12 && At(id, foe); hours++) { double a = hours * 0.35; me.X = (float)(100 + 9 * Math.Sin(a)); me.Y = (float)(100 + 9 * Math.Cos(a)); foe.X = (float)(100 + 24 * Math.Sin(a)); foe.Y = (float)(100 + 24 * Math.Cos(a)); Hours(1); }   // round and round the castle
                    Expect(went && hours >= 5 && hours <= 8, "guard.chase-hours: the enemy circles the castle and he gets no closer: he gives up after six hours", (went ? "" : "he never set out; ") + "after " + hours + " hours; " + Did(id));
                    Expect(!Told().Any(t => t.Contains("Grishnakh")), "guard.tells: and nobody is told", Did(id));
                }

                // closer all the time: he goes on
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000), foe = null;
                    int id = Guard(me, null, null, null, Castle, false, ("reach_hours", 20));
                    Hours(1);
                    foe = Enemy("a", "Theoden", 500, 12, 90, 3.9f);
                    Hours(1);
                    me.InSettlement = null;
                    bool went = At(id, foe);
                    for (int h = 0; h < 9; h++) { me.Y += 1.5f; Hours(1); }
                    Expect(went && At(id, foe), "guard.chase-ends: he comes a little closer each hour: after nine hours he is still after him", (went ? "" : "he never set out; ") + Did(id));
                }

                // out of his area
                {
                    int id = Chase(out PartyRow me, out PartyRow foe);
                    bool went = At(id, foe);
                    int hours = 0;
                    for (; hours < 5 && At(id, foe); hours++) { me.Y += 16; foe.Y = me.Y + 12 - hours; Hours(1); }
                    Expect(went && !At(id, foe), "guard.chase-ends: the chase leads far away from the castle: he gives it up when it leaves his area", (went ? "" : "he never set out; ") + "at " + N(foe.Y - 100) + " from the castle; " + Did(id));
                }
            }

            /// <summary>The enemy he chases gets behind walls: that ends the chase, and he leaves him alone for the same six hours.</summary>
            private void BehindWalls()
            {
                int id = Chase(out PartyRow me, out PartyRow foe);
                bool went = At(id, foe);
                double x = foe.X, y = foe.Y;
                foe.X = 170;
                foe.Y = 100;
                foe.InSettlement = "castle_men";
                Hours(1);
                bool ends = !At(id, foe);
                Hours(1);
                double off = _hour;
                foe.InSettlement = null;
                foe.X = (float)x;
                foe.Y = (float)y;
                me.X = me.Y = 100;
                int n = _moves.Count;
                Hours(3);
                bool alone = !_moves.Skip(n).Any(m => m.Id == id && m.Move.Verb == "engage");
                Hours(5);
                Expect(went && ends && alone && At(id, foe), "contract, defend: the enemy he chases gets behind walls: the chase is over at once, he leaves him alone for six hours, though he comes out again sooner, and then goes at him again", (went ? "" : "he never set out; ") + (ends ? "" : "he didn't give up; ")
                       + (alone ? "" : "he went at him again too soon; ") + Did(id));
            }

            private void SightLost()
            {
                int id = Chase(out PartyRow me, out PartyRow foe);
                bool went = At(id, foe);
                Told();
                _parties.Remove(foe);
                Hours(1);
                List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                Expect(went && Goes(id, "goto", null, Castle) && Run(id) != null && told.Count == 0, "guard.loses-sight: the enemy he chases goes out of sight: he goes back to his loop at once, and the agent isn't told", (went ? "" : "he never set out; ") + Did(id) + "; " + Words(told));
            }

            // ---------- a siege of the holding ----------

            private void BreaksASiege()
            {
                foreach (var (camp, inside, bar, goes) in new[] { (700.0, 0.0, 0.75, true), (900, 0, 0.75, false), (900, 0, 1, true), (900, 600, 0.75, true), (3000, 600, 0.75, false) })
                {
                    Fresh();
                    Garrison(inside);
                    PartyRow me = Ours("me", "Grishnakh", 1000, 110, 104);
                    me.InSettlement = Village;
                    int id = Guard(me, null, null, null, Castle, false, ("strike_below", bar));
                    Hours(1);
                    Told();
                    PartyRow c = Camp(camp);
                    Hours(3);
                    List<string> told = Told().Where(t => t.Contains("Orc Castle") || t.Contains("Grishnakh")).ToList();
                    Expect(At(id, c) == goes && (goes || Ever(id, "enter")), "guard.breaks-siege: the castle, with " + N(inside) + " inside, is besieged by " + N(camp) + ", and a guard of 1,000 is outside, his bar " + N(bar) + ": he " + (goes ? "goes at the camp" : "takes shelter"), Did(id));
                    Expect(told.Count == 1 && told[0].Contains("Grishnakh") && told[0].Contains("Orc Castle"), "guard.siege-shelter: and the agent is told of the siege and what he does, once (" + N(camp) + " outside, " + N(inside) + " inside, bar " + N(bar) + ")", Words(told));
                    if (goes) continue;
                    Hours(20);
                    told = Told();
                    Expect(!told.Any(t => t.Contains("Grishnakh")), "guard.siege-shelter: a day later nothing has changed, and nothing more is told", Words(told));
                    Expect(!Ever(id, "enter", null, Castle), "guard.shelter-elsewhere: with the castle besieged he shelters elsewhere", Did(id));
                }

                // a second siege is news again; the end of one isn't
                Fresh();
                Garrison(0);
                PartyRow lord = Ours("me", "Grishnakh", 1000, 110, 104);
                lord.InSettlement = Village;
                int g = Guard(lord, new[] { Village });
                Hours(1);
                PartyRow first = Camp(3000);
                Hours(4);
                int before = Told().Count(t => t.Contains("Grishnakh"));
                Stops(first);
                first.X = 400;
                Hours(30);
                List<string> end = Told().Where(t => t.Contains("Grishnakh")).ToList();
                bool back = Loops(g);
                Camp(3000, Castle, "camp2", "Imrahil");
                Hours(4);
                List<string> again = Told().Where(t => t.Contains("Grishnakh")).ToList();
                Expect(before == 1 && end.Count == 0 && back && again.Count == 1, "contract, defend: he hides from a siege of the castle, the siege ends, and another begins two days later: told of each siege once, and not of the end", before + ", then " + end.Count + ", then " + again.Count + (back ? "" : "; he never went back to his loop") + "; " + Words(again) + "; " + Did(g));

                // the reason changes: told again
                Fresh();
                Garrison(0);
                lord = Ours("me", "Grishnakh", 1000, 110, 104);
                lord.InSettlement = Village;
                g = Guard(lord, new[] { Village });
                Hours(1);
                PartyRow big = Camp(3000);
                Hours(3);
                before = Told().Count(t => t.Contains("Grishnakh"));
                big.Strength = 300;
                big.Men = 300;
                Hours(12);
                again = Told().Where(t => t.Contains("Grishnakh")).ToList();
                Expect(before == 1 && At(g, big) && again.Count == 1, "contract, defend: he hides from a camp of 3,000, which then shrinks to 300: he goes at it, and because that is something else the agent is told again", before + ", then " + again.Count + "; " + Words(again) + "; " + Did(g));
            }

            private void NotFit()
            {
                foreach (var (men, goes) in new[] { (99, false), (100, true) })
                {
                    Fresh();
                    Garrison(0);
                    PartyRow me = Ours("me", "Grishnakh", 1000, 110, 104);
                    me.InSettlement = Village;
                    me.Men = men;
                    int id = Guard(me, null, null, null, Castle, false);
                    Hours(1);
                    Told();
                    PartyRow c = Camp(400);
                    Hours(3);
                    List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    Expect(At(id, c) == goes && told.Count == 1, "guard.least-men: a camp of 400 before the castle, and a guard with " + men + " men, however strong they are: he " + (goes ? "goes at it" : "takes shelter, and the agent is told why"), Did(id) + "; " + Words(told));
                }

                // only just out of shelter
                Fresh();
                Garrison(0);
                PartyRow lord = Ours("me", "Grishnakh", 1000, 110, 104);
                lord.InSettlement = Village;
                int g = Guard(lord, new[] { Village });
                Hours(1);
                PartyRow threat = Enemy("a", "Theoden", 2000, 4, 90);
                Hours(3);
                bool hid = Ever(g, "enter");
                threat.Y = 600;
                int n = 0;
                for (; n < 12 && !Loops(g); n++) Hours(1);
                bool outside = Loops(g);
                double came = _hour;
                lord.X = 110;
                lord.Y = 104;
                lord.InSettlement = null;
                _riders.Remove(g);
                PartyRow camp = Camp(400);
                Hours(3);
                bool rests = !At(g, camp);
                while (_hour < came + 9) Hours(1);
                Expect(hid && outside && rests && At(g, camp), "guard.rest-after: he has only just come out of shelter when a camp of 400 stands before the castle: he doesn't ride against it for six hours, then he does", (hid ? "" : "he never sheltered; ") + (outside ? "" : "he never came out; ") + (rests ? "" : "he went at once; ") + Did(g));
            }

            private void InsideWhenItBegins()
            {
                foreach (var (camp, strikes) in new[] { (5000.0, false), (900, true) })
                {
                    Fresh();
                    Garrison(600);
                    PartyRow me = Ours("me", "Grishnakh", 1000);
                    int id = Guard(me, null, null, null, Castle, false);
                    Hours(1);
                    Told();
                    PartyRow c = Camp(camp);
                    Hours(4);
                    List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    Expect(strikes ? At(id, c) : !Ever(id, "engage") && !_moves.Any(m => m.Id == id && m.Hour > _start + 1 && m.Move.Place != null && m.Move.Place != Castle), "guard.caught-inside: he is in the castle, with 600 defenders, when " + N(camp) + " besiege it: he "
                           + (strikes ? "comes out at the camp, as his bar allows (guard.comes-out)" : "stays and stands the siege with them"), Did(id));
                    Expect(told.Count == 1 && told[0].Contains("Orc Castle"), "guard.caught-inside: and the agent is told, once (" + N(camp) + ")", Words(told));
                    if (strikes) continue;
                    c.Strength = 900;
                    c.Men = 900;
                    Hours(4);
                    Expect(At(id, c), "guard.comes-out: the camp shrinks to 900: he comes out at it as soon as his bar allows, though he has been inside for less than six hours", Did(id));
                }
            }

            // ---------- shelter ----------

            private void Shelters()
            {
                void Danger(string entry, string what, Action who, bool hides, params (string Name, double Value)[] settings)
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, 110, 104);
                    me.InSettlement = Village;
                    int id = Guard(me, null, null, null, Castle, true, settings);
                    Hours(1);
                    Told();
                    who();
                    Hours(3);
                    List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    Expect(Ever(id, "enter", null, Castle) == hides && !Ever(id, "engage"), entry + ": a guard of 1,000 at Orc Village; " + what + ": he " + (hides ? "takes shelter in the castle he guards" : "goes on with his rounds"), Did(id));
                    if (hides) Expect(told.Count == 0, "guard.tells: the agent isn't told when a guard shelters (" + what + ")", Words(told));
                }
                Danger("guard.shelters", "an enemy of 1,500 four hours off", () => Enemy("a", "Theoden", 1500, 4), true);
                Danger("guard.shelter-at", "an enemy of 1,250", () => Enemy("a", "Theoden", 1250, 4), true);
                Danger("guard.shelter-at", "an enemy of 1,120", () => Enemy("a", "Theoden", 1120, 4), false);
                Danger("guard.shelter-at", "an enemy of 1,500, his bar for shelter 2", () => Enemy("a", "Theoden", 1500, 4), false, ("shelter_at", 2), ("caution", 0));
                Danger("guard.shelter-at", "an enemy of 900, his bar for shelter 0.8", () => Enemy("a", "Theoden", 900, 4), true, ("shelter_at", 0.8));
                Danger("contract, defend, caution", "an enemy of 1,120 and caution 1, lower than his bar for shelter", () => Enemy("a", "Theoden", 1120, 4), true, ("caution", 1));
                Danger("contract, defend, caution", "an enemy of 1,500 and caution 0: his bar for shelter counts alone", () => Enemy("a", "Theoden", 1500, 4), true, ("caution", 0));
                Danger("guard.danger", "an enemy of 800 and one of 700 who could join him", () => { Enemy("a", "Theoden", 800, 4, 90); Enemy("b", "Boromir", 700, 5, 95); }, true);
                Danger("guard.danger", "an enemy of 900 and a band of 900, who never fight side by side", () => { Enemy("a", "Theoden", 900, 4, 90); Band("b", "Mirkwood Stalkers", 900, 4, 95); }, false);
                Danger("guard.reach", "an enemy of 5,000 a day off", () => Enemy("a", "Theoden", 5000, 24), false);

                // two guards side by side
                Fresh();
                PartyRow a = Ours("me", "Grishnakh", 1000, 110, 104), b = Ours("b", "Lagduf", 1000, 110, 104);
                int one = Guard(a, null, new[] { a, b }), two = Guard(b, null, new[] { a, b }, null, Castle, true, ("turn", 1));
                Hours(1);
                Enemy("a", "Theoden", 1700, 4);
                Hours(3);
                Expect(!Ever(one, "enter") && !Ever(two, "enter"), "guard.side: two guards of 1,000 side by side, and an enemy of 1,700: each counts the other on his side, so neither hides", Did(one, two));
            }

            private void WhereHeShelters()
            {
                void Where(string entry, string what, string at, Action more, double enemy, string to)
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, 122, 100);
                    more?.Invoke();
                    int id = Guard(me, null, null, null, at, false);
                    Hours(1);
                    Away(Party("a", "Theoden", "player_k", enemy, 0, 0), 5, 90, 122, 100);
                    Hours(2);
                    Expect(Goes(id, "enter", null, to), entry + ": " + what + ", an enemy of " + enemy + " comes near: he takes shelter in " + (to == Castle ? "the castle he guards" : "Orc Keep"), Did(id));
                }
                Where("guard.shelter-where", "he guards Orc Castle, which would hold with him", Castle, () => { Garrison(1000); Garrison(1000, Keep); }, 2000, Castle);
                Where("guard.shelter-elsewhere", "he guards Orc Castle, which wouldn't hold, and Orc Keep would", Castle, () => { Garrison(0); Garrison(6000, Keep); }, 7000, Keep);
                Where("guard.shelter-elsewhere", "he guards Orc Village, which has no walls, and Orc Keep would hold", Village, () => { Garrison(0); Garrison(3000, Keep); }, 2500, Keep);
            }

            /// <summary>An enemy as many hours from Orc Village, where the guard stands. The walls are a little over three hours from it, and only who could be at him before he is behind them is a danger (guard.danger).</summary>
            private PartyRow NearVillage(string id, string name, double strength, double hours) => Away(Party(id, name, "player_k", strength, 0, 0), hours, 60, 110, 104);

            /// <summary>Grishnakh, 1,000, has gone into the castle he guards from an enemy of 2,000, who then stands three hours from it.</summary>
            private int Hidden(out PartyRow me, out PartyRow foe, params (string Name, double Value)[] settings)
            {
                Fresh();
                Garrison(1000);
                me = Ours("me", "Grishnakh", 1000, 110, 104);
                me.InSettlement = Village;
                int id = Guard(me, new[] { Village }, null, null, Castle, true, settings);
                _leg = 1;
                Hours(1);
                foe = NearVillage("a", "Theoden", 2000, 2.5);
                Hours(3);
                Away(foe, 3, 90);
                return id;
            }

            private void ComesOut()
            {
                string In(int id) => Ever(id, "enter", null, Castle) ? "" : "he never went into shelter; ";
                int g = Hidden(out PartyRow me, out PartyRow foe);
                string asMeant = In(g);
                double went = _moves.FirstOrDefault(m => m.Id == g && m.Move.Verb == "enter")?.Hour ?? _hour;
                foe.Y = 700;
                while (_hour < went + 5) Hours(1);
                bool still = Goes(g, "enter") || Goes(g, "hold");
                bool notYet = !Ever(g, "goto", null, null, went + 0.5);
                Hours(4);
                Expect(asMeant == "" && still && notYet && Ever(g, "goto", null, null, went + 5.5), "guard.inside-hours: the enemy he hides from is gone within the hour: he stays inside for six hours, then rides his loop again", asMeant + (notYet ? "" : "he came out too soon; ") + Did(g));
                List<string> said = Told().Where(t => t.Contains("Grishnakh")).ToList();
                Expect(said.Count == 0, "guard.tells: and nobody is told that he went in or came out", Did(g) + "; " + Words(said));

                // well under the bar: 0.6 of 1.2 times his 1,000 is 720
                foreach (var (left, comes) in new[] { (800.0, false), (650, true) })
                {
                    g = Hidden(out me, out foe, ("strike_below", 0.1));
                    asMeant = In(g);
                    foe.Strength = (float)left;
                    foe.Men = (int)left;
                    double from = _hour;
                    Hours(12);
                    Expect(asMeant == "" && Ever(g, "goto", null, null, from) == comes, "guard.calm: of the enemy he hides from " + N(left) + " are left near by: twelve hours later he " + (comes ? "rides his loop again" : "is still inside, though he wouldn't have gone in for so few"), asMeant + Did(g));
                }

                // half as far ahead again: he went in for what could reach him before he was behind walls, three hours off and two to spare
                foreach (var (hours, comes) in new[] { (6.5, false), (20, true) })
                {
                    g = Hidden(out me, out foe);
                    asMeant = In(g);
                    Away(foe, hours, 90);
                    double from = _hour;
                    Hours(10);
                    Expect(asMeant == "" && Ever(g, "goto", null, null, from) == comes, "guard.comes-out: the enemy waits " + N(hours) + " hours from the castle: he " + (comes ? "comes out" : "stays inside, for he looks half as far ahead again"), asMeant + Did(g));
                }

                // not while an enemy marches on the castle
                g = Hidden(out me, out foe, ("strike_below", 0.1));
                asMeant = In(g);
                foe.Strength = foe.Men = 600;
                Away(foe, 18, 90);
                foe.Speed = 0.5f;
                Marches(foe, Castle);
                double since = _hour;
                Hours(12);
                still = !Ever(g, "goto", null, null, since);
                Stops(foe);
                foe.Y = 700;
                Hours(14);
                Expect(asMeant == "" && still && Ever(g, "goto", null, null, since), "guard.comes-out: a weak enemy marches on the castle: he stays inside until that one has given it up", asMeant + (still ? "" : "he came out before; ") + Did(g));
            }

            private void OutTogether()
            {
                // Grishnakh went in three hours before Lagduf. Outside waits an enemy too strong for each alone, not for both.
                foreach (var (outside, both) in new[] { (1100.0, true), (1700, false) })
                {
                    Fresh();
                    Garrison(1500);
                    PartyRow a = Ours("a", "Grishnakh", 1000, 110, 104), b = Ours("b", "Lagduf", 1000, 160, 40);
                    a.InSettlement = Village;
                    int one = Guard(a, new[] { Village }, null, null, Castle, true, ("strike_below", 0.1)), two = 0;
                    _leg = 1;
                    Hours(1);
                    PartyRow foe = Away(Party("foe", "Theoden", "player_k", 4500, 0, 0), 3.5, 120, 110, 104);
                    Hours(3);
                    b.X = 110;
                    b.Y = 104;
                    two = Guard(b, new[] { Village }, null, null, Castle, true, ("strike_below", 0.1));
                    Hours(3);
                    bool hidden = Ever(one, "enter", null, Castle) && Ever(two, "enter", null, Castle);
                    double inOne = _moves.FirstOrDefault(m => m.Id == one && m.Move.Verb == "enter")?.Hour ?? 0, inTwo = _moves.FirstOrDefault(m => m.Id == two && m.Move.Verb == "enter")?.Hour ?? 0;
                    foe.Strength = (float)outside;
                    foe.Men = (int)outside;
                    double from = _hour;
                    for (int h = 0; h < 14 && !Ever(one, "goto", null, null, from) && !Ever(two, "goto", null, null, from); h++) Hours(1);
                    double first = _hour;
                    Hours(1);
                    bool outOne = Ever(one, "goto", null, null, from), outTwo = Ever(two, "goto", null, null, from);
                    Expect(hidden && outOne == both && outTwo == both && (!both || first < inTwo + 6), "guard.out-together: two guards of 1,000 hide in the castle, one since three hours longer, and " + N(outside) + " wait outside: " + (both ? "when the first has been in for six hours he comes out, and the other follows at once"
                           : "together too they are too weak to come out"), (hidden ? "" : "they weren't both inside; ") + "in at " + N(inOne - _start) + " and " + N(inTwo - _start) + ", out at " + N(first - _start) + "; " + Did(one, two));
                }
            }

            // ---------- an enemy marches on the holding ----------

            /// <summary>Grishnakh, 1,000, is at Orc Village; an enemy marches on the castle he guards.</summary>
            private int MarchedOn(double enemy, double inside, out PartyRow me, out PartyRow foe, double hours = 14, params (string Name, double Value)[] settings)
            {
                Fresh();
                Garrison(inside);
                me = Ours("me", "Grishnakh", 1000, 110, 104);
                me.InSettlement = Village;
                int id = Guard(me, new[] { Village }, null, null, Castle, true, settings);
                _leg = 1;
                Hours(1);
                foe = Enemy("a", "Theoden", enemy, hours);
                foe.Speed = 1;
                Marches(foe, Castle);
                return id;
            }

            private void StandsASiege()
            {
                int id = MarchedOn(2500, 1500, out PartyRow me, out PartyRow foe);
                Hours(1);
                bool early = Ever(id, "supply");
                Hours(3);
                Expect(!early && Ever(id, "supply", null, Castle) && Run(id) != null, "guard.stands-siege: 2,500 march on the castle, which would hold with its 1,500 and him inside: once they have headed for it two hours running he rides in with his spare food", (early ? "he went in too soon; " : "") + Did(id));
                Hours(6);
                Expect(!Ever(id, "goto", null, null, _hour - 5) && !Told().Any(t => t.Contains("Grishnakh")), "guard.tells: he stays inside, and nobody is told, since the castle isn't besieged yet", Did(id));

                // the enemy turns away before he is inside
                id = MarchedOn(2500, 1500, out me, out foe);
                _leg = 1000;
                Hours(4);
                bool rode = Ever(id, "supply", null, Castle);
                Stops(foe);
                foe.Y = 700;
                Hours(9);
                Expect(rode && Loops(id), "contract, defend: the enemy turns away before he is inside: he goes back to his loop", (rode ? "" : "he never rode in; ") + Did(id));

                // one he can strike by his bar he strikes, as soon as he is in his reach
                id = MarchedOn(500, 1500, out me, out foe, 14);
                Hours(3);
                bool waits = !Ever(id, "engage") && !Ever(id, "supply");
                Away(foe, 5, 90);
                Hours(2);
                Expect(waits && At(id, foe), "guard.first-things: 500 march on the castle: his bar allows it, so he doesn't ride in; he keeps to his loop until they are within his reach, and strikes them", (waits ? "" : "not at once; ") + Did(id));

                // it wouldn't hold, but he is told to stand
                id = MarchedOn(9000, 300, out me, out foe, 14, ("stay_inside", 1));
                Hours(5);
                Expect(Ever(id, "supply", null, Castle) && Run(id) != null && Then(id) == null, "guard.stay-inside: 9,000 march on the castle, which wouldn't hold, and he is told to stand a siege all the same: he rides in", Did(id) + "; then " + Show(Then(id)));

                // a village has no walls to stand behind
                Fresh();
                me = Ours("me", "Grishnakh", 1000, 104, 102);
                id = Guard(me, null, null, null, Village, true);
                Hours(1);
                foe = Away(Party("a", "Theoden", "player_k", 900, 0, 0), 14, 90, 110, 104);
                foe.Speed = 1;
                Marches(foe, Village, 110, 104);
                Hours(5);
                Expect(!Ever(id, "supply") && Run(id) != null && Then(id) == null, "contract, defend: he guards a village, and 900 march on it: it is neither ridden into for a siege nor given up for one", Did(id) + "; then " + Show(Then(id)));
            }

            private void CantGetIn()
            {
                // a day long he doesn't get there
                int id = MarchedOn(2500, 1500, out PartyRow me, out PartyRow foe, 19);
                Garrison(3000, Keep);
                foe.Speed = 0.2f;
                _leg = 1000;
                Hours(3);
                double from = _moves.FirstOrDefault(m => m.Id == id && m.Move.Verb == "supply")?.Hour ?? double.NaN;
                while (_hour < from + 22) Hours(1);
                bool tries = Goes(id, "supply", null, Castle);
                Hours(5);
                Expect(!double.IsNaN(from) && tries && Goes(id, "enter") && !Goes(id, "enter", null, Castle), "guard.get-in-hours: he can't get into the castle: he tries for a day, then shelters elsewhere", (tries ? "" : "he gave up too soon; ") + Did(id));

                // the siege begins before he is in
                id = MarchedOn(2500, 1500, out me, out foe);
                Garrison(3000, Keep);
                _leg = 1000;
                Hours(4);
                tries = Goes(id, "supply", null, Castle);
                _parties.Remove(foe);
                Told();
                Camp(5000);
                Hours(3);
                List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                Expect(tries && Goes(id, "enter") && !Goes(id, "enter", null, Castle) && told.Count == 1, "guard.cant-get-in: the siege begins before he is inside: he shelters elsewhere, and the agent is told", (tries ? "" : "he wasn't riding in; ") + Did(id) + "; " + Words(told));
            }

            private void MovesOn()
            {
                foreach (bool next in new[] { false, true })
                    foreach (bool inside in new[] { false, true })
                    {
                        int id = MarchedOn(9000, 300, out PartyRow me, out PartyRow foe);
                        if (inside) Stand(me, Castle);
                        if (next) Run(id).Order.Then = new JObject { ["do"] = "goto", ["at"] = Keep };
                        Garrison(20000, Keep);
                        Told();
                        Hours(4);
                        List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                        Expect(OnGuard(Then(id)) && !Ever(id, "supply"), "guard.moves-on: 9,000 march on the castle he guards, which wouldn't hold with him" + (inside ? ", he being inside" : "") + (next ? ", and he carries a next order" : "") + ": he gives it up and goes on guard elsewhere" + (next ? "; the next order doesn't start" : ""),
                               "then " + Show(Then(id)) + "; " + Did(id));
                        Expect(told.Count == 1 && told[0].Contains("Orc Castle"), "guard.tells: and the agent is told that he leaves his guard, once" + (inside ? " (inside)" : "") + (next ? " (next order)" : ""), Words(told));
                    }
                // others who get inside in time count: it holds with them
                Fresh();
                Garrison(300);
                PartyRow[] four = Enumerable.Range(0, 4).Select(i => Ours("g" + i, new[] { "Grishnakh", "Lagduf", "Radbug", "Muzgash" }[i], 1000, 110, 104)).ToArray();
                int[] ids = four.Select(p => Guard(p, new[] { Village }, four)).ToArray();
                _leg = 1;
                Hours(1);
                PartyRow host = Enemy("a", "Theoden", 6000, 14);
                host.Speed = 1;
                Marches(host, Castle);
                Hours(5);
                Expect(ids.All(i => Then(i) == null && Ever(i, "supply", null, Castle)), "guard.moves-on: 6,000 march on the castle, which wouldn't hold with one guard inside but does with all four, who can be there in time: they ride in", Did(ids) + "; then " + string.Join(", ", ids.Select(i => Show(Then(i)))));
            }

            /// <summary>He is in shelter in the castle he guards when an army marches on it against which it wouldn't hold.</summary>
            private void MovesOnFromShelter()
            {
                int id = Hidden(out PartyRow me, out PartyRow foe);
                bool hid = Ever(id, "enter", null, Castle);
                Garrison(20000, Keep);
                Told();
                PartyRow host = Enemy("host", "Imrahil", 15000, 16, 0);
                host.Speed = 1;
                Marches(host, Castle);
                Hours(5);
                List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                Expect(hid && OnGuard(Then(id)) && told.Count == 1, "guard.moves-on: he hides in the castle he guards when 15,000 march on it, against whom it wouldn't hold: he gives it up as well, goes on guard elsewhere, and the agent is told once", (hid ? "" : "he never hid; ") + "then " + Show(Then(id)) + "; " + Did(id) + "; " + Words(told));
            }

            private void NowhereBetter()
            {
                int id = MarchedOn(9000, 300, out PartyRow me, out PartyRow foe);
                _more += s => { foreach (string p in new[] { Keep, Village, Hamlet }) s.SettlementById[p].Faction = "player_k"; };
                Told();
                Hours(6);
                List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                Expect(Run(id) != null && Then(id) == null && Ever(id, "supply", null, Castle) && told.Count == 1, "guard.nowhere-better: 9,000 march on the castle, which wouldn't hold, and there is no other holding of ours: he rides in and stands the siege, and the agent is told, once", Did(id) + "; then " + Show(Then(id)) + "; " + Words(told));
            }

            /// <summary>The enemy who marches on the holding grows and shrinks, so that the holding would hold against him one hour and not the next: that is one siege, and told once.</summary>
            private void NowhereBetterOnce()
            {
                int id = MarchedOn(9000, 300, out PartyRow me, out PartyRow foe);
                foe.Speed = 0.1f;
                _more += s => { foreach (string p in new[] { Keep, Village, Hamlet }) s.SettlementById[p].Faction = "player_k"; };
                Told();
                Hours(5);
                List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                for (int i = 0; i < 8; i++)
                {
                    foe.Strength = i % 2 == 1 ? 9000 : i % 4 == 0 ? 1100 : 500;
                    foe.Men = foe.SizeLimit = (int)foe.Strength;
                    Hours(3);
                    told.AddRange(Told().Where(t => t.Contains("Grishnakh")));
                }
                Expect(Run(id) != null && Then(id) == null && told.Count == 1, "guard.nowhere-better: the army that marches on his castle is 9,000 strong, then 1,100, against whom it would hold, 9,000 again, then 500, whom he could strike, and so on for a day, and there is nowhere better to go: the agent is told once", Did(id) + "; " + Words(told));
                // it is over, and another one comes
                Stops(foe);
                foe.Y = 900;
                Hours(12);
                Told();
                foe.Strength = 9000;
                foe.Men = foe.SizeLimit = 9000;
                Away(foe, 14, 90);
                foe.Speed = 1;
                Marches(foe, Castle);
                Hours(5);
                told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                Expect(Run(id) != null && Then(id) == null && told.Count == 1, "guard.nowhere-better: nobody has marched on the castle for half a day, and then 9,000 do again: the agent is told again, once", Did(id) + "; " + Words(told));
            }

            /// <summary>He can't get to any castle or town of ours or an ally's: the march clock gives up after thirty days, and he stands farther away than that.</summary>
            private void NoWayToAny()
            {
                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 1000, 100, 6000);
                int id = Guard(me, new[] { Castle }, null, null, Castle, false);
                Hours(1);
                bool none = new[] { Castle, Keep }.All(c => { SettlementRow h = Picture().SettlementById[c]; return double.IsInfinity(Now().HoursTo(me, h.X, h.Y)); });
                bool calm = Run(id)?.State != "shelter";
                PartyRow foe = Party("a", "Theoden", "player_k", 5000, 101, 6001);
                Hours(2);
                Expect(none && calm && Run(id)?.State == "shelter", "guard.shelters: there is no way to any castle or town for him, and 5,000 stand beside him: he is in danger all the same, and seeks shelter as well as he can",
                       (none ? "" : "there is a way; ") + (calm ? "" : "sheltered before; ") + "step " + (Run(id)?.State ?? "none") + "; " + Did(id));
            }

            /// <summary>His castle falls, and no holding of ours is left: the order is over, and he shelters by the rule for any order.</summary>
            private void OverWithNowhereToGuard()
            {
                foreach (bool careless in new[] { false, true })
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, 110, 104);
                    int id = Guard(me, new[] { Village }, null, null, Castle, false, careless ? new[] { ("caution", 0.0) } : new (string, double)[0]);
                    Hours(2);
                    _more += s =>
                    {
                        s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" }, Allies = { "orcs" } };
                        s.FactionNames["dg"] = "Dol Guldur";
                        s.Factions["orcs"].Allies.Add("dg");
                        s.Factions["player_k"].AtWar.Add("dg");
                        foreach (SettlementRow h in s.Settlements) if (h.Faction == "orcs") h.Faction = h.Id == Keep ? "dg" : "player_k";
                    };
                    Hours(3);
                    bool over = Run(id)?.Finished == true, calm = Run(id)?.Shelter == null;
                    Party("a", "Theoden", "player_k", 5000, 106, 104);   // on his far side from Orc Keep, and close enough to reach him long before he is there
                    Hours(2);
                    string into = Run(id)?.Shelter;
                    Expect(over && calm && (careless ? into == null : into == Keep), "orders.shelters: his castle has fallen and no holding of ours is left to guard, so his order is over" + (careless ? ". It had caution 0; 5,000 come close: he takes no shelter" : "; 5,000 come close: he still takes shelter, in the ally's Orc Keep"),
                           (over ? "" : "it isn't over; ") + (calm ? "" : "sheltered before; ") + "shelter: " + (into ?? "none") + "; " + Did(id));
                }
            }

            // ---------- the holding's food ----------

            /// <summary>The castle's stores and what its people eat a day; Orc Village and Orc Hamlet have so much food to sell.</summary>
            private void Stores(double food, double full, double perDay, int market) => _more += s =>
            {
                SettlementRow c = s.SettlementById[Castle];
                c.Food = (float)food;
                c.FoodCap = (float)full;
                c.FoodPerDay = (float)perDay;
                foreach (string v in new[] { Village, Hamlet }) s.SettlementById[v].MarketFood = market;
            };

            private void Food()
            {
                void Feeds(string entry, string what, double food, double full, double perDay, bool goes, params (string Name, double Value)[] settings)
                {
                    Fresh();
                    Stores(food, full, perDay, 500);
                    PartyRow me = Ours("me", "Grishnakh", 1000);
                    int id = Simple(me, settings);
                    Hours(6);
                    List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    Expect(Ever(id, "supply", null, Castle) == goes, entry + ": the castle's stores hold " + N(food) + " of " + N(full) + " and its people eat " + N(perDay) + " a day under siege" + what + ": he " + (goes ? "fetches food" : "doesn't fetch any"), Did(id));
                    if (goes) Expect(told.Count == 0, "guard.tells: the agent isn't told when he fetches food (" + N(food) + " of " + N(full) + what + ")", Words(told));
                }
                Feeds("guard.feeds", "", 90, 1000, 30, true);
                Feeds("guard.feeds", ", six days' worth, over half of ten", 200, 1000, 30, false);
                Feeds("guard.food-days", ", three days' worth, and four are enough", 90, 1000, 30, false, ("days", 4));
                Feeds("guard.food-days", ", ten days' worth, and thirty are wanted", 300, 2000, 30, true, ("days", 30));
                Feeds("guard.food-mark", ", and full they last three days", 90, 90, 30, false);
                Feeds("guard.food-mark", ", and full they last three days, of which one is left", 30, 90, 30, true);
                Feeds("guard.food-mark", ", and full they last five days, of which three are left, over half of them", 90, 150, 30, false);
                Feeds("guard.turn", ", and his turn is the second", 90, 1000, 30, false, ("turn", 1));

                // until it is close to the mark
                foreach (var (now, on) in new[] { (240.0, true), (280, false) })
                {
                    Fresh();
                    double food = 90;
                    _more += s => { };
                    Stores(90, 1000, 30, 500);
                    _more += s => s.SettlementById[Castle].Food = (float)food;
                    PartyRow me = Ours("me", "Grishnakh", 1000);
                    int id = Simple(me);
                    Hours(4);
                    bool fetched = Ever(id, "supply", null, Castle);
                    food = now;
                    Runner.StepDone(id, "he has brought food to Orc Castle");
                    double from = _hour + 0.5;
                    Hours(5);
                    Expect(fetched && Ever(id, "supply", null, Castle, from) == on, "guard.food-enough: he has brought food, and the stores last " + N(now / 30) + " days of the ten wanted: he " + (on ? "fetches more" : "has done enough"), (fetched ? "" : "he never went for food; ") + Did(id));
                }
            }

            private void FoodNotWorth()
            {
                Fresh();
                int market = 3;   // a tenth of a day's food in each village, and he himself has none to spare
                _more = s =>
                {
                    SettlementRow c = s.SettlementById[Castle];
                    c.Food = 90;
                    c.FoodCap = 1000;
                    c.FoodPerDay = 30;
                    foreach (string v in new[] { Village, Hamlet }) s.SettlementById[v].MarketFood = market;
                };
                PartyRow me = Ours("me", "Grishnakh", 1000);
                me.FoodItems = 10;
                me.FoodDays = 2;
                me.FoodEats = 5;
                int id = Guard(me, null, null, null, Castle, true);
                Hours(8);
                bool not = !Ever(id, "supply");
                market = 500;
                Hours(30);
                bool waits = !Ever(id, "supply");
                Hours(24);
                List<string> told = Told().Where(t => t.Contains("Orc Castle")).ToList();
                Expect(not && waits && Ever(id, "supply", null, Castle) && told.Count == 0, "guard.feed-not-worth: the markets have next to nothing: he doesn't fetch any and looks again two days later, when they are full; nobody is told", (not ? "" : "he went for next to nothing; ") + (waits ? "" : "he looked again before two days were over; ") + Did(id) + "; " + Words(told));
            }

            /// <summary>The only market with food is days away.</summary>
            private void MarketTooFar()
            {
                foreach (var (away, goes) in new[] { (60.0, true), (400, false) })
                {
                    Fresh();
                    Stores(90, 1000, 30, 0);
                    PartyRow me = Ours("me", "Grishnakh", 1000);
                    _more += s => Add(s, new SettlementRow { Id = "town_far", Name = "Far Market", Kind = "town", Faction = "orcs", X = (float)(100 - away), Y = 100, Garrison = 100, GarrisonStrength = 100, WallLevel = 1, MarketFood = 500, Food = 500, FoodCap = 500, FoodPerDay = 5 });
                    Look();
                    double way = Now().HoursTo(me, (float)(100 - away), 100);
                    int id = Simple(me);
                    Hours(6);
                    Expect(Ever(id, "supply", null, Castle) == goes, "guard.food-trip: the castle is short of food, and the only market that has any is " + N(way) + " hours away: " + (goes ? "he fetches some" : "a trip there and back would take longer than three days, so he doesn't"), Did(id));
                }
            }

            /// <summary>Which enemy marches on the holding (guard.marched-on).</summary>
            private void WhoMarches()
            {
                // a strong army busy elsewhere, and a weaker one that really comes
                int id = MarchedOn(2500, 1500, out PartyRow me, out PartyRow foe);
                PartyRow busy = Enemy("busy", "Imrahil", 9000, 18, 0);
                busy.Speed = 0.5f;
                Hours(4);
                Expect(Ever(id, "supply", null, Castle) && Then(id) == null, "guard.marched-on: 2,500 march on the castle, which would hold against them, and 9,000 stand elsewhere within twice his reach: the one who marches counts, so he rides in", Did(id) + "; then " + Show(Then(id)));

                // two who march: the stronger counts
                id = MarchedOn(2500, 1500, out me, out foe);
                PartyRow second = Enemy("two", "Imrahil", 9000, 15, 80);
                second.Speed = 1;
                Marches(second, Castle);
                Hours(4);
                Expect(OnGuard(Then(id)), "guard.marched-on: 2,500 and 9,000 march on it: the stronger counts, against whom it wouldn't hold, so he goes on guard elsewhere", Did(id) + "; then " + Show(Then(id)));

                // it counts for six hours after he has stopped
                id = MarchedOn(2500, 1500, out me, out foe);
                Hours(4);
                bool inside = Ever(id, "supply", null, Castle);
                Stops(foe);
                foe.Y = 700;
                double at = _hour;
                Hours(4);
                bool stays = !Ever(id, "goto", null, null, at);
                Hours(12);
                Expect(inside && stays && Ever(id, "goto", null, null, at), "guard.marched-on: the enemy stops and turns away: for six hours he still counts as marching, so the guard stays inside, and rides his loop later", (inside ? "" : "he never rode in; ") + (stays ? "" : "he left at once; ") + Did(id));
            }

            /// <summary>All guards of a place look at a siege camp again in the same hours, every two (together.guards-same-hours).</summary>
            private void SameHours()
            {
                foreach (int apart in new[] { 1, 2, 3 })
                {
                    // two guards of 1,000, given their orders some hours apart, and a camp too strong for one and too strong for both, until it shrinks
                    Fresh();
                    Garrison(0);
                    PartyRow a = Ours("ga", "Grishnakh", 1000, 110, 104), b = Ours("gb", "Lagduf", 1000, 110, 104);
                    a.InSettlement = b.InSettlement = Village;
                    PartyRow[] both = { a, b };
                    int one = Guard(a, new[] { Village }, both, null, Castle, false);
                    Hours(1);
                    PartyRow camp = Camp(4000);
                    Hours(apart);
                    int two = Guard(b, new[] { Village }, both, null, Castle, false, ("turn", 1));
                    Hours(8);
                    bool waited = !Ever(one, "engage") && !Ever(two, "engage");
                    camp.Strength = 1200;   // too strong for one of them, not for both
                    camp.Men = 1200;
                    Hours(4);
                    double first = _moves.FirstOrDefault(m => m.Id == one && m.Move.Verb == "engage")?.Hour ?? double.NaN, second = _moves.FirstOrDefault(m => m.Id == two && m.Move.Verb == "engage")?.Hour ?? double.NaN;
                    Expect(waited && !double.IsNaN(first) && first == second, "together.guards-same-hours: two guards whose orders are " + apart + " hours apart hide from a camp of 4,000, which shrinks to 1,200: too many for one of them, not for both: within two hours both look again, count each other and set out in the same hour",
                           (waited ? "" : "one went before; ") + "at " + N(first - _start) + " and " + N(second - _start) + "; " + Did(one, two));
                }
            }

            /// <summary>What ends a chase doesn't end his ride to a siege camp: it may be far, and take long.</summary>
            private void RideToTheCamp()
            {
                Fresh();
                Garrison(0);
                PartyRow me = Party("me", "Grishnakh", "orcs", 1000, 175, 100);   // more than twenty hours from the castle he guards
                int id = Guard(me, null, null, null, Castle, false, ("reach_hours", 5));
                Hours(1);
                PartyRow camp = Camp(500);
                Hours(3);
                bool went = At(id, camp);
                Hours(10);   // and he is held up on the way: no closer in ten hours
                Expect(went && At(id, camp), "contract, defend: the castle is besieged while he is far outside his area: he rides at the camp all the same, and goes on though he gets no closer for ten hours", (went ? "" : "he never set out; ") + Did(id));
                camp.Strength = 3000;
                camp.Men = 3000;
                Hours(4);
                Expect(!At(id, camp), "contract, defend: but he leaves a camp he goes at when the odds pass the bar for breaking off", Did(id));
            }

            // ---------- what comes first ----------

            private void WhatComesFirst()
            {
                void First(string what, double inside, Action who, string verb, string party, string says)
                {
                    Fresh();
                    Garrison(inside);
                    PartyRow me = Ours("me", "Grishnakh", 1000, 110, 104);
                    me.InSettlement = Village;
                    int id = Guard(me, new[] { Village, Castle }, null, null, Castle, false, ("stay_hours", 24));
                    Hours(1);
                    who();
                    Hours(3);
                    Move? first = _moves.Where(m => m.Id == id && m.Hour > _start + 1 && (m.Move.Verb == "engage" || m.Move.Verb == "enter" || m.Move.Verb == "supply")).Select(m => (Move?)m.Move).FirstOrDefault();
                    Expect(first is Move f && f.Verb == verb && (party == null || f.Party == party), "guard.first-things: " + what + ": " + says, Did(id));
                }
                First("the castle is besieged by 500, and an enemy of 100 stands near him", 500, () => { Camp(500); Enemy("a", "Theoden", 100, 3, 0); }, "engage", "p_camp", "the siege first");
                First("600 march on the castle within his reach, and an enemy of 100 stands on the other side", 500, () => { Marches(Enemy("a", "Theoden", 600, 7, 90, 1), Castle); _hourWait(2); Enemy("b", "Boromir", 100, 6, 270); }, "engage", "p_a", "the one who marches on it first");
                First("an enemy of 3,000 comes near, and one of 100 stands near him", 3000, () => { NearVillage("a", "Theoden", 3000, 2.5); Enemy("b", "Boromir", 100, 4, 270); }, "enter", null, "his own danger first");
                First("an enemy of 300 near him, and the castle's stores nearly empty", 500, () => { Stores(30, 1000, 30, 500); Enemy("a", "Theoden", 300, 4, 90); }, "engage", "p_a", "the enemy before the food");
                First("the castle's stores are nearly empty", 500, () => Stores(30, 1000, 30, 500), "supply", null, "the food before his loop");

                // a food trip is broken off
                foreach (string why in new[] { "an enemy to strike", "danger", "a siege of the castle" })
                {
                    Fresh();
                    Garrison(1500);
                    Stores(30, 1000, 30, 500);
                    PartyRow me = Ours("me", "Grishnakh", 1000, 110, 104);
                    me.InSettlement = Village;
                    int id = Guard(me, null, null, null, Castle, false);
                    Hours(4);
                    bool fetches = Goes(id, "supply", null, Castle);
                    PartyRow who = why == "an enemy to strike" ? Enemy("a", "Theoden", 200, 5) : why == "danger" ? NearVillage("a", "Theoden", 2500, 2.5) : Camp(1000);
                    Hours(3);
                    Expect(fetches && (why == "danger" ? Goes(id, "enter") : At(id, who)), "contract, defend: he fetches food, and there is " + why + ": he breaks the trip off", (fetches ? "" : "he wasn't fetching food; ") + Did(id));
                }
            }

            private void _hourWait(int n) => Hours(n);

            // ---------- the end ----------

            private void HoldingLost()
            {
                foreach (bool next in new[] { false, true })
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, 110, 104);
                    me.InSettlement = Village;
                    int id = Guard(me, new[] { Castle, Village }, null, next ? new JObject { ["do"] = "goto", ["at"] = Keep } : null, Castle, true, ("start_stop", 1), ("stay_hours", 24));
                    Hours(3);
                    bool guards = Then(id) == null && Run(id) != null;
                    Told();
                    _more = s => s.SettlementById[Castle].Faction = "player_k";
                    Hours(2);
                    List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    Expect(guards && OnGuard(Then(id)) && (string)Then(id)["at"] == Village, "guard.ends: the castle falls: the order ends and he goes on guard at the nearest holding we still have" + (next ? "; the next order he carries doesn't start" : ""), "then " + Show(Then(id)) + "; " + Did(id));
                    Expect(told.Count == 1 && told[0].Contains("Orc Castle"), "guard.tells: and the agent is told, once" + (next ? " (with a next order)" : ""), Words(told));
                }
            }

            private void Idle()
            {
                foreach (var (days, want) in new[] { (4.0, 1), (2, 2), (0, 0) })
                {
                    int id = Hidden(out PartyRow me, out PartyRow foe, ("idle_days", days));
                    bool hid = Ever(id, "enter", null, Castle);
                    Told();
                    Hours(24 * 5);
                    List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    Expect(hid && told.Count == want && Run(id) != null, "orders.idle: he shelters in the castle for five days without a siege, idle_days " + N(days) + ": the agent is told " + (want == 0 ? "nothing" : want == 1 ? "once" : "every two days") + ", and the order goes on", (hid ? "" : "he never sheltered; ") + Words(told));
                }
                // one who rides his loop is never idle
                Fresh();
                int loop = Guard(Ours("me", "Grishnakh", 1000), new[] { Castle, Village });
                Hours(24 * 6);
                Expect(!Told().Any(t => t.Contains("Grishnakh")), "orders.idle: a guard who rides his loop for six days isn't idle, and nothing is told", Say(Stops(loop).Take(4)));
            }

            private void AfterALoad()
            {
                bool Again(int id)
                {
                    JObject saved = Runner.Export(id);
                    saved = saved == null ? null : JObject.Parse(saved.ToString());
                    Runner.Ended(id, "test: the game was closed");
                    return saved != null && Runner.Resume(saved, null) == null;
                }
                int g = Chase(out PartyRow me, out PartyRow foe);
                bool went = At(g, foe), kept = Again(g);
                me.Y += 3;
                Hours(1);
                Expect(went && kept && At(g, foe), "contract, defend: a save is loaded while he chases: he is still after the same enemy", (went ? "" : "he never set out; ") + (kept ? "" : "the order wasn't carried over; ") + Did(g));

                g = Hidden(out me, out foe);
                bool hid = Ever(g, "enter", null, Castle);
                double inAt = _moves.FirstOrDefault(m => m.Id == g && m.Move.Verb == "enter")?.Hour ?? _hour;
                Hours(1);
                kept = Again(g);
                foe.Y = 700;
                double from = _hour;
                while (_hour < inAt + 5) Hours(1);
                bool still = !Ever(g, "goto", null, null, from);
                Hours(4);
                Expect(hid && kept && still && Ever(g, "goto", null, null, from), "guard.inside-hours: a save is loaded while he shelters: his six hours go on from when he went in", (hid ? "" : "he never sheltered; ") + (kept ? "" : "the order wasn't carried over; ") + (still ? "" : "he came out too soon; ") + Did(g));

                // the siege he was told about isn't told again
                Fresh();
                Garrison(0);
                me = Ours("me", "Grishnakh", 1000, 110, 104);
                me.InSettlement = Village;
                g = Guard(me, new[] { Village });
                Hours(1);
                Camp(3000);
                Hours(3);
                int before = Told().Count(t => t.Contains("Grishnakh"));
                kept = Again(g);
                Told();
                Hours(5);
                List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                Expect(before == 1 && kept && told.Count == 0, "guard.siege-shelter: a save is loaded during the siege: the agent isn't told of the same siege a second time", before + " before; " + Words(told));
            }
        }
    }
}
