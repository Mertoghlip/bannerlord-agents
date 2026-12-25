using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>One man as a move of men looks at him.</summary>
    internal struct BattleMan
    {
        public bool Shield, Spear, Javelins, Bow, Mounted, Stays;   // Bow: with something left to shoot; Javelins: at least one left; Stays: his captain or general, who goes only with everybody
        public int Tier, Rank;                                      // Rank: 0 is the front
    }

    /// <summary>Which men go when the agent moves some from one formation to another (ontology/contracts/battle-forming.md). No game types.</summary>
    internal static class BattleForming
    {
        internal static bool Fits(BattleMan m, IEnumerable<string> kinds)
        {
            if (kinds == null) return true;
            foreach (string k in kinds)
                switch (k)
                {
                    case "shield": if (!m.Shield) return false; break;
                    case "spear": if (!m.Spear) return false; break;
                    case "javelins": if (!m.Javelins) return false; break;
                    case "bow": if (!m.Bow) return false; break;
                    case "mounted": if (!m.Mounted) return false; break;
                    case "foot": if (m.Mounted) return false; break;
                }
            return true;
        }

        /// <summary>Only men who fit every kind asked for. More than wanted: the rear ranks first, or the best or the least trained. Whoever stays goes only when all go.</summary>
        internal static List<T> Choose<T>(IReadOnlyList<T> men, Func<T, BattleMan> read, BattleMove move)
        {
            var all = men.Select(m => new KeyValuePair<T, BattleMan>(m, read(m))).ToList();
            var fit = all.Where(m => Fits(m.Value, move.Kind)).ToList();
            int want = move.Men ?? int.MaxValue;
            if (fit.Count < all.Count || want < all.Count) fit.RemoveAll(m => m.Value.Stays);
            IEnumerable<KeyValuePair<T, BattleMan>> l = fit;
            if (want < fit.Count)
                l = move.Best == true ? fit.OrderByDescending(m => m.Value.Tier).ThenByDescending(m => m.Value.Rank)
                    : move.Best == false ? fit.OrderBy(m => m.Value.Tier).ThenByDescending(m => m.Value.Rank) : fit.OrderByDescending(m => m.Value.Rank);
            return l.Take(want).Select(m => m.Key).ToList();
        }
    }
}
