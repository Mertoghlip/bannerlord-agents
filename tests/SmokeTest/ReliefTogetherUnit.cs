using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using BannerlordAgents;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit relief-together (ontology/units.yaml): which of our lords count each other when they go to a siege of ours together. Written from the unit's entries and its contract
        /// alone, without seeing the code built from them; each check begins with the id of the entry it tests. The orders run on a made-up world through Runner, with the game's thread
        /// replaced by catchers, and a check looks at what the lords do before it looks at a number.
        /// </summary>
        private static void ReliefTogetherUnitTests(string root)
        {
            var moveSink = Runner.MoveSink;
            var releaseSink = Runner.ReleaseSink;
            var thenSink = Runner.ThenSink;
            double danger = Library.DangerHours.Default;
            Library.DangerHours.Default = 3;   // as the orders run in the game
            try
            {
                Brain.Reset("smoketest-together", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "together_orcs"), "live", "all") }, null);
                Runner.Reset();
                new TogetherBench().Run();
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

        /// <summary>Sieges of Orc Castle with several of our lords about, each placed by the hours he needs to the camp; an hour at a time, and who sets out.</summary>
        private sealed class TogetherBench
        {
            private const string Castle = "castle_orc", Leader = "p_sieger", Second = "p_sieger2";
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly List<BattleRow> _battles = new List<BattleRow>();
            private double _hour = 170000;
            private int _id = 8800, _read;
            private float _garrison;
            private bool _besieged = true, _allies, _seen;
            private Action<Snapshot> _more;

            // ---------- the world ----------

            private static PartyRow Lord(string id, string name, string faction, float strength, float speed = 4) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = Math.Max(110, (int)(strength * 0.7f)), SizeLimit = 3000, Strength = strength, Speed = speed, FoodDays = 20,
                Doing = "Hold", Spottable = true, Gold = 5000
            };

            private static PartyRow Camped(PartyRow p, float x, float y, string place)
            {
                p.X = x;
                p.Y = y;
                p.Besieging = place;
                p.Doing = "BesiegeSettlement";
                p.TargetSettlement = place;
                return p;
            }

            private Snapshot Picture()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-together";
                // a town of ours for a guard to shelter in
                Add(s, new SettlementRow { Id = "town_orc", Name = "Orc Town", Kind = "town", Faction = "orcs", X = 130, Y = 150, Garrison = 300, GarrisonStrength = 400, Militia = 100, WallLevel = 1, MarketFood = 200 });
                s.SettlementById[Castle].GarrisonStrength = _garrison;
                if (_besieged) { s.SettlementById[Castle].BesiegedBy = "player_k"; s.SettlementById[Castle].Besieger = Leader; }
                if (_allies)
                {
                    s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" }, Allies = { "orcs" } };
                    s.Factions["orcs"].Allies.Add("dg");
                    s.Factions["player_k"].AtWar.Add("dg");
                    s.FactionNames["dg"] = "Dol Guldur";
                }
                _more?.Invoke(s);
                s.Battles.AddRange(_battles);
                return s;
            }

            private World Now() => Runner.WorldFor(Picture());

            /// <summary>A lord put where he needs so many hours to the camp by the march clock, in a direction of his own (degrees from the east).</summary>
            private PartyRow Away(PartyRow p, double hours, double bearing)
            {
                double dx = Math.Cos(bearing * Math.PI / 180), dy = Math.Sin(bearing * Math.PI / 180), near = 0, far = 12 * hours * Math.Max(1, p.Speed / 4);
                if (!_parties.Contains(p)) _parties.Add(p);
                _seen = false;
                for (int i = 0; i < 14; i++)
                {
                    double d = (near + far) / 2;
                    p.X = (float)(101 + dx * d);
                    p.Y = (float)(102 + dy * d);
                    if (Now().HoursTo(p, 101, 102) < hours) near = d; else far = d;
                }
                return p;
            }

            /// <summary>He walks to the camp by a long way round, so that he needs so many hours though he stands near.</summary>
            private void LongWay(PartyRow p, double hours)
            {
                p.Doing = "GoToPoint";
                p.Tx = 101;
                p.Ty = 102;
                double near = 0, far = 12 * hours;
                for (int i = 0; i < 14; i++)
                {
                    double d = (near + far) / 2;
                    p.Route = new[] { p.X, (float)(p.Y - d / 2), 101f, (float)(102 - d / 2) };
                    if (Now().HoursTo(p, 101, 102) < hours) near = d; else far = d;
                }
            }

            /// <summary>A new siege, long after the last one: a camp of two lords, and inside the garrison and, if any, Muzgash.</summary>
            private void Siege(float camp = 1013, float garrison = 0, float inside = 0)
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;   // always six in the morning, so that a way takes as long in every siege
                _garrison = garrison;
                _besieged = true;
                _allies = false;
                _more = null;
                _battles.Clear();
                _parties.Clear();
                _parties.Add(Camped(Lord("sieger", "Elladan", "player_k", camp - 393), 101, 102, Castle));
                _parties.Add(Camped(Lord("sieger2", "Elrohir", "player_k", 393), 101, 101, Castle));
                if (inside > 0) Inside(Lord("in", "Muzgash", "orcs", inside));
                Look();
                Told();
                _moves.Clear();
            }

            private PartyRow Inside(PartyRow p)
            {
                p.X = p.Y = 100;
                p.InSettlement = Castle;
                _parties.Add(p);
                return p;
            }

            private void Camp(float strength) => _parties[0].Strength = strength - 393;

            private void Look()
            {
                Diag.Hours = _hour;
                Brain.Decide(Picture());
                _seen = true;
            }

            private void Hours(int n) { for (; n > 0; n--) { _hour++; Look(); } }

            private static BattleRow Fight(double hour, PartyRow ours, PartyRow theirs)
            {
                BattleSideRow Side(PartyRow p, string faction) => new BattleSideRow { Leader = p.Id, Faction = faction, Healthy = p.Men, StartHealthy = p.Men, Power = 1f, Advantage = 1f, Morale = 60f, Parties = { p.Id } };
                ours.InBattle = theirs.InBattle = true;
                return new BattleRow
                {
                    Key = theirs.Id + "@" + hour.ToString("0.00", CultureInfo.InvariantCulture), Kind = "field", X = ours.X, Y = ours.Y, StartHours = hour,
                    Attackers = Side(theirs, "player_k"), Defenders = Side(ours, "orcs")
                };
            }

            // ---------- the orders ----------

            private int Order(PartyRow lord, string tool, string at = null, string target = null, ToolDef own = null, params (string Name, double Value)[] settings)
            {
                var o = new ToolOrder { Tool = tool, Def = own, Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = at, Target = target };
                if (tool == "defend") o.Places.AddRange(new[] { Castle, "village_orc" });
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                if (!_seen) Look();   // an order begins at once only for a lord the realm has seen where he stands
                Runner.Start(++_id, o);
                return _id;
            }

            private int Relieve(PartyRow lord, double strikeAt = 1, double? joinHours = null) =>
                joinHours == null ? Order(lord, "relieve", Castle, null, null, ("strike_at", strikeAt)) : Order(lord, "relieve", Castle, null, null, ("strike_at", strikeAt), ("join_hours", joinHours.Value));

            /// <summary>A guard of the place who asks so much that he never strikes here himself.</summary>
            private int Guard(PartyRow lord, double strikeBelow = 0.4) => Order(lord, "defend", Castle, null, null, ("strike_below", strikeBelow));

            /// <summary>An order an agent wrote itself: he waits, by the move given, and attacks the place's besieger once a condition holds.</summary>
            private static ToolDef OwnOrder(string waits, string attacksWhen)
            {
                ToolDef d = ToolDef.FromJson("{\"tool\": \"camp_breaker\", \"about\": \"waits, then breaks the siege\", \"takes\": {\"at\": \"own_fort: the besieged place\"}, \"start\": \"wait\", \"states\": {"
                                             + "\"wait\": {\"about\": \"waits\", \"do\": \"" + waits + "\", \"when\": [{\"if\": \"besieged(at) and " + attacksWhen + "\", \"go\": \"strike\"}]}, "
                                             + "\"strike\": {\"about\": \"attacks\", \"do\": \"engage besieger(at)\", \"when\": [{\"if\": \"not besieged(at)\", \"go\": \"over\"}]}, \"over\": {\"end\": \"hold\"}}}", "camp_breaker", "orcs");
                if (d.Problems.Count > 0) throw new InvalidOperationException("the test's own order: " + string.Join("; ", d.Problems));
                return d;
            }

            private bool Goes(int id) => _moves.Any(m => m.Key == id && AtCamp(m.Value));
            private static bool AtCamp(Move m) => m.Verb == "engage" && (m.Party == Leader || m.Party == Second);
            private static bool Runs(int id) => Runner.All().Any(t => t.Id == id && !t.Finished);
            private static ToolInstance Run(int id) => Runner.All().FirstOrDefault(t => t.Id == id);
            private string Did(params int[] ids) => string.Join("; ", ids.Select(id => (Run(id)?.Order.LordName ?? "?") + ": " + string.Join(", ", _moves.Where(m => m.Key == id).Select(m => m.Value.Verb + " " + (m.Value.Party ?? m.Value.Place)).DefaultIfEmpty("nothing"))));

            /// <summary>What the orders told the agent since the last look.</summary>
            private string Told()
            {
                Files.FlushAll();
                string all = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl"));
                string fresh = all.Length > _read ? all.Substring(_read) : "";
                _read = all.Length;
                return string.Join(" / ", fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(Newtonsoft.Json.Linq.JObject.Parse).Where(j => (string)j["kind"] == "tool").Select(j => (string)j["text"]));
            }

            // ---------- the three questions an order can ask ----------

            private double Ask(int id, string question, string about) => Expr.Number(Runner.ScopeOf(id, Now())?.Call(question, new object[] { about }));
            private double Side(int id, string of = Leader) => Ask(id, "fight_side", of);
            private double Relief(int id) => Ask(id, "relief_strength", Castle);
            private double Odds(int id, string of = Leader) => Ask(id, "fight_odds", of);
            private static bool Near(double a, double b, double give = 1) => Math.Abs(a - b) <= give;
            private static string N(double d) => double.IsNaN(d) ? "none" : Math.Round(d, 2).ToString(CultureInfo.InvariantCulture);
            private string Numbers(params int[] ids) => string.Join("; ", ids.Select(id => (Run(id)?.Order.LordName ?? "?") + " counts " + N(Side(id)) + " at odds " + N(Odds(id))));

            public void Run()
            {
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => { };
                Runner.ThenSink = (id, then) => { };
                Settings();
                Sent();
                OddsAsked();
                OnlyWhoGoes();
                SameBattle();
                TheirSide();
                OneBattle();
                OneClock();
                DefendersAskedOnce();
                OneReckoning();
                ManySieges();
                Elsewhere();
            }

            // ---------- the rules ----------

            private static SettingDef Setting(string field) => typeof(Library).GetField(field, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as SettingDef;

            /// <summary>The unit's three settings; read by name, so that these checks also build, and fail, on the code before the unit.</summary>
            private void Settings()
            {
                foreach (var (entry, field, name, value, max) in new[] { ("together.hours-behind", "HoursBehind", "hours_behind", 6.0, 12.0), ("relieve.enemy-hours", "EnemyHours", "enemy_hours", 8.0, 24.0), ("relieve.close-by", "CloseBy", "close_by", 5.0, 15.0) })
                {
                    SettingDef d = Setting(field);
                    Check(d != null && d.Name == name && d.Default == value && d.Min == 0 && d.Max == max, entry + ": Library." + field + ", called " + name + ", is " + N(value) + ", from 0 to " + N(max) + " (" + (d == null ? "there is none" : d.Name + " " + N(d.Default) + ", " + N(d.Min) + " to " + N(d.Max)) + ")");
                    List<string> offer = Library.All.Values.Where(o => o.Settings.ContainsKey(name)).Select(o => o.Name).ToList();
                    Check(d != null && offer.Count == 0, entry + ": and no order offers it as an option" + (offer.Count > 0 ? " (" + string.Join(", ", offer) + " do)" : ""));
                }
            }

            /// <summary>With a setting at another value, then back; when there is no such setting, the check that needs it fails and says so.</summary>
            private static void With(string field, double value, string what, Action then)
            {
                SettingDef d = Setting(field);
                if (d == null) { Check(false, what + " (there is no Library." + field + ")"); return; }
                double was = d.Default;
                d.Default = value;
                try { then(); }
                finally { d.Default = was; }
            }

            /// <summary>
            /// Grishnakh with 607 and a friend with 611 an hour behind him, against a camp of 1,013, nobody inside: together they are strong enough, alone neither is. So whether he sets
            /// out says whether he counted the friend, and setting out for a friend who doesn't come is the very fault these rules are for.
            /// </summary>
            private void Friend(string entry, string what, bool counts, Func<PartyRow, int> order, Action<PartyRow> first = null, Func<int, bool> really = null, double hours = 7)
            {
                Siege();
                PartyRow r = Away(Lord("rel", "Grishnakh", "orcs", 607), hours, 0), f = Away(Lord("fri", "Radbug", "orcs", 611), hours + 1, 50);
                first?.Invoke(f);
                Look();
                // the friend's order given before his, and after it
                foreach (bool friendFirst in new[] { true, false })
                {
                    foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                    int friend = friendFirst ? order(f) : 0, id = Relieve(r);
                    if (!friendFirst) friend = order(f);
                    Hours(3);
                    bool asMeant = really == null || really(friend);
                    Check(asMeant && Goes(id) == counts, entry + ": a friend " + what + (counts ? " counts: he sets out" : " doesn't count: he waits rather than set out alone") + " (the friend's order " + (friendFirst ? "first" : "second") + "; "
                                                         + (asMeant ? "" : "the friend isn't as this check means him to be; ") + Did(id, friend) + ")");
                    if (friendFirst) Check(Near(Side(id), counts ? 1218 : 607) && Near(Relief(id), counts ? 1218 : 607), entry + ": a friend " + what + ": our side is " + (counts ? "both lords' 1,218" : "his own 607") + " (fight_side " + N(Side(id)) + ", relief_strength " + N(Relief(id)) + ")");
                }
            }

            /// <summary>He leads an army, of his own party alone so far.</summary>
            private static void LeadsAnArmy(PartyRow p)
            {
                p.ArmyLeader = p.Id;
                p.ArmyMen = p.Men;
                p.ArmyParties = 1;
                p.ArmyStrength = p.Strength;
            }

            private void Sent()
            {
                Friend("together.sent", "sent at the camp's leader", true, f => Order(f, "engage", null, Leader), null, Goes);
                Friend("together.sent", "sent at the camp's other lord", true, f => Order(f, "engage", null, Second), null, Goes);
                Friend("together.sent", "told to follow him", true, f => Order(f, "follow", null, "p_rel"), null, Runs);
                Friend("together.sent", "told to join his army", true, f => Order(f, "join", null, "p_rel"), f => LeadsAnArmy(_parties.First(p => p.Id == "p_rel")), Runs);
                Friend("together.sent", "whom the game itself sends at the camp, with no order of ours,", false, f => 0, f =>
                {
                    f.Doing = "EngageParty";
                    f.TargetParty = Leader;
                    f.Tx = 101;
                    f.Ty = 102;
                });

                // a lord marching in his army is in the army's strength, and not once more by himself
                Siege();
                PartyRow head = Away(Lord("rel", "Grishnakh", "orcs", 407), 7, 0), member = Lord("fri", "Radbug", "orcs", 411);
                LeadsAnArmy(head);
                head.ArmyMen += member.Men;
                head.ArmyParties = 2;
                head.ArmyStrength = 818;
                member.X = head.X;
                member.Y = head.Y;
                member.ArmyLeader = head.Id;
                member.Attached = true;
                _parties.Add(member);
                Look();
                int army = Relieve(head, 0.7);
                Hours(1);
                Check(Goes(army) && Near(Side(army), 818), "together.sent: a lord marching in his army counts with it, once: 818 (" + Did(army) + "; " + Numbers(army) + ")");

                // one who already fights the camp is there now: another 4 hours away comes in beside him
                Siege();
                PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 607), 4, 0), b = Away(Lord("fri", "Radbug", "orcs", 611), 4, 50);
                int friend = Order(b, "engage", null, Leader);
                b.X = 101;
                b.Y = 102;
                b.InBattle = true;
                foreach (PartyRow c in _parties.Where(p => p.Besieging == Castle)) c.InBattle = true;
                BattleRow fight = Fight(_hour, b, _parties[0]);
                fight.Defenders.Parties.Add(Second);
                (fight.Attackers, fight.Defenders) = (fight.Defenders, fight.Attackers);   // he is the one who attacked
                _battles.Add(fight);
                Hours(1);
                int id = Relieve(a);
                Hours(1);
                Check(Goes(id) && Near(Side(id), 1218), "together.sent: a friend who is already fighting that camp counts, as there now: he sets out, with 1,218 (" + Did(id, friend) + "; " + Numbers(id) + ")");
            }

            private void OddsAsked()
            {
                Friend("together.odds-asked", "who sets out without asking, and would break off only at 1.5 times his side,", true, f => Order(f, "engage", null, Leader), null, Goes);
                Friend("together.odds-asked", "who sets out without asking, but breaks off unless they are at most half of his side,", false, f => Order(f, "engage", null, Leader, null, ("give_up_odds", 0.5)), null, i => Goes(i) && !Runs(i));
                Friend("together.odds-asked", "on an agent's own order that strikes at equal odds", true, f => Order(f, "camp_breaker", Castle, null, OwnOrder("hold", "fight_odds(besieger(at)) <= 1")), null, Goes);
                Friend("together.odds-asked", "on an agent's own order that wants double", false, f => Order(f, "camp_breaker", Castle, null, OwnOrder("hold", "fight_odds(besieger(at)) <= 0.5")), null, i => !Goes(i) && Runs(i));
                Friend("together.odds-asked", "on an agent's own order that asks by our side's number, 1.1 times the camp's,", true, f => Order(f, "camp_breaker", Castle, null, OwnOrder("hold", "relief_strength(at) >= siege_strength(at) * 1.1")), null, Goes);
                Friend("together.odds-asked", "on an agent's own order that asks for 1.4 times by the same numbers", false, f => Order(f, "camp_breaker", Castle, null, OwnOrder("hold", "relief_strength(at) >= siege_strength(at) * 1.4")), null, i => !Goes(i) && Runs(i));
                // he rides with one who stays
                Siege();
                PartyRow head = Away(Lord("head", "Shagrat", "orcs", 307), 7, 25), tail = Away(Lord("fri", "Radbug", "orcs", 511), 7, 50), me = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0);
                int strict = Relieve(head, 2), rides = Order(tail, "follow", null, "p_head"), id = Relieve(me);
                Hours(3);
                Check(!Goes(strict) && Runs(rides) && !Goes(id) && Near(Side(id), 607), "together.odds-asked: a friend who follows one who wants double goes only when that one does: neither counts, and he waits with his own 607 (" + Did(id, strict, rides) + "; " + Numbers(id) + ")");
            }

            private void OnlyWhoGoes()
            {
                // the entry's example: together 1.6 times the enemy; one asks for equal odds, one for double
                foreach (bool strictFirst in new[] { false, true })
                {
                    Siege(1000);
                    PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 800), 7, 0), b = Away(Lord("fri", "Radbug", "orcs", 800), 8, 50);
                    int strict = strictFirst ? Relieve(b, 2) : 0, easy = Relieve(a);
                    if (!strictFirst) strict = Relieve(b, 2);
                    Hours(4);
                    Check(!Goes(strict) && !Goes(easy), "together.only-who-goes: 800 asking for equal odds and 800 for double, against 1,000: the strict one waits, so the other, too weak without him, waits too (" + (strictFirst ? "the strict one's order first" : "his order first") + "; " + Did(easy, strict) + ")");
                    Check(Near(Side(easy), 800) && Near(Relief(easy), 800), "together.only-who-goes: and he counts only his own 800 (" + Numbers(easy) + ")");

                    Siege(1000);
                    a = Away(Lord("rel", "Grishnakh", "orcs", 1100), 7, 0);
                    b = Away(Lord("fri", "Radbug", "orcs", 500), 8, 50);
                    strict = strictFirst ? Relieve(b, 2) : 0;
                    easy = Relieve(a);
                    if (!strictFirst) strict = Relieve(b, 2);
                    Hours(4);
                    Check(!Goes(strict) && Goes(easy) && Near(Side(easy), 1100), "together.only-who-goes: with 1,100 he is strong enough without the strict one, and goes, counting 1,100 (" + Did(easy, strict) + "; " + Numbers(easy) + ")");
                    Check(Near(Side(strict), 1600), "together.only-who-goes: the strict one counts him, since he goes: 1,600, not yet double (" + Numbers(strict) + ")");
                    b.Strength = 950;
                    Hours(2);
                    Check(Goes(strict), "together.only-who-goes: once the two are 2,050 against 1,000, the strict one goes too (" + Did(strict) + ")");
                }

                // three: the strictest stays, and whether the others go hangs on what is left without him
                foreach (var (each, strikeAt, go, what) in new[] { (600f, new[] { 1.0, 1.0, 2.5 }, new[] { true, true, false }, "the two who ask for equal odds go without the one who wants 2.5 times"),
                                                                  (500f, new[] { 0.9, 1.5, 3.0 }, new[] { false, false, false }, "the third stays, so the second does, so the first does") })
                {
                    Siege(1000);
                    int[] ids = strikeAt.Select((at, i) => Relieve(Away(Lord("l" + i, new[] { "Grishnakh", "Radbug", "Shagrat" }[i], "orcs", each), 7 + i, 50 * i), at)).ToArray();
                    Hours(4);
                    Check(ids.Select(Goes).SequenceEqual(go), "together.only-who-goes: three lords of " + each + " against 1,000: " + what + " (" + Did(ids) + ")");
                }

                // without the strict one the defenders stay inside as well
                Siege(1000, 600, 300);
                PartyRow p = Away(Lord("rel", "Grishnakh", "orcs", 400), 7, 0), q = Away(Lord("fri", "Radbug", "orcs", 400), 8, 50);
                int two = Relieve(q, 2), one = Relieve(p);
                Hours(4);
                Check(!Goes(one) && !Goes(two) && Near(Side(one), 400), "together.only-who-goes: 400 and 400 outside, 900 inside, 1,000 in the camp, one asking for double the 1,000: he stays, so the defenders do, so the other does, with 400 (" + Did(one, two) + "; " + Numbers(one) + ")");

                // a guard riding at the camp asks for his odds again on the way, and turns back once they are gone
                Siege(480);
                PartyRow g = Away(Lord("fri", "Radbug", "orcs", 1000), 12, 50), r = Away(Lord("rel", "Grishnakh", "orcs", 500), 10, 0);
                int guard = Order(g, "defend", Castle, null, null, ("strike_below", 0.5));
                Hours(3);
                bool rode = Goes(guard);
                Camp(1300);
                _moves.Clear();
                one = Relieve(r);
                Hours(5);
                bool back = !AtCamp(Run(guard).Current);
                Check(rode && back && !Goes(one), "together.only-who-goes: a guard of 1,000 rides at the camp, but it grows to 1,300 and he wants double: he turns back, and 500 who ask for equal odds don't set out counting him ("
                                                  + (rode && back ? "" : "the guard isn't as this check means him to be; ") + Did(one, guard) + ")");
            }

            /// <summary>An enemy on his way to the place, there in so many hours.</summary>
            private PartyRow Marching(float strength, double due)
            {
                PartyRow p = Away(Lord("help", "Halbarad", "player_k", strength), due, 200);
                p.Doing = "BesiegeSettlement";
                p.TargetSettlement = Castle;
                p.Tx = 101;
                p.Ty = 102;
                return p;
            }

            /// <summary>Two lords, 607 and 611, strong enough together against the camp of 1,013 and too weak with another enemy of 809: whatever sets the two apart, both go or both stay.</summary>
            private void SameBattle()
            {
                foreach (bool secondFirst in new[] { false, true })
                {
                    void Pair(string what, double one, double two, double? joinOne, double? joinTwo, Action enemy, bool go)
                    {
                        Siege();
                        PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 607), one, 0), b = Away(Lord("fri", "Radbug", "orcs", 611), two, 50);
                        enemy();
                        Look();
                        int second = secondFirst ? Relieve(b, 1, joinTwo) : 0, first = Relieve(a, 1, joinOne);
                        if (!secondFirst) second = Relieve(b, 1, joinTwo);
                        Hours(4);
                        Check(Goes(first) == go && Goes(second) == go, "together.same-battle: " + what + (go ? ": both set out" : ": both stay") + " (" + (secondFirst ? "the second's order first" : "the first's order first") + "; " + Did(first, second) + "; " + Numbers(first, second) + ")");
                    }
                    Pair("an enemy of 809 stands a day away, and one order's join_hours is 48", 7, 8, 8, 48, () => Away(Lord("help", "Halbarad", "player_k", 809), 24, 200), true);
                    Pair("an enemy of 809 stands 6 hours away, and one order's join_hours is 0", 7, 8, 8, 0, () => Away(Lord("help", "Halbarad", "player_k", 809), 6, 200), false);
                    Pair("one is 4 hours away, one 7 and a half, and an enemy of 809 marches in, there in 16", 4, 7.5, null, null, () => Marching(809, 16), false);
                    Pair("one is 4 hours away, one 9, and an enemy of 809 marches in, there in 60", 4, 9, null, null, () => Marching(809, 60), true);
                    // no order's own join_hours decides which of our lords count
                    Pair("both most of a day away, side by side", 20, 20.5, null, null, () => { }, true);
                    Pair("both most of a day away, with join_hours 0", 20, 20.5, 0, 0, () => { }, true);
                }

                // both wait, too weak, until the camp shrinks: then both set out, and in the same hour
                Siege(1400);
                int one = Relieve(Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0)), two = Relieve(Away(Lord("fri", "Radbug", "orcs", 611), 8, 50));
                Hours(5);
                bool waited = !Goes(one) && !Goes(two);
                Camp(1013);
                Hours(1);
                Check(waited && Goes(one) && Goes(two), "together.same-battle: 607 and 611 wait while the camp has 1,400; the hour it has 1,013, both set out (" + (waited ? "" : "one didn't wait; ") + Did(one, two) + ")");

                // when both go, both see the same battle in numbers
                Siege();
                PartyRow c = Away(Lord("rel", "Grishnakh", "orcs", 907), 4, 0), d = Away(Lord("fri", "Radbug", "orcs", 911), 9, 50);
                Marching(211, 15);
                int here = Relieve(c), there = Relieve(d);
                Hours(1);
                Check(Goes(here) && Goes(there) && Near(Side(here), 1818) && Near(Side(there), 1818) && Near(Odds(here), 1224.0 / 1818, 0.01) && Near(Odds(there), 1224.0 / 1818, 0.01),
                      "together.same-battle: 907 and 911, 4 and 9 hours away, against 1,013 and 211 on their way: both go, and both weigh 1,818 against 1,224, 67% (" + Did(here, there) + "; " + Numbers(here, there) + ")");
            }

            /// <summary>Grishnakh alone with 1,207 against the camp's 1,013: he goes, unless another enemy of 809 counts.</summary>
            private void Enemy(string entry, string what, bool counts, Func<PartyRow> enemy, double? joinHours = null, double hours = 7, Action<PartyRow> him = null)
            {
                Siege();
                PartyRow r = Away(Lord("rel", "Grishnakh", "orcs", 1207), hours, 0);
                him?.Invoke(r);
                enemy();
                Look();
                int id = Relieve(r, 1, joinHours);
                Hours(1);
                Check(Goes(id) == !counts && Near(Odds(id) * Side(id), counts ? 1822 : 1013, 4), entry + ": another enemy of 809 " + what + (counts ? " counts: he waits" : " doesn't count: he sets out") + " (" + Did(id) + "; " + Numbers(id) + ")");
            }

            private void TheirSide()
            {
                PartyRow Standing(double hours) => Away(Lord("help", "Halbarad", "player_k", 809), hours, 200);
                // within the set hours of the camp, whatever he is doing and whatever the order's own join_hours
                Enemy("relieve.their-side", "standing 6 hours from the camp", true, () => Standing(6));
                Enemy("relieve.their-side", "standing 11 hours from the camp", false, () => Standing(11));
                Enemy("relieve.their-side", "6 hours from the camp and walking away from it", true, () => { PartyRow p = Standing(6); p.Doing = "GoToPoint"; p.Tx = p.X - 60; p.Ty = p.Y - 20; return p; });
                Enemy("relieve.enemy-hours", "standing 6 hours from the camp, with join_hours 0,", true, () => Standing(6), 0);
                Enemy("relieve.enemy-hours", "standing 11 hours from the camp, with join_hours 48,", false, () => Standing(11), 48);
                With("EnemyHours", 14, "relieve.enemy-hours: set to 14, an enemy standing 11 hours from the camp counts", () => Enemy("relieve.enemy-hours", "standing 11 hours from the camp, with the setting at 14,", true, () => Standing(11)));
                With("EnemyHours", 4, "relieve.enemy-hours: set to 4, an enemy standing 6 hours from the camp doesn't count", () => Enemy("relieve.enemy-hours", "standing 6 hours from the camp, with the setting at 4,", false, () => Standing(6)));
                // on his way to the place: by the battle's middle or its end
                Enemy("relieve.their-side", "marching on the place, there in 12 hours, while the battle lasts,", true, () => Marching(809, 12));
                Enemy("relieve.their-side", "marching on the place, there in 60 hours, long after the battle,", false, () => Marching(809, 60));
                // already close to the place: told apart from the set hours by setting those to nothing
                PartyRow Beside(float units) { PartyRow p = Lord("help", "Halbarad", "player_k", 809); p.X = 100 - units; p.Y = 100; _parties.Add(p); return p; }
                With("EnemyHours", 0, "relieve.close-by: an enemy standing 4 units from the place counts, and one 10 units from it doesn't", () =>
                {
                    Enemy("relieve.close-by", "standing 4 units from the place, with enemy_hours 0,", true, () => Beside(4));
                    Enemy("relieve.close-by", "standing 10 units from the place, with enemy_hours 0,", false, () => Beside(10));
                    With("CloseBy", 13, "relieve.close-by: set to 13", () => Enemy("relieve.close-by", "standing 10 units from the place, with close_by 13 and enemy_hours 0,", true, () => Beside(10)));
                });
            }

            /// <summary>The battle begins when the last of them is there: 400 four hours away and 413 nine, 907 inside, 1,013 in the camp. With the defenders they are 1,720.</summary>
            private void OneBattle()
            {
                void Two(string what, Action enemy, bool go, double side, double theirs)
                {
                    Siege(1013, 600, 307);
                    PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 400), 4, 0), b = Away(Lord("fri", "Radbug", "orcs", 413), 9, 50);
                    enemy();
                    Look();
                    int one = Relieve(a), two = Relieve(b);
                    Hours(2);
                    Check(Goes(one) == go && Goes(two) == go && (!go || (Near(Side(one), side) && Near(Side(two), side) && Near(Odds(one), theirs / side, 0.01) && Near(Odds(two), theirs / side, 0.01))),
                          "together.one-battle: 400 four hours away and 413 nine, 907 inside, a camp of 1,013" + what + " (" + Did(one, two) + "; " + Numbers(one, two) + ")");
                }
                Two(": the defenders come out, and both strike with 1,720", () => { }, true, 1720, 1013);
                Two(", and an enemy of 211 who is there in 6 hours, between the two: with him 1,720 aren't 1.5 times the enemies there, so the defenders stay in and both wait", () => Marching(211, 6), false, 0, 0);
                Two(", and an enemy of 211 who is there in 13 hours, after the battle has begun: the defenders come out, and both strike with 1,720 against 1,224", () => Marching(211, 13), true, 1720, 1224);
            }

            private void OneClock()
            {
                // each at his own pace: this friend stands more than twice as far away, rides twice as fast and gets there in the same hour
                Siege();
                PartyRow r = Away(Lord("rel", "Grishnakh", "orcs", 607), 20, 0), f = Away(Lord("fri", "Radbug", "orcs", 611, 8), 20, 50);
                int friend = Relieve(f), id = Relieve(r);
                Hours(1);
                Check(Goes(friend) && Goes(id) && Near(Side(id), 1218), "together.one-clock: a friend twice as far away, at twice his pace, gets there with him and counts (" + Did(id, friend) + "; " + Numbers(id) + ")");
                // by the way he would really take: near as the crow flies, a day by the way he walks, so a friend who needs a day gets there with him
                Siege();
                r = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0);
                f = Away(Lord("fri", "Radbug", "orcs", 611), 25, 50);
                LongWay(r, 25);
                friend = Relieve(f);
                id = Relieve(r);
                Hours(1);
                Check(Goes(friend) && Goes(id) && Near(Side(id), 1218), "together.one-clock: 7 hours away in a straight line but 25 by the way he walks, he gets there with a friend who needs 25, and both count (" + Did(id, friend) + "; " + Numbers(id) + ")");
                // the enemy by the same clock
                Enemy("together.one-clock", "marching on the place, there in 19 hours, before he is there himself in 25 by the way he walks,", true, () => Marching(809, 19), null, 7, p => LongWay(p, 25));
                Enemy("together.one-clock", "marching on the place, there in 80 hours, when he is there in 25 by the way he walks,", false, () => Marching(809, 80), null, 7, p => LongWay(p, 25));
                Enemy("together.one-clock", "6 hours from the camp in a straight line, but 40 by the way he walks,", false, () => { PartyRow p = Away(Lord("help", "Halbarad", "player_k", 809), 6, 200); LongWay(p, 40); return p; });
                Enemy("together.one-clock", "as near as he is, but at a third of his pace,", false, () => { PartyRow p = Lord("help", "Halbarad", "player_k", 809, 1.33f); p.X = 80; p.Y = 102; _parties.Add(p); return p; });
            }

            private void DefendersAskedOnce()
            {
                // the entry's example, in its own numbers
                foreach (bool other in new[] { false, true })
                {
                    Siege(1000, 600, 300);
                    PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 400), 7, 0), b = Away(Lord("fri", "Radbug", "orcs", 400), 8, 50);
                    int one = Relieve(other ? b : a), two = Relieve(other ? a : b);
                    string told = Told();
                    Hours(1);
                    Check(Goes(one) && Goes(two), "together.defenders-asked-once: 400 and 400 outside, 900 inside, 1,000 in the camp: both strike (" + Did(one, two) + ")");
                    Check(Near(Side(one), 1700) && Near(Side(two), 1700) && Near(Relief(one), 1700), "together.defenders-asked-once: and our side is 1,700 (" + Numbers(one, two) + ")");
                    Check(ReliefBench.Has(told + Told(), 1700), "together.one-reckoning: and 1,700 is what the agent is told (" + told + ")");
                }
                // three who only together bring the defenders out, and two who don't
                Siege(1000, 600, 300);
                int[] three = Enumerable.Range(0, 3).Select(i => Relieve(Away(Lord("l" + i, new[] { "Grishnakh", "Radbug", "Shagrat" }[i], "orcs", 250), 7 + i, 50 * i))).ToArray();
                bool pair = Goes(three[0]) || Goes(three[1]);
                Hours(1);
                Check(!pair && three.All(Goes) && three.All(i => Near(Side(i), 1650)), "together.defenders-asked-once: 250 three times and 900 inside against 1,000: 1,650, so all three strike, as no two of them would (" + Did(three) + "; " + Numbers(three) + ")");
                // more than 1.5 times, not less: 290 + 290 + 900 is 1,480
                Siege(1000, 600, 300);
                int x = Relieve(Away(Lord("rel", "Grishnakh", "orcs", 290), 7, 0)), y = Relieve(Away(Lord("fri", "Radbug", "orcs", 290), 8, 50));
                Hours(2);
                Check(!Goes(x) && !Goes(y), "game.defenders-come-out: 290 and 290 outside and 900 inside are not 1.5 times 1,000: the defenders stay in and both wait (" + Did(x, y) + ")");

                // a lord inside who has the order too is one of the defenders, once
                Siege(1013, 600);
                PartyRow within = Inside(Lord("in", "Muzgash", "orcs", 307));
                Look();
                int inside = Relieve(within), outside = Relieve(Away(Lord("rel", "Grishnakh", "orcs", 713), 5, 0));
                Hours(1);
                Check(Goes(outside) && Near(Side(outside), 1620), "together.defenders-asked-once: a lord of 307 inside who was ordered to relieve the place counts once: 713, 600 and 307 are 1,620 (" + Did(outside, inside) + "; " + Numbers(outside) + ")");

                // allied lords: inside they count and come out, outside never
                void Ally(string what, Func<PartyRow> ally, float own, float inside, bool goes, double side)
                {
                    Siege(1013, 600, inside);
                    _allies = true;
                    ally();
                    PartyRow him = Away(Lord("rel", "Grishnakh", "orcs", own), 7, 0);
                    Look();
                    int id = Relieve(him);
                    Hours(2);
                    Check(Goes(id) == goes && Near(Side(id), side) && Near(Relief(id), side), "game.defenders-come-out: " + what + " (" + Did(id) + "; " + Numbers(id) + ")");
                }
                PartyRow Outside() { PartyRow p = Lord("ally", "Khamul", "dg", 411); p.X = 103; p.Y = 101; p.Doing = "DefendSettlement"; p.TargetSettlement = Castle; _parties.Add(p); return p; }
                Ally("713 outside, a garrison of 600 and an ally's 307 inside: together 1.5 times 1,013, so all come out and he strikes with 1,620", () => Inside(Lord("ally", "Khamul", "dg", 307)), 713, 0, true, 1620);
                Ally("413 outside, 907 inside and an ally's 411 beside a camp of 1,013: the ally doesn't bring the defenders out, so he waits with his 413", Outside, 413, 307, false, 413);
                Ally("713 outside, 907 inside and an ally's 411 beside a camp of 1,013: he strikes with 1,620, the ally not in it", Outside, 713, 307, true, 1620);

                // every enemy at the camp, besieging or not
                foreach (var (hx, hy, beside) in new[] { (103f, 103f, true), (101f, 90f, false) })
                {
                    Siege(1013, 600, 307);
                    PartyRow help = Lord("help", "Halbarad", "player_k", 211);
                    help.X = hx;
                    help.Y = hy;
                    help.Speed = beside ? 4 : 0.3f;   // so slow that he isn't at the camp before the battle is over
                    _parties.Add(help);
                    PartyRow him = Away(Lord("rel", "Grishnakh", "orcs", 713), 7, 0);
                    Look();
                    int alone = Relieve(him);
                    Hours(2);
                    Check(Goes(alone) == !beside && Near(Side(alone), beside ? 713 : 1620), "game.at-the-camp: 713 outside, 907 inside, a camp of 1,013 and another enemy of 211 " + (beside ? "2 units from its leader: 1,620 aren't 1.5 times the 1,224 there, so the defenders stay in and he waits"
                                                                                               : "12 units from its leader, too slow to get there: the defenders come out and he strikes with 1,620") + " (" + Did(alone) + "; " + Numbers(alone) + ")");
                }
            }

            private void OneReckoning()
            {
                // whoever asks, and about whichever party of the camp: one number
                Siege(1013, 600, 307);
                var ids = new List<int>
                {
                    Relieve(Away(Lord("rel", "Grishnakh", "orcs", 413), 7, 0)), Relieve(Away(Lord("fri", "Radbug", "orcs", 411), 8, 40)), Order(Away(Lord("eng", "Shagrat", "orcs", 211), 9, 80), "engage", null, Second),
                    Order(Away(Lord("own", "Lagduf", "orcs", 223), 8, 120), "camp_breaker", Castle, null, OwnOrder("hold", "fight_odds(besieger(at)) <= 1"))
                };
                Hours(1);
                Check(ids.All(i => Goes(i) && Near(Side(i), 2165) && Near(Side(i, Second), 2165) && Near(Relief(i), 2165)),
                      "together.one-reckoning: four lords on three kinds of order and 907 inside: each counts 2,165, by relief_strength and by fight_side of either lord of the camp (" + string.Join("; ", ids.Select(i => N(Side(i)) + ", " + N(Side(i, Second)) + ", " + N(Relief(i)))) + ")");
                Check(ids.All(i => Near(Odds(i) * Side(i), 1013, 3) && Near(Odds(i, Second) * Side(i, Second), 1013, 3)),
                      "together.one-reckoning: and the odds are the camp's 1,013 against that same side (" + string.Join("; ", ids.Select(i => N(Odds(i)) + " and " + N(Odds(i, Second)))) + ")");

                // too weak: what he is told is what he waits on
                Siege(1013);
                int weak = Relieve(Away(Lord("rel", "Grishnakh", "orcs", 413), 7, 0));
                int near = Guard(Away(Lord("fri", "Radbug", "orcs", 811), 7, 3));
                Told();
                Runner.Ended(weak, "test over");
                _moves.Clear();
                Hours(1);
                weak = Relieve(_parties.First(p => p.Id == "p_rel"));
                string told = Told();
                Check(!Goes(weak) && Near(Side(weak), 413) && Near(Relief(weak), 413) && ReliefBench.Has(told, 413) && !ReliefBench.Has(told, 1224),
                      "together.one-reckoning: too weak beside a guard of 811: he waits on 413, and 413 is the strength the agent is told (" + told + "; " + Numbers(weak) + ")");

                // a guard who doesn't ride says why, with the side he weighed
                Siege(1013);
                PartyRow g = Away(Lord("rel", "Grishnakh", "orcs", 613), 7, 0);
                Away(Lord("fri", "Radbug", "orcs", 811), 7, 3);
                near = Guard(_parties.First(p => p.Id == "p_fri"));
                Told();
                int guard = Guard(g);
                double side = Side(guard), odds = Odds(guard);
                Hours(2);
                told = string.Join(" / ", Told().Split(new[] { " / " }, StringSplitOptions.None).Where(t => t.Contains("Grishnakh")));
                Check(!Goes(guard) && Near(side, 613) && ReliefBench.Has(told, 613) && !ReliefBench.Has(told, 1424) && ReliefBench.Share(told, odds),
                      "together.one-reckoning: a guard too weak to break the siege beside another guard: he weighs his own 613, and the agent is told 613 and their share of it, not 1,424 (weighed " + N(side) + " at " + N(odds) + "; " + told + ")");
            }

            // ---------- many sieges ----------

            private sealed class Come { public string Name, Kind; public float Strength; public double StrikeAt, Hours; public bool Can; public int Id; }

            /// <summary>
            /// Who sets out, worked out from the entries: begin with everyone who could come, and take out whoever isn't strong enough with the others who come in time and with the
            /// defenders, asked for all of them once; again, until nobody is taken out. Null when a number is too close to call. All of them are there within three hours of each other.
            /// </summary>
            private static HashSet<Come> WhoSetsOut(List<Come> lords, double camp, double inside)
            {
                var set = new HashSet<Come>(lords.Where(l => l.Can));
                for (bool again = true; again;)
                {
                    again = false;
                    foreach (Come l in set.ToList())
                    {
                        double ours = set.Sum(o => o.Strength);
                        if (Math.Abs(ours + inside - 1.5 * camp) < 0.04 * camp) return null;
                        if (inside > 0 && ours + inside > 1.5 * camp) ours += inside;
                        if (Math.Abs(ours / camp - l.StrikeAt) < 0.04) return null;
                        if (ours / camp < l.StrikeAt) { set.Remove(l); again = true; }
                    }
                }
                return set;
            }

            private void ManySieges()
            {
                var dice = new Random(1206);
                string[] names = { "Grishnakh", "Radbug", "Shagrat", "Lagduf" };
                double[] asks = { 0.6, 0.8, 1, 1, 1, 1.25, 1.5, 2, 3 };
                const int All = 120;
                int done = 0, some = 0, none = 0, all = 0, alone = 0, left = 0;
                string firstAlone = null, firstLeft = null;
                for (int tries = 0; done < All && tries < 20000; tries++)
                {
                    float garrison = dice.Next(3) == 0 ? 0 : 200 + 50 * dice.Next(17);
                    var lords = new List<Come>();
                    for (int i = 0, n = 2 + dice.Next(3); i < n; i++)
                    {
                        string kind = new[] { "relieve", "relieve", "relieve", "relieve", "engage", "own", "guard" }[dice.Next(7)];
                        lords.Add(new Come { Name = names[i], Kind = kind, Strength = 150 + 25 * dice.Next(33), StrikeAt = kind == "own" ? 1 : kind == "engage" ? 1 / 1.5 : asks[dice.Next(asks.Length)], Hours = 7 + 0.75 * i, Can = kind != "guard" });
                    }
                    HashSet<Come> go = WhoSetsOut(lords, 1013, garrison);
                    if (go == null) continue;
                    // the sieges that tell the rules apart: a third where some go and some stay, a third where nobody goes though many are there, a third where all who can go do
                    string sort = go.Count == 0 ? "none" : lords.Any(l => l.Can && !go.Contains(l)) ? "some" : "all";
                    if (sort == "none" && (none >= All / 3 || lords.Sum(l => l.Strength) + garrison < 1013)) continue;
                    if ((sort == "some" && some >= All / 3) || (sort == "all" && (all >= All / 3 || go.Count < 2))) continue;
                    if (sort == "none") none++; else if (sort == "some") some++; else all++;
                    done++;

                    Siege(1013, garrison);
                    for (int i = 0; i < lords.Count; i++) Away(Lord("l" + i, names[i], "orcs", lords[i].Strength), lords[i].Hours, 50 * i);
                    Look();
                    foreach (int i in Enumerable.Range(0, lords.Count).OrderBy(x => dice.Next()))
                    {
                        Come l = lords[i];
                        PartyRow p = _parties.First(x => x.Id == "p_l" + i);
                        l.Id = l.Kind == "guard" ? Guard(p, 0.1) : l.Kind == "engage" ? Order(p, "engage", null, dice.Next(2) == 0 ? Leader : Second)
                             : l.Kind == "own" ? Order(p, "camp_breaker", Castle, null, OwnOrder("hold", "fight_odds(besieger(at)) <= 1")) : Relieve(p, l.StrikeAt);
                    }
                    Hours(2);
                    string Say() => string.Join(", ", lords.Select(l => l.Name + " " + l.Strength + " (" + l.Kind + (l.Kind == "relieve" ? " at " + N(l.StrikeAt) + " times" : "") + ") " + (go.Contains(l) ? "should go" : "should stay") + (Goes(l.Id) ? ", goes" : ", stays"))) + "; garrison " + garrison;
                    // one sent with engage sets out whatever the odds, and breaks off after an hour: that is his own order's doing, but nobody may have counted on him
                    if (lords.Any(l => !go.Contains(l) && l.Kind != "engage" && Goes(l.Id))) { alone++; firstAlone = firstAlone ?? Say(); }
                    if (lords.Any(l => go.Contains(l) && !Goes(l.Id))) { left++; firstLeft = firstLeft ?? Say(); }
                }
                Check(done == All && alone == 0, "together.only-who-goes: in " + done + " made-up sieges with two to four lords nobody sets out who isn't strong enough with those who come (" + (alone == 0 ? "none" : alone + " sieges with one; the first: " + firstAlone) + ")");
                Check(done == All && left == 0, "together.same-battle: in the same sieges everybody who is strong enough with those who come sets out within two hours (" + (left == 0 ? "all" : left + " sieges where one stays; the first: " + firstLeft) + ")");
            }

            /// <summary>Everywhere but at the siege of a castle or town of ours, the same three questions have the answers they had before the unit (its contract, Where it holds).</summary>
            private void Elsewhere()
            {
                void Same(string what, int id, string foe, double side, double odds, string holding = null)
                {
                    double relief = holding == null ? double.NaN : Ask(id, "relief_strength", holding);
                    Check(Near(Side(id, foe), side) && Near(Odds(id, foe), odds, 0.005) && (holding == null || Near(relief, side)), "contract, everywhere else as before: " + what + ": " + N(side) + " at odds " + N(odds)
                          + " (now " + N(Side(id, foe)) + " at " + N(Odds(id, foe)) + (holding == null ? "" : ", relief_strength " + N(relief)) + ")");
                }
                // in the open field, at an enemy with another near him, and three lords sent at him 5, 11 and 40 hours away
                foreach (var (join, side, odds) in new[] { (0.0, 607.0, 1.494), (8.0, 1218.0, 0.918), (48.0, 1831.0, 0.611) })
                {
                    Siege();
                    _besieged = false;
                    _parties.Clear();
                    PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 607), 5, 0), b = Away(Lord("fri", "Radbug", "orcs", 611), 11, 50), c = Away(Lord("third", "Shagrat", "orcs", 613), 40, 100);
                    PartyRow foe = Lord("foe", "Theoden", "player_k", 907);
                    foe.X = 101;
                    foe.Y = 102;
                    _parties.Add(foe);
                    Away(Lord("help", "Halbarad", "player_k", 211), 6, 200);
                    Look();
                    int[] ids = new[] { b, c, a }.Select(p => Order(p, "engage", null, "p_foe", null, ("join_hours", join))).ToArray();
                    Same("a fight in the field with join_hours " + join, ids[2], "p_foe", side, odds);
                }
                // an ally's castle under siege
                Siege();
                _besieged = false;
                _allies = true;
                _more = s =>
                {
                    Add(s, new SettlementRow { Id = "castle_dg", Name = "Ally's Castle", Kind = "castle", Faction = "dg", X = 100, Y = 101, Garrison = 300, GarrisonStrength = 600, Militia = 50, WallLevel = 1, BesiegedBy = "player_k", Besieger = Leader });
                };
                foreach (PartyRow p in _parties) p.Besieging = p.TargetSettlement = "castle_dg";
                PartyRow d = Away(Lord("rel", "Grishnakh", "orcs", 607), 5, 0), e = Away(Lord("fri", "Radbug", "orcs", 611), 6, 50);
                Look();
                int other = Order(e, "engage", null, Leader), id = Order(d, "engage", null, Leader);
                Same("the siege of an ally's castle", id, Leader, 1218, 0.832);
                // a siege of our own: the camp is ours, and a relief is on its way
                Siege();
                _besieged = false;
                _parties.Clear();
                _parties.Add(Camped(Lord("rel", "Grishnakh", "orcs", 1607), 170, 102, "castle_men"));
                _parties.Add(Camped(Lord("fri", "Radbug", "orcs", 611), 171, 102, "castle_men"));
                PartyRow due = Lord("help", "Halbarad", "player_k", 2011);
                due.X = 190;
                due.Y = 110;
                due.Doing = "DefendSettlement";
                due.TargetSettlement = "castle_men";
                _parties.Add(due);
                _more = s => { s.SettlementById["castle_men"].BesiegedBy = "orcs"; s.SettlementById["castle_men"].Besieger = "p_rel"; s.SettlementById["castle_men"].GarrisonStrength = 900; };
                Look();
                id = Order(_parties[0], "besiege", "castle_men");
                Same("our own siege of an enemy's castle", id, "castle_men", 2218, 0.907);
                // at the siege of a place of ours, but at an enemy who isn't of its camp
                Siege(1013, 600, 307);
                PartyRow f = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0), g = Away(Lord("fri", "Radbug", "orcs", 611), 8, 50);
                PartyRow stray = Lord("help", "Halbarad", "player_k", 511);
                stray.X = 130;
                stray.Y = 90;
                _parties.Add(stray);
                Look();
                Relieve(g, 4);
                id = Order(f, "engage", null, "p_help");
                Same("an enemy near our besieged castle who isn't of the camp", id, "p_help", 607, 0.842);
            }
        }
    }
}
