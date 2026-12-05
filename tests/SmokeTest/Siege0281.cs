using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.28.1 (Dec 5, run 20261130-0840-C2, day 200 at Caras Laerolin): a relief coming on from behind a camp of ours is timed to the camp, not to the walls.
        /// Sechen's 26 lords were 3 hours from the camp, which stood 5.6 out from the gate across their way, and 9.5 hours from the gate, so the lift bar (1 at 8 hours)
        /// never counted them and the battle began the hour before it would have; all 7 lords of the siege were taken.
        /// </summary>
        private static void Siege0281Tests()
        {
            Runner.Reset();
            string Notices() { Files.FlushAll(); return ReadIf(Path.Combine(Brain.Dir, "notices.jsonl")); }
            // Fornost (castle_men) stands at 170,100; the camp's lord 5.5 out on the south side; the relief 29.5 behind him on the same line, heading for Fornost
            var camp = new PartyRow
            {
                Id = "p_c81", Leader = "lord_c81", Name = "Grishnákh", Faction = "orcs", Kind = "lord", Men = 1500, SizeLimit = 2000, Strength = 3000, Speed = 5,
                FoodDays = 20, FoodItems = 200, FoodEats = 10, X = 170, Y = 105.5f, Doing = "Hold", Spottable = true, Gold = 3000
            };
            var relief = new PartyRow
            {
                Id = "p_r81", Leader = "lord_r81", Name = "Sechen", Faction = "player_k", Kind = "lord", Men = 4500, Strength = 9000, Speed = 2, X = 170, Y = 135,
                Doing = "GoToSettlement", TargetSettlement = "castle_men", Spottable = true
            };
            double h0 = 96000;
            Snapshot World(double hh) => ToolWorld(hh, camp, relief);

            // the same relief, timed with the lord not yet camped (to the walls) and camped (to the camp)
            camp.Besieging = null;
            Diag.Hours = h0;
            double toWalls = Runner.WorldFor(World(h0)).ReliefComing("castle_men", 15).Select(c => c.Eta).DefaultIfEmpty(double.NaN).First();
            camp.Besieging = "castle_men";
            camp.Doing = "BesiegeSettlement";
            BannerlordAgents.Tools.World w = Runner.WorldFor(World(h0));
            double toCamp = w.ReliefComing("castle_men", 15).Select(c => c.Eta).DefaultIfEmpty(double.NaN).First();
            Check(toCamp > 0 && toWalls > toCamp + 2 && w.ReliefWithin("castle_men", toCamp + 0.01, 15) >= 9000 && w.ReliefWithin("castle_men", toCamp - 0.5, 15) == 0,
                  "0.28.1: a relief coming on from behind the camp is counted by its march to the camp, not to the walls (" + ToolDef.Num(Math.Round(toCamp, 1)) + " hours to the camp, "
                  + ToolDef.Num(Math.Round(toWalls, 1)) + " to the walls)");

            // the siege's lift bar, set between the two, lifts the camp: by the walls it never would have until the relief was on it
            double bar = Math.Round((toCamp + toWalls) / 2, 1);
            var o = new ToolOrder { Tool = "besiege", Lord = camp.Leader, LordName = camp.Name, Party = camp.Id, At = "castle_men", Realm = "orcs" };
            foreach (var kv in new Dictionary<string, double> { ["withdraw_on_relief"] = 1, ["relief_hours"] = bar, ["wait_hours"] = 0, ["storm"] = 2, ["storm_guard"] = 0 }) o.Settings[kv.Key] = kv.Value;
            Brain.OnHour(World(h0));
            Runner.Start(9811, o);
            for (int k = 1; k <= 3; k++) { Diag.Hours = h0 + k; Brain.OnHour(World(h0 + k)); }
            Check(Notices().Contains("Grishnákh lifts the siege of Fornost"),
                  "0.28.1: so the lift bar (1 at " + ToolDef.Num(bar) + " hours) lifts the siege before the relief is on the camp ("
                  + (Runner.All().FirstOrDefault(x => x.Id == 9811)?.State ?? "no order") + ")");
            Runner.Ended(9811, "test over");
            Runner.Reset();
        }
    }
}
