using System;
using System.Collections.Generic;

namespace BannerlordAgents
{
    /// <summary>
    /// How long a held vote stays open and what its notices promise, by the realm's measured order delay (Dec 7, KNOWN-FAULTS 49). A vote was held 12 in-game hours whatever the delay,
    /// and its reminder promised "a vote in your next answer still counts" by the usual delay alone, so the agent's votes counted 3 times in 19 (doctrine run) and 3 in 12 (facts run):
    /// one answer in ten took longer, and the vote had closed ("no vote v5 is open"). Now the vote stays open until one answer in ten would still land with time to spare (12 hours at
    /// least, 48 at most), and the reminder goes only while a late answer would still count. The worker notes each realm's delay every hour (Brain's hourly look); the game's thread
    /// reads it (Diplomacy). Game-free.
    /// </summary>
    internal static class VoteTiming
    {
        /// <summary>The longest a vote is held, in in-game hours.</summary>
        public const double MaxVoteHours = 48;
        /// <summary>The hours a vote is open before its reminder may come (as 0.25.0), and the hour's band the reminder fires in.</summary>
        public const double QuietHours = 3, Band = 1;

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, double[]> Lags = new Dictionary<string, double[]>(StringComparer.Ordinal);

        /// <summary>The worker, each hour: the realm's agent's wake answers' delay, as a rule and one in ten (its channel's measure, the run's defaults until five answers are in).</summary>
        public static void NoteLag(string realm, Channel ch)
        {
            if (string.IsNullOrEmpty(realm) || ch == null) return;
            ch.Lag(out double usual, out double late);
            NoteLag(realm, usual, late);
        }

        public static void NoteLag(string realm, double usual, double late)
        {
            if (string.IsNullOrEmpty(realm) || double.IsNaN(usual) || double.IsNaN(late)) return;
            lock (Gate) Lags[realm] = new[] { usual, Math.Max(usual, late) };
        }

        /// <summary>The realm's delays as last noted (any thread); the run's defaults when none was.</summary>
        public static void Lag(string realm, out double usual, out double late)
        {
            usual = Theatre.DefaultUsualLag;
            late = Theatre.DefaultLateLag;
            lock (Gate)
                if (realm != null && Lags.TryGetValue(realm, out double[] l)) { usual = l[0]; late = l[1]; }
        }

        /// <summary>A new campaign session: the delays of the last one forgotten.</summary>
        public static void Reset() { lock (Gate) Lags.Clear(); }

        /// <summary>
        /// How long a vote stays open: the game's own hold (voteHours, 12) at least; longer when one answer in ten (late) takes longer, so that a reminder after the first quiet hours still
        /// leaves time for a late answer with spare hours; at most MaxVoteHours.
        /// </summary>
        public static double Window(double voteHours, double late, double spare) => Math.Min(MaxVoteHours, Math.Max(voteHours, late + spare + QuietHours + Band));

        /// <summary>Is this the hour for a vote's reminder: left hours still hold a late answer and its spare hours (the last such hour), and the vote has been open its quiet hours?</summary>
        public static bool ReminderDue(double left, double open, double late, double spare) => left >= late + spare - 1e-6 && left < late + spare + Band && open >= QuietHours;

        /// <summary>Too little time is left for a late answer: no reminder will be sent.</summary>
        public static bool TooLate(double left, double late, double spare) => left < late + spare;

        /// <summary>What a vote's opening says of the time to answer it: its closing hour beside the delay as a rule and for one answer in ten.</summary>
        public static string DelayNote(double usual, double late, double left)
        {
            return " Your answers usually take effect about " + Math.Round(usual) + " in-game hours after the report they answer, and about " + Math.Round(late) + " for one answer in ten; it closes in "
                   + Math.Round(left) + " hours" + (left >= late ? ", so vote in this answer." : left >= usual ? ", so vote in this answer: a slow one may come too late." : ", so your vote may come too late.");
        }

        /// <summary>The reminder: sent only while one answer in ten would still land in time (ReminderDue), so it may say a vote in the next answer still counts.</summary>
        public static string ReminderText(string id, string title, string closes, double usual, double late) =>
            "The vote [" + id + "] (" + title + ") closes " + closes + " and you have not voted; your answers usually take effect about " + Math.Round(usual) + " in-game hours after the report they answer, "
            + "and about " + Math.Round(late) + " for one answer in ten, so a vote in your next answer still counts.";
    }
}
