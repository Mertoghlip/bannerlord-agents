using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Scatter in a siege: archers spread along the walls and over the floors from the point of the order, to the stations that add most view. Near a gate those come
    /// first that see the gateway or the ground before it.
    /// </summary>
    internal static class ShapedScatter
    {
        /// <summary>So near to a gate the order means the gate; and what a metre of way counts against the share of the field a man sees.</summary>
        private const double AtGate = 20, Metre = 0.001;

        /// <summary>
        /// The places are for shooters only, all in row 0; whoever gets none keeps the game's own place. taken: places other formations hold. No places, and why, when
        /// the point lies on no wall and no floor. reach: metres on foot to each side, stairs included.
        /// </summary>
        internal static ShapedResult Plan(double x, double y, double z, int men, int shooters, double reach, IShapedGround ground, ShapedCastle castle, IList<ShapedPlace> taken = null)
        {
            var r = new ShapedResult();
            if (castle == null || !castle.Ready) { r.Why = "the castle isn't looked through yet"; return r; }
            int start = castle.Start(x, y, z);
            if (!castle.IsFloor(start)) { r.Why = "no wall walk and no tower within 6 m"; return r; }
            bool gate = false;
            foreach (double[] g in castle.Gates) gate |= (g[0] - x) * (g[0] - x) + (g[1] - y) * (g[1] - y) < AtGate * AtGate;
            Dictionary<int, float> metres = castle.Metres(start, reach);
            var offered = new List<ShapedCastle.Station>();
            var far = new Dictionary<ShapedCastle.Station, double>();
            foreach (ShapedCastle.Station s in castle.Stations)
            {
                if (s.Inside || s.Sees.Count == 0 && !(gate && s.Gate > 0) || !metres.TryGetValue(castle.Knot(s.Cell), out float d) || ground.Held(s.X, s.Y, s.Z)) continue;
                offered.Add(s);
                far[s] = d;
            }
            var fill = new ShapedFill(0.7, taken);
            fill.Take(offered, Math.Min(men, shooters), s => (gate ? s.Gate : 0.1 * s.Gate) - Metre * far[s], null, 0);
            foreach (ShapedFill.Man m in fill.Chosen)
                r.Places.Add(new ShapedPlace { X = m.X, Y = m.Y, Z = m.Z, Fx = m.At.Fx, Fy = m.At.Fy, View = m.View, Along = far[m.At], Floor = m.At.Floor, Station = m.At.Number });
            r.CanShoot = r.Places.Count;
            if (r.Places.Count == 0) r.Why = "no free station within reach";
            return r;
        }
    }
}
