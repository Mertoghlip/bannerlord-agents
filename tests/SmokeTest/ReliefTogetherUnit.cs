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
            private readonly Dictionary<int, double> _setOut = new Dictionary<int, double>();
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly List<BattleRow> _battles = new List<BattleRow>();
            private double _hour = 170000;
            private int _id = 8800, _read;
            private float _garrison;
            private bool _besieged = true, _allies, _seen;
            private bool? _storm;      // the camp is storming the place, or has just stopped; null: nobody has thought of a storm
            private bool? _human;      // the camp's leader is the human player's party, and the human plays it himself or lets the game play it; null: it is some other lord's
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
                if (_storm != null) s.Sieges.Add(new SiegeRow { Settlement = Castle, Besieger = Leader, BesiegerFaction = "player_k", StartHours = _hour - 30, Prep = 1f, PrepRate = 0.05f, WallLevel = 1, Advantage = 2f, Defenders = 450, Attackers = 1500, Storming = _storm.Value });
                if (_human != null) { s.PlayerParty = Leader; s.HumanPlays = _human.Value; }
                if (_allies)
                {
                    s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" }, Allies = { "orcs" } };
                    s.Factions["orcs"].Allies.Add("dg");
                    s.Factions["player_k"].AtWar.Add("dg");
                    s.FactionNames["dg"] = "Dol Guldur";
                }
                _more?.Invoke(s);
                foreach (BattleRow b in _battles) b.StartHours = _hour;   // always just begun: nobody falls in it here, and an old one without losses would seem to last for days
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
                _storm = _human = null;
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
                if (tool == "defend") o.Places.AddRange(at == Castle ? new[] { Castle, "village_orc" } : new[] { at });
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

            /// <summary>All of them set out, and nobody more than an hour before another.</summary>
            private bool Together(params int[] ids) => ids.All(_setOut.ContainsKey) && ids.Max(i => _setOut[i]) - ids.Min(i => _setOut[i]) <= 1.001;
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
                Runner.MoveSink = (id, m) =>
                {
                    _moves.Add(new KeyValuePair<int, Move>(id, m));
                    if (AtCamp(m) && !_setOut.ContainsKey(id)) _setOut[id] = _hour;
                };
                Runner.ReleaseSink = (id, why) => { };
                Runner.ThenSink = (id, then) => { };
                Settings();
                Sent();
                WhoComes();
                Guards();
                Storms();
                StormWithDefenders();
                GuardInAStorm();
                SiegeBegins();
                HeldThatVeryHour();
                OneAnswer();
                OddsAsked();
                OnlyWhoGoes();
                SameBattle();
                TheirSide();
                OneBattle();
                WithoutTheLate();
                InTime();
                OneClock();
                DefendersAskedOnce();
                OneReckoning();
                ManySieges();
                Elsewhere();
                LedByTheHuman();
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

                FightAtTheCamp();
            }

            /// <summary>
            /// One of ours fights the camp's leader and its second lord. The fewer men the weaker side has, the sooner it is over: he, or the camp when he is to win, gets so many that by the
            /// module's own battle clock it should still last so many hours. The strengths stay as they are. False when it can't be had.
            /// </summary>
            private bool AtTheCamp(PartyRow p, double hours, bool wins = false)
            {
                p.X = 101;
                p.Y = 102;
                if (wins) p.Men = (int)p.Strength;
                BattleRow fight = Fight(_hour, p, _parties[0]);
                (fight.Attackers, fight.Defenders) = (fight.Defenders, fight.Attackers);   // he is the one who attacked, and the whole camp defends
                fight.Defenders.Parties.Add(Second);
                List<PartyRow> camp = _parties.Where(c => c.Besieging == Castle).ToList();
                foreach (PartyRow c in camp) c.InBattle = true;
                _battles.Add(fight);
                void Men(int n)
                {
                    if (wins) { camp[0].Men = n - n / 3; camp[1].Men = n / 3; } else p.Men = n;
                    fight.Attackers.Healthy = fight.Attackers.StartHealthy = p.Men;
                    fight.Defenders.Healthy = fight.Defenders.StartHealthy = camp.Sum(c => c.Men);
                }
                int few = 3, many = 700;
                while (many - few > 1)
                {
                    Men((few + many) / 2);
                    if (Lasts() < hours) few = (few + many) / 2; else many = (few + many) / 2;
                }
                Men(many);
                return Math.Abs(Lasts() - hours) <= 0.6;
            }

            /// <summary>The hours the first battle should still last, by the clock the orders use.</summary>
            private double Lasts() { World w = Now(); return Runner.HoursLeft(w.S.Battles[0], w); }

            private void FightAtTheCamp()
            {
                // one who already fights the camp counts for those who are there before his fight should end
                foreach (var (lasts, hours, counts) in new[] { (10.0, 4.0, true), (2.0, 1.0, true), (2.0, 4.0, false) })
                foreach (bool friendFirst in new[] { true, false })
                {
                    Siege();
                    PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 607), hours, 0), b = Away(Lord("fri", "Radbug", "orcs", 611), 4, 50);
                    int Asks() => Order(a, "relieve", Castle, null, null, ("strike_at", 1), ("caution", 0));   // an hour from the camp he would shelter from it
                    int id = friendFirst ? 0 : Asks(), friend = Order(b, "engage", null, Leader);
                    bool asMeant = AtTheCamp(b, lasts);
                    Hours(1);
                    if (friendFirst) { id = Asks(); Hours(1); }
                    double left = Lasts();
                    Check(asMeant && Goes(id) == counts && Near(Side(id), counts ? 1218 : 607), "together.sent: a friend is already fighting that camp, in a fight that should last " + N(lasts) + " hours more: for a lord " + N(hours) + " hours off " + (counts ? "he counts, and that one sets out, with 1,218"
                              : "he doesn't count, because it will be over by then, and that one waits with his 607") + " (" + (friendFirst ? "the friend's order first" : "his order first") + "; " + (asMeant ? "" : "the fight isn't as this check means it to be, ") + N(left) + " hours left; " + Did(id, friend) + "; " + Numbers(id) + ")");
                }

                // Shagrat fights the camp, and Radbug, whose own order is only to hold, rides to help him
                foreach (bool friendFirst in new[] { true, false })
                {
                    (int Id, int Friend, bool AsMeant) Helped(double hours, Func<PartyRow, int> own)
                    {
                        Siege();
                        PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 607), hours, 0), b = Away(Lord("fri", "Radbug", "orcs", 611), 3.5, 50), c = Away(Lord("war", "Shagrat", "orcs", 1500), 4, 100);
                        b.SizeLimit = b.Men;   // a lord under half his ranks rides to no battle
                        Look();
                        int friend = friendFirst ? own(b) : 0, id = Relieve(a);
                        if (!friendFirst) friend = own(b);
                        bool fight = AtTheCamp(c, 6, true);
                        Hours(2);
                        return (id, friend, fight && Run(friend)?.ReliefOf != null && AtCamp(Run(friend).Current));
                    }
                    int Holds(PartyRow p) => Order(p, "hold", null, null, null, ("caution", 0));
                    string who = friendFirst ? "the friend's order the older" : "his own order the older";

                    var (near, rider, ok) = Helped(4, Holds);
                    Check(ok && Goes(near) && Near(Side(near), 2718), "together.sent: 1,500 of ours fight at the camp for about 6 hours more and 611 ride to help them: for a lord of 607 who is there in 4 hours both count, and he sets out with 2,718 (" + who + "; "
                                                                      + (ok ? "" : "the friend isn't as this check means him to be; ") + Did(near, rider) + "; " + Numbers(near) + ")");

                    var (late, let, meant) = Helped(8.5, Holds);
                    bool waited = !Goes(late) && Near(Side(late), 607);
                    Check(meant && waited, "together.sent: but for one who needs 8 and a half hours neither counts, and he waits with his 607 (" + who + "; " + (meant ? "" : "the friend isn't as this check means him to be; ") + Did(late, let) + "; " + Numbers(late) + ")");
                    // the fight ends, and in that very hour he looks again
                    void Ends()
                    {
                        _battles.Clear();
                        _parties.RemoveAll(p => p.Id == "p_war");
                        foreach (PartyRow p in _parties) p.InBattle = false;
                        Hours(1);
                    }
                    Ends();
                    bool free = Run(let)?.ReliefOf == null;
                    Hours(2);
                    Check(meant && waited && free && !Goes(late) && Near(Side(late), 607), "together.sent: the fight at the camp ends while the friend is still riding to it: his own order is to hold, so in that hour he doesn't count any more, and 607 wait (" + who + "; "
                                                                                           + (meant && waited && free ? "" : "the two aren't as this check means them to be; ") + Did(late, let) + "; " + Numbers(late) + ")");
                    // unless his own order sends him there
                    (late, let, meant) = Helped(8.5, p => Order(p, "camp_breaker", Castle, null, AtEqualOdds(), ("caution", 0)));
                    waited = !Goes(late);
                    Ends();
                    bool sameHour = Goes(late);
                    Hours(2);
                    Check(meant && waited && sameHour && AtCamp(Run(let).Current) && Near(Side(late), 1218), "together.sent: the same, but the friend's own order is to break the siege at equal odds: when the help is over he counts by that in the same hour, and both ride at the camp (" + who + "; "
                                                                                            + (meant && waited ? "" : "the two aren't as this check means them to be; ") + (sameHour ? "" : "not in that hour; ") + Did(late, let) + "; " + Numbers(late) + ")");
                }
            }

            private static bool Hungry(int id) => Run(id)?.SupplyAt != null;
            private static bool Sheltering(int id) => Run(id)?.Shelter != null;

            /// <summary>An enemy host beside him, so slow that it could never reach the battle at the camp.</summary>
            private void Threaten(PartyRow p)
            {
                PartyRow host = Lord("host", "Theoden", "player_k", 4000, 0.3f);
                host.X = p.X + 3;
                host.Y = p.Y + 3;
                _parties.Add(host);
            }

            /// <summary>He is in a battle where he stands, with an enemy who has nothing to do with the siege: so weak that he would still be at the camp in time, but it holds him now.</summary>
            private void InAFight(PartyRow p)
            {
                PartyRow foe = Lord("foe", "Halbarad", "player_k", 90, 0.3f);
                foe.Men = 12;
                foe.X = p.X;
                foe.Y = p.Y;
                _parties.Add(foe);
                _battles.Add(Fight(_hour, p, foe));
            }

            /// <summary>Another lord of ours fights some way off, a battle he can reach in time and help to win, and too far from him to be a danger he would shelter from.</summary>
            private void AFightNearby(PartyRow p)
            {
                p.SizeLimit = p.Men;   // a lord under half his ranks rides to no battle
                PartyRow ours = Lord("war", "Shagrat", "orcs", 5000), foe = Lord("foe", "Halbarad", "player_k", 3000, 0.3f);
                ours.X = foe.X = p.X + 10;
                ours.Y = foe.Y = p.Y + 10;
                _parties.Add(ours);
                _parties.Add(foe);
                _battles.Add(Fight(_hour, ours, foe));
            }

            private static bool RidesToHelp(int id) => Run(id)?.ReliefOf != null;

            private static ToolDef AtEqualOdds() => OwnOrder("hold", "fight_odds(besieger(at)) <= 1");

            private void WhoComes()
            {
                Friend("together.who-comes", "who waits to break the siege too", true, f => Relieve(f), null, Goes);

                // not sent against this camp
                Friend("together.who-comes", "with no order", false, f => 0);
                Friend("together.who-comes", "who guards another place, and strikes at 90% of his side but not this far from it,", false, f => Order(f, "defend", "castle_two", null, null, ("strike_below", 0.9), ("reach_hours", 3)), null, i => Runs(i) && !Goes(i));
                Friend("together.who-comes", "who recruits", false, f => Order(f, "recruit", "town_orc"), null, Runs);
                Friend("together.who-comes", "told to stand where he is", false, f => Order(f, "hold"), null, Runs);
                Friend("together.who-comes", "who waits to break another siege", false, f => Order(f, "relieve", "castle_two"), f =>
                {
                    _parties.Add(Camped(Lord("other", "Denethor", "player_k", 5000, 0.3f), 141, 101, "castle_two"));
                    _more = s => { s.SettlementById["castle_two"].BesiegedBy = "player_k"; s.SettlementById["castle_two"].Besieger = "p_other"; };
                }, Runs);

                // he would come, but something else holds him
                Friend("together.who-comes", "whose own order recruits before it breaks the siege", false, f => Order(f, "camp_breaker", Castle, null, OwnOrder("recruit nearest_town_of_realm()", "ranks >= 0.9 and fight_odds(besieger(at)) <= 1")), null, id => Run(id)?.Current.Verb == "recruit");
                Friend("together.who-comes", "ordered to relieve, but off to buy food,", false, f => Relieve(f), f => f.FoodDays = 1, Hungry);
                Friend("together.who-comes", "sent at the camp, but off to buy food,", false, f => Order(f, "engage", null, Leader), f => f.FoodDays = 1, Hungry);
                Friend("together.who-comes", "sent at the camp, but sheltering from a host,", false, f => Order(f, "engage", null, Leader), Threaten, Sheltering);
                Friend("together.who-comes", "on an agent's own order to break the siege, but sheltering from a host,", false, f => Order(f, "camp_breaker", Castle, null, AtEqualOdds()), Threaten, Sheltering);
                Friend("together.who-comes", "ordered to relieve, but in a battle elsewhere,", false, f => Relieve(f), InAFight);
                Friend("together.who-comes", "sent at the camp, but in a battle elsewhere,", false, f => Order(f, "engage", null, Leader), InAFight);
                Friend("together.who-comes", "on an agent's own order to break the siege, but riding to another lord's battle,", false, f => Order(f, "camp_breaker", Castle, null, AtEqualOdds()), AFightNearby, RidesToHelp);

                // one whose order has ended comes no more
                Siege();
                PartyRow r = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0), was = Away(Lord("fri", "Radbug", "orcs", 611), 8, 50);
                int over = Order(was, "relieve", Castle, null, null, ("wait_hours", 6));
                Hours(8);
                int id0 = Relieve(r);
                Hours(3);
                Check(!Runs(over) && !Goes(id0) && Near(Side(id0), 607), "together.who-comes: a friend who waited his full time and gave up doesn't count: he waits, with his own 607 (" + Did(id0, over) + "; " + Numbers(id0) + ")");

                // the entry's example
                Siege(1000, 600, 300);
                PartyRow one = Away(Lord("rel", "Grishnakh", "orcs", 400), 7, 0), away = Away(Lord("fri", "Radbug", "orcs", 400), 8, 50);
                away.FoodDays = 1;
                Look();
                int buys = Relieve(away), lone = Relieve(one);
                Hours(3);
                Check(Hungry(buys) && !Goes(lone) && Near(Side(lone), 400), "together.who-comes: 400 outside, a friend of 400 away buying food, 900 inside and 1,000 in the camp: he waits, with 400 (" + Did(lone, buys) + "; " + Numbers(lone) + ")");
                away.FoodDays = 20;
                Hours(3);
                Check(!Hungry(buys) && Together(lone, buys), "together.who-comes: once the friend has his food, both strike (" + Did(lone, buys) + ")");
            }

            /// <summary>Those who guard the place count like the others, if their own order would send them.</summary>
            private void Guards()
            {
                // the entry's note: four guards who would break the siege together don't each wait alone
                foreach (var (below, go) in new[] { (0.9, true), (0.7, false) })
                {
                    Siege();
                    int[] four = Enumerable.Range(0, 4).Select(i => Away(Lord("l" + i, new[] { "Grishnakh", "Radbug", "Shagrat", "Lagduf" }[i], "orcs", 300), 7 + 0.5 * i, 50 * i)).ToList().Select(p => Guard(p, below)).ToArray();
                    Hours(12);
                    Check(go ? Together(four) : !four.Any(Goes), "together.who-comes: four guards of 300 against 1,013, who strike at " + N(below * 100) + "% of their side or less: " + (go ? "they are at 84%, so all four set out, within an hour of each other" : "at 84% none of them does")
                                                                 + " (" + Did(four) + ")");
                }
                // a guard and a lord sent to relieve the place count each other
                foreach (bool guardFirst in new[] { true, false })
                {
                    Siege();
                    PartyRow r = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0), g = Away(Lord("fri", "Radbug", "orcs", 611), 8, 50);
                    int guard = guardFirst ? Guard(g, 0.9) : 0, id = Relieve(r);
                    if (!guardFirst) guard = Guard(g, 0.9);
                    Hours(12);
                    Check(Together(id, guard), "together.who-comes: 607 sent to relieve the place and a guard of 611 who strikes at 90%, against 1,013: both set out, within an hour of each other (" + (guardFirst ? "the guard's order first" : "his order first") + "; " + Did(id, guard) + ")");
                }
                // two guards whose orders came some hours apart still find each other, though each looks at the camp only every other hour
                foreach (int gap in new[] { 1, 2, 3 })
                {
                    Siege();
                    PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0), b = Away(Lord("fri", "Radbug", "orcs", 611), 8, 50);
                    int one = Guard(a, 0.9);
                    Hours(gap);
                    int two = Guard(b, 0.9);
                    Hours(12);
                    Check(Together(one, two), "together.who-comes: guards of 607 and 611 who strike at 90%, the second's order " + gap + " hours after the first's: both set out, within an hour of each other (" + Did(one, two) + ")");
                }
                // one whose own order wouldn't send him doesn't count
                Friend("together.who-comes", "who guards the place, but strikes only at 40% of his side or less,", false, f => Guard(f), null, i => Runs(i) && !Goes(i));

                // a guard who has just passed on the camp looks at it again only later, and doesn't count until then
                Siege();
                PartyRow him = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0);
                int passed = Guard(Away(Lord("fri", "Radbug", "orcs", 611), 8, 50), 0.9);
                for (int h = 0; h < 6 && Run(passed)?.Current.Verb != "enter"; h++) Hours(1);
                bool aside = Run(passed)?.Current.Verb == "enter" && !Goes(passed);
                int late = Relieve(him);
                Check(aside && !Goes(late) && Near(Side(late), 607), "together.who-comes: a guard has just passed on the camp, too strong for him alone, and goes to shelter: a lord sent now doesn't set out counting him (" + Did(late, passed) + "; " + Numbers(late) + ")");
                Hours(8);
                Check(Together(late, passed), "together.who-comes: and when that guard looks at the camp again, both set out, within an hour of each other (" + Did(late, passed) + ")");

                // and in the hours until then nobody sets out for his sake: if the camp grows before he looks, he stays
                foreach (int later in new[] { 0, 1 })
                {
                    Siege();
                    him = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0);
                    PartyRow g = Away(Lord("fri", "Radbug", "orcs", 611), 8, 50);
                    Hours(later);
                    passed = Guard(g, 0.9);
                    for (int h = 0; h < 6 && Run(passed)?.Current.Verb != "enter"; h++) Hours(1);
                    aside = Run(passed)?.Current.Verb == "enter" && !Goes(passed);
                    late = Relieve(him);
                    Hours(1);
                    bool ahead = Goes(late) && !Goes(passed);
                    Camp(1400);
                    Hours(3);
                    Check(aside && !ahead && Goes(late) == Goes(passed), "together.who-comes: a guard has passed on the camp" + (later == 0 ? "" : ", an hour later in the day") + ", 607 are sent, and before he looks again the camp grows to 1,400: nobody set out counting on his next look ("
                                                                         + (aside ? "" : "the guard isn't as this check means him to be; ") + Did(late, passed) + ")");
                }

                GuardOnHisWay();

                // a guard already riding at the camp
                Siege();
                PartyRow big = Away(Lord("fri", "Radbug", "orcs", 1500), 8, 50), small = Away(Lord("rel", "Grishnakh", "orcs", 307), 7, 0);
                int rider = Guard(big, 0.75);
                Hours(3);
                bool rides = Goes(rider);
                int with = Relieve(small, 1.5);
                Hours(1);
                Check(rides && Goes(with) && Near(Side(with), 1807), "together.who-comes: a guard riding at the camp counts: 307 beside his 1,500 set out though they want 1.5 times 1,013 (" + Did(with, rider) + "; " + Numbers(with) + ")");
            }

            /// <summary>
            /// A guard of 1,500 who sets out at 75% of his side rides at the camp when it grows. His order turns him back only when the odds are worse than even (guard.break-off), and until
            /// then he is coming: whether a lord of 100 sets out beside him says by which bar he was counted. How much worse is the guard order's own affair, so each case first
            /// makes sure of what the guard does.
            /// </summary>
            private void GuardOnHisWay()
            {
                foreach (var (camp, rides) in new[] { (1330f, true), (1500f, true), (1700f, false) })
                {
                    Siege();
                    PartyRow g = Away(Lord("fri", "Radbug", "orcs", 1500), 12, 50), r = Away(Lord("rel", "Grishnakh", "orcs", 100), 11, 0);
                    int guard = Order(g, "defend", Castle, null, null, ("strike_below", 0.75));
                    Hours(3);
                    bool rode = Goes(guard);
                    Camp(camp);
                    _moves.Clear();
                    int id = Relieve(r);
                    Hours(4);
                    bool asMeant = rode && AtCamp(Run(guard).Current) == rides;
                    Check(asMeant && Goes(id) == rides && (!rides || Near(Side(id), 1600)), "together.odds-asked: a guard of 1,500 who sets out at 75% of his side is riding when the camp grows to " + camp + ": " + (rides
                              ? "at " + (camp < 1400 ? 83 : 94) + "% of both he rides on, so he counts, and 100 set out beside him with 1,600" : "at 106% of both he turns back, so he doesn't count, and 100 don't set out") + " ("
                              + (asMeant ? "" : "the guard isn't as this check means him to be; ") + Did(id, guard) + "; " + Numbers(id, guard) + ")");
                }
            }

            /// <summary>A lord whose order would send him into a storm of the place is held back until it is over, unless the order is to relieve the place (game.relief-joins-storm).</summary>
            private void Storms()
            {
                void Storming(PartyRow f) => _storm = true;
                Friend("together.who-comes", "sent at the camp, but held back while it storms the place,", false, f => Order(f, "engage", null, Leader, null, ("give_up_odds", 3)), Storming, i => !Goes(i));
                Friend("together.who-comes", "on an agent's own order to break the siege, but held back while the camp storms the place,", false, f => Order(f, "camp_breaker", Castle, null, AtEqualOdds()), Storming, i => !Goes(i));
                Friend("together.who-comes", "who guards the place, but is held back while the camp storms it,", false, f => Guard(f, 0.9), Storming, i => !Goes(i), 5);
                Friend("together.who-comes", "ordered to relieve the place, which nothing holds back from a storm,", true, f => Relieve(f), Storming, Goes);

                // held back while the storm lasts, and not a moment longer
                foreach (bool friendFirst in new[] { true, false })
                {
                    Siege();
                    _storm = true;
                    PartyRow r = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0), f = Away(Lord("fri", "Radbug", "orcs", 611), 8, 50);
                    Look();
                    int friend = friendFirst ? Order(f, "camp_breaker", Castle, null, AtEqualOdds()) : 0, id = Relieve(r);
                    if (!friendFirst) friend = Order(f, "camp_breaker", Castle, null, AtEqualOdds());
                    Hours(4);
                    bool held = !Goes(id) && !Goes(friend);
                    _storm = false;
                    Hours(3);
                    Check(held && Together(id, friend), "together.who-comes: a friend is held back while the camp storms the place, and the storm is beaten off: both wait, then both set out, within an hour of each other (" + (friendFirst ? "the friend's order first" : "his order first") + "; "
                                                        + (held ? "" : "one of them didn't wait; ") + Did(id, friend) + ")");
                }

                // one who was on his way when the storm began isn't called back, and still comes
                Siege();
                PartyRow big = Away(Lord("fri", "Radbug", "orcs", 1500), 8, 50), small = Away(Lord("rel", "Grishnakh", "orcs", 307), 7, 0);
                int rider = Order(big, "engage", null, Leader);
                Hours(1);
                _storm = true;
                Hours(1);
                int with = Relieve(small, 1.5);
                Hours(2);
                bool rides = AtCamp(Run(rider).Current);
                Check(rides && Goes(with) && Near(Side(with), 1807), "together.who-comes: a friend already riding at the camp when it begins to storm the place rides on, and counts: 307 beside his 1,500 set out though they want 1.5 times 1,013 ("
                                                                     + (rides ? "" : "the friend isn't as this check means him to be; ") + Did(with, rider) + "; " + Numbers(with) + ")");
            }

            /// <summary>
            /// A guard rides at the camp when it begins to storm the place. He weighs the fight again when three hours have passed, in an hour that hasn't brought him nearer; he rides on all
            /// the same, and a lord who counts on him isn't left alone.
            /// </summary>
            private void GuardInAStorm()
            {
                Siege();
                PartyRow g = Away(Lord("fri", "Radbug", "orcs", 1500), 16, 50), r = Away(Lord("rel", "Grishnakh", "orcs", 307), 9, 0);
                int guard = Guard(g, 0.75), stops = 0, hour = 0, weighed = 0;
                Hours(3);
                bool rode = Goes(guard);
                object At() => Run(guard).Memory.TryGetValue("weigh_at", out object w) ? w : null;
                void Rides(int hours)
                {
                    for (; hours > 0; hours--)
                    {
                        object before = At();
                        if (++hour % 4 == 0) Away(g, 16 - hour, 50);   // nearer now and then, or he would give up the chase
                        Hours(1);
                        if (!Equals(At(), before)) weighed++;
                        if (!AtCamp(Run(guard).Current)) stops++;
                    }
                }
                _storm = true;
                Rides(9);
                Check(rode && stops == 0, "contract, while a storm is being fought: a guard already on his way when it begins rides on past his next weighings (" + (rode ? "" : "he never set out; ") + "weighed again " + weighed + " times; " + (stops == 0 ? "nine hours" : "held in " + stops + " of nine hours") + "; " + Did(guard) + ")");
                int id = Relieve(r, 1.5);
                Rides(4);
                Check(rode && Goes(id) && AtCamp(Run(guard).Current) && Near(Side(id), 1807), "contract, while a storm is being fought: so 307 who want 1.5 times 1,013 set out counting his 1,500, and four hours later he is still coming (" + Did(id, guard) + "; " + Numbers(id) + ")");
            }

            /// <summary>
            /// Whoever fights in the storm on our side is in the battle already, the garrison and the militia too, so they count beside a relief whatever the game's bar for the defenders
            /// to come out. Before the storm the same lord is too weak: the garrison stays in, and the militia never comes out.
            /// </summary>
            private void StormWithDefenders()
            {
                foreach (var (relief, second, garrison, militia, inside, side, strikes) in new[]
                {
                    (607f, 0f, 200f, 400f, 0f, 1207.0, true), (607f, 0f, 600f, 0f, 0f, 1207.0, true), (607f, 0f, 100f, 200f, 307f, 1214.0, true), (307f, 0f, 200f, 400f, 0f, 907.0, false), (307f, 311f, 200f, 400f, 0f, 1218.0, true)
                })
                {
                    Siege(1013, garrison, inside);
                    _more = s => s.SettlementById[Castle].MilitiaStrength = militia;
                    foreach (PartyRow p in _parties.Where(p => p.InSettlement == Castle)) p.Men = (int)p.Strength;   // every man on the walls has a strength of 1, so men and strength add up alike
                    var ids = new List<int>();
                    PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", relief), 1.5, 0), b = second > 0 ? Away(Lord("fri", "Radbug", "orcs", second), 2, 50) : null;
                    Look();
                    int Send(PartyRow p) => Order(p, "relieve", Castle, null, null, ("strike_at", 1), ("caution", 0));   // so near that he would shelter from the camp
                    ids.Add(Send(a));
                    if (b != null) ids.Add(Send(b));
                    Hours(2);
                    bool waited = !ids.Any(Goes) && Near(Side(ids[0]), relief);
                    // the storm begins: the camp against everyone on the walls
                    List<PartyRow> camp = _parties.Where(p => p.Besieging == Castle).ToList(), within = _parties.Where(p => p.InSettlement == Castle).ToList();
                    foreach (PartyRow p in camp.Concat(within)) p.InBattle = true;
                    int men = (int)(garrison + militia) + within.Sum(p => p.Men);
                    var storm = new BattleRow
                    {
                        Key = Leader + "@storm", Kind = "siege", Settlement = Castle, X = 100, Y = 100, StartHours = _hour, SettlementAdvantage = 2f,
                        Attackers = new BattleSideRow { Leader = Leader, Faction = "player_k", Healthy = 1013, StartHealthy = 1013, Power = 1f, Advantage = 1f, Morale = 60f, Parties = { Leader, Second } },
                        Defenders = new BattleSideRow { Leader = Castle, Faction = "orcs", SettlementLed = true, Healthy = men, StartHealthy = men, Power = 1f, Advantage = 1f, Morale = 60f }
                    };
                    storm.Defenders.Parties.AddRange(within.Select(p => p.Id));
                    _battles.Add(storm);
                    _storm = true;
                    Hours(1);
                    waited &= Lasts() > 3;   // and it should last until they are there
                    Check(waited && ids.All(i => Goes(i) == strikes) && ids.All(i => Near(Side(i), side, 2) && Near(Relief(i), side, 2) && Near(Odds(i), 1013 / side, 0.01)),
                          "game.relief-joins-storm: " + relief + (second > 0 ? " and " + second : "") + " wait while 1,013 besiege a garrison of " + garrison + ", a militia of " + militia + (inside > 0 ? " and a lord of " + inside : "") + "; in the storm all of them fight already, so our side is "
                          + side + (strikes ? ": they ride in" : ", too weak still: he waits") + " (" + (waited ? "" : "he didn't wait before the storm, or counted others, or the storm is too short; ") + Did(ids.ToArray()) + "; " + Numbers(ids.ToArray()) + "; relief_strength " + N(Relief(ids[0])) + ")");
                }
            }

            /// <summary>
            /// The first guard is between two stops of his loop when 1,013 or 1,400 besiege the place. The second stands at a stop then, or gets his order only some hours into the siege.
            /// Neither is strong enough alone, and both have passed on the camp of 1,400, each in his own hour, before it shrinks: if they went on looking in different hours they would
            /// never find each other.
            /// </summary>
            private void SiegeBegins()
            {
                // the second's order: so many hours after the first's and before the siege, or so many hours into the siege
                foreach (var (gap, into, shrinks) in new[] { (0, 0, false), (1, 0, false), (2, 0, false), (0, 0, true), (1, 0, true), (0, 1, true), (0, 2, true), (0, 3, true) })
                {
                    string wrong = null;
                    foreach (int quiet in new[] { 1, 2, 3, 4 })
                    {
                        Siege(shrinks ? 1400 : 1013);
                        List<PartyRow> camp = _parties.ToList();
                        _besieged = false;
                        foreach (PartyRow c in camp) { c.X += 400; c.Besieging = c.TargetSettlement = null; c.Doing = "Hold"; }
                        PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0), b = Lord("fri", "Radbug", "orcs", 611);
                        b.X = 110;
                        b.Y = 104;   // at the place's village
                        _parties.Add(b);
                        Look();
                        int one = Guard(a, 0.9), two = 0;
                        Hours(gap);
                        if (into == 0) two = Guard(b, 0.9);
                        Hours(into == 0 ? quiet : 2);
                        bool asMeant = !Goes(one) && Run(one)?.Shelter == null && Run(one)?.Current.Verb == "goto";
                        foreach (PartyRow c in camp) Camped(c, 101, c.Id == Leader ? 102 : 101, Castle);
                        _besieged = true;
                        if (into > 0) { Hours(into); two = Guard(b, 0.9); }
                        if (shrinks)
                        {
                            Hours(3 + quiet);
                            asMeant &= !Goes(one) && !Goes(two);
                            Camp(1013);
                        }
                        Hours(8);
                        if (!asMeant || !Together(one, two)) wrong = wrong ?? "in case " + quiet + ": " + (asMeant ? "" : "the guards aren't as this check means them to be; ") + Did(one, two);
                    }
                    Check(wrong == null, "together.guards-same-hours: two guards who strike at 90%, one of them between two stops when " + (shrinks ? "1,400" : "1,013") + " besiege their place, the second's order "
                                         + (into > 0 ? into + " hours into the siege" : gap + " hours after the first's, before the siege") + (shrinks ? "; hours later the camp has 1,013" : "") + ": both set out, within an hour of each other (four cases: " + (wrong ?? "each time") + ")");
                }
            }

            /// <summary>
            /// Orders that come in one answer begin one after another, and between two of the realm's hours. A new order's first look counts only lords already on their way: one who only
            /// waits, or whose own order came a moment before, may still stay.
            /// </summary>
            private void OneAnswer()
            {
                foreach (bool swap in new[] { false, true })
                {
                    string who = swap ? "the farther one's order first" : "the nearer one's order first";
                    (int One, int Two, bool Even, string Told) Give(float camp, float garrison, float inside, float a, float b)
                    {
                        Siege(camp, garrison, inside);
                        PartyRow p = Away(Lord("rel", "Grishnakh", "orcs", a), 7, 0), q = Away(Lord("fri", "Radbug", "orcs", b), 8, 50);
                        Look();
                        Told();
                        int one = Relieve(swap ? q : p), two = Relieve(swap ? p : q);
                        return (one, two, Goes(one) == Goes(two), Told());
                    }
                    var g = Give(1013, 0, 0, 607, 611);
                    bool none = !Goes(g.One) && !Goes(g.Two);
                    Hours(1);
                    Check(g.Even && Goes(g.One) && Goes(g.Two), "together.same-battle: 607 and 611 sent to relieve the place in one answer, against 1,013: neither sets out alone, and an hour later both have (" + who + "; " + (g.Even ? "" : "one was alone at first; ") + Did(g.One, g.Two) + ")");
                    Check(!none || (ReliefBench.Has(g.Told, 607) && ReliefBench.Has(g.Told, 611) && !ReliefBench.Has(g.Told, 1218)), "together.one-reckoning: and as long as each waits, he is said to have his own strength on his side, not both's (" + who + "; " + g.Told + ")");
                    g = Give(1000, 600, 300, 400, 400);
                    Hours(1);
                    Check(g.Even && Goes(g.One) && Goes(g.Two) && Near(Side(g.One), 1700) && Near(Side(g.Two), 1700), "together.same-battle: 400 and 400 in one answer, 900 inside, 1,000 in the camp: neither sets out alone, and an hour later both have, with 1,700 (" + who + "; " + (g.Even ? "" : "one was alone at first; ") + Did(g.One, g.Two) + "; " + Numbers(g.One, g.Two) + ")");
                    // what they would have counted on is gone before the hour is
                    g = Give(1013, 0, 0, 607, 611);
                    Camp(1400);
                    Hours(3);
                    Check(!Goes(g.One) && !Goes(g.Two), "together.same-battle: 607 and 611 in one answer, and within the hour the camp grows from 1,013 to 1,400: nobody has set out (" + who + "; " + Did(g.One, g.Two) + ")");
                    foreach (string hungry in new[] { "p_rel", "p_fri" })
                    {
                        g = Give(1013, 0, 0, 607, 611);
                        _parties.First(p => p.Id == hungry).FoodDays = 1;
                        Hours(3);
                        Check((Hungry(g.One) || Hungry(g.Two)) && !Goes(g.One) && !Goes(g.Two), "together.who-comes: 607 and 611 in one answer, and within the hour " + (hungry == "p_rel" ? "the nearer" : "the farther") + " one goes off to buy food: nobody has set out (" + who + "; " + Did(g.One, g.Two) + ")");
                    }
                }

                // three in one answer
                Siege();
                int[] three = Enumerable.Range(0, 3).Select(i => Away(Lord("l" + i, new[] { "Grishnakh", "Radbug", "Shagrat" }[i], "orcs", 400), 7 + i, 50 * i)).ToList().Select(p => Relieve(p)).ToArray();
                int gone = three.Count(Goes);
                Hours(1);
                Check((gone == 0 || gone == 3) && three.All(Goes), "together.same-battle: three of 400 in one answer, against 1,013: none sets out before the others, and an hour later all have (" + (gone == 0 || gone == 3 ? "" : gone + " at first; ") + Did(three) + ")");

                // his friend has waited for hours: at his first look he can't know that one still comes
                foreach (bool grows in new[] { false, true })
                {
                    Siege();
                    PartyRow r = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0), f = Away(Lord("fri", "Radbug", "orcs", 611), 8, 50);
                    int friend = Relieve(f);
                    Hours(3);
                    int id = Relieve(r);
                    bool alone = Goes(id) != Goes(friend);
                    if (grows) Camp(1400);
                    Hours(1);
                    Check(!alone && (grows ? !Goes(id) && !Goes(friend) : Goes(id) && Goes(friend)), "together.same-battle: 611 have waited 3 hours, too weak alone against 1,013, when 607 are sent too" + (grows ? ", and within the hour the camp grows to 1,400: nobody has set out" : ": neither sets out alone, and an hour later both have")
                                                                                                         + " (" + (alone ? "one was alone at first; " : "") + Did(id, friend) + ")");
                }

                // a friend already on his way counts at the first look
                Siege();
                PartyRow big = Away(Lord("fri", "Radbug", "orcs", 1500), 8, 50), small = Away(Lord("rel", "Grishnakh", "orcs", 307), 7, 0);
                int rider = Relieve(big);
                Hours(2);
                Told();
                int with = Relieve(small, 1.5);
                string told = Told();
                Check(Goes(rider) && Goes(with) && ReliefBench.Has(told, 1807), "together.who-comes: a friend of 1,500 is on his way when 307 are sent, who want 1.5 times 1,013: they count him at their first look, set out at once, and the agent is told 1,807 (" + Did(with, rider) + "; " + told + ")");
            }

            /// <summary>
            /// Both wait, a little too weak. In one and the same hour the camp shrinks, so that together they are strong enough, and something takes the friend away: he mustn't be counted
            /// on, whichever of the two orders is looked at first.
            /// </summary>
            private void HeldThatVeryHour()
            {
                foreach (var (what, take, really) in new (string, Action<PartyRow>, Func<int, bool>)[] { ("goes off to buy food", f => f.FoodDays = 1, Hungry), ("has to shelter from a host", Threaten, Sheltering), ("is drawn into a battle", InAFight, i => _parties.First(p => p.Id == "p_fri").InBattle), ("rides to another lord's battle", AFightNearby, RidesToHelp) })
                foreach (bool friendFirst in new[] { false, true })
                {
                    Siege(1400);
                    PartyRow r = Away(Lord("rel", "Grishnakh", "orcs", 607), 7, 0), f = Away(Lord("fri", "Radbug", "orcs", 611), 8, 50);
                    int friend = friendFirst ? Order(f, "camp_breaker", Castle, null, AtEqualOdds()) : 0, id = Relieve(r);
                    if (!friendFirst) friend = Order(f, "camp_breaker", Castle, null, AtEqualOdds());
                    Hours(2);
                    bool waited = !Goes(id) && !Goes(friend);
                    Camp(1013);
                    take(f);
                    Hours(1);
                    bool held = really(friend);
                    Hours(2);
                    Check(waited && held && !Goes(id), "together.who-comes: in the very hour they would be strong enough together, the friend " + what + ": he waits (" + (friendFirst ? "the friend's order the older" : "his own order the older") + "; "
                                                       + (waited && held ? "" : "the friend isn't as this check means him to be; ") + Did(id, friend) + ")");
                }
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
                Camp(1600);
                _moves.Clear();
                one = Relieve(r);
                Hours(5);
                bool back = !AtCamp(Run(guard).Current);
                Check(rode && back && !Goes(one), "together.only-who-goes: a guard of 1,000 rides at the camp, but it grows to 1,600, more than both of them: he turns back, and 500 who ask for equal odds don't set out counting him ("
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

            /// <summary>607 and 611 against 1,013, each so many hours from the camp: do they count each other and set out together?</summary>
            private void Apart(string entry, string what, double him, double friend, bool count, double? joinHours = null, float speed = 4, Action<PartyRow> route = null)
            {
                foreach (bool friendFirst in new[] { true, false })
                {
                    Siege();
                    PartyRow a = Away(Lord("rel", "Grishnakh", "orcs", 607), him, 0), b = Away(Lord("fri", "Radbug", "orcs", 611, speed), friend, 50);
                    route?.Invoke(b);
                    Look();
                    int f = friendFirst ? Relieve(b, 1, joinHours) : 0, id = Relieve(a, 1, joinHours);
                    if (!friendFirst) f = Relieve(b, 1, joinHours);
                    Hours(2);
                    Check((count ? Goes(id) && Goes(f) : !Goes(id) && !Goes(f)) && Near(Side(id), count ? 1218 : 607) && Near(Side(f), count ? 1218 : 611),
                          entry + ": " + what + (count ? ": they count each other, and both set out" : ": neither counts the other, and both wait") + " (" + (friendFirst ? "the friend's order first" : "his order first") + "; " + Did(id, f) + "; " + Numbers(id, f) + ")");
                }
            }

            // ---------- nobody waits for the one too late ----------

            /// <summary>One of our lords in a siege where one comes late: his strength, the hours he needs, his order and how many times their side he asks for.</summary>
            private sealed class Rider
            {
                public float Strength;
                public double Hours, Asks = 1.5;
                public string Kind = "relieve";
                public int Id;
                public override string ToString() => Strength + " " + Hours.ToString(CultureInfo.InvariantCulture) + " hours away (" + Kind + ", " + Asks.ToString(CultureInfo.InvariantCulture) + " times)";
            }

            private static readonly string[] Names = { "Grishnakh", "Radbug", "Shagrat", "Lagduf" };
            private static Rider R(float strength, double hours, string kind = "relieve", double asks = 1.5) => new Rider { Strength = strength, Hours = hours, Kind = kind, Asks = asks };

            private int Send(PartyRow p, Rider r, double? caution = null)
            {
                string asks = (1 / r.Asks).ToString("0.0000", CultureInfo.InvariantCulture);
                (string, double) bar = r.Kind == "relieve" ? ("strike_at", r.Asks) : r.Kind == "defend" ? ("strike_below", 1 / r.Asks) : r.Kind == "engage" ? ("give_up_odds", 1 / r.Asks) : ("caution", caution ?? 1);
                var settings = caution == null || r.Kind == "own" ? new[] { bar } : new[] { bar, ("caution", caution.Value) };
                return r.Kind == "engage" ? Order(p, "engage", null, Leader, null, settings) : r.Kind == "own" ? Order(p, "camp_breaker", Castle, null, OwnOrder("hold", "fight_odds(besieger(at)) <= " + asks), caution == null ? new (string, double)[0] : settings) : Order(p, r.Kind, Castle, null, null, settings);
            }

            private PartyRow Of(Rider r, int i) => Away(Lord("l" + i, Names[i], "orcs", r.Strength), r.Hours, 50 * i);
            private bool Rides(int id) => Goes(id) && Runs(id) && AtCamp(Run(id).Current);

            /// <summary>The orders given in turn, beginning with each of the lords, forwards and backwards: every order there is for up to three.</summary>
            private static IEnumerable<int[]> Turns(int n)
            {
                for (int first = 0; first < n; first++)
                {
                    yield return Enumerable.Range(0, n).Select(i => (first + i) % n).ToArray();
                    if (n > 2) yield return Enumerable.Range(0, n).Select(i => (first - i + n) % n).ToArray();
                }
            }

            /// <summary>
            /// Our lords, the nearest first, all sent in the same hour, whoever is sent first: the first so many set out and count each other and nobody else, against so many enemies; the
            /// others wait, or go by their own reckoning. In that case the numbers of the first are asked only of those whose orders would still turn them back: the others ride on whatever
            /// the odds, so once they are on their way nobody is late for them. What a lord sent to relieve the place weighed when he set out is in his message.
            /// </summary>
            private void Late(string what, float camp, float garrison, float inside, Rider[] lords, Action enemy, int go, double side, double theirs, bool? othersGo = false, double? caution = null)
            {
                string wrong = null, others = null;
                foreach (int[] turn in Turns(lords.Length))
                {
                    Siege(camp, garrison, inside);
                    PartyRow[] p = lords.Select(Of).ToArray();
                    enemy();
                    Look();
                    Told();
                    foreach (int i in turn) lords[i].Id = Send(p[i], lords[i], caution);
                    Hours(4);
                    string[] told = Told().Split(new[] { " / " }, StringSplitOptions.None);
                    int[] ids = lords.Select(l => l.Id).ToArray(), first = ids.Take(go).ToArray(), rest = ids.Skip(go).ToArray();
                    double whole = side + lords.Skip(go).Sum(l => l.Strength);
                    string Say() => "the orders given " + string.Join(", ", turn.Select(i => Names[i])) + ": " + Did(ids) + "; " + Numbers(ids) + "; " + string.Join(" / ", told);
                    bool Right(int i)
                    {
                        if (!Rides(ids[i])) return false;
                        if (lords[i].Kind == "relieve" && (!told.Any(m => m.Contains(Names[i]) && ReliefBench.Has(m, side)) || (go < lords.Length && told.Any(m => m.Contains(Names[i]) && ReliefBench.Has(m, whole))))) return false;
                        // who rides on whatever the odds, or, as a guard, at up to even odds (guard.break-off), would go with the late one too: for him it makes no difference whether that one counts
                        return (othersGo != false && lords[i].Kind != "engage") || (Near(Side(ids[i]), side) && Near(Relief(ids[i]), side) && Near(Odds(ids[i]), theirs / side, 0.01));
                    }
                    if (!Enumerable.Range(0, go).All(Right) || (lords.Take(go).All(l => l.Kind == "relieve") && go > 1 && !Together(first))) wrong = wrong ?? Say();
                    if (othersGo == false ? rest.Any(Goes) : othersGo == true && !lords.Skip(go).All(l => Goes(l.Id) && Near(Side(l.Id), side + l.Strength))) others = others ?? Say();
                }
                string all = "together.without-the-late: " + what + ": ";
                if (go > 0) Check(wrong == null, all + (go == lords.Length ? "all set out, with " : go == 1 ? "the first sets out, with " : "the first " + go + " set out, with ") + N(side) + " against " + N(theirs) + " (" + (wrong ?? "whoever is sent first") + ")");
                if (go < lords.Length && othersGo != null) Check(others == null, (othersGo == true ? "contract, the late lord: " + what + ": " : all) + (go == 0 ? "nobody sets out" : othersGo == true ? "he goes too, counting them" : lords.Length - go == 1 ? "the last one waits" : "the others wait") + " (" + (others ?? "whoever is sent first") + ")");
            }

            /// <summary>
            /// Two lords of 711 and 713 four hours from a camp of 813, who ask for one and a half times their side: strong enough together, and neither is alone. A third of 100 is there in 10
            /// hours, and an enemy of 611 on his way in 13: after the battle the two would fight, and before the middle of the one that waits for the third.
            /// </summary>
            private void WithoutTheLate()
            {
                // the entry's example, in its own numbers
                Late("two lords of 1,000 one hour from a camp of 1,013, one of 100 six hours behind and an enemy army of 1,500 on its way", 1013, 0, 0, new[] { R(1000, 1, "relieve", 1), R(1000, 1.2, "relieve", 1), R(100, 6.9, "relieve", 1) }, () => Marching(1500, 9.5), 2, 2000, 1013, false, 0);

                // whichever order takes them there; the late one asks only for equal odds, so with 1,524 against the 1,424 he would meet he goes too, and still they don't count him
                foreach (string near in new[] { "relieve", "defend", "engage", "own" })
                    foreach (string late in new[] { "relieve", "defend", "engage", "own" })
                        Late("two lords (" + near + ") and one of 100 behind them, who asks for less (" + late + ")", 813, 0, 0, new[] { R(711, 4, near), R(713, 4.2, near), R(100, 10, late, 1) }, () => Marching(611, 12.9), 2, 1424, 813, true);
                foreach (var (a, b) in new[] { ("relieve", "defend"), ("defend", "engage"), ("engage", "relieve"), ("own", "relieve") })
                    Late("two lords (" + a + " and " + b + ") and one of 100 behind them", 813, 0, 0, new[] { R(711, 4, a), R(713, 4.2, b), R(100, 10) }, () => Marching(611, 12.9), 2, 1424, 813);

                // he counts when they would go with him too, whether more enemies arrive or not
                Late("one of 100 behind two lords, and an enemy of only 111 on his way", 813, 0, 0, new[] { R(711, 4), R(713, 4.2), R(100, 10) }, () => Marching(111, 12.9), 3, 1524, 924);
                Late("one of 100 behind two lords, and an enemy of 611 who is there only in 60 hours", 813, 0, 0, new[] { R(711, 4), R(713, 4.2), R(100, 10) }, () => Marching(611, 60), 3, 1524, 813);
                // they need him: he counts, or nobody goes
                Late("one of 611 behind two lords too weak without him, and an enemy of 211 on his way", 813, 0, 0, new[] { R(511, 4), R(513, 4.2), R(611, 10) }, () => Marching(211, 12.9), 3, 1635, 1024);
                Late("one of 611 behind two lords too weak without him, and an enemy of 611 on his way, too many for all three", 813, 0, 0, new[] { R(511, 4), R(513, 4.2), R(611, 10) }, () => Marching(611, 12.9), 0, 0, 0);
                // the enemy is there in time for either battle: going without him doesn't help
                Late("one of 100 behind two lords, and an enemy of 611 who is there in 7 hours, in time for the first two as well", 813, 0, 0, new[] { R(711, 4), R(713, 4.2), R(100, 10) }, () => Marching(611, 7), 0, 0, 0);

                // not only a small one, and not only one far behind
                Late("one of 900 behind two lords, and an enemy of 1,011 on his way", 813, 0, 0, new[] { R(711, 4), R(713, 4.2), R(900, 10) }, () => Marching(1011, 12.9), 2, 1424, 813);
                Late("one of 100 less than four hours behind two lords who want three times the camp's 613, and an enemy of 211 on his way", 613, 0, 0, new[] { R(1000, 5, "relieve", 3), R(1003, 5.2, "relieve", 3), R(100, 9, "relieve", 3) }, () => Marching(211, 10.7), 2, 2003, 613);
                With("HoursBehind", 12, "together.without-the-late: with hours_behind at 12, one eleven hours behind", () =>
                    Late("with hours_behind at 12, one of 100 eleven hours behind two lords", 813, 0, 0, new[] { R(711, 4), R(713, 4.2), R(100, 15) }, () => Marching(611, 15.5), 2, 1424, 813));

                // one near lord alone; and beside two who go, one who asks for too much
                Late("one of 100 behind a single lord who is strong enough", 813, 0, 0, new[] { R(1311, 4), R(100, 10) }, () => Marching(611, 12.9), 1, 1311, 813);
                Late("one of 200 behind a single lord who is strong enough, sent to attack, whatever the odds", 813, 0, 0, new[] { R(1311, 4, "engage"), R(200, 10, "engage", 0.1) }, () => Marching(611, 12.9), 1, 1311, 813, true);
                Late("one of 100 behind two lords, who wouldn't come himself at less than three times their side", 813, 0, 0, new[] { R(711, 4), R(713, 4.2), R(100, 10, "relieve", 3) }, () => Marching(611, 12.9), 2, 1424, 813);
                Late("two lords, one of 211 nearer still who wants four times their side, and one of 100 behind them", 813, 0, 0, new[] { R(711, 4), R(713, 4.2), R(211, 3.8, "relieve", 4), R(100, 10) }, () => Marching(611, 12.9), 2, 1424, 813);

                // two late ones
                Late("two behind two lords, both too late", 813, 0, 0, new[] { R(711, 4), R(713, 4.2), R(100, 9.7), R(120, 10) }, () => Marching(611, 12.9), 2, 1424, 813);
                Late("two behind two lords, both equally late", 813, 0, 0, new[] { R(711, 4), R(713, 4.2), R(100, 10), R(120, 10) }, () => Marching(611, 12.9), 2, 1424, 813);
                Late("two behind two lords, equally late, who ask for less", 813, 0, 0, new[] { R(711, 4, "engage"), R(713, 4.2, "defend"), R(100, 10, "relieve", 1), R(120, 10, "own", 1) }, () => Marching(611, 12.9), 2, 1424, 813, true);
                Late("two behind two lords, the first of them needed and in time, the second too late", 813, 0, 0, new[] { R(411, 4), R(413, 4.2), R(611, 4.6), R(100, 9.9) }, () => Marching(611, 13), 3, 1435, 813);
                Late("two behind two lords, who only together are strong enough for the enemy who arrives", 813, 0, 0, new[] { R(711, 4), R(713, 4.2), R(400, 9.7), R(420, 10) }, () => Marching(611, 12.9), 4, 2244, 1424);

                // five hours apart each: the last comes too late for the second, whom the first needs
                Late("711, 713 and 100, 4, 9 and 14 hours away, and an enemy there before the last one's battle is half over", 813, 0, 0, new[] { R(711, 4), R(713, 9), R(100, 14) }, () => Marching(611, 17.3), 2, 1424, 813);

                // while they wait for him an enemy reaches the camp, and the defenders wouldn't come out any more: also when that enemy counts in the odds either way, being within 8 hours
                Late("400 and 413 outside, 907 inside, a camp of 1,013, one of 53 behind, and before he is there an enemy of 211, with whom the defenders wouldn't come out", 1013, 600, 307, new[] { R(400, 4, "relieve", 1), R(413, 4.2, "relieve", 1), R(53, 10, "relieve", 1) }, () => Marching(211, 7), 2, 1720, 1224);
                With("HoursBehind", 12, "together.without-the-late: with hours_behind at 12, a late one who would keep the defenders in", () =>
                    Late("with hours_behind at 12, 400 and 413 outside, 907 inside, a camp of 1,013, one of 53 behind, and before he is there an enemy of 211, with whom the defenders wouldn't come out", 1013, 600, 307, new[] { R(400, 4, "relieve", 1), R(413, 4.2, "relieve", 1), R(53, 15, "relieve", 1) }, () => Marching(211, 13.4), 2, 1720, 1013));

                LateHimself();
                LateButTogether();
                LateInTheMiddle();
                LateOnTheWay();
                LateInManySieges();
            }

            /// <summary>
            /// The late one goes by his own reckoning (the contract, The late lord): with those who set out and those who ride with him, without any other late lord, in the battle that
            /// begins when he is there. In each case the first two are the 711 and 713 who go without the late ones. What they count is asked only where their orders would still turn them
            /// back (engage): a lord sent to relieve the place rides on whatever the odds, so once he is on his way nobody is late for him.
            /// </summary>
            private void LateHimself()
            {
                foreach (string kind in new[] { "relieve", "engage" }) LateHimself(kind);
            }

            private void LateHimself(string kind)
            {
                bool counts = kind == "engage";
                void Own(string what, Rider[] lords, Func<PartyRow[], int[]> send, params (int Who, bool Goes, double Side)[] own)
                {
                    Siege(813);
                    PartyRow[] p = lords.Select(Of).ToArray();
                    Marching(611, 12.9);
                    Look();
                    int[] ids = send(p);
                    Hours(4);
                    Check(Rides(ids[0]) && Rides(ids[1]) && (!counts || (Near(Side(ids[0]), 1424) && Near(Side(ids[1]), 1424))), "together.without-the-late: " + what + ": the first two (" + kind + ") set out" + (counts ? " and count 1,424" : "") + " (" + Did(ids) + "; " + Numbers(ids) + ")");
                    foreach (var (who, goes, side) in own)
                        Check(Goes(ids[who]) == goes && Near(Side(ids[who]), side) && Near(Odds(ids[who]), 1424 / side, 0.01), "contract, the late lord: " + what + ": " + Names[who] + ", behind two (" + kind + "), weighs " + N(side) + " against 1,424, and " + (goes ? "sets out too" : "waits") + " (" + Did(ids) + "; " + Numbers(ids[who]) + ")");
                }
                int[] All(PartyRow[] p, Rider[] r) => p.Select((x, i) => Send(x, r[i])).ToArray();
                Rider[] one = { R(711, 4, kind), R(713, 4.2, kind), R(100, 10, "relieve", 1) }, strict = { R(711, 4, kind), R(713, 4.2, kind), R(100, 10, "relieve", 1.15) };
                Own("a late one of 100 who asks for equal odds", one, p => All(p, one), (2, true, 1524));
                Own("a late one of 100 who asks for 1.15 times", strict, p => All(p, strict), (2, false, 1524));
                // once the first two are on their way and nothing turns them back, nobody is late for them any more and the late ones may find each other; so this is asked only behind the others
                Rider[] two = { R(711, 4, kind), R(713, 4.2, kind), R(100, 9.7, "relieve", 1.1), R(120, 10, "relieve", 1) };
                if (counts) Own("two late ones, 100 who ask for 1.1 times, which they would have only with the other, and 120 who ask for equal odds", two, p => All(p, two), (2, false, 1524), (3, true, 1544));

                // those who ride with him are left out with him, however near they are, and he counts them
                foreach (double hours in new[] { 9.8, 5 })
                {
                    Rider[] led = { R(711, 4, kind), R(713, 4.2, kind), R(100, 10, "relieve", 1.1), R(120, hours) };
                    Own("a late one of 100 who asks for 1.1 times, and 120 told to follow him, " + N(hours) + " hours away", led, p => new[] { Send(p[0], led[0]), Send(p[1], led[1]), Send(p[2], led[2]), Order(p[3], "follow", null, "p_l2") }, (2, true, 1644));
                }
                Rider[] army = { R(711, 4, kind), R(713, 4.2, kind), R(100, 10, "relieve", 1.1), R(120, 5) };
                Own("a late one of 100 who leads an army and asks for 1.1 times, and 120 told to join it, 5 hours away", army, p => { LeadsAnArmy(p[2]); _seen = false; return new[] { Send(p[0], army[0]), Send(p[1], army[1]), Send(p[2], army[2]), Order(p[3], "join", null, "p_l2") }; }, (2, true, 1644));
                // one who follows a lord who isn't late, but is late himself
                Rider[] tail = { R(711, 4, kind), R(713, 4.2, kind), R(100, 10) };
                Own("a late one of 100 who was told to follow the first", tail, p => new[] { Send(p[0], tail[0]), Send(p[1], tail[1]), Order(p[2], "follow", null, "p_l0") });

                // he is left out even when one of the others would have gone with him: that one goes all the same, and the other goes too
                Siege(813);
                Rider[] mixed = { R(711, 4, kind, 1), R(713, 4.2, kind, 1.7), R(1200, 10, "relieve", 1) };
                PartyRow[] q = mixed.Select(Of).ToArray();
                Marching(811, 12.9);
                Look();
                int[] three = mixed.Select((r, i) => Send(q[i], r)).ToArray();
                Hours(4);
                Check(Rides(three[0]) && Rides(three[1]) && (!counts || (Near(Side(three[0]), 1424) && Near(Side(three[1]), 1424))), "contract, the late lord (" + kind + "): 711 who ask for equal odds, 713 who ask for 1.7 times and 1,200 six hours behind, with an enemy of 811 on his way: with the last one only the first would go too, without him both do, so he is left out ("
                                                                                                                    + Did(three) + "; " + Numbers(three) + ")");
            }

            /// <summary>
            /// A guard of 800 five hours from a camp of 513 is strong enough alone, before an army of 3,000 is there. Three others come five hours after him, strong enough together for all
            /// of them. Leaving them out would send him, but nobody may stay home who would have gone, and none of the three would go with the guard alone. Whether they can still be sent
            /// home decides how long he waits: a relieve order rides on whatever the odds, the others turn back.
            /// </summary>
            private void LateButTogether()
            {
                foreach (var (kind, strengths, asks) in new[] { ("relieve", new[] { 500f, 700, 1000 }, 0.55), ("defend", new[] { 740f, 740, 740 }, 0.6), ("engage", new[] { 740f, 740, 740 }, 0.6) })
                {
                    string wrong = null;
                    double all = strengths.Sum();
                    foreach (int[] turn in Turns(4))
                    {
                        Siege(513);
                        Rider[] r = { R(800, 5, "defend", 1.0 / 0.75), R(strengths[0], 9, kind, asks), R(strengths[1], 9.5, kind, asks), R(strengths[2], 10, kind, asks) };
                        PartyRow[] p = r.Select(Of).ToArray();
                        Away(p[3], r[3].Hours, 310);   // on the other side of the camp, or a guard would shelter from that army
                        Marching(3000, 12.6);
                        Look();
                        Told();
                        int[] ids = new int[4];
                        foreach (int i in turn) ids[i] = Send(p[i], r[i]);
                        int[] three = ids.Skip(1).ToArray();
                        string seen = null;
                        // hour by hour: the three set out in one and the same hour, and in that hour the guard is at home
                        for (int h = 0; h < 4 && !three.Any(Goes); h++) Hours(1);
                        List<string> told = Told().Split(new[] { " / " }, StringSplitOptions.None).ToList();
                        if (!three.All(Goes) || Goes(ids[0])) seen = "in the hour the first of them set out";
                        // what each of them weighed: a lord sent to relieve the place says it as he sets out, the others can still be asked
                        else if (kind == "relieve" ? !Enumerable.Range(1, 3).All(i => told.Any(m => m.Contains(Names[i]) && ReliefBench.Has(m, all))) : !three.All(i => Near(Side(i), all))) seen = "in what they weighed";
                        for (int h = 1; h <= 5 && seen == null; h++)
                        {
                            Hours(1);
                            if (!three.All(Rides) || (kind != "relieve" && Goes(ids[0]))) seen = h + " hours later";
                        }
                        // nothing turns the three back any more: he goes ahead of them, and counts only himself
                        if (seen == null && kind == "relieve" && !(Rides(ids[0]) && Near(Side(ids[0]), 800))) seen = "five hours later";
                        if (seen != null) wrong = wrong ?? seen + ", the orders given " + string.Join(", ", turn.Select(i => Names[i])) + ": " + Did(ids) + "; " + Numbers(ids) + "; " + string.Join(" / ", told);
                    }
                    Check(wrong == null, "contract, the late lord: a guard of 800 five hours from a camp of 513, " + string.Join(", ", strengths) + " (" + kind + ") five hours after him, and an army of 3,000 on its way: the three would go together, but none of them with the guard alone, so they aren't left out: they set out with "
                                         + N(all) + " while he stays" + (kind == "relieve" ? "; from the next hours on nothing turns them back, so he goes ahead with his 800" : ", and he stays as long as his going would send them home") + " (" + (wrong ?? "whoever is sent first") + ")");
                }

                // each of the three would go with the guard alone: they are left out from the start
                string other = null;
                foreach (int[] turn in Turns(4))
                {
                    Siege(513);
                    Rider[] r = { R(800, 5, "defend", 1.0 / 0.75), R(500, 9, "relieve", 0.33), R(700, 9.5, "relieve", 0.33), R(1000, 10, "relieve", 0.33) };
                    PartyRow[] p = r.Select(Of).ToArray();
                    Marching(3000, 12.6);
                    Look();
                    int[] ids = new int[4];
                    foreach (int i in turn) ids[i] = Send(p[i], r[i]);
                    Hours(4);
                    if (!ids.All(Rides) || Enumerable.Range(0, 4).Any(i => !Near(Side(ids[i]), i == 0 ? 800 : 800 + r[i].Strength))) other = other ?? "the orders given " + string.Join(", ", turn.Select(i => Names[i])) + ": " + Did(ids) + "; " + Numbers(ids);
                }
                Check(other == null, "contract, the late lord: the same guard, and 500, 700 and 1,000 behind him, each of whom would go with the guard alone: they are left out, he sets out with his 800, and each of them by his own reckoning (" + (other ?? "whoever is sent first") + ")");
            }

            /// <summary>
            /// 900, 100 and 3,000, five hours apart each: the first and the last are strong enough by themselves, but the one between them ties the first to a battle in which an enemy army is
            /// there. He is the one who is left out, and goes all the same, since the others go.
            /// </summary>
            private void LateInTheMiddle()
            {
                string wrong = null;
                foreach (int[] turn in Turns(3))
                {
                    Siege(513);
                    Rider[] r = { R(900, 4, "engage"), R(100, 9), R(3000, 14) };
                    PartyRow[] p = r.Select(Of).ToArray();
                    Marching(611, 11.7);
                    Look();
                    int[] ids = new int[3];
                    foreach (int i in turn) ids[i] = Send(p[i], r[i]);
                    Hours(4);
                    if (!ids.All(Rides) || !Near(Side(ids[0]), 900)) wrong = wrong ?? "the orders given " + string.Join(", ", turn.Select(i => Names[i])) + ": " + Did(ids) + "; " + Numbers(ids);
                }
                Check(wrong == null, "contract, the late lord: 900, 100 and 3,000, 4, 9 and 14 hours from a camp of 513, and an army of 611 there in 12: the one in the middle is left out, the first sets out with his 900, and all three go (" + (wrong ?? "whoever is sent first") + ")");
            }

            /// <summary>Hours later, when somebody is already on his way.</summary>
            private void LateOnTheWay()
            {
                foreach (string kind in new[] { "relieve", "defend", "engage", "own" })
                {
                    // all three ride when the enemy comes into view: the two ride on, without the third
                    Siege(813);
                    Rider[] r = { R(711, 7, kind), R(713, 7.2, kind), R(100, 13) };
                    PartyRow[] p = r.Select(Of).ToArray();
                    Look();
                    int[] ids = r.Select((x, i) => Send(p[i], x)).ToArray();
                    Hours(4);
                    bool rode = ids.All(Rides), turnsBack = kind == "engage";   // the others ride on, a guard at up to even odds (guard.break-off), so whether the third is late for them makes no difference
                    PartyRow army = Marching(611, 15.9);
                    string stopped = null;
                    for (int h = 0; h <= 3; h++)
                    {
                        // an hour nearer each time, the enemy too
                        for (int i = 0; i < 3; i++) Away(p[i], r[i].Hours - h, 50 * i);
                        Away(army, 15.9 - h, 200);
                        Hours(1);
                        if (!Rides(ids[0]) || !Rides(ids[1]) || (turnsBack && (!Near(Side(ids[0]), 1424) || !Near(Side(ids[1]), 1424)))) stopped = stopped ?? h + " hours later: " + Did(ids) + "; " + Numbers(ids);
                    }
                    Check(rode && stopped == null, "together.without-the-late: 711 and 713 (" + kind + ") and one of 100 six hours behind them are all on their way when an enemy of 611 comes into view, too early for the last one's battle: the two ride on, hour after hour" + (turnsBack ? ", and count 1,424" : "") + " ("
                                                   + (rode ? "" : "the three weren't all on their way; ") + (stopped ?? "each hour") + ")");
                }

                // the late one is on his way first, whatever the odds; the others are sent hours later
                foreach (string kind in new[] { "relieve", "defend", "own" })
                {
                    bool turnsBack = false;   // all three ride on with the late one too, a guard at up to even odds
                    Siege(813);
                    Rider[] r = { R(711, 4, kind), R(713, 4.2, kind), R(200, 10, "engage", 0.1) };
                    PartyRow[] p = r.Select(Of).ToArray();
                    Marching(611, 12.9);
                    Look();
                    int late = Send(p[2], r[2]);
                    Hours(2);
                    bool rode = Rides(late);
                    int one = Send(p[0], r[0]), two = Send(p[1], r[1]);
                    Hours(4);
                    Check(rode && Rides(one) && Rides(two) && (!turnsBack || (Near(Side(one), 1424) && Near(Side(two), 1424))), "together.without-the-late: one of 200 is on his way, 10 hours off, whatever the odds; 711 and 713 sent two hours later (" + kind + ") set out without him" + (turnsBack ? ", and count 1,424" : "") + " ("
                                                                                                        + (rode ? "" : "the first isn't as this check means him to be; ") + Did(one, two, late) + "; " + Numbers(one, two) + ")");
                }

                // at his first look, too: strong enough without the one who is on his way, he sets out at once, and the agent is told the number he weighed
                Siege(813);
                PartyRow big = Of(R(1311, 4), 0), small = Of(R(200, 10), 1);
                Marching(611, 12.9);
                Look();
                int behind = Send(small, R(200, 10, "engage", 0.1));
                Hours(2);
                bool onHisWay = Rides(behind);
                Told();
                int id = Send(big, R(1311, 4));
                string told = Told();
                Check(onHisWay && Goes(id) && ReliefBench.Has(told, 1311) && !ReliefBench.Has(told, 1511), "together.without-the-late: one of 200 is on his way, 10 hours off, when 1,311 are sent, strong enough without him: they set out at their first look, and the agent is told 1,311 ("
                                                                                                         + (onHisWay ? "" : "the first isn't as this check means him to be; ") + Did(id, behind) + "; " + told + ")");
            }

            /// <summary>
            /// Made-up sieges with an enemy on his way. The near ones all ask for the same odds, and those behind them for the same or for less. A lord who comes later never makes an earlier
            /// battle worse, so by the entry the most who can go together set out: everyone, or everyone but the last, or but the last two. Each of those left behind goes if he is strong
            /// enough with them for the battle he would come to. How a battle looks is asked of the code itself, of one lord with the strength of all of them who arrives with the last.
            /// </summary>
            private void LateInManySieges()
            {
                var dice = new Random(2412);
                const int All = 30;
                int done = 0, everyone = 0, nobody = 0, some = 0, alone = 0, apart = 0, numbers = 0, after = 0;
                string firstAlone = null, firstApart = null, firstNumber = null;
                for (int tries = 0; done < All && tries < 20000; tries++)
                {
                    float camp = 613 + 50 * dice.Next(12), garrison = dice.Next(3) == 0 ? 200 + 50 * dice.Next(12) : 0, army = 111 + 100 * dice.Next(12);
                    double asks = new[] { 1, 1.25, 1.5, 2 }[dice.Next(4)], less = dice.Next(3) == 0 ? asks : asks * (0.5 + 0.1 * dice.Next(4)), due = 10 + 0.5 * dice.Next(11);
                    int near = 1 + dice.Next(3);
                    bool guards = dice.Next(3) == 0;
                    string Any() => guards ? "defend" : new[] { "relieve", "defend", "own" }[dice.Next(3)];
                    Rider[] lords = Enumerable.Range(0, near).Select(i => R(100 + 25 * dice.Next(33), 4 + 0.2 * dice.Next(6), Any(), asks))
                                              .Concat(Enumerable.Range(0, 1 + dice.Next(near == 3 ? 1 : 2)).Select(i => R(100 + 25 * dice.Next(33), 7 + 0.2 * dice.Next(16), Any(), less))).OrderBy(l => l.Hours).ToArray();

                    // a rough guess first, to leave out quickly the kinds of siege there are enough of
                    int Kind(int k) => k == 0 ? 0 : k == lords.Length ? 1 : 2;
                    bool Enough(int k) => new[] { nobody, everyone, some }[Kind(k)] >= new[] { All / 5, All / 5, All * 3 / 5 }[Kind(k)];
                    double Guess(int n) { double ours = lords.Take(n).Sum(l => l.Strength), theirs = camp + (due <= lords[n - 1].Hours + 5 ? army : 0); return (ours + (ours + garrison > 1.5 * theirs ? garrison : 0)) / theirs; }
                    if (Enough(Enumerable.Range(1, lords.Length).LastOrDefault(n => Guess(n) >= asks))) continue;

                    // what lords of this strength together would weigh, as one who arrives with the last of them; null when minutes would decide it, as a way takes longer at night
                    (double Side, double Odds)? Weighed(double strength, double hours, double bar)
                    {
                        Siege(camp, garrison);
                        PartyRow one = Away(Lord("one", "Gorbag", "orcs", (float)strength), hours, 0), foe = Marching(army, due - 0.8);
                        Look();
                        int ask = Relieve(one, 4);
                        double side = Side(ask), odds = Odds(ask);
                        bool Same() => Near(Side(ask), side) && Near(Odds(ask), odds, 0.01);
                        _hour += 4;
                        bool same = Same();
                        _hour -= 4;
                        Away(foe, due + 0.8, 200);
                        same &= Same();
                        _hour += 4;
                        return !same || !Same() || Math.Abs(odds * bar - 1) < 0.05 ? ((double, double)?)null : (side, odds);
                    }
                    var first = new List<(double Side, double Odds)>();
                    for (int n = 1; n <= lords.Length && first.Count == n - 1; n++)
                        if (Weighed(lords.Take(n).Sum(l => l.Strength), lords[n - 1].Hours, asks) is (double, double) w) first.Add(w);
                    if (first.Count < lords.Length) continue;
                    int go = first.FindLastIndex(w => w.Odds * asks <= 1) + 1;
                    if (Enough(go) || (go == 0 && less < asks) || (go > 0 && go < near)) continue;
                    // would the first turn back for the late ones? A guard on his way does so only for odds clearly worse than his bar, the others never
                    bool turnBack = lords.Take(go).All(l => l.Kind == "defend") && first.Skip(go).All(w => w.Odds * asks > 1.3);
                    if (go > 0 && lords.Length - go > 1 && !turnBack && first.Last().Odds * less < 1.05) continue;   // as in LateHimself: then the late ones may find each other
                    // late ones who would go together without the first may not be left out at the price of one of them (LateButTogether has that case)
                    if (go > 0 && lords.Length - go > 1 && (!(Weighed(lords.Skip(go).Sum(l => l.Strength), lords.Last().Hours, less) is (double, double) late) || late.Item2 * less < 1.05)) continue;
                    var own = new List<(double Side, double Odds)>();
                    foreach (Rider l in lords.Skip(go))
                        if (go == 0) own.Add((0, 9)); else if (Weighed(lords.Take(go).Sum(x => x.Strength) + l.Strength, l.Hours, less) is (double, double) w) own.Add(w);
                    if (own.Count < lords.Length - go) continue;
                    bool[] sets = lords.Select((l, i) => i < go || own[i - go].Odds * less <= 1).ToArray();
                    if (go == 0) nobody++; else if (go == lords.Length) everyone++; else some++;
                    if (sets.Skip(go).Any(x => x)) after++;
                    done++;

                    Siege(camp, garrison);
                    PartyRow[] p = lords.Select(Of).ToArray();
                    Marching(army, due);
                    Look();
                    foreach (int i in Enumerable.Range(0, lords.Length).OrderBy(x => dice.Next())) lords[i].Id = Send(p[i], lords[i]);
                    Hours(4);
                    string Say() => string.Join(", ", lords.Select((l, i) => l + (i < go ? " should go" : sets[i] ? " should go by himself" : " should wait") + (Goes(l.Id) ? ", goes" : ", waits") + " with " + N(Side(l.Id)))) + "; camp " + camp + ", garrison " + garrison + ", an enemy of " + army + " there in " + N(due);
                    bool Counts(int i) => i < go ? turnBack || !sets.Skip(go).Any(x => x) : sets[i];   // as in Late: only where the number still says something
                    bool Same(int i) { var (side, odds) = i < go ? first[go - 1] : own[i - go]; return Near(Side(lords[i].Id), side, 2) && Near(Odds(lords[i].Id), odds, 0.02); }
                    if (lords.Where((l, i) => !sets[i]).Any(l => Goes(l.Id))) { alone++; firstAlone = firstAlone ?? Say(); }
                    if (lords.Where((l, i) => sets[i]).Any(l => !Rides(l.Id))) { apart++; firstApart = firstApart ?? Say(); }
                    else if (Enumerable.Range(0, lords.Length).Any(i => Counts(i) && !Same(i))) { numbers++; firstNumber = firstNumber ?? Say(); }
                }
                string made = "in " + done + " made-up sieges with an enemy on his way (" + everyone + " where all can go together, " + some + " where only the first can, in " + after + " of them with a late one who goes by himself, " + nobody + " where nobody can) ";
                Check(done == All && alone == 0, "together.without-the-late: " + made + "nobody sets out who isn't strong enough with those who go (" + (alone == 0 ? "none" : alone + " sieges with one; the first: " + firstAlone) + ")");
                Check(done == All && apart == 0, "together.without-the-late: " + made + "all who can go together set out, and each late one who is strong enough beside them (" + (apart == 0 ? "all" : apart + " sieges where one stays; the first: " + firstApart) + ")");
                Check(done == All && numbers == 0, "together.without-the-late: " + made + "each who sets out weighs what all of them would as one lord, and not those left behind (" + (numbers == 0 ? "each" : numbers + " sieges with another number; the first: " + firstNumber) + ")");
            }

            private void InTime()
            {
                Apart("together.in-time", "both 7 hours away", 7, 7, true);
                Apart("together.in-time", "7 hours away, the friend 4 and a half hours behind", 7, 11.5, true);
                Apart("together.in-time", "7 hours away, the friend 7 and a half hours behind", 7, 14.5, false);
                Apart("together.in-time", "7 hours away, the friend a day behind", 7, 31, false);
                Apart("together.in-time", "7 hours away, the friend 13 behind, both with join_hours 48", 7, 20, false, 48);
                Apart("together.in-time", "7 hours away, the friend 4 and a half behind, both with join_hours 0", 7, 11.5, true, 0);
                With("HoursBehind", 12, "together.hours-behind: set to 12, a friend 10 hours behind counts", () => Apart("together.hours-behind", "set to 12, the friend 10 hours behind", 7, 17, true));
                With("HoursBehind", 2, "together.hours-behind: set to 2, a friend 4 hours behind doesn't count", () => Apart("together.hours-behind", "set to 2, the friend 4 hours behind", 7, 11, false));

                // it holds both ways: one who is there long before him may have lost his battle by then
                Siege();
                PartyRow first = Away(Lord("fri", "Radbug", "orcs", 1111), 4, 50), last = Away(Lord("rel", "Grishnakh", "orcs", 607), 20, 0);
                int early = Relieve(first), late = Relieve(last);
                Hours(2);
                Check(Goes(early) && !Goes(late) && Near(Side(late), 607), "together.in-time: a friend strong enough alone sets out, 4 hours from the camp: one 20 hours from it doesn't count him, and waits with his own 607 (" + Did(late, early) + "; " + Numbers(late) + ")");

                // three, five hours apart: the first and the last are ten apart, so neither counts the other
                foreach (var (outer, middle, go) in new[] { (500f, 600f, true), (400f, 400f, false) })
                {
                    Siege(1000);
                    PartyRow a = Away(Lord("l0", "Grishnakh", "orcs", outer), 4, 0), b = Away(Lord("l1", "Radbug", "orcs", middle), 9, 50), c = Away(Lord("l2", "Shagrat", "orcs", outer), 14, 100);
                    int[] ids = { Relieve(a), Relieve(b), Relieve(c) };
                    Hours(2);
                    bool numbers = !go || (Near(Side(ids[0]), outer + middle) && Near(Side(ids[1]), 2 * outer + middle) && Near(Side(ids[2]), outer + middle));
                    Check(ids.All(i => Goes(i) == go) && numbers, "together.in-time: " + outer + ", " + middle + " and " + outer + ", 4, 9 and 14 hours from a camp of 1,000: " + (go ? "the first and the last each count only the middle one, 1,100, he counts both, and all set out"
                                                                                                    : "all three are 1,200, but no two within reach of each other are enough, so nobody sets out") + " (" + Did(ids) + "; " + Numbers(ids) + ")");
                }
            }

            private void OneClock()
            {
                // too late by his own pace, or by the way he would really take
                Apart("together.one-clock", "7 hours away, the friend no farther off but at a third of the pace, 13 hours behind", 7, 20, false, null, 1.33f);
                Apart("together.one-clock", "7 hours away, the friend 8 in a straight line but 26 by the way he walks", 7, 8, false, null, 4, f => LongWay(f, 26));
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
            /// defenders, asked for all of them once; again, until nobody is taken out. Null when a number is too close to call.
            /// </summary>
            private static HashSet<Come> WhoSetsOut(List<Come> lords, double camp, double inside)
            {
                var set = new HashSet<Come>(lords.Where(l => l.Can));
                for (bool again = true; again;)
                {
                    again = false;
                    foreach (Come l in set.ToList())
                    {
                        double ours = set.Where(o => Math.Abs(o.Hours - l.Hours) <= 6).Sum(o => o.Strength);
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
                const int All = 150;
                int done = 0, some = 0, none = 0, all = 0, alone = 0, left = 0;
                string firstAlone = null, firstLeft = null;
                for (int tries = 0; done < All && tries < 20000; tries++)
                {
                    float garrison = dice.Next(3) == 0 ? 0 : 200 + 50 * dice.Next(17);
                    var lords = new List<Come>();
                    for (int i = 0, n = 2 + dice.Next(3); i < n; i++)
                    {
                        string kind = new[] { "relieve", "relieve", "relieve", "relieve", "engage", "own", "guard", "hungry", "late", "late" }[dice.Next(10)];
                        lords.Add(new Come { Name = names[i], Kind = kind, Strength = 150 + 25 * dice.Next(33), StrikeAt = kind == "own" ? 1 : kind == "engage" ? 1 / 1.5 : asks[dice.Next(asks.Length)], Hours = (kind == "late" ? 20 : 7) + 0.75 * i, Can = kind != "guard" && kind != "hungry" });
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
                    for (int i = 0; i < lords.Count; i++) if (lords[i].Kind == "hungry") _parties.First(p => p.Id == "p_l" + i).FoodDays = 1;
                    Look();
                    foreach (int i in Enumerable.Range(0, lords.Count).OrderBy(x => dice.Next()))
                    {
                        Come l = lords[i];
                        PartyRow p = _parties.First(x => x.Id == "p_l" + i);
                        l.Id = l.Kind == "guard" ? Guard(p, 0.1) : l.Kind == "engage" ? Order(p, "engage", null, dice.Next(2) == 0 ? Leader : Second)
                             : l.Kind == "own" ? Order(p, "camp_breaker", Castle, null, OwnOrder("hold", "fight_odds(besieger(at)) <= 1")) : Relieve(p, l.StrikeAt);
                    }
                    Hours(2);
                    string Say() => string.Join(", ", lords.Select(l => l.Name + " " + l.Strength + " (" + l.Kind + (l.Kind == "relieve" || l.Kind == "late" ? " at " + N(l.StrikeAt) + " times" : "") + ") " + (go.Contains(l) ? "should go" : "should stay") + (Goes(l.Id) ? ", goes" : ", stays"))) + "; garrison " + garrison;
                    // one sent with engage sets out whatever the odds, and breaks off after an hour: that is his own order's doing, but nobody may have counted on him
                    if (lords.Any(l => !go.Contains(l) && l.Kind != "engage" && Goes(l.Id))) { alone++; firstAlone = firstAlone ?? Say(); }
                    if (lords.Any(l => go.Contains(l) && !Goes(l.Id))) { left++; firstLeft = firstLeft ?? Say(); }
                }
                Check(done == All && alone == 0, "together.only-who-goes: in " + done + " made-up sieges with two to four lords nobody sets out who isn't strong enough with those who come (" + (alone == 0 ? "none" : alone + " sieges with one; the first: " + firstAlone) + ")");
                Check(done == All && left == 0, "together.same-battle: in the same sieges everybody who is strong enough with those who come sets out within two hours (" + (left == 0 ? "all" : left + " sieges where one stays; the first: " + firstLeft) + ")");
            }

            /// <summary>
            /// A battle with the human player is fought on the spot, whoever is still on the way, so at a camp he leads himself every number stays what it was before the unit: pinned here to
            /// the code of battle-discovery, Dec 24, 2026.
            /// </summary>
            private void LedByTheHuman()
            {
                // he may close in on the player first and strike from there: that is setting out too
                bool Strikes(int id) => Goes(id) || Run(id)?.CloseOn == Leader;
                void Led(string what, float garrison, float inside, Action more, Func<int[]> orders, params (double Side, double Odds, double Relief, bool Strikes)[] pinned)
                {
                    Siege(1013, garrison, inside);
                    _human = true;
                    more?.Invoke();
                    Look();
                    int[] ids = orders();
                    Hours(2);
                    string Say(double side, double odds, double relief, bool strikes) => N(side) + " at odds " + N(odds) + ", relief_strength " + N(relief) + (strikes ? ", strikes" : ", waits");
                    Check(ids.Select((id, i) => Near(Side(id), pinned[i].Side) && Near(Odds(id), pinned[i].Odds, 0.005) && Near(Relief(id), pinned[i].Relief) && Strikes(id) == pinned[i].Strikes).All(x => x),
                          "contract, a camp led by the human player as before: " + what + ": " + string.Join("; ", pinned.Select(p => Say(p.Side, p.Odds, p.Relief, p.Strikes))) + " (now " + string.Join("; ", ids.Select(id => Say(Side(id), Odds(id), Relief(id), Strikes(id)))) + ")");
                }
                PartyRow R(float strength, double hours) => Away(Lord("rel", "Grishnakh", "orcs", strength), hours, 0);
                PartyRow F(float strength, double hours) => Away(Lord("fri", "Radbug", "orcs", strength), hours, 50);
                Led("607 and 611 sent to relieve the place, 7 and 8 hours away", 0, 0, null, () => { PartyRow r = R(607, 7), f = F(611, 8); return new[] { Relieve(r), Relieve(f) }; }, (607, 1.67, 607, false), (611, 1.66, 611, false));
                Led("1,107 and 1,111 sent to relieve the place, 7 and 8 hours away", 0, 0, null, () => { PartyRow r = R(1107, 7), f = F(1111, 8); return new[] { Relieve(r), Relieve(f) }; }, (1107, 0.92, 1107, true), (1111, 0.91, 1111, true));
                Led("607 and 611 sent to relieve the place, side by side", 0, 0, null, () => { PartyRow r = R(607, 7), f = F(611, 8); f.X = r.X + 1; f.Y = r.Y + 1; return new[] { Relieve(r), Relieve(f) }; }, (1218, 0.83, 607, true), (1218, 0.83, 611, true));
                Led("607 and 611 sent at the player, 3 hours away", 0, 0, null, () => { PartyRow r = R(607, 3), f = F(611, 3); return new[] { Order(r, "engage", null, Leader, null, ("give_up_odds", 3)), Order(f, "engage", null, Leader, null, ("give_up_odds", 3)) }; }, (1218, 0.83, 607, true), (1218, 0.83, 611, true));
                Led("713 sent to relieve the place, 907 inside", 600, 307, null, () => new[] { Relieve(R(713, 7)) }, (713, 1.42, 1620, false));
                Led("1,207 sent to relieve the place, another enemy of 809 six hours from the camp", 0, 0, () => Away(Lord("help", "Halbarad", "player_k", 809), 6, 200), () => new[] { Relieve(R(1207, 7)) }, (1207, 0.84, 1207, true));
                Led("1,207 sent to relieve the place, another enemy of 809 two units from the player", 0, 0, () => { PartyRow p = Lord("help", "Halbarad", "player_k", 809); p.X = 103; p.Y = 102; _parties.Add(p); }, () => new[] { Relieve(R(1207, 7)) }, (1207, 1.51, 1207, false));
                Led("a guard of 907 who strikes at 90% and one of 1,507", 0, 0, null, () => { PartyRow r = R(907, 7), f = F(1507, 8); return new[] { Guard(r, 0.9), Guard(f, 0.9) }; }, (907, 1.12, 907, false), (1507, 0.67, 1507, true));

                Led("711 and 713 sent at the player, 3 hours away, one of 100 six hours behind them, and an enemy of 611 on his way", 0, 0, () => { Camp(813); Marching(611, 11.9); }, () => new[] { R(711, 3), F(713, 3.2), Away(Lord("third", "Shagrat", "orcs", 100), 9, 100) }.Select(p => Order(p, "engage", null, Leader, null, ("give_up_odds", 10))).ToArray(), (1424, 0.571, 711, true), (1424, 0.571, 713, true), (1524, 0.533, 100, true));
                // what the agent is told, and the numbers about the other lord of his camp
                Siege(1013, 600, 307);
                _human = true;
                PartyRow m = R(713, 7);
                Look();
                Told();
                int him = Relieve(m);
                string told = Told();
                Hours(1);
                Check(ReliefBench.Has(told, 713) && ReliefBench.Has(told, 1013) && !ReliefBench.Has(told, 1620) && ReliefBench.Share(told, 1.42), "contract, a camp led by the human player as before: 713 outside and 907 inside: the agent is told 713 against 1,013, 142% (" + told + ")");
                Check(Near(Side(him, Second), 1620) && Near(Odds(him, Second), 0.625, 0.005), "contract, a camp led by the human player as before: asked about the other lord of his camp, our side is 1,620 at odds 0.63 (now " + N(Side(him, Second)) + " at " + N(Odds(him, Second)) + ")");

                // the player's party leads the camp, but the game plays it: a camp like any other, where the unit's rules hold
                Siege();
                _human = false;
                PartyRow easy = R(607, 7), strict = F(611, 8);
                Look();
                int goes = Relieve(easy), stays = Relieve(strict, 2);
                Hours(3);
                Check(!Goes(goes) && !Goes(stays) && Near(Side(goes), 607), "contract, a camp led by the human player: when nobody plays his party himself it is a camp like any other: 611 want double, so they stay, and 607 don't count them (" + Did(goes, stays) + "; " + Numbers(goes, stays) + ")");
                Siege();
                _human = false;
                PartyRow a = R(607, 7), b = F(611, 8);
                Look();
                int one = Relieve(a), two = Relieve(b);
                Hours(2);
                Check(Goes(one) && Goes(two) && Near(Side(one), 1218) && Near(Side(two), 1218), "contract, a camp led by the human player: when nobody plays his party himself it is a camp like any other: 607 and 611 count each other and set out (" + Did(one, two) + "; " + Numbers(one, two) + ")");
            }

            /// <summary>Everywhere but at the siege of a castle or town of ours, the same three questions have the answers they had before the unit (its contract, Where it holds).</summary>
            private void Elsewhere()
            {
                void Same(string what, int id, string foe, double side, double odds, string holding = null, string by = "contract, everywhere else as before")
                {
                    double relief = holding == null ? double.NaN : Ask(id, "relief_strength", holding);
                    Check(Near(Side(id, foe), side) && Near(Odds(id, foe), odds, 0.005) && (holding == null || Near(relief, side)), by + ": " + what + ": " + N(side) + " at odds " + N(odds)
                          + " (now " + N(Side(id, foe)) + " at " + N(Odds(id, foe)) + (holding == null ? "" : ", relief_strength " + N(relief)) + ")");
                }
                // in the open field, at an enemy with another near him, and three lords sent at him 5, 11 and 40 hours away: join_hours says which enemies count, never who of ours comes in time
                foreach (var (join, side, odds) in new[] { (0.0, 1218.0, 907 / 1218.0), (8.0, 1218.0, 0.918), (48.0, 1218.0, 0.918) })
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
                    Same("a fight in the field with join_hours " + join, ids[2], "p_foe", side, odds, null, "orders.our-side, orders.join-hours");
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
