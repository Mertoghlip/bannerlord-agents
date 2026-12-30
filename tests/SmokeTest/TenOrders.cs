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
        /// Ten more orders (ontology/units.yaml: order-engage, -hunt, -shadow, -raid, -follow, -leave, -gather, -recruit, -garrison and -reserve) as the module runs them. Written from
        /// the units' entries and their contract alone, without seeing the orders built from them; each check begins with the id of the entry it tests. The orders run on a made-up world
        /// through Runner, with the game's thread replaced by catchers. What a message must tell is looked for by the names and numbers in it, never by its wording. How an order ends is
        /// read from the ending its last step names, not from what the runner then does with the lord. What the moves themselves do in the game doesn't happen here.
        /// </summary>
        private static void TenOrdersTests(string root)
        {
            var moveSink = Runner.MoveSink;
            var releaseSink = Runner.ReleaseSink;
            var thenSink = Runner.ThenSink;
            double danger = Library.DangerHours.Default;
            Library.DangerHours.Default = 3;   // as the orders run in the game
            try
            {
                Brain.Reset("smoketest-ten", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "ten_orcs"), "live", "all") }, null);
                Runner.Reset();
                new TenBench().Run();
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
        private sealed class TenBench
        {
            private const string Me = "p_me";
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly List<BattleRow> _battles = new List<BattleRow>();
            private readonly HashSet<string> _hidden = new HashSet<string>(), _lookedInto = new HashSet<string>();
            private readonly Dictionary<string, string> _holder = new Dictionary<string, string>(), _besieger = new Dictionary<string, string>(), _village = new Dictionary<string, string>();
            private readonly Dictionary<string, float> _garrison = new Dictionary<string, float>();
            /// <summary>Enemy villages beside Bree, by how many hours of Grishnakh's march north of it they lie.</summary>
            private readonly Dictionary<string, double> _north = new Dictionary<string, double>();
            private double _hour = 200000, _pace;
            private float _militia;
            private int _id = 12000, _read;
            private bool _allied, _peace, _seen;
            private PartyRow _me;

            // ---------- the world ----------

            private static PartyRow Lord(string id, string name, string faction, float x, float y, float strength = 700) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = 500, SizeLimit = 1000, Strength = strength, Speed = 4, FoodDays = 30, Gold = 5000, X = x, Y = y,
                Doing = "Hold", Spottable = true
            };

            private PartyRow Put(PartyRow p) { _parties.Add(p); return p; }
            private PartyRow Enemy(string id, string name, float x, float y, float strength = 700) => Put(Lord(id, name, "player_k", x, y, strength));
            private PartyRow Ours(string id, string name, float x, float y, float strength = 700) => Put(Lord(id, name, "orcs", x, y, strength));

            private PartyRow Band(string id, string name, float x, float y, float strength)
            {
                PartyRow p = Lord(id, name, "looters", x, y, strength);
                p.Kind = "bandit";
                p.Leader = null;
                return Put(p);
            }

            /// <summary>An enemy army, seen as its leader's party: the men and the strength are the whole army's.</summary>
            private PartyRow Army(string id, string name, float x, float y, float strength)
            {
                PartyRow p = Enemy(id, name, x, y, strength / 3);
                p.ArmyLeader = p.Id;
                p.ArmyMen = (int)(strength * 0.7f);
                p.ArmyParties = 3;
                p.ArmyStrength = strength;
                return p;
            }

            private Snapshot Picture()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-ten";
                void Place(string id, string name, string kind, string faction, float x, float y, string bound = null) => Add(s, new SettlementRow
                {
                    Id = id, Name = name, Kind = kind, Faction = faction, X = x, Y = y, Garrison = kind == "village" ? 0 : 300, GarrisonStrength = kind == "village" ? 0 : 400, Militia = 100, WallLevel = 1, MarketFood = 200, Bound = bound, VillageState = kind == "village" ? "Normal" : null
                });
                Place("town_orc", "Orc Town", "town", "orcs", 70, 70);
                Place("castle_dg", "Dark Keep", "castle", "dg", 60, 160);
                Place("town_dg", "Dark Town", "town", "dg", 40, 130);
                s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" } };
                s.FactionNames["dg"] = "Dol Guldur";
                s.Factions["player_k"].AtWar.Add("dg");
                if (_allied) { s.Factions["dg"].Allies.Add("orcs"); s.Factions["orcs"].Allies.Add("dg"); }
                foreach (KeyValuePair<string, double> v in _north) Place(v.Key, VillageNames[v.Key], "village", "player_k", 160, 110 + (float)(v.Value * _pace), "castle_men");
                s.SettlementById["village_men"].MilitiaStrength = _militia;
                foreach (KeyValuePair<string, string> h in _holder) s.SettlementById[h.Key].Faction = h.Value;
                foreach (KeyValuePair<string, float> g in _garrison) s.SettlementById[g.Key].GarrisonStrength = g.Value;
                foreach (KeyValuePair<string, string> v in _village)
                {
                    s.SettlementById[v.Key].VillageState = v.Value;
                    s.SettlementById[v.Key].HitPoints = v.Value == "Looted" ? 0 : v.Value == "BeingRaided" ? 0.5f : 1;
                }
                foreach (KeyValuePair<string, string> b in _besieger) { s.SettlementById[b.Key].BesiegedBy = "player_k"; s.SettlementById[b.Key].Besieger = b.Value; }
                if (_peace)
                {
                    s.HostileToWatched.Remove("player_k");
                    s.HostileToPlayer.Remove("orcs");
                    s.Factions["orcs"].AtWar.Remove("player_k");
                    s.Factions["player_k"].AtWar.Remove("orcs");
                }
                foreach (string id in _lookedInto) s.InspectedByWatched.Add(id);   // a place that isn't ours, whose defenders a lord of ours can see
                foreach (string id in _hidden) s.WatchedSees.Remove(id);   // no lord of ours sees that one now
                s.Battles.AddRange(_battles);
                return s;
            }

            private static readonly Dictionary<string, string> VillageNames = new Dictionary<string, string> { ["village_two"] = "Combe", ["village_three"] = "Archet", ["village_four"] = "Staddle" };

            /// <summary>A new day, long after the last: Grishnakh alone, and every place as it was at first.</summary>
            private PartyRow Fresh(float x = 100, float y = 130)
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;
                _parties.Clear();
                _battles.Clear();
                _hidden.Clear();
                _lookedInto.Clear();
                _holder.Clear();
                _besieger.Clear();
                _village.Clear();
                _garrison.Clear();
                _north.Clear();
                _militia = 0;
                _allied = true;
                _peace = false;
                _me = Put(Lord("me", "Grishnakh", "orcs", x, y));
                _pace = Runner.WorldFor(Picture()).PerHour(_me);
                _seen = false;
                return _me;
            }

            private void Look()
            {
                Diag.Hours = _hour;
                Brain.Decide(Picture());
                _seen = true;
            }

            private void Hours(int n, Action each = null) { for (; n > 0; n--) { _hour++; each?.Invoke(); Look(); } }

            private int _stirs;
            /// <summary>On his way he never stands still for long: a lord who does is reported as stuck, whatever his order.</summary>
            private void Stir() { _me.X += _stirs++ % 2 == 0 ? 2 : -2; }

            private void To(string place, float off = 0, bool inside = false)
            {
                SettlementRow h = Picture().SettlementById[place];
                _me.X = h.X + off;
                _me.Y = h.Y;
                _me.InSettlement = inside ? place : null;
            }

            /// <summary>The order given to Grishnakh. No enemy near makes him shelter: what holds under any order is not of these units.</summary>
            private int Order(string tool, string at = null, string target = null, string[] lords = null, JObject next = null, params (string Name, double Value)[] settings)
            {
                if (!_seen) Look();
                Told();
                _moves.Clear();
                return Also(_me, tool, at, target, lords, next, settings);
            }

            /// <summary>An order to a lord of ours beside what the others are doing.</summary>
            private int Also(PartyRow lord, string tool, string at = null, string target = null, string[] lords = null, JObject next = null, params (string Name, double Value)[] settings)
            {
                var o = new ToolOrder { Tool = tool, Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = at, Target = target, Then = next };
                if (lords != null) o.Lords.AddRange(lords);
                o.Settings["caution"] = 0;
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                Runner.Start(++_id, o);
                return _id;
            }

            private static JObject Next => JObject.Parse("{\"do\":\"defend\",\"at\":\"castle_two\"}");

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
            /// <summary>How the order ended, as its last step names it: free, fail or hold (null: it goes on).</summary>
            private static string End(int id)
            {
                ToolInstance t = Now(id);
                if (t == null) return "dropped";
                return !t.Finished ? null : t.State != null && t.Def.States.TryGetValue(t.State, out StateDef s) && s.End != null ? s.End : "stopped";
            }

            private static bool Runs(int id) => End(id) == null;
            private IEnumerable<Move> Of(int id) => _moves.Where(m => m.Key == id).Select(m => m.Value);
            private Move Last(int id) => Of(id).LastOrDefault();
            private static int Names(IEnumerable<string> told, params string[] names) => told.Count(t => names.All(n => t.IndexOf(n, StringComparison.Ordinal) >= 0));
            /// <summary>One message in all, and it names them all.</summary>
            private static bool Once(List<string> told, params string[] names) => told.Count == 1 && Names(told, names) == 1;
            private static List<double> Numbers(string text) => Regex.Matches(text, @"(?<![\w.])\d{1,3}(,\d{3})+(\.\d+)?|(?<![\w.])\d+(\.\d+)?").Cast<Match>().Select(m => double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture)).ToList();
            /// <summary>Is this number in the text, however it is written (1,234 or 1234)?</summary>
            private static bool Has(string text, double number, double give = 1) => Numbers(text).Any(n => Math.Abs(n - number) <= give);
            private static string Say(IEnumerable<string> told) => told.Any() ? "told: " + string.Join(" / ", told) : "told nothing";
            private static string Show(Move m) => m.Verb + " " + (m.Party ?? m.Place ?? "") + (m.X != 0 || m.Y != 0 ? " at " + Math.Round(m.X) + ", " + Math.Round(m.Y) : "");
            private static string Ending(int id) => End(id) == null ? "goes on" : "ended as " + End(id);

            private string Did(int id)
            {
                var shown = new List<string>();
                foreach (Move m in Of(id)) if (shown.Count == 0 || shown[shown.Count - 1] != Show(m)) shown.Add(Show(m));
                if (shown.Count > 8) shown = shown.Take(4).Concat(new[] { "..." }).Concat(shown.Skip(shown.Count - 3)).ToList();
                return (shown.Count == 0 ? "no move" : string.Join("; ", shown)) + "; " + Ending(id);
            }

            private static double Far(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
            private static double Far(Move m, PartyRow p) => m.Verb == null || (m.X == 0 && m.Y == 0) ? 999 : Far(m.X, m.Y, p.X, p.Y);
            private bool Strikes(int id, PartyRow foe) => Last(id).Verb == "engage" && Last(id).Party == foe.Id;

            public void Run()
            {
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => { };
                Runner.ThenSink = (id, then) => { };
                Shapes();
                foreach (string tool in new[] { "engage", "hunt" })
                {
                    Attacks(tool);
                    Odds(tool);
                    Worsens(tool);
                    Battle(tool);
                    Search(tool);
                    Unseen(tool);
                    Gone(tool);
                }
                Chase();
                TooFast();
                ShadowTrails();
                ShadowReports();
                ShadowSight();
                Unseen("shadow");
                Gone("shadow");
                RaidLoots();
                RaidNothingLeft();
                RaidPullsBack();
                RaidBegun();
                Follow();
                Leave();
                GatherForms();
                GatherNext();
                GatherTime();
                GatherBreaks();
                GatherPlace();
                Recruit();
                GarrisonGoesIn();
                GarrisonLeaves();
                GarrisonWhoComes();
                GarrisonAgainstWhom();
                GarrisonUnseen();
                GarrisonNoMatterWhat();
                GarrisonSiege();
                GarrisonIdle();
                GarrisonLost();
                ReserveStation();
                ReserveCant();
                ReserveBack();
                ReserveGone();
            }

            /// <summary>The contract's table, and the settings' values and limits.</summary>
            private void Shapes()
            {
                (string, string, double, double, double) S(string entry, string name, double value, double min, double max) => (entry, name, value, min, max);
                foreach (var (order, kind, at, target, lords, settings) in new[]
                {
                    ("engage", "move", (string)null, "enemy_lord", false, new[] { S("engage.give-up-odds", "give_up_odds", 1.5, 0.3, 10) }),
                    ("hunt", "tool", null, "enemy_lord", false, new[] { S("hunt.lose-hours", "lose_hours", 6, 1, 48), S("hunt.bigger-ratio", "bigger_ratio", 1.2, 0.3, 5) }),
                    ("shadow", "tool", null, "enemy_lord", false, new[] { S("shadow.keep", "keep", 10, 4, 20), S("shadow.report-hours", "report_hours", 6, 1, 48), S("shadow.lose-hours", "lose_hours", 8, 1, 48) }),
                    ("raid", "tool", "enemy_village", null, false, new[] { S("raid.reach", "reach_hours", 0, 0, 24), S("raid.avoid-ratio", "avoid_ratio", 1.2, 0.2, 5), S("raid.avoid-hours", "avoid_hours", 3, 1, 12) }),
                    ("follow", "move", null, "own_lord", false, new (string, string, double, double, double)[0]),
                    ("leave", "move", null, null, false, new (string, string, double, double, double)[0]),
                    ("gather", "army", "friendly_holding", null, true, new[] { S("gather.wait-hours", "wait_hours", 48, 6, 120), S("gather.pull-back", "pull_back", 0, 0, 10), S("orders.reach-march", "near_hours", 24, 0, 72), S("gather.stand-hours", "stand_hours", 0, 0, 240) }),
                    ("recruit", "move", "friendly_holding", null, false, new[] { S("recruit.max-days", "max_days", 10, 1, 30) }),
                    ("garrison", "tool", "friendly_fort", null, false, new[] { S("garrison.stay-inside", "stay_inside", 0, 0, 1), S("orders.idle-days", "idle_days", 4, 0, 30) }),
                    ("reserve", "tool", null, "own_lord", false, new[] { S("reserve.keep", "keep", 3, 3, 30), S("reserve.away", "away", 0, 0, 1) })
                })
                {
                    ToolDef d = Library.Get(order);
                    string[] own = d == null ? new string[0] : d.Settings.Keys.Where(k => !Library.Shared(k)).OrderBy(k => k).ToArray();
                    Check(d != null && d.Valid && d.Kind == kind && d.At == at && d.Target == target && d.Lords == lords, "contract: " + order + " is an order of the kind " + kind + ", given at " + (at ?? "nothing") + ", for " + (target ?? "nobody") + (lords ? ", with a list of lords" : "")
                          + " (" + (d == null ? "there is none" : d.Kind + ", " + (d.At ?? "nothing") + ", " + (d.Target ?? "nobody") + (d.Lords ? ", with lords" : "") + (d.Valid ? "" : "; " + string.Join("; ", d.Problems))) + ")");
                    Check(own.SequenceEqual(settings.Select(x => x.Item2).OrderBy(k => k)), "contract: " + order + " has these options of its own and no others: " + (settings.Length == 0 ? "none" : string.Join(", ", settings.Select(x => x.Item2))) + " (" + (own.Length == 0 ? "none" : string.Join(", ", own)) + ")");
                    foreach (var (entry, name, value, min, max) in settings)
                    {
                        SettingDef o = d != null && d.Settings.TryGetValue(name, out SettingDef found) ? found : null;
                        Check(o != null && Math.Abs(o.Default - value) < 1e-9 && Math.Abs(o.Min - min) < 1e-9 && Math.Abs(o.Max - max) < 1e-9, entry + ": the option " + name + " of " + order + " is " + value + ", from " + min + " to " + max + " (" + (o == null ? "there is none" : o.Default + ", " + o.Min + " to " + o.Max) + ")");
                    }
                }
            }

            // ---------- engage and hunt ----------

            private static string Chasing(string tool) => tool == "engage" ? "engage.attacks" : "hunt.chases";
            private static string Stopping(string tool) => tool == "engage" ? "engage.breaks-off" : "hunt.stops";

            /// <summary>A slower enemy straight east of Grishnakh, so that nothing about his speed is told.</summary>
            private PartyRow Quarry(float off = 50, float strength = 600)
            {
                PartyRow foe = Enemy("one", "Halbarad", _me.X + off, _me.Y, strength);
                foe.Speed = 3;
                return foe;
            }

            private void Closing(PartyRow foe, float by = 3) { if (foe.X - _me.X > by) _me.X += by; }

            private void Attacks(string tool)
            {
                foreach (bool army in new[] { false, true })
                {
                    Fresh();
                    PartyRow foe = army ? Army("one", "Halbarad", 160, 130, 650) : Quarry(60);
                    foe.Speed = 3;
                    int id = Order(tool, null, foe.Id);
                    Hours(8, () => { foe.X += 1; Closing(foe, 4); });
                    List<string> told = Told();
                    Check(Runs(id) && Of(id).Any() && Of(id).All(m => m.Verb == "engage" && m.Party == foe.Id), Chasing(tool) + ": he rides at the enemy " + (army ? "army" : "lord") + " he was sent at and attacks (" + Did(id) + ")");
                    Check(told.Count == 0, Chasing(tool) + ": and while he closes in on a slower enemy, the agent is told nothing (" + Say(told) + ")");
                }
            }

            /// <summary>Do the numbers in the message weigh the fight as the order itself does: the odds, as a number or in percent, or both sides' strengths?</summary>
            private static bool Weighs(string text, (double Odds, double Side) fight) =>
                Has(text, fight.Odds * 100, 1.01) || Has(text, fight.Odds, 0.051) || (Has(text, fight.Side, 0.01 * fight.Side) && Has(text, fight.Odds * fight.Side, 0.01 * fight.Odds * fight.Side));

            private (double Odds, double Side) Fight(int id, PartyRow foe)
            {
                IScope s = Runner.ScopeOf(id, Runner.WorldFor(Picture()));
                return (Expr.Number(s?.Call("fight_odds", new object[] { foe.Id })), Expr.Number(s?.Call("fight_side", new object[] { foe.Id })));
            }

            private void Odds(string tool)
            {
                string name = tool == "engage" ? "give_up_odds" : "bigger_ratio", entry = tool == "engage" ? "engage.give-up-odds" : "hunt.bigger-ratio";
                double bar = tool == "engage" ? 1.5 : 1.2, most = tool == "engage" ? 10 : 5;
                foreach (var (strength, set, off) in new[]
                {
                    (700 * (float)(bar - 0.1), 0.0, false), (tool == "engage" ? 1050f : 840f, 0.0, false), (700 * (float)(bar + 0.1), 0.0, true),
                    (1260f, 2.0, false), (1540f, 2.0, true), (420f, 0.5, true), (280f, 0.5, false), (tool == "engage" ? 21000f : 4200f, most, tool == "hunt")
                })
                {
                    Fresh();
                    PartyRow foe = Quarry(40, strength);
                    int id = set == 0 ? Order(tool, null, foe.Id) : Order(tool, null, foe.Id, null, null, (name, set));
                    bool first = Runs(id) && Told().Count == 0;
                    (double Odds, double Side) fight = Fight(id, foe);
                    Hours(1, () => Closing(foe));
                    if (!off) Hours(4, () => Closing(foe));
                    List<string> told = Told();
                    string with = Math.Round(strength) + " against his 700" + (set == 0 ? "" : ", with " + name + " " + set.ToString(CultureInfo.InvariantCulture));
                    if (!off)
                        Check(Runs(id) && told.Count == 0, (set == 0 ? Stopping(tool) : entry) + ": " + with + ": " + (set == 10 ? "at its highest the bar never makes him break off" : Math.Abs(strength / 700 - bar) < 1e-6 ? "at the bar the odds aren't worse than it: he goes on" : "he goes on") + " (" + Did(id) + "; " + Say(told) + ")");
                    else
                        Check(first && End(id) == "fail" && Once(told, "Grishnakh", "Halbarad") && Weighs(told[0], fight), (set == 0 ? Stopping(tool) : entry) + ": " + with + ": not at the first look, but an hour later he breaks off: the order ends as fail, and one message names him and Halbarad and tells the odds, "
                              + fight.Odds.ToString("0.00", CultureInfo.InvariantCulture) + ", or both strengths (" + (first ? "" : "over or told at the first look; ") + Did(id) + "; " + Say(told) + ")");
                }

                // others on both sides: the numbers told are those of the whole fight
                Fresh();
                PartyRow big = Quarry(20, 1500);
                Enemy("two", "Theoden", 124, 134, 1100);
                PartyRow beside = Ours("tail", "Radbug", 101, 131, 500);
                int mine = Order(tool, null, big.Id);
                Also(beside, "engage", null, big.Id, null, null, ("give_up_odds", 10));
                (double Odds, double Side) whole = Fight(mine, big);
                Hours(1);
                List<string> said = Told();
                Check(whole.Side > 1100 && whole.Odds * whole.Side > 2400 && End(mine) == "fail" && Once(said, "Grishnakh", "Halbarad") && Weighs(said[0], whole), "together.one-reckoning: " + tool + ": he and Radbug against Halbarad and Theoden: the numbers told are the ones the order decides by, odds of "
                      + whole.Odds.ToString("0.00", CultureInfo.InvariantCulture) + " and " + Math.Round(whole.Side) + " on our side (" + Did(mine) + "; " + Say(said) + ")");

                // two sent at the same enemy in the same hour: too few alone, enough together
                Fresh();
                PartyRow strong = Quarry(20, 1300);
                PartyRow second = Ours("tail", "Radbug", 101, 131);
                int a = Order(tool, null, strong.Id), b = Also(second, tool, null, strong.Id);
                Hours(5);
                said = Told();
                Check(Runs(a) && Runs(b) && said.Count == 0, Stopping(tool) + ": he and Radbug, 700 each, are sent at 1,300 in the same hour: each counts the other, so neither breaks off (" + Did(a) + "; Radbug " + Ending(b) + "; " + Say(said) + ")");
            }

            /// <summary>The odds turn bad only later: he breaks off then, his next order or not.</summary>
            private void Worsens(string tool)
            {
                Fresh();
                PartyRow foe = Quarry(60);
                int id = Order(tool, null, foe.Id, null, Next);
                Hours(5, () => Closing(foe));
                bool before = Runs(id) && Told().Count == 0;
                foe.Strength = 2000;
                Hours(1, () => Closing(foe));
                List<string> told = Told();
                Check(before && End(id) == "fail" && Once(told, "Grishnakh", "Halbarad"), Stopping(tool) + ": Halbarad grows from 600 to 2,000 during the chase: within the hour the order ends as fail, also with a next order, and the agent is told, once (" + (before ? "" : "over or told before; ") + Did(id) + "; " + Say(told) + ")");
            }

            private static BattleRow Field(PartyRow attacker, PartyRow defender, double hour, string kind = "field", string place = null) => new BattleRow
            {
                Key = attacker.Id + "@" + hour.ToString("0.00", CultureInfo.InvariantCulture), Kind = kind, Settlement = place, X = defender.X, Y = defender.Y, StartHours = hour,
                Attackers = new BattleSideRow { Leader = attacker.Id, Faction = attacker.Faction, Healthy = attacker.Men, StartHealthy = attacker.Men, Power = 2, Morale = 60, Parties = { attacker.Id } },
                Defenders = new BattleSideRow { Leader = defender.Id, Faction = defender.Faction, Healthy = defender.Men, StartHealthy = defender.Men, Power = 2, Morale = 60, Parties = { defender.Id } }
            };

            private void Fighting(PartyRow a, PartyRow b, string kind = "field", string place = null)
            {
                a.InBattle = b.InBattle = true;
                _battles.Add(Field(a, b, _hour, kind, place));
            }

            private void Battle(string tool)
            {
                foreach (var (what, hours) in new[] { ("odds", 4), ("chase", 11), ("sight", 10) })
                {
                    if (what == "chase" && tool == "hunt") continue;
                    Fresh();
                    PartyRow foe = Quarry(9);
                    int id = Order(tool, null, foe.Id);
                    Hours(2, () => Closing(foe, 4));
                    _me.X = foe.X - 0.5f;
                    Fighting(_me, foe);
                    Hours(1);
                    bool before = Runs(id);
                    Told();
                    if (what == "odds") { foe.Strength = 5000; _me.Strength = 400; }
                    if (what == "sight") _hidden.Add(foe.Id);
                    Hours(hours);
                    List<string> told = Told();
                    Check(before && Runs(id) && told.Count == 0, Stopping(tool) + ": once the battle has begun, " + (what == "odds" ? "odds of 12 to 1 don't end the order" : what == "chase" ? "11 hours without getting closer don't end the order" : "10 hours in which nobody else sees Halbarad don't end the order")
                          + ", and nobody is told that he broke off (" + (before ? "" : "over before; ") + Did(id) + "; " + Say(told) + ")");
                }
            }

            private void Search(string tool)
            {
                Fresh();
                PartyRow foe = Quarry(40);
                int id = Order(tool, null, foe.Id);
                Hours(2, () => Closing(foe));
                foe.X = 170;   // out of sight he goes somewhere else, which nobody of ours can know
                foe.Y = 170;
                _hidden.Add(foe.Id);
                Hours(2, () => _me.X += 3);
                Move to = Last(id);
                int quiet = Told().Count;
                Check(Runs(id) && Far(to.X, to.Y, 140, 130) < 1.5 && to.Verb != "hold", "orders.search: " + tool + ": Halbarad goes out of sight: he rides to where he was last seen, 140, 130, and not to where he really is (" + Did(id) + ")");
                _hidden.Clear();
                Hours(1);
                quiet += Told().Count;
                Check(Runs(id) && Strikes(id, foe), "orders.search: " + tool + ": and once Halbarad is seen again he attacks him as before (" + Did(id) + ")");
                Check(quiet == 0, "orders.search: " + tool + ": the agent isn't told of an enemy who is out of sight for a while (" + quiet + " messages)");
                // hours unseen are counted anew each time
                _hidden.Add(foe.Id);
                foe.X = _me.X + 30;
                Hours(4);
                _hidden.Clear();
                Hours(1, () => Closing(foe));
                _hidden.Add(foe.Id);
                Hours(4);
                Check(Runs(id), "orders.lost-track: " + tool + ": twice 4 hours out of sight with an hour in sight between them aren't 6 hours unseen: he searches on (" + Did(id) + ")");
            }

            /// <summary>Out of sight for good. The hours count from when the enemy was last seen, or from the order, when he was out of sight all along.</summary>
            private void Unseen(string tool)
            {
                int usual = tool == "shadow" ? 8 : 6;
                foreach (int set in tool == "engage" ? new[] { 0 } : new[] { 0, 14, 3 })
                {
                    int hours = set == 0 ? usual : set;
                    Fresh();
                    PartyRow foe = Quarry(40);
                    int id = set == 0 ? Order(tool, null, foe.Id, null, Next) : Order(tool, null, foe.Id, null, Next, ("lose_hours", set));
                    Hours(2, () => Closing(foe));
                    _hidden.Add(foe.Id);
                    Hours(hours - 1, () => _me.X += 0.5f);
                    bool before = Runs(id);
                    Told();
                    Hours(3, () => _me.X += 0.5f);
                    List<string> told = Told();
                    Check(before && End(id) == "free" && Once(told, "Grishnakh", "Halbarad"), (set == 0 ? "orders.lost-track: " + tool : tool + ".lose-hours: with lose_hours " + set) + ": Halbarad stays out of sight: after " + (hours - 1) + " hours he still searches, after " + hours
                          + " the order ends as free, so that a next order starts, and the agent is told, once (" + (before ? "" : "over too early; ") + Did(id) + "; " + Say(told) + ")");
                }
                // last seen long before the order
                Fresh();
                PartyRow old = Quarry(40);
                Look();
                _hidden.Add(old.Id);
                Hours(30);
                int late = Order(tool, null, old.Id);
                Hours(usual - 1, () => _me.X += 3);
                bool searches = Runs(late);
                int early = Told().Count;
                Hours(3);
                List<string> said = Told();
                Check(searches && early == 0, (tool == "shadow" ? "shadow.sight" : "orders.search") + ": " + tool + ": Halbarad was last seen 30 hours before the order: he rides there and searches for " + (usual - 1) + " hours all the same, and nobody is told that he lost sight (" + (searches ? "" : "over too early; ") + early + " messages; " + Did(late) + ")");
                Check(searches && End(late) == "free" && Once(said, "Grishnakh", "Halbarad"), "orders.lost-track: " + tool + ": and after the full " + usual + " hours without any sight the order ends as free and the agent is told, once (" + Did(late) + "; " + Say(said) + ")");
            }

            private void Gone(string tool)
            {
                foreach (string how in new[] { "beaten", "beaten out of sight", "peace" })
                {
                    Fresh();
                    PartyRow foe = Quarry(40);
                    int id = Order(tool, null, foe.Id);
                    Hours(2, () => Closing(foe));
                    if (how == "beaten out of sight") { _hidden.Add(foe.Id); Hours(2); }
                    bool before = Runs(id);
                    Told();
                    if (how == "peace") _peace = true; else _parties.Remove(foe);
                    Hours(2);
                    List<string> told = Told();
                    Check(before && End(id) == "free" && Once(told, "Halbarad"), "orders.target-gone: " + tool + ": " + (how == "peace" ? "Halbarad's realm makes peace with ours" : how == "beaten" ? "Halbarad is beaten or captured" : "Halbarad is beaten while he searches for him")
                          + ": the order ends as free and the agent is told, once (" + (before ? "" : "over before; ") + Did(id) + "; " + Say(told) + ")");
                }
            }

            private void Chase()
            {
                // no closer: standing, and with both riding
                foreach (bool ride in new[] { false, true })
                {
                    Fresh();
                    PartyRow foe = Quarry(40);
                    int id = Order("engage", null, foe.Id, null, Next);
                    void Go() { if (ride) { foe.X += 3; _me.X += 3; } }
                    Hours(7, Go);
                    bool before = Runs(id) && Told().Count == 0;
                    Hours(3, Go);
                    List<string> told = Told();
                    Check(before && End(id) == "fail" && Once(told, "Grishnakh", "Halbarad"), "engage.gives-up: " + (ride ? "Halbarad rides as fast as he does and stays 40 ahead" : "he gets no closer than 40 to Halbarad") + ": after 7 hours he chases on, after 8 the order ends as fail and the agent is told, once ("
                          + (before ? "" : "over or told too early; ") + Did(id) + "; " + Say(told) + ")");
                }
                // closer all the time, then no more
                Fresh();
                PartyRow slow = Quarry(80);
                int chase = Order("engage", null, slow.Id);
                Hours(20, () => { slow.X += 1; _me.X += 3; });
                bool on = Runs(chase);
                Hours(6);
                bool still = Runs(chase) && Told().Count == 0;
                Hours(4);
                Check(on && still && End(chase) == "fail", "engage.chase-hours: 20 hours in which he gains 2 an hour, and 6 without gaining: he chases on. Only 8 hours without getting closer end it (" + (on ? "" : "over while he gained; ") + (still ? "" : "over or told too early; ") + Did(chase) + ")");
                // a hunter goes on for days
                Fresh();
                PartyRow away = Quarry(40);
                int hunt = Order("hunt", null, away.Id);
                Hours(24 * 5, () => { away.X += 0.2f; _me.X += 0.2f; });
                List<string> said = Told();
                Check(Runs(hunt) && Of(hunt).All(m => m.Verb == "engage" && m.Party == away.Id) && said.Count == 0, "hunt.chases: five days without getting closer to an enemy he sees: the hunt goes on, and nobody is told anything of a slower one (" + Did(hunt) + "; " + Say(said) + ")");
            }

            /// <summary>An enemy as fast as he is, or faster, can't be caught: judged by the two speeds alone.</summary>
            private void TooFast()
            {
                foreach (var (mine, his, fast) in new[] { (4f, 3f, false), (4f, 3.8f, false), (4f, 4f, true), (3.7f, 3.7f, true), (4.3f, 4.3f, true), (4f, 5f, true) })
                {
                    Fresh();
                    PartyRow foe = Quarry(40);
                    _me.Speed = mine;
                    foe.Speed = his;
                    int id = Order("hunt", null, foe.Id);
                    Hours(2);
                    List<string> told = Told();
                    int soon = told.Count;
                    Hours(72);
                    told.AddRange(Told());
                    string speeds = "a hunter of speed " + mine.ToString(CultureInfo.InvariantCulture) + " after an enemy of speed " + his.ToString(CultureInfo.InvariantCulture);
                    Check(Runs(id) && (fast ? soon == 1 && Once(told, "Grishnakh", "Halbarad") : told.Count == 0), "hunt.chases: " + speeds + ": " + (fast ? "the agent is told within two hours that he can't catch him, once in three days" : "the agent isn't told that he can't catch him") + ", and he hunts on (" + Say(told) + "; " + Did(id) + ")");
                }
                // slower at first, then faster, slower and faster again, and out of sight between: still told once
                Fresh();
                PartyRow quarry = Quarry(40);
                int hunt = Order("hunt", null, quarry.Id);
                Hours(10);
                int early = Told().Count;
                quarry.Speed = 5;
                Hours(3);
                List<string> once = Told();
                quarry.Speed = 3;
                Hours(5);
                quarry.Speed = 6;
                Hours(5);
                _hidden.Add(quarry.Id);
                Hours(3);
                _hidden.Clear();
                Hours(10);
                List<string> more = Told();
                Check(early == 0 && Once(once, "Grishnakh", "Halbarad") && more.Count == 0 && Runs(hunt), "hunt.chases: Halbarad becomes faster after ten hours: told then, and not again when he slows down, speeds up, or is found again (" + early + " too early; " + Say(once) + "; later " + Say(more) + ")");
            }

            // ---------- shadow ----------

            private PartyRow Trailed(float x, float y) => Enemy("one", "Halbarad", x, y, 3000);

            private void ShadowTrails()
            {
                foreach (int set in new[] { 0, 16, 5 })
                {
                    int keep = set == 0 ? 10 : set;
                    Fresh();
                    PartyRow foe = Trailed(150, 130);
                    int id = set == 0 ? Order("shadow", null, foe.Id) : Order("shadow", null, foe.Id, null, null, ("keep", set));
                    double first = Far(Last(id), foe);
                    _me.X = 150 - keep;
                    Hours(1);
                    foe.X = 175;
                    foe.Y = 150;
                    Hours(1);
                    double then = Far(Last(id), foe);
                    bool Kept(double d) => d >= keep - 2.1 && d <= keep + 3.1;
                    Check(Runs(id) && Kept(first) && Kept(then), "shadow.trails: " + (set == 0 ? "" : "with keep " + set + ", ") + "he rides to about " + keep + " from Halbarad, and to about " + keep + " from him again when he moves on (" + Math.Round(first, 1) + ", then " + Math.Round(then, 1) + "; " + Did(id) + ")");
                    // that one turns and comes close
                    _me.X = foe.X - keep;
                    _me.Y = foe.Y;
                    Hours(1);
                    foe.X = _me.X + 2;
                    Hours(1);
                    double back = Far(Last(id), foe);
                    Check(Runs(id) && Kept(back) && Last(id).X < _me.X, "shadow.trails: Halbarad comes up to 2 from him: he steps back, away from him, to about " + keep + " again (" + Math.Round(back, 1) + "; " + Did(id) + ")");
                }
                Fresh();
                PartyRow weak = Trailed(130, 130);
                weak.Strength = 50;
                int trail = Order("shadow", null, weak.Id);
                int hour = 0;
                Hours(24 * 5, () => { hour++; weak.X = 130 + 20 * (float)Math.Sin(hour / 9.0); weak.Y = 130 + 20 * (float)Math.Cos(hour / 9.0); _me.X = weak.X - 10; _me.Y = weak.Y; });
                Check(Runs(trail) && !Of(trail).Any(m => m.Verb == "engage"), "shadow.trails: five days behind an enemy he could easily beat: he never attacks (" + Did(trail) + ")");
            }

            private static void Heads(PartyRow p, string place) { p.Doing = place == null ? "Hold" : "GoToSettlement"; p.TargetSettlement = place; }

            private void ShadowReports()
            {
                // at once, and then every so many hours
                foreach (int set in new[] { 0, 3, 24 })
                {
                    int every = set == 0 ? 6 : set;
                    Fresh();
                    PartyRow foe = Trailed(112, 130);
                    int id = set == 0 ? Order("shadow", null, foe.Id) : Order("shadow", null, foe.Id, null, null, ("report_hours", set));
                    List<string> first = Told();
                    Hours(every - 1);
                    int early = Told().Count;
                    Hours(1);
                    List<string> second = Told();
                    Hours(3 * every);
                    List<string> later = Told();
                    Check(Once(first, "Halbarad"), "shadow.reports: " + (set == 0 ? "" : "with report_hours " + set + ": ") + "Halbarad is in sight when the order comes: the agent is told of him at once, in one message (" + Say(first) + ")");
                    Check(early == 0 && Once(second, "Halbarad") && later.Count == 3 && Names(later, "Halbarad") == 3 && Runs(id), "shadow.report-hours: then a report every " + every + " hours and none between: " + (every - 1) + " hours later none, after " + every + " one, in " + 3 * every + " hours more three ("
                          + early + ", " + second.Count + ", " + later.Count + "; " + Say(second) + ")");
                }

                // where he is and what he does
                string Word(float x, float y, string toward)
                {
                    Fresh(x - 10, y);
                    PartyRow p = Trailed(x, y);
                    Heads(p, toward);
                    Order("shadow", null, p.Id);
                    return Told().FirstOrDefault(t => t.Contains("Halbarad")) ?? "";
                }
                string west = Word(120, 130, null), east = Word(165, 112, null), goes = Word(120, 130, "castle_two"), other = Word(120, 130, "castle_orc");
                Check(west != "" && east != "" && west != east, "shadow.reports: the report says where Halbarad is: at 120, 130 and at 165, 112 he is told of differently (" + west + " / " + east + ")");
                Check(goes.Contains("Orc Keep") && other.Contains("Orc Castle") && goes != west && goes != other, "shadow.reports: and what he does: riding to Orc Keep, or to Orc Castle (" + goes + " / " + other + ")");

                // a turn is told at once, and the hours to the next report run from it
                foreach (var (from, to, what) in new[]
                {
                    ("castle_orc", "castle_two", "turns from Orc Castle to Orc Keep"), ("castle_orc", null, "stops heading for Orc Castle"), (null, "castle_two", "headed nowhere and now heads for Orc Keep")
                })
                {
                    Fresh();
                    PartyRow foe = Trailed(112, 130);
                    Heads(foe, from);
                    int id = Order("shadow", null, foe.Id);
                    Hours(3);
                    Told();
                    Heads(foe, to);
                    Hours(1);
                    List<string> turn = Told();
                    Hours(5);
                    int early = Told().Count;
                    Hours(1);
                    List<string> next = Told();
                    Check(Once(turn, "Halbarad") && (to == null || turn[0].Contains("Orc Keep")) && Runs(id), "shadow.reports: Halbarad " + what + ": the agent is told within the hour, once (" + Say(turn) + ")");
                    Check(turn.Count == 1 && early == 0 && next.Count == 1, "shadow.reports: and the 6 hours to the next report run from that one, 4 hours after the first: nothing for 5 hours, then one (" + early + ", then " + next.Count + ")");
                }
            }

            private void ShadowSight()
            {
                Fresh();
                PartyRow foe = Trailed(112, 130);
                int id = Order("shadow", null, foe.Id, null, null, ("report_hours", 1));
                Hours(3);
                Told();
                foe.X = 170;
                foe.Y = 170;
                _hidden.Add(foe.Id);
                Hours(1);
                List<string> lost = Told();
                Hours(4);
                int silent = Told().Count;
                Move to = Last(id);
                Check(Once(lost, "Halbarad") && silent == 0 && Runs(id), "shadow.sight: Halbarad goes out of sight: the agent is told within the hour, once, and there are no reports of what nobody sees (" + Say(lost) + "; " + silent + " later)");
                Check(Far(to.X, to.Y, 112, 130) < 1.5 && to.Verb != "hold", "orders.search: shadow: he rides to where Halbarad was last seen, 112, 130 (" + Did(id) + ")");
                _hidden.Clear();
                Hours(1);
                List<string> found = Told();
                double keeps = Far(Last(id), foe);
                Check(Once(found, "Halbarad") && Runs(id) && keeps >= 7.9 && keeps <= 13.1, "shadow.sight: and when he is seen again the agent is told, once, and he trails him as before (" + Say(found) + "; " + Did(id) + ")");

                // finding him again is a report too: the next is due six hours after it
                Fresh();
                foe = Trailed(112, 130);
                Order("shadow", null, foe.Id);
                Hours(3);
                _hidden.Add(foe.Id);
                Hours(2);
                _hidden.Clear();
                Hours(1);
                Told();
                Hours(5);
                int early = Told().Count;
                Hours(1);
                int due = Told().Count;
                Check(early == 0 && due == 1, "shadow.report-hours: found again 6 hours after the first report: the next comes 6 hours after that word, not before (" + early + " in 5 hours, then " + due + ")");

                // out of sight when the order comes: the first sight brings the first report
                Fresh();
                foe = Trailed(125, 130);
                Look();
                _hidden.Add(foe.Id);
                Hours(3);
                int trail = Order("shadow", null, foe.Id);
                Hours(4, () => _me.X += 3);
                int none = Told().Count;
                _hidden.Clear();
                Hours(1);
                List<string> first = Told();
                Check(Runs(trail) && none == 0 && Once(first, "Halbarad"), "shadow.reports: Halbarad is out of sight when the order comes: nothing is told until he is first in sight, 4 hours later, and then the first report (" + none + " before; " + Say(first) + ")");
            }

            // ---------- raid ----------

            private static readonly string[] Villages = { "village_men", "village_two", "village_three", "village_four" };

            /// <summary>Three more enemy villages north of Bree: Combe 3 hours of his march from it, Archet 5, Staddle 9 and so 4 from Archet.</summary>
            private void MoreVillages()
            {
                _north["village_two"] = 3;
                _north["village_three"] = 5;
                _north["village_four"] = 9;
            }

            private void Raiding(string village, bool on)
            {
                _me.Raiding = on ? village : null;
                _me.InBattle = on;
                _village[village] = on ? "BeingRaided" : "Looted";
                if (on) To(village);
            }

            /// <summary>He does as he is told: rides to the village, raids it for some hours until it is looted, and so on. Which villages he was sent to, in turn.</summary>
            private List<string> Loots(int id, int most = 6)
            {
                var sent = new List<string>();
                while (Runs(id) && sent.Count < most)
                {
                    Move m = Last(id);
                    if (m.Verb != "raid" || (sent.Count > 0 && sent[sent.Count - 1] == m.Place)) break;
                    sent.Add(m.Place);
                    To(m.Place, -3);
                    Hours(1);
                    if (Last(id).Place != m.Place) continue;
                    Raiding(m.Place, true);
                    Hours(4);
                    Raiding(m.Place, false);
                    Hours(2);
                }
                return sent;
            }

            private void RaidLoots()
            {
                Fresh(140, 125);
                MoreVillages();
                int id = Order("raid", "village_men");
                Hours(2);
                bool rides = Runs(id) && Of(id).Any() && Of(id).All(m => m.Verb == "raid" && m.Place == "village_men");
                Raiding("village_men", true);
                Hours(5);
                bool on = Runs(id) && Of(id).All(m => m.Verb == "raid" && m.Place == "village_men");
                List<string> told = Told();
                Raiding("village_men", false);
                Hours(2);
                List<string> end = Told();
                Check(rides && on && told.Count == 0, "raid.loots: he rides to Bree and raids it until it is looted, and nobody is told anything meanwhile (" + (rides ? "" : "he didn't ride there; ") + Did(id) + "; " + Say(told) + ")");
                Check(on && End(id) == "free" && !Of(id).Any(m => m.Place != null && m.Place != "village_men") && end.Count <= 1, "raid.ends: Bree is looted, and with no reach in the order there is nothing left to raid: it ends as free, though Combe is 3 hours away (" + Did(id) + "; " + Say(end) + ")");

                foreach (var (reach, wanted, what) in new[]
                {
                    (6.0, new[] { "village_men", "village_two", "village_three" }, "with a reach of 6 hours he then raids Combe, 3 hours from Bree, and Archet, 5 hours from it, but not Staddle, 9 hours from Bree and only 4 from Archet"),
                    (4.0, new[] { "village_men", "village_two" }, "with a reach of 4 hours he then raids Combe, and not Archet, 5 hours from Bree"),
                    (12.0, Villages, "with a reach of 12 hours he raids all four")
                })
                {
                    Fresh(140, 125);
                    MoreVillages();
                    id = Order("raid", "village_men", null, null, null, ("reach_hours", reach));
                    List<string> sent = Loots(id);
                    told = Told();
                    Check(sent.Count > 0 && sent[0] == "village_men" && sent.OrderBy(v => v).SequenceEqual(wanted.OrderBy(v => v)) && End(id) == "free", "raid.reach: " + what + ". Then the order ends as free (" + string.Join(", ", sent) + "; " + Ending(id) + ")");
                    Check(told.Count <= 1, "raid.loots: with a reach of " + reach + " hours: nobody is told when he goes on to the next village (" + Say(told) + ")");
                }
            }

            private void RaidNothingLeft()
            {
                foreach (var (what, when) in new[] { ("looted", "at first"), ("ours", "at first"), ("looted", "on the way"), ("ours", "on the way"), ("peace", "on the way") })
                foreach (double reach in new[] { 0.0, 6.0 })
                {
                    if (what == "peace" && reach > 0) continue;
                    Fresh(140, 125);
                    MoreVillages();
                    void Happens() { if (what == "looted") _village["village_men"] = "Looted"; else if (what == "ours") _holder["village_men"] = "orcs"; else _peace = true; }
                    if (when == "at first") Happens();
                    int id = Order("raid", "village_men", null, null, null, ("reach_hours", reach));
                    bool before = true;
                    if (when != "at first")
                    {
                        Hours(2, () => _me.X += 2);
                        before = Runs(id);
                        Happens();
                    }
                    Hours(when == "at first" ? 1 : 2);
                    string how = "Bree " + (what == "looted" ? "is looted already" : what == "ours" ? "is no longer an enemy's" : "is of a realm that has made peace with us") + (when == "at first" ? " when the order comes" : " before he gets there");
                    if (reach == 0) Check(before && End(id) == "free", "raid.ends: " + how + ": nothing is left to raid, and the order ends as free (" + Did(id) + ")");
                    else Check(before && Runs(id) && Last(id).Verb == "raid" && (Last(id).Place == "village_two" || Last(id).Place == "village_three"), "raid.loots: " + how + ", and the order has a reach of 6 hours: he goes on to another village within it (" + Did(id) + ")");
                }
                // the next village is looted by others while he rides there
                Fresh(140, 125);
                MoreVillages();
                _village["village_men"] = "Looted";
                int raid = Order("raid", "village_men", null, null, null, ("reach_hours", 6));
                Hours(1);
                string next = Last(raid).Place;
                if (next != null) _village[next] = "Looted";
                Hours(2);
                Check(next != null && next != "village_men" && Runs(raid) && Last(raid).Verb == "raid" && Last(raid).Place != next && Last(raid).Place != "village_four", "raid.loots: the village he rides to next is looted by others: he goes on to the last one within the reach (" + Did(raid) + ")");
            }

            /// <summary>Grishnakh on his way to Bree, with whoever is near him at the hour told; the hours are of his own march.</summary>
            private void RaidPullsBack()
            {
                (string Id, string Name, float Strength, double East, float Speed, string Kind) F(string id, string name, float strength, double hours, float speed = 4, string kind = "lord") => (id, name, strength, hours, speed, kind);
                foreach (var (forces, ratio, hours, off, what) in new[]
                {
                    (new[] { F("one", "Halbarad", 910, 2) }, 0.0, 0.0, true, "Halbarad's 910, 1.3 times his 700, are 2 hours away"),
                    (new[] { F("one", "Halbarad", 770, 2) }, 0.0, 0.0, false, "Halbarad's 770, 1.1 times his 700, are 2 hours away"),
                    (new[] { F("one", "Halbarad", 700, 2) }, 1.0, 0.0, true, "with avoid_ratio 1, Halbarad's 700 against his 700 are just at the bar"),
                    (new[] { F("one", "Halbarad", 910, 2) }, 2.0, 0.0, false, "with avoid_ratio 2, Halbarad's 910 are 2 hours away"),
                    (new[] { F("one", "Halbarad", 5000, 4.5) }, 0.0, 0.0, false, "Halbarad's 5,000 are four and a half hours away"),
                    (new[] { F("one", "Halbarad", 5000, 4.5) }, 0.0, 6.0, true, "with avoid_hours 6, Halbarad's 5,000 are four and a half hours away"),
                    (new[] { F("one", "Halbarad", 5000, 2) }, 0.0, 1.0, false, "with avoid_hours 1, Halbarad's 5,000 are 2 hours away"),
                    (new[] { F("one", "Halbarad", 5000, 2.2, 1) }, 0.0, 0.0, true, "Halbarad's 5,000 are 2 hours of his own march away, though they are too slow to reach him in 3"),
                    (new[] { F("one", "Halbarad", 5000, 4.5, 9) }, 0.0, 0.0, false, "Halbarad's 5,000 are four and a half hours of his own march away, though they ride fast enough to reach him in 3"),
                    (new[] { F("one", "Halbarad", 300, 2), F("two", "Theoden", 5000, 4.5) }, 0.0, 0.0, false, "Halbarad's 300 are 2 hours away, and Theoden's 5,000, who could join them later, four and a half"),
                    (new[] { F("one", "Halbarad", 500, 2.4), F("two", "Theoden", 500, -2.4) }, 0.0, 0.0, true, "Halbarad's 500 are 2 hours to the east and Theoden's 500 as far to the west, 1,000 together"),
                    (new[] { F("one", "Wolves", 910, 1, 4, "bandit") }, 0.0, 0.0, true, "a band of 910 is an hour away"),
                    (new[] { F("one", "Wolves", 500, 1, 4, "bandit"), F("two", "Reavers", 500, 1.2, 4, "bandit") }, 0.0, 0.0, true, "two bands of 500 side by side are an hour away, and either would join the other's fight"),
                    (new[] { F("one", "Halbarad", 500, 1.5), F("two", "Wolves", 500, 1, 4, "bandit") }, 0.0, 0.0, false, "Halbarad's 500 and a band of 500 are near him, two fights that are never added up")
                })
                {
                    Fresh(130, 60);
                    int id = Order("raid", "village_men", null, null, Next, (ratio > 0 ? "avoid_ratio" : "caution", ratio), (hours > 0 ? "avoid_hours" : "caution", hours));
                    Hours(1);
                    bool before = Runs(id) && Told().Count == 0;
                    foreach (var f in forces)
                    {
                        PartyRow p = f.Kind == "bandit" ? Band(f.Id, f.Name, 130 + (float)(f.East * _pace), 60, f.Strength) : Enemy(f.Id, f.Name, 130 + (float)(f.East * _pace), 60, f.Strength);
                        p.Speed = f.Speed;
                    }
                    Hours(1);
                    if (!off) Hours(2);
                    List<string> told = Told();
                    string entry = ratio > 0 ? "raid.avoid-ratio" : hours > 0 ? "raid.avoid-hours" : "raid.pulls-back";
                    if (off) Check(before && End(id) == "fail" && told.Count == 1 && Names(told, "Grishnakh") == 1 && forces.Any(f => told[0].Contains(f.Name)), entry + ": " + what + ": he gives up the raid within the hour, the order ends as fail, and one message names him and " + string.Join(" or ", forces.Select(f => f.Name)) + " (" + Did(id) + "; " + Say(told) + ")");
                    else Check(before && Runs(id) && Last(id).Verb == "raid" && told.Count == 0, entry + ": " + what + ": he rides on to Bree (" + Did(id) + "; " + Say(told) + ")");
                }

                // from the first hour on
                Fresh(130, 60);
                Enemy("one", "Halbarad", 134, 60, 3000);
                int at = Order("raid", "village_men");
                Hours(1);
                List<string> said = Told();
                Check(End(at) == "fail" && Once(said, "Grishnakh", "Halbarad"), "raid.pulls-back: Halbarad's 3,000 are beside him when the order comes: he gives it up within the hour (" + Did(at) + "; " + Say(said) + ")");

                // the village's own militia is no force near him
                Fresh(130, 60);
                _militia = 5000;
                To("village_men", -4);
                at = Order("raid", "village_men");
                Hours(3);
                Check(Runs(at) && Last(at).Verb == "raid", "raid.pulls-back: he is before Bree, whose own militia is 5,000 strong: that is no force near him, and he rides on (" + Did(at) + ")");

                // our side by him
                foreach (var (order, x, off, what) in new[] { ("follow", 131f, false, "rides with him"), ("patrol", 900f, true, "patrols days away") })
                {
                    Fresh(130, 60);
                    PartyRow other = Ours("tail", "Radbug", x, 61);
                    Look();
                    int friend = Also(other, order, order == "patrol" ? "castle_orc" : null, order == "follow" ? Me : null);
                    int id = Order("raid", "village_men");
                    Hours(1);
                    Enemy("one", "Halbarad", 130 + (float)(2 * _pace), 60, 1100);
                    Hours(2);
                    Check(Runs(friend) && End(id) == (off ? "fail" : null), "raid.pulls-back: 1,100 come near his 700, and Radbug, 700 too, " + what + ": " + (off ? "he gives up the raid" : "together they are strong enough, and he rides on") + " (" + Did(id) + ")");
                }
            }

            private void RaidBegun()
            {
                foreach (double reach in new[] { 0.0, 6.0 })
                {
                    Fresh(140, 125);
                    MoreVillages();
                    int id = Order("raid", "village_men", null, null, null, ("reach_hours", reach));
                    Hours(1);
                    Raiding("village_men", true);
                    Hours(1);
                    int moves = _moves.Count;
                    PartyRow host = Army("one", "Halbarad", _me.X + 3, _me.Y, 6000);
                    Hours(5);
                    List<string> told = Told();
                    Check(Runs(id) && told.Count == 0 && _moves.Skip(moves).All(m => m.Value.Verb == "raid"), "raid.pulls-back: he is raiding Bree when an army of 6,000 comes up: he can't leave the raid, so the order goes on and nobody is told that he pulls back (" + Did(id) + "; " + Say(told) + ")");
                    Raiding("village_men", false);
                    Hours(2);
                    told = Told();
                    if (reach == 0) Check(End(id) == "free", "raid.ends: and when Bree is looted, with that army still there, the order is carried out and ends as free (" + Did(id) + "; " + Say(told) + ")");
                    else Check(End(id) == "fail" && Once(told, "Grishnakh", "Halbarad"), "raid.pulls-back: once Bree is looted that army is near him on his way to the next village: now he gives up, as fail, and the agent is told, once (" + Did(id) + "; " + Say(told) + ")");
                }
                // a raid that another lord of ours has begun there is not his
                Fresh(130, 60);
                PartyRow other = Ours("tail", "Radbug", 160, 110, 50);
                other.Raiding = "village_men";
                other.InBattle = true;
                _village["village_men"] = "BeingRaided";
                int raid = Order("raid", "village_men");
                Hours(1);
                bool before = Runs(raid);
                Enemy("one", "Halbarad", 130 + (float)(2 * _pace), 60, 5000);
                Hours(1);
                Check(before && End(raid) == "fail", "raid.pulls-back: Radbug is raiding Bree already while he is still on his way there: his own raid hasn't begun, so 5,000 near him make him give up (" + Did(raid) + ")");
            }

            // ---------- follow, leave ----------

            private void Follow()
            {
                Fresh();
                PartyRow led = Ours("shag", "Shagrat", 120, 120, 2000);
                int id = Order("follow", null, led.Id, null, Next);
                int hour = 0;
                Hours(24 * 10, () => { hour++; led.X = 120 + 30 * (float)Math.Sin(hour / 20.0); _me.X = led.X; _me.Y = led.Y + 1; });
                List<string> told = Told();
                Check(Runs(id) && Of(id).Any() && Of(id).All(m => m.Verb == "follow" && m.Party == led.Id), "follow.escorts: he rides with Shagrat, and does so ten days later, though he carries a next order (" + Did(id) + ")");
                Check(told.Count == 0, "follow.escorts: and nobody is told anything of it (" + Say(told) + ")");
                _parties.Remove(led);
                Hours(2);
                told = Told();
                Check(End(id) == "fail" && Once(told, "Grishnakh", "Shagrat"), "orders.target-gone: follow: Shagrat is beaten, captured or dead: the order ends as fail and the agent is told, once (" + Did(id) + "; " + Say(told) + ")");
            }

            private void Leave()
            {
                foreach (var (place, name) in new[] { ("castle_orc", "Orc Castle"), ("village_orc", "Orc Village"), ("castle_dg", "Dark Keep") })
                {
                    Fresh();
                    To(place, 0, true);
                    int id = Order("leave", null, null, null, Next);
                    Hours(2);
                    bool leaves = Runs(id) && Of(id).Any() && Of(id).All(m => m.Verb == "leave");
                    To(place, 1);
                    Hours(1);
                    List<string> told = Told();
                    Check(leaves, "leave.steps-out: he is inside " + name + ": he is told to leave it, and not to stand while he is still inside (" + Did(id) + ")");
                    Check(leaves && End(id) == "hold" && Of(id).All(m => m.Verb == "leave" || m.Verb == "hold"), "leave.steps-out: once he is outside he stands there, and a next order starts: the order ends as hold (" + Did(id) + ")");
                    Check(told.Count == 0, "leave.steps-out: and nobody is told that he has stepped out (" + Say(told) + ")");
                }
                Fresh();
                int open = Order("leave");
                Hours(2);
                Check(End(open) == "hold" && Of(open).All(m => m.Verb == "leave" || m.Verb == "hold"), "leave.steps-out: he is in no place at all: he stands where he is (" + Did(open) + ")");
            }

            // ---------- gather ----------

            /// <summary>Grishnakh's army as the hour's picture shows it: led by him, with the lords called into it, who have joined or are still coming.</summary>
            private void Lead(params PartyRow[] called)
            {
                _me.ArmyLeader = Me;
                foreach (PartyRow p in called) p.ArmyLeader = Me;
                Count();
            }

            private void Count()
            {
                List<PartyRow> with = _parties.Where(p => p.ArmyLeader == Me && (p.Attached || p.Id == Me)).ToList();
                _me.ArmyParties = with.Count;
                _me.ArmyMen = with.Sum(p => p.Men);
                _me.ArmyStrength = with.Sum(p => p.Strength);
            }

            private void Joins(PartyRow p) { p.ArmyLeader = Me; p.Attached = true; p.X = _me.X; p.Y = _me.Y; Count(); }

            private static readonly JObject Siege = JObject.Parse("{\"do\":\"besiege\",\"at\":\"castle_men\",\"storm_ratio\":1.7,\"then\":{\"do\":\"patrol\",\"at\":\"village_orc\"}}");

            private void GatherForms()
            {
                foreach (var (place, village) in new[] { ("castle_orc", false), ("village_orc", true), ("castle_dg", false) })
                {
                    Fresh(120, 150);
                    PartyRow a = Ours("a", "Shagrat", 150, 120), b = Ours("b", "Radbug", 90, 90);
                    Lead(a, b);
                    int id = Order("gather", place, null, new[] { a.Id, b.Id }, Siege);
                    Hours(4);
                    bool rides = Runs(id) && Of(id).Any() && Of(id).All(m => m.Place == place);
                    To(place, village ? 0.5f : 1);
                    Hours(6);
                    bool waits = Runs(id) && Of(id).All(m => m.Place == place || m.Verb == "hold");
                    Joins(a);
                    Hours(10);
                    bool still = Runs(id);
                    Told();
                    Joins(b);
                    Hours(1);
                    List<string> told = Told();
                    Check(rides && waits && still, "gather.forms: the leader rides to the meeting place, " + Picture().SettlementById[place].Name + ", and waits there while Radbug is still coming (" + (rides ? "" : "he didn't ride there; ") + (waits ? "" : "he left it; ") + Did(id) + ")");
                    Check(still && End(id) == "hold" && told.Count == 1, "gather.ready: with the last lord there the army has gathered: the order ends as hold, so that the next one starts, and the agent is told, once (" + (still ? "" : "over too early; ") + Did(id) + "; " + Say(told) + ")");
                }

                // a lord who marches first counts as coming, one who can't come doesn't
                Fresh(101, 100);
                PartyRow near = Ours("a", "Shagrat", 105, 100), far = Ours("b", "Radbug", 300, 300), busy = Ours("c", "Gorbag", 170, 101);
                busy.Besieging = "castle_men";
                Lead(near);
                int gather = Order("gather", "castle_orc", null, new[] { near.Id, far.Id, busy.Id }, Siege);
                int joins = Also(far, "join", null, Me);
                Joins(near);
                Hours(20);
                bool on = Runs(gather);
                Runner.Ended(joins, "joined the army");
                Joins(far);
                Hours(1);
                Check(on && End(gather) == "hold", "gather.far: Radbug is too far away to be called and marches to join first: the leader waits for him too, and once he has joined the army has gathered, without Gorbag, who can't come (" + (on ? "" : "over before he came; ") + Did(gather) + ")");
            }

            private void GatherNext()
            {
                // what the next order is, in full (an enemy lord by his name, or by the id the agent wrote)
                foreach (var (next, words, numbers, what) in new[]
                {
                    (Siege, new[] { "besiege", "Fornost", "patrol", "Orc Village" }, new[] { 1.7 }, "besiege Fornost with storm_ratio 1.7, then patrol round Orc Village"),
                    (JObject.Parse("{\"do\":\"hunt\",\"target\":\"lord_one\",\"settings\":{\"lose_hours\":17,\"bigger_ratio\":0.9}}"), new[] { "hunt", "Halbarad|lord_one" }, new[] { 17, 0.9 }, "hunt Halbarad with lose_hours 17 and bigger_ratio 0.9"),
                    (JObject.Parse("{\"do\":\"defend\",\"at\":\"castle_two\"}"), new[] { "defend", "Orc Keep" }, new double[0], "defend Orc Keep")
                })
                foreach (bool late in new[] { false, true })
                {
                    Fresh(101, 100);
                    Enemy("one", "Halbarad", 400, 400);
                    PartyRow a = Ours("a", "Shagrat", 105, 100), b = Ours("b", "Radbug", 300, 300);
                    Lead(a, b);
                    int id = late ? Order("gather", "castle_orc", null, new[] { a.Id, b.Id }, next, ("wait_hours", 8)) : Order("gather", "castle_orc", null, new[] { a.Id, b.Id }, next);
                    Joins(a);
                    Hours(5);
                    Told();
                    if (!late) Joins(b);
                    Hours(late ? 5 : 1);
                    List<string> told = Told();
                    string all = string.Join(" / ", told);
                    Check(End(id) == "hold" && told.Count == 1 && words.All(w => w.Split('|').Any(x => all.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0)) && numbers.All(n => Has(all, n, 0.001)), "gather.ready: " + (late ? "the time is up and Radbug hasn't come" : "all have come")
                          + ": the agent is told that the army has gathered and which order it now carries out, in full: " + what + " (" + Did(id) + "; " + Say(told) + ")");
                }

                // no next order: reminded in the first hour, and the army stands ready when it has gathered
                int[] first = new int[2];
                foreach (bool next in new[] { true, false })
                {
                    Fresh(101, 100);
                    PartyRow a = Ours("a", "Shagrat", 105, 100), b = Ours("b", "Radbug", 300, 300);
                    Lead(a, b);
                    int id = Order("gather", "castle_orc", null, new[] { a.Id, b.Id }, next ? Siege : null);
                    Joins(a);
                    Hours(1);
                    List<string> told = Told();
                    first[next ? 0 : 1] = told.Count;
                    if (next) continue;
                    Hours(20);
                    int more = Told().Count;
                    Check(first[1] == first[0] + 1 && Names(told, "Grishnakh") >= 1 && more == 0 && Runs(id), "gather.next: the order doesn't say what the army does once it has gathered: the agent is reminded in the first hour, once, by a message that it doesn't get when the order says so (" + first[1] + " messages against " + first[0] + "; " + more + " later; " + Say(told) + ")");
                    Joins(b);
                    Hours(1);
                    told = Told();
                    Check(End(id) == "hold" && Once(told, "Grishnakh"), "gather.next: and when it has gathered the army stands ready: the order ends as hold, and one message tells the agent (" + Did(id) + "; " + Say(told) + ")");
                }
            }

            private void GatherTime()
            {
                foreach (var (set, came) in new[] { (0, 1), (10, 1), (0, 0), (10, 0) })
                {
                    int hours = set == 0 ? 48 : set;
                    Fresh(110, 120);
                    PartyRow a = Ours("a", "Shagrat", 300, 310), b = Ours("b", "Radbug", 300, 300);
                    Lead(a, b);
                    int id = set == 0 ? Order("gather", "castle_orc", null, new[] { a.Id, b.Id }, Siege) : Order("gather", "castle_orc", null, new[] { a.Id, b.Id }, Siege, ("wait_hours", set));
                    if (came > 0) Joins(a);
                    Hours(5);
                    To("castle_orc", 1);   // the hours run from the order, not from when he gets there
                    Hours(hours - 6);
                    bool waits = Runs(id);
                    Told();
                    Hours(2);
                    List<string> told = Told();
                    Check(waits && End(id) == "hold" && Once(told, "Grishnakh", "Fornost"), "gather.wait-hours: " + (came > 0 ? "Radbug never comes" : "nobody comes") + ": after " + (hours - 1) + " hours he still waits, after " + hours + " " + (came > 0 ? "the army goes on with those who came" : "he goes on alone")
                          + ": the order ends as hold, and the agent is told, with the next order, once (" + (waits ? "" : "over too early; ") + Did(id) + "; " + Say(told) + ")");
                }
            }

            private void GatherBreaks()
            {
                foreach (int after in new[] { 2, 30 })
                {
                    Fresh(101, 100);
                    PartyRow a = Ours("a", "Shagrat", 105, 100), b = Ours("b", "Radbug", 300, 300);
                    Lead(a, b);
                    int id = Order("gather", "castle_orc", null, new[] { a.Id, b.Id }, Siege);
                    Joins(a);
                    Hours(after);
                    bool before = Runs(id);
                    Told();
                    foreach (PartyRow p in new[] { _me, a, b }) { p.ArmyLeader = null; p.Attached = false; p.ArmyMen = p.ArmyParties = 0; p.ArmyStrength = 0; }
                    Hours(2);
                    List<string> told = Told();
                    Check(before && End(id) == "fail" && Once(told, "Grishnakh"), "gather.breaks-up: the army breaks up " + after + " hours after it was called, before all have come: the order ends as fail and the agent is told, once (" + (before ? "" : "over before; ") + Did(id) + "; " + Say(told) + ")");
                }
                // the picture of the hour in which the army is called doesn't show it yet
                Fresh(101, 100);
                PartyRow c = Ours("a", "Shagrat", 105, 100), d = Ours("b", "Radbug", 300, 300);
                int early = Order("gather", "castle_orc", null, new[] { c.Id, d.Id }, Siege);
                bool first = Runs(early);
                Lead(c, d);
                Hours(5);
                Check(first && Runs(early), "gather.breaks-up: the order is given before the hour's picture shows the new army: that is no army broken up, and the leader waits (" + (first ? "" : "over at the first look; ") + Did(early) + ")");
            }

            private void GatherPlace()
            {
                foreach (var (how, inside) in new[] { ("falls to the enemy", false), ("is besieged", false), ("is besieged", true), ("is no longer an ally's", false) })
                {
                    string place = how == "is no longer an ally's" ? "castle_dg" : "castle_orc", name = place == "castle_dg" ? "Dark Keep" : "Orc Castle";
                    Fresh(120, 130);
                    PartyRow a = Ours("a", "Shagrat", 300, 310), b = Ours("b", "Radbug", 300, 300);
                    Lead(a, b);
                    int id = Order("gather", place, null, new[] { a.Id, b.Id }, Siege);
                    Hours(3);
                    if (inside) { To(place, 0, true); Hours(1); }
                    bool before = Runs(id);
                    Told();
                    if (how == "falls to the enemy") _holder[place] = "player_k"; else if (how == "is besieged") Camp(place); else _allied = false;
                    Hours(2);
                    List<string> told = Told();
                    if (inside) Check(before && Runs(id), "orders.place-lost: gather: Orc Castle is besieged while the leader is inside it: the order goes on (" + Did(id) + "; " + Say(told) + ")");
                    else Check(before && End(id) == "fail" && Once(told, name), "orders.place-lost: gather: the meeting place, " + name + ", " + how + " while the leader is outside it: the order ends as fail and the agent is told, once (" + Did(id) + "; " + Say(told) + ")");
                }
            }

            // ---------- recruit ----------

            private void Recruit()
            {
                foreach (var (place, set) in new[] { ("castle_orc", 0), ("village_orc", 2), ("town_dg", 0) })
                {
                    int days = set == 0 ? 10 : set;
                    Fresh();
                    int id = set == 0 ? Order("recruit", place) : Order("recruit", place, null, null, null, ("max_days", set));
                    bool sent = Of(id).Any() && Of(id).All(m => (m.Verb == "tour" || m.Verb == "recruit") && m.Place == place);
                    Hours(20);   // the days run from the order, not from when he gets there
                    To(place, place == "village_orc" ? 0.4f : 0, place != "village_orc");
                    Hours(24 * days - 21);
                    bool on = Runs(id);
                    Told();
                    Hours(2);
                    List<string> told = Told();
                    Check(sent, "recruit.fills: he is sent recruiting from " + Picture().SettlementById[place].Name + " onward (" + Did(id) + ")");
                    Check(on && End(id) == "free" && Once(told, "Grishnakh") && Regex.IsMatch(told[0], "day|hour|time|long", RegexOptions.IgnoreCase), "recruit.max-days: " + (set == 0 ? "" : "with max_days " + set + ", ") + "an hour short of " + days + " days after the order he still recruits; after " + days
                          + " it ends as free, and the agent is told that it was the time, once (" + (on ? "" : "over too early; ") + Did(id) + "; " + Say(told) + ")");
                }
                foreach (string how in new[] { "falls to the enemy", "is besieged" })
                {
                    Fresh();
                    int id = Order("recruit", "castle_orc");
                    Hours(3);
                    if (how == "is besieged") Camp("castle_orc"); else _holder["castle_orc"] = "player_k";
                    Hours(6);
                    Check(Runs(id), "recruit.where: Orc Castle, his first place, " + how + " before he gets there: he recruits elsewhere, so the order goes on (" + Did(id) + ")");
                }
            }

            // ---------- garrison ----------

            /// <summary>A siege camp of two enemy lords at a place, 1,013 together unless told otherwise; Elladan leads it.</summary>
            private void Camp(string place, float strength = 1013, string id = "sieger", string name = "Elladan")
            {
                SettlementRow h = Picture().SettlementById[place];
                foreach (var (who, called, share) in new[] { (id, name, strength - 393), (id + "2", "Elrohir", 393f) })
                {
                    PartyRow p = _parties.FirstOrDefault(x => x.Id == "p_" + who) ?? Enemy(who, called, h.X + 1, h.Y + 2);
                    p.X = h.X + 1;
                    p.Y = h.Y + 2;
                    p.Strength = share;
                    p.Doing = "BesiegeSettlement";
                    p.TargetSettlement = p.Besieging = place;
                }
                _besieger[place] = "p_" + id;
            }

            private void Lifted(string place)
            {
                _besieger.Remove(place);
                _parties.RemoveAll(p => p.Besieging == place);
            }

            private static PartyRow Marches(PartyRow p, string place) { p.Doing = "BesiegeSettlement"; p.TargetSettlement = place; return p; }

            private bool StaysIn(int id, string place) => Of(id).Any() && Of(id).All(m => m.Place == place && (m.Verb == "enter" || m.Verb == "goto" || m.Verb == "recruit"));

            private void GarrisonGoesIn()
            {
                foreach (var (place, name) in new[] { ("castle_orc", "Orc Castle"), ("castle_dg", "Dark Keep"), ("town_dg", "Dark Town") })
                {
                    Fresh();
                    int id = Order("garrison", place, null, null, Next);
                    Hours(3);
                    bool rides = Runs(id) && StaysIn(id, place);
                    To(place, 0, true);
                    Hours(24 * 3);
                    List<string> told = Told();
                    Check(rides && Runs(id) && StaysIn(id, place), "garrison.goes-in: he rides into " + name + " and is there three days later, though he carries a next order; no other place is named to him, for recruits either (" + Did(id) + ")");
                    Check(told.Count == 0, "garrison.goes-in: and nobody is told that he has arrived (" + Say(told) + ")");
                }
            }

            private void GarrisonLeaves()
            {
                foreach (bool inside in new[] { true, false })
                foreach (var (garrison, enemy, heads, leaves, what) in new[]
                {
                    (600f, 9000f, "castle_orc", true, "9,000 march on Orc Castle, which wouldn't hold"),
                    (600f, 1500f, "castle_orc", false, "1,500 march on Orc Castle, which would hold"),
                    (100f, 1200f, "castle_orc", false, "1,200 march on Orc Castle, which would hold with him and not without him"),
                    (600f, 9000f, "castle_two", false, "9,000 are near Orc Castle, which wouldn't hold, but march on Orc Keep"),
                    (600f, 9000f, null, false, "9,000 stand near Orc Castle, which wouldn't hold, and march nowhere")
                })
                {
                    Fresh(100, 112);
                    _garrison["castle_orc"] = garrison;
                    if (inside) To("castle_orc", 0, true);
                    int id = Order("garrison", "castle_orc", null, null, Next);
                    Hours(2);
                    bool before = Runs(id);
                    int soon = Told().Count;
                    PartyRow foe = Army("one", "Halbarad", 116, 100, enemy);
                    if (heads != null) Marches(foe, heads);
                    Hours(leaves ? 4 : 10);
                    List<string> told = Told();
                    string where = inside ? "he is inside" : "he is still on his way";
                    if (leaves) Check(before && soon == 0 && End(id) == "fail" && Once(told, "Grishnakh", "Orc Castle"), "garrison.stays: " + what + ", and " + where + ": he gives it up before the siege begins, the order ends as fail, and one message names him and Orc Castle (" + Did(id) + "; " + Say(told) + ")");
                    else Check(before && Runs(id) && StaysIn(id, "castle_orc") && told.Count == 0, "garrison.stays: " + what + ", and " + where + ": he " + (inside ? "stays" : "rides on") + " (" + Did(id) + "; " + Say(told) + ")");
                }

                // one hour's heading for it is no march on it
                Fresh();
                To("castle_orc", 0, true);
                int one = Order("garrison", "castle_orc");
                PartyRow host = Marches(Army("one", "Halbarad", 116, 100, 9000), "castle_orc");
                Hours(1);
                Heads(host, null);
                Hours(8);
                Check(Runs(one), "garrison.stays: 9,000 head for Orc Castle for a single hour and then stop: that is no march on it, and he stays (" + Did(one) + ")");

                // nowhere else to go
                Fresh();
                To("castle_orc", 0, true);
                _holder["castle_two"] = _holder["town_orc"] = _holder["village_orc"] = "player_k";
                int last = Order("garrison", "castle_orc");
                Hours(1);
                Marches(Army("one", "Halbarad", 116, 100, 9000), "castle_orc");
                Hours(4);
                List<string> said = Told();
                Check(End(last) == "fail" && Once(said, "Orc Castle"), "garrison.stays: 9,000 march on Orc Castle, the last holding we have: the order ends as fail all the same, and the agent is told, once (" + Did(last) + "; " + Say(said) + ")");

                // a siege that nobody saw coming
                Fresh();
                To("castle_orc", 0, true);
                int shut = Order("garrison", "castle_orc");
                Hours(2);
                Camp("castle_orc", 9000);
                Hours(24);
                Check(Runs(shut) && StaysIn(shut, "castle_orc"), "garrison.stays: 9,000 besiege Orc Castle before anyone saw them come: he can only leave before a siege begins, so he stays (" + Did(shut) + ")");
            }

            /// <summary>Who marches on the place counts, however strong another is who stands near it or rides elsewhere.</summary>
            private void GarrisonWhoComes()
            {
                foreach (int stay in new[] { 0, 1 })
                foreach (var (heads, comes, army, what) in new[]
                {
                    ((string)null, false, false, "an army of 30,000 stands near Orc Castle and marches nowhere"),
                    ("castle_two", false, false, "an army of 30,000 is near Orc Castle and marches on Orc Keep"),
                    (null, true, false, "an army of 30,000 stands near Orc Castle, and Theoden, a lord of 9,000, marches on it"),
                    ("castle_two", true, true, "an army of 30,000 is near Orc Castle on its way to Orc Keep, and Theoden's army of 9,000 marches on Orc Castle")
                })
                {
                    Fresh();
                    To("castle_orc", 0, true);
                    int id = Order("garrison", "castle_orc", null, null, null, ("stay_inside", stay));
                    Hours(1);
                    PartyRow big = Army("one", "Halbarad", 112, 108, 30000);
                    if (heads != null) Marches(big, heads);
                    Hours(4);
                    bool before = Runs(id) && Told().Count == 0;
                    if (comes) Marches(army ? Army("two", "Theoden", 116, 100, 9000) : Enemy("two", "Theoden", 116, 100, 9000), "castle_orc");
                    Hours(comes && stay == 0 ? 4 : 10);
                    List<string> told = Told();
                    if (!comes) Check(before && Runs(id) && StaysIn(id, "castle_orc") && told.Count == 0, (stay == 0 ? "garrison.stays: " : "garrison.no-matter-what: with stay_inside 1, ") + what + ": nobody marches on Orc Castle, so he stays and nobody is told anything (" + Did(id) + "; " + Say(told) + ")");
                    else if (stay == 0) Check(before && End(id) == "fail" && Once(told, "Grishnakh", "Orc Castle"), "garrison.stays: " + what + ", which wouldn't hold against him: he gives it up, as fail, and the agent is told, once (" + (before ? "" : "over or told before he came; ") + Did(id) + "; " + Say(told) + ")");
                    else Check(before && Runs(id) && StaysIn(id, "castle_orc") && Once(told, "Orc Castle"), "garrison.no-matter-what: with stay_inside 1, " + what + ": he stays, and the agent is told that it wouldn't hold, once (" + (before ? "" : "over or told before he came; ") + Did(id) + "; " + Say(told) + ")");
                }
            }

            /// <summary>
            /// "Wouldn't hold" is asked against the enemy who marches on the place, with those who march in his army, and not against others near it. Orc Castle has a garrison of 100 here: with
            /// Grishnakh inside it would hold against 1,500, and not against 4,500.
            /// </summary>
            private void GarrisonAgainstWhom()
            {
                foreach (int stay in new[] { 0, 1 })
                foreach (string big in new[] { "stands near it", "is near it and marches on Orc Keep", null })
                {
                    Fresh();
                    _garrison["castle_orc"] = 100;
                    To("castle_orc", 0, true);
                    int id = Order("garrison", "castle_orc", null, null, null, ("stay_inside", stay));
                    Hours(1);
                    if (big != null)
                    {
                        PartyRow host = Army("one", "Halbarad", 112, 108, 30000);
                        if (big != "stands near it") Marches(host, "castle_two");
                        Marches(Enemy("two", "Theoden", 116, 100, 1500), "castle_orc");
                    }
                    else
                    {
                        PartyRow head = Marches(Army("two", "Theoden", 116, 100, 4500), "castle_orc");   // his own party is a third of it
                        foreach (var (who, name) in new[] { ("two_a", "Eomer"), ("two_b", "Erkenbrand") })
                        {
                            PartyRow rides = Enemy(who, name, 116, 100, 1500);
                            rides.ArmyLeader = head.Id;
                            rides.Attached = true;
                        }
                    }
                    Hours(big == null && stay == 0 ? 4 : 10);
                    List<string> told = Told();
                    string entry = stay == 0 ? "garrison.stays: " : "garrison.no-matter-what: with stay_inside 1, ";
                    if (big != null) Check(Runs(id) && StaysIn(id, "castle_orc") && told.Count == 0, entry + "Theoden marches on Orc Castle with 1,500, whom it would hold against, and an army of 30,000 " + big + ": that army doesn't count, so he stays and nobody is told that it wouldn't hold (" + Did(id) + "; " + Say(told) + ")");
                    else if (stay == 0) Check(End(id) == "fail" && Once(told, "Grishnakh", "Orc Castle"), entry + "Theoden marches on Orc Castle with an army of 4,500, 1,500 of them his own: it would hold against him alone, but not against his army, so he gives it up, as fail, and the agent is told, once (" + Did(id) + "; " + Say(told) + ")");
                    else Check(Runs(id) && StaysIn(id, "castle_orc") && Once(told, "Orc Castle"), entry + "Theoden marches on Orc Castle with an army of 4,500, 1,500 of them his own: he stays, and the agent is told that it wouldn't hold, once (" + Did(id) + "; " + Say(told) + ")");
                }
            }

            /// <summary>An ally's castle whose defenders nobody of ours can see is never called weak; one we can see into is judged like our own.</summary>
            private void GarrisonUnseen()
            {
                foreach (bool seen in new[] { false, true })
                foreach (int stay in new[] { 0, 1 })
                {
                    Fresh(60, 144);
                    if (seen) _lookedInto.Add("castle_dg");
                    int id = Order("garrison", "castle_dg", null, null, null, ("stay_inside", stay));
                    Hours(1, Stir);
                    Marches(Army("one", "Halbarad", 76, 160, 9000), "castle_dg");
                    Hours(seen && stay == 0 ? 4 : 10, Stir);
                    List<string> told = Told();
                    string what = "9,000 march on Dark Keep, an ally's castle, while he is on his way there, and ";
                    if (!seen) Check(Runs(id) && StaysIn(id, "castle_dg") && told.Count == 0, "contract, a place whose defenders we can't see: garrison" + (stay == 1 ? " with stay_inside 1" : "") + ": " + what + "nobody of ours sees its defenders: it is never called weak, so he rides on and nobody is told that it wouldn't hold (" + Did(id) + "; " + Say(told) + ")");
                    else if (stay == 0) Check(End(id) == "fail" && Once(told, "Grishnakh", "Dark Keep"), "garrison.stays: " + what + "a lord of ours sees its defenders, who wouldn't hold it: he gives it up, as fail, and the agent is told, once (" + Did(id) + "; " + Say(told) + ")");
                    else Check(Runs(id) && StaysIn(id, "castle_dg") && Once(told, "Dark Keep"), "garrison.no-matter-what: with stay_inside 1, " + what + "a lord of ours sees its defenders, who wouldn't hold it: he rides on, and the agent is told that, once (" + Did(id) + "; " + Say(told) + ")");
                }
            }

            private void GarrisonNoMatterWhat()
            {
                // an enemy marches on a place that wouldn't hold, then besieges it
                foreach (bool inside in new[] { true, false })
                {
                    Fresh(100, 116);
                    if (inside) To("castle_orc", 0, true);
                    int id = Order("garrison", "castle_orc", null, null, null, ("stay_inside", 1));
                    Hours(2);
                    Told();
                    Marches(Enemy("sieger", "Elladan", 116, 100, 9000), "castle_orc");
                    Hours(4);
                    List<string> told = Told();
                    Hours(16, () => { if (!inside) Stir(); });
                    int more = Told().Count;
                    Check(Runs(id) && StaysIn(id, "castle_orc"), "garrison.no-matter-what: with stay_inside 1, 9,000 march for 20 hours on Orc Castle, which wouldn't hold: he " + (inside ? "stays inside" : "rides on into it") + " (" + Did(id) + ")");
                    Check(Once(told, "Orc Castle") && more == 0, "garrison.no-matter-what: and the agent is told that it wouldn't hold, once for that enemy (" + Say(told) + "; " + more + " later)");
                    if (!inside) continue;
                    Camp("castle_orc", 9000);
                    Hours(24);
                    told = Told();
                    Check(Runs(id) && StaysIn(id, "castle_orc"), "garrison.no-matter-what: the siege begins, one he would lose: he stays (" + Did(id) + ")");
                    Check(Once(told, "Elladan"), "garrison.no-matter-what: when that same enemy's siege begins, the agent is told of the siege and not again that the place wouldn't hold (" + Say(told) + ")");
                    // another enemy, days later
                    Lifted("castle_orc");
                    Hours(48);
                    Told();
                    Marches(Enemy("two", "Theoden", 116, 100, 9000), "castle_orc");
                    Hours(8);
                    told = Told();
                    Check(Runs(id) && Once(told, "Orc Castle"), "garrison.no-matter-what: two days after that siege Theoden marches on it with 9,000: the agent is told again, once (" + Say(told) + ")");
                }
                // it would hold: nothing to tell
                Fresh();
                To("castle_orc", 0, true);
                int calm = Order("garrison", "castle_orc", null, null, null, ("stay_inside", 1));
                Hours(1);
                Marches(Enemy("one", "Halbarad", 116, 100, 1500), "castle_orc");
                Hours(12);
                List<string> none = Told();
                Check(Runs(calm) && none.Count == 0, "garrison.no-matter-what: with stay_inside 1, 1,500 march on Orc Castle, which would hold: nobody is told that it wouldn't (" + Say(none) + ")");

                // a siege that nobody saw coming: the word of a place that wouldn't hold comes with it, and only then
                string Siege(float strength, int stay)
                {
                    Fresh();
                    To("castle_orc", 0, true);
                    Order("garrison", "castle_orc", null, null, null, ("stay_inside", stay));
                    Hours(2);
                    Told();
                    Camp("castle_orc", strength);
                    Hours(6);
                    return string.Join(" / ", Told());
                }
                string plain = Siege(9000, 0), stays = Siege(9000, 1), holds = Siege(1013, 0), both = Siege(1013, 1);
                Check(plain != stays && Regex.Replace(holds, @"\d", "") == Regex.Replace(both, @"\d", ""), "garrison.no-matter-what: 9,000 besiege Orc Castle before anyone saw them come: with stay_inside 1 the agent is also told that it wouldn't hold, and not when 1,013 besiege it, whom it would hold against (stay_inside 1: "
                      + stays + "; stay_inside 0: " + plain + "; 1,013, stay_inside 1: " + both + ")");

                // food runs low in a siege (of a town: from a castle, what holds under any order may still send him to a market)
                Fresh();
                To("town_orc", 0, true);
                int siege = Order("garrison", "town_orc", null, null, null, ("stay_inside", 1));
                Hours(2);
                Camp("town_orc");
                Hours(4);
                _me.FoodDays = 12;
                Hours(4);
                Told();
                Hours(10);
                int before = Told().Count;
                _me.FoodDays = 1;
                Hours(2);
                List<string> low = Told();
                Hours(20);
                int again = Told().Count;
                _me.FoodDays = 15;
                Hours(6);
                int fed = Told().Count;
                _me.FoodDays = 1;
                Hours(2);
                List<string> second = Told();
                Check(before == 0 && Once(low, "Grishnakh") && again == 0, "garrison.no-matter-what: with stay_inside 1, his food falls from 12 days to 1 during a siege: the agent is told, once (" + before + " before; " + Say(low) + "; " + again + " later)");
                Check(fed == 0 && Once(second, "Grishnakh"), "garrison.no-matter-what: he has food for 15 days again, and later for 1: the agent is told again (" + fed + " when fed; " + Say(second) + ")");
                Check(Runs(siege) && StaysIn(siege, "town_orc"), "garrison.no-matter-what: and low food doesn't take him out (" + Did(siege) + ")");

                // on his way there the siege begins
                Fresh(100, 116);
                int way = Order("garrison", "castle_orc", null, null, null, ("stay_inside", 1));
                Hours(1);
                Camp("castle_orc", 9000);
                Hours(2);
                Check(End(way) == "fail", "orders.place-lost: garrison: with stay_inside 1 too, a siege that begins while he is outside ends the order as fail (" + Did(way) + ")");
            }

            private void GarrisonSiege()
            {
                Fresh();
                To("castle_orc", 0, true);
                int id = Order("garrison", "castle_orc");
                Hours(3);
                int quiet = Told().Count;
                Camp("castle_orc");
                Hours(1);
                List<string> begun = Told();
                Hours(40);
                int more = Told().Count;
                Check(quiet == 0 && Once(begun, "Orc Castle", "Elladan") && Has(begun[0], 1013) && more == 0, "garrison.tells-siege: Elladan and Elrohir besiege Orc Castle, 1,013 together: the agent is told within the hour by whom and how strong, once (" + Say(begun) + "; " + more + " later)");
                Lifted("castle_orc");
                Hours(1);
                List<string> over = Told();
                Hours(20);
                Check(Once(over, "Orc Castle") && Told().Count == 0 && Runs(id) && StaysIn(id, "castle_orc"), "garrison.tells-siege: the siege is over: the agent is told, once, and the order goes on (" + Say(over) + "; " + Did(id) + ")");
                Camp("castle_orc", 1500, "sieger3", "Imrahil");
                Hours(2);
                begun = Told();
                Check(Once(begun, "Imrahil") && Has(begun[0], 1500), "garrison.tells-siege: another siege, by Imrahil with 1,500: told of as the first was (" + Say(begun) + ")");

                // one under way when he gets the order, inside
                Fresh();
                To("castle_orc", 0, true);
                Camp("castle_orc");
                Look();
                id = Order("garrison", "castle_orc");
                Hours(1);
                begun = Told();
                Check(Runs(id) && Once(begun, "Orc Castle", "Elladan") && Has(begun[0], 1013), "garrison.tells-siege: he is inside when the order comes, and the siege is already under way: the agent is told of it at once, by whom and how strong (" + Say(begun) + "; " + Did(id) + ")");
            }

            private void GarrisonIdle()
            {
                foreach (int set in new[] { -1, 1, 0 })
                {
                    int days = set < 0 ? 4 : set;
                    Fresh();
                    int id = set < 0 ? Order("garrison", "castle_orc") : Order("garrison", "castle_orc", null, null, null, ("idle_days", set));
                    Hours(20, Stir);
                    To("castle_orc", 0, true);
                    if (days == 0)
                    {
                        Hours(24 * 12);
                        List<string> silent = Told();
                        Check(Runs(id) && silent.Count == 0, "orders.idle-days: with idle_days 0, twelve days inside are never told (" + Say(silent) + ")");
                        continue;
                    }
                    Hours(24 * days - 3);
                    int early = Told().Count;
                    Hours(6);
                    List<string> first = Told();
                    Hours(24 * days - 8);
                    int between = Told().Count;
                    Hours(8);
                    List<string> second = Told();
                    Check(early == 0 && Once(first, "Grishnakh", "Orc Castle") && between == 0 && Once(second, "Grishnakh", "Orc Castle") && Runs(id), "orders.idle: " + (set < 0 ? "" : "with idle_days " + set + ", ") + days + " days inside Orc Castle with no siege and no battle: the agent is told, and again after as many days more; the order goes on ("
                          + early + " too early; " + Say(first) + "; " + between + " between; " + Say(second) + ")");
                }
                // a siege, or a battle of his, begins the count again
                foreach (bool battle in new[] { false, true })
                {
                    Fresh();
                    To("castle_orc", 0, true);
                    int id = Order("garrison", "castle_orc");
                    Hours(24 * 3);
                    if (battle) _me.InBattle = true; else Camp("castle_orc");
                    Hours(3);
                    if (battle) _me.InBattle = false; else Lifted("castle_orc");
                    Hours(2);
                    Told();
                    Hours(24 * 4 - 6);
                    int early = Told().Count;
                    Hours(8);
                    List<string> told = Told();
                    Check(early == 0 && Once(told, "Grishnakh", "Orc Castle") && Runs(id), "orders.idle: " + (battle ? "a battle of his" : "a siege") + " on the fourth day: the four days begin again when it is over (" + early + " too early; " + Say(told) + ")");
                }
            }

            private void GarrisonLost()
            {
                foreach (var (how, inside) in new[] { ("falls to the enemy", true), ("falls in a siege", true), ("is no longer an ally's", true), ("falls to the enemy", false), ("is besieged", false) })
                foreach (int stay in new[] { 0, 1 })
                {
                    if (stay == 1 && how != "falls in a siege") continue;
                    string place = how == "is no longer an ally's" ? "castle_dg" : "castle_orc", name = place == "castle_dg" ? "Dark Keep" : "Orc Castle";
                    Fresh();
                    int id = Order("garrison", place, null, null, null, ("stay_inside", stay));
                    Hours(2);
                    if (inside) { To(place, 0, true); Hours(2); }
                    if (how == "falls in a siege") { Camp(place); Hours(5); }
                    bool before = Runs(id);
                    Told();
                    if (how == "is besieged") Camp(place);
                    else if (how == "is no longer an ally's") _allied = false;
                    else { Lifted(place); _holder[place] = "player_k"; }
                    if (inside) To(place, 1);   // nobody stays inside a place that isn't friendly any more
                    Hours(2);
                    List<string> told = Told();
                    Check(before && End(id) == "fail" && Once(told, name), "orders.place-lost: garrison" + (stay == 1 ? " with stay_inside 1" : "") + ": " + name + " " + how + " while he is " + (inside ? "there" : "still on his way") + ": the order ends as fail, and the agent is told of that alone, once (" + (before ? "" : "over before; ") + Did(id) + "; " + Say(told) + ")");
                }
            }

            // ---------- reserve ----------

            private void ReserveStation()
            {
                foreach (int set in new[] { 0, 12 })
                {
                    Fresh();
                    PartyRow led = Ours("shag", "Shagrat", 130, 130, 1000);
                    int id = set == 0 ? Order("reserve", null, led.Id, null, Next) : Order("reserve", null, led.Id, null, Next, ("keep", set));
                    double first = Far(Last(id), led);
                    _me.X = 130 - (set == 0 ? 3 : set);
                    Hours(2);
                    led.X = 160;
                    led.Y = 150;
                    Hours(1);
                    double then = Far(Last(id), led);
                    bool Kept(double d) => set == 0 ? d <= 6.1 : d >= set - 2.1 && d <= set + 3.1;
                    Check(Runs(id) && Kept(first) && Kept(then), "reserve.station: " + (set == 0 ? "the order says nothing of the distance: he stays close to Shagrat, about 3 from him," : "with keep " + set + " he stays about " + set + " from Shagrat,") + " and goes with him when he moves (" + Math.Round(first, 1) + ", then " + Math.Round(then, 1) + "; " + Did(id) + ")");
                    Enemy("one", "Halbarad", 190, 150);   // some way off, and in no fight
                    bool stays = true;
                    for (int hour = 1; hour <= 24 * 5; hour++)
                    {
                        led.X = 140 + 20 * (float)Math.Sin(hour / 9.0);
                        _me.X = led.X - (set == 0 ? 3 : set);
                        _me.Y = led.Y;
                        Hours(1);
                        stays &= Kept(Far(Last(id), led));
                    }
                    List<string> told = Told();
                    Check(Runs(id) && stays && told.Count == 0, "reserve.station: he does so for five days, hour by hour, though he carries a next order and an enemy is about, and nobody is told anything (" + (stays ? "" : "he left his station; ") + Did(id) + "; " + Say(told) + ")");
                }
                // which side: the enemy's side of Shagrat unless the order says away
                foreach (int away in new[] { 0, 1 })
                {
                    Fresh(146, 130);   // east of Shagrat, between him and the enemy
                    PartyRow led = Ours("shag", "Shagrat", 130, 130, 1000);
                    Enemy("one", "Halbarad", 160, 130);
                    Enemy("two", "Theoden", 75, 130, 5000);   // stronger, but farther off
                    int id = away == 0 ? Order("reserve", null, led.Id, null, null, ("keep", 12)) : Order("reserve", null, led.Id, null, null, ("keep", 12), ("away", 1));
                    Hours(1);
                    Move m = Last(id);
                    bool kept = Math.Abs(Far(m, led) - 12) <= 3.1;
                    Check(Runs(id) && kept && (away == 0 ? m.X > 130 + 6 : m.X < 130 - 6), "reserve.away: the nearest enemy is east of Shagrat, and so is he: " + (away == 0 ? "he stays on that side when the order says nothing of it" : "with away 1 he goes to the west side, away from that enemy") + " (" + Did(id) + ")");
                }
            }

            private void ReserveCant()
            {
                foreach (string why in new[] { "lost", "far", "walls", "unseen" })
                {
                    Fresh(127, 130);
                    PartyRow led = Ours("shag", "Shagrat", 130, 130, 1000);
                    if (why == "walls") { led.X = 100; led.Y = 100; led.InSettlement = "castle_orc"; _me.X = 97; _me.Y = 100; }
                    PartyRow foe = Enemy("one", "Halbarad", led.X + 1, led.Y, why == "lost" ? 9000 : 1100);
                    if (why == "lost") foe.Men = 6000;
                    int id = Order("reserve", null, led.Id);
                    Hours(2);
                    if (why == "far") { _me.X = 127; _me.Y = 420; }
                    Told();
                    int moves = _moves.Count;
                    if (why == "walls") { foe.Besieging = "castle_orc"; _besieger["castle_orc"] = foe.Id; Fighting(foe, led, "siege", "castle_orc"); } else Fighting(foe, led);
                    if (why == "unseen") _hidden.Add(foe.Id);
                    Hours(4);
                    List<string> told = Told();
                    bool station = Last(id).Verb != "engage" && Far(Last(id), led) <= 6.1;
                    Check(Runs(id) && station && !_moves.Skip(moves).Any(m => m.Key == id && m.Value.Verb == "engage"), "reserve.cant: Shagrat is in a fight " + (why == "lost" ? "that our side wouldn't win with him either, 1,700 against 9,000" : why == "far" ? "that he can't reach before it ends" : why == "walls" ? "behind the walls of Orc Castle" : "with an enemy nobody sees")
                          + ": he keeps his station (" + Did(id) + ")");
                    Check(told.Count == 0, "reserve.cant: and nobody is told that he can't help (" + Say(told) + ")");
                }
            }

            /// <summary>Whether he rides to help is not of this unit; that he is back at his station afterwards is.</summary>
            private void ReserveBack()
            {
                foreach (bool other in new[] { false, true })
                {
                    Fresh(127, 130);
                    PartyRow led = Ours("shag", "Shagrat", 130, 130, 1000), friend = other ? Ours("b", "Radbug", 160, 135, 1000) : led;
                    PartyRow foe = Enemy("one", "Halbarad", friend.X + 1, friend.Y, 1100);
                    int id = Order("reserve", null, led.Id);
                    Hours(2);
                    Fighting(foe, friend);
                    Hours(2);
                    _me.X = friend.X + 25;
                    _me.Y = friend.Y + 20;
                    _battles.Clear();
                    friend.InBattle = false;
                    _parties.Remove(foe);
                    Hours(3);
                    Check(Runs(id) && Last(id).Verb != "engage" && Far(Last(id), led) <= 6.1, "reserve.goes-back: " + (other ? "Radbug's" : "Shagrat's") + " fight is over and he is 30 away: he goes back to his station by Shagrat (" + Did(id) + ")");
                }
            }

            private void ReserveGone()
            {
                Fresh();
                PartyRow led = Ours("shag", "Shagrat", 130, 130, 1000);
                int id = Order("reserve", null, led.Id, null, Next);
                Hours(3);
                bool before = Runs(id);
                Told();
                _parties.Remove(led);
                Hours(2);
                List<string> told = Told();
                Check(before && End(id) == "fail" && Once(told, "Grishnakh", "Shagrat"), "orders.target-gone: reserve: Shagrat is beaten, captured or dead: the order ends as fail and the agent is told, once (" + Did(id) + "; " + Say(told) + ")");
            }
        }
    }
}
