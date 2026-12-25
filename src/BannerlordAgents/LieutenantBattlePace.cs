using System;
using System.Diagnostics;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents
{
    /// <summary>
    /// The battle's pace while I write to my lieutenant (battle-lieutenant.while-i-write, pace, pace-goes-back). The game keeps a list of wishes for a slower battle, each under a number,
    /// and the lowest speed counts (lowest-speed): so this puts one wish of its own there and takes only that one back, and the slowing of my order menu, of my camera mod and of the
    /// others stays theirs. On the game's thread.
    /// </summary>
    internal static class BattlePace
    {
        /// <summary>The number this wish goes by. Taken by others: 864 (the order menu), 936012602 (RTS Camera), -2000000 and -2000001 (my own mods).</summary>
        internal const int Number = 1279872341;
        /// <summary>So long after the last On at most, by the clock on the wall (s): the box says On again while I write, and closes itself before this is over.</summary>
        internal const double Longest = 200;

        private static Mission _mission;
        private static Stopwatch _since;
        private static bool _told;
        /// <summary>Whether the box is still open. For the checks another answer can stand here.</summary>
        internal static Func<bool> StillOpen = () => LieutenantBattle.BoxOpen;

        /// <summary>The battle runs slowed by us.</summary>
        internal static bool Slowed => _mission != null;

        /// <summary>From now on at this part of its speed (1 and more: full speed). Said again, it counts from anew.</summary>
        internal static void On(Mission m, double pace)
        {
            if (_mission != null && _mission != m) Off();
            if (m == null || double.IsNaN(pace) || pace >= 1) { Off(); return; }
            float speed = (float)Math.Max(0.1, pace);
            _since = Stopwatch.StartNew();
            if (_mission == m && m.GetRequestedTimeSpeed(Number, out float now) && Math.Abs(now - speed) < 0.001f) return;
            _mission = m;   // before the wish is there: whatever goes wrong from here on, Off looks for it
            Clear(m);
            m.AddTimeSpeedRequest(new Mission.TimeSpeedRequest(speed, Number));
        }

        /// <summary>Full speed again, as far as it was we who slowed it. Never throws, also when nothing is on.</summary>
        internal static void Off()
        {
            Mission m = _mission;
            if (m == null) return;
            try
            {
                Clear(m);
                _mission = null;
                _since = null;
                _told = false;
            }
            catch (Exception e)
            {
                // the mission is kept, so Guard tries again at the next frame; a battle that is gone needs nothing any more
                try
                {
                    if (!_told) { _told = true; Diag.Error("giving the battle its full speed back", e); }
                    if (Mission.Current != m) { _mission = null; _since = null; }
                }
                catch { }
            }
        }

        /// <summary>Each frame of the game, from outside the battle: a slowed battle whose box is shut or gone, that is over, or that has been slowed too long runs on.</summary>
        internal static void Guard()
        {
            if (_mission == null) return;
            bool on;
            try { on = Mission.Current == _mission && _since != null && _since.Elapsed.TotalSeconds < Longest && StillOpen(); }
            catch { on = false; }
            if (!on) Off();
        }

        /// <summary>The game's own way to take a wish back fails when there is none of that number, so it is asked first.</summary>
        private static void Clear(Mission m)
        {
            for (int i = 0; i < 100 && m.GetRequestedTimeSpeed(Number, out _); i++) m.RemoveTimeSpeedRequest(Number);
        }
    }
}
