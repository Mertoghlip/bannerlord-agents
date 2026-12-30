using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using BannerlordAgents;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Siege;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SmokeTest
{
    /// <summary>
    /// A small campaign on the game's own types, bare, for the checks on gifts of grain: my realm and Mordor, each with lords who lead parties, and what is in their inventories. What befalls
    /// them (taken, freed, dead, shut in, gone over to another realm) is done to them as the game leaves them afterwards. The game's way-finder, what a party eats and can carry, the sieges
    /// and my open inventory are answered here (contract grain-gifts, "For the checks"). Only in a domain of its own that finds the game's DLLs.
    /// </summary>
    internal class GrainWorld : LieutenantWorld
    {
        protected const double Start = 112000;

        protected Kingdom My, Mordor;
        protected Hero Me, Girion, Son, Brand, Hired, Cousin, Aide, Idle, Gothmog, Shagrat, Gorbag, Ufthak;
        protected Settlement Castle, Town, Village, Theirs;
        protected ItemObject Fish, Sheep;
        protected Campaign World_;
        protected CampaignEvents Events;
        protected double Now;

        private readonly Dictionary<string, Hero> _heroes = new Dictionary<string, Hero>();
        private MBList<Hero> _alive, _dead;
        private MBList<MobileParty> _parties;
        private MBList<Kingdom> _kingdoms;
        private MBList<Clan> _clansOfAll;
        private int _raised;

        /// <summary>The castles and towns with besiegers before them.</summary>
        protected readonly HashSet<Settlement> Besieged = new HashSet<Settlement>();
        /// <summary>What a party eats a day (10 where nothing else is said), and the weight it can still carry (enough for everything).</summary>
        protected readonly Dictionary<Hero, double> Eats = new Dictionary<Hero, double>(), Room = new Dictionary<Hero, double>();
        /// <summary>The way's length for every pair, and who was asked about.</summary>
        protected Func<MobileParty, MobileParty, double> Way;
        protected readonly List<string> WaysAsked = new List<string>();
        protected bool InventoryOpen;

        internal sealed class Said
        {
            public string Realm, Kind, Text, Party;
            public bool OnlyHistory;
            public override string ToString() => Kind + " to " + Realm + (OnlyHistory ? " (history only)" : "") + ": " + Text;
        }
        /// <summary>What was told to a realm, and what my message log showed.</summary>
        protected readonly List<Said> Told = new List<Said>();
        protected readonly List<string> Log = new List<string>();

        /// <summary>The way-finder and the siege as the game asks them, before this world puts its own answers in their place.</summary>
        protected readonly Func<MobileParty, MobileParty, double> OwnWay;
        protected readonly Func<Settlement, bool> OwnSiege;

        protected GrainWorld(string dir, Action<bool, string> check) : base(dir, check)
        {
            OwnWay = GrainGifts.WayLength;
            OwnSiege = GrainGifts.Besieged;
            InformationManager.DisplayMessageInternal += m => Log.Add(m?.Information ?? "");
        }

        // ---------- the world, made anew ----------

        protected static object Name(string words) => Activator.CreateInstance(Field(typeof(Hero), "_name").FieldType, words, null);

        /// <summary>A new campaign at the hour Start: everybody free, on the map and with an empty inventory; nothing on its way.</summary>
        protected void Anew(double hour = Start)
        {
            Directory.CreateDirectory(_dir);
            Settings.AgentDir = Path.Combine(_dir, "channel");
            Settings.Agent = "live";
            World_ = Bare<Campaign>();
            Put(null, "TimeTicksPerHour", 1000L, typeof(CampaignTime));
            Events = new CampaignEvents();
            Put(World_, "CampaignEvents", Events);
            Put(World_, "CampaignEventDispatcher", Activator.CreateInstance(typeof(CampaignEventDispatcher), All, null, new object[] { new CampaignEventReceiver[] { Events } }, null));
            var objects = Bare<CampaignObjectManager>();
            _alive = new MBList<Hero>();
            _dead = new MBList<Hero>();
            _parties = new MBList<MobileParty>();
            _kingdoms = new MBList<Kingdom>();
            _clansOfAll = new MBList<Clan>();
            Put(objects, "_mobileParties", _parties);
            Put(objects, "_lordParties", _parties);
            Put(objects, "_aliveHeroes", _alive);
            Put(objects, "_deadOrDisabledHeroes", _dead);
            Put(objects, "_kingdoms", _kingdoms);
            Put(objects, "_clans", _clansOfAll);
            Array finders = Array.CreateInstance(typeof(CampaignObjectManager).GetNestedType("ICampaignObjectType", BindingFlags.NonPublic), 5);
            void Finder<T>(int at, MBList<T> list) where T : MBObjectBase
                => finders.SetValue(Activator.CreateInstance(typeof(CampaignObjectManager).GetNestedType("CampaignObjectType`1", BindingFlags.NonPublic).MakeGenericType(typeof(T)), All, null, new object[] { list }, null), at);
            Finder(0, _dead);
            Finder(1, _alive);
            Finder(2, _clansOfAll);
            Finder(3, _kingdoms);
            Finder(4, _parties);
            Put(objects, "_objects", finders);
            Put(World_, "CampaignObjectManager", objects);
            var models = Bare<GameModels>();
            Put(models, "ArmyManagementCalculationModel", Bare<NoPrice>());
            Put(World_, "_gameModels", models);
            Put(null, "Current", World_, typeof(Campaign));
            At(hour);

            // grain, fish and sheep, as the game has them: grain and fish are food themselves, a sheep is meat for two
            ItemObject Item(string id, ItemObject.ItemTypeEnum type, bool food, float weight)
            {
                var i = Bare<ItemObject>();
                i.StringId = id;
                i.Type = type;
                Put(i, "IsFood", food);
                Put(i, "Weight", weight);
                Put(i, "Value", 10);
                Put(i, "Name", Name(id));
                return i;
            }
            ItemObject grain = Item("grain", ItemObject.ItemTypeEnum.Goods, true, 10f);
            Fish = Item("fish", ItemObject.ItemTypeEnum.Goods, true, 10f);
            Sheep = Item("sheep", ItemObject.ItemTypeEnum.Animal, false, 0f);
            Put(Sheep, "ItemComponent", Bare<HorseComponent>());   // nobody rides it: a herd animal, and two pieces of meat
            var items = Bare<DefaultItems>();
            Put(items, "_itemGrain", grain);
            Put(World_, "DefaultItems", items);

            _heroes.Clear();
            _raised = 0;
            Besieged.Clear();
            Eats.Clear();
            Room.Clear();
            My = Realm("player_k", "Kingdom of Arnor");
            Mordor = Realm("mordor", "Mordor");
            Clan mine = House("clan_mine", My), girion = House("clan_girion", My), brand = House("clan_brand", My), hired = House("clan_hired", My), gothmog = House("clan_gothmog", Mordor), shagrat = House("clan_shagrat", Mordor);
            Put(My, "_rulingClan", mine);
            Put(hired, "IsUnderMercenaryService", true);
            // every lord has a place of his own on the map, his name isn't his id, and no name holds another
            Me = Lord("main_hero", "Aragorn", mine, 100, 100);
            Put(World_, "PlayerDefaultFaction", mine);
            var body = Bare<CharacterObject>();
            Put(body, "_heroObject", Me);
            var game = Bare<Game>();
            Put(game, "PlayerTroop", body);
            Put(null, "_current", game, typeof(Game));
            Put(World_, "MainParty", Me.PartyBelongedTo);
            Girion = Lord("lord_girion", "Girion", girion, 130, 140);
            Son = Lord("lord_son", "Bain", girion, 150, 100);
            Brand = Lord("lord_brand", "Brand", brand, 100, 160);
            Hired = Lord("lord_hired", "Dernhelm", hired, 90, 90);
            Cousin = Lord("lord_cousin", "Halbarad", mine, 110, 95);
            Gothmog = Lord("lord_gothmog", "Gothmog", gothmog, 400, 400);
            Shagrat = Lord("lord_shagrat", "Shagrat", shagrat, 430, 440);
            Gorbag = Lord("lord_gorbag", "Gorbag", shagrat, 460, 400);
            Ufthak = Lord("lord_ufthak", "Ufthak", gothmog, 405, 390);
            foreach (Clan c in new[] { mine, girion, brand, hired, gothmog, shagrat }) Put(c, "_leader", c.Heroes[0]);
            // one who rides with me and leads nobody, and one who sits at home
            Aide = Lord("lord_aide", "Legolas", mine, 0, 0, false);
            Put(Aide, "_partyBelongedTo", Me.PartyBelongedTo);
            Idle = Lord("lord_idle", "Hirgon", brand, 0, 0, false);

            MBObjectManager.Init();
            MBObjectManager.Instance.RegisterType<Settlement>("Settlement", "Settlements", 4u);
            Castle = Place("castle_mine");
            Town = Place("town_dale");
            Village = Place("village_bree");
            Theirs = Place("castle_mordor");

            Bridge.Seats = new List<Kingdom> { My, Mordor };
            Bridge.Running = true;
            Told.Clear();
            Log.Clear();
            WaysAsked.Clear();
            Way = (from, to) => 50;
            InventoryOpen = false;
            Hooks();
            GrainGifts.Reset();
        }

        /// <summary>What the shared part asks the game, answered here (the contract's own hooks).</summary>
        private void Hooks()
        {
            GrainGifts.WayLength = (from, to) => { WaysAsked.Add(from?.StringId + " > " + to?.StringId); return Way(from, to); };
            GrainGifts.Eats = p => p?.LeaderHero != null && Eats.TryGetValue(p.LeaderHero, out double e) ? e : 10;
            GrainGifts.Room = p => p?.LeaderHero != null && Room.TryGetValue(p.LeaderHero, out double r) ? r : 1000000;
            GrainGifts.InventoryOpen = () => InventoryOpen;
            GrainGifts.Besieged = s => s != null && Besieged.Contains(s);
            GrainGifts.Tell = (realm, kind, text, party, only) => Told.Add(new Said { Realm = realm?.StringId, Kind = kind, Text = text ?? "", Party = party, OnlyHistory = only });
        }

        /// <summary>The game's clock shows this hour; nothing else happens.</summary>
        protected void At(double hour)
        {
            Now = hour;
            object time = FormatterServices.GetUninitializedObject(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker"));
            object ticks = CampaignTime.Hours(0);
            Field(typeof(CampaignTime), "_numTicks").SetValue(ticks, (long)Math.Round(hour * 1000));
            Put(time, "_numTicks", (long)Math.Round(hour * 1000));
            Put(World_, "MapTimeTracker", time);
        }

        /// <summary>The clock runs on to this hour, and at every full hour on the way the game calls for what is due.</summary>
        protected void Until(double hour, Action<double> each = null)
        {
            for (double h = Math.Floor(Now) + 1; h <= hour + 1e-9; h++)
            {
                At(h);
                GrainGifts.Hour(h);
                each?.Invoke(h);
            }
            if (hour > Now) At(hour);
        }

        protected Kingdom Realm(string id, string name)
        {
            var k = Bare<Kingdom>();
            k.StringId = id;
            Put(k, "_clans", new MBList<Clan>());
            Put(k, "Name", Name(name));
            Lists(k);
            _kingdoms.Add(k);
            return k;
        }

        protected Clan House(string id, Kingdom realm)
        {
            var c = Bare<Clan>();
            c.StringId = id;
            Put(c, "_kingdom", realm);
            Lists(c);
            ((MBList<Clan>)Field(typeof(Kingdom), "_clans").GetValue(realm)).Add(c);
            _clansOfAll.Add(c);
            return c;
        }

        protected Hero Lord(string id, string name, Clan of, float x, float y, bool leads = true)
        {
            var h = Bare<Hero>();
            h.StringId = id;
            Put(h, "_name", Name(name));
            Put(h, "_clan", of);
            Put(h, "_heroState", Hero.CharacterStates.Active);
            ((MBList<Hero>)of.Heroes).Add(h);
            _alive.Add(h);
            _heroes[id] = h;
            h.Gold = 500000;
            if (leads) Raises(h, x, y);
            return h;
        }

        protected Hero Who(string id) => _heroes[id];
        protected IEnumerable<Hero> Everyone => _heroes.Values;

        private Settlement Place(string id)
        {
            var s = Bare<Settlement>();
            s.StringId = id;
            MBObjectManager.Instance.RegisterObject(s);
            return s;
        }

        // ---------- what befalls a lord, as the game leaves him ----------

        /// <summary>He leads a new party, with nothing in its inventory.</summary>
        protected MobileParty Raises(Hero h, float x = 100, float y = 100)
        {
            var p = Bare<MobileParty>();
            p.StringId = "p_" + h.StringId.Replace("lord_", "") + (++_raised > 40 ? "_" + _raised : "");
            p.IsActive = true;
            var ai = Bare<MobilePartyAi>();
            Put(ai, "_mobileParty", p);
            Put(p, "Ai", ai);
            Put(p, "_attachedParties", new MBList<MobileParty>());
            Put(p, "_position", new CampaignVec2(new Vec2(x, y), true));
            var party = Bare<PartyBase>();
            Put(party, "MobileParty", p);
            Put(party, "ItemRoster", new ItemRoster());
            Put(party, "MemberRoster", Bare<TroopRoster>());
            Put(p, "Party", party);
            var his = Bare<LordPartyComponent>();
            Put(his, "_leader", h);
            Put(his, "Owner", h);
            Put(p, "_partyComponent", his);
            Put(p, "IsLordParty", true);
            Put(p, "_actualClan", h.Clan);
            Put(h, "_partyBelongedTo", p);
            _parties.Add(p);
            return p;
        }

        /// <summary>His party is gone from the map, and what it carried with it; my own only stands still.</summary>
        protected void LosesParty(Hero h)
        {
            MobileParty p = h.PartyBelongedTo;
            if (p == null) return;
            Put(p.PartyComponent, "_leader", null);
            p.IsActive = false;
            Put(p, "_currentSettlement", null);
            Put(h, "_partyBelongedTo", null);
            if (h != Me) _parties.Remove(p);
        }

        protected void Captured(Hero h) { LosesParty(h); Put(h, "_heroState", Hero.CharacterStates.Prisoner); }

        /// <summary>Free again, and leading a party: a new one, and I my old one.</summary>
        protected void Freed(Hero h)
        {
            Put(h, "_heroState", Hero.CharacterStates.Active);
            if (h != Me) { Raises(h); return; }
            MobileParty p = MobileParty.MainParty;
            p.IsActive = true;
            Put(p.PartyComponent, "_leader", h);
            Put(h, "_partyBelongedTo", p);
        }

        protected void Dies(Hero h)
        {
            LosesParty(h);
            Put(h, "_heroState", Hero.CharacterStates.Dead);
            _alive.Remove(h);
            _dead.Add(h);
        }

        protected static void Heads(Clan c, Hero h) => Put(c, "_leader", h);

        /// <summary>A clan goes over to another realm, or to none.</summary>
        protected static void Joins(Clan c, Kingdom realm)
        {
            if (c.Kingdom != null) ((MBList<Clan>)Field(typeof(Kingdom), "_clans").GetValue(c.Kingdom)).Remove(c);
            Put(c, "_kingdom", realm);
            if (realm != null) ((MBList<Clan>)Field(typeof(Kingdom), "_clans").GetValue(realm)).Add(c);
        }

        protected static void Enters(Hero h, Settlement s) => Put(h.PartyBelongedTo, "_currentSettlement", s);
        protected static void Leaves(Hero h) => Put(h.PartyBelongedTo, "_currentSettlement", null);

        /// <summary>He lies in the siege camp before that place.</summary>
        protected static void Camps(Hero h, Settlement before)
        {
            var siege = Bare<SiegeEvent>();
            Put(siege, "BesiegedSettlement", before);
            var camp = Bare<BesiegerCamp>();
            Put(camp, "SiegeEvent", siege);
            Put(h.PartyBelongedTo, "_besiegerCamp", camp);
        }

        // ---------- grain ----------

        protected static ItemRoster Bags(Hero h) => h.PartyBelongedTo.Party.ItemRoster;
        /// <summary>The grain in the inventory of the party he leads (none without one).</summary>
        protected static int Grain(Hero h) => h.PartyBelongedTo?.LeaderHero == h ? Bags(h).GetItemNumber(DefaultItems.Grain) : 0;
        protected static void SetGrain(Hero h, int amount) { int d = amount - Grain(h); if (d != 0) Bags(h).AddToCounts(DefaultItems.Grain, d); }
        protected static void SetFood(Hero h, ItemObject what, int amount) { int d = amount - Bags(h).GetItemNumber(what); if (d != 0) Bags(h).AddToCounts(what, d); }

        protected static List<GrainLoad> Loads => GrainGifts.OnTheWay.ToList();
        protected static int OnItsWay => Loads.Sum(l => l.Amount);
        /// <summary>All grain there is: in every inventory (those of lost parties are gone) and on its way.</summary>
        protected int Everything => _parties.Sum(p => p.Party.ItemRoster.GetItemNumber(DefaultItems.Grain)) + OnItsWay;

        protected static GrainLoad Send(Hero from, Hero to, int amount, double keep, string by, out string refusal) => GrainGifts.Send(from, to, amount, keep, by, out refusal);
        protected static GrainLoad Send(Hero from, Hero to, int amount) => GrainGifts.Send(from, to, amount, 0, from == Hero.MainHero ? "hand" : "agent", out _);

        protected static string Shown(GrainLoad l)
            => l == null ? "no load" : "#" + l.Id + " " + l.Amount + " from " + l.Giver + " to " + l.Lord + ", realm " + l.Realm + ", sent " + l.SentAt.ToString("0.###") + ", there " + l.ArrivesAt.ToString("0.###") + (l.Back ? ", back" : "") + (l.Mine ? ", mine" : "") + ", by " + l.By;
        protected static string ShownAll => Loads.Count == 0 ? "nothing on its way" : string.Join("; ", Loads.Select(Shown));

        // ---------- words ----------

        /// <summary>Are these numbers in the text, each by itself, however it is written (1,000 or 1000)?</summary>
        protected static bool Has(string text, params int[] numbers) => text != null && numbers.All(n => Regex.IsMatch(Regex.Replace(text, @"(?<=\d)[,.'\u00A0 ](?=\d{3}(?!\d))", ""), @"(?<![\d])" + n + @"(?!\d)"));
        /// <summary>Does the text say this hour: as the calendar writes it, or as so many hours from now?</summary>
        protected static bool SaysHour(string text, double hour, double now)
            => text != null && (text.Contains(Text.When(hour)) || text.Contains(Calendar.WhenShort(hour)) || Regex.IsMatch(text, @"(?<![\d.])" + Math.Round(hour - now) + @"(\.0)?\s*(h\b|hours?\b)"));
        /// <summary>A text without its numbers, dates and names, so that two reasons can be told apart.</summary>
        protected string Reason(string text)
        {
            string t = text ?? "";
            foreach (Hero h in Everyone) t = t.Replace(h.StringId, "@").Replace(BannerlordAgents.Names.Hero(h), "@");
            return Regex.Replace(Regex.Replace(t, @"(Spring|Summer|Autumn|Winter|Fall) \d+(, \d+)?(, \d\d:\d\d)?", "#"), @"\d+", "#").Trim();
        }

        protected static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6 || a.Equals(b);
        protected static double N(object number) => Convert.ToDouble(number, System.Globalization.CultureInfo.InvariantCulture);
    }
}
