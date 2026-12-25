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
        /// The unit order-besiege (ontology/units.yaml): a lord besieges an enemy castle or town. Written from the unit's entries and its contract alone, without seeing the order built from
        /// them; each check begins with the id of the entry it tests. In the first half the order runs on a made-up world through Runner, with the game's thread replaced by catchers: a check
        /// looks at the moves the lord is given, at the storm rule and the engine rule the camp gets, at how the order ends and at the names in the messages, never at their wording or at the
        /// names of the order's own steps. The second half asks the two plain functions for the engines and the storm. What holds under any order isn't tested here: nobody is in a fight that
        /// could be helped, everybody has food for a month, and what becomes of a lord after the ending is left to the runner.
        /// </summary>
        private static void OrderBesiegeTests(string root)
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
                Brain.Reset("smoketest-besiege", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "besiege_orcs"), "live", "all") }, null);
                Runner.Reset();
                new BesiegeBench().Run();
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
            BesiegeDrillTests();
            BesiegeStormsTests();
            BesiegeStandingTests();
            BesiegeDeciderTests();
        }

        /// <summary>Grishnakh, 1,000 strong, besieges Dale, an hour at a time. He is where the check puts him, and a camp stands when the check sets it up: his moves are orders, nobody rides by himself here.</summary>
        private sealed class BesiegeBench
        {
            private const string Dale = "town_dale", West = "castle_west", Far = "castle_far", Fornost = "castle_men";
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            private readonly Dictionary<string, StormRule> _storm = new Dictionary<string, StormRule>();
            private readonly Dictionary<string, DrillRule> _drill = new Dictionary<string, DrillRule>();
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly Dictionary<string, string> _holder = new Dictionary<string, string>();
            private readonly HashSet<string> _shut = new HashSet<string>();   // castles and towns of ours an enemy besieges, who isn't about himself
            private Action<Snapshot> _more;   // what else is so in the world of this check
            private SiegeRow _siege;
            private double _hour = 440000;
            private float _garrison, _militia;
            private int _id = 24000, _read;
            private bool _seen, _peace;
            private PartyRow _me;

            // ---------- the world ----------

            // Dale is far from everything else in the made-up world. A lord of speed 4 covers 3.3 units an hour, a little less from ten at night till two: West Keep is ten to twelve hours from
            // Dale and Far Keep eighteen to twenty, so nothing here hangs on the hour of the day.
            private const float DaleX = 400, DaleY = 400, WestX = 365, FarX = 340;

            private static PartyRow Lord(string id, string name, string faction, double strength, double x, double y) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = (int)strength, SizeLimit = (int)strength, Strength = (float)strength, Speed = 4, FoodDays = 30, Gold = 5000,
                X = (float)x, Y = (float)y, Doing = "Hold", Spottable = true, Morale = 80
            };

            private PartyRow Put(PartyRow p) { _parties.Add(p); _seen = false; return p; }
            private PartyRow Ours(string id, string name, double strength, double x, double y) => Put(Lord(id, name, "orcs", strength, x, y));
            private PartyRow Enemy(string id, string name, double strength, double x, double y) => Put(Lord(id, name, "player_k", strength, x, y));

            /// <summary>Halbarad, so strong and so far east of Dale, comes to its relief.</summary>
            private PartyRow Relief(double strength, double away = 40) => Heads(Enemy("relief", "Halbarad", strength, DaleX + away, DaleY));

            private static PartyRow Heads(PartyRow p) { p.Doing = "DefendSettlement"; p.TargetSettlement = Dale; return p; }
            private static void Is(PartyRow p, double strength) { p.Strength = (float)strength; p.Men = p.SizeLimit = (int)strength; }

            /// <summary>He leads an army of that strength in all, of which his own men are a third.</summary>
            private static void LeadsArmy(PartyRow p, double strength)
            {
                p.Strength = (float)(strength / 3);
                p.ArmyLeader = p.Id;
                p.ArmyMen = (int)strength;
                p.ArmyParties = 3;
                p.ArmyStrength = (float)strength;
            }

            private static SettlementRow Fort(string id, string name, string kind, string faction, double x, double garrison) => new SettlementRow
            {
                Id = id, Name = name, Kind = kind, Faction = faction, X = (float)x, Y = DaleY, Garrison = (int)garrison, GarrisonStrength = (float)garrison, WallLevel = 1
            };

            private Snapshot Picture()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-besiege";
                Add(s, Fort(Dale, "Dale", "town", "player_k", DaleX, _garrison));
                s.SettlementById[Dale].Militia = (int)_militia;
                s.SettlementById[Dale].MilitiaStrength = _militia;
                Add(s, Fort(West, "West Keep", "castle", "orcs", WestX, 500));
                Add(s, Fort(Far, "Far Keep", "castle", "orcs", FarX, 2000));
                s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" }, Allies = { "orcs" } };
                s.FactionNames["dg"] = "Dol Guldur";
                s.Factions["orcs"].Allies.Add("dg");
                s.Factions["player_k"].AtWar.Add("dg");
                _more?.Invoke(s);
                foreach (KeyValuePair<string, string> h in _holder) s.SettlementById[h.Key].Faction = h.Value;
                foreach (string h in _shut) s.SettlementById[h].BesiegedBy = "player_k";
                if (_siege != null)
                {
                    s.SettlementById[Dale].Besieger = _siege.Besieger;
                    s.SettlementById[Dale].BesiegedBy = _siege.BesiegerFaction;
                    _siege.Attackers = _parties.Where(p => p.Besieging == Dale).Sum(p => p.Strength);
                    _siege.AttackerMen = (int)_siege.Attackers;
                    s.Sieges.Add(_siege);
                }
                if (_peace)
                {
                    s.HostileToWatched.Remove("player_k");
                    s.HostileToPlayer.Remove("orcs");
                    s.Factions["orcs"].AtWar.Remove("player_k");
                    s.Factions["player_k"].AtWar.Remove("orcs");
                }
                return s;
            }

            private World Now() => Runner.WorldFor(Picture());

            /// <summary>Six in the morning of a day long after the last, and only Grishnakh about, close to the walls of Dale unless the check says otherwise.</summary>
            private PartyRow Fresh(double x = 396)
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;
                _parties.Clear();
                _holder.Clear();
                _shut.Clear();
                _storm.Clear();
                _drill.Clear();
                _more = null;
                _siege = null;
                _garrison = 10;
                _militia = 0;
                _peace = false;
                _me = Ours("me", "Grishnakh", 1000, x, DaleY);
                return _me;
            }

            private void Look()
            {
                Diag.Hours = _hour;
                Brain.Decide(Picture());
                _seen = true;
            }

            private void Hours(int n, Action each = null) { for (; n > 0; n--) { _hour++; each?.Invoke(); Look(); } }

            /// <summary>Hours pass until it is so; how many it took (-1: it never was within so many).</summary>
            private int Until(Func<bool> so, int most, Action each = null)
            {
                for (int n = 0; ; n++)
                {
                    if (so()) return n;
                    if (n == most) return -1;
                    Hours(1, each);
                }
            }

            private static void At(PartyRow p, double x, string inside = null) { p.X = (float)x; p.Y = DaleY; p.InSettlement = inside; }

            /// <summary>Put due west (-1) or east (1) of Dale, so far off that he needs that many hours to it by the march clock, whatever the time of day.</summary>
            private void Off(PartyRow p, double hours, int side)
            {
                double near = 0, far = 12 * hours;
                for (int i = 0; i < 16; i++)
                {
                    double d = (near + far) / 2;
                    At(p, DaleX + side * d);
                    if (Now().HoursTo(p, DaleX, DaleY) < hours) near = d; else far = d;
                }
            }

            private static ToolOrder Order(PartyRow lord, string[] lords, JObject next, (string Name, double Value)[] settings, string at = Dale)
            {
                var o = new ToolOrder { Tool = "besiege", Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = at, Then = next };
                if (lords != null) o.Lords.AddRange(lords);
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                // the agent hears of the relief itself only in the checks about that: five times our side is the highest bar there is
                if (!o.Settings.ContainsKey("relief_ratio")) o.Settings["relief_ratio"] = 5;
                return o;
            }

            private int Give(PartyRow lord, ToolOrder o)
            {
                if (!_seen) Look();   // an order begins at once only for a lord the realm has seen where he stands
                if (lord == _me) { Told(); _moves.Clear(); }
                Runner.Start(++_id, o);
                return _id;
            }

            private int Besiege(params (string Name, double Value)[] settings) => Give(_me, Order(_me, null, null, settings));
            private int Also(PartyRow lord, params (string Name, double Value)[] settings) => Give(lord, Order(lord, null, null, settings));

            /// <summary>Our camp stands before Dale from this hour on, that lord its leader and the others in it. Its preparations take 200 hours, so nobody thinks of a storm yet.</summary>
            private void Camp(PartyRow leader, params PartyRow[] others)
            {
                foreach (PartyRow p in others.Concat(new[] { leader })) Joins(p);
                _siege = new SiegeRow
                {
                    Settlement = Dale, Besieger = leader.Id, BesiegerFaction = leader.Faction, StartHours = _hour, Prep = 0, PrepRate = 0.005f, WallLevel = 1, Advantage = 1, Defenders = 100, DefenderMen = 100, AttackerMorale = 80,
                    WallSections = new List<float> { 1, 1 }, WallSectionHp = 1000
                };
            }

            private static void Joins(PartyRow p) { At(p, 397); p.Besieging = p.TargetSettlement = Dale; p.Doing = "BesiegeSettlement"; }
            private static void Leaves(PartyRow p) { p.Besieging = p.TargetSettlement = null; p.Doing = "Hold"; }
            private void NoCamp() { _siege = null; foreach (PartyRow p in _parties.Where(p => p.Besieging == Dale)) Leaves(p); }

            /// <summary>Told to besiege Dale, he set out for the walls, and our camp has stood three hours now under him, others with him. What was told so far no longer counts.</summary>
            private int Camped(PartyRow[] others = null, params (string Name, double Value)[] settings)
            {
                int id = Besiege(settings);
                if (Until(() => Besieges(id), 3) < 0) return id;
                Camp(_me, others ?? new PartyRow[0]);
                Hours(3);
                Told();
                return id;
            }

            /// <summary>He is in Shagrat's camp of 3,000, who has an order of his own only if the check gives him one.</summary>
            private int InShagrats(out PartyRow shagrat, params (string Name, double Value)[] settings)
            {
                shagrat = Ours("shagrat", "Shagrat", 3000, 397, DaleY);
                Camp(shagrat);
                Look();
                int id = Besiege(settings);
                if (Until(() => Besieges(id), 3) < 0) return id;
                Joins(_me);
                Hours(3);
                Told();
                return id;
            }

            /// <summary>The camp could storm: both stretches of wall are down, and its preparations are done, or will be in so many hours.</summary>
            private void Ready(double prepared = 0, int defenders = 300)
            {
                _siege.Prep = prepared == 0 ? 1 : 0;
                _siege.PrepRate = prepared == 0 ? 0 : (float)(1 / prepared);
                _siege.WallsDown = true;
                _siege.WallShare = 0;
                _siege.WallSections = new List<float> { 0, 0 };
                _siege.Defenders = _siege.DefenderMen = defenders;
            }

            /// <summary>A storm begun now, run ahead as the realm itself does it.</summary>
            private World.StormCheckResult Ahead() => Now().StormCheck(Dale);

            /// <summary>The strength from which that enemy, where he stands, would beat a storm or leave us less than that share of our men, by the realm's own reckoning.</summary>
            private double Turns(PartyRow foe, double share)
            {
                double few = 0, many = 30000, was = foe.Strength;
                for (int i = 0; i < 18; i++)
                {
                    double x = (few + many) / 2;
                    Is(foe, x);
                    if (Ahead().Clear(share)) few = x; else many = x;
                }
                Is(foe, was);
                return many;
            }

            private static JObject Next => JObject.Parse("{\"do\":\"patrol\",\"at\":\"castle_two\"}");

            // ---------- what came of it ----------

            /// <summary>What the orders told the agent since the last look, a message each, and who by.</summary>
            private List<KeyValuePair<string, string>> ToldBy()
            {
                Files.FlushAll();
                string all = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl"));
                string fresh = all.Length > _read ? all.Substring(_read) : "";
                _read = all.Length;
                return fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Where(j => (string)j["kind"] == "tool").Select(j => new KeyValuePair<string, string>((string)j["party"], (string)j["text"])).ToList();
            }

            /// <summary>What Grishnakh's order told.</summary>
            private List<string> Told() => ToldBy().Where(t => t.Key == null || _me == null || t.Key == _me.Id).Select(t => t.Value).ToList();

            private static bool Names(string told, params string[] names) => names.All(n => told.IndexOf(n, StringComparison.Ordinal) >= 0);
            private static bool Once(List<string> told, params string[] names) => told.Count == 1 && Names(told[0], names);
            private static string Say(IEnumerable<string> told) => told.Any() ? "told: " + string.Join(" / ", told) : "told nothing";
            private static ToolInstance Run(int id) => Runner.All().FirstOrDefault(t => t.Id == id);

            /// <summary>Is that strength in the message, as a number or as a share of our side in percent?</summary>
            private static bool Gives(List<string> told, double strength, double side) =>
                told.Any(t => Names(t, strength.ToString("#,0", CultureInfo.InvariantCulture)) || Names(t, strength.ToString("0", CultureInfo.InvariantCulture)) || Names(t, Math.Round(100 * strength / side) + "%"));

            /// <summary>How the order ended, as its last step says: free, fail, stop or hold (null: it goes on).</summary>
            private static string End(int id)
            {
                ToolInstance t = Run(id);
                if (t == null) return "dropped";
                return !t.Finished ? null : t.State != null && t.Def.States.TryGetValue(t.State, out StateDef s) && s.End != null ? s.End : "stopped by the runner";
            }

            /// <summary>The holding its last step names for the guard he goes on afterwards (null: none, so the runner takes the nearest).</summary>
            private string GuardAt(int id)
            {
                ToolInstance t = Run(id);
                string text = t?.Def?.Json == null || t.State == null ? null : (string)JObject.Parse(t.Def.Json)["states"]?[t.State]?["guard_at"];
                return text == null ? null : Expr.Parse(text).Eval(Runner.ScopeOf(id, Now())) as string;
            }

            /// <summary>What the agent was told by the hour in which the order ended, if it did within so many hours. Later words are no longer this order's.</summary>
            private List<string> ToldAtEnd(int id, int most) { Until(() => !Goes(id), most); return Told(); }

            private static bool Goes(int id) => End(id) == null;
            private IEnumerable<Move> Of(int id) => _moves.Where(m => m.Key == id).Select(m => m.Value);
            private Move Last(int id) => Of(id).LastOrDefault();
            private bool Besieges(int id) => Goes(id) && Last(id).Verb == "besiege" && Last(id).Place == Dale;
            private bool Marches(int id) => Goes(id) && Last(id).Verb == "near" && Last(id).Place == Dale;
            private bool Waits(int id) => Goes(id) && (Last(id).Verb == "near" && Last(id).Place == Dale || Last(id).Verb == "hold");
            private bool Withdraws(int id, string place) => Goes(id) && Last(id).Verb == "enter" && Last(id).Place == place;
            private bool Holds(int id) => Goes(id) && Last(id).Verb == "hold";
            private bool Ever(int id, string verb) => Of(id).Any(m => m.Verb == verb);
            private static string Show(Move m) => m.Verb + " " + (m.Party ?? m.Place ?? "");

            private string Did(int id)
            {
                var shown = new List<string>();
                foreach (Move m in Of(id)) if (shown.Count == 0 || shown[shown.Count - 1] != Show(m)) shown.Add(Show(m));
                if (shown.Count > 9) shown = shown.Take(4).Concat(new[] { "..." }).Concat(shown.Skip(shown.Count - 4)).ToList();
                return (shown.Count == 0 ? "no move" : string.Join("; ", shown)) + "; " + (Goes(id) ? "goes on" : "ended as " + End(id) + (GuardAt(id) is string g ? ", guard at " + g : ""));
            }

            private StormRule Storm(PartyRow p = null) => _storm.TryGetValue((p ?? _me).Id, out StormRule r) ? r : null;
            private DrillRule Drill(PartyRow p = null) => _drill.TryGetValue((p ?? _me).Id, out DrillRule r) ? r : null;
            private bool AtOnce(PartyRow p = null) => Storm(p)?.Now == true;
            private bool Held(PartyRow p = null) => Storm(p)?.Hold == true;
            private string Rule(PartyRow p = null) => "the camp's storm rule: " + (Storm(p) == null ? "none" : Storm(p).ToString());

            private static string N(double d) => d.ToString("#,0.##", CultureInfo.InvariantCulture);
            private static (string, double)[] S(params (string, double)[] settings) => settings;
            private static string With((string Name, double Value)[] settings) => settings.Length == 0 ? "" : "with " + string.Join(" and ", settings.Select(s => s.Name + " " + N(s.Value))) + ", ";

            public void Run()
            {
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => { };
                Runner.ThenSink = (id, then) => { };
                Runner.StormSink = (party, r) => { if (party != null) _storm[party] = r; };
                Runner.DrillSink = (party, r) => { if (party != null) _drill[party] = r; };
                Shape();
                Gather();
                InCampAlready();
                Warned();
                HoldsOff();
                TellsOfRelief();
                TellsWhatCounts();
                TellsAgain();
                WithdrawWhen();
                WithdrawWhatCounts();
                WithdrawWhere();
                OtherRefuge();
                NotTooEarly();
                NoLeaving();
                StormAtBar();
                GuardHolds();
                GuardWhen();
                GuardStands();
                AsksFirst();
                AskedAgain();
                EnginesHold();
                LeaderDecides();
                WhoDecides(false);
                Unled(false);
                GuardGoesOn();
                bool was = LeaderlessDecides;
                Check(!was, "besiege.leaderless: it is a proposal, so its setting is off unless I switch it on");
                LeaderlessDecides = true;
                try { Leaderless(); WhoDecides(true); Unled(true); GuardGoesOn(); }
                finally { LeaderlessDecides = was; }
                RulesHandedOn();
                Slow();
                Ends();
                SavedAndLoaded();
                AfterALoad();
            }

            /// <summary>The contract's table, and the settings' values and limits.</summary>
            private void Shape()
            {
                ToolDef d = Library.Get("besiege");
                Check(d != null && d.Valid && d.Kind == "tool" && d.At == "enemy_fort" && d.Lords && d.Target == null, "contract: besiege is an order of the kind tool, given at an enemy castle or town, with the lords he waits for ("
                      + (d == null ? "there is none" : d.Kind + ", " + (d.At ?? "nothing") + ", " + (d.Lords ? "lords" : "no lords") + (d.Valid ? "" : "; " + string.Join("; ", d.Problems))) + ")");
                if (d == null) return;
                var options = new (string Entry, string Name, double Value, double Min, double Max)[]
                {
                    ("besiege.wait-hours", "wait_hours", 24, 0, 96), ("besiege.tell-at", "relief_ratio", 1, 0.2, 5), ("besiege.relief-radius", "relief_radius", 15, 3, 50), ("besiege.storm", "storm", 3, 0, 3), ("besiege.engines", "engines", 1, 0, 2),
                    ("besiege.trebuchets", "trebuchets", 4, 1, 4), ("besiege.fire", "fire", 1, 0, 1), ("besiege.storm-engines", "storm_engines", 1, 0, 7), ("besiege.storm-ratio", "storm_ratio", 0, 0, 20), ("besiege.guard-share", "storm_guard", 0.25, 0, 0.9),
                    ("besiege.whole-realm", "storm_whole_realm", 0, 0, 2), ("besiege.storm-at", "storm_on_relief", 0, 0, 10), ("besiege.withdraw-at", "withdraw_on_relief", 0, 0, 10), ("besiege.relief-hours", "relief_hours", 0, 0, 96)
                };
                string[] own = d.Settings.Keys.Where(k => !Library.Shared(k)).OrderBy(k => k).ToArray();
                Check(own.SequenceEqual(options.Select(x => x.Name).OrderBy(k => k)), "contract: besiege has the options of the contract's table and no others of its own (" + string.Join(", ", own) + ")");
                foreach (var x in options)
                {
                    d.Settings.TryGetValue(x.Name, out SettingDef s);
                    Check(s != null && Near(s.Default, x.Value) && Near(s.Min, x.Min) && Near(s.Max, x.Max), x.Entry + ": the option " + x.Name + " is " + N(x.Value) + " unless the order says otherwise, from " + N(x.Min) + " to " + N(x.Max)
                          + " (" + (s == null ? "there is none" : N(s.Default) + ", " + N(s.Min) + " to " + N(s.Max)) + ")");
                }
                d.Settings.TryGetValue("join_hours", out SettingDef join);
                Check(join != null && Near(join.Default, 8) && Near(join.Min, 0) && Near(join.Max, 96), "orders.join-hours: besiege has it too, 8 hours, from 0 to 96 (" + (join == null ? "there is none" : N(join.Default) + ", " + N(join.Min) + " to " + N(join.Max)) + ")");
            }

            private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;

            // ---------- before the camp stands ----------

            private void Gather()
            {
                // nobody to wait for: he marches close and besieges
                Fresh(370);
                int id = Besiege();
                bool marches = Marches(id);
                Hours(4, () => At(_me, _me.X + 3));
                marches &= Marches(id) && !Ever(id, "besiege");
                At(_me, 396);
                int n = Until(() => Besieges(id), 3);
                List<string> told = Told();
                Check(marches && n >= 0 && told.Count == 0, "besiege.gathers: the order names no lords: he marches to Dale, besieges it once he is there, and nobody is told anything (" + Did(id) + "; " + Say(told) + ")");

                // somebody who doesn't come
                foreach (var set in new[] { S(), S(("wait_hours", 0)), S(("wait_hours", 10)), S(("wait_hours", 48)) })
                {
                    int wait = set.Length == 0 ? 24 : (int)set[0].Item2;
                    Fresh();
                    PartyRow radbug = Ours("radbug", "Radbug", 800, 300, DaleY);
                    id = Give(_me, Order(_me, new[] { radbug.Id }, null, set));
                    bool waits = true;
                    for (int h = 0; h < wait - 1; h++) { waits &= Waits(id) && !Ever(id, "besiege"); Hours(1); }
                    List<string> early = wait == 0 ? new List<string>() : Told();   // told too soon
                    n = Until(() => Besieges(id), 3);
                    Hours(6);
                    told = Told();
                    Check(waits && early.Count == 0 && n >= 0 && Besieges(id) && told.Count == 1 && (Names(told[0], "Radbug") || told[0].Contains("0 of 1") && Names(told[0], "Dale")), (set.Length == 0 ? "besiege.gathers: " : "besiege.wait-hours: " + With(set)) + "Radbug, named in the order, doesn't come: he " + (wait == 0 ? "besieges at once" : "waits near Dale for " + wait + " hours and then besieges")
                          + ", and the agent is told once that not everybody came (" + (waits ? "" : "didn't wait; ") + (early.Count == 0 ? "" : early.Count + " told before; ") + (n < 0 ? "not in time; " : "") + Did(id) + "; " + Say(told) + ")");
                }

                // the wait begins when he is there, not when he sets out
                Fresh(370);
                PartyRow late = Ours("radbug", "Radbug", 800, 300, DaleY);
                id = Give(_me, Order(_me, new[] { late.Id }, null, S(("wait_hours", 12))));
                Hours(9, () => At(_me, _me.X + 2.9));
                bool still = true;
                for (int h = 0; h < 11; h++) { still &= Waits(id) && !Ever(id, "besiege"); Hours(1); }
                n = Until(() => Besieges(id), 3);
                Check(still && n >= 0, "besiege.gathers: with wait_hours 12, he needs nine hours to Dale: the twelve hours run from when he is there, not from when he sets out (" + (still ? "" : "besieged too early; ") + (n < 0 ? "didn't besiege in time; " : "") + Did(id) + ")");

                // how near counts as there
                foreach (double off in new[] { 5.5, 6.5 })
                {
                    Fresh();
                    PartyRow radbug = Ours("radbug", "Radbug", 800, DaleX - off, DaleY);
                    id = Give(_me, Order(_me, new[] { radbug.Id }, null, S()));
                    Hours(4);
                    told = Told();
                    Check((off < 6 ? Besieges(id) : Waits(id) && !Ever(id, "besiege")) && told.Count == 0, "besiege.close: Radbug, whom he waits for, stands " + off + " from Dale: he " + (off < 6 ? "is there, and the siege begins" : "isn't there yet, so the siege waits") + ", and nobody is told anything ("
                          + Did(id) + "; " + Say(told) + ")");
                }

                // he comes in time
                Fresh();
                late = Ours("radbug", "Radbug", 800, 360, DaleY);
                PartyRow also = Ours("lugdush", "Lugdush", 500, 370, DaleY);
                id = Give(_me, Order(_me, new[] { late.Id, also.Id }, null, S()));
                Hours(5);
                At(late, 396);
                Hours(5);
                bool one = Waits(id) && !Ever(id, "besiege");
                At(also, 396);
                n = Until(() => Besieges(id), 2);
                Hours(20);
                told = Told();
                Check(one && n >= 0 && told.Count == 0, "besiege.gathers: Radbug comes after five hours and Lugdush after ten: he besieges as soon as both are there, and nobody is told anything (" + (one ? "" : "didn't wait for the second; ") + Did(id) + "; " + Say(told) + ")");
            }

            private void InCampAlready()
            {
                foreach (string how in new[] { "his own camp", "Shagrat's camp", "his own camp, which the realm's last picture doesn't show yet" })
                {
                    Fresh(397);
                    PartyRow radbug = Ours("radbug", "Radbug", 800, 300, DaleY), shagrat = how.StartsWith("Shagrat") ? Ours("shagrat", "Shagrat", 3000, 397, DaleY) : null;
                    bool unseen = how.Contains("picture");
                    if (!unseen) { if (shagrat != null) Camp(shagrat, _me); else Camp(_me); _seen = false; Look(); }
                    ToolOrder o = Order(_me, new[] { radbug.Id }, null, S());
                    o.InCamp = true;
                    o.CampAsOf = unseen ? _hour + 0.5 : _hour;
                    if (unseen) { Look(); Diag.Hours = _hour + 0.5; }
                    int id = Give(_me, o);
                    if (unseen) Camp(_me);
                    Hours(6);
                    Check(Besieges(id) && Of(id).All(m => m.Verb == "besiege"), "besiege.already-camped: he is told to besiege Dale while he stands in " + how + ", and Radbug, named in the order, isn't there: he goes on besieging, without a march or a wait (" + Did(id) + ")");
                }
            }

            private void Warned()
            {
                foreach (double strength in new[] { 960d, 1000, 1040 })
                {
                    Fresh(370);
                    Relief(strength);
                    int id = Besiege();
                    Hours(1);
                    List<string> first = Told();
                    Hours(5);
                    List<string> later = Told();
                    bool warned = strength >= 1000;
                    Check(Marches(id) && !Ever(id, "enter") && (warned ? first.Count + later.Count == 1 && Names(first.Concat(later).First(), "Dale") : first.Count + later.Count == 0), "besiege.warned: no bar for withdrawing, he is on the march with 1,000, and a relief of " + N(strength) + " is coming to Dale: "
                          + (warned ? "the agent is warned, once, and he marches on" : "nobody is told anything") + " (" + Did(id) + "; " + Say(first.Concat(later)) + ")");
                }
                // what counts as the relief
                foreach (var (what, x, heads, warned) in new[] { ("stands 14.5 from Dale", 414.5, false, true), ("stands 15.5 from Dale", 415.5, false, false), ("is 100 from Dale and heads for it", 500d, true, true) })
                {
                    Fresh(370);
                    PartyRow foe = Enemy("one", "Halbarad", 1500, x, DaleY);
                    if (heads) Heads(foe);
                    int id = Besiege();
                    Hours(4);
                    List<string> told = Told();
                    Check(Marches(id) && (warned ? Once(told, "Dale") : told.Count == 0), "besiege.relief: an enemy of 1,500 " + what + " while he is on the march with 1,000: " + (warned ? "he is part of the relief, and the agent is warned" : "he is no part of the relief, and nobody is told") + " (" + Say(told) + ")");
                }
                // who counts on our side
                foreach (var (what, hours, set, at, counts) in new[]
                {
                    ("is told to besiege Dale too and could be there in seven hours", 7d, S(), Dale, true), ("is told to besiege Dale too and could be there in nine hours", 9d, S(), Dale, false), ("is told to besiege Dale too and could be there in nine hours", 9d, S(("join_hours", 10)), Dale, true),
                    ("could be there in three hours but is told to besiege Fornost", 3d, S(), Fornost, false)
                })
                {
                    Fresh(372);
                    PartyRow radbug = Ours("radbug", "Radbug", 1000, 380, DaleY);
                    Off(radbug, hours, -1);
                    Look();
                    Give(radbug, Order(radbug, null, null, S(), at));
                    Relief(1500, 60);
                    int id = Besiege(set);
                    Hours(1);
                    List<string> told = Told();
                    Check(Marches(id) && (counts ? told.Count == 0 : Once(told, "Dale")), "besiege.side-before: " + With(set) + "a relief of 1,500 is coming, he has 1,000 and so has Radbug, who " + what + ": " + (counts ? "Radbug counts, together they are stronger, and nobody is told" : "Radbug doesn't count, and the agent is warned") + " (" + Say(told) + ")");
                }
                // with a bar for withdrawing he isn't warned: the bar decides
                Fresh(370);
                Relief(1500);
                int run = Besiege(("withdraw_on_relief", 5));
                Hours(5);
                List<string> said = Told();
                Check(Marches(run) && said.Count == 0, "besiege.warned: the order has a bar for withdrawing, 5, and a relief of 1.5 times our side is coming while he is on the march: nobody is warned (" + Say(said) + ")");
            }

            private void HoldsOff()
            {
                foreach (double strength in new[] { 960d, 1000, 1040 })
                {
                    Fresh();
                    PartyRow foe = Relief(strength);
                    int id = Besiege(("withdraw_on_relief", 1));
                    Hours(10);
                    List<string> told = Told();
                    bool off = strength >= 1000;
                    Check(off ? Waits(id) && !Ever(id, "besiege") && Once(told, "Dale") : Besieges(id) && told.Count == 0, "besiege.holds-off: with withdraw_on_relief 1, he is near Dale with 1,000 and a relief of " + N(strength) + " is coming: he "
                          + (off ? "doesn't begin the siege but waits near Dale for ten hours, and the agent is told, once" : "besieges, and nobody is told") + " (" + Did(id) + "; " + Say(told) + ")");
                    if (!off) continue;
                    Is(foe, strength * 1.8);
                    Hours(3);
                    bool waits = Waits(id) && !Ever(id, "besiege");
                    Is(foe, 960);
                    int n = Until(() => Besieges(id), 2);
                    told = Told();
                    Check(waits && n >= 0 && told.Count == 0, "besiege.holds-off: the relief grows further and then falls to 960, under the bar: he waits on and then besieges, and nobody is told of it again (" + (waits ? "" : "didn't wait; ") + Did(id) + "; " + Say(told) + ")");
                }
                // from afar: he marches there all the same
                Fresh(370);
                Relief(2000);
                int run = Besiege(("withdraw_on_relief", 1));
                Hours(4, () => At(_me, _me.X + 3));
                bool marches = Marches(run);
                At(_me, 396);
                Hours(8);
                List<string> said = Told();
                Check(marches && Waits(run) && !Ever(run, "besiege") && Once(said, "Dale"), "besiege.holds-off: the relief is at the bar already when he sets out from afar: he marches to Dale and waits near it, and the agent is told once in all (" + Did(run) + "; " + Say(said) + ")");
                // no bar, no holding off
                Fresh();
                Relief(4500);
                run = Besiege();
                Check(Until(() => Besieges(run), 3) >= 0, "besiege.withdraw-at: without a bar for withdrawing he besieges Dale although a relief of 4.5 times our side is coming (" + Did(run) + ")");
                // who counts on our side before the camp stands
                foreach (double hours in new[] { 7d, 9 })
                {
                    Fresh();
                    PartyRow radbug = Ours("radbug", "Radbug", 1000, 380, DaleY);
                    Off(radbug, hours, -1);
                    Look();
                    Also(radbug);
                    Relief(1500, 60);
                    run = Besiege(("withdraw_on_relief", 1));
                    Hours(1);
                    Check(hours < 8 ? Besieges(run) : Waits(run) && !Ever(run, "besiege"), "besiege.side-before: with withdraw_on_relief 1, a relief of 1,500 is coming, he has 1,000 and so has Radbug, told to besiege Dale too, who could be there in " + hours + " hours: Radbug "
                          + (hours < 8 ? "counts, so he besieges" : "doesn't count, so he holds off") + " (" + Did(run) + ")");
                }
                // the relief that counts, by relief_hours
                foreach (double hours in new[] { 11d, 13 })
                {
                    Fresh();
                    Off(Relief(2000), hours, 1);
                    run = Besiege(("relief_hours", 12), ("withdraw_on_relief", 1));
                    Hours(1);
                    Check(hours > 12 ? Besieges(run) : Waits(run) && !Ever(run, "besiege"), "besiege.relief-hours: with relief_hours 12 and withdraw_on_relief 1, a relief of 2,000 is " + hours + " hours from Dale: " + (hours > 12 ? "it doesn't count yet, and he besieges" : "it counts, and he holds off") + " (" + Did(run) + ")");
                }
                // it reaches the bar when he has set out for the walls and no camp stands yet
                Fresh();
                run = Besiege(("withdraw_on_relief", 1));
                bool set = Until(() => Besieges(run), 3) >= 0;
                Relief(2000);
                Hours(3);
                Check(set && Waits(run), "besiege.holds-off: the relief reaches the bar when he has set out for the walls but no camp of ours stands yet: he waits near Dale instead of beginning the siege (" + Did(run) + ")");
            }

            // ---------- the relief: told of ----------

            private void TellsOfRelief()
            {
                foreach (var (ratio, strength) in new[] { (1d, 960d), (1, 1000), (1, 1040), (0.5, 480), (0.5, 520), (2, 1920), (2, 2080) })
                {
                    Fresh();
                    int id = Camped(null, ("relief_ratio", ratio));
                    PartyRow foe = Relief(strength);
                    Hours(1);
                    List<string> first = Told();
                    Hours(8);
                    List<string> later = Told();
                    bool told = strength >= ratio * 1000;
                    Check(Besieges(id) && later.Count == 0 && (told ? Once(first, "Dale") && Gives(first, strength, 1000) : first.Count == 0), (ratio == 1 ? "besiege.tells-relief: " : "besiege.tell-at: with relief_ratio " + N(ratio) + ", ") + "a relief of " + N(strength) + " comes to our camp of 1,000: "
                          + (told ? "the agent is told at once, with its strength, and once in nine hours" : "nobody is told") + " (" + Say(first.Concat(later)) + ")");
                }
            }

            private void TellsWhatCounts()
            {
                // near the place or heading for it
                foreach (var (radius, off, heads) in new[] { (15d, 14.5, false), (15, 15.5, false), (30, 28, false), (30, 32, false), (5, 7, false), (15, 120, true) })
                {
                    Fresh();
                    (string, double)[] set = radius == 15 ? S(("relief_ratio", 1)) : S(("relief_ratio", 1), ("relief_radius", radius));
                    int id = Camped(null, set);
                    PartyRow foe = Enemy("one", "Halbarad", 1500, DaleX + off, DaleY);
                    if (heads) Heads(foe);
                    Hours(1);
                    List<string> told = Told();
                    Check(Besieges(id) && (off <= radius || heads ? Once(told, "Dale") : told.Count == 0), "besiege.relief-radius: " + (radius == 15 ? "" : "with relief_radius " + radius + ", ") + "an enemy of 1,500 " + (heads ? "heads for Dale from " : "stands ") + off + " away: "
                          + (heads ? "whoever heads for it counts from anywhere, and the agent is told" : off <= radius ? "he counts, and the agent is told" : "he doesn't count, and nobody is told") + " (" + Say(told) + ")");
                }
                // who isn't part of it
                foreach (string who in new[] { "a lord of 3,000 inside Dale", "its garrison of 3,000", "a band of 3,000" })
                {
                    Fresh();
                    int id = Camped(null, ("relief_ratio", 1));
                    if (who.StartsWith("its")) _garrison = 3000;
                    else if (who.Contains("inside")) Enemy("one", "Halbarad", 3000, DaleX, DaleY).InSettlement = Dale;
                    else { PartyRow band = Put(Lord("band", "Looters", "looters", 3000, 408, DaleY)); band.Kind = "bandit"; band.Leader = null; }
                    Hours(2);
                    List<string> told = Told();
                    Check(Besieges(id) && told.Count == 0, "besiege.relief: " + who + " is no part of the relief, which is the enemy lords and armies who come: nobody is told (" + Say(told) + ")");
                }
                // together, and an army as a whole
                Fresh();
                int run = Camped(null, ("relief_ratio", 1));
                Relief(600);
                Hours(2);
                int alone = Told().Count;
                Enemy("two", "Elladan", 650, 412, DaleY);
                Hours(1);
                List<string> said = Told();
                Check(alone == 0 && Once(said, "Dale") && Gives(said, 1250, 1000), "besiege.relief: 600 head for Dale and nobody is told; then 650 more stand near it: the relief is both together, and the agent is told of 1,250 (" + alone + " told before; " + Say(said) + ")");
                Fresh();
                run = Camped(null, ("relief_ratio", 1));
                LeadsArmy(Relief(900), 2700);
                Hours(1);
                said = Told();
                Check(Once(said, "Dale") && Gives(said, 2700, 1000), "together.one-reckoning: an army of 2,700, its leader's own men 900, comes to Dale: the agent is told of 2,700, the strength the order goes by (" + Say(said) + ")");

                // our side: the camp, or this siege's lords close to the place if they are stronger
                foreach (double off in new[] { 5.5, 6.5 })
                {
                    Fresh();
                    PartyRow radbug = Ours("radbug", "Radbug", 1000, DaleX - off, DaleY);
                    Look();
                    Also(radbug);
                    run = Camped(null, ("relief_ratio", 1));
                    Relief(1500);
                    Hours(1);
                    said = Told();
                    Check(Besieges(run) && (off < 6 ? said.Count == 0 : Once(said, "Dale")), "besiege.our-side: 1,000 are camped and Radbug, told to besiege Dale too, stands " + off + " from it with another 1,000: a relief of 1,500 is " + (off < 6 ? "weaker than both together, and nobody is told" : "stronger than the camp alone, and the agent is told") + " (" + Say(said) + ")");
                }
                Fresh();
                run = InShagrats(out _, ("relief_ratio", 1));
                PartyRow relief = Relief(3500);
                Hours(1);
                int under = Told().Count;
                Is(relief, 4100);
                Hours(1);
                said = Told();
                Check(under == 0 && Once(said, "Dale"), "besiege.our-side: he is in Shagrat's camp of 3,000, who has no order for it: our side is the 4,000 who are camped, so 3,500 aren't told of and 4,100 are (" + under + " told at 3,500; " + Say(said) + ")");
            }

            private void TellsAgain()
            {
                foreach (var (what, strengths, tells) in new[]
                {
                    ("grows from 1,200 to 1,650, less than half of our side", new[] { 1200d, 1650 }, new[] { 1, 0 }),
                    ("grows from 1,200 to 1,700, by half of our side", new[] { 1200d, 1700 }, new[] { 1, 1 }),
                    ("grows step by step", new[] { 1200d, 1400, 1600, 1800, 2000, 2200, 2350 }, new[] { 1, 0, 0, 1, 0, 0, 1 }),
                    ("falls and is back at its old strength", new[] { 1200d, 400, 1200, 1600, 1750 }, new[] { 1, 0, 0, 0, 1 })
                })
                {
                    Fresh();
                    int id = Camped(null, ("relief_ratio", 1));
                    PartyRow foe = Relief(1);
                    var got = new List<int>();
                    var said = new List<string>();
                    bool gives = true;
                    foreach (double strength in strengths)
                    {
                        Is(foe, strength);
                        Hours(1);
                        List<string> told = Told();
                        got.Add(told.Count);
                        said.AddRange(told);
                        if (told.Count > 0) gives &= Gives(told, strength, 1000);
                    }
                    Check(Besieges(id) && gives && got.SequenceEqual(tells), "besiege.tells-relief: the relief " + what + " (" + string.Join(", ", strengths.Select(x => N(x))) + "), our camp has 1,000: the agent is told again each time it has grown by 500 since it was told last, with the new strength (told " + string.Join(", ", got)
                          + ", should be " + string.Join(", ", tells) + (gives ? "" : "; a strength is missing") + "; " + Say(said) + ")");
                }
            }

            // ---------- withdrawing ----------

            private void WithdrawWhen()
            {
                foreach (var (bar, strength) in new[] { (1d, 960d), (1, 1000), (1, 1040), (2, 1920), (2, 2080), (0, 4900) })
                {
                    Fresh();
                    int id = Camped(null, bar == 0 ? S() : S(("withdraw_on_relief", bar)));
                    Relief(strength);
                    Hours(1);
                    List<string> first = Told();
                    bool lifts = bar > 0 && strength >= bar * 1000, went = lifts ? Withdraws(id, West) : Besieges(id);
                    Hours(4);
                    List<string> later = Told();
                    Check(went && (lifts ? Withdraws(id, West) && Once(first, "Dale") && Storm() == null && Drill() == null : Besieges(id) && first.Count == 0) && later.Count == 0, (bar == 1 ? "besiege.withdraws: " : "besiege.withdraw-at: ") + (bar == 0 ? "without a bar for withdrawing" : "with withdraw_on_relief " + N(bar))
                          + ", a relief of " + N(strength) + " comes to our camp of 1,000: " + (lifts ? "he lifts the siege and marches to West Keep, his rules for the storm and the engines end, and the agent is told, once" : "he stays, and nobody is told") + " (" + Did(id) + "; " + Rule() + "; " + Say(first.Concat(later)) + ")");
                }
                // to the end: inside, he goes on guard there; neither the camp that is gone nor a relief that turns away changes it
                Fresh();
                int run = Give(_me, Order(_me, null, Next, S(("withdraw_on_relief", 1))));
                Until(() => Besieges(run), 3);
                Camp(_me);
                Hours(3);
                PartyRow relief = Relief(1500);
                Hours(1);
                bool lifted = Withdraws(run, West);
                NoCamp();
                _parties.Remove(relief);
                Hours(8, () => At(_me, _me.X - 3));
                bool on = Withdraws(run, West);
                At(_me, WestX, West);
                int n = Until(() => !Goes(run), 2);
                Check(lifted && on && n >= 0 && End(run) == "stop" && GuardAt(run) == West, "besiege.withdraws: the camp is gone and the relief turns away while he marches to West Keep: he goes there all the same, and once he is inside the order ends as stop, so that his next order doesn't start, and he goes on guard at West Keep ("
                      + (lifted ? "" : "didn't lift the siege; ") + (on ? "" : "didn't march on; ") + Did(run) + ")");
            }

            private void WithdrawWhatCounts()
            {
                // by the hours it needs
                foreach (var (within, hours) in new[] { (12d, 11d), (12, 13), (0, 30) })
                {
                    Fresh();
                    int id = Camped(null, within == 0 ? S(("withdraw_on_relief", 1)) : S(("relief_hours", within), ("withdraw_on_relief", 1)));
                    PartyRow foe = Relief(2000);
                    Off(foe, hours, 1);
                    Hours(1);
                    bool counts = within == 0 || hours < within;
                    Check(counts ? Withdraws(id, West) : Besieges(id), "besiege.relief-hours: with " + (within == 0 ? "" : "relief_hours " + within + " and ") + "withdraw_on_relief 1, a relief of 2,000 heads for Dale and needs " + hours + " hours: "
                          + (counts ? (within == 0 ? "without a limit in hours it counts, and he withdraws" : "it counts, and he withdraws") : "it doesn't count yet, and he stays") + " (" + Did(id) + ")");
                }
                // one after another, or all together once the last is there
                foreach (double second in new[] { 300d, 600 })
                {
                    Fresh();
                    int id = Camped(null, ("withdraw_on_relief", 1));
                    Relief(600, 30);
                    Hours(2);
                    bool stays = Besieges(id);
                    Heads(Enemy("two", "Elladan", second, 560, DaleY));
                    Hours(1);
                    Check(stays && (second == 600 ? Withdraws(id, West) : Besieges(id)), "besiege.relief-odds: with withdraw_on_relief 1, 600 come soon and " + second + " two days later, against our 1,000: all together, once the last is there, they " + (second == 600 ? "are over the bar, and he withdraws" : "are under the bar, and he stays") + " (" + (stays ? "" : "left for the first alone; ") + Did(id) + ")");
                }
                // the garrison and the lords inside, once they would come out
                foreach (var (what, garrison, inside, militia, relief, counts) in new[]
                {
                    ("640 men in the garrison", 640f, 0d, 0f, 900d, true), ("560 men in the garrison", 560f, 0d, 0f, 900d, false), ("a lord of 700 inside and 100 in the garrison", 100f, 700d, 0f, 900d, true), ("800 of the militia and 100 in the garrison", 100f, 0d, 800f, 900d, false)
                })
                {
                    Fresh();
                    int id = Camped(null, ("withdraw_on_relief", 1.4));
                    _garrison = garrison;
                    _militia = militia;
                    if (inside > 0) Enemy("in", "Elladan", inside, DaleX, DaleY).InSettlement = Dale;
                    Hours(1);
                    bool stays = Besieges(id);
                    Relief(relief);
                    Hours(1);
                    Check(stays && (counts ? Withdraws(id, West) : Besieges(id)), "besiege.relief-odds: with withdraw_on_relief 1.4, a relief of 900 comes to our camp of 1,000, and Dale has " + what + ": " + (counts ? "together they are over 1.5 times the camp, so they would come out and count, and he withdraws"
                          : militia > 0 ? "the militia never comes out, so the relief is under the bar, and he stays" : "together they aren't over 1.5 times the camp, so they wouldn't come out, and he stays") + " (" + (stays ? "" : "left before the relief came; ") + Did(id) + ")");
                }
                // this siege's lords who could be there in time
                foreach (double hours in new[] { 5d, 90 })
                {
                    Fresh();
                    PartyRow radbug = Ours("radbug", "Radbug", 1000, 380, DaleY);
                    Off(radbug, hours, -1);
                    Look();
                    Also(radbug);
                    int id = Camped(null, ("withdraw_on_relief", 1));
                    Off(radbug, hours, -1);
                    Relief(1500, 30);
                    Hours(1);
                    Check(hours < 9 ? Besieges(id) : Withdraws(id, West), "besiege.our-side: with withdraw_on_relief 1, a relief of 1,500 comes to our camp of 1,000, and Radbug, told to besiege Dale too, is " + hours + " hours away with another 1,000: he " + (hours < 9 ? "could be there before the fight's middle, counts, and the siege goes on" : "couldn't be there before the fight's end, doesn't count, and the siege is lifted")
                          + " (" + Did(id) + ")");
                }
            }

            private void WithdrawWhere()
            {
                foreach (var (what, set, place) in new (string, Action, string)[]
                {
                    ("West Keep is besieged", () => _shut.Add(West), Far),
                    ("West Keep has fallen to the enemy", () => _holder[West] = "player_k", Far),
                    ("an ally's castle is nearer than West Keep", () => _more = s => Add(s, Fort("castle_dg", "Dol Keep", "castle", "dg", 378, 2000)), West),
                    ("a village of ours is nearer than West Keep", () => _more = s => Add(s, new SettlementRow { Id = "village_ours", Name = "Orc Hamlet", Kind = "village", Faction = "orcs", X = 385, Y = DaleY, Bound = West, VillageState = "Normal" }), West),
                    ("a town of ours is nearer than West Keep", () => _more = s => Add(s, Fort("town_ours", "Orc Town", "town", "orcs", 380, 800)), "town_ours"),
                    ("a castle of ours with ten men in it is nearer than West Keep", () => _more = s => Add(s, Fort("castle_weak", "Weak Keep", "castle", "orcs", 380, 10)), "castle_weak")
                })
                {
                    Fresh();
                    int id = Camped(null, ("withdraw_on_relief", 1));
                    set();
                    Relief(1500);
                    Hours(1);
                    Check(Withdraws(id, place), "besiege.withdraws: he withdraws, and " + what + ": he marches to " + Picture().SettlementById[place].Name + ", our own nearest castle or town that isn't besieged (" + Did(id) + ")");
                }
            }

            private void OtherRefuge()
            {
                foreach (bool falls in new[] { true, false })
                {
                    Fresh();
                    int id = Camped(null, ("withdraw_on_relief", 1));
                    Relief(1500);
                    Hours(1);
                    bool went = Withdraws(id, West);
                    NoCamp();
                    Hours(3, () => At(_me, _me.X - 3));
                    Told();
                    if (falls) _holder[West] = "player_k"; else _shut.Add(West);
                    Hours(1);
                    bool other = Withdraws(id, Far);
                    int told = Told().Count;
                    At(_me, FarX, Far);
                    int n = Until(() => !Goes(id), 2);
                    Check(went && other && told == 0 && n >= 0 && End(id) == "stop" && GuardAt(id) == Far, "besiege.other-refuge: West Keep " + (falls ? "falls" : "is besieged") + " while he is on his way to it: he marches to Far Keep, the next nearest, and goes on guard there (" + (told == 0 ? "" : told + " told; ") + Did(id) + ")");
                }
                // none left, on the way or from the start
                foreach (bool atStart in new[] { false, true })
                {
                    Fresh();
                    int id = Camped(null, ("withdraw_on_relief", 1));
                    void Shut() { foreach (string h in new[] { "castle_orc", "castle_two", West, Far }) _shut.Add(h); }
                    // an ally's stands open all the time, but it isn't ours
                    _more = s => Add(s, Fort("castle_dg", "Dol Keep", "castle", "dg", 378, 2000));
                    bool went = true;
                    if (atStart) Shut();
                    Relief(1500);
                    Hours(atStart ? 2 : 1);
                    if (!atStart)
                    {
                        went = Withdraws(id, West);
                        NoCamp();
                        Hours(2, () => At(_me, _me.X - 3));
                        Told();
                        Shut();
                        Hours(2);
                    }
                    NoCamp();
                    bool holds = Holds(id);
                    List<string> told = Told();
                    Hours(8);
                    int more = Told().Count;
                    holds &= Holds(id);
                    Check(went && holds && more == 0 && told.Any(t => Names(t, "Grishnakh")) && told.Count <= (atStart ? 2 : 1), "besiege.other-refuge: " + (atStart ? "the relief reaches the bar, and no castle or town of ours is free of enemies" : "every castle and town of ours is besieged while he is on his way")
                          + ", only an ally's is open: he holds where he is, the agent is told, and the order goes on (" + (went ? "" : "didn't set out for West Keep; ") + (more == 0 ? "" : more + " told later; ") + Did(id) + "; " + Say(told) + ")");
                    _shut.Remove(Far);
                    Hours(2);
                    bool goes = Withdraws(id, Far);
                    At(_me, FarX, Far);
                    Until(() => !Goes(id), 2);
                    Check(goes && End(id) == "stop" && GuardAt(id) == Far, "besiege.other-refuge: he held for want of a castle or town of ours, and Far Keep is free again: he marches there as soon as it is, and goes on guard in it (" + Did(id) + ")");
                }
            }

            private void NotTooEarly()
            {
                foreach (double rest in new[] { 900d, 1000, 1100 })
                {
                    Fresh();
                    PartyRow radbug = Ours("radbug", "Radbug", rest, 394.5, DaleY);
                    Look();
                    Also(radbug);
                    int id = Besiege(("withdraw_on_relief", 1));
                    bool set = Until(() => Besieges(id), 3) >= 0;
                    _hour++;
                    Camp(_me);
                    Relief(2600);
                    Look();
                    bool at0 = Withdraws(id, West);
                    Hours(1);
                    bool at1 = Withdraws(id, West);
                    Hours(1);
                    bool at2 = Withdraws(id, West);
                    bool half = rest <= 1000;
                    Check(set && (half ? at0 || at1 : !at0 && !at1 && at2),   // an hour's grace: he looks once an hour, and the two hours a camp needs otherwise aren't over yet
                           "besiege.not-too-early: the camp has just been set up with his 1,000 in it, " + N(rest) + " more of this siege's lords are close by but not yet in it, and a relief of 2,600 comes: " + (half ? "the camp holds at least half of our side, so the bar counts at once" : "the camp holds less than half of our side, so the bar counts only after two hours")
                          + " (withdraws at once: " + at0 + ", after one hour: " + at1 + ", after two: " + at2 + "; " + Did(id) + ")");
                }
            }

            private void NoLeaving()
            {
                foreach (string battle in new[] { "outside", "sally", "storm" })
                foreach (bool storms in new[] { false, true })
                {
                    Fresh();
                    int id = Camped(null, (storms ? "storm_on_relief" : "withdraw_on_relief", 1));
                    _siege.CampBattle = battle;
                    _siege.Storming = battle == "storm";
                    _me.InBattle = true;
                    Relief(1500);
                    Hours(5);
                    bool waits = Besieges(id) && !AtOnce();
                    int told = Told().Count;
                    _siege.CampBattle = null;
                    _siege.Storming = _me.InBattle = false;
                    Hours(2);
                    List<string> after = Told();
                    Check(waits && told == 0 && Once(after, "Dale") && (storms ? AtOnce() && Besieges(id) : Withdraws(id, West)), "besiege.no-leaving: " + (battle == "outside" ? "a relief's attack on the camp" : battle == "sally" ? "a sally from the walls" : "a storm") + " is being fought when the relief reaches the bar for " + (storms ? "storming" : "withdrawing")
                          + ": the bar waits until the battle is over, and only then " + (storms ? "the camp is to storm" : "he withdraws") + " (" + (waits ? "" : "didn't wait; ") + (told == 0 ? "" : told + " told during it; ") + Did(id) + "; " + Rule() + "; " + Say(after) + ")");
                }
            }

            // ---------- the storm ----------

            private void StormAtBar()
            {
                foreach (var (bar, strength) in new[] { (1d, 960d), (1, 1000), (1, 1040), (2.5, 2400), (2.5, 2600), (0, 4900) })
                {
                    Fresh();
                    int id = Camped(null, bar == 0 ? S() : S(("storm_on_relief", bar)));
                    PartyRow foe = Relief(strength);
                    Hours(1);
                    bool storms = bar > 0 && strength >= bar * 1000, said = AtOnce() == storms;
                    List<string> told = Told();
                    _parties.Remove(foe);
                    Hours(5);
                    int later = Told().Count;
                    Check(Besieges(id) && said && AtOnce() == storms && later == 0 && (storms ? Once(told, "Dale") : told.Count == 0), (bar == 1 ? "besiege.storms-at-bar: " : "besiege.storm-at: ") + (bar == 0 ? "without a bar for storming" : "with storm_on_relief " + N(bar)) + ", a relief of " + N(strength) + " comes to our camp of 1,000 and turns away: "
                          + (storms ? "the camp is to storm as soon as it may, also once the relief has turned away, and the agent is told, once" : "nothing changes, and nobody is told") + " (" + Rule() + "; " + (later == 0 ? "" : later + " told later; ") + Say(told) + ")");
                }
                // whoever decides the storm otherwise
                foreach (int storm in new[] { 0, 1, 2 })
                {
                    Fresh();
                    int id = Camped(null, ("storm", storm), ("storm_on_relief", 1));
                    bool before = AtOnce();
                    Relief(1500);
                    Hours(1);
                    List<string> told = Told();
                    Check(!before && AtOnce() && Once(told, "Dale"), (storm == 2 ? "besiege.no-storm: with storm 2 nobody storms, but the order gives a bar for storming as well, and it counts: " : "besiege.storms-at-bar: with storm " + storm + " the bar counts all the same: ") + "at a relief of 1,500 the camp is to storm (" + Rule() + "; " + Say(told) + ")");
                }
                // only what could be there in so many hours
                foreach (double hours in new[] { 11d, 13 })
                {
                    Fresh();
                    int id = Camped(null, ("relief_hours", 12), ("storm_on_relief", 1));
                    Off(Relief(2000), hours, 1);
                    Hours(1);
                    Check(AtOnce() == hours < 12, "besiege.relief-hours: with relief_hours 12 and storm_on_relief 1, a relief of 2,000 needs " + hours + " hours to Dale: " + (hours < 12 ? "it counts, and the camp is to storm" : "it doesn't count yet") + " (" + Rule() + ")");
                }
                // withdrawing first
                Fresh();
                int run = Camped(null, ("storm_on_relief", 1), ("withdraw_on_relief", 1));
                Relief(1500);
                Hours(1);
                List<string> said1 = Told();
                Check(Withdraws(run, West) && !AtOnce() && said1.Count == 1, "besiege.storms-at-bar: the relief reaches the bar for storming and the one for withdrawing at once: withdrawing is looked at first, and he withdraws (" + Did(run) + "; " + Say(said1) + ")");
                Fresh();
                run = Camped(null, ("storm_on_relief", 1), ("withdraw_on_relief", 2));
                PartyRow relief = Relief(1500);
                Hours(2);
                bool storming = AtOnce() && Besieges(run);
                Is(relief, 2100);
                Hours(1);
                Check(storming && Withdraws(run, West), "besiege.storms-at-bar: the relief reaches the bar for storming, 1, and later the one for withdrawing, 2: the camp is to storm, and then he withdraws (" + (storming ? "" : "it wasn't to storm; ") + Did(run) + ")");
            }

            private void GuardHolds()
            {
                // who could arrive before its end, from anywhere
                foreach (double sooner in new[] { 3d, -3 })
                {
                    Fresh();
                    int id = Camped();
                    Ready();
                    double lasts = Ahead().Hours;
                    PartyRow foe = Enemy("one", "Halbarad", 6000, 500, DaleY);
                    Off(foe, lasts - sooner, 1);
                    Hours(1);
                    List<string> first = Told();
                    bool held = Held();
                    Hours(6);
                    int later = Told().Count;
                    Check(Besieges(id) && (sooner > 0 ? held && Held() && Once(first, "Dale") : !held && !Held() && first.Count == 0) && later == 0, "besiege.guard-holds: the camp could storm, a storm would last " + N(Math.Round(lasts)) + " hours, and 6,000 who have nothing to do with Dale so far could be there " + (sooner > 0 ? "three hours before its end: the storm is held, and the agent is told, once"
                          : "only three hours after its end: nothing holds the storm, and nobody is told") + " (" + Rule() + "; " + (later == 0 ? "" : later + " told later; ") + Say(first) + ")");
                }
                // what would be left of us
                foreach (double guard in new[] { 0.25, 0.6 })
                foreach (double part in new[] { 0.94, 1.06 })
                {
                    Fresh();
                    (string, double)[] set = guard == 0.25 ? S() : S(("storm_guard", guard));
                    int id = Camped(null, set);
                    Ready();
                    PartyRow foe = Enemy("one", "Halbarad", 1000, 500, DaleY);
                    Off(foe, 6, 1);
                    double turns = Turns(foe, guard);
                    Is(foe, turns * part);
                    World.StormCheckResult c = Ahead();
                    Hours(1);
                    List<string> told = Told();
                    Check(Besieges(id) && Held() == part > 1 && (part > 1 ? Once(told, "Dale") : told.Count == 0), "besiege.guard-share: " + With(set) + N(Math.Round(foe.Strength)) + " could join a storm after six hours, and " + (c.Won ? N(Math.Round(100 * c.LeftShare)) + "% of our men would be left" : "it would be lost") + ": the guard "
                          + (part > 1 ? "holds it, and the agent is told" : "lets it be, and nobody is told") + " (" + Rule() + "; " + Say(told) + ")");
                }
                Fresh();
                int run = Camped(null, ("storm_guard", 0));
                Ready();
                Off(Enemy("one", "Halbarad", 9000, 500, DaleY), 6, 1);
                Hours(3);
                List<string> said = Told();
                Check(Besieges(run) && !Held() && said.Count == 0, "besiege.guard-share: with storm_guard 0 the guard is off, though 9,000 could join a storm after six hours (" + Rule() + "; " + Say(said) + ")");
            }

            private void GuardWhen()
            {
                foreach (double prepared in new[] { 3d, 2.1, 1.9 })
                {
                    Fresh();
                    int id = Camped();
                    Ready(prepared);
                    Off(Enemy("one", "Halbarad", 9000, 500, DaleY), 6, 1);
                    Hours(2);
                    List<string> told = Told();
                    Check(prepared < 2 ? Held() && Once(told, "Dale") : told.Count == 0, "besiege.guard-holds: 9,000 could join a storm, and the camp's preparations take " + N(prepared) + " more hours: " + (prepared < 2 ? "the storm guard is looked at from two hours before, so it holds the storm, and the agent is told" : "it isn't looked at yet, and nobody is told")
                          + " (" + Rule() + "; " + Say(told) + ")");
                }
                foreach (int storm in new[] { 0, 1 })
                {
                    Fresh();
                    int id = Camped(null, ("storm", storm));
                    Ready();
                    Off(Enemy("one", "Halbarad", 9000, 500, DaleY), 6, 1);
                    Hours(1);
                    List<string> told = Told();
                    Check(Held() && Once(told, "Dale"), "besiege.guard-holds: with storm " + storm + " the storm is " + (storm == 0 ? "the game's commander's" : "decided by a bar of engines and strength") + ", and the guard holds it all the same (" + Rule() + "; " + Say(told) + ")");
                }
                // the bar for storming doesn't get past it
                Fresh();
                int run = Camped(null, ("storm_on_relief", 1));
                Ready();
                Relief(9000 / 2, 20);
                Hours(2);
                List<string> said = Told();
                Check(AtOnce() && Held() && said.Count == 2, "besiege.storms-at-bar: a relief of 4,500 reaches the bar for storming, but it would beat the storm: the camp is to storm, the storm guard still holds it, and the agent is told both (" + Rule() + "; " + Say(said) + ")");
            }

            private void GuardStands()
            {
                // a hold stands for two hours
                Fresh();
                int id = Camped(null, ("storm", 1), ("storm_engines", 2));
                Ready();
                PartyRow foe = Enemy("one", "Halbarad", 1000, 500, DaleY);
                Off(foe, 6, 1);
                double turns = Turns(foe, 0.25);
                Is(foe, 2 * turns);
                Hours(1);
                bool held = Held();
                Told();
                Is(foe, 0.9 * turns);
                Hours(1);
                bool still = Held();
                int early = Told().Count;
                Hours(1);
                bool clear = !Held() && Storm()?.Mode == 1 && Storm()?.Engines == 2 && !AtOnce();
                List<string> told = Told();
                Check(held && still && early == 0 && clear && Once(told, "Dale"), "besiege.guard-clears: the storm guard holds the storm, and an hour later the enemy is too weak to turn it: the decision stands for two hours, then the storm is no longer held, the order's usual rule decides, here storm 1 with 2 engines, and the agent is told ("
                      + (held ? "" : "not held; ") + (still ? "" : "cleared too early; ") + (early == 0 ? "" : early + " told too early; ") + Rule() + "; " + Say(told) + ")");
                // that it is clear stands as well, unless there are new enemies
                foreach (double grows in new[] { 1.2, 1.3 })
                {
                    Fresh();
                    id = Camped();
                    Ready();
                    foe = Enemy("one", "Halbarad", 1000, 500, DaleY);
                    Off(foe, 6, 1);
                    turns = Turns(foe, 0.25);
                    Is(foe, 2 * turns);
                    Hours(1);
                    held = Held();
                    Is(foe, 0.9 * turns);
                    Hours(2);
                    clear = !Held();
                    Told();
                    Is(foe, 0.9 * turns * grows);
                    Hours(1);
                    bool back = Held();
                    int now = Told().Count;
                    Hours(1);
                    bool later = Held();
                    int then = Told().Count;
                    Check(held && clear && (grows > 1.25 ? back && now == 1 && then == 0 : !back && now == 0 && later && then == 1), "besiege.guard-new: the storm guard has just found the storm clear, and then the enemies within reach grow " + N(grows) + " times, enough to turn it: "
                          + (grows > 1.25 ? "they count as new ones, the guard is back at once, and the agent is told" : "they don't count as new ones, so that it is clear stands for its two hours, and then the guard is back and the agent is told")
                          + " (" + (held ? "" : "not held at first; ") + (clear ? "" : "never clear; ") + "held an hour later: " + back + ", " + now + " told; two hours later: " + later + ", " + then + " told)");
                }
            }

            // ---------- the question about whole realms ----------

            /// <summary>
            /// A castle of the enemy's realm, or of Rohan's, at war with us and at peace with it, so far from Dale that its lords could be there that many hours before a storm's end (after it, if negative).
            /// It is the farthest that realm has: Fornost is ours in these checks.
            /// </summary>
            private void Realm(string whose, double sooner)
            {
                double off = (Ahead().Hours - sooner) * 2.8 / 1.3;
                _holder[Fornost] = "orcs";
                Action<Snapshot> before = _more;
                _more = s =>
                {
                    before?.Invoke(s);
                    if (whose == "rohan")
                    {
                        s.Factions["rohan"] = new FactionRow { Id = "rohan", Name = "Rohan", Ruler = "Theoden", AtWar = { "orcs" } };
                        s.FactionNames["rohan"] = "Rohan";
                        s.Factions["orcs"].AtWar.Add("rohan");
                        s.HostileToWatched.Add("rohan");
                        Add(s, Fort("castle_rohan", "Edoras", "castle", "rohan", DaleX + off, 300));
                    }
                    else Add(s, Fort("castle_hill", "Amon Sul", "castle", "player_k", DaleX + off, 300));
                };
            }

            private void AsksFirst()
            {
                foreach (var (whole, realm, sooner, asks) in new[]
                {
                    (0, "player_k", 2d, true), (0, "player_k", -2, false), (0, "rohan", 2, true), (0, "rohan", -2, false), (1, "player_k", 2, false), (1, "rohan", 2, true), (2, "player_k", 2, false), (2, "rohan", 2, false)
                })
                {
                    Fresh();
                    (string, double)[] set = whole == 0 ? S() : S(("storm_whole_realm", whole));
                    int id = Camped(null, set);
                    Ready();
                    Realm(realm, sooner);
                    Hours(1);
                    List<string> told = Told();
                    bool held = Held();
                    Hours(10);
                    int later = Told().Count;
                    string who = realm == "rohan" ? "Rohan, which is at war with us and not with them," : "Dale's own realm";
                    Check(Besieges(id) && held == asks && Held() == asks && later == 0 && (asks ? Once(told, realm == "rohan" ? new[] { "Dale", "Rohan" } : new[] { "Dale" }) : told.Count == 0), (whole == 0 ? "besiege.asks-first: " : "besiege.whole-realm: " + With(set)) + "every lord of " + who + " could be there two hours "
                          + (sooner > 0 ? "before" : "after") + " a storm's end: " + (asks ? "the camp holds the storm, and the agent is asked, once in the first hours" : "the storm isn't held, and nobody is asked") + " (" + Rule() + "; " + (later == 0 ? "" : later + " told later; ") + Say(told) + ")");
                }
                // two questions
                Fresh();
                int run = Camped();
                Ready();
                Realm("player_k", 2);
                Realm("rohan", 2);
                Hours(3);
                List<string> said = Told();
                Check(Held() && said.Count == 2 && said.Any(t => Names(t, "Rohan")), "besiege.asks-first: the lords of Dale's realm and those of Rohan could all be there before a storm's end: these are two questions, and the agent is asked both (" + Rule() + "; " + Say(said) + ")");
                // a camp told not to storm
                foreach (bool bar in new[] { false, true })
                {
                    Fresh();
                    run = Camped(null, bar ? S(("storm", 2), ("storm_on_relief", 1), ("storm_guard", 0)) : S(("storm", 2)));
                    Ready();
                    Realm("player_k", 2);
                    if (bar) Relief(1500, 300);
                    Hours(30);
                    said = Told();
                    Check(bar ? AtOnce() && Held() && said.Count == 3 : !AtOnce() && said.Count == 0, bar ? "besiege.storms-at-bar: with storm 2 the relief reaches the bar for storming, and every lord of Dale's realm could be there before a storm's end: the question holds the storm, and it is asked, again after a day (" + Rule() + "; " + Say(said) + ")"
                          : "besiege.no-storm: with storm 2, every lord of Dale's realm could be there before a storm's end: the camp is told not to storm and asks nothing for 30 hours (" + Rule() + "; " + Say(said) + ")");
                }
            }

            private void Adjust(int id, string name, double value) =>
                Runner.Adjust(id, new Dictionary<string, double> { [name] = value }, new AgentChannel.AgentOrder { Poke = -1, File = "besiege-" + id + "-" + _hour, Lord = _me.Leader, Do = "adjust", Received = DateTime.Now });

            private void AskedAgain()
            {
                // once a day until it answers
                foreach (string answer in new[] { "none", "the same order again", "storm_whole_realm 1", "storm_ratio 2", "the order again with storm_ratio 2", "relief_ratio 4", "trebuchets 3", "the order again with trebuchets 3" })
                {
                    Fresh();
                    int id = Camped();
                    Ready();
                    Realm("player_k", 2);
                    Hours(2);
                    int first = Told().Count;
                    Hours(21);
                    int day = Told().Count;
                    Hours(3);
                    int second = Told().Count;
                    if (answer == "the same order again") Runner.GivenAgain(id, Order(_me, null, null, S()));
                    else if (answer == "storm_whole_realm 1") Adjust(id, "storm_whole_realm", 1);
                    else if (answer.StartsWith("the order")) Runner.GivenAgain(id, Order(_me, null, null, answer.Contains("storm") ? S(("storm_ratio", 2)) : S(("trebuchets", 3))));
                    else if (answer != "none") Adjust(id, answer.Split(' ')[0], double.Parse(answer.Split(' ')[1], CultureInfo.InvariantCulture));
                    bool answered = answer.Contains("storm_");   // only a change of one of its storm settings is an answer
                    Hours(1);
                    bool held = Held();
                    Hours(47);
                    int later = Told().Count;
                    Check(Besieges(id) && first == 1 && day == 0 && second == 1 && later == (answered ? 0 : 2) && (answer == "storm_whole_realm 1" ? !held : answered || held), "besiege.asks-first: the agent is asked about Dale's realm and again a day later; then "
                          + (answer == "none" ? "it doesn't answer: it is asked every day" : answer.StartsWith("the same") ? "it gives the same order again, which changes nothing and is no answer: it is asked every day" : !answered ? "it changes something else, by " + (answer.StartsWith("the order") ? "giving " : "adjusting to ") + answer + ", which is no answer: it is asked every day" : "it answers, by " + (answer.StartsWith("the order") ? "giving " : "adjusting to ") + answer + ": it isn't asked again" + (answer == "storm_whole_realm 1" ? ", and the storm is no longer held" : ""))
                          + " (told " + first + ", " + day + ", " + second + ", then in two days " + later + "; " + Rule() + ")");
                }
                // the answer to one question isn't the answer to the other
                Fresh();
                int run = Camped();
                Ready();
                Realm("player_k", 2);
                Hours(2);
                int own = Told().Count;
                Adjust(run, "storm_whole_realm", 1);
                Hours(3);
                bool free = !Held();
                int none = Told().Count;
                Realm("rohan", 2);
                Hours(2);
                List<string> said = Told();
                Check(own == 1 && free && none == 0 && Held() && Once(said, "Rohan"), "besiege.asks-first: the agent has answered the question about Dale's realm, and later the lords of Rohan could be there too: that is another question, the storm is held again, and the agent is asked (" + own + ", " + none + " told; " + (free ? "" : "still held after the answer; ") + Rule() + "; " + Say(said) + ")");
            }

            // ---------- the engines ----------

            /// <summary>The camp's four trebuchets, in reserve or rolled out, and my two catapults in a place I defend in person (inside).</summary>
            private void Engines(bool rolledOut, bool mine, bool inside = true)
            {
                _siege.Prep = 1;
                _siege.PrepRate = 0;
                _siege.RolledOut = rolledOut;
                _siege.PlayerInside = inside;
                _siege.Engines = Enumerable.Range(0, 4).Select(i => new EngineRow { Type = "trebuchet", Progress = 1, Hitpoints = 1000, Ranged = true, Reserve = !rolledOut, Slot = rolledOut ? i : -1 }).ToList();
                _siege.DefEngines = mine ? Enumerable.Range(0, 2).Select(i => new EngineRow { Type = "catapult", Progress = 1, Hitpoints = 1000, Ranged = true, Slot = i }).ToList() : new List<EngineRow>();
            }

            private void EnginesHold()
            {
                foreach (string how in new[] { "still work", "are silenced after four days", "work, but the camp's trebuchets still wait in reserve", "are silenced from the start" })
                {
                    Fresh();
                    int id = Camped();
                    Engines(false, how != "are silenced from the start");
                    Hours(30);
                    if (!how.Contains("reserve")) Engines(true, how != "are silenced from the start");
                    Hours(96);
                    if (how.Contains("four days")) Engines(true, false);
                    Hours(22);
                    int early = Told().Count;
                    Hours(5);
                    List<string> told = Told();
                    Hours(60);
                    int later = Told().Count;
                    bool tells = how == "still work";
                    Check(Besieges(id) && early == 0 && later == 0 && (tells ? Once(told, "Dale") : told.Count == 0), "besiege.engines-hold: the camp's trebuchets roll out after 30 hours, and my engines " + how + ": " + (tells ? "five days after the roll-out the agent is told, once" : "nobody is told") + " (told " + early + " before, " + later + " later; " + Say(told) + ")");
                }
                // mine are those of a place I defend in person; elsewhere the camp storms once the walls are down, whatever still shoots
                Fresh();
                int away = Camped();
                Engines(true, true, false);
                Hours(150);
                List<string> silent = Told();
                Check(Besieges(away) && silent.Count == 0, "besiege.engines-hold: engines that still work in a place I don't defend in person are nothing to tell (" + Say(silent) + ")");
            }

            // ---------- whose order decides ----------

            /// <summary>A siege order that holds no storm, asks nothing and has no bar: whatever is told or held beside it comes from another's.</summary>
            private static (string, double)[] Quiet => S(("storm_guard", 0), ("storm_whole_realm", 2));

            /// <summary>The camp's leader has no siege order (besiege.leaderless): the strongest of our lords in it who has one decides.</summary>
            private void Leaderless()
            {
                foreach (string what in new[] { "the bar for storming", "the storm guard", "the question about whole realms", "my engines that hold" })
                {
                    Fresh();
                    int id = InShagrats(out PartyRow shagrat, what == "the bar for storming" ? S(("storm_on_relief", 1), ("trebuchets", 2)) : S(("trebuchets", 2)));
                    if (what == "the bar for storming") Relief(5000, 60);
                    else if (what == "the storm guard") { Ready(); Off(Enemy("one", "Halbarad", 30000, 500, DaleY), 6, 1); }
                    else if (what == "the question about whole realms") { Ready(0, 1200); Realm("player_k", 2); }
                    else Engines(true, true);
                    Hours(what.StartsWith("my") ? 125 : 5);
                    List<string> told = Told();
                    bool holds = what == "the bar for storming" ? AtOnce() : what.StartsWith("my") || Held();
                    Check(Besieges(id) && holds && Once(told, "Dale") && Drill()?.Trebuchets == 2 && Storm(shagrat) == null, "besiege.leaderless: Shagrat leads a camp of 4,000 without a siege order, and Grishnakh in it has one: " + what + " is his order's to decide, and the agent is told, once; the engines go by his order (" + Rule() + "; "
                          + (Drill() == null ? "no engine rule" : Drill().Trebuchets + " trebuchets") + "; " + Say(told) + ")");
                }
                // two with orders: the stronger one when both come at once; whoever decides already goes on, also when the other grows stronger, until he leaves the camp
                foreach (bool together in new[] { true, false })
                {
                    Fresh();
                    PartyRow lead = Ours("shagrat", "Shagrat", 3000, 397, DaleY), radbug = Ours("radbug", "Radbug", together ? 1500 : 700, 397, DaleY);
                    Camp(lead);
                    Look();
                    int mine1 = Besiege(("storm_on_relief", 1)), other = Also(radbug, ("storm_on_relief", 1), ("trebuchets", 3));
                    Joins(_me);
                    Joins(radbug);
                    Hours(3);
                    Is(radbug, 1500);
                    Hours(2);
                    ToldBy();
                    Relief(6000, 60);
                    Hours(2);
                    List<KeyValuePair<string, string>> said = ToldBy();
                    PartyRow who = together ? radbug : _me;
                    Check(Besieges(mine1) && Besieges(other) && said.Count == 1 && said[0].Key == who.Id && AtOnce(who) && Runner.Decider(Picture(), "orcs", Dale) == who.Id, "besiege.leaderless: Shagrat leads without an order; Grishnakh, 1,000 strong, and Radbug, " + (together ? "1,500 from the start" : "700 and later 1,500")
                          + ", both have one with a bar for storming, which the relief meets: " + (together ? "Radbug's, the stronger one's, says so and tells the agent" : "Grishnakh's, which decided before Radbug grew stronger, goes on deciding") + " (told by " + string.Join(", ", said.Select(t => t.Key).DefaultIfEmpty("nobody")) + "; his: " + Rule(who) + ")");
                    if (together) continue;
                    Leaves(_me);
                    At(_me, 300);
                    Hours(2);
                    string then = Runner.Decider(Picture(), "orcs", Dale);
                    Check(then == radbug.Id, "besiege.leaderless: Grishnakh leaves the camp: now Radbug decides (" + (then ?? "nobody") + ")");
                }
                // the leader is given one: from then on he decides
                Fresh();
                int run = InShagrats(out PartyRow leads, ("storm_on_relief", 1));
                Hours(1);
                Also(leads, Quiet);
                Hours(1);
                Told();
                Relief(5000, 60);
                Hours(3);
                List<string> mine = Told();
                Check(Besieges(run) && mine.Count == 0 && !AtOnce(leads), "besiege.leaderless: the leader is given a siege order of his own, without a bar: from then on his decides, and Grishnakh's bar for storming counts no more (" + Say(mine) + ")");
            }

            /// <summary>besiege.unled-told: the camp's leader has no siege order, so what its siege orders there say about the engines and the storm doesn't count, and the agent hears so once.</summary>
            private void Unled(bool on)
            {
                // Shagrat leads, 3,000 strong; Grishnakh, 1,000, and Radbug have orders. What was told in so many hours
                List<KeyValuePair<string, string>> In(int hours, double radbugs, bool his, bool mine, out PartyRow radbug)
                {
                    Fresh();
                    PartyRow shagrat = Ours("shagrat", "Shagrat", 3000, 397, DaleY);
                    radbug = radbugs > 0 ? Ours("radbug", "Radbug", radbugs, 397, DaleY) : null;
                    if (mine) _more = s => s.PlayerParty = shagrat.Id;
                    Camp(shagrat);
                    Look();
                    if (his) Also(shagrat, Quiet);
                    int id = Besiege();
                    if (radbug != null) Also(radbug);
                    ToldBy();
                    Joins(_me);
                    if (radbug != null) Joins(radbug);
                    Hours(hours);
                    return ToldBy();
                }
                string By(List<KeyValuePair<string, string>> told) => told.Count == 0 ? "nobody told" : string.Join(" / ", told.Select(t => t.Key + " told: " + t.Value));
                List<KeyValuePair<string, string>> said = In(30, 0, false, false, out _);
                if (on)
                {
                    Check(said.Count == 0, "besiege.unled-told: with the proposal on, Grishnakh's order decides in a camp whose leader has none, so there is nothing to tell (" + By(said) + ")");
                    return;
                }
                Check(said.Count == 1 && said[0].Key == _me.Id && Names(said[0].Value, "Dale"), "besiege.unled-told: Shagrat leads the camp without a siege order, and Grishnakh in it has one: the agent is told, once in 30 hours (" + By(said) + ")");
                said = In(6, 1500, false, false, out PartyRow radbug2);
                Check(said.Count == 1 && said[0].Key == radbug2.Id, "besiege.unled-told: Grishnakh, 1,000 strong, and Radbug, 1,500, both have orders there: only the stronger one tells (" + By(said) + ")");
                Is(radbug2, 500);
                Hours(6);
                said = ToldBy();
                Check(said.Count == 0, "besiege.unled-told: Radbug is the weaker one now: the agent has been told of this camp, and isn't told again (" + By(said) + ")");
                said = In(6, 0, true, false, out _);
                Check(said.Count == 0, "besiege.unled-told: the leader has a siege order: nothing is told (" + By(said) + ")");
                said = In(6, 0, false, true, out _);
                Check(said.Count == 0, "besiege.unled-told: I lead that camp myself: nothing is told (" + By(said) + ")");
                // a load, and a leader who comes later
                In(3, 0, false, false, out _);
                int run = Runner.All().First(t => t.Order.Party == _me.Id).Id;
                JObject saved = JObject.Parse(Runner.Export(run).ToString());
                Runner.Ended(run, "test: the game was closed");
                bool kept = Runner.Resume(saved, null) == null;
                Hours(5);
                said = ToldBy();
                Check(kept && said.Count == 0, "besiege.unled-told: a save is loaded after it was told: it isn't told again (" + By(said) + ")");
                Fresh();
                run = Camped();
                PartyRow ulfang = Ours("shagrat", "Shagrat", 3000, 397, DaleY);
                Joins(ulfang);
                Hours(2);
                int before = ToldBy().Count;
                _siege.Besieger = ulfang.Id;
                Hours(3);
                said = ToldBy();
                Check(before == 0 && said.Count == 1 && said[0].Key == _me.Id, "besiege.unled-told: Grishnakh led the camp by his order, and then Shagrat, who has none, leads it: from then on his order doesn't count, and the agent is told (" + before + " before; " + By(said) + ")");
            }

            /// <summary>The setting that switches the proposal besiege.leaderless on.</summary>
            private static bool LeaderlessDecides { get => Settings.StrongestDecides; set => Settings.StrongestDecides = value; }

            /// <summary>Runner.Decider on made-up pictures, with the proposal on, or without it: then nobody but the leader ever decides.</summary>
            private void WhoDecides(bool on)
            {
                string note = on ? "" : " (the proposal switched off)";
                string Who(Action<Snapshot> also = null) { Snapshot s = Picture(); also?.Invoke(s); return Runner.Decider(s, "orcs", Dale); }
                void Says(string expected, string got, string what) => Check(got == expected, (on ? "besiege.leaderless: " : "besiege.leader-decides: ") + what + note + ": " + (expected ?? "nobody") + " decides (" + (got ?? "nobody") + ")");
                Fresh();
                Says(null, Who(), "no camp stands before Dale");
                int id = InShagrats(out PartyRow shagrat);
                Says(on ? _me.Id : null, Who(), "the leader has no order, and Grishnakh, weaker than he, has one");
                Says(null, Who(s => s.PlayerParty = shagrat.Id), "I lead that camp myself");
                Also(shagrat, Quiet);
                Hours(1);
                Says(shagrat.Id, Who(), "the leader has an order too");
                Is(_me, 9000);
                Says(shagrat.Id, Who(), "and is weaker than the other who has one");
                if (!on) return;
                // nobody has one
                Fresh();
                shagrat = Ours("shagrat", "Shagrat", 3000, 397, DaleY);
                Camp(shagrat, _me);
                Look();
                Says(null, Who(), "a camp in which nobody has a siege order");
                // an ally's camp
                Fresh();
                id = InShagrats(out shagrat);
                shagrat.Faction = _siege.BesiegerFaction = "dg";
                Says(null, Who(), "the camp is an ally's, with Grishnakh and his order in it");
                // two at once: the stronger one. One who marches in another's army doesn't count
                PartyRow Two(double radbugs, string name)
                {
                    Fresh();
                    shagrat = Ours("shagrat", "Shagrat", 3000, 397, DaleY);
                    PartyRow second = Ours(name, "Radbug", radbugs, 397, DaleY);
                    Camp(shagrat);
                    Look();
                    Besiege();
                    Also(second);
                    Joins(_me);
                    Joins(second);
                    Hours(3);
                    return second;
                }
                PartyRow radbug = Two(2000, "radbug");
                Says(radbug.Id, Who(), "Radbug, 2,000 strong, and Grishnakh are given orders at once, the leader has none");
                radbug.Attached = true;
                radbug.ArmyLeader = shagrat.Id;
                Says(_me.Id, Who(), "Radbug marches in Shagrat's army now");
                // equally strong
                Two(1000, "a");
                string first = Who();
                Hours(3);
                Check(first != null && Who() == first, "besiege.leaderless: two who have orders are equally strong: one of them decides, and he stays the one (" + (first ?? "nobody") + ", then " + (Who() ?? "nobody") + ")");
            }

            /// <summary>The storm guard is weighed by every siege order in the camp (besiege.guard-goes-on), so that a new leader's camp doesn't storm in his first hour.</summary>
            private void GuardGoesOn()
            {
                Fresh();
                int id = InShagrats(out PartyRow shagrat);
                int his = Also(shagrat);
                Hours(1);
                ToldBy();
                Ready();
                Off(Enemy("one", "Halbarad", 30000, 500, DaleY), 6, 1);
                Hours(3);
                List<KeyValuePair<string, string>> told = ToldBy();
                Check(Held(shagrat) && Held(), "besiege.guard-goes-on: Shagrat leads the camp, and 30,000 could be there before a storm's end: the storm guard of his order and that of Grishnakh's both hold the storm (Shagrat's: " + Rule(shagrat) + "; Grishnakh's: " + Rule() + ")");
                Check(told.Count == 1 && told[0].Key == shagrat.Id, "besiege.guard-goes-on: only the lord who decides tells the agent (told by " + string.Join(", ", told.Select(t => t.Key).DefaultIfEmpty("nobody")) + ")");
                // the lead passes on
                Leaves(shagrat);
                At(shagrat, 300);
                _siege.Besieger = _me.Id;
                bool all = Held();
                for (int h = 0; h < 6; h++) { Hours(1); all &= Held(); }
                Check(Besieges(id) && all, "besiege.guard-goes-on: Shagrat leaves, and Grishnakh leads the camp: the storm is held on, hour by hour (" + Rule() + ")");
                // each by its own share
                foreach (bool leaders in new[] { true, false })
                {
                    Fresh();
                    id = InShagrats(out shagrat, leaders ? S(("storm_guard", 0)) : S());
                    Also(shagrat, leaders ? S() : S(("storm_guard", 0)));
                    Hours(1);
                    ToldBy();
                    Ready();
                    Off(Enemy("one", "Halbarad", 30000, 500, DaleY), 6, 1);
                    Hours(3);
                    told = ToldBy();
                    Check(Held(shagrat) == leaders && Held() == !leaders && told.Count == (leaders ? 1 : 0), "besiege.guard-goes-on: only " + (leaders ? "the leader's" : "the other lord's") + " order has a storm guard: each weighs it for itself, so only that one holds, and the agent is told only what the leader's says (Shagrat's: "
                          + Rule(shagrat) + "; Grishnakh's: " + Rule() + "; " + told.Count + " told)");
                }
            }

            private void LeaderDecides()
            {
                foreach (string what in new[] { "the bar for storming", "the storm guard", "the question about whole realms", "my engines that hold" })
                foreach (bool leads in new[] { true, false })
                {
                    Fresh();
                    var set = S(("storm_on_relief", 1), ("storm", 1));
                    int id;
                    PartyRow shagrat = null;
                    if (leads) { shagrat = Ours("shagrat", "Shagrat", 3000, 397, DaleY); id = Camped(new[] { shagrat }, set); } else id = InShagrats(out shagrat, set);
                    if (what == "the bar for storming") Relief(5000, 60);
                    else if (what == "the storm guard") { Ready(); Off(Enemy("one", "Halbarad", 30000, 500, DaleY), 6, 1); }
                    else if (what == "the question about whole realms") { Ready(0, 1200); Realm("player_k", 2); }
                    else Engines(true, true);
                    Hours(what.StartsWith("my") ? 125 : 5);
                    List<string> told = Told();
                    Check(Besieges(id) && (leads ? Once(told, "Dale") : told.Count == 0 && Storm(shagrat)?.Now != true && Storm(shagrat)?.Hold != true), "besiege.leader-decides: " + what + ", in a camp of 4,000 that " + (leads ? "he leads: the agent is told" : "Shagrat leads, who has no order: his own order says and decides nothing about it")
                          + " (" + Say(told) + ")");
                }
                // the leader's own order decides, not the other's
                foreach (bool leaders in new[] { true, false })
                {
                    Fresh();
                    PartyRow shagrat = Ours("shagrat", "Shagrat", 3000, 397, DaleY);
                    Look();
                    int his = Also(shagrat, leaders ? S(("storm_on_relief", 1), ("storm", 1), ("trebuchets", 2)) : S(("storm", 1), ("trebuchets", 2)));
                    int id = Besiege(leaders ? S() : S(("storm_on_relief", 1)));
                    Until(() => Besieges(id) && Besieges(his), 3);
                    Camp(shagrat, _me);
                    Hours(3);
                    ToldBy();
                    Relief(5000, 60);
                    Hours(2);
                    List<KeyValuePair<string, string>> told = ToldBy();
                    Check(Storm(shagrat)?.Mode == 1 && Drill(shagrat)?.Trebuchets == 2 && AtOnce(shagrat) == leaders && told.Count == (leaders ? 1 : 0) && told.All(t => t.Key == shagrat.Id), "besiege.leader-decides: both have orders for the siege, Shagrat leads the camp, and only " + (leaders ? "his" : "the other's") + " order has a bar for storming, which the relief reaches: "
                          + (leaders ? "the camp is to storm by it, and his order tells the agent" : "the camp doesn't storm for it, and nobody is told") + "; the engines and the storm go by his order (Shagrat's camp: " + Rule(shagrat) + "; " + Say(told.Select(t => t.Value)) + ")");
                }
                // when the lead passes to him
                Fresh();
                int run = InShagrats(out PartyRow leader, ("storm_on_relief", 1));
                Relief(4500, 60);
                Hours(3);
                int before = Told().Count;
                Leaves(leader);
                At(leader, 300);
                _siege.Besieger = _me.Id;
                Hours(2);
                List<string> said = Told();
                Check(before == 0 && AtOnce() && Once(said, "Dale"), "besiege.leader-decides: Shagrat leaves the camp and he leads it now: from then on his own bar for storming counts, and the agent is told (" + before + " told before; " + Rule() + "; " + Say(said) + ")");
                // his own withdrawing is his order's
                Fresh();
                run = InShagrats(out leader, ("withdraw_on_relief", 1));
                PartyRow relief = Relief(3800);
                Hours(1);
                bool stays = Besieges(run);
                Is(relief, 4100);
                Hours(1);
                said = Told();
                bool went = Withdraws(run, West) && Once(said, "Dale");
                Leaves(_me);
                Hours(9, () => At(_me, _me.X - 3));
                At(_me, WestX, West);
                Until(() => !Goes(run), 2);
                Check(stays && went && End(run) == "stop" && GuardAt(run) == West, "besiege.leader-decides: he is in Shagrat's camp, 4,000 in all, and a relief of 4,100 reaches his own bar for withdrawing: he alone withdraws, to West Keep, though Shagrat's camp stays (" + (stays ? "" : "left at 3,800; ") + Did(run) + "; " + Say(said) + ")");
                Fresh();
                run = InShagrats(out _, ("relief_ratio", 1));
                Relief(4100);
                Hours(1);
                said = Told();
                Check(Once(said, "Dale"), "besiege.tells-relief: the relief itself is told of by any lord's order, also in a camp another leads (" + Say(said) + ")");
            }

            private void RulesHandedOn()
            {
                foreach (var (entry, set, storm, drill) in new (string, (string, double)[], Func<StormRule, bool>, Func<DrillRule, bool>)[]
                {
                    ("besiege.who-storms", S(), r => r.Mode == 3, d => d.Mode == 1 && d.Trebuchets == 4 && d.Fire),
                    ("besiege.storm", S(("storm", 1)), r => r.Mode == 1 && r.Engines == 1 && Near(r.Ratio, 0), d => d.Mode == 1),
                    ("besiege.storm-engines", S(("storm_engines", 4), ("storm", 1)), r => r.Mode == 1 && r.Engines == 4, d => d.Mode == 1),
                    ("besiege.storm-ratio", S(("storm_ratio", 2.5), ("storm", 1)), r => r.Mode == 1 && Near(r.Ratio, 2.5), d => d.Mode == 1),
                    ("besiege.no-storm", S(("storm", 2), ("engines", 2)), r => r.Mode == 2, d => d.Mode == 2),
                    ("besiege.engines", S(("engines", 0)), r => r.Mode == 3, d => d.Mode == 0),
                    ("besiege.engines", S(("engines", 2)), r => r.Mode == 3, d => d.Mode == 2),
                    ("besiege.trebuchets", S(("trebuchets", 2)), r => r.Mode == 3, d => d.Mode == 1 && d.Trebuchets == 2 && d.Fire),
                    ("besiege.fire", S(("fire", 0)), r => r.Mode == 3, d => d.Mode == 1 && !d.Fire)
                })
                {
                    Fresh();
                    int id = Camped(null, set);
                    Ready();
                    Hours(1);
                    StormRule r = Storm();
                    DrillRule d = Drill() ?? DrillRule.Default;
                    List<string> told = Told();
                    Check(Besieges(id) && r != null && storm(r) && !r.Now && !r.Hold && drill(d) && told.Count == 0, entry + ": " + (set.Length == 0 ? "without options" : With(set).TrimEnd(' ', ',')) + ", his camp gets the order's rules for the storm and for the engines, nothing hurries or holds the storm, and nobody is told (" + Rule() + "; its engines: " + d + "; " + Say(told) + ")");
                }
                // the game's commander: no rule, or one that leaves it to him
                Fresh();
                int run = Camped(null, ("storm", 0));
                Hours(1);
                Check(Besieges(run) && (Storm() == null || Storm().Mode == 0 && !Storm().Now && !Storm().Hold), "besiege.storm: with storm 0 the storm is left to the game's commander (" + Rule() + ")");
            }

            // ---------- no camp, and the end ----------

            private void Slow()
            {
                Fresh();
                int id = Besiege();
                int n = Until(() => Besieges(id), 3);
                Hours(22);
                int early = Told().Count;
                Hours(3);
                List<string> told = Told();
                Hours(60);
                int later = Told().Count;
                Check(n >= 0 && early == 0 && Once(told, "Dale") && later == 0 && Besieges(id), "besiege.slow: a day after he set out for the walls no camp of ours stands there: the agent is told, once, and the order goes on (" + early + " told before, " + later + " later; " + Did(id) + "; " + Say(told) + ")");
                foreach (bool his in new[] { true, false })
                {
                    Fresh();
                    PartyRow shagrat = Ours("shagrat", "Shagrat", 3000, 397, DaleY);
                    id = Besiege();
                    Until(() => Besieges(id), 3);
                    Hours(20);
                    if (his) Camp(_me); else Camp(shagrat);
                    Hours(30);
                    told = Told();
                    Check(Besieges(id) && told.Count == 0, "besiege.slow: 20 hours after he set out for the walls " + (his ? "his camp" : "a camp of ours, Shagrat's,") + " stands there: nobody is told (" + Say(told) + ")");
                }
            }

            private void Ends()
            {
                foreach (string when in new[] { "march", "waiting", "camped" })
                foreach (string how in new[] { "ours", "ally", "peace" })
                {
                    Fresh(when == "march" ? 370 : 396);
                    PartyRow radbug = Ours("radbug", "Radbug", 800, 300, DaleY);
                    int id = when == "camped" ? Camped() : Give(_me, Order(_me, when == "waiting" ? new[] { radbug.Id } : null, null, S()));
                    Hours(2);
                    bool there = when == "camped" ? Besieges(id) : Waits(id);
                    Told();
                    if (how == "peace") _peace = true; else _holder[Dale] = how == "ours" ? "orcs" : "dg";
                    NoCamp();
                    List<string> told = ToldAtEnd(id, 1);
                    Check(there && End(id) == "free" && Once(told, "Dale") && Storm() == null && Drill() == null, "besiege.ends: Dale " + (how == "ours" ? "falls to us" : how == "ally" ? "falls to an ally" : "is no longer an enemy's, since its realm makes peace") + " while " + (when == "march" ? "he is on the march" : when == "waiting" ? "he waits for Radbug near it" : "he besieges it")
                          + ": the order ends as free, his next order can start, and the agent is told, once (" + (there ? "" : "he wasn't; ") + Did(id) + "; " + Say(told) + ")");
                }
                // a camp of ours that stood and is gone
                foreach (string whose in new[] { "his", "Shagrat's, which he was in", "Shagrat's, while he was still on the march" })
                {
                    Fresh(whose.Contains("march") ? 370 : 396);
                    int id;
                    if (whose == "his") id = Camped();
                    else if (whose.Contains("he was in")) id = InShagrats(out _);
                    else { PartyRow shagrat = Ours("shagrat", "Shagrat", 3000, 397, DaleY); Camp(shagrat); Look(); id = Besiege(); Hours(3); }
                    bool goes = Goes(id);
                    Told();
                    NoCamp();
                    List<string> told = ToldAtEnd(id, 2);
                    Check(goes && End(id) == "fail" && Once(told, "Dale") && Storm() == null && Drill() == null, "besiege.ends: a camp of ours, " + whose + ", stood before Dale and is gone, and Dale is still the enemy's: the siege has failed, the order ends as fail, and the agent is told, once (" + Did(id) + "; " + Say(told) + ")");
                }
                // one hour without it in the picture is no end; and a camp gone within a marching lord's first hour is another's siege, not his
                Fresh();
                int gap = Camped();
                Hours(3);
                Told();
                NoCamp();
                Hours(1);
                Camp(_me);
                Hours(3);
                List<string> none = Told();
                Check(Besieges(gap) && none.Count == 0, "besiege.ends: for one hour no camp shows before Dale, and then it stands there as before: the order goes on, and nobody is told (" + Did(gap) + "; " + Say(none) + ")");
                Fresh(370);
                PartyRow handing = Ours("shagrat", "Shagrat", 3000, 397, DaleY);
                Camp(handing);
                Look();
                gap = Besiege();
                NoCamp();
                Hours(5);
                none = Told();
                Check(Goes(gap) && none.Count == 0, "besiege.ends: Shagrat's camp is gone before the hour after his order: he takes the siege over, so he marches on, and nobody is told (" + Did(gap) + "; " + Say(none) + ")");
                // which of the two it was; an ally takes it here, so that he goes on guard at the same place both times
                Fresh();
                int run = Camped();
                _holder[Dale] = "dg";
                NoCamp();
                string taken = string.Join(" ", ToldAtEnd(run, 1));
                Fresh();
                run = Camped();
                NoCamp();
                string gone = string.Join(" ", ToldAtEnd(run, 2));
                Check(taken.Length > 0 && gone.Length > 0 && taken != gone, "besiege.ends: the agent is told which it was: the message when Dale is taken isn't the one when the camp is gone (" + taken + " / " + gone + ")");
                // the lead passing on is no end
                Fresh();
                run = InShagrats(out PartyRow leader);
                Leaves(leader);
                _siege.Besieger = _me.Id;
                Hours(5);
                List<string> said = Told();
                Check(Besieges(run) && said.Count == 0, "besiege.ends: Shagrat leaves the camp and it stands on under Grishnakh: the order goes on, and nobody is told (" + Did(run) + "; " + Say(said) + ")");
            }

            // ---------- a save loaded in the middle ----------

            /// <summary>besiege.after-a-load: from the load to the first hour no camp of ours storms, and the engines go on by the order.</summary>
            private void AfterALoad()
            {
                foreach (int storm in new[] { 3, 2, 1, 0 })
                foreach (bool leads in new[] { true, false })
                {
                    Fresh();
                    (string, double)[] set = S(("storm", storm), ("trebuchets", 2), ("fire", 0));
                    PartyRow shagrat = null;
                    int id = leads ? Camped(null, set) : InShagrats(out shagrat, set);
                    if (!leads) Also(shagrat, Quiet);
                    Hours(1);
                    JObject saved = Runner.Export(id);
                    saved = saved == null ? null : JObject.Parse(saved.ToString());
                    Runner.Ended(id, "test: the game was closed");
                    _storm.Clear();
                    _drill.Clear();
                    bool kept = saved != null && Runner.Resume(saved, null) == null;
                    bool held = Held(), engines = Drill() != null && Drill().Mode == 1 && Drill().Trebuchets == 2 && !Drill().Fire;
                    string at = Rule();
                    Check(kept && held, "besiege.after-a-load: a save is loaded in the camp" + (leads ? "" : " Shagrat leads") + ", with storm " + storm + ": before the first hour the storm is held (" + (kept ? "" : "not carried on; ") + at + ")");
                    Check(kept && engines, "besiege.after-a-load: and the engines go by the order from the first moment, storm " + storm + " (" + (Drill() == null ? "no engine rule" : "engines " + Drill().Mode + ", " + Drill().Trebuchets + " trebuchets, fire " + (Drill().Fire ? "1" : "0")) + ")");
                    Hours(1);
                    Check(kept && !Held(), "besiege.after-a-load: the order has looked at the siege once, and nothing else holds the storm: it is free again, storm " + storm + " (" + Rule() + ")");
                }
                // the guard held it before the save
                Fresh();
                int run = Camped();
                Ready();
                Off(Enemy("one", "Halbarad", 30000, 500, DaleY), 6, 1);
                Hours(3);
                bool before = Held();
                JObject record = JObject.Parse(Runner.Export(run).ToString());
                Runner.Ended(run, "test: the game was closed");
                _storm.Clear();
                bool on = Runner.Resume(record, null) == null, at0 = Held();
                Hours(1);
                bool at1 = Held();
                Hours(1);
                Check(before && on && at0 && at1 && Held(), "besiege.after-a-load: the storm guard held the storm at the save: it stays held after the load without a gap (" + before + ", " + at0 + ", " + at1 + "; " + Rule() + ")");
            }

            private void SavedAndLoaded()
            {
                bool Again(int run)
                {
                    JObject saved = Runner.Export(run);
                    saved = saved == null ? null : JObject.Parse(saved.ToString());
                    Runner.Ended(run, "test: the game was closed");
                    return saved != null && Runner.Resume(saved, null) == null;
                }
                string Kept(bool kept) => kept ? "" : "not carried on; ";
                // the wait for the others
                Fresh();
                PartyRow radbug = Ours("radbug", "Radbug", 800, 300, DaleY);
                int id = Give(_me, Order(_me, new[] { radbug.Id }, null, S()));
                Hours(14);
                bool kept = Again(id);
                Hours(8);
                bool waits = Waits(id) && !Ever(id, "besiege");
                int n = Until(() => Besieges(id), 4);
                Check(kept && waits && n >= 0, "besiege.gathers: a save is loaded after 14 of the 24 hours he waits for Radbug: he besieges when they are over (" + Kept(kept) + (waits ? "" : "too early; ") + Did(id) + ")");
                // told why he holds off
                Fresh();
                Relief(2000);
                id = Besiege(("withdraw_on_relief", 1));
                Hours(4);
                int first = Told().Count;
                kept = Again(id);
                Hours(6);
                int again = Told().Count;
                Check(first == 1 && kept && again == 0 && Waits(id) && !Ever(id, "besiege"), "besiege.holds-off: a save is loaded while he waits near Dale because of the relief: he waits on, and the agent isn't told again (" + Kept(kept) + first + " told, then " + again + "; " + Did(id) + ")");
                // told of the relief, and the bar for storming
                Fresh();
                id = Camped(null, ("relief_ratio", 1), ("storm_on_relief", 1.4));
                PartyRow foe = Relief(1200);
                Hours(1);
                first = Told().Count;
                kept = Again(id);
                Hours(2);
                again = Told().Count;
                Is(foe, 1450);
                Hours(1);
                List<string> bar = Told();
                bool storms = AtOnce();
                kept &= Again(id);
                Is(foe, 400);
                Hours(3);
                int later = Told().Count;
                Check(first == 1 && kept && again == 0, "besiege.tells-relief: a save is loaded after the agent was told of the relief: it isn't told again (" + Kept(kept) + first + ", then " + again + ")");
                Check(kept && storms && bar.Count == 1 && AtOnce() && later == 0, "besiege.storms-at-bar: a save is loaded after the relief reached the bar for storming, and it turns away: the camp is still to storm, and the agent isn't told again (" + Kept(kept) + Rule() + "; " + bar.Count + " told, then " + later + ")");
                // the storm guard's hold
                Fresh();
                id = Camped();
                Ready();
                foe = Enemy("one", "Halbarad", 9000, 500, DaleY);
                Off(foe, 6, 1);
                Hours(1);
                bool held = Held();
                first = Told().Count;
                kept = Again(id);
                _parties.Remove(foe);
                Hours(1);
                bool still = Held();
                again = Told().Count;
                Hours(1);
                Check(held && first == 1 && kept && still && again == 0 && !Held() && Told().Count == 1, "besiege.guard-stands: a save is loaded in the hour the guard held the storm, and the enemy is gone: the hold still stands for its two hours, then it is clear, and the agent is told only that (" + Kept(kept) + (still ? "" : "cleared too early; ") + first + ", " + again + " told; " + Rule() + ")");
                // the question
                Fresh();
                id = Camped();
                Ready();
                Realm("player_k", 2);
                Hours(2);
                first = Told().Count;
                Hours(9);
                kept = Again(id);
                Hours(12);
                again = Told().Count;
                Hours(3);
                later = Told().Count;
                Check(first == 1 && kept && again == 0 && later == 1 && Held(), "besiege.asks-first: a save is loaded eleven hours after the question: the storm is still held, and the agent is asked again a day after the first time, not before (" + Kept(kept) + "told " + first + ", " + again + ", " + later + "; " + Rule() + ")");
                // my engines
                Fresh();
                id = Camped();
                Engines(true, true);
                Hours(70);
                kept = Again(id);
                Hours(48);
                first = Told().Count;
                Hours(5);
                later = Told().Count;
                Check(kept && first == 0 && later == 1, "besiege.engines-hold: a save is loaded three days after the roll-out: the five days run on (" + Kept(kept) + first + " told before they were over, " + later + " after)");
                // on the way out
                Fresh();
                id = Camped(null, ("withdraw_on_relief", 1));
                foe = Relief(1500);
                Hours(1);
                Told();
                NoCamp();
                kept = Again(id);
                _parties.Remove(foe);
                Hours(8, () => At(_me, _me.X - 3));
                bool on = Withdraws(id, West);
                again = Told().Count;
                At(_me, WestX, West);
                Until(() => !Goes(id), 2);
                Check(kept && on && again == 0 && End(id) == "stop" && GuardAt(id) == West, "besiege.withdraws: a save is loaded while he marches to West Keep: he goes on there, the agent isn't told again, and he goes on guard in it (" + Kept(kept) + again + " told; " + Did(id) + ")");
            }
        }

        // ---------- the two plain functions ----------

        /// <summary>
        /// A siege camp's yard on plain values: it asks the drill what to do next, does it, and writes down what was done. What is begun in one look is finished by the look after the next, and an
        /// engine out of the reserve is in its place after so many looks. It says when the drill asks for something the yard can't do.
        /// </summary>
        private sealed class SiegeYard
        {
            public readonly SiegeDrill.SideView View = new SiegeDrill.SideView();
            public DrillRule Rule = new DrillRule();
            public bool Mine;          // I defend the place in person
            public bool Out;           // the drill has said that the trebuchets roll out
            public int Working;        // my engines that work
            public int OnTheWay;       // looks an engine out of the reserve needs to its place
            public int Fewest = 99;    // the fewest throwing engines at work at once since From
            public int WaitingAtRollOut = -1, RollOuts;   // trebuchets in reserve when the roll-out was said, and how often it was
            public readonly List<string> Done = new List<string>();
            public string Wrong;
            private readonly int[] _way = new int[4];
            private readonly HashSet<string> _begun = new HashSet<string>();

            private static string Name(string type) => type == SiegeDrill.FireOnager ? "fire onager" : type == SiegeDrill.Tower ? "tower" : type;
            private void Bad(string what) { if (Wrong == null) Wrong = what; }

            public SiegeYard Has(int towers, bool ram)
            {
                for (int i = 0; i < towers; i++) View.Melee[1 + i] = new SiegeDrill.Slot { Type = SiegeDrill.Tower, Built = true };
                if (ram) View.Melee[SiegeDrill.RamSpot] = new SiegeDrill.Slot { Type = SiegeDrill.Ram, Built = true };
                return this;
            }

            /// <summary>One look of the camp; false once there is nothing to do and nothing under way.</summary>
            private bool Look()
            {
                var halfBuilt = new List<string>();
                for (int i = 0; i < 4; i++) if (!View.Ranged[i].Empty && !View.Ranged[i].Built) halfBuilt.Add("r" + i);
                for (int i = 0; i < 3; i++) if (!View.Melee[i].Empty && !View.Melee[i].Built) halfBuilt.Add("m" + i);
                SiegeDrill.Act a = SiegeDrill.Attacker(View, Rule, Mine, Out, Working, out bool roll);
                if (roll) { RollOuts++; if (WaitingAtRollOut < 0) WaitingAtRollOut = View.ReserveOf(SiegeDrill.Trebuchet); Out = true; }
                bool did = a.Kind != SiegeDrill.Kind.Hold;
                if (did) Do(a);
                for (int i = 0; i < 4; i++)
                {
                    if (halfBuilt.Contains("r" + i) && !View.Ranged[i].Empty) View.Ranged[i].Built = true;
                    if (View.Ranged[i].Redeploying && --_way[i] <= 0) View.Ranged[i].Redeploying = false;
                }
                for (int i = 0; i < 3; i++) if (halfBuilt.Contains("m" + i) && !View.Melee[i].Empty) View.Melee[i].Built = true;
                int at = View.ActiveRanged();
                Fewest = Math.Min(Fewest, at);
                return did || roll || halfBuilt.Count > 0 || View.Ranged.Any(s => s.Redeploying);
            }

            private void Do(SiegeDrill.Act a)
            {
                SiegeDrill.Slot[] spots = a.Ranged ? View.Ranged : View.Melee;
                if (a.Slot < 0 || a.Slot >= spots.Length) { Bad(a + ": there is no such place"); return; }
                SiegeDrill.Slot s = spots[a.Slot];
                switch (a.Kind)
                {
                    case SiegeDrill.Kind.Build:
                        if (!s.Empty) Bad(a + ": the place is taken");
                        if (!a.Ranged && (a.Type == SiegeDrill.Ram) != (a.Slot == SiegeDrill.RamSpot)) Bad(a + ": the wrong place for it");
                        spots[a.Slot] = new SiegeDrill.Slot { Type = a.Type };
                        Done.Add("builds " + Name(a.Type));
                        break;
                    case SiegeDrill.Kind.ToReserve:
                        if (s.Empty || !s.Built) Bad(a + ": nothing finished stands there");
                        View.Reserve.Add(s.Type);
                        View.ReserveBuilt.Add(true);
                        spots[a.Slot] = default(SiegeDrill.Slot);
                        Done.Add(Name(s.Type) + " to reserve");
                        break;
                    case SiegeDrill.Kind.Deploy:
                        if (!s.Empty) Bad(a + ": the place is taken");
                        if (a.Reserve < 0 || a.Reserve >= View.Reserve.Count || View.Reserve[a.Reserve] != a.Type) { Bad(a + ": there is no such engine in reserve"); return; }
                        View.Reserve.RemoveAt(a.Reserve);
                        View.ReserveBuilt.RemoveAt(a.Reserve);
                        spots[a.Slot] = new SiegeDrill.Slot { Type = a.Type, Built = true, Redeploying = OnTheWay > 0 };
                        if (a.Ranged) _way[a.Slot] = OnTheWay;
                        Done.Add(Name(a.Type) + " out");
                        break;
                    default:
                        spots[a.Slot] = default(SiegeDrill.Slot);
                        Done.Add("scraps " + Name(a.Type));
                        break;
                }
            }

            /// <summary>The camp looks again and again until it has nothing more to do, or until it is so.</summary>
            public SiegeYard Until(Func<bool> so = null)
            {
                for (int i = 0; i < 400; i++)
                {
                    if (so != null && so()) return this;
                    if (!Look() && !Look()) return this;
                }
                Bad("it never comes to an end");
                return this;
            }

            /// <summary>One of its engines at work falls.</summary>
            public void Falls(string type)
            {
                for (int i = 0; i < 4; i++) if (View.Ranged[i].Type == type && View.Ranged[i].Active) { View.Ranged[i] = default(SiegeDrill.Slot); return; }
                Bad("no " + type + " at work to fall");
            }

            /// <summary>From here on the fewest engines at work are counted, those at work now first; how many these are.</summary>
            public int From() => Fewest = View.ActiveRanged();

            public int At(string type) => View.ActiveIn(type);
            public int Towers => View.Melee.Count(s => s.Type == SiegeDrill.Tower && s.Built);
            public bool Ram => View.Melee.Any(s => s.Type == SiegeDrill.Ram && s.Built);
            public string Since(int n) => Text(Done.Skip(n));

            /// <summary>The same thing done several times running is said once, with how often.</summary>
            public static string Text(IEnumerable<string> done)
            {
                var said = new List<KeyValuePair<string, int>>();
                foreach (string d in done)
                    if (said.Count > 0 && said[said.Count - 1].Key == d) said[said.Count - 1] = new KeyValuePair<string, int>(d, said[said.Count - 1].Value + 1); else said.Add(new KeyValuePair<string, int>(d, 1));
                return said.Count == 0 ? "nothing" : string.Join(", ", said.Select(s => s.Key + (s.Value > 1 ? " x" + s.Value : "")));
            }

            public string Saw => Text(Done) + (Wrong == null ? "" : "; WRONG: " + Wrong);
        }

        /// <summary>besiege.storm-engines: which engines "stand", for the bar and for the siege clock's reckoning of it; and what shows after a load whether the trebuchets have rolled out.</summary>
        private static void BesiegeStandingTests()
        {
            SiegeDrill.Slot In(string type, bool built = true, bool onTheWay = false) => new SiegeDrill.Slot { Type = type, Built = built, Redeploying = onTheWay };
            var v = new SiegeDrill.SideView();
            Check(SiegeDrill.Standing(v) == 0, "besiege.storm-engines: in an empty camp no engine stands (" + SiegeDrill.Standing(v) + ")");
            for (int i = 0; i < 3; i++) { v.Reserve.Add(SiegeDrill.Trebuchet); v.ReserveBuilt.Add(true); }
            Check(SiegeDrill.Standing(v) == 0, "besiege.storm-engines: three trebuchets wait in reserve: none stands (" + SiegeDrill.Standing(v) + ")");
            v.Ranged[0] = In(SiegeDrill.Trebuchet);
            v.Ranged[1] = In(SiegeDrill.Trebuchet, true, true);
            v.Ranged[2] = In(SiegeDrill.Trebuchet, false);
            v.Melee[0] = In(SiegeDrill.Ram);
            v.Melee[1] = In(SiegeDrill.Tower, false);
            v.Melee[2] = In(SiegeDrill.Tower);
            Check(SiegeDrill.Standing(v) == 3, "besiege.storm-engines: a trebuchet in its spot, one on its way to it and one half built, the ram, a tower and one half built: three stand (" + SiegeDrill.Standing(v) + ")");
            for (int i = 0; i < 4; i++) v.Ranged[i] = In(SiegeDrill.Trebuchet);
            v.Melee[1] = In(SiegeDrill.Tower);
            Check(SiegeDrill.Standing(v) == 7, "besiege.storm-engines: four trebuchets, two towers and the ram in their spots: seven stand, those in reserve beside them don't count (" + SiegeDrill.Standing(v) + ")");

            // the siege clock by a bar of engines: the drill masses its trebuchets in reserve, rolls them out together, and an engine out of the reserve needs two hours to its spot
            foreach (int engines in new[] { 2, 3, 4 })
            {
                var g = new SiegeRow
                {
                    Settlement = "castle_men", Besieger = "p_me", BesiegerFaction = "orcs", Strategy = "siege_strategy_prepare_assault", StartHours = 1000 - 5, Prep = 0.17f, PrepRate = 0.0348f, WallLevel = 1, Advantage = 6, Defenders = 592,
                    Attackers = 1023, AttackerMen = 538, DefenderMen = 419, Food = 378.6f, FoodChange = -34.5f, GarrisonRegulars = 250, GarrisonPower = 500, DefStrategy = "siege_strategy_prepare_against_assault", Drill = "drill", DrillTrebuchets = 4,
                    DrillFire = true, WallSectionHp = 15000
                };
                g.WallSections.Add(1);
                g.WallSections.Add(1);
                g.Rates["ram"] = 0.13933f; g.Rates["siege_tower_level1"] = 0.1045f; g.Rates["ballista"] = 0.209f; g.Rates["onager"] = 0.0836f; g.Rates["trebuchet"] = 0.06967f; g.Rates["fire_onager"] = 0.0836f;
                g.DefRates["catapult"] = 0.0533f; g.DefRates["fire_catapult"] = 0.0533f; g.DefRates["ballista"] = 0.1066f; g.DefRates["fire_ballista"] = 0.1066f;
                Forecast.SiegeClock c = SiegeRun.Run(g, 1000, new StormRule { Mode = 1, Engines = engines });
                Check(c.RolledOutAt > 1000 && c.RuleStormAt >= c.RolledOutAt + 1.5 && c.RuleStormAt <= c.RolledOutAt + 12, "besiege.storm-engines: the siege clock, with a bar of " + engines + " engines: those massed in reserve or on their way don't meet it, so the camp storms a while after the roll-out, once they stand (rolled out +"
                      + Math.Round(c.RolledOutAt - 1000, 1) + " h, storm +" + Math.Round(c.RuleStormAt - 1000, 1) + ")");
            }

            // after a load, before walls that are still broken from an earlier siege
            v = new SiegeDrill.SideView();
            for (int i = 0; i < 2; i++) { v.Reserve.Add(SiegeDrill.Trebuchet); v.ReserveBuilt.Add(true); }
            Check(!SiegeDrill.LooksRolledOut(v, true), "besiege.engine-drill: the walls are still broken from an earlier siege, two trebuchets wait in reserve and none stands: the camp is still massing them");
            v.Ranged[0] = In(SiegeDrill.Trebuchet, false);
            Check(!SiegeDrill.LooksRolledOut(v, true), "besiege.engine-drill: also while it builds the third");
            v = new SiegeDrill.SideView();
            for (int i = 0; i < 3; i++) v.Ranged[i] = In(SiegeDrill.Trebuchet);
            Check(SiegeDrill.LooksRolledOut(v, true) && SiegeDrill.LooksRolledOut(v, false), "besiege.engine-drill: three stand in their spots and none waits: they have rolled out, whatever the walls");
        }

        /// <summary>SiegeDrill.Decider on plain values (besiege.leaderless as the game's side asks it).</summary>
        private static void BesiegeDeciderTests()
        {
            string[] camp = { "p_dec_a", "p_dec_b", "p_dec_c", "p_dec_d" };
            var strong = new Dictionary<string, double> { ["p_dec_a"] = 3000, ["p_dec_b"] = 800, ["p_dec_c"] = 1200, ["p_dec_d"] = 1200, ["p_dec_x"] = 9000 };
            void Orders(params string[] of) { foreach (string p in camp.Concat(new[] { "p_dec_x" })) SiegeDrill.Set(p, of.Contains(p) ? new DrillRule() : null); }
            string Who() => SiegeDrill.Decider("p_dec_a", camp, p => strong[p]);
            void Says(string expected, string what) { string got = Who(); Check(got == expected, "besiege.leaderless: SiegeDrill.Decider, " + what + ": " + expected + " (" + (got ?? "nobody") + ")"); }
            bool was = Settings.StrongestDecides;
            try
            {
                Settings.StrongestDecides = false;
                Orders("p_dec_b", "p_dec_c");
                Check(Who() == "p_dec_a", "besiege.leader-decides: SiegeDrill.Decider, the proposal switched off: the leader, though he has no order and others do (" + (Who() ?? "nobody") + ")");
                Settings.StrongestDecides = true;
                Orders();
                Check(camp.All(p => !SiegeDrill.Has(p)), "contract: SiegeDrill.Has says that none of them has a siege order");
                Says("p_dec_a", "nobody in the camp has a siege order: its leader");
                Orders("p_dec_a", "p_dec_c");
                Check(SiegeDrill.Has("p_dec_a") && !SiegeDrill.Has("p_dec_b"), "contract: SiegeDrill.Has says who has one");
                Says("p_dec_a", "the leader has one");
                strong["p_dec_a"] = 100;
                Says("p_dec_a", "the leader has one and is the weakest");
                Orders("p_dec_b", "p_dec_c");
                Says("p_dec_c", "the leader has none: the strongest who has one");
                Orders("p_dec_b", "p_dec_x");
                Says("p_dec_b", "one who isn't in the camp doesn't count, however strong");
                Orders("p_dec_d", "p_dec_c");
                Says("p_dec_c", "two equally strong: the smaller id");
                Orders("p_dec_b", "p_dec_c");
                SiegeDrill.Set("p_dec_b", new DrillRule { First = true });
                Says("p_dec_b", "the one the last hour's picture found goes before a stronger one");
                SiegeDrill.Set("p_dec_a", new DrillRule());
                Says("p_dec_a", "but not before the leader, once he has an order");
            }
            finally { Orders(); Settings.StrongestDecides = was; }
        }

        private static void BesiegeDrillTests()
        {
            const string Tr = SiegeDrill.Trebuchet, Fi = SiegeDrill.FireOnager;
            IEnumerable<string> Mass(int n, string what) => Enumerable.Range(0, n).SelectMany(i => new[] { "builds " + what, what + " to reserve" });
            IEnumerable<string> Many(int n, string what) => Enumerable.Repeat(what, n);
            string[] close = { "builds tower", "builds tower", "builds ram" };
            string List(IEnumerable<string> done) => SiegeYard.Text(done);

            // the plain drill, for each number of trebuchets, whether or not I have engines at work
            foreach (int n in new[] { 4, 3, 2, 1 })
            foreach (int working in n == 4 ? new[] { 3, 0 } : new[] { 3 })
            {
                var y = new SiegeYard { Rule = new DrillRule { Trebuchets = n }, Working = working }.Until();
                string[] should = Mass(n, "trebuchet").Concat(Many(n, "trebuchet out")).Concat(close).ToArray();
                Check(y.Wrong == null && y.Done.SequenceEqual(should), (n == 4 ? "besiege.engine-drill: " : "besiege.trebuchets: ") + "a camp of ours, " + n + (n == 1 ? " trebuchet" : " trebuchets") + " wanted, " + working + " of my engines at work: it should do this and nothing else: " + List(should) + " (did: " + y.Saw + ")");
                Check(y.RollOuts == 1 && y.WaitingAtRollOut == n, (n == 4 ? "besiege.engine-drill: " : "besiege.trebuchets: ") + "it says once that they roll out, when " + n + (n == 1 ? " waits" : " wait") + " in reserve (said " + y.RollOuts + " times, with " + y.WaitingAtRollOut + " in reserve)");
            }

            // a trebuchet that falls
            {
                var y = new SiegeYard { Working = 3 };
                y.Until(() => y.Done.Count == 3 && y.At(Tr) == 1);
                y.Falls(Tr);
                y.Until();
                string[] should = Mass(1, "trebuchet").Concat(Many(1, "builds trebuchet")).Concat(Mass(3, "trebuchet")).Concat(Many(4, "trebuchet out")).Concat(close).ToArray();
                Check(y.Wrong == null && y.Done.SequenceEqual(should), "besiege.engine-drill: the second trebuchet falls before it is in reserve: it is built again, and they roll out only with four in reserve (did: " + y.Saw + ")");
            }
            foreach (string when in new[] { "just rolled out", "while the first tower is built", "after the first tower", "after the towers and the ram" })
            foreach (int fall in when == "after the first tower" ? new[] { 1, 2 } : new[] { 1 })
            {
                var y = new SiegeYard { Working = 3 };
                int towers = when.StartsWith("after the towers") ? 2 : when == "after the first tower" ? 1 : 0;
                y.Until(() => y.At(Tr) == 4 && y.Towers == towers && (towers < 2 || y.Ram) && (when != "while the first tower is built" || y.Done.Last() == "builds tower"));
                int before = y.Done.Count;
                for (int i = 0; i < fall; i++) y.Falls(Tr);
                y.Until();
                string[] rest = close.Skip(towers == 2 ? 3 : towers + (when.StartsWith("while") ? 1 : 0)).ToArray(), should = Many(fall, "builds trebuchet").Concat(rest).ToArray();
                Check(y.Wrong == null && y.Done.Skip(before).SequenceEqual(should) && y.At(Tr) == 4, "besiege.engine-drill: " + (fall == 1 ? "a trebuchet falls " : "two trebuchets fall ") + when + ": " + (fall == 1 ? "it is" : "they are") + " built again before anything else, in place, not into reserve, and then the camp goes on where it was (did then: " + y.Since(before) + (y.Wrong == null ? "" : "; WRONG: " + y.Wrong) + ")");
            }

            // towers and ram that stand already
            foreach (var (towers, ram) in new[] { (2, true), (1, false), (0, true) })
            {
                var y = new SiegeYard { Working = 3 }.Has(towers, ram).Until();
                string[] should = Mass(4, "trebuchet").Concat(Many(4, "trebuchet out")).Concat(Many(2 - towers, "builds tower")).Concat(Many(ram ? 0 : 1, "builds ram")).ToArray();
                Check(y.Wrong == null && y.Done.SequenceEqual(should), "besiege.engine-drill: " + towers + (towers == 1 ? " tower stands" : " towers stand") + " already" + (ram ? ", and so does the ram" : "") + ": the trebuchets come first all the same, and then only what is missing (did: " + y.Saw + ")");
            }

            // only the towers and the ram
            foreach (bool mine in new[] { false, true })
            {
                var y = new SiegeYard { Rule = new DrillRule { Mode = 2 }, Mine = mine, Working = 3 }.Until();
                Check(y.Wrong == null && y.Done.SequenceEqual(close) && y.RollOuts == 0, "besiege.engines: with engines 2" + (mine ? ", and I defend in person" : "") + ", the camp builds both towers and the ram and nothing else (did: " + y.Saw + ")");
            }

            // I defend in person
            foreach (int way in new[] { 0, 3 })
            {
                var y = new SiegeYard { Mine = true, Working = 3, OnTheWay = way };
                y.Until();
                string[] first = Mass(4, "trebuchet").Concat(Mass(4, "fire onager")).Concat(Many(4, "trebuchet out")).ToArray();
                string note = way == 0 ? "" : ", an engine out of the reserve needing a while to its place";
                Check(y.Wrong == null && y.Done.SequenceEqual(first) && y.WaitingAtRollOut == 4, "besiege.fire-onagers: I defend the place in person" + note + ": four trebuchets and then four fire onagers go into reserve, only then do the trebuchets roll out, and while my engines work nothing more happens (did: " + y.Saw + ")");
                int before = y.Done.Count;
                y.Falls(Tr);
                y.Until();
                bool again = y.Since(before) == "builds trebuchet" && y.At(Tr) == 4;
                Check(y.Wrong == null && again && y.At(Fi) == 0, "besiege.fire-onagers: a trebuchet falls while my engines still work" + note + ": it is built again, and no fire onager takes its place (did then: " + y.Since(before) + ")");
                before = y.Done.Count;
                y.Working = 0;
                int firing = y.From();   // counted from before the first of them leaves
                y.Until();
                string[] swap = Enumerable.Range(0, 4).SelectMany(i => new[] { "trebuchet to reserve", "fire onager out" }).Concat(close).ToArray();
                Check(y.Wrong == null && y.Done.Skip(before).SequenceEqual(swap) && y.At(Fi) == 4, "besiege.fire-onagers: none of my engines works any more" + note + ": the fire onagers take the trebuchets' places one by one, then come the towers and the ram (did then: " + y.Since(before) + "; " + y.At(Fi) + " fire onagers in place)");
                Check(firing == 4 && y.Fewest >= 3, "besiege.fire-onagers: at least three engines keep firing meanwhile" + note + " (" + firing + " before the first leaves; the fewest at once: " + y.Fewest + ")");
                before = y.Done.Count;
                y.Falls(Fi);
                y.Until();
                Check(y.Wrong == null && y.At(Fi) == 4, "besiege.fire-onagers: a fire onager in place falls: four stand in place again in the end, as the storm waits for them (did then: " + y.Since(before) + "; " + y.At(Fi) + " in place)");
            }
            {
                var y = new SiegeYard { Mine = true, Working = 0 }.Until();
                Check(y.Wrong == null && y.Done.Take(16).SequenceEqual(Mass(4, "trebuchet").Concat(Mass(4, "fire onager"))) && y.At(Fi) == 4 && y.Towers == 2 && y.Ram, "besiege.fire-onagers: I defend in person without any engine at work: the trebuchets and the fire onagers are massed all the same, and in the end four fire onagers, both towers and the ram stand (did: " + y.Saw + ")");
                y = new SiegeYard { Mine = true, Working = 3, Rule = new DrillRule { Fire = false } }.Until();
                Check(y.Wrong == null && y.Done.SequenceEqual(Mass(4, "trebuchet").Concat(Many(4, "trebuchet out")).Concat(close)), "besiege.fire: I defend in person, and the order has fire 0: no fire onagers, the plain drill (did: " + y.Saw + ")");
                y = new SiegeYard { Mine = true, Working = 2, Rule = new DrillRule { Trebuchets = 2 } }.Until();
                bool wait = y.At(Tr) == 2 && y.At(Fi) == 0 && y.Towers == 0 && y.View.ReserveOf(Fi) == 4;
                y.Working = 0;
                y.Until();
                Check(y.Wrong == null && wait && y.At(Fi) == 4 && y.Towers == 2 && y.Ram, "besiege.fire-onagers: with two trebuchets wanted, two places stay empty while my engines work, and no fire onager goes there before they are silenced; then four stand in place (" + (wait ? "" : "didn't wait; ") + "did: " + y.Saw + ")");
            }
            // I come to the place, or leave it, in the middle
            foreach (int way in new[] { 0, 3 })
            {
                var y = new SiegeYard { Working = 3, OnTheWay = way };
                y.Until(() => y.At(Tr) == 4);
                y.Mine = true;
                int four = y.From();
                y.Until();
                bool wait = y.At(Fi) == 0;
                y.Working = 0;
                y.Until();
                Check(y.Wrong == null && wait && four == 4 && y.At(Fi) == 4 && y.Fewest >= 3 && y.Towers == 2 && y.Ram, "besiege.fire-onagers: I come to the place when the trebuchets have rolled out already" + (way == 0 ? "" : ", an engine out of the reserve needing a while to its place") + ": no fire onager stands before my engines are silenced, then they take the places one by one, and the towers and the ram stand in the end (" + (wait ? "" : "one stood too early; ") + "the fewest at once: "
                      + y.Fewest + "; did: " + y.Saw + ")");
            }
            {
                var y = new SiegeYard { Mine = true, Working = 3 };
                y.Until(() => y.View.ReserveOf(Fi) == 1);
                int before = y.Done.Count;
                y.Mine = false;
                y.Until();
                Check(y.Wrong == null && y.Done.Skip(before).SequenceEqual(Many(4, "trebuchet out").Concat(close)), "besiege.fire-onagers: I leave the place when one fire onager is in reserve: no more of them are built, and the plain drill goes on (did then: " + y.Since(before) + ")");
            }
        }

        private static void BesiegeStormsTests()
        {
            bool Asks(DrillRule r, bool down, bool mine, int working, int fires, int towers, bool ram, out string why) => SiegeDrill.Storms(r, down, mine, working, fires, towers, ram, out why);
            // every case there is, by the entry it belongs to
            var wrong = new Dictionary<string, List<string>>();
            var asked = new Dictionary<string, int>();
            int silent = 0;
            foreach (int mode in new[] { 1, 2, 0 })
            foreach (bool fire in new[] { true, false })
            foreach (bool down in new[] { false, true })
            foreach (bool mine in new[] { false, true })
            foreach (int working in new[] { 0, 1, 4 })
            foreach (int fires in new[] { 0, 3, 4 })
            foreach (int towers in new[] { 0, 1, 2 })
            foreach (bool ram in new[] { false, true })
            {
                bool should = mode == 2 ? down || towers == 2 && ram : mode == 1 && mine && fire ? down && working == 0 && fires >= 4 : down;
                string entry = mode == 2 ? "besiege.quick-storm" : mode == 1 && mine && fire ? "besiege.fire-onagers" : "besiege.who-storms";
                bool does = Asks(new DrillRule { Mode = mode, Fire = fire }, down, mine, working, fires, towers, ram, out string why);
                if (string.IsNullOrWhiteSpace(why)) silent++;
                if (!wrong.ContainsKey(entry)) { wrong[entry] = new List<string>(); asked[entry] = 0; }
                asked[entry]++;
                if (does != should)
                    wrong[entry].Add("engines " + mode + ", fire " + (fire ? 1 : 0) + ", walls " + (down ? "down" : "up") + (mine ? ", I defend" : "") + ", " + working + " of my engines, " + fires + " fire onagers, " + towers + " towers" + (ram ? " and the ram" : "") + ": " + (does ? "storms" : "doesn't"));
            }
            string Off(string entry) => asked[entry] + " cases asked, " + wrong[entry].Count + " wrong" + (wrong[entry].Count == 0 ? "" : ": " + string.Join(" / ", wrong[entry].Take(3)));
            Check(wrong["besiege.who-storms"].Count == 0, "besiege.who-storms: a camp whose storm waits for the walls storms once both stretches are down and not before, whatever engines stand, also against me in person when the order has fire 0 or leaves the engines to the game (" + Off("besiege.who-storms") + ")");
            Check(wrong["besiege.fire-onagers"].Count == 0, "besiege.fire-onagers: against me in person it storms once the walls are down, none of my engines works and four fire onagers stand in place, and not before (" + Off("besiege.fire-onagers") + ")");
            Check(wrong["besiege.quick-storm"].Count == 0, "besiege.quick-storm: with engines 2 it storms once both towers and the ram stand, or once the walls are down, and not before (" + Off("besiege.quick-storm") + ")");
            Check(silent == 0, "contract: SiegeDrill.Storms says why, whatever it answers (" + silent + " times it didn't)");
            // the limits, one by one
            foreach (var (what, mode, down, mine, working, fires, towers, ram, should, entry) in new[]
            {
                ("the walls stand, both towers and the ram too", 1, false, false, 0, 0, 2, true, false, "besiege.who-storms"), ("the walls are down, nothing else is ready", 1, true, false, 4, 0, 0, false, true, "besiege.who-storms"),
                ("I defend, the walls are down, one of my engines still works", 1, true, true, 1, 4, 2, true, false, "besiege.fire-onagers"), ("I defend, the walls are down, my engines are silent, three fire onagers stand", 1, true, true, 0, 3, 2, true, false, "besiege.fire-onagers"),
                ("I defend, the walls are down, my engines are silent, four fire onagers stand", 1, true, true, 0, 4, 0, false, true, "besiege.fire-onagers"), ("I defend, all is ready but the walls", 1, false, true, 0, 4, 2, true, false, "besiege.fire-onagers"),
                ("engines 2, the walls stand, two towers without the ram", 2, false, false, 0, 0, 2, false, false, "besiege.quick-storm"), ("engines 2, the walls stand, one tower and the ram", 2, false, false, 0, 0, 1, true, false, "besiege.quick-storm"),
                ("engines 2, the walls stand, both towers and the ram", 2, false, false, 4, 0, 2, true, true, "besiege.quick-storm"), ("engines 2, the walls are down, no tower yet", 2, true, false, 4, 0, 0, false, true, "besiege.quick-storm")
            })
            {
                bool does = Asks(new DrillRule { Mode = mode }, down, mine, working, fires, towers, ram, out string why);
                Check(does == should, entry + ": " + what + ": the camp " + (should ? "storms" : "doesn't storm yet") + " (" + (does ? "storms" : "doesn't") + ": " + why + ")");
            }
        }
    }
}
