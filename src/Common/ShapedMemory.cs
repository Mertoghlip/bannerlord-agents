using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>This turn's time is up in the middle of a plan: it is broken off, and whoever wanted it asks again in the next turn.</summary>
    internal sealed class ShapedLate : Exception { }

    /// <summary>
    /// The ground while I draw. What was asked once is known from then on: the line only grows at its end, so nearly every question comes again. And a plan too large for one picture is worked out over
    /// several. Once a turn's time is up the plan is broken off (ShapedLate), and the next turn gets farther because it knows all that came before.
    /// </summary>
    internal sealed class ShapedMemory : IShapedGround
    {
        /// <summary>So many new questions are asked in every turn, however late it is: otherwise a large plan would never end. After so many each the clock is looked at.</summary>
        private const int Least = 200, Every = 16;
        /// <summary>So much is kept at most; a long drawing begins anew then.</summary>
        private const int Most = 200000;

        private readonly IShapedGround _ground;
        private readonly Dictionary<(double, double, double), double> _known = new Dictionary<(double, double, double), double>();     // the ground's height; not a number where nobody can stand
        private readonly Dictionary<(double, double, double, double, double, double), bool> _free = new Dictionary<(double, double, double, double, double, double), bool>();
        private Func<bool> _time;
        private int _new;

        internal ShapedMemory(IShapedGround ground) { _ground = ground; }

        /// <summary>The time ran out in this turn before all was asked.</summary>
        internal bool Short { get; private set; }

        /// <summary>The next turn begins. time: true as long as there is some left; null: as long as it takes.</summary>
        internal void Turn(Func<bool> time)
        {
            _time = time;
            _new = 0;
            Short = false;
            if (_known.Count + _free.Count > Most) { _known.Clear(); _free.Clear(); }
        }

        /// <summary>One new question more, if this turn has time for it.</summary>
        private void Ask()
        {
            if (_time != null && _new >= Least && _new % Every == 0 && !_time()) { Short = true; throw new ShapedLate(); }
            _new++;
        }

        public bool Stand(double x, double y, double near, out double z)
        {
            z = near;
            if (!_known.TryGetValue((x, y, near), out double on))
            {
                Ask();
                _known[(x, y, near)] = on = _ground.Stand(x, y, near, out double there) ? there : double.NaN;
            }
            if (double.IsNaN(on)) return false;
            z = on;
            return true;
        }

        public bool Free(double ax, double ay, double az, double bx, double by, double bz)
        {
            if (!_free.TryGetValue((ax, ay, az, bx, by, bz), out bool free))
            {
                Ask();
                _free[(ax, ay, az, bx, by, bz)] = free = _ground.Free(ax, ay, az, bx, by, bz);
            }
            return free;
        }

        /// <summary>The enemy moves: this is never remembered.</summary>
        public bool Held(double x, double y, double z) { return _ground.Held(x, y, z); }
    }
}
