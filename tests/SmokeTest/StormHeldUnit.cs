using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// What an agent is told of a siege of its own whose storm is held (unit storm-held, Dec 30): in my own game the report said "by its rule the camp storms now" while the storm guard
        /// held the storm, and my lieutenant told me so. Written from the entries besiege.held-said and besiege.held-why and the contract storm-held alone. The siege order runs on a made-up
        /// world, an hour at a time, and after every hour the checks read what the realm's agent reads. The wording is free, so the checks look for the facts an entry names; a siege whose
        /// storm isn't held must read as it did before the unit, word for word (AsBefore holds the old words).
        /// </summary>
        private static void StormHeldTests(string root) => new StormHelds(root).Run();

        /// <summary>"SmokeTest --storm-held [words]": these checks alone; with words, only the parts whose name holds one of them (each part's name and time is printed after it).</summary>
        private static int StormHeldAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-storm-held");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return StormHeldAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int StormHeldAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.Agent = "shadow";
            Settings.AgentDir = Path.Combine(root, "agent");
            Live.CampaignRunning = true;
            new StormHelds(root) { Only = only }.Run();
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>
        /// Grishnakh, 1,000 strong, besieges Dale in a made-up world of its own. He is where the check puts him, a camp stands when the check sets it up, and the game's side is a catcher: what
        /// Runner.StormSink hands over is what the game would go by.
        /// </summary>
        private sealed class StormHelds
        {
            private const string Dale = "town_dale", West = "castle_west", Far = "castle_far", Fornost = "castle_men";
            private const float DaleX = 400, DaleY = 400;
            private const string Said = "besiege.held-said", Why = "besiege.held-why";

            private readonly string _root;
            /// <summary>Only the parts whose name holds one of these words; none: all.</summary>
            public string[] Only = new string[0];

            // the world of this check
            private readonly List<PartyRow> _parties = new List<PartyRow>();
            private readonly Dictionary<string, StormRule> _handed = new Dictionary<string, StormRule>();
            private readonly Dictionary<int, string> _verbs = new Dictionary<int, string>();
            private readonly Dictionary<string, string> _holder = new Dictionary<string, string>();
            private readonly HashSet<string> _unseen = new HashSet<string>();   // parties our realm saw before and doesn't now
            private Action<Snapshot> _more;
            private SiegeRow _siege;
            private PartyRow _me;
            private Snapshot _s;   // the hour our realm looked at last
            private string _us = "orcs", _them = "player_k";
            private double _hour = 500000;
            private int _id = 61000, _seat;

            // what must hold in every hour of every check, noted hour by hour (Follow)
            private int _hours, _heldHours, _freeHours;
            private readonly List<string> _unlike = new List<string>(), _unsaid = new List<string>(), _falsely = new List<string>(), _storms = new List<string>(), _decided = new List<string>(), _other = new List<string>();

            public StormHelds(string root) { _root = Path.Combine(root, "storm-held"); }

            public void Run()
            {
                Action<int, Move> move = Runner.MoveSink;
                Action<int, string> release = Runner.ReleaseSink;
                var then = Runner.ThenSink;
                var storm = Runner.StormSink;
                var drill = Runner.DrillSink;
                double danger = Library.DangerHours.Default;
                bool notify = Settings.Notify;
                Settings.Notify = false;
                Library.DangerHours.Default = 3;   // as the orders run in the game
                if (Directory.Exists(_root)) Directory.Delete(_root, true);
                Runner.MoveSink = (id, m) => _verbs[id] = m.Verb + " " + m.Place;
                Runner.ReleaseSink = (id, why) => { };
                Runner.ThenSink = (id, next) => { };
                Runner.DrillSink = (party, r) => { };
                Runner.StormSink = (party, r) => { if (party == null) _handed.Clear(); else _handed[party] = r; };
                try
                {
                    Seat();
                    Part("names", Names);
                    Part("the guard", TheGuard);
                    Part("why, how many", HowMany);
                    Part("why, what comes of it", WhatComesOfIt);
                    Part("limits", Limits);
                    Part("whole realms", WholeRealms);
                    Part("a load", ALoad);
                    Part("two at once", TwoAtOnce);
                    Part("the rule's own hour", OwnHour);
                    Part("hunger", Hunger);
                    Part("not held", NotHeld);
                    Part("between two reports", Between);
                    Part("new numbers", NewNumbers);
                    Part("whose rule", WhoseRule);
                    Part("another realm", AnotherRealm);
                    Part("a fight", AFight);
                    Part("every place", EveryPlace);
                    Part("the order's messages", Messages);
                    Part("the guard switched off", GuardOff);
                    Part("my lieutenant", MyLieutenant);
                    Part("the plain function", PlainFunction);
                    Part("the game's side", GamesSide);
                    Part("by chance", ByChance);
                    Part("every hour", EveryHour);
                }
                finally
                {
                    Runner.Reset();
                    Runner.MoveSink = move;
                    Runner.ReleaseSink = release;
                    Runner.ThenSink = then;
                    Runner.StormSink = storm;
                    Runner.DrillSink = drill;
                    Library.DangerHours.Default = danger;
                    Settings.Notify = notify;
                    Brain.Reset("storm-held-none", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(_root, "none"), "live", "all") }, null);
                }
            }

            private void Part(string name, Action a)
            {
                if (Only.Length > 0 && !Only.Any(name.Contains)) return;
                var clock = Stopwatch.StartNew();
                if (_us != "orcs") { _us = "orcs"; _them = "player_k"; }
                try { a(); }
                catch (Exception e) { Check(false, "contract, " + name + ": ended early: " + e); }
                Console.WriteLine("  (" + name + ": " + clock.ElapsedMilliseconds + " ms)");
            }

            // ---------- the unit's own names, reached so that these checks also build on a version without them ----------

            private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            private static readonly MethodInfo GivenBack = typeof(Runner).GetMethods(Any).FirstOrDefault(m => m.Name == "StormRuleGiven" && m.GetParameters().Length == 2);

            private static bool HasMember(Type t, string name, Type of) => t.GetField(name, Any)?.FieldType == of || t.GetProperty(name, Any)?.PropertyType == of;
            private static object Get(object o, string name) => o == null ? null : o.GetType().GetField(name, Any) is FieldInfo f ? f.GetValue(o) : o.GetType().GetProperty(name, Any)?.GetValue(o);
            private static void Put(object o, string name, object v)
            {
                if (o.GetType().GetField(name, Any) is FieldInfo f) f.SetValue(o, v);
                else if (o.GetType().GetProperty(name, Any) is PropertyInfo p && p.CanWrite) p.SetValue(o, v);
            }
            private static string By(StormRule r) => Get(r, "HoldBy") as string;
            private static string Ends(StormRule r) => Get(r, "HoldEnds") as string;
            private static StormRule HeldOf(Forecast.SiegeClock c) => Get(c, "Held") as StormRule;
            private static StormRule Given(string party, Snapshot s) => GivenBack == null ? null : GivenBack.Invoke(null, new object[] { party, s }) as StormRule;

            /// <summary>Is it the same rule? One that leaves the storm to the game's commander and holds nothing says as much as none.</summary>
            private static bool Same(StormRule a, StormRule b)
            {
                if (a != null && a.Mode == 0 && !a.Now && !a.Hold) a = null;
                if (b != null && b.Mode == 0 && !b.Now && !b.Hold) b = null;
                if (a == null || b == null) return a == null && b == null;
                return a.Mode == b.Mode && a.Engines == b.Engines && Math.Abs(a.Ratio - b.Ratio) < 1e-4 && a.Now == b.Now && a.Hold == b.Hold && a.HoldWhy == b.HoldWhy && By(a) == By(b) && Ends(a) == Ends(b);
            }

            private static StormRule Plain(StormRule r) => r == null ? null : new StormRule { Mode = r.Mode, Engines = r.Engines, Ratio = r.Ratio, Now = r.Now };

            private static string Show(StormRule r) => r == null ? "no rule" : "storm " + r.Mode + (r.Now ? ", at once" : "") + (r.Hold ? ", held by " + (By(r) ?? "nobody knows whom") + ": " + (r.HoldWhy ?? "no reason") + "; ends: " + (Ends(r) ?? "not said") : ", not held");

            private void Names()
            {
                Check(HasMember(typeof(StormRule), "HoldBy", typeof(string)), "contract: a storm rule has HoldBy, what holds the storm in a few words");
                Check(HasMember(typeof(StormRule), "HoldEnds", typeof(string)), "contract: a storm rule has HoldEnds, what would end the hold");
                Check(HasMember(typeof(Forecast.SiegeClock), "Held", typeof(StormRule)), "contract: a siege's clock has Held, the rule while it holds the storm");
                Check(GivenBack != null && GivenBack.ReturnType == typeof(StormRule) && GivenBack.GetParameters()[0].ParameterType == typeof(string) && GivenBack.GetParameters()[1].ParameterType == typeof(Snapshot),
                      "contract: Runner.StormRuleGiven(party, snapshot) gives a storm rule back (" + (GivenBack == null ? "there is none" : GivenBack.ToString()) + ")");
            }

            // ---------- the world ----------

            /// <summary>A new load: my realm's agent, and my lieutenant, who serves the kingdom.</summary>
            private void Seat()
            {
                string lt = Path.Combine(_root, "lieutenant");
                Directory.CreateDirectory(lt);
                File.WriteAllText(Path.Combine(lt, "agent.txt"), "realm = player_k\r\nmode = live\r\nlords = all\r\nchannel = warroom\r\nkind = lieutenant\r\n");
                var configs = new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(_root, "orcs"), "live", "all"), AgentConfig.Read(lt) };
                Brain.Reset("storm-held-" + ++_seat, double.NaN, configs, null);
                Runner.Reset();
            }

            private static PartyRow Lord(string id, string name, string faction, double strength, double x, double y) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = (int)strength, SizeLimit = (int)strength, Strength = (float)strength, Speed = 4, FoodDays = 30, Gold = 5000,
                X = (float)x, Y = (float)y, Doing = "Hold", Spottable = true, Morale = 80
            };

            private PartyRow Ours(string id, string name, double strength, double x) { PartyRow p = Lord(id, name, _us, strength, x, DaleY); _parties.Add(p); return p; }

            /// <summary>An enemy so strong, so many hours east of Dale by the march clock.</summary>
            private PartyRow Enemy(string id, string name, double strength, double hours, string faction = null)
            {
                PartyRow p = Lord(id, name, faction ?? _them, strength, DaleX, DaleY);
                _parties.Add(p);
                Off(p, hours);
                return p;
            }

            private void Off(PartyRow p, double hours)
            {
                double near = 0, far = 12 * hours + 1;
                for (int i = 0; i < 18; i++)
                {
                    p.X = DaleX + (float)((near + far) / 2);
                    p.Y = DaleY;
                    if (Now().HoursTo(p, DaleX, DaleY) < hours) near = (near + far) / 2; else far = (near + far) / 2;
                }
            }

            private static void Is(PartyRow p, double strength) { p.Strength = (float)strength; p.Men = p.SizeLimit = Math.Max(1, (int)strength); }

            private static SettlementRow Fort(string id, string name, string kind, string faction, double x, double garrison) => new SettlementRow
            {
                Id = id, Name = name, Kind = kind, Faction = faction, X = (float)x, Y = DaleY, Garrison = (int)garrison, GarrisonStrength = (float)garrison, WallLevel = 1
            };

            private Snapshot Picture(string realm = null)
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "storm-held-" + _seat;
                Add(s, Fort(Dale, "Dale", "town", _them, DaleX, 10));
                Add(s, Fort(West, "West Keep", "castle", _us, 365, 500));
                Add(s, Fort(Far, "Far Keep", "castle", _us, 340, 2000));
                foreach (var (id, name, foes) in new[] { ("dg", "Dol Guldur", new[] { "player_k" }), ("rohan", "Rohan", new string[0]) })
                {
                    s.Factions[id] = new FactionRow { Id = id, Name = name, Ruler = "Theoden" };
                    s.FactionNames[id] = name;
                    foreach (string foe in foes) { s.Factions[id].AtWar.Add(foe); s.Factions[foe].AtWar.Add(id); }
                }
                s.Factions["orcs"].Allies.Add("dg");
                s.Factions["dg"].Allies.Add("orcs");
                _more?.Invoke(s);
                foreach (KeyValuePair<string, string> h in _holder) s.SettlementById[h.Key].Faction = h.Value;
                if (_siege != null)
                {
                    s.SettlementById[Dale].Besieger = _siege.Besieger;
                    s.SettlementById[Dale].BesiegedBy = _siege.BesiegerFaction;
                    _siege.Attackers = _parties.Where(p => p.Besieging == Dale).Sum(p => p.Strength);
                    _siege.AttackerMen = (int)_siege.Attackers;
                    s.Sieges.Add(_siege);
                }
                SeenBy(s, realm ?? _us);
                foreach (string p in _unseen) s.WatchedSees.Remove(p);
                return s;
            }

            /// <summary>The hour as that realm has it: it sees every party of the others, and into its own castles and towns.</summary>
            private static Snapshot SeenBy(Snapshot s, string realm)
            {
                s.Watched = realm;
                s.HostileToWatched = new HashSet<string>(s.Factions[realm].AtWar);
                s.WatchedSees = s.Parties.Where(p => p.Faction != realm).ToDictionary(p => p.Id, p => new Sighting { Party = p.Id, By = "a scout", Distance = 10f });
                s.InspectedByWatched = new HashSet<string>(s.Settlements.Where(h => h.Faction == realm).Select(h => h.Id));
                return s;
            }

            private World Now() => Runner.WorldFor(Picture());

            /// <summary>A storm begun now, run ahead as the realm itself does it: the guard's own weighing.</summary>
            private World.StormCheckResult Ahead() => Now().StormCheck(Dale);

            /// <summary>Six in the morning of a day long after the last, and only Grishnakh about, close to the walls of Dale.</summary>
            private void Fresh()
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                _hour = Math.Floor(_hour / 24) * 24 + 24 * 9 + 6;
                _parties.Clear();
                _handed.Clear();
                _holder.Clear();
                _unseen.Clear();
                _verbs.Clear();
                _more = null;
                _siege = null;
                _s = null;
                _me = Ours("me", _us == "orcs" ? "Grishnakh" : "Faramir", 1000, 396);
            }

            private void Look()
            {
                Diag.Hours = _hour;
                _s = Picture();
                Brain.Decide(_s);
                Follow();
            }

            private void Hours(int n) { for (; n > 0; n--) { _hour++; Look(); } }

            private ToolOrder Order(PartyRow lord, (string Name, double Value)[] settings)
            {
                var o = new ToolOrder { Tool = "besiege", Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = Dale, Realm = _us };
                foreach ((string name, double value) in settings) o.Settings[name] = value;
                if (!o.Settings.ContainsKey("relief_ratio")) o.Settings["relief_ratio"] = 5;   // the relief itself is told of only at the highest bar there is
                return o;
            }

            private int Give(PartyRow lord, params (string Name, double Value)[] settings)
            {
                if (_s == null || _s.Hours < _hour || !_s.PartyById.ContainsKey(lord.Id)) Look();   // an order begins at once only for a lord the realm has seen where he stands
                Runner.Start(++_id, Order(lord, settings));
                return _id;
            }

            private bool Besieges(int id) => _verbs.TryGetValue(id, out string v) && v == "besiege " + Dale;

            private static void Joins(PartyRow p) { p.X = 397; p.Y = DaleY; p.Besieging = p.TargetSettlement = Dale; p.Doing = "BesiegeSettlement"; }
            private static void Leaves(PartyRow p) { p.Besieging = p.TargetSettlement = null; p.Doing = "Hold"; p.X = 300; }

            /// <summary>Our camp, or an ally's, stands before Dale from this hour on, that lord its leader. Its preparations take 200 hours, so nobody thinks of a storm yet.</summary>
            private void Camp(PartyRow leader, params PartyRow[] others)
            {
                foreach (PartyRow p in others.Concat(new[] { leader })) Joins(p);
                _siege = new SiegeRow
                {
                    Settlement = Dale, Besieger = leader.Id, BesiegerFaction = leader.Faction, StartHours = _hour, Prep = 0, PrepRate = 0.005f, WallLevel = 1, Advantage = 1, Defenders = 100, DefenderMen = 100, AttackerMorale = 80, Food = 200,
                    WallSections = new List<float> { 1, 1 }, WallSectionHp = 1000
                };
            }

            /// <summary>Told to besiege Dale, he set out for the walls, and our camp has stood three hours now under him, others with him.</summary>
            private int Camped(PartyRow[] others, params (string Name, double Value)[] settings)
            {
                int id = Give(_me, settings);
                for (int i = 0; i < 4 && !Besieges(id); i++) Hours(1);
                Camp(_me, others ?? new PartyRow[0]);
                Hours(3);
                return id;
            }

            /// <summary>The camp builds a ram, towers and throwing engines, each in ten hours.</summary>
            private void Builds() { foreach (string e in new[] { "ram", "siege_tower_level1", "ballista", "onager" }) _siege.Rates[e] = 0.1f; }

            /// <summary>The camp could storm: both stretches of wall are down, and its preparations are done, or will be in so many hours (they stand still here, whatever hours pass).</summary>
            private void Ready(double prepared = 0, int defenders = 300)
            {
                _siege.Prep = prepared == 0 ? 1 : 0;
                _siege.PrepRate = prepared == 0 ? 0 : (float)(1 / prepared);
                _siege.WallsDown = true;
                _siege.WallShare = 0;
                _siege.WallSections = new List<float> { 0, 0 };
                _siege.Defenders = _siege.DefenderMen = defenders;
            }

            /// <summary>
            /// A castle of the enemy's realm, or of Rohan's, at war with us and at peace with it, so far from Dale that its lords could be there that many hours before a storm's end (after it, if
            /// negative). It is the farthest that realm has: Fornost is ours in these checks.
            /// </summary>
            private void Realm(string whose, double sooner)
            {
                double off = (Ahead().Hours - sooner) * 2.8 / 1.3;
                _holder[Fornost] = _us;
                Action<Snapshot> before = _more;
                string us = _us;
                _more = s =>
                {
                    before?.Invoke(s);
                    if (whose == "rohan" && !s.Factions["rohan"].AtWar.Contains(us)) { s.Factions["rohan"].AtWar.Add(us); s.Factions[us].AtWar.Add("rohan"); }
                    Add(s, whose == "rohan" ? Fort("castle_rohan", "Edoras", "castle", "rohan", DaleX + off, 300) : Fort("castle_hill", "Amon Sul", "castle", whose, DaleX + off, 300));
                };
            }

            /// <summary>The strength from which that enemy, where he stands, would beat a storm or leave us less than that share of our men, by the realm's own reckoning.</summary>
            private double Turns(PartyRow foe, double share)
            {
                double few = 1, many = 40000, was = foe.Strength;
                for (int i = 0; i < 20; i++)
                {
                    double x = (few + many) / 2;
                    Is(foe, x);
                    if (Ahead().Clear(share)) few = x; else many = x;
                }
                Is(foe, was);
                return many;
            }

            private static (string, double)[] S(params (string, double)[] settings) => settings;
            private static string With((string Name, double Value)[] settings) => settings.Length == 0 ? "with the usual settings" : "with " + string.Join(" and ", settings.Select(s => s.Name + " " + s.Value.ToString("0.##", CultureInfo.InvariantCulture)));
            private static string N(double d) => double.IsNaN(d) ? "no" : d.ToString("#,0.##", CultureInfo.InvariantCulture);

            private void Adjust(int id, string name, double value) =>
                Runner.Adjust(id, new Dictionary<string, double> { [name] = value }, new AgentChannel.AgentOrder { Poke = -1, File = "storm-held-" + id + "-" + _hour + "-" + name + value, Lord = _me.Leader, Do = "adjust", Received = DateTime.Now });

            // ---------- what the agent reads ----------

            private sealed class Line
            {
                /// <summary>The whole line; the siege's own clock in it, from the preparations on; and that clock up to the bracket with the besiegers' strength.</summary>
                public string All = "", Clock = "", Front = "";
                public ClockItem Item;
                public double DecidedAt => Item?.DecidedAt ?? double.NaN;
            }

            private static Line LineOf(List<string> lines, List<ClockItem> items)
            {
                var r = new Line();
                int i = lines.FindIndex(l => l.StartsWith("Dale [" + Dale + "]", StringComparison.Ordinal) && l.Contains("besieged by"));
                if (i < 0) return r;
                r.All = lines[i];
                r.Item = i < items.Count ? items[i] : null;
                int p = r.All.IndexOf(": preparations", StringComparison.Ordinal);
                r.Clock = p < 0 ? "" : r.All.Substring(p + 2);
                int b = r.Clock.IndexOf(" (besiegers ", StringComparison.Ordinal);
                r.Front = b < 0 ? r.Clock : r.Clock.Substring(0, b);
                return r;
            }

            /// <summary>The siege of Dale as the realm of that hour reads it in its report.</summary>
            private static Line Read(Snapshot s)
            {
                View v = Views.Build(s, s.Watched, s.WatchedSees, s.HostileToWatched, Brain.Get(s.Watched));
                return LineOf(v.Clocks, v.ClockItems);
            }

            private static string Plainly(string t) => Regex.Replace(t ?? "", @"\s+", " ").Trim(' ', '.', ';', ':', ',');

            /// <summary>Do these words stand in the text, whatever their capitals and the stop after them? Nothing stands nowhere.</summary>
            private static bool Has(string text, string words) => Plainly(words).Length > 0 && Plainly(text).IndexOf(Plainly(words), StringComparison.OrdinalIgnoreCase) >= 0;

            private static string Without(string text, params string[] words)
            {
                text = Plainly(text);
                foreach (string w in words)
                {
                    int i = Plainly(w).Length == 0 ? -1 : text.IndexOf(Plainly(w), StringComparison.OrdinalIgnoreCase);
                    if (i >= 0) text = text.Remove(i, Plainly(w).Length);
                }
                return text;
            }

            /// <summary>Does it say of the storm that it is held?</summary>
            private static bool SaysHeld(string front) => Regex.IsMatch(front ?? "", @"\bstorm[^.]*\b(held|holds?|holding)\b|\b(held|holds?|holding)\b[^.]*\bstorm", RegexOptions.IgnoreCase);

            /// <summary>Words that give a storm its hour, or its chance. Beside a hold they are never true.</summary>
            private static readonly Regex Storms = new Regex(@"\bstorms (now|about|today)\b|\bby it the camp storms\b|\b(may|can|will) storm (now|about)\b|\bstorm could come\b|\bchance it comes within\b|\bmore likely than not\b|\bstorm is likeliest\b", RegexOptions.IgnoreCase);

            private static readonly Regex Guard = new Regex(@"storm.guard", RegexOptions.IgnoreCase), Whole = new Regex(@"realm|every lord|question", RegexOptions.IgnoreCase), Load = new Regex(@"\bload|\bsave|weigh|look|yet", RegexOptions.IgnoreCase);

            private const int Most = 900;
            private static string Shown(Line t) => "read: " + (t.Clock.Length == 0 ? "no line" : t.Clock.Length > Most ? t.Clock.Substring(0, Most) + " ..." : t.Clock);

            /// <summary>The five things a line owes the agent while something holds the storm: that it is held, by what, why, what would end it, and no hour for it.</summary>
            private void Owes(string when, Line t, StormRule r, Regex by, Regex notBy = null)
            {
                Check(SaysHeld(t.Front), Said + ": " + when + ": the siege's line says that the storm is held (" + Shown(t) + ")");
                Check(By(r) != null && by.IsMatch(By(r)) && (notBy == null || !notBy.IsMatch(By(r))) && Has(t.Front, By(r)), Said + ": " + when + ": and by what (" + (By(r) ?? "nothing named") + "; " + Shown(t) + ")");
                Check(Has(t.Front, r?.HoldWhy), Said + ": " + when + ": and why (" + (r?.HoldWhy ?? "no reason") + "; " + Shown(t) + ")");
                Check(Has(t.Front, Ends(r)) && !Has(r.HoldWhy, Ends(r)) && !Has(By(r), Ends(r)), Said + ": " + when + ": and what would end it (" + (Ends(r) ?? "not said") + "; " + Shown(t) + ")");
                Match m = Storms.Match(t.All);
                Check(t.All.Length > 0 && !m.Success, Said + ": " + when + ": it gives no hour and no chance for the storm (" + (m.Success ? "it says \"" + m.Value + "\"; " : "") + Shown(t) + ")");
            }

            private void Undecided(string when, Line t) =>
                Check(t.Item != null && double.IsNaN(t.DecidedAt), Said + ": " + when + ": no hour is given by which the siege is decided (" + (t.Item == null ? "no line" : double.IsNaN(t.DecidedAt) ? "none" : "in " + N(t.DecidedAt - _hour) + " hours, " + t.Item.Why) + ")");

            // ---------- the old words, for a siege whose storm nothing holds ----------

            private static string Percent(double p) => p >= 0.995 ? "almost certain" : p < 0.005 ? "almost none" : Math.Round(p * 100) + "%";

            private static string OldRule(StormRule r) => r.Now ? "storm as soon as the camp may (a relief bar was met)"
                : r.Mode == 1 ? "storm once ready" + (r.Engines > 0 ? ", " + r.Engines + (r.Engines == 1 ? " engine" : " engines") + " in place" : "") + (r.Ratio > 0 ? ", the besiegers " + r.Ratio.ToString("0.#", CultureInfo.InvariantCulture) + " times the defenders" : "")
                : r.Mode == 2 ? "do not storm" : r.Mode == 3 ? "storm once the walls are down (against the player in person under the siege drill: and his engines silenced, four fire onagers in place)" : "the game's own commander decides";

            /// <summary>The siege's clock in the words of before this unit (known: the realm can see into the siege).</summary>
            private static string OldText(SiegeRow g, Forecast.SiegeClock c, StormRule rule, string stormNow, bool known)
            {
                var sb = new StringBuilder();
                sb.Append(g.Prep >= 1 ? "preparations done" : double.IsNaN(c.PrepDoneAt) ? "preparations not done within 10 days" : "preparations done in about " + Forecast.HoursText(c.PrepDoneAt - c.Now) + " (" + Text.When(c.PrepDoneAt) + ")");
                var built = g.Engines.Where(e => e.Progress >= 1f).GroupBy(e => Forecast.EngineName(e.Type)).Select(x => x.Count() + " " + x.Key + (x.Count() > 1 ? "s" : "")).ToList();
                if (built.Count > 0) sb.Append("; built: " + string.Join(", ", built));
                if (c.Engines.Count > 0) sb.Append("; next: " + string.Join(", ", c.Engines.Take(3).Select(e => Forecast.EngineName(e.Key) + " in about " + Forecast.HoursText(e.Value - c.Now))));
                sb.Append(". ");
                if (!known)
                {
                    sb.Append("The besiegers' strength is " + Text.N((int)Math.Round(g.Attackers)) + "; who defends the walls, and their food, cannot be seen from here, so neither can when a storm comes.");
                    if (!double.IsNaN(c.CohesionOutAt)) sb.Append(" The besieging army holds together about " + Forecast.HoursText(c.CohesionOutAt - c.Now) + " more.");
                    return sb.ToString();
                }
                sb.Append(Forecast.WallsText(g, c)).Append(' ');
                if (rule != null && (rule.Mode != 0 || rule.Now))
                    sb.Append("Your storm rule: " + OldRule(rule) + "; by it the camp storms " + (double.IsNaN(c.RuleStormAt) ? "not within 10 days" : c.RuleStormAt <= c.Now + 0.2 ? "now" : "about " + Text.When(c.RuleStormAt)));
                else if (c.Within240 <= 0) sb.Append(c.NeverByStrength ? "At this strength the besiegers would not storm within 10 days" : "No storm is likely within 10 days");
                else
                {
                    sb.Append("A storm could come from " + (c.FirstChanceAt <= c.Now + 0.2 ? "now" : "about " + Text.When(c.FirstChanceAt)) + "; chance it comes within a day " + Percent(c.Within24) + ", two days " + Percent(c.Within48) + ", three " + Percent(c.Within72));
                    if (!double.IsNaN(c.MedianAt)) sb.Append("; by " + Text.When(c.MedianAt) + " more likely than not");
                }
                sb.Append(" (besiegers " + Text.N((int)Math.Round(g.Attackers)) + " against defenders " + Text.N((int)Math.Round(g.Defenders)) + " times the walls' worth " + g.Advantage.ToString("0.0", CultureInfo.InvariantCulture) + "). ");
                if (stormNow != null) sb.Append(stormNow).Append(' ');
                if (!double.IsNaN(c.FoodOutAt))
                    sb.Append(c.FoodOutAt <= c.Now + 0.5 ? "The place has no food: a tenth of its garrison falls wounded each day"
                              : "Food lasts about " + Forecast.HoursText(c.FoodOutAt - c.Now) + " (" + Text.When(c.FoodOutAt) + ")"
                                + (g.LordsFood > 0 && Settings.SiegeFood ? ", counting the " + Text.N((int)g.LordsFood) + " food the lords inside carry, which feeds the place once its store is gone" : "")
                                + ", then a tenth of the garrison falls wounded each day");
                else sb.Append("Food holds");
                if (!double.IsNaN(c.CohesionOutAt)) sb.Append("; the besieging army holds together about " + Forecast.HoursText(c.CohesionOutAt - c.Now) + " more");
                return sb.Append('.').ToString();
            }

            /// <summary>The siege of Dale as the realm of that hour read it before this unit, had its camp that rule and nothing held the storm: the clock's words, the hour it is decided, and by what.</summary>
            private static (string Clock, double At, string Why) AsBefore(Snapshot s, StormRule rule)
            {
                SiegeRow g = s.Sieges.First(x => x.Settlement == Dale);
                SettlementRow h = s.SettlementById[Dale];
                bool ours = h.Faction == s.Watched, theirs = g.BesiegerFaction == s.Watched, known = ours || theirs || s.InspectedByWatched.Contains(Dale), fight = g.Storming || g.CampBattle != null;
                Forecast.SiegeClock c = Forecast.Siege(g, s.Hours, Plain(rule));
                string now = fight || !known ? null : Forecast.StormNow(s, g, theirs, Views.Joiners(s, s.Watched, s.WatchedSees, Dale, g.BesiegerFaction, h.Faction), double.NaN, "A storm begun now", s.Watched);
                if (now != null && !g.WallsDown && !double.IsNaN(c.WallsDownAt) && !double.IsNaN(c.AdvDown) && c.WallsDownAt > s.Hours + 0.5
                    && Forecast.StormNow(s, g, theirs, null, c.AdvDown, "One begun once the walls are down (about " + Text.When(c.WallsDownAt) + "), at today's strengths,", s.Watched) is string later) now += " " + later;
                bool own = rule != null && (rule.Mode != 0 || rule.Now);
                double storm = own ? c.RuleStormAt : c.MedianAt, at = double.NaN;
                if (!fight && known) foreach (double x in new[] { storm, c.FoodOutAt }) if (!double.IsNaN(x) && x > s.Hours - 1e-6 && (double.IsNaN(at) || x < at)) at = x;
                return (OldText(g, c, rule, now, known), at, double.IsNaN(at) ? null : !double.IsNaN(c.FoodOutAt) && Math.Abs(at - c.FoodOutAt) < 1e-6 ? "its food runs out" : "a storm is likeliest by then");
            }

            private static bool SameHour(double a, double b) => double.IsNaN(a) ? double.IsNaN(b) : Math.Abs(a - b) < 1e-6;

            /// <summary>Where two texts part, for a failure that explains itself.</summary>
            private static string Parts(string was, string now)
            {
                int i = 0;
                while (i < was.Length && i < now.Length && was[i] == now[i]) i++;
                return i == was.Length && i == now.Length ? "the same" : "from \"..." + was.Substring(Math.Max(0, i - 30), Math.Min(140, was.Length - Math.Max(0, i - 30))) + "\" to \"..." + now.Substring(Math.Max(0, i - 30), Math.Min(200, now.Length - Math.Max(0, i - 30))) + "\"";
            }

            private void ReadsAsBefore(string entry, string when, Snapshot s, StormRule rule)
            {
                Line t = Read(s);
                var (clock, at, why) = AsBefore(s, rule);
                Check(t.Clock == clock, entry + ": " + when + ": the siege's line reads as before, word for word (" + Parts(clock, t.Clock) + ")");
                Check(SameHour(t.DecidedAt, at) && t.Item?.Why == why, entry + ": " + when + ": and the hour it is decided is as before (" + N(at - s.Hours) + " hours, " + (why ?? "nothing") + "; now " + N(t.DecidedAt - s.Hours) + ", " + (t.Item?.Why ?? "nothing") + ")");
            }

            // ---------- every hour ----------

            private static void Note(List<string> list, string what) { list.Add(what); }

            private void Follow()
            {
                _hours++;
                string at = Text.When(_hour) + ": ";
                foreach (ToolInstance t in Runner.All().Where(t => t.Order.Tool == "besiege"))
                {
                    _handed.TryGetValue(t.Order.Party, out StormRule had);
                    StormRule back = Given(t.Order.Party, _s);
                    if (!Same(had, back)) Note(_unlike, at + t.Order.LordName + ": handed " + Show(had) + "; given back " + Show(back));
                }
                if (_siege == null) return;
                bool ours = _siege.BesiegerFaction == _us, fight = _siege.Storming || _siege.CampBattle != null;
                StormRule rule = ours && _handed.TryGetValue(_siege.Besieger, out StormRule r) ? r : null;
                Line line = Read(_s);
                if (rule?.Hold == true && !fight)
                {
                    _heldHours++;
                    if (!SaysHeld(line.Front) || !Has(line.Front, By(rule)) || !Has(line.Front, rule.HoldWhy) || !Has(line.Front, Ends(rule))) Note(_unsaid, at + Show(rule) + "; " + Shown(line));
                    if (Storms.Match(line.All) is Match m && m.Success) Note(_storms, at + "\"" + m.Value + "\"; " + Shown(line));
                    var (_, hunger, _) = AsBefore(_s, new StormRule { Mode = 2 });   // a camp told not to storm is decided by hunger or not at all
                    if (!SameHour(line.DecidedAt, hunger)) Note(_decided, at + "in " + N(line.DecidedAt - _hour) + " hours, " + line.Item?.Why + "; hunger " + N(hunger - _hour));
                }
                else
                {
                    _freeHours++;
                    var (clock, decided, why) = AsBefore(_s, rule);
                    if (SaysHeld(line.Front) || rule != null && (Has(line.Front, By(rule)) || Has(line.Front, rule.HoldWhy))) Note(_falsely, at + Shown(line));
                    if (line.Clock != clock || !SameHour(line.DecidedAt, decided) || line.Item?.Why != why) Note(_other, at + Parts(clock, line.Clock) + "; decided " + N(decided - _hour) + " before, " + N(line.DecidedAt - _hour) + " now");
                }
            }

            private void EveryHour()
            {
                string First(List<string> l) => l.Count == 0 ? "none was wrong" : l.Count + " were wrong, the first: " + l[0];
                Check(_hours > 0 && _unlike.Count == 0, "contract: in each of the " + _hours + " hours of these checks, and for every lord with a siege order, Runner.StormRuleGiven gives back the rule the game was handed, with what holds it, why and what would end it (" + First(_unlike) + ")");
                Check(_unsaid.Count == 0, Said + ": in each of the " + _heldHours + " hours in which the rule the game goes by holds the storm of a camp of ours, the line says so, by what, why and what would end it (" + First(_unsaid) + ")");
                Check(_storms.Count == 0, Said + ": and in none of them does it say that the camp storms now, or when, or how likely (" + First(_storms) + ")");
                Check(_decided.Count == 0, Said + ": and in all of them the siege is decided by hunger or not at all (" + First(_decided) + ")");
                Check(_falsely.Count == 0, Said + ": in none of the " + _freeHours + " other hours with a siege the line says that the storm is held (" + First(_falsely) + ")");
                Check(_other.Count == 0, "contract: in each of them the line, and the hour the siege is decided, are as they were before (" + First(_other) + ")");
            }

            // ---------- the guard ----------

            private void TheGuard()
            {
                foreach (var set in new[] { S(), S(("storm", 1)), S(("storm", 0)), S(("storm", 2), ("storm_on_relief", 0.2)), S(("storm", 3), ("storm_on_relief", 0.2)) })
                {
                    Fresh();
                    Camped(null, set);
                    Ready();
                    PartyRow foe = Enemy("one", "Halbarad", 9000, 6);
                    if (set.Any(x => x.Item1 == "storm_on_relief")) { foe.Doing = "DefendSettlement"; foe.TargetSettlement = Dale; }
                    if (set.Length > 0 && set[0].Item2 == 0) Builds();
                    Hours(2);
                    StormRule r = _handed[_me.Id];
                    Line t = Read(_s);
                    string when = "9,000 could join a storm after six hours, " + With(set) + ", and the storm guard holds it";
                    Check(r != null && r.Hold, "besiege.guard-holds: " + when + ", so that what follows means something (" + Show(r) + ")");
                    Owes(when, t, r, Guard, new Regex("realm", RegexOptions.IgnoreCase));
                    Undecided(when, t);
                    if (set.Length > 0 && set[0].Item2 == 0)
                    {
                        // storm 0: the game's own commander rolls for it, and what he would do isn't the storm's hour either
                        Forecast.SiegeClock game = Forecast.Siege(_siege, _hour, null);
                        string[] hours = new[] { game.FirstChanceAt, game.MedianAt }.Where(h => h > _hour + 1).Select(h => Text.When(h)).ToArray();
                        Check(!double.IsNaN(game.MedianAt) && !hours.Any(h => t.All.Contains(h)), Said + ": " + when + ": the hours at which the game's own commander would be likely to storm aren't said (" + string.Join(", ", hours) + "; " + Shown(t) + ")");
                    }
                }
                // the preparations are nearly done: the guard already holds it
                Fresh();
                Camped(null);
                Ready(1.9);
                Enemy("one", "Halbarad", 9000, 6);
                Hours(1);
                Line early = Read(_s);
                Check(_handed[_me.Id].Hold && SaysHeld(early.Front) && Has(early.Front, _handed[_me.Id].HoldWhy), Said + ": the camp's preparations take two hours more, and the guard holds the storm already: the line says so (" + Shown(early) + ")");
            }

            // ---------- why the guard holds it ----------

            private static readonly string[] Words = { "none", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };

            private static bool Counts(string why, int n) => Regex.IsMatch(why, @"(?<![\d.,])" + n + @"(?![\d.,]*\d|%)") || n < Words.Length && Regex.IsMatch(why, @"\b" + Words[n] + @"\b", RegexOptions.IgnoreCase)
                                                             || n == 1 && Regex.IsMatch(why, @"\b(an? (single )?(enemy|lord|army|relief|party)|single|only)\b", RegexOptions.IgnoreCase);

            private static IEnumerable<double> Numbers(string text) => Regex.Matches(text ?? "", @"\d[\d,]*(\.\d+)?").Cast<Match>().Select(m => double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture));
            private static IEnumerable<double> Percents(string text) => Regex.Matches(text ?? "", @"(\d[\d,]*(\.\d+)?) ?(%|percent)").Cast<Match>().Select(m => double.Parse(m.Groups[1].Value.Replace(",", ""), CultureInfo.InvariantCulture));

            /// <summary>
            /// The numbers of the first text the second doesn't give as often: beside a hold what else is said of the siege (strengths, a storm begun now, the men left, the food) may be worded with the
            /// hold in mind, and its numbers stay.
            /// </summary>
            private static string Lost(string was, string now)
            {
                List<double> left = Numbers(now).ToList();
                return string.Join(", ", Numbers(was).Where(x => !left.Remove(x)).Select(N));
            }

            private static bool Gives(string text, double strength) => Numbers(text).Any(x => Math.Abs(x - strength) <= Math.Max(1.01, 0.01 * strength));

            /// <summary>What the reason of a hold by the guard leaves out, or gets wrong, against the realm's own weighing (empty: nothing).</summary>
            private Dictionary<string, string> Lacks(string why, World.StormCheckResult c, double camp, double hour)
            {
                var no = new Dictionary<string, string>();
                why = why ?? "";
                if (!Counts(why, c.ReliefCount)) no["how many"] = c.ReliefCount + " could be there in time";
                string Name(string id) => _parties.First(p => p.Id == id).Name;
                var by = c.Comers.OrderByDescending(x => x.Strength).ToList();
                var named = by.Where(x => why.Contains(Name(x.Id))).ToList();
                if (named.Count == 0 || !why.Contains(Name(by[0].Id))) no["the strongest"] = "the strongest is " + Name(by[0].Id) + ", " + N(by[0].Strength);
                else if (by.Except(named).Any(x => x.Strength > named.Min(y => y.Strength) + 1)) no["the strongest"] = "a weaker one is named in a stronger one's place";
                foreach (var x in named)
                {
                    int from = why.IndexOf(Name(x.Id), StringComparison.Ordinal) + Name(x.Id).Length;
                    int to = by.Where(y => y.Id != x.Id).Select(y => why.IndexOf(Name(y.Id), from, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(why.Length).Min();
                    string after = why.Substring(from, Math.Min(to - from, 120));
                    if (!(Numbers(after).Any(n => Math.Abs(n - x.At) <= 1.01) || after.Contains(Text.When(hour + x.At)) || after.Contains(Forecast.HoursText(x.At)))) no["their hours"] = Name(x.Id) + " needs " + N(x.At) + " hours, and after his name stands \"" + after + "\"";
                }
                if (!Gives(why, c.ReliefStrength)) no["their strength"] = N(c.ReliefStrength) + " together";
                double share = c.ReliefStrength / Math.Max(1, camp);
                if (!Gives(why, camp) && !Percents(why).Any(p => Math.Abs(p - 100 * share) <= 1.01 || Math.Abs(p - 100 / share) <= 1.01) && !Numbers(why).Any(x => Math.Abs(x - share) <= 0.06 && share > 1.1)) no["against the camp's"] = "the camp's is " + N(camp);
                if (c.Won) { if (!Percents(why).Any(p => Math.Abs(p - 100 * c.LeftShare) <= 1.01)) no["what comes of it"] = "they would leave " + Math.Round(100 * c.LeftShare) + "% of the camp"; }
                else if (!Regex.IsMatch(why, @"\b(turn|beat|break|los[et]|lost|defeat|repel|throw)", RegexOptions.IgnoreCase)) no["what comes of it"] = "they would turn the storm";
                foreach (PartyRow late in _parties.Where(p => p.Faction != _us && c.Comers.All(x => x.Id != p.Id))) if (why.Contains(late.Name)) no["who can't come in time"] = late.Name + " can't be there in time";
                return no;
            }

            private void Facts(string when, World.StormCheckResult c, params string[] which)
            {
                string why = _handed[_me.Id]?.HoldWhy;
                Dictionary<string, string> no = Lacks(why, c, _siege.Attackers, _hour);
                string said = " (" + (why ?? "no reason given") + ")";
                foreach (string w in which.Length > 0 ? which : new[] { "how many", "the strongest", "their hours", "their strength", "against the camp's", "what comes of it", "who can't come in time" })
                {
                    string what = w == "how many" ? "how many enemies could arrive in time" : w == "the strongest" ? "the strongest of them" : w == "their hours" ? "the hours each of those named needs" : w == "their strength" ? "their strength" : w == "against the camp's" ? "that strength against the camp's"
                        : w == "what comes of it" ? "whether they would turn the storm, or how much of the camp they would leave" : null;
                    Check(!no.ContainsKey(w), Why + ": " + when + ": the reason " + (what == null ? "names nobody who would come too late" : "gives " + what) + (no.TryGetValue(w, out string x) ? ": " + x : "") + said);
                }
            }

            private void HowMany()
            {
                // one, two, seven of them, and in each case one more who would come too late
                foreach (int n in new[] { 1, 2, 7 })
                {
                    Fresh();
                    Camped(null, ("storm_whole_realm", 2));   // a storm of 700 behind these walls lasts so long that whole realms could come, which is another matter
                    Ready(0, 700);
                    double lasts = Ahead().Hours;
                    var names = new[] { "Halbarad", "Beregond", "Imrahil", "Hirgon", "Angbor", "Duinhir", "Golasgil" };
                    var strengths = new[] { 5100d, 1700, 2600, 900, 3300, 1300, 700 };
                    // the strongest is never the first to arrive, and no two are as strong or as far as each other
                    double[] hours = n == 1 ? new[] { 11d } : Enumerable.Range(0, n).Select(i => Math.Min(lasts - 4, 42) * new[] { 0.72, 0.2, 0.86, 0.33, 0.58, 0.46, 0.08 }[i]).ToArray();
                    for (int i = 0; i < n; i++) Enemy("foe" + i, names[i], strengths[i], hours[i]);
                    Enemy("late", "Ingold", 20000, lasts + 4);
                    Hours(1);
                    World.StormCheckResult c = Ahead();
                    Check(_handed[_me.Id]?.Hold == true && c.ReliefCount == n, "besiege.guard-holds: a storm would last " + N(Math.Round(lasts)) + " hours, " + n + " could be there before its end and one more only after it: the guard holds it (" + c.ReliefCount + " by the realm's own weighing; " + Show(_handed[_me.Id]) + ")");
                    if (c.Comers.Count > 0) Facts(n + (n == 1 ? " enemy" : " enemies") + " could arrive in time, one more too late", c);
                }
                // the strongest was seen an hour ago and is out of sight now: he counts all the same
                Fresh();
                Camped(null);
                Ready();
                Enemy("near", "Beregond", 1500, 6);
                PartyRow gone = Enemy("gone", "Halbarad", 7000, 15);
                Hours(1);
                _unseen.Add(gone.Id);
                Hours(1);
                World.StormCheckResult seen = Ahead();
                Check(seen.ReliefCount == 2, "besiege.guard-holds: 7,000 fifteen hours off were in sight an hour ago and aren't now, beside 1,500 who are: both could arrive in time (" + seen.ReliefCount + ")");
                Facts("the strongest was seen an hour ago and is out of sight now", seen, "how many", "the strongest", "their hours", "their strength");
                // just within a storm's end, and just beyond it
                foreach (double sooner in new[] { 3d, -3 })
                {
                    Fresh();
                    Camped(null);
                    Ready();
                    Enemy("near", "Halbarad", 9000, 6);
                    double lasts = Ahead().Hours;
                    Enemy("edge", "Beregond", 2300, lasts - sooner);
                    Hours(1);
                    World.StormCheckResult c = Ahead();
                    int n = sooner > 0 ? 2 : 1;
                    Check(c.ReliefCount == n, "besiege.guard-holds: beside 9,000 six hours off, 2,300 could be there three hours " + (sooner > 0 ? "before" : "after") + " a storm's end: " + n + " could arrive in time (" + c.ReliefCount + ")");
                    Facts("2,300 could be there three hours " + (sooner > 0 ? "before" : "after") + " a storm's end, beside 9,000 who are close", c, "how many", "their strength", "who can't come in time");
                }
            }

            private void WhatComesOfIt()
            {
                // by what is left of us: just too little for each guard share, much too little, and nothing
                foreach (double guard in new[] { 0.25, 0.6, 0.9 })
                    foreach (double part in new[] { 1.05, 1.4 })
                    {
                        Fresh();
                        var set = guard == 0.25 ? S() : S(("storm_guard", guard));
                        Camped(null, set);
                        Ready();
                        PartyRow foe = Enemy("one", "Halbarad", 1000, 7);
                        Is(foe, Turns(foe, guard) * part);
                        Hours(1);
                        World.StormCheckResult c = Ahead();
                        Facts(With(set) + ", " + N(Math.Round(foe.Strength)) + " who could join a storm after seven hours " + (c.Won ? "would leave us " + Math.Round(100 * c.LeftShare) + "% of our men" : "would turn it"), c, "their strength", "against the camp's", "what comes of it");
                    }
                // held for its two hours, though this hour's weighing finds the storm clear
                Fresh();
                Camped(null);
                Ready();
                PartyRow weaker = Enemy("one", "Halbarad", 1000, 8);
                double turns = Turns(weaker, 0.25);
                Is(weaker, 3 * turns);
                Hours(1);
                World.StormCheckResult then = Ahead();
                bool held = _handed[_me.Id].Hold;
                Is(weaker, 0.9 * turns);
                Hours(1);
                World.StormCheckResult now = Ahead();
                string why = _handed[_me.Id].HoldWhy ?? "";
                Check(held && now.Clear(0.25) && _handed[_me.Id].Hold, "besiege.guard-holds: an hour after it took hold the enemy is too weak to turn the storm, and the hold stands for its two hours (" + Show(_handed[_me.Id]) + ")");
                Line t = Read(_s);
                Owes("the guard's hold stands for its two hours, though the enemy is too weak by now", t, _handed[_me.Id], Guard);
                Undecided("the guard's hold stands for its two hours, though the enemy is too weak by now", t);
                Check(why.Contains("Halbarad") && (Gives(why, then.ReliefStrength) || Gives(why, now.ReliefStrength)) && Counts(why, 1), Why + ": in that hour the reason still names the enemy, how many and how strong, by the weighing that took hold or by this hour's (" + N(then.ReliefStrength) + " then, " + N(now.ReliefStrength) + " now; " + why + ")");
            }

            private void Limits()
            {
                foreach (double guard in new[] { 0.25, 0.6 })
                    foreach (double part in new[] { 0.95, 1.05 })
                    {
                        Fresh();
                        var set = guard == 0.25 ? S() : S(("storm_guard", guard));
                        Camped(null, set);
                        Ready();
                        PartyRow foe = Enemy("one", "Halbarad", 1000, 6);
                        Is(foe, Turns(foe, guard) * part);
                        Hours(1);
                        World.StormCheckResult c = Ahead();
                        string when = With(set) + ", an enemy six hours off would leave us " + (c.Won ? Math.Round(100 * c.LeftShare, 1) + "%" : "nothing") + " of our men";
                        if (part > 1) Check(SaysHeld(Read(_s).Front), Said + ": " + when + ", just too little: the line says that the storm is held (" + Shown(Read(_s)) + ")");
                        else ReadsAsBefore(Said, when + ", just enough", _s, _handed[_me.Id]);
                    }
                foreach (double sooner in new[] { 3d, -3 })
                {
                    Fresh();
                    Camped(null);
                    Ready();
                    Enemy("one", "Halbarad", 6000, Ahead().Hours - sooner);
                    Hours(1);
                    string when = "6,000 could be there three hours " + (sooner > 0 ? "before" : "after") + " a storm's end";
                    if (sooner > 0) Check(SaysHeld(Read(_s).Front), Said + ": " + when + ": the line says that the storm is held (" + Shown(Read(_s)) + ")");
                    else ReadsAsBefore(Said, when, _s, _handed[_me.Id]);
                }
            }

            // ---------- the question about whole realms ----------

            /// <summary>Does it name the answer that would end the question, storm_whole_realm with that number?</summary>
            private static bool Answer(string text, int number) => Regex.IsMatch(text ?? "", @"storm_whole_realm\W*(to |=|at )?" + number + @"\b") || Regex.IsMatch(text ?? "", @"storm_whole_realm[^.;]*\b(or|to|and) " + number + @"\b");

            private void WholeRealms()
            {
                foreach (var (whole, realm, sooner, holds) in new[]
                {
                    (0, "player_k", 2d, true), (0, "player_k", -2, false), (0, "rohan", 2, true), (0, "rohan", -2, false), (1, "player_k", 2, false), (1, "rohan", 2, true), (2, "player_k", 2, false), (2, "rohan", 2, false)
                })
                {
                    Fresh();
                    var set = whole == 0 ? S() : S(("storm_whole_realm", whole));
                    Camped(null, set);
                    Ready();
                    Realm(realm, sooner);
                    Hours(1);
                    StormRule r = _handed[_me.Id];
                    Line t = Read(_s);
                    string who = realm == "rohan" ? "Rohan, at war with us and not with them," : "Dale's own realm", when = With(set) + ", every lord of " + who + " could be there two hours " + (sooner > 0 ? "before" : "after") + " a storm's end";
                    if (!holds) { ReadsAsBefore(Said, when, _s, r); continue; }
                    Check(r != null && r.Hold, "besiege.asks-first: " + when + ": the camp holds the storm, so that what follows means something (" + Show(r) + ")");
                    Owes(when, t, r, Whole, Guard);
                    Undecided(when, t);
                    Check(Has(r?.HoldWhy, realm == "rohan" ? "Rohan" : "Kingdom of Arnor and Gondor"), Said + ": " + when + ": the reason names the realm (" + (r?.HoldWhy ?? "no reason") + ")");
                    Check(Answer(t.Front, realm == "rohan" ? 2 : 1) && (realm != "rohan" || !Answer(t.Front, 1)), Said + ": " + when + ": what would end it is my agent's answer, storm_whole_realm " + (realm == "rohan" ? "2, and no lower one" : "1") + " (" + (Ends(r) ?? "not said") + "; " + Shown(t) + ")");
                    Check(!Regex.IsMatch(t.All, @"storm guard holds|(held|kept|stopped) by the storm guard", RegexOptions.IgnoreCase), Said + ": " + when + ": the line doesn't lay it to the storm guard (" + Shown(t) + ")");
                }
            }

            // ---------- after a load ----------

            /// <summary>The game is closed and the save loaded: a new session, in which the order takes up where it was.</summary>
            private bool Reload(params int[] ids)
            {
                List<JObject> saved = ids.Select(id => JObject.Parse(Runner.Export(id).ToString())).ToList();
                foreach (int id in ids) Runner.Ended(id, "test: the game was closed");
                Seat();
                _handed.Clear();
                return saved.All(j => Runner.Resume(j, null) == null);
            }

            private void ALoad()
            {
                foreach (int storm in new[] { 3, 1, 0, 2 })
                {
                    Fresh();
                    int id = Camped(null, ("storm", storm));
                    Ready();
                    Hours(1);
                    StormRule was = _handed[_me.Id];
                    bool on = Reload(id);
                    Snapshot s = Picture();
                    Line t = Read(s);
                    StormRule r = _handed.TryGetValue(_me.Id, out StormRule x) ? x : null;
                    string when = "a save is loaded, with storm " + storm + ", and no hour has passed yet";
                    Check(on && was?.Hold != true && r != null && r.Hold, "besiege.after-a-load: " + when + ": the storm is held (" + (on ? "" : "not carried on; ") + Show(r) + ")");
                    Check(Same(r, Given(_me.Id, s)), "contract: " + when + ": StormRuleGiven gives back the rule the game was handed (" + Show(r) + "; given back: " + Show(Given(_me.Id, s)) + ")");
                    Owes(when, t, r, Load);
                    Undecided(when, t);
                    Check(Regex.IsMatch(Ends(r) ?? "", @"hour|look|weigh", RegexOptions.IgnoreCase), Said + ": " + when + ": it ends once the order has looked at the siege, within the hour (" + (Ends(r) ?? "not said") + ")");
                    Hours(1);
                    ReadsAsBefore("besiege.after-a-load", "the order has looked at the siege once after the load, with storm " + storm + ", and nothing else holds the storm", _s, _handed[_me.Id]);
                }
                // the guard had it at the save
                Fresh();
                int run = Camped(null);
                Ready();
                Enemy("one", "Halbarad", 9000, 6);
                Hours(2);
                Reload(run);
                Owes("a save is loaded in which the guard held the storm, and no hour has passed yet", Read(Picture()), _handed.TryGetValue(_me.Id, out StormRule y) ? y : null, Load);
                Hours(1);
                Owes("an hour after that load the guard holds it again by its own weighing", Read(_s), _handed[_me.Id], Guard);
                Facts("an hour after that load", Ahead(), "how many", "the strongest", "their hours", "their strength");
            }

            // ---------- two at once ----------

            private void TwoAtOnce()
            {
                foreach (string realm in new[] { "player_k", "rohan", "both" })
                {
                    Fresh();
                    int id = Camped(null);
                    Ready();
                    if (realm != "rohan") Realm("player_k", 2);
                    if (realm != "player_k") Realm("rohan", 2);
                    Enemy("one", "Halbarad", 9000, 6);
                    Hours(2);
                    StormRule r = _handed[_me.Id];
                    Line t = Read(_s);
                    string which = realm == "both" ? "Dale's realm and Rohan" : realm == "rohan" ? "Rohan" : "Dale's realm", when = "the guard holds the storm, and so does the question about the lords of " + which;
                    Owes(when, t, r, Guard);
                    Undecided(when, t);
                    Check(Guard.IsMatch(By(r) ?? "") && Whole.IsMatch(By(r) ?? ""), Said + ": " + when + ": both are named as what holds it (" + (By(r) ?? "nothing named") + ")");
                    Check(Has(r.HoldWhy, "Halbarad") && (realm == "rohan" || Has(r.HoldWhy, "Kingdom of Arnor and Gondor")) && (realm == "player_k" || Has(r.HoldWhy, "Rohan")), Said + ": " + when + ": the reason is that of both (" + r.HoldWhy + ")");
                    int answer = realm == "player_k" ? 1 : 2;
                    Check(Answer(t.Front, answer) && Regex.Split(Ends(r) ?? "", @"[;,.]\s").Any(x => !x.Contains("storm_whole_realm") && Regex.IsMatch(x, @"guard|enem|relief|arriv|reach|weigh|clear|gone", RegexOptions.IgnoreCase)), Said + ": " + when + ": what would end it is said of both, for the question storm_whole_realm " + answer + " (" + (Ends(r) ?? "not said") + ")");
                    Facts(when, Ahead(), "how many", "the strongest", "their hours", "their strength", "what comes of it");
                    // one of the two goes, the other stays
                    Adjust(id, "storm_whole_realm", 2);
                    r = _handed[_me.Id];
                    Owes("then the question is answered with storm_whole_realm 2, and the guard goes on", Read(_s), r, Guard, new Regex("realm", RegexOptions.IgnoreCase));
                    Check(!Answer(Read(_s).Front, answer), Said + ": the question about " + which + " is answered: it is no longer said to hold the storm (" + Shown(Read(_s)) + ")");
                    Adjust(id, "storm_whole_realm", 0);
                    Adjust(id, "storm_guard", 0);
                    Hours(1);
                    r = _handed[_me.Id];
                    Owes("then the guard is switched off, and the question about " + which + " goes on", Read(_s), r, Whole, Guard);
                    Check(!Has(r.HoldWhy, "Halbarad"), Said + ": the guard is off: the reason no longer speaks of the enemies it counted (" + r.HoldWhy + ")");
                }
                // both questions at once, without the guard
                foreach (int whole in new[] { 0, 1 })
                {
                    Fresh();
                    Camped(null, S(("storm_whole_realm", whole)));
                    Ready();
                    Realm("player_k", 2);
                    Realm("rohan", 2);
                    Hours(1);
                    StormRule r = _handed[_me.Id];
                    string when = "with storm_whole_realm " + whole + " the lords of Dale's realm and those of Rohan could all be there";
                    Owes(when, Read(_s), r, Whole, Guard);
                    Check(Has(r.HoldWhy, "Rohan") && (whole == 1 || Has(r.HoldWhy, "Kingdom of Arnor and Gondor")) && Answer(Read(_s).Front, 2) && !Answer(Read(_s).Front, 1), Said + ": " + when + ": the reason names " + (whole == 0 ? "both realms" : "Rohan") + ", and only storm_whole_realm 2 would end it (" + r.HoldWhy + "; ends: " + (Ends(r) ?? "not said") + ")");
                }
            }

            // ---------- the hour at which the order's own rule would be met ----------

            /// <summary>The words around the hold's own three parts.</summary>
            private static string Rest(Line t, StormRule r) => Without(t.Front, r.HoldWhy, Ends(r), By(r));

            private void OwnHour()
            {
                foreach (string holder in new[] { "the guard", "the question about Dale's realm", "a load" })
                {
                    // storm 1 with one engine, and the ram takes ten hours: the rule is met then
                    Fresh();
                    int id = Camped(null, ("storm", 1), ("storm_engines", 1));
                    Ready(1.8);
                    _siege.Rates["ram"] = 0.1f;
                    if (holder == "the guard") Enemy("one", "Halbarad", 9000, 6);
                    if (holder.StartsWith("the question")) Realm("player_k", 2);
                    Hours(1);
                    if (holder == "a load") Reload(id);
                    Snapshot s = Picture();
                    StormRule r = _handed[_me.Id];
                    Line t = Read(s);
                    double met = Forecast.Siege(_siege, _hour, Plain(r)).RuleStormAt;
                    bool said = Regex.Split(t.Front, @"(?<=\.)\s+").Any(x => (x.Contains(Text.When(met)) || x.Contains(Forecast.HoursText(met - _hour))) && Regex.IsMatch(x, @"\brule|\border\b|\bsetting", RegexOptions.IgnoreCase));
                    string when = "with storm 1 and storm_engines 1 the first engine stands in " + N(Math.Round(met - _hour, 1)) + " hours, and " + holder + " holds the storm";
                    Check(r.Hold && met > _hour + 5 && said, Said + ": " + when + ": the line says when the order's own rule would be met, " + Text.When(met) + ", and that it is the rule's (" + Shown(t) + ")");
                    Check(!Storms.IsMatch(t.All) && SaysHeld(t.Front), Said + ": " + when + ": but not as the hour of the storm (" + Shown(t) + ")");
                    Undecided(when, t);
                    Forecast.SiegeClock c = Forecast.Siege(_siege, _hour, r);
                    Check(Same(HeldOf(c), r), "contract: " + when + ": clock.Held is that rule (" + Show(HeldOf(c)) + ")");
                    Check(SameHour(c.RuleStormAt, met), "contract: " + when + ": clock.RuleStormAt stays the hour the rule would be met (" + N(c.RuleStormAt - _hour) + " hours)");
                }
                // met already
                Fresh();
                Camped(null);
                Ready();
                Enemy("one", "Halbarad", 9000, 6);
                Hours(1);
                StormRule now = _handed[_me.Id];
                Line line = Read(_s);
                Check(Regex.IsMatch(Rest(line, now), @"\b(now|already|met|at once)\b", RegexOptions.IgnoreCase) && Regex.IsMatch(Rest(line, now), @"\brule|\border\b|\bsetting", RegexOptions.IgnoreCase), Said + ": the walls are down and the guard holds the storm: the line says that the order's own rule is met now (" + Shown(line) + ")");
                // not to be met in ten days
                Fresh();
                Camped(null, ("storm", 1), ("storm_engines", 7));
                Ready();
                Enemy("one", "Halbarad", 9000, 6);
                Hours(1);
                now = _handed[_me.Id];
                line = Read(_s);
                Check(SaysHeld(line.Front) && !line.All.Contains("NaN") && Regex.IsMatch(Rest(line, now), @"\b(10|ten) days\b|\bnot\b|\bnever\b", RegexOptions.IgnoreCase), Said + ": the order wants seven engines and the camp builds none: the storm is held, and the line says that the rule wouldn't be met within 10 days either (" + Shown(line) + ")");
                Owes("the order wants seven engines and the camp builds none, and the guard holds the storm", line, now, Guard);
                // a bar for the relief that was met: the rule is to storm as soon as the camp may
                Fresh();
                Camped(null, ("storm", 2), ("storm_on_relief", 0.2));
                Ready(1.9);
                PartyRow foe = Enemy("one", "Halbarad", 9000, 9);
                foe.Doing = "DefendSettlement";
                foe.TargetSettlement = Dale;
                Hours(2);
                now = _handed[_me.Id];
                line = Read(_s);
                Check(now.Now && now.Hold, "besiege.storms-at-bar: with storm 2 the relief has reached the bar for storming, and the guard holds the storm (" + Show(now) + ")");
                Owes("the relief has reached the bar for storming, and the guard holds the storm", line, now, Guard);
            }

            // ---------- hunger ----------

            private void Hunger()
            {
                foreach (string holder in new[] { "the guard", "the question about Dale's realm", "a load", "nothing" })
                    foreach (double days in new[] { 0, 0.1, 2.5, 30 })
                    {
                        Fresh();
                        int id = Camped(null, ("storm", 1), ("storm_engines", 1));
                        Ready(1.8);
                        _siege.Rates["ram"] = 0.1f;
                        _siege.Food = (float)(20 * days);
                        _siege.FoodChange = -20;
                        if (holder == "the guard") Enemy("one", "Halbarad", 9000, 6);
                        if (holder.StartsWith("the question")) Realm("player_k", 2);
                        Hours(1);
                        if (holder == "a load") Reload(id);
                        Snapshot s = Picture();
                        Line t = Read(s);
                        double empty = Forecast.Siege(_siege, _hour, null).FoodOutAt;
                        string when = "Dale's food lasts " + N(Math.Round(empty - _hour, 1)) + " hours and " + holder + " holds the storm";
                        if (holder == "nothing") { ReadsAsBefore("contract", when, s, _handed[_me.Id]); continue; }
                        Check(_handed[_me.Id].Hold && SameHour(t.DecidedAt, empty) && Regex.IsMatch(t.Item.Why ?? "", @"\bfood\b|\bhunger\b|\bstarv", RegexOptions.IgnoreCase), Said + ": " + when + ": the siege is decided by hunger, at its hour (in " + N(t.DecidedAt - _hour) + " hours, " + (t.Item?.Why ?? "nothing") + ")");
                        string tail = AsBefore(s, _handed[_me.Id]).Clock;
                        tail = tail.Substring(tail.IndexOf(" (besiegers ", StringComparison.Ordinal));
                        string rest = t.Clock.Substring(Math.Max(0, t.Clock.IndexOf(" (besiegers ", StringComparison.Ordinal))), lost = Lost(tail, rest);
                        Check(lost.Length == 0, "contract: " + when + ": what the line says after the hold, the strengths, a storm begun now, the men left and the food, has the numbers of before (" + (lost.Length == 0 ? "" : "missing: " + lost + "; ") + rest + ")");
                    }
            }

            // ---------- not held: as before ----------

            /// <summary>The hours of twelve made-up sieges whose storm nothing holds, by the version before this unit: storm by the rule, the game's likeliest hour, its first, hunger, the walls down (n: none).</summary>
            private static readonly string[] Before =
            {
                "n n n 0.0 120.5", "9.0 9.0 9.0 114.1 90.3", "0.0 0.0 0.0 422.0 82.0", "n n n 0.0 51.4", "7.4 7.4 7.4 0.0 45.9", "6.1 6.1 6.1 n 0.0",
                "0.0 0.0 0.0 n 48.2", "4.2 4.2 4.2 487.4 0.0", "n 23.9 13.5 0.0 55.8", "n n n 216.5 0.0", "0.0 0.0 0.0 824.0 58.4", "9.5 9.5 9.5 393.6 0.0"
            };

            private static SiegeRow ByChance(Random rnd, double hour)
            {
                double Of(double a, double b) => a + rnd.NextDouble() * (b - a);
                bool down = rnd.Next(3) == 0;
                var g = new SiegeRow
                {
                    Settlement = Dale, Besieger = "p_me", BesiegerFaction = "orcs", StartHours = hour - rnd.Next(150), Prep = rnd.Next(2) == 0 ? 1 : (float)Of(0, 0.99), PrepRate = (float)Of(0.01, 0.3), WallLevel = 1 + rnd.Next(3), Advantage = (float)Of(0.8, 3), Defenders = rnd.Next(20, 900),
                    AttackerMorale = 70, Attackers = rnd.Next(300, 4000), WallsDown = down, WallShare = down ? 0 : 1, WallSectionHp = 15000, FoodChange = rnd.Next(3) == 0 ? 0 : -rnd.Next(5, 60), Food = rnd.Next(4) == 0 ? 0 : rnd.Next(400),
                    Strategy = new[] { "siege_strategy_prepare_assault", "siege_strategy_breach_walls", "siege_strategy_wear_out_defenders", null }[rnd.Next(4)], Drill = new[] { null, "drill", "rams", "game", "off" }[rnd.Next(5)]
                };
                g.DefenderMen = (int)g.Defenders;
                g.AttackerMen = (int)g.Attackers;
                g.WallSections = down ? new List<float> { 0, 0 } : new List<float> { (float)Of(0.1, 1), 1 };
                foreach (string e in new[] { "ram", "siege_tower_level1", "ballista", "onager", "trebuchet", "fire_onager" }) g.Rates[e] = (float)Of(0.03, 0.3);
                if (rnd.Next(2) == 0) g.Engines.Add(new EngineRow { Type = "ram", Progress = 1, Hitpoints = 1000, Slot = 0 });
                if (rnd.Next(3) == 0) { g.Cohesion = rnd.Next(100); g.CohesionPerDay = -5; }
                if (rnd.Next(4) == 0) { g.LordsFood = 50; g.LordsEat = 5; }
                return g;
            }

            private static StormRule RuleByChance(Random rnd) => new StormRule { Mode = rnd.Next(4), Engines = rnd.Next(4), Ratio = rnd.Next(3) == 0 ? rnd.Next(1, 6) : 0, Now = rnd.Next(5) == 0 };

            private void NotHeld()
            {
                foreach (var set in new[]
                {
                    S(), S(("storm", 0)), S(("storm", 1)), S(("storm", 1), ("storm_engines", 3)), S(("storm", 1), ("storm_ratio", 5)), S(("storm", 2)), S(("storm_guard", 0)), S(("storm", 2), ("storm_on_relief", 0.2), ("storm_guard", 0), ("storm_whole_realm", 2)),
                    S(("storm", 0), ("storm_guard", 0), ("storm_whole_realm", 2))
                })
                {
                    bool off = set.Any(x => x.Item1 == "storm_guard");
                    Fresh();
                    Camped(null, set);
                    Ready();
                    Builds();
                    if (off || set.Any(x => x.Item2 == 2))
                    {
                        // whatever could come: nothing holds a storm the order lets go, or wants from nobody
                        PartyRow foe = Enemy("one", "Halbarad", 9000, 6);
                        if (set.Any(x => x.Item1 == "storm_on_relief")) { foe.Doing = "DefendSettlement"; foe.TargetSettlement = Dale; }
                    }
                    Hours(2);
                    StormRule r = _handed[_me.Id];
                    string when = With(set) + (off ? ", and 9,000 of the enemy six hours off" : "");
                    Check(r?.Hold != true, "besiege.guard-share: " + when + ": nothing holds the storm (" + Show(r) + ")");
                    ReadsAsBefore("contract", when + ", nothing holds the storm", _s, r);
                }
                // the hours themselves, against those of the version before
                for (int i = 0; i < Before.Length; i++)
                {
                    var rnd = new Random(700 + i);
                    double hour = 500000 + 24 * i;
                    SiegeRow g = ByChance(rnd, hour);
                    StormRule r = RuleByChance(rnd);
                    Forecast.SiegeClock c = Forecast.Siege(g, hour, r);
                    string found = string.Join(" ", new[] { c.RuleStormAt, c.MedianAt, c.FirstChanceAt, c.FoodOutAt, c.WallsDownAt }.Select(h => double.IsNaN(h) ? "n" : (h - hour).ToString("0.0", CultureInfo.InvariantCulture)));
                    Check(found == Before[i], "contract: the hours of made-up siege " + (i + 1) + " with storm " + r.Mode + (r.Now ? ", at once" : "") + ", which nothing holds, are those of the version before (" + Before[i] + "; found " + found + ")");
                }
            }

            // ---------- between two reports ----------

            private void Between()
            {
                Fresh();
                Camped(null);
                Ready();
                Hours(1);
                bool free = !SaysHeld(Read(_s).Front) && !double.IsNaN(Read(_s).DecidedAt);
                PartyRow foe = Enemy("one", "Halbarad", 9000, 6);
                Hours(1);
                Line then = Read(_s);
                Check(free && _handed[_me.Id].Hold && SaysHeld(then.Front) && Has(then.Front, _handed[_me.Id].HoldWhy) && double.IsNaN(then.DecidedAt), Said + ": the storm was free in the last report, and in the hour the guard takes hold the next one says that it is held (" + (free ? "" : "not free at first; ") + Shown(then) + ")");
                _parties.Remove(foe);
                Brain.Get(_us).LastSeen.Clear();
                Hours(1);
                Check(_handed[_me.Id].Hold == SaysHeld(Read(_s).Front), Said + ": an hour after the enemy is gone the line says what the game goes by, " + (_handed[_me.Id].Hold ? "held still" : "free") + " (" + Shown(Read(_s)) + ")");
                Hours(3);
                Check(!_handed[_me.Id].Hold, "besiege.guard-clears: the enemy is gone, and the guard lets go after its two hours (" + Show(_handed[_me.Id]) + ")");
                ReadsAsBefore(Said, "the hold has ended since the last report", _s, _handed[_me.Id]);
                // the reason goes with the hour
                Fresh();
                Camped(null);
                Ready();
                foe = Enemy("one", "Halbarad", 9000, 14);
                Hours(1);
                string first = _handed[_me.Id].HoldWhy;
                Off(foe, 4);
                Enemy("two", "Imrahil", 12000, 9);
                Hours(1);
                Facts("an hour later the enemy is ten hours closer and a stronger one has come", Ahead());
                Check(first != _handed[_me.Id].HoldWhy && Has(Read(_s).Front, _handed[_me.Id].HoldWhy), Said + ": and the line gives this hour's reason, not the last report's (" + Shown(Read(_s)) + ")");
                // from one holder to the other
                Fresh();
                Camped(null);
                Ready();
                foe = Enemy("one", "Halbarad", 9000, 6);
                Hours(1);
                Realm("player_k", 2);
                _parties.Remove(foe);
                Brain.Get(_us).LastSeen.Clear();
                Hours(4);
                Owes("the guard has let go, and meanwhile the question about Dale's realm holds the storm", Read(_s), _handed[_me.Id], Whole, Guard);
                // no order any more
                Fresh();
                int id = Camped(null);
                Ready();
                Enemy("one", "Halbarad", 9000, 6);
                Hours(1);
                Runner.Ended(id, "test: another order");
                Snapshot s = Picture();
                Check(Given(_me.Id, s) == null, "contract: his siege order has ended while the guard held the storm: no rule is given back (" + Show(Given(_me.Id, s)) + ")");
                ReadsAsBefore(Said, "the siege order has ended, and the game's commander decides", s, null);
            }

            private void NewNumbers()
            {
                foreach (var (from, name, value, holds) in new[]
                {
                    (S(), "storm_guard", 0d, false), (S(("storm_guard", 0)), "storm_guard", 0.25, true), (S(), "storm", 2, false), (S(("storm", 2)), "storm", 3, true), (S(), "storm", 1, true), (S(), "storm", 0, true)
                })
                    foreach (bool again in new[] { false, true })
                    {
                        Fresh();
                        int id = Camped(null, from);
                        Ready();
                        Enemy("one", "Halbarad", 9000, 6);
                        Hours(2);
                        bool before = SaysHeld(Read(_s).Front);
                        if (again) Runner.GivenAgain(id, Order(_me, from.Where(x => x.Item1 != name).Concat(S((name, value))).ToArray()));
                        else Adjust(id, name, value);
                        // the same hour's picture, before any other hour
                        StormRule r = _handed[_me.Id];
                        Line t = Read(_s);
                        string when = With(from) + ", then " + name + " " + N(value) + (again ? " by the order given again" : " by adjust") + ", in the same hour";
                        Check(Same(r, Given(_me.Id, _s)), "contract: " + when + ": StormRuleGiven gives back the new rule the game was handed (" + Show(r) + "; given back: " + Show(Given(_me.Id, _s)) + ")");
                        Check(before == (from.Length == 0) && (r?.Hold == true) == holds && SaysHeld(t.Front) == holds, Said + ": " + when + ": " + (holds ? "the storm is held" : "nothing holds the storm") + ", and the line says so at once (" + (before == (from.Length == 0) ? "" : "wrong before; ") + Show(r) + "; " + Shown(t) + ")");
                        if (!holds) ReadsAsBefore(Said, when, _s, r); else { Owes(when, t, r, Guard); Undecided(when, t); }
                    }
                // the agent answers the question
                foreach (string realm in new[] { "player_k", "rohan" })
                {
                    Fresh();
                    int id = Camped(null);
                    Ready();
                    Realm(realm, 2);
                    Hours(1);
                    Adjust(id, "storm_whole_realm", 1);
                    string when = "my agent answers the question about " + (realm == "rohan" ? "Rohan" : "Dale's realm") + " with storm_whole_realm 1";
                    if (realm == "rohan") Owes(when + ", which is no answer to it", Read(_s), _handed[_me.Id], Whole, Guard);
                    else ReadsAsBefore(Said, when, _s, _handed[_me.Id]);
                    Adjust(id, "storm_whole_realm", 2);
                    ReadsAsBefore(Said, when + " and then 2", _s, _handed[_me.Id]);
                }
            }

            // ---------- whose rule counts ----------

            private void WhoseRule()
            {
                var quiet = S(("storm_guard", 0), ("storm_whole_realm", 2));
                foreach (bool leaders in new[] { true, false })
                {
                    Fresh();
                    PartyRow shagrat = Ours("shagrat", "Shagrat", 3000, 396);
                    int his = Give(shagrat, leaders ? S(("storm", 1)) : quiet.Concat(S(("storm", 1))).ToArray()), mine = Give(_me, leaders ? quiet : S());
                    for (int i = 0; i < 4 && !(Besieges(his) && Besieges(mine)); i++) Hours(1);
                    Camp(shagrat, _me);
                    Ready(0, 1200);
                    Enemy("one", "Halbarad", 30000, 6);
                    Hours(2);
                    StormRule lead = _handed[shagrat.Id], other = _handed[_me.Id];
                    Check(lead?.Hold == leaders && other?.Hold == !leaders, "besiege.leader-decides: two of our lords have siege orders there, Shagrat leads, and only " + (leaders ? "his" : "the other's") + " order would hold the storm, so that what follows means something (his: " + Show(lead) + "; the other's: " + Show(other) + ")");
                    if (leaders) { Owes("the camp's leader's order holds the storm, the other lord's wouldn't", Read(_s), lead, Guard); Undecided("the camp's leader's order holds the storm, the other lord's wouldn't", Read(_s)); }
                    else ReadsAsBefore("besiege.leader-decides", "only the other lord's order would hold the storm, not the camp's leader's", _s, lead);
                    // the lead passes to the other
                    Leaves(shagrat);
                    _siege.Besieger = _me.Id;
                    Hours(2);
                    if (leaders) ReadsAsBefore("besiege.leader-decides", "Shagrat, whose order held the storm, has left, and the other leads, whose order holds nothing", _s, _handed[_me.Id]);
                    else Owes("Shagrat has left, and the other leads now, whose order holds the storm", Read(_s), _handed[_me.Id], Guard);
                }
                // the leader has no order at all
                Fresh();
                PartyRow boss = Ours("shagrat", "Shagrat", 3000, 397);
                Camp(boss);
                Look();
                int run = Give(_me);
                for (int i = 0; i < 4 && !Besieges(run); i++) Hours(1);
                Joins(_me);
                Ready(0, 1200);
                Enemy("one", "Halbarad", 30000, 6);
                Hours(2);
                Check(_handed[_me.Id]?.Hold == true, "besiege.leader-decides: Shagrat leads and has no order, and the other's would hold the storm, so that what follows means something (" + Show(_handed[_me.Id]) + ")");
                ReadsAsBefore("besiege.leader-decides", "the camp's leader has no siege order, so the game's commander decides", _s, null);
                // a camp an ally leads, a lord of ours in it with an order that would hold the storm
                Fresh();
                PartyRow khamul = Lord("khamul", "Khamul", "dg", 3000, 397, DaleY);
                _parties.Add(khamul);
                run = Give(_me);
                for (int i = 0; i < 4 && !Besieges(run); i++) Hours(1);
                Camp(khamul, _me);
                Ready(0, 1200);
                Enemy("one", "Halbarad", 30000, 6);
                Hours(2);
                _handed.TryGetValue(_me.Id, out StormRule inIt);
                Check(inIt?.Hold == true, "besiege.leader-decides: Dol Guldur leads the camp, and the order of our lord in it would hold a storm, so that what follows means something (" + Show(inIt) + ")");
                foreach (bool eyes in new[] { false, true })
                {
                    // with eyes inside the walls our realm reads the whole clock of that siege, and still nothing of our lord's rule
                    Snapshot s = Picture();
                    if (eyes) s.InspectedByWatched.Add(Dale);
                    Line t = Read(s);
                    string when = "Dol Guldur leads the camp, a lord of ours with a siege order is in it, and our realm " + (eyes ? "can" : "can't") + " see into Dale";
                    Check(t.All.Length > 0 && !SaysHeld(t.Front) && !Has(t.All, inIt?.HoldWhy) && !t.All.Contains("storm rule"), "contract: " + when + ": of that camp our agent learns neither that a storm is held nor by what rule it goes (" + Shown(t) + ")");
                    ReadsAsBefore("contract", when, s, null);
                }
            }

            // ---------- other realms ----------

            /// <summary>Everything an agent of that hour's realm reads: each text by its name.</summary>
            private Dictionary<string, string> Texts(Snapshot s, params string[] about)
            {
                Brain.Memory m = Brain.Get(s.Watched);
                World w = Runner.WorldFor(s);
                View v = Views.Build(s, s.Watched, s.WatchedSees, s.HostileToWatched, m);
                var news = about.DefaultIfEmpty("tool").Select(k => new Trigger { Hours = s.Hours, Kind = k, Place = Dale, Party = s.Sieges.Count > 0 ? s.Sieges[0].Besieger : null, Text = "News of the siege of Dale [" + Dale + "]." }).ToList();
                var x = new ReportExtras { Since = "- nothing new.", InForce = Runner.InForce(w), Facts = BannerlordAgents.Facts.ForPoke(w, news), Lookups = true };
                List<Views.Area> areas = Views.Areas(v);
                Theatre t = Theatre.Build(v, news, Theatre.ByLine(v), Theatre.ByLine(v));
                Dictionary<string, string> pages = BannerlordAgents.Facts.Lookups(w, m.LastSeen, m.Trails);
                foreach (KeyValuePair<string, string> kv in BannerlordAgents.Facts.EnemyHoldings(w, v)) pages[kv.Key] = kv.Value;
                pages.Remove("README");
                return new Dictionary<string, string>
                {
                    ["the report"] = Views.Report(v, news, x), ["the news report"] = Views.NewsReport(v, news, x, t, areas), ["the question book"] = Json.Line(Views.Book(v, x, 7, areas, pages)), ["the book's words"] = Views.BookText(v, x, areas, pages),
                    ["the council's briefing"] = BannerlordAgents.Facts.Council(w), ["the facts for a poke"] = x.Facts, ["the look-ups"] = string.Join("\n", pages.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + ": " + p.Value)), ["the orders in force"] = x.InForce
                };
            }

            private void AnotherRealm()
            {
                foreach (string holder in new[] { "the guard", "the question about Dale's realm", "a load" })
                {
                    Fresh();
                    int id = Camped(null, ("storm", 1), ("storm_engines", 2));
                    Ready();
                    if (holder == "the guard") Enemy("one", "Halbarad", 9000, 6);
                    if (holder.StartsWith("the question")) Realm("player_k", 2);
                    Hours(1);
                    if (holder == "a load") Reload(id);
                    StormRule r = _handed[_me.Id];
                    Check(r.Hold && SaysHeld(Read(Picture()).Front), Said + ": " + holder + " holds the storm, and our own agent reads so (" + Shown(Read(Picture())) + ")");
                    var with = new Dictionary<string, Dictionary<string, string>>();
                    // the besieged realm, which my lieutenant serves; a neutral one, looking into Dale or only at the camp; an ally
                    foreach (string who in new[] { "player_k", "rohan", "rohan with eyes in Dale", "dg" })
                    {
                        Snapshot s = Picture(who.Split(' ')[0]);
                        if (who.Contains("eyes")) s.InspectedByWatched.Add(Dale);
                        string name = who == "player_k" ? "the besieged realm, my lieutenant's," : who == "dg" ? "an ally" : who.Contains("eyes") ? "a neutral realm that can see into Dale" : "a neutral realm";
                        Line t = Read(s);
                        ReadsAsBefore("contract", holder + " holds the storm of our camp, read by " + name, s, null);
                        Check(t.All.Length > 0 && !SaysHeld(t.Front), "contract: " + holder + " holds the storm of our camp: " + name + " doesn't learn that it is held (" + Shown(t) + ")");
                        with[who] = Texts(s, "siege_started");
                        string[] ours = { r.HoldWhy, By(r), Ends(r) };
                        var leaks = with[who].Where(x => ours.Any(o => Has(x.Value, o)) || Regex.IsMatch(x.Value, @"storm rule|storm.guard|storm_whole_realm|storm is held|holds (its|the|your) storm", RegexOptions.IgnoreCase)).Select(x => x.Key).ToList();
                        Check(leaks.Count == 0, "contract: " + holder + " holds the storm of our camp: " + name + " finds nothing of the hold or the rule in anything it reads (" + (leaks.Count == 0 ? "nothing in " + with[who].Count + " texts" : "in " + string.Join(", ", leaks)) + ")");
                    }
                    // and nothing at all differs from what they would read had our lord no order
                    foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                    foreach (string who in with.Keys)
                    {
                        Snapshot s = Picture(who.Split(' ')[0]);
                        if (who.Contains("eyes")) s.InspectedByWatched.Add(Dale);
                        Dictionary<string, string> none = Texts(s, "siege_started");
                        var differ = none.Where(x => with[who][x.Key] != x.Value).Select(x => x.Key).ToList();
                        Check(differ.Count == 0, "contract: " + holder + " holds the storm of our camp: " + who + " reads word for word what it would read had our lord no order (" + (differ.Count == 0 ? "the same" : differ[0] + " differs: " + Parts(none[differ[0]], with[who][differ[0]])) + ")");
                    }
                }
                // the same hour read for another realm than the one whose picture it is (my own record of my play)
                Fresh();
                Camped(null);
                Ready();
                Enemy("one", "Halbarad", 9000, 6);
                Hours(1);
                var items = new List<ClockItem>();
                Line mine = LineOf(Views.Clocks(_s, "player_k", new Dictionary<string, Sighting>(), new HashSet<string>(), items), items);
                Check(mine.All.Length > 0 && !SaysHeld(mine.Front) && !mine.All.Contains("storm rule"), "contract: my realm's lines made from our agent's hour say nothing of the hold or the rule either (" + Shown(mine) + ")");
                items.Clear();
                Line own = LineOf(Views.Clocks(_s, "orcs", _s.WatchedSees, new HashSet<string>(), items), items);
                Check(own.All == Read(_s).All && SaysHeld(own.Front) && items.Count > 0 && double.IsNaN(own.DecidedAt), "contract: Views.Clocks(snapshot, realm, sees, allies, items) gives the line of the report, and its item no hour (" + Shown(own) + ")");
            }

            // ---------- a storm or a battle at the camp ----------

            private void AFight()
            {
                foreach (string fight in new[] { "a storm", "a storm, by Storming alone", "a storm, by its battle's name alone", "a battle outside the walls", "a sally" })
                    foreach (string holder in new[] { "the guard", "the question about Dale's realm", "a load" })
                    {
                        Fresh();
                        int id = Camped(null);
                        Ready();
                        if (holder == "the guard") Enemy("one", "Halbarad", 9000, 6);
                        if (holder.StartsWith("the question")) Realm("player_k", 2);
                        Hours(2);
                        if (holder == "a load") Reload(id);
                        StormRule r = _handed[_me.Id];
                        bool held = r.Hold && SaysHeld(Read(Picture()).Front);
                        _siege.Storming = fight == "a storm" || fight.Contains("Storming");
                        _siege.CampBattle = fight.Contains("Storming") ? null : fight.StartsWith("a storm") ? "storm" : fight == "a sally" ? "sally" : "outside";
                        // in the very hour the fight has begun, with the rule the game was handed before it
                        Snapshot s = Picture();
                        Line t = Read(s);
                        string when = fight + " is being fought at the camp, and " + holder + " held the storm before it";
                        Check(held && t.All.Length > 0 && !SaysHeld(t.Front) && !Has(t.All, r.HoldWhy) && !Has(t.All, By(r)) && !Has(t.All, Ends(r)), "contract: " + when + ": nothing is said to be held (" + (held ? "" : "not said to be held before; ") + Shown(t) + ")");
                        Check(HeldOf(Forecast.Siege(_siege, _hour, r)) == null, "contract: " + when + ": clock.Held is null, since nothing is held (" + Show(HeldOf(Forecast.Siege(_siege, _hour, r))) + ")");
                        ReadsAsBefore("contract", when, s, r);
                        if (holder == "a load") continue;
                        Hours(1);
                        Check(!SaysHeld(Read(_s).Front), "contract: " + when + ", an hour on: nothing is said to be held (" + Shown(Read(_s)) + ")");
                        _siege.Storming = false;
                        _siege.CampBattle = null;
                        Hours(1);
                        Check(SaysHeld(Read(_s).Front) == _handed[_me.Id].Hold, Said + ": the fight is over: the line goes by the hold again (" + Show(_handed[_me.Id]) + "; " + Shown(Read(_s)) + ")");
                    }
            }

            // ---------- every place our agent reads of it ----------

            private void Places(string when, Snapshot s, StormRule r, bool food)
            {
                Line t = Read(s);
                foreach (string news in new[] { "tool", "siege_started", "low_food" })
                {
                    Dictionary<string, string> texts = Texts(s, news);
                    foreach (string place in new[] { "the report", "the news report", "the book's words" })
                        Check(texts[place].Replace("\r", "").Split('\n').Any(l => l.Contains(t.Front)) && SaysHeld(t.Front) && Has(t.Front, r.HoldWhy), Said + ": " + when + ", news of the kind " + news + ": the siege's line in " + place + " says that it is held, why and what would end it");
                    string page = (JObject.Parse(texts["the question book"])["lists"]?["sieges"] as JArray)?.Select(x => (string)x["t"]).FirstOrDefault(x => x.Contains(Dale));
                    Check(page != null && Has(page, By(r)) && Has(page, r.HoldWhy) && Has(page, Ends(r)) && SaysHeld(page), Said + ": " + when + ", news of the kind " + news + ": so does the siege in the question book, from which its page is made (" + (page ?? "not in it") + ")");
                    foreach (KeyValuePair<string, string> x in texts)
                    {
                        Match m = Storms.Match(x.Value);
                        Check(!m.Success, Said + ": " + when + ", news of the kind " + news + ": nowhere in " + x.Key + " does it say that the camp storms now, or when (" + (m.Success ? "\"..." + x.Value.Substring(Math.Max(0, m.Index - 80), Math.Min(200, x.Value.Length - Math.Max(0, m.Index - 80))).Replace("\r", "").Replace("\n", " | ") + "\"" : "nowhere") + ")");
                    }
                    string clock = Regex.Match(texts["the news report"].Replace("\r", ""), @"THE CLOCK\n(.*?)\n\n", RegexOptions.Singleline).Groups[1].Value, dale = clock.Split('\n').FirstOrDefault(l => l.Contains("[" + Dale + "]")) ?? "";
                    Check(dale.Length > 0 && (food ? Regex.IsMatch(dale, @"\bfood\b|\bhunger\b|\bstarv", RegexOptions.IgnoreCase) && dale.Contains(Text.When(t.DecidedAt)) : !dale.Contains("decided by about")), Said + ": " + when + ", news of the kind " + news + ": a wake's clock has Dale decided " + (food ? "by hunger, at its hour" : "by nothing yet") + " (" + dale + ")");
                }
            }

            private void EveryPlace()
            {
                foreach (string holder in new[] { "the guard", "the question about Dale's realm", "a load" })
                    foreach (bool food in new[] { false, true })
                    {
                        Fresh();
                        int id = Camped(null);
                        Ready();
                        if (food) { _siege.Food = 60; _siege.FoodChange = -20; }
                        if (holder == "the guard") Enemy("one", "Halbarad", 9000, 6);
                        if (holder.StartsWith("the question")) Realm("player_k", 2);
                        Hours(2);
                        if (holder == "a load") Reload(id);
                        Places(holder + " holds the storm" + (food ? ", and Dale's food runs out in days" : ""), Picture(), _handed[_me.Id], food);
                    }
                // not held: the wake's clock goes by the storm as before
                Fresh();
                Camped(null, ("storm", 1), ("storm_engines", 1));
                Ready();
                _siege.Rates["ram"] = 0.1f;
                Hours(1);
                string news = Texts(_s, "tool")["the news report"];
                Check(news.Contains("decided by about " + Text.When(Read(_s).DecidedAt)) && news.Contains("a storm is likeliest by then"), "contract: nothing holds the storm: a wake's clock has Dale decided by the storm's hour as before (" + Text.When(Read(_s).DecidedAt) + ")");
            }

            // ---------- what the siege order itself says of the storm: its messages, and the answer when the guard is switched off ----------

            /// <summary>
            /// The three messages of the siege order that end with when the camp may storm (World.StormText), as they were worded before this unit; that end is written in by OldMessage. By which words
            /// each is known, whatever becomes of its end.
            /// </summary>
            private static readonly Dictionary<string, (string Mark, string Words)> Messaged = new Dictionary<string, (string, string)>
            {
                ["a relief is coming"] = ("relief is coming", "A relief is coming to {at}: {relief_count(at, relief_radius)} enemy lords and armies within {relief_radius} of it or heading for it, strength {relief_coming(at, relief_radius)} together, against your side's {max(camp_strength(at), mates_strength(at, 6))} at the siege (the lords camped there, or this siege's lords within 6 of it if more; those farther off are not counted). Nearest first: {relief_of(at, relief_radius)}. {storm_text(at)}"),
                ["the bar for storming is met"] = ("by your bar", "{me} storms {at} as soon as the camp may, by your bar: the relief that could reach the camp is {round(100 * pick(relief_hours > 0, relief_within(at, relief_hours, relief_radius) / max(1, max(camp_strength(at), mates_strength(at, 6))), fight_odds(at)))}% of your side's {max(camp_strength(at), mates_strength(at, 6))} at the siege, at least {storm_on_relief} times it (the lords camped there, or this siege's lords within 6 of it if more; those farther off are not counted). {storm_text(at)} Nearest first: {relief_of(at, relief_radius)}."),
                ["my engines still work"] = ("still work", "After {round((now - fought_at) / 24)} days of the camp's fire {enemy_engines(at)} of the human player's engines in {at} still work. The camp goes on firing at them until you change the order; under the siege drill with fire 1 it storms only once none of them works. {storm_text(at)}")
            };

            /// <summary>When the camp may storm, in the words of before this unit.</summary>
            private static string OldStormText(World w)
            {
                double h = w.PrepHours(Dale);
                return BannerlordAgents.Tools.World.CampBattleText(w.Siege(Dale), "it") ?? (h <= 0.05 ? "The camp may storm now." : "The camp's preparations are done in about " + Forecast.HoursText(h) + " (" + Text.When(w.Hours + h) + "); it cannot storm before.");
            }

            private string OldMessage(string kind, int id)
            {
                World w = Runner.WorldFor(_s);
                return Template.Fill(Messaged[kind].Words.Replace("{storm_text(at)}", OldStormText(w)), Runner.ScopeOf(id, w), v => Runner.Show(v, w));
            }

            /// <summary>The storm's clock an answer gives when the guard is switched off, in the words of before this unit.</summary>
            private static string OldClock(World w)
            {
                string fight = BannerlordAgents.Tools.World.CampBattleText(w.Siege(Dale), "Dale");
                if (fight != null) return fight;
                double prep = w.PrepHours(Dale), start = double.IsNaN(prep) ? 0 : Math.Max(0, prep);
                World.StormCheckResult c = w.StormReckon(Dale, start);
                var sb = new StringBuilder("The storm's clock at Dale: ");
                sb.Append(double.IsNaN(prep) ? "when the camp's preparations will be done is not known; counted from now, "
                          : start <= 0.05 ? "the camp may storm now; " : "the camp may storm in about " + Forecast.HoursText(start) + " (" + Text.When(w.Hours + start) + "), once its preparations are done, not before; ");
                sb.Append("a storm begun then, if nobody came, should last about " + Forecast.HoursText(c.Hours) + ", ending about " + Text.When(w.Hours + start + c.Hours) + ".");
                string realms = c.WholeRealm ? "every lord of " + c.Realm + " (its farthest castle or town " + c.Farthest + ", about " + Math.Round(c.RealmReach) + " hours off)" : null, others = BannerlordAgents.Tools.World.OthersText(c);
                if (others != null) realms = (realms != null ? realms + ", and " : "") + "every lord of " + others + ", realms whose lords would fight beside its defenders";
                if (realms != null) sb.Append(" That is long enough for " + realms + " to reach it.");
                if (c.Comers.Count == 0) return sb.Append(" No enemy lord or army in view or seen in the last three days could reach the camp before then.").ToString();
                sb.Append(" Enemy lords and armies that could reach the camp before then: ");
                sb.Append(string.Join("; ", c.Comers.OrderBy(x => x.At).Take(6).Select(x => w.Name(x.Id) + " (strength " + Text.N((int)Math.Round(x.Strength)) + ") about " + Text.When(w.Hours + x.At)
                                                                                            + " (" + (x.March != null ? BannerlordAgents.Common.MarchClock.Basis(x.March) : "far off: by the straight line at its fastest pace") + ")")));
                if (c.Comers.Count > 6) sb.Append("; and " + (c.Comers.Count - 6) + " more");
                return sb.Append(". By the worse of the two ways they may come, " + (c.Massed ? "holding back and striking together once the last of them is there (about " + Forecast.HoursText(c.MassAt) + " into the storm)" : "joining the defenders one by one as each arrives")
                                 + ", they would " + (c.Won ? "leave your besiegers about " + Math.Round(c.LeftShare * 100) + "% of their men" : "turn the storm")
                                 + "; the first to join turns the storm into a battle outside the walls, where the walls no longer count for the defenders, but while they hold back the walls stand and the storm wears your men down.").ToString();
            }

            private int _toldTo;

            /// <summary>What the siege orders told the agent since the last look at it, and whose order did.</summary>
            private List<KeyValuePair<string, string>> Told()
            {
                Files.FlushAll();
                string all = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl"));
                if (all.Length < _toldTo) _toldTo = 0;   // another load, another file
                string fresh = all.Substring(_toldTo);
                _toldTo = all.Length;
                return fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Where(j => (string)j["kind"] == "tool").Select(j => new KeyValuePair<string, string>((string)j["party"], (string)j["text"])).ToList();
            }

            /// <summary>Hours pass until that lord's order has told that; its words, and the rule the game was handed for the camp's leader in that hour and in the one before.</summary>
            private (string Text, StormRule Now, StormRule Before) Wait(string kind, string teller, string leader, int most)
            {
                Told();
                for (int i = 0; i < most; i++)
                {
                    _handed.TryGetValue(leader, out StormRule before);
                    Hours(1);
                    if (Told().Where(t => t.Key == teller && t.Value.IndexOf(Messaged[kind].Mark, StringComparison.OrdinalIgnoreCase) >= 0).Select(t => t.Value).FirstOrDefault() is string said) return (said, _handed.TryGetValue(leader, out StormRule now) ? now : null, before);
                }
                return (null, null, null);
            }

            private static readonly Regex MayStorm = new Regex(@"\bmay storm (now|in about|about|at once)\b", RegexOptions.IgnoreCase);

            /// <summary>
            /// What a message or an answer owes the agent while something holds the storm. The order weighs and tells in one go, and its rule is handed over right after, so the words may be those of this
            /// hour's rule or of the last one's; that it is held goes by this hour's, by which the report goes that the message comes with.
            /// </summary>
            private void Tells(string when, string said, params StormRule[] rules)
            {
                Match m = MayStorm.Match(said ?? "may storm now");
                if (!m.Success) m = Storms.Match(said);
                Check(!m.Success, Said + ": " + when + ": it neither says nor suggests that the camp may storm now, or when (" + (said == null ? "nothing was told" : m.Success ? "it says \"" + m.Value + "\": " + said : said) + ")");
                bool Any(Func<StormRule, string> part) => said != null && rules.Any(r => r != null && r.Hold && Has(said, part(r)));
                var no = new List<string>();
                if (!SaysHeld(Regex.Replace(said ?? "", @"\bhold(ing|s)? back\b", "", RegexOptions.IgnoreCase))) no.Add("that it is held");
                if (!Any(By)) no.Add("by what");
                if (!Any(r => r.HoldWhy)) no.Add("why");
                if (!Any(Ends)) no.Add("what would end it");
                Check(no.Count == 0, Said + ": " + when + ": it says that the storm is held, by what, why and what would end it (" + (no.Count == 0 ? "" : "missing: " + string.Join(", ", no) + "; the rule: " + Show(rules[0]) + "; ") + (said ?? "nothing was told") + ")");
            }

            private void Engines()
            {
                _siege.PlayerInside = _siege.RolledOut = true;
                _siege.Engines = Enumerable.Range(0, 4).Select(i => new EngineRow { Type = "trebuchet", Progress = 1, Hitpoints = 1000, Ranged = true, Slot = i }).ToList();
                _siege.DefEngines = Enumerable.Range(0, 2).Select(i => new EngineRow { Type = "catapult", Progress = 1, Hitpoints = 1000, Ranged = true, Slot = i }).ToList();
            }

            private static void Heads(PartyRow p) { p.Doing = "DefendSettlement"; p.TargetSettlement = Dale; }

            private void Messages()
            {
                foreach (string holder in new[] { "the guard", "the question about Dale's realm", "nothing" })
                    foreach (string moment in new[] { "", "in the first hour after a load", "before the camp is ready", "in a battle at the camp" })
                        foreach (string kind in Messaged.Keys)
                        {
                            bool guard = holder == "the guard", engines = kind.StartsWith("my engines"), bar = kind.StartsWith("the bar"), battle = moment.Contains("battle"), load = moment.Contains("load"), unready = moment.Contains("ready");
                            // engines that fight stand in a camp that is ready; the guard looks only once it nearly is; in a fight no bar is looked at
                            if (engines && (unready || battle) || guard && unready || bar && battle) continue;
                            Fresh();
                            int id = Camped(null, S(("storm_whole_realm", holder.StartsWith("the question") ? 0 : 2), ("storm_guard", guard ? 0.25 : 0), engines ? ("relief_ratio", 5) : bar ? ("storm_on_relief", 0.2) : ("relief_ratio", 0.2)));
                            Ready(unready ? 8 : 0);
                            if (engines) Engines();
                            if (holder.StartsWith("the question")) Realm("player_k", 2);
                            // the guard holds it before the message, by an enemy who isn't on his way yet; with the bar he comes only then, so that the message and the hold are of the very same hour
                            PartyRow foe = guard && !bar ? Enemy("one", "Halbarad", 9000, 7) : null;
                            Hours(3);
                            if (engines) Hours((int)Math.Round(Expr.Number(Runner.All().First(t => t.Id == id).Memory["fought_at"]) + 119 - _hour));
                            if (load) Reload(id);   // the storm is held until the order has looked at the siege once, and in that look it tells
                            if (!engines) Heads(foe ?? Enemy("one", "Halbarad", guard ? 9000 : 300, 7));
                            if (battle) _siege.CampBattle = "outside";
                            var (said, now, before) = Wait(kind, _me.Id, _me.Id, 5);
                            string when = "the message that " + kind + (moment.Length > 0 ? ", " + moment : "") + ", while " + holder + " holds the storm" + (battle && holder != "nothing" ? " otherwise" : "");
                            if (holder != "nothing" && !battle)
                            {
                                Check(now?.Hold == true, "besiege.guard-holds: " + when + ": the rule the game gets in that hour holds it, so that what follows means something (" + Show(now) + ")");
                                Tells(when, said, now, before);
                            }
                            else Check(said != null && said == OldMessage(kind, id), Said + ": " + when + ": it reads as before, word for word (" + (said == null ? "nothing was told" : Parts(OldMessage(kind, id), said)) + "; " + Show(now) + ")");
                        }
                // whose rule: the camp's leader's, whoever's order it is that tells
                foreach (bool leaders in new[] { true, false })
                {
                    var quiet = S(("storm_guard", 0), ("storm_whole_realm", 2));
                    Fresh();
                    PartyRow shagrat = Ours("shagrat", "Shagrat", 3000, 396);
                    int his = Give(shagrat, leaders ? S(("storm_whole_realm", 2)) : quiet), mine = Give(_me, (leaders ? quiet : S(("storm_whole_realm", 2))).Concat(S(("relief_ratio", 0.2))).ToArray());
                    for (int i = 0; i < 4 && !(Besieges(his) && Besieges(mine)); i++) Hours(1);
                    Camp(shagrat, _me);
                    Ready(0, 1200);
                    PartyRow foe = Enemy("one", "Halbarad", 30000, 7);
                    Hours(3);
                    Heads(foe);
                    var (said, now, before) = Wait("a relief is coming", _me.Id, shagrat.Id, 4);
                    string when = "Shagrat leads the camp and the other lord's order tells that a relief is coming; only " + (leaders ? "Shagrat's" : "the other's own") + " order would hold the storm";
                    if (leaders) Tells(when, said, now, before);
                    else Check(said != null && said == OldMessage("a relief is coming", mine), "besiege.leader-decides: " + when + ": it reads as before (" + (said == null ? "nothing was told" : Parts(OldMessage("a relief is coming", mine), said)) + ")");
                }
                // a camp an ally leads
                Fresh();
                PartyRow khamul = Lord("khamul", "Khamul", "dg", 3000, 397, DaleY);
                _parties.Add(khamul);
                int run = Give(_me, ("relief_ratio", 0.2));
                for (int i = 0; i < 4 && !Besieges(run); i++) Hours(1);
                Camp(khamul, _me);
                Ready(0, 1200);
                PartyRow far = Enemy("one", "Halbarad", 30000, 7);
                Hours(3);
                Heads(far);
                var (told, rule, _) = Wait("a relief is coming", _me.Id, _me.Id, 4);
                Check(told != null && rule?.Hold == true && told == OldMessage("a relief is coming", run), "contract: Dol Guldur leads the camp, and a lord of ours in it, whose own order would hold a storm, tells that a relief is coming: it reads as before, with nothing of a hold ("
                      + (told == null ? "nothing was told" : Parts(OldMessage("a relief is coming", run), told)) + "; his rule: " + Show(rule) + ")");
            }

            // ---------- the answer when the guard is switched off ----------

            /// <summary>The order's guard is switched off by adjust; the game's answer to it, as it stands in the realm's receipts.</summary>
            private string SwitchedOff(int id)
            {
                string file = Path.Combine(AgentChannel.For(_us).Dir, "receipts.log");
                Files.FlushAll();
                int from = ReadIf(file).Length;
                Adjust(id, "storm_guard", 0);
                Files.FlushAll();
                string all = ReadIf(file);
                return all.Length > from ? all.Substring(from).Trim() : null;
            }

            private void AnswersAsBefore(string entry, string when, string said, World w)
            {
                string old = "now has storm_guard 0. " + OldClock(w).TrimEnd('.', ' ') + ".";
                int at = said == null ? -1 : said.IndexOf("now has storm_guard 0", StringComparison.Ordinal);
                string now = at < 0 ? "" : said.Substring(at);
                Check(now.StartsWith(old, StringComparison.Ordinal), entry + ": " + when + ": the answer reads as before, word for word (" + (at < 0 ? "no such answer: " + said : now.StartsWith(old, StringComparison.Ordinal) ? "the same" : Parts(old, now)) + ")");
                Check(at >= 0 && !Regex.IsMatch(now, @"storm is held|(held|kept) by|holds (the|its|a|your) storm|storm_whole_realm", RegexOptions.IgnoreCase), entry + ": " + when + ": and it claims no hold (" + now + ")");
            }

            private void GuardOff()
            {
                foreach (string what in new[] { "the guard held it too", "the guard held nothing", "the camp's preparations take four more hours", "Rohan's lords could come too" })
                {
                    Fresh();
                    int id = Camped(null);
                    Ready(what.StartsWith("the camp") ? 4 : 0);
                    Realm("player_k", 2);
                    if (what.StartsWith("Rohan")) Realm("rohan", 2);
                    if (!what.EndsWith("nothing")) Enemy("one", "Halbarad", 9000, 6);
                    Hours(3);
                    string said = SwitchedOff(id);
                    StormRule r = _handed[_me.Id];
                    string when = "the guard is switched off while the question about whole realms holds the storm, " + what;
                    Check(r.Hold && !Guard.IsMatch(By(r) ?? ""), "besiege.asks-first: " + when + ": the question goes on holding it, so that what follows means something (" + Show(r) + ")");
                    Tells("the answer, " + when, said, r);
                    Check(said != null && Answer(said, what.StartsWith("Rohan") ? 2 : 1) && !Regex.IsMatch(said, @"(held|kept) by the storm guard|storm guard holds", RegexOptions.IgnoreCase), Said + ": the answer, " + when + ": it names what would end the question, and no longer the guard (" + said + ")");
                }
                // the guard was the only one that held it
                foreach (string what in new[] { "9,000 are six hours off", "9,000 are six hours off and the camp is ready in an hour", "9,000 are six hours off, and the question was answered before" })
                {
                    Fresh();
                    int id = Camped(null, S(("storm_whole_realm", what.Contains("question") ? 2 : 0)));
                    Ready(what.Contains("ready") ? 1.5 : 0);
                    if (what.Contains("question")) Realm("player_k", 2);
                    Enemy("one", "Halbarad", 9000, 6);
                    Hours(2);
                    bool held = _handed[_me.Id].Hold;
                    string said = SwitchedOff(id), when = "the guard is switched off, and it alone held the storm: " + what;
                    Check(held && !_handed[_me.Id].Hold, "besiege.guard-share: " + when + ": nothing holds it any more (" + (held ? "" : "not held before; ") + Show(_handed[_me.Id]) + ")");
                    AnswersAsBefore(Said, when, said, Runner.WorldFor(_s));
                    ReadsAsBefore(Said, when, _s, _handed[_me.Id]);
                }
                // nothing held it before either, and nobody could come
                Fresh();
                int run = Camped(null);
                Ready();
                Hours(2);
                AnswersAsBefore("contract", "the guard is switched off, and nothing held the storm", SwitchedOff(run), Runner.WorldFor(_s));
                // in a battle at the camp nothing is held
                Fresh();
                run = Camped(null);
                Ready();
                Realm("player_k", 2);
                Enemy("one", "Halbarad", 9000, 6);
                Hours(2);
                _siege.CampBattle = "outside";
                Hours(1);
                AnswersAsBefore("contract", "the guard is switched off while a battle is fought at the camp", SwitchedOff(run), Runner.WorldFor(_s));
                // another lord's guard is switched off, and the leader's holds on
                Fresh();
                PartyRow shagrat = Ours("shagrat", "Shagrat", 3000, 396);
                int his = Give(shagrat), mine = Give(_me);
                for (int i = 0; i < 4 && !(Besieges(his) && Besieges(mine)); i++) Hours(1);
                Camp(shagrat, _me);
                Ready(0, 1200);
                Enemy("one", "Halbarad", 30000, 6);
                Hours(2);
                string answer = SwitchedOff(mine);
                Check(_handed[shagrat.Id]?.Hold == true, "besiege.leader-decides: the guard of a lord who doesn't lead the camp is switched off, and the leader's own holds on (" + Show(_handed[shagrat.Id]) + ")");
                Tells("the answer when the guard of a lord who doesn't lead the camp is switched off, and the leader's own holds on", answer, _handed[shagrat.Id]);
            }

            // ---------- my lieutenant's own siege ----------

            private void MyLieutenant()
            {
                _us = "player_k";
                _them = "orcs";
                Fresh();
                int id = Camped(null);
                Ready();
                Enemy("one", "Bolg", 9000, 6);
                Hours(2);
                StormRule r = _handed.TryGetValue(_me.Id, out StormRule x) ? x : null;
                Line t = Read(_s);
                const string when = "my lieutenant besieges a town of the orcs', the walls are down, and the guard holds the storm, as at Nanduhirion";
                Check(r?.Hold == true, "besiege.guard-holds: " + when + ", so that what follows means something (" + Show(r) + ")");
                Owes(when, t, r, Guard);
                Undecided(when, t);
                Facts(when, Ahead());
                string report = Views.Report(Views.Build(_s, "player_k", _s.WatchedSees, _s.HostileToWatched, Brain.Get("player_k")), null, new ReportExtras { InForce = Runner.InForce(Runner.WorldFor(_s)), Lookups = true, Ruler = Views.RulerLine(_s) });
                Check(report.Contains(t.Front) && !Storms.IsMatch(report), Said + ": " + when + ": its report says so, and nowhere that the camp storms now (" + (Storms.Match(report).Success ? "it says \"" + Storms.Match(report).Value + "\"" : "nowhere") + ")");
                Line orcs = Read(Picture("orcs"));
                Check(orcs.All.Length > 0 && !SaysHeld(orcs.Front) && !orcs.All.Contains("storm rule"), "contract: " + when + ": the orcs' agent, besieged, learns nothing of it (" + Shown(orcs) + ")");
                Reload(id);
                Snapshot s = Picture();
                Owes("the game is loaded, paused, and my lieutenant writes its report before any hour", Read(s), _handed.TryGetValue(_me.Id, out StormRule y) ? y : null, Load);
            }

            // ---------- the function that writes the line ----------

            private void PlainFunction()
            {
                var rnd = new Random(20261230);
                var wrong = new Dictionary<string, List<string>>();
                foreach (string k in new[] { "held", "parts", "place", "clock", "hours", "storms", "fight", "before", "tail" }) wrong[k] = new List<string>();
                const string by = "the watch of the seven towers", why = "11 riders of Dorwinion could be there within 23 hours, and they would leave 17% of the camp", ends = "once the bridge at Osgiliath is down";
                int held = 0, fights = 0, free = 0;
                Snapshot s = ToolWorld(500000);
                for (int i = 0; i < 400; i++)
                {
                    SiegeRow g = ByChance(rnd, 500000);
                    StormRule plain = RuleByChance(rnd), r = Plain(plain);
                    r.Hold = true;
                    r.HoldWhy = why;
                    Put(r, "HoldBy", by);
                    Put(r, "HoldEnds", ends);
                    bool fight = rnd.Next(5) == 0;
                    if (fight) { g.CampBattle = new[] { "storm", "outside", "sally" }[rnd.Next(3)]; g.Storming = g.CampBattle == "storm"; }
                    string now = fight ? null : "A storm begun now would last about 40 hours.", at = "siege " + i + ", " + Show(r) + ": ";
                    Forecast.SiegeClock c = Forecast.Siege(g, 500000, r), p = Forecast.Siege(g, 500000, plain);
                    string text = Forecast.SiegeText(s, g, c, false, now), old = OldText(g, p, plain, now, true), as_ = Forecast.SiegeText(s, g, p, false, now);
                    free++;
                    if (as_ != old || HeldOf(p) != null) wrong["before"].Add(at + Parts(old, as_));
                    if (fight)
                    {
                        fights++;
                        if (HeldOf(c) != null || Has(text, by) || Has(text, why) || Has(text, ends) || text != old) wrong["fight"].Add(at + g.CampBattle + "; " + Parts(old, text));
                        continue;
                    }
                    held++;
                    int b = text.IndexOf(" (besiegers ", StringComparison.Ordinal);
                    string front = b < 0 ? "" : text.Substring(0, b);
                    if (!SaysHeld(front)) wrong["held"].Add(at + text);
                    if (!Has(text, by) || !Has(text, why) || !Has(text, ends)) wrong["parts"].Add(at + text);
                    else if (!Has(front, by) || !Has(front, why) || !Has(front, ends)) wrong["place"].Add(at + text);
                    if (!Same(HeldOf(c), r)) wrong["clock"].Add(at + Show(HeldOf(c)));
                    if (!SameHour(c.PrepDoneAt, p.PrepDoneAt) || !SameHour(c.WallsDownAt, p.WallsDownAt) || !SameHour(c.FoodOutAt, p.FoodOutAt) || (r.Mode != 0 || r.Now) && !SameHour(c.RuleStormAt, p.RuleStormAt)) wrong["hours"].Add(at + "the rule would be met " + N(c.RuleStormAt - 500000) + ", without the hold " + N(p.RuleStormAt - 500000));
                    if (Storms.IsMatch(text)) wrong["storms"].Add(at + text);
                    if (b >= 0 && Lost(old.Substring(old.IndexOf(" (besiegers ", StringComparison.Ordinal)), text.Substring(b)) is string lost && lost.Length > 0) wrong["tail"].Add(at + "missing: " + lost + "; " + text.Substring(b));
                }
                string First(string k) => wrong[k].Count == 0 ? "none was wrong" : wrong[k].Count + " were wrong, the first: " + wrong[k][0];
                string all = "in " + held + " made-up sieges whose rule holds the storm, storm 0 to 3 and at once, ";
                Check(wrong["held"].Count == 0, Said + ": " + all + "SiegeText says that it is held (" + First("held") + ")");
                Check(wrong["parts"].Count == 0, "contract: " + all + "SiegeText gives HoldBy, HoldWhy and HoldEnds (" + First("parts") + ")");
                Check(wrong["place"].Count == 0, "contract: " + all + "all three stand before the bracket with the besiegers' strength (" + First("place") + ")");
                Check(wrong["storms"].Count == 0, Said + ": " + all + "SiegeText gives neither an hour nor a chance for the storm (" + First("storms") + ")");
                Check(wrong["clock"].Count == 0, "contract: " + all + "clock.Held is that rule (" + First("clock") + ")");
                Check(wrong["hours"].Count == 0, "contract: " + all + "clock.RuleStormAt and the clock's other hours are those of the same rule without the hold (" + First("hours") + ")");
                Check(wrong["tail"].Count == 0, "contract: " + all + "what stands from that bracket on has the numbers of before (" + First("tail") + ")");
                Check(wrong["fight"].Count == 0, "contract: in " + fights + " in which a storm, a sally or another battle at the camp is being fought, nothing is said to be held, and the text is the old one (" + First("fight") + ")");
                Check(wrong["before"].Count == 0, "contract: in " + free + " made-up sieges whose storm nothing holds, clock.Held is null and SiegeText writes the old text, word for word (" + First("before") + ")");
            }

            // ---------- the game's side ----------

            /// <summary>The rule goes on to the game as it does in the game (StormGate.Set), and what lies there is what the report goes by.</summary>
            private void GamesSide()
            {
                var catcher = Runner.StormSink;
                Runner.StormSink = (party, r) => { catcher(party, r); StormGate.Set(party, r); };
                try
                {
                    Fresh();
                    int id = Camped(null);
                    Ready();
                    PartyRow foe = Enemy("one", "Halbarad", 9000, 14);
                    void Alike(string when)
                    {
                        StormRule game = StormGate.For(_me.Id), back = Given(_me.Id, _s);
                        Check(Same(game, back) && SaysHeld(Read(_s).Front) == (game?.Hold == true), "contract: " + when + ": the rule the report goes by is the one the game has (the game: " + Show(game) + "; the report: " + Show(back) + ")");
                    }
                    Hours(1);
                    Alike("the guard takes hold");
                    Off(foe, 5);
                    Hours(1);
                    Alike("the enemy is closer");
                    Realm("player_k", 2);
                    Hours(1);
                    Alike("the question about Dale's realm comes beside the guard");
                    Adjust(id, "storm_guard", 0);
                    Alike("the guard is switched off, the question goes on");
                    Adjust(id, "storm_whole_realm", 1);
                    Alike("the question is answered");
                    Runner.Ended(id, "test: another order");
                    Check(StormGate.For(_me.Id) == null && Given(_me.Id, _s) == null, "contract: his order has ended: neither the game has a rule nor the report (" + Show(StormGate.For(_me.Id)) + "; " + Show(Given(_me.Id, _s)) + ")");
                }
                finally
                {
                    StormGate.Set(null, null);
                    Runner.StormSink = catcher;
                }
                Check(Given(null, _s) == null && Given("p_nobody", _s) == null, "contract: for no party, or one without an order, no rule is given back");
            }

            // ---------- by chance ----------

            private void ByChance()
            {
                var rnd = new Random(1230);
                int runs = 0, weighed = 0;
                var lacking = new List<string>();
                for (int i = 0; i < 60; i++)
                {
                    Fresh();
                    var set = new List<(string, double)> { ("storm", rnd.Next(4)), ("storm_guard", new[] { 0, 0.25, 0.25, 0.6 }[rnd.Next(4)]), ("storm_whole_realm", rnd.Next(3)), ("storm_engines", rnd.Next(3)) };
                    if (rnd.Next(3) == 0) set.Add(("storm_on_relief", 0.5 + rnd.NextDouble()));
                    PartyRow[] others = rnd.Next(3) == 0 ? new[] { Ours("shagrat", "Shagrat", 400, 396) } : null;
                    int id = Camped(others, set.ToArray());
                    Ready(rnd.Next(3) == 0 ? 1 + 4 * rnd.NextDouble() : 0, rnd.Next(100, 700));
                    _siege.Rates["ram"] = 0.15f;
                    if (rnd.Next(2) == 0) { _siege.Food = rnd.Next(200); _siege.FoodChange = -15; }
                    if (rnd.Next(4) == 0) Realm("player_k", rnd.Next(-3, 4));
                    if (rnd.Next(4) == 0) Realm("rohan", rnd.Next(-3, 4));
                    string[] names = { "Halbarad", "Beregond", "Imrahil", "Hirgon", "Angbor" };
                    int foes = rnd.Next(6);
                    for (int k = 0; k < foes; k++) Enemy("foe" + k, names[k], rnd.Next(150, 6000), 2 + 60 * rnd.NextDouble());
                    runs++;
                    for (int h = 0; h < 5; h++)
                    {
                        if (h == 2 && foes > 0) { PartyRow p = _parties.Last(); if (rnd.Next(2) == 0) Is(p, rnd.Next(150, 9000)); else Off(p, 1 + 60 * rnd.NextDouble()); }
                        if (h == 3 && rnd.Next(3) == 0) Adjust(id, new[] { "storm_guard", "storm_whole_realm", "storm" }[rnd.Next(3)], rnd.Next(3) * 0.5);
                        if (h == 4 && rnd.Next(4) == 0) _siege.CampBattle = "outside";
                        Hours(1);
                        StormRule r = _handed[_me.Id];
                        double guard = Runner.All().First(t => t.Id == id).Settings["storm_guard"];
                        if (r?.Hold != true || _siege.CampBattle != null || !Guard.IsMatch(By(r) ?? "guard: storm guard") || guard <= 0) continue;
                        World.StormCheckResult c = Ahead();
                        if (c.Clear(guard)) continue;   // held for its two hours, or by the question alone
                        weighed++;
                        Dictionary<string, string> no = Lacks(r.HoldWhy, c, _siege.Attackers, _hour);
                        if (no.Count > 0) lacking.Add("run " + (i + 1) + ", hour " + (h + 1) + ": " + string.Join("; ", no.Select(x => x.Key + " (" + x.Value + ")")) + ": " + r.HoldWhy);
                    }
                }
                Check(weighed > 20 && lacking.Count == 0, Why + ": in " + runs + " sieges made by chance, in each of the " + weighed + " hours in which the guard's weighing holds the storm, the reason names how many could arrive in time, the strongest with their hours, their strength against the camp's, and what comes of it ("
                      + (lacking.Count == 0 ? "none was wrong" : lacking.Count + " were wrong, the first: " + lacking[0]) + ")");
            }
        }
    }
}
