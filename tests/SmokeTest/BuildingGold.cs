using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using BannerlordAgents;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Buildings;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit ruler-gold, gold set aside for building (ontology/contracts/ruler-gold.md): gold.building-whole, gold.building-guarded, gold.building-rest and gold.all-or-none. Written from
        /// the entries and the contract alone. The whole way of an answer is walked on the game's own types, bare, in an application domain of its own that finds the game's DLLs in the
        /// install (read only, no game started), as LieutenantGoldTests does.
        /// </summary>
        private static void BuildingGoldTests(string channel)
        {
            AppDomain own = AppDomain.CreateDomain("gold for building", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (BuildingGoldBench)own.CreateInstanceAndUnwrap(typeof(BuildingGoldBench).Assembly.FullName, typeof(BuildingGoldBench).FullName);
                foreach (string line in bench.Run(Path.Combine(channel, "building-gold-test"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>Gold set aside for building at my holdings, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class BuildingGoldBench : MarshalByRefObject
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private readonly List<string> _lines = new List<string>();

        public string[] Run(string dir)
        {
            InstalledGame.Find();
            return Checks(dir);
        }

        private string[] Checks(string dir)
        {
            try { new Walk(dir, Check).Run(); }
            catch (Exception e) { Check(false, "contract: gold for building could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);

        private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

        private static FieldInfo Field(Type from, string name)
        {
            for (Type t = from; t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, All) ?? t.GetField("<" + name + ">k__BackingField", All);
                if (f != null) return f;
            }
            throw new MissingFieldException(from.Name, name);
        }

        private static void Put(object o, string name, object value, Type from = null)
        {
            FieldInfo f = Field(from ?? o.GetType(), name);
            f.SetValue(f.IsStatic ? null : o, value);
        }

        /// <summary>One campaign: my clan with two castles, another clan of my realm with one, and the lieutenant's answers on their way.</summary>
        private sealed class Walk
        {
            private readonly string _dir;
            private readonly Action<bool, string> _check;
            private Hero _me, _girion;
            private Town _first, _second, _theirs;
            private int _at;

            public Walk(string dir, Action<bool, string> check) { _dir = dir; _check = check; }

            public void Run()
            {
                World();
                Load();
                Whole();
                NoMoreAdding();
                Keeps();
                Together();
                Meanwhile();
                OnlyByMyWord();
                LateAnswer();
                TheRest();
                Told();
                Odd();
            }

            // ---------- the world ----------

            private void World()
            {
                Directory.CreateDirectory(_dir);
                Settings.AgentDir = Path.Combine(_dir, "channel");
                Settings.Agent = "live";
                var campaign = Bare<Campaign>();
                object time = FormatterServices.GetUninitializedObject(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker"));
                Put(null, "TimeTicksPerHour", 1000L, typeof(CampaignTime));
                Put(time, "_numTicks", Field(typeof(CampaignTime), "_numTicks").GetValue(CampaignTime.Hours(112000)));
                Put(campaign, "MapTimeTracker", time);
                Put(campaign, "CampaignEventDispatcher", Activator.CreateInstance(typeof(CampaignEventDispatcher), All, null, new object[] { new CampaignEventReceiver[0] }, null));
                var objects = Bare<CampaignObjectManager>();
                var heroes = new MBList<Hero>();
                Put(objects, "_mobileParties", new MBList<MobileParty>());
                Put(objects, "_lordParties", new MBList<MobileParty>());
                Type kinds = typeof(CampaignObjectManager).GetNestedType("CampaignObjectType`1", BindingFlags.NonPublic).MakeGenericType(typeof(Hero));
                Array finders = Array.CreateInstance(typeof(CampaignObjectManager).GetNestedType("ICampaignObjectType", BindingFlags.NonPublic), 5);
                finders.SetValue(Activator.CreateInstance(kinds, All, null, new object[] { heroes }, null), 1);
                Put(objects, "_objects", finders);
                Put(campaign, "CampaignObjectManager", objects);
                Put(null, "Current", campaign, typeof(Campaign));

                var realm = Bare<Kingdom>();
                realm.StringId = "player_k";
                var clans = new MBList<Clan>();
                Put(realm, "_clans", clans);
                Clan House(string id)
                {
                    var c = Bare<Clan>();
                    c.StringId = id;
                    Put(c, "_kingdom", realm);
                    Put(c, "_heroesCache", new MBList<Hero>());
                    clans.Add(c);
                    return c;
                }
                Hero Lord(string id, Clan of)
                {
                    var h = Bare<Hero>();
                    h.StringId = id;
                    Put(h, "_clan", of);
                    Put(of, "_leader", h);
                    ((MBList<Hero>)of.Heroes).Add(h);
                    heroes.Add(h);
                    return h;
                }
                Clan mine = House("clan_mine"), girion = House("clan_girion");
                _me = Lord("main_hero", mine);
                _girion = Lord("lord_girion", girion);
                Put(campaign, "PlayerDefaultFaction", mine);
                var body = Bare<CharacterObject>();
                Put(body, "_heroObject", _me);
                var game = Bare<Game>();
                Put(game, "PlayerTroop", body);
                Put(null, "_current", game, typeof(Game));
                Bridge.Seats = new List<Kingdom> { realm };
                Bridge.Configs = new List<AgentConfig> { new AgentConfig { Realm = "player_k", Kind = "lieutenant", Mode = "live", ChannelDir = Path.Combine(_dir, "lieutenant") } };

                MBObjectManager.Init();
                MBObjectManager.Instance.RegisterType<Settlement>("Settlement", "Settlements", 4u);
                Town Castle(string id, Clan of)
                {
                    var town = Bare<Town>();
                    Put(town, "_isCastle", true);
                    Put(town, "_ownerClan", of);
                    Put(town, "Buildings", new MBList<Building>());
                    Put(town, "BuildingsInProgress", new Queue<Building>());
                    var castle = Bare<Settlement>();
                    castle.StringId = id;
                    castle.Town = town;
                    Put(castle, "SettlementComponent", town);
                    foreach (string owner in new[] { "_owner", "_settlement", "Settlement" }) try { Put(town, owner, castle); } catch (Exception) { }
                    MBObjectManager.Instance.RegisterObject(castle);
                    return town;
                }
                _first = Castle("castle_one", mine);
                _second = Castle("castle_two", mine);
                _theirs = Castle("castle_girion", girion);
            }

            // ---------- the way of an answer ----------

            private bool Until(Func<bool> done, bool clock)
            {
                for (int w = 0; w < 2000; w++)
                {
                    Background.DrainToUi(50);
                    if (clock) Background.DrainToMain(50);
                    if (done()) return true;
                    Thread.Sleep(5);
                }
                return false;
            }

            /// <summary>Whatever went before has run its course; clock: the game's clock runs meanwhile.</summary>
            private void Settle(bool clock = true)
            {
                bool through = false;
                Background.ToUi.Enqueue(() => { Background.PostFirst("marker", () => { if (clock) Background.ToMain.Enqueue(() => through = true); else through = true; }); });
                if (!Until(() => through, clock)) _check(false, "contract: the marker came through the queues within ten seconds");
            }

            private static void Load()
            {
                int next = Background.NewGame();
                Lieutenant.Reset();
                Lieutenant.Restore(null);
                Background.PostNewGame(next, () => { });
                Background.Ask(() => true, 20000, out bool _);
            }

            private string Receipt(int n, int order = 1)
            {
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out _);
                string f = Path.Combine(_dir, "channel", "receipts.log");
                if (!File.Exists(f)) return "(no receipts)";
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs)) return sr.ReadToEnd().Split('\n').LastOrDefault(l => l.Contains("chat-" + n + ".json order " + order + " ("))?.Trim() ?? "(no receipt)";
            }

            private static bool Refused(string receipt) => receipt.Contains(": REFUSED.");
            private static bool Applied(string receipt) => receipt.Contains(": APPLIED.");
            /// <summary>Is this amount in the line, however it is written (50,000 or 50000)?</summary>
            private static bool Names(string line, params int[] amounts) => amounts.All(a => System.Text.RegularExpressions.Regex.IsMatch(line.Replace(",", ""), @"(?<!\d)" + a + @"(?!\d)"));

            private int Say(bool fromFile = false) { Lieutenant.Sent(++_at, fromFile); return _at; }

            private void Answer(int n, params string[] orders)
            {
                string f = Path.Combine(_dir, "chat-" + n + ".json");
                File.WriteAllText(f, "{\"chat\": " + n + ", \"pending_chat\": -1, \"say\": \"Done.\", \"carry_out\": true, \"orders\": [" + string.Join(", ", orders) + "]}");
                Lieutenant.ReadAnswer(f, "player_k", out _);
            }

            /// <summary>My words, the answer to them, and the clock runs.</summary>
            private int Asked(params string[] orders) { int n = Say(); Answer(n, orders); Settle(); return n; }

            private static string Building(string at, string says) => "{\"do\": \"projects\", \"at\": \"" + at + "\", " + says + "}";
            private static string Lies(int whole, string at = "castle_one", string more = "") => Building(at, "\"reserve\": " + whole + more);
            private static string Gift(int amount, string more = "") => "{\"lord\": \"ruler\", \"do\": \"gift\", \"target\": \"lord_girion\", \"amount\": " + amount + more + "}";

            private void Start(int purse, int first = 0, int second = 0)
            {
                Settle();
                _me.Gold = purse;
                _girion.Gold = 0;
                _first.BoostBuildingProcess = first;
                _second.BoostBuildingProcess = second;
                _theirs.BoostBuildingProcess = 0;
            }

            private string Gold() => _me.Gold + " in my purse, " + _first.BoostBuildingProcess + " and " + _second.BoostBuildingProcess + " set aside" + (_girion.Gold != 0 ? ", " + _girion.Gold + " with Girion" : "");
            private bool Is(int purse, int first, int second = 0, int girion = 0) => _me.Gold == purse && _first.BoostBuildingProcess == first && _second.BoostBuildingProcess == second && _girion.Gold == girion && _theirs.BoostBuildingProcess == 0;

            // ---------- the whole amount ----------

            private void Whole()
            {
                Start(500000);
                int n = Asked(Lies(50000));
                _check(Is(450000, 50000) && Applied(Receipt(n)), "gold.building-whole: 50,000 are to lie at the castle, where nothing lies yet: they go from my purse to it (" + Gold() + "; " + Receipt(n) + ")");
                n = Asked(Lies(50000));
                _check(Is(450000, 50000), "gold.building-whole: the same order given again takes nothing more (" + Gold() + "; " + Receipt(n) + ")");
                n = Asked(Lies(80000));
                _check(Is(420000, 80000) && Applied(Receipt(n)), "gold.building-whole: 80,000 are to lie there: 30,000 more go (" + Gold() + ")");
                n = Asked(Lies(20000));
                _check(Is(480000, 20000) && Applied(Receipt(n)), "gold.building-whole: 20,000 are to lie there: 60,000 come back (" + Gold() + ")");
                n = Asked(Lies(0));
                _check(Is(500000, 0) && Applied(Receipt(n)), "gold.building-whole: zero takes back all that isn't spent (" + Gold() + ")");
                // the game has spent some of it meanwhile
                Start(450000, 38000);
                Asked(Lies(50000));
                _check(Is(438000, 50000), "gold.building-whole: of 50,000 the game has spent 12,000: the same order fills it up to 50,000 again (" + Gold() + ")");
                Start(450000, 38000);
                Asked(Lies(0));
                _check(Is(488000, 0), "gold.building-whole: and zero brings back the 38,000 that are left (" + Gold() + ")");
                // twice before the clock runs, and twice in one answer
                Start(500000);
                int a = Say();
                Answer(a, Lies(50000));
                Settle(false);
                string waits = Gold();
                bool still = Is(500000, 0);
                int b = Say();
                Answer(b, Lies(50000));
                Settle();
                _check(still && Is(450000, 50000), "gold.building-whole: the order given again while the first still waits for the clock: 50,000 once (" + waits + "; then " + Gold() + ")");
                Start(500000);
                Asked(Lies(50000), Lies(50000));
                _check(Is(450000, 50000), "gold.building-whole: named twice in one answer: once (" + Gold() + ")");
                Start(65000);
                Asked(Lies(50000), Lies(50000));
                _check(Is(15000, 50000), "gold.building-whole: and weighed once: 65,000 in my purse are enough for it (" + Gold() + ")");
                Start(500000);
                a = Say();
                b = Say();
                Answer(a, Lies(50000));
                Settle();
                Answer(b, Lies(50000));
                Settle();
                _check(Is(450000, 50000), "gold.building-whole: two messages close together, each answered with the same order: once (" + Gold() + ")");
                Start(500000);
                Asked(Lies(50000), Lies(30000, "castle_two"));
                _check(Is(420000, 50000, 30000), "gold.building-whole: each castle has its own amount (" + Gold() + ")");
            }

            /// <summary>Adding to it and taking out of it are no orders any more.</summary>
            private void NoMoreAdding()
            {
                foreach (var (says, instead, what) in new[] { ("\"deposit\": 30000", 50000, "put 30,000 more in"), ("\"withdraw\": 5000", 15000, "take 5,000 out") })
                {
                    Start(500000, 20000);
                    int n = Asked(Building("castle_one", says));
                    string r = Receipt(n);
                    _check(Is(500000, 20000) && Refused(r) && Names(r, instead), "contract, deposit and withdraw: 20,000 lie there, and the order is to " + what + ": no gold moves, and the answer names the whole amount to say instead, " + instead + " (" + Gold() + "; " + r + ")");
                }
            }

            // ---------- what stays in my purse ----------

            private void Keeps()
            {
                Start(55000);
                int n = Asked(Lies(50000));
                string r = Receipt(n);
                _check(Is(55000, 0) && Refused(r) && Names(r, 55000, 45000), "gold.building-guarded: 55,000 in my purse, of which 10,000 stay: 50,000 can't be set aside, none of it is, and the refusal says what I have and what I can give (" + Gold() + "; " + r + ")");
                n = Asked(Lies(50000, more: ", \"keep\": 5000"));
                _check(Is(5000, 50000) && Applied(Receipt(n)), "gold.keep: with 5,000 to keep, named in the order, they can (" + Gold() + "; " + Receipt(n) + ")");
                Start(60000);
                Asked(Lies(50000));
                _check(Is(10000, 50000), "gold.keep: exactly the 10,000 stay: that is enough (" + Gold() + ")");
                Start(59999);
                Asked(Lies(50000));
                _check(Is(59999, 0), "gold.keep: one gold piece short of it isn't (" + Gold() + ")");
                Start(40000, 30000);
                Asked(Lies(60000));
                _check(Is(10000, 60000), "gold.building-whole: only what is to be added is weighed: 30,000 lie there, 60,000 are to, and 40,000 in my purse are enough (" + Gold() + ")");
                Start(3000, 50000);
                n = Asked(Lies(20000));
                _check(Is(33000, 20000) && Applied(Receipt(n)), "gold.building-guarded: gold can always come back, however little is in my purse (" + Gold() + "; " + Receipt(n) + ")");
                Start(3000, 50000);
                n = Asked(Lies(50000));
                _check(Is(3000, 50000), "gold.building-guarded: an order that changes nothing asks nothing of my purse (" + Gold() + "; " + Receipt(n) + ")");
            }

            // ---------- all or none ----------

            private void Together()
            {
                foreach (bool giftFirst in new[] { true, false })
                {
                    string[] Both(int gift, int building) => giftFirst ? new[] { Gift(gift), Lies(building) } : new[] { Lies(building), Gift(gift) };
                    string order = giftFirst ? "the gift named first" : "the building named first";
                    Start(100000);
                    int n = Asked(Both(50000, 50000));
                    string one = Receipt(n), two = Receipt(n, 2);
                    _check(Is(100000, 0) && Refused(one) && Refused(two) && Names(one, 100000, 90000) && Names(two, 100000, 90000), "gold.all-or-none: a gift of 50,000 and 50,000 for building, and 100,000 in my purse, of which 10,000 stay: none of it is done, and each refusal says what I have and can give (" + order + "; " + Gold() + "; " + one + " | " + two + ")");
                    Start(100000);
                    n = Asked(Both(40000, 50000));
                    _check(Is(10000, 50000, 0, 40000) && Applied(Receipt(n)) && Applied(Receipt(n, 2)), "gold.all-or-none: 40,000 and 50,000 can be paid, and both are (" + order + "; " + Gold() + "; " + Receipt(n) + " | " + Receipt(n, 2) + ")");
                }
                Start(100000);
                int m = Asked(Lies(50000), Lies(50000, "castle_two"));
                _check(Is(100000, 0) && Refused(Receipt(m)) && Refused(Receipt(m, 2)), "gold.all-or-none: 50,000 for each of two castles, which my purse can't pay together: neither (" + Gold() + ")");
                Start(100000, 45000);
                m = Asked(Lies(50000), Lies(80000, "castle_two"));
                _check(Is(15000, 50000, 80000), "gold.all-or-none: what lies at a castle already isn't weighed again: 5,000 and 80,000 can be paid (" + Gold() + "; " + Receipt(m) + " | " + Receipt(m, 2) + ")");
                Start(100000);
                m = Asked(Gift(20000, ", \"keep\": 60000"), Lies(30000));
                _check(Is(100000, 0), "gold.all-or-none: the gift keeps 60,000 in my purse: 20,000 and 30,000 together would leave 50,000, so none of it is done (" + Gold() + "; " + Receipt(m) + " | " + Receipt(m, 2) + ")");
                Start(100000);
                m = Asked(Gift(20000), Lies(30000, more: ", \"keep\": 60000"));
                _check(Is(100000, 0), "gold.all-or-none: and the same when the building's order keeps 60,000 (" + Gold() + "; " + Receipt(m) + " | " + Receipt(m, 2) + ")");
            }

            // ---------- between the answer and the clock ----------

            private void Meanwhile()
            {
                // my purse shrinks while the orders wait for the clock
                Start(100000);
                int n = Say();
                Answer(n, Gift(40000), Lies(50000));
                Settle(false);
                _me.Gold = 60000;
                Settle();
                _check(Is(60000, 0), "gold.all-or-none: 100,000 were enough for a gift of 40,000 and 50,000 for building, but 60,000 are left of it when the clock runs: neither is done (" + Gold() + "; " + Receipt(n) + " | " + Receipt(n, 2) + ")");
                Start(100000);
                n = Say();
                Answer(n, Lies(50000));
                Settle(false);
                _me.Gold = 55000;
                Settle();
                _check(Is(55000, 0) && Refused(Receipt(n)), "gold.building-guarded: what must stay is weighed against what is in my purse when the gold leaves it (" + Gold() + "; " + Receipt(n) + ")");
                // the game spends of it while the order waits
                Start(450000, 50000);
                n = Say();
                Answer(n, Lies(50000));
                Settle(false);
                _first.BoostBuildingProcess = 49750;
                Settle();
                _check(_me.Gold + _first.BoostBuildingProcess == 499750 && _first.BoostBuildingProcess <= 50000 && _first.BoostBuildingProcess >= 49750, "gold.building-whole: 250 are spent while the same order waits: no more than those are taken, and none is lost (" + Gold() + ")");
                // taken back before it was set aside
                Start(500000);
                n = Say();
                Answer(n, Lies(50000));
                Settle(false);
                int back = Say();
                Answer(back, Lies(0));
                Settle();
                _check(Is(500000, 0), "gold.building-whole: none is to lie there after all, said while the 50,000 still waited: my purse is as it was (" + Gold() + ")");
                // two amounts for one castle in one answer, and gold back from one castle while the other gets some: whatever is made of it, none is lost and enough stays
                Start(500000);
                n = Asked(Lies(50000), Lies(30000));
                _check(_me.Gold + _first.BoostBuildingProcess == 500000 && _first.BoostBuildingProcess <= 50000, "gold.building-whole: two amounts for one castle in one answer are never added up (" + Gold() + ")");
                foreach (bool backFirst in new[] { true, false })
                {
                    Start(50000, 60000);
                    n = backFirst ? Asked(Lies(0), Lies(100000, "castle_two")) : Asked(Lies(100000, "castle_two"), Lies(0));
                    _check(_me.Gold + _first.BoostBuildingProcess + _second.BoostBuildingProcess == 110000 && _me.Gold >= 10000 && (_second.BoostBuildingProcess == 0 || _second.BoostBuildingProcess == 100000), "gold.all-or-none: gold back from one castle and more for another in one answer, "
                           + (backFirst ? "the one that gives named first" : "the one that gets named first") + ": none is lost, what must stay stays, and the other gets all or nothing (" + Gold() + "; " + Receipt(n) + " | " + Receipt(n, 2) + ")");
                }
                // the same answer read again, after the game has spent some
                Start(500000);
                n = Asked(Lies(50000));
                _first.BoostBuildingProcess = 30000;
                Answer(n, Lies(50000));
                Settle();
                _check(Is(450000, 30000), "gold.building-guarded: the same answer read a second time, after the game has spent 20,000, takes nothing more: I said it once (" + Gold() + "; " + Receipt(n) + ")");
            }

            // ---------- by my word only ----------

            private void OnlyByMyWord()
            {
                // an agent of my own realm, or a console: not out of my lieutenant's answer
                foreach (int lies in new[] { 0, 50000 })
                {
                    Start(500000, lies);
                    string got = null;
                    AgentChannel.AgentOrder o = AgentChannel.OrderFrom(JObject.Parse(Lies(lies == 0 ? 50000 : 0)), null, 7, "poke-7.json");
                    o.Realm = "player_k";
                    Orders.FromAgent(o, (status, reason) => got = status + ": " + reason);
                    Settle();
                    _check(Is(500000, lies) && got != null && got.StartsWith("refused", StringComparison.OrdinalIgnoreCase), "gold.building-guarded: another agent of my realm " + (lies == 0 ? "sets nothing aside from my purse" : "takes nothing back into it either") + " (" + Gold() + "; " + got + ")");
                }
                // nor as what one of its lords is to do next
                Start(500000);
                _girion.Gold = 1000;
                string then = null;
                AgentChannel.AgentOrder next = AgentChannel.OrderFrom(JObject.Parse("{\"lord\": \"lord_girion\", \"do\": \"free\", \"then\": " + Lies(50000) + "}"), null, 8, "poke-8.json");
                next.Realm = "player_k";
                Orders.FromAgent(next, (status, reason) => then = status + ": " + reason);
                Settle();
                _check(_me.Gold == 500000 && _first.BoostBuildingProcess == 0, "gold.building-guarded: nor as the next order (then) of one of its lords (" + Gold() + "; " + then + ")");
                // words left in a file count as mine, but not for my gold
                Start(500000);
                int n = Say(true);
                Answer(n, Lies(50000));
                Settle();
                string proposed = Lieutenant.ProposalWords() ?? "";
                _check(Is(500000, 0) && Names(proposed, 50000), "gold.building-guarded: words from a file: the 50,000 only become a proposal that waits for my yes (" + Gold() + "; " + proposed.Replace("\n", " ") + ")");
                n = Asked(Lies(50000));
                _check(Is(450000, 50000), "gold.building-guarded: and words I typed set them aside (" + Gold() + "; " + Receipt(n) + ")");
                // woken by its watches: I said nothing
                Start(500000);
                var watches = (Dictionary<int, bool>)Field(typeof(Lieutenant), "WatchMessages").GetValue(null);
                n = Say();
                watches[n] = false;
                Answer(n, Lies(50000));
                Settle();
                proposed = Lieutenant.ProposalWords() ?? "";
                _check(Is(500000, 0) && Names(proposed, 50000), "gold.building-guarded: after a watch, too (" + Gold() + "; " + proposed.Replace("\n", " ") + ")");
                // an answer to a message that was never sent, and one of before a load
                Start(500000);
                Answer(_at + 50, Lies(50000));
                Settle();
                _check(Is(500000, 0), "gold.building-guarded: an answer to a message I never sent sets nothing aside (" + Gold() + ")");
                n = Say();
                Answer(n, Lies(50000));
                Settle(false);
                Load();
                Settle();
                _check(Is(500000, 0), "gold.building-guarded: nor an order that still waited when a save was loaded (" + Gold() + ")");
                // another clan's castle
                Start(500000);
                n = Asked(Lies(50000, "castle_girion"));
                _check(Is(500000, 0) && Refused(Receipt(n)), "gold.building-guarded: my gold goes to no other clan's castle (" + Gold() + "; " + Receipt(n) + ")");
            }

            // ---------- the buildings themselves ----------

            private void TheRest()
            {
                void WorkAt(Town t) { t.BuildingsInProgress.Clear(); t.BuildingsInProgress.Enqueue(Bare<TaleWorlds.CampaignSystem.Settlements.Buildings.Building>()); }
                foreach (var (says, what) in new[] { ("\"reserve\": 50000", "50,000 are asked for"), ("\"deposit\": 50000", "50,000 are to be added, which is no order any more") })
                {
                    Start(20000);
                    WorkAt(_first);
                    int n = Asked(Building("castle_one", says + ", \"queue\": []"));
                    string r = Receipt(n);
                    _check(Is(20000, 0) && _first.BuildingsInProgress.Count == 0 && Applied(r) && (!says.Contains("reserve") || Names(r, 20000)), "gold.building-rest: " + what + ", with 20,000 in my purse, and nothing more is to be built there: no gold moves, the building list is empty all the same, and the line says that no gold was set aside and why ("
                           + Gold() + "; " + _first.BuildingsInProgress.Count + " still to be built; " + r + ")");
                }
                Start(500000);
                WorkAt(_first);
                int m = Asked(Building("castle_one", "\"reserve\": 50000, \"queue\": []"));
                _check(Is(450000, 50000) && _first.BuildingsInProgress.Count == 0 && Applied(Receipt(m)), "gold.building-rest: when it can be set aside, both are done (" + Gold() + "; " + Receipt(m) + ")");
                // a gift beside it that can't be paid with it: the gold goes nowhere, the buildings are seen to
                Start(100000);
                WorkAt(_first);
                m = Asked(Gift(60000), Building("castle_one", "\"reserve\": 50000, \"queue\": []"));
                _check(Is(100000, 0) && _first.BuildingsInProgress.Count == 0 && Refused(Receipt(m)) && Applied(Receipt(m, 2)), "gold.building-rest: a gift and the building gold can't be paid together: neither is, and the building list is seen to all the same (" + Gold() + "; " + Receipt(m) + " | " + Receipt(m, 2) + ")");
                // words from a file: the gold waits for my yes, the rest is done
                Start(500000);
                WorkAt(_first);
                int f = Say(true);
                Answer(f, Building("castle_one", "\"reserve\": 50000, \"queue\": []"));
                Settle();
                _check(Is(500000, 0) && _first.BuildingsInProgress.Count == 0, "gold.building-rest: words from a file: the gold waits for my yes, and the building list is seen to (" + Gold() + "; " + _first.BuildingsInProgress.Count + " still to be built; " + Receipt(f) + ")");
            }

            // ---------- an answer read after a later one ----------

            /// <summary>gold.late-answer: the answer to the first of two messages is read after the answer to the second: none of my gold moves for it, I am told, and its other orders are carried out.</summary>
            private void LateAnswer()
            {
                var log = new List<string>();
                Action<InformationMessage> hears = m => { lock (log) log.Add(m.Information ?? ""); };
                InformationManager.DisplayMessageInternal += hears;
                try
                {
                    // the answers to my two messages, the second one's first; what the game's message log said of the late one
                    string Late(string[] first, string[] second, out int a)
                    {
                        a = Say();
                        int b = Say();
                        Answer(b, second);
                        Settle();
                        lock (log) log.Clear();
                        Answer(a, first);
                        Settle();
                        for (int i = 0; i < 20; i++) { Background.DrainToUi(50); Thread.Sleep(5); }
                        lock (log) return string.Join(" | ", log);
                    }
                    void WorkAt(Town t) { t.BuildingsInProgress.Clear(); t.BuildingsInProgress.Enqueue(Bare<Building>()); }

                    Start(500000);
                    string said = Late(new[] { Gift(60000) }, new string[0], out int n);
                    _check(Is(500000, 0) && Refused(Receipt(n)), "gold.late-answer: the answer to my first message is read after the one to my second: its gift isn't given (" + Gold() + "; " + Receipt(n) + ")");
                    _check(said.IndexOf("gift", StringComparison.OrdinalIgnoreCase) >= 0 || Names(said, 60000), "gold.late-answer: and I am told of the gift (" + said + ")");
                    Start(500000);
                    WorkAt(_first);
                    said = Late(new[] { Building("castle_one", "\"reserve\": 50000, \"queue\": []") }, new string[0], out n);
                    _check(Is(500000, 0), "gold.late-answer: nor is the gold for building set aside (" + Gold() + "; " + Receipt(n) + ")");
                    _check(_first.BuildingsInProgress.Count == 0 && Applied(Receipt(n)), "gold.late-answer: but what the order says about the buildings is done (" + _first.BuildingsInProgress.Count + " still to be built; " + Receipt(n) + ")");
                    _check(said.IndexOf("castle_one", StringComparison.OrdinalIgnoreCase) >= 0 || said.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0, "gold.late-answer: and I am told that the gold for building wasn't (" + said + ")");
                    Start(500000);
                    WorkAt(_second);
                    said = Late(new[] { Gift(60000), Lies(50000), Building("castle_two", "\"queue\": []") }, new[] { Gift(20000), Lies(30000, "castle_two") }, out n);
                    _check(Is(450000, 0, 30000, 20000) && _second.BuildingsInProgress.Count == 0 && Applied(Receipt(n, 3)),
                           "gold.late-answer: both answers give gold: what the later message asked for is paid, the late answer's gold isn't, and its order without gold is carried out (" + Gold() + "; " + _second.BuildingsInProgress.Count + " still to be built; " + Receipt(n, 3) + ")");
                    n = Asked(Gift(60000));
                    _check(Is(390000, 0, 30000, 80000) && Applied(Receipt(n)), "gold.late-answer: asked for in later words, that gift is paid as ever (" + Gold() + "; " + Receipt(n) + ")");
                    // in their order both count
                    Start(500000);
                    n = Say();
                    int m2 = Say();
                    Answer(n, Lies(50000));
                    Answer(m2, Lies(30000, "castle_two"));
                    Settle();
                    _check(Is(420000, 50000, 30000), "gold.late-answer: read in the order I wrote them, both answers' gold is set aside (" + Gold() + ")");
                }
                finally { InformationManager.DisplayMessageInternal -= hears; }
            }

            /// <summary>What the game writes into its own message log while orders are carried out.</summary>
            private void Told()
            {
                var log = new List<string>();
                Action<InformationMessage> hears = m => { lock (log) log.Add(m.Information ?? ""); };
                InformationManager.DisplayMessageInternal += hears;
                try
                {
                    string Heard(params string[] orders)
                    {
                        lock (log) log.Clear();
                        Asked(orders);
                        for (int i = 0; i < 20; i++) { Background.DrainToUi(50); Thread.Sleep(5); }
                        lock (log) return string.Join(" | ", log);
                    }
                    Start(500000);
                    string said = Heard(Lies(50000));
                    _check(Is(450000, 50000) && Names(said, 50000), "gold.building-guarded: 50,000 set aside from my purse: I am told in the game's message log (" + said + ")");
                    said = Heard(Lies(20000));
                    _check(Is(480000, 20000) && (Names(said, 20000) || Names(said, 30000)), "gold.building-guarded: and when some of it comes back (" + said + ")");
                    Start(55000);
                    said = Heard(Lies(50000));
                    _check(Is(55000, 0) && Names(said, 50000), "gold.building-guarded: and when 50,000 can't be set aside (" + said + ")");
                    Start(100000);
                    said = Heard(Gift(50000), Lies(50000));
                    _check(Is(100000, 0) && (said.IndexOf("castle_one", StringComparison.OrdinalIgnoreCase) >= 0 || said.IndexOf("building", StringComparison.OrdinalIgnoreCase) >= 0), "gold.building-guarded: and when neither the gift nor the building gold of an answer can be paid (" + said + ")");
                }
                finally { InformationManager.DisplayMessageInternal -= hears; }
            }

            private void Odd()
            {
                foreach (string whole in new[] { "-5000", "\"much\"", "null", "1e12" })
                {
                    Start(500000, 20000);
                    int n = Asked(Building("castle_one", "\"reserve\": " + whole));
                    _check(Is(500000, 20000) && !Applied(Receipt(n)), "contract: an amount of " + whole.Replace("\"", "'") + " moves no gold, neither out of my purse nor back (" + Gold() + "; " + Receipt(n) + ")");
                }
                Start(500000);
                Asked(Building("castle_one", "\"reserve\": \"50000\""));
                _check(Is(450000, 50000) || Is(500000, 0), "contract: an amount written as text is either that amount or none (" + Gold() + ")");
            }
        }
    }
}
