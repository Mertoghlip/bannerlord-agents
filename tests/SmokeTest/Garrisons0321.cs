using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Garrisons;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.32.1 (Dec 18, docs/GARRISONS.md "Dismissing"): a garrison plan's dismiss rule, a rule in the tool language worked out for each kind of troop.
        /// Its checker, the misfit test along the upgrade lines, how many men each value of a rule dismisses, the floor (lowest tiers first), and the setting in a plan.
        /// </summary>
        private static void Garrisons0321Tests()
        {
            // ---- the checker ----
            Check(DismissRule.Check("misfit", out Expr r1) == null && r1 != null && DismissRule.Check("misfit and not besieged and tier < max(4, 2)", out _) == null
                  && DismissRule.Check("pick(misfit, men, men - list_men)", out _) == null,
                  "a dismiss rule in the tool language passes the checker with its own names and functions");
            string e1 = DismissRule.Check("misfit and strength > 3", out Expr r2), e2 = DismissRule.Check("distance(me, at) < 4", out _), e3 = DismissRule.Check("min(tier)", out _),
                   e4 = DismissRule.Check("", out _), e5 = DismissRule.Check("misfit and", out _);
            Check(r2 == null && e1 != null && e1.Contains("'strength'") && e2 != null && e2.Contains("'distance'") && e2.Contains("'me'") && e3 != null && e3.Contains("min takes 2")
                  && e4 != null && e5 != null,
                  "the checker refuses names and functions a dismiss rule does not know, a wrong number of values, an empty rule and one that does not parse (" + e1 + " | " + e2 + " | " + e3 + ")");

            // ---- the misfit test along the upgrade lines ----
            var tree = new Dictionary<string, string[]>
            {
                ["recruit"] = new[] { "spear", "bow" }, ["spear"] = new[] { "guard" }, ["guard"] = new string[0], ["bow"] = new[] { "archer" }, ["archer"] = new string[0],
                ["orc"] = new[] { "uruk" }, ["uruk"] = new string[0], ["loop_a"] = new[] { "loop_b" }, ["loop_b"] = new[] { "loop_a" },
            };
            IEnumerable<string> Up(string id) => tree.TryGetValue(id, out string[] u) ? u : null;
            var list = new HashSet<string> { "guard" };
            Check(DismissRule.Reaches("recruit", list, Up) && DismissRule.Reaches("spear", list, Up) && DismissRule.Reaches("guard", list, Up)
                  && !DismissRule.Reaches("bow", list, Up) && !DismissRule.Reaches("archer", list, Up) && !DismissRule.Reaches("orc", list, Up)
                  && !DismissRule.Reaches("loop_a", list, Up) && !DismissRule.Reaches("unknown", list, Up) && !DismissRule.Reaches("recruit", new HashSet<string>(), Up),
                  "a troop fits the list when it is on it or any of its upgrade lines leads to it; a line that never does, a looping line and an empty list do not");

            // ---- how many each value dismisses, and the floor ----
            TroopFacts T(string id, int tier, int men, bool? toList, int wounded = 0, int listMen = 0)
                => new TroopFacts { Id = id, Tier = tier, Men = men, Wounded = wounded, ToList = toList, OnList = listMen > 0, ListMen = listMen };
            var troops = new List<TroopFacts>
            {
                T("recruit", 1, 100, true), T("bow", 2, 40, false, 10), T("archer", 4, 30, false), T("guard", 5, 60, true, 0, 50), T("orc", 3, 20, false),
            };
            var hold = new HoldFacts { Garrison = 250, Target = 300 };
            List<KeyValuePair<string, int>> D(string rule, double floor, IList<TroopFacts> ts = null)
            {
                DismissRule.Check(rule, out Expr e);
                return DismissRule.Dismissals(ts ?? troops, e, hold, floor, out _);
            }
            int Men(List<KeyValuePair<string, int>> d, string id) => d.Where(kv => kv.Key == id).Sum(kv => kv.Value);
            List<KeyValuePair<string, int>> all = D("misfit", 0);
            Check(all.Sum(kv => kv.Value) == 90 && Men(all, "bow") == 40 && Men(all, "archer") == 30 && Men(all, "orc") == 20 && Men(all, "recruit") == 0 && Men(all, "guard") == 0,
                  "\"misfit\" dismisses every man of each kind that can never become a listed troop, wounded counted, and none of the lines that can");
            List<KeyValuePair<string, int>> low = D("misfit and tier < 4", 0);
            Check(low.Sum(kv => kv.Value) == 60 && Men(low, "archer") == 0, "a rule can keep some misfits (here tier 4 and up)");
            List<KeyValuePair<string, int>> floored = D("misfit", 200);
            Check(floored.Sum(kv => kv.Value) == 50 && Men(floored, "bow") == 40 && Men(floored, "orc") == 10 && Men(floored, "archer") == 0,
                  "the floor keeps the garrison at its size, the lowest tiers dismissed first");
            List<KeyValuePair<string, int>> some = D("pick(on_list, men - list_men, 0)", 0);
            Check(some.Count == 1 && Men(some, "guard") == 10, "a number dismisses that many of the kind (here the listed men above the list's number)");
            Check(D("misfit", 0, new List<TroopFacts> { T("bow", 2, 40, null) }).Count == 0 && D("2.7", 0).All(kv => kv.Value == 2) && D("0 - 5", 0).Count == 0 && D("none", 0).Count == 0,
                  "with no troop list a misfit is unknown and nobody goes; a number counts whole men; a negative number, none or false dismiss nobody");
            Check(D("besieged", 0).Count == 0 && DismissRule.Dismissals(troops, r1, new HoldFacts { Garrison = 250, Besieged = true }, 0, out _).Sum(kv => kv.Value) == 90,
                  "the holding's facts are there for the rule too");

            // ---- the setting in a plan ----
            var p = new GarrisonPlan();
            Check(p.Set(JObject.Parse("{\"dismiss\": \"misfit and not besieged\", \"dismiss_floor\": 150}")) == null && p.Rule("dismiss") == "misfit and not besieged" && p.Number("dismiss_floor") == 150
                  && p.Short().Contains("dismiss \"misfit and not besieged\"") && GarrisonPlan.FromJson(p.ToJson()).Rule("dismiss") == "misfit and not besieged",
                  "a plan keeps its dismiss rule as written, shows it in its short words and writes it down and reads it back");
            string bad = p.Set(JObject.Parse("{\"dismiss\": \"misfit and food_days < 3\"}"));
            Check(bad != null && bad.StartsWith("dismiss:") && p.Rule("dismiss") == "misfit and not besieged" && p.Set(JObject.Parse("{\"dismiss\": true}")) != null,
                  "a rule the checker refuses is not set, nor one that is not text (" + bad + ")");
            Check(new GarrisonPlan().Rule("dismiss") == null && new GarrisonPlan().Number("dismiss_floor") == 0 && PlanFields.Find("dismiss")?.Part == "dismissing"
                  && PlanFields.Find("dismiss").Meaning.Contains("misfit:") && PlanFields.Find("list_only").Meaning.Contains("on their way up"),
                  "a plan dismisses nobody until its rule is set; the setting's words name every fact it may use, and list_only's say it takes men on their way up too");
        }
    }
}
