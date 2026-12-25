using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Map;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// What I do by hand with a lord an order of my lieutenant's holds (Dec 25; orders.rulers-waiting, orders.ruler-first, orders.over; ontology/contracts/order-any.md): an order in Party AI
        /// Controls or added to its queue, a raid ordered in my own talk, "Act as you see fit", a call to an army. The plain rules first, then the way through PacLink and Orders on the game's own types,
        /// bare, in a domain that finds the game's DLLs (read only, no game started), with small stand-ins for the two mods, which are reached by name.
        /// </summary>
        private static void RulersOwnOrderChecks()
        {
            object a = new object(), b = new object(), c = new object(), ours = new object();
            Check(PacRules.Added(new[] { a, b }, new[] { a, b }, ours) == null && PacRules.Added(new object[0], new[] { a }, ours) == null && PacRules.Added(null, null, null) == null && PacRules.Added(new[] { a, ours }, new[] { a }, ours) == null,
                  "orders.rulers-waiting: what stood in his queue before, and ours in it, is nothing I have added");
            Check(ReferenceEquals(PacRules.Added(new[] { a, b, c }, new[] { a }, ours), b) && ReferenceEquals(PacRules.Added(new[] { b, a }, new[] { a }, null), b) && ReferenceEquals(PacRules.Added(new[] { c }, null, ours), c),
                  "orders.rulers-waiting: what is new in his queue since the last look is an order I gave, the first of several");
            string Did(bool order, bool raids, bool commanded, bool was, bool called = false) => PacRules.Did(order, raids, commanded, was, called).ToString();
            Check(Did(false, false, true, true) == "Nothing" && Did(false, false, false, false) == "Nothing" && Did(true, false, true, true) == "Order" && Did(true, false, false, true) == "Order" && Did(false, true, true, false) == "Raid" && Did(true, true, true, true) == "Raid"
                  && Did(false, false, false, true) == "LetGo" && Did(false, true, false, true) == "LetGo"
                  && Did(false, false, true, true, true) == "LetGo" && Did(true, true, true, true, true) == "LetGo", "orders.ruler-first: what I have done by hand: nothing, an order, a raid, or let him go (off the list of those I order, also in the middle of a raid; or called to the army I lead)");
            string Stands(bool order, bool raids, bool commanded, bool raided, bool leads = false, bool waited = false) => PacRules.Stands(order, raids, commanded, raided, leads, waited).ToString();
            Check(Stands(true, false, true, false) == "Order" && Stands(false, true, true, true) == "Raid" && Stands(false, false, true, false) == "Over" && Stands(false, false, true, true) == "Over" && Stands(false, false, false, true) == "Over"
                  && Stands(false, false, false, false) == "LetGo" && Stands(false, true, false, true) == "LetGo", "orders.over: my own order to him goes on, is over (a raid's end takes him off that list by itself), or I let him go");
            Check(Stands(false, false, true, true, true) == "Waits" && Stands(false, false, true, false, true, true) == "Waits" && Stands(false, false, true, false, true) == "Over" && Stands(false, false, true, false, false, true) == "Over"
                  && Stands(false, false, false, false, true, true) == "LetGo" && Stands(true, false, true, false, true, true) == "Order" && Stands(false, true, true, false, true, true) == "Raid",
                  "orders.over: a lord who leads an army I raised waits for my orders after a raid, until I give one, the army is no more, or I let him go; after another order of mine he goes on guard");

            Check(OrderRules.ChatOf("chat-12.json") == 12 && OrderRules.ChatOf(@"C:\orders\chat-7.json") == 7 && OrderRules.ChatOf("then") == null && OrderRules.ChatOf("order-12.json") == null && OrderRules.ChatOf("chat-.json") == null && OrderRules.ChatOf("chat-1b.json") == null && OrderRules.ChatOf(null) == null,
                  "which of my messages an order answers is read from its answer's file, and from no other");

            AppDomain own = AppDomain.CreateDomain("the ruler's own orders", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (RulersOwnOrderBench)own.CreateInstanceAndUnwrap(typeof(RulersOwnOrderBench).Assembly.FullName, typeof(RulersOwnOrderBench).FullName);
                foreach (string line in bench.Run()) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>My own orders to my lieutenant's lords, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class RulersOwnOrderBench : MarshalByRefObject
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private readonly List<string> _lines = new List<string>();

        public string[] Run()
        {
            InstalledGame.Find();
            return Checks();
        }

        private string[] Checks()
        {
            try { new Walk((ok, what) => _lines.Add((ok ? "+" : "-") + what)).Run(); }
            catch (Exception e) { _lines.Add("-the ruler's own orders could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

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

        private static void Lists(object of)
        {
            for (Type t = of.GetType(); t != null; t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(All))
                    if (!f.IsStatic && f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(MBList<>) && f.GetValue(of) == null) f.SetValue(of, Activator.CreateInstance(f.FieldType));
        }

        /// <summary>What the bridge hears of armies from the game (BridgeBehavior).</summary>
        private sealed class Heard : CampaignEventReceiver
        {
            public override void OnPartyJoinedArmy(MobileParty p) => Orders.JoinedArmy(p);
            public override void OnPartyRemovedFromArmy(MobileParty p) => Orders.LeftArmy(p);
        }

        /// <summary>Calling a lord to an army costs nothing here, and nobody is too far away for it.</summary>
        private sealed class FreeCalls : DefaultArmyManagementCalculationModel
        {
            public override int CalculatePartyInfluenceCost(MobileParty armyLeaderParty, MobileParty party) => 0;
            public override float MaximumDistanceToCallToArmy => float.MaxValue;
        }

        private sealed class NoRoads : DefaultMapDistanceModel
        {
            public override (Settlement, bool) GetClosestEntranceToFace(PathFaceRecord face, MobileParty.NavigationType navigationCapabilities) => (null, false);
        }

        /// <summary>My realm with a castle and vassals, my lieutenant, and a village of Mordor's.</summary>
        private sealed class Walk
        {
            private readonly Action<bool, string> _check;
            private readonly MBList<MobileParty> _parties = new MBList<MobileParty>();
            private readonly MBList<Hero> _heroes = new MBList<Hero>();
            private Kingdom _my;
            private Settlement _castle, _other, _village;
            private Campaign _campaign;
            private Clan _mine;
            private int _lords;

            public Walk(Action<bool, string> check) => _check = check;

            public void Run()
            {
                World();
                foreach (Action part in new Action[] { AddedToTheQueue, InForce, BeforeASave, Raid, LetGo, MineIsOver, CalledToAnArmy, LeadsAnArmy, OnMyArmyScreen, MyClanInAnothersArmy, TheLaterWord, TheLaterWordForArmies, NoLongerMine, TheGamesEvents, TheLieutenantsLater, NothingByHand })
                    try { part(); }
                    catch (Exception e) { _check(false, "the ruler's own orders: " + part.Method.Name + " could be walked to its end: " + e.ToString().Replace("\r\n", " | ")); }
            }

            // ---------- the world ----------

            private void World()
            {
                var campaign = Bare<Campaign>();
                object time = FormatterServices.GetUninitializedObject(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker"));
                Put(null, "TimeTicksPerHour", 1000L, typeof(CampaignTime));
                Put(time, "_numTicks", Field(typeof(CampaignTime), "_numTicks").GetValue(CampaignTime.Hours(112000)));
                Put(campaign, "MapTimeTracker", time);
                Put(campaign, "CampaignEventDispatcher", Activator.CreateInstance(typeof(CampaignEventDispatcher), All, null, new object[] { new CampaignEventReceiver[] { new Heard() } }, null));
                var models = Bare<GameModels>();
                Put(models, "ArmyManagementCalculationModel", Bare<FreeCalls>());
                Put(models, "MapDistanceModel", Bare<NoRoads>());
                Put(models, "PartyNavigationModel", Bare<DefaultPartyNavigationModel>());
                Put(campaign, "_gameModels", models);
                var objects = Bare<CampaignObjectManager>();
                Put(objects, "_mobileParties", _parties);
                Put(objects, "_lordParties", _parties);
                Type kinds = typeof(CampaignObjectManager).GetNestedType("CampaignObjectType`1", BindingFlags.NonPublic).MakeGenericType(typeof(Hero));
                Array finders = Array.CreateInstance(typeof(CampaignObjectManager).GetNestedType("ICampaignObjectType", BindingFlags.NonPublic), 5);
                finders.SetValue(Activator.CreateInstance(kinds, All, null, new object[] { _heroes }, null), 1);
                Type partyKinds = typeof(CampaignObjectManager).GetNestedType("CampaignObjectType`1", BindingFlags.NonPublic).MakeGenericType(typeof(MobileParty));
                finders.SetValue(Activator.CreateInstance(partyKinds, All, null, new object[] { _parties }, null), 4);
                Put(objects, "_objects", finders);
                Put(campaign, "CampaignObjectManager", objects);
                Put(null, "Current", campaign, typeof(Campaign));
                _campaign = campaign;

                Kingdom Realm(string id) { var k = Bare<Kingdom>(); k.StringId = id; Put(k, "_clans", new MBList<Clan>()); Lists(k); return k; }
                _my = Realm("player_k");
                Clan mine = _mine = House("clan_mine", _my);
                Put(_my, "_rulingClan", mine);
                Hero me = Bare<Hero>();
                me.StringId = "main_hero";
                Put(me, "_clan", mine);
                Put(mine, "_leader", me);
                _heroes.Add(me);
                Put(campaign, "PlayerDefaultFaction", mine);
                var body = Bare<CharacterObject>();
                Put(body, "_heroObject", me);
                var game = Bare<Game>();
                Put(game, "PlayerTroop", body);
                Put(null, "_current", game, typeof(Game));
                MBObjectManager.Init();
                MBObjectManager.Instance.RegisterType<Settlement>("Settlement", "Settlements", 4u);
                Settlement Place(string id) { var s = Bare<Settlement>(); s.StringId = id; MBObjectManager.Instance.RegisterObject(s); return s; }
                _castle = Place("castle_mine");
                _other = Place("castle_other");
                _village = Place("village_mordor");
                Bridge.Seats = new List<Kingdom> { _my };
                Bridge.Configs = new List<AgentConfig> { new AgentConfig { Realm = "player_k", Kind = "lieutenant", Mode = "live" } };
                PartyAIControls.SubModule.PartySettingsManager = new PartyAIControls.CampaignBehaviors.PartyAIClanPartySettingsManager();
                Settings.Agent = "live";
                PacLink.Reset(null);
            }

            private static Clan House(string id, Kingdom realm)
            {
                var c = Bare<Clan>();
                c.StringId = id;
                Put(c, "_kingdom", realm);
                Lists(c);
                ((MBList<Clan>)Field(typeof(Kingdom), "_clans").GetValue(realm)).Add(c);
                return c;
            }

            /// <summary>A vassal of mine with a party of his own, whom nobody has ordered yet.</summary>
            private Hero Lord(out MobileParty p, bool mine = false)
            {
                string id = "vassal_" + ++_lords;
                Clan of = mine ? _mine : House("clan_" + id, _my);
                var h = Bare<Hero>();
                h.StringId = id;
                Put(h, "_clan", of);
                if (!mine) Put(of, "_leader", h);
                ((MBList<Hero>)of.Heroes).Add(h);
                _heroes.Add(h);
                p = Bare<MobileParty>();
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

            // ---------- what my lieutenant, I and the two mods do ----------

            /// <summary>My lieutenant orders him to defend my castle; the receipt's words.</summary>
            private string Lieutenant(Hero h, MobileParty p, string at = "castle_mine")
            {
                var o = new ToolOrder { Tool = "defend", Lord = h.StringId, LordName = h.StringId, Party = p.StringId, At = at };
                var a = new AgentChannel.AgentOrder { Lord = h.StringId, Do = "defend", At = at };
                string status = "refused";
                return status + ": " + Orders.GiveTool(h, p, Library.Get("defend"), o, a, _my, "agent", "defend " + at, h.StringId + " defend " + at, new List<string>(), ref status);
            }

            private static PartyAIControls.PartyAIClanPartySettings Panel(Hero h) => PartyAIControls.SubModule.PartySettingsManager.Settings(h);
            private PartyAIControls.PAICustomOrder Order(string kind, Settlement at = null) => new PartyAIControls.PAICustomOrder(at, (PartyAIControls.PAICustomOrder.OrderType)Enum.Parse(typeof(PartyAIControls.PAICustomOrder.OrderType), kind));
            private static string Shows(Hero h) => Panel(h).Order is PartyAIControls.PAICustomOrder o ? o.Behavior + " " + (o.Target as Settlement)?.StringId : "nothing";
            private static string Say(Hero h, MobileParty p) => Shows(h) + ", " + Panel(h).OrderQueue.Count + " in the queue, " + (Orders.Holds(p) ? "ours holds him" : "ours has ended") + ", his AI " + (p.Ai.DoNotMakeNewDecisions ? "off" : "on");

            /// <summary>The panel's own way to give an order: at the end of the queue while one is in force.</summary>
            private static void InThePanel(Hero h, PartyAIControls.PAICustomOrder o) { if (Panel(h).HasActiveOrder) Panel(h).OrderQueue.Add(o); else Panel(h).SetOrder(o); }

            /// <summary>My talk with a lord: a raid, an order, "Act as you see fit" (the talk's own steps).</summary>
            private static void Clear(Hero h) { Panel(h).OrderQueue.Clear(); Panel(h).FallbackOrder = null; Panel(h).ClearOrder(); }
            private void TellToRaid(Hero h, MobileParty p)
            {
                TFAOMFixes.VassalOrders.Commanded.Add(h.StringId);
                Clear(h);
                p.Ai.SetDoNotMakeNewDecisions(true);
                TFAOMFixes.VassalArmies.Raiding[h.StringId] = _village.StringId;
            }
            private static void Tell(Hero h, PartyAIControls.PAICustomOrder o) { TFAOMFixes.VassalArmies.Raiding.Remove(h.StringId); TFAOMFixes.VassalOrders.Commanded.Add(h.StringId); Clear(h); Panel(h).SetOrder(o); }
            private static void TellAsHeSeesFit(Hero h, MobileParty p) { Clear(h); TFAOMFixes.VassalOrders.Commanded.Remove(h.StringId); p.Ai.SetDoNotMakeNewDecisions(false); }
            private static void RaidIsOver(Hero h, MobileParty p) { TFAOMFixes.VassalArmies.Raiding.Remove(h.StringId); TellAsHeSeesFit(h, p); }

            /// <summary>The hour's look for lords whom nothing of ours leads any more; how many it sent on guard: after my own order, and out of an army.</summary>
            private static (long Mine, long Army) Hour()
            {
                long mine = Diag.CountOf(OfMine), army = Diag.CountOf(OfArmy);
                typeof(Orders).GetMethod("OutOfArmies", All).Invoke(null, null);
                return (Diag.CountOf(OfMine) - mine, Diag.CountOf(OfArmy) - army);
            }
            private const string OfMine = "order:the ruler's own over, on guard", OfArmy = "army:lords out of it, on guard";

            private static List<JObject> Written(Hero h) => Orders.KeepForSave().Where(r => (string)r["lord"] == h.StringId).ToList();

            // ---------- the checks ----------

            private void AddedToTheQueue()
            {
                Hero h = Lord(out MobileParty p);
                PacLink.LookAtAll();
                string first = Lieutenant(h, p);
                bool shown = Orders.Holds(p) && Shows(h) == "DefendSettlement castle_mine";
                PartyAIControls.PAICustomOrder mine = Order("PatrolAroundPoint", _other);
                InThePanel(h, mine);
                PacLink.LookAtAll();
                _check(shown && !Orders.Holds(p) && ReferenceEquals(Panel(h).Order, mine) && Panel(h).OrderQueue.Count == 0,
                       "orders.ruler-first: ours shows in the panel and I give him another order there, which the panel puts at the end of his queue: ours ends, and mine is in force (" + first + "; " + Say(h, p) + ")");
                // others waited there before ours began, and one my lieutenant puts there
                h = Lord(out p);
                PartyAIControls.PAICustomOrder old = Order("PatrolClanLands");
                Panel(h).OrderQueue.Add(old);
                Lieutenant(h, p);
                PacLink.LookAtAll();
                PacLink.Hourly();
                bool waits = Orders.Holds(p) && Panel(h).OrderQueue.Count == 1;
                mine = Order("StayInSettlement", _other);
                InThePanel(h, mine);
                PacLink.LookAtAll();
                _check(waits && !Orders.Holds(p) && ReferenceEquals(Panel(h).Order, mine) && Panel(h).OrderQueue.SequenceEqual(new[] { old }), "orders.rulers-waiting: what waited in his queue before ours began doesn't end it; what I add behind that does (" + Say(h, p) + ")");
                h = Lord(out p);
                Lieutenant(h, p);
                string status = "refused";
                string said = PacLink.Apply(h, p, JObject.Parse("{\"queue\": [{\"do\": \"patrol_lands\"}]}"), _my, false, ref status);
                PacLink.LookAtAll();
                _check(status == "applied" && Orders.Holds(p) && Panel(h).OrderQueue.Count == 1 && Shows(h) == "DefendSettlement castle_mine", "orders.rulers-waiting: what my lieutenant puts in his queue isn't mine: his order goes on (" + status + ": " + said + "; " + Say(h, p) + ")");
                // mine is added, and ours ends by itself before the next look
                h = Lord(out p);
                Lieutenant(h, p);
                mine = Order("PatrolAroundPoint", _other);
                InThePanel(h, mine);
                Orders.EndFor(p, "it is over", "tool done");
                _check(!Orders.Holds(p) && ReferenceEquals(Panel(h).Order, mine), "orders.ruler-first: I give him one there and ours ends by itself before the next look: mine is in force (" + Say(h, p) + ")");
            }

            /// <summary>He would go on guard by himself now: does that give way to what leads him?</summary>
            private bool GivesWay(Hero h) => (bool)typeof(Orders).GetMethod("GivesWay", All).Invoke(null, new object[] { h, _my, "agent", 1, "when his order ended" });

            /// <summary>His order is over, and the next one my lieutenant named is to start.</summary>
            private void Next(Hero h, JObject then) => typeof(Orders).GetMethod("StartNext", All).Invoke(null, new object[] { h, _my, "agent", 1, then, null, (Action<string>)(why => { }) });

            private void InForce()
            {
                Hero h = Lord(out MobileParty p);
                Lieutenant(h, p);
                PartyAIControls.PAICustomOrder mine = Order("StayInSettlement", _other);
                Tell(h, mine);
                bool gives = PacLink.LookAt(p);
                _check(gives && !Orders.Holds(p) && ReferenceEquals(Panel(h).Order, mine), "orders.ruler-first: I give him an order by talking to him: ours ends before it makes its next move (" + Say(h, p) + ")");
                h = Lord(out p);
                Lieutenant(h, p);
                mine = Order("PatrolAroundPoint", _other);
                InThePanel(h, mine);
                bool way = GivesWay(h);
                _check(way && !Orders.Holds(p) && ReferenceEquals(Panel(h).Order, mine), "orders.ruler-first: I have added one in the panel, and ours is over before the next look: the guard he would go on by himself gives way to mine (" + Say(h, p) + ")");
                // the same with a next order my lieutenant named before
                h = Lord(out p);
                Lieutenant(h, p);
                Tell(h, mine = Order("StayInSettlement", _other));
                Next(h, new JObject { ["do"] = "defend", ["at"] = "castle_mine" });
                _check(!Orders.Holds(p) && ReferenceEquals(Panel(h).Order, mine), "orders.ruler-first: I give him an order, and ours is over before the next look: the next order my lieutenant had named doesn't replace mine (" + Say(h, p) + ")");
                h = Lord(out p);
                Panel(h).OrderQueue.Add(Order("PatrolClanLands"));
                Lieutenant(h, p);
                Panel(h).FallbackOrder = Order("PatrolClanLands");
                _check(!GivesWay(h) && Orders.Holds(p), "orders.rulers-waiting: a queue and a backup order wait, and ours is over: the guard he goes on by himself gives way to neither (" + Say(h, p) + ")");
                // his backup order, and the first of his queue after he has joined an army
                h = Lord(out p);
                Lieutenant(h, p);
                Panel(h).FallbackOrder = Order("PatrolClanLands");
                Panel(h).ClearOrder();
                Panel(h).SetOrder(Panel(h).FallbackOrder);
                PacLink.LookAtAll();
                _check(Orders.Holds(p) && Shows(h) == "DefendSettlement castle_mine", "orders.rulers-waiting: his backup order has begun by itself: ours goes on and shows again (" + Say(h, p) + ")");
                h = Lord(out p);
                Panel(h).OrderQueue.Add(Order("PatrolClanLands"));
                Lieutenant(h, p);
                Joins(p, Lord(out MobileParty leader).PartyBelongedTo);
                Panel(h).ClearOrder();
                Panel(h).OrderQueue.Clear();
                PacLink.LookAtAll();
                _check(Orders.Holds(p) && Shows(h) == "nothing", "orders.rulers-waiting: he joins an army, and the first of his queue moves up by itself: it doesn't end ours, nor stay in force (" + Say(h, p) + ")");
                Leaves(p);
                Orders.EndFor(p, "it is over", "tool done");
            }

            private void BeforeASave()
            {
                Hero h = Lord(out MobileParty p), other = Lord(out MobileParty q);
                Lieutenant(h, p);
                Lieutenant(other, q);
                PartyAIControls.PAICustomOrder mine = Order("StayInSettlement", _other);
                Tell(h, mine);
                bool was = Bridge.Running;
                Bridge.Running = true;
                SaveMoment at;
                try { at = SaveMoment.Take(); }
                finally { Bridge.Running = was; }
                List<JObject> his = at?.Orders?.Where(r => (string)r["lord"] == h.StringId).ToList(), others = at?.Orders?.Where(r => (string)r["lord"] == other.StringId).ToList();
                _check(his != null && his.Count == 1 && (bool?)his[0]["to_ruler"] == true && others.Count == 1 && others[0]["to_ruler"] == null && ReferenceEquals(Panel(h).Order, mine),
                       "orders.ruler-first: I give him an order and save within the hour: the save has him under mine, not under ours, and the other lord's order as it was (" + (his == null ? "no list" : string.Join(" ", his.Select(r => r.ToString(Newtonsoft.Json.Formatting.None)))) + ")");
                PacLink.StripForSave();
                bool taken = !TFAOMFixes.VassalOrders.Commanded.Contains(other.StringId);
                PacLink.LookAtAll();
                _check(taken && Orders.Holds(q) && Shows(other) == "DefendSettlement castle_mine", "a save begins and never ends: at the next look ours goes on and is shown, and nobody counts as let go (" + Say(other, q) + ")");
                Orders.EndFor(q, "it is over", "tool done");
            }

            private void Raid()
            {
                Hero h = Lord(out MobileParty p);
                Lieutenant(h, p);
                TellToRaid(h, p);
                PacLink.LookAtAll();
                bool first = !Orders.Holds(p) && p.Ai.DoNotMakeNewDecisions && Shows(h) == "nothing" && TFAOMFixes.VassalOrders.Commanded.Contains(h.StringId);
                string stands = Say(h, p);
                PacLink.Hourly();
                (long Mine, long Army) during = Hour();
                _check(first && Shows(h) == "nothing" && during.Mine == 0, "orders.ruler-first: I tell him to raid a village, which Party AI Controls has no order for: ours ends and isn't shown again, and his AI stays off for the raid (" + stands + ", then " + Say(h, p) + ")");
                RaidIsOver(h, p);
                (long Mine, long Army) after = Hour();
                _check(after.Mine == 1 && Hour().Mine == 0, "orders.over: the raid I sent him on is over: he goes on guard, once (" + after.Mine + ")");
                // a guard he would go on by himself, while he raids
                h = Lord(out p);
                Lieutenant(h, p);
                TellToRaid(h, p);
                bool way = GivesWay(h);
                stands = Say(h, p);
                _check(way && !Orders.Holds(p) && p.Ai.DoNotMakeNewDecisions, "orders.ruler-first: ours is over while he raids by my word: the guard he would go on by himself gives way, and his AI stays off for the raid (" + stands + ")");
                // told to stop in the middle of it
                TellAsHeSeesFit(h, p);
                Orders.AfterTalk();
                TFAOMFixes.VassalArmies.Raiding.Remove(h.StringId);
                after = Hour();
                _check(after.Mine == 0 && !p.Ai.DoNotMakeNewDecisions, "orders.ruler-first: in the middle of a raid I tell him to act as he sees fit: he is the game's, not on guard (" + after.Mine + ", " + Say(h, p) + ")");
            }

            private void LetGo()
            {
                Hero h = Lord(out MobileParty p);
                Lieutenant(h, p);
                bool on = TFAOMFixes.VassalOrders.Commanded.Contains(h.StringId);
                TellAsHeSeesFit(h, p);
                Orders.AfterTalk();
                string stands = Say(h, p);
                PacLink.Hourly();
                (long Mine, long Army) after = Hour();
                _check(on && !Orders.Holds(p) && !p.Ai.DoNotMakeNewDecisions && after.Mine == 0 && !PacLink.HasOrders(h) && !TFAOMFixes.VassalOrders.Commanded.Contains(h.StringId),
                       "orders.ruler-first: \"Act as you see fit\": ours ends at once and isn't given again, and he is the game's, not on guard (" + stands + ")");
                // after an order of mine
                h = Lord(out p);
                Lieutenant(h, p);
                Tell(h, Order("StayInSettlement", _other));
                PacLink.LookAtAll();
                TellAsHeSeesFit(h, p);
                after = Hour();
                _check(after.Mine == 0, "orders.ruler-first: the same said to a lord who carries out an order of mine: not on guard either (" + after.Mine + ")");
            }

            private void MineIsOver()
            {
                Hero h = Lord(out MobileParty p);
                Lieutenant(h, p);
                Tell(h, Order("PatrolAroundPoint", _other));
                PacLink.LookAtAll();
                long during = Hour().Mine;
                Panel(h).ClearOrder();
                long after = Hour().Mine, later = Hour().Mine;
                _check(during == 0 && after == 1 && later == 0, "orders.over: my own order to him is over: he goes on guard, once, and not before (" + during + ", " + after + ", " + later + ")");
            }

            private void CalledToAnArmy()
            {
                Hero h = Lord(out MobileParty p);
                Lieutenant(h, p);
                Hero lead = Lord(out MobileParty leader);
                TellAsHeSeesFit(h, p);   // the talk lets the lords it calls go, and then they ride to the army
                Joins(p, leader);
                PacLink.LookAtAll();
                bool ended = !Orders.Holds(p);
                (long Mine, long Army) during = Hour();
                Leaves(p);
                (long Mine, long Army) after = Hour();
                _check(ended && during.Mine + during.Army == 0 && after.Army == 1, "orders.ruler-first: I call him to an army: ours ends, and he goes on guard once he is out of that army (" + during.Army + ", " + after.Army + ", " + lead.StringId + ")");
            }

            private void LeadsAnArmy()
            {
                Hero h = Lord(out MobileParty p);
                Lieutenant(h, p);
                Joins(Lord(out _).PartyBelongedTo, p);
                Tell(h, Order("PatrolAroundPoint", _other));
                PacLink.LookAtAll();
                long during = Hour().Mine + Hour().Mine;
                Panel(h).ClearOrder();
                long after = Hour().Mine;
                _check(during == 0 && after == 1, "orders.over: he leads an army himself, and my own order to him is over: he goes on guard like any other (" + during + ", " + after + ")");
                // an army I raised, after a raid
                h = Lord(out p);
                Lieutenant(h, p);
                Joins(Lord(out _).PartyBelongedTo, p);
                TFAOMFixes.VassalArmies.Raised.Add(h.StringId);
                TellToRaid(h, p);
                PacLink.LookAtAll();
                during = Hour().Mine;
                TFAOMFixes.VassalArmies.Raiding.Remove(h.StringId);   // the talk's own end of a raid for such an army: he holds, still commanded, his AI still off
                long waits = Hour().Mine + Hour().Mine + Hour().Mine;
                JObject row = Written(h).FirstOrDefault();
                Leaves(p);
                TFAOMFixes.VassalArmies.Raised.Remove(h.StringId);
                after = Hour().Mine;
                _check(during == 0 && waits == 0 && (bool?)row?["waits"] == true && after == 1,
                       "orders.over: the army I raised is done with its raid: its leader waits for my orders, also over a save, and goes on guard once that army is no more (" + during + ", " + waits + ", " + row?.ToString(Newtonsoft.Json.Formatting.None) + ", " + after + ")");
                h = Lord(out p);
                Lieutenant(h, p);
                Joins(Lord(out _).PartyBelongedTo, p);
                TFAOMFixes.VassalArmies.Raised.Add(h.StringId);
                TellToRaid(h, p);
                PacLink.LookAtAll();
                Hour();
                TFAOMFixes.VassalArmies.Raiding.Remove(h.StringId);
                Hour();
                TellAsHeSeesFit(h, p);   // I disband that army
                Leaves(p);
                TFAOMFixes.VassalArmies.Raised.Remove(h.StringId);
                _check(Hour().Mine == 0, "orders.ruler-first: I disband the army that waits: its leader is the game's, as I tell him");
            }

            private void OnMyArmyScreen()
            {
                Hero h = Lord(out MobileParty p), before = Lord(out MobileParty q);
                MobileParty mine = Bare<MobileParty>(), others = Lord(out _).PartyBelongedTo;
                Put(_campaign, "MainParty", mine);
                try
                {
                    Joins(q, mine);
                    Lieutenant(h, p);
                    Lieutenant(before, q);
                    Joins(p, others);
                    Orders.JoinedArmy(p);
                    PacLink.LookAtAll();
                    bool byTheGame = Orders.Holds(p);
                    Put(p, "_army", mine.Army);
                    Orders.JoinedArmy(p);
                    bool listed = TFAOMFixes.VassalOrders.Commanded.Contains(h.StringId);   // the screen knows nothing of the talk's list
                    PacLink.LookAtAll();
                    bool ended = !Orders.Holds(p), stays = Orders.Holds(q);
                    (long Mine, long Army) during = Hour();
                    Leaves(p);
                    (long Mine, long Army) after = Hour();
                    _check(byTheGame && listed && ended && during.Mine + during.Army == 0 && after.Army == 1,
                           "orders.ruler-first: I call him to my own army on the game's army screen: ours ends, as after a call in a talk, and he goes on guard once he is out of it; an army the game calls him to doesn't end it (" + byTheGame + ", " + ended + ", " + during.Army + ", " + after.Army + ")");
                    _check(stays, "a lord who was in my army already when my lieutenant ordered him isn't called there anew: his order goes on (" + Say(before, q) + ")");
                    Leaves(q);
                    Orders.EndFor(q, "it is over", "tool done");
                }
                finally { Put(_campaign, "MainParty", null); }
            }

            /// <summary>A lord of my own clan stands on no list of commanded vassals: that I called him shows only in the army he is in.</summary>
            private void MyClanInAnothersArmy()
            {
                Hero h = Lord(out MobileParty p, true), lead = Lord(out MobileParty leader);
                Lieutenant(h, p);
                bool was = Orders.Holds(p);
                TellAsHeSeesFit(h, p);   // the talk lets the lords it calls go
                Joins(p, leader);
                Orders.JoinedArmy(p);
                TFAOMFixes.VassalArmies.Raised.Add(lead.StringId);   // the talk's order: the army first, then its leader's name
                Orders.KeepOurs();
                bool ended = !Orders.Holds(p) && !p.Ai.DoNotMakeNewDecisions;
                (long Mine, long Army) during = Hour();
                Leaves(p);
                (long Mine, long Army) after = Hour();
                TFAOMFixes.VassalArmies.Raised.Remove(lead.StringId);
                _check(was && ended && during.Army == 0 && after.Army == 1, "orders.ruler-first: I call a lord of my own clan to the army a vassal leads for me: ours ends on the next tick, and he goes on guard once he is out of it (" + ended + ", " + during.Army + ", " + after.Army + ")");
            }

            /// <summary>What waits for the clock while I call him on the army screen: his next order, and an answer to words of mine from before and from after the call.</summary>
            private void TheLaterWord()
            {
                MobileParty mine = Bare<MobileParty>();
                Put(_campaign, "MainParty", mine);
                try
                {
                    var next = new JObject { ["do"] = "defend", ["at"] = "castle_mine" };
                    Hero h = Lord(out MobileParty p);
                    Lieutenant(h, p);
                    Joins(p, mine);
                    Orders.JoinedArmy(p);
                    Next(h, next);
                    _check(!Orders.Holds(p) && p.Army == mine.Army, "orders.ruler-first: his next order was named before I called him to my army: it doesn't start, and he comes (" + Say(h, p) + ")");
                    h = Lord(out p);
                    Lieutenant(h, p);
                    Joins(p, Lord(out _).PartyBelongedTo);
                    Orders.JoinedArmy(p);
                    Next(h, next);
                    _check(Orders.Holds(p), "in an army the game's own AI has called him to, my lieutenant's next order doesn't give way (" + Say(h, p) + ")");
                    Leaves(p);
                    Orders.EndFor(p, "it is over", "tool done");

                    h = Lord(out p);
                    BannerlordAgents.Lieutenant.Sent(5);
                    Joins(p, mine);
                    Orders.JoinedArmy(p);
                    BannerlordAgents.Lieutenant.Sent(6);
                    string before = Answered(h, 5), after = Answered(h, 6);
                    _check(before.StartsWith("refused", StringComparison.Ordinal) && before.Contains("the later word holds") && before.Contains("#5") && !after.Contains("the later word holds"),
                           "an answer to words I wrote before I called him leaves him in my army and says so; one to words I wrote after it doesn't give way (" + before + " | " + after + ")");
                }
                finally { Put(_campaign, "MainParty", null); }
            }

            /// <summary>The same for what my lieutenant orders the leader of an army I raised: to let lords go, to break it up, to call one; and for what comes after a gift.</summary>
            private void TheLaterWordForArmies()
            {
                Hero lead = Lord(out MobileParty leader), h = Lord(out MobileParty p), third = Lord(out MobileParty q);
                BannerlordAgents.Lieutenant.Sent(7);
                Joins(p, leader);
                Orders.JoinedArmy(p);
                TFAOMFixes.VassalArmies.Raised.Add(lead.StringId);
                BannerlordAgents.Lieutenant.Sent(8);
                string release = Answered(lead, 7, "release", h), later = Answered(lead, 8, "release", h);
                _check(release.StartsWith("refused", StringComparison.Ordinal) && release.Contains("#7") && release.Contains("the later word holds") && !later.Contains("the later word holds"),
                       "orders.later-word: an older answer lets a lord go whom I have called to the army I raised: he stays, and it is said; a later one isn't held up (" + release + " | " + later + ")");
                Joins(p, leader);
                Orders.JoinedArmy(p);   // called again: after message 8
                BannerlordAgents.Lieutenant.Sent(9);
                string disband = Answered(lead, 8, "disband");
                _check(disband.StartsWith("refused", StringComparison.Ordinal) && disband.Contains("stays together") && disband.Contains("#8") && leader.Army != null && p.Army == leader.Army,
                       "orders.later-word: an older answer breaks up the army I have raised since: it stays together, and it is said (" + disband + ")");
                h.Gold = 500000;
                string gift = Answered(h, 8, "gift", third, new JObject { ["do"] = "defend", ["at"] = "castle_mine" }), then = Answered(h, 9, "gift", third, new JObject { ["do"] = "defend", ["at"] = "castle_mine" });
                _check(gift.StartsWith("applied", StringComparison.Ordinal) && gift.Contains("#8") && gift.Contains("the later word holds") && !then.Contains("the later word holds"),
                       "orders.later-word: what comes after a gift answers the same words as the gift: the gift is given, and he stays in the army (" + gift + " | " + then + ")");
                // one my lieutenant itself calls to that army is no call of mine
                Joins(p, leader);
                object place = default(CampaignVec2);
                Put(place, "_isPositionCacheValid", true);
                foreach (MobileParty x in new[] { leader, q }) Put(x, "_position", place);
                string add, older;
                bool came;
                Put(_campaign, "MainParty", Bare<MobileParty>());
                try
                {
                    add = Answered(lead, 9, "add", third);
                    came = q.Army == leader.Army;
                    older = Answered(third, 9);
                }
                finally { Put(_campaign, "MainParty", null); }
                _check(add.StartsWith("applied", StringComparison.Ordinal) && came && !older.Contains("the later word holds"), "a lord my lieutenant calls to the army I raised isn't taken for one I called: its orders for him aren't held up (" + add + " | " + older + ")");
                TFAOMFixes.VassalArmies.Raised.Remove(lead.StringId);
            }

            /// <summary>An order out of my lieutenant's answer to this message of mine comes to him: what is said of it.</summary>
            private string Answered(Hero h, int chat, string order = "defend", Hero other = null, JObject then = null)
            {
                string said = "nothing";
                var a = new AgentChannel.AgentOrder { File = "chat-" + chat + ".json", Lord = h.StringId, Do = order, Realm = "player_k", Then = then };
                if (order == "defend") a.At = "castle_mine";
                if (order == "gift") { a.Target = other.StringId; a.Settings["amount"] = 1000; a.Raw = new JObject { ["lord"] = h.StringId, ["do"] = "gift", ["target"] = other.StringId, ["amount"] = 1000 }; }
                else if (other != null) a.Lords.Add(other.StringId);
                Orders.FromAgent(a, (status, reason) => said = status + ": " + reason);
                return said;
            }

            /// <summary>Party AI Controls takes the order it shows off by itself and switches the game's AI on: seen on the next tick, not at the next hour.</summary>
            private void TheGamesEvents()
            {
                Hero h = Lord(out MobileParty p), other = Lord(out MobileParty q);
                Lieutenant(h, p);
                Lieutenant(other, q);
                Orders.KeepOurs();
                bool quiet = !Orders.KeepDue && Orders.Holds(p) && p.Ai.DoNotMakeNewDecisions;
                Panel(h).ClearOrder();
                bool on = !p.Ai.DoNotMakeNewDecisions;
                TellAsHeSeesFit(other, q);
                Orders.Stirred();
                bool due = Orders.KeepDue;
                Orders.KeepOurs();
                _check(quiet && on && due && !Orders.KeepDue && Orders.Holds(p) && p.Ai.DoNotMakeNewDecisions, "a party is gone, and Party AI Controls switches the game's AI on for a lord of ours: on the next tick it is off again, and our order goes on (" + Say(h, p) + ")");
                _check(!Orders.Holds(q) && !q.Ai.DoNotMakeNewDecisions, "orders.ruler-first: one I have let go meanwhile stays the game's (" + Say(other, q) + ")");
                Orders.EndFor(p, "it is over", "tool done");
            }

            private void NoLongerMine()
            {
                Hero h = Lord(out MobileParty p);
                Panel(h).OrderQueue.Add(Order("PatrolClanLands"));
                Lieutenant(h, p);
                Put(h, "_heroState", Hero.CharacterStates.Prisoner);
                Panel(h).ClearOrder();
                Panel(h).OrderQueue.Clear();
                PacLink.LookAtAll();
                bool holds = Orders.Holds(p);
                Orders.EndFor(p, "the lord was taken prisoner", "captured");
                _check(holds && Shows(h) == "nothing" && Written(h).Count == 0, "he is taken prisoner, and the first of his queue moves up by itself: that is no order of mine; ours ends as taken prisoner, and nothing stays in force (" + holds + ", " + Say(h, p) + ")");
                h = Lord(out p);
                Lieutenant(h, p);
                Put(h.Clan, "_kingdom", null);
                TFAOMFixes.VassalOrders.Commanded.Remove(h.StringId);   // the talk's list drops one who isn't of my realm any more
                PacLink.LookAtAll();
                holds = Orders.Holds(p);
                Orders.EndFor(p, "the lord is no longer in the realm", "left the realm");
                _check(holds && Written(h).Count == 0, "his clan has left my realm: that isn't \"Act as you see fit\"; ours ends for what it is (" + holds + ")");
            }

            private void TheLieutenantsLater()
            {
                Hero h = Lord(out MobileParty p);
                Tell(h, Order("StayInSettlement", _other));
                TellToRaid(h, p);
                string said = Lieutenant(h, p);
                PacLink.LookAtAll();
                PacLink.Hourly();
                _check(Orders.Holds(p) && !TFAOMFixes.VassalArmies.Raiding.ContainsKey(h.StringId) && said.Contains("raid") && Shows(h) == "DefendSettlement castle_mine",
                       "my lieutenant orders a lord who raids by my word: his order replaces the raid, as it replaces an order of mine in the panel, and the receipt says so (" + said + "; " + Say(h, p) + ")");
                // handed back to the game by my lieutenant, he goes on with his queue
                PartyAIControls.PAICustomOrder next = Order("PatrolClanLands");
                h = Lord(out p);
                Panel(h).OrderQueue.Add(next);
                Lieutenant(h, p);
                Orders.EndFor(p, "released by the agent", "released");
                bool leads = ReferenceEquals(Panel(h).Order, next);
                h = Lord(out p);
                Panel(h).OrderQueue.Add(Order("PatrolClanLands"));
                Lieutenant(h, p);
                Orders.EndFor(p, "it is over", "tool done");
                _check(leads && Shows(h) == "nothing" && Panel(h).OrderQueue.Count == 1, "orders.rulers-waiting: one my lieutenant hands back to the game goes on with his queue; one whose order is over doesn't (" + Say(h, p) + ")");
            }

            private void NothingByHand()
            {
                Hero h = Lord(out MobileParty p);
                Lieutenant(h, p);
                for (int i = 0; i < 3; i++) { PacLink.LookAtAll(); PacLink.Hourly(); Orders.AfterTalk(); }
                bool gives = PacLink.LookAt(p);
                // Party AI Controls' own recruiting, set by its hourly look
                _check(!gives && Orders.Holds(p) && Shows(h) == "DefendSettlement castle_mine", "I have done nothing by hand: my lieutenant's order goes on and is shown (" + Say(h, p) + ")");
                Orders.EndFor(p, "it is over", "tool done");
                PartyAIControls.PAICustomOrder fills = Order("RecruitFromTemplate");
                object before = PacLink.InForce(p);
                Panel(h).SetOrder(fills);
                PacLink.Looked(p, before);
                string own = PacLink.ByHand(h);
                h = Lord(out p);
                Panel(h).SetOrder(Order("RecruitFromTemplate"));
                TFAOMFixes.VassalOrders.Commanded.Add(h.StringId);
                _check(own == null && PacLink.ByHand(h) != null, "orders.rulers-waiting: the recruiting its own hourly look sets isn't my order; the same order given by me is (" + (own ?? "none") + "; " + (PacLink.ByHand(h) ?? "none") + ")");
            }

            private static void Joins(MobileParty p, MobileParty leader)
            {
                var army = Bare<Army>();
                Put(army, "LeaderParty", leader);
                Put(army, "_parties", new MBList<MobileParty> { leader, p });
                Put(leader, "_army", army);
                Put(p, "_army", army);
            }

            private static void Leaves(MobileParty p) => Put(p, "_army", null);
        }
    }
}

// Small stand-ins for the two mods PacLink reaches by name: only what it asks of them, with the steps their own orders take. They are found in the smoke test alone; until a check sets the
// manager, Party AI Controls counts as not ready there.
namespace PartyAIControls
{
    internal static class SubModule
    {
        internal static CampaignBehaviors.PartyAIClanPartySettingsManager PartySettingsManager;
    }

    internal sealed class PAICustomOrder
    {
        internal enum OrderType { None, DefendSettlement, PatrolAroundPoint, PatrolClanLands, StayInSettlement, BesiegeSettlement, EscortParty, AttackParty, RecruitFromTemplate, VisitSettlement }
        public PAICustomOrder(IMapPoint target, OrderType behavior) { Target = target; Behavior = behavior; }
        public IMapPoint Target { get; }
        public OrderType Behavior { get; }
    }

    internal sealed class PAICustomTemplate { }
    internal sealed class PartyCompositionObect { }

    internal sealed class PartyAIClanPartySettings
    {
        public PartyAIClanPartySettings(Hero hero) => Hero = hero;
        public Hero Hero { get; }
        public PAICustomOrder Order { get; private set; }
        public List<PAICustomOrder> OrderQueue { get; } = new List<PAICustomOrder>();
        public PAICustomOrder FallbackOrder { get; set; }
        public PAICustomTemplate PartyTemplate { get; private set; }
        public bool AutoRecruitment { get; set; }
        public bool DismissUnwantedTroops { get; set; }
        public bool HasActiveOrder => Order != null && Order.Behavior != PAICustomOrder.OrderType.None;
        public void SetPartyTemplate(PAICustomTemplate template) => PartyTemplate = template;

        /// <summary>A new order goes before the one in force, which waits first in the queue.</summary>
        public void SetOrder(PAICustomOrder order)
        {
            if (order == null) return;
            if (HasActiveOrder) OrderQueue.Insert(0, Order);
            Order = order;
        }

        /// <summary>The order in force goes, his AI comes on, and the next of the queue is in force.</summary>
        public void ClearOrder()
        {
            Hero.PartyBelongedTo?.Ai.SetDoNotMakeNewDecisions(false);
            Order = OrderQueue.FirstOrDefault();
            if (Order != null) OrderQueue.RemoveAt(0);
        }
    }
}

namespace PartyAIControls.CampaignBehaviors
{
    internal sealed class PartyAIClanPartySettingsManager
    {
        private readonly Dictionary<Hero, PartyAIClanPartySettings> _partySettings = new Dictionary<Hero, PartyAIClanPartySettings>();
        private readonly List<PAICustomTemplate> _partyTemplates = new List<PAICustomTemplate>();
        public PartyAIClanPartySettings Settings(Hero hero)
        {
            if (!_partySettings.TryGetValue(hero, out PartyAIClanPartySettings s)) _partySettings[hero] = s = new PartyAIClanPartySettings(hero);
            return s;
        }
        public bool IsHeroManageable(Hero hero) => hero != null && (hero.Clan == Clan.PlayerClan || TFAOMFixes.VassalOrders.Commanded.Contains(hero.StringId));
        public int Templates => _partyTemplates.Count;
    }
}

namespace TFAOMFixes
{
    internal static class VassalOrders
    {
        public static readonly HashSet<string> Commanded = new HashSet<string>(StringComparer.Ordinal);
    }

    internal static class VassalArmies
    {
        public static readonly Dictionary<string, string> Raiding = new Dictionary<string, string>(StringComparer.Ordinal);
        public static readonly HashSet<string> Raised = new HashSet<string>(StringComparer.Ordinal);
    }
}
