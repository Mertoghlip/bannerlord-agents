using System;
using System.Collections.Generic;
using BannerlordAgents;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.27.0 (Nov 30, run 20261129-1125-C2's lost siege host at Caras Laerolin): a siege order's relief warning always wakes a self-waking agent; a battle's
        /// measured hours are no longer wiped by an older hour asked (the report's, behind the live map's); a battle that may have been a storm is never measured from its
        /// start by the rules of a battle outside the walls. The relief two ways (GameBattle's Massing) and a storm's measure holding only while it is one are checked in
        /// the war room's self-test, which runs GameBattle on Caras Laerolin's numbers.
        /// </summary>
        private static void Forecast0270Tests()
        {
            // ---------- the relief warning wakes ----------
            var relief = new Trigger { Hours = 1000, Kind = "tool", Text = "A relief is coming to Fornost: 28 enemy lords and armies within 15 of it or heading for it, strength 16,341 together, against your side's 4,029 at the siege.", Party = "p_x" };
            WakeRules.Sort(relief);
            WakeRules.SortSelf(relief, new HashSet<string>(), "orcs");
            var lifted = new Trigger { Hours = 1000, Kind = "tool", Text = "Bolg lifts the siege of Fornost by your bar: the relief that could reach the camp is 140% of your side's 4,029.", Party = "p_x" };
            WakeRules.Sort(lifted);
            WakeRules.SortSelf(lifted, new HashSet<string>(), "orcs");
            var routine = new Trigger { Hours = 1000, Kind = "tool", Text = "Bolg is sheltering in Fornost from a stronger enemy.", Party = "p_x" };
            WakeRules.Sort(routine);
            WakeRules.SortSelf(routine, new HashSet<string>(), "orcs");
            Check(relief.Lane == WakeRules.Now && relief.Rule == "siege_relief" && lifted.Lane == WakeRules.Now && routine.Lane == WakeRules.Digest,
                  "0.27.0: a siege order's relief warning and its lifting of the siege wake a self-waking agent at once; other order news still rides the next wake ("
                  + relief.Lane + ", " + lifted.Lane + ", " + routine.Lane + ")");

            // ---------- a battle's measured hours: an older hour asked does not wipe them ----------
            Forecast.ResetMarks();
            BattleRow Storm(double hours)
            {
                int k = (int)Math.Round(hours - 1003);
                return new BattleRow
                {
                    Key = "storm_test", Kind = "siege", Settlement = "town_t", Town = true, StartHours = 1000, SettlementAdvantage = 4.96f,
                    Attackers = new BattleSideRow { Leader = "lord_a", Faction = "orcs", Healthy = 5000 - 15 * k, StartHealthy = 5000, Casualties = 45 + 15 * k, Power = 2.3f, Advantage = 0.95f, Morale = 99 },
                    Defenders = new BattleSideRow { Leader = "town_t", Faction = "men", SettlementLed = true, Healthy = 1000 - 6 * k, StartHealthy = 1000, Casualties = 18 + 6 * k, Power = 2.4f, Advantage = 1f, Morale = 100 }
                };
            }
            for (int hh = 1003; hh <= 1006; hh++) Forecast.Measured(Storm(hh), hh, true);
            Forecast.BattleClock older = Forecast.Measured(Storm(1004), 1004.2, true);   // the report's hour, behind the live map's
            Forecast.BattleClock next = Forecast.Measured(Storm(1007), 1007, true);
            Check(older != null && older.Measured && next != null && next.Measured && Math.Abs(next.MeasuredHours - 4) < 0.01,
                  "0.27.0: a battle's kept hours stay when an older hour is asked (the report behind the live map), so the next hour is measured over its last 4 hours, not anew ("
                  + (next == null ? "none" : next.MeasuredHours.ToString("0.##")) + " hours)");
            Check(next != null && next.Horizon == BannerlordAgents.Common.GameBattle.StormHorizon,
                  "0.27.0: a storm under way is run ahead up to 30 days (" + (next == null ? "none" : next.Horizon.ToString("0")) + " hours)");

            // ---------- no measure from the start for a battle outside the walls ----------
            Forecast.ResetMarks();
            BattleRow outside = Storm(1003);
            outside.Kind = "siege_outside";
            outside.Key = "outside_test";
            Check(Forecast.Measured(outside, 1003, true) == null,
                  "0.27.0: a battle outside the walls, which may have been a storm until a relief came, is not measured from its start by its present rules (the rules until two hours of it are kept)");
            Forecast.ResetMarks();
        }
    }
}
