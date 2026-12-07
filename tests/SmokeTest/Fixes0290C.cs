using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 7, 2026: the module's share of the faults in what the agent is told (docs/KNOWN-FAULTS.md 11, 14, 15, 31, 46, 50, 51, 63), each on the made-up world with the
        /// numbers of the fault's example where the world allows. The war room's share (12, 15's files page, 16, 46, 52) is in its self-test.
        /// </summary>
        private static void Fixes0290CTests()
        {
            MeasureJoinTests();
            DistantSiegeTests();
            SeenListTests();
            SamePointTests();
            SightingNameTests();
            StormLookupTests();
            TakingsHistoryTests();
            FightsTests();
        }

        // ---------- 11: a battle's measured rates leave out the hours a relief joined, and storm hours once it is a storm no more ----------

        private static void MeasureJoinTests()
        {
            Forecast.ResetMarks();
            // Stranding, day 175 of run 20261205-1200-C2, as the world records have it hour by hour: Aragorn's camp (the attackers, the realm's) storming 200-odd
            // defenders, then a relief of 2 parties (958) and of 56 more (12,434) turning the storm into a battle outside the walls
            var hours = new[] { 2196586, 2196587, 2196588, 2196589, 2196590, 2196591, 2196592, 2196593, 2196594, 2196595, 2196596, 2196597, 2196598, 2196599 };
            var aMen = new[] { 8437, 8433, 8431, 8430, 8429, 8428, 8426, 8421, 8418, 8416, 8286, 8144, 8009, 7869 };
            var aFell = new[] { 276, 280, 282, 283, 284, 285, 287, 292, 295, 297, 427, 569, 704, 844 };
            var dMen = new[] { 236, 230, 227, 224, 219, 213, 209, 204, 200, 958, 12434, 12250, 12339, 12174 };
            var dFell = new[] { 675, 681, 684, 691, 696, 702, 706, 711, 715, 720, 899, 1083, 1260, 1425 };
            var dStart = new[] { 905, 905, 905, 905, 905, 905, 905, 905, 905, 1668, 13323, 13323, 13589, 13589 };
            var aPower = new[] { 2.127f, 2.128f, 2.128f, 2.128f, 2.128f, 2.128f, 2.128f, 2.128f, 2.128f, 2.357f, 2.366f, 2.376f, 2.382f, 2.391f };
            var dPower = new[] { 2.714f, 2.743f, 2.752f, 2.722f, 2.719f, 2.718f, 2.718f, 2.725f, 2.737f, 1.916f, 1.825f, 1.828f, 1.828f, 1.832f };
            BattleRow Row(int i) => new BattleRow
            {
                Key = "stranding", Kind = i >= 9 ? "siege_outside" : "siege", Settlement = "town_stranding", Town = true, StartHours = 2196471.28, SettlementAdvantage = 0.878f,
                Attackers = new BattleSideRow { Leader = "p_aragorn", Faction = "player_k", Healthy = aMen[i], Casualties = aFell[i], StartHealthy = 8713, Power = aPower[i], Advantage = i >= 9 ? 1.33f : 1.23f, Morale = 100 },
                Defenders = new BattleSideRow { Leader = "town_stranding", Faction = "orcs", SettlementLed = true, Healthy = dMen[i], Casualties = dFell[i], StartHealthy = dStart[i], Power = dPower[i], Advantage = 1f, Morale = 98 }
            };
            var clocks = new Dictionary<int, Forecast.BattleClock>();
            for (int i = 0; i < hours.Length; i++) clocks[hours[i]] = Forecast.Measured(Row(i), hours[i], true);
            Forecast.BattleClock at98 = clocks[2196598], at96 = clocks[2196596], at99 = clocks[2196599];
            Check(Forecast.Joined(Row(9).Defenders, Row(10).Defenders) && Forecast.Joined(Row(8).Defenders, Row(9).Defenders) && !Forecast.Joined(Row(11).Defenders, Row(12).Defenders)
                  && !Forecast.Joined(Row(5).Attackers, Row(6).Attackers),
                  "KNOWN-FAULTS 11: a relief joining is seen hour by hour (200 to 958, 958 to 12,434); 266 men more in an hour against 12,250 (2%) and a side only falling are not");
            Check(at96 == null,
                  "KNOWN-FAULTS 11: the hour after the great relief joined, nothing is measured (the storm hours do not count for the battle outside the walls, the relief's hours are left out; no measure from the start either): run by the rules");
            // (these rows carry no troop spreads or perks, so the rules' expectation is the plain one; on the world records' own frames, spreads and perks in, it comes to 91%)
            Check(at98 != null && at98.Measured && Math.Abs(at98.MeasuredHours - 2) < 0.01 && at98.HitDefenders < 1.4 && at98.HitDefenders > 0.6,
                  "KNOWN-FAULTS 11: at hour 2196598 (Stranding) the enemy's blows are measured over the 2 hours since the relief, at " + (at98 == null ? "none" : Math.Round(at98.HitDefenders * 100) + "%")
                  + ", under the fault's 140% (the tool said 165% with the relief's hour and 9 storm hours in its 12), over " + (at98 == null ? "-" : at98.MeasuredHours.ToString("0.#")) + " hours");
            Check(at99 != null && at99.Measured && Math.Abs(at99.MeasuredHours - 3) < 0.01,
                  "KNOWN-FAULTS 11: an hour with only a few joiners (266 men against 12,250) stays in the measure: 3 hours at 2196599 (" + (at99 == null ? "none" : at99.MeasuredHours.ToString("0.#")) + ")");
            // a battle in the open whose side doubled within its kept hours is not measured from its start (that would take the joiners in whole)
            Forecast.ResetMarks();
            BattleRow Field(int k, int defenders) => new BattleRow
            {
                Key = "field_join", Kind = "field", StartHours = 3000, X = 10, Y = 10,
                Attackers = new BattleSideRow { Leader = "p_a", Faction = "orcs", Healthy = 1000 - 20 * k, Casualties = 20 * k + 40, StartHealthy = 1040, Power = 2, Advantage = 1, Morale = 80 },
                Defenders = new BattleSideRow { Leader = "p_d", Faction = "player_k", Healthy = defenders, Casualties = 30 * k + 60, StartHealthy = 600, Power = 2, Advantage = 1, Morale = 80 }
            };
            Forecast.Measured(Field(0, 500), 3002, true);
            Forecast.BattleClock joined = Forecast.Measured(Field(1, 1400), 3003, true);
            Check(joined == null,
                  "KNOWN-FAULTS 11: a battle in the open whose other side grew from 500 to 1,400 in its only kept hour is run by the rules, not measured from its start");
            Forecast.ResetMarks();
        }

        // ---------- 14: an enemy town the realm besieges far from its lands is in its view ----------

        private static void DistantSiegeTests()
        {
            var bolg = new PartyRow { Id = "p_bolg14", Leader = "lord_bolg14", Name = "Bolg", Faction = "orcs", Kind = "lord", Men = 3000, Strength = 6000, Speed = 3, X = 141, Y = 166, Doing = "BesiegeSettlement", Besieging = "town_far", TargetSettlement = "town_far", Spottable = true };
            Snapshot s = ToolWorld(4000, bolg);
            // Stranding stood 64.3 from the realm's nearest holding; this one 66 from Orc Keep, besieged by Bolg and inside his sight
            Add(s, new SettlementRow { Id = "town_far", Name = "Stranding", Kind = "town", Faction = "player_k", X = 140, Y = 166, Garrison = 420, Militia = 300, GarrisonStrength = 700, MilitiaStrength = 250, WallLevel = 2, BesiegedBy = "orcs", Besieger = "p_bolg14" });
            Add(s, new SettlementRow { Id = "town_away", Name = "Far Away", Kind = "town", Faction = "player_k", X = 140, Y = 230, Garrison = 300, Militia = 100, WallLevel = 2 });
            s.InspectedByWatched.Add("town_far");
            View v = Views.Build(s, "orcs", s.WatchedSees, s.HostileToWatched, null);
            ViewHolding far = v.Frontier.FirstOrDefault(h => h.Id == "town_far");
            World w = new World(s, "orcs", s.WatchedSees, new Dictionary<string, ViewParty>());
            string page = Facts.EnemyHoldings(w, v).TryGetValue("town_far", out string p) ? p : null;
            Check(far != null && far.Garrison == 420 && far.HoldsUpTo > 0 && !v.Frontier.Any(h => h.Id == "town_away") && page != null && page.Contains("garrison 420") && !page.Contains("not in your sight"),
                  "KNOWN-FAULTS 14: an enemy town the realm besieges 66 from its nearest holding is in its view with its garrison counted (look-up: " + (page?.Split('\n')[0] ?? "none") + "); one far off and out of sight is not");
        }

        // ---------- 15: every party seen in the view and the files; the printed list cuts caravans before lords ----------

        private static void SeenListTests()
        {
            var parties = new List<PartyRow>();
            // 45 enemy caravans, villagers and patrols close by Orc Castle, and 6 enemy lords further off (Thrazgul 826, Mugzun 546 ... as before Erebor, days 107-109)
            for (int i = 0; i < 45; i++)
                parties.Add(new PartyRow { Id = "p_cv" + i, Name = "Caravan " + i, Faction = "player_k", Kind = i % 3 == 0 ? "caravan" : i % 3 == 1 ? "villager" : "other", Men = 30, Strength = i == 0 ? 0 : 25,
                                           X = 102 + i * 0.1f, Y = 103, Doing = "GoToSettlement", Spottable = true });
            string[] names = { "Thrazgul", "Mugzun", "Kaznia", "Skraat", "Snagduf", "Kazrag" };
            int[] strength = { 826, 546, 494, 336, 302, 564 };
            for (int i = 0; i < names.Length; i++)
                parties.Add(new PartyRow { Id = "p_lc" + i, Leader = "lord_lc" + i, Name = names[i], Faction = "player_k", Kind = "lord", Men = strength[i] / 2, Strength = strength[i], Speed = 4,
                                           X = 100, Y = 121 + i, Doing = "Hold", Spottable = true });
            Snapshot s = ToolWorld(4100, parties.ToArray());
            View v = Views.Build(s, "orcs", s.WatchedSees, s.HostileToWatched, null);
            List<ViewParty> listed = v.Listed();
            string report = Views.Report(v, null);
            Check(v.Seen.Count == 51 && listed.Count == 40 && v.SeenNotListed == 11 && listed.Take(6).All(x => x.Kind == "lord") && report.Contains("IN VIEW (40, and 11 more further off)")
                  && report.Contains("Kazrag [lord_lc5]"),
                  "KNOWN-FAULTS 15: the 6 enemy lords further off are listed before the 45 caravans, villagers and patrols nearer; the view keeps all 51, the printed list 40 and says the rest ("
                  + listed.Count + " listed, " + v.SeenNotListed + " more, " + v.Seen.Count + " in the view)");
            Check(report.Contains("Caravan 0 [p_cv0] (Kingdom of Arnor and Gondor): 30 men, strength not measured") && report.Contains("Caravan 1 [p_cv1] (Kingdom of Arnor and Gondor): 30 men, strength 25"),
                  "KNOWN-FAULTS 15: a caravan whose strength was not measured says so (it read strength 0); one measured gives it");
            // the files the tools read: the view file and the question book hold every party seen
            string root = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            LiveMap.WriteView(s, v, "orcs");
            Files.FlushAll();
            string viewFile = Path.Combine(root, "live", "smoketest", "view_orcs.json");
            JObject vf = File.Exists(viewFile) ? JObject.Parse(File.ReadAllText(viewFile)) : null;
            int inFile = (vf?["seen"] as JArray)?.Count ?? -1;
            var book = JObject.FromObject(Views.Book(v, null, 1, null, null), Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings { ContractResolver = new Newtonsoft.Json.Serialization.DefaultContractResolver { NamingStrategy = new Newtonsoft.Json.Serialization.SnakeCaseNamingStrategy() } }));
            int inBook = (book["lists"]?["enemies"] as JArray)?.Count(it => ((string)it["t"] ?? "").StartsWith("- ENEMY")) ?? -1;
            Check(inFile == 51 && inBook == 51 && (vf?["seen"] as JArray).Any(x => (string)x["lord"] == "lord_lc5"),
                  "KNOWN-FAULTS 15: the view file the battle questions read and the question book hold all 51 parties seen, the cut ones too (" + inFile + " in the view file, " + inBook + " in the book)");
        }

        // ---------- 31: the straight line and the road to the same point ----------

        private static void SamePointTests()
        {
            bool known = Roads.Known;
            try
            {
                Roads.Known = true;
                // Kazrag, strength 564, 2 from Fornost's gate and 5.5 from its middle on the far side, standing on the ground its gate serves (day 168: "6.2 (2.0 by road) away")
                var kazrag = new PartyRow { Id = "p_kz", Leader = "lord_kz", Name = "Kazrag", Faction = "player_k", Kind = "lord", Men = 280, Strength = 564, Speed = 4, X = 170, Y = 105.5f, Doing = "Hold", Spottable = true, Entrance = "castle_men" };
                Snapshot s = ToolWorld(4200, kazrag);
                SettlementRow fornost = s.SettlementById["castle_men"];
                fornost.Gx = 170;
                fornost.Gy = 103.5f;
                s.Roads = new RoadBook();
                View v = Views.Build(s, "orcs", s.WatchedSees, s.HostileToWatched, null);
                ViewParty kp = v.Seen.FirstOrDefault(x => x.Id == "p_kz");
                World w = new World(s, "orcs", s.WatchedSees, new Dictionary<string, ViewParty>());
                string relief = w.ReliefText("castle_men", 15);
                Check(kp != null && kp.Near == "Fornost" && Math.Abs(kp.NearDistance - 2f) < 0.05 && !float.IsNaN(kp.NearRoad) && kp.NearRoad >= kp.NearDistance - 0.01
                      && relief.Contains("Kazrag, strength 564, 2.0 (2.0 by road) away") && Math.Abs(w.CrowDistance("p_kz", "castle_men") - 2) < 0.01 && Math.Abs(w.Distance("p_kz", "castle_men") - 5.5) < 0.01,
                      "KNOWN-FAULTS 31: the straight line is measured to the gate, as the road is, so the road is never the shorter (view " + kp?.NearDistance + " (" + kp?.NearRoad + " by road); relief: " + relief + ")");
            }
            finally { Roads.Known = known; }
        }

        // ---------- 51: an out-of-sight party's name, leader and strength are its sighting's ----------

        private static void SightingNameTests()
        {
            // Salurian's Party, seen leaderless at 508 men, strength 1,358; out of sight Bagai took it over and it was renamed
            var party = new PartyRow { Id = "p_sal", Leader = "lord_6_3", Name = "Bagai's Party", Faction = "player_k", Kind = "lord", Men = 640, Strength = 1900, Speed = 4, X = 150, Y = 150, Doing = "Hold", Spottable = true };
            Snapshot s = ToolWorld(4300, party);
            s.WatchedSees.Remove("p_sal");
            var last = new Dictionary<string, ViewParty>
            {
                ["p_sal"] = new ViewParty { Id = "p_sal", Lord = null, Name = "Salurian's Party", Faction = "player_k", FactionName = "Kingdom of Arnor and Gondor", Relation = "enemy", Kind = "lord", Men = 508, Strength = 1358,
                                            X = 140, Y = 140, SeenHours = 4262, Doing = "holding position" }
            };
            World w = new World(s, "orcs", s.WatchedSees, last);
            Dictionary<string, string> pages = Facts.Lookups(w, last);
            string page = pages.TryGetValue("p_sal", out string pg) ? pg : null;
            Check(w.Name("p_sal") == "Salurian's Party" && w.Tag("p_sal") == "p_sal" && w.KnownStrength("p_sal") == 1358 && w.KnownMen("p_sal") == 508
                  && page != null && page.StartsWith("Salurian's Party [p_sal] (Kingdom of Arnor and Gondor): 508 men, strength 1,358; last seen 38 hours ago") && !pages.Values.Any(x => x.Contains("Bagai")),
                  "KNOWN-FAULTS 51: a party out of sight goes by its sighting: name, leader, men and strength (" + (page?.Split('\n')[0] ?? "no page") + ")");
            // in view again, it goes by what the realm sees now
            s.WatchedSees["p_sal"] = new Sighting { Party = "p_sal", By = "Bolg", Distance = 10f };
            World w2 = new World(s, "orcs", s.WatchedSees, last);
            Check(w2.Name("p_sal") == "Bagai's Party" && w2.Tag("p_sal") == "lord_6_3" && w2.KnownStrength("p_sal") == 1900,
                  "KNOWN-FAULTS 51: once in view again, the party goes by what the realm sees now (" + w2.Name("p_sal") + " [" + w2.Tag("p_sal") + "])");
        }

        // ---------- 63: a lord in a storm is listed with the storm's end, then his march ----------

        private static void StormLookupTests()
        {
            Forecast.ResetMarks();
            Runner.Reset();
            // Aragorn's lord Gothmog in the storm of Fornost (the enemy's castle) for days yet; Orc Castle's page lists him soonest-first with the storm's end, then his march
            var gothmog = new PartyRow { Id = "p_gm", Leader = "lord_gm", Name = "Gothmog", Faction = "orcs", Kind = "lord", Men = 900, Strength = 1800, Speed = 4, X = 168, Y = 100, Doing = "BesiegeSettlement",
                                         Besieging = "castle_men", InBattle = true, Spottable = true };
            Snapshot s = ToolWorld(4400, gothmog);
            s.Battles.Add(new BattleRow
            {
                Key = "storm63", Kind = "siege", Settlement = "castle_men", StartHours = 4399.5, SettlementAdvantage = 3f, X = 170, Y = 100,
                Attackers = new BattleSideRow { Leader = "p_gm", Faction = "orcs", Healthy = 900, StartHealthy = 900, Power = 2, Advantage = 0.9f, Morale = 80, Parties = { "p_gm" } },
                Defenders = new BattleSideRow { Leader = "castle_men", Faction = "player_k", SettlementLed = true, Healthy = 250, StartHealthy = 250, Power = 1.5f, Advantage = 1, Morale = 60, Parties = { "castle_men" } }
            });
            World w = new World(s, "orcs", s.WatchedSees, new Dictionary<string, ViewParty>());
            Dictionary<string, string> pages = Facts.Lookups(w, new Dictionary<string, ViewParty>());
            string orc = pages.TryGetValue("castle_orc", out string p) ? p : "";
            string line = orc.Split('\n').FirstOrDefault(l => l.Contains("Gothmog [lord_gm]")) ?? "";
            Check((line.Contains("in the storm until about ") || line.Contains("in the storm past ")) && System.Text.RegularExpressions.Regex.IsMatch(line, @"then about \d+ h") && !System.Text.RegularExpressions.Regex.IsMatch(line, @"Gothmog \[lord_gm\] \(strength 1,800, about \d+ h"),
                  "KNOWN-FAULTS 63: a lord in a storm is listed with the storm's end by its clock, then his march (" + line.Trim() + ")");
            Forecast.ResetMarks();
            Runner.Reset();
        }

        // ---------- 50: the won battles on record are this game's history's, and in a run the run's ----------

        private static void TakingsHistoryTests()
        {
            string dir = Path.Combine(Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), "takings0290c");
            Directory.CreateDirectory(dir);
            string Row(string load, double hours, int fallen) => "{\"hours\":" + hours + ",\"realm\":\"orcs\",\"kind\":\"field\",\"load\":" + (load == null ? "null" : "\"" + load + "\"") + ",\"enemy_fallen\":" + fallen + ",\"loot\":" + fallen * 20 + ",\"prisoners\":" + fallen / 3 + ",\"ransom\":" + fallen * 7 + "}";
            // the campaign's file: records before labels began, two other runs from the same save (A, B), and this save's own history (C, then this session D)
            File.WriteAllLines(Path.Combine(dir, "takings.jsonl"), new[]
            {
                Row(null, 800, 100), Row(null, 950, 80), Row("A", 1100, 300), Row("A", 1150, 200), Row("B", 1120, 400), Row("C", 1200, 90), Row("C", 1250, 60), Row("D", 1310, 50)
            });
            var history = new History { Load = "D", Before = new List<HistoryStep> { new HistoryStep { Load = null, Until = 1000 }, new HistoryStep { Load = "C", Until = 1300 } } };
            Takings.Reset(dir);
            int all = Takings.For("orcs").Battles;
            Takings.Reset(dir, history);
            int lived = Takings.For("orcs").Battles;
            Takings.Reset(dir, history, 1000);
            int run = Takings.For("orcs").Battles;
            Takings.Reset(dir, history, 1300);
            int dayOne = Takings.For("orcs").Battles;
            string text = Takings.Text("orcs");
            Check(all == 8 && lived == 5 && run == 3 && dayOne == 1 && text.Contains("too few to reckon"),
                  "KNOWN-FAULTS 50: the won battles on record are those of the save's lived history (" + lived + " of " + all + " rows), in a run only the run's (" + run + "), and on a run's first day too few to reckon ("
                  + dayOne + ": " + text + ")");
            Takings.Reset(Brain.Dir);
        }

        // ---------- 46: each battle's winners and what they keep, in the view file, for the battle questions ----------

        private static void FightsTests()
        {
            Forecast.ResetMarks();
            // a battle 4 from Orc Keep: 10 enemy parties (1,280 men) against the realm's Forim, who has 1 man left (doctrine run day 146)
            var forim = new PartyRow { Id = "p_forim", Leader = "lord_forim", Name = "Forim", Faction = "orcs", Kind = "lord", Men = 1, Strength = 2, Speed = 4, X = 144, Y = 100, InBattle = true, Doing = "Hold", Spottable = true };
            var host = new PartyRow { Id = "p_dg", Leader = "lord_dg", Name = "Dûlmash", Faction = "player_k", Kind = "lord", Men = 1280, Strength = 2600, Speed = 4, X = 144.2f, Y = 100, InBattle = true, Doing = "EngageParty", Spottable = true };
            Snapshot s = ToolWorld(4500, forim, host);
            s.Battles.Add(new BattleRow
            {
                Key = "forim46", Kind = "field", StartHours = 4497, X = 144, Y = 100,
                Attackers = new BattleSideRow { Leader = "p_dg", Faction = "player_k", Healthy = 1280, StartHealthy = 1300, Casualties = 20, Power = 2, Advantage = 1, Morale = 90, Parties = { "p_dg" } },
                Defenders = new BattleSideRow { Leader = "p_forim", Faction = "orcs", Healthy = 1, StartHealthy = 60, Casualties = 59, Power = 2, Advantage = 1, Morale = 20, Parties = { "p_forim" } }
            });
            View v = Views.Build(s, "orcs", s.WatchedSees, s.HostileToWatched, null);
            ClockItem fight = v.ClockItems.FirstOrDefault(c => c.Kind == "battle");
            LiveMap.WriteView(s, v, "orcs");
            Files.FlushAll();
            string viewFile = Path.Combine(Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), "live", "smoketest", "view_orcs.json");
            JObject f0 = File.Exists(viewFile) ? (JObject.Parse(File.ReadAllText(viewFile))["fights"] as JArray)?.OfType<JObject>().FirstOrDefault() : null;
            Check(fight != null && fight.Winners != null && fight.Winners.Contains("p_dg") && fight.WinnerShare > 0.9 && fight.WinnerShare <= 1 && !double.IsNaN(fight.DecidedAt)
                  && f0 != null && f0["winners"] is JArray wj && wj.Any(x => (string)x == "p_dg") && f0["ends_at"] != null && f0["winner_share"] != null,
                  "KNOWN-FAULTS 46: each battle the realm sees carries who wins it by its clock, when, and what share of the winners' men is left, in the view file the battle questions read ("
                  + (fight == null ? "none" : string.Join(",", fight.Winners ?? new List<string>()) + " keep " + Math.Round(fight.WinnerShare * 100) + "%, ends in " + Math.Round(fight.DecidedAt - 4500, 1) + " h") + ")");
            Forecast.ResetMarks();
        }
    }
}
