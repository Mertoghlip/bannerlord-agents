using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>
    /// The supply order (0.13.19, Nov 1: I am seeing a lot of castles at my fronts with zero food due to raids on their villages, and I
    /// think agents and the lieutenant should be able to order lords to donate extra food to settlements to make sure they can outlast
    /// sieges; the choice: buy first, every realm's agents). A lord brings food into a castle or town of his realm or an ally's:
    /// - what it needs: enough to last the order's days of siege at what it eats a day under siege (its people's prosperity / 40 and its
    ///   garrison's men / 20, the game's food model, nothing coming in), at most what its stores hold (Town.FoodStocksUpperLimit), less what
    ///   it has;
    /// - what he can spare: the food he carries beyond keep_days of his own men's eating (MobileParty.FoodChange);
    /// - with too little to spare, he first rides to the market costing him the least detour (a town not besieged, of his realm, an ally or
    ///   a realm at peace, or an unraided village, with food for sale, within four town gaps) and buys there as the game's lords buy food
    ///   (PartyFoodBuyingModel.FindItemToBuy, SellItemsAction), as much as the place needs, keeping half his gold and within what he can
    ///   carry without slowing down (InventoryCapacity);
    /// - then into the holding, where the food he can spare goes into its stores, one food item for one day's portion, as the game turns
    ///   food sold to a market into stores (DefaultSettlementFoodModel, BonusToFoodStores), up to its most.
    /// It ends once he has handed it over, when the place is besieged or lost before he gets in (a besieged place is not supplied: the food
    /// would have to pass the besiegers; lost is any place no longer his realm's or an ally's, at war with it or not: Dec 24), when it needs
    /// nothing, wherever he is by then, or when there is nothing he could bring. Shut in by a siege with the food on him, he still hands it over.
    /// Game's thread only.
    /// </summary>
    internal static class Supply
    {
        private const float ReachInTownGaps = 4f;

        /// <summary>Per tool run: what he bought on the way, and whether he has been to market (once an order).</summary>
        private sealed class Errand
        {
            public int Bought, Spent;
            public string Market;
            public bool Shopped;
        }

        private static readonly Dictionary<int, Errand> Errands = new Dictionary<int, Errand>();

        public static void Reset() => Errands.Clear();

        /// <summary>A tool's food run is over (0.17.4, Orders.StepDone): its next one starts afresh, market and all.</summary>
        public static void Forget(int toolId) => Errands.Remove(toolId);

        private static Errand Of(Orders.HandOrder o)
        {
            if (!Errands.TryGetValue(o.ToolId, out Errand e)) Errands[o.ToolId] = e = new Errand();
            return e;
        }

        /// <summary>Did the errand that ended under this key do what it was sent to do (Step's key)? The food is in, or the place needs none: its next order starts (0.14.2). A place lost or besieged first, or nothing to bring: it does not.</summary>
        public static bool Reached(string key) => key == "supplied" || key == "stocked";

        /// <summary>
        /// Is the holding neither his realm's nor an ally's any more (Dec 24, my entry supply.ends)? Before, only one at war with his realm counted as lost, so food went
        /// on into a place that had passed to a realm at peace with us. The order door asks the same of a friendly castle or town (Orders.CheckAt).
        /// </summary>
        public static bool Lost(Kingdom realm, Settlement h)
            => realm != null && h?.MapFaction != null && h.MapFaction != realm && !(h.MapFaction is Kingdom k && realm.AlliedKingdoms.Contains(k));

        /// <summary>What a castle or town eats a day under siege: its people and its garrison, by the game's food model.</summary>
        public static float PerDay(Town town)
        {
            SettlementFoodModel food = Campaign.Current.Models.SettlementFoodModel;
            int garrison = town.GarrisonParty?.Party.NumberOfAllMembers ?? 0;
            return town.Prosperity / Math.Max(1, food.NumberOfProsperityToEatOneFood) + garrison / (float)Math.Max(1, food.NumberOfMenOnGarrisonToEatOneFood);
        }

        /// <summary>The food a holding still needs to last days of siege, within its stores.</summary>
        private static int Need(Town town, double days)
        {
            float want = Math.Min(town.FoodStocksUpperLimit(), (float)(days * PerDay(town)));
            return Math.Max(0, (int)Math.Ceiling(want - town.FoodStocks));
        }

        /// <summary>The whole food items its stores still take.</summary>
        private static int Room(Town town) => Math.Max(0, (int)Math.Floor(town.FoodStocksUpperLimit() - town.FoodStocks));

        /// <summary>The food he carries beyond keep days of his own men's eating.</summary>
        private static int Spare(MobileParty p, double keep)
        {
            float eats = Math.Max(0f, -p.FoodChange);
            return Math.Max(0, p.TotalFoodAtInventory - (int)Math.Ceiling(keep * eats));
        }

        /// <summary>The first move (from ToolMove): to market first when he carries too little to spare and has not shopped yet.</summary>
        public static void Started(Orders.HandOrder o)
        {
            Settlement h = o.SupplyFor;
            MobileParty p = o.Party;
            if (h?.Town == null || p == null) return;
            Errand e = Of(o);
            int need = Need(h.Town, o.Setting("days", 10));
            if (need <= 0 || e.Shopped || Spare(p, o.Setting("keep_days", 3)) >= need) return;
            Settlement m = BestMarket(p, h, need - Spare(p, o.Setting("keep_days", 3)));
            if (m != null) o.Place = m;
        }

        /// <summary>One hour of the errand. Returns the end reason (key: its short form), or null to carry on; moved: o.Place changed.</summary>
        public static string Step(Orders.HandOrder o, double now, out string key, out bool moved)
        {
            key = null;
            moved = false;
            MobileParty p = o.Party;
            Settlement h = o.SupplyFor;
            if (h?.Town == null) { key = "no holding"; return "the place to supply is no castle or town"; }
            Kingdom realm = o.Realm;
            if (Lost(realm, h))
            {
                key = "place fell";
                return (FactionManager.IsAtWarAgainstFaction(h.MapFaction, realm) ? Names.Settlement(h) + " fell to " + Names.Faction(h.MapFaction)
                                                                                  : Names.Settlement(h) + " is no longer yours or an ally's (it is " + Names.Faction(h.MapFaction) + "'s now)")
                       + " before he brought the food" + Bought(o);
            }
            // a siege that began once he was inside (Dec 24): he hands over what he carries; nobody has to pass the besiegers for it
            bool shutIn = h.IsUnderSiege && p.CurrentSettlement == h;
            if (h.IsUnderSiege && !shutIn) { key = "besieged"; return Names.Settlement(h) + " is under siege: he cannot bring food in past the besiegers" + Bought(o); }
            Town town = h.Town;
            double days = o.Setting("days", 10), keep = o.Setting("keep_days", 3);
            int need = Need(town, days);
            Errand e = Of(o);
            // full by now, or enough for the days asked: it needs none, wherever he is and whatever he bought for it (Dec 24, my entries supply.ends and supply.next)
            if (need <= 0 || Room(town) <= 0) { key = "stocked"; return Names.Settlement(h) + " needs no food" + (e.Bought > 0 ? " any more" : "") + ": it has " + Stocks(town) + Bought(o); }
            if (o.Place != null && o.Place != h && !shutIn)
            {
                // on the way to market: buy there, then on to the holding; a market that closed is chosen again
                if (Orders.At(p, o.Place))
                {
                    Buy(p, o.Place, need - Spare(p, keep), e);
                    o.Place = h;
                    moved = true;
                    return null;
                }
                if (!IsMarket(p, o.Place))
                {
                    Settlement m = e.Shopped ? null : BestMarket(p, h, need - Spare(p, keep));
                    o.Place = m ?? h;
                    moved = true;
                }
                return null;
            }
            if (!Orders.At(p, h))
            {
                if (Spare(p, keep) == 0 && !e.Shopped && BestMarket(p, h, need - Spare(p, keep)) == null) { key = "nothing to bring"; return "he has no food to spare and no market within reach to buy it"; }
                return null;
            }
            int given = Give(p, town, Math.Min(Spare(p, keep), need));
            if (given == 0) { key = "nothing to bring"; return "he reached " + Names.Settlement(h) + " with no food to spare" + Bought(o) + "; it has " + Stocks(town); }
            key = "supplied";
            Diag.Count("supply:food handed over", given);
            Diag.Event("order", "supplied", new { lord = p.LeaderHero?.StringId, place = h.StringId, given, bought = e.Bought, spent = e.Spent, market = e.Market, food = Math.Round(town.FoodStocks, 1), cap = town.FoodStocksUpperLimit() });
            Errands.Remove(o.ToolId);
            return "handed over " + given + " food at " + Names.Settlement(h) + (e.Bought > 0 ? " (" + e.Bought + " of it bought at " + e.Market + " for " + Text.N(e.Spent) + " gold)" : "") + "; it now has " + Stocks(town);
        }

        private static string Bought(Orders.HandOrder o)
            => Errands.TryGetValue(o.ToolId, out Errand e) && e.Bought > 0 ? " (he carries the " + e.Bought + " food he bought at " + e.Market + ")" : "";

        private static string Stocks(Town town)
        {
            float per = PerDay(town);
            return Text.N((int)Math.Floor(town.FoodStocks)) + " of " + Text.N(town.FoodStocksUpperLimit()) + (per > 0 ? ", about " + Text.N((int)Math.Floor(town.FoodStocks / per)) + " days under siege" : "");
        }

        /// <summary>A place he may buy food at now: a town not besieged and not an enemy's, or an unraided village not an enemy's, with food for sale.</summary>
        private static bool IsMarket(MobileParty p, Settlement s)
        {
            if (s == null || (!s.IsTown && !s.IsVillage) || s.ItemRoster == null || s.ItemRoster.TotalFood <= 0) return false;
            if (s.MapFaction != null && FactionManager.IsAtWarAgainstFaction(p.MapFaction, s.MapFaction)) return false;
            if (s.IsTown) return !s.IsUnderSiege;
            return s.Village != null && s.Village.VillageState == Village.VillageStates.Normal;
        }

        /// <summary>
        /// The market for the food the holding needs, within reach (0.25.0, item 20, as the rules' World.FeedMarket weighs it; run 20261125-2341-C2: Fanuidhol got 212
        /// deliveries of a median 5 food from the market costing the least detour that had any food at all): the food each market can sell, up to what the holding
        /// still needs beyond what he can spare, for each extra hour the trip costs over riding straight there; a market that could add less than a day of the holding's
        /// eating is passed over. Null when none is worth it, or when he could buy nothing (no gold, no room).
        /// </summary>
        private static Settlement BestMarket(MobileParty p, Settlement h, int want = int.MaxValue)
        {
            if (p.PartyTradeGold < 100 || p.TotalWeightCarried >= p.InventoryCapacity) return null;
            Vec2 at = p.GetPosition2D, to = h.GatePosition.ToVec2();
            float reach = Campaign.Current.GetAverageDistanceBetweenClosestTwoTownsWithNavigationType(MobileParty.NavigationType.Default) * ReachInTownGaps;
            float perDay = h.Town != null ? Math.Max(0.1f, PerDay(h.Town)) : 1f;
            // a party covers its speed / 1.2 map units an hour (the game's marching rule, GamePace)
            float perHour = Math.Max(0.5f, p.Speed / 1.2f);
            float direct = at.Distance(to);
            Settlement best = null;
            float bestScore = 0f;
            foreach (Settlement s in Settlement.All)
            {
                if (s == null || s == h || !IsMarket(p, s)) continue;
                Vec2 g = s.GatePosition.ToVec2();
                float there = at.Distance(g);
                if (reach > 0 && there > reach) continue;
                float gain = Math.Min(s.ItemRoster.TotalFood, want);
                if (gain < perDay) continue;
                float extra = Math.Max(1f, (there + g.Distance(to) - direct) / perHour);
                float score = gain / extra;
                if (score > bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        // ---------- a lord's own food (0.25.0, item 1: the food rule's trips buy at the gate, as the supply order does) ----------

        /// <summary>
        /// Buys food for his own men where he stands, by the game's own rule for lords buying food (PartiesBuyFoodCampaignBehavior: enough to last 30 days from a
        /// town, 12 from a village, at what his men eat), as the game's lords buy it (PartyFoodBuyingModel.FindItemToBuy, SellItemsAction), keeping half his gold and
        /// within what he can carry without slowing down. Returns the food items bought.
        /// </summary>
        public static int BuyOwn(MobileParty p, Settlement s)
        {
            if (p == null || s == null || !IsMarket(p, s)) return 0;
            PartyFoodBuyingModel model = Campaign.Current.Models.PartyFoodBuyingModel;
            float eats = Math.Max(0f, -p.FoodChange);
            if (eats <= 0f) return 0;
            float days = s.IsVillage ? model.MinimumDaysFoodToLastWhileBuyingFoodFromVillage : model.MinimumDaysFoodToLastWhileBuyingFoodFromTown;
            int want = (int)Math.Ceiling(Math.Max(0f, days - p.TotalFoodAtInventory / eats) * eats);
            int budget = OrderRules.FoodPurse(p.PartyTradeGold), bought = 0;
            for (int i = 0; i < want; i++)
            {
                model.FindItemToBuy(p, s, out ItemRosterElement element, out float price);
                ItemObject item = element.EquipmentElement.Item;
                if (item == null || !item.IsFood || price > budget || p.TotalWeightCarried + item.Weight > p.InventoryCapacity) break;
                int before = p.ItemRoster.TotalFood;
                SellItemsAction.Apply(s.Party, p.Party, element, 1);
                if (p.ItemRoster.TotalFood <= before) break;
                budget -= (int)Math.Ceiling(price);
                bought++;
            }
            Diag.Count("supply:own food bought", bought);
            return bought;
        }

        /// <summary>Is this a market he may buy food at now (0.25.0, for the food rule's trips on the game's side)?</summary>
        public static bool SellsFood(MobileParty p, Settlement s) => IsMarket(p, s);

        /// <summary>Buys up to want food items where he stands, as the game's lords buy food; keeps half his gold and his pace.</summary>
        private static void Buy(MobileParty p, Settlement s, int want, Errand e)
        {
            e.Shopped = true;
            e.Market = Names.Settlement(s);
            if (want <= 0) return;
            PartyFoodBuyingModel model = Campaign.Current.Models.PartyFoodBuyingModel;
            int budget = OrderRules.FoodPurse(p.PartyTradeGold);
            for (int i = 0; i < want; i++)
            {
                model.FindItemToBuy(p, s, out ItemRosterElement element, out float price);
                ItemObject item = element.EquipmentElement.Item;
                if (item == null || !item.IsFood || price > budget || p.TotalWeightCarried + item.Weight > p.InventoryCapacity) break;
                int before = p.ItemRoster.TotalFood;
                SellItemsAction.Apply(s.Party, p.Party, element, 1);
                if (p.ItemRoster.TotalFood <= before) break;
                budget -= (int)Math.Ceiling(price);
                e.Spent += (int)Math.Ceiling(price);
                e.Bought++;
            }
            Diag.Count("supply:food bought", e.Bought);
        }

        /// <summary>Hands up to amount food items into the town's stores, up to its most; returns how many went in.</summary>
        private static int Give(MobileParty p, Town town, int amount)
        {
            int left = Math.Min(amount, Room(town)), given = 0;
            if (left <= 0) return 0;
            ItemRoster roster = p.ItemRoster;
            for (int i = roster.Count - 1; i >= 0 && left > 0; i--)
            {
                ItemRosterElement el = roster.GetElementCopyAtIndex(i);
                ItemObject item = el.EquipmentElement.Item;
                if (item == null || !item.IsFood || el.Amount <= 0) continue;
                int n = Math.Min(el.Amount, left);
                roster.AddToCounts(el.EquipmentElement, -n);
                left -= n;
                given += n;
            }
            town.FoodStocks = Math.Min(town.FoodStocksUpperLimit(), town.FoodStocks + given);
            return given;
        }
    }
}
