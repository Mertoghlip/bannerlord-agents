using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>What the ground answers when places are looked for: in the game the scene, in the checks the map's own files.</summary>
    internal interface IShapedGround
    {
        /// <summary>A man can stand at x, y no more than 1.2 m above or below this height; z: the ground's own.</summary>
        bool Stand(double x, double y, double near, out double z);
        /// <summary>Nothing solid between the two points; men don't count.</summary>
        bool Free(double ax, double ay, double az, double bx, double by, double bz);
        /// <summary>Enemies stand within 3 m of it, on its height.</summary>
        bool Held(double x, double y, double z);
    }

    /// <summary>One man's place.</summary>
    internal sealed class ShapedPlace
    {
        public double X, Y, Z, Fx, Fy;   // Fx, Fy: where he looks, a unit vector
        public int Row;                  // 0: the front, or a shooter; 1 and more: behind it
        public double View;              // 0 to 1: the share of the field he adds; 0 where nobody asks for it
        public bool Waits;               // he has no place at the front and waits here
        public double Along;             // metres along the line, or along the walls from the order's point
        public int Floor;                // floors of one tower or walk that hang together have one number
        public int Station = -1;         // the castle's number of this shooting station; -1: none
    }

    /// <summary>A line I drew, and who is to stand along it.</summary>
    internal sealed class ShapedAsk
    {
        public List<double[]> Line;      // x, y, z of each point under the cursor, in order
        public int Men, Shooters;        // Shooters: those with something to shoot
        public double Across, Deep;      // from man to man and from rank to rank (m), as the formation has them in this spacing
        public bool Mounted;
        public double[] Look;            // which way I look, x and y, the mean over the drawing; null: towards the field, or as Edge says
        public double[] From;            // where I stand as I let go, x, y, z; with the free camera the ground under it; null: not known
        public string Edge;              // "inner" or "outer": said by an agent, and the line is laid along that edge; null: the nearer edge
        public bool Stays;               // the line lies where it is meant to: Edge only says over which one its men look
        public IList<ShapedPlace> Taken; // places other formations hold already; null: none
        public ShapedSide Side;          // which way the men look, settled for the whole line this is a share of; null: this is all of it
        public bool Later;               // there is no time now to look for places over the yard beside it: those not found yet are left out, and the line is laid once more when they are known

        /// <summary>The same asked for another line.</summary>
        internal ShapedAsk Along(List<double[]> line) { var a = (ShapedAsk)MemberwiseClone(); a.Line = line; return a; }
    }

    /// <summary>
    /// Which way the men look all along a line, and over which edge of a wall: settled once for the whole of it, before it is shared out (ShapedLine.Settle). Each share goes by it, also when it is
    /// laid anew. It is the same from whichever end the line was drawn.
    /// </summary>
    internal sealed class ShapedSide
    {
        private const double Within = 2, High = 2;     // what was settled no farther off than this, and on this floor, holds for a man (metres)

        internal readonly List<double[]> Line;         // the whole line, as it was drawn
        internal readonly bool Walls;                  // the castle's walls were known then
        private readonly Dictionary<long, List<double[]>> _at = new Dictionary<long, List<double[]>>();      // x, y, z, which way one looks there, x and y, and over which edge

        internal ShapedSide(List<double[]> line, bool walls) { Line = line; Walls = walls; }

        private static long Key(double x, double y) { return ((long)Math.Floor(x / Within) << 32) ^ (uint)(int)Math.Floor(y / Within); }

        internal void Add(double x, double y, double z, double fx, double fy, int edge)
        {
            long key = Key(x, y);
            if (!_at.TryGetValue(key, out List<double[]> l)) _at[key] = l = new List<double[]>();
            l.Add(new[] { x, y, z, fx, fy, edge });
        }

        /// <summary>
        /// What was settled nearest to a place. nx, ny: square to the line there, to either side of it, so that where the line crosses itself its own part counts; 0, 0: not known. Null: nothing was
        /// settled near it.
        /// </summary>
        internal double[] At(double x, double y, double z, double nx, double ny)
        {
            double[] best = null;
            double least = double.MaxValue;
            for (int u = -1; u <= 1; u++)
                for (int v = -1; v <= 1; v++)
                {
                    if (!_at.TryGetValue(Key(x + u * Within, y + v * Within), out List<double[]> l)) continue;
                    foreach (double[] s in l)
                    {
                        double d = Math.Sqrt((s[0] - x) * (s[0] - x) + (s[1] - y) * (s[1] - y));
                        if (d > Within || Walls && Math.Abs(s[2] - z) > High) continue;
                        d -= 0.5 * Math.Abs(s[3] * nx + s[4] * ny);
                        if (d >= least) continue;
                        least = d;
                        best = s;
                    }
                }
            return best;
        }
    }

    internal sealed class ShapedResult
    {
        /// <summary>Row by row, and in a row from left to right as the men see it: at least Men - NoRoom of them. No row has more places than row 0.</summary>
        public List<ShapedPlace> Places = new List<ShapedPlace>();
        public double Length, Stands, LeftOut, Held;   // metres drawn, to stand on, with no ground, stairs or no way there on foot, held by the enemy
        public int NoRoom;                             // men for whom there is no ground at all, not even to wait: they get no place
        public int Waiting, OtherFloors, CanShoot;     // men who wait below; shooters on other floors of what the line passes; shooters at a place with a free line out
        public string Why;                             // null, or why there are no places
    }
}
