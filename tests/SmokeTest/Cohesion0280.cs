using System;
using System.Collections.Generic;
using BannerlordAgents;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.28.0 (Nov 30, run 20261130-2001-C2: the agent's big armies broke up on cohesion every 8 to 10 days and it never saw the number fall): each of the
        /// realm's own armies shows its cohesion, what it loses a day and the days before it breaks up below 30; an enemy's army shows none; the boost order is in the
        /// order library and its name is kept from the agent's own tools.
        /// </summary>
        private static void Cohesion0280Tests()
        {
            string a = Views.CohesionText(64.4f, -8.3f), b = Views.CohesionText(25f, -5f), c = Views.CohesionText(80f, 0f), d = Views.CohesionText(33f, -9f);
            Check(a.StartsWith("cohesion 64 of 100, losing 8.3 a day, so about 4", StringComparison.Ordinal) && a.EndsWith("days before it breaks up below 30", StringComparison.Ordinal)
                  && b.Contains("below 30: it breaks up as soon as its leader is in no battle and no siege") && c.EndsWith("not falling now", StringComparison.Ordinal)
                  && d.Contains("so about 8 hours before it breaks up below 30"),
                  "0.28.0: an army's cohesion in words, with the days (or hours) before it breaks up below 30 (" + a + " | " + b + " | " + c + " | " + d + ")");

            PartyRow Lead(string id, string realm, float cohesion) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = realm, Kind = "lord", Men = 400, Strength = 800, Speed = 5, FoodDays = 10, X = 100, Y = 130,
                Doing = "Hold", Spottable = true, ArmyLeader = "p_" + id, ArmyMen = 3000, ArmyParties = 12, ArmyStrength = 6000, ArmyCohesion = cohesion, ArmyCohesionPerDay = -4.75f
            };
            PartyRow ours = Lead("co1", "player_k", 61.3f), theirs = Lead("co2", "orcs", 55f);
            theirs.X = 104;
            Snapshot s = ToolWorld(74000, ours, theirs);
            ViewParty mine = Views.Party(s, ours, null, "own", new List<SettlementRow>(), "player_k"), foe = Views.Party(s, theirs, null, "enemy", new List<SettlementRow>(), "player_k");
            string line = Views.LordLine(mine), foeLine = Views.LordLine(foe);
            Check(line.Contains("army of 3,000 men in 12 parties, strength 6,000, cohesion 61 of 100, losing 4.8 a day, so about 6.6 days before it breaks up below 30;")
                  && !foeLine.Contains("cohesion"),
                  "0.28.0: the realm's own army's line shows its cohesion, an enemy army's does not (" + line + " | " + foeLine + ")");

            string library = Library.Text();
            Check(library.Contains("- **boost** (cohesion): buys cohesion for the leader's army with his clan's influence") && library.Contains("so does one whose cohesion falls below 30")
                  && ToolDef.Reserved.Contains("boost"),
                  "0.28.0: boost is in the order library, the break-up line says below 30, and no tool of the agent's own may be named boost");
        }
    }
}
