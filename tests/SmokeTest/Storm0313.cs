using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.31.3 (Dec 16, run 20261216-0808-C2, Erebor, days 163 to 175): (1) a storm a relief joins is fought on as a battle outside the walls (the game's
        /// MapEvent.AddInvolvedParty), which the storm guard read as no fight at all ("holds the storm", then "clear" three hours before the loss): camp_battle(h)
        /// and the storm words now know any battle at the camp, and the besiege order's guard and whole-realm rules wait while one is fought; (2) the storm guard
        /// cleared a ten-day storm counting only Dol Guldur as the realm whose lords could all come, while Rhûn, at war with the kingdom and at peace with Dol Guldur,
        /// brought 25 lords: storm_others(h) names such realms, and the order holds for them at storm_whole_realm 0 and 1.
        /// </summary>
        private static void Storm0313Tests()
        {
            PartyRow Orc(string id, float strength, int men, float x, float y) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = "orcs", Kind = "lord", Men = men, SizeLimit = 1200, Strength = strength, Speed = 3, FoodDays = 10, X = x, Y = y, Doing = "Hold", Spottable = true, Gold = 5000
            };
            var camp = Orc("st1", 1500, 1000, 170, 103);
            camp.Besieging = "castle_men";
            camp.Doing = "BesiegeSettlement";
            camp.TargetSettlement = "castle_men";
            double h = 72000;
            Snapshot Sieged(string battle, bool storming, double at = 72000)
            {
                Snapshot s = ToolWorld(at, camp);
                SettlementRow fornost = s.SettlementById["castle_men"];
                fornost.BesiegedBy = "orcs";
                fornost.Besieger = "p_st1";
                s.Sieges.Add(new SiegeRow { Settlement = "castle_men", Besieger = "p_st1", BesiegerFaction = "orcs", StartHours = at - 30, Prep = 1f, PrepRate = 0.02f, WallLevel = 1, Advantage = 2f,
                                            Defenders = 300, DefenderMen = 200, Attackers = 1500, AttackerMen = 1000, AttackerMorale = 60f, Storming = storming, CampBattle = battle });
                return s;
            }
            World W(Snapshot s) => new World(s, "orcs", s.WatchedSees, new Dictionary<string, ViewParty>());
            object F(World w, string fn, params object[] a) => Runner.WatchScope(w, "p_st1", new KeyValuePair<string, string>[0]).Call(fn, a);

            // (1) the battle at the camp, whatever the game calls it
            World none = W(Sieged(null, false)), storm = W(Sieged("storm", true)), outside = W(Sieged("outside", false)), sally = W(Sieged("sally", false));
            bool noFight = F(none, "camp_battle", "castle_men") is bool b0 && !b0 && !((string)F(none, "storm_text", "castle_men")).Contains("being fought");
            bool stormFight = Expr.Truthy(F(storm, "camp_battle", "castle_men")) && ((string)F(storm, "storm_text", "castle_men")).StartsWith("A storm of it is being fought now");
            string outsideText = (string)F(outside, "storm_text", "castle_men");
            bool outsideFight = Expr.Truthy(F(outside, "camp_battle", "castle_men")) && F(outside, "storming", "castle_men") is bool so && !so
                                && outsideText.Contains("battle outside the walls") && outsideText.Contains("nobody leaves it");
            bool sallyFight = Expr.Truthy(F(sally, "camp_battle", "castle_men")) && ((string)F(sally, "storm_text", "castle_men")).Contains("came out against the camp");
            string clock = outside.StormClock("castle_men");
            bool clockSays = clock != null && clock.Contains("battle outside the walls") && !clock.Contains("storm begun");
            Check(noFight && stormFight && outsideFight && sallyFight && clockSays,
                  "0.31.3: camp_battle(h) and the storm words know any battle at a siege: none, its storm, a storm a relief joined (the game's battle outside the walls, where storming(h) is false), a sally; "
                  + "the storm's clock says the battle is fought (" + noFight + ", " + stormFight + ", " + outsideFight + ", " + sallyFight + ", " + clockSays + ")");

            // the besiege order: its storm guard and its whole-realm rules wait while any battle is fought at the camp
            ToolDef besiege = Library.Get("besiege");
            List<TransitionDef> siegeRules = besiege?.States["siege"].When;
            bool Waits(string fragment) => siegeRules != null && siegeRules.Any(r => r.IfText.Contains(fragment) && r.IfText.Contains("camp_battle(at) == false"));
            bool guardWaits = Waits("held == 0") && Waits("held > 0") && Waits("realm_told == 0") && Waits("others_told == 0")
                              && !siegeRules.Any(r => r.IfText.Contains("storming(at) == false"));
            Check(guardWaits, "0.31.3: besiege's storm guard (hold and clear) and its whole-realm questions wait while any battle is fought at the camp, never by storming() alone");

            // (2) the other realms whose lords would fight beside the defenders: at war with the besiegers, at peace with the place's realm, every lord within the storm
            double hours = Expr.Number(F(none, "storm_hours", "castle_men"));
            double unitsInStorm = hours * BannerlordAgents.Tools.World.ReliefFloorSpeed / BannerlordAgents.Tools.World.FarRoadFactor;
            Snapshot Realms(string battle = null, double at = 72000)
            {
                Snapshot s = Sieged(battle, battle == "storm", at);
                SettlementRow fo = s.SettlementById["castle_men"];
                void Realm(string id, string name, string[] wars, float dx, string castle)
                {
                    var f = new FactionRow { Id = id, Name = name, Ruler = name + "'s ruler" };
                    f.AtWar.AddRange(wars);
                    s.Factions[id] = f;
                    s.FactionNames[id] = name;
                    if (wars.Contains("orcs")) { s.HostileToWatched.Add(id); s.Factions["orcs"].AtWar.Add(id); }
                    var c = new SettlementRow { Id = "castle_" + id, Name = castle, Kind = "castle", Faction = id, X = fo.X + dx, Y = fo.Y };
                    s.Settlements.Add(c);
                    s.SettlementById[c.Id] = c;
                }
                Realm("gondor_t", "Gondor", new[] { "orcs" }, (float)(unitsInStorm * 0.5), "Minas Test");       // beside the defenders, within the storm: named
                Realm("rohan_t", "Rohan", new[] { "orcs" }, (float)(unitsInStorm * 2), "Far Edoras");            // beside the defenders, too far: not named
                Realm("dunland_t", "Dunland", new[] { "orcs", "player_k" }, (float)(unitsInStorm * 0.3), "Wild Hold"); // at war with both: not named
                Realm("dale_t", "Dale", new string[0], (float)(unitsInStorm * 0.3), "Lake Keep");                // at peace with the besiegers: not named
                return s;
            }
            World realms = W(Realms());
            object others = F(realms, "storm_others", "castle_men");
            BannerlordAgents.Tools.World.StormCheckResult rc = realms.StormCheck("castle_men");
            bool named = others is string os && os.StartsWith("Gondor (its farthest castle or town Minas Test, about ") && !os.Contains("Rohan") && !os.Contains("Dunland") && !os.Contains("Dale")
                         && rc != null && rc.Others.Count == 1;
            bool noneAlone = F(none, "storm_others", "castle_men") == null;
            string realmsClock = realms.StormClock("castle_men");
            bool clockNames = realmsClock != null && realmsClock.Contains("every lord of Gondor");
            Check(named && noneAlone && clockNames,
                  "0.31.3: storm_others names the realms whose lords would fight beside the defenders and could all come within the storm (Gondor, half a storm's march off), not one too far, "
                  + "at war with both sides or at peace with the besiegers; none with no such realm; the storm's clock names them (" + others + "; " + named + ", " + noneAlone + ", " + clockNames + ")");

            // the order's setting: 0 asks for the place's realm and the others, 1 still asks for the others, 2 storms anyway
            bool setting = besiege != null && besiege.Settings.TryGetValue("storm_whole_realm", out SettingDef sd) && sd.Max == 2 && sd.Default == 0
                           && siegeRules.Any(r => r.IfText.Contains("storm_whole_realm <= 1") && r.IfText.Contains("storm_others(at) != none"));
            Check(setting, "0.31.3: besiege's storm_whole_realm runs 0 to 2, and at 0 or 1 its camp asks before a storm the other realms' lords could all come to");
            // the order itself: at storm_whole_realm 1 the camp holds its storm for such a realm and asks; at 2 it storms; while a battle is fought at the camp it never holds for it
            var rules = new List<KeyValuePair<string, StormRule>>();
            Action<string, StormRule> keptSink = Runner.StormSink;
            Runner.StormSink = (party, r) => rules.Add(new KeyValuePair<string, StormRule>(party, r));
            Runner.Reset();
            try
            {
                StormRule Run(int id, double whole, double at, string battle)
                {
                    rules.Clear();
                    Runner.Reset();
                    var o = new ToolOrder { Tool = "besiege", Lord = camp.Leader, LordName = camp.Name, Party = camp.Id, At = "castle_men", Realm = "orcs" };
                    o.Settings["storm"] = 1;
                    o.Settings["storm_engines"] = 0;
                    o.Settings["storm_whole_realm"] = whole;
                    Diag.Hours = at; Brain.OnHour(Realms(null, at));
                    Runner.Start(id, o);
                    for (int i = 1; i <= 3; i++) { Diag.Hours = at + i; Brain.OnHour(Realms(battle, at + i)); }
                    return rules.LastOrDefault(kv => kv.Key == camp.Id).Value;
                }
                StormRule one = Run(9980, 1, h + 400, null), two = Run(9981, 2, h + 500, null), fighting = Run(9982, 1, h + 600, "outside");
                bool oneHeld = one != null && one.Hold && (one.HoldWhy ?? "").Contains("every lord of Gondor") && (one.HoldWhy ?? "").Contains("storm_whole_realm 2 storms anyway");
                bool twoFree = two != null && !two.Hold;
                bool fightFree = fighting == null || !(fighting.HoldWhy ?? "").Contains("Gondor");
                Check(oneHeld && twoFree && fightFree,
                      "0.31.3: at storm_whole_realm 1 the camp holds its storm while every lord of another realm that would fight beside the defenders could come before it ends; at 2 it storms; "
                      + "never for that while a battle is fought at the camp (" + (one?.HoldWhy ?? "none") + "; " + oneHeld + ", " + twoFree + ", " + fightFree + ")");
            }
            finally { Runner.StormSink = keptSink; Runner.Reset(); }
        }
    }
}
