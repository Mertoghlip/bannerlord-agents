using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents.Garrisons;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.32.0 (Dec 18, docs/GARRISONS.md): the lieutenant's garrison plans. The plan's settings and their checks, templates and each holding's own plan
        /// laid over them, the size target from a food surplus and a money floor, the troop picker the transfers, guard parties and the lords' draw use, the
        /// draw count, which holding a garrison sends to first, the plans written down and read back, and the lieutenant's instructions naming every setting.
        /// </summary>
        private static void Garrisons0320Tests()
        {
            // ---- the settings ----
            Check(PlanFields.All.Count > 40 && PlanFields.All.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == PlanFields.All.Count
                  && PlanFields.All.All(f => !string.IsNullOrWhiteSpace(f.Meaning) && PlanFields.Parts.Contains(f.Part)),
                  "every garrison setting has a name of its own, a part and its meaning in words (" + PlanFields.All.Count + " settings)");
            string help = PlanFields.Help();
            Check(PlanFields.All.All(f => help.Contains("- " + f.Name + " (")), "the settings' help lists every one");

            var p = new GarrisonPlan();
            string ok = p.Set(JObject.Parse("{\"size\": 300, \"recruit\": \"on\", \"guards_return\": \"35%\", \"draw_pick\": \"BEST\", \"troops\": {\"[tk_a]\": 40, \"tk_b\": 20.4}, \"send_to\": \"town_a, castle_b\"}"));
            Check(ok == null && p.Number("size") == 300 && p.Switch("recruit") == true && Math.Abs((p.Number("guards_return") ?? 0) - 0.35) < 1e-9 && p.Word("draw_pick") == "best"
                  && p.Troops("troops")["tk_a"] == 40 && p.Troops("troops")["tk_b"] == 20 && p.Holdings("send_to").SequenceEqual(new[] { "town_a", "castle_b" }),
                  "a plan's settings are read by their kind: numbers, switches written as on, shares as 35%, words in any case, troop lists and holding lists (" + ok + ")");
            string bad = p.Set(JObject.Parse("{\"size\": 200, \"sizee\": 3, \"recruit\": 7, \"draw_pick\": \"random\", \"guards_return\": 2}"));
            Check(bad != null && bad.Contains("'sizee' is not a garrison setting") && bad.Contains("recruit:") && bad.Contains("draw_pick:") && bad.Contains("guards_return:") && p.Number("size") == 300,
                  "a wrong setting refuses the whole change, saying each wrong one, and nothing is set (" + bad + ")");
            Check(p.Set(JObject.Parse("{\"size\": null}")) == null && !p.Has("size") && p.Clear(new[] { "recruit" }) == null && !p.Has("recruit") && p.Clear(new[] { "nope" }) != null,
                  "a setting set to null, or cleared by name, is gone; clearing an unknown name is refused");
            Check(p.Number("draw_floor") == 0 && p.Word("send_pick") == "mix" && p.Switch("lords_leave") == true && p.Number("top_tier") == null,
                  "a setting left out reads as its default, and one with no default as nothing (the holding's own setting then stays)");

            // ---- templates and holdings' own plans ----
            var book = new GarrisonBook();
            book.Templates["front"] = GarrisonPlan.FromJson(JObject.Parse("{\"role\": \"hub\", \"food_surplus\": 5, \"recruit\": true, \"draw\": true, \"draw_floor\": 150}"));
            book.Templates["heart"] = GarrisonPlan.FromJson(JObject.Parse("{\"role\": \"feeder\", \"size\": 200, \"send_to\": [\"town_front\"]}"));
            book.ForVassals = "front";
            book.Holdings["castle_x"] = new HoldingPlan { Own = GarrisonPlan.FromJson(JObject.Parse("{\"draw_floor\": 300}")) };
            book.Holdings["castle_y"] = new HoldingPlan { Use = "heart" };
            book.Holdings["castle_z"] = new HoldingPlan { Off = true };
            book.Holdings["castle_n"] = new HoldingPlan { Use = "none", Own = GarrisonPlan.FromJson(JObject.Parse("{\"size\": 90}")) };
            GarrisonPlan x = book.Effective("castle_x", false, out string sx);
            GarrisonPlan y = book.Effective("castle_y", false, out _);
            GarrisonPlan v = book.Effective("castle_v", false, out _);
            GarrisonPlan c = book.Effective("castle_c", true, out _);
            GarrisonPlan z = book.Effective("castle_z", false, out string sz);
            GarrisonPlan n0 = book.Effective("castle_n", false, out _);
            Check(x != null && x.Number("draw_floor") == 300 && x.Switch("recruit") == true && sx.Contains("template 'front'") && sx.Contains("its own settings")
                  && y.Word("role") == "feeder" && !y.Has("draw") && v.Number("food_surplus") == 5 && c == null && z == null && sz == "switched off here"
                  && n0.Number("size") == 90 && !n0.Has("recruit") && book.SourceOf("castle_x", false, "draw_floor") == "own" && book.SourceOf("castle_x", false, "recruit") == "template",
                  "a holding's own settings lie over its template; a vassal's holding takes the vassals' default, the ruler's clan's none until set; off and \"none\" are kept");
            GarrisonBook back = GarrisonBook.FromJson(JObject.Parse(book.ToJson().ToString()));
            Check(back.ToJson().ToString() == book.ToJson().ToString() && back.ForVassals == "front" && back.Holdings["castle_z"].Off && back.Holdings["castle_n"].Use == "none",
                  "the plans written down beside a save read back the same");
            Check(book.TakersOf("front", new[] { new KeyValuePair<string, bool>("castle_x", false), new KeyValuePair<string, bool>("castle_y", false), new KeyValuePair<string, bool>("castle_z", false), new KeyValuePair<string, bool>("castle_c", true) })
                      .SequenceEqual(new[] { "castle_x" }),
                  "a template's takers: holdings that take it by default or by name, not those with another, off, or of the ruler's clan with no default");

            // ---- the size target ----
            Check(GarrisonMath.FoodCap(66, 5, 20) == 1220 && GarrisonMath.FoodCap(3, 5, 20) == 0 && GarrisonMath.MoneyCap(680, 25, 100, 0.87) == 637 && GarrisonMath.MoneyCap(680, 25, 100, 0) == null,
                  "the food cap: every 20 men eat 1 food a day, so +66 before the garrison with +5 kept allows 1,220; the money cap: (680 - 25 - 100) / 0.87 a man allows 637");
            var nums = new HoldingNumbers { FoodBefore = 30, MenPerFood = 20, Income = 500, OtherCosts = 0, WagePerMan = 1, Garrison = 300 };
            int? t1 = GarrisonMath.Target(GarrisonPlan.FromJson(JObject.Parse("{\"food_surplus\": 5, \"money_floor\": 100}")), nums, out string w1);
            int? t2 = GarrisonMath.Target(GarrisonPlan.FromJson(JObject.Parse("{\"size\": 900, \"food_surplus\": 5}")), nums, out _);
            int? t3 = GarrisonMath.Target(GarrisonPlan.FromJson(JObject.Parse("{\"food_surplus\": 5, \"max_size\": 450}")), nums, out _);
            int? t4 = GarrisonMath.Target(GarrisonPlan.FromJson(JObject.Parse("{\"food_surplus\": 29, \"min_size\": 120}")), nums, out _);
            int? t5 = GarrisonMath.Target(GarrisonPlan.FromJson(JObject.Parse("{\"recruit\": true}")), nums, out _);
            Check(t1 == 400 && w1.Contains("food +5 a day allows 500") && w1.Contains("money +100 a day allows 400") && t2 == 900 && t3 == 450 && t4 == 120 && t5 == null,
                  "the size target: the lower of the food and money caps, a fixed size wins, max and min bound it, and a plan with neither sets none (" + w1 + ")");

            // ---- picking troops ----
            var troops = new List<TroopCount>
            {
                new TroopCount { Id = "levy", Tier = 1, Number = 100, Healthy = 90 },
                new TroopCount { Id = "spear", Tier = 3, Number = 60, Healthy = 60, OnList = true },
                new TroopCount { Id = "bow", Tier = 3, Number = 30, Healthy = 30, Ranged = true },
                new TroopCount { Id = "knight", Tier = 5, Number = 20, Healthy = 10, Mounted = true },
            };
            int Sum(List<KeyValuePair<string, int>> l) => l.Sum(kv => kv.Value);
            int Of(List<KeyValuePair<string, int>> l, string id) => l.Where(kv => kv.Key == id).Sum(kv => kv.Value);
            List<KeyValuePair<string, int>> mix = GarrisonMath.Pick(troops, 95, "mix");
            List<KeyValuePair<string, int>> best = GarrisonMath.Pick(troops, 40, "best");
            List<KeyValuePair<string, int>> list = GarrisonMath.Pick(troops, 70, "list");
            List<KeyValuePair<string, int>> cav = GarrisonMath.Pick(troops, 15, "cavalry");
            List<KeyValuePair<string, int>> all = GarrisonMath.Pick(troops, 999, "mix");
            Check(Sum(mix) == 95 && Of(mix, "levy") == 45 && Of(mix, "spear") == 30 && Of(mix, "bow") == 15 && Of(mix, "knight") == 5,
                  "mix takes each kind in proportion to its fit men (95 of 190: 45 levies, 30 spears, 15 bows, 5 knights)");
            Check(Of(best, "knight") == 10 && Sum(best) == 40 && Of(best, "levy") == 0 && Of(list, "spear") == 60 && Sum(list) == 70 && Of(cav, "knight") == 10 && Sum(cav) == 15 && Sum(all) == 190
                  && GarrisonMath.Pick(troops, 95, "mix").SequenceEqual(mix),
                  "best takes the highest tiers first, list the troop list's first, cavalry the mounted first, then each tops up by mix; never more than the fit men; the same every time");

            // ---- the lords' draw and the sends ----
            Check(GarrisonMath.DrawCount(200, 400, 380, 150, 0, 0) == 200 && GarrisonMath.DrawCount(200, 400, 380, 300, 0, 0) == 100 && GarrisonMath.DrawCount(200, 400, 80, 0, 0, 0) == 80
                  && GarrisonMath.DrawCount(200, 400, 380, 0, 60, 0) == 60 && GarrisonMath.DrawCount(200, 400, 380, 0, 60, 45) == 15 && GarrisonMath.DrawCount(200, 120, 120, 150, 0, 0) == 0,
                  "a lord takes what his party has room for, never the garrison below its floor, only fit men, and no more than draw_max in a day");
            Check(GarrisonMath.SendTarget(new[] { new KeyValuePair<string, int>("a", 40), new KeyValuePair<string, int>("b", 90), new KeyValuePair<string, int>("c", -10) }) == "b"
                  && GarrisonMath.SendTarget(new[] { new KeyValuePair<string, int>("a", 0) }) == null,
                  "a garrison sends to the holding furthest below its own target first, and to none that is not short");

            // ---- the lieutenant's instructions ----
            string root = FindRepo();
            string lt = root != null ? File.ReadAllText(Path.Combine(root, "agent", "lieutenant-system.template.md")) : "";
            List<string> missing = PlanFields.All.Where(f => !lt.Contains("`" + f.Name + "`")).Select(f => f.Name).ToList();
            List<string> verbs = GarrisonOrders.Verbs.Where(vb => !lt.Contains("\"" + vb + "\"")).ToList();
            Check(root != null && missing.Count == 0 && verbs.Count == 0, "the lieutenant's instructions name every garrison setting and every garrison order (missing: " + string.Join(", ", missing.Concat(verbs)) + ")");
        }
    }
}
