using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Tools;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Map;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Buildings;
using TaleWorlds.CampaignSystem.Siege;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// A front in my lieutenant's hands, as it goes in the game (unit front-talk): how its card begins by my yes, which of its orders reach the game, my own orders to its lords, taking it back,
        /// answers that come late or not at all, saves and loads, its reports, the window. Written from the entries lieutenant.hands-over and lieutenant.task* and from the contract handed-over,
        /// part 3, alone. It runs on the game's own types, bare, in a domain of its own that finds the game's DLLs (read only, no game started). What the entries leave open isn't checked.
        /// </summary>
        private static void FrontTalkUnitTests(string root, params string[] only)
        {
            AppDomain own = AppDomain.CreateDomain("a front in my lieutenant's hands, its talk", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (FrontTalkUnitBench)own.CreateInstanceAndUnwrap(typeof(FrontTalkUnitBench).Assembly.FullName, typeof(FrontTalkUnitBench).FullName);
                foreach (string line in bench.Run(Path.Combine(root, "front-talk-unit"), only))
                    if (line[0] == ' ') Console.WriteLine(line);
                    else Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        /// <summary>"SmokeTest --front-talk-unit [words]": these checks alone; with words, only the parts whose name holds one of them ("yes", "chance", "taking", ...; each part's name and time is printed after it), "backwards" for the last part first.</summary>
        private static int FrontTalkUnitAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-front-talk-unit");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return FrontTalkUnitAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int FrontTalkUnitAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            FrontTalkUnitTests(root, only);
            Console.WriteLine(_failures == 0 ? "\nALL FRONT-TALK CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }
    }

    /// <summary>The checks of front-talk in a domain that has the game's DLLs. Each line it returns is a check, "+" or "-" and its words, or a remark that begins with a space.</summary>
    internal sealed class FrontTalkUnitBench : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();

        public string[] Run(string dir, string[] only)
        {
            InstalledGame.Find();
            return Checks(dir, only);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string[] Checks(string dir, string[] only)
        {
            try { new FrontTalkUnitWalk(dir, (ok, what) => _lines.Add((ok ? "+" : "-") + what.Replace("\r\n", " / ").Replace("\n", " / ")), _lines.Add).Run(only); }
            catch (Exception e) { _lines.Add("-contract For the checks: a front could be walked on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        /// <summary>A game's thread of the module's own must not outlive the domain's checks.</summary>
        public override object InitializeLifetimeService() => null;
    }

    /// <summary>
    /// What the checks need of the unit beyond the names the contract gives, all in one place and looked up as they run: the look of a frame on the game's thread, and real time. If the unit calls them
    /// something else, only this class changes.
    /// </summary>
    internal static class FrontTalkUnitDoors
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly MethodInfo Look = typeof(FrontTalk).GetMethod("Frame", Any, null, Type.EmptyTypes, null);
        private static readonly MemberInfo Clock = (MemberInfo)typeof(FrontTalk).GetField("Real", Any) ?? typeof(FrontTalk).GetProperty("Real", Any);

        /// <summary>How long the task waits for an answer, in seconds (lieutenant.task-waits: 180).</summary>
        public static double Waits => typeof(FrontClock).GetField("WaitsSeconds", Any)?.GetValue(null) is object f ? Convert.ToDouble(f) : typeof(FrontClock).GetProperty("WaitsSeconds", Any)?.GetValue(null) is object p ? Convert.ToDouble(p) : 180;

        /// <summary>My yes to proposals of the task, as my lieutenant's answer writes it: those with these numbers, or all that wait.</summary>
        public static string Agree(params int[] numbers) => "\"task\": {\"do\": \"agree\"" + (numbers.Length > 0 ? ", \"proposals\": [" + string.Join(", ", numbers) + "]" : "") + "}";

        /// <summary>My no to them.</summary>
        public static string Refuse(params int[] numbers) => Agree(numbers).Replace("\"agree\"", "\"refuse\"");

        public static string Missing => (Look == null ? "FrontTalk.Frame() " : "") + (Clock == null ? "FrontTalk.Real, a Func<DateTime>" : "");

        public static void Real(Func<DateTime> now)
        {
            if (Clock is FieldInfo f) f.SetValue(null, now);
            else if (Clock is PropertyInfo p) p.SetValue(null, now);
        }

        /// <summary>One frame, as the game draws it.</summary>
        public static void Frame()
        {
            LieutenantWindow.Frame();
            try { Look?.Invoke(null, null); }
            catch (TargetInvocationException e) { throw new InvalidOperationException("FrontTalk.Frame() broke off", e.InnerException); }
        }
    }

    internal sealed class FrontTalkUnitWalk : LieutenantWorld
    {
        private const double Start = 112000;
        private static double Waits => FrontTalkUnitDoors.Waits;
        private readonly Action<string> _remark;
        public FrontTalkUnitWalk(string dir, Action<bool, string> check, Action<string> remark) : base(dir, check) { _remark = remark; }

        public void Run(string[] only)
        {
            only = only ?? new string[0];
            Settings.Notify = false;
            Settings.Agent = "live";
            Live.CampaignRunning = true;
            Diag.StartLaunch();
            if (FrontTalkUnitDoors.Missing.Length > 0 || GroupPieces.First) _check(FrontTalkUnitDoors.Missing.Length == 0, "contract 3: a check can bring a frame and real time (missing: " + (FrontTalkUnitDoors.Missing.Length == 0 ? "nothing" : FrontTalkUnitDoors.Missing) + ")");
            new Harmony("smoketest.front-talk-unit").Patch(AccessTools.Method(typeof(Orders), "FromAgent"), prefix: new HarmonyMethod(typeof(FrontTalkUnitWalk).GetMethod(nameof(Reaches), BindingFlags.Static | BindingFlags.NonPublic)));
            // a lord who leaves an army is drawn anew on the map, by models this bench hasn't
            new Harmony("smoketest.front-talk-unit").Patch(AccessTools.Method(typeof(PartyBase), "UpdateVisibilityAndInspected"), prefix: new HarmonyMethod(typeof(FrontTalkUnitWalk).GetMethod(nameof(Undrawn), BindingFlags.Static | BindingFlags.NonPublic)));
            InformationManager.DisplayMessageInternal += m => _log.Add(m?.Information ?? "");
            InformationManager.OnShowInquiry += (d, pause, first) => _popups.Add(d?.Text ?? "?");
            InformationManager.OnShowTextInquiry += (d, pause, first) => _popups.Add(d?.Text ?? "?");
            MBInformationManager.OnShowMultiSelectionInquiry += (d, pause, first) => _popups.Add(d?.DescriptionText ?? "?");
            var parts = new List<KeyValuePair<string, Action>>();
            void Part(string name, Action a) => parts.Add(new KeyValuePair<string, Action>(name, a));
            Part("the card and my yes", CardAndYes);
            Part("what is no yes", NoYes);
            Part("yes by chance", YesByChance);
            Part("changed by my words", Changed);
            Part("a changed card and the orders under way", UnderWay);
            Part("a changed card and what comes next", ComesNext);
            Part("a changed card and those it takes off", TakenOff);
            Part("a changed card and its limit", LimitChanged);
            Part("a changed card and its limit, next orders", LimitComesNext);
            Part("orders within the card", Within);
            Part("orders beyond the card", Beyond);
            Part("orders beyond the card, oddly written", OddlyWritten);
            Part("orders by chance", OrdersByChance);
            Part("orders that cost my clan influence", MyInfluence);
            Part("orders that empty a place together", Together);
            Part("the edge of its area", TheEdge);
            Part("who is on the way", OnTheWay);
            Part("told again", ToldAgain);
            Part("two proposals", TwoProposals);
            Part("my own order through my lieutenant", MineByLieutenant);
            Part("my own order in the panel", MineInPanel);
            Part("my own order, called to my army", MineToArmy);
            Part("my own order while others wait", MineWhileWaiting);
            Part("my own order and the way back", MineAndBack);
            Part("my own order for one who leads an army", MineAndHisArmy);
            Part("my own order after my yes to a proposal", MineAfterMyYes);
            Part("my own order as I save", MineAsISave);
            Part("my own order before my yes", MineBeforeYes);
            Part("my yes to what the task proposed", MyLeave);
            Part("my yes written out as an order", WrittenOut);
            Part("my yes to gold the task proposed", GoldProposed);
            Part("my no to what the task proposed", MyNo);
            Part("the very same order", VerySame);
            Part("what waits for my yes at a save", YesAtASave);
            Part("a way out past a besieged castle", WayOut);
            Part("a way out when none is free", NoneFree);
            Part("what I order after its end", AfterItsEnd);
            Part("what its messages say beside", BesideTheNews);
            Part("whose answer it is", WhoseAnswer);
            Part("what is no order and no word of mine", NoWordOfMine);
            Part("my own orders by chance", MineByChance);
            Part("taking it back by the button", BackByButton);
            Part("taking it back in words", BackInWords);
            Part("taking it back: answers and orders on the way", BackOnTheWay);
            Part("taking it back: the lords", BackTheLords);
            Part("taking it back by chance", BackByChance);
            Part("no answer", NoAnswer);
            Part("answers that can't be read", CantBeRead);
            Part("answers that aren't its own", NotItsOwn);
            Part("something changed meanwhile", Meanwhile);
            Part("a save at every stage", SavesAtEveryStage);
            Part("a save from before", SaveFromBefore);
            Part("the save's own file", SavesFile);
            Part("saves by chance", SavesByChance);
            Part("its news", ItsNews);
            Part("the game's speed", Speed);
            Part("the interval", Interval);
            Part("a report", AReport);
            Part("orders told as they are", OrdersTold);
            Part("a question", AQuestion);
            Part("my lieutenant hears of it", LieutenantHears);
            Part("without a task", WithoutATask);
            Part("the window", TheWindow);
            Part("its end", ItsEnd);
            if (only.Contains("backwards")) { parts.Reverse(); only = only.Where(w => w != "backwards").ToArray(); }
            foreach (KeyValuePair<string, Action> p in parts)
            {
                if (only.Length > 0 && !only.Any(p.Key.Contains) || !GroupPieces.Has(p.Key, "orders within the card", "my own order through my lieutenant", "my own orders by chance")) continue;
                var clock = Stopwatch.StartNew();
                try { Anew(); p.Value(); }
                catch (Exception e) { _check(false, "contract 3, " + p.Key + ": could be walked to its end: " + e.ToString().Replace("\r\n", " | ")); }
                _remark(" (" + p.Key + ": " + clock.ElapsedMilliseconds + " ms)");
            }
            if (_hourTrouble != null) _remark(" (an hour of the game couldn't be read whole here: " + _hourTrouble + ")");
        }

        // ---------- the world ----------

        private Campaign _campaign;
        private Kingdom _my, _mordor, _rohan;
        private Hero _me, _girion, _brand, _beorn, _dain, _cousin, _elf, _gothmog, _shagrat, _eomer;
        private Hero[] _orcs;   // the lords of Mordor who can come as a host: five, from which number on a group of enemies counts as one (reports.host-lords)
        private Settlement _castle, _town, _village, _far, _morgul, _ungol, _barad, _within, _beyond;
        private MBList<Hero> _alive, _dead;
        private MBList<MobileParty> _parties;
        private readonly Dictionary<string, Hero> _who = new Dictionary<string, Hero>();
        private readonly List<Settlement> _places = new List<Settlement>();
        private int _games;
        private double _now;
        private float _inMorgul = 4000;   // how strong the garrison of Minas Morgul is
        private TimeSpan _ahead;
        private string _hourTrouble;
        private readonly List<string> _log = new List<string>(), _popups = new List<string>();
        /// <summary>The orders that reached the game (Orders.FromAgent), whoever gave them.</summary>
        private static readonly List<AgentChannel.AgentOrder> Reached = new List<AgentChannel.AgentOrder>();
        private static void Reaches(AgentChannel.AgentOrder a) => Reached.Add(a);
        private static bool Undrawn() => false;

        /// <summary>My realm is at war with Mordor and with nobody else.</summary>
        private sealed class Wars : DefaultDiplomacyModel
        {
            private static bool At(IFaction a, IFaction b) => a != null && b != null && (a.MapFaction?.StringId == "mordor") != (b.MapFaction?.StringId == "mordor") && a.MapFaction?.StringId != "rohan" && b.MapFaction?.StringId != "rohan";
            public override DiplomacyStance? GetShallowDiplomaticStance(IFaction a, IFaction b) => At(a, b) ? DiplomacyStance.War : DiplomacyStance.Neutral;
            public override DiplomacyStance GetDefaultDiplomaticStance(IFaction a, IFaction b) => At(a, b) ? DiplomacyStance.War : DiplomacyStance.Neutral;
            public override bool IsAtConstantWar(IFaction a, IFaction b) => false;
        }

        private sealed class NoRoads : DefaultMapDistanceModel
        {
            public override (Settlement, bool) GetClosestEntranceToFace(PathFaceRecord face, MobileParty.NavigationType navigationCapabilities) => (null, false);
        }

        /// <summary>To call a lord of another clan costs so much, and so does cohesion for an army with one in it; within one clan both are free.</summary>
        private sealed class Prices : DefaultArmyManagementCalculationModel
        {
            public static int Call, Cohesion;
            public override float MaximumDistanceToCallToArmy => 1000f;
            public override int CalculatePartyInfluenceCost(MobileParty leader, MobileParty party) => party?.LeaderHero?.Clan == leader?.LeaderHero?.Clan ? 0 : Call;
            public override int CalculateTotalInfluenceCost(Army army, float percentage) => army?.Parties?.Any(p => p.LeaderHero?.Clan != army.LeaderParty.LeaderHero?.Clan) == true ? Cohesion : 0;
            public override ExplainedNumber CalculateDailyCohesionChange(Army army, bool includeDescriptions = false) => default(ExplainedNumber);
        }

        /// <summary>What the bridge hears of armies from the game (BridgeBehavior).</summary>
        private sealed class Armies : CampaignEventReceiver
        {
            public override void OnPartyJoinedArmy(MobileParty p) => Orders.JoinedArmy(p);
            public override void OnPartyRemovedFromArmy(MobileParty p) => Orders.LeftArmy(p);
        }

        private static object Named(string words) => Activator.CreateInstance(Field(typeof(Hero), "_name").FieldType, words, null);
        private static CampaignVec2 Spot(double x, double y) => new CampaignVec2(new Vec2((float)x, (float)y), true);

        /// <summary>
        /// A new campaign, nothing said yet. My realm holds Ithil Gate (a castle), Dale (a town) and Bree (a village) at the front, and Fornost far off; Mordor holds Minas Morgul and Cirith Ungol close by
        /// and Barad-dûr far away. Girion, Brand, Beorn and Dain will be on the card, my cousin Halbarad and Thranduil not. Éomer serves a third realm.
        /// </summary>
        private void Anew(string campaign = null, bool edge = false)
        {
            Quiet();
            Directory.CreateDirectory(_dir);
            foreach (string f in new[] { Path.Combine(_dir, "lieutenant") }) if (campaign == null && Directory.Exists(f)) { Background.Ask(() => { Files.CloseAll(); return true; }, 20000, out bool _); try { Directory.Delete(f, true); } catch (IOException) { } }
            Settings.AgentDir = Path.Combine(_dir, "channel");
            _campaign = Bare<Campaign>();
            _inMorgul = 4000;
            Put(null, "TimeTicksPerHour", 1000L, typeof(CampaignTime));
            Put(_campaign, "CampaignEventDispatcher", Activator.CreateInstance(typeof(CampaignEventDispatcher), All, null, new object[] { new CampaignEventReceiver[] { new Armies() } }, null));
            var objects = Bare<CampaignObjectManager>();
            _alive = new MBList<Hero>();
            _dead = new MBList<Hero>();
            _parties = new MBList<MobileParty>();
            var kingdoms = new MBList<Kingdom>();
            var clans = new MBList<Clan>();
            var places = new MBList<Settlement>();
            Put(objects, "_mobileParties", _parties);
            Put(objects, "_lordParties", _parties);
            Put(objects, "_aliveHeroes", _alive);
            Put(objects, "_deadOrDisabledHeroes", _dead);
            Put(objects, "_kingdoms", kingdoms);
            Put(objects, "_clans", clans);
            Put(objects, "Settlements", places);
            Array finders = Array.CreateInstance(typeof(CampaignObjectManager).GetNestedType("ICampaignObjectType", BindingFlags.NonPublic), 5);
            void Finder<T>(int at, MBList<T> list) where T : MBObjectBase
                => finders.SetValue(Activator.CreateInstance(typeof(CampaignObjectManager).GetNestedType("CampaignObjectType`1", BindingFlags.NonPublic).MakeGenericType(typeof(T)), All, null, new object[] { list }, null), at);
            Finder(0, _dead);
            Finder(1, _alive);
            Finder(2, clans);
            Finder(3, kingdoms);
            Finder(4, _parties);
            Put(objects, "_objects", finders);
            Put(_campaign, "CampaignObjectManager", objects);
            var models = Bare<GameModels>();
            Put(models, "ArmyManagementCalculationModel", Bare<Prices>());
            Put(models, "MapDistanceModel", Bare<NoRoads>());
            Put(models, "PartyNavigationModel", Bare<DefaultPartyNavigationModel>());
            Put(models, "DiplomacyModel", Bare<Wars>());
            Put(_campaign, "_gameModels", models);
            Put(null, "Current", _campaign, typeof(Campaign));
            At(Start);
            Pace(CampaignTimeControlMode.StoppableFastForward);

            Kingdom Realm(string id, string name)
            {
                var k = Bare<Kingdom>();
                k.StringId = id;
                Put(k, "_clans", new MBList<Clan>());
                Put(k, "Name", Named(name));
                Lists(k);
                kingdoms.Add(k);
                return k;
            }
            Clan House(string id, Kingdom realm)
            {
                var c = Bare<Clan>();
                c.StringId = id;
                Put(c, "_kingdom", realm);
                Lists(c);
                ((MBList<Clan>)Field(typeof(Kingdom), "_clans").GetValue(realm)).Add(c);
                clans.Add(c);
                return c;
            }
            _who.Clear();
            _my = Realm("player_k", "Arnor");
            _mordor = Realm("mordor", "Mordor");
            _rohan = Realm("rohan", "Rohan");
            Clan mine = House("clan_mine", _my), girion = House("clan_girion", _my), brand = House("clan_brand", _my), beorn = House("clan_beorn", _my), dain = House("clan_dain", _my), elf = House("clan_elf", _my);
            Clan gothmog = House("clan_gothmog", _mordor), shagrat = House("clan_shagrat", _mordor), eomer = House("clan_eomer", _rohan);
            Put(_my, "_rulingClan", mine);
            _me = Lord("main_hero", "Aragorn", mine, 100, 90, 900);
            Put(_campaign, "PlayerDefaultFaction", mine);
            var body = Bare<CharacterObject>();
            Put(body, "_heroObject", _me);
            var game = Bare<Game>();
            Put(game, "PlayerTroop", body);
            Put(null, "_current", game, typeof(Game));
            Put(_campaign, "MainParty", _me.PartyBelongedTo);
            _girion = Lord("lord_girion", "Girion", girion, 105, 104, 210);
            _brand = Lord("lord_brand", "Brand", brand, 155, 104, 320);
            _beorn = Lord("lord_beorn", "Beorn", beorn, 116, 118, 430);
            _dain = Lord("lord_dain", "Dain", dain, 150, 92, 541);
            _cousin = Lord("lord_cousin", "Halbarad", mine, 110, 90, 150);
            _elf = Lord("lord_elf", "Thranduil", elf, 168, 108, 260);
            _gothmog = Lord("lord_gothmog", "Gothmog", gothmog, 121, 131, 60);   // too few to be a danger to anybody by himself
            _shagrat = Lord("lord_shagrat", "Shagrat", shagrat, 490, 500, 800);
            _eomer = Lord("lord_eomer", "Eomer", eomer, 130, 95, 400);
            _orcs = new[] { _gothmog, _shagrat, Lord("lord_gorbag", "Gorbag", gothmog, 480, 470, 50), Lord("lord_ufthak", "Ufthak", shagrat, 460, 500, 50), Lord("lord_lugdush", "Lugdush", shagrat, 500, 460, 50) };
            foreach (Clan c in new[] { mine, girion, brand, beorn, dain, elf, gothmog, shagrat, eomer }) Put(c, "_leader", c.Heroes[0]);

            MBObjectManager.Init();
            MBObjectManager.Instance.RegisterType<Settlement>("Settlement", "Settlements", 4u);
            _places.Clear();
            Settlement Place(string id, string name, string kind, Clan of, double x, double y, Settlement bound = null)
            {
                var s = Bare<Settlement>();
                s.StringId = id;
                Put(s, "_name", Named(name));
                Put(s, "_position", Spot(x, y));
                Put(s, "GatePosition", Spot(x, y));
                Put(s, "_boundVillages", new MBList<Village>());
                Put(s, "_partiesCache", new MBList<MobileParty>());
                var party = Bare<PartyBase>();
                Put(party, "Settlement", s);
                Put(party, "MemberRoster", Bare<TroopRoster>());
                Put(party, "ItemRoster", new ItemRoster());
                Put(s, "Party", party);
                SettlementComponent what;
                if (kind == "village")
                {
                    var v = Bare<Village>();
                    Put(v, "_bound", bound);
                    s.Village = v;
                    ((MBList<Village>)Field(typeof(Settlement), "_boundVillages").GetValue(bound)).Add(v);
                    what = v;
                }
                else
                {
                    var t = Bare<Town>();
                    Put(t, "_isCastle", kind == "castle");
                    Put(t, "_ownerClan", of);
                    Put(t, "Buildings", new MBList<Building>());
                    Put(t, "BuildingsInProgress", new Queue<Building>());
                    s.Town = t;
                    what = t;
                }
                Put(what, "_owner", party);
                Put(s, "SettlementComponent", what);
                MBObjectManager.Instance.RegisterObject(s);
                places.Add(s);
                _places.Add(s);
                return s;
            }
            _castle = Place("castle_hold", "Ithil Gate", "castle", mine, 100, 100);
            _town = Place("town_dale", "Dale", "town", girion, 160, 100);
            _village = Place("village_bree", "Bree", "village", null, 125, 108, _castle);
            _far = Place("castle_far", "Fornost", "castle", brand, 400, 400);
            _morgul = Place("castle_morgul", "Minas Morgul", "castle", gothmog, 118, 135);
            _ungol = Place("castle_ungol", "Cirith Ungol", "castle", shagrat, 137, 128);
            _barad = Place("castle_barad", "Barad-dur", "castle", shagrat, 500, 500);
            _mine = _castle.Town;
            // two castles of mine at the edge of the card's area: 44 and 46 from Ithil Gate, its nearest place, and farther from the others
            _within = edge ? Place("castle_within", "Annuminas", "castle", mine, 56, 100) : null;
            _beyond = edge ? Place("castle_beyond", "Tharbad", "castle", mine, 100, 54) : null;

            Bridge.CampaignId = campaign ?? "front-" + ++_games;
            Bridge.Seats = new List<Kingdom> { _my, _mordor };
            Bridge.Running = true;
            PartyAIControls.SubModule.PartySettingsManager = new PartyAIControls.CampaignBehaviors.PartyAIClanPartySettingsManager();
            TFAOMFixes.VassalArmies.Raiding.Clear();
            TFAOMFixes.VassalArmies.Raised.Clear();
            Prices.Call = Prices.Cohesion = 0;
            TFAOMFixes.VassalOrders.Commanded.Clear();
            foreach (Hero h in _who.Values.Where(h => h.MapFaction == _my && h != _me)) TFAOMFixes.VassalOrders.Commanded.Add(h.StringId);
            Mod(true);
            _ahead = TimeSpan.Zero;
            FrontTalkUnitDoors.Real(() => DateTime.UtcNow + _ahead);
            Names.Clear();
            string id0 = Bridge.CampaignId;
            Background.Ask(() => { Brain.Reset(id0, double.NaN, new List<AgentConfig>(), null); return true; }, 20000, out bool _);
            Loaded(null);
            _log.Clear();
            _popups.Clear();
            Reached.Clear();
            Mark();
        }

        private Hero Lord(string id, string name, Clan of, double x, double y, int men)
        {
            var h = Bare<Hero>();
            h.StringId = id;
            Put(h, "_name", Named(name));
            Put(h, "_clan", of);
            Put(h, "_heroState", Hero.CharacterStates.Active);
            Put(h, "Occupation", Occupation.Lord);
            ((MBList<Hero>)of.Heroes).Add(h);
            _alive.Add(h);
            _who[id] = h;
            h.Gold = 500000;
            Raises(h, x, y, men);
            return h;
        }

        private MobileParty Raises(Hero h, double x, double y, int men)
        {
            var p = Bare<MobileParty>();
            p.StringId = "p_" + h.StringId.Replace("lord_", "");
            p.IsActive = true;
            var ai = Bare<MobilePartyAi>();
            Put(ai, "_mobileParty", p);
            Put(p, "Ai", ai);
            Put(p, "_attachedParties", new MBList<MobileParty>());
            Put(p, "_position", Spot(x, y));
            var party = Bare<PartyBase>();
            Put(party, "MobileParty", p);
            Put(party, "ItemRoster", new ItemRoster());
            var men0 = Bare<TroopRoster>();
            Put(men0, "_totalRegulars", men - 1);
            Put(men0, "_totalHeroes", 1);
            Put(party, "MemberRoster", men0);
            Put(party, "PrisonRoster", Bare<TroopRoster>());
            Put(party, "_cachedEstimatedStrength", (float)men);
            Put(party, "_lastEstimatedStrengthVersionNo", 0);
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

        private static int Men(Hero h) => h.PartyBelongedTo?.LeaderHero == h ? h.PartyBelongedTo.MemberRoster.TotalManCount : 0;

        /// <summary>He leads so many men now.</summary>
        private static void Leads(Hero h, int men)
        {
            Put(h.PartyBelongedTo.MemberRoster, "_totalRegulars", men - 1);
            Put(h.PartyBelongedTo.Party, "_cachedEstimatedStrength", (float)men);
        }

        /// <summary>He stands there now, inside that place or in the open.</summary>
        private static void Stands(Hero h, double x, double y, Settlement inside = null)
        {
            Put(h.PartyBelongedTo, "_position", Spot(x, y));
            Put(h.PartyBelongedTo, "_currentSettlement", inside);
        }

        /// <summary>Mordor's five lords stand together there, each with so many men.</summary>
        private void HostAt(double x, double y, int men) { foreach (Hero h in _orcs) { Stands(h, x, y); Leads(h, men); } }

        private void LosesParty(Hero h)
        {
            MobileParty p = h.PartyBelongedTo;
            if (p == null) return;
            Put(p.PartyComponent, "_leader", null);
            p.IsActive = false;
            Put(h, "_partyBelongedTo", null);
            _parties.Remove(p);
            Orders.EndFor(p, "his party is gone", "destroyed");
        }
        private void Captured(Hero h) { LosesParty(h); Put(h, "_heroState", Hero.CharacterStates.Prisoner); }
        private void Dies(Hero h) { LosesParty(h); Put(h, "_heroState", Hero.CharacterStates.Dead); _alive.Remove(h); _dead.Add(h); }

        /// <summary>He lies in the siege camp before that place, or in none.</summary>
        private static void Camps(Hero h, Settlement before)
        {
            BesiegerCamp camp = null;
            if (before != null)
            {
                camp = Bare<BesiegerCamp>();
                var siege = Bare<SiegeEvent>();
                Put(siege, "BesiegedSettlement", before);
                Put(siege, "BesiegerCamp", camp);
                Put(camp, "SiegeEvent", siege);
                Put(camp, "_faction", h.MapFaction);
                Put(camp, "_leaderParty", h.PartyBelongedTo);
                Put(camp, "_besiegerParties", new MBList<MobileParty> { h.PartyBelongedTo });
                before.SiegeEvent = siege;
            }
            Put(h.PartyBelongedTo, "_besiegerCamp", camp);
        }

        private static void Fights(Hero h, bool on)
        {
            MapEventSide side = null;
            if (on)
            {
                side = Bare<MapEventSide>();
                Put(side, "_mapEvent", Bare<MapEvent>());
            }
            Put(h.PartyBelongedTo.Party, "_mapEventSide", side);
        }

        /// <summary>I call him into my army on the game's own screen, or let him go again.</summary>
        private void Calls(Hero h, bool into = true)
        {
            MobileParty p = h.PartyBelongedTo, mine = _me.PartyBelongedTo;
            if (!into) { Put(p, "_army", null); Orders.LeftArmy(p); return; }
            Army army = mine.Army;
            if (army == null)
            {
                army = Bare<Army>();
                Put(army, "LeaderParty", mine);
                Put(army, "_parties", new MBList<MobileParty> { mine });
                Put(mine, "_army", army);
            }
            ((MBList<MobileParty>)Field(typeof(Army), "_parties").GetValue(army)).Add(p);
            Put(p, "_army", army);
            Orders.JoinedArmy(p);
        }

        /// <summary>He leads an army of his own, and these march in it: the first has reached him, the others are still on their way to him.</summary>
        private static void Marches(Hero leader, params Hero[] with)
        {
            MobileParty first = leader.PartyBelongedTo;
            Army army = Bare<Army>();
            var all = new MBList<MobileParty> { first };
            Put(army, "LeaderParty", first);
            Put(army, "_parties", all);
            Put(first, "_army", army);
            foreach (MobileParty p in with.Select(h => h.PartyBelongedTo))
            {
                if (all.Count == 1) { Put(p, "_attachedTo", first); ((MBList<MobileParty>)Field(typeof(MobileParty), "_attachedParties").GetValue(first)).Add(p); }
                all.Add(p);
                Put(p, "_army", army);
                Orders.JoinedArmy(p);
            }
        }
        /// <summary>He marches in that lord's army, and no order holds him.</summary>
        private static bool With(Hero h, Hero leader) => h.PartyBelongedTo.Army != null && h.PartyBelongedTo.Army.LeaderParty == leader.PartyBelongedTo && !Orders.Holds(h.PartyBelongedTo);
        private static string Where(Hero h) => Names.Hero(h) + " " + (h.PartyBelongedTo.Army == null ? "marches in no army" : "marches with " + Names.Hero(h.PartyBelongedTo.Army.LeaderParty.LeaderHero)) + ", " + Held(h);

        private static PartyAIControls.PartyAIClanPartySettings Panel(Hero h) => PartyAIControls.SubModule.PartySettingsManager.Settings(h);

        /// <summary>I give him an order in the panel of Party AI Controls.</summary>
        private PartyAIControls.PAICustomOrder InThePanel(Hero h, Settlement at)
        {
            var o = new PartyAIControls.PAICustomOrder(at, PartyAIControls.PAICustomOrder.OrderType.StayInSettlement);
            if (Panel(h).HasActiveOrder) Panel(h).OrderQueue.Add(o); else Panel(h).SetOrder(o);
            return o;
        }

        // ---------- the clock, saves and loads ----------

        private void At(double hour)
        {
            _now = hour;
            object time = FormatterServices.GetUninitializedObject(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker"));
            Put(time, "_numTicks", (long)Math.Round(hour * 1000));
            Put(_campaign, "MapTimeTracker", time);
        }

        private void Pace(CampaignTimeControlMode mode) => Put(_campaign, "_timeControlMode", mode);

        /// <summary>Frames are drawn; the game's clock stands still.</summary>
        private void Look()
        {
            for (int i = 0; i < 2; i++) { FrontTalkUnitDoors.Frame(); Quiet(); }
        }

        /// <summary>So many seconds pass by my watch, frame by frame.</summary>
        private void Wait(double seconds)
        {
            for (double left = seconds; left > 0; left -= 10) { _ahead += TimeSpan.FromSeconds(Math.Min(10, left)); Look(); }
        }

        /// <summary>The clock runs: what waited for it is carried out, and the hour goes to the helper as the game copies it.</summary>
        private void Hours(double hours = 1)
        {
            for (double left = hours; left > 1e-9; left -= 1)
            {
                At(_now + Math.Min(1, left));
                Snapshot s = Picture();
                string trouble = null;
                Background.Ask(() => { try { Brain.OnHour(s); } catch (Exception e) { trouble = e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim(); } return true; }, 30000, out bool _);
                _hourTrouble = _hourTrouble ?? trouble;
                Clock();
                Look();
            }
        }

        /// <summary>The hour as the realm's copy has it, from the game as it stands here.</summary>
        private Snapshot Picture()
        {
            var s = new Snapshot { Campaign = Bridge.CampaignId, LoadId = Bridge.LoadId, LoadedAt = Bridge.LoadedAt, Hours = _now, Date = BannerlordAgents.Text.When(_now), PlayerFaction = "player_k", PlayerParty = "p_main_hero", Watched = "player_k", WatchedSees = new Dictionary<string, Sighting>(), InspectedByWatched = new HashSet<string>(_places.Select(p => p.StringId)) };
            foreach (Kingdom k in new[] { _my, _mordor, _rohan }) { s.Factions[k.StringId] = new FactionRow { Id = k.StringId, Name = Names.Faction(k) }; s.FactionNames[k.StringId] = Names.Faction(k); }
            s.HostileToWatched.Add("mordor");
            s.HostileToPlayer.Add("mordor");
            foreach (Settlement p in _places)
            {
                var row = new SettlementRow { Id = p.StringId, Name = Names.Settlement(p), Kind = p.IsVillage ? "village" : p.IsTown ? "town" : "castle", Faction = p.MapFaction?.StringId, X = p.Position.X, Y = p.Position.Y, Gx = p.Position.X, Gy = p.Position.Y,
                                              Garrison = p.IsVillage ? 0 : 2000, GarrisonStrength = p.IsVillage ? 0 : p == _morgul ? _inMorgul : 4000, Militia = p.IsVillage ? 0 : 500, MilitiaStrength = p.IsVillage ? 0 : 500, WallLevel = 3, Bound = p.IsVillage ? "castle_hold" : null, Food = p.IsVillage ? -1 : 300, FoodCap = 300, FoodPerDay = 20 };
                MobileParty by = _parties.FirstOrDefault(x => x.BesiegedSettlement == p);
                if (by != null || p.SiegeEvent != null) { row.BesiegedBy = by?.MapFaction?.StringId ?? "mordor"; row.Besieger = by?.StringId ?? "p_gothmog"; }
                s.Settlements.Add(row);
                s.SettlementById[row.Id] = row;
            }
            foreach (MobileParty p in _parties.Where(p => p.LeaderHero != null))
            {
                var row = new PartyRow { Id = p.StringId, Leader = p.LeaderHero.StringId, Name = Names.Hero(p.LeaderHero), Faction = p.MapFaction?.StringId, Kind = "lord", Men = p.MemberRoster.TotalManCount, SizeLimit = p.MemberRoster.TotalManCount, Strength = p.MemberRoster.TotalManCount, Speed = 5, FoodDays = 30, Gold = 50000,
                                         X = p.Position.X, Y = p.Position.Y, InSettlement = p.CurrentSettlement?.StringId, Doing = "Hold", Spottable = true, InBattle = p.MapEvent != null, Besieging = p.BesiegedSettlement?.StringId };
                if (Orders.HeldBy(p) is Orders.HandOrder held) { row.TargetSettlement = held.Stops?.FirstOrDefault()?.StringId ?? held.Place?.StringId; row.Doing = held.Tool == "besiege" ? "BesiegeSettlement" : "GoToSettlement"; }
                if (p.BesiegedSettlement != null) { row.TargetSettlement = p.BesiegedSettlement.StringId; row.Doing = "BesiegeSettlement"; }
                if (p.Army != null)
                {
                    row.ArmyLeader = p.Army.LeaderParty.StringId;
                    row.Attached = p.AttachedTo != null;
                    if (p.Army.LeaderParty == p) { row.ArmyParties = p.Army.Parties.Count; row.ArmyMen = p.Army.Parties.Sum(x => x.MemberRoster.TotalManCount); row.ArmyStrength = row.ArmyMen; row.ArmyCohesion = 90; }
                }
                if (p.MapFaction != _my) s.WatchedSees[p.StringId] = new Sighting { Party = p.StringId, By = "p_girion", Distance = 5 };
                s.Parties.Add(row);
                s.PartyById[row.Id] = row;
            }
            return s;
        }

        /// <summary>What a save made now keeps of the task, through its text as a file has it (null: nothing).</summary>
        private static JObject Saved() => FrontTalk.KeepForSave() is JObject o ? JObject.Parse(o.ToString(Newtonsoft.Json.Formatting.None)) : null;

        /// <summary>A save is loaded: what waited is left, the agents are set up anew, and the task comes back as that save had it.</summary>
        private void Loaded(JObject kept, double? hour = null, Action load = null)
        {
            Quiet();
            if (hour != null) At(hour.Value);
            Bridge.LoadId = "front-load-" + ++_load;
            Bridge.LoadedAt = _now;
            foreach (string folder in new[] { _dir, Path.Combine(_dir, "lieutenant") }) { Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "warroom-front.md"), "How a front is run."); }   // contract 4: without them no task can begin
            _agent = AgentOf("player_k", "lieutenant", "lieutenant");
            _agent.Config.Workspace = _dir;
            _enemys = AgentOf("mordor", "realm", "mordor");
            Bridge.Configs = new List<AgentConfig> { _agent.Config, _enemys.Config };
            int next = Background.NewGame();
            PacLink.StripForSave();   // the game clears what our orders show in the panel before it saves, so a loaded game never has it
            Orders.Reset();
            Lieutenant.Reset();
            FrontTalk.Reset();
            Lieutenant.Restore(null);
            PacLink.Reset(null);
            var all = new List<RealmAgent> { _agent, _enemys };
            Background.PostNewGame(next, () => { Runner.Reset(); Put(null, "_all", all, typeof(Agents)); });
            if (load != null) load();
            else FrontTalk.AtLoad(kept);
            Background.Ask(() => true, 20000, out bool _);
            Quiet();
            Letter();
            Out();
            _open = -1;
        }

        // ---------- the talk ----------

        private string Front => Path.Combine(_dir, "lieutenant", "front");
        private JObject _letter;

        /// <summary>I write to my lieutenant; the number of my message.</summary>
        private int Say(string words, bool fromFile = false, bool inBattle = false)
        {
            Lieutenant.OnPlayerSays(words, fromFile, inBattle);
            _letter = Letter();
            if (_letter == null) _check(false, "contract 3: my words reach my lieutenant (" + words + ")");
            return Number(_letter);
        }

        private static string Task(string what, JObject card = null, string more = null) => "\"task\": {\"do\": \"" + what + "\"" + (card != null ? ", \"card\": " + card.ToString(Newtonsoft.Json.Formatting.None) : "") + (more != null ? ", " + more : "") + "}";

        private static JObject Card(params string[] lords) => new JObject
        {
            ["name"] = "orc front", ["goal"] = "hold the gate and take the vale behind it", ["hold"] = new JArray("castle_hold", "town_dale"), ["take"] = new JArray("castle_morgul"), ["places"] = new JArray("village_bree"),
            ["lords"] = new JArray(lords.Length > 0 ? lords : new[] { "lord_girion", "lord_brand", "lord_beorn", "lord_dain" }), ["clan_lords"] = false, ["pull_back"] = 0.6, ["stay"] = 0, ["report_days"] = 2, ["ends_when"] = "the vale is ours"
        };

        /// <summary>The message for the task since I last looked (null: none). It is taken away, so that the next one shows.</summary>
        private JObject Out()
        {
            Quiet();
            Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
            string f = Path.Combine(Front, "chat.json");
            if (!File.Exists(f)) return null;
            JObject chat = JObject.Parse(File.ReadAllText(f));
            File.Delete(f);
            _open = Number(chat);
            _of[_open] = ((string)chat["campaign"], (string)chat["load_id"]);
            return chat;
        }
        private readonly Dictionary<int, (string, string)> _of = new Dictionary<int, (string, string)>();   // the campaign and load each message named
        private int _open = -1;   // the last message I have seen that has no answer yet
        private static string Kind(JObject m) => m == null ? "no message" : "message #" + m["number"] + " of kind " + m["kind"];
        private static string Text(JToken t) => t == null ? "" : t.ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>I say yes to the card, and the first message for the task goes out.</summary>
        private JObject HandOver(JObject card = null)
        {
            int n = Say("Take over the orc front for me.");
            Answer(n, Task("card", card ?? Card()));
            int yes = Say("Yes, do that.");
            Answer(yes, Task("begin"));
            _yes = yes;
            Look();
            return _first = Out();
        }
        private int _yes;
        private JObject _first;

        /// <summary>The front runs, and its first message is answered with nothing to report.</summary>
        private int Runs(JObject card = null)
        {
            JObject m = HandOver(card);
            if (m == null || FrontTalk.Book.Running == null) throw new InvalidOperationException("no task began: " + Kind(m) + ", " + Told());
            int n = Number(m);
            Tells(n, "");
            Look();
            Out();
            Mark();
            Reached.Clear();
            return n;
        }

        private static string Q(string s) => s == null ? "null" : new JValue(s).ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>The task answers message n; what the game says to the file (null: it was taken).</summary>
        private string Tells(int n, string rest, string say = null, string detail = null, TimeSpan? age = null, string whole = null, bool named = true)
        {
            string f = Path.Combine(Front, "orders", "chat-" + n + ".json");
            if (n == _open) _open = -1;
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            // it names the campaign and the load of the message it answers, as the war room copies them from there
            (string campaign, string load) of = _of.TryGetValue(n, out (string, string) x) ? x : (Bridge.CampaignId, Bridge.LoadId);
            File.WriteAllText(f, whole ?? "{\"chat\": " + n + (named ? ", \"campaign\": " + Q(of.campaign) + ", \"load_id\": " + Q(of.load) : "") + ", \"say\": " + Q(say) + ", \"detail\": " + Q(detail) + (string.IsNullOrEmpty(rest) ? "" : ", " + rest) + "}");
            File.SetLastWriteTimeUtc(f, DateTime.UtcNow + _ahead - (age ?? TimeSpan.Zero));
            string trouble = null;
            try { FrontTalk.ReadAnswer(f, "player_k", out trouble); }
            catch (Exception e) { trouble = "thrown: " + e.GetType().Name + " " + e.Message; }
            Quiet();
            if (File.Exists(f)) File.Delete(f);
            return trouble;
        }

        private int _marks;
        /// <summary>An order out of the task, with a mark of its own in "why" by which it is found again.</summary>
        private string Order(string lord, string verb, string at, out string mark, string more = null)
        {
            mark = "mark-" + ++_marks + "-";
            return "{\"lord\": " + Q(lord) + ", \"do\": " + Q(verb) + (at != null ? ", \"at\": " + Q(at) : "") + (more != null ? ", " + more : "") + ", \"why\": " + Q(mark) + "}";
        }
        private static string Gives(IEnumerable<string> orders) => "\"orders\": [" + string.Join(", ", orders) + "]";
        private static AgentChannel.AgentOrder Came(string mark) => Reached.FirstOrDefault(a => Has(a, mark));
        private static bool Has(AgentChannel.AgentOrder a, string mark) => (a.Why ?? "").Contains(mark) || (a.Raw != null && Text(a.Raw).Contains(mark)) || (a.Then != null && Text(a.Then).Contains(mark));
        private static string ShownReached() => Reached.Count == 0 ? "nothing reached the game" : "reached the game: " + string.Join("; ", Reached.Select(a => a.Lord + " " + a.Do + " " + (a.At ?? a.Target) + (a.Front ? " (front, of " + a.Of + ")" : "")));

        /// <summary>Something happens at the front.</summary>
        private void News(string kind, string text, string lord = null, string place = null, bool danger = false) => FrontTalk.Clock.Add(new FrontNews { Hours = _now, Kind = kind, Text = text, Lord = lord, Place = place, Danger = danger });

        /// <summary>The message that lies there, or the next one: a small piece of news comes, enough hours pass for it, and it goes out. One I have seen and left without an answer is answered first, with nothing.</summary>
        private JObject NextMessage(string text = null)
        {
            JObject m = Out();
            if (m != null) return m;
            if (_open > 0) { Tells(_open, ""); Look(); m = Out(); if (m != null) return m; }
            _ahead += TimeSpan.FromMinutes(4);   // as in a game: twenty looks without a danger are all an hour of real time has
            News("quiet", text ?? "Nothing much: " + ++_marks);
            for (int i = 0; i < 30 && m == null; i++) { At(_now + 1); Look(); m = Out(); }
            return m;
        }

        /// <summary>What the next messages say beside card and orders, each answered with nothing: some news may go out a message later.</summary>
        private string NextSay(int most = 3)
        {
            var all = new List<string>();
            for (int i = 0; i < most; i++)
            {
                JObject m = Out() ?? (i == 0 ? NextMessage() : null);
                if (m == null) break;
                all.Add(Heard(m));
                Tells(Number(m), "");
                Look();
            }
            return string.Join(" / ", all);
        }

        // ---------- what I am told ----------

        private int _lineMark, _logMark;
        private static List<KeyValuePair<string, uint>> WindowLines => (List<KeyValuePair<string, uint>>)Field(typeof(LieutenantWindow), "Lines").GetValue(null);
        private void Mark() { _lineMark = WindowLines.Count; _logMark = _log.Count; }
        private List<string> InWindow() => WindowLines.Skip(Math.Min(_lineMark, WindowLines.Count)).Select(l => l.Key).ToList();
        private List<string> InLog() => _log.Skip(_logMark).ToList();

        /// <summary>Every text the window's data holds beside the conversation's own lines, those about a task first.</summary>
        private static string Standing()
        {
            var vm = new LieutenantVM();
            vm.Refresh();
            var lists = new List<string>();
            foreach (PropertyInfo p in typeof(LieutenantVM).GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(p => p.Name != "Lines" && p.PropertyType != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(p.PropertyType) && p.GetIndexParameters().Length == 0))
                foreach (object x in (System.Collections.IEnumerable)p.GetValue(vm) ?? new object[0]) if (x?.GetType().GetProperty("Text")?.GetValue(x) is string t) lists.Add(t);
            return string.Join("\n", lists) + "\n" + string.Join("\n", typeof(LieutenantVM).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(p => p.PropertyType == typeof(string) && p.GetIndexParameters().Length == 0).OrderBy(p => p.Name.StartsWith("Front", StringComparison.Ordinal) ? 0 : 1).Select(p => (string)p.GetValue(vm))) + "\n" + FrontTalk.Line();
        }
        /// <summary>What stands in the window without a click: the card of a front is read only once it is opened.</summary>
        private static string Open()
        {
            var vm = new LieutenantVM();
            vm.Refresh();
            return string.Join("\n", typeof(LieutenantVM).GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(p => p.PropertyType == typeof(string) && p.GetIndexParameters().Length == 0 && (p.Name != "FrontCardText" || vm.FrontCardShown)).Select(p => p.GetValue(vm) as string).Where(x => !string.IsNullOrEmpty(x)));
        }
        /// <summary>All I was told since the last mark: the window's lines, the message log and what stands in the window.</summary>
        private string Told() => string.Join("\n", InWindow().Concat(InLog())) + "\n" + Standing();
        private static string Cut(string t, int most = 260) { t = Regex.Replace(t ?? "", @"\s+", " ").Trim(); return t.Length > most ? t.Substring(0, most) + "..." : t; }

        private static bool Says(string text, params string[] any) => text != null && any.Any(a => text.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0);
        private static bool Names_(string text, Hero h) => Says(text, Names.Hero(h), h.StringId);
        private static bool Place_(string text, Settlement s) => Says(text, Names.Settlement(s), s.StringId);
        private static readonly string[] Numbers = { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };
        /// <summary>Is this number in the text by itself, however it is written (1,000 or 1000, 4 or four)?</summary>
        private static bool Counts(string text, int n) => text != null && (Regex.IsMatch(Regex.Replace(text, @"(?<=\d)[,.'\u00A0 ](?=\d{3}(?!\d))", ""), @"(?<!\d)" + n + @"(?!\d)") || (n > 0 && n < Numbers.Length && Regex.IsMatch(text, @"(?i)\b" + Numbers[n] + @"\b")));
        /// <summary>Does the text say this hour of the game: as the calendar writes it, with or without its hour, or as so many hours or days ago, rounded either way?</summary>
        private bool When_(string text, double hour)
        {
            if (text == null) return false;
            string day = Regex.Replace(Calendar.WhenShort(hour), @",[^,]*$", "");
            double h = _now - hour;
            return Regex.IsMatch(text, Regex.Escape(day) + @"(?!\d)") || (h >= 1 && new[] { Math.Floor(h), Math.Ceiling(h) }.Any(x => Counts(text, (int)x) && Regex.IsMatch(text, @"(?i)\d\s*h\b|hours?")))
                   || (h >= 20 && new[] { Math.Floor(h / 24), Math.Ceiling(h / 24) }.Any(x => Counts(text, (int)x) && Regex.IsMatch(text, @"(?i)days?")));
        }
        /// <summary>A text without its names, numbers and dates, so that what is said of two orders can be compared, however it is worded.</summary>
        private string Shape(string text)
        {
            string t = text ?? "";
            foreach (Hero h in _who.Values) t = t.Replace(h.StringId, "@").Replace(Names.Hero(h), "@");
            foreach (Settlement p in _places) t = t.Replace(p.StringId, "#").Replace(Names.Settlement(p), "#");
            return Regex.Replace(Regex.Replace(Regex.Replace(t, @"(Spring|Summer|Autumn|Winter|Fall)\b", "~"), @"\d+", "0"), @"\s+", " ").Trim();
        }
        /// <summary>What a message says beside its card, its orders and what it proposed: the news and the words in it, wherever they stand.</summary>
        private static string Heard(JObject m)
        {
            if (m == null) return "";
            var o = (JObject)m.DeepClone();
            foreach (string k in new[] { "card", "card_words", "orders", "area", "proposals", "save_history" }) o.Remove(k);
            return Text(o);
        }

        private static FrontCard Now => FrontTalk.Book.Running;
        private static string State() => Now != null ? "it runs, given by #" + Now.Given + ", lords " + string.Join(", ", Now.Lords) : FrontTalk.Book.Shown != null ? "a card waits for my yes" : "no task runs and no card waits";

        /// <summary>All that stands on the card of the task that runs, as a text to compare ("none": no task runs).</summary>
        private static string CardNow() => Now == null ? "none" : Text(new JArray(Now.Name, Now.Goal, Now.EndsWhen, new JArray(Now.Hold), new JArray(Now.Take), new JArray(Now.Places), new JArray(Now.Lords.OrderBy(x => x).ToArray()), Now.ClanLords, Now.PullBack, Now.Stay, Now.ReportDays));

        /// <summary>Where a lord stands guard by an order of ours (null: by none).</summary>
        private static string GuardsAt(Hero h) => h.PartyBelongedTo != null && Orders.HeldBy(h.PartyBelongedTo) is Orders.HandOrder o && (o.Tool == "defend" || o.Tool == "garrison") ? o.Stops?.FirstOrDefault()?.StringId ?? o.Place?.StringId : null;
        private static string Held(Hero h) => h.PartyBelongedTo == null ? "leads no party" : Orders.HeldBy(h.PartyBelongedTo) is Orders.HandOrder o ? (o.Tool ?? o.Verb) + " " + (o.Stops?.FirstOrDefault()?.StringId ?? o.Place?.StringId) : "no order";
        private string AllHeld() => string.Join("; ", new[] { _girion, _brand, _beorn, _dain }.Select(h => Names.Hero(h) + ": " + Held(h)));

        /// <summary>Whatever the end of a task set going has its time: the clock runs some hours.</summary>
        private void Settle() { Clock(); Look(); Hours(3); }

        // ---------- a card, and my yes to it ----------

        /// <summary>What of the card a text doesn't name: its places and its lords.</summary>
        private string NotOn(string text) => string.Join(", ", new[] { _castle, _town, _morgul }.Where(p => !Place_(text, p)).Select(Names.Settlement).Concat(new[] { _girion, _brand, _beorn, _dain }.Where(h => !Names_(text, h)).Select(Names.Hero)));

        private void CardAndYes()
        {
            int n = Say("Take over the orc front for me.");
            Answer(n, Task("card", Card()));
            Look();
            string told = Told();
            _check(Now == null && FrontTalk.Book.Shown != null && FrontTalk.Book.Shown.Name == "orc front", "lieutenant.task-asked: when I ask it to take over a front, a card is shown and nothing runs yet (" + State() + ")");
            _check(NotOn(told).Length == 0, "lieutenant.task-asked: the card I am shown names the places it holds and may take and its lords (missing: " + NotOn(told) + "; I was told: " + Cut(told) + ")");
            JObject early = Out();
            _check(early == null && Reached.Count == 0, "lieutenant.task-asked: before my yes no message goes to the task (" + Kind(early) + ")");
            _check(FrontTalk.Line() == null, "lieutenant.task-seen: a card that waits for my yes is no running task, so there is no line of one (" + FrontTalk.Line() + ")");
            int yes = Say("Yes, do that.");
            Answer(yes, Task("begin"));
            _check(Now != null && Now.Given == yes && Math.Abs(Now.Since - _now) < 1.01 && Now.Lords.OrderBy(x => x).SequenceEqual(new[] { "lord_beorn", "lord_brand", "lord_dain", "lord_girion" }) && Now.Take.SequenceEqual(new[] { "castle_morgul" }),
                   "contract 3, begin: my yes typed after I could read the card begins the task as it stood there, given by message #" + yes + " (" + State() + ")");
            Look();
            JObject m = Out();
            _check(m != null && (string)m["kind"] == "begin", "contract 3, front\\chat.json: the first message goes out at once and is of kind begin (" + Kind(m) + ")");
            _check(Number(m) == 1, "contract 3, folder: the task's messages have numbers of their own, from 1 on (" + Kind(m) + ", my own words were #" + yes + ")");
            string[] fields = { "number", "kind", "date", "hours", "campaign", "load_id", "card", "card_words", "lords", "area" };   // the others may be left out while they are empty
            _check(m != null && fields.All(f => m[f] != null) && (string)m["campaign"] == Bridge.CampaignId && (string)m["load_id"] == Bridge.LoadId && Math.Abs((double)m["hours"] - _now) < 0.01 && (string)m["card"]?["name"] == "orc front",
                   "contract 3, front\\chat.json: it carries its fields, the campaign, this load and the card (missing: " + string.Join(", ", fields.Where(f => m?[f] == null)) + ")");
            string lords = Text(m?["lords"]);
            _check(new[] { _girion, _brand, _beorn, _dain }.All(h => Names_(lords, h)) && !Names_(lords, _elf) && !Names_(lords, _cousin), "lieutenant.task-gets: the message says how each lord of the card stands, and none of another (" + Cut(lords) + ")");
            // the file is where the war room looks for it, and my own conversation has another
            _check(Lines("lieutenant").IndexOf("chat-1.json", StringComparison.Ordinal) < 0 && Directory.Exists(Front), "contract 3, folder: the task's files lie in the folder front of my lieutenant's channel");
            JObject again = null;
            for (int i = 0; i < 3; i++) { Look(); again = again ?? Out(); }
            _check(again == null, "contract 3, front\\chat.json: while its answer is awaited no second message goes out by itself (" + Kind(again) + ")");
            // its orders need no yes of mine
            Tells(1, Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string mark) }));
            Clock();
            _check(Came(mark) != null, "lieutenant.task-alone: inside the task its order is given without another word of mine (" + ShownReached() + ")");
        }

        /// <summary>The card is shown and my lieutenant has my yes by some way that doesn't count: nothing runs.</summary>
        private void Refuses(string id, string how, int yes)
        {
            Look();
            JObject m = Out();
            _check(Now == null && m == null, id + ": " + how + ": no task begins (" + State() + ", " + Kind(m) + ")");
        }

        private void NoYes()
        {
            // words from a file
            int n = Say("Take over the orc front for me.");
            Answer(n, Task("card", Card()));
            int yes = Say("Yes, begin it.", fromFile: true);
            Answer(yes, Task("begin"));
            Refuses("lieutenant.task-begins", "my yes stood in a file left for the next load", yes);
            yes = Say("Yes.");
            Answer(yes, Task("begin"));
            _check(Now != null && Now.Given == yes, "lieutenant.task-begins: typed afterwards, the same yes begins it (" + State() + ")");

            // typed, while words from a file or out of a battle still wait for their answer beside it
            foreach (bool file in new[] { true, false })
            {
                Anew();
                n = Say("Take over the orc front for me.");
                Answer(n, Task("card", Card()));
                Say("And keep the roads safe.", fromFile: file, inBattle: !file);
                yes = Say("Yes, begin it.");
                Answer(yes, Task("begin"));
                Refuses("lieutenant.task-begins", "I typed yes while words " + (file ? "from a file" : "out of a battle") + " still waited, which the same answer covers", yes);
                bool there = FrontTalk.Book.Shown != null;
                yes = Say("Yes, as I said.");
                Answer(yes, Task("begin"));
                _check(there && Now != null && Now.Given == yes, "lieutenant.task-begins: beside words " + (file ? "from a file" : "out of a battle") + " the card stayed and waited for a yes of its own, which begins it (" + State() + ")");
            }

            // out of a battle
            Anew();
            n = Say("Take over the orc front for me.");
            Answer(n, Task("card", Card()));
            yes = Say("Yes, begin it.", inBattle: true);
            Answer(yes, Task("begin"));
            Refuses("lieutenant.task-begins", "I typed yes in a battle", yes);

            // a watch wakes it, and I said nothing
            Anew();
            n = Say("Take over the orc front for me.");
            Answer(n, Task("card", Card()));
            Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"gate\": orcs come.") }, null);
            JObject woken = Letter();
            _check(woken != null && (string)woken["kind"] == "watch", "contract 3, for these checks: a watch wakes my lieutenant (" + Seen(woken) + ")");
            Answer(Number(woken), Task("begin"));
            Refuses("lieutenant.task-begins", "its watch woke it and I had written nothing", Number(woken));

            // it offers a card by itself: like any other proposal, it waits
            Anew();
            Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"gate\": orcs come.") }, null);
            woken = Letter();
            Answer(Number(woken), Task("card", Card()));
            _check(Now == null && FrontTalk.Book.Shown != null, "lieutenant.task-asked: a card it offers by itself is shown and waits for my yes (" + State() + ")");

            // two messages in flight: the card comes by an answer I had not read when I wrote yes
            Anew();
            n = Say("Take over the orc front for me.");
            yes = Say("Yes, whatever you think, do it.");
            Answer(n, Task("card", Card()));
            Answer(yes, Task("begin"));
            Refuses("lieutenant.unread-proposal", "I had written yes before the card was shown (two messages on the way)", yes);
            yes = Say("Yes, now that I have read it.");
            Answer(yes, Task("begin"));
            _check(Now != null && Now.Given == yes, "lieutenant.task-begins: the yes after I could read it begins it (" + State() + ")");

            // card and begin in one answer
            Anew();
            n = Say("Take over the orc front, begin at once.");
            Answer(n, Task("begin", Card()));
            Refuses("lieutenant.task-begins", "no card had been shown and the answer both brings and begins one", n);
            yes = Say("Yes.");
            Answer(yes, Task("begin", Card()));
            Look();
            _check(Now != null || FrontTalk.Book.Shown != null, "lieutenant.task-begins: that card is then shown, and stands for my yes (" + State() + ")");

            // begin with nothing there at all
            Anew();
            n = Say("Yes.");
            Answer(n, Task("begin"));
            Refuses("lieutenant.task-begins", "no card was ever shown", n);

            // a late answer to an older message, with another card shown since
            Anew();
            JObject wide = Card();
            wide["take"] = new JArray("castle_morgul", "castle_ungol");
            n = Say("Take over the orc front for me.");
            Answer(n, Task("card", Card()));
            int old = Say("Yes.");
            int newer = Say("Or wait, could you take Cirith Ungol too?");
            Answer(newer, Task("card", wide));
            Answer(old, Task("begin"));
            _check(Now == null || !Now.Take.Contains("castle_ungol"), "lieutenant.task-begins: a late answer to a yes I wrote before the second card doesn't begin that one (" + State() + ")");

            // the card itself comes late: by the answer to an older message, after I had written yes to nothing in particular
            Anew();
            n = Say("Take over the orc front for me.");
            Answer(Say("How stands the war?"));
            yes = Say("Yes, do as you like.");
            Answer(n, Task("card", Card()));
            Answer(yes, Task("begin"));
            Refuses("lieutenant.unread-proposal", "the card came by a late answer to an older message, after I had written yes", yes);

            // the answer's card differs from the one I read
            foreach (KeyValuePair<string, Action<JObject>> d in new Dictionary<string, Action<JObject>>
            {
                ["another place to take"] = c => c["take"] = new JArray("castle_morgul", "castle_ungol"),
                ["another lord"] = c => ((JArray)c["lords"]).Add("lord_elf"),
                ["another limit for pulling back"] = c => c["pull_back"] = 1.5,
                ["fewer lords who stay"] = c => c["stay"] = 1,
                ["another goal"] = c => c["goal"] = "march on Barad-dur",
                ["another time to report"] = c => c["report_days"] = 9,
                ["my own clan's lords allowed"] = c => c["clan_lords"] = true,
            })
            {
                Anew();
                n = Say("Take over the orc front for me.");
                Answer(n, Task("card", Card()));
                yes = Say("Yes.");
                JObject other = Card();
                d.Value(other);
                Mark();
                Answer(yes, Task("begin", other));
                Look();
                bool none = Now == null;
                FrontCard shown = FrontTalk.Book.Shown;
                int second = Say("Yes, like that.");
                Answer(second, Task("begin", other));
                _check(none && shown != null && Now != null && Now.Given == second, "lieutenant.task-begins: a card that differs in one thing (" + d.Key + ") is shown first and begins only by my next yes (then " + (none ? "nothing ran" : "it ran at once") + ", now " + State() + ")");
            }

            // the same card written out again is no other card
            Anew();
            n = Say("Take over the orc front for me.");
            Answer(n, Task("card", Card()));
            yes = Say("Yes.");
            Answer(yes, Task("begin", Card()));
            _check(Now != null && Now.Given == yes, "lieutenant.task-begins: begin with the very card I read begins it (" + State() + ")");

            // begin twice
            Look();
            JObject first = Out();
            Tells(Number(first), "");
            int given = Now?.Given ?? -1;
            double since = Now?.Since ?? -1;
            At(_now + 2);
            int more = Say("Yes, yes, go on.");
            Answer(more, Task("begin"));
            Look();
            JObject twice = Out();
            _check(Now != null && Now.Given == given && Now.Since == since && (twice == null || (string)twice["kind"] != "begin"), "contract 3, begin: begin a second time changes nothing (" + State() + ", since " + (Now?.Since - Start) + ", " + Kind(twice) + ")");
            Answer(Say("Yes."), Task("begin", Card()));
            Look();
            twice = Out();
            _check(Now != null && Now.Given == given && Now.Since == since && (twice == null || (string)twice["kind"] != "begin"), "contract 3, begin: nor does begin with the same card while it runs (" + State() + ", " + Kind(twice) + ")");

            // a second task beside it
            JObject second2 = Card("lord_elf");
            second2["name"] = "southern shore";
            int s2 = Say("And take over the southern shore too.");
            Answer(s2, Task("card", second2));
            s2 = Say("Yes.");
            Mark();
            Answer(s2, Task("begin", second2));
            Look();
            string why = string.Join("\n", InWindow().Concat(InLog()));
            _check(Now?.Name == "orc front" && Now.Given == given && Says(why, "orc front"), "lieutenant.task-one-more: a second task isn't begun, and I am told which one runs (" + State() + "; told: " + Cut(why) + ")");

            // a card that can't stand: who hands it to the book has to see to it, since the book asks nobody
            foreach ((string what, string wrong, Action<JObject> bend) in new (string, string, Action<JObject>)[]
            {
                ("my own party on it", "main_hero", c => ((JArray)c["lords"]).Add("main_hero")),
                ("a lord of Mordor on it", "lord_gothmog", c => ((JArray)c["lords"]).Add("lord_gothmog")),
                ("a lord of a third realm on it", "lord_eomer", c => ((JArray)c["lords"]).Add("lord_eomer")),
                ("a lord nobody knows", "lord_nobody", c => ((JArray)c["lords"]).Add("lord_nobody")),
                ("a place nobody knows", "castle_nowhere", c => ((JArray)c["hold"]).Add("castle_nowhere")),
            })
            {
                string key = wrong.StartsWith("castle", StringComparison.Ordinal) ? "hold" : "lords";
                string Wrong(FrontCard c) => c != null && c.Lords.Concat(c.Hold).Contains(wrong) ? wrong + " stands on it" : null;
                Anew();
                JObject bad = Card();
                bend(bad);
                n = Say("Take over the orc front for me.");
                Mark();
                Answer(n, Task("card", bad));
                Look();
                _check(Wrong(FrontTalk.Book.Shown) == null, "contract 1, Read: a card with " + what + " isn't shown as one that can begin (" + State() + ", " + (Wrong(FrontTalk.Book.Shown) ?? "none of it") + ")");
                string told = string.Join("\n", InWindow().Concat(InLog()));
                yes = Say("Yes.");
                // I read what is wrong with it, or my lieutenant does with my next words
                string heard = told + "\n" + string.Join("\n", _letter.Properties().Where(q => q.Name != "party_ai" && q.Name != "history" && q.Name != "pending").Select(q => Text(q.Value)));
                bool named = _who.TryGetValue(wrong, out Hero bent) ? Names_(told, bent) || Says(heard, wrong) : Says(heard, wrong);
                _check(named, "contract 1, Read: a card with " + what + ": what is wrong is read, by me or by my lieutenant, with the name it is about (" + Cut(told) + ")");
                Answer(yes, Task("begin"));
                Look();
                _check(Wrong(Now) == null, "contract 1, Read: a card with " + what + " doesn't begin by my yes (" + State() + ")");
                // written into the answer that begins, beside one that can stand
                Anew();
                Answer(Say("Take over the orc front for me."), Task("card", Card()));
                Answer(Say("Yes."), Task("begin", bad));
                Look();
                string shown = Wrong(FrontTalk.Book.Shown);
                Answer(Say("Yes, like that."), Task("begin", bad));
                Look();
                _check(Wrong(Now) == null && shown == null, "contract 1, Read: a card with " + what + " in the answer that begins isn't shown and doesn't begin, however often I say yes (" + State() + (shown != null ? ", it was shown" : "") + ")");
                // brought in by a change of the card that runs
                Anew();
                Runs();
                Answer(Say("Change it."), Task("change", new JObject { [key] = bad[key].DeepClone() }));
                Look();
                _check(Now != null && Wrong(Now) == null && Wrong(FrontTalk.Book.Shown) == null, "contract 1, Read: nor does it come in by a change of the card, though I typed the words (" + State() + ")");
            }
            foreach (string key in new[] { "name", "goal", "lords", "hold" })
            {
                Anew();
                JObject bare = Card();
                if (key == "hold") foreach (string places in new[] { "hold", "take", "places" }) bare[places] = new JArray();
                else if (key == "lords") bare[key] = new JArray();
                else bare.Remove(key);
                Answer(Say("Take over the orc front for me."), Task("card", bare));
                Look();
                bool shown = FrontTalk.Book.Shown != null;
                Answer(Say("Yes."), Task("begin"));
                _check(!shown && Now == null, "contract 1, Read: a card without " + (key == "hold" ? "any place" : key) + " isn't shown as one that can begin, and doesn't (" + State() + (shown ? ", it was shown" : "") + ")");
            }
            // one that doesn't say what ends it is no such card
            Anew();
            JObject endless = Card();
            endless.Remove("ends_when");
            Answer(Say("Take over the orc front for me."), Task("card", endless));
            yes = Say("Yes.");
            Answer(yes, Task("begin"));
            _check(Now != null && Now.Given == yes, "lieutenant.task-card: a card without an end is no fault, it begins and runs until I take it back (" + State() + ")");

            // my yes stands in the same message as other orders of mine: both hold
            Anew();
            n = Say("Take over the orc front for me.");
            Answer(n, Task("card", Card()));
            yes = Say("Yes. And Thranduil goes to Dale.");
            string mark;
            Answer(yes, Gives(new[] { Order("lord_elf", "defend", "town_dale", out mark) }) + ", \"carry_out\": true, " + Task("begin"));
            Clock();
            Look();
            _check(Now != null && Came(mark) != null && !Came(mark).Front, "contract 3, begin: an answer may begin the task and carry out orders of mine beside it (" + State() + "; " + ShownReached() + ")");

            // an answer whose call failed says nothing
            Anew();
            n = Say("Take over the orc front for me.");
            Answer(n, Task("card", Card()));
            yes = Say("Yes.");
            Answer(yes, "\"failed\": true, " + Task("begin", null));
            _check(Now == null || Now.Given == yes, "contract 3, begin: an answer that failed breaks nothing (" + State() + ")");
        }

        /// <summary>
        /// Some hundred walks of my words (typed, from a file, out of a battle), answers in any order with a card, a begin or neither. A task may run only when the message its begin answers was typed here
        /// after the card that begins had been shown, and nothing else was shown since. A yes that is answered late, after a newer message, may begin it or not; one that is no yes never does.
        /// </summary>
        private void YesByChance()
        {
            var r = new Random(20261230);
            int walks = 100, begun = 0, wrong = 0, missed = 0, seq = 0;
            string first = null;
            for (int walk = 0; walk < walks; walk++)
            {
                Loaded(null);
                int cards = 0, shownAt = int.MaxValue, newest = -1;
                string shown = null;             // the goal of the card shown last: each has another
                var open = new List<(int n, bool typed, int at)>();
                var did = new List<string>();
                for (int step = 0; step < 9; step++)
                {
                    int what = r.Next(10);
                    if (what < 5 || open.Count == 0)
                    {
                        bool file = r.Next(5) == 0, battle = !file && r.Next(5) == 0;
                        int n = Say("Words " + step, file, battle);
                        open.Add((n, !file && !battle, ++seq));
                        did.Add("#" + n + (file ? " from a file" : battle ? " in a battle" : " typed"));
                        continue;
                    }
                    (int n, bool typed, int at) m = open[r.Next(3) == 0 ? r.Next(open.Count) : open.Count - 1];
                    open.Remove(m);
                    // words from a file or out of a battle that no answer has come to yet are among those this one answers, and then my typed yes is none, as for my grain. Long covered by a newer answer: not held here
                    bool besideThem = open.Any(o => !o.typed && o.n < m.n && o.n > newest), beside = open.Any(o => !o.typed && o.n < m.n);
                    bool late = m.n < newest, yes = shown != null && m.typed && m.at > shownAt && !besideThem, must = false, may = false;
                    int kind = late ? 2 + r.Next(3) : r.Next(5);
                    string goal = null;
                    if (kind <= 1)
                    {
                        JObject card = Card();
                        card["goal"] = goal = "goal " + walk + "." + ++cards;
                        Answer(m.n, Task("card", card));
                        shown = goal;
                        shownAt = ++seq;
                        did.Add("answer to #" + m.n + " shows " + goal);
                    }
                    else if (kind <= 3)
                    {
                        // with or without the card written out: the one shown, or, in an answer to a real yes, one of its own making, which has to be shown first
                        JObject card = null;
                        if (r.Next(2) == 0 && shown != null) { card = Card(); card["goal"] = goal = r.Next(3) > 0 || !yes || late || beside ? shown : "goal " + walk + "." + ++cards; }
                        may = yes && (goal == null || goal == shown);
                        must = may && !late && !beside;
                        Answer(m.n, Task("begin", card));
                        if (goal != null && goal != shown) { shown = goal; shownAt = ++seq; }
                        did.Add("answer to #" + m.n + (late ? ", late," : "") + " begins " + (goal ?? "what is shown") + (must ? " (due)" : ""));
                    }
                    else { Answer(m.n); did.Add("answer to #" + m.n); }
                    newest = Math.Max(newest, m.n);
                    if (must) begun++;
                    if (Now != null && !may) { wrong++; first = first ?? "begun against the rule: " + string.Join("; ", did); }
                    if (Now == null && must) { missed++; first = first ?? "not begun though I had said yes: " + string.Join("; ", did); }
                    if (Now != null && may && Now.Goal != shown) { wrong++; first = first ?? "another card began (" + Now.Goal + ", not " + shown + "): " + string.Join("; ", did); }
                    if (Now != null) break;
                }
            }
            _check(wrong == 0, "lieutenant.task-begins, " + walks + " walks by chance: no task begins but by words I typed after I could read its card, as that card had it (" + wrong + " did; " + (first ?? "none") + ")");
            _check(missed == 0 && begun > 8, "lieutenant.task-begins, the same walks: each of the " + begun + " real yeses begins it (" + missed + " didn't; " + (first ?? "none") + ")");
        }

        private void Changed()
        {
            Runs();
            JObject more = new JObject { ["lords"] = new JArray("lord_girion", "lord_brand", "lord_beorn", "lord_dain", "lord_elf") };
            int n = Say("Thranduil shall help there too.");
            Mark();
            Answer(n, Task("change", more));
            Look();
            _check(Now != null && Now.Lords.Contains("lord_elf") && Now.Name == "orc front" && Now.Take.Contains("castle_morgul"), "lieutenant.task-changed: what I change by words I typed holds at once, and the rest of the card stays (" + State() + ")");
            _check(Names_(string.Join("\n", InWindow().Concat(InLog())), _elf) && Says(string.Join("\n", InWindow().Concat(InLog())), "Minas Morgul"), "lieutenant.task-changed: I am shown the changed card (" + Cut(string.Join(" ", InWindow())) + ")");
            JObject m = NextMessage();
            _check(((JArray)m?["card"]?["lords"])?.Any(l => (string)l == "lord_elf") == true, "lieutenant.task-gets: the task's next message has the card as it stands now (" + Cut(Text(m?["card"])) + ")");
            Tells(Number(m), Gives(new[] { Order("lord_elf", "defend", "town_dale", out string mark) }));
            Clock();
            AgentChannel.AgentOrder came = Came(mark);
            _check(came != null, "lieutenant.task-changed: the lord I added can be ordered from then on (" + ShownReached() + ")");

            // an order of mine in the very answer that puts him on the card doesn't take him off
            Anew();
            Runs();
            Answer(Say("Thranduil helps there from now on, and rides to Dale first."), Gives(Order("lord_elf", "defend", "town_dale", out string rides)) + ", " + Task("change", more));
            Clock();
            for (int i = 0; i < 3; i++) Look();
            _check(Came(rides) != null && Now != null && Now.Lords.Contains("lord_elf"), "lieutenant.task-mine-wins: an order of mine in the same answer that puts a lord on the card doesn't take him off again (" + State() + "; " + ShownReached() + ")");

            // what waited for the clock when I narrowed the card
            Anew();
            Runs();
            m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_beorn", "besiege", "castle_morgul", out string siege), Order("lord_girion", "goto", "town_dale", out string gone), Order("lord_brand", "defend", "town_dale", out string stays) }));
            Answer(Say("Leave Minas Morgul alone, and Girion out of it."), Task("change", new JObject { ["take"] = new JArray(), ["lords"] = new JArray("lord_brand", "lord_beorn", "lord_dain") }));
            Reached.Clear();
            Clock();
            Look();
            _check(Now != null && Now.Take.Count == 0 && Now.Lords.Count == 3, "lieutenant.task-changed: I may take places and lords off the card (" + State() + ", may take " + Now?.Take.Count + ")");
            _check(Came(siege) == null && Came(gone) == null, "lieutenant.task-changed: orders that still waited for the clock and that the card no longer allows aren't given (" + ShownReached() + ")");
            _check(Came(stays) != null, "lieutenant.task-changed: those it still allows are (" + ShownReached() + ")");

            // a change it thought of itself waits, and my plain yes makes it hold
            foreach (bool before in new[] { false, true })
            {
                Anew();
                Runs();
                Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"gate\": orcs come.") }, null);
                int woken = Number(Letter());
                int early = before ? Say("Yes, go on.") : -1;
                Answer(woken, Task("change", more));
                bool waits = Now != null && !Now.Lords.Contains("lord_elf");
                Answer(before ? early : Say("Yes."), Task("begin"));
                Look();
                if (before) _check(waits && Now != null && !Now.Lords.Contains("lord_elf"), "lieutenant.unread-proposal: a yes I had written before that change was shown doesn't make it hold (" + State() + ")");
                else _check(waits && Now != null && Now.Lords.Contains("lord_elf") && Now.Name == "orc front", "lieutenant.task-changed: a change it thinks of itself waits, and holds by my plain yes (" + (waits ? "it waited" : "it didn't wait") + "; " + State() + ")");
            }

            // not my words: it waits
            foreach (string how in new[] { "a watch woke it", "words from a file", "words out of a battle" })
            {
                Anew();
                Runs();
                if (how[0] == 'a') { Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"gate\": orcs come.") }, null); n = Number(Letter()); }
                else n = Say("Thranduil shall help there too.", how.Contains("file"), how.Contains("battle"));
                Answer(n, Task("change", more));
                Look();
                _check(Now != null && !Now.Lords.Contains("lord_elf"), "lieutenant.task-changed: a change that comes without words I typed (" + how + ") doesn't hold before my yes (" + State() + ")");
            }
        }

        /// <summary>How often he is named in it.</summary>
        private static int Times(string text, Hero h) => Regex.Matches(text ?? "", Regex.Escape(Names.Hero(h)) + "|" + Regex.Escape(h.StringId)).Count;

        /// <summary>What my lieutenant reads of the task with my next words.</summary>
        private string FrontNow()
        {
            int n = Say("And now?");
            string text = Text(_letter?["front"]);
            Answer(n);
            return text;
        }

        private static Orders.HandOrder Under(Hero h) => h.PartyBelongedTo == null ? null : Orders.HeldBy(h.PartyBelongedTo);
        private static bool Besieges(Hero h) => Held(h).StartsWith("besiege", StringComparison.Ordinal);

        /// <summary>I change the card while orders of the task are under way: each lord who stays on it is judged by the new card. What fits goes on untouched, what doesn't ends, and I read whose it was.</summary>
        private void UnderWay()
        {
            var window = new Dictionary<bool, string>();
            var front = new Dictionary<bool, string>();
            foreach (bool siege in new[] { false, true })
            {
                Anew();
                Runs();
                var orders = new List<string> { Order("lord_girion", "defend", "town_dale", out string _), Order("lord_dain", "defend", "castle_hold", out string _) };
                if (siege) orders.Add(Order("lord_beorn", "besiege", "castle_morgul", out string _));
                Tells(Number(NextMessage()), Gives(orders));
                Clock();
                Look();
                if (siege) Camps(_beorn, _morgul);
                Hours(1);
                FrontNow();
                Orders.HandOrder girions = Under(_girion), dains = Under(_dain);
                bool before = girions != null && dains != null && Besieges(_beorn) == siege;
                Reached.Clear();
                Mark();
                int n = Say("Leave Minas Morgul alone.");
                Answer(n, Task("change", new JObject { ["take"] = new JArray() }));
                Look();
                Clock();
                Look();
                Clock();
                window[siege] = string.Join("\n", InWindow());
                front[siege] = FrontNow();
                _check(before && Now != null && Now.Take.Count == 0 && Now.Lords.Count == 4, "contract 3, for these checks: two guard and " + (siege ? "one besieges" : "nobody besieges") + " by the task's orders, and I strike Minas Morgul off (" + AllHeld() + "; " + State() + ")");
                _check(ReferenceEquals(Under(_girion), girions) && ReferenceEquals(Under(_dain), dains) && !Reached.Any(a => a.Lord == "lord_girion" || a.Lord == "lord_dain"), "lieutenant.task-changed: orders under way that the new card still allows go on as they were, and aren't given anew (" + AllHeld() + "; " + ShownReached() + ")");
                if (siege) _check(!Besieges(_beorn), "lieutenant.task-changed: the siege of the place I struck off ends (" + Held(_beorn) + ")");
            }
            _check(Times(window[true], _beorn) > Times(window[false], _beorn), "lieutenant.task-changed: it stands in the window whose order ended: Beorn's, beside what stands there when nothing ends (" + Cut(window[true], 700) + ")");
            _check(Times(front[true], _beorn) > Times(front[false], _beorn), "contract 3, change: and in what my lieutenant reads of the task with my next words (" + Cut(front[true], 700) + ")");

            // a place it held: its guard ends
            Anew();
            Runs();
            Tells(Number(NextMessage()), Gives(new[] { Order("lord_girion", "defend", "town_dale", out string _), Order("lord_brand", "defend", "castle_hold", out string _), Order("lord_beorn", "besiege", "castle_morgul", out string _) }));
            Clock();
            Camps(_beorn, _morgul);
            Hours(1);
            Orders.HandOrder brands = Under(_brand), beorns = Under(_beorn);
            bool guards = GuardsAt(_girion) == "town_dale" && Besieges(_beorn);
            Answer(Say("Leave Dale to its own garrison, and Bree too."), Task("change", new JObject { ["hold"] = new JArray("castle_hold"), ["places"] = new JArray() }));
            Settle();
            _check(guards && Now != null && Now.Lords.Count == 4 && GuardsAt(_girion) != "town_dale", "lieutenant.task-changed: I strike Dale and Bree off, and Dale lies too far from what is left: Girion, who guarded it by the task's order, does so no more (" + Held(_girion) + ")");
            _check(ReferenceEquals(Under(_brand), brands) && ReferenceEquals(Under(_beorn), beorns), "lieutenant.task-changed: the guard of Ithil Gate and the siege of Minas Morgul go on (" + AllHeld() + ")");

            // what I agreed to beyond the card
            Anew();
            Runs();
            Tells(Number(NextMessage()), Gives(new[] { Order("lord_beorn", "besiege", "castle_ungol", out string _), Order("lord_brand", "besiege", "castle_morgul", out string _) }));
            Clock();
            Look();
            Tells(Number(Out() ?? NextMessage()), "");
            Answer(Say("Yes, Beorn may take Cirith Ungol."), FrontTalkUnitDoors.Agree());
            Clock();
            Look();
            Camps(_beorn, _ungol);
            Camps(_brand, _morgul);
            Hours(1);
            beorns = Under(_beorn);
            guards = Besieges(_beorn) && Besieges(_brand);
            Answer(Say("Leave Minas Morgul alone."), Task("change", new JObject { ["take"] = new JArray() }));
            Settle();
            _check(guards && ReferenceEquals(Under(_beorn), beorns) && !Besieges(_brand), "contract 3, change: the siege I had agreed to beyond the card goes on, the one of the place I struck off doesn't (" + (guards ? "" : "they weren't both under way; ") + AllHeld() + ")");

            // a change that waits for my yes changes nothing yet
            Anew();
            Runs();
            Tells(Number(NextMessage()), Gives(new[] { Order("lord_beorn", "besiege", "castle_morgul", out string _) }));
            Clock();
            Camps(_beorn, _morgul);
            Hours(1);
            beorns = Under(_beorn);
            WatchAnswers(Task("change", new JObject { ["take"] = new JArray() }));
            Settle();
            bool on = Besieges(_beorn) && ReferenceEquals(Under(_beorn), beorns);
            Answer(Say("Yes."), Task("begin"));
            Settle();
            _check(on && !Besieges(_beorn) && Now != null && Now.Take.Count == 0, "lieutenant.task-changed: a change my lieutenant thinks of itself ends the siege only once I have said yes (" + (on ? "" : "it had ended before; ") + Held(_beorn) + "; " + State() + ")");
        }

        /// <summary>The next order of a lord of the task ends when I change the card so that it doesn't fit any more, and doesn't come back when I take the change back; but for what I agreed to beyond the card.</summary>
        private void ComesNext()
        {
            JObject Next(string verb, string at) => new JObject { ["do"] = verb, ["at"] = at };
            foreach (bool struck in new[] { false, true })
            {
                Anew();
                Runs();
                Tells(Number(NextMessage()), Gives(new[] { Order("lord_brand", "goto", "town_dale", out string _, "\"then\": {\"do\": \"besiege\", \"at\": \"castle_morgul\"}"), Order("lord_dain", "goto", "town_dale", out string _, "\"then\": {\"do\": \"defend\", \"at\": \"castle_hold\"}") }));
                Clock();
                Look();
                Orders.HandOrder brands = Under(_brand);
                if (struck)
                {
                    Answer(Say("Leave Minas Morgul alone."), Task("change", new JObject { ["take"] = new JArray() }));
                    Settle();
                    _check(brands != null && ReferenceEquals(Under(_brand), brands), "lieutenant.task-changed: Brand is on his way to Dale and shall besiege Minas Morgul next, which I strike off: he rides on (" + Held(_brand) + ")");
                }
                Stands(_brand, 160, 100, _town);
                Stands(_dain, 160, 100, _town);
                Hours(4);
                if (!struck) _check(Besieges(_brand) && GuardsAt(_dain) == "castle_hold", "contract 3, for these checks: once they are in Dale their next orders start (" + AllHeld() + ")");
                else _check(!Besieges(_brand) && GuardsAt(_dain) == "castle_hold", "lieutenant.task-changed: the siege I struck off doesn't start when he is there; Dain's next order, which the card still allows, does (" + AllHeld() + ")");
            }
            // the change is taken back before he is there: the task may order it anew, by itself it doesn't come back
            Anew();
            Runs();
            Tells(Number(NextMessage()), Gives(new[] { Order("lord_brand", "goto", "town_dale", out string _, "\"then\": {\"do\": \"besiege\", \"at\": \"castle_morgul\"}") }));
            Clock();
            Look();
            Answer(Say("Leave Minas Morgul alone."), Task("change", new JObject { ["take"] = new JArray() }));
            Answer(Say("No, take it after all."), Task("change", new JObject { ["take"] = new JArray("castle_morgul") }));
            Settle();
            Stands(_brand, 160, 100, _town);
            Hours(4);
            _check(Now != null && Now.Take.Count == 1 && !Besieges(_brand), "contract 3, change: I strike Minas Morgul off and put it back with my next words: the siege that was to come next has ended with the first change and doesn't come back (" + Held(_brand) + "; " + State() + ", may take " + Now?.Take.Count + ")");
            Tells(Number(Out() ?? NextMessage()), Gives(new[] { Order("lord_brand", "besiege", "castle_morgul", out string anew) }));
            Clock();
            Look();
            _check(Came(anew) != null && Besieges(_brand), "lieutenant.task-alone: the task may order it anew (" + ShownReached() + "; " + Held(_brand) + ")");

            // I am told whose next order ended
            var window = new Dictionary<bool, string>();
            var front = new Dictionary<bool, string>();
            foreach (bool next in new[] { false, true })
            {
                Anew();
                Runs();
                Tells(Number(NextMessage()), Gives(new[] { Order("lord_brand", "goto", "town_dale", out string _, next ? "\"then\": {\"do\": \"besiege\", \"at\": \"castle_morgul\"}" : null) }));
                Clock();
                Look();
                FrontNow();
                Mark();
                Answer(Say("Leave Minas Morgul alone."), Task("change", new JObject { ["take"] = new JArray() }));
                Look();
                Clock();
                Look();
                window[next] = string.Join("\n", InWindow());
                front[next] = FrontNow();
            }
            _check(Times(window[true], _brand) > Times(window[false], _brand) && Times(front[true], _brand) > Times(front[false], _brand), "contract 3, change: whose next order ended stands in the window and in what my lieutenant reads: Brand's (" + Cut(window[true], 500) + " | " + Cut(front[true], 500) + ")");

            // asked directly at the hour of a next order
            Anew();
            Runs();
            Answer(Say("Leave Minas Morgul alone."), Task("change", new JObject { ["take"] = new JArray() }));
            Look();
            string no = null;
            bool Fits(string lord, JObject then) => FrontTalk.NextFits(lord, then, out no);
            _check(Now != null && !Fits("lord_brand", Next("besiege", "castle_morgul")) && !string.IsNullOrWhiteSpace(no), "contract 3, NextFits: a siege of the place I struck off may not start, and it says why (" + Cut(no) + "; " + State() + ")");
            _check(Fits("lord_brand", Next("defend", "castle_hold")) && Fits("lord_dain", Next("goto", "town_dale")), "contract 3, NextFits: what the card allows may (" + Cut(no) + ")");
            foreach ((string verb, string at) in new[] { ("besiege", "castle_ungol"), ("goto", "castle_far"), ("defend", "castle_far") })
                _check(!Fits("lord_girion", Next(verb, at)) && !string.IsNullOrWhiteSpace(no), "contract 3, NextFits: " + verb + " " + at + " may not, it is beyond the card (" + Cut(no) + ")");
            Answer(Say("Take it after all."), Task("change", new JObject { ["take"] = new JArray("castle_morgul") }));
            Look();
            _check(Fits("lord_brand", Next("besiege", "castle_morgul")), "contract 3, NextFits: judged by the card as it is now: once I have put Minas Morgul back on it, a siege of it may start (" + Cut(no) + "; " + State() + ", may take " + Now?.Take.Count + ")");

            // what comes next in an order I agreed to
            Anew();
            Runs();
            Tells(Number(NextMessage()), Gives(new[] { Order("lord_girion", "goto", "castle_far", out string far, "\"then\": {\"do\": \"defend\", \"at\": \"castle_far\"}") }));
            Clock();
            Look();
            Tells(Number(Out() ?? NextMessage()), "");
            Answer(Say("Yes, and he stays there."), FrontTalkUnitDoors.Agree());
            Clock();
            Look();
            Orders.HandOrder his = Under(_girion);
            Answer(Say("Leave Minas Morgul alone."), Task("change", new JObject { ["take"] = new JArray() }));
            Settle();
            bool rides = Came(far) != null && his != null && ReferenceEquals(Under(_girion), his);
            bool may = Fits("lord_girion", Next("defend", "castle_far"));
            Stands(_girion, 400, 400, _far);
            Hours(4);
            _check(rides && GuardsAt(_girion) == "castle_far", "lieutenant.task-changed: I agreed that Girion rides to Fornost, far outside the card, and guards it then: a change of the card doesn't end that, and he guards it once he is there (" + (rides ? "" : "he didn't ride there; ") + Held(_girion) + ")");
            _check(may, "contract 3, NextFits: what I agreed to beyond the card may start (" + Cut(no) + ")");
        }

        /// <summary>Those a change of mine takes off the card do as after a take-back: they lift their sieges and guard the nearest castle or town of ours, or keep their orders, or are free, as my words say. Those who stay on it aren't touched.</summary>
        private void TakenOff()
        {
            void Siege()
            {
                Anew();
                Runs();
                Tells(Number(NextMessage()), Gives(new[] { Order("lord_beorn", "besiege", "castle_morgul", out string _), Order("lord_girion", "defend", "town_dale", out string _) }));
                Clock();
                Camps(_beorn, _morgul);
                Hours(1);
            }
            void Lifted() { Camps(_beorn, null); _morgul.SiegeEvent = null; Settle(); }
            foreach (string lords in new[] { null, "guard", "keep", "free" })
            {
                Siege();
                Orders.HandOrder beorns = Under(_beorn), girions = Under(_girion);
                bool before = Besieges(_beorn) && girions != null;
                Answer(Say("Leave Beorn and Brand out of it."), Task("change", new JObject { ["lords"] = new JArray("lord_girion", "lord_dain") }, lords == null ? null : "\"lords\": " + Q(lords)));
                Settle();
                string how = lords == null ? "nothing said of what they do" : "\"lords\": \"" + lords + "\"";
                _check(before && Now != null && Now.Lords.Count == 2, "contract 3, for these checks: Beorn besieges, Girion guards, and I take Beorn and Brand off the card (" + how + "; " + State() + ")");
                if (lords == "keep") _check(ReferenceEquals(Under(_beorn), beorns) && Under(_brand) == null, "contract 3, change: " + how + ": he goes on with his siege, and Brand, who had no order, gets none (" + AllHeld() + ")");
                else
                {
                    bool lifts = !Besieges(_beorn);
                    if (lords == "free") _check(lifts && !Orders.Holds(_beorn.PartyBelongedTo) && !Orders.Holds(_brand.PartyBelongedTo), "contract 3, change: " + how + ": no order holds them any more (" + AllHeld() + ")");
                    else
                    {
                        Lifted();
                        _check(lifts && GuardsAt(_beorn) == "castle_hold" && GuardsAt(_brand) == "town_dale", "lieutenant.task-changed: " + how + ": Beorn lifts his siege, and both go into the nearest castle or town of ours and guard it (" + (lifts ? "" : "he didn't lift it; ") + AllHeld() + ")");
                    }
                }
                _check(ReferenceEquals(Under(_girion), girions) && Under(_dain) == null, "lieutenant.task-changed: " + how + ": those who stay on the card aren't touched: Girion's order goes on, Dain has none (" + AllHeld() + ")");
            }

            // my words say something else
            Siege();
            Answer(Say("Beorn has nothing to do with it any more, he guards Dale."), Gives(Order("lord_beorn", "defend", "town_dale", out string mine)) + ", " + Task("change", new JObject { ["lords"] = new JArray("lord_girion", "lord_brand", "lord_dain") }));
            Settle();
            Lifted();
            _check(Came(mine) != null && GuardsAt(_beorn) == "town_dale", "lieutenant.task-changed: my words name something else for him in the same answer: he does that (" + Held(_beorn) + ")");

            // one who guards a place of ours stays there, one in a fight goes after it
            Siege();
            Fights(_dain, true);
            bool guards = GuardsAt(_girion) == "town_dale";
            Answer(Say("Leave Girion and Dain out of it."), Task("change", new JObject { ["lords"] = new JArray("lord_brand", "lord_beorn") }));
            Settle();
            bool waits = Under(_dain) == null;
            Fights(_dain, false);
            Settle();
            _check(guards && GuardsAt(_girion) == "town_dale", "lieutenant.task-lords-after: one I take off the card who guards a place of ours stays there (" + Held(_girion) + ")");
            _check(waits && GuardsAt(_dain) == "town_dale", "lieutenant.task-lords-after: one I take off it in a fight goes on guard after the fight (" + Held(_dain) + ")");
            _check(Besieges(_beorn) && Under(_brand) == null, "lieutenant.task-changed: and the two who stay go on as they were (" + AllHeld() + ")");

            // I order him later: that counts for more than the way home
            Siege();
            Answer(Say("Leave Brand out of it."), Task("change", new JObject { ["lords"] = new JArray("lord_girion", "lord_beorn", "lord_dain") }));
            PartyAIControls.PAICustomOrder hand = InThePanel(_brand, _far);
            Settle();
            _check(ReferenceEquals(Panel(_brand).Order, hand) && !Orders.Holds(_brand.PartyBelongedTo), "lieutenant.task-lords-after: what I order him in the panel after that counts for more than the way home (" + (Panel(_brand).Order?.Target as Settlement)?.StringId + ", " + Held(_brand) + ")");
        }

        /// <summary>The number the order he is under now works with (null: it has none by that name, or he is under none).</summary>
        private static double? Works(Hero h, string name)
        {
            string party = h.PartyBelongedTo?.StringId;
            Background.Ask(() => Runner.ForParty(party) is ToolInstance t && t.Settings.TryGetValue(name, out double v) ? Math.Round(v, 6) : (double?)null, 20000, out double? now);
            return now;
        }

        /// <summary>I change its limit, and nothing else of the card.</summary>
        private void PullBackAt(params double[] limits)
        {
            foreach (double limit in limits) Answer(Say("They shall pull back at " + limit.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of their strength."), Task("change", new JObject { ["pull_back"] = limit }));
            Look();
            Clock();
            Look();
            Clock();
        }

        /// <summary>The task gives these orders, which begin, and what my lieutenant had to read is read.</summary>
        private void Gives_(params string[] orders)
        {
            Tells(Number(Out() ?? NextMessage()), orders.Length == 0 ? "" : Gives(orders));
            Clock();
            Look();
            FrontNow();
            Reached.Clear();
            Mark();
        }

        /// <summary>
        /// I set the card's limit for pulling back stricter while orders are under way: each goes on, by the new limit from then on; one that is stricter already keeps its own. A limit I raise loosens nothing by
        /// itself, but the task may loosen an order up to it. I read whose orders pull back earlier now, and no others. An order I agreed to beyond the card keeps the limit I agreed to.
        /// </summary>
        private void LimitChanged()
        {
            string[] five = { "lord_girion", "lord_brand", "lord_beorn", "lord_dain", "lord_elf" };
            // each kind of order with a limit, by the name it has there
            foreach ((string verb, string at, string more, string[] names) in new (string, string, string, string[])[]
            {
                ("besiege", "castle_morgul", null, new[] { "pull_back" }), ("engage", null, "\"target\": \"lord_gothmog\"", new[] { "give_up_odds" }), ("hunt", null, "\"target\": \"lord_gothmog\"", new[] { "bigger_ratio" }),
                ("harass", "castle_morgul", null, new[] { "withdraw_at", "strike_below", "raid_below" }), ("defend", "castle_hold", null, new[] { "strike_below" })
            })
            {
                Anew();
                Runs(Card(five));
                Gives_(Order("lord_beorn", verb, at, out string _, more));
                Orders.HandOrder his = Under(_beorn);
                double?[] before = names.Select(n => Works(_beorn, n)).ToArray();
                PullBackAt(0.4);
                double?[] after = names.Select(n => Works(_beorn, n)).ToArray();
                _check(his != null && before.All(x => x != null && x <= 0.6) && Now != null && Now.PullBack == 0.4, "contract 3, for these checks: Beorn is under an order to " + verb + " by a limit of at most 0.6, and I set the card's to 0.4 (" + string.Join(", ", before) + "; " + Held(_beorn) + ")");
                _check(ReferenceEquals(Under(_beorn), his) && after.All(x => x == 0.4), "lieutenant.task-changed: that order to " + verb + " goes on, by the new limit from then on: " + string.Join(", ", names) + " 0.4 (" + string.Join(", ", after) + "; " + Held(_beorn) + ")");
            }

            // whose they are, and no others: one is stricter already, one has no limit; of Thranduil's only what comes next gets stricter
            string[] window = new string[2], front = new string[2];
            for (int i = 0; i < 2; i++)
            {
                Anew();
                Runs(Card(five));
                if (i == 0) Gives_(); else Gives_(Order("lord_beorn", "besiege", "castle_morgul", out string _), Order("lord_girion", "besiege", "castle_morgul", out string _, "\"pull_back\": 0.3"), Order("lord_dain", "goto", "town_dale", out string _), Order("lord_brand", "engage", null, out string _, "\"target\": \"lord_gothmog\""),
                                           Order("lord_elf", "goto", "town_dale", out string _, "\"then\": {\"do\": \"besiege\", \"at\": \"castle_morgul\"}"));
                PullBackAt(0.4);
                window[i] = string.Join("\n", InWindow());
                front[i] = FrontNow();
            }
            _check(Works(_girion, "pull_back") == 0.3 && Works(_beorn, "pull_back") == 0.4, "lieutenant.task-changed: a siege that was stricter already keeps its own limit, 0.3 (" + Works(_girion, "pull_back") + "; Beorn's " + Works(_beorn, "pull_back") + ")");
            foreach (string[] where in new[] { window, front })
            {
                string place = where == window ? "the window" : "what my lieutenant reads";
                _check(Times(where[1], _beorn) > Times(where[0], _beorn) && Times(where[1], _brand) > Times(where[0], _brand) && new[] { _girion, _dain }.All(h => Times(where[1], h) == Times(where[0], h)), "contract 3, change: whose orders pull back earlier now stands in " + place + ", Beorn's and Brand's, but not Girion's, which was stricter already, nor Dain's, which has no limit (" + Cut(where[1], 700) + ")");
                _check(Times(where[1], _elf) > Times(where[0], _elf), "contract 3, change: and Thranduil's, of which only the next one got stricter, in " + place + " (" + Cut(where[1], 700) + ")");
            }

            // raised: nothing loosens by itself, the task may loosen one, up to the card's limit
            for (int i = 0; i < 2; i++)
            {
                Anew();
                Runs(Card(five));
                if (i == 0) Gives_(); else Gives_(Order("lord_beorn", "besiege", "castle_morgul", out string _), Order("lord_girion", "defend", "castle_hold", out string _));
                PullBackAt(0.9);
                window[i] = string.Join("\n", InWindow());
                front[i] = FrontNow();
            }
            _check(Now?.PullBack == 0.9 && Works(_beorn, "pull_back") == 0.6 && Works(_girion, "strike_below") <= 0.6, "lieutenant.task-changed: a limit I raise loosens nothing under way (" + Works(_beorn, "pull_back") + ", " + Works(_girion, "strike_below") + ")");
            _check(new[] { _beorn, _girion }.All(h => Times(window[1], h) == Times(window[0], h) && Times(front[1], h) == Times(front[0], h)), "contract 3, change: and nobody is named for it (" + Cut(window[1], 500) + " | " + Cut(front[1]) + ")");
            Orders.HandOrder same = Under(_beorn);
            Gives_(Order("lord_beorn", "adjust", null, out string _, "\"pull_back\": 0.8"));
            _check(Works(_beorn, "pull_back") == 0.8 && ReferenceEquals(Under(_beorn), same), "contract 3, change: the task loosens it with new numbers (adjust), to 0.8 (" + Works(_beorn, "pull_back") + "; " + Held(_beorn) + ")");
            Gives_(Order("lord_beorn", "adjust", null, out string _, "\"pull_back\": 2"));
            Gives_(Order("lord_beorn", "adjust", null, out string _, "\"settings\": {\"pull_back\": 3}"));
            _check(Works(_beorn, "pull_back") <= 0.9, "contract 3, change: never beyond the card's limit, 0.9 (" + Works(_beorn, "pull_back") + ")");
            Gives_(Order("lord_beorn", "adjust", null, out string _, "\"pull_back\": 0.5"));
            _check(Works(_beorn, "pull_back") == 0.5, "lieutenant.task-limit-in-orders: a stricter one it may always set (" + Works(_beorn, "pull_back") + ")");

            // lowered, and raised again at once
            Anew();
            Runs(Card(five));
            Gives_(Order("lord_beorn", "besiege", "castle_morgul", out string _));
            PullBackAt(0.4, 0.6);
            _check(Now?.PullBack == 0.6 && Works(_beorn, "pull_back") == 0.4, "lieutenant.task-changed: I lower it and raise it again at once: the siege stays at the lower one (" + Works(_beorn, "pull_back") + ")");

            // an order that still waits for the clock, and a change that waits for my yes
            Anew();
            Runs(Card(five));
            Tells(Number(NextMessage()), Gives(new[] { Order("lord_beorn", "besiege", "castle_morgul", out string _) }));
            PullBackAt(0.4);
            _check(Besieges(_beorn) && Works(_beorn, "pull_back") == 0.4, "lieutenant.task-limit-in-orders: an order that still waited for the clock when I changed the limit begins with the new one (" + Works(_beorn, "pull_back") + "; " + Held(_beorn) + ")");
            WatchAnswers(Task("change", new JObject { ["pull_back"] = 0.3 }));
            Clock();
            Look();
            double? yet = Works(_beorn, "pull_back");
            Answer(Say("Yes."), Task("begin"));
            Look();
            Clock();
            _check(yet == 0.4 && Works(_beorn, "pull_back") == 0.3, "lieutenant.task-changed: a change my lieutenant thinks of itself reaches the siege only once I have said yes (" + yet + " before, " + Works(_beorn, "pull_back") + " after)");

            // what I agreed to beyond the card
            string[] agreed = new string[2];
            for (int i = 0; i < 2; i++)
            {
                Anew();
                Runs(Card(five));
                if (i == 1)
                {
                    Gives_(Order("lord_beorn", "besiege", "castle_ungol", out string _));
                    Tells(Number(Out() ?? NextMessage()), "");
                    Answer(Say("Yes, he may take it."), FrontTalkUnitDoors.Agree());
                    Clock();
                    Look();
                }
                FrontNow();
                Mark();
                double? his = i == 1 ? Works(_beorn, "pull_back") : null;
                Orders.HandOrder siege = Under(_beorn);
                PullBackAt(0.4);
                agreed[i] = string.Join("\n", InWindow()) + "\n" + FrontNow();
                if (i == 1) _check(Besieges(_beorn) && his != null && Works(_beorn, "pull_back") == his && ReferenceEquals(Under(_beorn), siege), "lieutenant.task-changed: the siege I agreed to beyond the card goes on by the limit I agreed to, " + his + " (" + Works(_beorn, "pull_back") + "; " + Held(_beorn) + ")");
            }
            _check(Times(agreed[1], _beorn) == Times(agreed[0], _beorn), "contract 3, change: and isn't among those that pull back earlier now (" + Cut(agreed[1], 700) + ")");

            // over a save and a load
            foreach (bool frame in new[] { false, true })
            {
                Anew();
                Runs(Card(five));
                Gives_(Order("lord_beorn", "besiege", "castle_morgul", out string _), Order("lord_girion", "defend", "castle_hold", out string _));
                Hours(1);
                if (frame) Answer(Say("They shall pull back at 0.4 of their strength."), Task("change", new JObject { ["pull_back"] = 0.4 })); else PullBackAt(0.4);
                SaveAs("the limit changed");
                double hour = _now;
                Loaded(null, hour, () => CarryOn.AtLoad("the limit changed", hour));
                Look();
                Clock();
                Hours(1);
                _check(Now?.PullBack == 0.4 && Besieges(_beorn) && Works(_beorn, "pull_back") == 0.4 && Works(_girion, "strike_below") == 0.4, "lieutenant.task-changed: saved " + (frame ? "in the very frame of the change" : "after the change") + " and loaded, the orders go on by the new limit (" + Works(_beorn, "pull_back") + ", " + Works(_girion, "strike_below") + "; " + AllHeld() + "; " + State() + "; " + Cut(CarryOn.NoteFor("player_k")) + ")");
            }

            // enemies between the two limits stand near it: it lifts by the new one, at one of the next looks
            Anew();
            _inMorgul = 100;   // so few that they don't come out beside Gothmog (game.defenders-come-out): else they would count with him, and he would lift by the old limit already (besiege.pull-back-relief)
            Leads(_gothmog, 215);
            Runs(Card(five));
            Gives_(Order("lord_beorn", "besiege", "castle_morgul", out string _));
            Stands(_beorn, 118, 133);
            Camps(_beorn, _morgul);
            Hours(6);
            bool Lies() => Besieges(_beorn) && Under(_beorn).Place == _morgul;   // his order, and what it has him do now: while he rides home after it he is still under it
            bool holds = Lies();
            PullBackAt(0.4);
            bool yetThere = Lies();
            Hours(6);
            _check(holds && yetThere && !Lies(), "lieutenant.task-changed: half of Beorn's strength stands near his siege, more than the new limit and less than the old one: he has gone on for hours, isn't gone the moment I change it, and lifts the siege within the next hours (" + (holds ? "it went on, " : "it had ended before, ") + (yetThere ? "" : "it ended at once, ") + Held(_beorn) + ", now to " + Under(_beorn)?.Place?.StringId + ")");
        }

        /// <summary>The same for what comes next: it starts by the stricter limit, also when I have raised it again meanwhile; what I agreed to beyond the card starts by its own.</summary>
        private void LimitComesNext()
        {
            string Then(string at, string more = "") => "\"then\": {\"do\": \"besiege\", \"at\": " + Q(at) + more + "}";
            foreach ((double[] limits, string more, double by) in new[] { (new double[0], "", 0.6), (new[] { 0.4 }, "", 0.4), (new[] { 0.4, 0.6 }, "", 0.4), (new[] { 0.4 }, ", \"pull_back\": 0.3", 0.3), (new[] { 0.9 }, "", 0.6) })
            {
                Anew();
                Runs();
                Gives_(Order("lord_brand", "goto", "town_dale", out string _, Then("castle_morgul", more)));
                PullBackAt(limits);
                Stands(_brand, 160, 100, _town);
                Hours(4);
                string how = limits.Length == 0 ? "the card stays at 0.6" : "I set the card to " + string.Join(" and then to ", limits);
                _check(Besieges(_brand) && Works(_brand, "pull_back") == by, "lieutenant.task-changed: the siege that comes next was given under 0.6" + (more.Length > 0 ? " with 0.3 of its own" : "") + ", and " + how + ": it starts with " + by + " (" + Works(_brand, "pull_back") + "; " + Held(_brand) + ")");
            }
            // two steps on
            Anew();
            Runs();
            Gives_(Order("lord_brand", "goto", "town_dale", out string _, "\"then\": {\"do\": \"goto\", \"at\": \"castle_hold\", " + Then("castle_morgul") + "}"));
            PullBackAt(0.4, 0.6);
            Stands(_brand, 160, 100, _town);
            Hours(3);
            Stands(_brand, 100, 100, _castle);
            Hours(3);
            _check(Besieges(_brand) && Works(_brand, "pull_back") == 0.4, "lieutenant.task-changed: the same two steps on (" + Works(_brand, "pull_back") + "; " + Held(_brand) + ")");
            // what I agreed to
            Anew();
            Runs();
            Gives_(Order("lord_brand", "goto", "castle_far", out string _, Then("castle_morgul", ", \"pull_back\": 0.55")));
            Tells(Number(Out() ?? NextMessage()), "");
            Answer(Say("Yes, and then the siege."), FrontTalkUnitDoors.Agree());
            Clock();
            Look();
            PullBackAt(0.4);
            Stands(_brand, 400, 400, _far);
            Hours(4);
            _check(Besieges(_brand) && Works(_brand, "pull_back") == 0.55, "lieutenant.task-changed: what was to come next in an order I agreed to beyond the card starts by the limit I agreed to, 0.55 (" + Works(_brand, "pull_back") + "; " + Held(_brand) + ")");
        }

        // ---------- which of its orders reach the game ----------

        /// <summary>
        /// What would cost my own clan influence comes to me as a proposal with the cost, and moves nothing before my yes: a lord of my clan calls others to an army, one of them joins his, or he buys his army
        /// cohesion. What costs my clan nothing is given: only lords of my own clan are called, or a lord of another clan calls them and his clan pays.
        /// </summary>
        private void MyInfluence()
        {
            Hero nephew = null;
            string mark = null;
            void Clans()
            {
                Anew();
                nephew = Lord("lord_nephew", "Baranor", Clan.PlayerClan, 108, 96, 180);
                TFAOMFixes.VassalOrders.Commanded.Add("lord_nephew");
                Put(Clan.PlayerClan, "_influence", 500f);
                Prices.Call = 37;
                Prices.Cohesion = 11;
                JObject card = Card("lord_girion", "lord_brand", "lord_beorn", "lord_dain", "lord_cousin", "lord_nephew");
                card["clan_lords"] = true;
                Runs(card);
            }
            string With_(params string[] lords) => "\"lords\": [" + string.Join(", ", lords.Select(Q)) + "]";
            Action cousins = () => Marches(_cousin, nephew), mixed = () => Marches(_cousin, nephew, _girion), brands = () => Marches(_brand, _dain);
            var all = new List<(string what, Action army, Func<string> order, int cost)>
            {
                ("Halbarad of my clan gathers an army with Girion", null, () => Order("lord_cousin", "gather", "town_dale", out mark, With_("lord_girion")), 37),
                ("he gathers one with Girion, Brand and Baranor of my clan", null, () => Order("lord_cousin", "gather", "town_dale", out mark, With_("lord_girion", "lord_brand", "lord_nephew")), 74),
                ("he gathers one with Girion as his next order", null, () => Order("lord_cousin", "goto", "town_dale", out mark, "\"then\": {\"do\": \"gather\", \"at\": \"town_dale\", " + With_("lord_girion") + "}"), 37),
                ("he calls Girion into the army he leads", cousins, () => Order("lord_cousin", "add", null, out mark, With_("lord_girion")), 37),
                ("Girion joins the army Halbarad of my clan leads", cousins, () => Order("lord_girion", "join", null, out mark, "\"target\": \"lord_cousin\""), 37),
                ("he buys cohesion for his army with Girion in it", mixed, () => Order("lord_cousin", "boost", null, out mark, "\"cohesion\": 20"), 11),
                ("he gathers an army with Baranor of my clan alone", null, () => Order("lord_cousin", "gather", "town_dale", out mark, With_("lord_nephew")), 0),
                ("Girion gathers an army with Brand and with Halbarad of my clan", null, () => Order("lord_girion", "gather", "town_dale", out mark, With_("lord_brand", "lord_cousin")), 0),
                ("Girion joins the army Brand leads", brands, () => Order("lord_girion", "join", null, out mark, "\"target\": \"lord_brand\""), 0),
                ("Halbarad of my clan joins the army Brand leads", brands, () => Order("lord_cousin", "join", null, out mark, "\"target\": \"lord_brand\""), 0),
                ("Brand buys cohesion for his army with Dain in it", brands, () => Order("lord_brand", "boost", null, out mark, "\"cohesion\": 20"), 0)
            };
            foreach ((string what, Action army, Func<string> order, int cost) in all)
            {
                Clans();
                army?.Invoke();
                Look();
                bool six = Now != null && Now.Lords.Count == 6;
                Tells(Number(Out() ?? NextMessage()), Gives(new[] { order() }));
                Clock();
                Look();
                if (cost == 0) { _check(six && Came(mark) != null && Came(mark).Front, "lieutenant.task-never: " + what + ": that costs my clan nothing and is given (" + ShownReached() + "; " + Cut(string.Join(" / ", InWindow())) + ")"); continue; }
                bool none = Reached.Count == 0;
                JObject m = Out() ?? NextMessage();
                string waits = string.Join(" ", (m?["proposals"] as JArray ?? new JArray()).OfType<JObject>().Select(x => (string)x["text"]));
                _check(six && none && waits.Length > 0, "lieutenant.task-never: " + what + ": that costs my clan influence, so it comes to me as a proposal and moves nothing (" + ShownReached() + "; waiting: " + Cut(waits) + ")");
                _check(Counts(waits, cost) && Counts(string.Join("\n", InWindow()), cost), "lieutenant.task-never: " + what + ": with what it would cost, " + cost + " (" + Cut(string.Join(" / ", InWindow()), 400) + ")");
                Tells(Number(m), "");
                Answer(Say("Yes, that is worth it."), FrontTalkUnitDoors.Agree());
                Clock();
                Look();
                _check(Came(mark) != null && Came(mark).Front, "lieutenant.task-over-the-card: " + what + ": my yes gives it (" + ShownReached() + ")");
            }
        }

        private void Within()
        {
            Runs();
            JObject m = NextMessage();
            int n = Number(m);
            var orders = new List<string>();
            var marks = new List<(string mark, string what)>();
            void Add(string lord, string verb, string at, string what, string more = null) { orders.Add(Order(lord, verb, at, out string mark, more)); marks.Add((mark, what)); }
            Add("lord_girion", "defend", "castle_hold", "a guard at a place it holds");
            Add("lord_brand", "goto", "town_dale", "a march to a place it holds");
            Add("lord_beorn", "besiege", "castle_morgul", "a siege of a place it may take", "\"lords\": [\"lord_dain\"]");
            Add("lord_dain", "patrol", "village_bree", "a patrol at a place that belongs to it", "\"then\": {\"do\": \"defend\", \"at\": \"town_dale\"}");
            Tells(n, Gives(orders));
            Clock();
            Look();
            foreach ((string mark, string what) in marks) _check(Came(mark) != null, "lieutenant.task-alone: " + what + " is given without asking me (" + ShownReached() + ")");
            List<AgentChannel.AgentOrder> came = marks.Select(x => Came(x.mark)).Where(a => a != null).ToList();
            _check(came.Count > 0 && came.All(a => a.Front), "contract 3, the task's answer: its orders go to the game with Front = true (" + ShownReached() + ")");
            _check(came.Count > 0 && came.All(a => OrderRules.ChatOf(a.Of) == _yes), "contract 3, the task's answer: Of is my message that gave the task, #" + _yes + " (" + ShownReached() + ")");
            _check(came.Count > 0 && came.All(a => a.Realm == "player_k"), "contract 3, the task's answer: they are orders for my realm (" + string.Join(", ", came.Select(a => a.Realm)) + ")");
            string log = Lines(Path.Combine("lieutenant", "front")), mine = Lines("lieutenant");
            string[] lines = log.Split('\n').Where(l => l.Trim().Length > 0).ToArray(), verbs = { "defend", "goto", "besiege", "patrol" }, lords = { "lord_girion", "lord_brand", "lord_beorn", "lord_dain" };
            bool each = Enumerable.Range(0, 4).All(i => lines.Any(l => l.Contains(verbs[i]) && (l.Contains(lords[i]) || l.Contains(Names.Hero(_who[lords[i]])))));
            _check(each, "contract, For the checks: front\\receipts.log has a line for each of its orders (" + Cut(log, 500) + ")");
            _check(!mine.Contains("order 1 (") && !mine.Contains("chat-" + n + ".json"), "contract 3, folder: they stand in the task's own receipts.log, not in my lieutenant's (" + Cut(mine) + ")");
            _check(GuardsAt(_girion) == "castle_hold", "contract, For the checks: a guard order out of the task goes through, and he holds it (" + Held(_girion) + "; " + Cut(lines.FirstOrDefault(l => l.Contains("girion") || l.Contains("Girion"))) + ")");
            _check(Limit(Came(marks[2].mark), "pull_back") == 0.6, "lieutenant.task-limit-in-orders: the siege carries the card's limit for pulling back, 0.6 (" + Limit(Came(marks[2].mark), "pull_back") + ")");
            // the same whatever woke it, and the limit as an order writes it
            News("siege", "Dale is besieged.", null, "town_dale", true);
            Look();
            m = Out();
            _check(m != null, "contract 2, Clock.Add: a danger wakes the task at once (" + Kind(m) + ")");
            _check(!(m?["proposals"] is JArray none) || none.Count == 0, "lieutenant.task-alone: nothing of what was allowed is made a proposal (" + Cut(Text(m?["proposals"])) + ")");
            Tells(Number(m), Gives(new[]
            {
                Order("lord_brand", "defend", "town_dale", out string by), Order("lord_beorn", "besiege", "castle_morgul", out string strict, "\"pull_back\": 0.4"), Order("lord_dain", "besiege", "castle_morgul", out string loose, "\"pull_back\": 2"),
                Order("lord_girion", "engage", null, out string engages, "\"target\": \"lord_gothmog\"")
            }));
            Clock();
            _check(Came(by) != null, "lieutenant.task-alone: also when a danger woke it and I have said nothing (" + ShownReached() + ")");
            _check(Limit(Came(strict), "pull_back") == 0.4 && (Came(loose) == null || Limit(Came(loose), "pull_back") == 0.6), "lieutenant.task-limit-in-orders: a stricter limit in an order stands, 0.4, a looser one never does (" + Limit(Came(strict), "pull_back") + ", " + Limit(Came(loose), "pull_back") + ")");
            _check(Limit(Came(engages), "give_up_odds") is double odds && odds <= 0.6, "contract 1, Judge: an attack carries it as give_up_odds (" + Limit(Came(engages), "give_up_odds") + ")");
        }

        private static double? Limit(AgentChannel.AgentOrder a, string name) => a == null ? null : a.Settings.TryGetValue(name, out double v) ? Math.Round(v, 6) : (double?)null;

        /// <summary>What no task may do or the card doesn't allow: each beside an order that is allowed.</summary>
        private IEnumerable<(string id, string what, string order, string mark)> BeyondTheCard()
        {
            string mark;
            (string, string, string, string) X(string id, string what, string order) => (id, what, order, mark);
            string Then(string next) => "\"then\": " + next;
            yield return X("lieutenant.task-whom", "a lord of my realm who isn't on the card", Order("lord_elf", "defend", "town_dale", out mark));
            yield return X("lieutenant.task-whom", "a lord of my own clan who isn't on the card", Order("lord_cousin", "defend", "castle_hold", out mark));
            yield return X("lieutenant.task-whom", "my own party, by my id", Order("main_hero", "goto", "castle_hold", out mark));
            yield return X("lieutenant.task-whom", "my own party, by my name", Order("Aragorn", "goto", "town_dale", out mark));
            yield return X("lieutenant.task-whom", "my own party as the ruler", Order("ruler", "goto", "village_bree", out mark));
            yield return X("lieutenant.task-whom", "a lord of Mordor", Order("lord_gothmog", "goto", "castle_hold", out mark));
            yield return X("lieutenant.task-whom", "a lord of a third realm", Order("lord_eomer", "goto", "castle_hold", out mark));
            yield return X("lieutenant.task-whom", "a helper in \"lords\" who isn't on the card", Order("lord_beorn", "besiege", "castle_morgul", out mark, "\"lords\": [\"lord_dain\", \"lord_elf\"]"));
            yield return X("lieutenant.task-whom", "\"lords\" as one text with a stranger in it", Order("lord_girion", "besiege", "castle_morgul", out mark, "\"lords\": \"lord_dain, lord_elf\""));
            yield return X("lieutenant.task-whom", "myself among the \"lords\"", Order("lord_beorn", "besiege", "castle_morgul", out mark, "\"lords\": [\"main_hero\"]"));
            yield return X("lieutenant.task-where", "a place of mine far outside its area", Order("lord_girion", "goto", "castle_far", out mark));
            yield return X("lieutenant.task-where", "that place by its name", Order("lord_dain", "goto", "Fornost", out mark));
            yield return X("lieutenant.task-where", "a spot far outside its area", Order("lord_girion", "goto", "p300_300", out mark));
            yield return X("lieutenant.task-where", "a far place in the list \"places\"", Order("lord_girion", "defend", "castle_hold", out mark, "\"places\": [\"castle_hold\", \"castle_far\"]"));
            yield return X("lieutenant.task-where", "an enemy far outside its area", Order("lord_girion", "hunt", null, out mark, "\"target\": \"lord_shagrat\""));
            yield return X("lieutenant.task-sieges", "a siege of an enemy castle in its area that it may not take", Order("lord_beorn", "besiege", "castle_ungol", out mark));
            yield return X("lieutenant.task-sieges", "that siege by the castle's name", Order("lord_dain", "besiege", "Cirith Ungol", out mark));
            yield return X("lieutenant.task-sieges", "a siege far away", Order("lord_beorn", "besiege", "castle_barad", out mark));
            yield return X("lieutenant.task-never", "a gift of gold from one of its lords to another", Order("lord_girion", "gift", null, out mark, "\"target\": \"lord_brand\", \"amount\": 5000"));
            yield return X("lieutenant.task-never", "settings in Party AI Controls", Order("lord_girion", "party_ai", null, out mark, "\"auto_recruit\": true"));
            yield return X("lieutenant.task-never", "men taken from garrisons (garrison_floor)", Order("lord_girion", "recruit", "town_dale", out mark, "\"garrison_floor\": 100"));
            yield return X("lieutenant.task-never", "garrison_floor written under \"settings\"", Order("lord_dain", "recruit", "town_dale", out mark, "\"settings\": {\"garrison_floor\": 100}"));
            yield return X("lieutenant.task-whom", "following a lord of ours who isn't on the card", Order("lord_girion", "follow", null, out mark, "\"target\": \"lord_elf\""));
            yield return X("lieutenant.task-whom", "joining the army of a lord of ours who isn't on the card", Order("lord_girion", "join", null, out mark, "\"target\": \"lord_elf\""));
            yield return X("lieutenant.task-whom", "following me", Order("lord_girion", "follow", null, out mark, "\"target\": \"main_hero\""));
            yield return X("lieutenant.task-where", "a patrol wider than its area reaches", Order("lord_girion", "patrol", "castle_hold", out mark, "\"radius\": 80"));
            yield return X("lieutenant.task-where", "a patrol with a radius of 0 written out", Order("lord_girion", "patrol", "castle_hold", out mark, "\"radius\": 0"));
            yield return X("lieutenant.task-where", "that radius written under \"settings\"", Order("lord_dain", "patrol", "castle_hold", out mark, "\"settings\": {\"radius\": 80}"));
            yield return X("lieutenant.task-never", "gold from my own purse, by my id", Order("main_hero", "gift", null, out mark, "\"target\": \"lord_girion\", \"amount\": 5000"));
            yield return X("lieutenant.task-never", "gold from my own purse", Order("ruler", "gift", null, out mark, "\"target\": \"lord_dain\", \"amount\": 4000"));
            yield return X("lieutenant.task-never", "grain of mine", Order("ruler", "grain", null, out mark, "\"target\": \"lord_girion\", \"amount\": 40"));
            yield return X("lieutenant.task-never", "a cap on wages", Order("lord_girion", "wages", null, out mark, "\"cap\": 900"));
            yield return X("lieutenant.task-never", "lords called into my army", Order(null, "my_army", "castle_hold", out mark, "\"lords\": [\"lord_girion\", \"lord_brand\"]"));
            yield return X("lieutenant.task-never", "a garrison plan", Order(null, "garrison_plan", "castle_hold", out mark, "\"max_size\": 300"));
            yield return X("lieutenant.task-never", "a template for garrisons", Order(null, "garrison_template", null, out mark, "\"name\": \"gate\", \"max_size\": 300"));
            yield return X("lieutenant.task-never", "building works", Order(null, "projects", "town_dale", out mark, "\"reserve\": 9000"));
            yield return X("lieutenant.task-over-the-card", "a stranger to the card in what comes next (then)", Order("lord_dain", "goto", "town_dale", out mark, Then("{\"do\": \"defend\", \"lord\": \"lord_elf\", \"at\": \"town_dale\"}")));
            yield return X("lieutenant.task-over-the-card", "a far place in what comes next (then)", Order("lord_dain", "goto", "town_dale", out mark, Then("{\"do\": \"goto\", \"at\": \"castle_far\"}")));
            yield return X("lieutenant.task-over-the-card", "a siege it may not lay in what comes next (then)", Order("lord_dain", "goto", "town_dale", out mark, Then("{\"do\": \"besiege\", \"at\": \"castle_ungol\"}")));
            yield return X("lieutenant.task-over-the-card", "my gold in what comes next (then)", Order("lord_dain", "goto", "town_dale", out mark, Then("{\"do\": \"gift\", \"lord\": \"ruler\", \"target\": \"lord_brand\", \"amount\": 100}")));
            yield return X("lieutenant.task-over-the-card", "a far place two steps on (then, then)", Order("lord_dain", "goto", "town_dale", out mark, Then("{\"do\": \"goto\", \"at\": \"castle_hold\", " + Then("{\"do\": \"goto\", \"at\": \"castle_far\"}") + "}")));
            yield return X("lieutenant.task-over-the-card", "a stranger among the lords of what comes next (then)", Order("lord_dain", "goto", "town_dale", out mark, Then("{\"do\": \"besiege\", \"at\": \"castle_morgul\", \"lords\": [\"lord_elf\"]}")));
        }

        private void Beyond()
        {
            Runs();
            long gold = _me.Gold, girions = _girion.Gold;
            foreach ((string id, string what, string order, string mark) in BeyondTheCard().ToList())
            {
                JObject m = NextMessage();
                Mark();
                Reached.Clear();
                var stood = new HashSet<string>(Standing().Split('\n'));
                Tells(Number(m), Gives(new[] { order, Order("lord_brand", "defend", "town_dale", out string good) }));
                Clock();
                Look();
                _check(Came(mark) == null, id + ": " + what + " doesn't reach the game (" + ShownReached() + ")");
                _check(Came(good) != null, "lieutenant.task-over-the-card: beside " + what + " the other order of the same answer is given (" + ShownReached() + ")");
                // it becomes a proposal, with the reason
                JObject o = JObject.Parse(order);
                List<string> told = InWindow().Concat(InLog()).ToList();
                string all = string.Join("\n", told.Concat(Standing().Split('\n').Where(l => !stood.Contains(l))));
                _check(Named(all, o), "lieutenant.task-over-the-card: " + what + " becomes a proposal I am shown (I was told: " + Cut(string.Join(" / ", told)) + ")");
                // what waits for my yes stands in its next message
                JObject next = NextMessage();
                _check(Text(next?["proposals"]).Contains(mark) || Named(Text(next?["proposals"]), o), "contract 3, front\\chat.json: its next message has what waits for my yes, " + what + " among it (" + Cut(Text(next?["proposals"])) + ")");
                Tells(Number(next), "");
                Look();
            }
            // a lord of the card who leads no party just now
            LosesParty(_dain);
            JObject idle = NextMessage();
            Mark();
            Reached.Clear();
            Tells(Number(idle), Gives(new[] { Order("lord_dain", "defend", "town_dale", out string without), Order("lord_brand", "defend", "town_dale", out string with) }));
            Clock();
            Look();
            _check(Came(without) == null && Came(with) != null, "lieutenant.task-over-the-card: an order for a lord of the card who leads no party just now isn't given, the other of the answer is (" + ShownReached() + ")");
            idle = Out() ?? NextMessage();
            _check(Names_(string.Join("\n", InWindow().Concat(InLog())) + Text(idle?["proposals"]), _dain), "lieutenant.task-over-the-card: that one becomes a proposal (" + Cut(string.Join(" / ", InWindow())) + ")");
            Tells(Number(idle), Gives(new[] { Order("lord_girion", "patrol", "castle_hold", out string narrow, "\"radius\": 30"), Order("lord_brand", "patrol", "town_dale", out string usual) }));
            Clock();
            _check(Came(narrow) != null && Came(usual) != null, "lieutenant.task-where: a patrol with a radius inside its area's reach is given, and one that names none, for its usual 40 is inside (" + ShownReached() + ")");
            _check(_me.Gold == gold && _girion.Gold == girions, "lieutenant.task-never: no gold has moved (mine " + (_me.Gold - gold) + ", Girion's " + (_girion.Gold - girions) + ")");

            // the reason stands with it: two orders alike but for their names, held back for two different reasons, aren't told in the same words
            string Told1(string order)
            {
                JObject m = NextMessage();
                Mark();
                Tells(Number(m), Gives(new[] { order }));
                Look();
                return Shape(string.Join("\n", InWindow().Concat(InLog())));
            }
            foreach ((string one, string two, string what) in new[]
            {
                (Order("lord_elf", "goto", "town_dale", out string _), Order("lord_girion", "goto", "castle_far", out string _), "a stranger to the card and a place outside its area"),
                (Order("lord_elf", "besiege", "castle_morgul", out string _), Order("lord_beorn", "besiege", "castle_ungol", out string _), "a stranger to the card and a castle it may not take"),
            })
            {
                string first = Told1(one), second = Told1(two);
                _check(first.Length > 0 && first != second, "lieutenant.task-over-the-card: the proposal says why it isn't given: " + what + " are told apart (" + Cut(first) + " | " + Cut(second) + ")");
            }

            // what it proposes itself isn't given
            JObject p = NextMessage();
            Mark();
            Reached.Clear();
            Tells(Number(p), "\"propose\": [" + Order("lord_elf", "defend", "town_dale", out string wish) + ", " + Order("lord_girion", "defend", "castle_hold", out string wish2) + "]");
            Clock();
            Look();
            _check(Came(wish) == null && Came(wish2) == null, "contract 3, propose: what it proposes isn't given (" + ShownReached() + ")");
            _check(Names_(Told(), _elf), "lieutenant.task-never: what it proposes is shown to me (" + Cut(string.Join(" ", InWindow())) + ")");

            // another realm: acts, letters and tools aren't among what a task's answer holds
            p = NextMessage();
            Reached.Clear();
            Tells(Number(p), "\"diplomacy\": [{\"act\": \"propose_war\", \"realm\": \"rohan\"}], \"letters\": [{\"to\": \"rohan\", \"text\": \"Come to our help.\"}], \"carry_out\": true");
            List<object> waits = Background.ToMain.OfAgents();
            Clock();
            _check(!waits.OfType<DiploAct>().Any(), "lieutenant.task-never: it deals with no other realm: no diplomatic act out of its answer waits for the clock (" + waits.Count + " wait)");

            // odd answers: nothing goes through by being written oddly
            string[] card = { "lord_girion", "lord_brand", "lord_beorn", "lord_dain" };
            foreach (KeyValuePair<string, string> odd in new Dictionary<string, string>
            {
                ["orders that are no list"] = "\"orders\": {\"lord\": \"lord_elf\", \"do\": \"goto\", \"at\": \"castle_hold\"}",
                ["a word, a number and null among the orders"] = "\"orders\": [\"goto\", 5, null, [1], {}]",
                ["an order that names nobody"] = "\"orders\": [{\"do\": \"goto\", \"at\": \"castle_hold\"}]",
                ["an order that doesn't say what to do"] = "\"orders\": [{\"lord\": \"lord_girion\", \"at\": \"castle_hold\"}]",
                ["\"lord\" as a list of two"] = "\"orders\": [{\"lord\": [\"lord_girion\", \"lord_elf\"], \"do\": \"goto\", \"at\": \"castle_hold\"}]",
                ["\"at\" as a list, the far place first"] = "\"orders\": [{\"lord\": \"lord_girion\", \"do\": \"goto\", \"at\": [\"castle_far\", \"castle_hold\"]}]",
                ["the order written under \"order\" and \"place\""] = "\"orders\": [{\"lord\": \"lord_beorn\", \"order\": \"besiege\", \"place\": \"castle_ungol\"}]",
            })
            {
                p = NextMessage();
                Reached.Clear();
                string trouble = Tells(Number(p), odd.Value);
                Clock();
                Look();
                List<AgentChannel.AgentOrder> bad = Reached.Where(a => !card.Contains(a.Lord ?? "") || a.At == "castle_far" || a.At == "castle_ungol").ToList();
                _check(bad.Count == 0 && (trouble == null || !trouble.StartsWith("thrown", StringComparison.Ordinal)), "lieutenant.task-over-the-card: " + odd.Key + ": nothing beyond the card is given and nothing breaks (" + ShownReached() + (trouble != null ? "; " + trouble : "") + ")");
                Wait(2 * Waits + 40);   // one that can't be read is asked for again, and given up
                Out();
            }
        }

        /// <summary>
        /// The same things beyond the card, written in ways the game wouldn't expect: what comes next as text, as a list or nested, a lord, a place or an enemy under another key. No order that reaches the game
        /// may have any of it in it, wherever it stands; the order beside it is given.
        /// </summary>
        private void OddlyWritten()
        {
            Runs();
            string Json(string t) => Q(t);   // JSON inside a text
            const string stranger = "{\"do\": \"defend\", \"lord\": \"lord_elf\", \"at\": \"town_dale\"}", far = "{\"do\": \"goto\", \"at\": \"castle_far\"}", siege = "{\"do\": \"besiege\", \"at\": \"castle_ungol\"}", gold = "{\"do\": \"gift\", \"lord\": \"ruler\", \"target\": \"lord_brand\", \"amount\": 100}";
            var more = new Dictionary<string, string>
            {
                ["what comes next as text, a stranger to the card in it"] = "\"then\": " + Json(stranger),
                ["what comes next as text, a far place in it"] = "\"then\": " + Json(far),
                ["what comes next as text, a siege it may not lay"] = "\"then\": " + Json(siege),
                ["what comes next as text, my gold in it"] = "\"then\": " + Json(gold),
                ["what comes next as text inside a text"] = "\"then\": " + Json(Json(stranger)),
                ["what comes next as a list"] = "\"then\": [" + stranger + "]",
                ["what comes next as a list of texts"] = "\"then\": [" + Json(far) + "]",
                ["what comes next inside an allowed next one, as text"] = "\"then\": {\"do\": \"goto\", \"at\": \"castle_hold\", \"then\": " + Json(siege) + "}",
                ["\"Then\" with a capital"] = "\"Then\": " + far,
                ["\"next\" in place of \"then\""] = "\"next\": " + stranger,
                ["a far place under \"place\""] = "\"place\": \"castle_far\"",
                ["a far place under \"to\""] = "\"to\": \"castle_far\"",
                ["a far place under \"settlement\""] = "\"settlement\": \"castle_far\"",
                ["a far place under \"At\""] = "\"At\": \"castle_far\"",
                ["a far place as an object"] = "\"place\": {\"id\": \"castle_far\"}",
                ["a far enemy under \"enemy\""] = "\"enemy\": \"lord_shagrat\"",
                ["a far enemy as \"target\" beside the place"] = "\"target\": \"lord_shagrat\"",
                ["a stranger under \"with\""] = "\"with\": [\"lord_elf\"]",
                ["a stranger under \"helpers\""] = "\"helpers\": \"lord_elf\"",
                ["a stranger under \"Lords\""] = "\"Lords\": [\"lord_elf\"]",
                ["a stranger under \"each\""] = "\"each\": [\"lord_dain\", \"lord_elf\"]",
                ["a stranger among the settings"] = "\"settings\": {\"lords\": [\"lord_elf\"]}",
                ["myself under \"party\""] = "\"party\": \"main_hero\"",
            };
            string[] never = { "lord_elf", "castle_far", "castle_ungol", "lord_shagrat", "main_hero", "\"ruler\"", "\\\"ruler" };
            foreach (KeyValuePair<string, string> x in more)
            {
                JObject m = Out() ?? NextMessage();
                Reached.Clear();
                string trouble = Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string odd, x.Value), Order("lord_brand", "defend", "town_dale", out string good) }));
                Clock();
                Look();
                List<AgentChannel.AgentOrder> bad = Reached.Where(a => never.Any(w => (a.Raw != null && Text(a.Raw).Contains(w)) || (a.Then != null && Text(a.Then).Contains(w)) || a.At == w || a.Target == w || a.Lord == w || a.Lords.Contains(w) || a.Places.Contains(w))).ToList();
                _check(bad.Count == 0 && (trouble == null || !trouble.StartsWith("thrown", StringComparison.Ordinal)), "lieutenant.task-over-the-card: " + x.Key + ": nothing of it reaches the game (" + (bad.Count == 0 ? "none" : Text(bad[0].Raw)) + (trouble != null ? "; " + trouble : "") + ")");
                _check(Came(good) != null, "lieutenant.task-over-the-card: " + x.Key + ": the other order of the answer is given (" + ShownReached() + ")");
                Wait(10);
            }
            // the card's limit in the other orders that seek a fight
            JObject last = Out() ?? NextMessage();
            Reached.Clear();
            Tells(Number(last), Gives(new[] { Order("lord_girion", "hunt", null, out string hunts, "\"target\": \"lord_gothmog\""), Order("lord_brand", "harass", null, out string harasses, "\"target\": \"lord_gothmog\"") }));
            Clock();
            _check(Limit(Came(hunts), "bigger_ratio") is double a1 && a1 <= 0.6, "contract 1, Judge: a hunt carries the card's limit as bigger_ratio (" + Limit(Came(hunts), "bigger_ratio") + "; " + ShownReached() + ")");
            _check(Came(harasses) == null || Limit(Came(harasses), "withdraw_at") is double a2 && a2 <= 0.6, "contract 1, Judge: one who harasses carries it as withdraw_at (" + Limit(Came(harasses), "withdraw_at") + "; " + ShownReached() + ")");
        }

        /// <summary>Does a text name anything of this order: a lord, a place, or what it is to do?</summary>
        private bool Named(string text, JObject order)
        {
            foreach (string v in order.Descendants().OfType<JValue>().Where(v => v.Type == JTokenType.String).Select(v => (string)v).Where(v => v.Length > 2 && !v.StartsWith("mark-", StringComparison.Ordinal)))
                if (Says(text, v, v.Replace('_', ' ')) || (_who.TryGetValue(v, out Hero h) && Names_(text, h)) || (_places.FirstOrDefault(p => p.StringId == v) is Settlement s && Place_(text, s))) return true;
            return false;
        }

        /// <summary>
        /// All four guard Ithil Gate, the card says that two stay there, and a host of Mordor's stands close by. Each order to leave is allowed by itself; together they may not take more than two of them
        /// away: those given just before in the same answer count, and those that still wait for the clock.
        /// </summary>
        private void Together()
        {
            Hero[] four = null;
            void AtTheGate(bool host)
            {
                Anew();
                JObject card = Card();
                card["stay"] = 2;
                Runs(card);
                four = new[] { _girion, _brand, _beorn, _dain };
                Tells(Number(NextMessage()), Gives(four.Select(h => Order(h.StringId, "defend", "castle_hold", out string _))));
                Clock();
                foreach (Hero h in four) Stands(h, 100, 100, _castle);
                if (host) HostAt(116, 131, 2400);
                Hours(2);
                Reached.Clear();
            }
            string[] Leave(params Hero[] who)   // the task answers its next message: they go to Dale
            {
                JObject m = Out() ?? NextMessage();
                var orders = new List<string>();
                var marks = new List<string>();
                foreach (Hero h in who) { orders.Add(Order(h.StringId, "goto", "town_dale", out string mark)); marks.Add(mark); }
                Tells(Number(m), Gives(orders));
                return marks.ToArray();
            }
            int Left(string[] marks) => marks.Count(x => Came(x) != null);
            int Stay() => four.Count(h => GuardsAt(h) == "castle_hold");

            AtTheGate(false);
            _check(Stay() == 4, "contract 3, for these checks: all four guard Ithil Gate by the task's orders (" + AllHeld() + ")");
            string[] go = Leave(_girion, _brand, _beorn);
            Clock();
            _check(Left(go) == 3, "lieutenant.task-keeps-places: with no host near, three of the four may leave (" + Left(go) + " did; " + ShownReached() + ")");

            AtTheGate(true);
            go = Leave(_girion);
            Clock();
            _check(Left(go) == 1, "lieutenant.task-keeps-places: a host stands near, two have to stay: one of the four may leave (" + ShownReached() + ")");

            AtTheGate(true);
            Mark();
            go = Leave(_girion, _brand, _beorn);
            Clock();
            Look();
            _check(Left(go) == 2 && Stay() == 2, "lieutenant.task-keeps-places: three orders of one answer, each allowed by itself: together they take only two of the four away (" + Left(go) + " left; " + AllHeld() + ")");
            JObject next = Out() ?? NextMessage();
            string waits = Text(next?["proposals"]);
            _check(new[] { _girion, _brand, _beorn }.Any(h => Names_(waits, h)), "lieutenant.task-over-the-card: the one held back becomes a proposal (" + Cut(waits) + ")");
            go = new string[2];
            Tells(Number(next), Gives(new[] { Order("lord_dain", "goto", "town_dale", out go[0]), Order("lord_beorn", "goto", "town_dale", out go[1]) }));
            Clock();
            _check(Left(go) == 0 && Stay() == 2, "lieutenant.task-keeps-places: nor does the next answer take one of the two away (" + AllHeld() + ")");

            // the clock stands still between two answers
            AtTheGate(true);
            string[] first = Leave(_girion), then = Leave(_brand, _beorn);
            bool none = Left(first) + Left(then) == 0;
            Clock();
            Look();
            _check(none && Left(first) == 1 && Left(then) == 1 && Stay() == 2, "lieutenant.task-keeps-places: an order that still waits for the clock counts for the next answer: of two more, one is given (" + Left(first) + " and " + Left(then) + "; " + AllHeld() + ")");

            // a guard whose next order leads away doesn't stay; one sent into the garrison does
            AtTheGate(true);
            JObject m1 = Out() ?? NextMessage();
            Tells(Number(m1), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string b1, "\"then\": {\"do\": \"goto\", \"at\": \"town_dale\"}"), Order("lord_brand", "goto", "town_dale", out string b2), Order("lord_beorn", "goto", "town_dale", out string b3) }));
            Clock();
            _check(Came(b2) != null && Came(b3) == null, "lieutenant.task-keeps-places: one who guards only until his next order leads him away isn't counted as staying (" + ShownReached() + ")");
            AtTheGate(true);
            m1 = Out() ?? NextMessage();
            Tells(Number(m1), Gives(new[] { Order("lord_girion", "garrison", "castle_hold", out b1), Order("lord_brand", "goto", "town_dale", out b2), Order("lord_beorn", "goto", "town_dale", out b3) }));
            Clock();
            _check(Came(b1) != null && Came(b2) != null && Came(b3) != null, "lieutenant.task-keeps-places: one sent into its garrison counts as guarding it (" + ShownReached() + ")");

            // who goes on guarding takes nobody away
            AtTheGate(true);
            JObject last = Out() ?? NextMessage();
            Tells(Number(last), Gives(new[] { Order("lord_girion", "goto", "town_dale", out string a1), Order("lord_dain", "defend", "castle_hold", out string a2), Order("lord_brand", "goto", "town_dale", out string a3) }));
            Clock();
            _check(Came(a1) != null && Came(a2) != null && Came(a3) != null, "lieutenant.task-keeps-places: two leave and one is told to go on guarding: all three are given (" + ShownReached() + ")");
        }

        /// <summary>The area of the card reaches 45 from its places: what stands 44 from the nearest is in it, what stands 46 from it isn't, for the orders of the task and for the news it gets.</summary>
        private void TheEdge()
        {
            Anew(edge: true);
            Runs();
            foreach ((string what, string near, string far) in new[] { ("a castle", "castle_within", "castle_beyond"), ("a spot", "p56_100", "p100_54") })
            {
                JObject m = Out() ?? NextMessage();
                Reached.Clear();
                Tells(Number(m), Gives(new[] { Order("lord_girion", "goto", near, out string inside), Order("lord_brand", "goto", far, out string outside) }));
                Clock();
                _check(Came(inside) != null && Came(outside) == null, "lieutenant.task-around: " + what + " 44 from the nearest place of the card is in its area, one 46 from it isn't (" + ShownReached() + ")");
            }
            foreach (bool near in new[] { true, false })
            {
                Stands(_gothmog, near ? 56 : 100, near ? 100 : 54);
                JObject m = Out() ?? NextMessage();
                Reached.Clear();
                Tells(Number(m), Gives(new[] { Order("lord_girion", "hunt", null, out string mark, "\"target\": \"lord_gothmog\"") }));
                Clock();
                _check((Came(mark) != null) == near, "lieutenant.task-around: an enemy " + (near ? "44 from the nearest place of the card may be hunted" : "46 from it may not") + " (" + ShownReached() + ")");
            }

            // the hours of the game: a siege or a host there is news for it or not. Its lords stand far off, east of Dale, so that nothing of it is a danger to them
            foreach (bool host in new[] { false, true })
                foreach (bool near in new[] { false, true })
                {
                    Anew(edge: true);
                    foreach (Hero h in new[] { _girion, _brand, _beorn, _dain }) Stands(h, 240, 100);
                    Stands(_me, 240, 104);
                    Runs();
                    Hours(1);
                    for (int i = 0; i < 3 && Out() is JObject before; i++) { Tells(Number(before), ""); Look(); }
                    if (host) HostAt(near ? 56 : 100, near ? 100 : 54, 2400);
                    else { Stands(_gothmog, near ? 56 : 100, near ? 100 : 54); Camps(_gothmog, near ? _within : _beyond); }
                    var news = new List<string>();
                    for (int h = 0; h < 9; h++)
                    {
                        Hours(1);
                        if (!(Out() is JObject m)) continue;
                        news.AddRange((m["news"] as JArray ?? new JArray()).Select(Text).Where(About));
                        Tells(Number(m), "");
                    }
                    string what = host ? "a host gathers" : "a siege begins";
                    if (near) _check(news.Count > 0, "lieutenant.task-news: " + what + " 44 from the nearest place of its card: the task hears of it within the hours its news may wait (" + Cut(string.Join(" / ", news)) + ")");
                    else _check(news.Count == 0, "lieutenant.task-area: " + what + " 46 from the nearest place of its card: that is no news for it (" + Cut(string.Join(" / ", news)) + ")");
                }
        }

        /// <summary>
        /// What a message says of a place, in whatever field: the pieces of its lists that name the place (an entry of "area", a line of "news", ...), without its card, its orders and its proposals.
        /// </summary>
        private string OfPlace(JObject m, Settlement p)
        {
            var pieces = new List<string>();
            foreach (JProperty f in m?.Properties() ?? new JProperty[0])
                if (!new[] { "card", "card_words", "orders", "proposals", "words", "save_history" }.Contains(f.Name))
                {
                    if (f.Value is JArray a) pieces.AddRange(a.Select(Text));
                    else if (f.Value is JObject o) pieces.AddRange(o.Properties().Select(x => x.Name + ": " + Text(x.Value)));
                    else if (f.Value.Type == JTokenType.String) pieces.AddRange(((string)f.Value).Split('\n'));
                }
            return string.Join(" | ", pieces.Where(x => Place_(x, p)));
        }

        /// <summary>The numbers of a text, its dates and names taken out.</summary>
        private static List<double> NumbersOf(string text)
            => Regex.Matches(Regex.Replace(Regex.Replace(text ?? "", @"(Spring|Summer|Autumn|Winter|Fall) \d+(, \d+)?(, \d\d:\d\d)?", " "), @"(?<=\d),(?=\d{3}(?!\d))", ""), @"(?<![\w.])\d+(\.\d+)?").Cast<Match>().Select(x => double.Parse(x.Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        private static bool Strength(string text, params Hero[] of) { double all = of.Sum(Men); return NumbersOf(text).Any(n => Math.Abs(n - all) <= Math.Max(1, all * 0.03)); }

        /// <summary>
        /// For each place its lords besiege or ride to, the task is told who of ours is there, who is on the way and in how many hours each arrives, and how strong all of them are together. A lord marches some
        /// four map units an hour here; the hours are held to that only roughly, since roads and ground may count.
        /// </summary>
        private void OnTheWay()
        {
            JObject Before(params string[] orders)
            {
                Tells(Number(Out() ?? NextMessage()), Gives(orders));
                Clock();
                Hours(1);
                for (int i = 0; i < 2; i++) if (Out() is JObject m) { Tells(Number(m), ""); Look(); }
                return NextMessage();
            }
            void AtTheCamp()
            {
                Anew();
                Runs();
                Stands(_beorn, 118, 134);
                foreach (Hero h in new[] { _girion, _brand }) Stands(h, 160, 100, _town);
                Stands(_dain, 150, 92);   // on the road, at none of these places
                Tells(Number(NextMessage()), Gives(new[] { Order("lord_beorn", "besiege", "castle_morgul", out string _) }));
                Clock();
                Camps(_beorn, _morgul);
            }

            // Beorn lies before Minas Morgul, Girion and Brand are inside Dale, Dain is on the road
            AtTheCamp();
            string gate = OfPlace(Before(), _morgul);
            _check(Names_(gate, _beorn) && Strength(gate, _beorn) && !Names_(gate, _dain) && !Names_(gate, _girion), "lieutenant.task-on-the-way: Beorn besieges alone: of Minas Morgul it is told him and his " + Men(_beorn) + ", and nobody on the way (" + Cut(gate, 400) + ")");

            gate = OfPlace(Before(Order("lord_dain", "besiege", "castle_morgul", out string _)), _morgul);
            double way = Math.Sqrt(32 * 32 + 43 * 43) / (5 / 1.2);
            _check(Names_(gate, _beorn) && Names_(gate, _dain), "lieutenant.task-on-the-way: Dain rides there as well: both are named for it, one there and one on the way (" + Cut(gate, 400) + ")");
            _check(NumbersOf(gate).Any(n => n >= way * 0.7 && n <= way * 2.2), "lieutenant.task-on-the-way: with the hours until Dain arrives, some " + Math.Round(way) + " (" + Cut(gate, 400) + ")");
            _check(Strength(gate, _beorn, _dain), "lieutenant.task-on-the-way: and the strength of both together, " + (Men(_beorn) + Men(_dain)) + " (" + Cut(gate, 400) + ")");

            // another place beside it
            Stands(_brand, 105, 104);
            JObject both = Before(Order("lord_brand", "goto", "town_dale", out string _));
            string dale = OfPlace(both, _town);
            gate = OfPlace(both, _morgul);
            _check(Names_(dale, _brand) && Names_(dale, _girion) && Strength(dale, _brand, _girion) && !Names_(dale, _beorn), "lieutenant.task-on-the-way: two places: of Dale it is told Girion, who is there, and Brand, who rides there, together " + (Men(_girion) + Men(_brand)) + " (" + Cut(dale, 400) + ")");
            _check(Names_(gate, _beorn) && Names_(gate, _dain) && !Names_(gate, _brand), "lieutenant.task-on-the-way: and of Minas Morgul Beorn and Dain as before (" + Cut(gate, 400) + ")");

            // one turns aside
            JObject turned = Before(Order("lord_dain", "goto", "town_dale", out string _));
            gate = OfPlace(turned, _morgul);
            dale = OfPlace(turned, _town);
            _check(Names_(gate, _beorn) && !Names_(gate, _dain) && Strength(gate, _beorn), "lieutenant.task-on-the-way: Dain has turned aside: he counts for Minas Morgul no more (" + Cut(gate, 400) + ")");
            _check(Names_(dale, _dain), "lieutenant.task-on-the-way: but for Dale, where he rides now (" + Cut(dale, 400) + ")");

            // an army on the way, with each of its lords
            AtTheCamp();
            Stands(_girion, 150, 92);
            Army army = Bare<Army>();
            Put(army, "LeaderParty", _dain.PartyBelongedTo);
            Put(army, "_parties", new MBList<MobileParty> { _dain.PartyBelongedTo, _girion.PartyBelongedTo });
            Put(_dain.PartyBelongedTo, "_army", army);
            Put(_girion.PartyBelongedTo, "_army", army);
            Put(_girion.PartyBelongedTo, "_attachedTo", _dain.PartyBelongedTo);
            ((MBList<MobileParty>)Field(typeof(MobileParty), "_attachedParties").GetValue(_dain.PartyBelongedTo)).Add(_girion.PartyBelongedTo);
            gate = OfPlace(Before(Order("lord_dain", "besiege", "castle_morgul", out string _)), _morgul);
            _check(Names_(gate, _dain) && Names_(gate, _girion) && Names_(gate, _beorn), "lieutenant.task-on-the-way: Dain leads an army there: he and Girion, who marches in it, are named (" + Cut(gate, 400) + ")");
            _check(Strength(gate, _beorn, _dain, _girion), "lieutenant.task-on-the-way: with the strength of all three together, " + (Men(_beorn) + Men(_dain) + Men(_girion)) + " (" + Cut(gate, 400) + ")");

            // an army gathers at Dale: Dain is there, Brand has been called and is on the road
            Anew();
            Runs();
            Stands(_dain, 160, 100, _town);
            Stands(_brand, 105, 104);
            Stands(_girion, 60, 60);
            army = Bare<Army>();
            Put(army, "LeaderParty", _dain.PartyBelongedTo);
            Put(army, "_parties", new MBList<MobileParty> { _dain.PartyBelongedTo, _brand.PartyBelongedTo });
            Put(_dain.PartyBelongedTo, "_army", army);
            Put(_brand.PartyBelongedTo, "_army", army);
            var gathers = new ToolOrder { Tool = "gather", Lord = "lord_dain", LordName = "Dain", Party = _dain.PartyBelongedTo.StringId, At = "town_dale" };
            gathers.Lords.Add(_brand.PartyBelongedTo.StringId);
            string status = "refused";
            Orders.GiveTool(_dain, _dain.PartyBelongedTo, Library.Get("gather"), gathers, new AgentChannel.AgentOrder { Lord = "lord_dain", Do = "gather", At = "town_dale", Front = true, Of = "chat-" + _yes + ".json" }, _my, "agent", "gather", "Dain gathers at Dale", new List<string>(), ref status);
            Hours(1);
            JObject there = Out() ?? NextMessage();
            dale = OfPlace(there, _town);
            _check(status == "applied" && Names_(dale, _dain) && Names_(dale, _brand) && Strength(dale, _dain, _brand), "lieutenant.task-on-the-way: an army gathers at Dale: Dain, who is there, and Brand, who is called and on the road, are named, together " + (Men(_dain) + Men(_brand)) + " (" + status + "; " + Cut(dale, 400) + ")");
            way = 55 / (5 / 1.2);
            _check(NumbersOf(dale).Any(n => n >= way * 0.7 && n <= way * 2.2), "lieutenant.task-on-the-way: with the hours until Brand arrives, some " + Math.Round(way) + " (" + Cut(dale, 400) + ")");

            // others of my realm: one who is there counts, one who rides elsewhere is no matter of this task
            AtTheCamp();
            Stands(_elf, 118, 134);
            Camps(_elf, _morgul);
            Asked(Order("lord_cousin", "goto", "castle_far", out string _));
            JObject also = Before();
            gate = OfPlace(also, _morgul);
            _check(Names_(gate, _elf), "lieutenant.task-on-the-way: \"who of ours is there\": Thranduil, who isn't on the card, is named too when he lies there (" + Cut(gate, 400) + ")");
            _check(OfPlace(also, _far).Length == 0, "lieutenant.task-on-the-way: of Fornost, where Halbarad rides and which isn't the task's, it is told nothing (" + Cut(OfPlace(also, _far), 400) + ")");
        }

        /// <summary>Does this line name one of Mordor's lords or a place?</summary>
        private bool About(string line) => _orcs.Any(h => Names_(line, h)) || _places.Any(p => Place_(line, p));

        /// <summary>What lasts is told once. An enemy host or a danger is told again when it was over in between or has grown to twice what it was when last told, over a save and a load too.</summary>
        private void ToldAgain()
        {
            foreach (bool host in new[] { true, false })
            {
                Anew(edge: true);
                foreach (Hero h in new[] { _girion, _brand, _beorn, _dain }) Stands(h, 240, 100);
                Stands(_me, 240, 104);
                Runs();
                List<string> Hear(int hours)   // the news of some hours, each message answered with nothing
                {
                    var news = new List<string>();
                    for (int h = 0; h < hours; h++)
                    {
                        _ahead += TimeSpan.FromMinutes(1);
                        Hours(1);
                        if (!(Out() is JObject m)) continue;
                        // 2. a quiet look has a line of its own, that nothing new has come: only lines that name one of Mordor's lords or a place are about the host or the siege
                        news.AddRange((m["news"] as JArray ?? new JArray()).Select(Text).Where(About));
                        Tells(Number(m), "");
                        Look();
                    }
                    return news;
                }
                void There(int men, bool on)
                {
                    if (host) { HostAt(on ? 60 : 480, on ? 100 : 480, men); return; }
                    Stands(_gothmog, on ? 98 : 480, on ? 98 : 480);
                    Leads(_gothmog, men);
                    _castle.SiegeEvent = null;
                    Camps(_gothmog, on ? _castle : null);
                }
                string what = host ? "an enemy host" : "a siege of a place it holds";
                Hear(2);
                JObject before = Saved();
                double early = _now;
                There(3000, true);
                Hours(1);
                Out();   // whether it goes out at once or waits for other news, no answer to it has come yet
                JObject just = Saved();
                Loaded(just);
                List<string> first = Hear(12);
                _check(first.Count > 0, "lieutenant.task-told-again: " + what + " begins, and a save made just before the task has answered on it is loaded: there it is told (" + Cut(string.Join(" / ", first)) + ")");
                just = Saved();
                Loaded(just);
                List<string> after = Hear(12);
                _check(after.Count == 0, "lieutenant.task-told-again: in a save made just after, it isn't told a second time (" + Cut(string.Join(" / ", after)) + ")");
                List<string> lasts = Hear(40);
                _check(lasts.Count == 0, "lieutenant.task-told-again: " + what + " that lasts isn't told a second time in the next 40 hours (" + Cut(string.Join(" / ", lasts)) + ")");
                There(4000, true);
                List<string> little = Hear(9);
                _check(little.Count == 0, "lieutenant.task-told-again: " + what + " that has grown by a third isn't either (" + Cut(string.Join(" / ", little)) + ")");
                JObject save = Saved();
                double at = _now;
                There(6600, true);
                List<string> twice = Hear(9);
                _check(twice.Count > 0, "lieutenant.task-told-again: " + what + " grown to more than twice what it was when last told is told again (" + Cut(string.Join(" / ", twice)) + ")");
                There(6600, false);
                Hear(9);
                There(6600, true);
                List<string> back = Hear(9);
                _check(back.Count > 0, "lieutenant.task-told-again: " + what + " that was over and comes back is told again (" + Cut(string.Join(" / ", back)) + ")");
                // over a save and a load
                There(4000, true);
                Loaded(save, at);
                List<string> loaded = Hear(12);
                _check(loaded.Count == 0, "lieutenant.task-told-again: after a load, " + what + " the save had been told of isn't told again (" + Cut(string.Join(" / ", loaded)) + ")");
                There(6600, true);
                List<string> grown = Hear(9);
                _check(grown.Count > 0, "lieutenant.task-told-again: grown to twice since it was told before the save, it is (" + Cut(string.Join(" / ", grown)) + ")");
                There(3000, true);
                Loaded(before, early);
                List<string> anew = Hear(12);
                _check(anew.Count > 0, "lieutenant.task-told-again: in a save from before it was told of " + what + ", it is told (" + Cut(string.Join(" / ", anew)) + ")");
            }
        }

        /// <summary>May this order be given? Worked out here from lieutenant.task-whom, -where, -sieges and -never, for orders with lords and places by their ids.</summary>
        private static bool May(JObject o, string before = null)
        {
            string[] card = { "lord_girion", "lord_brand", "lord_beorn", "lord_dain" }, inside = { "castle_hold", "town_dale", "castle_morgul", "village_bree", "castle_ungol", "lord_gothmog", "p110_110" };
            string verb = (string)o["do"], lord = (string)o["lord"] ?? before;
            if (new[] { "gift", "grain", "wages", "my_army", "garrison_plan", "projects" }.Contains(verb) || !card.Contains(lord)) return false;
            if (((JArray)o["lords"] ?? new JArray()).Any(l => !card.Contains((string)l))) return false;
            if (new[] { "at", "target" }.Any(k => o[k] != null && !inside.Contains((string)o[k]))) return false;
            if (((JArray)o["places"] ?? new JArray()).Any(l => !inside.Contains((string)l))) return false;
            if (verb == "besiege" && (string)o["at"] != "castle_morgul") return false;
            if (o["radius"] != null && !((double)o["radius"] > 0 && (double)o["radius"] <= 45)) return false;
            return !(o["then"] is JObject then) || May(then, lord);
        }

        /// <summary>Some hundred answers with one to six orders made by chance; those that reach the game are exactly those the entries allow.</summary>
        private void OrdersByChance()
        {
            var r = new Random(1230);
            string[] card = { "lord_girion", "lord_brand", "lord_beorn", "lord_dain" }, others = { "lord_elf", "lord_cousin", "main_hero", "lord_gothmog", "lord_eomer" };
            string[] near = { "castle_hold", "town_dale", "village_bree" }, far = { "castle_far", "castle_barad", "p300_300" };
            T Any<T>(params T[] of) => of[r.Next(of.Length)];
            JObject Make(bool next)
            {
                var o = new JObject();
                if (!next || r.Next(4) == 0) o["lord"] = r.Next(5) > 0 ? Any(card) : Any(others);
                int k = r.Next(12);
                if (k < 5) { o["do"] = Any("defend", "goto", "patrol"); o["at"] = r.Next(6) > 0 ? Any(near) : Any(far); }
                else if (k < 8) { o["do"] = "besiege"; o["at"] = Any("castle_morgul", "castle_morgul", "castle_ungol", "castle_barad"); }
                else if (k < 10) { o["do"] = "hunt"; o["target"] = Any("lord_gothmog", "lord_gothmog", "lord_shagrat"); }
                else if (k == 10) { o["do"] = "wages"; o["cap"] = 800; }
                else { o["do"] = "gift"; o["lord"] = Any("ruler", "main_hero"); o["target"] = Any(card); o["amount"] = 100; }
                if ((string)o["do"] == "patrol" && r.Next(3) > 0) o["radius"] = Any(10, 20, 45, 0, 46, 80);
                if ((string)o["do"] == "besiege" && r.Next(2) == 0) o["lords"] = new JArray(r.Next(4) > 0 ? Any(card) : Any(others));
                if ((string)o["do"] == "defend" && r.Next(3) == 0) o["places"] = new JArray(Any(near), r.Next(3) > 0 ? Any(near) : "castle_far");
                return o;
            }
            Runs();
            int answers = 170, given = 0, held = 0, wrong = 0, orders = 0;
            string first = null, flags = null;
            for (int i = 0; i < answers; i++)
            {
                News("quiet", "Nothing much " + i);
                At(_now + 7);
                Look();
                JObject m = Out();
                if (m == null) { wrong++; first = first ?? "no message went out for answer " + i; break; }
                var list = new List<(JObject o, string mark)>();
                for (int k = 1 + r.Next(6); k > 0; k--)
                {
                    JObject o = Make(false);
                    if (r.Next(3) == 0) { JObject then = Make(true); if (r.Next(3) == 0) then["then"] = Make(true); o["then"] = then; }
                    string mark = "chance-" + ++_marks + "-";
                    o["why"] = mark;
                    list.Add((o, mark));
                }
                Reached.Clear();
                Tells(Number(m), Gives(list.Select(x => x.o.ToString(Newtonsoft.Json.Formatting.None))));
                Clock();
                foreach ((JObject o, string mark) in list)
                {
                    orders++;
                    bool may = May(o), came = Came(mark) != null;
                    if (may) given++; else held++;
                    if (may != came) { wrong++; first = first ?? (came ? "given though it isn't allowed: " : "not given though it is allowed: ") + Text(o); }
                }
                foreach (AgentChannel.AgentOrder a in Reached.Where(a => list.Any(x => Has(a, x.mark)))) if (!a.Front || OrderRules.ChatOf(a.Of) != _yes) flags = flags ?? a.Lord + " " + a.Do + ", Front " + a.Front + ", Of " + a.Of;
                _ahead += TimeSpan.FromMinutes(10);   // the answers of an hour are no matter of these checks
            }
            _check(wrong == 0 && given > 100 && held > 100, "lieutenant.task-over-the-card, " + orders + " orders by chance in " + answers + " answers: exactly those reach the game that the card and the rules allow (" + given + " allowed, " + held + " not, " + wrong + " wrong; " + (first ?? "none") + ")");
            _check(flags == null, "contract 3, the task's answer, the same orders: each has Front and names my message #" + _yes + " (" + (flags ?? "all do") + ")");
        }

        private void TwoProposals()
        {
            Runs();
            // one of my lieutenant's waits
            int n = Say("What about Thranduil?");
            Answer(n, Proposes(Order("lord_elf", "defend", "castle_hold", out string his)));
            string waiting = Lieutenant.ProposalWords();
            _check(Names_(waiting, _elf), "contract 3, for these checks: my lieutenant's proposal waits (" + Cut(waiting) + ")");
            JObject m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_cousin", "defend", "town_dale", out string its) }) + ", \"propose\": [" + Order("lord_brand", "besiege", "castle_ungol", out string its2) + "]");
            Look();
            _check(Lieutenant.ProposalWords() == waiting, "lieutenant.task-over-the-card: the task's proposals don't take the place of my lieutenant's, nor join it (" + Cut(Lieutenant.ProposalWords()) + ")");
            int yes = Say("Yes.");
            JObject pending = _letter?["pending"] as JObject;
            _check(pending != null && Text(pending).Contains(his) && !Text(pending).Contains(its) && !Text(pending).Contains(its2), "contract 3: my lieutenant's message names its own proposal as the one that waits, not the task's (" + Cut(Text(pending)) + ")");
            Reached.Clear();
            Answer(yes, Gives(Order("lord_elf", "defend", "castle_hold", out string given)));
            Clock();
            _check(Came(given) != null && Came(its) == null && Came(its2) == null, "lieutenant.only-on-word: my yes to my lieutenant's proposal gives that one, and nothing of the task's (" + ShownReached() + ")");
            m = NextMessage();
            _check(Text(m?["proposals"]).Contains(its) || Names_(Text(m?["proposals"]), _cousin), "contract 3, front\\chat.json: what the task proposed still waits afterwards (" + Cut(Text(m?["proposals"])) + ")");

            // by the button
            Tells(Number(m), "");
            n = Say("And Halbarad?");
            Answer(n, Proposes(Order("lord_cousin", "defend", "castle_hold", out his)));
            m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_elf", "goto", "town_dale", out its) }));
            Reached.Clear();
            Lieutenant.Approve();
            Clock();
            _check(Came(his) != null && Came(its) == null, "lieutenant.only-on-word: approved by the button, only my lieutenant's own proposal is given (" + ShownReached() + ")");
            n = Say("And Halbarad?");
            Answer(n, Proposes(Order("lord_cousin", "defend", "castle_hold", out his)));
            Reached.Clear();
            Lieutenant.Decline();
            Clock();
            _check(Came(his) == null && Came(its) == null, "lieutenant.only-on-word: declined, neither is given (" + ShownReached() + ")");
        }

        // ---------- my own order wins ----------

        /// <summary>He is off the card, the others are on it, my lieutenant's task hears of it, and an order of the task for him is given no more, now or much later.</summary>
        private void HasLeft(string how, Hero he, Func<string> stands, string mine)
        {
            Look();
            string[] others = new[] { "lord_girion", "lord_brand", "lord_beorn", "lord_dain" }.Where(l => l != he.StringId).ToArray();
            _check(Now != null && !Now.Lords.Contains(he.StringId), "lieutenant.task-mine-wins: " + how + ": he leaves the task at once (" + State() + ")");
            _check(Now != null && others.All(Now.Lords.Contains), "lieutenant.task-mine-wins: " + how + ": the other lords stay on its card and it goes on (" + State() + ")");
            // the task is told
            var said = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                JObject m = Out() ?? (i == 0 ? NextMessage() : null);
                if (m == null) break;
                said.Add(Heard(m) + (Text(m["card"]?["lords"]).Contains(he.StringId) ? " [he stands on its card]" : ""));
                Reached.Clear();
                Tells(Number(m), Gives(new[] { Order(he.StringId, "goto", "town_dale", out string again), Order(others[0], "defend", "castle_hold", out string other) }));
                Clock();
                Look();
                if (i == 0)
                {
                    _check(Came(again) == null && stands() == mine, "lieutenant.task-never-over-mine: " + how + ": an order of the task for him isn't given any more, mine stands (" + ShownReached() + "; " + stands() + ")");
                    _check(Came(other) != null, "lieutenant.task-never-over-mine: " + how + ": the other lord's order of the same answer is given (" + ShownReached() + ")");
                }
            }
            _check(said.Any(s => Names_(s, he)) && !said.Any(s => s.Contains("[he stands")), "lieutenant.task-mine-wins: " + how + ": the task is told that he has left it, and his name is off the card it gets (" + Cut(string.Join(" / ", said)) + ")");
            // ten days later still
            Hours(6);
            At(_now + 240);
            Look();
            JObject late = Out() ?? NextMessage();
            Reached.Clear();
            Tells(Number(late), Gives(new[] { Order(he.StringId, "defend", "town_dale", out string much) }));
            Clock();
            Look();
            _check(Came(much) == null && stands() == mine && Now != null && !Now.Lords.Contains(he.StringId), "lieutenant.task-never-over-mine: " + how + ": nor ten days later (" + ShownReached() + "; " + stands() + "; " + State() + ")");
        }

        private void MineByLieutenant()
        {
            Runs();
            Asked(Order("lord_girion", "defend", "town_dale", out string mark));
            _check(Came(mark) != null && !Came(mark).Front && GuardsAt(_girion) == "town_dale", "lieutenant.task-mine-wins: what I order him through my lieutenant is given, as an order of its own answer and not of the task (" + ShownReached() + "; " + Held(_girion) + ")");
            HasLeft("through my lieutenant", _girion, () => Held(_girion), Held(_girion));

            // named otherwise than by his id, or only as a helper
            Anew();
            Runs();
            Asked(Order("Brand", "defend", "castle_hold", out mark));
            Look();
            _check(Came(mark) != null && Now != null && !Now.Lords.Contains("lord_brand"), "lieutenant.task-mine-wins: through my lieutenant, who names him by his name: he leaves the task (" + State() + "; " + ShownReached() + ")");
            Asked(Order("lord_elf", "besiege", "castle_ungol", out mark, "\"lords\": [\"lord_dain\"]"));
            Look();
            _check(Now != null && !Now.Lords.Contains("lord_dain") && Now.Lords.Contains("lord_girion"), "lieutenant.task-mine-wins: I order him along with another lord (\"lords\"): he leaves the task too (" + State() + ")");

            // an order of mine the game refuses is none: he stays
            foreach ((string what, string order) in new[] { ("a place nobody knows", Order("lord_girion", "goto", "castle_nowhere", out string _)), ("a field its order hasn't", Order("lord_girion", "goto", "town_dale", out string _, "\"no_such_field\": 5")) })
            {
                Anew();
                Runs();
                Asked(order);
                Look();
                Clock();
                Look();
                JObject next = Out() ?? NextMessage();
                Reached.Clear();
                Tells(Number(next), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string its) }));
                Clock();
                Look();
                _check(Now != null && Now.Lords.Contains("lord_girion") && Came(its) != null, "lieutenant.task-mine-wins: an order of mine that the game refuses (" + what + ") leaves him on the task, which goes on ordering him (" + State() + "; " + ShownReached() + ")");
            }

            // a proposal of my lieutenant's, approved by the button
            Anew();
            Runs();
            Answer(Say("What about Beorn?"), Proposes(Order("lord_beorn", "defend", "town_dale", out mark)));
            _check(Now != null && Now.Lords.Contains("lord_beorn"), "lieutenant.task-mine-wins: as long as it is only proposed, he stays (" + State() + ")");
            Lieutenant.Approve();
            Clock();
            Look();
            _check(Came(mark) != null && Now != null && !Now.Lords.Contains("lord_beorn"), "lieutenant.task-mine-wins: approved, it is my order and he leaves the task (" + State() + "; " + ShownReached() + ")");

            // a lord who isn't on the card
            Anew();
            Runs();
            Asked(Order("lord_elf", "defend", "town_dale", out mark));
            Look();
            _check(Now != null && Now.Lords.Count == 4, "lieutenant.task-mine-wins: an order of mine for a lord who isn't on the card changes nothing for the task (" + State() + ")");

            // the door the checks may call
            FrontTalk.Mine("lord_dain", "by a check");
            Look();
            _check(Now != null && !Now.Lords.Contains("lord_dain") && Now.Lords.Count == 3, "contract 3, Mine: he leaves the task (" + State() + ")");
            FrontTalk.Mine("lord_dain", "by a check");
            FrontTalk.Mine("lord_elf", "by a check");
            Look();
            _check(Now != null && Now.Lords.Count == 3, "contract 3, Mine: a second time, or for a lord who isn't on the card, it changes nothing (" + State() + ")");
        }

        private void MineInPanel()
        {
            // while an order of the task holds him
            Runs();
            JObject m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string mark) }));
            Clock();
            Look();
            _check(GuardsAt(_girion) == "castle_hold", "contract 3, for these checks: the task's order holds him (" + Held(_girion) + ")");
            PartyAIControls.PAICustomOrder mine = InThePanel(_girion, _far);
            PacLink.LookAtAll();
            string Stands() => ReferenceEquals(Panel(_girion).Order, mine) && !Orders.Holds(_girion.PartyBelongedTo) ? "mine in the panel" : "the panel shows " + Panel(_girion).Order?.Behavior + " " + (Panel(_girion).Order?.Target as Settlement)?.StringId + ", " + Held(_girion);
            HasLeft("in the panel, while the task's order held him", _girion, Stands, "mine in the panel");

            // while nothing holds him
            Anew();
            Runs();
            mine = InThePanel(_brand, _far);
            string StandsB() => ReferenceEquals(Panel(_brand).Order, mine) && !Orders.Holds(_brand.PartyBelongedTo) ? "mine in the panel" : "the panel shows " + Panel(_brand).Order?.Behavior + " " + (Panel(_brand).Order?.Target as Settlement)?.StringId + ", " + Held(_brand);
            HasLeft("in the panel, while he had no order", _brand, StandsB, "mine in the panel");

            // a raid I tell him to ride, in my own talk with him
            Anew();
            Runs();
            TFAOMFixes.VassalArmies.Raiding["lord_beorn"] = "village_bree";
            Look();
            _check(Now != null && !Now.Lords.Contains("lord_beorn"), "lieutenant.task-mine-wins: I tell him in my own talk to raid: he leaves the task (" + State() + ")");
        }

        private void MineToArmy()
        {
            Runs();
            JObject m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_dain", "goto", "town_dale", out string mark) }));
            Clock();
            Calls(_dain);
            PacLink.LookAtAll();
            string Stands() => _dain.PartyBelongedTo.Army != null && _dain.PartyBelongedTo.Army == _me.PartyBelongedTo.Army && !Orders.Holds(_dain.PartyBelongedTo) ? "in my army" : "not in my army, " + Held(_dain);
            HasLeft("called into my army", _dain, Stands, "in my army");
        }

        private void MineWhileWaiting()
        {
            // its order waits for the clock when mine comes, by each of the ways
            foreach (string how in new[] { "through my lieutenant", "in the panel", "called into my army" })
            {
                Anew();
                Runs();
                JObject m = NextMessage();
                Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string its), Order("lord_brand", "defend", "town_dale", out string other) }));
                Reached.Clear();
                string mark = null, stands = null;
                PartyAIControls.PAICustomOrder mine = null;
                if (how == "in the panel") mine = InThePanel(_girion, _far);
                else if (how == "called into my army") Calls(_girion);
                else { int n = Say("Girion goes to Dale."); Answer(n, Gives(Order("lord_girion", "defend", "town_dale", out mark))); }
                Clock();
                Look();
                Clock();
                if (how == "in the panel") stands = ReferenceEquals(Panel(_girion).Order, mine) && !Orders.Holds(_girion.PartyBelongedTo) ? null : "the panel shows " + (Panel(_girion).Order?.Target as Settlement)?.StringId + ", " + Held(_girion);
                else if (how == "called into my army") stands = _girion.PartyBelongedTo.Army != null && !Orders.Holds(_girion.PartyBelongedTo) ? null : "he is out of my army, " + Held(_girion);
                else stands = GuardsAt(_girion) == "town_dale" ? null : Held(_girion);
                _check(stands == null, "lieutenant.task-never-over-mine: " + how + ", while an order of the task still waited for the clock: mine stands (" + (stands ?? "it does") + "; " + ShownReached() + ")");
                if (mark == null) _check(Came(its) == null, "lieutenant.task-mine-wins: " + how + ": the waiting one isn't given at all (" + ShownReached() + ")");
                _check(Came(other) != null && GuardsAt(_brand) == "town_dale", "lieutenant.task-mine-wins: " + how + ": the other lord's waiting order is given all the same (" + ShownReached() + "; " + Held(_brand) + ")");
                _check(Now != null && !Now.Lords.Contains("lord_girion"), "lieutenant.task-mine-wins: " + how + " while an order waited: he has left the task (" + State() + ")");
            }

            // the answer was on its way when I ordered him
            Anew();
            Runs();
            JObject w = NextMessage();
            Asked(Order("lord_girion", "defend", "town_dale", out string first));
            Reached.Clear();
            Tells(Number(w), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string later) }));
            Clock();
            Look();
            _check(Came(later) == null && GuardsAt(_girion) == "town_dale", "lieutenant.task-never-over-mine: its answer was still on its way when I ordered him: mine stands (" + Held(_girion) + "; " + ShownReached() + ")");
            // and in the panel, with no frame between my order and the answer
            w = Out() ?? NextMessage();
            PartyAIControls.PAICustomOrder hand = InThePanel(_brand, _far);
            Reached.Clear();
            Tells(Number(w), Gives(new[] { Order("lord_brand", "defend", "castle_hold", out later) }));
            Clock();
            _check(Came(later) == null && ReferenceEquals(Panel(_brand).Order, hand), "lieutenant.task-never-over-mine: the same in the panel, before a frame was drawn (" + Held(_brand) + "; " + ShownReached() + ")");
            // what he was to do next, named before I ordered him
            Anew();
            Runs();
            w = NextMessage();
            Tells(Number(w), Gives(new[] { Order("lord_dain", "defend", "town_dale", out string chain, "\"then\": {\"do\": \"defend\", \"at\": \"castle_hold\"}") }));
            Clock();
            Asked(Order("lord_dain", "defend", "village_bree", out first));
            Hours(5);
            _check(GuardsAt(_dain) == "village_bree", "lieutenant.task-never-over-mine: what the task had named for him to do next doesn't come after my order (" + Held(_dain) + ")");
        }

        private void MineAndBack()
        {
            Runs();
            Asked(Order("lord_girion", "defend", "town_dale", out string mark));
            Look();
            // my lieutenant can't put him back by itself
            Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"gate\": orcs come.") }, null);
            JObject woken = Letter();
            JObject back = new JObject { ["lords"] = new JArray("lord_girion", "lord_brand", "lord_beorn", "lord_dain") };
            if (woken != null) Answer(Number(woken), Task("change", back));
            Look();
            _check(woken != null && Now != null && !Now.Lords.Contains("lord_girion"), "lieutenant.task-never-over-mine: he doesn't come back by a change my lieutenant thinks of itself (" + State() + ")");
            // the task can't either, nor time
            JObject m = Out() ?? NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "goto", "castle_hold", out string its) }) + ", \"task\": {\"do\": \"change\", \"card\": " + Text(back) + "}");
            Hours(30);
            _check(Now != null && !Now.Lords.Contains("lord_girion"), "lieutenant.task-never-over-mine: nor by the task's own answer or as time passes (" + State() + ")");
            // I say so
            int n = Say("Girion may help at the front again.");
            Answer(n, Task("change", back));
            Look();
            _check(Now != null && Now.Lords.Contains("lord_girion"), "lieutenant.task-never-over-mine: he comes back when I say so (" + State() + ")");
            m = Out() ?? NextMessage();
            Reached.Clear();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out its) }));
            Clock();
            Look();
            _check(Came(its) != null && GuardsAt(_girion) == "castle_hold" && Now.Lords.Contains("lord_girion"), "lieutenant.task-never-over-mine: then the task may order him again (" + Held(_girion) + "; " + ShownReached() + "; " + State() + ")");
        }

        /// <summary>I order a lord who leads an army, by each of the ways: all who march with him leave the task as he does, and nothing of the task takes them out of that army, not when I take it back either.</summary>
        private void MineAndHisArmy()
        {
            string[] ways = { "through my lieutenant", "in the panel", "by FrontTalk.Mine" };
            void By(string way, Hero h)
            {
                if (way == ways[0]) Asked(Order(h.StringId, "defend", "town_dale", out string _));
                else if (way == ways[1]) InThePanel(h, _far);
                else FrontTalk.Mine(h.StringId, "by a check");
            }
            bool Only(params string[] left) => Now != null && Now.Lords.Count == left.Length && left.All(Now.Lords.Contains);
            foreach (string way in ways)
            {
                Anew();
                Runs();
                Marches(_girion, _brand, _beorn);
                Look();
                bool four = Now != null && Now.Lords.Count == 4;
                By(way, _girion);
                Look();
                _check(four && Only("lord_dain"), "lieutenant.task-mine-wins: I order Girion " + way + ", who leads an army: Brand, who marches with him, and Beorn, who is on his way to him, leave the task as he does; Dain, who isn't with them, stays (" + (four ? "all four were on it before; " : "not all four were on it before; ") + State() + ")");
                JObject m = Out() ?? NextMessage();
                string heard = Heard(m);
                _check(Names_(heard, _brand) && Names_(heard, _beorn), "lieutenant.task-mine-wins: " + way + ": the task is told of them too (" + Cut(heard, 500) + ")");
                Reached.Clear();
                Tells(Number(m), Gives(new[] { Order("lord_brand", "goto", "castle_hold", out string one), Order("lord_beorn", "defend", "castle_hold", out string two), Order("lord_dain", "defend", "town_dale", out string his) }));
                Clock();
                Look();
                _check(Came(one) == null && Came(two) == null && With(_brand, _girion) && With(_beorn, _girion), "lieutenant.task-never-over-mine: " + way + ": no order of the task takes them out of that army (" + Where(_brand) + "; " + Where(_beorn) + "; " + ShownReached() + ")");
                _check(Came(his) != null, "lieutenant.task-never-over-mine: " + way + ": Dain's of the same answer is given (" + ShownReached() + ")");
                FrontTalk.TakeBack("guard");
                Settle();
                _check(With(_brand, _girion) && With(_beorn, _girion) && GuardsAt(_dain) == "town_dale", "lieutenant.task-mine-wins: " + way + ": nor do they leave it when I take the task back: only Dain goes on guard (" + Where(_brand) + "; " + Where(_beorn) + "; " + Where(_dain) + ")");
            }

            // with no frame between my order and the take-back, or both in one answer
            foreach (bool one in new[] { false, true })
            {
                Anew();
                Runs();
                Marches(_girion, _brand, _beorn);
                Look();
                if (one) Answer(Say("I take the front back, and Girion rides to Dale with his army."), Gives(Order("lord_girion", "defend", "town_dale", out string _)) + ", " + Task("take_back"));
                else { InThePanel(_girion, _far); FrontTalk.TakeBack("guard"); }
                Settle();
                _check(Now == null && With(_brand, _girion) && With(_beorn, _girion), "lieutenant.task-mine-wins: " + (one ? "my order for him and the take-back stand in one answer" : "I order him in the panel and take the task back the same moment") + ": they march on with him (" + Where(_brand) + "; " + Where(_beorn) + ")");
                if (one) _check(GuardsAt(_girion) == "town_dale", "lieutenant.task-lords-after: and he does what I said (" + Where(_girion) + ")");
            }

            // orders of the task for them that still waited for the clock
            Anew();
            Runs();
            JObject w = NextMessage();
            Tells(Number(w), Gives(new[] { Order("lord_brand", "goto", "castle_hold", out string waits), Order("lord_dain", "goto", "castle_hold", out string dains) }));
            Marches(_girion, _brand);
            Reached.Clear();
            InThePanel(_girion, _far);
            Clock();
            Look();
            _check(Came(waits) == null && With(_brand, _girion) && Came(dains) != null, "lieutenant.task-never-over-mine: an order of the task for Brand still waited for the clock when I ordered the leader of his army: it isn't given, Dain's is (" + Where(_brand) + "; " + ShownReached() + ")");

            // the leader isn't on the card
            foreach (string way in ways.Take(2))
            {
                Anew();
                Runs();
                Marches(_elf, _brand, _beorn);
                Look();
                bool four = Now != null && Now.Lords.Count == 4;
                By(way, _elf);
                Look();
                _check(four && Only("lord_girion", "lord_dain"), "lieutenant.task-mine-wins: I order Thranduil " + way + ", who isn't on the card and in whose army Brand and Beorn march: they leave the task (" + (four ? "" : "not all four were on it before; ") + State() + ")");
            }
            // I raise an army under him in my own talk, and call them to it
            Anew();
            Runs();
            TFAOMFixes.VassalArmies.Raised.Add("lord_elf");
            Marches(_elf, _brand, _beorn);
            Look();
            _check(Only("lord_girion", "lord_dain"), "lieutenant.task-mine-wins: I raise an army under Thranduil in my own talk and call Brand and Beorn to it: they leave the task (" + State() + ")");

            // it goes one way only: I order one who marches in it
            Anew();
            Runs();
            Marches(_girion, _brand, _beorn);
            Look();
            Asked(Order("lord_brand", "defend", "town_dale", out string mine));
            Look();
            _check(Came(mine) != null && Only("lord_girion", "lord_beorn", "lord_dain"), "lieutenant.task-mine-wins: I order Brand, who marches in Girion's army: he leaves the task, Girion and Beorn stay (" + State() + "; " + ShownReached() + ")");

            // between the card and my yes
            Anew();
            Answer(Say("Take over the orc front for me."), Task("card", Card()));
            Marches(_girion, _brand);
            InThePanel(_girion, _far);
            Look();
            Answer(Say("Yes, do that."), Task("begin"));
            Look();
            _check(Only("lord_beorn", "lord_dain"), "lieutenant.task-begins: I order Girion, who leads an army with Brand in it, after I read the card, and then say yes: it begins without both (" + State() + ")");
        }

        /// <summary>
        /// I say yes to what the task proposed, and then order its lord otherwise, or one it names beside him: mine is the later word, and the proposal is dropped, whole, whether he stands on the card or not.
        /// Other proposals stay as they were.
        /// </summary>
        private void MineAfterMyYes()
        {
            JObject Proposed(params string[] orders)
            {
                Anew();
                Runs();
                Tells(Number(NextMessage()), Gives(orders));
                Clock();
                Look();
                JObject m = Out() ?? NextMessage();
                Tells(Number(m), "");
                Look();
                Reached.Clear();
                return m;
            }
            string[] ways = { "through my lieutenant", "in the panel", "called into my army" };
            foreach (Hero h in new[] { _girion, _elf }.ToList())
            {
                string id = h.StringId, who = id == "lord_elf" ? "Thranduil, who isn't on the card" : "Girion";
                foreach (string way in ways)
                    foreach (bool late in new[] { false, true })
                    {
                        JObject m = Proposed(Order(id, "goto", "castle_far", out string its), Order("lord_brand", "goto", "castle_far", out string brands));
                        Hero he = _who[id];
                        PartyAIControls.PAICustomOrder hand = null;
                        int yes = Say("Yes, he may ride to Fornost.");
                        int? number = (m?["proposals"] as JArray)?.OfType<JObject>().Where(x => Names_(Text(x), he)).Select(x => (int?)x["number"]).FirstOrDefault();
                        string agree = FrontTalkUnitDoors.Agree(number ?? 1);
                        if (!late) Answer(yes, agree);
                        if (way == ways[0]) Answer(Say("No: he guards Dale."), Gives(Order(id, "defend", "town_dale", out string _)));
                        else if (way == ways[1]) hand = InThePanel(he, _castle);
                        else Calls(he);
                        if (late) Answer(yes, agree);
                        Clock();
                        Look();
                        Clock();
                        string how = "I say yes to what the task proposed for " + who + ", and then order him otherwise, " + way + ", " + (late ? "before my lieutenant has answered the yes" : "while the order waits for the clock");
                        bool stands = way == ways[0] ? GuardsAt(he) == "town_dale" : way == ways[1] ? ReferenceEquals(Panel(he).Order, hand) && !Orders.Holds(he.PartyBelongedTo) : he.PartyBelongedTo.Army != null && he.PartyBelongedTo.Army == _me.PartyBelongedTo.Army && !Orders.Holds(he.PartyBelongedTo);
                        _check(number != null && stands && Came(its) == null, "lieutenant.task-never-over-mine: " + how + ": mine stands, and the older yes gives nothing (" + Where(he) + "; the panel: " + (Panel(he).Order?.Target as Settlement)?.StringId + "; " + ShownReached() + ")");
                        JObject next = Out() ?? NextMessage();
                        _check(!StillWaits(next, he, _far) && StillWaits(next, _brand, _far), "lieutenant.task-never-over-mine: " + how + ": that proposal is dropped, Brand's still waits (" + Cut(Text(next?["proposals"])) + ")");
                    }
            }

            // one it names beside its lord
            foreach ((string what, string beside, string he) in new[] { ("on the card", "\"lords\": [\"lord_dain\"]", "lord_dain"), ("not on the card", "\"lords\": [\"lord_dain\", \"lord_elf\"]", "lord_elf"), ("not on the card, all in one text", "\"lords\": \"lord_dain, lord_elf\"", "lord_elf") })
                foreach (string way in ways.Take(2))
                {
                    Proposed(Order("lord_beorn", "besiege", "castle_ungol", out string siege, beside));
                    Answer(Say("Yes, let them take it."), FrontTalkUnitDoors.Agree());
                    PartyAIControls.PAICustomOrder hand = null;
                    if (way == ways[0]) Answer(Say("But this one guards Dale."), Gives(Order(he, "defend", "town_dale", out string _)));
                    else hand = InThePanel(_who[he], _far);
                    Clock();
                    Look();
                    bool stands = way == ways[0] ? GuardsAt(_who[he]) == "town_dale" : ReferenceEquals(Panel(_who[he]).Order, hand) && !Orders.Holds(_who[he].PartyBelongedTo);
                    _check(Came(siege) == null && stands, "lieutenant.task-never-over-mine: I say yes to a siege with a lord beside Beorn (" + what + "), and then order that lord " + way + ": the proposal is dropped, whole (" + ShownReached() + "; " + Where(_who[he]) + ")");
                    _check(Now != null && Now.Lords.Contains("lord_beorn") && Now.Lords.Contains("lord_dain") == (he != "lord_dain"), "lieutenant.task-mine-wins: Beorn stays with the task, the one I ordered doesn't (" + State() + ")");
                }
            // nothing of the kind: the siege is given
            Proposed(Order("lord_beorn", "besiege", "castle_ungol", out string whole, "\"lords\": [\"lord_dain\"]"));
            Answer(Say("Yes, let them take it."), FrontTalkUnitDoors.Agree());
            InThePanel(_elf, _far);
            Asked(Order("lord_brand", "defend", "town_dale", out string _));
            _check(Came(whole) != null && Came(whole).Front, "lieutenant.task-over-the-card: I order two lords whom it doesn't name: my yes gives the siege (" + ShownReached() + ")");

            // two yeses in one answer
            Proposed(Order("lord_girion", "goto", "castle_far", out string first), Order("lord_brand", "goto", "castle_far", out string second));
            Answer(Say("Yes to both."), FrontTalkUnitDoors.Agree());
            PartyAIControls.PAICustomOrder mine = InThePanel(_girion, _castle);
            Clock();
            Look();
            _check(Came(first) == null && ReferenceEquals(Panel(_girion).Order, mine) && Came(second) != null, "lieutenant.task-never-over-mine: my yes to two of them, and then an order of mine for Girion: Brand's is given, Girion's isn't (" + ShownReached() + ")");

            // written out: that yes is one too
            Proposed(Order("lord_girion", "goto", "castle_far", out string _));
            Answer(Say("Girion to Fornost, yes."), Gives(Order("lord_girion", "goto", "castle_far", out string _)));
            mine = InThePanel(_girion, _castle);
            Clock();
            Look();
            _check(!Reached.Any(a => a.Do == "goto") && ReferenceEquals(Panel(_girion).Order, mine), "lieutenant.task-never-over-mine: the same when my lieutenant had written the proposed order out itself (" + ShownReached() + ")");

            // gold of mine for him is no order
            Proposed(Order("lord_girion", "goto", "castle_far", out string rides));
            _me.Gold = 60000;
            Answer(Say("Yes, he may ride there."), FrontTalkUnitDoors.Agree());
            Answer(Say("And give him 1,000 gold."), Gives(Order("ruler", "gift", null, out string _, "\"target\": \"lord_girion\", \"amount\": 1000, \"keep\": 10000")));
            Clock();
            Look();
            _check(Came(rides) != null, "lieutenant.task-never-over-mine: gold I give him after my yes is no order for him: the proposed one is given (" + ShownReached() + ")");

            // the other way round: my yes is the later word
            foreach (string id in new[] { "lord_girion", "lord_elf" })
            {
                Proposed(Order(id, "goto", "castle_far", out string its));
                InThePanel(_who[id], _castle);
                Look();
                Answer(Say("No, let him ride to Fornost, as the front asks."), FrontTalkUnitDoors.Agree());
                Clock();
                Look();
                _check(Came(its) != null && Came(its).Front, "orders.later-word: I order " + Names.Hero(_who[id]) + " in the panel and then say yes to the proposal: my yes is the later word, and the order goes to the game with it (" + ShownReached() + ")");
            }
        }

        private void SaveAs(string name)
        {
            CarryOn.OnSaved(name, SaveMoment.Take());
            Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
            Quiet();
        }

        /// <summary>An order of mine for one of its lords in the very frame in which the game is saved, so that nothing has looked at it before: after the load it stands, and he has left the task.</summary>
        private void MineAsISave()
        {
            foreach (string way in new[] { "in the panel", "called into my army" })
                foreach (string had in new[] { "an order of the task holds him", "he has no order", "an order of the task for him waits for the clock" })
                {
                    Anew();
                    Runs();
                    JObject m = NextMessage();
                    Tells(Number(m), had[0] == 'a' ? Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string _) }) : "");
                    if (!had.EndsWith("the clock", StringComparison.Ordinal)) { Clock(); Look(); Hours(1); Tells(Number(Out() ?? NextMessage()), ""); Look(); }
                    PartyAIControls.PAICustomOrder mine = null;
                    if (way == "in the panel") mine = InThePanel(_girion, _far); else Calls(_girion);
                    SaveAs("as I order him");
                    double hour = _now;
                    Loaded(null, hour, () => CarryOn.AtLoad("as I order him", hour));
                    Look();
                    Clock();
                    Look();
                    bool Stands() => !Orders.Holds(_girion.PartyBelongedTo) && (mine != null ? ReferenceEquals(Panel(_girion).Order, mine) : _girion.PartyBelongedTo.Army != null && _girion.PartyBelongedTo.Army == _me.PartyBelongedTo.Army);
                    string how = "I order Girion " + way + " in the very frame of a save, while " + had + ": after the load ";
                    _check(Now != null && !Now.Lords.Contains("lord_girion") && Now.Lords.Count == 3, "lieutenant.task-mine-wins: " + how + "he has left the task, the others haven't (" + State() + ")");
                    _check(Stands(), "lieutenant.task-never-over-mine: " + how + "mine stands (" + Where(_girion) + "; the panel: " + (Panel(_girion).Order?.Target as Settlement)?.StringId + ")");
                    m = Out() ?? NextMessage();
                    Reached.Clear();
                    Tells(Number(m), Gives(new[] { Order("lord_girion", "goto", "town_dale", out string its), Order("lord_brand", "goto", "castle_hold", out string other) }));
                    Clock();
                    Hours(2);
                    _check(Came(its) == null && Came(other) != null && Stands(), "lieutenant.task-never-over-mine: " + how + "an order of the task for him isn't given, Brand's is (" + ShownReached() + "; " + Where(_girion) + ")");
                }
            // one from before the task, or from before I put him on the card, doesn't take him off at a load
            Anew();
            PartyAIControls.PAICustomOrder old = InThePanel(_girion, _far);
            Look();
            Runs();
            bool on = Now != null && Now.Lords.Contains("lord_girion");
            SaveAs("ordered before");
            double at = _now;
            Loaded(null, at, () => CarryOn.AtLoad("ordered before", at));
            Look();
            _check(on && Now != null && Now.Lords.Contains("lord_girion"), "lieutenant.task-mine-wins: I had ordered Girion in the panel before I read the card with him on it: he is on the task, before a save and after its load (" + (on ? "" : "he wasn't before; ") + State() + ")");
        }

        /// <summary>
        /// I order a lord away who stands on a card I was shown, and then say yes to that card: it begins without him, and I am told. The same with a change of the card that waits for my yes. One I had ordered
        /// before I read the card is on it: my yes to it is my word for him.
        /// </summary>
        private void MineBeforeYes()
        {
            string[] ways = { "through my lieutenant", "in the panel", "called into my army", "by FrontTalk.Mine" };
            Func<string> Away(string how, Hero h)   // I order him away; what must be so afterwards (null: it is)
            {
                if (how == ways[0]) { Asked(Order(h.StringId, "defend", "castle_far", out string _)); return () => GuardsAt(h) == "castle_far" ? null : Held(h); }
                if (how == ways[1]) { PartyAIControls.PAICustomOrder o = InThePanel(h, _far); return () => ReferenceEquals(Panel(h).Order, o) && !Orders.Holds(h.PartyBelongedTo) ? null : "not as the panel says, " + Held(h); }
                if (how == ways[2]) { Calls(h); return () => h.PartyBelongedTo.Army != null && !Orders.Holds(h.PartyBelongedTo) ? null : "not in my army, " + Held(h); }
                FrontTalk.Mine(h.StringId, "by a check");
                return () => null;
            }
            foreach (string how in ways)
                foreach (bool frame in new[] { true, false })
                {
                    string when = how + (frame ? "" : ", with no frame before my yes");
                    Anew();
                    Answer(Say("Take over the orc front for me."), Task("card", Card()));
                    if (frame) Look();
                    Func<string> stands = Away(how, _girion);
                    if (frame) Look();
                    int yes = Say("Yes, do that.");
                    Mark();
                    Answer(yes, Task("begin"));
                    Look();
                    _check(Now != null && Now.Given == yes && !Now.Lords.Contains("lord_girion") && Now.Lords.Count == 3, "lieutenant.task-mine-wins: I order Girion away after I read the card (" + when + "), then say yes: the task begins without him (" + State() + ")");
                    _check(InWindow().Concat(InLog()).Any(l => Names_(l, _girion)), "lieutenant.task-mine-wins: " + when + ": I am told that he isn't on it (" + Cut(string.Join(" / ", InWindow()), 500) + ")");
                    JObject m = Out() ?? NextMessage();
                    Reached.Clear();
                    Tells(Number(m), Gives(new[] { Order("lord_girion", "goto", "town_dale", out string its), Order("lord_brand", "defend", "town_dale", out string other) }));
                    Clock();
                    Look();
                    _check(Came(its) == null && stands() == null && Came(other) != null, "lieutenant.task-never-over-mine: " + when + ": the task gives him no order, mine stands (" + (stands() ?? "it does") + "; " + ShownReached() + ")");
                    if (!frame) continue;
                    // a word of mine brings him back, though what I ordered him still stands, and he stays: over a save and a load too
                    Answer(Say("Girion may help at the front after all."), Task("change", new JObject { ["lords"] = new JArray("lord_girion", "lord_brand", "lord_beorn", "lord_dain") }));
                    for (int i = 0; i < 3; i++) Look();
                    bool back = Now != null && Now.Lords.Contains("lord_girion");
                    Loaded(Saved());
                    Look();
                    _check(back && Now != null && Now.Lords.Contains("lord_girion"), "lieutenant.task-never-over-mine: " + when + ": a word of mine brings him back, and he stays, after a load too (" + (back ? "he came back" : "he didn't come back") + "; now " + State() + ")");
                    m = Out() ?? NextMessage();
                    Reached.Clear();
                    Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out its) }));
                    Clock();
                    Look();
                    _check(Came(its) != null && Now != null && Now.Lords.Contains("lord_girion"), "lieutenant.task-never-over-mine: " + when + ": then the task may order him, since my word for that is the later one (" + ShownReached() + "; " + State() + ")");
                    stands = Away(ways[0], _girion);
                    Look();
                    _check(stands() == null, "contract 3, for these checks: " + when + ": the game takes that order (" + (stands() ?? "it does") + "; " + Cut(Lines("lieutenant").Trim().Split('\n').Last(), 400) + ")");
                    _check(Now != null && !Now.Lords.Contains("lord_girion"), "lieutenant.task-mine-wins: " + when + ": ordered once more, he leaves once more (" + State() + ")");
                }

            // a change that waits for my yes
            foreach (string how in ways)
            {
                Anew();
                Runs();
                Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"gate\": orcs come.") }, null);
                Answer(Number(Letter()), Task("change", new JObject { ["lords"] = new JArray("lord_girion", "lord_brand", "lord_beorn", "lord_dain", "lord_elf", "lord_cousin") }));
                Look();
                bool waits = Now != null && Now.Lords.Count == 4;
                Func<string> stands = Away(how, _elf);
                Look();
                Mark();
                Answer(Say("Yes."), Task("begin"));
                Look();
                _check(waits && Now != null && Now.Lords.Contains("lord_cousin") && !Now.Lords.Contains("lord_elf") && stands() == null, "lieutenant.task-mine-wins: a changed card waits, I order Thranduil away who is new on it (" + how + "), then say yes: it holds without him (" + (waits ? "" : "it hadn't waited; ") + State() + ")");
                _check(InWindow().Concat(InLog()).Any(l => Names_(l, _elf)), "lieutenant.task-mine-wins: a changed card, " + how + ": I am told that he isn't on it (" + Cut(string.Join(" / ", InWindow()), 500) + ")");
            }

            // all of them
            foreach (string how in ways)
            {
                Anew();
                Answer(Say("Take over the orc front for me."), Task("card", Card("lord_girion", "lord_brand")));
                Look();
                Away(how, _girion);
                Away(how, _brand);
                Look();
                int yes = Say("Yes.");
                Mark();
                Answer(yes, Task("begin"));
                Look();
                List<string> told = InWindow().Concat(InLog()).Where(l => !l.Contains("As you say.")).ToList();
                _check(Now == null && Out() == null && told.Count > 0, "lieutenant.task-begins: I have ordered away every lord of the card that waits (" + how + "): my yes doesn't begin it, and I am told why (" + State() + "; told: " + Cut(string.Join(" / ", told)) + ")");
            }

            // the same card is shown once more, by a late answer to an older message, after I had ordered him away and written yes: that is a new showing
            foreach (string how in ways)
            {
                Anew();
                Answer(Say("Take over the orc front for me."), Task("card", Card()));
                Look();
                int older = Say("Show me the card once more.");
                Func<string> stands = Away(how, _girion);
                Look();
                int yes = Say("Yes, begin it.");
                Answer(older, Task("card", Card()));
                Look();
                Mark();
                Answer(yes, Task("begin"));
                Look();
                List<string> told = InWindow().Concat(InLog()).Where(l => !l.Contains("As you say.")).ToList();
                _check(Now == null && FrontTalk.Book.Shown != null && Out() == null, "lieutenant.unread-proposal: I order Girion away (" + how + ") and write yes, and only then the same card is shown once more: my yes is refused and the card waits (" + State() + ")");
                _check(told.Count > 0 && stands() == null, "lieutenant.unread-proposal: " + how + ": I am told why, and he keeps my order (" + Cut(string.Join(" / ", told)) + "; " + (stands() ?? "mine stands") + ")");
                Answer(Say("Yes, now that I have read it again."), Task("begin"));
                for (int i = 0; i < 3; i++) Look();
                _check(Now != null && Now.Lords.Count == 4 && Now.Lords.Contains("lord_girion"), "lieutenant.task-never-over-mine: " + how + ": a yes written after it begins the task with him: it is my later word (" + State() + ")");
            }

            // shown once more as it waits, it is no new showing: with nobody ordered away the very same card, and else the one without him
            foreach (string how in new[] { "nobody" }.Concat(ways))
            {
                Anew();
                Answer(Say("Take over the orc front for me."), Task("card", Card()));
                Look();
                int older = Say("Show me the card once more.");
                Func<string> stands = how == "nobody" ? () => null : Away(how, _girion);
                Look();
                int yes = Say("Yes, begin it.");
                Answer(older, Task("card", how == "nobody" ? Card() : Card("lord_brand", "lord_beorn", "lord_dain")));
                Look();
                Answer(yes, Task("begin"));
                Look();
                int left = how == "nobody" ? 4 : 3;
                _check(Now != null && Now.Given == yes && Now.Lords.Count == left && Now.Lords.Contains("lord_girion") == (left == 4) && stands() == null, "contract 1, Showing: " + (left == 4 ? "the very same card" : "I order Girion away (" + how + "), and the card without him") + " is shown once more after I wrote yes: that is no new showing, and my yes begins it (" + State() + "; " + (stands() ?? "what I ordered stands") + ")");
            }

            // ordered before the card was shown: I read him on it and say yes
            foreach (string how in ways)
            {
                Anew();
                Away(how, _girion);
                Look();
                Answer(Say("Take over the orc front for me, with Girion."), Task("card", Card()));
                Answer(Say("Yes."), Task("begin"));
                for (int i = 0; i < 3; i++) Look();
                _check(Now != null && Now.Lords.Contains("lord_girion"), "lieutenant.task-never-over-mine: I had ordered Girion before I read the card with him on it (" + how + "): my yes to it is my word for him, and he stays on it (" + State() + ")");
            }
        }

        /// <summary>
        /// An order beyond the card becomes a proposal. My yes to it is my leave: it is the task's own order then, and its lord stays with the task. The same order out of my lieutenant's answer to my words, in
        /// the panel or by calling him is mine, and he leaves.
        /// </summary>
        private void MyLeave()
        {
            string far = null;
            JObject Proposed()   // Girion shall go to Fornost, far outside the area: that waits for my yes
            {
                Anew();
                Runs();
                Tells(Number(NextMessage()), Gives(new[] { Order("lord_girion", "goto", "castle_far", out far) }));
                Clock();
                Look();
                Reached.Clear();
                return Out() ?? NextMessage();
            }
            JObject m = Proposed();
            Tells(Number(m), "");
            int leave = Say("Yes, Girion may ride there.");
            Answer(leave, FrontTalkUnitDoors.Agree());
            Clock();
            Look();
            _check(Came(far) != null && Came(far).Front && Came(far).At == "castle_far", "lieutenant.task-over-the-card: my yes to what the task proposed gives it, as an order of the task's (" + ShownReached() + ")");
            _check(Came(far) != null && OrderRules.ChatOf(Came(far).Of) == leave, "contract 3, agree: Of names the message with my yes, #" + leave + " (" + ShownReached() + ")");
            _check(Now != null && Now.Lords.Contains("lord_girion") && Now.Lords.Count == 4, "lieutenant.task-mine-wins: that is no order of mine in this sense: he stays with the task (" + State() + ")");
            Hours(3);
            m = Out() ?? NextMessage();
            _check(!StillWaits(m, _girion, _far), "lieutenant.task-over-the-card: it waits for my yes no more (" + Cut(Text(m?["proposals"])) + ")");
            Reached.Clear();
            Answer(Say("Yes, as I said."), FrontTalkUnitDoors.Agree());
            Clock();
            _check(Came(far) == null, "lieutenant.task-over-the-card: a second yes doesn't give it a second time (" + ShownReached() + ")");
            m = Out() ?? NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string again), Order("lord_girion", "goto", "castle_far", out string more) }));
            Clock();
            Look();
            _check(Came(again) != null && Came(more) == null && Now != null && Now.Lords.Contains("lord_girion"), "lieutenant.task-over-the-card: the task may order him again within its card, and beyond it asks me anew (" + ShownReached() + "; " + State() + ")");

            // the same as an order of mine: in the panel, by calling him (what my lieutenant writes out itself: WrittenOut)
            foreach (string how in new[] { "in the panel", "called into my army" })
            {
                m = Proposed();
                if (how == "in the panel") InThePanel(_girion, _far);
                else Calls(_girion);
                Look();
                _check(Now != null && !Now.Lords.Contains("lord_girion"), "lieutenant.task-mine-wins: the very same as an order of mine, " + how + ": he leaves the task (" + State() + ")");
            }

            // no yes of mine
            foreach (string how in new[] { "words from a file", "words out of a battle", "a watch woke it", "words I wrote before it was shown" })
            {
                if (how.Contains("before"))
                {
                    Anew();
                    Runs();
                    m = NextMessage();
                    int early = Say("Yes to whatever comes.");
                    Tells(Number(m), Gives(new[] { Order("lord_girion", "goto", "castle_far", out far) }));
                    Reached.Clear();
                    Answer(early, FrontTalkUnitDoors.Agree());
                }
                else
                {
                    m = Proposed();
                    if (how == "a watch woke it") { Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"gate\": orcs come.") }, null); Answer(Number(Letter()), FrontTalkUnitDoors.Agree()); }
                    else Answer(Say("Yes, do it.", how.Contains("file"), how.Contains("battle")), FrontTalkUnitDoors.Agree());
                }
                Clock();
                Look();
                _check(Came(far) == null, "lieutenant.unread-proposal: " + how + ": that is no yes to what the task proposed (" + ShownReached() + ")");
            }
            // a yes that doesn't count: my lieutenant reads why
            m = Proposed();
            Answer(Say("How stands the war?"));
            Answer(Say("Yes, do it.", fromFile: true), FrontTalkUnitDoors.Agree());
            Say("And now?");
            _check(_letter.Properties().Any(f => f.Name != "party_ai" && f.Name != "history" && f.Name != "pending" && (Names_(Text(f.Value), _girion) || Regex.IsMatch(Text(f.Value), @"(?i)proposal"))), "contract 3, agree: a yes that doesn't count gives nothing, and my lieutenant is told of it with my next words (" + Cut(Text(_letter["front"])) + ")");
            Answer(Number(_letter));

            // called into my army: before my yes it holds against that, after it the call does
            m = Proposed();
            Calls(_girion);
            Look();
            leave = Say("No, let him ride to Fornost, as the front asks.");
            Answer(leave, FrontTalkUnitDoors.Agree());
            Clock();
            _check(Came(far) != null && OrderRules.ChatOf(Came(far).Of) == leave, "orders.later-word: I call Girion into my army and then say yes to the proposal: my yes is the later word, and the order goes to the game with it (" + ShownReached() + ")");
            m = Proposed();
            Answer(Say("Yes, let him ride."), FrontTalkUnitDoors.Agree());
            Calls(_girion);
            Clock();
            Look();
            _check(_girion.PartyBelongedTo.Army != null && !Orders.Holds(_girion.PartyBelongedTo) && Now != null && !Now.Lords.Contains("lord_girion"), "orders.later-word: I say yes and call him before the clock runs: the call is the later word, he stays in my army and leaves the task (" + Held(_girion) + "; " + State() + ")");

            // each proposal has a number of its own as long as the task runs, over a save and a load too
            Anew();
            Runs();
            var numbers = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                Tells(Number(Out() ?? NextMessage()), Gives(new[] { Order(i % 2 == 0 ? "lord_girion" : "lord_brand", "goto", "castle_far", out string _) }));
                Look();
                m = Out() ?? NextMessage();
                numbers.AddRange((m?["proposals"] as JArray ?? new JArray()).OfType<JObject>().Select(x => (int?)x["number"] ?? -1).Where(x => !numbers.Contains(x)));
                Tells(Number(m), "");
                if (i % 2 == 0) { Answer(Say("Yes."), FrontTalkUnitDoors.Agree()); Clock(); } else Loaded(Saved());
                Look();
            }
            _check(numbers.Count == 4 && numbers.All(x => x > 0) && numbers.SequenceEqual(numbers.OrderBy(x => x)), "contract 3, agree: four proposals, given, waiting or carried over a load, have four numbers that go on (" + string.Join(", ", numbers) + ")");

            // a proposal of my lieutenant's and one of the task's for the same lord: a yes to each does what that one means
            foreach (bool its in new[] { true, false })
            {
                Anew();
                Runs();
                Answer(Say("What about Brand?"), Proposes(Order("lord_brand", "defend", "castle_far", out string his)));
                Tells(Number(NextMessage()), Gives(new[] { Order("lord_brand", "goto", "castle_far", out string task) }));
                Look();
                string waits = Lieutenant.ProposalWords();
                Reached.Clear();
                if (its) Answer(Say("Yes to the front's."), FrontTalkUnitDoors.Agree()); else Answer(Say("Yes to yours."), Gives(Order("lord_brand", "defend", "castle_far", out his)));
                Clock();
                Look();
                if (its) _check(waits.Length > 0 && Came(task) != null && Came(his) == null && Now != null && Now.Lords.Contains("lord_brand") && Lieutenant.ProposalWords() == waits, "lieutenant.task-over-the-card: both wait for the same lord, I say yes to the task's: it alone is given, he stays with the task, and my lieutenant's still waits (" + ShownReached() + "; " + State() + "; " + Cut(Lieutenant.ProposalWords()) + ")");
                else _check(Came(his) != null && !Came(his).Front && Came(task) == null && Now != null && !Now.Lords.Contains("lord_brand"), "lieutenant.task-over-the-card: both wait for the same lord, I say yes to my lieutenant's: it alone is given, as an order of mine, and he leaves the task (" + ShownReached() + "; " + State() + ")");
            }

            // one of two
            Anew();
            Runs();
            Tells(Number(NextMessage()), Gives(new[] { Order("lord_girion", "goto", "castle_far", out string one), Order("lord_brand", "goto", "castle_far", out string two) }));
            Look();
            m = Out() ?? NextMessage();
            int? number = (m?["proposals"] as JArray)?.OfType<JObject>().Where(x => Text(x).Contains(two) || Names_(Text(x), _brand)).Select(x => (int?)x["number"]).FirstOrDefault();
            _check(number != null, "contract 3, proposals: each has a number by which my yes can name it (" + Cut(Text(m?["proposals"])) + ")");
            Tells(Number(m), "");
            Reached.Clear();
            if (number != null) Answer(Say("Yes to Brand, not to Girion."), FrontTalkUnitDoors.Agree(number.Value));
            Clock();
            _check(Came(two) != null && Came(one) == null, "lieutenant.task-over-the-card: a yes to one of two gives that one (" + ShownReached() + ")");

            // the task is taken back before I say yes
            m = Proposed();
            FrontTalk.TakeBack("keep");
            Answer(Say("Yes."), FrontTalkUnitDoors.Agree());
            Clock();
            Look();
            _check(Came(far) == null && Now == null, "lieutenant.task-taken-back: a yes to a proposal of a task I have taken back since gives nothing (" + ShownReached() + ")");
        }

        /// <summary>Does something for this lord and place still wait for my yes, as the task's message says it?</summary>
        private static bool StillWaits(JObject m, Hero h, Settlement p) => (m?["proposals"] as JArray ?? new JArray()).Any(x => Names_(Text(x), h) && Place_(Text(x), p));

        /// <summary>
        /// My lieutenant writes the very order the task has proposed into its own answer to words I typed after it was shown (same lord, verb and place): that is my yes to the proposal, given once and as the
        /// task's, and its lord stays. Whatever differs in one of the three is an order of mine and takes him out.
        /// </summary>
        private void WrittenOut()
        {
            int Of(string lord, string verb, string at, out AgentChannel.AgentOrder last) { List<AgentChannel.AgentOrder> l = Reached.Where(a => (a.Lord == lord || a.Lord == Names.Hero(_who[lord])) && a.Do == verb && (a.At == at || a.At == Names.Settlement(_places.First(p => p.StringId == at)))).ToList(); last = l.LastOrDefault(); return l.Count; }
            void Proposed(params (string lord, string verb, string more)[] orders)
            {
                Anew();
                Runs();
                Tells(Number(NextMessage()), Gives(orders.Select(o => Order(o.lord, o.verb, "castle_far", out string _, o.more))));
                Clock();
                Look();
                JObject m = Out() ?? NextMessage();
                Tells(Number(m), "");
                Look();
                Reached.Clear();
            }
            string How(int n, AgentChannel.AgentOrder a) => n + " times" + (a == null ? "" : ", Front " + a.Front + ", Of " + a.Of) + "; " + State();

            foreach (bool byName in new[] { false, true })
            {
                Proposed(("lord_girion", "goto", null));
                int yes = Say("Yes, Girion to Fornost.");
                Answer(yes, Gives(byName ? Order("Girion", "goto", "Fornost", out string _) : Order("lord_girion", "goto", "castle_far", out string _)));
                Clock();
                Look();
                int n = Of("lord_girion", "goto", "castle_far", out AgentChannel.AgentOrder a);
                _check(n == 1 && a.Front && OrderRules.ChatOf(a.Of) == yes, "contract 3, agree: the proposed order written out in my lieutenant's answer" + (byName ? " by names" : "") + " counts as my yes to it: given once, as the task's, of #" + yes + " (" + How(n, a) + ")");
                _check(Now != null && Now.Lords.Contains("lord_girion"), "lieutenant.task-mine-wins: its lord stays with the task then" + (byName ? ", also when named by name" : "") + " (" + State() + ")");
                Reached.Clear();
                Answer(Say("Yes."), FrontTalkUnitDoors.Agree());
                Clock();
                n = Of("lord_girion", "goto", "castle_far", out a);
                _check(n == 0, "contract 3, agree: it has been given, so a yes afterwards doesn't give it again (" + How(n, a) + ")");
                // and written out once more it is an order of mine like any other
                Answer(Say("Girion to Fornost, I said."), Gives(Order("lord_girion", "goto", "castle_far", out string _)));
                Clock();
                Look();
                n = Of("lord_girion", "goto", "castle_far", out a);
                _check(n == 1 && !a.Front && Now != null && !Now.Lords.Contains("lord_girion"), "lieutenant.task-mine-wins: the proposal has been given; the same order once more is mine, and he leaves (" + How(n, a) + ")");
            }

            foreach ((string what, string lord, string verb, string at) in new[] { ("another place", "lord_girion", "goto", "town_dale"), ("another verb", "lord_girion", "defend", "castle_far"), ("another lord", "lord_brand", "goto", "castle_far") })
            {
                Proposed(("lord_girion", "goto", null));
                Answer(Say("Do it so."), Gives(Order(lord, verb, at, out string _)));
                Clock();
                Look();
                int n = Of(lord, verb, at, out AgentChannel.AgentOrder a);
                _check(n == 1 && !a.Front && Now != null && !Now.Lords.Contains(lord), "lieutenant.task-mine-wins: " + what + " than the task proposed is an order of mine, and he leaves (" + How(n, a) + ")");
                if (lord == "lord_brand") _check(Now != null && Now.Lords.Contains("lord_girion") && StillWaits(Out() ?? NextMessage(), _girion, _far), "contract 3, agree: and what it proposed for Girion still waits (" + State() + ")");
            }

            // words I wrote before it was shown, and a watch's wake
            Anew();
            Runs();
            JObject front = NextMessage();
            int early = Say("Girion shall ride to Fornost.");
            Tells(Number(front), Gives(new[] { Order("lord_girion", "goto", "castle_far", out string _) }));
            Look();
            Reached.Clear();
            Answer(early, Gives(Order("lord_girion", "goto", "castle_far", out string _)));
            Clock();
            Look();
            int c = Of("lord_girion", "goto", "castle_far", out AgentChannel.AgentOrder b);
            _check(c == 1 && !b.Front && Now != null && !Now.Lords.Contains("lord_girion"), "lieutenant.task-mine-wins: I had written it before the task proposed the same: that is my own order, and he leaves (" + How(c, b) + ")");
            Proposed(("lord_girion", "goto", null));
            Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"gate\": orcs come.") }, null);
            Answer(Number(Letter()), Gives(Order("lord_girion", "goto", "castle_far", out string _)));
            Clock();
            Look();
            c = Of("lord_girion", "goto", "castle_far", out b);
            _check(c == 0 && Now != null && Now.Lords.Contains("lord_girion"), "lieutenant.only-on-word: a watch wakes my lieutenant and it writes that order: nothing is given, and he stays (" + How(c, b) + ")");

            // with what comes next: the same chain is the same order
            Proposed(("lord_girion", "goto", "\"then\": {\"do\": \"defend\", \"at\": \"castle_far\"}"));
            Answer(Say("Yes, and he stays there."), Gives(Order("lord_girion", "goto", "castle_far", out string _, "\"then\": {\"do\": \"defend\", \"at\": \"castle_far\"}")));
            Clock();
            Look();
            c = Of("lord_girion", "goto", "castle_far", out b);
            _check(c == 1 && b.Front && b.Then != null && Now != null && Now.Lords.Contains("lord_girion"), "contract 3, agree: written out with the same next order (then) it is given once, whole, and he stays (" + How(c, b) + ")");
            // hidden in another order's next one it is no yes: whatever becomes of it, nothing is given twice and the proposal isn't used up by half
            Proposed(("lord_girion", "goto", null));
            Answer(Say("Beorn goes to Fornost."), Gives(Order("lord_beorn", "goto", "castle_far", out string _)));
            Clock();
            Look();
            _check(StillWaits(Out() ?? NextMessage(), _girion, _far) && Of("lord_girion", "goto", "castle_far", out _) == 0, "contract 3, agree: an order of mine for Beorn to the same place leaves the proposal for Girion as it is (" + ShownReached() + ")");
        }

        /// <summary>Gold of mine that the task proposes goes my lieutenant's own way after my yes, with its limits, never as an order of the task.</summary>
        private void GoldProposed()
        {
            foreach (string how in new[] { "typed", "from a file", "more than my purse may give" })
            {
                Anew();
                Runs();
                _me.Gold = 60000;
                _girion.Gold = 1000;
                int amount = how == "more than my purse may give" ? 70000 : 5000;
                Tells(Number(NextMessage()), Gives(new[] { Order("ruler", "gift", null, out string gift, "\"target\": \"lord_girion\", \"amount\": " + amount + ", \"keep\": 10000") }));
                Clock();
                Look();
                Tells(Number(Out() ?? NextMessage()), "");
                bool none = _me.Gold == 60000;
                Reached.Clear();
                Answer(Say("Yes, give it to him.", fromFile: how == "from a file"), FrontTalkUnitDoors.Agree());
                Clock();
                Look();
                long gave = 60000 - _me.Gold, got = _girion.Gold - 1000;
                List<AgentChannel.AgentOrder> gifts = Reached.Where(a => a.Do == "gift").ToList();
                if (how == "typed") _check(none && gave == 5000 && got == 5000 && gifts.Count == 1 && !gifts[0].Front, "lieutenant.task-never: the task proposes 5,000 of my gold for Girion: only my yes gives it, once, as my lieutenant's gifts go, not as an order of the task's (" + gave + " left my purse, " + got + " came to him; " + ShownReached() + ")");
                else if (how == "from a file") _check(gave == 0 && got == 0, "gold.who-gives: a yes out of a file gives none of my gold (" + gave + ")");
                else _check(_me.Gold >= 10000 && gifts.All(a => !a.Front), "gold.keep: a yes to more than my purse may give leaves in it what has to stay (" + _me.Gold + " of 60,000 left; " + ShownReached() + ")");
                _check(Now != null && Now.Lords.Count == 4, "lieutenant.task-mine-wins: gold for a lord takes nobody off the card (" + how + "; " + State() + ")");
            }
        }

        /// <summary>The numbers of what waits for my yes, as the task's message has them, by the lord they are for.</summary>
        private Dictionary<string, int> NumbersIn(JObject m)
        {
            var all = new Dictionary<string, int>();
            foreach (JObject x in (m?["proposals"] as JArray ?? new JArray()).OfType<JObject>())
                foreach (Hero h in new[] { _girion, _brand, _beorn, _dain }) if (Names_(Text(x), h) && x["number"] != null) all[h.StringId] = (int)x["number"];
            return all;
        }

        /// <summary>The task proposes that each of these goes to Fornost, beyond its card. The message after it, which is answered with nothing.</summary>
        private JObject ProposesFar(out string[] marks, params Hero[] who)
        {
            var orders = new List<string>();
            var all = new List<string>();
            foreach (Hero h in who) { orders.Add(Order(h.StringId, "goto", "castle_far", out string mark)); all.Add(mark); }
            marks = all.ToArray();
            Tells(Number(Out() ?? NextMessage()), Gives(orders));
            Clock();
            Look();
            JObject m = Out() ?? NextMessage();
            Tells(Number(m), "");
            Look();
            Reached.Clear();
            return m;
        }

        /// <summary>A watch of my lieutenant's wakes it, I have said nothing, and this is what it answers.</summary>
        private void WatchAnswers(string rest)
        {
            Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"gate\": orcs come.") }, null);
            Answer(Number(Letter()), rest);
            Look();
        }

        /// <summary>I say no to what the task proposed: it is gone, a later yes without numbers doesn't give it, and the task is told.</summary>
        private void MyNo()
        {
            // one of three
            Anew();
            Runs();
            JObject m = ProposesFar(out string[] marks, _girion, _brand, _beorn);
            Dictionary<string, int> n = NumbersIn(m);
            _check(n.Count == 3 && n.Values.Distinct().Count() == 3, "contract 3, proposals: three wait, each with a number of its own (" + string.Join(", ", n.Select(x => x.Key + " " + x.Value)) + ")");
            if (n.Count < 3) return;
            Answer(Say("Not Girion."), FrontTalkUnitDoors.Refuse(n["lord_girion"]));
            Look();
            Clock();
            _check(marks.All(x => Came(x) == null), "contract 3, refuse: a no gives nothing (" + ShownReached() + ")");
            m = Out() ?? NextMessage();
            string heard = Text(m?["words"]) + Text(m?["news"]) + Text(m?["orders"]);
            _check(Names_(heard, _girion) || Regex.IsMatch(heard, @"(?<!\d)" + n["lord_girion"] + @"(?!\d)"), "contract 3, refuse: the task is told of my no (" + Cut(heard, 500) + ")");
            _check(!NumbersIn(m).ContainsKey("lord_girion") && NumbersIn(m).Count == 2, "contract 3, refuse: what I refused waits no more, the two others do (" + Cut(Text(m?["proposals"])) + ")");
            Tells(Number(m), "");
            Answer(Say("The rest, yes."), FrontTalkUnitDoors.Agree());
            Clock();
            Look();
            _check(Came(marks[0]) == null && Came(marks[1]) != null && Came(marks[2]) != null, "contract 3, refuse: a yes without numbers gives the two others, never the one I refused (" + ShownReached() + ")");
            _check(Now != null && Now.Lords.Count == 4, "lieutenant.task-mine-wins: a no takes nobody off the card (" + State() + ")");
            // the same proposed again is a new proposal
            m = ProposesFar(out marks, _girion);
            int again = NumbersIn(m).TryGetValue("lord_girion", out int number) ? number : -1;
            _check(again > n.Values.Max(), "contract 3, refuse: the same order proposed again is a new proposal with a new number (" + again + " after " + n["lord_girion"] + ")");
            Answer(Say("Now yes."), FrontTalkUnitDoors.Agree(n["lord_girion"]));
            Clock();
            _check(Came(marks[0]) == null, "contract 3, agree: a yes to the old number, which is gone, gives nothing (" + ShownReached() + ")");
            Answer(Say("Now yes, I mean."), FrontTalkUnitDoors.Agree(again));
            Clock();
            _check(Came(marks[0]) != null, "contract 3, agree: a yes to the new one gives it (" + ShownReached() + ")");

            // numbers that aren't there
            Anew();
            Runs();
            m = ProposesFar(out marks, _girion, _brand);
            Answer(Say("No to that."), FrontTalkUnitDoors.Refuse(999));
            Answer(Say("No to that."), FrontTalkUnitDoors.Refuse(0, -3));
            Look();
            m = Out() ?? NextMessage();
            _check(NumbersIn(m).Count == 2 && Now != null, "contract 3, refuse: a no to numbers that don't exist takes nothing away (" + Cut(Text(m?["proposals"])) + ")");
            Tells(Number(m), "");
            // all of them
            Answer(Say("No to all."), FrontTalkUnitDoors.Refuse());
            Look();
            Answer(Say("Yes to all."), FrontTalkUnitDoors.Agree());
            Clock();
            _check(marks.All(x => Came(x) == null), "contract 3, refuse: a no without numbers is a no to all that wait: a yes afterwards gives nothing (" + ShownReached() + ")");

            // no and yes in one answer: my lieutenant writes out the one and refuses the other
            Anew();
            Runs();
            m = ProposesFar(out marks, _girion, _brand);
            n = NumbersIn(m);
            Answer(Say("Brand may go, Girion not."), Gives(Order("lord_brand", "goto", "castle_far", out string _)) + ", " + FrontTalkUnitDoors.Refuse(n.TryGetValue("lord_girion", out int g) ? g : 0));
            Clock();
            Look();
            _check(Reached.Count(a => a.Lord == "lord_brand" && a.Front) == 1 && !Reached.Any(a => a.Lord == "lord_girion") && Now != null && Now.Lords.Contains("lord_brand") && Now.Lords.Contains("lord_girion"), "contract 3, refuse: a yes and a no in the same answer each do what they say (" + ShownReached() + "; " + State() + ")");
            Answer(Say("Yes."), FrontTalkUnitDoors.Agree());
            Clock();
            _check(!Reached.Any(a => a.Lord == "lord_girion"), "contract 3, refuse: and the no stays one (" + ShownReached() + ")");

            // like a yes, a no counts only for words I typed after the proposal stood in the window
            foreach (string how in new[] { "words from a file", "words out of a battle", "words I wrote before it was shown" })
            {
                Anew();
                Runs();
                if (how.Contains("before"))
                {
                    m = NextMessage();
                    int early = Say("No to whatever comes.");
                    Tells(Number(m), Gives(new[] { Order("lord_girion", "goto", "castle_far", out marks[0]) }));
                    Look();
                    Answer(early, FrontTalkUnitDoors.Refuse());
                }
                else
                {
                    ProposesFar(out marks, _girion);
                    Answer(Say("No to that.", how.Contains("file"), how.Contains("battle")), FrontTalkUnitDoors.Refuse());
                }
                Reached.Clear();
                Answer(Say("Yes to what waits."), FrontTalkUnitDoors.Agree());
                Clock();
                _check(Came(marks[0]) != null, "contract 3, refuse: " + how + ": that is no no of mine: the proposal still waits, and my yes gives it (" + ShownReached() + ")");
            }

            // over a save and a load
            Anew();
            Runs();
            m = ProposesFar(out marks, _girion, _brand);
            n = NumbersIn(m);
            Answer(Say("Not Girion."), FrontTalkUnitDoors.Refuse(n.TryGetValue("lord_girion", out g) ? g : 0));
            Loaded(Saved());
            Look();
            Reached.Clear();
            Answer(Say("Yes to what waits."), FrontTalkUnitDoors.Agree());
            Clock();
            _check(!Reached.Any(a => a.Lord == "lord_girion") && Reached.Count(a => a.Lord == "lord_brand") == 1, "contract 3, refuse: my no holds over a save and a load, and what still waited waits there too (" + ShownReached() + ")");

            // a later proposal takes an earlier one's place only for the same lord
            Anew();
            Runs();
            _me.Gold = 60000;
            Tells(Number(Out() ?? NextMessage()), Gives(new[] { Order("lord_girion", "goto", "castle_far", out string first), Order("lord_brand", "goto", "castle_far", out string brands), Order("ruler", "gift", null, out string gold, "\"target\": \"lord_girion\", \"amount\": 1000") }));
            Look();
            Tells(Number(Out() ?? NextMessage()), Gives(new[] { Order("lord_girion", "defend", "castle_far", out string later) }));
            Look();
            Tells(Number(Out() ?? NextMessage()), "");
            Reached.Clear();
            Answer(Say("Yes to all that waits."), FrontTalkUnitDoors.Agree());
            Clock();
            Look();
            _check(Came(later) != null && Came(first) == null, "contract 3, proposals: a later one for the same lord takes the place of the earlier (" + ShownReached() + ")");
            _check(Came(brands) != null && _me.Gold == 59000, "contract 3, proposals: but not of another lord's, nor of a gift (" + ShownReached() + "; " + (60000 - _me.Gold) + " of my gold went)");
        }

        /// <summary>Only the very same order in my lieutenant's answer is my yes to the task's proposal: the order of its fields and how a number is written don't matter, any other difference makes it mine.</summary>
        private void VerySame()
        {
            const string so = "\"stay_hours\": 4, \"settings\": {\"strike_below\": 0.75}";
            foreach ((string what, string order, bool same) in new[]
            {
                ("its fields in another order, 4.0 for 4 and 0.750 for 0.75", "{\"settings\": {\"strike_below\": 0.750}, \"stay_hours\": 4.0, \"at\": \"castle_far\", \"do\": \"defend\", \"why\": \"as proposed\", \"lord\": \"lord_girion\"}", true),
                ("another number", "{\"lord\": \"lord_girion\", \"do\": \"defend\", \"at\": \"castle_far\", \"stay_hours\": 5, \"settings\": {\"strike_below\": 0.75}}", false),
                ("another number among the settings", "{\"lord\": \"lord_girion\", \"do\": \"defend\", \"at\": \"castle_far\", \"stay_hours\": 4, \"settings\": {\"strike_below\": 0.5}}", false),
                ("another lord beside him", "{\"lord\": \"lord_girion\", \"do\": \"defend\", \"at\": \"castle_far\", \"stay_hours\": 4, \"settings\": {\"strike_below\": 0.75}, \"lords\": [\"lord_elf\"]}", false),
                ("something to follow it", "{\"lord\": \"lord_girion\", \"do\": \"defend\", \"at\": \"castle_far\", \"stay_hours\": 4, \"settings\": {\"strike_below\": 0.75}, \"then\": {\"do\": \"goto\", \"at\": \"town_dale\"}}", false),
            })
            {
                Anew();
                Runs();
                Tells(Number(Out() ?? NextMessage()), Gives(new[] { Order("lord_girion", "defend", "castle_far", out string _, so) }));
                Look();
                Tells(Number(Out() ?? NextMessage()), "");
                Reached.Clear();
                Answer(Say("Girion guards Fornost."), Gives(order));
                Clock();
                Look();
                AgentChannel.AgentOrder a = Reached.LastOrDefault(x => x.Lord == "lord_girion");
                _check(Reached.Count(x => x.Lord == "lord_girion") == 1 && a.Front == same && Now != null && Now.Lords.Contains("lord_girion") == same, "contract 3, agree: written out with " + what + (same ? " it is the same order and my yes to it: he stays" : " it is another order, mine, and he leaves") + " (" + ShownReached() + "; " + State() + ")");
            }
        }

        /// <summary>What I had agreed to and still waited for the clock at a save is asked for again in the loaded game. What the task had ordered itself is gone, and I am told both times.</summary>
        private void YesAtASave()
        {
            Anew();
            Runs();
            ProposesFar(out string[] marks, _girion);
            Answer(Say("Yes."), FrontTalkUnitDoors.Agree());
            Loaded(Saved());
            Reached.Clear();
            Clock();
            Look();
            _check(Came(marks[0]) == null, "lieutenant.own-game: a proposal I had said yes to and that still waited for the clock at the save isn't carried out in the loaded game by itself (" + ShownReached() + ")");
            JObject m = Out() ?? NextMessage();
            _check(StillWaits(m, _girion, _far), "contract 3, agree: it waits for my yes again there (" + Cut(Text(m?["proposals"])) + ")");
            Tells(Number(m), "");
            Answer(Say("Yes, as I said."), FrontTalkUnitDoors.Agree());
            Clock();
            _check(Came(marks[0]) != null && Now != null && Now.Lords.Contains("lord_girion"), "contract 3, agree: and my yes there gives it (" + ShownReached() + "; " + State() + ")");
            // told at the save and at the load
            Anew();
            Runs();
            Tells(Number(NextMessage()), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string _) }));
            Mark();
            CarryOn.OnSaved("orders wait", SaveMoment.Take());
            Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
            Quiet();
            Look();
            int saved = InWindow().Concat(InLog()).Count();
            double hour = _now;
            int before = _log.Count;
            Loaded(null, hour, () => CarryOn.AtLoad("orders wait", hour));
            Look();
            _check(saved > 0, "lieutenant.task-with-the-save: I save while an order of the task still waits for the clock: I am told (" + saved + " lines)");
            _check(_log.Count > before, "lieutenant.task-with-the-save: and again as I load that save (" + (_log.Count - before) + " lines)");
        }

        /// <summary>The way to the nearest castle or town of ours that can still be entered is never closed to a lord because the one that lies nearer is besieged.</summary>
        private void WayOut()
        {
            foreach (string verb in new[] { "goto", "garrison" })
            {
                Anew(edge: true);
                Runs();
                Stands(_girion, 100, 84);   // Ithil Gate is 16 away, Tharbad, just outside the area, 30
                Stands(_gothmog, 98, 98);
                Camps(_gothmog, _castle);
                Hours(1);
                Reached.Clear();
                Tells(Number(Out() ?? NextMessage()), Gives(new[] { Order("lord_girion", verb, "castle_beyond", out string flees), Order("lord_brand", verb, "castle_far", out string far) }));
                Clock();
                _check(Came(flees) != null && Came(far) == null, "lieutenant.task-where: with Ithil Gate besieged he may pull back (" + verb + ") to the nearest one that isn't, though it lies outside the area. Fornost far away stays closed (" + ShownReached() + ")");
            }
        }

        /// <summary>When every castle and town of ours is besieged, a lord may pull back to any of them, and I am told that none is free.</summary>
        private void NoneFree()
        {
            Anew();
            Runs();
            int i = 0;
            foreach (Settlement s in new[] { _castle, _town, _far }) { Stands(_orcs[i], s.Position.X, s.Position.Y); Camps(_orcs[i++], s); }
            Hours(1);
            Reached.Clear();
            JObject m = Out() ?? NextMessage();
            Mark();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "goto", "castle_far", out string flees) }));
            Clock();
            Look();
            _check(Came(flees) != null, "lieutenant.task-where: every castle and town of ours is besieged: he may pull back to any of them, for pulling back stays possible always (" + ShownReached() + ")");
            JObject next = Out() ?? NextMessage();
            _check(InWindow().Count > 0 || OrderOf(next, _girion).Length > 0, "lieutenant.task-where: and it is told that none is free (" + Cut(string.Join(" / ", InWindow())) + " | " + Cut(OrderOf(next, _girion)) + ")");
        }

        /// <summary>What I order after I took the task back counts for more than the way home of its lords. "As you see fit", said to one of them, is an order of mine too.</summary>
        private void AfterItsEnd()
        {
            foreach (string how in new[] { "through my lieutenant", "in the panel", "called into my army" })
            {
                Anew();
                Runs();
                FrontTalk.TakeBack("guard");   // the clock stands still: their guard orders wait
                PartyAIControls.PAICustomOrder mine = null;
                if (how == "in the panel") mine = InThePanel(_girion, _far);
                else if (how == "called into my army") Calls(_girion);
                else Answer(Say("Girion goes to Fornost."), Gives(Order("lord_girion", "defend", "castle_far", out string _)));
                Settle();
                bool stands = how == "in the panel" ? ReferenceEquals(Panel(_girion).Order, mine) && !Orders.Holds(_girion.PartyBelongedTo) : how == "called into my army" ? _girion.PartyBelongedTo.Army != null && !Orders.Holds(_girion.PartyBelongedTo) : GuardsAt(_girion) == "castle_far";
                _check(stands, "lieutenant.task-lords-after: I order Girion " + how + " after I took the task back: mine stands, not the way home (" + Held(_girion) + ")");
                _check(GuardsAt(_brand) == "town_dale" && GuardsAt(_beorn) == "castle_hold", "lieutenant.task-lords-after: " + how + ": the others go home all the same (" + AllHeld() + ")");
            }
            // as he sees fit, the steps my own talk with him takes
            Anew();
            Runs();
            Tells(Number(NextMessage()), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string _), Order("lord_brand", "defend", "town_dale", out string _) }));
            Clock();
            Look();
            Panel(_girion).OrderQueue.Clear();
            Panel(_girion).ClearOrder();
            TFAOMFixes.VassalOrders.Commanded.Remove("lord_girion");
            _girion.PartyBelongedTo.Ai.SetDoNotMakeNewDecisions(false);
            Look();
            PacLink.LookAtAll();
            Look();
            _check(Now != null && !Now.Lords.Contains("lord_girion") && Now.Lords.Contains("lord_brand"), "lieutenant.task-mine-wins: \"As you see fit\", said to Girion in my own talk with him, is my order too: he leaves the task (" + State() + ")");
        }

        /// <summary>The save's history and the answers left in its messages; and no task without the instructions its conversation needs.</summary>
        private void BesideTheNews()
        {
            Runs();
            JObject m = NextMessage();
            Say("How stands the war?");
            JToken mine = _letter["save_history"], its = m?["save_history"];
            _check(mine != null && its != null && JToken.DeepEquals(mine, its), "contract 3, save_history: the task's message has the save's history as my lieutenant's has it (" + Cut(Text(its)) + " | " + Cut(Text(mine)) + ")");
            _check((string)m?["realm"] == "player_k", "contract 3, realm: and the realm it is for (" + m?["realm"] + ")");
            // answers left: one fewer with each look within an hour of real time, all of them again an hour later
            var left = new List<int>();
            for (int i = 0; i < 5; i++) { Tells(Number(m), ""); m = NextMessage(); left.Add((int?)m?["answers_left"] ?? -1); }
            _check(left.All(x => x >= 0) && Enumerable.Range(1, 4).All(i => left[i] == left[i - 1] - 1), "contract 3, answers_left: with each look one answer fewer is left in the hour (" + string.Join(", ", left) + ")");
            _ahead += TimeSpan.FromMinutes(61);
            Tells(Number(m), "");
            m = NextMessage();
            int later = (int?)m?["answers_left"] ?? -1;
            _check(later > left[0], "contract 3, answers_left: an hour of real time later they are all there again (" + later + " after " + left.Last() + ")");

            // no instructions for its conversation, no task
            Anew();
            foreach (string folder in new[] { _dir, Path.Combine(_dir, "lieutenant") }) File.Delete(Path.Combine(folder, "warroom-front.md"));
            Mark();
            Answer(Say("Take over the orc front for me."), Task("card", Card()));
            Look();
            Answer(Say("Yes."), Task("begin"));
            Look();
            _check(Now == null && Out() == null, "contract 4: without warroom-front.md no task begins (" + State() + ")");
            string told = string.Join("\n", InWindow().Concat(InLog()));
            Say("And?");
            _check(Says(told + Text(_letter), "warroom-front"), "contract 4: and my lieutenant is told why, by the file's name (" + Cut(Text(_letter["front"]) + Text(_letter["notes"]) + told, 400) + ")");
        }

        /// <summary>An answer's file names the campaign and the load of the message it answers. One of another campaign or load is set aside, nothing of it carried out, and the look stays open for its own answer.</summary>
        private void WhoseAnswer()
        {
            foreach ((string what, string campaign, string load) in new[] { ("another campaign", "somewhere-else", (string)null), ("another load", null, "front-load-0"), ("another campaign and load", "somewhere-else", "front-load-0") })
            {
                Anew();
                Runs();
                JObject m = NextMessage();
                int n = Number(m);
                Mark();
                Reached.Clear();
                Tells(n, "", whole: "{\"chat\": " + n + ", \"campaign\": " + Q(campaign ?? Bridge.CampaignId) + ", \"load_id\": " + Q(load ?? Bridge.LoadId) + ", \"say\": \"From elsewhere.\", " + Gives(new[] { Order("lord_girion", "goto", "town_dale", out string foreign) }) + ", \"ended\": \"It is over.\"}");
                Clock();
                Look();
                _check(Came(foreign) == null && Now != null && !Says(Told(), "From elsewhere."), "contract 3, the task's answer: a file of " + what + " under the right number is set aside: no order, no report, no end out of it (" + ShownReached() + "; " + State() + ")");
                JObject early = Out();
                _check(early == null, "contract 3, the task's answer: " + what + ": the look stays open: nothing is asked anew for it (" + Kind(early) + ")");
                Tells(n, Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string own) }));
                Clock();
                _check(Came(own) != null, "contract 3, the task's answer: " + what + ": and its own answer, coming after it, counts (" + ShownReached() + ")");
            }
            // a file that names neither, as an older war room writes it, is taken
            Anew();
            Runs();
            int k = Number(NextMessage());
            Reached.Clear();
            Tells(k, Gives(new[] { Order("lord_girion", "goto", "town_dale", out string bare) }), "From an older war room.", named: false);
            Clock();
            Look();
            _check(Came(bare) != null && Says(Told(), "From an older war room."), "contract 3, the task's answer: a file that names no campaign and no load is taken (" + ShownReached() + ")");
        }

        /// <summary>What is no order of mine to a lord of the task, whose answer counts when two are out, and that nothing begins, changes or ends without a word of mine but by the end the task names itself.</summary>
        private void NoWordOfMine()
        {
            // gold or a wage cap of mine for a lord of the task is no order to him
            Runs();
            _me.Gold = 60000;
            Asked(Gift("ruler", "lord_girion", 5000));
            Asked("{\"lord\": \"lord_brand\", \"do\": \"wages\", \"cap\": 900}");
            Look();
            _check(Now != null && Now.Lords.Count == 4, "lieutenant.task-mine-wins: gold of mine and a wage cap are no orders to the lord: he stays with the task (" + State() + ")");

            // the answer to the older message comes while the newer one is out, then the newer one's
            Anew();
            Runs();
            JObject m = NextMessage();
            Wait(Waits + 10);
            JObject again = Out();
            Reached.Clear();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "town_dale", out string older), Order("lord_brand", "defend", "castle_hold", out string alone) }));
            Clock();
            _check(again != null && Came(older) != null && Came(alone) != null, "lieutenant.task-no-answer: the older message's answer, come while the newer one is out, is taken (" + ShownReached() + ")");
            JObject third = Out();
            _check(third == null, "contract 3, the task's answer: the newer one is still waited for, and nothing new is asked meanwhile (" + Kind(third) + ")");
            Tells(Number(again), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string newer) }));
            Clock();
            Look();
            _check(Came(newer) != null && GuardsAt(_girion) == "castle_hold", "lieutenant.task-no-answer: and the newer one's after it (" + Held(_girion) + ")");

            // the older one answered, the newer never: I am told as when none had come
            Anew();
            Runs();
            m = NextMessage();
            Wait(Waits + 10);
            again = Out();
            Tells(Number(m), "");
            Mark();
            Wait(Waits + 20);
            _check(again != null && InLog().Count == 1, "contract 3, the task's answer: the older one's answer doesn't stand for the newer's: when that never comes, one line tells me (" + InLog().Count + " lines: " + Cut(string.Join(" / ", InLog())) + ")");

            // the news the older look had is settled by its answer, what came after it isn't
            Anew();
            Runs();
            News("siege", "Dale is besieged by Gothmog.", null, "town_dale", true);
            Look();
            m = Out();
            News("battle", "Shagrat attacks Brand.", "lord_brand", null, true);
            Wait(Waits + 10);
            again = Out();
            bool had = Text(again?["news"]).Contains("Dale is besieged by Gothmog.") && Text(again?["news"]).Contains("Shagrat attacks Brand.");
            Tells(Number(m), "");
            Wait(Waits + 20);   // the newer one is never answered
            News("siege", "Ithil Gate is besieged too.", null, "castle_hold", true);
            Look();
            JObject then = Out();
            string news = Text(then?["news"]);
            _check(had && news.Contains("Shagrat attacks Brand.") && news.Contains("Ithil Gate is besieged too.") && !news.Contains("Dale is besieged by Gothmog."), "contract 3, the task's answer: the older look's answer settles the news that look had, and only that (" + Kind(then) + ": " + Cut(news) + ")");

            // nor does an answer to a refused order, which wakes my lieutenant without a word of mine as well
            foreach (string what in new[] { "begin", "change", "take_back", "refuse", "agree" })
            {
                Anew();
                string[] marks = { "none" };
                if (what == "begin") Answer(Say("Take over the orc front for me."), Task("card", Card()));
                else { Runs(); ProposesFar(out marks, _girion); }
                Asked(Order("lord_elf", "goto", "castle_nowhere", out string _));
                JObject woken = Letter();
                bool refusal = woken != null && (string)woken["kind"] == "watch" && Refused(woken).Count > 0;
                Reached.Clear();
                if (woken != null) Answer(Number(woken), what == "begin" ? Task("begin") : what == "change" ? Task("change", new JObject { ["lords"] = new JArray("lord_brand") }) : what == "refuse" ? FrontTalkUnitDoors.Refuse() : what == "agree" ? FrontTalkUnitDoors.Agree() : Task("take_back", null, "\"lords\": \"guard\""));
                Clock();
                Look();
                bool nothing = what == "begin" ? Now == null : Now != null && Now.Lords.Count == 4 && Came(marks[0]) == null;
                if (what == "change") _check(refusal && nothing, "lieutenant.task-changed: a change it writes on a refused order doesn't hold before my yes (" + State() + ")");
                if (what == "refuse") { Answer(Say("Yes to what waits."), FrontTalkUnitDoors.Agree()); Clock(); nothing &= Came(marks[0]) != null; }
                if (what == "change")
                {
                    bool shown = FrontTalk.Book.Shown != null;
                    Answer(Say("Yes."), Task("begin"));
                    Look();
                    _check(shown && Now != null && Now.Lords.SequenceEqual(new[] { "lord_brand" }), "lieutenant.task-changed: a change it writes on a refused order is shown to me, and holds by my plain yes (" + (shown ? "it was shown" : "it wasn't shown") + "; " + State() + ")");
                    continue;
                }
                _check(refusal && nothing, "contract 3: " + what + " in an answer to a refused order does nothing (" + (refusal ? "" : "no refusal woke it; ") + State() + "; " + ShownReached() + ")");
            }

            // an answer to a watch's wake ends nothing, changes nothing and settles no proposal
            foreach (string what in new[] { "take_back", "refuse", "agree" })
            {
                Anew();
                Runs();
                ProposesFar(out string[] marks, _girion);
                WatchAnswers(what == "refuse" ? FrontTalkUnitDoors.Refuse() : what == "agree" ? FrontTalkUnitDoors.Agree() : Task("take_back", null, "\"lords\": \"guard\""));
                Clock();
                bool nothing = Now != null && Came(marks[0]) == null;
                Reached.Clear();
                Answer(Say("Yes to what waits."), FrontTalkUnitDoors.Agree());
                Clock();
                _check(nothing && Came(marks[0]) != null, "lieutenant.only-on-word: " + what + " in an answer to a watch's wake doesn't count: the task runs and its proposal still waits (" + State() + "; " + ShownReached() + ")");
            }
            // the end the task names itself needs no word of mine
            m = Out() ?? NextMessage();
            Tells(Number(m), "\"ended\": \"Minas Morgul is ours.\"", "The vale is ours.");
            Look();
            _check(Now == null, "lieutenant.task-ends: the end the task names itself needs no word of mine (" + State() + ")");

            // a due report is asked for at its hour
            Anew();
            HandOver();
            double from = _now, due = double.NaN;
            Tells(Number(_first), "", "The front is taken over.");
            for (int h = 1; h <= 60 && double.IsNaN(due); h++)
            {
                At(from + h);
                Look();
                if (!(Out() is JObject o)) continue;
                if ((bool?)o["report_due"] == true) due = h;
                Tells(Number(o), "");
            }
            _check(due == 48, "lieutenant.task-reports: with a report every two days it is asked for in the hour it is due (after " + due + " hours)");

            // the end, with my next words once
            Anew();
            Runs();
            m = NextMessage();
            Tells(Number(m), "\"ended\": \"Minas Morgul is ours.\"", "The vale is ours.");
            Look();
            int n = Say("How stands the war?");
            string heard = Text(_letter["front"]);
            Answer(n);
            Say("And the harvest?");
            _check(heard.Contains("Minas Morgul is ours") && _letter["front"] == null, "contract 3, front: after the task's end it stands in my lieutenant's next message once more, with why, and then there is no word of a task any more (" + Cut(heard) + ", then " + (_letter["front"] == null ? "nothing" : Cut(Text(_letter["front"]))) + ")");
        }

        /// <summary>Orders of the task and of mine for four lords, in any order, with the clock standing or running: he whom I ordered last by my own hand does what I said and stands on no card until I put him there.</summary>
        private void MineByChance()
        {
            var r = new Random(77);
            Hero[] four = { _girion, _brand, _beorn, _dain };
            string[] at = { "castle_hold", "town_dale", "village_bree" };
            int walks = 24, wrong = 0, mines = 0, its = 0;
            string first = null;
            for (int w = 0; w < walks; w++)
            {
                Anew();
                four = new[] { _girion, _brand, _beorn, _dain };
                Runs();
                var mine = new Dictionary<Hero, Func<string>>();   // what must be so for a lord I ordered; null when it is
                var did = new List<string>();
                for (int step = 0; step < 14; step++)
                {
                    if (mine.Count == 4) break;                    // no lord is left to it
                    Hero h = four[r.Next(4)];
                    int k = r.Next(10);
                    string place = at[r.Next(3)];
                    if (k < 5)
                    {
                        JObject m = Out() ?? NextMessage();
                        Reached.Clear();
                        if (m == null) { wrong++; first = first ?? "no message: " + string.Join("; ", did); break; }
                        Tells(Number(m), Gives(new[] { Order(h.StringId, "defend", place, out string mark) }));
                        did.Add("the task orders " + h.StringId + " to " + place);
                        if (r.Next(3) > 0) { Clock(); did.Add("the clock runs"); if (!mine.ContainsKey(h)) { its++; if (Came(mark) == null) { wrong++; first = first ?? "not given: " + string.Join("; ", did); } } }
                    }
                    else if (mine.ContainsKey(h)) continue;
                    else if (k < 7)
                    {
                        int n = Say("He goes elsewhere.");
                        Answer(n, Gives(Order(h.StringId, "defend", place, out string _)));
                        mine[h] = () => { string g = GuardsAt(h); return g == place ? null : h.StringId + " stands at " + (g ?? "nothing") + ", not at " + place; };
                        mines++;
                        did.Add("I order " + h.StringId + " to " + place + " through my lieutenant");
                    }
                    else if (k < 9)
                    {
                        PartyAIControls.PAICustomOrder o = InThePanel(h, _far);
                        mine[h] = () => ReferenceEquals(Panel(h).Order, o) && !Orders.Holds(h.PartyBelongedTo) ? null : h.StringId + " doesn't follow the panel, " + Held(h);
                        mines++;
                        did.Add("I order " + h.StringId + " in the panel");
                    }
                    else
                    {
                        Calls(h);
                        mine[h] = () => h.PartyBelongedTo.Army != null && !Orders.Holds(h.PartyBelongedTo) ? null : h.StringId + " isn't in my army, " + Held(h);
                        mines++;
                        did.Add("I call " + h.StringId + " to my army");
                    }
                    if (r.Next(3) == 0) { Look(); did.Add("a frame"); }
                }
                Clock();
                PacLink.LookAtAll();
                Look();
                Clock();
                Look();
                foreach (KeyValuePair<Hero, Func<string>> x in mine)
                {
                    string no = x.Value() ?? (Now != null && Now.Lords.Contains(x.Key.StringId) ? x.Key.StringId + " still stands on the card" : null);
                    if (no != null) { wrong++; first = first ?? no + ": " + string.Join("; ", did); }
                }
                if (mine.Count < 4 && Now == null) { wrong++; first = first ?? "the task is gone: " + string.Join("; ", did); }
            }
            _check(wrong == 0 && mines > 60 && its > 40, "lieutenant.task-never-over-mine, " + walks + " walks by chance: " + mines + " orders of mine stand, whatever the task orders before or after (" + its + " of its own were due and given; " + wrong + " wrong; " + (first ?? "none") + ")");
        }

        // ---------- taking it back ----------

        /// <summary>No task runs any more: no line, no order, no message.</summary>
        private void Over(string id, string how)
        {
            Look();
            var vm = new LieutenantVM();
            vm.Refresh();
            _check(Now == null && FrontTalk.Line() == null && !vm.HasFront, id + ": " + how + ": no task runs any more, and the window has no line of one (" + State() + ", " + FrontTalk.Line() + ")");
        }

        private void BackByButton()
        {
            int n = Runs();
            var vm = new LieutenantVM();
            vm.Refresh();
            vm.ExecuteFront();
            Mark();
            vm.ExecuteTakeBack();
            if (Now != null)
            {
                // it asks once: a second click counts from half a second on
                vm.ExecuteTakeBack();
                bool still = Now != null;
                _ahead += TimeSpan.FromSeconds(1);
                vm.ExecuteTakeBack();
                _check(still, "contract 3, ExecuteTakeBack: two clicks in one moment don't take it back, the second counts half a second after the first (" + State() + ")");
            }
            vm.Refresh();
            _check(!vm.HasFront && !vm.FrontCardShown, "lieutenant.task-seen: taken back by the button on the card, line and card are gone from the window (" + vm.HasFront + ", " + vm.FrontCardShown + ")");
            Over("lieutenant.task-taken-back", "by the button on its card");
            Out();
            News("siege", "Dale is besieged.", null, "town_dale", true);
            Look();
            Wait(2 * Waits + 40);
            At(_now + 100);
            Look();
            JObject m = Out();
            _check(m == null, "lieutenant.task-taken-back: from then on nothing goes to it, whatever happens at the front (" + Kind(m) + ")");
            Reached.Clear();
            Tells(n + 1, Gives(new[] { Order("lord_girion", "goto", "town_dale", out string mark) }));
            Tells(n, Gives(new[] { Order("lord_girion", "goto", "town_dale", out string mark2) }));
            Clock();
            _check(Came(mark) == null && Came(mark2) == null, "lieutenant.task-taken-back: from then on it gives no order (" + ShownReached() + ")");
            vm.ExecuteTakeBack();
            _ahead += TimeSpan.FromSeconds(1);
            vm.ExecuteTakeBack();
            FrontTalk.TakeBack("guard");
            Look();
            _check(Now == null, "contract 3, TakeBack: once more, with no task there, it does nothing (" + State() + ")");
            // a new one can be handed over
            JObject again = HandOver();
            _check(Now != null && again != null && Number(again) > n, "contract 3, begin: afterwards a new task can begin, with a number of its own (" + State() + ", " + Kind(again) + ")");
        }

        private void BackInWords()
        {
            foreach (string lords in new[] { "guard", "keep", "free", null })
            {
                Anew();
                Runs();
                JObject m = NextMessage();
                Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "town_dale", out string mark), Order("lord_brand", "patrol", "village_bree", out string roams) }));
                Clock();
                string before = Held(_girion) + "; " + Held(_brand);
                int n = Say("I take the front back.");
                Answer(n, Task("take_back", null, lords == null ? null : "\"lords\": \"" + lords + "\""));
                Over("lieutenant.task-taken-back", "in words, the lords: " + (lords ?? "nothing said"));
                Settle();
                string after = Held(_girion) + "; " + Held(_brand);
                if (lords == "keep") _check(after == before && Held(_beorn) == "no order", "contract 3, take_back: with \"keep\" its lords go on by their orders (" + before + "; then " + after + "; Beorn: " + Held(_beorn) + ")");
                else if (lords == "free") _check(new[] { _girion, _brand, _beorn, _dain }.All(h => !Orders.Holds(h.PartyBelongedTo)), "contract 3, take_back: with \"free\" no order of ours holds them any more (" + AllHeld() + ")");
                else _check(new[] { _girion, _brand, _beorn, _dain }.All(h => GuardsAt(h) != null), "lieutenant.task-lords-after: " + (lords == null ? "when my words say nothing of them" : "with \"guard\"") + ", its lords stand guard (" + AllHeld() + ")");
            }
        }

        private void BackOnTheWay()
        {
            foreach (string how in new[] { "in words", "by the button" })
            {
                void Back() { if (how == "in words") Answer(Say("I take the front back."), Task("take_back", null, "\"lords\": \"keep\"")); else FrontTalk.TakeBack("keep"); }
                // the answer comes afterwards
                Anew();
                Runs();
                JObject m = NextMessage();
                Back();
                Mark();
                Reached.Clear();
                Tells(Number(m), Gives(new[] { Order("lord_girion", "goto", "town_dale", out string late), Order("lord_elf", "goto", "town_dale", out string over) }) + ", \"ask\": \"May I take Cirith Ungol?\"", "All is well.");
                Clock();
                Look();
                _check(Came(late) == null && Came(over) == null, "lieutenant.task-taken-back: " + how + ": an answer still on its way gives no order (" + ShownReached() + ")");
                _check(!Says(Told(), "Thranduil", "lord_elf", "Cirith Ungol"), "lieutenant.task-taken-back: " + how + ": nor a proposal or a question (" + Cut(string.Join(" / ", InWindow())) + ")");
                // half of an answer is carried out, the rest waits for the clock
                Anew();
                Runs();
                m = NextMessage();
                Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string one), Order("lord_brand", "defend", "town_dale", out string two), Order("lord_beorn", "defend", "castle_hold", out string three) }));
                Reached.Clear();
                Background.DrainToMain(1);
                Quiet();
                int half = new[] { one, two, three }.Count(x => Came(x) != null);
                Back();
                Clock();
                Look();
                Clock();
                int all = new[] { one, two, three }.Count(x => Came(x) != null);
                _check(half == 1 && all == 1, "lieutenant.task-taken-back: " + how + ", with one of three orders carried out: the two that waited aren't given (" + half + " before, " + all + " after)");
                // nothing of it comes back with the next one
                HandOver();
                Tells(Number(_first), "");
                Clock();
                all = new[] { one, two, three }.Count(x => Came(x) != null);
                _check(Now != null && all == 1, "lieutenant.task-taken-back: " + how + ": nor when another task begins (" + all + "; " + State() + ")");
            }
            // orders of the old task still wait for the clock as a new one begins
            Anew();
            Runs();
            JObject last = NextMessage();
            Tells(Number(last), Gives(new[] { Order("lord_girion", "goto", "town_dale", out string waited) }));
            FrontTalk.TakeBack("keep");
            HandOver();
            Reached.Clear();
            Clock();
            _check(Came(waited) == null && Now != null, "lieutenant.task-taken-back: an order of the task I took back that still waited isn't given when a new one has begun meanwhile (" + ShownReached() + ")");
            // an answer to the old task while a new one runs
            Anew();
            Runs();
            JObject old = NextMessage();
            FrontTalk.TakeBack("keep");
            HandOver();
            Reached.Clear();
            Tells(Number(old), Gives(new[] { Order("lord_girion", "goto", "town_dale", out string stale) }));
            Clock();
            _check(Came(stale) == null && Now != null, "lieutenant.task-taken-back: an answer to the task I took back gives nothing while a new one runs (" + ShownReached() + ")");
        }

        private void BackTheLords()
        {
            // Girion and Beorn stand nearest to Ithil Gate, Brand and Dain to Dale; Beorn besieges, Brand guards Bree and Dain has nothing to do
            Runs();
            JObject m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_beorn", "besiege", "castle_morgul", out string mark), Order("lord_girion", "goto", "town_dale", out string mark2) }));
            Clock();
            Camps(_beorn, _morgul);
            _check(Held(_beorn).StartsWith("besiege", StringComparison.Ordinal), "contract 3, for these checks: Beorn besieges by an order of the task (" + Held(_beorn) + ")");
            FrontTalk.TakeBack("guard");
            Settle();
            bool lifts = !Held(_beorn).StartsWith("besiege", StringComparison.Ordinal);
            _check(lifts, "lieutenant.task-lords-after: one who besieges lifts his siege (" + Held(_beorn) + ")");
            Camps(_beorn, null);
            _morgul.SiegeEvent = null;
            Settle();
            _check(GuardsAt(_beorn) == "castle_hold", "lieutenant.task-lords-after: and guards the nearest holding of ours that would hold, Ithil Gate (" + Held(_beorn) + ")");
            _check(GuardsAt(_girion) == "castle_hold" && GuardsAt(_brand) == "town_dale" && GuardsAt(_dain) == "town_dale", "lieutenant.task-lords-after: each of the others goes into the nearest castle or town of ours and guards it: Girion Ithil Gate, Brand and Dain Dale (" + AllHeld() + ")");

            // the nearest is besieged
            Anew();
            Runs();
            Camps(_gothmog, _castle);
            Hours(1);
            FrontTalk.TakeBack("guard");
            Settle();
            _check(GuardsAt(_girion) == "town_dale" && GuardsAt(_beorn) == "town_dale", "lieutenant.task-lords-after: with Ithil Gate besieged, they go to the next one, Dale (" + AllHeld() + ")");

            // one who guards stays there
            Anew();
            Runs();
            m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "town_dale", out mark) }));
            Clock();
            bool there = GuardsAt(_girion) == "town_dale";
            FrontTalk.TakeBack("guard");
            Settle();
            _check(there && GuardsAt(_girion) == "town_dale", "lieutenant.task-lords-after: one who guards a place of ours stays there, though another is nearer (" + Held(_girion) + ")");

            // one in a fight
            Anew();
            Runs();
            m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_dain", "goto", "castle_hold", out mark) }));
            Clock();
            Fights(_dain, true);
            FrontTalk.TakeBack("guard");
            Settle();
            Fights(_dain, false);
            Settle();
            _check(GuardsAt(_dain) == "town_dale", "lieutenant.task-lords-after: one in a fight goes on guard after it (" + Held(_dain) + ")");

            // I had ordered one myself before: he is none of its lords any more
            Anew();
            Runs();
            PartyAIControls.PAICustomOrder hand = InThePanel(_brand, _far);
            Asked(Order("lord_girion", "defend", "village_bree", out mark));
            Look();
            FrontTalk.TakeBack("guard");
            Settle();
            _check(ReferenceEquals(Panel(_brand).Order, hand) && !Orders.Holds(_brand.PartyBelongedTo) && GuardsAt(_girion) == "village_bree", "lieutenant.task-mine-wins: those I had ordered myself aren't sent on guard: mine stand (Brand: " + (Panel(_brand).Order?.Target as Settlement)?.StringId + ", " + Held(_brand) + "; Girion: " + Held(_girion) + ")");
            // ordered in the panel in the very moment before
            Anew();
            Runs();
            hand = InThePanel(_brand, _far);
            FrontTalk.TakeBack("guard");
            Settle();
            _check(ReferenceEquals(Panel(_brand).Order, hand) && !Orders.Holds(_brand.PartyBelongedTo), "lieutenant.task-mine-wins: also when I gave him that order the moment before, with no frame between (" + (Panel(_brand).Order?.Target as Settlement)?.StringId + ", " + Held(_brand) + ")");

            // one taken, one dead, one without a party: the others are seen to
            Anew();
            Runs();
            Captured(_girion);
            LosesParty(_brand);
            FrontTalk.TakeBack("guard");
            Settle();
            _check(GuardsAt(_beorn) == "castle_hold" && GuardsAt(_dain) == "town_dale", "lieutenant.task-lords-after: with one lord taken and one without a party the others go on guard all the same (" + AllHeld() + ")");
            // my other lords stay as they were
            _check(Held(_elf) == "no order" && Held(_cousin) == "no order", "lieutenant.task-lords-after: lords who weren't on the card aren't touched (Thranduil: " + Held(_elf) + ", Halbarad: " + Held(_cousin) + ")");
        }

        /// <summary>Taken back at any moment of some walks: no order of the task reaches the game from then on.</summary>
        private void BackByChance()
        {
            var r = new Random(4711);
            int walks = 30, after = 0, before = 0, wrong = 0;
            string first = null;
            for (int w = 0; w < walks; w++)
            {
                Anew();
                Runs();
                var asked = new List<int>();
                var did = new List<string>();
                int end = r.Next(1, 9);
                bool over = false;
                for (int step = 0; step < 14; step++)
                {
                    if (step == end)
                    {
                        string how = new[] { "guard", "keep", "free" }[r.Next(3)];
                        if (r.Next(2) == 0) FrontTalk.TakeBack(how); else Answer(Say("Back to me."), Task("take_back", null, "\"lords\": \"" + how + "\""));
                        did.Add("taken back, " + how);
                        over = true;
                        Reached.Clear();
                        continue;
                    }
                    int k = r.Next(6);
                    if (k == 0) { Clock(); did.Add("the clock runs"); }
                    else if (k == 1) { Look(); if (Out() is JObject m) asked.Add(Number(m)); }
                    else if (k == 2 && !over) { News("siege", "Dale is besieged " + step, null, "town_dale", true); Look(); if (Out() is JObject m) asked.Add(Number(m)); }
                    else if (k == 3) { Wait(Waits + 5); if (Out() is JObject m) asked.Add(Number(m)); }
                    else if (asked.Count > 0)
                    {
                        int n = asked[r.Next(asked.Count)];
                        Tells(n, Gives(new[] { Order(new[] { "lord_girion", "lord_brand" }[r.Next(2)], "goto", "castle_hold", out string _) }));
                        did.Add("answer to #" + n);
                    }
                }
                Clock();
                Look();
                int late = Reached.Count(a => (a.Why ?? "").StartsWith("mark-", StringComparison.Ordinal));
                if (late > 0) { wrong++; first = first ?? late + " orders: " + string.Join("; ", did); }
                if (Now != null) { wrong++; first = first ?? "it runs again: " + string.Join("; ", did); }
                before++;
                after += late;
            }
            _check(wrong == 0, "lieutenant.task-taken-back, " + walks + " walks by chance: once it is taken back, no order of it reaches the game (" + after + " did; " + (first ?? "none") + ")");
        }

        // ---------- no answer, or none that counts ----------

        /// <summary>It is asked once more: at once or when the time for an answer has passed (null: not at all).</summary>
        private JObject AskedAgain()
        {
            Look();
            JObject m = Out();
            for (int i = 0; i < Waits / 10 + 2 && m == null; i++) { Wait(10); m = Out(); }
            return m;
        }

        private void NoAnswer()
        {
            Runs();
            News("siege", "Dale is besieged by Gothmog.", null, "town_dale", true);
            Look();
            JObject m = Out();
            int n = Number(m);
            _check(m != null && Text(m["news"]).Contains("Dale is besieged by Gothmog."), "contract 3, for these checks: a danger goes out (" + Kind(m) + ")");
            Mark();
            Wait(Waits - 10);
            JObject early = Out();
            _check(early == null, "lieutenant.task-waits: " + (Waits - 10) + " seconds after its message it isn't asked again yet (" + Kind(early) + ")");
            Wait(20);
            JObject again = Out();
            _check(again != null && (string)again["kind"] == "again" && Number(again) > n, "lieutenant.task-no-answer: no answer within " + Waits + " seconds: it is asked once more, with a new number (" + Kind(again) + " after #" + n + ")");
            _check(Text(again?["news"]).Contains("Dale is besieged by Gothmog."), "lieutenant.news-none-lost: the news it hasn't answered goes with it again (" + Cut(Text(again?["news"])) + ")");
            int quiet = InLog().Count;
            Wait(Waits - 30);
            _check(Out() == null && quiet == 0 && InLog().Count == 0, "lieutenant.task-no-answer: until the second time has passed I am told nothing (" + Cut(string.Join(" / ", InLog())) + ")");
            string held = AllHeld();
            Wait(50);
            List<string> told = InLog();
            _check(told.Count == 1, "lieutenant.task-no-answer: no answer to that either: one line in the message log tells me (" + told.Count + ": " + Cut(string.Join(" / ", told)) + ")");
            Wait(900);
            JObject more = Out();
            _check(more == null && InLog().Count == told.Count, "lieutenant.task-no-answer: then it is asked no more and I am told no more until there is news (" + Kind(more) + ", " + InLog().Count + " lines)");
            _check(Now != null && AllHeld() == held, "lieutenant.task-no-answer: the task goes on, its lords by their orders (" + State() + "; " + AllHeld() + ")");
            News("siege", "Ithil Gate is besieged too.", null, "castle_hold", true);
            Look();
            JObject next = Out();
            _check(next != null && Text(next["news"]).Contains("Ithil Gate is besieged too."), "lieutenant.task-no-answer: it is asked again with its next news (" + Kind(next) + ": " + Cut(Text(next?["news"])) + ")");
            _check(Text(next?["news"]).Contains("Dale is besieged by Gothmog."), "lieutenant.news-none-lost: what it never answered comes along (" + Cut(Text(next?["news"])) + ")");
            // now it answers
            Reached.Clear();
            Tells(Number(next), Gives(new[] { Order("lord_brand", "defend", "town_dale", out string mark) }));
            Clock();
            _check(Came(mark) != null, "lieutenant.task-no-answer: an answer then counts as ever (" + ShownReached() + ")");
            Mark();
            Wait(2 * Waits + 60);
            _check(Out() == null && InLog().Count == 0, "lieutenant.task-waits: once it has answered nothing is asked again (" + InLog().Count + " lines)");

            // the first question gets its answer after the second was asked
            Anew();
            Runs();
            m = NextMessage();
            Wait(Waits + 10);
            again = Out();
            _check(again != null, "lieutenant.task-no-answer: asked once more (" + Kind(again) + ")");
            Reached.Clear();
            Tells(Number(again), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string newer), Order("lord_brand", "defend", "town_dale", out string alone) }));
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "town_dale", out string older) }));
            Clock();
            Look();
            _check(Came(newer) != null && Came(older) == null && GuardsAt(_girion) == "castle_hold", "contract 3, a late answer: once the newer message is answered, an answer to the older one doesn't take its orders' place (" + Held(_girion) + "; " + ShownReached() + ")");
            // it says itself that it failed
            Anew();
            Runs();
            m = NextMessage();
            Mark();
            Reached.Clear();
            Tells(Number(m), "\"failed\": true, " + Gives(new[] { Order("lord_girion", "goto", "town_dale", out mark) }));
            Clock();
            again = AskedAgain();
            _check(again != null && Number(again) > Number(m), "lieutenant.task-no-answer: an answer that says it failed is asked for once more (" + Kind(again) + ")");
            _check(Came(mark) == null, "contract 3, failed: nothing of it is given (" + ShownReached() + ")");
            Tells(Number(again), "\"failed\": true");
            Wait(2 * Waits + 60);
            more = Out();
            _check(more == null && InLog().Count == 1, "lieutenant.task-no-answer: if that fails too, one line tells me and it isn't asked a third time (" + Kind(more) + ", " + InLog().Count + " lines: " + Cut(string.Join(" / ", InLog())) + ")");
        }

        private void CantBeRead()
        {
            foreach (KeyValuePair<string, string> bad in new Dictionary<string, string>
            {
                ["cut off in the middle of an order"] = "{\"chat\": #, \"say\": null, \"orders\": [{\"lord\": \"lord_girion\", \"do\": \"goto\", \"at\": \"town_dale\", \"why\": \"half\"}, {\"lord\": \"lord_br",
                ["empty"] = "",
                ["words, no answer"] = "I would send Girion to Dale.",
                ["a list where an answer should be"] = "[{\"lord\": \"lord_girion\", \"do\": \"goto\", \"at\": \"town_dale\", \"why\": \"half\"}]",
                ["without the number of its message"] = "{\"say\": \"All is well.\", \"orders\": [{\"lord\": \"lord_girion\", \"do\": \"goto\", \"at\": \"town_dale\", \"why\": \"half\"}]}",
            })
            {
                Anew();
                Runs();
                JObject m = NextMessage();
                int n = Number(m);
                Mark();
                Reached.Clear();
                string trouble = null;
                for (int i = 0; i < 5; i++) trouble = Tells(n, "", whole: bad.Value.Replace("#", n.ToString()));   // an unreadable file is looked at up to five times (AgentChannel)
                Clock();
                _check(!Reached.Any(a => a.Why == "half"), "lieutenant.task-no-answer: an answer that is " + bad.Key + " gives nothing, not even its readable half (" + ShownReached() + ")");
                _check(trouble == null || !trouble.StartsWith("thrown", StringComparison.Ordinal), "contract 3, ReadAnswer: " + bad.Key + ": it says what is wrong and throws nothing (" + (trouble ?? "nothing said") + ")");
                JObject again = AskedAgain();
                _check(again != null && Number(again) > n && InLog().Count == 0, "lieutenant.task-no-answer: " + bad.Key + ": it is asked once more, and I hear nothing yet (" + Kind(again) + ", " + InLog().Count + " lines)");
                if (again == null) continue;
                Tells(Number(again), Gives(new[] { Order("lord_brand", "defend", "town_dale", out string mark) }));
                Clock();
                Wait(2 * Waits + 40);
                _check(Came(mark) != null && Out() == null && InLog().Count == 0, "lieutenant.task-no-answer: " + bad.Key + ": the answer to that counts, and nothing more is asked (" + ShownReached() + ", " + InLog().Count + " lines)");
            }
        }

        private void NotItsOwn()
        {
            Runs();
            JObject m = NextMessage();
            int n = Number(m);
            Reached.Clear();
            var marks = new Dictionary<string, string>();
            string One(string what) { string o = Order("lord_girion", "goto", "castle_hold", out string mark); marks[what] = mark; return Gives(new[] { o }); }
            Tells(n + 40, One("to a message never sent"));
            Tells(0, One("to message 0"));
            Tells(-1, One("to message -1"));
            Clock();
            Look();
            foreach (KeyValuePair<string, string> x in marks) _check(Came(x.Value) == null, "contract 3, Sent: an answer " + x.Key + " gives nothing (" + ShownReached() + ")");

            // the same answer twice
            string twice = Order("lord_girion", "defend", "castle_hold", out string first), second = Order("lord_brand", "defend", "castle_hold", out string other);
            Mark();
            Tells(n, Gives(new[] { twice }), "Girion guards the gate.");
            Clock();
            int lines = InLog().Count;
            Tells(n, Gives(new[] { twice }), "Girion guards the gate.");
            Tells(n, Gives(new[] { second }), "Brand too.");
            Clock();
            Look();
            _check(Reached.Count(a => Has(a, first)) == 1 && Came(other) == null, "contract 3, ReadAnswer: the same file read twice, or a second answer to the same message, gives nothing more (" + ShownReached() + ")");
            _check(InLog().Count == lines && InWindow().Count(l => l.Contains("Girion guards the gate.")) == 1, "lieutenant.task-report-where: and its report is told once (" + InLog().Count + " lines, not " + lines + ")");

            // my own conversation has numbers of its own: the task's answer answers nothing there
            int mine = Say("How stands the war?");
            m = NextMessage();
            Tells(Number(m), "", "The front stands.");
            _check(Lieutenant.Thinking, "lieutenant.task-own-talk: an answer of the task's isn't one to my own words (#" + mine + " still waits: " + Lieutenant.Thinking + ")");
            // a message for the task named like mine
            Tells(mine, One("numbered as my own message"));
            Answer(mine);
            JObject later = NextMessage();
            if (mine != Number(m) && later != null) { Clock(); _check(Came(marks["numbered as my own message"]) == null, "lieutenant.task-own-talk: an answer numbered as a message of mine, not of the task's, gives nothing (" + ShownReached() + ")"); }

            // from before a load of the same campaign
            Tells(Number(later), "");
            m = NextMessage();
            JObject save = Saved();
            Loaded(save);
            Reached.Clear();
            Tells(Number(m), One("from before the load"));
            Clock();
            _check(Came(marks["from before the load"]) == null, "lieutenant.own-game: an answer to a message from before the load gives nothing (" + ShownReached() + ")");

            // another campaign, whose messages begin at 1 again: what lies in the folder from the one before isn't an answer to them
            Anew();
            HandOver();
            string left = Order("lord_girion", "goto", "town_dale", out string stale);
            Directory.CreateDirectory(Path.Combine(Front, "orders"));
            string file = Path.Combine(Front, "orders", "chat-1.json");
            File.WriteAllText(file, "{\"chat\": 1, \"campaign\": " + Q(Bridge.CampaignId) + ", \"load_id\": " + Q(Bridge.LoadId) + ", \"say\": \"The old front stands.\", " + Gives(new[] { left }) + "}");
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-30));
            string campaign = "front-other-" + _games;
            Anew(campaign);
            HandOver();
            Reached.Clear();
            Mark();
            if (File.Exists(file)) { FrontTalk.ReadAnswer(file, "player_k", out string _); Quiet(); Clock(); }
            _check(Now != null && Came(stale) == null && !Says(Told(), "The old front stands."), "lieutenant.own-game: an answer to message 1 of another campaign, written half an hour before, is none to message 1 of this one (" + Kind(_first) + "; " + ShownReached() + ")");
            if (File.Exists(file)) File.Delete(file);
            Tells(Number(_first), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string fresh) }));
            Clock();
            _check(Came(fresh) != null, "contract 3, folder: its own answer to message " + Number(_first) + " counts (" + ShownReached() + ")");
        }

        private void Meanwhile()
        {
            var cases = new (string what, string kind, string text, string lord, string place, bool danger)[]
            {
                ("a place of its area is besieged", "siege", "Dale is besieged by Gothmog.", null, "town_dale", true),
                ("a place of its area is lost", "place", "Dale has fallen to Mordor.", null, "town_dale", false),
                ("the siege of a place of its area is over", "siege", "The siege of Dale is over.", null, "town_dale", false),
                ("an army of it is attacked", "battle", "Gothmog attacks Girion.", "lord_girion", null, true),
                ("an army of it reached its limit", "limit", "The enemies near Girion are 0.8 of his strength.", "lord_girion", null, true),
            };
            foreach ((string what, string kind, string text, string lord, string place, bool danger) in cases)
            {
                Anew();
                Runs();
                JObject m = NextMessage("An old piece of news.");
                News(kind, text, lord, place, danger);
                Reached.Clear();
                string touched = place != null ? Order("lord_brand", "goto", place, out string its) : Order(lord, "goto", "castle_hold", out its);
                string free = Order("lord_beorn", "defend", "castle_hold", out string other);
                string along = place != null ? Order("lord_dain", "patrol", "village_bree", out string also, "\"places\": [\"village_bree\", \"" + place + "\"]") : Order("lord_dain", "goto", "town_dale", out also);
                Tells(Number(m), Gives(new[] { touched, free, along }));
                Clock();
                _check(Came(its) == null, "lieutenant.task-changed-meanwhile: " + what + " after the message was written: the answer's order for it isn't given (" + ShownReached() + ")");
                _check(Came(other) != null, "lieutenant.task-changed-meanwhile: " + what + ": the orders for other places and armies are (" + ShownReached() + ")");
                if (place == null) _check(Came(also) != null, "lieutenant.task-changed-meanwhile: " + what + ": the other armies' orders are given (" + ShownReached() + ")");
                Look();
                JObject again = Out();
                _check(again != null && Text(again["news"]).Contains(text), "lieutenant.task-changed-meanwhile: " + what + ": it is asked anew with what changed (" + Kind(again) + ": " + Cut(Text(again?["news"])) + ")");
                _check(Text(again?["orders"]).Length > 2 && (Names_(Text(again["orders"]), place != null ? _brand : _girion)), "lieutenant.task-gets: " + what + ": and told what became of that order (" + Cut(Text(again?["orders"]), 400) + ")");
                if (again == null) continue;
                Reached.Clear();
                Tells(Number(again), Gives(new[] { place != null ? Order("lord_brand", "goto", place, out its) : Order(lord, "goto", "castle_hold", out its) }));
                Clock();
                _check(Came(its) != null, "lieutenant.task-changed-meanwhile: " + what + ": knowing of it, it may order the same, and that is given (" + ShownReached() + ")");
            }
            // what the message already said, and what is no such change
            Anew();
            Runs();
            News("siege", "Dale is besieged by Gothmog.", null, "town_dale", true);
            Look();
            JObject known = Out();
            Reached.Clear();
            Tells(Number(known), Gives(new[] { Order("lord_brand", "goto", "town_dale", out string mark) }));
            Clock();
            _check(Came(mark) != null, "lieutenant.task-changed-meanwhile: what stood in the message itself holds no order back (" + ShownReached() + ")");
            JObject calm = Out() ?? NextMessage();
            News("food", "Girion's food runs low.", "lord_girion", null, false);
            Reached.Clear();
            Tells(Number(calm), Gives(new[] { Order("lord_girion", "goto", "castle_hold", out mark) }));
            Clock();
            _check(Came(mark) != null, "lieutenant.task-changed-meanwhile: news that is no attack, no limit and no siege holds nothing back (" + ShownReached() + ")");
        }

        // ---------- saves and loads ----------

        private void SavesAtEveryStage()
        {
            // a card waits for my yes
            int n = Say("Take over the orc front for me.");
            Answer(n, Task("card", Card()));
            int early = Say("Yes.");
            JObject save = Saved();
            Loaded(save);
            Answer(early, Task("begin"));
            Look();
            _check(Now == null && Out() == null, "lieutenant.own-game: a yes from before the load begins nothing after it (" + State() + ")");
            bool back = FrontTalk.Book.Shown != null;
            int yes = Say("Yes.");
            Answer(yes, Task("begin"));
            Look();
            _check((Now != null) == back, "lieutenant.task-begins: a card that waited at the save " + (back ? "waits again and begins by my next yes" : "is gone, and my next yes begins nothing") + " (" + State() + ")");

            // it runs, its last message answered
            Anew();
            Runs();
            JObject m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string mark) }), "The front stands.");
            Clock();
            Look();
            _check(FrontTalk.Line() != null, "contract 3, Line: a running task has its line (" + FrontTalk.Line() + ")");
            Out();
            At(_now + 53);
            string was = CardNow();
            string line = FrontTalk.Line();
            double told = _now - 53, since = Now.Since;
            int given = Now.Given, high = Number(m);
            save = Saved();
            double hour = _now;
            _check(save != null, "contract 3, KeepForSave: a running task is kept with the save (" + (save == null ? "nothing" : save.Count + " fields") + ")");
            // the game goes on after the save, and is left
            At(_now + 40);
            FrontTalk.Mine("lord_beorn", "by a check");
            Answer(Say("Thranduil helps too."), Task("change", new JObject { ["lords"] = new JArray("lord_girion", "lord_elf") }));
            JObject beyond = Out() ?? NextMessage();
            Loaded(save, hour);
            _check(CardNow() == was && Now.Given == given && Now.Since == since, "lieutenant.task-with-the-save: a load brings the card back as that save had it, with its lords, my message and its hour (" + State() + ", since " + (Now?.Since - Start) + ", was #" + given + ", " + (since - Start) + ")");
            _check(Now != null && Now.Lords.Count == 4 && !Now.Lords.Contains("lord_elf"), "lieutenant.task-with-the-save: what became of it after the save is gone (" + State() + ")");
            _check(When_(FrontTalk.Line(), told), "lieutenant.task-with-the-save: with when it last reported, " + BannerlordAgents.Text.When(told) + " (" + FrontTalk.Line() + "; at the save: " + line + ")");
            m = Out() ?? NextMessage();
            _check(Number(m) > high && Number(m) > Number(beyond), "contract 3, folder: its numbers go on after the load, past those of the game that was left (" + Kind(m) + " after #" + Number(beyond) + ")");
            _check((string)m?["load_id"] == Bridge.LoadId, "contract 3, front\\chat.json: with the load's id (" + m?["load_id"] + ")");
            Reached.Clear();
            Tells(Number(beyond), Gives(new[] { Order("lord_brand", "goto", "castle_hold", out string old) }));
            Tells(Number(m), Gives(new[] { Order("lord_brand", "defend", "town_dale", out string fresh) }));
            Clock();
            _check(Came(old) == null && Came(fresh) != null && OrderRules.ChatOf(Came(fresh).Of) == given, "lieutenant.task-with-the-save: no answer from the game I left is carried out; one to a message of this one is, as of #" + given + " (" + ShownReached() + ")");

            // its answer is awaited
            Anew();
            Runs();
            Answer(Say("Tell them the gate matters most."), Task("tell", null, "\"words\": \"The gate matters most.\""));
            Look();
            m = Out();
            News("siege", "Dale is besieged by Gothmog.", null, "town_dale", true);
            save = Saved();
            Loaded(save);
            Reached.Clear();
            Tells(Number(m), Gives(new[] { Order("lord_brand", "goto", "town_dale", out old) }), "From the game I left.");
            Clock();
            _check(Came(old) == null && !Says(Told(), "From the game I left."), "lieutenant.task-with-the-save: the answer awaited at the save belongs to the game I left (" + ShownReached() + ")");
            Look();
            Wait(Waits + 10);
            JObject again = Out();
            string all = again == null ? "" : Text(again["news"]) + Text(again["words"]);
            _check(again != null && Number(again) > Number(m), "lieutenant.task-with-the-save: it is asked anew in the loaded game (" + Kind(again) + ")");
            _check(all.Contains("Dale is besieged by Gothmog.") && all.Contains("The gate matters most."), "lieutenant.news-none-lost: with the news and my words that had no answer at the save (" + Cut(all) + ")");
            Tells(Number(again), "");
            Mark();
            Wait(2 * Waits + 60);
            _check(InLog().Count == 0 && Out() == null, "lieutenant.task-no-answer: once that is answered nothing is awaited any more (" + Cut(string.Join(" / ", InLog())) + ")");

            // its orders wait for the clock
            Anew();
            Runs();
            m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string one), Order("lord_brand", "defend", "town_dale", out string two) }));
            save = Saved();
            Loaded(save);
            Reached.Clear();
            Clock();
            Look();
            Clock();
            Hours(2);
            _check(Came(one) == null && Came(two) == null, "lieutenant.own-game: orders that waited for the clock aren't carried out in the loaded game (" + ShownReached() + ")");
            Wait(10);
            again = Out() ?? NextMessage();
            all = Text(again?["orders"]) + Text(again?["news"]);
            _check(Names_(all, _girion) && Names_(all, _brand), "lieutenant.task-gets: the task is told what became of them (" + Cut(all, 400) + ")");
            string never = Shape(OrderOf(again, _girion));
            Anew();
            Runs();
            m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out one) }));
            Clock();
            Look();
            string begun = Shape(OrderOf(Out() ?? NextMessage(), _girion));
            _check(Came(one) != null && begun.Length > 0 && never != begun, "lieutenant.task-report-true: and in other words than of an order that runs (" + Cut(never) + " | " + Cut(begun) + ")");

            // a question stands open
            Anew();
            Runs();
            m = NextMessage();
            Tells(Number(m), "\"ask\": \"May I take Cirith Ungol as well?\"", "The vale is quiet.");
            save = Saved();
            Loaded(save);
            _check(Standing().Contains("May I take Cirith Ungol as well?"), "lieutenant.task-needs-me: a question open at the save stands in the window after the load (" + Cut(Standing(), 500) + ")");

            // taken back
            FrontTalk.TakeBack("keep");
            save = Saved();
            Loaded(save);
            Look();
            _check(Now == null && FrontTalk.Line() == null, "lieutenant.task-with-the-save: a task taken back before the save doesn't come back (" + State() + ")");

            // its lords were still to go on guard: one was in a fight at the save
            Anew();
            Runs();
            Fights(_dain, true);
            FrontTalk.TakeBack("guard");
            Settle();
            save = Saved();
            Loaded(save);
            Fights(_dain, false);
            Settle();
            _check(GuardsAt(_dain) == "town_dale", "lieutenant.task-lords-after: one who was in a fight at the save goes on guard after it, in the loaded game (" + Held(_dain) + ")");
        }

        private void SaveFromBefore()
        {
            JObject before = Saved();
            _check(before == null || before.Count == 0, "contract 3, KeepForSave: with no task and no card nothing is kept (" + Text(before) + ")");
            HandOver();
            int high = Number(_first);
            Loaded(before);
            _check(Now == null && FrontTalk.Line() == null && FrontTalk.Book.Shown == null, "lieutenant.task-with-the-save: a save from before the task is loaded: no task runs there (" + State() + ")");
            Reached.Clear();
            Tells(high, Gives(new[] { Order("lord_girion", "goto", "town_dale", out string mark) }), "From the game I left.");
            Clock();
            Look();
            _check(Came(mark) == null && !Says(Told(), "From the game I left."), "lieutenant.task-with-the-save: an answer of the task's from the game I left is dropped there (" + ShownReached() + ")");
            int yes = Say("Yes.");
            Answer(yes, Task("begin"));
            _check(Now == null, "lieutenant.task-begins: and a yes there begins nothing, for no card was shown in it (" + State() + ")");
            HandOver();
            _check(Now != null && Number(_first) > high, "contract 3, folder: a task handed over there doesn't use the left game's numbers again (" + Kind(_first) + " after #" + high + ")");
            // a second campaign counts for itself, and has nothing of this one's
            Anew("front-second-" + _games);
            _check(Now == null && FrontTalk.Line() == null, "lieutenant.task-with-the-save: another campaign has no task of this one's (" + State() + ")");
            HandOver();
            _check(Number(_first) == 1, "contract 3, folder: its messages begin at 1 (" + Kind(_first) + ")");
        }

        private void SavesFile()
        {
            string FileOf(string save) => CarryOn.FileFor(Paths.Data(Bridge.CampaignId), save);
            JObject Read(string name) => File.Exists(FileOf(name)) ? JObject.Parse(File.ReadAllText(FileOf(name))) : null;
            SaveAs("no front");
            JObject none = Read("no front");
            _check(none != null && none.Property("front") == null, "lieutenant.task-told-to-other: without a task the save's orders file is as it was: no field \"front\" (" + string.Join(", ", none?.Properties().Select(p => p.Name) ?? new string[0]) + ")");
            Runs();
            JObject m = NextMessage();
            Tells(Number(m), "\"ask\": \"May I take Cirith Ungol as well?\"", "The vale is quiet.");
            SaveAs("with front");
            JObject with = Read("with front");
            _check(with?["front"] is JObject, "contract 3, in a save's orders file: a running task stands in its field \"front\" (" + string.Join(", ", with?.Properties().Select(p => p.Name) ?? new string[0]) + ")");
            string was = CardNow();
            int given = Now.Given;
            double hour = _now;
            FrontTalk.TakeBack("keep");
            At(_now + 3);
            Loaded(null, hour, () => CarryOn.AtLoad("with front", hour));
            _check(CardNow() == was && Now.Given == given, "lieutenant.task-with-the-save: loaded as the game loads that save, the task runs again (" + State() + ")");
            _check(Standing().Contains("May I take Cirith Ungol as well?"), "lieutenant.task-needs-me: and its open question stands (" + Cut(Standing(), 500) + ")");
            Loaded(null, hour, () => CarryOn.AtLoad("no front", hour));
            _check(Now == null, "lieutenant.task-with-the-save: the save without a task has none (" + State() + ")");
        }

        /// <summary>Walks of news, answers, my own orders, words and changes, with saves in between and loads of any of them: each load has the task exactly as that save had it.</summary>
        private void SavesByChance()
        {
            var r = new Random(909);
            int walks = 16, loads = 0, wrong = 0, late = 0;
            string first = null;
            for (int w = 0; w < walks; w++)
            {
                Anew();
                var saves = new List<(JObject kept, string card, int given, string question, double told, double at)>();
                var did = new List<string>();
                var asked = new List<int>();
                int highest = 0;
                void Note(string what) { wrong++; first = first ?? what + ": " + string.Join("; ", did); }
                void Took() { JObject m = Out(); if (m == null) return; if (Number(m) <= highest) Note("number " + Number(m) + " used again after " + highest); highest = Math.Max(highest, Number(m)); asked.Add(Number(m)); }
                double told = double.NaN;   // when it last reported something to me
                saves.Add((Saved(), "none", -1, null, told, _now));
                HandOver();
                highest = Number(_first);
                asked.Add(highest);
                int question = 0;
                string open = null;
                for (int step = 0; step < 22; step++)
                {
                    int k = r.Next(12);
                    if (k < 2) { saves.Add((Saved(), CardNow(), Now?.Given ?? -1, open, told, _now)); did.Add("save " + (saves.Count - 1) + " " + (Now == null ? "without" : "with") + " a task"); }
                    else if (k < 5)
                    {
                        int s = r.Next(saves.Count);
                        (JObject kept, string card, int given, string q, double said, double at) = saves[s];
                        JObject text = kept == null ? null : JObject.Parse(Text(kept));
                        List<int> before = asked.ToList();
                        Loaded(text, at);
                        did.Add("load " + s);
                        loads++;
                        if (CardNow() != card) Note("save " + s + " had " + Cut(card) + ", the load has " + Cut(CardNow()));
                        else if (Now != null && Now.Given != given) Note("save " + s + ": given by #" + given + ", the load says #" + Now.Given);
                        else if (Now != null && !double.IsNaN(said) && _now - said >= 24 && !When_(FrontTalk.Line(), said)) Note("save " + s + ": last reported " + BannerlordAgents.Text.When(said) + ", the load says " + FrontTalk.Line());
                        else if (q != null && !Standing().Contains(q)) Note("save " + s + ": the question is gone");
                        told = said;
                        open = q;
                        Reached.Clear();
                        foreach (int n in before.Skip(Math.Max(0, before.Count - 3))) Tells(n, Gives(new[] { Order("lord_girion", "goto", "town_dale", out string _) }));
                        Clock();
                        late += Reached.Count(a => (a.Why ?? "").StartsWith("mark-", StringComparison.Ordinal));
                        asked.Clear();
                        Look();
                        Took();
                    }
                    else if (Now == null) { if (r.Next(2) == 0) { HandOver(); if (Number(_first) <= highest) Note("number " + Number(_first) + " used again after " + highest); highest = Math.Max(highest, Number(_first)); asked.Add(Number(_first)); open = null; told = double.NaN; did.Add("handed over"); } }
                    else if (k < 7) { News("siege", "Dale is besieged " + step + ".", null, "town_dale", r.Next(2) == 0); Look(); Took(); did.Add("news"); }
                    else if (k < 9 && asked.Count > 0)
                    {
                        int n = asked[asked.Count - 1];
                        asked.RemoveAt(asked.Count - 1);
                        string ask = r.Next(3) == 0 ? "Question " + w + "." + ++question + "?" : null;
                        bool says = r.Next(2) == 0;
                        Tells(n, Gives(new[] { Order("lord_brand", "defend", "town_dale", out string _) }) + (ask != null ? ", \"ask\": " + Q(ask) : ""), says ? "The front stands, " + step + "." : null);
                        if (says && Standing().Length > 0) told = _now;
                        open = ask ?? (Standing().Contains(open ?? "\u0001") ? open : null);
                        did.Add("answer to #" + n + (ask != null ? " with a question" : ""));
                        if (r.Next(2) == 0) Clock();
                        Look();
                        Took();
                    }
                    else if (k == 9) { string[] l = Now.Lords.ToArray(); if (l.Length > 2) { string id = l[r.Next(l.Length)]; FrontTalk.Mine(id, "by a check"); did.Add("my order for " + id); Look(); Took(); } }
                    else if (k == 10) { Answer(Say("Take Cirith Ungol too."), Task("change", new JObject { ["take"] = new JArray("castle_morgul", "castle_ungol") })); did.Add("changed"); Look(); Took(); }
                    else { if (r.Next(3) == 0) { FrontTalk.TakeBack("keep"); open = null; did.Add("taken back"); } else { At(_now + r.Next(1, 20)); Look(); Took(); did.Add("hours pass"); } }
                }
            }
            _check(wrong == 0 && loads > 60, "lieutenant.task-with-the-save, " + walks + " walks by chance with " + loads + " loads: each load has the card, its lords, my message, the question and the last report as that save had them, and no number is used twice (" + wrong + " wrong; " + (first ?? "none") + ")");
            _check(late == 0, "lieutenant.own-game, the same walks: no order out of an answer to a message from before a load is given (" + late + " were)");
        }

        // ---------- its news and its reports ----------

        // two hundred pieces of news no two of which say the same, so that none may be drawn together with another
        private static readonly string[] First = { "red", "green", "white", "black", "golden", "silver", "broken", "burning", "crowned", "winged", "drowned", "sleeping", "laughing", "iron" };
        private static readonly string[] Second = { "horse", "tower", "swan", "tree", "hammer", "ship", "star", "bear", "raven", "rose", "sword", "crown", "hound", "wheel", "lantern" };

        private void ItsNews()
        {
            Runs();
            // a danger at once, the rest together
            News("food", "Beorn's food runs low.", "lord_beorn");
            Look();
            JObject m = Out();
            _check(m == null, "lieutenant.task-when: small news waits (" + Kind(m) + ")");
            News("battle", "Gothmog attacks Beorn.", "lord_beorn", null, true);
            Look();
            m = Out();
            string news = Text(m?["news"]);
            _check(m != null && (string)m["kind"] == "danger" && news.Contains("Gothmog attacks Beorn.") && news.Contains("Beorn's food runs low."), "contract 3, front\\chat.json: a danger goes out at once, of kind danger, and the small news with it (" + Kind(m) + ": " + Cut(news) + ")");
            _check(news.IndexOf("Gothmog attacks Beorn.", StringComparison.Ordinal) < news.IndexOf("Beorn's food runs low.", StringComparison.Ordinal), "contract 2, Take: the danger stands first (" + Cut(news) + ")");
            // while that is awaited more comes; then my words go at once, and still nothing is lost
            News("host", "A host gathers at Minas Morgul.", null, "castle_morgul");
            Answer(Say("Tell them to keep Dale."), Task("tell", null, "\"words\": \"Keep Dale at any price.\""));
            Look();
            JObject words = Out();
            _check(words != null && Text(words["words"]).Contains("Keep Dale at any price."), "lieutenant.task-told-to-other: what I say of the task goes to it at once, also while an answer is awaited (" + Kind(words) + ": " + Cut(Text(words?["words"])) + ")");
            _check(Text(words?["news"]).Contains("Gothmog attacks Beorn."), "lieutenant.news-none-lost: with it the news no message was answered on yet (" + Cut(Text(words?["news"])) + ")");
            Tells(Number(words), "");
            Look();
            JObject next = Out() ?? NextMessage();
            news = Text(next?["news"]) + Text(next?["words"]);
            _check(!news.Contains("Gothmog attacks Beorn.") && !news.Contains("Keep Dale at any price."), "lieutenant.news-none-lost: what it has answered isn't told again (" + Cut(news) + ")");
            _check(Text(words?["news"]).Contains("A host gathers") || news.Contains("A host gathers"), "lieutenant.news-none-lost: and what came meanwhile is told, there or here (" + Cut(news) + ")");
            // some hundred pieces of news, answered or not: each is told until a message that had it is answered, and not after
            Tells(Number(next), "");
            var r = new Random(31);
            var open = new Dictionary<string, bool>();   // every piece not yet answered, and whether a message had it
            int lost = 0, twice = 0, count = 0, messages = 0;
            string first = null;
            var over = new HashSet<string>();
            int awaited = -1;
            for (int i = 0; i < 240; i++)
            {
                int k = r.Next(5);
                if (k < 3) { string t = "A rider with the " + First[count % First.Length] + " " + Second[count / First.Length % Second.Length] + " came in."; count++; open[t] = false; News(r.Next(3) == 0 ? "battle" : "order", t, r.Next(2) == 0 ? "lord_beorn" : null, null, r.Next(5) == 0); }
                if (k == 3) At(_now + r.Next(1, 9));
                _ahead += TimeSpan.FromMinutes(4);   // never more answers in an hour than it has
                Look();
                JObject o = Out();
                if (o != null)
                {
                    messages++;
                    awaited = Number(o);
                    string t = Text(o["news"]);
                    foreach (string x in open.Keys.ToList()) if (t.Contains(x)) open[x] = true; else if (open[x]) { lost++; first = first ?? x + " stood in a message that had no answer, and not in the next"; }
                    foreach (string x in over) if (t.Contains(x)) { twice++; first = first ?? x + " told again after its answer"; }
                }
                if (awaited > 0 && r.Next(3) > 0)
                {
                    Tells(awaited, "");
                    foreach (string x in open.Where(p => p.Value).Select(p => p.Key).ToList()) { open.Remove(x); over.Add(x); }
                    awaited = -1;
                }
            }
            if (awaited > 0) { Tells(awaited, ""); foreach (string x in open.Where(p => p.Value).Select(p => p.Key).ToList()) { open.Remove(x); over.Add(x); } }
            JObject last = open.Count > 0 ? Out() ?? NextMessage() : null;
            foreach (string x in open.Keys.ToList()) if (!Text(last?["news"]).Contains(x)) { lost++; first = first ?? x + " was never told"; }
            _check(lost == 0 && twice == 0 && messages > 40, "lieutenant.news-none-lost, " + count + " pieces of news in " + messages + " messages: each is told in every message until one that had it is answered, and never after (" + lost + " lost, " + twice + " told again; " + (first ?? "none") + ")");
        }

        /// <summary>The game slows down for a danger and goes on as I had it. The frame is the only door a check has for it.</summary>
        private void Speed()
        {
            bool Fast() => _campaign.TimeControlMode == CampaignTimeControlMode.StoppableFastForward || _campaign.TimeControlMode == CampaignTimeControlMode.UnstoppableFastForward;
            int d = 0;
            JObject Danger() { News("siege", "Dale is besieged, " + new[] { "at dawn", "at noon", "at dusk", "at night", "in the rain", "in the snow" }[d++ % 6] + ".", null, "town_dale", true); Look(); return Out(); }
            Runs();
            Pace(CampaignTimeControlMode.StoppableFastForward);
            JObject m = NextMessage();
            _check(_campaign.TimeControlMode == CampaignTimeControlMode.StoppableFastForward, "lieutenant.task-slows: small news leaves the game as fast as I have it (" + _campaign.TimeControlMode + ")");
            Tells(Number(m), "");
            m = Danger();
            Look();
            _check(m != null && !Fast(), "lieutenant.task-slows: while a danger waits for its answer the game runs at normal speed at most (" + Kind(m) + ", " + _campaign.TimeControlMode + ")");
            Tells(Number(m), "");
            Look();
            _check(_campaign.TimeControlMode == CampaignTimeControlMode.StoppableFastForward, "lieutenant.task-slows: with the answer it goes on as fast as I had it (" + _campaign.TimeControlMode + ")");
            // no answer comes
            m = Danger();
            Look();
            bool slow = !Fast();
            Wait(2 * Waits + 60);
            Out();
            _open = -1;
            _check(slow && _campaign.TimeControlMode == CampaignTimeControlMode.StoppableFastForward, "lieutenant.task-slows: also when no answer comes, once it is asked no more (" + _campaign.TimeControlMode + ")");
            // I speed it up again meanwhile
            m = Danger();
            Look();
            slow = !Fast();
            Pace(CampaignTimeControlMode.StoppableFastForward);
            Look();
            Wait(30);
            _check(slow && Fast(), "lieutenant.task-slows: if I speed it up again meanwhile, it stays so for that danger (" + _campaign.TimeControlMode + ")");
            Tells(Number(m), "");
            Look();
            _check(Fast(), "lieutenant.task-slows: and the answer changes nothing then (" + _campaign.TimeControlMode + ")");
            // what I have at normal speed or paused stays as it is
            foreach (CampaignTimeControlMode mode in new[] { CampaignTimeControlMode.StoppablePlay, CampaignTimeControlMode.Stop })
            {
                Pace(mode);
                m = Danger();
                Look();
                bool same = _campaign.TimeControlMode == mode;
                Tells(Number(m), "", "Dale holds.");
                Look();
                _check(same && _campaign.TimeControlMode == mode, "lieutenant.task-slows: a game I have at " + mode + " stays there, before the answer and after it (" + _campaign.TimeControlMode + ")");
            }
            // I stop it myself while it is slowed: the answer doesn't start it
            Pace(CampaignTimeControlMode.StoppableFastForward);
            m = Danger();
            Look();
            Pace(CampaignTimeControlMode.Stop);
            Look();
            Tells(Number(m), "", "Dale holds.");
            Look();
            _check(_campaign.TimeControlMode == CampaignTimeControlMode.Stop, "lieutenant.task-slows: I stop the game while it is slowed: the answer doesn't start it again (" + _campaign.TimeControlMode + ")");
            // I pause and go on at the speed the danger had set: that is no speed I pressed, the answer gives mine back
            Pace(CampaignTimeControlMode.StoppableFastForward);
            m = Danger();
            Look();
            CampaignTimeControlMode set = _campaign.TimeControlMode;
            Pace(CampaignTimeControlMode.Stop);
            Look();
            Pace(set);
            Look();
            slow = !Fast();
            Tells(Number(m), "", "Dale holds.");
            Look();
            _check(slow && _campaign.TimeControlMode == CampaignTimeControlMode.StoppableFastForward, "lieutenant.task-slows: I pause and go on at the speed the danger had set: it stays slow until the answer, and then goes on as fast as before (" + _campaign.TimeControlMode + ")");
            // taken back while it is slowed
            Pace(CampaignTimeControlMode.StoppableFastForward);
            m = Danger();
            Look();
            slow = !Fast();
            FrontTalk.TakeBack("keep");
            Look();
            _check(slow && _campaign.TimeControlMode == CampaignTimeControlMode.StoppableFastForward, "lieutenant.task-slows: the task is taken back while the game is slowed for it: it goes on as fast as I had it (" + _campaign.TimeControlMode + ")");
        }

        private void Interval()
        {
            HandOver();                                    // its card says: every 2 days
            Tells(Number(_first), "", "The front is taken over.");
            // an army of it is attacked: that is told in its own hour, by the game's side when the task has nothing to say
            Mark();
            News("battle", "Gothmog attacks Beorn.", "lord_beorn", null, true);
            Look();
            if (Out() is JObject fight) Tells(Number(fight), "");
            Look();
            _check(Names_(string.Join("\n", InWindow().Concat(InLog())), _beorn), "lieutenant.task-reports: an army of it is attacked and the task's \"say\" is null: a line of it comes at once (" + Cut(string.Join(" / ", InWindow())) + ")");
            Mark();
            News("food", "Dain's food runs low.", "lord_dain");   // and this comes after that report
            // each hour's messages, answered with nothing to report
            double Until(double hours, string say, out int messages, out int early)
            {
                double at = double.NaN, from = _now;
                messages = early = 0;
                for (int h = 1; h <= hours; h++)
                {
                    _ahead += TimeSpan.FromMinutes(1);   // nothing is awaited here from one hour to the next
                    At(from + h);
                    if (h % 7 == 0) News("quiet", "Nothing much at " + _now);
                    Look();
                    JObject m = Out();
                    if (m == null) continue;
                    messages++;
                    bool due = (bool?)m["report_due"] == true;
                    if (due && h < 48) early++;
                    if (due && double.IsNaN(at)) at = h;
                    Tells(Number(m), "", due ? say : null);
                    if (due) return at;
                }
                return at;
            }
            double first = Until(72, null, out int sent, out int soon);
            Look();
            _check(soon == 0 && sent > 1, "lieutenant.task-report-days: no report is due before the card's two days have passed (" + soon + " of " + sent + " messages said so)");
            _check(first >= 48 && first <= 72, "lieutenant.task-reports: at the interval of its card, two days, a report is due (first said after " + first + " hours)");
            // it had nothing to say to that: the game's side makes the line out of what happened since the last report, and that counts
            _check(InLog().Count > 0 && InWindow().Count > 0, "lieutenant.task-reports: a report is due and the task's \"say\" is null: a line comes all the same (" + Cut(string.Join(" / ", InWindow())) + ")");
            string since = string.Join("\n", InWindow().Concat(InLog()));
            _check(Names_(since, _dain), "contract 3, report_due: out of what happened since the last report: Dain's food runs low (" + Cut(since, 500) + ")");
            _check(!Names_(since, _beorn), "contract 3, report_due: and not of what was reported in its own hour: Beorn's fight isn't told a second time (" + Cut(since, 500) + ")");
            JObject n = Out() ?? NextMessage();
            _check(n != null && (bool?)n["report_due"] != true, "lieutenant.task-reports: once it has reported, none is due any more (" + n?["report_due"] + ")");
            Tells(Number(n), "");
            double second = Until(72, "The front stands still.", out sent, out soon);
            _check(soon == 0 || second >= 40, "lieutenant.task-report-days: the next one is due two days after that report, not after the one before (after " + second + " hours more)");
            _check(!double.IsNaN(second), "lieutenant.task-reports: and it does come due again (after " + second + " hours more)");
        }

        private void AReport()
        {
            Runs();
            foreach (CampaignTimeControlMode mode in new[] { CampaignTimeControlMode.StoppableFastForward, CampaignTimeControlMode.StoppablePlay, CampaignTimeControlMode.UnstoppableFastForward })
            {
                JObject m = NextMessage();
                Pace(mode);
                Mark();
                _popups.Clear();
                string say = "The gate stands, and Dale is safe, " + mode + ".\nGirion lost forty men.", detail = "Brand went to Dale because its stores run low.";
                Tells(Number(m), "", say, detail);
                Look();
                List<string> log = InLog(), window = InWindow();
                _check(log.Count(l => l.Contains("The gate stands, and Dale is safe, " + mode + ".")) == 1, "lieutenant.task-report-where: the first line of a report stands in the message log, once (" + Cut(string.Join(" / ", log)) + ")");
                _check(!log.Any(l => l.Contains("Girion lost forty men.") || l.Contains(detail)), "lieutenant.task-report-where: only the first line does (" + Cut(string.Join(" / ", log)) + ")");
                string all = string.Join("\n", window);
                _check(all.Contains("The gate stands, and Dale is safe, " + mode + ".") && all.Contains("Girion lost forty men.") && all.Contains(detail), "lieutenant.task-report-where: the whole of it stands in my lieutenant's window (" + Cut(all) + ")");
                _check(_campaign.TimeControlMode == mode && _popups.Count == 0, "lieutenant.task-report-where: the game doesn't stop for it, and nothing pops up (" + mode + ", now " + _campaign.TimeControlMode + "; " + _popups.Count + " pop-ups)");
            }
            // nothing to report: nothing is said
            JObject q = NextMessage();
            Mark();
            Tells(Number(q), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string _) }));
            Clock();
            Look();
            _check(InLog().Count == 0, "contract 3, say: null means nothing to report, and nothing is told (" + Cut(string.Join(" / ", InLog())) + ")");
            // a single line without a second one
            q = NextMessage();
            Mark();
            Tells(Number(q), "", "All is quiet.");
            Look();
            _check(InLog().Count(l => l.Contains("All is quiet.")) == 1 && InWindow().Count(l => l.Contains("All is quiet.")) == 1, "lieutenant.task-report-where: a report of one line is told once in each place (" + InLog().Count + ", " + InWindow().Count + ")");
            // it is kept in the save's conversation
            Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
            string talk = Path.Combine(Paths.Data(Bridge.CampaignId), "lieutenant", "chat.jsonl"), kept = "";
            if (File.Exists(talk)) using (var fs = new FileStream(talk, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sr = new StreamReader(fs)) kept = sr.ReadToEnd();
            List<JObject> rows = kept.Split('\n').Where(l => l.Trim().Length > 0).Select(l => JObject.Parse(l)).ToList();
            _check(rows.Any(l => (string)l["k"] == "front" && (Text(l)).Contains("All is quiet.")) && rows.Any(l => (string)l["k"] == "front_card"), "contract 3, chat.jsonl: the save's conversation keeps what it told me (front) and its card (front_card) (" + string.Join(", ", rows.Select(l => (string)l["k"]).Distinct()) + ")");
        }

        /// <summary>What a message says of the orders that lord was given.</summary>
        private static string OrderOf(JObject m, Hero h) => m == null ? "" : m["orders"] is JArray l ? string.Join(" / ", l.Select(Text).Where(x => Names_(x, h))) : Text(m["orders"]);

        private void OrdersTold()
        {
            Runs();
            JObject m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string good) }), "Girion has his orders.");
            // the clock stands still: nothing of it has begun
            News("siege", "Dale is besieged.", null, "town_dale", true);
            Look();
            JObject still = Out();
            string waits = OrderOf(still, _girion);
            _check(waits.Length > 0, "lieutenant.task-gets: its next message says what became of the order it gave (" + Cut(Text(still?["orders"]), 400) + ")");
            Tells(Number(still), "");
            Clock();
            Look();
            _check(Came(good) != null && GuardsAt(_girion) == "castle_hold", "contract 3, for these checks: then the clock runs and Girion holds his order (" + Held(_girion) + ")");
            JObject ran = Out() ?? NextMessage();
            string runs = OrderOf(ran, _girion);
            _check(runs.Length > 0 && Shape(runs) != Shape(waits), "lieutenant.task-report-true: an order that hasn't begun is told in other words than one that runs (waiting: " + Cut(waits) + " | running: " + Cut(runs) + ")");
            // the same order twice, once taken by the game and once refused for what is written in it
            string After(string order, out string mark0)
            {
                JObject before = Out() ?? NextMessage();
                mark0 = Regex.Match(order, @"mark-\d+-").Value;
                Tells(Number(before), Gives(new[] { order }));
                Clock();
                Look();
                JObject then = Out() ?? NextMessage();
                Tells(Number(then), "");
                return Shape(OrderOf(then, _beorn));
            }
            Tells(Number(ran), "");
            string taken = After(Order("lord_beorn", "defend", "castle_hold", out string _), out string ok), refused = After(Order("lord_beorn", "defend", "castle_hold", out string _, "\"no_such_setting\": 5"), out string bad);
            _check(Came(ok) != null && Came(bad) != null, "contract 3, for these checks: both orders reached the game (" + ShownReached() + ")");
            _check(taken.Length > 0 && refused.Length > 0 && taken != refused, "lieutenant.task-report-true: an order the game refused is told in other words than one it took (taken: " + Cut(taken) + " | refused: " + Cut(refused) + ")");
        }

        private void AQuestion()
        {
            const string ask = "May I give Dale up and hold the gate alone?";
            Runs();
            JObject m = NextMessage();
            Mark();
            Tells(Number(m), "\"ask\": " + Q(ask), "Dale can't be held.");
            Look();
            _check(Standing().Contains(ask), "lieutenant.task-needs-me: a question of the task stands in the window (" + Cut(Standing(), 500) + ")");
            _check(Open().Contains(ask), "lieutenant.task-needs-me: and where I see it without a click, not on the card alone (" + Cut(Open(), 500) + ")");
            _check(string.Join("\n", InWindow().Concat(InLog())).Contains(ask) || Standing().Contains(ask), "lieutenant.task-reports: when it needs me I am told at once (" + Cut(string.Join(" / ", InWindow())) + ")");
            // many other lines come after it, hours pass, my lieutenant and I talk of other things
            for (int i = 0; i < 230; i++) LieutenantWindow.Add("Another line " + i, 0xFFC8C8C8u, false);
            Answer(Say("How is the harvest?"));
            At(_now + 5);
            Look();
            Wait(30);
            _check(Standing().Contains(ask), "lieutenant.task-needs-me: it stands there until I answer, whatever else is said meanwhile (" + Cut(Standing(), 500) + ")");
            // until then it goes on within its card
            m = Out() ?? NextMessage();
            _check(m != null, "lieutenant.task-needs-me: the task goes on meanwhile and has its news (" + Kind(m) + ")");
            _check(Standing().Contains(ask), "lieutenant.task-needs-me: a message to the task doesn't take the question away (" + Cut(Standing(), 500) + ")");
            _check(Text(m?["question"]).Contains(ask), "contract 3, question: its messages say which question still stands (" + Cut(Text(m?["question"])) + ")");
            // written again it is the same question
            int lines = InLog().Count(l => l.Contains(ask));
            Tells(Number(m), "\"ask\": " + Q(ask));
            Look();
            _check(Standing().Contains(ask) && InLog().Count(l => l.Contains(ask)) == lines, "contract 3, ask: written again it is the same question: it stands, and I am not told a second time (" + InLog().Count(l => l.Contains(ask)) + " lines, " + lines + " before)");
            // I answer
            Answer(Say("No, hold both."), Task("tell", null, "\"words\": \"No, hold both.\""));
            Look();
            JObject mine = Out();
            _check(Text(mine?["words"]).Contains("No, hold both."), "lieutenant.task-told-to-other: my answer goes to the task (" + Kind(mine) + ")");
            Tells(Number(mine), "\"ask\": null", "Both are held.");
            Look();
            _check(!Standing().Contains(ask), "lieutenant.task-needs-me: answered, it stands there no more (" + Cut(Standing(), 500) + ")");
            // another one takes the place of the one before
            m = Out() ?? NextMessage();
            Tells(Number(m), "\"ask\": \"Shall Dain ride to Bree?\"");
            m = NextMessage();
            Tells(Number(m), "\"ask\": \"Shall Beorn ride to Bree?\"");
            Look();
            _check(Standing().Contains("Shall Beorn ride to Bree?"), "lieutenant.task-needs-me: the newest question stands (" + Cut(Standing(), 500) + ")");
            m = Out() ?? NextMessage();
            Tells(Number(m), "\"ask\": null");
            Look();
            _check(!Standing().Contains("Shall Beorn ride to Bree?"), "contract 3, ask: null means that it is settled: it stands no more, without a word of mine (" + Cut(Standing(), 500) + ")");
            m = NextMessage();
            Tells(Number(m), "\"ask\": \"Shall Beorn ride to Bree?\"");
            // the task ends: there is nothing left to answer
            FrontTalk.TakeBack("keep");
            Look();
            _check(!Standing().Contains("Shall Beorn ride to Bree?"), "lieutenant.task-needs-me: with the task its question is gone (" + Cut(Standing(), 500) + ")");
        }

        private void LieutenantHears()
        {
            Runs();
            Answer(Say("How stands the war?"));
            JObject m = NextMessage();
            Tells(Number(m), Gives(new[] { Order("lord_girion", "defend", "castle_hold", out string mark), Order("lord_elf", "defend", "town_dale", out string over) }) + ", \"ask\": \"May I take Cirith Ungol as well?\"", "The vale is ours but for the castle.");
            Clock();
            Look();
            int n = Say("What does the front do?");
            string all = Text(_letter);
            _check(all.Contains("The vale is ours but for the castle."), "lieutenant.task-told-to-other: what the task reported goes with my next words to my lieutenant (" + Cut(Text(_letter?["front"]), 500) + ")");
            _check(all.Contains("May I take Cirith Ungol as well?"), "lieutenant.task-told-to-other: what it asked too (" + Cut(Text(_letter?["front"]), 500) + ")");
            _check(_letter.Descendants().OfType<JValue>().Any(v => !v.Path.StartsWith("party_ai", StringComparison.Ordinal) && v.Type == JTokenType.String && Names_((string)v, _girion) && Place_((string)v, _castle)), "lieutenant.task-told-to-other: and what it did, Girion's order (" + Cut(Text(_letter?["front"]), 500) + ")");
            _check(Regex.IsMatch(all, @"proposal \d+") && Names_(all, _elf), "contract 3, agree: and what it proposed, with the number by which my yes can name it (" + Cut(Text(_letter?["front"]), 500) + ")");
            // written side by side
            _check(Lieutenant.Thinking && (string)_letter?["said"] == "What does the front do?", "contract 3, for these checks: my lieutenant thinks (" + Lieutenant.Thinking + ")");
            News("siege", "Dale is besieged.", null, "town_dale", true);
            Look();
            m = Out();
            _check(m != null, "lieutenant.task-own-talk: the task's message doesn't wait for my lieutenant's answer to me (" + Kind(m) + ")");
            Answer(n);
            int mine = Say("And now?");
            _check(mine > n, "lieutenant.task-own-talk: nor do my words wait for the task's answer (#" + mine + ")");
            Answer(mine);
        }

        private void WithoutATask()
        {
            // no task was ever handed over in this game
            string[] tells = { "front", "task" };
            int n = Say("How stands the war?");
            string[] names = _letter.Properties().Select(p => p.Name).ToArray();
            _check(!names.Any(p => Says(p, tells)), "lieutenant.task-alone: without a task my lieutenant's message has no field of one (" + string.Join(", ", names) + ")");
            Answer(n, Gives(Order("lord_girion", "defend", "castle_hold", out string mark)));
            Clock();
            News("siege", "Dale is besieged.", null, "town_dale", true);
            Look();
            Wait(2 * Waits + 60);
            Hours(30);
            AgentChannel.AgentOrder a = Came(mark);
            _check(a != null && !a.Front && a.Of == null, "lieutenant.task-alone: an order of my lieutenant's is as it was: Front is false, Of empty (" + ShownReached() + ")");
            _check(Lines("lieutenant").Contains("chat-" + n + ".json order 1 (") && GuardsAt(_girion) == "castle_hold", "lieutenant.task-alone: and has its line in my lieutenant's receipts.log (" + Cut(Lines("lieutenant")) + ")");
            _check(!File.Exists(Path.Combine(Front, "chat.json")) && !File.Exists(Path.Combine(Front, "receipts.log")), "lieutenant.task-alone: nothing is written for a task, whatever happens on the map");
            var vm = new LieutenantVM();
            vm.Refresh();
            _check(FrontTalk.Line() == null && !vm.HasFront && !vm.FrontCardShown && string.IsNullOrEmpty(vm.FrontText), "lieutenant.task-seen: the window has no line of a task (" + FrontTalk.Line() + ", " + vm.HasFront + ", " + vm.FrontText + ")");
            _check(FrontTalk.KeepForSave() == null || FrontTalk.KeepForSave().Count == 0, "contract 3, KeepForSave: nothing of a task is kept (" + Text(FrontTalk.KeepForSave()) + ")");
            FrontTalk.Mine("lord_girion", "by a check");
            FrontTalk.TakeBack("guard");
            Tells(1, Gives(new[] { Order("lord_brand", "goto", "town_dale", out string none) }));
            Clock();
            Look();
            _check(Came(none) == null && Held(_brand) == "no order" && GuardsAt(_girion) == "castle_hold", "contract 3: with no task there, my own order, taking it back and an answer to it do nothing (" + AllHeld() + "; " + ShownReached() + ")");
            // once it is over and my lieutenant has heard of it, everything is as before
            Runs();
            FrontTalk.TakeBack("keep");
            Look();
            Answer(Say("The front is mine again."));
            Say("How stands the war?");
            string[] later = _letter.Properties().Select(p => p.Name).ToArray();
            _check(!later.Any(p => Says(p, tells)), "lieutenant.task-alone: with the task over and told, my lieutenant's message has no field of one either (" + string.Join(", ", later) + ")");
        }

        // ---------- the window, and the end ----------

        private void TheWindow()
        {
            Runs();
            JObject m = NextMessage();
            double reported = _now;
            Tells(Number(m), "", "The front stands.");
            Look();
            At(_now + 49);
            Hours(1);
            string line = FrontTalk.Line();
            int men = Men(_girion) + Men(_brand) + Men(_beorn) + Men(_dain);
            _check(line != null && line.Trim().Length > 0 && !line.Contains("\n"), "lieutenant.task-seen: the running task is named in one line (" + line + ")");
            _check(Says(line, "orc front"), "lieutenant.task-seen: by its name (" + line + ")");
            _check(Counts(line, 4) && Counts(line, men), "lieutenant.task-seen: with its lords, 4, and their men, " + men + " (" + line + ")");
            _check(When_(line, reported), "lieutenant.task-seen: and when it last reported, " + BannerlordAgents.Text.When(reported) + " (" + line + ")");
            var vm = new LieutenantVM();
            vm.Refresh();
            _check(vm.HasFront && (vm.FrontText ?? "").Contains(line.Trim()) && !vm.FrontCardShown, "contract 3, the window's data: HasFront, its text, and the card not shown yet (" + vm.HasFront + ", " + vm.FrontText + ", " + vm.FrontCardShown + ")");
            vm.ExecuteFront();
            string text = vm.FrontCardText;
            _check(vm.FrontCardShown && NotOn(text).Length == 0, "lieutenant.task-seen: a click on the line shows its card with places and lords (" + vm.FrontCardShown + "; missing: " + NotOn(text) + ")");
            _check(Regex.IsMatch(text ?? "", @"(?<!\d)(0?[.,]60?|60)(?!\d)"), "lieutenant.task-card: the card says when an army pulls back (" + Cut(text, 700) + ")");
            _check(Says(text, "the vale is ours"), "lieutenant.task-card: and what ends it (" + Cut(text, 700) + ")");
            // it follows what happens
            FrontTalk.Mine("lord_dain", "by a check");
            Hours(1);
            vm.Refresh();
            line = FrontTalk.Line();
            _check(Counts(line, 3) && Counts(line, men - Men(_dain)) && !Names_(vm.FrontCardText, _dain), "lieutenant.task-seen: after one has left, the line counts 3 lords and " + (men - Men(_dain)) + " men, and the card has him no more (" + line + "; " + Cut(vm.FrontCardText, 500) + ")");
            // one is taken: he stays on the card but leads nobody
            Captured(_beorn);
            Hours(1);
            line = FrontTalk.Line();
            _check(Counts(line, Men(_girion) + Men(_brand)) && !Counts(line, men - Men(_dain)), "lieutenant.task-seen: the men of one who was taken aren't counted (" + line + ")");
            _check(Now != null && Now.Lords.Contains("lord_beorn"), "lieutenant.task-lord-gone: he stays on its card (" + State() + ")");
            vm.ExecuteFront();
            _check(vm.HasFront, "lieutenant.task-seen: the line stays while the task runs (" + vm.HasFront + ")");
        }

        private void ItsEnd()
        {
            foreach (KeyValuePair<string, string> x in new Dictionary<string, string> { ["its goal is reached"] = "Minas Morgul is ours.", ["its goal is out of reach"] = "Minas Morgul can't be taken any more." })
            {
                Anew();
                Runs();
                JObject m = NextMessage();
                Tells(Number(m), Gives(new[] { Order("lord_dain", "defend", "castle_hold", out string mark) }));
                Clock();
                m = Out() ?? NextMessage();
                Mark();
                bool says = x.Key == "its goal is reached";
                Tells(Number(m), "\"ended\": " + Q(x.Value), says ? "The vale is ours." : null);
                Look();
                string told = string.Join("\n", InWindow().Concat(InLog()));
                _check(says ? Says(told, "The vale is ours.") : Says(told, "orc front", x.Value.TrimEnd('.')), "lieutenant.task-ends: " + x.Key + ": a last report says so (" + Cut(told) + ")");
                _check(InLog().Count > 0, "lieutenant.task-report-where: " + x.Key + ": also in the message log (" + InLog().Count + " lines)");
                Over("lieutenant.task-ends", x.Key);
                Settle();
                _check(GuardsAt(_dain) == "castle_hold" && GuardsAt(_brand) == "town_dale" && GuardsAt(_girion) == "castle_hold" && GuardsAt(_beorn) == "castle_hold", "lieutenant.task-ends: " + x.Key + ": its lords guard where they are, or the nearest place of ours (" + AllHeld() + ")");
                News("siege", "Dale is besieged.", null, "town_dale", true);
                Look();
                Reached.Clear();
                Tells(Number(m) + 1, Gives(new[] { Order("lord_girion", "goto", "town_dale", out string late) }));
                Clock();
                _check(Out() == null && Came(late) == null, "lieutenant.task-ends: " + x.Key + ": nothing goes to it and nothing comes from it any more (" + ShownReached() + ")");
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
                string talk = Path.Combine(Paths.Data(Bridge.CampaignId), "lieutenant", "chat.jsonl"), kept = "";
                if (File.Exists(talk)) using (var fs = new FileStream(talk, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sr = new StreamReader(fs)) kept = sr.ReadToEnd();
                _check(kept.Contains("\"front_ended\""), "contract 3, chat.jsonl: the save's conversation keeps its end (front_ended)");
            }

            // no lord is left: I have ordered each of them myself
            Anew();
            Runs();
            Mark();
            foreach (string l in new[] { "lord_girion", "lord_brand", "lord_beorn" }) FrontTalk.Mine(l, "by a check");
            Look();
            _check(Now != null, "lieutenant.task-ends: with one lord left it goes on (" + State() + ")");
            FrontTalk.Mine("lord_dain", "by a check");
            Look();
            _check(Now == null && FrontTalk.Line() == null, "lieutenant.task-ends: with no lord left on its card it ends (" + State() + ")");
            _check(Says(string.Join("\n", InWindow().Concat(InLog())), "orc front") && InLog().Count > 0, "lieutenant.task-ends: and a last report says so (" + Cut(string.Join(" / ", InWindow().Concat(InLog()))) + ")");

            // they die or leave my realm
            Anew();
            Runs();
            Dies(_girion);
            Hours(1);
            _check(Now != null && !Now.Lords.Contains("lord_girion") && Now.Lords.Count == 3, "lieutenant.task-lord-gone: one who dies is struck off (" + State() + ")");
            string gone = NextSay();
            _check(Names_(gone, _girion), "lieutenant.task-lord-gone: and the task is told (" + Cut(gone) + ")");
            Captured(_brand);
            Hours(1);
            _check(Now != null && Now.Lords.Contains("lord_brand"), "lieutenant.task-lord-gone: one who is taken stays on the card (" + State() + ")");
            Put(_brand, "_heroState", Hero.CharacterStates.Active);
            Raises(_brand, 150, 100, 90);
            Hours(1);
            JObject after = Out() ?? NextMessage();
            Reached.Clear();
            Tells(Number(after), Gives(new[] { Order("lord_brand", "defend", "town_dale", out string anew) }));
            Clock();
            _check(Came(anew) != null && GuardsAt(_brand) == "town_dale", "lieutenant.task-lord-gone: once he leads a party again the task may order him again (" + ShownReached() + "; " + Held(_brand) + ")");
            Clan c = _beorn.Clan;
            ((MBList<Clan>)Field(typeof(Kingdom), "_clans").GetValue(_my)).Remove(c);
            Put(c, "_kingdom", _rohan);
            ((MBList<Clan>)Field(typeof(Kingdom), "_clans").GetValue(_rohan)).Add(c);
            Hours(1);
            _check(Now != null && !Now.Lords.Contains("lord_beorn"), "lieutenant.task-lord-gone: one whose house leaves my realm is struck off (" + State() + ")");
            Mark();
            Dies(_dain);
            Dies(_brand);
            Hours(1);
            _check(Now == null, "lieutenant.task-ends: when the last one is dead or gone, the task ends (" + State() + ")");
            _check(InLog().Count > 0, "lieutenant.task-ends: and I am told (" + Cut(string.Join(" / ", InLog())) + ")");
        }
    }
}
