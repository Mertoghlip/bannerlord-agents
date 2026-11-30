using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Common;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.27.4 (Nov 30): the commanders' perks on each blow (Common.ForceTraits), as the game counts them (DefaultCombatSimulationModel.
        /// CalculateSimulationDamagePerkEffects): the striking party's and the struck party's, beside the morale's factor. A realm sees its own lords' perks; another
        /// realm's led party counts as its own typical lord; a garrison or a militia has none. No perks known: the old rule exactly.
        /// </summary>
        private static void Perks0274Tests()
        {
            float[] Lord(double men, float coach = 0, float encircle = 0, float storm = 0, float elite = 0, float veterans = 0.5f)
            {
                float[] f = ForceTraits.Blank(men);
                f[ForceTraits.Led] = 1; f[ForceTraits.Coach] = coach; f[ForceTraits.Encircle] = encircle; f[ForceTraits.Storm] = storm; f[ForceTraits.Elite] = elite;
                f[ForceTraits.Veterans] = veterans; f[ForceTraits.Infantry] = 0.6f; f[ForceTraits.Ground] = ForceTraits.GroundOther;
                return f;
            }
            float[] Garrison(double men) { float[] f = ForceTraits.Blank(men); f[ForceTraits.Infantry] = 0.7f; f[ForceTraits.Veterans] = 0.4f; return f; }

            // ---------- one blow's factor, pair by pair ----------
            double big = ForceTraits.Bonus(Lord(500, 0.03f, 0.05f, 0.1f), Garrison(400), true, "siege");
            double small = ForceTraits.Bonus(Lord(300, 0.03f, 0.05f, 0.1f), Garrison(400), true, "siege");
            double outside = ForceTraits.Bonus(Lord(500, 0.03f, 0.05f, 0.1f), Garrison(400), true, "siege_outside");
            double back = ForceTraits.Bonus(Garrison(400), Lord(500, elite: -0.2f, veterans: 0.5f), false, "siege");
            Check(Math.Abs(big - 0.18) < 1e-6 && Math.Abs(small - 0.13) < 1e-6 && Math.Abs(outside - 0.08) < 1e-6 && Math.Abs(back + 0.1) < 1e-6,
                  "0.27.4: a lord's perks on a garrison in a storm: Coaching, Encirclement against a smaller party, Besieged only in a storm (" + big.ToString("0.00") + ", "
                  + small.ToString("0.00") + " against a bigger one, " + outside.ToString("0.00") + " outside the walls); the garrison's blows on him take his Elite Reserves on his veterans (" + back.ToString("0.00") + ")");

            // ---------- a storm with the perks ----------
            BattleSide Host(List<float[]> forces = null) => new BattleSide { Men = 3998, Power = 2.1832f, Advantage = 1.23f, Morale = 99.4f, Forces = forces };
            BattleSide Walls(List<float[]> forces = null) => new BattleSide { Men = 780, Power = 1.9034f, Advantage = 1f, Morale = 100, Walls = true, LedByPlace = true, Forces = forces };
            var camp = Enumerable.Range(0, 8).Select(i => Lord(499.75, 0.03f, 0.05f)).ToList();
            var walls = new List<float[]> { Garrison(400), Garrison(110), Garrison(270) };
            BattleOutcome plain = GameBattle.Run("siege", true, 3.7037f, Host(), Walls());
            BattleOutcome blank = GameBattle.Run("siege", true, 3.7037f, Host(new List<float[]> { ForceTraits.Blank(3998) }), Walls(new List<float[]> { ForceTraits.Blank(780) }));
            BattleOutcome perked = GameBattle.Run("siege", true, 3.7037f, Host(camp), Walls(walls));
            double up = perked.DefenderLossPerHour / plain.DefenderLossPerHour;
            Check(blank.Hours == plain.Hours && blank.AttackersLeft == plain.AttackersLeft && blank.DefendersLeft == plain.DefendersLeft
                  && Math.Abs(up - (0.75 + 0.08) / 0.75) < 0.01 && perked.Hours < plain.Hours && Math.Abs(perked.AttackerLossPerHour - plain.AttackerLossPerHour) < 1e-9,
                  "0.27.4: no perks known is the old rule exactly; a camp whose lords have Coaching and Encirclement knocks down " + Math.Round((up - 1) * 100) + "% more defenders an hour "
                  + "(the perks' 0.08 beside the morale's -0.25), the storm " + Math.Round(plain.Hours) + " hours down to " + Math.Round(perked.Hours) + "; the garrison's blows unchanged");

            // ---------- what a realm sees ----------
            var s = new Snapshot { Hours = 5000 };
            float[] mine = Lord(300, 0.03f, 0.05f, 0, -0.2f);
            float[] theirs = Lord(300, 0.03f, 0.05f, 0.1f, 0);
            s.Parties.Add(new PartyRow { Id = "p_a", Faction = "us", Kind = "lord", Traits = mine });
            s.Parties.Add(new PartyRow { Id = "p_b", Faction = "us", Kind = "lord", Traits = Lord(200) });
            s.Parties.Add(new PartyRow { Id = "p_c", Faction = "them", Kind = "lord", Traits = theirs });
            float[] typical = Forecast.TypicalPerks(s, "us");
            List<float[]> seen = Forecast.Seen(s, "us", new[] { new ForceRow { Party = "p_a", Faction = "us", T = mine }, new ForceRow { Party = "p_c", Faction = "them", T = theirs },
                                                                new ForceRow { Party = "g", Faction = "them", T = Garrison(400) } });
            Check(typical != null && Math.Abs(typical[ForceTraits.Coach] - 0.015f) < 1e-6 && Math.Abs(typical[ForceTraits.Elite] + 0.1f) < 1e-6 && seen.Count == 3
                  && seen[0][ForceTraits.Elite] == -0.2f && seen[1][ForceTraits.Storm] == 0 && Math.Abs(seen[1][ForceTraits.Coach] - 0.015f) < 1e-6 && seen[1][ForceTraits.Men] == 300
                  && seen[2][ForceTraits.Coach] == 0 && seen[2][ForceTraits.Infantry] == 0.7f && Forecast.Seen(s, null, new ForceRow[0]) == null,
                  "0.27.4: a realm sees its own lords' perks as they are, another realm's lord's as its own typical lord's (Coaching " + typical[ForceTraits.Coach].ToString("0.000")
                  + ", not his Besieged), a garrison's as none, its men and shares as they are");
        }
    }
}
