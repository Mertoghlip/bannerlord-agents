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
        /// The unit order-harass (ontology/units.yaml): a group of lords harasses an enemy castle or town. Written from the unit's entries and its contract alone, without seeing the order
        /// built from them; each check begins with the id of the entry it tests. The order runs on a made-up world through Runner, with the game's thread replaced by catchers: a check looks
        /// at the moves the lords are given, at how the order ends and at the names in the messages, never at their wording or at the names of the order's own steps. What holds under any
        /// order isn't tested here: nobody is in a fight that could be helped, everybody has food for a month, and what becomes of a lord after the ending is left to the runner.
        /// </summary>
        private static void OrderHarassTests(string root)
        {
            var moveSink = Runner.MoveSink;
            var releaseSink = Runner.ReleaseSink;
            var thenSink = Runner.ThenSink;
            double danger = Library.DangerHours.Default;
            Library.DangerHours.Default = 3;   // as the orders run in the game
            try
            {
                Brain.Reset("smoketest-harass", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "harass_orcs"), "live", "all") }, null);
                Runner.Reset();
                new HarassBench().Run();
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

        /// <summary>Grishnakh, 1,000 strong, harasses Dale, alone or in a group, an hour at a time. He is where the check puts him: his moves are orders, nobody rides by himself here.</summary>
        private sealed class HarassBench
        {
            private const string Dale = "town_dale", West = "castle_west", Far = "castle_far";
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly Dictionary<string, string> _holder = new Dictionary<string, string>(), _village = new Dictionary<string, string>(), _besieger = new Dictionary<string, string>();
            private readonly Dictionary<string, float> _garrison = new Dictionary<string, float>();
            private readonly HashSet<string> _hidden = new HashSet<string>(), _villages = new HashSet<string>();
            private Action<Snapshot> _more;   // what else is so in the world of this check
            private SiegeRow _siege;
            private double _hour = 330000;
            private int _id = 14000, _read;
            private bool _seen, _peace;
            private PartyRow _me;

            // ---------- the world ----------

            // Dale is far from everything else in the made-up world. A lord of speed 4 covers 3.3 units an hour, a little less from ten at night till two: West Keep is ten to twelve hours from
            // Dale and Far Keep eighteen to twenty, so nothing here hangs on the hour of the day.
            private const float DaleX = 400, DaleY = 400, WestX = 365, FarX = 340;

            private static readonly Dictionary<string, (string Name, float X, float Y)> VillageAt = new Dictionary<string, (string, float, float)>
            {
                ["village_combe"] = ("Combe", 400, 408), ["village_archet"] = ("Archet", 393, 407), ["village_staddle"] = ("Staddle", 400, 416)   // 8, 10 and 16 from the walls
            };

            private static PartyRow Lord(string id, string name, string faction, double strength, double x, double y) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = (int)strength, SizeLimit = (int)strength, Strength = (float)strength, Speed = 4, FoodDays = 30, Gold = 5000,
                X = (float)x, Y = (float)y, Doing = "Hold", Spottable = true
            };

            private PartyRow Put(PartyRow p) { _parties.Add(p); _seen = false; return p; }
            private PartyRow Ours(string id, string name, double strength, double x, double y) => Put(Lord(id, name, "orcs", strength, x, y));
            private PartyRow Enemy(string id, string name, double strength, double x, double y) => Put(Lord(id, name, "player_k", strength, x, y));

            private PartyRow Band(string id, string name, double strength, double x, double y)
            {
                PartyRow p = Lord(id, name, "looters", strength, x, y);
                p.Kind = "bandit";
                p.Leader = null;
                return Put(p);
            }

            /// <summary>He leads an army of that strength in all, of which his own men are a third.</summary>
            private static void LeadsArmy(PartyRow p, double strength)
            {
                p.Strength = (float)(strength / 3);
                p.ArmyLeader = p.Id;
                p.ArmyMen = (int)strength;
                p.ArmyParties = 3;
                p.ArmyStrength = (float)strength;
            }

            private Snapshot Picture()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-harass";
                void Fort(string id, string name, string kind, string faction, float x, float garrison) => Add(s, new SettlementRow { Id = id, Name = name, Kind = kind, Faction = faction, X = x, Y = DaleY, Garrison = (int)garrison, GarrisonStrength = garrison, Militia = 100, WallLevel = 1, MarketFood = 200 });
                Fort(Dale, "Dale", "town", "player_k", DaleX, 800);
                Fort(West, "West Keep", "castle", "orcs", WestX, 500);
                Fort(Far, "Far Keep", "castle", "orcs", FarX, 2000);
                foreach (string v in _villages) Add(s, new SettlementRow { Id = v, Name = VillageAt[v].Name, Kind = "village", Faction = "player_k", X = VillageAt[v].X, Y = VillageAt[v].Y, Militia = 30, Bound = Dale, VillageState = "Normal" });
                s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" }, Allies = { "orcs" } };
                s.FactionNames["dg"] = "Dol Guldur";
                s.Factions["orcs"].Allies.Add("dg");
                s.Factions["player_k"].AtWar.Add("dg");
                _more?.Invoke(s);
                foreach (KeyValuePair<string, string> h in _holder) s.SettlementById[h.Key].Faction = h.Value;
                foreach (KeyValuePair<string, float> g in _garrison) s.SettlementById[g.Key].GarrisonStrength = g.Value;
                foreach (KeyValuePair<string, string> v in _village)
                {
                    s.SettlementById[v.Key].VillageState = v.Value;
                    s.SettlementById[v.Key].HitPoints = v.Value == "Looted" ? 0 : v.Value == "BeingRaided" ? 0.5f : 1;
                }
                foreach (KeyValuePair<string, string> b in _besieger)
                {
                    s.SettlementById[b.Key].Besieger = b.Value;
                    s.SettlementById[b.Key].BesiegedBy = _parties.FirstOrDefault(p => p.Id == b.Value)?.Faction ?? "orcs";
                }
                if (_siege != null) s.Sieges.Add(_siege);
                if (_peace)
                {
                    s.HostileToWatched.Remove("player_k");
                    s.HostileToPlayer.Remove("orcs");
                    s.Factions["orcs"].AtWar.Remove("player_k");
                    s.Factions["player_k"].AtWar.Remove("orcs");
                }
                foreach (string id in _hidden) s.WatchedSees.Remove(id);   // no lord of ours sees that one now
                return s;
            }

            private World Now() => Runner.WorldFor(Picture());

            /// <summary>Six in the morning of a day long after the last, and only Grishnakh about, near the walls of Dale unless the check says otherwise.</summary>
            private PartyRow Fresh(double x = 392, double y = 400)
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;
                _parties.Clear();
                _holder.Clear();
                _village.Clear();
                _besieger.Clear();
                _garrison.Clear();
                _hidden.Clear();
                _villages.Clear();
                _more = null;
                _siege = null;
                _peace = false;
                _me = Ours("me", "Grishnakh", 1000, x, y);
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

            private static void At(PartyRow p, double x, double y, string inside = null) { p.X = (float)x; p.Y = (float)y; p.InSettlement = inside; }

            /// <summary>Put due west (-1) or east (1) of a spot, so far off that he needs that many hours to it by the march clock, whatever the time of day.</summary>
            private void Off(PartyRow p, double hours, double x, double y, int side)
            {
                double near = 0, far = 12 * hours;
                for (int i = 0; i < 14; i++)
                {
                    double d = (near + far) / 2;
                    At(p, x + side * d, y);
                    if (Now().HoursTo(p, (float)x, (float)y) < hours) near = d; else far = d;
                }
            }

            private int Harass(params (string Name, double Value)[] settings) => Also(_me, null, null, null, settings);

            /// <summary>A lord is told to harass Dale. For Grishnakh, what the agent was told before and the moves given before no longer count.</summary>
            private int Also(PartyRow lord, string[] post = null, string[] lords = null, JObject next = null, params (string Name, double Value)[] settings) => Give(lord, Dale, post, lords, next, settings);

            private int Give(PartyRow lord, string at, string[] post, string[] lords, JObject next, (string Name, double Value)[] settings)
            {
                if (!_seen) Look();   // an order begins at once only for a lord the realm has seen where he stands
                if (lord == _me) { Told(); _moves.Clear(); }
                var o = new ToolOrder { Tool = "harass", Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = at, Then = next };
                if (post != null) o.Places.AddRange(post);
                if (lords != null) o.Lords.AddRange(lords);
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                Runner.Start(++_id, o);
                return _id;
            }

            private static JObject Next => JObject.Parse("{\"do\":\"patrol\",\"at\":\"castle_two\"}");

            // ---------- what came of it ----------

            /// <summary>What the orders told the agent since the last look, a message each.</summary>
            private List<string> Told()
            {
                Files.FlushAll();
                string all = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl"));
                string fresh = all.Length > _read ? all.Substring(_read) : "";
                _read = all.Length;
                return fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Where(j => (string)j["kind"] == "tool").Select(j => (string)j["text"]).ToList();
            }

            private static bool Once(List<string> told, params string[] names) => told.Count == 1 && names.All(n => told[0].IndexOf(n, StringComparison.Ordinal) >= 0);
            private static string Say(IEnumerable<string> told) => told.Any() ? "told: " + string.Join(" / ", told) : "told nothing";
            private static ToolInstance Run(int id) => Runner.All().FirstOrDefault(t => t.Id == id);

            /// <summary>How the order ended, as its last step says: free, fail or hold (null: it goes on).</summary>
            private static string End(int id)
            {
                ToolInstance t = Run(id);
                if (t == null) return "dropped";
                return !t.Finished ? null : t.State != null && t.Def.States.TryGetValue(t.State, out StateDef s) && s.End != null ? s.End : "stopped";
            }

            /// <summary>The holding its last step names for the guard he goes on afterwards (null: none, so the runner takes the nearest).</summary>
            private string GuardAt(int id)
            {
                ToolInstance t = Run(id);
                string text = t?.Def?.Json == null || t.State == null ? null : (string)JObject.Parse(t.Def.Json)["states"]?[t.State]?["guard_at"];
                return text == null ? null : Expr.Parse(text).Eval(Runner.ScopeOf(id, Now())) as string;
            }

            /// <summary>He goes on guard at that place; when the order has no post, at none it names or at our nearest, West Keep.</summary>
            private bool Guards(int id, string place) { string at = GuardAt(id); return place == null ? at == null || at == West : at == place; }

            /// <summary>What the agent was told by the hour in which the order ended, if it did within so many hours. Later words are no longer this order's.</summary>
            private List<string> ToldAtEnd(int id, int most) { Until(() => !Goes(id), most); return Told(); }

            private static bool Goes(int id) => End(id) == null;
            private IEnumerable<Move> Of(int id) => _moves.Where(m => m.Key == id).Select(m => m.Value);
            private Move Last(int id) => Of(id).LastOrDefault();
            private bool Roams(int id) => Goes(id) && Last(id).Verb == "patrol" && Last(id).Place == Dale;
            private bool Strikes(int id, PartyRow foe) => Goes(id) && Last(id).Verb == "engage" && Last(id).Party == foe.Id;
            private bool Shelters(int id, string place) => Goes(id) && Last(id).Verb == "enter" && Last(id).Place == place;
            private bool Raids(int id, string village) => Goes(id) && Last(id).Verb == "raid" && Last(id).Place == village;
            private bool Closes(int id, PartyRow mate) => Goes(id) && Last(id).Verb == "toward" && Last(id).Party == mate.Id;
            private bool Posts(int id, PartyRow camp) => Goes(id) && Last(id).Verb == "shadow" && Last(id).Party == camp.Id;
            private bool Camps(int id) => Goes(id) && Last(id).Verb == "besiege" && Last(id).Place == Dale;
            private static string Show(Move m) => m.Verb + " " + (m.Party ?? m.Place ?? "") + (m.Verb == "shadow" || m.Verb == "toward" ? " at " + Math.Round(m.X) + ", " + Math.Round(m.Y) : "");

            private string Did(int id)
            {
                var shown = new List<string>();
                foreach (Move m in Of(id)) if (shown.Count == 0 || shown[shown.Count - 1] != Show(m)) shown.Add(Show(m));
                if (shown.Count > 9) shown = shown.Take(4).Concat(new[] { "..." }).Concat(shown.Skip(shown.Count - 4)).ToList();
                return (shown.Count == 0 ? "no move" : string.Join("; ", shown)) + "; " + (Goes(id) ? "goes on" : "ended as " + End(id) + (GuardAt(id) is string g ? ", guard at " + g : ""));
            }

            private static string N(double d) => d.ToString("#,0.##", CultureInfo.InvariantCulture);
            private static (string, double)[] S(params (string, double)[] settings) => settings;
            private static string With((string Name, double Value)[] settings) => settings.Length == 0 ? "" : "with " + string.Join(" and ", settings.Select(s => s.Name + " " + N(s.Value))) + ", ";

            /// <summary>The entry a check is about: the rule itself, or, when the order gives an option, that option's setting.</summary>
            private static string Entry(string rule, (string Name, double Value)[] settings) =>
                (settings.Length == 0 ? rule : "harass." + (settings[0].Name == "reach_hours" ? "reach" : settings[0].Name == "caution" ? "shelter-at" : settings[0].Name.Replace('_', '-'))) + ": " + With(settings);

            public void Run()
            {
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => { };
                Runner.ThenSink = (id, then) => { };
                Shape();
                Roam();
                Strike();
                WhomFirst();
                WhoGoes();
                ChaseWeighed();
                ChaseTooFar();
                ChaseNoCloser();
                ChaseLost();
                ChaseAndOthers();
                Raid();
                RaidGivenUp();
                ShelterWhen();
                ShelterWhere();
                NoShelter();
                ComeBack();
                ComeBackTogether();
                ShelterChanged();
                ShelterBesieged();
                ShelterEnds();
                GoHome();
                GoHomeGroup();
                GoHomeNeverThere();
                CloseUp();
                SiegePost();
                SiegeHowFar();
                SiegeStays();
                Storm();
                InCamp();
                AfterSiege();
                PlaceEnds();
                RanksLow();
                WhatFirst();
                OverWithNowhereToGuard();
                NotSentOutAgain();
                SavedAndLoaded();
            }

            /// <summary>The contract's table, and the settings' values and limits.</summary>
            private void Shape()
            {
                ToolDef d = Library.Get("harass");
                Check(d != null && d.Valid && d.Kind == "tool" && d.At == "enemy_fort" && d.Lords && d.Places == "own_fort" && d.Target == null, "contract: harass is an order of the kind tool, given at an enemy castle or town, with lords for his group and places for his post, a castle or town of ours ("
                      + (d == null ? "there is none" : d.Kind + ", " + (d.At ?? "nothing") + ", " + (d.Lords ? "lords" : "no lords") + ", " + (d.Places ?? "no places") + (d.Valid ? "" : "; " + string.Join("; ", d.Problems))) + ")");
                if (d == null) return;
                var options = new (string Entry, string Name, double Value, double Min, double Max)[]
                {
                    ("harass.radius", "radius", 12, 4, 40), ("harass.standoff", "standoff", 4, 1, 15), ("harass.reach", "reach_hours", 8, 2, 24), ("harass.strike-below", "strike_below", 0.75, 0.1, 2), ("harass.enough", "enough", 2, 1, 5),
                    ("harass.keep-hours", "keep_hours", 4, 1, 24), ("harass.raids", "raids", 1, 0, 1), ("harass.raid-below", "raid_below", 0.5, 0.1, 2), ("harass.shelter-at", "shelter_at", 1.2, 0.3, 5), ("harass.withdraw-at", "withdraw_at", 1, 0, 5),
                    ("harass.withdraw-hours", "withdraw_hours", 12, 1, 96), ("harass.min-ranks", "min_ranks", 0.4, 0, 1), ("harass.keep", "keep", 5, 2, 15), ("harass.storm-margin", "storm_margin", 1.5, 0, 5), ("orders.idle-days", "idle_days", 4, 0, 30)
                };
                string[] own = d.Settings.Keys.Where(k => !Library.Shared(k)).OrderBy(k => k).ToArray();
                Check(own.SequenceEqual(options.Select(x => x.Name).OrderBy(k => k)), "contract: harass has the options of the contract's table and no others of its own (" + string.Join(", ", own) + ")");
                foreach (var (entry, name, value, min, max) in options)
                {
                    SettingDef o = d.Settings.TryGetValue(name, out SettingDef found) ? found : null;
                    Check(o != null && Math.Abs(o.Default - value) < 1e-9 && Math.Abs(o.Min - min) < 1e-9 && Math.Abs(o.Max - max) < 1e-9, entry + ": the option " + name + " is " + N(value) + ", from " + N(min) + " to " + N(max) + " (" + (o == null ? "there is none" : N(o.Default) + ", " + N(o.Min) + " to " + N(o.Max)) + ")");
                }
                Check(d.Settings.ContainsKey("caution"), "contract: caution stays an option of harass");
            }

            // ---------- roaming, striking ----------

            private void Roam()
            {
                foreach (var (at, name) in new[] { (Dale, "the town of Dale"), ("castle_men", "the castle Fornost") })
                {
                    Fresh();
                    if (at == Dale) At(_me, 430, 440); else At(_me, 200, 130);
                    int id = Give(_me, at, null, null, Next, S());
                    bool set = Last(id).Verb == "patrol";
                    Hours(4, () => _me.X -= 3);
                    if (at == Dale) At(_me, 392, 402); else At(_me, 178, 104);
                    Hours(24 * 3);
                    Move m = Last(id);
                    List<string> told = Told();
                    Check(set && Goes(id) && Of(id).All(x => x.Verb == "patrol" && x.Place == at) && Math.Abs(m.R - 12) < 0.01 && Math.Abs(m.R0 - 4) < 0.01, "harass.roams: he roams the ground round " + name + ", within 12 of its walls and no nearer than 4, and does so three days later, though he carries a next order and has no post ("
                          + Did(id) + ", within " + N(m.R) + ", no nearer than " + N(m.R0) + ")");
                    Check(told.Count == 0, "harass.tells: and nobody is told that he is there (" + Say(told) + ")");
                }
                Fresh();
                int own = Harass(("radius", 20), ("standoff", 7));
                Hours(1);
                Check(Roams(own) && Math.Abs(Last(own).R - 20) < 0.01 && Math.Abs(Last(own).R0 - 7) < 0.01, "harass.radius: with radius 20 and standoff 7 he roams within 20 and no nearer than 7 (" + Did(own) + ", within " + N(Last(own).R) + ", no nearer than " + N(Last(own).R0) + ")");
            }

            private void Strike()
            {
                // the odds: at the bar he strikes, just over it he doesn't
                foreach (var (strength, set, strikes) in new (double, (string, double)[], bool)[] { (740, S(), true), (750, S(), true), (760, S(), false), (500, S(("strike_below", 0.5)), true), (510, S(("strike_below", 0.5)), false), (1100, S(("strike_below", 1.1)), true) })
                {
                    Fresh();
                    PartyRow foe = Enemy("one", "Halbarad", strength, 404, 405);
                    int id = Harass(set);
                    Hours(2);
                    List<string> told = Told();
                    Check((strikes ? Strikes(id, foe) : Roams(id)) && told.Count == 0, Entry("harass.strikes", set) + "an enemy lord of " + N(strength) + " near Dale, against his 1,000: he " + (strikes ? "strikes him" : "leaves him be") + ", and nobody is told (" + Did(id) + "; " + Say(told) + ")");
                }
                // near the place: within one and a half times his area
                foreach (var (off, set, strikes) in new (double, (string, double)[], bool)[] { (17, S(), true), (19.5, S(), false), (28, S(("radius", 20)), true), (32, S(("radius", 20)), false), (8, S(("radius", 6)), true), (10.5, S(("radius", 6)), false) })
                {
                    Fresh(DaleX + off - 9);
                    PartyRow foe = Enemy("one", "Halbarad", 300, DaleX + off, 400);
                    int id = Harass(set);
                    Hours(2);
                    Check(strikes ? Strikes(id, foe) : Roams(id), "harass.strike-area: " + With(set) + "a weak enemy " + N(off) + " from the walls of Dale and 9 from him: he " + (strikes ? "strikes him" : "leaves him be, too far from the place") + " (" + Did(id) + ")");
                }
                // within his reach, in hours of his own march
                foreach (var (x, y, reach, strikes, what) in new (double, double, double, bool, string)[]
                {
                    (400, 460, 0, false, "he is still 60 from Dale, and a weak enemy stands before its walls, 15 hours from him"), (400, 422, 0, true, "he is 22 from Dale, and a weak enemy stands before its walls, 4 hours from him"),
                    (392, 392, 2, false, "with reach_hours 2, a weak enemy is five hours from him"), (400, 405, 2, true, "with reach_hours 2, a weak enemy is an hour from him")
                })
                {
                    Fresh(x, y);
                    PartyRow foe = Enemy("one", "Halbarad", 300, 402, 408.5);
                    int id = reach == 0 ? Harass() : Harass(("reach_hours", reach));
                    Hours(2);
                    Check(strikes ? Strikes(id, foe) : Roams(id), "harass.reach: " + what + ": he " + (strikes ? "strikes him" : "doesn't strike him") + " (" + Did(id) + ")");
                }
                // whom he strikes at all
                foreach (string what in new[] { "army", "band", "walls" })
                {
                    Fresh();
                    PartyRow foe = what == "band" ? Band("one", "Reavers", 300, 404, 405) : Enemy("one", "Halbarad", 300, 404, 405);
                    if (what == "army") LeadsArmy(foe, 700);
                    if (what == "walls") At(foe, DaleX, DaleY, Dale);
                    int id = Harass();
                    Hours(3);
                    Check(what == "army" ? Strikes(id, foe) : Roams(id), "harass.strikes: " + (what == "army" ? "an enemy army of 700 near Dale: he strikes it" : what == "band" ? "a band of bandits near Dale is no enemy lord or army: he leaves it be" : "a weak enemy lord is inside Dale: one behind walls isn't struck") + " (" + Did(id) + ")");
                }
            }

            private void WhomFirst()
            {
                // the weakest first, each together with those who could join him: with join_hours 2 only one close by could
                foreach (bool joined in new[] { false, true })
                {
                    Fresh(396, 400);
                    PartyRow weak = Enemy("one", "Halbarad", 250, 404, 410), alone = Enemy("two", "Theoden", 450, 404, 388);   // all three are no danger to him
                    if (joined) Enemy("three", "Faramir", 350, 405, 411);
                    int id = Harass(("join_hours", 2));
                    Hours(2);
                    Check(Strikes(id, joined ? alone : weak), "contract, several enemies he could strike: " + (joined ? "Halbarad's 250 with Faramir's 350 beside him, and Theoden's 450 alone 22 away: Theoden is the weakest together with those who could join him, so he is struck"
                                                                                                                         : "Halbarad's 250 and Theoden's 450, 22 apart: he strikes Halbarad, the weakest") + " (" + Did(id) + ")");
                }
            }

            private void WhoGoes()
            {
                // three lords in a line, 3, 6 and 9 from the enemy, whoever got his order first
                foreach (var (foeStrength, set, wanted) in new (double, (string, double)[], int)[]
                {
                    (400, S(), 1), (500, S(), 1), (510, S(), 2), (700, S(), 2), (1400, S(), 3), (700, S(("enough", 1)), 1), (400, S(("enough", 5)), 2), (410, S(("enough", 5)), 3)
                })
                {
                    string wrong = null;
                    foreach (bool backwards in new[] { false, true })
                    {
                        Fresh(400, 409);
                        PartyRow second = Ours("b", "Radbug", 1000, 400, 406), third = Ours("c", "Ufthak", 1000, 400, 403);
                        var ids = new Dictionary<string, int>();
                        foreach (PartyRow p in backwards ? new[] { third, second, _me } : new[] { _me, second, third }) ids[p.Id] = Also(p, null, null, null, set);
                        Hours(1);
                        PartyRow foe = Enemy("one", "Halbarad", foeStrength, 400, 412);   // they are all at the place when he comes
                        string Who() => string.Join(", ", new[] { _me, second, third }.Where(p => Strikes(ids[p.Id], foe)).Select(p => p.Name));
                        Hours(3);
                        string first = Who();
                        Hours(2);
                        string later = Who(), expected = string.Join(", ", new[] { _me, second, third }.Take(wanted).Select(p => p.Name));
                        if (first != expected || later != expected) wrong = (wrong == null ? "" : wrong + "; ") + (backwards ? "the farthest ordered first: " : "") + "struck by " + (first == "" ? "nobody" : first) + ", two hours later by " + (later == "" ? "nobody" : later);
                    }
                    Check(wrong == null, Entry("harass.strikes", set) + "Grishnakh, Radbug and Ufthak, 1,000 each, are 3, 6 and 9 from an enemy of " + N(foeStrength) + ": " + (wanted == 1 ? "the nearest alone goes" : wanted == 2 ? "the two nearest go and the third roams on" : "all three go")
                          + ", whoever got his order first (" + (wrong ?? "so it was") + ")");
                }
            }

            // ---------- a chase ----------

            /// <summary>He chases Halbarad, and it is the hour in which he set out.</summary>
            private int Chases(out PartyRow foe, double strength = 400, double gap = 10, params (string, double)[] set)
            {
                PartyRow f = foe = Enemy("one", "Halbarad", strength, _me.X + gap, _me.Y);
                int id = Harass(set);
                Until(() => Strikes(id, f), 3);
                return id;
            }

            private void ChaseWeighed()
            {
                foreach (var (start, then, set, on, what) in new (double, double, (string, double)[], bool, string)[]
                {
                    (400, 1000, S(), true, "grows from 400 to 1,000: at odds of 1 he chases on"), (400, 1010, S(), false, "grows from 400 to 1,010, just over odds of 1"),
                    // caution is 1.5, below shelter_at here, so that is his bar for shelter, and this enemy stays under it
                    (1400, 1490, S(("strike_below", 1.5), ("shelter_at", 5)), true, "grows from 1,400 to 1,490, while his bar for striking is 1.5: that one counts, being the higher, and he chases on")
                })
                {
                    Fresh();
                    int id = Chases(out PartyRow foe, start, 14, set);
                    bool chased = Strikes(id, foe);
                    foe.Strength = (float)then;
                    void Closer() => _me.X += 1.2f;   // he gains all the time: only the odds are the point
                    Hours(2, Closer);
                    bool early = !Strikes(id, foe);
                    Hours(3, Closer);
                    List<string> told = Told();
                    Check(chased && !early && Strikes(id, foe) == on && Goes(id) && told.Count == 0, "harass.chase-ends: an enemy he chases " + what + (on ? "" : ": he weighs it again every three hours, so he still chases him two hours after he set out, and gives him up within five") + "; nobody is told (" + (chased ? "" : "he never set out; ")
                          + (early ? "gave him up within two hours; " : "") + Did(id) + "; " + Say(told) + ")");
                }
            }

            private void ChaseTooFar()
            {
                foreach (bool small in new[] { false, true })
                {
                    Fresh(small ? 392 : 384);
                    int id = Chases(out PartyRow foe, 400, small ? 14 : 18, small ? S(("radius", 6)) : S());
                    double leash = small ? 18 : 36;
                    bool chased = Strikes(id, foe);
                    while (foe.X + 2 <= DaleX + leash - 2) Hours(1, () => { foe.X += 2; _me.X = Math.Min(foe.X - 1.5f, _me.X + 3.1f); });
                    bool on = Strikes(id, foe);
                    foe.X = (float)(DaleX + leash + 2.5);
                    _me.X = foe.X - 1;
                    Hours(2);
                    List<string> told = Told();
                    Check(chased && on && Roams(id) && told.Count == 0, "harass.leash: " + (small ? "with radius 6, " : "") + "he gains on an enemy who rides away from Dale: " + N(leash - 2) + " from the walls he still chases him, beyond " + N(leash) + ", three times his area, he gives him up and roams again, and nobody is told ("
                          + (on ? "" : "gave him up before; ") + Did(id) + "; " + Say(told) + ")");
                }
            }

            private void ChaseNoCloser()
            {
                // twelve hours in which he gains, one unit and a bit an hour
                Fresh(384);
                int id = Chases(out PartyRow slow, 400, 18);
                Hours(12, () => _me.X += 1.2f);
                Check(Strikes(id, slow), "harass.chase-hours: for twelve hours he comes closer to the enemy he chases: he chases on (" + Did(id) + ")");

                // no closer: given up after six hours, left alone for as long, then struck again
                Fresh();
                id = Chases(out PartyRow foe);
                bool chased = Strikes(id, foe);
                Hours(5);
                bool on = Strikes(id, foe);
                int after = Until(() => !Strikes(id, foe), 3);
                bool roams = Roams(id), never = true;
                for (int h = 0; h < 5; h++) { Hours(1); never &= !Strikes(id, foe); }
                Hours(3);
                List<string> told = Told();
                Check(chased && on && after > 0 && roams, "harass.chase-hours: he gets no closer to an enemy: after five hours he still chases him, after six he gives him up and roams (" + (on ? "" : "gave him up before; ") + Did(id) + ")");
                Check(after > 0 && never && Strikes(id, foe), "harass.chase-ends: and he leaves that enemy alone for six hours: in the next five he doesn't go at him again, eight hours later he has (" + (never ? "" : "went at him before; ") + Did(id) + ")");
                Check(told.Count == 0, "harass.tells: and none of it is told (" + Say(told) + ")");

                // the same after bad odds and after a chase that led too far
                foreach (bool odds in new[] { true, false })
                {
                    Fresh();
                    id = Chases(out PartyRow other);
                    if (odds) { other.Strength = 1100; Until(() => !Strikes(id, other), 5, () => _me.X += 1.2f); other.Strength = 400; }
                    else { At(other, DaleX + 39, 400); At(_me, DaleX + 38, 400); Until(() => !Strikes(id, other), 3); At(other, 404, 400); At(_me, 394, 400); }
                    bool gaveUp = !Strikes(id, other);
                    never = true;
                    for (int h = 0; h < 5; h++) { Hours(1); never &= !Strikes(id, other); }
                    Hours(3);
                    Check(gaveUp && never && Strikes(id, other), "harass.chase-ends: he gave an enemy up " + (odds ? "for bad odds" : "because the chase led too far") + ": though that one is near Dale and weak now, he leaves him alone for six hours, and then strikes him again (" + (gaveUp ? "" : "he never gave him up; ") + (never ? "" : "went at him before; ") + Did(id) + ")");
                }

                // the one he leaves alone doesn't keep him from the next
                Fresh();
                id = Chases(out PartyRow left, 400, 10, ("join_hours", 0));
                Until(() => !Strikes(id, left), 9);
                PartyRow next = Enemy("two", "Theoden", 500, 398, 409);
                Hours(2);
                Check(Strikes(id, next), "contract, several enemies he could strike: he leaves Halbarad alone after a chase, and Theoden, who isn't as weak, comes near: he strikes Theoden (" + Did(id) + ")");
            }

            private void ChaseLost()
            {
                foreach (string how in new[] { "sight", "walls", "beaten" })
                {
                    Fresh();
                    int id = Chases(out PartyRow foe);
                    bool chased = Strikes(id, foe);
                    Hours(1, () => _me.X += 2);
                    int moves = _moves.Count;
                    if (how == "sight") { _hidden.Add(foe.Id); foe.X += 20; } else if (how == "walls") At(foe, DaleX, DaleY, Dale); else _parties.Remove(foe);
                    Hours(1);
                    bool atOnce = Roams(id);
                    Hours(2);
                    List<string> told = Told();
                    Check(chased && (atOnce || how != "sight") && Roams(id) && _moves.Skip(moves).All(m => m.Value.Verb == "patrol") && told.Count == 0, (how == "sight" ? "harass.loses-sight: he loses sight of the enemy he chases: he goes back to his ground at once, without looking for him"
                          : how == "walls" ? "harass.strikes: the enemy he chases gets behind the walls of Dale: he goes back to his ground" : "harass.tells: the enemy he chases is beaten or captured by others: he goes back to his ground") + ", and nobody is told (" + Did(id) + "; " + Say(told) + ")");
                }
            }

            /// <summary>On a chase only the others are a danger. With join_hours 0 nobody else counts in the fight he chose.</summary>
            private void ChaseAndOthers()
            {
                Fresh();
                int id = Chases(out PartyRow foe, 400, 10, ("join_hours", 0));
                bool chased = Strikes(id, foe);
                foe.Strength = 1300;
                Hours(1, () => _me.X += 1.2f);
                Check(chased && Strikes(id, foe), "contract, on a chase: the enemy he chases grows to 1,300, more than his bar for shelter: that one works only through the chase, so an hour later he hasn't gone into shelter (" + Did(id) + ")");

                Fresh();
                id = Chases(out foe, 400, 10, ("join_hours", 0));
                chased = Strikes(id, foe);
                Enemy("two", "Theoden", 1300, _me.X + 5, 406);
                Hours(1, () => _me.X += 1.2f);
                Check(chased && Shelters(id, West), "contract, on a chase: another enemy of 1,300 comes near him: he breaks the chase off and takes shelter (" + Did(id) + ")");
            }

            // ---------- raids ----------

            private void Raiding(string village, bool on)
            {
                _me.Raiding = on ? village : null;
                _me.InBattle = on;
                _village[village] = on ? "BeingRaided" : "Looted";
                if (on) At(_me, VillageAt[village].X, VillageAt[village].Y);
            }

            private void Raid()
            {
                // with 1,000 men he needs more than a day to loot a village: an enemy 14 hours off comes in time, one days away doesn't
                foreach (var (foes, set, raids, what) in new ((double Strength, double Hours)[], (string, double)[], bool, string)[]
                {
                    (new (double, double)[0], S(), true, "no enemy is about"), (new (double, double)[] { (500, 14) }, S(), true, "500 are 14 hours from Combe, half of our side there"), (new (double, double)[] { (510, 14) }, S(), false, "510 are 14 hours from Combe, just more than half of our side there"),
                    (new (double, double)[] { (300, 14), (300, 15) }, S(), false, "two enemies of 300 are 14 and 15 hours from Combe, 600 together"), (new (double, double)[] { (5000, 70) }, S(), true, "5,000 are 70 hours from Combe, too far to come before it is looted"),
                    (new (double, double)[] { (800, 14) }, S(("raid_below", 0.8)), true, "800 are 14 hours from Combe"), (new (double, double)[] { (810, 14) }, S(("raid_below", 0.8)), false, "810 are 14 hours from Combe"), (new (double, double)[0], S(("raids", 0)), false, "no enemy is about")
                })
                {
                    Fresh(396, 404);
                    _villages.Add("village_combe");
                    for (int i = 0; i < foes.Length; i++) Off(Enemy("far" + i, i == 0 ? "Halbarad" : "Theoden", foes[i].Strength, 0, 0), foes[i].Hours, 400, 408, 1);
                    int id = Harass(set);
                    Hours(2);
                    List<string> told = Told();
                    Check((raids ? Raids(id, "village_combe") : Roams(id)) && told.Count == 0, Entry("harass.raids-villages", set) + what + ": he " + (raids ? "raids Combe" : "doesn't raid Combe") + ", and nobody is told (" + Did(id) + "; " + Say(told) + ")");
                }
                // in his area, that is within its radius of the walls
                foreach (var (village, set, raids) in new[] { ("village_staddle", S(), false), ("village_staddle", S(("radius", 20)), true), ("village_combe", S(("radius", 6)), false) })
                {
                    Fresh(396, 404);
                    _villages.Add(village);
                    int id = Harass(set);
                    Hours(2);
                    Check(raids ? Raids(id, village) : Roams(id), "harass.raids-villages: " + With(set) + VillageAt[village].Name + " is " + (village == "village_combe" ? "8" : "16") + " from the walls: " + (raids ? "in his area, he raids it" : "not in his area, he leaves it be") + " (" + Did(id) + ")");
                }
                // two of ours side by side: our side there is both
                Fresh(396, 404);
                _villages.Add("village_combe");
                PartyRow mate = Ours("b", "Radbug", 1000, 397, 404);
                Off(Enemy("far", "Halbarad", 800, 0, 0), 14, 400, 408, 1);
                Also(mate);
                int both = Harass();
                Hours(2);
                Check(Raids(both, "village_combe"), "harass.raids-villages: 800 are 14 hours from Combe, and Radbug, 1,000 as he, harasses beside him: our side there is both of them, and he raids it (" + Did(both) + ")");
                // one of his group who couldn't be there within eight hours isn't there
                Fresh(396, 404);
                _villages.Add("village_combe");
                PartyRow late = Ours("b", "Radbug", 1000, 397, 404);
                Off(late, 14, 400, 408, -1);
                Off(Enemy("far", "Halbarad", 800, 0, 0), 14, 400, 408, 1);
                Also(late);
                int alone = Harass();
                Hours(2);
                Check(!Raids(alone, "village_combe"), "harass.raids-villages: the same with Radbug 14 hours away: he doesn't count there, 800 are too many for one, and he doesn't raid it (" + Did(alone) + ")");

                // one after the other, and a looted one is left alone
                Fresh(396, 404);
                _villages.Add("village_combe");
                _villages.Add("village_archet");
                _villages.Add("village_staddle");
                int raid = Harass();
                var looted = new List<string>();
                for (int n = 0; n < 4 && Until(() => Last(raid).Verb == "raid", 3) >= 0; n++)
                {
                    string v = Last(raid).Place;
                    looted.Add(v);
                    if (!VillageAt.ContainsKey(v)) break;   // a village far from Dale
                    Raiding(v, true);
                    Hours(4);
                    Raiding(v, false);
                    Hours(1);
                }
                List<string> said = Told();
                Check(looted.OrderBy(v => v).SequenceEqual(new[] { "village_archet", "village_combe" }) && Roams(raid) && said.Count == 0, "harass.raids-villages: he raids the two villages in his area one after the other, neither twice, and then roams again; nobody is told (" + string.Join(", ", looted) + "; " + Did(raid) + "; " + Say(said) + ")");
            }

            private void RaidGivenUp()
            {
                // before it has begun
                Fresh(396, 404);
                _villages.Add("village_combe");
                int id = Harass();
                Until(() => Last(id).Verb == "raid", 2);
                bool rides = Raids(id, "village_combe");
                Off(Enemy("far", "Halbarad", 900, 0, 0), 14, 400, 408, 1);
                Hours(2);
                Check(rides && Roams(id), "harass.raid-begun: on his way to raid Combe 900 come within 14 hours of it: the raid hasn't begun, so he gives it up and roams (" + Did(id) + ")");

                // begun: nothing takes him out of it, and only afterwards he takes shelter
                Fresh(396, 404);
                _villages.Add("village_combe");
                id = Harass();
                Until(() => Last(id).Verb == "raid", 2);
                rides = Raids(id, "village_combe");
                Raiding("village_combe", true);
                Hours(1);
                int moves = _moves.Count;
                Enemy("one", "Halbarad", 2000, 404, 413);
                Hours(5);
                List<string> told = Told();
                bool held = Goes(id) && _moves.Skip(moves).All(m => m.Value.Verb == "raid") && told.Count == 0;
                string did = Did(id);
                Raiding("village_combe", false);
                Hours(1);
                Check(rides && held, "harass.raid-begun: he is raiding Combe when 2,000 come up: the raid holds him, so he is given no other move until it is looted, and nobody is told (" + did + "; " + Say(told) + ")");
                Check(rides && held && Shelters(id, West), "harass.shelters: and once Combe is looted, with that enemy still beside him, he takes shelter (" + Did(id) + ")");
            }

            // ---------- shelter ----------

            private void ShelterWhen()
            {
                foreach (var (strength, set, shelters, what) in new (double, (string, double)[], bool, string)[]
                {
                    (1190, S(), false, ""), (1200, S(), true, ""), (1490, S(("shelter_at", 2)), false, "where caution, 1.5, is the lower of the two and counts, "), (1500, S(("shelter_at", 2)), true, "where caution, 1.5, is the lower of the two and counts, "),
                    (1990, S(("shelter_at", 2), ("caution", 0)), false, "where only shelter_at counts, "), (2000, S(("shelter_at", 2), ("caution", 0)), true, "where only shelter_at counts, "),
                    (890, S(("caution", 0.9)), false, ""), (900, S(("caution", 0.9)), true, ""), (1200, S(("caution", 5)), true, "")
                })
                {
                    Fresh();
                    Enemy("one", "Halbarad", strength, 398, 404);
                    int id = Harass(set);
                    Hours(1);
                    List<string> told = Told();
                    Check((shelters ? Shelters(id, West) : Roams(id)) && told.Count == 0, Entry("harass.shelters", set) + what + "an enemy of " + N(strength) + " two hours from his 1,000: he " + (shelters ? "takes shelter in West Keep" : "roams on") + ", and nobody is told (" + Did(id) + "; " + Say(told) + ")");
                }
                // how far he looks ahead: his reach at the most
                foreach (var (hours, set, shelters) in new (double, (string, double)[], bool)[] { (6, S(), true), (10, S(), false), (4, S(("reach_hours", 2)), false) })
                {
                    Fresh();
                    Off(Enemy("one", "Halbarad", 1500, 0, 0), hours, _me.X, _me.Y, 1);
                    int id = Harass(set);
                    Hours(1);
                    Check(shelters ? Shelters(id, West) : Roams(id), "harass.reach: " + With(set) + "1,500 are " + N(hours) + " hours from him, who is eight from West Keep: " + (shelters ? "within the 8 hours he looks ahead, so he takes shelter" : "farther than he looks ahead, so he roams on") + " (" + Did(id) + ")");
                }
                // two enemies together, and two fights that are never added up
                foreach (bool band in new[] { false, true })
                {
                    Fresh();
                    Enemy("one", "Halbarad", 800, 398, 404);
                    if (band) Band("two", "Reavers", 800, 398, 396); else Enemy("two", "Theoden", 800, 398, 396);
                    int id = Harass();
                    Hours(1);
                    Check(band ? Roams(id) : Shelters(id, West), "guard.danger: Halbarad's 800 and " + (band ? "a band of 800 are near him: two fights that are never added up, so he roams on" : "Theoden's 800 are near him, 1,600 together: he takes shelter") + " (" + Did(id) + ")");
                }
                // only those who could be at him before he is behind walls
                Fresh(369, 403);
                PartyRow late = Enemy("one", "Halbarad", 1500, 391, 403);
                int near = Harass();
                Hours(2);
                bool calm = Roams(near);
                At(late, 372, 404);
                Hours(1);
                Check(calm && Shelters(near, West), "guard.danger: he is an hour and a half from West Keep and 1,500 are six and a half hours from him: he would be behind walls long before, so he rides on; once they are an hour from him he takes shelter (" + (calm ? "" : "he took shelter before; ") + Did(near) + ")");
            }

            /// <summary>A castle of ours is besieged by enemies who aren't about themselves, so that they are no part of the danger to him.</summary>
            private void Besieged(string place) => _more = s => s.SettlementById[place].BesiegedBy = "player_k";

            private void ShelterWhere()
            {
                foreach (var (strength, how, wanted, what) in new (double, string, string, string)[]
                {
                    (1300, "", West, "West Keep would hold with him inside, and he reaches it first"), (5000, "", Far, "West Keep wouldn't hold against 5,000 with him inside, Far Keep would"),
                    (1300, "lost", Far, "West Keep is the enemy's"), (1300, "besieged", Far, "West Keep is besieged"), (1300, "ally", "castle_dg", "An ally's castle whose defenders we see is nearer than West Keep and would hold")
                })
                {
                    Fresh();
                    Enemy("one", "Halbarad", strength, 398, 404);
                    if (how == "lost") _holder[West] = "player_k";
                    if (how == "besieged") Besieged(West);
                    if (how == "ally") _more = s =>
                    {
                        Add(s, new SettlementRow { Id = "castle_dg", Name = "Dark Keep", Kind = "castle", Faction = "dg", X = 380, Y = 394, Garrison = 1000, GarrisonStrength = 1000, Militia = 100, WallLevel = 1 });
                        s.InspectedByWatched.Add("castle_dg");
                    };
                    int id = Harass();
                    Hours(1);
                    Check(Shelters(id, wanted), "harass.shelters: " + N(strength) + " are two hours from him. " + what + ": he takes shelter in " + (wanted == West ? "West Keep" : wanted == Far ? "Far Keep" : "Dark Keep") + " (" + Did(id) + ")");
                }
            }

            /// <summary>A siege camp of that strength before a place; its lord is ours, an ally's or the enemy's.</summary>
            private PartyRow Camp(string place, double strength, string id, string name, string faction = "player_k")
            {
                SettlementRow h = Picture().SettlementById[place];
                PartyRow p = Put(Lord(id, name, faction, strength, h.X + 1, h.Y - 2));
                p.Doing = "BesiegeSettlement";
                p.TargetSettlement = p.Besieging = place;
                _besieger[place] = p.Id;
                return p;
            }

            private void NoShelter()
            {
                foreach (bool post in new[] { true, false })
                foreach (string why in new[] { "none holds", "cut off" })
                {
                    Fresh();
                    if (why == "none holds") Enemy("one", "Halbarad", 20000, 398, 404); else Enemy("one", "Halbarad", 1300, 385, 400);
                    int id = Also(_me, post ? new[] { Far, West } : null, null, Next);
                    List<string> told = ToldAtEnd(id, 1);
                    Check(End(id) == "fail" && Guards(id, post ? Far : null) && Once(told, "Grishnakh", "Dale"), "harass.falls-back: " + (why == "none holds" ? "20,000 are two hours from him, and none of our castles would hold with him inside" : "1,300 stand between him and all our castles, so he reaches none before them")
                          + ": he gives up the harassing, as fail, for a guard " + (post ? "at his post, Far Keep, the first of the places in his order" : "at no place the order names, as it has no post") + ", and the agent is told, once (" + Did(id) + "; " + Say(told) + ")");
                }
            }

            /// <summary>An enemy came near him and he went into West Keep: he is inside now, and it is the hour in which he set out for it.</summary>
            private int Sheltered(out PartyRow foe, double strength = 1500, params (string, double)[] set)
            {
                foe = Enemy("one", "Halbarad", strength, 398, 404);
                int id = Harass(set);
                Until(() => Shelters(id, West), 2);
                At(_me, WestX, DaleY, West);
                return id;
            }

            private void ComeBack()
            {
                foreach (var (what, strength, comes) in new (string, double, bool)[]
                {
                    ("gone", 1500, true), ("near", 700, true), ("near", 730, false), ("place", 900, false), ("him", 900, false), ("away", 900, true)
                })
                {
                    Fresh();
                    int id = Sheltered(out PartyRow foe);
                    bool went = Shelters(id, West);
                    foe.Strength = (float)strength;
                    Action each = null;
                    if (what == "gone") _parties.Remove(foe);
                    else if (what == "place") At(foe, 418, 400);   // five to seven hours from Dale, sixteen from West Keep
                    else if (what == "him") each = () => Off(foe, 10, WestX, DaleY, -1);   // west of West Keep: ten hours from him, twenty from Dale
                    else if (what == "away") each = () => Off(foe, 14, WestX, DaleY, -1);
                    Hours(5, each);
                    bool early = !Shelters(id, West);
                    Hours(comes ? 2 : 5, each);
                    List<string> told = Told();
                    string how = what == "gone" ? "the enemy is gone within the hour" : what == "near" ? "the enemy stays near Dale and is only " + N(strength) + " strong now, " + (comes ? "under" : "over") + " six tenths of his bar for shelter"
                               : what == "place" ? "the enemy, 900 now, is far from him but five hours from Dale" : what == "him" ? "the enemy, 900 now, is far from Dale but ten hours from West Keep, within half as far again as he looks ahead" : "the enemy, 900 now, is far from Dale and fourteen hours from West Keep";
                    Check(went && !early && (comes ? !Shelters(id, West) && Goes(id) : Shelters(id, West)) && told.Count == 0, "harass.comes-back: he took shelter in West Keep, and " + how + ": " + (comes ? "five hours after he set out for it he is still there, after six he comes back" : "ten hours later he is still there")
                          + ", and nobody is told (" + (went ? "" : "he never took shelter; ") + (early ? "came back before; " : "") + Did(id) + "; " + Say(told) + ")");
                }
                // the hours count from when he set out for it, not from when he got there
                Fresh();
                PartyRow threat = Enemy("one", "Halbarad", 1500, 398, 404);
                int slow = Harass();
                Until(() => Shelters(slow, West), 2);
                _parties.Remove(threat);
                Hours(5, () => _me.X -= 4);
                bool still = Shelters(slow, West);
                Hours(2);
                Check(still && Roams(slow), "contract, his shelter: the six hours count from the hour he began to shelter: with the enemy gone he comes back after six, though he hasn't even reached West Keep (" + (still ? "" : "turned back before; ") + Did(slow) + ")");
            }

            private void ComeBackTogether()
            {
                // 1,400 stay near Dale: too many for one of them, not for both
                foreach (bool two in new[] { false, true })
                {
                    Fresh();
                    int id = Sheltered(out PartyRow foe, 3000, ("withdraw_at", 0));
                    int other = 0;
                    if (two)
                    {
                        PartyRow mate = Ours("b", "Radbug", 1000, 392, 402);
                        other = Also(mate, null, null, null, ("withdraw_at", 0));
                        Until(() => Shelters(other, West), 2);
                        At(mate, WestX, DaleY, West);
                    }
                    foe.Strength = 1400;
                    Hours(8);
                    if (two) Check(!Shelters(id, West) && !Shelters(other, West) && Goes(id) && Goes(other), "guard.side: he and Radbug, 1,000 each, shelter in West Keep from 1,400 near Dale: those in the same shelter are on one side, for whom that is under six tenths of the bar, and both come back (" + Did(id) + "; Radbug: " + Did(other) + ")");
                    else Check(Shelters(id, West), "harass.comes-back: alone in West Keep, with 1,400 near Dale, he stays there (" + Did(id) + ")");
                }
                // one comes out when his six hours are over, the other with him, though he went in three hours later
                Fresh();
                int first = Sheltered(out PartyRow threat, 3000);   // too many for both together
                Hours(3);
                PartyRow late = Ours("b", "Radbug", 1000, 392, 402);
                int second = Also(late);
                Until(() => Shelters(second, West), 1);
                bool both = Shelters(first, West) && Shelters(second, West);
                At(late, WestX, DaleY, West);
                _parties.Remove(threat);
                int n = Until(() => !Shelters(first, West), 5);
                Hours(1);
                Check(both && n > 0 && Roams(first) && Roams(second), "guard.out-together: Radbug took shelter three hours after him, and the enemy is gone: when he comes out after his six hours Radbug follows at once, not three hours later (" + (both ? "" : "they weren't both in shelter; ") + Did(first) + "; Radbug: " + Did(second) + ")");
            }

            private void ShelterChanged()
            {
                foreach (string how in new[] { "falls to the enemy", "is besieged" })
                {
                    Fresh();
                    PartyRow foe = Enemy("one", "Halbarad", 1500, 398, 404);
                    int id = Harass();
                    Until(() => Shelters(id, West), 2);
                    bool went = Shelters(id, West);
                    Hours(1, () => _me.X -= 3);
                    if (how == "is besieged") Besieged(West); else _holder[West] = "player_k";
                    Hours(1, () => _me.X -= 3);
                    bool other = Shelters(id, Far);
                    _parties.Remove(foe);
                    Hours(3, () => _me.X -= 2);
                    bool still = Shelters(id, Far);
                    Hours(2);
                    Check(went && other, "contract, his shelter: West Keep " + how + " while he rides there: he makes for the next that would hold, Far Keep (" + Did(id) + ")");
                    Check(went && other && still && Roams(id), "contract, his shelter: and his six hours still count from when he first set out for shelter (" + (still ? "" : "turned back before; ") + Did(id) + ")");
                }
            }

            private void ShelterBesieged()
            {
                foreach (var (strength, strikes) in new (double, bool)[] { (500, true), (5000, false) })
                {
                    Fresh();
                    int id = Sheltered(out PartyRow foe);
                    bool went = Shelters(id, West);
                    _parties.Remove(foe);
                    PartyRow camp = Camp(West, strength, "sieger", "Elladan");
                    Hours(2);
                    Check(went && (strikes ? Strikes(id, camp) : Shelters(id, West)), "contract, his shelter: West Keep is besieged by " + N(strength) + " with him inside: " + (strikes ? "his bar lets him go at the camp, and he does" : "too many for his bar, so he stays") + " (" + Did(id) + ")");
                }
            }

            private void ShelterEnds()
            {
                // withdraw_at 0, so that the enemies round Dale don't send him home before
                foreach (bool post in new[] { true, false })
                {
                    Fresh();
                    Enemy("one", "Halbarad", 1500, 398, 404);
                    int id = Also(_me, post ? new[] { Far } : null, null, Next, ("withdraw_at", 0));
                    Until(() => Shelters(id, West), 2);
                    At(_me, WestX, DaleY, West);
                    Hours(46);
                    bool there = Shelters(id, West) && Told().Count == 0;
                    List<string> told = ToldAtEnd(id, 4);
                    Check(there && End(id) == "fail" && Guards(id, post ? Far : null) && Once(told, "Grishnakh", "Dale"), "harass.shelter-ends: 1,500 stay near Dale for two days: after 46 hours he is still in West Keep, after 48 he gives up the harassing, as fail, for a guard " + (post ? "at his post" : "wherever we have one")
                          + ", and the agent is told, once (" + (there ? "" : "over or told before; ") + Did(id) + "; " + Say(told) + ")");
                }
                // idle inside one place
                foreach (var (days, wanted) in new (double, int)[] { (0.5, 3), (0, 0) })
                {
                    Fresh();
                    int id = Sheltered(out _, 1500, ("withdraw_at", 0), ("idle_days", days));
                    Hours(11);
                    int early = Told().Count;
                    Hours(3);
                    List<string> first = Told();
                    Hours(28);
                    List<string> later = Told();
                    Check(early == 0 && Shelters(id, West) && (wanted == 0 ? first.Count + later.Count == 0 : Once(first, "Grishnakh", "West Keep") && later.Count == wanted - 1), "orders.idle: with idle_days " + N(days) + " he sits idle in his shelter for 42 hours: " + (wanted == 0 ? "never told" : "the agent is told after twelve hours, and again every twelve")
                          + ", and the order goes on (" + early + " too early; " + Say(first) + "; " + later.Count + " later; " + Did(id) + ")");
                }
            }

            // ---------- going home ----------

            private void GoHome()
            {
                foreach (var (strength, x, set, after, what) in new (double, double, (string, double)[], int, string)[]
                {
                    (1000, 408, S(), 12, "1,000, just as strong as he,"), (990, 408, S(), 0, "990, not quite as strong as he,"), (1100, 408, S(("withdraw_hours", 3)), 3, "1,100"), (1100, 408, S(("withdraw_at", 0)), 0, "1,100"),
                    (1100, 408, S(("withdraw_at", 1.15)), 0, "1,100"), (1160, 408, S(("withdraw_at", 1.15)), 12, "1,160"), (1100, 445, S(), 0, "1,100, who could be at Dale only after 13 hours,"), (1100, 445, S(("reach_hours", 24)), 12, "1,100, who could be at Dale after 13 hours,")
                })
                foreach (bool post in after == 12 && set.Length == 0 ? new[] { true, false } : new[] { true })
                {
                    Fresh();
                    Enemy("one", "Halbarad", strength, x, 403);
                    int id = Also(_me, post ? new[] { Far } : null, null, Next, set);
                    Hours(after == 0 ? 24 : after - 1);
                    List<string> before = Told();
                    bool there = Goes(id) && before.Count == 0;
                    if (after == 0) { Check(there, Entry("harass.goes-home", set) + "an enemy of " + what + " stays there for a day: he harasses on (" + Did(id) + "; " + Say(before) + ")"); continue; }
                    List<string> told = ToldAtEnd(id, 3);
                    Check(there && End(id) == "fail" && Guards(id, post ? Far : null) && Once(told, "Grishnakh", "Dale"), Entry("harass.goes-home", set) + "an enemy of " + what + " stays there: after " + (after - 1) + " hours he still harasses, after " + after + " he gives it up, as fail, for a guard "
                          + (post ? "at his post" : "wherever we have one") + ", and the agent is told, once (" + (there ? "" : "over or told before; ") + Did(id) + "; " + Say(told) + ")");
                }
                // bands don't count
                Fresh();
                Band("one", "Reavers", 1100, 408, 403);
                int band = Harass();
                Hours(24);
                Check(Goes(band), "contract, the enemies who could reach the place: a band of 1,100 stays near Dale for a day: bands don't count, and he harasses on (" + Did(band) + ")");
                // only while they stay so strong
                Fresh();
                PartyRow foe = Enemy("one", "Halbarad", 1100, 408, 403);
                int run = Harass();
                Hours(8);
                At(foe, 600, 403);
                Hours(2);
                At(foe, 408, 403);
                Hours(10);
                bool on = Goes(run);
                Hours(4);
                Check(on && End(run) == "fail", "harass.goes-home: 1,100 are near Dale for 8 hours, away for 2 and back: the 12 hours begin again, so ten hours later he still harasses, and two more later he goes home (" + (on ? "" : "went home before; ") + Did(run) + ")");
                // the time runs on whatever he does meanwhile
                Fresh();
                foe = Enemy("one", "Halbarad", 1100, 398, 404);
                run = Harass();
                Hours(7);
                bool roamed = Roams(run);
                foe.Strength = 1500;
                Until(() => Shelters(run, West), 2);
                bool inside = Shelters(run, West);
                At(_me, WestX, DaleY, West);
                Hours(2);
                on = Goes(run);
                Hours(4);
                Check(roamed && inside && on && End(run) == "fail", "contract, the set time: 1,100 are near Dale for 7 hours, then 1,500, and he takes shelter: the 12 hours run on in his shelter, and he gives up the harassing when they are over (" + (inside ? "" : "he never took shelter; ") + (on ? "" : "gave up before; ") + Did(run) + ")");
            }

            private void GoHomeGroup()
            {
                foreach (var (mate, strength, home, what) in new (string, double, bool, string)[]
                {
                    ("named", 1190, false, "Radbug's 300, whom his order names, are far away: all lords of his group count wherever they are, 1,300 in all"), ("nobody", 1190, true, "Radbug's 300 are far away, and he is of no group of his"),
                    ("same order", 1190, false, "Radbug's 300, on the same order, are still far away: they are of his group, 1,300 in all"), ("army", 1350, true, "Radbug leads an army of 300 with two lords, all three named: an army counts once, 1,300 in all")
                })
                {
                    Fresh();
                    PartyRow other = Ours("b", "Radbug", 300, 400, 700);
                    var lords = new List<string>();
                    if (mate == "named" || mate == "army") lords.Add(other.Id);
                    if (mate == "army")
                    {
                        LeadsArmy(other, 300);
                        foreach (var (id, name) in new[] { ("b1", "Muzgash"), ("b2", "Lagduf") })
                        {
                            PartyRow p = Ours(id, name, 100, 400, 700);
                            p.ArmyLeader = other.Id;
                            p.Attached = true;
                            lords.Add(p.Id);
                        }
                    }
                    Enemy("one", "Halbarad", strength, 408, 403);
                    if (mate == "same order") Also(other);
                    int run = Also(_me, null, lords.ToArray());
                    void Rides() { if (mate == "same order") other.Y -= 3; }
                    Hours(11, Rides);
                    bool on = Goes(run);
                    Hours(4, Rides);
                    Check(on && Goes(run) != home, "contract, his group's strength: " + N(strength) + " are near Dale. " + what + ": he " + (home ? "goes home after 12 hours" : "harasses on") + " (" + (on ? "" : "over before; ") + Did(run) + ")");
                }
            }

            private void GoHomeNeverThere()
            {
                foreach (bool been in new[] { false, true })
                {
                    Fresh(400, been ? 410 : 425);
                    int id = Harass();
                    Hours(2);
                    At(_me, 400, 425);
                    Enemy("one", "Halbarad", 1000, 400, 402);
                    Hours(11);
                    bool on = Goes(id);
                    Hours(3);
                    bool after14 = Goes(id);
                    Hours(8);
                    bool after22 = Goes(id);
                    Hours(4);
                    Check(been ? on && !after14 && End(id) == "fail" : on && after14 && after22 && End(id) == "fail", "harass.goes-home: 1,000 are at Dale, and he " + (been ? "has been within 12 of its walls before: he goes home after 12 hours" : "has never got within 12 of its walls: it takes twice as long, so after 22 hours he still tries, and after 24 he goes home")
                          + " (" + (on && (been || after22) ? "" : "went home too early; ") + Did(id) + ")");
                }
            }

            // ---------- the group ----------

            private void CloseUp()
            {
                // four hours of his march are 12 to 13 units
                foreach (var (x, y, set, how, closes, what) in new (double, double, (string, double)[], string, bool, string)[]
                {
                    (411, 400, S(), "named", true, "Radbug, whom his order names, is at Dale 27 from him, more than four hours"), (411, 400, S(), "same order", true, "Radbug, on the same order, is at Dale 27 from him, more than four hours"),
                    (392, 400, S(), "named", false, "Radbug is 8 from him"), (411, 400, S(("keep_hours", 12)), "named", false, "Radbug is 27 from him"), (392, 400, S(("keep_hours", 1)), "named", true, "Radbug is 8 from him"),
                    (411, 440, S(), "named", false, "Radbug is on his way, 41 from the walls of Dale and so not at the place"), (411, 400, S(), "inside", false, "Radbug is inside a castle of ours close to Dale, not out in the open"), (411, 400, S(), "nobody", false, "Radbug is at Dale but not of his group")
                })
                {
                    Fresh(384);
                    PartyRow mate = Ours("b", "Radbug", 1000, x, y);
                    if (how == "inside")
                    {
                        _more = s => Add(s, new SettlementRow { Id = "castle_near", Name = "Near Keep", Kind = "castle", Faction = "orcs", X = 411, Y = 400, Garrison = 100, GarrisonStrength = 100, WallLevel = 1 });
                        mate.InSettlement = "castle_near";
                    }
                    if (how == "same order") Also(mate);
                    int id = Also(_me, null, how == "named" || how == "inside" ? new[] { mate.Id } : null, null, set);
                    Hours(1);
                    bool did = closes ? Closes(id, mate) : Roams(id);
                    if (closes && set.Length == 0) { At(_me, x - 6, y); Hours(2); did &= Roams(id); }
                    List<string> told = Told();
                    Check(did && told.Count == 0, Entry("harass.stays-close", set) + what + ": " + (closes ? "he closes up to him" + (set.Length == 0 ? ", and roams again when he is near" : "") : "he roams") + ", and nobody is told (" + Did(id) + "; " + Say(told) + ")");
                }
                // two at the place: he closes up to the nearest
                Fresh(384);
                PartyRow near = Ours("b", "Radbug", 1000, 403, 400), farther = Ours("c", "Ufthak", 1000, 414, 400);
                int three = Also(_me, null, new[] { farther.Id, near.Id });
                Hours(1);
                Check(Closes(three, near), "harass.stays-close: Radbug is 19 from him and Ufthak 30, both at Dale: he closes up to Radbug, the nearest (" + Did(three) + ")");
                // before he strikes or raids
                foreach (bool raid in new[] { false, true })
                {
                    Fresh(384, 404);
                    PartyRow mate = Ours("b", "Radbug", 1000, 414, 400), foe = null;
                    if (raid) _villages.Add("village_archet"); else foe = Enemy("one", "Halbarad", 300, 388, 407);
                    int id = Also(_me, null, new[] { mate.Id });
                    Hours(1);
                    bool first = Closes(id, mate);
                    At(mate, 392, 404);   // 8 from him: within four hours by night too
                    Hours(2);
                    Check(first && (raid ? Raids(id, "village_archet") : Strikes(id, foe)), "harass.stays-close: a " + (raid ? "village he could raid" : "weak enemy") + " is near him, and Radbug at Dale more than four hours from him: he closes up first, and " + (raid ? "raids it" : "strikes") + " once they are together (" + (first ? "" : "he didn't close up; ") + Did(id) + ")");
                }
            }

            // ---------- our siege ----------

            /// <summary>Shagrat, or an ally, besieges Dale. A storm needs 1,000, and the camp has so many times that; its preparations are done in so many hours.</summary>
            private PartyRow Siege(double ratio = 9, double prepared = 0, string faction = "orcs", double strength = 3000)
            {
                PartyRow camp = Camp(Dale, strength, "camp", faction == "orcs" ? "Shagrat" : "Khamul", faction);
                _siege = new SiegeRow
                {
                    Settlement = Dale, Besieger = camp.Id, BesiegerFaction = faction, StartHours = _hour - 10, Prep = prepared == 0 ? 1 : 0, PrepRate = prepared == 0 ? 0 : (float)(1 / prepared), WallLevel = 1, Advantage = 1, Defenders = 1000, DefenderMen = 1000,
                    Attackers = (float)(1000 * ratio), AttackerMen = (int)(1000 * ratio)
                };
                return camp;
            }

            private void NoSiege()
            {
                _besieger.Remove(Dale);
                _siege = null;
                foreach (PartyRow p in _parties.Where(p => p.Besieging == Dale)) { p.Besieging = null; p.Doing = "Hold"; p.TargetSettlement = null; }
            }

            private static double Apart(Move m, PartyRow p) => Math.Sqrt((m.X - p.X) * (m.X - p.X) + (m.Y - p.Y) * (m.Y - p.Y));

            private void SiegePost()
            {
                foreach (var (faction, set, keep) in new[] { ("orcs", S(), 5), ("dg", S(), 5), ("orcs", S(("keep", 12)), 12) })
                {
                    Fresh(385, 385);
                    PartyRow camp = Siege(9, 0, faction);
                    int id = Harass(set);
                    Hours(2);
                    double off = Apart(Last(id), camp);
                    List<string> told = Told();
                    Check(Posts(id, camp) && Math.Abs(Last(id).R - keep) < 0.01 && Math.Abs(off - keep) <= 3.1 && told.Count == 0, Entry("harass.covers-siege", set) + (faction == "orcs" ? "we besiege" : "an ally besieges") + " Dale: he takes a post about " + keep + " from the camp, and nobody is told (" + Did(id) + ", " + N(Math.Round(off, 1)) + " from the camp; " + Say(told) + ")");
                }
                // from the hour the siege begins, and whom he strikes from there
                foreach (var (x, comes, strikes, what) in new (double, bool, bool, string)[]
                {
                    (414, false, true, "a weak enemy stands 14 from the walls"), (425, false, false, "a weak enemy stands 25 from the walls, and isn't coming"), (425, true, true, "a weak enemy 25 from the walls is on his way to Dale to relieve it")
                })
                {
                    Fresh(408, 398);
                    int id = Harass();
                    Hours(1);
                    bool roamed = Roams(id);
                    PartyRow camp = Siege();
                    Hours(2);
                    bool post = Posts(id, camp);
                    PartyRow foe = Enemy("one", "Halbarad", 300, x, 400);
                    if (comes) { foe.Doing = "DefendSettlement"; foe.TargetSettlement = Dale; }
                    Hours(2);
                    List<string> told = Told();
                    Check(roamed && post && (strikes ? Strikes(id, foe) : Posts(id, camp)) && told.Count == 0, "harass.covers-siege: a siege of ours begins while he harasses Dale, he takes his post, and " + what + ": he " + (strikes ? "strikes him" : "stays at his post") + " (" + (post ? "" : "he never took a post; ") + Did(id) + "; " + Say(told) + ")");
                }
            }

            /// <summary>Lords who come to relieve the place may be struck beyond his strike area, but no farther out than a chase may lead (harass.leash: three times his area).</summary>
            private void SiegeHowFar()
            {
                foreach (var (x, strikes) in new[] { (433, true), (440, false) })
                {
                    Fresh(410, 398);
                    int id = Harass(S(("reach_hours", 16)));
                    Hours(1);
                    PartyRow camp = Siege();
                    Hours(2);
                    bool post = Posts(id, camp);
                    PartyRow foe = Enemy("one", "Halbarad", 300, x, 400);
                    foe.Doing = "DefendSettlement";
                    foe.TargetSettlement = Dale;
                    Hours(2);
                    Check(post && (strikes ? Strikes(id, foe) : Posts(id, camp)), "harass.leash: a weak enemy " + (x - 400) + " from the walls is on his way to relieve Dale, his area being 12 and his reach 16 hours: " + (strikes ? "he strikes him" : "farther than three times his area, so he stays at his post") + " (" + (post ? "" : "he never took his post; ") + Did(id) + ")");
                }
            }

            private void SiegeStays()
            {
                Fresh(396, 404);
                PartyRow camp = Siege();
                _villages.Add("village_combe");
                _me.Men = 450;
                int id = Harass();
                Hours(12);
                Check(Posts(id, camp) && !Of(id).Any(m => m.Verb == "raid"), "harass.stays-at-siege: a village he could raid is in his area while we besiege Dale: he doesn't raid it (" + Did(id) + ")");
                Check(!Of(id).Any(m => m.Verb == "recruit" || m.Verb == "tour" || m.Verb == "goto"), "harass.stays-at-siege: nor does he ride off to fill his ranks, which are under half (" + Did(id) + ")");
                // however many gather: 1,150 for his group's 1,000, and no danger to him
                Fresh(396, 404);
                Siege();
                id = Also(_me, new[] { Far });
                Hours(1);
                Enemy("one", "Halbarad", 1150, 419, 403);
                Hours(30);
                Check(Goes(id), "harass.stays-at-siege: 1,150 could reach Dale for 30 hours, more than his group's 1,000: at our siege he doesn't go home (" + Did(id) + ")");
                // but shelter holds there as anywhere
                Fresh(396, 404);
                camp = Siege();
                _garrison[West] = 9000;
                id = Harass();
                Hours(1);
                bool post = Posts(id, camp);
                Enemy("one", "Halbarad", 12000, 402, 410);
                Hours(1);
                Check(post && Shelters(id, West), "contract, while we besiege the place: 12,000 come near him, three times the camp and him together: he takes shelter there as anywhere (" + (post ? "" : "he had no post; ") + Did(id) + ")");
            }

            private void Storm()
            {
                foreach (var (ratio, prepared, fought, off, set, joins, what) in new (double, double, bool, double, (string, double)[], bool, string)[]
                {
                    (1.4, 0, false, 10, S(), true, "the camp has 1.4 times what a storm needs, and is prepared"), (1.5, 0, false, 10, S(), false, "the camp has 1.5 times what a storm needs, just the margin, and is prepared"),
                    (1.4, 5, false, 10, S(), false, "the camp has 1.4 times what a storm needs and is prepared in 5 hours, and he is 3 hours away"), (1.4, 2, false, 10, S(), true, "the camp has 1.4 times what a storm needs and is prepared in 2 hours, and he is 3 hours away"),
                    (1.4, 6, false, 32, S(), true, "the camp has 1.4 times what a storm needs and is prepared in 6 hours, and he is 9 hours away"), (1.4, 40, true, 10, S(), true, "the camp has 1.4 times what a storm needs, and a storm is being fought"),
                    (1.6, 0, true, 10, S(), false, "the camp has 1.6 times what a storm needs, and a storm is being fought"), (1.4, 0, false, 10, S(("storm_margin", 0)), false, "the camp has 1.4 times what a storm needs, and is prepared"),
                    (0.5, 0, true, 10, S(("storm_margin", 0)), false, "the camp has half of what a storm needs, and a storm is being fought"), (2.5, 0, false, 10, S(("storm_margin", 3)), true, "the camp has 2.5 times what a storm needs, and is prepared")
                })
                {
                    Fresh(400, 400 + off);
                    PartyRow camp = Siege(ratio, prepared);
                    _siege.Storming = fought;
                    if (fought) _siege.CampBattle = "storm";
                    int id = Harass(set);
                    Hours(1);
                    List<string> told = Told();
                    Check(joins ? Camps(id) && Once(told, "Grishnakh", "Dale") : Posts(id, camp) && told.Count == 0, Entry("harass.joins-storm", set) + what + ": he " + (joins ? "joins the camp, and the agent is told, once" : "stays out of the camp, and nobody is told") + " (" + Did(id) + "; " + Say(told) + ")");
                }
            }

            /// <summary>He has joined Shagrat's camp before Dale.</summary>
            private int Joined(out PartyRow camp)
            {
                Fresh(400, 410);
                camp = Siege(1.2);
                int id = Also(_me, new[] { Far });
                Until(() => Camps(id), 2);
                At(_me, 400, 398);
                _me.Besieging = Dale;
                _me.Doing = "BesiegeSettlement";
                _me.TargetSettlement = Dale;
                Hours(1);
                return id;
            }

            private void InCamp()
            {
                int id = Joined(out _);
                bool joined = Camps(id) && Once(Told(), "Grishnakh", "Dale");
                _siege.Attackers = 9000;   // far past the margin now
                Hours(6);
                bool strong = Camps(id);
                PartyRow foe = Enemy("one", "Halbarad", 300, 408, 404);
                Hours(4);
                bool weak = Camps(id);
                foe.Strength = 12000;
                _villages.Add("village_combe");
                Hours(16);
                List<string> told = Told();
                Check(joined && strong && weak && Camps(id) && told.Count == 0, "harass.stays-in-camp: in the camp he stays, when it grows far past the margin, when a weak enemy is near, when 12,000 are, and nobody is told anything more (" + (joined ? "" : "he never joined, or it wasn't told once; ") + (strong ? "" : "left it when it was strong; ") + (weak ? "" : "left it for the weak one; ") + Did(id) + "; " + Say(told) + ")");

                // the others leave him alone there
                id = Joined(out PartyRow camp);
                joined = Camps(id);
                _parties.Remove(camp);
                _besieger[Dale] = _me.Id;
                _siege.Besieger = _me.Id;
                _siege.Attackers = 1000;
                Hours(2);
                bool leaves = Goes(id) && Last(id).Verb != "besiege";
                NoSiege();
                Hours(2);
                Check(joined && leaves && Roams(id), "harass.stays-in-camp: the others leave the camp and he is alone in it: he leaves it too, and harasses again (" + (joined ? "" : "he never joined; ") + Did(id) + ")");
            }

            private void AfterSiege()
            {
                foreach (bool inCamp in new[] { false, true })
                {
                    int id;
                    PartyRow camp;
                    if (inCamp) id = Joined(out camp);
                    else
                    {
                        Fresh(396, 404);
                        camp = Siege();
                        id = Harass();
                        Hours(3);
                    }
                    bool before = inCamp ? Camps(id) : Posts(id, camp);
                    Told();
                    NoSiege();
                    At(camp, 400, 700);
                    Hours(2);
                    bool roams = Roams(id);
                    _villages.Add("village_combe");
                    At(_me, 396, 404);
                    Hours(2);
                    List<string> told = Told();
                    Check(before && roams && Raids(id, "village_combe") && told.Count == 0, "harass.after-siege: the siege of Dale is given up while he is " + (inCamp ? "in the camp" : "at his post") + ": he harasses it again, raids too, and nobody is told (" + (before ? "" : "he wasn't there; ") + Did(id) + "; " + Say(told) + ")");
                }
            }

            // ---------- how it ends ----------

            private void PlaceEnds()
            {
                foreach (string how in new[] { "ours", "ally", "peace" })
                foreach (string when in how == "ours" ? new[] { "roaming", "danger", "shelter", "chase", "post", "camp" } : new[] { "roaming", "shelter" })
                foreach (bool post in when == "roaming" ? new[] { true, false } : new[] { true })
                {
                    int id;
                    bool there;
                    if (when == "camp") { id = Joined(out _); there = Camps(id); }
                    else
                    {
                        Fresh();
                        PartyRow camp = when == "post" ? Siege() : null, foe = when == "shelter" ? Enemy("one", "Halbarad", 1500, 398, 404) : when == "chase" ? Enemy("one", "Halbarad", 400, 402, 400) : null;
                        id = Also(_me, post ? new[] { Far } : null, null, Next);
                        Hours(1);
                        there = when == "shelter" ? Shelters(id, West) : when == "chase" ? Strikes(id, foe) : when == "post" ? Posts(id, camp) : Roams(id);
                        if (when == "shelter") At(_me, WestX, DaleY, West);
                    }
                    Hours(1);
                    Told();
                    if (when == "danger") Enemy("one", "Halbarad", 3000, 398, 404);   // in the very hour in which the place falls
                    if (how == "peace") _peace = true; else _holder[Dale] = how == "ours" ? "orcs" : "dg";
                    if (when == "post" || when == "camp") NoSiege();
                    List<string> told = ToldAtEnd(id, 1);
                    string doing = when == "roaming" ? "he roams" : when == "danger" ? "he roams and 3,000 come near him" : when == "shelter" ? "he is in shelter" : when == "chase" ? "he chases an enemy" : when == "post" ? "he covers our siege" : "he is in our camp";
                    Check(there && End(id) == "free" && Guards(id, how == "ours" ? Dale : post ? Far : null) && Once(told, "Grishnakh", "Dale"), "harass.ends: Dale " + (how == "ours" ? "falls to us" : how == "ally" ? "falls to an ally" : "is no longer an enemy's, since its realm makes peace") + " while " + doing
                          + ": the order ends as free, so that a next order starts, or a guard " + (how == "ours" ? "at Dale" : post ? "at his post" : "wherever we have one") + ", and the agent is told, once (" + (there ? "" : "he wasn't doing that; ") + Did(id) + "; " + Say(told) + ")");
                }
            }

            // ---------- his ranks ----------

            private void RanksLow()
            {
                foreach (var (men, set, low) in new[] { (400, S(), false), (390, S(), true), (600, S(("min_ranks", 0.6)), false), (590, S(("min_ranks", 0.6)), true), (50, S(("min_ranks", 0)), false) })
                {
                    Fresh();
                    int id = Harass(set);
                    Hours(1);
                    int early = Told().Count;
                    _me.Men = men;
                    Hours(1);
                    List<string> said = Told();
                    Hours(48);
                    int more = Told().Count;
                    Check(early == 0 && more == 0 && (low ? Once(said, "Grishnakh") : said.Count == 0) && Of(id).All(m => m.Verb == "patrol"), Entry("harass.ranks-low", set) + "his ranks fall to " + men + " of 1,000 men: " + (low ? "the agent is told, once in two days" : "nobody is told")
                          + ", and he harasses on without riding off for new men (" + Say(said) + "; " + more + " later; " + Did(id) + ")");
                }
                // again only after they have been fuller
                Fresh();
                int run = Harass();
                Hours(1);
                _me.Men = 380;
                Hours(2);
                int first = Told().Count;
                _me.Men = 350;
                Hours(3);
                int lower = Told().Count;
                _me.Men = 700;
                Hours(3);
                int fuller = Told().Count;
                _me.Men = 300;
                Hours(2);
                List<string> again = Told();
                Check(first == 1 && lower == 0 && fuller == 0 && Once(again, "Grishnakh") && Goes(run), "harass.ranks-low: they fall under the share, further, are filled and fall again: the agent is told the first time and the last (" + first + ", " + lower + ", " + fuller + "; " + Say(again) + ")");
                // whatever he does
                foreach (string where in new[] { "shelter", "post", "camp" })
                {
                    int id;
                    bool there;
                    if (where == "camp") { id = Joined(out _); there = Camps(id); }
                    else
                    {
                        Fresh();
                        PartyRow camp = where == "post" ? Siege() : null;
                        if (where == "shelter") { id = Sheltered(out _, 1500, ("withdraw_at", 0)); there = Shelters(id, West); }
                        else { id = Harass(); Hours(1); there = Posts(id, camp); }
                    }
                    Hours(1);
                    Told();
                    _me.Men = 300;
                    Hours(8);
                    List<string> said = Told();
                    Check(there && Once(said, "Grishnakh") && Goes(id), "contract, the ranks: they fall under the share while he is " + (where == "shelter" ? "in shelter" : where == "post" ? "at his post near our siege" : "in our camp") + ": the agent is told there too, once (" + (there ? "" : "he wasn't there; ") + Say(said) + "; " + Did(id) + ")");
                }
            }

            // ---------- what comes first ----------

            private void WhatFirst()
            {
                // danger before a strike: nobody joins anybody's fight here, so the weak one alone would be struck
                Fresh();
                Enemy("one", "Halbarad", 300, 396, 404);
                Enemy("two", "Theoden", 1500, 398, 396);
                int id = Harass(("join_hours", 0));
                Hours(1);
                Check(Shelters(id, West) && !Of(id).Any(m => m.Verb == "engage"), "contract, what comes first: 1,500 are near him, and a weak enemy too: danger before strikes, he takes shelter (" + Did(id) + ")");
                // danger before closing up
                Fresh(384);
                PartyRow mate = Ours("b", "Radbug", 100, 414, 400);
                Enemy("one", "Halbarad", 1500, 388, 404);
                id = Also(_me, null, new[] { mate.Id });
                Hours(1);
                Check(Shelters(id, West) && !Of(id).Any(m => m.Verb == "toward"), "contract, what comes first: 1,500 are near him, and he is far from Radbug: danger before closing up, he takes shelter (" + Did(id) + ")");
                // going home before closing up: with these bars 2,100 are no danger to him
                Fresh(390);
                mate = Ours("b", "Radbug", 1000, 414, 400);
                Enemy("one", "Halbarad", 2100, 400, 412);
                id = Also(_me, null, new[] { mate.Id }, null, ("shelter_at", 5), ("caution", 0));
                Hours(10);
                bool closes = Closes(id, mate);
                Hours(4);
                Check(closes && End(id) == "fail", "contract, what comes first: he can't close up to Radbug for hours, and 2,100 stay near Dale, more than both: when the 12 hours are over going home comes before closing up (" + (closes ? "" : "he didn't close up; ") + Did(id) + ")");
                // going home before a strike
                Fresh();
                PartyRow foe = Enemy("one", "Halbarad", 520, 404, 405);
                id = Harass(("withdraw_at", 0.5), ("withdraw_hours", 3));
                Hours(1);
                bool struck = Strikes(id, foe);
                Hours(4);
                Check(struck && End(id) == "fail", "contract, what comes first: with withdraw_at 0.5 and withdraw_hours 3 he strikes at an enemy of 520: when the hours are over going home comes before strikes (" + (struck ? "" : "he never struck; ") + Did(id) + ")");
                // a strike before a raid
                Fresh(396, 404);
                _villages.Add("village_combe");
                foe = Enemy("one", "Halbarad", 300, 404, 404);
                id = Harass();
                Hours(1);
                Check(Strikes(id, foe) && !Of(id).Any(m => m.Verb == "raid"), "contract, what comes first: a weak enemy and a village he could raid are near him: strikes before raids (" + Did(id) + ")");
                // our siege before closing up
                Fresh(385, 385);
                PartyRow camp = Siege();
                mate = Ours("b", "Radbug", 1000, 414, 405);
                id = Also(_me, null, new[] { mate.Id });
                Hours(1);
                Check(Posts(id, camp), "contract, what comes first: we besiege Dale and he is far from Radbug: our siege before closing up, he takes his post (" + Did(id) + ")");
            }

            // ---------- a save loaded in the middle ----------

            /// <summary>No castle, town or village of ours is left, only an ally's Dale; his order is over, so he stands where he is.</summary>
            private int Over(params (string, double)[] set)
            {
                Fresh(392);
                _more = s => { foreach (SettlementRow h in s.Settlements) if (h.Faction == "orcs") h.Faction = "player_k"; };
                int id = Harass(set);
                Hours(2);
                _holder[Dale] = "dg";
                Hours(2);
                return id;
            }

            /// <summary>contract, an ended order: with no holding left to guard he holds, and shelters by the rule for any order, with his order's caution.</summary>
            private void OverWithNowhereToGuard()
            {
                foreach (var (caution, shelters) in new[] { (double.NaN, true), (0, false) })
                {
                    int id = double.IsNaN(caution) ? Over() : Over(("caution", caution));
                    bool over = Run(id)?.Finished == true;
                    int before = Of(id).Count();
                    bool calm = Run(id)?.Shelter == null;
                    Enemy("one", "Halbarad", 3000, 389, 402);   // an hour from him, and Dale is two and a half
                    Hours(2);
                    string into = Run(id)?.Shelter;
                    Check(over && calm && (shelters ? into == Dale && Of(id).Skip(before).Any(m => m.Verb == "enter" && m.Place == Dale) : into == null), "orders.shelters: his order to harass is over and no holding of ours is left to guard" + (shelters ? "; 3,000 come close: he still takes shelter, in the ally's Dale"
                          : ". It had caution 0; 3,000 come close: he takes no shelter") + " (" + (over ? "" : "it isn't over; ") + (calm ? "" : "sheltered before; ") + "shelter: " + (into ?? "none") + "; " + Did(id) + ")");
                }
            }

            /// <summary>An intervention at a load gives harassing orders today's version. One that was over stays over, also if today's version doesn't know the step it ended in.</summary>
            private void NotSentOutAgain()
            {
                int id = Over();
                JObject saved = Runner.Export(id);
                saved = saved == null ? null : JObject.Parse(saved.ToString());
                bool over = Run(id)?.Finished == true;
                if (saved == null)
                {
                    Check(false, "contract: an order that is over, with its lord standing for want of a holding to guard, is in the save (" + (over ? "it was over" : "it wasn't over") + ")");
                    return;
                }
                // as an older version of the order wrote it: its last step had another name
                JObject def = JObject.Parse((string)saved["def"]["json"]);
                string last = (string)saved["state"];
                foreach (JProperty go in def.Descendants().OfType<JProperty>().Where(x => x.Name == "go" && (string)x.Value == last).ToList()) go.Value = "given_up_long_ago";
                JProperty step = ((JObject)def["states"]).Property(last);
                step.Replace(new JProperty("given_up_long_ago", step.Value));
                saved["def"]["json"] = def.ToString();
                saved["state"] = "given_up_long_ago";
                foreach (bool upgrade in new[] { false, true })
                {
                    Runner.Ended(id, "test: the game was closed");
                    _moves.Clear();
                    if (upgrade) Runner.UpgradeAtLoad.Add("harass");
                    string why = Runner.Resume((JObject)saved.DeepClone(), null);
                    Runner.UpgradeAtLoad.Clear();
                    _holder.Remove(Dale);   // Dale is an enemy's again, so there would be something to harass
                    Hours(6);
                    bool out_ = Of(id).Any(m => m.Verb == "patrol" || m.Verb == "engage" || m.Verb == "raid");
                    if (!upgrade) Check(why == null, "contract: such an order is carried on from the save, with its own version (" + (why ?? "carried on") + ")");
                    Check(over && !out_, "contract: an order to harass that was over when the game was saved, its last step unknown to today's version" + (upgrade ? ", is given that version at the load" : "") + ": he isn't sent out again (" + (over ? "" : "it wasn't over; ") + (why ?? "carried on") + "; " + (Run(id) == null ? "no order" : Did(id)) + ")");
                    _holder[Dale] = "dg";
                }
                _holder.Clear();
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
                // in shelter: the six hours go on
                Fresh();
                int id = Sheltered(out PartyRow threat);
                bool went = Shelters(id, West);
                _parties.Remove(threat);
                Hours(4);
                bool kept = Again(id);
                Hours(1);
                bool still = Shelters(id, West);
                Hours(2);
                Check(went && kept && still && Roams(id), "harass.comes-back: a save is loaded four hours after he took shelter: he comes back after six hours in all (" + (kept ? "" : "not carried on; ") + (still ? "" : "came back before; ") + Did(id) + ")");
                // the twelve hours go on
                Fresh();
                Enemy("one", "Halbarad", 1100, 408, 403);
                id = Also(_me, new[] { Far });
                Hours(7);
                kept = Again(id);
                Hours(3);
                still = Goes(id);
                Hours(4);
                Check(kept && still && End(id) == "fail" && Guards(id, Far), "harass.goes-home: a save is loaded after 7 of the 12 hours in which 1,100 stay near Dale: he goes home when they are over, to his post (" + (kept ? "" : "not carried on; ") + (still ? "" : "went home before; ") + Did(id) + ")");
                // whom he leaves alone, and what was told
                Fresh();
                id = Chases(out PartyRow foe);
                _me.Men = 300;
                Until(() => !Strikes(id, foe), 9);
                bool gaveUp = Roams(id), never = true;
                int told = Told().Count;
                kept = Again(id);
                for (int h = 0; h < 4; h++) { Hours(1); never &= !Strikes(id, foe); }
                Hours(4);
                int more = Told().Count;
                Check(gaveUp && kept && never && Strikes(id, foe), "harass.chase-ends: a save is loaded just after he gave a chase up: he leaves that enemy alone for the rest of the six hours, and then strikes him again (" + (kept ? "" : "not carried on; ") + (never ? "" : "went at him before; ") + Did(id) + ")");
                Check(told == 1 && kept && more == 0, "harass.ranks-low: and his low ranks, told of before the save, aren't told of again (" + told + ", then " + more + ")");
                // in our camp
                id = Joined(out _);
                went = Camps(id);
                kept = Again(id);
                Told();
                _siege.Attackers = 9000;
                Hours(6);
                more = Told().Count;
                Check(went && kept && Camps(id) && more == 0, "harass.stays-in-camp: a save is loaded while he is in our camp: he stays there, and the agent isn't told again that he joined (" + (kept ? "" : "not carried on; ") + more + " messages; " + Did(id) + ")");
            }
        }
    }
}
