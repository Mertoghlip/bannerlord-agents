using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;
using RealmWorld = BannerlordAgents.Tools.World;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The safer options and endings of besiege, relieve and gather (contract safer-orders, Dec 30, 2026): a limit for pulling back, the food for the way home, the question of a relief that waits,
        /// and the end of an army that stands ready. Written from the entries and the contract alone, before anything was built. The orders run on a made-up world through Runner, an hour at a time, as in
        /// OrderBesiege.cs and RelieveOrder.cs. What a message must tell is looked for by its kind, its names and its numbers, never by its wording. What the orders did before these options is held
        /// against what the old code itself did on the same made-up worlds (the packed text at the end of this file).
        /// </summary>
        private static void SaferOptionsTests(string root) => SaferOptionsRun(root, new string[0], null);

        /// <summary>
        /// "SmokeTest --safer-options [words]": these checks alone; with words, only the parts whose name holds one of them. "--safer-options record file" writes what the orders do on the made-up worlds
        /// into that file, packed as it stands at the end of this one: to be run on the code from before these options only.
        /// </summary>
        private static int SaferOptionsAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-safer-options");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return SaferOptionsAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int SaferOptionsAloneRun(string root, string[] words)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.Agent = "shadow";
            Settings.AgentDir = Path.Combine(root, "agent");
            Live.CampaignRunning = true;
            bool record = words.Length > 1 && words[0] == "record";
            SaferOptionsRun(root, record ? new string[0] : words, record ? words[1] : null);
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private static void SaferOptionsRun(string root, string[] only, string record)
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
                Brain.Reset("smoketest-safer", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "safer_orcs"), "live", "all") }, null);
                Runner.Reset();
                var bench = new SaferBench { Only = only };
                if (record != null) bench.Record(record); else bench.Run();
            }
            finally
            {
                Runner.MoveSink = moveSink;
                Runner.ReleaseSink = releaseSink;
                Runner.ThenSink = thenSink;
                Runner.StormSink = stormSink;
                Runner.DrillSink = drillSink;
                Runner.Reset();
                Library.DangerHours.Default = danger;
            }
        }

        /// <summary>
        /// The names these options brought into the code, looked up while the test runs, so that this file is built on the code from before them too: there each is simply missing, and the checks that
        /// need it fail.
        /// </summary>
        private static class SaferNew
        {
            private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase;

            public static object Get(object of, string name)
            {
                if (of == null) return null;
                Type t = of as Type ?? of.GetType();
                object on = of is Type ? null : of;
                if (t.GetField(name, All) is FieldInfo f) return f.GetValue(on);
                return t.GetProperty(name, All) is PropertyInfo p ? p.GetValue(on, null) : null;
            }

            public static bool Set(object of, string name, object value)
            {
                Type t = of.GetType();
                if (t.GetField(name, All) is FieldInfo f) { f.SetValue(of, value); return true; }
                if (t.GetProperty(name, All) is PropertyInfo p) { p.SetValue(of, value, null); return true; }
                return false;
            }

            public static string News(object message) => Get(message, "News") as string;
            public static string Reason(object message) => Get(message, "Reason") as string;
            public static double Number(object of, string name) => Get(of, name) is object v ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : double.NaN;
            public static int Count(object of, string name) => Get(of, name) is ICollection c ? c.Count : -1;

            /// <summary>What a limit for pulling back stands at for a lord (contract Counting: Runner.PullBackOf); null: none counts, or there is no such thing yet.</summary>
            public static object PullBack(string party) => typeof(Runner).GetMethod("PullBackOf", All)?.Invoke(null, new object[] { party });
            public static bool KnowsPullBack => typeof(Runner).GetMethod("PullBackOf", All) != null;

            /// <summary>Grain on its way to a lord (contract grain-gifts: PartyRow.GrainComing, a list of GrainDue); none: null, as for one nobody has sent any. False: the code knows no such thing yet.</summary>
            public static bool Grain(PartyRow p, params (int Amount, double At)[] due)
            {
                Type list = typeof(PartyRow).GetField("GrainComing", All)?.FieldType ?? typeof(PartyRow).GetProperty("GrainComing", All)?.PropertyType;
                if (list == null || !list.IsGenericType) return false;
                if (due.Length == 0) return Set(p, "GrainComing", null);
                var all = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(list.GetGenericArguments()[0]));
                foreach ((int amount, double at) in due)
                {
                    object one = Activator.CreateInstance(list.GetGenericArguments()[0]);
                    if (!Set(one, "Amount", amount) || !Set(one, "ArrivesAt", at)) return false;
                    all.Add(one);
                }
                return Set(p, "GrainComing", all);
            }
        }

        /// <summary>One message of an order's: what it says, its kind and reason (none for every message from before), whom and which place it is about, and its hour.</summary>
        private sealed class SaferWord
        {
            public string Text, News, Reason, Party, Place;
            public double Hours;
        }

        private sealed partial class SaferBench
        {
            private const string Dale = "town_dale", West = "castle_west", Far = "castle_far", Lake = "castle_lake", Orc = "castle_orc", Two = "castle_two", Fornost = "castle_men", Me = "p_me";

            /// <summary>Only the parts whose name holds one of these words; none: all.</summary>
            public string[] Only = new string[0];

            private readonly List<(double Hour, int Id, Move Move)> _moves = new List<(double, int, Move)>();
            private readonly List<(double Hour, int Id, JObject Then)> _thens = new List<(double, int, JObject)>();
            private readonly List<int> _released = new List<int>();
            private readonly List<SaferWord> _words = new List<SaferWord>();   // not yet asked for (Said)
            private readonly List<string> _trace = new List<string>();         // everything since the world began, for a run held against another
            private readonly Dictionary<string, StormRule> _storm = new Dictionary<string, StormRule>();
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly List<BattleRow> _battles = new List<BattleRow>();
            private readonly HashSet<string> _hidden = new HashSet<string>(), _shut = new HashSet<string>();
            private readonly Dictionary<string, string> _holder = new Dictionary<string, string>();
            private readonly Random _rnd = new Random(20261230);
            private Action<Snapshot> _more;
            private SiegeRow _siege;            // our siege of Dale
            private string _camp;               // who leads the enemy's siege camp at Orc Castle (null: no siege there)
            private double _hour = 640000, _from, _fixed = double.NaN, _westX = WestX, _garrison, _garrisonMen, _militia, _orcGarrison, _food = -1;
            private bool _peace, _seen;
            private int _id = 41000, _id0 = 41000, _read, _loadAt = -1, _loads;
            private PartyRow _me;

            // ---------- the world ----------

            // Dale and West Keep lie far from Orc Castle and its neighbours: a siege of Dale and one of Orc Castle know nothing of each other
            private const float DaleX = 400, DaleY = 400, WestX = 365, OrcX = 100, OrcY = 100;

            private static PartyRow Lord(string id, string name, string faction, double strength, double x, double y) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = (int)strength, SizeLimit = 4000, Strength = (float)strength, Speed = 4, FoodDays = 30, FoodItems = 300, FoodEats = 10, Gold = 5000,
                X = (float)x, Y = (float)y, Doing = "Hold", Spottable = true, Morale = 80
            };

            private PartyRow Put(PartyRow p) { _parties.Add(p); _seen = false; return p; }
            private PartyRow Ours(string id, string name, double strength, double x, double y) => Put(Lord(id, name, "orcs", strength, x, y));
            private PartyRow Enemy(string id, string name, double strength, double x = 460, double y = 400) => Put(Lord(id, name, "player_k", strength, x, y));
            private static void Is(PartyRow p, double strength) { p.Strength = (float)strength; p.Men = (int)strength; }
            private static void At(PartyRow p, double x, double y, string inside = null) { p.X = (float)x; p.Y = (float)y; p.InSettlement = inside; }
            private static void Heads(PartyRow p, string to) { p.Doing = to == null ? "Hold" : "DefendSettlement"; p.TargetSettlement = to; }
            private void Hide(PartyRow p) { _hidden.Add(p.Id); p.Spottable = false; }
            /// <summary>His food lasts so many days: what he carries over what his men eat.</summary>
            private static void Food(PartyRow p, int days) { p.FoodDays = days; p.FoodEats = 10; p.FoodItems = days * 10; }

            private static SettlementRow Fort(string id, string name, string kind, string faction, double x, double y, double garrison) => new SettlementRow
            {
                Id = id, Name = name, Kind = kind, Faction = faction, X = (float)x, Y = (float)y, Garrison = (int)garrison, GarrisonStrength = (float)garrison, WallLevel = 1
            };

            private Snapshot Picture()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-safer";
                Add(s, Fort(Dale, "Dale", "town", "player_k", DaleX, DaleY, _garrison));
                s.SettlementById[Dale].Militia = (int)_militia;
                if (_garrisonMen > 0) s.SettlementById[Dale].Garrison = (int)_garrisonMen;
                s.SettlementById[Dale].MilitiaStrength = (float)_militia;
                Add(s, Fort(West, "West Keep", "castle", "orcs", _westX, DaleY, 500));
                Add(s, Fort(Far, "Far Keep", "castle", "orcs", _westX - 25, DaleY, 2000));
                Add(s, Fort(Lake, "Esgaroth", "castle", "player_k", 418, 400, 300));
                s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" }, Allies = { "orcs" } };
                s.FactionNames["dg"] = "Dol Guldur";
                s.Factions["orcs"].Allies.Add("dg");
                s.Factions["player_k"].AtWar.Add("dg");
                SettlementRow orc = s.SettlementById[Orc];
                orc.GarrisonStrength = (float)_orcGarrison;
                if (_food >= 0) { orc.Food = (float)_food; orc.FoodPerDay = 20; orc.FoodCap = 1000; }
                if (_camp != null) { orc.BesiegedBy = "player_k"; orc.Besieger = _camp; }
                foreach (string h in _shut) s.SettlementById[h].BesiegedBy = "player_k";
                if (_siege != null)
                {
                    s.SettlementById[Dale].Besieger = _siege.Besieger;
                    s.SettlementById[Dale].BesiegedBy = _siege.BesiegerFaction;
                    _siege.Attackers = _parties.Where(p => p.Besieging == Dale && !p.Attached).Sum(p => (float)RealmWorld.StrengthOf(p));
                    _siege.AttackerMen = Math.Max(1, (int)_siege.Attackers);
                    s.Sieges.Add(_siege);
                }
                foreach (string id in _hidden) s.WatchedSees.Remove(id);
                s.Battles.AddRange(_battles);
                _more?.Invoke(s);
                foreach (KeyValuePair<string, string> h in _holder) s.SettlementById[h.Key].Faction = h.Value;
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

            /// <summary>Six in the morning of a day long after the last, and nobody about.</summary>
            private void Empty(double? hour = null)
            {
                NoOrders();
                _hour = _from = hour ?? (double.IsNaN(_fixed) ? Math.Floor(_hour / 24) * 24 + 24 * 9 + 6 : _fixed);
                _id0 = _id;
                Brain.Memory m = Brain.Get("orcs");
                m.LastSeen.Clear();
                m.Forgotten.Clear();
                m.SeenLastHour.Clear();
                m.Trails.Clear();
                m.News.Clear();
                m.Pending.Clear();
                m.Waiting.Clear();
                m.Held.Clear();
                _parties.Clear();
                _battles.Clear();
                _hidden.Clear();
                _shut.Clear();
                _holder.Clear();
                _storm.Clear();
                _moves.Clear();
                _thens.Clear();
                _released.Clear();
                _words.Clear();
                _trace.Clear();
                _heldHours.Clear();
                _more = null;
                _siege = null;
                _camp = null;
                _westX = WestX;
                _garrison = 10;
                _garrisonMen = 0;
                _atCamp = null;
                _militia = 0;
                _orcGarrison = 600;
                _food = -1;
                _peace = _seen = false;
                _me = null;
            }

            /// <summary>And Grishnakh, 1,000 strong, close to the walls of Dale unless the check says otherwise.</summary>
            private PartyRow Fresh(double x = 396, double strength = 1000)
            {
                Empty();
                return _me = Ours("me", "Grishnakh", strength, x, DaleY);
            }

            /// <summary>Nobody holds an order: as when a game begins or is loaded. The list is emptied as a whole, or the next orders would be gone through in another order than they were given.</summary>
            private static void NoOrders()
            {
                Runner.Reset();
                Agents.Serving("orcs")?.Tools.Clear();
            }

            private void Look()
            {
                bool held = AnyHeld;
                Diag.Hours = _hour;
                Brain.Decide(Picture());
                _seen = true;
                Hear();
                if (held || AnyHeld) _heldHours.Add((int)(_hour - _from));
            }

            /// <summary>The hours of this world in which a storm of ours is held: what is told of the siege then also says by what and why (besiege.held-said), which the older code didn't.</summary>
            private readonly HashSet<int> _heldHours = new HashSet<int>();
            private bool AnyHeld => _storm.Values.Any(x => x?.Hold == true);

            /// <summary>What the orders have told since the last time.</summary>
            private void Hear()
            {
                foreach (Notice n in Brain.Get("orcs").News.Where(n => n.Id > _read && n.Kind == "tool").OrderBy(n => n.Id).ToList())
                {
                    _read = n.Id;
                    var w = new SaferWord { Text = n.Text ?? "", News = SaferNew.News(n), Reason = string.IsNullOrEmpty(SaferNew.Reason(n)) ? null : SaferNew.Reason(n), Party = n.Party, Place = n.Place, Hours = n.Hours };
                    _words.Add(w);
                    Note(w.News != null ? "tells " + w.News + " " + w.Reason + " of " + w.Party + " at " + w.Place : "tells of " + w.Party + ": " + w.Text);
                }
            }

            private void Hours(int n, Action each = null)
            {
                for (; n > 0; n--)
                {
                    _hour++;
                    each?.Invoke();
                    if (_loadAt >= 0 && _hour - _from == _loadAt) SaveAndLoad();
                    Look();
                }
            }

            /// <summary>The game is saved and that save loaded: every order goes into the file and comes out of it, and nothing else of the orders is left.</summary>
            private void SaveAndLoad(List<JObject> instead = null)
            {
                List<JObject> kept = instead ?? Runner.All().Where(t => !t.Left).OrderBy(t => t.Id).Select(t => Runner.Export(t.Id)).Where(j => j != null).ToList();
                string file = new JArray(kept).ToString();
                NoOrders();
                foreach (JObject j in JArray.Parse(file).OfType<JObject>())
                {
                    string why = Runner.Resume(j, null);
                    if (why != null) Note("not carried on: " + why);
                }
                _loads++;
            }

            private void Note(string what) => _trace.Add((_hour - _from).ToString("0", CultureInfo.InvariantCulture) + " " + what);

            private int Until(Func<bool> so, int most, Action each = null)
            {
                for (int n = 0; ; n++)
                {
                    if (so()) return n;
                    if (n == most) return -1;
                    Hours(1, each);
                }
            }

            /// <summary>Put so far off a point, in that direction, that he needs that many hours to it by the march clock.</summary>
            private void Off(PartyRow p, double hours, double x = DaleX, double y = DaleY, double dx = 1, double dy = 0)
            {
                double near = 0, far = 14 * hours;
                Snapshot s = Picture();   // he stands in it himself, so each world made of it knows where he has been put
                for (int i = 0; i < 18; i++)
                {
                    double d = (near + far) / 2;
                    At(p, x + dx * d, y + dy * d);
                    if (Runner.WorldFor(s).HoursTo(p, (float)x, (float)y) < hours) near = d; else far = d;
                }
            }

            /// <summary>An enemy who stands still so many hours east of Dale: he heads for nothing, so the older count of a relief leaves him out unless he is close.</summary>
            private PartyRow Stands(PartyRow p, double hours) { Heads(p, null); Off(p, hours); return p; }

            /// <summary>West Keep so far from Dale that Grishnakh would need that many hours to it at the next look.</summary>
            private double WestIs(double hours)
            {
                double near = 6, far = 14 * hours;
                _hour++;
                for (int i = 0; i < 24; i++)
                {
                    double d = (near + far) / 2;
                    _westX = _me.X - d;
                    if (Now().HoursFor(_me, West) <= hours) near = d; else far = d;
                }
                _westX = _me.X - near;
                double got = Now().HoursFor(_me, West);
                _hour--;
                return got;
            }

            // ---------- orders ----------

            private static ToolOrder Order(string tool, PartyRow lord, string at, IEnumerable<string> lords, JObject next, (string Name, double Value)[] settings)
            {
                var o = new ToolOrder { Tool = tool, Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = at, Then = next == null ? null : (JObject)next.DeepClone() };
                if (lords != null) o.Lords.AddRange(lords);
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                // the agent hears of a relief itself only where a check is about that
                if (tool == "besiege" && !o.Settings.ContainsKey("relief_ratio")) o.Settings["relief_ratio"] = 5;
                return o;
            }

            private int Give(ToolOrder o)
            {
                if (!_seen) Look();   // an order begins at once only for a lord the realm has seen where he stands
                Diag.Hours = _hour;
                Runner.Start(++_id, o);
                Hear();
                return _id;
            }

            private int Besiege(params (string Name, double Value)[] settings) => Give(Order("besiege", _me, Dale, null, null, settings));
            private int Also(PartyRow lord, params (string Name, double Value)[] settings) => Give(Order("besiege", lord, Dale, null, null, settings));

            private string Adjust(int id, params (string Name, double Value)[] settings)
            {
                Diag.Hours = _hour;
                Runner.Adjust(id, settings.ToDictionary(s => s.Name, s => s.Value), new AgentChannel.AgentOrder { Poke = -1, File = "safer-" + id + "-" + _hour, Lord = Run(id)?.Order.Lord, Do = "adjust", Received = DateTime.Now });
                Hear();
                return "";
            }

            /// <summary>Our camp stands before Dale from this hour on, that lord its leader and the others in it. Its preparations take 200 hours, so nobody thinks of a storm yet.</summary>
            private void Camp(PartyRow leader, params PartyRow[] others)
            {
                foreach (PartyRow p in others.Concat(new[] { leader })) Joins(p);
                _siege = new SiegeRow
                {
                    Settlement = Dale, Besieger = leader.Id, BesiegerFaction = leader.Faction, StartHours = _hour, Prep = 0, PrepRate = 0.005f, WallLevel = 1, Advantage = 1, Defenders = 40, DefenderMen = 40, AttackerMorale = 80,
                    WallSections = new List<float> { 1, 1 }, WallSectionHp = 1000
                };
            }

            private static void Joins(PartyRow p) { At(p, 397, DaleY); p.Besieging = p.TargetSettlement = Dale; p.Doing = "BesiegeSettlement"; }
            private static void Leaves(PartyRow p) { p.Besieging = p.TargetSettlement = null; p.Doing = "Hold"; }
            private void NoCamp() { _siege = null; foreach (PartyRow p in _parties.Where(p => p.Besieging == Dale)) Leaves(p); }

            /// <summary>In the game a lord who lifts his siege is out of the camp within the hour, and another leads it.</summary>
            private void Gone(params PartyRow[] who)
            {
                foreach (PartyRow p in who) { Leaves(p); At(p, 392, DaleY); }
                PartyRow next = _parties.Where(p => p.Besieging == Dale && !p.Attached).OrderByDescending(RealmWorld.StrengthOf).FirstOrDefault();
                if (next == null) _siege = null; else if (_parties.All(p => p.Id != _siege.Besieger || p.Besieging != Dale)) _siege.Besieger = next.Id;
            }

            /// <summary>Told to besiege Dale, he set out for the walls, and our camp has stood three hours now under him, others with him. What was told so far no longer counts.</summary>
            private int Camped(PartyRow[] others = null, params (string Name, double Value)[] settings) => Camped(null, others, settings);

            private int Camped(JObject next, PartyRow[] others, (string Name, double Value)[] settings)
            {
                int id = Give(Order("besiege", _me, Dale, null, next, settings));
                Until(() => Besieges(id), 3);
                Camp(_me, others ?? new PartyRow[0]);
                Hours(3);
                Said();
                return id;
            }

            /// <summary>Shagrat, 3,000 strong, leads a camp before Dale by an order of his own (or without one), and Grishnakh is in it by his.</summary>
            private int InShagrats(out PartyRow shagrat, (string, double)[] his, params (string Name, double Value)[] mine)
            {
                shagrat = Ours("shagrat", "Shagrat", 3000, 396, DaleY);
                Look();
                int lead = his == null ? 0 : Also(shagrat, his), id = Besiege(mine);
                Until(() => Besieges(id) && (lead == 0 || Besieges(lead)), 3);
                Camp(shagrat, _me);
                Hours(3);
                Said();
                return id;
            }

            /// <summary>The camp could storm: both stretches of wall are down and its preparations are done.</summary>
            private void Ready(int defenders = 40)
            {
                _siege.Prep = 1;
                _siege.PrepRate = 0;
                WallsDown(true);
                _siege.Defenders = _siege.DefenderMen = defenders;
            }

            private void WallsDown(bool down)
            {
                _siege.WallsDown = down;
                _siege.WallShare = down ? 0 : 1;
                _siege.WallSections = new List<float> { down ? 0 : 1, down ? 0 : 1 };
            }

            private BattleRow _atCamp;

            /// <summary>
            /// A battle is fought at our camp before Dale from this hour on (storm, sally, outside), or is over (null), as the hour's picture shows it: a relief that strikes the camp fights there itself, and that
            /// battle outside the walls names no castle or town. One that joins a storm turns that very battle into one outside the walls.
            /// </summary>
            private void Fight(string kind, params PartyRow[] relief)
            {
                if (_atCamp != null) foreach (string id in _atCamp.Attackers.Parties.Concat(_atCamp.Defenders.Parties).ToList()) if (_parties.FirstOrDefault(p => p.Id == id) is PartyRow was) was.InBattle = false;
                bool turned = kind == "outside" && _atCamp?.Kind == "siege";
                BattleRow storm = _atCamp;
                _battles.Remove(_atCamp);
                _atCamp = null;
                _siege.CampBattle = kind;
                _siege.Storming = kind == "storm";
                List<PartyRow> ours = _parties.Where(p => p.Besieging == Dale).ToList(), inside = _parties.Where(p => p.InSettlement == Dale).ToList();
                foreach (PartyRow p in ours.Concat(relief)) p.InBattle = kind != null;
                if (kind == null) return;
                BattleSideRow Side(string leader, string faction, double men, double strength, IEnumerable<PartyRow> who) => new BattleSideRow
                {
                    Leader = leader, Faction = faction, Healthy = (int)men, StartHealthy = (int)men, Power = (float)(strength / Math.Max(1, men)), Parties = who.Select(p => p.Id).ToList()
                };
                double walled = _garrisonMen > 0 ? _garrisonMen : _garrison;
                BattleSideRow camp = Side(_siege.Besieger, ours[0].Faction, ours.Sum(p => p.Men), ours.Sum(p => p.Strength), ours);
                BattleSideRow walls = Side(Dale, "player_k", walled + inside.Sum(p => p.Men), _garrison + inside.Sum(p => p.Strength), inside), them = Side(relief.FirstOrDefault()?.Id, "player_k", relief.Sum(p => p.Men), relief.Sum(p => p.Strength), relief);
                walls.SettlementLed = true;
                if (turned) them = Side(Dale, "player_k", walls.Healthy + them.Healthy, walls.Healthy * (double)walls.Power + them.Healthy * (double)them.Power, inside.Concat(relief));
                bool weAttack = kind == "storm" || turned;
                BattleSideRow attack = weAttack ? camp : kind == "sally" ? walls : them;
                _atCamp = new BattleRow
                {
                    Kind = kind == "storm" ? "siege" : kind == "sally" ? "sally" : "siege_outside", Settlement = kind == "outside" ? null : Dale, Town = kind != "outside", X = 397, Y = DaleY, StartHours = turned ? storm.StartHours : _hour,
                    Attackers = attack, Defenders = weAttack ? (kind == "storm" ? walls : them) : camp
                };
                _atCamp.Key = turned ? storm.Key : attack.Leader + "@" + _hour.ToString("0.00", CultureInfo.InvariantCulture);
                _battles.Add(_atCamp);
            }

            /// <summary>A storm begun now, run ahead as the realm itself does it.</summary>
            private World.StormCheckResult Ahead() => Now().StormCheck(Dale);

            private static JObject Patrol => JObject.Parse("{\"do\":\"patrol\",\"at\":\"castle_two\"}");

            // ---------- what came of it ----------

            private List<SaferWord> Said() { List<SaferWord> all = _words.ToList(); _words.Clear(); return all; }
            private static List<SaferWord> Of(IEnumerable<SaferWord> all, string news, string reason = null) => all.Where(w => w.News == news && (reason == null || w.Reason == reason)).ToList();
            private static List<SaferWord> New(IEnumerable<SaferWord> all) => all.Where(w => w.News != null).ToList();
            /// <summary>What another unit of these rules tells of (an order or a storm that hasn't begun, a lord who can't come) isn't counted here.</summary>
            private static List<SaferWord> Mine(IEnumerable<SaferWord> all) => New(all).Where(w => w.News != "not_begun" && w.News != "storm_not_begun" && w.News != "storm_begun" && w.News != "lord_lost" && w.News != "camp_attacked").ToList();
            private static string Say(IEnumerable<SaferWord> told) => told.Any() ? "told: " + string.Join(" / ", told.Select(w => (w.News != null ? "[" + w.News + " " + (w.Reason ?? "-") + ", " + w.Party + ", " + w.Place + "] " : "") + w.Text)) : "told nothing";
            private static bool Names(string text, params string[] names) => names.All(n => text.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0);
            private static bool Once(List<SaferWord> told, string news, string reason, string party, string place) =>
                told.Count == 1 && told[0].News == news && told[0].Reason == reason && told[0].Party == party && told[0].Place == place;

            private static List<double> Numbers(string text) => Regex.Matches(text, @"(?<![\w.])\d{1,3}(,\d{3})+(\.\d+)?|(?<![\w.])\d+(\.\d+)?").Cast<Match>().Select(m => double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture)).ToList();
            /// <summary>Is this number in the text, however it is written (1,234 or 1234), or within that much of it?</summary>
            private static bool Has(string text, double number, double give = 1) => Numbers(text).Any(n => Math.Abs(n - number) <= give + 1e-6);
            private static bool Counts(string text, int number) => Has(text, number, 0) || Names(text, new[] { "no", "one", "two", "three", "four", "five", "six" }[number]);
            /// <summary>Is this share in the text, as a share, in percent, or as the two strengths it is made of?</summary>
            private static bool Share(string text, double theirs, double ours) => Has(text, 100 * theirs / ours) || Has(text, theirs / ours, 0.011) || (Has(text, theirs) && Has(text, ours));
            /// <summary>Is it said when something so many hours off comes: in hours (a little more or less), far ones in days, or by the hour of the day?</summary>
            private static bool When(string text, double hours, double now, double give = 1.6) =>
                Has(text, hours, give) || (hours >= 40 && Has(text, hours / 24, 0.15)) || Enumerable.Range(-1, 4).Any(k => text.Contains(BannerlordAgents.Calendar.WhenShort(Math.Floor(now + hours) + k).Substring(0, 6)) && text.Contains(", " + ((int)((Math.Floor(now + hours) + k) % 24)).ToString("00") + ":00"));

            private static ToolInstance Run(int id) => Runner.All().FirstOrDefault(t => t.Id == id);

            /// <summary>How the order ended, as its last step says: free, fail, stop or hold (null: it goes on).</summary>
            private static string End(int id)
            {
                ToolInstance t = Run(id);
                if (t == null) return "dropped";
                return !t.Finished ? null : t.State != null && t.Def.States.TryGetValue(t.State, out StateDef s) && s.End != null ? s.End : "stopped by the runner";
            }

            private static bool Goes(int id) => End(id) == null;
            private IEnumerable<Move> By(int id) => _moves.Where(m => m.Id == id).Select(m => m.Move);
            private Move Last(int id) => By(id).LastOrDefault();
            private bool Besieges(int id) => Goes(id) && Last(id).Verb == "besiege" && Last(id).Place == Dale;
            private bool Marches(int id) => Goes(id) && Last(id).Verb == "near" && Last(id).Place == Dale;
            private bool Withdraws(int id, string place) => Goes(id) && Last(id).Verb == "enter" && Last(id).Place == place;
            private bool Holds(int id) => Goes(id) && Last(id).Verb == "hold";
            private bool Ever(int id, string verb) => By(id).Any(m => m.Verb == verb);
            private static string Show(Move m) => m.Verb == null ? "no move" : m.Verb + " " + (m.Party ?? m.Place ?? "");

            private string Did(int id)
            {
                var shown = new List<string>();
                foreach (Move m in By(id)) if (shown.Count == 0 || shown[shown.Count - 1] != Show(m)) shown.Add(Show(m));
                if (shown.Count > 9) shown = shown.Take(4).Concat(new[] { "..." }).Concat(shown.Skip(shown.Count - 4)).ToList();
                return (shown.Count == 0 ? "no move" : string.Join("; ", shown)) + "; " + (Goes(id) ? "goes on" : "ended as " + End(id)) + (Thens(id).Any() ? ", then " + string.Join("; ", Thens(id).Select(t => t.ToString(Newtonsoft.Json.Formatting.None))) : "");
            }

            private IEnumerable<JObject> Thens(int id) => _thens.Where(t => t.Id == id).Select(t => t.Then);

            /// <summary>Does he go on guard at a holding of ours, by whatever way it is handed on (alone, or after an army was broken up)? Where; null: no.</summary>
            private string OnGuard(int id)
            {
                foreach (JObject t in Thens(id))
                    for (JObject n = t; n != null; n = n["then"] as JObject)
                        if ((string)n["do"] == "defend") return (string)n["at"];
                return null;
            }

            private bool Hands(int id, string order) => Thens(id).SelectMany(t => t.DescendantsAndSelf().OfType<JObject>()).Any(n => (string)n["do"] == order);

            /// <summary>At which look from now he lifts his siege (1: the next one; 0: not within so many).</summary>
            private int Lifts(int id, int most, Action each = null)
            {
                for (int n = 1; n <= most; n++) { Hours(1, each); if (!Besieges(id)) return n; }
                return 0;
            }

            private StormRule Storm(PartyRow p = null) => _storm.TryGetValue((p ?? _me).Id, out StormRule r) ? r : null;
            private bool Held(PartyRow p = null) => Storm(p)?.Hold == true;

            private static string N(double d) => d.ToString("#,0.##", CultureInfo.InvariantCulture);
            private static (string Name, double Value)[] S(params (string, double)[] settings) => settings;
            private static string With((string Name, double Value)[] settings) => settings.Length == 0 ? "no option set" : string.Join(", ", settings.Select(s => s.Name + " " + N(s.Value)));
            private static object Ask(string what, int id, World w) => Expr.Parse(what).Eval(Runner.ScopeOf(id, w));

            private void Catch()
            {
                Runner.MoveSink = (id, m) =>
                {
                    bool same = _moves.Any(x => x.Id == id) && Show(Last(id)) == Show(m);   // a move given again after a load is no new one
                    _moves.Add((_hour, id, m));
                    if (!same) Note((id - _id0) + ": " + Show(m));
                };
                Runner.ReleaseSink = (id, why) => { _released.Add(id); Note((id - _id0) + ": let go"); };
                Runner.ThenSink = (id, then) => { _thens.Add((_hour, id, then)); Note((id - _id0) + ": then " + then?.ToString(Newtonsoft.Json.Formatting.None)); };
                Runner.StormSink = (party, r) =>
                {
                    if (party == null) { _storm.Clear(); return; }
                    string was = Rule(party);
                    _storm[party] = r;
                    if (_rules && Rule(party) != was) Note(party + ": storm rule " + Rule(party));
                };
                Runner.DrillSink = (party, r) => { };
            }

            private bool _rules;   // the storm rules go into the trace too
            private string Rule(string party) => !_storm.TryGetValue(party, out StormRule r) || r == null ? "none" : r.Mode + "/" + r.Engines + "/" + r.Ratio.ToString("0.##", CultureInfo.InvariantCulture) + (r.Now ? " at once" : "") + (r.Hold ? " held" : "");

            private void Part(string name, Action a)
            {
                if (Only.Length > 0 && !Only.Any(name.Contains)) return;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                _loadAt = -1;
                try { a(); }
                catch (Exception e) { Check(false, "contract, " + name + ": ended early: " + e); }
                Console.WriteLine("  (" + name + ": " + clock.ElapsedMilliseconds + " ms)");
            }

            public void Run()
            {
                Catch();
                Part("the options", Options);
                Part("the documents", Documents);
                Part("as before", AsBefore);
                Part("carried over", CarriedOver);
                Part("besiege, the limit", SiegeLimit);
                Part("besiege, three hours running", SiegeRunning);
                Part("besiege, laying the siege", SiegeLaid);
                Part("besiege, both counts", SiegeBothCounts);
                Part("besiege, beside the older options", SiegeOlder);
                Part("besiege, where he goes", SiegeWhere);
                Part("besiege, the others in the camp", SiegeOthers);
                Part("besiege, what counts", SiegeWhatCounts);
                Part("besiege, storms instead", SiegeStorms);
                Part("besiege, a battle at the camp", SiegeBattle);
                Part("besiege, my camp", SiegeMine);
                Part("besiege, the camp is attacked", CampAttacked);
                Part("besiege, hunger", SiegeHungry);
                Part("besiege, grain on its way", SiegeGrain);
                Part("besiege, what is told", SiegeTold);
                Part("besiege, by chance", SiegeChance);
                Part("relieve, held by the limit", RelieveHeld);
                Part("relieve, asks", RelieveAsks);
                Part("relieve, out of reach", RelieveOutOfReach);
                Part("relieve, by chance", RelieveChance);
                Part("gather, the limit", GatherLimit);
                Part("gather, stands ready", GatherStands);
                Part("gather, by chance", GatherChance);
                Part("over a save", OverASave);
                Part("the messages", Messages);
                Part("the language", Language);
            }

            // ---------- the options as an agent reads them ----------

            private void Options()
            {
                foreach (var x in new (string Order, string Entry, string Name, double Value, double Min, double Max)[]
                {
                    ("besiege", "besiege.pull-back", "pull_back", 0, 0, 10), ("besiege", "orders.reach-march", "near_hours", 24, 0, 72), ("besiege", "besiege.food-home", "food_home", 0, 0, 5),
                    ("relieve", "relieve.pull-back", "pull_back", 0, 0, 10), ("relieve", "orders.reach-march", "near_hours", 24, 0, 72), ("relieve", "relieve.ask-hours", "ask_hours", 24, 0, 240),
                    ("gather", "gather.pull-back", "pull_back", 0, 0, 10), ("gather", "orders.reach-march", "near_hours", 24, 0, 72), ("gather", "gather.stand-hours", "stand_hours", 0, 0, 240)
                })
                {
                    ToolDef d = Library.Get(x.Order);
                    SettingDef s = null;
                    d?.Settings.TryGetValue(x.Name, out s);
                    Check(s != null && Math.Abs(s.Default - x.Value) < 1e-9 && Math.Abs(s.Min - x.Min) < 1e-9 && Math.Abs(s.Max - x.Max) < 1e-9, x.Entry + ": " + x.Order + " has the option " + x.Name + ", " + N(x.Value) + " unless the order says otherwise, from " + N(x.Min) + " to " + N(x.Max)
                          + " (" + (s == null ? "there is none" : N(s.Default) + ", " + N(s.Min) + " to " + N(s.Max)) + ")");
                    Check(!string.IsNullOrWhiteSpace(s?.About), x.Entry + ": and says in words what " + x.Name + " does (" + (s?.About ?? "nothing") + ")");
                }
                foreach (string order in new[] { "besiege", "relieve", "gather" })
                {
                    ToolDef d = Library.Get(order);
                    Check(d != null && d.Problems.Count == 0, "contract The options: " + order + " passes the module's own checks (" + (d == null ? "none" : string.Join("; ", d.Problems)) + ")");
                }
                // the older options keep their names, values and limits
                foreach (var x in new (string Order, string Entry, string Name, double Value, double Min, double Max)[]
                {
                    ("besiege", "besiege.withdraw-at", "withdraw_on_relief", 0, 0, 10), ("besiege", "besiege.relief-hours", "relief_hours", 0, 0, 96), ("besiege", "besiege.relief-radius", "relief_radius", 15, 3, 50), ("besiege", "besiege.wait-hours", "wait_hours", 24, 0, 96),
                    ("besiege", "besiege.guard-share", "storm_guard", 0.25, 0, 0.9), ("besiege", "besiege.storm-at", "storm_on_relief", 0, 0, 10), ("besiege", "besiege.tell-at", "relief_ratio", 1, 0.2, 5),
                    ("relieve", "relieve.strike-at", "strike_at", 1, 0.3, 4), ("relieve", "relieve.wait-hours", "wait_hours", 72, 6, 240), ("gather", "gather.wait-hours", "wait_hours", 48, 6, 120)
                })
                {
                    SettingDef s = null;
                    Library.Get(x.Order)?.Settings.TryGetValue(x.Name, out s);
                    Check(s != null && s.Default == x.Value && s.Min == x.Min && s.Max == x.Max, "contract The options: " + x.Order + " keeps its older option " + x.Name + " (" + x.Entry + ") with its value and limits, " + N(x.Value) + ", " + N(x.Min) + " to " + N(x.Max) + " (" + (s == null ? "gone" : N(s.Default) + ", " + N(s.Min) + " to " + N(s.Max)) + ")");
                }
                Check(Library.Get("engage")?.Settings.ContainsKey("pull_back") == false, "contract The options: engage gets no pull_back, its give_up_odds is that limit already");
                object looks = SaferNew.Get(typeof(Runner).Assembly.GetType("BannerlordAgents.Tools.Safer") ?? typeof(Runner).Assembly.GetType("BannerlordAgents.Safer"), "LimitHours");
                Check(looks != null && Math.Abs(Convert.ToDouble(looks) - 3) < 1e-9, "orders.limit-hours: a limit must be reached for 3 hours running, as Safer.LimitHours says (" + (looks ?? "there is none") + ")");
            }

            private static string RepoFile(params string[] parts)
            {
                for (DirectoryInfo d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
                {
                    string f = Path.Combine(new[] { d.FullName }.Concat(parts).ToArray());
                    if (File.Exists(f)) return f;
                }
                return null;
            }

            /// <summary>docs/TOOLS.md names every new option, with the limits it has.</summary>
            private void Documents()
            {
                string file = RepoFile("docs", "TOOLS.md"), text = file == null ? "" : File.ReadAllText(file);
                foreach (var x in new (string Entry, string Name, double Max)[] { ("besiege.pull-back", "pull_back", 10), ("orders.reach-march", "near_hours", 72), ("besiege.food-home", "food_home", 5), ("relieve.ask-hours", "ask_hours", 240), ("gather.stand-hours", "stand_hours", 240) })
                    Check(Regex.IsMatch(text, @"\b" + x.Name + @"\b"), x.Entry + ": docs/TOOLS.md names the option " + x.Name + (file == null ? " (the file wasn't found)" : ""));
                foreach (string f in new[] { "food_past_home", "my_camp", "relief_line", "can_bring", "can_bring_odds", "reach_strength", "reach_side" })
                    Check(text.Contains(f + "("), "contract What an order can ask: docs/TOOLS.md has a line for " + f);
            }

            // ---------- besiege: the limit ----------

            private void SiegeLimit()
            {
                foreach (var (limit, foe, lifts) in new[]
                {
                    (1d, 880d, false), (1, 1000, true), (1, 1120, true), (0.5, 440, false), (0.5, 560, true), (3, 2640, false), (3, 3360, true), (10, 8800, false), (10, 11200, true), (0, 9000, false), (-1, 9000, false)
                })
                {
                    Fresh();
                    int id = Camped(null, limit < 0 ? S() : S(("pull_back", limit)));
                    Stands(Enemy("one", "Halbarad", foe), 10);
                    int n = Lifts(id, 3);
                    List<SaferWord> told = Said();
                    string with = limit < 0 ? "without the option" : "with pull_back " + N(limit);
                    if (lifts)
                    {
                        Check(n == 3 && Withdraws(id, West), "besiege.pulls-back: " + with + ", " + N(foe) + " stand ten hours from our camp of 1,000: at the third look he lifts the siege and marches to West Keep (at look " + n + "; " + Did(id) + ")");
                        Check(Once(Mine(told), "pulled_back", "near", Me, Dale), "besiege.pulls-back-told: " + with + " against " + N(foe) + ": the agent is told once, as pulled_back, near, of Grishnakh at Dale (" + Say(told) + ")");
                    }
                    else
                    {
                        n = n > 0 ? n : Lifts(id, 9);
                        told.AddRange(Said());
                        Check(n == 0 && Besieges(id) && New(told).All(w => w.News != "pulled_back"), "besiege.pull-back: " + with + ", " + N(foe) + " stand ten hours from our camp of 1,000: he stays for twelve hours, and nobody is told that he pulls back (" + (n > 0 ? "left at look " + n + "; " : "") + Did(id) + "; " + Say(told) + ")");
                    }
                }
                // changed on the way
                Fresh();
                int run = Camped(null, ("pull_back", 1));
                Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(2);
                Adjust(run, ("pull_back", 0));
                Check(Lifts(run, 8) == 0, "besiege.pull-back: the agent sets pull_back to 0 before the third hour: he stays (" + Did(run) + ")");
                Adjust(run, ("pull_back", 1));
                int at = Lifts(run, 6);
                Check(at >= 1 && at <= 3, "besiege.pull-back: and to 1 again: he lifts the siege within three looks (at look " + at + "; " + Did(run) + ")");
            }

            private void SiegeRunning()
            {
                foreach (string how in new[] { "are weaker", "are out of reach", "have an army of ours beside our camp against them" })
                {
                    Fresh();
                    PartyRow radbug = Ours("radbug", "Radbug", 1000, 300, 300), foe = Enemy("one", "Halbarad", 1500);
                    Stands(foe, 60);
                    int id = Camped(null, ("pull_back", 1));
                    Stands(foe, 10);
                    int first = Lifts(id, 2);
                    if (how == "are weaker") Is(foe, 850); else if (how == "are out of reach") Off(foe, 34); else { Joins(radbug); }
                    int below = Lifts(id, 1);
                    if (how == "are weaker") Is(foe, 1500); else if (how == "are out of reach") Off(foe, 10); else { Leaves(radbug); At(radbug, 300, 300); }
                    int again = Lifts(id, 2), third = again == 0 ? Lifts(id, 1) : 0;
                    Check(first == 0 && below == 0 && again == 0, "orders.limit-met: the limit is reached for two hours, then for one hour the 1,500 " + how + ", then for two hours again: that is never three hours running, and he stays (left at " + first + ", " + below + ", " + again + "; " + Did(id) + ")");
                    Check(third == 1, "orders.limit-met: and at the third hour since it began anew he lifts the siege (" + Did(id) + ")");
                }
                // each look counts as one, also after a jump of several hours
                Fresh();
                int jumps = Camped(null, ("pull_back", 1));
                Stands(Enemy("one", "Halbarad", 1500), 10);
                int j1 = Lifts(jumps, 1);
                _hour += 7;
                int j2 = Lifts(jumps, 1);
                _hour += 5;
                int j3 = Lifts(jumps, 1);
                Check(j1 + j2 == 0 && j3 == 1, "orders.limit-met: three looks with seven and five hours jumped over between them: he lifts the siege at the third look, not before (" + j1 + ", " + j2 + ", " + j3 + "; " + Did(jumps) + ")");
                // two hours at a time, again and again
                Fresh();
                int run = Camped(null, ("pull_back", 1));
                PartyRow foes = Stands(Enemy("one", "Halbarad", 1500), 10);
                int k = 0, left = Lifts(run, 18, () => Is(foes, ++k % 3 == 0 ? 850 : 1500));
                Check(left == 0, "orders.limit-met: reached for two hours of every three, for eighteen hours: he stays (left at look " + left + ")");
            }

            /// <summary>He rides to Dale and sets up his camp as in the game, an hour at a time, and what he was given to do hour by hour.</summary>
            private List<string> Lays(int id, int most, bool camp = true)
            {
                var did = new List<string>();
                for (int n = 0; n < most && _siege == null; n++)
                {
                    if (Last(id).Verb == "near" && _me.X < 396) _me.X = (float)Math.Min(396, _me.X + 3.2);
                    else if (Last(id).Verb == "besiege") { if (camp) { Camp(_me); break; } _me.X = Math.Min(397, _me.X + 3.2f); }
                    Hours(1);
                    did.Add(Show(Last(id)));
                }
                return did;
            }

            private void SiegeLaid()
            {
                foreach (double standing in new[] { 10d, -20 })
                {
                    var did = new List<string>[2];
                    int[] news = new int[2], warned = new int[2];
                    int lifts = 0, id = 0;
                    for (int i = 0; i < 2; i++)
                    {
                        Fresh(376);
                        PartyRow foe = Stands(Enemy("one", "Halbarad", 5000), Math.Abs(standing));
                        if (standing < 0) Heads(foe, Dale);
                        id = i == 0 ? Besiege() : Besiege(("pull_back", 0.5));
                        did[i] = Lays(id, 40);
                        List<SaferWord> way = Said();
                        news[i] = Of(way, "pulled_back").Count;
                        warned[i] = way.Count(w => w.News == null);
                        if (i == 1) lifts = Lifts(id, 6);
                    }
                    string who = standing > 0 ? "5,000 who stand ten hours from Dale" : "5,000 on their way to Dale";
                    Check(did[0].SequenceEqual(did[1]) && did[1].Any(d => d == "besiege " + Dale) && news[1] == 0, "besiege.pulls-back: with pull_back 0.5 and " + who + " he rides there and lays the siege just as without the option, and nothing is told of pulling back (with: " + string.Join("; ", did[1].Distinct()) + "; without: " + string.Join("; ", did[0].Distinct()) + "; " + news[1] + " told)");
                    if (standing < 0) Check(warned[0] == 1 && warned[1] == 0, "besiege.warned: on his way to a place a relief is coming to, the agent is warned of an order without any bar, and not of one with pull_back, which has one (" + warned[0] + " and " + warned[1] + " told)");
                    Check(lifts >= 3 && lifts <= 4 && Withdraws(id, West), "besiege.pulls-back: the hours count from when that camp stands, and he lifts the siege after three of them (at look " + lifts + "; " + Did(id) + ")");
                }
                // how strong those within reach are stands in the answer to the order
                foreach (bool named in new[] { true, false })
                {
                    Fresh();
                    Stands(Enemy("one", "Halbarad", 1730), 10);
                    int id = named ? Besiege(("pull_back", 2)) : Besiege();
                    string note = Runner.TakeReceiptNote(id) ?? "";
                    Check(named ? Has(note, 1730) || Has(note, 173) || Has(note, 1.73, 0.011) : note == "", "besiege.pulls-back: 1,730 stand within a day of Dale: the answer to an order " + (named ? "with pull_back says how strong they are" : "without it says what it said before, nothing") + " (" + (note == "" ? "nothing" : note) + ")");
                }
                // at the walls, and no camp yet
                Fresh();
                int run = Besiege(("pull_back", 0.5));
                Stands(Enemy("one", "Halbarad", 5000), 10);
                Until(() => Besieges(run), 3);
                int left = Lifts(run, 8);
                List<SaferWord> told = Said();
                Check(left == 0 && Of(told, "pulled_back").Count == 0, "besiege.pulls-back: he has set out for the walls and for eight hours no camp of his stands: the limit does nothing before it does (" + Did(run) + "; " + Say(New(told)) + ")");
                // while he waits for others near the place
                Fresh();
                PartyRow radbug = Ours("radbug", "Radbug", 800, 300, 300);
                Stands(Enemy("one", "Halbarad", 5000), 10);
                run = Give(Order("besiege", _me, Dale, new[] { radbug.Id }, null, S(("pull_back", 0.5), ("wait_hours", 6))));
                Hours(5);
                bool waits = !Ever(run, "besiege") && !Ever(run, "enter") && Goes(run);
                int set = Until(() => Besieges(run), 3);
                Check(waits && set >= 0 && Of(Said(), "pulled_back").Count == 0, "besiege.pulls-back: he waits near Dale for Radbug with his limit reached all the time: he waits his 6 hours and then besieges, as without it (" + (waits ? "" : "didn't wait; ") + Did(run) + ")");
                // the camp of the others stands, his doesn't yet
                Fresh(376);
                PartyRow shagrat = Ours("shagrat", "Shagrat", 3000, 397, DaleY);
                Camp(shagrat);
                Stands(Enemy("one", "Halbarad", 9000), 10);
                Hours(1);
                run = Besiege(("pull_back", 0.5));
                Hours(6);
                Check(Marches(run) && Of(Said(), "pulled_back").Count == 0, "besiege.pulls-back: Shagrat's camp stands there and Grishnakh is still on his way to it, his limit reached for six hours: he marches on (" + Did(run) + ")");
                // whether it stands is judged as for the older bar
                Fresh();
                PartyRow late = Ours("radbug", "Radbug", 1500, 394.5, DaleY);
                Look();
                Also(late);
                run = Besiege(("pull_back", 1));
                Until(() => Besieges(run), 3);
                Hours(1);
                Camp(_me);
                Stands(Enemy("one", "Halbarad", 6000), 10);
                bool at0 = !Besieges(run), at1 = Lifts(run, 1) == 1 || at0;
                int then = at1 ? 0 : Lifts(run, 5);
                Check(!at0 && !at1, "besiege.not-too-early: the camp has just been set up with less than half of our side in it and his limit is reached: he doesn't lift the siege in its first hour (" + Did(run) + ")");
                Check(then >= 3 && then <= 4, "besiege.not-too-early: once it has stood two hours the limit counts, and he does after three hours more (" + then + " looks later; " + Did(run) + ")");
            }

            private void SiegeBothCounts()
            {
                // the relief's odds count the garrison, who would come out with it; the enemies within reach don't
                Fresh();
                _garrison = 800;
                int id = Camped(null, ("pull_back", 1.4));
                PartyRow foe = Stands(Enemy("one", "Halbarad", 900), 10);
                Heads(foe, Dale);
                int n = Lifts(id, 4);
                List<SaferWord> told = Said();
                Check(n == 3 && Withdraws(id, West), "besiege.pull-back-relief: a relief of 900 comes, and the 800 inside would come out with it: 170% of our 1,000 by its odds, though those within reach are only 90%: with pull_back 1.4 he lifts the siege at the third look (at look " + n + "; " + Did(id) + ")");
                Check(Once(Mine(told), "pulled_back", "relief", Me, Dale), "contract Messages: that is told as pulled_back, relief (" + Say(told) + ")");
                // it too must be reached for three hours running
                Fresh();
                _garrison = 800;
                id = Camped(null, ("pull_back", 1.4));
                foe = Stands(Enemy("one", "Halbarad", 900), 10);
                Heads(foe, Dale);
                int two = Lifts(id, 2);
                Is(foe, 500);   // 500 and 800 are no 1.5 times our 1,000: they stay inside, and it is half of us
                int below = Lifts(id, 1);
                Is(foe, 900);
                int again = Lifts(id, 2), third = again == 0 ? Lifts(id, 1) : 0;
                Check(two + below + again == 0 && third == 1, "besiege.pull-back-relief: the relief's odds reach it for two hours, not for one, and then again: he lifts the siege at the third look of the second time (" + two + ", " + below + ", " + again + ", " + third + "; " + Did(id) + ")");
                // the higher of the two counts at each look: now the one, now the other
                foreach (bool reachFirst in new[] { true, false })
                {
                    Fresh();
                    _garrison = 800;
                    int mixed = Camped(null, ("pull_back", 1.4));
                    PartyRow comes = Enemy("one", "Halbarad", 900);
                    void Now1(bool reach) { Is(comes, reach ? 1600 : 900); Stands(comes, 10); if (!reach) Heads(comes, Dale); }
                    Now1(reachFirst);
                    int start = Lifts(mixed, 2);
                    Now1(!reachFirst);
                    int last = Lifts(mixed, 2);
                    Check(start == 0 && last == 1, "besiege.pull-back-relief: for two hours " + (reachFirst ? "1,600 stand within reach, and then a relief of 900 comes with the 800 inside" : "a relief of 900 comes with the 800 inside, and then 1,600 stand within reach") + ": the higher of the two counts has been over 1.4 for three hours running, and he lifts the siege (" + start + ", " + last + "; " + Did(mixed) + ")");
                }
                // the enemies within reach get there first, the relief never does
                Fresh();
                id = Camped(null, ("pull_back", 1));
                Stands(Enemy("one", "Halbarad", 1500), 10);
                double odds = Now() is World w && Ask("fight_odds(at)", id, w) is double o ? o : double.NaN;
                n = Lifts(id, 4);
                Check(odds < 0.5 && n == 3 && Of(Said(), "pulled_back", "near").Count == 1, "besiege.pull-back-relief: 1,500 stand ten hours off and head for nothing, so the relief's odds are " + N(100 * odds) + "%: the enemies within reach alone meet the limit, and it is told as near (at look " + n + ")");
                // neither
                Fresh();
                _garrison = 800;
                id = Camped(null, ("pull_back", 2.1));
                Heads(Stands(Enemy("one", "Halbarad", 900), 10), Dale);
                Check(Lifts(id, 8) == 0, "besiege.pull-back-relief: with pull_back 2.1 neither 170% by the odds nor 90% within reach meets it: he stays (" + Did(id) + ")");
            }

            private void SiegeOlder()
            {
                // the older bar acts at once, whatever the new limit says
                foreach (double limit in new[] { 0d, 0.5, 5 })
                {
                    Fresh();
                    int id = Camped(null, limit == 0 ? S(("withdraw_on_relief", 1)) : S(("withdraw_on_relief", 1), ("pull_back", limit), ("near_hours", 24)));
                    Heads(Stands(Enemy("one", "Halbarad", 1150), 10), Dale);
                    int n = Lifts(id, 4);
                    List<SaferWord> told = Said();
                    Check(n == 1 && Withdraws(id, West), "besiege.withdraws: withdraw_on_relief 1 " + (limit == 0 ? "alone" : "beside pull_back " + N(limit)) + ", and a relief of 1,150 comes: he lifts the siege in that very hour (at look " + n + "; " + Did(id) + ")");
                    Check(told.Count == 1 && told[0].News == null && Names(told[0].Text, "Dale"), "contract Messages: the older bar's message is one from before, without a kind, and nothing else is told (" + Say(told) + ")");
                }
                // a storm that is safe holds only the new limit back, never the older bar
                Fresh();
                int older = Camped(null, ("withdraw_on_relief", 0.8), ("pull_back", 0.8));
                Ready();
                bool safely = Safely(900);
                Heads(_parties.Last(), Dale);
                int once = Lifts(older, 2);
                Check(safely && once == 1, "besiege.withdraws: the walls are down and a storm would be safe: withdraw_on_relief 0.8 beside pull_back 0.8 lifts the siege at once all the same, as before (" + (safely ? "" : "the storm isn't safe; ") + "at look " + once + "; " + Did(older) + ")");
                // and keeps its own number: 1,500 are under it, and over the new one
                Fresh();
                int run = Camped(null, ("withdraw_on_relief", 3), ("pull_back", 1.2));
                Heads(Stands(Enemy("one", "Halbarad", 1500), 10), Dale);
                int at = Lifts(run, 5);
                Check(at == 3 && Of(Said(), "pulled_back").Count == 1, "besiege.pull-back-relief: withdraw_on_relief 3 and pull_back 1.2 against a relief of 1,500: the older bar isn't met, the new limit is after three hours (at look " + at + "; " + Did(run) + ")");
                // relief_hours and relief_radius go on meaning what they did, whatever near_hours says
                foreach (var (near, hours, lifts) in new[] { (3d, 12d, true), (48, 6, false) })
                {
                    Fresh();
                    run = Camped(null, ("withdraw_on_relief", 1), ("relief_hours", hours), ("near_hours", near), ("pull_back", 9));
                    Heads(Stands(Enemy("one", "Halbarad", 1500), 9), Dale);
                    at = Lifts(run, 2);
                    Check(at == (lifts ? 1 : 0), "besiege.relief-hours: a relief due in 9 hours, withdraw_on_relief 1 with relief_hours " + N(hours) + " and near_hours " + N(near) + ": the older bar goes by relief_hours alone, and " + (lifts ? "he withdraws at once" : "he stays") + " (at look " + at + "; " + Did(run) + ")");
                }
                foreach (var (radius, lifts) in new[] { (10d, false), (50, true) })
                {
                    Fresh();
                    run = Camped(null, ("withdraw_on_relief", 1), ("relief_radius", radius), ("near_hours", 24), ("pull_back", 9));
                    Stands(Enemy("one", "Halbarad", 1500), 8);
                    at = Lifts(run, 2);
                    Check(at == (lifts ? 1 : 0), "besiege.relief-radius: 1,500 stand still about 27 map units off, withdraw_on_relief 1 with relief_radius " + N(radius) + " beside pull_back and near_hours: " + (lifts ? "they count for the older bar, and he withdraws at once" : "they don't count for the older bar, and he stays") + " (at look " + at + "; " + Did(run) + ")");
                }
                // it still holds him off beforehand; the new limit doesn't
                Fresh();
                Heads(Stands(Enemy("one", "Halbarad", 2000), 9), Dale);
                run = Besiege(("withdraw_on_relief", 1), ("pull_back", 0.5));
                Hours(6);
                Check(Goes(run) && !Ever(run, "besiege") && !Ever(run, "enter"), "besiege.holds-off: with withdraw_on_relief 1 beside pull_back he still holds off while a relief of 2,000 comes, as before (" + Did(run) + ")");
                // the bar for storming beside it
                Fresh();
                run = Camped(null, ("storm_on_relief", 1), ("pull_back", 5));
                Heads(Stands(Enemy("one", "Halbarad", 1200), 9), Dale);
                Hours(1);
                Check(Besieges(run) && Storm()?.Now == true, "besiege.storms-at-bar: with storm_on_relief 1 beside pull_back 5 a relief of 1,200 makes the camp storm as soon as it may, as before (" + Did(run) + ")");
            }

            private void SiegeWhere()
            {
                // to the end: inside, on guard there; the next order doesn't start, and the siege doesn't begin again
                Fresh();
                int id = Camped(Patrol, null, S(("pull_back", 1)));
                PartyRow foe = Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(3);
                bool went = Withdraws(id, West);
                Gone(_me);
                _parties.Remove(foe);
                Hours(8, () => At(_me, _me.X - 3, DaleY));
                bool on = Withdraws(id, West);
                At(_me, _westX, DaleY, West);
                Hours(2);
                Check(went && on && OnGuard(id) == West, "besiege.pulls-back: he marches to West Keep, though the enemies are gone meanwhile, and once inside goes on guard there (" + (went ? "" : "didn't lift the siege; ") + (on ? "" : "turned back; ") + Did(id) + ")");
                Check(!Goes(id) && !Hands(id, "patrol"), "besiege.pulls-back: the next order he carried doesn't start (" + Did(id) + ")");
                int before = _moves.Count(m => m.Move.Verb == "besiege");
                Hours(24);
                Check(_moves.Count(m => m.Move.Verb == "besiege") == before && Mine(Said()).Count == 1, "besiege.pulls-back: nobody is near any more, and for a day the siege doesn't begin again by itself; the agent was told once in all (" + Did(id) + ")");
                At(_me, 392, DaleY);
                Look();
                ToolOrder again = Order("besiege", _me, Dale, null, null, S(("pull_back", 1)));
                Runner.GivenAgain(id, again);
                Hours(3);
                Check(_moves.Count(m => m.Move.Verb == "besiege") > before || Marches(id), "besiege.pulls-back: ordered again, it does (" + Did(id) + ")");
                // another refuge, and none
                Fresh();
                id = Camped(null, ("pull_back", 1));
                Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(3);
                went = Withdraws(id, West);
                Gone(_me);
                _shut.Add(West);
                Hours(1);
                Check(went && Withdraws(id, Far), "besiege.other-refuge: West Keep is besieged while he is on his way to it: he marches to Far Keep (" + (went ? "" : "didn't lift the siege; ") + Did(id) + ")");
                Fresh();
                _shut.Add(West);
                id = Camped(null, ("pull_back", 1));
                Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(3);
                Check(Withdraws(id, Far), "besiege.pulls-back: West Keep is besieged from the start: he goes to Far Keep, the nearest that isn't (" + Did(id) + ")");
                Fresh();
                foreach (string h in new[] { Orc, Two, West, Far }) _shut.Add(h);
                id = Camped(null, ("pull_back", 1));
                Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(4);
                Gone(_me);
                Said();
                Hours(4);
                bool holds = Holds(id);
                _shut.Remove(Far);
                Hours(2);
                Check(holds && Withdraws(id, Far), "besiege.other-refuge: no castle or town of ours is free: he holds where he is, and marches to Far Keep once it is free (" + (holds ? "" : "didn't hold; ") + Did(id) + ")");
            }

            private void SiegeOthers()
            {
                // Radbug's own order says nothing of pulling back
                Fresh();
                PartyRow radbug = Ours("radbug", "Radbug", 800, 396, DaleY);
                Look();
                int his = Also(radbug), id = Besiege(("pull_back", 0.8));
                Until(() => Besieges(id) && Besieges(his), 3);
                Camp(_me, radbug);
                Hours(3);
                Said();
                Stands(Enemy("one", "Halbarad", 1700), 10);
                int n = Lifts(id, 4);
                bool stays = Besieges(his);
                Gone(_me);
                Hours(10);
                List<SaferWord> told = Said();
                Check(n == 3 && stays && Besieges(his), "besiege.leader-decides: Grishnakh, who leads the camp, pulls back by his own limit; Radbug's order names none, and he stays for ten hours more (Grishnakh at look " + n + "; Radbug: " + Did(his) + ")");
                Check(Once(Mine(told), "pulled_back", "near", Me, Dale), "besiege.pulls-back-told: told once, of Grishnakh alone (" + Say(told) + ")");
                // Radbug has a limit of his own, met only when Grishnakh is gone: 1,700 against 1,800, then against his 800
                Fresh();
                radbug = Ours("radbug", "Radbug", 800, 396, DaleY);
                Look();
                his = Also(radbug, ("pull_back", 1.5));
                id = Besiege(("pull_back", 0.8));
                Until(() => Besieges(id) && Besieges(his), 3);
                Camp(_me, radbug);
                Hours(3);
                Said();
                Stands(Enemy("one", "Halbarad", 1700), 10);
                n = Lifts(id, 4);
                stays = Besieges(his);
                Gone(_me);
                int next = Lifts(his, 6);
                told = Mine(Said());
                Check(n == 3 && stays && next >= 2 && next <= 4, "besiege.pulls-back: with Grishnakh gone the 1,700 are twice Radbug's 800, over the 1.5 his own order names: he pulls back too, after three hours of his own (Grishnakh at look " + n + ", Radbug " + next + " later; " + Did(his) + ")");
                Check(told.Count == 2 && told.All(w => w.News == "pulled_back") && told.Select(w => w.Party).Distinct().Count() == 2, "besiege.pulls-back-told: each of the two is told of once (" + Say(told) + ")");
                // a lord in another's army
                foreach (double foe in new[] { 2600d, 1900 })
                {
                    Fresh();
                    PartyRow muzgash = Ours("muzgash", "Muzgash", 1400, 396, DaleY);
                    Look();
                    int army = Also(muzgash, ("pull_back", 0.05)), lead = Besiege(("pull_back", 0.9));
                    Until(() => Besieges(lead), 3);
                    Camp(_me, muzgash);
                    _me.ArmyLeader = muzgash.ArmyLeader = Me;
                    muzgash.Attached = true;
                    _me.ArmyParties = 2;
                    _me.ArmyMen = 2400;
                    _me.ArmyStrength = 2400;
                    Hours(3);
                    Said();
                    int moved = By(army).Count();
                    Stands(Enemy("one", "Halbarad", foe), 10);
                    n = Lifts(lead, 6);
                    told = Mine(Said());
                    Check(foe > 2400 ? n == 3 : n == 0, "besiege.pull-back: Grishnakh leads an army of 2,400 in the camp, his own men 1,000 of it; " + N(foe) + " stand ten hours off: they are weighed against the whole army, so with pull_back 0.9 he " + (foe > 2400 ? "pulls back at the third look" : "stays") + " (at look " + n + "; " + Did(lead) + ")");
                    Check(By(army).Count() == moved && told.All(w => w.Party == Me), "besiege.pulls-back: Muzgash marches in that army with an order whose limit is long met: he doesn't leave by himself, and nothing is told of him (" + Did(army) + "; " + Say(told) + ")");
                }
            }

            private void SiegeWhatCounts()
            {
                foreach (var (near, stands, heads, counts) in new[] { (24d, 21d, false, true), (24, 29, false, false), (24, 40, true, true), (12, 10, false, true), (12, 15, false, false), (0, 8, false, false), (0, 40, true, true), (72, 60, false, true) })
                {
                    Fresh();
                    int id = Camped(null, near == 24 ? S(("pull_back", 1)) : S(("pull_back", 1), ("near_hours", near)));
                    PartyRow foe = Stands(Enemy("one", "Halbarad", 1500), stands);
                    if (heads) Heads(foe, Dale);
                    int n = Lifts(id, 4);
                    Check(n == (counts ? 3 : 0), "orders.reach-march: near_hours " + N(near) + (near == 24 ? " (its usual value)" : "") + ": 1,500 " + (heads ? "on their way to Dale, " : "who stand still ") + N(stands) + " hours off " + (counts ? "count, and he pulls back" : "don't count, and he stays") + " (at look " + n + "; " + Did(id) + ")");
                }
                // several together, and those who can't come
                foreach (var (what, lifts) in new[] { ("a second lord stands beside him", true), ("the second lord besieges a castle of ours elsewhere", false), ("the second lord is inside Dale", false), ("the second lord has never been seen", false), ("the second lord is at peace with us", false) })
                {
                    Fresh();
                    int id = Camped(null, ("pull_back", 1));
                    Stands(Enemy("one", "Halbarad", 700), 10);
                    PartyRow two = Stands(Enemy("two", "Elladan", 700), 12);
                    if (what.Contains("elsewhere")) { two.Besieging = Two; two.Doing = "BesiegeSettlement"; _more = s => { s.SettlementById[Two].BesiegedBy = "player_k"; s.SettlementById[Two].Besieger = two.Id; }; }
                    else if (what.Contains("inside")) At(two, DaleX, DaleY, Dale);
                    else if (what.Contains("seen")) Hide(two);
                    else if (what.Contains("peace")) { two.Faction = "dg"; }
                    int n = Lifts(id, 5);
                    Check(n == (lifts ? 3 : 0), "orders.within-reach: 700 stand ten hours from our camp of 1,000 with pull_back 1, and of another 700 " + what + ": " + (lifts ? "together they meet the limit" : "that one doesn't count, and he stays") + " (at look " + n + "; " + Did(id) + ")");
                }
                // our side: those who are still on their way to the same siege and could be there in time
                foreach (var (hours, lifts) in new[] { (14d, false), (40, true) })
                {
                    Fresh();
                    PartyRow radbug = Ours("radbug", "Radbug", 1000, 300, DaleY);
                    Off(radbug, hours, dx: -1);
                    Look();
                    Also(radbug);
                    int id = Besiege(("pull_back", 1));
                    Until(() => Besieges(id), 3);
                    Camp(_me);
                    Hours(3);
                    Stands(Enemy("one", "Halbarad", 1500), 10);
                    int n = Lifts(id, 4);
                    Check(n == (lifts ? 3 : 0), "orders.reach-ours: 1,500 against our camp of 1,000, and Radbug's 1,000, sent to the same siege, " + N(hours) + " hours away: " + (lifts ? "too late to count with near_hours 24, so he pulls back" : "he counts with us, so Grishnakh stays") + " (at look " + n + "; " + Did(id) + ")");
                }
                // what a check can ask while it counts
                Fresh();
                int run = Camped(null, ("pull_back", 1));
                Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(1);
                object one = SaferNew.PullBack(Me);
                Hours(1);
                object two2 = SaferNew.PullBack(Me);
                Check(Math.Abs(SaferNew.Number(one, "Limit") - 1) < 1e-6 && Math.Abs(SaferNew.Number(one, "Share") - 1.5) < 0.02 && SaferNew.Number(one, "Hours") == 1 && SaferNew.Number(two2, "Hours") == 2 && SaferNew.Get(one, "Place") as string == Dale,
                      "contract Counting: Runner.PullBackOf gives his limit 1, the share 1.5, how many looks running it is met (1, then 2), and Dale (" + (one == null ? "nothing" : SaferNew.Number(one, "Limit") + ", " + SaferNew.Number(one, "Share") + ", " + SaferNew.Number(one, "Hours") + " and " + SaferNew.Number(two2, "Hours") + ", " + SaferNew.Get(one, "Place")) + ")");
                Fresh();
                run = Camped(null, S());
                Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(1);
                Check(SaferNew.KnowsPullBack && SaferNew.PullBack(Me) == null, "contract Counting: and nothing for an order without a limit");
            }

            // ---------- besiege: the storm that is safe goes first ----------

            /// <summary>Enemies of that strength who stand so far off that a storm begun now would be over before they come, yet within a day.</summary>
            private bool Safely(double strength)
            {
                double lasts = Ahead().Hours, off = Math.Max(13, Math.Min(21, lasts + 5));
                Stands(Enemy("one", "Halbarad", strength), off);
                return lasts + 3 <= off && Ahead().Clear(0.25);
            }

            private void SiegeStorms()
            {
                foreach (var (what, settings, storms) in new (string, (string, double)[], bool)[]
                {
                    ("the walls are down", S(), true), ("by a bar of no engines and no strength", S(("storm", 1), ("storm_engines", 0)), true),
                    ("the walls stand", S(), false), ("the storm guard is off", S(("storm_guard", 0)), false), ("nobody is to storm", S(("storm", 2)), false), ("by a bar of two engines, and none stands", S(("storm", 1), ("storm_engines", 2)), false),
                    ("by a bar of 20 times the defenders, and we are ten times", S(("storm", 1), ("storm_engines", 0), ("storm_ratio", 20)), false)
                })
                {
                    Fresh();
                    int id = Camped(null, new[] { ("pull_back", 0.8) }.Concat(settings).ToArray());
                    Ready(what.Contains("20 times") ? 100 : 40);
                    if (what == "the walls stand") WallsDown(false);
                    bool safe = Safely(900);
                    int n = Lifts(id, 8);
                    bool held = Held();
                    int late = n == 0 ? Lifts(id, 1) : 0;
                    List<SaferWord> told = Mine(Said());
                    if (storms)
                    {
                        Check(safe && n == 0 && !held, "besiege.storms-instead: his limit of 0.8 is met by 900, the storm guard finds the storm safe and the order's own rule for it is met (" + what + "): the camp is to storm and nobody pulls back for five hours more (" + (safe ? "" : "the storm isn't safe; ") + "left at look " + n + (held ? ", the storm is held" : "") + "; " + Did(id) + ")");
                        Check(late == 1, "besiege.storms-instead: six hours later no storm is being fought: he pulls back after all (" + Did(id) + ")");
                        Check(told.Count == 1 && told[0].News == "pulled_back", "besiege.storms-instead: and only then the agent is told that he pulls back, once (" + Say(told) + ")");
                    }
                    else Check(safe && n == 3, "besiege.storms-instead: his limit is met, but " + what + ": no storm comes first, and he pulls back at the third look (" + (safe ? "" : "the storm isn't safe; ") + "at look " + n + "; " + Did(id) + ")");
                }
                // whatever keeps the camp from storming now: the game's commander decides, whole realms could come first, the preparations aren't done, its leader has no order
                foreach (string what in new[] { "the storm is left to the game's commander", "every lord of Dale's realm could be there before a storm's end, and the agent hasn't decided", "the preparations take another day", "the camp's leader has no siege order" })
                {
                    Fresh();
                    int id = what.Contains("leader") ? InShagrats(out _, null, ("pull_back", 0.8)) : Camped(null, what.Contains("commander") ? S(("pull_back", 0.8), ("storm", 0)) : S(("pull_back", 0.8)));
                    Ready();
                    if (what.Contains("realm")) for (int d = 60; Ahead().Hours < 10 && d < 900; d += 20) Ready(d);   // long enough for a lord from Esgaroth, and over before the enemies within reach come
                    bool far = Safely(what.Contains("leader") ? 3700 : 900);
                    if (what.Contains("preparations")) { _siege.Prep = 0; _siege.PrepRate = 1 / 24f; }
                    if (what.Contains("realm")) { _holder[Fornost] = "orcs"; far = Ahead().WholeRealm && Ahead().Clear(0.25); }
                    int n = Lifts(id, 5);
                    Check(far && n == 3, "besiege.storms-instead: the walls are down and the guard finds a storm safe, but " + what + ": the camp doesn't storm now, so he pulls back at the third look (" + (far ? "" : "not the case that was meant; ") + "at look " + n + "; " + Did(id) + ")");
                }
                // hunger goes on counting beside it
                Fresh();
                int hungry = Camped(null, ("pull_back", 0.8), ("food_home", 1));
                Ready();
                bool fine = Safely(900);
                Said();
                int waits = Lifts(hungry, 4);
                Food(_me, 0);
                int leaves = Lifts(hungry, 1);
                List<SaferWord> says = Mine(Said());
                Check(fine && waits == 0 && leaves == 1 && says.Count == 1 && says[0].News == "hungry_home", "besiege.storms-instead: the camp is to storm instead, and then his food is gone: he goes home for hunger at once (left at " + waits + ", " + leaves + "; " + Say(says) + ")");
                // the guard finds it unsafe
                Fresh();
                int run = Camped(null, ("pull_back", 0.8));
                Ready(300);
                Stands(Enemy("one", "Halbarad", 6000), 9);
                bool turned = !Ahead().Clear(0.25);
                int at = Lifts(run, 5);
                Check(turned && at == 3, "besiege.storms-instead: the walls are down, but 6,000 would be there before a storm's end and turn it: he pulls back at the third look (" + (turned ? "" : "the storm is safe; ") + "at look " + at + "; " + Did(run) + ")");
                // safe at first, and no more later
                Fresh();
                run = Camped(null, ("pull_back", 0.8));
                Ready();
                bool ok = Safely(900);
                int early = Lifts(run, 5);
                WallsDown(false);
                at = Lifts(run, 4);
                Check(ok && early == 0 && at >= 1, "besiege.storms-instead: the camp was to storm instead, and then the rule for the storm is met no longer: he doesn't wait on for good (left " + (early > 0 ? "early, at look " + early : at + " looks later") + "; " + Did(run) + ")");
                // the enemies go: nothing is left of it, and a later limit begins from the start
                Fresh();
                run = Camped(null, ("pull_back", 0.8));
                Ready();
                ok = Safely(900);
                PartyRow foe = _parties.Last();
                early = Lifts(run, 5);
                float x = foe.X;
                Off(foe, 40);
                Hours(8);
                bool stays = Besieges(run);
                WallsDown(false);
                foe.X = x;
                at = Lifts(run, 5);
                Check(ok && early == 0 && stays && at == 3, "besiege.storms-instead: the enemies leave while the camp was to storm instead: he stays; when they are back, and the walls no longer down, the three hours begin anew (" + (stays ? "" : "left without them; ") + "at look " + at + "; " + Did(run) + ")");
                // the rule of the camp's leader, for everybody in it
                foreach (var (what, his, mine, storms) in new (string, (string, double)[], (string, double)[], bool)[]
                {
                    ("Shagrat's order storms, Grishnakh's says nobody does", S(), S(("storm", 2)), true), ("Shagrat's order says nobody storms, Grishnakh's storms", S(("storm", 2)), S(), false),
                    ("Shagrat's order has the storm guard, Grishnakh's has it off", S(), S(("storm_guard", 0)), true), ("Shagrat's order has the storm guard off, Grishnakh's has it", S(("storm_guard", 0)), S(), false)
                })
                {
                    Fresh();
                    int id = InShagrats(out PartyRow shagrat, his, new[] { ("pull_back", 0.8) }.Concat(mine).ToArray());
                    Ready();
                    bool safe = Safely(3700);
                    int n = Lifts(id, 8);
                    Check(safe && n == (storms ? 0 : 3), "besiege.storms-instead: Shagrat leads the camp and Grishnakh's limit is met; " + what + ": the leader's order counts, and Grishnakh " + (storms ? "stays for the storm" : "pulls back at the third look") + " (" + (safe ? "" : "the storm isn't safe; ") + "at look " + n + "; " + Did(id) + ")");
                }
                // two lords of the camp whose limits are met stay together
                Fresh();
                PartyRow radbug = Ours("radbug", "Radbug", 600, 396, DaleY);
                Look();
                int other = Also(radbug, ("pull_back", 0.5));
                run = Besiege(("pull_back", 0.5));
                Until(() => Besieges(run) && Besieges(other), 3);
                Camp(_me, radbug);
                Hours(3);
                Said();
                Ready();
                ok = Safely(1500);
                Hours(8);
                bool both = Besieges(run) && Besieges(other);
                Hours(1);
                Check(ok && both && !Besieges(run) && !Besieges(other), "besiege.storms-instead: both lords' limits are met: nobody pulls back while the storm may come, and six hours later both do (" + Did(run) + " / " + Did(other) + ")");
            }

            private void SiegeBattle()
            {
                foreach (string kind in new[] { "storm", "outside", "sally" })
                {
                    Fresh();
                    int id = Camped(null, ("pull_back", 0.8), ("food_home", 1));
                    WestIs(12);
                    PartyRow foe1 = Enemy("one", "Halbarad", 1500, 399, 401);
                    if (kind == "outside") Fight(kind, foe1); else { Fight(kind); Stands(foe1, 10); }   // a relief that strikes the camp stands at it
                    Food(_me, 0);
                    int during = Lifts(id, 9);
                    List<SaferWord> told = Mine(Said());
                    Check(during == 0 && told.Count == 0, "besiege.no-leaving: a battle is fought at the camp (" + kind + ") for nine hours, his limit reached and his food gone: he stays in it, and nothing is told of leaving (left at look " + during + "; " + Say(told) + ")");
                    Fight(null);
                    int after = Lifts(id, 4);
                    told = Mine(Said());
                    Check(after >= 1 && after <= 4 && told.Count == 1, "besiege.pulls-back: once it is over he leaves, after three hours at the latest, and the agent is told once (at look " + after + "; " + Say(told) + ")");
                }
                // the limit alone, against the very relief that strikes the camp: it was met before the battle began, for one hour or for two
                foreach (int before in new[] { 1, 2 })
                {
                    Fresh();
                    int id = Camped(null, ("pull_back", 0.8));
                    PartyRow foe1 = Stands(Enemy("one", "Halbarad", 1500), 6);
                    Heads(foe1, Dale);
                    int early1 = Lifts(id, before);
                    At(foe1, 399, 401);
                    Fight("outside", foe1);
                    int during = Lifts(id, 8);
                    List<SaferWord> told = Mine(Said());
                    Check(early1 == 0 && during == 0 && told.Count == 0, "besiege.no-leaving: his limit has been reached for " + before + (before == 1 ? " hour" : " hours") + " when the relief strikes the camp, in a battle outside the walls that names no place: for eight hours he stays in it, and nothing is told of pulling back (left at " + early1 + ", " + during + "; " + Did(id) + "; " + Say(told) + ")");
                    Fight(null, foe1);
                    At(foe1, 404, 404);
                    int after = Lifts(id, 5);
                    Check(after >= 3 && after <= 4 && Mine(Said()).Count == 1, "besiege.pulls-back: that battle is over and the relief still stands there: the hours before it and in it don't count, and he pulls back after three more (at look " + after + "; " + Did(id) + ")");
                }
                // the limit alone, after a storm that was fought instead
                Fresh();
                int run = Camped(null, ("pull_back", 0.8));
                Ready();
                bool safe = Safely(900);
                int early = Lifts(run, 5);
                Fight("storm");
                int fought = Lifts(run, 12);
                Fight(null);
                WallsDown(false);
                int at = Lifts(run, 6);
                Check(safe && early == 0 && fought == 0, "besiege.storms-instead: the storm begins within the six hours and is fought for twelve: nobody leaves it (left at " + early + ", " + fought + "; " + Did(run) + ")");
                Check(at >= 3 && at <= 4, "besiege.pulls-back: it is lost, the walls are up again and the enemies still there: the hours in the battle don't count, and he pulls back after three more (at look " + at + "; " + Did(run) + ")");
                // reached only while the battle was fought
                Fresh();
                run = Camped(null, ("pull_back", 0.8));
                Fight("sally");
                PartyRow foe = Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(5);
                Fight(null);
                Off(foe, 40);
                Check(Lifts(run, 6) == 0, "besiege.pulls-back: the enemies were within reach only while the battle was fought, and are gone when it is over: he stays (" + Did(run) + ")");
            }

            // ---------- besiege: the camp I lead myself ----------

            private void ILead(PartyRow p) => _more = s => { s.PlayerParty = p.Id; s.PlayerFaction = "orcs"; };

            private void SiegeMine()
            {
                foreach (var (what, settings, food) in new (string, (string, double)[], int)[]
                {
                    ("his limit is met", S(("pull_back", 0.05)), 30), ("his food is gone", S(("food_home", 5)), 0), ("his limit is met and his food gone", S(("pull_back", 0.05), ("food_home", 5)), 0)
                })
                {
                    Fresh();
                    PartyRow me = Ours("shagrat", "Shagrat", 3000, 396, DaleY), radbug = Ours("radbug", "Radbug", 700, 396, DaleY);
                    ILead(me);
                    Look();
                    int id = Besiege(settings), other = Also(radbug, settings);
                    Until(() => Besieges(id) && Besieges(other), 3);
                    Camp(me, _me, radbug);
                    Hours(3);
                    Said();
                    Stands(Enemy("one", "Halbarad", 9000), 10);
                    Food(_me, food);
                    Food(radbug, food);
                    int left = Lifts(id, 14);
                    bool both = Besieges(id) && Besieges(other);
                    List<SaferWord> told = Mine(Said());
                    Check(left == 0 && both, "besiege.my-camp: I lead the camp and " + what + ": nobody leaves it by himself in fourteen hours (Grishnakh: " + Did(id) + "; Radbug: " + Did(other) + ")");
                    Check(told.All(w => w.News != "pulled_back" && w.News != "hungry_home"), "besiege.my-camp: and nothing is told of leaving (" + Say(told) + ")");
                    // I am gone, and another leads it
                    ILead(Lord("away", "Me", "orcs", 1, 0, 0));
                    Gone(me);
                    int n = Lifts(id, 5);
                    Hours(3);
                    told = Mine(Said());
                    Check(n >= (food == 0 ? 1 : 3) && n <= (food == 0 ? 2 : 4), "besiege.my-camp: I am gone from the camp: from the next hour on " + (food == 0 ? "his food" : "his limit") + " counts again, and he leaves (at look " + n + "; " + Did(id) + ")");
                    Check(told.Count(w => w.Party == Me) == 1 && !Besieges(other), "besiege.my-camp: the agent is told of it once, and Radbug, whose numbers are the same, leaves too (" + Say(told) + "; Radbug: " + Did(other) + ")");
                }
                // the older bar is a number somebody named before there was any of this: it acts there as it did
                Fresh();
                PartyRow leads = Ours("shagrat", "Shagrat", 3000, 396, DaleY);
                ILead(leads);
                Look();
                int old = Besiege(("withdraw_on_relief", 1), ("pull_back", 0.05));
                Until(() => Besieges(old), 3);
                Camp(leads, _me);
                Hours(3);
                Heads(Stands(Enemy("one", "Halbarad", 6000), 10), Dale);
                int went = Lifts(old, 3);
                Check(went == 1 && New(Said()).All(w => w.News != "pulled_back"), "besiege.withdraws: in a camp I lead an order's withdraw_on_relief goes on acting as before, at once (at look " + went + "; " + Did(old) + ")");
                // I come back in time
                Fresh();
                PartyRow i = Ours("shagrat", "Shagrat", 3000, 396, DaleY);
                ILead(i);
                Look();
                int run = Besiege(("pull_back", 1));
                Until(() => Besieges(run), 3);
                Camp(i, _me);
                Hours(3);
                Gone(i);
                Hours(4);   // without me, and nobody near
                Joins(i);
                _siege.Besieger = i.Id;
                Stands(Enemy("one", "Halbarad", 9000), 10);
                Check(Lifts(run, 10) == 0, "besiege.my-camp: I was gone for some hours and lead the camp again: nobody leaves it by himself again (" + Did(run) + ")");
                // I am in the camp and don't lead it
                Fresh();
                i = Ours("mine", "Me", 1000, 396, DaleY);
                ILead(i);
                Look();
                run = Besiege(("pull_back", 1));
                Until(() => Besieges(run), 3);
                Camp(_me, i);
                Hours(3);
                Stands(Enemy("one", "Halbarad", 3000), 10);
                int gone = Lifts(run, 5);
                Check(gone == 3, "besiege.my-camp: I am in the camp and Grishnakh leads it: his limit counts, and he pulls back at the third look (at look " + gone + "; " + Did(run) + ")");
                // the older question of who tells what stays as it is: none of this hangs on my being anywhere else in the world
                Fresh();
                ILead(Ours("mine", "Me", 1000, 100, 130));
                run = Camped(null, ("pull_back", 1));
                Stands(Enemy("one", "Halbarad", 3000), 10);
                gone = Lifts(run, 5);
                Check(gone == 3, "besiege.my-camp: I am far away, and the camp is Grishnakh's: his limit counts (at look " + gone + "; " + Did(run) + ")");
            }

            // ---------- a battle at our camp is told ----------

            private static List<SaferWord> Attacks(IEnumerable<SaferWord> all) => all.Where(w => w.News == "camp_attacked").ToList();

            /// <summary>Grishnakh's camp of 820 men, 1,000 strong, with Radbug's 380 men, 430 strong; Bard's 190, 240 strong, inside with a garrison of 700, 910 strong.</summary>
            private int Attackable(out PartyRow radbug, bool orders = true, string leadsFor = "orcs")
            {
                Fresh();
                _me.Faction = leadsFor;
                _me.Men = 820;
                radbug = Lord("radbug", "Radbug", leadsFor, 430, 396, DaleY);
                radbug.Men = 380;
                Put(radbug);
                _garrison = 910;
                _garrisonMen = 700;
                PartyRow bard = Enemy("in", "Bard", 240, DaleX, DaleY);
                bard.Men = 190;
                At(bard, DaleX, DaleY, Dale);
                Look();
                int id = orders ? Besiege() : 0;
                if (orders) { Also(radbug); Until(() => Besieges(id), 3); }
                Camp(_me, radbug);
                Hours(3);
                Said();
                return id;
            }

            private PartyRow Striker(string id, string name, int men, double strength) { PartyRow p = Enemy(id, name, strength, 399, 401); p.Men = men; return p; }

            private void Attacked(string what, List<SaferWord> told, string[] who, double[] ours, double[] theirs, string leader = Me)
            {
                string say = " (" + Say(told) + ")", text = told.Count == 1 ? told[0].Text : "";
                Check(Once(told, "camp_attacked", null, leader, Dale), "besiege.camp-attacked: " + what + ": the agent is told at once and once, as camp_attacked without a reason, of the camp's leader at Dale" + say);
                Check(who.Any(n => Names(text, n)), "besiege.camp-attacked: " + what + ": who attacks" + say);
                Check(Has(text, ours[0]) && Has(text, theirs[0]), "besiege.camp-attacked: " + what + ": the men of both sides, " + N(ours[0]) + " and " + N(theirs[0]) + say);
                Check(Has(text, ours[1], 2) && Has(text, theirs[1], 2), "besiege.camp-attacked: " + what + ": and their strength, " + N(ours[1]) + " and " + N(theirs[1]) + say);
            }

            private void CampAttacked()
            {
                double[] us = { 1200, 1430 };
                // enemies strike the camp
                int id = Attackable(out PartyRow radbug);
                PartyRow foe = Striker("one", "Halbarad", 1310, 1560);
                Fight("outside", foe);
                Hours(1);
                Attacked("Halbarad strikes the camp", Attacks(Said()), new[] { "Halbarad" }, us, new[] { 1310d, 1560 });
                Hours(6);
                PartyRow two = Striker("two", "Elladan", 300, 350);
                _atCamp.Attackers.Parties.Add(two.Id);
                _atCamp.Attackers.Healthy += 300;
                two.InBattle = true;
                Hours(20);
                Check(Attacks(Said()).Count == 0, "besiege.camp-attacked: that battle goes on for a day, and Elladan joins it: it isn't told again");
                // over, and another one
                two.InBattle = false;
                Fight(null, foe);
                At(foe, 440, 400);
                At(two, 440, 401);
                Hours(3);
                Check(Attacks(Said()).Count == 0, "besiege.camp-attacked: it is over: nothing is told of an attack");
                At(foe, 399, 401);
                Fight("outside", foe);
                Hours(1);
                Attacked("Halbarad strikes the camp a second time", Attacks(Said()), new[] { "Halbarad" }, us, new[] { 1310d, 1560 });
                // the defenders come out
                Attackable(out radbug);
                Fight("sally");
                Hours(1);
                List<SaferWord> told = Attacks(Said());
                Attacked("the defenders of Dale come out", told, new[] { "Bard", "defender", "garrison", "sall", "inside" }, us, new[] { 890d, 1150 });
                Hours(8);
                Check(Attacks(Said()).Count == 0, "besiege.camp-attacked: and not again while it is fought");
                // our own storm, and a relief that turns it
                Attackable(out radbug);
                Ready(700);
                Fight("storm");
                Hours(5);
                Check(Attacks(Said()).Count == 0, "besiege.camp-attacked: our own storm is fought for five hours: nothing is told of an attack");
                foe = Striker("one", "Halbarad", 1310, 1560);
                Fight("outside", foe);
                Hours(1);
                told = Attacks(Said());
                Attacked("Halbarad joins our storm, which becomes a battle outside the walls", told, new[] { "Halbarad" }, us, new[] { 2200d, 2710 });
                Hours(8);
                Check(Attacks(Said()).Count == 0, "besiege.camp-attacked: and not again while it is fought");
                // a camp I lead, and one whose lords hold no order
                Attackable(out radbug);
                ILead(_me);
                Fight("outside", Striker("one", "Halbarad", 1310, 1560));
                Hours(1);
                Attacked("Halbarad strikes a camp I lead", Attacks(Said()), new[] { "Halbarad" }, us, new[] { 1310d, 1560 });
                Attackable(out radbug, orders: false);
                Fight("outside", Striker("one", "Halbarad", 1310, 1560));
                Hours(1);
                Check(Attacks(Said()).Count == 1, "besiege.camp-attacked: Halbarad strikes a camp of ours whose lords hold no order: told all the same");
                // somebody else's camp, and a battle that isn't at the camp
                Attackable(out radbug, orders: false, leadsFor: "dg");
                Fight("outside", Striker("one", "Halbarad", 1310, 1560));
                Hours(4);
                Check(Attacks(Said()).Count == 0, "besiege.camp-attacked: Halbarad strikes Dol Guldur's camp, an ally's: nothing is told of it as ours");
                Besieged(1113);
                PartyRow at = _parties[0], other = _parties[1];
                At(_me, 102, 102);
                foreach (PartyRow p in new[] { _me, at, other }) p.InBattle = true;
                _battles.Add(new BattleRow
                {
                    Key = Me + "@" + _hour, Kind = "siege_outside", X = 101, Y = 102, StartHours = _hour, Attackers = new BattleSideRow { Leader = Me, Faction = "orcs", Healthy = 1113, Parties = { Me } }, Defenders = new BattleSideRow { Leader = at.Id, Faction = "player_k", Healthy = 1013, Parties = { at.Id, other.Id } }
                });
                Relieve(_me);
                Hours(4);
                Check(Attacks(Said()).Count == 0, "besiege.camp-attacked: we strike the enemy's camp before Orc Castle: that is no attack on a camp of ours");
                Attackable(out radbug);
                PartyRow muzgash = Ours("muzgash", "Muzgash", 500, 440, 440);
                foe = Enemy("one", "Halbarad", 900, 441, 440);
                muzgash.InBattle = foe.InBattle = true;
                _battles.Add(new BattleRow
                {
                    Key = foe.Id + "@" + _hour, Kind = "field", X = 440, Y = 440, StartHours = _hour, Attackers = new BattleSideRow { Leader = foe.Id, Faction = "player_k", Healthy = 900, Parties = { foe.Id } }, Defenders = new BattleSideRow { Leader = muzgash.Id, Faction = "orcs", Healthy = 500, Parties = { muzgash.Id } }
                });
                Hours(4);
                Check(Attacks(Said()).Count == 0, "besiege.camp-attacked: Halbarad fights Muzgash in the field, far from the camp: nothing is told of an attack on it");
                // a save and a load in the middle, the storm's too
                foreach (bool storm in new[] { false, true })
                {
                    Attackable(out radbug);
                    if (storm) { Ready(700); Fight("storm"); Hours(2); }
                    foe = Striker("one", "Halbarad", 1310, 1560);
                    Fight("outside", foe);
                    Hours(2);
                    int before = Attacks(Said()).Count;
                    for (int k = 0; k < 3; k++) { SaveAndLoad(); Hours(2); }
                    int later = Attacks(Said()).Count;
                    Check(before == 1 && later == 0, "besiege.camp-attacked: " + (storm ? "a relief has turned our storm" : "the camp has been struck") + ", and while it is fought the game is saved and loaded three times: told once in all (" + before + ", then " + later + ")");
                }
            }

            // ---------- besiege: hunger ----------

            private void SiegeHungry()
            {
                foreach (var (what, food, home, way, goes) in new[]
                {
                    ("two days of food, a day's way and one day to spare: exactly enough", 2, 1d, 24d, false), ("just more than enough", 2, 1, 22.4, false), ("just less than enough", 2, 1, 25.6, true),
                    ("no food at all and food_home 0", 0, 0, 12, false), ("no food at all and food_home 0.1", 0, 0.1, 12, true), ("five days to spare asked for and five days of food for half a day's way", 5, 5, 12, true), ("five days to spare and six days of food for half a day's way", 6, 5, 12, false),
                    ("one day of food for half a day's way, half a day less than asked", 1, 1, 12, true)
                })
                {
                    Fresh();
                    int id = Camped(Patrol, null, home == 0 ? S() : S(("food_home", home)));
                    double got = WestIs(way);
                    Said();
                    Food(_me, food);
                    int n = Lifts(id, 1);
                    List<SaferWord> told = Mine(Said());
                    if (goes)
                    {
                        Check(n == 1 && Withdraws(id, West), "besiege.hungry-goes: " + what + " (" + food + " days, " + N(got) + " hours to West Keep, food_home " + N(home) + "): he lifts his siege and goes home to West Keep (" + Did(id) + ")");
                        Check(Once(told, "hungry_home", null, Me, Dale) && Names(told[0].Text, "Grishnakh"), "besiege.hungry-goes: the agent is told once, as hungry_home, without a reason (" + Say(told) + ")");
                    }
                    else Check(n == 0 && told.Count == 0, "besiege.food-home: " + what + " (" + food + " days, " + N(got) + " hours to West Keep, food_home " + N(home) + "): he stays, and nothing is told of going home (" + Did(id) + "; " + Say(told) + ")");
                }
                // to the end, as when he withdraws
                Fresh();
                int run = Camped(Patrol, null, S(("food_home", 1)));
                Said();
                Food(_me, 1);
                Hours(1);
                bool went = Withdraws(run, West);
                Gone(_me);
                Hours(8, () => At(_me, _me.X - 3, DaleY));
                At(_me, _westX, DaleY, West);
                Hours(2);
                Check(went && OnGuard(run) == West && !Hands(run, "patrol"), "besiege.hungry-goes: once inside West Keep he goes on guard there, and his next order doesn't start (" + Did(run) + ")");
                Hours(12);
                Check(Mine(Said()).Count == 1, "besiege.hungry-goes: told once in all, though he is as hungry as before");
                // he stays even without any
                Fresh();
                run = Camped();
                Food(_me, 0);
                int left = Lifts(run, 30);
                Check(left == 0 && Mine(Said()).Count == 0, "besiege.food-home: without the option he stays for thirty hours without any food (left at look " + left + ")");
                // on his way there it does nothing: only a camp is left for hunger
                var did = new List<string>[2];
                for (int k = 0; k < 2; k++)
                {
                    Fresh(376);
                    Food(_me, 1);
                    run = k == 0 ? Besiege() : Besiege(("food_home", 3));
                    did[k] = Lays(run, 14, camp: false);
                }
                Check(did[0].SequenceEqual(did[1]) && Mine(Said()).Count == 0, "besiege.hungry-goes: on his march to Dale food_home changes nothing (" + string.Join("; ", did[1].Distinct()) + " against " + string.Join("; ", did[0].Distinct()) + ")");
                // each by his own food; the leader goes, another leads
                foreach (var (mine, his, third) in new[] { (1, 9, 1), (9, 1, 9), (1, 1, 1) })
                {
                    Fresh();
                    PartyRow radbug = Ours("radbug", "Radbug", 900, 396, DaleY), muzgash = Ours("muzgash", "Muzgash", 800, 396, DaleY);
                    Look();
                    int b = Also(radbug, ("food_home", 1)), c = Also(muzgash, ("food_home", 1)), a = Besiege(("food_home", 1));
                    Until(() => Besieges(a) && Besieges(b) && Besieges(c), 3);
                    Camp(_me, radbug, muzgash);
                    Hours(3);
                    Said();
                    Food(_me, mine);
                    Food(radbug, his);
                    Food(muzgash, third);
                    Hours(1);
                    bool[] stays = { Besieges(a), Besieges(b), Besieges(c) }, should = { mine > 2, his > 2, third > 2 };
                    Gone(new[] { _me, radbug, muzgash }.Where((p, k) => !stays[k]).ToArray());
                    Hours(8);
                    bool[] later = { Besieges(a), Besieges(b), Besieges(c) };
                    List<SaferWord> told = Mine(Said());
                    string[] gone = new[] { "Grishnakh", "Radbug", "Muzgash" }.Where((x, k) => !should[k]).ToArray();
                    Check(stays.SequenceEqual(should) && later.SequenceEqual(should), "besiege.hungry-goes: Grishnakh, who leads the camp, has food for " + mine + " days, Radbug for " + his + ", Muzgash for " + third + ", each with food_home 1: " + (gone.Length == 3 ? "all go home" : string.Join(" and ", gone) + (gone.Length == 1 ? " goes" : " go") + " home, the others stay")
                          + " (stay at once: " + string.Join(", ", stays) + "; eight hours later: " + string.Join(", ", later) + ")");
                    Check(told.Count > 0 && told.Count <= gone.Length && told.All(w => w.News == "hungry_home" && !(w.Party == _me.Id && should[0]) && !(w.Party == radbug.Id && should[1]) && !(w.Party == muzgash.Id && should[2])) && told.Select(w => w.Party).Distinct().Count() == told.Count && gone.All(g => told.Any(w => Names(w.Text, g))), "besiege.hungry-goes: each who went is told of, once (" + Say(told) + ")");
                }
                // one in another's army goes when his leader goes
                Fresh();
                PartyRow rides = Ours("muzgash", "Muzgash", 800, 396, DaleY);
                Look();
                int army = Also(rides, ("food_home", 3));
                run = Besiege(("food_home", 1));
                Until(() => Besieges(run), 3);
                Camp(_me, rides);
                _me.ArmyLeader = rides.ArmyLeader = Me;
                rides.Attached = true;
                Hours(3);
                Said();
                int moved = By(army).Count();
                Food(rides, 0);
                Hours(4);
                bool with = Besieges(run) && By(army).Count() == moved && Mine(Said()).Count == 0;
                Food(_me, 1);
                Hours(1);
                Check(with && Withdraws(run, West), "besiege.hungry-goes: Muzgash marches in Grishnakh's army without any food: he stays as long as his leader does, and goes when he goes (" + (with ? "" : "left by himself; ") + Did(run) + ")");
                // both at once: he leaves once, and is told of once
                Fresh();
                run = Camped(null, ("food_home", 1), ("pull_back", 1));
                Said();
                Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(2);
                Food(_me, 0);
                Hours(6);
                Check(Withdraws(run, West) && Mine(Said()).Count == 1, "besiege.hungry-goes: his food is gone in the hour his limit is met: he leaves once, and one message tells it (" + Did(run) + ")");
            }

            private void SiegeGrain()
            {
                // a day of food for half a day's way, one day more asked for: half a day is missing
                foreach (var (what, due, stays) in new (string, (int, double)[], bool)[]
                {
                    ("50 sacks come in 10 hours", new[] { (50, 10d) }, true), ("50 sacks come in 22 hours, before his food is gone", new[] { (50, 22d) }, true), ("50 sacks come in 27 hours, after his food is gone", new[] { (50, 27d) }, false),
                    ("3 sacks come in 10 hours, a third of a day", new[] { (3, 10d) }, false), ("8 sacks come in 10 hours, most of a day", new[] { (8, 10d) }, true), ("two loads of 4 sacks each come in 5 and 10 hours", new[] { (4, 5d), (4, 10d) }, true), ("none is on its way", new (int, double)[0], false)
                })
                {
                    Fresh();
                    int id = Camped(null, ("food_home", 1));
                    WestIs(12);
                    Said();
                    Food(_me, 1);
                    bool knows = SaferNew.Grain(_me, due.Select(d => (d.Item1, _hour + d.Item2)).ToArray());
                    int n = Lifts(id, 2);
                    Check(knows && n == (stays ? 0 : 1), "besiege.hungry-grain: a day of food where a day and a half is needed, and " + what + ": he " + (stays ? "stays" : "goes home") + " (" + (knows ? "" : "the code knows nothing of grain on its way; ") + "at look " + n + "; " + Did(id) + ")");
                }
                foreach (bool back in new[] { true, false })
                {
                    Fresh();
                    int id = Camped(null, ("food_home", 1));
                    WestIs(12);
                    Said();
                    Food(_me, 1);
                    bool knows = SaferNew.Grain(_me, (50, _hour + 10));
                    int before = Lifts(id, 6);
                    SaferNew.Grain(_me);
                    if (!back) Food(_me, 6);
                    int n = Lifts(id, 3);
                    Check(knows && before == 0 && n == (back ? 1 : 0), "besiege.hungry-grain: 50 sacks were on their way to him, and then " + (back ? "they turn back: it no longer counts, and he goes home in the next hour" : "they are there: he stays") + " (" + (before > 0 ? "left before; " : "") + "at look " + n + "; " + Did(id) + ")");
                }
                // somebody else's grain isn't his
                Fresh();
                PartyRow radbug = Ours("radbug", "Radbug", 900, 396, DaleY);
                Look();
                int b = Also(radbug, ("food_home", 1)), a = Besiege(("food_home", 1));
                Until(() => Besieges(a) && Besieges(b), 3);
                Camp(_me, radbug);
                Hours(3);
                WestIs(12);
                Food(_me, 1);
                Food(radbug, 1);
                bool known = SaferNew.Grain(radbug, (50, _hour + 10));
                Hours(1);
                Check(known && !Besieges(a) && Besieges(b), "besiege.hungry-grain: grain is on its way to Radbug, none to Grishnakh, both short of food: Grishnakh goes, Radbug stays (" + Did(a) + " / " + Did(b) + ")");
            }

            // ---------- besiege: what is told ----------

            private void SiegeTold()
            {
                foreach (string reason in new[] { "near", "relief" })
                {
                    Fresh();
                    _garrison = reason == "near" ? 340 : 840;
                    _militia = 120;
                    int id = Camped(null, ("pull_back", reason == "near" ? 1.4 : 2.3));
                    PartyRow inside = Enemy("in", "Bard", 210, DaleX, DaleY), a = Enemy("one", "Halbarad", 730), b = Enemy("two", "Elladan", 640), c = Enemy("three", "Elrohir", 560), unseen = Enemy("four", "Thranduil", 5000);
                    At(inside, DaleX, DaleY, Dale);
                    At(a, 418, 400.5, reason == "near" ? Lake : null);   // the nearest of them, inside Esgaroth or beside it
                    Off(b, 12);
                    Off(c, 17);
                    b.Men = 611;
                    c.Men = 533;
                    a.Men = 707;
                    if (reason == "relief") foreach (PartyRow p in new[] { a, b, c }) Heads(p, Dale);
                    Hide(unseen);
                    Off(unseen, 6);
                    double hours = Now().HoursTo(a, DaleX, DaleY);
                    int n = Lifts(id, 4);
                    List<SaferWord> told = Mine(Said());
                    string text = told.Count == 1 ? told[0].Text : "";
                    string say = Say(told);
                    Check(n == 3 && Once(told, "pulled_back", reason, Me, Dale), "besiege.pulls-back-told: three enemy lords with 1,930 " + (reason == "near" ? "stand" : "come") + " within a day of our 1,000: told once, as pulled_back, " + reason + " (at look " + n + "; " + say + ")");
                    Check(Counts(text, 3) && Has(text, 1851), "besiege.pulls-back-told: how many lords and men were counted: 3 with 1,851 men (" + say + ")");
                    Check(Has(text, 1930) && Share(text, 1930, 1000), "besiege.pulls-back-told: their 1,930 beside our side's 1,000 (" + say + ")");
                    Check(Names(text, "Halbarad") && When(text, hours, _hour), "besiege.pulls-back-told: the nearest of them, Halbarad, with his " + N(hours) + " hours (" + say + ")");
                    Check(Names(text, "Esgaroth"), "besiege.pulls-back-told: and where he stands, by Esgaroth (" + say + ")");
                    double all = _garrison + 120 + 210;
                    Check(Has(text, all) || (Has(text, _garrison) && Has(text, 210)), "besiege.pulls-back-told: the defenders apart, " + N(all) + " (" + say + ")");
                    Check(!Has(text, 1930 + all), "orders.reach-defenders: they aren't added to those within reach (" + say + ")");
                    Check(Names(text, "West Keep"), "besiege.pulls-back-told: and where our lord goes, West Keep (" + say + ")");
                    Check(text != "" && !Names(text, "Thranduil") && !Has(text, 5000) && !Has(text, 6930), "besiege.pulls-back-told: nothing of Thranduil's 5,000, whom nobody of ours has seen (" + say + ")");
                    Gone(_me);
                    Hours(10, () => At(_me, Math.Max(_westX + 1, _me.X - 3), DaleY));
                    Check(Mine(Said()).Count == 0, "besiege.pulls-back-told: it isn't told again on his way");
                }
                // an enemy nobody sees neither lifts a siege nor is told
                Fresh();
                int run = Camped(null, ("pull_back", 1));
                PartyRow hidden = Enemy("one", "Thranduil", 5000);
                Hide(hidden);
                Off(hidden, 8);
                Check(Lifts(run, 8) == 0 && Mine(Said()).Count == 0, "orders.within-reach: 5,000 eight hours away whom nobody of ours has ever seen: he stays, and nothing is told (" + Did(run) + ")");
                // one seen a while ago still counts for a day, as if he hadn't moved, and not after it
                Fresh();
                run = Camped(null, ("pull_back", 1));
                hidden = Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(1);
                Hide(hidden);
                int n2 = Lifts(run, 4);
                Check(n2 == 2, "orders.reach-seen: he was seen for an hour and then no more: he still counts, and the limit is met at the third look (" + n2 + " looks after he was lost; " + Did(run) + ")");
                Fresh();
                run = Camped(null, ("pull_back", 0));
                hidden = Stands(Enemy("one", "Halbarad", 1500), 10);
                Hours(1);
                Hide(hidden);
                Hours(26);
                Adjust(run, ("pull_back", 1));
                Check(Lifts(run, 6) == 0, "orders.reach-seen: seen last more than a day ago he no longer counts (" + Did(run) + ")");
            }

            // ---------- besiege: by chance ----------

            /// <summary>
            /// Some hundred sieges with enemies who come and go, food that runs out and grain that is due, against a small reckoning of my own: the first look at which the limit has been reached three times
            /// running, or his food is short of the way home and the days asked for.
            /// </summary>
            private void SiegeChance()
            {
                int wrong = 0, limits = 0, hungry = 0, stayed = 0;
                string first = null;
                for (int k = 0; k < 160; k++)
                {
                    Fresh();
                    double limit = Pick(0, 0.5, 0.8, 1, 1.5, 2.5), near = Pick(8, 24, 24, 48), home = Pick(0, 0, 0, 0.5, 1, 2);
                    Is(_me, 600 + 100 * _rnd.Next(12));
                    PartyRow radbug = _rnd.Next(2) == 0 ? Ours("radbug", "Radbug", 300 + 100 * _rnd.Next(10), 396, DaleY) : null;
                    int id = Camped(radbug == null ? null : new[] { radbug }, ("pull_back", limit), ("near_hours", near), ("food_home", home));
                    double way = WestIs(12) / 24, ours = _me.Strength + (radbug?.Strength ?? 0);
                    var foes = Enumerable.Range(0, 1 + _rnd.Next(3)).Select(j => Enemy("e" + j, new[] { "Halbarad", "Elladan", "Elrohir" }[j], 300 + 50 * _rnd.Next(30))).ToList();
                    foreach (PartyRow f in foes) Off(f, 100);
                    double inReach = near == 8 ? 6 : near * 0.75, outOfReach = near + 7;
                    int running = 0, expected = 0, got = 0, days = 9;
                    string why = null;
                    var told = new List<SaferWord>();
                    for (int h = 1; h <= 12; h++)
                    {
                        foreach (PartyRow f in foes)
                            if (h == 1 || _rnd.Next(4) == 0) Off(f, _rnd.Next(5) < 3 ? inReach : outOfReach);
                        double there = foes.Where(f => Now().HoursTo(f, DaleX, DaleY) < near).Sum(f => f.Strength), share = there / ours;
                        if (limit > 0 && Math.Abs(share - limit) < 0.1 * limit)   // too close to the limit to be sure of: everybody goes away
                        {
                            foreach (PartyRow f in foes) Off(f, outOfReach);
                            share = 0;
                        }
                        if (_rnd.Next(12) == 0) days = _rnd.Next(4);
                        if (home > 0 && Math.Abs(days - way - home) < 0.08) days = 9;   // too close to be sure of: the way takes longer by night
                        Food(_me, days);
                        running = limit > 0 && share >= limit ? running + 1 : 0;
                        if (expected == 0 && running == 3) { expected = h; why = "pulled_back"; limits++; }
                        else if (expected == 0 && home > 0 && days - way < home) { expected = h; why = "hungry_home"; hungry++; }
                        Hours(1);
                        if (got == 0 && !Besieges(id)) got = h;
                        if (got > 0 || expected > 0) break;
                    }
                    told = Mine(Said());
                    if (expected == 0) stayed++;
                    if (got == expected && (expected == 0 ? told.Count == 0 : told.Count == 1 && told[0].News == why)) continue;
                    wrong++;
                    first = first ?? "case " + k + ": pull_back " + N(limit) + ", near_hours " + N(near) + ", food_home " + N(home) + ", ours " + N(ours) + ": left at look " + got + " where " + expected + " (" + (why ?? "stays") + ") was meant; " + Say(told);
                }
                Check(wrong == 0, "orders.limit-met and besiege.hungry-goes: 160 sieges by chance, with enemies who come and go and food that runs out, end at the look they should (" + limits + " by the limit, " + hungry + " for hunger, " + stayed + " not at all): " + wrong + " don't" + (first == null ? "" : "; the first, " + first));
            }

            private double Pick(params double[] of) => of[_rnd.Next(of.Length)];

            // ---------- relieve ----------

            /// <summary>
            /// Orc Castle is besieged by Elladan and Elrohir; inside are its garrison and, if any, Muzgash; Grishnakh stands a third of a day's ride away. The defenders come out when they and he are over
            /// one and a half times the enemies there.
            /// </summary>
            private PartyRow Besieged(double relief, double camp = 1013, double inside = 307, double garrison = 600)
            {
                Empty();
                _orcGarrison = garrison;
                _camp = "p_sieger";
                foreach (PartyRow e in new[] { Enemy("sieger", "Elladan", camp - 393, 101, 102), Enemy("sieger2", "Elrohir", 393, 101, 101) }) { e.Besieging = e.TargetSettlement = Orc; e.Doing = "BesiegeSettlement"; }
                if (inside > 0)
                {
                    PartyRow m = Ours("in", "Muzgash", inside, OrcX, OrcY);
                    At(m, OrcX, OrcY, Orc);
                    m.FoodItems = 0;   // what he carries would last those inside as well
                    m.FoodEats = 0;
                }
                return _me = Ours("me", "Grishnakh", relief, 125, 100);
            }

            private int Relieve(PartyRow lord, params (string Name, double Value)[] settings) => Give(Order("relieve", lord, Orc, null, null, settings));
            private bool Strikes(int id) => By(id).Any(m => m.Verb == "engage");
            private PartyRow North(PartyRow p, double hours) { Heads(p, null); Off(p, hours, OrcX, OrcY, 0, 1); return p; }
            /// <summary>What was told of the limit itself: neither a question nor what another unit tells of.</summary>
            private static List<SaferWord> Other(IEnumerable<SaferWord> all) => all.Where(w => w.News != "relief_asks" && w.News != "not_begun" && w.News != "lord_lost").ToList();

            private void RelieveHeld()
            {
                // by his other bar he is strong enough from the fifth hour on: 2,020 with those inside against a camp of 1,013. Theoden's 1,400 stand 14 hours away, too far to join the battle
                foreach (var (limit, near, theoden, holds) in new[] { (1d, 24d, true, true), (1.4, 24, true, false), (0, 24, true, false), (1, 10, true, false), (0.42, 24, false, true), (0.6, 24, false, false) })
                {
                    PartyRow r = Besieged(1113), t = null;
                    if (theoden) t = North(Enemy("theoden", "Theoden", 1400), 14);
                    int id = Relieve(r, ("strike_at", 4), ("pull_back", limit), ("near_hours", near));
                    Said();
                    Hours(4);
                    bool waited = !Strikes(id);
                    Adjust(id, ("strike_at", 1));
                    Hours(2);
                    bool soon = Strikes(id);
                    Hours(6);
                    List<SaferWord> told = Other(Said());
                    double reach = theoden ? 2413 : 1013;
                    string who = theoden ? "the camp's 1,013 and Theoden's 1,400" : "the camp's 1,013 alone";
                    string set = "pull_back " + N(limit) + (near == 24 ? "" : " and near_hours " + N(near));
                    if (holds)
                    {
                        Check(waited && !Strikes(id) && Goes(id), "relieve.held-by-limit: our side has 2,020, twice the camp, but " + who + " within a day are at least " + set + " of it: he doesn't set out (" + Did(id) + ")");
                        Check(told.Count == 1 && told[0].News == null && told[0].Party == Me && Share(told[0].Text, reach, 2020), "relieve.held-by-limit: the agent is told once, with the " + N(reach) + " against our 2,020 (" + Say(told) + ")");
                        if (t == null) continue;
                        Off(t, 60, OrcX, OrcY, 0, 1);
                        Hours(1);
                        Check(Strikes(id), "relieve.held-by-limit: Theoden is gone, and the limit is met no longer: he sets out at that look (" + Did(id) + ")");
                    }
                    else Check(waited && soon, "relieve.pull-back: our side has 2,020, twice the camp, and with " + set + " " + who + " don't hold him: he sets out as soon as his other bar lets him (" + (waited ? "" : "too early; ") + Did(id) + ")");
                }
                // from the first look on, however strong he is by the other bar
                foreach (var (limit, holds) in new[] { (1d, true), (1.4, false), (0.42, true) })
                {
                    PartyRow r = Besieged(1113), t = North(Enemy("theoden", "Theoden", 1400), 14);
                    int id = Relieve(r, ("pull_back", limit));
                    bool atOnce = Strikes(id);
                    Hours(5);
                    List<SaferWord> told = Other(Said());
                    if (!holds) { Check(atOnce, "relieve.pull-back: strong enough at the first look, with pull_back 1.4 against 119%: he sets out at once (" + Did(id) + ")"); continue; }
                    Check(!atOnce && !Strikes(id) && Goes(id), "relieve.held-by-limit: strong enough at the first look, 2,020 against a camp of 1,013, with pull_back " + N(limit) + " against 119%: he doesn't set out, from the first look on (" + Did(id) + ")");
                    Check(told.Count(w => Share(w.Text, 2413, 2020)) == 1 && told.Count <= 2, "relieve.held-by-limit: and the agent is told of it once in the first five hours, with the numbers (" + Say(told) + ")");
                    if (limit < 1) continue;
                    Off(t, 60, OrcX, OrcY, 0, 1);
                    Hours(1);
                    Check(Strikes(id), "relieve.held-by-limit: Theoden is gone, and the share is under the limit: he sets out at that very look (" + Did(id) + ")");
                }
                // it holds him by each look alone: reached, not reached, reached
                PartyRow g = Besieged(413);
                PartyRow host = North(Enemy("theoden", "Theoden", 1400), 14);
                int run = Relieve(g, ("pull_back", 1));
                Hours(2);
                North(host, 60);
                Hours(2);
                North(host, 14);
                Is(g, 1113);
                Hours(1);
                bool one = Strikes(run);
                Hours(3);
                Check(!one && !Strikes(run), "relieve.held-by-limit: he grows strong enough in the very hour Theoden comes back within reach: that one look is enough to hold him (" + Did(run) + ")");
                // told in the hour in which only the limit holds him, not while he is too weak anyway, and never again
                g = Besieged(1113);
                host = North(Enemy("theoden", "Theoden", 1400), 14);
                run = Relieve(g, ("strike_at", 4), ("pull_back", 1));
                Said();
                Hours(5);
                List<SaferWord> weak = Other(Said());
                Adjust(run, ("strike_at", 1));
                Hours(4);
                List<SaferWord> strong = Other(Said());
                Adjust(run, ("strike_at", 4));
                North(host, 60);
                Hours(2);
                North(host, 14);
                Hours(2);
                Adjust(run, ("strike_at", 1));
                Hours(4);
                List<SaferWord> later = Other(Said());
                Check(weak.Count == 0, "relieve.held-by-limit: too weak by his own bar and his limit reached: nothing is told of the limit (" + Say(weak) + ")");
                Check(strong.Count == 1 && Share(strong[0].Text, 2413, 2020), "relieve.held-by-limit: strong enough by his own bar, and only the limit holds him: told once (" + Say(strong) + ")");
                Check(later.Count == 0 && !Strikes(run), "relieve.held-by-limit: the share falls while he is too weak and rises again, and then only the limit holds him once more: it isn't told a second time (" + Say(later) + "; " + Did(run) + ")");
                // until his time is up
                g = Besieged(1113);
                North(Enemy("theoden", "Theoden", 1400), 14);
                run = Give(Order("relieve", g, Orc, null, Patrol, S(("pull_back", 1), ("wait_hours", 12))));
                Hours(11);
                bool still = Goes(run) && !Strikes(run);
                Hours(2);
                Check(still && !Strikes(run) && End(run) == "fail" && OnGuard(run) != null && OnGuard(run) != Orc && !Hands(run, "patrol"), "relieve.gives-up: held by his limit he waits on until his 12 hours are up, then gives up as before: on guard elsewhere, and his next order doesn't start (" + (still ? "" : "didn't wait; ") + Did(run) + ")");
                // once he has set out he doesn't turn back
                g = Besieged(1113);
                run = Relieve(g, ("pull_back", 1));
                bool set2 = Strikes(run);
                North(Enemy("theoden", "Theoden", 8000), 5);
                Said();
                Hours(4);
                At(g, 114, 100);
                Hours(5);
                List<SaferWord> more = Other(Said());
                Check(set2 && Last(run).Verb == "engage" && Goes(run) && By(run).Skip(By(run).ToList().FindIndex(m => m.Verb == "engage")).All(m => m.Verb == "engage"), "relieve.no-turning-back: he has set out, and then 9,013 are within reach, far over his limit: he rides on (" + Did(run) + ")");
                Check(more.Count == 0, "relieve.held-by-limit: and nothing is told of a limit that no longer counts (" + Say(more) + ")");
                // one nobody has seen holds nobody
                g = Besieged(1113);
                PartyRow unseen = North(Enemy("theoden", "Theoden", 5000), 14);
                Hide(unseen);
                run = Relieve(g, ("strike_at", 4), ("pull_back", 1));
                Hours(4);
                Adjust(run, ("strike_at", 1));
                Hours(2);
                Check(Strikes(run) && Said().All(w => !Names(w.Text, "Theoden")), "relieve.held-by-limit: 5,000 whom nobody of ours has ever seen don't hold him, and nothing is told of them (" + Did(run) + ")");
            }

            /// <summary>
            /// Grishnakh's 413 and Radbug's 311 wait side by side for the siege of Orc Castle to be broken, Gorbag's 800 forty-five hours away for the same; Halbarad's 300 head for it and need seventy. The 350
            /// inside don't come out for less than 1,520 in all. Inside is food for six days.
            /// </summary>
            private int[] Waiting(params (string Name, double Value)[] settings)
            {
                PartyRow g = Besieged(413, 1013, 150, 200), radbug = Ours("radbug", "Radbug", 311, 126, 101), gorbag = Ours("gorbag", "Gorbag", 800, 250, 100);
                _food = 120;
                Off(gorbag, 45, OrcX, OrcY, 1, 0);
                PartyRow late = Enemy("late", "Halbarad", 300);
                Off(late, 70, OrcX, OrcY, 0, -1);
                Heads(late, Orc);
                Look();
                return new[] { Relieve(g, settings), Relieve(radbug, settings), Relieve(gorbag, settings) };
            }

            /// <summary>The facts of the line a waiting relief asks with, one by one (relieve.asks).</summary>
            private void AsksLine(string entry, SaferWord w, double theirs, double[] sides, bool missing, double days, params (string Name, double Hours)[] comers)
            {
                string text = w?.Text ?? "", say = " (" + (w == null ? "told nothing" : text) + ")";
                double ours = sides.FirstOrDefault(o => Has(text, o) && (Has(text, theirs - o) || Has(text, 100 * o / theirs) || Has(text, 100 * theirs / o) || Has(text, 100 * (theirs - o) / theirs) || Has(text, o / theirs, 0.011) || Has(text, theirs / o, 0.011)));
                Check(Has(text, theirs), entry + ": it names their side, " + N(theirs) + say);
                Check(sides.Any(o => Has(text, o)), entry + ": and ours, all its lords together, " + N(sides[0]) + say);
                if (missing) Check(ours > 0, entry + ": and what is missing, as a strength or a share, such as " + N(theirs - sides[0]) + say);
                Check(Has(text, days, 1), entry + ": and how long the food inside lasts, about " + N(days) + " days" + say);
                foreach ((string name, double hours) in comers)
                    Check(Names(text, name) && When(text, hours, _hour, Math.Max(2.5, hours * 0.08)), entry + ": and that " + name + " could still come, in about " + N(Math.Round(hours)) + " hours" + say);
            }

            private void RelieveAsks()
            {
                foreach (int ask in new[] { 0, 24, 10 })   // 0 here: the option isn't named, and its usual 24 hold
                {
                    int[] ids = ask == 0 ? Waiting() : Waiting(("ask_hours", ask));
                    int every = ask == 0 ? 24 : ask;
                    Said();
                    var asked = new List<(int Look, SaferWord Word)>();
                    for (int h = 1; h <= (every == 24 ? 70 : 38); h++)
                    {
                        Hours(1);
                        foreach (SaferWord w in Of(Said(), "relief_asks")) asked.Add((h, w));
                        if (asked.Count == 1 && asked[0].Look == h && ask != 24)
                        {
                            SaferWord w = asked[0].Word;
                            Check(w.Reason == "waited" && w.Place == Orc && ids.Any(id => Run(id)?.Order.Party == w.Party), "contract Messages: it is asked as relief_asks, waited, of one of those lords at Orc Castle (" + Say(new[] { w }) + ")");
                            Check(Names(w.Text, "Grishnakh", "Radbug", "Gorbag"), "relieve.asks: one line for all the lords who wait to break that siege: Grishnakh, Radbug and Gorbag (" + w.Text + ")");
                            World now = Now();
                            AsksLine("relieve.asks", w, 1013, new[] { 1524d, 1874 }, false, 6, ("Gorbag", now.HoursFor(now.Party("p_gorbag"), Orc)), ("Halbarad", now.HoursFor(now.Party("p_late"), Orc)));
                        }
                    }
                    string looks = string.Join(", ", asked.Select(a => a.Look));
                    int times = every == 24 ? 2 : 3;
                    Check(asked.Count == times && Enumerable.Range(0, times).All(k => Math.Abs(asked[k].Look - every * (k + 1)) <= (k == 0 ? 0 : 1)), "relieve.ask-hours: " + (ask == 0 ? "without the option" : "with ask_hours " + ask) + " the agent is asked when three lords have waited " + every + " hours, and again after as long, each time in one line ("
                          + (looks == "" ? "never asked" : "asked at the looks " + looks) + ")");
                    if (every == 24)
                    {
                        Hours(4);
                        Check(ids.All(id => End(id) == "fail"), "relieve.gives-up: and when their whole 72 hours are up they give up, as before (" + string.Join(" / ", ids.Select(Did)) + ")");
                    }
                }
                int[] all = Waiting(("ask_hours", 0));
                Said();
                Hours(60);
                Check(Of(Said(), "relief_asks", "waited").Count == 0, "relieve.ask-hours: with ask_hours 0 the agent isn't asked for sixty hours of waiting");
                // the answer is a changed number
                all = Waiting(("ask_hours", 10));
                Hours(11);
                int first = Of(Said(), "relief_asks", "waited").Count;
                foreach (int id in all) Adjust(id, ("strike_at", 0.6));
                Hours(2);
                Check(first == 1 && Strikes(all[0]) && Strikes(all[1]), "relieve.asks: asked, the agent lowers their bar to 0.6 times: Grishnakh and Radbug, 724 against 1,013, set out (" + first + " asked; " + Did(all[0]) + " / " + Did(all[1]) + ")");
                all = Waiting(("ask_hours", 10), ("wait_hours", 20));
                Hours(11);
                foreach (int id in all) Adjust(id, ("wait_hours", 60));
                Hours(14);
                Check(all.All(Goes), "relieve.asks: asked, the agent lets them wait longer: they don't give up after the old 20 hours (" + string.Join(" / ", all.Select(Did)) + ")");
                // he who is struck off by the siege's end isn't asked for
                all = Waiting(("ask_hours", 10));
                Said();
                Hours(8);
                _camp = null;
                _parties.RemoveAll(p => p.Besieging == Orc);
                Hours(6);
                Check(Of(Said(), "relief_asks").Count == 0, "relieve.asks: the siege is over before the ten hours are: nobody is asked");
                // the siege begins later: only then he waits for strength
                all = Waiting(("ask_hours", 10));
                foreach (int id in all) Runner.Ended(id, "test over");
                List<PartyRow> camp = _parties.Where(p => p.Besieging == Orc).ToList();
                _camp = null;
                _parties.RemoveAll(camp.Contains);
                Hours(1);
                all = new[] { Relieve(_me, ("ask_hours", 10)), Relieve(_parties.First(p => p.Id == "p_gorbag"), ("ask_hours", 10)) };
                Hours(7);
                _camp = "p_sieger";
                _parties.InsertRange(0, camp);
                Said();
                Hours(9);
                int early = Of(Said(), "relief_asks", "waited").Count;
                Hours(3);
                Check(early == 0 && Of(Said(), "relief_asks", "waited").Count == 1, "relieve.ask-hours: the siege begins 7 hours after the order: the ten hours of waiting for strength are counted from there (" + early + " asked too early)");
            }

            private void RelieveOutOfReach()
            {
                // nobody else is sent: 413 where 1,013 are needed
                PartyRow g = Besieged(413, 1013, 150, 200);
                _food = 120;
                int id = Relieve(g);
                int at0 = Of(Said(), "relief_asks").Count;
                Hours(2);
                List<SaferWord> told = Of(Said(), "relief_asks");
                Hours(14);
                int more = Of(Said(), "relief_asks", "out_of_reach").Count;
                Check(at0 == 0 && told.Count == 1 && told[0].Reason == "out_of_reach" && told[0].Party == Me && told[0].Place == Orc, "relieve.out-of-reach: all that can still come are Grishnakh's 413 against 1,013: the agent is asked at once, not in the very hour of the order but by the second look after it, as relief_asks, out_of_reach (" + at0 + " in the first hour; " + Say(told) + ")");
                Check(told.Count == 1 && more == 0, "relieve.out-of-reach: and not again while nothing changes, for fourteen hours (" + more + " more)");
                AsksLine("relieve.out-of-reach", told.FirstOrDefault(), 1013, new[] { 413d }, true, 6);
                // two lords in one line: both together, and what they lack
                g = Besieged(413, 1013, 150, 200);
                _food = 120;
                PartyRow beside = Ours("beside", "Shagrat", 311, 126, 101);
                Look();
                Relieve(g);
                Relieve(beside);
                Said();
                Hours(3);
                told = Of(Said(), "relief_asks");
                Check(told.Count == 1 && Names(told[0].Text, "Grishnakh", "Shagrat"), "relieve.out-of-reach: two lords who fall short together: one line names both (" + Say(told) + ")");
                AsksLine("relieve.asks", told.FirstOrDefault(), 1013, new[] { 724d }, true, 6);
                // somebody comes: within reach. Then he is gone: out of it again
                PartyRow radbug = Ours("radbug", "Radbug", 900, 200, 100);
                Off(radbug, 30, OrcX, OrcY, 1, 0);
                Look();
                int his = Relieve(radbug);
                Hours(3);
                int within = Of(Said(), "relief_asks", "out_of_reach").Count;
                Runner.Ended(his, "he was taken prisoner");
                _parties.Remove(radbug);
                Hours(2);
                int again = Of(Said(), "relief_asks", "out_of_reach").Count;
                Hours(10);
                int later = Of(Said(), "relief_asks", "out_of_reach").Count;
                Check(within == 0 && again == 1 && later == 0, "relieve.out-of-reach: Radbug's 900 are sent too, so it comes within reach; then he is taken: the agent is asked again, once (" + within + ", " + again + ", " + later + ")");
                // who counts for it
                foreach (var (what, asked) in new[]
                {
                    ("Radbug's 720, ordered in the same answer, are thirty hours away", false), ("Radbug's 720 are sent too, and he is shut in at Orc Keep by a siege", true), ("Radbug's 720 are thirty hours away with an order that takes him elsewhere", true),
                    ("Radbug's 720 gather at Orc Keep to break this siege next", false), ("Radbug's 720 gather at Orc Keep for something else", true), ("both are to strike only with twice their side", true), ("the 907 inside would come out beside Grishnakh and Radbug's 380", false),
                    ("the 350 inside wouldn't come out beside Grishnakh and Radbug's 380", true)
                })
                {
                    bool strong = what.Contains("907");
                    g = strong ? Besieged(413) : Besieged(413, 1013, 150, 200);
                    radbug = Ours("radbug", "Radbug", what.Contains("380") ? 380 : 720, 200, 100);
                    Off(radbug, 30, OrcX, OrcY, 1, 0);
                    Look();
                    (string, double)[] set = what.Contains("twice") ? S(("strike_at", 2)) : S();
                    id = Relieve(g, set);
                    if (what.Contains("shut in")) { At(radbug, 140, 100, Two); _shut.Add(Two); }
                    if (what.Contains("gather"))
                    {
                        At(radbug, 140, 101);
                        PartyRow ufthak = Ours("ufthak", "Ufthak", 60, 300, 300);
                        radbug.ArmyLeader = ufthak.ArmyLeader = radbug.Id;
                        radbug.ArmyParties = 1;
                        radbug.ArmyMen = radbug.Men;
                        radbug.ArmyStrength = radbug.Strength;
                        Give(Order("gather", radbug, Two, new[] { ufthak.Id }, what.Contains("else") ? JObject.Parse("{\"do\":\"besiege\",\"at\":\"castle_men\"}") : JObject.Parse("{\"do\":\"relieve\",\"at\":\"castle_orc\"}"), S()));
                    }
                    else if (what.Contains("elsewhere")) Give(Order("goto", radbug, Two, null, null, S()));
                    else Relieve(radbug, set);
                    Said();
                    Hours(6);
                    told = Of(Said(), "relief_asks");
                    Check((told.Count > 0) == asked && told.Count <= 1 && told.All(w => w.Reason == "out_of_reach"), "orders.can-bring: Grishnakh's 413 against 1,013, and " + what + ": " + (asked ? "all together fall short, and the agent is asked once" : "all together are enough, and nobody is asked") + " (" + Say(told) + "; " + Did(id) + ")");
                }
                // ask_hours 0: never, neither for waiting nor for this
                g = Besieged(413, 1013, 150, 200);
                id = Relieve(g, ("ask_hours", 0));
                Hours(20);
                Check(Of(Said(), "relief_asks").Count == 0, "relieve.ask-hours: with ask_hours 0 the agent isn't asked either when all that can still come falls short (" + Did(id) + ")");
                // no siege, no question
                g = Besieged(413, 1013, 150, 200);
                _camp = null;
                _parties.RemoveAll(p => p.Besieging == Orc);
                id = Relieve(g);
                Said();
                Hours(6);
                Check(Of(Said(), "relief_asks").Count == 0, "relieve.out-of-reach: no siege stands there yet: nobody is asked (" + Did(id) + ")");
            }

            /// <summary>
            /// A relief by chance: our strength, a host that comes and goes 14 hours away, his bar and his limit, an hour at a time. He must set out at the first look at which his bar lets him and those within
            /// reach are under the limit, and not before.
            /// </summary>
            private void RelieveChance()
            {
                int wrong = 0, struck = 0, held = 0;
                string first = null;
                for (int k = 0; k < 110; k++)
                {
                    double bar = Pick(0.6, 1, 1.5), limit = Pick(0, 0.8, 1.2, 2);
                    PartyRow g = Besieged(400);
                    PartyRow t = Enemy("theoden", "Theoden", 500 + 100 * _rnd.Next(25));
                    North(t, 40);
                    int id = Relieve(g, ("strike_at", bar), ("pull_back", limit), ("ask_hours", 0));
                    Said();
                    string bad = null;
                    bool over = Strikes(id);   // too weak at the first look: 400 against 1,013 with a bar of 0.6 at least
                    if (over) bad = "set out at once";
                    int holds = 0;
                    for (int h = 1; h <= 12 && !over; h++)
                    {
                        if (_rnd.Next(3) == 0) North(t, _rnd.Next(3) == 0 ? 40 : 14);
                        double own = 400 + 50 * _rnd.Next(28);
                        for (int tries = 0; ; tries++)
                        {
                            double side = own + 907 > 1.5 * 1013 ? own + 907 : own, there = 1013 + (Now().HoursTo(t, 100, 100) < 24 ? t.Strength : 0);
                            bool sure = Math.Abs(own + 907 - 1520) > 160 && Math.Abs(side / (1013 * bar) - 1) > 0.1 && (limit == 0 || Math.Abs(there / side / limit - 1) > 0.1);
                            if (!sure && tries < 40) { own = 400 + 50 * _rnd.Next(28); continue; }
                            if (!sure) { own = 400; North(t, 40); side = 400; there = 1013; }
                            Is(g, own);
                            bool strong = side >= 1013 * bar, reached = limit > 0 && there >= limit * side;
                            if (!sure && (limit > 0 && Math.Abs(there / side / limit - 1) <= 0.1)) { over = true; break; }
                            Hours(1);
                            bool goes = Strikes(id);
                            if (goes && !strong) bad = "set out too weak at look " + h;
                            else if (goes && reached) bad = "set out at look " + h + " though his limit was reached";
                            else if (!goes && strong && !reached) bad = "didn't set out at look " + h + " though nothing held him";
                            if (strong && reached) holds++;
                            over = goes || bad != null;
                            break;
                        }
                    }
                    if (Strikes(id)) struck++;
                    if (holds > 0) held++;
                    if (bad == null) continue;
                    wrong++;
                    first = first ?? "case " + k + ": strike_at " + N(bar) + ", pull_back " + N(limit) + ", Theoden's " + N(t.Strength) + ": " + bad + "; " + Did(id);
                }
                Check(wrong == 0, "relieve.held-by-limit: 110 reliefs by chance set out and wait as they should (" + struck + " set out, " + held + " were held by the limit): " + wrong + " don't" + (first == null ? "" : "; the first, " + first));
            }

            // ---------- gather ----------

            private PartyRow _a, _b;

            /// <summary>
            /// Grishnakh, 700 strong, gathers an army at Orc Castle: Shagrat's 700 are with him from the first hour, Radbug's 700 are so many hours away and still coming. No enemy near makes him shelter.
            /// </summary>
            private int Gathering(double away, JObject next, params (string Name, double Value)[] settings)
            {
                Empty();
                _me = Ours("me", "Grishnakh", 700, 101, 100);
                _a = Ours("a", "Shagrat", 700, 105, 100);
                _b = Ours("b", "Radbug", 700, 100, 150);
                Off(_b, away, OrcX, OrcY, 0, 1);
                foreach (PartyRow p in new[] { _me, _a, _b }) p.ArmyLeader = Me;
                Count();
                int id = Give(Order("gather", _me, Orc, new[] { _a.Id, _b.Id }, next, new[] { ("caution", 0d) }.Concat(settings).ToArray()));
                Attach(_a);
                return id;
            }

            private void Attach(PartyRow p) { p.Attached = true; p.X = _me.X; p.Y = _me.Y; Count(); }

            private void Count()
            {
                List<PartyRow> with = _parties.Where(p => p.ArmyLeader == Me && (p.Attached || p.Id == Me)).ToList();
                _me.ArmyParties = with.Count;
                _me.ArmyMen = with.Sum(p => p.Men);
                _me.ArmyStrength = with.Sum(p => p.Strength);
            }

            /// <summary>The game breaks the army up within the hour; from then on its lords ride alone.</summary>
            private void Disband()
            {
                foreach (PartyRow p in new[] { _me, _a, _b }) { p.ArmyLeader = null; p.Attached = false; p.ArmyMen = p.ArmyParties = 0; p.ArmyStrength = 0; }
            }

            /// <summary>Has the agent been told so, though nobody has asked for it yet (Said)?</summary>
            private bool Told(string news) => _words.Any(w => w.News == news);

            private static JObject Siege => JObject.Parse("{\"do\":\"besiege\",\"at\":\"castle_men\"}");
            private PartyRow South(PartyRow p, double hours) { Heads(p, null); Off(p, hours, OrcX, OrcY, 0, -1); return p; }

            private void GatherLimit()
            {
                foreach (var (limit, near, away, foe, stands, ends, what) in new[]
                {
                    (0.8, 24d, 15d, 2000d, 10d, true, "2,000 are 95% of the three lords' 2,100"), (1.2, 24, 15, 2000, 10, false, "2,000 are 95% of the three lords' 2,100, Radbug on his way counted"), (1.2, 24, 40, 2000, 10, true, "Radbug is too far off to count, and 2,000 are 143% of the other two's 1,400"),
                    (1, 24, 15, 1850, 10, false, "1,850 are 88%"), (1, 24, 15, 2350, 10, true, "2,350 are 112%"), (0, 24, 15, 9000, 10, false, "9,000 stand there"), (0.8, 8, 7, 2000, 10, false, "2,000 stand ten hours off with near_hours 8"), (0.8, 24, 15, 2000, 28, false, "2,000 stand 28 hours off")
                })
                {
                    int id = Gathering(away, Siege, ("pull_back", limit), ("near_hours", near));
                    Hours(2);
                    List<SaferWord> before = Mine(Said());
                    South(Enemy("one", "Elladan", foe), stands);
                    int at = 0;
                    for (int h = 1; h <= 9 && at == 0; h++) { Hours(1); if (!Goes(id) || Told("gather_broken_off")) at = h; }
                    List<SaferWord> told = Mine(Said());
                    string with = "with pull_back " + N(limit) + ", " + what;
                    if (!ends)
                    {
                        Check(before.Count == 0 && at == 0 && told.Count == 0, "gather.pull-back: " + with + ": he waits on for his lords, and nothing is told (ended at look " + at + "; " + Did(id) + "; " + Say(told) + ")");
                        continue;
                    }
                    Check(before.Count == 0 && at == 3, "gather.breaks-off: " + with + ": the gathering is given up at the third look (at look " + at + "; " + Did(id) + ")");
                    Disband();
                    Hours(3);
                    Check(OnGuard(id) != null && Picture().SettlementById[OnGuard(id)].Faction == "orcs" && !Hands(id, "besiege"), "gather.breaks-off: its leader goes home, on guard at a holding of ours, and the order it was gathered for doesn't start (" + Did(id) + ")");
                    double ours = away > 24 ? 1400 : 2100;
                    Check(Once(told, "gather_broken_off", "near", Me, Orc), "gather.breaks-off: the agent is told once, as gather_broken_off, near (" + Say(told) + ")");
                    Check(told.Count == 1 && Share(told[0].Text, foe, ours), "gather.breaks-off: with the numbers, " + N(foe) + " against the gathering's " + N(ours) + " (" + Say(told) + ")");
                    Check(Mine(Said()).Count == 0, "gather.breaks-off: and not again");
                }
                // nobody of ours could be there within a day, and a small enemy stands near: the limit waits
                int far = Gathering(60, Siege, ("pull_back", 0.2), ("wait_hours", 120));
                void Ride1(double hours) { Off(_me, hours, OrcX, OrcY, -1, 0); At(_a, _me.X, _me.Y); }
                Ride1(32);
                South(Enemy("one", "Elladan", 600), 4);
                Hours(20);
                bool on = Goes(far) && Mine(Said()).Count == 0;
                Check(on, "gather.pull-back: all three lords are more than a day away from the meeting place and an enemy of 600 stands near it, with pull_back 0.2: nothing is broken off in twenty hours, for nobody of ours could be there (" + Did(far) + ")");
                Ride1(15);
                Hours(2);
                bool two = Goes(far) && !Told("gather_broken_off");
                Ride1(32);
                Hours(3);
                Ride1(15);
                Hours(2);
                bool anew = Goes(far) && !Told("gather_broken_off");
                Hours(1);
                Check(on && two && anew && Told("gather_broken_off"), "gather.pull-back: he comes within the day for two hours and turns away, then comes again: the hours are counted from each time he could be there, and at the third running it is given up (" + (two ? "" : "too early the first time; ") + (anew ? "" : "the first two hours were kept; ") + Did(far) + "; " + Say(Mine(Said())) + ")");
                // the army has gathered and stands ready: the gathering is over, and so is its limit
                int ready = Gathering(3, null, ("pull_back", 0.8));
                Hours(2);
                Attach(_b);
                Hours(1);
                South(Enemy("one", "Elladan", 9000), 10);
                Hours(12);
                Check(OnGuard(ready) == null && Mine(Said()).Count == 0, "gather.pull-back: the army has gathered and stands ready, and then 9,000 come within reach: its limit no longer counts (" + Did(ready) + ")");
                // three hours running
                int run = Gathering(15, Siege, ("pull_back", 0.8));
                PartyRow foes = South(Enemy("one", "Elladan", 2000), 10);
                Hours(1);   // his first look at them may have been the order's own
                South(foes, 40);
                Hours(1);
                South(foes, 10);
                Hours(2);
                bool still = Goes(run);
                Is(foes, 1200);
                Hours(1);
                Is(foes, 2000);
                Hours(2);
                still &= Goes(run);
                still &= !Told("gather_broken_off");
                Hours(1);
                Check(still && Told("gather_broken_off"), "orders.limit-met: a gathering's limit is reached for two hours, not for one, and then for three: it is given up at the end of these three (" + (still ? "" : "too early; ") + Did(run) + ")");
            }

            private void GatherStands()
            {
                foreach (var (stand, whole) in new[] { (10d, true), (30, true), (10, false) })
                {
                    int id = whole ? Gathering(3, null, ("stand_hours", stand)) : Gathering(60, null, ("stand_hours", stand), ("wait_hours", 8));
                    if (whole) { Hours(2); Attach(_b); Hours(1); } else Hours(8);
                    Said();   // the army has gathered: told in this hour, and it stands ready from now on
                    Hours((int)stand - 1);
                    List<SaferWord> early = Mine(Said());
                    bool stood = OnGuard(id) == null && !_released.Contains(id);
                    Hours(1);
                    List<SaferWord> told = Mine(Said());
                    Disband();
                    Hours(2);
                    told.AddRange(Mine(Said()));
                    string home = OnGuard(id);
                    string who = whole ? "an army that has gathered" : "an army whose eight hours of waiting are up, with those who came,";
                    Check(stood && early.Count == 0, "gather.stand-hours: " + who + " without a next order stands ready for " + N(stand - 1) + " hours with stand_hours " + N(stand) + " (" + Did(id) + "; " + Say(early) + ")");
                    Check(home != null && Picture().SettlementById[home].Faction == "orcs", "gather.stands-end: after " + N(stand) + " hours it goes home, on guard at a holding of ours (" + Did(id) + ")");
                    Check(Once(told, "went_home", "stood", Me, Orc), "gather.stands-end: and the agent is told once, as went_home, stood (" + Say(told) + ")");
                    Hours(30);
                    Check(Mine(Said()).Count == 0, "gather.stands-end: and not again");
                }
                foreach (bool set in new[] { false, true })
                {
                    int id = set ? Gathering(3, null, ("stand_hours", 0)) : Gathering(3, null);
                    Hours(2);
                    Attach(_b);
                    Hours(1);
                    Said();
                    Hours(260);
                    Check(OnGuard(id) == null && Mine(Said()).Count == 0, "gather.stand-hours: " + (set ? "with stand_hours 0" : "without the option") + " it stands ready for 260 hours, until it is told (" + Did(id) + ")");
                    if (!set) continue;
                    Adjust(id, ("stand_hours", 40));
                    Hours(2);
                    List<SaferWord> told = Mine(Said());
                    Disband();
                    Hours(2);
                    Check(OnGuard(id) != null && told.Count == 1 && told[0].News == "went_home", "gather.stand-hours: set to 40 then, it has stood ready for longer than that already, and goes home (" + Did(id) + "; " + Say(told) + ")");
                }
                // with a next order it never does
                int run = Gathering(3, Patrol, ("stand_hours", 6));
                Hours(2);
                Attach(_b);
                Hours(1);
                bool next = Hands(run, "patrol");
                Hours(20);
                Check(next && OnGuard(run) == null && Mine(Said()).Count == 0, "gather.stands-end: an army with a next order starts it once it has gathered, and never goes home for standing ready (" + Did(run) + ")");
                // changed while it stands
                run = Gathering(3, null, ("stand_hours", 10));
                Hours(2);
                Attach(_b);
                Hours(1);
                Said();
                Hours(5);
                Adjust(run, ("stand_hours", 20));
                Hours(14);
                bool stays = OnGuard(run) == null && !Told("went_home");
                Hours(1);
                bool goes = Told("went_home");
                Disband();
                Hours(2);
                Check(stays && goes && OnGuard(run) != null, "gather.stand-hours: from 10 to 20 while it stands ready: it goes home after twenty hours, not ten (" + (stays ? "" : "too early; ") + Did(run) + ")");
                run = Gathering(3, null, ("stand_hours", 10));
                Hours(2);
                Attach(_b);
                Hours(1);
                Said();
                Hours(5);
                Adjust(run, ("stand_hours", 0));
                Hours(40);
                Check(OnGuard(run) == null && Mine(Said()).Count == 0, "gather.stand-hours: to 0 while it stands ready: it stays (" + Did(run) + ")");
                // an order in the last hour
                run = Gathering(3, null, ("stand_hours", 10));
                Hours(2);
                Attach(_b);
                Hours(1);
                Hours(9);
                Said();
                int patrol = Give(Order("patrol", _me, Orc, null, null, S(("caution", 0))));
                Hours(6);
                Check(Goes(patrol) && OnGuard(run) == null && OnGuard(patrol) == null && Mine(Said()).Count == 0, "gather.stands-end: it gets another order in the last hour and marches: nobody goes home, and nothing is told of it (" + Did(run) + " / " + Did(patrol) + ")");
                // not before it has gathered
                run = Gathering(60, null, ("stand_hours", 5), ("wait_hours", 20));
                Hours(18);
                Check(Goes(run) && OnGuard(run) == null, "gather.stands-end: while it still waits for Radbug the hours of standing ready haven't begun (" + Did(run) + ")");
            }

            private void GatherChance()
            {
                int wrong = 0, broken = 0, home = 0, starts = 0;
                string first = null;
                for (int k = 0; k < 90; k++)
                {
                    double limit = Pick(0, 0.7, 1, 1.5), stand = Pick(0, 3, 6);
                    bool next = _rnd.Next(3) == 0;
                    int joins = 3 + _rnd.Next(8), running = 0, breaks = 0, ready = 0, goes = 0, got = 0;
                    int id = Gathering(14, next ? Patrol : null, ("pull_back", limit), ("stand_hours", stand));
                    PartyRow foe = South(Enemy("one", "Elladan", 700 + 100 * _rnd.Next(30)), 60);
                    var told = new List<SaferWord>();
                    for (int h = 1; h <= 18; h++)
                    {
                        bool near = h < joins && _rnd.Next(4) != 0 && (limit == 0 || Math.Abs(foe.Strength / 2100 / limit - 1) > 0.1);
                        South(foe, near ? 10 : 60);
                        if (h == joins && breaks == 0) Attach(_b);
                        running = near && limit > 0 && foe.Strength >= limit * 2100 ? running + 1 : 0;
                        if (breaks == 0 && ready == 0 && running == 3) { breaks = h; broken++; }
                        if (breaks == 0 && ready == 0 && h == joins) ready = h;
                        if (ready > 0 && !next && stand > 0 && h == ready + (int)stand) { goes = h; home++; }
                        Hours(1);
                        if (got == 0 && (OnGuard(id) != null || Told("gather_broken_off") || Told("went_home"))) { got = h; Disband(); }
                        if (breaks > 0 || got > 0) break;
                    }
                    Hours(2);
                    told = Mine(Said());
                    if (next && ready > 0) starts++;
                    int want = breaks > 0 ? breaks : goes;
                    bool ok = got == want && (want == 0 || OnGuard(id) != null) && (want == 0 ? told.Count == 0 : told.Count == 1 && told[0].News == (breaks > 0 ? "gather_broken_off" : "went_home")) && (next && ready > 0) == Hands(id, "patrol");
                    if (ok) continue;
                    wrong++;
                    first = first ?? "case " + k + ": pull_back " + N(limit) + ", stand_hours " + N(stand) + (next ? ", a next order" : "") + ", Elladan's " + N(foe.Strength) + ", Radbug there at look " + joins + ": went home at look " + got + " where " + want + " was meant; " + Did(id) + "; " + Say(told);
                }
                Check(wrong == 0, "gather.breaks-off and gather.stands-end: 90 gatherings by chance end as they should (" + broken + " given up, " + home + " stood too long, " + starts + " went on with their next order): " + wrong + " don't" + (first == null ? "" : "; the first, " + first));
            }

            // ---------- a save and a load in every step ----------

            private readonly Dictionary<string, SaferWord> _heard = new Dictionary<string, SaferWord>();

            private IEnumerable<(string Name, string Must, Action Go)> Stories()
            {
                yield return ("a siege is lifted by its limit, to the guard at West Keep", "tells pulled_back near", () =>
                {
                    Fresh();
                    int id = Camped(Patrol, null, S(("pull_back", 1)));
                    PartyRow foe = Stands(Enemy("one", "Halbarad", 1500), 10);
                    Hours(1);
                    Is(foe, 850);
                    Hours(1);
                    Is(foe, 1500);
                    Hours(3);
                    Gone(_me);
                    Hours(7, () => At(_me, _me.X - 3, DaleY));
                    At(_me, _westX, DaleY, West);
                    Hours(3);
                });
                yield return ("a siege is lifted for the relief's odds", "tells pulled_back relief", () =>
                {
                    Fresh();
                    _garrison = 800;
                    Camped(null, ("pull_back", 1.4));
                    Heads(Stands(Enemy("one", "Halbarad", 900), 10), Dale);
                    Hours(6);
                });
                yield return ("a storm that never begins, and then he pulls back", "tells pulled_back near", () =>
                {
                    Fresh();
                    Camped(null, ("pull_back", 0.8));
                    Ready();
                    Safely(900);
                    Hours(11);
                });
                yield return ("a storm is fought instead and lost", "tells pulled_back near", () =>
                {
                    Fresh();
                    int id = Camped(null, ("pull_back", 0.8));
                    Ready();
                    Safely(900);
                    Hours(5);
                    Fight("storm");
                    Hours(3);
                    Fight(null);
                    WallsDown(false);
                    Hours(5);
                });
                yield return ("he goes home for hunger", "tells hungry_home", () =>
                {
                    Fresh();
                    Camped(null, ("food_home", 1));
                    Hours(2);
                    Food(_me, 1);
                    Hours(2);
                    Gone(_me);
                    Hours(6, () => At(_me, _me.X - 3, DaleY));
                    At(_me, _westX, DaleY, West);
                    Hours(2);
                });
                yield return ("in my camp, and I leave it", "tells pulled_back near", () =>
                {
                    Fresh();
                    PartyRow me = Ours("shagrat", "Shagrat", 3000, 396, DaleY);
                    ILead(me);
                    Look();
                    int id = Besiege(("pull_back", 1));
                    Until(() => Besieges(id), 3);
                    Camp(me, _me);
                    Hours(3);
                    Stands(Enemy("one", "Halbarad", 9000), 10);
                    Hours(4);
                    Off(_parties.Last(), 60);
                    Hours(1);
                    Gone(me);
                    ILead(Lord("away", "Me", "orcs", 1, 0, 0));
                    Hours(1);
                    Off(_parties.First(p => p.Id == "p_one"), 10);
                    Hours(4);
                });
                yield return ("a relief is held by its limit until its time is up", "ended", () =>
                {
                    PartyRow g = Besieged(1113);
                    North(Enemy("theoden", "Theoden", 1400), 14);
                    int id = Give(Order("relieve", g, Orc, null, Patrol, S(("pull_back", 1), ("wait_hours", 14))));
                    Hours(16);
                    Note(!Strikes(id) && OnGuard(id) != null ? "ended without striking" : "strikes: " + Strikes(id) + ", " + Did(id));
                });
                yield return ("a relief that waits asks, and asks again", "tells relief_asks waited", () =>
                {
                    Waiting(("ask_hours", 6));
                    Hours(20);
                });
                yield return ("a relief is out of reach, within it and out of it again", "tells relief_asks out_of_reach", () =>
                {
                    PartyRow g = Besieged(413, 1013, 150, 200);
                    Relieve(g, ("ask_hours", 200));
                    Hours(5);
                    PartyRow radbug = Ours("radbug", "Radbug", 900, 200, 100);
                    Off(radbug, 30, OrcX, OrcY, 1, 0);
                    Look();
                    int his = Relieve(radbug, ("ask_hours", 200));
                    Hours(3);
                    Runner.Ended(his, "he was taken prisoner");
                    _parties.Remove(radbug);
                    Hours(6);
                });
                yield return ("a gathering is given up", "tells gather_broken_off near", () =>
                {
                    Gathering(15, Siege, ("pull_back", 0.8));
                    Hours(2);
                    PartyRow foe = South(Enemy("one", "Elladan", 2000), 10);
                    Hours(2);
                    South(foe, 60);
                    Hours(1);
                    South(foe, 10);
                    Hours(5);
                });
                // numbers the agent changed on the way: a load brings back the changed ones, not those the order was given with
                yield return ("a limit is set only later", "tells pulled_back near", () =>
                {
                    Fresh();
                    int id = Camped(null, ("pull_back", 5));
                    Hours(1);
                    Adjust(id, ("pull_back", 1));
                    Stands(Enemy("one", "Halbarad", 1500), 10);
                    Hours(5);
                });
                yield return ("the food for the way home is set only later", "tells hungry_home", () =>
                {
                    Fresh();
                    int id = Camped();
                    Hours(1);
                    Adjust(id, ("food_home", 1));
                    Hours(2);
                    Food(_me, 1);
                    Hours(3);
                });
                yield return ("the hours for asking are set only later", "tells relief_asks waited", () =>
                {
                    int[] ids = Waiting(("ask_hours", 200));
                    Hours(1);
                    foreach (int id in ids) Adjust(id, ("ask_hours", 6));
                    Hours(8);
                });
                yield return ("the hours of standing ready are set only later", "tells went_home stood", () =>
                {
                    int id = Gathering(3, null, ("stand_hours", 40));
                    Hours(2);
                    Attach(_b);
                    Hours(2);
                    Adjust(id, ("stand_hours", 6));
                    Hours(7);
                });
                yield return ("an army stands ready and goes home", "tells went_home stood", () =>
                {
                    Gathering(3, null, ("stand_hours", 7));
                    Hours(2);
                    Attach(_b);
                    Hours(12);
                });
            }

            private void OverASave()
            {
                foreach ((string name, string must, Action go) in Stories().ToList())
                {
                    _loadAt = -1;
                    _fixed = 900006;   // every run on the same days, or the dates in their words would differ
                    go();
                    List<string> plain = _trace.ToList();
                    int hours = (int)(_hour - _from), loads = 0;
                    bool there = plain.Any(l => l.Contains(must));
                    var wrong = new List<string>();
                    for (int at = 1; at <= hours; at++)
                    {
                        _loadAt = at;
                        _loads = 0;
                        go();
                        loads += _loads;
                        if (_trace.SequenceEqual(plain)) continue;
                        int d = Enumerable.Range(0, Math.Max(_trace.Count, plain.Count)).First(i => i >= _trace.Count || i >= plain.Count || _trace[i] != plain[i]);
                        wrong.Add("after a load at hour " + at + ": " + (d < _trace.Count ? _trace[d] : "nothing more") + " where without one it is: " + (d < plain.Count ? plain[d] : "nothing more"));
                    }
                    _loadAt = -1;
                    _fixed = double.NaN;
                    _hour = 940000;
                    Check(there && wrong.Count == 0 && loads == hours, "contract Everything over a save: " + name + ": with a save and a load before any one of its " + hours + " hours the same moves are made and the same is told, once ("
                          + (there ? "" : "without a load it doesn't come to that: " + string.Join(" | ", plain.Skip(Math.Max(0, plain.Count - 4))) + "; ") + wrong.Count + " differ" + (wrong.Count == 0 ? "" : ", the first " + wrong[0]) + ")");
                }
            }

            // ---------- what wakes the agent ----------

            private void Messages()
            {
                var words = new List<SaferWord>();
                foreach ((string _, string must, Action go) in Stories().ToList())
                {
                    _loadAt = -1;
                    go();
                    words.AddRange(Said());
                }
                foreach (string kind in new[] { "outside", "sally" })
                {
                    Attackable(out _);
                    if (kind == "sally") Fight(kind); else Fight(kind, Striker("one", "Halbarad", 1310, 1560));
                    Hours(1);
                    words.AddRange(Said());
                }
                foreach (var (news, lane) in new[] { ("pulled_back", WakeRules.Now), ("gather_broken_off", WakeRules.Now), ("relief_asks", WakeRules.Wait), ("went_home", WakeRules.Wait), ("hungry_home", WakeRules.Wait), ("camp_attacked", WakeRules.Now) })
                {
                    List<SaferWord> of = words.Where(w => w.News == news).ToList();
                    var got = new List<string>();
                    foreach (SaferWord w in of)
                    {
                        var t = new Trigger { Kind = "tool", Text = w.Text, Hours = w.Hours, Party = w.Party, Place = w.Place };
                        if (!SaferNew.Set(t, "News", w.News)) { got.Add("a trigger has no kind of news"); continue; }
                        SaferNew.Set(t, "Reason", w.Reason);
                        WakeRules.Sort(t);
                        WakeRules.SortSelf(t, null);
                        got.Add(t.Lane);
                    }
                    Check(got.Count > 0 && got.All(l => l == lane), "contract Messages: " + news + ", with the very words the agent is told, " + (lane == WakeRules.Now ? "wakes a realm's agent at once" : "waits for the agent like other news that isn't urgent") + " (" + (got.Count == 0 ? "never told" : string.Join(", ", got.Distinct())) + ")");
                }
                // the lines from before are sorted as they were
                foreach (var (text, lane) in new[] { ("Grishnakh lifts the siege of Dale by your bar.", WakeRules.Now), ("A relief is coming to Dale: 3 enemy lords.", WakeRules.Now), ("Grishnakh's food runs low in the siege camp at Dale.", WakeRules.Wait), ("Grishnakh's army has formed at Orc Castle.", WakeRules.Digest) })
                {
                    var t = new Trigger { Kind = "tool", Text = text, Hours = _hour, Party = Me, Place = Dale };
                    WakeRules.Sort(t);
                    WakeRules.SortSelf(t, null);
                    Check(t.Lane == lane, "contract Messages: a line from before, without a kind, is sorted as it was (" + text + " " + t.Lane + ")");
                }
            }

            // ---------- what an order can ask ----------

            private void Language()
            {
                double Num(object v) => v == null ? double.NaN : Expr.Number(v);
                Fresh();
                int id = Camped(null, ("food_home", 0));
                double way = WestIs(12);
                Food(_me, 2);
                Hours(1);
                double past = Num(Ask("food_past_home()", id, Now()));
                Check(Math.Abs(past - (2 - way / 24)) < 0.12, "contract What an order can ask: food_past_home() is 1.5 with food for two days and half a day's way to West Keep (" + past + ")");
                bool knows = SaferNew.Grain(_me, (8, _hour + 10));
                past = Num(Ask("food_past_home()", id, Now()));
                Check(knows && Math.Abs(past - (2.8 - way / 24)) < 0.12, "contract What an order can ask: and 2.3 with 8 sacks on their way to him (" + past + ")");
                object mine = Ask("my_camp(at)", id, Now());
                ILead(_me);
                object led = Ask("my_camp(at)", id, Now());
                Check(mine is bool no && !no && led is bool yes && yes, "contract What an order can ask: my_camp(at) is false in Grishnakh's camp, and true when the human player leads it (" + (mine ?? "nothing") + ", " + (led ?? "nothing") + ")");
                PartyRow g = Besieged(413, 1013, 150, 200), radbug = Ours("radbug", "Radbug", 900, 200, 100);
                Off(radbug, 30, OrcX, OrcY, 1, 0);
                Look();
                id = Relieve(g);
                int strongest = Relieve(radbug);
                Hours(1);
                double can = Num(Ask("can_bring(at)", id, Now())), odds = Num(Ask("can_bring_odds(at)", id, Now()));
                Check(Math.Abs(can - 1663) < 2 || Math.Abs(can - 1313) < 2, "orders.can-bring: can_bring(at) counts Grishnakh's 413 and Radbug's 900, however far he is (" + can + ")");
                Check(Math.Abs(odds * can - 1013) < 15, "contract What an order can ask: can_bring_odds(at) is their side's 1,013 as a share of it (" + odds + ")");
                string line = Ask("relief_line(at)", strongest, Now()) as string, others = Ask("relief_line(at)", id, Now()) as string;
                Check(line != null && Has(line, 1013) && Names(line, "Grishnakh", "Radbug"), "contract What an order can ask: relief_line(at) is the line of relieve.asks for the lord who speaks for the whole relief, Radbug, its strongest (" + (line ?? "nothing") + ")");
                Check(line != null && (others == null || others == "none"), "contract What an order can ask: and none for the others, or each of them would ask (" + (others ?? "nothing") + ")");
            }

            // ---------- what the orders did before these options ----------

            // Made-up worlds that go on by themselves: lords ride where their orders send them, camps are set up, storms begin when the camp's rule says so, enemies come and go, places fall. What our lords
            // were ordered, what the agent was told and how each order ended was written down once by the code from before these options, and stands packed at the end of this file.

            private const int SiegeWorlds = 36, RelieveWorlds = 26, GatherWorlds = 26, WorldHours = 32;
            private static readonly string[] Orders3 = { "besiege", "relieve", "gather" };
            private static readonly string[] SomeNames = { "Halbarad", "Elladan", "Elrohir", "Theoden", "Erkenbrand" }, OurNames = { "Radbug", "Shagrat", "Muzgash" };

            private enum Kind { Plain, Zeros, NeverMet, CarriedOver }

            private static int Worlds(int order) => order == 0 ? SiegeWorlds : order == 1 ? RelieveWorlds : GatherWorlds;
            private static bool Carried(int i) => i % 2 == 0;
            private static int LoadHour(int i) => 5 + i * 7 % 17;

            private sealed class WorldRun
            {
                public List<string> Trace;
                public HashSet<int> Held;
                public readonly List<string> Lines = new List<string>();   // what the orders in force say of themselves, each time it changes
                public List<JObject> Records;
                public bool Weak;                     // the enemies are never many times ours
                public Dictionary<string, string> Ends = new Dictionary<string, string>();
            }

            private WorldRun Live(int order, int i, Kind kind, List<JObject> records = null, bool record = false)
            {
                var r = new Random(1000003 * (order + 1) + 97 * i);
                _id = 600000 + order * 10000 + i * 40;
                Empty(1000008 + order * 200000 + i * 24 * 40 + 6);
                _id = _id0 = 600000 + order * 10000 + i * 40;
                _rules = true;
                var run = new WorldRun();
                (string, double)[] more = kind == Kind.Zeros ? Zeros(order, i) : kind == Kind.NeverMet ? NeverMet(order) : S();
                Action<int> hour = order == 0 ? DaleWorld(r, more, run) : order == 1 ? OrcWorld(r, more, run) : GatherWorld(r, more, run);
                string says = null;
                for (int h = 1; h <= WorldHours; h++)
                {
                    _hour++;
                    hour(h);
                    if (kind == Kind.CarriedOver && h == LoadHour(i))
                    {
                        if (record)
                        {
                            run.Records = Runner.All().Where(t => !t.Left).OrderBy(t => t.Id).Select(t => Runner.Export(t.Id)).Where(j => j != null).ToList();
                            foreach (JObject j in run.Records) j["owner"] = null;
                            records = run.Records.Select(j => (JObject)j.DeepClone()).ToList();
                        }
                        SaveAndLoad(records);
                    }
                    if (kind == Kind.CarriedOver && h == LoadHour(i) + 6) SaveAndLoad();   // and once more, as the code of today writes it
                    Look();
                    string line = Runner.InForce(Now()).Replace("\r", "").Replace("\n", " | ");
                    if (line != says) run.Lines.Add(h + " " + line);
                    says = line;
                }
                foreach (ToolInstance t in Runner.All()) run.Ends[(t.Id - _id0).ToString()] = t.Finished ? End(t.Id) : "goes on";
                foreach (KeyValuePair<string, string> e in run.Ends.OrderBy(e => e.Key)) Note("order " + e.Key + " " + e.Value);
                run.Trace = _trace.ToList();
                run.Held = new HashSet<int>(_heldHours);
                _rules = false;
                return run;
            }

            /// <summary>The new options with the value that switches each off, and how far a day's march counts, which then decides nothing.</summary>
            private static (string, double)[] Zeros(int order, int i) => order == 0 ? S(("pull_back", 0), ("food_home", 0), ("near_hours", i % 2 == 0 ? 72 : 5)) : order == 1 ? S(("pull_back", 0), ("ask_hours", 0), ("near_hours", i % 2 == 0 ? 72 : 5)) : S(("pull_back", 0), ("stand_hours", 0), ("near_hours", i % 2 == 0 ? 72 : 5));

            /// <summary>Limits nobody ever reaches.</summary>
            private static (string, double)[] NeverMet(int order) => order == 1 ? S(("pull_back", 10), ("ask_hours", 200)) : order == 0 ? S(("pull_back", 10)) : S(("pull_back", 10), ("stand_hours", 240));

            /// <summary>A lord of ours rides as his order's last move says, a little over three map units an hour.</summary>
            private void Ride(PartyRow p)
            {
                ToolInstance t = Runner.ForParty(p.Id);
                if (t == null || p.InBattle || p.Attached) return;
                Move m = Last(t.Id);
                if (m.Verb != "besiege" && p.Besieging == Dale) { Leaves(p); At(p, 394, p.Y); NextLeader(); }
                if (m.Verb == null || m.Verb == "hold" || t.Left) return;
                SettlementRow h = m.Place == null ? null : Picture().SettlementById[m.Place];
                PartyRow foe = m.Party == null ? null : _parties.FirstOrDefault(x => x.Id == m.Party);
                if (h == null && foe == null) return;
                double x1 = h?.X ?? foe.X, y1 = h?.Y ?? foe.Y, d = Math.Sqrt((x1 - p.X) * (x1 - p.X) + (y1 - p.Y) * (y1 - p.Y)), stop = m.Verb == "near" ? 3 : m.Verb == "besiege" ? 3 : 0;
                if (m.Verb == "besiege" && p.Besieging == null && d <= 6 && h.Faction != "orcs") { if (_siege == null) { Camp(p); Prepare(); } else Joins(p); return; }
                if (p.Besieging != null) return;
                p.InSettlement = null;
                double go = Math.Min(3.2, Math.Max(0, d - stop));
                if (d > 0.01) { p.X += (float)((x1 - p.X) / d * go); p.Y += (float)((y1 - p.Y) / d * go); }
                if (m.Verb == "enter" && d <= 3.2) At(p, x1, y1, h.Id);
            }

            private void Prepare()
            {
                _siege.PrepRate = 0.09f;
                _siege.Defenders = (float)(_garrison + _militia);
                _siege.DefenderMen = (int)(_garrison + _militia);
            }

            private void NextLeader()
            {
                PartyRow next = _parties.Where(p => p.Besieging == Dale && !p.Attached).OrderByDescending(RealmWorld.StrengthOf).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
                if (_siege == null) return;
                if (next == null) _siege = null; else if (_parties.All(p => p.Id != _siege.Besieger || p.Besieging != Dale)) _siege.Besieger = next.Id;
            }

            private void Roam(PartyRow e, Random r, double x, double y, string place)
            {
                bool turn = r.Next(9) == 0, gone = r.Next(11) == 0, seen = r.Next(4) == 0;
                double wander = r.NextDouble() * 6 - 3, wander2 = r.NextDouble() * 6 - 3;
                if (turn) Heads(e, e.TargetSettlement == null ? place : null);
                if (gone) _hidden.Add(e.Id); else if (seen) _hidden.Remove(e.Id);
                if (e.InBattle || e.Besieging != null) return;
                if (e.TargetSettlement == place)
                {
                    double d = Math.Sqrt((x - e.X) * (x - e.X) + (y - e.Y) * (y - e.Y)), go = Math.Min(3, Math.Max(0, d - 3.5));
                    if (d > 0.01) { e.X += (float)((x - e.X) / d * go); e.Y += (float)((y - e.Y) / d * go); }
                }
                else if (r.Next(2) == 0) { e.X += (float)wander; e.Y += (float)wander2; }
            }

            private Action<int> DaleWorld(Random r, (string, double)[] more, WorldRun run)
            {
                double P(params double[] of) => of[r.Next(of.Length)];
                _garrison = 10 + r.Next(50) * 15;
                _militia = r.Next(3) * 60;
                var ours = new List<PartyRow> { (_me = Ours("me", "Grishnakh", 500 + 50 * r.Next(40), 345 + r.Next(50), 400)) };
                for (int j = r.Next(3); j > 0; j--) ours.Add(Ours("o" + j, OurNames[j], 300 + 50 * r.Next(30), 345 + r.Next(50), 394 + r.Next(12)));
                var foes = new List<PartyRow>();
                for (int j = r.Next(4); j > 0; j--) { foes.Add(Enemy("e" + j, SomeNames[j], 200 + 50 * r.Next(60), 408 + r.Next(110), 370 + r.Next(60))); if (r.Next(3) == 0) Heads(foes.Last(), Dale); }
                foreach (PartyRow p in ours) Food(p, 1 + r.Next(25));
                run.Weak = foes.Sum(f => f.Strength) + _garrison + _militia < 4 * ours.Min(p => p.Strength);
                Look();
                foreach (PartyRow p in ours)
                {
                    var set = new List<(string, double)>();
                    void Maybe(string name, params double[] of) { bool yes = r.Next(2) == 0; double v = P(of); if (yes) set.Add((name, v)); }
                    Maybe("withdraw_on_relief", 0, 0.8, 1.2, 2);
                    Maybe("relief_hours", 0, 12, 24);
                    Maybe("relief_radius", 15, 30, 50);
                    Maybe("relief_ratio", 0.5, 1, 2);
                    Maybe("storm", 0, 1, 2, 3);
                    Maybe("storm_ratio", 0, 2);
                    Maybe("storm_engines", 0, 1);
                    Maybe("storm_guard", 0, 0.25, 0.6);
                    Maybe("storm_whole_realm", 0, 2);
                    Maybe("storm_on_relief", 0, 1);
                    Maybe("wait_hours", 5, 10);
                    Maybe("caution", 0, 1.5);
                    if (!set.Any(s => s.Item1 == "relief_ratio")) set.Add(("relief_ratio", 1));
                    string[] lords = p == _me && ours.Count > 1 && r.Next(2) == 0 ? ours.Skip(1).Select(o => o.Id).ToArray() : null;
                    Give(Order("besiege", p, Dale, lords, r.Next(2) == 0 ? Patrol : null, set.Concat(more).ToArray()));
                }
                int walls = 9 + r.Next(16), what = r.Next(8), when = 12 + r.Next(16), ends = 0;
                return h =>
                {
                    foreach (PartyRow p in ours) Ride(p);
                    foreach (PartyRow e in foes) Roam(e, r, DaleX, DaleY, Dale);
                    int luck = r.Next(100), lasts = 2 + r.Next(5);
                    if (h % 24 == 0) foreach (PartyRow p in ours) Food(p, Math.Max(0, p.FoodDays - 1));
                    if (_siege != null)
                    {
                        _siege.Prep = Math.Min(1, _siege.Prep + _siege.PrepRate);
                        if (h >= walls) WallsDown(true);
                        StormRule rule = _storm.TryGetValue(_siege.Besieger, out StormRule sr) ? sr : null;
                        if (_siege.CampBattle == null)
                        {
                            bool may = rule != null && !rule.Hold && _siege.Prep >= 1 && (rule.Now || (rule.Mode == 3 && _siege.WallsDown) || (rule.Mode == 1 && rule.Engines == 0) || (rule.Mode == 0 && luck < 30));
                            if (may) { Fight("storm"); ends = h + lasts; }
                            else if (foes.Any(e => e.TargetSettlement == Dale && e.X < DaleX + 5 && Math.Abs(e.Y - DaleY) < 5) && luck < 40) { Fight("outside", foes.Where(e => e.TargetSettlement == Dale && e.X < DaleX + 5 && Math.Abs(e.Y - DaleY) < 5).ToArray()); ends = h + lasts; }
                        }
                        else if (h >= ends)
                        {
                            bool storm = _siege.CampBattle == "storm";
                            Fight(null);
                            if (luck < 40) { NoCamp(); if (storm) _holder[Dale] = "orcs"; }
                            else if (luck < 60) NoCamp();
                            else foreach (PartyRow p in ours.Where(p => p.Besieging == Dale)) Is(p, Math.Max(50, p.Strength * 0.7));
                        }
                    }
                    if (h != when) return;
                    if (what == 0 && _siege?.CampBattle == null) _peace = true;
                    else if (what == 1 && _siege == null) _holder[Dale] = "dg";
                    else if (what == 2) _shut.Add(West);
                    else if (what == 3 && _siege != null && _siege.CampBattle == null) _siege.Besieger = _parties.Last(p => p.Besieging == Dale).Id;
                    else if (what == 4) _holder[West] = "player_k";
                };
            }

            private Action<int> OrcWorld(Random r, (string, double)[] more, WorldRun run)
            {
                double P(params double[] of) => of[r.Next(of.Length)];
                double now = _hour;
                Besieged(300 + 50 * r.Next(30), 600 + 50 * r.Next(30), r.Next(3) * 200, r.Next(6) * 100);
                _hour = _from = now;
                At(_me, 104 + r.Next(60), 92 + r.Next(20));
                var ours = new List<PartyRow> { _me };
                for (int j = r.Next(3); j > 0; j--) ours.Add(Ours("o" + j, OurNames[j], 200 + 50 * r.Next(24), 106 + r.Next(90), 90 + r.Next(24)));
                List<PartyRow> camp = _parties.Where(p => p.Besieging == Orc).ToList();
                var foes = new List<PartyRow>();
                for (int j = r.Next(3); j > 0; j--) { foes.Add(Enemy("e" + j, SomeNames[j + 1], 200 + 50 * r.Next(30), 60 + r.Next(120), 40 + r.Next(50))); if (r.Next(3) == 0) Heads(foes.Last(), Orc); }
                int begins = r.Next(4) == 0 ? 4 + r.Next(8) : 0, what = r.Next(5), when = 10 + r.Next(18), ends = 0;
                run.Weak = camp.Concat(foes).Sum(f => f.Strength) < 8 * ours.Min(p => p.Strength);
                if (begins > 0) { _camp = null; _parties.RemoveAll(camp.Contains); }
                Look();
                foreach (PartyRow p in ours)
                {
                    var set = new List<(string, double)> { ("strike_at", P(0.5, 0.8, 1, 1.5)), ("wait_hours", P(8, 14, 72)) };
                    if (r.Next(2) == 0) set.Add(("caution", 0));
                    Give(Order("relieve", p, Orc, null, r.Next(2) == 0 ? Patrol : null, set.Concat(more).ToArray()));
                }
                void Lift() { _camp = null; _parties.RemoveAll(camp.Contains); }
                return h =>
                {
                    int luck = r.Next(100), lasts = 2 + r.Next(5);
                    if (h == begins) { _camp = "p_sieger"; _parties.InsertRange(0, camp); }
                    foreach (PartyRow p in ours.ToList())
                    {
                        Ride(p);
                        ToolInstance t = Runner.ForParty(p.Id);
                        if (_camp != null && ends == 0 && t != null && Last(t.Id).Verb == "engage" && Math.Abs(p.X - 101) < 2 && Math.Abs(p.Y - 101) < 2) { ends = h + lasts; foreach (PartyRow q in camp.Concat(new[] { p })) q.InBattle = true; }
                    }
                    foreach (PartyRow e in foes) Roam(e, r, OrcX, OrcY, Orc);
                    if (ends > 0 && h >= ends)
                    {
                        ends = -1;
                        foreach (PartyRow q in camp.Concat(ours)) q.InBattle = false;
                        if (luck < 60) Lift(); else foreach (PartyRow q in camp) Is(q, q.Strength * 0.8);
                    }
                    if (h != when || _camp == null || ends > 0) return;
                    if (what == 0) Lift();
                    else if (what == 1) { Lift(); _holder[Orc] = "player_k"; }
                    else if (what == 2) _camp = "p_sieger2";
                };
            }

            private Action<int> GatherWorld(Random r, (string, double)[] more, WorldRun run)
            {
                double P(params double[] of) => of[r.Next(of.Length)];
                Empty(_hour);
                _me = Ours("me", "Grishnakh", 400 + 50 * r.Next(20), 95 + r.Next(40), 92 + r.Next(20));
                var called = new List<PartyRow>();
                for (int j = 1 + r.Next(3); j > 0; j--) called.Add(Ours("o" + (j - 1), OurNames[j - 1], 200 + 50 * r.Next(20), 60 + r.Next(110), 70 + r.Next(80)));
                bool marches = called.Count > 1 && r.Next(3) == 0;   // one is too far away to be called, and marches to join first
                foreach (PartyRow p in called.Take(marches ? called.Count - 1 : called.Count).Concat(new[] { _me })) p.ArmyLeader = Me;
                Count();
                var foes = new List<PartyRow>();
                for (int j = r.Next(4); j > 0; j--) foes.Add(Enemy("e" + j, SomeNames[j], 200 + 50 * r.Next(50), 60 + r.Next(130), 40 + r.Next(60)));
                run.Weak = foes.Sum(f => f.Strength) < 8 * _me.Strength;
                Look();
                var set = new List<(string, double)> { ("wait_hours", P(8, 20, 48)) };
                if (r.Next(2) == 0) set.Add(("caution", 0));
                int id = Give(Order("gather", _me, Orc, called.Select(p => p.Id), r.Next(3) == 0 ? null : r.Next(2) == 0 ? Patrol : Siege, set.Concat(more).ToArray()));
                int join = marches ? Give(new ToolOrder { Tool = "join", Lord = called.Last().Leader, LordName = called.Last().Name, Party = called.Last().Id, Target = Me }) : 0;
                int[] comes = called.Select(_ => 2 + r.Next(26)).ToArray();
                int what = r.Next(6), when = 6 + r.Next(18);
                return h =>
                {
                    Ride(_me);
                    foreach (PartyRow e in foes) Roam(e, r, OrcX, OrcY, Orc);
                    for (int j = 0; j < called.Count; j++)
                    {
                        PartyRow p = called[j];
                        if (h != comes[j] || _me.ArmyLeader != Me) continue;
                        if (marches && j == called.Count - 1) { Runner.Ended(join, "joined the army"); p.ArmyLeader = Me; }
                        p.Attached = true;
                    }
                    foreach (PartyRow p in called.Where(p => p.Attached)) At(p, _me.X, _me.Y, _me.InSettlement);
                    if (_me.ArmyLeader == Me) Count();
                    if (h != when) return;
                    if (what == 0) foreach (PartyRow p in called.Concat(new[] { _me })) { p.ArmyLeader = null; p.Attached = false; p.ArmyMen = p.ArmyParties = 0; p.ArmyStrength = 0; }
                    else if (what == 1) _shut.Add(Orc);
                    else if (what == 2) _holder[Orc] = "player_k";
                };
            }

            /// <summary>What one of the lines says when nothing of the new kinds is in it: these are told beside what was told before, never instead of it.</summary>
            private static List<string> Old(IEnumerable<string> trace) => trace.Where(l => !Regex.IsMatch(l, @"^\d+ tells (?!of )")).ToList();
            private static bool Stays(string line) => Regex.IsMatch(line, @"^\d+ \d+: hold\b");
            private static bool Ending(string line) => Regex.IsMatch(line, @"^\d+ order ");
            private static bool IsWord(string line) => Regex.IsMatch(line, @"^\d+ tells of ");
            /// <summary>The line without its wording: its hour and whom it is about.</summary>
            private static string Bare(string line) => IsWord(line) ? line.Substring(0, line.IndexOf(": ", StringComparison.Ordinal)) : line;

            private static int HourOf(string line) => int.Parse(line.Substring(0, line.IndexOf(' ')));
            /// <summary>A line's first sentence.</summary>
            private static string First(string line) { int end = line.IndexOf(". ", StringComparison.Ordinal); return end < 0 ? line : line.Substring(0, end); }
            /// <summary>What was told in an hour with a held storm, by its first sentence alone; everything else as it stands.</summary>
            private static List<string> ButHeld(IEnumerable<string> trace, HashSet<int> held) => trace.Select(l => IsWord(l) && held.Contains(HourOf(l)) ? First(l) : l).ToList();

            /// <summary>The first line that isn't as it was, in full, though the lines may have been held against each other without their wording.</summary>
            private static string Differs(List<string> now, List<string> was, bool bare = false)
            {
                string On(string l) => bare ? Bare(l) : l;
                int d = Enumerable.Range(0, Math.Max(now.Count, was.Count)).First(k => k >= now.Count || k >= was.Count || On(now[k]) != On(was[k]));
                return "after " + (d == 0 ? "nothing" : "\"" + was[d - 1] + "\"") + " it is \"" + (d < now.Count ? now[d] : "nothing more") + "\" where it was \"" + (d < was.Count ? was[d] : "nothing more") + "\"";
            }

            private JObject _packed;
            private JObject Packed => _packed ?? (_packed = JObject.Parse(Unpack(string.Concat(SaferOldRuns))));
            private static List<string> Lines(JToken t) => (t as JArray ?? new JArray()).Select(x => (string)x).ToList();

            private void AsBefore()
            {
                foreach (int order in new[] { 0, 1, 2 })
                {
                    string name = Orders3[order];
                    int moves = 0, words = 0, lines = 0, zeros = 0, never = 0, tried = 0, told = 0, held = 0, fresh = 0;
                    var notes = new Dictionary<string, int>();
                    string firstMove = null, firstWord = null, firstLine = null, firstZero = null, firstNever = null, firstFresh = null;
                    for (int i = 0; i < Worlds(order); i++)
                    {
                        List<string> was = Lines(Packed["runs"][name + " " + i]);
                        WorldRun run = Live(order, i, Kind.Plain);
                        List<string> now = Old(run.Trace);
                        if (!now.Select(Bare).SequenceEqual(was.Select(Bare))) { moves++; firstMove = firstMove ?? "world " + i + ", " + Differs(now, was, true); }
                        else
                        {
                            // a relief's own option for asking counts without being set, so only its numbers are held here, whatever else its messages say now
                            for (int k = 0; k < was.Count; k++)
                            {
                                if (!IsWord(was[k])) continue;
                                told++;
                                bool hold = order == 0 && run.Held.Contains(HourOf(was[k]));
                                if (hold) held++;
                                if (hold ? First(was[k]) == First(now[k]) : order == 1 ? Numbers(was[k]).Distinct().All(n => Has(now[k], n, 0.01)) : was[k] == now[k]) continue;
                                words++;
                                firstWord = firstWord ?? "world " + i + ": \"" + now[k] + "\" where it was \"" + was[k] + "\"";
                            }
                            List<string> said = Lines(Packed["lines"][name + " " + i]);
                            if (order != 1 && !run.Lines.SequenceEqual(said)) { lines++; firstLine = firstLine ?? "world " + i + ", " + Differs(run.Lines, said); }
                        }
                        foreach (string l in run.Trace.Except(now))
                        {
                            if (order == 1 && l.Contains(" tells relief_asks ")) continue;   // a relief's usual 24 hours hold without the option
                            string kind = Regex.Match(l, @"^\d+ tells (\w+) ").Groups[1].Value;
                            if (kind == "camp_attacked") continue;   // told of every camp of ours
                            // these hold for every order, with or without the new options: allowed, and said
                            if (kind == "not_begun" || kind == "storm_not_begun" || kind == "storm_begun" || kind == "lord_lost") { notes[kind] = (notes.TryGetValue(kind, out int many) ? many : 0) + 1; continue; }
                            fresh++;
                            firstFresh = firstFresh ?? "world " + i + ": " + l;
                        }
                        List<string> bare = was.Select(Bare).ToList(), zero = Old(Live(order, i, Kind.Zeros).Trace);
                        if (!zero.Select(Bare).SequenceEqual(bare)) { zeros++; firstZero = firstZero ?? "world " + i + ", " + Differs(zero, was, true); }
                        if (!run.Weak || was.Any(l => l.Contains(" is already coming to "))) continue;   // the older code warned here of a missing bar, which an order with a limit has
                        tried++;
                        List<string> not = Old(Live(order, i, Kind.NeverMet).Trace), then = was;
                        // with stand_hours an army's order may go on while it stands ready, so neither how it ends is held here nor whether he is told to hold or stays by the meeting place
                        if (order == 2) { not = not.Where(l => !Ending(l) && !Stays(l)).ToList(); then = was.Where(l => !Ending(l) && !Stays(l)).ToList(); }
                        if (!not.Select(Bare).SequenceEqual(then.Select(Bare))) { never++; firstNever = firstNever ?? "world " + i + ", " + Differs(not, then, true); }
                    }
                    string of = Worlds(order) + " made-up worlds of " + WorldHours + " hours";
                    Check(moves == 0, "contract The options: without any of the new ones " + name + " does in " + of + " what it did before: the same moves, storm rules, endings and next orders in the same hours, and as many messages of the same lords: " + moves + " differ" + (firstMove == null ? "" : "; " + firstMove));
                    Check(words == 0, "contract The options: and its " + told + " messages " + (order == 1 ? "give the same numbers" : "say it word for word") + (held > 0 ? " (of " + held + " told while a storm was held, which may now say so, the first sentence)" : "") + ": " + words + " differ" + (firstWord == null ? "" : "; " + firstWord));
                    if (order != 1) Check(lines == 0, "contract The options: and its line among the orders in force is the same in every hour: in " + lines + " worlds it isn't" + (firstLine == null ? "" : "; " + firstLine));
                    Check(fresh == 0, "contract The options: and nothing is told of a limit, of hunger or of standing ready (" + fresh + ")" + (firstFresh == null ? "" : "; " + firstFresh));
                    if (notes.Count > 0) Console.WriteLine("  note: " + name + " without any new option also told " + string.Join(", ", notes.Select(n => n.Value + " times " + n.Key)) + ", which holds for every order");
                    Check(zeros == 0, "contract The options: with each new option set to 0, whatever near_hours says, " + name + " does the same: " + zeros + " worlds differ" + (firstZero == null ? "" : "; " + firstZero));
                    Check(tried > 5 && never == 0, "contract The options: beside a limit nobody reaches the older options of " + name + " go on meaning what they did, in " + tried + " worlds: " + never + " differ" + (firstNever == null ? "" : "; " + firstNever));
                }
            }

            /// <summary>Orders carried over from a save the older code wrote: its own records, put into the world of today at the hour they were written.</summary>
            private void CarriedOver()
            {
                foreach (int order in new[] { 0, 1, 2 })
                {
                    string name = Orders3[order];
                    int runs = 0, wrong = 0, fresh = 0, orders = 0;
                    string first = null, firstFresh = null;
                    for (int i = 0; i < Worlds(order); i++)
                    {
                        if (!Carried(i)) continue;
                        runs++;
                        List<JObject> records = ((JArray)Packed["records"][name + " " + i]).OfType<JObject>().Select(j => (JObject)j.DeepClone()).ToList();
                        foreach (JObject j in records) j["def"]["json"] = (string)Packed["defs"][(string)j["def"]["json"]];
                        orders += records.Count;
                        int from = LoadHour(i);
                        bool After(string l) => int.Parse(l.Substring(0, l.IndexOf(' '))) >= from;
                        List<string> was = Lines(Packed["runs"][name + " " + i + " carried over"]).Where(After).ToList(), all, now;
                        WorldRun run = Live(order, i, Kind.CarriedOver, records);
                        all = run.Trace.Where(After).ToList();
                        now = ButHeld(Old(all), run.Held);
                        was = ButHeld(was, run.Held);
                        if (!now.SequenceEqual(was)) { wrong++; first = first ?? "world " + i + ", " + Differs(now, was); }
                        foreach (string l in all.Except(Old(all)).Where(l => !l.Contains(" tells camp_attacked "))) { fresh++; firstFresh = firstFresh ?? "world " + i + ": " + l; }
                    }
                    Check(orders > 5 && wrong == 0, "orders.older-version: " + orders + " " + name + " orders from " + runs + " saves of the older code go on as they were given, move for move and word for word, over another save too: " + wrong + " worlds differ" + (first == null ? "" : "; " + first));
                    Check(fresh == 0, "orders.older-version: and nothing new is told of them, neither a question nor a limit (" + fresh + ")" + (firstFresh == null ? "" : "; " + firstFresh));
                }
            }

            /// <summary>What the code from before these options does, written down for this file's end: to be run on that code only.</summary>
            public void Record(string file)
            {
                Catch();
                var defs = new JObject();
                var runs = new JObject();
                var lines = new JObject();
                var records = new JObject();
                foreach (int order in new[] { 0, 1, 2 })
                {
                    string name = Orders3[order];
                    for (int i = 0; i < Worlds(order); i++)
                    {
                        WorldRun plain = Live(order, i, Kind.Plain);
                        runs[name + " " + i] = new JArray(plain.Trace);
                        if (order != 1) lines[name + " " + i] = new JArray(plain.Lines);
                        if (!Carried(i)) continue;
                        WorldRun carried = Live(order, i, Kind.CarriedOver, null, true);
                        runs[name + " " + i + " carried over"] = new JArray(carried.Trace);
                        foreach (JObject j in carried.Records)
                        {
                            string def = (string)j["def"]["name"];
                            defs[def] = j["def"]["json"];
                            j["def"]["json"] = def;
                        }
                        records[name + " " + i] = new JArray(carried.Records);
                    }
                }
                string text = new JObject { ["defs"] = defs, ["runs"] = runs, ["lines"] = lines, ["records"] = records }.ToString(Newtonsoft.Json.Formatting.None), packed = Pack(text);
                Check(SaferNew.Get(typeof(Notice), "News") == null && Library.Get("besiege")?.Settings.ContainsKey("pull_back") == false, "this is the code from before the new options");
                Check(Unpack(packed) == text, "what is packed can be read again");
                var cs = new StringBuilder();
                const int wide = 190;
                for (int k = 0; k < packed.Length; k += wide) cs.Append("                \"").Append(packed.Substring(k, Math.Min(wide, packed.Length - k))).Append("\",\r\n");
                File.WriteAllText(file, cs.ToString());
                Console.WriteLine("written: " + file + ", " + text.Length + " letters packed into " + packed.Length + "; " + runs.Properties().Sum(p => ((JArray)p.Value).Count) + " lines, " + records.Properties().Sum(p => ((JArray)p.Value).Count) + " records");
                foreach (JProperty p in runs.Properties().Where((_, k) => k % 11 == 0)) Console.WriteLine(p.Name + ":\n   " + string.Join("\n   ", Lines(p.Value).Select(l => l.Length > 260 ? l.Substring(0, 260) + "..." : l)));
            }

            private static string Pack(string text)
            {
                using (var to = new MemoryStream())
                {
                    using (var zip = new DeflateStream(to, CompressionLevel.Optimal)) { byte[] b = Encoding.UTF8.GetBytes(text); zip.Write(b, 0, b.Length); }
                    return Convert.ToBase64String(to.ToArray());
                }
            }

            private static string Unpack(string packed)
            {
                using (var zip = new DeflateStream(new MemoryStream(Convert.FromBase64String(packed)), CompressionMode.Decompress))
                using (var read = new StreamReader(zip, Encoding.UTF8)) return read.ReadToEnd();
            }

            private static readonly string[] SaferOldRuns =
            {
                "7b17c+vIkSf6VbCKuNGSjabx4FNyd4R3Zzye2DuzEWPHOibaDgWOCEmcQxFakmpZ99zz3bcy64ECqgoogAAJUuU/3EcgHlVZWZm/fNa3q2X6uLu6/Xb1Jd2t0qf06vbq29+2f9t43t+u9lm2/tvVLfkX+/FvVz7/7etqs6S/0bvED8mX7G1Pf/m3ZPvwnO",
                "68bOMlGy/dpC8f3kOy269TL9t6++x943vvyWq/8zZpsvVWe+8Rrj+n3iZ5SZfeOtsud97q0fvI3ryn1a8pec2HDzdsPDYi8vN+5P0recVD8vLqfXlbrckjXz7wLXiHt9yu1mvvbbNOdzt808Nzlu3IEMgt2/cV+dd1unlabdLdza2336Zf3sigyQsfV9vd",
                "3vdekt2OjGW18bbpLt3iIJbeNluvyVUyVTKPpxRe5XsJmcc7mW2K80iTh2cyjITMKlmvd3zc5LMw9XS7wxfBOLfJi3f9Dr/CX89vL4Rar+vkI916ZHXSDZkR/EAuPaQwkFfycLbBF8I8NusPL3ncp5R0ZNhwLXkiN92MvL88A7GX5MfsEX8HOv2w89Zpss",
                "T3P6yWdIngR0YIMbLdPtu+3OE/xUvIGlDa4frAb+SD+XvIYHAqMJPVyy5dP3rvq/3zcpu87+hwnsjieq+rh690WnQkhHpAPHg0/ZW8O6Fv/69stdkBt5C7fk13YgZ3+UcSwj4ZW2scJBIGv0LmSZjMe8heCEk108Xpjbz/zJni/TkTN9EVyehd3jX+h7AI",
                "YS6yKsnbek9eQxYEV/SdLDG5cZvukeMTIAl8+jp5SsgM9urKinX0kvUuo4TD9z2vdvk6bIGL1ym5vsRFeczetoUlJh8l1338EehMXyQxWILshW+m/ALvhH2yv7nz2HbT0QrY+UuCK85Hg59abZ5w7MiM8AGY9eZpz3gdNtguJfuGvHqTfcmWH0C5BPYN+d",
                "IL7JgbSnGcNt6KhBZ7XDAbXcdtul6lj/TlL8lX3PFsSRK2AmIf6W7lzHcLfyQPe774L3RJgJ7wwpQy14uPD8C+BskEk4W9/AG3JZsdoerI+wOVNQ9kLSmv0tF8ScmdZH+SL7xu09dkm+xX2YbzAhEK1xKpt2/rlNDhrzDzRLzg6Y28Mnv3QeYx4pFPpWRM",
                "2duayEMiO8m2IGNKN9nb0zMVM2QEH3SzsB2OSwPfSJP1Cy4E7lq6Z/EisDnhBCpf6bsfV0/Pe5SqSzoHKnmAi64TIMaWshcsE7LVnrAvsABeVT5748PO2aIMXJElJqPceI/b7AXf/ZhsgRf3ijbg25usC8hxuJctNfnkA4hRHMCX5OErvJ/uVJ9xgbdMPo",
                "ic36/WTMwnGxAJhPKMMMhVP/BXEtaD9d2xnX1PaLJO7+no78jbcBx7Mg6yFPuyHPCiGy/Zfd1J+1biQJBJLylj0/tsc0+vA+vsyCQ+KCXggXecE9uneBMZX7LfwwRRsJD9SKYmCREcVsJ2AXlwd+uRfQSUYh8nm5YsakrWk4pXXGR4KmXCGlgCNh2RK/kb",
                "V0AWUJSEp14IWWAt4BqIVVAXlFXIWpO9Py1wGjAr+eMDGf0lg/fTbUGfoWsNPPhIFQnfkChdVmyooEsLlKRckOBiZUsvwp2KmoCyBuE/ohIITZ4TomEytuuBe3GBqUi6AyrRwZDNBZokhwX5/GWx8YCbgfItZwFUcMmaXCT78SUFbFCeB0x5hdOkihiW4w",
                "XQDwwY/gBhQvhoyzUPbmWmL4C3BC/4RDbvZVSU0xm4RMCeMssRQr6hilvt7/BOtifovk72RaKiqPG5jGG6dbW/FVxIqUG1L5dP+7ftBvlutSEjBu2wx837tkehIU2B0Bb2/Q7UFXw+Qz0KUyIi5Y6RHnAEe0V+pzxQoaG9p7eEiDdOYsoAQMwHMvItQRX/",
                "svqVqmqGGkCL8wWjmwRUFvBzvqI+zORrmr7uAKfA76AfCOGeMgoQ+B6FW1HIEZRB1xTuIn/AIuGWRn5ar8jKLwEd4HqXmDwjPHgr9iN9D5AcKInKBdZalYh0GVa7zQ97vvTLwiApZdgoAX/+Y8+Q2pLcAY+B8t37OaLDwXK9RX7aUenCBk7gmgz3npCw9A",
                "Z2N1AJ/qZYTl4fJkfxjxu+TekdwBIZfpODK/Ka60QSWWS62Y0slai5QKTRA2rm0t4UTMK0LudRqswIl5VUKPsBWBj1EbMQ3rPtjqqHd1jPjx2VZC9EkYDgvaUgHrYBIAF4IleLZBs9A5raEhrtUM0CBoRpw72oohg8Wn3Fp5mdkG9dFAJUlL4Ak1BJcy1o",
                "8IFvY9pOKAtk6CJCJzIUhD78zbiE/AX4k0CMf4YZIBnhE4SGG8amcDfl54d1Rr5wTdb41xXB4MBxe4oGX0HuCGOGyysy5KcteREdBQjmOwBQxMRLtmQ9t3TrvONsAIGBFCc/+/zN+Fa0hqji26cbsr0eCTUQdqIEpdocgP0asCxwAGHB15SMPRrNuTn3to",
                "EX3z+uswy3WeCjsubW0DZN4TW7O9RL9B2PgDHhImgkwQhkaglKyjVBunycOCKyRDBehASU2CtQtQ9fCbBYem8AEbw4YJ/h0HTHTTFQULC92T6GCQGAg82XwRtxgYF1qCzj0kpoN6b3fD5hamLS5QQOFToZt8XI+zP58+EZMTqw1iPZZMv/ettxKEI3anAD",
                "Q6FwNl3mCA7vIeoT+eHWExYpbjTYE2IvS6hV7DhmgxDRSzcqIhe2PWGxR5KTAKHcPTA29RTQzU4BA/IEwSBp7hYArU+EOUfjsIE5I0vW9xaXUYLHexDYe2CFa3wpijEqPlYvbIcRRn4HJkAYgZK4hCFw4ZmcQjiCX0h2+c1ITKZtyKRhlHQLP6c5rGJ6P1",
                "cguZBlFiwIQZgdVx3kPTJDSb+ggwM/L0E+P8dGsO5UDuRjkaCCHsLc0Z1DhpqjxhVFIukSBwZy9E7RymWk/ojcrGIqIXqF3qZQpcBGWgsHgTk1K3awpshY1wdh/ps7xSD/YSfZubBiRDd8ZZJkwgWG7EEBK/yuAKDXVLByEMLsyET2TdBxs8/T6wCBwZuD",
                "jA1/fdlmX1NwHdAXZ5QvORJmcBQ03I7AgE1KzXhKCTpceDWxPuDj3KFGVQfhsvIrE+ZdIu/8IM9cS7qfQowb2be3l7brPXn3XvoRWQZ+32/fUnGVUxx+YI5FuAxsdY+iDX74JRr7ILsXU5/89kx2JPLAPmO42ewd/NvV3/38rZTr7tHyxveGI/LWYBT53s",
                "RnYoeqUyHbDJJHSFX2wuXqDddfJ4youiNw9p3BMPIRVTxx3LICy4BAXxBBTIgwhpIcKYgDFOtttZEhXPZ+y36WJcxqCziGfr9oUlEDbZWLdJ/tVa1JKu3i3CKlGqfSGr0xrAgQkC4JWYmYrEfAlxpXF8e7EytMH/NhtC/JK9ngIF8IQcBrgUijtAJ0ukj/",
                "X6kfFGdbGgzKABxEjOwWwxBkj5+QbbdeTOnPPH03TH7UOvzuvMZ+XGa3lRzWftktuGFCTXYPgojaVfkFhafuLncQ8ocjX5qOxiMt/IR3XmD2qF4XLPYfTL4vskYEBwOhvqDPHKEZ3QKESCAIqPNnvfqaIoREZcmggwRqycO5ayPH4hzCIPejCYp7OXeKkw",
                "+QO0BEgk6DN+wkZqfQijwB/4CBUPggNB01jKTn0F58fFuvifANuYuK0DwDdy5bZR0dfIbDhKbBBS/4V4vO1eLsKcSBF+CLGQELpLgjkJHZPQw4KO5XASZL7ikiCD5gDsVNwwZH9y5um4jvXCEAqPOcoQB5SreEOsV9VGJzXcQFBeVzui4GXXZMOz4SW2wH",
                "/qJr8GiCDABH7I6MYE+jTPBh6ckbBg+k7wAZEa6xmAxsZU1ApyDoBIF/UIIkMseJCBDuHF0c6I5+E3cdJUQn0SAqBUAAEBqFfsmbpkqGG82uBiNonz59EFNwjwTZ0cEzmiKYWcPklMXwmbVnoBSsEAR8mFFyA0xK4xTP+ulvwCNGkPkKkSC8xAcvZ8EIJr",
                "jv9ZapsP/zBm+nEZoi++bLjhxMcAYhzhgFvywMw1sPOJpq5pxTEH5IXJibMx9IoCK/XI8JQZBq6JPfvWb70mhgHaSdFKrj8FsokGv01HLblHvSdrmLjj7zsePLJLPDD4RVybYji0SmsqQ+JyJ60w2PfDKX3BcEMBgkDTXq5imjziyxX4XszcnpS/QjipwT",
                "kDmnkq8pE+E4vx3dRh8UzFdqQJ85PClDbaiBoGct4Hpw+pVGpsEJ96rgm4nlosSWmaYoyV+oya2Ic7QpciJQ6cnldFaQWx51FlPn8Qf3nwJPCdceoh46eTXi7cs8VZwtZes9Z4UdaPhbpnHJwu/N+ksHqCS4HVD9EKh04vBJFkpCr/2QQ9+V5PsoY+WScL",
                "kmY6Zms3ZUaJ3SUY2iCQ4sGC1gZCULlnl36RXYlED5mPEUDUVLbkoI61yXFOfNLfXjSP446uFWA3t0s6N4yC0Pbnh81Ps5Ab0YXJw8SvgFrIYd2inMqAb3fglJoP5HfxgN8zzDClP7dgWT3AzZRWrv1Lz1zsmpiUiJrNWWiFR2mbkcmJJ+WS1/BEnwTHDo",
                "j2LPIAuRvbon+PqGYzvZ96F4Se8UDyl1/qD/pwNnKUZFqn2lkLTTwFcK3pBufaU3I6IKduguZbKF+rPIRHXiRIoOy6IO5ElQhLi3Rf+oi+rnQqzzqH7+Ku5nusu1DXhkyLNfNxRHKrNhgvbLlrrLd2jQlbwwNBxLHSzIf3zI+YhhuXZv6NWVFoNA3OI4fD",
                "EQurbCRwlrxpybFgOivCY7YJm3MrdpeUR4Ty2jVK+1hfaS2DlEza01Z0UMoBx4NqusayIumP+HBu+/pETs3VQ6yHAr2rvIAAIAOW+o95qnEhTVr+Se/5JSpxEgZDWAmS8zizgWlXnthHU6uhB3LIRIjeKntFzcSV+xYhB7zvGfzzQg4nH0l7LYMnP7Ug8O",
                "7tEd36Q7zxxpVuLMB7NA9VrzbILCAufBc+4OlXLeCp8IqOdMk76i8ZNiuCrZKCvJkMRquWSCDF3FQhgzu0qiwXu+de8EHzKGUNKA/h14tcCjoNaY+MhzImRuvS0la+TpFxtqC4I8ZiYy4FSaQcLco4QPUkjX1Xhmcx98ILngpYnxjUpdsyCsAAhCxOkW7j",
                "dCRBFtyoGiEfYa43xVm81+iSi24ChSWilwdOxKMTn6HPOIMEDBviXl7u1uBJwVQlwfM1CmdDD89XPt/ATYmnt/8g2y2uxQg9Jg7EvK3BSI0nNBJgUGwJiQHV/bVAKB6PFBTItB0pJUVtMaIai3eXv5UsrgpK4jXFC6BORjbJszyrHEzc0HS/YC5xuhHeFb",
                "yrbfRVSJGBt7GlHifAyJejQ4Ffztykf+JipVvYx7bKdep3uUaOjSSx7fnlJ6CdwP9Cr4Jgu3ERxFAG7hEpDmnsfLfgzzB6WLAb8X4Kzxei7zxctB3t/DDi9PIStNighbdapUoIjvFa8qd0OIsXwvuDcgdaBwEVD3svh8vmCYPESv43aT4obkp31ajg+ym8",
                "i1YkkBXoe9Qnj+W7L/Tj+9zNgSgRxJ8qAkU6AEjqOEyy96+N4VoyowG4HDN3zC7CoRV/TKa/aV8QB8Evdh8hUTGgRLqi8FPELEAlE5abN352YPL5r4YYei/dtL+v0H7mCnsUiWWVY9Eho3/hkU44Yms+bJAfwKIcE9vhjGyvQ+rrv03Lv380/i8m+9sDgl",
                "GrUuT+ovwilFBowzBMOZ3ls9arqnvJ9+Yt9XYZD3e/4bkwE0+YLMwC8K4RsY+Evyj+vQRzf0dWG2Pv6E+5XDS36Z8KV8zfemN+Q6yNbCrTel1eUcTsPfTE7JMiKErVGg0x+EUH7MQe63unl916SeEDEPdPZF9EJOavnWy/S/87w94NBCygtgMPRegpi/wz",
                "/znBfNigYCw6BqYXnERNrJmbtyhgnBUgzcopK/FTTLHnX0qmE5VENspqUlRYnX4zYDPrfgooI0Rm31vWJI5T18nY8I/AfyYGxYuKwKqj5NqSF2Lyr0++3bBr2EP3shda/KI7AYgKThQvy893dpCPkqKWqD13KggkAxBEz0DdHSPSLca7KZKHi6Zpep23IJ",
                "P7B/3hS1zTOqOqdqzl/VqILIPAWUoAWD82cQW+yKJELkexSF9Lt+9ZFPPX/32XKJ7IYaUDNNzHngYFIng9iGKm7DEvxUtRnqAV0uIizLbaXroFB0QXjuG/rkrwkm9n5zprS/+f7/CNdL33pYOMM1i339Tb34/YbZc+A+4L6DZM8qOHKdy1zVZOFH3p/SUt",
                "WuXWEKLjV5fecq+1Nu3cbwhNtsSJ+MVWdx3UcVtbgKC8sGCV8v3Fr8MC8LL8iHonkYVgMFigxWm3u0A3GyUm6o4VslUcOSlL/lT35nLgSh8O+4tpfm9h01hRYEQIBm5P13wT5EJY0Ommbn6FArmY8GD+u/3jc+1I6gDiAyFlLwYVFDFWEek2zOr/AJwR5c",
                "IaKJ+ZJp7A/9et7v2TMlPtbP+VMrHpZcXSIJK6P+bz9BKiArob9HXoDyJEbZYtw99/dc585dobmuGSNJP/3Wi8aSdHnb0OAxMenIV+D2H6W7b24K6/sz/xZeoAyAgyffe0zWu7Q8Rv4jVD9Y6Miye5oK6yKT/xNSrtCsgrP7rZpfIKcT0Cxrhp3pIJ+5NL",
                "rhurGcjlCdg/CNJXvBuOE131ulArC3PKIORsBKRype/vBMX87KvR8faZhWmz6QZwVQHiNEkYvdZNYJ8wJ+KR/goxBxp1FBbRIAGb/IGmTaAFySWAD8bxAogXzJZYbbf/ecbfdSAsh1Kdftyzp739G6M9othQdzpNw2Gj65EanoL/wbhFh0gZlwuMOy3F/V",
                "1CvIEcyT82FeIKdYyZBITxLpRSyMhBnKwEjkJUuaH7VMPm5oqJWoCjLFx/RdpKOmUHz9n2DX8GAkkR3e/3kjK7/KMCn7nSfDgheQU4QS/SmrFtSdyg2KJ66l6I8iOOTfLCSHdPsBooO+BX8lU8pDTJWyQ4lhDV54SIkxOzRSazKPFGHjN0puMqYpsa1QlE",
                "55EsQt/3C+LN+7kT9Rf/Knr/1XREIS7rHg0EL0E7mzFKCssZbyWGIOrZTthV++x1tVJKwdVjlEqfFccUFNtRD0phJZKUB2Wu+2p5ATBYTSfipvCUFDHaXSNm2LLalvFkXfT7yjBQ/qYyyfDoeHR0SsRHSyYd/A6iRp0DgOLJ3N+3bxok9aOfeI3ZpoOQ2m",
                "KvLRVXbRKjTIOgh16zG2WGkuovkPv6XCX8G73m/IDyzWZw2Ge4HozUbQCnrz31VkKeUsUE/bPVk/LNcF943OV1sOsXGjiteZf0m21W5bEbLr2WV7IF11rthGr/zOy2FYpp3wt+p8q8K1qqnlzQV7TZ8lkAePCADvWJ6R1FEJM3VgA7EsrRv0zha6y1BXs8",
                "oIHG/4nvobzOvmu6nRTKcOXD3KK1cm/pxb2wzuFSzuovgYFsvBVlYybms1VSkdyRBiYfnzVBnp83V9t4ft93BpnU6zgdko9uk/9hSEHGm30R0ufMG1dhZW6IptCOViuZkAJldkawNhmhvOpdBAqnCnQAAsVY5DAG4nAA3w/eIexuW/8cJRNLEBh3lWny5b",
                "T2diSWFOxcZS8vRvblnqa57eUx78d6sWV2WbTVcJZmPCIcjzReWWXG25LSapIsTbrqA+U5S6FvN+nzEr+MYvprs3rPG5k6UTdjGkeURY59OGr5FDf7Yxxgt5+b/njoE69gRXn+zDZgwDvFkOmNRwnDYRVNhNah5omXO0rCm63nCWhFI5eJXO/ie24mEOAE",
                "oHOb0b0rQgu5uV4KGsxIq6ldQDMS9B8+srK/ZgcBRYjItUdLyZ310Ws224SUqQzcWeyKUVfMbsu3vUWrJTWOaU/LHfemFkY1Er6bmaHEKs6WPLdk29VOJDoH+jMVk9Qycj7xtt6sOGT8URu83QJmlFU3CldkmSr0R0UVyhb4Nq3Be1kGvP6xTv9H1QqD8I",
                "RxjK3bCUvigst3/7daeq0MrVVsM1NumkMiZClpAhEfMhNkIlRFMFo0lDdEQeknse2QgdJV++brbmXFUsvZWTTm+llFUIp+syVqsbLn0r3P7d1HLJb5QkK/WI0+XEHgAej4kLm8HAZnug6+wELecdKzmh/uOH5SYEdbkJJovO0vmpZsSwYERpXKK6w3YBSu",
                "UgJqNS2zqOYwimXopjFKAgeco4EJD8pRXt5p7lJL/lCm54SK8RTyDWYBHFwkEGTLVU6/Bcwwp6GTWzvfq15l5LXIAItPnnA11uS+4PVNOf85aSlKIUDqJ7iLoLSzkv6WaP8RrqSWyW9UKfgtltmDFxTX00IG+v6a833KhDsbITV7OtKD7l18q7OyUUwy4M",
                "jf2eFctVHFwppwaoqNknK15nJ2jo475hoEn0zntPPpBVS8slzcNuvVqugzasmPNKBVE0W2O/hQjAUksP1gBbcSLTEnpsPVlobS2kAvQswnZwWd6QFHjzFo/3QPOatt1AYUEtDe7ihJgGbUglOb9o5jC5rqN7PgeF7Nzolb4m9TEqTOq2zYQOLx8wu3E7ig",
                "0o5GLEMTDopsCeKDiWQoe+sjGBvSxEFx9B4SM8x0v5DvQcupXTkEWSV+lzj8lqXXopzYXTvrL8MFkseJhVmcJ/8P+ufAqOfzWcisR+1J6KBJav/lSk/6BPYQk3L7RXOYl2903WL7gLoN1ZYRcwQ0puQUxdNKByRLuk1ZYfO0QbeMohHhpBRCTDO7FxrIpV",
                "1NLJA2Ai0naXGe2WP/L+F/vwLdZ0QfOZjzscDau0hy5Sefs8MOvxc7wOB8PzSIb8K/BJ5BXa/cJnoFiYds8ZrxvOoFk8K8pe0XYGLMRJDQoo1smhNs8kgoHfSYFNqXLaomoaiSROuqD4D7+Mi/TDjneqlw8wAAyf13RDKVs4mvCul4SeYAqtUlHVXQC4RD",
                "XCYOG+D2E+0GAt0zoCm/kMnu/p8FE8rtaE0AkroOOTQRC1gsJ9fBbbKtN1kUvzecckRsA5JeAP/DyLR1wbRDTSQ7J5JlbU502ryWsmUiNX9o58RdmSsTJ7UYGf1/YTjkRn4op1hTOePEFe8bgCtx8W6d/lLqoNa4OFRzbA52C0yzfqnBB5ETsWBRXcQduv",
                "AQAmLCeVPtBeRnm+Oe0Cw23Sa+rpTHY0LYa12aXRBspDVEWB4L5hO1Q4QkTyrfcnuCU/0QFszc2Nx85hEG0CRRdp5DBknU3KnHLYFIXfSHcZJCzAboZkMmwV/QRkeXutas/+B2bywpcRs1NZQ+hNhRFsx/c0+crMXjE7NjaC9G/yrvF46TmVO4vTw1l8ca",
                "YXez1Tvkxo8P7yBVqleACObna+Shxfmi5+dw3ebanilp1alUvIVKYKV2FcYco17Pou10Iko1KHJoKjmHWfzLtN5sKainIh07GJ4Be56ST1qzLqlLrEFBtqzyLfm/rEcAwKH6O8mueUiCYhLHNLcDD7JtALercRgt3xtiop9diDJz+V3sBXlmwLXE5N1wap",
                "CcA6y77W9QCg90iXSooUfs99i0V8VgJWB2EubqQodj6AjrT4PvrOUvJ9zpS3LL0nD3vAm0c8BZ/ytKQcbVPxc4+NLhdqk91zq7JmpCvaCI56YpnAYhUCLNOJ5ghJQySbm46fgZRiv0uVPaiuw0t77yXD1Ily2U6NaZ/Hg+VsLXCG5hgIcj4V42X1tWQ1Ap",
                "xLtk9poQyEvk4ZQolcotRdPnEC3TLQYTNDk+cdzySivdOLyIvnkI28P7Mtd5tvfOYOofNEw7QwT8iG5AzzvsnjNOy8iu9SwzX+G2bKFWsFGRjwGOYp96XMz/HIQzG8M9EGhZYveW4qliQMAhaxp6z+Vxo0XKI3lIAgPFwNgjnoLuVHn5H/q2YC1TilBalW",
                "Swbf5TrLLZGyRLrdrNobctoE23XfFW1GlTbXIUyhGzZ8vnJ/5/+U7blciplVAgxaPqAytzhkGcR9mbmq+lTKQlYUNIg5CIEq9M+7rH9G3oGS9vNt344krBlP1Eta/VpSYdBQDH++9etP/GoKpNF/R6ubOynSZhWoZt7496wkhcV5lDx3QzNKucr7ERujp9",
                "ZysEat8D4WtipF73krnjrGR3Kmlghtbk2zOiT1WbIR5ZBc5yZLLRv9RclV5x4Q7uFjpySIblTHnd4wdCoTtZjgZVafDgH3pELtxabNBpY7XVRG4XUOnZJU8lUNXNQVI7Gp6F0FSPbZ2MFGEtSoGb6xzYqGchWv5FV3oUGREPLAcQFcQgxTo+RHyGWb0vTy",
                "WjOFwlIgAY+nGLBOOeIEi8UuMuvyWLD2B8Egira536Tv91BaWO6nUqN4LHm+8HrH/o79B8b+3fK8yDowsLkSqciDU3LorsTJpVQF3Yc5x5o/XWJYvxj/Y6tCg+/Gz2Oahfi8JmHiKQEPvz5fgv7WMF3ij5jvDZFwqCXgOeIrGhKnoT/pPFgWpWaF03DSMU",
                "woD0hgLJ8ffkVw3jMLHuHLlxnvXwdt2gmh6IDTJWu9Lg7UUYKyd+K0X3bYJct0pJ152TeKo8kz4QFy5VOCqbI68r+wAmzIld8+sWMiqCTFU7oTGp9+270la7IvHtdv6UY+2ghfB7HcdDny/l9a9E3A3iO0+GNnin1J2Q2YjonnS0Lqhmizvc/eWd0nJZFM",
                "Q6TUwxqSNBjavE5YsgSNzZIx+N5rssqjth/4OyEXS4empy/QPOeXlB1AhCfR8/MNfJ7uIGXLsDwtKWPCF12Q4VHKKzc4nXX6uKe5D/8JnSYwI2O9FDkeO3Ys13MmUsrYKZQ02FwY38j7V1Y3AaRnP7wSQvKsB54IjgRNKIXkfU2PpoOwPKuMYZ4PYMR0w5",
                "MVgPMoOUT4m5dUAkOwwgpspy9DU9ibLDuONmcUPIp8jRUyEICVThjEQcDBfl/RPZSfXyIzP83ieMYjwfIyHF/D0gXtR1Ph8FwLnsRCT58Syygfks5TOVb7qjyEXIvAlsevyVtRUJxvRiK3yOjYads42eLEJAtC9Fh4T0RVAwy+tAS8Ww+e94DcwWufaMdM",
                "lsFBXdIPkEWS4uTgjG6fjScXJT7ciflsZfIvi+THYyoKtH7H5BJ6zBunqCZX4ZEMYLNcf9yzPSPdcsh53eM5pheEkUgvKBzYXdwPbF5PGevbjyQkxKO5SajszAc8eJBmR1ZjKZ02oE8pKHilDSkFwtnnadtD88YefPzAMuRm+M89zoW1h/TZNconvAKK/s",
                "V/Y3WV32VZitKvmAXa8sgC1bMQikIN7BJyzzSqBHeQ0XSpu4DeqCRQOJH896WuXI6vj1STTzblPd0KP2nTU+lSFWFXcZlD/KTqAKHbIgcEbMloknHeXz4XeXjIj52Wp7ocgfy7KDxlOpxmNZWUNo5I6OtKInF+eV2n+5QXPgku0ZJOm9mLo6laRAR4uGqC",
                "navFnIHBX9LNd3oQpFywTP/1HZPxSiKupHXIa/O51JSlWxBnsFRgDYDyiWPGTBkCmtmHp6lXGj1cjKtWHegAhRC4IWi2sHB4Uy4HcqILk8wVnWHwvGq6qspbNBvK39Mu2CzVgvBLOiOu21kKzPHlwyu1eLqWFlZxOX6/MaCUnsjR06z1c/CuP0SWuSQwU0",
                "zEJbsDjntsN8sqv3e+vSk6+NGTVGneqq+1HKxoBi337Spj7euiRt8IcKLoc6rsy1qd0qqMz29rJcifUkWOPq/aytHD6D5wAt/yipw1di2yIKxeNNNE5hrR/Lx6qZfMteTukYmp0cG3u+A6jXlS0GzFZf8ulSXjlFm1cR11D1/MjgGEfaCtO5IXoONZ0b0r",
                "yFIqFWOkVawrgbxXkkOM6TEp/k6PJt2KKIRwOtJUicKnqGZUvmQ2k+vLxZh1ZB49t44Mr9L4QoHiek8oswOb+EH/nNLSae4m5IVJYnzScdC8PRZyWX5yqlQ1ybx64HCT3XrY60oqpqS4sODjk52GPndtsjaRZU/k63YF7hh0AbLiHvxcwYfJvWqiaARv+U",
                "j3fl5gQDvS0H4ueYybnmwKMH/k/TETfS2NLk7mH/Ku6balGnEJiRCQDfHGPKaMyPA0HfPLLl3/mu5uoLEnlBVtuesvfzOWUnPqw0t+4DAMv8Ecu4qLkr+InstJH6/zfzGnrvQcPVoe/KYKr6LvEYUENYZ8lLGU/LwZNC/aKXmWc/fmjQjhbErYpORZvOMz",
                "BRHI2GnnSTwKrnPsbL0T7Xihsk6asRx7gTobeF3RqdPtMZJ8F32jH+b2Y9FHQ/dZqwgjEPiaPmqKMBY1UT4OLKrMF4mXYdAEB7H6uDvIiHUCWQoJFadffIetQPvuX23fNrur22/iTIzg6vaXqwCOXEc/FhSv3i+TdUqEXziGy/zG0i+v96AfadUdbCkv/l",
                "3wuwB+m3n7lPWboDfpu838E3nVrRfVdJMJJxYNZGI/mgQ1PWIiPwqCoXR++ef1NntebaUpkAlArddoRoXeNesqzU/RBiGBAjShJxqTDU1bZQM9gJLeNfbLwgZaC7mVB7n2mpKpjUfkA/wkaHJ1PBrf3EHsIVsWoErsBwEMZTaa1AyFfUYZCghZU3lnfjiJ",
                "fDJ2oeQWIOW1OOGYjOuNZbXRUDRZG+B4mATlPl866QpDbZDlxTqnJhV1ptQAz0cmt1EGu+emfF73as+g1ArDErsRYfYohC1Ce23QCvD7d7LO9Bdli4D5QH8q7ZB/2a52z5vk67OujS8ub6sWoFEYKo02Q38yLu4DqX1mNIh+t3+FnfI/oVm6bftaw34iPG",
                "69nXjniNdst4LW6xV7I5zU7o2JaW/A8scKzxD6kB/iiOnkkE/66u9+LqiZobVE742T2k5qO6ntpLaT2sOW2qFZUAdGiSufID72oYO39pBwGJpebIb+HKZMgwY5m572XG91ZUJ/jFJrUbviJql1R5honSwT+a2RP4O3Tqa1byVKz7zgsUmNxjotGv4uIj9N",
                "TqBEg1olitwwFCVq5IJwVrteY8NyyWqUyQYbNarKn9CfggQKw2g0rxlLbBQWooMueAC26WuCjV03tIPxErMLS2ztXf/hbf/2siGs640X0PQjuA0CMsLVnjtxeLNnyOoA7gzjo7MalUSfhNU6RmxmKRXXaiWzlGrAaXxbNOe0KDJDoghkJLoAvzFfG7Tefk",
                "RHlM9S2MBpzoTn366+06dKrIuEFWenSgqriCIINfHOX8QL/w6Yk36QaS+Mx+QptcxXeaMLDgpXO6b+FDU5JGnLajyqUuOR9mqsuRrBvTqdAjTOIkWnBEzd6H7CXvXk97FMTbjRcGwclQQWx8ZF0bjVCXH/k/DlMsNv/WG7yahz/l+yzTLbtjpo8o8ZeQvm",
                "8bJtkDeCc0dKXvCRkoSn57DTYGE9UHVRmcP/7e3/e0p2z7qDO6iMzi8ZDu6I/AWBTd2e1SH2zZkdywEknhp9RlNV+oey+CE3xBWPZqFZckXz7kVX4ESXE12nFF0ad4B0MdJdjHWOg8jS3evgh9vDbg87+OHgR1P4ES7q3r2okX30hiqEM6n5BN5Q9Ql6gw",
                "NRTgB/JgHcFYiKu8FNY5OMGes2Jw2oF0IBcM+fn5OnbbLHPvMZdDffgMvznSfXFdtl0M262uO+3BEy4FoTqmPcTeTs0YboQndAquTbB733eoP10F/TPTt/DT6KLc6Zs405Wp9pSi9ZU6IktlmyvIEF0Ao2MjGegIm3lOSONnwV+dPm4at4IoJXXNeeNnSl",
                "c99OwX07j2rdt9G0Isi0MHAJ166IJ7o9FziMZkp4mRDcFFwOTxJctndsc6Vw/ee3lxeQGAvwbM98LworPdtHW+IwNFldYagq/4iZXWFkhEQaf3wRlUQ1m1e6scR9h0KHcL5w0MFBh1NCh3BsEqmHmGugxLo118L55GzNtYUpfUpnUrFYYbg4UvqUTr9FmC",
                "Vh0HDBaH62CVQGnTWbjaI6nWVKphgpi1UAd5rsgrAmu4CQvj67gO6xumzQ8jKeNBu0D+LnyokgPLaNoLezuijhYYtilfLhFqVuUaKFVQqEJCZZEkSFOFyJYymFSDCfS1mVLZFLlF+kAfSWNAGHy7Wz08dN7fTQiI4N4BiNdQMO11jxEbPibR0R8lwOCtwc",
                "a2I6x2pccqzqHy7cYBiR8WFDPlHRo6mxXwpfNr6h6uF2izkxr5/RZ21yWZOfZjXu4LmSGXWoL3c8dQaZM8hOapBNzZquvUkWQ6Zu1xE0vlnO0CQ7fvkWJrCeV/lWGRuG/gSw4TSsz8GtKkBQs8gjzDIOwtG0Los86jK3l7tAJ+ACnfteFNcl98ZqLq7TOE",
                "7jnLfGqa7ImlaUzgZG9B2oyE1A6cjoDjOnzofKxuurmnA20VQTlqs0LrOa0MdAYhzX1ueGYaP6MupRiEZxnUchriootCueUD0HFZzTzHPwr1U9pgfnWJC3sG0pvNvPbj+7/Tz4/TzrJk0nNqXpxIYcOnTWdOhTtwp0hP6stmK3nI8xMKtpBttwOq3dhpFp",
                "GzaxbublBI8QrJuFZZGsKfVCk9ZezP008Yx0Q4chMiuL24ZzQj88A94ZT+pFeBf11Ypl3Ih3Os8joAvYcR5BGJ+t02pihGeavOni7mvUaeFouy/yJxey+0ySW65/j2zr3yuj2rVhJI2UrkrvV1zOxeTb4p7F1qgp4G915+2ey76tRWRwbdFu2RKXYeN9bJ",
                "i78X5dpe+43Eg0lu6Lb6XdUJfJx86vAP3SkT3F/ci5gvV8N727zCmmon5NEK5CQeoCbeU3nIUA5Yt6fvKzqyz5eVP4bewwp20wx4G2AYpV7WNNqx1ub8ftrC0drstfGSmvfE32W2j5rLySrK94o6GdRb6YBIcgJ7NDOIQl9sMudwlIh9Ge2lRTsU/tlCQB",
                "q5lQkVmxuUaBU8vtNuYH5VAcjT01TqQiSgnqjAjTG6oedhvjgjaGxPSLpny+MPG5JgtX1BUYk4VCbbZQ2DZzJqxoLK14vAyd74LmpUMRjb0Oq/OdzucYog9lMgrb+lD0kec57V82rX2vMfLcqpnaSEgeo7fFlLClJEIeIas1tPCjlBtuDsqSY/wTR/WWXN",
                "Aiq7Wmp6VtK2K3z90+d/v8fPd5RfNaY3miwbEA3VGrmyurqLUeYqo9mYutBDV2hzy/jrr6TUxxJ23vhgBpMTPRT5MizLfQvMbcmJug3bymycTcME5tWnIXdaJR4Hr8uCSxUyeJdc7UsWNqx9QDy3xs5REO++g+59SkU5NOopyZRNFh9mKYT9PERHNDxbaJ",
                "THu5cEPlJ2Y1n3DK3m3Ni9uanSn7xl3SqvvIGkJW5spmrYhhudiVDUXauAx0PRvzN7aKcymeLcUJobZuqPVTVMZHw7xgXkdRTVQxYMtgqDoPjFEhTRSSR4X6OBnCtDZR1GptBnvWhJodcyhH6BH7Cdkj1ADxoBD91gDqSLnBMFLjw44x+2VMmekq2iMYcz",
                "u1LXEDntZw/BjB3KaKeUhZnWpZDB72FtWfb2c++9E+pZrD3us/vyL0C6e+Nwli8v2oNqXatPTmrN4uWgVM/EX33dtmwblmDUaB4SDDSKMXuJBTzirsq7ptGmmat5W33+Cq2/5IhN/BxW24i+sPcLU5mazRIXjlmGMM57xhmV3dGXjmmGN9bLGzMmweXVQr",
                "MA9RHrFdKZdNgHk+JOWhlgRggHkR1rdHm/dw4CG0qkDtEdS2qtD10se1l1rl96A96Bp3rD3is+39Wbere6nMdlv8c2xxU9lXJAHERtklRflgusEJl/MQLh2ViVe3S9SfglUsKDtOsW90XmXimi5YmLoWjhY1YsckddplKLYRVdyWjUBUjWvPDsD4syGYrQ",
                "1FFbvzxxXdRQyeaeUMqiO0d5vUOkZmQ2ruZuC/cFHb1sN0eoPOOGJvnVk0P6hvJ9zC22LPoerpDrz+stt26+FUsdjLfHEhzdbPh8OueDlP1eFlysmNh59rR5VWx3jmbOtzaX8DcY5gLYIEzqUqhS9k9TZM2KlPlCv0WzGkbiWx/zR1D9dkT96ITenjJ8l0",
                "4Jn35xVbQyopWBoEkR+4oyCKv6MAa7XHjcQ04s7j4XNJTUFknFGSvL7B/prW7i9TX6ZW3QoqNuV0dkDPGxpciQ/vESXL8k47RPGXnro/lH06w67USSpsXMtuLGbR1LJIhzOZ4qF1XRHaVFIeVg3dcoL63wpnTHVPHV3AV40It3pDS9o3LsqdmCavyXLlA5",
                "ublsiQyhq1m0xUUZLbrqir2mCPbOsE233cpklQ25FXVD41O3BbAgBNDgzg+U/VbQn0R8cZT8StaGVQZ7XODFjxPE6zNEoNQz5YMbnUdANwUV2Dh85Og++oVG1aQKSB8ezkqt4TDRP55A2plOvlEBiwJBEUzHdJR05NpBBuj3I7kZhm/12gZN5FSnnzEQ6s",
                "qneQqI1ZBxUZiGj/+8m4PtI768CZwcPFIjQQgzNjahUZCI0OsOyxvCYNS8mZiTT082YPXyqtU+gIGVYXs0/C4+yTcgStwTap6e7SyB00CM6I/fGFcEanPoom7DRrz04VABp/M0TLukM9PZQhOgjkIJCDQJ8aArU5P93mBgewHMByAMsBrPMBWI1LP2cm/t",
                "d4EKNWcClof1pr1Pwc4cYt6DEP1dCzPM9TNPptK9uWK4c4Hl6lzkWdq1J3VeqnOf71rCu4W3cqVt56gi7a0YFHkTvZ6GSjk41ONp6FbJTlXkdl6RV5I/LXKioZm/glQ6NYVO0A3gShSQf4WDxj8HhWxLmrS4PbNFQI1EnlL1T51PKF+g4NgVXSnfrCgTZo",
                "CMp+hNLAuP/upMNS+kaYkwt7HVY9YCrYyAqEsi1ovJSdHtY1Yws1zdgC9YYq92lF70bj26te7ASUE1BnKqBkUdNReWNoDEDIYaIWQSI8fJmGiKTs85OGiMoVA+grDsN4NK4rGDCeLnpV3+7KcCChRnqHpbCRKdasCSgFBZtZqf872PqNQ2f9Ouv3pNZvox",
                "OUOypqXViESgdd1ooibjarlXDG4kBdeVMEQUDfm1uUN3URfxVHev91hXXQ4RgiZnPLAKzJKak53a94YqmCSw4veIz9aecFj1G0ONeKx2jcJPsh7qJBC12Buhh3NKQtbdh906D9oegtCx3Jls2WqTwWPCB6Nq8/rsrU+qt1yaVW0M0no6BuJKbi6oYHH7UL",
                "oB+l3jA24VHNmZ38mbExz/A8anbahP+PXyj5GVdGp2ijUqZTTV9f0xuqHjZ4eaKSiq/+svENVQ+35MaK0tGmx5pEIotG2zjGfK5aVbpxt21A5pMmbUCgF9m5tgEx9FebLuoxueksxpGI+On6ss6bnOhMnmH+wbl56fOuAbxzaUXTgAo/ouh7+kv+9d789+",
                "Va/7iqnNl4PqEu/Tdkpw3pqo1D+RyRUJHd7hwR54c5cz9MdXg7ti7id1vObTm35excnxqcF5YOrKrakx21pzDnZetQMkvLblJlVue0tWzBO7dowbsYsocn9APsZDWuhYi515Y7+F6z3QoYS+cjmTO/UV3P+LCLkx8WJa8t9PUNYVZzi9I1PT/BiuFutaiO",
                "ZG5KNFESsnoZ2WvJLjdCXpIPv6XtEsybHToQnsR2sV8p3iy14UrZ83EwmtaZOkY+bnlOgeqqjPwFOisn9c7KykaJdnWVYz9oHjKPaNu4YddVfoJFNWVBHL6oQ8mE+BSLWtNYrlwrF7TPvSg+2kPn9zEW5HbcKXU8P9fAYbcNrq1gJd37dYHDQeUCtN/k+a",
                "FBVZv8oMgh3+RR/SY3VeoeAeOovFYTpO4k78Tx2mflteOby47XFF6LO+C16aKe14zhnYpMBH1EUrKNDcnovEOoLmrJS+h1J95o7W79Ie4SCNId4l5ASV0lVMQdNbpUkr31WdB4/k5j/L8YHv5XjxMM8FDQ+vMETaevGI4GhKnPo9q3mrNyrup6JJu62spt",
                "u8Y0VvqUkBe83qcRvRZrrhmx+5asJl0OsvprWJt9Sv34hMS/CnPdJzR+et7D8BmVCeNC4L0A9jUy6Y4BY/Iw+ITLQQhm6FAnt/CGw6C2QjGsNsRwEKzHBbK4ORJOKyqTycOMeUEhMDblHIwMgQFwTAzZSWxJVcit/CqWeEJHDxKcNu8PybpT1xf8SpUVGw",
                "6I/ffnjJk0YHrgKECJPWNOCZofj2zgG8a/9Gu7dLOnARMp+ruDiexXNPzwJVknRF5RQUpHTZ5/e5FPGqCDlYtMlWxEvlvd2l/82s8K8gLb1mhzZzQFZzx3xnjGk64SrXiQsdKtoOuzPqIg1visp1HdWR/RIE/6YNoqrj0qzISwKpTVdFLbOqryzI7Q1Pu8",
                "45OPTQt6iSlUZ7z+x3AXTCwOHVV5Y1BlKoNd0QpTTHdMQMhMKZ6dV0CXC6pVStdaI06GTpqjDkbD06MOqn8+MepYmHRFb2sfu7UfxtpHxvqBSHuIDXPRxCZkGmkS4QsgM5qYEsJ1pxnzXgMVp9D1jmfUg7IlPHOBaKbOSZJ7L61133hWexheWBVDLa4/sJ",
                "e0/gSP7PiClStO6N5KMK7H2ANztAkakv6klN3hJqebltg3KQVCUpgUMwAhoZ12cIL07w1uQLbuuLfpcDhPCR/ZLt2DfBTfeIGZS4POtzPd3pRHKI1wdPgg5Jmz5um+GN1T8gJcRbYuyMSXBKUQzbLc0fHyfEokpaZdXdiweWm9O7SH/jPON3rJvtG54T6u",
                "Nky/i9qrimcNfteqFzqfrPPLOZ+sW3vnk3U+WeeTPUcrZvjr73yyzifrfLLOL+d8sm7tnU/W+WSdT9b5ZHv0yTY+NCsMjIXWmuxfLob0Z4lWViYd3Boh4q0ZXWsE1xrhVF1hjc2s4nZnosTtDj5RSjd4v/CDDj6Jy7K+9q3dHgoVV5yR1+zEJ7vjUWLbQ6",
                "h6+XjFSTDGRrKa5nT8CILI7EM8j959enJxgydvqMWdtMoZA4UeYjSqt88yYg4lWExKdj2WlSoT/1/bB+9/4A4beX9mwvTWE4ZNSOGZTE3Q+OyyIAQeY4sKYEUfZLYQFSnMGhEmSA6AmTSCJVmBNsOGdQFiYVAro0KbieQDrZ/XdfKQMpUixgnhUA6Og9E8",
                "N4XEeBCirsC8eiMTf6Ttjan2GnGAoKWubJl2SltspMrezOg66Yuq8VSmKp+OPU1DO4rOZYLGJoJKwaWOmTUE+uVymbJq2BurTscSUfmUemBUiaxhwbVGscoVO7pGdznWX66SHoBACa6SgCWCipTIRQB9ByxQTBsqH1GaTGJphf5Ki+eXaAYTngOJjnXzaC",
                "ezSUH5/ahMo5IM6J1CR5IKXVGnuKF7p87RNnh7+sysWoP+St5DtuZ9tn2g2HZmdYIRQ8TSU+oxRfU4WoFMf5GdWflKcEQrLH8q1/LkoaKi/kHQIisDrdx5QLGO5NIV7/XR74QIuqrBKQzvf1Pqeb9IZOy2yakSzTyIRPmm7opAxgObpKH9knNLn8QJDyRO",
                "vqc7Io6V/aU9Y06gbr2B5CC4g+AOgjsI7iC4g+DDoY6D4A6COwjuIPigILgEpsOT4eeJTt+V5XnQlbyKgkOxcyGTxxrpabFHNeYzqgfQHgdhwIVORcR9kfwQFWpAcqfBZpEem/XGq+OoLeHo2d0lykVX/AxuzQ8NDmriIiM6ock9mWhBMl6WlmLWmR0THi",
                "w27ITGLDqpwb1QofUi6Ium88VBBre1bVikqdbcO5UkDnSSuGzqdUfxWXAxonh2ZAkwbS2MJ3rlPzmJ9cyU/5G2eGGHNyLaoUmHQkkNxUnsNJbTWE5jOY3lNJbTWJUaK65XUkXPEYyKFhmxMhQ5o5aVOdACAckf9JHuK7QCT8resRYhLNmT5nDjpb33khGJ",
                "Zin8Q5sxcwFWNWJDBMl6vHI8MzRJCFOkSBEd5Tm9y3MalbFEK5ls2BJTvSwJCrJkPunKg9NakqjnCdXQ7HAtpqXYeKJorXE/tArbS5CoXZ5+1C5PP1Ly9IcW3VAGOUAXumUVAX/H+HRudp3EKGOPSVe7IJpHx3KznzhFJaSnmhXhCbvYB2XDaHyQDdIyTW",
                "UoBogmdFHGgt2RetZa782totRKcHtuYlkAN+mSrwqtJKTEzSvsckmV09BXmb243KOSDKX3FlXyAJi+gED+opPOUmlXddC3/5g47fZmm6OQF85VNHhj689l3QAYYHxUfRIGsyYM8K/Y4Okfe3aXqA+DGs99bdYElsz/ki9Pt9xBII0qT1kIrk2SSqwcyzZo",
                "iJSs1iWIVLqiJvoaKiEdgnIIyiEoh6AcgnIIyiEoh6A+BYJS0VHeqqFGw2igUV86JqKe6Lpg16wr5o5nrR3UM0OmXHXHh+kJMwlCfYFIOcV/3JnkiA9GomeBQ8eqQh5PeqJpHEWHYVBbbK9kEhy33myuxl3mfdE0GocH1Zq1SexuWmt2ssRlvTjuTWZMWg",
                "fBTlNUxih0pN3fnjpzDcCpx8Vz014fmFF0TGkRzsImeJhT7ARwl+Yp2C66sIRpGkObxwYeFq4zPvqu6goVEXUQhS6s5q1pUwfw/srAehi+XoeyHcp2KNuhbIeyHcp2KNuhbIeyHcoeDsqW8PJsgN5/A3ieFtTgtCsRswjbivmoZQsatZu1tORQvQDd39PN",
                "LRNteYPyC+4DU07xkVh0fk4FLeWmHUbjqH7IXEBUDdhgk7QbbpXdMYzyG9lOmrcqdugiLQQ47t8zrS6BydNzPlgbeg7alEQCmFa2SYvbuQrc6JJTmo6ilMwixiAh6iFndTQrBqIysLnBrNVJMxX0zkqgN+7MRI6Cvk1kvpHomTDszL+GrjdNWHve0Pvm5L",
                "aT205uO7nt5HYnclsrkxdnKobneqNU2dGnK6K2CvFgKltXpcHTDpsLyM0bT3cAkbYQfVraoVF3DVgmxyqKUDobDCV/n+VWlluwlDPHO6P5IUGGoXVg0bql+iLceNyWcB22RnZNjj9BH9+GTQjCgZyc4XSH0x1Odzjd4XTHCXWHrBdO1wTe2NGqvMMWnamD",
                "eHosdVA2ijtwgyluraEkl5x6IWtTTA4rbDxpIDWMhhnsN2S9lRY87GrBF629KNUdCntJzaxtPNchYaICamhz2FZzgTbTw1tF6x3l8CM81+ho5J62TzyJ2jX6i9o1+ouGjtKUQQ4QJzW1sQ2Nx53gdoLbCW4nuJ3gPoWBa9FbuycDV+s+mvV1KmM0mR1o3F",
                "qLlMa+znJhWX/6zarDUndH3bb32bmDgI97EPCgTvxluu9osiEMDjhSYzDgoE9WbU8gnfPdxovezvfepkht8B57BYMOrvJn+E79U9bRNa3/L9vN4wGayhE94Eg1lctCurszU1uLoIHFmy2KTTsjWjxpS7Q+c5rLpZ9KLGeAElgpZT4n+Xb6DicFeTZ0P6AT",
                "bk64OeHmhFvZVzY5YTJIpJdIUW/HTI4Pbb7U8mjPIbZf6oyq8Wx+WPul8z8sVZdtGfRF77D9iZ+hLrBhkZgU6iIbds+18V6ESkSkXecF7z3hmwryp6AWSpM4dQHZREWClepf6wmW1y0ehVynrnNUQlmNiNU9Eqgh10C8PDYn+pQz2aYDNIRCf1rviO/uTN",
                "X4UowgnXM+6odocWvL0fZ05gKTDt10dxzrOLbAsbNzqhW3t4SG0bPDvsnrMJp2FJK9tHJrpreWqtqbrY5Zoh/7scE12dcpSePWB8koQUuLHhnNLXx9Q89AsennvZ3otuj58Dxthwwl3lrDkT2dIs/4sXR43vB4MTQo3LDKx9Rn8WSsep1649Bpl002tBq3",
                "rmNLeFYdD+V+8MPv2WKoLitm9XV2rti4ddAljNudYBgPPYBS59M6bnZJYdedbfM6twXdFjyTLShvOIvOZH1l0+tYsGwUdNbEfhwcmk1/Rkdxq7aEGnft7jCRyWHWRJus8As/nyUu9Fxp0cSwOaNe/lHdJ9wUtTG1UwfNWh/V3SoAfEYnfJ9SSfUcuO75KJ",
                "axSSoPbYlPJ9gPXeDzjR1HwQAjcRE92bzOU93ZoSdRa6somrQ68Dwy9Ax0S3C8JThley5DICYugaDOenGHwfhQm+ssLK6xCi3HfdE0jk+Tj3lcY+uYHePjQk7EiauaB3YY5rElxvkdhhkfce+7wzBbS4tg3pWJVjiqrhbBn/IwzKkBoZAfVDFjgC71sVMF",
                "2kcnQzjaHgzFGHWHJ0GM5/PjoJvGrUcr9/GgO4+ecgVr9/JggqbKjhtGK3i3/dz2u8ztJ2+207Uf04LxMhTvrnt9oYNOr+3Hyuf+DSXLXJNjXs546+5ki/YF9d3Vhts81UteRVfFacOvDG/aeyIan1MSlLSTJ42SnSgV2wjOw3yd3XWwHx96FIGFH2muSa",
                "vuLENqsKjk1It51nHYKrvB0NbGyRknZ5yccXKmpYFk0XNmOILEsn5xMPWAcqQzNEWRTGEkJY50qvxzQ5i/nHbTXbP49lVYzY7N7q1qjVGsuuB5GBRbNNETeTOZRateZeSxM0/077vTYZFCwzOIz6AP5FOCD+U5a5s02Xr5kAw+mC8pEkXDvi/ppqlruEgP",
                "oPAm+5ItP1DbPGQvqXcdknHB+pFFIAQO2LK9JNsHror+K1ttblBXkYXg9E7W2YZ8eTYJPDIuP8deWP7zpxSFFTUUqPCCTZ/DkFuPzdP7Y7bdgI76JZ/l30s0Bu0qU1RvgDjy2pM3J2bYkH4tnH125KMCAFXDlmgcTgjcpvvnjKgSVEIJvDHy1mSaO/oj7F",
                "CimzbkzT5k3QZlktFr15HdSgBgVqi72hepS6mgB8jVzBtV0JtCs+YMq0K0gkYCcmIPq2z7kpZlpKTqgaZI5HfKvYQqt96YktonWGKqUBavWRGs/W43hCkd9TSbOb60zTzXbGa4ZitWe97M46HQuw/dM1Z0z9hS9xxA0ENUu6NuQRhMKshXEXymTxMKbOje",
                "Le3rL2xEZWdSAkYiuRfAOj63pPN9QGcUUI2+mND4GtbtBnspomG42wN9iWFJyIu3lDF4PjgyKAHC0fECJMYpcJ7gnphuBFdh3FrpFRulV+Sr6I1eayS9qF9I4gBkqNWekm1nRzfCctUbb+qYpR+5EJoW9xaEAvAZyAPfUzUdnmr0p9TAAGA81zIA8GP90t",
                "vKXMcHF80Hs4qln7brET01u459svIw0mIyBx0KkIeLYPQrMvwL+HoFDXmp1+ltT6NUe+/6A1yehADrF4m70tT7gq7LF6qEgcvyD3QUHznJsfBsxeYVK0YrzRojpEgJjPZgDMXggS5xeUyTonqF64Y2QY54NsRbVNBLd/idhXio6DbpxMPh4iGscj1fgjJv",
                "1oAij/6YO0nwbfplm31NIafhS0p2K06A7tqTB2aqlvszATm39oW1r3LjX8JyR6GM06MeXbYRV7TYmFTxPmKz0qOZ5eHZhgtCjcM7PEK4ILyMeEGf5JOIVRUwiIJ2INgsbg4mT5yHU1T/aUQb7vQKgsOL9viHGtOCFav06vU3nZTpSNzS9R9W+f61Kbn1RK",
                "xIye0yTBpr9nXc/76u8n93Lwg525FbegueLhQ+WwwncGo6YMcRvyPiS6Ru6tetJ67i1u0BfZ9MElQ5VS/BklIiIGEhBBKalWWXPsxQWVy8dkzTytob7Fb9gla9yo2tEkmXlW4BlZT08l5MoFiTURb3HgeIqrzKzcq9cq9cPbas8Mod5qE/ndPO1FjTkdWm",
                "cowT8dI9nxNZTvcYYJT8nqpgCYVgOY6Yjqr8npewqqqqsYtnqMdpKwGNlkHUdbbbq+cbf6CFBKWE4MJYf/ywq4qVDjgYamp35djLsVcX7FXlSb9MjopaclR0DlkfQ2a1i45BLBQTcdF71YGppYkjbwt/Y1QZezhF1saQDRnNRv/uX61Xm3R3dfuNh6NpEX",
                "Ho/SgN9heA64QWf8/Dvf+UwED32fvmfkn++feR9+9kUQVrkJnBHXfebgWK4s+vKPLGvjdeTAknTW+D4A6aDUAjNSjfJuS7JzwCY/ECn13INvdYl/1IbAKc93KbvEtXI5/WbT/eU44OI5at02rs9FcYZsXIo6DHkUctqc4/gE3poCEO3rbakP3513S3xz1U",
                "ms+Er0Tc53zizufzR7LLq6Yz6W06ROrwUYc97JA/vO3fXjbw5Yodsk32qwzuoX9S2RGUBhsRXn1I3sidGy/AXd/lfiiPc9HdOInZ1GqgS6JtSsOL+fDGXQ1PWv6o1fJTwc17/tMHsujvomMKvxTWMMpfyT5AX1QVpwBfFyY3mmp4/45qx0pt6/3/ZKLKqN",
                "tyed3gAaIw+k/EeojlypcDR6UQrq9RGShJgD2hEgX9ZYkRjW2IC0zv+KixDFKGPv/sXDTvm4t4z1uE2fgy6PnFkxKIoQBo/td0eWOiRqiTxI69zoO9mkPqjvkrcvx10fw17Zu/7FYiihwTWTHRAeTshYUkdB734b54e3nBhA6Y2EwDW1UTMhjNFTJ3BqPr",
                "xiOWe7l6I+vP7V4vsubSzsRK3VDrLXRLGdLS6+OWvPWSGxxmpYGGjT1mtkrjQja5JRlnn369W7qHLIdd1p9utU+72osj+MLpZKKA7/jQ8cCQeCA6kAc2OQeYljx0Sz6gJZdg/PgAGF9pnYQzvttnVRZTKTRg4otSmOj4+FqZVSUujHMW8k2Lpg+H0Ihep6",
                "HV814QuzmVN0qXyyHtlkmPRi/GVud1sRrhKikNUxKdllK/sS/IRnDxSYTRMSYhrcy0h5XhTBbXr0wYqM6fOo4r+WPahcztfX9BHzKFkyY8a9K0tHiaYGCFYGY/4vAJ1jaDoAIwcvqM+V4bny19JKk0O2kKAxfK6CdeNMoCCEYTE0kaieh+nHMWEwoDSc1o",
                "JhKONMlH/bhkLUdrMEKKXNpUyTfOSXK8d1a8V43GxFgXx+e80LFet84LPp2wejEd401OE+Quzz0qu7wc210u20mYb96fJbpoiCQEbxncIRawuOc0GIsZqT4p7dgt+a65POnDF8enXXZbuYXscSE7dXid70Lazafef3eqZWwOLNXyhfJsLfXFAFav3SxOu2",
                "aSclz050Cf+USVB4d6aQsU6cchYDFQTSqhGKdVRCYaw1ZpGdetBFl89OHEkZmRueNKyKHR2WqY5YLNrqkslwX2UTnLZOnEwDTFlNoDtFCl9uVfL0vy0tdlWvRRI8mWNobRhK39lqXqvzpnu27Z+6rtsuBrMXnLOM3pJt9y8WUgweY85nOOBz1nmf3b1Yja",
                "hX3r2V+DBE9W62kabnm1esqLsSKWIThXxTia5JjG/j233B1n3bBvK0l9PSz2rI+sBT5+s5xzS338pW5cXHuGS2032PElL7SsvnspIqOtSiD1eBJELZzlyiRPnnxaNyV1Dk2dai0h9AWugcEqKE9o3vUKtC2zshtvOePdLUBnlTAFQ4qNMuSjNEvToZG9yT",
                "QOJbasArovQGC9icK5jbQUzihjrnvHsrxudA0qTzrP6h0G5ezGVs44bka3DntgQbEOpZYJtvVKrSYjakIjeY/2UvZAZUw4hbHGtX2R6jJ6rZvltfQeVGolMYkyeu5rElHLbd+841844+tT3bOjo6nJXNdHSQffIWMD19mHetm2Pqmc5rMoy8J+ZiGvzYkT",
                "2xlvRjD/ceOQr8GBrelUaMvKRHyfICO5hgrlafeVAdRgNTShQFM0QWpf057gbdK3HJN2mERaooGxTPNTs2hjH7dj0fNlUctR2Pmrj8SgzQskHYeeL4e2aHOej61Re7ze+bb3UpDG/VrLBKuoEnEM7Rj6YLeVY+gLZmhd4yU2lJgrTHMd/dH5V3Yg9FElxd",
                "0igQEsVOXGtmyl1E9swDSB1nUJVe18CvzY0zEW+Yx0ma1uSWqWpNuWjGezJnbDb9JJpaMVkQVZLxUtVIhjqGtSe0iNVdWOXW5tL14X0zTqCqL1QMCsg1oFy7vPJz2zxatENHwS1Vlhp1u6TlMGy3OuPtPILVz7hZMPeeqjmIepiGm94NHVM3Rf3lMaj225",
                "qRiPTK92BT8d++Mw8Fh7rlTLXlwni6SZZlUNiHRooR9FakH1UGey6RIITuxHCEx+BDHHSr+L46zBctbwjjBynHUZnHWiw4tKE7HpjDEg9mk1p6Mxz6EUt2MdGT6d9lDR/FRXC/hU57mYmNirr7Nx7Edfldw+BHde2wWwq2zW9js7hgBrDLpK5KiWbY4fL4",
                "wfh3eaqePHz8yPzZOkHUNeCkNWOs4E+Y/Ljr3DRLtJVx7X4njusniud/fJOfOc1dgrOpE5jqsyjftoxiAdVVzhpgo0jpOjFOPWDa9tthq4IQoZHC3b2AycrJUdRcTgyrnsnRG125YJyrBnn4+msjg4pDDf4uzfSaA7+1fn2itPqmUb2t7O29bOpHpBDB2D",
                "e0trt2mez2dSk8Dr1kS/Jr0cp3c+a2I5j+iIK9JFP5f8GFvKUYNfhyaj74/6sh7po3mEdPxnnR4xWydKmm2nYrU8RMtMrMohymTtozuCdIrnJGh54GVlwUYvJ9SI0Vqe6nws46ITasoGXE8d3cUA27Qa/3zL3SMtS4vdtsuLRgfQDjVztY3Lqda4yRiPtb",
                "Kd062wnrLwbtc+xU4nxvXixtiRP9SYh1YHo/bnT242rdI0qjqRnu4MedNUDPhL02e1RZL5AU2ILpTjqnEbn1S1N9bxWw/najt+Gza/WU7E1KG1L27r46A+MZs259s4XrtMXpORXB917NJxppOg4XGfgvms63f7O/VcO3gxOm0acdf158poGpz0dzRStht6",
                "DSFlJu2jRjk/fLAxj0pR65pyyr5OAOGjrmizdeCo28Ymm/SqKU+mXY93m8m0dDs1aDfLJXrA+ald53SLyUQti4Yrmq6UB9/4NFjLwUt7Ou6jblY60w/Gadf+29wCWO9F6r6hRWnYRjBw4LBl6h9y7F6lZJpw2pu8m3VtLPKBKxOrOoi2a3/NxMBDzTLJ8h",
                "iUNJmeT7I2jdyc/3FAjLLTfXBuLGQ1iwYN2I7FQK3G3T37yPLotGVt0pmZoeagMruiSB2MPUFZbfVUWrVPO6CZHWZt9tYVuXquBphi2/O/VUT9E3NkJbbhE2nQz8Xxo8qPp67A1LTPLK2vrhLbMeqnY9Tm/Yf6b6PhONVxqoZTe69Y2q6WMLN9Rof7a+ol",
                "3uPq6XnvJU/JarPbe/+83mbPq613vU13by9kuBnMfbX3VuSfv6Zbx8PnwMP9rXMfbN/7oR2fQUA36sxenF7UxQkZp2Z5q81dnmkX3Du81g+Oex332nJv43CUgxxN+Lq/2Tu2P4Dto95twsqZjTmYmgyfg51kPhGL9n/gUvOVFYyrK+h2jOsYtxBJ67ELRl",
                "gfVMqrSKtDrweee9R5inmDmVVEl0We7ElOVS7NpSI51q1So1VqmdEpl2OV16Y6jXOIa3PgbDpbD1nW9dLigzbvxaJzqHmvLjqp7kxisv+67X9RGnC518LBA5Yp3kcxPD8QaW6guC6rP2jVqt2iiZUYRUUOpDwKQpynhLDt1qtOaGQ3AVP/D2RnwdbZ9oGh",
                "yP9Ill/enviWDEqeKLJZpafBG0Xe6CXbl49b7pcioyYjW63X3kP2Qp4htMypTiDYf2WrTTk9e+Z708VYtLZYp8ly5yUbfLGXPXqzCXkH2ZXXIfN9yR+40ROIiyG+Dn/MtpuMoD8+ZfK+6uNv2lOL0wQsecLBy48i3XxBTiDgBxmtRx5Pt2WqzBlVGC8elS",
                "qR0TU/eLKE/jhAwhxCgXxLVWep2lDDxjDzD9h4Y77xYuuNx5XnpGbjMUp613FzFmt9YvugaBp1TlPBnxB/6pyqB4mzQ6h64O7m1Jva7u5eqGfuQHUh5Iv8yQFao/ZoZaOVciHki/3ARrfUWg+MHNUZx4OSg/a6hevpGGg5qZKDoa12Kff8qkMvRttmUCS1",
                "Vy32JI0nlsKxKUnNtXgD39qcdmNGO1YCqpGMU2VrNyNSvq+r/Z82BOuU4+L2YCas4biZLb/JUrJhE7+qnOPT0dLeyrWlZejPgxa6uTk1D8KIx1bJEd+3RkB4JKodZhIPjWyRH06qkExT+uTCr9ohOlQf1ALoNa2whHuEzcN1QQWMKiYu6pMq5sDU4MlCcN",
                "jhZkJVZevQKNCFMVTt1h8CcjfiqLBO989qpItkC7UEUjSiVp7bLQ5GR9FSOIQNO7/zhx0Ormoeg7e0jFitg/Vq5Xw//XqduXtwXiN4o8PXpTI2ehlUimsiJOV+2WzW1d2yj26JGbGeeXcz7YUe+pl5d7cyKHre0Lqhn40txwY/ZYM38eU50f0wGTEwwkvw",
                "oxHpD3b5D44Ok0qjWJaG1e2nB2fmMtUQ14i+NgZdFKjOgjp38kEOPT3hVvsdGXqKxHtdJ2TO78mOzGK3L9FgzLlgfFoaRD1wT2dEmFZthOazzfdNdbPPIZgNB8S8gKjzSjNv0jLk1f48q0GRtHnMq5akk7Yhr1qH73lwafN0uxqSRn5kiwYak/RcLSt+DB",
                "QnXWyyrKLaIKKtP6y64ew5BBH5maxBDcPNW/i+Ilste5yoTb3e5cTgu4+VAB6XGOZGIwOlRsij8g3RmC09jmM+d0mPRZXrxnLiUnbruWWM00IDmgS8MIuUSWMNdvj2qFE8X7bZ19R7ey1PZcGmUq5q1/rgwsPTkY+6XryiYVqzXhIy1q5YX/bSgbCAT2/G",
                "19CQXCRQamEtLzP9j7E1MTBnQVCh9NtaQrVm9VkQtIEhZEnQ0A96S/47KBQ/REvImqaxrTPo8yRUMtpNGO1MCZVhhwmV4flnVHJVEdWw3KQG/19+vqQtpUK/zlNr55M4SLgda9dxosSMKKw1usZ5M+ae20behvDc0vaYFAqAHmEVk1g7sy4jc4/RJWR0MY",
                "e6+qSLuV3B4AkTdVviEw4/ra0FyGfSaF6z+awxvs6FUcdjB9nqA8T5ljSVLOU2HsJ+s24HCPWtydomc8yerOdaGcnIt2DkY02SNVIzrg4YNxWbA0s2awH4mcKZAuWiCrzfajc3L185LJn81DaBJTEXrYIFLWqBzsJmYESbMaKZTIajEe08UsXsiBb686YZ",
                "Mtay78xSy5iKGNfszX4tjh4SyrrRnBNGFlOiVY3mtG69MLxaIT0BOjGqhp9E1qJWiDdRA3rFFjpOCxj6TofWjHH4ZkOLQiDLxRBqwBS3PNFyDDobUCxH0PVyiKrmU9H9XOur2IRiNqHQWDkUauLYA8tUa18YFIU1/GWdjNQI+x2lgqU4t4MD5f2sWAOBYL",
                "lioQZencPimM/nGJKxxKNSXGzMjBi3s7TY6PCMtVN7hniPjkUt70a9ZXQMZ/Mf0FGnnoDV6OwQAh7ZmVHOHmQkiAK+9Uodl9tmWkRnlmAotRCeBRVdNxcd1IUfBKr77omLsw8MdQl1DUkMFd/R8DMU2/fkoAlMFSwztc3EP3JTh+LAgTEPwgoDDIXarpCU",
                "AWS/RgfneR9CMOv6zHDK5h52PPfoAuYe2VeFFOd+MrdId3OPNTXqeuE9sJzJ9mY5TXqr7nt6aAzrOHZecSZHBOL1/Cf1ScURsrMnLorWQ6l+s6V1xA3AIRN1KAWW9kS1j9wW5OmZZchKbWcrheehltHZpspKrVKRQKaM0CMR6LCCkJNSKPQr24W0IcbwEo",
                "gNxOi4e250kfnCeZPdWVDRVnHaW3eU8yBo4+4odQRtkCx83HzCASYKW5N03Fd3lNO5JYxuZqnfL1LFWKRuJ+a++1fb9AGIdnX7TZzoBxGdb1er5dUtMeuDIPSvsvdNur263byt1/BEsn65ur0iU90RKi3TR3j4v3bZhlxk7yDXN8lLWrhAhvacbeFBIpPJ",
                "37+m290KHiIfeN+u9vt0c5/sr25/hA9uCCkfyYsfk/Uu9a+eCSX5959Wv5I7gcbsZzIL1AwwjH2WrQtfBcKSC2zt2IV7NjixuOT6a7Ldf5Brr/Q2GMmVOCaQXNgn26d0zwfx/vzB/7kj83mAtyVP6WZP7nynBKW/fvm4J1g5XT+WyEf/WNNbfyEKB1E0+z",
                "dfT5iReqjn1W00CuBFeIgjqjhCRPkaHhtMrsElen4juxLkV9iZm4Vr0ifwWcZO8NeEUBlYio/8lTAmrNX30miF1iWjHBuGVDh+klybiBFc3cbwbzE2vH2/Tb+8PTyne3IBX/m42qaF2enmos4YD7WEK9GEX5KOtawkRKNFkKlG9keyeUq3YrJzuINdY0/h",
                "lEH08Qt4z1OyJdxJvve4zmDb4OjeNrs0FZdwaM/p+vX+S/LwFTcPuURW5CV9ybYfsB5sfPtsvWSvwMnKFzKQZTv5CqXBJnsXjzy+kc3EVp58kN/4nmw3Kf/jIXl5ZRuYjWvJ/gzo70R2bzVXOD3x0nr1uL8HJsqHkolhrbN3eZiP2dvT8x7fKP8t3fEEck",
                "T8/vK2I4hRjPdts06X+d3fga82RB7ADUzs7PbJZinkDlmhJ6S0+B056n75JmizSf8hRARZOsZx7G5CUELptPQ0EHcnfZNehYPS+Yvg3/dAXSFxCG33wFNp8vBcvsh4g118e31df9wTcbjXXELSsG8QMt9/QQJSCfz8tnnaftyj2hErT6+9gBQIxJ+Ugmz0",
                "22S1LF5ZpnvC1fdvG6KV+YvYtf12lSo3/oMtD/vzg3PXOtsRnSDkz26/fYOVoH/RXwuDJWu3B6mM+OKK/c1vCVGxjSmHEcEPw5CuvWS/6m59eNtuQcSTfUWU1xfy8g1h4Csmu0v6gukTOhg+KT4bvp+3AftHsmLLTdjwNd0sCauVFlZZZ4lD2Jrmy7l922",
                "zwFYy2yW61FDMKJMGVSXqJSoqCmkMter9OH/f5nkjW61z37dPXHWrwNQEW9/AnIQOS1PvxZy+nPUFksLLxNB7NCT3HC36RvGocsK0OfxeoPmcLRK5TnmKrDRdQ5C0T8vyPiyiK41kUxNP5ZDybTebBHGTsx724cYcMiwKEydiACzLQt6vlOpWoh38WmAm3",
                "B06LaPP0ZUf3iHSVfI1dRDGIv9AhExUpnZYcFbDV3GGr/rEV+WoWwSAI4r6qAFpFVS5vEgVO6cGHdE1AjWkjaPXtapkBmRC1c0LlkP3qe3+4KzwId1UiTZUYh8AueWHktfrsqItIzHAx6R56hd1Cr9BBr08DvbieKEMvwqdBGXqFi1gHvfitKvTK1dBnR1",
                "+TEvpCoEHQF/3HNSUUeug2S4/JC+/3XnBTQGaLeDRGZ08lLhMLfOaQzJdAWHQxIAxxjgzCmBOyAMHwpsG4t4owJTJhCxnfTArqnuqPhq6piYqQiv6zzj1TdgipkWcqaA2RAgkODRIiUYUwbw+UwhqgFM8KQAmvjacOKzmsNDisFE+tsRK91WElM1aaVmOl",
                "ZfpAPr+7xz+vk/0NYiZJSHs/ewFeu8aL3n/7yYu8bOsJmQQ30KdAuHg//cTuf92mr1SM4mt/D88JPPYl2RMTH38gD+DwpQ+j/CE/+vJASnde46d/8rj08n4rj4tSDN8v7qHXvN94IdE6NyUsGI7CyXQ8HRfQYDgazwhMnH8CSBhfDiQMS5CQBaGLkDAcIC",
                "QseLOsPEn6EOgQvGvHwI4VNDkIOtIJO/eac685yHgmkNG514bnXotG8yAqhz2nk3F8oXBKCnqO5aBnOHVBz8EllAWjeU1CmQJqqqBIpcMOAUTfKE3j4BsESBNXDvPvGVbLgbQgnk+mDqQ5kDZ0kEb4dFIGaeSaDqTxWx1IM4O0cRcgTQp3fhT+ujBo5ktg",
                "7IKCn+fu6dIirjjXiwVnjl1Cvw3usAVm1sFVWw+ZOrWe8/47Al+Kh8yBrxx8LRz4cuDrDMAXTy23AF9zB76O5CFbzOezWPaRxYvZKJ4FlxpylHxkU9lHFo2dj2xwPjJNvZ8O6eQYTZ/OZoIh+kCdkvwWBp37ysLAMIsqZ9kx8JohG66KUk3W7WIBG2eBd1",
                "D9dshtMptPHHJzyG0oyI1vZA14I6yqZMRNZjMdeOO3quAtheYxEnQr7hgH3n72+Ap416pQFVlwm2zvEXlI89cK8O5nnvgmMtPYDywxDf8k7EBUwv4ZM9N+Q34g970k/7hWfvTJ5T3k5eXXfG96c0Mz7V5XD1+vZQkP4/M9dgWGv9rgE/I94i8q8W+83+Gn",
                "Q7/hCHzvcQUCLFsuMbUPU+xUkpWwbgBlsJ+l2EKCuXMZ5saRg7mDg7ka/1YRH8rOuyJoDEYTBelJ6K8t3D202EOHb4OCr1PjjzxhtUdDfGtasPOp9ujNHzmbLpw/0qHawaBakz+S8KnijyTXdJCW3+r8kT0Hg8EfCbUA8eyToDRfwmUuKjwwVBaOooYd32",
                "qinlV1AVa1tp8xT69hMYVx0Rw0C2azwBVTOGg2fGg24yq/HpqxWx006z1UHI4W82k4m5agWRwT1PYJCirCQovesWvRO4g0PpuuuyrAKAOJs+u5e9TChxpX16VFco14KizgKddx10Gp4UApU8fdxVTtuMuvlaAUv+w67hpwVFTEUUhy0XHXu6ZiIu8+ognh",
                "/p7/xoZBz0uQw6Q8MMqCsqFPA63AI6I/SsNoqe9Rski33pR6j8yiURQQMC1gnLlD8GIacWx+Qdiu0CJ47FoEDwTbKTHCAtqp92mdxnE2lJimA3odOc7CcDKOnOPMob2hoD2D4wz4NCyhPXJN14VE3OocZ0eosbACV5fiM/MlIHVBMc2zbfNbkVA2kfRjRX",
                "FrEeT0X6QqDcsBqEsBULEDUA5AnQGAiuwBVOQA1JEij9FiMi8khcWLxSiczKYT0S73glGU64w7sMwwjaYP1T4hNZWoGvRRlZXfqKGbNSQ7fi6YCjmjSpp0fG7VufUNkTRNT8AscMDMAbPhA7N4YQ3M6K0OmLUGZvojGeqPX1Akdh7xvM6FGg2RkjfwMlXp",
                "p9960Zie5ABylvDhwzMI4uX1DfkK3P6jdDcrRVXKXy3Od8Ax8h8Jc6aKz242HwcT0QSFJ7tNP0NflHAsh0MnrnnwEBHovIzb5CYo1n69bpx4tZ1LgjNy4il9fp0Tj2LFeDxx/UocVhw8ViR8Ws55E9dKWJFfdljRtfnt2G03cW1+BxD81BwjbzjvdAhHVh",
                "3W4M3FOgcCk6YOJjmYdAYwaWoPk6YOJh3rRPjZfF5OFQtns7Gou7wwxCT7nQoNeaeuIe9AIJRN9zGmymsDoKbeZEb8cQRcdvTGZAdHPC8Hl4Xh5HjQbBK7jrsOmg0fmhE+VaDZJNa12xW3OmjWGpoViiutyzPlBrgYupT737JYZqM6Te83Hiiixg/Juqx8",
                "pnz0SVvehoWetzPX83aIEUwbZ9jB3VuPewTquXn9um57OzR0eTxoOYtoj1AHLR20HDK0JHw6K0NLck0HLfmtDlr23vY2HBFgFkSimOHCkZovQTMXJR0YMNOc3aTDajWHEdQ3Xfs0Rw40dHhan6il0OwzQq8e2rB1jLoCh7o+DeoytGETCMsOdbk2bAe0Yc",
                "NNnHdho3UEbIjez16IVwsuP8VnFobjSRxJWAyqTcfjhTglVVqtOGCm/LljMsl7FhVa3c5dq9tBxWGrm3ZUV5XWAa+uykp1WMx1+nBgzPXEdWDs5GBsESk9ccW1Ehjjlx0YM4CxsOT/ApIKMFbAVfMAjnaqi0UizSPeg+WCIFWhw+zcdZg9AqTiDdnQ6dYU",
                "XxkdWzrAYRVmszviyRpiaTp36LxdQ0FYDY9xqkVYzt3lEJZDWMNEWFEYxmWEJa4VEZa47BDWwQhrQWQD+d+0HmMB1Xk7lTPHWL4Eqi4olHi23WaLGU6NUJR1p6+So6njHC7bOOLRj3PqrSea8105ZOWQlUNWDlkZkNV0MlpEwWRarMuMR+NgpsYELxRcuS",
                "a0A8vTsjyeXAJddS3+rZrQ9uapOlM8VX/guANUDlA5QOUAlQNU+YGTi9EiiGRHVbyYjWbT6UXDKTkeOKZfFH/LrS/CwLW+GIgzS+msKnW5qIwE6r1aSiCw4L+yRlQ6F1VtD9bTpbp3Hfv7pICKyMLxglb7Dznf3VUZfh5UZagyBD6Ny6hqvNA1sBC3uirD",
                "3nuLhTYZWGKBzxxs+RKacoHBgfmuTF3Wq5KXJBXaKu29g7T2VgdYBkNzZVUAL9f73gi8ZlMHvBzwGj7wmvF6tHrgRW91wMv1vu8ccblo4em9V1pgVeXQqku0KiKBC3Jbucwq57dy8MnBJ+e3GqTfKh6F03BaChfOR7NwNpuJlKwLA1NybFBuZhqGrpnpGa",
                "GrbpqYnihi6BqTXgD0ms5dY1IHvYYPvQiflhuTwjUd9OK3OujVe2PS+BM1JpU9WKHrSzq0mKEBVqkem867WZ1bV/eGYb/a1qIOPDnw5MCTA08OPDUFT4tgNitAp2gEBzZNRHPRS8JPRa9VLDcRDSPXRHR4iEqXcqXr2yAjr8rDDAV80YEVAybpBo7V+rLC",
                "g+CYmnumc+xVYFKX/X4oGnPlhA6IDQeImcoJ53Olt6i4VgJi/LIrJzy8t+gCOl+hz6au89V8HvEFuiCsFRWwlusuOqDuotWuLC3EUCNhZifWCc8tPCwzS4VUB4cHnYfr9JjKHZ7jMFVbTIWrroKqOJiNgxKoItd0PRrErSqoeoapClDFjM1PhKbi0rE5SG",
                "yEU/Rfhx+cE9u1H70UX5cvAa4LChZeRoGhpiuTztul6/Vel75VAdPqz9vpp/G7zvtVqEE8RjCyOV0arNtn7/suqbYhwzUXi/w8cM0QiwRkxvs11aM1equLRfYei4xGcwLOxqK/1icCZ64WcaDZ8jad4mvQh437rJsIY23L0q4jjP25w1yIkYOs0LnDHL4a",
                "KL4yhBgFlrLDVy7E2MQp1vFZ0rNwFMfhpIC5olE0notLBc8l0wvnjr3kwORYDkzGUxeYHAIYq/J+5dhEH6bU9TqdmkHJYQ0jWvXbOoavq2LGDoYNMCoZOBjmYFi3MCyaThQYxq+VYBi/7GDY4SfxBHZ+LEr1+cUAKqTur6knJdWHQdAsqZ69I8dT+YVj4q",
                "n8qwfhKZbjRGZ6QkBFpMjqK1cR81KjhnFBmVvH+pq989QAgVOerA1u9u2VU4SXqQgpXyqaMAIxVOo5iddUTZjfqmpCAsATOd7DtojY+Iy5bFVhgR3PTyGW/BIgAjDmg0vgXT+uAKhmy+WOxX/SLTofvN94Qnp4v//JCz91H0pQkI0ScwatIBsm5gxNPSp9",
                "jOYt9KHuJcOyl506dOrQqUOnDgeqDhulQgxbHTZLhRiaOlQsu6ImCzqp8Gn0Pac5neZ0mtNpTqc5dX7XqOB3bVZgO2g9evZ+V8UmnEVdK0/tJ5zd6bTnoLRnuIgV7Umu6bQnv9VpT6c9j2F3NquPHLS+PHM3rGIHzqwT5Ove4hSiU4hDU4gLe4VoKERzCt",
                "EpxB4UonPEDkYhTjpRiJq3OIXoFOLQFOLYXiEaUladQpQVYlRUiIQTvzqF2MK/Opb9q+HUqcehqkeIxnQdmtR8wulOpzsHpTvjebncI79W0p38stOdTnceQ3dO6Qf5n3NZlcaRU6UDUaVhjY3YpkDE4p0n1p1OUV6motxk9/oGYFEwmy4UVcmvlVQlv+za",
                "tVoqR05273qT7T2mF5dK54lPqAXDQmnk2JVGDlzzda7rnJ3o1N/p7cTFVM1hJdd0yo/f6uxEF3Q8QtBxfEnFkBdoCnads+q0pdOWZ6AtFVPRrC2dV9V5VY9nTxZKPsau5GNI6jPoOyip/YRTn059Dkl9huFESegR14rqU1x26tOpz2MYm5dU8nHexqaSX9",
                "N7q4G67znN6TTnyTWn6LZerznprU5zOjftUQzPcTGfJ5zKhuh07AzRAalWV03pNObn0JiTeKbYmvxaSWPyy05jOlvzCLbmdOxszYEoROeZddrSaUunLZ22HJi2lO3JQoHILHL25GDUZ10pZJsSEYt3On3p9OWJ9eUsDqKyvpxFupoRcavTl438saJyRNKZ",
                "cv0InmXqlKhtP9hCtcncVZsMWIm6eKfTr59dvy4iJdFWXCvpV37Z6Vdnjx5FlRYSbecu0XY4qrTmvK12HQvqXukaFjjV2INqxEPBFcUYhaGSQiuuFRWjuOyaFViqQkwBuiYLlH56Hcdyep4SIi238inOUdNTnOkrcoUn/j6mvhMfPRN1B0HT4KpC6ZlOpm",
                "QWIkNwpYGDADSbiIM+p3Kbvqw2S5B3VIk7lfdZVN5YHKmVq7yx/pit/LKq8jZpss1VXnErfybVFxZVH9KU6z5Z6YXBeDRfRLP5WNJ9i/FoHMyjyeUqQKbwooL6KyrDqawMo2bprU4ZtlSGkEHUVidWmnpnovXCktYDkCqUXs9CzmnTs9SmhEjLD406nczm",
                "UVmdTmaaVJ/8VmdBWhaPIM29a5QE90QkIO29n3/ycjGDcctk+/Jxj/LN+5H+8ZCRrf70eR2svqRSG6XHgujNFSr765jqlH2ykBUblJTpfyTLL29PxaTYgGlS+iUp5oU69mj+Uzs1OSCt6Ky/y9RXL8n24Vmrr8qpqRX6ypSayjapIRCIO+7CNZbJ8MvJ/s",
                "k0Tm7RzWWLLm6WYOosupYWXUQtuqaG3biP7JjqDwzHCnS+z4vVfgbfp9qbfKzvTT6u6E3ufJ/NfJ+fTwOGhQhfw2bkTgX2HeGrUHrWzs0h67Wyd9PptUvXa2oj1bG+keq4opGq02vadBbujKTpLHyXeT/95AXofIRdco/yE65tiOQteBzDMB7FsziazuXI",
                "33Q0nUyni5ImxOWJmIa8IHVYjP/xDjf8z0IEsGGDG6csjxQBpFzZo6GofmA4CtUZip9MoWoK+Mf6Av5xRQG/U6hNk2Rmo3ARRhM5SSYMotFiHM5nZWV5gWZjwXPasDTfacLje04PNhtPH/5zZuMn1nK8xF7Wctqy+/yy03JHMhuD6SgKZ1NopC3pwmAUR7",
                "NofKGq0JeUn8tacVkrLmvlsykqQ9ZKN5rKZa24rBVzjUIhZtewpYszvo7khqzPVzm0Vm/IgT3nh7xYxWew0NTGLWN945ZxReMWZ6E190NGwXi+mEg6cDEdzcez+fTyFWFUUITNGrI4RTiY/M22PslBaTznk/xkGk/TkWWs78gyrujI4jRePz7J2SiIphNQ",
                "CYX43CyIJvGFKkZfUoXOJ+l8ks4n+dkUlcEn2Y2mcj5J55M0m2KYKfn9+/8F",
            };
        }
    }
}
