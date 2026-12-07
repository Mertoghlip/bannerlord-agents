using System;

namespace BannerlordAgents
{
    /// <summary>
    /// The hourly copy's cost alarms (Dec 7, KNOWN-FAULTS 28). The copy cost about 34 ms an in-game hour in the frozen runs, against its old alarm limit of 33 ms set when
    /// it cost 10 to 18, so about 43% of hours raised "slow call" (2,043 alarms in run 20261205-1200-C2) and its real spikes (about 20 of 190 to 620 ms) were lost among
    /// them. Now one hour is an alarm only as a spike (over SpikeMs, the hook's limit), and the day's median over DayMedianMs is one alarm a day. Game-free: the game's
    /// thread notes each hour, the day's tick weighs them; no allocation.
    /// </summary>
    internal static class HourlyCopyRules
    {
        /// <summary>One hourly copy over this is a spike, alarmed at once.</summary>
        public const double SpikeMs = 150;

        /// <summary>A day whose median hourly copy passes this is alarmed once: the copy itself has grown dearer (about twice the frozen runs' 34 ms).</summary>
        public const double DayMedianMs = 70;

        private static readonly double[] Hours = new double[48];
        private static readonly double[] Sorted = new double[48];
        private static int _count;

        /// <summary>One hourly copy's cost, in ms (game's thread).</summary>
        public static void Note(double ms)
        {
            if (double.IsNaN(ms) || ms < 0) return;
            if (_count < Hours.Length) Hours[_count++] = ms;
            else
            {
                Array.Copy(Hours, 1, Hours, 0, Hours.Length - 1);
                Hours[Hours.Length - 1] = ms;
            }
        }

        /// <summary>The day's hourly copies weighed and forgotten: false when none was noted; alarm when the median passes DayMedianMs.</summary>
        public static bool Day(out double median, out double slowest, out int hours, out bool alarm)
        {
            median = slowest = 0;
            hours = _count;
            alarm = false;
            if (_count == 0) return false;
            Array.Copy(Hours, Sorted, _count);
            Array.Sort(Sorted, 0, _count);
            median = Sorted[_count / 2];
            slowest = Sorted[_count - 1];
            alarm = median > DayMedianMs;
            _count = 0;
            return true;
        }

        /// <summary>A new campaign session: the last one's hours are forgotten.</summary>
        public static void Reset() => _count = 0;
    }
}
