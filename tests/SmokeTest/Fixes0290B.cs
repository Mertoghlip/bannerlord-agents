using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Common;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 7 (docs/KNOWN-FAULTS.md entries 3, 7, 9, 13, 32, 38, 39, 40, 41 and 44, found in the frozen-tooling runs 20261205-1200-C2, 20261205-2232-C2 and
        /// 20261206-0712-C2): the relief rides, the general safety rule, the siege order, harass and the food trips, each on its example from the runs.
        /// </summary>
        private static void Fixes0290BTests()
        {
            var moves = new List<KeyValuePair<int, Move>>();
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            Runner.MoveSink = (id, m) => moves.Add(new KeyValuePair<int, Move>(id, m));
            Runner.ReleaseSink = (id, why) => { };
            Runner.Reset();
            string Notices() { Files.FlushAll(); return ReadIf(Path.Combine(Brain.Dir, "notices.jsonl")); }
            int Count(string text, string what) => text.Split(new[] { what }, StringSplitOptions.None).Length - 1;
            ToolInstance Inst(int id) => Runner.All().FirstOrDefault(x => x.Id == id);
            bool Engaged(int id, string foe) => moves.Any(m => m.Key == id && m.Value.Verb == "engage" && m.Value.Party == foe);
            PartyRow Orc(string id, string name, float strength, float x, float y, int men = -1, int limit = 0) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = "orcs", Kind = "lord", Men = men >= 0 ? men : (int)(strength / 2), SizeLimit = limit > 0 ? limit : (men >= 0 ? men : (int)(strength / 2)),
                Strength = strength, Speed = 5, FoodDays = 10, FoodItems = 100, FoodEats = 10, X = x, Y = y, Doing = "Hold", Spottable = true, Gold = 5000
            };
            PartyRow Man(string id, string name, float strength, float x, float y, float speed = 4, int men = -1) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = "player_k", Kind = "lord", Men = men >= 0 ? men : (int)(strength / 2), Strength = strength, Speed = speed, X = x, Y = y,
                Doing = "Hold", Spottable = true
            };
            ToolOrder Order(string tool, PartyRow r, string at = null, params KeyValuePair<string, double>[] settings)
            {
                var o = new ToolOrder { Tool = tool, Lord = r.Leader, LordName = r.Name, Party = r.Id, At = at, Realm = "orcs" };
                foreach (KeyValuePair<string, double> kv in settings) o.Settings[kv.Key] = kv.Value;
                return o;
            }
            KeyValuePair<string, double> S(string k, double v) => new KeyValuePair<string, double>(k, v);
            BattleRow Fight(string key, double start, float x, float y, string foe, int foeMen, string friend, int friendMen) => new BattleRow
            {
                Key = key, Kind = "field", X = x, Y = y, StartHours = start,
                Attackers = new BattleSideRow { Leader = foe, Faction = "player_k", Healthy = foeMen, StartHealthy = foeMen, Power = 1f, Advantage = 1f, Morale = 100f, Parties = { foe } },
                Defenders = new BattleSideRow { Leader = friend, Faction = "orcs", Healthy = friendMen, StartHealthy = friendMen, Power = 1f, Advantage = 1f, Morale = 100f, Parties = { friend } }
            };
            void Hour(Snapshot s) { Diag.Hours = s.Hours; Brain.OnHour(s); }

            // ---------- 3: the storm guard times each reliever by the sooner of the walls and the camp, as the lift rule does ----------
            {
                var camp = Orc("c3", "Grishnákh", 1500, 170, 105.5f, 1000, 1200);
                camp.Besieging = "castle_men";
                camp.Doing = "BesiegeSettlement";
                camp.TargetSettlement = "castle_men";
                Snapshot Sieged(double hh, params PartyRow[] more)
                {
                    Snapshot s = ToolWorld(hh, new[] { camp }.Concat(more).ToArray());
                    SettlementRow fornost = s.SettlementById["castle_men"];
                    fornost.BesiegedBy = "orcs";
                    fornost.Besieger = camp.Id;
                    s.Sieges.Add(new SiegeRow { Settlement = "castle_men", Besieger = camp.Id, BesiegerFaction = "orcs", StartHours = hh - 30, Prep = 1f, PrepRate = 0.02f, WallLevel = 1, Advantage = 2f,
                                                Defenders = 300, DefenderMen = 200, Attackers = 1500, AttackerMen = 1000, AttackerMorale = 60f });
                    return s;
                }
                World W(Snapshot s) => new World(s, "orcs", s.WatchedSees, new Dictionary<string, ViewParty>());
                double h = 96500;
                double storm = W(Sieged(h)).StormCheck("castle_men").Hours;
                // Imnagath, day 40: lords who could reach the camp within the storm, the walls only after it. The relief comes on behind the camp, 1.5 hours short of the storm's end
                var relief = Man("r3", "Sechen", 6000, 170, 106, 2, 3000);
                relief.Doing = "GoToSettlement";
                relief.TargetSettlement = "castle_men";
                double v = W(Sieged(h, relief)).PerHour(relief);
                relief.Y = (float)(105.5 + (storm - 1.5) * v);
                World w = W(Sieged(h, relief));
                MarchTime toWalls = w.MarchTo(w.SeenOf(relief), 170, 100), toCamp = w.MarchTo(w.SeenOf(relief), camp.X, camp.Y);
                World.StormCheckResult c = w.StormCheck("castle_men");
                Check(toCamp.Reached && toWalls.Reached && toCamp.Hours < storm && toWalls.Hours > storm && c.ReliefCount == 1 && Math.Abs(c.ReliefStrength - 6000) < 1 && c.Comers.Count == 1 && c.Comers[0].At < storm,
                      "KNOWN-FAULTS 3: the storm guard counts a relief that could reach the camp within the storm (" + ToolDef.Num(Math.Round(toCamp.Hours, 1)) + " hours) though the walls only after it ("
                      + ToolDef.Num(Math.Round(toWalls.Hours, 1)) + " hours, the storm " + ToolDef.Num(Math.Round(storm, 1)) + "): strength " + ToolDef.Num(Math.Round(c.ReliefStrength)) + " counted");
            }

            // ---------- 7: who rides to a fight: those with nothing pressing first, however empty their ranks, then the nearest busy ones, and only as many as it takes (orders.helps-enough,
            //            orders.all-help); the reason names the bar ----------
            {
                Runner.Reset();
                moves.Clear();
                var friend = Orc("u7", "Ulf", 300, 150, 100);
                friend.InBattle = true;
                var foe = Man("e7", "Kisha", 900, 150, 100);
                foe.InBattle = true;
                foe.Doing = "EngageParty";
                foe.TargetParty = friend.Id;
                var guard = Orc("g7", "Lugdush", 600, 140, 100, 300, 300);
                guard.InSettlement = "castle_two";
                var rester = Orc("a7", "Amarië", 184, 140, 100, 92, 647);
                rester.InSettlement = "castle_two";
                var keeper = Orc("k7", "Lek", 760, 140, 100, 380, 400);
                keeper.InSettlement = "castle_two";
                var weak = Orc("w7", "Feren", 300, 144, 100, 150, 400);
                var busy = Orc("b7", "Dramthak", 600, 158, 100, 300, 300);
                busy.Doing = "GoToSettlement";
                double h = 96600;
                Snapshot World7(double hh, bool fighting)
                {
                    Snapshot s = ToolWorld(hh, friend, foe, guard, rester, keeper, weak, busy);
                    if (fighting) s.Battles.Add(Fight("p_e7@" + (hh - 1).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), hh - 1, 150, 100, foe.Id, 1200, friend.Id, 1500));
                    return s;
                }
                Hour(World7(h, false));
                Runner.Start(29071, Order("defend", guard, "castle_two"));
                Runner.Start(29072, Order("rest", rester, "castle_two"));
                Runner.Start(29073, Order("garrison", keeper, "castle_two"));
                Runner.Start(29074, Order("defend", weak, "castle_two"));
                Runner.Start(29075, Order("goto", busy, "castle_orc"));
                int mark = Notices().Length;
                moves.Clear();
                Hour(World7(h + 1, true));
                string said = Notices().Substring(mark);
                bool guardRides = Engaged(29071, foe.Id), busyRides = Engaged(29075, foe.Id);
                bool weakRides = Engaged(29074, foe.Id), othersStay = !Engaged(29072, foe.Id) && !Engaged(29073, foe.Id);
                bool restNotFree = !Runner.FreeToRide(Inst(29072)) && Runner.FreeToRide(Inst(29071));
                Check(guardRides && weakRides && busyRides && othersStay && restNotFree,
                      "KNOWN-FAULTS 7: both guards ride to Ulf's fight, the one under half his ranks too, and the nearest lord from another order to tip it; with him it is one and a half times the enemy, so the resting Amarië and the garrison lord Lek, who are farther, stay; one who rests is busy ("
                      + guardRides + ", " + weakRides + ", " + busyRides + ", " + othersStay + ", " + restNotFree + ")");
                // 13: the reason is the bar it is, not a forecast of the fight
                Check(said.Contains("Dramthak rides with all haste to relieve Ulf") && said.Contains("your lords in the fight are under 1.5 times the enemy") && !said.Contains("would not win alone")
                      && said.Contains("with the riders coming in"),
                      "KNOWN-FAULTS 13: the relief notice's reason reads \"under 1.5 times the enemy\", and the fight's length is told as it should go with the riders coming in");
                foreach (int id in new[] { 29071, 29072, 29073, 29074, 29075 }) Runner.Ended(id, "test over");
            }

            // ---------- 9 and 32: the siege order ends "broken" only when the realm has no camp there; its relief warning waits for a camp ----------
            {
                Runner.Reset();
                moves.Clear();
                var lord = Orc("o9", "Oropherion", 3000, 170, 104.5f, 1500, 1500);
                var dain = Orc("d9", "Dáin", 2000, 170, 105.5f, 1000, 1000);
                var relief = Man("r9", "Halbarad", 3000, 178, 100);
                bool camped = false;
                Snapshot Siege9(double hh, bool withRelief)
                {
                    var ps = new List<PartyRow> { lord, dain };
                    if (withRelief) ps.Add(relief);
                    Snapshot s = ToolWorld(hh, ps.ToArray());
                    if (camped)
                    {
                        dain.Besieging = "castle_men";
                        dain.Doing = "BesiegeSettlement";
                        s.SettlementById["castle_men"].BesiegedBy = "orcs";
                        s.SettlementById["castle_men"].Besieger = dain.Id;
                        s.Sieges.Add(new SiegeRow { Settlement = "castle_men", Besieger = dain.Id, BesiegerFaction = "orcs", StartHours = hh - 10, Prep = 0.5f, PrepRate = 0.02f, WallLevel = 1, Advantage = 2f,
                                                    Defenders = 600, DefenderMen = 400, Attackers = 2000, AttackerMen = 1000, AttackerMorale = 80f });
                    }
                    else { dain.Besieging = null; dain.Doing = "Hold"; }
                    return s;
                }
                double h = 96700;
                // 32: no camp yet; a relief as strong as his side comes. Caras Laerolin, day 77: "your side ... at the siege ... No siege of it is known."
                Hour(Siege9(h, false));
                int mark = Notices().Length;
                Runner.Start(29091, Order("besiege", lord, "castle_men", S("storm", 2), S("storm_guard", 0)));
                for (int k = 1; k <= 3; k++) Hour(Siege9(h + k, true));
                string before = Notices().Substring(mark);
                bool inSiege = Inst(29091)?.State == "siege";
                camped = true;
                Hour(Siege9(h + 4, true));
                string after = Notices().Substring(mark);
                Check(inSiege && !before.Contains("A relief is coming to Fornost") && after.Contains("A relief is coming to Fornost") && !after.Contains("No siege of it is known"),
                      "KNOWN-FAULTS 32: the siege order's relief warning waits until a camp of the realm stands at the place, and never says \"No siege of it is known\" (" + inSiege + ")");
                // 9: Oropherion, 4.5 out and not counted as besieging, while Dáin's camp stands: no "was broken" (Caras Laerolin, day 76); once the camp is gone, it is
                mark = Notices().Length;
                for (int k = 5; k <= 14; k++) Hour(Siege9(h + k, false));
                string standing = Notices().Substring(mark);
                bool kept = Inst(29091)?.State == "siege";
                camped = false;
                Hour(Siege9(h + 15, false));
                standing += Notices().Substring(mark + standing.Length);   // one hour without it in the picture ends nothing (besiege.ends)
                Hour(Siege9(h + 16, false));
                string gone = Notices().Substring(mark);
                Check(kept && !standing.Contains("was broken") && gone.Contains("The siege of Fornost was broken."),
                      "KNOWN-FAULTS 9: a siege lord 4.5 from the walls and not besieging keeps his order while the realm's camp stands (10 hours), and is told the siege broke only once no camp is left, the second hour that none shows ("
                      + kept + ", " + standing.Contains("was broken") + ", " + gone.Contains("was broken") + ")");
                Runner.Ended(29091, "test over");
            }

            // ---------- 13: the measure counts the rounds the game fought, and the clock's helpers ----------
            {
                Check(Math.Abs(Forecast.RoundsBetween(1000, 1001.0, 1002.02, "field") - 1.0) < 1e-9 && Math.Abs(Forecast.RoundsBetween(1000, 1000.98, 1002.01, "field") - 1.5) < 1e-9
                      && Math.Abs(Forecast.RoundsBetween(1000, 1001.0, 1002.03, "field") - 1.0) < 1e-9 && Math.Abs(Forecast.RoundsBetween(1000, 1000.0, 1001.2, "field") - 1.0) < 1e-9
                      && Math.Abs(Forecast.RoundsBetween(1000, 1001.5, 1002.6, "siege") - 1.0) < 1e-9,
                      "KNOWN-FAULTS 13: the rounds between two hourly copies are the game's own, a round each half hour from the battle's start (a storm's each hour): 1.0 to 2.02 hours in holds two, where the hours between them counted three");
                // a battle whose men fell exactly as the rules say, copied every 0.98 to 1.03 hours: the measure finds the rules right (it read a fifth weaker before)
                double start = 300000.0;
                double[] at = { 1.02, 2.0, 3.03, 4.01, 5.0, 6.03 };
                int a = 1000, d = 1000, ca = 0, cd = 0;
                double last = 0;
                Forecast.BattleClock clock = null;
                foreach (double t in at)
                {
                    double fought = Forecast.RoundsBetween(start, start + last, start + t, "field");
                    BattleOutcome o = GameBattle.Run("field", false, 1f, new BattleSide { Men = a, Power = 1f, Advantage = 1f, Morale = 100f }, new BattleSide { Men = d, Power = 1f, Advantage = 1f, Morale = 100f }, null, fought);
                    ca += a - o.AttackersLeft; cd += d - o.DefendersLeft;
                    a = o.AttackersLeft; d = o.DefendersLeft;
                    last = t;
                    var b = new BattleRow
                    {
                        Key = "test13@" + start, Kind = "field", X = 0, Y = 0, StartHours = start,
                        Attackers = new BattleSideRow { Leader = "x", Faction = "orcs", Healthy = a, StartHealthy = 1000, Casualties = ca, Power = 1f, Advantage = 1f, Morale = 100f },
                        Defenders = new BattleSideRow { Leader = "y", Faction = "player_k", Healthy = d, StartHealthy = 1000, Casualties = cd, Power = 1f, Advantage = 1f, Morale = 100f }
                    };
                    clock = Forecast.Measured(b, start + t, true);
                }
                Check(clock != null && clock.Measured && Math.Abs(clock.HitAttackers - 1) < 0.05 && Math.Abs(clock.HitDefenders - 1) < 0.05,
                      "KNOWN-FAULTS 13: a battle copied 0.98 to 1.03 hours apart whose men fell as the rules say is measured at the rules' own rates (blows "
                      + ToolDef.Num(Math.Round(clock?.HitAttackers ?? 0, 2)) + " and " + ToolDef.Num(Math.Round(clock?.HitDefenders ?? 0, 2)) + " of the rules')");
                var started = new BattleRow { Key = "lag", Kind = "field", StartHours = 1000 };
                var storming = new BattleRow { Key = "lag2", Kind = "siege", StartHours = 1000 };
                Check(Math.Abs(Forecast.NextRoundLag(started, 1001.3) - 0.3) < 1e-6 && Math.Abs(Forecast.NextRoundLag(storming, 1002.25) - 0.25) < 1e-6 && Forecast.NextRoundLag(null, 5) == 0,
                      "KNOWN-FAULTS 13: a battle copied mid-round has its next round sooner than a full round from now (1.3 hours in: 0.3 sooner)");
                float[] Force(bool led, bool bandit, float men) { float[] f = ForceTraits.Blank(men); f[ForceTraits.Led] = led ? 1 : 0; f[ForceTraits.Bandit] = bandit ? 1 : 0; return f; }
                var bandits = new BattleSideRow(); bandits.Forces.Add(new ForceRow { Party = "b", Faction = "looters", T = Force(false, true, 60) });
                var lords = new BattleSideRow(); lords.Forces.Add(new ForceRow { Party = "l", Faction = "player_k", T = Force(true, false, 400) });
                var caravan = new BattleSideRow(); caravan.Forces.Add(new ForceRow { Party = "c", Faction = "player_k", T = Force(false, false, 40) });
                var town = new BattleSideRow { SettlementLed = true }; town.Forces.Add(new ForceRow { Party = "g", Faction = "player_k", T = Force(false, false, 300) });
                Check(Forecast.UnseenMoraleOf(bandits) == Forecast.BanditMorale && Forecast.UnseenMoraleOf(lords) == GameBattle.UnseenMorale[1] && Forecast.UnseenMoraleOf(caravan) == Forecast.UnledMorale
                      && Forecast.UnseenMoraleOf(town) == GameBattle.UnseenMorale[1],
                      "KNOWN-FAULTS 13: a side the realm cannot see is taken at the morale of its kind in the records: bandits 43, a caravan 50, lords' parties and a holding's defenders 100");
            }

            // ---------- 38: no ride from shelter while the danger is over the bar; no new rider to a fight lost as the riders would come in ----------
            {
                Runner.Reset();
                moves.Clear();
                // Lasgalor (castle_orc); Lorgath's host 12 south of it, slow; the fight of Ratagost and Mogdar 12 north of it
                var legolas = Orc("l38", "Legolas", 554, 100, 96, 277, 277);
                var runi = Orc("n38", "Rúni", 580, 100, 100, 290, 290);
                runi.InSettlement = "castle_orc";
                var lorgath = Man("lg38", "Lorgath", 2000, 100, 88, 1);
                var ratagost = Orc("rt38", "Ratagost", 224, 100, 112);
                ratagost.InBattle = true;
                var mogdar = Man("mg38", "Mogdar", 241, 100, 112);
                mogdar.InBattle = true;
                mogdar.Doing = "EngageParty";
                mogdar.TargetParty = ratagost.Id;
                double h = 96800;
                Snapshot World38(double hh, bool fighting)
                {
                    Snapshot s = ToolWorld(hh, legolas, runi, lorgath, ratagost, mogdar);
                    s.SettlementById["castle_orc"].Name = "Lasgalor";
                    if (fighting) s.Battles.Add(Fight("p_mg38@" + (hh - 1).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), hh - 1, 100, 112, mogdar.Id, 650, ratagost.Id, 900));
                    return s;
                }
                Hour(World38(h, false));
                Runner.Start(29381, Order("hold", legolas));
                Runner.Start(29382, Order("garrison", runi, "castle_orc"));
                Hour(World38(h + 1, false));
                bool sheltered = Inst(29381)?.Shelter == "castle_orc";
                legolas.X = 100; legolas.Y = 100; legolas.InSettlement = "castle_orc";
                Hour(World38(h + 2, false));
                moves.Clear();
                Hour(World38(h + 3, true));
                bool neither = !Engaged(29381, mogdar.Id) && !Engaged(29382, mogdar.Id) && Inst(29381)?.Shelter != null;
                // the control: Lorgath gone far off, the same fight: Legolas rides; Rúni, on garrison, never does
                lorgath.Y = 10;
                moves.Clear();
                Hour(World38(h + 4, true));
                bool ridesOnceClear = Engaged(29381, mogdar.Id) && !Engaged(29382, mogdar.Id);
                Check(sheltered && neither && ridesOnceClear,
                      "KNOWN-FAULTS 38: Legolas, sheltering in Lasgalor from Lorgath (2,000 against 554), is not sent to Ratagost's fight 12 north while that danger is over his caution bar, nor is Rúni on garrison; "
                      + "with Lorgath gone, Legolas rides (" + sheltered + ", " + neither + ", " + ridesOnceClear + ")");
                foreach (int id in new[] { 29381, 29382 }) Runner.Ended(id, "test over");

                // riders counted by when they come: a host of 6,000 men joins the enemy within the hour, the riders (10,500 strength, 2,100 men) only after 2 to 6 hours
                Runner.Reset();
                moves.Clear();
                var vugra = Orc("v38", "Vugra", 2000, 150, 100, 1000, 1000);
                vugra.InBattle = true;
                var kisha = Man("k38", "Kisha", 2000, 150, 100, 4, 1000);
                kisha.InBattle = true;
                kisha.Doing = "EngageParty";
                kisha.TargetParty = vugra.Id;
                var host = Man("h38", "Yurzal", 9000, 153, 100, 4, 6000);
                var riders = Enumerable.Range(0, 7).Select(i => Orc("x38" + i, "Rider" + i, 1500, 160 + 2.5f * i, 100, 300, 300)).ToList();
                Snapshot Lost(double hh, bool fighting)
                {
                    Snapshot s = ToolWorld(hh, new[] { vugra, kisha, host }.Concat(riders).ToArray());
                    if (fighting) s.Battles.Add(Fight("p_k38@" + (hh - 1).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), hh - 1, 150, 100, kisha.Id, 1000, vugra.Id, 1000));
                    return s;
                }
                Hour(Lost(h + 10, false));
                for (int i = 0; i < riders.Count; i++) Runner.Start(29383 + i, Order("hold", riders[i], null, S("caution", 0)));
                moves.Clear();
                Hour(Lost(h + 11, true));
                bool noneSent = !Enumerable.Range(0, riders.Count).Any(i => Engaged(29383 + i, kisha.Id));
                double ours = 2000 + riders.Sum(r => r.Strength), theirs = 2000 + 9000;
                Check(ours > theirs && noneSent,
                      "KNOWN-FAULTS 38: riders who together outweigh the enemy (" + Text.N((int)ours) + " against " + Text.N((int)theirs) + ") are not sent to a fight that, run ahead with each coming in at the hour he could, "
                      + "the enemy's host of 6,000 men there within the hour, would be lost (" + noneSent + ")");
                for (int i = 0; i < riders.Count; i++) Runner.Ended(29383 + i, "test over");
            }

            // ---------- 39: harass's clock starts only once the lord is in his area; the group is counted as within() measures ----------
            {
                Runner.Reset();
                moves.Clear();
                // Hollin Gate, days 98-100: lords starting 42 to 60 away turned home after 12 hours without ever coming within 12
                var gain = Orc("g39", "Gaín", 822, 222, 100, 411, 411);
                var host = Man("e39", "Ugrash", 1962, 174, 100, 4, 981);
                double h = 97000;
                Hour(ToolWorld(h, gain, host));
                int mark = Notices().Length;
                Runner.Start(29391, Order("harass", gain, "castle_men"));
                for (int k = 1; k <= 16; k++) Hour(ToolWorld(h + k, gain, host));
                string said = Notices().Substring(mark);
                bool stillOut = !said.Contains("goes back to his post") && Inst(29391) != null && Inst(29391).State != "withdraw";
                Check(stillOut, "KNOWN-FAULTS 39: a harasser still riding to his place, 50 from it, does not turn back after withdraw_hours (16 hours) though enemy strength near the place outweighs him ("
                                + Inst(29391)?.State + ")");
                Runner.Ended(29391, "test over");
                // Dale, day 97: "against 0 of Aragorn's harassing group there", Aragorn 24.6 from its centre, nearer its gate
                var aragorn = Orc("a39", "Aragorn", 2586, 170, 124.6f, 1293, 1293);
                Snapshot dale = ToolWorld(h + 20, aragorn);
                dale.SettlementById["castle_men"].Gx = 170;
                dale.SettlementById["castle_men"].Gy = 103;
                World wd = Runner.WorldFor(dale);
                IScope sc = Runner.WatchScope(wd, aragorn.Id, new KeyValuePair<string, string>[0]);
                bool within = Expr.Truthy(sc.Call("within", new object[] { "castle_men", 24.0 }));
                double group = Expr.Number(sc.Call("mates_strength", new object[] { "castle_men", 24.0 }));
                Check(within && Math.Abs(group - 2586) < 1,
                      "KNOWN-FAULTS 39: a lord within 24 of a holding by within() (24.6 from its centre, 21.6 from its gate) counts in his group's strength there too (" + ToolDef.Num(Math.Round(group)) + ")");
            }

            // ---------- 40: a siege is not begun while the relief already meets the order's own lift bar ----------
            {
                Runner.Reset();
                moves.Clear();
                // Garthness, day 195: Kisha "waited 12 hours ... Besieging now" in the hour Geir lifted by the bar at 263%
                var kisha = Orc("k40", "Kisha", 2000, 170, 105, 1000, 1000);
                var orvar = Orc("v40", "Orvar", 1500, 40, 100, 750, 750);
                var relief = Man("r40", "Halbarad", 5260, 176, 100, 4, 2630);
                double h = 97100;
                Hour(ToolWorld(h, kisha, orvar, relief));
                var order = Order("besiege", kisha, "castle_men", S("wait_hours", 12), S("withdraw_on_relief", 1.3), S("relief_hours", 12), S("storm", 2), S("storm_guard", 0), S("caution", 3));
                order.Lords.Add(orvar.Id);
                int mark = Notices().Length;
                Runner.Start(29401, order);
                var trace40 = new List<string>();
                for (int k = 1; k <= 14; k++) { Hour(ToolWorld(h + k, kisha, orvar, relief)); trace40.Add(Inst(29401)?.State + ":" + Inst(29401)?.LastStep); }
                string held = Notices().Substring(mark);
                bool waits = Inst(29401)?.State == "muster" && !held.Contains("Besieging now") && Count(held, "Kisha holds off besieging Fornost") == 1;
                Hour(ToolWorld(h + 15, kisha, orvar));
                string later = Notices().Substring(mark);
                Check(waits && later.Contains("Kisha waited 12 hours near Fornost; 0 of 1 lords came. Besieging now.") && Inst(29401)?.State == "siege",
                      "KNOWN-FAULTS 40: with the relief at 263% of his side and the lift bar 1.3, Kisha holds off besieging (told once) past his 12-hour wait, and besieges once the relief is gone (" + waits + ", " + Inst(29401)?.State + ", told " + Count(held, "Kisha holds off besieging Fornost") + (waits ? "" : ", " + string.Join(" ; ", trace40.Take(3))) + ")");
                Runner.Ended(29401, "test over");
            }

            // ---------- 41: the rule for shelter under any order keeps him to his shelter for six hours, also while he is still on his way there, and lets him out by the guard's rule alone ----------
            {
                Runner.Reset();
                moves.Clear();
                // Westoft (castle_orc) 35 west; his order's place, castle_two, will not hold against the raiders by it. Doctrine run days 192-196: Oropherion turned 42 times
                var oro = Orc("o41", "Oropherion", 240, 135, 100, 120, 120);
                var raiders = new PartyRow { Id = "p_rx41", Name = "Rhûn Raiders", Faction = "looters", Kind = "bandit", Men = 400, Strength = 800, Speed = 3, X = 142, Y = 103, Doing = "Hold", Spottable = true };
                Snapshot World41(double hh)
                {
                    Snapshot s = ToolWorld(hh, oro, raiders);
                    s.SettlementById["castle_two"].GarrisonStrength = 10;
                    return s;
                }
                double h = 97200;
                Hour(World41(h));
                int mark = Notices().Length;
                Runner.Start(29411, Order("goto", oro, "castle_two"));
                Hour(World41(h + 1));
                bool went = Inst(29411)?.Shelter == "castle_orc";
                bool keptOutside = true;   // the raiders are out of his range from the second hour on
                var trace41 = new List<string>();
                string early = "";
                for (int k = 2; k <= 8; k++)
                {
                    oro.X = Math.Max(100, 135 - 4.2f * (k - 1));
                    Hour(World41(h + k));
                    if (k <= 5) keptOutside &= Inst(29411)?.Shelter == "castle_orc";
                    if (k == 5) early = Notices().Substring(mark);
                    trace41.Add(k + ":" + (Inst(29411)?.Shelter ?? "none") + ":" + Inst(29411)?.LastStep);
                }
                oro.X = 100; oro.InSettlement = "castle_orc";
                Hour(World41(h + 9));
                bool outInside = Inst(29411)?.Shelter == null;
                int told41 = Count(early, "Oropherion") > 0 ? early.Split('\n').Count(l => l.Contains("Oropherion") && l.Contains("Orc Castle")) : 0;
                Check(went && keptOutside && outInside && told41 == 1,
                      "KNOWN-FAULTS 41: once the raiders are out of his range on the way to Westoft he doesn't turn back at once: he keeps to his shelter for six hours (guard.inside-hours, guard.comes-out), then he is out again, and the agent is told of the shelter once ("
                      + went + ", " + keptOutside + ", " + outInside + ", told " + told41 + (keptOutside ? "" : ", " + string.Join(" ; ", trace41)) + ")");
                Runner.Ended(29411, "test over");
            }

            // ---------- 44: a food trip is judged by his food before and after, whoever bought it ----------
            {
                Runner.Reset();
                moves.Clear();
                // Faldira, day 19: "2 days of food left; Bagmosh sells food", then "could buy no food at Bagmosh" with 15 days of food at the gate
                var faldira = Orc("f44", "Faldira", 600, 100, 140, 300, 1000);
                faldira.FoodDays = 0;
                faldira.FoodItems = 0;
                Snapshot FoodWorld(double hh)
                {
                    Snapshot s = ToolWorld(hh, faldira);
                    s.SettlementById["village_orc"].MarketFood = 120;
                    return s;
                }
                double h = 97300;
                Hour(FoodWorld(h));
                Runner.Start(29441, Order("goto", faldira, "castle_two"));
                Hour(FoodWorld(h + 1));
                bool trip = Inst(29441)?.SupplyAt == "village_orc";
                // the game's own buying fed him on the way; our purchase at the gate then finds nothing more to buy
                faldira.FoodItems = 30;
                faldira.FoodDays = 3;
                Runner.FoodTrip(29441, 0, "bought no food at Orc Village");
                long bought0 = Diag.CountOf("tool:food runs bought"), failed0 = Diag.CountOf("tool:food runs failed");
                Hour(FoodWorld(h + 2));
                bool fed = Inst(29441)?.SupplyAt == null && Diag.CountOf("tool:food runs bought") == bought0 + 1 && Diag.CountOf("tool:food runs failed") == failed0;
                // hungry again: the same market is not barred
                faldira.FoodItems = 0;
                faldira.FoodDays = 0;
                moves.Clear();
                Hour(FoodWorld(h + 3));
                bool notBarred = Inst(29441)?.SupplyAt == "village_orc" && moves.Any(m => m.Key == 29441 && m.Value.Verb == "buy" && m.Value.Place == "village_orc");
                // and when his food did not rise, it is a failed trip: "could buy no food", the market left out
                Runner.FoodTrip(29441, 0, "bought no food at Orc Village");
                Hour(FoodWorld(h + 4));
                string step2 = Inst(29441)?.LastStep ?? "";
                moves.Clear();
                Hour(FoodWorld(h + 5));
                bool barred = step2.Contains("could buy no food at Orc Village") && Inst(29441)?.SupplyAt == null && !moves.Any(m => m.Key == 29441 && m.Value.Verb == "buy");
                Check(trip && fed && notBarred && barred,
                      "KNOWN-FAULTS 44: a trip on which the game fed the lord ends as fed, not failed, and the market stays open; one on which his food did not rise is \"could buy no food\" and the market is left out ("
                      + trip + ", " + fed + ", " + notBarred + ", " + barred + (barred ? "" : ", " + step2) + ")");
                Runner.Ended(29441, "test over");
            }

            Runner.MoveSink = keptMove;
            Runner.ReleaseSink = keptRelease;
            Runner.Reset();
        }
    }
}
