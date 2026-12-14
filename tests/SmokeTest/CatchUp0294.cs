using System;
using System.Diagnostics;
using System.IO;
using BannerlordAgents;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// 0.29.4 (Dec 14: in my A game the agents' reports fell up to 11 in-game hours behind once I fast-forwarded): when a round is light, when the dashboard's picture
        /// still comes, when a paper is behind the newest hour, and when the helper may catch up.
        /// </summary>
        private static void CatchUpRuleTests()
        {
            bool light = CatchUp.Light(false, "fast", 10, 10)                 // fast-forward: light even with the reports up to date
                         && CatchUp.Light(false, "play", 10, 9)               // an in-game hour behind at the game's own pace
                         && CatchUp.Light(false, "stopped", 12, 10)
                         && !CatchUp.Light(false, "play", 10, 9.5)
                         && !CatchUp.Light(false, "play", double.NaN, 9)      // nothing posted yet
                         && !CatchUp.Light(true, "fast", 30, 10);             // a run nobody plays keeps every round whole (its brakes hold the map instead)
            bool dashboard = CatchUp.DrawDashboard(false, 9, 10) && !CatchUp.DrawDashboard(true, 9, 10) && CatchUp.DrawDashboard(true, 4, 10)
                             && CatchUp.DrawDashboard(true, double.NaN, 10);
            bool behind = CatchUp.Behind(double.NaN, 5) && CatchUp.Behind(4, 5) && !CatchUp.Behind(5, 5) && !CatchUp.Behind(6, 5) && !CatchUp.Behind(5, double.NaN);
            bool may = CatchUp.MayCatchUp(false, false) && !CatchUp.MayCatchUp(false, true) && !CatchUp.MayCatchUp(true, false);
            Check(light && dashboard && behind && may,
                  "0.29.4: a round is light at fast-forward or an in-game hour behind, never in a run nobody plays; a light round still draws the dashboard once its picture is "
                  + CatchUp.DashboardMostHours + " hours old; the helper catches up only with the clock stopped in a game somebody plays (" + light + ", " + dashboard + ", " + behind + ", " + may + ")");
        }

        /// <summary>
        /// 0.29.4 on the lieutenant's seat (from LieutenantTests, whose agents are set up): a light round leaves its look-ups for later; the clock's stopping writes them
        /// from the newest hour, once; my words find its papers current, written first where a light round left them older; a run nobody plays keeps every round whole.
        /// </summary>
        private static void CatchUpLieutenantTests(Func<double, Snapshot> seated, string channel)
        {
            const string Waited = "catch-up:the lieutenant's look-ups waited", Caught = "catch-up:with the clock stopped",
                         Before = "catch-up:the lieutenant's papers before your words", Current = "catch-up:the lieutenant's papers already current";
            string keptSpeed = Watchdog.Speed;
            long keptTick = Watchdog.LastCampaignTick;
            RealmAgent lt = Agents.Of("player_k");
            try
            {
                Watchdog.Speed = "fast";
                Watchdog.LastCampaignTick = Stopwatch.GetTimestamp();
                long waited = Diag.CountOf(Waited), caught = Diag.CountOf(Caught), before = Diag.CountOf(Before), current = Diag.CountOf(Current);
                Brain.OnHour(seated(9100));
                Watchdog.LastCampaignTick = Stopwatch.GetTimestamp();
                bool light = Diag.CountOf(Waited) == waited + 1 && Diag.CountOf(Caught) == caught && Brain.NextStep() == null;
                // the clock stops: what waited is written from the newest hour, and only once
                Watchdog.LastCampaignTick = 0;
                int steps = 0;
                for (Action a = Brain.NextStep(); a != null; a = Brain.NextStep()) { a(); steps++; }
                bool caughtUp = steps > 0 && Diag.CountOf(Caught) == caught + 1 && Brain.NextStep() == null;
                Check(lt != null && light && caughtUp,
                      "0.29.4: while I fast-forward a round leaves the lieutenant's look-ups for later, and once the clock stops they are written from the newest hour, once ("
                      + light + ", " + caughtUp + ", " + steps + " steps)");

                // my words: papers already current are left alone; after a light round the look-ups are written from the newest hour first
                Brain.LieutenantPapersNow(lt);
                bool already = Diag.CountOf(Current) == current + 1 && Diag.CountOf(Before) == before;
                Watchdog.LastCampaignTick = Stopwatch.GetTimestamp();
                Brain.OnHour(seated(9101));
                Brain.LieutenantPapersNow(lt);
                Files.FlushAll();
                string report = ReadIf(Path.Combine(channel, "report.txt"));
                bool fresh = Diag.CountOf(Before) == before + 1 && Diag.CountOf(Waited) == waited + 2 && report.StartsWith("SITUATION AT " + Text.When(9101));
                Check(already && fresh, "0.29.4: before my words go to the lieutenant its papers are brought to the newest hour where a light round left them older, and left alone when current ("
                                        + already + ", " + fresh + ")");

                // a run nobody plays: every round whole, whatever the speed
                MapPace.Brakes = true;
                Watchdog.LastCampaignTick = Stopwatch.GetTimestamp();
                long w2 = Diag.CountOf(Waited);
                Brain.OnHour(seated(9102));
                Check(Diag.CountOf(Waited) == w2, "0.29.4: in a run nobody plays the lieutenant's look-ups never wait (the map's brakes keep the helper up instead)");
            }
            finally
            {
                MapPace.Brakes = false;
                Watchdog.Speed = keptSpeed;
                Watchdog.LastCampaignTick = keptTick;
                for (Action a = Brain.NextStep(); a != null; a = Brain.NextStep()) a();
            }
        }
    }
}
