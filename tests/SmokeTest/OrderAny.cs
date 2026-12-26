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
        /// The unit order-any (ontology/units.yaml): what holds for a lord under any order, namely who helps in a fight, what is a danger and where he shelters from it, food, and what
        /// becomes of him when his order ends. Written from the unit's entries and its contract alone, without seeing the code built from them; each check begins with the id of the
        /// entry it tests. The orders run on a made-up world through Runner, with the game's thread replaced by catchers: a check looks at the moves the lords are given, at what starts
        /// after an order, and at the facts in the messages, never at their wording.
        /// </summary>
        private static void OrderAnyTests(string root)
        {
            var moveSink = Runner.MoveSink;
            var releaseSink = Runner.ReleaseSink;
            var thenSink = Runner.ThenSink;
            var nextSink = Runner.NextSink;
            double danger = Library.DangerHours.Default;
            Library.DangerHours.Default = 3;   // as the orders run in the game
            try
            {
                Brain.Reset("smoketest-any", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "any_orcs"), "live", "all") }, null);
                Runner.Reset();
                new AnyBench().Run();
            }
            catch (Exception e) { Check(false, "contract: what holds under any order: the checks ended early with " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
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

        /// <summary>Lords of the orcs under all kinds of orders, an hour at a time, with fights, enemies, sieges and markets put where a rule needs them.</summary>
        private sealed class AnyBench
        {
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly List<BattleRow> _battles = new List<BattleRow>();
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            private readonly Dictionary<int, JObject> _then = new Dictionary<int, JObject>();
            private JObject _next;   // what starts after an order that ended on the game's side
            private readonly List<KeyValuePair<string, JObject>> _nexts = new List<KeyValuePair<string, JObject>>();   // the same, with whose it is
            private readonly Dictionary<int, string> _freed = new Dictionary<int, string>();
            private double _hour = 270000, _scale = 1;
            private int _id = 9100, _read;
            private bool _seen;
            private Action<Snapshot> _more;   // what else is so in the world of this check

            private PartyRow Party(string id, string name, string faction, double strength, double x, double y, float speed = 4)
            {
                int men = (int)Math.Round(strength * _scale);
                var p = new PartyRow
                {
                    Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = men, SizeLimit = men, Strength = (float)strength, Speed = speed, FoodDays = 30, Gold = 5000,
                    X = (float)x, Y = (float)y, Doing = "Hold", Spottable = true
                };
                _parties.Add(p);
                _seen = false;
                return p;
            }

            private PartyRow Ours(string id, string name, double strength, double x, double y, float speed = 4) => Party(id, name, "orcs", strength, x, y, speed);
            private PartyRow Enemy(string id, string name, double strength, double x, double y, float speed = 4) => Party(id, name, "player_k", strength, x, y, speed);

            private Snapshot Picture()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-any";
                Add(s, new SettlementRow { Id = "town_orc", Name = "Orc Town", Kind = "town", Faction = "orcs", X = 130, Y = 160, Garrison = 300, GarrisonStrength = 400, Militia = 100, WallLevel = 1, MarketFood = 200 });
                _more?.Invoke(s);
                foreach (BattleRow b in _battles) b.StartHours = _hour;
                s.Battles.AddRange(_battles);
                return s;
            }

            private World Now() => Runner.WorldFor(Picture());

            private void Look()
            {
                Diag.Hours = _hour;
                Brain.Decide(Picture());
                _seen = true;
            }

            private void Hours(int n) { for (; n > 0; n--) { _hour++; Look(); } }

            /// <summary>A new day, long after the last one, with nobody about. Always six in the morning, so that a way takes as long every time.</summary>
            private void Fresh()
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;
                _scale = 1;
                _more = null;
                _parties.Clear();
                _battles.Clear();
                _then.Clear();
                Look();
                Told();
                _moves.Clear();
            }

            /// <summary>Put where he needs so many hours to a spot by the march clock, in a direction of his own (degrees from the east).</summary>
            private PartyRow Away(PartyRow p, double hours, double bearing, double x = SiteX, double y = SiteY)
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

            // ---------- fights ----------

            /// <summary>Where most fights are: four and a half hours from Orc Town, and far from everything else.</summary>
            private const float SiteX = 130, SiteY = 175;

            private static BattleSideRow SideOf(string faction, PartyRow[] who) => new BattleSideRow
            {
                Leader = who[0].Id, Faction = faction, Healthy = who.Sum(p => p.Men), StartHealthy = who.Sum(p => p.Men), Power = 1f, Advantage = 1f, Morale = 60f
            };

            /// <summary>A battle in the open, always just begun: nobody falls in it here. The first party of each side leads it.</summary>
            private BattleRow Fight(PartyRow[] ours, PartyRow[] theirs, string kind = "field", string place = null)
            {
                var b = new BattleRow { Key = theirs[0].Id + "@" + _hour.ToString("0.00", CultureInfo.InvariantCulture), Kind = kind, Settlement = place, X = ours[0].X, Y = ours[0].Y, StartHours = _hour, Attackers = SideOf(theirs[0].Faction, theirs), Defenders = SideOf(ours[0].Faction, ours) };
                foreach (PartyRow p in ours) { b.Defenders.Parties.Add(p.Id); p.InBattle = true; }
                foreach (PartyRow p in theirs) { b.Attackers.Parties.Add(p.Id); p.InBattle = true; }
                _battles.Add(b);
                return b;
            }

            /// <summary>Shagrat fights Halbarad at the usual spot.</summary>
            private BattleRow War(double ours, double theirs, float x = SiteX, float y = SiteY, string id = "", string friend = "Shagrat", string foe = "Halbarad") =>
                Fight(new[] { Ours("war" + id, friend, ours, x, y) }, new[] { Enemy("foe" + id, foe, theirs, x, y) });

            private void Over(BattleRow b, bool foeGone = true)
            {
                _battles.Remove(b);
                foreach (PartyRow p in _parties.Where(p => b.Attackers.Parties.Contains(p.Id) || b.Defenders.Parties.Contains(p.Id))) p.InBattle = false;
                if (foeGone) _parties.RemoveAll(p => p.Faction != "orcs" && (b.Attackers.Parties.Contains(p.Id) || b.Defenders.Parties.Contains(p.Id)));
            }

            // ---------- orders ----------

            private int Order(PartyRow lord, string tool, string at = null, string target = null, ToolDef own = null, JObject then = null, params (string Name, double Value)[] settings)
            {
                var o = new ToolOrder { Tool = tool, Def = own, Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = at, Target = target, Then = then };
                if (tool == "defend") o.Places.Add(at);
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                if (!_seen) Look();   // an order begins at once only for a lord the realm has seen where he stands
                Runner.Start(++_id, o);
                return _id;
            }

            /// <summary>An order without its own rule for shelter, so that only what a check is about can move him.</summary>
            private int Calm(PartyRow lord, string tool, string at = null, string target = null, params (string Name, double Value)[] settings) =>
                Order(lord, tool, at, target, null, null, settings.Concat(new[] { ("caution", 0.0) }).ToArray());

            private static ToolInstance Run(int id) => Runner.All().FirstOrDefault(t => t.Id == id);
            private string NameOf(int id) => Run(id)?.Order.LordName ?? "?";
            private Move? Last(int id) => _moves.Any(m => m.Key == id) ? _moves.Last(m => m.Key == id).Value : (Move?)null;
            private static string Say(Move m) => m.Verb + " " + (m.Party ?? m.Place ?? (m.Verb == "toward" ? m.X.ToString("0") + "," + m.Y.ToString("0") : ""));
            private string Did(params int[] ids) => string.Join("; ", ids.Select(id => NameOf(id) + ": " + string.Join(", ", _moves.Where(m => m.Key == id).Select(m => Say(m.Value)).DefaultIfEmpty("nothing"))));

            /// <summary>He is riding to that fight: his last move goes at somebody on the enemy's side of it.</summary>
            private bool Helps(int id, BattleRow b) => Last(id) is Move m && m.Verb == "engage" && b.Attackers.Parties.Contains(m.Party);

            /// <summary>What the orders told the agent since the last look, a message each.</summary>
            private List<string> Told()
            {
                Files.FlushAll();
                string all = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl"));
                string fresh = all.Length > _read ? all.Substring(_read) : "";
                _read = all.Length;
                return fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Where(j => (string)j["kind"] == "tool").Select(j => (string)j["text"]).ToList();
            }

            private static string N(double d) => double.IsNaN(d) ? "none" : Math.Round(d, 2).ToString(CultureInfo.InvariantCulture);

            public void Run()
            {
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => _freed[id] = NameOf(id) + ", " + Run(id)?.Order.Tool + ": " + why;
                Runner.ThenSink = (id, then) => _then[id] = then;
                Runner.NextSink = (o, then) => { _next = then; _nexts.Add(new KeyValuePair<string, JObject>(o?.LordName, then)); };
                WhoHelps();
                HowMany();
                InTime();
                AtWorst();
                KeptBack();
                Bandits();
                OneFight();
                AttackTogether();
                Armies();
                FromACamp();
                CampLeaderStays();
                CampPartOnlyToWin();
                CampNotBitByBit();
                TurningBack();
                TheEnemyHeGoesAt();
                HowDangerous();
                OneInDanger();
                BesideEachOther();
                AttackBeforeDanger();
                WhereHeShelters();
                ComingOut();
                HeldWhereHeIs();
                WeakPlaces();
                WhichFirst();
                Shadows();
                Food();
                HowItEnds();
                NearestHolding();
                LostPlaces();
                NextOrderRefused();
                OutOfAnArmy();
                OutOfAnArmyWithoutHim();
                GuardTriedAgain();
                NothingAfterIt();
                RulersByHand();
                RulersOrdersOver();
                OverInASiege();
                PlainSums();
                AfterALoad();
                OneAnswer();
                string[] handed = _freed.Values.Distinct().ToArray();
                Check(handed.Length == 0, "orders.over: in all of this no lord was handed back to the game (" + (handed.Length == 0 ? "none" : string.Join("; ", handed)) + ")");
            }

            // ---------- who helps ----------

            private static readonly string[] Free = { "hold", "patrol", "defend", "recruit", "reserve" }, Busy = { "rest", "garrison", "goto", "sell", "supply", "screen", "watch", "follow", "join", "relieve", "engage", "own" };

            /// <summary>He gets an order of that kind which gives him nothing to do near the fight.</summary>
            private int Under(string kind, PartyRow p)
            {
                switch (kind)
                {
                    case "hold": return Calm(p, "hold");
                    case "patrol": return Calm(p, "patrol", "castle_two");
                    case "defend": return Calm(p, "defend", "castle_two", null, ("strike_below", 0.1));
                    case "reserve": case "follow": return Calm(p, kind, null, "p_back");
                    case "join": return Calm(p, "join", null, "p_head");
                    case "goto": return Calm(p, "goto", "castle_two");
                    case "relieve": return Calm(p, "relieve", "castle_two");
                    case "engage": return Calm(p, "engage", null, "p_stray", ("give_up_odds", 10));
                    case "screen": case "watch": return Calm(p, kind, "castle_two");
                    case "supply": return Calm(p, "supply", "castle_two");
                    case "garrison": return Calm(p, "garrison", "town_orc", null, ("stay_inside", 0));
                    case "own": return Order(p, "wait_there", "castle_two", null, Waits(), null, ("caution", 0));
                    case "own recruiting": return Order(p, "home_recruit", "castle_two", null, Waits("home_recruit"), null, ("caution", 0));
                    default: return Calm(p, kind, "town_orc");   // recruit, rest, sell
                }
            }

            /// <summary>An order an agent wrote itself, with a name that says nothing: he waits.</summary>
            private static ToolDef Waits(string name = "wait_there")
            {
                ToolDef d = ToolDef.FromJson("{\"tool\": \"" + name + "\", \"about\": \"waits\", \"takes\": {\"at\": \"own_fort: a place\"}, \"start\": \"wait\", \"states\": {\"wait\": {\"about\": \"waits\", \"do\": \"near at\", "
                                             + "\"when\": [{\"if\": \"besieged(at)\", \"go\": \"over\"}]}, \"over\": {\"end\": \"hold\"}}}", name, "orcs");
                if (d.Problems.Count > 0) throw new InvalidOperationException("the test's own order: " + string.Join("; ", d.Problems));
                return d;
            }

            /// <summary>Others whom some orders name: a lord to back or follow, one who leads an army, an enemy far off. None of them has an order.</summary>
            private void Bystanders()
            {
                Ours("back", "Lagduf", 100, 60, 60);
                PartyRow head = Ours("head", "Gorbag", 100, 62, 58);
                head.ArmyLeader = head.Id;
                head.ArmyMen = head.Men;
                head.ArmyParties = 1;
                head.ArmyStrength = head.Strength;
                Enemy("stray", "Denethor", 50, 60, 250, 0.3f);
            }

            private void WhoHelps()
            {
                // whatever his order, he rides when that makes us the stronger, and takes up his order again afterwards
                foreach (string kind in Free.Concat(Busy))
                {
                    Fresh();
                    Bystanders();
                    PartyRow me = Away(Ours("me", "Grishnakh", 1000, 0, 0), 4.5, 270);
                    if (kind == "rest" || kind == "garrison") { me.X = 130; me.Y = 160; me.InSettlement = "town_orc"; if (kind == "rest") me.SizeLimit = me.Men * 3; }
                    Look();
                    int id = Under(kind, me);
                    Hours(2);
                    Move? own = Last(id);
                    bool quiet = !(own is Move o && o.Verb == "engage" && o.Party == "p_foe");
                    Told();
                    BattleRow b = War(500, 900);
                    Hours(2);
                    bool rides = Helps(id, b);
                    string told = string.Join(" / ", Told());
                    Check(quiet && rides, "orders.helps: a lord of 1,000 on the order " + kind + ", four and a half hours from a fight of 500 of ours against 900: he rides to help (" + Did(id) + ")");
                    Check(told.Contains("Grishnakh") && told.Contains("Shagrat"), "orders.helps: and the agent is told who rides to whose help (" + kind + "; " + told + ")");
                    Over(b);
                    Hours(2);
                    Move? again = Last(id);
                    Check(rides && again is Move a && own is Move w && (kind == "defend" ? a.Verb != "engage" && !Run(id).Finished : a.Verb == w.Verb && a.Place == w.Place && a.Party == w.Party), "orders.helps: and when the fight is over his order goes on (" + kind + "; " + Did(id) + ")");
                }
            }

            /// <summary>One of our lords beside a fight: his strength, how many hours off, his order, and whether he should ride.</summary>
            private sealed class Lord
            {
                public double Strength, Hours;
                public string Kind;
                public bool Goes;
                public int Id;
            }

            private static Lord L(double strength, double hours, string kind, bool goes) => new Lord { Strength = strength, Hours = hours, Kind = kind, Goes = goes };
            private static readonly string[] Names = { "Grishnakh", "Radbug", "Ufthak", "Muzgash", "Golfimbul" };

            /// <summary>Shagrat fights, and of the lords about, each on his order, just these ride to help; whoever got his order first.</summary>
            private void Sent(string entry, string what, double ours, double theirs, Lord[] lords, Action more = null, double men = 1)
            {
                string wrong = null;
                foreach (bool backwards in new[] { false, true })
                {
                    Fresh();
                    Bystanders();
                    PartyRow[] p = lords.Select((l, i) => Away(Ours("l" + i, Names[i], l.Strength, 0, 0), l.Hours, 200 + 35 * i)).ToArray();
                    more?.Invoke();
                    Look();
                    foreach (int i in backwards ? Enumerable.Range(0, lords.Length).Reverse() : Enumerable.Range(0, lords.Length)) lords[i].Id = Under(lords[i].Kind, p[i]);
                    Hours(2);
                    BattleRow b = War(ours, theirs);
                    b.Defenders.Healthy = b.Defenders.StartHealthy = (int)(ours * men);   // more men of the same strength: they hold out longer, and only the strengths decide who is sent
                    Hours(3);
                    if (lords.Any(l => Helps(l.Id, b) != l.Goes)) wrong = wrong ?? Did(lords.Select(l => l.Id).ToArray());
                }
                Check(wrong == null, entry + ": " + ours + " of ours fight " + theirs + "; " + string.Join(", ", lords.Select((l, i) => Names[i] + " with " + l.Strength + ", " + N(l.Hours) + " hours off (" + l.Kind + ")" + (l.Goes ? " rides" : " stays"))) + ": " + what + (wrong == null ? "" : " (" + wrong + ")"));
            }

            private void HowMany()
            {
                Sent("orders.helps", "together no stronger than the enemy, so nobody goes", 500, 900, new[] { L(300, 3, "hold", false) });
                Sent("orders.helps", "just as strong isn't stronger", 700, 900, new[] { L(100, 3, "hold", false), L(100, 4, "goto", false) }, null, 2);
                Sent("orders.helps", "one more would make us the stronger", 700, 900, new[] { L(150, 3, "hold", true), L(100, 4, "goto", true) }, null, 2);
                Sent("orders.all-help", "alone neither would tip it, but all who can go together do", 500, 900, new[] { L(400, 3, "hold", true), L(400, 4, "goto", true) });
                // lords with nothing pressing: the nearest first, until our side is twice the enemy
                foreach (string kind in Free)
                    Sent("orders.helps-enough", "with the three nearest we are twice as strong (" + kind + ")", 1000, 900, new[] { L(300, 5.5, kind, false), L(300, 2.5, kind, true), L(300, 4.5, kind, true), L(300, 3.5, kind, true) });
                Sent("orders.helps-enough", "the first two make it exactly twice, which is enough", 1200, 900, new[] { L(300, 2.5, "hold", true), L(300, 3.5, "hold", true), L(300, 4.5, "hold", false) });
                Sent("orders.helps-enough", "already twice as strong, so nobody is needed", 1810, 900, new[] { L(300, 2.5, "hold", false), L(300, 3.5, "goto", false) });
                // busy ones: only while our side is under one and a half times
                foreach (string kind in Busy.Where(k => k != "rest" && k != "garrison" && k != "engage"))   // three sent at one enemy have set out together
                    Sent("orders.helps-enough", "with the two nearest we are over one and a half times as strong (" + kind + ")", 1000, 900, new[] { L(200, 4.5, kind, false), L(200, 2.5, kind, true), L(200, 3.5, kind, true) });
                foreach (string kind in new[] { "rest", "garrison" })
                    Sent("orders.helps-enough", "one who rests or is in a garrison is busy like others (" + kind + ")", 1400, 900, new[] { L(200, 4.5, kind, false), L(200, 5, "hold", true) });
                Sent("contract, who helps", "an agent's own order counts as busy", 1400, 900, new[] { L(200, 3, "own", false) });
                Sent("contract, who helps", "but not one whose name says that he recruits", 1400, 900, new[] { L(200, 3, "own recruiting", true) });
                // those with nothing pressing first, however far
                Sent("orders.helps-enough", "the one with nothing pressing goes first, and then the busy one isn't needed though he is nearer", 1000, 900, new[] { L(400, 2.5, "goto", false), L(400, 5.5, "hold", true) });
                Sent("orders.helps-enough", "the one with nothing pressing isn't enough, so the busy one goes too", 1000, 900, new[] { L(250, 2.5, "goto", true), L(250, 5.5, "hold", true) });
                Sent("orders.helps-enough", "over one and a half times as strong already: only the one with nothing pressing goes, to win it bigger", 1400, 900, new[] { L(400, 2.5, "goto", false), L(300, 5.5, "patrol", true) });

                // one who is told to stand where he is after his order has ended rides like any other, and so does one after a save is loaded
                foreach (var (loaded, needed) in new[] { (false, true), (true, true), (false, false) })
                {
                    Fresh();
                    PartyRow me = Away(Ours("me", "Grishnakh", 1000, 0, 0), 4.5, 270);
                    me.X = 130;
                    me.Y = 160;
                    me.InSettlement = "town_orc";
                    Look();
                    int id = Calm(me, "goto", "town_orc");
                    Hours(3);
                    bool stands = Run(id)?.Finished == true && !_freed.ContainsKey(id);
                    if (loaded)
                    {
                        JObject saved = Runner.Export(id);
                        saved = saved == null ? null : JObject.Parse(saved.ToString());
                        Runner.Ended(id, "test: the game was closed");
                        if (saved == null || Runner.Resume(saved, null) != null) { Check(false, "contract, whom it holds for: a lord whom goto has left standing is kept in the save, so that he helps after it is loaded too (" + (saved == null ? "he isn't in it" : "his order isn't carried on") + ")"); continue; }
                    }
                    BattleRow b = War(needed ? 500 : 1400, 900);
                    Hours(2);
                    bool rides = Helps(id, b);
                    Over(b);
                    Hours(2);
                    Check(stands && rides && Last(id) is Move m && m.Verb != "engage", "contract, whom it holds for: a lord whom goto has left standing in Orc Town" + (loaded ? ", after a save is loaded," : "") + (needed ? "" : ", who has nothing pressing, though 1,400 fight only 900,") + " rides to help and then stands there again (" + (stands ? "" : "he isn't as this check means him to be; ") + Did(id) + ")");
                }
            }

            private void InTime()
            {
                // the hours the fight should last are read from the module's own clock
                double Lasts(double ours, double theirs) { Fresh(); return Runner.HoursLeft(War(ours, theirs), Now()); }
                double lasts = Lasts(500, 900), spare = Math.Max(1, 0.2 * lasts);
                foreach (var (off, goes) in new[] { (-0.7, true), (0.7, false) })
                    Sent("orders.time-to-spare", "the fight should last " + N(lasts) + " hours, and he must have " + N(spare) + " to spare", 500, 900, new[] { L(1500, lasts - spare + off, "hold", goes) });
                // a short fight, in which our side has few men left: a fifth of its hours is less than an hour, and an hour it must be
                double few = 0.5, brief = 99;
                for (; few > 0.002 && brief > 3.6; few *= 0.8)
                {
                    Fresh();
                    BattleRow b = War(500, 900);
                    b.Defenders.Healthy = b.Defenders.StartHealthy = (int)(500 * few);
                    brief = Runner.HoursLeft(b, Now());
                }
                few /= 0.8;
                Check(brief > 2 && brief < 4.5, "orders.time-to-spare: the next check has a short fight to go by (" + N(brief) + " hours)");
                foreach (var (off, goes) in new[] { (-0.3, true), (0.3, false) })
                    Sent("orders.time-to-spare", "our side has few men left and the fight should last only " + N(brief) + " hours: he must have a whole hour to spare", 500, 900, new[] { L(1500, brief - 1 + off, "hold", goes) }, null, few);
                // by the time he needs, not by how far he is
                foreach (var (speed, goes) in new[] { (4f, true), (1.2f, false) })
                {
                    Fresh();
                    PartyRow me = Away(Ours("me", "Grishnakh", 1500, 0, 0), 5, 270);
                    me.Speed = speed;
                    Look();
                    int id = Under("hold", me);
                    BattleRow b = War(500, 900);
                    Hours(2);
                    Check(Helps(id, b) == goes, "orders.helps: a lord five hours off at the usual pace rides to help" + (goes ? "" : ", and one as far away at a third of it, who would come too late, doesn't") + " (" + Did(id) + ")");
                }
            }

            private void AtWorst()
            {
                // an enemy who could reach the fight in time counts, whatever he is doing
                foreach (var (hours, goes) in new[] { (5.0, false), (40.0, true) })
                    Sent("orders.at-worst", "an enemy of 800 " + N(hours) + " hours from the fight " + (goes ? "can't be there in time" : "could be there in time, and with him they are the stronger"), 500, 900, new[] { L(1000, 4, "hold", goes), L(100, 5, "goto", false) },
                         () => Away(Enemy("near", "Theoden", 800, 0, 0), hours, 90));

                // one who shelters: the enemies he hides from count too. The host is so slow that it could never reach the fight itself
                foreach (string kind in new[] { "hold", "goto" })
                    foreach (var (ours, goes) in new[] { (kind == "hold" ? 1700.0 : 1400.0, true), (1180.0, false) })
                    {
                        Fresh();
                        PartyRow me = Ours("me", "Grishnakh", 400, 130, 156);
                        PartyRow host = Enemy("host", "Theoden", 620, 130, 152, 0.3f);
                        Look();
                        int id = kind == "hold" ? Order(me, "hold") : Order(me, "goto", "castle_two");
                        Hours(1);
                        bool aside = Last(id) is Move m && m.Verb == "enter" && m.Place == "town_orc";
                        me.X = 130;
                        me.Y = 160;
                        me.InSettlement = "town_orc";
                        Hours(1);
                        BattleRow b = War(ours, 1000);
                        Hours(2);
                        Check(aside && Helps(id, b) == goes, "orders.all-help: a lord of 400 (" + kind + ") shelters in Orc Town from a host of 620, and " + ours + " of ours fight 1,000 nearby: with him we " + (goes ? "would be stronger even with that host against us, so he rides"
                                                             : "would be stronger, but not with that host against us as well, so he stays inside") + " (" + (aside ? "" : "he isn't in shelter as this check means him to be; ") + Did(id) + ")");
                    }

                foreach (var (ours, goes) in new[] { (900.0, true), (690.0, false) })
                {
                    Fresh();
                    PartyRow hides = Ours("me", "Grishnakh", 400, 130, 156), other = Away(Ours("l1", "Radbug", 300, 0, 0), 5, 200);
                    Enemy("host", "Theoden", 620, 130, 152, 0.3f);
                    Look();
                    int inside = Order(hides, "hold"), free = Calm(other, "hold", null, null, ("help_back_at", 0));
                    Hours(1);
                    bool aside = Last(inside) is Move m && m.Verb == "enter";
                    hides.X = 130;
                    hides.Y = 160;
                    hides.InSettlement = "town_orc";
                    Hours(1);
                    BattleRow b = War(ours, 1000);
                    b.Defenders.Healthy = b.Defenders.StartHealthy = 1500;
                    Hours(2);
                    Check(aside && !Helps(inside, b) && Helps(free, b) == goes, "contract, who helps: " + ours + " of ours fight 1,000; 400 shelter from a host of 620, which with all of us there would tip the fight, and 300 stand elsewhere: the first stay inside, and without them the others " + (goes ? "are enough, so they ride" : "aren't enough, so nobody rides")
                                                                                 + " (" + (aside ? "" : "he isn't in shelter as this check means him to be; ") + Did(inside, free) + ")");
                }

                // one whose own place an enemy marches on
                Fresh();
                PartyRow guard = Away(Ours("me", "Grishnakh", 1000, 0, 0), 4.5, 315);
                PartyRow army = Enemy("army", "Theoden", 900, 163, 100, 1);
                army.Doing = "BesiegeSettlement";
                army.TargetSettlement = "castle_two";
                army.Tx = 140;
                army.Ty = 100;
                Look();
                int keeps = Calm(guard, "defend", "castle_two", null, ("strike_below", 0.1));
                Hours(4);
                BattleRow war = War(500, 900);
                Hours(2);
                Check(Helps(keeps, war), "orders.all-help: a guard of Orc Keep rides to a fight of 500 of ours against 900 though an enemy marches on the Keep (" + Did(keeps) + ")");
            }

            /// <summary>Only a battle, a raid or a siege that holds him, or an order to stay no matter what, keeps a lord back.</summary>
            private void KeptBack()
            {
                void Stays(string entry, string what, Func<PartyRow, int> order, Action<PartyRow> held, bool stays = true)
                {
                    Fresh();
                    PartyRow me = Away(Ours("me", "Grishnakh", 1000, 0, 0), 4.5, 270);
                    Look();
                    int id = order(me);
                    held(me);
                    Hours(2);
                    BattleRow b = War(500, 900);
                    Hours(3);
                    Check(Helps(id, b) == !stays, entry + ": " + what + " (" + Did(id) + ")");
                }
                void InTown(PartyRow p) { p.X = 130; p.Y = 160; p.InSettlement = "town_orc"; }
                Stays("orders.all-help", "a lord in a garrison told to stay no matter what doesn't ride to help", p => { InTown(p); return Calm(p, "garrison", "town_orc", null, ("stay_inside", 1)); }, p => { });
                Stays("orders.all-help", "one in a garrison without that does", p => { InTown(p); return Calm(p, "garrison", "town_orc", null, ("stay_inside", 0)); }, p => { }, false);
                Stays("orders.all-help", "a lord in a battle of his own stays in it", p => Calm(p, "hold"), p => Fight(new[] { p }, new[] { Enemy("own", "Boromir", 300, p.X, p.Y) }));
                Stays("orders.all-help", "a lord who is raiding a village stays at it", p => Calm(p, "raid", "village_men"), p => p.Raiding = "village_men");
                Stays("orders.all-help", "a lord inside a besieged town can't leave it", p => { InTown(p); return Calm(p, "hold"); }, p =>
                {
                    PartyRow camp = Enemy("camp", "Theoden", 3000, 131, 161, 0.3f);
                    camp.Besieging = camp.TargetSettlement = "town_orc";
                    camp.Doing = "BesiegeSettlement";
                    _more = s => { s.SettlementById["town_orc"].BesiegedBy = "player_k"; s.SettlementById["town_orc"].Besieger = "p_camp"; };
                });
                // on his way to buy food, or with few men left: he goes all the same
                Stays("orders.all-help", "a lord on his way to buy food rides to help", p => { p.FoodDays = 1; return Calm(p, "goto", "castle_two"); }, p => { }, false);
                foreach (string kind in new[] { "hold", "goto" }) Stays("orders.all-help", "a lord with a quarter of his ranks left rides to help (" + kind + ")", p => { p.SizeLimit = p.Men * 4; return Under(kind, p); }, p => { }, false);

                // a fight of the human player is over on the spot, and an ally's fight counts only where somebody of ours sees it
                foreach (bool human in new[] { true, false })
                {
                    Fresh();
                    PartyRow me = Away(Ours("me", "Grishnakh", 1000, 0, 0), 4.5, 270);
                    Look();
                    int id = Under("hold", me);
                    Hours(1);
                    BattleRow b = War(500, 900);
                    if (human) _more = s => { s.PlayerParty = "p_foe"; s.HumanPlays = true; };
                    Hours(2);
                    Check(Helps(id, b) == !human, "contract, who helps: " + (human ? "nobody rides to a fight with the human player in person" : "the same fight without him: he rides") + " (" + Did(id) + ")");
                }
                foreach (bool seen in new[] { true, false })
                {
                    Fresh();
                    PartyRow me = Away(Ours("me", "Grishnakh", 1000, 0, 0), 4.5, 270);
                    Look();
                    int id = Under("hold", me);
                    Hours(1);
                    PartyRow ally = Party("ally", "Khamul", "dg", 500, SiteX, SiteY), foe = Enemy("foe", "Halbarad", 900, SiteX, SiteY);
                    BattleRow b = Fight(new[] { ally }, new[] { foe });
                    _more = s => { Ally(s); if (!seen) { s.WatchedSees.Remove("p_ally"); s.WatchedSees.Remove("p_foe"); } };
                    Hours(2);
                    Check(Helps(id, b) == seen, "orders.helps: an ally's lord fights " + (seen ? "where we see it: he rides to help" : "where nobody of ours sees it: he stays") + " (" + Did(id) + ")");
                }
            }

            private static void Ally(Snapshot s)
            {
                s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" }, Allies = { "orcs" } };
                s.Factions["orcs"].Allies.Add("dg");
                s.Factions["player_k"].AtWar.Add("dg");
                s.FactionNames["dg"] = "Dol Guldur";
            }

            private PartyRow Band(string id, string name, double strength, double x, double y, string kin = "stalkers")
            {
                PartyRow p = Party(id, name, kin, strength, x, y);
                p.Kind = "bandit";
                p.Leader = null;
                return p;
            }

            /// <summary>Bands of bandits are about, of two kinds, at war with everybody.</summary>
            private static void BandsAbout(Snapshot s)
            {
                foreach (string kin in new[] { "stalkers", "corsairs" })
                {
                    s.Factions[kin] = new FactionRow { Id = kin, Name = kin, AtWar = { "orcs", "player_k" } };
                    s.FactionNames[kin] = kin;
                    s.HostileToWatched.Add(kin);
                    s.HostileToPlayer.Add(kin);
                }
            }

            private void Bandits()
            {
                void Hunted(string entry, string what, double ours, double band, Lord[] lords, Action more = null)
                {
                    Fresh();
                    Bystanders();
                    _more = BandsAbout;
                    PartyRow[] p = lords.Select((l, i) => Away(Ours("l" + i, Names[i], l.Strength, 0, 0), l.Hours, 200 + 35 * i)).ToArray();
                    more?.Invoke();
                    Look();
                    for (int i = 0; i < p.Length; i++) lords[i].Id = Under(lords[i].Kind, p[i]);
                    Hours(1);
                    BattleRow b = Fight(new[] { Ours("war", "Shagrat", ours, SiteX, SiteY) }, new[] { Band("foe", "Mirkwood Stalkers", band, SiteX, SiteY) });
                    Hours(3);
                    Check(lords.All(l => Helps(l.Id, b) == l.Goes), entry + ": " + ours + " of ours fight a band of " + band + "; " + string.Join(", ", lords.Select((l, i) => Names[i] + " with " + l.Strength + " (" + l.Kind + ")" + (l.Goes ? " rides" : " stays"))) + ": " + what + " (" + Did(lords.Select(l => l.Id).ToArray()) + ")");
                }
                Hunted("orders.helps", "the same rule as in any fight", 300, 400, new[] { L(300, 2.5, "hold", true), L(300, 3.5, "goto", false) });
                Hunted("orders.helps-enough", "over one and a half times as strong already: the one with nothing pressing goes, the busy one doesn't", 700, 400, new[] { L(100, 2.5, "hold", true), L(100, 2, "goto", false) });
                Hunted("orders.helps-enough", "twice as strong already", 810, 400, new[] { L(100, 2.5, "hold", false) });
                Hunted("orders.bandit-fight", "an enemy lord of 900 nearby joins no band's fight, so they go", 300, 400, new[] { L(300, 2.5, "hold", true) }, () => Away(Enemy("near", "Theoden", 900, 0, 0), 5, 90));
                Hunted("orders.bandit-fight", "another band of the same kind, 300, could join it, so they are the stronger", 300, 400, new[] { L(300, 2.5, "hold", false) }, () => Band("more", "More Stalkers", 300, SiteX + 2, SiteY + 1));
                // and no band joins a lord's fight
                Sent("orders.bandit-fight", "a band of 900 nearby doesn't join a lord's fight, so he goes", 500, 900, new[] { L(1000, 4, "hold", true) }, () => { _more = BandsAbout; Band("more", "Mirkwood Stalkers", 900, SiteX + 3, SiteY + 3); });
            }

            /// <summary>Two fights at once: a lord counts only in the one he would reach first among those he would be sent to.</summary>
            private void OneFight()
            {
                void Two(string what, (double Ours, double Theirs, double X) first, (double Ours, double Theirs, double X) second, (double Strength, double X, string Kind, int Goes)[] lords)
                {
                    Fresh();
                    Bystanders();
                    PartyRow[] p = lords.Select((l, i) => Ours("l" + i, Names[i], l.Strength, l.X, SiteY + 10)).ToArray();
                    Look();
                    int[] ids = lords.Select((l, i) => Under(l.Kind, p[i])).ToArray();
                    Hours(1);
                    BattleRow a = War(first.Ours, first.Theirs, (float)first.X, SiteY), b = War(second.Ours, second.Theirs, (float)second.X, SiteY, "2", "Gorgol", "Boromir");
                    Hours(3);
                    Check(ids.Select((id, i) => (Helps(id, a) ? 1 : Helps(id, b) ? 2 : 0) == lords[i].Goes).All(x => x), "orders.one-fight: " + what + " (" + Did(ids) + ")");
                }
                Two("one lord of 1,100 between two fights of 1,500 against 1,400 far from each other, nearer to the first: he goes to the first", (1500, 1400, 90), (1500, 1400, 240), new[] { (1100.0, 130.0, "hold", 1) });
                Two("one lord of 1,100 four hours from one fight of 500 against 900 and six from another: he goes to the nearer one, though he could be in time for both", (500, 900, 117), (500, 900, 150), new[] { (1100.0, 131.0, "hold", 1) });
                Two("the same with the nearer fight named second: it is the nearer one all the same", (500, 900, 150), (500, 900, 117), new[] { (1100.0, 131.0, "hold", 2) });
                Two("two lords of 1,100 between two such fights, both nearer to the first, which needs only one of them: the other goes to the second", (500, 900, 117), (500, 900, 150), new[] { (1100.0, 129.0, "goto", 1), (1100.0, 131.0, "goto", 2) });
                Two("two such fights, one lord of 1,100 who is the nearest to both and one farther off: the first goes to the fight he reaches first, and doesn't count in the other, so the second goes there", (500, 900, 117), (500, 900, 150), new[] { (1100.0, 131.0, "goto", 1), (1100.0, 172.0, "goto", 2) });
                Two("two fights each lost by 400 without help, and two lords of 1,000, each beside one of them: each goes to his own", (500, 900, 90), (500, 900, 240), new[] { (1000.0, 95.0, "hold", 1), (1000.0, 235.0, "hold", 2) });
                Two("the nearer fight doesn't need him, so he goes to the farther one", (2000, 900, 112), (800, 900, 150), new[] { (1500.0, 125.0, "hold", 2) });
            }

            /// <summary>Lords who have set out together to attack an enemy aren't called away; one who strikes alone is.</summary>
            private void AttackTogether()
            {
                foreach (int many in new[] { 1, 2 })
                {
                    Fresh();
                    Enemy("prey", "Denethor", 1000, 165, 200, 1);
                    PartyRow[] p = Enumerable.Range(0, many).Select(i => Ours("l" + i, Names[i], 1000, 125 + 5 * i, 190)).ToArray();
                    Look();
                    int[] ids = p.Select(x => Calm(x, "engage", null, "p_prey", ("give_up_odds", 10))).ToArray();
                    Hours(1);
                    bool struck = ids.All(i => Last(i) is Move m && m.Party == "p_prey");
                    BattleRow b = War(500, 900);
                    Hours(3);
                    Check(struck && ids.All(i => Helps(i, b) == (many == 1)), "orders.attack-together: " + (many == 1 ? "a lord on his way to attack an enemy alone is called to a fight" : "two lords on their way to attack the same enemy together aren't called away to a fight")
                                                                             + " of 500 of ours against 900 (" + (struck ? "" : "they weren't on their way; ") + Did(ids) + ")");
                }
                Fresh();
                PartyRow camp = Enemy("camp", "Theoden", 1000, 141, 101, 0.3f);
                camp.Besieging = camp.TargetSettlement = "castle_two";
                camp.Doing = "BesiegeSettlement";
                _more = s => { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = "p_camp"; s.SettlementById["castle_two"].GarrisonStrength = 0; };
                PartyRow[] both = Enumerable.Range(0, 2).Select(i => Away(Ours("l" + i, Names[i], 700, 0, 0), 6 + i, 90 + 20 * i, 141, 101)).ToArray();
                Look();
                int[] relief = both.Select(x => Calm(x, "relieve", "castle_two")).ToArray();
                Hours(2);
                bool ride = relief.All(i => Last(i) is Move m && m.Party == "p_camp");
                BattleRow other = War(500, 900, 141, 135);
                Hours(3);
                Check(ride && relief.All(i => Last(i) is Move m && m.Party == "p_camp"), "orders.attack-together: two lords of 700 who are riding together against a siege camp of 1,000 aren't called to a fight of 500 of ours against 900 (" + (ride ? "" : "they weren't on their way; ") + Did(relief) + ")");

                // one who only rides along with him doesn't make it an attack together
                Fresh();
                Enemy("prey", "Denethor", 1000, 165, 200, 1);
                PartyRow head = Ours("l0", Names[0], 1000, 125, 190), escort = Ours("l1", Names[1], 100, 126, 190);
                Look();
                int lead = Calm(head, "engage", null, "p_prey", ("give_up_odds", 10)), with = Calm(escort, "follow", null, "p_l0");
                Hours(1);
                BattleRow war = War(500, 900);
                Hours(3);
                Check(Helps(lead, war), "orders.attack-together: a lord on his way to attack with only his escort is called to a fight like one alone (" + Did(lead, with) + ")");
            }

            private void Lead(PartyRow head, params PartyRow[] members)
            {
                head.ArmyLeader = head.Id;
                head.ArmyMen = head.Men + members.Sum(m => m.Men);
                head.ArmyParties = 1 + members.Length;
                head.ArmyStrength = head.Strength + members.Sum(m => m.Strength);
                foreach (PartyRow m in members)
                {
                    m.X = head.X;
                    m.Y = head.Y;
                    m.ArmyLeader = head.Id;
                    m.Attached = true;
                }
            }

            private void Armies()
            {
                Fresh();
                PartyRow head = Away(Ours("head", "Grishnakh", 400, 0, 0), 4, 270), one = Ours("m1", "Radbug", 350, 0, 0), two = Ours("m2", "Ufthak", 250, 0, 0);
                Lead(head, one, two);
                Look();
                int leads = Under("hold", head), member = Under("hold", one);
                Hours(1);
                _moves.Clear();
                BattleRow b = War(500, 900);
                Hours(3);
                Check(Helps(leads, b) && !Helps(member, b), "orders.army-helps: an army of 1,000 in all, its leader with 400 himself: he rides to help 500 against 900, and the lord marching in it gets no move of his own (" + Did(leads, member) + ")");

                // while its leader still waits for his lords
                Fresh();
                head = Away(Ours("head", "Grishnakh", 1000, 0, 0), 3, 270);   // nearer, so he would be the one to go
                one = Away(Ours("m1", "Radbug", 1000, 0, 0), 4.5, 300);
                Lead(head);
                Look();
                int gathers = Gather(head, one), comes = Calm(one, "join", null, "p_head");
                one.ArmyLeader = head.Id;   // called into the army, and still on his way
                Hours(2);
                bool waits = Run(gathers)?.Finished == false;
                b = War(500, 900);
                Hours(3);
                Check(waits && !Helps(gathers, b) && Helps(comes, b), "orders.army-helps: a leader still gathering his lords stays, and one on his way to him is sent to 500 of ours against 900 (" + (waits ? "" : "the army isn't gathering as this check means it to; ") + Did(gathers, comes) + ")");
                Over(b);
                Hours(2);
                Check(Last(comes) is Move j && j.Verb == "join", "orders.army-helps: and after the fight he rides on to the army (" + Did(comes) + ")");
            }

            private int Gather(PartyRow head, params PartyRow[] lords)
            {
                var o = new ToolOrder { Tool = "gather", Lord = head.Leader, LordName = head.Name, Party = head.Id, At = "town_orc" };
                foreach (PartyRow p in lords) o.Lords.Add(p.Leader);
                o.Settings["caution"] = 0;
                if (!_seen) Look();
                Runner.Start(++_id, o);
                return _id;
            }

            /// <summary>
            /// Our camp before Fornost, a fight two hours from it. The lords outside the camp go first; if those needed from the camp are less than half of it they go and come back, and if
            /// they are half or more, all go, the leader too, and nobody goes back to it.
            /// </summary>
            private void FromACamp()
            {
                void Camp(string what, double ours, double theirs, double leader, double[] others, double outside, int go, bool given, double men = 1)
                {
                    Fresh();
                    var all = new List<PartyRow> { Ours("head", "Gorbag", leader, 168, 101) };
                    for (int i = 0; i < others.Length; i++) all.Add(Ours("l" + i, Names[i], others[i], 168 - i * 0.5, 99));
                    foreach (PartyRow p in all) { p.Besieging = p.TargetSettlement = "castle_men"; p.Doing = "BesiegeSettlement"; }
                    PartyRow free = outside > 0 ? Away(Ours("out", "Lagduf", outside, 0, 0), 5, 0, 168, 107) : null;
                    _more = s => { if (all.Any(p => p.Besieging != null)) { s.SettlementById["castle_men"].BesiegedBy = "orcs"; s.SettlementById["castle_men"].Besieger = "p_head"; s.SettlementById["castle_men"].GarrisonStrength = 300; } };
                    Look();
                    int[] ids = all.Select(p => Calm(p, "besiege", "castle_men")).ToArray();
                    int spare = free != null ? Under("hold", free) : 0;
                    Hours(2);
                    Told();
                    _moves.Clear();
                    BattleRow b = War(ours, theirs, 168, 107);
                    b.Defenders.Healthy = b.Defenders.StartHealthy = (int)(ours * men);
                    Hours(2);
                    bool[] rode = ids.Select(id => Helps(id, b)).ToArray();
                    bool rides = rode.Count(x => x) == go && rode[0] == given && (free == null || Helps(spare, b));
                    Check(rides, "orders.help-from-camp: " + what + " (" + Did(ids) + (free == null ? "" : "; " + Did(spare)) + ")");
                    // they ride: the game takes them out of the camp
                    for (int i = 0; i < all.Count; i++) if (rode[i]) { all[i].Besieging = all[i].TargetSettlement = null; all[i].Doing = "EngageParty"; all[i].Y += 6; }
                    Hours(1);
                    _then.Clear();
                    Over(b);
                    Hours(2);
                    if (go > 0 && !given) Check(rides && ids.Where((id, i) => rode[i]).All(id => Last(id) is Move m && m.Verb == "besiege" && m.Place == "castle_men"), "orders.help-from-camp: " + what + ": and after the fight they come back to the camp (" + Did(ids) + ")");
                    if (given)
                    {
                        List<string> about = Told().Where(t => !t.Contains("Shagrat")).ToList();   // what is told of the fight itself names the lord who is helped
                        Check(about.Count == 1 && about[0].Contains("Fornost"), "contract, from a siege camp: " + what + ": one message tells the agent of the siege given up, not one for each lord (" + string.Join(" / ", about) + ")");
                    }
                    if (given) Check(ids.All(id => _then.TryGetValue(id, out JObject t) && (string)t["do"] == "defend" && Last(id) is Move z && z.Verb != "besiege"), "orders.help-from-camp: " + what + ": and after the fight each goes on guard, the siege given up (" + Did(ids) + "; " + string.Join(", ", _then.Select(t => NameOf(t.Key) + " " + t.Value.ToString(Newtonsoft.Json.Formatting.None))) + ")");
                }
                Camp("a camp of 1,000 and three lords of 500, and 1,000 of ours fight 900: one lord is enough, and one goes", 1000, 900, 1000, new[] { 500.0, 500, 500 }, 0, 1, false);
                Camp("the same with a lord of 400 outside the camp who has nothing pressing: he goes, and nobody from the camp", 1000, 900, 1000, new[] { 500.0, 500, 500 }, 400, 0, false);
                Camp("a camp of 600 and two lords of 500, and 500 of ours fight 1,000: both lords are needed, more than half of the camp, so all go", 500, 1000, 600, new[] { 500.0, 500 }, 0, 3, true);
                Camp("a camp of 900 alone, and 500 of ours fight 1,000: all of it is needed, so he goes", 500, 1000, 900, new double[0], 0, 1, true);
                Camp("a camp of 300 alone, and 500 of ours fight 1,000: we wouldn't be the stronger, so he stays", 500, 1000, 300, new double[0], 0, 0, false);
                Camp("a camp of 1,400 and two lords of 300, and 3,950 of ours fight 4,000: one and a half times is out of reach, and to be the stronger one lord is needed, less than half of the camp, so one goes", 3950, 4000, 1400, new[] { 300.0, 300 }, 0, 1, false, 1.5);   // with more men than the enemy, or the fight, so nearly even, would be lost before he came

                // a battle at the camp itself is a fight in the open: lords ride to help there
                Fresh();
                PartyRow camp = Ours("war", "Shagrat", 1000, 168, 101), relief = Enemy("foe", "Halbarad", 1100, 168, 102), me = Away(Ours("me", "Grishnakh", 700, 0, 0), 4, 240, 168, 101);
                camp.Besieging = camp.TargetSettlement = "castle_men";
                _more = s => { s.SettlementById["castle_men"].BesiegedBy = "orcs"; s.SettlementById["castle_men"].Besieger = "p_war"; s.SettlementById["castle_men"].GarrisonStrength = 200; };
                Look();
                int helper = Under("hold", me);
                Hours(1);
                BattleRow out_ = Fight(new[] { camp }, new[] { relief }, "siege_outside", "castle_men");
                Hours(2);
                bool rode = Helps(helper, out_);
                // but beforehand, when the camp is only weighed, he doesn't count, neither for a camp of ours nor against one of theirs
                Fresh();
                PartyRow sits = Ours("war", "Shagrat", 1000, 168, 101);
                PartyRow near = Away(Ours("me", "Grishnakh", 700, 0, 0), 3, 240, 168, 101);
                sits.Besieging = sits.TargetSettlement = "castle_men";
                sits.Doing = "BesiegeSettlement";
                _more = s => { s.SettlementById["castle_men"].BesiegedBy = "orcs"; s.SettlementById["castle_men"].Besieger = "p_war"; s.SettlementById["castle_men"].GarrisonStrength = 200; };
                PartyRow due = Away(Enemy("foe", "Halbarad", 1500, 0, 0), 9, 0, 168, 101);
                due.Doing = "DefendSettlement";
                due.TargetSettlement = "castle_men";
                due.Tx = 170;
                due.Ty = 100;
                Look();
                int siege = Calm(sits, "besiege", "castle_men");
                Under("hold", near);
                Hours(1);
                double side = Ask(siege, "fight_side", "castle_men");
                Check(Math.Abs(side - 1000) <= 1, "orders.helps-at-camps: a relief of 1,500 is on its way to our siege camp of 1,000, and a lord of 700 stands three hours off with nothing pressing: when the camp is weighed beforehand he doesn't count (our side " + N(side) + ")");
                Check(rode, "orders.helps-at-camps: 1,000 of ours in their siege camp are attacked by 1,100: a lord of 700 four hours off rides to help (" + Did(helper) + ")");
            }

            /// <summary>The leader of our siege camp can't be sent to a fight: then the siege isn't given up for it, and less than half of the camp goes (orders.camp-leader-stays).</summary>
            private void CampLeaderStays()
            {
                foreach (string leader in new[] { "a lord of ours", "the human player", "a lord without an order", "a lord in a battle of his own", TurnsHim })
                {
                    // 700 of ours fight 1,000; one and a half times takes 800 more, three of the four lords of 300, and that is more than half of a camp of 1,500
                    Fresh();
                    var camp = new List<PartyRow> { Ours("head", "Gorbag", 300, 168, 101) };
                    for (int i = 0; i < 4; i++) camp.Add(Ours("l" + i, Names[i], 300, 168 - i * 0.5, 99));
                    foreach (PartyRow p in camp) { p.Besieging = p.TargetSettlement = "castle_men"; p.Doing = "BesiegeSettlement"; }
                    _more = s =>
                    {
                        if (camp.Any(p => p.Besieging != null)) { s.SettlementById["castle_men"].BesiegedBy = "orcs"; s.SettlementById["castle_men"].Besieger = "p_head"; s.SettlementById["castle_men"].GarrisonStrength = 100; }
                        if (leader == "the human player") { s.PlayerParty = "p_head"; s.HumanPlays = true; }
                    };
                    Look();
                    bool ordered = leader != "the human player" && leader != "a lord without an order";   // the leader has an order of ours, so he could be sent
                    int[] ids = camp.Skip(ordered ? 0 : 1).Select(p => leader == TurnsHim && p == camp[0] ? Calm(p, "besiege", "castle_men", null, ("help_back_at", 0.1)) : Calm(p, "besiege", "castle_men")).ToArray();
                    if (leader == "a lord in a battle of his own") Fight(new[] { camp[0] }, new[] { Enemy("own", "Denethor", 100, camp[0].X, camp[0].Y, 0.3f) });
                    Hours(2);
                    Told();
                    _moves.Clear();
                    BattleRow b = War(700, 1000, 168, 107);
                    Hours(2);
                    bool[] rides = ids.Select(id => Helps(id, b)).ToArray();
                    double rode = 300 * rides.Count(r => r);
                    if (leader == "a lord of ours") Check(ids.All(id => Helps(id, b)), "orders.help-from-camp: a camp of five lords of 300, and a fight that needs more than half of them: all go, their leader too (" + Did(ids) + ")");
                    else Check(rode > 0 && rode < 750 && (!ordered || !rides[0]), "orders.camp-leader-stays: the same camp led by " + leader + ", who can't be sent: fewer than half of its strength go (" + rode + " of 1,500 ride; " + Did(ids) + ")");
                    if (leader == "a lord of ours") continue;
                    // the game takes the riders out of the camp; the fight ends, and they come back to it
                    PartyRow[] who = camp.Skip(ordered ? 0 : 1).ToArray();
                    for (int i = 0; i < ids.Length; i++) if (rides[i]) { who[i].Besieging = who[i].TargetSettlement = null; who[i].Doing = "EngageParty"; who[i].Y += 6; }
                    Hours(1);
                    _then.Clear();
                    Over(b);
                    Hours(2);
                    Check(rides.Any(r => r) && _then.Count == 0 && ids.Where((id, i) => rides[i]).All(id => Last(id) is Move m && m.Verb == "besiege" && m.Place == "castle_men"), "orders.camp-leader-stays: the siege isn't given up: after the fight they come back to the camp led by " + leader + " (" + Did(ids) + "; "
                          + string.Join(", ", _then.Select(t => NameOf(t.Key) + " then " + Show(t.Value))) + ")");
                }
            }

            private const string TurnsHim = "a lord whose own order would turn him back at once";

            /// <summary>The part of a camp that may ride goes only if our side is the stronger with it (orders.camp-leader-stays). If it isn't, nobody goes for the sake of that fight, from the camp or from elsewhere.</summary>
            private void CampPartOnlyToWin()
            {
                foreach (string leader in new[] { "a lord of ours", "the human player", "a lord without an order", "a lord in a battle of his own", TurnsHim })
                    // 700 of ours fight; of a camp of five lords of 300 two at most ride without its leader, so 1,300 with them, and 1,700 with a lord of 400 from elsewhere
                    foreach (var (foe, beside, enough) in new[] { (1290.0, false, true), (1310.0, false, false), (1690.0, true, true), (1710.0, true, false) })
                    {
                        Fresh();
                        var camp = new List<PartyRow> { Ours("head", "Gorbag", 300, 168, 101) };
                        for (int i = 0; i < 4; i++) camp.Add(Ours("l" + i, Names[i], 300, 168 - i * 0.5, 99));
                        foreach (PartyRow p in camp) { p.Besieging = p.TargetSettlement = "castle_men"; p.Doing = "BesiegeSettlement"; }
                        _more = s =>
                        {
                            s.SettlementById["castle_men"].BesiegedBy = "orcs";
                            s.SettlementById["castle_men"].Besieger = "p_head";
                            s.SettlementById["castle_men"].GarrisonStrength = 100;
                            if (leader == "the human player") { s.PlayerParty = "p_head"; s.HumanPlays = true; }
                        };
                        PartyRow near = beside ? Ours("near", "Lugdush", 400, 166, 102) : null;
                        Look();
                        bool sent = leader == "a lord of ours", ordered = leader != "the human player" && leader != "a lord without an order";
                        int[] ids = camp.Skip(ordered ? 0 : 1).Select(p => leader == TurnsHim && p == camp[0] ? Calm(p, "besiege", "castle_men", null, ("help_back_at", 0.1)) : Calm(p, "besiege", "castle_men", null, ("help_back_at", 0))).ToArray();   // no order of the others would turn them back
                        int other = beside ? Calm(near, "hold", null, null, ("help_back_at", 0)) : 0;
                        if (leader == "a lord in a battle of his own") Fight(new[] { camp[0] }, new[] { Enemy("own", "Denethor", 100, camp[0].X, camp[0].Y, 0.3f) });
                        Hours(2);
                        Told();
                        _moves.Clear();
                        _then.Clear();
                        // right beside the camp, so that nobody comes too late, and against men who fight badly: run ahead by the clock it is won in any case, so only the strength decides who goes
                        BattleRow b = War(700, leader == "a lord in a battle of his own" ? foe - 100 : foe, 168, 102);   // the 100 who fight the leader could join them
                        b.Attackers.Advantage = 0.4f;
                        Hours(2);
                        bool[] rides = ids.Select(id => Helps(id, b)).ToArray();
                        double rode = 300 * rides.Count(x => x);
                        string what = "a camp of 1,500 led by " + leader + ", and 700 of ours fight " + N(foe) + (beside ? ", with a lord of 400 near by" : "") + ": ", did = " (" + rode + " of 1,500 ride; " + Did(ids) + (beside ? "; " + Did(other) : "") + ")";
                        if (sent) Check(rides.All(x => x) && (!beside || Helps(other, b)), "orders.camp-leader-stays: " + what + "he can be sent, so all go and win" + did);
                        else if (enough) Check(rode == 600 && (!ordered || !rides[0]) && (!beside || Helps(other, b)), "orders.camp-leader-stays: " + what + "less than half of the camp is enough to be the stronger, so that part goes" + did);
                        else Check(rode == 0 && (!beside || !Helps(other, b)), "orders.camp-leader-stays: " + what + "less than half of the camp isn't enough, so nobody goes" + (beside ? ", the lord near by neither" : "") + did);
                    }
            }

            /// <summary>
            /// One fight after another near a camp whose leader stays (orders.sent-are-gone). A reading of mine: "less than half of its strength" (orders.camp-leader-stays) is measured of the whole camp, those who are away included,
            /// and all who are away at the same time count together.
            /// </summary>
            private void CampNotBitByBit()
            {
                foreach (string leader in new[] { "the human player", "a lord without an order" })
                    foreach (bool oneIsBack in new[] { false, true })
                    {
                        // a camp of five lords of 300. Each fight, 1,000 of ours against 800, is won one and a half times over with one lord of 300 more; three of them would be more than half of the camp
                        Fresh();
                        var camp = new List<PartyRow> { Ours("head", "Gorbag", 300, 168, 101) };
                        for (int i = 0; i < 4; i++) camp.Add(Ours("l" + i, Names[i], 300, 168 - i * 0.5, 99));
                        foreach (PartyRow p in camp) { p.Besieging = p.TargetSettlement = "castle_men"; p.Doing = "BesiegeSettlement"; }
                        _more = s =>
                        {
                            s.SettlementById["castle_men"].BesiegedBy = "orcs";
                            s.SettlementById["castle_men"].Besieger = "p_head";
                            s.SettlementById["castle_men"].GarrisonStrength = 100;
                            if (leader == "the human player") { s.PlayerParty = "p_head"; s.HumanPlays = true; }
                        };
                        Look();
                        PartyRow[] who = camp.Skip(1).ToArray();
                        int[] ids = who.Select(p => Calm(p, "besiege", "castle_men", null, ("help_back_at", 0))).ToArray();
                        Hours(2);
                        Told();
                        _moves.Clear();
                        // two fights begin one after the other and go on; whoever rides leaves the camp, as in the game
                        var fights = new List<BattleRow>();
                        var riders = new List<int>();
                        void Begins(string id, string friend, string foe, float y)
                        {
                            fights.Add(War(1000, 800, 168, y, id, friend, foe));
                            Hours(2);
                            for (int i = 0; i < ids.Length; i++)
                                if (!riders.Contains(i) && fights.Any(f => Helps(ids[i], f))) { riders.Add(i); who[i].Besieging = who[i].TargetSettlement = null; who[i].Doing = "EngageParty"; who[i].Y = y; }
                        }
                        Begins("1", "Shagrat", "Halbarad", 108);
                        int first = riders.Count;
                        Begins("2", "Lugdush", "Denethor", 94);
                        int second = riders.Count;
                        string what = "a camp of 1,500 led by " + leader + ": ";
                        Check(first == 1 && second == 2, "orders.camp-leader-stays: " + what + "two fights near by, each needs one lord of 300: one rides to each, 600 in all, less than half (" + first + ", then " + second + "; " + Did(ids) + ")");
                        if (oneIsBack)
                        {
                            // the first fight is over, and its rider is back in the camp
                            int back = riders.FirstOrDefault(i => Helps(ids[i], fights[0]));
                            Over(fights[0]);
                            who[back].X = 168; who[back].Y = 99; who[back].Besieging = who[back].TargetSettlement = "castle_men"; who[back].Doing = "BesiegeSettlement";
                            riders.Remove(back);
                            fights.RemoveAt(0);
                            Hours(2);
                        }
                        int before = riders.Count;
                        Begins("3", "Grishnakh", "Imrahil", 104);
                        int more = riders.Count - before;
                        if (oneIsBack) Check(more == 1, "orders.sent-are-gone: " + what + "one of the two is back when a third fight needs a lord of 300: one may ride again, 600 in all (" + more + " more; " + Did(ids) + ")");
                        else Check(more == 0, "orders.sent-are-gone: " + what + "both are still away when a third fight needs a lord of 300: they count as gone, 900 would be more than half, so nobody else rides (" + more + " more; " + Did(ids) + ")");
                    }
            }

            // ---------- turning back from a fight, and the enemy an order goes at ----------

            private void TurningBack()
            {
                List<string> without = Library.All.Values.Where(d => d.Settings.ContainsKey("caution") && !(d.Settings.TryGetValue("help_back_at", out SettingDef h) && h.Default == 1 && h.Min == 0 && h.Max == 10)).Select(d => d.Name).ToList();
                Check(without.Count == 0, "orders.help-back: every order that has the option caution has help_back_at too, 1 unless it is set, from 0 to 10 (" + (without.Count == 0 ? "all" : "not " + string.Join(", ", without)) + ")");
                Check(Waits().Settings.TryGetValue("help_back_at", out SettingDef own) && own.Default == 1, "orders.help-back: and so has an order an agent wrote itself");

                // two lords are on their way when more enemies turn up who could reach the fight in time
                foreach (var (bar, more, on) in new (double?, double, bool)[] { (null, 200, true), (null, 900, false), (1, 900, false), (1.5, 900, true), (1.5, 1700, false), (0, 5000, true) })
                    foreach (string kind in new[] { "hold", "goto" })
                    {
                        Fresh();
                        PartyRow me = Away(Ours("me", "Grishnakh", 700, 0, 0), 5, 270);
                        Look();
                        var set = new List<(string, double)>();
                        if (bar != null) set.Add(("help_back_at", bar.Value));
                        int id = Calm(me, kind, kind == "goto" ? "castle_two" : null, null, set.ToArray());
                        Hours(1);
                        BattleRow b = War(800, 900);
                        Hours(2);
                        bool rode = Helps(id, b);
                        Told();
                        PartyRow late = Away(Enemy("late", "Theoden", more, 0, 0), 5, 90);
                        Hours(2);
                        string told = string.Join(" / ", Told());
                        string odds = N((900 + more) / 1500);
                        Check(rode && Helps(id, b) == on, "orders.target-danger: a lord of 700 (" + kind + ") rides to help 800 against 900, and " + N(more) + " more enemies turn up who could be there in time, " + odds + " times our side: with help_back_at " + (bar == null ? "not set" : N(bar.Value))
                                                          + " he " + (on ? "rides on" : "turns back and his order goes on") + " (" + (rode ? "" : "he never set out; ") + Did(id) + ")");
                        if (!on) Check(rode && Last(id) is Move m && m.Verb != "engage" && told.Contains("Grishnakh") && (told.Contains("Shagrat") || told.Contains("Halbarad")), "orders.target-danger: and the agent is told that he turned back from that fight (" + kind + ", help_back_at " + (bar == null ? "not set" : N(bar.Value)) + "; " + told + ")");
                        if (!on && kind == "hold")
                        {
                            _parties.Remove(late);
                            Hours(2);
                            Check(rode && Helps(id, b), "contract, turning back: once those enemies are gone he rides to help again (" + Did(id) + ")");
                        }
                    }

                // whatever the bar, he sets out only when our side is the stronger, and not to turn back at once
                foreach (var (bar, ours, goes) in new[] { (3.0, 100.0, false), (0.0, 100.0, false), (0.5, 500.0, false), (0.8, 500.0, true) })
                {
                    Fresh();
                    PartyRow me = Away(Ours("me", "Grishnakh", 700, 0, 0), 4, 270);
                    Look();
                    int id = Calm(me, "hold", null, null, ("help_back_at", bar));
                    Hours(1);
                    BattleRow b = War(ours, 900);
                    Hours(3);
                    Check(!_moves.Any(m => m.Key == id && m.Value.Verb == "engage") == !goes, "contract, turning back: a lord of 700 with help_back_at " + N(bar) + ", and " + ours + " of ours fight 900, " + N(900 / (ours + 700)) + " times our side with him: he " + (goes ? "sets out" : "doesn't set out") + " (" + Did(id) + ")");
                }

                // each by his own order's option
                Fresh();
                PartyRow one = Away(Ours("l0", "Grishnakh", 400, 0, 0), 5, 270), two = Away(Ours("l1", "Radbug", 400, 0, 0), 5.5, 300);
                Look();
                int never = Calm(one, "hold", null, null, ("help_back_at", 0)), soon = Calm(two, "hold");
                Hours(1);
                BattleRow war = War(500, 900);
                Hours(2);
                bool both = Helps(never, war) && Helps(soon, war);
                Away(Enemy("late", "Theoden", 700, 0, 0), 5, 90);
                Hours(2);
                Check(both && Helps(never, war) && !Helps(soon, war), "orders.target-danger: of two on their way, the one with help_back_at 0 rides on and the other turns back (" + (both ? "" : "they didn't both set out; ") + Did(never, soon) + ")");

                // an army goes by its leader's option
                foreach (double bar in new[] { 0.0, 1 })
                {
                    Fresh();
                    PartyRow head = Away(Ours("l0", "Grishnakh", 400, 0, 0), 5, 270), member = Ours("l1", "Radbug", 400, 0, 0);
                    Lead(head, member);
                    Look();
                    int leads = Calm(head, "hold", null, null, ("help_back_at", bar));
                    Calm(member, "hold", null, null, ("help_back_at", 1 - bar));
                    Hours(1);
                    war = War(500, 900);
                    Hours(2);
                    both = Helps(leads, war);
                    Away(Enemy("late", "Theoden", 700, 0, 0), 5, 90);
                    Hours(2);
                    Check(both && Helps(leads, war) == (bar == 0), "contract, turning back: an army whose leader has help_back_at " + N(bar) + " and its other lord " + N(1 - bar) + (bar == 0 ? " rides on" : " turns back") + " (" + (both ? "" : "it never set out; ") + Did(leads) + ")");
                }
            }

            /// <summary>An order an agent wrote itself: he waits until he is strong enough and then strikes the siege camp.</summary>
            private static ToolDef Breaks() => ToolDef.FromJson("{\"tool\": \"camp_breaker\", \"about\": \"waits, then breaks the siege\", \"takes\": {\"at\": \"own_fort: the besieged place\"}, \"init\": {\"foe\": \"besieger(at)\"}, \"start\": \"wait\", \"states\": {"
                                             + "\"wait\": {\"about\": \"waits\", \"do\": \"hold\", \"when\": [{\"if\": \"fight_odds(foe) <= 0.5\", \"go\": \"strike\"}]}, \"strike\": {\"about\": \"attacks\", \"do\": \"engage foe\", \"when\": [{\"if\": \"gone(foe)\", \"go\": \"over\"}]}, \"over\": {\"end\": \"hold\"}}}", "camp_breaker", "orcs");

            private static bool Takes(Move? m) => m is Move x && (x.Verb == "enter" || x.Verb == "toward" || x.Verb == "near");

            /// <summary>The enemy he goes at, and whoever counts on that one's side, work only through his order's own bar. Every other enemy is a danger like any.</summary>
            private void TheEnemyHeGoesAt()
            {
                void At(string what, Action enemies, bool shelters, double caution = 1.5)
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, 140, 106);
                    enemies();
                    Look();
                    int id = Order(me, "engage", null, "p_prey", null, null, ("give_up_odds", 10), ("caution", caution));
                    Hours(2);
                    Check((Last(id) is Move m && m.Verb == "engage" && m.Party == "p_prey") == !shelters && Takes(Last(id)) == shelters, "orders.target-danger: a lord of 1,000 is sent at an enemy and breaks off only at 10 times: " + what + " (" + Did(id) + ")");
                }
                At("the enemy himself has 2,000: he goes on", () => Enemy("prey", "Denethor", 2000, 140, 115), false);
                At("the enemy has 900 and another of 1,500 beside him, who would join that fight: he goes on", () => { Enemy("prey", "Denethor", 900, 140, 115); Enemy("with", "Boromir", 1500, 142, 116); }, false);
                At("the enemy leads an army of 3,000: he goes on", () =>
                {
                    PartyRow prey = Enemy("prey", "Denethor", 900, 140, 115), with = Enemy("with", "Boromir", 2100, 140, 115);
                    prey.ArmyLeader = with.ArmyLeader = prey.Id;
                    prey.ArmyMen = 3000;
                    prey.ArmyParties = 2;
                    prey.ArmyStrength = 3000;
                    with.Attached = true;
                }, false);
                At("the enemy has 900 and is far off, and another of 1,600 near by couldn't join that fight in 8 hours: he shelters from that one", () => { Enemy("prey", "Denethor", 900, 140, 170, 0.5f); Enemy("other", "Boromir", 1600, 140, 114, 1.5f); }, true);
                At("the enemy has 900, and a band of 1,600 near by joins no lord's fight: he shelters from it", () => { _more = BandsAbout; Enemy("prey", "Denethor", 900, 140, 115); Band("band", "Mirkwood Stalkers", 1600, 145, 108); }, true);

                // nor is the one he waits to strike
                foreach (string kind in new[] { "relieve", "own" })
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, 140, 109), camp = Enemy("camp", "Theoden", 3000, 141, 101);
                    camp.Besieging = camp.TargetSettlement = "castle_two";
                    camp.Doing = "BesiegeSettlement";
                    _more = s => { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = "p_camp"; s.SettlementById["castle_two"].GarrisonStrength = 0; };
                    Look();
                    int id = kind == "relieve" ? Order(me, "relieve", "castle_two") : Order(me, "camp_breaker", "castle_two", null, Breaks());
                    Hours(3);
                    Check(!Takes(Last(id)), "contract, the enemy a lord goes at: he waits, too weak, two hours from the siege camp of 3,000 he is to strike (" + kind + "): that camp is no danger to shelter from (" + Did(id) + ")");
                }

                // riding to help, the enemies of that fight are no danger to shelter from, however strong beside him alone
                Fresh();
                PartyRow small = Away(Ours("me", "Grishnakh", 400, 0, 0), 2, 270);
                Look();
                int helper = Order(small, "hold");
                BattleRow b = War(1100, 1100);
                Hours(3);
                Check(Helps(helper, b), "orders.target-danger: a lord of 400, two hours off, rides to help 1,100 against 1,100 and doesn't shelter from them (" + Did(helper) + ")");
            }

            // ---------- how dangerous it is, and where he goes ----------

            /// <summary>A lord of 1,000 stands an hour and a half from Orc Keep, told to hold, with the usual caution of 1.5: does he shelter?</summary>
            private void Danger(string entry, string what, Action about, bool shelters, params (string Name, double Value)[] settings)
            {
                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 1000, 140, 105);
                about();
                Look();
                Told();
                int id = Order(me, "hold", null, null, null, null, settings);
                Hours(2);
                List<string> told = Told();
                Check(Takes(Last(id)) == shelters, entry + ": a lord of 1,000 told to hold; " + what + ": he " + (shelters ? "takes shelter" : "stays") + " (" + Did(id) + ")");
                if (shelters && Takes(Last(id))) Check(told.Any(t => t.Contains("Grishnakh")), "orders.shelters: and the agent is told (" + what + "; " + string.Join(" / ", told) + ")");
            }

            private void HowDangerous()
            {
                Danger("orders.shelters", "an enemy of 1,600 three hours off", () => Enemy("a", "Theoden", 1600, 140, 114), true);
                Danger("orders.caution", "an enemy of 1,400, less than one and a half times his strength", () => Enemy("a", "Theoden", 1400, 140, 114), false);
                Danger("orders.caution", "an enemy of 1,400, with caution 1.3", () => Enemy("a", "Theoden", 1400, 140, 114), true, ("caution", 1.3));
                Danger("orders.caution", "an enemy of 5,000, with caution 0", () => Enemy("a", "Theoden", 5000, 140, 114), false, ("caution", 0));
                Danger("orders.shelters", "an enemy of 5,000 a day off", () => Away(Enemy("a", "Theoden", 5000, 0, 0), 24, 90, 140, 105), false);
                Danger("guard.danger", "an enemy of 900 near him and one of 800 who could join that one", () => { Enemy("a", "Theoden", 900, 140, 114); Enemy("b", "Boromir", 800, 140, 128); }, true);
                Danger("guard.danger", "an enemy of 1,000 and a band of 1,000, who never fight side by side", () => { _more = BandsAbout; Enemy("a", "Theoden", 1000, 140, 114); Band("b", "Mirkwood Stalkers", 1000, 145, 108); }, false);
                Danger("guard.danger", "a band of 1,600", () => { _more = BandsAbout; Band("b", "Mirkwood Stalkers", 1600, 145, 108); }, true);
                Danger("guard.danger", "two bands of 900, side by side", () => { _more = BandsAbout; Band("b", "Mirkwood Stalkers", 900, 143, 107); Band("c", "More Stalkers", 900, 143, 108); }, true);

                // our side by him: whoever would ride to help him, and can be there in time
                void Friend(string what, Func<PartyRow, int> order, bool shelters, double hours = 2, double strength = 700)
                {
                    foreach (bool friendFirst in new[] { true, false })
                    {
                        Fresh();
                        PartyRow me = Ours("me", "Grishnakh", 1000, 140, 105), friend = Away(Ours("fri", "Radbug", strength, 0, 0), hours, 270, 140, 105);   // on the far side from the enemy, who is no danger to him
                        Look();
                        if (friendFirst) order(friend);
                        int id = Order(me, "hold");
                        if (!friendFirst) order(friend);
                        Hours(1);
                        Enemy("a", "Theoden", 1600, 140, 114);
                        Hours(2);
                        Check(Takes(Last(id)) == shelters, "guard.side: a lord of 1,000 told to hold, an enemy of 1,600 three hours off, and " + what + ": he " + (shelters ? "takes shelter" : "stays") + " (" + (friendFirst ? "the friend's order first" : "his order first") + "; " + Did(id) + ")");
                    }
                }
                Friend("a friend of 700 two hours off, told to hold too, who would ride to help him", p => Calm(p, "hold"), false);
                Friend("a friend of 700 two hours off on his way elsewhere, who would ride to help him", p => Calm(p, "goto", "castle_orc"), false);
                Friend("a friend of 500, with whom he would still be the weaker, so nobody would ride", p => Calm(p, "hold"), true, 2, 500);
                Friend("a friend of 700 a day off", p => Calm(p, "hold"), true, 24);
                Friend("a friend of 700 two hours off who is in a battle of his own", p => { int i = Calm(p, "hold"); Fight(new[] { p }, new[] { Enemy("own", "Boromir", 300, p.X, p.Y, 0.3f) }); return i; }, true);
                Friend("a friend of 700 in Orc Keep, told to stay there no matter what", p => { p.X = 140; p.Y = 100; p.InSettlement = "castle_two"; return Calm(p, "garrison", "castle_two", null, ("stay_inside", 1)); }, true);
            }

            /// <summary>Two lords in danger, and one between them who would ride to either: he counts for the one he would reach first.</summary>
            private void OneInDanger()
            {
                Fresh();
                PartyRow a = Ours("me", "Grishnakh", 1000, 140, 105), b = Ours("two", "Ufthak", 1000, 100, 105), friend = Ours("fri", "Radbug", 700, 123, 112);
                Enemy("a", "Theoden", 1600, 140, 114);
                Enemy("b", "Boromir", 1600, 100, 114);
                Look();
                int between = Calm(friend, "hold"), near = Order(a, "hold"), far = Order(b, "hold");
                Hours(3);
                Check(!Takes(Last(near)) && Takes(Last(far)), "orders.one-fight: two lords of 1,000 stand 40 apart, each with an enemy of 1,600 near him, and a friend of 700 between them, nearer to the first: he counts for the first, who stays, and not for the second, who takes shelter (" + Did(near, far, between) + ")");
            }

            /// <summary>Lords whom the same enemy threatens are in one place: they count each other, and so do those who go at that enemy now, whether an order of ours sends them or the game.</summary>
            private void BesideEachOther()
            {
                foreach (string kind in new[] { "defend", "hold", "goto" })
                foreach (var (foe, stand) in new[] { (1400.0, true), (2000, true), (2400, false) })
                {
                    Fresh();
                    PartyRow[] p = Enumerable.Range(0, 3).Select(i => Ours("l" + i, Names[i], 700, 139 + i, 106)).ToArray();
                    Look();
                    int[] ids = p.Select(x => Order(x, kind, kind == "hold" ? null : kind == "goto" ? "castle_orc" : "castle_two")).ToArray();
                    Hours(1);
                    Enemy("a", "Theoden", foe, 140, 114);
                    Hours(3);
                    bool Hid(int id) => _moves.Any(m => m.Key == id && (m.Value.Verb == "enter" || m.Value.Verb == "toward"));
                    Check(stand ? !ids.Any(Hid) : ids.All(Hid), "contract, one place: three lords of 700 stand together (" + kind + "), and an enemy of " + foe + " comes near: " + (stand ? "together they are the stronger, so they count each other and none of them hides"
                                                               : "even together they aren't the stronger, so nobody would ride to help and each counts alone: all three take shelter") + " (" + Did(ids) + ")");
                    if (foe != 1400) continue;
                    // each of them alone would
                    Fresh();
                    PartyRow one = Ours("l0", Names[0], 700, 140, 106);
                    Look();
                    int alone = Order(one, kind, kind == "hold" ? null : kind == "goto" ? "castle_orc" : "castle_two");
                    Hours(1);
                    Enemy("a", "Theoden", 1400, 140, 114);
                    Hours(3);
                    Check(_moves.Any(m => m.Key == alone && Takes(m.Value)), "contract, one place: and one of them alone would (" + kind + "; " + Did(alone) + ")");
                }
                // two with an enemy each are two places
                Fresh();
                PartyRow[] two = Enumerable.Range(0, 2).Select(i => Ours("l" + i, Names[i], 700, i == 0 ? 100 : 140, 106)).ToArray();
                Look();
                int[] apart = two.Select(x => Order(x, "hold")).ToArray();
                Hours(1);
                Enemy("a", "Theoden", 1200, 140, 114);
                Enemy("b", "Boromir", 1200, 100, 114);
                Hours(2);
                Check(apart.All(i => Takes(Last(i))), "contract, one place: two lords of 700 forty apart, each with an enemy of 1,200 of his own near him: they don't count each other, so both take shelter (" + Did(apart) + ")");

                // who goes at that enemy now counts with him
                foreach (string who in new[] { "an order", "the game", "nobody" })
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, 140, 105), other = Ours("fri", "Radbug", 700, 158, 114), foe = Enemy("a", "Theoden", 1600, 140, 240);
                    Look();
                    int id = Order(me, "hold");
                    if (who == "an order") Calm(other, "engage", null, foe.Id, ("give_up_odds", 10));
                    if (who == "nobody") Calm(other, "garrison", "castle_two", null, ("stay_inside", 1));
                    if (who == "the game") { other.Doing = "EngageParty"; other.TargetParty = foe.Id; }
                    Hours(1);
                    foe.Y = 114;
                    Hours(2);
                    Check(Takes(Last(id)) == (who == "nobody"), "contract, one place: a lord of 1,000 told to hold, an enemy of 1,600 near him, and another of ours with 700 " + (who == "nobody" ? "who doesn't go at that enemy and must stay where he is: he takes shelter" : "whom " + who + " leads at that very enemy: he counts, so the first stays") + " (" + Did(id) + ")");
                }
            }

            /// <summary>The friend who would help him counts in an attack of ours that is under way first.</summary>
            private void AttackBeforeDanger()
            {
                foreach (bool attack in new[] { false, true })
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, 140, 105), friend = Ours("fri", "Radbug", 700, 134, 106), third = Ours("two", "Ufthak", 1000, 100, 125);   // too far from the first to help him himself
                    PartyRow prey = Enemy("prey", "Denethor", 1000, 112, 112, 1);
                    Look();
                    int helper = Calm(friend, "hold"), id = Order(me, "hold");
                    if (attack) Calm(third, "engage", null, prey.Id, ("give_up_odds", 10)); else Calm(third, "garrison", "castle_orc", null, ("stay_inside", 1));
                    Hours(1);
                    Enemy("a", "Theoden", 1600, 141, 114);
                    Hours(2);
                    Check(Takes(Last(id)) == attack, "contract, one place at a time: a lord of 1,000 with an enemy of 1,600 near him and a friend of 700 two hours off: " + (attack ? "another lord of ours attacks an enemy near by, and the friend counts there first, so he takes shelter" : "nobody else needs the friend, so he stays") + " (" + Did(id, helper) + ")");
                }
            }

            private void Place(Snapshot s, string id, string name, string kind, float x, float y, float strength, string faction = "orcs") => Add(s, new SettlementRow
            {
                Id = id, Name = name, Kind = kind, Faction = faction, X = x, Y = y, Garrison = (int)strength, GarrisonStrength = strength, Militia = 0, WallLevel = 1, MarketFood = 200, VillageState = kind == "village" ? "Normal" : null
            });

            private void WhereHeShelters()
            {
                // he stands at 140,106; Orc Keep is six units south of him, the other place ten or so to the east, and the enemy comes from the north
                void Where(string what, float keep, float other, double enemy, string to, bool besieged = false, string faction = "orcs", string kind = "hold", bool unseen = false)
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, unseen ? 146 : 140, 106);
                    Enemy("a", "Theoden", enemy, unseen ? 145 : 140, unseen ? 117 : 118);
                    if (besieged)
                    {
                        PartyRow camp = Enemy("camp", "Boromir", 500, 140, 99, 0.3f);
                        camp.Besieging = camp.TargetSettlement = "castle_two";
                        camp.Doing = "BesiegeSettlement";
                    }
                    _more = s =>
                    {
                        s.SettlementById["castle_two"].GarrisonStrength = keep;
                        s.SettlementById["castle_two"].Garrison = (int)keep;
                        s.SettlementById["castle_two"].Militia = 0;
                        if (faction == "dg") Ally(s);
                        if (other >= 0) Place(s, "castle_new", "New Keep", "castle", 149, 101, other, faction);
                        if (!unseen) s.InspectedByWatched.Add("castle_new");
                        if (besieged) { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = "p_camp"; }
                    };
                    Look();
                    int id = Order(me, kind, null, null, null, null, ("danger_hours", 6));
                    Hours(2);
                    Check(Last(id) is Move m && m.Verb == "enter" && m.Place == to, "orders.shelter-where: " + what + " (" + Did(id) + ")");
                }
                Where("an enemy of 1,700, and both castles would hold with him inside: he goes into the nearest, Orc Keep", 800, 800, 1700, "castle_two");
                Where("an enemy of 4,000, and only the farther castle would hold with him inside: he goes there", 50, 3000, 4000, "castle_new");
                Where("the same, with that castle an ally's", 50, 3000, 4000, "castle_new", false, "dg");
                Where("an enemy of 30,000, and neither would hold: he goes into the nearest all the same", 50, 100, 30000, "castle_two");
                Where("an ally's castle is the nearest, with 9,000 inside whom nobody of ours sees, and Orc Keep would hold: he goes to the Keep", 3000, 9000, 4000, "castle_two", false, "dg", "hold", true);
                Where("Orc Keep is besieged: he goes to the other one", 800, 800, 1700, "castle_new", true);
                Where("Orc Keep is besieged, and the other one wouldn't hold: he goes there, the nearest that isn't besieged", 800, 50, 30000, "castle_new", true);
            }

            /// <summary>Grishnakh, 1,000, has gone into Orc Keep from an enemy of 1,700; his order is to go to Orc Castle. Then the enemy moves off, or most of him.</summary>
            private void ComingOut()
            {
                int Aside(out PartyRow me, out PartyRow foe, params (string Name, double Value)[] settings)
                {
                    Fresh();
                    me = Ours("me", "Grishnakh", 1000, 140, 104);
                    foe = Enemy("a", "Theoden", 1700, 140, 112);
                    Look();
                    int id = Order(me, "goto", "castle_orc", null, null, null, settings);
                    Hours(1);
                    me.X = 140;
                    me.Y = 100;
                    me.InSettlement = "castle_two";
                    return id;
                }
                bool Out(int id) => Last(id) is Move m && m.Verb == "goto";
                string In(int id) => Last(id) is Move m && m.Verb == "enter" ? "" : "he wasn't in shelter as this check means him to be; ";

                // not before six hours are over
                int one = Aside(out PartyRow lord, out PartyRow enemy);
                string asMeant = In(one);
                enemy.Y = 400;
                Hours(3);
                bool still = !Out(one);
                Hours(5);
                Check(asMeant == "" && still && Out(one), "guard.inside-hours: the enemy he hid from is gone within the hour: four hours after he went in he is still inside, and after nine he is out and his order goes on (" + asMeant + (still ? "" : "he came out too soon; ") + Did(one) + ")");

                // only when it is well under the bar: 0.6 of 1.5 times his 1,000 is 900
                foreach (var (left, comes) in new[] { (1100f, false), (700f, true) })
                {
                    int id = Aside(out lord, out enemy);
                    asMeant = In(id);
                    enemy.Strength = left;
                    enemy.Men = (int)left;
                    Hours(10);
                    Check(asMeant == "" && Out(id) == comes, "guard.calm: an enemy of 1,700 loses all but " + left + " and stays near: ten hours later he " + (comes ? "has come out" : "is still inside, though he wouldn't have gone in for so few") + " (" + asMeant + Did(id) + ")");
                }

                // looked at half as far ahead again: he went in for what could be there in three hours
                foreach (var (hours, comes) in new[] { (4.0, false), (7.0, true) })
                {
                    int id = Aside(out lord, out enemy, ("danger_hours", 3), ("danger_radius", 1));
                    asMeant = In(id);
                    Away(enemy, hours, 90, 140, 100);
                    // inside a castle the nearest walls are where he is; the range he went in at still holds
                    Hours(10);
                    Check(asMeant == "" && Out(id) == comes, "guard.comes-out: the enemy waits " + N(hours) + " hours from the Keep: he " + (comes ? "comes out" : "stays inside, though that enemy is farther off than those he shelters from") + " (" + asMeant + Did(id) + ")");
                }

                // not while an enemy marches on the place
                int inside = Aside(out lord, out enemy);
                asMeant = In(inside);
                enemy.Strength = 700;
                enemy.Men = 700;
                enemy.X = 160;
                enemy.Y = 100;
                enemy.Speed = 1;
                enemy.Doing = "BesiegeSettlement";
                enemy.TargetSettlement = "castle_two";
                enemy.Tx = 140;
                enemy.Ty = 100;
                Hours(10);
                still = !Out(inside);
                enemy.Doing = "Hold";
                enemy.TargetSettlement = null;
                Hours(10);
                Check(asMeant == "" && still && Out(inside), "guard.comes-out: an enemy of 700 marches on the Keep: he stays inside until that one has given up (" + asMeant + (still ? "" : "he came out before; ") + Did(inside) + ")");

                // the place is besieged: he goes at the camp as soon as his bar lets him, for an order without one of its own the guard's 0.75
                foreach (var (camp, strikes) in new[] { (900f, true), (1500f, false) })
                {
                    int id = Aside(out lord, out enemy);
                    asMeant = In(id);
                    enemy.Strength = camp;
                    enemy.Men = (int)camp;
                    enemy.X = 141;
                    enemy.Y = 101;
                    enemy.Besieging = enemy.TargetSettlement = "castle_two";
                    enemy.Doing = "BesiegeSettlement";
                    _more = s => { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = "p_a"; s.SettlementById["castle_two"].GarrisonStrength = 500; };
                    Hours(8);
                    Check(asMeant == "" && (Last(id) is Move m && m.Verb == "engage" && m.Party == "p_a") == strikes && !Out(id), "guard.comes-out: the Keep he hides in is besieged by " + camp + ", with him and 500 inside: he " + (strikes ? "comes out to strike the camp" : "stays inside") + " (" + asMeant + Did(id) + ")");
                }

                // with no walls in reach he keeps away in the open, and comes back by the same rule
                Fresh();
                lord = Ours("me", "Grishnakh", 1000, 100, 220);
                enemy = Enemy("a", "Theoden", 1700, 100, 214, 5);
                Look();
                int open = Order(lord, "goto", "castle_orc");
                Hours(1);
                bool away = Last(open) is Move w && (w.Verb == "toward" || w.Verb == "near");
                enemy.Y = 500;
                Hours(2);
                still = !Out(open);
                Hours(6);
                Check(away && still && Out(open), "contract, coming out: a lord far from any walls keeps away from an enemy of 1,700 in the open; that one goes, and he takes up his order again, but not before six hours are over (" + (away ? "" : "he didn't keep away; ") + (still ? "" : "he went on too soon; ") + Did(open) + ")");
            }

            private void HeldWhereHeIs()
            {
                foreach (string held in new[] { "a raid", "a battle", "a siege camp of ours" })
                {
                    Fresh();
                    PartyRow me = held == "a raid" ? Ours("me", "Grishnakh", 1000, 160, 110) : held == "a battle" ? Ours("me", "Grishnakh", 1000, 140, 106) : Ours("me", "Grishnakh", 1000, 169, 101);
                    Look();
                    int id = held == "a raid" ? Order(me, "raid", "village_men", null, null, null, ("avoid_ratio", 5)) : held == "a battle" ? Order(me, "hold") : Order(me, "besiege", "castle_men");
                    if (held == "a raid") me.Raiding = "village_men";
                    if (held == "a battle") Fight(new[] { me }, new[] { Enemy("own", "Boromir", 900, me.X, me.Y) });
                    if (held == "a siege camp of ours")
                    {
                        me.Besieging = me.TargetSettlement = "castle_men";
                        me.Doing = "BesiegeSettlement";
                        _more = s => { s.SettlementById["castle_men"].BesiegedBy = "orcs"; s.SettlementById["castle_men"].Besieger = "p_me"; s.SettlementById["castle_men"].GarrisonStrength = 100; };
                    }
                    Hours(2);
                    _moves.Clear();
                    PartyRow band = null;
                    _more += BandsAbout;
                    band = Band("a", "Mirkwood Stalkers", 4000, me.X + 6, me.Y + 4);
                    Hours(3);
                    Check(!_moves.Any(m => m.Key == id && Takes(m.Value)), "orders.shelters: " + held + " holds him where he is, though 4,000 bandits come close (" + Did(id) + ")");
                }
            }

            // ---------- a place that wouldn't hold ----------

            /// <summary>He is inside Orc Keep, and an army marches on it for some hours.</summary>
            private void WeakPlaces()
            {
                PartyRow Comes(double strength)
                {
                    PartyRow e = Enemy("a", "Theoden", strength, 162, 100, 1.5f);
                    e.Doing = "BesiegeSettlement";
                    e.TargetSettlement = "castle_two";
                    e.Tx = 140;
                    e.Ty = 100;
                    return e;
                }
                PartyRow Within()
                {
                    PartyRow p = Ours("me", "Grishnakh", 500, 140, 100);
                    p.InSettlement = "castle_two";
                    return p;
                }
                foreach (string kind in new[] { "hold", "rest", "goto", "own" })
                    foreach (double enemy in new[] { 9000.0, 700 })
                    {
                        Fresh();
                        PartyRow me = Within();
                        if (kind == "rest") me.SizeLimit = me.Men * 3;
                        Look();
                        var then = new JObject { ["do"] = "goto", ["at"] = "town_orc" };
                        int id = kind == "own" ? Order(me, "wait_there", "castle_two", null, Waits(), then) : kind == "hold" ? Order(me, "hold") : Order(me, kind, "castle_two", null, null, kind == "goto" ? null : then);
                        Hours(2);
                        bool there = _then.Count == 0 && !_freed.ContainsKey(id) && me.InSettlement != null;
                        Comes(enemy);
                        Told();
                        Hours(4);
                        List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                        bool leaves = _then.TryGetValue(id, out JObject next) && (string)next["do"] == "defend" && (string)next["at"] != "castle_two" && (string)next["at"] != null;
                        string say = (there ? "" : "he wasn't in it as this check means him to be; ") + Did(id) + "; then " + (next == null ? "nothing" : next.ToString(Newtonsoft.Json.Formatting.None)) + "; " + string.Join(" / ", told);
                        if (enemy > 1000) Check(there && leaves && told.Count == 1 && told[0].Contains("Orc Keep"), "orders.leaves-weak-place: a lord of 500 in Orc Keep (" + kind + "), which wouldn't hold against the 9,000 who march on it: he goes on guard elsewhere, and one message says so (" + say + ")");
                        else Check(there && next == null, "orders.leaves-weak-place: the Keep would hold against the 700 who march on it: his order goes on (" + kind + "; " + say + ")");
                    }
                // one who marches with an army counts with all of it
                {
                    Fresh();
                    PartyRow me = Within(), leads = Comes(500);
                    leads.ArmyLeader = leads.Id;
                    leads.ArmyMen = 9000;
                    leads.ArmyParties = 9;
                    leads.ArmyStrength = 9000;
                    Look();
                    int id = Calm(me, "hold");
                    Hours(5);
                    Check(_then.ContainsKey(id), "orders.leaves-weak-place: an army of 9,000, whose leader has 500 himself, marches on the Keep: all of it counts, and he leaves (" + Did(id) + ")");
                }
                // a strong enemy near who is busy elsewhere doesn't hide the weaker one who really comes
                foreach (double comes in new[] { 9000.0, 700, 0 })
                {
                    Fresh();
                    PartyRow me = Within(), busy = Enemy("busy", "Imrahil", 20000, 154, 108, 0.5f);
                    busy.ArmyLeader = busy.Id;
                    busy.ArmyMen = 20000;
                    busy.ArmyParties = 1;
                    busy.ArmyStrength = 20000;
                    Look();
                    int id = Calm(me, "hold");
                    if (comes > 0) Comes(comes);
                    Hours(5);
                    Check(_then.ContainsKey(id) == comes > 1000, (comes == 700 ? "orders.leaves-weak-place" : "guard.marched-on") + ": an army of 20,000 stands near the Keep and isn't heading for it" + (comes > 1000 ? ", and 9,000 march on it: they count, and he leaves"
                                                                 : comes > 0 ? ", and 700 march on it, against whom it would hold: only they count, and he stays" : ": nobody marches on it, and he stays") + " (" + Did(id) + ")");
                }
                // an ally's castle whose defenders nobody of ours sees is never called weak
                foreach (bool seen in new[] { false, true })
                {
                    Fresh();
                    PartyRow me = Within();
                    _more = s =>
                    {
                        Ally(s);
                        s.SettlementById["castle_two"].Faction = "dg";
                        s.SettlementById["castle_two"].GarrisonStrength = seen ? 50 : 0;
                        s.SettlementById["castle_two"].Garrison = seen ? 50 : 0;
                        if (seen) s.InspectedByWatched.Add("castle_two"); else s.InspectedByWatched.Remove("castle_two");
                    };
                    Look();
                    int id = Calm(me, "hold");
                    Comes(9000);
                    Hours(5);
                    Check(_then.ContainsKey(id) == seen, "contract, a place whose defenders we can't see: 9,000 march on an ally's castle he is in, whose 50 defenders " + (seen ? "we see: he leaves" : "nobody of ours sees: he stays") + " (" + Did(id) + ")");
                }
                // on his way there, he isn't in it yet
                Fresh();
                PartyRow on = Ours("me", "Grishnakh", 500, 100, 130);
                Look();
                int way = Calm(on, "goto", "castle_two");
                Comes(9000);
                Hours(4);
                Check(_then.Count == 0 && Last(way) is Move g && g.Verb == "goto", "contract, leaving a weak place: one who is only on his way to the Keep goes on (" + Did(way) + ")");

                // one who only shelters there keeps his order, and looks for a better shelter or stays
                foreach (bool? better in new bool?[] { true, false, null })   // null: none would hold, and the other castle is even nearer to where he goes next
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 500, 140, 104);
                    PartyRow host = Enemy("host", "Boromir", 900, 140, 112);
                    _more = s => { Place(s, "castle_new", "New Keep", "castle", better == null ? 134 : 128, 100, better == true ? 6000 : 20); s.SettlementById["castle_two"].GarrisonStrength = 900; };
                    Look();
                    int id = Order(me, "goto", "town_orc");
                    Hours(1);
                    bool aside = Last(id) is Move a && a.Verb == "enter" && a.Place == "castle_two";
                    me.X = 140;
                    me.Y = 100;
                    me.InSettlement = "castle_two";
                    Hours(1);
                    Comes(12000);
                    Hours(5);
                    string to = Last(id) is Move m && m.Verb == "enter" ? m.Place : null;
                    Check(aside && _then.Count == 0 && Run(id)?.Finished == false && to == (better == true ? "castle_new" : "castle_two") && (better == true || !_moves.Any(x => x.Key == id && x.Value.Place == "castle_new")), "orders.leaves-weak-place: a lord only shelters in the Keep when 12,000 march on it, and " + (better == true ? "another castle would hold: he goes there" : "no other place would hold: he stays")
                                                                                                            + ", and keeps his order (" + (aside ? "" : "he wasn't in shelter as this check means him to be; ") + Did(id) + ")");
                }
            }

            // ---------- what comes first ----------

            private void WhichFirst()
            {
                // in one and the same hour a fight he can help in and a danger to himself turn up; then danger and hunger
                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 400, 130, 164);
                Look();
                int id = Order(me, "hold");
                Hours(1);
                Enemy("host", "Theoden", 620, 126, 164, 0.3f);
                BattleRow b = War(1700, 1000);
                Hours(2);
                Check(Helps(id, b), "orders.which-first: a fight we would win with him and a host he would shelter from, in the same hour: he helps (" + Did(id) + ")");
                Fresh();
                me = Ours("me", "Grishnakh", 1000, 140, 105);
                Look();
                id = Order(me, "hold");
                Hours(1);
                me.FoodDays = 1;
                Enemy("a", "Theoden", 1700, 140, 114);
                Hours(2);
                Check(Last(id) is Move m && m.Verb == "enter", "orders.which-first: an enemy to shelter from and hardly any food left, in the same hour: he takes shelter (" + Did(id) + ")");
                // help even when he is hungry
                Fresh();
                me = Away(Ours("me", "Grishnakh", 1000, 0, 0), 4, 270);
                Look();
                id = Order(me, "hold");
                Hours(1);
                me.FoodDays = 1;
                b = War(500, 900);
                Hours(2);
                Check(Helps(id, b), "orders.which-first: a fight we would win with him and hardly any food left, in the same hour: he helps (" + Did(id) + ")");
            }

            /// <summary>The enemy a shadow trails counts as danger only when that one comes at him, or could join another fight he is about to have.</summary>
            private void Shadows()
            {
                void Trails(string what, Action<PartyRow> about, bool shelters)
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 1000, 140, 106), prey = Enemy("prey", "Denethor", 3000, 140, 115);
                    Look();
                    int id = Order(me, "shadow", null, "p_prey");
                    Hours(1);
                    bool trails = Last(id) is Move t && t.Verb == "shadow";
                    about(prey);
                    Hours(2);
                    Check(trails && (Last(id) is Move m && m.Verb == "enter") == shelters, "shadow.turns-on-him: a lord of 1,000 trails an enemy of 3,000; " + what + " (" + (trails ? "" : "he didn't trail him; ") + Did(id) + ")");
                }
                Trails("that one stands there: he trails on", p => { }, false);
                Trails("that one comes nearer, on his way elsewhere: he trails on", p => { p.Y -= 3; p.Doing = "GoToPoint"; p.Tx = 200; p.Ty = 112; }, false);
                Trails("that one turns to attack him: he takes shelter", p => { p.Doing = "EngageParty"; p.TargetParty = "p_me"; p.Tx = 140; p.Ty = 106; }, true);
                Trails("another enemy of 1,000 comes near, whom that one could join: he takes shelter", p => Enemy("other", "Boromir", 1000, 146, 110), true);
                Trails("another enemy of 1,000 comes near, and that one is far away by then: he trails on", p => { p.X = 140; p.Y = 190; p.Speed = 1; Enemy("other", "Boromir", 1000, 146, 110); }, false);
            }

            // ---------- food ----------

            private void Food()
            {
                void Hungry(string entry, string what, double x, double y, int days, string buys, Action<PartyRow> more = null, string tool = "hold", string at = null)
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 700, x, y);
                    more?.Invoke(me);
                    Look();
                    int id = Calm(me, tool, at);
                    Hours(1);
                    me.FoodDays = days;
                    Hours(2);
                    bool trip = Last(id) is Move m && m.Verb == "buy";
                    Check(trip == (buys != null) && (buys == null || Last(id).Value.Place == buys), entry + ": " + what + " (" + Did(id) + ")");
                    if (buys == null || !trip) return;
                    me.FoodDays = 30;
                    Hours(2);
                    Check(Last(id) is Move a && a.Verb == tool, entry + ": and with food again he goes on with his order (" + Did(id) + ")");
                }
                void Markets(Snapshot s) { s.SettlementById["village_orc"].MarketFood = 200; Place(s, "village_new", "New Village", "village", 120, 175, 0); }
                Hungry("orders.food", "food for a day, and Orc Town four hours off: he rides there to buy", 130, 146, 1, "town_orc");
                Hungry("orders.food", "food for two days would last that ride and a day and a half more: he stays", 130, 146, 2, null);
                Hungry("orders.food", "food for two days, and the nearest market almost a day off: he goes now", 110, 170, 2, "village_orc", p => _more = s => { Markets(s); foreach (string far in new[] { "town_orc", "village_new" }) s.SettlementById[far].BesiegedBy = "player_k"; s.Settlements.RemoveAll(x => x.Id == "village_new" || x.Id == "town_orc"); s.SettlementById.Remove("village_new"); s.SettlementById.Remove("town_orc"); });
                Hungry("orders.food", "two markets, one of them nearer: he rides to that one", 118, 168, 1, "village_new", p => _more = Markets);
                Hungry("orders.food", "inside a town the game feeds him: he stays", 130, 160, 1, null, p => p.InSettlement = "town_orc");
                Hungry("orders.food", "inside a castle nothing does: he rides out to buy", 140, 100, 1, "town_orc", p => p.InSettlement = "castle_two");
                Hungry("orders.food", "a battle holds him", 130, 146, 0, null, p => Fight(new[] { p }, new[] { Enemy("own", "Boromir", 700, p.X, p.Y) }));
                Hungry("orders.food", "a raid holds him", 160, 110, 0, null, p => p.Raiding = "village_men", "raid", "village_men");
                Hungry("orders.food", "a siege around him holds him", 140, 100, 0, null, p =>
                {
                    p.InSettlement = "castle_two";
                    PartyRow camp = Enemy("camp", "Theoden", 3000, 141, 101, 0.3f);
                    camp.Besieging = camp.TargetSettlement = "castle_two";
                    camp.Doing = "BesiegeSettlement";
                    _more = s => { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = "p_camp"; };
                });

                // in a siege camp of ours: he stays, and the agent is told once, and again only after he has had more
                Fresh();
                PartyRow head = Ours("head", "Gorbag", 900, 168, 101), me2 = Ours("me", "Grishnakh", 700, 168, 100);
                foreach (PartyRow p in new[] { head, me2 }) { p.Besieging = p.TargetSettlement = "castle_men"; p.Doing = "BesiegeSettlement"; }
                _more = s => { s.SettlementById["castle_men"].BesiegedBy = "orcs"; s.SettlementById["castle_men"].Besieger = "p_head"; s.SettlementById["castle_men"].GarrisonStrength = 300; };
                Look();
                int[] ids = { Calm(head, "besiege", "castle_men"), Calm(me2, "besiege", "castle_men") };
                Hours(2);
                Told();
                _moves.Clear();
                List<string> Low() => Told().Where(t => t.Contains("Grishnakh") && t.IndexOf("food", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                me2.FoodDays = 1;
                Hours(8);
                List<string> first = Low();
                Check(!_moves.Any(m => m.Value.Verb == "buy") && first.Count == 1, "orders.camp-food: a lord in a siege camp of ours has food for a day: he stays, and the agent is told once in eight hours (" + Did(ids) + "; " + string.Join(" / ", first) + ")");
                me2.FoodDays = 20;
                Hours(3);
                me2.FoodDays = 1;
                Hours(5);
                List<string> second = Low();
                Check(first.Count == 1 && second.Count == 1 && !_moves.Any(m => m.Value.Verb == "buy"), "orders.camp-food: he has had more and runs low again: the agent is told again (" + string.Join(" / ", second) + ")");
            }

            // ---------- how an order ends ----------

            /// <summary>An order an agent wrote itself that ends after two hours, in the way given, with a message of its own or without.</summary>
            private static ToolDef Ends(string end, bool says = false, string guardAt = null, string takes = "")
            {
                ToolDef d = ToolDef.FromJson("{\"tool\": \"wait_a_little\", \"about\": \"waits\", \"takes\": {" + takes + "}, \"start\": \"wait\", \"states\": {\"wait\": {\"about\": \"waits\", \"do\": \"hold\", \"when\": [{\"if\": \"hours_running >= 2\", \"go\": \"over\""
                                             + (says ? ", \"poke\": \"{me} counted 4711 crows.\"" : "") + "}]}, \"over\": {\"end\": \"" + end + "\"" + (guardAt == null ? "" : ", \"guard_at\": \"" + guardAt + "\"") + "}}}", "wait_a_little", "orcs");
                return d;
            }

            private static string Show(JObject then) => then == null ? "nothing" : then.ToString(Newtonsoft.Json.Formatting.None);

            private void HowItEnds()
            {
                foreach (string end in new[] { "free", "fail", "stop", "hold" })
                    foreach (bool next in new[] { true, false })
                        foreach (bool says in new[] { true, false })
                        {
                            Fresh();
                            PartyRow me = Ours("me", "Grishnakh", 700, 137, 106);
                            Look();
                            Told();
                            JObject then = next ? new JObject { ["do"] = "goto", ["at"] = "town_orc" } : null;
                            int freed = _freed.Count, id = Order(me, "wait_a_little", null, null, Ends(end, says), then, ("caution", 0));
                            Hours(5);
                            List<string> told = Told();
                            _then.TryGetValue(id, out JObject after);
                            bool starts = next && (end == "free" || end == "hold"), stands = !next && end == "hold", guards = !starts && !stands;
                            string what = "an order that ends as \"" + end + "\", " + (next ? "with a next order" : "without a next order") + (says ? ", with a message of its own" : "");
                            string say = " (then " + Show(after) + "; " + Did(id) + "; " + string.Join(" / ", told) + ")";
                            if (starts) Check(after != null && JToken.DeepEquals(after, then), "orders.next-order: " + what + ": that one starts" + say);
                            else if (stands) Check(after == null && _freed.Count == freed && Last(id) is Move h && h.Verb == "hold", "contract, how an order ends: " + what + ": he stands where he is" + say);
                            else
                            {
                                Check(after != null && (string)after["do"] == "defend" && (string)after["at"] == "castle_two" && after.Properties().All(p => p.Name == "do" || p.Name == "at"), (next ? "orders.next-order: " : "orders.over: ") + what + ": he goes on guard at Orc Keep, the nearest holding" + (next ? ", and the next order doesn't start" : "") + say);
                                Check(told.Count == 1 && told[0].Contains("Grishnakh") && told[0].Contains("Orc Keep") && (!says || told[0].Contains("4711")), "orders.goes-on-guard: " + what + ": one message tells the agent where he goes on guard" + (says ? ", together with the order's own" : "") + say);
                            }
                        }
            }

            private void NearestHolding()
            {
                void Goes(string what, double x, double y, string to, Action more = null, double strength = 700, ToolDef own = null, string at = null)
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", strength, x, y), other = Ours("far", "Lagduf", 100, 60, 40);
                    more?.Invoke();
                    Look();
                    Calm(other, "hold");   // somebody has an order: where the enemies are heading is noted only then
                    Hours(3);
                    Told();
                    ToolDef d = own ?? Ends("fail");
                    if (d.Problems.Count > 0) { Check(false, "contract, how an order ends: " + what + " (the order isn't accepted: " + string.Join("; ", d.Problems) + ")"); return; }
                    int freed = _freed.Count, id = Order(me, "wait_a_little", at, null, d, null, ("caution", 0));
                    Hours(4);
                    _then.TryGetValue(id, out JObject after);
                    List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    Check(to == null ? after == null && _freed.Count == freed && Last(id) is Move h && h.Verb == "hold" && told.Count == 1 : after != null && (string)after["do"] == "defend" && (string)after["at"] == to, "orders.goes-on-guard: " + what + " (then " + Show(after) + "; " + Did(id) + "; " + string.Join(" / ", told) + ")");
                }
                void Besieged(string id, PartyRow camp, Snapshot s) { s.SettlementById[id].BesiegedBy = "player_k"; s.SettlementById[id].Besieger = camp.Id; }
                PartyRow Marches(double strength, string to, float x, float y, float tx, float ty)
                {
                    PartyRow e = Enemy("a", "Theoden", strength, x, y, 1.5f);
                    e.Doing = "BesiegeSettlement";
                    e.TargetSettlement = to;
                    e.Tx = tx;
                    e.Ty = ty;
                    return e;
                }
                Goes("he stands near Orc Keep: there", 136, 104, "castle_two");
                Goes("he stands near Orc Village: a village is a holding too", 113, 108, "village_orc");
                Goes("the Keep is besieged: to the next nearest, Orc Village", 130, 103, "village_orc", () =>
                {
                    PartyRow camp = Enemy("camp", "Boromir", 2000, 141, 99, 0.3f);
                    camp.Besieging = camp.TargetSettlement = "castle_two";
                    camp.Doing = "BesiegeSettlement";
                    _more = s => Besieged("castle_two", camp, s);
                });
                Goes("9,000 march on the Keep, which wouldn't hold: to Orc Village", 130, 103, "village_orc", () => Marches(9000, "castle_two", 164, 100, 140, 100));
                Goes("300 march on the Keep, which would hold: there all the same", 130, 103, "castle_two", () => Marches(300, "castle_two", 164, 100, 140, 100));
                Goes("300 march on the Keep, which would hold against them, and an army of 20,000 stands near by and isn't heading for it: there all the same", 130, 103, "castle_two", () => { Marches(300, "castle_two", 164, 100, 140, 100); Enemy("busy", "Imrahil", 20000, 156, 116, 0.5f); });
                Goes("300 march on Orc Village, which never holds: to Orc Castle behind it", 109, 108, "castle_orc", () => Marches(300, "village_orc", 134, 108, 110, 104));

                // would it hold: asked with him inside
                Fresh();
                PartyRow strong = Ours("me", "Grishnakh", 1500, 130, 103);
                World w = Now();
                SettlementRow keep = w.Holding("castle_two");
                double alone = 0, with = 0;
                for (double e = 100; e < 20000; e += 50) { if (w.Holds(keep, null, e)) alone = e; if (w.Holds(keep, strong.Id, e)) with = e; }
                double between = (alone + with) / 2;
                Goes("the Keep would hold against the " + N(between) + " who march on it only with him inside: there", 130, 103, "castle_two", () => Marches(between, "castle_two", 164, 100, 140, 100), 1500);
                Check(with > alone + 300, "orders.goes-on-guard: and that is a real difference: with him it holds against " + N(with) + ", without him against " + N(alone));

                // nowhere to go
                Goes("the only holding we have left is besieged: he holds where he is, and one message says so", 130, 103, null, () =>
                {
                    PartyRow camp = Enemy("camp", "Boromir", 2000, 141, 99, 0.3f);
                    camp.Besieging = camp.TargetSettlement = "castle_two";
                    camp.Doing = "BesiegeSettlement";
                    _more = s => { foreach (string id in new[] { "castle_orc", "village_orc", "town_orc" }) s.SettlementById[id].Faction = "player_k"; Besieged("castle_two", camp, s); };
                });

                // an ending can name the holding
                const string At = "\"at\": \"own_fort: a place\"";
                Goes("the ending names Orc Castle, farther than the Keep: there", 136, 104, "castle_orc", null, 700, Ends("fail", false, "at", At), "castle_orc");
                Goes("the ending names Orc Castle, but it is besieged: to the nearest", 136, 104, "castle_two", () =>
                {
                    PartyRow camp = Enemy("camp", "Boromir", 2000, 101, 99, 0.3f);
                    camp.Besieging = camp.TargetSettlement = "castle_orc";
                    camp.Doing = "BesiegeSettlement";
                    _more = s => Besieged("castle_orc", camp, s);
                }, 700, Ends("fail", false, "at", At), "castle_orc");
                Check(Ends("fail", false, "at", At).Problems.Count == 0 && Ends("fail", false, "no_such_thing(at)", At).Problems.Count > 0, "contract, how an order ends: guard_at is checked like any other expression: a question that doesn't exist is refused (" + string.Join("; ", Ends("fail", false, "no_such_thing(at)", At).Problems) + ")");
            }

            /// <summary>The place an order is for is lost, or the siege it was to break is over.</summary>
            private void LostPlaces()
            {
                foreach (string kind in new[] { "goto", "rest", "sell" })
                    foreach (bool inside in new[] { false, true })
                    {
                        if (inside && kind != "rest") continue;   // the other two are over once he is there
                        Fresh();
                        PartyRow me = Ours("me", "Grishnakh", 700, 137, 130);
                        me.SizeLimit = me.Men * 3;
                        if (inside) { me.X = 140; me.Y = 100; me.InSettlement = "castle_two"; }
                        Look();
                        int id = Order(me, kind, "castle_two", null, null, new JObject { ["do"] = "goto", ["at"] = "town_orc" }, ("caution", 0));
                        Hours(2);
                        bool going = _then.Count == 0;
                        Told();
                        me.InSettlement = null;
                        _more = s => s.SettlementById["castle_two"].Faction = "player_k";
                        Hours(2);
                        _then.TryGetValue(id, out JObject after);
                        List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                        Check(going && after != null && (string)after["do"] == "defend" && (string)after["at"] != "castle_two" && told.Count == 1 && told[0].Contains("Orc Keep"), "orders.place-lost: Orc Keep falls while he " + (inside ? "is in it" : "is on his way there") + " (" + kind + "): the order has failed, he goes on guard, his next order doesn't start, and one message says so ("
                                                                                             + (going ? "" : "his order was over before; ") + "then " + Show(after) + "; " + string.Join(" / ", told) + ")");
                    }

                // it is over already, and he only stands there: he is away in a fight when the place falls
                Fresh();
                PartyRow stood = Ours("me", "Grishnakh", 1000, 140, 100);
                stood.InSettlement = "castle_two";
                Look();
                int stand = Calm(stood, "goto", "castle_two");
                Hours(2);
                BattleRow fight = War(500, 900, 140, 114);
                Hours(2);
                bool away = Helps(stand, fight);
                stood.InSettlement = null;
                stood.Y = 113;
                _more = s => s.SettlementById["castle_two"].Faction = "player_k";
                Told();
                _then.Clear();
                Over(fight);
                Hours(3);
                _then.TryGetValue(stand, out JObject guard);
                Check(away && guard != null && (string)guard["do"] == "defend" && (string)guard["at"] != "castle_two", "orders.place-lost: goto has left him standing in Orc Keep, he rides to help, and meanwhile the Keep falls: he goes on guard elsewhere (" + (away ? "" : "he never rode; ") + "then " + Show(guard) + "; " + Did(stand) + ")");

                // the relieve order: the siege is over, never came, or the place has fallen, or he has waited too long
                foreach (string end in new[] { "the siege is over", "the place has fallen", "he has waited his full time" })
                    foreach (bool next in new[] { true, false })
                    {
                        Fresh();
                        PartyRow me = Ours("me", "Grishnakh", 300, 112, 130), camp = Enemy("camp", "Boromir", 3000, 141, 101, 0.3f);
                        camp.Besieging = camp.TargetSettlement = "castle_two";
                        camp.Doing = "BesiegeSettlement";
                        Action<Snapshot> siege = s => { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = "p_camp"; };
                        _more = siege;
                        Look();
                        var then = next ? new JObject { ["do"] = "goto", ["at"] = "town_orc" } : null;
                        int id = Order(me, "relieve", "castle_two", null, null, then, ("caution", 0), ("wait_hours", end.StartsWith("he") ? 6 : 72));
                        Hours(3);
                        bool waits = _then.Count == 0;
                        if (!end.StartsWith("he"))
                        {
                            camp.Besieging = camp.TargetSettlement = null;
                            camp.Doing = "Hold";
                            camp.X = 170;
                            _more = s => { if (end == "the place has fallen") s.SettlementById["castle_two"].Faction = "player_k"; };
                        }
                        Hours(6);
                        _then.TryGetValue(id, out JObject after);
                        bool starts = next && end == "the siege is over";
                        Check(waits && after != null && (starts ? JToken.DeepEquals(after, then) : (string)after["do"] == "defend"), "relieve.afterwards: " + end + ", " + (next ? "and he carries a next order: " : "and he has no next order: ") + (starts ? "it starts" : "he goes on guard" + (next ? ", and it doesn't start" : ""))
                                                                                                                   + " (" + (waits ? "" : "it was over before; ") + "then " + Show(after) + ")");
                    }

                // recruit and supply end on the game's side: the game says what came of them
                foreach (string kind in new[] { "recruit", "supply", "join" })
                    foreach (var (done, next) in new[] { (true, true), (true, false), (false, true), (false, false) })
                    {
                        Fresh();
                        PartyRow me = Ours("me", "Grishnakh", 700, 137, 106);
                        Look();
                        var then = next ? new JObject { ["do"] = "goto", ["at"] = "town_orc" } : null;
                        if (kind == "join" && done) continue;   // one who has joined rides in that army
                        if (kind == "join") Bystanders();
                        int id = kind == "join" ? Order(me, "join", null, "p_head", null, then, ("caution", 0)) : Order(me, kind, kind == "recruit" ? "town_orc" : "castle_two", null, null, then, ("caution", 0));
                        Hours(2);
                        _next = null;
                        Runner.MoveEnded(id, done ? "it is done" : "it could not be done", done);
                        Hours(1);
                        _then.TryGetValue(id, out JObject after);
                        after = after ?? _next;
                        bool starts = done && next;
                        Check(after != null && (starts ? JToken.DeepEquals(after, then) : (string)after["do"] == "defend" && (string)after["at"] == "castle_two"), "contract, endings: " + kind + " " + (done ? "is done" : "couldn't be done") + ", " + (next ? "and he carries a next order: " : "and he has no next order: ") + (starts ? "it starts" : "he goes on guard at the nearest holding")
                                                                                                                                       + " (then " + Show(after) + ")");
                    }

                // an order an agent wrote itself that takes too long to work out, hour after hour, is stopped
                double slow = Runner.SlowMs;
                try
                {
                    Runner.SlowMs = -1;   // whatever it takes is too long
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 700, 137, 106);
                    Look();
                    Told();
                    int id = Order(me, "wait_there", "castle_two", null, Waits(), new JObject { ["do"] = "goto", ["at"] = "town_orc" }, ("caution", 0));
                    int freed = _freed.Count;
                    Hours(5);
                    _then.TryGetValue(id, out JObject after);
                    List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    Check(after != null && (string)after["do"] == "defend" && _freed.Count == freed && told.Count == 1 && told[0].Contains("Orc Keep"), "contract, endings: an own order that takes too long each hour is stopped: he goes on guard, the next order doesn't start, and one message says so (then " + Show(after) + "; " + string.Join(" / ", told) + ")");
                }
                finally { Runner.SlowMs = slow; }

                // an enemy he was sent at is gone: carried out, so his next order starts
                foreach (bool next in new[] { true, false })
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 700, 137, 130), prey = Enemy("prey", "Denethor", 300, 137, 150);
                    Look();
                    var then = next ? new JObject { ["do"] = "goto", ["at"] = "town_orc" } : null;
                    int id = Order(me, "engage", null, "p_prey", null, then, ("caution", 0));
                    Hours(2);
                    _parties.Remove(prey);
                    Hours(2);
                    _then.TryGetValue(id, out JObject after);
                    Check(after != null && (next ? JToken.DeepEquals(after, then) : (string)after["do"] == "defend"), "contract, how an order ends: the enemy he was sent at is gone: " + (next ? "his next order starts" : "without a next order he goes on guard") + " (then " + Show(after) + ")");
                }
            }

            /// <summary>What an order names as the next was refused by the game: he goes on guard, as after any order that failed.</summary>
            private void NextOrderRefused()
            {
                const string Why = "there is no lord of that name";
                JObject Guard(string at) => new JObject { ["do"] = "defend", ["at"] = at };
                bool On(JObject then, string at) => then != null && (string)then["do"] == "defend" && (string)then["at"] == at;

                // his order is over, its next one started, and the game says no
                int Refusable(JObject then, Action more, out PartyRow me)
                {
                    Fresh();
                    me = Ours("me", "Grishnakh", 700, 137, 106);
                    Ours("far", "Lagduf", 100, 60, 40);
                    more?.Invoke();
                    Look();
                    int id = Order(me, "wait_a_little", null, null, Ends("free"), then, ("caution", 0));
                    Hours(4);
                    return id;
                }
                void Camp()
                {
                    PartyRow camp = Enemy("camp", "Boromir", 2000, 141, 99, 0.3f);
                    camp.Besieging = camp.TargetSettlement = "castle_two";
                    camp.Doing = "BesiegeSettlement";
                }
                void Siege(Snapshot s) { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = "p_camp"; }
                void NothingLeft(Snapshot s) { foreach (string id in new[] { "castle_orc", "village_orc", "town_orc" }) s.SettlementById[id].Faction = "player_k"; Siege(s); }

                foreach (var (what, then, more, to) in new (string, JObject, Action, string)[]
                {
                    ("a next order the game refuses", new JObject { ["do"] = "join", ["target"] = "lord_nobody" }, null, "castle_two"),
                    ("the same with Orc Keep, the nearest, besieged", new JObject { ["do"] = "join", ["target"] = "lord_nobody" }, () => { Camp(); _more = Siege; }, "village_orc"),
                    ("a next order to guard Orc Castle, which the agent wrote and the game refuses", Guard("castle_orc"), null, "castle_two"),
                    ("a next order to guard Orc Keep, which the agent wrote, refused because it is besieged by then", Guard("castle_two"), () => { Camp(); _more = Siege; }, "village_orc")
                })
                {
                    int id = Refusable(then, more, out _);
                    bool began = _then.TryGetValue(id, out JObject first) && JToken.DeepEquals(first, then);
                    _then.Clear();
                    Told();
                    Runner.NextRefused(id, Why);
                    Hours(1);
                    _then.TryGetValue(id, out JObject after);
                    List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    string place = to == "castle_two" ? "Orc Keep" : "Orc Village";
                    Check(began && On(after, to), "orders.next-order: " + what + ": he goes on guard at " + place + " (" + (began ? "" : "it never started: " + Show(first) + "; ") + "then " + Show(after) + ")");
                    Check(told.Count == 1 && told[0].Contains(place) && told[0].Contains(Why), "orders.goes-on-guard: " + what + ": the agent is told once, why, and where he goes on guard (" + string.Join(" / ", told) + ")");

                    // and that guard order is refused as well: no end of trying
                    if (!began || after == null) continue;
                    _then.Clear();
                    int moves = _moves.Count;
                    Told();
                    Runner.NextRefused(id, "the place takes nobody");
                    Hours(2);
                    List<string> stays = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    Check(stays.Count == 1, "orders.goes-on-guard: " + what + ", and the guard order that followed is refused too: the agent, who was told that he goes on guard, is told once that he doesn't (" + string.Join(" / ", stays) + ")");
                    _then.TryGetValue(id, out JObject again);
                    Check(again == null && HoldsSince(id, moves), "contract, endings: " + what + ", and the guard order that followed is refused too: he holds where he is (then " + Show(again) + "; " + string.Join(", ", _moves.Skip(moves).Where(m => m.Key == id).Select(m => Say(m.Value))) + ")");
                }

                // the order failed, so the rule itself put him on guard, and that is refused
                Fresh();
                PartyRow failed = Ours("me", "Grishnakh", 700, 137, 106);
                Look();
                int fail = Order(failed, "wait_a_little", null, null, Ends("fail"), null, ("caution", 0));
                Hours(4);
                bool guards = _then.TryGetValue(fail, out JObject g) && On(g, "castle_two");
                _then.Clear();
                Told();
                int before = _moves.Count;
                Runner.NextRefused(fail, Why);
                Hours(2);
                Check(guards && _then.Count == 0 && HoldsSince(fail, before), "contract, endings: an order failed, and the guard order the rule gave him is refused: he holds, and no other guard order is tried (" + (guards ? "" : "he never went on guard; ") + _then.Count + " more; "
                      + string.Join(", ", _moves.Skip(before).Where(m => m.Key == fail).Select(m => Say(m.Value))) + ")");

                // nowhere to go
                int none = Refusable(new JObject { ["do"] = "goto", ["at"] = "castle_nowhere" }, () => { Camp(); _more = NothingLeft; }, out _);
                _then.Clear();
                Told();
                before = _moves.Count;
                Runner.NextRefused(none, Why);
                Hours(2);
                List<string> said = Told().Where(t => t.Contains("Grishnakh")).ToList();
                Check(_then.Count == 0 && HoldsSince(none, before) && said.Count == 1, "orders.goes-on-guard: a next order is refused and no holding of ours is fit: he stays where he is, and one message says so (" + _then.Count + " more; "
                      + string.Join(", ", _moves.Skip(before).Where(m => m.Key == none).Select(m => Say(m.Value))) + "; " + string.Join(" / ", said) + ")");

                // the same for a lord no order holds any more
                foreach (bool fit in new[] { true, false })
                {
                    Fresh();
                    PartyRow me = Ours("me", "Grishnakh", 700, 137, 106), other = Ours("far", "Lagduf", 100, 60, 40);
                    if (!fit) { Camp(); _more = NothingLeft; }
                    Look();
                    Calm(other, "hold");
                    Hours(1);
                    Told();
                    _nexts.Clear();
                    Runner.NextRefused(new ToolOrder { Tool = "supply", Lord = me.Leader, LordName = me.Name, Party = me.Id, Realm = "orcs", Then = new JObject { ["do"] = "goto", ["at"] = "castle_nowhere" } }, Why);
                    Hours(1);
                    List<string> told = Told().Where(t => t.Contains("Grishnakh")).ToList();
                    string went = string.Join("; ", _nexts.Select(n => n.Key + ": " + Show(n.Value)));
                    if (fit) Check(_nexts.Count == 1 && _nexts[0].Key == "Grishnakh" && On(_nexts[0].Value, "castle_two") && told.Count == 1 && told[0].Contains("Orc Keep") && told[0].Contains(Why), "orders.next-order: no order holds him any more when his next one is refused: he goes on guard all the same, and the agent is told once ("
                                   + went + "; " + string.Join(" / ", told) + ")");
                    else Check(_nexts.Count == 1 && (string)_nexts[0].Value["do"] == "hold" && told.Count == 1, "orders.goes-on-guard: and with no holding fit he stays where he is, told once (" + went + "; " + string.Join(" / ", told) + ")");
                }
            }

            /// <summary>An army breaks up: each of its lords goes on guard at the holding nearest to him.</summary>
            private void OutOfAnArmy()
            {
                ToolOrder Of(PartyRow p, JObject then = null) => new ToolOrder { Tool = "join", Lord = p.Leader, LordName = p.Name, Party = p.Id, Realm = "orcs", Target = "p_head", Then = then };
                void Out(string what, Action more, Func<PartyRow[], List<ToolOrder>> who, params (string Lord, string At, string Place)[] want)
                {
                    Fresh();
                    PartyRow a = Ours("a", "Grishnakh", 700, 137, 106), b = Ours("b", "Lagduf", 700, 97, 100), c = Ours("c", "Radbug", 700, 131, 156), other = Ours("far", "Muzgash", 100, 60, 40);
                    more?.Invoke();
                    Look();
                    Calm(other, "hold");
                    Hours(1);
                    Told();
                    _nexts.Clear();
                    Runner.OutOfArmy("Gorbag", who(new[] { a, b, c }));
                    Hours(1);
                    List<string> told = Told().Where(t => t.Contains("Gorbag") || want.Any(w => t.Contains(w.Lord))).ToList();
                    string went = string.Join("; ", _nexts.Select(n => n.Key + ": " + Show(n.Value)));
                    Check(_nexts.Count == want.Length && want.All(w => _nexts.Count(n => n.Key == w.Lord && (w.At == null ? (string)n.Value["do"] == "hold" : (string)n.Value["do"] == "defend" && (string)n.Value["at"] == w.At)) == 1), "orders.goes-on-guard: " + what + " (" + went + ")");
                    if (want.Length > 0) Check(told.Count == 1 && told[0].Contains("Gorbag") && want.All(w => told[0].Contains(w.Lord) && (w.Place == null || told[0].Contains(w.Place))), "contract, endings: and one message names the army's leader, each lord and where he goes: " + what + " (" + string.Join(" / ", told) + ")");
                    else Check(told.Count == 0, "contract, endings: and nothing is said of nobody (" + string.Join(" / ", told) + ")");
                }
                (string, string, string) keep = ("Grishnakh", "castle_two", "Orc Keep"), castle = ("Lagduf", "castle_orc", "Orc Castle"), town = ("Radbug", "town_orc", "Orc Town");
                Out("an army breaks up: each of its three lords goes on guard at the holding nearest to him", null, p => p.Select(x => Of(x)).ToList(), keep, castle, town);
                Out("one lord alone comes out of an army", null, p => new List<ToolOrder> { Of(p[1]) }, castle);
                Out("a next order one of them carries doesn't start, for his order was broken off", null, p => new List<ToolOrder> { Of(p[0], new JObject { ["do"] = "goto", ["at"] = "town_orc" }) }, keep);
                Out("an army without any of our lords breaks up: nothing happens", null, p => new List<ToolOrder>());
                Out("with no holding of ours fit, each stays where he is", () =>
                {
                    PartyRow camp = Enemy("camp", "Boromir", 2000, 141, 99, 0.3f);
                    camp.Besieging = camp.TargetSettlement = "castle_two";
                    camp.Doing = "BesiegeSettlement";
                    _more = s =>
                    {
                        foreach (string id in new[] { "castle_orc", "village_orc", "town_orc" }) s.SettlementById[id].Faction = "player_k";
                        s.SettlementById["castle_two"].BesiegedBy = "player_k";
                        s.SettlementById["castle_two"].Besieger = "p_camp";
                    };
                }, p => new List<ToolOrder> { Of(p[0]), Of(p[2]) }, ("Grishnakh", null, null), ("Radbug", null, null));
            }

            /// <summary>He holds from then on: told to since, or told to before and nothing else after it, since his last move stays in force until another takes its place.</summary>
            private bool HoldsSince(int id, int moves) => Last(id) is Move now && now.Verb == "hold" && _moves.Skip(moves).Where(m => m.Key == id).All(m => m.Value.Verb == "hold");
            private static bool GuardAt(JObject then, string at) => then != null && (string)then["do"] == "defend" && (at == null || (string)then["at"] == at);
            private List<string> ToldOf(string name) => Told().Where(t => t.Contains(name)).ToList();

            /// <summary>The game refuses the guard order he goes on by himself: he holds, and tries again every six hours (orders.guard-refused, orders.guard-again).</summary>
            private void GuardTriedAgain()
            {
                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 700, 137, 106);
                Look();
                int id = Order(me, "wait_a_little", null, null, Ends("fail"), null, ("caution", 0));
                Hours(4);
                bool guards = _then.TryGetValue(id, out JObject g) && GuardAt(g, "castle_two");
                Told();
                for (int turn = 1; turn <= 3; turn++)
                {
                    _then.Clear();
                    int before = _moves.Count;
                    Runner.NextRefused(id, "the place takes nobody");
                    Hours(5);
                    bool holds = _then.Count == 0 && HoldsSince(id, before);
                    Hours(2);
                    _then.TryGetValue(id, out JObject again);
                    List<string> told = ToldOf("Grishnakh");
                    Check(guards && holds && GuardAt(again, "castle_two"), "orders.guard-again: refused for the " + (turn == 1 ? "first" : turn == 2 ? "second" : "third") + " time, he holds where he is for six hours, and then the guard order is tried again (" + (holds ? "" : "he didn't hold; ") + "then " + Show(again) + "; "
                          + string.Join(", ", _moves.Skip(before).Where(m => m.Key == id).Select(m => Say(m.Value))) + ")");
                    Check(told.Count == (turn == 1 ? 1 : 0), "orders.guard-refused: the agent is told of it once, not again with the " + (turn == 1 ? "first" : turn == 2 ? "second" : "third") + " refusal (" + told.Count + ": " + string.Join(" / ", told) + ")");
                }

                // six hours later another holding is the nearest that will do
                Fresh();
                me = Ours("me", "Grishnakh", 700, 130, 103);
                Look();
                id = Order(me, "wait_a_little", null, null, Ends("fail"), null, ("caution", 0));
                Hours(4);
                _then.Clear();
                Runner.NextRefused(id, "the place takes nobody");
                Hours(2);
                PartyRow camp = Enemy("camp", "Boromir", 2000, 141, 99, 0.3f);
                camp.Besieging = camp.TargetSettlement = "castle_two";
                camp.Doing = "BesiegeSettlement";
                _more = s => { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = "p_camp"; };
                Hours(5);
                _then.TryGetValue(id, out JObject other);
                Check(GuardAt(other, "village_orc"), "orders.guard-refused: while he holds, Orc Keep is besieged: when he tries again it is at the nearest holding that will do by then (then " + Show(other) + ")");

                // and a new order of the agent's in between ends it
                Fresh();
                me = Ours("me", "Grishnakh", 700, 137, 106);
                Look();
                id = Order(me, "wait_a_little", null, null, Ends("fail"), null, ("caution", 0));
                Hours(4);
                Runner.NextRefused(id, "the place takes nobody");
                Hours(2);
                Runner.Ended(id, "another order");
                int fresh = Calm(me, "goto", "castle_orc");
                _then.Clear();
                Hours(8);
                Check(_then.Count == 0 && Last(fresh) is Move w && w.Verb == "goto", "orders.goes-on-guard: another order of the agent's replaces it: nothing is tried again (" + string.Join("; ", _then.Select(t => Show(t.Value))) + "; " + Did(fresh) + ")");
            }

            /// <summary>His next order was carried out and holds nobody, as when he disbands his army: he goes on guard.</summary>
            private void NothingAfterIt()
            {
                Fresh();
                PartyRow me = Ours("me", "Grishnakh", 700, 137, 106);
                Look();
                var then = new JObject { ["do"] = "disband" };
                int id = Order(me, "wait_a_little", null, null, Ends("free"), then, ("caution", 0));
                Hours(4);
                bool began = _then.TryGetValue(id, out JObject first) && JToken.DeepEquals(first, then);
                _then.Clear();
                Told();
                int freed = _freed.Count;
                Runner.NothingFollowed(id, "his army is disbanded");
                Hours(2);
                _then.TryGetValue(id, out JObject after);
                List<string> told = ToldOf("Grishnakh");
                Check(began && GuardAt(after, "castle_two") && _freed.Count == freed, "orders.over: his next order, to disband his army, is carried out and leaves him with nothing to do: he goes on guard (" + (began ? "" : "it never started; ") + "then " + Show(after) + ")");
                Check(told.Count == 1 && told[0].Contains("Orc Keep"), "orders.goes-on-guard: and the agent is told once where (" + string.Join(" / ", told) + ")");
            }

            /// <summary>An order that is as good as another, but not the same one.</summary>
            private sealed class Alike
            {
                private readonly string _what;
                public Alike(string what) { _what = what; }
                public override bool Equals(object o) => o is Alike a && a._what == _what;
                public override int GetHashCode() => _what.GetHashCode();
            }

            /// <summary>Whether the order in force in Party AI Controls was given by hand (PacRules.ByHand): only then it ends one of ours. What waits there, and what it does by itself, counts for nothing.</summary>
            private static void RulersByHand()
            {
                object ours = new Alike("ours"), first = new Alike("first"), second = new Alike("second"), backup = new Alike("backup"), fresh = new Alike("new");
                List<object> Q(params object[] of) => of.ToList();
                void Is(bool byHand, string what, object now, object mirror, List<object> waited, List<object> queue, bool takenOff = false, bool itsOwn = false)
                {
                    bool got = PacRules.ByHand(now, mirror, waited, queue, backup, takenOff, itsOwn);
                    Check(got == byHand, "orders.rulers-waiting: " + what + ": " + (byHand ? "given by hand, so ours ends" : "not by hand, so ours goes on") + (got == byHand ? "" : " (it says otherwise)"));
                }
                // not by hand
                Is(false, "nothing is in force there", null, ours, Q(first), Q(first));
                Is(false, "nothing is in force there, and it took one off by itself", null, ours, Q(first), Q(), true);
                Is(false, "ours is in force there, as it was shown", ours, ours, Q(first, second), Q(first, second));
                Is(false, "his backup order has begun", backup, ours, Q(), Q());
                Is(false, "his backup order has begun after one was taken off", backup, ours, Q(first), Q(first), true);
                Is(false, "his backup order has begun, and none of ours was shown", backup, null, Q(), Q());
                Is(false, "it has begun to recruit by itself", fresh, ours, Q(), Q(), false, true);
                Is(false, "it has begun to recruit by itself after one was taken off", fresh, ours, Q(first), Q(first), true, true);
                Is(false, "he joined an army or his aim is gone, and the first of his queue moved up", first, ours, Q(first, second), Q(second), true);
                Is(false, "the only one of his queue moved up in the same way", first, ours, Q(first), Q(), true);
                Is(false, "the first of his queue moved up in the same way, and none of ours was shown", first, null, Q(first, second), Q(second), true);
                // by hand
                Is(true, "a new order, with nothing waiting", fresh, ours, Q(), Q());
                Is(true, "a new order, with others waiting as before", fresh, ours, Q(first, second), Q(first, second));
                Is(true, "a new order, and none of ours was shown", fresh, null, Q(), Q());
                Is(true, "a new order after one was taken off", fresh, ours, Q(first), Q(first), true);
                Is(true, "I moved the first of his queue up, and ours stands in the queue now", first, ours, Q(first, second), Q(ours, second));
                Is(true, "I moved the second of his queue up, and ours stands in the queue now", second, ours, Q(first, second), Q(first, ours));
                Is(true, "the first of his queue is in force, ours stands in the queue, and one was taken off as well: with both signs it is mine", first, ours, Q(first, second), Q(ours, second), true);
                Is(true, "the first of his queue is in force, and nothing shows how it got there", first, ours, Q(first, second), Q(second));
                Is(true, "the same, and none of ours was shown", first, null, Q(first), Q());
                // the same object, not one that is like it
                Is(true, "a new order just like ours", new Alike("ours"), ours, Q(), Q());
                Is(true, "a new order just like his backup", new Alike("backup"), ours, Q(), Q());
                Is(true, "a new order just like the first of his queue, after one was taken off", new Alike("first"), ours, Q(first), Q(first), true);
            }

            /// <summary>Orc Keep is besieged and nothing else of ours is left.</summary>
            private void NoHoldingFit()
            {
                PartyRow camp = Enemy("camp", "Boromir", 2000, 141, 99, 0.3f);
                camp.Besieging = camp.TargetSettlement = "castle_two";
                camp.Doing = "BesiegeSettlement";
                _more = s =>
                {
                    foreach (string id in new[] { "castle_orc", "village_orc", "town_orc" }) s.SettlementById[id].Faction = "player_k";
                    s.SettlementById["castle_two"].BesiegedBy = "player_k";
                    s.SettlementById["castle_two"].Besieger = "p_camp";
                };
            }

            /// <summary>Nothing in Party AI Controls leads these lords any more, nor anything else: each goes on guard at the holding nearest to him, and one message names them all.</summary>
            private void RulersOrdersOver()
            {
                ToolOrder Of(PartyRow p) => new ToolOrder { Tool = "hold", Lord = p.Leader, LordName = p.Name, Party = p.Id, Realm = "orcs" };
                void Over(string what, Action more, Func<PartyRow[], List<ToolOrder>> who, params (string Lord, string At, string Place)[] want)
                {
                    Fresh();
                    PartyRow a = Ours("a", "Grishnakh", 700, 137, 106), b = Ours("b", "Lagduf", 700, 97, 100), c = Ours("c", "Radbug", 700, 131, 156), other = Ours("far", "Muzgash", 100, 60, 40);
                    more?.Invoke();
                    Look();
                    Calm(other, "hold");
                    Hours(1);
                    Told();
                    _nexts.Clear();
                    Runner.RulersOver(who(new[] { a, b, c }));
                    Hours(1);
                    List<string> told = Told().Where(t => new[] { "Grishnakh", "Lagduf", "Radbug" }.Any(t.Contains)).ToList();
                    string went = string.Join("; ", _nexts.Select(n => n.Key + ": " + Show(n.Value)));
                    // one without a party may be told to hold or nothing at all: the game hands over only lords who lead one
                    int counted = _nexts.Count(n => _parties.Any(p => p.Name == n.Key) || (string)n.Value["do"] != "hold");
                    Check(counted == want.Length && want.All(w => _nexts.Count(n => n.Key == w.Lord && (w.At == null ? (string)n.Value["do"] == "hold" : GuardAt(n.Value, w.At))) == 1), "orders.rulers-waiting: " + what + " (" + went + ")");
                    Check(want.Length == 0 ? told.Count == 0 : told.Count == 1 && want.All(w => told[0].Contains(w.Lord) && (w.Place == null || told[0].Contains(w.Place))), "orders.goes-on-guard: " + what + ": " + (want.Length == 0 ? "and nothing is said" : "one message names each lord" + (want.All(w => w.Place != null) ? " and where he goes" : "")) + " (" + string.Join(" / ", told) + ")");
                }
                (string, string, string) keep = ("Grishnakh", "castle_two", "Orc Keep"), castle = ("Lagduf", "castle_orc", "Orc Castle"), town = ("Radbug", "town_orc", "Orc Town");
                Over("the orders their ruler gave three lords are over, and nothing else leads them: each goes on guard at the holding nearest to him", null, p => p.Select(Of).ToList(), keep, castle, town);
                Over("the same for one lord alone", null, p => new List<ToolOrder> { Of(p[1]) }, castle);
                Over("no lord is left without an order", null, p => new List<ToolOrder>());
                Over("one of two lords has no party any more: the other goes on guard all the same", () => _parties.RemoveAll(p => p.Name == "Lagduf"), p => new List<ToolOrder> { Of(p[1]), Of(p[0]) }, keep);
                Over("no holding of ours is fit: each stays where he is", NoHoldingFit, p => new List<ToolOrder> { Of(p[0]), Of(p[2]) }, ("Grishnakh", null, null), ("Radbug", null, null));
            }

            /// <summary>His order ends while he is inside a castle under siege: out there is the camp, so he stays until the siege is over (orders.over-in-siege).</summary>
            private void OverInASiege()
            {
                int Inside(string end, JObject own, out PartyRow camp, out PartyRow me)
                {
                    Fresh();
                    me = Ours("me", "Grishnakh", 300, 140, 100);
                    me.InSettlement = "castle_two";
                    PartyRow c = camp = Enemy("camp", "Boromir", 6000, 141, 101, 0.3f);
                    c.Besieging = c.TargetSettlement = "castle_two";
                    c.Doing = "BesiegeSettlement";
                    _more = s => { if (c.Besieging != null) { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = c.Id; } };
                    Look();
                    int id = Order(me, "wait_a_little", null, null, Ends(end), own, ("caution", 0));
                    Hours(1);
                    Told();
                    return id;
                }
                void Lift(PartyRow camp) { camp.Besieging = camp.TargetSettlement = null; camp.Doing = "Hold"; camp.X = 400; }

                foreach (string end in new[] { "free", "fail" })
                {
                    int id = Inside(end, null, out PartyRow camp, out _);
                    _freed.Remove(id);
                    Hours(14);
                    string what = "his order " + (end == "free" ? "is carried out" : "fails") + " inside besieged Orc Keep";
                    List<string> told = ToldOf("Grishnakh");
                    Check(!_then.ContainsKey(id) && !_freed.ContainsKey(id) && Last(id) is Move m && m.Verb == "hold", "orders.over-in-siege: " + what + ": he stays there as long as the siege lasts (then " + Show(_then.TryGetValue(id, out JObject early) ? early : null) + (_freed.ContainsKey(id) ? "; handed over" : "") + "; " + Did(id) + ")");
                    Check(told.Count == 1, "orders.over-in-siege: " + what + ": the agent is told once (" + told.Count + ": " + string.Join(" / ", told) + ")");
                    Lift(camp);
                    Hours(1);
                    _then.TryGetValue(id, out JObject after);
                    List<string> more = ToldOf("Grishnakh");
                    Check(GuardAt(after, "castle_two") && !_freed.ContainsKey(id) && more.Count == 0, "orders.over-in-siege: " + what + ": in the first hour after the siege he goes on guard, and the agent isn't told again (then " + Show(after) + "; " + string.Join(" / ", more) + ")");
                }

                // his own next order starts as always when his order was carried out
                var next = new JObject { ["do"] = "garrison", ["at"] = "castle_two" };
                int goes = Inside("free", next, out _, out _);
                Hours(3);
                _then.TryGetValue(goes, out JObject begun);
                Check(JToken.DeepEquals(begun, next), "orders.next-order: his order is carried out inside besieged Orc Keep and names a next one: that starts, siege or not (then " + Show(begun) + ")");

                // the same after a save is loaded in the middle of the siege
                int kept = Inside("free", null, out PartyRow besieger, out _);
                Hours(5);
                JObject saved = Runner.Export(kept);
                saved = saved == null ? null : JObject.Parse(saved.ToString());
                Runner.Ended(kept, "test: the game was closed");
                bool carried = saved != null && Runner.Resume(saved, null) == null;
                Told();
                Hours(3);
                bool still = !_then.ContainsKey(kept);
                Lift(besieger);
                Hours(2);
                _then.TryGetValue(kept, out JObject guard);
                Check(carried && still && GuardAt(guard, "castle_two") && ToldOf("Grishnakh").Count == 0, "orders.over-in-siege: a save is loaded while he waits for the siege to end: he waits on, goes on guard after it, and the agent isn't told a second time (" + (carried ? "" : "he wasn't carried over; ") + (still ? "" : "he left too soon; ") + "then " + Show(guard) + ")");

                // one outside isn't held by it
                Fresh();
                PartyRow outside = Ours("me", "Grishnakh", 300, 122, 106);
                PartyRow there = Enemy("camp", "Boromir", 2000, 141, 101, 0.3f);
                there.Besieging = there.TargetSettlement = "castle_two";
                there.Doing = "BesiegeSettlement";
                _more = s => { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = "p_camp"; };
                Look();
                int free = Order(outside, "wait_a_little", null, null, Ends("free"), null, ("caution", 0));
                Hours(4);
                _then.TryGetValue(free, out JObject away);
                Check(GuardAt(away, "village_orc"), "orders.over-in-siege: a lord outside that castle isn't held by it: he goes on guard at once elsewhere (then " + Show(away) + ")");
            }

            /// <summary>One whose party is gone by then takes nobody's guard order with him.</summary>
            private void OutOfAnArmyWithoutHim()
            {
                Fresh();
                PartyRow a = Ours("a", "Grishnakh", 700, 137, 106), other = Ours("far", "Muzgash", 100, 60, 40);
                Look();
                Calm(other, "hold");
                Hours(1);
                _nexts.Clear();
                ToolOrder Of(string lord, string name, string party) => new ToolOrder { Tool = "join", Lord = lord, LordName = name, Party = party, Realm = "orcs", Target = "p_head" };
                Runner.OutOfArmy("Gorbag", new List<ToolOrder> { Of("lord_gone", "Lagduf", "p_gone"), Of(a.Leader, a.Name, a.Id) });
                Hours(1);
                Check(_nexts.Count(n => n.Key == "Grishnakh" && (string)n.Value["do"] == "defend" && (string)n.Value["at"] == "castle_two") == 1 && _nexts.All(n => n.Key == "Grishnakh" || (string)n.Value["do"] != "defend"),
                      "orders.goes-on-guard: an army breaks up, and one of its lords has no party any more: the other goes on guard all the same (" + string.Join("; ", _nexts.Select(n => n.Key + ": " + Show(n.Value))) + ")");
            }

            /// <summary>How much gold he may spend on food, and when he takes volunteers.</summary>
            private void PlainSums()
            {
                foreach (int gold in new[] { 0, 1, 2, 999, 1000, 5001, 1000000, int.MaxValue })
                {
                    int purse = OrderRules.FoodPurse(gold);
                    Check(purse == gold / 2, "orders.food: with " + gold + " gold he spends at most half of it on food (" + purse + ")");
                }
                Check(OrderRules.FoodPurse(-500) <= 0, "orders.food: and with debts nothing (" + OrderRules.FoodPurse(-500) + ")");

                // volunteers: his order recruits by itself or not, he guards with others or not, his move, the hours since he last took them in this place (none: he has just arrived), and how often
                double none = double.NaN;
                foreach (var (what, recruiting, group, verb, since, every, takes) in new (string, bool, bool, string, double, double, bool)[]
                {
                    ("he has just arrived", false, false, "hold", none, 6, true),
                    ("he has just arrived, on his rounds", false, false, "patrol", none, 6, true),
                    ("he took them a moment ago", false, false, "hold", 0, 6, false),
                    ("it is a little less than 6 hours since he took them", false, false, "hold", 5.9, 6, false),
                    ("it is 6 hours", false, false, "hold", 6, 6, true),
                    ("it is a day", false, false, "hold", 24, 6, true),
                    ("it is 6 hours, but every 12 is enough", false, false, "hold", 6, 12, false),
                    ("he shelters there and has just arrived", false, false, "enter", none, 6, true),
                    ("he shelters there and took them 3 hours ago", false, false, "enter", 3, 6, false),
                    ("he guards with others, who take turns", false, true, "hold", none, 6, false),
                    ("he guards with others, on his rounds, a day after he took them", false, true, "patrol", 24, 6, false),
                    ("he guards with others and shelters now: no turns inside", false, true, "enter", none, 6, true),
                    ("he guards with others, shelters, and took them 6 hours ago", false, true, "enter", 6, 6, true),
                    ("he guards with others, shelters, and took them 5 hours ago", false, true, "enter", 5, 6, false),
                    ("his order is to recruit, which has its own rules", true, false, "hold", none, 6, false),
                    ("his order is to recruit, and it is a day", true, false, "enter", 24, 6, false),
                    ("his order is to recruit, whatever else is so", true, true, "enter", none, 6, false),
                    ("he has just arrived and has no move yet", false, false, null, none, 6, true),
                    ("he guards with others and has no move yet", false, true, null, none, 6, false)
                })
                {
                    bool does = OrderRules.TakesVolunteers(recruiting, group, verb, since, every);
                    Check(does == takes, "orders.volunteers: " + what + ": he " + (takes ? "takes the volunteers" : "takes none") + " (" + (does ? "takes them" : "none") + ")");
                }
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
                // on his way to help
                Fresh();
                PartyRow me = Away(Ours("me", "Grishnakh", 700, 0, 0), 5, 270);
                Look();
                int id0 = Calm(me, "goto", "castle_two");
                Hours(1);
                BattleRow b = War(800, 900);
                Hours(2);
                bool rode = Helps(id0, b), kept = Again(id0);
                Hours(1);
                bool still = Helps(id0, b);
                Over(b);
                Hours(2);
                Check(rode && kept && still && Last(id0) is Move g && g.Verb == "goto", "contract, whom it holds for: a lord on his way to help is so after a save is loaded too, and goes on with his order after the fight (" + (rode ? "" : "he never set out; ") + (kept ? "" : "he wasn't carried on; ") + Did(id0) + ")");

                // in shelter: the six hours go on from when he went in
                Fresh();
                me = Ours("me", "Grishnakh", 1000, 140, 104);
                PartyRow foe = Enemy("a", "Theoden", 1700, 140, 112);
                Look();
                id0 = Order(me, "goto", "castle_orc");
                Hours(1);
                bool aside = Last(id0) is Move m && m.Verb == "enter";
                me.X = 140;
                me.Y = 100;
                me.InSettlement = "castle_two";
                Hours(3);
                kept = Again(id0);
                foe.Y = 400;
                Hours(1);
                still = !(Last(id0) is Move e && e.Verb == "goto");
                Hours(3);
                Check(aside && kept && still && Last(id0) is Move f && f.Verb == "goto", "contract, whom it holds for: a lord in shelter stays there after a save is loaded, and comes out when his six hours are over (" + (aside ? "" : "he wasn't in shelter; ") + (kept ? "" : "he wasn't carried on; ") + (still ? "" : "he came out too soon; ") + Did(id0) + ")");
            }

            // ---------- one answer about one fight ----------

            private double Ask(int id, string question, params object[] about) => Expr.Number(Runner.ScopeOf(id, Now())?.Call(question, about));

            /// <summary>What an order is told when it asks about a fight in the open, against the lord of 1,000 it was sent at, four hours off.</summary>
            private void OneAnswer()
            {
                void Weigh(string entry, string what, double ours, double theirs, Action about, bool band = false, double prey = 1000, params (string Name, double Value)[] settings)
                {
                    Fresh();
                    PartyRow me = Away(Ours("me", "Grishnakh", 1000, 0, 0), 4, 270);
                    if (band) { _more = BandsAbout; Band("prey", "Mirkwood Stalkers", prey, SiteX, SiteY); } else Enemy("prey", "Denethor", prey, SiteX, SiteY);
                    about();
                    Look();
                    int id = Calm(me, "engage", null, "p_prey", settings.Concat(new[] { ("give_up_odds", 10.0) }).ToArray());
                    Hours(2);
                    double side = Ask(id, "fight_side", "p_prey"), odds = Ask(id, "fight_odds", "p_prey");
                    Check(Math.Abs(side - ours) <= 1 && Math.Abs(odds - theirs / ours) <= 0.01, entry + ": 1,000 are sent at " + (band ? "a band" : "an enemy") + " of " + prey + ", and " + what + ": our side is " + ours + " and theirs " + theirs + ", odds " + N(theirs / ours) + " (now " + N(side) + " at odds " + N(odds) + ")");
                }
                Weigh("orders.our-side", "nobody else is about", 1000, 1000, () => { });
                foreach (string kind in new[] { "hold", "goto" })
                    Weigh("orders.our-side", "a lord of 700 three hours from that enemy would ride to help him (" + kind + ")", 1700, 1000, () => { PartyRow p = Away(Ours("fri", "Radbug", 700, 0, 0), 3, 200); Look(); Under(kind, p); });
                Weigh("orders.our-side", "a lord of 700 is sent at the same enemy", 1700, 1000, () => { PartyRow p = Away(Ours("fri", "Radbug", 700, 0, 0), 3, 200); Look(); Calm(p, "engage", null, "p_prey", ("give_up_odds", 10)); });
                Weigh("orders.our-side", "a lord of 700 without an order of ours goes at the same enemy, led by the game itself", 1700, 1000, () => { PartyRow p = Away(Ours("fri", "Radbug", 700, 0, 0), 3, 200); p.Doing = "EngageParty"; p.TargetParty = "p_prey"; });
                Weigh("orders.our-side", "a lord of 700 without an order of ours, led by the game, goes somewhere else", 1000, 1000, () => { PartyRow p = Away(Ours("fri", "Radbug", 700, 0, 0), 3, 200); p.Doing = "GoToPoint"; p.Tx = 60; p.Ty = 60; });
                Weigh("orders.our-side", "a lord of 700 is told to stay in Orc Town no matter what", 1000, 1000, () => { PartyRow p = Ours("fri", "Radbug", 700, 130, 160); p.InSettlement = "town_orc"; Look(); Calm(p, "garrison", "town_orc", null, ("stay_inside", 1)); });
                Weigh("orders.our-side", "a lord of 700 is two days off", 1000, 1000, () => { PartyRow p = Away(Ours("fri", "Radbug", 700, 0, 0), 48, 200); Look(); Under("hold", p); });
                Weigh("orders.helps-enough", "a lord of 700 would only be sent if he were needed, but we are over twice as strong", 1000, 400, () => { PartyRow p = Away(Ours("fri", "Radbug", 700, 0, 0), 3, 200); Look(); Under("hold", p); }, false, 400);
                Weigh("orders.helps-enough", "a lord of 700 on his way elsewhere would only be sent up to one and a half times", 1000, 600, () => { PartyRow p = Away(Ours("fri", "Radbug", 700, 0, 0), 3, 200); Look(); Under("goto", p); }, false, 600);
                Weigh("orders.helps-enough", "a lord of 700 with nothing pressing up to twice", 1700, 600, () => { PartyRow p = Away(Ours("fri", "Radbug", 700, 0, 0), 3, 200); Look(); Under("hold", p); }, false, 600);
                Weigh("contract, one place at a time", "a lord of 1,000 who would help him rides to a battle already being fought", 1000, 1000, () =>
                {
                    PartyRow p = Away(Ours("fri", "Radbug", 1000, 0, 0), 3, 200);
                    Look();
                    Under("hold", p);
                    War(500, 900, (float)p.X - 9, (float)p.Y, "2", "Gorgol", "Boromir");
                });
                foreach (bool nearer in new[] { true, false })
                    Weigh("contract, one place at a time", "a lord of 700 would help him or another of ours who attacks an enemy of 1,000, " + (nearer ? "farther" : "nearer") + " from him", nearer ? 1700 : 1000, 1000, () =>
                    {
                        PartyRow p = Away(Ours("fri", "Radbug", 700, 0, 0), 4, 180);
                        PartyRow other = Ours("two", "Ufthak", 1000, p.X - (nearer ? 32 : 18), SiteY), prey = Enemy("prey2", "Boromir", 1000, p.X - (nearer ? 20 : 6), SiteY);
                        Look();
                        Under("hold", p);
                        Calm(other, "engage", null, prey.Id, ("give_up_odds", 10));
                    }, false, 1000, ("join_hours", 3));   // so that the two enemies don't count beside each other
                Weigh("orders.their-side", "another enemy of 600 is five hours from him", 1000, 1600, () => Away(Enemy("near", "Theoden", 600, 0, 0), 5, 90));
                Weigh("orders.join-hours", "another enemy of 600 is twelve hours from him", 1000, 1000, () => Away(Enemy("near", "Theoden", 600, 0, 0), 12, 90));
                Weigh("orders.join-hours", "another enemy of 600 is twelve hours from him, with join_hours 16", 1000, 1600, () => Away(Enemy("near", "Theoden", 600, 0, 0), 12, 90), false, 1000, ("join_hours", 16));
                Weigh("orders.bandit-fight", "an enemy lord of 600 is three hours from it, who joins no band's fight", 1000, 700, () => Away(Enemy("near", "Theoden", 600, 0, 0), 3, 90), true, 700);
                Weigh("orders.their-side", "the enemy stands before Orc Town, for which he and another of 600 ten hours off are heading: that one is there before the fight is over", 1000, 1600, () =>
                {
                    PartyRow first = _parties.First(q => q.Id == "p_prey"), second = Away(Enemy("near", "Theoden", 600, 0, 0), 10, 60, 130, 160);
                    first.X = 131;
                    first.Y = 161;
                    PartyRow him = Away(_parties.First(q => q.Id == "p_me"), 4, 180, 131, 161);
                    foreach (PartyRow q in new[] { first, second }) { q.Doing = "BesiegeSettlement"; q.TargetSettlement = "town_orc"; q.Tx = 130; q.Ty = 160; }
                });
                Weigh("orders.bandit-fight", "a second band of 200 stands beside it", 1000, 900, () => Band("more", "More Stalkers", 200, SiteX + 1, SiteY + 1), true, 700);
            }
        }
    }
}
