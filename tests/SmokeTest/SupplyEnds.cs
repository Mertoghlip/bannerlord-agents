using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Tools;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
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
        /// Dec 24 (the entries supply.ends and supply.next): how the supply move ends on the game's side (Supply.Step), on the game's own castle, stores, food and realms, bare, in an
        /// application domain of its own that finds the game's DLLs in the install (read only, no game started), as SiegeDoorTests does.
        /// </summary>
        private static void SupplyEndsTests()
        {
            AppDomain own = AppDomain.CreateDomain("how a supply order ends", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (SupplyEndsBench)own.CreateInstanceAndUnwrap(typeof(SupplyEndsBench).Assembly.FullName, typeof(SupplyEndsBench).FullName);
                foreach (string line in bench.Run()) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>One lord and one castle, an errand after another. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class SupplyEndsBench : MarshalByRefObject
    {
        public string[] Run()
        {
            InstalledGame.Find();
            return Checks();
        }

        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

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

        private static string[] Checks()
        {
            var lines = new List<string>();
            void Check(bool ok, string what) => lines.Add((ok ? "+" : "-") + "supply's endings: " + what);
            try { Errands(Check); }
            catch (Exception e) { Check(false, "they could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return lines.ToArray();
        }

        /// <summary>His men eat 2 a day, whatever the party.</summary>
        private sealed class EatsTwo : MobilePartyFoodConsumptionModel
        {
            public override int NumberOfMenOnMapToEatOneFood => 20;
            public override ExplainedNumber CalculateDailyBaseFoodConsumptionf(MobileParty party, bool includeDescription = false) => (ExplainedNumber)Activator.CreateInstance(typeof(ExplainedNumber), -2f, false, null);
            public override ExplainedNumber CalculateDailyFoodConsumptionf(MobileParty party, ExplainedNumber baseConsumption) => baseConsumption;
            public override bool DoesPartyConsumeFood(MobileParty mobileParty) => true;
        }

        private static void Errands(Action<bool, string> check)
        {
            // a campaign with a clock, its realms' stances and the three models an errand asks
            var campaign = Bare<Campaign>();
            object time = FormatterServices.GetUninitializedObject(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker"));
            Put(null, "TimeTicksPerHour", 1000L, typeof(CampaignTime));
            Put(time, "_numTicks", Field(typeof(CampaignTime), "_numTicks").GetValue(CampaignTime.Hours(112000)));
            Put(campaign, "MapTimeTracker", time);
            var models = Bare<GameModels>();
            Put(models, "SettlementFoodModel", Bare<DefaultSettlementFoodModel>());
            Put(models, "DiplomacyModel", Bare<DefaultDiplomacyModel>());
            Put(models, "MobilePartyFoodConsumptionModel", new EatsTwo());
            Put(campaign, "_gameModels", models);
            object stances = Activator.CreateInstance(Field(typeof(FactionManager), "_stances").FieldType, true);
            var factions = Bare<FactionManager>();
            Put(factions, "_stances", stances);
            Put(campaign, "FactionManager", factions);
            Put(null, "Current", campaign, typeof(Campaign));
            MBObjectManager.Init();
            MBObjectManager.Instance.RegisterType<Settlement>("Settlement", "Settlements", 4u);
            MBObjectManager.Instance.RegisterType<Kingdom>("Kingdom", "Factions", 20u);

            Kingdom Realm(string id)
            {
                var k = Bare<Kingdom>();
                k.StringId = id;
                Put(k, "_alliedKingdoms", new MBList<Kingdom>());
                return MBObjectManager.Instance.RegisterObject(k);
            }
            Clan ClanOf(Kingdom k) { var c = Bare<Clan>(); c.StringId = "clan_" + k.StringId; Put(c, "_kingdom", k); return c; }
            Kingdom ours = Realm("ours"), ally = Realm("ally"), neutral = Realm("neutral"), enemy = Realm("enemy");
            Put(ours, "_alliedKingdoms", new MBList<Kingdom> { ally });
            Type link = typeof(StanceLink);
            object war = Activator.CreateInstance(link, All, null, new object[] { Enum.Parse(Field(link, "_stanceType").FieldType, "War"), ours, enemy }, null);
            stances.GetType().GetMethod("AddStance", All).Invoke(stances, new[] { war });
            var clans = new[] { ours, ally, neutral, enemy }.ToDictionary(k => k, ClanOf);

            // the castle: 450 in full stores, its people eat 10 a day under siege, no garrison
            var town = Bare<Town>();
            Put(town, "_isCastle", true);
            Put(town, "Buildings", new MBList<Building>());
            Put(town, "_prosperity", 400f);
            var castle = Bare<Settlement>();
            castle.StringId = "castle_ours";
            castle.Town = town;
            Put(castle, "SettlementComponent", town);
            MBObjectManager.Instance.RegisterObject(castle);
            var grain = Bare<ItemObject>();
            grain.StringId = "grain";
            Put(grain, "IsFood", true);

            int id = 0;
            // an errand to the castle: whose it is, what its stores hold, what he carries, whether he stands in it, and what he bought for it
            Orders.HandOrder Errand(Kingdom holder, float stocks, int carries, bool there, int bought = 0, double days = 10)
            {
                Put(town, "_ownerClan", clans[holder]);
                town.FoodStocks = stocks;
                var p = Bare<MobileParty>();
                p.StringId = "p_" + ++id;
                p.IsActive = true;
                var ai = Bare<MobilePartyAi>();
                Put(ai, "_mobileParty", p);
                Put(p, "Ai", ai);
                Put(p, "_attachedParties", new MBList<MobileParty>());
                var party = Bare<PartyBase>();
                Put(party, "MobileParty", p);
                var food = new ItemRoster();
                if (carries > 0) food.AddToCounts(grain, carries);
                Put(party, "ItemRoster", food);
                Put(p, "Party", party);
                if (there) Put(p, "_currentSettlement", castle);
                var o = new Orders.HandOrder { Id = id, ToolId = 5000 + id, Tool = "supply", Verb = "supply", Party = p, Realm = ours, Place = castle, SupplyFor = castle };
                o.Settings["days"] = days;
                o.Settings["keep_days"] = 3;
                if (bought > 0)
                {
                    object e = typeof(Supply).GetMethod("Of", All).Invoke(null, new object[] { o });
                    Put(e, "Bought", bought);
                    Put(e, "Market", "Carrock");
                    Put(e, "Shopped", true);
                }
                return o;
            }
            string Look(Orders.HandOrder o, out string key) => Supply.Step(o, 112000, out key, out _);
            string Told(string said, string key) => " (" + (key ?? "goes on") + ": " + said + "; " + town.FoodStocks + " in the stores)";

            // the bench is the game's: his own castle takes what he can spare (50 less 3 days of 2), up to what it needs
            Orders.HandOrder a = Errand(ours, 20, 50, true);
            string said = Look(a, out string key);
            check(key == "supplied" && Supply.Reached(key) && town.FoodStocks == 64 && a.Party.TotalFoodAtInventory == 6, "at a castle of ours he hands over the 44 food he can spare" + Told(said, key));
            a = Errand(ally, 20, 50, true);
            said = Look(a, out key);
            check(key == "supplied" && town.FoodStocks == 64, "at an ally's too" + Told(said, key));

            // supply.ends: lost is any realm's that is neither ours nor an ally's
            a = Errand(neutral, 20, 50, true, 30);
            said = Look(a, out key);
            check(key != null && !Supply.Reached(key) && said.Contains("neutral") && town.FoodStocks == 20 && a.Party.TotalFoodAtInventory == 50,
                  "a castle that passed to a realm at peace with us is lost: the order ends, says whose it is, and he delivers nothing there" + Told(said, key));
            a = Errand(neutral, 20, 50, false);
            said = Look(a, out key);
            check(key != null && !Supply.Reached(key) && said.Contains("neutral"), "and it ends while he is still on the road" + Told(said, key));
            a = Errand(enemy, 20, 50, false);
            said = Look(a, out key);
            check(key == "place fell" && !Supply.Reached(key) && said.Contains("fell to enemy"), "one an enemy took is lost as before" + Told(said, key));

            // supply.next: a castle that needs none as he arrives, whatever he bought for it
            a = Errand(ours, 100, 50, true, 30);
            said = Look(a, out key);
            check(key == "stocked" && Supply.Reached(key) && said.Contains("needs no food") && town.FoodStocks == 100 && a.Party.TotalFoodAtInventory == 50,
                  "he arrives with food he bought and the castle has enough for the days asked: it needs none, and his next order starts" + Told(said, key));
            a = Errand(ours, 449.5f, 50, true, 30, 30);
            Put(town, "_prosperity", 800f);   // 20 a day: 30 days would need more than its stores hold
            said = Look(a, out key);
            check(key == "stocked" && Supply.Reached(key), "the same with its stores full, though they would not last the days asked" + Told(said, key));
            Put(town, "_prosperity", 400f);
            a = Errand(ours, 100, 50, false, 30);
            said = Look(a, out key);
            check(key == "stocked" && Supply.Reached(key), "and it ends so while he is still on the road with the food he bought" + Told(said, key));
            var market = Bare<Settlement>();
            market.StringId = "town_market";
            a = Errand(ours, 100, 5, false);
            a.Place = market;
            said = Look(a, out key);
            check(key == "stocked", "and while he is still riding to market for it" + Told(said, key));
            a = Errand(ours, 100, 50, false);
            said = Look(a, out key);
            check(key == "stocked", "with none bought he learns on the road that it needs none, as before" + Told(said, key));
            a = Errand(ours, 20, 5, true, 30);
            said = Look(a, out key);
            check(key == "nothing to bring" && !Supply.Reached(key), "with nothing to spare at a castle in need his next order does not start, as before" + Told(said, key));

            // a siege: from outside he can't bring food in; shut in by it he hands over what he carries
            Put(castle, "SiegeEvent", Bare<TaleWorlds.CampaignSystem.Siege.SiegeEvent>());
            a = Errand(ours, 20, 50, false);
            said = Look(a, out key);
            check(key == "besieged" && !Supply.Reached(key) && town.FoodStocks == 20, "besieged before he gets there it ends as before" + Told(said, key));
            a = Errand(ours, 20, 50, true);
            said = Look(a, out key);
            check(key == "supplied" && Supply.Reached(key) && town.FoodStocks == 64, "a siege that began once he was inside: he hands the food over all the same" + Told(said, key));
            a = Errand(ours, 20, 50, true);
            a.Place = market;
            said = Look(a, out key);
            check(key == "supplied" && town.FoodStocks == 64, "also when he was about to ride to market" + Told(said, key));
            Put(castle, "SiegeEvent", null);

            // a castle lost while he sheltered or bought his own food: the move given again must still end at the hour's look, and never send him on to the castle
            var active = (IList)Field(typeof(Orders), "Active").GetValue(null);
            foreach (Kingdom holder in new[] { enemy, neutral })
            {
                a = Errand(holder, 20, 50, false);
                a.Verb = "enter";
                active.Add(a);
                Orders.ToolMove(a.ToolId, new Move { Verb = "supply", Place = "castle_ours" });
                active.Remove(a);
                said = a.Verb == "supply" ? Look(a, out key) : key = null;
                check(key == "place fell" && a.Party.DefaultBehavior == AiBehavior.Hold && a.Party.TargetSettlement == null,
                      "a castle that passed to the realm '" + holder.StringId + "' while his order had him elsewhere: he does not ride on to it, and the order ends at the next look" + Told(said, key));
            }
            a = Errand(ours, 20, 50, false);
            active.Add(a);
            Orders.ToolMove(a.ToolId, new Move { Verb = "supply", Place = "castle_ours" });
            active.Remove(a);
            check(a.Verb == "supply" && a.Party.DefaultBehavior == AiBehavior.GoToSettlement && a.Party.TargetSettlement == castle, "to one still ours he rides on (" + a.Party.DefaultBehavior + ")");
        }
    }
}
