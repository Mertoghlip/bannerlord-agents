using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Garrisons;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Buildings;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SmokeTest
{
    /// <summary>
    /// A small campaign on the game's own types, bare, for the checks of what my lieutenant may order and what it is told: my realm with my castle, two lords of it and my lieutenant; an
    /// agent beside it that leads my realm's lords too; and Mordor with an agent and two lords of its own. My words, the answers to them, other agents' orders, the frame's queue and the
    /// game's clock are all in the hands of the check. Only in an application domain of its own that finds the game's DLLs (InstalledGame.Find).
    /// </summary>
    internal abstract class LieutenantWorld
    {
        protected readonly string _dir;
        protected readonly Action<bool, string> _check;
        protected readonly List<Hero> _lords = new List<Hero>();
        protected Town _mine;
        protected RealmAgent _agent, _enemys, _sameRealm;
        protected readonly Dictionary<string, int> _read = new Dictionary<string, int>();   // how many lines of each folder's receipts.log I have looked at
        protected int _load;

        protected LieutenantWorld(string dir, Action<bool, string> check) { _dir = dir; _check = check; }

        /// <summary>Each part begins in a freshly loaded game; one that breaks off leaves the others to run.</summary>
        protected void Part(Action part)
        {
            Load();
            Fresh();
            Mod(true);
            try { part(); }
            catch (Exception e) { _check(false, "contract: " + part.Method.Name + " could be walked to its end: " + e.ToString().Replace("\r\n", " | ")); }
        }

        // ---------- the game's types, bare ----------

        protected const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        protected static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

        protected static FieldInfo Field(Type from, string name)
        {
            for (Type t = from; t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, All) ?? t.GetField("<" + name + ">k__BackingField", All);
                if (f != null) return f;
            }
            throw new MissingFieldException(from.Name, name);
        }

        protected static void Put(object o, string name, object value, Type from = null)
        {
            FieldInfo f = Field(from ?? o.GetType(), name);
            f.SetValue(f.IsStatic ? null : o, value);
        }

        /// <summary>The lists a clan or a realm always has in the game (its fiefs, its parties, ...), empty where the bench gives none.</summary>
        protected static void Lists(object of)
        {
            for (Type t = of.GetType(); t != null; t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(All))
                    if (!f.IsStatic && f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(MBList<>) && f.GetValue(of) == null) f.SetValue(of, Activator.CreateInstance(f.FieldType));
        }

        /// <summary>An army's cohesion costs nothing here, so that a leader without influence can be ordered to buy some.</summary>
        protected sealed class NoPrice : DefaultArmyManagementCalculationModel
        {
            public override int CalculateTotalInfluenceCost(Army army, float percentage) => 0;
            public override ExplainedNumber CalculateDailyCohesionChange(Army army, bool includeDescriptions = false) => default(ExplainedNumber);
        }

        // ---------- the world ----------

        /// <summary>The campaign as it stands before anything is said.</summary>
        protected void World()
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
            var parties = new MBList<MobileParty>();
            Put(objects, "_mobileParties", parties);
            Put(objects, "_lordParties", parties);
            Type kinds = typeof(CampaignObjectManager).GetNestedType("CampaignObjectType`1", BindingFlags.NonPublic).MakeGenericType(typeof(Hero));
            Array finders = Array.CreateInstance(typeof(CampaignObjectManager).GetNestedType("ICampaignObjectType", BindingFlags.NonPublic), 5);
            finders.SetValue(Activator.CreateInstance(kinds, All, null, new object[] { heroes }, null), 1);
            Put(objects, "_objects", finders);
            Put(campaign, "CampaignObjectManager", objects);
            var models = Bare<GameModels>();
            Put(models, "ArmyManagementCalculationModel", Bare<NoPrice>());
            Put(campaign, "_gameModels", models);
            Put(null, "Current", campaign, typeof(Campaign));

            Kingdom Realm(string id)
            {
                var k = Bare<Kingdom>();
                k.StringId = id;
                Put(k, "_clans", new MBList<Clan>());
                Lists(k);
                return k;
            }
            Clan House(string id, Kingdom realm)
            {
                var c = Bare<Clan>();
                c.StringId = id;
                Put(c, "_kingdom", realm);
                Lists(c);
                ((MBList<Clan>)Field(typeof(Kingdom), "_clans").GetValue(realm)).Add(c);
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
                _lords.Add(h);
                return h;
            }
            // he leads an army, for the orders only such a lord can be given
            void Leads(Hero h)
            {
                var p = Bare<MobileParty>();
                p.StringId = h.StringId.Replace("lord_", "p_");
                p.IsActive = true;
                var ai = Bare<MobilePartyAi>();
                Put(ai, "_mobileParty", p);
                Put(p, "Ai", ai);
                Put(p, "_attachedParties", new MBList<MobileParty>());
                var party = Bare<PartyBase>();
                Put(party, "MobileParty", p);
                Put(p, "Party", party);
                var his = Bare<LordPartyComponent>();
                Put(his, "_leader", h);
                Put(p, "_partyComponent", his);
                Put(p, "_actualClan", h.Clan);
                Put(h, "_partyBelongedTo", p);
                var army = Bare<Army>();
                Put(army, "LeaderParty", p);
                Put(army, "_parties", new MBList<MobileParty> { p });
                Put(p, "_army", army);
                parties.Add(p);
            }
            Kingdom my = Realm("player_k"), mordor = Realm("mordor");
            Clan mine = House("clan_mine", my);
            Hero me = Lord("main_hero", mine);
            Leads(Lord("lord_girion", House("clan_girion", my)));
            Lord("lord_beorn", House("clan_beorn", my));
            Leads(Lord("lord_gothmog", House("clan_gothmog", mordor)));
            Lord("lord_shagrat", House("clan_shagrat", mordor));
            Put(campaign, "PlayerDefaultFaction", mine);
            var body = Bare<CharacterObject>();
            Put(body, "_heroObject", me);
            var game = Bare<Game>();
            Put(game, "PlayerTroop", body);
            Put(null, "_current", game, typeof(Game));
            Bridge.Seats = new List<Kingdom> { my, mordor };
            Bridge.Running = true;

            MBObjectManager.Init();
            MBObjectManager.Instance.RegisterType<Settlement>("Settlement", "Settlements", 4u);
            _mine = Bare<Town>();
            Put(_mine, "_isCastle", true);
            Put(_mine, "_ownerClan", mine);
            Put(_mine, "Buildings", new MBList<Building>());
            Put(_mine, "BuildingsInProgress", new Queue<Building>());
            var castle = Bare<Settlement>();
            castle.StringId = "castle_mine";
            castle.Town = _mine;
            Put(castle, "SettlementComponent", _mine);
            foreach (string owner in new[] { "_owner", "_settlement", "Settlement" }) try { Put(_mine, owner, castle); } catch (Exception) { }
            MBObjectManager.Instance.RegisterObject(castle);
        }

        protected Hero Of(string id) => _lords.First(h => h.StringId == id);

        /// <summary>Every purse full, every army low on cohesion, one template that the vassals' holdings take, and one building in my castle's queue.</summary>
        protected void Fresh()
        {
            foreach (Hero h in _lords)
            {
                h.Gold = 500000;
                if (h.PartyBelongedTo != null) h.PartyBelongedTo.Army.Cohesion = 10f;
            }
            GarrisonBook book = GarrisonKeeper.Book;
            book.Templates.Clear();
            book.Holdings.Clear();
            var old = new GarrisonPlan();
            string wrong = old.Set(JObject.Parse("{\"max_size\": 200}"));
            if (wrong != null) _check(false, "contract: a template takes max_size (" + wrong + ")");
            book.Templates["old"] = old;
            book.ForVassals = "old";
            book.ForClan = null;
            _mine.BuildingsInProgress.Clear();
            _mine.BuildingsInProgress.Enqueue(Bare<Building>());
        }

        /// <summary>Improved Garrisons counts as there, or as missing.</summary>
        protected static void Mod(bool there)
        {
            Put(null, "_tried", true, typeof(IgLink));
            Put(null, "_settingsType", there ? typeof(object) : null, typeof(IgLink));
            Put(null, "_getTownSettings", there ? typeof(object).GetMethod("ToString") : null, typeof(IgLink));
            Put(null, "_mainBehavior", there ? typeof(string).GetProperty("Length") : null, typeof(IgLink));
        }

        // ---------- orders as they are written ----------

        protected static string Verb(string order) => (string)JObject.Parse(order)["do"];
        protected static string Gift(string from, string to, int amount) => "{\"lord\": \"" + from + "\", \"do\": \"gift\", \"target\": \"" + to + "\", \"amount\": " + amount + "}";
        protected static string Boost(string leader) => "{\"lord\": \"" + leader + "\", \"do\": \"boost\", \"cohesion\": 5}";
        protected static string Goto(string lord) => "{\"lord\": \"" + lord + "\", \"do\": \"goto\", \"at\": \"castle_mine\"}";
        protected static string Then(string order, string next) => order.Substring(0, order.Length - 1) + ", \"then\": " + next + "}";
        protected static string Gives(params string[] orders) => "\"carry_out\": true, \"orders\": [" + string.Join(", ", orders) + "]";
        protected static string Proposes(params string[] orders) => "\"propose\": [" + string.Join(", ", orders) + "]";

        // ---------- my words, its answers, other agents' orders, the clock ----------

        protected RealmAgent AgentOf(string realm, string kind, string folder)
        {
            Directory.CreateDirectory(Path.Combine(_dir, folder, "orders"));
            return new RealmAgent(new AgentConfig { Realm = realm, Kind = kind, Mode = "live", ChannelDir = Path.Combine(_dir, folder) });
        }

        /// <summary>A save is loaded: what waited is left, and the agents are set up anew on the helper's thread, as at every load.</summary>
        protected void Load()
        {
            Quiet();
            Bridge.LoadId = "load-" + ++_load;
            _agent = AgentOf("player_k", "lieutenant", "lieutenant");
            _enemys = AgentOf("mordor", "realm", "mordor");
            _sameRealm = AgentOf("player_k", "realm", "steward");
            Bridge.Configs = new List<AgentConfig> { _agent.Config, _enemys.Config, _sameRealm.Config };
            int next = Background.NewGame();
            Lieutenant.Reset();
            Lieutenant.Restore(null);
            var all = new List<RealmAgent> { _agent, _enemys, _sameRealm };
            Background.PostNewGame(next, () => Put(null, "_all", all, typeof(Agents)));
            Background.Ask(() => true, 20000, out bool _);
            Quiet();
            Letter();
        }

        /// <summary>What was begun has run its course on the frame's queue and the helper's, the game's clock standing still.</summary>
        protected void Quiet()
        {
            for (int round = 0; round < 4; round++)
            {
                bool through = false;
                Background.ToUi.Enqueue(() => Background.PostFirst("marker", () => Background.Post("marker", () => Background.ToUi.Enqueue(() => through = true))));
                var waited = System.Diagnostics.Stopwatch.StartNew();
                while (!through && waited.ElapsedMilliseconds < 10000)
                {
                    Background.DrainToUi(50);
                    if (!through) Thread.Sleep(waited.ElapsedMilliseconds < 20 ? 0 : 1);
                }
                if (!through) { _check(false, "contract: the marker came through the queues within ten seconds"); return; }
            }
        }

        /// <summary>The clock runs until nothing waits for it any more.</summary>
        protected void Clock()
        {
            Quiet();
            for (int i = 0; i < 100 && (Lieutenant.WaitingOrders > 0 || !Background.ToMain.IsEmpty); i++) { Background.DrainToMain(1); Quiet(); }
        }

        /// <summary>The message written for the lieutenant since I last looked (null: none). It is taken away, so that the next one shows.</summary>
        protected JObject Letter()
        {
            Quiet();
            Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
            string f = Path.Combine(_dir, "lieutenant", "chat.json");
            if (!File.Exists(f)) return null;
            JObject chat = JObject.Parse(File.ReadAllText(f));
            File.Delete(f);
            return chat;
        }

        protected static int Number(JObject chat) => (int?)chat?["number"] ?? -1;
        protected static List<string> Refused(JObject chat) => (chat?["refused"] as JArray ?? new JArray()).Select(x => (string)x).ToList();
        /// <summary>All it is told of refused orders, in however many texts.</summary>
        protected static string Words(JObject chat) => string.Join(" / ", Refused(chat));
        protected static string Seen(JObject chat) => chat == null ? "no message" : "message #" + Number(chat) + " of kind " + chat["kind"] + ", refused: " + (Refused(chat).Count > 0 ? string.Join(" / ", Refused(chat)) : "none");

        /// <summary>I write to my lieutenant; the number of the message as it is sent.</summary>
        protected int Say(string words)
        {
            Lieutenant.OnPlayerSays(words);
            JObject chat = Letter();
            if (chat == null || (string)chat["said"] != words) _check(false, "contract: my words reach the lieutenant as chat.json (" + Seen(chat) + ")");
            return Number(chat);
        }

        protected string Written(int n, string rest, string folder = null)
        {
            string f = Path.Combine(folder ?? _dir, "chat-" + n + ".json");
            File.WriteAllText(f, "{\"chat\": " + n + ", \"pending_chat\": -1, \"say\": \"As you say.\"" + (rest.Length > 0 ? ", " + rest : "") + "}");
            return f;
        }

        /// <summary>Its answer to message n is read; the clock stands still.</summary>
        protected void Answer(int n, string rest = "") { Lieutenant.ReadAnswer(Written(n, rest), "player_k", out _); Quiet(); }

        /// <summary>My words, the answer to them with these orders, and the clock runs.</summary>
        protected int Asked(params string[] orders) { int n = Say("Do that."); Answer(n, Gives(orders)); Clock(); return n; }

        /// <summary>Another agent's order, as the game takes it out of its answer; the game's word on it.</summary>
        protected (string status, string reason) By(string realm, string order)
        {
            AgentChannel.AgentOrder a = AgentChannel.OrderFrom(JObject.Parse(order), null, 7, "poke-7.json");
            a.Realm = realm;
            string status = null, reason = null;
            Orders.FromAgent(a, (s, r) => { status = s; reason = r; });
            Clock();
            return (status, reason);
        }

        protected string Lines(string folder)
        {
            Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
            string f = Path.Combine(_dir, folder, "receipts.log");
            if (!File.Exists(f)) return "";
            using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs)) return sr.ReadToEnd();
        }

        /// <summary>What a folder's receipts.log got since I last looked.</summary>
        protected List<string> NewLines(string folder)
        {
            List<string> all = Lines(folder).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            _read.TryGetValue(folder, out int seen);
            _read[folder] = all.Count;
            return all.Skip(seen).ToList();
        }

        /// <summary>The line that refuses a next order, written in order number i of the answer (null: none).</summary>
        protected static string NextRefused(List<string> lines, string next, int i = 1)
            => lines.FirstOrDefault(l => l.Contains("then order " + i + " (") && l.Contains(": REFUSED.") && l.IndexOf(Verb(next), StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>The game's word on one order of my lieutenant's answer.</summary>
        protected string Receipt(int n, int order = 1) => Lines("lieutenant").Split('\n').LastOrDefault(l => l.Contains("chat-" + n + ".json order " + order + " ("))?.Trim() ?? "(no receipt)";
        protected static bool Applied(string receipt) => receipt.Contains(": APPLIED.");

        /// <summary>The next message for my lieutenant is answered, so that it is free to be woken again.</summary>
        protected JObject Heard()
        {
            JObject woken = Letter();
            if (woken != null) { Answer(Number(woken)); Clock(); }
            return woken;
        }

        /// <summary>The orders an answer of my lieutenant's gives, as the game would get them, and the lines its receipts.log got before the clock ran.</summary>
        protected List<AgentChannel.AgentOrder> Given(out List<string> lines, params string[] orders)
        {
            var given = new List<AgentChannel.AgentOrder>();
            Lieutenant.GivenForTest = given.Add;
            try
            {
                int n = Say("Do that.");
                NewLines("lieutenant");
                Answer(n, Gives(orders));
                lines = NewLines("lieutenant");
                Clock();
            }
            finally { Lieutenant.GivenForTest = null; }
            Heard();
            return given;
        }

        protected static string Shown(List<AgentChannel.AgentOrder> given)
            => given.Count == 0 ? "nothing given" : string.Join("; ", given.Select(o => o.Do + ", next " + (o.Then == null ? "none" : o.Then.ToString(Newtonsoft.Json.Formatting.None))));

        /// <summary>The realm as its agent sees it: the lord's party, close to a castle of his realm's that nobody threatens.</summary>
        protected static Snapshot Picture(string realm, string lord, string castle, double hours = 112000)
        {
            var s = new Snapshot { Campaign = "garrisons", Hours = hours, Date = "Summer 9, 1085", PlayerFaction = "player_k", PlayerParty = "main_party", Watched = realm, WatchedSees = new Dictionary<string, Sighting>(), InspectedByWatched = new HashSet<string> { castle } };
            foreach (string f in new[] { "player_k", "mordor" }) { s.Factions[f] = new FactionRow { Id = f, Name = f }; s.FactionNames[f] = f; }
            var home = new SettlementRow { Id = castle, Name = castle, Kind = "castle", Faction = realm, X = 100, Y = 100, Garrison = 450, GarrisonStrength = 600, Militia = 120, WallLevel = 1 };
            s.Settlements.Add(home);
            s.SettlementById[home.Id] = home;
            var he = new PartyRow { Id = lord.Replace("lord_", "p_"), Leader = lord, Name = lord, Faction = realm, Kind = "lord", Men = 200, SizeLimit = 200, Strength = 200, Speed = 4, FoodDays = 30, Gold = 5000, X = 104, Y = 100, Doing = "Hold", Spottable = true };
            s.Parties.Add(he);
            s.PartyById[he.Id] = he;
            return s;
        }
    }
}
