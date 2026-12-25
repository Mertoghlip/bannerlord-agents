using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents.Garrisons;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 23 (docs/GARRISONS.md): two things my lieutenant was not told. A setting cleared at a holding goes back to its template's, the dismiss rule too: on Dec 22 it cleared
        /// Dannenglor's to stop the clean-out, and the template's went on. And a size target of 0 takes in no recruits: eight holdings had one for days and nobody said so.
        /// </summary>
        private static void GarrisonsClearZeroTests()
        {
            GarrisonsClearTests();
            GarrisonPlan Floor(string json) { var p = new GarrisonPlan(); p.Set(JObject.Parse(json)); return p; }
            Check(GarrisonMath.LordsMayTake(Floor("{\"draw_floor\": 250}"), 300) == 50 && GarrisonMath.LordsMayTake(Floor("{\"draw_floor\": 250}"), 250) == 0 && GarrisonMath.LordsMayTake(Floor("{\"draw_floor\": 250}"), 90) == 0
                  && GarrisonMath.LordsMayTake(Floor("{\"draw\": false}"), 300) == 0 && GarrisonMath.LordsMayTake(Floor("{\"draw\": true}"), 300) == 300 && GarrisonMath.LordsMayTake(Floor("{\"max_size\": 100}"), 300) == 300,
                  "a garrison plan's number for lords who take men: what is above it, none where no lord may take any, all where it names none");
            GarrisonsWaitTests();
            GarrisonsZeroTests();
        }

        private static GarrisonBook ClearBook()
        {
            var book = new GarrisonBook { ForClan = "telcontar_top", ForVassals = "vassal_top" };
            book.Templates["telcontar_top"] = GarrisonPlan.FromJson(JObject.Parse("{\"role\": \"hub\", \"max_size\": 200, \"dismiss\": \"misfit and not besieged\", \"dismiss_floor\": 0}"));
            book.Templates["vassal_top"] = GarrisonPlan.FromJson(JObject.Parse("{\"role\": \"hub\", \"min_size\": 250}"));
            return book;
        }

        private static void GarrisonsClearTests()
        {
            // the words the lieutenant reads: what clearing does, and how to stop a template's rule at one holding
            GarrisonBook book = ClearBook();
            var h = new HoldingPlan();
            h.Own.Clear(new[] { "dismiss" });
            book.Holdings["castle_DG4"] = h;
            string words = PlanFields.Find("dismiss").Meaning;
            Check(book.Effective("castle_DG4", true, out _).Rule("dismiss") == "misfit and not besieged" && !words.Contains("or null: nothing is dismissed") && words.Contains("the template's rule applies")
                  && words.Contains("\"false\" dismisses nobody there"),
                  "a holding's dismiss rule cleared leaves the template's in force, and the setting's words say so and how to stop it");

            // "dismiss": false, as the words offer it, is taken; true (every man) must still be written out as a rule
            var p = new GarrisonPlan();
            string no = p.Set(JObject.Parse("{\"dismiss\": false}"));
            Check(no == null && p.Rule("dismiss") == "false" && p.Set(JObject.Parse("{\"dismiss\": true}")) != null && p.Rule("dismiss") == "false",
                  "dismiss set to a plain false stops the dismissing; a plain true is still refused (" + no + ")");
            book.Holdings["castle_DG4"] = new HoldingPlan { Own = p };
            DismissRule.Check(book.Effective("castle_DG4", true, out _).Rule("dismiss") ?? "misfit", out Expr rule);
            var men = new List<TroopFacts> { new TroopFacts { Id = "orc", Tier = 3, Men = 316, ToList = false } };
            Check(DismissRule.Dismissals(men, rule, new HoldFacts { Garrison = 320 }, 0, out _).Count == 0, "with it a captured garrison of 316 misfits keeps every man under the clan's template");

            // what an order that clears is answered: the template's values, by name, and how to stop its rule
            book.Holdings["castle_DG4"] = h;
            string told = book.AfterClearing("castle_DG4", true, new[] { "dismiss", "max_size", "draw_floor" }, null, out bool dismisses);
            Check(dismisses && told.Contains("template 'telcontar_top' decides again: dismiss \"misfit and not besieged\", max_size 200.") && told.Contains("not at once") && told.Contains("set dismiss to \"false\"") && !told.Contains("draw_floor"),
                  "clearing at a holding is answered with what the template sets there again, and how to dismiss nobody (" + told + ")");
            // a holding of a vassal (no rule in its template), one with its own rule still set, one switched off, and a template whose rule dismisses nobody
            string vassal = book.AfterClearing("castle_v", false, new[] { "dismiss" }, null, out bool d1);
            book.Holdings["castle_own"] = new HoldingPlan { Own = GarrisonPlan.FromJson(JObject.Parse("{\"dismiss\": \"false\"}")) };
            string own = book.AfterClearing("castle_own", true, new[] { "dismiss" }, null, out bool d2);
            book.Holdings["castle_off"] = new HoldingPlan { Off = true };
            string off = book.AfterClearing("castle_off", true, new[] { "dismiss" }, null, out bool d3);
            book.Templates["quiet"] = GarrisonPlan.FromJson(JObject.Parse("{\"dismiss\": \"none\"}"));
            book.Holdings["castle_q"] = new HoldingPlan { Use = "quiet" };
            string quiet = book.AfterClearing("castle_q", true, new[] { "dismiss" }, null, out bool d4);
            Check(vassal == null && !d1 && own == null && !d2 && off == null && !d3 && quiet != null && !d4 && !quiet.Contains("dismisses men"),
                  "nothing is said where the template sets nothing, the holding still has its own, or its plan is off; a template's rule of none is no warning");
            Check(GarrisonOrders.Cleared(JObject.Parse("{\"do\": \"garrison_plan\", \"at\": \"castle_DG4\", \"clear\": [\"dismiss\"], \"set\": {\"role\": \"hub\", \"max_size\": null}}")).SequenceEqual(new[] { "dismiss", "max_size" })
                  && GarrisonOrders.Cleared(JObject.Parse("{\"at\": \"castle_DG4\", \"dismiss\": null, \"use\": null}")).SequenceEqual(new[] { "dismiss" })
                  && GarrisonOrders.Cleared(JObject.Parse("{\"at\": \"castle_DG4\", \"dismiss\": \"misfit\"}")).Count == 0,
                  "an order clears the settings it names in clear and those it sets to null, in set or at its top level");
            Check(DismissRule.Nobody("false") && DismissRule.Nobody(" None ") && DismissRule.Nobody("0") && DismissRule.Nobody(null) && !DismissRule.Nobody("misfit") && !DismissRule.Nobody("not besieged"), "the rules that dismiss nobody are known");

            string root = FindRepo();
            string lt = root != null ? File.ReadAllText(Path.Combine(root, "agent", "lieutenant-system.template.md")) : "";
            Check(lt.Contains(words) && lt.Contains("goes back to the template's value"), "the lieutenant's instructions say the same of clearing, for dismiss and for every setting");
        }

        /// <summary>
        /// "Not at once" holds until the next day's keeping, whatever is ordered meanwhile (the first repair): the keeper dismisses by the plan in force, so the plan in force holds no
        /// dismiss rule there until then. Until this, a second order of the same answer or day dismissed the men the first had promised to leave.
        /// </summary>
        private static void GarrisonsWaitTests()
        {
            GarrisonBook book = ClearBook();
            book.Holdings["castle_DG4"] = new HoldingPlan { Own = GarrisonPlan.FromJson(JObject.Parse("{\"dismiss\": \"false\"}")) };
            string Now(GarrisonBook b, string id = "castle_DG4") => b.Effective(id, true, out _).Rule("dismiss");
            // as the orders do it: the holding's plan changed, then kept
            HoldingPlan Changed(Action<GarrisonPlan> change) { HoldingPlan had = book.Holdings.TryGetValue("castle_DG4", out HoldingPlan x) ? x : new HoldingPlan(); var n = new HoldingPlan { Use = had.Use, Own = had.Own.Clone() }; change(n.Own); return n; }
            string said = book.PutPlan("castle_DG4", true, Changed(p => p.Clear(new[] { "dismiss" })), new[] { "dismiss" }, null);
            Check(said != null && said.Contains("not at once") && book.WaitingRule("castle_DG4", true) == "misfit and not besieged", "the order that clears it says so (" + said + ")");
            Check(Now(book) == null && Now(book, "castle_other") == "misfit and not besieged", "a dismiss rule cleared at a holding: the template's does not work there yet, and goes on elsewhere (" + Now(book) + ")");
            // the orders that keep the plans again the same day
            book.PutPlan("castle_DG4", true, Changed(p => p.Set(JObject.Parse("{\"max_size\": 300}"))), new string[0], null);
            string own = Now(book);
            book.Templates["telcontar_top"].Set(JObject.Parse("{\"max_size\": 250, \"dismiss\": \"misfit\"}"));
            string template = Now(book);
            book.Templates["other"] = GarrisonPlan.FromJson(JObject.Parse("{\"dismiss\": \"misfit\"}"));
            book.ForClan = "other";
            string defaults = Now(book);
            Check(own == null && template == null && defaults == null, "nor after another order there, a change to its template or new defaults (" + own + " | " + template + " | " + defaults + ")");
            GarrisonBook loaded = GarrisonBook.FromJson(JObject.Parse(book.ToJson().ToString()));
            Check(Now(loaded) == null, "nor after a save and a load");
            // the next day's keeping, and the ways out before it
            loaded.NewDay();
            Check(Now(loaded) == "misfit" && loaded.WaitingRule("castle_DG4", true) == null && GarrisonBook.FromJson(JObject.Parse(loaded.ToJson().ToString())).WaitingRule("castle_DG4", true) == null,
                  "from the next day's keeping on the template's rule works there again, as said");
            book.PutPlan("castle_DG4", true, Changed(p => p.Set(JObject.Parse("{\"dismiss\": \"misfit and tier < 3\"}"))), new string[0], null);
            string ruled = Now(book);
            string again = book.DropPlan("castle_DG4", true, null);
            Check(ruled == "misfit and tier < 3" && again != null && Now(book) == null && book.WaitingRule("castle_DG4", true) == "misfit",
                  "a rule given at the holding works at once and ends the wait; its plan dropped, rule and all, the template's waits again (" + ruled + " | " + again + ")");
            book.PutPlan("castle_DG4", true, Changed(p => p.Set(JObject.Parse("{\"dismiss\": false}"))), new string[0], null);
            book.NewDay();
            Check(Now(book) == "false", "said otherwise in time, nobody is dismissed the next day either");
            Check(book.DropPlan("castle_plain", true, null) == null && Now(book, "castle_plain") == "misfit", "a holding with no rule of its own has none to clear: its template's goes on");
        }

        private static void GarrisonsZeroTests()
        {
            // Goblin Town on Dec 23: 47.4 food a day short before its garrison eats, its market's food not counted
            var goblin = new HoldingNumbers { FoodBefore = -47.4, MenPerFood = 20, Income = 8937, OtherCosts = 708, WagePerMan = 3.09, Garrison = 263 };
            GarrisonPlan dwarf = GarrisonPlan.FromJson(JObject.Parse("{\"food_surplus\": 0, \"min_size\": 0, \"max_size\": 200, \"recruit\": true}"));
            int? t = GarrisonMath.Target(dwarf, goblin, out string why);
            Check(t == 0 && why.Contains("takes no recruits from its villages") && why.Contains("47.4"), "a size target of 0 says in plain words that it takes in no recruits, and why (" + why + ")");
            // how the target is worked out has not changed: the same numbers with the market counted, and a floor under it
            goblin.MarketFood = 116.0;
            Check(GarrisonMath.NoRecruits(dwarf, goblin) == "its own food is 47.4 a day short before its garrison eats (the 116 a day its market sells is not counted)", "the reason names the market food its plan leaves out (" + GarrisonMath.NoRecruits(dwarf, goblin) + ")");
            GarrisonPlan floored = GarrisonPlan.FromJson(JObject.Parse("{\"food_surplus\": 0, \"min_size\": 250}"));
            int? kept = GarrisonMath.Target(floored, goblin, out string wk);
            int? some = GarrisonMath.Target(dwarf, new HoldingNumbers { FoodBefore = 5, MenPerFood = 20 }, out string ws);
            Check(kept == 250 && wk == "food +0 a day allows 0; at least 250" && some == 100 && ws == "food +0 a day allows 100", "a target above 0 is worked out and worded as before (" + wk + " | " + ws + ")");
            var rich = new HoldingNumbers { FoodBefore = 3, MenPerFood = 20, Income = 600, OtherCosts = 100, WagePerMan = 2 };
            string keeps = GarrisonMath.NoRecruits(GarrisonPlan.FromJson(JObject.Parse("{\"food_surplus\": 5}")), rich), money = GarrisonMath.NoRecruits(GarrisonPlan.FromJson(JObject.Parse("{\"money_floor\": 1500}")), rich);
            Check(keeps == "its own food leaves 3 a day before its garrison eats, and its plan keeps 5" && money == "it brings its clan 500 gold a day before wages, and its plan keeps 1,500", "the other reasons: the surplus its plan keeps, and the gold (" + keeps + " | " + money + ")");
            Check(GarrisonMath.NoRecruits(GarrisonPlan.FromJson(JObject.Parse("{\"size\": 0}")), goblin) == null && GarrisonMath.NoRecruits(GarrisonPlan.FromJson(JObject.Parse("{\"food_surplus\": 0, \"max_size\": 0}")), goblin) == null
                  && GarrisonMath.NoRecruits(GarrisonPlan.FromJson(JObject.Parse("{\"food_surplus\": 0, \"recruit\": false}")), goblin) == null,
                  "a target of 0 the plan asks for (a size or max_size of 0, recruiting off) is no news");

            // told once a holding, a load included
            ZeroTarget Z(string id, string name) => new ZeroTarget { Id = id, Name = name, Why = "its own food is 47.4 a day short before its garrison eats", Settings = "food_surplus 0, food_market off, min_size 0" };
            var zeros = new ZeroTargets();
            List<ZeroTarget> first = zeros.New(new[] { Z("town_GT1", "Goblin Town"), Z("town_R1", "Rivendell") }), again = zeros.New(new[] { Z("town_GT1", "Goblin Town"), Z("town_R1", "Rivendell"), Z("town_G1", "Mount Gundabad") });
            var loaded = new ZeroTargets();
            loaded.Reset(JArray.Parse(zeros.ToJson().ToString()));
            var older = new ZeroTargets();
            older.Reset(null);   // a save from before this was kept
            Check(first.Count == 2 && again.Count == 1 && again[0].Id == "town_G1" && loaded.New(new[] { Z("town_GT1", "Goblin Town"), Z("town_X", "X") }).Single().Id == "town_X" && older.New(new[] { Z("town_GT1", "Goblin Town") }).Count == 1,
                  "each holding is told once, and which were told is kept with the save");
            string ruler = ZeroTargets.ForRuler(first), lieutenant = ZeroTargets.ForLieutenant(again);
            Check(ruler.Contains("2 holdings have a size target of 0, so they take no recruits from their villages.") && ruler.Contains("\n- Rivendell: its own food") && !ruler.Contains("town_R1") && !ruler.Contains("food_surplus")
                  && lieutenant.StartsWith("garrisons: a holding has a size target of 0") && lieutenant.Contains("Mount Gundabad [town_G1]") && lieutenant.Contains("food_market off") && !lieutenant.Contains("\n"),
                  "I read it in plain words, a line a holding; my lieutenant in one line with the ids and the settings that decide it");
        }
    }
}
