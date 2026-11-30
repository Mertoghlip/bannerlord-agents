using System;
using System.Collections.Generic;
using BannerlordAgents;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.27.9 (Nov 30, run 20261130-0840-C2: the battle outside Glad Thaw was run again blow by blow every time an order weighed the strength near a lord,
        /// thousands of times an hour): a battle's clock alone, and its hours left with the joiners in view, are worked out once for an hour's view, whoever asks;
        /// a new hour's view works them out afresh.
        /// </summary>
        private static void Speed0279Tests()
        {
            PartyRow Lord(string id, string realm, int men, float x, float y) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = realm, Kind = "lord", Men = men, Strength = men * 2, Speed = 5, FoodDays = 10, X = x, Y = y,
                Doing = "Hold", Spottable = true, InBattle = true
            };
            var ours = Lord("sp1", "orcs", 300, 100, 130);
            var theirs = Lord("sp2", "player_k", 700, 101, 130);
            Snapshot S(double h)
            {
                Snapshot s = ToolWorld(h, ours, theirs);
                s.Battles.Add(new BattleRow
                {
                    Key = "p_sp2@" + (h - 1).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), Kind = "field", X = 100, Y = 130, StartHours = h - 1,
                    Attackers = new BattleSideRow { Leader = "p_sp2", Faction = "player_k", Healthy = 700, StartHealthy = 700, Power = 1f, Advantage = 1f, Morale = 60f, Parties = { "p_sp2" } },
                    Defenders = new BattleSideRow { Leader = "p_sp1", Faction = "orcs", Healthy = 300, StartHealthy = 300, Power = 1f, Advantage = 1f, Morale = 60f, Parties = { "p_sp1" } }
                });
                return s;
            }
            Snapshot s1 = S(73000);
            var w1 = new World(s1, "orcs", s1.WatchedSees, new Dictionary<string, ViewParty>());
            BattleRow b1 = s1.Battles[0];
            long r0 = Runner.ClockRuns;
            double a = Runner.HoursLeftAlone(b1, w1);
            long r1 = Runner.ClockRuns;
            double a2 = Runner.HoursLeftAlone(b1, w1);
            w1.SeenOf(ours);
            w1.SeenOf(theirs);
            long r2 = Runner.ClockRuns;
            double l = Runner.HoursLeft(b1, w1), l2 = Runner.HoursLeft(b1, w1);
            long r3 = Runner.ClockRuns;
            Snapshot s2 = S(73001);
            var w2 = new World(s2, "orcs", s2.WatchedSees, new Dictionary<string, ViewParty>());
            Runner.HoursLeftAlone(s2.Battles[0], w2);
            long r4 = Runner.ClockRuns;
            Check(r1 - r0 == 1 && r2 == r1 && a == a2 && a > 0 && l == l2 && r3 - r2 <= 1 && r4 - r3 == 1,
                  "0.27.9: a battle's clock is run once for an hour's view however often orders ask (the march clock's SeenOf, battle_hours_left), and afresh for the next hour's ("
                  + (r1 - r0) + ", " + (r2 - r1) + ", " + (r3 - r2) + ", " + (r4 - r3) + "; " + Math.Round(a, 1) + " h)");
        }
    }
}
