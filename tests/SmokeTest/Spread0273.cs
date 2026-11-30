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
        /// Module 0.27.3 (Nov 30, Goblin Town's storm in run 20261129-2032-C2): each blow pairs a random man of one side with a random man of the other, as the
        /// game picks them, so a side's men are run by troop power (Common.TroopSpread). One group a side is the old rule exactly; a spread keeps its men and its
        /// strength when packed or combined; a mixed garrison loses more men in the first hours than an even one of the same strength, and its weak men fall first.
        /// </summary>
        private static void Spread0273Tests()
        {
            float T(int t) => (2 + t) * (10 + t) * 0.02f;   // the game's rank powers (GetDefaultTroopPower, vanilla)
            BattleSide Host(float[] spread = null) => new BattleSide { Men = 3998, Power = 2.1832f, Advantage = 1.23f, Morale = 99.4f, Spread = spread };
            BattleSide Walls(float[] spread = null) => new BattleSide { Men = 780, Power = 1.9034f, Advantage = 1f, Morale = 100, Walls = true, LedByPlace = true, Spread = spread };

            // ---------- one group a side is the old rule ----------
            BattleOutcome old = GameBattle.Run("siege", true, 3.7037f, Host(), Walls());
            BattleOutcome one = GameBattle.Run("siege", true, 3.7037f, Host(new[] { 5f, 10f }), Walls(new[] { 0.7f, 3f }));
            BattleOutcome oldField = GameBattle.Run("field", false, 1f, new BattleSide { Men = 900, Power = 1.6f, Advantage = 1.1f, Morale = 80 }, new BattleSide { Men = 1200, Power = 1.3f, Morale = 100 },
                                                    new[] { new BattleJoiner { Attackers = true, Men = 400, At = 3, Power = 2f } });
            BattleOutcome oneField = GameBattle.Run("field", false, 1f, new BattleSide { Men = 900, Power = 1.6f, Advantage = 1.1f, Morale = 80, Spread = new[] { 9f, 1f } }, new BattleSide { Men = 1200, Power = 1.3f, Morale = 100 },
                                                    new[] { new BattleJoiner { Attackers = true, Men = 400, At = 3, Power = 2f, Spread = new[] { 2f, 7f } } });
            Check(old.Hours == one.Hours && old.AttackersLeft == one.AttackersLeft && old.DefendersLeft == one.DefendersLeft && old.Winner == one.Winner
                  && oldField.Hours == oneField.Hours && oldField.AttackersLeft == oneField.AttackersLeft && oldField.DefendersLeft == oneField.DefendersLeft,
                  "0.27.3: a side of one troop power runs exactly as the old rule of the two mean powers, a storm and a battle in the open with a joiner (" + old.Hours + " / " + one.Hours + " hours)");

            // ---------- packing and combining keep the men and the strength ----------
            var many = new List<KeyValuePair<float, double>>();
            for (int t = 0; t <= 6; t++) { many.Add(new KeyValuePair<float, double>(T(t), 10 + t)); many.Add(new KeyValuePair<float, double>(T(t) * 1.25f, 5)); }
            float[] packed = TroopSpread.Pack(many);
            double menIn = many.Sum(x => x.Value), strIn = many.Sum(x => x.Key * x.Value);
            double menOut = 0, strOut = 0;
            for (int i = 0; i + 1 < packed.Length; i += 2) { menOut += packed[i + 1]; strOut += packed[i] * (double)packed[i + 1]; }
            float[] both = TroopSpread.Combine(new[] { (new[] { T(1), 1f, T(5), 1f }, 200.0, 400.0), ((float[])null, 100.0, 250.0) });
            List<TroopSpread.Group> scaled = TroopSpread.Groups(both, 300, 650.0 / 300);
            Check(packed.Length <= 2 * TroopSpread.MaxGroups && Math.Abs(menOut - menIn) < 0.5 && Math.Abs(strOut - strIn) / strIn < 0.002
                  && Math.Abs(TroopSpread.MenOf(scaled) - 300) < 1e-6 && Math.Abs(TroopSpread.MeanPower(scaled, 0) * 300 - 650) < 0.5 && TroopSpread.Pack(new KeyValuePair<float, double>[0]) == null,
                  "0.27.3: a spread packed to " + packed.Length / 2 + " groups keeps its " + menIn + " men and their strength; two forces combined, one without a spread, keep their 300 men and strength 650");

            // ---------- a mixed garrison: more men down at first, the weak first, the storm a little shorter ----------
            float[] mixed = { T(1), 1f, T(5), 1f };
            BattleOutcome even = GameBattle.Run("siege", true, 3.7037f, Host(), Walls());
            BattleOutcome mix = GameBattle.Run("siege", true, 3.7037f, Host(), Walls(mixed));
            BattleOutcome mix12 = GameBattle.Run("siege", true, 3.7037f, Host(), Walls(mixed), null, 12);
            BattleOutcome even12 = GameBattle.Run("siege", true, 3.7037f, Host(), Walls(), null, 12);
            double firstUp = mix.DefenderLossPerHour / Math.Max(1e-9, even.DefenderLossPerHour);
            Check(firstUp > 1.15 && firstUp < 1.3 && mix12.DefendersLeft < even12.DefendersLeft && mix.Hours < even.Hours && mix.Hours > 0.9 * even.Hours,
                  "0.27.3: a garrison of half raw recruits and half veterans at the same strength loses " + Math.Round((firstUp - 1) * 100) + "% more men in the storm's first hour than an even one ("
                  + even12.DefendersLeft + " against " + mix12.DefendersLeft + " left after 12 hours), its weak men falling first, so the whole storm is only a little shorter ("
                  + Math.Round(even.Hours) + " against " + Math.Round(mix.Hours) + " hours)");

            // ---------- a battle under way carries its sides' spreads into the run ahead ----------
            var row = new BattleRow
            {
                Key = "spread_test", Kind = "siege", Settlement = "town_t", Town = true, StartHours = 2000, SettlementAdvantage = 3.7037f,
                Attackers = new BattleSideRow { Leader = "lord_a", Faction = "men", Healthy = 3998, StartHealthy = 3998, Power = 2.1832f, Advantage = 1.23f, Morale = 99 },
                Defenders = new BattleSideRow { Leader = "town_t", Faction = "orcs", SettlementLed = true, Healthy = 780, StartHealthy = 780, Power = 1.9034f, Advantage = 1f, Morale = 100 }
            };
            Forecast.BattleClock plain = Forecast.Battle(row, 2000, null, 99, 100);
            row.Defenders.Spread = mixed;
            Forecast.BattleClock spread = Forecast.Battle(row, 2000, null, 99, 100);
            Check(spread.DefenderLossPerHour > 1.15 * plain.DefenderLossPerHour,
                  "0.27.3: a battle's run ahead takes the troop powers the hourly copy keeps for each side (" + Math.Round(plain.DefenderLossPerHour, 1) + " against " + Math.Round(spread.DefenderLossPerHour, 1) + " defenders down in the first hour)");
        }
    }
}
