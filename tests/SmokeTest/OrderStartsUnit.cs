using System;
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
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Buildings;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The numbers my lieutenant's orders start with where they name none (unit order-starts, Dec 30). Written from the entries lieutenant.limit-start, .food-start, .stand-start,
        /// .starts-unnamed, .starts-whose, .starts-said, .old-sieges and the contract safer-orders alone. First the plain function, then the whole way an order goes: out of an answer or a
        /// proposal of my lieutenant's, another agent's, the console's, over a save and a load, on the game's own types, bare, in a domain that finds the game's DLLs (read only, no game started).
        /// What an order without the new options was before is held against marks taken from the code as it was. A text is looked through for its numbers and facts, never for its wording.
        /// </summary>
        private static void OrderStartsTests(string root) => OrderStartsRun(root, new string[0]);

        /// <summary>
        /// "SmokeTest --order-starts [words]": these checks alone, in under a minute; with words, only the parts whose name holds one of them ("fill", "answer", "whose", "save", ...; each part's
        /// name and time is printed after it).
        /// </summary>
        private static int OrderStartsAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-order-starts");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return OrderStartsAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int OrderStartsAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            OrderStartsRun(root, only);
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private static void OrderStartsRun(string root, string[] only)
        {
            AppDomain own = AppDomain.CreateDomain("my lieutenant's starting numbers", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (OrderStartsBench)own.CreateInstanceAndUnwrap(typeof(OrderStartsBench).Assembly.FullName, typeof(OrderStartsBench).FullName);
                foreach (string line in bench.Run(Path.Combine(root, "order-starts"), only))
                    if (line[0] == ' ') Console.WriteLine(line); else Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>My lieutenant's starting numbers, in a domain that has the game's DLLs. Each line it returns is a check ("+" or "-", then its words) or a remark (a space first).</summary>
    internal sealed class OrderStartsBench : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();

        public override object InitializeLifetimeService() => null;

        public string[] Run(string dir, string[] only)
        {
            InstalledGame.Find();
            return Checks(dir, only);
        }

        private string[] Checks(string dir, string[] only)
        {
            try { new Walk(dir, only, Check, _lines.Add).Run(); }
            catch (Exception e) { Check(false, "contract: the starting numbers could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what.Replace("\r", "").Replace("\n", " / "));

        /// <summary>The names the code from before doesn't have, looked up, so that this file builds on both.</summary>
        private static class Starts
        {
            private const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            private static readonly Type Own = typeof(Runner).Assembly.GetType("BannerlordAgents.OrderStarts") ?? typeof(Runner).Assembly.GetType("BannerlordAgents.Tools.OrderStarts");
            private static readonly MethodInfo Fills = Own?.GetMethod("Fill", Any, null, new[] { typeof(string), typeof(IDictionary<string, double>), typeof(bool) }, null), Without = typeof(CarryOn).GetMethod("SiegesWithoutLimit", Any, null, Type.EmptyTypes, null);

            public static bool There => Fills != null;
            public static bool TellsSieges => Without != null;

            /// <summary>One of its three numbers (NaN: it has none of that name).</summary>
            public static double Number(string name)
            {
                object v = Own?.GetField(name, Any)?.GetValue(null) ?? Own?.GetProperty(name, Any)?.GetValue(null);
                return v == null ? double.NaN : Convert.ToDouble(v, CultureInfo.InvariantCulture);
            }

            /// <summary>The names of the options it put in; null when there is no such function.</summary>
            public static List<string> Fill(string tool, IDictionary<string, double> options, bool lieutenant)
            {
                if (Fills == null) return null;
                try { return (List<string>)Fills.Invoke(null, new object[] { tool, options, lieutenant }); }
                catch (TargetInvocationException e) { return new List<string> { "it threw: " + e.InnerException?.Message }; }
            }

            public static List<string> Sieges() => (List<string>)Without?.Invoke(null, null);
        }

        /// <summary>
        /// How a text says that a zero switches the numbers off: found by holding a text that must say it against one that mustn't, since the words are free. How is null when nothing in the first
        /// says so, or when the second says the same.
        /// </summary>
        private sealed class ZeroSaid
        {
            private static readonly string[] Ways = { @"\bzero\b", @"(switch|turn)\w*[^.;]{0,60}\boff\b", @"(?<![\d.,])0(?![\d]|[.,]\d)", @"\bnone\b", @"\bnever\b", @"\boff\b", @"\bno (limit|number)\b" };
            public readonly string How;
            public readonly bool Said;

            public ZeroSaid(string with, string without)
            {
                Said = Ways.Any(w => Regex.IsMatch(with, w, RegexOptions.IgnoreCase));
                How = Ways.FirstOrDefault(w => Regex.IsMatch(with, w, RegexOptions.IgnoreCase) && !Regex.IsMatch(without, w, RegexOptions.IgnoreCase));
            }

            public bool In(string text) => How != null && Regex.IsMatch(text, How, RegexOptions.IgnoreCase);
            public bool NotIn(string text) => How != null && !Regex.IsMatch(text, How, RegexOptions.IgnoreCase);
        }

        /// <summary>My realm, my lieutenant and the lords he orders; Mordor beside it with an agent, lords and two castles of its own.</summary>
        private sealed class Walk : LieutenantWorld
        {
            private const string Pull = "pull_back", Withdraw = "withdraw_on_relief", Food = "food_home", Stand = "stand_hours";
            private const double PullStart = 0.75, FoodStart = 1, StandStart = 48;
            private const string Morgul = "castle_morgul", Ungol = "castle_ungol", Mine = "castle_mine", Far = "castle_far";
            private readonly string[] _only;
            private readonly Action<string> _remark;
            private MBList<Hero> _heroes;
            private MBList<MobileParty> _parties;
            private Kingdom _my, _mordor;
            private string _where;   // the castle of mine my lords are in, in the hour's picture (null: outside)

            public Walk(string dir, string[] only, Action<bool, string> check, Action<string> remark) : base(dir, check) { _only = only; _remark = remark; }

            public void Run()
            {
                Bridge.CampaignId = "order-starts";
                World();
                More();
                Runner.MoveSink = (id, m) => { };   // nobody rides here: only what he is told counts
                Named("the numbers", Numbers);
                Named("fill, one by one", FillEach);
                Named("fill, by chance", FillChance);
                Named("fill, every other order", FillOthers);
                Named("out of an answer", OutOfAnAnswer);
                Named("an answer, an army", AnArmy);
                Named("an answer, untouched beside", FieldForField);
                Named("said in the answer", SaidInTheAnswer);
                Named("said in the proposal", SaidInTheProposal);
                Named("a proposal, then my yes", AfterMyYes);
                Named("said among the orders in force", SaidInForce);
                Named("next orders", NextOrders);
                Named("next orders after what is done at once", AfterDoneAtOnce);
                Named("its own orders", OwnOrders);
                Named("whose: other agents", OtherAgents);
                Named("whose: other agents' next orders", OtherAgentsNext);
                Named("whose: the one that leads my realm in test runs", TestRuns);
                Named("whose: by hand", ByHand);
                Named("given again", GivenAgain);
                Named("adjusted", Adjusted);
                Named("over a save", OverASave);
                Named("from a save of before", FromBefore);
                Named("old sieges", OldSieges);
                Named("old sieges, which", WhichSieges);
                Named("as before", AsBefore);
            }

            private void Named(string name, Action part)
            {
                if (_only.Length > 0 && !_only.Any(name.Contains)) return;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Anew();
                Load();
                Mod(true);
                foreach (Hero h in _lords)
                {
                    h.Gold = 500000;
                    if (h.PartyBelongedTo?.Army != null) h.PartyBelongedTo.Army.Cohesion = 10f;
                }
                try { part(); }
                catch (Exception e) { _check(false, "contract: " + name + " could be walked to its end: " + e); }
                Anew();
                _remark("  (" + name + ": " + clock.ElapsedMilliseconds + " ms)");
            }

            // ---------- the world ----------

            private static T Read<T>(object of, string name) => (T)Field(of.GetType(), name).GetValue(of);

            private Clan House(string id, Kingdom realm)
            {
                var c = Bare<Clan>();
                c.StringId = id;
                Put(c, "_kingdom", realm);
                Lists(c);
                Read<MBList<Clan>>(realm, "_clans").Add(c);
                return c;
            }

            /// <summary>A lord with a clan and a party of his own, in no army.</summary>
            private Hero Rides(string id, Kingdom realm)
            {
                Clan of = House("clan_" + id, realm);
                var h = Bare<Hero>();
                h.StringId = "lord_" + id;
                Put(h, "_clan", of);
                Put(of, "_leader", h);
                ((MBList<Hero>)of.Heroes).Add(h);
                _heroes.Add(h);
                _lords.Add(h);
                var p = Bare<MobileParty>();
                p.StringId = "p_" + id;
                p.IsActive = true;
                var ai = Bare<MobilePartyAi>();
                Put(ai, "_mobileParty", p);
                Put(p, "Ai", ai);
                Put(p, "_attachedParties", new MBList<MobileParty>());
                var party = Bare<PartyBase>();
                Put(party, "MobileParty", p);
                Put(party, "MemberRoster", Bare<TroopRoster>());
                Put(p, "Party", party);
                var his = Bare<LordPartyComponent>();
                Put(his, "_leader", h);
                Put(p, "_partyComponent", his);
                Put(p, "_actualClan", of);
                Put(h, "_partyBelongedTo", p);
                _parties.Add(p);
                return h;
            }

            private Settlement Castle(string id, Clan owner)
            {
                var town = Bare<Town>();
                Put(town, "_isCastle", true);
                Put(town, "_ownerClan", owner);
                Put(town, "Buildings", new MBList<Building>());
                Put(town, "BuildingsInProgress", new Queue<Building>());
                var s = Bare<Settlement>();
                s.StringId = id;
                s.Town = town;
                Put(s, "SettlementComponent", town);
                foreach (string field in new[] { "_owner", "_settlement", "Settlement" }) try { Put(town, field, s); } catch (Exception) { /* whichever of them this version of the game has */ }
                Put(s, "Party", Bare<PartyBase>());
                MBObjectManager.Instance.RegisterObject(s);
                return s;
            }

            /// <summary>Calling a lord costs nothing here, and nobody is too far away for it.</summary>
            private sealed class FreeCalls : DefaultArmyManagementCalculationModel
            {
                public override int CalculatePartyInfluenceCost(MobileParty armyLeaderParty, MobileParty party) => 0;
                public override float MaximumDistanceToCallToArmy => float.MaxValue;
                public override int CalculateTotalInfluenceCost(Army army, float percentage) => 0;
                public override ExplainedNumber CalculateDailyCohesionChange(Army army, bool includeDescriptions = false) => default(ExplainedNumber);
            }

            /// <summary>The game's word on three things that need a whole game: who is at war, how far two lords are apart, and an army that forms.</summary>
            private static class Game
            {
                public static bool AtWar(IFaction faction1, IFaction faction2, ref bool __result) { __result = faction1 != null && faction2 != null && faction1.StringId != faction2.StringId; return false; }
                public static bool Beside(ref float __result) { __result = 1f; return false; }
                public static bool Forms(object[] __args) { InArmy(((Hero)__args[0]).PartyBelongedTo); return false; }
            }

            private static void InArmy(MobileParty p)
            {
                var army = Bare<Army>();
                Put(army, "LeaderParty", p);
                Put(army, "_parties", new MBList<MobileParty> { p });
                Put(p, "_army", army);
            }

            private void More()
            {
                Campaign campaign = Campaign.Current;
                _parties = Read<MBList<MobileParty>>(campaign.CampaignObjectManager, "_lordParties");
                Array finders = Read<Array>(campaign.CampaignObjectManager, "_objects");
                object heroes = finders.GetValue(1);
                _heroes = heroes.GetType().GetFields(All).Select(f => f.GetValue(heroes)).OfType<MBList<Hero>>().First();
                Type partyKinds = typeof(CampaignObjectManager).GetNestedType("CampaignObjectType`1", BindingFlags.NonPublic).MakeGenericType(typeof(MobileParty));
                finders.SetValue(Activator.CreateInstance(partyKinds, All, null, new object[] { _parties }, null), 4);
                Put(campaign.Models, "ArmyManagementCalculationModel", Bare<FreeCalls>());
                Put(campaign.Models, "PartyNavigationModel", Bare<DefaultPartyNavigationModel>());
                _my = Bridge.Watched = Bridge.Seats[0];
                _mordor = Bridge.Seats[1];
                Put(Settlement.Find(Mine), "Party", Bare<PartyBase>());
                Castle(Far, House("clan_far", _my));
                Castle(Morgul, House("clan_morgul", _mordor));
                Castle(Ungol, House("clan_ungol", _mordor));
                var places = new MBList<Settlement>(new[] { Mine, Far, Morgul, Ungol }.Select(id => Settlement.Find(id)));
                Put(campaign.CampaignObjectManager, campaign.CampaignObjectManager.GetType().GetField("_settlements", All) != null ? "_settlements" : "Settlements", places);
                foreach (string id in new[] { "bard", "brand", "dain", "nar" }) Rides(id, _my);
                Rides("ufthak", _mordor);
                foreach (Hero h in _lords.Where(x => x.PartyBelongedTo != null)) if (Read<object>(h.PartyBelongedTo.Party, "MemberRoster") == null) Put(h.PartyBelongedTo.Party, "MemberRoster", Bare<TroopRoster>());
                var stubs = new Harmony("smoketest.order-starts");
                HarmonyMethod With(string name) => new HarmonyMethod(typeof(Game).GetMethod(name, All)) { priority = Priority.First };
                stubs.Patch(AccessTools.Method(typeof(FactionManager), "IsAtWarAgainstFaction"), prefix: With("AtWar"));
                stubs.Patch(AccessTools.Method(typeof(Kingdom), "CreateArmy"), prefix: With("Forms"));
                foreach (MethodInfo m in typeof(Helpers.DistanceHelper).GetMethods(All).Where(m => m.Name == "GetDistanceBetweenMobilePartyToMobileParty" && m.ReturnType == typeof(float))) stubs.Patch(m, prefix: With("Beside"));
            }

            /// <summary>Nobody holds an order, and nobody but the two lords who always do leads an army.</summary>
            private void Anew()
            {
                Quiet();
                Orders.Reset();
                OnHelper(() => { Runner.Reset(); foreach (RealmAgent a in Agents.All) { a.Tools.Clear(); a.Latest = null; } return 0; });
                foreach (Hero h in _lords.Where(x => x.PartyBelongedTo != null))
                    if (h.StringId == "lord_girion" || h.StringId == "lord_gothmog") { if (h.PartyBelongedTo.Army == null) InArmy(h.PartyBelongedTo); }
                    else Put(h.PartyBelongedTo, "_army", null);
                _where = null;
                Quiet();
            }

            private static T OnHelper<T>(Func<T> ask) { Background.Ask(ask, 20000, out T answer); return answer; }

            // ---------- the realm's hour, for the lines in force and for an order that is over ----------

            private Snapshot Hour(string realm = "player_k")
            {
                Snapshot s = Picture(realm, "lord_bard", Mine);
                s.Campaign = "order-starts";
                foreach (string f in new[] { "player_k", "mordor" }) s.Factions[f].AtWar.Add(f == "mordor" ? "player_k" : "mordor");
                s.HostileToWatched.Add(realm == "mordor" ? "player_k" : "mordor");
                s.SettlementById[Mine].Faction = "player_k";
                foreach (var (id, x, of) in new[] { (Far, 140, "player_k"), (Morgul, 400, "mordor"), (Ungol, 600, "mordor") })
                {
                    var h = new SettlementRow { Id = id, Name = id, Kind = "castle", Faction = of, X = x, Y = 100, Garrison = 450, GarrisonStrength = 600, Militia = 120, WallLevel = 1 };
                    s.Settlements.Add(h);
                    s.SettlementById[h.Id] = h;
                }
                s.Parties.Clear();
                s.PartyById.Clear();
                foreach (Hero h in _lords.Where(x => x.PartyBelongedTo != null))
                {
                    bool ours = h.Clan.Kingdom == _my;
                    var r = new PartyRow
                    {
                        Id = h.PartyBelongedTo.StringId, Leader = h.StringId, Name = h.StringId, Faction = ours ? "player_k" : "mordor", Kind = "lord", Men = 200, SizeLimit = 200, Strength = 200, Speed = 4, FoodDays = 30, Gold = 5000,
                        X = ours ? 104 : 640, Y = 100, Doing = "Hold", Spottable = true
                    };
                    if (_where != null && ours) { r.X = _where == Far ? 140 : 100; r.InSettlement = _where; }
                    if (h.PartyBelongedTo.Army != null) { r.ArmyLeader = r.Id; r.ArmyMen = 400; r.ArmyStrength = 400; r.ArmyParties = 2; }
                    s.Parties.Add(r);
                    s.PartyById[r.Id] = r;
                }
                return s;
            }

            /// <summary>An hour of that realm's orders; what they hand on starts on the game's side.</summary>
            private void AnHour(string realm = "player_k", Action<Snapshot> also = null)
            {
                Snapshot s = Hour(realm);
                also?.Invoke(s);
                OnHelper(() => { RealmAgent ag = Agents.Serving(realm); Diag.Hours = s.Hours; ag.Latest = s; Runner.OnHour(s, ag); return 0; });
                Clock();
                Background.DrainToMain(50);
                Clock();
            }

            /// <summary>The line of this lord's order among those in force.</summary>
            private string InForce(string lord, string realm = "player_k")
            {
                Snapshot s = Hour(realm);
                return (OnHelper(() => Runner.InForce(Runner.WorldFor(s))) ?? "").Split('\n').FirstOrDefault(l => l.Contains("[" + lord + "]"))?.Trim() ?? "(no line)";
            }

            // ---------- orders ----------

            private static string Order(string lord, string verb, string rest = "", string at = Morgul) => "{\"lord\": \"" + lord + "\", \"do\": \"" + verb + "\", \"at\": \"" + at + "\"" + (rest.Length > 0 ? ", " + rest : "") + "}";
            private static string Siege(string rest = "", string lord = "lord_bard", string at = Morgul) => Order(lord, "besiege", rest, at);
            private static string Gathers(string rest = "", string lord = "lord_bard") => Order(lord, "gather", "\"lords\": [\"lord_brand\", \"lord_dain\"]" + (rest.Length > 0 ? ", " + rest : ""), Mine);
            private static string Next(string rest = "", string at = Morgul) => "{\"do\": \"besiege\", \"at\": \"" + at + "\"" + (rest.Length > 0 ? ", " + rest : "") + "}";

            /// <summary>What a lord holds: his order as the runner has it, and its numbers as they stand.</summary>
            private sealed class Held
            {
                public ToolOrder Order;
                public Dictionary<string, double> Live;
                public int Id;
                public string Said = "";
                public bool Is(string tool) => Order != null && Order.Tool == tool;
                public double Named(string option) => Order != null && Order.Settings.TryGetValue(option, out double v) ? v : double.NaN;
                public double Now(string option) => Live != null && Live.TryGetValue(option, out double v) ? v : double.NaN;
                public override string ToString() => Order == null ? "he holds no order" + (Said.Length > 0 ? "; " + Said : "") : Order.Tool + " " + Order.At + " with " + Listed(Order.Settings) + (Said.Length > 0 ? "; " + Said : "");
            }

            private static string Listed(IEnumerable<KeyValuePair<string, double>> of) => string.Join(", ", of.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key + " " + N(kv.Value)).DefaultIfEmpty("no numbers"));
            private static string N(double d) => d.ToString("0.####", CultureInfo.InvariantCulture);
            private static bool Same(double a, double b) => Math.Abs(a - b) < 1e-6;
            private static bool Off(double v) => !(v > 0);   // no such number, or a zero

            private Held HeldBy(string lord, string said = "") => OnHelper(() =>
            {
                ToolInstance t = Runner.All().FirstOrDefault(x => x.Order.Lord == lord);
                return new Held { Order = t?.Order, Live = t == null ? null : new Dictionary<string, double>(t.Settings, StringComparer.OrdinalIgnoreCase), Id = t?.Id ?? 0, Said = said };
            });

            /// <summary>The game's word on an order, without what stands before it.</summary>
            private static string Word(string receipt) => Regex.Match(receipt, @": ([A-Z][A-Z-]+)\. (.*)$", RegexOptions.Singleline) is Match m && m.Success ? m.Groups[1].Value + ". " + m.Groups[2].Value : receipt;
            private static bool Carried(string said) => said.StartsWith("applied", StringComparison.OrdinalIgnoreCase);

            /// <summary>My lieutenant orders it, in an answer to words of mine, and the clock runs.</summary>
            private Held Asks(string order)
            {
                Anew();
                return Again(order);
            }

            private Held Again(string order)
            {
                int n = Asked(order);
                Heard();
                return HeldBy((string)JObject.Parse(order)["lord"], Word(Receipt(n)));
            }

            /// <summary>The list my lieutenant shows me for this order; I decline it.</summary>
            private string Shown(string order)
            {
                Answer(Say("What would you do?"), Proposes(order));
                Clock();
                string words = Lieutenant.ProposalWords();
                Lieutenant.Decline();
                Quiet();
                return string.Join(" / ", words.Split('\n').Skip(1).Select(l => l.Trim()));
            }

            /// <summary>Another agent orders it; the game's word on it.</summary>
            private Held Theirs(string realm, string order, bool anew = true)
            {
                if (anew) Anew();
                (string status, string reason) = By(realm, order);
                return HeldBy((string)JObject.Parse(order)["lord"], status + ". " + reason);
            }

            // ---------- what is said: its numbers, never its words ----------

            /// <summary>The text without what an army's leader pays, which is nothing here.</summary>
            private static string Free(string text) => Regex.Replace(text, @"for 0 influence|the clan has 0|has 0\b", "");

            /// <summary>Does this number stand in it, as itself, in percent, or as a word?</summary>
            private static bool Gives(string text, double number) => Regex.IsMatch(text, @"(?<![\d.,])" + Regex.Escape(N(number)) + @"(?!\d|[.,]\d)") || (number < 1 && Regex.IsMatch(text, @"(?<![\d.,])" + N(number * 100) + @" ?(%|percent)|three quarters"))
                                                                     || (Same(number, 1) && Regex.IsMatch(text, @"\b(one|a) (more )?(full )?day\b", RegexOptions.IgnoreCase));
            private static double Start(string option) => option == Pull ? PullStart : option == Food ? FoodStart : StandStart;
            private static bool Tells(ZeroSaid zero, string text, params string[] options) => (zero.How == null ? zero.Said : zero.In(text)) && options.All(o => Gives(text, Start(o)));

            private void Has(string entry, string what, Held got, double pull, double food, string tool = "besiege")
            {
                // an option it didn't put in may stand there as the zero it is without one
                bool Right(string option, double want) => double.IsNaN(want) ? Off(got.Named(option)) && Off(got.Now(option)) : Same(got.Now(option), want) && (Same(got.Named(option), want) || want == 0);
                string Want(string option, double v) => option + (double.IsNaN(v) ? " isn't put in" : " " + N(v));
                _check(got.Is(tool) && Right(Pull, pull) && Right(Food, food), entry + ": " + what + ": " + Want(Pull, pull) + ", " + Want(Food, food) + " (" + got + (got.Live == null ? "" : "; now " + N(got.Now(Pull)) + " and " + N(got.Now(Food))) + ")");
            }

            // ---------- contract, OrderStarts ----------

            private void Numbers()
            {
                foreach (var (entry, name, want, option, tool) in new[]
                {
                    ("lieutenant.limit-start", "PullBack", PullStart, Pull, "besiege"), ("lieutenant.food-start", "FoodHome", FoodStart, Food, "besiege"), ("lieutenant.stand-start", "StandHours", StandStart, Stand, "gather")
                })
                {
                    double there = Starts.Number(name);
                    _check(Same(there, want), entry + ": OrderStarts." + name + " is " + N(want) + " (" + (double.IsNaN(there) ? "there is none" : N(there)) + ")");
                    SettingDef s = Library.Get(tool).Settings.TryGetValue(option, out SettingDef d) ? d : null;
                    _check(s != null && s.Min <= want && want <= s.Max && Same(s.Default, 0), entry + ": it fits into the option " + option + " of " + tool + ", which is 0 for everybody else (" + (s == null ? "there is no such option" : N(s.Default) + ", " + N(s.Min) + " to " + N(s.Max)) + ")");
                }
                _check(Starts.There, "contract: there is an OrderStarts.Fill(tool, options, lieutenant)");
            }

            /// <summary>What must be put in, worked out here once more from the entries.</summary>
            private static Dictionary<string, double> Wanted(string tool, IDictionary<string, double> options, bool lieutenant)
            {
                var put = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                bool Names(string o) => options.Keys.Any(k => string.Equals(k, o, StringComparison.OrdinalIgnoreCase));
                if (!lieutenant) return put;
                if (tool == "besiege" && !Names(Pull) && !Names(Withdraw)) put[Pull] = PullStart;
                if (tool == "besiege" && !Names(Food)) put[Food] = FoodStart;
                if (tool == "gather" && !Names(Stand)) put[Stand] = StandStart;
                return put;
            }

            private static Dictionary<string, double> Of(params (string Name, double Value)[] options)
            {
                var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach ((string name, double value) in options) d[name] = value;
                return d;
            }

            /// <summary>Asked once: what it said and what stands there then, when either isn't as the entries want it; null when both are.</summary>
            private static string Wrong(string tool, Dictionary<string, double> options, bool lieutenant)
            {
                var before = new Dictionary<string, double>(options, StringComparer.OrdinalIgnoreCase);
                Dictionary<string, double> want = Wanted(tool, before, lieutenant);
                List<string> said = Starts.Fill(tool, options, lieutenant);
                string found = tool + " with " + Listed(before) + (lieutenant ? "" : ", not my lieutenant's") + ": " + (said == null ? "nothing came back" : "said \"" + string.Join(", ", said) + "\"") + ", then " + Listed(options);
                if (said == null || said.Count != want.Count || !said.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).SequenceEqual(want.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase)) return found;
                foreach (KeyValuePair<string, double> kv in want) before[kv.Key] = kv.Value;
                return options.Count == before.Count && before.All(kv => options.TryGetValue(kv.Key, out double v) && Same(v, kv.Value)) ? null : found;
            }

            private void Fills(string entry, string what, string tool, bool lieutenant, params (string, double)[] options)
            {
                string wrong = Wrong(tool, Of(options), lieutenant);
                _check(wrong == null, entry + ": " + what + (wrong == null ? "" : " (" + wrong + ")"));
            }

            private void FillEach()
            {
                Fills("lieutenant.starts-unnamed", "a siege order of my lieutenant's that names nothing starts with the limit and the food", "besiege", true);
                Fills("lieutenant.starts-unnamed", "a gathering of its that names nothing starts with standing ready for 48 hours, and with nothing else", "gather", true);
                foreach (string name in new[] { Withdraw, Pull })
                    foreach (double v in new[] { 0, 0.4, PullStart, 1.5, 10, 25 })
                        Fills("lieutenant.starts-unnamed", "it names " + name + " " + N(v) + ": no starting limit beside it, the food all the same", "besiege", true, (name, v));
                Fills("lieutenant.starts-unnamed", "it names both, each a zero: no limit", "besiege", true, (Withdraw, 0), (Pull, 0));
                Fills("lieutenant.starts-unnamed", "it names withdraw_on_relief 0 and pull_back 1.2: both stay", "besiege", true, (Withdraw, 0), (Pull, 1.2));
                foreach (double v in new[] { 0, 2.5, 5 }) Fills("lieutenant.starts-unnamed", "it names food_home " + N(v) + ": the limit all the same, and that food", "besiege", true, (Food, v));
                foreach (double v in new[] { 0d, 12, 240 }) Fills("lieutenant.starts-unnamed", "a gathering that names stand_hours " + N(v) + " keeps it", "gather", true, (Stand, v));
                Fills("lieutenant.starts-unnamed", "it names all of them: nothing is put in", "besiege", true, (Pull, 0.5), (Food, 2));
                foreach (string other in new[] { "storm_on_relief", "relief_ratio", "relief_radius", "wait_hours", "storm_guard", "storm", "strike_at", "caution" })
                    Fills("lieutenant.starts-unnamed", other + " is no number for withdrawing or pulling back: named alone, all the rest starts", "besiege", true, (other, 0));
                Fills("lieutenant.starts-unnamed", "wait_hours is no number for standing ready", "gather", true, ("wait_hours", 0));
                foreach (string tool in new[] { "besiege", "gather" })
                {
                    Fills("lieutenant.starts-whose", "another agent's " + tool + " gets nothing", tool, false);
                    Fills("lieutenant.starts-whose", "another agent's " + tool + " with a number of its own neither", tool, false, (Pull, 2), ("wait_hours", 10));
                }
                Dictionary<string, double> twice = Of();
                Starts.Fill("besiege", twice, true);
                string wrong = Wrong("besiege", twice, true);
                _check(Starts.There && wrong == null, "contract: asked a second time, it finds its own numbers named and puts nothing in" + (wrong == null ? "" : " (" + wrong + ")"));
                List<string> none = Starts.Fill("hold", Of(), true);
                _check(none != null && none.Count == 0, "contract: with nothing to put in it gives an empty list (" + (none == null ? "null" : none.Count + " names") + ")");
            }

            private void FillChance()
            {
                var dice = new Random(29);
                string[] tools = Library.All.Keys.OrderBy(k => k, StringComparer.Ordinal).Concat(new[] { "besiege", "besiege", "besiege", "gather", "gather", "adjust" }).ToArray();
                string[] options = { Pull, Withdraw, Food, Stand, "near_hours", "ask_hours", "storm_on_relief", "relief_ratio", "wait_hours", "storm", "storm_guard", "caution", "give_up_odds" };
                var wrong = new List<string>();
                int n = 0, put = 0;
                for (; n < 600; n++)
                {
                    string tool = tools[dice.Next(tools.Length)];
                    var with = new List<(string, double)>();
                    foreach (string o in options)
                        if (dice.Next(5) == 0 && o != "near_hours") with.Add((dice.Next(6) == 0 ? o.ToUpperInvariant() : o, dice.Next(3) == 0 ? 0 : Math.Round(dice.NextDouble() * 5, 2)));
                    bool lieutenant = dice.Next(4) != 0;
                    Dictionary<string, double> of = Of(with.ToArray());
                    put += Wanted(tool, of, lieutenant).Count;
                    if (Wrong(tool, of, lieutenant) is string w) wrong.Add(w);
                }
                _check(wrong.Count == 0 && put > 100, "lieutenant.starts-unnamed: " + n + " orders by chance, " + put + " numbers to put in: each gets just those its own words leave open" + (wrong.Count == 0 ? "" : "; " + wrong.Count + " wrong, such as: " + string.Join(" | ", wrong.Take(3))));
            }

            private void FillOthers()
            {
                var wrong = new List<string>();
                string[] others = Library.All.Keys.Where(k => k != "besiege" && k != "gather").Concat(new[] { "adjust", "add", "release", "free", "disband", "boost", "wages", "gift", "party_ai", "my_army", "garrison_plan", "projects", "my_siege", "besiege_and_wait", "" }).ToArray();
                foreach (string tool in others)
                    foreach (bool lieutenant in new[] { true, false })
                        foreach (Dictionary<string, double> of in new[] { Of(), Of(("caution", 1), ("wait_hours", 0)), Of((Pull, 2)) })
                            if (Wrong(tool, of, lieutenant) is string w) wrong.Add(w);
                _check(wrong.Count == 0, "lieutenant.starts-whose: none of the " + others.Length + " other orders gets a number, relieve and its pull_back neither" + (wrong.Count == 0 ? "" : ": " + string.Join(" | ", wrong.Take(4))));
            }

            // ---------- lieutenant.starts-unnamed, out of an answer ----------

            /// <summary>Ways to write a siege order, and what of the limit and the food must stand in it then (NaN: nothing is put in).</summary>
            private static readonly (string What, string Words, double Pull, double Food)[] Ways =
            {
                ("it names nothing", "", PullStart, FoodStart),
                ("it names other numbers only", "\"relief_ratio\": 2, \"storm_on_relief\": 0, \"wait_hours\": 0", PullStart, FoodStart),
                ("withdraw_on_relief 0", "\"withdraw_on_relief\": 0", double.NaN, FoodStart), ("withdraw_on_relief 1.5", "\"withdraw_on_relief\": 1.5", double.NaN, FoodStart),
                ("pull_back 0", "\"pull_back\": 0", 0, FoodStart), ("pull_back 2", "\"pull_back\": 2", 2, FoodStart),
                ("pull_back null, which is no number", "\"pull_back\": null", PullStart, FoodStart),
                ("food_home 0", "\"food_home\": 0", PullStart, 0),
                ("withdraw_on_relief 0 and food_home 0", "\"withdraw_on_relief\": 0, \"food_home\": 0", double.NaN, 0),
                // the ways up to here are tried for a next order too
                ("other numbers under \"settings\"", "\"settings\": {\"relief_ratio\": 2, \"storm_on_relief\": 1.5}", PullStart, FoodStart),
                ("withdraw_on_relief 0 under \"settings\"", "\"settings\": {\"withdraw_on_relief\": 0}", double.NaN, FoodStart), ("withdraw_on_relief 0.0", "\"withdraw_on_relief\": 0.0", double.NaN, FoodStart),
                ("pull_back 0 under \"settings\"", "\"settings\": {\"pull_back\": 0}", 0, FoodStart), ("pull_back 1.25 under \"settings\"", "\"settings\": {\"pull_back\": 1.25}", 1.25, FoodStart),
                ("pull_back 0 written with capitals", "\"Pull_Back\": 0", 0, FoodStart), ("withdraw_on_relief 0 written with capitals", "\"settings\": {\"WITHDRAW_ON_RELIEF\": 0}", double.NaN, FoodStart),
                ("both null under \"settings\"", "\"settings\": {\"pull_back\": null, \"withdraw_on_relief\": null}", PullStart, FoodStart), ("empty \"settings\"", "\"settings\": {}", PullStart, FoodStart),
                ("food_home 3", "\"food_home\": 3", PullStart, 3), ("food_home 0 under \"settings\"", "\"settings\": {\"food_home\": 0}", PullStart, 0), ("food_home null", "\"food_home\": null", PullStart, FoodStart),
                ("both zeros and food_home 2", "\"withdraw_on_relief\": 0, \"pull_back\": 0, \"food_home\": 2", 0, 2)
            };
            private const int ForNext = 9;

            private void OutOfAnAnswer()
            {
                foreach (var (what, rest, pull, food) in Ways) Has("lieutenant.starts-unnamed", "my lieutenant orders a siege, " + what, Asks(Siege(rest)), pull, food);
                foreach (string name in new[] { Pull, Withdraw })
                {
                    Held got = Asks(Siege("\"" + name + "\": \"0\""));
                    _check(got.Is("besiege") && Off(got.Named(Pull)) && Off(got.Now(Pull)) && Off(got.Now(Withdraw)), "lieutenant.starts-unnamed: a siege order that names " + name + " \"0\", in quotes: a zero is named all the same, and the camp stays (" + got + ")");
                    got = Asks(Siege("\"settings\": {\"" + name + "\": \"1.5\"}"));
                    _check(got.Is("besiege") && !Same(got.Now(Pull), PullStart), "lieutenant.starts-unnamed: " + name + " \"1.5\" in quotes: a number for withdrawing is named, so the starting limit isn't put in (" + got + ")");
                }
                Held food0 = Asks(Siege("\"food_home\": \"0\""));
                _check(food0.Is("besiege") && Off(food0.Now(Food)) && Same(food0.Now(Pull), PullStart), "lieutenant.starts-unnamed: food_home \"0\" in quotes switches the food off, and the limit starts (" + food0 + ")");
                foreach (string verb in new[] { "Besiege", "BESIEGE" }) Has("lieutenant.starts-whose", "a siege order written \"" + verb + "\" is a siege order", Asks(Order("lord_bard", verb)), PullStart, FoodStart);
                Has("lieutenant.starts-whose", "one whose name stands under \"order\"", Asks("{\"lord\": \"lord_bard\", \"order\": \"besiege\", \"place\": \"" + Morgul + "\"}"), PullStart, FoodStart);
                Has("lieutenant.starts-whose", "one to a lord who leads an army", Asks(Siege("", "lord_girion")), PullStart, FoodStart);
                Has("lieutenant.starts-whose", "one with lords to wait for", Asks(Siege("\"lords\": [\"lord_brand\", \"lord_dain\"]")), PullStart, FoodStart);
                // several in one answer, each by its own words
                Anew();
                int n = Asked(Siege("\"withdraw_on_relief\": 0", "lord_bard"), Siege("", "lord_brand"), Siege("\"food_home\": 0", "lord_dain", Ungol));
                Heard();
                Held one = HeldBy("lord_bard", Word(Receipt(n, 1))), two = HeldBy("lord_brand", Word(Receipt(n, 2))), three = HeldBy("lord_dain", Word(Receipt(n, 3)));
                Has("lieutenant.starts-whose", "the first of three sieges in one answer, with a zero", one, double.NaN, FoodStart);
                Has("lieutenant.starts-whose", "the second, without a number", two, PullStart, FoodStart);
                Has("lieutenant.starts-whose", "the third, with food_home 0", three, PullStart, 0);
            }

            private void AnArmy()
            {
                foreach (var (what, rest, want) in new[]
                {
                    ("names nothing", "", StandStart), ("names wait_hours only", "\"wait_hours\": 24", StandStart), ("names stand_hours 0", "\"stand_hours\": 0", 0d), ("names stand_hours 100", "\"stand_hours\": 100", 100),
                    ("names stand_hours 0 under \"settings\"", "\"settings\": {\"stand_hours\": 0}", 0), ("names stand_hours null", "\"stand_hours\": null", StandStart)
                })
                {
                    Held got = Asks(Gathers(rest));
                    _check(got.Is("gather") && Same(got.Now(Stand), want) && Off(got.Now(Pull)) && Off(got.Named(Pull)) && Off(got.Named(Food)),
                           "lieutenant.stand-start: my lieutenant gathers an army with no next order and " + what + ": it stands ready for " + N(want) + " hours, and no limit for pulling back is put in, which is for sieges alone (" + got + "; now " + N(got.Now(Stand)) + ")");
                }
                // with a next order the army never stands ready
                foreach (var (what, order) in new[] { ("a gathering for a siege that comes next", Then(Gathers(), Next())), ("one for a guard that comes next", Then(Gathers(), "{\"do\": \"defend\", \"at\": \"" + Far + "\"}")) })
                {
                    Held led = Asks(order);
                    _check(led.Is("gather") && Off(led.Now(Stand)) && Off(led.Named(Stand)) && !Gives(led.Said, StandStart), "lieutenant.stand-start: " + what + " says what comes next, so no hours for standing ready are put in, nor said (" + led + ")");
                    _check(led.Is("gather") && Off(led.Named(Pull)) && Off(led.Named(Food)), "lieutenant.limit-start: " + what + " has no limit itself (" + led + ")");
                    string shown = Shown(order);
                    _check(shown.Contains(Mine) && !Gives(shown, StandStart), "lieutenant.stand-start: nor does its line in a proposal show any (" + shown + ")");
                }
                Asks(Then(Ride, Then("{\"do\": \"gather\", \"at\": \"" + Mine + "\", \"lords\": [\"lord_brand\"]}", Next())));
                Held between = GoesOn();
                _check(between.Is("gather") && Off(between.Now(Stand)), "lieutenant.stand-start: so it is with one in the middle of three orders (" + between + ")");
            }

            private void FieldForField()
            {
                foreach (string rest in new[] { "", "\"relief_ratio\": 2, \"settings\": {\"storm\": 1, \"storm_engines\": 3}, \"lords\": [\"lord_dain\", \"lord_brand\"], \"why\": \"the pass is open\"" })
                {
                    Held got = Asks(Then(Siege(rest), "{\"do\": \"defend\", \"at\": \"" + Far + "\", \"days\": 5}"));
                    ToolOrder o = got.Order ?? new ToolOrder();
                    var named = new Dictionary<string, double>(o.Settings, StringComparer.OrdinalIgnoreCase);
                    foreach (string k in new[] { Pull, Food }) named.Remove(k);
                    string want = rest.Length == 0 ? "no numbers" : "relief_ratio 2, storm 1, storm_engines 3";
                    _check(got.Is("besiege") && Listed(named) == want && o.At == Morgul && o.Target == null && o.Party == "p_bard" && o.Source == "agent" && o.Realm == "player_k" && o.Why == (rest.Length == 0 ? null : "the pass is open")
                           && string.Join(",", o.Lords) == (rest.Length == 0 ? "" : "p_dain,p_brand"), "lieutenant.starts-unnamed: beside the starting numbers the order is as it was written: " + want + " (" + got + ", with " + string.Join(", ", o.Lords) + ", because \"" + o.Why + "\")");
                    _check(JToken.DeepEquals(o.Then, JObject.Parse("{\"do\": \"defend\", \"at\": \"" + Far + "\", \"days\": 5}")), "lieutenant.starts-whose: its next order, a guard, is as it was written (" + o.Then?.ToString(Newtonsoft.Json.Formatting.None) + ")");
                }
                JObject after = JObject.Parse(Next("\"relief_ratio\": 2, \"withdraw_on_relief\": 0, \"lords\": [\"lord_dain\"], \"why\": \"after that\""));
                JObject kept = Asks(Then(Ride, after.ToString())).Order?.Then;
                _check(kept != null && after.Properties().All(p => JToken.DeepEquals(kept[p.Name], p.Value)) && kept[Pull] == null, "lieutenant.starts-whose: all that was written of a siege that comes next still stands in it, and beside its zero no limit (" + kept?.ToString(Newtonsoft.Json.Formatting.None) + ")");
                // what is only looked at stays as it was written
                JObject written = JObject.Parse(Then(Siege(), Then(Next("", Ungol), Next()))), copy = (JObject)written.DeepClone();
                LieutenantWords.Line(written, LieutenantWords.Own("player_k", null));
                _check(JToken.DeepEquals(written, copy), "contract, OrderStarts: putting an order into words for the list changes nothing in it (" + written.ToString(Newtonsoft.Json.Formatting.None) + ")");
                Answer(Say("What would you do?"), Proposes(copy.ToString()));
                JObject chat = LetterTo("And why?");
                JToken pending = (chat?["pending"]?["orders"] as JArray)?.FirstOrDefault();
                _check(JToken.DeepEquals(pending, copy), "contract, OrderStarts: my lieutenant is shown its waiting proposal as it wrote it (" + pending?.ToString(Newtonsoft.Json.Formatting.None) + ")");
                Lieutenant.Decline();
                Quiet();
            }

            /// <summary>I write to my lieutenant; the whole message as it is sent.</summary>
            private JObject LetterTo(string words)
            {
                Lieutenant.OnPlayerSays(words);
                return Letter();
            }

            // ---------- lieutenant.starts-said ----------

            private const string Named2 = "\"pull_back\": 0.75, \"food_home\": 1";   // the very numbers it would start with, but its own

            private void SaidInTheAnswer()
            {
                string all = Asks(Siege()).Said, named = Asks(Siege(Named2)).Said;
                var zero = new ZeroSaid(all, named);
                _check(Carried(all) && Tells(zero, all, Pull, Food), "lieutenant.starts-said: the answer to a siege order without numbers says the limit, 0.75, the food, 1 day, and what a zero does (" + all + ")");
                _check(Carried(named) && zero.NotIn(named), "lieutenant.starts-said: one that names just these numbers itself says nothing of the kind (" + named + ")");
                string pull = Asks(Siege("\"food_home\": 1")).Said, food = Asks(Siege("\"pull_back\": 0.75")).Said, by = Asks(Siege("\"withdraw_on_relief\": 1.5")).Said;
                _check(Tells(zero, pull, Pull) && pull != all && pull != named, "lieutenant.starts-said: it names the food itself: only the limit is said to be ours (" + pull + ")");
                _check(Tells(zero, food, Food) && food != all && food != named && food != pull, "lieutenant.starts-said: it names the limit itself: only the food is (" + food + ")");
                _check(Tells(zero, by, Food) && !Gives(by, PullStart), "lieutenant.starts-said: it names withdraw_on_relief 1.5: the food is said, and no limit that wasn't put in (" + by + ")");
                string none = Asks(Siege("\"withdraw_on_relief\": 1.5, \"food_home\": 2")).Said;
                _check(Carried(none) && zero.NotIn(none) && !Gives(none, PullStart), "lieutenant.starts-said: nothing was put in, nothing is said (" + none + ")");
                string stand = Free(Asks(Gathers()).Said), own = Free(Asks(Gathers("\"stand_hours\": 48")).Said);
                zero = new ZeroSaid(stand, own);
                _check(Carried(stand) && Tells(zero, stand, Stand) && !Gives(stand, PullStart), "lieutenant.starts-said: the answer to a gathering without a number says how long it stands ready, 48 hours, and what a zero does (" + stand + ")");
                _check(Carried(own) && zero.NotIn(own), "lieutenant.starts-said: with stand_hours 48 of its own it says nothing of the kind (" + own + ")");
            }

            private void SaidInTheProposal()
            {
                string all = Shown(Siege()), named = Shown(Siege(Named2));
                var zero = new ZeroSaid(all, named);
                _check(all.Contains(Morgul) && Tells(zero, all, Pull, Food), "lieutenant.starts-said: the proposal of a siege without numbers shows the limit, 0.75, the food, 1 day, and says what a zero does (" + all + ")");
                _check(named.Contains(Morgul) && zero.NotIn(named), "lieutenant.starts-said: one that names just these numbers itself says nothing of the kind (" + named + ")");
                string by = Shown(Siege("\"withdraw_on_relief\": 1.5")), zeros = Shown(Siege("\"pull_back\": 0, \"food_home\": 0"));
                _check(Tells(zero, by, Food) && !Gives(by, PullStart), "lieutenant.starts-said: with withdraw_on_relief 1.5 the proposal shows the food, and no limit that wasn't put in (" + by + ")");
                _check(zeros.Contains(Morgul) && !Gives(zeros, PullStart) && !Gives(zeros, FoodStart), "lieutenant.starts-said: with two zeros of its own it shows neither starting number (" + zeros + ")");
                foreach (string order in new[] { Then(Order("lord_bard", "goto", "", Mine), Next()), Then(Order("lord_bard", "goto", "", Mine), Then("{\"do\": \"goto\", \"at\": \"" + Far + "\"}", Next())), Then(Gathers(), Next()) })
                {
                    string line = Shown(order), last = Regex.Split(line, @"\bthen\b").Last();
                    _check(line.Contains(Morgul) && Tells(zero, last, Pull, Food), "lieutenant.starts-said: a siege that is to come next is shown with them in its own place (" + line + ")");
                }
                string zeroNext = Shown(Then(Order("lord_bard", "goto", "", Mine), Next("\"withdraw_on_relief\": 0, \"food_home\": 0")));
                _check(zeroNext.Contains(Morgul) && !Gives(zeroNext, PullStart), "lieutenant.starts-said: one to come next with zeros of its own without them (" + zeroNext + ")");
                string gather = Shown(Gathers()), own = Shown(Gathers("\"stand_hours\": 48"));
                zero = new ZeroSaid(gather, own);
                _check(Tells(zero, gather, Stand), "lieutenant.starts-said: the proposal of a gathering shows how long it stands ready, 48 hours, and what a zero does (" + gather + ")");
                _check(own.Contains(Mine) && zero.NotIn(own), "lieutenant.starts-said: with stand_hours 48 of its own it says nothing of the kind (" + own + ")");
            }

            private void AfterMyYes()
            {
                foreach (var (rest, pull, food) in new[] { ("", PullStart, FoodStart), ("\"withdraw_on_relief\": 0", double.NaN, FoodStart), ("\"pull_back\": 0, \"food_home\": 0", 0, 0) })
                {
                    Anew();
                    Answer(Say("What would you do?"), Proposes(Siege(rest)));
                    Clock();
                    Held before = HeldBy("lord_bard");
                    NewLines("lieutenant");
                    Lieutenant.Approve();
                    Clock();
                    Held got = HeldBy("lord_bard", Started());
                    _check(before.Order == null, "lieutenant.only-on-word: a proposal moves nobody (" + before + ")");
                    Has("lieutenant.starts-whose", "a proposal with " + (rest.Length == 0 ? "no numbers" : rest.Replace("\"", "")) + ", and I say yes", got, pull, food);
                    if (rest.Length == 0) _check(Gives(got.Said, PullStart) && Gives(got.Said, FoodStart), "lieutenant.starts-said: the answer to it says them again (" + got.Said + ")");
                }
            }

            private ZeroSaid _inForce;
            /// <summary>How a line among the orders in force says what a zero does.</summary>
            private ZeroSaid InLines()
            {
                if (_inForce != null) return _inForce;
                Asks(Siege());
                AnHour();
                string all = InForce("lord_bard");
                Asks(Siege(Named2));
                AnHour();
                return _inForce = new ZeroSaid(all, InForce("lord_bard"));
            }

            private void SaidInForce()
            {
                ZeroSaid zero = InLines();
                string Line(string order) { Asks(order); AnHour(); return InForce("lord_bard"); }
                string all = Line(Siege()), named = Line(Siege(Named2)), by = Line(Siege("\"withdraw_on_relief\": 1.5"));
                _check(all.Contains(Morgul) && Tells(zero, all, Pull, Food), "lieutenant.starts-said: its line among the orders in force says the limit, 0.75, the food, 1 day, and what a zero does (" + all + ")");
                _check(named.Contains(Morgul) && zero.NotIn(named) && Gives(named, PullStart), "lieutenant.starts-said: the line of one that names these numbers itself shows them and says nothing of the kind (" + named + ")");
                _check(Tells(zero, by, Food) && !Gives(by, PullStart), "lieutenant.starts-said: with withdraw_on_relief 1.5 the line says the food, and no limit that wasn't put in (" + by + ")");
                string stand = Line(Gathers()), own = Line(Gathers("\"stand_hours\": 48"));
                zero = new ZeroSaid(stand, own);
                _check(Tells(zero, stand, Stand), "lieutenant.starts-said: the line of a gathering says how long it stands ready, 48 hours, and what a zero does (" + stand + ")");
                _check(zero.NotIn(own), "lieutenant.starts-said: with stand_hours 48 of its own it says nothing of the kind (" + own + ")");
            }

            // ---------- lieutenant.starts-whose: next orders ----------

            /// <summary>The game's word on the siege that has just started.</summary>
            private string Started()
            {
                List<string> lines = NewLines("lieutenant");
                return Word(lines.LastOrDefault(l => l.Contains(Morgul)) ?? "(no receipt; " + lines.Count + " lines: " + string.Join(" | ", lines) + ")");
            }

            /// <summary>He has reached that castle, so the ride he holds is over, and the next order starts.</summary>
            private Held GoesOn(string at = Mine, string realm = "player_k")
            {
                NewLines("lieutenant");
                _where = at;
                AnHour(realm);
                _where = null;
                return HeldBy("lord_bard", Started());
            }

            /// <summary>His army has formed with everybody who was coming, so his order is over.</summary>
            private Held Formed()
            {
                NewLines("lieutenant");
                _where = Mine;
                AnHour("player_k", s => { foreach (string id in new[] { "p_brand", "p_dain" }) { s.PartyById[id].ArmyLeader = "p_bard"; s.PartyById[id].Attached = true; } });
                _where = null;
                return HeldBy("lord_bard", Started());
            }

            private static readonly string Ride = Order("lord_bard", "goto", "", Mine);

            private void NextOrders()
            {
                foreach (var (what, rest, pull, food) in Ways.Take(ForNext))
                {
                    Held first = Asks(Then(Ride, Next(rest))), got = GoesOn();
                    if (rest.Length == 0) _check(first.Is("goto") && first.Order.Settings.Count == 0, "lieutenant.starts-whose: a ride with a siege to follow has no number itself (" + first + ")");
                    Has("lieutenant.starts-whose", "a siege that comes next, after a ride, " + what, got, pull, food);
                    if (rest.Length == 0) _check(Gives(got.Said, PullStart) && Gives(got.Said, FoodStart), "lieutenant.starts-said: when it starts, the answer to it says them (" + got.Said + ")");
                    if (what == "withdraw_on_relief 1.5") _check(Gives(got.Said, FoodStart) && !Gives(got.Said, PullStart), "lieutenant.starts-said: and one with withdraw_on_relief 1.5 says the food alone (" + got.Said + ")");
                }
                Asks(Then(Ride, Next()));
                GoesOn();
                AnHour();
                string line = InForce("lord_bard");
                _check(Tells(InLines(), line, Pull, Food), "lieutenant.starts-said: the line of a siege that came next says them too (" + line + ")");
                // two further on, and after an army has formed
                Asks(Then(Ride, Then("{\"do\": \"goto\", \"at\": \"" + Far + "\"}", Next())));
                Held between = GoesOn(), last = GoesOn(Far);
                _check(between.Is("goto") && between.Order.Settings.Count == 0, "lieutenant.starts-whose: the ride between has no number (" + between + ")");
                Has("lieutenant.starts-whose", "the third of three orders, a siege", last, PullStart, FoodStart);
                Asks(Then(Gathers(), Next()));
                Has("lieutenant.starts-whose", "a siege after an army has formed", Formed(), PullStart, FoodStart);
                Asks(Then(Gathers(), Next("\"withdraw_on_relief\": 0")));
                Has("lieutenant.starts-unnamed", "one after an army has formed that names a zero", Formed(), double.NaN, FoodStart);
                Asks(Then(Ride, "{\"do\": \"gather\", \"at\": \"" + Mine + "\", \"lords\": [\"lord_brand\"]}"));
                Held gather = GoesOn();
                _check(gather.Is("gather") && Same(gather.Now(Stand), StandStart), "lieutenant.starts-whose: a gathering that comes next stands ready for 48 hours too (" + gather + ")");
                Asks(Then(Ride, "{\"do\": \"gather\", \"at\": \"" + Mine + "\", \"lords\": [\"lord_brand\"], \"stand_hours\": 0}"));
                gather = GoesOn();
                _check(gather.Is("gather") && Off(gather.Now(Stand)), "lieutenant.starts-unnamed: one that names stand_hours 0 doesn't (" + gather + ")");
            }

            private void AfterDoneAtOnce()
            {
                foreach (var (what, first) in new[] { ("a gift", Gift("lord_bard", "lord_brand", 500)), ("cohesion bought", Boost("lord_girion")) })
                {
                    string lord = (string)JObject.Parse(first)["lord"];
                    Asks(Then(first, Next()));
                    Has("lieutenant.starts-whose", "a siege right after " + what, HeldBy(lord), PullStart, FoodStart);
                    Asks(Then(first, Next("\"pull_back\": 0")));
                    Has("lieutenant.starts-unnamed", "a siege right after " + what + " that names a zero", HeldBy(lord), 0, FoodStart);
                }
            }

            // ---------- orders of its own ----------

            private static string Tool(string name, string definition) => "{\"name\": \"" + name + "\", \"keep\": true, \"definition\": " + definition + "}";
            private const string RideThere = "{\"about\": \"rides to its holding\", \"takes\": {\"at\": \"own_fort: the holding\"}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"goto at\", \"when\": [{\"if\": \"inside(at)\", \"go\": \"b\"}]}, \"b\": {\"end\": \"free\"}}}";
            private const string SiegeOfItsOwn = "{\"about\": \"besieges its own way\", \"takes\": {\"at\": \"enemy_fort: the place\"}, \"settings\": {\"pull_back\": [0, 0, 9, \"when he leaves\"], \"food_home\": [0, 0, 9, \"his food\"]}, \"start\": \"a\", \"states\": {\"a\": {\"do\": \"besiege at\", \"when\": [{\"if\": \"ours(at) or pull_back > 5 or food_home > 5\", \"go\": \"b\"}]}, \"b\": {\"end\": \"free\"}}}";

            private void OwnOrders()
            {
                Answer(Say("Write these down as orders of your own."), "\"carry_out\": true, \"tools\": [" + Tool("ride_there", RideThere) + ", " + Tool("siege_of_mine", SiegeOfItsOwn) + "]");
                Clock();
                Heard();
                List<string> kept = OwnLibrary.Names("player_k");
                _check(kept.Contains("ride_there") && kept.Contains("siege_of_mine"), "contract: my lieutenant keeps two orders of its own (" + string.Join(", ", kept) + ")");
                Held own = Asks(Order("lord_bard", "siege_of_mine"));
                _check(own.Is("siege_of_mine") && own.Order.Settings.Count == 0 && Same(own.Now(Pull), 0) && Same(own.Now(Food), 0) && !Gives(own.Said, PullStart), "lieutenant.starts-whose: an order it has written itself has its own numbers, also where they are called the same: nothing is put in, nothing said (" + own + ")");
                Held first = Asks(Then(Order("lord_bard", "ride_there", "", Mine), Next()));
                Held then = GoesOn();
                _check(first.Is("ride_there") && first.Order.Settings.Count == 0, "lieutenant.starts-whose: another of its own, with a siege to follow, has no number (" + first + ")");
                Has("lieutenant.starts-whose", "the siege that follows an order of its own", then, PullStart, FoodStart);
                Asks(Then(Order("lord_bard", "ride_there", "", Mine), Next("\"settings\": {\"withdraw_on_relief\": 0}")));
                Has("lieutenant.starts-unnamed", "one that follows an order of its own and names a zero", GoesOn(), double.NaN, FoodStart);
            }

            // ---------- lieutenant.starts-whose: nobody else ----------

            private void Nothing(string what, Held got, string tool = "besiege")
            {
                bool bare = got.Order != null && got.Order.Settings.Keys.All(k => k != Pull && k != Food && k != Stand) && Off(got.Now(Pull)) && Off(got.Now(Food)) && Off(got.Now(Stand));
                _check(got.Is(tool) && bare && !Gives(got.Said, tool == "gather" ? StandStart : PullStart), "lieutenant.starts-whose: " + what + ": nothing is put in, nothing said (" + got + ")");
            }

            private void OtherAgents()
            {
                Nothing("another realm's agent orders a siege", Theirs("mordor", Order("lord_ufthak", "besiege", "", Mine)));
                Nothing("another realm's agent orders one with withdraw_on_relief 1", Theirs("mordor", Order("lord_ufthak", "besiege", "\"withdraw_on_relief\": 1", Mine)));
                Nothing("another agent of my own realm orders a siege, beside my lieutenant", Theirs("player_k", Siege()));
                Nothing("another agent of my own realm gathers an army", Theirs("player_k", Gathers()), "gather");
                string line = LineOf("mordor", "lord_ufthak", Order("lord_ufthak", "besiege", "", Mine));
                _check(line.Contains(Mine) && !Gives(line, PullStart), "lieutenant.starts-whose: nor does its line among that realm's orders in force say anything of them (" + line + ")");
                // out of the file of its answer, the whole way
                Anew();
                string f = Path.Combine(_dir, "mordor", "orders", "poke-3.json");
                File.WriteAllText(f, "{\"poke\": 3, \"orders\": [" + Order("lord_ufthak", "besiege", "", Mine) + "]}");
                bool read = AgentChannel.Parse(f, out int _, out List<AgentChannel.AgentOrder> orders, out string error);
                foreach (AgentChannel.AgentOrder o in orders) { o.Realm = "mordor"; Orders.FromAgent(o); }
                Clock();
                Nothing("another realm's siege out of its answer's file" + (read ? "" : " (" + error + ")"), HeldBy("lord_ufthak"));
            }

            private string LineOf(string realm, string lord, string order)
            {
                Theirs(realm, order);
                AnHour(realm);
                return InForce(lord, realm);
            }

            private void OtherAgentsNext()
            {
                Held first = Theirs("player_k", Then(Ride, Next()));
                Nothing("a siege that comes next in an order of another agent of my realm (" + first + ")", GoesOn());
                Theirs("player_k", Then(Gathers(), Next()));
                Nothing("one that comes next after its gathering", Formed());
                Theirs("player_k", Then(Gift("lord_bard", "lord_brand", 500), Next()));
                Nothing("one right after its gift", HeldBy("lord_bard"));
            }

            /// <summary>An agent leads my realm in a test run: there is no lieutenant.</summary>
            private void TestRuns()
            {
                Bridge.Configs = new List<AgentConfig> { _sameRealm.Config, _enemys.Config };
                OnHelper(() => { Put(null, "_all", new List<RealmAgent> { _sameRealm, _enemys }, typeof(Agents)); return 0; });
                Nothing("the agent that leads my realm in a test run orders a siege", Theirs("player_k", Siege()));
                Nothing("it gathers an army", Theirs("player_k", Gathers()), "gather");
                Theirs("player_k", Then(Ride, Next()));
                Nothing("its siege that comes next", GoesOn());
                string line = LineOf("player_k", "lord_bard", Siege());
                _check(line.Contains(Morgul) && !Gives(line, PullStart), "lieutenant.starts-whose: and its line among the orders in force says nothing of them (" + line + ")");
            }

            private void ByHand()
            {
                foreach (string words in new[] { "lord_bard besiege castle_morgul", "lord_bard besiege castle_morgul relief_ratio=2" })
                {
                    Anew();
                    string said = Orders.Give(words.Split(' ').ToList());
                    Clock();
                    Nothing("typed in the console: " + words, HeldBy("lord_bard", said));
                }
                Anew();
                string army = Orders.Give(new List<string> { "lord_bard", "gather", "castle_mine", "lords=lord_brand,lord_dain" });
                Clock();
                Nothing("an army gathered from the console", HeldBy("lord_bard", army), "gather");
            }

            // ---------- given again, adjusted ----------

            private void GivenAgain()
            {
                Held first = Asks(Siege()), again = Again(Siege());
                _check(again.Id == first.Id && Same(again.Now(Pull), PullStart) && Same(again.Now(Food), FoodStart), "besiege.given-again: the same siege order without numbers, given again: the same run goes on, with the starting numbers (" + first + " / " + again + ")");
                Held zero = Again(Siege("\"pull_back\": 0"));
                Has("lieutenant.starts-unnamed", "given again with pull_back 0", zero, 0, FoodStart);
                Held bar = Again(Siege("\"withdraw_on_relief\": 1.5, \"food_home\": 0"));
                Has("lieutenant.starts-unnamed", "given again with withdraw_on_relief 1.5 and food_home 0", bar, double.NaN, 0);
                Held bare = Again(Siege("\"relief_ratio\": 3"));
                Has("lieutenant.starts-whose", "given again with another number and none for withdrawing: it starts with ours again", bare, PullStart, FoodStart);
                _check(Gives(bare.Said, PullStart) && Gives(bare.Said, FoodStart), "lieutenant.starts-said: and that is said again (" + bare.Said + ")");
                _check(new[] { zero, bar, bare }.All(h => h.Id == first.Id), "besiege.given-again: all of them go to the run he has (" + string.Join(", ", new[] { first, zero, bar, bare }.Select(h => h.Id)) + ")");
                // written out or left open, it is one and the same order
                Held open = Asks(Siege()), written = Again(Siege(Named2));
                _check(open.Id == written.Id && Same(written.Now(Pull), PullStart) && Same(written.Now(Food), FoodStart), "besiege.given-again: the same numbers written out: the run goes on with them (" + open + " / " + written + ")");
                // by another agent afterwards
                Asks(Siege());
                Held theirs = Theirs("player_k", Siege("\"relief_ratio\": 3"), false);
                _check(theirs.Is("besiege") && Off(theirs.Now(Pull)) && Off(theirs.Now(Food)), "lieutenant.starts-whose: another agent of my realm orders that siege anew: its order has none of them (" + theirs + ")");
            }

            private Held Adjusts(string numbers) { int n = Asked("{\"lord\": \"lord_bard\", \"do\": \"adjust\", " + numbers + "}"); Heard(); return HeldBy("lord_bard", Word(Receipt(n))); }
            private static string Now(Held h) => h.Said + "; now " + N(h.Now(Pull)) + " and " + N(h.Now(Food));

            private void Adjusted()
            {
                Asks(Siege());
                AnHour();
                string before = InForce("lord_bard");
                Held off = Adjusts("\"pull_back\": 0");
                _check(Carried(off.Said) && Same(off.Now(Pull), 0) && Same(off.Now(Food), FoodStart), "lieutenant.starts-unnamed: a zero afterwards switches the limit off, and the food stays (" + Now(off) + ")");
                string after = InForce("lord_bard");
                _check(after != before, "lieutenant.starts-said: its line among the orders in force shows the change (" + before + " / " + after + ")");
                AnHour();
                Held still = Adjusts("\"relief_ratio\": 2");
                _check(still.Is("besiege") && Same(still.Now(Pull), 0), "lieutenant.starts-unnamed: switched off, it stays off when another number is changed (" + Now(still) + ")");
                Asks(Siege());
                AnHour();
                Adjusts("\"pull_back\": 0");
                Held same = Again(Siege());
                _check(Same(same.Now(Pull), 0) && Same(same.Now(Food), FoodStart), "besiege.given-again: the very same order given again changes nothing of a run that goes on, a zero set since included, as before (" + Now(same) + ")");
                // an adjust starts nothing, whatever the order was
                Asks(Siege("\"withdraw_on_relief\": 0, \"food_home\": 0"));
                AnHour();
                Held none = Adjusts("\"relief_ratio\": 2");
                _check(none.Is("besiege") && Off(none.Now(Pull)) && Off(none.Now(Food)) && !Gives(none.Said, PullStart), "lieutenant.starts-whose: new numbers for an order under way bring no starting ones along (" + Now(none) + ")");
                Theirs("player_k", Siege());
                AnHour();
                none = Adjusts("\"storm\": 1");
                _check(none.Is("besiege") && Off(none.Now(Pull)) && Off(none.Now(Food)), "lieutenant.starts-whose: nor do they for an order that had none (" + Now(none) + ")");
            }

            // ---------- saves ----------

            private const double At = 112000;
            private int _saves;

            /// <summary>The game is saved as it stands: the save's name.</summary>
            private string Saved()
            {
                string name = "save-" + ++_saves;
                bool was = Bridge.Running;
                Bridge.Running = true;
                try { CarryOn.OnSaved(name, SaveMoment.Take()); }
                finally { Bridge.Running = was; }
                Quiet();
                OnHelper(() => { Files.FlushAll(); return 0; });
                return name;
            }

            private static string FileOf(string save) => CarryOn.FileFor(Paths.Data(Bridge.CampaignId), save);

            private static readonly string[] Newer = { Pull, Food, Stand, "near_hours", "ask_hours" };

            private static void Only(JObject of, ICollection<string> known) { foreach (JProperty p in of.Properties().Where(p => !known.Contains(p.Name)).ToList()) p.Remove(); }

            /// <summary>The save's file as the code from before wrote it: without the new options, by the order's older definition, and with none of the new fields.</summary>
            private static void Age(string save, Action<JObject> also = null)
            {
                JObject o = JObject.Parse(File.ReadAllText(FileOf(save)));
                Only(o, new[] { "type", "save", "hours", "date", "load", "wall", "wall_utc", "orders", "marching", "wages", "watches", "pokes", "answered", "lieutenant_waiting", "waiting", "garrison_plans" });
                foreach (JObject e in ((JArray)o["orders"]).OfType<JObject>())
                {
                    var tool = (JObject)e["tool"];
                    Only(tool, OfRuns);
                    Only((JObject)tool["order"], OfOrders);
                    foreach (JToken numbers in new[] { tool["settings"], tool["order"]["settings"], e["hand"]["settings"] }) foreach (string k in Newer) (numbers as JObject)?.Remove(k);
                    if ((string)tool["def"]["name"] == "besiege")
                    {
                        tool["def"]["json"] = OldBesiege;
                        var had = new HashSet<string>(((JObject)JObject.Parse(OldBesiege)["init"]).Properties().Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
                        foreach (JProperty p in ((JObject)tool["memory"]).Properties().Where(p => !had.Contains(p.Name) && p.Name != "(changed)" && p.Name != "(hours aside)").ToList()) p.Remove();
                    }
                    also?.Invoke(e);
                }
                File.WriteAllText(FileOf(save), o.ToString(Newtonsoft.Json.Formatting.None));
            }

            /// <summary>That save is loaded: what was in force before it is gone, and its orders are carried on.</summary>
            private void Loaded(string save)
            {
                Anew();
                Load();
                CarryOn.AtLoad(save, At);
                Quiet();
                OnHelper(() => 0);
                Quiet();
            }

            private void OverASave()
            {
                ZeroSaid zero = InLines();
                Asks(Siege());
                AnHour();
                Loaded(Saved());
                Has("lieutenant.starts-said", "a siege with the starting numbers, saved and loaded, still has them", HeldBy("lord_bard"), PullStart, FoodStart);
                string line = InForce("lord_bard");
                _check(Tells(zero, line, Pull, Food), "lieutenant.starts-said: and its line among the orders in force still says which they are (" + line + ")");
                Asks(Siege("\"pull_back\": 0"));
                AnHour();
                Loaded(Saved());
                Has("lieutenant.starts-unnamed", "one with a zero, saved and loaded, stays without a limit", HeldBy("lord_bard"), 0, FoodStart);
                Asks(Then(Ride, Next()));
                AnHour();
                Loaded(Saved());
                Has("lieutenant.starts-whose", "a siege that is to come next, saved with the ride before it: when it starts after the load", GoesOn(), PullStart, FoodStart);
            }

            private void FromBefore()
            {
                foreach (var (what, rest) in new[] { ("without a number", ""), ("with withdraw_on_relief 1.5", "\"withdraw_on_relief\": 1.5") })
                {
                    Theirs("player_k", Siege(rest));   // no other way gives one without our numbers
                    AnHour();
                    string save = Saved();
                    Age(save);
                    Loaded(save);
                    Held got = HeldBy("lord_bard");
                    _check(got.Is("besiege") && Off(got.Now(Pull)) && Off(got.Now(Food)) && Off(got.Named(Pull)) && (rest.Length == 0 ? Off(got.Now(Withdraw)) : Same(got.Now(Withdraw), 1.5)), "orders.older-version: a siege " + what + " out of a save from before goes on as it was given, without our numbers (" + got + ")");
                    string line = InForce("lord_bard");
                    _check(line.Contains(Morgul) && !Gives(line, PullStart), "lieutenant.starts-said: and nothing is said of them in its line (" + line + ")");
                }
                Held kept = Adjusts("\"relief_ratio\": 2");
                _check(kept.Is("besiege") && Off(kept.Now(Pull)) && Off(kept.Now(Food)), "lieutenant.starts-whose: nor are they put in when my lieutenant changes another of its numbers (" + Now(kept) + ")");
                Theirs("player_k", Then(Ride, Next()));
                AnHour();
                string before = Saved();
                Age(before);
                Loaded(before);
                Held next = GoesOn();
                _check(next.Is("besiege") && Off(next.Now(Pull)) && Off(next.Now(Food)), "orders.older-version: a siege that is to come next in an order out of a save from before starts as it was given then, without our numbers (" + next + ")");
                // given again by my lieutenant, it goes by today's rules: its order names the limit, whether the run is the old one or a new one
                Theirs("player_k", Siege());
                AnHour();
                string old = Saved();
                Age(old);
                Loaded(old);
                Held anew = Again(Siege("\"relief_ratio\": 2"));
                _check(Carried(anew.Said) && Same(anew.Named(Pull), PullStart), "lieutenant.old-sieges: a siege out of a save from before, ordered anew by my lieutenant, starts with the limit (" + anew + ")");
            }

            // ---------- lieutenant.old-sieges ----------

            /// <summary>The sieges told of with my words (none: the message says nothing of any).</summary>
            private static List<string> Told(JObject chat) => chat?["sieges_without_limit"] is JArray a ? a.Select(x => (string)x).ToList() : new List<string>();
            private static string Show(List<string> told) => told.Count == 0 ? "told of none" : told.Count + ": " + string.Join(" / ", told);

            private JObject Words(string words) { JObject chat = LetterTo(words); int n = Number(chat); if (n > 0) { Answer(n); Clock(); Heard(); } return chat; }

            /// <summary>He stands in his camp there, in the save.</summary>
            private static void Camped(JObject e)
            {
                var tool = (JObject)e["tool"];
                if ((string)tool["def"]["name"] != "besiege") return;
                tool["state"] = "siege";
                tool["memory"]["stood"] = 1;
                tool["memory"]["camp_at"] = At - 30;
                tool["memory"]["mustered"] = 1;
            }

            private string OldSave(params string[] orders)
            {
                Anew();
                foreach (string o in orders) Theirs(o.Contains("lord_ufthak") ? "mordor" : "player_k", o, false);
                AnHour();
                if (orders.Any(o => o.Contains("lord_ufthak"))) AnHour("mordor");
                string save = Saved();
                Age(save, Camped);
                return save;
            }

            private void OldSieges()
            {
                _check(Starts.TellsSieges, "contract: there is a CarryOn.SiegesWithoutLimit()");
                Loaded(OldSave(Siege()));
                List<string> first = Told(Words("Good morning.")), second = Told(Words("And now?"));
                _check(first.Count == 1 && first[0].Contains(Morgul), "lieutenant.old-sieges: a save from before, with a siege under way that has no limit: my lieutenant is told of it with my next words, one line that names the place (" + Show(first) + ")");
                _check(second.Count == 0, "lieutenant.old-sieges: and not again with my words after that (" + Show(second) + ")");
                AnHour();
                Loaded(Saved());
                List<string> then = Told(Words("Here I am again."));
                _check(HeldBy("lord_bard").Is("besiege") && then.Count == 0, "lieutenant.old-sieges: saved and loaded again, that siege still under way: not told a second time (" + Show(then) + ")");
                // one of today's with a zero, after that first load
                Again(Siege("\"pull_back\": 0, \"withdraw_on_relief\": 0", "lord_nar", Ungol));
                AnHour();
                Loaded(Saved());
                then = Told(Words("Once more."));
                _check(HeldBy("lord_nar").Is("besiege") && then.Count == 0, "lieutenant.old-sieges: nor of a siege ordered since with a zero (" + Show(then) + ")");
                // asked itself, without my words
                Loaded(OldSave(Siege()));
                List<string> once = Starts.Sieges() ?? new List<string>();
                _check(once.Count == 1 && once[0].Contains(Morgul), "contract: CarryOn.SiegesWithoutLimit() has a line for that siege (" + Show(once) + ")");
            }

            private void WhichSieges()
            {
                List<string> Of(string what, Action<JObject> also, params string[] orders)
                {
                    string save = OldSave(orders);
                    if (also != null) Age(save, also);
                    Loaded(save);
                    int held = OnHelper(() => Runner.All().Count);
                    if (held != orders.Length) _check(false, "contract: " + what + ": the save's orders are carried on (" + held + " of " + orders.Length + ")");
                    return Told(LetterTo("Good morning."));
                }
                List<string> told = Of("no siege", null, Ride, Order("lord_nar", "defend", "", Far));
                _check(told.Count == 0, "contract, sieges_without_limit: no siege under way: none (" + Show(told) + ")");
                told = Of("nothing at all", null);
                _check(told.Count == 0, "contract, sieges_without_limit: nobody holds an order: none (" + Show(told) + ")");
                told = Of("one with a limit", null, Siege("\"withdraw_on_relief\": 1.5"));
                _check(told.Count == 0, "lieutenant.old-sieges: a siege that has a limit, withdraw_on_relief 1.5, isn't named (" + Show(told) + ")");
                told = Of("two sieges", null, Siege(), Siege("\"withdraw_on_relief\": 1.5", "lord_nar", Ungol));
                _check(told.Count == 1 && told[0].Contains(Morgul) && !told[0].Contains(Ungol), "lieutenant.old-sieges: two sieges, one with a limit: only the other is named (" + Show(told) + ")");
                told = Of("two without", null, Siege(), Siege("", "lord_nar", Ungol));
                _check(told.Count == 2 && told.Any(l => l.Contains(Morgul)) && told.Any(l => l.Contains(Ungol)), "lieutenant.old-sieges: two sieges without a limit: a line for each (" + Show(told) + ")");
                told = Of("another realm's", null, Order("lord_ufthak", "besiege", "", Mine));
                _check(told.Count == 0, "lieutenant.old-sieges: a siege another realm's agent has under way is never named (" + Show(told) + ")");
                told = Of("ours and another realm's", null, Siege(), Order("lord_ufthak", "besiege", "", Mine));
                _check(told.Count == 1 && told[0].Contains(Morgul) && !told[0].Contains(Mine), "lieutenant.old-sieges: beside one of ours neither (" + Show(told) + ")");
                told = Of("one that is over", e =>
                {
                    var tool = (JObject)e["tool"];
                    tool["state"] = "out";
                    tool["finished"] = true;
                    tool["next"] = JObject.Parse("{\"do\": \"defend\", \"at\": \"castle_mine\"}");
                    tool["on_guard"] = true;
                }, Siege());
                _check(told.Count == 0, "lieutenant.old-sieges: a siege that has been lifted isn't under way any more (" + Show(told) + ")");
            }

            // ---------- as before ----------

            /// <summary>Marks taken from the code as it was: the first letters of the fingerprint of what each of these orders came to ("facts": the order itself; "words": what was said).</summary>
            private static readonly Dictionary<string, string> Marks = new Dictionary<string, string>
            {
                ["facts/goto"] = "91fc91afeec7",
                ["words/goto"] = "8c2c557a4bea",
                ["facts/hold"] = "ac6f3faa51a2",
                ["words/hold"] = "7a93f36976cf",
                ["facts/defend"] = "4bfae8518dbe",
                ["words/defend"] = "8dbfe3943dd8",
                ["facts/garrison"] = "972106c9aaad",
                ["words/garrison"] = "42cf465e8330",
                ["facts/relieve"] = "922053eaa62c",
                ["words/relieve"] = "9d6d5576f544",
                ["facts/relieve with numbers"] = "ecef3ed4208c",
                ["words/relieve with numbers"] = "669b334d734d",
                ["facts/engage"] = "3883013dd984",
                ["words/engage"] = "d951809fe7b6",
                ["facts/hunt"] = "98300a33bb3d",
                ["words/hunt"] = "6cf6f9cba8be",
                ["facts/shadow"] = "8a29561fb8cf",
                ["words/shadow"] = "ddcde996bd3e",
                ["facts/follow"] = "b39ac4226f41",
                ["words/follow"] = "e6f8e9b0c246",
                ["facts/reserve"] = "994ffd491096",
                ["words/reserve"] = "802f95ff8a9b",
                ["facts/harass"] = "4628b44d16dd",
                ["words/harass"] = "3dad2245ec76",
                ["facts/patrol"] = "ed9062ae4e35",
                ["words/patrol"] = "6a26aaf3717a",
                ["facts/rest"] = "b7d5a651b542",
                ["words/rest"] = "e7144f1008ea",
                ["facts/screen"] = "f6e5f0122bf4",
                ["words/screen"] = "c79ef5109520",
                ["facts/watch"] = "12d42259b4dc",
                ["words/watch"] = "3d19cd714adf",
                ["facts/supply"] = "d4df0e19e345",
                ["words/supply"] = "b97307767416",
                ["facts/sell"] = "8a8c5d480f1a",
                ["words/sell"] = "ca25a150623e",
                ["facts/wages"] = "140bedbf9c3f",
                ["words/wages"] = "aeb52b4f1e0e",
                ["facts/ride then guard"] = "effb7d1c3d50",
                ["words/ride then guard"] = "14a242ba3d34",
                ["facts/mordor/0"] = "0d4346a9844d",
                ["words/mordor/0"] = "8c7564732431",
                ["facts/mordor/1"] = "6233ea9b890b",
                ["words/mordor/1"] = "ee835ec82b21",
                ["facts/mordor/2"] = "a2e46a74d91f",
                ["words/mordor/2"] = "1185a13250c7",
                ["facts/mordor/3"] = "b316253b7693",
                ["words/mordor/3"] = "270f02b2fe59",
                ["facts/player_k/0"] = "c769597b2d30",
                ["words/player_k/0"] = "d4c31f67d9e1",
                ["facts/player_k/1"] = "eb4cf11ab71a",
                ["words/player_k/1"] = "388f4f527309",
                ["facts/player_k/2"] = "0c3e86d9c236",
                ["words/player_k/2"] = "9453d95f18ec",
                ["facts/player_k/3"] = "c5efc049a86d",
                ["words/player_k/3"] = "e140fb34af87",
                ["facts/hand/0"] = "873ef5c2910e",
                ["words/hand/0"] = "56aa7b61d730",
                ["facts/hand/1"] = "0be593e90371",
                ["words/hand/1"] = "b2aa2ec7ea2d",
                ["facts/hand/2"] = "5240bc477a93",
                ["words/hand/2"] = "513cf8a7e303",
                ["facts/hand/3"] = "16acb9d9e71b",
                ["words/hand/3"] = "8dfc40e04faf",
            };

            private static string Mark(string text)
            {
                using (var sha = System.Security.Cryptography.SHA256.Create()) return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Take(6).Select(b => b.ToString("x2")));
            }

            private void AsItWas(string entry, string name, string what, string text)
            {
                string mark = Mark(text);
                if (_only.Contains("marks")) _remark("  MARK [\"" + name + "\"] = \"" + mark + "\",");
                _check(Marks.TryGetValue(name, out string was) && was == mark, entry + ": " + what + (was == mark ? "" : " (" + (was == null ? "no mark was taken" : "it isn't what it was") + ": " + text + ")"));
            }

            /// <summary>One of the new options at the number it has for everybody: nothing the order has of its own.</summary>
            private static bool Usual(string tool, string option, double value) => Newer.Contains(option) && Library.Get(tool)?.Settings.TryGetValue(option, out SettingDef s) == true && Same(s.Default, value);

            /// <summary>The order as the runner has it, every part of it.</summary>
            private static string Facts(Held h) => h.Order == null ? "none" : h.Order.Tool + " at " + h.Order.At + " target " + h.Order.Target + " lords " + string.Join(",", h.Order.Lords) + " places " + string.Join(",", h.Order.Places) + " numbers " + Listed(h.Order.Settings) + " now "
                + Listed((h.Live ?? new Dictionary<string, double>()).Where(kv => !Usual(h.Order.Tool, kv.Key, kv.Value))) + " then " + h.Order.Then?.ToString(Newtonsoft.Json.Formatting.None) + " why " + h.Order.Why + " source " + h.Order.Source;

            /// <summary>The game's word on it and its line in force.</summary>
            private string Said(Held h, string lord, string realm)
            {
                if (h.Order == null) return h.Said;
                AnHour(realm);
                return h.Said + "\nin force: " + InForce(lord, realm);
            }

            private void AsBefore()
            {
                // every order of my lieutenant's that isn't a siege or a gathering: the order, the answer to it with its line in force, and its line in a proposal
                foreach (var (name, order) in new[]
                {
                    ("goto", Ride), ("hold", "{\"lord\": \"lord_bard\", \"do\": \"hold\"}"), ("defend", Order("lord_bard", "defend", "\"days\": 4, \"lords\": [\"lord_brand\"]", Mine)), ("garrison", Order("lord_bard", "garrison", "", Mine)),
                    ("relieve", Order("lord_bard", "relieve", "", Mine)), ("relieve with numbers", Order("lord_bard", "relieve", "\"strike_at\": 1.5, \"wait_hours\": 24", Mine)), ("engage", "{\"lord\": \"lord_bard\", \"do\": \"engage\", \"target\": \"lord_ufthak\", \"give_up_odds\": 2}"),
                    ("hunt", "{\"lord\": \"lord_bard\", \"do\": \"hunt\", \"target\": \"lord_ufthak\"}"), ("shadow", "{\"lord\": \"lord_bard\", \"do\": \"shadow\", \"target\": \"lord_ufthak\", \"keep\": 10}"), ("follow", "{\"lord\": \"lord_bard\", \"do\": \"follow\", \"target\": \"lord_brand\"}"),
                    ("reserve", "{\"lord\": \"lord_bard\", \"do\": \"reserve\", \"target\": \"lord_brand\"}"), ("harass", Order("lord_bard", "harass", "\"places\": [\"castle_mine\"], \"raids\": 0")), ("patrol", Order("lord_bard", "patrol", "", Mine)), ("rest", Order("lord_bard", "rest", "", Mine)),
                    ("screen", Order("lord_bard", "screen", "", Mine)), ("watch", Order("lord_bard", "watch", "", Mine)), ("supply", Order("lord_bard", "supply", "", Mine)), ("sell", Order("lord_bard", "sell", "", Mine)), ("wages", "{\"lord\": \"lord_bard\", \"do\": \"wages\", \"cap\": 3000}"),
                    ("ride then guard", Then(Ride, "{\"do\": \"defend\", \"at\": \"castle_far\", \"days\": 3}"))
                })
                {
                    Held got = Asks(order);
                    AsItWas("lieutenant.starts-whose", "facts/" + name, "my lieutenant's " + name + " is the order it was, part for part", Facts(got));
                    AsItWas("lieutenant.starts-whose", "words/" + name, "the answer to it and its line in force too, with nothing said of our numbers", Said(got, "lord_bard", "player_k") + "\nproposed: " + Shown(order));
                }
                // sieges and gatherings of everybody else, some hundred by chance, in groups
                var dice = new Random(1229);
                (string Name, double Most)[] numbers = { ("wait_hours", 96), ("relief_ratio", 5), ("relief_radius", 50), ("storm", 3), ("engines", 2), ("storm_guard", 0.9), ("storm_on_relief", 10), (Withdraw, 10), ("relief_hours", 96), ("storm_ratio", 20) };
                foreach (string whose in new[] { "mordor", "player_k", "hand" })
                    for (int group = 0; group < 4; group++)
                    {
                        StringBuilder facts = new StringBuilder(), words = new StringBuilder();
                        for (int i = 0; i < 8; i++)
                        {
                            string lord = whose == "mordor" ? "lord_ufthak" : "lord_bard", at = whose == "mordor" ? Mine : dice.Next(2) == 0 ? Morgul : Ungol, realm = whose == "hand" ? "player_k" : whose;
                            bool army = whose == "player_k" && dice.Next(4) == 0;
                            var with = numbers.Where(x => dice.Next(4) == 0 && (!army || x.Name == "wait_hours")).Select(x => (x.Name, Value: dice.Next(4) == 0 ? 0 : Math.Round(dice.NextDouble() * x.Most, x.Most > 20 ? 0 : 2))).ToList();
                            Held got;
                            if (whose == "hand")
                            {
                                Anew();
                                string said = Orders.Give(new[] { lord, "besiege", at }.Concat(with.Select(x => x.Name + "=" + N(x.Value))).ToList());
                                Clock();
                                got = HeldBy(lord, said);
                            }
                            else
                            {
                                string rest = string.Join(", ", with.Select(x => "\"" + x.Name + "\": " + N(x.Value)));
                                string order = army ? Gathers(rest) : Order(lord, "besiege", rest, at);
                                if (dice.Next(3) == 0) order = Then(order, "{\"do\": \"goto\", \"at\": \"" + (whose == "mordor" ? Morgul : Far) + "\"}");
                                got = Theirs(whose, order);
                            }
                            facts.Append(Facts(got)).Append('\n');
                            words.Append(Said(got, lord, realm)).Append('\n');
                        }
                        string of = "eight sieges and gatherings of " + (whose == "mordor" ? "another realm's agent" : whose == "hand" ? "mine from the console" : "another agent of my realm") + ", by chance (" + (group + 1) + ")";
                        AsItWas("orders without the new options", "facts/" + whose + "/" + group, of + ", are the orders they were, part for part", facts.ToString());
                        AsItWas("orders without the new options", "words/" + whose + "/" + group, of + ": the answers and the lines in force are what they were", words.ToString());
                    }
            }

            // ---------- the siege order as it was ----------

            private static string _old;
            private static string OldBesiege => _old ?? (_old = Unpacked(PackedBesiege));

            private static string Unpacked(string packed)
            {
                using (var from = new DeflateStream(new MemoryStream(Convert.FromBase64String(packed)), CompressionMode.Decompress))
                using (var text = new StreamReader(from, Encoding.UTF8)) return text.ReadToEnd();
            }

            /// <summary>What an order and a run had in a save's file before.</summary>
            private static readonly HashSet<string> OfOrders = new HashSet<string>
            {
                "tool", "lord", "lord_name", "party", "at", "target", "why", "source", "words", "by_itself", "realm", "lords", "places", "settings", "then", "poke"
            };
            private static readonly HashSet<string> OfRuns = new HashSet<string>
            {
                "id", "owner", "realm", "def", "order", "settings", "memory", "finished", "stand", "going_back", "guard_due", "next", "on_guard", "nowhere", "guard_refused", "guard_from", "from_camp", "shelter_reach", "shelter_floor", "supply_best",
                "supply_best_at", "food_bought", "hungry_since", "hungry_men", "hungry_told", "raid_told", "detour_until", "detour_tried", "detour_x", "detour_y", "close_on", "struck", "close_since", "state", "state_since", "started", "move_since", "current",
                "pending", "shelter", "shelter_from", "supply_at", "running", "aside_since", "relief_of", "relief_target", "siege_left", "sally", "steps", "last_step", "still_x", "still_y", "still_since", "stall_told", "call_back_day", "day_call_backs",
                "slow_hours", "held", "idle_at", "idle_since", "food_start_items", "food_start_days", "camp_food_told"
            };

            /// <summary>besiege.json before the safer orders, packed.</summary>
            private const string PackedBesiege =
                "7V1bbytHcn5fYP9DR0BwOPZYkeRLsqR9gF0kSPKweckCwSIwiBHZJGdFzmhnhocmBP331FdVfZsZUtQ5Rxsba8Cwxbl0V9f166rq8dNvf2PMVVfX26upubq3bWnX9irnqw9ltcRVviuXivt63+HaH4tmsbGtqStTVMZWdnc0i6LtttbUjenqQ5WbQ1F2rals0ZiyMytc31hTFTu7NNu6WbamXJljvTfr8oOlYY" +
                "45HqiMUkG3u2vznzTEotg9mvt9uaVX7o88Cj9hlk253Zp9tbVtyyMtNnXdEgn0SHMo6a+JrdZlZdtsarrG3u+JaBpwVTZtl5td0bZES1mZxra2YSKWpqm3W7pKC6V1rC2Gyk1B6zjQai2vwxaLDZFR0KqK7bZ1dNO0WLptWh4IdDbFzkwOuItfm/2OuPW4LY62MUu7shWtCDfo0sKCkEd6ua54QKyj2h5Nseqs" +
                "sI7IxrViTQ9l1+ZPGzB7STfrFd8Hn961ZmuLJY+/KJciItxURnjK2q5udjP+0w9CMhDesXxwjyYM4xAxvBSspNy1drsyh7LbLJvi0Ao5axKueSwXD7IsoYS4B+bhVfuBxi5k9L/UZdVCW+ipD7b1K5iFSQpSn1plzUQyY3gWWicpmVnUO2LpyHJ5edfmz0EpDpvaPyQSqeUpM+H/kIqQcpFUiv22o2FIICzRA4" +
                "mYHmxsxxpfgCWYelKsC1pBN5Ssl6Mptm0tjOPxNmUb5NBAi7eWri9ZKKt63yQipknpes43wWcZKFKwgtWLRxZ9wZiwky6bGTW3MV5Bne8LlrijhqcqqzXTzsqICbDqat2prsPAWkt2Q0NX9X29PIJzBeyGZtrBYjLhOC+bH2VGexv3yiZybOy2tCsZfFc8sMWrSAqVgLejsUed8k3xo1h0Tvg7EQn4iQGtKNcu" +
                "5xdg1/BMWCxs+YjHiqolrl6b34uvWZAsRVeFmntLT5J90gyPjX0smqIr68rpAjmFScTqZr+1xIf/wcoLP8B6T0PWhxw+T5lHU1miqd5vyR+S7ySzIJpsVe/XG3EzRMFRjEUtnEWDOWyx3bEg2GrFZvki1Jw0QfyrjL0q15uOvepS1iCeB1o0KcCMRtQLYmK16kh9oQJ8dTBtlsNyGvaBJYmYqKzMqql3PPaqaK" +
                "CL3SAaOPMmucCP41kVNU25gBtlAu6LxQPGF0vNVQvMsjiSn+/Krbr5ooJLIM4rY1ir3rkhSfUg31Yte0482dq5UD+j0ZiOjuggUXR9P2DuMlO0D21kt5EGwiftrKrpvK7mch2q09IijsIJvHDgNamd8kNEX9F1WCA7FrJHWlrkRJisQq2AXmynhuwInNLJyWhJqJbkKe6VhYy3rDprqASMjvxKGLEEWxAoSad2" +
                "xBbIAtfgVhEuRFVI1mT73yWaBmWlH0dW9F2N8cUs5B2RNXRwJYHEGSR7l1JJRSxNOClaULCw6qW5Y0vlSCCqQfpHIYF4sikowtRq9dBeFrC4pBm4JMSQcSGSBFgQ1h+7jQUbg+itUwEOcMWWLpI97iywQX8dWHLJy5RADHHsgH5AMH7AmZAeNS7ysClrvIBueV3IyTd3MSoKfIaWeNjTVzli5J5DXNnN+Em1Cb" +
                "HrokuZyq4mdz5GY2vZTb0WCjck+jr/1O2bivWurIhiRIeOjXffsdOIlkC8hd23CFeYvuY4iiWRS5kp64EjdIjwZEyoj9BmvS/IvTkWiwKAmQuivCFU8e/lBwnVihoQxZ3AxEgQsqDPQaI5VvJg7WMLnIL7iA/EuHUtAMHZKB5lJ0coQ2SKp+gHhMQmzfq0LUnyS6ADlndPyWvSwam3RxkHLAcnObhA1kOPKGIo" +
                "2+pd50S/TIgUziiVwJ8/dYrUlvQEXkPw7fKA6JhYF7foViveRQknuBbDvTUzVh7Qp8El/BYsF8tH/Sj/yJyZyhNQiZrndOCKhpkUkcui5dZZ7JVku0DeaMGRuWebXkk06jodlWBGWtYLoXoDKszxSHcIh7ppJTwcIM9jK55sR4EEjncqIB5mACSAN0JYJDPaAE01xKOWwywwIJaNZzlEKTwqH/ht3ScE02UnIK" +
                "50ByURTzPxPDjyaBrtfLBghU4ROvlQOH38Vi2hX8CfBDH+DStgNmIK4mGlaoqnRZ8X25pmmJCMP5SEwaFxnaDBR/gdv5lx/opIXjc0kFABxzwDgKItXtGQPBsxnQOvBggMXpxu525kHpV3QxL4OluRea2IGww72YNKNAew3wLLQgNIBR8t0X53/S9uO7evMPB8ta1rNrObnIO12w011mKYdsZxScZYAWPiIiKS" +
                "VwRaWsGecktI19HJFJGIQC9DAmF2iVC7eCBgsTR7QATz9Y1O46Bp67ZiCFAwb7VjLAgADsZXY0QWMFRHfJnzVj66adzL3YJliynihIb6mMxmcW3+m34uNozRoVorMrLlX/atgyJiqDcZSBE4a5cBwfEzFD5ZH6bG70jZ0GAT3pYj1OotTvcg5HrFUBm5qHlC2NeaHmAYN4dSI0cgZi5QgbWB0IcNCQHEe3LjDo" +
                "fDdJ0KR/vuhgUYAeMOrrqDEkx4UHZg4jjKndoWqfAB4mcAwT64hx5Y5OqhGIjwDEUbHmY2apyh5YJKMd6NDYBKI34IHcG96t4V7g+rc0GDxolVKbrDqQ2ePgJ7eUBFkLh4gEBLBBLGwctMbIZIDXixFAxil0wYPOhsEI/7GH3FejxEU97p+ogtICVRoNG9DUNy2VC0kCmr1OST0H42G2zF37XRDhcSo6jwoD7k" +
                "W+cq4twJ9t+zBDpvxaU6+KE7yCLOSgjdOr1cB/hFHocVG7/um/rBImkgA9eilw4DKxBFbGsJAFRWNvDCCSEXQ9O+A5O7VJoEDdKy/pCF5pVozCO9M4mivoCLzOXzOm+ocxq108usKFdIme2tXHE8potPuECXoERzdmF08X/vvsnhon/3XW6uNmR9LO+uVnR8Ogd49WOu44l2zXlvjRFvr2m8m+u73Hybi2uRcO" +
                "l91wn/4r2mDrcs9yzlMZcj4Yzg6kFhFk0ydEIOl5RA/gRt4WjUVajaRIkSjvOD3VlZxRCtPkz1duxHygY4ReZPt0yyASuDy87VIke3nJGthh2nRJSzu81sRBZgHguDZPA1SeJGxcsSZUpbL1V5KQedu+KRDBj+g1iBfARjiB7vZaHM+Q+S4eR1RmSwfWP6r1m56N9XcRbPe62p+Vp4rtm7TD3Di0m8mXl1blb3" +
                "Yr0kdN5P9VXqruKUH5xPey7X57Nvs5D0cy/f5dFyRrLMPvc3Mzens6STZBf+7lQ+i6RD2BaMuuc8OMMtUXtiEoxeEjrb8sEyLOQwqHAgAqr0ckhXBHztYAlrPG8r2X5DopsmoCfg/BCtMEIbKbjAJXoDf4AQAQY+hslmJ3qP94Cr/XZLbvXWpZ2I5zVStCrlMT7kiq18DGGBJznTNGGarl7ACwbggZWBCStmBA" +
                "N1L6OQYJBS9QCxl3Ii4z9iDcFclDC2VzaYO7VWb+6SCtfIHi9mSnxJLain4GP1E3aLG7tNSyitRrwV7axaZH8myE/C7pFWbYmCTmpGmDh6M9OQH80DBjIE0woLjHikPJO4Nc/ad4OSR6xrvp7DNjNW1ZlFVR1hxGep7Yj9w/SJR7d5Lzc29AnZiD1jS9PZ9ZE2dh0zpBXilacMULZY3EAYue7dTnAKEkL5RrcY" +
                "GdRTqg6b8eVXyG8R2i4Z3WGQHDnLZEtLWO5xqgHrr3uMLvWWoLhB5NBdQhLEl2/g7GMHeDs10GWJwEFHGGBE+he2JUdmTaopk2+IFcwvzq23j3UX0QHuB+u5HVCQf0S4mHCu1e0uXS6sDUk2eefYOtHEKvCO1JNMjQRDi1hK1ogcra1c7VKTavcMUbjMeTsSXNa1pKO8jXpPGxiZR5yjgO1Yp+ml4sGqw+b1tW" +
                "I6RwHlZ+NdrilLUaJKgP64OkHTkbbrUdbDA/OBm/tnJyhhc6woqcfeyXZ54LZ5VxCWL77S+eM68VJGEr2S+D263Cf0yKflGNfIsofV6jzWpnSdosqdU4IWkXyqkZVE3p2OU33IFED0jcSBmwGHHECKnY+PXO8CoC2jjEUfAfecyISolS3vgB7eVTI913ffMkk3178jmnr7Ts3GyhVYILj9tWqQlI6jtCLKMJNe" +
                "UMymkneJ8meSkR4W4sS02Q2EnYTbSBxfzksCmZxISbqq3j12AS3vO3QrjHR8DyVwbOf8lZRlNpCq7EpLLLL6Oac0L09CTs0vKQnJWIhk1ZAD1cuaKNAwvCuXX8H6N4Qxv/LWwipE9tkRds4cboszFoOs5myQ0ZSUDWdtPkNyk6sY53ObaLJ5RW4TOYzPm9vMrsnxt5zeVK8iWShaaN+RRJXcyL2RJ7lJ4es0zW" +
                "T+Wn9/w/p7GMpliWYhwiC3Qu8+VIIRB6tRF3vfSGK75W1aL58ihVNJlbDmOZIDxRBXu+csbCQMgq8pHbknRGTrc4qQmSYjLyBIdC1OmGp2MexUXe22k12PHcZoH7OCIt8iTo9uT32evl8cPh2mJuQiNI8jBfZ7S64uO5vkYvO7PM2FgA9GZpJnduX+NORGifR7K+kfYOBhkTEIWKuCaQB/ccFjcTmpDSZlzJMu" +
                "JxKUS6WflBUqwwHh5RrvGGtznlMrv5qalVwM22XrDLM9UwceVIE/Wfjnpexq/Ylop4NWk6gjLZniRnJgI80lI1lOLiYV1UCGihvK5VKdFyd6vQPWPVPEg0Mw15nXQFWFQZPOf0FLE+1EEFOXEToWYj2d9lopQnNEJfs8+GDd8gKVSn+HpjhJD4j4QV7VZ81vQtI8WpIzTkmswjUB8KEeNMXjJ6GgrwUFQHgS3p" +
                "6swp0zsMuFIxjCocVIRkhZtL2KmbynuQ0FDjpX1FPXZh62epc9nusfLOmTYW4eYvEaGNrlcaKqWtVyvJQi6c5q2oHReHBeUUIfm4Y4hdXYCOxx7oaxK5cwe5542G6Iklu13933OislCcQCFRHQZGrgyjltqKyO2oSFNBrx7upHKOyz1H5oO4Ey0ZPTXjTOoWx0c5VDoyloppfYmtr0mlgixd7oxdV+jWzLFVIH" +
                "uIJMor9NqIiAqv+JZc+lWvXVrXvYX7iRZwBFR6953y2DwWvPYacxeXVELLnKlHxxBTp2fCV5CoW7+BmkG1CG9xeAhpfRO8pgbr/BFTaLK3+xs3G9TW7S76gNn69Bj0kfn4ruGZMsa2Yq7LvQgp4EMwLE8DnugsFIJXMFoicomski+Ao5Dvx6rB9YRhicraF4QLlfVaM3DDAAmSU5e3vZaGFb4Q4RvGvZmT7t7P" +
                "M7l6KW2p12Wp2aW+qo7xGEKmnrDMVyd4WWOechQZ3GWJZY9N7BvP/BX/7S3IZFSAU3XsaffGqHSOQ1YSsqz52iU/Ta/PCDzjiEGOZ7d0/tTdoPiOY8dXQZSN0VP01uc07aTpL15XyL7cbBNneZ9Cq+lpvvMroO/5U8mkUSVM3kQjD7gmCft6TGgSe/965uFeDi00sreR5ptyDnCZ7mPrsfN3I8vcmCn12XGvQv" +
                "afMApuF8H5znjH+GPo8RGd54TMAOW7tmye/EfapxVwVhEwWLHDqnnmf1aoxfJ9WL3bquMRIfe6I3MR1o8hk9iXwivP/zOAl9O5wECrDHjifPLpvs5tRUslpvfxz25s2+4pzZe3MrycZ4xjMT+rhxi+nMj35Kx/HUXbtzB+yc2WFABZ4YQcwZ9U3IFARQTPSypOyWuKF/ZsHLA9j86uJ/bi5+6A5OE81+LNlGvY" +
                "fz0CuROcfPDALBP71tHMglhzWvl0tWIo48I8vkmrwDV33PIAYRGU8Cw9Iowv53rO8NIphe3tpPGvXEmeQJ4UHzxS+U29nzP/oUwlvHP5/CHRHv5Gl48TnT3Qm2wW4PXHR6TiA6kyFpVhL5tfkP2zsbetnxBxY1Df8ZQ+XfpZleCAvc7oW5UuuZHxelJID6qxCkkoY5k0fDdHq4OHiAeIN0eypgS4QuqznviHhJ" +
                "ofNwOHbiQrTR9Sm88awbXR+CZy7+Rmt4Zm8/GpZRNLg2f/DKQeHk+tVL+qyIa+BX3xRynZvtbTDXYMbToEuUIMVcaewI0En9za975F84gMIVcg6ae5TKEOeKzPf6Tk/7xlf5d+jgtY22xwg9BPsPP6D1Sw9Az1nmOFyi/EwrsSFjMQnpQB8hJqow0a0vzd03kSfYV1JQpE0OzYLHv4qezrJEqu/dXHxBxM7E03" +
                "yrYtvaPo3uJprZz8SiNJHJjjNS439lXiUfF3AKPR1WmeOisnTQKgoVsjbOl2QuGvWL0ucr0U/a5AOKMczzRxWEdZQVRz2GfkKpH3yxkcH1eO5qJSW70SJyqA2LVhFT4sNJsbLchgPXUVX4mNRdpU40Wgom+n2PmHpwpNH4wOYfkUBHd9yyZjNvN3XTRW0Ak16X0/22PrRyWki+buGS/FFXk6TVM99mvHNzELNE" +
                "wOoEZnyM8sOw9QZ9YaHxGuuCP9KDHr49xbeXaHmBe1ChSDTIUvpjlsUxk+IbuX9a4soefPOhxWHZP2OH4MpT5CPMX/ck+bLmttuDa3pEHstxRJi+rq//Fj5C4vwkqg8MnER87wIvET3+CW5CRuG7tCRXjjjhJ3rVjZ+1o4haIVre2r3QazJwLPmr2llONqao2qeeKJTAp27iIIjnz+Nr7t7O13x+W0txTYRizm" +
                "hjVBeDJsalrJO7j1CFCqBoYDY805wfTXHqgIS0qNXL4zhnK5EE3wPyvQZgp5xB6gQYsqkPPvkTjuFLwr136Gj0s0bRt4oEFa/dVwT8MX3UaYWccKZKM/b+6yE6B58eiYhmOvjQYvhWkjtuJ2eaVvyFHDn0wE1njrqzXy5KPkr0kdh4HAl7qTo36258KQ58gErNF3RDq0sXQ9Y3AdKvo+DVANndS5Ggr0xLnmlO" +
                "8uLjkZNsmKXsF3XcNsed5r0vmullPTtvnKz8RE6OJSFfNeSzO6ygvVI+0ziWVfRJxZGzlME5v/AdG9j+igHbTPtFoi/WcMcFTEa7bTLOSyZf75Ak61AJHErIzfAe1pU9n/qQx2dKXY6jsv75sPdh/6vwLNkDp67i52e2/S7J0xEoaS4ZKSRob7MEmfG+yvxXe73cXnuS+f8xVqWisz91Ai7e3LLEjn2+9MU9EJ" +
                "+M9CaHgzsB0GM7dHfp/oSbmHgVyWd4kid9ZNcmKBfaHaLH6nl8/4zq9xfm9vru23MAz/Vl9fuu+lufqGg32PsMOqazqbYlhiaRPqnPF30WqL+XGjuNc8nWikFa7k/PxOfbmrSBkCFaU+JEnD9WmPZkbrhjM8vT9uNXnrOYxV6Iv/wm3Sh81uJ1+sua+P6SDXHSIf2925y/pIZIrcW5YVUS6GB2iWYN2vd0L9Pv" +
                "3utryED9/DdBnNrhSBIGGdt70z7t0zbf+rGwqL0WDT3ortWjTuz3+ORSGX0bLhz1yV/uZudjTIkaOffICa7TY/dd5us0JmpvDC7Md0F6XdLd15xjT5xojbUhvPalub07t5vtNVX2Osv4nJSKaCL5Hz804ubdNySpE990MU/ykRMlWNyLPnbigzGltFRGH46JchL+S3Il5xAkUu6GR2T82a/Z+HcjJO/CFN7G3w" +
                "UafEdC+6ibh3YY+k5IdljkuKShMEYxLP4YxGhe7lU4giLMzfW3+atfir8Hk51N3CddyS+tcbxbkY8uxm2H06hpEQXgsZ7F8x+geUoefz71CZr8VW2S0ZexxroiPwHg/S2x2+ug2qX6/jmr6gMte8ui+rnJPramfnOupj62g6pf24WhyfkeHb53/iWGJk32Y5u20Y9dubiuYSClygfqYl274BzlGc98IGsTt4ot" +
                "SzywsBOO8Rz/tZqWfHRdQ8CpuBqinufNyWj5ckh8UfMujM2M9C6d7qbfX+GzZb221vBxO+GUQC9OoUgyLeq7sFXHNQnOsV3UeSHPgvpK4fhE8hfwehO5m7lNEJt466/WjT9U567FlmeJG3yO/PL83zj7U2Kirg7iUF+zS3dayHMnZ01XOOK/3HUojlCuWACB3gsk8CruDgpfXtbjC+6pbdcgl728GsuO2uUwPS" +
                "pHevnTdclHcb2N4lsp/NGpOnzQEBo15f8xAG8y5QMAbLqCxV3yDpl5+fhNlOqRblC63ueppz1lqdvyRbNE301JFjP9mIV8TBP36VTkp2S0U3bI8seUq4pVC4a81Dj0yLNjN6iOQ+cLg2pfUDouvlwyjVtEfWNQNPyqKLfRQNwlNRwmfoGYTS/w+bXf/ob++T8=";
        }
    }
}
