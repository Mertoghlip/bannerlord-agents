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
        public string Edge;              // "inner" or "outer": said by an agent; null: the nearer edge
        public IList<ShapedPlace> Taken; // places other formations hold already; null: none
    }

    internal sealed class ShapedResult
    {
        /// <summary>Row by row, and in a row from left to right as the men see it: at least Men - NoRoom of them. No row has more places than row 0.</summary>
        public List<ShapedPlace> Places = new List<ShapedPlace>();
        public double Length, Stands, LeftOut, Held;   // metres drawn, to stand on, with no ground or stairs, held by the enemy
        public int NoRoom;                             // men for whom there is no ground at all, not even to wait: they get no place
        public int Waiting, OtherFloors, CanShoot;     // men who wait below; shooters on other floors of what the line passes; shooters at a place with a free line out
        public string Why;                             // null, or why there are no places
    }
}
