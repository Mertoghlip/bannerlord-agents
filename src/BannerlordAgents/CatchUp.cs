using System;

namespace BannerlordAgents
{
    /// <summary>
    /// 0.29.4 (Dec 14). In my A game against three agents the helper's reports fell up to 11 in-game hours behind the game once I fast-forwarded, so the agents read
    /// an old map. The cause was the length of a report round. It took 3 to 7 s of work and 7 to 15 s of wall time, against 1.7 s an in-game hour at fast-forward. Two
    /// thirds of a quiet round (2.2 s) was the lieutenant's look-up files, rebuilt every hour though they are read only when I speak to it. The rounds already report
    /// only the newest hour (the hours in between are folded into it); each round simply took too long to keep up.
    ///
    /// In a game somebody plays (never in a run nobody plays, which keeps its brakes: MapPace), a round is light while the clock runs at fast-forward, or while the
    /// reports are an in-game hour or more behind: the lieutenant's look-ups wait, and so does the dashboard's picture, for up to DashboardMostHours. What waited is
    /// written from the newest hour as soon as the clock stops (paused, a menu, a battle, the lieutenant's window). The lieutenant's report and look-ups are always
    /// brought up to the newest hour before my words go to it. The realm agents' pokes never wait, and their question books and briefings were already written
    /// from the newest hour on asking.
    /// </summary>
    internal static class CatchUp
    {
        /// <summary>The reports' lag, in in-game hours, from which a round is light even at the game's own pace.</summary>
        internal const double BehindHours = 1;

        /// <summary>A light round still draws the dashboard's picture once the last one is this many in-game hours old.</summary>
        internal const double DashboardMostHours = 6;

        /// <summary>Is this round light? brakes: a run nobody plays (MapPace.Brakes); speed: the clock's mode in words (Watchdog.Speed); posted: the newest hour copied; hours: this round's.</summary>
        internal static bool Light(bool brakes, string speed, double posted, double hours) =>
            !brakes && (speed == "fast" || (!double.IsNaN(posted) && !double.IsNaN(hours) && posted - hours >= BehindHours - 1e-6));

        /// <summary>Does this round draw the dashboard's picture? drawn: the hour of the last one (NaN: none yet).</summary>
        internal static bool DrawDashboard(bool light, double drawn, double hours) =>
            !light || double.IsNaN(drawn) || double.IsNaN(hours) || hours - drawn >= DashboardMostHours - 1e-6;

        /// <summary>Is a paper written at this hour older than the newest hour (written NaN: never written)?</summary>
        internal static bool Behind(double written, double newest) => !double.IsNaN(newest) && (double.IsNaN(written) || written < newest - 1e-6);

        /// <summary>May the helper catch up now: a game somebody plays, with the clock stopped.</summary>
        internal static bool MayCatchUp(bool brakes, bool clockRunning) => !brakes && !clockRunning;
    }
}
